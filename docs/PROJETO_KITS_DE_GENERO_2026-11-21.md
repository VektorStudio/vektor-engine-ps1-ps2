# Os kits de gênero das engines (21/11/2026): o projeto

O pedido do usuário (21/11): pôr na fila o que falta para um jogo no estilo do Resident Evil 2/3 e do Crash no PS1, do
Resident Evil 4 no PS2, e **desenvolver a física de carro para dentro da engine do PS1** (o estilo Gran Turismo), além de
"camera fixa podendo mover pra onde quiser colocando uma imagem estatica de fundo" e "definir por meio de linhas,
objetos quadrados e circulos a área propria de colisão". Ele pediu para **pôr na fila e esperar o sinal dele**. Este
arquivo é o projeto; nada foi implementado. Cada kit passa pelo debate da regra 1 antes de começar, e os números marcados
"a medir" saem do gate, nunca de estimativa.

A ideia de "kit": não é um jogo, é o conjunto de funções da engine + um projeto de exemplo + a tela no Studio para um
gênero. Quem cria um jogo novo escolhe o kit e começa com o básico do gênero funcionando.

---

## Kit 1 (PS1): o fundo fixo pintado, à moda do RE2/RE3

### O que o usuário pediu, como fica

- **A câmera fixa em qualquer lugar.** Já existe a câmera fixa por zona (`RoomRender_CameraZone`,
  `room_render.c:670`; as zonas vêm do `rooms.json` pelo `WorldRoomsCodegen.cs:771`). O que muda: cada zona pode ter um
  **fundo pintado** no lugar da sala 3D. No Studio, você põe a câmera onde quiser (posição, para onde olha, a abertura
  da lente), e a engine usa exatamente aquela câmera para os personagens 3D, para eles "pisarem" no chão da imagem.
- **A imagem de fundo.** 320×240 (ou 320×480 entrelaçado no menu), feita de três jeitos, à escolha:
  1. renderizada pelo Studio a partir da sala 3D (a mesma câmera, com a luz assada e a qualidade alta, sem o limite do
     console: é só uma imagem);
  2. renderizada no Blender pela ponte que já existe;
  3. pintada ou gerada por IA (regra 15, ChatGPT; regras 6, 10 e 11 do estilo), sobre um esboço da sala com a câmera
     certa.
- **A máscara de profundidade** (o personagem passa atrás da mesa e do batente). Você desenha sobre a imagem os recortes
  do que fica na frente (polígonos) e dá a profundidade de cada um. No console, cada recorte vira um pedaço da própria
  imagem desenhado de novo **por cima**, na posição dele na ordem de desenho (OT): quem está mais longe que o recorte
  fica atrás. É a técnica clássica da época.
- **A colisão por formas.** Hoje a colisão é feita de caixas retas, tiradas da geometria (`collision.h`:
  `Collision_Resolve`, círculo contra caixa). Ganha três formas novas, desenhadas no chão, em vista de cima ou por cima
  da própria imagem:
  - **linha** (um segmento de parede, com espessura): a parede torta, o balcão em diagonal;
  - **retângulo girado** (a caixa em qualquer ângulo): a mesa de lado, o carro atravessado;
  - **círculo**: a coluna, o barril, a árvore.
  As caixas de hoje continuam. As contas seguem em inteiros, como o resto (o círculo do jogador contra o ponto mais
  perto do segmento; contra o retângulo girado, a mesma conta no espaço do retângulo). Vale também nas salas 3D, não só
  nas de fundo pintado.
- **O chão e os degraus** com fundo pintado: as mesmas caixas de piso e o terreno de hoje, desenhados por baixo da
  imagem (invisíveis).

### Como fica na memória do console (a medir no gate)

- A imagem de 320×240 em 16 bits ocupa 150 KB de VRAM. Ela fica numa área livre da VRAM e é copiada para a tela a cada
  quadro pela própria GPU (cópia de VRAM para VRAM), sem gastar o processador. O que cabe ao lado das texturas dos
  personagens sai da medida do `VramAllocator`.
- No CD, a imagem vai comprimida pelo MDEC (o mesmo decodificador do vídeo STR, que já existe em `fmv.c`): menos CD e
  leitura mais curta na troca de câmera. A troca de câmera dentro da sala lê a próxima imagem do CD; para não piscar,
  as imagens das zonas vizinhas ficam pré-carregadas na RAM (quantas cabem: a medir).

### Os itens

| # | O quê | Tamanho |
|---|---|---|
| KR1 | O fundo pintado por zona de câmera: a imagem na VRAM, a cópia por quadro, a câmera exata do Studio. **Já está na fila como o T2** (bloco T, a fazer): o KR1 e o KR2 são o T2, com o pedido do usuário somado (a câmera em qualquer lugar e as três fontes da imagem) | M |
| KR2 | A máscara de profundidade. O T2 usa o bit de máscara da GPU (STP): a imagem grava a máscara onde há objeto na frente e o personagem é desenhado com o teste da máscara ligado. Para o personagem que passa **na frente** do objeto, a máscara de cada recorte só é ligada quando o personagem está mais longe que ele (a escolha entre isso e redesenhar o recorte na OT fica para o debate do item, pela medida) | M |
| KR3 | A colisão por formas: linha, retângulo girado, círculo (PS1, nas salas 3D e nas de fundo) | M |
| KR4 | A tela no Studio: pôr a câmera, gerar ou importar a imagem, desenhar os recortes e as formas de colisão | M–G |
| KR5 | A imagem comprimida pelo MDEC no CD e o pré-carregamento das zonas vizinhas | M |
| KR6 | O projeto de exemplo (uma casa com 4 câmeras) e o autoteste da máscara (personagem atrás e na frente da mesa) | P |
| — | Junto, da fila EF: EF1 (pausa), EF2 (cartão), EF11 (inventário), EF41 (reação ao tiro e hit stop), EF42 (mira 3D) | — |

O PS2 pode ganhar o mesmo depois (KR7), com um cuidado: a tela de 640×448 em 32 bits pede 1,1 MB de VRAM só para a
imagem; ela iria em 8 bits com paleta (cerca de 280 KB) ou em 16 bits. Fica para quando o kit do PS1 estiver provado.

---

## Kit 2 (PS2): ação em 3ª pessoa, à moda do RE4

| # | O quê | Tamanho |
|---|---|---|
| — | Da fila EF: EF47 (analógico), EF49 (`ps2.raio`), EF50 (projéteis), EF51 (separação, recuo, hit stop), EF6 e EF7 (carregar por partes, texturas por sala), EF5 (roubo de vozes) | — |
| KA1 | A câmera sobre o ombro com o modo de mira (o personagem para, a câmera chega perto, o laser da mira pelo `ps2.raio`) | M |
| KA2 | A reação por parte do corpo (tiro no joelho ajoelha, na cabeça cambaleia) ligada às hitboxes por osso que já existem | M |
| KA3 | A maleta em grade e a loja: funções Lua prontas (`ps2.grade_*`) e a tela pela camada 2D, sem motor novo | M |
| KA4 | O projeto de exemplo (uma vila pequena com 10 inimigos) e o percurso de 30 fps | M |

---

## Kit 3 (PS1): plataforma, à moda do Crash

| # | O quê | Tamanho |
|---|---|---|
| — | Da fila EF: EF39 (queda e teto), EF44 (objetos que quebram e quicam), EF45 (beirada), EF18 (células lidas sem parar) | — |
| KP1 | O pulo de plataforma: altura pelo tempo do botão, controle no ar, tolerância na beirada, o pulo guardado | M |
| KP2 | As plataformas que se mexem e levam o jogador (no PS2 o HE5 faz o mesmo para o trem) | M |
| KP3 | As caixas que quebram, quicam e dão item, e o giro do personagem que as derruba | M |
| KP4 | A ordem de desenho pré-calculada no PC por trecho do corredor (o truque da época para desenhar mais): o Studio calcula, para cada pedaço do caminho, o que se vê e em que ordem; o console só lê a lista | G |
| KP5 | O projeto de exemplo (um corredor de 2 minutos) e o percurso de 30 fps | M |

---

## Kit 4 (PS1): corrida, à moda do Gran Turismo

O que o usuário pediu: "Desenvolva isso, para por dentro da engine e fazer ela." A física de carro não existe em nenhuma
das duas engines (confirmado nas auditorias). Este é o projeto.

### O carro (a física, em ponto fixo, no passo fixo que a engine já usa)

- **O corpo:** a posição, a velocidade, o rumo e a velocidade de giro em inteiros (o mesmo estilo do `collision.c`, que
  é determinístico: o replay já existe e passa a valer para a corrida).
- **As quatro rodas:** de cada roda sai um raio para baixo até o chão da pista (a altura da pista na grade, como o
  terreno de hoje). Cada roda tem uma mola e um amortecedor: a força sobe com o quanto a mola encolhe. Isso dá o peso
  que passa para a frente na freada e para fora na curva, e o carro que inclina (só no desenho).
- **O pneu:** a força para o lado sai do ângulo entre para onde a roda aponta e para onde ela anda, por uma tabela
  (sobe reta e satura: o pneu agarra até um limite e depois escorrega). A força para a frente sai do motor e do freio. As
  duas juntas respeitam o limite do pneu, que cresce com o peso em cima da roda: é isso que faz a derrapagem e o
  "subesterço" aparecerem sozinhos.
- **O motor e o câmbio:** a curva de torque por rotação numa tabela, as marchas com as relações, o câmbio automático ou
  manual, o freio e o arrasto do ar. O som do motor muda de tom com a rotação (a SPU muda o tom da voz enquanto toca).
- **Os números do carro** (massa, potência, aderência, molas) num arquivo por carro, editado no Studio, com a prévia
  andando.
- **O custo:** 4 raios e algumas multiplicações por carro por passo; o número de carros que cabem a 30 fps sai da medida
  (o alvo de partida, a conferir: o jogador mais 3 a 5 rivais).

### A pista

- **O traçado é uma curva** (a linha do meio, com a largura e a inclinação lateral em cada ponto), desenhada no Studio. A
  malha da pista, as zebras, o muro e o gramado saem da curva sozinhos, cortados em pedaços que o jogo lê do CD enquanto
  corre (precisa do EF18).
- **Os pontos de passagem e a volta:** a linha de chegada, os setores, o cronômetro da volta e da corrida, a posição na
  corrida e o "contra-mão".
- **A colisão com o muro:** a pista sabe a distância do carro até a borda pela curva, sem caixa nenhuma.

### Os rivais

- **A linha de corrida:** o Studio calcula uma trajetória ideal pela curva e a velocidade em cada ponto (mais devagar
  onde a curva fecha). O rival olha um pouco à frente nessa linha e vira o volante e acelera para segui-la, usando a
  mesma física do jogador (sem trapaça), com um ajuste de dificuldade e de "agressividade".
- **Ultrapassar e não bater:** o rival desvia para o lado quando há um carro à frente.

### A câmera, o replay e o resto

- A câmera de perseguição com mola (atrás e um pouco acima, que atrasa na curva), a de dentro do carro e a de TV
  (pontos fixos na pista, a câmera fixa que já existe).
- O replay pela fita que já existe (`tape.c`), com as câmeras de TV.
- O velocímetro, o conta-giros, a marcha, a volta e a posição no HUD.

### Os itens

| # | O quê | Tamanho |
|---|---|---|
| KC1 | O carro: as 4 rodas por raio, as molas, o pneu por tabela, o motor e o câmbio, em ponto fixo; o autoteste com o carro freando, fazendo a curva e derrapando, com os números conferidos | G |
| KC2 | A pista pela curva: o traçado no Studio, a malha gerada em pedaços, a altura e a borda pela curva | G |
| KC3 | A volta: a chegada, os setores, o cronômetro, a posição | P |
| KC4 | Os rivais pela linha de corrida e a velocidade de cada ponto | M–G |
| KC5 | As câmeras (perseguição, de dentro, de TV), o replay, o HUD e o som do motor pelo tom | M |
| KC6 | O arquivo do carro e a tela no Studio com a prévia andando | M |
| KC7 | O projeto de exemplo (uma pista curta, 1 carro e 3 rivais) e o percurso de 30 fps | M |
| — | Depende do EF18 (ler a pista do CD sem parar) | — |

O PS2 ganha a mesma física depois (o EF54 da `docs/FILA_ESSENCIAIS_2026-11-21.md`), em ponto flutuante, com o mesmo
desenho.

---

## O que a fila já tinha e os kits aproveitam (para não fazer duas vezes)

| Kit | Item da fila que já existia | Observação |
|---|---|---|
| KR1, KR2 | T2 (o fundo pré-renderizado com o bit de máscara) | O mesmo item, com o pedido de 21/11 somado |
| KP4 | Q2 (a visibilidade entre células, parado) e Q8 (a fase em trilho, a fazer) | O Q8 é a curva e a câmera presa nela; o KP4 soma a ordem de desenho por trecho |
| KC2 | Q8 (a curva pré-calculada) | A pista usa a mesma curva, com a largura e a inclinação |
| EF18 (ler sem parar) | F9 (o `CdReadCallback` em anel) e F53 (o LZ4 em fatias) | O EF18 é feito pelo F9 e pelo F53 |
| KC5 (o replay) | F62 (o fantasma pela fita) | O fantasma serve à corrida contra o tempo |

---

## Além do limite: o que as duas engines ainda não usam do hardware (21/11, a terceira rodada)

O usuário pediu (21/11): "sugerir coisas para adicionar dentro da engine para tornar ela autosustentável e que possa ir
além do limite estabelecido". A terceira rodada de auditoria olhou as técnicas que os estúdios da época usavam para
passar do limite, e o quanto a engine depende de programas de fora. O que já existe nas duas e não precisa de nada: o
buffer duplo da VU1 e os lotes prontos, o RTPT da GTE e o trabalho intercalado com ela, o scratchpad nos laços quentes do
PS1, a animação de paleta, o IPU para imagens, o LZ4 do PS2, o instancing do PS2, a subdivisão do PS1, o bloom, o DOF e
o eco por feedback do GS.

### O que falta e já está em alguma fila

F41 (overlays de código no PS1), F9 (leitura do CD em anel), F53 (LZ4 em fatias nos dois), F25 (leitura do PS2 sem
esperar, cortado da fila reduzida), W5 (o DMA do scratchpad do PS2), U3/F40 (vértices em 16 bits pela VIF), W6b, Q2, Q8,
T2, T3, EF14 (mipmap), EF21 (portais), EF23 (MIDI no PS1), EF24 (48 vozes), EF33 (sombra), EF69 (textura que rola).

### O que falta e não está em fila nenhuma (os itens LM)

| # | Engine | O quê | Por que passa do limite | Tamanho |
|---|---|---|---|---|
| LM1 | PS1 | O MDEC para imagens grandes (os fundos do KR1, as telas, as texturas grandes) e a cor de 24 bits nas telas paradas | O decodificador de vídeo trabalha de graça ao lado da CPU e a imagem ocupa uma fração do CD | M |
| LM2 | PS1 | O som longo em anel na SPU (ambiente e falas longas sem o XA) | O XA ocupa o leitor; o anel na SPU deixa o leitor livre para as células | M |
| LM3 | PS1 | O impostor automático: a malha longe vira um sprite renderizado pelo Studio | Desenha muito mais coisa ao longe pelo mesmo custo (o truque do Spyro) | M |
| LM4 | PS1 | A cópia de textura na VRAM (`MoveImage`) e a textura renderizada de verdade: espelho, portal, monitor de câmera | O efeito sai da GPU, sem refazer a imagem na CPU | M |
| LM5 | PS1 | O laço mais quente do cenário em assembly (`.s`), depois de medido no profiler | É o último passo de otimização dos jogos da época; só onde a medida mostrar ganho | M |
| LM6 | PS1 | Os menus em 640×480 trocando o modo de vídeo só no menu | O texto e a arte do menu ficam nítidos sem pesar o jogo | P |
| LM7 | PS2 | Os overlays de código (módulos lidos do disco num endereço fixo), como o F41 do PS1 | Mais RAM para o conteúdo | G |
| LM8 | PS2 | A thread da lógica separada do desenho no EE | A lógica do quadro seguinte corre enquanto o quadro atual é desenhado | G |
| LM9 | PS2 | Módulos próprios no IOP (IRX) para ler o disco e tocar o som | O IOP vira um segundo processador; hoje só a bancada tem IRX próprio | G |
| LM10 | PS2 | O impostor ao longe (como o LM3) | Igual ao LM3 | M |
| LM11 | PS2 | O desenho em meia altura (640×224 por campo) como opção | Libera VRAM para texturas; custa nitidez vertical (decisão visual do usuário) | M |
| LM12 | PS2 | O espelho e a distorção do calor por textura renderizada | Efeitos da época que o GS faz bem | M |
| LM13 | PS2 | O PATH3 em paralelo (subir texturas enquanto a VU1 desenha) | Hoje foi deixado de fora de propósito (`anel.h:10`); vale reabrir junto do HE3/EF7, pela medida | M |
| LM14 | PS2 | A VU0 em micro modo (um microprograma próprio para a skin ou a física) | Hoje a regra do projeto manda usar só o macro modo (`DOCUMENTO_MESTRE_PS2.md:50`): mudar isso é decisão do usuário | G |

### A engine que se sustenta sozinha (os itens SS)

| # | Engine | O quê | Tamanho |
|---|---|---|---|
| SS1 | os dois | Os kits de gênero no "Projeto novo" (os kits 1 a 4 deste arquivo e os que vierem: luta 3D, RPG) | conforme o kit |
| SS2 | os dois | O orçamento que corta sozinho: o build mede e propõe o corte (a textura que desce de tamanho, o LOD mais forte, o `pacoteKb` pela medida, a DT-489), e aplica com um clique; hoje só mede, avisa e reprova | M |
| SS3 | os dois | A ajuda por função dentro do Studio: a referência de cada função `ps2.*` e de cada comando de script do PS1, com o exemplo, e o autocompletar no editor | M |
| SS4 | os dois | Menos programas de fora: o masterizador do CD sem o Python (em C#, como o gravador de ISO do PS2 já é), o codificador de XA e de STR próprio no lugar do psxavenc. O FFmpeg, o compilador e os emuladores continuam (refazê-los não compensa) | G |


## A ordem sugerida entre os kits

1. **Kit 1 (fundo pintado, PS1):** é o gênero da engine, o mais perto de pronto e o mais rápido de mostrar.
2. **Kit 2 (RE4, PS2):** casa com o porte do HL2 (o analógico, o raio e os projéteis servem aos dois). Combinar com a
   sessão do porte, que mexe nos mesmos arquivos.
3. **Kit 4 (corrida, PS1):** o maior; começa pelo KC1 (o carro numa pista plana) para provar a física antes do resto.
4. **Kit 3 (plataforma, PS1):** o KP4 é o mais pesado de ferramenta.
