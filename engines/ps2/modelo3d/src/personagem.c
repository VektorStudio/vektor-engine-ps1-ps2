#include "personagem.h"
#include "boca.h"
#include "ik.h"

#include <malloc.h>
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "jogador.h"
#include "personagem_ia.h"
#include "pose_ao_vivo.h"
#include "filme3d.h"

/* P28: o root motion do clipe por cima (Personagem_RaizPedido) */
static int s_raiz_clipe = -1, s_raiz_novo, s_raiz_tem;
static float s_raiz_ini[2], s_raiz_andou[2], s_raiz_pedido[2];

/* Fisica secundaria em tempo real (cabelo / busto): mola amortecida de 2a ordem, zero malloc */
typedef struct {
    int osso, tipo;
    float k, c, ganho;
    float off[3], vel[3];
} FisSecOsso;
static FisSecOsso s_fis_oss[PERS_FIS_MAX];
static int s_fis_n, s_fis_ligada;
static float s_fis_ult_vel[3], s_fis_ult_yaw, s_fis_ult_t;
static int s_fis_init;

void Personagem_FisicaSecundariaLimpar(void)
{
    s_fis_n = 0;
    s_fis_init = 0;
}

void Personagem_FisicaSecundariaLigar(int ligar)
{
    s_fis_ligada = ligar ? 1 : 0;
    if (!s_fis_ligada) {
        for (int i = 0; i < s_fis_n; i++) {
            s_fis_oss[i].off[0] = s_fis_oss[i].off[1] = s_fis_oss[i].off[2] = 0.0f;
            s_fis_oss[i].vel[0] = s_fis_oss[i].vel[1] = s_fis_oss[i].vel[2] = 0.0f;
        }
        s_fis_init = 0;
    }
}

int Personagem_FisicaSecundariaAtiva(void) { return s_fis_ligada; }

void Personagem_FisicaSecundariaOsso(int osso, float rigidez, float amortece, float ganho, int tipo)
{
    if (osso < 0 || osso >= PERS_MAX_OSSOS || s_fis_n >= PERS_FIS_MAX) return;
    FisSecOsso *f = &s_fis_oss[s_fis_n++];
    memset(f, 0, sizeof *f);
    f->osso = osso;
    f->tipo = tipo ? 1 : 0;
    f->k = rigidez > 1.0f ? rigidez : 28.0f;
    f->c = amortece > 0.2f ? amortece : 5.5f;
    f->ganho = ganho > 0.0f ? ganho : 1.0f;
}

static void AplicarFisicaSecundaria(const Personagem *p, float (*oss)[12], int nb)
{
    if (!s_fis_ligada || s_fis_n <= 0 || nb <= 0) return;
    float vx = p->vel_s, vz = p->vel_f;
    float vy = p->no_ar ? -0.9f : 0.0f;
    float dt = p->tempo - s_fis_ult_t;
    if (!s_fis_init || dt <= 0.0f || dt > 0.25f) {
        dt = 1.0f / 30.0f;
        s_fis_ult_vel[0] = vx;
        s_fis_ult_vel[1] = vy;
        s_fis_ult_vel[2] = vz;
        s_fis_ult_yaw = p->yaw;
        s_fis_init = 1;
    }
    if (dt > 0.05f) dt = 0.05f;
    float ax = (vx - s_fis_ult_vel[0]) / dt;
    float ay = (vy - s_fis_ult_vel[1]) / dt;
    float az = (vz - s_fis_ult_vel[2]) / dt;
    float dyaw = p->yaw - s_fis_ult_yaw;
    while (dyaw > 3.1415926f) dyaw -= 6.2831853f;
    while (dyaw < -3.1415926f) dyaw += 6.2831853f;
    float wyaw = dyaw / dt;
    s_fis_ult_vel[0] = vx;
    s_fis_ult_vel[1] = vy;
    s_fis_ult_vel[2] = vz;
    s_fis_ult_yaw = p->yaw;
    s_fis_ult_t = p->tempo;

    float vmag = sqrtf(vx * vx + vz * vz);
    float wind_x = sinf(p->tempo * 1.9f) * 0.011f + sinf(p->tempo * 4.3f) * 0.004f;
    float wind_z = cosf(p->tempo * 1.4f) * 0.009f;
    float stride_y = vmag > 0.25f ? sinf(p->fase * 2.0f) * (vmag > 3.2f ? 0.020f : 0.008f) : sinf(p->tempo * 2.1f) * 0.002f;
    float stride_x = vmag > 0.25f ? cosf(p->fase) * (vmag > 3.2f ? 0.010f : 0.004f) : 0.0f;

    for (int i = 0; i < s_fis_n; i++) {
        FisSecOsso *f = &s_fis_oss[i];
        if (f->osso < 0 || f->osso >= nb) continue;
        float tx, ty, tz, lim;
        if (f->tipo == 0) {
            /* Cabelo: brisa leve parada + arrasto ao andar/correr + giro da cabeca */
            tx = (wind_x - ax * 0.0028f + wyaw * 0.009f + stride_x * 0.5f) * f->ganho;
            ty = (stride_y * 0.35f - ay * 0.0018f) * f->ganho;
            tz = (wind_z - vz * 0.0065f - az * 0.0026f) * f->ganho;
            lim = 0.055f;
        } else {
            /* Busto: inercia vertical e lateral suave ligada a passada e respiracao */
            tx = (-ax * 0.0012f + wyaw * 0.0025f + stride_x * 0.45f) * f->ganho;
            ty = (stride_y * 0.90f - ay * 0.0020f) * f->ganho;
            tz = (-az * 0.0014f) * f->ganho;
            lim = 0.024f;
        }
        float f_x = (tx - f->off[0]) * f->k - f->vel[0] * f->c;
        float f_y = (ty - f->off[1]) * f->k - f->vel[1] * f->c;
        float f_z = (tz - f->off[2]) * f->k - f->vel[2] * f->c;
        f->vel[0] += f_x * dt;
        f->vel[1] += f_y * dt;
        f->vel[2] += f_z * dt;
        f->off[0] += f->vel[0] * dt;
        f->off[1] += f->vel[1] * dt;
        f->off[2] += f->vel[2] * dt;
        for (int e = 0; e < 3; e++) {
            if (f->off[e] > lim) { f->off[e] = lim; f->vel[e] *= -0.2f; }
            if (f->off[e] < -lim) { f->off[e] = -lim; f->vel[e] *= -0.2f; }
        }
        float *m = oss[f->osso];
        m[3] += f->off[0];
        m[7] += f->off[1];
        m[11] += f->off[2];
    }
}

/* as partes: tamanho (largura, altura, profundidade), o pivô no corpo e o centro da caixa em relação ao pivô */
typedef struct {
    float l, a, p;
    float px, py, pz;
    float cx, cy, cz;
    float r, g, b;
} Parte;

/* 0 perna esquerda, 1 perna direita, 2 tronco, 3 braço esquerdo, 4 braço direito, 5 cabeça (somam 1,70 m) */
static const Parte PARTES[PERS_PARTES] = {
    { 0.14f, 0.80f, 0.16f, -0.10f, 0.80f, 0.0f, 0.0f, -0.40f, 0.0f, 0.20f, 0.28f, 0.55f },
    { 0.14f, 0.80f, 0.16f, 0.10f, 0.80f, 0.0f, 0.0f, -0.40f, 0.0f, 0.20f, 0.28f, 0.55f },
    { 0.38f, 0.62f, 0.22f, 0.0f, 0.80f, 0.0f, 0.0f, 0.31f, 0.0f, 0.95f, 0.52f, 0.15f },
    { 0.10f, 0.62f, 0.12f, -0.25f, 1.38f, 0.0f, 0.0f, -0.29f, 0.0f, 0.95f, 0.52f, 0.15f },
    { 0.10f, 0.62f, 0.12f, 0.25f, 1.38f, 0.0f, 0.0f, -0.29f, 0.0f, 0.95f, 0.52f, 0.15f },
    { 0.26f, 0.26f, 0.26f, 0.0f, 1.43f, 0.0f, 0.0f, 0.135f, 0.0f, 0.93f, 0.76f, 0.62f },
};

/* as 6 faces da caixa (índices dos cantos: bit 0 = x, bit 1 = y, bit 2 = z), 2 triângulos cada, por fora no sentido
 * anti-horário */
static const unsigned char FACES[6][4] = {
    { 4, 5, 7, 6 }, { 1, 0, 2, 3 }, { 0, 4, 6, 2 }, { 5, 1, 3, 7 }, { 6, 7, 3, 2 }, { 0, 1, 5, 4 },
};

void Personagem_Iniciar(Personagem *p)
{
    p->fase = 0.0f;
    p->tempo = 0.0f;
    p->yaw = 3.14159265f; /* olhando para -Z, como a câmera do começo */
    p->balanco = 0.0f;
    p->no_ar = 0;
    p->tempo_ar = 0.0f;
    p->clipe = -1;
    for (int e = 0; e < 3; e++) p->base[e] = p->alvo[e] = 0.0f;
    p->olhando = 0;
    p->olhar_yaw = p->olhar_pitch = 0.0f;
    p->pe_subiu[0] = p->pe_subiu[1] = 0.0f;
    p->pelve = 0.0f;
    p->vel_f = p->vel_s = p->inclina = 0.0f;
    for (int k = 0; k < PERS_MISTURA; k++) p->peso[k] = k == PERS_PARADO ? 1.0f : 0.0f;
    p->mira = 0;
    p->mira_yaw = 0.0f;
}

/* chega perto do alvo k por quadro; perto o bastante, fica nele (volta a 0 exato) */
static float Aproxima(float v, float alvo, float k)
{
    v += (alvo - v) * k;
    return fabsf(alvo - v) < 1e-4f ? alvo : v;
}

static void Personagem_Pesos(float f, float s, float andar, float correr, int tem_correr, int tem_esq, int tem_dir, float w[PERS_MISTURA])
{
    for (int k = 0; k < PERS_MISTURA; k++) w[k] = 0.0f;
    float af = fabsf(f), as = fabsf(s), m = af > as ? af : as;
    if (m <= 0.0f || andar <= 0.0f) {
        w[PERS_PARADO] = 1.0f;
        return;
    }
    /* a velocidade de andar (ou de correr) a menos de 1 mm/s é ela (o passo do quadro dividido pelo tempo do quadro não
     * dá o valor exato no float) */
    if (fabsf(m - andar) < 1e-3f) m = andar;
    if (fabsf(m - correr) < 1e-3f) m = correr;
    int lado = s > 0.0f ? tem_dir : (s < 0.0f && tem_esq);
    float a = lado ? as / (af + as) : 0.0f;
    int sc = s > 0.0f ? PERS_LADO_DIR : PERS_LADO_ESQ;
    if (m <= andar) {
        float t = m / andar;
        w[PERS_ANDAR] = t * (1.0f - a);
        if (lado) w[sc] = t * a;
    } else {
        float u = correr > andar ? (m - andar) / (correr - andar) : 1.0f;
        if (u > 1.0f) u = 1.0f;
        if (lado) w[sc] = a;
        w[PERS_ANDAR] = (1.0f - a) * (1.0f - u);
        w[tem_correr ? PERS_CORRER : PERS_ANDAR] += (1.0f - a) * u;
    }
    w[PERS_PARADO] = 1.0f - w[PERS_ANDAR] - w[PERS_CORRER] - w[PERS_LADO_ESQ] - w[PERS_LADO_DIR];
    if (w[PERS_PARADO] < 1e-6f) w[PERS_PARADO] = 0.0f; /* o arredondamento do float */
}

static float Personagem_InclinaAlvo(float v, float giro)
{
    float t = v * giro / 9.8f;
    return t > PERS_INCLINA_MAX ? PERS_INCLINA_MAX : t < -PERS_INCLINA_MAX ? -PERS_INCLINA_MAX : t;
}

void Personagem_Passo(Personagem *p, float dx, float dz, int no_ar)
{
    float d = sqrtf(dx * dx + dz * dz), yaw_antes = p->yaw;
    p->tempo += JOG_DT;
    p->tempo_ar = no_ar ? p->tempo_ar + JOG_DT : 0.0f;
    p->no_ar = no_ar;
    /* a fase anda com a distância: um passo inteiro (2 pi) a cada 1,1 m */
    p->fase += d * (6.2831853f / 1.1f);
    if (p->fase > 6.2831853f) p->fase -= 6.2831853f;
    float alvo = d > 0.001f ? 1.0f : 0.0f;
    p->balanco += (alvo - p->balanco) * 0.2f;
    if ((d > 0.001f && s_raiz_clipe < 0) || p->mira) { /* (P28: andando pelo root motion, o corpo não vira) */
        /* vira o corpo para a direção do movimento pelo caminho mais curto; com a mira (DT-193), para a mira, andando ou
         * parado: o corpo fica travado nela e o passo vira de lado (a mistura dos lados) ou de costas */
        float y = p->mira ? p->mira_yaw : atan2f(dx, dz), dif = y - p->yaw;
        while (dif > 3.14159265f) dif -= 6.2831853f;
        while (dif < -3.14159265f) dif += 6.2831853f;
        p->yaw += dif * 0.25f;
    }
    /* a mistura e a inclinação (item 52d): a velocidade no espaço do corpo (a frente é (sen yaw, cos yaw), a direita
     * (-cos yaw, sen yaw)) e o giro do corpo neste quadro, suavizados */
    float sy = sinf(p->yaw), cy = cosf(p->yaw);
    p->vel_f = Aproxima(p->vel_f, (dx * sy + dz * cy) / JOG_DT, 0.2f);
    p->vel_s = Aproxima(p->vel_s, (-dx * cy + dz * sy) / JOG_DT, 0.2f);
    float giro = p->yaw - yaw_antes;
    while (giro > 3.14159265f) giro -= 6.2831853f;
    while (giro < -3.14159265f) giro += 6.2831853f;
    p->inclina = Aproxima(p->inclina, no_ar ? 0.0f : Personagem_InclinaAlvo(d / JOG_DT, giro / JOG_DT), 0.15f);
}

float Personagem_AnguloPerna(const Personagem *p)
{
    if (p->no_ar) return 0.45f;
    return sinf(p->fase) * 0.55f * p->balanco;
}

/* o ângulo (em volta do X do corpo) de cada parte agora */
static float Angulo(const Personagem *p, int i)
{
    float s = sinf(p->fase) * p->balanco;
    if (p->no_ar) {
        static const float pulo[PERS_PARTES] = { 0.45f, -0.25f, 0.0f, -2.4f, -2.4f, 0.0f };
        return pulo[i];
    }
    switch (i) {
    case 0: return s * 0.55f;
    case 1: return -s * 0.55f;
    case 3: return -s * 0.45f;
    case 4: return s * 0.45f;
    default: return 0.0f;
    }
}

void Personagem_PoseBoneco(const Personagem *p, VECTOR *pos)
{
    float cy = cosf(p->yaw), sy = sinf(p->yaw);
    /* a inclinação nas curvas (item 52d): o corpo gira em volta da frente (o Z do corpo), a partir dos pés */
    float ci = cosf(p->inclina), si = sinf(p->inclina);
    /* a respiração: o tronco, os braços e a cabeça sobem 1 cm (só parado) */
    float sobe = 0.01f * sinf(p->tempo * 2.2f) * (1.0f - p->balanco) * (p->no_ar ? 0.0f : 1.0f);
    int v = 0;
    for (int i = 0; i < PERS_PARTES; i++) {
        const Parte *q = &PARTES[i];
        float ang = Angulo(p, i), ca = cosf(ang), sa = sinf(ang);
        float cantos[8][3];
        for (int c = 0; c < 8; c++) {
            /* o canto em volta do pivô, girado em X (para frente/trás) */
            float x = q->cx + ((c & 1) ? q->l : -q->l) * 0.5f;
            float y = q->cy + ((c & 2) ? q->a : -q->a) * 0.5f;
            float z = q->cz + ((c & 4) ? q->p : -q->p) * 0.5f;
            float y2 = y * ca - z * sa, z2 = y * sa + z * ca;
            /* no corpo e depois virado pelo yaw em volta do Y */
            float bx0 = q->px + x, by0 = q->py + y2 + (i >= 2 ? sobe : 0.0f), bz = q->pz + z2;
            float bx = bx0 * ci + by0 * si, by = -bx0 * si + by0 * ci; /* + = o alto para o +X (a esquerda) */
            cantos[c][0] = bx * cy + bz * sy;
            cantos[c][1] = by;
            cantos[c][2] = -bx * sy + bz * cy;
        }
        for (int f = 0; f < 6; f++) {
            static const unsigned char tri[6] = { 0, 1, 2, 0, 2, 3 };
            for (int k = 0; k < 6; k++, v++) {
                const float *c = cantos[FACES[f][tri[k]]];
                pos[v][0] = c[0];
                pos[v][1] = c[1];
                pos[v][2] = c[2];
                pos[v][3] = 1.0f;
            }
        }
    }
}

static void CoresBoneco(VECTOR *cor)
{
    int v = 0;
    for (int i = 0; i < PERS_PARTES; i++) {
        const Parte *q = &PARTES[i];
        for (int f = 0; f < 6; f++) {
            /* cada face um pouco diferente (a de cima mais clara, a de baixo mais escura): dá volume sem luz */
            static const float luz[6] = { 1.0f, 0.70f, 0.82f, 0.88f, 1.10f, 0.55f };
            for (int k = 0; k < 6; k++, v++) {
                float s = luz[f] > 1.0f ? 1.0f : luz[f];
                cor[v][0] = q->r * s;
                cor[v][1] = q->g * s;
                cor[v][2] = q->b * s;
                cor[v][3] = 1.0f;
            }
        }
    }
}

/* ------------------------------------------------------------------ o personagem importado (personagem_ia.c) */

int Personagem_Importado(void)
{
    return g_PersIa.verts > 0 && g_PersIa.verts <= PERS_MAX_VERTS && g_PersIa.clipes_n > 0 && g_PersIa.ossos <= PERS_MAX_OSSOS;
}

int Personagem_Verts(void) { return Personagem_Importado() ? g_PersIa.verts : PERS_VERTS; }

const unsigned char *Personagem_Textura(int *lado, const unsigned int **clut)
{
    if (!Personagem_Importado() || g_PersIa.tex_lado <= 0) return 0;
    *lado = g_PersIa.tex_lado;
    *clut = g_PersIa.clut;
    return g_PersIa.tex;
}

void Personagem_Cores(VECTOR *cor, VECTOR *st)
{
    if (!Personagem_Importado()) {
        CoresBoneco(cor);
        return;
    }
    for (int i = 0; i < g_PersIa.verts; i++) {
        for (int k = 0; k < 3; k++) cor[i][k] = g_PersIa.cor[i * 3 + k];
        cor[i][3] = 1.0f;
        if (st) {
            st[i][0] = g_PersIa.tex_lado > 0 ? g_PersIa.st[i * 2] : 0.0f;
            st[i][1] = g_PersIa.tex_lado > 0 ? g_PersIa.st[i * 2 + 1] : 0.0f;
            st[i][2] = 0.0f;
            st[i][3] = 1.0f;
        }
    }
}

/* as matrizes dos ossos num tempo do clipe (em quadros), entre os dois quadros vizinhos (estáticas: nada de malloc) */
static float s_ossos[PERS_MAX_OSSOS][12] __attribute__((aligned(16)));
/* DT-142: a pose ao vivo foi posta no último Personagem_Animar, e a caixa dos ossos dela */
static int s_vivo;
static float s_vivo_mn[3], s_vivo_mx[3];

/* o ponto q (no espaço de ligação) levado pela matriz m do osso */
static void PorMatrizOsso(const float *m, const float *q, float *o)
{
    for (int r = 0; r < 3; r++) o[r] = m[r * 4] * q[0] + m[r * 4 + 1] * q[1] + m[r * 4 + 2] * q[2] + m[r * 4 + 3];
}

static void Matrizes(int c, float quadro)
{
    const PersIaClipe *cl = &g_PersIa.clipes[c];
    int n = cl->quadros;
    if (n <= 1) quadro = 0.0f;
    else if (cl->laco) {
        quadro = fmodf(quadro, (float)n);
        if (quadro < 0.0f) quadro += (float)n;
    } else if (quadro > (float)(n - 1)) quadro = (float)(n - 1);
    if (quadro < 0.0f) quadro = 0.0f;
    /* FR7 (21/11/2026, a revisão dos agy): um clipe com 0 quadros e laço dividiria por zero aqui */
    int f0 = (int)quadro, f1 = cl->laco && n > 0 ? (f0 + 1) % n : (f0 + 1 < n ? f0 + 1 : f0);
    float a = quadro - (float)f0;
    const float *m0 = g_PersIa.mat + (cl->inicio + f0 * g_PersIa.ossos) * 12, *m1 = g_PersIa.mat + (cl->inicio + f1 * g_PersIa.ossos) * 12;
    for (int o = 0; o < g_PersIa.ossos; o++)
        for (int k = 0; k < 12; k++) s_ossos[o][k] = m0[o * 12 + k] + (m1[o * 12 + k] - m0[o * 12 + k]) * a;
}

/* ------------------------------------------------------------------ o IK dos pés e o "olhar para" */

float (*g_PersChao)(float x, float z, float ymax);
/* os ossos que andam com cada osso do IK (ele e os filhos): a coxa e a canela de cada perna, e a cabeça */
static unsigned char s_com[5][PERS_MAX_OSSOS];
static float s_pe_altura[2]; /* o tornozelo acima do chão na pose parada (o pé no chão) */
static int s_ik_pronto, s_ik_tentou;

static int Desce(int b, int de)
{
    for (int k = 0; b >= 0 && k < PERS_MAX_OSSOS; k++, b = g_PersIa.pai[b])
        if (b == de) return 1;
    return 0;
}

/* a junta j (no espaço de ligação do osso b) no espaço do jogo, pela matriz do quadro */
static void Ponto(int b, const float *j, float *o)
{
    const float *m = s_ossos[b];
    for (int e = 0; e < 3; e++) o[e] = m[e * 4] * j[0] + m[e * 4 + 1] * j[1] + m[e * 4 + 2] * j[2] + m[e * 4 + 3];
}

int Personagem_TemIK(int *cabeca)
{
    *cabeca = Personagem_Importado() && g_PersIa.cabeca >= 0 && g_PersIa.cabeca < g_PersIa.ossos;
    if (!Personagem_Importado()) return 0;
    for (int k = 0; k < 6; k++)
        if (g_PersIa.pernas[k] < 0 || g_PersIa.pernas[k] >= g_PersIa.ossos) return 0;
    return 1;
}

static void Matrizes(int c, float quadro);

/* uma vez: quem anda com quem e a altura do tornozelo na pose parada */
static void PrepararIK(void)
{
    s_ik_tentou = 1;
    int cab;
    int pernas = Personagem_TemIK(&cab);
    for (int b = 0; b < g_PersIa.ossos; b++) {
        for (int l = 0; l < 2; l++) {
            s_com[l * 2][b] = pernas && Desce(b, g_PersIa.pernas[l * 3]);
            s_com[l * 2 + 1][b] = pernas && Desce(b, g_PersIa.pernas[l * 3 + 1]);
        }
        s_com[4][b] = cab && Desce(b, g_PersIa.cabeca);
    }
    if (pernas) {
        Matrizes(g_PersIa.parado >= 0 ? g_PersIa.parado : 0, 0.0f);
        for (int l = 0; l < 2; l++) {
            float a[3];
            Ponto(g_PersIa.pernas[l * 3 + 2], g_PersIa.pe_ponto + l * 3, a);
            s_pe_altura[l] = a[1];
        }
    }
    s_ik_pronto = pernas || cab;
}

static void GirarGrupo(int g, const float *r, const float *p)
{
    for (int b = 0; b < g_PersIa.ossos; b++)
        if (s_com[g][b]) Ik_Girar(s_ossos[b], r, p);
}

/* depois das matrizes do quadro: os pés que ficariam dentro do chão sobem (o joelho dobra) e a cabeça gira para o alvo */
static void AplicarIK(Personagem *p)
{
    int cab;
    int pernas = Personagem_TemIK(&cab);
    float cy = cosf(p->yaw), sy = sinf(p->yaw);
    /* F31: o chão embaixo de cada tornozelo (no mundo: o giro do corpo e os pés do jogador) e o alvo dele: o chão acima
     * sobe o pé (o de sempre); o chão abaixo (até PERS_PELVE_MAX; mais longe é o ar: o pulo, a beira) desce a pelve metade
     * do pé mais baixo e o resto é a perna esticando, com a altura que a animação dá ao pé guardada */
    float alvo[2] = { 0.0f, 0.0f }, baixo = 0.0f;
    int tem[2] = { 0, 0 };
    for (int l = 0; l < 2 && pernas && g_PersChao; l++) {
        float a[3];
        Ponto(g_PersIa.pernas[l * 3 + 2], g_PersIa.pe_ponto + l * 3, a);
        float wx = p->base[0] + a[0] * cy + a[2] * sy, wz = p->base[2] - a[0] * sy + a[2] * cy;
        float chao = g_PersChao(wx, wz, p->base[1] + a[1] + 0.4f) - p->base[1];
        tem[l] = chao >= -PERS_PELVE_MAX;
        if (!tem[l]) continue;
        float sobe = chao + s_pe_altura[l], segue = a[1] + (chao < 0.0f ? chao : 0.0f);
        alvo[l] = sobe > segue ? sobe : segue;
        if (chao < baixo) baixo = chao;
    }
    p->pelve = 0.5f * baixo;
    if (p->pelve < 0.0f)
        for (int b = 0; b < g_PersIa.ossos; b++) s_ossos[b][7] += p->pelve;
    for (int l = 0; l < 2 && pernas && g_PersChao; l++) {
        p->pe_subiu[l] = 0.0f;
        if (!tem[l]) continue;
        float h[3], k[3], a[3];
        Ponto(g_PersIa.pernas[l * 3], g_PersIa.junta + g_PersIa.pernas[l * 3] * 3, h);
        Ponto(g_PersIa.pernas[l * 3 + 1], g_PersIa.junta + g_PersIa.pernas[l * 3 + 1] * 3, k);
        Ponto(g_PersIa.pernas[l * 3 + 2], g_PersIa.pe_ponto + l * 3, a);
        float alvo_y = alvo[l];
        if (fabsf(alvo_y - a[1]) <= 0.005f) continue; /* o pé já está no alvo */
        const float t[3] = { a[0], alvo_y, a[2] };
        float r1[9], r2[9], kn[3];
        Ik_DoisOssos(h, k, a, t, r1, r2, kn);
        GirarGrupo(l * 2, r1, h);
        GirarGrupo(l * 2 + 1, r2, kn);
        p->pe_subiu[l] = alvo_y - a[1];
    }
    if (cab) {
        /* o alvo no espaço do personagem (sem o giro do corpo), a partir da junta da cabeça */
        float e[3], dir[3] = { 0, 0, 1 };
        Ponto(g_PersIa.cabeca, g_PersIa.junta + g_PersIa.cabeca * 3, e);
        if (p->olhando) {
            float dx = p->alvo[0] - p->base[0], dz = p->alvo[2] - p->base[2];
            dir[0] = dx * cy - dz * sy - e[0];
            dir[1] = p->alvo[1] - p->base[1] - e[1];
            dir[2] = dx * sy + dz * cy - e[2];
        }
        float r[9];
        Ik_Olhar(dir, p->olhando, 1.0471976f, 0.15f, &p->olhar_yaw, &p->olhar_pitch, r);
        GirarGrupo(4, r, e);
    }
}

static float s_chao_teste;
static int s_chao_degrau; /* F31: o lado x < 0 do mundo 20 cm abaixo */
static float ChaoTeste(float x, float z, float ymax)
{
    (void)z;
    (void)ymax;
    return s_chao_teste - (s_chao_degrau && x < 0.0f ? 0.2f : 0.0f);
}

static float Dist(const float *a, const float *b)
{
    return sqrtf((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]) + (a[2] - b[2]) * (a[2] - b[2]));
}

int Personagem_TesteIK(char *msg, int max)
{
    int cab = 0;
    if (!Personagem_TemIK(&cab)) {
        snprintf(msg, (size_t)max, "o personagem nao tem 2 pernas reconhecidas (o Studio acha a coxa e a canela pelos nomes dos ossos)");
        return 2;
    }
    float (*antes)(float, float, float) = g_PersChao;
    g_PersChao = ChaoTeste;
    Personagem p;
    Personagem_Iniciar(&p); /* os pés na origem do mundo, o corpo olhando para -Z */
    /* sem chão para subir (bem abaixo): a pose da animação; depois o chão 15 cm acima dos pés */
    float h0[2][3], k0[2][3], a0[2][3], h1[2][3], k1[2][3], a1[2][3];
    s_chao_teste = -10.0f;
    Personagem_Animar(&p);
    for (int l = 0; l < 2; l++) {
        Ponto(g_PersIa.pernas[l * 3], g_PersIa.junta + g_PersIa.pernas[l * 3] * 3, h0[l]);
        Ponto(g_PersIa.pernas[l * 3 + 1], g_PersIa.junta + g_PersIa.pernas[l * 3 + 1] * 3, k0[l]);
        Ponto(g_PersIa.pernas[l * 3 + 2], g_PersIa.pe_ponto + l * 3, a0[l]);
    }
    s_chao_teste = 0.15f;
    Personagem_Animar(&p);
    float pior_alvo = 0.0f, pior_osso = 0.0f;
    for (int l = 0; l < 2; l++) {
        Ponto(g_PersIa.pernas[l * 3], g_PersIa.junta + g_PersIa.pernas[l * 3] * 3, h1[l]);
        Ponto(g_PersIa.pernas[l * 3 + 1], g_PersIa.junta + g_PersIa.pernas[l * 3 + 1] * 3, k1[l]);
        Ponto(g_PersIa.pernas[l * 3 + 2], g_PersIa.pe_ponto + l * 3, a1[l]);
        float alvo = 0.15f + s_pe_altura[l];
        float d = fabsf(a1[l][1] - (alvo > a0[l][1] ? alvo : a0[l][1]));
        if (d > pior_alvo) pior_alvo = d;
        float o = fabsf(Dist(h1[l], k1[l]) - Dist(h0[l], k0[l])) + fabsf(Dist(k1[l], a1[l]) - Dist(k0[l], a0[l]));
        if (o > pior_osso) pior_osso = o;
    }
    /* F31: o chão em degrau entre os pés (o lado x < 0 do mundo 20 cm abaixo): a pelve desce 10 cm (os quadris juntos),
     * o pé de cima fica no alvo de antes e o de baixo desce pelo menos os 10 cm da pelve; as pernas com o comprimento */
    s_chao_teste = 0.0f;
    s_chao_degrau = 1;
    Personagem_Animar(&p);
    s_chao_degrau = 0;
    float pelve = p.pelve, pior_quadril = 0.0f, pior_cima = 0.0f, desceu_baixo = 0.0f;
    float cy = cosf(p.yaw), sy = sinf(p.yaw);
    int baixos = 0;
    for (int l = 0; l < 2; l++) {
        float h2[3], k2[3], a2[3];
        Ponto(g_PersIa.pernas[l * 3], g_PersIa.junta + g_PersIa.pernas[l * 3] * 3, h2);
        Ponto(g_PersIa.pernas[l * 3 + 1], g_PersIa.junta + g_PersIa.pernas[l * 3 + 1] * 3, k2);
        Ponto(g_PersIa.pernas[l * 3 + 2], g_PersIa.pe_ponto + l * 3, a2);
        float q = fabsf(h2[1] - (h0[l][1] - 0.1f));
        if (q > pior_quadril) pior_quadril = q;
        float o = fabsf(Dist(h2, k2) - Dist(h0[l], k0[l])) + fabsf(Dist(k2, a2) - Dist(k0[l], a0[l]));
        if (o > pior_osso) pior_osso = o;
        if (p.base[0] + a0[l][0] * cy + a0[l][2] * sy < 0.0f) {
            baixos++;
            desceu_baixo = a0[l][1] - a2[1];
        } else {
            float alvo = s_pe_altura[l] > a0[l][1] ? s_pe_altura[l] : a0[l][1];
            pior_cima = fabsf(a2[1] - alvo);
        }
    }
    /* o olhar: um alvo bem à direita (+X) por 30 quadros: o +Z da cabeça vira para +X */
    float virou = 0.0f;
    if (cab) {
        s_chao_teste = -10.0f;
        p.olhando = 1;
        p.alvo[0] = 5.0f;
        p.alvo[1] = 1.5f;
        p.alvo[2] = 0.5f;
        for (int q = 0; q < 30; q++) Personagem_Animar(&p);
        virou = p.olhar_yaw * 57.29578f;
    }
    g_PersChao = antes;
    snprintf(msg, (size_t)max, "chao 15 cm acima: os 2 tornozelos a %.4f m do alvo, as coxas e canelas a %.4f m do comprimento; a cabeca virou %.1f graus para o alvo%s; "
             "o degrau de 20 cm entre os pes: a pelve %.3f m (os quadris a %.4f m), o pe de cima a %.4f m do alvo, o de baixo desceu %.3f m (%d pe no lado baixo)",
             (double)pior_alvo, (double)pior_osso, (double)virou, cab ? "" : " (sem cabeca)", (double)pelve, (double)pior_quadril, (double)pior_cima,
             (double)desceu_baixo, baixos);
    return pior_alvo < 0.01f && pior_osso < 0.001f && (!cab || fabsf(virou) > 30.0f) /* o sinal é o lado do alvo */
           && fabsf(pelve + 0.1f) < 1e-4f && pior_quadril < 1e-3f && pior_cima < 0.01f && baixos == 1 && desceu_baixo > 0.099f;
}

/* ------------------------------------------------------------------ o morph (DT-102) */

static float s_morph[PERS_MAX_MORPHS];
static float s_camada[PERS_MAX_MORPHS]; /* N22: o piscar e a expressão (rosto.c); vale o maior com o do jogo */
static int s_at_n, s_at_idx[2], s_morph_versao;
static float s_at_peso[2];

/* o peso que vale do alvo k: o do jogo ou o da camada, o de maior |peso| */
static float PesoEfetivo(int k) { return fabsf(s_camada[k]) > fabsf(s_morph[k]) ? s_camada[k] : s_morph[k]; }

int Personagem_Morphs(void) { return Personagem_Importado() && g_PersIa.morph_delta ? g_PersIa.morphs_n : 0; }

const char *Personagem_MorphNome(int i) { return i >= 0 && i < Personagem_Morphs() ? g_PersIa.morph_nomes[i] : 0; }

int Personagem_MorphIndice(const char *nome)
{
    for (int i = 0; nome && i < Personagem_Morphs(); i++)
        if (strncmp(g_PersIa.morph_nomes[i], nome, 32) == 0) return i;
    return -1;
}

/* os 2 ativos: os de maior |peso| diferente de 0. A versão só muda quando muda QUAIS são (o mundo refaz os deltas
 * intercalados); só o peso mudando (o lip-sync a cada quadro) vai no cabeçalho do lote, sem refazer nada */
static void EscolherAtivos(void)
{
    int antes_n = s_at_n, antes[2] = { s_at_idx[0], s_at_idx[1] };
    s_at_n = 0;
    for (int k = 0; k < Personagem_Morphs(); k++) {
        float pk = PesoEfetivo(k);
        if (pk == 0.0f) continue;
        float a = fabsf(pk);
        if (s_at_n < 2) {
            s_at_idx[s_at_n] = k;
            s_at_peso[s_at_n++] = pk;
        } else {
            int menor = fabsf(s_at_peso[0]) <= fabsf(s_at_peso[1]) ? 0 : 1;
            if (a > fabsf(s_at_peso[menor])) {
                s_at_idx[menor] = k;
                s_at_peso[menor] = pk;
            }
        }
    }
    if (s_at_n != antes_n || (s_at_n > 0 && s_at_idx[0] != antes[0]) || (s_at_n > 1 && s_at_idx[1] != antes[1])) s_morph_versao++;
}

static float PesoValido(float peso) { return peso > -4.0f && peso < 4.0f ? peso : 0.0f; } /* NaN e exageros viram 0 */

int Personagem_Morph(int i, float peso)
{
    if (i < 0 || i >= Personagem_Morphs()) return 0;
    peso = PesoValido(peso);
    if (s_morph[i] == peso) return 1;
    s_morph[i] = peso;
    EscolherAtivos();
    return 1;
}

int Personagem_MorphPesos(const float *pesos, int n)
{
    int m = Personagem_Morphs();
    if (n > m) n = m;
    for (int i = 0; i < m; i++) s_morph[i] = i < n && pesos ? PesoValido(pesos[i]) : 0.0f;
    EscolherAtivos();
    return n;
}

float Personagem_MorphPeso(int i) { return i >= 0 && i < Personagem_Morphs() ? s_morph[i] : 0.0f; }

void Personagem_MorphCamada(int i, float peso)
{
    if (i < 0 || i >= Personagem_Morphs()) return;
    peso = PesoValido(peso);
    if (s_camada[i] == peso) return;
    s_camada[i] = peso;
    EscolherAtivos();
}

int Personagem_MorphAtivos(int idx[2], float peso[2])
{
    for (int k = 0; k < 2; k++) {
        idx[k] = k < s_at_n ? s_at_idx[k] : -1;
        peso[k] = k < s_at_n ? s_at_peso[k] : 0.0f;
    }
    return Personagem_Morphs() ? s_at_n : 0;
}

int Personagem_MorphVersao(void) { return s_morph_versao; }

void Personagem_MorphDeltas(VECTOR *saida)
{
    int nv = g_PersIa.verts;
    for (int k = 0; k < 2; k++) {
        const float *d = k < s_at_n ? g_PersIa.morph_delta + (size_t)s_at_idx[k] * (size_t)nv * 3 : 0;
        for (int i = 0; i < nv; i++) {
            VECTOR *o = &saida[2 * i + k];
            (*o)[0] = d ? d[i * 3] : 0.0f;
            (*o)[1] = d ? d[i * 3 + 1] : 0.0f;
            (*o)[2] = d ? d[i * 3 + 2] : 0.0f;
            (*o)[3] = 0.0f;
        }
    }
}

/* o vértice i pelos 2 ossos dele (com os 2 alvos de morph ativos somados antes, como a VU1 faz) */
static void Skin(int i, float *o)
{
    float vm[3];
    const float *v = g_PersIa.pos + i * 3;
    if (s_at_n > 0 && Personagem_Morphs()) {
        for (int e = 0; e < 3; e++) vm[e] = v[e];
        for (int k = 0; k < s_at_n; k++) {
            const float *d = g_PersIa.morph_delta + ((size_t)s_at_idx[k] * (size_t)g_PersIa.verts + (size_t)i) * 3;
            for (int e = 0; e < 3; e++) vm[e] += s_at_peso[k] * d[e];
        }
        v = vm;
    }
    o[0] = o[1] = o[2] = 0.0f;
    for (int k = 0; k < 2; k++) {
        int w = g_PersIa.peso[i * 4 + k];
        if (!w) continue;
        const float *m = s_ossos[g_PersIa.osso[i * 4 + k]];
        float f = (float)w * (1.0f / 255.0f);
        o[0] += (m[0] * v[0] + m[1] * v[1] + m[2] * v[2] + m[3]) * f;
        o[1] += (m[4] * v[0] + m[5] * v[1] + m[6] * v[2] + m[7]) * f;
        o[2] += (m[8] * v[0] + m[9] * v[1] + m[10] * v[2] + m[11]) * f;
    }
}

/* o clipe pelo nome (as mesmas chaves do Ps2Personagem.Escolher do Studio, em minúsculas); -1 = não tem */
static int ClipePorNome(const char *const *chaves)
{
    for (int k = 0; chaves[k]; k++)
        for (int c = 0; c < g_PersIa.clipes_n; c++) {
            const char *n = g_PersIa.clipes[c].nome;
            for (int i = 0; n && n[i]; i++) {
                int j = 0;
                while (chaves[k][j] && n[i + j] && (n[i + j] | 32) == chaves[k][j]) j++;
                if (!chaves[k][j]) return c;
            }
        }
    return -1;
}

static int Personagem_NomeIgual(const char *a, const char *b)
{
    if (!a || !b) return 0;
    for (int i = 0; i < 31; i++) {
        int x = (unsigned char)a[i], y = (unsigned char)b[i];
        if (x >= 'A' && x <= 'Z') x |= 32;
        if (y >= 'A' && y <= 'Z') y |= 32;
        if (x != y) return 0;
        if (!x) return 1;
    }
    return 1;
}

/* o clipe escolhido no projeto (DT-193: o g_PersIaMistura, "" = pelo nome, "-" = nenhum): o índice, -1 = nenhum, -2 = pelo nome */
static int ClipeEscolhido(int k)
{
    if (!&g_PersIaMistura || !g_PersIaMistura[k][0]) return -2;
    if (g_PersIaMistura[k][0] == '-' && !g_PersIaMistura[k][1]) return -1;
    for (int c = 0; c < g_PersIa.clipes_n; c++)
        if (Personagem_NomeIgual(g_PersIa.clipes[c].nome, g_PersIaMistura[k])) return c;
    return -2; /* o nome não está neste personagem (outro .glb): pelo nome, como sem a escolha */
}

static void Personagem_ClipesMistura(int cl[PERS_MISTURA])
{
    static const char *const correr[] = { "correr", "corre", "run", 0 }, *const esq[] = { "lado esquerdo", "esquerd", "left", 0 },
                             *const dir[] = { "lado direito", "direit", "right", 0 };
    static const char *const *const chaves[3] = { correr, esq, dir };
    cl[PERS_PARADO] = g_PersIa.parado;
    cl[PERS_ANDAR] = g_PersIa.andar;
    for (int k = 0; k < 3; k++) {
        int e = ClipeEscolhido(k);
        cl[PERS_CORRER + k] = e == -2 ? ClipePorNome(chaves[k]) : e;
    }
    for (int k = 0; k < PERS_MISTURA; k++)
        if (cl[k] >= g_PersIa.clipes_n) cl[k] = -1;
}

/* as matrizes misturadas (item 52d): cada clipe com peso no quadro dele, somadas pelos pesos (a mesma conta linear da
 * interpolação entre dois quadros) */
static float s_soma[PERS_MAX_OSSOS][12] __attribute__((aligned(16)));

static void Misturar(const int *cl, const float *w, const float *quadro)
{
    int n = 0, unico = -1;
    for (int k = 0; k < PERS_MISTURA; k++)
        if (cl[k] >= 0 && w[k] > 0.0f) {
            n++;
            unico = k;
        }
    if (n <= 1) {
        /* um clipe só: a pose de antes, igual */
        Matrizes(unico >= 0 ? cl[unico] : 0, unico >= 0 ? quadro[unico] : 0.0f);
        return;
    }
    memset(s_soma, 0, sizeof(float) * 12 * (size_t)g_PersIa.ossos);
    for (int k = 0; k < PERS_MISTURA; k++) {
        if (cl[k] < 0 || w[k] <= 0.0f) continue;
        Matrizes(cl[k], quadro[k]);
        for (int o = 0; o < g_PersIa.ossos; o++)
            for (int e = 0; e < 12; e++) s_soma[o][e] += s_ossos[o][e] * w[k];
    }
    memcpy(s_ossos, s_soma, sizeof(float) * 12 * (size_t)g_PersIa.ossos);
}

/* DT-313: o clipe por cima do estado (ps2.clipe): qual, desde quando (o p->tempo, em segundos) e se repete */
static int s_por_cima = -1, s_por_cima_laco;
static float s_por_cima_t0;
static int s_por_cima_pedido; /* pedido agora: o tempo de começo é o p->tempo do próximo quadro */

/* P28: a máscara do clipe por cima (PERS_MASCARA_*) e a de cada osso, feita no pedido */
static int s_por_cima_mascara;
static unsigned char s_mascara[PERS_MAX_OSSOS];
static float s_base[PERS_MAX_OSSOS][12] __attribute__((aligned(16))); /* a pose do estado, antes do clipe por cima */

static int Personagem_Mascara(int mascara, unsigned char *m)
{
    int n = g_PersIa.ossos;
    if (n <= 0 || n > PERS_MAX_OSSOS) return 0;
    if (mascara == PERS_MASCARA_TODO) {
        memset(m, 1, (size_t)n);
        return 1;
    }
    int coxa[2] = { g_PersIa.pernas[0], g_PersIa.pernas[3] };
    if (!g_PersIa.pai || coxa[0] < 0 || coxa[1] < 0 || coxa[0] >= n || coxa[1] >= n) return 0;
    /* a perna: o osso que tem uma coxa no caminho até a raiz (a coxa e o que pende dela) ou que fica no caminho de uma
     * coxa até a raiz (o quadril e a raiz) */
    unsigned char perna[PERS_MAX_OSSOS];
    memset(perna, 0, (size_t)n);
    for (int k = 0; k < 2; k++)
        for (int o = coxa[k], g = 0; o >= 0 && o < n && g < n; o = g_PersIa.pai[o], g++) perna[o] = 1;
    for (int o = 0; o < n; o++)
        for (int a = o, g = 0; a >= 0 && a < n && g < n; a = g_PersIa.pai[a], g++)
            if (a == coxa[0] || a == coxa[1]) {
                perna[o] = 1;
                break;
            }
    for (int o = 0; o < n; o++) m[o] = (unsigned char)(mascara == PERS_MASCARA_PERNAS ? perna[o] : !perna[o]);
    return 1;
}

int Personagem_TocarClipeMascara(const char *nome, int laco, int mascara)
{
    if (!nome || !Personagem_Importado()) return 0;
    if (mascara != PERS_MASCARA_TODO && !Personagem_Mascara(mascara, s_mascara)) return 0;
    for (int c = 0; c < g_PersIa.clipes_n; c++)
        if (g_PersIa.clipes[c].nome && Personagem_NomeIgual(g_PersIa.clipes[c].nome, nome)) {
            s_por_cima = c;
            s_por_cima_laco = laco;
            s_por_cima_pedido = 1;
            s_por_cima_mascara = mascara;
            s_raiz_novo = 1; /* P28: o root motion recomeça no 1º quadro dele */
            return 1;
        }
    return 0;
}

static int Personagem_TocarClipe(const char *nome, int laco) { return Personagem_TocarClipeMascara(nome, laco, PERS_MASCARA_TODO); }

/* P28: o quadril (o pai da coxa esquerda que o Studio reconheceu): a raiz do root motion; -1 = não tem */
static int Quadril(void)
{
    int c = g_PersIa.pernas[0];
    if (!g_PersIa.pai || !g_PersIa.junta || c < 0 || c >= g_PersIa.ossos) return -1;
    int h = g_PersIa.pai[c];
    return h >= 0 && h < g_PersIa.ossos ? h : -1;
}

/* a junta do quadril (x e z no espaço do personagem) no quadro dado do clipe c (sem laço; o mesmo quadro do Matrizes),
 * sem mexer na pose */
static int RaizEm(int c, float quadro, float *r)
{
    int h = Quadril();
    if (h < 0 || c < 0 || c >= g_PersIa.clipes_n) return 0;
    const PersIaClipe *cl = &g_PersIa.clipes[c];
    int n = cl->quadros;
    if (n <= 1 || quadro < 0.0f) quadro = 0.0f;
    if (quadro > (float)(n - 1)) quadro = (float)(n - 1);
    int f0 = (int)quadro, f1 = f0 + 1 < n ? f0 + 1 : f0;
    float a = quadro - (float)f0, m[12], o[3];
    const float *m0 = g_PersIa.mat + (cl->inicio + f0 * g_PersIa.ossos + h) * 12, *m1 = g_PersIa.mat + (cl->inicio + f1 * g_PersIa.ossos + h) * 12;
    for (int k = 0; k < 12; k++) m[k] = m0[k] + (m1[k] - m0[k]) * a;
    PorMatrizOsso(m, g_PersIa.junta + h * 3, o);
    r[0] = o[0];
    r[1] = o[2];
    return 1;
}

static int Personagem_ClipeRaiz(int c)
{
    float a[2], b[2];
    if (c < 0 || c >= g_PersIa.clipes_n || g_PersIa.clipes[c].laco) return 0;
    if (!RaizEm(c, 0.0f, a) || !RaizEm(c, (float)(g_PersIa.clipes[c].quadros - 1), b)) return 0;
    float dx = b[0] - a[0], dz = b[1] - a[1];
    return dx * dx + dz * dz > PERS_RAIZ_MIN * PERS_RAIZ_MIN;
}

int Personagem_RaizPedido(float *wx, float *wz)
{
    if (!s_raiz_tem) return 0;
    *wx = s_raiz_pedido[0];
    *wz = s_raiz_pedido[1];
    s_raiz_tem = 0;
    return 1;
}

void Personagem_RaizAndou(const Personagem *p, float wx, float wz)
{
    if (s_raiz_clipe < 0) return;
    float cy = cosf(p->yaw), sy = sinf(p->yaw);
    s_raiz_andou[0] += wx * cy - wz * sy;
    s_raiz_andou[1] += wx * sy + wz * cy;
}

/* no Personagem_Animar, com a pose do clipe por cima já pronta: o que falta andar até a raiz do quadro (no mundo) e a pose
 * descontada do que o jogador já andou (o pé apoiado fica parado no chão) */
static void RaizQuadro(const Personagem *p, int cima, float cima_q)
{
    if (s_raiz_novo) {
        s_raiz_novo = 0;
        s_raiz_clipe = -1;
        if (cima >= 0 && Personagem_ClipeRaiz(cima) && RaizEm(cima, 0.0f, s_raiz_ini)) {
            s_raiz_clipe = cima;
            s_raiz_andou[0] = s_raiz_andou[1] = 0.0f;
        }
    }
    if (s_raiz_clipe < 0) return;
    float r[2];
    /* o clipe acabou (ou outro começou): o resto até o último quadro, e o root motion para */
    int fim = cima != s_raiz_clipe;
    if (!RaizEm(s_raiz_clipe, fim ? (float)(g_PersIa.clipes[s_raiz_clipe].quadros - 1) : cima_q, r)) {
        s_raiz_clipe = -1; /* AEC: sem a raiz, o r ficava sem valor */
        return;
    }
    float lx = r[0] - s_raiz_ini[0] - s_raiz_andou[0], lz = r[1] - s_raiz_ini[1] - s_raiz_andou[1];
    float cy = cosf(p->yaw), sy = sinf(p->yaw);
    s_raiz_pedido[0] = lx * cy + lz * sy;
    s_raiz_pedido[1] = -lx * sy + lz * cy;
    s_raiz_tem = 1;
    if (fim) {
        s_raiz_clipe = -1;
        return;
    }
    for (int o = 0; o < g_PersIa.ossos; o++) {
        s_ossos[o][3] -= s_raiz_andou[0];
        s_ossos[o][11] -= s_raiz_andou[1];
    }
}

void Personagem_PararClipe(void) { s_por_cima = -1; }

int Personagem_ClipeTocando(void) { return s_por_cima; }

static void Personagem_CaixaDosOssos(float *mn, float *mx);

void Personagem_Animar(Personagem *p)
{
    if (!Personagem_Importado()) {
        p->clipe = -1;
        return;
    }
    /* o clipe pelo estado: no ar, o pulo (desde que saiu do chão); senão a mistura (item 52d) pela velocidade no espaço do
     * corpo: o parado no tempo dele e os de andar, correr e de lado na fase do passo (um ciclo a cada 1,1 m, a mesma do
     * boneco). O jogador anda a JOG_VELOCIDADE; o correr entra acima dela (o dobro = só correr). */
    if (!s_ik_tentou) PrepararIK();
    if (s_por_cima_pedido) {
        s_por_cima_t0 = p->tempo;
        s_por_cima_pedido = 0;
    }
    int cima = -1; /* o clipe por cima neste quadro */
    float cima_q = 0.0f;
    if (s_por_cima >= 0 && s_por_cima < g_PersIa.clipes_n) {
        /* DT-313: o clipe pedido pelo Lua, a 30 quadros por segundo, até o último quadro (ou em laço) */
        float q = (p->tempo - s_por_cima_t0) * 30.0f;
        int n = g_PersIa.clipes[s_por_cima].quadros;
        if (!s_por_cima_laco && q >= (float)(n - 1)) s_por_cima = -1;
        else {
            cima = s_por_cima;
            cima_q = s_por_cima_laco && n > 0 ? fmodf(q, (float)n) : q;
        }
    }
    int mascarado = cima >= 0 && s_por_cima_mascara != PERS_MASCARA_TODO;
    if (cima >= 0 && !mascarado) {
        p->clipe = cima;
        Matrizes(p->clipe, cima_q);
        RaizQuadro(p, cima, cima_q); /* P28: o root motion (só no clipe inteiro, sem laço) */
    } else if (s_raiz_clipe >= 0 || s_raiz_novo) {
        RaizQuadro(p, -1, 0.0f); /* o clipe com root motion acabou: o resto do caminho */
    }
    if (cima >= 0 && !mascarado) {
        /* (a pose já é a do clipe por cima) */
    } else if (p->no_ar && g_PersIa.pular >= 0 && g_PersIa.pular < g_PersIa.clipes_n) {
        p->clipe = g_PersIa.pular;
        Matrizes(p->clipe, p->tempo_ar * 30.0f);
    } else if (g_PersIa.andar >= 0 && g_PersIa.andar < g_PersIa.clipes_n) {
        int cl[PERS_MISTURA];
        float quadro[PERS_MISTURA];
        Personagem_ClipesMistura(cl);
        if (cl[PERS_PARADO] < 0) cl[PERS_PARADO] = 0;
        Personagem_Pesos(p->vel_f, p->vel_s, JOG_VELOCIDADE, 2.0f * JOG_VELOCIDADE, cl[PERS_CORRER] >= 0, cl[PERS_LADO_ESQ] >= 0,
                         cl[PERS_LADO_DIR] >= 0, p->peso);
        int maior = PERS_PARADO;
        for (int k = 0; k < PERS_MISTURA; k++) {
            quadro[k] = k == PERS_PARADO ? p->tempo * 30.0f : (cl[k] >= 0 ? p->fase / 6.2831853f * (float)g_PersIa.clipes[cl[k]].quadros : 0.0f);
            if (cl[k] >= 0 && p->peso[k] > p->peso[maior]) maior = k;
        }
        p->clipe = cl[maior];
        Misturar(cl, p->peso, quadro);
    } else {
        p->clipe = g_PersIa.parado >= 0 && g_PersIa.parado < g_PersIa.clipes_n ? g_PersIa.parado : 0;
        Matrizes(p->clipe, p->tempo * 30.0f);
    }
    if (mascarado) {
        /* P28: o clipe por cima só nos ossos da máscara; os outros ficam com a pose do estado (as matrizes estão no
         * espaço do personagem: cada osso vem inteiro de uma das duas poses) */
        int n = g_PersIa.ossos;
        memcpy(s_base, s_ossos, sizeof(float) * 12 * (size_t)n);
        Matrizes(cima, cima_q);
        for (int o = 0; o < n; o++)
            if (!s_mascara[o]) memcpy(s_ossos[o], s_base[o], sizeof(float) * 12);
    }
    if (p->inclina != 0.0f) {
        /* a inclinação nas curvas (item 52d): o esqueleto todo gira em volta da frente (o Z do corpo), a partir dos pés;
         * o IK dos pés vem depois e põe os pés no chão */
        float ci = cosf(p->inclina), si = sinf(p->inclina);
        for (int o = 0; o < g_PersIa.ossos; o++) {
            float *m = s_ossos[o];
            for (int e = 0; e < 4; e++) {
                float r0 = m[e], r1 = m[4 + e];
                m[e] = r0 * ci + r1 * si;
                m[4 + e] = -r0 * si + r1 * ci;
            }
        }
    }
    /* a pose ao vivo do celular (pose_ao_vivo.h, só nos builds de teste): no lugar do clipe, com o IK dos pés depois */
    s_vivo = PoseAoVivo_Aplicar(s_ossos, g_PersIa.ossos);
    /* o Filme 3D (item 54d): o corpo, os dedos e a mandíbula do filme no lugar do clipe; o rosto nos alvos de morph */
    Filme3d_Aplicar(s_ossos, g_PersIa.ossos);
    /* o lip-sync do jogador (DT-180): a mandíbula gira quando ele é quem fala (ps2.falante("jogador")) */
    Boca_AplicarJogador(&g_PersIa, s_ossos);
    if (s_ik_pronto) AplicarIK(p);
    AplicarFisicaSecundaria(p, s_ossos, g_PersIa.ossos);
    /* DT-142: a pose ao vivo não é nenhum quadro dos clipes (os braços bem para cima saem da caixa que o Studio mediu):
     * a caixa do recorte sai dos ossos deste quadro */
    if (s_vivo) Personagem_CaixaDosOssos(s_vivo_mn, s_vivo_mx);
}

void Personagem_SkinEE(const Personagem *p, VECTOR *pos, float *mn, float *mx)
{
    float cy = cosf(p->yaw), sy = sinf(p->yaw);
    float a[3] = { 1e9f, 1e9f, 1e9f }, b[3] = { -1e9f, -1e9f, -1e9f };
    for (int i = 0; i < g_PersIa.verts; i++) {
        float o[3];
        Skin(i, o);
        pos[i][0] = o[0] * cy + o[2] * sy;
        pos[i][1] = o[1];
        pos[i][2] = -o[0] * sy + o[2] * cy;
        pos[i][3] = 1.0f;
        for (int k = 0; k < 3; k++) {
            if (pos[i][k] < a[k]) a[k] = pos[i][k];
            if (pos[i][k] > b[k]) b[k] = pos[i][k];
        }
    }
    if (mn && mx)
        for (int k = 0; k < 3; k++) {
            mn[k] = a[k];
            mx[k] = b[k];
        }
}

void Personagem_NormaisEE(const Personagem *p, const VECTOR *bind, VECTOR *nrm)
{
    float cy = cosf(p->yaw), sy = sinf(p->yaw);
    for (int i = 0; i < g_PersIa.verts; i++) {
        const float *v = bind[i];
        float o[3] = { 0, 0, 0 };
        /* os mesmos 2 ossos e pesos do skin da VU1 (Personagem_DadosSkin) */
        int o0 = g_PersIa.osso[i * 4], o1 = g_PersIa.osso[i * 4 + 1], w1 = g_PersIa.peso[i * 4 + 1];
        if (w1 == 0) o1 = o0;
        const int ossos[2] = { o0, o1 };
        const float pesos[2] = { (float)g_PersIa.peso[i * 4] * (1.0f / 255.0f), (float)w1 * (1.0f / 255.0f) };
        for (int k = 0; k < 2; k++) {
            const float *m = s_ossos[ossos[k]];
            o[0] += (m[0] * v[0] + m[1] * v[1] + m[2] * v[2]) * pesos[k];
            o[1] += (m[4] * v[0] + m[5] * v[1] + m[6] * v[2]) * pesos[k];
            o[2] += (m[8] * v[0] + m[9] * v[1] + m[10] * v[2]) * pesos[k];
        }
        nrm[i][0] = o[0] * cy + o[2] * sy;
        nrm[i][1] = o[1];
        nrm[i][2] = -o[0] * sy + o[2] * cy;
        nrm[i][3] = 0.0f;
    }
}

/* ------------------------------------------------------------------ F60 (08/12): o membro que se solta */

static unsigned short s_membro_tri[PERS_MAX_VERTS / 3];
static int s_membro_n;

/* 1 se o osso b é o osso raiz ou desce dele (pelos pais) */
static int DesceDe(int b, int raiz)
{
    for (int k = 0; b >= 0 && b < g_PersIa.ossos && k < 256; k++) {
        if (b == raiz) return 1;
        b = g_PersIa.pai[b];
    }
    return 0;
}

int Personagem_SoltarMembro(int osso)
{
    s_membro_n = 0;
    if (!Personagem_Importado() || !g_PersIa.osso || !g_PersIa.pai || osso < 0 || osso >= g_PersIa.ossos || g_PersIa.pai[osso] < 0) return 0;
    for (int t = 0; t < g_PersIa.verts / 3 && s_membro_n < PERS_MAX_VERTS / 3; t++)
        if (DesceDe(g_PersIa.osso[t * 12], osso)) s_membro_tri[s_membro_n++] = (unsigned short)t;
    return s_membro_n;
}

int Personagem_MembroSolto(const unsigned short **tris)
{
    if (tris) *tris = s_membro_tri;
    return s_membro_n;
}

int Personagem_MembroCaixa(float mn[3], float mx[3], float cor[3])
{
    if (!s_membro_n) return 0;
    for (int e = 0; e < 3; e++) mn[e] = 1e9f, mx[e] = -1e9f, cor[e] = 0.0f;
    for (int k = 0; k < s_membro_n; k++)
        for (int c = 0; c < 3; c++) {
            int v = s_membro_tri[k] * 3 + c;
            for (int e = 0; e < 3; e++) {
                float q = g_PersIa.pos[v * 3 + e];
                if (q < mn[e]) mn[e] = q;
                if (q > mx[e]) mx[e] = q;
                cor[e] += g_PersIa.cor ? g_PersIa.cor[v * 3 + e] : 1.0f;
            }
        }
    for (int e = 0; e < 3; e++) cor[e] /= (float)(s_membro_n * 3);
    return 1;
}

/* os 3 vértices de cada triângulo do membro no lugar do 1º: área zero, o GS não desenha nada */
static void MembroEsconder(VECTOR *pos)
{
    for (int k = 0; k < s_membro_n; k++) {
        int v = s_membro_tri[k] * 3;
        memcpy(pos[v + 1], pos[v], sizeof(VECTOR));
        memcpy(pos[v + 2], pos[v], sizeof(VECTOR));
    }
}

int Personagem_TesteMembro(char *msg, int max)
{
    if (!Personagem_Importado() || !g_PersIa.pai || g_PersIa.ossos < 2) {
        snprintf(msg, (size_t)max, "sem personagem importado com ossos");
        return -1;
    }
    /* o osso filho com mais triângulos (o membro maior que não é a raiz) */
    int melhor = -1, mais = 0;
    for (int b = 0; b < g_PersIa.ossos; b++) {
        if (g_PersIa.pai[b] < 0 || g_PersIa.pai[g_PersIa.pai[b]] < 0) continue; /* nem a raiz nem o filho dela (o tronco) */
        int n = Personagem_SoltarMembro(b);
        if (n > mais && n < g_PersIa.verts / 3 / 2) melhor = b, mais = n;
    }
    int n = Personagem_SoltarMembro(melhor);
    VECTOR *pos = (VECTOR *)memalign(16, (size_t)g_PersIa.verts * sizeof(VECTOR)); /* o autoteste, uma vez */
    if (!pos) {
        Personagem_SoltarMembro(-1);
        snprintf(msg, (size_t)max, "sem memoria para a pose");
        return 0;
    }
    Personagem p;
    Personagem_Iniciar(&p);
    float mn[3], mx[3], cmn[3], cmx[3], cor[3];
    Personagem_Pose(&p, pos, mn, mx);
    int zero = 0;
    for (int k = 0; k < n; k++) {
        int v = s_membro_tri[k] * 3;
        zero += memcmp(pos[v], pos[v + 1], 12) == 0 && memcmp(pos[v], pos[v + 2], 12) == 0;
    }
    int caixa = Personagem_MembroCaixa(cmn, cmx, cor);
    int raiz = 0;
    for (int b = 0; b < g_PersIa.ossos; b++)
        if (g_PersIa.pai[b] < 0) raiz = Personagem_SoltarMembro(b) == 0;
    int volta = Personagem_SoltarMembro(-1) == 0;
    free(pos);
    int ok = melhor >= 0 && n > 0 && zero == n && caixa && cmx[1] > cmn[1] && raiz && volta;
    snprintf(msg, (size_t)max, "o osso %d com %d de %d triangulos: %d com area zero na pose, a caixa %s, a raiz nao sai %d, o corpo de volta %d",
             melhor, n, g_PersIa.verts / 3, zero, caixa ? "certa" : "ERRADA", raiz, volta);
    return ok;
}

void Personagem_Pose(Personagem *p, VECTOR *pos, float *mn, float *mx)
{
    if (!Personagem_Importado()) {
        p->clipe = -1;
        Personagem_PoseBoneco(p, pos);
        if (mn && mx) {
            /* a caixa do boneco com os braços para cima (no pulo) e balançando */
            mn[0] = mn[2] = -0.7f;
            mn[1] = 0.0f;
            mx[0] = mx[2] = 0.7f;
            mx[1] = 2.2f;
        }
        return;
    }
    Personagem_Animar(p);
    Personagem_SkinEE(p, pos, mn, mx);
    MembroEsconder(pos);
}

/* (o fumante, 04/11) a junta do osso b no mundo: a matriz do quadro, o giro do corpo e os pés do jogador (base). 0 = não
 * tem o osso */
int Personagem_OssoMundo(const Personagem *p, int b, const float pe[3], float out[3])
{
    if (!Personagem_Importado() || b < 0 || b >= g_PersIa.ossos) return 0;
    float l[3];
    Ponto(b, g_PersIa.junta + b * 3, l);
    float cy = cosf(p->yaw), sy = sinf(p->yaw);
    out[0] = pe[0] + l[0] * cy + l[2] * sy;
    out[1] = pe[1] + l[1];
    out[2] = pe[2] - l[0] * sy + l[2] * cy;
    return 1;
}

int Personagem_SkinVu(void) { return Personagem_Importado() && g_PersIa.ossos <= PERS_OSSOS_VU; }

int Personagem_Paleta(const Personagem *p, VECTOR (*colunas)[4])
{
    if (!Personagem_SkinVu()) return 0;
    float cy = cosf(p->yaw), sy = sinf(p->yaw);
    for (int o = 0; o < g_PersIa.ossos; o++) {
        const float *m = s_ossos[o];
        /* a matriz do osso em linhas (x' = m0 x + m1 y + m2 z + m3 ...) vira 4 colunas, e o giro do corpo em volta do Y
         * (x'' = x' cy + z' sy; z'' = -x' sy + z' cy) entra em cada coluna */
        for (int c = 0; c < 4; c++) {
            float x = m[c], y = m[4 + c], z = m[8 + c];
            colunas[o][c][0] = x * cy + z * sy;
            colunas[o][c][1] = y;
            colunas[o][c][2] = -x * sy + z * cy;
            colunas[o][c][3] = c == 3 ? 1.0f : 0.0f;
        }
    }
    return g_PersIa.ossos;
}

void Personagem_DadosSkin(u32 (*skin)[4], int base_paleta)
{
    for (int i = 0; i < g_PersIa.verts; i++) {
        int o0 = g_PersIa.osso[i * 4], o1 = g_PersIa.osso[i * 4 + 1], w1 = g_PersIa.peso[i * 4 + 1];
        if (w1 == 0) o1 = o0;
        float p0 = (float)g_PersIa.peso[i * 4] * (1.0f / 255.0f), p1 = (float)w1 * (1.0f / 255.0f);
        skin[i][0] = (u32)(base_paleta + 4 * o0);
        skin[i][1] = (u32)(base_paleta + 4 * o1);
        memcpy(&skin[i][2], &p0, 4);
        memcpy(&skin[i][3], &p1, 4);
    }
}

/* ------------------------------------------------------------------ a caixa pelos ossos (DT-142) */

/* o meio (no espaço de ligação) e o raio dos vértices de cada osso: todo vértice que o osso leva (com peso) fica a no
 * máximo o raio do meio; o maior deslocamento de cada alvo de morph (o morph mexe o vértice antes do skin) */
static float s_osso_meio[PERS_MAX_OSSOS][3], s_osso_raio[PERS_MAX_OSSOS], s_morph_max[PERS_MAX_MORPHS];
static const float *s_raios_de; /* o personagem para o qual os raios foram medidos (o do ELF ou o do pacote) */
static int s_raios_verts;

static void MedirRaios(void)
{
    int nb = g_PersIa.ossos < PERS_MAX_OSSOS ? g_PersIa.ossos : PERS_MAX_OSSOS;
    static float soma[PERS_MAX_OSSOS][3];
    static int conta[PERS_MAX_OSSOS];
    memset(soma, 0, sizeof soma);
    memset(conta, 0, sizeof conta);
    for (int i = 0; i < g_PersIa.verts; i++)
        for (int k = 0; k < 2; k++) {
            int b = g_PersIa.osso[i * 4 + k];
            if (!g_PersIa.peso[i * 4 + k] || b >= nb) continue;
            for (int e = 0; e < 3; e++) soma[b][e] += g_PersIa.pos[i * 3 + e];
            conta[b]++;
        }
    for (int b = 0; b < nb; b++) {
        for (int e = 0; e < 3; e++) s_osso_meio[b][e] = conta[b] ? soma[b][e] / (float)conta[b] : 0.0f;
        s_osso_raio[b] = conta[b] ? 0.0f : -1.0f; /* -1: o osso não leva vértice nenhum */
    }
    for (int i = 0; i < g_PersIa.verts; i++)
        for (int k = 0; k < 2; k++) {
            int b = g_PersIa.osso[i * 4 + k];
            if (!g_PersIa.peso[i * 4 + k] || b >= nb) continue;
            const float *v = g_PersIa.pos + i * 3;
            float dx = v[0] - s_osso_meio[b][0], dy = v[1] - s_osso_meio[b][1], dz = v[2] - s_osso_meio[b][2];
            float d = sqrtf(dx * dx + dy * dy + dz * dz);
            if (d > s_osso_raio[b]) s_osso_raio[b] = d;
        }
    for (int k = 0; k < PERS_MAX_MORPHS; k++) {
        s_morph_max[k] = 0.0f;
        if (k >= Personagem_Morphs()) continue;
        const float *d = g_PersIa.morph_delta + (size_t)k * (size_t)g_PersIa.verts * 3;
        for (int i = 0; i < g_PersIa.verts; i++) {
            float q = sqrtf(d[i * 3] * d[i * 3] + d[i * 3 + 1] * d[i * 3 + 1] + d[i * 3 + 2] * d[i * 3 + 2]);
            if (q > s_morph_max[k]) s_morph_max[k] = q;
        }
    }
    s_raios_de = g_PersIa.pos;
    s_raios_verts = g_PersIa.verts;
}

static void Personagem_CaixaDosOssos(float *mn, float *mx)
{
    if (s_raios_de != g_PersIa.pos || s_raios_verts != g_PersIa.verts) MedirRaios();
    /* o morph anda antes do skin: soma o maior deslocamento dos 2 alvos ativos, vezes o peso */
    float extra = 0.0f;
    for (int k = 0; k < s_at_n && Personagem_Morphs(); k++) extra += fabsf(s_at_peso[k]) * s_morph_max[s_at_idx[k]];
    float rh = 0.0f, y0 = 1e9f, y1 = -1e9f;
    int nb = g_PersIa.ossos < PERS_MAX_OSSOS ? g_PersIa.ossos : PERS_MAX_OSSOS;
    for (int b = 0; b < nb; b++) {
        if (s_osso_raio[b] < 0.0f) continue;
        const float *m = s_ossos[b];
        float c[3];
        PorMatrizOsso(m, s_osso_meio[b], c);
        /* a escala da matriz (a do Studio é giro x escala igual nos 3 eixos): o maior comprimento das 3 colunas */
        float esc = 0.0f;
        for (int e = 0; e < 3; e++) {
            float q = sqrtf(m[e] * m[e] + m[4 + e] * m[4 + e] + m[8 + e] * m[8 + e]);
            if (q > esc) esc = q;
        }
        float r = (s_osso_raio[b] + extra) * esc;
        float h = sqrtf(c[0] * c[0] + c[2] * c[2]) + r; /* o giro do corpo (o yaw) vem depois: um cilindro em volta dos pés */
        if (h > rh) rh = h;
        if (c[1] - r < y0) y0 = c[1] - r;
        if (c[1] + r > y1) y1 = c[1] + r;
    }
    if (y0 > y1) y0 = y1 = 0.0f;
    mn[0] = mn[2] = -rh;
    mx[0] = mx[2] = rh;
    mn[1] = y0;
    mx[1] = y1;
}

void Personagem_Caixa(const Personagem *p, float *mn, float *mx)
{
    if (s_vivo && PoseAoVivo_Ossos() > 0) {
        /* a pose ao vivo deste quadro (DT-142): a caixa pelos ossos */
        for (int k = 0; k < 3; k++) {
            mn[k] = s_vivo_mn[k];
            mx[k] = s_vivo_mx[k];
        }
        return;
    }
    /* a caixa de todos os quadros de todos os clipes (o Studio mede): virada por qualquer giro, cabe num cilindro de raio
     * r em volta dos pés */
    float r = 0.0f;
    for (int k = 0; k < 3; k += 2) {
        if (fabsf(g_PersIa.caixa[k]) > r) r = fabsf(g_PersIa.caixa[k]);
        if (fabsf(g_PersIa.caixa[3 + k]) > r) r = fabsf(g_PersIa.caixa[3 + k]);
    }
    /* inclinado (item 52d), o alto sai até altura x sen(inclinação) para o lado */
    r += fabsf(sinf(p->inclina)) * fabsf(g_PersIa.caixa[4]);
    mn[0] = mn[2] = -r;
    mx[0] = mx[2] = r;
    mn[1] = g_PersIa.caixa[1];
    mx[1] = g_PersIa.caixa[4];
}

/* o ponto q (no espaço de ligação) levado pela matriz m */
static void PorMatriz(const float *m, const float *q, float *o)
{
    for (int r = 0; r < 3; r++) o[r] = m[r * 4] * q[0] + m[r * 4 + 1] * q[1] + m[r * 4 + 2] * q[2] + m[r * 4 + 3];
}

/* o clipe do jogador pelo nome (-1 = não tem) */
static int ClipeDeNome(const char *nome)
{
    for (int c = 0; c < g_PersIa.clipes_n; c++)
        if (g_PersIa.clipes[c].nome && strcmp(g_PersIa.clipes[c].nome, nome) == 0) return c;
    return -1;
}

int Personagem_TesteDedos(char *msg, int max)
{
    int parado = ClipeDeNome("parado"), punho = ClipeDeNome("fechar_mao");
    if (!Personagem_Importado() || parado < 0 || punho < 0 || !g_PersIa.junta) {
        snprintf(msg, (size_t)max, "o personagem do jogador sem os dedos animados (o clipe fechar_mao do editor de personagem, DT-236)");
        return -1;
    }
    const float *a = g_PersIa.mat + g_PersIa.clipes[parado].inicio * 12, *b = g_PersIa.mat + g_PersIa.clipes[punho].inicio * 12;
    int girados = 0, soltos = 0;
    float menor = 360.0f, maior = 0.0f;
    for (int o = 0; o < g_PersIa.ossos; o++) {
        const float *ma = a + o * 12, *mb = b + o * 12;
        float dif = 0.0f;
        for (int k = 0; k < 12; k++) dif = fmaxf(dif, fabsf(ma[k] - mb[k]));
        if (dif < 1e-4f) continue;
        girados++;
        /* o giro entre os dois: o traço de Raᵀ·Rb (as linhas de 3 de cada matriz de 3x4) */
        float tr = 0.0f;
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++) tr += ma[i * 4 + j] * mb[i * 4 + j];
        float c = (tr - 1.0f) * 0.5f;
        float graus = acosf(c > 1.0f ? 1.0f : (c < -1.0f ? -1.0f : c)) * 57.29578f;
        if (graus < menor) menor = graus;
        if (graus > maior) maior = graus;
        /* a junta do dedo fica no mesmo lugar (presa à mão) */
        const float *j = g_PersIa.junta + o * 3;
        for (int i = 0; i < 3; i++) {
            float pa = ma[i * 4] * j[0] + ma[i * 4 + 1] * j[1] + ma[i * 4 + 2] * j[2] + ma[i * 4 + 3];
            float pb = mb[i * 4] * j[0] + mb[i * 4 + 1] * j[1] + mb[i * 4 + 2] * j[2] + mb[i * 4 + 3];
            if (fabsf(pa - pb) > 1e-3f) {
                soltos++;
                break;
            }
        }
    }
    /* o corpo do "fechar_mao" é o do "parado": só os 6 dedos giram (o polegar 45°, o indicador e o médio 90°, menos o
     * relaxado do "parado": 35° e 65 a 72°) */
    int ok = girados == 6 && soltos == 0 && menor > 30.0f && maior < 80.0f;
    snprintf(msg, (size_t)max, "o fechar_mao contra o parado: %d ossos girados (os dedos), de %.1f a %.1f graus, %d juntas soltas",
             girados, (double)menor, (double)maior, soltos);
    return ok;
}

int Personagem_TesteBoca(char *msg, int max)
{
    int jaw = g_PersIa.mandibula1 - 1;
    if (!Personagem_Importado() || jaw < 0 || jaw >= g_PersIa.ossos || !g_PersIa.junta) {
        snprintf(msg, (size_t)max, "o personagem do jogador nao tem a mandibula");
        return -1;
    }
    static const unsigned char fala[8] = { 0x7F, 0x7F, 0x7F, 0x7F, 0x7F, 0x7F, 0x7F, 0x7F }; /* a boca toda aberta */
    int pai = g_PersIa.pai ? g_PersIa.pai[jaw] : -1;
    const float *j = g_PersIa.junta + jaw * 3;
    float q[3] = { j[0], j[1] - 0.05f, j[2] + 0.08f };
    float ja[3], jb[3], qa[3], qb[3], qc[3], pa[12], ma[12];
    Personagem p;
    Personagem_Iniciar(&p);
    Boca_Parar();
    Boca_Falante(-1);
    Personagem_Animar(&p);
    memcpy(ma, s_ossos[jaw], sizeof ma);
    if (pai >= 0) memcpy(pa, s_ossos[pai], sizeof pa);
    PorMatriz(ma, j, ja);
    PorMatriz(ma, q, qa);
    /* o jogador fala: a mesma pose (o tempo não andou) com a mandíbula girada */
    Boca_Comecar(fala, 8, 0, -1, -1);
    Boca_Falante(BOCA_JOGADOR);
    Personagem_Animar(&p);
    PorMatriz(s_ossos[jaw], j, jb);
    PorMatriz(s_ossos[jaw], q, qb);
    int cabeca_igual = pai < 0 || memcmp(pa, s_ossos[pai], sizeof pa) == 0;
    float dj = sqrtf((jb[0] - ja[0]) * (jb[0] - ja[0]) + (jb[1] - ja[1]) * (jb[1] - ja[1]) + (jb[2] - ja[2]) * (jb[2] - ja[2]));
    float dq = sqrtf((qb[0] - qa[0]) * (qb[0] - qa[0]) + (qb[1] - qa[1]) * (qb[1] - qa[1]) + (qb[2] - qa[2]) * (qb[2] - qa[2]));
    /* o giro esperado: a corda do arco de 18 graus no raio do queixo (sqrt(0,05² + 0,08²) na escala da matriz) */
    float esc = sqrtf(ma[0] * ma[0] + ma[4] * ma[4] + ma[8] * ma[8]);
    float esperado = 2.0f * sqrtf(0.05f * 0.05f + 0.08f * 0.08f) * esc * sinf(0.5f * (float)BOCA_GRAUS * 3.14159265f / 180.0f);
    /* outro fala: a mandíbula do jogador volta a ser a do clipe */
    Boca_Falante(0);
    Personagem_Animar(&p);
    PorMatriz(s_ossos[jaw], q, qc);
    int parado_outro = memcmp(ma, s_ossos[jaw], sizeof ma) == 0;
    Boca_Parar();
    Boca_Falante(-1);
    int ok = dj < 1e-3f && fabsf(dq - esperado) < 2e-3f && qb[1] < qa[1] && cabeca_igual && parado_outro;
    snprintf(msg, (size_t)max, "o jogador falando: a mandibula (osso %d) girou, o queixo andou %.1f cm (esperado %.1f) e desceu %.1f cm, a junta %.2f mm, a cabeca parada %d; com outro falando ficou como o clipe %d",
             jaw, (double)(dq * 100.0f), (double)(esperado * 100.0f), (double)((qa[1] - qb[1]) * 100.0f), (double)(dj * 1000.0f), cabeca_igual, parado_outro);
    return ok;
}

int Personagem_TesteMorph(char *msg, int max)
{
    int n = Personagem_Morphs();
    if (n <= 0) {
        snprintf(msg, (size_t)max, "o personagem do jogo nao tem alvos de morph");
        return -1;
    }
    int alvo = Personagem_MorphIndice("esticar");
    if (alvo < 0) alvo = 0;
    /* o vértice que o alvo mais desloca */
    const float *d = g_PersIa.morph_delta + (size_t)alvo * (size_t)g_PersIa.verts * 3;
    int v = 0;
    float maior = -1.0f;
    for (int i = 0; i < g_PersIa.verts; i++) {
        float m = fabsf(d[i * 3]) + fabsf(d[i * 3 + 1]) + fabsf(d[i * 3 + 2]);
        if (m > maior) {
            maior = m;
            v = i;
        }
    }
    float antes_peso[PERS_MAX_MORPHS];
    for (int k = 0; k < n; k++) {
        antes_peso[k] = s_morph[k];
        Personagem_Morph(k, 0.0f);
    }
    Matrizes(g_PersIa.parado >= 0 ? g_PersIa.parado : 0, 0.0f);
    float o0[3], o1[3];
    Skin(v, o0);
    int ok_api = Personagem_Morph(alvo, 1.0f) && !Personagem_Morph(n, 1.0f) && Personagem_MorphIndice("nao existe") < 0;
    int idx[2];
    float pe[2];
    int ativos = Personagem_MorphAtivos(idx, pe);
    Skin(v, o1);
    /* os pesos por quadro (item 52b): só o peso mudando não refaz os deltas (a versão fica); trocar os ativos refaz */
    int v0 = Personagem_MorphVersao();
    Personagem_Morph(alvo, 0.5f);
    int peso_so = Personagem_MorphVersao() == v0;
    float todos[PERS_MAX_MORPHS] = { 0 };
    for (int k = 0; k < n; k++) todos[k] = 0.2f + 0.1f * (float)k;
    int postos = Personagem_MorphPesos(todos, n);
    int ativos2 = Personagem_MorphAtivos(idx, pe);
    int troca = Personagem_MorphVersao() != v0;
    for (int k = 0; k < n; k++) Personagem_Morph(k, antes_peso[k]);
    char nomes[100] = "";
    for (int k = 0; k < n && strlen(nomes) < sizeof nomes - 34; k++) {
        if (k) strcat(nomes, ", ");
        strncat(nomes, g_PersIa.morph_nomes[k], 31);
    }
    snprintf(msg, (size_t)max, "%d alvos (%s); \"%s\" com peso 1 pelo skin do EE: o vertice %d andou (%.3f, %.3f, %.3f) m; %d ativo(s); pesos por quadro %s",
             n, nomes, g_PersIa.morph_nomes[alvo], v, (double)(o1[0] - o0[0]), (double)(o1[1] - o0[1]), (double)(o1[2] - o0[2]), ativos,
             peso_so && troca && postos == n && ativos2 == (n < 2 ? n : 2) ? "certos" : "ERRADOS");
    return ok_api && ativos == 1 && maior > 0.0f && peso_so && troca && postos == n && ativos2 == (n < 2 ? n : 2);
}

int Personagem_TesteIa(char *msg, int max)
{
    int c = g_PersIa.teste[0], f = g_PersIa.teste[1], v = g_PersIa.teste[2];
    if (!Personagem_Importado() || c < 0 || c >= g_PersIa.clipes_n || v < 0 || v >= g_PersIa.verts) {
        snprintf(msg, (size_t)max, "dados do teste fora da faixa (clipe %d, vertice %d)", c, v);
        return 0;
    }
    Matrizes(c, (float)f);
    float o[3];
    Skin(v, o);
    float d = fabsf(o[0] - g_PersIa.teste_esp[0]) + fabsf(o[1] - g_PersIa.teste_esp[1]) + fabsf(o[2] - g_PersIa.teste_esp[2]);
    snprintf(msg, (size_t)max, "%d vertices, %d ossos, %d clipes (%s); vertice %d no quadro %d de \"%s\": (%.3f, %.3f, %.3f), o Studio deu (%.3f, %.3f, %.3f)",
             g_PersIa.verts, g_PersIa.ossos, g_PersIa.clipes_n, g_PersIa.tex_lado > 0 ? "com textura" : "sem textura", v, f, g_PersIa.clipes[c].nome,
             (double)o[0], (double)o[1], (double)o[2], (double)g_PersIa.teste_esp[0], (double)g_PersIa.teste_esp[1], (double)g_PersIa.teste_esp[2]);
    return d < 0.003f;
}
/* ------------------------------------------------------------------ MISTURATEST (item 52d) */

int Personagem_TesteClipe(char *msg, int max)
{
    if (!Personagem_Importado() || g_PersIa.clipes_n < 1 || !g_PersIa.clipes[g_PersIa.clipes_n - 1].nome) {
        snprintf(msg, (size_t)max, "SKIP o jogador nao tem clipes com nome");
        return -1;
    }
    /* o último clipe do personagem, por cima do estado parado */
    int alvo = g_PersIa.clipes_n - 1, n = g_PersIa.clipes[alvo].quadros;
    Personagem p;
    memset(&p, 0, sizeof p);
    Personagem_Iniciar(&p);
    int recusou = !Personagem_TocarClipe("nao_existe_este_clipe", 0);
    int aceitou = Personagem_TocarClipe(g_PersIa.clipes[alvo].nome, 0);
    int durante = 1, quadros = 0;
    for (; quadros < 600 && Personagem_ClipeTocando() >= 0; quadros++) {
        Personagem_Animar(&p);
        if (Personagem_ClipeTocando() >= 0 && p.clipe != alvo) durante = 0;
        p.tempo += 1.0f / 60.0f;
    }
    Personagem_Animar(&p);
    int voltou = Personagem_ClipeTocando() < 0 && (alvo == 0 || p.clipe != alvo || g_PersIa.parado == alvo);
    /* ~(n - 1) quadros de 30 por segundo = 2 x (n - 1) quadros de vídeo */
    int tempo_ok = quadros >= 2 * (n - 1) - 2 && quadros <= 2 * (n - 1) + 2;
    /* o laço não acaba sozinho; o parar acaba */
    Personagem_TocarClipe(g_PersIa.clipes[alvo].nome, 1);
    for (int k = 0; k < 4 * n + 10; k++) {
        Personagem_Animar(&p);
        p.tempo += 1.0f / 60.0f;
    }
    int laco = Personagem_ClipeTocando() == alvo;
    Personagem_PararClipe();
    int parou = Personagem_ClipeTocando() < 0;
    snprintf(msg, (size_t)max, "o clipe %s (%d quadros) por cima do estado em %d quadros de video %s, voltou ao estado %s; o laco %s; o nome errado %s",
             g_PersIa.clipes[alvo].nome, n, quadros, durante ? "sem trocar" : "TROCOU", voltou ? "sim" : "NAO", laco && parou ? "segue ate parar" : "ERRADO",
             recusou ? "recusado" : "ACEITO");
    return recusou && aceitou && durante && voltou && tempo_ok && laco && parou;
}

int Personagem_TesteRaiz(char *msg, int max)
{
    /* o personagem de teste: 0 o quadril, 1 e 3 as coxas, 2 e 4 as canelas; um clipe "rolar" de 31 quadros em que o
     * quadril anda 5 cm por quadro em +Z (1,5 m) e o pé esquerdo fica apoiado em z = 0,3 m até o quadro 15 e depois vai
     * a z = 1,8 m */
    enum { OSSOS = 5, QUADROS = 31 };
    static float mat[QUADROS * OSSOS * 12];
    static const int pai[OSSOS] = { -1, 0, 1, 0, 3 };
    static const float junta[OSSOS * 3] = { 0, 1.0f, 0, 0.1f, 0.9f, 0, 0.1f, 0.5f, 0, -0.1f, 0.9f, 0, -0.1f, 0.5f, 0 };
    static const PersIaClipe clipe = { "rolar", QUADROS, 0, 0 };
    for (int f = 0; f < QUADROS; f++)
        for (int o = 0; o < OSSOS; o++) {
            float *m = mat + (f * OSSOS + o) * 12, z = 0.0f;
            if (o == 0 || o == 1 || o == 3 || o == 4) z = 0.05f * (float)f;
            if (o == 2) z = f <= 15 ? 0.3f : 0.3f + 0.1f * (float)(f - 15);
            memset(m, 0, 12 * sizeof(float));
            m[0] = m[5] = m[10] = 1.0f;
            m[11] = z;
        }
    PersIa antes = g_PersIa;
    int ik_tentou = s_ik_tentou;
    float (*chao)(float, float, float) = g_PersChao;
    g_PersIa.verts = 1;
    g_PersIa.ossos = OSSOS;
    g_PersIa.clipes_n = 1;
    g_PersIa.clipes = &clipe;
    g_PersIa.mat = mat;
    g_PersIa.parado = g_PersIa.andar = g_PersIa.pular = -1;
    g_PersIa.pai = pai;
    g_PersIa.junta = junta;
    const int pernas[6] = { 1, 2, 2, 3, 4, 4 };
    for (int k = 0; k < 6; k++) {
        g_PersIa.pernas[k] = pernas[k];
        g_PersIa.pe_ponto[k] = 0.0f;
    }
    g_PersIa.cabeca = -1;
    g_PersIa.morphs_n = 0;
    g_PersIa.mandibula1 = 0;
    s_ik_tentou = 1;
    g_PersChao = NULL;
    Personagem p;
    memset(&p, 0, sizeof p);
    Personagem_Iniciar(&p);
    p.yaw = 0.7f; /* virado: o caminho sai girado no mundo */
    float pos[2] = { 2.0f, -3.0f }, ini[2] = { pos[0], pos[1] }, pe_mn = 1e9f, pe_mx = -1e9f;
    int tem_raiz = Personagem_ClipeRaiz(0), aceitou = Personagem_TocarClipe("rolar", 0), apoiado = 0;
    float cy = cosf(p.yaw), sy = sinf(p.yaw);
    for (int k = 0; k < 2 * QUADROS + 20; k++) {
        float wx, wz;
        if (Personagem_RaizPedido(&wx, &wz)) { /* o mundo anda pelo caminho (sem paredes aqui) */
            pos[0] += wx;
            pos[1] += wz;
            Personagem_RaizAndou(&p, wx, wz);
        }
        int tocando = Personagem_ClipeTocando() >= 0;
        float q = (p.tempo - s_por_cima_t0) * 30.0f;
        Personagem_Animar(&p);
        if (tocando && q <= 15.0f && !s_por_cima_pedido) {
            /* o pé esquerdo no mundo: a pose (já descontada) girada e posta onde o jogador está */
            float a[3];
            Ponto(2, g_PersIa.pe_ponto, a);
            float wz2 = pos[1] - a[0] * sy + a[2] * cy;
            if (wz2 < pe_mn) pe_mn = wz2;
            if (wz2 > pe_mx) pe_mx = wz2;
            apoiado++;
        }
        p.tempo += 1.0f / 60.0f;
    }
    float dx = pos[0] - ini[0], dz = pos[1] - ini[1], andou = sqrtf(dx * dx + dz * dz), esperado = 0.05f * (float)(QUADROS - 1);
    float erro = fabsf(andou - esperado) / esperado, desliza = pe_mx - pe_mn;
    /* a direção: a frente do corpo virado (sen yaw, cos yaw) */
    float dir = (dx * sy + dz * cy) / (andou > 1e-6f ? andou : 1.0f);
    Personagem_PararClipe();
    g_PersIa = antes;
    s_ik_tentou = ik_tentou;
    g_PersChao = chao;
    s_raiz_clipe = -1;
    s_raiz_tem = s_raiz_novo = 0;
    snprintf(msg, (size_t)max, "o clipe rolar (o quadril anda %.2f m): o jogador andou %.4f m (erro %.3f%%), na frente do corpo %.4f; o pe apoiado "
             "deslizou %.5f m em %d quadros; root motion %s",
             (double)esperado, (double)andou, (double)(erro * 100.0f), (double)dir, (double)desliza, apoiado, tem_raiz ? "achado" : "NAO ACHADO");
    return tem_raiz && aceitou && erro < 0.01f && dir > 0.999f && apoiado >= 20 && desliza < 0.001f;
}

int Personagem_TesteMascara(char *msg, int max)
{
    unsigned char pernas[PERS_MAX_OSSOS], tronco[PERS_MAX_OSSOS];
    if (!Personagem_Importado() || g_PersIa.clipes_n < 2 || !g_PersIa.clipes[g_PersIa.clipes_n - 1].nome ||
        !Personagem_Mascara(PERS_MASCARA_PERNAS, pernas) || !Personagem_Mascara(PERS_MASCARA_TRONCO, tronco)) {
        snprintf(msg, (size_t)max, "SKIP o jogador nao tem 2 pernas reconhecidas e 2 clipes com nome");
        return -1;
    }
    static float pose_estado[PERS_MAX_OSSOS][12], pose_clipe[PERS_MAX_OSSOS][12];
    int n = g_PersIa.ossos, alvo = g_PersIa.clipes_n - 1;
    float (*chao)(float, float, float) = g_PersChao;
    g_PersChao = NULL; /* sem o IK dos pés: as pernas ficam as do clipe */
    Personagem p;
    memset(&p, 0, sizeof p);
    Personagem_Iniciar(&p);
    p.tempo = 0.5f;
    /* o estado (parado), o clipe inteiro por cima e o clipe com a máscara das pernas, no mesmo instante */
    Personagem_PararClipe();
    Personagem_Animar(&p);
    memcpy(pose_estado, s_ossos, sizeof(float) * 12 * (size_t)n);
    Personagem_TocarClipe(g_PersIa.clipes[alvo].nome, 1);
    Personagem_Animar(&p);
    memcpy(pose_clipe, s_ossos, sizeof(float) * 12 * (size_t)n);
    int aceitou = Personagem_TocarClipeMascara(g_PersIa.clipes[alvo].nome, 1, PERS_MASCARA_PERNAS);
    Personagem_Animar(&p);
    int n_pernas = 0, n_tronco = 0, erros = 0, diferentes = 0, complemento = 1;
    for (int o = 0; o < n; o++) {
        n_pernas += pernas[o];
        n_tronco += tronco[o];
        if (pernas[o] == tronco[o]) complemento = 0;
        if (memcmp(pose_estado[o], pose_clipe[o], sizeof(float) * 12) != 0) diferentes++;
        if (memcmp(s_ossos[o], pernas[o] ? pose_clipe[o] : pose_estado[o], sizeof(float) * 12) != 0) erros++;
    }
    Personagem_PararClipe();
    g_PersChao = chao;
    snprintf(msg, (size_t)max, "o clipe %s com a mascara das pernas: %d ossos de perna e %d de tronco (de %d), %d matrizes fora do lugar "
             "(diferenca 0 pedida); o clipe muda %d ossos do estado",
             g_PersIa.clipes[alvo].nome, n_pernas, n_tronco, n, erros, diferentes);
    return aceitou && complemento && n_pernas > 0 && n_tronco > 0 && erros == 0;
}

int Personagem_TesteMistura(char *msg, int max)
{
    int erros = 0;
    float w[PERS_MISTURA];
    const float A = JOG_VELOCIDADE, C = 2.0f * JOG_VELOCIDADE;
    /* 1. os cantos e a soma */
    Personagem_Pesos(0, 0, A, C, 1, 1, 1, w);
    erros += w[PERS_PARADO] != 1.0f;
    Personagem_Pesos(A, 0, A, C, 1, 1, 1, w);
    erros += w[PERS_ANDAR] != 1.0f;
    Personagem_Pesos(C, 0, A, C, 1, 1, 1, w);
    erros += w[PERS_CORRER] != 1.0f;
    Personagem_Pesos(0, A, A, C, 1, 1, 1, w);
    erros += w[PERS_LADO_DIR] != 1.0f;
    Personagem_Pesos(0, -A, A, C, 1, 1, 1, w);
    erros += w[PERS_LADO_ESQ] != 1.0f;
    Personagem_Pesos(A, A, A, C, 1, 1, 1, w);
    erros += fabsf(w[PERS_ANDAR] - 0.5f) > 1e-6f || fabsf(w[PERS_LADO_DIR] - 0.5f) > 1e-6f;
    Personagem_Pesos(0, A, A, C, 1, 0, 0, w);
    erros += w[PERS_ANDAR] != 1.0f;
    int erros_pesos = erros;
    for (float f = -C; f <= C; f += 0.37f)
        for (float s = -C; s <= C; s += 0.41f) {
            Personagem_Pesos(f, s, A, C, 1, 1, 1, w);
            float soma = 0.0f;
            for (int k = 0; k < PERS_MISTURA; k++) {
                soma += w[k];
                erros += w[k] < 0.0f || w[k] > 1.0f;
            }
            erros += fabsf(soma - 1.0f) > 1e-5f;
        }
    erros_pesos = erros;
    /* 2. andando e parando (o passo do mundo: 3 m/s para a frente, 60 quadros por segundo) */
    Personagem p;
    Personagem_Iniciar(&p);
    p.yaw = 0.0f;
    const float passo = JOG_VELOCIDADE * JOG_DT;
    int ate_andar = 0, misturou = 0;
    for (; ate_andar < 200; ate_andar++) {
        Personagem_Passo(&p, 0.0f, passo, 0);
        Personagem_Pesos(p.vel_f, p.vel_s, A, C, 0, 0, 0, w);
        if (w[PERS_ANDAR] > 0.0f && w[PERS_ANDAR] < 1.0f) misturou++;
        if (w[PERS_ANDAR] == 1.0f) break;
    }
    int ate_parar = 0, misturou2 = 0;
    for (; ate_parar < 200; ate_parar++) {
        Personagem_Passo(&p, 0.0f, 0.0f, 0);
        Personagem_Pesos(p.vel_f, p.vel_s, A, C, 0, 0, 0, w);
        if (w[PERS_PARADO] > 0.0f && w[PERS_PARADO] < 1.0f) misturou2++;
        if (w[PERS_PARADO] == 1.0f) break;
    }
    erros += ate_andar >= 200 || ate_parar >= 200 || misturou == 0 || misturou2 == 0;
    /* 3. a inclinação: andando em círculo para a esquerda (o yaw subindo) inclina para a esquerda (+), até 8 graus; em
     * linha reta volta a 0 exato */
    Personagem_Iniciar(&p);
    p.yaw = 0.0f;
    float ang = 0.0f, inclina_max = 0.0f;
    for (int q = 0; q < 240; q++) {
        ang += 0.03f; /* ~1,8 rad/s a 3 m/s: v·ω/g = 0,55 rad, passa do máximo */
        Personagem_Passo(&p, sinf(ang) * passo, cosf(ang) * passo, 0);
        if (p.inclina > inclina_max) inclina_max = p.inclina;
    }
    float inclinou = p.inclina;
    int ate_zero = 0;
    for (; ate_zero < 300 && p.inclina != 0.0f; ate_zero++) Personagem_Passo(&p, sinf(ang) * passo, cosf(ang) * passo, 0);
    erros += inclinou <= 0.0f || inclina_max > PERS_INCLINA_MAX + 1e-6f || fabsf(inclinou - PERS_INCLINA_MAX) > 1e-3f || ate_zero >= 300;
    /* 4. o importado: um peso só = a pose de antes (Matrizes do clipe, bit a bit); meio a meio = a média */
    int imp = 0;
    float pior_media = 0.0f;
    if (Personagem_Importado() && g_PersIa.andar >= 0 && g_PersIa.andar < g_PersIa.clipes_n) {
        imp = 1;
        static float a[PERS_MAX_OSSOS][12] __attribute__((aligned(16))), b[PERS_MAX_OSSOS][12] __attribute__((aligned(16)));
        int cl[PERS_MISTURA];
        Personagem_ClipesMistura(cl);
        if (cl[PERS_PARADO] < 0) cl[PERS_PARADO] = 0;
        float qd[PERS_MISTURA] = { 3.0f, 7.5f, 0, 0, 0 }, um[PERS_MISTURA] = { 0, 1.0f, 0, 0, 0 }, meio[PERS_MISTURA] = { 0.5f, 0.5f, 0, 0, 0 };
        Matrizes(cl[PERS_ANDAR], 7.5f);
        memcpy(a, s_ossos, sizeof(float) * 12 * (size_t)g_PersIa.ossos);
        Misturar(cl, um, qd);
        erros += memcmp(a, s_ossos, sizeof(float) * 12 * (size_t)g_PersIa.ossos) != 0;
        Matrizes(cl[PERS_PARADO], 3.0f);
        memcpy(b, s_ossos, sizeof(float) * 12 * (size_t)g_PersIa.ossos);
        Misturar(cl, meio, qd);
        for (int o = 0; o < g_PersIa.ossos; o++)
            for (int e = 0; e < 12; e++) {
                float d = fabsf(s_ossos[o][e] - 0.5f * (a[o][e] + b[o][e]));
                if (d > pior_media) pior_media = d;
            }
        erros += pior_media > 1e-5f;
        /* o personagem andando de verdade (Personagem_Animar): chega ao andar puro; parado no começo, o parado puro */
        Personagem_Iniciar(&p);
        Personagem_Animar(&p);
        erros += p.clipe != cl[PERS_PARADO];
        for (int q = 0; q < 200; q++) Personagem_Passo(&p, 0.0f, passo, 0);
        Personagem_Animar(&p);
        erros += p.clipe != cl[PERS_ANDAR] || p.peso[PERS_ANDAR] != 1.0f;
    }
    /* 5. o correr (DT-193): para a frente a 6 m/s (o JOG_CORRER) chega ao correr puro; a 4,5 m/s, meio andar e meio
     * correr; o jogador com a velocidade em 6 anda 10 cm por quadro, e a velocidade fica presa entre 0 e 6 */
    int erros_antes = erros;
    Personagem_Iniciar(&p);
    p.yaw = 0.0f;
    for (int q = 0; q < 200; q++) Personagem_Passo(&p, 0.0f, JOG_CORRER * JOG_DT, 0);
    Personagem_Pesos(p.vel_f, p.vel_s, A, C, 1, 1, 1, w);
    float corre_puro = w[PERS_CORRER];
    erros += corre_puro != 1.0f;
    Personagem_Iniciar(&p);
    p.yaw = 0.0f;
    for (int q = 0; q < 200; q++) Personagem_Passo(&p, 0.0f, 1.5f * JOG_VELOCIDADE * JOG_DT, 0);
    Personagem_Pesos(p.vel_f, p.vel_s, A, C, 1, 1, 1, w);
    float corre_meio = w[PERS_CORRER], anda_meio = w[PERS_ANDAR];
    erros += fabsf(corre_meio - 0.5f) > 1e-3f || fabsf(anda_meio - 0.5f) > 1e-3f;
    float vel_jogo = Jogador_Velocidade(-1.0f);
    Jogador jj;
    Jogador_Iniciar(&jj, 0.0f, 0.0f, 0.0f);
    Jogador_Velocidade(JOG_CORRER);
    Jogador_Passo(&jj, 0, 0, 0.0f, 1.0f, 0);
    float passo_corre = jj.z;
    float preso_alto = Jogador_Velocidade(100.0f), preso_meio = Jogador_Velocidade(4.5f);
    Jogador_Velocidade(vel_jogo);
    erros += fabsf(passo_corre - 0.1f) > 1e-5f || preso_alto != JOG_CORRER || preso_meio != 4.5f;
    int erros_correr = erros - erros_antes;
    /* 6. a mira (DT-193): o corpo travado em yaw 0 (olhando para +Z); andando para +X (a esquerda do corpo) a 3 m/s chega
     * ao "lado esquerdo" puro e o corpo não vira; para -X, ao "lado direito" puro; sem a mira o corpo vira para onde anda
     * e o lado some (menos de 1%) */
    erros_antes = erros;
    Personagem_Iniciar(&p);
    p.yaw = 0.0f;
    p.mira = 2;
    p.mira_yaw = 0.0f;
    for (int q = 0; q < 200; q++) Personagem_Passo(&p, passo, 0.0f, 0);
    Personagem_Pesos(p.vel_f, p.vel_s, A, C, 1, 1, 1, w);
    float lado_esq = w[PERS_LADO_ESQ], yaw_mira = p.yaw;
    erros += lado_esq != 1.0f || yaw_mira != 0.0f;
    for (int q = 0; q < 200; q++) Personagem_Passo(&p, -passo, 0.0f, 0);
    Personagem_Pesos(p.vel_f, p.vel_s, A, C, 1, 1, 1, w);
    float lado_dir = w[PERS_LADO_DIR];
    erros += lado_dir != 1.0f || p.yaw != 0.0f;
    Personagem_Iniciar(&p);
    p.yaw = 0.0f;
    for (int q = 0; q < 200; q++) Personagem_Passo(&p, passo, 0.0f, 0);
    Personagem_Pesos(p.vel_f, p.vel_s, A, C, 1, 1, 1, w);
    float sem_mira_lado = w[PERS_LADO_ESQ] + w[PERS_LADO_DIR], sem_mira_yaw = p.yaw;
    erros += sem_mira_lado > 0.01f || fabsf(sem_mira_yaw - 1.5707963f) > 0.01f;
    /* e o nome do clipe escolhido no projeto: sem diferença de maiúsculas, até os 31 caracteres do pacote */
    erros += !Personagem_NomeIgual("Lado Esquerdo", "lado esquerdo") || Personagem_NomeIgual("correr", "correr2") ||
             !Personagem_NomeIgual("abcdefghijklmnopqrstuvwxyz012345X", "abcdefghijklmnopqrstuvwxyz012345Y");
    int erros_mira = erros - erros_antes;
    int clm[PERS_MISTURA] = { -1, -1, -1, -1, -1 };
    if (Personagem_Importado()) Personagem_ClipesMistura(clm);
    snprintf(msg, (size_t)max,
             "pesos certos (%d erros); andando: o andar puro em %d quadros (%d misturados), parando: o parado puro em %d (%d misturados); em curva inclinou %.1f graus (maximo %.1f) e voltou a 0 em %d quadros; %s (media a %.6f); "
             "correr (%d erros): a 6 m/s correr %.3f, a 4,5 m/s correr %.3f e andar %.3f, passo de %.4f m; mira (%d erros): lado esquerdo %.3f e direito %.3f com o corpo em %.3f, sem a mira lado %.4f e o corpo em %.3f; clipes da mistura: correr %d, esquerdo %d, direito %d",
             erros_pesos, ate_andar, misturou, ate_parar, misturou2, (double)(inclinou * 57.29578f), (double)(inclina_max * 57.29578f), ate_zero,
             imp ? "o importado: 1 peso = a pose de antes, meio a meio = a media" : "sem personagem importado (o boneco)", (double)pior_media, erros_correr,
             (double)corre_puro, (double)corre_meio, (double)anda_meio, (double)passo_corre, erros_mira, (double)lado_esq, (double)lado_dir, (double)yaw_mira,
             (double)sem_mira_lado, (double)sem_mira_yaw, clm[PERS_CORRER], clm[PERS_LADO_ESQ], clm[PERS_LADO_DIR]);
    return erros == 0;
}
