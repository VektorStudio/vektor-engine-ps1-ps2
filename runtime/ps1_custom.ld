/*
 * ==============================================================================
 * PS1 ENGINE - CUSTOM LINKER SCRIPT (PSn00bSDK Clean-Room MIPS R3000A)
 * ==============================================================================
 * Mapeamento de memória:
 * - Base da RAM em 0x80010000 (preserva os primeiros 64 KB para o Kernel PS1)
 * - Scratchpad (.scratchpad) em 0x1F800000 (1 KB Fast SRAM interna da CPU)
 * - Trava estrita contra estouro dos 2048 KB de RAM física do console
 * ==============================================================================
 */

OUTPUT_FORMAT("elf32-littlemips")
OUTPUT_ARCH(mips:3000)
ENTRY(_start)

MEMORY {
    ram        (rwx) : ORIGIN = 0x80010000, LENGTH = 2M - 0x10000
    scratchpad (rw)  : ORIGIN = 0x1F800000, LENGTH = 1K
}

SECTIONS {
    .text : {
        _text_start = .;
        *(.init)
        *(.text*)
        *(.fini)
        _text_end = .;
    } > ram

    .rodata : {
        _rodata_start = .;
        *(.rodata*)
        _rodata_end = .;
    } > ram

    .data : {
        _data_start = .;
        KEEP(*(.data._ramsize))
        KEEP(*(.data._stacksize))
        *(.data*)
        _data_end = .;
    } > ram

    /* Seções small data e ponteiro global _gp */
    HIDDEN(_gp = ALIGN(16) + 0x7ff0);
    .sdata : {
        _sdata_start = .;
        KEEP(*(.sdata))
        KEEP(*(.sdata*))
        _sdata_end = .;
    } > ram

    .bss (NOLOAD) : {
        _bss_start = .;
        __bss_start = .;
        /* Small BSS primeiro, colado ao .sdata: precisa ficar a +-32 KB de _gp (acesso R_MIPS_GPREL16).
         * Com o .sbss depois de buffers grandes (OT/primitivas), o link falhava com "relocation truncated". */
        *(.sbss*)
        *(.scommon*)
        *(.bss*)
        *(COMMON)
        . = ALIGN(4);
        _bss_end = .;
    } > ram

    /* Seção Scratchpad (Fast SRAM interna de 1024 bytes em 0x1F800000) */
    .scratchpad : AT(0x1F800000) {
        _scratchpad_start = .;
        *(.scratchpad*)
        _scratchpad_end = .;
    } > scratchpad

    /* Trava automática de silício: bloqueia compilação se a memória exceder 2048 KB */
    ASSERT(_bss_end <= 0x80200000, "ERRO CRITICO DE SILICIO: Estouro de RAM! O binario excedeu o limite fisico de 2048 KB (2 MB) do PS1!")
    ASSERT((_scratchpad_end - _scratchpad_start) <= 1024, "ERRO CRITICO: Estouro de Scratchpad! A secao .scratchpad excedeu o limite fisico de 1024 bytes!")

    /DISCARD/ : {
        *(.comment)
        *(.note*)
        *(.pdr)
        *(.mdebug*)
    }
}
