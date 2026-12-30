#include "caderno.h"

#include <stdio.h>
#include <string.h>

typedef struct {
    int numero;
    char titulo[CADERNO_TITULO];
    char texto[CADERNO_TEXTO];
} Nota;

typedef struct {
    Nota notas[CADERNO_NOTAS];
    int n_notas;
    unsigned int salas[CADERNO_SALAS];
    int n_salas;
} Caderno;

static Caderno s_c;

static void Copiar(char *d, const char *s, int max)
{
    int i = 0;
    if (s)
        for (; s[i] && i < max - 1; i++) d[i] = s[i];
    d[i] = 0;
}

int Caderno_Nota(int n, const char *titulo, const char *texto)
{
    if (n <= 0 || n > 65535) return -1;
    for (int i = 0; i < s_c.n_notas; i++)
        if (s_c.notas[i].numero == n) return 0;
    if (s_c.n_notas >= CADERNO_NOTAS) return -1;
    Nota *t = &s_c.notas[s_c.n_notas++];
    t->numero = n;
    Copiar(t->titulo, titulo, CADERNO_TITULO);
    Copiar(t->texto, texto, CADERNO_TEXTO);
    return 1;
}

int Caderno_Notas(void) { return s_c.n_notas; }

int Caderno_NotaInfo(int i, int *numero, const char **titulo, const char **texto)
{
    if (i < 0 || i >= s_c.n_notas) return 0;
    if (numero) *numero = s_c.notas[i].numero;
    if (titulo) *titulo = s_c.notas[i].titulo;
    if (texto) *texto = s_c.notas[i].texto;
    return 1;
}

void Caderno_VerSala(int sala)
{
    if (Caderno_SalaVista(sala) || s_c.n_salas >= CADERNO_SALAS) return;
    s_c.salas[s_c.n_salas++] = (unsigned int)sala;
}

int Caderno_SalaVista(int sala)
{
    for (int i = 0; i < s_c.n_salas; i++)
        if (s_c.salas[i] == (unsigned int)sala) return 1;
    return 0;
}

static void Caderno_Limpar(void) { memset(&s_c, 0, sizeof s_c); }

static unsigned int Soma(const unsigned char *p, int n)
{
    unsigned int h = 2166136261u;
    for (int i = 0; i < n; i++) h = (h ^ p[i]) * 16777619u;
    return h;
}

static void PorU16(unsigned char *p, int v)
{
    p[0] = (unsigned char)v;
    p[1] = (unsigned char)(v >> 8);
}

static void PorU32(unsigned char *p, unsigned int v)
{
    PorU16(p, (int)(v & 0xFFFF));
    PorU16(p + 2, (int)(v >> 16));
}

/* byte a byte pelo volatile: sem ele o gcc do EE junta os bytes num lwl/lwr, que no R5900 pode deixar os bits de cima do
 * registrador de 64 bits diferentes dos da soma, e a comparação reprova (visto no PCSX2) */
static int LerU16(const unsigned char *b)
{
    const volatile unsigned char *p = b;
    return p[0] | (p[1] << 8);
}
static unsigned int LerU32(const unsigned char *p) { return (unsigned int)LerU16(p) | ((unsigned int)LerU16(p + 2) << 16); }

int Caderno_Gravar(unsigned char *buf, int max)
{
    if (!buf) return -1;
    int tam = 8 + s_c.n_salas * 4 + 4;
    for (int i = 0; i < s_c.n_notas; i++) tam += 5 + (int)strlen(s_c.notas[i].titulo) + (int)strlen(s_c.notas[i].texto);
    if (max < tam) return -1;
    memcpy(buf, "CAD2", 4);
    PorU16(buf + 4, s_c.n_notas);
    PorU16(buf + 6, s_c.n_salas);
    unsigned char *p = buf + 8;
    for (int i = 0; i < s_c.n_notas; i++) {
        const Nota *t = &s_c.notas[i];
        int lt = (int)strlen(t->titulo), lx = (int)strlen(t->texto);
        PorU16(p, t->numero);
        p[2] = (unsigned char)lt;
        PorU16(p + 3, lx);
        memcpy(p + 5, t->titulo, (size_t)lt);
        memcpy(p + 5 + lt, t->texto, (size_t)lx);
        p += 5 + lt + lx;
    }
    for (int i = 0; i < s_c.n_salas; i++, p += 4) PorU32(p, s_c.salas[i]);
    PorU32(p, Soma(buf, tam - 4));
    return tam;
}

int Caderno_Ler(const unsigned char *buf, int n)
{
    if (!buf || n < 12 || memcmp(buf, "CAD2", 4) != 0) return -1;
    if (Soma(buf, n - 4) != LerU32(buf + n - 4)) return -1;
    int nn = LerU16(buf + 4), ns = LerU16(buf + 6);
    if (nn > CADERNO_NOTAS || ns > CADERNO_SALAS) return -1;
    static Caderno novo; /* lido à parte: o estragado no meio não estraga o caderno de agora */
    memset(&novo, 0, sizeof novo);
    const unsigned char *p = buf + 8, *fim = buf + n - 4;
    for (int i = 0; i < nn; i++) {
        if (p + 5 > fim) return -1;
        int lt = p[2], lx = LerU16(p + 3);
        if (lt >= CADERNO_TITULO || lx >= CADERNO_TEXTO || p + 5 + lt + lx > fim) return -1;
        Nota *t = &novo.notas[i];
        t->numero = LerU16(p);
        memcpy(t->titulo, p + 5, (size_t)lt);
        memcpy(t->texto, p + 5 + lt, (size_t)lx);
        p += 5 + lt + lx;
    }
    if (p + ns * 4 != fim) return -1;
    for (int i = 0; i < ns; i++, p += 4) novo.salas[i] = LerU32(p);
    novo.n_notas = nn;
    novo.n_salas = ns;
    s_c = novo;
    return nn;
}

int Caderno_MapaRetangulos(const float (*caixas)[4], int n, float px, float pz, int x, int y, int l, int a, int (*ret)[4], int max, int *jx, int *jy)
{
    if (l <= 0 || a <= 0) return 0;
    /* os limites: as caixas e o jogador, com 1 m de margem */
    float x0 = px, x1 = px, z0 = pz, z1 = pz;
    for (int i = 0; i < n; i++) {
        float ax = caixas[i][0] < caixas[i][2] ? caixas[i][0] : caixas[i][2], bx = caixas[i][0] < caixas[i][2] ? caixas[i][2] : caixas[i][0];
        float az = caixas[i][1] < caixas[i][3] ? caixas[i][1] : caixas[i][3], bz = caixas[i][1] < caixas[i][3] ? caixas[i][3] : caixas[i][1];
        if (ax < x0) x0 = ax;
        if (bx > x1) x1 = bx;
        if (az < z0) z0 = az;
        if (bz > z1) z1 = bz;
    }
    x0 -= 1.0f;
    x1 += 1.0f;
    z0 -= 1.0f;
    z1 += 1.0f;
    float ex = (float)l / (x1 - x0), ez = (float)a / (z1 - z0), e = ex < ez ? ex : ez;
    /* centrado no retângulo */
    float ox = (float)x + ((float)l - (x1 - x0) * e) * 0.5f, oy = (float)y + ((float)a - (z1 - z0) * e) * 0.5f;
#define TX(v) ((int)(ox + ((v) - x0) * e))
#define TY(v) ((int)(oy + (z1 - (v)) * e))
    int k = 0;
    for (int i = 0; i < n && k < max; i++) {
        float ax = caixas[i][0] < caixas[i][2] ? caixas[i][0] : caixas[i][2], bx = caixas[i][0] < caixas[i][2] ? caixas[i][2] : caixas[i][0];
        float az = caixas[i][1] < caixas[i][3] ? caixas[i][1] : caixas[i][3], bz = caixas[i][1] < caixas[i][3] ? caixas[i][3] : caixas[i][1];
        int rx = TX(ax), ry = TY(bz), rl = TX(bx) - rx, ra = TY(az) - ry;
        ret[k][0] = rx;
        ret[k][1] = ry;
        ret[k][2] = rl < 1 ? 1 : rl;
        ret[k][3] = ra < 1 ? 1 : ra;
        k++;
    }
    if (jx) *jx = TX(px);
    if (jy) *jy = TY(pz);
#undef TX
#undef TY
    return k;
}

int Caderno_Teste(char *msg, int max)
{
    static Caderno antes;
    antes = s_c;
    Caderno_Limpar();
    int nova = Caderno_Nota(7, "Bilhete", "A chave esta no poco.");
    int repetida = Caderno_Nota(7, "Outro", "outro texto");
    Caderno_Nota(3, "Diario do pai", "Nao abra o porao.");
    int invalida = Caderno_Nota(0, "x", "y");
    char longo[400];
    memset(longo, 'a', sizeof longo - 1);
    longo[sizeof longo - 1] = 0;
    Caderno_Nota(9, "Longo", longo);
    int num0, num1;
    const char *ti0 = "", *tx2 = ""; /* AE3: sem a nota, o strlen(tx2) lia lixo */
    Caderno_NotaInfo(0, &num0, &ti0, 0);
    Caderno_NotaInfo(1, &num1, 0, 0);
    Caderno_NotaInfo(2, 0, 0, &tx2);
    int notas = nova == 1 && repetida == 0 && invalida == -1 && Caderno_Notas() == 3 && num0 == 7 && num1 == 3 && strcmp(ti0, "Bilhete") == 0 &&
                (int)strlen(tx2) == CADERNO_TEXTO - 1;
    int corte = (int)strlen(tx2);
    Caderno_VerSala(111);
    Caderno_VerSala(222);
    Caderno_VerSala(111);
    int salas = Caderno_SalaVista(111) && Caderno_SalaVista(222) && !Caderno_SalaVista(333);
    /* o arquivo volta igual */
    static unsigned char buf[12288];
    int tam = Caderno_Gravar(buf, (int)sizeof buf);
    Caderno_Limpar();
    int lidas = Caderno_Ler(buf, tam);
    const char *tx1;
    Caderno_NotaInfo(1, 0, 0, &tx1);
    int volta = lidas == 3 && Caderno_SalaVista(222) && strcmp(tx1, "Nao abra o porao.") == 0;
    buf[12] ^= 1;
    int recusou = Caderno_Ler(buf, tam) == -1 && Caderno_Notas() == 3;
    /* o mapa: duas caixas de 0..4 e 6..10 em x, 0..2 em z; o jogador em (5, 1); o retângulo de 120 x 60 em (10, 20) */
    const float cx[2][4] = { { 0, 0, 4, 2 }, { 10, 2, 6, 0 } };
    int ret[2][4], jx = 0, jy = 0;
    int nr = Caderno_MapaRetangulos(cx, 2, 5.0f, 1.0f, 10, 20, 120, 60, ret, 2, &jx, &jy);
    int dentro = 1;
    for (int i = 0; i < nr; i++)
        if (ret[i][0] < 10 || ret[i][1] < 20 || ret[i][0] + ret[i][2] > 130 || ret[i][1] + ret[i][3] > 80) dentro = 0;
    int mapa = nr == 2 && dentro && ret[0][0] < jx && jx < ret[1][0] && ret[0][2] == ret[1][2] && jx >= 68 && jx <= 72 && jy >= 48 && jy <= 52;

    s_c = antes;
    int ok = notas && salas && volta && recusou && mapa;
    if (msg)
        snprintf(msg, (size_t)max, "notas %d (nova %d, repetida %d, texto cortado em %d), salas %d, arquivo de %d bytes volta %d, estragado recusado %d, mapa %d (jogador em %d,%d)%s",
                 notas, nova, repetida, corte, salas, tam, volta, recusou, mapa, jx, jy, ok ? "" : " falhou");
    return ok;
}
