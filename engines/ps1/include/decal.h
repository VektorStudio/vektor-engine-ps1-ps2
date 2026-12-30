#ifndef PS1_DECAL_H
#define PS1_DECAL_H

#include <stdint.h>
#include <psxgte.h>

/**
 * Sistema de decals (marcas no chão e nas paredes: manchas, rachaduras, sangue) sem criação dinâmica de modelos.
 * Ponto fixo Q12 (1 metro = 1024 unidades na engine; zero float, zero malloc).
 */
#define DECAL_MAX 48
#define DECAL_OFFSET_U 16

#define DECAL_TIPO_MANCHA 0
#define DECAL_TIPO_TIRO   1
#define DECAL_TIPO_SANGUE 2
#define DECAL_TIPO_PEGADA 3

typedef struct {
    SVECTOR v[4]; /* canto 0=TL, 1=TR, 2=BL, 3=BR em espaço do mundo (ordem POLY_F4) */
    uint8_t r;
    uint8_t g;
    uint8_t b;
    uint8_t semi_trans;
    uint8_t active;
    uint8_t tile;   /* 0..3: quadrante no atlas 2x2 de decals */
    uint8_t pad[2]; /* mantém múltiplo de 4 bytes para cargas lwc2 da GTE */
} Ps1Decal;

_Static_assert(sizeof(Ps1Decal) % 4 == 0, "Ps1Decal deve ser multiplo de 4 bytes para GTE lwc2");

void Decal_Init(void);
void Decal_Clear(void);

/**
 * Adiciona um decal orientado pela normal (nx, ny, nz) em Q12 (4096 = 1.0), com metade do lado `half_size` em unidades.
 * Devolve o índice do slot no ring buffer (0..DECAL_MAX-1) ou -1 se `half_size <= 0`.
 */
int Decal_Add(int32_t x, int32_t y, int32_t z, int16_t nx, int16_t ny, int16_t nz,
              int16_t half_size, uint8_t r, uint8_t g, uint8_t b, uint8_t semi_trans);
int Decal_AddTipo(uint8_t tile, int32_t x, int32_t y, int32_t z, int16_t nx, int16_t ny, int16_t nz,
                  int16_t half_size, uint8_t r, uint8_t g, uint8_t b, uint8_t semi_trans);
void Decal_GetTileUv(uint8_t tile, uint8_t u_base, uint8_t v_base, uint8_t tile_size,
                     uint8_t *u0, uint8_t *v0, uint8_t *u1, uint8_t *v1);
int Decal_AtlasSelfTest(char *msg, int max);

uint32_t Decal_Count(void);

/** Emite os decals ativos como POLY_F4 na Ordering Table. Devolve quantos foram desenhados. */
uint32_t Decal_Draw(const MATRIX *view, uint32_t *ot, uint32_t ot_length,
                    uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size);

/** DECALTEST: insere marcas no chão/parede, testa wraparound e desenho na OT. Devolve 1 se passou. */
int Decal_SelfTest(char *msg);

#endif /* PS1_DECAL_H */
