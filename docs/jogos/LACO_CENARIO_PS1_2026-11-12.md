# O laço que desenha o cenário do PS1 (12/11/2026)

O usuário aprovou o item 1 do plano: reescrever o laço que desenha o cenário. O motivo veio das medidas:

- na Frente da casa do Hollow, o processador gasta 508 linhas montando o cenário e a GPU só 87;
- o gargalo é o C que roda por triângulo, não o tamanho do mapa.

A meta, medida no gate de sala, é o cenário abaixo de 200 linhas sem a lanterna e abaixo de 400 com ela, sem tirar
nenhum efeito.

## O que já existia e não precisa ser feito

**A luz parada da sala** já vem pronta: a cor de cada canto é calculada uma vez, na entrada da sala (o `lit_cache` do
`draw_prims_fast`). Não é recalculada a cada quadro.

## Onde o tempo vai (o cronômetro `ROBOCENA` do gate de sala)

O cronômetro mede três trechos:

- os pedaços (`draw_piece`);
- o laço rápido (`draw_prims_fast`);
- o caminho geral dentro dele (o `draw_tri` do triângulo colado na câmera ou que entortaria a textura).

Ele soma os desenhos do mesmo ponto, então vale a proporção entre os trechos, não o valor absoluto.

| Sala | O laço rápido (com o geral) | O caminho geral |
|---|---|---|
| Frente da casa (15) | ~400 | 103 a 118 |
| Quintal (9) | ~400 | 150 a 281 |

O caminho geral trata poucos triângulos, e mesmo assim leva de 1/4 a mais da metade do tempo do cenário. Cada um desses
triângulos passa por mais trabalho a cada pedaço:

- a divisão perto da câmera e a divisão contra a textura torta;
- uma nova transformação pela GTE;
- a neblina por canto;
- o degradê.

## As etapas, na ordem

1. **O caminho geral mais barato.** O pedaço da divisão herda o que o triângulo pai já calculou (a cor, a neblina, a
   transformação) em vez de refazer. É onde a medida mostra mais tempo.
2. **Os quads** (K1 da fila): quatro cantos por vez no chão e nas paredes, com uma transformação e uma primitiva no
   lugar de duas.
3. **A GTE trabalhando junto** (K2): ler a UV e a cor enquanto a transformação roda.
4. **A lanterna só no que ela toca:** a conta por vértice e por canto só nos pedaços que o cone alcança, como já é feito
   para os pedaços, e também para os triângulos.

Cada etapa sai com o gate de sala antes e depois, o gate do emulador, as fotos (regra 20) e o commit.

## O LC1 (12/11): o que a medida mostrou

- **As contagens do caminho geral (`ROBOGERAL`):** uns 700 triângulos por quadro entravam no caminho geral, e só de 150 a
  230 saíam desenhados. O resto estava atrás da câmera ou todo de um lado da tela.
- **O descarte desses triângulos:** agora é feito no laço rápido, pelos mesmos testes do começo do `draw_tri`. As
  entradas caíram para 114 a 266, mas as linhas do quadro não mudaram: esses triângulos eram baratos.
- **O cronômetro `ROBOCENA` não é confiável:** o contador de 16 bits dá a volta, e o robô desenha mais de uma vez por
  ponto. Fica só como proporção.
- **O perfil pelo depurador** (`amostrar_pc`, cerca de 130 amostras com o robô na Frente da casa):

| Onde | Fatia |
|---|---|
| O laço rápido (`draw_prims`) | ~27% |
| O caminho geral (`draw_tri`, `split_tri`, `emit_gouraud`) | ~21% |
| A lanterna | ~16% |
| A BIOS (a conferir: talvez o texto do robô) | ~15% |
| Os personagens | ~6% |
| A espera da GPU | ~4% |

O custo é espalhado: não há um ponto só para cortar. O ganho vem de deixar o laço inteiro mais barato. O próximo é o LC2,
os quads (metade das contas da GTE e das primitivas no chão e nas paredes).

## O LC2 (os quads): o formato e o que muda

**O formato do quad no TMD** (pesquisa de 12/11, regra 3: nada inventado):

- **A fonte:** o documento de formatos do Net Yaroze (1997), na [cópia do Internet Archive](https://ia600105.us.archive.org/21/items/net-yaroze-documents/040-1997-fileformat_hocr.html), em OCR.
- **O que ela mostra, para os quads sem a conta de luz:**
  - `0x29`, o liso: o flag 1, ilen 3, olen 5. As palavras: a cor (B, G, R e o modo), os vértices 1 e 0, os vértices 3 e 2.
  - `0x2D`, o texturizado: o flag 1, ilen 7, olen 9. As palavras: U0, V0 e CBA; U1, V1 e TSB; U2 e V2; U3 e V3; a cor;
    os vértices 1 e 0; os vértices 3 e 2.
- **O que ela não mostra:** os quads com a conta de luz (`0x28` e `0x2C`, os do padrão do triângulo `0x24` que a engine
  usa, com a normal), ilegíveis no OCR. A lista de pacotes da RomHacking não abriu.
- **Confirmado depois (12/11):** a página do formato TMD do Net Yaroze Europe ([tmdform](http://www.netyaroze-europe.com/~Sig1LL/tmd/tmdform.html))
  dá o `0x24` (o flag 0, ilen 5, olen 7) campo a campo igual ao que a engine grava, e diz que os quads são os mesmos
  pacotes com um ponto a mais, completados até a palavra: o `0x28` (o flag 0, ilen 4, olen 5) e o `0x2C` (o flag 0, ilen 7,
  olen 9). O `0x2C` fica U0 V0 CBA, U1 V1 TSB, U2 V2, U3 V3, a normal e o vértice 0, os vértices 1 e 2, o vértice 3; o
  `0x28`, a cor, a normal e o vértice 0, os vértices 1 e 2, o vértice 3. A engine usa estes (a normal fica no pacote).
- **(Antes da confirmação)** a engine podia usar os quads sem luz (`0x29` e `0x2D`, confirmados), já que a luz do cenário vem pronta
  do `lit_cache` e não da normal do pacote. Isso pede guardar a normal da face em outro lugar (a lanterna e a sombra
  usam a normal). A outra saída é achar a especificação do `0x2C` (o FILEFRMT.PDF do PsyQ) antes de escrever.

**O que muda (os lugares que só conhecem o triângulo):**

- **No Core:** o `TmdWriter` (juntar os pares de triângulos no mesmo plano, com a aresta comum e a mesma textura e cor;
  a UV do 4º canto tem de bater) e os blocos do fim do TMD (a sombra de canto, a normal suave e a luz assada passam a
  4 cantos no quad).
- **No PS1 (`room_render.c`):**
  - o `lit_cache` montado na entrada da sala (hoje 3 cores por primitiva);
  - o laço rápido;
  - o caminho geral, o corte no plano da câmera e a divisão (o quad vira 2 triângulos nesses casos raros);
  - a lanterna e a neblina por canto;
  - o reflexo;
  - o desenho dos personagens não muda: eles usam o `DrawTrisTex`.
- **O ganho esperado:** o laço rápido (~27% do quadro) faz 1 RTPT + 1 RTPS e 1 primitiva por quad, no lugar de 2 RTPT e
  2 primitivas. Só fica se o gate de sala mostrar o ganho (o K1 da fila).

**O andamento do LC2 (12/11):**

- **Feito:**
  - O `TmdWriter` grava o quad (`TmdWriter.Pares`, a opção `juntarQuads`, desligada por padrão).
  - Os três blocos por canto (AOC1, SMN1 e LUZ1, o mesmo formato) passam de triângulos para primitivas
    (`TmdWriter.BlocoPorPrimitiva`).
- **Falta, no Core:**
  - (feito) Ligado no `WorldBuilder.WriteTmd` pela opção `Quads` do mundo: só junta triângulos do mesmo pedaço e refaz
    o início e o número de primitivas de cada pedaço (`TmdWriter.Faixas`).
- **Falta, no PS1:**
  - O `lit_cache` com 4 cores no quad.
  - O `Tmd_Bind` lendo os blocos com 3 ou 4 cantos por primitiva.
  - O laço rápido e o caminho geral, que dividem o quad em 2 triângulos nos casos raros.

## O LC2 medido (12/11): o quad não ganha com a lanterna

O lado do PS1 foi escrito inteiro e medido no gate de sala na Frente da casa (sala 15):

- **O que foi escrito:**
  - o desenho do quad no laço rápido (uma RTPT e uma RTPS, a média de 4 profundidades e uma primitiva F4/FT4/G4/GT4);
  - a divisão em 2 triângulos para os casos raros (misturado, a lanterna acesa em cima, colado na câmera, a textura
    torta);
  - a luz pronta com 4 cantos;
  - o reflexo, a sala vizinha pela abertura e o caminho sem a luz pronta.
- **O código** ficou guardado em `docs/jogos/LC2_QUAD_PS1_2026-11-12.patch`, para uma nova tentativa.

| Rodada | O pior ponto com a lanterna | Sem a lanterna |
|---|---|---|
| Antes do LC2 | 588 | 353 |
| Sem quad (o laço novo) | 593 | 357 |
| Com quad | 654 | 309 |
| Com quad, a lanterna decidida antes da GTE | 621 | 311 |
| O mesmo, o desenho do quad fora do laço | 634 | 337 |

- **Sem a lanterna:** o cenário ficou até 13% mais barato numa rodada; na outra, o ganho sumiu. Entre rodadas, o mesmo
  ponto varia até 140 linhas.
- **Com a lanterna (como o jogo roda):** sempre pior, de 33 a 66 linhas a mais no pior ponto. A explicação provável é a
  cache de instruções do PS1 (4 KB): o laço rápido já tem ~5 KB, e o código do quad, mais o da lanterna e o dos
  triângulos, passam a disputar a cache.
- **A decisão:** pela regra do plano (só fica se o gate mostrar ganho), o lado do PS1 saiu.
  - O Core fica com o quad desligado por padrão: o `TmdWriter`, a opção `quads` do mundo e o `g_WorldLitCantos`.
  - Com quad, os blocos do fim do arquivo passam a ter 4 cantos em toda primitiva.
- **Uma nova tentativa** teria de pôr os quads de cada pedaço juntos, antes dos triângulos, para o laço não alternar entre
  os dois códigos. Isso fica para depois do LC4 (a lanterna só no que ela toca), que ataca o maior custo medido (~236
  linhas no pior ponto).

## O LC3 (12/11): a GTE trabalhando junto

**O que mudou no laço rápido:**

- **O degradê:** a escolha (as 3 cores do triângulo são iguais?) passou para entre o RTPT e a leitura das flags. O
  `gte_stflg` do SDK tem a barreira de memória: as leituras que vinham depois dele esperavam a GTE terminar (~23 ciclos
  por triângulo).
- **A UV, a CLUT e a página:** passaram a ser escritas na primitiva antes de ler a cor da GTE, enquanto o DPCT (~17
  ciclos) ou o DPCS (~8) roda.
- **A imagem:** não muda, só a ordem das instruções.

**A medida** (o gate de sala, a Frente da casa; a medida de antes deu os mesmos 588/353 em três rodadas):

| Ponto | Antes (com/sem a lanterna) | Depois |
|---|---|---|
| x -0,8, z 7,2 | 588/353 | 582/350 |
| x 2,2, z 7,2 | 548/346 | 543/343 |
| x 5,2, z 7,2 | 517/356 | 528/361 |
| x -3,8, z 7,2 | 526/359 | 504/333 |
| x -6,8, z 7,2 | 503/370 | 496/365 |

A soma dos cinco pontos lentos caiu de 2.682 para 2.653 linhas (~1%), e as falhas de 5 para 4. É pouco, mas não custa
nada. O gate do emulador passou.

**O LC3, segunda parte (12/11): o perfil e a flag da GTE num registrador.**

- **O perfil** (200 amostras do PC pelo depurador, o robô na Frente da casa com a lanterna):

| Onde | Fatia |
|---|---|
| O laço rápido | ~30% |
| O caminho geral (`draw_tri`, `split_tri`, `near_clip`, `emit_gouraud`, a neblina por canto) | ~20% |
| A BIOS (o texto do robô, só na medida) | ~12% |
| As funções da lanterna | ~10% |
| A espera da GPU | ~8% |

- **O trecho quente do laço rápido**, no código de máquina, é o começo de cada triângulo:
  - o teste de costas (3 multiplicações esperando a anterior);
  - a leitura das flags: o `gte_stflg` do SDK grava a flag na pilha e o laço lê de volta (duas idas à RAM por triângulo,
    sem cache de dados).
- **A correção:** a flag direto num registrador (`RR_STFLG`, um `cfc2`), no laço rápido e no `draw_tri`.
- **A medida** (os cinco pontos lentos):
  - o pior ponto de 582/350 para 565/348;
  - a soma de 2.653 para 2.624 linhas;
  - o gate do emulador passou.

## O LC4 (12/11): já existia, e o bloco LC fecha

**O que o LC4 pedia já está no código:** a conta da lanterna só no que o cone alcança.

- **Por pedaço:** a passada prévia (`flash_prepass`) só nos pedaços que o cone toca (`flash_touches`).
- **Por triângulo:** o descarte pela caixa e pelo cone antes da conta por canto (`flash_tri_fora`, `flash_tri_cone`,
  `flash_tri_perto`).
- **Na divisão:** o pedaço escuro (os cantos e o centro sem luz) vai inteiro, sem dividir.

**A medida por eliminação** (`FLASH_ABL=1`, só no build da medida): sem a divisão debaixo do facho, o pior ponto da
Frente da casa vai de 565 para 845 linhas. A divisão não é custo a cortar: sem ela, o triângulo grande aceso vai inteiro
para o degradê, que custa mais.

**Onde o bloco LC fecha** (a Frente da casa, o pior ponto):

- **Antes do bloco:** 588 linhas com a lanterna, 353 sem.
- **Depois:** 565 com a lanterna, 348 sem.
- **A meta** (200 sem a lanterna, 400 com ela) não foi alcançada.

**O porquê:** o perfil mostra o custo espalhado (o laço rápido ~30%, o caminho geral ~20%, a lanterna ~10%, a espera da
GPU ~8%), sem um ponto que corte o resto. Para chegar à meta seria preciso mudar o que se desenha, e não só o jeito de
desenhar; isso é decisão do usuário.

- **Menos triângulos no que a câmera vê.**
- **Outra técnica para o círculo da lanterna no chão.** Hoje ele é feito dividindo os triângulos.
