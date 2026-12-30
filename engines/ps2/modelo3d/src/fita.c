/* A fita do PS2 (item 49k): ver fita.h. */
#include "fita.h"
#include <fcntl.h>
#include <libpad.h>
#include <stdio.h>
#include <string.h>
#include <unistd.h>

#if defined(PS2_FITA_GRAVAR) || defined(PS2_FITA_REPETIR)
#define ENTRADAS FITA_ENTRADAS
#else
#define ENTRADAS 1024 /* fora dos builds de fita, só o FITATEST usa */
#endif

typedef struct {
    unsigned short rep, livre; /* quantos quadros seguidos iguais (1 = um) */
    FitaQuadro q;
} Entrada;

static Entrada s_e[ENTRADAS];
static int s_n;                   /* as entradas */
static int s_modo, s_quadro, s_total, s_final, s_pedido, s_segurado;
static u32 s_resumo;
static int s_ler, s_ler_rep;      /* na repetição: a entrada e quantas vezes ela já saiu */

int Fita_Modo(void) { return s_modo; }
int Fita_Atual(void) { return s_quadro; }
int Fita_QuadroFinal(void) { return s_final; }
u32 Fita_ResumoFinal(void) { return s_resumo; }
void Fita_PedirFim(void) { s_pedido = 1; }

u32 Fita_Resumo(const u32 *v, int n)
{
    u32 h = 2166136261u;
    for (int i = 0; i < n; i++)
        for (int k = 0; k < 4; k++) h = (h ^ ((v[i] >> (8 * k)) & 0xFF)) * 16777619u;
    return h;
}

static void Por32(unsigned char *p, u32 v)
{
    p[0] = (unsigned char)v;
    p[1] = (unsigned char)(v >> 8);
    p[2] = (unsigned char)(v >> 16);
    p[3] = (unsigned char)(v >> 24);
}

static u32 Ler32(const unsigned char *p) { return (u32)p[0] | ((u32)p[1] << 8) | ((u32)p[2] << 16) | ((u32)p[3] << 24); }

/* Para os testes: a fita em memória no formato do arquivo (bytes ou -1) e de volta. */
static int Fita_Serializar(unsigned char *buf, int max, u32 resumo, int quadro_final)
{
    int tam = 24 + FITA_ENTRADA * s_n;
    if (tam > max) return -1;
    memcpy(buf, FITA_MAGICA, 8);
    Por32(buf + 8, (u32)s_n);
    Por32(buf + 12, (u32)s_total);
    Por32(buf + 16, (u32)quadro_final);
    Por32(buf + 20, resumo);
    for (int i = 0; i < s_n; i++) {
        unsigned char *p = buf + 24 + FITA_ENTRADA * i;
        const Entrada *e = &s_e[i];
        p[0] = (unsigned char)e->rep;
        p[1] = (unsigned char)(e->rep >> 8);
        p[2] = p[3] = 0;
        Por32(p + 4, e->q.botoes);
        p[8] = (unsigned char)e->q.lx;
        p[9] = (unsigned char)e->q.ly;
        p[10] = (unsigned char)e->q.rx;
        p[11] = (unsigned char)e->q.ry;
        memcpy(p + 12, e->q.pressao, 12);
        for (int k = 0; k < 4; k++) {
            p[24 + 2 * k] = (unsigned char)e->q.lut[k];
            p[25 + 2 * k] = (unsigned char)(e->q.lut[k] >> 8);
        }
    }
    return tam;
}

static int Fita_Ler(const unsigned char *buf, int n)
{
    if (n < 24) return 0;
    int v2 = memcmp(buf, FITA_MAGICA, 8) == 0, tam_e = v2 ? FITA_ENTRADA : 24;
    if (!v2 && memcmp(buf, FITA_MAGICA_V1, 8) != 0) return 0;
    u32 ne = Ler32(buf + 8), total = Ler32(buf + 12);
    if (ne > ENTRADAS || n < 24 + tam_e * (int)ne) return 0;
    u32 soma = 0;
    for (u32 i = 0; i < ne; i++) {
        const unsigned char *p = buf + 24 + tam_e * i;
        Entrada *e = &s_e[i];
        e->rep = (unsigned short)(p[0] | (p[1] << 8));
        e->livre = 0;
        if (e->rep == 0) return 0;
        e->q.botoes = Ler32(p + 4);
        e->q.lx = (signed char)p[8];
        e->q.ly = (signed char)p[9];
        e->q.rx = (signed char)p[10];
        e->q.ry = (signed char)p[11];
        memcpy(e->q.pressao, p + 12, 12);
        for (int k = 0; k < 4; k++) e->q.lut[k] = v2 ? (u16)(p[24 + 2 * k] | (p[25 + 2 * k] << 8)) : 0;
        soma += e->rep;
    }
    if (soma != total) return 0; /* as entradas não somam os quadros: estragado */
    s_n = (int)ne;
    s_total = (int)total;
    s_final = (int)Ler32(buf + 16);
    s_resumo = Ler32(buf + 20);
    s_ler = s_ler_rep = 0;
    return s_total > 0 ? s_total : 0;
}

static void Gravar(const FitaQuadro *q)
{
    if (s_n > 0 && s_e[s_n - 1].rep < 65535 && memcmp(&s_e[s_n - 1].q, q, sizeof *q) == 0) s_e[s_n - 1].rep++;
    else if (s_n < ENTRADAS) {
        s_e[s_n].rep = 1;
        s_e[s_n].livre = 0;
        s_e[s_n].q = *q;
        s_n++;
    } else return; /* cheia: o quadro não entra (o Fita_Quadro pede o fim) */
    s_total++;
}

/* o próximo quadro da fita; 0 = acabou */
static int Proximo(FitaQuadro *q)
{
    if (s_ler >= s_n) return 0;
    *q = s_e[s_ler].q;
    if (++s_ler_rep >= s_e[s_ler].rep) {
        s_ler++;
        s_ler_rep = 0;
    }
    return 1;
}

int Fita_Iniciar(void)
{
    s_n = s_total = s_quadro = s_final = s_pedido = s_segurado = 0;
    s_resumo = 0;
#if defined(PS2_FITA_GRAVAR)
    s_modo = FITA_GRAVANDO;
    return 0;
#elif defined(PS2_FITA_REPETIR)
    static unsigned char buf[24 + FITA_ENTRADA * FITA_ENTRADAS];
    const char *arqs[] = { "host:FITA.BIN", "cdrom0:\\FITA.BIN;1" };
    for (unsigned k = 0; k < sizeof arqs / sizeof arqs[0]; k++) {
        int fd = open(arqs[k], O_RDONLY);
        if (fd < 0) continue;
        int n = (int)read(fd, buf, sizeof buf);
        close(fd);
        if (n > 0 && Fita_Ler(buf, n) > 0) {
            s_modo = FITA_REPETINDO;
            return s_total;
        }
    }
    s_modo = FITA_NADA;
    return 0;
#else
    s_modo = FITA_NADA;
    return 0;
#endif
}

int Fita_Demo(const unsigned char *buf, int n)
{
    s_quadro = s_final = s_pedido = s_segurado = 0;
    if (Fita_Ler(buf, n) <= 0) {
        s_modo = FITA_NADA;
        return 0;
    }
    s_final = 0; /* a demonstração não confere o resumo (o REPLAYTEST é dos builds de fita) */
    s_modo = FITA_REPETINDO;
    return s_total;
}

int Fita_Quadro(FitaQuadro *q)
{
    int parar = 0;
    if (s_modo == FITA_GRAVANDO) {
        Gravar(q);
        s_segurado = (q->botoes & (PAD_SELECT | PAD_START)) == (PAD_SELECT | PAD_START) ? s_segurado + 1 : 0;
        parar = s_pedido || s_segurado >= 120 || s_total >= PS2_FITA_QUADROS || s_n >= ENTRADAS;
    } else if (s_modo == FITA_REPETINDO) {
        if (!Proximo(q)) {
            memset(q, 0, sizeof *q); /* a fita acabou: o controle solto */
            s_modo = FITA_NADA;
        }
    }
    s_quadro++;
    return parar;
}

int Fita_Parar(u32 resumo)
{
    if (s_modo != FITA_GRAVANDO) return -1;
    s_modo = FITA_NADA;
    s_final = s_quadro;
    s_resumo = resumo;
#if defined(PS2_FITA_GRAVAR)
    static unsigned char buf[24 + FITA_ENTRADA * FITA_ENTRADAS];
    int tam = Fita_Serializar(buf, (int)sizeof buf, resumo, s_quadro);
    if (tam < 0) return -1;
    int fd = open("host:FITA.BIN", O_WRONLY | O_CREAT | O_TRUNC);
    if (fd < 0) return -1;
    int w = (int)write(fd, buf, (size_t)tam);
    close(fd);
    return w == tam ? tam : -1;
#else
    return 0;
#endif
}

/* ------------------------------------------------------------------ FITATEST */

static void Falso(int f, FitaQuadro *q)
{
    memset(q, 0, sizeof *q);
    /* trechos: parado, andando (o analógico), pulando (o X), girando (o L1) e apertando com pressão */
    if (f >= 60 && f < 200) q->ly = -100;
    if (f >= 120 && f < 124) q->botoes |= PAD_CROSS;
    if (f >= 250 && f < 330) {
        q->botoes |= PAD_L1;
        q->lx = (signed char)((f - 250) % 50 - 25); /* muda todo quadro: uma entrada por quadro */
    }
    if (f >= 400 && f < 460) {
        q->botoes |= PAD_SQUARE;
        q->pressao[7] = (unsigned char)(100 + (f - 400) / 10);
    }
    /* os lutadores (item 55): o 2º e o 4º apertando em trechos */
    if (f >= 500 && f < 540) q->lut[1] = 0x0012;
    if (f >= 520 && f < 560) q->lut[3] = 0x0121;
}

int Fita_Teste(char *msg, int max)
{
    int modo = s_modo;
    s_n = s_total = s_quadro = s_pedido = s_segurado = 0;
    s_modo = FITA_GRAVANDO;
    FitaQuadro q;
    for (int f = 0; f < 600; f++) {
        Falso(f, &q);
        Fita_Quadro(&q);
    }
    int entradas = s_n, quadros = s_total;
    static unsigned char buf[24 + FITA_ENTRADA * 1024];
    static const u32 palavras[4] = { 0x31325350u, 0x61746966u, 0x74736574u, 600u };
    u32 resumo = Fita_Resumo(palavras, 4);
    int tam = Fita_Serializar(buf, (int)sizeof buf, resumo, 600);
    int erros = 0;
    /* estragado: a mágica, e as entradas que não somam os quadros */
    unsigned char ruim[64];
    memcpy(ruim, buf, sizeof ruim);
    ruim[0] = 'X';
    erros += Fita_Ler(ruim, (int)sizeof ruim) != 0;
    unsigned char r0 = buf[24], r1 = buf[25];
    buf[24] = buf[25] = 0; /* a 1ª entrada com 0 repetições */
    erros += Fita_Ler(buf, tam) != 0;
    buf[24] = r0;
    buf[25] = r1;
    erros += Fita_Ler(buf, tam - FITA_ENTRADA) != 0; /* cortado no meio */
    {
        /* a versão 1 (sem os lutadores) ainda é lida: as 2 primeiras entradas convertidas, os lutadores em 0 */
        unsigned char v1[24 + 2 * 24];
        memcpy(v1, FITA_MAGICA_V1, 8);
        memcpy(v1 + 8, buf + 8, 16);
        u32 rep2 = (u32)(buf[24] | (buf[25] << 8)) + (u32)(buf[24 + FITA_ENTRADA] | (buf[25 + FITA_ENTRADA] << 8));
        Por32(v1 + 8, 2);
        Por32(v1 + 12, rep2);
        memcpy(v1 + 24, buf + 24, 24);
        memcpy(v1 + 48, buf + 24 + FITA_ENTRADA, 24);
        erros += Fita_Ler(v1, (int)sizeof v1) != (int)rep2 || s_e[0].q.lut[0] != 0 || s_e[1].q.botoes != Ler32(buf + 24 + FITA_ENTRADA + 4);
    }
    /* de volta e repetida igual, quadro a quadro */
    s_n = s_total = 0;
    erros += Fita_Ler(buf, tam) != 600 || Fita_QuadroFinal() != 600 || Fita_ResumoFinal() != resumo;
    s_modo = FITA_REPETINDO;
    s_quadro = 0;
    int diferentes = 0;
    for (int f = 0; f < 600; f++) {
        FitaQuadro esperado, r;
        Falso(f, &esperado);
        memset(&r, 0xAB, sizeof r);
        Fita_Quadro(&r);
        diferentes += memcmp(&r, &esperado, sizeof r) != 0;
    }
    /* depois do fim: o controle solto e o modo fora */
    memset(&q, 0xAB, sizeof q);
    Fita_Quadro(&q);
    FitaQuadro zero;
    memset(&zero, 0, sizeof zero);
    erros += diferentes != 0 || memcmp(&q, &zero, sizeof q) != 0 || s_modo != FITA_NADA;
    /* a compactação: 600 quadros em bem menos entradas (só o trecho do L1 muda todo quadro) */
    erros += entradas >= 200 || entradas < 80 || quadros != 600;
    s_n = s_total = s_quadro = 0;
    s_modo = modo;
    snprintf(msg, (size_t)max, "600 quadros em %d entradas (%d bytes), lidos de volta e repetidos iguais (%d diferentes); o arquivo estragado recusado",
             entradas, tam, diferentes);
    return erros == 0;
}
