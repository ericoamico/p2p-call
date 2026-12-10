using System.Buffers.Binary;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using NAudio.Wave;

namespace P2PCall.Client.Audio;

/// <summary>
/// Recebe a master do REAPER enviada pelo plugin "P2P Master Send" (VST3/JUCE, repositório p2p_vst)
/// e a soma ao quadro enviado para a sala, como o áudio do PC compartilhado.
///
/// Protocolo: TCP em 127.0.0.1:<see cref="DefaultPort"/> (só loopback). O plugin conecta e manda
/// um cabeçalho de 16 bytes little-endian — "P2PV" | uint32 versão (1) | uint32 taxa (48000) |
/// uint32 canais (2) — seguido de float32 estéreo intercalado a 48 kHz. Uma conexão por vez:
/// uma nova substitui a anterior (ex.: o plugin foi recarregado).
/// </summary>
public sealed class VstAudioBridge : IDisposable
{
    public const int DefaultPort = 47800;
    private const int ProtocolVersion = 1;
    // Bytes de PCM 16 bits estéreo a 48 kHz: 192 por milissegundo.
    private const int BytesPerMs = AudioEngine.SampleRate / 1000 * 4;
    private const int PrimeBytes = 40 * BytesPerMs;   // pré-buffer contra variação de chegada
    private const int MaxBytes = 200 * BytesPerMs;    // atraso máximo aceito
    private const int TrimToBytes = 60 * BytesPerMs;  // ao passar do máximo, volta para cá
    private volatile bool _primed;

    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly BufferedWaveProvider _buffer;
    private readonly byte[] _read = new byte[AudioEngine.FrameSamples * 4];
    private readonly object _clientLock = new();
    private TcpClient? _client;
    private int _connections;

    /// <summary>true quando um plugin conecta, false quando o último desconecta (thread de rede).</summary>
    public event Action<bool>? ConnectionChanged;

    public bool IsConnected => Volatile.Read(ref _connections) > 0;

    private VstAudioBridge(TcpListener listener)
    {
        _listener = listener;
        _buffer = new BufferedWaveProvider(AudioEngine.Pcm16Stereo, TimeSpan.FromSeconds(2))
        {
            DiscardOnBufferOverflow = true,
            ReadFully = true,
        };
    }

    /// <summary>Começa a escutar. Lança <see cref="SocketException"/> se a porta estiver em uso.</summary>
    public static VstAudioBridge Start(int port = DefaultPort)
    {
        var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
        var bridge = new VstAudioBridge(listener);
        _ = bridge.AcceptLoopAsync();
        return bridge;
    }

    /// <summary>Soma 20 ms da master ao quadro (PCM 16 bits estéreo intercalado).</summary>
    public void MixInto(Span<short> dst)
    {
        if (!IsConnected) return;

        var read = _read.AsSpan(0, dst.Length * 2);
        int buffered = _buffer.BufferedBytes;

        // Pré-buffer contra a variação de chegada: depois de esvaziar, espera juntar PrimeBytes.
        if (!_primed)
        {
            if (buffered < PrimeBytes) return;
            _primed = true;
        }

        // Relógio da placa do REAPER mais rápido que o do microfone: descarta só o excesso
        // (limpar tudo causaria um buraco logo em seguida).
        if (buffered > MaxBytes)
        {
            for (int excess = buffered - TrimToBytes; excess > 0; excess -= read.Length)
                _buffer.Read(read[..Math.Min(read.Length, excess)]);
        }

        if (_buffer.BufferedBytes < read.Length) _primed = false; // vai faltar: volta a juntar
        _buffer.Read(read);

        var src = MemoryMarshal.Cast<byte, short>(read);
        for (int i = 0; i < dst.Length; i++)
            dst[i] = (short)Math.Clamp(dst[i] + src[i], short.MinValue, short.MaxValue);
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(_cts.Token);
            }
            catch
            {
                return; // encerrado
            }
            client.NoDelay = true;

            // Só um plugin por vez: o mais recente substitui o anterior.
            TcpClient? old;
            lock (_clientLock)
            {
                old = _client;
                _client = client;
            }
            old?.Dispose();
            _ = ReceiveAsync(client);
        }
    }

    private async Task ReceiveAsync(TcpClient client)
    {
        bool counted = false;
        try
        {
            using (client)
            {
                var stream = client.GetStream();
                var header = new byte[16];
                await stream.ReadExactlyAsync(header, _cts.Token);
                if (!header.AsSpan(0, 4).SequenceEqual("P2PV"u8)
                    || BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4)) != ProtocolVersion
                    || BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(8)) != AudioEngine.SampleRate
                    || BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(12)) != 2)
                    return; // não é o nosso plugin (ou versão incompatível)

                _buffer.ClearBuffer();
                _primed = false;
                counted = true;
                if (Interlocked.Increment(ref _connections) == 1) ConnectionChanged?.Invoke(true);

                const int frameBytes = 8; // float32 E + D
                var data = new byte[frameBytes * 1024];
                var pcm = new short[2 * 1024];
                int carry = 0;
                while (true)
                {
                    int n = await stream.ReadAsync(data.AsMemory(carry), _cts.Token);
                    if (n == 0) return; // o plugin desconectou
                    int total = carry + n;
                    int frames = total / frameBytes;

                    // Uma conexão substituída para de alimentar o buffer.
                    if (frames > 0 && ReferenceEquals(Volatile.Read(ref _client), client))
                    {
                        var samples = MemoryMarshal.Cast<byte, float>(data.AsSpan(0, frames * frameBytes));
                        for (int i = 0; i < samples.Length; i++)
                            pcm[i] = (short)Math.Clamp(samples[i] * short.MaxValue, short.MinValue, short.MaxValue);
                        _buffer.AddSamples(MemoryMarshal.AsBytes(pcm.AsSpan(0, samples.Length)));
                    }

                    carry = total - frames * frameBytes;
                    if (carry > 0) data.AsSpan(frames * frameBytes, carry).CopyTo(data);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException or EndOfStreamException)
        {
            // Conexão caiu, foi substituída ou o app está fechando.
        }
        finally
        {
            lock (_clientLock)
            {
                if (ReferenceEquals(_client, client)) _client = null;
            }
            if (counted && Interlocked.Decrement(ref _connections) == 0)
            {
                _buffer.ClearBuffer();
                _primed = false;
                if (!_cts.IsCancellationRequested) ConnectionChanged?.Invoke(false);
            }
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Stop();
        lock (_clientLock)
        {
            _client?.Dispose();
            _client = null;
        }
    }
}
