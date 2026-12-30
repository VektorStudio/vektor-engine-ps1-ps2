/*
 * O mapa dos 32 MB da RAM do EE (DT-105; o 2.2 do documento mestre, ajustado: ver docs/ps2/MAPA_DA_ENGINE_PS2.md, "O
 * mapa da memória"). O linkfile da engine (o do ps2sdk com a arena) faz o mapa e confere na hora de montar o ELF:
 *   0x00000000..0x000FFFFF  o kernel do EE (a BIOS);
 *   0x00100000.._end        o ELF: o código, os dados (com os assets embutidos, fora do build do disco) e o bss pequeno;
 *   _end..0x015F7FFF        o heap do newlib (os pacotes do quadro, o packet2, o som, o vídeo, o PACOTE.BIN): o crt0 do
 *                           ps2sdk chama o SetupHeap(_end, _heap_size) e o _heap_size do linkfile acaba na arena;
 *   0x015F8000..0x01FDFFFF  a arena do nível: os vetores grandes do mundo, do Lua e dos testes, fixos (ARENA_NIVEL);
 *   0x01FE0000..0x01FFFFFF  a pilha (os 128 KB do _stack_size).
 * O mapa do documento (o código em 4 MB, a arena em 0x500000) não cabe: o ELF do Farol, com os objetos e os sons
 * embutidos, já tem 6,5 MB de código e dados, e o heap tem de começar no _end (o crt0) e guardar os 2 pacotes do quadro
 * (2 x 5,3 MB), mais que as zonas de 8 + 4 MB do documento.
 */
#ifndef PS2_MAPA_H
#define PS2_MAPA_H

#include <tamtypes.h>

#define MAPA_ELF 0x00100000u
#define MAPA_ARENA_NIVEL 0x015F8000u /* o mesmo endereço do linkfile */
#define MAPA_PILHA 0x01FE0000u
#define MAPA_RAM 0x02000000u

/* põe a variável (sem valor inicial) na arena do nível: fora do bss, no endereço fixo do mapa, zerada pelo main (a seção
 * sem bytes no arquivo: o "@nobits" é o tipo da seção para o montador; o "#" comenta o que o compilador põe depois) */
#define ARENA_NIVEL __attribute__((section(".arena_nivel,\"aw\",@nobits#")))

/* os símbolos do linkfile */
extern char _arena_nivel[], _arena_nivel_fim[], _end_bss[], _end[];

/* O rascunho de 300 KB da arena (alinhado a 64) para o que roda uma vez e nunca junto: o teste do disco, as recargas pela
 * rede (DT-103) e os pacotes de teste do GS; não guarda nada entre um uso e outro (nada de vetor estático no bss: cada KB
 * dele sai do heap, e o Farol usa o heap quase inteiro). */
#define MAPA_RASCUNHO 300000
unsigned char *Mapa_Rascunho(void);
/* Zera a arena do nível (o crt0 só zera o bss); a 1ª coisa do main. */
void Mapa_ZerarArena(void);
/* MAPATEST: o mapa de verdade conferido com o de cima: o ELF termina antes da arena, a arena no endereço do mapa e antes
 * da pilha, o fim do heap (o EndOfHeap do kernel) na arena, a pilha (o $sp) acima da arena e um pedido ao malloc maior
 * que o que sobra no heap recusado. 1 = certo. */
int Mapa_Teste(char *msg, int max);

#endif
