# Os orçamentos de partida (PS1 e PS2)

Escrito em 16/11/2026 (o RG3 da fila, o bloco RG). As tabelas vêm do Compêndio Mestre do usuário
(`Compendio_Mestre_PS1_PS2.pdf`, módulos 1 e 5) e são **ponto de partida de produção, não limite**: o próprio compêndio
diz isso. O que manda é o medido nesta engine (as regras de cada console: `docs/ps1/REGRAS_DO_PS1.md` e
`docs/ps2/REGRAS_DO_PS2.md`; o `Ps1Budget`, o `Ps2Orcamento`, o robô de QA e o percurso de FPS). Ao lado de cada linha
fica o que o projeto já mediu, quando mediu.

## 1. Triângulos por asset: PS1

| Tipo | Partida (compêndio) | Medido no projeto |
|---|---|---|
| Props minúsculos | 20 a 100 | — |
| Props simples | 100 a 300 | — |
| Props importantes | 300 a 800 | — |
| Personagens simples | 500 a 1.200 | o cão: 252; o corvo: 132 (`Ps1Budget`, a medida da sala 1 do MeuJogoPS1) |
| Personagens principais | 1.000 a 2.000 | o jogador do MeuJogoPS1: 204 |

O PS1 conta o quadro em linhas de varredura, não em triângulos: na sala 1 do MeuJogoPS1, 167 triângulos de cenário na
tela custaram 114 linhas e o jogador 50 (o `PERFPARTS`, no comentário do `Ps1Budget`). O quadro tem 263 linhas a 60 fps e
526 a 30.

## 2. Triângulos por asset: PS2

| Tipo | Partida (compêndio) | Medido no projeto |
|---|---|---|
| Copos e utensílios | 20 a 100 | a lata de café do Ponto Morto: 24 |
| Props pequenos | 50 a 200 (módulo 5) ou 300 a 1.000 (módulo 1) | — |
| Móveis | 100 a 500 | — |
| Portas | 100 a 300 | — |
| Caixas e barris | 50 a 250 | a caçamba do Ponto Morto: 30 |
| Postes | 80 a 300 | o poste do Ponto Morto: 40 |
| Árvores pequenas / médias / grandes | 200 a 600 / 400 a 1.000 / 700 a 1.500 | o pinheiro do Ponto Morto: 57 |
| Casas | 800 a 2.000 | o corpo da casa do Ponto Morto: 66 (mais a frente e o telhado) |
| Lojas | 1.000 a 2.500 | — |
| Prédios | 1.500 a 4.000 | o prédio do Ponto Morto: 172 no corpo e 188 a 308 na fachada |
| Veículos simples / detalhados | 1.000 a 3.000 / 2.000 a 5.000 | — |
| Personagens comuns | 800 a 2.500 | o faroleiro do Farol: 2.000 |
| Protagonistas | 3.000 a 6.000 | o Tom do Ponto Morto: 3.494 (lido do GLB) |
| Inimigos / chefes | 1.500 a 4.000 / 3.000 a 8.000 | o Sineiro do Ponto Morto: 3.494 |

Por cena, o compêndio parte de 10 a 20 mil triângulos visíveis (pequena), 20 a 40 mil (convencional) e 40 a 60 mil
(complexa). Na engine o limite é dos modelos do jogo inteiro: 64 tipos de objeto (`MODELOS_MAX`) e 30.000 vértices somados
(`MODELOS_MAX_VERTS`, o `modelos_ia.h`); as cópias postas na sala usam o mesmo modelo. O Ponto Morto (46 tipos) roda a
60 fps no percurso (93 pontos, 16/11).

## 3. Texturas

| Tipo | PS1 (partida) | PS2 (partida) | Medido no projeto |
|---|---|---|---|
| Objetos pequenos | 32 a 64 | 32 a 64 | — |
| Props | 64 | 64 a 128 | as peças do Ponto Morto: 128, em 16 cores |
| Props importantes | 64 a 128 | 128 a 256 | — |
| Fachadas e edifícios | 64 a 128 | 128 a 512 | o tijolo do Ponto Morto: 128 repetido, em 16 cores |
| Personagens | 64 a 128 (a regra 11 do PS1) | 128 a 256 (comuns), 256 a 512 (protagonistas) | o Tom e o Sineiro: 256, em 256 cores |
| Atlas | — | 256 a 1.024, quando justificado | — |

No PS2 a conta que manda é a da eDRAM (a seção 8 das regras do PS2): no Ponto Morto as texturas do jogo ficam em ~600 KB
(46 texturas em 4 bits) para a imagem do IPU caber. No PS1, a área de textura da VRAM é a do `Ps1Budget`
(`VramTextureAreaBytes`), com o TIM de 4 ou 8 bits.

## 4. As medidas do mundo (1 unidade = 1 metro)

| Coisa | Partida (compêndio) | No projeto |
|---|---|---|
| Adulto | 1,70 m (alto: 1,90 m) | o jogador do PS2 é posto em 1,70 m |
| Criança | 1,10 a 1,35 m | — |
| Porta | 0,80 x 2,10 m (larga: 1,20 x 2,10) | a porta do Diner do Ponto Morto: 2,5 m de altura de passagem |
| Corredor / escada | 1,20 a 2,00 m / 0,90 a 1,50 m de largura | a escada da torre do Ponto Morto: 1 m, degraus de 0,30 m |
| Balcão / mesa / cadeira | 0,90 / 0,75 / 0,85 a 1,00 m | o balcão do Diner: 1,05 m de tampo |
| Cama | 2,00 x 1,00 m | — |
| Casa / sobrado | 8 x 10 x 4,5 m / 8 x 10 x 7,5 m | a casa de madeira do Ponto Morto: 7 x 3,2 x 8 m |
| Loja | 6 x 8 x 4 m | o prédio de tijolo do Ponto Morto: 8 x 7 x 8 m (2 andares) |
| Restaurante | 10 x 12 x 4 m | o Diner do Ponto Morto: 8 x 8 m por dentro |
| Prédio de 3 / 6 andares | 12 x 10 x 10 m / 18 x 12 x 20 m | — |
| Carro compacto / sedã / SUV / picape | 3,8 x 1,7 x 1,5 / 4,6 x 1,8 x 1,45 / 4,7 x 1,9 x 1,8 / 5,3 x 1,9 x 1,8 m | — |
| Ônibus / vagão | 12 x 2,5 x 3,2 m / 18 x 2,8 x 3,5 m | — |
| Árvore / arbusto | 2 a 18 m / 0,3 a 2 m | — |
| Rua | — | a Main Street do Ponto Morto: 12 m de asfalto e calçadas de 4 m |

## 5. LOD

O compêndio parte de LOD1 com ~60 a 75% dos triângulos, LOD2 com ~30 a 45% e LOD3 muito simplificado ou um impostor. No
PS2 o `lod.c` reduz por células (o `LODTEST`); a troca de nível é conferida no percurso de FPS e na foto.
