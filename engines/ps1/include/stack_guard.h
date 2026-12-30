/*
 * PILHA: quanto o jogo usa de verdade (marca d'água). O crt0 põe o topo da pilha em 0x801FFFF0 e ela desce em direção
 * ao fim das variáveis do jogo (_bss_end). No começo do jogo, Stack_Paint escreve uma marca em toda a RAM livre abaixo
 * da pilha; o que a pilha usar apaga a marca. A medição completa procura, de baixo para cima, a primeira palavra
 * apagada; a rápida desce a partir do último fundo achado (para o painel, sem varrer 600 KB por segundo).
 *
 * O pior caso estático (o grafo de chamadas do GCC, -fcallgraph-info=su) é a checagem do build (gate "pilha", regra
 * de peso do Studio). Ver docs/PILHA.md.
 */
#ifndef STACK_GUARD_H
#define STACK_GUARD_H

#include <stdint.h>

#define STACK_TOP 0x801FFFF0u /* crt0.s */

/* Pinta a RAM livre abaixo da pilha (do fim das variáveis até um pouco abaixo de onde a pilha está agora) */
void Stack_Paint(void);

/* Bytes da RAM livre entre o fim das variáveis e o topo da pilha */
uint32_t Stack_FreeBytes(void);

/* O máximo que a pilha usou desde o Stack_Paint: varredura completa (exata) */
uint32_t Stack_UsedBytesFull(void);

/* O mesmo, rápido: desce a partir do último fundo achado (para o painel a cada segundo) */
uint32_t Stack_UsedBytes(void);

#endif
