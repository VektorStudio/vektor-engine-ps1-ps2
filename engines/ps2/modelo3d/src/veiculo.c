/*
 * MV1: o veículo (veiculo.h tem a explicação, as unidades e o custo).
 */
#include <math.h>
#include <stdio.h>
#include <string.h>
#include "veiculo.h"

#define SUBPASSOS 2
#define QUADRO (1.0f / 60.0f)
#define PI_F 3.14159265f
#define PNEU_GRAUS 16.0f
#define CANTOS_PASSADAS 4

static void Soma(float *a, const float *b, float k) { a[0] += b[0] * k; a[1] += b[1] * k; a[2] += b[2] * k; }
static float Ponto(const float *a, const float *b) { return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]; }
static void Cruz(const float *a, const float *b, float *o)
{
    float x = a[1] * b[2] - a[2] * b[1], y = a[2] * b[0] - a[0] * b[2], z = a[0] * b[1] - a[1] * b[0];
    o[0] = x; o[1] = y; o[2] = z;
}
static void Normal(float *a)
{
    float n = sqrtf(Ponto(a, a));
    if (n > 1e-6f) { a[0] /= n; a[1] /= n; a[2] /= n; }
}
static float Sinal(float x) { return x > 0.0f ? 1.0f : (x < 0.0f ? -1.0f : 0.0f); }

/* A tabela de n pontos iguais de 0 a 1 (t fora: a ponta). */
static float Tabela(const float *t, int n, float x)
{
    if (x <= 0.0f) return t[0];
    float f = x * (float)(n - 1);
    int i = (int)f;
    if (i >= n - 1) return t[n - 1];
    return t[i] + (t[i + 1] - t[i]) * (f - (float)i);
}

void Veiculo_Iniciar(Veiculo *v, const VeiculoParams *p, float x, float y, float z, float rumo)
{
    memset(v, 0, sizeof *v);
    v->pos[0] = x; v->pos[1] = y; v->pos[2] = z;
    float s = sinf(rumo), c = cosf(rumo);
    v->rot[0] = c;  v->rot[1] = 0.0f; v->rot[2] = -s; /* o lado (a direita) */
    v->rot[3] = 0.0f; v->rot[4] = 1.0f; v->rot[5] = 0.0f; /* para cima */
    v->rot[6] = s;  v->rot[7] = 0.0f; v->rot[8] = c;  /* a frente */
    v->rpm = p->rpm_lenta;
    float m = p->massa, L = p->comprimento, W = p->largura, H = p->altura;
    v->inercia[0] = m * (H * H + L * L) / 12.0f; /* em volta do lado (arfagem) */
    v->inercia[1] = m * (W * W + L * L) / 12.0f; /* em volta do para cima (o giro) */
    v->inercia[2] = m * (W * W + H * H) / 12.0f; /* em volta da frente (rolagem) */
}

float Veiculo_Velocidade(const Veiculo *v) { return Ponto(v->vel, v->rot + 6); }
float Veiculo_Rumo(const Veiculo *v) { return atan2f(v->rot[6], v->rot[8]); }

/* A relação total de agora (a marcha ou a ré vezes o diferencial). */
static float Relacao(const Veiculo *v, const VeiculoParams *p, const VeiculoControle *c)
{
    return (c->re ? p->relacao_re : p->relacao[v->marcha]) * p->diferencial;
}

/* A força do motor nas rodas de trás (as duas juntas, N; + = para a frente) e a rotação. */
static float Motor(Veiculo *v, const VeiculoParams *p, const VeiculoControle *c)
{
    float total = Relacao(v, p, c);
    float rpm = fabsf(Veiculo_Velocidade(v)) / p->raio_roda * total * (60.0f / (2.0f * PI_F));
    if (rpm < p->rpm_lenta) rpm = p->rpm_lenta; /* a embreagem patina abaixo da lenta */
    v->rpm = rpm;
    if (rpm >= p->rpm_max || c->acelerador <= 0.0f) return 0.0f; /* o corte */
    float torque = c->acelerador * p->torque_max * Tabela(p->torque, VEICULO_TORQUE_PONTOS, rpm / p->rpm_max);
    float f = torque * total * p->eficiencia / p->raio_roda;
    return c->re ? -f : f;
}

static float Altura(const VeiculoMundo *m, float x, float z)
{
    return m && m->chao ? m->chao(x, z, m->u) : 0.0f;
}

/* O inverso da inércia (no corpo, a diagonal da caixa) aplicado a um vetor do mundo. */
static void InvI(const Veiculo *v, const float *w, float *o)
{
    const float *lado = v->rot, *cima = v->rot + 3, *frente = v->rot + 6;
    float a = Ponto(w, lado) / v->inercia[0], b = Ponto(w, cima) / v->inercia[1], c = Ponto(w, frente) / v->inercia[2];
    for (int k = 0; k < 3; k++) o[k] = lado[k] * a + cima[k] * b + frente[k] * c;
}

/* O impulso de corpo rígido de um canto (r a partir do centro de massa) contra a superfície de normal n: a restituição
 * só acima de 1 m/s de encontro (abaixo, o carro assenta sem pular) e o atrito de deslize. Devolve o impulso da normal. */
static float Impulso(Veiculo *v, const VeiculoParams *p, const float *r, const float *n)
{
    float vr[3], t[3], rn[3], q[3];
    Cruz(v->giro, r, vr);
    Soma(vr, v->vel, 1.0f);
    float vn = Ponto(vr, n);
    if (vn >= 0.0f) return 0.0f;
    float e = vn < -1.0f ? p->restituicao : 0.0f;
    Cruz(r, n, rn);
    InvI(v, rn, t);
    Cruz(t, r, q);
    float j = -(1.0f + e) * vn / (1.0f / p->massa + Ponto(n, q));
    Soma(v->vel, n, j / p->massa);
    Soma(v->giro, t, j);
    /* o atrito: contra o deslize na superfície, no máximo atrito_deslize vezes o impulso da normal */
    Cruz(v->giro, r, vr);
    Soma(vr, v->vel, 1.0f);
    float vn2 = Ponto(vr, n), td[3] = { vr[0] - n[0] * vn2, vr[1] - n[1] * vn2, vr[2] - n[2] * vn2 };
    float vt = sqrtf(Ponto(td, td));
    if (vt > 1e-4f) {
        td[0] /= -vt; td[1] /= -vt; td[2] /= -vt;
        Cruz(r, td, rn);
        InvI(v, rn, t);
        Cruz(t, r, q);
        float jt = vt / (1.0f / p->massa + Ponto(td, q)), lim = p->atrito_deslize * j;
        if (jt > lim) jt = lim;
        Soma(v->vel, td, jt / p->massa);
        Soma(v->giro, t, jt);
    }
    return j;
}

/* Os 8 cantos da caixa do corpo contra o chão e as caixas do mundo; empurra o carro para fora uma vez por superfície. */
static void Cantos(Veiculo *v, const VeiculoParams *p, const VeiculoMundo *m)
{
    static const float cima_n[3] = { 0.0f, 1.0f, 0.0f };
    const float *lado = v->rot, *cima = v->rot + 3, *frente = v->rot + 6;
    float total = 0.0f, pen_chao = 0.0f;
    /* as passadas repetidas (CANTOS_PASSADAS): o impulso de um canto muda o giro e a velocidade dos outros; numa passada
     * só, o carro parado sobre o teto treme */
    for (int it = 0; it < CANTOS_PASSADAS; it++)
    for (int k = 0; k < 8; k++) {
        float lx = (k & 1) ? p->largura * 0.5f : -p->largura * 0.5f, ly = (k & 2) ? p->altura - p->montagem : -p->montagem;
        float lz = (k & 4) ? p->comprimento * 0.5f : -p->comprimento * 0.5f;
        float r[3] = { 0.0f, 0.0f, 0.0f };
        Soma(r, lado, lx); Soma(r, cima, ly); Soma(r, frente, lz);
        float c[3] = { v->pos[0] + r[0], v->pos[1] + r[1], v->pos[2] + r[2] };
        float pen = Altura(m, c[0], c[2]) - c[1];
        if (pen > 0.0f) {
            total += Impulso(v, p, r, cima_n);
            if (pen > pen_chao) pen_chao = pen;
        }
    }
    v->pos[1] += pen_chao;
    for (int b = 0; m && b < m->n; b++) {
        const VeiculoCaixa *cx = &m->caixas[b];
        float pen_max = 0.0f, nm[3] = { 0.0f, 0.0f, 0.0f };
        for (int it = 0; it < CANTOS_PASSADAS; it++)
        for (int k = 0; k < 8; k++) {
            float lx = (k & 1) ? p->largura * 0.5f : -p->largura * 0.5f, ly = (k & 2) ? p->altura - p->montagem : -p->montagem;
            float lz = (k & 4) ? p->comprimento * 0.5f : -p->comprimento * 0.5f;
            float r[3] = { 0.0f, 0.0f, 0.0f };
            Soma(r, lado, lx); Soma(r, cima, ly); Soma(r, frente, lz);
            float c[3] = { v->pos[0] + r[0], v->pos[1] + r[1], v->pos[2] + r[2] };
            if (c[0] <= cx->min[0] || c[0] >= cx->max[0] || c[1] <= cx->min[1] || c[1] >= cx->max[1] || c[2] <= cx->min[2] || c[2] >= cx->max[2])
                continue;
            /* a saída mais curta: o eixo e o lado da caixa mais perto do canto */
            float d[6] = { c[0] - cx->min[0], cx->max[0] - c[0], c[1] - cx->min[1], cx->max[1] - c[1], c[2] - cx->min[2], cx->max[2] - c[2] };
            int a = 0;
            for (int i = 1; i < 6; i++) if (d[i] < d[a]) a = i;
            float n[3] = { 0.0f, 0.0f, 0.0f };
            n[a / 2] = (a & 1) ? 1.0f : -1.0f;
            total += Impulso(v, p, r, n);
            if (d[a] > pen_max) { pen_max = d[a]; nm[0] = n[0]; nm[1] = n[1]; nm[2] = n[2]; }
        }
        Soma(v->pos, nm, pen_max);
    }
    if (total > v->impulso) v->impulso = total;
    if (total > p->dano_limiar && p->dano_total > 0.0f) {
        v->dano += (total - p->dano_limiar) / p->dano_total;
        if (v->dano > 1.0f) v->dano = 1.0f;
    }
}

void Veiculo_Desvirar(Veiculo *v, const VeiculoParams *p, const VeiculoMundo *m)
{
    float f[3] = { v->rot[6], 0.0f, v->rot[8] };
    if (Ponto(f, f) < 0.01f) { f[0] = -v->rot[2]; f[2] = v->rot[0]; } /* de nariz para cima ou para baixo: pelo lado */
    Normal(f);
    v->rot[6] = f[0]; v->rot[7] = 0.0f; v->rot[8] = f[2];
    v->rot[3] = 0.0f; v->rot[4] = 1.0f; v->rot[5] = 0.0f;
    v->rot[0] = f[2]; v->rot[1] = 0.0f; v->rot[2] = -f[0];
    v->pos[1] = Altura(m, v->pos[0], v->pos[2]) + p->montagem + p->raio_roda + p->curso;
    memset(v->vel, 0, sizeof v->vel);
    memset(v->giro, 0, sizeof v->giro);
    memset(v->comp, 0, sizeof v->comp);
    v->quadros_tombado = 0;
    v->tombado = 0;
}

static void Subpasso(Veiculo *v, const VeiculoParams *p, const VeiculoControle *c, const VeiculoMundo *mundo, float dt)
{
    const float *lado = v->rot, *cima = v->rot + 3, *frente = v->rot + 6;
    float F[3] = { 0.0f, -p->massa * VEICULO_G, 0.0f }, T[3] = { 0.0f, 0.0f, 0.0f };
    float m4 = p->massa * 0.25f;
    float motor = Motor(v, p, c);
    float delta = c->volante * p->volante_max;
    float sd = sinf(delta), cd = cosf(delta);
    int ip = 0; /* o pico da tabela do pneu (a deriva, de 0 a 1, em que o pneu agarra mais) */
    for (int k = 1; k < VEICULO_PNEU_PONTOS; k++) if (p->pneu[k] > p->pneu[ip]) ip = k;
    float pico = (float)ip / (float)(VEICULO_PNEU_PONTOS - 1);
    for (int i = 0; i < VEICULO_RODAS; i++) {
        int tras = i >= 2;
        float lx = (i & 1) ? p->bitola * 0.5f : -p->bitola * 0.5f, ly = -p->montagem, lz = tras ? -p->eixo_tras : p->eixo_frente;
        float mw[3] = { v->pos[0], v->pos[1], v->pos[2] };
        Soma(mw, lado, lx); Soma(mw, cima, ly); Soma(mw, frente, lz);
        v->no_chao[i] = 0;
        v->carga[i] = 0.0f;
        if (cima[1] < 0.2f) { v->comp[i] = 0.0f; continue; } /* tombado: as rodas não alcançam o chão */
        float h = Altura(mundo, mw[0], mw[2]);
        float t = (mw[1] - h) / cima[1];                       /* do ponto de montagem ao chão, pelo eixo da mola */
        float x = p->curso + p->raio_roda - t;                 /* o quanto a mola encolheu */
        if (x <= 0.0f) { v->comp[i] = 0.0f; continue; }
        float xdot = (x - v->comp[i]) / dt;
        v->comp[i] = x;
        float fs = p->mola * (x < p->curso ? x : p->curso) + p->amortecedor * xdot;
        if (x > p->curso) fs += 10.0f * p->mola * (x - p->curso); /* o batente */
        if (fs <= 0.0f) continue;                              /* a mola não puxa a roda para o chão */
        v->no_chao[i] = 1;
        v->carga[i] = fs;
        float pc[3] = { mw[0], mw[1], mw[2] }, r[3], w[3];
        Soma(pc, cima, -t);
        r[0] = pc[0] - v->pos[0]; r[1] = pc[1] - v->pos[1]; r[2] = pc[2] - v->pos[2];
        float Fm[3] = { 0.0f, fs, 0.0f }; /* o chão empurra pela normal dele (o plano): pelo eixo da mola, o carro inclinado andaria sozinho */
        Soma(F, Fm, 1.0f);
        Cruz(r, Fm, w);
        Soma(T, w, 1.0f);
        /* o pneu: a frente e o lado da roda no plano do chão (as da frente viradas pelo volante) */
        float fr[3] = { frente[0], 0.0f, frente[2] };
        if (!tras) { fr[0] = frente[0] * cd + lado[0] * sd; fr[2] = frente[2] * cd + lado[2] * sd; }
        Normal(fr);
        float ld[3] = { fr[2], 0.0f, -fr[0] };
        float vc[3];
        Cruz(v->giro, r, vc);
        Soma(vc, v->vel, 1.0f);
        float vl = Ponto(vc, fr), vt = Ponto(vc, ld);
        float lim = p->atrito * fs, fx = 0.0f, fy = 0.0f;
        int travada = tras && c->freio_mao;
        if (travada) { /* a roda parada: desliza contra o movimento, nas duas direções */
            float vel = sqrtf(vl * vl + vt * vt), fd = p->atrito_deslize * fs;
            if (vel > 0.05f) { fx = -fd * vl / vel; fy = -fd * vt / vel; v->escorregando = 1; }
            else { fx = -vl * m4 / dt; fy = -vt * m4 / dt; }
        } else {
            if (tras) fx += motor * 0.5f;
            float fb = c->freio * p->freio_max * 0.5f * (tras ? 1.0f - p->freio_frente : p->freio_frente);
            float ret = fb + (fabsf(vl) > 0.05f ? p->rolamento * 0.25f : 0.0f);
            float para = -vl * m4 / dt; /* o que pararia a roda neste subpasso: o freio nunca passa disso */
            fx += fabsf(para) < ret ? para : -Sinal(vl) * ret;
            float alfa = atan2f(fabsf(vt), fabsf(vl) > 1.0f ? fabsf(vl) : 1.0f) * (180.0f / PI_F) / PNEU_GRAUS;
            if (alfa > pico) v->escorregando = 1; /* passou do pico da tabela: o pneu já desliza de lado */
            float lat = lim * Tabela(p->pneu, VEICULO_PNEU_PONTOS, alfa), segura = fabsf(vt) * m4 / dt;
            fy = -Sinal(vt) * (lat < segura ? lat : segura);
            float mag = sqrtf(fx * fx + fy * fy);
            if (mag > lim && mag > 0.0f) { fx *= lim / mag; fy *= lim / mag; v->escorregando = 1; }
        }
        float Fp[3] = { fr[0] * fx + ld[0] * fy, 0.0f, fr[2] * fx + ld[2] * fy };
        Soma(F, Fp, 1.0f);
        Cruz(r, Fp, w);
        Soma(T, w, 1.0f);
    }
    float rapidez = sqrtf(Ponto(v->vel, v->vel));
    Soma(F, v->vel, -p->arrasto * rapidez);
    /* a translação e o giro (Euler semi-implícito), o giro no corpo com a inércia da caixa */
    Soma(v->vel, F, dt / p->massa);
    Soma(v->pos, v->vel, dt);
    float tb[3] = { Ponto(T, lado), Ponto(T, cima), Ponto(T, frente) };
    float wb[3] = { Ponto(v->giro, lado), Ponto(v->giro, cima), Ponto(v->giro, frente) };
    float iw[3] = { v->inercia[0] * wb[0], v->inercia[1] * wb[1], v->inercia[2] * wb[2] }, gir[3];
    Cruz(wb, iw, gir);
    for (int k = 0; k < 3; k++) wb[k] += (tb[k] - gir[k]) / v->inercia[k] * dt;
    for (int k = 0; k < 3; k++) v->giro[k] = lado[k] * wb[0] + cima[k] * wb[1] + frente[k] * wb[2];
    float d[3];
    for (int col = 0; col < 3; col++) {
        Cruz(v->giro, v->rot + col * 3, d);
        Soma(v->rot + col * 3, d, dt);
    }
    /* de volta a ortonormal: a frente, o lado = cima x frente, o cima = frente x lado */
    Normal(v->rot + 6);
    Cruz(v->rot + 3, v->rot + 6, v->rot);
    Normal(v->rot);
    Cruz(v->rot + 6, v->rot, v->rot + 3);
    Cantos(v, p, mundo);
}

void Veiculo_Passo(Veiculo *v, const VeiculoParams *p, const VeiculoControle *c, const VeiculoMundo *m)
{
    float v0[3] = { v->vel[0], v->vel[1], v->vel[2] };
    v->escorregando = 0;
    v->impulso = 0.0f;
    for (int s = 0; s < SUBPASSOS; s++) Subpasso(v, p, c, m, QUADRO / SUBPASSOS);
    int alguma = v->no_chao[0] | v->no_chao[1] | v->no_chao[2] | v->no_chao[3];
    v->quadros_tombado = (v->rot[4] < 0.3f && !alguma) ? v->quadros_tombado + 1 : 0;
    v->tombado = v->quadros_tombado >= 30;
    float a[3] = { (v->vel[0] - v0[0]) / QUADRO, (v->vel[1] - v0[1]) / QUADRO, (v->vel[2] - v0[2]) / QUADRO };
    v->acel_lado = Ponto(a, v->rot);
    v->acel_frente = Ponto(a, v->rot + 6);
    /* a troca automática, uma vez por quadro (sem ir e voltar no mesmo quadro) */
    if (!c->re) {
        if (v->rpm > p->rpm_sobe && v->marcha < p->marchas - 1) v->marcha++;
        else if (v->rpm < p->rpm_desce && v->marcha > 0) v->marcha--;
    }
}

/* ------------------------------------------------------------------ o autoteste (VEICULOTEST) */

/* os números de TESTE (não são de um carro de verdade: a engine não traz carro; o jogo põe os dele) */
static const VeiculoParams s_teste = {
    .massa = 1200.0f, .comprimento = 4.4f, .largura = 1.8f, .altura = 1.4f, .eixo_frente = 1.2f, .eixo_tras = 1.4f,
    .bitola = 1.5f, .montagem = 0.2f, .raio_roda = 0.3f, .mola = 30000.0f, .amortecedor = 3000.0f, .curso = 0.15f,
    .atrito = 1.0f, .atrito_deslize = 0.7f, .pneu = { 0.0f, 0.35f, 0.65f, 0.85f, 0.97f, 1.0f, 0.98f, 0.95f },
    .torque_max = 200.0f, .torque = { 0.6f, 0.75f, 0.88f, 0.97f, 1.0f, 0.97f, 0.9f, 0.8f },
    .rpm_lenta = 900.0f, .rpm_max = 6500.0f, .rpm_sobe = 6000.0f, .rpm_desce = 2500.0f, .marchas = 5,
    .relacao = { 3.5f, 2.1f, 1.4f, 1.0f, 0.8f }, .relacao_re = 3.3f, .diferencial = 3.9f, .eficiencia = 0.85f,
    .freio_max = 20000.0f, .freio_frente = 0.6f, .volante_max = 0.6f, .arrasto = 0.0f, .rolamento = 0.0f,
    .restituicao = 0.3f, .dano_limiar = 6000.0f, .dano_total = 30000.0f,
};

static void Rodar(Veiculo *v, const VeiculoParams *p, const VeiculoControle *c, int quadros)
{
    for (int i = 0; i < quadros; i++) Veiculo_Passo(v, p, c, 0);
}

/* O carro assentado no plano (2 s parado). */
static void Assentado(Veiculo *v, const VeiculoParams *p)
{
    static const VeiculoControle nada = { 0 };
    Veiculo_Iniciar(v, p, 0.0f, p->montagem + p->raio_roda + p->curso, 0.0f, 0.0f);
    Rodar(v, p, &nada, 120);
}

/* Freia a partir de v0 m/s em linha reta; devolve os metros até parar. */
static float Parada(const VeiculoParams *p, float v0)
{
    Veiculo v;
    Assentado(&v, p);
    float z0 = v.pos[2];
    v.vel[2] = v0;
    VeiculoControle c = { .freio = 1.0f };
    for (int i = 0; i < 60 * 30 && Veiculo_Velocidade(&v) > 0.02f; i++) Veiculo_Passo(&v, p, &c, 0);
    return v.pos[2] - z0;
}

int Veiculo_Teste(char *msg, int max)
{
    const VeiculoParams *p = &s_teste;
    float mg = p->massa * VEICULO_G;
    /* 1. parado: as molas seguram m·g, dividido pelos eixos como a alavanca manda; nada anda */
    Veiculo v;
    Assentado(&v, p);
    float soma = v.carga[0] + v.carga[1] + v.carga[2] + v.carga[3], frente = (v.carga[0] + v.carga[1]) / soma;
    float frente_conta = p->eixo_tras / (p->eixo_frente + p->eixo_tras);
    float anda = sqrtf(Ponto(v.vel, v.vel));
    int ok1 = fabsf(soma - mg) < mg * 0.01f && fabsf(frente - frente_conta) < 0.02f && anda < 0.02f;
    /* 2. a parada: com o freio acima do pneu, o limite é o atrito: v²/(2·mu·g); com o freio fraco, v²/(2·F/m) */
    float d_pneu = Parada(p, 20.0f), d_pneu_conta = 20.0f * 20.0f / (2.0f * p->atrito * VEICULO_G);
    VeiculoParams fraco = *p;
    fraco.freio_max = 6000.0f;
    float d_fraco = Parada(&fraco, 20.0f), d_fraco_conta = 20.0f * 20.0f / (2.0f * fraco.freio_max / p->massa);
    int ok2 = fabsf(d_pneu - d_pneu_conta) < d_pneu_conta * 0.08f && fabsf(d_fraco - d_fraco_conta) < d_fraco_conta * 0.05f;
    /* 3. a curva: o volante para a direita vira para a direita; pouco volante, sem escorregar e a aceleração do lado = v·giro;
     * o volante todo a 25 m/s escorrega e nunca passa de mu·g */
    Assentado(&v, p);
    v.vel[2] = 15.0f;
    VeiculoControle pouco = { .volante = 0.05f }; /* 1,7 grau nas rodas: uns 0,25 g, longe do limite */
    Rodar(&v, p, &pouco, 90);
    float rumo = Veiculo_Rumo(&v), vel = Veiculo_Velocidade(&v), giro = Ponto(v.giro, v.rot + 3), lado = v.acel_lado;
    int ok3a = rumo > 0.05f && !v.escorregando && fabsf(lado - vel * giro) < 0.5f && lado > 0.5f;
    Assentado(&v, p);
    v.vel[2] = 25.0f;
    VeiculoControle tudo = { .volante = 1.0f };
    float lado_max = 0.0f;
    int escorregou = 0;
    for (int i = 0; i < 180; i++) {
        Veiculo_Passo(&v, p, &tudo, 0);
        if (fabsf(v.acel_lado) > lado_max) lado_max = fabsf(v.acel_lado);
        escorregou |= v.escorregando;
    }
    int ok3 = ok3a && escorregou && lado_max <= p->atrito * VEICULO_G * 1.05f && lado_max > p->atrito * VEICULO_G * 0.7f;
    /* 4. o motor: meio acelerador parado, na 1ª e na lenta: a = (0,5·T(lenta)·relação·eficiência/raio)/m */
    Assentado(&v, p);
    VeiculoControle meio = { .acelerador = 0.5f };
    float v_antes = Veiculo_Velocidade(&v);
    Rodar(&v, p, &meio, 10);
    float a_medida = (Veiculo_Velocidade(&v) - v_antes) / (10.0f * QUADRO);
    float f_conta = 0.5f * p->torque_max * Tabela(p->torque, VEICULO_TORQUE_PONTOS, p->rpm_lenta / p->rpm_max) *
                    p->relacao[0] * p->diferencial * p->eficiencia / p->raio_roda;
    float a_conta = f_conta / p->massa;
    VeiculoControle todo = { .acelerador = 1.0f };
    Assentado(&v, p);
    float rpm_maior = 0.0f;
    for (int i = 0; i < 60 * 20; i++) {
        Veiculo_Passo(&v, p, &todo, 0);
        if (v.rpm > rpm_maior) rpm_maior = v.rpm;
    }
    int marcha_fim = v.marcha;
    int ok4 = fabsf(a_medida - a_conta) < a_conta * 0.03f && marcha_fim >= 3 && rpm_maior <= p->rpm_max + 1.0f;
    /* 5. o freio de mão na curva: a traseira escorrega (o carro anda mais de lado) e o carro perde velocidade mais rápido */
    float desliza[2], vfim[2];
    for (int k = 0; k < 2; k++) {
        Assentado(&v, p);
        v.vel[2] = 15.0f;
        VeiculoControle cm = { .volante = 0.3f, .freio_mao = k };
        Rodar(&v, p, &cm, 45);
        float vt = Ponto(v.vel, v.rot), vf = Ponto(v.vel, v.rot + 6);
        desliza[k] = fabsf(atan2f(vt, fabsf(vf)));
        vfim[k] = sqrtf(Ponto(v.vel, v.vel));
    }
    int ok5 = desliza[1] > desliza[0] * 1.5f && vfim[1] < vfim[0];
    /* 6. a repetição: a mesma entrada, o mesmo carro, byte a byte */
    Veiculo a, b;
    for (int k = 0; k < 2; k++) {
        Veiculo *x = k ? &b : &a;
        Assentado(x, p);
        VeiculoControle cc = { .acelerador = 1.0f, .volante = 0.4f };
        Rodar(x, p, &cc, 200);
        cc.freio_mao = 1;
        Rodar(x, p, &cc, 30);
    }
    int ok6 = memcmp(&a, &b, sizeof a) == 0;
    snprintf(msg, (size_t)max, "parado: %.0f N nas molas (m.g %.0f), %.1f%% na frente (conta %.1f%%) %s; parada de 20 m/s no pneu %.1f m "
             "(v2/2mug %.1f) e no freio fraco %.1f m (conta %.1f) %s; curva: rumo %.2f, lateral %.2f = v.giro %.2f, no limite %.2f m/s2 "
             "(mu.g %.2f) %s; motor: %.3f m/s2 (conta %.3f), marcha %d, rpm ate %.0f %s; freio de mao: de lado %.3f contra %.3f rad, "
             "%.1f contra %.1f m/s %s; repete %s",
             (double)soma, (double)mg, (double)(frente * 100.0f), (double)(frente_conta * 100.0f), ok1 ? "ok" : "NAO",
             (double)d_pneu, (double)d_pneu_conta, (double)d_fraco, (double)d_fraco_conta, ok2 ? "ok" : "NAO",
             (double)rumo, (double)lado, (double)(vel * giro), (double)lado_max, (double)(p->atrito * VEICULO_G),
             ok3 ? "ok" : "NAO", (double)a_medida, (double)a_conta, marcha_fim + 1, (double)rpm_maior, ok4 ? "ok" : "NAO",
             (double)desliza[1], (double)desliza[0], (double)vfim[1], (double)vfim[0], ok5 ? "ok" : "NAO", ok6 ? "ok" : "NAO");
    return ok1 && ok2 && ok3 && ok4 && ok5 && ok6;
}

/* De frente contra uma parede 3 m à frente, a v m/s: o impulso medido, a velocidade depois e o dano. */
static void Parede(float v0, float *impulso, float *depois, float *dano)
{
    const VeiculoParams *p = &s_teste;
    static const VeiculoCaixa parede = { { -5.0f, 0.0f, 6.0f }, { 5.0f, 3.0f, 7.0f } };
    const VeiculoMundo m = { 0, 0, &parede, 1 };
    static const VeiculoControle nada = { 0 };
    Veiculo v;
    Assentado(&v, p);
    v.vel[2] = v0;
    *impulso = 0.0f;
    float antes = v0;
    for (int i = 0; i < 120; i++) {
        float vz = v.vel[2];
        Veiculo_Passo(&v, p, &nada, &m);
        if (v.impulso > *impulso) { *impulso = v.impulso; antes = vz; }
    }
    *depois = v.vel[2];
    *dano = v.dano;
    (void)antes;
}

int Veiculo_TesteBatida(char *msg, int max)
{
    const VeiculoParams *p = &s_teste;
    static const VeiculoControle nada = { 0 };
    /* 1. a batida na parede: o impulso total é o que muda o momento, m·(v antes + v depois), e volta no máximo e·v;
     * devagar (3 m/s) não estraga; a 15 m/s estraga, e o dano é a conta (impulso - limiar) / total */
    float j3, d3, dn3, j15, d15, dn15;
    Parede(3.0f, &j3, &d3, &dn3);
    Parede(15.0f, &j15, &d15, &dn15);
    float conta15 = p->massa * (15.0f - d15); /* o momento: o impulso da parede é o que mudou a velocidade */
    float dano_conta = (j15 - p->dano_limiar) / p->dano_total;
    int ok1 = dn3 == 0.0f && j3 < p->dano_limiar && fabsf(dn15 - dano_conta) < 0.02f && fabsf(j15 - conta15) < conta15 * 0.06f &&
              d15 <= 0.0f && -d15 <= p->restituicao * 15.0f * 1.2f + 0.3f;
    /* 2. capotar: o giro de rolagem forte (8 rad/s) vira o carro; o fraco (1 rad/s) ele volta para as rodas */
    Veiculo v;
    int virou = 0;
    Assentado(&v, p);
    Soma(v.giro, v.rot + 6, 8.0f);
    for (int i = 0; i < 180; i++) { Veiculo_Passo(&v, p, &nada, 0); if (v.rot[4] < 0.0f) virou = 1; }
    int virou_fraco = 0;
    Assentado(&v, p);
    Soma(v.giro, v.rot + 6, 1.0f);
    for (int i = 0; i < 180; i++) { Veiculo_Passo(&v, p, &nada, 0); if (v.rot[4] < 0.5f) virou_fraco = 1; }
    int rodas = v.no_chao[0] + v.no_chao[1] + v.no_chao[2] + v.no_chao[3];
    int ok2 = virou && !virou_fraco && rodas == 4;
    /* 3. de teto no chão: cai de 1,5 m de cabeça para baixo, para em cima do teto (o centro de massa à altura do teto) e fica
     * tombado; desvirado, assenta nas 4 rodas com as molas segurando m·g */
    Veiculo_Iniciar(&v, p, 0.0f, 1.5f, 0.0f, 0.0f);
    for (int k = 0; k < 6; k++) v.rot[k] = -v.rot[k]; /* meia volta em torno da frente: o lado e o cima trocam de sinal */
    for (int i = 0; i < 180; i++) Veiculo_Passo(&v, p, &nada, 0);
    float y_teto = v.pos[1], anda = sqrtf(Ponto(v.vel, v.vel));
    int tombado = v.tombado;
    Veiculo_Desvirar(&v, p, 0);
    for (int i = 0; i < 120; i++) Veiculo_Passo(&v, p, &nada, 0);
    float soma = v.carga[0] + v.carga[1] + v.carga[2] + v.carga[3], mg = p->massa * VEICULO_G;
    int ok3 = tombado && fabsf(y_teto - (p->altura - p->montagem)) < 0.05f && anda < 0.05f && !v.tombado &&
              fabsf(soma - mg) < mg * 0.01f && v.rot[4] > 0.999f;
    snprintf(msg, (size_t)max, "parede a 3 m/s: %.0f N.s, dano %.3f; a 15 m/s: %.0f N.s (m.(v antes - v depois) %.0f), volta a %.2f m/s, dano %.3f (conta %.3f) %s; "
             "rolagem de 8 rad/s %s, de 1 rad/s %s com %d rodas no chao %s; de teto: o centro a %.3f m (teto %.3f), parado %.3f m/s, tombado %d; "
             "desvirado: %.0f N nas molas (m.g %.0f) %s",
             (double)j3, (double)dn3, (double)j15, (double)conta15, (double)d15, (double)dn15, (double)dano_conta, ok1 ? "ok" : "NAO",
             virou ? "capotou" : "NAO capotou", virou_fraco ? "virou" : "voltou", rodas, ok2 ? "ok" : "NAO", (double)y_teto,
             (double)(p->altura - p->montagem), (double)anda, tombado, (double)soma, (double)mg, ok3 ? "ok" : "NAO");
    return ok1 && ok2 && ok3;
}

/* ------------------------------------------------------------------ MV2: entrar, dirigir e a câmera que segue */

void Veiculo_Porta(const Veiculo *v, const VeiculoParams *p, float *porta)
{
    float fora = p->largura * 0.5f + VEICULO_PORTA_FORA;
    porta[0] = v->pos[0] - v->rot[0] * fora;
    porta[1] = v->pos[1];
    porta[2] = v->pos[2] - v->rot[2] * fora;
}

int Veiculo_PodeEntrar(const Veiculo *v, const VeiculoParams *p, const float *j)
{
    float porta[3];
    Veiculo_Porta(v, p, porta);
    float dx = j[0] - porta[0], dz = j[2] - porta[2];
    return dx * dx + dz * dz <= VEICULO_PORTA_RAIO * VEICULO_PORTA_RAIO && Ponto(v->vel, v->vel) <= VEICULO_ENTRA_VEL * VEICULO_ENTRA_VEL
           && !v->tombado;
}

void Veiculo_Saida(const Veiculo *v, const VeiculoParams *p, const VeiculoMundo *m, float *j)
{
    Veiculo_Porta(v, p, j);
    j[1] = Altura(m, j[0], j[2]);
}

void Veiculo_DoControle(const Veiculo *v, const ControleEstado *e, VeiculoControle *c)
{
    float r2 = e->pressao[CTRL_P_R2] / 255.0f, l2 = e->pressao[CTRL_P_L2] / 255.0f, s = Veiculo_Velocidade(v);
    c->volante = e->lx;
    c->freio_mao = e->pressao[CTRL_P_R1] > 127;
    /* andando para a frente, L2 freia; para trás, R2 freia; quase parado, o pedal mais fundo escolhe o sentido */
    int re = s < -0.5f || (s <= 0.5f && l2 > r2);
    c->re = re;
    c->acelerador = re ? l2 : r2;
    c->freio = s > 0.5f ? l2 : (s < -0.5f ? r2 : 0.0f);
}

static float Volta(float a)
{
    while (a > PI_F) a -= 2.0f * PI_F;
    while (a < -PI_F) a += 2.0f * PI_F;
    return a;
}

float Veiculo_CameraYaw(const Veiculo *v, float yaw_antes)
{
    return Volta(yaw_antes + Volta(Veiculo_Rumo(v) + PI_F - yaw_antes) * VEICULO_CAMERA_SEGUE);
}

int Veiculo_TesteEntra(char *msg, int max)
{
    const VeiculoParams *p = &s_teste;
    Veiculo v;
    Assentado(&v, p);
    /* 1. a porta: perto entra, longe não, andando não */
    float porta[3], j[3];
    Veiculo_Porta(&v, p, porta);
    j[0] = porta[0] + 0.5f; j[1] = 0.0f; j[2] = porta[2];
    int perto = Veiculo_PodeEntrar(&v, p, j);
    j[0] = porta[0] - 3.0f;
    int longe = Veiculo_PodeEntrar(&v, p, j);
    Veiculo anda = v;
    anda.vel[2] = 5.0f;
    j[0] = porta[0];
    int andando = Veiculo_PodeEntrar(&anda, p, j);
    /* 2. a saída: do lado de fora da lataria (o lado esquerdo) e no chão */
    float sai[3];
    Veiculo_Saida(&v, p, 0, sai);
    float lado = (sai[0] - v.pos[0]) * v.rot[0] + (sai[2] - v.pos[2]) * v.rot[2];
    int ok1 = perto && !longe && !andando && lado < -p->largura * 0.5f && sai[1] == 0.0f;
    /* 3. o controle: R2 anda para a frente; L2 freia e, parado, dá a ré; o analógico vira para a direita; R1 = freio de mão */
    ControleEstado e;
    memset(&e, 0, sizeof e);
    VeiculoControle c;
    e.pressao[CTRL_P_R2] = 255;
    for (int i = 0; i < 120; i++) { Veiculo_DoControle(&v, &e, &c); Veiculo_Passo(&v, p, &c, 0); }
    float frente = Veiculo_Velocidade(&v);
    e.pressao[CTRL_P_R2] = 0;
    e.pressao[CTRL_P_L2] = 255;
    int freou = 0;
    for (int i = 0; i < 600 && Veiculo_Velocidade(&v) > -1.0f; i++) {
        Veiculo_DoControle(&v, &e, &c);
        if (c.freio > 0.0f) freou = 1;
        Veiculo_Passo(&v, p, &c, 0);
    }
    float tras = Veiculo_Velocidade(&v);
    e.pressao[CTRL_P_L2] = 0;
    e.pressao[CTRL_P_R1] = 255;
    Veiculo_DoControle(&v, &e, &c);
    int mao = c.freio_mao;
    Assentado(&v, p);
    e.pressao[CTRL_P_R1] = 0;
    e.pressao[CTRL_P_R2] = 128;
    e.lx = 1.0f;
    float yaw = Veiculo_Rumo(&v) + PI_F;
    for (int i = 0; i < 90; i++) { Veiculo_DoControle(&v, &e, &c); Veiculo_Passo(&v, p, &c, 0); yaw = Veiculo_CameraYaw(&v, yaw); }
    float virou = Veiculo_Rumo(&v);
    /* 4. a câmera: depois da curva, 2 s em linha reta, ela está atrás do carro olhando para onde ele vai */
    e.lx = 0.0f;
    for (int i = 0; i < 120; i++) { Veiculo_DoControle(&v, &e, &c); Veiculo_Passo(&v, p, &c, 0); yaw = Veiculo_CameraYaw(&v, yaw); }
    float r = Veiculo_Rumo(&v), olha = -sinf(yaw) * sinf(r) - cosf(yaw) * cosf(r);
    int ok2 = frente > 2.0f && freou && tras < -1.0f && mao && virou > 0.3f;
    int ok3 = olha > 0.99f;
    snprintf(msg, (size_t)max,
             "porta perto=%d longe=%d andando=%d, sai a %.2f m do centro (lataria %.2f), y=%.2f %s; R2 2 s: %.2f m/s, L2: freou=%d e"
             " a re %.2f m/s, R1 freio de mao=%d, volante a direita: rumo %.2f rad %s; camera: olha %.3f para a frente do carro %s",
             perto, longe, andando, (double)lado, (double)(-p->largura * 0.5f), (double)sai[1], ok1 ? "ok" : "NAO", (double)frente,
             freou, (double)tras, mao, (double)virou, ok2 ? "ok" : "NAO", (double)olha, ok3 ? "ok" : "NAO");
    return ok1 && ok2 && ok3;
}
