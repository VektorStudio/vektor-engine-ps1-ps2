#include "anim_q15.h"

#include <math.h>
#include <stdio.h>

static int16_t ClampQ15(float v)
{
    float s = v * 32767.0f;
    if (s > 32767.0f) return 32767;
    if (s < -32767.0f) return -32767;
    return (int16_t)(s >= 0.0f ? s + 0.5f : s - 0.5f);
}

static void Norm4(float v[4])
{
    float l2 = v[0] * v[0] + v[1] * v[1] + v[2] * v[2] + v[3] * v[3];
    if (l2 < 1e-12f) {
        v[0] = v[1] = v[2] = 0.0f;
        v[3] = 1.0f;
        return;
    }
    float inv = 1.0f / sqrtf(l2);
    v[0] *= inv; v[1] *= inv; v[2] *= inv; v[3] *= inv;
}

QuatQ15 AnimQ15_Empacotar(float x, float y, float z, float w)
{
    float v[4] = { x, y, z, w };
    Norm4(v);
    if (v[3] < 0.0f) {
        v[0] = -v[0]; v[1] = -v[1]; v[2] = -v[2]; v[3] = -v[3];
    }
    QuatQ15 r;
    r.x = ClampQ15(v[0]);
    r.y = ClampQ15(v[1]);
    r.z = ClampQ15(v[2]);
    r.w = ClampQ15(v[3]);
    return r;
}

void AnimQ15_Desempacotar(QuatQ15 q, float out[4])
{
    out[0] = (float)q.x * (1.0f / 32767.0f);
    out[1] = (float)q.y * (1.0f / 32767.0f);
    out[2] = (float)q.z * (1.0f / 32767.0f);
    out[3] = (float)q.w * (1.0f / 32767.0f);
    Norm4(out);
}

void AnimQ15_Interpolar(QuatQ15 a, QuatQ15 b, float t, float out[4])
{
    float qa[4], qb[4];
    AnimQ15_Desempacotar(a, qa);
    AnimQ15_Desempacotar(b, qb);
    float dot = qa[0] * qb[0] + qa[1] * qb[1] + qa[2] * qb[2] + qa[3] * qb[3];
    if (dot < 0.0f) {
        qb[0] = -qb[0]; qb[1] = -qb[1]; qb[2] = -qb[2]; qb[3] = -qb[3];
    }
    if (t < 0.0f) t = 0.0f;
    if (t > 1.0f) t = 1.0f;
    float s = 1.0f - t;
    out[0] = qa[0] * s + qb[0] * t;
    out[1] = qa[1] * s + qb[1] * t;
    out[2] = qa[2] * s + qb[2] * t;
    out[3] = qa[3] * s + qb[3] * t;
    Norm4(out);
}

int AnimQ15_Comprimir(const float (*in_q)[4], int n, float erro_max_dot, KeyQuatQ15 *out, int max_out)
{
    if (!in_q || !out || n <= 0 || max_out <= 0) return 0;
    if (n == 1) {
        out[0].frame = 0;
        out[0].q = AnimQ15_Empacotar(in_q[0][0], in_q[0][1], in_q[0][2], in_q[0][3]);
        return 1;
    }
    if (erro_max_dot < 0.9f) erro_max_dot = 0.9995f;

    int count = 0;
    int ultimo_salvo = 0;
    out[count].frame = 0;
    out[count].q = AnimQ15_Empacotar(in_q[0][0], in_q[0][1], in_q[0][2], in_q[0][3]);
    count++;

    for (int i = 1; i < n - 1 && count < max_out - 1; i++) {
        /* Testa se todos os frames entre ultimo_salvo..i+1 sao bem aproximados por NLERP */
        QuatQ15 qi1 = AnimQ15_Empacotar(in_q[i + 1][0], in_q[i + 1][1], in_q[i + 1][2], in_q[i + 1][3]);
        int precisa = 0;
        for (int k = ultimo_salvo + 1; k <= i; k++) {
            float t = (float)(k - ultimo_salvo) / (float)((i + 1) - ultimo_salvo);
            float interp[4], ref[4] = { in_q[k][0], in_q[k][1], in_q[k][2], in_q[k][3] };
            Norm4(ref);
            AnimQ15_Interpolar(out[count - 1].q, qi1, t, interp);
            float d = fabsf(interp[0] * ref[0] + interp[1] * ref[1] + interp[2] * ref[2] + interp[3] * ref[3]);
            if (d < erro_max_dot) {
                precisa = 1;
                break;
            }
        }
        if (precisa) {
            out[count].frame = (uint16_t)i;
            out[count].q = AnimQ15_Empacotar(in_q[i][0], in_q[i][1], in_q[i][2], in_q[i][3]);
            count++;
            ultimo_salvo = i;
        }
    }

    out[count].frame = (uint16_t)(n - 1);
    out[count].q = AnimQ15_Empacotar(in_q[n - 1][0], in_q[n - 1][1], in_q[n - 1][2], in_q[n - 1][3]);
    count++;
    return count;
}

void AnimQ15_Avaliar(const KeyQuatQ15 *keys, int n_keys, float frame, float out[4])
{
    if (!keys || n_keys <= 0) {
        out[0] = out[1] = out[2] = 0.0f;
        out[3] = 1.0f;
        return;
    }
    if (n_keys == 1 || frame <= (float)keys[0].frame) {
        AnimQ15_Desempacotar(keys[0].q, out);
        return;
    }
    if (frame >= (float)keys[n_keys - 1].frame) {
        AnimQ15_Desempacotar(keys[n_keys - 1].q, out);
        return;
    }
    for (int i = 0; i < n_keys - 1; i++) {
        if (frame >= (float)keys[i].frame && frame <= (float)keys[i + 1].frame) {
            float span = (float)(keys[i + 1].frame - keys[i].frame);
            float t = span > 0.0f ? (frame - (float)keys[i].frame) / span : 0.0f;
            AnimQ15_Interpolar(keys[i].q, keys[i + 1].q, t, out);
            return;
        }
    }
    AnimQ15_Desempacotar(keys[n_keys - 1].q, out);
}

int AnimQ15_Teste(char *msg, int max)
{
    float dense[60][4];
    KeyQuatQ15 keys[60];
    /* 0..29: rampa linear de 0 a 60 graus em Y; 30..59: parado (deve descartar quase tudo) */
    for (int i = 0; i < 60; i++) {
        float ang = (i < 30 ? ((float)i / 29.0f) * 1.0471975f : 1.0471975f) * 0.5f;
        dense[i][0] = 0.0f;
        dense[i][1] = sinf(ang);
        dense[i][2] = 0.0f;
        dense[i][3] = cosf(ang);
    }
    int nk = AnimQ15_Comprimir(dense, 60, 0.9999f, keys, 60);
    float pior_dot = 1.0f;
    for (int i = 0; i < 60; i++) {
        float q[4];
        AnimQ15_Avaliar(keys, nk, (float)i, q);
        float d = fabsf(q[0] * dense[i][0] + q[1] * dense[i][1] + q[2] * dense[i][2] + q[3] * dense[i][3]);
        if (d < pior_dot) pior_dot = d;
    }
    int bytes_orig = (int)sizeof(dense);
    int bytes_comp = nk * (int)sizeof(KeyQuatQ15);
    int ok = (nk > 2 && nk <= 20 && pior_dot >= 0.9995f && bytes_comp * 4 < bytes_orig);
    snprintf(msg, (size_t)max, "chaves=%d/60 bytes=%d/%d pior_dot=%.5f", nk, bytes_comp, bytes_orig, (double)pior_dot);
    return ok;
}
