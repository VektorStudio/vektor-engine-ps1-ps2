# Planta da cidade abandonada (jogo medieval do PS2)

Pedido de 27/11/2026, furando a fila da Engine 1.0 (decisão do usuário). Versão 2: a cidade fechada.
Medidas em metros; a praça é (0, 0); +z é o norte.

## Decisões fixas do usuário (valem até ele mudar com todas as letras)

- **Tudo à base de sprites:** o guerreiro, o cavalo, os esqueletos, os inimigos e as mãos são sprites 2D animados em
  pixel art (quadros do NanoBanana aprovados). Só as casas e o cenário são modelos 3D, com textura pixel art.
- **Primeira pessoa**, como o vídeo de referência: a mão da espada e a mão da magia no HUD.
- **Meia-noite.**
- **Sem asset aprovado, a peça fica fora:** nunca um boneco provisório de outro jogo.
- **Mundo aberto em 3D** (não é plataforma 2D): os sprites ficam de pé no mundo 3D e viram para a câmera (Daggerfall).
- **Respostas de 27/11:** só a cidade por agora (as outras áreas na fila); o cavalo só na chegada, depois parado na
  fonte; só a espada ataca nesta parte (a mão da orbe aparece, a magia vem depois).

## Clima e visual

- **Meia-noite.** Céu azul-escuro e roxo, lua cheia atrás de nuvens, névoa baixa nas vielas.
- **Visual:** pixel art de fantasia sombria. Pedra escura, telhados marrons, árvores verde-escuras.
- **Luz:** a lua e as luminárias são luz parada, assada no cenário (regra 29). Cada luminária deixa uma poça de
  luz âmbar no chão. A lamparina do jogador é a única luz que se mexe: calculada só no guerreiro e nos
  esqueletos perto dele. Entre uma luminária e outra fica escuro, e é aí que a lamparina faz diferença.
- **Vagalumes:** partículas verde-amareladas, com poucos pontos e piscando devagar. Ficam perto das árvores, no
  cemitério, nas termas e na mata de fora.
- **Som:** sem música. Grilos, vento, a respiração do guerreiro, a água da fonte e das termas, uma coruja de
  vez em quando e o cavalo bufando na praça.

## O começo

1. O guerreiro chega a cavalo pela estrada do sul, que corta a mata (z = -50), e passa o portão (z = -32).
2. Ele sobe a rua principal e desce do cavalo em (-4, -6), ao lado da fonte. O cavalo fica ali.
3. O jogador anda livre pelas ruas e vielas à procura de alguém vivo.
4. Ao entrar na zona da luta (o cemitério e o adro da igreja, z > 16), os esqueletos levantam.

## A forma da cidade

- **Fechada:** uma muralha em ruínas de 64 × 64 m, e por fora uma mata densa em volta. A única saída é a
  estrada do sul.
- **Ruas principais** (4 m): a rua sul (do portão até a praça), a rua norte (da praça até a porta da igreja) e a
  rua leste-oeste, que corta a cidade de muralha a muralha.
- **Casario:** os 4 quarteirões são cheios de casas grudadas, de cerca de 3 × 3 m cada. São 2 ou 3 tipos de casa
  que se repetem, com o telhado e a altura variando. As portas ficam fechadas.
- **Vielas** (1,5 a 2 m), dentro dos quarteirões:
  - **Sudoeste:** uma em L que termina num beco, onde fica uma poção, e outra que liga a rua oeste à rua sul.
  - **Sudeste:** uma em L que passa ao lado das termas, e outra que desce da rua leste até as termas.
  - **Nordeste:** uma que sobe até a muralha e outra que liga a rua leste ao largo do mercado.
  - **Noroeste:** uma que contorna o cemitério e outra que liga o cemitério à rua oeste.

## Lugares (cada um é um modelo 3D próprio)

| # | Lugar | centro (x, z) | tamanho (x × z) | chão | observação |
|---|---|---|---|---|---|
| — | Praça e fonte | 0, 0 | raio 8; fonte raio 2,4 | 0 | 3 árvores e 2 luminárias |
| 1 | Estábulo | -10,5, -26 | 10 × 9 | -0,5 | perto do portão |
| 2 | Casario | 4 quarteirões | casas de 3 × 3 | -0,5 a +2 | 2 ou 3 casas que se repetem |
| 3 | Termas | 24, -23 | 13 × 13 | -1,5 | piscina com vapor |
| 4 | Ferreiro | 11, -7,6 | 9 × 6,5 | 0 | forja apagada |
| 5 | Taverna | 18,5, 8 | 11 × 8 | +0,5 | — |
| 6 | Alquimista | -13, -7,6 | 9 × 6,5 | 0 | — |
| 7 | Largo do mercado | 21,7, 24 | 11 × 9 | +1,5 | barracas tombadas |
| 8 | Igreja | 0, 24 | 10 × 13 | +2,0 | na colina; a rua norte acaba na porta |
| 9 | Cemitério | -20, 24,5 | 20 × 11 | +2,0 | lápides |

O terreno sobe para o norte (+2 m) e desce nas termas (-1,5 m): 3,5 m de desnível, sem encosta acima de 24°
(regra 19).

## Itens, inimigos e enfeites

- **Poções (4):** (-14, -12) no alquimista, (18,5, 3) na taverna, (24, -15) nas termas e (-28, -16) no beco
  da viela sudoeste, como prêmio para quem explora.
- **Esqueletos (4):** em (-26, 26), (-18,5, 23) e (-13, 27) no cemitério, e em (0, 15,7) na porta da igreja.
- **Luminárias (14):** ao longo das ruas principais, 2 na fonte e 4 nas vielas.
- **Árvores:** 11 dentro da muralha, no mesmo modelo com 2 tamanhos, e cerca de 30 na mata de fora, em
  billboard para segurar o FPS.
- **Ações do jogador:** sacar e guardar a espada, golpear, acender e apagar a lamparina, pegar poção e beber
  poção.

## Modelos 3D necessários

- **Cenário (feito pelo Claude no Blender, em peças, com textura pixel de 64 ou 128):** fonte, 3 tipos de casa,
  estábulo, termas, ferreiro, taverna, alquimista, barracas, igreja, lápides, muralha, portão, luminária,
  árvore, calçada e terreno.
- **Personagens (guerreiro, cavalo, esqueleto):** pela regra 15 e pela memória "modelos 3D sem tentativa e
  erro", as imagens saem do ChatGPT e a malha é de artista ou passa pelo aval do usuário antes.

## Desempenho (regra 5: 58 fps ou mais, nenhum quadro acima de 20 ms)

- O casario usa poucos modelos de casa, repetidos.
- A mata de fora é feita em billboard.
- As vielas estreitas cortam a visão; mais a névoa, isso permite uma distância de desenho curta.
- O `PERCURSO` mede a praça, uma viela, as termas e o cemitério com os 4 esqueletos.

## O que falta para implementar

- **Liberação do Reversa:** criar `.reversa/reversa-config.json` com `allowLegacyEdits: true` e
  `allowedPaths` (por exemplo `projects_ps2/CidadeAbandonada/**`). Só o usuário pode criar esse arquivo.
- **Filosofia do jogo:** escrever `FILOSOFIA_DO_JOGO.md` antes das imagens (regra 10).
- **Tempo:** a cidade jogável com blocos texturizados, sons e esqueletos provisórios leva de 1 a 2 dias de
  sessões. As 3 h só fecham uma primeira volta.
