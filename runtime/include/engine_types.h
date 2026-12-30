#ifndef ENGINE_TYPES_H
#define ENGINE_TYPES_H

#include <stdint.h>
#include "math_fix.h"

typedef struct {
    Vec3Fix position;
    Mat3Fix rotation;
    fix16_t scale;
} Transform3D;

typedef struct {
    Vec3Fix min;
    Vec3Fix max;
} BoundingBox3D;

typedef struct {
    int16_t x, y, z, pad;
} VertexQ12;

/* P06 (13/11/2026): eram 6 bytes; num array o 2º elemento começava no byte 6 e uma leitura de 32 bits dele dava
 * exceção de endereço no R3000A. O pad leva a 8 (ninguém usa o TexCoord ainda: nada dependia dos 6) */
typedef struct {
    uint8_t u, v;
    uint16_t clut;
    uint16_t tpage;
    uint16_t pad;
} TexCoord;

_Static_assert(sizeof(TexCoord) == 8, "TexCoord: 8 bytes (P06)");

typedef struct {
    VertexQ12 v0, v1, v2;
    uint8_t u0, v_coord0;
    uint8_t u1, v_coord1;
    uint8_t u2, v_coord2;
    uint8_t clut_idx;
    uint8_t tpage;
    uint32_t color0, color1, color2;
    uint32_t flags;
} TrianglePacket;

_Static_assert(sizeof(VertexQ12) % 4 == 0 && sizeof(TrianglePacket) % 4 == 0 && sizeof(Transform3D) % 4 == 0 &&
               sizeof(BoundingBox3D) % 4 == 0, "os tipos do runtime em múltiplos de 4 (P06)");

#endif // ENGINE_TYPES_H
