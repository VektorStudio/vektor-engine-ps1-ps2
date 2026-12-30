#include "corrida.h"
#include <stdio.h>
#include <string.h>

void Replay_Comecar(Replay *r, ReplayQuadro *anel, int32_t cap) {
    r->anel = anel;
    r->cap = cap > 0 ? cap : 0;
    r->n = 0;
    r->prox = 0;
}

void Replay_Gravar(Replay *r, const Carro *c) {
    if (r->cap == 0) return;
    ReplayQuadro *q = &r->anel[r->prox];
    q->x = c->x;
    q->z = c->z;
    q->rumo = (int16_t)c->rumo;
    int32_t v = c->v_frente / 100;
    q->v_dms = (int16_t)(v > 32767 ? 32767 : (v < -32768 ? -32768 : v));
    q->rpm = (int16_t)(c->rpm > 32767 ? 32767 : c->rpm);
    q->marcha = (int16_t)c->marcha;
    r->prox = (r->prox + 1) % r->cap;
    if (r->n < r->cap) r->n++;
}

int Replay_Tocar(const Replay *r, int32_t i, Carro *c) {
    if (i < 0 || i >= r->n) return 0;
    int32_t inicio = r->n < r->cap ? 0 : r->prox; /* com o anel cheio, o mais velho é o próximo a ser escrito */
    const ReplayQuadro *q = &r->anel[(inicio + i) % r->cap];
    memset(c, 0, sizeof *c);
    c->x = q->x;
    c->z = q->z;
    c->rumo = q->rumo;
    c->v_frente = q->v_dms * 100;
    c->rpm = q->rpm;
    c->marcha = (uint8_t)q->marcha;
    return 1;
}

/* m:ss.cc de quadros a 60 Hz */
static void Tempo(char *s, int max, int32_t quadros) {
    int32_t cs = quadros * 100 / 60;
    snprintf(s, (size_t)max, "%d:%02d.%02d", (int)(cs / 6000), (int)(cs / 100 % 60), (int)(cs % 100));
}

void CarroHud_Texto(char *linha1, int max1, char *linha2, int max2, const Carro *c, const PistaEstado *e) {
    int32_t v = c->v_frente < 0 ? -c->v_frente : c->v_frente;
    snprintf(linha1, (size_t)max1, "%d KM/H  %d  %d RPM", (int)((int64_t)v * 36 / 10000), (int)c->marcha + 1, (int)c->rpm);
    char agora[16], melhor[16];
    Tempo(agora, (int)sizeof agora, e->quadros_volta);
    if (e->melhor > 0) Tempo(melhor, (int)sizeof melhor, e->melhor);
    else snprintf(melhor, sizeof melhor, "-:--.--");
    snprintf(linha2, (size_t)max2, "VOLTA %d  %s  MELHOR %s%s", (int)e->volta + 1, agora, melhor, e->contramao ? "  CONTRAMAO" : "");
}

uint16_t CarroSom_Tom(int32_t rpm, int32_t rpm_lenta) {
    if (rpm_lenta <= 0) rpm_lenta = 900;
    int32_t tom = (int32_t)((int64_t)0x1000 * (rpm > 0 ? rpm : 0) / rpm_lenta);
    return (uint16_t)(tom < 0x0400 ? 0x0400 : (tom > 0x3FFF ? 0x3FFF : tom)); /* 0x3FFF: o mais agudo que o SPU toca */
}

int Corrida_Teste(char *msg, int max) {
    /* 1. o replay: 100 quadros num anel de 64 guardam os 64 últimos, do mais velho ao mais novo */
    static ReplayQuadro anel[64];
    Replay r;
    Replay_Comecar(&r, anel, 64);
    Carro c;
    memset(&c, 0, sizeof c);
    for (int32_t i = 0; i < 100; i++) {
        c.x = i * 100;
        c.rumo = i & 4095;
        c.v_frente = 20000 + i * 10;
        c.rpm = 3000 + i;
        Replay_Gravar(&r, &c);
    }
    Carro t0, t63, fora;
    int ok1 = r.n == 64 && Replay_Tocar(&r, 0, &t0) && Replay_Tocar(&r, 63, &t63) && !Replay_Tocar(&r, 64, &fora) &&
              t0.x == 3600 && t63.x == 9900 && t63.rpm == 3099 && t63.v_frente == 20900;
    /* 2. o HUD: 25 m/s = 90 km/h; 3.750 quadros = 1:02.50 */
    PistaEstado e;
    memset(&e, 0, sizeof e);
    e.volta = 1;
    e.quadros_volta = 3750;
    e.melhor = 3444;
    c.v_frente = 25000;
    c.marcha = 3;
    c.rpm = 6200;
    char l1[48], l2[64];
    CarroHud_Texto(l1, (int)sizeof l1, l2, (int)sizeof l2, &c, &e);
    int ok2 = strcmp(l1, "90 KM/H  4  6200 RPM") == 0 && strcmp(l2, "VOLTA 2  1:02.50  MELHOR 0:57.40") == 0;
    /* 3. o som do motor: a lenta no tom de origem, o dobro da rotação uma oitava acima, o teto do SPU */
    int ok3 = CarroSom_Tom(900, 900) == 0x1000 && CarroSom_Tom(1800, 900) == 0x2000 && CarroSom_Tom(9000, 900) == 0x3FFF &&
              CarroSom_Tom(0, 900) == 0x0400;
    snprintf(msg, (size_t)max, "replay: %d quadros no anel, o mais velho x=%d e o mais novo x=%d (%s); HUD '%s' / '%s' (%s); "
             "motor: lenta 0x%X, o dobro 0x%X, teto 0x%X (%s)",
             (int)r.n, (int)t0.x, (int)t63.x, ok1 ? "ok" : "NAO", l1, l2, ok2 ? "ok" : "NAO", (unsigned)CarroSom_Tom(900, 900),
             (unsigned)CarroSom_Tom(1800, 900), (unsigned)CarroSom_Tom(9000, 900), ok3 ? "ok" : "NAO");
    return ok1 && ok2 && ok3;
}
