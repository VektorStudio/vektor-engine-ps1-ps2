/**
 * ==============================================================================
 * PS1 ENGINE - SILICON HARDWARE OPTIMIZATIONS & COMPILER LOCKS (TARGET MIPS)
 * ==============================================================================
 * Trava de silício pré-compilador:
 * - Proibição absoluta e envenenamento de tipos flutuantes (#pragma GCC poison)
 * - Posicionamento na Fast SRAM Scratchpad de 1 KB (0x1F800000)
 * - Alinhamento rígido a 4 e 16 bytes para transferências de barramento DMA
 * - Otimização de previsibilidade de saltos de desvio (branch prediction)
 * ==============================================================================
 */

#ifndef PS1_OPT_H
#define PS1_OPT_H

#include <stdint.h>
#include <stddef.h>
#include <stdbool.h>

/*
 * ==============================================================================
 * 1. ENVENENAMENTO E BANIMENTO COMPULSÓRIO DE PONTO FLUTUANTE
 * ==============================================================================
 * Qualquer menção aos tokens de tipo 'float' ou 'double' gerará interrupção
 * fatal imediata do compilador GCC na fase léxica/semântica.
 */
#ifndef __STDC_NO_FLOAT_POISON__
#if defined(__GNUC__) && !defined(__clang__)
#pragma GCC poison float double // ALLOW_FLOAT: Poison directive
#else
#define float  _DO_NOT_USE_FLOAT_ // ALLOW_FLOAT: Poison macro
#define double _DO_NOT_USE_DOUBLE_ // ALLOW_FLOAT: Poison macro
#endif
#endif

/*
 * ==============================================================================
 * 2. ALINHAMENTO DE MEMÓRIA E BARRAMENTO DMA (GPU/SPU/MDEC/CD-ROM)
 * ==============================================================================
 * Canais DMA da PS1 operam exclusivamente em transferências alinhadas a 4 bytes.
 */
#define PS1_ALIGNED4        __attribute__((aligned(4)))
#define ALIGN4              __attribute__((aligned(4)))
#define ALIGN16             __attribute__((aligned(16)))
#define PS1_ALIGNED16       __attribute__((aligned(16)))
#define PS1_PACKED          __attribute__((packed))

#define PS1_ALIGN_PAD(size, align)  (((size) + ((align) - 1)) & ~((align) - 1))
#define PS1_IS_ALIGNED(ptr, align)  (((uintptr_t)(ptr) & ((align) - 1)) == 0)

/*
 * ==============================================================================
 * 3. FAST SCRATCHPAD SRAM (D-CACHE ISOLATION - 1 KILOBYTE)
 * ==============================================================================
 * O silício do R3000A da PS1 possui 1 KB de Data Cache configurável como SRAM
 * estática de alta velocidade (Scratchpad em 0x1F800000).
 */
#define PS1_SCRATCHPAD_ADDR        0x1F800000U
#define PS1_SCRATCHPAD_KSEG0       0x9F800000U
#define PS1_SCRATCHPAD_SIZE        1024U
#define SCRATCHPAD_ADDR            ((void*)0x1F800000)
#define SCRATCHPAD_SIZE            (1024)

#define SCRATCHPAD_ATTR            __attribute__((section(".scratchpad")))
#define PS1_SCRATCHPAD             __attribute__((section(".scratchpad")))
#define PS1_FAST_DATA              __attribute__((section(".scratchpad")))

#define PS1_SCRATCHPAD_PTR         ((uint8_t *)(PS1_SCRATCHPAD_ADDR))
#define PS1_SCRATCHPAD_FAST_PTR    ((uint8_t *)(PS1_SCRATCHPAD_KSEG0))

#define PS1_IS_IN_SCRATCHPAD(addr) \
    ((((uintptr_t)(addr) >= PS1_SCRATCHPAD_ADDR) && ((uintptr_t)(addr) < (PS1_SCRATCHPAD_ADDR + PS1_SCRATCHPAD_SIZE))) || \
     (((uintptr_t)(addr) >= PS1_SCRATCHPAD_KSEG0) && ((uintptr_t)(addr) < (PS1_SCRATCHPAD_KSEG0 + PS1_SCRATCHPAD_SIZE))))

/*
 * ==============================================================================
 * 4. PREDIÇÃO DE BRANCHES E INLINING DE ALTA PERFORMANCE
 * ==============================================================================
 */
#define LIKELY(x)                  __builtin_expect(!!(x), 1)
#define UNLIKELY(x)                __builtin_expect(!!(x), 0)
#define PS1_INLINE                 static inline __attribute__((always_inline))

/*
 * ==============================================================================
 * 5. CONSTANTES FUNDAMENTAIS DE PONTO FIXO (Q12 E Q16.16)
 * ==============================================================================
 * Padrão Q12: 12 bits de fração (4096 = 1.0).
 * Padrão Q16: 16 bits de fração (65536 = 1.0).
 */
typedef int32_t fixed_t;
typedef int32_t fixed16_t;

#define FIXED_SHIFT                12
#define FIXED_ZERO                 0
#define FIXED_HALF                 2048
#define FIXED_ONE                  4096
#define FIXED_TWO                  8192

#define FIXED16_SHIFT              16
#define FIXED16_ZERO               0
#define FIXED16_HALF               32768
#define FIXED16_ONE                65536
#define FIXED16_TWO                131072

/*
 * ==============================================================================
 * 6. INCLUSÃO DA MATEMÁTICA EM PONTO FIXO
 * ==============================================================================
 */
#include "math_fix.h"
#include <stdint.h>

/*
 * Acesso a 32 bits em endereço NÃO alinhado a 4 bytes (dados empacotados de arquivos, cabeçalhos lidos do CD).
 * No R3000A um LW/SW desalinhado gera exceção de endereço (AdEL/AdES); o certo é o par LWL+LWR / SWL+SWR.
 * Usamos uma struct "packed": o GCC emite exatamente esse par (conferido no disassembly) e cuida do atraso de
 * carga do R3000 (o asm inline sugerido nos prompts não cuidava). Little-endian, como a CPU do PS1.
 */
typedef struct __attribute__((packed)) {
    uint32_t v;
} Ps1Unaligned32;

static inline uint32_t Ps1_LoadU32Unaligned(const void *p) {
    return ((const Ps1Unaligned32 *)p)->v;
}

static inline void Ps1_StoreU32Unaligned(void *p, uint32_t v) {
    ((Ps1Unaligned32 *)p)->v = v;
}

#endif /* PS1_OPT_H */
