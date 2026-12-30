#include "obb_ps1.h"
#include <stddef.h>
#include <stdio.h>

static int32_t Abs32(int32_t v) { return v < 0 ? -v : v; }

static uint32_t IsqrtU64(uint64_t n)
{
    uint64_t x = n, c = 0, d = 1ULL << 62;
    while (d > n) d >>= 2;
    while (d != 0) {
        if (x >= c + d) { x -= c + d; c = (c >> 1) + d; }
        else c >>= 1;
        d >>= 2;
    }
    return (uint32_t)c;
}

/* Seno/cosseno inteiro aproximado em Q12 (Bhaskara 1a ordem por quadrante, zero float, zero tabela extra) */
static int16_t SinQ12(int32_t a4096)
{
    a4096 &= 4095;
    int sign = 1;
    if (a4096 >= 2048) { sign = -1; a4096 -= 2048; }
    if (a4096 > 1024) a4096 = 2048 - a4096;
    /* Bhaskara: sin(x) ~= 4*t*(1-t) / (1.25 - t*(1-t)) para t in [0..1] (pi/2 -> t=0.5) */
    int32_t x = a4096; /* 0..1024 corresponde a 0..pi/2 -> u = x/2048 in [0..0.5] */
    int64_t p = (int64_t)x * (2048 - x); /* max 1024*1024 = 1048576 */
    /* Bhaskara: 4*u*(1-u) / (1.25 - u*(1-u)) com u*(1-u) = p / 4194304 */
    int64_t num = 4LL * p * 4096LL;
    int64_t den = (5LL * 1048576LL) - p;
    int32_t v = den > 0 ? (int32_t)(num / den) : 0;
    if (v > 4096) v = 4096;
    return (int16_t)(sign * v);
}

static int16_t CosQ12(int32_t a4096) { return SinQ12(a4096 + 1024); }

static int32_t DotQ12(int32_t ax, int32_t ay, int32_t az, int32_t bx, int32_t by, int32_t bz)
{
    return (int32_t)(((int64_t)ax * bx + (int64_t)ay * by + (int64_t)az * bz) >> 12);
}

void Ps1Obb_FromYaw(Ps1Obb *o, int32_t cx, int32_t cy, int32_t cz,
                    int32_t hx, int32_t hy, int32_t hz, int16_t yaw_4096)
{
    int16_t c = CosQ12(yaw_4096);
    int16_t s = SinQ12(yaw_4096);
    o->cx = cx; o->cy = cy; o->cz = cz;
    o->hx = Abs32(hx); o->hy = Abs32(hy); o->hz = Abs32(hz);
    o->ex[0] = c; o->ex[1] = 0;    o->ex[2] = (int16_t)-s;
    o->ey[0] = 0; o->ey[1] = 4096; o->ey[2] = 0;
    o->ez[0] = s; o->ez[1] = 0;    o->ez[2] = c;
    uint64_t r2 = (uint64_t)((int64_t)o->hx * o->hx + (int64_t)o->hy * o->hy + (int64_t)o->hz * o->hz);
    o->radius = (int32_t)IsqrtU64(r2);
}

int Ps1Obb_ContainsPoint(const Ps1Obb *o, int32_t px, int32_t py, int32_t pz)
{
    int32_t dx = px - o->cx, dy = py - o->cy, dz = pz - o->cz;
    if (Abs32(DotQ12(dx, dy, dz, o->ex[0], o->ex[1], o->ex[2])) > o->hx) return 0;
    if (Abs32(DotQ12(dx, dy, dz, o->ey[0], o->ey[1], o->ey[2])) > o->hy) return 0;
    if (Abs32(DotQ12(dx, dy, dz, o->ez[0], o->ez[1], o->ez[2])) > o->hz) return 0;
    return 1;
}

static int TestAxis(const Ps1Obb *a, const Ps1Obb *b, int32_t dx, int32_t dy, int32_t dz,
                    int32_t ax, int32_t ay, int32_t az)
{
    int32_t ra = (int32_t)(((int64_t)a->hx * Abs32(DotQ12(ax, ay, az, a->ex[0], a->ex[1], a->ex[2])) +
                            (int64_t)a->hy * Abs32(DotQ12(ax, ay, az, a->ey[0], a->ey[1], a->ey[2])) +
                            (int64_t)a->hz * Abs32(DotQ12(ax, ay, az, a->ez[0], a->ez[1], a->ez[2]))) >> 12);
    int32_t rb = (int32_t)(((int64_t)b->hx * Abs32(DotQ12(ax, ay, az, b->ex[0], b->ex[1], b->ex[2])) +
                            (int64_t)b->hy * Abs32(DotQ12(ax, ay, az, b->ey[0], b->ey[1], b->ey[2])) +
                            (int64_t)b->hz * Abs32(DotQ12(ax, ay, az, b->ez[0], b->ez[1], b->ez[2]))) >> 12);
    int32_t dist = Abs32(DotQ12(dx, dy, dz, ax, ay, az));
    return dist <= (ra + rb);
}

int Ps1Obb_Intersects(const Ps1Obb *a, const Ps1Obb *b)
{
    int32_t dx = a->cx - b->cx, dy = a->cy - b->cy, dz = a->cz - b->cz;
    uint64_t d2 = (uint64_t)((int64_t)dx * dx + (int64_t)dy * dy + (int64_t)dz * dz);
    uint64_t rs = (uint64_t)(a->radius + b->radius);
    /* Fase 1: broad-phase esfera-esfera */
    if (d2 > rs * rs) return 0;

    /* Fase 2: eixos de face de A e B (suficiente e exato para OBBs yaw-only em Y) */
    if (!TestAxis(a, b, dx, dy, dz, a->ex[0], a->ex[1], a->ex[2])) return 0;
    if (!TestAxis(a, b, dx, dy, dz, a->ey[0], a->ey[1], a->ey[2])) return 0;
    if (!TestAxis(a, b, dx, dy, dz, a->ez[0], a->ez[1], a->ez[2])) return 0;
    if (!TestAxis(a, b, dx, dy, dz, b->ex[0], b->ex[1], b->ex[2])) return 0;
    if (!TestAxis(a, b, dx, dy, dz, b->ey[0], b->ey[1], b->ey[2])) return 0;
    if (!TestAxis(a, b, dx, dy, dz, b->ez[0], b->ez[1], b->ez[2])) return 0;
    return 1;
}

int Ps1Obb_SelfTest(char *msg, int max)
{
    Ps1Obb a, b, c;
    Ps1Obb_FromYaw(&a, 0, 0, 0, 1024, 1024, 1024, 0);
    Ps1Obb_FromYaw(&b, 5120, 0, 0, 1024, 1024, 1024, 0);
    int sep = !Ps1Obb_Intersects(&a, &b);

    Ps1Obb_FromYaw(&b, 1500, 0, 0, 1024, 1024, 1024, 0);
    int hit = Ps1Obb_Intersects(&a, &b);

    /* OBB girada 45 graus (512 em 4096) separa da caixa perto da quina */
    Ps1Obb_FromYaw(&a, 0, 0, 0, 2048, 1024, 300, 512);
    Ps1Obb_FromYaw(&c, 1800, 0, -1800, 300, 1024, 300, 0);
    int rot_sep = !Ps1Obb_Intersects(&a, &c);
    int pt_ok = Ps1Obb_ContainsPoint(&a, 0, 0, 0) && !Ps1Obb_ContainsPoint(&a, 2000, 0, 0);

    int ok = sep && hit && rot_sep && pt_ok;
    snprintf(msg, (size_t)max, "sep=%d hit=%d rot45_sep=%d pt=%d", sep, hit, rot_sep, pt_ok);
    return ok;
}
