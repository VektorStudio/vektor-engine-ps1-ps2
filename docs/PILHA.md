# Pilha do jogo: quanto cabe e quanto usa

A pilha começa no topo da RAM (0x801FFFF0, `crt0.s`) e desce em direção ao fim das variáveis do jogo (`_bss_end`). Se descer demais, apaga as salas e o jogo trava sem aviso. Duas checagens cuidam disso (ideia da checagem pós-link do PSoXide; código próprio):

| Checagem | Como | Onde aparece |
|---|---|---|
| **Pior caso (build)** | O Makefile compila com `-fstack-usage -fcallgraph-info=su`: o GCC grava em `build/*.ci` o grafo de chamadas e a pilha de cada função. O `StackCheck` (Core) acha o pior caminho a partir do `main`, que tem de caber com **16 KB de folga** | `ps1cli pilha [projeto] --json`, gate `pilha`, regra de peso do Studio (linha "Pilha") |
| **Medida (jogo)** | `stack_guard.c`: no começo do jogo, a RAM livre abaixo da pilha recebe uma marca; o que a pilha usa apaga a marca, e a medição acha o ponto mais fundo apagado | `PS1ENGINE:STACK` a cada segundo no TTY, autoteste STACKTEST |

**Recursão:** o grafo não sabe quantas vezes uma função chama a si mesma, então uma recursão reprova a checagem. Se ela tem limite, declare no código, perto do limite:

```c
#define RR_NEAR_SPLITS 3
/* pilha: draw_tri repete no máximo RR_NEAR_SPLITS vezes */
```

O número pode ser literal ou um `#define` do mesmo arquivo. O ciclo inteiro (aqui `draw_tri → split_tri`) entra N vezes no pior caminho.

**O que o grafo não vê:**
- chamadas por ponteiro de função (contadas e avisadas);
- interrupções;
- funções em assembly.

Por isso existe a folga e a medida no jogo.

## Números do MeuJogoPS1 (2026-10-12)

| Medida | Valor |
|---|---|
| Pior caminho estático | **3328 bytes**: main (944) → Ps1_InitSystem (336) → autoteste da luz → desenho da sala → draw_tri/split_tri ×3. São 669 funções no grafo e 16 chamadas por ponteiro fora dele |
| RAM livre para a pilha | **590 KB** |
| Medido no emulador até o quadro 240 | **3112 bytes** (bate com o estático) |

## Prova

- **STACKTEST** (gate `emulator`): uma função que escreve 8 KB de pilha tem de baixar a marca em pelo menos 8 KB. A medida rápida (a do painel) tem de concordar com a completa, e tem de sobrar pelo menos 16 KB.
- **Gate `pilha`:** compila uma cópia limpa e exige que o `ps1cli pilha` aprove.
- **`StackCheckTests`:**
  - o pior caminho;
  - `static` com o mesmo nome em dois arquivos;
  - recursão sem declaração (reprova) e declarada (conta N vezes);
  - a declaração com `#define`;
  - o projeto de verdade e a regra de peso.
