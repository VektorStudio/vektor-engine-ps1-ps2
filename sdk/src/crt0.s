/*
 * ==============================================================================
 * PS1 ENGINE - MIPS R3000A BARE-METAL BOOTSTRAP (crt0.s)
 * ==============================================================================
 * - Inicializa o ponteiro de dados pequenos ($gp = _gp)
 * - Configura o topo da pilha de usuário ($sp = 0x801FFFF0)
 * - Zera a seção .bss (__bss_start até _bss_end)
 * - Transfere o controle de execução para main(0, 0)
 * ==============================================================================
 */

.set noreorder
.set noat

.section .text._start, "ax", @progbits
.global _start
.type _start, @function

_start:
    /* 1. Inicializa o registrador global $gp */
    la      $gp, _gp

    /* 2. Inicializa o registrador de pilha $sp no topo da DRAM (2 MB) */
    la      $sp, 0x801FFFF0
    move    $fp, $sp

    /* 3. Limpa a área de variáveis não-inicializadas (.bss) */
    la      $t0, __bss_start
    la      $t1, _bss_end
    beq     $t0, $t1, 2f
    nop

1:
    sw      $zero, 0($t0)
    addiu   $t0, $t0, 4
    sltu    $t2, $t0, $t1
    bne     $t2, $zero, 1b
    nop

2:
    /* 4. Dispara a rotina principal main */
    move    $a0, $zero
    move    $a1, $zero
    jal     main
    nop

    /* 5. Trava segura de fim de execução */
3:
    b       3b
    nop
