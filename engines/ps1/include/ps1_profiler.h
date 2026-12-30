/**
 * ==============================================================================
 * PS1 ENGINE - PROFILER DE RASTER (TIMER 1 EM HBLANK)
 * ==============================================================================
 * Mede custo em LINHAS DE VARREDURA: o Timer 1 (1F801110h) conta pulsos de Hblank quando o bit 8 (EXTC) do
 * modo está ligado (psx-spx, "Timers"). O SDK já deixa o Timer 1 assim (ResetGraph grava 0500h) e o VSync()
 * depende dele, então este módulo SÓ LÊ o contador: reconfigurar o modo zeraria a contagem e quebraria o VSync.
 *
 * Uma tela NTSC tem 263 linhas por quadro (PAL: 314); 1 linha ~ 63,6 us (NTSC). O contador tem 16 bits: a
 * diferença sem sinal entre duas leituras vale para intervalos de até 65535 linhas (~4 s).
 * ==============================================================================
 */

#ifndef PS1_PROFILER_H
#define PS1_PROFILER_H

#include <stdint.h>
#include <hwregs_c.h>

#define PROFILER_LINES_PER_FRAME_NTSC 263
#define PROFILER_LINES_PER_FRAME_PAL  314

/* Marca o instante atual (em linhas) */
static inline uint16_t Profiler_Mark(void) {
    return TIMER_VALUE(1);
}

/* Linhas de varredura desde a marca */
static inline uint16_t Profiler_GetRasterScanlines(uint16_t mark) {
    return (uint16_t)(TIMER_VALUE(1) - mark);
}

#endif /* PS1_PROFILER_H */
