/* P22 (12/11/2026, a análise Reversa, A11/B14): uma convenção só para as faixas de cache do EE em toda a engine.
 * A ps2sdk recebe o ÚLTIMO byte da faixa (o laço opDCache do kernel.S afeta as linhas com início <= linha <= fim). Com
 * "início + bytes", a linha de 64 bytes logo depois do buffer também entra: no InvalidDCache, que descarta sem gravar, um
 * dado sujo dessa linha (de outro dono) se perde. As duas funções recebem o começo e o tamanho: [ini, ini + bytes).
 * O tools/verify/dma_flush.py (gates docs e ps2) confere que nenhuma chamada direta passa o fim de outro jeito. */
#ifndef PS2_CACHE_H
#define PS2_CACHE_H

#include <kernel.h>

/* a CPU escreveu e o DMA vai ler: grava na RAM o que está sujo no cache */
static inline void Cache_ParaDma(const void *ini, unsigned bytes)
{
    if (bytes) SyncDCache((void *)ini, (unsigned char *)ini + bytes - 1);
}

/* o DMA escreveu e a CPU vai ler: descarta do cache as linhas velhas do buffer */
static inline void Cache_DoDma(void *ini, unsigned bytes)
{
    if (bytes) InvalidDCache(ini, (unsigned char *)ini + bytes - 1);
}

#endif
