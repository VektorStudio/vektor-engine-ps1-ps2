/* As cenas cinematográficas (item 49h): ver cinematica.h. */
#include "cinematica.h"
#include "camada2d.h"
#include "camera.h"
#include "dialogo.h"
#include "entidade.h"
#include "filme3d.h"
#include "musica.h"
#include "voz.h"
#include <math.h>
#include <stdio.h>
#include <string.h>

#define CIN_TELA_L 640
#define CIN_TELA_A 448

typedef struct {
    int id;            /* a entidade; -1 = livre */
    float de[2], ate[2];
    int q0, quadros;   /* o quadro em que começou e quantos dura */
} Andando;

static CinMarca s_m[CIN_MARCAS];
static unsigned char s_feita[CIN_MARCAS];
static int s_n, s_disparadas;
static char s_nome[32];
static int s_tocando, s_acabou, s_q, s_fim_q;
static Andando s_and[CIN_ANDANDO];
static float s_escuro, s_escuro_de, s_escuro_ate;
static int s_escuro_q0, s_escuro_quadros;
static float s_flash, s_flash_de;
static int s_flash_q0, s_flash_quadros;

/* a TV NTSC: 60000/1001 quadros por segundo (59,94), não 60 */
#define CIN_HZ (60000.0f / 1001.0f)

static int Quadros(float seg)
{
    return seg > 0.0f ? (int)(seg * CIN_HZ + 0.5f) : 0;
}

void Cin_Nova(const char *nome)
{
    if (s_tocando) {
        Ent_Roteiro(0);
        C2d_Apagar(CIN_C2D_FAIXA1);
        C2d_Apagar(CIN_C2D_FAIXA2);
    }
    s_tocando = 0;
    s_acabou = 0;
    s_n = 0;
    snprintf(s_nome, sizeof s_nome, "%s", nome ? nome : "");
}

int Cin_Marca(const CinMarca *m)
{
    if (s_n >= CIN_MARCAS || m->tipo < CIN_CAMERA || m->tipo > CIN_FLASH) return 0;
    /* na ordem do tempo (as do mesmo tempo, na ordem em que vieram) */
    int i = s_n++;
    while (i > 0 && s_m[i - 1].t > m->t) {
        s_m[i] = s_m[i - 1];
        i--;
    }
    s_m[i] = *m;
    s_m[i].texto[CIN_TEXTO - 1] = 0;
    s_m[i].voz[sizeof s_m[i].voz - 1] = 0;
    return 1;
}

/* o escuro de agora (a reta do de ao até no tempo pedido) */
static void Escuro(void)
{
    if (s_escuro_quadros > 0) {
        float u = (float)(s_q - s_escuro_q0) / (float)s_escuro_quadros;
        if (u > 1.0f) u = 1.0f;
        s_escuro = s_escuro_de + (s_escuro_ate - s_escuro_de) * u;
    }
    if (s_escuro > 0.5f) C2d_Retangulo(CIN_C2D_ESCURO, 0, 0, CIN_TELA_L, CIN_TELA_A, 0, 0, 0, (int)(s_escuro + 0.5f));
    else C2d_Apagar(CIN_C2D_ESCURO);
}

/* o flash (item 57): o branco do começo some em linha reta até o fim dele */
static void Flash(void)
{
    if (s_flash_quadros > 0) {
        float u = (float)(s_q - s_flash_q0) / (float)s_flash_quadros;
        if (u >= 1.0f) {
            s_flash = 0.0f;
            s_flash_quadros = 0;
        } else {
            s_flash = s_flash_de * (1.0f - u);
        }
    }
    if (s_flash > 0.5f) C2d_Retangulo(CIN_C2D_FLASH, 0, 0, CIN_TELA_L, CIN_TELA_A, 255, 255, 255, (int)(s_flash + 0.5f));
    else C2d_Apagar(CIN_C2D_FLASH);
}

static void Andar(void)
{
    for (int k = 0; k < CIN_ANDANDO; k++) {
        Andando *a = &s_and[k];
        if (a->id < 0) continue;
        Entidade *e = Ent_Pegar(a->id);
        if (!e) {
            a->id = -1;
            continue;
        }
        float u = a->quadros > 0 ? (float)(s_q - a->q0) / (float)a->quadros : 1.0f;
        if (u >= 1.0f) u = 1.0f;
        e->pos[0] = a->de[0] + (a->ate[0] - a->de[0]) * u;
        e->pos[2] = a->de[1] + (a->ate[1] - a->de[1]) * u;
        if (u >= 1.0f) {
            Ent_MudarEstado(a->id, EST_PARADO);
            a->id = -1;
        }
    }
}

/* a marca vale: agora (pular = 0) ou já no fim dela (pular = 1, o Start) */
static void Disparar(const CinMarca *m, int pular)
{
    s_disparadas++;
    switch (m->tipo) {
    case CIN_FALA:
        if (!pular) {
            Dialogo_Legenda(m->texto, Quadros(m->v[0]));
            if (m->voz[0]) Voz_Tocar(m->voz, 100);
        }
        break;
    case CIN_ANDAR: {
        int id = (int)m->v[0];
        Entidade *e = Ent_Pegar(id);
        if (!e) break;
        if (pular) {
            e->pos[0] = m->v[1];
            e->pos[2] = m->v[2];
            Ent_MudarEstado(id, EST_PARADO);
            break;
        }
        int livre = -1;
        for (int k = 0; k < CIN_ANDANDO; k++)
            if (s_and[k].id == id || (livre < 0 && s_and[k].id < 0)) livre = k;
        if (livre < 0) break;
        Andando *a = &s_and[livre];
        a->id = id;
        a->de[0] = e->pos[0];
        a->de[1] = e->pos[2];
        a->ate[0] = m->v[1];
        a->ate[1] = m->v[2];
        a->q0 = s_q;
        a->quadros = Quadros(m->v[3]);
        if (fabsf(a->ate[0] - a->de[0]) + fabsf(a->ate[1] - a->de[1]) > 1e-4f) e->yaw = atan2f(a->ate[0] - a->de[0], a->ate[1] - a->de[1]);
        Ent_MudarEstado(id, EST_PATRULHA); /* o clipe de andar do ator */
        break;
    }
    case CIN_ESTADO:
        Ent_MudarEstado((int)m->v[0], (int)m->v[1]);
        break;
    case CIN_ESCURO:
        s_escuro_de = s_escuro;
        s_escuro_ate = m->v[0] < 0.0f ? 0.0f : (m->v[0] > 128.0f ? 128.0f : m->v[0]);
        s_escuro_q0 = s_q;
        s_escuro_quadros = pular ? 0 : Quadros(m->v[1]);
        if (s_escuro_quadros == 0) s_escuro = s_escuro_ate;
        break;
    case CIN_FLASH:
        if (pular) {
            s_flash = 0.0f;
            s_flash_quadros = 0;
            break;
        }
        s_flash_de = m->v[0] < 0.0f ? 0.0f : (m->v[0] > 128.0f ? 128.0f : m->v[0]);
        s_flash = s_flash_de;
        s_flash_q0 = s_q;
        s_flash_quadros = Quadros(m->v[1]);
        if (s_flash_quadros < 1) s_flash_quadros = 1;
        break;
    case CIN_FILME:
        /* o filme (item 54d): o jogador na âncora; com o Start, o filme não começa (e o que tocava para) */
        if (pular) Filme3d_Parar();
        else Filme3d_Tocar(m->texto, m->v[0], m->v[1], m->v[2] * (3.14159265f / 180.0f));
        break;
    case CIN_MUSICA:
        Musica_VolumeCena((int)m->v[0]);
        if (m->texto[0]) {
            int f = Musica_FaixaPorNome(m->texto);
            if (f >= 0 && f != Musica_Faixa()) Musica_TocarFaixa(f, 1, pular ? 0 : 60);
        }
        break;
    default:
        break;
    }
}

static void Processar(void)
{
    float t = (float)s_q * (1.0f / CIN_HZ) + 1e-4f;
    for (int i = 0; i < s_n && s_m[i].t <= t; i++)
        if (!s_feita[i]) {
            s_feita[i] = 1;
            Disparar(&s_m[i], 0);
        }
    Andar();
    Escuro();
    Flash();
}

static void Acabar(void)
{
    s_tocando = 0;
    s_acabou = 1;
    Ent_Roteiro(0);
    Musica_VolumeCena(100); /* o volume da cena é só da cena */
    C2d_Apagar(CIN_C2D_FAIXA1);
    C2d_Apagar(CIN_C2D_FAIXA2);
    s_flash = 0.0f;
    s_flash_quadros = 0;
    C2d_Apagar(CIN_C2D_FLASH);
    for (int k = 0; k < CIN_ANDANDO; k++) s_and[k].id = -1;
}

int Cin_Tocar(void)
{
    if (s_n == 0) return 0;
    /* o fim: a marca de fim ou o fim da última coisa que dura (a fala, quem anda, o escuro) */
    s_fim_q = -1;
    int ultimo = 0;
    for (int i = 0; i < s_n; i++) {
        const CinMarca *m = &s_m[i];
        int q = Quadros(m->t);
        if (m->tipo == CIN_FIM && s_fim_q < 0) s_fim_q = q;
        int d = m->tipo == CIN_FALA ? Quadros(m->v[0]) : m->tipo == CIN_ANDAR ? Quadros(m->v[3])
              : m->tipo == CIN_ESCURO || m->tipo == CIN_FLASH ? Quadros(m->v[1]) : 0;
        if (q + d > ultimo) ultimo = q + d;
    }
    if (s_fim_q < 0) s_fim_q = ultimo;
    memset(s_feita, 0, sizeof s_feita);
    for (int k = 0; k < CIN_ANDANDO; k++) s_and[k].id = -1;
    s_disparadas = 0;
    s_q = 0;
    s_escuro_quadros = 0;
    s_flash = 0.0f;
    s_flash_quadros = 0;
    const C2dItem *esc = C2d_Item(CIN_C2D_ESCURO);
    s_escuro = esc && esc->tipo == C2D_RETANGULO ? (float)esc->alfa : 0.0f; /* continua de um escuro que já estava */
    s_tocando = 1;
    s_acabou = 0;
    Ent_Roteiro(1);
    C2d_Retangulo(CIN_C2D_FAIXA1, 0, 0, CIN_TELA_L, CIN_FAIXA_ALTURA, 0, 0, 0, 128);
    C2d_Retangulo(CIN_C2D_FAIXA2, 0, CIN_TELA_A - CIN_FAIXA_ALTURA, CIN_TELA_L, CIN_FAIXA_ALTURA, 0, 0, 0, 128);
    Processar();
    return 1;
}

int Cin_Quadro(int pular)
{
    if (!s_tocando) return 0;
    if (pular) {
        /* o Start: o que faltava vale já, no fim; a fala que tocava some, o filme para */
        Dialogo_Legenda("", 0);
        Voz_Parar();
        Filme3d_Parar();
        for (int k = 0; k < CIN_ANDANDO; k++) {
            Entidade *e = s_and[k].id >= 0 ? Ent_Pegar(s_and[k].id) : 0;
            if (e) {
                e->pos[0] = s_and[k].ate[0];
                e->pos[2] = s_and[k].ate[1];
                Ent_MudarEstado(s_and[k].id, EST_PARADO);
            }
            s_and[k].id = -1;
        }
        if (s_escuro_quadros > 0) s_escuro = s_escuro_ate;
        s_escuro_quadros = 0;
        for (int i = 0; i < s_n; i++)
            if (!s_feita[i]) {
                s_feita[i] = 1;
                Disparar(&s_m[i], 1);
            }
        Escuro();
        Acabar();
        return 0;
    }
    s_q++;
    Processar();
    if (s_q >= s_fim_q) {
        Acabar();
        return 0;
    }
    return 1;
}

static float Cin_Curva(float p0, float p1, float p2, float p3, float t)
{
    float t2 = t * t, t3 = t2 * t;
    return 0.5f * (2.0f * p1 + (p2 - p0) * t + (2.0f * p0 - 5.0f * p1 + 4.0f * p2 - p3) * t2 + (-p0 + 3.0f * p1 - 3.0f * p2 + p3) * t3);
}

int Cin_Camera(float *pos, float *rot)
{
    if (!s_tocando) return 0;
    float t = (float)s_q * (1.0f / CIN_HZ) + 1e-4f;
    int a = -1, b = -1;
    for (int i = 0; i < s_n; i++) {
        if (s_m[i].tipo != CIN_CAMERA) continue;
        if (s_m[i].t <= t) a = i;
        else {
            b = i;
            break;
        }
    }
    if (a < 0) return 0;
    float p[6];
    memcpy(p, s_m[a].v, sizeof p);
    if (b >= 0 && s_m[b].t > s_m[a].t) {
        float u = (t - s_m[a].t) / (s_m[b].t - s_m[a].t);
        if (u > 1.0f) u = 1.0f;
        if (strcmp(s_m[a].texto, "curva") == 0) {
            /* P37 (14/11/2026): a curva Catmull-Rom pela marca de câmera de antes e a de depois (nas pontas, a própria),
             * na posição e no alvo (o alvo em vez dos ângulos: sem a volta de 360): passa pelas marcas sem tranco */
            int an = a, dp = b;
            for (int i = a - 1; i >= 0; i--)
                if (s_m[i].tipo == CIN_CAMERA) {
                    an = i;
                    break;
                }
            for (int i = b + 1; i < s_n; i++)
                if (s_m[i].tipo == CIN_CAMERA) {
                    dp = i;
                    break;
                }
            for (int k = 0; k < 6; k++) p[k] = Cin_Curva(s_m[an].v[k], s_m[a].v[k], s_m[b].v[k], s_m[dp].v[k], u);
        } else {
            u = u * u * (3.0f - 2.0f * u); /* suave no começo e no fim */
            for (int k = 0; k < 6; k++) p[k] += (s_m[b].v[k] - p[k]) * u;
        }
    }
    pos[0] = p[0];
    pos[1] = p[1];
    pos[2] = p[2];
    Camera_Olhar(p, p + 3, &rot[0], &rot[1]);
    rot[2] = 0.0f;
    return 1;
}

int Cin_Tocando(void)
{
    return s_tocando;
}

const char *Cin_Nome(void)
{
    return s_nome;
}

static int Cin_Disparadas(void)
{
    return s_disparadas;
}

int Cin_Acabou(void)
{
    int a = s_acabou;
    s_acabou = 0;
    return a;
}

static void Marca(float t, int tipo, float a, float b, float c, float d, float e, float f, const char *texto)
{
    CinMarca m;
    memset(&m, 0, sizeof m);
    m.t = t;
    m.tipo = tipo;
    m.v[0] = a;
    m.v[1] = b;
    m.v[2] = c;
    m.v[3] = d;
    m.v[4] = e;
    m.v[5] = f;
    if (texto) snprintf(m.texto, sizeof m.texto, "%s", texto);
    Cin_Marca(&m);
}

/* a cena do teste: as marcas fora de ordem de propósito (a ordem pelo tempo é do Cin_Marca) */
static void CenaTeste(int id)
{
    Cin_Nova("teste");
    Marca(3.0f, CIN_FIM, 0, 0, 0, 0, 0, 0, 0);
    Marca(2.0f, CIN_CAMERA, 4.0f, 2.0f, -5.0f, 0.0f, 1.0f, 0.0f, 0);
    Marca(0.0f, CIN_CAMERA, 0.0f, 2.0f, -5.0f, 0.0f, 1.0f, 0.0f, 0);
    Marca(0.5f, CIN_FALA, 1.0f, 0, 0, 0, 0, 0, "Velho: Cuidado.");
    Marca(0.5f, CIN_ANDAR, (float)id, 2.0f, 0.0f, 1.0f, 0, 0, 0);
    Marca(1.6f, CIN_ESTADO, (float)id, (float)EST_ATACAR, 0, 0, 0, 0, 0);
    Marca(2.0f, CIN_ESCURO, 128.0f, 0.5f, 0, 0, 0, 0, 0);
}

int Cin_Teste(char *msg, int max)
{
    int erros = 0;
    char onde[160] = "";
    int id = Ent_Criar(ENT_NPC, 0.0f, 0.0f, 0.0f, -1);
    if (id < 0) {
        snprintf(msg, (size_t)max, "sem vaga de entidade");
        return 0;
    }
    CenaTeste(id);
    erros += !Cin_Tocar() || !Cin_Tocando() || !Ent_NoRoteiro();
    erros += C2d_Item(CIN_C2D_FAIXA1) == 0 || C2d_Item(CIN_C2D_FAIXA1)->tipo != C2D_RETANGULO;
    float pos[3], rot[3];
    for (int q = 0; q < 60; q++) Cin_Quadro(0); /* t = 1 s: o meio do caminho das duas câmeras e de quem anda */
    int cam = Cin_Camera(pos, rot);
    Entidade *e = Ent_Pegar(id);
    const char *nome, *leg;
    char li[DIALOGO_LINHAS][DIALOGO_LINHA_MAX];
    int completa;
    Dialogo_Linhas(&nome, li, &completa, &leg);
    /* o deslize suave: no meio do tempo, o meio do caminho (smoothstep de 0,5 = 0,5) */
    if (!cam || fabsf(pos[0] - 2.0f) > 0.02f || fabsf(pos[2] + 5.0f) > 0.01f) {
        erros++;
        snprintf(onde, sizeof onde, "a camera em %.2f %.2f %.2f", (double)pos[0], (double)pos[1], (double)pos[2]);
    }
    float pitch, yaw;
    const float olho[3] = { 2.0f, 2.0f, -5.0f }, alvo[3] = { 0.0f, 1.0f, 0.0f };
    Camera_Olhar(olho, alvo, &pitch, &yaw);
    erros += fabsf(rot[0] - pitch) > 0.01f || fabsf(rot[1] - yaw) > 0.01f;
    if (!e || fabsf(e->pos[0] - 1.0f) > 0.05f || e->estado != EST_PATRULHA) {
        erros++;
        snprintf(onde, sizeof onde, "a entidade em %.2f (estado %d)", e ? (double)e->pos[0] : (double)-1.0f, e ? e->estado : -1);
    }
    if (!leg || strcmp(leg, "Velho: Cuidado.") != 0) {
        erros++;
        snprintf(onde, sizeof onde, "a legenda '%s'", leg ? leg : "(nada)");
    }
    for (int q = 0; q < 42; q++) Cin_Quadro(0); /* t = 1,7 s: chegou, parou e atacou */
    erros += !e || fabsf(e->pos[0] - 2.0f) > 0.01f || e->estado != EST_ATACAR;
    int disp_meio = Cin_Disparadas();
    erros += disp_meio != 4; /* a câmera do 0, as 2 do tempo 0,5 e o estado do 1,6: mais nenhuma */
    for (int q = 0; q < 200 && Cin_Quadro(0); q++) {
    }
    const C2dItem *esc = C2d_Item(CIN_C2D_ESCURO);
    int acabou = Cin_Acabou();
    erros += Cin_Tocando() || !acabou || Cin_Acabou() || Ent_NoRoteiro() || Cin_Disparadas() != 7;
    erros += !esc || esc->tipo != C2D_RETANGULO || esc->alfa != 128 || (C2d_Item(CIN_C2D_FAIXA1) && C2d_Item(CIN_C2D_FAIXA1)->tipo != C2D_NADA);
    erros += Cin_Camera(pos, rot) != 0;
    /* de novo, com o Start no primeiro quadro: quem anda já no ponto, o estado e o escuro do fim, uma vez cada */
    C2d_Apagar(CIN_C2D_ESCURO);
    e->pos[0] = 0.0f;
    Ent_MudarEstado(id, EST_PARADO);
    CenaTeste(id);
    Cin_Tocar();
    Cin_Quadro(0);
    int toca = Cin_Quadro(1);
    esc = C2d_Item(CIN_C2D_ESCURO);
    Dialogo_Linhas(&nome, li, &completa, &leg);
    erros += toca || Cin_Tocando() || !Cin_Acabou() || fabsf(e->pos[0] - 2.0f) > 0.01f || e->estado != EST_ATACAR || Cin_Disparadas() != 7 || leg != 0;
    erros += !esc || esc->tipo != C2D_RETANGULO || esc->alfa != 128;
    /* limpa o que o teste deixou */
    C2d_Apagar(CIN_C2D_ESCURO);
    Ent_Apagar(id);
    /* o flash (item 57): branco cheio no tempo dele, a metade no meio do sumiço, nada depois; com o Start, nada */
    Cin_Nova("flash");
    Marca(0.5f, CIN_FLASH, 128.0f, 1.0f, 0, 0, 0, 0, 0);
    Marca(2.0f, CIN_FIM, 0, 0, 0, 0, 0, 0, 0);
    Cin_Tocar();
    for (int q = 0; q < 30; q++) Cin_Quadro(0); /* t = 0,5 s (30 quadros de 1/59,94 s): o flash começa */
    const C2dItem *fl = C2d_Item(CIN_C2D_FLASH);
    int fl_ini = fl && fl->tipo == C2D_RETANGULO ? fl->alfa : -1;
    for (int q = 0; q < 30; q++) Cin_Quadro(0); /* meio segundo depois: a metade do branco */
    fl = C2d_Item(CIN_C2D_FLASH);
    int fl_meio = fl && fl->tipo == C2D_RETANGULO ? fl->alfa : -1;
    for (int q = 0; q < 200 && Cin_Quadro(0); q++) {
    }
    fl = C2d_Item(CIN_C2D_FLASH);
    int fl_fim = fl ? fl->tipo : C2D_NADA; /* apagado: o C2d_Item devolve 0 */
    erros += fl_ini != 128 || fl_meio < 62 || fl_meio > 66 || fl_fim != C2D_NADA;
    Cin_Tocar();
    int fl_pulo = Cin_Quadro(1);
    fl = C2d_Item(CIN_C2D_FLASH);
    erros += fl_pulo || (fl && fl->tipo != C2D_NADA);
    Cin_Acabou();
    Cin_Nova("");
    /* P37: a curva passa pelas marcas (as pontas) e a velocidade é a mesma dos dois lados da marca do meio (0, 2, 3, 6, 7:
     * o fim do trecho 2-3 e o começo do 3-6, pela diferença de 0,001) */
    float c0 = Cin_Curva(0.0f, 2.0f, 3.0f, 6.0f, 0.0f), c1 = Cin_Curva(0.0f, 2.0f, 3.0f, 6.0f, 1.0f);
    float v_fim = (Cin_Curva(0.0f, 2.0f, 3.0f, 6.0f, 1.0f) - Cin_Curva(0.0f, 2.0f, 3.0f, 6.0f, 0.999f)) / 0.001f;
    float v_ini = (Cin_Curva(2.0f, 3.0f, 6.0f, 7.0f, 0.001f) - Cin_Curva(2.0f, 3.0f, 6.0f, 7.0f, 0.0f)) / 0.001f;
    float dv = v_fim - v_ini;
    int curva_ok = c0 > 1.999f && c0 < 2.001f && c1 > 2.999f && c1 < 3.001f && dv > -0.05f && dv < 0.05f;
    if (!curva_ok) erros++;
    snprintf(msg, (size_t)max,
             "2 cameras com o deslize suave (no meio: x %.2f), a fala na legenda, a entidade andando (no meio e no ponto), o estado na hora, o escuro ate 128 e o fim avisado (7 marcas, uma vez cada); com o Start, tudo do fim na hora; o flash %d -> %d -> apagado; a curva (P37) nas marcas %.3f e %.3f, a velocidade %.3f e %.3f dos 2 lados%s%s",
             (double)pos[0], fl_ini, fl_meio, (double)c0, (double)c1, (double)v_fim, (double)v_ini, onde[0] ? "; errado: " : "", onde);
    return erros == 0;
}
