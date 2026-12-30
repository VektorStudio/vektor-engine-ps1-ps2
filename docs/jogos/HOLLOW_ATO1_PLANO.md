# Hollow Creek — Ato 1: o plano dos primeiros 20 minutos (02/11/2026)

Pedido do usuário em 02/11/2026, à noite:

- fazer os assets da primeira cena e desenhar como ela vai ser;
- planejar o cenário, os diálogos e os movimentos;
- construir o rig dos personagens, iterando até ficar bom;
- montar tudo em /loop até ter os primeiros **20 minutos de gameplay**;
- antes de construir, um plano minucioso: do loop de construção e de como funcionam as cenas de gameplay, a partir
  dos planos anteriores.

Esta página é a fonte de verdade do /loop. Cada rodada lê a fila (seção 7), faz o próximo item, prova, commita e
escreve no registro (seção 9).

## 0. O que já havia sido definido (análise dos planos anteriores)

| Fonte | O que define | O que vale aqui |
|---|---|---|
| `VALE_DO_ESPINHO_GDD.txt` (o PDF do usuário) | Outubro de 1997, Iowa. Claire e Arthur investigam a morte de Hannah Meyer. O carro cai na valeta por uma corrente com pregos. Seguem pelo milharal até a casa dos Miller e a porta tranca por fora. Ato 1 (00:00–00:20): a bolsa de Hannah na sala, o pé-de-cabra na despensa, o fusível de 30A, o quadro de fusíveis e a porta de ferro da cozinha que fecha; Otis leva o Arthur | A espinha da história e os puzzles do Ato 1 |
| `VALE_DO_ESPINHO_PLANO.md` (E0–E9, 25/10) | As 14 salas, os itens 1–10, o roteiro dos momentos 01–10 em `eventos.ps1s`, os 3 finais | Tudo continua. O Ato 2 e o 3 não mudam neste trabalho |
| `VALE_DO_ESPINHO_REVISAO_E1.md` (27/10) | Áreas abertas (estrada 24 × 30 m, milharal com trilha serpenteando). O Otis percebe a lanterna. Sem HUD, só a barra ECG | Mapas abertos, nada de corredor reto (pedido de 27/10) |
| `HOLLOW_REFORMA.md` (01/11) | R2 sem pulo. R3 fôlego de 6 s. R5 escuridão. R6 lanterna ligada. R8 estrada 3× mais longa (salas 16 e 17), mas falta a cena do carro. R9 exploração com itens escondidos (pendente). R10 Arthur cinegrafista. R11/R12 sons e texturas (pendentes). R14 animação da Claire (pendente) | R8 (a cena do carro) e R9 (a exploração) são o coração deste plano |
| `HOLLOW_LINGUAGEM_VISUAL.md` + regras 6 e 7 do `CLAUDE.md` | O bloco de estilo do NanoBanana. O fluxo imagem → Hunyuan3D → malha → UV → pintura das vistas → textura. A imagem pensada para o asset 3D (A-pose, sem props) | Todo asset novo passa por aqui |
| Visual aprovado (folhas do lote 1) | **Claire:** cabelo preto chanel, sobretudo bege, jeans, botas verde-oliva. **Arthur:** cinegrafista de barba, camisa xadrez verde e azul, colete bege, a câmera de ombro. O hatch dos jornalistas (1990) | O visual das folhas vale sobre o texto antigo do GDD (Claire loira, Arthur de óculos e sobretudo), porque as folhas são o que o usuário viu por último |

**Salas do Ato 1** (já existem e estão ligadas):

> 1 Estrada Condal 9 → 16 Estrada escura → 17 Porteira → 2 Milharal → 15 Frente da casa → 3 Alpendre e corredor → (4 Sala
> de estar ↔ 6 Despensa) → 7 Cozinha

O banheiro (5) é do Ato 2.

**Como gerar:** salas, objetos e interações são **gerados** por `projects/ValeDoEspinho/ferramentas/gerar_mundo.py`
(dados em `dados_salas.py`). Toda mudança de sala entra nesses .py, nunca à mão no `rooms.json`.

**Situação atual medida:** o Ato 1 se joga em ~4 minutos, porque é linear e só tem um puzzle. A estrada está com
folga 0 no orçamento (500 de 500 linhas). O espaço dos personagens está em 78 de 78 KB. Os itens do Ato 1 são caixas
de 392 bytes. O Arthur só existe na estrada, parado.

## 1. O loop de gameplay (como o jogo funciona minuto a minuto)

### 1.1 O laço principal (de cada área)

```
 EXPLORAR no escuro (lanterna, 4,5 m de luz)
      │  acha
      ▼
 PISTA ou ITEM  ──►  OBSTÁCULO (porta presa, cadeado, trava sem força)
      │                    │ precisa de outro item / informação
      │                    ▼
      │            VOLTAR por um caminho já visto (backtracking curto, ≤ 1 sala)
      ▼                    │
 DESTRAVA a próxima área ◄─┘
      │
      ▼
 TENSÃO (susto, som, silhueta, a casa que tranca)  ──►  RECOMPENSA DE HISTÓRIA (fala, nota, prova da Hannah)
      │
      └──► próxima área
```

**Regras do laço:**

1. **Toda área tem:**
   - 1 objetivo claro, dito pelo Arthur ou pela Claire;
   - 1 a 2 coisas para achar, que precisam da lanterna;
   - 1 momento de tensão.
2. **Nenhum item fica no caminho reto:** fica fora da trilha, num canto, numa valeta, dentro de algo (R9).
3. **Backtracking curto:** o item que abre uma porta está a no máximo 1 sala de distância e num lugar por onde o
   jogador já passou. Assim volta a sala vista, com algo novo para notar.
4. **O Arthur comenta:** a cada achado tem uma fala dele (a dica). Se o jogador ficar 90 s parado sem achar, ele dá a
   dica mais direta.
5. **Escuro de verdade:** sem lanterna não se acha nada; apagar a lanterna só serve para se esconder (no Ato 2).
6. **Sem combate no Ato 1:** a ameaça é sugerida (silhueta, passos, a porta que tranca). A primeira vez que o Otis
   aparece de verdade é na emboscada.

### 1.2 O momento a momento (controles, já no jogo)

- Direcional: tanque.
- Quadrado: correr (2,6 m/s, 6 s de fôlego).
- X: examinar, pegar e falar.
- Círculo: lanterna.
- Start: inventário.
- O ritmo a pé é de 1,4 m/s: os 90 m de estrada levam ~65 s andando. Andar devagar, com a lanterna, é o ritmo do jogo.

### 1.3 O laço do Arthur (o companheiro)

- **Alvo:** o Arthur anda junto. Ele segue a Claire a 1,5–3 m, para quando ela para, olha o que ela olha e entra junto
  na próxima sala.
- **Como funciona na engine:**
  - hoje o NPC só fica parado ou anda solto numa caixa;
  - item **M2** da fila: o NPC com `npcSeguir`, que usa a mesma grade de caminho dos inimigos, sem atacar, parando a
    1,5 m;
  - na troca de sala, ele nasce perto da porta, atrás dela;
  - ele some com a flag 1 (a emboscada).
- **Plano B** (se o M2 estourar o orçamento): um Arthur parado em cada sala, no lugar do roteiro, mostrado pela flag
  certa (`npcFlag`/`npcAteFlag`).
- **As falas:** o X perto dele dá a fala da área (a dica). Os comentários dele também vêm pelo roteiro, nos achados.

## 2. As cenas de gameplay do Ato 1 (o roteiro dos 20 minutos)

**Os tempos:** são do **primeiro jogador** (quem não conhece o mapa). A rota ótima, a do piloto da seção 6, é cerca de
40% disso.

**Itens novos:** os números 11–15, livres no `game_flow`:

| Nº | Item |
|---|---|
| 11 | Chave de roda |
| 12 | Crachá da Hannah |
| 13 | Chave do cadeado |
| 14 | Fita da câmera |
| 15 | (reserva) |

**Flags novas:** de 60 em diante.

| # | Sala | O que acontece | Puzzle / achado | Tensão | Tempo |
|---|---|---|---|---|---|
| A0 | 1 | **Abertura "A valeta":** câmera fixa no hatch tombado na valeta, farol piscando, chuva. Corte para dentro (a câmera no para-brisa): Claire e Arthur sentados, o pneu estoura (som), o tranco (tremer). Corte de fora: as portas abrem e os dois saem (atores andando por `actor` da cena, item M3). As falas da abertura atual, revisadas (a câmera do Arthur molhou; sem sinal no telefone do carro) | — | O estouro, o farol que apaga | 1:10 |
| A1 | 1 | **Estrada Condal 9, tutorial:** a dica dos botões (já existe). Objetivo do Arthur: "A gente precisa de ajuda. Vamos ver o carro da garota que acharam aqui perto." | Examinar: a corrente com pregos na curva (fala), o porta-malas do hatch (o estepe rasgado, "sem chance"), o telefone do carro (mudo) | O som de algo no mato (susto de som), um corvo | 2:30 |
| A2 | 16 | **Estrada escura, o carro da Hannah:** o carro dela na valeta, porta aberta, cheio de lama | **Achado 1:** o crachá da universidade no banco (item 12, prova; fala da Claire). **Achado 2:** o porta-malas aberto, com a **chave de roda** (item 11). **Achado 3:** marcas de arrasto na lama indo para o milharal (fala do Arthur) | O farol do carro dela acende sozinho por 1 s (mau contato) e apaga | 3:00 |
| A3 | 17 | **A porteira:** a porteira da fazenda fechada por corrente e **cadeado**. A caixa de correio dos Miller torta no mourão | **Puzzle 1:** a caixa de correio emperrada de ferrugem. Com a chave de roda (11), a tampa abre: dentro, cartas velhas e a **chave do cadeado** (13). Sem ela: "Emperrada. Preciso de algo para fazer alavanca." O Arthur lembra do porta-malas da Hannah (a dica após 90 s). **Com a chave:** a corrente cai e a porteira gira (`girar`) | O relâmpago mostra a placa MILLER furada de tiros | 3:00 |
| A4 | 2 | **O milharal:** a trilha serpenteia; uma trilha falsa termina num beco | **Achado 4:** no beco, um pedaço da **jaqueta colegial** bordô presa no milho (prova; a Claire reconhece pela foto do crachá). **Clareira:** o espantalho (já existe). **A silhueta no relâmpago** (já existe, flags 14/19) | A silhueta; o milho que balança atrás dela (som); o espantalho que **não está mais lá** na volta (esconder) | 3:30 |
| A5 | 15 | **A frente da casa:** a luz amarela do alpendre, o moinho rangendo, a casa | **Achado 5:** o sedã do Otis com o capô quente ("alguém dirigiu há pouco"). A porta da frente entreaberta. O Arthur liga a câmera ("isso vai para o noticiário") | O rangido do moinho; uma janela do 2º andar que acende e apaga | 1:45 |
| A6 | 3 | **O alpendre e o corredor:** entram. A porta bate e tranca por fora (já existe) | **Achado 6:** o quadro de fusíveis pregado com tábuas (já existe). **Achado 7:** pegadas de bota 46 de lama e sangue no chão (textura) até a cozinha | A tranca; os passos no andar de cima | 1:15 |
| A7 | 4 | **A sala de estar:** a bolsa de Hannah e a Nota #01 na lareira (já existem) | **Achado 8:** o **fusível de 30A** (item 2), escondido no **pote de vidro na prateleira**, não mais solto. **Achado 9:** a TV de tubo, que acende com chiado no trovão (o Arthur: "a energia vem e vai") | A TV que acende sozinha | 2:30 |
| A8 | 6 | **A despensa:** escura e estreita | **Achado 10:** o **pé-de-cabra** (item 1) atrás de sacos de ração, e não à vista. **Achado 11:** potes com coisas que não se deve olhar (fala) | A respiração (já existe); uma lâmpada que estoura | 1:45 |
| A9 | 3 | **O quadro:** pé-de-cabra + fusível → a trava destrava (já existe) | Puzzle 2 (já existe) | A faísca, o zumbido | 0:45 |
| A10 | 7 | **A cozinha, a emboscada:** o Arthur acha a porta do quintal. A porta de ferro corre entre os dois. **Nova:** em vez de só tela preta, a cena (M3) mostra a silhueta do Otis atrás do Arthur no clarão, o corte para preto e os sons (já existem). A câmera do Arthur cai no chão e fica (item 14, fita da câmera, a gancho do Ato 2) | Pegar a câmera caída | O grito; os óculos que quebram | 1:30 |
| | | **Total do primeiro jogador** | 11 achados, 2 puzzles, 1 cena, 10 momentos de tensão | | **~22:30** |

**A fala das provas (o fio de jornalismo):** cada prova da Hannah (crachá, jaqueta, bolsa) tem uma fala que liga ao
caso. Na Nota #01 a Claire liga a corrente com pregos ao dono da casa. É o que dá sentido à exploração.

## 3. O desenho de cada cena (layout)

Cada sala ganha um **mapa visto de cima** (`docs/jogos/ato1_mapas/<sala>.png`, desenhado por script a partir de
`dados_salas.py`), com:

- o caminho principal (linha cheia) e os achados (círculos numerados com o número da tabela);
- a posição do Arthur, os gatilhos e a câmera;
- o que é colisão (cinza) e o campo escuro.

Também uma **folha de storyboard** com 8 quadros do NanoBanana (regra 6, só conceito, fora do disco): A0 dentro do carro,
A0 de fora, A2 o carro da Hannah, A3 a porteira, A4 o beco com a jaqueta, A5 a casa, A7 a TV, A10 a silhueta atrás do
Arthur. Servem para enquadrar as câmeras e a luz.

### 3.1 As áreas de gameplay (até onde a Claire anda em cada pedaço)

O pedido do usuário em 02/11: delimitar dentro de cada cenário as áreas e os tamanhos por onde o jogador guia a
personagem.

**Onde fica:** a fonte é `projects/ValeDoEspinho/ferramentas/ato1_zonas.py`. Os desenhos saem de
`ferramentas/mapas_ato1.py` para `docs/jogos/ato1_mapas/` (um PNG por sala e a folha `ato1_mapas.png`).

**Cores do desenho:**

| Cor | O que é |
|---|---|
| Moldura branca grossa | A área jogável |
| Amarelo | A trilha |
| Azul | Exploração opcional |
| Laranja | Achado |
| Vermelho | Tensão |
| Cinza | O que bate (como a colisão do jogo: sólido, ou automático na altura do corpo) |
| Linha amarela | O caminho da rota |
| Triângulo verde | O Arthur |

**O que segura o jogador** na borda da área jogável:

- **fora:** o campo escuro sem textura, que a neblina engole, mais o milho em pé (sólido) e as cercas falhadas (passa-se
  pelos buracos);
- **dentro de casa:** as paredes.

**A sala, a área jogável e as zonas** (x para o leste, z para o norte, em metros; o centro da sala é 0, 0):

**Sala 1, Estrada Condal 9:** sala 24 × 30 m; área jogável 23 × 29 m (667 m²).

| Tipo | Zona | Tamanho | Onde |
|---|---|---|---|
| Trilha | Asfalto | 6 × 29 | x -3 a 3 |
| Achado | Corrente e cavalete | 5,6 × 3,2 | z -10,2 a -7 |
| Achado | Hatch na valeta | 4,8 × 6 | x 1,4 a 6,2; z -0,4 a 5,6 |
| Explorar | Campo oeste | 7,2 × 29 | — |
| Explorar | Campo leste | 7,2 × 29 | — |
| Tensão | Barulho no mato | 4 × 4 | — |

**Sala 16, Estrada escura:** sala 24 × 30 m; área jogável 23 × 29 m.

| Tipo | Zona | Tamanho | Onde |
|---|---|---|---|
| Trilha | Asfalto | 6 × 29 | — |
| Achado | Carro da Hannah | 6,2 × 7 | x -10,6 a -4,4 (pelo buraco da cerca oeste, z -4 a 8) |
| Explorar | Marcas de arrasto | 6,5 × 6,9 | — |
| Explorar | Campo leste | 7,2 × 29 | — |
| Tensão | Farol que acende | 4,6 × 2,2 | — |

**Sala 17, Porteira:** sala 24 × 30 m; área jogável 23 × 29 m. A porteira fecha a passagem até ter a chave do
cadeado.

| Tipo | Zona | Tamanho | Onde |
|---|---|---|---|
| Trilha | Asfalto | 6 × 27,1 | — |
| Limite | Porteira trancada | 6 × 1,9 | — |
| Achado | Caixa de correio | 1,8 × 1,8 | — |
| Explorar | Muro e placa MILLER | 7,2 × 10,5 | — |
| Explorar | Campo leste | 7,2 × 24,5 | — |
| Tensão | Placa no relâmpago | 3 × 3 | — |

**Sala 2, Milharal:** sala 20 × 28 m; área jogável 19 × 27 m (513 m²).

| Tipo | Zona | Tamanho | Onde |
|---|---|---|---|
| Trilha | Trilha | 4 × 27 | — |
| Explorar | Clareira do espantalho | 6 × 5 | — |
| Achado | Beco oeste (trilha falsa) | 4 × 3 | — |
| Explorar | Campo leste | 7,5 × 16 | — |
| Tensão | Silhueta | 4 × 3 | — |

**Sala 15, Frente da casa:** sala 20 × 16 m; área jogável 17,2 × 15,4 m (265 m²).

| Tipo | Zona | Tamanho | Onde |
|---|---|---|---|
| Trilha | Terreiro | 6 × 15,4 | — |
| Achado | Varanda e porta | 3,2 × 1,4 | — |
| Achado | Carrinho com lona | 3 × 2,8 | — |
| Explorar | Pasto oeste | 5,6 × 15,4 | — |
| Tensão | Janela do 2º andar | 6 × 3,8 | — |

**Sala 3, Alpendre e corredor:** sala 3,2 × 11 m; área jogável 2,8 × 10,6 m.

| Tipo | Zona | Tamanho | Onde |
|---|---|---|---|
| Trilha | Corredor | 1,6 × 10,6 | — |
| Achado | Quadro de fusíveis | 0,9 × 1,2 | — |
| Achado | Pegadas | 1 × 6 | — |
| Tensão | A porta que tranca | 1,6 × 1,1 | — |

**Sala 4, Sala de estar:** sala 6,5 × 4,2 m; área jogável 6,1 × 3,8 m.

| Tipo | Zona | Tamanho | Onde |
|---|---|---|---|
| Trilha | Passagem | 4,05 × 1,2 | — |
| Achado | Sofá e bolsa | 2,4 × 1,3 | — |
| Achado | Lareira | 1,05 × 1,4 | — |
| Achado | Cristaleira com o fusível | 0,85 × 0,9 | — |
| Tensão | TV | 1,2 × 0,7 | — |

**Sala 6, Despensa:** sala 5,4 × 3,4 m; área jogável 5 × 3 m.

| Tipo | Zona | Tamanho | Onde |
|---|---|---|---|
| Trilha | Meio | 2 × 2,5 | — |
| Achado | Sacos de ração (o pé-de-cabra atrás) | 0,9 × 1,1 | — |
| Explorar | Freezer | 1,5 × 1,1 | — |
| Tensão | Lâmpada | 1,2 × 0,8 | — |

**Sala 7, Cozinha:** sala 6,2 × 6 m; área jogável 5,8 × 5,6 m.

| Tipo | Zona | Tamanho | Onde |
|---|---|---|---|
| Trilha | Entrada | 1,6 × 2,2 | — |
| Explorar | Ilha | 2 × 1,2 | — |
| Tensão | Porta do quintal | 1,6 × 1,6 | — |
| Achado | Câmera do Arthur | 1,2 × 1 | — |

**As regras das áreas:**

- **A trilha** é por onde o jogo leva sem querer: o asfalto, a trilha do milho, o terreiro, o corredor. Não tem item
  obrigatório.
- **Os achados obrigatórios** ficam a 3–8 m da trilha nas áreas de fora e fora do caminho reto dentro de casa.
- **As zonas de exploração opcional** têm só sustos e falas, para a área aberta não ficar vazia. Nada que trave o jogo
  fica nelas.
- **As zonas de tensão** são gatilhos: entrar dispara o susto uma vez (pela flag).
- **Ao montar cada sala (S1–S3):** o robô de QA confere que toda a área jogável é alcançável e que cada achado tem
  lugar para ficar de frente. O desenho é refeito do jogo gerado, para conferir.

**Regras de layout (já pedidas antes):**

- áreas abertas com cerca, mato e campo escuro na neblina, nada de corredor reto;
- o item fora da trilha principal, a 3–8 m dela;
- a lanterna (4,5 m) mostra o item só de perto: o achado é uma recompensa por explorar.

## 4. Os assets do Ato 1 (o que construir, pelo fluxo das regras 6 e 7)

**Prioridade:**

- **P1:** sem ele a cena não existe.
- **P2:** troca uma caixa por um modelo.
- **P3:** acabamento.

**Orçamento de triângulos:** o da linguagem visual.

| Asset | Sala | Prioridade | Triângulos | Observação |
|---|---|---|---|---|
| Claire (jogador) | todas | P1 | ≤ 640 | Hunyuan3D, já pintada; falta rig e PS1. Não pode passar dos 42 KB do PERS00 atual |
| Arthur (NPC) | 1–7 | P1 | ≤ 420 | A-pose aprovada pelo contorno; o fluxo todo |
| Câmera de ombro do Arthur | 1–7 | P1 | ≤ 80 | Peça rígida presa na mão/ombro direito do Arthur (o `glb_para_ps1` aceita a peça presa num osso). Também é o item 14 caído na cozinha |
| Hatch dos jornalistas (batido) | 1 | P1 | ≤ 220 | Hoje é um carro da biblioteca; o da folha `veiculos/hatch_jornalistas.png` |
| Carro da Hannah (sedã pequeno) | 16 | P2 | ≤ 220 | Porta e porta-malas abertos |
| Corrente com pregos | 1 | P2 | ≤ 60 | |
| Caixa de correio no mourão | 17 | P1 | ≤ 60 | Puzzle 1; aberta e fechada (2 objetos, `esconder`/`mostrar`) |
| Cadeado e corrente da porteira | 17 | P1 | ≤ 40 | Some ao abrir |
| Placa MILLER | 17 | P3 | ≤ 20 | |
| Pedaço da jaqueta colegial | 2 | P2 | ≤ 30 | |
| Sedã do Otis | 15 | P2 | ≤ 220 | Folha `veiculos/seda_otis.png` |
| Pote de vidro (fusível) | 4 | P2 | ≤ 40 | |
| TV de tubo | 4 | P2 | ≤ 80 | A tela acende (textura de chiado, `mostrar`) |
| Fusível de 30A | 4 | P2 | ≤ 20 | Hoje é uma caixa |
| Pé-de-cabra | 6 | P2 | ≤ 34 | Hoje é uma caixa |
| Sacos de ração | 6 | P3 | ≤ 60 | Escondem o pé-de-cabra |
| Quadro de fusíveis + tábuas | 3 | P2 | ≤ 80 | Hoje são caixas com textura |
| Chave de roda, crachá, chave do cadeado | — | P2 | ≤ 20 cada | No chão / na mão; ícones do inventário |

**O que não muda:** o terreno, o milharal, a cerca, os postes e os mosquitos feitos pelos agy (o usuário liberou mexer
nas salas de fora, mas trocar o que funciona não é o objetivo); a casa dos Miller (266 tri, já aprovada no jogo); o Otis
(fora do Ato 1, só a silhueta).

## 5. O loop de construção (como cada rodada trabalha)

### 5.1 A rodada

1. Ler a seção 7 e achar o 1º item não feito cujas dependências estão feitas.
2. Fazer o item pelo procedimento do tipo dele (5.2 a 5.5).
3. **Provar:**
   - fotos para os assets;
   - gate rápido de sala (`verify.py sala`) para medir;
   - G7 (`verify.py emulator --project ValeDoEspinho`) antes do commit.
4. **Commit:**
   - só os arquivos do item, com a mensagem `Hollow (Ato 1/<item>): ...`;
   - os arquivos do usuário ficam fora;
   - as imagens de `biblioteca_conceitos` não entram.
5. Escrever no registro (seção 9): o que foi feito, os números medidos e o que foi adaptado.
6. **Se falhar 3 vezes no mesmo critério:**
   - registrar como pendente (com o motivo) em `docs/DIVIDAS_TECNICAS.md`;
   - seguir para o próximo item;
   - nunca simular sucesso.
7. **A cada 3 itens:** a rota inteira do piloto (seção 6), para ver que o Ato 1 continua jogável de ponta a ponta.

### 5.2 O asset 3D (personagem ou objeto) — 8 etapas com critério de aceite

| Etapa | Ferramenta | Critério de aceite (medido) | Se falhar |
|---|---|---|---|
| 1. Imagem de origem | NanoBanana (agy, conta1..7 em rodízio), bloco de estilo + "overrides the scene parts" + a regra 7 | Uma figura, fundo branco (≥ 60% dos pixels brancos na borda), nada segurado. Personagem: o vão entre braço e tronco aparece na linha da cintura (2 vãos brancos) | Novo pedido com a falha dita e a imagem boa anterior como referência (até 3) |
| 2. Forma | Hunyuan3D 2.1 no ComfyUI (semente 12345, 30 passos, octree 256) | 1 ilha principal ≥ 95% das faces; o contorno de frente contra a imagem com IoU ≥ 0,85 | Outra semente (até 3) |
| 3. Malha | `reduzir_blender.py` (Remesh 6 mm + Decimate simétrico) | 0 bordas abertas, 0 arestas não-manifold, o alvo de triângulos ±5% | Mudar o voxel (4 / 8 mm) |
| 4. UV e vistas-guia | `UnwrapMesh` + `PSXVistasGuia` (corpo; cabeça para personagem) | A grade 2×2 sem fundo cortado | — |
| 5. Pintura | NanoBanana sobre a grade (as 3 referências) | IoU ≥ 0,85 em cada quadro e maior que o do espelho; as cores médias da roupa iguais entre as vistas (ΔE ≤ 12) | Novo pedido da vista torta |
| 6. Projeção | `PSXProjetarVistas` (512 para conferir) | Fotos em 4 vistas sem fiapo, sem cor de fundo, sem faixa de outra parte (a faixa do pescoço de 02/11 é o exemplo) | Recolorir a área na grade (como no pescoço) ou pedir de novo |
| 7. Rig (personagem) | `rig_ps1.py` (5.3) | Os critérios da 5.3 | Iterar (5.3) |
| 8. PS1 | `tools/glb_para_ps1.py` (personagem) / conversor de objeto | A textura 128 com paleta lida de volta; o tamanho em KB dentro do orçamento; a foto no emulador | Menos triângulos ou textura 4 bits |

As fotos de cada etapa vão para `biblioteca_conceitos/hollow/assets/<nome>/` (fora do git). A foto final vai no
relatório.

### 5.3 O rig dos personagens (iterado até ficar bom)

**O limite (pedido do usuário em 02/11):** a animação tem de caber no PS1. Não se busca realismo: o critério é a
silhueta limpa nas poses (sem espinho nem buraco grande à vista a 320×240) e o peso no espaço dos personagens. As
aberturas medidas servem para escolher a melhor rodada, não para exigir uma costura perfeita.

**O alvo:** o esqueleto da engine, de 11 peças rígidas (Quadril, Tronco, Cabeça, Braço/Antebraço E/D com a mão,
Coxa/Canela E/D com o pé). Cada triângulo pertence a uma peça, como nos jogos de PS1 da época.

**O `tools/asset3d/rig_ps1.py`** (Blender, novo) faz, a partir da malha em A-pose:

1. **Marcos medidos na malha:**
   - topo da cabeça;
   - pescoço: a seção mais estreita entre o ombro e o queixo;
   - axila: onde o braço se separa do tronco, na fatia horizontal;
   - ombro, cotovelo e punho: pela linha do braço e pelo estreitamento do punho;
   - virilha: o ponto mais alto do vão entre as pernas;
   - joelho e tornozelo: pela proporção e pelo estreitamento.
2. **Ossos** com os nomes que o `glb_para_ps1.py` já conhece (hips, spine, neck, head, upperarm_l, lowerarm_l, hand_l,
   thigh_l, calf_l, foot_l e os do lado direito).
3. **Corte rígido:** cada triângulo vai para a peça do lado certo do plano da junta (o plano perpendicular ao osso,
   passando pela junta). Depois, a **limpeza:** uma ilha pequena de uma peça dentro de outra vai para a vizinha que
   mais encosta nela.
4. **Exporta o .glb com pele** (pesos 1,0), que o `glb_para_ps1.py` já sabe ler.

**A conferência de cada rodada (números, não olho):**

| Medida | Como mede | Aceita |
|---|---|---|
| Peças inteiras | Ilhas por peça | 1 por peça (no máximo 2 na cabeça: o cabelo) |
| Corte na junta | A distância da borda da peça ao plano da junta | ≤ 3 cm em 95% da borda |
| Simetria | A contagem de triângulos esquerda × direita | ≤ 10% de diferença |
| Abertura nas juntas em pose | As poses dos clipes da engine (andar quadro 8 e 24, correr, mirar, parado) aplicadas rígidas no Blender: o maior vão entre a borda da peça filha e a da mãe | ≤ 2,5 cm no andar; ≤ 4 cm no correr/mirar |
| Atravessar | A peça filha entrando na mãe | ≤ 3 cm |
| Foto | Uma folha com as 5 poses, de frente e de lado | Sem buraco visível a 320×240 |

**Iterar:** se uma medida falhar, o script ajusta e roda de novo, até 8 rodadas:

- a junta sobe ou desce em passos de 1 cm, dentro de ±6 cm do marco;
- o plano de corte gira até 15°;
- no último recurso, uma **tampa** de 6–10 triângulos fecha a junta por dentro (ombro, cotovelo, joelho), como faziam
  os jogos de PS1.

Fica a melhor rodada, com as medidas no registro. Depois vem o `glb_para_ps1.py`, a textura do corpo em 128 e o rosto
em 128 à parte (o material "rosto": a grade da cabeça vista de frente). O gate `CHARTEST` e a foto no emulador fecham.

**Orçamento do espaço dos personagens:** a Claire nova não pode passar dos 42 KB do PERS00. Se passar, há três saídas,
nesta ordem:

1. menos triângulos;
2. o clipe "pular" fora (o pulo foi tirado, R2);
3. textura do corpo em 4 bits.

### 5.4 A sala (cenário)

1. **Planejar:** o mapa de cima da seção 3, com o objeto, o lugar, a colisão e o gatilho.
2. **Montar:** os objetos novos em `dados_salas.py` e as interações e o roteiro em `eventos.ps1s` e no
   `traducao_en.json`.
3. **Gerar:** `gerar_mundo.py`.
4. **Medir:** `verify.py sala --sala N`. O pior ponto tem de ficar ≤ 500 linhas, com e sem a lanterna. Se passar, nesta
   ordem: tirar decoração longe da trilha, juntar objetos, menos triângulos, a "textura até" mais perto.
5. **Robô:** sem falha de atravessar, com as interações alcançáveis.

### 5.5 O roteiro (diálogos e eventos)

- Os textos sem acento (a fonte da BIOS), até 3 linhas de ~32 letras e o nome antes da fala.
- Cada evento novo tem a volta do save: o `quando entrar_sala` refaz o que foi escondido ou girado, pela flag.
- O inglês no `traducao_en.json`.
- A conferência: a rota do piloto passa pelo evento e o `TTY` mostra a flag ligada.

## 6. Como provar os 20 minutos

1. **Piloto da rota** (item M4, novo na engine): um build de teste (`-DPS1_SELFTEST_ROTA`) em que o jogo dirige a
   Claire por uma lista de pontos e ações do Ato 1 (andar até, examinar, pegar, passar a porta). Ele usa a posição real
   dela a cada quadro, como o robô de QA, e anda no passo normal (sem correr). O TTY escreve:
   - `ROTA <passo> <sala> <quadro>` em cada ação;
   - `ROTA FIM` quando a flag 1 (a emboscada) liga.

   **Aceita se:**
   - chega ao `ROTA FIM` sem travar;
   - as 11 flags dos achados estão ligadas;
   - nenhum quadro passa do orçamento;
   - o tempo da rota ótima (andando, lendo cada caixa de texto por 4 s, as cenas inteiras) é **≥ 8 min**.

   Com a rota ótima em 8 min, o jogador que não conhece o mapa leva 2 a 3 vezes isso. Esta é a mesma conta da tabela
   da seção 2, e **é uma estimativa:** o tempo de verdade só o usuário mede jogando.
2. **A fita:** a rodada do piloto grava a fita (o build de gravação) em `fitas/partida_ato1.fita`, e o gate `partida`
   repete e confere o mesmo estado.
3. **A tabela de tempos** da seção 2 é recalculada com os números medidos e vai no relatório.

## 7. A fila (ordem do /loop)

| # | Item | Depende de | Feito quando |
|---|---|---|---|
| F0 | Levar o fluxo do scratchpad para o repositório: `tools/asset3d/` com o condutor do ComfyUI, `reduzir_blender.py`, `fotos_glb.py`, `conferir_contorno.py`, o nó `comfyui_psx_projecao` (cópia de referência e o jeito de instalar) e a prova de ida e volta da projeção; o LEIAME | — | A prova da projeção APROVADO; `verify.py pytools` ok |
| F1 | Os mapas de cima das 9 salas (o desenho da seção 3) e o storyboard de 8 quadros | — | As imagens existem e batem com `dados_salas.py` |
| C1 | `rig_ps1.py` + a Claire do Hunyuan3D no PS1 (~620 tri), iterando o rig (5.3) | F0 | As medidas da 5.3; o `CHARTEST`; o tamanho ≤ 42 KB; a foto no emulador; G7 |
| C2 | O Arthur: forma, malha (~400), pintura do corpo e da cabeça, rig, PS1 (base_pessoa) | C1 | O mesmo da C1, com o tamanho ≤ 16 KB + o que a Claire liberar |
| C3 | A câmera de ombro (asset preso na mão do Arthur) | C2 | A foto do Arthur com a câmera; os triângulos |
| M1 | Engine: o NPC por flag (`npcFlag` / `npcAteFlag`) | — | Autoteste novo `NPCFLAGTEST`; G7 |
| M2 | Engine: o NPC que segue (`npcSeguir`) e nasce atrás do jogador na troca de sala | M1 | Autoteste `NPCSEGUETEST` (segue a 1,5–3 m, contorna a caixa, troca de sala junto); o custo no robô; G7 |
| S1 | As salas 1/16/17: a abertura nova (A0), a chave de roda e o crachá no carro da Hannah, a caixa de correio, o cadeado e a porteira (A1–A3), com o Arthur e as falas | C2, M1 | Gate de sala ≤ 500; o roteiro testado; G7 |
| S2 | As salas 2/15: a trilha falsa com a jaqueta, o espantalho que some, o sedã quente, a janela (A4–A5) | S1 | Idem |
| S3 | As salas 3/4/6/7: o fusível no pote, a TV, o pé-de-cabra atrás dos sacos, a câmera caída, a emboscada com a silhueta (A6–A10) | S2 | Idem |
| O1 | Os objetos P1/P2 da seção 4, pelo fluxo 5.2 (um por rodada, os da sala da vez primeiro) | F0 | O critério 5.2 + o gate da sala |
| M3 | A abertura com os atores andando (`actor` da cena) | C1, C2 | `CUTSCENETEST`; a foto |
| M4 | O piloto da rota (seção 6) | S3 | A rota inteira com `ROTA FIM` e o tempo medido |
| P1 | Sons novos dos eventos novos (a caixa de correio, o cadeado, a TV, a lâmpada, o farol), pela IA local | S3 | `SOUNDTEST`; a Sound RAM no orçamento |
| R1 | O relatório (fotos de cada asset, mapas, tempos medidos, o que ficou pendente) | todos | — |

## 8. Riscos conhecidos

- **O espaço dos personagens está em 78 de 78 KB.** O Arthur nas salas da casa soma memória. Medir antes de cada
  personagem e cortar clipes que o Ato 1 não usa.
- **A estrada está com folga 0 nas linhas.** O hatch e a Claire novos não podem custar mais que os de hoje: medir com o
  gate de sala, trocando sem somar.
- **O ROCm não repete a mesma forma:** sempre salvar o .glb da forma aprovada e carregar dele.
- **O NanoBanana pode desenhar outra coisa:** medir o contorno e pedir de novo, com no máximo 3 rodadas por vista.
- **O piloto pode travar numa quina:** os pontos da rota ficam a 0,5 m das caixas, e cada quina travada vira um ponto
  intermediário. Se for colisão errada, é bug de sala (corrigir lá, não no piloto).
- **20 minutos é estimativa:** a medida real é a rota ótima ≥ 8 min. O tempo de quem joga pela primeira vez, só o usuário
  confirma.

## 9. Registro

(cada rodada escreve aqui)

### 02/11 — preparação

- A Claire do Hunyuan3D com o pescoço corrigido (a grade da cabeça sem o V da camisa). As versões de 600 e 800
  triângulos foram reduzidas e texturizadas para comparar. A de 600 perdeu forma na cabeça; a de 800 ficou próxima da
  de 1500.
- O Arthur em A-pose pelo NanoBanana (conta6), depois de uma 1ª imagem com os braços colados (conta5, refeita):
  `biblioteca_conceitos/hollow/personagens/arthur_apose_frente.png`.
- Este plano.

### 02/11 — C1 e C2: a Claire e o Arthur do TRELLIS.2 no jogo

- O TRELLIS.2 roda na placa: o nó `comfyui_psx_projecao` divide as multiplicações grandes, o que contorna o bug do ROCm.
  O usuário aprovou a **Claire em 1024** e o **Arthur em 512**.
- **Rig:** o `rig_iterar.py` rodou 4 vezes em cada um. A Claire ficou com 620 triângulos e nota 145; o Arthur, com 436 e
  nota 56. Os do Hunyuan tinham 371,7 e 348,3. As folhas de poses estão limpas.
- **O orçamento (5.3), em quatro gates:**
  1. Com 800 no assado (1.026 e 1.014 depois do rig), a RAM do build de teste estourou em 4.316 bytes.
  2. Com 1.026 e 621, ficaram 35 pontos lentos no robô e a pilha sem folga.
  3. Com 680 e 436: o sobretudo escondia o vão das pernas e o quadril da Claire caía na barra (a coxa e a canela com
     35 cm cada), e o IKPESTEST reprovava. O `rig_ps1.py` ganhou a opção `virilha` (`--virilha 0.46`).
  4. Com 620 e 436 e o "pular" fora da Claire (a 2ª saída da 5.3), o espaço dos personagens voltou a 90 KB.
- **O gate final** (`verify.py game emulator material origem`): game, material e origem passam. No emulator, o CHARTEST
  (620 triângulos e 7 clipes), o IKPESTEST e o STACKTEST passam. Seguem falhando o ITEMTEST (o item da sala 6 não some),
  o ROBOTEST (a sala 3 com 526 linhas e o ponto de partida dentro de uma caixa na sala 4). As três falhas são iguais às
  da base, medida no mesmo estado com os personagens antigos. São da montagem do Ato 1 ainda não commitada, e não dos
  personagens.
- **No jogo:** `ferramentas/claire_trellis.ps1char.json` e `arthur_trellis.ps1char.json` passam na frente na lista do
  `personagens.py`. As texturas são `tex_kcla` e `tex_kart`. Os personagens do Hunyuan saíram do disco.
- **Falta:** a câmera de ombro do Arthur (C3), a textura do rosto à parte (se a cor do rosto não bastar no emulador) e a
  foto dos dois no emulador.

### 03/11 — Passo 1 da sequência: as 3 falhas do gate da montagem

- **ITEMTEST (a sala 6, o pé-de-cabra):** o item some certo; o teste é que não via. Atrás dos sacos, colado na parede, a
  esfera do pé-de-cabra toca a vista e nenhuma face chega à tela, então ele não entrava nem nos desenhados nem nos
  recortados. O teste conta também as entidades que chegaram ao desenho (o contador do LOD) antes e depois de pegar.
- **A partida na sala 4:** o Otis nascia dentro da cristaleira nova (a do fusível). Foi para (2,05; -1,75), ao lado
  dela, ainda no canto da goteira (`gerar_mundo.py`, a lista `OTIS`).
- **A sala 3 com 526 linhas:** o ponto do canto ao lado da porta da frente fica embaixo da câmera fixa. A Claire enche a
  tela, os triângulos dela são divididos e a CPU dos personagens chega a 312 linhas (o cenário, 215). O robô agora
  mostra a parte do cenário e a dos personagens em cada ponto (`cenario=` e `pers=`). O canto ganhou o "Banco do
  corredor" (`dados_salas.py`, a sala c1), e ninguém fica embaixo da câmera. O par Otis e Arthur não era a causa: o
  Arthur fica até a flag 1 e o Otis nasce com ela.
- **O gate:** game, emulator, material e origem passam no Hollow (o ROBOTEST com o pior quadro em 483 de 500, o
  STACKTEST com 16.792 bytes de folga, o NPCSEGUETEST e o ITEMTEST com 6 itens em 5 salas). Commit `df076071`.

### 03/11 — Passo 2: M1 e M2 (o NPC por flag e o que acompanha)

- O código veio no passo 1 (`npc.c`: a flag que mostra no `pad[0]`, a que tira no `pad[1]` e o seguir pela grade da
  sala, no bit 7 do timbre; o `WorldRoomsCodegen.cs` grava os três a partir do perfil do personagem).
- **NPCFLAGTEST (novo):** sem a flag que mostra, o NPC fica fora; com ela, aparece.
- **NPCSEGUETEST:** segue a 1,6 m quando o jogador se afasta 5 m, para quando ele está perto, sai e volta pela flag
  que tira e, na troca de sala, nasce a 1 m do jogador (1.023 unidades na sala 1 do Hollow). Contornar uma caixa não tem
  prova própria: é a mesma grade de caminho dos inimigos (`Nav_DirectionTo`) e a colisão do COLLISIONTEST.
- **A pilha do build de teste:** o teste novo tirou a folga (24.800 livres, 776 bytes a menos que o pedido). O
  SCREENFXTEST passou a usar os 8 KB comuns dos autotestes (`g_SelfTestReadback`) no lugar de 7 KB só dele, e a
  folga foi a 22.904 bytes além da sonda.
- **O gate:** game e emulator passam no Hollow (o ROBOTEST em 483 de 500). Commit `747e6ad7`.

### 03/11 — Passo 3: C3, a câmera de ombro do Arthur

- **A imagem:** o NanoBanana (contas 2 e 5, com o contexto e o bloco de estilo) fez duas câmeras de TV de 1997, sem
  marca e sem alça, sozinhas em 3/4 (`assets_origem/objetos/camera_ombro_a.png` e `_b.png`). Ficou a "a".
- **A forma:** o TRELLIS.2 em 512 (70 s, 12,5 GB de pico); o ComfyUI foi fechado antes do Blender e do gate (uma coisa
  pesada por vez, depois do travamento do PC).
- **A malha do PS1:** refeita por voxels, só a ilha grande e reduzida a 70 triângulos de cor chapada (a cor da alta
  por face, como a arma da Claire), com 55 cm (`ferramentas/camera_ombro.json`). O `personagens.arthur()` a prende no
  AntebraçoD, pela alça, na mão direita. O Arthur fica com 506 triângulos (o 5.3 pedia até 420 só para o corpo).
- **A foto:** o `avaliar_ps1char.py` passou a pintar a cor de cada triângulo sem textura (antes, cinza).
- **O gate:** game, emulator, material e origem passam (o CHARLOAD com 60 KB fixos de 92, o ROBOTEST em 474 de 500, o
  STACKTEST com 20.824 bytes de folga).
- **Visto na foto:** no "andar", o Arthur ergue os braços para a frente (o clipe da `base_pessoa.json`), e a câmera
  sobe junto; já era assim antes da câmera (fica para o R14 ou para o acabamento, passo 11).
- Commit `27965ff5`.

### 03/11 — Passo 4: S1, as salas 1, 16 e 17

- **O que já estava pronto** (o /loop de 02/11): os itens 11 a 13 e as falas da sala 16 (o crachá, a chave de roda, as
  marcas de arrasto, o raio no carro da Hannah), o puzzle da sala 17 no `eventos.ps1s` (a caixa de correio emperrada,
  a dica do Arthur, a chave do cadeado, a porteira que abre) e a porta trancada 17 → 2 pelo item 13.
- **O1 nesta rodada (os P1 da sala 17):** a caixa de correio e o cadeado com a corrente pelo NanoBanana (contas 3 e 4,
  com o contexto e o bloco de estilo) e pelo TRELLIS.2 (50 s e 42 s), reduzidos a 58 e 40 triângulos de cor chapada
  (`ferramentas/modelos/`). O `gerar_mundo.py` aceita em `MALHAS` um modelo de arquivo (`arquivo`, `pos`, `escala`),
  no tipo da caixa que ele troca. A corrente vai junto do cadeado; a caixa "Corrente da porteira" e os dois `esconder`
  dela saíram. A tampa da caixa ficou menor e da cor da caixa.
- **O hatch da sala 1 continua o Car3 da biblioteca (GGBotCars, CC0):** já tem 220 triângulos, o teto da seção 4, e a
  estrada está sem folga com a lanterna; trocar o que funciona não é o objetivo. A chave de roda, o crachá e a chave do
  cadeado (P2, ≤ 20 cada) seguem caixas pequenas; ficam para a rodada dos P2.
- **O gate rápido da sala 17:** 38 pontos, o pior em 423 de 500 linhas (com a lanterna).
- **O gate:** game, emulator, material e origem passam (o ROBOTEST em 484 de 500, o pico na sala 4, que não mudou; o
  STACKTEST com 20.856 bytes de folga). Commit `c0684ac0`. Os dois modelos foram aprovados pelo usuário depois do
  commit (a regra 6 pede a aprovação antes: daqui em diante, o asset novo fica fora do commit até a resposta).

### 03/11 — Passo 5: S2, as salas 2 e 15

- **O que já estava pronto** (02/11): no milharal (sala 2), a jaqueta no beco oeste (item 15, as falas da Claire e do
  Arthur), o espantalho que some na volta (flag 70) e a silhueta no raio; na frente da casa (sala 15), o carrinho de mão
  com a lona molhada de sangue e o raio na janela.
- **Novo:** a janela da direita do 2º andar acende (luz amarela) por 50 quadros e apaga, antes do raio (a entidade
  "Janela acesa", uma placa de 2 triângulos 3 cm à frente do vidro escuro do modelo da casa, `gerar_mundo.py`). As
  falas viraram as do plano: a Claire viu a luz, o Arthur liga a câmera ("se for notícia, eu quero gravado").
- **Fora do plano, de propósito:** o sedã do Otis com o capô quente não vai para a frente da casa. O carro dele já está
  no quintal (sala 9, "sem a chave na ignição"), e o /loop de 02/11 pôs o carrinho de mão como o achado da sala 15. A
  jaqueta (P2, ≤ 30) segue uma placa bordô; fica para a rodada dos P2.
- **O gate rápido da sala 15:** o pior ponto em 487 de 500 linhas (com a lanterna); sem a janela, 479.
- **O gate:** game, emulator, material e origem passam (o ROBOTEST em 475 de 500, o STACKTEST com 20.648 bytes de
  folga, o CHARLOAD com 60 de 92 KB, o ITEMTEST com 6 itens).
- Commit `f9dd4a50`.

### 03/11 — Passo 6: S3, as salas 3, 4, 6 e 7

- **O que já estava pronto** (02/11): o fusível no pote da cristaleira (sala 4), a TV que acende no trovão, o
  pé-de-cabra atrás dos sacos de ração (sala 6), a lâmpada que estoura, a câmera do Arthur na cozinha depois da
  emboscada (item 14) e o rastro de barro e sangue no corredor.
- **Novo:**
  - o achado 7 (sala 3): as pegadas no rastro do corredor ganharam o "examinar" ("pegadas de bota, enormes");
  - a tensão da sala 3: três passos no andar de cima (o som `PASSO`) depois da porta que tranca, e a fala do Arthur;
  - o achado 11 (sala 6): os potes de vidro da estante;
  - a câmera caída (sala 7) deixou de ser uma caixa: é o mesmo modelo da câmera de ombro (70 triângulos, aprovado),
    no chão e girado. O `gerar_mundo.py` aceita o modelo de arquivo já nos eixos do jogo (`eixos: ps1`), em outra
    pasta e girado, e a troca da caixa pelo modelo vale também nas salas de dentro.
- **Fica para o M3 (passo 7):** a silhueta do Otis no clarão da emboscada.
- **O gate:** game, emulator, material e origem passam (o ROBOTEST em 478 de 500, com 41 interações; o STACKTEST com
  20.136 bytes de folga; o VMTEST e o AIVMTEST). Depois, só o texto de uma fala mudou (o nome do canal não existe na
  lore: "somos da TV"), e o gate game passou de novo.
- Commit `f0f41c7f` (e `2d33a422`: o plano e o mapa do jogo de volta ao fim de linha LF).

### 03/11 — Passo 7: M3, a abertura com a Claire saindo do carro e a silhueta da emboscada

- **A abertura (A0, `cutscenes.json`, 41 s):** a tela preta com o trovão e o tranco; a câmera fixa no hatch na valeta
  (6 s, a fala do radiador); a porta (som) e a Claire sai e anda pela trilha `actor` da cena até a partida (0; -12),
  chegando pelo lado oeste e virando para o norte; o Arthur, o NPC que acompanha, anda atrás dela sozinho (o
  `Npc_Update` continua durante a cena). Depois, as tomadas e as falas antigas da corrente, 15 s mais tarde.
- **O que a engine não faz e ficou fora:** a tomada de dentro do carro com os dois sentados (não há clipe "sentado") e
  as portas do hatch abrindo (o Car3 é uma malha só).
- **Pular a cena:** a Claire fica onde a trilha estava no instante do pulo (perto do carro, se pular no começo). O jogo
  segue normal dali; a cena antiga não movia o jogador.
- **O lugar do Arthur na estrada continua a oeste da partida (-1,6; -10,5):** o NPC que acompanha aparece a 1 m do
  jogador, do lado do lugar dele. Com o lugar no hatch (ao norte), ele nascia na frente da Claire e o INPUTPLAY batia
  nele (andou 0,35 m de 1,3 m).
- **A silhueta da emboscada (A10):** no clarão, antes do corte para o preto, a "Silhueta da cozinha" (a forma escura de
  1,9 m, como a do milharal) aparece na porta do quintal por 14 quadros (`eventos.ps1s`, `dados_salas.py`).
- **As imagens do gate (H3):** o quadro 240 e as duas telas de textura mudaram de propósito: depois da abertura a Claire
  fica virada para o norte, com o Arthur ao lado. Atualizadas com `--atualizar-imagens` (o gate passou na rodada e na
  seguinte, contra as novas).
- **O gate:** game, emulator, material e origem passam (o CUTSCENETEST com 41.000 ms em 2.460 quadros e a câmera igual
  à do Studio; o INPUTPLAY; o ROBOTEST em 479 de 500; o STACKTEST com 19.832 bytes de folga). A abertura não foi vista
  em foto no emulador: o autoteste confere a câmera, o tempo, os sons e a legenda, não a imagem.
- Commit `770f92e4`.

### 03/11 — Passo 8: P1 + R11, os sons novos

- **Pedido do usuário (03/11):** "Faça tudo em ordem, sem necessitar minha aprovação". Daqui em diante os assets vão
  para o commit sem esperar; as fotos seguem mandadas para ele ver depois.
- **Os sons dos eventos (P1), pelo Stable Audio Open** (`gerar_sons.py`, sustos novos no `gerar_musicas.py`): a tampa
  enferrujada da caixa de correio (CAIXA), o cadeado e a corrente caindo (CADEAD), a TV que acende (TVLIGA), a lâmpada
  que estoura (LAMPAD) e o moinho rangendo na frente da casa (MOINHO, aleatório, 70% a cada 20-45 s). A semente 55 do
  moinho derrubava a IA no meio (o processo morria a 49% sem mensagem); a 155 saiu.
- **A lâmpada da despensa usava o OCULOS**, um susto da cozinha (os sustos carregam por sala): na sala 6 ele não estava
  carregado. Agora toca o LAMPAD, da sala 6. Os passos no andar de cima (passo 6) tocam o PASSOS, o susto dos passos
  pesados da sala 3, no lugar do passo da Claire.
- **R11, os passos da Claire por piso pela IA:** andar e correr em terra, madeira e chão molhado (as vagas PTER, CTER,
  PMAD, CMAD, PMOL, CMOL; os outros pisos seguem da síntese). A IA devolve 1 s com a pisada em qualquer lugar e baixa:
  o `aparar_inicio` acha o pico, corta 5 ms antes do começo dele e leva o pico a 90%. A chuva e o trovão já eram da IA
  (25/10).
- **As salas 15, 16 e 17 estavam sem música e sem a chuva** (as salas da R8 não entraram no `music.json`): agora a
  música do milharal e o laço da chuva.
- **O IKINIMIGOTEST (nos 3 jogos):** reprovava por 1 linha (73 de 72) com o EXE idêntico byte a byte ao de antes (só os
  arquivos do disco mudaram), e passava com 72 só de acrescentar um `printf`. Cada lado da conta arredonda para a
  linha de varredura. O teste mede 12 desenhos em vez de 6 e divide por 2 (arredondando para cima), com o mesmo teto
  por perna: o Arthur ficou em 63, a pessoa estranha da CasaFechada em 68. Escolha da opção recomendada, pelo pedido do
  usuário de seguir sem aprovação.
- **O gate:** Hollow (game, emulator, material, origem) aprovado com o SOUNDTEST (55 sons), o ROBOTEST em 478 de 500 e
  o STACKTEST com 19.512 bytes de folga; o emulator da CasaFechada aprovado. No MeuJogoPS1 o IKINIMIGOTEST passa (o
  cão, 127 de 144) e só o TEXFARTEST reprova, igual a antes desta mudança (sala 1, CPU 195 para 207): vem do `rooms.json`
  e das salas do MeuJogoPS1 sem commit, que são do usuário.
- Commit `282a89a1`.

### 03/11 — Passo 9: M4, o piloto da rota

- **O piloto** (`main.c`, só no build `-DPS1_SELFTEST_ROTA`, igual nos 3 jogos): aperta START até o menu, escolhe o Novo
  jogo e segue a rota de `include/rota_data.h` (31 passos, gerada por `ferramentas/rota_ato1.py` a partir das
  interações de `dados_salas.py`): anda no passo normal pela grade de caminho (direto quando a linha está livre),
  examina, pega (confere o item, até 8 vezes) e passa as portas (anda para além da porta sem tela de carregamento e
  aperta "Interagir" só na área da porta do destino). Cada mensagem nova fica 4 s; as cenas tocam inteiras. O gate é o
  `verify.py rota` (G7r no `GATES.md`).
- **O que a rota ensinou** (cada um travava o piloto e travaria um jogador):
  - depois de uma mensagem, o jogo só solta a Claire com os botões de andar soltos (o `TalkFrozen`): o piloto solta
    tudo por 6 quadros;
  - o Arthur parado na frente fechava o caminho (ele para quando a Claire está perto): agora, com ela a menos de 80 cm,
    ele sai da frente de lado (`npc.c`, nos 3 jogos);
  - o "Interagir" perto do Arthur fala com ele antes do objeto: o piloto reconhece a fala (a mensagem com voz) e dá a
    volta.
- **O desempenho, corrigido** (`game_combat.c`, `nav.c`, `npc.c`, nos 3 jogos): o campo de caminho do jogador para os
  inimigos era refeito a cada meio metro andado mesmo sem inimigo na sala (~1700 linhas cada vez, um soluço de 7
  quadros umas 3 vezes por segundo): agora só com inimigo. O Arthur refazia a busca dele a cada célula: agora anda
  direto quando a linha até a Claire está livre (`Nav_LineFree`, nova) e, com algo no meio, só refaz quando ela se
  afasta 2 m do alvo. Os quadros acima de 1000 linhas caíram de centenas para uns 10.
- **O resultado (03/11):** a rota inteira, 31 de 31 passos e a flag da emboscada, em **10:03** (a rota ótima pedia 8
  min ou mais: o primeiro jogador levaria de 20 a 30 min, uma estimativa). **O orçamento reprova:** jogando, com o
  Arthur e a lanterna, a maior parte dos quadros fica entre 500 e 900 linhas (DT-445, para o passo 14). O gate `rota`
  fica REPROVADO por isso, de propósito: é o estado real.
- **A fita** (a seção 6, item 2: gravar a rota e repetir no gate `partida`) fica para depois do passo 14, quando a rota
  passar no orçamento.
- **Os gates:** Hollow (game, emulator, material, origem) e CasaFechada (emulator) aprovados; o MeuJogoPS1 só reprova
  no TEXFARTEST, como antes (arquivos do usuário).
- Commit `ab7328db`.

### 03/11 — Passo 10: R14, a animação da Claire ao andar e girar

- **Os clipes conferidos** (`avaliar_ps1char.py`, a folha mandada ao usuário): parado, andar, correr e mirar. As
  aberturas nas juntas ficam até ~0,6 cm no andar, até 8 cm na canela ao correr e ~20 cm no ombro ao mirar (o braço
  sobe: o caso já conhecido da regra 13).
- **A mistura:** já existia (item 52d: parado, andar, correr e de lado pelos pesos da velocidade). Faltava o giro: no
  controle de tanque, girar parada dava velocidade zero, a mistura ficava no parado e os pés deslizavam no chão. Agora,
  girando no lugar, a mistura recebe 40% da velocidade do andar (`PlayerBlend_Update`, `main.c` dos 3 jogos): a Claire
  dá passos curtos enquanto vira. O corpo não sai do lugar (só os pesos dos clipes mudam).
- **Os gates:** Hollow (game, emulator: o BLENDTEST e o INPUTPLAY passam; as imagens do quadro 240 e das telas de
  textura mudaram com a ordem dos quadros, a chuva e a pose do Arthur, e viraram a referência), CasaFechada (emulator)
  aprovados; o MeuJogoPS1 segue só com o TEXFARTEST (arquivos do usuário).
- Commit `4269a955`.

### 03/11 — Passo 11: o acabamento dos personagens

- **A pistola da Claire:** a imagem pelo NanoBanana (conta6, de lado, `assets_origem/objetos/pistola_a.png`), a forma
  pelo TRELLIS.2 (82 s, 12,4 GB), a malha reduzida a 32 triângulos de cor chapada (`ferramentas/pistola.json`, 19 cm, o
  cano ao longo do antebraço). O `personagens.claire()` troca a caixa "Arma" de 12 triângulos por ela. Com 40 a Claire
  ia a 648 (o teto é 640); com 32 fica em 640.
- **Os braços do Arthur ao andar:** o clipe "andar" vinha da `base_pessoa.json`, o andar da pessoa estranha, com os
  braços esticados para a frente (67 a 75 graus). O `personagens.arthur()` troca o giro dos braços pelo balanço em volta
  da pose de parado (12 graus menos 0,7 do giro da coxa do mesmo lado): -1 a 20 graus. A câmera fica ao lado do corpo.
- **As manchas de pele na calça do Arthur:** eram do Arthur do Hunyuan3D; no do TRELLIS.2 a calça sai lisa nas fotos.
  Nada a fazer.
- **A fresta no joelho da Claire:** 4,7 cm no andar e 8,4 cm no correr (o `avaliar_ps1char.py`). Fica: a regra das 11
  peças rígidas aceita a costura que abre um pouco (a memória da animação dentro do PS1); a tampa da junta (seção 5.3)
  custaria triângulos que a Claire não tem (640 de 640).
- **O gate:** game, emulator, material e origem passam (o CHARTEST com 640 triângulos, o ROBOTEST em 490 de 500, o
  STACKTEST com 17.368 bytes de folga).
- Commit `5bd0eb70`.

### 03/11 — Passo 12: R12, as texturas de cenário pela regra 11

- **O pedido:** 7 texturas ao NanoBanana, em paralelo pelos agy (o contexto, o bloco de estilo e "um quadrado que emenda
  nas quatro bordas, ortogonal, sem moldura"): o assoalho, o papel de parede, as tábuas, o azulejo, a lama, a estrada e o
  milho.
- **A conferência:** cada uma repetida 2 x 2, já como o PS1 mostra (15 bits), ao lado da do FLUX de hoje. Entraram
  cinco: o assoalho, o papel de parede (o floral de época), as tábuas, o azulejo (rachado, com rejunte) e o milho (os pés
  de milho, no lugar das faixas). A lama e a estrada saíram com um motivo repetido (como estampa): ficam as do FLUX.
- **A VRAM:** os tamanhos não mudaram (128 x 128 nas paredes e chãos de perto, 64 x 64 no milho, 8 bits); as paletas
  das salas e as variantes foram refeitas pelo próprio gerador.
- **O gate:** game, emulator, material e origem passam (o ROBOTEST em 489 de 500, o PELETEST e o PALCYCLETEST).
- Commit `230057ce`.

### 03/11 — Passo 13: a casa vista de trás no quintal

- **A decisão** (era do usuário; com o pedido de seguir sem aprovação, a opção mais simples que respeita a filosofia): os
  fundos da mesma casa dos Miller na borda sul do quintal, com a porta da cozinha na parede. A casa inteira (o modelo de
  266 triângulos) foi tentada primeiro: colada na câmera, levou o pior ponto do quintal de 525 para 641 linhas. Ficaram
  placas com as cores do modelo da casa: a parede branca de dois andares, o beiral, duas janelas escuras no 2º andar e a
  janela da cozinha ao lado da porta (14 triângulos, `gerar_mundo.py`, `CASA_TRAS`). O limite escuro desse lado sai (ele
  ficaria na frente da parede), como na frente da casa.
- **A medida:** o gate rápido da sala 9 dá o pior ponto em 521 linhas com a lanterna (já era 525 antes; a falta de folga
  do quintal com a lanterna é do passo 14). O ROBOTEST do gate inteiro fica em 489 de 500.
- **O gate:** game, emulator, material e origem passam.
- Commit `cbe81552`.

### 03/11 — Passo 14: a folga do quadro (fechado com o registro)

- **O pedido do usuário (pela sessão principal):** fechar o passo 13 e, no 14, se a mesma medida der mais de 2 voltas,
  registrar a dívida e seguir para o 15.
- **DT-435:** já estava resolvida.
- **DT-445 (o quadro jogando com o Arthur, ~20 fps):** o maior pedaço que dá para tirar é o Arthur (~100 linhas). A
  engine não tem nível de detalhe para personagens; fazer um é função nova (o caminho está na DT). Aberta.
- **DT-440 (o carro perto da chegada) e DT-441 (a lanterna):** mexem no `room_render.c` dos 3 jogos, com o FLASHTEST e o
  FLASHSHADOWTEST de prova; não cabem no limite. Abertas.
- **DT-442 (os restos):** o `hcpt` do poste está no `texturas_pixel.py`, trabalho dos agy no Hollow, que a regra 6 deixa
  intocado até o usuário decidir; o texto do som do motor só muda junto com o som gerado de novo. Fica.
- Sem código mudado neste passo: o gate é o `docs`.
- Commit `18a40e25`.

### 03/11 — Passo 15: R15 e o relatório do Ato 1

**A entrega (`tools/relatorio_entrega.py`, `projects/ValeDoEspinho/output/ENTREGA.html`): APROVADA**, versão 1.0.0 do
commit `18a40e2`.
- Os discos: `output/game_final.bin` (o do jogador, sem os autotestes) e `output/game_analise.bin` (com o diário no
  cartão), 143.766.000 bytes cada; os gates iso, material, origem e emulator passam.
- O robô: as 17 salas sem falha; o pior ponto em 489 linhas (a sala de estar e o quintal).
- A memória: o programa vai a 1.796 KB dos 2.048; a Sound RAM está em 492,4 de 494 KB (quase cheia: o próximo som
  precisa tirar outro ou baixar a taxa).
- O pior quadro de jogo no gate foi de 539 linhas (o alvo é 526).

**O Ato 1 de ponta a ponta:** o piloto da rota (`verify.py rota`, passo 9) joga da abertura à emboscada, 31 passos, em
10:03 no tempo do console, sem travar. O primeiro jogador leva 2 a 3 vezes isso (uma estimativa; o tempo de verdade
só o usuário mede jogando).

**Feito na sequência de 03/11** (os passos 3 a 15, um commit cada):
- a câmera do Arthur;
- os modelos da sala 17;
- a janela da frente da casa;
- os achados das salas da casa;
- a abertura com a Claire saindo do carro;
- a silhueta da emboscada;
- os sons novos e os passos por piso;
- o piloto da rota, com os soluços de caminho corrigidos;
- o passo no giro;
- a pistola e os braços do Arthur;
- as texturas do NanoBanana;
- os fundos da casa no quintal.

**O que fica aberto:**
- **DT-445:** jogando, com o Arthur e a lanterna, a maior parte dos quadros fica entre 500 e 900 linhas (~20 fps). O
  caminho é o nível de detalhe dos personagens. O gate `rota` fica reprovado até lá.
- **DT-440 e DT-441:** a lanterna.
- **A fita da rota** (gravar e repetir no gate `partida`): depois da DT-445.
- **O resto do jogo depois do Ato 1** (os Atos 2 e 3): não tem piloto. O "jogo inteiro de ponta a ponta" do R15 só está
  provado no Ato 1.
- **O teste no console:** gravar o `game_final` num CD-R e jogar, só o usuário pode.
- Commit `a2b83465`.

### 03/11 — DT-445 (aval do usuário: "Sim, faça os três")

- **Item 1, a lanterna fraca e curta: não entrou.** Com o alcance em 2,5 m e depois em 3 m (o cone em 25 e 30 graus, a
  cor mais fraca e depois a original), o FLASHTEST reprova: na partida, na direção em que ele mira no boot, a lanterna
  não clareia nada abaixo dos 4,5 m de hoje (a imagem não muda; o teste de vértices tem milhares acesos). O ganho existe
  (o desenho da partida com a lanterna curta 382 -> 402 linhas, contra 383 -> 445 com a de hoje), mas o FLASHTEST
  (`main.c` dos 3 jogos) precisa conferir num ponto ao alcance da lanterna nova. Pelo limite de tentativas, voltou ao
  commit e ficou na DT-445.
- **Item 2, a neblina mais perto:** `fogNear` 2 e `fogFar` 6 m em todas as salas, `texFar` 4 m lá fora (`gerar_mundo.py`).
  O gate passa (o TEXFARTEST deixa 9 triângulos lisos além de 4 m; o ROBOTEST em 489 de 500, o pior ponto é de dentro).
- **Item 1, a lanterna curta e fraca (03/11, depois):** a luz do PS1 é por vértice, e o chão de fora tem um vértice a
  cada 2 m: com 2,5 m de alcance ela não acendia nada visível (por isso o FLASHTEST reprovava). Entrou a mancha da
  lanterna no chão, como nos jogos de PS1: o leque de 8 triângulos aditivo à frente da mão (o centro a 55% do alcance, o
  raio de 40%, a metade da cor no meio), pelo mesmo leque da sombra dos personagens (`Character_DrawFan` no
  `character.c`; o `room_render.c` a desenha no fim da sala). A lanterna do Hollow: 2,5 m, 30 graus, a cor (200,180,140)
  (antes 4,5 m, 35 graus, 255,236,190). O FLASHTEST (nos 3 jogos) pede com todas as letras o ponto a 1/4 do alcance aceso
  e o de além do alcance apagado, com os valores de cada jogo, e a cena 1% mais clara pela mancha ou pelos vértices. No
  Hollow: 3840 e 0, a imagem 43385 -> 58593, o desenho da partida com a lanterna 381 -> 404 linhas (antes 383 -> 445).
- **Os picos de ~1550 a 2000 linhas (03/11):** a medida por parte no build da rota (as marcas `ROTA_MEDE_*`, só nele)
  mostrou a parte "inimigos, NPC e som" nesses quadros: o Arthur refazia a busca na grade inteira quando a linha até a
  Claire estava bloqueada (o carro, a porteira, um móvel). Agora ele segue as pegadas dela (`npc.c`: os 16 últimos pontos,
  um a cada 0,5 m; vai até a pegada mais nova que enxerga em linha livre) e só usa a busca se não enxergar nenhuma. Para a
  pilha caber (o código cresceu), o VARIANTTEST passou a usar o buffer comum dos autotestes (1408 bytes).
