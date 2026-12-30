# Poses compactas dos personagens (DT-77)

## O problema

Cada peça de cada personagem ia para o jogo como uma **matriz de 32 bytes por quadro, a 30 quadros por segundo**. No jogo de exemplo (jogador e 4 inimigos), só as poses ocupavam **363 KB**, e o `MAIN.EXE` tinha 539 KB dos 2 MB de RAM do PS1.

## A solução

**1. Quatérnio + posição.** A pose de uma peça é só rotação e posição: a escala já está nos vértices. A rotação vai como um **quatérnio** (4 números de 16 bits, em Q14: 16384 = 1,0) e a posição como 3 números. São **16 bytes**, metade da matriz.

**2. 15 poses por segundo, quando dá.** O jogo guarda uma pose a cada 2 quadros e **calcula o quadro do meio** interpolando as duas vizinhas:
- interpola o quatérnio pelo caminho curto (o sinal de cada pose segue o da anterior);
- monta a matriz com `M = R(q)/|q|²`, que funciona mesmo com o quatérnio interpolado fora do tamanho 1, só com contas de inteiros (`character.c`).

O Studio confere, clipe por clipe:
- se o quadro do meio interpolado fica a até **96/4096 (~1,3 grau)** do original, o clipe guarda 15 poses/s;
- num movimento brusco, como a corrida do jogador, o clipe fica com as 30.

**3. As mesmas contas no Studio.** `CharPoseCodec` (Core) faz exatamente a conta de inteiros do `character.c`. É assim que o Studio sabe, antes do jogo, quanto a pose e o quadro do meio vão diferir.

**Ajustes automáticos:** os quadros de contato dos pés (som de passo) e o quadro do golpe dos inimigos são convertidos para a contagem de poses.

## Resultado no jogo de exemplo

| | Antes | Depois |
|---|---|---|
| `characters_data.o` | 363 KB | **129 KB** (depois: os dados foram para o CD, ver [PERSONAGENS_NO_CD.md](PERSONAGENS_NO_CD.md)) |
| `MAIN.EXE` | 539 KB | **305 KB** |
| Clipes com 15 poses/s | — | todos menos a corrida do jogador, o "parado" do cão monstro e outros movimentos bruscos |

**Custo no quadro:** montar a matriz de cada peça a partir do quatérnio é um pouco mais caro que ler a matriz pronta. O quadro de teste foi de ~229 para ~239 de 263 linhas (continua a 60 quadros/s). A diferença está dentro do ruído da medida (±10 linhas), mas é anotada aqui.

## Provas

- **`CHARTEST OK` no emulador:** a matriz que o PS1 monta do quatérnio, numa pose guardada e no quadro do meio que ele interpola, é comparada com a matriz original que o Studio calculou a 30 quadros/s (sem compressão), na peça e no clipe que mais giram. A diferença é de **1/4096** nos dois casos e de 0 a 2 unidades na posição.
- **`CharacterAnimationTests.CompactPosesRebuildTheMatricesOnThePs1Math`:**
  - todas as poses voltam do quatérnio com até 2/4096 de diferença;
  - os clipes de 15/s ficam a até 96/4096 no quadro do meio;
  - o espaço cai a menos de um terço;
  - o sinal do quatérnio segue o da pose anterior.
- **`STEPTEST`, `ENEMYTEST`, `CHARDRAW`, `ENEMYDRAW` e `INPUTPLAY`:** continuam OK com as poses novas.
