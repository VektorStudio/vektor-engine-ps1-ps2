/*
 * ==============================================================================
 * PS1 ENGINE - MIPS R3000A FAST FIXED-POINT MATH (CAPÍTULO 3 - libmath.lib)
 * ==============================================================================
 * Rotinas de baixo nível em Assembly MIPS R3000A sem FPU para o PlayStation 1.
 * Compatível com arquitetura MIPS I (sem instrução clz de MIPS32).
 * ==============================================================================
 */

.set noreorder
.set noat

.text
.align 2

/* ========================================================================== */
/* ps1_math_clz: Contagem de Zeros à Esquerda (Count Leading Zeros)          */
/* Entrada: $a0 = valor de 32 bits                                            */
/* Saída:   $v0 = quantidade de zeros à esquerda (0 a 32)                    */
/* ========================================================================== */
.global ps1_math_clz
.type ps1_math_clz, @function
ps1_math_clz:
    move    $v0, $zero
    beqz    $a0, .Lclz_zero
    nop

    /* Testa metade superior (16 bits) */
    lui     $t0, 0xFFFF
    and     $t1, $a0, $t0
    bnez    $t1, .Lclz_16
    nop
    addiu   $v0, $v0, 16
    sll     $a0, $a0, 16

.Lclz_16:
    /* Testa byte superior (8 bits) */
    lui     $t0, 0xFF00
    and     $t1, $a0, $t0
    bnez    $t1, .Lclz_8
    nop
    addiu   $v0, $v0, 8
    sll     $a0, $a0, 8

.Lclz_8:
    /* Testa nibble superior (4 bits) */
    lui     $t0, 0xF000
    and     $t1, $a0, $t0
    bnez    $t1, .Lclz_4
    nop
    addiu   $v0, $v0, 4
    sll     $a0, $a0, 4

.Lclz_4:
    /* Testa 2 bits superiores */
    lui     $t0, 0xC000
    and     $t1, $a0, $t0
    bnez    $t1, .Lclz_2
    nop
    addiu   $v0, $v0, 2
    sll     $a0, $a0, 2

.Lclz_2:
    /* Testa bit mais significativo */
    lui     $t0, 0x8000
    and     $t1, $a0, $t0
    bnez    $t1, .Lclz_done
    nop
    addiu   $v0, $v0, 1

.Lclz_done:
    jr      $ra
    nop

.Lclz_zero:
    li      $v0, 32
    jr      $ra
    nop

/* ========================================================================== */
/* ps1_math_fast_mul: Multiplicação Inteira Q16.16 em Hardware (MULT MIPS)   */
/* Entrada: $a0 = a_q16, $a1 = b_q16                                          */
/* Saída:   $v0 = (a * b) >> 16                                              */
/* ========================================================================== */
.global ps1_math_fast_mul
.type ps1_math_fast_mul, @function
ps1_math_fast_mul:
    mult    $a0, $a1
    mflo    $t0
    mfhi    $t1
    srl     $t0, $t0, 16
    sll     $t1, $t1, 16
    or      $v0, $t0, $t1
    jr      $ra
    nop

/* ========================================================================== */
/* ps1_math_fast_sqrt: Raiz Quadrada Inteira Bit-a-Bit sem FPU                */
/* Entrada: $a0 = x_q16                                                       */
/* Saída:   $v0 = sqrt(x_q16) em Q16.16                                       */
/* ========================================================================== */
.global ps1_math_fast_sqrt
.type ps1_math_fast_sqrt, @function
ps1_math_fast_sqrt:
    blez    $a0, .Lsqrt_zero
    move    $v0, $zero

    /* Prepara para delegar ao algoritmo estrito de 64 bits em C */
    /* Mantido como ponto de entrada rápido para invocação via ABI */
    j       fix16_sqrt
    nop

.Lsqrt_zero:
    jr      $ra
    move    $v0, $zero

.set reorder
.set at
