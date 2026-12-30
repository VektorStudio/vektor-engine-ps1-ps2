# Análise dos prompts colados (Capítulo 5)

**Data:** 2026-10-10 · **Fontes de conferência:** Sony (Run-time Library Reference, KERNEL.H, LIBSPU.H, notas técnicas e BBS, indexados no RAG `tools/docsearch/docsearch.py`), psx-spx (`DocumentaçãoExterna/psx-spx/*.md`), código do repositório e execução no DuckStation (gate `emulator`).

**Como ler:** para cada item, **Existe?** (o que já havia no código), **Correto?** (conferido contra Sony/psx-spx), **Decisão** e **Prova**. "Implementado" só aparece com teste ou marcador do emulador; o resto está explicado.

## 0. Inconsistências gerais entre os prompts e o projeto

| # | Inconsistência | Decisão |
|---|---|---|
| G1 | Todos os prompts mandam editar `desktop_studio_c/` (Studio em C/Raylib: `gui.c`, `director_*.c`, `silicon_linter.c`, `Makefile`). **Essa pasta não existe**: o Studio é Avalonia/C# (`src/Ps1Engine.Studio`), e o Core em C# (`src/Ps1Engine.Core`). | Recursos de interface foram levados para o Studio C# quando úteis; caminhos inexistentes foram ignorados. |
| G2 | Vários prompts mandam criar módulos em `runtime/` (`gte_lighting.c`, `ps1_cdrom.c`, `ps1_gpu.c`, `ps1_animated_fog.c`...). O `runtime/` é só uma demo mínima (5 módulos, DT-19/21); o jogo de verdade é `projects/MeuJogoPS1`. | Tudo foi implementado no jogo, onde há gate no emulador. |
| G3 | Os prompts pedem "parar e pedir autorização" a cada etapa e "relatório com 99% de precisão". | Substituído pelas regras do `CLAUDE.md`: prova por gate (`verify.py`) e relatório honesto. Nenhum percentual inventado. |
| G4 | O documento-base de vários prompts ("Everything You Have Always Wanted to Know about the Playstation", Joshua Walker) declara mirar **75% de precisão** e que muito é "boato e dedução". | Toda afirmação foi conferida na Sony ou no psx-spx antes de virar código. |
| G5 | Presets de atmosfera aparecem duas vezes com valores diferentes (Silent Hill: cor 180,180,190 × 170,175,185; RE: 10,10,15 × 8,8,12; MGS: far 24 m × 26 m, cor 20,25,30 × 25,30,35). | Usada a versão **mais recente e detalhada** (o prompt "DQA/DQB"). São valores artísticos. |
| G6 | O enum de neblina em bitmap numerava `ADDITIVE = 0`, mas no hardware ABR 0 é **B/2+F/2**. | O enum do jogo segue o código ABR do hardware (sem conversão escondida). |

## 1. Prompt "pcdrv, eventos do kernel e memória desalinhada"

| Item | Existe? | Correto? | Decisão / prova |
|---|---|---|---|
| PCDRV `break 101h..107h` (PCinit/creat/open/close/read/write/lseek) | **Sim**, stubs em `sdk/src/psxapi_syscalls.s`, mas **sem protótipo em nenhum header** (inutilizável em C) | Sim (números e argumentos batem com os stubs) | **Implementado:** protótipos em `sdk/include/psxapi.h` com modos documentados; compila com `-Werror`. **Não executado:** precisa ligar o PCDrv no DuckStation (está `Enabled = false` na sua configuração; não alterei). "Hot reload" de TIM/TMD no Studio = função nova (**debate**). |
| Classes de evento F0/F2/F4, specs e modos | Sim (`psxapi.h`: `Desc*`, `Hw*`, `RCnt*`, `EvMd*`) | Sim | Faltavam specs: **implementado** (DT-57) — as 19 `EvSp*` do KERNEL.H, conferidas com o psx-spx. |
| Wrappers `OpenEvent`...`TestEvent` | Sim (syscalls B0) | — | Nada a fazer. |
| Root Counter 0 no pixel clock e 1 no Hblank "para benchmark" | O SDK já deixa o Timer 1 em Hblank (`ResetGraph`: `TIMER_CTRL(1) = 0500h`) e o `VSync()` depende dele | Sim (psx-spx, "Timers") | **Implementado** só leitura (`ps1_profiler.h`): reconfigurar o modo zeraria o contador e quebraria o `VSync`. Prova: `RASTERTEST OK 10 quadros = 2630 linhas (263 por quadro)` e `PERF cpu=17 linhas` no TTY. |
| LWL/LWR/SWL/SWR em `ps1_opt.h` | Não | O asm sugerido ignora o atraso de carga do R3000 | **Implementado** com struct `packed` (o GCC gera o par e cuida do atraso; conferido no disassembly). Prova: `UNALIGNTEST OK`. |

## 2. Prompts "Atmosfera / FOV / fundo infinito" e "DQA/DQB"

| Item | Existe? | Correto? | Decisão / prova |
|---|---|---|---|
| Fórmula `Gte_ComputeFogParameters` do prompt | O jogo tinha `GTE_SetupDepthCueing`/`DepthCueing` em CPU (sem uso) | **Não.** Ignora H e near, DQB "1.19.12" errado; o C antigo era linear em Z e misturava invertido | **Rejeitada.** Usado o `SetFogNearFar` da Sony (DQA 1.7.8, DQB 24 bits de fração). C antigo removido (**DT-61**). |
| Presets SH/RE/MGS + cor distante + cor de fundo | Não | Valores artísticos | **Implementado** em `atmosphere.c` com a GTE real (DQA/DQB/H/RFC-BFC + `DPCS`); campo `atmosphere` na sala (gerador do Core + botões no painel de salas do Studio). Prova: `ATMOTEST OK ... ir0_perto=0 ir0_longe=4096 perto=200,100,50 longe=170,175,185`, e a esteira recalcula DQA/DQB em Python e compara. |
| H a partir do FOV, `H = 160/tan(FOV/2)` | Não | Sim (FOV 45° → 386, 35° → 507) | **Implementado** sem float (`hisin/hicos`): FOV 42° → 415 (ideal 416,8). Teste C# `HFromFovFollowsTheProjection`. |
| "Fundo infinito imóvel" | Já é o comportamento do `DRAWENV.isbg` | Sim | **Implementado:** a cor de fundo vem da atmosfera da sala a cada quadro. |
| Lanterna (luz pontual com queda quadrática) | Não | Conceito válido; **fórmula com overflow** (`dx*dx` em Q16.16 passa de 32 bits a partir de ~0,7 m) e a GTE só tem luzes direcionais (luz pontual = conta por vértice na CPU) | **Não implementado** — função nova com custo de CPU: **debate**. |
| Card no Viewport 3D Raylib com sliders | Não existe Viewport Raylib | — | No Studio C#: painel de neblina já calcula DQA/DQB (DT-53) e o grafo de salas ganhou os presets. Sliders de FOV no viewport = **debate**. |

## 3. Prompt "12 capítulos" (Joshua Walker)

| Cap. | Pedido | Decisão |
|---|---|---|
| 1, 2, 5, 6 | Emuladores de CPU R3000A, COP0, GTE e MDEC dentro do Studio | **Rejeitado.** O projeto já arquivou simuladores parciais (DT-15/19/21); o papel de emulador é do DuckStation, que roda o jogo de verdade nos gates. Os fatos citados foram conferidos e estão certos (ex.: RTPS 15 ciclos, RTPT 23, saturação de Z em H/2). |
| 3 | DMA: MADR/BCR/CHCR, DPCR, DICR, ACK com `0x81000000` | Registradores já no SDK (`hwregs_c.h`). O **ACK do prompt está errado**: o bit 24 é a flag do canal 0 (write-1-to-clear), então `| 0x81000000` também limparia o canal 0, e o bit 31 é só leitura (psx-spx, "DICR"). O SDK já faz o certo (`base & 00FFFFFFh | 1 << (24+canal)`). **Nada a mudar.** |
| 4 | GPU: GP0/GP1, primitivas, modos E1–E6 | Já no SDK (`psxgpu.h`); 21 códigos de primitiva conferidos no capítulo 1. |
| 7 | SPU: 24 vozes, ADSR, registradores globais, presets de reverb | Já implementados; a tabela de reverb do prompt **confere** com a oficial (tamanhos 9920, 8000, 18496, 28640, 44512, 63168, 98368, 98368, 15360 e mBASE = 10000h − tamanho/8, ex.: Room FB28h). A fórmula de pitch "t = s·f/44100·4096" está mal escrita; o certo (taxa × 4096 / 44100) já está no jogo (DT-59). O "dt × 64,5 / 32,5" do delay **não foi encontrado** na Sony nem no psx-spx: não implementado. |
| 7.3 | VAG: bloco de 16 bytes, flags | Já no Core (`VagAdpcmEncoder`, `VagDecoder`). Ver a regra SPU-01 abaixo. |
| 8 | CD-ROM: 28 comandos, GetlocP, Test | Já no SDK (`psxcd.h`); usados de verdade no CD-DA (DT-54/55: `CdlGetTD`, `CdlGetlocP`, `CdlSeekP`). |
| 9 | Root counters | Ver o item do profiler acima. |
| 10 | SIO/controles: IDs 41h, 23h, 12h; 250 kHz | IDs conferidos no psx-spx (digital 41h, NeGcon 23h, mouse 12h). O driver de controle da BIOS já é usado (`InitPAD`). Painel "SPI" no Studio: **debate**. |
| 11 | Memory card: 'MC', XOR, 51h/52h/53h/A0h, título SJIS | Já implementado e validado no `.mcd` do emulador (`MemoryCardFormat`, `memcard_check.py`); título com a tabela oficial (DT-51). Editor de ícones animados: **debate**. |
| 12 | Tabelas A0/B0/C0 e "auditoria de 99%" | Stubs existem; faltavam `cd/firstfile/nextfile/erase/undelete` (DT-57, `MCDIR OK`). Nenhum percentual: os gates são a auditoria. |

## 4. Prompt "MMIO / SPU / DMA / Timers / linter"

| Item | Decisão |
|---|---|
| Encoder WAV→VAG com flags 06h/03h | Já existe (`VagAdpcmEncoder`); laço por bloco de 28 amostras já respeitado. |
| `Spu_CalculatePitchRegister` | Implementado no jogo como `SPU_PitchFromRate` (DT-59), comprovado por `SFXTEST OK pitch=2048`. |
| Painel MMIO no Studio com mapa de vozes "em tempo real" | O Studio não está ligado ao console/emulador: um mapa "em tempo real" seria **simulado** (proibido pelo `CLAUDE.md`). **Rejeitado.** |
| ACK do DICR | Errado no prompt (ver capítulo 3). O SDK já está certo. |
| `Profiler_GetRasterScanlines` | **Implementado** (`ps1_profiler.h`), lendo o Timer 1 sem reconfigurar. |
| **Regra SPU-01** (flags permitidas 00/02/06/04/03/07) | **Errada:** proíbe 01h (fim + silêncio), combinação válida pelo psx-spx e usada pelo próprio encoder. **Implementado o certo** em `AssetValidator.VagBlocks` e no gate `assets`: filtro ≤ 4, shift ≤ 12, bits 3..7 das flags em zero e **pelo menos um bloco com Loop End** (sem ele a voz toca o que vier depois na Sound RAM). 5 testes novos. |
| Regra DMA-01 (alinhamento de 64 bytes no canal 4) | Já garantido no jogo (DT-52: alocador e upload em blocos de 64). |
| Regra SIO-01 (FIFO de 8 bytes) | O jogo não usa a SIO de depuração. Não aplicável. |

## 5. Prompt "Suíte FMV (orçamento, linha do tempo, títulos, encoder STR)"

| Item | Decisão |
|---|---|
| Banda do leitor 2x = 150 setores/s × 2324 B = 348,6 KB/s | Correto (Form 2). Já usado no Core (`Ps1CdXaStreamer`). |
| Perfis de compressão (120/180/250/290 KB/s) e "FF7 ~220 MB por CD" | Números de mercado sem fonte técnica; não viram regra. |
| Orçamento FMV, linha do tempo e barra de títulos | **Já existem** no Core (`Ps1FmvBudget.cs`, `Ps1FmvTimeline.cs`, `Ps1FmvTitleBar.cs` em `src/Ps1Engine.Core/Director/`) e são usados na aba de Introdução do Studio (`MainWindow.DirectorIntro.cs`). Fazem parte do Game Director, **ainda não auditado**: os números de perfil não têm fonte técnica. Importar MP4/AVI/GIF exigiria um decodificador de vídeo: **debate**. |
| Encoder `.STR` | `Ps1StrEncoder.cs` é só **estimativa** de setores (o encoder falso foi removido no DT-04). Um encoder real exige DCT/quantização MDEC + intercalação XA comprovados em emulador: **debate** (tamanho G). |

## 6. Prompt "GPU: borda, STP, texture window, cache"

| Item | Correto? | Decisão / prova |
|---|---|---|
| Polígono não desenha a última coluna/linha | Sim (psx-spx: "displayed up to <excluding> their lower-right coordinates") | Comprovado no `FOGTEST` (quad de 8 px de largura com UV 0..8 pinta exatamente 8 pixels). Preview no Studio = **debate** (o Studio não tem rasterizador). |
| Tabela STP × preto | Sim, **com uma ressalva**: preto com STP só fica "preto opaco" quando a primitiva NÃO é semitransparente; com semitransparência ele também é misturado | Comprovado no DuckStation pelo `FOGTEST` (linha opaca: `5,5,10,0`; ABR0 com preto+STP: 5 = B/2). |
| Texture window GP0(E2h) | Sim; atenção: os campos são **máscara e offset em passos de 8 texels**, não "largura/altura" | Já existe no SDK (`setTexWindow`, `DR_TWIN`); usado pela camada de neblina. |
| Cache de textura 64×64 (4 bits), 32×64 (8 bits), 32×32 (15 bits) | Sim (psx-spx, "Texture Cache") | Inspetor visual na VRAM do Studio: **debate**. |

## 7. Prompt "CD-ROM: fila de IRQ, Com_Delay, CD-DA, Seek Guard"

| Item | Decisão |
|---|---|
| Laço de IRQ com ACK e checagem de pendência | Já é o tratador do SDK (`psxcd_common.c`). |
| `Com_Delay = 4901` em 1F801020h + 2 NOPs | A BIOS já configura no boot; reescrever não traz ganho. **Rejeitado.** |
| Roteamento CD-DA → SPU (`CDREG0=2; CDREG2=80h; ...; CDREG3=20h`) | É exatamente o `CdMix` do SDK, chamado no `CdInit` com {80h,0,80h,0}. Já existe. |
| Seek Guard (bits 6/7 do status) | O SDK serializa comandos (`CdSync`, `CdControl` devolve 0 se ocupado); o CD-DA novo trata "ocupado" tentando no quadro seguinte. Nada a acrescentar. |
| Monitor de CDREG0..3 no Studio | Seria simulado (Studio não lê o console): **rejeitado**. |

## 8. Prompt "Neblina em bitmap animada (ABR + UV scroll)"

| Item | Decisão / prova |
|---|---|
| `Ps1AnimatedFogConfig`, atualização sem float, `RenderLayer` com POLY_FT4 semitransparente, texture window e UV scroll | **Implementado** em `projects/MeuJogoPS1/src/fog_layer.c` (quadros de até 128×128, janela de textura ligada/desligada em volta, fase de UV em Q12). Prova: `FOGTEST OK abr0=7 abr1=15 abr2=5 abr3=11 opaca=5,5,10,0` — desenho fora da tela e leitura da VRAM no DuckStation, com os valores previstos pelas fórmulas do psx-spx. |
| Escolha da camada por sala + textura de neblina + controles no Studio | **Pendente:** falta uma textura de neblina no projeto e o campo na sala (próximo passo natural, mesmo esquema da atmosfera). |
| Exportar `g_AnimatedFogConfig` | Depende do item anterior. |

## 9. Resumo

- **Implementado e comprovado neste capítulo:** atmosfera pela GTE (DQA/DQB/H/cor distante + DPCS) com campo por sala no Core/Studio; profiler de raster; acesso desalinhado; protótipos PCDRV; regras corretas de VAG; camada de neblina em bitmap com ABR/STP/janela/UV scroll; remoção da neblina falsa em CPU (DT-61); comentário errado do `isin` no SDK corrigido (o código usa 4096 = 360°).
- **Rejeitado com motivo:** emuladores dentro do Studio, ACK do DICR do prompt, regra SPU-01 como escrita, fórmula de neblina do prompt, Com_Delay, painéis "em tempo real" sem ligação com o console.
- **Para debate (funções novas):** hot reload por PCDRV, lanterna (luz pontual), suíte FMV/encoder STR real, inspetor de cache de textura, preview de rasterização no Studio, neblina em bitmap por sala.
