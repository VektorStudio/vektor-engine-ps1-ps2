/*
 * A marca d'água da pilha do EE (o porte do stack_guard.c do PS1, 07/11/2026): no começo do jogo a parte livre da pilha
 * (de MAPA_PILHA até um pouco abaixo de onde ela está agora) é pintada com uma palavra conhecida; depois, a 1ª palavra
 * que não é mais a marca diz até onde a pilha chegou de verdade. O registro mostra o fundo usado contra o tamanho da
 * pilha (MAPA_RAM - MAPA_PILHA), e o autoteste prova a conta com uma função que gasta uma quantia conhecida.
 */
#ifndef PS2_PILHA_H
#define PS2_PILHA_H

#define PILHA_MARCA 0x50494C48u /* "PILH" */

/* Pinta a parte livre (chame uma vez, cedo no main). */
void Pilha_Pintar(void);
/* Os bytes da pilha já usados no pior momento desde a pintura (do topo da RAM até a palavra mais funda que mudou). */
int Pilha_Usada(void);
/* O tamanho da pilha (bytes). */
int Pilha_Tamanho(void);
/* PILHATEST: pinta, chama uma função que gasta ~16 KB de pilha e confere que o fundo usado cresceu pelo menos isso. */
int Pilha_Teste(char *msg, int max);

#endif
