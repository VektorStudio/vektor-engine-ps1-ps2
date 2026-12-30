/* Os sons de ambiente (item 49j): ver ambiente.h. */
#include "ambiente.h"
#include "musica.h"
#include "reverb.h"
#include "som.h"
#include "som3d.h"
#include "voz.h"
#include <math.h>
#include <stdio.h>
#include <string.h>

enum { AMB_LIVRE, AMB_ZONA, AMB_PONTO };

typedef struct {
    int tipo;
    const unsigned char *blocos; /* o ADPCM do som (depois do cabeçalho APCM) */
    int n_blocos, taxa;
    float min[3], max[3], pos[3];
    float volume, borda, alcance;
    char reverb[16];
    /* o que toca */
    float alvo_l, alvo_r, l, r;  /* o ganho de cada lado (o alvo do quadro e o de agora) */
    int bloco, ia, h1, h2;
    short am[28];
    unsigned int frac;
    int atual, anterior;
    float ganho_som; /* oclusão acústica gradual (1.0 = livre, < 1.0 = atrás de paredes abafa_som) */
    float lp;        /* o filtro passa-baixa progressivo do ponto abafado */
} Amb;

/* o filtro do ponto atrás da parede (item 52b): um polo, o corte perto de 1 kHz a 24000 Hz (k = 1 - e^(-2 pi 1000 / 24000));
 * escolha da engine, não valor de hardware */
#define AMB_FILTRO_K 0.23f
static int s_amb_rodizio;

static Amb s_a[AMB_MAX];
static float s_geral = 1.0f;
static char s_reverb[16];          /* o reverb pedido pelas zonas agora ("" = o da sala) */
static char s_reverb_sala[16] = "desligado";
static int s_reverb_sala_prof;
static int s_em_teste; /* o AMBTEST fora da linha: não liga o fluxo */
static float s_pico;   /* o maior valor misturado desde o último Amb_Pico */

static int Novo(int som, int tipo)
{
    if (som < 0 || som >= g_SonsCount || !g_Sons[som].dados || g_Sons[som].tamanho < 32) return -1;
    for (int i = 0; i < AMB_MAX; i++)
        if (s_a[i].tipo == AMB_LIVRE) {
            memset(&s_a[i], 0, sizeof s_a[i]);
            s_a[i].tipo = tipo;
            s_a[i].blocos = g_Sons[som].dados + 16;
            s_a[i].n_blocos = (g_Sons[som].tamanho - 16) / 16;
            s_a[i].taxa = g_Sons[som].taxa > 0 ? g_Sons[som].taxa : 24000;
            s_a[i].ia = 28; /* decodifica o 1º bloco na 1ª amostra */
            s_a[i].frac = 0x10000u;
            s_a[i].ganho_som = 1.0f;
            return i;
        }
    return -1;
}

static float Vol(int volume) { return (float)(volume < 0 ? 0 : (volume > 100 ? 100 : volume)) / 100.0f; }

int Amb_Zona(int som, const float *min, const float *max, int volume, float borda, const char *reverb)
{
    int n = Novo(som, AMB_ZONA);
    if (n < 0) return -1;
    Amb *a = &s_a[n];
    for (int k = 0; k < 3; k++) {
        a->min[k] = min[k] < max[k] ? min[k] : max[k];
        a->max[k] = min[k] < max[k] ? max[k] : min[k];
    }
    a->volume = Vol(volume);
    a->borda = borda >= 0.0f ? borda : AMB_BORDA;
    snprintf(a->reverb, sizeof a->reverb, "%s", reverb ? reverb : "");
    return n;
}

int Amb_Ponto(int som, const float *pos, int volume, float alcance)
{
    int n = Novo(som, AMB_PONTO);
    if (n < 0) return -1;
    Amb *a = &s_a[n];
    memcpy(a->pos, pos, sizeof a->pos);
    a->volume = Vol(volume);
    a->alcance = alcance > 0.0f ? alcance : AMB_ALCANCE;
    return n;
}

static void VoltarReverb(void)
{
    if (s_reverb[0]) Reverb_Modo(s_reverb_sala, s_reverb_sala_prof);
    s_reverb[0] = 0;
}

void Amb_Apagar(int n)
{
    if (n >= 0 && n < AMB_MAX) s_a[n].tipo = AMB_LIVRE;
}

void Amb_Limpar(void)
{
    memset(s_a, 0, sizeof s_a);
    /* a sala nova liga o reverb dela no entrar_sala; o que a zona tinha pedido não volta */
    s_reverb[0] = 0;
}

void Amb_VolumeGeral(int pct) { s_geral = Vol(pct); }

static const char *Amb_Reverb(void) { return s_reverb; }

void Amb_Quadro(const float *j, const float *vista)
{
    const char *reverb = "";
    int algum = 0;
    /* o som atrás da parede (item 52b): os raios que o som 3D deixou no limite do quadro, nos pontos, em rodízio */
    float cam[3];
    Som_CameraDaVista(vista, cam);
    for (int k = 0; !s_em_teste && k < AMB_MAX; k++) { /* (o AMBTEST fora da linha não lança raio) */
        int i = (s_amb_rodizio + k) % AMB_MAX;
        if (s_a[i].tipo != AMB_PONTO) continue;
        if (!Som_PedirRaio()) break;
        {
            int paredes = 0;
            s_a[i].ganho_som = Som_OclusaoLinha(cam, s_a[i].pos, &paredes);
        }
        s_amb_rodizio = (i + 1) % AMB_MAX;
    }
    for (int i = 0; i < AMB_MAX; i++) {
        Amb *a = &s_a[i];
        if (a->tipo == AMB_LIVRE) continue;
        algum = 1;
        if (a->tipo == AMB_ZONA) {
            /* a distância até a caixa (0 dentro) */
            float d2 = 0.0f;
            for (int k = 0; k < 3; k++) {
                float d = j[k] < a->min[k] ? a->min[k] - j[k] : (j[k] > a->max[k] ? j[k] - a->max[k] : 0.0f);
                d2 += d * d;
            }
            float d = sqrtf(d2), g = d <= 0.0f ? 1.0f : (a->borda > 0.0f ? 1.0f - d / a->borda : 0.0f);
            if (g < 0.0f) g = 0.0f;
            a->alvo_l = a->alvo_r = a->volume * g;
            if (d <= 0.0f && a->reverb[0] && !reverb[0]) reverb = a->reverb;
        } else {
            /* o ponto: o volume e o lado pela câmera (a conta do som 3D) */
            float v[3];
            int vol, pan;
            Som_NaVista(vista, a->pos, v);
            Som3d_Conta(v, a->alcance, 100, &vol, &pan);
            float gs = a->ganho_som > 0.0f ? a->ganho_som : 1.0f;
            float g = a->volume * (float)vol / 100.0f * gs;
            a->alvo_l = g * (pan > 0 ? (float)(100 - pan) / 100.0f : 1.0f);
            a->alvo_r = g * (pan < 0 ? (float)(100 + pan) / 100.0f : 1.0f);
        }
    }
    /* o reverb da zona onde o jogador está; fora de todas, o da sala de volta */
    if (strcmp(reverb, s_reverb) != 0) {
        if (!s_reverb[0]) {
            snprintf(s_reverb_sala, sizeof s_reverb_sala, "%s", Reverb_Nome());
            s_reverb_sala_prof = Reverb_Profundidade();
        }
        if (reverb[0]) {
            Reverb_Modo(reverb, 50);
            snprintf(s_reverb, sizeof s_reverb, "%s", reverb);
        } else VoltarReverb();
    }
    if (algum && !s_em_teste) Musica_Iniciar(); /* o ambiente sai pelo fluxo da música */
}

int Amb_Tocando(void)
{
    for (int i = 0; i < AMB_MAX; i++)
        if (s_a[i].tipo != AMB_LIVRE && (s_a[i].alvo_l + s_a[i].alvo_r > 0.0f || s_a[i].l + s_a[i].r > 0.0f)) return 1;
    return 0;
}

/* a próxima amostra do som em laço (no fim, volta ao começo com o histórico zerado) */
static int Proxima(Amb *a)
{
    if (a->ia >= 28) {
        if (a->bloco >= a->n_blocos) {
            a->bloco = 0;
            a->h1 = a->h2 = 0;
        }
        Voz_Bloco(a->blocos + 16 * a->bloco, a->am, &a->h1, &a->h2);
        a->bloco++;
        a->ia = 0;
    }
    return a->am[a->ia++];
}

int Amb_Misturar(float *mix, int n)
{
    /* os AMB_MIX mais altos (pelo alvo) */
    int esc[AMB_MIX], ne = 0;
    for (int i = 0; i < AMB_MAX; i++) {
        Amb *a = &s_a[i];
        float alto = a->alvo_l + a->alvo_r;
        if (a->tipo == AMB_LIVRE || (alto <= 0.0f && a->l + a->r <= 0.0f)) continue;
        if (ne < AMB_MIX) esc[ne++] = i;
        else {
            int menor = 0;
            for (int k = 1; k < ne; k++)
                if (s_a[esc[k]].alvo_l + s_a[esc[k]].alvo_r < s_a[esc[menor]].alvo_l + s_a[esc[menor]].alvo_r) menor = k;
            if (alto > s_a[esc[menor]].alvo_l + s_a[esc[menor]].alvo_r) esc[menor] = i;
        }
    }
    if (ne == 0 || n <= 0) return 0;
    for (int e = 0; e < ne; e++) {
        Amb *a = &s_a[esc[e]];
        unsigned int passo = (unsigned int)(((unsigned long long)a->taxa << 16) / 24000u);
        /* o ganho desliza do de agora até o alvo neste bloco (um quarto do caminho: ~0,1 s até chegar) */
        float l1 = a->l + (a->alvo_l - a->l) * 0.25f, r1 = a->r + (a->alvo_r - a->r) * 0.25f;
        if (fabsf(l1 - a->alvo_l) < 0.002f) l1 = a->alvo_l;
        if (fabsf(r1 - a->alvo_r) < 0.002f) r1 = a->alvo_r;
        float dl = (l1 - a->l) / (float)n, dr = (r1 - a->r) / (float)n, gl = a->l, gr = a->r;
        float gs = a->ganho_som > 0.0f ? a->ganho_som : 1.0f;
        /* Filtro passa-baixa progressivo calculado uma vez por bloco (nao por amostra!) */
        float ocl = (1.0f - gs) / (1.0f - SOM_ABAFADO);
        if (ocl < 0.0f) ocl = 0.0f;
        if (ocl > 1.0f) ocl = 1.0f;
        float fk = 1.0f - ocl * (1.0f - AMB_FILTRO_K);
        int usa_lp = ocl > 0.001f;
        float lp = a->lp;
        for (int i = 0; i < n; i++) {
            while (a->frac >= 0x10000u) {
                a->anterior = a->atual;
                a->atual = Proxima(a);
                a->frac -= 0x10000u;
            }
            float t = (float)a->frac * (1.0f / 65536.0f);
            float v = ((float)a->anterior + (float)(a->atual - a->anterior) * t) * s_geral;
            if (usa_lp) {
                lp += (v - lp) * fk;
                v = lp;
            }
            mix[2 * i] += v * gl;
            mix[2 * i + 1] += v * gr;
            float pk = fabsf(v * (gl > gr ? gl : gr));
            if (pk > s_pico) s_pico = pk;
            gl += dl;
            gr += dr;
            a->frac += passo;
        }
        a->lp = usa_lp ? lp : 0.0f;
        a->l = l1;
        a->r = r1;
    }
    return 1;
}

int Amb_Existe(int n) { return n >= 0 && n < AMB_MAX && s_a[n].tipo != AMB_LIVRE; }

void Amb_Estado(int n, float *geral, float *alvo, float *ganho, int *blocos, int *amostra)
{
    const Amb *a = n >= 0 && n < AMB_MAX ? &s_a[n] : &s_a[0];
    *geral = s_geral;
    *alvo = a->alvo_l > a->alvo_r ? a->alvo_l : a->alvo_r;
    *ganho = a->l > a->r ? a->l : a->r;
    *blocos = a->n_blocos;
    *amostra = a->atual;
}

float Amb_Pico(void)
{
    float p = s_pico;
    s_pico = 0.0f;
    return p;
}

/* ------------------------------------------------------------------ AMBTEST */

/* o nível (o pico) de cada lado depois de alguns blocos de 480 */
static void Nivel(int blocos, float *pl, float *pr)
{
    static float mix[2 * 480];
    *pl = *pr = 0.0f;
    for (int b = 0; b < blocos; b++) {
        memset(mix, 0, sizeof mix);
        Amb_Misturar(mix, 480);
        if (b < blocos - 2) continue; /* o pico dos 2 últimos (o volume já chegou) */
        for (int i = 0; i < 480; i++) {
            if (fabsf(mix[2 * i]) > *pl) *pl = fabsf(mix[2 * i]);
            if (fabsf(mix[2 * i + 1]) > *pr) *pr = fabsf(mix[2 * i + 1]);
        }
    }
}

int Amb_Teste(char *msg, int max)
{
    /* um som de teste: 8 blocos de ADPCM com o filtro 0 e o shift 4 (cada nibble vira nib << 8): uma onda quadrada de
     * 14 amostras em +7 e 14 em -8, de pico 2048 */
    static unsigned char dados[16 + 8 * 16] __attribute__((aligned(16)));
    memset(dados, 0, sizeof dados);
    memcpy(dados, "APCM", 4);
    for (int b = 0; b < 8; b++) {
        unsigned char *q = dados + 16 + 16 * b;
        q[0] = 0x04; /* filtro 0, shift 4 */
        q[1] = b == 7 ? 1 : 0;
        for (int i = 0; i < 14; i++) q[2 + i] = i < 7 ? 0x77 : 0x88;
    }
    const Ps2SomIa *antes = g_Sons;
    int antes_n = g_SonsCount;
    static Ps2SomIa som;
    som.nome = "teste/ambiente";
    som.dados = dados;
    som.tamanho = (int)sizeof dados;
    som.taxa = 24000;
    som.amostras = 8 * 28;
    g_Sons = &som;
    g_SonsCount = 1;
    float geral = s_geral;
    s_geral = 1.0f;
    s_em_teste = 1;
    Amb_Limpar();
    int erros = 0;
    const float mn[3] = { 0, 0, 0 }, mx[3] = { 4, 3, 4 };
    static const float identidade[16] = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };
    int z = Amb_Zona(0, mn, mx, 100, 2.0f, "eco");
    erros += z < 0 || Amb_Zona(5, mn, mx, 100, 2.0f, 0) >= 0; /* o som que não existe é recusado */
    /* dentro: o nível cheio (2048) e o reverb da zona */
    const float dentro[3] = { 2, 1, 2 }, borda[3] = { 5, 1, 2 }, longe[3] = { 10, 1, 2 };
    Amb_Quadro(dentro, identidade);
    float cl, cr;
    Nivel(30, &cl, &cr);
    int reverb_dentro = strcmp(Amb_Reverb(), "eco") == 0;
    erros += cl < 1900.0f || cl > 2100.0f || fabsf(cl - cr) > 1.0f || !reverb_dentro || !Amb_Tocando();
    /* a 1 m da caixa, com a borda de 2 m: a metade; e o reverb da sala de volta */
    Amb_Quadro(borda, identidade);
    float ml, mr;
    Nivel(30, &ml, &mr);
    erros += ml < cl * 0.45f || ml > cl * 0.55f || Amb_Reverb()[0] != 0;
    /* longe: nada */
    Amb_Quadro(longe, identidade);
    float ll, lr;
    Nivel(40, &ll, &lr);
    erros += ll > 1.0f || lr > 1.0f;
    /* o ponto 3 m à direita da câmera (na identidade, x para a direita e a câmera olhando para -z): mais alto na direita */
    Amb_Apagar(z);
    const float p[3] = { 3, 0, -3 };
    int pt = Amb_Ponto(0, p, 100, 12.0f);
    Amb_Quadro(longe, identidade);
    float pl, pr;
    Nivel(30, &pl, &pr);
    erros += pt < 0 || pr <= pl * 1.5f || pr < 100.0f;
    /* o volume dos efeitos das opções pela metade */
    Amb_VolumeGeral(50);
    float hl, hr;
    Nivel(30, &hl, &hr);
    erros += hr < pr * 0.45f || hr > pr * 0.55f;
    /* limpar: silêncio */
    Amb_Limpar();
    float sl, sr;
    Nivel(4, &sl, &sr);
    erros += sl > 0.0f || sr > 0.0f || Amb_Tocando();
    g_Sons = antes;
    g_SonsCount = antes_n;
    s_geral = geral;
    s_em_teste = 0;
    s_pico = 0.0f;
    snprintf(msg, (size_t)max,
             "na zona o nivel %.0f (o reverb %s), a 1 m da caixa com a borda de 2 m %.0f, longe %.0f; o ponto a direita %.0f na direita e %.0f na esquerda, com o volume das opcoes em 50%% %.0f; o limpar em silencio",
             (double)cl, reverb_dentro ? "eco" : "nao veio", (double)ml, (double)ll, (double)pr, (double)pl, (double)hr);
    return erros == 0;
}
