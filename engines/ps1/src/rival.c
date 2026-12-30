#include "rival.h"
#include <stdio.h>
#include <string.h>

/* o ângulo do vetor (x, z), 4096 por volta, 0 em +z crescendo para +x (o mesmo do rumo: a frente é (sen, cos)) */
static int32_t Angulo(int32_t x, int32_t z) {
    if (!x && !z) return 0;
    int64_t ax = x < 0 ? -(int64_t)x : x, az = z < 0 ? -(int64_t)z : z;
    int64_t mn = ax < az ? ax : az, mx = ax < az ? az : ax;
    int64_t t = mn * 4096 / mx; /* Q12, 0..1 */
    /* atan(t) ≈ π/4·t + t(1 - t)(0,2447 + 0,0663·t), em radianos Q12 */
    int64_t rad = (3217 * t >> 12) + (((t * (4096 - t)) >> 12) * (1002 + (272 * t >> 12)) >> 12);
    int32_t a = (int32_t)(rad * 4096 / 25736); /* 0..512 */
    if (ax > az) a = 1024 - a;
    if (x >= 0) return z >= 0 ? a : 2048 - a;
    return z < 0 ? 2048 + a : (4096 - a) & 4095;
}

static int32_t raiz64(int64_t v) {
    if (v <= 0) return 0;
    uint64_t r = 0, bit = 1ULL << 62, n = (uint64_t)v;
    while (bit > n) bit >>= 2;
    while (bit) {
        if (n >= r + bit) {
            n -= r + bit;
            r = (r >> 1) + bit;
        } else {
            r >>= 1;
        }
        bit >>= 2;
    }
    return (int32_t)r;
}

/* o raio da curva no ponto i (pelos vizinhos: R = abc / 4·área), em unidades; reta = um número grande */
static int64_t Raio(const Pista *p, int32_t i) {
    const PistaPonto *a = &p->pontos[(i + p->n - 1) % p->n], *b = &p->pontos[i], *c = &p->pontos[(i + 1) % p->n];
    int64_t abx = b->x - a->x, abz = b->z - a->z, bcx = c->x - b->x, bcz = c->z - b->z, cax = a->x - c->x, caz = a->z - c->z;
    int64_t area2 = abx * bcz - abz * bcx; /* 2 × a área, com sinal */
    if (area2 < 0) area2 = -area2;
    if (area2 == 0) return 1LL << 40;
    int64_t la = raiz64(abx * abx + abz * abz), lb = raiz64(bcx * bcx + bcz * bcz), lc = raiz64(cax * cax + caz * caz);
    return la * lb * lc / (2 * area2); /* (o produto cabe em 64 bits até trechos de ~1 km) */
}

void Rival_Passo(Rival *r, const CarroParams *p, const Pista *pista) {
    Carro *c = &r->carro;
    int32_t v = c->v_frente < 0 ? 0 : c->v_frente;
    /* o ponto que ele mira: mais longe quanto mais rápido */
    int32_t adiante = 2 + v / 10000;
    const PistaPonto *alvo = &pista->pontos[(r->pista.trecho + adiante) % pista->n];
    int32_t erro = ((Angulo(alvo->x - c->x, alvo->z - c->z) - c->rumo + 2048) & 4095) - 2048;
    int32_t volante = erro * 12;
    volante = volante > 4096 ? 4096 : (volante < -4096 ? -4096 : volante);
    /* a velocidade das curvas que vêm (a menor dos próximos pontos): v² = aderência × g × raio */
    int64_t raio = Raio(pista, r->pista.trecho);
    for (int32_t k = 1; k <= adiante + 2; k++) {
        int64_t rk = Raio(pista, (r->pista.trecho + k) % pista->n);
        if (rk < raio) raio = rk;
    }
    int64_t v2 = (((int64_t)p->aderencia * 9810) >> 12) * (raio * 1000 / 1024);
    int32_t alvo_v = raiz64(v2 > (1LL << 40) ? (1LL << 40) : v2);
    alvo_v = (int32_t)((int64_t)alvo_v * r->agressividade >> 12);
    /* o acelerador: menos quanto mais o volante vira (a tração gasta o pneu de trás, que precisa segurar a curva), e nada
     * quando o pneu já escorrega (o controle de tração do piloto); o freio para a velocidade da curva que vem */
    int32_t giro_volante = volante < 0 ? -volante : volante, acel = 0, freio = 0;
    int32_t acel_max = 4096 - giro_volante * 3 / 2;
    acel_max = acel_max < 800 ? 800 : acel_max;
    if (c->escorregando && v > 3000) acel_max = 0; /* (parado, a roda virada "escorrega" sem perigo: não vale) */
    if (v < alvo_v - 500) acel = acel_max;
    else if (v > alvo_v + 500) freio = (v - alvo_v) * 4 > 4096 ? 4096 : (v - alvo_v) * 4;
    else acel = acel_max < 1500 ? acel_max : 1500;
    Carro_Passo(c, p, acel, freio, volante);
    if (Pista_Passo(pista, &r->pista, &c->x, &c->z, 1024)) c->v_frente = c->v_frente * 4 / 5; /* bateu: perde velocidade */
}

/* ------------------------------------------------------------------ o autoteste (KC4) */

static const CarroParams s_rival_carro = {
    .massa = 1200, .inercia = 1600, .cg_frente = 1200, .cg_tras = 1400, .rigidez_f = 70000, .rigidez_t = 80000,
    .aderencia = 4096, .tracao_max = 6000, .freio_max = 12000, .arrasto = 1638, .rolamento = 150, .volante_max = 2458,
};

/* uma pista redonda de raio r (unidades) com n pontos; o rival na chegada, de frente para o sentido da pista */
static void Redonda(PistaPonto *pt, int32_t n, int32_t raio, Pista *p, Rival *rv) {
    for (int32_t i = 0; i < n; i++) {
        int32_t a = i * 4096 / n;
        pt[i].x = (int32_t)((int64_t)raio * Carro_Sen(a) / 4096);
        pt[i].z = (int32_t)((int64_t)raio * Carro_Cos(a) / 4096);
        pt[i].largura = 12288; /* 12 m */
    }
    p->pontos = pt;
    p->n = n;
    memset(rv, 0, sizeof *rv);
    rv->carro.z = raio;
    rv->carro.rumo = 1024; /* a tangente no ponto 0 */
    rv->agressividade = 3686; /* 90% do limite */
    Pista_Comecar(&rv->pista);
}

int Rival_Teste(char *msg, int max) {
    static PistaPonto grande[40], pequena[24];
    Pista pg, pp;
    Rival a, b;
    Redonda(grande, 40, 61440, &pg, &a);  /* 60 m */
    Redonda(pequena, 24, 25600, &pp, &b); /* 25 m */
    int64_t soma_a = 0, soma_b = 0;
    int bate_a = 0, bate_b = 0;
    for (int q = 0; q < 3600; q++) { /* 60 s */
        Rival_Passo(&a, &s_rival_carro, &pg);
        Rival_Passo(&b, &s_rival_carro, &pp);
        soma_a += a.carro.v_frente;
        soma_b += b.carro.v_frente;
        int32_t la = a.pista.lado < 0 ? -a.pista.lado : a.pista.lado, lb = b.pista.lado < 0 ? -b.pista.lado : b.pista.lado;
        bate_a += la >= 12288 / 2 - 1024 - 2;
        bate_b += lb >= 12288 / 2 - 1024 - 2;
    }
    int32_t media_a = (int32_t)(soma_a / 3600), media_b = (int32_t)(soma_b / 3600);
    int ok = a.pista.volta >= 2 && b.pista.volta >= 2 && media_b < media_a && bate_a < 30 && bate_b < 30 && !a.pista.contramao &&
             !b.pista.contramao;
    snprintf(msg, (size_t)max, "60 s na pista de 60 m: %d voltas, media %d mm/s, %d quadros no muro; na de 25 m: %d voltas, media "
             "%d mm/s, %d no muro (%s)",
             (int)a.pista.volta, (int)media_a, bate_a, (int)b.pista.volta, (int)media_b, bate_b,
             ok ? "mais devagar na curva fechada, sem contramao" : "NAO");
    return ok;
}
