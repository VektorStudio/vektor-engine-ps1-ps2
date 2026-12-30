#include "fonemas.h"

#include <stdio.h>
#include <string.h>

/* as durações com a velocidade 1, em quadros */
#define Q_VOGAL 7
#define Q_CONSOANTE 4
#define Q_ESPACO 3
#define Q_PAUSA 14 /* . , ! ? ; : */

/* Lê um caractere do UTF-8 e devolve a letra base minúscula (o acento tirado; 'c' para o ç), 0 no fim. Os outros
 * caracteres de 2 a 4 bytes viram ' '. */
static int Letra(const unsigned char **p)
{
    const unsigned char *s = *p;
    if (!*s) return 0;
    if (*s < 0x80) {
        *p = s + 1;
        int c = *s;
        return c >= 'A' && c <= 'Z' ? c - 'A' + 'a' : c;
    }
    if ((*s & 0xE0) == 0xC0 && s[1]) {
        *p = s + 2;
        if (*s != 0xC3) return ' ';
        int b = s[1] & 0x1F; /* o mesmo para a maiúscula (0x80..0x9F) e a minúscula (0xA0..0xBF) */
        if (b <= 0x05) return 'a';            /* à á â ã ä å */
        if (b == 0x07) return 'c';            /* ç */
        if (b >= 0x08 && b <= 0x0B) return 'e'; /* è é ê ë */
        if (b >= 0x0C && b <= 0x0F) return 'i'; /* ì í î ï */
        if (b == 0x11) return 'n';            /* ñ */
        if (b >= 0x12 && b <= 0x16) return 'o'; /* ò ó ô õ ö */
        if (b >= 0x19 && b <= 0x1C) return 'u'; /* ù ú û ü */
        return ' ';
    }
    int n = (*s & 0xF0) == 0xE0 ? 3 : 4;
    for (int i = 0; i < n && *s; i++) s++;
    *p = s;
    return ' ';
}

static void Forma(int c, int prox, int *boca, int *quadros)
{
    switch (c) {
    case 'a': *boca = BOCA_A; *quadros = Q_VOGAL; return;
    case 'e': case 'i': case 'y': *boca = BOCA_I; *quadros = Q_VOGAL; return;
    case 'o': case 'u': case 'w': *boca = BOCA_O; *quadros = Q_VOGAL; return;
    case 'm': case 'b': case 'p': *boca = BOCA_FECHADA; *quadros = Q_CONSOANTE; return;
    case 'f': case 'v': case 's': case 'z': case 'x': case 'j': *boca = BOCA_DENTES; *quadros = Q_CONSOANTE; return;
    case 'c': *boca = prox == 'h' ? BOCA_DENTES : BOCA_CONSOANTE; *quadros = Q_CONSOANTE; return;
    case 'h': *boca = -1; *quadros = 0; return; /* mudo (o h do lh, nh, ch e do começo) */
    case '.': case ',': case '!': case '?': case ';': case ':': *boca = BOCA_FECHADA; *quadros = Q_PAUSA; return;
    case ' ': case '\n': case '\t': case '-': *boca = BOCA_FECHADA; *quadros = Q_ESPACO; return;
    default:
        if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')) {
            *boca = BOCA_CONSOANTE;
            *quadros = Q_CONSOANTE;
        } else {
            *boca = -1;
            *quadros = 0;
        }
    }
}

int Fonemas_Texto(const char *texto, float velocidade, Fonema *f, int max)
{
    if (!texto || !f || max <= 0) return 0;
    if (velocidade < 0.25f) velocidade = 0.25f;
    if (velocidade > 4.0f) velocidade = 4.0f;
    const unsigned char *p = (const unsigned char *)texto;
    int n = 0, c = Letra(&p);
    while (c) {
        const unsigned char *q = p;
        int prox = Letra(&q), boca, quadros;
        Forma(c, prox, &boca, &quadros);
        if (boca >= 0) {
            int d = (int)((float)quadros / velocidade + 0.5f);
            if (d < 1) d = 1;
            if (n > 0 && f[n - 1].boca == boca && f[n - 1].quadros + d <= 255) {
                f[n - 1].quadros = (unsigned char)(f[n - 1].quadros + d); /* a mesma forma seguida: uma só */
            } else {
                if (n >= max) break;
                f[n].boca = (unsigned char)boca;
                f[n].quadros = (unsigned char)(d > 255 ? 255 : d);
                n++;
            }
        }
        c = prox;
        p = q;
    }
    return n;
}

static int Total(const Fonema *f, int n)
{
    int t = 0;
    for (int i = 0; i < n; i++) t += f[i].quadros;
    return t;
}

int Fonemas_Teste(char *msg, int max)
{
    Fonema f[64];
    /* "ama": a abre, m fecha, a abre */
    int n1 = Fonemas_Texto("ama", 1.0f, f, 64);
    int ama = n1 == 3 && f[0].boca == BOCA_A && f[1].boca == BOCA_FECHADA && f[2].boca == BOCA_A && f[0].quadros == Q_VOGAL;
    /* o acento: "Ó, pé" = o redondo, a pausa da vírgula (o espaço junta com ela), o p fechado e o e */
    int n2 = Fonemas_Texto("\xC3\x93, p\xC3\xA9", 1.0f, f, 64);
    int acento = n2 == 3 && f[0].boca == BOCA_O && f[1].boca == BOCA_FECHADA && f[1].quadros == Q_PAUSA + Q_ESPACO + Q_CONSOANTE && f[2].boca == BOCA_I;
    /* "chá": o ch mostra os dentes (o h é mudo) */
    int n3 = Fonemas_Texto("ch\xC3\xA1", 1.0f, f, 64);
    int ch = n3 == 2 && f[0].boca == BOCA_DENTES && f[1].boca == BOCA_A;
    /* a pressa: a mesma frase com a velocidade 2 dura cerca da metade */
    const char *frase = "N\xC3\xA3o abra o por\xC3\xA3o.";
    int n4 = Fonemas_Texto(frase, 1.0f, f, 64), t1 = Total(f, n4);
    int n5 = Fonemas_Texto(frase, 2.0f, f, 64), t2 = Total(f, n5);
    int pressa = n4 > 6 && n5 == n4 && t2 * 2 >= t1 - n4 && t2 * 2 <= t1 + n4;
    /* o limite */
    int n6 = Fonemas_Texto(frase, 1.0f, f, 3);
    int limite = n6 == 3 && Fonemas_Texto("", 1.0f, f, 64) == 0 && Fonemas_Texto(0, 1.0f, f, 64) == 0;
    int ok = ama && acento && ch && pressa && limite;
    if (msg)
        snprintf(msg, (size_t)max, "ama %d, acento e pausa %d, ch %d, a frase com %d fonemas: %d quadros, com a pressa 2: %d %d, limite %d%s", ama, acento, ch, n4,
                 t1, t2, pressa, limite, ok ? "" : " falhou");
    return ok;
}
