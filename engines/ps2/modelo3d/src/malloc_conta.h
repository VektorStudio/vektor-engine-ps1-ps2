#ifndef MALLOC_CONTA_H
#define MALLOC_CONTA_H

/*
 * P11 (14/11/2026): a conta das alocações dentro do quadro. O link embrulha o malloc, o calloc, o realloc e o memalign
 * (-Wl,--wrap=..., no Makefile): toda chamada passa por aqui, inclusive as das bibliotecas do ps2sdk. Ligada, cada
 * chamada conta e as primeiras guardam quem chamou (o endereço de volta) e o tamanho; desligada, só segue para o
 * alocador de verdade. O laço do jogo liga a conta depois da carga, e a carga que acontece no meio do jogo (a troca de
 * sala, o vídeo, a fita da demonstração) desliga em volta dela (MallocConta_Pausar).
 */

#include <stddef.h>

#define MALLOC_CONTA_QUEM 32 /* quantos lugares diferentes guardam o endereço (com 8, o Farol enchia no 1º quadro) */

void MallocConta_Ligar(int ligar);
/* a carga no meio do jogo: Pausar devolve o estado de antes, Voltar o repõe (podem se aninhar) */
int MallocConta_Pausar(void);
void MallocConta_Voltar(int antes);
/* as chamadas contadas desde o Ligar; quem[i] e tam[i] das primeiras de cada lugar (até MALLOC_CONTA_QUEM) */
int MallocConta_Total(void);
int MallocConta_Lugares(void *const **quem, const size_t **tam, const int **vezes);

#endif
