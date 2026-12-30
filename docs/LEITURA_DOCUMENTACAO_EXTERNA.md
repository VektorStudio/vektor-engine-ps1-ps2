# Leitura da documentação externa (`DocumentaçãoExterna/`) — registro por lote

**Objetivo:** ler o material em lotes de no máximo 10 arquivos, anotar o que importa para o projeto e
transformar os achados em correções (capítulo de implementação). PDFs por último, um por vez.

## Triagem (antes dos lotes)

| Categoria | Arquivos únicos | Tamanho | Decisão |
|---|---|---|---|
| Código-fonte do **Blender** (`cod fonte 3/`) | 10.005 | 175 MB | Fora do assunto (é o código do programa Blender, não documentação de PS1). Só o harness do projeto conversa com o Blender, e ele já foi testado no Blender 5.0.1 |
| Código do **LibreSprite** (`libresprite/`) | 1.437 | 9 MB | Fora do assunto (editor de imagem) |
| Código do **Dust3D** (`Nova pasta dunt3d/`) | 431 | 5,5 MB | Fora do assunto (outro modelador 3D) |
| `*__reverso.txt` | 675 | — | Inutilizáveis: bibliotecas MIPS desmontadas como se fossem x86 |
| **PsyQ Runtime Library 4.4 / 4.7** (Sony) | 1.798 | 16,7 MB | **Ler** (prioridade) |
| **PSn00bSDK** (`PSn00bSDK-master/`, `FONT/`) | 571 | 15,4 MB | **Ler** documentos e cabeçalhos; exemplos por assunto |
| Texto extraído dos PDFs (`blocos_chunks/`) | 4 | 20 MB | **Por último**, documento por documento |
| Outros (webyaroze, cdgen, crypt24, CD Generator, tool export rsd) | 19 | <0,1 MB | **Ler** |

Duplicatas exatas: 81 (descartadas). Total original: 15.024 `.txt`.

---

## Lote 1 — documentos gerais da Runtime Library 4.4
Arquivos: `README.TXT`, `1ST_READ/44Info.txt`, `FINISH.TXT`, `psx/441chg.txt`, `psx/LIBCHG_E.TXT`, `psx/CHANGE.TXT`, `PSPATHS.BAT`.

| Achado | Relevância para o projeto |
|---|---|
| O CD original trazia `\CdGen` com o MCHECK e os **arquivos de licença** `licenseA.dat` / `licenseE.dat` (região América/Europa) | Os arquivos **não estão** na pasta (só o MCHECK, como despejo inútil). Importante para o item "licença do CD" |
| Fonte do driver de primitivas HMD liberado em `psx/src/lib/hmd` | Referência caso o HMD entre no escopo (DT-37) — código da Sony: consultar, não copiar |
| **libsnd 4.4:** "a transferência para a memória de som é feita em unidades de **64 bytes**; tamanho que não é múltiplo de 64 danificava a memória seguinte" | ❌ **Bug no jogo:** `SPU_AllocRoomMemory` alinha em 16 bytes e `SPU_UploadSample` aceita tamanhos múltiplos de 16 → o DMA arredonda para 64 e sobrescreve a amostra seguinte. Corrigir (alinhar em 64) |
| libcd 4.3/4.4: o "pause" emitido ao fim do `CdRead` passou a ser não bloqueante; callbacks de sync não disparam no pause | Informativo (o projeto usa o psxcd do PSn00bSDK) |
| libmcrd 4.4: retry ao acessar o cartão com outro periférico sendo inserido | Informativo: o save do jogo usa as funções de arquivo da BIOS; uma nova tentativa em caso de falha é recomendável |
| libpad 4.4: multitap e analógico (SCPH-1180) | Informativo |
| libgpu 4.3/4.4: o último pacote da OT podia não executar com `ContinueDraw` (usar pacote NULL no fim) | Informativo (o projeto não usa `ContinueDraw`) |
| Caminhos e ferramentas (ccpsx, psylink, SN Debugger) | Ferramentas antigas da Sony; o projeto usa GCC 12 + PSn00bSDK |

## Lote 2 — exemplos: listas e mudanças
Arquivos: `psx/SAMPLE.TXT`, `psx/SMPCHG_E.TXT`, `psx/SMPLST_E.TXT`.

| Achado | Relevância |
|---|---|
| Exemplo `etc/comb/tuto3` corrigido porque **`OpenEvent()` era chamado fora da seção crítica** | Regra para o sistema de eventos: `OpenEvent` entre `EnterCriticalSection`/`ExitCriticalSection` |
| Exemplo `etc/card` corrigido: o título do save aparecia com caracteres ilegais | Confirma a regra de título em Shift-JIS (já aplicada no `MemoryCardFormat`) |
| SPU streaming pode entrar em laço com start/stop repetidos (bug conhecido da libspu 4.4) | Informativo (o projeto não usa SPU streaming) |
| Índice dos exemplos: cd (earth, movie, str3d, tuto), etc (card, mcrd, gun, mouse, sio, tap, thread), graphics (clutfog, hmd, tmdview, tod...), press (MDEC), sound (3deffect, basic, cdvol, stream...) | Guia para os próximos lotes |

## Lote 3 — cabeçalhos do kernel
Arquivos: `include/KERNEL.H`, `SYS/FCNTL.H`, `SYS/FILE.H`, `R3000.H`, `LIBAPI.H`, `LIBETC.H`, `LIBSIO.H`, `ROMIO.H`, `FS.H`, `ASM.H`.

| Achado | Comparação com o projeto |
|---|---|
| Classes de evento (`DescHW` 0xF0…, `DescRC` 0xF2…, `DescSW` 0xF4…), `HwVBLANK`…`HwCARD_1`, `RCntCNT0..3`, modos `EvMdINTR` 0x1000 / `EvMdNOINTR` 0x2000 | ✅ **Já existem** em `sdk/include/psxapi.h` com os mesmos valores |
| Códigos `EvSp*`: CZ 0x1, INT 0x2, IOE 0x4, CLOSE 0x8, ACK 0x10, COMP 0x20, DR 0x40, DE 0x80, TIMOUT 0x100, UNKNOWN 0x200, IOER 0x400, IOEW 0x800, TRAP 0x1000, NEW 0x2000, SYSCALL 0x4000, ERROR 0x8000 | 🟡 O SDK só tem IOE, TIMOUT, NEW e ERROR → acrescentar os demais (valores oficiais) |
| Funções `OpenEvent/CloseEvent/WaitEvent/TestEvent/EnableEvent/DisableEvent`, `SetRCnt/GetRCnt/StartRCnt/StopRCnt/ResetRCnt` | ✅ Já existem (stubs de syscall em `sdk/src/psxapi_sys.s`) |
| `firstfile`, `nextfile`, `erase`, `undelete`, `format`, `rename` | 🟡 Declaradas no `psxapi.h`, mas **sem stub** em assembly (chamar dá erro de link) |
| Flags de arquivo `FREAD 1`, `FWRITE 2`, `FNBLOCK 4`, `FCREAT 0x200`, `FASYNC 0x8000`; `SEEK_SET/CUR/END` 0/1/2 | ✅ Batem com o save do jogo (`memcard.c`) |
| R3000: KSEG0 0x80000000, KSEG1 0xA0000000, vetores (UTLB 0x80000000, exceção 0x80000080, reset 0xBFC00000), bits de SR (IEc/KUc…/BEV/CU), códigos de causa 0..12 | Referência. O jogo não precisa reimplementar o COP0: a BIOS e o SDK tratam as exceções |
| `getScratchAddr(offset)` = 0x1F800000 + offset*4 | O jogo usa o scratchpad (0x1F800000) no HMD |
| SIO (porta serial): bits de status/controle/modo | Informativo |
| **`PCinit/PCcreat/PCopen/PCclose/PCread/PCwrite/PClseek`** | ✅ **O driver `pcdrv:` já existe no SDK** (stubs em assembly) |

## Lote 4 — cabeçalhos de CD, MDEC, memory card, pcdrv, som e controle
Arquivos: `LIBCD.H`, `LIBPRESS.H`, `LIBMCRD.H`, `LIBSN.H`, `LIBSPU.H`, `LIBPAD.H`, `LIBTAP.H`, `LIBGUN.H` (+ `MCGUI.H`, `Libds.h` por busca).

| Achado | Comparação com o projeto |
|---|---|
| Constantes de CD (`CdlMode*`, `CdlStat*`, comandos `CdlNop`…`CdlReadS`, interrupções `CdlDataReady`…`CdlDiskError`) | ✅ **42 em comum, todas iguais** no `sdk/include/psxcd.h`. Faltam só auxiliares sem uso (`CdlModeStream`, `CdlMAXFILE`…) |
| `StHEADER` da libcd: id, type, secCount, nSectors, frameCount, frameSize, width, height, dummy1, dummy2, loc | ✅ Confirma a correção do cabeçalho STR (capítulo anterior) |
| `LIBSN.H`: `PCinit/PCopen/PCcreat/PClseek/PCread/PCwrite/PCclose` (servidor de arquivos do PC via depurador) | ✅ Já existem no SDK; o DuckStation tem a opção "PCDrv" que atende essas chamadas |
| `LIBPRESS.H`: MDEC (`DecDCTvlc`, `DecDCTin/out`) e **`EncSPU`** (codificador PCM→ADPCM da própria Sony) | Informativo (o projeto tem `VagAdpcmEncoder` testado com SNR 48 dB) |
| `LIBMCRD.H`: códigos `McErr*` (0 nenhum, 1 sem cartão, 2 inválido, 3 cartão novo, 4 não formatado, 5 arquivo não existe, 6 já existe, 7 blocos cheios) | Referência para mensagens de erro do save |
| `LIBSPU.H`: máscaras oficiais `SPU_VOICE_*` (VOLL 1<<0, VOLR 1<<1, PITCH 1<<4, WDSA 1<<7, ADSR_* 1<<8..1<<15…) | ❌ **Inconsistência:** `spu_audio.c` do jogo redefine esses nomes com **outros valores** (PITCH 0x04, WDSA 0x08…). Inofensivo hoje (máscaras ignoradas), mas engana quem consulta a doc → remover/renomear |
| `LIBPAD.H` (libpad: multitap, analógico, vibração `PadMaxCurr 60`) | Informativo (o jogo usa `InitPAD` da BIOS) |

## Lote 5 — gráficos: neblina da GTE (achado prioritário)
Fontes: `LIBGTE.H` (protótipos `SetFogNear/SetFogFar/SetFogNearFar`, `SetFarColor`, `SetBackColor`) e a Library Reference (texto dos PDFs), página do `SetFogNearFar`.

| Achado | Comparação com o projeto |
|---|---|
| **Fórmula oficial:** `K = -a*b/(b-a)`, `c = (b<<12)/(b-a)`, **`DQA = (K/h)<<8`** (Q8, limitado a 16 bits), **`DQB = c<<12`** (Q24). `a` = Z com 0% de neblina, `b` = Z com 100%, `h` = distância da tela; `0 < a,b < 65536`, `b-a >= 100` | ❌ **`Ps1GteDepthQueuing` (Core) usa Q12 nos dois registradores**: o resultado final (fator 0..4096) é coerente — por isso o teste com o modelo 1/z passou —, mas os **DQA/DQB mostrados no Studio não são os valores do hardware** (DQA 16× maior, DQB 4096× menor). Corrigir para o formato oficial e avaliar pela equação do hardware (`IR0 = (DQB + DQA*(H/SZ)) >> 12`) |
| A fórmula do prompt de "atmosfera" (DQA a partir de metros Q16.16, sem `h` e sem `a*b`) | ❌ **Não confere com a Sony** → será tratada no capítulo de prompts usando a fórmula oficial |

## Lote 6 — GPU e GTE (comparação por programa)
Arquivos: `LIBGPU.H`, `LIBGTE.H`, `INLINE_C.H`, `GTEREG.H`, `GTEMAC.H`, `GTENOM.H`, `INLINE_A/O/S.H`, `GTEREG_S.H`.

| Achado | Comparação com o projeto |
|---|---|
| 21 macros de primitivas (`setPolyF3/F4/FT3/FT4/G3/G4/GT3/GT4`, `setLineF2..G4`, `setSprt/8/16`, `setTile/1/8/16`) com tamanho e código | ✅ **Todas iguais** em `sdk/include/psxgpu.h` (o SDK tem 23) |
| `setTexWindow`, `setDrawTPage`, `getTPage`, `getClut`, `setSemiTrans`, `setShadeTex` | ✅ Existem no SDK — o "Texture Window GP0(0xE2)" pedido num prompt **já existe** (`setTexWindow`) |
| 245 macros `gte_*` do `INLINE_C.H` | ✅ **Os 245 existem no SDK** com os mesmos nomes |
| Registradores da GTE: dados 0–31 (VXY0…LZCR, sem o 23) e controle 0–31 (R11R12…FLAG; RFC/GFC/BFC = 21–23, OFX/OFY = 24–25, H = 26, DQA = 27, DQB = 28) | Referência (confere com os prompts) |
| `SetFogNear/SetFogFar/SetFogNearFar` | 🟡 O SDK documenta a equação (`MAC0 = (H*131072/SZ3+1)/2*DQA + DQB`, `IR0 = MAC0/4096`) mas **não tem a função** que calcula DQA/DQB a partir de perto/longe → acrescentar (fórmula oficial do lote 5) |

## Lote 7 — demais cabeçalhos
Arquivos: `LIBSND.H` (276 itens: SEQ/SEP/VAB), `LIBHMD.H` (823: HMD), `LIBGS.H` (93: biblioteca de alto nível GsOT/GsDOBJ), `LIBMCX.H` (PDA PocketStation), `LIBCOMB.H` (cabo de link), `LIBMATH.H`, `MCGUI.H`, `Libds.h` (CD estendido) e os da libc (`STDIO.H`, `STDLIB.H`, `STRING.H`, `CTYPE.H`, `LIMITS.H`, `MALLOC.H`, `MEMORY.H`, `QSORT.H`, `RAND.H`, `SETJMP.H`, `STDARG.H`, `STDDEF.H`, `ASSERT.H`, `ABS.H`, `CONVERT.H`, `STRINGS.H`, `SYS/ERRNO.H`, `SYS/IOCTL.H`, `SYS/TYPES.H`).

| Achado | Relevância |
|---|---|
| libsnd/libgs/libhmd/libmcx/libcomb: bibliotecas de alto nível da Sony que o projeto **não usa** (usa PSn00bSDK) | Informativo; o HMD só se a animação entrar no escopo |
| libc da Sony: subconjunto padrão (sem nada específico de hardware) | Nada a comparar: o SDK do projeto tem sua libc mínima |

## Lotes 8 e 9 — exemplos de memory card (`psx/sample/memcard`, `etc/card`)
Arquivos: `README.TXT`, `CARD/README.TXT`, `CARD/CARD.C`, `CARD/CARDIO.H`, `MCRD/README.TXT`, `MCRD/TUTO0/MAIN.C`, `MCRD/TUTO1/MAIN.C`, `DONGLE/README.TXT`, `DONGLE/CARD.C`, `DONGLE/MAIN.C`, `DONGLE/ASC2SJIS.C`, `ETC/CARD/README_E.TXT` (os `HAND*.H`/`BALLTEX.H` são só dados de ícone/textura).

| Achado | Comparação com o projeto |
|---|---|
| Inicialização oficial: `PadInit` → `InitCARD(1)` → `StartCARD()` → `ChangeClearPAD(0)` → `_bu_init()` | ✅ Igual ao `MemCard_Init` do jogo (e ao DT-40) |
| Gravação oficial: `open(nome, O_CREAT \| blocos<<16)` → `close` → `open(nome, O_WRONLY)` → `write(tamanho total)` → `close` | ✅ **Idêntica** ao `MemCard_SaveGame` |
| Estrutura `_CARD`: Magic[2], Type, BlockEntry, Title[64], reserve[28], Clut[32], Icon[3][128] | ✅ Idêntica ao cabeçalho do `MemoryCardFormat` (paleta 0x60, ícones 0x80) |
| Eventos do cartão abertos **dentro da seção crítica** (`SwCARD`/`HwCARD` × `EvSpIOE/ERROR/TIMOUT/NEW`, modo `EvMdNOINTR`) | Necessário só para E/S assíncrona; o jogo usa E/S síncrona (sem `FASYNC`), que não precisa deles |
| Exemplo DONGLE: chamar `InitCARD`/`StartCARD` **duas vezes trava** | ✅ O jogo chama uma vez |
| **`ASC2SJIS.C` (tabela oficial ASCII→Shift-JIS)**: dígitos 0x824F+, A-Z 0x8260+, a-z 0x8281+ e uma tabela própria de símbolos | ❌ **Bug (DT-51):** o `EncodeTitle` usa o codepage 932; letras e dígitos batem, mas **7 símbolos divergem**: `"`→0xEEFC e `'`→0xEEFB (extensões NEC/IBM, proibidas pelo TRC), `<` `>` `\` `` ` `` `~` com outros códigos. Corrigir usando a tabela oficial para os 95 ASCII |
| libmcrd (`MemCardOpen/ReadFile/WriteFile...`), PDA, dongle | Bibliotecas de alto nível que o projeto não usa |

## Lotes 10 e 11 — exemplos de CD (`psx/sample/cd`: tuto0..11, movie, str3d, earth)
| Achado | Comparação com o projeto |
|---|---|
| Player de CD-DA oficial: `CdSetmode(CdlModeRept\|CdlModeDA)` → `CdlPlay`; volume com `CdMix` (val0/val2 = CD esq./dir. → SPU) | O jogo usa `SpuSetCommonCDVolume` (equivalente) |
| No PSn00bSDK o parâmetro de faixa do `CdlPlay` é opcional e **"alguns emuladores não o suportam"** | 🟡 `CDAudio_PlayTrack` depende dele → tornar robusto: `CdlGetTD(faixa)` → `CdlSetloc` → `CdlPlay` sem parâmetro |
| **tuto3:** repetição da faixa com `CdlModeAP\|CdlModeDA` + callback em `CdlDataEnd` (fim da faixa) → tocar de novo | ❌ **Falta no jogo:** a música da sala não repete ao terminar (nenhum tratamento de `CdlDataEnd`/AutoPause em `cd_audio.c`) |
| Nota TOCBUG: a TOC não tem o setor; o início da faixa pode errar até 74 setores | Informativo (pequena imprecisão no início da faixa) |
| tuto6: até 8 canais intercalados em 2x (7 de áudio XA + 1 de dados), `CdlSetfilter` escolhe o canal | Base do XA (pendência de áudio XA) |
| Vídeo STR (movie/str3d/earth): resolução múltipla de 16; os últimos 2–3 quadros podem se perder (repetir o último quadro na fonte); `DecDCTvlcSize` limita a carga de decodificação por vez | Referência para o FMV (fora do escopo atual) |

---
**Mudança de método (pedido do usuário):** a partir daqui os documentos extensos (PDFs e o restante dos `.txt` de PS1) são consultados por um **RAG local** (`tools/docsearch/docsearch.py`: índice SQLite FTS5 com BM25), por assunto, em vez de leitura integral sequencial.

## Anexo — os 458 PDFs indexados (páginas, arquivo, título)

```text
   21p  07385420.pdf                              PASTA DE IMAGENS: 07385420/ | ================================================================================
  355p  3467.pdf                                  PASTA DE IMAGENS: 3467/ | ================================================================================ | T
  549p  3715.pdf                                  PASTA DE IMAGENS: 3715/ | ================================================================================ | I
   39p  010-1997-startupguide.pdf                 Start-Up Guide | Software Development Tool | Start-Up Guide
  199p  020-1997-userguide.pdf                    User's Guide | Software Development Tool | User's Guide
  344p  030-1997-libraryref.pdf                   Library Reference | Software Development Tool | Library Reference
   38p  040-1997-fileformat.pdf                   Net Yaroze File Formats | ? 1997 Sony Computer Entertainment | Publication date: May 1997
    9p  050-1998-tod1.pdf                         TOD: Animation Data | TOD format is used for specifying information along the flow of time, relative to a 3- |
    9p  060-1999-tod_tutorial-jasons07.pdf        TOD TUTORIAL | This tutorial assumes that you know how to use 3D Studio Max. 2.0 or 3D Studio 4.0 | and have a
   41p  Peter Passmore 3D course.pdf              I have designed this introductory tutorial as a first tutorial for a 3rd year games course I am | running in F
  325p  z1996-LIBREF.pdf                          Library Reference | Software Development Tolo | Table of Contents
   22p  z1996-STARTUP.pdf                         Start Up Guide | Software Development Tool | Table of Contents
  200p  z1996-USRGUID.pdf                         User Guide | Software Development Tool | Table of Contents
   23p  z1997-startupguide_french.pdf             Guide de D?marrage | Outil deD?veloppementLogiciel | Sommaire
   20p  z1997-startupguide_german.pdf             Installierungs-Handbuch | Software Entwicklungs-Tool | Inhaltsverzeichnis
    2p  gpu_command.pdf                           PASTA DE IMAGENS: gpu_command/ | =============================================================================
  647p  linear algebra fcla-3.50-tablet.pdf       PASTA DE IMAGENS: linear_algebra_fcla-3.50-tablet/ | =========================================================
   61p  MIPS Instruction Set-harvard.pdf          PASTA DE IMAGENS: MIPS_Instruction_Set-harvard/ | ============================================================
    7p  MIPS_Instruction_Set.pdf                  PASTA DE IMAGENS: MIPS_Instruction_Set/ | ====================================================================
  337p  mips_instruction_set_reference.pdf        PASTA DE IMAGENS: mips_instruction_set_reference/ | ==========================================================
   19p  Physics - Collision Detection.pdf         PASTA DE IMAGENS: Physics_-_Collision_Detection/ | ===========================================================
    8p  Playstation_Service_manual.pdf            PASTA DE IMAGENS: Playstation_Service_manual/ | ==============================================================
    3p  PS1CardLink_Readme.pdf                    PASTA DE IMAGENS: PS1CardLink_Readme/ | ======================================================================
   25p  PS_SCPH-7501.pdf                          PASTA DE IMAGENS: PS_SCPH-7501/ | ============================================================================
   25p  PS_SCPH-9001.pdf                          PASTA DE IMAGENS: PS_SCPH-9001/ | ============================================================================
  107p  psone_hardware.pdf                        PASTA DE IMAGENS: psone_hardware/ | ==========================================================================
   10p  psx-reg.pdf                               last update: 09.07.99 PSX-Register | hacked by bITmASTER | eMail: bITmASTER@bigfoot.com
  107p  psx.pdf                                   PASTA DE IMAGENS: psx/ | ================================================================================ | Ev
   23p  quaternion-tutorial-2-0-1.pdf             PASTA DE IMAGENS: quaternion-tutorial-2-0-1/ | ===============================================================
  355p  R3000.pdf                                 PASTA DE IMAGENS: R3000/ | ================================================================================ | 
    3p  MemCARDuino_Readme.pdf                    PASTA DE IMAGENS: MemCARDuino_Readme/ | ======================================================================
    3p  PS1CardLink_Readme.pdf                    PASTA DE IMAGENS: PS1CardLink_Readme/ | ======================================================================
    5p  Application.PDF                           PASTA DE IMAGENS: Application/ | =============================================================================
    2p  Order.PDF                                 PASTA DE IMAGENS: Order/ | ================================================================================ | 
   49p  psx-manual-hardware.pdf                   PASTA DE IMAGENS: psx-manual-hardware/ | =====================================================================
   31p  pxs-manual-os.pdf                         PASTA DE IMAGENS: pxs-manual-os/ | ===========================================================================
    2p  readme.pdf                                PASTA DE IMAGENS: readme/ | ================================================================================ |
 1475p  scea_bbs.pdf                              PASTA DE IMAGENS: scea_bbs/ | ================================================================================
  609p  scee_bbs.pdf                              PASTA DE IMAGENS: scee_bbs/ | ================================================================================
  114p  scej_bbs.pdf                              PASTA DE IMAGENS: scej_bbs/ | ================================================================================
  225p  webmsg.pdf                                PASTA DE IMAGENS: webmsg/ | ================================================================================ |
   17p  catalog.pdf                               PASTA DE IMAGENS: catalog/ | ================================================================================ 
    3p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
   29p  adv_cd.pdf                                PASTA DE IMAGENS: adv_cd/ | ================================================================================ |
   49p  adv_gpu.pdf                               PASTA DE IMAGENS: adv_gpu/ | ================================================================================ 
   28p  adv_gte.pdf                               PASTA DE IMAGENS: adv_gte/ | ================================================================================ 
   30p  artpath.pdf                               PASTA DE IMAGENS: artpath/ | ================================================================================ 
   38p  gs.pdf                                    PASTA DE IMAGENS: gs/ | ================================================================================ | Dan
   65p  sound.pdf                                 PASTA DE IMAGENS: sound/ | ================================================================================ | 
   25p  cd_ovw.pdf                                PASTA DE IMAGENS: cd_ovw/ | ================================================================================ |
   28p  cdmaster.pdf                              PASTA DE IMAGENS: cdmaster/ | ================================================================================
   23p  intro.pdf                                 PASTA DE IMAGENS: intro/ | ================================================================================ | 
   51p  memcard.pdf                               PASTA DE IMAGENS: memcard/ | ================================================================================ 
   43p  optimize.pdf                              PASTA DE IMAGENS: optimize/ | ================================================================================
   65p  sound.pdf                                 PASTA DE IMAGENS: sound/ | ================================================================================ | 
    5p  Fmv_tips.pdf                              PASTA DE IMAGENS: Fmv_tips/ | ================================================================================
   15p  xa_sound.pdf                              PASTA DE IMAGENS: xa_sound/ | ================================================================================
  163p  3dgraph.pdf                               PASTA DE IMAGENS: 3dgraph/ | ================================================================================ 
  149p  Cdemul.pdf                                PASTA DE IMAGENS: Cdemul/ | ================================================================================ |
   62p  Cdgen.pdf                                 PASTA DE IMAGENS: Cdgen/ | ================================================================================ | 
  211p  Dataconv.pdf                              PASTA DE IMAGENS: Dataconv/ | ================================================================================
   35p  Dtlh2000.pdf                              PASTA DE IMAGENS: Dtlh2000/ | ================================================================================
   67p  Dtlh2500.pdf                              PASTA DE IMAGENS: Dtlh2500/ | ================================================================================
  230p  Filefrmt.pdf                              PASTA DE IMAGENS: Filefrmt/ | ================================================================================
   49p  Hardware.pdf                              PASTA DE IMAGENS: Hardware/ | ================================================================================
  181p  Inlinref.pdf                              PASTA DE IMAGENS: Inlinref/ | ================================================================================
  303p  Libovr.pdf                                PASTA DE IMAGENS: Libovr/ | ================================================================================ |
 1279p  Libref.pdf                                PASTA DE IMAGENS: Libref/ | ================================================================================ |
   31p  os.pdf                                    PASTA DE IMAGENS: os/ | ================================================================================ | Pla
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
  235p  sdevtc.pdf                                PASTA DE IMAGENS: sdevtc/ | ================================================================================ |
   75p  Sound20.pdf                               PASTA DE IMAGENS: Sound20/ | ================================================================================ 
  176p  Sprite.pdf                                PASTA DE IMAGENS: Sprite/ | ================================================================================ |
   45p  tech205.pdf                               PASTA DE IMAGENS: tech205/ | ================================================================================ 
   53p  user205.pdf                               PASTA DE IMAGENS: user205/ | ================================================================================ 
   12p  ACROBAT.PDF                               PASTA DE IMAGENS: ACROBAT/ | ================================================================================ 
  103p  READER.PDF                                PASTA DE IMAGENS: READER/ | ================================================================================ |
   72p  SEARCH.PDF                                PASTA DE IMAGENS: SEARCH/ | ================================================================================ |
    3p  LICENSE.PDF                               PASTA DE IMAGENS: LICENSE/ | ================================================================================ 
   12p  ACROBAT.PDF                               PASTA DE IMAGENS: ACROBAT/ | ================================================================================ 
  103p  READER.PDF                                PASTA DE IMAGENS: READER/ | ================================================================================ |
   72p  SEARCH.PDF                                PASTA DE IMAGENS: SEARCH/ | ================================================================================ |
    3p  LICENSE.PDF                               PASTA DE IMAGENS: LICENSE/ | ================================================================================ 
    2p  readme.pdf                                PASTA DE IMAGENS: readme/ | ================================================================================ |
    7p  art5.pdf                                  PASTA DE IMAGENS: art5/ | ================================================================================ | =
   27p  cd4.pdf                                   PASTA DE IMAGENS: cd4/ | ================================================================================ | ==
    6p  dev1.pdf                                  PASTA DE IMAGENS: dev1/ | ================================================================================ | =
    5p  doc11.pdf                                 PASTA DE IMAGENS: doc11/ | ================================================================================ | 
    3p  emul_faq.pdf                              PASTA DE IMAGENS: emul_faq/ | ================================================================================
    5p  gpu6.pdf                                  PASTA DE IMAGENS: gpu6/ | ================================================================================ | =
    4p  gs8.pdf                                   PASTA DE IMAGENS: gs8/ | ================================================================================ | ==
    9p  gte7.pdf                                  PASTA DE IMAGENS: gte7/ | ================================================================================ | =
    6p  libpdfaq.pdf                              PASTA DE IMAGENS: libpdfaq/ | ================================================================================
    6p  os2.pdf                                   PASTA DE IMAGENS: os2/ | ================================================================================ | ==
    5p  psyq10.pdf                                PASTA DE IMAGENS: psyq10/ | ================================================================================ |
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    4p  sio9.pdf                                  PASTA DE IMAGENS: sio9/ | ================================================================================ | =
   15p  snd3.pdf                                  PASTA DE IMAGENS: snd3/ | ================================================================================ | =
    2p  readme.pdf                                PASTA DE IMAGENS: readme/ | ================================================================================ |
    5p  faultdb.pdf                               PASTA DE IMAGENS: faultdb/ | ================================================================================ 
    5p  faultrep.pdf                              PASTA DE IMAGENS: faultrep/ | ================================================================================
    4p  faultdb.pdf                               PASTA DE IMAGENS: faultdb/ | ================================================================================ 
    4p  faultrep.pdf                              PASTA DE IMAGENS: faultrep/ | ================================================================================
    2p  3dsinfo.pdf                               PASTA DE IMAGENS: 3dsinfo/ | ================================================================================ 
   11p  3dstod_e.pdf                              PASTA DE IMAGENS: 3dstod_e/ | ================================================================================
    2p  Release.pdf                               PASTA DE IMAGENS: Release/ | ================================================================================ 
    7p  readme.PDF                                PASTA DE IMAGENS: readme/ | ================================================================================ |
    7p  Timexpe.PDF                               PASTA DE IMAGENS: Timexpe/ | ================================================================================ 
    6p  Timfmte.PDF                               PASTA DE IMAGENS: Timfmte/ | ================================================================================ 
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Install.PDF                               PASTA DE IMAGENS: Install/ | ================================================================================ 
    2p  Irix53.PDF                                PASTA DE IMAGENS: Irix53/ | ================================================================================ |
   25p  Psx_doc.pdf                               PASTA DE IMAGENS: Psx_doc/ | ================================================================================ 
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    4p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    4p  History.PDF                               PASTA DE IMAGENS: History/ | ================================================================================ 
   16p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    4p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    3p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  ReadMe.pdf                                PASTA DE IMAGENS: ReadMe/ | ================================================================================ |
    3p  Artchg.PDF                                PASTA DE IMAGENS: Artchg/ | ================================================================================ |
    2p  readme.PDF                                PASTA DE IMAGENS: readme/ | ================================================================================ |
    2p  readme.PDF                                PASTA DE IMAGENS: readme/ | ================================================================================ |
    2p  sgichng.PDF                               PASTA DE IMAGENS: sgichng/ | ================================================================================ 
    2p  Allsamp.pdf                               PASTA DE IMAGENS: Allsamp/ | ================================================================================ 
   13p  Cat.pdf                                   PASTA DE IMAGENS: Cat/ | ================================================================================ | Pa
    7p  Content.pdf                               PASTA DE IMAGENS: Content/ | ================================================================================ 
    3p  HAdobe.pdf                                PASTA DE IMAGENS: HAdobe/ | ================================================================================ |
    2p  Index.pdf                                 PASTA DE IMAGENS: Index/ | ================================================================================ | 
    3p  Install.pdf                               PASTA DE IMAGENS: Install/ | ================================================================================ 
    2p  Newcont.pdf                               PASTA DE IMAGENS: Newcont/ | ================================================================================ 
    5p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    3p  Artchg.pdf                                PASTA DE IMAGENS: Artchg/ | ================================================================================ |
    4p  README.PDF                                PASTA DE IMAGENS: README/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  README.PDF                                PASTA DE IMAGENS: README/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
   58p  mc32.pdf                                  PASTA DE IMAGENS: mc32/ | ================================================================================ | P
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  timtool.PDF                               PASTA DE IMAGENS: timtool/ | ================================================================================ 
    2p  readme.pdf                                PASTA DE IMAGENS: readme/ | ================================================================================ |
    3p  readme.PDF                                PASTA DE IMAGENS: readme/ | ================================================================================ |
    3p  readme.pdf                                PASTA DE IMAGENS: readme/ | ================================================================================ |
    3p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  readme.pdf                                PASTA DE IMAGENS: readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  spumac10.pdf                              PASTA DE IMAGENS: spumac10/ | ================================================================================
    2p  README.PDF                                PASTA DE IMAGENS: README/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  README.PDF                                PASTA DE IMAGENS: README/ | ================================================================================ |
    3p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    3p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    6p  encvag_e.pdf                              PASTA DE IMAGENS: encvag_e/ | ================================================================================
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    8p  Spupc_e.pdf                               PASTA DE IMAGENS: Spupc_e/ | ================================================================================ 
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    3p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    3p  Finish.pdf                                PASTA DE IMAGENS: Finish/ | ================================================================================ |
    3p  LICENSE.PDF                               PASTA DE IMAGENS: LICENSE/ | ================================================================================ 
    3p  license.pdf                               PASTA DE IMAGENS: license/ | ================================================================================ 
    2p  3dsinfo.pdf                               PASTA DE IMAGENS: 3dsinfo/ | ================================================================================ 
   11p  3dstod.pdf                                PASTA DE IMAGENS: 3dstod/ | ================================================================================ |
    2p  Release.pdf                               PASTA DE IMAGENS: Release/ | ================================================================================ 
    2p  Install.PDF                               PASTA DE IMAGENS: Install/ | ================================================================================ 
    2p  Irix53.PDF                                PASTA DE IMAGENS: Irix53/ | ================================================================================ |
   25p  Psx_doc.pdf                               PASTA DE IMAGENS: Psx_doc/ | ================================================================================ 
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    4p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    4p  History.PDF                               PASTA DE IMAGENS: History/ | ================================================================================ 
   16p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    4p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    3p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    3p  Artchg.PDF                                PASTA DE IMAGENS: Artchg/ | ================================================================================ |
    2p  readme.PDF                                PASTA DE IMAGENS: readme/ | ================================================================================ |
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  sgichng.PDF                               PASTA DE IMAGENS: sgichng/ | ================================================================================ 
    2p  Mcheck.PDF                                PASTA DE IMAGENS: Mcheck/ | ================================================================================ |
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Memcard.PDF                               PASTA DE IMAGENS: Memcard/ | ================================================================================ 
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    6p  Setup.PDF                                 PASTA DE IMAGENS: Setup/ | ================================================================================ | 
   22p  Allsamp.pdf                               PASTA DE IMAGENS: Allsamp/ | ================================================================================ 
   13p  Cat.pdf                                   PASTA DE IMAGENS: Cat/ | ================================================================================ | Pa
   11p  Content.pdf                               PASTA DE IMAGENS: Content/ | ================================================================================ 
    3p  HAdobe.pdf                                PASTA DE IMAGENS: HAdobe/ | ================================================================================ |
    2p  Index.pdf                                 PASTA DE IMAGENS: Index/ | ================================================================================ | 
    3p  Inst31.pdf                                PASTA DE IMAGENS: Inst31/ | ================================================================================ |
    5p  Instsoft.pdf                              PASTA DE IMAGENS: Instsoft/ | ================================================================================
    3p  Newcont.pdf                               PASTA DE IMAGENS: Newcont/ | ================================================================================ 
    6p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    4p  Runsamp.pdf                               PASTA DE IMAGENS: Runsamp/ | ================================================================================ 
    3p  Whatsnew.pdf                              PASTA DE IMAGENS: Whatsnew/ | ================================================================================
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    6p  Ccpsx.pdf                                 PASTA DE IMAGENS: Ccpsx/ | ================================================================================ | 
  371p  GNUCC.PDF                                 PASTA DE IMAGENS: GNUCC/ | ================================================================================ | 
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Sngnubug.pdf                              PASTA DE IMAGENS: Sngnubug/ | ================================================================================
    2p  Sngnuver.pdf                              PASTA DE IMAGENS: Sngnuver/ | ================================================================================
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Sngnubug.pdf                              PASTA DE IMAGENS: Sngnubug/ | ================================================================================
    2p  Sngnuver.pdf                              PASTA DE IMAGENS: Sngnuver/ | ================================================================================
   41p  PAtech.PDF                                PASTA DE IMAGENS: PAtech/ | ================================================================================ |
   38p  PAuser.PDF                                PASTA DE IMAGENS: PAuser/ | ================================================================================ |
   65p  startup.pdf                               PASTA DE IMAGENS: startup/ | ================================================================================ 
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  tuto3pad.PDF                              PASTA DE IMAGENS: tuto3pad/ | ================================================================================
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    3p  Setup.PDF                                 PASTA DE IMAGENS: Setup/ | ================================================================================ | 
    4p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    3p  GENCTI.PDF                                PASTA DE IMAGENS: GENCTI/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    9p  Dbg_read.pdf                              PASTA DE IMAGENS: Dbg_read/ | ================================================================================
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  readme.PDF                                PASTA DE IMAGENS: readme/ | ================================================================================ |
   65p  startup.pdf                               PASTA DE IMAGENS: startup/ | ================================================================================ 
    2p  prefsect.PDF                              PASTA DE IMAGENS: prefsect/ | ================================================================================
    2p  Read_1st.pdf                              PASTA DE IMAGENS: Read_1st/ | ================================================================================
    6p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Snini.pdf                                 PASTA DE IMAGENS: Snini/ | ================================================================================ | 
    5p  snpatch.pdf                               PASTA DE IMAGENS: snpatch/ | ================================================================================ 
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    3p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  readme.pdf                                PASTA DE IMAGENS: readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    5p  READSN.PDF                                PASTA DE IMAGENS: READSN/ | ================================================================================ |
    2p  README.PDF                                PASTA DE IMAGENS: README/ | ================================================================================ |
    3p  Version.pdf                               PASTA DE IMAGENS: Version/ | ================================================================================ 
    2p  Index.pdf                                 PASTA DE IMAGENS: Index/ | ================================================================================ | 
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
   21p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
   17p  install.pdf                               PASTA DE IMAGENS: install/ | ================================================================================ 
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    4p  InstH25D.pdf                              PASTA DE IMAGENS: InstH25D/ | ================================================================================
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
   55p  install.pdf                               PASTA DE IMAGENS: install/ | ================================================================================ 
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    3p  Printver.PDF                              PASTA DE IMAGENS: Printver/ | ================================================================================
    7p  Change.pdf                                PASTA DE IMAGENS: Change/ | ================================================================================ |
    2p  Credit.PDF                                PASTA DE IMAGENS: Credit/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    5p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    4p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    3p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    5p  Envmap_e.pdf                              PASTA DE IMAGENS: Envmap_e/ | ================================================================================
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  J421DS.pdf                                PASTA DE IMAGENS: J421DS/ | ================================================================================ |
    2p  J421PD.pdf                                PASTA DE IMAGENS: J421PD/ | ================================================================================ |
    6p  Lib42e.pdf                                PASTA DE IMAGENS: Lib42e/ | ================================================================================ |
    2p  mcrd421.pdf                               PASTA DE IMAGENS: mcrd421/ | ================================================================================ 
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Lcdds431.pdf                              PASTA DE IMAGENS: Lcdds431/ | ================================================================================
    2p  lmath431.pdf                              PASTA DE IMAGENS: lmath431/ | ================================================================================
    2p  lpad431.pdf                               PASTA DE IMAGENS: lpad431/ | ================================================================================ 
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    5p  Sample.pdf                                PASTA DE IMAGENS: Sample/ | ================================================================================ |
    4p  Agree.pdf                                 PASTA DE IMAGENS: Agree/ | ================================================================================ | 
    4p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    4p  Format.pdf                                PASTA DE IMAGENS: Format/ | ================================================================================ |
    3p  Half.pdf                                  PASTA DE IMAGENS: Half/ | ================================================================================ | $
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Viewer_e.pdf                              PASTA DE IMAGENS: Viewer_e/ | ================================================================================
    2p  Readme_e.pdf                              PASTA DE IMAGENS: Readme_e/ | ================================================================================
    3p  readme.pdf                                PASTA DE IMAGENS: readme/ | ================================================================================ |
    2p  Readme_e.pdf                              PASTA DE IMAGENS: Readme_e/ | ================================================================================
    3p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    8p  README.PDF                                PASTA DE IMAGENS: README/ | ================================================================================ |
    3p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  readme.PDF                                PASTA DE IMAGENS: readme/ | ================================================================================ |
    2p  Testfile.PDF                              PASTA DE IMAGENS: Testfile/ | ================================================================================
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    6p  Demospec.PDF                              PASTA DE IMAGENS: Demospec/ | ================================================================================
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    3p  cdsample.pdf                              PASTA DE IMAGENS: cdsample/ | ================================================================================
    3p  lowcd.pdf                                 PASTA DE IMAGENS: lowcd/ | ================================================================================ | 
    5p  readme.pdf                                PASTA DE IMAGENS: readme/ | ================================================================================ |
    3p  Readmeb.pdf                               PASTA DE IMAGENS: Readmeb/ | ================================================================================ 
   13p  demog.pdf                                 PASTA DE IMAGENS: demog/ | ================================================================================ | 
    2p  Readmex.pdf                               PASTA DE IMAGENS: Readmex/ | ================================================================================ 
    2p  Readmen.pdf                               PASTA DE IMAGENS: Readmen/ | ================================================================================ 
    2p  Readmes.pdf                               PASTA DE IMAGENS: Readmes/ | ================================================================================ 
    3p  demodisc.pdf                              PASTA DE IMAGENS: demodisc/ | ================================================================================
    4p  Intro.PDF                                 PASTA DE IMAGENS: Intro/ | ================================================================================ | 
    5p  market.pdf                                PASTA DE IMAGENS: market/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  README.PDF                                PASTA DE IMAGENS: README/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
   12p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    3p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  zbuff.pdf                                 PASTA DE IMAGENS: zbuff/ | ================================================================================ | 
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    3p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
   11p  Smplst.pdf                                PASTA DE IMAGENS: Smplst/ | ================================================================================ |
    2p  Ccs2pos.PDF                               PASTA DE IMAGENS: Ccs2pos/ | ================================================================================ 
    3p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    3p  Artchg.pdf                                PASTA DE IMAGENS: Artchg/ | ================================================================================ |
    4p  README.PDF                                PASTA DE IMAGENS: README/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  README.PDF                                PASTA DE IMAGENS: README/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
   58p  mc32.pdf                                  PASTA DE IMAGENS: mc32/ | ================================================================================ | P
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  timtool.PDF                               PASTA DE IMAGENS: timtool/ | ================================================================================ 
    3p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  spumac10.pdf                              PASTA DE IMAGENS: spumac10/ | ================================================================================
    2p  README.PDF                                PASTA DE IMAGENS: README/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  README.PDF                                PASTA DE IMAGENS: README/ | ================================================================================ |
    3p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    3p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    6p  encvag_e.pdf                              PASTA DE IMAGENS: encvag_e/ | ================================================================================
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    8p  Spupc_e.pdf                               PASTA DE IMAGENS: Spupc_e/ | ================================================================================ 
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    4p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    3p  Finish.pdf                                PASTA DE IMAGENS: Finish/ | ================================================================================ |
    8p  Gnu.PDF                                   PASTA DE IMAGENS: Gnu/ | ================================================================================ | Th
    3p  License.pdf                               PASTA DE IMAGENS: License/ | ================================================================================ 
    2p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    3p  Readme.pdf                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    4p  Analog.pdf                                PASTA DE IMAGENS: Analog/ | ================================================================================ |
    3p  CALLBACK.PDF                              PASTA DE IMAGENS: CALLBACK/ | ================================================================================
    2p  CDDROP.PDF                                PASTA DE IMAGENS: CDDROP/ | ================================================================================ |
    8p  cdgenhlp.PDF                              PASTA DE IMAGENS: cdgenhlp/ | ================================================================================
    2p  CDSWITCH.PDF                              PASTA DE IMAGENS: CDSWITCH/ | ================================================================================
    4p  CHEKLIST.PDF                              PASTA DE IMAGENS: CHEKLIST/ | ================================================================================
    3p  DCACHE.PDF                                PASTA DE IMAGENS: DCACHE/ | ================================================================================ |
    3p  DECICONS.PDF                              PASTA DE IMAGENS: DECICONS/ | ================================================================================
    7p  Ds_servc.pdf                              PASTA DE IMAGENS: Ds_servc/ | ================================================================================
    4p  FLASHBAT.PDF                              PASTA DE IMAGENS: FLASHBAT/ | ================================================================================
    3p  Glblreg.PDF                               PASTA DE IMAGENS: Glblreg/ | ================================================================================ 
    2p  Guncont.pdf                               PASTA DE IMAGENS: Guncont/ | ================================================================================ 
    5p  H25BIOS.PDF                               PASTA DE IMAGENS: H25BIOS/ | ================================================================================ 
    2p  joystk.pdf                                PASTA DE IMAGENS: joystk/ | ================================================================================ |
    7p  mdecnote.pdf                              PASTA DE IMAGENS: mdecnote/ | ================================================================================
    2p  Memcard.PDF                               PASTA DE IMAGENS: Memcard/ | ================================================================================ 
   35p  mtrc13.pdf                                PASTA DE IMAGENS: mtrc13/ | ================================================================================ |
    3p  NeGcon.pdf                                PASTA DE IMAGENS: NeGcon/ | ================================================================================ |
    2p  note520.pdf                               PASTA DE IMAGENS: note520/ | ================================================================================ 
    2p  note588.pdf                               PASTA DE IMAGENS: note588/ | ================================================================================ 
    9p  ordtbl.pdf                                PASTA DE IMAGENS: ordtbl/ | ================================================================================ |
   19p  palguide.pdf                              PASTA DE IMAGENS: palguide/ | ================================================================================
    4p  perfpapr.pdf                              PASTA DE IMAGENS: perfpapr/ | ================================================================================
    2p  pretech.pdf                               PASTA DE IMAGENS: pretech/ | ================================================================================ 
    3p  PSXCONS.PDF                               PASTA DE IMAGENS: PSXCONS/ | ================================================================================ 
    3p  readme.pdf                                PASTA DE IMAGENS: readme/ | ================================================================================ |
    6p  REVC.PDF                                  PASTA DE IMAGENS: REVC/ | ================================================================================ | P
   62p  scee_dev.pdf                              PASTA DE IMAGENS: scee_dev/ | ================================================================================
   13p  sceenews.pdf                              PASTA DE IMAGENS: sceenews/ | ================================================================================
    2p  shft_jis.pdf                              PASTA DE IMAGENS: shft_jis/ | ================================================================================
   23p  sounread.pdf                              PASTA DE IMAGENS: sounread/ | ================================================================================
    3p  SPURAM.PDF                                PASTA DE IMAGENS: SPURAM/ | ================================================================================ |
    6p  TECHCHK.PDF                               PASTA DE IMAGENS: TECHCHK/ | ================================================================================ 
   81p  cdrom.pdf                                 PASTA DE IMAGENS: cdrom/ | ================================================================================ | 
   42p  controll.pdf                              PASTA DE IMAGENS: controll/ | ================================================================================
  123p  gte.pdf                                   PASTA DE IMAGENS: gte/ | ================================================================================ | CO
   32p  mdec.pdf                                  PASTA DE IMAGENS: mdec/ | ================================================================================ | C
   36p  overlay.pdf                               PASTA DE IMAGENS: overlay/ | ================================================================================ 
    3p  readme.pdf                                PASTA DE IMAGENS: readme/ | ================================================================================ |
   35p  bdldex.pdf                                PASTA DE IMAGENS: bdldex/ | ================================================================================ |
   50p  bdmcard.pdf                               PASTA DE IMAGENS: bdmcard/ | ================================================================================ 
   23p  dcenvmp.pdf                               PASTA DE IMAGENS: dcenvmp/ | ================================================================================ 
   27p  dcglddsk.pdf                              PASTA DE IMAGENS: dcglddsk/ | ================================================================================
   16p  fsdbovl.pdf                               PASTA DE IMAGENS: fsdbovl/ | ================================================================================ 
   22p  fsgpont.pdf                               PASTA DE IMAGENS: fsgpont/ | ================================================================================ 
   21p  fsinlin.pdf                               PASTA DE IMAGENS: fsinlin/ | ================================================================================ 
   18p  fslnklb.pdf                               PASTA DE IMAGENS: fslnklb/ | ================================================================================ 
   19p  mfanlog.pdf                               PASTA DE IMAGENS: mfanlog/ | ================================================================================ 
   43p  mflibds.pdf                               PASTA DE IMAGENS: mflibds/ | ================================================================================ 
   35p  mfmovi.pdf                                PASTA DE IMAGENS: mfmovi/ | ================================================================================ |
  134p  mfprfanl.pdf                              PASTA DE IMAGENS: mfprfanl/ | ================================================================================
   36p  rvsart.pdf                                PASTA DE IMAGENS: rvsart/ | ================================================================================ |
   74p  rvsndpg.pdf                               PASTA DE IMAGENS: rvsndpg/ | ================================================================================ 
   13p  snide.pdf                                 PASTA DE IMAGENS: snide/ | ================================================================================ | 
   16p  swsart.pdf                                PASTA DE IMAGENS: swsart/ | ================================================================================ |
   13p  tgpasqa.pdf                               PASTA DE IMAGENS: tgpasqa/ | ================================================================================ 
   20p  upgtedv.pdf                               PASTA DE IMAGENS: upgtedv/ | ================================================================================ 
   16p  upgtelt.pdf                               PASTA DE IMAGENS: upgtelt/ | ================================================================================ 
   56p  anim.pdf                                  PASTA DE IMAGENS: anim/ | ================================================================================ | S
   76p  graph.pdf                                 PASTA DE IMAGENS: graph/ | ================================================================================ | 
   22p  lcable.pdf                                PASTA DE IMAGENS: lcable/ | ================================================================================ |
    3p  README.PDF                                PASTA DE IMAGENS: README/ | ================================================================================ |
    3p  Readme.PDF                                PASTA DE IMAGENS: Readme/ | ================================================================================ |
    4p  Timexpe.pdf                               PASTA DE IMAGENS: Timexpe/ | ================================================================================ 
    4p  Timfmte.pdf                               PASTA DE IMAGENS: Timfmte/ | ================================================================================ 
   33p  SCPH-100_5th-Edition.pdf                  PASTA DE IMAGENS: SCPH-100_5th-Edition/ | ====================================================================
   53p  SCPH-101.pdf                              PASTA DE IMAGENS: SCPH-101/ | ================================================================================
  100p  SCPH-5500_5501_5502_5503.pdf              PASTA DE IMAGENS: SCPH-5500_5501_5502_5503/ | ================================================================
   21p  SCPH-7000.pdf                             PASTA DE IMAGENS: SCPH-7000/ | ===============================================================================
   29p  service_manual_scph_9000_3rd_ed.pdf       PASTA DE IMAGENS: service_manual_scph_9000_3rd_ed/ | =========================================================
   23p  Sony PlayStation One SCPH-7500 Series (S  PASTA DE IMAGENS: Sony_PlayStation_One_SCPH-7500_Series_(Service_Manual)/ | ==================================
   12p  Sony Playstation SCPH-7500 Service Manua  PASTA DE IMAGENS: Sony_Playstation_SCPH-7500_Service_Manual_1/ | =============================================
   12p  Sony Playstation SCPH-7500 Service Manua  PASTA DE IMAGENS: Sony_Playstation_SCPH-7500_Service_Manual_2/ | =============================================
   75p  Sound20.pdf                               PASTA DE IMAGENS: Sound20/ | ================================================================================ 
  104p  theorie-des-collisions.pdf                PASTA DE IMAGENS: theorie-des-collisions/ | ==================================================================
   23p  yarlinux.pdf                              PASTA DE IMAGENS: yarlinux/ | ================================================================================
```

---

## Resumo do Capítulo 1 (leitura)

**Cobertura:**
- **Lidos em lotes de até 10 (leitura direta):** 7 documentos gerais da PsyQ, **55 de 55 cabeçalhos** da API da Sony (kernel, CD, SPU, GPU, GTE, MDEC, memory card, controle, pcdrv, libc) e 35 exemplos (memory card e CD).
- **Indexados no RAG e consultados por assunto:** os **2.854 documentos de PS1** (458 PDFs + 2.396 `.txt`), em 53.436 trechos: `tools/docsearch/docsearch.py` (`search`, `show`, `docs`).
- **Fora do assunto:** 11.873 arquivos (Blender, LibreSprite, Dust3D) e 675 despejos `__reverso`.

**Ressalva sobre a fonte dos prompts:** o "Everything You Have Always Wanted to Know about the Playstation" (Joshua Walker, `psx.pdf`/`psone_hardware.pdf`) declara na introdução que mirou em **75% de precisão** e que "a maior parte é boato e dedução lógica; muito é só palpite". Toda afirmação dele usada nos prompts será conferida contra a Sony (Technical Reference) e o psx-spx antes de virar código.

**Correções para o Capítulo 2 (com fonte):**
| ID | Problema | Fonte |
|---|---|---|
| DT-51 | `EncodeTitle`: 7 símbolos ASCII viram códigos Shift-JIS diferentes dos da Sony (`"` e `'` viram extensões NEC/IBM proibidas pelo TRC) | `sample/memcard/DONGLE/ASC2SJIS.C` |
| DT-52 | Upload/alocação de amostras na SPU alinhados em 16 bytes; o DMA trabalha em blocos de 64 → pode sobrescrever a amostra seguinte | `LIBCHG_E.TXT` (libsnd 4.4) |
| DT-53 | DQA/DQB do `Ps1GteDepthQueuing` (Core/Studio) não estão no formato do hardware (Q8/Q24); falta `SetFogNearFar` no SDK do jogo | Library Reference p. 8-201 |
| DT-54 | `CDAudio_PlayTrack` depende do parâmetro de faixa do `CdlPlay` (não suportado por alguns emuladores) | `sdk/include/psxcd.h` + `sample/cd/tuto0` |
| DT-55 | A música da sala não repete ao fim da faixa (falta tratar `CdlDataEnd`/AutoPause) | `sample/cd/tuto/tuto3.c` |
| DT-56 | `spu_audio.c` redefine máscaras `SPU_VOICE_*` com valores diferentes dos oficiais | `LIBSPU.H` |
| DT-57 | SDK: faltam as constantes `EvSp*` oficiais restantes e os stubs de `firstfile/nextfile/erase` | `KERNEL.H`, `LIBAPI.H` |

### Capítulo 2 — resultado

Todos os itens comprovados pelos gates (`verify.py dotnet pytools runtime game iso assets antifake docs emulator`: PASS).

| ID | O que mudou | Prova |
|---|---|---|
| DT-51 | `MemoryCardFormat.EncodeTitle`: ASCII pela tabela da Sony (`AsciiToSonySjis`); fora do ASCII só SJIS dentro das faixas permitidas pelo TRC (não-Kanji 8140h–84BEh, Kanji nível 1 889Fh–9872h); acentos removidos antes | teste `AsciiFollowsTheSonyAscii2SjisTable` (95 caracteres) |
| DT-52 | Alocador e upload da SPU em blocos de 64 bytes | `SFXLOAD OK` no DuckStation |
| DT-56 | Máscaras `SPU_VOICE_*`/`SPU_COMMON_*` falsas removidas de `spu_audio.c` | build `-Werror` |
| DT-58 | Os sons da tabela global **não eram carregados** (o jogo tocava Sound RAM vazia). Novo `Assets_LoadGlobalSounds`: lê o VAG do CD (nome 8.3 do `AssetCdStager`), confere cabeçalho e tamanho, envia à Sound RAM e relê 64 bytes para comparar | `SFXLOAD OK \ASSETS\AUDIO\DOOR_OPE.VAG;1 22050 Hz` |
| DT-59 | `SPU_PlaySound` recebia o valor do registrador de pitch direto: um VAG de 22 kHz tocava no dobro da velocidade. Agora recebe a velocidade relativa (Q12) e calcula `taxa × velocidade / 44100` | `SFXTEST OK voz=0 pitch=2048` |
| DT-60 | (achado no teste) `v_attr.voice` recebia `1 << voz`; o SDK espera o **número** do canal: o pitch ia para outra voz | `SFXTEST` só passou depois da correção |
| DT-53 | Neblina da GTE no formato dos registradores: `SetFogNearFar` da Sony + equação do psx-spx, com a saturação da divisão em 1FFFFh quando SZ < H/2 (teste próprio e aviso no painel do Studio) | `ReferenceMathTests`, `Block2SiliconTests` |
| DT-54 | `CDAudio_PlayTrack`: `CdlGetTD` → `CdlSetmode(DA\|AP)` → `CdlSetloc` → `CdlPlay` **sem parâmetro**; devolve erro se a faixa não existe. `Seek` usa `CdlSeekP` (o `SeekL` não lê setores de áudio) | `CDDATEST OK faixa=2 ... avancou=38` |
| DT-55 | Repetição: callback de `CdlDataEnd` (só marca; roda em IRQ) e `CDAudio_Update` recomeça a faixa se o leitor ainda está no modo CD-DA | `CDDATEST OK ... repetiu_em=79 quadros` |
| — | `tools/cdrom_master.py --audio-track arq.wav` (repetível): faixas Red Book com pregap de 2 s e mínimo de 4 s; `make iso` usa `music/*.wav` (ordem alfabética → faixas 2, 3, ...); `verify.check_disc` valida as faixas pelo `.cue` | 2 testes novos em `test_cdrom_master.py` |
| DT-57 | SDK: as 19 constantes `EvSp*` do `KERNEL.H` (conferidas com o psx-spx) e os stubs B0 `cd` (40h), `firstfile` (42h), `nextfile` (43h), `erase` (45h), `undelete` (46h) — estavam declarados e **sem implementação** (erro de link ao usar) | `MCDIR OK arquivos=1 save_listado=1 erase=1` na BIOS real |

**Limitações conhecidas (anotadas, não resolvidas):**
- `CdlGetTD` só devolve minuto:segundo (o DuckStation arredonda para cima) e aponta o INDEX 01: o "fim" de uma faixa inclui o pregap da seguinte. A repetição usa o `CdlDataEnd` e não depende disso.
- Repetição da **última** faixa do disco (fim do disco em vez de troca de faixa): não comprovada no DuckStation. A esteira grava 2 faixas e testa a troca de faixa, que é o caso comum.
- O leitor tem um só cabeçote: carregar assets do CD interrompe a música (a sala chama `CDAudio_FadeIn` de novo).

**Licença do CD (item 4):** a Sony grava o conteúdo de `LICENSEA/E/J.DAT` na **System Area** do disco (campo "System Area File" do CD Generator); o arquivo é entregue aos licenciados e **não está na pasta**. Decisão no Capítulo 4.

### Capítulo 4 — licença do CD (decisão e implementação)

**O que o console exige (fontes: psx-spx "System Area" e "CDROM Protection"; Sony, notas técnicas do CD Generator):**
1. **Setores 0–15 (área de sistema):** setor 4 com o texto de licença ("Licensed by" + "Sony Computer Entertainment Amer/Euro/Inc."), setores 5–11 com o logotipo "PS" (um TMD que algumas BIOS comparam byte a byte com a cópia da ROM: a japonesa nunca aceita alteração; a europeia a partir da v4.0E também não). Esse conteúdo é o `LICENSEx.DAT`.
2. **Sinal "SCEx" no wobble do disco prensado:** um gravador de CD-R comum **não grava**. Por isso um CD-R, mesmo com a área de sistema correta, só dá boot em console com modchip (ou em emulador).
3. Textos de região/licença no cabeçalho do EXE (já gerados pelo `elf2exe`).

**Decisão:** a engine **não inclui** nenhum dado da Sony (o texto e o logotipo são material protegido e o arquivo só é entregue a licenciados). O masterizador aceita o arquivo **do próprio usuário**:
- `tools/cdrom_master.py --system-area LICENSEx.DAT` (formatos 16×2352, 16×2336 ou 16×2048, reconhecidos pelos bytes; cabeçalho/EDC/ECC refeitos para os LBAs 0–15; Form 1/Form 2 do arquivo mantido; erro se o setor 4 não tiver o texto de licença; a região encontrada é informada).
- `make iso` usa automaticamente o primeiro `license/LICENSE*.DAT` do projeto (variável `LICENSE_FILE`); como o Studio e a CLI chamam `make all iso`, vale para os três caminhos. A pasta `license/` e `LICENSE*.DAT` estão no `.gitignore`.
- Sem o arquivo, a área de sistema segue o layout do psx-spx com zeros (0–11 Form 1, 12–15 Form 2). O disco dá boot no DuckStation (gate `emulator`) e em console com modchip; a tela preta com o logotipo "PS" não aparece.
- `verify.check_disc` informa "texto de licença presente" ou "sem licença (zerada)" e confere o EDC dos setores Form 2.

**Provas:** 4 testes novos (`SystemAreaTests`) com uma área de sistema **sintética** (só o texto do setor 4 segue o formato documentado; o "logotipo" é padrão de teste); `make -n iso` repassa `--system-area license/LICENSEA.DAT`; gate `emulator` PASS com o layout novo.

**Não comprovado (depende de hardware e de arquivo que não temos):** boot de CD-R com licença real em console com modchip.
