#include "savever.h"

#include <stdio.h>
#include <string.h>

int Save_Montar(char *out, int max, int versao, const char *texto, int n)
{
    if (!out || max <= 0 || n < 0 || versao < 0) return -1;
    int h = snprintf(out, (size_t)max, "PS2V%d\n", versao);
    if (h < 0 || h + n > max) return -1;
    if (n > 0) memcpy(out + h, texto, (size_t)n);
    return h + n;
}

int Save_Ler(const char *buf, int n, int *versao)
{
    if (versao) *versao = 0;
    if (!buf || n < 6 || memcmp(buf, "PS2V", 4) != 0) return 0;
    int v = 0, i = 4;
    while (i < n && i < 14 && buf[i] >= '0' && buf[i] <= '9') v = v * 10 + (buf[i++] - '0');
    if (i == 4 || i >= n || buf[i] != '\n') return 0; /* não é o cabeçalho: o texto inteiro */
    if (versao) *versao = v;
    return i + 1;
}

int Save_LugarBom(const Caixa *caixas, int n, float raio, float *x, float *z)
{
    int mudou = 0;
    for (int passada = 0; passada < 8; passada++) {
        int dentro = 0;
        for (int i = 0; i < n; i++) {
            const Caixa *c = &caixas[i];
            if (c->max[1] < 0.3f) continue; /* o chão e o degrau baixo não barram */
            float x0 = c->min[0] - raio, x1 = c->max[0] + raio, z0 = c->min[2] - raio, z1 = c->max[2] + raio;
            if (*x <= x0 || *x >= x1 || *z <= z0 || *z >= z1) continue;
            /* o lado mais perto (com 1 cm a mais, para não ficar encostado na borda) */
            float d[4] = { *x - x0, x1 - *x, *z - z0, z1 - *z };
            int m = 0;
            for (int k = 1; k < 4; k++)
                if (d[k] < d[m]) m = k;
            if (m == 0) *x = x0 - 0.01f;
            else if (m == 1) *x = x1 + 0.01f;
            else if (m == 2) *z = z0 - 0.01f;
            else *z = z1 + 0.01f;
            dentro = mudou = 1;
        }
        if (!dentro) break;
    }
    return mudou;
}

int Save_Teste(char *msg, int max)
{
    char buf[64];
    int t = Save_Montar(buf, (int)sizeof buf, 7, "x=1;y=2", 7), v = -1;
    int ini = t > 0 ? Save_Ler(buf, t, &v) : -1;
    int volta = t == 13 && v == 7 && ini == 6 && memcmp(buf + ini, "x=1;y=2", 7) == 0;
    int v0 = -1, ini0 = Save_Ler("x=1;y=2", 7, &v0);
    int antigo = v0 == 0 && ini0 == 0;
    int cabe = Save_Montar(buf, 8, 1, "texto longo demais", 18) == -1;
    /* a parede de 4 m de x = 0 a 0,2 e uma caixa colada nela (0,2 a 1,0): o ponto em x = 0,15 sai pelo lado de x < 0 */
    Caixa c[3] = { { { 0.0f, 0.0f, -2.0f }, { 0.2f, 2.5f, 2.0f } }, { { 0.2f, 0.0f, -0.5f }, { 1.0f, 1.0f, 0.5f } },
                   { { -5.0f, -0.1f, -5.0f }, { 5.0f, 0.0f, 5.0f } } };
    float x = 0.15f, z = 0.0f;
    int saiu = Save_LugarBom(c, 3, 0.3f, &x, &z);
    int fora = saiu && x < -0.3f;
    /* dentro da caixa colada, mais perto do lado de x = 1: sai para x > 1,3 */
    float x2 = 0.9f, z2 = 0.0f;
    int saiu2 = Save_LugarBom(c, 3, 0.3f, &x2, &z2) && x2 > 1.3f;
    float xb = 3.0f, zb = 3.0f;
    int bom = !Save_LugarBom(c, 3, 0.3f, &xb, &zb) && xb == 3.0f && zb == 3.0f;
    int ok = volta && antigo && cabe && fora && saiu2 && bom;
    if (msg)
        snprintf(msg, (size_t)max, "cabecalho volta %d (versao %d), save antigo versao 0 %d, sem espaco %d; dentro da parede -> x=%.0f cm %d, na caixa -> x=%.0f cm %d, o lugar bom fica %d%s",
                 volta, v, antigo, cabe, (double)(x * 100.0f), fora, (double)(x2 * 100.0f), saiu2, bom, ok ? "" : " falhou");
    return ok;
}
