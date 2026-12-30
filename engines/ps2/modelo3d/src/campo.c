#include "campo.h"

#include <stdio.h>
#include <string.h>
#include <math.h>
#include <stdlib.h>

static float s_x0 = -16.0f, s_z0 = -16.0f, s_celula = 32.0f / CAMPO_LADO;
static unsigned char s_parede[CAMPO_LADO * CAMPO_LADO];
/* 2 campos (DT-202): os inimigos seguem o pronto (s_uso) enquanto o outro é calculado aos pedaços (Campo_Passo) */
static unsigned short s_dists[2][CAMPO_LADO * CAMPO_LADO];
static signed char s_proxs[2][CAMPO_LADO * CAMPO_LADO]; /* a vizinha (0..7) ou -1 */
static int s_alvos[2] = { -1, -1 }, s_uso;
static unsigned short s_fila[CAMPO_LADO * CAMPO_LADO];
static int s_fila_ini, s_fila_fim, s_alcancadas, s_em_curso;
#define s_alvo s_alvos[s_uso]
#define s_prox s_proxs[s_uso]

static const int DX[8] = { 1, -1, 0, 0, 1, 1, -1, -1 }, DZ[8] = { 0, 0, 1, -1, 1, -1, 1, -1 };

void Campo_Area(float x0, float z0, float lado)
{
    s_x0 = x0;
    s_z0 = z0;
    s_celula = (lado > 1.0f ? lado : 1.0f) / CAMPO_LADO;
    memset(s_parede, 0, sizeof s_parede);
    s_alvo = -1;
    s_em_curso = 0; /* a busca aos pedaços da área de antes não vale mais */
}

static int Celula(float x, float z)
{
    int cx = (int)floorf((x - s_x0) / s_celula), cz = (int)floorf((z - s_z0) / s_celula);
    if (cx < 0 || cz < 0 || cx >= CAMPO_LADO || cz >= CAMPO_LADO) return -1;
    return cz * CAMPO_LADO + cx;
}

void Campo_Paredes(const float (*mins)[3], const float (*maxs)[3], int n, float y0, float y1)
{
    memset(s_parede, 0, sizeof s_parede);
    for (int k = 0; k < n; k++) {
        if (maxs[k][1] < y0 || mins[k][1] > y1) continue; /* acima ou abaixo de quem anda */
        /* só as células perto da caixa (com 1 de folga para cada lado), com o mesmo teste de antes em cada uma: varrer as
         * 4.096 células para cada caixa custava ~4 ms num quadro na ilha do Farol (DT-202) */
        int x_ini = (int)floorf((mins[k][0] - s_x0) / s_celula) - 1, x_fim = (int)floorf((maxs[k][0] - s_x0) / s_celula) + 1;
        int z_ini = (int)floorf((mins[k][2] - s_z0) / s_celula) - 1, z_fim = (int)floorf((maxs[k][2] - s_z0) / s_celula) + 1;
        if (x_ini < 0) x_ini = 0;
        if (z_ini < 0) z_ini = 0;
        if (x_fim > CAMPO_LADO - 1) x_fim = CAMPO_LADO - 1;
        if (z_fim > CAMPO_LADO - 1) z_fim = CAMPO_LADO - 1;
        for (int cz = z_ini; cz <= z_fim; cz++)
            for (int cx = x_ini; cx <= x_fim; cx++) {
                /* a célula (o quadrado dela) encosta na caixa */
                float ax = s_x0 + (float)cx * s_celula, az = s_z0 + (float)cz * s_celula;
                if (ax + s_celula > mins[k][0] && ax < maxs[k][0] && az + s_celula > mins[k][2] && az < maxs[k][2]) s_parede[cz * CAMPO_LADO + cx] = 1;
            }
    }
    s_alvo = -1;
}

/* começa a busca no campo que não está em uso (b) a partir do jogador em (x, z) */
static void Comecar(float x, float z)
{
    int b = s_uso ^ 1, a = Celula(x, z);
    memset(s_proxs[b], -1, sizeof s_proxs[b]);
    for (int i = 0; i < CAMPO_LADO * CAMPO_LADO; i++) s_dists[b][i] = 0xFFFF;
    s_alvos[b] = a;
    s_fila_ini = s_fila_fim = 0;
    s_alcancadas = 0;
    s_em_curso = 1;
    if (a < 0) return;
    s_dists[b][a] = 0;
    s_fila[s_fila_fim++] = (unsigned short)a;
    s_alcancadas = 1;
}

/* até 'orcamento' células da busca do campo b; 1 = acabou (o campo b passa a ser o usado) */
static int Andar(int orcamento)
{
    int b = s_uso ^ 1;
    unsigned short *dist = s_dists[b];
    signed char *prox = s_proxs[b];
    while (s_fila_ini < s_fila_fim && orcamento-- > 0) {
        int c = s_fila[s_fila_ini++], cx = c % CAMPO_LADO, cz = c / CAMPO_LADO;
        for (int v = 0; v < 8; v++) {
            int nx = cx + DX[v], nz = cz + DZ[v];
            if (nx < 0 || nz < 0 || nx >= CAMPO_LADO || nz >= CAMPO_LADO) continue;
            int n = nz * CAMPO_LADO + nx;
            if (s_parede[n] || dist[n] != 0xFFFF) continue;
            /* na diagonal, sem cortar a quina de uma parede */
            if (v >= 4 && (s_parede[cz * CAMPO_LADO + nx] || s_parede[nz * CAMPO_LADO + cx])) continue;
            dist[n] = (unsigned short)(dist[c] + 1);
            /* de n, o caminho vai para c: a vizinha oposta */
            prox[n] = (signed char)(v ^ 1);
            if (v >= 4) prox[n] = (signed char)(v == 4 ? 7 : v == 5 ? 6 : v == 6 ? 5 : 4);
            s_fila[s_fila_fim++] = (unsigned short)n;
            s_alcancadas++;
        }
    }
    if (s_fila_ini < s_fila_fim) return 0;
    s_uso = b;
    s_em_curso = 0;
    return 1;
}

int Campo_Calcular(float x, float z)
{
    Comecar(x, z);
    Andar(CAMPO_LADO * CAMPO_LADO);
    return s_alcancadas;
}

int Campo_Passo(float x, float z, int comecar, int orcamento)
{
    if (!s_em_curso) {
        if (!comecar) return 0;
        Comecar(x, z);
    }
    return Andar(orcamento) ? s_alcancadas : 0;
}

int Campo_EmCurso(void) { return s_em_curso; }

int Campo_Direcao(float x, float z, float *dx, float *dz)
{
    int c = Celula(x, z);
    *dx = *dz = 0.0f;
    if (c < 0 || c == s_alvo || s_prox[c] < 0) return 0;
    int v = s_prox[c], cx = c % CAMPO_LADO + DX[v], cz = c / CAMPO_LADO + DZ[v];
    float tx = s_x0 + ((float)cx + 0.5f) * s_celula, tz = s_z0 + ((float)cz + 0.5f) * s_celula;
    float ex = tx - x, ez = tz - z, l = sqrtf(ex * ex + ez * ez);
    if (l < 1e-6f) return 0;
    *dx = ex / l;
    *dz = ez / l;
    return 1;
}

int Campo_Parede(float x, float z)
{
    int c = Celula(x, z);
    return c >= 0 && s_parede[c];
}

/* ------------------------------------------------------------------ MV6: o caminho até um ponto (o A*) */
static unsigned short s_g[CAMPO_LADO * CAMPO_LADO];
static signed char s_pai[CAMPO_LADO * CAMPO_LADO];
static unsigned int s_heap[CAMPO_LADO * CAMPO_LADO]; /* (f << 12) | célula */
static int s_nheap;

static void HeapPor(unsigned int v)
{
    int i = s_nheap++;
    while (i > 0 && s_heap[(i - 1) / 2] > v) { s_heap[i] = s_heap[(i - 1) / 2]; i = (i - 1) / 2; }
    s_heap[i] = v;
}

static unsigned int HeapTirar(void)
{
    unsigned int r = s_heap[0], v = s_heap[--s_nheap];
    int i = 0;
    for (;;) {
        int f = 2 * i + 1;
        if (f >= s_nheap) break;
        if (f + 1 < s_nheap && s_heap[f + 1] < s_heap[f]) f++;
        if (s_heap[f] >= v) break;
        s_heap[i] = s_heap[f];
        i = f;
    }
    s_heap[i] = v;
    return r;
}

/* a distância de octógono em décimos de célula (10 reto, 14 na diagonal) */
static int Octo(int a, int b)
{
    int dx = abs(a % CAMPO_LADO - b % CAMPO_LADO), dz = abs(a / CAMPO_LADO - b / CAMPO_LADO);
    return dx > dz ? 10 * dx + 4 * dz : 10 * dz + 4 * dx;
}

int Campo_Caminho(float x0, float z0, float x1, float z1, float (*pts)[2], int max, int orcamento)
{
    int a = Celula(x0, z0), b = Celula(x1, z1);
    if (a < 0 || b < 0 || s_parede[b] || max < 1) return 0;
    for (int i = 0; i < CAMPO_LADO * CAMPO_LADO; i++) s_g[i] = 0xFFFF;
    s_g[a] = 0;
    s_pai[a] = -1;
    s_nheap = 0;
    HeapPor(((unsigned int)Octo(a, b) << 12) | (unsigned int)a);
    int achou = 0;
    while (s_nheap > 0 && orcamento-- > 0) {
        unsigned int t = HeapTirar();
        int c = (int)(t & 0xFFFu), cx = c % CAMPO_LADO, cz = c / CAMPO_LADO;
        if ((int)(t >> 12) - Octo(c, b) > s_g[c]) continue; /* uma entrada velha */
        if (c == b) { achou = 1; break; }
        for (int v = 0; v < 8; v++) {
            int nx = cx + DX[v], nz = cz + DZ[v];
            if (nx < 0 || nz < 0 || nx >= CAMPO_LADO || nz >= CAMPO_LADO) continue;
            int n = nz * CAMPO_LADO + nx;
            if (s_parede[n] || (v >= 4 && (s_parede[cz * CAMPO_LADO + nx] || s_parede[nz * CAMPO_LADO + cx]))) continue;
            int g = s_g[c] + (v >= 4 ? 14 : 10);
            if (g >= s_g[n]) continue;
            s_g[n] = (unsigned short)g;
            s_pai[n] = (signed char)v;
            HeapPor(((unsigned int)(g + Octo(n, b)) << 12) | (unsigned int)n);
        }
    }
    if (!achou) return 0;
    /* de volta do fim ao começo, guardando as células onde a direção muda (no s_heap, que acabou; o s_fila é da busca aos
     * pedaços do campo, que pode estar em curso); depois, na ordem do começo ao fim */
    int n = 0, c = b, antes = -2;
    while (c != a) {
        int v = s_pai[c];
        if (v != antes) s_heap[n++] = (unsigned int)c;
        antes = v;
        c = (c / CAMPO_LADO - DZ[v]) * CAMPO_LADO + (c % CAMPO_LADO - DX[v]);
    }
    int k = 0;
    for (int i = n - 1; i >= 0 && k < max; i--, k++) {
        int q = (int)s_heap[i];
        pts[k][0] = s_x0 + ((float)(q % CAMPO_LADO) + 0.5f) * s_celula;
        pts[k][1] = s_z0 + ((float)(q / CAMPO_LADO) + 0.5f) * s_celula;
    }
    if (n <= max) { pts[k - 1][0] = x1; pts[k - 1][1] = z1; } /* o último é o ponto pedido */
    return k;
}

int Campo_Teste(char *msg, int max)
{
    /* a área de 16 m; uma parede em z = 0, de x = -8 a 6 (a passagem de x = 6 a 8); o jogador em (0, 5), quem anda
     * começa em (0, -5), do outro lado */
    Campo_Area(-8.0f, -8.0f, 16.0f);
    const float mn[1][3] = { { -8.0f, 0.0f, -0.3f } }, mx[1][3] = { { 6.0f, 2.0f, 0.3f } };
    Campo_Paredes(mn, mx, 1, 0.0f, 1.8f);
    int alc = Campo_Calcular(0.0f, 5.0f);
    float x = 0.0f, z = -5.0f, maior_x = -1e9f;
    int passos = 0, bateu = 0;
    const float vel = 0.1f;
    for (; passos < 2000; passos++) {
        float dx, dz;
        if (!Campo_Direcao(x, z, &dx, &dz)) break;
        x += dx * vel;
        z += dz * vel;
        if (Campo_Parede(x, z)) bateu++;
        if (x > maior_x) maior_x = x;
    }
    float falta = sqrtf(x * x + (z - 5.0f) * (z - 5.0f));
    /* o caminho em linha reta seria 10 m; pela passagem, ~ 2 x sqrt(36 + 25) = ~15,6 m */
    float andou = (float)passos * vel;
    /* as paredes só pelas células perto de cada caixa (DT-202) contra a varredura de todas as células, como era: 40 caixas
     * de tamanhos e lugares diferentes (algumas passando da área e uma fora dela) */
    static float bmn[40][3], bmx[40][3];
    static unsigned char ref[CAMPO_LADO * CAMPO_LADO];
    for (int k = 0; k < 40; k++) {
        float cxk = -9.7f + 0.53f * (float)k, czk = 8.3f - 0.47f * (float)(k * 7 % 40), l = 0.05f + 0.31f * (float)(k % 9);
        bmn[k][0] = cxk - l;
        bmn[k][1] = 0.0f;
        bmn[k][2] = czk - 0.6f * l;
        bmx[k][0] = cxk + l;
        bmx[k][1] = 2.0f;
        bmx[k][2] = czk + 0.6f * l;
    }
    bmn[39][0] = 30.0f; /* fora da área */
    bmx[39][0] = 31.0f;
    memset(ref, 0, sizeof ref);
    for (int k = 0; k < 40; k++)
        for (int cz = 0; cz < CAMPO_LADO; cz++)
            for (int cx = 0; cx < CAMPO_LADO; cx++) {
                float ax = s_x0 + (float)cx * s_celula, az = s_z0 + (float)cz * s_celula;
                if (ax + s_celula > bmn[k][0] && ax < bmx[k][0] && az + s_celula > bmn[k][2] && az < bmx[k][2]) ref[cz * CAMPO_LADO + cx] = 1;
            }
    Campo_Paredes((const float(*)[3])bmn, (const float(*)[3])bmx, 40, 0.0f, 1.8f);
    int dif = 0, marcadas = 0;
    for (int i = 0; i < CAMPO_LADO * CAMPO_LADO; i++) {
        dif += ref[i] != s_parede[i];
        marcadas += ref[i];
    }
    /* o campo aos pedaços (Campo_Passo, 300 células por vez, DT-202) igual ao de uma vez, e o de antes valendo até o fim */
    static signed char de_vez[CAMPO_LADO * CAMPO_LADO];
    Campo_Calcular(1.5f, -2.0f);
    memcpy(de_vez, s_prox, sizeof de_vez);
    Campo_Calcular(-3.0f, 4.0f);
    int vezes = 0, antes_ok = 1, dif_passo = 0, alc_passo = 0;
    while (!(alc_passo = Campo_Passo(1.5f, -2.0f, vezes == 0, 300)) && vezes < 100) {
        vezes++;
        antes_ok &= s_alvo == Celula(-3.0f, 4.0f); /* no meio da conta os inimigos seguem o campo pronto */
    }
    for (int i = 0; i < CAMPO_LADO * CAMPO_LADO; i++) dif_passo += de_vez[i] != s_prox[i];
    int passo_ok = alc_passo > 0 && dif_passo == 0 && antes_ok && vezes > 1 && s_alvo == Celula(1.5f, -2.0f) && !Campo_EmCurso();
    Campo_Area(-16.0f, -16.0f, 32.0f);
    snprintf(msg, (size_t)max, "grade %dx%d, %d celulas alcancadas; de (0,-5) ate o jogador em (0,5) passando pela passagem (x ate %.2f): %.1f m em %d passos, a %.2f m dele, %d passos em parede; "
             "as paredes de 40 caixas pelas celulas perto: %d diferentes da varredura inteira (%d marcadas); aos pedacos em %d quadros: %d diferentes, o de antes valendo %s",
             CAMPO_LADO, CAMPO_LADO, alc, (double)maior_x, (double)andou, passos, (double)falta, bateu, dif, marcadas, vezes + 1, dif_passo, antes_ok ? "sim" : "NAO");
    return falta < 0.5f && bateu == 0 && maior_x > 6.0f && andou > 12.0f && andou < 20.0f && dif == 0 && marcadas > 100 && passo_ok;
}
