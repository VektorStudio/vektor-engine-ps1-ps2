#include "som3d.h"

#include <math.h>
#include <stdio.h>

static int s_mono;
void Som3d_Mono(int mono) { s_mono = mono != 0; }

void Som3d_Conta(const float *v, float alcance, int volume_base, int *vol, int *pan)
{
    float d = sqrtf(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
    if (alcance <= SOM3D_PERTO) alcance = SOM3D_PERTO + 0.01f;
    float f = d <= SOM3D_PERTO ? 1.0f : (d >= alcance ? 0.0f : 1.0f - (d - SOM3D_PERTO) / (alcance - SOM3D_PERTO));
    *vol = (int)((float)volume_base * f + 0.5f);
    float p = d > 1e-3f ? 100.0f * v[0] / d : 0.0f;
    *pan = (int)(p < 0.0f ? p - 0.5f : p + 0.5f);
    if (*pan > 100) *pan = 100;
    if (*pan < -100) *pan = -100;
    if (s_mono) *pan = 0;
}

int Som3d_Teste(char *msg, int max)
{
    static const struct {
        float v[3];
        int vol, pan;
    } c[] = {
        { { 0.0f, 0.0f, 0.5f }, 100, 0 },     /* perto, na frente */
        { { 0.0f, 0.0f, 10.5f }, 50, 0 },     /* no meio do caminho: (10,5 - 1) / 19 = 0,5 */
        { { 0.0f, 0.0f, 25.0f }, 0, 0 },      /* fora do alcance */
        { { 3.0f, 0.0f, 0.0f }, 89, 100 },    /* à direita: (3 - 1) / 19 -> 0,895 */
        { { -3.0f, 0.0f, 0.0f }, 89, -100 },  /* à esquerda */
        { { 2.0f, 0.0f, 2.0f }, 90, 71 },     /* na diagonal: 2,83 m, x / d = 0,707 */
        { { 0.0f, 0.0f, -4.0f }, 84, 0 },     /* atrás: o mesmo lado da frente */
    };
    int erros = 0, n = (int)(sizeof c / sizeof c[0]);
    char pior[64] = "";
    for (int i = 0; i < n; i++) {
        int vol, pan;
        Som3d_Conta(c[i].v, SOM3D_ALCANCE, 100, &vol, &pan);
        if (vol < c[i].vol - 1 || vol > c[i].vol + 1 || pan < c[i].pan - 1 || pan > c[i].pan + 1) {
            erros++;
            snprintf(pior, sizeof pior, "; caso %d deu %d e %d", i, vol, pan);
        }
    }
    snprintf(msg, (size_t)max, "%d casos (perto 100, a 10,5 m 50, fora 0, direita +100, esquerda -100, diagonal 71, atras 0)%s", n, erros ? pior : "");
    return erros == 0;
}
