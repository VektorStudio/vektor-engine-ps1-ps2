/*
 * PS2 ENGINE - EMPACOTAMENTO COMPACTO DE VERTICES (CLEAN-ROOM, ESTILO STREAMING VIF1)
 *
 * Reduz o custo de malhas estaticas em RAM e DMA:
 *   - Padrao: float pos[4] (16B) + float nrm[4] (16B) + float cor[4] (16B) + float uv[4] (16B) = 64 bytes/vertice
 *   - Compacto: int16 pos[3] (6B) + int16 nrm[3] Q15 (6B) + uint8 cor[4] (4B) + int16 uv[2] Q12 (4B) = 20 bytes/vertice
 *     (-68.75% de RAM e banda DMA por vertice!)
 */
#ifndef PS2_VERT_COMPACTO_H
#define PS2_VERT_COMPACTO_H

#include <stdint.h>

typedef struct {
    int16_t  px, py, pz;     /* escala definida pelo usuario (ex.: 1024 = 1 m -> +/-32 m com precisao ~1 mm) */
    int16_t  nx, ny, nz;     /* normal unitaria em Q15 (32767 = 1.0) */
    uint8_t  r, g, b, a;     /* cor 0..255 (128 = 1.0 no GS) */
    int16_t  u, v;           /* UV em Q12 (4096 = 1.0, alcance -8..+8 tiling) */
} VertCompacto20;

_Static_assert(sizeof(VertCompacto20) == 20, "VertCompacto20 deve ter exatamente 20 bytes");

void VertCompacto_Empacotar(const float pos[3], const float nrm[3], const uint8_t cor[4], const float uv[2],
                            float escala_pos, VertCompacto20 *out);
void VertCompacto_Desempacotar(const VertCompacto20 *in, float inv_escala_pos,
                               float pos[3], float nrm[3], uint8_t cor[4], float uv[2]);

/* Autoteste VERTCOMPACTOTEST: ida-e-volta com precisao <= 2mm / normal <= 0.002 / economia > 65%. */
int  VertCompacto_Teste(char *msg, int max);

#endif
