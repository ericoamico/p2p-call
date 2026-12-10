# P2P Call — cliente WPF

Cliente desktop (WPF / .NET 9) para chamadas de voz P2P com compartilhamento de tela.
Usa o mesmo protocolo de sinalização Socket.IO do cliente web (`join`, `user-joined`,
`offer`, `answer`, `ice-candidate`, `user-disconnected`), então dá para misturar
participantes web e desktop na mesma sala.

## Recursos

- Áudio P2P via WebRTC ([SIPSorcery](https://github.com/sipsorcery-org/sipsorcery)), Opus estéreo/FEC ([Concentus](https://github.com/lostromb/concentus))
- Captura e reprodução com [NAudio](https://github.com/naudio/NAudio), sem eco/ruído/AGC (áudio cru, como no web)
- Seleção de microfone e de **dispositivo de saída** (onde você ouve os participantes); ambos podem ser
  trocados durante a chamada. Qualidade de envio (32–510 kbps)
- Silenciar microfone
- **Modo de entrada**: "Detecção de voz" (microfone aberto, transmite enquanto você fala) ou
  "Aperte para falar" — o microfone só transmite enquanto você segura a tecla escolhida (padrão
  **Ctrl esquerdo**), em qualquer janela, mesmo com o app em segundo plano. A tecla é trocada em
  "Tecla para falar" (pressione a nova tecla; Esc cancela). O AltGr não aciona o Ctrl esquerdo.
  Modo e tecla ficam salvos em `%APPDATA%\P2PCall\preferencias.json`. Silenciar tem prioridade
  sobre a tecla. Limitação do Windows: com uma janela de administrador em foco, a tecla só é vista
  se o P2P Call também for aberto como administrador
- **Áudio por participante (só na escuta)**: na lista "Na sala", clique com o botão direito (ou use a
  tecla Aplicativos) em um nome para **silenciá-lo** ou ajustar o **volume dele de 0 a 200%** no
  controle deslizante (setas). Não muda o microfone da pessoa nem o que os outros ouvem, e a gravação
  sai com esses ajustes aplicados, como você ouviu
- **Nome de exibição** (opcional, até 40 caracteres) escolhido antes de entrar, e lista **Na sala** com
  você e os participantes conectados; entradas e saídas são anunciadas pelo nome. As telas compartilhadas
  também mostram o nome. Participantes web (e versões antigas) aparecem como "Participante xxxx"
- **Link da sala**: "Copiar link da sala" copia `https://servidor/?sala=nome`, o mesmo formato da versão web
  (abre no navegador ou neste app). Colar um link desses no campo Sala deixa só o nome da sala e,
  se for de outro servidor, ajusta o campo do servidor; `--sala` também aceita um link
- Gravação da chamada (microfone + áudio do PC compartilhado + participantes) em WAV, salva em `Músicas\P2PCall`
- **Compartilhar tela**: tela principal em VP8 (até 1600 px, 12 fps, com cursor); as telas
  recebidas aparecem em grade e somem 3 s depois que o participante para de compartilhar
- **Áudio do PC** (em estéreo) junto com a tela: capturado com o loopback por processo do Windows *excluindo*
  o próprio aplicativo, então as vozes da chamada que tocam no seu PC não voltam para quem está
  vendo (ninguém se ouve duas vezes). É somado à trilha do microfone — chega a todos, inclusive
  participantes web, sem renegociação — e continua indo com o microfone silenciado.
  Requer Windows 10 versão 2004 ou mais recente; em versões antigas a tela vai sem áudio
- **Master do REAPER**: com o plugin VST3 [P2P Master Send](https://github.com/ericoamico/p2p-vst) (JUCE)
  no FX da master, o REAPER se conecta sozinho ao app (TCP local, porta 47800) e a master é somada à trilha
  enviada para a sala, como o áudio do PC — chega a todos, inclusive web, e continua indo com o microfone
  silenciado. O app anuncia "REAPER conectado"/"REAPER desconectado". Veja [Plugin do REAPER](#plugin-do-reaper)
- Mantém o PC acordado durante a chamada (equivalente ao Wake Lock)
- **Atualização automática**: ao abrir, compara a versão local (`latest.json`, ao lado do exe) com a
  última release do GitHub. Se houver uma nova, mostra o aviso com "Baixar e atualizar": o app baixa
  o exe (conferindo tamanho e SHA-256), fecha, substitui o arquivo e abre a nova versão sozinho

> Participantes web só negociam áudio — eles falam e ouvem normalmente, mas não recebem a tela.
> A resposta SDP do cliente desktop espelha exatamente as m-lines da oferta (o navegador rejeita
> m-lines extras), e renegociações do web (ex.: "Compartilhar Áudio do PC") reaproveitam a conexão,
> com um decodificador por trilha de áudio. Entre clientes desktop a tela funciona sem renegociação,
> pois a trilha de vídeo é criada junto com a conexão.

## Acessibilidade

Pensado para uso com leitor de telas (Narrador, NVDA, JAWS) e só com teclado:

- Todo campo tem rótulo associado, nome acessível e dica (`HelpText`); "Sala" é marcado como obrigatório
- Teclas de acesso: **Alt+V** servidor, **Alt+S** sala, **Alt+N** seu nome, **Alt+C** microfone,
  **Alt+D** modo de entrada, **Alt+I** dispositivo de saída, **Alt+Q** qualidade, **Alt+F** tecla para falar,
  **Alt+E** entrar, **Alt+M** microfone, **Alt+T** tela, **Alt+G** gravar, **Alt+L** copiar link, **Alt+R** sair,
  **Alt+B** baixar atualização (quando houver)
- **Ctrl+M** silencia/ativa o microfone de qualquer lugar da janela
- Silenciar, compartilhar tela e gravar são botões de alternância: o leitor anuncia
  "pressionado"/"não pressionado" (como o `aria-pressed` do web) e funcionam pelo padrão Toggle da automação
- Status e número de participantes são regiões "ao vivo": mudanças são anunciadas sem mover o foco
  (inclui mute, início/fim de compartilhamento de tela de outros participantes, gravação salva)
- O menu de áudio de cada participante abre pelo botão direito ou pela tecla Aplicativos (Menu/Shift+F10)
  com a linha selecionada e o foco mantido; a opção de silenciar fecha o menu, e o volume é um controle
  deslizante no submenu, ajustado com as setas (sem botões extras nem digitar valor)
- O foco nunca se perde: vai para o campo com erro, para "Silenciar microfone" ao entrar e para
  "Entrar na sala" ao sair
- Anel de foco bem visível e contraste de texto acima de 4,5:1

## Download

Cada push na `main` gera, pelo GitHub Actions (`.github/workflows/build.yml`), um `P2PCall.exe`
único com o .NET e todas as dependências embutidos — não precisa instalar nada. Baixe a versão
mais recente em [Releases](https://github.com/ericoamico/p2p-call/releases/latest).
Depois disso o próprio app avisa e instala as novas versões (só quem tem uma versão anterior à
1.0.3, sem o atualizador, precisa baixar manualmente uma vez).

Para gerar o mesmo exe localmente:

```bash
dotnet publish src/P2PCall.Client -c Release -o publish
```

### Plugin do REAPER

Para compartilhar a master do REAPER na sala (requer o P2P Call 1.0.7 ou mais recente):

1. Baixe `P2P-Master-Send-VST3.zip` em
   [Releases do P2P Master Send](https://github.com/ericoamico/p2p-vst/releases/latest) e descompacte a
   pasta `P2P Master Send.vst3` em `C:\Program Files\Common Files\VST3\`.
2. No REAPER: *Options → Preferences → Plug-ins → VST → Re-scan*.
3. Adicione **P2P Master Send** no FX da master (de preferência como último plugin).
4. Abra o P2P Call e entre na sala: o plugin conecta sozinho.

Código e detalhes: [ericoamico/p2p-vst](https://github.com/ericoamico/p2p-vst).

## Executar

O servidor padrão é `https://voz.tempsharing.com.br`. Para testar localmente, use o servidor mínimo incluso em `server/`:

```bash
cd server && npm install && npm start
```

Cliente:

```bash
dotnet run --project src/P2PCall.Client -- --sala minhaSala
```

`--sala` e `--server <url>` são opcionais (equivalentes ao `?sala=` da versão web).

## Estrutura

| Pasta | Conteúdo |
| --- | --- |
| `src/P2PCall.Client/Audio` | `AudioEngine`: microfone → Opus, mixagem das vozes remotas, gravação |
| `src/P2PCall.Client/Call` | `CallManager` (sinalização + RTCPeerConnection por participante), `PeerSession` |
| `src/P2PCall.Client/Controls` | Controles que evitam leitura duplicada do texto com tecla de acesso |
| `src/P2PCall.Client/Video` | `ScreenSharer` (captura GDI → VP8), `RemoteScreen` (exibição) |
| `server/` | Servidor Socket.IO mínimo para testes |
