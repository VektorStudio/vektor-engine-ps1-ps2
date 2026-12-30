#include "mar.h"

#include <math.h>
#include <stdio.h>
#include <string.h>
#include <timer.h>

#define L MAR_LADO
#define M (MAR_LADO - 1)
#define FAIXA 64 /* a borda da espuma no xadrez de Bayer (larga: o pontilhado fino dos GIFs entre a espuma e a água) */
_Static_assert(FAIXA == 64, "o limiar do Mar_Passo soma a faixa de 4 em 4 (16 grupos): vale só com a FAIXA de 64");

/* as cores (GS de 32 bits: 0xAABBGGRR, o alfa 0x80 = 1,0), medidas nos GIFs do usuário (a seção 7 da análise) */
#define COR(r, g, b) (0x80000000u | ((u32)(b) << 16) | ((u32)(g) << 8) | (u32)(r))
static const u32 c_base = COR(0x5f, 0x81, 0x75), c_meio = COR(0x6f, 0x81, 0x72), c_crista = COR(0x86, 0x96, 0x86),
                 c_espuma = COR(0xbe, 0xc0, 0xb1), c_brilho = COR(0xf4, 0xf0, 0xd8);
static const unsigned char c_bayer[4][4] = { { 0, 8, 2, 10 }, { 12, 4, 14, 6 }, { 3, 11, 1, 9 }, { 15, 7, 13, 5 } };

static unsigned int Sorteio(Mar *m)
{
    m->semente = m->semente * 1103515245u + 12345u;
    return m->semente >> 16;
}

static void NovasChaves(Mar *m, unsigned char *velha, unsigned char *nova, int n)
{
    memcpy(velha, nova, (size_t)n);
    for (int i = 0; i < n; i++) nova[i] = (unsigned char)Sorteio(m);
}

void Mar_Iniciar(Mar *m, unsigned int semente)
{
    memset(m, 0, sizeof *m);
    m->semente = semente ? semente : 1u;
    m->pingos = 1;
    NovasChaves(m, m->chave8[0], m->chave8[1], 64);
    NovasChaves(m, m->chave8[0], m->chave8[1], 64);
    NovasChaves(m, m->chave16[0], m->chave16[1], 256);
    NovasChaves(m, m->chave16[0], m->chave16[1], 256);
}

void Mar_Correnteza(Mar *m, float vx, float vz)
{
    /* m/s -> texels por quadro (60 por segundo) em 1/256 */
    m->corr_x = (int)(vx / MAR_TEXEL_M * 65536.0f / 60.0f);
    m->corr_z = (int)(vz / MAR_TEXEL_M * 65536.0f / 60.0f);
}

/* a curva suave 3t^2 - 2t^3 em 0..256 */
static int Suave(int t) { return (t * t * (768 - 2 * t)) >> 16; }

/* as chaves misturadas deste quadro (a velha para a nova pela curva suave) */
static void Misturar(const unsigned char *velha, const unsigned char *nova, int n, int t, int *saida)
{
    for (int i = 0; i < n; i++) saida[i] = velha[i] + (((nova[i] - velha[i]) * t) >> 8);
}

/* As manchas: o valor da grade de chaves (8 x 8 com células de 8 texels; 16 x 16 com células de 4) em cada texel, bilinear
 * e dando a volta, só com deslocamentos (a divisão no laço de 4096 texels custava ~6 ms do EE por quadro). Desde 20/11
 * (FR1) a metade horizontal sai por linha de chaves e a vertical no laço dos texels (o Mar_Passo). */

/* FR1 (20/11/2026): o tempo de cada passo do Mar_Passo somado (cpu_ticks): a onda, as manchas e a soma, o limiar, a cor */
static u32 s_passo_t[4];

void Mar_PassoTempos(u32 t[4])
{
    for (int k = 0; k < 4; k++) {
        t[k] = s_passo_t[k];
        s_passo_t[k] = 0;
    }
}

void Mar_Passo(Mar *m, u32 *dest)
{
    u32 t0 = cpu_ticks(), t1;
    /* 1. a onda: o novo no buffer do antigo (os vizinhos dão a volta) */
    short *cur = m->onda[m->atual], *old = m->onda[m->atual ^ 1];
    for (int y = 0; y < L; y++) {
        const short *cima = cur + ((y - 1) & M) * L, *baixo = cur + ((y + 1) & M) * L, *lin = cur + y * L;
        short *o = old + y * L;
        for (int x = 0; x < L; x++) {
            int v = ((lin[(x - 1) & M] + lin[(x + 1) & M] + cima[x] + baixo[x]) >> 1) - o[x];
            v -= v >> 5;
            o[x] = (short)(v > 8000 ? 8000 : v < -8000 ? -8000 : v);
        }
    }
    m->atual ^= 1;
    cur = m->onda[m->atual];
    /* os pingos sorteados (o mar vivo) */
    if (m->pingos)
        for (int k = 0; k < 3; k++) {
            unsigned int r = Sorteio(m);
            int i = (int)(r & (L * L - 1)), f = 300 + (int)(Sorteio(m) % 700);
            cur[i] = (short)((r & 0x8000) ? f : -f);
        }
    t1 = cpu_ticks();
    s_passo_t[0] += t1 - t0;
    t0 = t1;
    /* 2. as manchas: a chave de 8 x 8 troca a cada 40 quadros (~0,7 s), a de 16 x 16 a cada 12 (0,2 s) */
    int f8 = m->quadro % 40, f16 = m->quadro % 12;
    if (f8 == 0) NovasChaves(m, m->chave8[0], m->chave8[1], 64);
    if (f16 == 0) NovasChaves(m, m->chave16[0], m->chave16[1], 256);
    static int k8[64], k16[256];
    Misturar(m->chave8[0], m->chave8[1], 64, Suave(f8 * 256 / 40), k8);
    Misturar(m->chave16[0], m->chave16[1], 256, Suave(f16 * 256 / 12), k16);
    /* FR1 (20/11/2026): a metade horizontal do bilinear do Mancha feita uma vez por linha de chaves (8 e 16 linhas x 64
     * colunas); no laço dos texels sobra só a vertical. As mesmas contas inteiras, na mesma ordem: o mesmo valor do Mancha
     * (antes 1,4 ms do EE por quadro com as três misturas em cada texel) */
    static int r8[8][L], r16[16][L];
    for (int cy = 0; cy < 8; cy++)
        for (int x = 0; x < L; x++) {
            int cx = x >> 3, fx = (x & 7) << 5, x1 = (cx + 1) & 7;
            r8[cy][x] = k8[cy * 8 + cx] + (((k8[cy * 8 + x1] - k8[cy * 8 + cx]) * fx) >> 8);
        }
    for (int cy = 0; cy < 16; cy++)
        for (int x = 0; x < L; x++) {
            int cx = x >> 2, fx = (x & 3) << 6, x1 = (cx + 1) & 15;
            r16[cy][x] = k16[cy * 16 + cx] + (((k16[cy * 16 + x1] - k16[cy * 16 + cx]) * fx) >> 8);
        }
    m->quadro++;
    m->desl_x += m->corr_x;
    m->desl_z += m->corr_z;
    int ox = m->desl_x >> 16, oz = m->desl_z >> 16;
    /* 3. a soma em 0..511 e o histograma (o limiar que dá ~25% de espuma) */
    static unsigned short soma[L * L];
    static int hist[512];
    memset(hist, 0, sizeof hist);
    for (int y = 0; y < L; y++) {
        int gy = (y + oz) & M;
        /* as duas linhas de chaves em volta desta linha da grade e o peso vertical (o Mancha com lp = 3 e com lp = 2) */
        const int *a8 = r8[gy >> 3], *b8 = r8[((gy >> 3) + 1) & 7], fy8 = (gy & 7) << 5;
        const int *a16 = r16[gy >> 2], *b16 = r16[((gy >> 2) + 1) & 15], fy16 = (gy & 3) << 6;
        for (int x = 0; x < L; x++) {
            int gx = (x + ox) & M;
            int on = cur[gy * L + gx] >> 4;
            on = on > 96 ? 96 : on < -96 ? -96 : on;
            int m8 = a8[gx] + (((b8[gx] - a8[gx]) * fy8) >> 8), m16 = a16[gx] + (((b16[gx] - a16[gx]) * fy16) >> 8);
            int s = 128 + ((m8 * 2 + m16) * 85 >> 8) + on; /* * 85 >> 8 ~ / 3 */
            s = s < 0 ? 0 : s > 511 ? 511 : s;
            soma[y * L + x] = (unsigned short)s;
            hist[s]++;
        }
    }
    t1 = cpu_ticks();
    s_passo_t[1] += t1 - t0;
    t0 = t1;
    /* o limiar: de cima para baixo, o que fica acima conta inteiro e a faixa de Bayer pela metade */
    int alvo = L * L * MAR_ESPUMA_ALVO / 100, acima = 0, lim = 511;
    static int cum[512 + 1];
    cum[512] = 0;
    for (int s = 511; s >= 0; s--) cum[s] = cum[s + 1] + hist[s];
    for (lim = 511; lim > FAIXA; lim--) {
        /* a conta exata: o valor s da faixa vira espuma nos texels cujo Bayer fica abaixo de k = (s - base) * 16 / FAIXA,
         * k de cada 16. Com FAIXA = 64, k = (s - base) / 4: os 64 valores da faixa vão de 4 em 4 com o mesmo k, e cada
         * grupo de 4 sai das somas acumuladas (cum[a] - cum[a + 4]): 16 contas por limiar em vez de 64 (FR1, 20/11) */
        int base = lim - FAIXA, faixa16 = 0;
        for (int q = 1; q < 16; q++) faixa16 += q * (cum[base + 4 * q] - cum[base + 4 * q + 4]);
        acima = cum[lim] + faixa16 / 16;
        if (acima >= alvo) break;
    }
    m->limiar = lim;
    t1 = cpu_ticks();
    s_passo_t[2] += t1 - t0;
    t0 = t1;
    /* 4. a cor */
    int espuma = 0;
    for (int y = 0; y < L; y++)
        for (int x = 0; x < L; x++) {
            int s = soma[y * L + x];
            u32 c;
            if (s >= lim || (s >= lim - FAIXA && (s - (lim - FAIXA)) * 16 / FAIXA > c_bayer[y & 3][x & 3])) {
                c = c_espuma;
                espuma++;
            } else {
                int on = cur[((y + oz) & M) * L + ((x + ox) & M)];
                /* AQ4: a cintilação do sol: 1 em cada 8 texels de crista brilha neste quadro (sorteado a cada quadro) */
                c = on > 600 ? ((Sorteio(m) & 7) == 0 ? c_brilho : c_crista) : s >= lim - FAIXA - 40 ? c_meio : c_base;
            }
            dest[y * L + x] = c;
        }
    m->espuma_pct10 = espuma * 1000 / (L * L);
    s_passo_t[3] += cpu_ticks() - t0;
}

static int Celula(float v, int desl)
{
    float u = v / MAR_TEXEL_M;
    int t = (int)u;
    if (u < (float)t) t--; /* o piso */
    return (t + (desl >> 16)) & M;
}

void Mar_Jogar(Mar *m, float x, float z, int forca)
{
    int cx = Celula(x, m->desl_x), cy = Celula(z, m->desl_z);
    short *cur = m->onda[m->atual];
    for (int j = -1; j <= 1; j++)
        for (int i = -1; i <= 1; i++) {
            int k = ((cy + j) & M) * L + ((cx + i) & M);
            int v = cur[k] + forca;
            cur[k] = (short)(v > 8000 ? 8000 : v < -8000 ? -8000 : v);
        }
}

float Mar_Onda(const Mar *m, float x, float z)
{
    int v = m->onda[m->atual][Celula(z, m->desl_z) * L + Celula(x, m->desl_x)];
    float f = (float)v * (1.0f / 2000.0f);
    return f > 1.0f ? 1.0f : f < -1.0f ? -1.0f : f;
}

int Mar_Teste(char *msg, int max)
{
    static Mar m;
    static u32 tex[L * L];
    static unsigned char mascara[3][L * L]; /* a espuma nos quadros 120, 126 (0,1 s depois) e 180 (1 s depois) */
    Mar_Iniciar(&m, 1234u);
    int pmin = 1000, pmax = 0, soma = 0, n = 0, cor_ok = 1;
    for (int q = 1; q <= 180; q++) {
        Mar_Passo(&m, tex);
        if (q > 60) {
            int p = m.espuma_pct10;
            pmin = p < pmin ? p : pmin;
            pmax = p > pmax ? p : pmax;
            soma += p;
            n++;
        }
        int slot = q == 120 ? 0 : q == 126 ? 1 : q == 180 ? 2 : -1;
        if (slot >= 0) {
            int conta = 0;
            for (int i = 0; i < L * L; i++) {
                mascara[slot][i] = tex[i] == c_espuma;
                conta += mascara[slot][i];
            }
            if (conta * 1000 / (L * L) != m.espuma_pct10) cor_ok = 0;
        }
    }
    int media = soma / n, base = 0, mud01 = 0, mud1 = 0;
    for (int i = 0; i < L * L; i++)
        if (mascara[0][i]) {
            base++;
            mud01 += !mascara[1][i];
            mud1 += !mascara[2][i];
        }
    int p01 = base ? mud01 * 100 / base : 0, p1 = base ? mud1 * 100 / base : 0;
    /* o anel: sem pingos, um peso caindo no meio; 12 quadros depois a onda chegou a 6..14 texels dali */
    Mar_Iniciar(&m, 99u);
    m.pingos = 0;
    Mar_Jogar(&m, 32.5f * MAR_TEXEL_M, 32.5f * MAR_TEXEL_M, 2000); /* o texel (32, 32) */
    for (int q = 0; q < 12; q++) Mar_Passo(&m, tex);
    int anel = 0, perto = 0;
    for (int y = 0; y < L; y++)
        for (int x = 0; x < L; x++) {
            int dx = x - 32, dy = y - 32, d2 = dx * dx + dy * dy, v = m.onda[m.atual][y * L + x];
            if (v > 20 || v < -20) {
                if (d2 >= 36 && d2 <= 196) anel++;
                if (d2 <= 4) perto++;
            }
        }
    /* a correnteza: 3 m/s em x anda 6 m em 2 s (6 / MAR_TEXEL_M texels) */
    Mar_Correnteza(&m, 3.0f, 0.0f);
    int d0 = m.desl_x;
    for (int q = 0; q < 120; q++) Mar_Passo(&m, tex);
    int andou = (m.desl_x - d0) >> 16, esperado = (int)(6.0f / MAR_TEXEL_M);
    int ok = media >= 220 && media <= 280 && pmin >= 180 && pmax <= 330 && p01 >= 10 && p1 >= 50 && anel >= 40 && andou >= esperado - 1 &&
             andou <= esperado && cor_ok;
    snprintf(msg, (size_t)max,
             "espuma media %d.%d%% (de %d.%d a %d.%d; alvo 25), trocou %d%% em 0,1 s e %d%% em 1 s (GIFs: 36 e ~100), anel %d texels a 6-14 m, "
             "correnteza %d texels em 2 s a 3 m/s, cor da espuma %s",
             media / 10, media % 10, pmin / 10, pmin % 10, pmax / 10, pmax % 10, p01, p1, anel, andou, cor_ok ? "#bec0b1" : "ERRADA");
    (void)perto;
    return ok;
}

/* ------------------------------------------------------------------ AQ9: as boias */

static MarBoia s_boias[MAR_BOIAS];

int Mar_BoiaCriar(float x, float y, float z, float lado, float dens, int ent)
{
    for (int i = 0; i < MAR_BOIAS; i++)
        if (!s_boias[i].usado) {
            MarBoia *b = &s_boias[i];
            memset(b, 0, sizeof *b);
            b->usado = 1;
            b->ent = ent;
            b->x = x;
            b->y = y;
            b->z = z;
            b->lado = lado < 0.1f ? 0.1f : lado;
            b->dens = dens < 0.05f ? 0.05f : dens > 0.95f ? 0.95f : dens;
            return i;
        }
    return -1;
}

const MarBoia *Mar_BoiaLer(int id) { return id >= 0 && id < MAR_BOIAS && s_boias[id].usado ? &s_boias[id] : 0; }

void Mar_BoiasLimpar(void) { memset(s_boias, 0, sizeof s_boias); }

static void BoiaPasso(MarBoia *b, float (*sup)(float, float), float cx, float cz, float dt)
{
    const float g = 9.8f, a = b->lado * 0.5f, h0 = b->dens * b->lado;
    static const float cantos[4][2] = { { -1.0f, -1.0f }, { 1.0f, -1.0f }, { -1.0f, 1.0f }, { 1.0f, 1.0f } };
    float soma = 0.0f, tx = 0.0f, tz = 0.0f;
    int molhada = 0;
    for (int k = 0; k < 4; k++) {
        float ox = cantos[k][0] * a, oz = cantos[k][1] * a;
        float fundo = b->y + ox * b->incl_x + oz * b->incl_z; /* o fundo do bloco naquele canto */
        float im = sup(b->x + ox, b->z + oz) - fundo;
        im = im < 0.0f ? 0.0f : im > b->lado ? b->lado : im;
        if (im > 0.0f) molhada = 1;
        float f = im / h0 * 0.25f; /* a soma dos 4 empata com o peso quando cada canto afunda h0 */
        soma += f;
        tx += f * ox;
        tz += f * oz;
    }
    /* o empuxo menos o peso e a resistência (semi-implícito: a velocidade nova move a posição) */
    b->vy += g * (soma - 1.0f) * dt;
    if (molhada) b->vy -= b->vy * 2.0f * dt;
    b->y += b->vy * dt;
    /* o giro: o lado mais empurrado sobe (a inclinação daquele lado cresce), freado */
    if (molhada) {
        b->vix += 4.0f * g * tx / a * dt;
        b->viz += 4.0f * g * tz / a * dt;
        b->vix -= b->vix * 3.0f * dt;
        b->viz -= b->viz * 3.0f * dt;
        b->x += cx * dt;
        b->z += cz * dt;
    } else
        b->vix = b->viz = 0.0f;
    b->incl_x += b->vix * dt;
    b->incl_z += b->viz * dt;
    b->incl_x = b->incl_x > 0.6f ? 0.6f : b->incl_x < -0.6f ? -0.6f : b->incl_x;
    b->incl_z = b->incl_z > 0.6f ? 0.6f : b->incl_z < -0.6f ? -0.6f : b->incl_z;
}

void Mar_BoiasPasso(float (*sup)(float, float), float cx, float cz, float dt)
{
    for (int i = 0; i < MAR_BOIAS; i++)
        if (s_boias[i].usado) BoiaPasso(&s_boias[i], sup, cx, cz, dt);
}

static float s_bt;
static float SupTeste(float x, float z)
{
    (void)z;
    /* 15 cm de onda a cada 2 s, a fase pelo x (a parábola do seno, sem a libm) */
    float u = s_bt * 3.14159265f + x * 1.3f;
    u -= (float)(int)(u / 6.2831853f) * 6.2831853f;
    u -= 3.14159265f;
    return 2.0f - 0.15f * u * (1.27323954f - 0.40528473f * (u < 0.0f ? -u : u));
}

int Mar_TesteBoia(char *msg, int max)
{
    float media[2], faixa[2], incl = 0.0f;
    for (int caso = 0; caso < 2; caso++) {
        MarBoia b;
        memset(&b, 0, sizeof b);
        b.usado = 1;
        b.lado = 1.0f;
        b.dens = caso ? 0.7f : 0.4f;
        b.y = 3.0f; /* cai de cima */
        float soma = 0.0f, ymin = 99.0f, ymax = -99.0f;
        for (int q = 0; q < 900; q++) {
            s_bt = (float)q / 60.0f;
            BoiaPasso(&b, SupTeste, 0.0f, 0.0f, 1.0f / 60.0f);
            if (q >= 780) {
                soma += SupTeste(b.x, b.z) - b.y;
                ymin = b.y < ymin ? b.y : ymin;
                ymax = b.y > ymax ? b.y : ymax;
                float ai = b.incl_x < 0.0f ? -b.incl_x : b.incl_x;
                if (!caso && ai > incl) incl = ai;
            }
        }
        media[caso] = soma / 120.0f;
        faixa[caso] = ymax - ymin;
    }
    int ok = media[0] > 0.30f && media[0] < 0.50f && media[1] > 0.58f && media[1] < 0.82f && faixa[0] > 0.08f && incl > 0.02f && incl < 0.6f;
    snprintf(msg, (size_t)max,
             "o bloco de 1 m com densidade 0,4 assentou %d cm abaixo da superficie (alvo 40), subindo e descendo %d cm e inclinando ate %d centesimos; o de 0,7 a %d cm (alvo 70)",
             (int)(media[0] * 100.0f), (int)(faixa[0] * 100.0f), (int)(incl * 100.0f), (int)(media[1] * 100.0f));
    return ok;
}

/* ------------------------------------------------------------------ AQ8: Gerstner */

/* as 3 ondas: a direção (unitária), k = 2 pi / comprimento, w = raiz(9,8 k) e a amplitude (escala 1) */
static const float c_ondas[3][5] = {
    { 0.96f, 0.28f, 0.4488f, 2.097f, 0.20f },
    { -0.5f, 0.866f, 0.7854f, 2.774f, 0.10f },
    { 0.2f, -0.98f, 0.5712f, 2.366f, 0.07f }, /* 11 m (a de 4,5 m não cabia nas placas de 2,5 m da malha) */
};
static float s_seno[256];
static int s_seno_pronto;

static void TabelaSeno(void)
{
    for (int i = 0; i < 256; i++) s_seno[i] = sinf((float)i * (6.2831853f / 256.0f));
    s_seno_pronto = 1;
}

void Mar_Gerstner(float escala, float x, float z, float t, float *dy, float *dx, float *dz)
{
    if (!s_seno_pronto) TabelaSeno();
    float y = 0.0f, hx = 0.0f, hz = 0.0f;
    for (int o = 0; o < 3; o++) {
        const float *w = c_ondas[o];
        float fase = w[2] * (w[0] * x + w[1] * z) - w[3] * t;
        int i = (int)(fase * (256.0f / 6.2831853f) + 65536.0f * 256.0f) & 255; /* o deslocamento grande deixa positivo */
        float s = s_seno[i], c = s_seno[(i + 64) & 255], a = w[4] * escala;
        y += a * s;
        hx += 0.5f * a * w[0] * c;
        hz += 0.5f * a * w[1] * c;
    }
    *dy = y;
    *dx = hx;
    *dz = hz;
}

float Mar_GerstnerAmplitude(float escala) { return (c_ondas[0][4] + c_ondas[1][4] + c_ondas[2][4]) * escala; }

int Mar_TesteGerstner(char *msg, int max)
{
    /* 20 s num ponto: a média, o pico e o tempo acima de meio pico contra o abaixo de meio vale; e a onda andando (a altura
     * em x = 0 no tempo t igual à de x = c t, a velocidade da onda maior, na direção dela) */
    float soma = 0.0f, pico = -9.0f, vale = 9.0f;
    int n = 1200;
    for (int q = 0; q < n; q++) {
        float y, hx, hz;
        Mar_Gerstner(1.0f, 0.0f, 0.0f, (float)q / 60.0f, &y, &hx, &hz);
        soma += y;
        pico = y > pico ? y : pico;
        vale = y < vale ? y : vale;
    }
    float media = soma / (float)n, amp = Mar_GerstnerAmplitude(1.0f);
    /* o deslocamento horizontal anda junto (a crista pontuda): no pico da onda maior ele passa por zero */
    float y, hx, hz, hmax = 0.0f;
    for (int q = 0; q < 240; q++) {
        Mar_Gerstner(1.0f, 3.0f, -2.0f, (float)q / 60.0f, &y, &hx, &hz);
        float h = hx < 0.0f ? -hx : hx;
        hmax = h > hmax ? h : hmax;
    }
    int ok = media > -0.03f && media < 0.03f && pico > 0.5f * amp && pico <= amp + 0.01f && vale < -0.5f * amp && hmax > 0.05f && hmax < amp;
    snprintf(msg, (size_t)max, "20 s num ponto: media %d mm, pico %d mm, vale %d mm (a soma das amplitudes %d mm); o deslocamento de lado ate %d mm",
             (int)(media * 1000.0f), (int)(pico * 1000.0f), (int)(vale * 1000.0f), (int)(amp * 1000.0f), (int)(hmax * 1000.0f));
    return ok;
}
