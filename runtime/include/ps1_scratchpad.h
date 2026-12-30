#ifndef PS1_SCRATCHPAD_H
#define PS1_SCRATCHPAD_H

/**
 * ==============================================================================
 * PS1 ENGINE - SCRATCHPAD D-CACHE E VOLATILE FRAME (SCEE DEV GUIDE V2.9 CAP. 1)
 * ==============================================================================
 * Diretrizes de Silício Sony SCEE v2.9:
 * - Scratchpad RAM: 1 KB Fast SRAM localizada no endereço físico 0x1F800000.
 * - Latência: 0 wait-states (acesso 4x mais veloz que a EDO DRAM principal).
 * - Estrutura volátil de frame: Matriz ativa do GTE (32B), ponteiro OT (4B),
 *   temporários do loop de renderização/física e buffer de vértices imediatos.
 * ==============================================================================
 */

#include <stdint.h>
#include <stddef.h>

#if defined(__GNUC__) && !defined(__clang__) && !defined(_MSC_VER)
#pragma GCC poison float double
#endif

#define PS1_SCRATCHPAD_ADDR       0x1F800000UL
#define PS1_SCRATCHPAD_TOTAL_SIZE 1024UL

/**
 * Matriz GTE ativa de 32 bytes (alinhada a 4 bytes):
 * - Rotação em ponto fixo Q12 (3x3 int16_t = 18 bytes)
 * - Padding de barramento (int16_t = 2 bytes)
 * - Translação em ponto fixo Q16.16 (3x int32_t = 12 bytes)
 */
typedef struct __attribute__((aligned(4))) {
    int16_t r[3][3];
    int16_t pad;
    int32_t t[3];
} Ps1ScratchMatrix;

/**
 * Estrutura volátil de frame alocada na Fast Scratchpad SRAM (1024 bytes exatos).
 */
typedef struct __attribute__((aligned(4))) {
    Ps1ScratchMatrix active_gte_matrix;       /* 32 bytes: Matriz ativa de transformação/câmera */
    uint32_t *active_ot;                       /* 4 bytes: Ponteiro para Ordering Table ativa */
    uint32_t current_ot_size;                  /* 4 bytes: Tamanho/resolução de slots da OT ativa */
    int32_t  frame_temporaries[48];            /* 192 bytes: Variáveis rápidas de física e colisão */
    uint32_t vertex_scratch_buffer[64];        /* 256 bytes: Buffer de vértices imediatos para RTPT */
    /* P20 (13/11/2026): eram 536 B "de expansão segura", mas eram a borda do 1 KB. Agora o livre e a margem separados. */
    uint32_t livre[54];                        /* 216 bytes: livres para um uso novo */
    uint32_t margem[80];                       /* 320 bytes: margem, não usar (a mesma do mapa da auditoria A2) */
} Ps1ScratchpadFrame;

_Static_assert(sizeof(Ps1ScratchpadFrame) == PS1_SCRATCHPAD_TOTAL_SIZE, "o Ps1ScratchpadFrame tem de ter 1024 bytes exatos");

#define PS1_SCRATCHPAD ((volatile Ps1ScratchpadFrame *)(PS1_SCRATCHPAD_ADDR))

static inline volatile Ps1ScratchpadFrame* Ps1Scratchpad_Get(void)
{
    return PS1_SCRATCHPAD;
}

static inline void Ps1Scratchpad_Reset(void)
{
    volatile uint32_t *dst = (volatile uint32_t *)PS1_SCRATCHPAD_ADDR;
    for (uint32_t i = 0; i < (PS1_SCRATCHPAD_TOTAL_SIZE / sizeof(uint32_t)); ++i) {
        dst[i] = 0;
    }
}

static inline void Ps1Scratchpad_SetActiveOt(uint32_t *ot, uint32_t size)
{
    volatile Ps1ScratchpadFrame *sp = Ps1Scratchpad_Get();
    sp->active_ot = ot;
    sp->current_ot_size = size;
}

#endif /* PS1_SCRATCHPAD_H */
