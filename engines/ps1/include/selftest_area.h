#ifndef SELFTEST_AREA_H
#define SELFTEST_AREA_H

#include <stdint.h>

/* 04/12/2026: os 16 KB comuns aos autotestes, que rodam um de cada vez (definidos no character.c). Inteira, é a área
 * do main_autotestes (o s_teste_area: o SKYTEST, o HUDTEST, o DIARIOTEST, o IMPACTTEST). Os primeiros 8 KB são o
 * retorno de um pedaço de 64x64 da VRAM (o SHADOWBLOBTEST, o SPRITETEST, o rastro da tela) e os 4 KB seguintes a OT de
 * 1024 de quem desenha fora da tela. Cada um tinha a sua: o build de teste perdia 12 KB de pilha (o STACKTEST pede 16). */
extern uint32_t g_SelfTestArea[4096];
#define g_SelfTestReadback (*(uint32_t(*)[64 * 64 / 2]) & g_SelfTestArea[0])
#define g_SelfTestOt (*(uint32_t(*)[1024]) & g_SelfTestArea[64 * 64 / 2])

#endif
