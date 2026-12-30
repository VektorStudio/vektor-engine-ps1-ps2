/*
 * ==============================================================================
 * PS1 BARE-METAL RUNTIME - DESVIOS NÃO-LOCAIS (setjmp / longjmp)
 * Conforme Sony PlayStation 1 Run-Time Library 4.6 (LIBREF46 Páginas 2-18 e 2-32)
 * MIPS R3000A Bare-Metal ABI (callee-saved: $s0-$s7, $gp, $sp, $fp, $ra)
 * ==============================================================================
 */

    .set noreorder
    .set noat
    .text
    .align 2

    /* --------------------------------------------------------------------------
     * int setjmp(jmp_buf env)
     * Salva os 12 registradores callee-saved da MIPS ABI no buffer env ($a0):
     *   offset  0: $s0 (r16)       offset 24: $s6 (r22)
     *   offset  4: $s1 (r17)       offset 28: $s7 (r23)
     *   offset  8: $s2 (r18)       offset 32: $gp (r28)
     *   offset 12: $s3 (r19)       offset 36: $sp (r29)
     *   offset 16: $s4 (r20)       offset 40: $fp (r30)
     *   offset 20: $s5 (r21)       offset 44: $ra (r31)
     * Retorna 0 na primeira chamada.
     * -------------------------------------------------------------------------- */
    .globl setjmp
    .type setjmp, @function
    .ent setjmp
setjmp:
    sw      $s0, 0($a0)
    sw      $s1, 4($a0)
    sw      $s2, 8($a0)
    sw      $s3, 12($a0)
    sw      $s4, 16($a0)
    sw      $s5, 20($a0)
    sw      $s6, 24($a0)
    sw      $s7, 28($a0)
    sw      $gp, 32($a0)
    sw      $sp, 36($a0)
    sw      $fp, 40($a0)
    sw      $ra, 44($a0)
    jr      $ra
    move    $v0, $zero
    .end setjmp

    /* --------------------------------------------------------------------------
     * void longjmp(jmp_buf env, int val)
     * Restaura os 12 registradores callee-saved de env ($a0) e desvia para $ra.
     * Regra canónica Sony LIBREF46: se val ($a1) for 0, retorna 1.
     * -------------------------------------------------------------------------- */
    .globl longjmp
    .type longjmp, @function
    .ent longjmp
longjmp:
    bne     $a1, $zero, 1f
    nop
    li      $a1, 1
1:
    lw      $s0, 0($a0)
    lw      $s1, 4($a0)
    lw      $s2, 8($a0)
    lw      $s3, 12($a0)
    lw      $s4, 16($a0)
    lw      $s5, 20($a0)
    lw      $s6, 24($a0)
    lw      $s7, 28($a0)
    lw      $gp, 32($a0)
    lw      $sp, 36($a0)
    lw      $fp, 40($a0)
    lw      $ra, 44($a0)
    jr      $ra
    move    $v0, $a1
    .end longjmp
