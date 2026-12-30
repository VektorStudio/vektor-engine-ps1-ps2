#include "fisica.h"
#include "terreno.h"

#include <kernel.h>
#include <timer.h>
#include <math.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ode/ode.h>

#define FISICA_DT (1.0f / 60.0f)
#define FISICA_CONTATOS 4         /* pontos de contato por par (o ODE junta os de cada passo num grupo só) */
#define FISICA_VEL_DORMIR 0.08f   /* m/s e rad/s: abaixo disso conta para dormir */
#define FISICA_PASSOS_DORMIR 30   /* meio segundo quieto */
/* O corpo rápido entra na parede até o que anda num passo (8 m/s = 0,133 m em 1/60 s) antes do contato o empurrar de
 * volta: o passo do quadro é dividido em até FISICA_SUBPASSOS para ninguém andar mais que FISICA_FRACAO do próprio
 * tamanho (o menor meio-lado ou o raio) de uma vez. Parado ou devagar, continua um passo só. */
#define FISICA_SUBPASSOS 4
#define FISICA_FRACAO 0.25f

static dWorldID s_mundo;
static dSpaceID s_espaco;
static dJointGroupID s_contatos;
static dGeomID s_chao;
static dBodyID s_corpo[FISICA_MAX];
static dGeomID s_geom[FISICA_MAX];
static float s_quique[FISICA_MAX], s_atrito[FISICA_MAX];
static float s_tam[FISICA_MAX]; /* o menor meio-lado (caixa) ou o raio (esfera, cápsula), em metros */
static int s_quieto[FISICA_MAX];
static dGeomID s_parede[JOG_CAIXAS_MAX];
static int s_n_paredes;
static float s_soma_paredes = -1.0f;
static unsigned s_ticks;
static int s_bytes, s_pico, s_sem_terreno;

/* ---- a memória do ODE: os pedidos passam por aqui para a conta (os bytes vivos e o pico) ---- */

static void *Pedir(size_t n)
{
    void *p = malloc(n);
    if (p) { s_bytes += (int)n; if (s_bytes > s_pico) s_pico = s_bytes; }
    return p;
}

static void *Trocar(void *p, size_t velho, size_t novo)
{
    void *q = realloc(p, novo);
    if (q) { s_bytes += (int)novo - (int)velho; if (s_bytes > s_pico) s_pico = s_bytes; }
    return q;
}

static void Soltar(void *p, size_t n)
{
    if (!p) return;
    free(p);
    s_bytes -= (int)n;
}

static int Iniciar(void)
{
    if (s_mundo) return 1;
    dSetAllocHandler(Pedir);
    dSetReallocHandler(Trocar);
    dSetFreeHandler(Soltar);
    s_mundo = dWorldCreate();
    s_espaco = dHashSpaceCreate(0);
    s_contatos = dJointGroupCreate(0);
    if (!s_mundo || !s_espaco || !s_contatos) return 0;
    dWorldSetGravity(s_mundo, 0.0f, -9.81f, 0.0f);
    dWorldSetCFM(s_mundo, 1e-5f);
    dWorldSetQuickStepNumIterations(s_mundo, 10);
    dWorldSetContactMaxCorrectingVel(s_mundo, 5.0f);
    dWorldSetContactSurfaceLayer(s_mundo, 0.002f);
    s_chao = dCreatePlane(s_espaco, 0.0f, 1.0f, 0.0f, 0.0f);
    return 1;
}

/* Desfaz tudo (o mundo, o espaço com as geometrias, os contatos): a memória do ODE volta ao começo. */
static void Fechar(void)
{
    if (!s_mundo) return;
    for (int i = 0; i < FISICA_MAX; i++) {
        if (s_geom[i]) dGeomDestroy(s_geom[i]);
        if (s_corpo[i]) dBodyDestroy(s_corpo[i]);
        s_geom[i] = 0;
        s_corpo[i] = 0;
    }
    dJointGroupDestroy(s_contatos);
    dSpaceDestroy(s_espaco); /* leva o chão e as paredes junto */
    dWorldDestroy(s_mundo);
    dCloseODE();
    s_mundo = 0; s_espaco = 0; s_contatos = 0; s_chao = 0;
    s_n_paredes = 0;
    s_soma_paredes = -1.0f;
}

static int Valido(int id) { return id >= 0 && id < FISICA_MAX && s_corpo[id]; }
static float Lim01(float v) { return v < 0.0f ? 0.0f : (v > 1.0f ? 1.0f : v); }

int Fisica_Criar(int forma, float x, float y, float z, float a, float b, float c, float massa)
{
    if (!(massa > 0.0f) || !(a > 0.0f)) return -1;
    if (forma == FISICA_CAIXA && (!(b > 0.0f) || !(c > 0.0f))) return -1;
    if (forma == FISICA_CAPSULA && !(b > 0.0f)) return -1;
    if (forma != FISICA_ESFERA && forma != FISICA_CAIXA && forma != FISICA_CAPSULA) return -1;
    if (!Iniciar()) return -1;
    int i = 0;
    while (i < FISICA_MAX && s_corpo[i]) i++;
    if (i == FISICA_MAX) return -1;
    dBodyID corpo = dBodyCreate(s_mundo);
    dGeomID g = 0;
    dMass m;
    if (forma == FISICA_ESFERA) {
        g = dCreateSphere(s_espaco, a);
        dMassSetSphereTotal(&m, massa, a);
    } else if (forma == FISICA_CAIXA) {
        g = dCreateBox(s_espaco, a, b, c);
        dMassSetBoxTotal(&m, massa, a, b, c);
    } else {
        /* a cápsula do ODE é deitada no eixo z: gira 90 graus em x para ficar de pé (a pessoa, o barril) */
        g = dCreateCCylinder(s_espaco, a, b);
        dMassSetCappedCylinderTotal(&m, massa, 3, a, b);
        dMatrix3 r;
        dRFromAxisAndAngle(r, 1.0f, 0.0f, 0.0f, (dReal)(M_PI / 2.0));
        if (corpo) dBodySetRotation(corpo, r); /* FR7 (21/11/2026, a revisão dos agy): o corpo nulo é conferido logo abaixo */
        dMassRotate(&m, r);
    }
    if (!corpo || !g) {
        if (g) dGeomDestroy(g);
        if (corpo) dBodyDestroy(corpo);
        return -1;
    }
    dBodySetMass(corpo, &m);
    dGeomSetBody(g, corpo);
    dGeomSetData(g, (void *)(intptr_t)(i + 1));
    dBodySetPosition(corpo, x, y, z);
    s_corpo[i] = corpo;
    s_geom[i] = g;
    s_quique[i] = 0.3f;
    s_atrito[i] = 0.6f;
    s_tam[i] = forma == FISICA_CAIXA ? 0.5f * (a < b ? (a < c ? a : c) : (b < c ? b : c)) : a;
    s_quieto[i] = 0;
    return i;
}

int Fisica_Material(int id, float quique, float atrito)
{
    if (!Valido(id)) return 0;
    s_quique[id] = Lim01(quique);
    s_atrito[id] = Lim01(atrito);
    return 1;
}

int Fisica_Empurrar(int id, float vx, float vy, float vz)
{
    if (!Valido(id)) return 0;
    const dReal *v = dBodyGetLinearVel(s_corpo[id]);
    dBodySetLinearVel(s_corpo[id], v[0] + vx, v[1] + vy, v[2] + vz);
    dBodyEnable(s_corpo[id]);
    s_quieto[id] = 0;
    return 1;
}

int Fisica_Ler(int id, float *pos, float *giro_y, float *rot9)
{
    if (!Valido(id)) return 0;
    const dReal *p = dBodyGetPosition(s_corpo[id]);
    const dReal *r = dBodyGetRotation(s_corpo[id]); /* 3 linhas de 4 */
    if (pos) { pos[0] = p[0]; pos[1] = p[1]; pos[2] = p[2]; }
    if (giro_y) *giro_y = atan2f(r[2], r[0]);
    if (rot9)
        for (int l = 0; l < 3; l++)
            for (int k = 0; k < 3; k++) rot9[l * 3 + k] = r[l * 4 + k];
    return dBodyIsEnabled(s_corpo[id]) ? 1 : 2;
}

int Fisica_Colocar(int id, float x, float y, float z)
{
    if (!Valido(id)) return 0;
    dMatrix3 r;
    dRSetIdentity(r);
    if (dGeomGetClass(s_geom[id]) == dCCylinderClass) dRFromAxisAndAngle(r, 1.0f, 0.0f, 0.0f, (dReal)(M_PI / 2.0));
    dBodySetPosition(s_corpo[id], x, y, z);
    dBodySetRotation(s_corpo[id], r);
    dBodySetLinearVel(s_corpo[id], 0.0f, 0.0f, 0.0f);
    dBodySetAngularVel(s_corpo[id], 0.0f, 0.0f, 0.0f);
    dBodyEnable(s_corpo[id]);
    s_quieto[id] = 0;
    return 1;
}

void Fisica_Apagar(int id)
{
    if (!Valido(id)) return;
    dGeomDestroy(s_geom[id]);
    dBodyDestroy(s_corpo[id]);
    s_geom[id] = 0;
    s_corpo[id] = 0;
}

void Fisica_Limpar(void)
{
    for (int i = 0; i < FISICA_MAX; i++) Fisica_Apagar(i);
}

int Fisica_Contar(int *acordados)
{
    int n = 0, a = 0;
    for (int i = 0; i < FISICA_MAX; i++)
        if (s_corpo[i]) { n++; if (dBodyIsEnabled(s_corpo[i])) a++; }
    if (acordados) *acordados = a;
    return n;
}

unsigned Fisica_Ticks(void) { return s_ticks; }
int Fisica_Bytes(int *pico) { if (pico) *pico = s_pico; return s_bytes; }

/* As caixas do mundo viram caixas paradas do ODE (sem corpo); refeitas só quando a lista muda (a troca de sala). */
static void Paredes(const Caixa *cx, int n)
{
    if (n > JOG_CAIXAS_MAX) n = JOG_CAIXAS_MAX;
    if (n < 0 || !cx) n = 0;
    float soma = (float)n;
    for (int i = 0; i < n; i++)
        for (int k = 0; k < 3; k++) soma += (cx[i].min[k] * 3.0f + cx[i].max[k] * 7.0f) * (float)(i + 1);
    if (soma == s_soma_paredes && n == s_n_paredes) return;
    for (int i = 0; i < s_n_paredes; i++) dGeomDestroy(s_parede[i]);
    s_n_paredes = 0;
    for (int i = 0; i < n; i++) {
        float lx = cx[i].max[0] - cx[i].min[0], ly = cx[i].max[1] - cx[i].min[1], lz = cx[i].max[2] - cx[i].min[2];
        if (!(lx > 0.0f && ly > 0.0f && lz > 0.0f)) continue;
        dGeomID g = dCreateBox(s_espaco, lx, ly, lz);
        dGeomSetPosition(g, (cx[i].min[0] + cx[i].max[0]) * 0.5f, (cx[i].min[1] + cx[i].max[1]) * 0.5f,
                         (cx[i].min[2] + cx[i].max[2]) * 0.5f);
        s_parede[s_n_paredes++] = g;
    }
    s_soma_paredes = soma;
}

static int Indice(dGeomID g)
{
    intptr_t d = (intptr_t)dGeomGetData(g);
    return d >= 1 && d <= FISICA_MAX ? (int)d - 1 : -1;
}

/* O par que talvez se toque: cria os contatos (o atrito é a média dos dois; o quique, o maior). */
static void Perto(void *dado, dGeomID o1, dGeomID o2)
{
    (void)dado;
    dBodyID b1 = dGeomGetBody(o1), b2 = dGeomGetBody(o2);
    int ativo1 = b1 && dBodyIsEnabled(b1), ativo2 = b2 && dBodyIsEnabled(b2);
    if (!ativo1 && !ativo2) return; /* dois parados (ou dormindo): nada a fazer */
    dContact ct[FISICA_CONTATOS];
    int n = dCollide(o1, o2, FISICA_CONTATOS, &ct[0].geom, sizeof(dContact));
    if (n <= 0) return;
    int i1 = Indice(o1), i2 = Indice(o2);
    float mu = i1 >= 0 && i2 >= 0 ? (s_atrito[i1] + s_atrito[i2]) * 0.5f : (i1 >= 0 ? s_atrito[i1] : (i2 >= 0 ? s_atrito[i2] : 0.6f));
    float q1 = i1 >= 0 ? s_quique[i1] : 0.0f, q2 = i2 >= 0 ? s_quique[i2] : 0.0f;
    float q = q1 > q2 ? q1 : q2;
    if (b1 && !ativo1) dBodyEnable(b1); /* o que dormia e foi batido acorda */
    if (b2 && !ativo2) dBodyEnable(b2);
    for (int k = 0; k < n; k++) {
        ct[k].surface.mode = dContactBounce | dContactApprox1;
        ct[k].surface.mu = mu;
        ct[k].surface.bounce = q;
        ct[k].surface.bounce_vel = 0.4f;
        dJointID j = dJointCreateContact(s_mundo, s_contatos, &ct[k]);
        dJointAttach(j, b1, b2);
    }
}

/* O terreno (a grade de alturas do jogo): o ODE só conhece o plano y = 0; onde o terreno é mais alto, o corpo é posto em
 * cima dele e a velocidade de descida vira o quique. */
static void Terreno(int i)
{
    if (s_sem_terreno) return;
    const dReal *p = dBodyGetPosition(s_corpo[i]);
    float chao = Terreno_Altura(p[0], p[2]);
    if (chao <= 0.0f) return;
    dReal aabb[6];
    dGeomGetAABB(s_geom[i], aabb); /* xmin, xmax, ymin, ymax, zmin, zmax */
    if (aabb[2] >= chao) return;
    dBodySetPosition(s_corpo[i], p[0], p[1] + (chao - aabb[2]), p[2]);
    const dReal *v = dBodyGetLinearVel(s_corpo[i]);
    if (v[1] < 0.0f) {
        float vy = -v[1] > 0.4f ? -v[1] * s_quique[i] : 0.0f;
        float k = 1.0f - s_atrito[i] * 0.1f;
        dBodySetLinearVel(s_corpo[i], v[0] * k, vy, v[2] * k);
    }
}

void Fisica_Passo(const Caixa *caixas, int n_caixas)
{
    if (!s_mundo) { s_ticks = 0; return; }
    unsigned t0 = cpu_ticks();
    Paredes(caixas, n_caixas);
    int algum = 0, sub = 1;
    for (int i = 0; i < FISICA_MAX; i++) {
        if (!s_corpo[i] || !dBodyIsEnabled(s_corpo[i])) continue;
        algum = 1;
        const dReal *v = dBodyGetLinearVel(s_corpo[i]);
        float anda = sqrtf(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]) * FISICA_DT;
        float pode = FISICA_FRACAO * s_tam[i];
        while (sub < FISICA_SUBPASSOS && anda > pode * (float)sub) sub++;
    }
    if (algum) {
        for (int k = 0; k < sub; k++) {
            dSpaceCollide(s_espaco, 0, Perto);
            dWorldQuickStep(s_mundo, FISICA_DT / (float)sub);
            dJointGroupEmpty(s_contatos);
        }
        for (int i = 0; i < FISICA_MAX; i++) {
            if (!s_corpo[i] || !dBodyIsEnabled(s_corpo[i])) continue;
            Terreno(i);
            const dReal *v = dBodyGetLinearVel(s_corpo[i]), *w = dBodyGetAngularVel(s_corpo[i]);
            float v2 = v[0] * v[0] + v[1] * v[1] + v[2] * v[2], w2 = w[0] * w[0] + w[1] * w[1] + w[2] * w[2];
            const float lim = FISICA_VEL_DORMIR * FISICA_VEL_DORMIR;
            if (v2 < lim && w2 < lim) {
                if (++s_quieto[i] >= FISICA_PASSOS_DORMIR) {
                    dBodySetLinearVel(s_corpo[i], 0.0f, 0.0f, 0.0f);
                    dBodySetAngularVel(s_corpo[i], 0.0f, 0.0f, 0.0f);
                    dBodyDisable(s_corpo[i]);
                }
            } else s_quieto[i] = 0;
        }
    }
    s_ticks = cpu_ticks() - t0;
}

/* ---- o autoteste ---- */

/* Anda até o corpo dormir (ou o limite); devolve os passos dados. */
static int AteDormir(int id, int limite, const Caixa *cx, int n)
{
    int q = 0;
    float p[3];
    while (q < limite && Fisica_Ler(id, p, NULL, NULL) == 1) { Fisica_Passo(cx, n); q++; }
    return q;
}

int Fisica_Teste(char *msg, int max)
{
    int ok = 1;
    char erro[120] = "";
    float p[3], r[9];
    Fechar();
    s_bytes = 0;
    s_pico = 0;
    s_sem_terreno = 1;

    /* 1) a esfera de 0,2 m solta de 3 m dorme no chão em y = 0,2 */
    int a = Fisica_Criar(FISICA_ESFERA, 0.0f, 3.0f, 0.0f, 0.2f, 0.0f, 0.0f, 1.0f);
    int q1 = AteDormir(a, 900, NULL, 0);
    int e1 = Fisica_Ler(a, p, NULL, NULL);
    float y1 = p[1];
    if (a < 0 || e1 != 2 || fabsf(y1 - 0.2f) > 0.03f) {
        ok = 0;
        snprintf(erro, sizeof erro, "queda: id %d estado %d y %.3f em %d passos", a, e1, (double)y1, q1);
    }
    Fisica_Limpar();

    /* 2) a esfera a 7,7, 8 e 10 m/s contra a parede de x = 5 (uma caixa do mundo): não passa de 5 - 0,2 (mais 5 cm). Três
     * velocidades porque quanto o corpo entra depende de onde o último passo antes da parede caiu (20/11: o console achou
     * 4,933 a 8 m/s e o PC 4,800, antes dos subpassos) */
    Caixa parede = { { 5.0f, -1.0f, -5.0f }, { 6.0f, 3.0f, 5.0f } };
    static const float vel_parede[3] = { 7.7f, 8.0f, 10.0f };
    float xmax = 0.0f, vpior = 0.0f;
    for (int t = 0; t < 3; t++) {
        a = Fisica_Criar(FISICA_ESFERA, 0.0f, 0.2f, 0.0f, 0.2f, 0.0f, 0.0f, 1.0f);
        Fisica_Material(a, 0.5f, 0.0f);
        Fisica_Empurrar(a, vel_parede[t], 0.0f, 0.0f);
        for (int q = 0; q < 120; q++) {
            Fisica_Passo(&parede, 1);
            Fisica_Ler(a, p, NULL, NULL);
            if (p[0] > xmax) { xmax = p[0]; vpior = vel_parede[t]; }
        }
        Fisica_Limpar();
    }
    if (ok && xmax > 4.8f + 0.05f) { ok = 0; snprintf(erro, sizeof erro, "parede: x maximo %.3f a %.1f m/s", (double)xmax, (double)vpior); }

    /* 3) a caixa de 0,5 m solta de 1,5 m girada 30 graus em z tomba e fica com uma face no chão (o centro a 0,25 m) */
    a = Fisica_Criar(FISICA_CAIXA, 0.0f, 1.5f, 0.0f, 0.5f, 0.5f, 0.5f, 5.0f);
    dMatrix3 giro;
    dRFromAxisAndAngle(giro, 0.0f, 0.0f, 1.0f, (dReal)(M_PI / 6.0));
    dBodySetRotation(s_corpo[a], giro);
    int q3 = AteDormir(a, 900, NULL, 0);
    int e3 = Fisica_Ler(a, p, NULL, r);
    float reto = fabsf(r[3]);
    if (fabsf(r[4]) > reto) reto = fabsf(r[4]);
    if (fabsf(r[5]) > reto) reto = fabsf(r[5]);
    float y3 = p[1];
    if (ok && (e3 != 2 || reto < 0.98f || fabsf(y3 - 0.25f) > 0.03f)) {
        ok = 0;
        snprintf(erro, sizeof erro, "tombo: estado %d eixo de pe %.3f y %.3f em %d passos", e3, (double)reto, (double)y3, q3);
    }
    Fisica_Limpar();

    /* 4) a caixa de 0,5 m (10 kg, atrito 0,5) empurrada a 3 m/s para perto de v² / (2µg) = 0,917 m (35% de folga: o atrito
     * do ODE é a pirâmide aproximada) */
    a = Fisica_Criar(FISICA_CAIXA, 0.0f, 0.25f, 0.0f, 0.5f, 0.5f, 0.5f, 10.0f);
    Fisica_Material(a, 0.0f, 0.5f);
    for (int q = 0; q < 20; q++) Fisica_Passo(NULL, 0); /* assenta */
    Fisica_Ler(a, p, NULL, NULL);
    float x0 = p[0];
    Fisica_Empurrar(a, 3.0f, 0.0f, 0.0f);
    AteDormir(a, 600, NULL, 0);
    Fisica_Ler(a, p, NULL, NULL);
    float freio = p[0] - x0, conta = 9.0f / (2.0f * 0.5f * 9.81f);
    if (ok && fabsf(freio - conta) > conta * 0.35f) {
        ok = 0;
        snprintf(erro, sizeof erro, "atrito: andou %.3f (conta %.3f)", (double)freio, (double)conta);
    }
    Fisica_Limpar();

    /* 5) o limite e os valores errados */
    int cheios = 0;
    for (int i = 0; i < FISICA_MAX; i++)
        if (Fisica_Criar(FISICA_ESFERA, (float)(i % 4) * 0.35f, 0.2f + (float)(i / 4) * 0.35f, 0.0f, 0.2f, 0, 0, 1.0f) >= 0) cheios++;
    int recusa = Fisica_Criar(FISICA_ESFERA, 0, 1, 0, 0.2f, 0, 0, 1.0f) < 0 && Fisica_Criar(9, 0, 0, 0, 1, 1, 1, 1) < 0
                 && Fisica_Criar(FISICA_CAIXA, 0, 0, 0, 1, 0, 1, 1) < 0 && Fisica_Criar(FISICA_ESFERA, 0, 0, 0, 1, 0, 0, 0) < 0;
    if (ok && (cheios != FISICA_MAX || !recusa)) { ok = 0; snprintf(erro, sizeof erro, "limite: %d criados, recusa %d", cheios, recusa); }

    /* 6) o custo: os 32 corpos empilhados em 4 colunas, todos acordados e se tocando, num passo */
    for (int i = 0; i < FISICA_MAX; i++) Fisica_Colocar(i, (float)(i % 4) * 0.39f, 0.2f + (float)(i / 4) * 0.39f, 0.0f);
    Fisica_Passo(&parede, 1);
    unsigned ticks = Fisica_Ticks();
    int us = (int)(((unsigned long long)ticks * 1000ull) / 294912ull); /* 294.912 cpu_ticks por ms */
    int pico_bytes;
    Fisica_Bytes(&pico_bytes);

    /* 7) a memória: depois de fechar tudo, o ODE não fica com nada */
    Fechar();
    int sobra = s_bytes;
    if (ok && sobra != 0) { ok = 0; snprintf(erro, sizeof erro, "memoria: sobraram %d bytes", sobra); }
    s_sem_terreno = 0;

    if (ok)
        snprintf(msg, max, "queda dorme y %.3f (%d passos); parede x max %.3f; tombo de pe %.3f y %.3f; atrito %.3f m (conta %.3f); "
                 "32 corpos num passo %d us; memoria pico %d bytes, sobra %d",
                 (double)y1, q1, (double)xmax, (double)reto, (double)y3, (double)freio, (double)conta, us, pico_bytes, sobra);
    else snprintf(msg, max, "%s", erro);
    return ok;
}
