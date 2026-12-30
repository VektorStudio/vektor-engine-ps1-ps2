# As regras da engine do PS1

Escritas em 16/11/2026 (o RG1 da fila: o bloco RG, pelo Compêndio Mestre do usuário), no molde do
`docs/ps2/REGRAS_DO_PS2.md`. Valem para todo código em `engines/ps1`, nos jogos de `projects/`, nas classes do PS1 do
`Ps1Engine.Core` e nas telas do PS1 do Studio, junto com as regras do `CLAUDE.md` (a 2, nada é pronto sem prova; a 16, o
FPS do PS1; a 19, o mapa de fora que não é plano; a 20, as fotos como na tela; a 24, o console de teste).

Cada número diz de onde vem (conferido no RG6, 16/11): **(psx-spx)** é a documentação aberta do hardware ("Nocash PSX Specifications"),
**(medido)** é o que a engine mede no gate, com o nome do autoteste. Número sem fonte não entra; o que ainda não foi
medido fica escrito como "não medido". O RG6 confere esta tabela contra as fontes de novo.

## 1. O hardware manda

| Peça | Limite | Quem confere |
|---|---|---|
| CPU | R3000A (MIPS I) a 33,8688 MHz, cache de instruções de 4 KB, scratchpad de 1 KB (psx-spx) | o `ps1_profiler.h` (o Timer 1 em Hblank) |
| RAM | 2 MB (psx-spx); a conta do jogo é o `Ps1Budget.RamBytesTotal`; a arena da sala, 256 KB (`Ps1Budget.ArenaBytes`) | o `ARENATEST`, o mapa do linker no build |
| VRAM | 1 MB, 1024 x 512 de 16 bits (psx-spx); as duas telas de 320 x 240 ocupam 480 linhas de 320 pixels, o resto é das texturas e das paletas (`Ps1Budget.VramTextureAreaBytes`) | o `TEXLOAD`, o orçamento do Studio |
| GTE | o coprocessador de geometria: a matriz, a projeção, a neblina (DPCS), sem ponto flutuante (psx-spx) | o `ATMOTEST`, o `FOGCOLORTEST` |
| GPU | primitivas 2D (triângulo, quadrilátero, sprite), sem buffer de profundidade: a ordem é a da Ordering Table (OT); a textura é afim, sem correção de perspectiva (psx-spx) | o `ROOMDRAW`, o `AFFINETEST` |
| SPU | 512 KB de RAM de som, 24 vozes, ADPCM (VAG) (psx-spx); os sons do jogo vão de `0x1800` a `0x60000` (`GameSounds.SpuStart`/`SpuEnd`), o eco das salas fica no topo | o `SPUTEST`, o `SOUNDROOFTEST` |
| O quadro | 263 linhas de varredura a 60 Hz no NTSC (medido: `RASTERTEST`; `Ps1Budget.LinesPerFrame`) | o `RASTERTEST`, o robô de QA |
| CD | 2x (300 KB/s), setores de 2048 bytes de dados (psx-spx) | o `CDTEST`, o `TRANSTEST` (as fases em vblanks) |

Um módulo novo diz o custo dele em linhas de varredura (CPU e GPU) no comentário do cabeçalho e no `PERFTEST`; o que
usa a VRAM ou a SPU entra na conta do `Ps1Budget`.

## 2. O FPS: 30 fixos, até 26 nas quedas (a regra 16)

- O jogo declara o `framesPerSecond` no `game_flow.json` (60 ou 30; os jogos de terror da engine usam 30). O orçamento do
  quadro é 263 linhas a 60 e 526 a 30 (`robo_budget` no `main.c`, `Ps1Budget.FrameLines`).
- A queda permitida: até 26 fps de média num segundo (no máximo 8 quadros lentos em cada 26). Não se tira detalhe, luz ou
  efeito só para segurar os 30; abaixo de 26 é defeito.
- **A trava dos 2 vblanks** (`QUADRO_MIN_VBLANKS` no `PresentFrame`) hoje só existe na cópia do Hollow
  (`projects/ValeDoEspinho/src/main.c`). A engine única (`engines/ps1`, desde o P07) usa o alvo de 30 só no orçamento:
  a troca de tela não espera os 2 vblanks (DT-491; entra na fusão do Hollow, o resto do P07).
- A prova: o robô de QA (`ROBOTEST`, o orçamento em cada ponto), o gate `sala` e a rota (`verify.py rota`). O FPS fica na
  tela nos builds de teste.

## 3. O desenho

- **A textura afim:** o triângulo grande e perto entorta a textura. A engine divide pela aresta (`room_render.c`, a
  pilha no scratchpad: `SPAD_SUBDIV_INICIO`); a fresta entre vizinhos é conferida no `TJUNCTEST` e o erro que sobra no
  `AFFINETEST`. Modelo novo evita polígono comprido em superfície que a câmera vê de perto.
- **Sem buffer de profundidade:** a ordem é a da OT; transparência e objetos que se cruzam são conferidos na foto.
- **Os formatos:** TIM de 4 bits (16 cores), 8 bits (256 cores) ou 15 bits, com a paleta (CLUT) e as páginas de textura
  de 256 x 256 (psx-spx). O cenário usa 4 ou 8 bits; as texturas de 64 x 64 ou 128 x 128 (a regra 11).
- **A luz e a neblina:** a luz por vértice (Gouraud) e a luz pronta da sala (o `AOTEST`), a neblina pela GTE e a neblina em
  imagem (cada camada pinta a tela de novo: ~54 linhas de GPU por camada, medido no `FOGLAYERSTEST`).
- **O pontilhado:** a GPU faz o pontilhado das cores de 15 bits; o texto e a interface saem sem ele (`FONTTEST`).

## 4. Os personagens

- O rig do PS1 é de **11 peças rígidas** animadas por matriz, sem deformação de malha (não há quadros de vértices). A
  junta que abre um pouco ao animar é aceitável; o que conta é a silhueta limpa a 320 x 240 e o peso da pose.
- A animação vai a ~15 poses por segundo, interpoladas (`CHARTEST`: a pose do quatérnio igual à do Studio).
- A imagem de origem do personagem segue a pose da regra 13 (os vãos para o rig achar as juntas).

## 5. O mapa (a regra 19)

- Toda sala de céu aberto tem relevo: pelo menos 1,5 m entre o ponto mais baixo e o mais alto, nenhuma encosta acima de
  24 graus; o Core recusa a sala plana ou íngreme demais (`WorldTerrainDef.ValidarRelevo`).
- Tudo assenta no chão de verdade (`Collision_GroundY`); perto das portas o chão volta ao nível da sala vizinha.

## 6. O que nunca entra

Código, BIOS ou material da Sony (gate `material`; a área de sistema do disco sai zerada); sucesso simulado ou autoteste
com "OK" fixo (gate `antifake`); código C escrito por script (a regra 22: só o Edit e o Write; o gate reprova o texto entre
aspas aberto).

Interpretador de JavaScript ou biblioteca 3D de navegador (Three.js e afins) no jogo (17/11/2026, o TJ3): o PS1 não tem
ponto flutuante nem RAM para isso. As ideias entram em C, em ponto fixo e pela GTE; os modelos chegam convertidos pelo
Studio. A prova de como o jogo fica é a prévia do console no Studio ou o emulador, nunca um renderizador do PC (o Three.js
ou o WebGL numa janela web do Studio servem só como ferramenta do PC). A análise: `docs/pesquisas/2026-11-17_threejs_engines.md`.

## 7. Onde estão as provas

| Gate | O que prova |
|---|---|
| `verify.py emulator` (G7) | o jogo inteiro no DuckStation, com a CPU no tempo do console: os autotestes, o robô de QA, o roteiro |
| `verify.py sala` (G7s) | uma sala só, com e sem a lanterna (mede, não aprova) |
| `verify.py rota` (G7r) | a partida jogada pela rota, sem quadro acima do orçamento |
| `verify.py docs` | os caminhos citados existem |

O console de teste é o PS2 SCPH-90006 do usuário, no modo PS1 (a regra 24): emulador é prova de lógica, não do aparelho.
**Cuidado (16/11, o RG6):** o SCPH-90006 é posterior ao SCPH-750XX; nele o IOP é um PowerPC e o jogo de PS1 roda pelo
DECKARD, um emulador do MIPS com o tempo aproximado e uma lista de correções por jogo (Copetti, "PlayStation 2
Architecture"). O tempo de CPU medido nele pode não ser o de um PS1 de verdade; o PS1 original segue sendo a referência
do orçamento de 263 linhas, e a bancada do PS1 detecta o modo (`ps2_modo_ps1`).

## 8. O acabamento do ambiente (16/11/2026, o RG5, pelo apêndice C do Compêndio Mestre)

| Regra | No PS1 |
|---|---|
| As camadas do material vão **pré-combinadas** na textura e na cor por vértice | a luz pronta da sala e a oclusão (`AOTEST`), a cor por vértice |
| Cor pintada e paleta escolhida; o pontilhado das cores de 15 bits | o TIM de 4 ou 8 bits; o pontilhado da GPU |
| Decals | `decal.c` (`DECAL_MAX = 48`, `POLY_F4` Q12 orientado pela normal, `DECALTEST`) |
| Texto de placa pela tipografia | as fontes do jogo (`font.c`, `FONTTEST`) |
| A sombra de contato barata | `Character_DrawShadow` (jogador/inimigos) + `RoomRender_DrawContactShadow` para entidades (`ENTFLASHTEST`) |
| Reflexo e água falsos | as poças com o raio espelhado (`weather.c`) |
| O céu e o horizonte | o degradê com as estrelas atrás de tudo (`room_render.c`, o `sky_top` e o `sky_mid`) |
| A neblina esconde o fim do mapa e a troca de detalhe | a neblina da GTE e a neblina em imagem (`fog_layer.c`); a textura longe sai lisa (`TEXFARTEST`) |
| O fundo pré-renderizado com a câmera fixa (como opção do jogo, com os limites de navegação controlados) | `fundo_pre.c` (`320x240` em duas tiras VRAM + até 16 máscaras de profundidade na OT, `FUNDOPRETEST`) + `SEAMLESS3TEST` |
