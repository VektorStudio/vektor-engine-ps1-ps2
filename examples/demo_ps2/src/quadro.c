#include "quadro.h"

#include <stdio.h>
#include <string.h>
#include <timer.h>

/* ver o quadro.h (DT-303) */

#define D1_CHCR ((volatile u32 *)0x10009000)
#define GS_CSR ((volatile u64 *)0x12001000)
#define TICKS_US 295u /* o contador do EE (294,912 MHz) */
#define LUGARES 8

static void (*s_fim)(void);
static volatile int s_voo;
static int s_pronto;
static u32 s_fins, s_no_lugar, s_prontos, s_espera_max;
static u64 s_espera_soma;
static struct {
    const char *arquivo;
    int linha;
    u32 vezes;
} s_lugar[LUGARES];

void Quadro_Enviado(void (*fim)(void))
{
    s_fim = fim;
    s_voo = 1;
}

int Quadro_EmVoo(void) { return s_voo; }

int Quadro_DesenhoPronto(void) { return s_pronto; }

static int Vu1Parada(void)
{
    int st;
    __asm__ __volatile__("cfc2 %0, $vi29" : "=r"(st));
    return !(st & 0x100); /* VBS1 */
}

static void Terminar(void)
{
    /* o desenho já tinha acabado quando o EE chegou? (o DMA da VIF1 parado, a VU1 parada e o FINISH do GS) */
    s_pronto = !(*D1_CHCR & 0x100) && Vu1Parada() && (*GS_CSR & 2);
    s_voo = 0; /* antes do fim: o que ele chama (as esperas do doutor, a troca da tela) não volta para cá */
    u32 t0 = cpu_ticks();
    s_fim();
    u32 us = (cpu_ticks() - t0) / TICKS_US;
    s_fins++;
    s_prontos += (u32)s_pronto;
    s_espera_soma += us;
    if (us > s_espera_max) s_espera_max = us;
}

int Quadro_EsperarDe(const char *arquivo, int linha)
{
    if (!s_voo) return 0;
    int k;
    for (k = 0; k < LUGARES && s_lugar[k].arquivo; k++)
        if (s_lugar[k].linha == linha && strcmp(s_lugar[k].arquivo, arquivo) == 0) break;
    if (k < LUGARES) {
        if (!s_lugar[k].arquivo) {
            s_lugar[k].arquivo = arquivo;
            s_lugar[k].linha = linha;
        }
        s_lugar[k].vezes++;
    }
    Terminar();
    return 1;
}

int Quadro_EsperarNoLugar(void)
{
    if (!s_voo) return 0;
    s_no_lugar++;
    Terminar();
    return 1;
}

void Quadro_Zerar(void)
{
    s_fins = s_no_lugar = s_prontos = s_espera_max = 0;
    s_espera_soma = 0;
    memset(s_lugar, 0, sizeof s_lugar);
}

int Quadro_Relatorio(char *msg, int max)
{
    int n = snprintf(msg, (size_t)max, "%u quadros terminados, %u no lugar do laco, %u com o desenho ja pronto ao chegar; espera media %u us, maior %u us; cedo:",
                     (unsigned)s_fins, (unsigned)s_no_lugar, (unsigned)s_prontos, s_fins ? (unsigned)(s_espera_soma / s_fins) : 0u, (unsigned)s_espera_max);
    int usados[LUGARES] = { 0 }, algum = 0;
    for (int r = 0; r < 4; r++) {
        int m = -1;
        for (int k = 0; k < LUGARES && s_lugar[k].arquivo; k++)
            if (!usados[k] && (m < 0 || s_lugar[k].vezes > s_lugar[m].vezes)) m = k;
        if (m < 0) break;
        usados[m] = 1;
        algum = 1;
        const char *a = strrchr(s_lugar[m].arquivo, '/');
        if (n >= 0 && n < max)
            n += snprintf(msg + n, (size_t)(max - n), " %s:%d x%u", a ? a + 1 : s_lugar[m].arquivo, s_lugar[m].linha, (unsigned)s_lugar[m].vezes);
    }
    if (!algum && n >= 0 && n < max) snprintf(msg + n, (size_t)(max - n), " nenhuma");
    return (int)s_fins;
}
