<div align="center">

# VEKTOR ENGINE
## Documentação Técnica Completa

**Engine, ferramentas e jogo de referência para Sony PlayStation (PS1)**
Hardware · Arquitetura · Módulos · Formatos de dados · Verificação

Versão 3.0.0-dev · Outubro de 2026

*Cada afirmação sobre o hardware foi conferida na documentação da Sony ou no psx-spx; cada afirmação sobre o código foi conferida no próprio código. Onde algo não está implementado ou não foi comprovado, o texto diz.*

</div>

---

## Sumário

**Parte I — Introdução**
1. [O que é o projeto](#1-o-que-é-o-projeto)
2. [Princípios que guiam o código](#2-princípios-que-guiam-o-código)
3. [Como este documento está organizado](#3-como-este-documento-está-organizado)

**Parte II — O hardware do PlayStation**
4. [Visão geral e mapa de memória](#4-visão-geral-e-mapa-de-memória)
5. [CPU MIPS R3000A](#5-cpu-mips-r3000a)
6. [GTE — o coprocessador de geometria](#6-gte--o-coprocessador-de-geometria)
7. [GPU — o processador de vídeo](#7-gpu--o-processador-de-vídeo)
8. [SPU — o processador de som](#8-spu--o-processador-de-som)
9. [CD-ROM, formatos de disco e licença](#9-cd-rom-formatos-de-disco-e-licença)
10. [MDEC — o decodificador de vídeo](#10-mdec--o-decodificador-de-vídeo)
11. [Timers, DMA e interrupções](#11-timers-dma-e-interrupções)
12. [Controles e memory card](#12-controles-e-memory-card)
13. [BIOS e kernel](#13-bios-e-kernel)

**Parte III — A engine, módulo por módulo**
14. [Arquitetura geral e fluxo de ponta a ponta](#14-arquitetura-geral-e-fluxo-de-ponta-a-ponta)
15. [Módulo Studio](#15-módulo-studio-srcps1enginestudio)
16. [Módulo Core](#16-módulo-core-srcps1enginecore)
17. [Módulo CLI](#17-módulo-cli-srcps1enginecli)
18. [Módulo SDK](#18-módulo-sdk-sdk)
19. [Módulo Jogo de referência](#19-módulo-jogo-de-referência-projectsmeujogops1)
20. [Módulo Runtime de demonstração](#20-módulo-runtime-de-demonstração-runtime)
21. [Módulo Ferramentas](#21-módulo-ferramentas-tools)

**Parte IV — Dados e formatos**
22. [Formatos de arquivo e layout do disco](#22-formatos-de-arquivo-e-layout-do-disco)

**Parte V — Qualidade e verificação**
23. [A esteira de gates e os autotestes](#23-a-esteira-de-gates-e-os-autotestes)

**Parte VI — Limites**
24. [O que não existe e o que está pendente](#24-o-que-não-existe-e-o-que-está-pendente)

**Apêndices**
A. [Glossário](#apêndice-a--glossário) · B. [Referências](#apêndice-b--referências) · C. [Endereços de E/S usados pela engine](#apêndice-c--endereços-de-es-usados-pela-engine)

---

# Parte I — Introdução

## 1. O que é o projeto

Um conjunto de ferramentas para **criar jogos que rodam num PlayStation 1 de verdade** (e no emulador DuckStation, usado nos testes):

| Peça | Linguagem | Papel |
|---|---|---|
| **Studio** | C# (Avalonia) | Interface gráfica: projetos, salas, ativos, código, build, emulador, painéis didáticos |
| **Core** | C# (.NET 8) | Biblioteca com a lógica de verdade: build, conversores de formato, geradores de código, validadores |
| **CLI** (`ps1cli`) | C# | Os mesmos recursos pela linha de comando, com saída `--json` para automação e IA |
| **SDK** | C e assembly MIPS | Biblioteca do console (subconjunto clean-room do PSn00bSDK): GPU, GTE, SPU, CD, BIOS |
| **Jogo de referência** | C99 | `projects/MeuJogoPS1`: um jogo completo que exercita a engine e serve de modelo para projetos novos |
| **Ferramentas** | Python | Masterizador de CD, esteira de verificação, busca na documentação (RAG) |

O suporte a PS2 está fora do escopo (o material antigo está arquivado).

## 2. Princípios que guiam o código

1. **Prova antes de "pronto".** Uma função só é considerada pronta quando passa no gate correspondente de `python tools/verify/verify.py`. `SKIP` não é aprovação.
2. **Nada simulado como se fosse real.** O projeto já teve muitas "fachadas" (código que devolvia sucesso sem fazer nada); elas foram removidas e o gate `antifake` impede que voltem. Painéis que são só cálculo no PC estão marcados como **Material didático** no Studio.
3. **Valores de hardware vêm de fonte.** Sony (manuais e bibliotecas oficiais) e psx-spx. Valores "artísticos" (presets de neblina, por exemplo) são declarados como tal.
4. **Sem ponto flutuante no console.** O R3000A não tem FPU; o jogo compila com `-msoft-float -Werror` e usa ponto fixo (4096 = 1,0 na maioria das contas).
5. **Sem alocação dinâmica no laço do jogo.** Memória reservada no início (arenas, buffers estáticos).

## 3. Como este documento está organizado

A Parte II explica o hardware na medida em que a engine o usa. A Parte III descreve cada módulo no formato **O que faz · Onde está · Para que serve · Por que é necessário**. A Parte IV descreve os formatos de arquivo, a V explica como tudo é comprovado e a VI lista os limites. Para um tutorial, veja [GUIA_PASSO_A_PASSO.md](GUIA_PASSO_A_PASSO.md); para comandos, [MANUAL_DE_USO.md](MANUAL_DE_USO.md).

---

# Parte II — O hardware do PlayStation

## 4. Visão geral e mapa de memória

| Componente | Capacidade | Observação |
|---|---|---|
| CPU MIPS R3000A | 33,8688 MHz | Sem FPU; com GTE como coprocessador 2 |
| RAM principal | 2 MB | O programa do jogo fica a partir de `0x80010000` (os primeiros 64 KB são do kernel) |
| Scratchpad | 1 KB | RAM rápida dentro da CPU, em `0x1F800000` |
| VRAM | 1 MB | 1024 × 512 pixels de 16 bits, dividida entre telas, texturas e paletas |
| Sound RAM | 512 KB | Amostras ADPCM, área de reverb |
| BIOS (ROM) | 512 KB | Em `0xBFC00000`; contém o kernel e as funções de arquivo, eventos e memory card |
| CD-ROM | 2x | 75 setores/s em 1x, 150 em 2x |

O mesmo endereço físico aparece em três "janelas": KUSEG (`0x00000000`), KSEG0 (`0x80000000`, com cache) e KSEG1 (`0xA0000000`, sem cache). Os registradores de E/S ficam a partir de `0x1F801000` (o SDK usa o espelho sem cache `0xBF801000`).

## 5. CPU MIPS R3000A

- **Pipeline e delay slots:** a instrução logo após um desvio sempre executa (*branch delay slot*), e o resultado de uma carga da memória só pode ser usado uma instrução depois (*load delay slot*). O compilador cuida disso no código C; em assembly inline é preciso cuidado (é por isso que os acessos desalinhados da engine usam uma `struct packed` em vez de assembly escrito à mão).
- **Cache de instruções de 4 KB;** não há cache de dados utilizável: no lugar dele existe o **scratchpad** de 1 KB.
- **Acesso desalinhado:** `LW`/`SW` num endereço que não é múltiplo de 4 geram exceção. O correto é o par `LWL`+`LWR` (leitura) ou `SWL`+`SWR` (escrita). Na engine: `Ps1_LoadU32Unaligned`/`Ps1_StoreU32Unaligned` em `projects/MeuJogoPS1/include/ps1_opt.h` (autoteste `UNALIGNTEST`).
- **COP0** controla exceções e interrupções; o SDK e a BIOS cuidam disso (seções críticas `EnterCriticalSection`/`ExitCriticalSection`).

## 6. GTE — o coprocessador de geometria

A GTE (coprocessador 2) faz as contas 3D em ponto fixo, muito mais rápido que a CPU.

**Formatos mais usados:** matriz de rotação em 1.3.12 (4096 = 1,0); translação de 32 bits; `H` (distância da tela) de 16 bits; `OFX/OFY` (centro da tela) em 16.16.

**Instruções usadas pela engine:**

| Instrução | O que faz | Onde é usada |
|---|---|---|
| `RTPS` / `RTPT` | Transforma e projeta 1 ou 3 vértices; também calcula o fator de neblina `IR0` | `RotTransPers*` (SDK e `ps1_libgte.c`) |
| `NCLIP` | Produto vetorial 2D: descarta faces de costas | `RotTransPers4` |
| `AVSZ3` / `AVSZ4` | Média de profundidade para a Ordering Table | idem |
| `DPCS` | Mistura uma cor com a cor distante pelo `IR0` (neblina) | `Atmosphere_FogColor` |

**Neblina (depth cueing):** a cada `RTPS/RTPT` a GTE calcula `IR0 = ((((H·20000h/SZ)+1)/2)·DQA + DQB) / 1000h`, limitado a 0..4096 (psx-spx). Com `DQA` (formato 1.7.8) e `DQB` (24 bits de fração) calculados pela fórmula `SetFogNearFar` da Sony, `IR0` vale 0 na distância *near* e 4096 na *far*, linear em 1/Z. A divisão `H/SZ` **satura** em `1FFFFh` quando `SZ < H/2`: por isso *near* deve ser pelo menos `H/2`. A cor distante fica em `RFC/GFC/BFC` (cor × 16). Na engine: `projects/MeuJogoPS1/src/atmosphere.c` (autoteste `ATMOTEST`) e `src/Ps1Engine.Core/Silicon/Ps1GteDepthQueuing.cs` (painel do Studio e testes).

**Campo de visão:** `H = (largura/2) / tan(FOV/2)`. Com 320 pixels, `H = 256` dá ~64°; FOV 42° dá `H ≈ 417`.

## 7. GPU — o processador de vídeo

- **VRAM** de 1024 × 512 pixels de 16 bits (5 bits por cor + 1 bit "STP"). O jogo usa dois quadros de 320 × 240 (*double buffering*) e o restante para texturas, paletas (CLUT) e a fonte da BIOS.
- **Ordering Table (OT):** lista encadeada de primitivas indexada pela profundidade; a GPU desenha da mais longe para a mais perto (algoritmo do pintor). O DMA da GPU percorre a lista sozinho.
- **Primitivas:** polígonos de 3/4 vértices (lisos, Gouraud, texturizados), linhas, retângulos/sprites e comandos de ambiente (página de textura, janela de textura, área de desenho, offset).
- **Regras de pixel** (conferidas no DuckStation pelo autoteste `FOGTEST`):
  - polígonos **não desenham** a última coluna e a última linha;
  - semitransparência (bit ABE): `ABR 0 = B/2+F/2`, `1 = B+F`, `2 = B−F`, `3 = B+F/4` (B = fundo, F = primitiva);
  - em primitiva texturizada, o texel `0000h` é transparente, e a semitransparência só vale para texels com o bit 15 (STP) ligado. Preto com STP (`8000h`) é preto opaco quando a primitiva não é semitransparente.
- **Texture window (GP0 E2h):** repete uma região da textura; campos de máscara e offset em passos de 8 texels: `Texcoord = (Texcoord AND NOT(Máscara·8)) OR ((Offset AND Máscara)·8)`.
- **Cache de textura:** 2 KB; cobre 64×64 texels em 4 bits, 32×64 em 8 bits e 32×32 em 15 bits. Primitivas que saltam entre blocos ficam mais lentas.

## 8. SPU — o processador de som

- **24 vozes** independentes, saída a 44,1 kHz, amostras em **SPU-ADPCM** (blocos de 16 bytes = 28 amostras; byte 0 = shift/filtro, byte 1 = flags).
- **Flags do bloco:** bit 0 = *Loop End* (pula para o endereço de repetição), bit 1 = *Repeat* (sem ele, a voz entra em release e silencia), bit 2 = *Loop Start*. Toda amostra precisa de um bloco com *Loop End*, senão a voz continua tocando o que estiver depois na Sound RAM.
- **Pitch:** registrador de 16 bits com 4096 = 44,1 kHz; para uma amostra gravada a `taxa` Hz tocar na velocidade natural, `pitch = taxa × 4096 / 44100` (22.050 Hz → 2048).
- **Transferência por DMA** em blocos de 64 bytes.
- **Reverb:** uma área no topo da Sound RAM com tamanho oficial por modo (Room 9.920 bytes … Echo/Delay 98.368 bytes) e 32 registradores de configuração.
- **Áudio de CD** (CD-DA e XA) entra no mixer da SPU com volume próprio.

Na engine: `projects/MeuJogoPS1/src/spu_audio.c` (autotestes `SPUTEST`, `REVERBTEST`, `SFXLOAD`, `SFXTEST`), `src/Ps1Engine.Core/Audio/SpuReverbPresets.cs`, `src/Ps1Engine.Core/Assets/Audio/VagAdpcmEncoder.cs`.

## 9. CD-ROM, formatos de disco e licença

- **Setor bruto de 2352 bytes.** Dados em **Mode 2 Form 1** (2048 bytes úteis + EDC/ECC para correção de erros) ou **Form 2** (2324 bytes, só EDC; usado em áudio XA e vídeo).
- **Velocidade:** 1x = 75 setores/s; 2x = 150 setores/s (≈ 300 KB/s de dados Form 1, 348,6 KB/s em Form 2).
- **Sistema de arquivos ISO9660** com nomes 8.3 (`ARQUIVO.EXT;1`); o `SYSTEM.CNF` diz qual executável dar boot.
- **Áudio XA:** ADPCM intercalado entre setores de dados (37,8 ou 18,9 kHz).
- **CD-DA (Red Book):** faixas de áudio comuns de CD, depois da faixa de dados. A primeira faixa de áudio tem 2 s de pregap; a duração mínima de uma faixa é 4 s. Comandos usados pela engine: `CdlGetTD` (início da faixa no sumário do disco; só minuto:segundo), `CdlSetmode` com `CdlModeDA|CdlModeAP`, `CdlSetloc`, `CdlPlay` **sem parâmetro** (o parâmetro de faixa é ignorado logo após ligar o console e não é suportado por alguns emuladores), `CdlGetlocP` (posição pelo subcanal Q) e o aviso `CdlDataEnd` no fim da faixa.
- **Área de sistema (setores 0–15):** setor 4 com o texto de licença, setores 5–11 com o logotipo "PS"; é o conteúdo do `LICENSEx.DAT` que a Sony entrega aos licenciados. Algumas BIOS comparam o logotipo byte a byte.
- **Proteção:** discos prensados têm um sinal "SCEx" no *wobble* que um gravador comum não grava. CD-R só dá boot em console com modchip.

Na engine: `tools/cdrom_master.py` (masterizador), `projects/MeuJogoPS1/src/cd_audio.c` (música, autoteste `CDDATEST`), `projects/MeuJogoPS1/src/cd_stream.c` e `assets.c` (leitura).

## 10. MDEC — o decodificador de vídeo

Decodifica macroblocos comprimidos (DCT + RLE, parecido com JPEG) de vídeos `.STR`, alimentado e lido por DMA (canais 0 e 1). **A engine ainda não tem encoder nem player de STR real** (há só estimativa de setores; o encoder falso foi removido). Painel didático: "Cinema STR & MDEC".

## 11. Timers, DMA e interrupções

- **Timers (root counters):** três contadores de 16 bits. Timer 0: clock do sistema ou do pixel; **Timer 1: clock do sistema ou Hblank** (uma contagem por linha de vídeo: 263 por quadro NTSC, 314 PAL); Timer 2: clock do sistema, com divisão opcional por 8. O SDK deixa o Timer 1 em Hblank e o `VSync()` depende dele; a engine **só lê** esse contador para medir custo em linhas (`ps1_profiler.h`, autoteste `RASTERTEST`).
- **DMA:** 7 canais (0 MDEC entrada, 1 MDEC saída, 2 GPU, 3 CD-ROM, 4 SPU, 5 PIO, 6 limpeza de OT). O registrador `DICR` (`1F8010F4h`) liga as interrupções por canal; as flags (bits 24–30) são limpas escrevendo 1 nelas, e o bit 31 é só leitura.
- **Interrupções** (`I_STAT` `1F801070h` / `I_MASK` `1F801074h`): 0 VBlank, 1 GPU, 2 CD-ROM, 3 DMA, 4–6 Timers, 7 controle/memory card, 8 SIO, 9 SPU, 10 PIO.

## 12. Controles e memory card

- **Controles:** protocolo serial; cada tipo se identifica (digital `41h`, NeGcon `23h`, mouse `12h`). O jogo usa o driver da BIOS (`InitPAD`/`StartPAD`), que preenche um buffer a cada quadro.
- **Memory card:** 128 KB = 16 blocos de 8 KB (o bloco 0 é o diretório), cada bloco com 64 *frames* de 128 bytes. O save começa com o cabeçalho "SC" (ícone 16×16 de 16 cores e título em Shift-JIS de até 32 caracteres; só os caracteres permitidos pelas regras de certificação da Sony). O nome do arquivo segue a região e o código do produto (ex.: `BASLUS-00000MEUJOGO`).

Na engine: `projects/MeuJogoPS1/src/memcard.c` (autotestes `MCTEST`, `MCDIR`), `src/Ps1Engine.Core/Assets/Save/MemoryCardFormat.cs`, `tools/verify/memcard_check.py`.

## 13. BIOS e kernel

- Funções chamadas pelas tabelas **A0**, **B0** e **C0** (o número da função vai em `$t1`). Exemplos usados: `open/read/write/close` (arquivos em `bu00:` e `cdrom:`), `firstfile/nextfile/erase` (listar e apagar saves), `InitPAD`, eventos (`OpenEvent`, `WaitEvent`...).
- **Eventos:** classe (hardware `F0000000h + n`, timers `F2000000h + n`, BIOS `F4000000h + n`), especificador (`EvSpIOE`, `EvSpERROR`...) e modo (`EvMdINTR` / `EvMdNOINTR`). As 19 constantes `EvSp*` oficiais estão em `sdk/include/psxapi.h`.
- **PCDRV:** acesso a arquivos do PC por instruções `break` interceptadas por depurador ou emulador (DuckStation: opção PCDrv). Protótipos em `sdk/include/psxapi.h`. Só para builds de desenvolvimento.

---

# Parte III — A engine, módulo por módulo

## 14. Arquitetura geral e fluxo de ponta a ponta

```
 Studio (C#) ──┐                         ┌── ps1cli (C#, --json)
               └──────► Ps1Engine.Core ◄─┘
                         │ 1. gera dados (salas, menu, créditos, save)
                         │ 2. valida e copia assets para cd/ASSETS (nomes 8.3)
                         │ 3. make all iso:
                         │      mipsel-none-elf-gcc → ELF → elf2exe → PS-X EXE
                         │      tools/cdrom_master.py → game.bin + game.cue
                         │      (+ faixas de música e área de sistema)
                         │ 4. confere output.map, EXE e imagem de CD
                         ▼
                 DuckStation (BIOS real) ── TTY ──► tools/verify/emulator.py
```

## 15. Módulo Studio (`src/Ps1Engine.Studio/`)

| Submódulo | O que faz · Onde · Para que serve · Por que é necessário |
|---|---|
| Janela principal | `MainWindow.axaml` + arquivos `partial` por tema (`MainWindow.Build.cs`, `MainWindow.Salas.cs`, `MainWindow.Silicio.cs`...). É a porta de entrada para quem não quer usar a linha de comando |
| Build & Run (F5) | `MainWindow.Build.cs` → `Ps1ProjectBuilder`. Encadeia salvar → grafo de salas → assets → `make all iso` → emulador, parando no primeiro erro com a mensagem real |
| Grafo de Salas | `MainWindow.Salas.cs`. Edita salas, portais, reverb, música e **atmosfera**; grava `world_rooms_data.c` pelo `WorldRoomsCodegen`. Persistido em JSON por projeto |
| Ateliê de Ativos | `MainWindow.Ativos.cs` / `MainWindow.Malhas.cs`. Conversão de imagens, malhas e áudio para os formatos do PS1 |
| Editor C/C++ | `MainWindow.EditorCodigo.cs`. Edição do código do jogo com build real |
| Inspetores (F7–F10) | `MainWindow.Silicio.cs`. **Material didático:** calculadoras de colisão, quatérnios, neblina, Sound RAM, DMA, memory card, XA, STR, cache, controles, PAL/NTSC e reverb. Cada aba tem uma caixa "📘 Material didático" dizendo o que ensina, que a conta roda no PC e onde está a implementação real |
| Game Director | `MainWindow.Director*.cs`. Autoria de introdução, menu, créditos e save. **Não auditado** (exportadores ainda sem teste no emulador, exceto o menu) |
| Emulador | `MainWindow.Emulador.cs`. Abre a imagem gerada no DuckStation |

## 16. Módulo Core (`src/Ps1Engine.Core/`)

| Pasta | Conteúdo · Para que serve · Prova |
|---|---|
| `src/Ps1Engine.Core/Build/` | `Ps1ProjectBuilder` (build real e validação do EXE/ISO/mapa de memória), `ToolchainManager` (acha e executa GCC, make, python, elf2exe), `ProjectTemplate` (novo projeto = cópia do jogo de referência), `ProcessRunner`. Testes `CliContractsTests`, `ToolchainManagerTests` |
| `src/Ps1Engine.Core/Assets/` | `AssetCdStager` (valida e copia para o CD com nomes 8.3), `AssetValidator` (TIM, TMD, VAG — incluindo as regras de bloco ADPCM do psx-spx), conversores `Textures/`, `Audio/` (WAV → VAG), `Compilers/` + `Model/` (OBJ → TMD), `Save/MemoryCardFormat` (título SJIS oficial, imagem de cartão). Testes `AssetPipelineTests`, `VagRoundTripTests`, `VagBlockRulesTests`, `MemoryCardFormatTests` |
| `src/Ps1Engine.Core/Audio/` | `SpuReverbPresets` (tabela oficial, igual à do jogo — conferido por teste), `Ps1VabSoundBank` |
| `src/Ps1Engine.Core/World/` | `WorldRoomsCodegen`: header canônico e tabela de salas (com o campo `atmosphere`). Testes `WorldRoomsCodegenTests`, `AtmospherePresetsTests` |
| `src/Ps1Engine.Core/Silicon/` | `Ps1GteDepthQueuing` (neblina no formato dos registradores), `Ps1AtmospherePresets` (espelho da tabela do jogo), `Ps1HardwareRegisters` (tabela de consulta) |
| `src/Ps1Engine.Core/Physics/`, `src/Ps1Engine.Core/MathFix/` | Colisão e quatérnios em ponto fixo; conferidos contra soluções independentes em `ReferenceMathTests` |
| `src/Ps1Engine.Core/CdRom/`, `src/Ps1Engine.Core/Controllers/` | Cálculos de apoio dos painéis (intercalação XA, escala PAL/NTSC, mapa da Sound RAM) |
| `src/Ps1Engine.Core/Director/` | Exportadores do Game Director (menu com teste de compilação MIPS; demais não auditados) |
| `src/Ps1Engine.Core/Common/` | Configuração (`EngineConfig`), constantes, plataforma |

## 17. Módulo CLI (`src/Ps1Engine.Cli/`)

`ps1cli toolchain | convert texture|audio|mesh | assets | build`, todos com `--json` (objeto com `success`, `exitCode`, `data`, `errors`). Serve para automação e agentes de IA; é necessário porque o Studio não é scriptável.

## 18. Módulo SDK (`sdk/`)

Subconjunto clean-room do PSn00bSDK (licença MPL-2.0), compilado por cada projeto com as próprias flags:

| Parte | Conteúdo |
|---|---|
| `sdk/include/psxgpu.h` + `psxgpu_*.c` | Primitivas, ambientes de desenho/exibição, OT, VRAM (`LoadImage`/`StoreImage`), `VSync` |
| `sdk/include/psxgte.h` + `inline_c.h` | Tipos (`SVECTOR`, `MATRIX`, `CVECTOR`), macros de instrução da GTE, seno/cosseno inteiros (`isin`: 4096 = 360°; `hisin`: 131072 = 360°) |
| `sdk/include/psxspu.h` + `psxspu_common.c` | Inicialização, transferência e registradores da SPU |
| `sdk/include/psxcd.h` + `psxcd_*.c` | Driver de CD: comandos, leitura, ISO9660, callbacks (`CdAutoPauseCallback`...) |
| `sdk/include/psxapi.h` + `psxapi_*.s` | Chamadas da BIOS (A0/B0/C0), eventos, arquivos, PCDRV |
| `sdk/include/hwregs_c.h` | Endereços de E/S (timers, DMA, GPU, SPU, CD) |

Correções feitas pela engine no SDK estão registradas em [DIVIDAS_TECNICAS.md](DIVIDAS_TECNICAS.md) (ex.: DT-57: constantes `EvSp*` e as funções `cd/firstfile/nextfile/erase/undelete`, que estavam declaradas sem implementação).

## 19. Módulo Jogo de referência (`projects/MeuJogoPS1/`)

| Arquivo | O que faz · Para que serve · Por que é necessário |
|---|---|
| `src/main.c` | Inicialização de todos os subsistemas, autotestes da esteira e laço principal (controle → lógica → OT → `DrawSync`/`VSync` → troca de buffer). Mede o custo do quadro em linhas (`PERF`) |
| `src/assets.c` | Lê TIM, HMD e os sons (VAG) **do CD** em tempo de execução e envia à VRAM/Sound RAM, conferindo a leitura de volta |
| `src/spu_audio.c` | Gerência da Sound RAM (blocos de 64 bytes), vozes (com roubo da voz mais baixa), pitch pela taxa real e reverb por sala |
| `src/cd_audio.c` | Música de CD: localiza a faixa (`CdlGetTD`), toca sem o parâmetro de faixa, repete no `CdlDataEnd`, faz fade/crossfade em ponto fixo |
| `src/cd_stream.c` | Leitura assíncrona de arquivos do CD para as arenas de sala |
| `src/scene_manager.c` | Arenas duplas de memória, transição entre salas (porta animada), troca de reverb, música e atmosfera |
| `src/world_rooms.c` + `src/world_rooms_data.c` | Runtime do grafo de salas (escrito à mão) + dados gerados pelo Studio |
| `src/atmosphere.c` | Neblina pela GTE, cor de fundo e campo de visão por sala (presets Limpo, Silent Hill, Resident Evil, MGS) |
| `src/fog_layer.c` | Camada de neblina em bitmap animada (semitransparência ABR, janela de textura, UV scroll). Pronta e testada; ainda não ligada a uma sala |
| `src/memcard.c` | Save e load pela BIOS em `bu00:` |
| `src/ps1_libgte.c` | Funções estilo Sony de geometria (o carregador de HMD foi arquivado em `_arquivado/hmd/`, DT-37) |
| `include/ps1_profiler.h`, `include/ps1_opt.h` | Profiler de raster; acesso desalinhado; tipos de ponto fixo |
| `Makefile` | `make all` (compila com `-Werror`), `make iso` (masteriza `cd/` + `music/*.wav` + `license/LICENSE*.DAT`) |
| `ps1_custom.ld` | Mapa de memória do executável (início em `0x80010000`) |

## 20. Módulo Runtime de demonstração (`runtime/`)

Demo mínima (cubo 3D com física em ponto fixo) usada para comprovar o SDK isoladamente: HAL de vídeo (`backend_ps1.c`), áudio, câmera e física. Também passa nos gates `runtime` e `emulator`.

## 21. Módulo Ferramentas (`tools/`)

| Ferramenta | Para que serve |
|---|---|
| `tools/cdrom_master.py` | Gera a imagem de CD: ISO9660 Mode 2 Form 1 com EDC/ECC, faixas CD-DA (`--audio-track`) e área de sistema com a licença do usuário (`--system-area`). 16 testes |
| `tools/verify/verify.py` | A esteira de gates (Parte V) |
| `tools/verify/emulator.py` | Liga o jogo no DuckStation em modo automático e lê o TTY |
| `tools/verify/memcard_check.py` | Validador independente do memory card gravado pelo emulador |
| `tools/docsearch/docsearch.py` | Busca (RAG, SQLite FTS5) em ~3 mil documentos: PDFs e textos da Sony, psx-spx, docs do projeto e headers. Comandos `index`, `search`, `show`, `docs` |
| `tools/elf2exe.exe` | Converte ELF em executável PS-X EXE |
| `tools/env.ps1`, `tools/env.sh` | Preparam o PATH da sessão |

---

# Parte IV — Dados e formatos

## 22. Formatos de arquivo e layout do disco

| Formato | Conteúdo | Gerado por | Lido por |
|---|---|---|---|
| **TIM** | Imagem 4/8/15 bits + paleta, com posição na VRAM | `TimTextureCompiler` (BMP → TIM) | `Assets_LoadTimToVram` |
| **TMD** | Malha (vértices, normais Q12, triângulos) | `TmdWriter` (OBJ → TMD) | `cd_stream.c` / salas |
| **VAG** | Cabeçalho big-endian (`VAGp`, tamanho, taxa) + blocos SPU-ADPCM | `VagAdpcmEncoder` (WAV → VAG) | `Assets_LoadGlobalSounds` |
| **HMD** | Modelo hierárquico | — | Arquivado (`_arquivado/hmd/`); personagens pelo sistema do Studio |
| **WAV de música** | PCM 16 bits 44,1 kHz | o usuário | `cdrom_master.py --audio-track` |
| **Save** | Bloco "SC" de 8 KB | `MemoryCardFormat` / `memcard.c` | BIOS |

**Layout do disco gerado:**

| Setores | Conteúdo |
|---|---|
| 0–15 | Área de sistema: zerada (0–11 Form 1, 12–15 Form 2) ou o `LICENSEx.DAT` do usuário |
| 16 / 17 | Descritor de volume (`PLAYSTATION`) / terminador |
| 18 / 19 | Path tables L e M |
| 20+ | Diretórios e arquivos (`SYSTEM.CNF`, `MAIN.EXE`, `ASSETS/...`) |
| depois | Para cada música: 150 setores de pregap + amostras (mínimo 300 setores) |

---

# Parte V — Qualidade e verificação

## 23. A esteira de gates e os autotestes

`python tools/verify/verify.py all` executa:

| Gate | O que prova |
|---|---|
| `dotnet` | Studio, Core, CLI e testes compilam sem aviso; todos os testes xUnit passam |
| `pytools` | Testes das ferramentas Python (masterizador, harness) |
| `runtime`, `game` | Build do zero numa cópia limpa; EXE e imagem de CD válidos |
| `iso` | ISO9660 do PlayStation, BOOT válido, EDC correto, faixas de áudio coerentes |
| `assets` | Todos os TIM/TMD/VAG válidos (incluindo regras de bloco ADPCM) |
| `antifake` | Nenhum padrão de sucesso simulado no código |
| `docs` | Todo caminho citado nos documentos existe |
| `emulator` | Jogo e runtime dão boot e desenham no DuckStation, e o jogo imprime todos os marcadores abaixo |

**Autotestes que o jogo executa no emulador (marcadores TTY):** `CDTEST` (leitura de CD), `TEXLOAD` (textura na VRAM), `SPUTEST` (Sound RAM), `REVERBTEST`, `SFXLOAD`/`SFXTEST` (sons do CD, pitch), `CDDATEST` (música de CD e repetição), `MCTEST`/`MCDIR` (save, listagem e apagar pela BIOS; o `.mcd` é validado à parte), `ATMOTEST` (registradores e DPCS da GTE; a esteira recalcula DQA/DQB em Python), `RASTERTEST` (Timer 1), `UNALIGNTEST` (LWL/LWR/SWL/SWR), `FOGTEST` (ABR, STP, transparência, janela de textura) e a sonda de framebuffer (`FB_PROBE`). Qualquer `...() timeout` do SDK reprova.

---

# Parte VI — Limites

## 24. O que não existe e o que está pendente

- **PS2**, telemetria ao vivo do console no Studio, download automático da toolchain.
- **Vídeo STR:** sem encoder nem player real.
- **HMD:** o carregador usa um esqueleto padrão (DT-37).
- **Game Director:** exportadores de introdução, créditos e save ainda não auditados no emulador.
- **CD-DA:** repetição da **última** faixa do disco (fim do disco) não comprovada no emulador; `CdlGetTD` só tem precisão de 1 s.
- **Neblina em bitmap:** módulo pronto e testado, falta ligar a uma sala e a uma textura.
- **PCDRV:** protótipos prontos; não executado (o PCDrv do emulador está desligado).
- **Licença em console real:** não testado (depende de arquivo da Sony e de hardware com modchip).
- Funções novas aguardando debate: hot reload por PCDRV, lanterna (luz pontual), inspetor de cache de textura, preview de rasterização no Studio. Ver [ANALISE_PROMPTS.md](ANALISE_PROMPTS.md).

---

## Apêndice A — Glossário

| Termo | Significado |
|---|---|
| ABR | Modo de semitransparência da GPU (como misturar fundo e primitiva) |
| ADPCM | Compressão de áudio por diferenças; formato das amostras da SPU e do XA |
| CLUT | Paleta de cores de uma textura de 4 ou 8 bits |
| DPCS | Instrução da GTE que aplica a neblina a uma cor |
| EDC/ECC | Códigos de detecção/correção de erro de cada setor de dados |
| Form 1 / Form 2 | Tipos de setor Mode 2: com correção (2048 B) ou sem (2324 B) |
| H | Distância da tela na projeção da GTE (define o campo de visão) |
| Hblank | Intervalo de retorno horizontal (uma vez por linha de vídeo) |
| OT | Ordering Table: lista de primitivas por profundidade |
| Ponto fixo Q12 | Número inteiro em que 4096 representa 1,0 |
| Scratchpad | 1 KB de RAM rápida dentro da CPU |
| STP | Bit 15 do pixel/texel: liga a semitransparência daquele texel |
| TTY | Saída de texto do console (o `printf`), lida pela esteira |
| VRAM | Memória de vídeo de 1 MB |

## Apêndice B — Referências

- Sony Computer Entertainment: Run-time Library Reference/Overview (versões 4.4–4.7), headers oficiais (`KERNEL.H`, `LIBSPU.H`, `LIBCD.H`...), notas técnicas e BBS (indexados em `tools/docsearch/`).
- psx-spx (Martin Korth e colaboradores): `DocumentaçãoExterna/psx-spx/*.md` (GPU, GTE, SPU, CD-ROM, timers, DMA, kernel).
- PSn00bSDK (Lameguy64 e colaboradores), base do `sdk/`.
- Documentos do projeto: [MANUAL_DE_USO.md](MANUAL_DE_USO.md), [GUIA_PASSO_A_PASSO.md](GUIA_PASSO_A_PASSO.md), [DIVIDAS_TECNICAS.md](DIVIDAS_TECNICAS.md), [ANALISE_PROMPTS.md](ANALISE_PROMPTS.md), [LEITURA_DOCUMENTACAO_EXTERNA.md](LEITURA_DOCUMENTACAO_EXTERNA.md).

## Apêndice C — Endereços de E/S usados pela engine

| Endereço | Registrador | Uso na engine |
|---|---|---|
| `1F801070h` / `1F801074h` | I_STAT / I_MASK | Interrupções (SDK) |
| `1F8010A0h`… | DMA canal 2 (GPU) | Envio da OT (SDK) |
| `1F8010F4h` | DICR | ACK das interrupções de DMA (SDK) |
| `1F801110h` | Timer 1 (contagem) | Profiler de raster e `VSync` |
| `1F801800h`–`1F801803h` | CD-ROM | Driver de CD (SDK) |
| `1F801810h` / `1F801814h` | GP0 / GP1 | GPU (SDK) |
| `1F801C00h` + 10h·voz | Vozes da SPU | Volume, pitch (`1F801C04h`), endereços |
| `1F801DAAh` | SPUCNT | Liga SPU, áudio de CD, reverb |
| `1F801DC0h`–`1F801DFEh` | Reverb | Presets oficiais |
