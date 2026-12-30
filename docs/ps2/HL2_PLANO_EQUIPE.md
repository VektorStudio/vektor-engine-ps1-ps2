# O porte do HL2 para o PS2: o plano da equipe (21/11/2026)

Pedido do usuário (21/11): trabalhar em equipe, cada sessão com a sua parte, conversando antes para não gerar conflito,
erro nem bug, e entregar no tempo reduzido sem baixar a qualidade do jogo. Este arquivo junta tudo o que foi combinado.
As decisões do jogo ficam no `docs/ps2/HL2_PROMPT_MESTRE.md` (seção 5); a lista dos itens, na
`docs/FILA_MEGAPROMPT_2026-11-10.md`.

## 1. Quem faz o quê

| Sessão | A parte dela | Os arquivos |
|---|---|---|
| **Half-Life 2 PS2 port analysis** (a engine do porte) | P00 (itens 2 a 4), P0, HE1 a HE10, o HL na engine (HL6, HL7, HL10, HL11), o gate rápido do porte, a ISO de teste | o desenho e a VRAM no `mundo.c`, o `main.c` do vídeo e do letreiro, o `mpeg.c`, o `octree.c` e o `jogador.c` da colisão; no Core, o `Ps2Importar`, o `Ps2Cena` e o `Ps2Iso` |
| **PS1 Engine Studio continuação** | toda a engine do PS1; no PS2, o som (`som.c`, `reverb.c`), o cartão, o disco (a tampa aberta), as opções (`fluxo.c`), a tela de erro (`crash.c`), a voz e o controle; as funções dela no `script.c` | os arquivos ditos; os testes no PC e os documentos dos itens dela |
| **HL2 PS2: o lado do PC (HL13 a HL16)** (`hl2-lado-pc`) | o resto do HL14, o HL13, o HL15 e o HL16 | `tools/hl2` e `<LOCAL_PORT_DIR>`; não toca na engine |

Os itens EF da outra fila que são o mesmo trabalho dos HE ficam com a sessão da engine do porte: o EF6 e o EF7 (= HE3), o
EF15 (= HE4), o EF16 (= HE7) e o EF19 do PS2 (= HE9). Já feitos pela sessão do Studio e usados como base: a vibração
(item 1 do P00), o analógico (EF47) e o pulo pelo aperto novo (EF48).

## 2. As regras entre as sessões

1. **Os arquivos que duas sessões tocam** (o `main.c` e o `mundo.c` do PS2): quem vai editar avisa antes, pela mensagem,
   com a função e as linhas. Edições pequenas, e o commit logo depois do gate.
2. **Os gates com emulador** (o PCSX2 e o Play!): um por vez. Quem começa avisa, e quem termina também. Enquanto um gate
   roda, ninguém muda o Core, a engine nem as demos (o gate compila tudo isso no meio da rodada).
3. **Os commits** são só dos próprios caminhos (`git commit -- caminhos`). Num arquivo com mudança de outra sessão, a
   própria linha vai para o índice a partir do `HEAD`, com o `git hash-object` e o `git update-index`.
4. **As demos** (`projects_ps2/MeuJogoPS2` e `projects_ps2/OFarolDaIlhaCinza`) recebem a mudança da engine. Um arquivo de
   demo com mudança de outra sessão recebe só a edição, nunca a cópia por cima.
5. **O código de fora** (os agy, o Antigravity) não entra: é reescrito pelo Claude Code (regra 18). As cópias do que foi
   tirado em 21/11 estão em `<LOCAL_PORT_DIR>\0_FERRAMENTAS\antigravity_descartado`.
6. **O que falta ou está inconsistente na engine do PS2** (pedido do usuário, 21/11): a sessão do porte, ao achar, manda
   para a sessão da engine (PS1 Engine Studio continuação), que põe na fila dela e implementa. As duas conversam por
   mensagem para qualquer coisa. Os itens HE já combinados seguem com a sessão do porte.
7. **Os formatos entre o PC e a engine** (o pacote que a engine lê) são combinados entre a sessão do lado do PC e a da
   engine antes de escrever.

## 3. Os cortes de tempo, sem baixar a qualidade

| Corte | O que muda | O ganho |
|---|---|---|
| O gate rápido do porte | compila e roda só a cena do HL2 no PCSX2 e mede os 30 fps (de 3 a 5 min); o gate inteiro (82 min só nos testes .NET) fica para o fim de cada bloco | mais de 15 h |
| O pacote pronto no PC | o `tools/hl2` grava os lotes por material, as tiras e a cor por vértice no formato que a engine desenha; a engine só lê | de 6 a 10 h |
| As texturas de longe em 64 px até o HE3 | o teto alto, os trilhos e os fundos em 64 px (a regra 12) para o vagão com o pátio caber nos ~753 KB sem a troca por área | de 3 a 4 h na primeira ISO |
| O que a engine já tem | o EF47 no P0, o leitor em fluxo das falas no vídeo (HE7), a luz dos props junto com o HE1, o trem como plataforma no caminho gravado | de 4 a 6 h |
| Um emulador por passo | o PCSX2 a cada passo; o Play! e o console no fim de cada bloco | de 2 a 4 h |
| Três sessões ao mesmo tempo | a engine, o Studio e o lado do PC | o lado do PC sai do prazo |
| O loop da noite | a sessão trabalha sozinha à noite, um passo por vez com o gate rápido e o commit; relatório de manhã | o dia rende ~20 h |
| Menos idas e vindas | decisão técnica sem perguntar; fotos e relatórios por bloco | de 10% a 15% por passo |
| Um teto por passo | se um passo passa do teto (~2 h), entra a solução mais simples com o mesmo resultado na tela, e o resto vai para a fila | evita o passo que emperra |
| Os testes em duas etapas | o pendrive pelo OPL a cada passo e o DVD-R só no fim | o DVD não trava os passos |

**O que não se corta:** a colisão do BSP (HE9) e a física com os inimigos (HL10), a física inteira (só a água sem física),
os 30 fps medidos e o teste no console do usuário (regra 24).

## 3b. O que a engine já tem e o que limita (lido no código em 21/11)

- **O pacote do disco** (`engines/ps2/modelo3d/src/pacote.h`, o `PS2P` versão 2 que o `Ps2Projeto.GerarPacote` do
  Studio grava) já guarda a cor por vértice (3 floats por vértice) e uma textura por objeto, de até 256 px em 4 ou 8 bits,
  com os lotes prontos da VU1. Por isso, no porte, o HE1 não precisa mudar o Core: o `tools/hl2/pacote_ps2.py` grava a
  luz de cada vértice direto no pacote. O HE1 do `Ps2Importar` (a média dos 3 cantos) fica para os outros jogos.
- **Os limites que travam o porte:** `MODELOS_MAX` = 64 objetos no jogo inteiro e `MODELOS_MAX_VERTS` = 30.000 vértices
  somados (~80 bytes de RAM por vértice), em `modelos_ia.h`; o mesmo no Studio (`Ps2Projeto.MaxModelos` e
  `Ps2Cena.ObjetosPorSala`). O vagão com o pátio pede 169 materiais e ~37 mil vértices só do mapa. O HE2 começa por subir
  esses números, medindo a RAM e o pacote do quadro (`MUNDO_QWORDS_FIXO` e as saídas do `mundo.h`), com o mesmo número
  nos dois lados.
- **Juntar texturas num atlas** não serve no mapa: as texturas do mapa repetem (a UV passa de 1), e o atlas cortaria a
  repetição.

## 4. A ordem e o prazo

| Passo | O que entrega | Tempo |
|---|---|---|
| P00 (itens 2 a 4) | a posição da imagem no 480p, o letreiro só nos testes, o filtro do jogador e as demos iguais à engine | ~1,5 h |
| O gate rápido do porte | a rodada de minutos da cena do HL2 | 2 a 3 h |
| HE1 + HE6 | a luz por vértice no mapa e nos props | 2 a 3 h |
| HE2 pelo pacote pronto | o vagão desenhado no emulador (a primeira foto real) | 3 a 4 h |
| HE4 + HE8 | o vidro e o céu | 2 a 3 h |
| **A primeira ISO** | o vagão e o pátio no pendrive | **5 a 7 h de trabalho, 1 dia de relógio** |
| HE9, HE5, HE7, HE3 | a colisão, o trem andando, o vídeo do disco, as texturas por área | 15 a 20 h |
| HL6, HL7, HL11, HL10, HL8 | os NPCs, as falas e as cenas, a abertura e o menu, a física e os inimigos, os 30 fps nos 6 mapas | 20 a 25 h |
| **O capítulo 1 inteiro** | | **35 a 50 h de trabalho; 3 a 4 dias de relógio** com o loop da noite e as três sessões |
