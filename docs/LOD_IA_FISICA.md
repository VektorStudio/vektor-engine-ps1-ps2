# LOD, IA por distância e passo fixo da física

## LOD (níveis de detalhe) das entidades

Toda entidade da sala com **24 triângulos ou mais** ganha três versões simplificadas no build (`MeshLod`, Core):

| Nível | Triângulos | Usado a partir de (profundidade na câmera) |
|---|---|---|
| LOD0 | a malha inteira | perto |
| LOD1 | ~50% | 8 m |
| LOD2 | ~25% | 16 m |
| LOD3 | ~10% | 28 m |

- **Como simplifica:** agrupa os vértices numa grade (vertex clustering). A grade vai de 1 a 128 células por lado, e fica a de mais detalhe que caiba no alvo.
- **O que se mantém:** a cor e a UV de cada triângulo que sobra. Um nível que não diminui é pulado, e o jogo usa o anterior.
- **No disco:** cada nível vira um TMD com o nome da entidade mais o número (`MESA1.TMD`, `MESA3.TMD`). A tabela da sala (`RoomEntity.lod_assets` / `lod_dist`) diz onde trocar.
- **No jogo:** a esfera do recorte continua a da malha inteira. O nível é escolhido pela profundidade do centro do objeto na câmera.

O hall do MeuJogoPS1 tem uma mesa (60 triângulos → 12 / 12 / 4).

**Prova (LODTEST, emulador):** os níveis diminuem, a escolha segue as distâncias, e no quadro a mesa saiu no LOD1 (a ~9 m) e o baú no LOD0.

## IA por distância

`Combat_Update` não pensa todos os inimigos a cada quadro:

| Distância até o jogador | Frequência |
|---|---|
| até 8 m | a cada quadro |
| de 8 a 16 m | a cada 2 quadros |
| mais de 16 m | a cada 4 quadros |

- O tempo fica acumulado: anda e anima o mesmo tanto, só com menos passos.
- Os inimigos se revezam: cada um pensa num quadro diferente, para espalhar o custo.
- Um salto grande de tempo (mais de 7 quadros de vídeo) atualiza todos.

**Prova (AITEST):** com o jogador a 40 m, 2 atualizações em 8 quadros; a 12 m, 4; com o salto de 1 s, 1.

## Passo fixo da física

O jogador anda e a colisão empurra em passos de **um quadro de vídeo** (1/60 s, ou 1/50 s no PAL). Roda quantos passos se passaram desde o último laço, no máximo 4 (um travamento longo não vira um pulo atravessando paredes). O resultado não depende de o jogo estar a 60 ou a 30 quadros por segundo.

**Prova (PHYSTEST):** correndo e girando por 60 quadros de vídeo, a posição e o ângulo finais são idênticos a 60, 30 e 15 laços por segundo.

## Navegação dos inimigos (grade + campo de fluxo)

A ideia do "navmesh" do SplashEdit, do jeito que cabe no PS1 (`nav.c` no jogo, `NavLevels` na Core, com a mesma conta linha a linha):

- **A grade:** ao entrar na sala, o piso vira uma grade de células de **0,5 m** (até 64×64). Cada célula tem até **3 lugares em pé** (o chão e até dois pisos em cima: ver [PISOS_E_ANDARES.md](PISOS_E_ANDARES.md)); ~96 KB fixos. Um lugar é bloqueado quando a colisão empurraria alguém parado no centro dela. É a mesma conta do `collision.c`, então o caminho nunca passa por onde o inimigo não consegue andar.
- **O caminho:** quando o jogador muda de célula, uma busca em largura (8 vizinhos, sem cortar quina) grava em cada célula a distância até ele. O mesmo cálculo serve para todos os inimigos.
- **O inimigo:**
  - **a mais de 1,5 m, no chão:** anda para a vizinha de menor distância e contorna pilares e paredes;
  - **perto:** vai reto;
  - **voando:** passa por cima da grade.
- **No Studio:** o botão **🧭 Navegação** no Viewport mostra as células bloqueadas em vermelho e os lugares em pé acima do chão por nível (azul, verde, amarelo), com um seletor de andar. A grade é a mesma que o jogo calcula; no hall, 16×28 células.

**Prova: NAVTEST (emulador).** Um inimigo começa atrás do pilar do hall, com o jogador do outro lado; a linha reta passa por dentro do pilar. Ele chega até o jogador seguindo a grade, sem pisar em célula bloqueada: 19 passos de 0,25 m, por um caminho de 8 células.
