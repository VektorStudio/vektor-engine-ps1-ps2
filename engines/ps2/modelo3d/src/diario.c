#include "diario.h"

#include <stdio.h>
#include <string.h>

typedef struct {
    unsigned char tipo, sala;
    short valor;
    unsigned int quadro;
} Entrada;

static Entrada s_fila[DIARIO_MAX];
static int s_ini, s_n;
static unsigned int s_contador;

static unsigned int Soma(const unsigned char *p, int n)
{
    unsigned int h = 2166136261u;
    for (int i = 0; i < n; i++) h = (h ^ p[i]) * 16777619u;
    return h;
}

void Diario_Anotar(int tipo, int sala, int valor, unsigned int quadro)
{
    s_contador++;
    if (valor > 32767) valor = 32767;
    if (valor < -32768) valor = -32768;
    int pos = (s_ini + s_n) % DIARIO_MAX;
    if (s_n == DIARIO_MAX) s_ini = (s_ini + 1) % DIARIO_MAX; /* cheia: a mais antiga dá lugar */
    else s_n++;
    s_fila[pos].tipo = (unsigned char)tipo;
    s_fila[pos].sala = (unsigned char)(sala & 0xFF);
    s_fila[pos].valor = (short)valor;
    s_fila[pos].quadro = quadro ? quadro : s_contador;
}

static int Diario_Quantos(void) { return s_n; }

static int Diario_Entrada(int i, int *tipo, int *sala, int *valor, unsigned int *quadro)
{
    if (i < 0 || i >= s_n) return 0;
    const Entrada *e = &s_fila[(s_ini + i) % DIARIO_MAX];
    if (tipo) *tipo = e->tipo;
    if (sala) *sala = e->sala;
    if (valor) *valor = e->valor;
    if (quadro) *quadro = e->quadro;
    return 1;
}

static void Diario_Limpar(void)
{
    s_ini = s_n = 0;
    s_contador = 0;
}

static void PorU32(unsigned char *p, unsigned int v)
{
    p[0] = (unsigned char)v;
    p[1] = (unsigned char)(v >> 8);
    p[2] = (unsigned char)(v >> 16);
    p[3] = (unsigned char)(v >> 24);
}

/* byte a byte pelo volatile: sem ele o gcc do EE junta os 4 bytes num lwl/lwr, que no R5900 pode deixar os bits de cima do
 * registrador de 64 bits diferentes dos da soma, e a comparação reprova (visto no PCSX2) */
static unsigned int LerU32(const unsigned char *b)
{
    const volatile unsigned char *p = b;
    unsigned int v = p[0];
    v |= (unsigned int)p[1] << 8;
    v |= (unsigned int)p[2] << 16;
    v |= (unsigned int)p[3] << 24;
    return v;
}

int Diario_Gravar(unsigned char *buf, int max)
{
    int tam = 4 + 2 + s_n * 8 + 4;
    if (!buf || max < tam) return -1;
    memcpy(buf, "DIA2", 4);
    buf[4] = (unsigned char)s_n;
    buf[5] = (unsigned char)(s_n >> 8);
    unsigned char *p = buf + 6;
    for (int i = 0; i < s_n; i++, p += 8) {
        const Entrada *e = &s_fila[(s_ini + i) % DIARIO_MAX];
        p[0] = e->tipo;
        p[1] = e->sala;
        p[2] = (unsigned char)(e->valor & 0xFF);
        p[3] = (unsigned char)((e->valor >> 8) & 0xFF);
        PorU32(p + 4, e->quadro);
    }
    PorU32(p, Soma(buf, tam - 4));
    return tam;
}

static int Diario_Ler(const unsigned char *buf, int n)
{
    if (!buf || n < 10 || memcmp(buf, "DIA2", 4) != 0) return -1;
    int q = buf[4] | (buf[5] << 8);
    if (q > DIARIO_MAX || n != 4 + 2 + q * 8 + 4) return -1;
    if (Soma(buf, n - 4) != LerU32(buf + n - 4)) return -1;
    Diario_Limpar();
    const unsigned char *p = buf + 6;
    for (int i = 0; i < q; i++, p += 8) {
        s_fila[i].tipo = p[0];
        s_fila[i].sala = p[1];
        s_fila[i].valor = (short)(p[2] | (p[3] << 8));
        s_fila[i].quadro = LerU32(p + 4);
    }
    s_n = q;
    return q;
}

int Diario_Teste(char *msg, int max)
{
    Diario_Limpar();
    Diario_Anotar(DIARIO_SALA, 3, 0, 100u);
    Diario_Anotar(DIARIO_QUADRO_LENTO, 3, 21, 0u);
    Diario_Anotar(DIARIO_MORTE, 4, -5, 300u);
    int t0, s0, v0, t2, s2, v2;
    unsigned int q0, q1, q2;
    Diario_Entrada(0, &t0, &s0, &v0, &q0);
    Diario_Entrada(1, 0, 0, 0, &q1);
    Diario_Entrada(2, &t2, &s2, &v2, &q2);
    int ordem = Diario_Quantos() == 3 && t0 == DIARIO_SALA && q0 == 100u && q1 == 2u && t2 == DIARIO_MORTE && s2 == 4 && v2 == -5 && q2 == 300u;
    /* enche além do limite (3 + DIARIO_MAX + 2): as 5 primeiras saem e a mais antiga passa a ser o save de valor 2 */
    for (int i = 0; i < DIARIO_MAX + 2; i++) Diario_Anotar(DIARIO_SAVE, 1, i, 0u);
    int v_antiga = -1, t_antiga = 0;
    Diario_Entrada(0, &t_antiga, 0, &v_antiga, 0);
    int cheia = Diario_Quantos() == DIARIO_MAX && t_antiga == DIARIO_SAVE && v_antiga == 2;
    /* o arquivo volta igual */
    static unsigned char buf[4 + 2 + DIARIO_MAX * 8 + 4];
    int tam = Diario_Gravar(buf, (int)sizeof buf);
    int ultimo_v = 0;
    Diario_Entrada(DIARIO_MAX - 1, 0, 0, &ultimo_v, 0);
    Diario_Limpar();
    int lidas = Diario_Ler(buf, tam), depois_v = 0;
    Diario_Entrada(DIARIO_MAX - 1, 0, 0, &depois_v, 0);
    int volta = tam == (int)sizeof buf && lidas == DIARIO_MAX && depois_v == ultimo_v;
    buf[10] ^= 0x40; /* um bit trocado: a soma não bate */
    int recusou = Diario_Ler(buf, tam) == -1 && Diario_Quantos() == DIARIO_MAX;
    int pequeno = Diario_Gravar(buf, 8) == -1;
    Diario_Limpar();
    int ok = ordem && cheia && volta && recusou && pequeno;
    if (msg)
        snprintf(msg, (size_t)max, "ordem %d, cheia de %d com a mais antiga v=%d %d, arquivo de %d bytes volta %d, estragado recusado %d, sem espaco %d%s", ordem,
                 DIARIO_MAX, v_antiga, cheia, tam, volta, recusou, pequeno, ok ? "" : " falhou");
    return ok;
}
