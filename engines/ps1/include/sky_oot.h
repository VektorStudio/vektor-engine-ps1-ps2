/**
 * ==============================================================================
 * PS1 ENGINE - CÉU ESTILO OCARINA OF TIME & CICLO DIA/NOITE (SKY_OOT)
 * ==============================================================================
 * Skybox rotativo com 4 lados + espelhamento abaixo do horizonte + topo com
 * nuvens, Sol com transição Daytime -> Evening + lens flare, Lua noturna,
 * estrelas piscantes e sincronização de neblina/luz direcional da sala.
 * Restrições: Zero Float, Zero Malloc, 100% ponto fixo compatível com MIPS R3000A.
 * ==============================================================================
 */

#ifndef SKY_OOT_H
#define SKY_OOT_H

#include <stdint.h>
#include <psxgte.h>
#include "world_rooms.h"

#define SKY_OOT_CYCLE     (1u << 0) /* Ciclo contínuo de 24h conforme sky_oot_day_secs */
#define SKY_OOT_CLOUDS    (1u << 1) /* Skybox cúbico com nuvens rotativas + espelho no horizonte */
#define SKY_OOT_SUNMOON   (1u << 2) /* Sol (Day->Evening + lens flare) e Lua oposta no arco celeste */
#define SKY_OOT_SYNCLIGHT (1u << 3) /* Sincroniza cor distante (neblina) e luz direcional/ambiente */

typedef struct {
    uint8_t zenith[3];
    uint8_t mid[3];
    uint8_t horizon[3];
    uint8_t cloud[3];
    uint8_t sun_col[3];
    uint8_t amb_col[3];
    uint8_t evening_blend; /* 0..255 */
    uint8_t star_alpha;    /* 0..255 */
    uint8_t sun_alpha;     /* 0..255 */
    uint8_t moon_alpha;    /* 0..255 */
    SVECTOR sun_dir;       /* Q12, apontando DO centro PARA o Sol (Y < 0 = acima do horizonte) */
    SVECTOR moon_dir;      /* Q12, oposto ao Sol */
    SVECTOR light_dir;     /* Q12, direção principal para iluminação */
} SkyOotSample;

/* Chamado na entrada de uma sala (reseta estado ou mantém o relógio contínuo em cadeias externas). */
void SkyOot_EnterRoom(const RoomDefinition *room);

/* Avança o relógio do dia, giro do skybox e aplica luz/neblina dinâmica se SKY_OOT_SYNCLIGHT estiver ativo. */
void SkyOot_Tick(const RoomDefinition *room, uint32_t vblanks);

/* Amostra determinística das cores e direções celestes para uma hora u16 (0..65535 = 00:00..24:00). */
void SkyOot_SampleTime(uint16_t time_u16, SkyOotSample *out);

/* Força uma hora manualmente (0..65535 = 00:00..24:00), útil para autotestes e scripts. */
void SkyOot_SetTime(uint16_t time_u16);
uint16_t SkyOot_CurrentTime(void);

/* Desenha o skybox OoT na entrada do fundo da OT (atrás de toda a geometria 3D). */
uint32_t SkyOot_Draw(const RoomDefinition *r, const MATRIX *v, uint32_t *ot, uint32_t ot_len,
                     uint8_t *pool, uint32_t *off, uint32_t pool_size);
int SkyOot_SelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size, char *msg);

#endif /* SKY_OOT_H */
