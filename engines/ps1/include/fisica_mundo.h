/**
 * ==============================================================================
 * PS1 ENGINE - FISICA DE CENARIO INTERATIVO
 * ==============================================================================
 * Blocos universais para jogos de acao, plataforma, aventura e puzzles fisicos:
 *  - Caixas empurraveis com placa de pressao (emite sinal na VM ao alinhar)
 *  - Plataformas moveis / elevadores que carregam o jogador sobre o topo
 *  - Escadas verticais e agarre automatico de beiradas (ledge climb)
 *  - Volumes de agua com nado, mergulho, flutuacao e barra de oxigenio (O2)
 * ==============================================================================
 */
#ifndef PS1_FISICA_MUNDO_H
#define PS1_FISICA_MUNDO_H

#include <stdbool.h>
#include <stdint.h>
#include "world_rooms.h"

#define CAIXA_MAX  8
#define PLAT_MAX   8
#define ESCADA_MAX 8
#define AGUA_MAX   4

typedef enum {
    FISICA_OBJ_CAIXA = 0,
    FISICA_OBJ_PLATAFORMA = 1,
    FISICA_OBJ_ESCADA = 2,
    FISICA_OBJ_AGUA = 3
} FisicaObjTipo;

typedef struct {
    uint16_t room_id;
    uint8_t  tipo;    /* FisicaObjTipo */
    uint8_t  sinal;   /* sinal emitido pela placa da caixa */
    int16_t  x0, y0, z0;
    int16_t  x1, y1, z1;
    int16_t  hw, hh;  /* meias medidas (ou hw = raio da escada) */
    int16_t  speed;   /* velocidade (plataformas, u/s) */
} RoomFisicaObj;

extern const RoomFisicaObj g_RoomFisicaObjs[] __attribute__((weak));
extern const uint32_t g_RoomFisicaCount __attribute__((weak));

void Fisica_Reset(void);
void Fisica_CarregarDaSala(uint32_t room_id);

/* Caixas empurraveis */
int  Fisica_AddCaixa(int32_t x, int32_t y, int32_t z, int32_t half_w, int32_t half_h,
                     int32_t plate_x, int32_t plate_z, uint8_t plate_signal);
int  Fisica_CaixaCount(void);
bool Fisica_CaixaNaPlaca(int idx);
void Fisica_CaixaPos(int idx, int32_t *x, int32_t *y, int32_t *z);
bool Fisica_TryPush(const RoomDefinition *room, int32_t px, int32_t py, int32_t pz, int32_t dx, int32_t dz);

/* Plataformas moveis (ax..bz = extremos em unidades; speed_ups = unidades por segundo) */
int  Fisica_AddPlataforma(int32_t ax, int32_t ay, int32_t az,
                          int32_t bx, int32_t by, int32_t bz,
                          int32_t half_w, int32_t half_d, int32_t speed_ups);
void Fisica_StepPlataformas(uint32_t dt_ms, int32_t *px, int32_t *py, int32_t *pz, bool *on_plat);
void Fisica_PlatPos(int idx, int32_t *x, int32_t *y, int32_t *z);

/* Escadas e agarre de beirada (Y PS1 negativo para cima: y_top <= y_bottom) */
int  Fisica_AddEscada(int32_t x, int32_t z, int32_t y_bottom, int32_t y_top, int32_t radius);
bool Fisica_UpdateEscada(int32_t *px, int32_t *py, int32_t *pz, int16_t forward_q12, bool jump_pressed, uint32_t dt_ms);
bool Fisica_OnLadder(void);
bool Fisica_TryLedgeGrab(const RoomDefinition *room, int32_t px, int32_t *py, int32_t pz, int16_t yaw);

/* Volumes de agua (surface_y <= bottom_y no eixo Y para baixo) */
int  Fisica_AddAgua(int32_t x0, int32_t z0, int32_t x1, int32_t z1, int32_t surface_y, int32_t bottom_y);
bool Fisica_UpdateAgua(int32_t px, int32_t *py, int32_t pz, int16_t dive_dir_q12, uint32_t dt_ms, int32_t *out_o2_dmg);
int32_t Fisica_Oxygen(void); /* 0..1000 */
bool Fisica_InWater(void);

uint32_t Fisica_Render(const MATRIX *view, uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size);
int FisicaMundo_SelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size, char *msg, int max);

#endif
