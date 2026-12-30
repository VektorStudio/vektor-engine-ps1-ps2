/*
 * ==============================================================================
 * SONY PLAYSTATION 1 - BARE-METAL CANONICAL BOOTSTRAP (crt0_baremetal.s)
 * ==============================================================================
 * MIPS R3000A / LSI CoreWare CW33300 Freestanding Startup Routine
 *
 * Responsabilidades de Silício:
 * 1. Ponto de entrada canónico '_start' alinhado a palavra de 32 bits (4 bytes).
 * 2. Inicialização do registrador $gp (Global Pointer) via símbolo '_gp' do linker.
 * 3. Configuração do ponteiro de pilha $sp no topo seguro da DRAM (0x801FFFF0).
 * 4. Zeramento rápido e seguro das seções .sbss e .bss por palavras inteiras.
 * 5. Flush do Instruction Cache da CPU via chamada de BIOS FlushCache (A0:44h).
 * 6. Salto determinístico para a função main(0, 0).
 * 7. Trava de segurança em laço infinito caso main() retorne acidentalmente.
 * ==============================================================================
 */

.set noreorder
.set noat

.section .text._start, "ax", @progbits
.balign 4
.global _start
.type _start, @function

_start:
    /* 1. Inicializa o registrador global $gp com base no símbolo '_gp' */
    la      $gp, _gp

    /* 2. Inicializa o ponteiro de pilha $sp no topo seguro da DRAM (0x801FFFF0) */
    la      $sp, 0x801FFFF0
    move    $fp, $sp

    /* 3. Zeramento da seção .sbss (small bss) em laço por palavras de 32 bits */
    la      $t0, __sbss_start
    la      $t1, _sbss_end
    beq     $t0, $t1, .Lskip_sbss
    nop

.Lloop_sbss:
    sw      $zero, 0($t0)
    addiu   $t0, $t0, 4
    sltu    $t2, $t0, $t1
    bne     $t2, $zero, .Lloop_sbss
    nop

.Lskip_sbss:

    /* 4. Zeramento da seção .bss principal em laço rápido por palavras */
    la      $t0, __bss_start
    la      $t1, _bss_end
    beq     $t0, $t1, .Lskip_bss
    nop

.Lloop_bss:
    sw      $zero, 0($t0)
    addiu   $t0, $t0, 4
    sltu    $t2, $t0, $t1
    bne     $t2, $zero, .Lloop_bss
    nop

.Lskip_bss:

    /* 5. Invocação de flush de instrução (FlushCache) via BIOS A0:44h */
    jal     FlushCache
    nop

    /* 6. Dispara a rotina principal main(argc=0, argv=0) */
    move    $a0, $zero
    move    $a1, $zero
    jal     main
    nop

    /* 7. Trava de segurança física: loop infinito caso main() retorne */
.Lhang:
    b       .Lhang
    nop

.size _start, . - _start

/* Stub fraco para FlushCache caso psxapi_sys.s não seja linkado */
.weak FlushCache
.type FlushCache, @function
FlushCache:
    li      $t2, 0xa0
    jr      $t2
    li      $t1, 0x44
.size FlushCache, . - FlushCache
