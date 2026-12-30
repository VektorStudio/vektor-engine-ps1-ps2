#include "anim_q15.h"
#include <stddef.h>
#include <stdio.h>

static uint32_t IsqrtU64(uint64_t n)
{
    uint64_t x = n;
    uint64_t c = 0;
    uint64_t d = 1ULL << 62;
    while (d > n) d >>= 2;
    while (d != 0) {
        if (x >= c + d) {
            x -= c + d;
            c = (c >> 1) + d;
        } else {
            c >>= 1;
        }
        d >>= 2;
    }
    return (uint32_t)c;
}

static int16_t Clamp15(int64_t v)
{
    if (v > 32767) return 32767;
    if (v < -32767) return -32767;
    return (int16_t)v;
}

Ps1QuatQ15 Ps1AnimQ15_Pack(int32_t x, int32_t y, int32_t z, int32_t w)
{
    uint64_t l2 = (uint64_t)((int64_t)x * x + (int64_t)y * y + (int64_t)z * z + (int64_t)w * w);
    Ps1QuatQ15 r;
    if (l2 == 0) {
        r.x = 0; r.y = 0; r.z = 0; r.w = 32767;
        return r;
    }
    uint32_t len = IsqrtU64(l2);
    if (len == 0) len = 1;
    int32_t nx = (int32_t)(((int64_t)x * 32767) / (int64_t)len);
    int32_t ny = (int32_t)(((int64_t)y * 32767) / (int64_t)len);
    int32_t nz = (int32_t)(((int64_t)z * 32767) / (int64_t)len);
    int32_t nw = (int32_t)(((int64_t)w * 32767) / (int64_t)len);
    if (nw < 0) { nx = -nx; ny = -ny; nz = -nz; nw = -nw; }
    r.x = Clamp15(nx);
    r.y = Clamp15(ny);
    r.z = Clamp15(nz);
    r.w = Clamp15(nw);
    return r;
}

static int32_t DotQ15(Ps1QuatQ15 a, Ps1QuatQ15 b)
{
    int64_t d = (int64_t)a.x * b.x + (int64_t)a.y * b.y + (int64_t)a.z * b.z + (int64_t)a.w * b.w;
    return (int32_t)(d >> 15);
}

Ps1QuatQ15 Ps1AnimQ15_Nlerp(Ps1QuatQ15 a, Ps1QuatQ15 b, int32_t t_q12)
{
    if (t_q12 <= 0) return a;
    if (t_q12 >= 4096) return b;
    if (DotQ15(a, b) < 0) {
        b.x = (int16_t)-b.x; b.y = (int16_t)-b.y; b.z = (int16_t)-b.z; b.w = (int16_t)-b.w;
    }
    int32_t s = 4096 - t_q12;
    int32_t x = ((int32_t)a.x * s + (int32_t)b.x * t_q12) >> 12;
    int32_t y = ((int32_t)a.y * s + (int32_t)b.y * t_q12) >> 12;
    int32_t z = ((int32_t)a.z * s + (int32_t)b.z * t_q12) >> 12;
    int32_t w = ((int32_t)a.w * s + (int32_t)b.w * t_q12) >> 12;
    return Ps1AnimQ15_Pack(x, y, z, w);
}

int Ps1AnimQ15_Compress(const Ps1QuatQ15 *in_q, int n, int32_t erro_max_dot_q15,
                        Ps1KeyQuatQ15 *out, int max_out)
{
    if (!in_q || !out || n <= 0 || max_out <= 0) return 0;
    if (n == 1) {
        out[0].frame = 0;
        out[0].q = Ps1AnimQ15_Pack(in_q[0].x, in_q[0].y, in_q[0].z, in_q[0].w);
        return 1;
    }
    if (erro_max_dot_q15 < 30000) erro_max_dot_q15 = 32750;

    int count = 0;
    int last = 0;
    out[count].frame = 0;
    out[count].q = Ps1AnimQ15_Pack(in_q[0].x, in_q[0].y, in_q[0].z, in_q[0].w);
    count++;

    for (int i = 1; i < n - 1 && count < max_out - 1; i++) {
        Ps1QuatQ15 qi1 = Ps1AnimQ15_Pack(in_q[i + 1].x, in_q[i + 1].y, in_q[i + 1].z, in_q[i + 1].w);
        int need = 0;
        int span = (i + 1) - last;
        for (int k = last + 1; k <= i; k++) {
            int32_t t = (int32_t)(((int64_t)(k - last) * 4096) / span);
            Ps1QuatQ15 interp = Ps1AnimQ15_Nlerp(out[count - 1].q, qi1, t);
            Ps1QuatQ15 ref = Ps1AnimQ15_Pack(in_q[k].x, in_q[k].y, in_q[k].z, in_q[k].w);
            int32_t d = DotQ15(interp, ref);
            if (d < 0) d = -d;
            if (d < erro_max_dot_q15) {
                need = 1;
                break;
            }
        }
        if (need) {
            out[count].frame = (uint16_t)i;
            out[count].q = Ps1AnimQ15_Pack(in_q[i].x, in_q[i].y, in_q[i].z, in_q[i].w);
            count++;
            last = i;
        }
    }

    out[count].frame = (uint16_t)(n - 1);
    out[count].q = Ps1AnimQ15_Pack(in_q[n - 1].x, in_q[n - 1].y, in_q[n - 1].z, in_q[n - 1].w);
    count++;
    return count;
}

Ps1QuatQ15 Ps1AnimQ15_Eval(const Ps1KeyQuatQ15 *keys, int n_keys, int32_t frame_q12)
{
    Ps1QuatQ15 id = { 0, 0, 0, 32767 };
    if (!keys || n_keys <= 0) return id;
    if (n_keys == 1 || frame_q12 <= ((int32_t)keys[0].frame << 12)) return keys[0].q;
    if (frame_q12 >= ((int32_t)keys[n_keys - 1].frame << 12)) return keys[n_keys - 1].q;
    for (int i = 0; i < n_keys - 1; i++) {
        int32_t f0 = (int32_t)keys[i].frame << 12;
        int32_t f1 = (int32_t)keys[i + 1].frame << 12;
        if (frame_q12 >= f0 && frame_q12 <= f1) {
            int32_t span = f1 - f0;
            int32_t t = span > 0 ? (int32_t)(((int64_t)(frame_q12 - f0) * 4096) / span) : 0;
            return Ps1AnimQ15_Nlerp(keys[i].q, keys[i + 1].q, t);
        }
    }
    return keys[n_keys - 1].q;
}

int Ps1AnimQ15_SelfTest(char *msg, int max)
{
    Ps1QuatQ15 dense[40];
    Ps1KeyQuatQ15 keys[40];
    for (int i = 0; i < 40; i++) {
        /* 0..19 rampa em Y (sin approx Q15), 20..39 parado */
        int32_t y = (i < 20) ? (i * 800) : (19 * 800);
        dense[i] = Ps1AnimQ15_Pack(0, y, 0, 32767);
    }
    int nk = Ps1AnimQ15_Compress(dense, 40, 32740, keys, 40);
    int32_t worst = 32767;
    for (int i = 0; i < 40; i++) {
        Ps1QuatQ15 q = Ps1AnimQ15_Eval(keys, nk, i << 12);
        int32_t d = DotQ15(q, dense[i]);
        if (d < 0) d = -d;
        if (d < worst) worst = d;
    }
    int ok = (nk >= 2 && nk <= 12 && worst >= 32700);
    snprintf(msg, (size_t)max, "keys=%d/40 worst_dot=%d/32767", nk, (int)worst);
    return ok;
}
