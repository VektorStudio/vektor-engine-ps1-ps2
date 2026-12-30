# Painel de sincronização da rodada de correções da análise Reversa (AGENT SYNC LEDGER)

> Criado em 12/11/2026 a partir do modelo da análise
> (`<LOCAL_DOCS_REPO>\_reversa_sdd\concorrencia\AGENT_SYNC_LEDGER.md`). Só se acrescentam
> linhas; nada é apagado. O plano é o `…\_reversa_sdd\execucao\PLANO_SESSAO_UNICA.md` (caminho B: uma sessão só).

| Sessão | Papel | Ramo | Estado |
|---|---|---|---|
| PS1 Engine Studio continuação (esta pasta) | EXECUTORA | `teste/claire-em-codigo` | ATIVA |
| Reverse Engine - Ps1 e Ps2 (a pasta da análise) | REVISORA | — | ATIVA |

## Registro

Formato: `- [EXECUTORA] PNN <arquivos> — <resultado dos gates; o que não foi testado>`

- [INÍCIO] 12/11/2026: a trava do Reversa liberada pelo usuário (`allowLegacyEdits: true`, a pasta do projeto); o
  trabalho pendente commitado antes da rodada (35f0c83a), sem os arquivos protegidos do usuário e sem o lixo de build.
- [EXECUTORA] P22 `engines/ps2/modelo3d/src/cache.h` (novo), `mpeg.c`, `main.c` (IniciarDesenho), as cópias em
  `projects_ps2/MeuJogoPS2` e `OFarolDaIlhaCinza`, `tools/verify/dma_flush.py` e o teste, `verify.py` (`_cache_fim` nos
  gates ps2 e docs) — gate ps2 aprovado (13/11, 554 testes .NET do PS2, Farol pelo disco 206 ok); fica para o P07:
  a cópia do `projects_ps2/MeshDepth` (`mpeg.c` e o `IniciarDesenho` do `main.c`).
- [EXECUTORA] P09 `engines/ps2/modelo3d/src/vu1.c`, `vu1.h`, `main.c` (o autoteste VU1PREFIXO), as cópias em
  `projects_ps2/MeuJogoPS2` e `OFarolDaIlhaCinza`; a conferência do VU1PREFIXO no `tools/verify/ps2.py` entrou no
  commit do P32 (o mesmo trecho) — gate ps2 aprovado (13/11, VU1PREFIXO OK nas rodadas da engine); fica para o P07: a
  cópia do `projects_ps2/MeshDepth`.
- [EXECUTORA] P32 PS1: `projects/MeuJogoPS1/src/memcard.c`, `include/memcard.h`, `src/main.c` (o MCABTEST, os testes
  do save juntados em 2 gravações e o aviso no menu); PS2: `engines/ps2/modelo3d/src/cartao.c`, `cartao.h`, `main.c`
  (o CARTAOABTEST) e as cópias no `MeuJogoPS2` e no `OFarolDaIlhaCinza`; Studio: `Ps2Cartao.cs`, `MemoryCardFormat.cs`
  e os testes `SaveDuasCopiasTests`, `Ps2CartaoTests`; gates: `tools/verify/emulator.py` (MCABTEST),
  `tools/verify/ps2.py` (CARTAOABTEST e VU1PREFIXO) — gate ps2 aprovado (13/11, CARTAOABTEST OK; o buffer de leitura no
  heap, porque os 8 KB fixos estouravam o limite de memória do Farol no Play!); o gate do emulador do PS1 (MCABTEST) é
  o desta rodada; fica para o P07: as cópias da DT-460; aberta a DT-459.
- [EXECUTORA] P03 `projects/MeuJogoPS1/src/filme_q12.c`, `include/filme_q12.h`,
  `src/Ps1Engine.Core/MathFix/Ps1QuaternionQ12.cs`, `tests/Ps1Engine.Tests/Filme3dTests.cs` — gate emulator aprovado
  (13/11, FILMEQ12 OK: 5/5 Nlerp, 18/18 Slerp iguais ao Studio, a raiz 6/6; MCABTEST OK); 48 testes .NET do quatérnio e
  do Filme 3D aprovados; conferido antes contra a referência em Python. O 0,9995 do PS2 não mudou (o prompt pede
  perguntar antes). Fica para o P07: o `filme_q12.c` do CasaFechada, do FarolDoPs1, do Task_Fools e do ValeDoEspinho.
- [EXECUTORA] P05 PS1: `projects/MeuJogoPS1/src/character.c`, `src/main.c` (o autoteste IKGRANDE),
  `tools/verify/emulator.py`; PS2: `engines/ps2/modelo3d/src/ik.c`, `ik_rampa.c` e as cópias no `MeuJogoPS2` e no
  `OFarolDaIlhaCinza` — gate emulator aprovado (13/11, IKGRANDE OK 12/12, pior erro 0,1% da perna); a rodada do Farol
  pelo disco (IKRAMPA OK: 484 casos, 4 com osso zero, 0 NaN); a cópia em Python da conta do PS1: a fórmula velha errava
  2 de 12 (a perna de 8000). Não rodou o gate ps2 completo depois da guarda do osso zero (só a rodada do disco). Fica
  para o P07: o `character.c` e o `main.c` do CasaFechada, do FarolDoPs1, do Task_Fools e do ValeDoEspinho, e o
  `ik.c` do MeshDepth.
- [EXECUTORA] P04 `runtime/include/math_fix.h`, `projects/MeuJogoPS1/include/math_fix.h`, `src/main.c` (o autoteste
  MATHFIX), `src/Ps1Engine.Core/MathFix/Ps1MathFix.cs`, `tests/Ps1Engine.Tests/MathFixTests.cs`, `tools/verify/emulator.py`
  (exige o MATHFIX; `PS1_RODADAS=jogo`); de passagem, `room_render.c`/`.h` e o `TRANSPREP` do `main.c` com o motivo da
  sala lida recusada (DT-461) — gate emulator aprovado (13/11, MATHFIX OK: mul, div, invsqrt, dist, dot e cross 1000/1000,
  pior invsqrt 0,7% até 2^22, pior distância 8,6%, as tabelas 20/20; 1000 divisões em 19 linhas pelo div de 32 bits contra
  80 pelo de 64); 5 testes xUnit aprovados. Antes disso o gate reprovou 2 vezes no TRANSTEST (DT-461, a falha depende do
  lugar do código). Decisões: a distância usa os três eixos em ordem (a fórmula do pedido erra 50% com o y dominante); o
  `-mno-fpu` fica nos Makefiles (o GCC 12.3 não conhece a opção, mas o `filter-out` já a tira antes de compilar, e o Studio
  exige a palavra no Makefile: `MainWindow.Emulador.cs`). Proposta para o P07: um `math_fix.h` só (hoje runtime e projeto
  diferem só em 3 linhas de comentário). Fica para o P07: o `math_fix.h` e o MATHFIX dos outros `projects/*`.
- [EXECUTORA] P06 `runtime/include/engine_types.h` (TexCoord 8 bytes), `math_fix.h` nas duas cópias (Vec3Q12 8 e Mat3Fix
  20 bytes), `engine_hal.h`/`backend_ps1.c`/`runtime/src/main.c` (o `vertex_count`, o descarte contado e o HALINDICE),
  `projects/MeuJogoPS1/src/room_render.c` (o `semi_mark` e o pool quase cheio no SEMITRANSTEST), `sprite3d.c` (as duas
  paredes do autoteste dentro da OT), `tools/verify/alinhamento.py` e o teste, o gate `alinhamento` no `verify.py`, o
  `emulator.py` (exige o HALINDICE), o modelo do `math_fix.h` no `MainWindow.EditorCodigo.cs` — gates emulator aprovado
  (13/11: HALINDICE, SEMITRANSTEST com o pool quase cheio, SPRITETEST, TRANSTEST) e alinhamento aprovado (0 novas, 8
  conhecidas, DT-462); 3 testes do alinhamento aprovados; o Studio compila. Achados: o DR_TPAGE nunca faltava no
  `draw_tri` (a reserva de um POLY_GT3 cobre o G3 + o DR_TPAGE; agora um `_Static_assert` prova); das 79 chamadas
  `addPrim`, só as 2 do autoteste dos sprites não conferiam o índice. Fica para o P07: o `room_render.c`, o
  `sprite3d.c` e o `math_fix.h` dos outros `projects/*`.
- [EXECUTORA] P17 `projects/MeuJogoPS1/src/room_render.c` (flash_cos2 e os comentários de faixa), `character.c` (a faixa
  das 9 multiplicações), `src/main.c` (o autoteste FLASHFAIXA), `src/Ps1Engine.Core/World/Flashlight.cs`,
  `tests/Ps1Engine.Tests/FlashlightFaixaTests.cs`, `tools/verify/emulator.py` (exige o FLASHFAIXA) — gate emulator aprovado
  (13/11: FLASHFAIXA 12/12 com a lanterna de 20 m, o fim do facho a 18 m aceso; FLASHTEST OK); 9 testes .NET da lanterna
  aprovados. A premissa da auditoria não confere: o fx/fz é Q12 (normalizado para 4096), não Q16, e o `along` não
  estoura. O estouro real era outro: o `along² << 12` em 32 bits, acima de ~11,3 m de alcance (o Studio aceita até 20 m),
  apagava o fim do facho. Fica para o P07: o `room_render.c` dos outros `projects/*` (todos com alcance de 5 a 8 m hoje).
- [EXECUTORA] P27 `runtime/include/math_fix.h` e `projects/MeuJogoPS1/include/math_fix.h` (o seno pelo `isin`/`icos`; saíram
  a tabela e as 16 funções só declaradas), `runtime/src/camera.c` (o `isin` e sem int64), `runtime/src/main.c` (o
  autoteste SENO), `tools/verify/alinhamento.py` e o teste (nada declarado sem definição no `math_fix.h`, no gate
  `alinhamento`), `tools/verify/emulator.py` (exige o SENO), o modelo do `math_fix.h` no `MainWindow.EditorCodigo.cs` —
  gates emulator aprovado (13/11: SENO OK nos 4096 ângulos e nos 360 passos da câmera), runtime e alinhamento aprovados;
  4 testes do alinhamento aprovados; o Studio compila. Escolha: a opção (b) do pedido, sem a tabela de 8 KB (o pedido
  recomenda; a decisão não muda o jogo e volta atrás fácil). Fica para o P07: o `math_fix.h` dos outros `projects/*`.
- [EXECUTORA] P26 `engines/ps2/modelo3d/src/orwf.h` e `orwf_core.c` (a arena linear do orwf: `orwf_alloc` só avança,
  `orwf_arena_free` zera), `rw.c` (`OrwfPedir`/`OrwfSoltar` com o pico medido, um buffer só por .txd, o `Rw_TesteCiclo`
  de 50 cargas de 4 modelos), `rw.h`, `main.c` (o RWCICLO nas rodadas do ps2gl e normal, e no `TESTE_ARENA_MEMORIA`),
  as cópias em `projects_ps2/MeuJogoPS2` e `projects_ps2/OFarolDaIlhaCinza`, `tools/verify/ps2.py` (exige o
  `RWCICLO OK` onde há RWNATIVO; o `compor` lê a saída com `errors="replace"`). Dois acertos achados no gate: a mensagem
  curta quando passa (a linha longa enchia o registro da demonstração, que emenda dois boots) e a arena da sala criada
  antes da 1ª carga, com o teste reprovando se o heap não voltar como estava (o bloco solto do orwf deixava um buraco de
  ~70 KB embaixo da arena, o Farol alocava em outros endereços e o ponto da ilha (-10,10) caía para um quadro de 33 ms).
  Gate ps2 (13/11): todas as rodadas do emulador aprovadas, o Farol com 101 pontos a 60 fps e o pior quadro em 16,9 ms;
  o único FAIL foi o teste das demos, por causa do `controle.c`/`.h` do commit BC2 (outra sessão), não copiados para as
  demos; a cópia vai num commit à parte. Ficam para depois: as cópias do MeshDepth (P07), a carga assíncrona do disco
  (depende do P14) e o bloco da VRAM da sala que nunca é solto.
- [EXECUTORA] P19 `sdk/src/ps1_kernel_context.s` (o `Ps1Kernel_SafeFlushCache` espera o bit 24 do CHCR dos canais 0, 1
  e 2 com limite de 0x100000 leituras por canal e devolve -1 se um não parou; antes lia os bits de habilitação do DPCR e
  o laço nunca saía, porque o canal 2 fica sempre habilitado. A chamada ao FlushCache da BIOS, A0:44, virou chamada de
  verdade, com o `$ra` guardado e os 16 bytes do o32; saiu o `Ps1Kernel_AtomicHalt`, que só fazia `jr $ra`),
  `runtime/include/ps1_kernel.h` e a cópia em `projects/MeuJogoPS1/include` (os protótipos, que os vetores são o
  `TCB.reg`, e a nota do HI/LO: a BIOS guarda nas interrupções pelo HookEntryInt; o `crt0_baremetal.s` precisaria de
  um handler próprio), `runtime/src/main.c` (autoteste KCTX: o flush volta com o DMA parado; o ContextSwitch de ida e
  volta guarda e devolve HI=0x12345678 LO=0x0BADF00D), `tools/verify/emulator.py` (exige o KCTX OK na rodada do
  runtime). Escolha: a opção (b) do pedido (corrigir). Gate emulator (13/11): KCTX, SENO e HALINDICE OK, jogo e 2D
  aprovados; a rodada do editor de personagem estourou os 240 s porque o gate da bancada de outra sessão abriu outro
  DuckStation no meio; sozinha ela passou com todos os marcadores. Cópias que levam o mesmo `.s` (P07): CasaFechada,
  FarolDoPs1, MeuJogoPS1_2D, Task_Fools, ValeDoEspinho e a bancada (todas usam o `sdk/` único, então já recebem; os
  `include/ps1_kernel.h` das cópias, se existirem, vão no P07).
- [EXECUTORA] P20 `projects/MeuJogoPS1/include/ps1_spad_map.h` (novo: o mapa do scratchpad, com a tabela VLC do vídeo em
  0x000..0x2A3, 676 B, e a área do jogo de 0x2A4 ao fim, 348 B, para o P01; `_Static_assert` nas duas), `src/fmv.c` (a
  tabela pelo mapa e `_Static_assert(sizeof(VLC_TableV2) == 676)`), `ps1_custom.ld` (reprova a montagem se algo cair na
  seção `.scratchpad`, que começa em cima da tabela VLC), `runtime/include/ps1_scratchpad.h` (os 536 B "de expansão
  segura" viram 216 livres e 320 de margem, e `_Static_assert(sizeof == 1024)`). Escolha: a área do jogo fica depois da
  do vídeo, sem variável de fase (os dois nunca se pisam). A trava do autoteste do sprite já tinha entrado no P06. Gate
  emulator (13/11) aprovado: STRTEST 58/58 quadros, as salas, o runtime e o KCTX. Cópias que precisam do mapa e do
  `fmv.c` (P07): CasaFechada, FarolDoPs1, MeuJogoPS1_2D, Task_Fools, ValeDoEspinho.
- [EXECUTORA] P33 (14/11/2026): a leitura do CD em segundo plano (`cd_stream.c`) repete o pedido que falha até 8 vezes
  (`CD_STREAM_TENTATIVAS`) e trata a tampa aberta (o bit 0x10 do CdlNop): o jogo pausa com "TAMPA DO CD ABERTA" e a
  leitura volta quando ela fecha. O roubo de voz do SPU (`spu_audio.c`) não liga o som novo no mesmo quadro do KEY_OFF:
  ele espera o quadro seguinte (`SPU_ComecarAdiados`), sem o estalo. Autotestes CDSTREAMTEST e SPUROUBOTEST no gate
  emulator (14/11, aprovado, 1595 s). Não feito: a medida do estalo no WAV gravado do DuckStation (o teste prova a
  ordem do KEY_OFF e do KEY_ON, não o som). Cópias para o P07: CasaFechada, FarolDoPs1, MeuJogoPS1_2D, Task_Fools,
  ValeDoEspinho.
- [EXECUTORA] P21 (14/11/2026): a cor de limpeza do quadro sai de uma função só (`CorDoFundo` no `main.c`), a mesma
  cor da atmosfera que vai para o FarColor da GTE; achado: a limpeza já usava o `Atmosphere_GetClearColor` a cada quadro.
  Autoteste NEBLINACOR: nos 4 presets e numa cor livre, RFC/GFC/BFC (controle 21-23) = a cor << 4. Comentários com a
  dedução da neblina (`atmosphere.c`, a fórmula do SetFogNearFar, ADR-005) e o porquê do corte no plano próximo
  (`room_render.c`). Gate emulator (14/11) aprovado: NEBLINACOR OK 5 de 5. Cópias para o P07: CasaFechada, FarolDoPs1,
  MeuJogoPS1_2D, Task_Fools, ValeDoEspinho.
- [EXECUTORA] P16 (14/11/2026): o levantamento da HAL. O jogo (`main.c`: OT de 4096, pool de 128 KB x 2) e a HAL
  (`runtime/`) usam os mesmos números com definições separadas. Escolha: a opção (b), a HAL como a base comum, feita
  dentro do P07 (a engine única). Feito agora: a medida do pico do pool (`PS1ENGINE:POOL` no PrintPerf). Gate emulator
  (14/11): a sala 1 do MeuJogoPS1 chega a 15.804 de 131.072 bytes (12%), registrado no `RamMapa.cs`. A redução do pool
  espera a medida da maior cena (o Hollow Creek no gate sala); nenhuma memória liberada ainda.
- [EXECUTORA] P01 (14/11/2026): a divisão de triângulos do `room_render.c` sem recursão. `draw_tri_one` decide (feito,
  dividir ou cortar no plano próximo) e `draw_tri_pilha` percorre os pedaços por uma pilha de trabalho de 14 itens no
  scratchpad (`RrWork`, 44 B), revezando a área da tabela VLC com o vídeo pela fase (`g_spad_fase`; o `fmv.c` marca
  VÍDEO enquanto toca; na fase do vídeo a divisão não escreve e conta o pedaço perdido). A pilha do pior caso caiu de
  ~1.592 B para ~232 B; o gate de pilha não acha recursão (pior caminho 3.976 B). Gate emulator (14/11) aprovado, com
  a mesma saída de antes: TEXSUBTEST 216 tri sem correção e 329 com 8 px, 53 divisões, os mesmos 7.532 e 11.756 bytes.
  A conferir: o tempo de CPU da sala com a divisão subiu de 342 para 367 linhas (+7%; sem divisão 238 -> 232). A linha
  pontilhada e o desalinhamento do chão que o usuário viu (14/11) já existiam antes (os mesmos triângulos): é a emenda
  entre um triângulo dividido e um vizinho inteiro (T-junction), defeito da engine, na fila. Cópias para o P07:
  CasaFechada, FarolDoPs1, MeuJogoPS1_2D, Task_Fools, ValeDoEspinho.
- [EXECUTORA] Sincronia das demos do PS2 (14/11/2026): o `controle.c/.h` e o `gs_leitor.c/.h` da engine (mudados
  pela sessão da bancada nos commits 5c9ab8ba e 68df8c2f) copiados para o MeuJogoPS2 e o OFarolDaIlhaCinza; o teste
  `Ps2AtualizarEngineTests` (as demos iguais à engine) passa 3/3 e o gate ps2 de 14/11 passou.
- [EXECUTORA] P39 (14/11/2026): o PS2 sem recursão e sem espera sem fim. A árvore de setores do RenderWare
  (`rw.c`) por laço com pilha fixa de 130 (a funda demais recusada com erro; RWSETOR: 100 níveis = 300 vértices,
  200 recusados); `orwf_*`/`octree.c` com o limite da recursão declarado (`pilha:`); a pilha do EE conferida
  pelo grafo do GCC (`-fcallgraph-info`, `ps1cli pilha --ps2`, `Ps2Pilha.cs`): pior caminho 22.624 de 131.072 B.
  As esperas de DMA com prazo (`Esperar_Dma`, 5 quadros, a tela de crash diz o canal e os registradores;
  DMAESPERA) e a do percurso medida. O mapa do scratchpad (`spr.h`, a fase entre o vídeo e o jogo). Correções do
  1º gate: o percurso vai ao jogo sem as linhas de comentário (o script do Mesh Depth passava 171 B dos 64 KB) e o
  2º boot da demonstração guarda 1/4 do registro (enchia). Gate ps2 (14/11, 2ª rodada) aprovado.
- [EXECUTORA] P10 (14/11/2026): o mapa da memória da VU1 num lugar só (`vu1.h`: VU1_QWORDS, VU1_LUZ_QW = 6,
  VU1_TETO, VU1_CEL e os `_Static_assert`), o cabeçalho do `vu1.vsm` corrigido (30 ossos em 896..1015, não 32),
  o `vu1.c` pelos nomes (o teste do recorte guarda e repõe os 6 qwords da luz, não 4) e o gate `ps2` confere os
  endereços fixos escritos no `vu1.vsm` (1016..1021) contra o `vu1.h` (MAPA_VU1; reprovou o mapa errado de
  propósito). Gate ps2 (14/11) aprovado.
- [EXECUTORA] P30 (14/11/2026): só a verificação e o comentário. O `packet2_utils_vu_add_start_program` do
  ps2sdk instalado põe FLUSH antes do MSCAL: o UNPACK do lote N+2 só chega depois do XGKICK do lote N (sem
  corrida no buffer duplo). Explicado no `vu1.c`. O gate VU1CORRIDA no console e a troca por FLUSHE ficam para
  quando houver a medida no SCPH-90006 e o aval (o PCSX2 serializa os paths).
- [EXECUTORA] P25 (14/11/2026): a água transparente (alfa abaixo de 128) não grava mais o Z: na VU1 (o ZBUF
  com a máscara em volta dos lotes) e nos pedaços pelo EE, que antes iam na lista dos opacos (a borda da água
  saía opaca e gravava o Z) e agora vão depois dos opacos com o ALPHA (`EmitirAguaEE`). Partículas, decals,
  sombras e reflexo já tinham ZMSK = 1. Autoteste AGUAZ (lido da tela): transparente 3520 de 3520 pixels do
  quadrado de trás aparecem, opaca 0. Gate ps2 (14/11) aprovado.
- [EXECUTORA] P31 (14/11/2026): a sincronia do vídeo com o som medida (`SomVideo_SincQuadro`: o tempo do quadro
  menos o som que já saiu do anel do audsrv). Gate ps2 (14/11, emuladores): MPEG médio -4,4 a -7,6 ms e o maior
  -18,7 ms; Theora médio -6,6 ms e o maior -16 ms (o som um pouco na frente). Abaixo de 1 quadro (33 ms): o
  descarte de quadros atrasados não entra. Falta a medida no SCPH-90006 (regra 24).
- [EXECUTORA] P35 (14/11/2026): o limiar do bloom no próprio GS (o retângulo da cor T tirado da imagem pequena
  com (Cd - Cs) e o COLCLAMP; o ganho volta na soma, FIX até 255). `Efeitos_BloomLimiar` e o Lua
  `ps2.bloom(forca [, limiar])`; sem limiar, o bloom de antes. BLOOMTEST com o limiar 180: o branco brilha (35 a
  1 px) e o cinza 50% não (0). O 1º gate mediu a 5 px e deu 0 (o halo fraco que o limiar corta): o teste mede a
  1 px. Gate ps2 (14/11, 2ª rodada) aprovado. Falta a comparação de imagens numa cena com luzes.
- [EXECUTORA] P11 (14/11/2026), a 1ª parte: a medida. O link embrulha o malloc/calloc/realloc/memalign
  (`malloc_conta.c`, `--wrap`) e o laço do jogo conta o que aloca, com o lugar (o gate acha a função pelo ELF).
  Gate ps2 (14/11): no modelo3d, o 1º quadro monta a sala (MontarObjetos, Octree_Montar, Luz_Normais,
  Lod_Reduzir, um packet_init) e os quadros 140-150 são o teste do cartão; no Farol, 763 chamadas em 330
  quadros, 105 depois do quadro 2, com a tabela de 8 lugares cheia no 1º quadro (os lugares de depois não
  aparecem). Próximo: a tabela maior e a contagem por lugar depois do quadro 2, e então o gate reprova > 0.
- [EXECUTORA] P24 (14/11/2026): só o comentário do `vu1.h` (quem recorta: o EE no padrão, a VU1 com RECORTE=vu1
  e SKINBORDA=vu1recorte). O encadeamento dos laços do `vu1.vsm` espera a medida no console: o percurso fica em
  60 fps em todos os pontos e os emuladores não medem a VU1 (DT-475).
- [EXECUTORA] P13 (14/11/2026): não feito, com o porquê no `telafx.c`. O grão são 96 pontos de 2x2 (~384
  pixels por quadro); o quad de tela inteira com textura de ruído pintaria os 286.720 pixels e ocuparia 16 KB
  de VRAM: mais caro. Junto: a DT-475 (o P24) e a DT-476 (o chão do PS1 com a fresta na emenda da divisão).
- [EXECUTORA] SPU do PS1 (14/11/2026): a voz só é dada como livre pelo ENDX 2 quadros depois do KEY_ON (era "outro
  quadro"): o som ligado no fim do quadro N e contado logo depois do VBlank via o ENDX do som anterior e saía livre
  (o SPUGROUPTEST reprovou no gate emulator de 14/11: 2 vozes ocupadas viraram 1). Gate emulator (14/11, 2ª rodada)
  aprovado: SPUGROUPTEST OK.
- [EXECUTORA] P29 (14/11/2026), o PS1: a zona morta do analógico radial por direcional (`stick_q12` no
  `input_map.c`, `GameControls.StickQ12` no Studio, a raiz inteira igual nos dois): dentro do círculo os dois eixos
  zeram; fora, a força pela distância e a parte de cada eixo pelo eixo maior (a diagonal fraca não cola num eixo e a
  toda inclinada continua 4096 nos dois; o curso -128 vira -127). A pressão sem o modo de pressão no PS2 já saía 0
  ou 255. Testes: GameControlsTests (o caso novo) e o INPUTTEST do gate emulator (28 casos iguais ao Studio), aprovado
  em 14/11. A parte do PS2 (controle.c) vai no gate ps2. Pitch da câmera do PS1 não conferido ainda.
- [EXECUTORA] P37 parte A (14/11/2026), o PS1 e o Studio: o ease 2 ("curva") na câmera das cenas, Catmull-Rom
  por eixo em inteiros (`Cutscene_CurvaQ12`; os giros desenrolados em volta da chave e curvados em x8 para caber
  em 32 bits), a mesma conta no Studio (`CutsceneMath.CurvaQ12` e a prévia em float) e a caixa "Curva pelos
  vizinhos" no editor. Autoteste CUTCURVA: a soma dos 200 pontos 1836507477 igual à do Studio, as pontas nas
  chaves. Gate emulator (14/11) aprovado. A parte do PS2 (cinematica.c, a marca "curva") vai no gate ps2; a parte
  B (o pacote por sala) espera a medida da carga.
- [EXECUTORA] P38 parte 1 (14/11/2026): o 4º muro contra o float no PS1, no binário (`tools/verify/float_binario.py`:
  o objdump do MAIN.ELF e nenhuma instrução do COP1, com a função de cada uma), no gate `pilha`. O jogo passou (0); um
  .c de teste com float, sem as travas, reprovou com 5 instruções na função dele. Partes 2 (o linter de alinhamento a
  16 no PS2) e 3 (o DVD-R físico) na fila.
- [EXECUTORA] P18 (14/11/2026): o trabalho que não depende da GTE entre o RTPT e a 1ª leitura dela (a CPU travava
  ~23 ciclos), preso no lugar pelo `RR_FIXA` (o GCC o descia), em 5 pontos do `room_render.c`; conferido no
  objdump (nenhum RTPT colado no cfc2 do FLAG). Medida (TEXSUBTEST, gate emulator): sem divisão 232 -> 224 linhas,
  com 8 px 367 -> 357 (~3%). A imagem é a mesma (os mesmos triângulos e bytes).
- [EXECUTORA] P02 (14/11/2026): não feito, com o porquê no `room_render.c` (semi_mark). A 2ª OT só para os
  misturados, desenhada depois da opaca, erra no PS1: sem Z-buffer, a fumaça atrás de uma parede sairia por cima
  dela. Na mesma OT, na profundidade dele, o misturado já fica certo. A 2ª lista vale com Z-buffer (o PS2, P25).
- [EXECUTORA] P11b (14/11/2026): a tabela do malloc do laço do PS2 guarda 32 lugares (com 8 o Farol enchia no
  1º quadro); os lugares da montagem da 1ª sala (quadros 1 e 2) não vão linha a linha, e no quadro 330 sai cada lugar
  que alocou depois do quadro 2 (MALLOCQUADRO depois), lido pelo ps2.py. Gate ps2 APROVADO (555 testes .NET).
- [EXECUTORA] P29 no PS2 (14/11/2026): a zona morta radial dos direcionais (controle.c, Direcional: raio 0,12, a
  força de 0 na borda a 1 no fim do curso, a direção mantida). O CONTROLETEST confere o centro com ruído, a diagonal
  fraca, a diagonal igual e a toda inclinada: 0 erros no gate ps2 APROVADO.
- [EXECUTORA] P37 no PS2 (14/11/2026): a curva Catmull-Rom nas marcas de câmera das cinemáticas (Cin_Curva, o 7º
  campo "curva" no script.c e no Ps2Cinematicas.cs). CINEMATEST: a curva nas marcas 2.000 e 3.000, a velocidade
  1.998 e 2.002 dos dois lados; gate ps2 APROVADO.
- [EXECUTORA] P34 no PS2 (14/11/2026): o gatilho de cena ganha a ação "evento" (ao_entrar uma vez, ao_ficar a
  cada N quadros, padrão 30, ao_sair uma vez) no Ps2Cena.cs, com o teste EventTriggerGivesOneEnterTheStayRhythmAndOneExit
  rodando o Lua gerado; gate ps2 APROVADO (555 testes .NET).
- [EXECUTORA] DT-476 (14/11/2026): o chão do PS1 sem a fresta. A divisão contra a textura afim passou a ser pela aresta
  (room_render.c: edge_over, split_edges), então os vizinhos cortam a aresta comum no mesmo ponto. Fotos da sala 1 antes e
  depois mandadas ao usuário; o gate emulator APROVADO com as 4 fotos fixas do MeuJogoPS1 novas (o chão e o instante da
  foto). TEXSUBTEST com 8 px: 367 -> 362 linhas. Junto: a foto da sala (PS1_FOTO_SALA) do MeuJogoPS1 voltou a compilar
  (chamava a RoomRender_SetFlashAim, que só o Hollow tem: o P07 junta); e as linhas das DT-477, 478 (fechada: já existia),
  479 e 482 no DIVIDAS.
- [EXECUTORA] P34 no PS1 (14/11/2026): as áreas de evento do roteiro (entrar, ficar a cada N quadros, sair, a uma vez).
  script_vm: SCRIPT_EV_AREA_ENTRAR/FICAR/SAIR, a tabela fraca g_ScriptAreas e Script_Areas no GameplayUpdate;
  ScriptCompiler: "area N sala R x0 z0 x1 z1 [cada Q] [uma_vez]" e os eventos entrar_area/ficar_area/sair_area.
  AREATEST (gate emulator APROVADO): 4 eventos no caminho (1 entrar, 2 ficar, 1 sair); a uma vez, 2.
- [EXECUTORA] P28 no PS1 (14/11/2026): a máscara por peça (Character_Mask pelas pernas do IK e o Quadril;
  Character_BlendMatrixMask e DrawBlendMask), o root motion (CharRaiz: o quadril do clipe sem laço move o inimigo pela
  colisão e o desenho desconta o que andou), o limite de distância (COMBAT_LONGE 24 m com 2 m de folga: o inimigo e o NPC
  longe não pensam, não animam, não são desenhados e não contam como perseguindo; o PS2 usa 48 m) e o Doppler dos sons
  longos com lugar (desligado por padrão; pitch = base x (1 + v/c)). Autotestes MASCARATEST (0 matrizes fora), RAIZTEST
  (erro 0, o pé apoiado deslizou 0), LONGETEST e DOPPLERTEST; o DORMETEST e o AITEST seguem a 40 m com o limite
  desligado só neles. Gate emulator APROVADO. O Studio não gera as máscaras (saem dos nomes e das pernas do IK, já no EXE).
- [EXECUTORA] P12 no PS2 (15/11/2026): o Half-Lambert opcional na luz (`ps2.luz_modo("half_lambert")`, `Luz_Modo`;
  `LUZ ?= sh` no Makefile): cor * (0,5 n.d + 0,5)^2 por luz, mais a ambiente, nas entradas CorLuz, TexLuz e SkinLuz da
  VU1 e na conta do EE. Autoteste LUZHLTEST: diferença 0 entre a VU1 e o EE em 1008 vértices (2733 canais diferentes
  do SH). O cel, o morph e o recorte da VU1 seguem no SH (DT-479). Gate ps2 APROVADO.
- [EXECUTORA] P28 no PS2 (15/11/2026): a máscara por peça no clipe por cima (`ps2.clipe(nome, repetir, mascara)`), o
  root motion (o jogador anda pelo caminho da raiz, com a colisão; RAIZTEST erro 0%), o limite de distância das
  entidades (`ps2.entidades_longe`, 48 m com 2 m de folga; ENTLONGETEST) e o Doppler. Junto, a medida do percurso do FPS
  corrigida (teste/percurso.lua): a 1a leitura da medida era o último quadro do assentar (o ps2.fps() dá o quadro
  anterior); o quadro de 33,2 ms na ilha (-10, 10) do Farol, que aparecia já no HEAD, saiu. Gate ps2 APROVADO: demo 101
  pontos a 60 fps (pior 16,9 ms), Mesh Depth 7 e 2D 28 pontos a 60 fps. Copiado para MeuJogoPS2 e OFarolDaIlhaCinza.
- [EXECUTORA] P07 (15/11/2026), a engine única do PS1: o código da engine sai de projects/*/src e include para
  engines/ps1 (como o sdk); CasaFechada, FarolDoPs1, MeuJogoPS1 e Task_Fools guardam só os dados (os *_data.c/.h, os
  gerados e o jogo_config.h), com o Makefile novo (ENGINE_DIR ?= ../../engines/ps1) e o ps1_custom.ld igual (com a trava
  do P20 que faltava nos três). O Studio/ps1cli acham os módulos na engine (TemModuloPs1, CaminhoPs1: o sprites_data.c e
  o lang_data.c deixariam de ser gerados sem aviso), o 🔄 Atualizar a engine migra um projeto velho (Removidos, com a
  cópia em engine_anterior/), e os gates copiam só engines/ps1/src e include (o terceiros/ fora do git tem repositórios
  só de leitura). O gate emulator aceita o LONGETEST SKIP num jogo sem inimigo na sala. Provas: 14 testes .NET
  (EngineUnicaPs1, AtualizarEngine, CliContracts); ps1cli build dos 3 jogos com 0 avisos; gate emulator APROVADO no
  MeuJogoPS1, CasaFechada e Task_Fools; o FarolDoPs1 reprova no INPUTPLAY e no TEXFARTEST igual ao HEAD (o A/B com a
  engine antiga deu o mesmo: DT-484). Faltam a fusão do Hollow (ValeDoEspinho) e a nucleo2d (MeuJogoPS1_2D).
- [EXECUTORA] 15/11: a octree do PS2 (`octree.c`) não reprova mais quando os modelos se sobrepõem (o mundo do Ponto Morto
  fazia o OCTREETEST falhar): o nó vira folha quando não cabem mais 8 filhos, e o filho com todas as caixas do pai também
  vira folha; o autoteste ganhou o caso das 40 caixas sobrepostas (9 nós, 0 erros). Copiada para MeuJogoPS2,
  OFarolDaIlhaCinza e PontoMorto. Gate `ps2` APROVADO. Junto: o `tools/ps2_lua/validar.lua` com as funções que o Ponto
  Morto usa, as DT-485 a DT-489 e, na fila, os blocos AS (assets 3D, aval do usuário) e AG (criação autônoma, na fila).
  **Correção da linha do P12/P28 no PS2 (caa01caa):** o Doppler não foi para o PS2 naquele commit; ele é do PS1 (P28).
  No PS2, o Ponto Morto faz o Doppler no script (5 cópias do badalo, uma escolhida a cada badalada).
- [EXECUTORA] 15/11: o jogo de PS2 Ponto Morto (`projects_ps2/PontoMorto`, o piloto) entra no git em andamento: a
  filosofia (EUA, Blackpine Hollow, decisão do usuário), o mapa das 7 áreas, as regras de textura, os geradores do cenário
  e dos sons, o rig dos personagens do TRELLIS.2 (`tools/rigar_trellis.py`), o `jogo.lua` com a história inteira e o
  catálogo em `biblioteca_conceitos/pontomorto`. A história roda de ponta a ponta no Play!; o gate do jogo ainda reprova no
  ESTRESSEGS (DT-486); faltam o percurso de FPS e a aprovação das imagens. A ISO fica fora do git (`entrega/`).
- [EXECUTORA] 16/11: o Ponto Morto passa no robô (0 falhas, 16 portas: o Diner aberto andando), na rota (a tabela ROTA
  do jogo, 20 de 20 pontos a 60 fps) e no percurso (93 pontos a 60 fps); só o ESTRESSEGS reprova (DT-486, reescrita: é o
  `pacoteKb` 2048 e não os personagens). O robô de QA (`teste/robo.lua`) espera a sala nova clarear (o `ps2.ir_para` é
  recusado durante o fade) e a sala certa antes de ler as portas; o registro da engine do PS2 sobe de 64 para 96 KB
  (`LOG_MAX`: o Farol estava em 66 KB). Nos testes o Sineiro não derruba o piloto; a vinheta sai do jogo (DT-485). Na
  fila: o bloco RG (as regras do PS1 e do PS2 pelo Compêndio Mestre e a edição ampliada) e o complemento do AG.
  Gates: ps2 APROVADO, docs APROVADO.
- [EXECUTORA] 16/11: a ISO final do Ponto Morto (`projects_ps2/PontoMorto/entrega/PontoMorto.iso`, 3.097 setores, com o
  menu e sem os testes) gerada pelo `ps1cli` do `src/Ps1Engine.Cli/bin/Debug` (o `tools/bin/ps1cli.exe` é de 14/10 e não lê
  os `.obj` de hoje). A história inteira passou (abertura, nota, Diner, chave da corrente, igreja, torre, chave do carro,
  posto, carro, créditos) e o boot pelo disco no Play! (BOOT_OK cdrom0:, PACOTETEST 46 objetos e 14 sons, DISCOTEST,
  LUAJOGO; 198 OK e 2 falhas: o ESTRESSEGS e o IMAGEMTEST, anotados na DT-486). Falta o teste no SCPH-90006 (regra 24).
- [EXECUTORA] 16/11: RG1, o `docs/ps1/REGRAS_DO_PS1.md` (no molde das regras do PS2, cada número com a fonte: o psx-spx ou
  o autoteste que mede). Achado: a trava dos 30 fps (regra 16) só existe na cópia do Hollow; a engine única não espera os
  2 vblanks (DT-491, para a fusão do Hollow no P07).
- [EXECUTORA] 16/11: RG2, as seções 8 (a eDRAM e a RAM com os números medidos: `VRAMTEST`, `MEMMAPA`, o pacote do quadro e
  o `pacoteKb`, o registro de 96 KB) e 9 (sem PBR nem normal map, o LOD de `lod.c`) do `docs/ps2/REGRAS_DO_PS2.md`.
- [EXECUTORA] 16/11: RG3, o `docs/ORCAMENTOS_DE_PARTIDA.md`: as tabelas de partida do compêndio (triângulos e texturas por
  asset nos dois consoles, as medidas em metros, o LOD) ao lado do que o projeto mediu.
- [EXECUTORA] 16/11: RG4, as regras de entrega: a seção "A entrega de um jogo" no `GATES.md` e o passo 0 da skill
  `publicar-jogo` (editada na fonte `claude/plugin-engine-ps/skills` e copiada pelo `sincronizar_skills.py`: editar só a
  cópia em `.claude/skills` some na próxima sincronização). O texto para o `CLAUDE.md` foi proposto ao usuário.
- [EXECUTORA] 16/11: RG5, o acabamento do ambiente nas regras dos dois consoles (o apêndice C do compêndio): o que já
  existe (o decal, a sombra, o reflexo, as poças, o LOD e o clima do PS2; o céu, as poças e a neblina do PS1) e o que fica a
  fazer (as trim sheets, a faixa pelo tamanho na tela, o céu do PS2, os decals, a sombra de contato e o fundo
  pré-renderizado do PS1).
- [EXECUTORA] 16/11: RG6, os números das regras conferidos nas fontes (o Copetti e o PS2Tek): o GS preenche 8 pixels por
  ciclo com textura e 16 sem; o relógio do IOP diverge entre as fontes; o SCPH-90006 (série 9000x) tem o PPC-IOP com o
  DECKARD, e o modo PS1 dele é emulado (anotado nas regras dos dois consoles). Fecha o bloco RG (RG1 a RG6).
- [EXECUTORA] 16/11: AS1, o comando `tools/asset3d/compilar.py` (o asset do TRELLIS.2 para o PS2 com o relatório lido do
  GLB final). O Tom e o Sineiro refeitos pelo comando saíram iguais aos do jogo (3.494 triângulos, 19 ossos, os clipes) e
  com a textura em 256 cores sem pontilhado; as do jogo têm 7.058 e 3.662 cores (o build reduziria com o pontilhado).
- [EXECUTORA] 16/11: o `test_auditoria` (a cópia da engine nos projetos) seguia a regra de antes do P07 e reprovava o gate
  `pytools` desde o 542dde32: atualizado para a regra nova (a cópia da engine do PS1 num jogo reprova; no Hollow é aviso).
  Gate `pytools` APROVADO (188 testes, com os 4 do AS1).
- [EXECUTORA] 16/11: o Tom e o Sineiro do Ponto Morto trocados pelos do `compilar.py` (a textura em 256 cores sem
  pontilhado; antes 7.058 e 3.662). O jogo passou igual (percurso 93 pontos a 60 fps, robô 0 falhas em 16 portas, rota
  20/20) e a ISO nova (`entrega/PontoMorto.iso`) deu boot pelo disco (198 OK; as 2 falhas da DT-486).
- [EXECUTORA] 16/11: AS2, o painel "Números da cena nos consoles" no viewport do Studio (`NumerosDaCena` no Core, com os
  limites do `Ps1Budget` e do `Ps2Projeto`). O gate `dotnet` achou 5 testes quebrados pelo P07 (542dde32), e um era defeito
  de produto: o `ps1cli ia` (`EngineDescription`) descrevia a engine com 4 funções por ler só o `include` do jogo; agora lê
  também o da engine única. Os testes leem os arquivos pelo `CaminhoPs1`. E o bloco AU (a auditoria do PS1) entrou na
  frente da fila, com o registro `docs/ps1/AUDITORIA_PS1.md`; o AS3, o AS4, o P07, o P08 e o AG ficaram guardados.
- [EXECUTORA] 16/11: AU1 (o A01 da auditoria do PS1, só leitura). Registro `docs/ps1/AUDITORIA_PS1.md` na versão 2:
  o decimal do `vsprintf` do SDK sai errado de 276.447.232 em diante (confirmado no PC), o `%o`, o `strtoll`/`atoi`, o
  `qsort` e o `ps1_safe_vsnprintf` com defeito; o `strstr` rejeitado; a pilha e o `--gc-sections` como melhoria. Nada de
  código mudado: as correções esperam o aval do usuário.
- [EXECUTORA] 16/11: AU1, as 5 correções aprovadas no SDK do PS1 (`libc_vsprintf.c`: o decimal e o %o; `libc_string.c`:
  o strtoll/strtol; `ps1_libc.c`: o qsort e o ps1_safe_vsnprintf). O teste novo `tools/verify/tests/test_libc_sdk_ps1.py`
  compila as funções reais no PC (gcc -m32): 0 falhas, 199 no SDK antigo. Gates game e emulator aprovados; registro na versão 3.
- [EXECUTORA] 16/11: AU1, o ERR-006 (o sinal do %d com largura de espaços, em `sdk/src/libc_vsprintf.c`), com o aval
  do usuário; o teste da libc confere os negativos em todos os formatos (0 falhas; 57 antes). Gates game e emulator
  aprovados; o SDK compila nos 6 outros builds. Registro na versão 4.
- [EXECUTORA] 16/11 noite (/loop, aval "achar e consertar"): AU2, a matemática e a GTE. `ps1_libgte.c/.h`: sem o
  FastSinQ12 errado e as RotMatrix/MulMatrix0 weak, o NormalClip carrega os pontos, o RotTrans/NormalColor só no PC,
  o bit 17 do FLAG; `math_fix.h`: Lerp e Abs; `sdk/src/ps1_gte_ops.s`: os códigos do NCLIP/NCT/DPCT do SDK. Teste
  `test_gte_ps1.py` (420 conferências). Gates game e emulator aprovados.
- [EXECUTORA] 16/11 noite (/loop): AU3, os leitores. `room_render.c` (Tmd_BindStart/Step: as contagens limitadas antes
  das somas, o alinhamento das primitivas, o cabeçalho da primitiva, a esfera em sem sinal); `tim_check.h` novo (a
  conferência única das TIM) usado no assets.c, scene_manager.c, font.c e main.c (SeamlessTimSlice). Teste
  `test_leitores_ps1.py`. Gates game e emulator aprovados.
- [EXECUTORA] 16/11 noite (/loop): AU4, as VMs. `script_vm.c` (s_op_len, texto(), item_bit(), a mensagem até 3, o
  Script_LoadBlob confere os textos antes de copiar) e `ai_vm.c` (os argumentos no código). Teste `test_vm_ps1.py`.
  Gates game e emulator aprovados.
- [EXECUTORA] 16/11 noite (/loop): AU5, o CD. `cd_stream.c`: o arquivo que não cabe em setores inteiros é recusado,
  PedirLeitura confere o CdControl/CdRead (a recusa é a falha da tentativa), a troca de disco sem uso sem o sucesso
  simulado. Teste `test_cd_ps1.py`. Gates game e emulator aprovados.
- [EXECUTORA] 16/11 noite (/loop): AU6, o vídeo. `fmv.c`: o quadro fora de 1..320 x 1..240 é recusado antes do
  MDEC; os _Static_assert do bs_data e do quadro na arena. Gates game e emulator (STRTEST) aprovados.
- [EXECUTORA] 16/11 noite (/loop): AU7, o som. `spu_audio.c`: o SPU_UploadSample confere o fim da RAM de som; o
  SPU_PlaySound libera as vozes terminadas antes e grava start_vbl, idade, prioridade e grupo. Teste `test_spu_ps1.py`.
  Gates game e emulator aprovados.
- [EXECUTORA] 16/11 noite (/loop): AU8, o desenho (pool, OT, texto, HUD): conferido, sem defeito novo; só o registro.
- [EXECUTORA] 16/11 noite (/loop): AU9. `main.c`: o SaveConfereVersao recebe a sala e o menu de título confere a
  posição do save; o bit do item de 1 a 32 em `collision.c` (3), `room_render.c`, `interaction.c` e `main.c` (a
  porta pelo Interaction_Has). Gates game e emulator aprovados.
- [EXECUTORA] 16/11 noite (/loop): AU10. `weather.c`: a largura da poça no mínimo 1 no ripple_spawn (o resto por zero
  trava com o -mdivide-breaks). Gates game e emulator aprovados.
- [EXECUTORA] 16/11 noite (/loop): AU11, o build. Os 4 jogos da engine única com o Makefile e o linker iguais; o
  -ffunction-sections medido (575.488 -> 538.624 bytes, proposta); o Hollow e o 2D sem a trava P20 (P07). Só o registro.
- [EXECUTORA] 16/11 manhã (/loop): AU12 e o fim do bloco AU. As fotos do gate conferidas (o poste da rua de teste fora
  da calçada: proposta); o resumo da auditoria no registro (seção 3.15). Teste geral: game e emulator (07:39, depois da
  última mudança de código), pytools 199 e docs aprovados. Volta a fila guardada: AS3, AS4, o resto do P07, o P08, o AG.
- [EXECUTORA] 16/11: AU11, o -ffunction-sections com o aval do usuário. `SECOES_CFLAGS` no Makefile do MeuJogoPS1,
  CasaFechada, FarolDoPs1 e Task_Fools e as duas opções na bancada e no runtime: 36.864 bytes a menos em cada jogo,
  10.240 na bancada e 6.144 no runtime. Gates game, pilha, emulator (MeuJogoPS1, CasaFechada, Task_Fools), bancada e
  runtime aprovados; o FarolDoPs1 reprova só no INPUTPLAY, igual à DT-484 (72064 de 87380).
- [EXECUTORA] 16/11: AS3, a saída PS1 do `tools/asset3d/compilar.py` (`--alvo ps1` e `duplo`), com a TIM de 4 bits e
  o `--lado`/`--bits` no `tools/glb_para_ps1.py` e no `rig_iterar.py`. O Tom (a fonte do PS2) com 630 triângulos: gate
  `sala` 1 do MeuJogoPS1 em 510 de 526 linhas (o original, 445; com 967 triângulos, 546, reprovado); o jogador do
  projeto voltou ao original depois da medida. Testes do compilar: 6 OK.
- [EXECUTORA] 16/11: AM1 (furou a fila com o aval), o conferidor do ambiente da webcam: `tools/captura_pc/conferir_ambiente.py`
  e `ambiente_limites.json` (de partida, não calibrados), ligado no `webcam_modelo.py` antes do temporizador; a prévia
  guarda a última tecla (`webcam_comum.py`). 13 testes; a Claire real verde e estragada em vermelho; a webcam ao vivo.
- [EXECUTORA] 16/11: AM1, depois do teste com o usuário: o modo `coletar` (B e R na janela, texto pequeno, a tecla
  mostrada), a calibração por defeito (cada item só com as ruins daquele defeito) e a câmera que não filma pulada
  (`webcam_comum.camera_morta`: a do OBS parado é a câmera 1 deste PC, com o logo fixo). A calibração não foi gravada:
  as 5 fotos boas não tinham a pessoa; as fotos foram apagadas a pedido. 14 testes.
- [EXECUTORA] 16-17/11: GP1, GP2 e GP5 (aval "GP1, GP2 e GP5"). O terreno do PS2 por regra (`Ps2TerrenoGerador`, o
  `ps1cli ps2 terreno-gerar` e a tela em 🏔 Terreno), espalhar objetos na 🏠 Cena (`Ps2Espalhar`, com as duas correções:
  não cobre item, gatilho nem spawn; assenta pelo chão mais baixo da base) e as texturas do PS2 por regra
  (`tools/texturas_ps2.py`). Gates: dotnet 1266 de 1267 (o que falhou, `SpriteRender3dTests`, por arquivo preso, passou
  sozinho), os 570 testes do PS2, pytools 221 e docs; uma cópia do MeuJogoPS2 com o terreno gerado no Play! (TERRENO OK,
  TERRENOJOGO OK, 189 OK). Corrigida no caminho a cor fixa da tela (TemasTests). GP6–GP11 e o bloco AQ (a água) na fila.
- [EXECUTORA] 17/11: AQ1 e AQ2 (a água do mar e da praia, o jeito simples decidido pelo usuário), padrão nas duas
  engines. PS2: `mar.c` (a grade de dois buffers da onda 64 x 64, as manchas, o limiar de ~25% de espuma `#bec0b1`, a
  textura subindo dentro do quadro em duas áreas da VRAM; a malha de 32 x 32 na ordem Z, o bloco que cruza a borda
  dividido até 2 x 2 para o recorte do EE; o raso transparente pela profundidade; `ps2.mar`, `ps2.mar_jogar`); o Farol
  usa o mar. PS1: `sea.c` (32 x 32 em 4 bits, opaco, paletas escuro e ciano, a conta em 3 quadros; `rooms.json` "mar",
  `WorldSeaDef`); o Cais do FarolDoPs1 com o mar. Gates: MARTEST OK (25,0%), PERCURSO do Farol 60 fps (101 pontos);
  SEATEST OK (25,7%, CPU 86 + GPU 42 linhas), emulator APROVADO, sala do Cais 298 linhas. O gate ps2 segue reprovando
  por 8 falhas que já existiam sem o mar (as portas do robô no Farol, 2 entidades, IMAGEMTEST do disco): a mesma lista
  com o Farol na água antiga.
- [EXECUTORA] 17/11: AQ10 e parte do AQ12 (a física da água). PS2: `jogador.c` (o empuxo, a resistência, boiar na
  onda, o mergulho pelo X na água funda, o fôlego e o afogamento pelo `ps2.dano_pendente`), o espirro no mar e a neblina
  de debaixo d'água (`Efeitos_NeblinaAgua`); AGUAJOGTEST OK, MARTEST OK (a espuma com a faixa de Bayer larga e a conta
  exata do limiar, 25,1%), o PERCURSO do Farol a 60 fps. PS1: `Sea_Swim` (o mesmo em ponto fixo, o dano pelo
  `Combat_DamagePlayer`), SEATEST e SEASWIM nas marcas do gate emulator. Falta: os objetos que boiam (AQ9), o som e as
  bolhas, o PS1 debaixo d'água e a foto do PS2 de frente para o mar.
- [EXECUTORA] 17/11: AQ9 no PS2 (as boias no `mar.c`: 4 pontos de apoio, o empuxo pela densidade, a inclinação, a
  resistência, a correnteza, a entidade ligada; `ps2.boia`, `ps2.boia_ler`, `ps2.boias_limpar`; BOIATEST: densidade 0,4
  assenta a 39 cm com o alvo 40, a 0,7 a 70 cm). O PS1 reduzido segue na fila.
- [EXECUTORA] 17/11: o vídeo do mar do PS2 pedido pelo usuário (os quadros pelo `ps2.foto` no Play!, montados no
  ffmpeg; a captura da janela sai branca no Vulkan) mostrou dois defeitos do desenho que os autotestes não pegavam,
  corrigidos: o mar não gravava o Z e a neblina por camadas o pintava como fundo (sumia, só aparecia sobre o que tinha Z
  perto); o texel de 1 m virava quadrados enormes (agora 25 cm) e o tom do fundo apagava a espuma (agora no máximo a
  metade). Fica a lição: a prova do desenho é a foto do mar de frente, não só o autoteste da textura.
- [EXECUTORA] 17/11 (noite): o realismo do mar do PS2 (o usuário: o PS1 fica como está). As ondas de Gerstner numa
  janela da malha que acompanha a câmera (a malha fixa de 200 m tinha placas de 6 m e não desenhava as ondas), os anéis
  na malha, a beira na areia, a cintilação do sol, o céu refletido (Fresnel), o espirro com partículas e a luz debaixo
  d'água; a praia no gerador de terreno (`--praia`). Dois defeitos achados pelos quadros do Play! e corrigidos: o w das
  posições (sem ele a VU1 não desenhava) e muitos trechos pequenos na VU1 travando o jogo (os vizinhos da ordem Z viram um só).
