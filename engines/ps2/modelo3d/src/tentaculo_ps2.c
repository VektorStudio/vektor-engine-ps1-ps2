#include "tentaculo_ps2.h"
#include <math.h>
#include <stdio.h>
#include <string.h>

static TentaculoPs2 s_tents[TENT2_MAX];

void Tent2_Limpar(void)
{
    memset(s_tents, 0, sizeof s_tents);
}

int Tent2_Adicionar(float x, float y, float z, float comp, int segs, int modo)
{
    for (int i = 0; i < TENT2_MAX; i++) {
        if (!s_tents[i].ativo) {
            TentaculoPs2 *t = &s_tents[i];
            memset(t, 0, sizeof *t);
            t->ativo = 1;
            t->base[0] = x; t->base[1] = y; t->base[2] = z;
            t->alvo[0] = x; t->alvo[1] = y + (comp > 0.2f ? comp : 2.5f); t->alvo[2] = z + 1.0f;
            t->comprimento = comp > 0.2f ? comp : 2.5f;
            t->segmentos = segs < 4 ? 4 : (segs > TENT2_SEG_MAX ? TENT2_SEG_MAX : segs);
            t->modo = (modo >= 0 && modo <= TENT2_WHIP) ? modo : TENT2_SWAY;
            t->amplitude = 0.45f;
            t->raio_base = 0.24f;
            t->raio_ponta = 0.06f;
            t->freq = 2.4f;
            Tent2_Avaliar(t, 0.0f);
            return i;
        }
    }
    return -1;
}

int Tent2_Alvo(int id, float tx, float ty, float tz)
{
    if (id < 0 || id >= TENT2_MAX || !s_tents[id].ativo) return 0;
    s_tents[id].alvo[0] = tx;
    s_tents[id].alvo[1] = ty;
    s_tents[id].alvo[2] = tz;
    return 1;
}

int Tent2_Avaliar(TentaculoPs2 *t, float dt)
{
    if (!t || !t->ativo) return 0;
    t->tempo += dt;
    int n = t->segmentos;
    float seg = t->comprimento / (float)n;
    float dx = t->alvo[0] - t->base[0], dy = t->alvo[1] - t->base[1], dz = t->alvo[2] - t->base[2];
    float len = sqrtf(dx * dx + dy * dy + dz * dz);
    if (len < 0.001f) { dx = 0.0f; dy = 1.0f; dz = 0.0f; len = 1.0f; }
    float dir[3] = { dx / len, dy / len, dz / len };

    t->nos[0][0] = t->base[0];
    t->nos[0][1] = t->base[1];
    t->nos[0][2] = t->base[2];

    for (int i = 1; i <= n; i++) {
        float u = (float)i / (float)n;
        float sway = sinf(t->tempo * t->freq + u * 4.5f) * t->amplitude * u;
        float rise = (t->modo == TENT2_RAISE || t->modo == TENT2_LUNGE) ? sinf(u * 3.1415927f) * 0.6f : 0.0f;
        float curl = t->modo == TENT2_CURL ? sinf(u * 6.2831853f) * 0.4f * u : 0.0f;
        float whip = t->modo == TENT2_WHIP ? sinf(t->tempo * 6.0f - u * 5.0f) * t->amplitude * u * 1.6f : 0.0f;
        t->nos[i][0] = t->nos[i - 1][0] + dir[0] * seg + (sway + whip + curl) * seg;
        t->nos[i][1] = t->nos[i - 1][1] + dir[1] * seg + rise * seg;
        t->nos[i][2] = t->nos[i - 1][2] + dir[2] * seg + cosf(t->tempo * t->freq + u * 3.5f) * t->amplitude * 0.35f * seg;
    }
    return n + 1;
}

void Tent2_Passo(float dt)
{
    for (int i = 0; i < TENT2_MAX; i++)
        if (s_tents[i].ativo) Tent2_Avaliar(&s_tents[i], dt);
}

const TentaculoPs2 *Tent2_Obter(int id)
{
    return (id >= 0 && id < TENT2_MAX && s_tents[id].ativo) ? &s_tents[id] : 0;
}

int Tent2_Teste(char *msg, int max)
{
    Tent2_Limpar();
    int id = Tent2_Adicionar(0.0f, 0.0f, 0.0f, 4.0f, 12, TENT2_LUNGE);
    Tent2_Alvo(id, 3.0f, 1.5f, 2.0f);
    float x0 = s_tents[id].nos[12][0];
    Tent2_Passo(0.25f);
    float x1 = s_tents[id].nos[12][0];
    int mov = fabsf(x1 - x0) > 0.01f;
    int nos = s_tents[id].segmentos + 1;
    Tent2_Limpar();
    snprintf(msg, (size_t)max, "nos=%d mov=%d x=%.2f->%.2f", nos, mov, (double)x0, (double)x1);
    return id >= 0 && nos == 13 && mov;
}
