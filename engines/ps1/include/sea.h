/*
 * O MAR (bloco AQ, 17/11/2026; a análise em docs/pesquisas/2026-11-16_agua_praia_ps1_ps2.md). O mesmo jeito simples do
 * PS2 (como o fogo do Doom), reduzido: a grade de dois buffers da equação da onda (32 x 32: novo = (soma dos 4 vizinhos
 * >> 1) - antigo, menos novo >> 5), os pingos sorteados, o anel de quem entra ou anda na água (Sea_Splash) e as manchas
 * lentas (chaves 8 x 8 com a curva suave) viram a textura de 32 x 32 em 4 bits, refeita e enviada à VRAM a cada quadro
 * (duas áreas, uma por quadro). A água é OPACA (decisão do usuário: sem transparência no PS1), na paleta azul escura (o
 * padrão) ou ciano, com a espuma pontilhada (~25% pelo limiar do histograma, a borda no xadrez de Bayer) que a sala pode
 * desligar. A textura repete a cada 4 m (texel de 12,5 cm), presa no mundo, e desliza com a correnteza.
 * A textura é refeita em quadros alternados (15 por segundo a 30 fps) e as manchas em meia resolução (o custo da CPU).
 * O desenho: uma grade de 12 x 12 placas de 1 m com o meio 5 m à frente da câmera, no nível do mar, recortada pela área da sala; a cor
 * de cada placa pela neblina da GTE (Atmosphere_FogColor). A sala liga no rooms.json ("mar", WorldSeaDef no Core).
 * SEATEST: a espuma cobre ~25% e muda com o tempo, o anel se espalha, a correnteza desliza e o custo na tela.
 */
#ifndef PS1_SEA_H
#define PS1_SEA_H

#include <stdint.h>
#include <psxgte.h>
#include "world_rooms.h"

/* o mar da sala (na entrada dela; sea[5] = 0: sem mar) */
void Sea_SetRoom(const RoomDefinition *room);
/* 1 = a sala tem mar */
int Sea_Active(void);
/* o nível da superfície em unidades (o y do PS1, negativo = para cima) e se (x, z) está dentro da área */
int32_t Sea_Level(void);
int Sea_Inside(int32_t x, int32_t z);
/* a altura da onda em (x, z), de -1024 a 1024 (Q10: 1024 = a crista mais alta) */
int32_t Sea_Wave(int32_t x, int32_t z);
/*
 * AQ10 (o PS1 reduzido): um passo (1/60 s) do jogador no mar, no lugar do Collision_StepY. Vale com os pés abaixo da
 * superfície (com a onda) ou sem chão embaixo dentro da área (cai do cais na água). O empuxo cresce com o quanto o corpo
 * afundou (empata com a gravidade a 1,3 m: a cabeça fora, subindo e descendo com a onda) até 1,6 G; a resistência freia;
 * dive (o pulo segurado) mergulha até o fundo (o chão da sala embaixo, ou 2 m abaixo do nível sem chão); solto, volta.
 * O espirro (o anel forte) ao cair na água. Devolve 1 quando cuidou do passo (fall fica 0: o jogador não está "no ar").
 */
int Sea_Swim(const RoomDefinition *room, int32_t x, int32_t z, int32_t *foot_y, int32_t *fall, int dive);
/* o passo andando na água: 256 = normal, até 128 (a metade) com o corpo afundado */
int32_t Sea_WalkQ8(int32_t x, int32_t z, int32_t foot_y);
/* a cabeça embaixo d'água e o fôlego (65536 = cheio, acaba em 15 s embaixo, volta em 3 s fora); 1 = afogando (sem fôlego) */
int Sea_Submerged(void);
int Sea_Drowning(void);
/* algo caiu ou mexe na água em (x, z): o anel (forca até ~2000) */
void Sea_Splash(int32_t x, int32_t z, int32_t forca);
/* só anda a água (sem desenhar nem enviar a textura): a foto da sala deixa o mar correr antes */
void Sea_Step(uint32_t vblanks);
/* anda a água e desenha pela vista; devolve quantas primitivas saíram */
uint32_t Sea_Draw(const MATRIX *view, uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size,
                  uint32_t vblanks);
/* a espuma do último quadro em décimos de % */
uint32_t Sea_FoamPct10(void);
/* SEATEST */
void Sea_SelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size);

#endif
