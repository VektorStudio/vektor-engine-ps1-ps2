/*
 * MV8 (28/11/2026): o simulador do mundo que se mexe no PC. O mesmo transito.c do PS2, compilado no gcc do WSL com o
 * ASan e o UBSan (tools/verify/sim_mundo.py), roda 10 minutos de jogo (36.000 quadros de 1/60 s) na cidade de teste do
 * Core (cidade_teste.rua, o Ps2Malha.CidadeDeTeste, conferido pelo Ps2RuasTests) com as 32 vagas cheias, sem emulador.
 * Acusa:
 *  - a batida entre IAs: dois carros a menos de uma largura de carro um do outro;
 *  - o cruzamento travado: um carro parado (abaixo de 0,1 m/s) por mais de 60 s seguidos.
 * Os pedestres (MV5) entram quando a multidão do U2 estiver no main.
 * Uso: sim_transito <cidade.rua> [quadros]. Sai 0 sem batida nem travado.
 */
#include <stdio.h>
#include <stdlib.h>
#include <math.h>
#include "transito.h"

#define TRAVADO (60 * 60)

static unsigned int s_buf[16384];
static int s_parado[TRANSITO_MAX];
static int s_perto[TRANSITO_MAX][TRANSITO_MAX];

int main(int argc, char **argv)
{
    if (argc < 2) { fprintf(stderr, "uso: sim_transito <cidade.rua> [quadros]\n"); return 2; }
    FILE *f = fopen(argv[1], "rb");
    if (!f) { fprintf(stderr, "sem o arquivo %s\n", argv[1]); return 2; }
    int n = (int)fread(s_buf, 1, sizeof s_buf, f);
    fclose(f);
    int quadros = argc > 2 ? atoi(argv[2]) : 36000;
    if (!Transito_Malha(s_buf, n)) { fprintf(stderr, "o RUA1 nao abriu\n"); return 2; }
    static const TransitoParams idm = { 0.73f, 1.67f, 1.6f, 2.0f, 5.0f, 1.8f, 0.8f }; /* os do artigo do IDM */
    Transito_Params(&idm);
    const float j[2] = { 150.0f, 150.0f }, olhar[2] = { 0.0f, 1.0f };
    int batidas = 0, travados = 0, pior = 0, nascidos = 0;
    float andado = 0.0f;
    for (int q = 0; q < quadros; q++) {
        int antes = Transito_Ativos();
        Transito_Povoar(j, olhar, 0.0f, 1000.0f, TRANSITO_MAX);
        nascidos += Transito_Ativos() - antes;
        Transito_Passo();
        for (int i = 0; i < TRANSITO_MAX; i++) {
            const TransitoCarro *a = Transito_Carro(i);
            if (!a) continue;
            andado += a->v / 60.0f;
            s_parado[i] = a->v < 0.1f ? s_parado[i] + 1 : 0;
            if (s_parado[i] > pior) pior = s_parado[i];
            if (s_parado[i] == TRAVADO) {
                travados++;
                printf("TRAVADO: o carro %d na faixa %d (%.1f, %.1f), parado ha 60 s no quadro %d\n", i, a->faixa, (double)a->x, (double)a->z, q);
            }
            for (int k = i + 1; k < TRANSITO_MAX; k++) {
                const TransitoCarro *b = Transito_Carro(k);
                int perto = b && hypotf(a->x - b->x, a->z - b->z) < idm.largura;
                if (perto && !s_perto[i][k]) {
                    batidas++;
                    if (batidas <= 5)
                        printf("BATIDA: os carros %d (faixa %d) e %d (faixa %d) em (%.1f, %.1f) no quadro %d\n", i, a->faixa, k, b->faixa,
                               (double)a->x, (double)a->z, q);
                }
                s_perto[i][k] = perto;
            }
        }
    }
    printf("SIMULADOR: %d quadros (%.1f min de jogo), %d carros nasceram, %.1f km andados; %d batidas, %d travados, o maior parado"
           " %.1f s\n", quadros, (double)quadros / 3600.0, nascidos, (double)andado / 1000.0, batidas, travados, (double)pior / 60.0);
    return batidas || travados ? 1 : 0;
}
