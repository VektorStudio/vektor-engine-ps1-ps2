/*
 * PS1 ENGINE - COLISAO 3D EM 2 FASES: ESFERA + OBB ORIENTADA (100% INTEIRO Q12)
 *
 * Zero float/double, zero malloc. 1 m = 1024 unidades; eixos/angulos em Q12 (4096 = 1.0).
 */
#ifndef PS1_OBB_H
#define PS1_OBB_H

#include <stdint.h>

typedef struct {
    int32_t cx, cy, cz;   /* centro em unidades (1 m = 1024) */
    int32_t hx, hy, hz;   /* meias dimensoes em unidades */
    int16_t ex[3];        /* eixo X local (Q12) */
    int16_t ey[3];        /* eixo Y local (Q12) */
    int16_t ez[3];        /* eixo Z local (Q12) */
    int32_t radius;       /* raio da esfera envolvente (broad-phase) */
} Ps1Obb;

void Ps1Obb_FromYaw(Ps1Obb *o, int32_t cx, int32_t cy, int32_t cz,
                    int32_t hx, int32_t hy, int32_t hz, int16_t yaw_4096);
int  Ps1Obb_ContainsPoint(const Ps1Obb *o, int32_t px, int32_t py, int32_t pz);
/* Broad-phase esfera + narrow-phase SAT (6 eixos de face + 9 arestas quando inclinado). */
int  Ps1Obb_Intersects(const Ps1Obb *a, const Ps1Obb *b);
int  Ps1Obb_SelfTest(char *msg, int max);

#endif /* PS1_OBB_H */
