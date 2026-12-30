#include "vert_compacto.h"

#include <math.h>
#include <stdio.h>

static int16_t ClampS16(float v)
{
    if (v > 32767.0f) return 32767;
    if (v < -32767.0f) return -32767;
    return (int16_t)(v >= 0.0f ? v + 0.5f : v - 0.5f);
}

void VertCompacto_Empacotar(const float pos[3], const float nrm[3], const uint8_t cor[4], const float uv[2],
                            float escala_pos, VertCompacto20 *out)
{
    if (!out) return;
    if (escala_pos <= 0.0f) escala_pos = 1024.0f;
    out->px = ClampS16(pos[0] * escala_pos);
    out->py = ClampS16(pos[1] * escala_pos);
    out->pz = ClampS16(pos[2] * escala_pos);
    out->nx = ClampS16(nrm[0] * 32767.0f);
    out->ny = ClampS16(nrm[1] * 32767.0f);
    out->nz = ClampS16(nrm[2] * 32767.0f);
    out->r = cor[0]; out->g = cor[1]; out->b = cor[2]; out->a = cor[3];
    out->u = ClampS16(uv[0] * 4096.0f);
    out->v = ClampS16(uv[1] * 4096.0f);
}

void VertCompacto_Desempacotar(const VertCompacto20 *in, float inv_escala_pos,
                               float pos[3], float nrm[3], uint8_t cor[4], float uv[2])
{
    if (!in) return;
    if (inv_escala_pos <= 0.0f) inv_escala_pos = 1.0f / 1024.0f;
    pos[0] = (float)in->px * inv_escala_pos;
    pos[1] = (float)in->py * inv_escala_pos;
    pos[2] = (float)in->pz * inv_escala_pos;
    nrm[0] = (float)in->nx * (1.0f / 32767.0f);
    nrm[1] = (float)in->ny * (1.0f / 32767.0f);
    nrm[2] = (float)in->nz * (1.0f / 32767.0f);
    cor[0] = in->r; cor[1] = in->g; cor[2] = in->b; cor[3] = in->a;
    uv[0] = (float)in->u * (1.0f / 4096.0f);
    uv[1] = (float)in->v * (1.0f / 4096.0f);
}

int VertCompacto_Teste(char *msg, int max)
{
    const float p_in[3] = { 3.25f, -1.75f, 12.50f };
    const float n_in[3] = { 0.0f, 0.7071068f, 0.7071068f };
    const uint8_t c_in[4] = { 128, 64, 32, 128 };
    const float uv_in[2] = { 0.75f, 1.50f };
    VertCompacto20 vc;
    VertCompacto_Empacotar(p_in, n_in, c_in, uv_in, 1024.0f, &vc);
    float p_out[3], n_out[3], uv_out[2];
    uint8_t c_out[4];
    VertCompacto_Desempacotar(&vc, 1.0f / 1024.0f, p_out, n_out, c_out, uv_out);
    float ep = fabsf(p_out[0] - p_in[0]) + fabsf(p_out[1] - p_in[1]) + fabsf(p_out[2] - p_in[2]);
    float en = fabsf(n_out[1] - n_in[1]) + fabsf(n_out[2] - n_in[2]);
    float eu = fabsf(uv_out[0] - uv_in[0]) + fabsf(uv_out[1] - uv_in[1]);
    int ok = (sizeof(vc) == 20u && ep < 0.003f && en < 0.002f && eu < 0.002f && c_out[0] == 128 && c_out[3] == 128);
    snprintf(msg, (size_t)max, "bytes=%u/64(-68.8%%) ep=%.4f en=%.4f eu=%.4f",
             (unsigned)sizeof(vc), (double)ep, (double)en, (double)eu);
    return ok;
}
