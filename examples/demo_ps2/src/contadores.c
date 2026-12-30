/* Os contadores de desempenho do EE (ver contadores.h). */
#include "contadores.h"

#include <stdio.h>
#include <stdlib.h>
#ifndef CONT_PC
#include <kernel.h> /* FlushCache (o laço do cache de dados do CONTADORESTEST) */
#endif

static u32 s_ciclos, s_cache;

/* FR5: o rodízio (ver contadores.h) */
static const int s_pares[CONT_PARES][2] = {
    { CONT_CICLOS, CONT_COMPLETADA }, { CONT_DESVIO, CONT_DESVIO }, { CONT_LOAD_STORE, CONT_LOAD_STORE }, { CONT_CACHE, CONT_CACHE },
};
#define CONT_VOLTA 60 /* quadros de cada par numa volta */
static int s_par;
static u32 s_soma[CONT_PARES][2], s_n[CONT_PARES], s_media[CONT_PARES][2];
static int s_tem_media;

int Cont_Medias(u32 media[CONT_PARES][2])
{
    for (int p = 0; p < CONT_PARES; p++) {
        media[p][0] = s_media[p][0];
        media[p][1] = s_media[p][1];
    }
    return s_tem_media;
}

/* soma o par contado neste quadro e passa para o próximo; fechada a volta, guarda as médias (a soma de 60 quadros cabe
 * em 32 bits: um quadro tem menos de 5 milhões de ciclos) */
static void Rodizio_Anotar(u32 a, u32 b)
{
    s_soma[s_par][0] += a;
    s_soma[s_par][1] += b;
    s_n[s_par]++;
    if (s_par == 0) s_ciclos = a;
    if (s_par == 3) s_cache = b;
    if (s_par == CONT_PARES - 1 && s_n[s_par] >= CONT_VOLTA) {
        for (int p = 0; p < CONT_PARES; p++) {
            s_media[p][0] = s_n[p] ? s_soma[p][0] / s_n[p] : 0;
            s_media[p][1] = s_n[p] ? s_soma[p][1] / s_n[p] : 0;
            s_soma[p][0] = s_soma[p][1] = 0;
            s_n[p] = 0;
        }
        s_tem_media = 1;
    }
    s_par = (s_par + 1) % CONT_PARES;
}

void Cont_Guardar(u32 ciclos, u32 cache)
{
    s_ciclos = ciclos;
    s_cache = cache;
}

void Cont_Ultimo(u32 *ciclos, u32 *cache)
{
    *ciclos = s_ciclos;
    *cache = s_cache;
}

u32 Cont_Pccr(int evento0, int evento1)
{
    return (1u << 31) | ((u32)(evento1 & 31) << 15) | (0xFu << 11) | ((u32)(evento0 & 31) << 5) | (0xFu << 1);
}

#ifndef CONT_PC /* o teste da conta do PCCR no PC (gcc do PC) não tem o COP0 */
void Cont_Comecar(int evento0, int evento1)
{
    u32 c = Cont_Pccr(evento0, evento1);
    __asm__ volatile("mtps $zero, 0\n\tsync.p\n\t"
                     "mtpc $zero, 0\n\tmtpc $zero, 1\n\tsync.p\n\t"
                     "mtps %0, 0\n\tsync.p" ::"r"(c));
}

void Cont_Parar(u32 *pcr0, u32 *pcr1)
{
    u32 a, b;
    __asm__ volatile("mtps $zero, 0\n\tsync.p\n\t"
                     "mfpc %0, 0\n\tmfpc %1, 1"
                     : "=r"(a), "=r"(b));
    *pcr0 = a;
    *pcr1 = b;
}

void Cont_RodizioComecar(void)
{
    Cont_Comecar(s_pares[s_par][0], s_pares[s_par][1]);
}

void Cont_RodizioParar(void)
{
    u32 a = 0, b = 0;
    Cont_Parar(&a, &b);
    Rodizio_Anotar(a, b);
}

u32 Cont_LerPccr(void)
{
    u32 v;
    __asm__ volatile("mfps %0, 0" : "=r"(v));
    return v;
}

static u32 Relogio(void)
{
    u32 v;
    __asm__ volatile("mfc0 %0, $9" : "=r"(v));
    return v;
}
#endif

int Cont_Teste(char *msg, int max)
{
    /* 1. o PCCR bit a bit: ciclos no PCR0 e o evento 12 no PCR1 */
    u32 p = Cont_Pccr(CONT_CICLOS, CONT_COMPLETADA);
    int bits = p == 0x8006783Eu && Cont_Pccr(CONT_NADA, CONT_NADA) == 0x8000781Eu && Cont_Pccr(31, 31) == 0x800FFBFEu;
    /* PCR0: 1 << 5 = 0x20 com os modos 0x1E; PCR1: 12 << 15 = 0x60000 com os modos 0x7800 */
#ifdef CONT_PC
    snprintf(msg, (size_t)max, "o PCCR %08X (ciclos e instrucoes completadas) %s; o aparelho nao foi medido (PC)", (unsigned)p, bits ? "certo" : "ERRADO");
    return bits ? 2 : 0;
#else
    /* 2. no aparelho: 20000 voltas de um laço de 4 instruções (+ o desvio) */
    volatile u32 soma = 0;
    u32 c0 = 0, c1 = 0;
    Cont_Comecar(CONT_CICLOS, CONT_COMPLETADA);
    u32 t0 = Relogio();
    for (u32 i = 0; i < 20000; i++) soma += i;
    u32 t1 = Relogio();
    Cont_Parar(&c0, &c1);
    u32 relogio = t1 - t0, pccr = Cont_LerPccr();
    if (c0 == 0 && c1 == 0) {
        snprintf(msg, (size_t)max, "o PCCR %08X %s; o aparelho nao conta (os dois em 0: o emulador nao tem os contadores); relogio %u ciclos no laco",
                 (unsigned)p, bits ? "certo" : "ERRADO", (unsigned)relogio);
        return bits ? 2 : 0;
    }
    /* os ciclos contados batem com o relógio (o Count anda a cada ciclo) com 25% de folga; as instruções completadas
     * passam de 20000 x 4 (o laço tem pelo menos 4 por volta) e não passam de 2 por ciclo; desligado, o PCCR volta sem o CTE */
    int ciclos_ok = c0 > relogio * 3 / 4 && c0 < relogio * 5 / 4 + 1000;
    /* o PCR1 em 0 com o PCR0 contando: o aparelho não conta o evento 12 (o Play! só conta os ciclos, 10/11); um PCR1 que
     * conta tem de dar o certo */
    int instr_nao_conta = c1 == 0, instr_ok = instr_nao_conta || (c1 >= 80000 && c1 <= c0 * 2 + 1000);
    int parado = (pccr >> 31) == 0;
    int ok = bits && ciclos_ok && instr_ok && parado;
    /* FR5 (DT-456): qual contador é o cache de dados no evento 6. Um laço que só erra o cache de dados: lê 1 MB em passos
     * de 64 bytes (cada leitura numa linha nova; o laço inteiro cabe no cache de instrução), depois de esvaziar o cache.
     * O que subir perto de 16384 é o de dados. Só informa: não muda o OK (os emuladores não contam o evento 6). */
    char cache_txt[160] = "sem 1 MB livre para o laco do cache";
    u8 *v = (u8 *)malloc(1u << 20);
    if (v) {
        volatile u32 lido = 0;
        u32 k0 = 0, k1 = 0;
        FlushCache(0);
        Cont_Comecar(CONT_CACHE, CONT_CACHE);
        for (u32 i = 0; i < (1u << 20); i += 64) lido += v[i];
        Cont_Parar(&k0, &k1);
        free(v);
        (void)lido;
        if (k0 == 0 && k1 == 0)
            snprintf(cache_txt, sizeof cache_txt, "evento 6 no laco do cache de dados: 0 e 0 (o aparelho nao conta; a DT-456 fecha no console)");
        else
            snprintf(cache_txt, sizeof cache_txt, "evento 6 no laco do cache de dados (16384 linhas): PCR0 %u, PCR1 %u: o de dados e o %s",
                     (unsigned)k0, (unsigned)k1, k0 > 8000 && k1 < k0 / 8 ? "PCR0" : (k1 > 8000 && k0 < k1 / 8 ? "PCR1" : "INCERTO"));
    }
    snprintf(msg, (size_t)max, "o PCCR %08X %s; laco de 20000 voltas: PCR0 %u ciclos (o relogio %u, %s), PCR1 %u instrucoes completadas (%s); desligado %s; %s",
             (unsigned)p, bits ? "certo" : "ERRADO", (unsigned)c0, (unsigned)relogio, ciclos_ok ? "bate" : "NAO BATE", (unsigned)c1,
             instr_nao_conta ? "o aparelho nao conta o evento 12" : (instr_ok ? "certo" : "ERRADO"), parado ? "sim" : "NAO", cache_txt);
    (void)soma;
    return ok;
#endif
}
