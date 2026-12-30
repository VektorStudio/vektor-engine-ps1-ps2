# O ícone 3D animado do save (DT-108)

O navegador do cartão de memória da BIOS do PS2 mostra cada save com um modelo 3D (o arquivo `.icn` que o `icon.sys`
aponta). O `.icn` aceita **várias formas** (as posições de cada vértice em cada forma) e uma **animação** que troca de uma
forma para outra. Até 17/10/2026 a engine gravava só uma forma (conferida com o `Sys_net.ico`, um ícone de verdade da
Sony das pastas de documentação do usuário). Agora grava várias, e o jeito de gravar foi conferido nas fontes abertas e
no navegador da BIOS do console do usuário (pelo PCSX2).

## As fontes (todas abertas; o código do Studio é próprio)

| Fonte | Licença | O que diz do bloco de cada forma |
|---|---|---|
| Martin Åkesson, *PS2 Icon Format v0.5* (2003): https://www.ps2savetools.com/ps2icon-0.5.pdf (cópia no site do mymc: http://www.csclub.uwaterloo.ca:11068/mymc/ps2icon-0.5.pdf) | BSD | Cabeçalho da animação: `0x01`, o tamanho em quadros, a velocidade (float), o deslocamento e o número de blocos. Cada bloco: o número da forma, o número de chaves, 2 palavras "desconhecidas" e depois as chaves (tempo e valor, 2 floats). Não diz quantas chaves vêm depois das palavras desconhecidas |
| mymc+ (`mymcplus/ps2icon.py`): https://github.com/thestr4ng3r/mymcplus/blob/master/mymcplus/ps2icon.py | GPL-3 (só lido, nada copiado) | Bloco de 16 bytes (a forma, o número de chaves e 2 desconhecidos) e depois **número de chaves − 1** chaves |
| ps2mc-browser (`ps2mc/icon.py`): https://github.com/caol64/ps2mc-browser/blob/HEAD/packages/ps2mc-core/src/ps2mc/icon.py | MIT | O mesmo do mymc+: 16 bytes e número de chaves − 1 chaves (só pula as chaves, não usa) |
| Open PS2 Loader, o ícone 3D dos saves (`src/saveicon.c` do PR 843): https://github.com/NathanNeurotic/Open-PS2-Loader/pull/843 | AFL-3.0 | Bloco: a forma, o número de chaves e **todas** as chaves (8 bytes cada). O peso de cada forma no tempo `t` é a interpolação linear entre as chaves (antes da 1ª e depois da última, o valor da ponta); `t` = segundos × 60 × velocidade, voltando ao início no tamanho da animação; o vértice = soma das formas pelos pesos, dividida pela soma dos pesos |
| O `Sys_net.ico` da Sony (pasta de documentação do usuário; não vai para o git) | — | 1 forma, 1 chave: o bloco tem 16 bytes (a forma 0, 1 chave, 0.0 e 1.0) |

**O que concorda:** o tamanho de cada bloco é `8 + 8 × número de chaves` em todas as leituras (as duas "desconhecidas"
do mymc+ e do Åkesson são os mesmos 8 bytes que o OPL lê como a 1ª chave), e é o que o ícone da Sony tem.
**O que discorda:** se esses 8 bytes são uma chave de verdade (OPL) ou não (mymc+). O PCSX2 decidiu (abaixo).

## A prova no navegador da BIOS (o gate `ps2`)

`tools/verify/icone_bios.py` (chamado pelo gate `ps2` depois das rodadas do PCSX2):

1. formata um cartão numa pasta de dados temporária do PCSX2 e grava 2 saves pelo `ps1cli ps2 cartao <cartão>
   icone-teste`: o **ANIMADO** (o cubo e uma placa larga e baixa; a forma 0 com as chaves (0, 1) e (60, 0), a forma 1 com
   (0, 0) e (60, 1), 120 quadros) e o **PARADO** (o mesmo cubo, 1 forma);
2. abre o PCSX2 só com a BIOS do console do usuário (`-bios`), aperta ✕ duas vezes (Navegador → cartão 1) mandando as
   teclas por mensagem para a janela que ele mesmo abriu (sem foco: nada vai para as janelas do usuário) e tira 8 fotos
   pela tecla de captura do próprio PCSX2 (a imagem do GS, nunca a tela do usuário);
3. conta os pixels da face vermelha de cada ícone em cada foto: o animado tem de variar 2 vezes ou mais (cubo ↔ placa) e
   o parado menos de 1,7 vez (só o brilho da seleção).

**Resultado (17/10/2026, BIOS scph39001, PCSX2 2.8.2):** o animado foi do cubo (3.077 pixels) à placa (1.282 pixels),
2,40 vezes; o parado variou 1,54 vez. Se a BIOS ignorasse o 1º par de cada forma (a leitura do mymc+), a forma 0 ficaria
com peso 0 e a 1 com peso 1 o tempo todo: o ícone seria a placa parada. Como ele **começa no cubo**, o 1º par é uma chave
(a leitura do OPL). A prova contrária também foi feita: o mesmo save com os pesos fixos (a forma 1 sempre 1) fica parado
na placa.

## O que a engine grava (`src/Ps1Engine.Core/Ps2/Ps2Icone.cs`)

- `Ps2Icone.Modelo` ganhou `Formas` (as posições de cada forma), `Quadros` (o tamanho da animação, 60 por segundo) e
  `Chaves` (as chaves de cada forma); sem eles o arquivo sai igual ao de antes (1 forma, a chave da Sony).
- `Ps2Icone.DoPersonagemAnimado`: o ícone do jogo é o personagem em 2 formas do clipe parado (o 1º quadro e o do meio;
  sem diferença entre elas, o andar), trocando em laço no tempo do clipe (`ChavesEmLaco`). O `icone_ia.c` do projeto já
  sai assim (`Ps2Icone.Gerar`); o ícone de apagar (cinza) anima igual. Só até 1.350 vértices (`MaxVertsAnimado`): acima
  disso o arquivo passaria do maior ícone de 1 forma que a engine já gravava (1.800 vértices, 76 KB), e o limite de
  tamanho do `.icn` na BIOS não foi medido; o ícone fica parado. O autoteste `SAVEICONE` lê o `.icn` de volta num espaço
  de 96 KB (antes 64 KB, menor que o ícone parado de 1.800 vértices).
- `Ps2Icone.IconSys`: o `icon.sys` (964 bytes, o `mcIcon` do libmc) com os mesmos valores do `cartao.c` da engine.
- Testes: `tests/Ps2Engine.Tests/Ps2IconeTests.cs` (o arranjo dos blocos, a mesma medida nas formas, o personagem
  animado, o `icon.sys`).

## O que não foi conferido

- Mais de 2 formas e chaves fora de ordem (o OPL aceita até 32 formas; a engine grava 2).
- A velocidade diferente de 1 e o deslocamento (o 4º campo do cabeçalho): a engine grava 1 e 0, como a Sony.

## O jogador da IA no ícone (DT-128, 2026-10-19)

O ícone aceita até 600 triângulos (450 com 2 formas, para o arquivo não passar do maior ícone de 1 forma), e o jogador
da Produção IA tem 4.500: antes o ícone virava o cubo. Agora o ícone leva uma **cópia reduzida só para ele**
(`src/Ps1Engine.Core/Ps2/Ps2IconeReducao.cs`); o personagem do jogo não muda.

- A redução junta os dois vértices de uma aresta num deles (o colapso de meia aresta, com o erro quadrático de Garland e
  Heckbert; as bordas seguras por um plano em pé; sem dobrar face nem criar aresta com 3 faces). Todo vértice que sobra é um
  vértice do personagem, com os ossos, os pesos, a cor e o S,T dele: a pose do clipe e as 2 formas do ícone animado saem
  como antes. Nas costuras da textura, o canto que fica é o de S,T mais perto.
- Com um clipe que mexe, a cópia vai a 450 triângulos e o ícone continua animado; sem clipe que mexa, a 600.
- `ps1cli ps2 cartao <cartão> icone-personagem <personagem.glb>` grava um save só com esse ícone.
- Provas: `Ps2IconeTests.TheAiPlayerOf4500TrianglesGetsAReducedCopyOnlyForTheIcon` (o jogador do Farol: até 600
  triângulos, todo vértice com os ossos e os pesos de um vértice original, a caixa em volta dentro de 3% da altura, o ícone
  animado de 2 formas) e a rodada do gate `ps2`: o PCSX2 abre a BIOS com um cartão só com o save do jogador, e as fotos
  têm de mostrar o casaco amarelo dele e nenhuma face vermelha do cubo (`icone_bios.conferir_personagem`).
