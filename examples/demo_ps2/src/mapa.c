#include "mapa.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <unistd.h>
#include <kernel.h>

static unsigned char s_rascunho[MAPA_RASCUNHO] ARENA_NIVEL __attribute__((aligned(64)));

unsigned char *Mapa_Rascunho(void) { return s_rascunho; }

void Mapa_ZerarArena(void) { memset(_arena_nivel, 0, (size_t)(_arena_nivel_fim - _arena_nivel)); }

int Mapa_Teste(char *msg, int max)
{
    u32 fim_bss = (u32)_end_bss, fim = (u32)_end, arena = (u32)_arena_nivel, arena_fim = (u32)_arena_nivel_fim;
    u32 heap_fim = (u32)EndOfHeap() & 0x0FFFFFFFu, topo = (u32)sbrk(0), sp;
    __asm__ __volatile__("move %0, $sp" : "=r"(sp));
    sp &= 0x0FFFFFFFu;
    /* um pedido maior que o que sobra até a arena: o sbrk tem de recusar (o malloc devolve NULL), sem encostar na arena */
    u32 sobra = heap_fim > topo ? heap_fim - topo : 0;
    void *grande = heap_fim == arena ? malloc((size_t)sobra + 256u * 1024u) : 0;
    int recusou = grande == 0;
    free(grande);
    int ok = fim_bss <= fim && fim > MAPA_ELF && fim < arena && arena == MAPA_ARENA_NIVEL && arena_fim <= MAPA_PILHA && heap_fim == arena &&
             sp > arena_fim && sp <= MAPA_RAM && recusou;
    snprintf(msg, (size_t)max, "ELF 0x%07X-0x%07X; heap ate 0x%07X (%u KB, EndOfHeap); arena do nivel 0x%07X-0x%07X (%u de %u KB); pilha em 0x%07X; malloc de %u KB %s",
             (unsigned)MAPA_ELF, (unsigned)fim, (unsigned)heap_fim, (unsigned)((heap_fim > fim ? heap_fim - fim : 0) / 1024u), (unsigned)arena, (unsigned)arena_fim,
             (unsigned)((arena_fim - arena) / 1024u), (unsigned)((MAPA_PILHA - MAPA_ARENA_NIVEL) / 1024u), (unsigned)sp, (unsigned)(sobra / 1024u + 256u),
             heap_fim != arena ? "NAO TESTADO" : (recusou ? "recusado" : "ACEITO"));
    return ok;
}
