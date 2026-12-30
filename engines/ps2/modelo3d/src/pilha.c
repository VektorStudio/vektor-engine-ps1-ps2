#include "pilha.h"
#include "mapa.h"

#include <stdio.h>
#include <tamtypes.h>

static u32 s_ini, s_fim; /* a faixa pintada (endereços; s_ini = o fundo da pilha) */

static u32 Sp(void)
{
    u32 sp;
    __asm__ __volatile__("move %0, $sp" : "=r"(sp));
    return sp & 0x0FFFFFFFu;
}

/* Pinta a parte livre (chame uma vez, cedo no main). */
static void Pilha_Pintar(void)
{
    /* do fundo da pilha até 2 KB abaixo de onde ela está agora (o que a própria função usa fica de fora) */
    s_ini = (u32)MAPA_PILHA;
    s_fim = (Sp() - 2048u) & ~3u;
    if (s_fim <= s_ini) {
        s_fim = s_ini;
        return;
    }
    for (u32 p = s_ini; p < s_fim; p += 4) *(volatile u32 *)p = PILHA_MARCA;
}

int Pilha_Usada(void)
{
    if (s_fim <= s_ini) return 0;
    /* a palavra mais funda que não é mais a marca: a pilha desceu até ela */
    for (u32 p = s_ini; p < s_fim; p += 4)
        if (*(volatile u32 *)p != PILHA_MARCA) return (int)((u32)MAPA_RAM - p);
    return (int)((u32)MAPA_RAM - s_fim);
}

int Pilha_Tamanho(void) { return (int)((u32)MAPA_RAM - (u32)MAPA_PILHA); }

/* gasta n KB de pilha (o volatile não deixa o compilador tirar o vetor) */
static int __attribute__((noinline)) Gastar(int kb)
{
    volatile unsigned char v[16 * 1024];
    for (int i = 0; i < kb * 1024 && i < (int)sizeof v; i += 64) v[i] = (unsigned char)i;
    return v[0] + v[(kb * 1024 - 64) & 0x3FFF];
}

int Pilha_Teste(char *msg, int max)
{
    Pilha_Pintar();
    /* a fundura de agora: o Pilha_Usada daqui conta também os 2 KB que o Pintar deixa sem marca, por isso a conta do
     * gasto parte do $sp e não dele */
    int base = (int)((u32)MAPA_RAM - Sp());
    int antes = Pilha_Usada();
    (void)Gastar(16);
    int depois = Pilha_Usada();
    int ok = s_fim > s_ini && depois >= base + 15 * 1024 && depois <= Pilha_Tamanho();
    if (msg)
        snprintf(msg, (size_t)max, "pintados %u KB; usado antes %d KB, depois de gastar 16 KB %d KB, de %d KB da pilha%s", (unsigned)((s_fim - s_ini) / 1024u),
                 antes / 1024, depois / 1024, Pilha_Tamanho() / 1024, ok ? "" : " (a conta nao bateu)");
    return ok;
}
