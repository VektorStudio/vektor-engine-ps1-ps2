# Neblina em metros, recorte pela neblina e carregamento por distância

## No Studio

No painel **Sala do jogo**, logo abaixo da atmosfera, o campo **neblina (m): início fim** define onde a neblina começa e onde fecha, em metros. Por exemplo, `2 9` é neblina leve a partir de 2 m e total a 9 m. `0 0` usa a neblina da atmosfera escolhida.

O campo de visão e a cor continuam os da atmosfera. Valores fora do que a GTE aceita são recusados:

- início de 0,1 m em diante;
- fim até 63 m;
- pelo menos 0,1 m entre o início e o fim.

A Prévia PS1 mostra a neblina com essas distâncias, e o rótulo do Viewport mostra a faixa.

A regra de peso ganha a linha **Neblina**:

- mostra quantos triângulos da vista do jogo somem nela;
- mostra a largura que a câmera enxerga no fim da neblina: `W = 2 · D · tan(FOV/2)`, com `tan(FOV/2) = 160 / H` da GTE;
- não conta, no custo do processador, o que fica inteiro além da neblina.

## No jogo

- `Atmosphere_ApplyWithFog(preset, início, fim)` (`atmosphere.c`) grava os registradores da GTE (DQA/DQB) com as distâncias da sala. Usa a mesma conta do `SetFogNearFar` da Sony, já conferida pelo `ATMOTEST`. A troca de sala (`scene_manager.c`) e o início do jogo usam a neblina da sala (`fog_near`/`fog_far` no `RoomDefinition`).
- **Recorte pela neblina.** O teste da esfera (`RoomRender_SphereVisible`) também descarta o que está inteiro além do fim da neblina. Isso vale para os pedaços do cenário, as entidades e os inimigos. Lá a GTE já pinta tudo com a cor da neblina, que é a cor do fundo, então não aparece e não custa nada.
  - Nas superfícies lisas, o resultado na tela é o mesmo.
  - Nas com textura, a neblina do PS1 só escurece ou clareia a textura (a cor modula o texel). Por isso, recortá-las deixa o fundo limpo, como a neblina quer mostrar.

## Prova

- Emulador, `FOGCULLTEST`, na rua de exemplo com neblina de 2 a 6 m:
  - a conta da esfera: inteira além do fim some, encostando no fim continua;
  - 4 pedaços recortados (nenhum sem neblina);
  - 122 triângulos desenhados em vez de 139, e 49 linhas em vez de 56.
- `RoomFogTests` e `RoomFogUiTests`:
  - a faixa da GTE;
  - a atmosfera da sala (mesmo campo de visão e cor da predefinição);
  - o C gerado (`2048, 9216`) e a recusa de 80 m;
  - a regra de peso (o triângulo a 20 m some com neblina a 10 m; largura de 12,5 m);
  - o campo no painel: grava, recusa "9 2", e a Prévia usa os 6,5 m.

# Carregamento por distância (mapas grandes)

## No Studio

No painel **Sala do jogo**, o campo **carregar até (m)** (de 4 a 30 m; 0 = a sala inteira) faz o jogo manter na memória só o cenário perto do jogador, com as texturas que ele usa. Use pelo menos a distância da neblina; senão as coisas "brotam" à vista, e a regra de peso avisa.

A regra **Carregamento** mostra:
- quantas células a sala tem e o tamanho delas;
- quantas o jogo precisa na memória ao mesmo tempo (no pior ponto da sala), contra as vagas da arena (256 KB por sala, até 32 vagas).

Se não couber, a regra fica vermelha.

## Como funciona

- **Exportação** (`WorldBuilder`):
  - o cenário é dividido em **células** de chão com lado de metade do raio (entre 2 e 16 m);
  - cada objeto vai para a célula do seu centro, por isso um objeto grande fica inteiro numa célula só;
  - cada célula vira um TMD próprio no CD (`R04C000.TMD`...), com a esfera, os seus pedaços (para o recorte pela câmera e pela neblina) e as texturas que usa (bits da lista da sala);
  - as texturas das entidades ficam sempre carregadas.
- **Jogo** (`room_render.c`):
  - a arena da sala vira um conjunto de **vagas**, do tamanho da maior célula mais a luz pronta dela;
  - a cada quadro o jogo informa onde está o jogador (`RoomRender_SetFocus`), e `RoomRender_Stream(1)` faz três coisas:
    - solta as células que ficaram longe, com 1 m de folga para não ficar carregando e soltando;
    - carrega do CD a célula necessária mais perto, uma por quadro, porque a leitura do CD para o jogo um instante;
    - sem vaga livre, troca a carregada mais longe que já não é necessária;
  - as texturas da célula vão para a VRAM junto com ela. O lugar de cada uma já foi planejado no build, então nada se sobrepõe;
  - o desenho percorre as células carregadas com o mesmo laço rápido e a mesma luz pronta.
- **Limite do PS1:** os vértices são de 16 bits, então uma sala vai de -32 a +32 m do centro, e o exportador recusa o que passar. Mapa maior vira várias salas ligadas por portais. O carregamento por distância é o que permite encher essa área sem estourar os 256 KB da arena.

## A avenida de exemplo (sala 4)

40 m de avenida (de -20 a +20 m), com asfalto em trechos de 5 m, calçadas, 8 postes de 2 m e 8 casas de tijolo com textura. Tem neblina de Silent Hill de 4 a 11 m e **carregar até 12 m**. Fica ligada ao fim da rua (sala 3) por um portal. Exporta 20 células de 6 m, com 1.620 triângulos no total.

## Prova

- Emulador, `STREAMTEST`:
  - começa a 1 m do início da avenida, com 7 células na memória;
  - anda até a outra ponta, 1 m por passo, carregando uma célula por passo como o jogo faz a cada quadro: 13 carregadas no caminho, 9 na memória no fim;
  - nas duas pontas, estão na memória exatamente as células que encostam no raio (com a folga de 1 m);
  - a primeira saiu, a do outro lado nunca esteve carregada, e não faltou vaga.
- `RoomStreamingTests`:
  - o raio aceito e o lado da célula;
  - as 20 células com TMD próprio e as faixas de pedaços seguidas;
  - as texturas por célula (as casas usam tijolo);
  - a tabela do C com o raio e a neblina, e as outras salas sem células;
  - a regra de peso: as mesmas 20 células do exportador, "Ok" com 12 m e "Aviso" com 8 m, menor que a neblina.
- `RoomStreamingUiTests`: o campo no painel (mostra 12, recusa 3, aceita 8 e 0).
