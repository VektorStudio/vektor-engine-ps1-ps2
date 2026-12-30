#include "pista.h"
#include "carro.h" /* o seno em inteiros (o autoteste monta a pista redonda) */
#include <stdio.h>
#include <string.h>

#define PISTA_JANELA 3 /* a busca olha 3 trechos para trás e 3 para a frente do último */

void Pista_Comecar(PistaEstado *e) { memset(e, 0, sizeof *e); }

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

/* o ponto mais perto do trecho i: t (Q12) e a distância ao quadrado */
static int64_t Trecho(const Pista *p, int32_t i, int32_t x, int32_t z, int32_t *t) {
    const PistaPonto *a = &p->pontos[i], *b = &p->pontos[(i + 1) % p->n];
    int64_t dx = b->x - a->x, dz = b->z - a->z, len2 = dx * dx + dz * dz;
    int64_t px = x - a->x, pz = z - a->z;
    int64_t tt = len2 > 0 ? (px * dx + pz * dz) * 4096 / len2 : 0;
    tt = tt < 0 ? 0 : (tt > 4096 ? 4096 : tt);
    *t = (int32_t)tt;
    int64_t cx = a->x + dx * tt / 4096, cz = a->z + dz * tt / 4096;
    return (x - cx) * (x - cx) + (z - cz) * (z - cz);
}

int Pista_Passo(const Pista *p, PistaEstado *e, int32_t *x, int32_t *z, int32_t raio) {
    if (!p || p->n < 3) return 0;
    int32_t antes = e->trecho, t_antes = e->t;
    /* o trecho mais perto: perto do último (custo fixo); se ficou longe de todos (o carro foi posto em outro lugar), a pista toda */
    int32_t melhor = antes, mt = 0;
    int64_t md = -1;
    for (int32_t k = -PISTA_JANELA; k <= PISTA_JANELA; k++) {
        int32_t i = ((antes + k) % p->n + p->n) % p->n, t;
        int64_t d = Trecho(p, i, *x, *z, &t);
        if (md < 0 || d < md) md = d, melhor = i, mt = t;
    }
    int64_t larg = p->pontos[melhor].largura;
    int longe = md > larg * larg * 4; /* o carro foi posto em outro lugar (não andou até aqui) */
    if (longe) {
        for (int32_t i = 0; i < p->n; i++) {
            int32_t t;
            int64_t d = Trecho(p, i, *x, *z, &t);
            if (d < md) md = d, melhor = i, mt = t;
        }
    }
    e->trecho = melhor;
    e->t = mt;
    /* o lado: a distância da linha do meio pela direita de quem anda na pista (a direita de (sen, cos) é (cos, -sen)) */
    const PistaPonto *a = &p->pontos[melhor], *b = &p->pontos[(melhor + 1) % p->n];
    int64_t dx = b->x - a->x, dz = b->z - a->z;
    int32_t comp = raiz64(dx * dx + dz * dz);
    if (comp <= 0) return 0;
    int64_t px = *x - a->x, pz = *z - a->z;
    e->lado = (int32_t)((px * dz - pz * dx) / comp);
    /* o muro: a meia largura (a do ponto, puxada para a do seguinte) menos o raio do carro */
    int32_t largura = a->largura + (int32_t)((int64_t)(b->largura - a->largura) * mt / 4096);
    int32_t meia = largura / 2 - raio, bateu = 0;
    if (meia > 0 && (e->lado > meia || e->lado < -meia)) {
        int32_t sobra = e->lado > 0 ? e->lado - meia : e->lado + meia;
        *x -= (int32_t)(dz * sobra / comp);
        *z += (int32_t)(dx * sobra / comp);
        e->lado -= sobra;
        bateu = 1;
    }
    /* para a frente ou para trás: a posição na pista (trecho e t) contra a de antes, pelo caminho mais curto da volta */
    int64_t meio = (int64_t)p->n * 2048, s_novo = (int64_t)melhor * 4096 + mt, s_velho = (int64_t)antes * 4096 + t_antes;
    int64_t ds = s_novo - s_velho, volta_toda = (int64_t)p->n * 4096;
    if (ds > meio) ds -= volta_toda;
    if (ds < -meio) ds += volta_toda;
    if (ds < -64) e->contramao = 1;
    else if (ds > 64) e->contramao = 0;
    /* a volta: passou da metade e cruzou a chegada (do último trecho para o 0) andando para a frente */
    e->quadros_volta++;
    /* a metade só vale andando por ela (o trecho do meio e os vizinhos), nunca posto direto perto da chegada */
    if (!longe && melhor >= p->n / 2 && melhor <= p->n / 2 + PISTA_JANELA) e->passou_meio = 1;
    if (antes == p->n - 1 && melhor == 0 && ds > 0 && e->passou_meio) {
        e->volta++;
        e->ultima = e->quadros_volta;
        if (!e->melhor || e->quadros_volta < e->melhor) e->melhor = e->quadros_volta;
        e->quadros_volta = 0;
        e->passou_meio = 0;
    }
    return bateu;
}

/* ------------------------------------------------------------------ o autoteste (KC2/KC3) */

#define T_PONTOS 32
#define T_RAIO   51200 /* 50 m */

int Pista_Teste(char *msg, int max) {
    static PistaPonto pontos[T_PONTOS];
    for (int i = 0; i < T_PONTOS; i++) {
        int32_t a = i * 4096 / T_PONTOS;
        pontos[i].x = (int32_t)((int64_t)T_RAIO * Carro_Sen(a) / 4096);
        pontos[i].z = (int32_t)((int64_t)T_RAIO * Carro_Cos(a) / 4096);
        pontos[i].largura = 10240; /* 10 m */
    }
    Pista p = { pontos, T_PONTOS };
    PistaEstado e;
    Pista_Comecar(&e);
    /* 1. duas voltas e pouco pelo meio da pista a ~20 m/s (o ângulo em 1/16 da unidade) */
    int32_t ang16 = 0, x = 0, z = T_RAIO, bateu_meio = 0;
    for (int q = 0; q < 2000; q++) {
        ang16 += 69;
        int32_t a = (ang16 / 16) & 4095;
        x = (int32_t)((int64_t)T_RAIO * Carro_Sen(a) / 4096);
        z = (int32_t)((int64_t)T_RAIO * Carro_Cos(a) / 4096);
        bateu_meio |= Pista_Passo(&p, &e, &x, &z, 1024);
    }
    int ok1 = e.volta == 2 && e.melhor > 900 && e.melhor < 1000 && !bateu_meio && !e.contramao;
    /* 2. o muro: o carro 8 m para fora volta para dentro da meia largura menos o raio (4 m) */
    int32_t a = (ang16 / 16) & 4095;
    x = (int32_t)((int64_t)(T_RAIO + 8192) * Carro_Sen(a) / 4096);
    z = (int32_t)((int64_t)(T_RAIO + 8192) * Carro_Cos(a) / 4096);
    int bateu = Pista_Passo(&p, &e, &x, &z, 1024);
    int32_t dist = raiz64((int64_t)x * x + (int64_t)z * z);
    int ok2 = bateu && dist < T_RAIO + 4096 + 400 && dist > T_RAIO + 4096 - 900;
    /* 3. andar para trás é contramão */
    for (int q = 0; q < 30; q++) {
        ang16 -= 69;
        int32_t b = (ang16 / 16) & 4095;
        x = (int32_t)((int64_t)T_RAIO * Carro_Sen(b) / 4096);
        z = (int32_t)((int64_t)T_RAIO * Carro_Cos(b) / 4096);
        Pista_Passo(&p, &e, &x, &z, 1024);
    }
    int ok3 = e.contramao == 1;
    /* 4. o atalho: posto perto da chegada sem passar pela metade, cruzar a chegada não conta volta */
    PistaEstado f;
    Pista_Comecar(&f);
    int32_t xs = pontos[2].x, zs = pontos[2].z;
    Pista_Passo(&p, &f, &xs, &zs, 1024);
    xs = pontos[T_PONTOS - 1].x + (pontos[0].x - pontos[T_PONTOS - 1].x) / 2;
    zs = pontos[T_PONTOS - 1].z + (pontos[0].z - pontos[T_PONTOS - 1].z) / 2;
    Pista_Passo(&p, &f, &xs, &zs, 1024);
    xs = pontos[0].x + (pontos[1].x - pontos[0].x) / 4;
    zs = pontos[0].z + (pontos[1].z - pontos[0].z) / 4;
    Pista_Passo(&p, &f, &xs, &zs, 1024);
    int ok4 = f.volta == 0;
    snprintf(msg, (size_t)max, "2 voltas a 20 m/s: voltas %d, melhor %d quadros (%s); o muro: de 58 m para %d mm do centro (%s); "
             "para tras: contramao %d (%s); o atalho pela chegada: voltas %d (%s)",
             (int)e.volta, (int)e.melhor, ok1 ? "ok" : "NAO", (int)(dist * 1000 / 1024), ok2 ? "ok" : "NAO", (int)e.contramao,
             ok3 ? "ok" : "NAO", (int)f.volta, ok4 ? "ok" : "NAO");
    return ok1 && ok2 && ok3 && ok4;
}
