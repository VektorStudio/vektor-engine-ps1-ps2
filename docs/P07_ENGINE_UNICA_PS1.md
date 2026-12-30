# P07: a engine única do PS1, o relatório do passo 1 e o plano (14/11/2026)

O prompt P07 (Reversa) pede o fim das cópias divergentes da engine nos projetos do PS1. O aval do usuário (13/11): onde
as cópias divergem, vale a correção do modelo (`projects/MeuJogoPS1`); o que é de um jogo vira `#define` em
`include/jogo_config.h`. A prova é a foto da sala antes e depois e o gate de cada jogo.

## 1. Cada jogo contra o modelo

A comparação foi feita arquivo por arquivo (`.c` e `.h` de `src/` e `include/`), com o blob de cada arquivo procurado no
histórico do modelo no git.

| Jogo | Arquivos divergentes | Versões antigas do modelo | Com mudança própria |
|---|---|---|---|
| CasaFechada | 40 | 37 | `room_render.c` (só o corte LANT2, que o modelo já tem), `assets_cd_paths.h`, `versao.h` |
| FarolDoPs1 | 40 | 38 | `assets_cd_paths.h`, `versao.h` (dados) |
| Task_Fools | 40 | 38 | `assets_cd_paths.h`, `versao.h` (dados) |
| ValeDoEspinho (Hollow) | 40 | 23 | 17 arquivos (seção 2) |
| MeuJogoPS1_2D | engine 2D própria (`nucleo2d`) | — | fica para o passo 5 do prompt (a `nucleo2d` única) |

- **CasaFechada, FarolDoPs1 e Task_Fools** são fotos antigas do modelo, de 09/10 a 07/11. Passam para a engine única
  sem perder nada; os dados ficam no jogo.
- **O que nenhum dos quatro tem:** `ps1_spad_map.h` e os arquivos da bancada (`bancada_laudo.*` e `bancada_base_dados.*`),
  todos posteriores às cópias.

## 2. O Hollow: as 17 mudanças próprias

São cerca de 32 blocos que só o Hollow tem (A), 24 que só o modelo tem (B), 8 conflitos (C) e 3 de dados (D). O
`room_render.c` tem cerca de 1.650 linhas diferentes. O `projects/ValeDoEspinho/src/room_render.c.orig` é um resto de
trabalho e não entra.

**O que só o Hollow tem (A), e como entra:**
- **Em `room_render.c`:**
  - **Com `#define`, desligado por padrão:** a luz suave do personagem (75% da direcional na ambiente) e a mancha do
    facho com o funil que para na parede.
  - **Pelo `flashlightStyle` do game_flow (0 = a clássica):** a lanterna do estilo 1 (`SetFlashAim`, a curva do refletor,
    N·L, os 5 raios, `flash_split`, o brilho na lente, a luz nas partículas, o portador) e, junto com ela, a neblina
    cortada por canto.
  - **Na engine, sempre:** o triângulo de costas tirado antes do RTPT (conferir antes os TMD de face dupla), os
    cronômetros do build de medida (já em `PS1_SELFTEST_SALA`) e o LC1.
  - **`FLASH_MAX_VERTS`:** 6144 com a luz em 8 bits, por `#ifndef` (8192 no modelo).
  - **O estado da lanterna (`0x300`) e o pool de vértices do personagem no scratchpad:** veja o C3.
  - **O LC3 (a GTE trabalhando junto com a CPU, o `RR_STFLG`):** veja o C5.
- **`character.c` e `characters.h`:** o portador da lanterna (`PartWorld`, `PartBox`, `SetSpill`) e a auto-iluminação.
  Entram na engine; o `g_TesteArea` também.
- **`npc.c` e `npc.h`:** o companheiro com juízo (os lugares ruim e bom, o olhar em volta), com
  `#define JOGO_NPC_COMPANHEIRO`, desligado.
- **`nav.c`:** a célula que cresce (QH2m3), com `#ifndef NAV_NODE_BUDGET` (12288 no modelo, 6144 no Hollow).
- **`weather.c`:** a poça e as gotas acendem no facho. Só agem com o estilo 1.
- **`sound_bank.c`, `game_combat.c` e `music.c`:** só o atributo `Os` (menos espaço), numa macro.
- **`versao.h` e `assets_cd_paths.h`:** são dados e ficam no jogo.

**Os conflitos (C), do mais arriscado ao menos:**
1. **C3, o scratchpad.** A pilha do P01 (`0x000` a `0x2A4`) e o `RR_MIX` e o pool do Hollow (a partir de `0x000`)
   ocupam o mesmo lugar, e a tela sairia corrompida sem aviso. Tudo vai para o `ps1_spad_map.h` com `_Static_assert`
   contra a sobreposição; se não couber, a pilha e o pool não podem ficar ativos ao mesmo tempo.
2. **C2, o `draw_tri`.** O Hollow pôs os ganchos da lanterna na versão recursiva, e o modelo usa o `draw_tri_one` com a
   pilha (P01). A base é a do P01, e o `flash_split` passa a usar o `push_work`.
3. **C4, o `RoomRender_FlashIntensity`.** Fica a conta do P17 (sem o estouro depois de uns 11 m) com os termos do estilo 1.
4. **C5, a janela do RTPT.** Ficam o `edge_over` (DT-476) e o `RR_STFLG` (LC3) com o `RR_FIXA` (P18), medido de novo no
   gate de sala.
5. **C1, `RR_AFFINE_SPLITS`.** `#ifndef` com 4 no modelo; o Hollow define 1 no `jogo_config.h`.
6. **C6, o `DrawTrisTex`.** O pool do Hollow fica no caminho comum, e o P18 no caminho raro.
7. **`character.c`.** A auto-iluminação vai para o `Character_DrawBlendMask` (P28).
8. **`npc.c`.** O olhar em volta do companheiro, junto com o `longe` do P28.

**Os autotestes do MeuJogoPS1 que podem mudar** e precisam ser conferidos:
- AFFINETEST e TEXSUBTEST (pelo `RR_AFFINE_SPLITS`);
- SEMITEST (pelo P06);
- ARENATEST e TRANSPREP;
- COLLGRIDTEST;
- os testes do P28;
- NAVTEST e NAVPILARTEST (pelo orçamento de nós);
- FLASHTEST (a luz em 8 bits);
- as fotos do gate emulator.

## 3. A ordem

1. **Criar `engines/ps1/src` e `engines/ps1/include`** com a engine do modelo. Os Makefiles compilam
   `../../engines/ps1/src/*.c` mais o `src/` do jogo. O `include/jogo_config.h` de cada jogo traz os `#define`. Ajustar
   os 8 arquivos de ferramentas que apontam para `projects/MeuJogoPS1/src`.
2. **MeuJogoPS1, CasaFechada, FarolDoPs1 e Task_Fools passam para a engine única.** A prova é o gate emulator de cada um e
   a foto da sala inicial antes e depois.
3. **O Hollow, pela ordem da fusão:**
   1. os blocos B e D;
   2. os `Os`, o `g_TesteArea` e o weather;
   3. a navegação e o companheiro;
   4. a API da lanterna e o portador;
   5. o `room_render.c` sem a parte quente;
   6. o C3, depois o C2, depois o C1;
   7. por último o C5, com o gate de sala e a rota nos dois jogos, mostrando o FPS.
4. **O Studio:** o `ProjectTemplate` copia só a parte do jogo, e o `AtualizarEngine` migra os projetos antigos (com backup
   e relatório). Um teste xUnit falha se um arquivo de `engines/ps1/` aparecer copiado em `projects/*/src`.
5. **A `nucleo2d` única** (o PS1 2D e o PS2 2D).

Cada etapa sai com o seu gate e o seu commit.

## 4. O P08: o main.c por assunto (21/11/2026)

O aval de 13/11 ("separar main.c em main_data.c + laço pequeno") e a escolha do usuário em 21/11 ("Separar por assunto").

- **Antes:** o `engines/ps1/src/main.c` com 13.660 linhas: 177 de tabelas, cerca de 7 mil de autotestes (141 funções) e
  o `GameplayUpdate` com 334.
- **Depois:**
  - `engines/ps1/src/main_autotestes.c` (7.570 linhas): os 137 autotestes e as funções que só eles usam (189 blocos, em 49 trechos com os
    `#if` deles); `engines/ps1/src/main_autotestes.h`: os protótipos dos 121 que o laço chama;
  - `engines/ps1/src/main_data.c`: as tabelas do cubo do jogador de teste e da porta;
  - `engines/ps1/src/main.c` (cerca de 6.100 linhas): o jogo; o `GameplayUpdate` chama 8 passos `Quadro_*` (a entrada e a pausa, o
    esconderijo, a travessia e a física, o jogador, o combate e a câmera, o roteiro e a música, o HUD e o fim, as portas).
- **Como:** o `engines/ps1/src/main.c` inclui os dois arquivos (os autotestes no fim, as tabelas no lugar delas). É o mesmo arquivo
  compilado: as cerca de 90 variáveis e funções `static` que os autotestes usam continuam `static`, e o código gerado não
  muda. Separar em arquivos compilados à parte tiraria o `static` delas e mudaria o que o compilador embute no laço (o
  risco de FPS). Um `#error` impede compilar os dois sozinhos; eles não entram no `ENGINE_C`.
- **O corte:** só faixas de linhas inteiras, por script em binário (a exceção à regra 22 dada pelo usuário em 21/11);
  conferido byte a byte: os pedaços de volta nos lugares dão o original. As linhas novas (os `#include`, os passos) pelo Edit.
- **A prova:**
  - o `main.o` do build de entrega: os 358 símbolos com o mesmo tamanho; com os passos, o `main` 76 bytes menor (eles
    voltam para dentro dele); no build de teste, umas poucas funções embutidas de outro jeito (a ordem no arquivo mudou);
  - compila nas 4 combinações de autotestes (nenhum, GAMEPLAY, todos, MC);
  - o gate `emulator` dos 4 jogos antes e depois com o mesmo resultado, autoteste por autoteste: MeuJogoPS1 (212) e
    Task_Fools (192) aprovados; CasaFechada (191) e FarolDoPs1 (191) com as mesmas falhas de antes (TEXFARTEST, e o
    INPUTPLAY no Farol);
  - os testes que leem a engine (26), com o `FlashlightFaixaTests` e o `MathFixTests` lendo agora o `engines/ps1/src/main_autotestes.c`.
- **Fica de fora:** o Hollow (a cópia dele, fora da engine única).
