# Objetos prontos (etapa E)

No Viewport, **Adicionar (Shift+A) → 🏠 Objetos prontos** traz objetos de cenário leves, **sem textura** (cor por peça). Eles entram no chão, embaixo do alvo da câmera, como cenário, já selecionados. Para pôr textura, use o painel **Textura (selecionados)**: a projeção em caixa vale para qualquer objeto, e a repetição em metros define o tamanho.

| Grupo | Objeto | Medida | Triângulos |
|---|---|---|---|
| Construção | Parede | 4 × 3 m, 0,2 m de espessura | 12 |
| Construção | Parede com porta | 4 × 3 m, vão de 1 × 2,1 m | 36 |
| Construção | Parede com janela | 4 × 3 m, janela de 1,2 × 1 m a 1 m do chão | 48 |
| Construção | Porta | 1 × 2,1 m, com maçaneta | 24 |
| Construção | Escada | 4 degraus de 0,25 m, 1,2 m de largura | 48 |
| Construção | Casa pequena | 4 × 4 m, paredes de 2,6 m, porta na frente, telhado de duas águas | 80 |
| Objetos | Caixa | 1 m | 12 |
| Objetos | Barril | 0,7 m × 1 m (8 lados) | 32 |
| Móveis | Mesa | 1,2 × 0,7 m, 0,75 m de altura | 60 |
| Móveis | Cadeira | assento de 0,45 m, com encosto | 72 |
| Móveis | Cama | 1 × 2 m, colchão, travesseiro e cabeceira | 48 |
| Rua | Poste | 3 m, com luminária | 36 |
| Rua | Cerca | 2 m, 3 mourões e 2 tábuas | 60 |
| Natureza | Árvore | 4 m, tronco e copa em dois cones | 56 |

Os objetos seguem os mesmos eixos dos personagens: Y para baixo, pés em Y = 0 e frente para +Z. A porta da casa e a frente dos móveis ficam do lado +Z.

São leves de propósito: na sala, cada triângulo custa processador do PS1 (veja a regra de peso no canto do Viewport). Objetos detalhados, como carros e móveis com muitas curvas, gastariam os triângulos que fazem falta para os inimigos.

## Como são feitos

`src/Ps1Engine.Core/Scene/Props.cs`:
- cada objeto é montado de peças **fechadas** (caixas, cilindros e cones das formas básicas, e um prisma para o telhado), cada uma virada para fora;
- as faces retangulares das caixas viram 2 triângulos por repetição de textura (etapa C), então pôr textura não multiplica os triângulos à toa;
- a casa é feita de paredes separadas com um vão de porta de verdade. Dá para entrar com a câmera, e ela serve de ponto de partida para uma sala interna (casa = uma sala, ligada à rua por um portal).

## Provas

- `tests/Ps1Engine.Tests/PropsTests.cs`, para cada um dos 14 objetos:
  - fechado: cada aresta usada uma vez em cada sentido, sem buraco;
  - faces para fora (volume positivo) e nenhum triângulo degenerado;
  - no chão (Y máximo = 0);
  - de 12 a 200 triângulos;
  - aceita textura (o corte por repetição funciona).
- O mesmo arquivo, pela interface:
  - adicionar todos pelo Studio (no chão, como cenário, selecionados);
  - pôr tijolo na casa e madeira na caixa;
  - a sala com todos os objetos passa na exportação para o jogo;
  - a imagem da vitrine sai em `objetos_prontos.png` (edição) e `objetos_prontos_ps1.png` (Prévia PS1).

## Correção no caminho

Numa cena avulsa (sem sala), o canto do Viewport ainda mostrava a regra de peso da última sala aberta. Agora a regra só aparece com uma sala aberta.
