/**
 * ==============================================================================
 * PS1 ENGINE - MOTOR 2D NATIVO: TILEMAP + PARALLAX 3 CAMADAS + LUTA 2D
 * ==============================================================================
 * Modo 2D completo para jogos estilo plataforma / metroidvania / luta 2D:
 *  - Tilemap 48x15 (tiles 16x16): solido, plataforma passavel por baixo, perigo, moeda, meta
 *  - Fundo em 3 camadas de parallax (ceu POLY_G4 + montanhas/cidade distantes + planos medios)
 *  - Fisica de plataforma (coyote time, pulo variavel, gravidade fixa Q12/px)
 *  - Engine de Luta 2D (1x1 ou vs CPU): Hurtbox/Hitbox/Pushbox por quadro, 3 golpes
 *    (Leve, Forte, Especial c/ Super), defesa em pe/agachado, hitstun, combo, timer e KO
 * ==============================================================================
 */
#ifndef PS1_MOTOR2D_H
#define PS1_MOTOR2D_H

#include <stdbool.h>
#include <stdint.h>

#define MOTOR2D_OFF        0
#define MOTOR2D_PLATAFORMA 1
#define MOTOR2D_LUTA       2

#define M2D_MAP_W  48
#define M2D_MAP_H  15
#define M2D_TILE   16

/* Codigos de tile do mapa 2D */
#define M2D_T_VAZIO  0
#define M2D_T_SOLIDO 1
#define M2D_T_PLATA  2
#define M2D_T_PERIGO 3
#define M2D_T_MOEDA  4
#define M2D_T_META   5

typedef struct {
    int16_t x, y, w, h;
} M2DBox2D;

typedef struct {
    uint8_t startup;
    uint8_t active;
    uint8_t recovery;
    uint8_t damage;
    int16_t hit_dx, hit_dy;
    int16_t hit_w, hit_h;
    int16_t knockback;
    uint8_t stun_frames;
    uint8_t chip;
} M2DFightMove;

typedef struct {
    uint8_t sky_top[3], sky_bot[3];
    uint8_t far_rgb[3], mid_rgb[3];
    uint8_t tiles[M2D_MAP_H][M2D_MAP_W];
} Motor2DMapData;

extern const Motor2DMapData g_Motor2DMap __attribute__((weak));
extern const M2DFightMove   g_Motor2DMoves[3] __attribute__((weak));

void Motor2D_Start(int mode, uint8_t win_flag);
void Motor2D_Stop(void);
int  Motor2D_Mode(void);
bool Motor2D_Active(void);

bool Luta2D_BoxOverlap(M2DBox2D a, M2DBox2D b);
void Motor2D_Step(const uint8_t *pad1_raw, const uint8_t *pad2_raw, uint32_t dt_ms);
void Motor2D_Render(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size);

int Motor2D_SelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size, char *msg, int max);

#endif
