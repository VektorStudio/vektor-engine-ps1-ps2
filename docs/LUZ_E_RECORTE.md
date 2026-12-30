# Luz por sala e recorte pela câmera (etapa D)

## Luz da sala

Cada sala tem a sua luz, no painel **Sala do jogo → Luz da sala** do Viewport, gravada no `rooms.json`:

| Campo | O que é |
|---|---|
| **Predefinição** | Padrão (dia neutro), Interior quente (lâmpada), Noite azulada, Caverna escura, Meio-dia forte, Terror vermelho. Depois dá para ajustar. |
| **vem de (giro altura)** | De onde vem a luz, em graus: giro (0 = vindo da frente, +Z) e altura acima do horizonte (90 = de cima). |
| **cor da luz (R G B %)** | Força da luz por canal, de 0 a 200%. |
| **ambiente (R G B %)** | A luz que chega em todo lado, inclusive nas faces de sombra, de 0 a 200%. |

**Conta, igual no jogo e na Prévia PS1:** cor da face = cor de base × (ambiente + cor da luz × cosseno), por canal. O cosseno é entre a normal da face e a direção da luz, e só conta o lado iluminado. Com textura, a cor de base é 128 (a cor da textura). A neblina da atmosfera entra depois.

O **padrão** (50% + 50%) é exatamente a luz que o jogo sempre usou. Quando os 3 canais são iguais, o jogo faz a conta antiga, com 3 multiplicações por triângulo.

A sala 2 de exemplo usa **Noite azulada**; a sala 1 usa o padrão.

## Recorte pela câmera (não desenhar o que está fora da vista)

- **Cenário:** o TMD da sala é gravado **objeto por objeto**. Cada objeto vira um pedaço, com onde começam as suas primitivas e a esfera que contém os vértices dele. A tabela fica em `world_rooms_data.c`.
- **Entidades:** a esfera do modelo, levada ao mundo pela matriz da entidade.
- **Jogador e inimigos:** uma esfera de 1,5 m no meio do corpo.

Antes de desenhar, o jogo testa a esfera contra o campo de visão da câmera da sala: os 4 lados da tela 320×240 e o plano próximo, com o mesmo H da atmosfera, só com inteiros. Fora dela, o pedaço inteiro nem passa pela GTE.

Isso completa o "carregar só o que importa" do PS1:
- as **salas e portais** (que já existiam) fazem a casa carregar só a casa;
- as **texturas** de cada sala vão para a VRAM só ao entrar (etapa C);
- o **recorte** faz, dentro da sala, só o que a câmera vê gastar processador.

Carregar pedaços de uma cidade enquanto o jogador anda (streaming) **não** é recomendado. O CD do PS1 é lento (300 KB/s, com espera de leitura), e os jogos da época usavam áreas fechadas ligadas por portas.

## Medido no PS1 (emulador)

| | Sem recorte | Com recorte |
|---|---|---|
| Sala 1 **de costas** (câmera girada 180°): linhas de processador | 151 | **1–2** (8 pedaços e entidades fora) |
| Sala 1 **de frente**: linhas de processador | 197 | 192 |
| Sala 1 **de frente**: triângulos desenhados | 183 | 183 (o recorte não tirou nada visível) |

Na sala de exemplo, pela câmera do jogo, quase tudo está à vista, então o ganho no quadro normal é pequeno. Ele aparece quando a câmera vira, em salas maiores, ou quando os inimigos estão fora da tela.

Achados na medição:
- Medir o custo de um trecho de código logo no começo paga a **cache de instruções fria** (4 KB no R3000A). O autoteste faz um desenho de aquecimento antes de medir, porque antes isso aparecia como "+11 linhas do recorte" e não era do recorte.
- O H do campo de visão passou a ser guardado quando a atmosfera muda, em vez de recalculado a cada objeto.

## Provas

- **Emulador:**
  - `CULLTEST OK`: as contas da esfera (na frente, atrás, longe, encostando na borda, câmera dentro da esfera); de frente, desenhados iguais com e sem recorte; de costas, nada desenhado e menos linhas com recorte;
  - `LIGHTTEST`: a cor de uma face de frente e de lado para a luz de cada sala. O `verify.py` refaz a conta em Python a partir do `rooms.json`, e tem de bater exatamente.
- `tests/Ps1Engine.Tests/RoomLightCullTests.cs`:
  - a luz padrão é a antiga (1241, −3310, −2069; 50% + 50%);
  - a conta do Studio fica a até 3 tons da conta inteira do jogo, em todas as predefinições;
  - ângulos e validação;
  - na exportação da sala 1, os 7 pedaços percorrem o TMD inteiro na ordem e cada esfera contém os vértices do seu pedaço;
  - luz inválida faz o build acusar.
- `tests/Ps1Engine.Tests/RoomLightUiTests.cs`:
  - a sala 2 mostra "Noite azulada";
  - "Meio-dia forte" deixa a prévia bem mais clara;
  - valor inválido é recusado; valores válidos são gravados.

## Limites

- Uma luz direcional por sala (mais o ambiente); luzes pontuais (lâmpada que ilumina só em volta) ficam para depois.
- O recorte do cenário é por objeto da cena. Um único objeto enorme (o piso inteiro) é sempre desenhado se encostar na vista; o jogo ainda descarta os triângulos dele que ficam fora da tela, um a um.
