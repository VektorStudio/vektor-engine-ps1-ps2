# Colisão, botão de interagir, portas e sons por terreno

## O que estava errado

- **O personagem atravessava tudo.** O jogo não tinha nenhuma colisão com o cenário, nem com as paredes da sala.
- **Itens e portas sem botão visível.** O botão existia (QUADRADO), mas nada na tela avisava.
- **Portas abriam ao passar**, sem botão.

## Colisão automática

O Studio calcula sozinho, no build, as caixas de colisão de cada sala (`RoomCollision`):

1. De cada objeto, ele pega só a geometria **na altura do corpo**: de 15 cm a 1,8 m do chão. Assim:
   - piso, tapete e degrau baixo não bloqueiam (dá para pisar);
   - teto, viga e copa de árvore não bloqueiam;
   - parede, mesa, cadeira, cama, barril, tronco de árvore e item bloqueiam.
2. Essa geometria é marcada numa **grade de 10 cm** no chão, o miolo de cada objeto é preenchido, e as células são juntadas em retângulos. Por isso o **vão da "Parede com porta" continua aberto** (a parte de cima fica acima de 1,8 m).
3. As **áreas das portas** (portais) e a **área do final** ficam livres, para o jogador chegar nelas.
4. A caixa de um **item** (por exemplo, a chave) some quando o jogador o pega.

**No jogo** (`collision.c`):
- O jogador e os inimigos são círculos de 25 cm de raio.
- Cada caixa empurra o círculo para fora pelo ponto mais perto, por isso eles **deslizam encostados** nas paredes.
- Quem voa (corvo) passa por cima.
- Custo medido: cerca de 4 linhas de 263 por quadro. O jogo continua a 60 quadros/s.

**No Viewport (Studio):**
- **🧱 Colisão** mostra as caixas que o jogo vai usar: laranja bloqueia, amarelo é a caixa de um item.
- No painel do objeto, **Colisão no jogo** tem três opções:
  - **Automática** (padrão);
  - **Sólido** (a caixa inteira bloqueia, mesmo se for baixa ou alta);
  - **Atravessável** (nunca bloqueia: cortina, mato alto, fumaça).
- Tudo com desfazer (Ctrl+Z).

## Botão de interagir e portas

- Perto de algo, aparece embaixo da tela **"QUADRADO: PEGAR"**, **"QUADRADO: EXAMINAR"** ou **"QUADRADO: ABRIR"**. O nome do botão vem do mapa de controles do projeto: se você trocar o botão, a dica acompanha.
- **Alcance:** o jogador alcança a até 55 cm da área. Por isso, mesmo encostado na mesa (sem entrar nela), ele pega a chave.
- **As portas abrem sempre com o botão.** Trancada sem o item, cada aperto mostra a mensagem ("A PORTA ESTÁ TRANCADA").
- Com uma mensagem aberta, o mesmo aperto só fecha a mensagem; a porta não abre junto.

## Sons por terreno

**8 terrenos**, cada um com som de **andar** e de **correr**, feitos pelo Studio (sem licença):

| Terreno | Som |
|---|---|
| Madeira | batida oca + "toc" de tábua |
| Pedra / concreto | tum seco + raspado claro |
| Terra / lama | tum abafado + chiado grave da sola descolando |
| Chão molhado | respingo agudo + pingo |
| Grama | farfalhar |
| Metal | clangue que ressoa |
| Carpete | tum macio |
| Água rasa | respingo grande + bolhas |

**De onde vem o terreno:**
- O **objeto do piso** diz o terreno (campo **Terreno do piso** no painel do objeto).
- No modo automático, o terreno vem da **textura do piso**: madeira, pedra, ladrilho, concreto e tijolo, grama, terra, metal.
- A **sala** tem um terreno padrão, para onde nenhum objeto diz outro.
- O jogo procura a menor área embaixo dos pés: um tapete sobre o piso vale o tapete.

**Ajustes de cada som (aba Sons):**
- **Tom** (−12 a +12 semitons): o PS1 toca a amostra mais devagar (grave) ou mais rápido (agudo).
- **Variação** (0 a 300 centésimos de semitom): a cada vez que toca, o tom muda um pouco, para os passos e os tiros não soarem repetidos. Os passos vêm com 60.
- Tudo isso vale para andar, correr, tiro, dano e os outros sons.
- A Sound RAM usada passou para 129 KB de 186 KB.

## Provas

- **`COLLISIONTEST OK`** no emulador:
  - os pontos que o Studio calculou dão a **mesma posição** no PS1 (contas iguais em inteiros);
  - andando contra uma caixa, o jogador **para encostado**;
  - na diagonal, **desliza**.
- **`ITEMTEST OK`:** porta trancada a cada aperto, dicas EXAMINAR e PEGAR com o alcance certo, e a dica some depois de pegar o item.
- **`SOUNDTEST OK`:** os 33 sons (17 + 16 de terreno) tocam até o fim, em lotes de 16, com o tom dentro da variação permitida.
- **`CollisionTests`** (8):
  - vão da porta aberto, e o jogador passa por ele;
  - piso e teto não bloqueiam; mesa bloqueia; tronco sim e copa não;
  - modos sólido e atravessável;
  - área do portal livre; caixa do item com o número dele;
  - conta em inteiros perto da conta em metros;
  - terreno pela textura e pelo objeto;
  - sons de terreno, tom e variação;
  - build com caixas, conferência e o tom indo para a taxa.
- **Pela interface:** caixas no Viewport, colisão e terreno por objeto com desfazer, terreno da sala.

**O que não tem teste automático:** andar no jogo de verdade até a porta e apertar o botão. O caminho do código é o mesmo das partes testadas, mas vale você testar jogando.
