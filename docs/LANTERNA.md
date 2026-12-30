# Lanterna do jogador

Um cone de luz preso à mão do jogador, apontando para onde ele olha. Ele clareia o cenário da sala a cada quadro. É uma função da **engine**: todo projeto tem a opção, desligada por padrão.

## Como usar

1. No **Roteiro do jogo**, na seção "Lanterna do jogador", ajuste:
   - **O jogo tem lanterna**: liga a função no jogo;
   - **Começa acesa**: o Novo jogo começa com a lanterna ligada;
   - **alcance**: de 1 a 20 m (padrão 8 m);
   - **abertura do cone**: de 10° a 120° (padrão 40°);
   - **cor**: em RGB (padrão branco amarelado).
2. Na aba **🎮 Controles**, a ação **"Ligar/desligar a lanterna"** fica no **L2** por padrão.
   - **Projeto antigo:** se o L2 já é de outra ação, a lanterna fica sem botão e você escolhe um. O build não quebra por causa dela.
3. **F5.** No jogo, o botão acende e apaga a lanterna, com um clique de som.

## Como funciona

**A conta** (`World.Flashlight` no Studio = `RoomRender_FlashIntensity` no PS1, os mesmos inteiros):
- Atrás do jogador ou além do alcance, a luz é 0.
- O cone compara cos² = frente² ÷ distância²: dentro do cone interno (60% da abertura) a luz é total; entre ele e a borda, cai em linha reta.
- A luz enfraquece com o quadrado da distância: `1 − d²/alcance²`.
- **Sem raiz quadrada:** o R3000 não tem, e a de software custava ~1.400 ciclos por vértice.

**No desenho:**
- só os vértices dos triângulos **que vão ser desenhados** recebem a conta, uma vez por quadro (marca por vértice);
- os pedaços da sala fora do cone são descartados pela esfera deles;
- a frente e o lado de cada vértice vêm da **GTE** (matriz de luz + vetor de fundo);
- a luz soma na cor pronta do vértice (luz da sala e postes), e os triângulos tocados viram degradê (Gouraud).

## O custo (medido no DuckStation)

Sala 1 do MeuJogoPS1, 189 triângulos na tela, lanterna de 8 m e 40°: o desenho da sala foi de **125 para 174 linhas** (+49, ~3 ms).

Tentei quatro formas, e todas ficaram entre +47 e +52:
- conta por triângulo;
- conta por vértice no modelo inteiro;
- passada por pedaço;
- sob demanda com a GTE (a que ficou, a mais barata).

O custo vem de ler os ~600 vértices desenhados na RAM, que no PS1 não tem cache de dados.

A **regra de peso** do Studio soma ~0,26 linha por triângulo na tela quando o roteiro tem lanterna (`Ps1Budget.FlashLinesPerTriangle`). Assim o painel avisa se a sala cai de 60 quadros/s.

**Para gastar menos:** use alcance menor, salas com menos triângulos na frente do jogador, ou deixe a lanterna para salas escuras e pequenas.

## Limites

- Clareia o **cenário da sala**. Entidades (objetos com o TMD próprio) e personagens não recebem a luz da lanterna.
- Triângulos colados na câmera ou grandes demais para o GPU vão pelo caminho geral, que é raro, e ficam sem a lanterna.
- O tempo medido é o do emulador, não o do console.

## Prova

- **FLASHTEST (emulador):**
  - os 12 pontos do Studio (`g_FlashCheck`) dão a mesma intensidade no PS1;
  - na sala, com a lanterna no ponto onde o jogador nasce, 15 triângulos foram clareados;
  - a imagem ficou mais clara (498.746 → 512.361 na soma dos pixels);
  - sem a lanterna, nenhum triângulo foi clareado;
  - o teste imprime o custo, com e sem lanterna.
- **`FlashlightTests`:**
  - a conta inteira contra a fórmula em ponto flutuante numa grade de pontos;
  - a validação do roteiro e o C gerado;
  - a ação no fim da lista, com L2;
  - a regra de peso somando o custo;
  - o painel do Studio.
- **`GameControlsTests`:** projeto antigo com o L2 ocupado não quebra; a lanterna fica sem botão.
