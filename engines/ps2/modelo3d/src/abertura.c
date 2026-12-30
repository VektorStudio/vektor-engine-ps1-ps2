/* A abertura em fases do PS2 (ver abertura.h). */
#include "abertura.h"

#include <math.h>
#include <stdio.h>

static int Abertura_Curva(int fr, int len, int curva)
{
    if (len <= 0 || fr >= len) return 128;
    if (fr <= 0) return 0;
    float t = (float)fr / (float)len;
    if (curva == ABERTURA_SUAVE) t = (1.0f - cosf(3.14159265f * t)) * 0.5f;
    int v = (int)(t * 128.0f + 0.5f);
    return v < 0 ? 0 : v > 128 ? 128 : v;
}

int Abertura_Quadros(const Ps2FaseAbertura *f) { return (int)f->aparecer + f->ficar + f->sumir; }

int Abertura_Brilho(const Ps2FaseAbertura *f, int fr)
{
    if (fr < f->aparecer) return Abertura_Curva(fr, f->aparecer, f->curva);
    fr -= f->aparecer;
    if (fr < f->ficar) return 128;
    fr -= f->ficar;
    if (fr >= f->sumir) return 0;
    return 128 - Abertura_Curva(fr + 1, f->sumir, f->curva);
}

int Abertura_Teste(char *msg, int max)
{
    const Ps2FaseAbertura f = { 0, 10, 20, 30, ABERTURA_SUAVE, 40, 60, 40, { 10, 20, 30 }, 0 };
    const Ps2FaseAbertura l = { 0, 0, 0, 0, ABERTURA_LINEAR, 40, 60, 40, { 0, 0, 0 }, 0 };
    const Ps2FaseAbertura z = { 0, 0, 0, 0, ABERTURA_LINEAR, 0, 5, 0, { 0, 0, 0 }, 0 };
    int pontas = Abertura_Curva(0, 40, ABERTURA_SUAVE) == 0 && Abertura_Curva(40, 40, ABERTURA_SUAVE) == 128 &&
                 Abertura_Curva(20, 40, ABERTURA_SUAVE) == 64 && Abertura_Curva(20, 40, ABERTURA_LINEAR) == 64;
    int lenta = Abertura_Curva(10, 40, ABERTURA_SUAVE) < Abertura_Curva(10, 40, ABERTURA_LINEAR);
    int sobe = 1, desce = 1;
    for (int i = 1; i < 40; i++) {
        sobe &= Abertura_Brilho(&f, i) >= Abertura_Brilho(&f, i - 1);
        desce &= Abertura_Brilho(&f, 100 + i) <= Abertura_Brilho(&f, 100 + i - 1);
    }
    int ficar = Abertura_Brilho(&f, 40) == 128 && Abertura_Brilho(&f, 70) == 128 && Abertura_Brilho(&f, 99) == 128;
    int fim = Abertura_Brilho(&f, 139) < 8 && Abertura_Brilho(&f, 140) == 0 && Abertura_Quadros(&f) == 140;
    /* o sumir espelha o aparecer: o mesmo brilho a k quadros do ficar */
    int espelho = 1;
    for (int k = 1; k < 40; k++) espelho &= Abertura_Brilho(&l, 40 - k) == Abertura_Brilho(&l, 99 + k);
    int zero = Abertura_Brilho(&z, 0) == 128 && Abertura_Brilho(&z, 4) == 128 && Abertura_Quadros(&z) == 5;
    int ok = pontas && lenta && sobe && desce && ficar && fim && espelho && zero;
    snprintf(msg, (size_t)max, "a curva: pontas %d, suave mais lenta no comeco %d (%d contra %d da linear), sobe %d, desce %d, ficar %d, fim %d, espelho %d, sem aparecer %d",
             pontas, lenta, Abertura_Curva(10, 40, ABERTURA_SUAVE), Abertura_Curva(10, 40, ABERTURA_LINEAR), sobe, desce, ficar, fim, espelho, zero);
    return ok;
}

int Abertura_BootEstilizado(int fr, float *brilho, float *escala, char *titulo, int max)
{
    const int total = 150;
    if (fr < 0) fr = 0;
    float t = fr < 45 ? (float)fr / 45.0f : (fr < 105 ? 1.0f : (float)(total - fr) / 45.0f);
    if (t < 0.0f) t = 0.0f;
    if (brilho) *brilho = (1.0f - cosf(3.14159265f * t)) * 0.5f;
    if (escala) *escala = 0.72f + 0.28f * t;
    if (titulo && max > 0) snprintf(titulo, (size_t)max, "VEKTOR ENGINE PS2");
    return fr < total;
}

int Abertura_TesteBoot(char *msg, int max)
{
    float b0 = 0.0f, b1 = 0.0f, s1 = 0.0f, sf = 0.0f;
    char tit[32] = "";
    int a0 = Abertura_BootEstilizado(0, &b0, &sf, tit, sizeof tit);
    int a1 = Abertura_BootEstilizado(60, &b1, &s1, tit, sizeof tit);
    int af = Abertura_BootEstilizado(160, &b0, &sf, tit, sizeof tit);
    int ok = a0 && a1 && !af && b1 > 0.99f && s1 > 0.99f && tit[0] == 'V';
    snprintf(msg, (size_t)max, "boot='%s' ativo=(%d,%d) fim=%d b=%.2f s=%.2f", tit, a0, a1, af, (double)b1, (double)s1);
    return ok;
}
