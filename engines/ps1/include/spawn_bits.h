/*
 * PS1 ENGINE - os bits dos spawns "uma vez só" (item 48d): os inimigos já vencidos que não voltam. O combate
 * (game_combat.c) liga os bits; o save (memcard.c, bloco SPWN) grava e devolve; o jogo novo (interaction.c) zera.
 * À parte do game_combat.h para o save não puxar os cabeçalhos da GTE.
 */
#ifndef SPAWN_BITS_H
#define SPAWN_BITS_H

#include <stdint.h>

#define COMBAT_SPAWN_WORDS 2   /* 64 inimigos "uma vez só" no jogo (WorldBuilder.MaxSpawnOnceBits) */

void Combat_SpawnBits(uint32_t out[COMBAT_SPAWN_WORDS]);
void Combat_SetSpawnBits(const uint32_t in[COMBAT_SPAWN_WORDS]); /* NULL = zera (jogo novo) */

#endif /* SPAWN_BITS_H */
