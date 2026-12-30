/*
 * ==============================================================================
 * SONY PLAYSTATION 1 - GTE HARDWARE OPERATIONS (libgte.lib)
 * ==============================================================================
 * Rotinas de baixo nível em Assembly MIPS R3000A para Coprocessador 2 (GTE).
 * Instruções canónicas de hardware: RTPS, RTPT, NCLIP, NCT, DPCT e LZCS.
 * ==============================================================================
 */

.set noreorder
.set noat

.include "gtereg.inc"

.text
.align 2

/* ========================================================================== */
/* gte_rtps_asm: Dispara transformação e projeção de 1 vértice (RTPS)        */
/* ========================================================================== */
.global gte_rtps_asm
.type gte_rtps_asm, @function
gte_rtps_asm:
    cop2    0x0180001           /* Instrução de hardware RTPS (15 ciclos) */
    jr      $ra
    nop

/* ========================================================================== */
/* gte_rtpt_asm: Dispara transformação e projeção em lote de 3 vértices (RTPT)*/
/* ========================================================================== */
.global gte_rtpt_asm
.type gte_rtpt_asm, @function
gte_rtpt_asm:
    cop2    0x0280030           /* Instrução de hardware RTPT (23 ciclos) */
    jr      $ra
    nop

/* ========================================================================== */
/* gte_nclip_asm: Produto vetorial 2D de tela para backface culling (NCLIP)   */
/* Saída: $v0 = valor escalar acumulado em MAC0 (> 0: frente, <= 0: costas)   */
/* ========================================================================== */
.global gte_nclip_asm
.type gte_nclip_asm, @function
gte_nclip_asm:
    /* AU2 (PS1-A02-ERR-008): os códigos do NCLIP, do NCT e do DPCT iguais aos do inline_c.h do SDK (antes 0x0060006,
     * 0x0200020 e 0x02A002A). O NCT estava com o sf = 0 (o bit 19): a cor saía sem o >> 12 e saturava. */
    cop2    0x1400006           /* Instrução de hardware NCLIP (8 ciclos) */
    mfc2    $v0, C2_MAC0        /* Recupera resultado escalar do acumulador MAC0 */
    jr      $ra
    nop

/* ========================================================================== */
/* gte_nct_asm: Iluminação de 3 normais em lote com matriz LLM e cor BK (NCT)*/
/* ========================================================================== */
.global gte_nct_asm
.type gte_nct_asm, @function
gte_nct_asm:
    cop2    0x0D80420           /* Instrução de hardware NCT (30 ciclos) */
    jr      $ra
    nop

/* ========================================================================== */
/* gte_dpct_asm: Depth Cueing analítico de 3 vértices em lote (DPCT)          */
/* ========================================================================== */
.global gte_dpct_asm
.type gte_dpct_asm, @function
gte_dpct_asm:
    cop2    0x0F8002A           /* Instrução de hardware DPCT (17 ciclos) */
    jr      $ra
    nop

/* ========================================================================== */
/* gte_lzcs_asm: Contagem de Zeros à Esquerda em Hardware GTE (LZCS / LZCR)  */
/* Entrada: $a0 = valor a avaliar                                             */
/* Saída:   $v0 = quantidade de zeros à esquerda retornado por LZCR          */
/* ========================================================================== */
.global gte_lzcs_asm
.type gte_lzcs_asm, @function
gte_lzcs_asm:
    mtc2    $a0, C2_LZCS        /* Escreve valor no registrador de entrada LZCS */
    nop
    mfc2    $v0, C2_LZCR        /* Lê contagem do registrador de resultado LZCR */
    jr      $ra
    nop
