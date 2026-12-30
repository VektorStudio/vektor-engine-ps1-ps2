# O fundo pré-renderizado com câmera fixa no PS2 (HE17, 22/11/2026)

O cenário de uma câmera fixa é uma imagem feita fora do console, com a luz e o detalhe que o PS2 não desenharia em tempo
real. O jogador e os atores são desenhados por cima pela engine de sempre, e passam atrás da mesa e da porta porque o Z da
mesma cena sobe junto com a imagem.

- **No PC:** o Blender renderiza a sala com a mesma câmera e o mesmo campo de visão da engine e grava os triângulos da cena
  já nas coordenadas da engine. O Core desenha esses triângulos só no Z (o rasterizador em C#, com a conta exata da
  engine), reduz a imagem a 256 cores e grava o `.FND` em `disco/FUNDOS/`.
- **No console:** `ps2.fundo("FUNDOS/F01.FND", x1, y1, z1, x2, y2, z2)` cria a zona; com o jogador dentro, a câmera
  corta na hora para a do arquivo (sem deslizar). A imagem sobe uma vez por troca para a VRAM (640x448 em 8 bits,
  287 KB, mais a paleta); o Z sobe a cada quadro para o zbuffer (1,1 MB pela VIF1, no lugar da limpeza da tela).

## A conta da câmera (a mesma da engine)

- **A rotação:** `Camera_Olhar(pos, alvo)` dá `yaw = atan2(-dx, -dz)` e `pitch = atan2(dy, sqrt(dx² + dz²))`, com o roll 0.
- **A world_view:** `create_world_view(wv, pos, (pitch, yaw, 0))` do ps2sdk (math3d.c). É vetor-linha (`v' = v · M`):
  `WV = T(-pos) · Rz(-0) · Ry(-yaw) · Rx(-pitch)`, com:
  - `Ry(a)`: `[0]=cos a`, `[2]=-sin a`, `[8]=sin a`, `[10]=cos a`;
  - `Rx(a)`: `[5]=cos a`, `[6]=sin a`, `[9]=-sin a`, `[10]=cos a`;
  - os índices são da matriz 4x4 em linha (`[linha*4+coluna]`).
- **A view_screen:** `create_view_screen(vs, aspecto, -3, 3, -3, 3, 1, 2000)`:
  - `vs[0] = 2/(6·aspecto)`, `vs[5] = 1/3`;
  - `vs[10] = 2001/1999`, `vs[11] = -1`;
  - `vs[14] = 4000/1999`, `vs[15] = 0`;
  - o resto da matriz identidade.
- **O aspecto:** `4/3 · 448/640` (0,93333) na tela 4:3; `16/9 · 448/640` na 16:9.
- **O ponto do mundo para a tela:** `(x, y, z, w) = (X, Y, Z, 1) · WV · VS`. O pixel é:
  - `px = 320 + 2048 · x/w`;
  - `py = 224 - 2048 · y/w`;
  - os pixels inteiros: o pixel `(i, j)` amostra o ponto `(i, j)`.
- **O Z do GS:** `(z/w + 1) · 2^30`, de 0 (longe) a 2^31 (perto, a 1 m); o teste é `GEQUAL`, e o maior fica. O que está
  a menos de 1 m da câmera é cortado.
- **O campo de visão:**
  - vertical: `2·atan(224·3/2048) = 2·atan(0,328125)`;
  - horizontal: `2·atan(0,4375)` no 4:3, `2·atan(0,58333)` no 16:9;
  - os pixels não são quadrados: no Blender, 640x448 com o `pixel_aspect` 14:15 no 4:3.
- **Os eixos da engine:** Y para cima, a câmera olha para -Z, iguais ao glTF. O Blender é Z para cima: o ponto da engine
  `(x, y, z)` é o `(x, -z, y)` do Blender.

## O arquivo `.FND` (v1, little-endian)

| Byte | O quê |
|---|---|
| 0 | `"FND1"` |
| 4 | u16 largura (640), u16 altura (448) |
| 8 | float pos[3], float alvo[3]: a câmera, em metros, no mundo da engine |
| 32 | u32 tela_larga (0 = 4:3, 1 = 16:9) |
| 36 | u32 z_bytes: o tamanho do bloco LZ4 do Z |
| 40 | 24 bytes zerados |
| 64 | a paleta: 256 x u32 (R no byte de baixo, depois G, B e A = 0x80), na ordem linear (o console arruma o CSM1) |
| 1088 | os índices: largura x altura bytes, linha a linha, de cima para baixo |
| 1088 + l·a | o Z: um bloco LZ4 (o formato de bloco, sem cabeçalho de quadro) de largura x altura u16 |

- **O u16 de cada pixel:** `Z_GS >> 15`, limitado a 65535; 0 é o céu (nada ali: o jogador sempre passa na frente).
- **No console:** o Z volta como `u16 << 15`. A perda é de 0,4 mm a 5 m e de 1,4 cm a 30 m.

## A prova

- **`FUNDOTEST`** (autoteste do console):
  - um fundo de duas cores, com a metade esquerda perto (3 m) e a direita longe (20 m);
  - um quadrado a 8 m na frente de tudo;
  - lido de volta da tela: o quadrado some atrás da metade perto, aparece na frente da longe, e o fundo aparece fora dele.
- **Os testes .NET:**
  - a conta da câmera contra números feitos à mão;
  - o rasterizador num quadrado;
  - o `.FND` lido de volta.
- **`ps1cli ps2 fundo --conferir`:** renderiza um cubo no Blender e confere se o contorno da imagem bate com o do Z do
  rasterizador.

## A tela do Studio (🗺 Mundo → 🏠 Cena → 🖼 Fundo pré-renderizado)

A conta fica no `src/Ps1Engine.Core/Ps2/Ps2FundoCena.cs`; a tela (`Ps2FundoPanel`, `Ps2FundoViewModel`) só desenha e chama.

- **A fonte:** uma imagem própria (PNG, JPG: cortada no meio para 4:3 ou 16:9 e esticada para 640 x 448) ou uma cena
  `.blend`/`.glb` que o Blender renderiza com a câmera da engine (o mesmo `RenderizarNoBlender` do `ps2 fundo --cena`).
- **A câmera:** posição e alvo, ou giro e inclinação (os do `Camera_Olhar`), nos números ou arrastando na imagem. A grade
  do chão (y = 0, a cada 1 m) é desenhada pela conta da engine, para casar a câmera com o chão da imagem.
- **A inversa (o clique vira o ponto no chão):** o pixel `(px, py)` vira o ponto de recorte em w = 1 e em w = 2
  (`x = (px - 320)/2048 · w`, `y = (224 - py)/2048 · w`, `z = -w · vs[10] + vs[14]`), vezes a inversa de
  `WorldView · ViewScreen` (Gauss–Jordan); o raio entre os dois corta o plano `y = 0` (`Ps2FundoCamera.NoPlano`).
- **As áreas de colisão** (deitadas no chão, com a altura): o retângulo (arrastar ou dois cliques), o círculo (o centro e o
  raio) e a faixa (a linha com a largura; o botão direito termina). Cada uma vira caixas do `ps2.parede`:
  - o retângulo e o círculo, uma caixa;
  - a faixa, uma caixa por trecho no eixo, ou pedaços do tamanho da largura nos trechos em diagonal;
  - cada lado tem pelo menos 2 cm (a engine recusa caixa sem volume); a sala aceita 48 (`MUNDO_PAREDES`).
- **O Z, o maior das fontes ligadas** (o GEQUAL):
  - as formas como volumes (a caixa, o cilindro de N lados, a faixa em prismas com um cilindro em cada junta), pelo
    `RasterizarZ`;
  - as máscaras à mão: um polígono na tela a d metros, o Z constante `(-(2001/1999) + 4000/(1999 d) + 1) · 2^30`;
  - a IA (Depth-Anything V2 Small, `tools/ia_workers/fundo_profundidade.py`, a saída crua da rede em float32): calibrada
    pelo chão por mínimos quadrados na profundidade inversa, `1/w = A · ia + B`, só nos pixels do chão dentro da zona da
    câmera e fora das formas e das máscaras, com passadas que tiram o que passa de 3 desvios robustos; o Z sai 3% mais
    longe (a margem: o pé do boneco não some no chão da IA); o relatório dá o erro médio em metros e em %;
  - com a cena do Blender, o Z dos triângulos dela.
- **A prévia:** a imagem em 256 cores, a grade, as formas (amarelo), as máscaras (magenta), a zona (verde) e o boneco (uma
  cápsula de 1,7 m, desenhada onde o Z dela é maior ou igual ao do arquivo, `u16 << 15`). O botão "O Z em cinza" mostra o Z.
- **O salvar** grava:
  - `fundos/NOME.fundo.json` (a fonte, a câmera, a tela, as formas, as máscaras, as fontes, a zona: sem o campo, a
    automática, que é o chão visto a até 12 m junto com as formas, de 0 a 3 m de altura);
  - `disco/FUNDOS/NOME.FND` (só ele vai para o disco do jogo), a imagem reduzida em `fundos/NOME_256.png` e a prévia
    com as camadas em `fundos/NOME_previa.png`;
  - `scripts/fundos_gerado.lua`, um módulo com uma função por sala (`ps2.fundo` de cada fundo e `ps2.parede` de cada caixa).
- **No jogo.lua:**
  ```lua
  local fundos = require("fundos_gerado")   -- o Studio junta os scripts/*.lua como módulos do require
  function entrar_sala(nome)
    fundos.montar(nome)                      -- as zonas de câmera e as paredes dos fundos da sala
  end
  ```
- **Sem a tela:** `ps1cli ps2 fundo <projeto> --de fundos/NOME.fundo.json` refaz o .FND, as prévias e o Lua.
- **A prova:** os testes `FundoCenaTests` (a ida e volta do clique, os volumes, a máscara, a calibração com uma IA de
  mentira e com a de verdade, a prévia, o json, o Lua rodado no Lua do PC, o salvar, o `--de` e a foto da tela).
