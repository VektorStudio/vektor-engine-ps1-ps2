/*
 * PILHA: marca d'água (ver include/stack_guard.h).
 */
#include "stack_guard.h"

#define STACK_MARK 0x5A5AA5A5u
#define STACK_GAP  512u   /* não pinta os últimos bytes perto do $sp de agora (a própria chamada usa) */
#define STACK_SLACK 1024u /* a busca rápida olha 1 KB abaixo do fundo: um quadro de função nem sempre escreve tudo */

extern char _bss_end[];

static uint32_t s_low; /* o endereço mais baixo que a pilha já apagou (0 = não pintou) */

static uint32_t bottom(void) {
    return ((uint32_t)_bss_end + 15u) & ~15u;
}

void Stack_Paint(void) {
    uint32_t sp;
    __asm__ volatile("move %0, $sp" : "=r"(sp));
    volatile uint32_t *w = (volatile uint32_t *)bottom();
    volatile uint32_t *end = (volatile uint32_t *)((sp - STACK_GAP) & ~3u);
    while (w < end) *w++ = STACK_MARK;
    s_low = (uint32_t)end;
}

uint32_t Stack_FreeBytes(void) {
    return STACK_TOP - bottom();
}

uint32_t Stack_UsedBytesFull(void) {
    if (s_low == 0) return 0;
    const volatile uint32_t *w = (const volatile uint32_t *)bottom();
    const volatile uint32_t *end = (const volatile uint32_t *)s_low;
    while (w < end && *w == STACK_MARK) w++;
    s_low = (uint32_t)w;
    return STACK_TOP - (uint32_t)w;
}

uint32_t Stack_UsedBytes(void) {
    if (s_low == 0) return 0;
    uint32_t a = s_low, b = bottom();
    /* desce enquanto achar palavra apagada dentro da folga abaixo do fundo atual */
    for (;;) {
        uint32_t found = 0;
        for (uint32_t p = a; p > b && a - p < STACK_SLACK; p -= 4u) {
            if (*(const volatile uint32_t *)(p - 4u) != STACK_MARK) found = p - 4u;
        }
        if (!found) break;
        a = found;
    }
    s_low = a;
    return STACK_TOP - a;
}
