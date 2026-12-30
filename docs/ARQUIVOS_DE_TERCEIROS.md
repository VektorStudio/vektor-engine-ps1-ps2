# Arquivos de terceiros guardados nas engines (07/11/2026)

Cópia local vinda de `<LOCAL_BACKUP_DIR>` e do GitHub, para não depender de `Downloads` nem do backup.

**Nada disso vai para o git** (`.gitignore`) nem para o disco dos jogos. Por isso, um clone novo não traz estas pastas; este documento diz de onde cada uma veio. As referências não são executadas nem copiadas para o código das engines.

## O que as engines usam

| Pasta | O que é | Origem |
|---|---|---|
| `tools/toolchains/ps1/` | GCC 12.3.0 `mipsel-none-elf`, o compilador do PS1. Tinha sumido de `Downloads` | `Compactados/gcc-mipsel-none-elf-12.3.0-windows.zip` |

O `ToolchainManager`, o `tools/verify/verify.py` e o `tools/env.ps1` procuram nesta pasta.

**Dentro da bancada do PS2 (13/11/2026):**
- **A fonte do menu** (`engines/ps2/bancada/src/fonte_bancada.c`): o atlas da PT Sans Bold, da ParaType, licença SIL
  OFL 1.1 (`tools/fonts/ptsans/OFL.txt`). O gate põe o `FONTE_PT_SANS_OFL.txt` ao lado do `BANCADA.ELF`, na pasta do
  pendrive.
- **A biblioteca `elf-loader` do ps2sdk** (AFL-2.0): abre os apps da aba Ferramentas.
- **A fonte da bancada do PS1** (`projects/MeuJogoPS1/bancada/fonte_bancada_ps1.c`, BC15): a mesma PT Sans Bold (SIL
  OFL 1.1), em tamanho 11 e 4 bits, gerada por `tools/bancada/fonte_ps1.py`.
- **O que veio das ferramentas entregues pelo usuário** (13/11/2026; uso pessoal, decisão dele; o inventário em
  `docs/bancada/INVENTARIO_FERRAMENTAS.md`). O comportamento foi reescrito dentro da bancada; nada foi copiado inteiro.
  - **O padrão do `rom0:TESTMODE` para a RDRAM:** do PS2 RDRAM Test (krat0s, sem licença declarada), com a permutação
    dos endereços, a sequência dos valores e o mapa por canal e faixa.
  - **A consulta da temperatura do Mechacon (0x03/0xEF):** do PS2Temps; o comando vem da libxcdvd do PS2Ident, do SP193.
  - **A ideia do teste de velocidade do pendrive:** do PS2 RW Speed (OPL, AFL-3.0).
  - **Os tipos de padrão de vídeo (PLUGE, borda, nitidez):** do 240p Test Suite (GPL). São desenhados pela bancada do
    PS1; o EXE dele não é usado.

## As ferramentas do disco da bancada do PS1 (BC25, 14/11/2026)

O usuário entregou `Downloads/ps1 toolsss` (extraído em `<LOCAL_PS1_TOOLS_DIR>`) e liberou, para **uso pessoal**,
pôr tudo no disco da bancada do PS1, inclusive o material da Sony ("Pode copiar tudo"). O
`tools/bancada/ferramentas_ps1.py` copia os programas para `projects/MeuJogoPS1/bancada/ferramentas_locais/`, uma pasta
**ignorada pelo git**. O Makefile põe essa pasta no disco, e o menu Ferramentas abre cada programa. Nada disso vai para o
repositório, e o disco montado com ela não deve ser distribuído.

| Programa | De onde | Licença |
|---|---|---|
| `ANALOG.EXE` | O `PSX.EXE` do Analog Controller Service Disc (Europa), da Sony | Proprietária (Sony); uso pessoal, decisão do usuário |
| `PSXTEST.EXE` | psxtest, Haunted, 2012 (feito com o Psy-Q) | Sem licença declarada; uso pessoal |
| `RRTEST.EXE`, `RRLITE.EXE`, `VERIFY.BIN`, `README.TXT` | RetroRegen PS1 Test 0.1.23, tirados da imagem do disco dele | Gratuita: pode copiar para os próprios discos, só sem modificar (a licença vai junto: `RRLICENS.TXT`) |
| `JOYMON.EXE` (BC25d) | joymon (o `monitor/monitor.S`), montado do fonte com o mipsel-none-elf do projeto; o `<regdef.h>` que ele pede é o `tools/bancada/inc/regdef.h`, escrito no projeto | WTFPL |
| `PT_BENCH.EXE`, `PT_TRIAN.EXE`, `PT_TRANS.EXE`, `PT_STERE.EXE` (BC25d) | ps1-tests, a versão pronta build-158 (`tests.zip` da página de versões do JaCzekanski/ps1-tests, baixada em 14/11 com o aval do usuário): os testes que mostram na tela ou tocam (os outros só escrevem no TTY; o `cdrom/terminal` fica de fora porque manda qualquer comando ao leitor) | MIT |
| `ferramentas_locais/debugger/monitor.bin` e `patch.bin` (BC25d, fora do disco) | PSn00b-Debugger, o lado do console, montado com o armips 0.11.0 (baixado em 14/11 com o aval do usuário); vai pelo cabo serial com o LITELOAD 1.3 | GPL-3 (uso pessoal da bancada); o armips é MIT |
| A área de sistema do disco (DT-480) | o `monitor/licensee.dat` do joymon (a licença e o logo europeus, 12 setores), completado para 16 setores | O arquivo vem no repositório do joymon (WTFPL); o conteúdo é da Sony; uso pessoal, decisão do usuário (14/11: "Pode copiar tudo") |

O resto da pasta (os SDKs, a Technical Reference, os disquetes, o YEDS-18 de áudio e os testes abertos em código) está
inventariado no BC25 da fila.

## Referências do PS1: `engines/ps1/terceiros/`

> **24/11/2026:** para liberar o C: (o usuário: "Sim, tudo"), o conteúdo desta pasta (1,3 GB, fora do git) foi movido
> para `<LOCAL_REFS_DIR>\ps1_terceiros`, com as mesmas subpastas. As pastas da tabela abaixo estão lá.

| Pasta | O que é | Licença |
|---|---|---|
| `psxsplash/psxsplash`, `splashedit`, `splashedit-ng` | Runtime e editores, baixados do GitHub | MIT |
| `psxsplash/docs`, `psxsplash.github.io` | Documentação e site | Não declarada no GitHub |
| `QtMeshEditor` | Editor de malhas, do GitHub | MIT |
| `referencias/ps1-bare-metal-main`, `PS-GTE-master`, `OTEditor-main`, `OmegaTech-main`, `MemcardRex-1.8-1` | Exemplos e ferramentas | Sem arquivo de licença na raiz: conferir antes de qualquer uso |
| `referencias/psyqo-madnight-engine-main` | Engine com psyqo | LGPL |
| `referencias/ps1-tests` | Testes de hardware (a pasta `tests` do backup) | Licença não conferida |
| `referencias/psxdev.net-no-dl-10-2020`, `LIBREF46_jp2` | Cópia de site e manual digitalizado | Só leitura local |
| `shaders_visual_ps1/` | `PsxFX-master`, `psx_retroshader-master`, `URP-PSX-master`, `Unity-HDRP-PSX-Effects-main` | MIT nos três últimos; `PsxFX` sem licença na raiz |

## Referências do PS2: `engines/ps2/terceiros/referencias/`

| Pasta | Licença |
|---|---|
| `OpenKh-master` | Apache-2.0 |
| `AthenaEnv-main`, `tyra-master`, `ps2-tim2-tool-main`, `TM2Toolkit-main`, `ps2sdk-ports-master`, `PS2Docs-main` | Sem arquivo de licença na raiz: conferir antes de qualquer uso |

## O que ficou de fora, de propósito

| No backup | Motivo |
|---|---|
| `PSYQ_SDK`, `psyq-4.7-converted-full.7z`, `PlayStation 2 July 2005 SDK` | SDKs proprietários da Sony; o projeto é todo sobre PSn00bSDK e ps2sdk |
| `Renderware Studio`, `RW310.7z`, `renderware-studio-*.zip` | Proprietários |
| `GrandChase-main.zip` | Regra do projeto: nunca usar nomes, arte ou tabelas dele |
| `Silent Hill - Characters`, Zelda, ISOs, `APRIL_MAD` | Arte e jogos de outros |
| Instalador do PCSX2, sons e pacotes de arte | Não são parte das engines; os pacotes de arte têm fluxo próprio (`biblioteca/`) |
| Pastas pessoais, de faculdade, máquinas virtuais, Kali e o restante | Sem relação com as engines; **não foram abertas** |
