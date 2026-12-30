/**
 * ==============================================================================
 * PS1 ENGINE - TENTÁCULOS PROCEDURAIS ESTILO MORPHA (OOT) EM PONTO FIXO Q12
 * ==============================================================================
 * Zero Float, Zero Malloc: cadeias articuladas com base procedural (sway)
 * + transição suave para pose alvo/bote + espiral fixa (curl) mantendo forma.
 * ==============================================================================
 */

#ifndef TENTACULO_H
#define TENTACULO_H

#include <stdint.h>
#include <psxgte.h>

#define TENT_MAX_NODES 18

typedef enum {
    TENT_SWAY  = 0,
    TENT_LUNGE = 1,
    TENT_CURL  = 2,
    TENT_LIFT  = 3,
    TENT_THROW = 4
} TentaculoEstado;

typedef struct {
    SVECTOR base_pos;          /* raiz fixa em unidades do mundo (1m = 1024) */
    SVECTOR target_pos;        /* alvo em unidades do mundo */
    SVECTOR nodes[TENT_MAX_NODES];
    uint8_t node_count;        /* 6..18 */
    uint8_t estado;            /* TentaculoEstado */
    uint8_t semi;              /* 1 = semitransparente aditivo/meio-a-meio (Morpha) */
    uint8_t freq_q4;           /* 16 = 1.0x */
    int16_t length;            /* unidades (ex.: 4096 = 4m) */
    int16_t amplitude;         /* unidades (ex.: 512 = 0.5m) */
    int16_t r_base;            /* raio da base em unidades */
    int16_t r_tip;             /* raio da ponta em unidades */
    int16_t curl_radius;       /* raio do enrolamento na ponta */
    uint16_t blend_q12;        /* 0..4096 mistura sway <-> pose alvo */
    uint16_t phase;            /* 0..4095 */
    uint8_t col_base[3];
    uint8_t col_tip[3];
} TentaculoInst;

void Tentaculo_Init(TentaculoInst *t, SVECTOR base_pos, SVECTOR target_pos, uint8_t nodes, int16_t length, uint8_t semi);
void Tentaculo_SetState(TentaculoInst *t, TentaculoEstado estado, uint16_t blend_q12);
void Tentaculo_Update(TentaculoInst *t, uint32_t vblanks);
uint32_t Tentaculo_Draw(const TentaculoInst *t, const MATRIX *view, uint32_t *ot, uint32_t ot_len,
                        uint8_t *pool, uint32_t *off, uint32_t pool_size);
int Tentaculo_SelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size, char *msg);

#endif /* TENTACULO_H */
