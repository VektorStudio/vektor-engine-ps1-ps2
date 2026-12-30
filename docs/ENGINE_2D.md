# A engine 2D (PS1 e PS2) — item 51d e 51e

A engine faz jogos 2D nos dois consoles com a mesma regra: um **núcleo 2D** em C só com números inteiros
(`engines/nucleo2d/`), copiado igual para o PS1 (`projects/MeuJogoPS1_2D`) e para o PS2 (`engines/ps2/modelo2d`). Cada
console faz só a parte dele: desenhar, tocar o som e gravar o save. Um teste confere que as cópias são iguais.

## Os 4 gêneros

| Gênero | No mapa (`"genero"`) | O que o núcleo faz |
|---|---|---|
| Plataforma | `plataforma` | Gravidade e pulo (soltar o botão corta o pulo), inimigos que andam e viram na parede e na beira, pisar no inimigo, itens (moedas), a saída (a bandeira) e o buraco (perde uma vida) |
| Visão de cima (RPG/aventura) | `cima` | Anda nas 4 direções, o ataque na frente (pela caixa de golpe do sprite ou, sem ela, uma caixa do tamanho do corpo), inimigos que perseguem e passeiam, itens e a saída |
| Navinha | `navinha` | A tela anda sozinha (`"rolagem"`), o tiro, os inimigos aparecem quando a tela chega neles (reto, em onda ou o gerador que solta mais), o tiro dos inimigos, até 160 objetos na tela; acaba no fim do mapa sem inimigos |
| Luta | `luta` | Dois lutadores de sprite grande, soco (X) e chute (quadrado), o golpe acerta **só no quadro da animação que tem a caixa de golpe** e uma vez por golpe, a vida, o round (melhor de 3) e o rival da máquina |

As peças comuns: o mapa de blocos em até 4 camadas com **paralaxe** (a camada de fundo com menos de 100% repete na
horizontal), os sprites animados, a câmera (com a zona morta), a colisão com o mapa e entre os sprites (as caixas), o HUD
(pontos, vidas, barras de vida da luta), o texto, os 7 sons, o menu (título com as fases, a pausa no START, o fim) e o save
(o recorde e as fases terminadas).

## Os botões

| Controle | O núcleo | Plataforma | Visão de cima | Navinha | Luta |
|---|---|---|---|---|---|
| Direcional | `N2B_ESQ/DIR/CIMA/BAIXO` | andar | andar | mover a nave | andar; cima pula |
| X | `N2B_A` | pular | atacar | atirar (segurar) | soco |
| Quadrado ou bola | `N2B_B` | — | — | — | chute |
| START | `N2B_START` | pausa / escolher a fase | | | |
| SELECT | `N2B_SELECT` | na pausa: volta ao título | | | |

## Os arquivos do projeto

| Arquivo | O que é |
|---|---|
| `jogo2d.json` | O título e a ordem das fases: `{ "titulo": "QUATRO MUNDOS", "fases": ["floresta", "masmorra", "espaco", "arena"] }` |
| `assets/mapas2d/<fase>.json` | O mapa: nome, gênero, bloco (8, 16 ou 32 pixels), largura e altura em blocos, o tileset, a cor do fundo, a rolagem (navinha), as camadas (paralaxe, se colide, os números dos blocos) e os objetos (tipo, sprite, x, y do pé, comportamento, vida) |
| `assets/blocos/<nome>.png` | O tileset: blocos lado a lado, da esquerda para a direita e de cima para baixo (o bloco 1 é o do canto de cima à esquerda; 0 é vazio); até 256x256 |
| `assets/sprites/<nome>/` | Os quadros em PNG (em ordem de nome) e o `sprite.json`: a âncora (o pé), as animações com nome (`parado`, `andar`, `pular`, `ataque`, `chute`, `dano`) e as caixas de cada quadro (`corpo` = onde apanha e o tamanho no mapa; `golpe` = onde bate), relativas ao pé, com o y para baixo |
| `assets/sons2d/<nome>.wav` (opcional) | Os sons `pulo`, `tiro`, `golpe`, `item`, `dano`, `menu`, `vitoria`; sem eles, os do sintetizador da engine |

O mesmo projeto (os mesmos mapas e sprites) monta nos dois consoles. O Studio gera o C (`src/jogo2d_dados.c`) no build:
`src/Ps1Engine.Core/Jogo2d/Jogo2dGerador.cs`.

## As diferenças de cada console

| | PS1 | PS2 |
|---|---|---|
| A tela | 320x240 | A tela lógica de 320x224 desenhada em dobro no 640x448 (cada pixel vira 2x2; o GS lê o texel mais perto: a pixel art fica nítida) |
| As texturas | 8 bits até 128 de lado; 4 bits (15 cores) no atlas de 256 (a página de textura da GPU) | 8 bits até 256, a paleta de 256 cores na ordem CSM1 do GS |
| Até | 16 atlas (tilesets + sprites) | 24 atlas |
| O desenho | SPRT (o espelhado por POLY_FT4), TILE e a fonte do SDK, numa tabela de ordem (OT) | O SPRITE do GS com textura e o teste de alfa, num pacote por quadro |
| O som | ADPCM na RAM do SPU, 8 vozes | O audsrv (SPU2), no formato APCM |
| O save | Um bloco de 8 KB no cartão (`bu00:BASLUS-00000JOGO2D`), com o cabeçalho "SC" e o ícone | O `cartao.c` da engine 3D (`/PS2ENGINE/JOGO2D`, com o ícone do navegador da BIOS) |
| O script | — (a regra é o núcleo em C) | O Lua 5.4 do `scripts/jogo.lua`: `iniciar()`, `quadro(n)` e o `ps2.*` (`engines/ps2/modelo2d/src/script.h`) |

## Como fazer o jogo

1. **Projeto novo:** no Studio, Novo projeto → PS1 ou PS2 → **2D**. Começa pelo exemplo "Quatro Mundos" (uma fase de
   cada gênero) e abre no **Editor 2D**. Pela linha de comando: `ps1cli new MeuJogo --modelo 2d` (PS1) ou
   `ps1cli ps2 novo MeuJogo --modelo modelo2d` (PS2).
2. **Os sprites:** a arte vira quadros pelo `ps1cli sprite projeto` (a skill `sprites-2d`) ou pelo 📥 da aba 🧍 Sprites do
   editor. Na aba, faça as animações e as caixas de cada quadro (a luta precisa da caixa de golpe só nos quadros que batem)
   e grave o `sprite.json`.
3. **Os mapas:** na aba 🗺 Mapas, crie a fase (o gênero), escolha o tileset, as camadas (o fundo com paralaxe, o chão que
   colide), pinte com o botão esquerdo (o direito apaga; "Encher" faz um retângulo), ponha os objetos (o jogador, os
   inimigos, os itens, a saída; o rival na luta) e grave.
4. **✔ Conferir** monta o jogo como o build (os limites de textura de cada console) sem compilar; **🔨 Compilar** e
   **▶ Jogar no emulador** (DuckStation no PS1, Play! no PS2).
5. Pela linha de comando: `ps1cli jogo2d previa <projeto> <fase> saida.png [--grade]` (o mapa inteiro em imagem),
   `ps1cli jogo2d quadro <pasta do sprite> <n> saida.png` (um quadro com as caixas) e `ps1cli jogo2d conferir <projeto> [ps1|ps2]`.

## A prova (os gates)

- `python tools/verify/verify.py emulator`: a rodada "engine 2D (51d)" compila o `projects/MeuJogoPS1_2D` com os
  autotestes (`-DPS1_SELFTEST_2D`) e roda no DuckStation: os testes do núcleo (`2DMAPA`, `2DPLATAFORMA`, `2DCIMA`,
  `2DNAVINHA`, `2DLUTA`, `2DPARALAXE`, `2DANIM`, `2DSAVE`), a VRAM e a RAM do SPU lidas de volta iguais (`2DTEXTURA`,
  `2DSOM`), o save no cartão (`2DCARTAO`), o robô em cada fase (`2DROBO`), cada fase desenhada e a tela lida de volta
  (`2DTELA`) e 600 quadros jogados em 600 VSyncs (`2DJOGO`).
- `python tools/verify/verify.py ps2`: a rodada "2D: Quatro Mundos (modelo2d)" com os mesmos testes do núcleo, os atlas na
  VRAM do GS (`2DVRAM`), os sons no SPU2 (`2DSOM`), o cartão, o Lua (`LUATEST`, `LUAJOGO`), o robô e a tela de cada fase,
  e a **regra do FPS**: o `teste/percurso2d.lua` leva a câmera pelos pontos da tabela `PERCURSO` do `jogo.lua` (cada fase
  inteira) e cada ponto tem de ficar em 58 fps ou mais, sem quadro acima de 20 ms.
- Os testes .NET: `tests/Ps1Engine.Tests/Jogo2dPs1Tests.cs` e `tests/Ps2Engine.Tests/Ps2Jogo2dTests.cs` (o gerador, os
  formatos das texturas, as cópias do núcleo) e `Ps2StudioTests` (a tela de projeto novo e o editor).
- O núcleo também compila no PC (o mesmo C) para conferir à mão; os números que o robô dá no PC são os mesmos do console.

## O que ficou de fora

- O PS2 não lê de volta as texturas de 8 bits da VRAM (o leitor do GS lê só os formatos de tela): a prova é a tela
  desenhada (`2DTELA`) e o `2DVRAM` (todos os atlas subiram).
- O núcleo não tem rampas nem blocos "atravessáveis por baixo" (plataformas de passar por baixo), nem música de fundo nas
  fases 2D (os 7 efeitos sim). Ver a dívida DT-322.
