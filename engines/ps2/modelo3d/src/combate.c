#include "combate.h"

#include <stdio.h>

static float s_folego_max, s_folego = 1.0f;
static int s_cansado; /* esvaziou: só volta a correr com 25% */
static float s_veneno_dps, s_veneno_tempo;
static int s_escondido;

typedef struct {
    int usado, tipo;
    float x0, z0, x1, z1, dps;
} Zona;
static Zona s_z[COMBATE_ZONAS];

void Combate_Folego(float segundos)
{
    s_folego_max = segundos > 0.0f ? segundos : 0.0f;
    s_folego = 1.0f;
    s_cansado = 0;
}

float Combate_FolegoPasso(float dt, int correndo)
{
    if (s_folego_max <= 0.0f) return 1.0f;
    if (dt > 0.0f) {
        if (correndo && !s_cansado) s_folego -= dt / s_folego_max;
        else s_folego += dt / (s_folego_max * 2.0f);
        if (s_folego <= 0.0f) {
            s_folego = 0.0f;
            s_cansado = 1;
        }
        if (s_folego > 1.0f) s_folego = 1.0f;
        if (s_cansado && s_folego >= 0.25f) s_cansado = 0;
    }
    return s_folego;
}

int Combate_PodeCorrer(void) { return s_folego_max <= 0.0f || (!s_cansado && s_folego > 0.0f); }

void Combate_Envenenar(float dano_por_segundo, float segundos)
{
    s_veneno_dps = dano_por_segundo > 0.0f ? dano_por_segundo : 0.0f;
    s_veneno_tempo = segundos > 0.0f ? segundos : 0.0f;
}

void Combate_Curar(void) { s_veneno_tempo = 0.0f; }

int Combate_Envenenado(void) { return s_veneno_tempo > 0.0f && s_veneno_dps > 0.0f; }

float Combate_VenenoPasso(float dt)
{
    if (!Combate_Envenenado() || dt <= 0.0f) return 0.0f;
    float t = dt < s_veneno_tempo ? dt : s_veneno_tempo; /* o último passo só conta o que faltava */
    s_veneno_tempo -= t;
    return s_veneno_dps * t;
}

int Combate_Zona(float x0, float z0, float x1, float z1, float dano_por_segundo, int tipo)
{
    if (tipo < COMBATE_FOGO || tipo > COMBATE_ELETRICO) tipo = COMBATE_FOGO;
    for (int i = 0; i < COMBATE_ZONAS; i++) {
        Zona *z = &s_z[i];
        if (z->usado) continue;
        z->usado = 1;
        z->tipo = tipo;
        z->x0 = x0 < x1 ? x0 : x1;
        z->x1 = x0 < x1 ? x1 : x0;
        z->z0 = z0 < z1 ? z0 : z1;
        z->z1 = z0 < z1 ? z1 : z0;
        z->dps = dano_por_segundo;
        return i;
    }
    return -1;
}

void Combate_ZonasLimpar(void)
{
    for (int i = 0; i < COMBATE_ZONAS; i++) s_z[i].usado = 0;
}

float Combate_ZonasPasso(float dt, float x, float z, int *tipo)
{
    float dano = 0.0f, maior = 0.0f;
    int t = 0;
    for (int i = 0; i < COMBATE_ZONAS; i++) {
        const Zona *zn = &s_z[i];
        if (!zn->usado || x < zn->x0 || x > zn->x1 || z < zn->z0 || z > zn->z1) continue;
        float d = zn->dps * dt;
        dano += d;
        if (d > maior) {
            maior = d;
            t = zn->tipo;
        }
    }
    if (tipo) *tipo = t;
    return dano;
}

void Combate_Esconder(int escondido) { s_escondido = escondido != 0; }

int Combate_Escondido(void) { return s_escondido; }

int Combate_Teste(char *msg, int max)
{
    /* o estado do jogo fica guardado */
    float fm = s_folego_max, f = s_folego, vd = s_veneno_dps, vt = s_veneno_tempo;
    int ca = s_cansado, es = s_escondido;
    Zona zonas[COMBATE_ZONAS];
    for (int i = 0; i < COMBATE_ZONAS; i++) zonas[i] = s_z[i];
    Combate_ZonasLimpar();

    const float dt = 1.0f / 60.0f;
    /* o fôlego de 2 s: correndo, acaba perto do quadro 120; parado, volta a 25% em 1 s e cheio em 4 s */
    Combate_Folego(2.0f);
    int acabou = -1;
    for (int q = 1; q <= 200 && acabou < 0; q++) {
        Combate_FolegoPasso(dt, 1);
        if (!Combate_PodeCorrer()) acabou = q;
    }
    int volta25 = -1;
    for (int q = 1; q <= 300 && volta25 < 0; q++) {
        Combate_FolegoPasso(dt, 0);
        if (Combate_PodeCorrer()) volta25 = q;
    }
    for (int q = 0; q < 240; q++) Combate_FolegoPasso(dt, 0);
    int folego = acabou >= 118 && acabou <= 122 && volta25 >= 58 && volta25 <= 62 && Combate_FolegoPasso(0.0f, 0) > 0.999f;
    Combate_Folego(0.0f);
    int sem_folego = Combate_PodeCorrer() && Combate_FolegoPasso(dt, 1) == 1.0f;
    /* o veneno: 5 por segundo durante 2 s = 10 de dano em 3 s, depois acaba */
    Combate_Envenenar(5.0f, 2.0f);
    float veneno = 0.0f;
    for (int q = 0; q < 180; q++) veneno += Combate_VenenoPasso(dt);
    int vok = veneno > 9.9f && veneno < 10.1f && !Combate_Envenenado();
    Combate_Envenenar(5.0f, 10.0f);
    Combate_Curar();
    int curou = !Combate_Envenenado() && Combate_VenenoPasso(dt) == 0.0f;
    /* as zonas: fogo de 0..2 e ácido de 1..3 (cantos trocados); dentro das duas, fora, e o tipo do maior dano */
    Combate_Zona(0.0f, 0.0f, 2.0f, 2.0f, 6.0f, COMBATE_FOGO);
    Combate_Zona(3.0f, 3.0f, 1.0f, 1.0f, 12.0f, COMBATE_ACIDO);
    int t_duas = 0, t_fora = 9, t_fogo = 0;
    float d_duas = Combate_ZonasPasso(1.0f, 1.5f, 1.5f, &t_duas), d_fora = Combate_ZonasPasso(1.0f, 5.0f, 5.0f, &t_fora),
          d_fogo = Combate_ZonasPasso(1.0f, 0.5f, 0.5f, &t_fogo);
    int zonas_ok = d_duas > 17.9f && d_duas < 18.1f && t_duas == COMBATE_ACIDO && d_fora == 0.0f && t_fora == 0 && d_fogo > 5.9f && t_fogo == COMBATE_FOGO;
    Combate_Esconder(1);
    int esc = Combate_Escondido();
    Combate_Esconder(0);
    esc = esc && !Combate_Escondido();

    s_folego_max = fm;
    s_folego = f;
    s_cansado = ca;
    s_veneno_dps = vd;
    s_veneno_tempo = vt;
    s_escondido = es;
    for (int i = 0; i < COMBATE_ZONAS; i++) s_z[i] = zonas[i];
    int ok = folego && sem_folego && vok && curou && zonas_ok && esc;
    if (msg)
        snprintf(msg, (size_t)max, "folego acabou no quadro %d e voltou a 25%% no %d %d, sem folego %d; veneno %.1f %d, curar %d; zonas %.1f (tipo %d) e fora %.1f %d; esconder %d%s",
                 acabou, volta25, folego, sem_folego, (double)veneno, vok, curou, (double)d_duas, t_duas, (double)d_fora, zonas_ok, esc, ok ? "" : " falhou");
    return ok;
}
