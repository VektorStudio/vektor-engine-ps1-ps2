/**
 * ==============================================================================
 * PS1 ENGINE - MODO 2 JOGADORES LOCAL EM TELA DIVIDIDA (CO-OP E VERSUS)
 * ==============================================================================
 * Gerencia o Jogador 2 usando a porta 2 (ou segundo controle lido por pad_buff),
 * movimento com colisao na sala, disparo (co-op contra inimigos / versus contra P1),
 * camera dedicada para Tela_Dividida(...) e barra de vida propria na metade inferior.
 * ==============================================================================
 */
#ifndef PS1_COOP2P_H
#define PS1_COOP2P_H

#include <stdbool.h>
#include <stdint.h>
#include "world_rooms.h"

#define COOP2P_OFF    0
#define COOP2P_COOP   1
#define COOP2P_VERSUS 2

void Coop2P_SetMode(int mode, int32_t spawn_x, int32_t spawn_y, int32_t spawn_z);
int  Coop2P_Mode(void);
bool Coop2P_Active(void);

void Coop2P_GetPos(int32_t *x, int32_t *y, int32_t *z, int16_t *yaw);
int32_t Coop2P_Health(void);
void Coop2P_DamageP2(int32_t dmg);

/* Atualiza J2 a partir do buffer bruto do controle 2 (ou NULL se desconectado).
 * Em modo COOP2P_VERSUS, out_p1_dmg recebe eventual dano aplicado ao P1. */
void Coop2P_Update(const RoomDefinition *room, const uint8_t *pad2_raw, uint32_t dt_ms,
                   int32_t p1_x, int32_t p1_y, int32_t p1_z, int32_t *out_p1_dmg);
void Coop2P_GetCamera(int32_t out_eye[3], int32_t out_target[3]);
uint32_t Coop2P_RenderHud(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size);
uint32_t Coop2P_RenderPlayer2(const MATRIX *view, uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size);

int Coop2P_SelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size, char *msg, int max);

#endif
