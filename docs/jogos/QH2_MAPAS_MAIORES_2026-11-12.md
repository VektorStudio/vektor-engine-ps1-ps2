# QH2: os mapas maiores do Hollow (aval do usuário em 12/11/2026)

O pedido aprovado: as salas de fora do Hollow várias vezes maiores, pelo carregamento sem tela (as células por distância,
o item 59), com a neblina escondendo o limite.

## O que vale (a filosofia do jogo, regra 10)

- **O escuro manda:** além de ~9 m tudo some na neblina, e nada de cena clara e aberta. A neblina continua fechando
  perto: a sala cresce, o que se vê de uma vez não.
- **Todo lugar novo se liga ao caso** (a Hannah, os Miller, a fazenda). Os lugares da lore que o espaço maior permite
  mostrar:
  - a baixada do riacho, onde a corrente com pregos pega os carros;
  - o milharal de quase 3 m, fechado;
  - o moinho enferrujado perto do celeiro.
- **O relevo** (a regra 19): pelo menos 1,5 m entre o ponto mais baixo e o mais alto, nenhuma encosta acima de 24 graus.
- **O tempo da história** (60 min nos três atos): o caminho principal não pode ficar muito mais longo. O espaço a mais é
  de exploração em volta do caminho, não de corredor.

## Hoje

| Sala | Tamanho (x × z) | A neblina |
|---|---|---|
| 1, Estrada Condal 9 | 24 × 30 m | de 3 a 7 m |
| 16, Estrada escura | 24 × 30 m | de 3 a 7 m |
| 17, Porteira da fazenda | 24 × 30 m | de 3 a 7 m |
| 2, Milharal | 20 × 28 m | de 3 a 7 m |
| 15, Frente da casa | 20 × 16 m | de 3 a 7 m |
| 9, Quintal | 24 × 22 m | de 3 a 7 m |

- **A estrada já foi esticada** (o R8 de 01/11): três trechos, 90 m no total.
- **O carregamento:** nenhuma sala usa células (`loadRadius` 0). A sala inteira vai num TMD só, na arena de 256 KB.

## As etapas (uma por vez, cada uma com o gate e o commit)

| # | O quê | Prova |
|---|---|---|
| QH2a | A base: a Estrada escura (16) com o dobro de cada lado (48 × 60 m) e as células ligadas (`loadRadius`), sem conteúdo novo, para medir o carregamento por células no Hollow | O gate de sala (as linhas e o `orcamento`), a rota (o FPS da regra 16, a passagem pelas portas) e o gate do emulador (os `STREAMTEST`/`SEAMLESS*`) |
| QH2b | A Estrada Condal 9 (1): o tamanho novo, a baixada do riacho e a corrente | O mesmo e as fotos (regra 20) |
| QH2c | A Porteira da fazenda (17) | O mesmo |
| QH2d | O Milharal (2): o milho fechado em volta do caminho | O mesmo |
| QH2e | A Frente da casa (15) | O mesmo |
| QH2f | O Quintal (9) e o moinho | O mesmo |

Cada etapa atualiza no mesmo commit o `MAPA_DO_JOGO.md` (a regra 8) e a rota do robô, se as portas mudarem de lugar.

## O que destrava

- **O Q2:** a máscara de visibilidade entre células.
- **O Q3:** a neblina que avança quando o CD atrasa.

Os dois voltam quando houver células no Hollow.

## O QH2a medido (12/11): dois limites da engine

A Estrada escura foi alargada para 48 × 30 m (só para os lados: as portas e o caminho no mesmo lugar), com as células de
6 m e o raio de 12 m. O patch do gerador ficou guardado para a volta.

**Os números:**

- **O gate de sala:** o pior ponto deu 501 linhas com a lanterna (305 sem), sem buraco perto da câmera. O desenho cabe.
- **A partida travava** no `CDINDEXTEST`. A pasta `ASSETS\MODELS` passou de 55 para 103 arquivos e de 4 KB, o buffer
  estático do diretório no `CdSearchFile` do SDK (a DT-49). A leitura falhava, mas o tamanho novo ficava valendo, e a
  busca andava pelo lixo até uma entrada de tamanho 0, sem sair. **Corrigido no SDK** (vale para todos os jogos): a falha
  deixa o diretório vazio, a busca devolve "não achou" e para numa entrada de tamanho 0. O masterizador do CD avisa o
  diretório acima de 4 KB.
- **O `STREAMTEST` falhou:** 48 células e só 24 vagas na arena; em 3 momentos uma célula que devia carregar ficou sem
  vaga (o buraco no chão). Com a célula de metade do raio, o número de células no alcance é quase fixo (~23 a 26).
- **O `STACKTEST` falhou:** os dados fixos da sala (as colisões, o terreno, as células, os pedaços) ficam na RAM o jogo
  inteiro, de todas as salas. A sala 16 foi de 5.262 para 9.690 bytes, e a pilha do build de teste caiu para 8 KB livres
  (a folga mínima é 16 KB). As 6 salas de fora alargadas somariam uns 30 KB.

**A decisão:** a sala voltou ao tamanho de antes. As duas etapas de engine vêm antes do QH2a:

| # | O quê | Prova |
|---|---|---|
| QH2m1 | Os dados fixos da sala (as colisões, o terreno, as células, os pedaços, as interações) lidos do CD junto com a sala, na arena dela, no lugar de ficarem todos na RAM o jogo inteiro | O `STACKTEST` com folga, os autotestes da sala (a colisão, o terreno, as portas) e o gate do emulador |
| QH2m2 | As células cabendo nas vagas: o tamanho da vaga pela maior célula de verdade (um objeto comprido não faz uma célula gigante) ou células maiores que a metade do raio, conferido no build (o Core avisa quando o alcance pede mais vagas que a arena dá) | O `STREAMTEST` sem célula sem vaga e o gate de sala |

**Revisto depois (12/11):**

- **A RAM, de novo:** o `STACKTEST` também deu `livre_jogo=241472`. O jogo final (sem os autotestes) tem 241 KB de pilha
  livre e aguenta os ~5 KB a mais por sala grande. Quem fica sem folga é o build de teste: o código dos autotestes soma
  uns 170 KB. Os maiores dados dos dois builds:
  - as 3 arenas de 256 KB (as duas das salas e o buffer das primitivas);
  - os personagens (90 KB);
  - as 5 tabelas da navegação (5 × 24 KB = 120 KB).
- **O terceiro limite: a grade da navegação** (`nav.h`): no máximo 64 × 64 células de 0,5 m, uma sala de até 32 × 32 m.
  A Estrada escura com 48 m de largura não caberia: o Arthur e os inimigos perderiam o caminho nas bordas.

**As etapas, revistas:**

| # | O quê | Prova |
|---|---|---|
| QH2m1 | A RAM do build de teste: os dados fixos das salas grandes cabendo junto com os autotestes (os buffers só dos autotestes na arena ou na área do teste, ou os dados da sala lidos do CD se não bastar); o jogo final já tem folga | O `STACKTEST` com a folga de 16 KB na sala grande |
| QH2m2 | As células cabendo nas vagas da arena | O `STREAMTEST` sem célula sem vaga |
| QH2m3 | A grade da navegação com o lado da célula por sala (0,5 m dentro, maior nas salas grandes de fora), na mesma memória | Os autotestes da navegação (`NAVTEST`, `NAV3TEST`, `NAVFLOORTEST`) numa sala de 48 m e a rota |
