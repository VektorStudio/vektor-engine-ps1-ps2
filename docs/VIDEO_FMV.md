# Vídeo gravado (FMV) no PS1

## O que é

O jogo pode tocar um vídeo de verdade, como as aberturas dos jogos de PS1. O vídeo fica no CD no formato **.STR**: imagem comprimida para o **MDEC** (o decodificador de vídeo do PS1) e som **XA**, intercalados.

Ele pode tocar em dois lugares:
- **na abertura**, depois do logo da BIOS e antes da tela de início;
- **numa cena**: no editor de cenas, o campo **Vídeo (FMV)** faz a cena tocar o vídeo no lugar das trilhas, com o mesmo gatilho (área, início do jogo ou antes do final).

## Ferramentas (baixadas com autorização em 2026-10-11)

| Ferramenta | Origem | Licença | Onde fica |
|---|---|---|---|
| `psxavenc` v0.3.1 (`psxavenc-windows.zip`, 4.650.713 bytes) | github.com/WonderfulToolchain/psxavenc | MIT | `tools/psxavenc/bin/psxavenc.exe` (não vai para o git, como a BIOS) |
| Biblioteca MDEC do PSn00bSDK (`mdec.c`, `vlc.c`, `vlc2.c`, `vlc.s`) | github.com/Lameguy64/PSn00bSDK, `libpsn00b/psxpress` | MPL-2.0 (a mesma do `sdk/`) | `sdk/src/psxpress_*` |

- O **psxavenc** converte o vídeo (MP4, AVI, MKV, MOV...: tudo que a FFmpeg dentro dele lê).
- Sem ele no computador, o build usa o `.str` que já estiver convertido em `assets/video/`.
- O jogo de exemplo traz o `.str` pronto.

## No Studio: aba 🎬 Vídeos (FMV)

**Lista dos vídeos:**
- **📂 Importar vídeo...** copia o arquivo para a pasta `videos/` do projeto.
- **📼 Vídeo gerado** é a abertura da Vektor Engine, feita pelo próprio Studio, sem direitos de terceiros.
- **🗑 Apagar** tira o vídeo do jogo. Um vídeo usado por uma cena não sai.

**Campos de cada vídeo:**
- nome curto (até 8 letras: vira `\ASSETS\VIDEO\<NOME>.STR` no CD) e nome;
- **tamanho:** 320x240, 320x224, 256x240 ou 160x112, sempre múltiplos de 16, porque o MDEC trabalha em blocos de 16x16;
- **quadros por segundo:** 10 a 30. 15 é o padrão dos jogos;
- **som XA:** 37800 Hz ou 18900 Hz, estéreo ou mono;
- **START pula**.

**Informação do vídeo convertido:** quadros, duração, setores de vídeo e de som, e quanto ocupa no CD.

**Outros controles:**
- **Vídeo de abertura:** escolhe o vídeo que toca ao ligar o jogo.
- **🎞 Converter tudo agora:** converte os vídeos que mudaram. O build (F5 / `ps1cli assets`) também faz isso.
- Um vídeo só é convertido de novo quando o arquivo de origem ou as opções mudam: o arquivo `<nome>.str.fonte` guarda a "impressão digital".

## Como o PS1 toca (`fmv.c`)

**Leitura do CD:**
- O CD lê em velocidade dupla (150 setores por segundo).
- A cada 8 setores, 1 é de som XA e 7 são de vídeo.
- Com o modo de tempo real (`CdlModeRT`), o **drive toca o som XA sozinho**, sem a CPU.
- Os setores de vídeo chegam ao jogo: cada um tem um cabeçalho de 32 bytes (pedaço n de m do quadro n) e 2016 bytes do quadro.

**Montar e decodificar o quadro:**
- O jogo junta os pedaços de cada quadro.
- A CPU descomprime o quadro (`DecDCTvlc`, com a ajuda da GTE).
- O MDEC decodifica em fatias de 16 pixels, que vão para a tela por DMA enquanto ele decodifica a próxima.

**Memória:**
- Os dois buffers de quadro (160 KB cada) usam as **duas arenas das salas** (256 KB cada).
- Durante o vídeo a sala não é desenhada; depois, a sala é carregada de novo do CD e a música dela volta.
- A abertura toca antes da primeira sala ser carregada.

**Diferenças em relação ao exemplo oficial (`strvideo`):**
- Um quadro fica pronto quando chega o **último** pedaço dele. O exemplo esperava o começo do quadro seguinte e perdia o último quadro.
- START ou X pula.
- Se o CD parar de entregar setores por 2 s, o vídeo acaba (tempo limite).

**O disco (`cdrom_master.py`):**
- Os arquivos `.STR`/`.XA` vêm em setores de 2336 bytes.
- Cada setor é gravado como está: **Form 1** (vídeo, com EDC e ECC) ou **Form 2** (som XA, só EDC), pelo subcabeçalho.
- No diretório, o tamanho é setores × 2048, como o mkpsxiso.

## Provas

- **`STRTEST OK`** no emulador (DuckStation), no jogo de exemplo e na Casa Fechada:
  - a abertura toca **58 de 58 quadros, 0 perdidos, 0 recusados**;
  - a cor de 4 pontos do último quadro, lida da VRAM depois do MDEC, bate com a do vídeo original calculada pelo Studio (diferença de 10/255);
  - foto em `tools/verify/saida/jogo_tela_video.png`.
- **`VideosTests`** (8 testes):
  - leitura e conferência do `.STR` (tamanho, subcabeçalho, pedaço faltando);
  - vídeo gerado (cantos fixos, AVI válido);
  - regras e argumentos do psxavenc;
  - C gerado (lista, abertura, conferência);
  - cena de vídeo;
  - conversão real pelo psxavenc (mudar de 15 para 10 quadros/s converte de novo; sem mudança, não converte);
  - pela interface: vídeo gerado, campos, importar, cena com vídeo e vídeo em uso que não sai.
- **`test_cdrom_master.py`:** um `.STR` com setores de vídeo (Form 1) e de som (Form 2) é gravado como está, com EDC certo; um tamanho errado ou um subcabeçalho errado são recusados.

## Som do vídeo: conferido pelo usuário

O **som XA** do vídeo vai direto do drive para a entrada de CD da SPU, e o teste automático não ouve o que sai no alto-falante. Em 2026-10-11 o usuário ouviu no emulador e confirmou: **o som toca normal**.
