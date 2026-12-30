#include "carro.h"
#include <stdio.h>
#include <string.h>

#define CARRO_G      9810  /* mm/s² */
#define CARRO_PASSOS 60    /* passos por segundo */
#define CARRO_2PI    25736 /* 2π em Q12 */

int32_t Carro_Sen(int32_t ang) {
    ang &= 4095;
    if (ang >= 2048) ang -= 4096;
    int32_t t = ang * 2; /* Q12: -1..1 é -π..π */
    int32_t at = t < 0 ? -t : t;
    int32_t y = 4 * t - (int32_t)(((int64_t)4 * t * at) >> 12); /* a parábola */
    int32_t ay = y < 0 ? -y : y;
    return y + (int32_t)((921LL * ((((int64_t)y * ay) >> 12) - y)) >> 12); /* o acerto de 0,225 */
}

int32_t Carro_Cos(int32_t ang) { return Carro_Sen(ang + 1024); }

static int32_t limita(int32_t v, int32_t lim) { return v > lim ? lim : (v < -lim ? -lim : v); }

static int32_t raiz64(int64_t v) {
    if (v <= 0) return 0;
    uint64_t r = 0, bit = 1ULL << 62;
    uint64_t n = (uint64_t)v;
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

static int32_t mul12(int32_t a, int32_t b) { return (int32_t)(((int64_t)a * b) >> 12); }

/* o motor e o câmbio: a rotação pela velocidade e pela marcha, a troca automática (sobe no rpm_sobe, desce no rpm_desce)
 * e a força na roda pela curva de torque (a tracao_max é o pico na 1ª; as outras marchas, pela relação). Sem marchas, a
 * tracao_max de sempre. */
static int32_t Tracao(Carro *c, const CarroParams *p, int32_t vf) {
    if (p->marchas <= 0 || p->relacao[0] <= 0 || p->rpm_max <= 0) return p->tracao_max;
    int32_t n = p->marchas > 6 ? 6 : p->marchas, m = c->marcha < n ? c->marcha : n - 1, ms = vf > 0 ? vf : 0;
    int32_t rpm = (int32_t)((int64_t)ms * p->relacao[m] / 1000);
    if (rpm > p->rpm_sobe && m + 1 < n) m++;
    else if (rpm < p->rpm_desce && m > 0) m--;
    c->marcha = (uint8_t)m;
    rpm = (int32_t)((int64_t)ms * p->relacao[m] / 1000);
    if (rpm < p->rpm_lenta) rpm = p->rpm_lenta;
    c->rpm = rpm > p->rpm_max ? p->rpm_max : rpm;
    if (rpm >= p->rpm_max) return 0; /* o corte do motor */
    int32_t pos = (int32_t)((int64_t)rpm * 7 * 4096 / p->rpm_max), i = pos >> 12, fr = pos & 4095;
    int32_t tq = p->torque[i] + (int32_t)((int64_t)(p->torque[i + 1] - p->torque[i]) * fr >> 12);
    return (int32_t)((int64_t)p->tracao_max * tq / 4096 * p->relacao[m] / p->relacao[0]);
}

void Carro_Passo(Carro *c, const CarroParams *p, int32_t acelerador, int32_t freio, int32_t volante) {
    int32_t eixos = p->cg_frente + p->cg_tras;
    if (eixos <= 0 || p->massa <= 0 || p->inercia <= 0) return;
    acelerador = acelerador < 0 ? 0 : (acelerador > 4096 ? 4096 : acelerador);
    freio = freio < 0 ? 0 : (freio > 4096 ? 4096 : freio);
    /* o peso em cada eixo (N) e o limite do pneu de cada um */
    int32_t peso = p->massa * CARRO_G / 1000;
    int32_t fz_f = (int32_t)((int64_t)peso * p->cg_tras / eixos), fz_t = peso - fz_f;
    int32_t lim_f = mul12(fz_f, p->aderencia), lim_t = mul12(fz_t, p->aderencia);
    /* o ângulo da roda da frente (rad Q12) e o seno e o cosseno dele */
    int32_t delta = mul12(limita(volante, 4096), p->volante_max);
    int32_t ang_delta = (int32_t)((int64_t)delta * 4096 / CARRO_2PI);
    int32_t sen_d = Carro_Sen(ang_delta), cos_d = Carro_Cos(ang_delta);
    int32_t vf = c->v_frente, vabs = vf < 0 ? -vf : vf, vref = vabs < 1000 ? 1000 : vabs;
    /* a deriva de cada eixo (rad Q12): a velocidade de lado do eixo sobre a de frente (até 1 rad) */
    int32_t lado_f = c->v_lado + (int32_t)((int64_t)p->cg_frente * c->giro / 1000);
    int32_t lado_t = c->v_lado - (int32_t)((int64_t)p->cg_tras * c->giro / 1000);
    int32_t alfa_f = limita((int32_t)((int64_t)lado_f * 4096 / vref) - delta, 4096); /* (vezes 4096: o << de negativo é indefinido) */
    int32_t alfa_t = limita((int32_t)((int64_t)lado_t * 4096 / vref), 4096);
    /* a força de lado da frente, até o limite do pneu */
    int32_t fy_f_cru = -mul12(p->rigidez_f, alfa_f), fy_f = limita(fy_f_cru, lim_f);
    /* a tração atrás e o freio (60% na frente), contra o movimento */
    int32_t sinal = vf > 0 ? 1 : (vf < 0 ? -1 : 0);
    int32_t fb = mul12(freio, p->freio_max), fb_f = 0, fb_t = 0;
    if (sinal) {
        fb_f = limita(-sinal * (fb * 6 / 10), lim_f);
        fb_t = -sinal * (fb - fb * 6 / 10);
    }
    int32_t fx_t = limita(mul12(acelerador, Tracao(c, p, vf)) + fb_t, lim_t);
    /* o círculo do pneu de trás: o que a tração usa sai do que sobra para o lado */
    int32_t cap_t = raiz64((int64_t)lim_t * lim_t - (int64_t)fx_t * fx_t);
    int32_t fy_t_cru = -mul12(p->rigidez_t, alfa_t), fy_t = limita(fy_t_cru, cap_t);
    c->escorregando = (uint8_t)(fy_t != fy_t_cru || fy_f != fy_f_cru);
    /* o arrasto do ar (pelo quadrado da velocidade) e o rolamento */
    int32_t arrasto = (int32_t)((((int64_t)vf * vabs / 1000000) * p->arrasto) >> 12);
    int32_t rola = vabs > 50 ? sinal * p->rolamento : 0;
    /* as forças no corpo do carro e o giro */
    int32_t f_frente = fx_t + mul12(fb_f, cos_d) - mul12(fy_f, sen_d) - arrasto - rola;
    int32_t f_lado = fy_t + mul12(fy_f, cos_d) + mul12(fb_f, sen_d);
    int32_t torque = (int32_t)(((int64_t)p->cg_frente * mul12(fy_f, cos_d) - (int64_t)p->cg_tras * fy_t) / 1000);
    int32_t a_f = (int32_t)((int64_t)f_frente * 1000 / p->massa) + (int32_t)((int64_t)c->v_lado * c->giro / 1000);
    int32_t a_l = (int32_t)((int64_t)f_lado * 1000 / p->massa) - (int32_t)((int64_t)vf * c->giro / 1000);
    int32_t a_giro = (int32_t)((int64_t)torque * 1000 / p->inercia);
    c->v_frente += a_f / CARRO_PASSOS;
    c->v_lado += a_l / CARRO_PASSOS;
    c->giro += a_giro / CARRO_PASSOS;
    /* o freio e o rolamento param o carro, não o fazem andar para trás */
    if (acelerador == 0 && sinal && ((c->v_frente > 0) != (vf > 0))) c->v_frente = 0;
    /* devagar, o carro não desliza nem gira sozinho (sem o pneu, a conta fica instável perto do zero) */
    if (vabs < 1000) {
        c->v_lado = c->v_lado * 3 / 4;
        c->giro = c->giro * 3 / 4;
    }
    c->acel_lado = (int32_t)((int64_t)f_lado * 1000 / p->massa); /* a força G de lado: a força dos pneus sobre a massa */
    c->acel_frente = (int32_t)((int64_t)f_frente * 1000 / p->massa); /* KC1: a transferência de peso da suspensão */
    /* o rumo (4096 por volta) e a posição (unidades), com as frações guardadas */
    int64_t tr = (int64_t)c->resto_rumo + (int64_t)c->giro * 4096, dr = 6283LL * CARRO_PASSOS;
    c->rumo = (c->rumo + (int32_t)(tr / dr)) & 4095;
    c->resto_rumo = (int32_t)(tr % dr);
    int32_t s = Carro_Sen(c->rumo), co = Carro_Cos(c->rumo);
    int32_t vx = (int32_t)(((int64_t)c->v_frente * s + (int64_t)c->v_lado * co) >> 12);
    int32_t vz = (int32_t)(((int64_t)c->v_frente * co - (int64_t)c->v_lado * s) >> 12);
    int64_t tx = (int64_t)c->resto_x + (int64_t)vx * 1024, tz = (int64_t)c->resto_z + (int64_t)vz * 1024;
    c->x += (int32_t)(tx / 60000);
    c->resto_x = (int32_t)(tx % 60000);
    c->z += (int32_t)(tz / 60000);
    c->resto_z = (int32_t)(tz % 60000);
}

/* ------------------------------------------------------------------ a suspensão (KC1, 28/11) */

#define SUSP_MOLA   60   /* N/mm: ~50 mm apertada parada, o sedã comum */
#define SUSP_CURSO  120  /* mm */
#define SUSP_CG     500  /* mm */
#define SUSP_BITOLA 1500 /* mm */

static int32_t ou(int32_t v, int32_t padrao) { return v > 0 ? v : padrao; }

void Carro_Rodas(const Carro *c, const CarroParams *p, int32_t wx[4], int32_t wz[4]) {
    int32_t s = Carro_Sen(c->rumo), co = Carro_Cos(c->rumo), meia = ou(p->bitola, SUSP_BITOLA) / 2;
    /* a frente é (sen, cos) e a direita é (cos, -sen), como no Carro_Passo; mm para unidades (1024 por metro) */
    static const int8_t lado[4] = { -1, 1, -1, 1 };
    for (int i = 0; i < 4; i++) {
        int32_t f = i < 2 ? p->cg_frente : -p->cg_tras, l = lado[i] * meia;
        wx[i] = c->x + (int32_t)(((int64_t)f * s + (int64_t)l * co) * 1024 / 1000 >> 12);
        wz[i] = c->z + (int32_t)(((int64_t)f * co - (int64_t)l * s) * 1024 / 1000 >> 12);
    }
}

void Carro_Suspensao(const Carro *c, const CarroParams *p, const int32_t chao[4], CarroSuspensao *s) {
    int32_t L = p->cg_frente + p->cg_tras, B = ou(p->bitola, SUSP_BITOLA), k = ou(p->mola, SUSP_MOLA);
    int32_t h = ou(p->altura_cg, SUSP_CG), curso = ou(p->curso, SUSP_CURSO);
    if (L <= 0 || p->massa <= 0) {
        memset(s, 0, sizeof *s);
        return;
    }
    /* o peso em cada roda: o estático do eixo dividido por 2, a freada joga para a frente e a curva para fora */
    int32_t peso = p->massa * CARRO_G / 1000, fz_f = (int32_t)((int64_t)peso * p->cg_tras / L), fz_t = peso - fz_f;
    int32_t trans_long = (int32_t)((int64_t)p->massa * c->acel_frente / 1000 * h / L);  /* N: + acelerando, vai para trás */
    int32_t trans_lado = (int32_t)((int64_t)p->massa * c->acel_lado / 1000 * h / B);    /* N: + virando à direita, vai para a esquerda */
    int32_t lado_f = (int32_t)((int64_t)trans_lado * fz_f / peso), lado_t = trans_lado - lado_f;
    int32_t carga[4] = {
        fz_f / 2 - trans_long / 2 + lado_f, fz_f / 2 - trans_long / 2 - lado_f,
        fz_t / 2 + trans_long / 2 + lado_t, fz_t / 2 + trans_long / 2 - lado_t,
    };
    /* o chão: o plano das 4 rodas (a altura, a inclinação de frente e a de lado) e a torção que sobra em cada uma */
    s->altura = (chao[0] + chao[1] + chao[2] + chao[3]) / 4;
    int32_t torcao = ((chao[0] - chao[1]) - (chao[2] - chao[3])) / 4;
    static const int8_t sinal_torcao[4] = { 1, -1, -1, 1 };
    int32_t soma_f = 0, soma_t = 0, soma_e = 0, soma_d = 0;
    for (int i = 0; i < 4; i++) {
        int32_t cmp = carga[i] / k + sinal_torcao[i] * torcao; /* a roda no chão mais alto que o plano aperta mais */
        s->comp[i] = cmp < 0 ? 0 : (cmp > curso ? curso : cmp);
        if (i < 2) soma_f += s->comp[i]; else soma_t += s->comp[i];
        if (i & 1) soma_d += s->comp[i]; else soma_e += s->comp[i];
    }
    /* o corpo: o chão (o nariz desce quando a frente está mais baixa) mais as molas (a frente apertada abaixa o nariz) */
    int32_t chao_f = (chao[0] + chao[1]) / 2, chao_t = (chao[2] + chao[3]) / 2, chao_e = (chao[0] + chao[2]) / 2, chao_d = (chao[1] + chao[3]) / 2;
    s->arfagem = (int32_t)(((int64_t)(chao_t - chao_f) + (soma_f - soma_t) / 2) * 4096 / L);
    s->rolagem = (int32_t)(((int64_t)(chao_e - chao_d) + (soma_d - soma_e) / 2) * 4096 / B);
}

int Carro_SuspensaoTeste(char *msg, int max) {
    static const CarroParams p = {
        .massa = 1200, .inercia = 1600, .cg_frente = 1200, .cg_tras = 1400, .rigidez_f = 70000, .rigidez_t = 80000,
        .aderencia = 4096, .tracao_max = 6000, .freio_max = 12000, .arrasto = 1638, .rolamento = 150, .volante_max = 2458,
    };
    static const int32_t plano[4] = { 0, 0, 0, 0 }, degrau[4] = { 0, 60, 0, 0 };
    Carro c;
    memset(&c, 0, sizeof c);
    CarroSuspensao parado, freando, curva, pedra;
    Carro_Suspensao(&c, &p, plano, &parado);
    c.acel_frente = -8000; /* freando a ~0,8 g */
    Carro_Suspensao(&c, &p, plano, &freando);
    c.acel_frente = 0;
    c.acel_lado = 6000; /* virando à direita a ~0,6 g */
    Carro_Suspensao(&c, &p, plano, &curva);
    c.acel_lado = 0;
    Carro_Suspensao(&c, &p, degrau, &pedra);
    int ok1 = parado.comp[0] == parado.comp[1] && parado.comp[2] == parado.comp[3] && parado.comp[0] > parado.comp[2] &&
              parado.rolagem == 0 && parado.comp[2] > 0 && parado.comp[0] < SUSP_CURSO;
    int ok2 = freando.comp[0] > parado.comp[0] && freando.comp[2] < parado.comp[2] && freando.arfagem > parado.arfagem;
    int ok3 = curva.comp[0] > curva.comp[1] && curva.comp[2] > curva.comp[3] && curva.rolagem < 0;
    int ok4 = pedra.comp[1] > pedra.comp[0] && pedra.rolagem < 0 && pedra.altura == 15;
    /* as rodas no mundo: virado para +z (rumo 0), a da frente direita fica à direita (+x) e na frente (+z) */
    int32_t wx[4], wz[4];
    Carro_Rodas(&c, &p, wx, wz);
    int ok5 = wx[1] > 0 && wz[1] > 0 && wx[0] < 0 && wz[2] < 0 && wz[1] - wz[3] == (int32_t)((int64_t)2600 * 1024 / 1000);
    snprintf(msg, (size_t)max, "parado: frente %d mm, tras %d mm (%s); freando: frente %d, tras %d, arfagem %d (%s); curva a direita: "
             "esquerda %d, direita %d, rolagem %d (%s); degrau de 60 mm na frente direita: %d contra %d, rolagem %d (%s); rodas no mundo %s",
             (int)parado.comp[0], (int)parado.comp[2], ok1 ? "ok" : "NAO", (int)freando.comp[0], (int)freando.comp[2], (int)freando.arfagem,
             ok2 ? "ok" : "NAO", (int)curva.comp[0], (int)curva.comp[1], (int)curva.rolagem, ok3 ? "ok" : "NAO", (int)pedra.comp[1],
             (int)pedra.comp[0], (int)pedra.rolagem, ok4 ? "ok" : "NAO", ok5 ? "ok" : "NAO");
    return ok1 && ok2 && ok3 && ok4 && ok5;
}

/* ------------------------------------------------------------------ o autoteste (KC1) */

/* um sedã de 1.200 kg: os números de partida (o arquivo do carro do Studio, o KC6, troca estes) */
static const CarroParams s_sedan = {
    .massa = 1200, .inercia = 1600, .cg_frente = 1200, .cg_tras = 1400, .rigidez_f = 70000, .rigidez_t = 80000,
    .aderencia = 4096, .tracao_max = 6000, .freio_max = 12000, .arrasto = 1638, .rolamento = 150, .volante_max = 2458,
};

static void Rodar(Carro *c, int passos, int32_t acel, int32_t freio, int32_t volante) {
    for (int i = 0; i < passos; i++) Carro_Passo(c, &s_sedan, acel, freio, volante);
}

int Carro_Teste(char *msg, int max) {
    int erros = 0;
    /* o seno: 0, 90, 180 e 270 graus e um ponto no meio */
    int32_t s0 = Carro_Sen(0), s90 = Carro_Sen(1024), s180 = Carro_Sen(2048), s270 = Carro_Sen(3072), s30 = Carro_Sen(341);
    if (s0 != 0 || s90 < 4080 || s90 > 4100 || s180 > 10 || s180 < -10 || s270 > -4080 || s30 < 2030 || s30 > 2070) erros++;
    /* 1. acelerar 5 s em linha reta: entre 15 e 30 m/s, sem desviar */
    Carro a;
    memset(&a, 0, sizeof a);
    Rodar(&a, 300, 4096, 0, 0);
    int ok1 = a.v_frente > 15000 && a.v_frente < 30000 && a.rumo == 0 && a.x == 0;
    erros += !ok1;
    /* 2. frear a 20 m/s: para em 15 a 30 m (o freio de 1 g com o pneu de 1,0) e não anda para trás */
    Carro b;
    memset(&b, 0, sizeof b);
    b.v_frente = 20000;
    Rodar(&b, 300, 0, 4096, 0);
    int ok2 = b.v_frente == 0 && b.z > 15 * 1024 && b.z < 30 * 1024;
    erros += !ok2;
    /* 3. a curva devagar (8 m/s, volante a 10% para a direita): gira para a direita e a aceleração de lado é pequena */
    Carro d;
    memset(&d, 0, sizeof d);
    d.v_frente = 8000;
    Rodar(&d, 180, 600, 0, 410);
    int ok3 = d.giro > 0 && d.rumo > 0 && d.rumo < 2048 && d.acel_lado > 0 && d.acel_lado < 6000 && !d.escorregando;
    erros += !ok3;
    /* 4. o limite: 30 m/s com o volante todo: o pneu escorrega e a aceleração de lado não passa de ~1,1 g */
    Carro e;
    memset(&e, 0, sizeof e);
    e.v_frente = 30000;
    int32_t pior = 0;
    int escorregou = 0;
    for (int i = 0; i < 120; i++) {
        Carro_Passo(&e, &s_sedan, 0, 0, 4096);
        int32_t al = e.acel_lado < 0 ? -e.acel_lado : e.acel_lado;
        if (al > pior) pior = al;
        escorregou |= e.escorregando;
    }
    int ok4 = escorregou && pior < 11000 && pior > 5000;
    erros += !ok4;
    /* 5. a mesma entrada dá o mesmo carro (o replay) */
    Carro f, g;
    memset(&f, 0, sizeof f);
    memset(&g, 0, sizeof g);
    Rodar(&f, 200, 4096, 0, 1500);
    Rodar(&g, 200, 4096, 0, 1500);
    int ok5 = memcmp(&f, &g, sizeof f) == 0;
    erros += !ok5;
    /* 6. o motor e o câmbio: 20 s de acelerador todo sobe as marchas sem ir e voltar, o rpm não passa do corte */
    CarroParams cm = s_sedan;
    static const int32_t rel[6] = { 400, 250, 170, 130, 100, 0 }, tq[8] = { 2000, 2800, 3500, 4000, 4096, 3900, 3500, 2600 };
    cm.marchas = 5;
    memcpy(cm.relacao, rel, sizeof rel);
    memcpy(cm.torque, tq, sizeof tq);
    cm.rpm_lenta = 900;
    cm.rpm_max = 7000;
    cm.rpm_sobe = 6200;
    cm.rpm_desce = 2500;
    Carro h;
    memset(&h, 0, sizeof h);
    int trocas = 0, desceu = 0;
    int32_t rpm_max = 0;
    for (int i = 0; i < 1200; i++) {
        uint8_t antes = h.marcha;
        Carro_Passo(&h, &cm, 4096, 0, 0);
        trocas += h.marcha != antes;
        desceu |= h.marcha < antes;
        if (h.rpm > rpm_max) rpm_max = h.rpm;
    }
    int ok6 = h.marcha >= 3 && trocas == h.marcha && !desceu && rpm_max <= 7000 && h.v_frente > 30000;
    erros += !ok6;
    snprintf(msg, (size_t)max, "seno %d %d %d %d (30 graus %d); acelera 5 s: %d mm/s (%s); freia de 20 m/s em %d mm (%s); "
             "curva devagar: giro %d mrad/s, lado %d mm/s2 (%s); limite: lado max %d mm/s2, escorregou %d (%s); repete igual %s; "
             "cambio: 20 s na marcha %d, %d trocas, rpm max %d, %d mm/s (%s)",
             (int)s0, (int)s90, (int)s180, (int)s270, (int)s30, (int)a.v_frente, ok1 ? "ok" : "NAO", (int)(b.z * 1000 / 1024),
             ok2 ? "ok" : "NAO", (int)d.giro, (int)d.acel_lado, ok3 ? "ok" : "NAO", (int)pior, escorregou, ok4 ? "ok" : "NAO",
             ok5 ? "sim" : "NAO", (int)h.marcha + 1, trocas, (int)rpm_max, (int)h.v_frente, ok6 ? "ok" : "NAO");
    return erros == 0;
}
