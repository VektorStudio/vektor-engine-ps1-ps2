#include "obb_ps2.h"

#include <math.h>
#include <stdio.h>

static float Dot3(const float a[3], const float b[3])
{
    return a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
}

static void Cross3(float o[3], const float a[3], const float b[3])
{
    o[0] = a[1] * b[2] - a[2] * b[1];
    o[1] = a[2] * b[0] - a[0] * b[2];
    o[2] = a[0] * b[1] - a[1] * b[0];
}

static float CalcRaio(const float m[3])
{
    return sqrtf(m[0] * m[0] + m[1] * m[1] + m[2] * m[2]);
}

void Obb_DeYaw(Obb3D *o, float cx, float cy, float cz, float hx, float hy, float hz, float yaw)
{
    float c = cosf(yaw), s = sinf(yaw);
    o->centro[0] = cx; o->centro[1] = cy; o->centro[2] = cz;
    o->meias[0] = hx < 0.0f ? -hx : hx;
    o->meias[1] = hy < 0.0f ? -hy : hy;
    o->meias[2] = hz < 0.0f ? -hz : hz;
    o->eixos[0][0] = c;    o->eixos[0][1] = 0.0f; o->eixos[0][2] = -s;
    o->eixos[1][0] = 0.0f; o->eixos[1][1] = 1.0f; o->eixos[1][2] = 0.0f;
    o->eixos[2][0] = s;    o->eixos[2][1] = 0.0f; o->eixos[2][2] = c;
    o->raio = CalcRaio(o->meias);
}

void Obb_DeEixos(Obb3D *o, const float centro[3], const float meias[3], const float eixos[3][3])
{
    for (int i = 0; i < 3; i++) {
        o->centro[i] = centro[i];
        o->meias[i] = meias[i] < 0.0f ? -meias[i] : meias[i];
        for (int j = 0; j < 3; j++) o->eixos[i][j] = eixos[i][j];
    }
    o->raio = CalcRaio(o->meias);
}

static int TestarEixo(const Obb3D *a, const Obb3D *b, const float d[3], const float eixo[3],
                      float *menor_pen, float melhor_eixo[3])
{
    float l2 = Dot3(eixo, eixo);
    if (l2 < 1e-6f) return 1; /* eixo degenerado (paralelos): ignora */
    float inv = 1.0f / sqrtf(l2);
    float n[3] = { eixo[0] * inv, eixo[1] * inv, eixo[2] * inv };

    float ra = a->meias[0] * fabsf(Dot3(n, a->eixos[0])) +
               a->meias[1] * fabsf(Dot3(n, a->eixos[1])) +
               a->meias[2] * fabsf(Dot3(n, a->eixos[2]));
    float rb = b->meias[0] * fabsf(Dot3(n, b->eixos[0])) +
               b->meias[1] * fabsf(Dot3(n, b->eixos[1])) +
               b->meias[2] * fabsf(Dot3(n, b->eixos[2]));
    float dist = Dot3(d, n);
    float adist = fabsf(dist);
    float pen = (ra + rb) - adist;
    if (pen <= 0.0f) return 0; /* eixo separador encontrado */

    if (pen < *menor_pen) {
        *menor_pen = pen;
        float sinal = dist >= 0.0f ? 1.0f : -1.0f;
        melhor_eixo[0] = n[0] * sinal;
        melhor_eixo[1] = n[1] * sinal;
        melhor_eixo[2] = n[2] * sinal;
    }
    return 1;
}

int Obb_Colide(const Obb3D *a, const Obb3D *b, float mtv[3])
{
    if (!a || !b) return 0;
    float d[3] = { a->centro[0] - b->centro[0], a->centro[1] - b->centro[1], a->centro[2] - b->centro[2] };

    /* Fase 1: broad-phase esfera-esfera (rejeita rapido pares distantes) */
    float ra = a->raio > 0.0f ? a->raio : CalcRaio(a->meias);
    float rb = b->raio > 0.0f ? b->raio : CalcRaio(b->meias);
    float rs = ra + rb;
    if (Dot3(d, d) > rs * rs) return 0;

    /* Fase 2: narrow-phase SAT (3 eixos A + 3 eixos B + 9 produtos vetoriais) */
    float menor_pen = 1e30f;
    float melhor_eixo[3] = { 0.0f, 1.0f, 0.0f };

    for (int i = 0; i < 3; i++)
        if (!TestarEixo(a, b, d, a->eixos[i], &menor_pen, melhor_eixo)) return 0;
    for (int j = 0; j < 3; j++)
        if (!TestarEixo(a, b, d, b->eixos[j], &menor_pen, melhor_eixo)) return 0;
    for (int i = 0; i < 3; i++) {
        for (int j = 0; j < 3; j++) {
            float c[3];
            Cross3(c, a->eixos[i], b->eixos[j]);
            if (!TestarEixo(a, b, d, c, &menor_pen, melhor_eixo)) return 0;
        }
    }

    if (mtv) {
        mtv[0] = melhor_eixo[0] * menor_pen;
        mtv[1] = melhor_eixo[1] * menor_pen;
        mtv[2] = melhor_eixo[2] * menor_pen;
    }
    return 1;
}

int Obb_ContemPonto(const Obb3D *o, float px, float py, float pz)
{
    if (!o) return 0;
    float d[3] = { px - o->centro[0], py - o->centro[1], pz - o->centro[2] };
    for (int i = 0; i < 3; i++) {
        if (fabsf(Dot3(d, o->eixos[i])) > o->meias[i]) return 0;
    }
    return 1;
}

int Obb_Teste(char *msg, int max)
{
    Obb3D a, b, c;
    float mtv[3] = { 0 };
    /* 1. Separadas */
    Obb_DeYaw(&a, 0.0f, 0.0f, 0.0f, 1.0f, 1.0f, 1.0f, 0.0f);
    Obb_DeYaw(&b, 5.0f, 0.0f, 0.0f, 1.0f, 1.0f, 1.0f, 0.0f);
    int sep = !Obb_Colide(&a, &b, mtv);

    /* 2. Sobrepostas em X (1.5 m entre centros, soma meias = 2.0 -> MTV.x = -0.5) */
    Obb_DeYaw(&b, 1.5f, 0.0f, 0.0f, 1.0f, 1.0f, 1.0f, 0.0f);
    int hit = Obb_Colide(&a, &b, mtv) && fabsf(fabsf(mtv[0]) - 0.5f) < 0.01f;

    /* 3. Caso classico onde AABB enganaria mas OBB girada 45 graus separa na quina */
    Obb_DeYaw(&a, 0.0f, 0.0f, 0.0f, 2.0f, 1.0f, 0.3f, 0.78539816f);
    Obb_DeYaw(&c, 1.8f, 0.0f, -1.8f, 0.3f, 1.0f, 0.3f, 0.0f);
    int rot_sep = !Obb_Colide(&a, &c, mtv);

    /* 4. Ponto dentro / fora em caixa rotacionada */
    int pt_ok = Obb_ContemPonto(&a, 0.0f, 0.0f, 0.0f) && !Obb_ContemPonto(&a, 2.0f, 0.0f, 0.0f);

    int ok = sep && hit && rot_sep && pt_ok;
    snprintf(msg, (size_t)max, "sep=%d hit_mtv=%.2f rot45_sep=%d pt=%d", sep, (double)mtv[0], rot_sep, pt_ok);
    return ok;
}
