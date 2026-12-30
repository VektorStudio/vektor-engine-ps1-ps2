/*
 * PS1 ENGINE - LETTERBOX CINEMATOGRAFICO (DR_AREA + BARRAS) & EFEITOS VRAM VIA MoveImage
 *
 * 100% inteiro (zero float/double, zero malloc).
 *
 * 1) Letterbox (economia real de fillrate da GPU do PS1 sem quebrar sincronismo CRT NTSC/PAL):
 *    - Modo 0: 320x240 cheio (0 px barra, 0% fillrate economizado)
 *    - Modo 1: 320x208 (16 px cima + 16 px baixo, -13.3% fillrate)
 *    - Modo 2: 320x192 (24 px cima + 24 px baixo, -20.0% fillrate)
 *    Emite barras pretas (TILE) no slot 0 da OT e aplica DR_AREA no slot mais distante (OT_LENGTH-1)
 *    para a GPU pular completamente as scanlines cobertas.
 *
 * 2) Efeito MoveImage (ondas, calor, reflexo em pocas d'agua):
 *    Copia faixas horizontais seguras dentro da VRAM (sem sobreposicao origem/destino no mesmo quadro)
 *    com deslocamento senoidal inteiro Q12 (Bhaskara).
 */
#ifndef PS1_FX_VRAM_H
#define PS1_FX_VRAM_H

#include <stdint.h>

#define FX_LETTERBOX_OFF 0u
#define FX_LETTERBOX_208 1u /* 16 px em cima e 16 px embaixo (-13.3% fillrate) */
#define FX_LETTERBOX_192 2u /* 24 px em cima e 24 px embaixo (-20.0% fillrate) */

/* Define e consulta o modo de letterbox ativo (0..2). */
void     FxVram_SetLetterbox(uint8_t mode);
uint8_t  FxVram_GetLetterbox(void);
uint16_t FxVram_LetterboxBarPx(uint8_t mode);
uint16_t FxVram_LetterboxActiveHeight(uint8_t mode);

/* Emite DR_AREA (recorta scanlines externas no slot distante) e barras pretas (slot 0).
 * draw_x/draw_y = origem do DRAWENV ativo (ex.: 0, 0 ou 0, 240). */
uint32_t FxVram_EmitLetterbox(uint32_t *ot, uint32_t ot_length, uint8_t *prim_pool,
                              uint32_t *prim_offset, uint32_t pool_size,
                              int16_t draw_x, int16_t draw_y);

/* Valida retangulos de VRAM e executa copia segura por faixas horizontais com ondulacao senoidal Q12.
 * Garante nao-sobreposicao (origem/destino em regioes distintas da VRAM 1024x512).
 * Devolve o numero de faixas emitidas (0 se invalido ou se houver sobreposicao). */
int      FxVram_MoveImageRipple(int16_t src_x, int16_t src_y,
                                int16_t dst_x, int16_t dst_y,
                                uint16_t w, uint16_t h,
                                uint16_t strip_h, int16_t amp_px, uint16_t phase_4096);

/* Funcao pura para calcular o deslocamento horizontal inteiro da faixa (compartilhada com autoteste). */
int16_t  FxVram_RippleOffset(uint16_t strip_idx, int16_t amp_px, uint16_t phase_4096);

/* Autotestes: LETTERBOXTEST e FXVRAMTEST. Devolvem 1 se passaram. */
int      FxVram_LetterboxSelfTest(char *msg, int max);
int      FxVram_MoveImageSelfTest(char *msg, int max);

#endif /* PS1_FX_VRAM_H */
