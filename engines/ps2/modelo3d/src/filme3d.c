/* O Filme 3D em tempo real (item 54d): ver filme3d.h. */
#include "filme3d.h"
#include "camera.h"
#include "cinematica.h"
#include "personagem.h"
#include "voz.h"
#include <math.h>
#include <stdio.h>
#include <string.h>

#define FILME3D_MAX_MORPHS 8 /* o PERS_MAX_MORPHS */

static const Filme3dIa *s_tab; /* nulo = g_Filmes3d */
static int s_tab_n;
static const PersIa *s_p; /* nulo = g_PersIa */
static const Filme3dIa *s_f;
static int s_clipe = -1, s_vs, s_tocando;
static float s_ax, s_az, s_ayaw, s_chao;

static const Filme3dIa *Tabela(int *n)
{
    if (s_tab) {
        *n = s_tab_n;
        return s_tab;
    }
    *n = g_Filmes3dCount;
    return g_Filmes3d;
}

static const PersIa *Pers(void) { return s_p ? s_p : &g_PersIa; }

const Filme3dIa *Filme3d_Achar(const char *nome)
{
    int n;
    const Filme3dIa *t = Tabela(&n);
    for (int i = 0; nome && i < n; i++)
        if (t[i].nome && strcmp(t[i].nome, nome) == 0) return &t[i];
    return 0;
}

/* Os autotestes usam uma tabela e um personagem montados na memória (nulo = os do jogo). */
static void Filme3d_Usar(const Filme3dIa *tabela, int n, const PersIa *p)
{
    Filme3d_Parar();
    s_tab = tabela;
    s_tab_n = n;
    s_p = p;
}

int Filme3d_Tocar(const char *nome, float x, float z, float yaw)
{
    Filme3d_Parar();
    int n;
    const Filme3dIa *t = Tabela(&n);
    const Filme3dIa *f = 0;
    for (int i = 0; nome && i < n; i++)
        if (t[i].nome && strcmp(t[i].nome, nome) == 0) f = &t[i];
    if (!f || f->quadros < 1 || f->passo < 1) return 0;
    /* o clipe do filme no jogador, pelo nome, com os mesmos quadros */
    const PersIa *p = Pers();
    int c = -1;
    for (int k = 0; p->clipes && k < p->clipes_n; k++)
        if (p->clipes[k].nome && f->clipe && strcmp(p->clipes[k].nome, f->clipe) == 0) c = k;
    if (c < 0 || p->clipes[c].quadros != f->quadros || p->ossos <= 0) return 0;
    s_f = f;
    s_clipe = c;
    s_vs = 0;
    s_ax = x;
    s_az = z;
    s_ayaw = yaw;
    s_chao = 0.0f;
    s_tocando = 1;
    if (f->voz && f->voz[0]) Voz_Tocar(f->voz, 100);
    return 1;
}

void Filme3d_Parar(void)
{
    if (s_tocando && s_f && s_f->voz && s_f->voz[0]) Voz_Parar();
    if (s_tocando && !s_p && s_f && s_f->morphs > 0) Personagem_MorphPesos(0, 0);
    s_tocando = 0;
    s_f = 0;
    s_clipe = -1;
}

int Filme3d_Tocando(void) { return s_tocando; }

int Filme3d_Quadro(void)
{
    if (!s_tocando) return 0;
    s_vs++;
    /* cada quadro do filme dura "passo" VSyncs: o filme acaba depois de quadros x passo */
    if (s_vs >= s_f->quadros * s_f->passo) {
        Filme3d_Parar();
        return 0;
    }
    return 1;
}

int Filme3d_Ancora(float *x, float *z, float *yaw)
{
    if (!s_tocando) return 0;
    *x = s_ax;
    *z = s_az;
    *yaw = s_ayaw;
    return 1;
}

void Filme3d_Chao(float y) { s_chao = y; }

/* O quadro do filme agora e a fração até o próximo (0 a 1). -1 = nenhum. */
static int Filme3d_QuadroAtual(float *frac)
{
    if (!s_tocando) return -1;
    int q = s_vs / s_f->passo;
    float a = (float)(s_vs % s_f->passo) / (float)s_f->passo;
    if (q >= s_f->quadros - 1) {
        q = s_f->quadros - 1;
        a = 0.0f;
    }
    if (frac) *frac = a;
    return q;
}

/* Os pesos do rosto agora (0 a 1; n = quantos cabem). Devolve quantos o filme tem. */
static int Filme3d_Pesos(float *pesos, int n)
{
    if (!s_tocando || !s_f->pesos || s_f->morphs <= 0) return 0;
    float a;
    int q = Filme3d_QuadroAtual(&a), q1 = q + 1 < s_f->quadros ? q + 1 : q;
    for (int k = 0; k < s_f->morphs && k < n; k++) {
        float w0 = s_f->pesos[q * s_f->morphs + k], w1 = s_f->pesos[q1 * s_f->morphs + k];
        pesos[k] = (w0 + (w1 - w0) * a) * (1.0f / 255.0f);
    }
    return s_f->morphs;
}

int Filme3d_Aplicar(float (*ossos)[12], int n)
{
    const PersIa *p = Pers();
    if (!s_tocando || s_clipe < 0 || n != p->ossos) return 0;
    float a;
    int q = Filme3d_QuadroAtual(&a), q1 = q + 1 < s_f->quadros ? q + 1 : q;
    const PersIaClipe *cl = &p->clipes[s_clipe];
    const float *m0 = p->mat + (cl->inicio + q * p->ossos) * 12, *m1 = p->mat + (cl->inicio + q1 * p->ossos) * 12;
    for (int o = 0; o < n; o++)
        for (int k = 0; k < 12; k++) ossos[o][k] = m0[o * 12 + k] + (m1[o * 12 + k] - m0[o * 12 + k]) * a;
    /* o rosto: só no jogador de verdade, com os mesmos alvos que o Studio contou */
    if (!s_p && s_f->morphs > 0 && s_f->morphs == Personagem_Morphs()) {
        float w[FILME3D_MAX_MORPHS];
        int m = Filme3d_Pesos(w, FILME3D_MAX_MORPHS);
        Personagem_MorphPesos(w, m);
    }
    return 1;
}

int Filme3d_Camera(float *pos, float *rot)
{
    if (!s_tocando || !s_f->cam) return 0;
    float a;
    int q = Filme3d_QuadroAtual(&a), q1 = q + 1 < s_f->quadros ? q + 1 : q;
    float c[6];
    for (int k = 0; k < 6; k++) c[k] = s_f->cam[q * 6 + k] + (s_f->cam[q1 * 6 + k] - s_f->cam[q * 6 + k]) * a;
    /* do espaço da âncora (os pés na origem, olhando +Z) para o jogo: o mesmo giro do Personagem_SkinEE */
    float cy = cosf(s_ayaw), sy = sinf(s_ayaw), w[6];
    for (int k = 0; k < 2; k++) {
        const float *v = c + k * 3;
        w[k * 3 + 0] = v[0] * cy + v[2] * sy + s_ax;
        w[k * 3 + 1] = v[1] + s_chao;
        w[k * 3 + 2] = -v[0] * sy + v[2] * cy + s_az;
    }
    pos[0] = w[0];
    pos[1] = w[1];
    pos[2] = w[2];
    Camera_Olhar(w, w + 3, &rot[0], &rot[1]);
    rot[2] = 0.0f;
    return 1;
}

/* ------------------------------------------------------------------ FILME3DTEST */

static const PersIaClipe s_t_clipes[2] = { { "parado", 1, 1, 0 }, { "f3d_teste", 3, 0, 2 } };
/* o quadro f do clipe do filme, osso b: a identidade levada para (f + 10b, 2f, -f) */
static float s_t_mat[(1 + 3) * 2 * 12];
static const float s_t_cam[3 * 6] = { 0, 1, 1, 0, 1, 0, 0, 1, 3, 0, 1, 0, 0, 1, 5, 0, 1, 0 };
static const unsigned char s_t_pesos[3 * 2] = { 0, 255, 128, 255, 255, 0 };
static const Filme3dIa s_t_tab[2] = {
    { "teste", "f3d_teste", 3, 2, 2, s_t_cam, s_t_pesos, "" },
    { "falta", "f3d_falta", 3, 2, 0, 0, 0, "" },
};

static void MontarTeste(PersIa *p)
{
    memset(p, 0, sizeof *p);
    for (int m = 0; m < 4 * 2; m++) {
        float *x = s_t_mat + m * 12;
        memset(x, 0, 12 * sizeof(float));
        x[0] = x[5] = x[10] = 1.0f;
        int f = m / 2 - 1, b = m % 2; /* as 2 primeiras matrizes são do clipe "parado" */
        if (f >= 0) {
            x[3] = (float)(f + 10 * b);
            x[7] = (float)(2 * f);
            x[11] = (float)(-f);
        }
    }
    p->ossos = 2;
    p->clipes_n = 2;
    p->clipes = s_t_clipes;
    p->mat = s_t_mat;
}

int Filme3d_Teste(char *msg, int max)
{
    static PersIa p;
    MontarTeste(&p);
    Filme3d_Usar(s_t_tab, 2, &p);
    int erros = 0;
    char onde[160] = "";
    float ossos[2][12], frac = -1.0f;
    /* o filme que não existe e o clipe que falta */
    erros += Filme3d_Tocar("nenhum", 0, 0, 0) || Filme3d_Tocar("falta", 0, 0, 0) || Filme3d_Tocando();
    /* o começo e o meio entre os quadros 0 e 1 (1 VSync de 2): a média */
    int ok = Filme3d_Tocar("teste", 1.0f, 2.0f, 1.5707963f);
    int q0 = Filme3d_QuadroAtual(&frac);
    erros += !ok || q0 != 0 || frac != 0.0f;
    Filme3d_Quadro();
    int q = Filme3d_QuadroAtual(&frac);
    Filme3d_Aplicar(ossos, 2);
    if (q != 0 || frac != 0.5f || fabsf(ossos[0][3] - 0.5f) > 1e-5f || fabsf(ossos[1][3] - 10.5f) > 1e-5f || fabsf(ossos[0][7] - 1.0f) > 1e-5f) {
        erros++;
        snprintf(onde, sizeof onde, "o meio: quadro %d fracao %.2f x %.2f", q, (double)frac, (double)ossos[0][3]);
    }
    /* o quadro 1 inteiro: a câmera (0, 1, 3) da âncora girada 90° vira (3, 1, 0), levada a (1, chão, 2) */
    Filme3d_Quadro();
    Filme3d_Chao(0.5f);
    float pos[3], rot[3], w[3];
    int cam = Filme3d_Camera(pos, rot);
    int nw = Filme3d_Pesos(w, 3);
    Filme3d_Aplicar(ossos, 2);
    if (!cam || fabsf(pos[0] - 4.0f) > 1e-4f || fabsf(pos[1] - 1.5f) > 1e-4f || fabsf(pos[2] - 2.0f) > 1e-4f || fabsf(ossos[0][3] - 1.0f) > 1e-5f) {
        erros++;
        snprintf(onde, sizeof onde, "a camera em %.2f %.2f %.2f", (double)pos[0], (double)pos[1], (double)pos[2]);
    }
    float pitch, yaw;
    const float olho[3] = { 4.0f, 1.5f, 2.0f }, alvo[3] = { 1.0f, 1.5f, 2.0f };
    Camera_Olhar(olho, alvo, &pitch, &yaw);
    erros += fabsf(rot[0] - pitch) > 1e-4f || fabsf(rot[1] - yaw) > 1e-4f;
    erros += nw != 2 || fabsf(w[0] - 128.0f / 255.0f) > 1e-5f || fabsf(w[1] - 1.0f) > 1e-5f; /* 255 x (1/255) nao da 1 exato em float */
    /* o fim: 3 quadros x 2 VSyncs = 6 VSyncs (o 6º para), não 3 x 60/30 arredondado */
    int vivos = 2;
    while (Filme3d_Quadro()) vivos++;
    erros += vivos != 5 || Filme3d_Tocando() || Filme3d_Camera(pos, rot) || Filme3d_Aplicar(ossos, 2);
    /* a marca "filme" da cena cinematográfica: toca com a âncora; o Start para o filme */
    Cin_Nova("teste_filme");
    CinMarca m;
    memset(&m, 0, sizeof m);
    m.t = 0.0f;
    m.tipo = CIN_FILME;
    m.v[0] = 3.0f;
    m.v[1] = -1.0f;
    m.v[2] = 180.0f;
    snprintf(m.texto, sizeof m.texto, "teste");
    Cin_Marca(&m);
    memset(&m, 0, sizeof m);
    m.t = 1.0f;
    m.tipo = CIN_FIM;
    Cin_Marca(&m);
    Cin_Tocar();
    float ax = 0, az = 0, ay = 0;
    int pela_cena = Filme3d_Tocando() && Filme3d_Ancora(&ax, &az, &ay) && ax == 3.0f && az == -1.0f && fabsf(ay - 3.1415927f) < 1e-4f;
    Cin_Quadro(1);
    int parou = !Filme3d_Tocando() && !Cin_Tocando();
    Cin_Acabou();
    Cin_Nova("");
    erros += !pela_cena || !parou;
    Filme3d_Usar(0, 0, 0);
    snprintf(msg, (size_t)max,
             "3 quadros de 2 ossos a 2 VSyncs: o meio = a media (%.2f), a camera girada pela ancora (%.2f, %.2f, %.2f), %d pesos do rosto, o fim em 6 VSyncs; a marca da cena %s e o Start %s%s%s",
             (double)ossos[0][3], (double)pos[0], (double)pos[1], (double)pos[2], nw, pela_cena ? "tocou" : "NAO tocou", parou ? "parou" : "NAO parou",
             onde[0] ? "; errado: " : "", onde);
    return erros == 0;
}

int Filme3d_TesteJogo(char *msg, int max)
{
    if (g_Filmes3dCount <= 0) {
        snprintf(msg, (size_t)max, "o build nao tem filmes 3D");
        return -1;
    }
    Filme3d_Usar(0, 0, 0);
    const Filme3dIa *f = &g_Filmes3d[0];
    const Filme3dConf *c = &g_Filme3dConf;
    if (!Filme3d_Tocar(f->nome, 0.0f, 0.0f, 0.0f)) {
        snprintf(msg, (size_t)max, "o filme %s nao tocou: o jogador sem o clipe %s de %d quadros", f->nome, f->clipe, f->quadros);
        return 0;
    }
    for (int k = 0; k < c->quadro * f->passo; k++) Filme3d_Quadro();
    float frac = -1.0f;
    int q = Filme3d_QuadroAtual(&frac);
    static float ossos[PERS_MAX_OSSOS][12];
    int n = g_PersIa.ossos;
    int ap = n <= PERS_MAX_OSSOS && Filme3d_Aplicar(ossos, n);
    float pior = 0.0f;
    for (int k = 0; ap && k < 12; k++) {
        float d = fabsf(ossos[c->osso][k] - c->mat[k]);
        if (d > pior) pior = d;
    }
    float pos[3], rot[3], pc = 0.0f;
    int cam = Filme3d_Camera(pos, rot);
    for (int k = 0; cam && k < 3; k++) {
        float d = fabsf(pos[k] - c->cam[k]);
        if (d > pc) pc = d;
    }
    int sem_cam = !f->cam;
    Filme3d_Parar();
    /* 31/10 (DT-334): quanto o corpo inteiro andou da primeira à última pose (o osso que menos andou, em cm; a posição
     * é a 4ª coluna da matriz: os floats 3, 7 e 11). O ator no lugar fica perto de 0; o gate confere com o --anda */
    int anda_cm = 0;
    if (ap && n > 0 && Filme3d_Tocar(f->nome, 0.0f, 0.0f, 0.0f)) {
        static float t0[PERS_MAX_OSSOS][3];
        Filme3d_Aplicar(ossos, n);
        for (int b = 0; b < n; b++) {
            t0[b][0] = ossos[b][3];
            t0[b][1] = ossos[b][7];
            t0[b][2] = ossos[b][11];
        }
        for (int k = 0; k < (f->quadros - 1) * f->passo; k++) Filme3d_Quadro();
        if (Filme3d_Aplicar(ossos, n)) {
            float menor = 1e9f;
            for (int b = 0; b < n; b++) {
                float dx = ossos[b][3] - t0[b][0], dy = ossos[b][7] - t0[b][1], dz = ossos[b][11] - t0[b][2];
                float d = sqrtf(dx * dx + dy * dy + dz * dz);
                if (d < menor) menor = d;
            }
            anda_cm = menor < 1e6f ? (int)(menor * 100.0f + 0.5f) : 0; /* AE3: sem osso, o 1e9 x 100 estourava o int */
        }
        Filme3d_Parar();
    }
    int ok = ap && q == c->quadro && frac == 0.0f && pior < 1e-4f && (sem_cam || (cam && pc < 1e-4f));
    snprintf(msg, (size_t)max, "o filme %s: %d quadros a %d VSyncs, o clipe %s; no quadro %d o osso %d difere %.6f do Studio; a camera %s (%.6f); voz %s; o corpo anda %d cm",
             f->nome, f->quadros, f->passo, f->clipe, q, c->osso, (double)pior, sem_cam ? "nao tem" : (cam ? "confere" : "FALTOU"), (double)pc,
             f->voz && f->voz[0] ? f->voz : "nenhuma", anda_cm);
    return ok;
}
