/**
 * ==============================================================================
 * PS1 ENGINE - TELA DE BOOT DA BIOS DA ENGINE (VEKTOR 32 CLEAN-ROOM)
 * ==============================================================================
 * Exibe uma tela de inicialização autêntica estilo console 32-bit ao ligar o
 * jogo (logo prismático 3D em Gouraud, texto limpo sem marcas da Sony e barra
 * de progresso ao vivo enquanto o CD/SPU/VRAM inicializam), evitando tela preta.
 * ==============================================================================
 */

#ifndef BIOS_BOOT_H
#define BIOS_BOOT_H

#include <stdint.h>
#include <psxgpu.h>

typedef struct {
    DISPENV  *disp;
    DRAWENV  *draw;
    uint32_t *ot[2];
    uint32_t  ot_len;
    uint8_t  *pool[2];
    uint32_t  pool_size;
    uint8_t  *active_buf;
    int16_t   screen_w;
    int16_t   screen_h;
    uint16_t  frame;
    uint8_t   pct;
    uint8_t   active;
    uint8_t   pad_check;
    uint8_t   pad_reserved;
    int       (*skip_fn)(void);
} BiosBootCtx;

void BiosBoot_Begin(BiosBootCtx *ctx, DISPENV *disp0, DRAWENV *draw0,
                    uint32_t *ot0, uint32_t *ot1, uint32_t ot_len,
                    uint8_t *pool0, uint8_t *pool1, uint32_t pool_size,
                    uint8_t *active_buf, int16_t w, int16_t h, int (*skip_fn)(void));
void BiosBoot_Step(BiosBootCtx *ctx, const char *stage_label, uint8_t pct);
int  BiosBoot_Finish(BiosBootCtx *ctx, int autotest_fast);

#endif /* BIOS_BOOT_H */
