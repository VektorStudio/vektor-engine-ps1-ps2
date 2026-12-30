# Textura perto da câmera

A GPU do PS1 pinta a textura **sem perspectiva** (mapeamento "afim"). Por isso o chão e as paredes perto da câmera parecem entortar ou "dançar" quando a câmera mexe: é o defeito visual mais conhecido do console. A correção clássica é dividir o triângulo em pedaços menores, porque em cada pedaço o erro fica pequeno.

Ideia do documento *classic-affine-rendering* do PSoXide (GPL; aqui só a ideia, código próprio em `room_render.c`).

## Como funciona

- **O erro:** cresce com o tamanho do triângulo na tela e com a diferença de profundidade entre os vértices. O jogo estima, em pixels, `tamanho × (z_max − z_min) / (z_max + z_min)`. A conta usa só multiplicações (nenhuma divisão), e só nos triângulos texturizados.
- **A divisão:** acima do limite, o triângulo é dividido em 4 pelos pontos médios **no espaço do modelo, antes de projetar**. Dividir depois de projetar não corrige nada. Cada pedaço é testado de novo, até 2 níveis (16 pedaços), como no PSoXide. A UV e as cores dos vértices vão junto.
- **O código:** reaproveita o `split_tri`, que o motor já usava para os triângulos colados na câmera.

## Onde escolher

**🎬 Diretor › Game Director › 🗺 Estrutura do jogo → 🎨 Textura perto da câmera** (grava `textureCorrection` no `game_flow.json`):

| Nível | Limite | Custo medido (sala 1 do exemplo) |
|---|---|---|
| Desligada | — | 0 |
| **Normal** (padrão) | 16 px | 23 divisões, CPU da sala de 167 para 205 linhas (**+23%**) |
| Alta | 8 px | 53 divisões, de 167 para 259 linhas (**+55%**), GPU de 53 para 59 |

| Limite (fora das opções) | Divisões | CPU da sala |
|---|---|---|
| 32 px | 7 | 185 linhas (+11%) |
| 4 px | 109 | 351 linhas (+110%): caro demais, por isso não virou opção |

A regra de peso do Studio soma o custo (+23% ou +55% sobre o custo da sala). Ele depende de quantas paredes ficam de lado para a câmera.

## Prova

- **TEXSUBTEST** (gate `emulator`): desenha a sala da tela duas vezes. Desligada, tem de haver **0** divisões; ligada (8 px), mais de zero, com mais triângulos. O teste mede a CPU e a GPU de cada uma.
- **Fotos:** `tools/verify/saida/jogo_tela_textura_sem.png` e `jogo_tela_textura_com.png` (mesma cena, desligada e alta), para comparar a imagem.
- **`GameStructureTests`:** a opção da aba grava no roteiro, o C gerado leva o limite em pixels e a regra de peso soma o custo.
- **Limite das fotos:** são amostras reduzidas da tela (80×60 ampliadas), então a diferença aparece pouco nelas. A prova principal é a contagem e a medida do TEXSUBTEST.
