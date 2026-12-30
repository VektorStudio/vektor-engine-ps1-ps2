# Editor de vídeo (multitrilha)

Aba **🎞 Editor de vídeo** do Studio. Não confunda com o editor de **cenas** (cutscenes), descrito em
[CENAS_E_EDITOR_DE_VIDEO.md](CENAS_E_EDITOR_DE_VIDEO.md): as cenas são feitas com o próprio motor. Aqui você monta um
**vídeo gravado** (FMV) com arquivos de fora, e ele vira um `.STR` do PS1.

Arquivos:
- a edição: `edits/<id>.edit.json`;
- a mídia: `edits/media/`;
- o código: `src/Ps1Engine.Core/Video/Editing/` (`VideoEdit`, `VideoEditEditor`, `EditRenderer`, `MediaCache`, `EditBuild`,
  `Ps1VideoRules`) e `src/Ps1Engine.Studio/MainWindow.Editor.cs` + `EditTimelineControl.cs`.

## O que dá para fazer

- **Faixas** (quantas quiser):

  | Faixa | O que leva |
  |---|---|
  | 🎬 Vídeo | MP4, AVI, MKV, MOV, WEBM, MPG..., com o som dele |
  | 🖼 Imagem/GIF | PNG, JPG, BMP, WEBP, TGA; GIF animado repete até o fim do pedaço; PNG com transparência fica por cima |
  | 🔊 Som | WAV, MP3, OGG, FLAC, M4A, AAC, OPUS... |
  | 💬 Legenda | texto embaixo da tela, com um estilo da aba Fontes e títulos |
  | 🔤 Título | texto em qualquer lugar (x, y), com estilo e efeito |

  A ordem das faixas é a ordem na imagem: a de cima da lista fica atrás.
- **Linha do tempo**:
  - régua e agulha;
  - mover com ímã (gruda no começo e no fim dos outros pedaços, na agulha e no zero), também para outra faixa do
    mesmo tipo;
  - aparar as pontas (a da esquerda corta a origem junto);
  - dividir na agulha (**S**), duplicar (**Ctrl+D**), copiar/recortar/colar (**Ctrl+C/X/V**), apagar (**Delete**);
  - desfazer/refazer (**Ctrl+Z/Y**), sendo um arrasto inteiro uma entrada só;
  - zoom (**Ctrl+rodinha**) e "↔ Tudo";
  - desligar, mover ou tirar uma faixa.
- **Pedaço** (inspetor):
  - começo, duração e corte do começo;
  - volume de 0 a 200%;
  - entrada e saída suaves: a imagem pela transparência (sobre o que estiver embaixo ou o fundo), o som pelo volume;
  - como a imagem entra na tela: encaixar com faixas pretas, preencher cortando, ou esticar;
  - nos textos: o texto (Enter = linha nova), o estilo e a posição.
- **Legendas .srt**: o arquivo SubRip vira uma faixa de legenda, com os tempos e as linhas; as marcas `<i>` e outras
  saem.
- **Prévia**: o mesmo quadro que vai para o vídeo, ampliado 2x. **▶ Tocar** (Espaço) toca com o som da mistura; **←/→**
  anda um quadro.
- **🎬 Gerar vídeo do jogo**: põe a edição no `videos.json` (aba Vídeos) com a origem `edicao:<ID>` e converte. Depois
  é só escolher onde o vídeo toca: na abertura (aba Vídeos) ou numa cena (campo "Vídeo" do inspetor da cena). A aba
  Vídeos tem **🎞 Abrir no editor** para vídeos feitos aqui.

## Como funciona

1. O **FFmpeg** (`tools/ffmpeg`, versão LGPL, só neste computador) lê cada arquivo uma vez, já no tamanho e nos quadros
   por segundo da edição (`fps`, `scale`, `pad`/`crop`, RGBA), e guarda numa pasta de cache temporária. O cache muda
   quando o arquivo, o corte ou o encaixe mudam. O som vira PCM de 16 bits estéreo na taxa da edição. A duração ao
   importar vem do `ffprobe`.
2. O **Studio monta cada quadro** (`EditRenderer.Frame`):
   - o fundo;
   - as faixas de vídeo e imagem, na ordem, misturadas pela transparência;
   - por cima, legendas e títulos desenhados com o `FontAtlas`, a mesma conta das fontes do jogo, com o efeito do
     estilo no tempo do pedaço.

   O som é a soma das faixas com volume e entrada/saída suaves, limitada a 16 bits.
3. O build (`GameVideos`) grava um **AVI sem compressão** (RGB 24 bits e PCM), quadro a quadro, e o **psxavenc**
   converte para `.STR` (MDEC + som XA intercalado, velocidade dupla), como os outros vídeos.
4. A **impressão digital** é o hash da edição, dos arquivos usados e das fontes/estilos (se houver texto). O build só
   converte de novo quando algo muda. O tamanho, os quadros e o som do vídeo vêm da edição.

## Regras do PS1 (painel "Regras do vídeo no PS1")

| Regra | Por quê |
|---|---|
| Largura e altura em múltiplos de 16, até 320x240 | o MDEC descomprime blocos de 16x16 |
| 10, 12, 15, 20 ou 30 quadros por segundo | 15 é o comum em velocidade dupla; o som divide quadros exatos (37800/15 = 2520 amostras) |
| Som XA em 37800 ou 18900 Hz, estéreo ou mono | as taxas do CD-XA |
| Até 650 MB | o tamanho do CD |
| AVI intermediário até 1,9 GB (~9 min em 320x240 a 15 qps) | limite do RIFF de 32 bits |

Contas mostradas:
- O CD em velocidade dupla lê **150 setores por segundo**, de 2048 bytes de dados cada.
- Um setor de som XA leva 4032 amostras (somando os canais). 37800 Hz estéreo usa 18,75 setores por segundo, ou seja,
  1 a cada 8. Mono ou 18900 Hz usa a metade.
- O resto é do vídeo: a 15 quadros/s com 37800 estéreo, **8,75 setores (~17,5 KB) por quadro**.
- No CD, o vídeo ocupa 150 setores de 2352 bytes por segundo: **~344 KB por segundo** de vídeo.

## Prova

- `VideoEditorTests`:
  - as regras: setores por quadro, mono, 650 MB, tamanho e quadros recusados;
  - dividir, aparar, ímã, desfazer de um arrasto, copiar e colar;
  - o `.srt` com marcas e milissegundos, importado numa entrada só do desfazer;
  - texto no tempo certo, com entrada suave;
  - o AVI: o tamanho bate com o cabeçalho, tem 30 quadros e o FFmpeg lê 2,0 s.
- Com o FFmpeg neste computador:
  - o vídeo gerado do Studio volta **igual, pixel a pixel**, com o corte de 1 s;
  - o PNG transparente cobre só o quadrado;
  - o som mistura, e o volume de 50% dá a metade;
  - o GIF de 1 s repete até 3 s.
- Com o FFmpeg e o psxavenc: a edição vira `.STR` no build, com 28 a 30 quadros de 30 (o psxavenc pode deixar o
  último de fora: a cartela de 60 quadros vira 58, como já mostrava o STRTEST). Rodar o build de novo sem mudar
  nada não converte; mudar o texto muda a impressão digital.
- `VideoEditorUiTests`: abrir a aba não cria arquivo; edição nova; título pelo inspetor (gravado); `.srt`; a imagem
  é copiada para `edits/media`; foto `editor_video.png`.
- O jogo toca o `.STR` com o `fmv.c` de sempre: STRTEST no emulador, ver [VIDEO_FMV.md](VIDEO_FMV.md).

## Limites conhecidos

- O FFmpeg e o psxavenc não vão no git (`tools/ffmpeg`, `tools/psxavenc`): sem o FFmpeg, só legendas e títulos
  aparecem; sem o psxavenc, o build não converte.
- O som da prévia usa o tocador do Windows (WAV na memória). A sincronia é pelo relógio do Studio e serve para
  conferir, não para cortar no quadro exato.
- Letra pequena pode borrar um pouco na compressão do MDEC: use fontes de 12 px ou mais nos vídeos.
- Transição entre dois pedaços: use dois pedaços sobrepostos em faixas diferentes, com saída suave no de baixo e
  entrada suave no de cima (dissolver).

## Referências

- MLT, a base do Shotcut e do Kdenlive: <https://mltframework.org>. A ideia de faixas, pedaços com corte de origem e
  mistura por transparência vem daí; o código aqui é próprio.
- FFmpeg (LGPL): <https://ffmpeg.org>.
- psxavenc (PSn00bSDK): converte para `.STR`/XA.
- SubRip `.srt`: o formato de legenda mais comum.
