# Pisos, escadas e andares (peças de cenário)

Monte cenários com peças e suba nelas no jogo: degraus, rampas, plataformas, escadas e um segundo andar. A ideia de
"montar a fase por peças" vem do editor do PSoXide. O código é próprio.

## No Studio

- **Viewport → Adicionar → 🏠 Objetos prontos → Peças (pisos):**

  | Peça | Medida |
  |---|---|
  | Bloco | 1 × 1 m e 30 cm de altura: um degrau |
  | Plataforma | 2 × 2 m e 1 m de altura |
  | Laje de andar | 4 × 4 m, piso a 3 m do chão |
  | Rampa | 1,2 × 3 m, sobe 1 m |
  | Escada até o andar | 12 degraus, sobe 3 m |

  Elas nascem com a colisão **Piso**. A "Escada" antiga (4 degraus) também nasce assim.
- **Colisão de qualquer objeto:** no painel do objeto, escolha **Piso (sobe em cima)**. Assim, uma caixa, uma mesa baixa ou um modelo importado vira chão.
- **🧱 Colisão:** mostra as caixas de piso em **verde**. As paredes continuam em laranja.
- **Porta para outra sala:** já existe no painel da sala. Escolha o portal e use **"Área = objeto ativo"** com a porta selecionada.

## Como o jogo usa

- **As caixas de piso:** as faces viradas para cima de um objeto "Piso" viram caixas de chão, numa grade de 20 cm (`RoomCollision.WalkBoxes`). A rampa (o chão de um plano só, inclinado em X ou em Z) vira uma caixa inclinada (F23): o topo vai do pé ao alto sem degraus (`piso_topo` no `collision.c`; no `rooms.h` o `item_id` 0xB1 a 0xB4 diz o sentido e o `y1` é o topo do pé), os pés colam nela na descida e a lateral barra como parede. Outro formato inclinado (nos dois eixos, ou curvo) vira degraus de até 20 cm de profundidade.
- **Subir e parar:**
  - Quem tem os pés até **35 cm** abaixo do topo de uma caixa sobe nela aos poucos, 60 unidades por quadro.
  - Uma caixa mais alta que isso bate como parede.
- **Cair:** ao sair de cima, o jogador cai com gravidade (`Collision_StepY` no `collision.c`).
- **Andares:**
  - Cada piso grande (de 1 × 1 m para cima) a 1 m ou mais do chão cria um andar.
  - As paredes ganham caixas na faixa do corpo de cada andar. Assim, uma parede alta bloqueia também lá em cima.
  - Quem anda embaixo da laje passa livre.
- **Pular (△ por padrão, ação "Pular" na aba 🎮 Controles):**
  - Só com os pés no chão, um pulo por aperto. Sobe ~52 cm e fica ~0,6 s no ar (`Collision_TryJump`, `JUMP_SPEED` 55, mesma gravidade da queda).
  - Com o degrau de 35 cm, dá para subir em caixas de até ~85 cm. Mais alto que isso, bate como parede.
  - Funciona também em sala sem piso: o jogador volta à altura de onde saiu.
  - △ sozinho pula; START + △ continua salvando e não pula.
- **Inimigos nos andares:**
  - Sobem degraus, escadas e rampas e caem como o jogador (o mesmo `Collision_StepY`).
  - A grade de caminho (`nav.c`) tem até 3 lugares em pé por célula: o chão e até dois pisos em cima (térreo, 1º e 2º andares).
  - A mesma conta, em C#, é o `NavLevels`: o Studio (🧭 Navegação) mostra os lugares em pé de cada andar e os testes conferem os números do PS1. As passagens seguem a mesma conta de subir e cair, então o caminho para o andar de cima é a escada, e descer pode ser caindo da beirada.
  - Em outro andar (mais de 1 m acima ou abaixo), a distância conta a altura. Assim, o inimigo não ataca através do piso: ele vai pela escada.
  - Morto em cima de uma plataforma, fica em cima dela. Quem voa continua voando por cima de tudo.
- **O formato:**
  - A caixa de colisão do jogo (`RoomCollider`) usa o byte que sobrava (`flags`). O bit `COLLIDER_PISO` marca a caixa de piso, e o tamanho da tabela não muda.
  - Uma sala sem caixa de piso funciona como antes: a altura do jogador não muda.

## Animação "pular"

- **Personagens prontos:** o Soldado e o Humano têm o clipe **pular**: agacha, empurra, encolhe as pernas no alto, estica para pousar e amortece (20 quadros). O jogador toca esse clipe enquanto está no ar, e ele recomeça a cada pulo. Mirando, vale a mira.
- **Inimigos:** o Cão monstro, a Pessoa estranha e a Aranha têm o clipe **pular**. Eles o tocam quando estão no ar, caindo de uma beirada ou de uma plataforma. O Corvo não tem, porque voa.
- **Personagens que já existiam:** o botão **↻ Animações do modelo** (Viewport, ao lado de "＋ Clipe") acrescenta as animações novas do personagem pronto de que ele veio. As que ele já tem, editadas ou não, ficam como estão, e o botão tem desfazer.
  - Para atualizar o projeto inteiro de uma vez (o jogador em `characters/` e os personagens das cenas), use `ps1cli animacoes [projeto]`.
  - O MeuJogoPS1 já foi atualizado.
  - Sem o clipe, o jogo continua usando a animação de sempre.
- **Como o personagem é reconhecido:** pelas peças. O Humano e a Pessoa estranha têm as mesmas peças, e o que separa os dois é o papel (inimigo). Um personagem com peças trocadas não é reconhecido, e o botão avisa.

## Prova

- **`WALKTEST` (no PS1, gate `emulator`):** usa uma sala de teste com um degrau de 30 cm, uma plataforma de 60 cm e um bloco de 1,5 m. O teste confere que o jogador:
  - sobe o degrau e a plataforma aos poucos;
  - para encostado no bloco;
  - volta caindo até o chão, sem cair de uma vez.
- **`WalkFloorTests`:**
  - as caixas de piso de cada peça;
  - a rampa como uma caixa inclinada só (subindo e descendo sem quadro no ar); o `RAMPATEST` do jogo faz o mesmo;
  - a laje criando o 2º andar com as paredes dele;
  - o mesmo percurso do `WALKTEST` dando os mesmos números no C#;
  - o `flags` gerado no código C.
- **`CollisionUiTests.FloorPiecesStartAsFloorAndShowGreenBoxes`:** a peça nasce como Piso, e o Viewport mostra as caixas verdes.
- **`JUMPTEST` (no PS1):** numa sala sem piso, o pulo sobe ~52 cm, fica uns 37 quadros no ar, volta à mesma altura e não pula de novo no ar. Numa caixa de 70 cm, andando o jogador para; pulando, termina em cima. `JumpTests` faz as mesmas contas no C# e confere o botão (△ pula, START + △ salva).
- **`NAV3TEST` (no PS1):** numa sala de 16 x 4 m, duas lajes (2,25 m e 4,5 m) ficam uma em cima da outra, cada uma com a sua escada. Um inimigo no chão, bem embaixo do jogador que está na 2ª laje, volta até a 1ª escada, sobe as duas e chega nele. `NavLevelsTests` faz o mesmo no C# e confere os números do PS1 (lugares na grade, caminho e passos), e também os do `NAVFLOORTEST`.
- **`JUMPANIMTEST` (no PS1):** no ar, o jogador toca o clipe "pular" e, no chão, volta ao de antes. Os inimigos da sala que andam têm o clipe, e os que voam não. `JumpClipTests` confere os clipes de cada personagem pronto, o botão (com desfazer) e o `ps1cli animacoes`.
- **`NavGridTests`:** o Studio mostra a grade do hall igual à do PS1, e os andares de uma laje com escada no Viewport, com o seletor de andar.
- **`NAVFLOORTEST` (no PS1):** numa sala de teste com uma plataforma de 1,5 m e uma escada de 6 degraus, um inimigo no chão segue a grade e chega em cima da plataforma passando pela escada, andando como os inimigos andam. Depois, com o jogador no chão, ele desce e chega ao chão.

## Limites

- **Rampa torta:** só a inclinada em X ou em Z é plano liso; a girada fora dos 90° ou a curva vira degraus de 20 cm.
- **Inimigos:** não pulam. Eles sobem por escadas e rampas e descem caindo.
- **Andares:** a grade guarda até 3 lugares em pé por célula. Um 4º piso empilhado no mesmo ponto fica de fora do caminho.
