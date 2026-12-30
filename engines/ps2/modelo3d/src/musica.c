#include "musica.h"
#include "voz.h"
#include "ambiente.h"
#include "musica_audio.h"
#include "musica_combate.h"
#include <malloc.h>
#include "simd.h"

#include <stdio.h>
#include <string.h>
#include <math.h>
#include <timer.h>
#include <audsrv.h>
#include "som.h"

/*
 * As unidades do SoundFont 2 (especificação 2.04, seção 8.1): timecents (segundos = 2^(tc/1200); -12000 ou menos = 0),
 * cents absolutos (Hz = 8,176 x 2^(c/1200)), centibels (atenuação: amplitude = 10^(-cB/200)) e décimos de por cento
 * (o sustain do envelope de modulação, os envios ao reverb e ao chorus). Os envelopes, os LFOs e o filtro mudam a cada
 * bloco de 32 amostras (1,3 ms); o volume vai em rampa dentro do bloco (sem estalo).
 */

#define BLOCO 64
#define MESTRE 9000.0f /* o ganho de uma voz cheia (a 0 cB) na saída de 16 bits */
#define ATEN_MAX 960.0f /* o envelope de volume vai de 0 a -96 dB */

enum { G_FC = 8, G_Q = 9, G_MODLFO_TOM = 5, G_VIBLFO_TOM = 6, G_MODENV_TOM = 7, G_MODLFO_FC = 10, G_MODENV_FC = 11, G_MODLFO_VOL = 13,
       G_CHORUS = 15, G_REVERB = 16, G_PAN = 17, G_MODLFO_ATRASO = 21, G_MODLFO_FREQ = 22, G_VIBLFO_ATRASO = 23, G_VIBLFO_FREQ = 24,
       G_MODENV = 25, G_MODENV_TECLA_SEGURA = 31, G_MODENV_TECLA_DECAI = 32, G_VOLENV = 33, G_VOLENV_TECLA_SEGURA = 39,
       G_VOLENV_TECLA_DECAI = 40, G_TECLA = 46, G_VEL = 47, G_ATEN = 48, G_GROSSO = 51, G_FINO = 52, G_ESCALA = 56 };

/* um envelope (o de volume ou o de modulação): os tempos em segundos e o sustain no valor do envelope (0..1) */
typedef struct {
    float atraso, ataque, segura, decai, sustenta, solta;
    int estagio; /* 0 atraso, 1 ataque, 2 segura, 3 decai, 4 sustenta, 5 solta, 6 acabou */
    float t, valor;
} Env;

typedef struct {
    float atraso, passo, fase, valor; /* passo: ciclos por amostra; valor -1..1 (triângulo, começa em 0 subindo) */
} Lfo;

typedef struct {
    int ativa, canal, nota, vel, tecla, solta_pedida, reavaliar;
    const MusicaZona *z;
    const short *pcm;
    int n, taxa;
    float pos;
    /* da zona + os moduladores (refeitos quando um controle do canal muda) */
    float cents, aten, pan, fc, q, envio_rev, envio_cho, vib_tom, modlfo_tom, modenv_tom, modlfo_fc, modenv_fc, modlfo_vol;
    Env ve, me;
    Lfo vib, mod;
    int filtro;
    float b0, b1, b2, a1, a2, x1, x2, y1, y2, fc_coef, amp_ant;
    /* cache rapido para evitar powf/sinf/cosf por bloco quando nao ha modulacao */
    float cents_c, passo_c, aten_c, aten_amp_c, pan_c, gl_c, gr_c, env_val_c, env_amp_c;
    int cache_ok;
} Voz;

typedef struct {
    unsigned char cc[128];
    int programa, pressao, bend, faixa_bend; /* bend 0..16383 (8192 = centro); faixa em semitons (RPN 0) */
} Canal;

/* o que o mixer toca: a música do projeto ou a de teste */
typedef struct {
    const MusicaEvento *ev;
    int n_ev;
    const MusicaZona *zonas;
    int n_zonas;
    const short *pcm;
    const MusicaAmostra *amostras;
    const MusicaMod *mods;
} Fonte;

static Voz s_voz[MUSICA_VOZES];
static Canal s_canal[16];
static Fonte s_f;
/* o banco das faixas (item 49i): o do projeto, ou o do MUSICAFAIXA enquanto ele roda */
typedef struct {
    const MusicaEvento *ev;
    const MusicaFaixa *faixas;
    int n_faixas;
    const MusicaZona *zonas;
    int n_zonas;
    const short *pcm;
    const MusicaAmostra *amostras;
    const MusicaMod *mods;
} Banco;
static Banco s_b;
static int s_b_pronto;
static int s_audio; /* a faixa de agora é de áudio (o Ogg, item 42a): o sequenciador fica parado */
static int s_faixa = -1, s_proxima = -1, s_proxima_repetir; /* s_proxima: -1 nada, -2 parar, n = a faixa depois do fade */
static float s_fade = 1.0f, s_fade_passo, s_fade_vel; /* o ganho da troca, o passo por amostra agora e o do fade pedido */
static float s_volume_cena = 1.0f;
/* F32: as 3 camadas pela ameaça: os canais de cada uma, o volume de agora, o alvo, o passo por amostra e o raio */
static unsigned int s_cam_canais[3];
static float s_cam_vol[3] = { 1.0f, 1.0f, 1.0f }, s_cam_alvo[3] = { 1.0f, 1.0f, 1.0f }, s_cam_passo, s_cam_raio;
static int s_prox, s_tocando, s_repetir, s_pronto, s_notas, s_vozes_max, s_nivel, s_pico, s_blocos;
static unsigned int s_tempo; /* em amostras de 48000 */
static float s_mix[2 * 1024], s_rev_in[1024], s_cho_in[1024];
static short s_saida[2 * 1024] __attribute__((aligned(64)));

/* ------------------------------------------------------------------ conversões */

static float Segundos(float tc) { return tc <= -12000.0f ? 0.0f : powf(2.0f, tc / 1200.0f); }
static float Hz(float cents) { return 8.176f * powf(2.0f, cents / 1200.0f); }
static float CbAmp(float cb) { return cb <= 0.0f ? 1.0f : cb >= 1440.0f ? 0.0f : powf(10.0f, -cb / 200.0f); }

/* ------------------------------------------------------------------ os canais */

static void ZerarCanal(Canal *c, int manter_programa)
{
    int prog = c->programa;
    memset(c, 0, sizeof *c);
    c->cc[7] = 100;
    c->cc[10] = 64;
    c->cc[11] = 127;
    c->cc[100] = c->cc[101] = 127; /* nenhum RPN escolhido */
    c->bend = 8192;
    c->faixa_bend = 2;
    if (manter_programa) c->programa = prog;
}

static void ZerarCanais(void)
{
    for (int c = 0; c < 16; c++) ZerarCanal(&s_canal[c], 0);
}

/* ------------------------------------------------------------------ os moduladores (8.2 e 8.4 da especificação) */

/* o valor de uma fonte de modulador (0 = sem controle vale 1, como pede a especificação) */
static float FonteMod(unsigned short s, const Canal *c, int tecla, int vel, int *usa)
{
    int indice = s & 0x7F, curva = s >> 10;
    float x;
    *usa = 1;
    if (s & 0x80) {
        x = (float)c->cc[indice] / 127.0f;
    } else {
        switch (indice) {
        case 0: return 1.0f;
        case 2: x = (float)vel / 127.0f; break;
        case 3: x = (float)tecla / 127.0f; break;
        case 13: x = (float)c->pressao / 127.0f; break;
        case 14: x = (float)c->bend / 16384.0f; break;
        case 16: x = (float)c->faixa_bend / 127.0f; break;
        default: *usa = 0; return 0.0f; /* pressão por nota e "link": não usados */
        }
    }
    if (s & 0x100) x = 1.0f - x; /* direção: do máximo para o mínimo */
    switch (curva) {
    case 1: /* côncava */
        x = x >= 0.999f ? 1.0f : -(20.0f / 96.0f) * log10f((1.0f - x) * (1.0f - x));
        break;
    case 2: /* convexa */
        x = x <= 0.001f ? 0.0f : 1.0f + (20.0f / 96.0f) * log10f(x * x);
        break;
    case 3: x = x >= 0.5f ? 1.0f : 0.0f; break; /* chave */
    default: break;
    }
    if (x < 0.0f) x = 0.0f;
    if (x > 1.0f) x = 1.0f;
    if (s & 0x200) x = 2.0f * x - 1.0f; /* bipolar */
    return x;
}

/* os geradores da voz: os da zona mais a soma dos moduladores */
static void Geradores(const Voz *v, float *g)
{
    const MusicaZona *z = v->z;
    const Canal *c = &s_canal[v->canal];
    for (int i = 0; i < MUSICA_GENS; i++) g[i] = z->g[i];
    for (int i = 0; i < z->mod_n; i++) {
        const MusicaMod *m = &s_f.mods[z->mod_ini + i];
        if (m->fonte == 0 || m->destino >= MUSICA_GENS) continue; /* a fonte principal "sem controle" não modula */
        int usa1, usa2;
        float a = FonteMod(m->fonte, c, v->tecla, v->vel, &usa1), b = FonteMod(m->fonte_quantia, c, v->tecla, v->vel, &usa2);
        if (!usa1 || !usa2) continue;
        float val = (float)m->quantia * a * b;
        if (m->transformacao == 2 && val < 0.0f) val = -val;
        g[m->destino] += val;
    }
}

/* refaz o que depende dos controles: o tom, o volume, o pan, o filtro, os LFOs e os envios */
static void Avaliar(Voz *v)
{
    float g[MUSICA_GENS];
    Geradores(v, g);
    v->cents = ((float)v->tecla - (float)v->z->raiz) * g[G_ESCALA] + g[G_GROSSO] * 100.0f + g[G_FINO];
    v->aten = g[G_ATEN];
    float pan = g[G_PAN];
    v->pan = (pan < -500.0f ? -500.0f : pan > 500.0f ? 500.0f : pan) / 500.0f;
    v->fc = g[G_FC];
    v->q = g[G_Q];
    v->envio_rev = g[G_REVERB] < 0.0f ? 0.0f : g[G_REVERB] > 1000.0f ? 1.0f : g[G_REVERB] / 1000.0f;
    v->envio_cho = g[G_CHORUS] < 0.0f ? 0.0f : g[G_CHORUS] > 1000.0f ? 1.0f : g[G_CHORUS] / 1000.0f;
    v->vib_tom = g[G_VIBLFO_TOM];
    v->modlfo_tom = g[G_MODLFO_TOM];
    v->modenv_tom = g[G_MODENV_TOM];
    v->modlfo_fc = g[G_MODLFO_FC];
    v->modenv_fc = g[G_MODENV_FC];
    v->modlfo_vol = g[G_MODLFO_VOL];
    /* o filtro só trabalha se puder cortar alguma coisa (abaixo de ~10 kHz, ou com modulação no corte) */
    v->filtro = v->fc < 13000.0f || v->modlfo_fc != 0.0f || v->modenv_fc != 0.0f || v->q > 0.0f;
    v->reavaliar = 0;
}

/* ------------------------------------------------------------------ os envelopes e os LFOs */

static void IniciarEnv(Env *e, const float *g, int base, int tecla_segura, int tecla_decai, int tecla)
{
    e->atraso = Segundos(g[base]);
    e->ataque = Segundos(g[base + 1]);
    e->segura = Segundos(g[base + 2] + (60.0f - (float)tecla) * g[tecla_segura]);
    e->decai = Segundos(g[base + 3] + (60.0f - (float)tecla) * g[tecla_decai]);
    /* o sustain: de volume em cB de atenuação (1000 cB = o envelope em zero); de modulação em décimos de por cento */
    float s = 1.0f - g[base + 4] / 1000.0f;
    e->sustenta = s < 0.0f ? 0.0f : s > 1.0f ? 1.0f : s;
    e->solta = Segundos(g[base + 5]);
    e->estagio = 0;
    e->t = 0.0f;
    e->valor = 0.0f;
}

static void SoltarEnv(Env *e)
{
    if (e->estagio >= 5) return;
    e->estagio = 5;
    e->t = 0.0f;
}

static void AndarEnv(Env *e, float dt)
{
    for (;;) {
        switch (e->estagio) {
        case 0:
            if (e->t + dt < e->atraso) {
                e->t += dt;
                return;
            }
            dt -= e->atraso - e->t;
            e->t = 0.0f;
            e->estagio = 1;
            break;
        case 1:
            if (e->ataque > 0.0f && e->valor + dt / e->ataque < 1.0f) {
                e->valor += dt / e->ataque;
                return;
            }
            dt -= e->ataque > 0.0f ? (1.0f - e->valor) * e->ataque : 0.0f;
            e->valor = 1.0f;
            e->t = 0.0f;
            e->estagio = 2;
            break;
        case 2:
            if (e->t + dt < e->segura) {
                e->t += dt;
                return;
            }
            dt -= e->segura - e->t;
            e->estagio = 3;
            break;
        case 3:
            /* o decai: o valor anda 1 (o envelope inteiro) no tempo do decai, até o sustain */
            if (e->decai > 0.0f && e->valor - dt / e->decai > e->sustenta) {
                e->valor -= dt / e->decai;
                return;
            }
            e->valor = e->sustenta;
            e->estagio = 4;
            return;
        case 4: return;
        case 5:
            if (e->solta > 0.0f && e->valor - dt / e->solta > 0.0f) {
                e->valor -= dt / e->solta;
                return;
            }
            e->valor = 0.0f;
            e->estagio = 6;
            return;
        default: return;
        }
        if (dt < 0.0f) dt = 0.0f;
    }
}

/* a amplitude do envelope de volume: o ataque é linear na amplitude; o resto é linear em dB (0 a -96 dB) */
static float AmpEnv(const Env *e)
{
    if (e->estagio == 0) return 0.0f;
    if (e->estagio == 1) return e->valor;
    return CbAmp((1.0f - e->valor) * ATEN_MAX);
}

static void IniciarLfo(Lfo *l, float atraso_tc, float freq_cents)
{
    l->atraso = Segundos(atraso_tc);
    l->passo = Hz(freq_cents) / (float)MUSICA_TAXA;
    l->fase = 0.0f;
    l->valor = 0.0f;
}

static void AndarLfo(Lfo *l, int amostras)
{
    float dt = (float)amostras / (float)MUSICA_TAXA;
    if (l->atraso > 0.0f) {
        l->atraso -= dt;
        return;
    }
    l->fase += l->passo * (float)amostras;
    l->fase -= floorf(l->fase);
    /* triângulo: 0 -> 1 -> 0 -> -1 -> 0 */
    float f = l->fase * 4.0f;
    l->valor = f < 1.0f ? f : f < 3.0f ? 2.0f - f : f - 4.0f;
}

/* ------------------------------------------------------------------ as notas */

static void Soltar(Voz *v)
{
    if (v->ve.estagio >= 5) return;
    /* o envelope de volume solta do ponto em que está: no ataque, o valor linear vira o valor em dB */
    if (v->ve.estagio <= 1) {
        float amp = AmpEnv(&v->ve);
        v->ve.valor = amp <= 0.0f ? 0.0f : 1.0f - (-200.0f * log10f(amp)) / ATEN_MAX;
        if (v->ve.valor < 0.0f) v->ve.valor = 0.0f;
    }
    SoltarEnv(&v->ve);
    SoltarEnv(&v->me);
}

static void Ligar(int canal, int nota, int vel)
{
    int prog = canal == 9 ? 128 : s_canal[canal].programa;
    for (int i = 0; i < s_f.n_zonas; i++) {
        const MusicaZona *z = &s_f.zonas[i];
        if (z->programa != prog || nota < z->nota_min || nota > z->nota_max || vel < z->vel_min || vel > z->vel_max) continue;
        /* a classe exclusiva: a nota nova corta as outras da mesma classe no canal (o chimbal fechado corta o aberto) */
        if (z->classe)
            for (int k = 0; k < MUSICA_VOZES; k++) {
                Voz *o = &s_voz[k];
                if (o->ativa && o->canal == canal && o->z->classe == z->classe) {
                    Soltar(o);
                    o->ve.solta = 0.005f;
                }
            }
        /* uma voz livre (ou a mais antiga em "solta", ou a primeira) */
        Voz *v = 0;
        for (int k = 0; k < MUSICA_VOZES && !v; k++)
            if (!s_voz[k].ativa) v = &s_voz[k];
        for (int k = 0; k < MUSICA_VOZES && !v; k++)
            if (s_voz[k].ve.estagio >= 5) v = &s_voz[k];
        if (!v) v = &s_voz[0];
        const MusicaAmostra *a = &s_f.amostras[z->amostra];
        memset(v, 0, sizeof *v);
        v->ativa = 1;
        v->canal = canal;
        v->nota = nota;
        v->z = z;
        v->pcm = s_f.pcm + a->ini;
        v->n = a->n;
        v->taxa = a->taxa;
        v->tecla = z->g[G_TECLA] >= 0 ? z->g[G_TECLA] : nota;
        v->vel = z->g[G_VEL] >= 0 ? z->g[G_VEL] : vel;
        float g[MUSICA_GENS];
        Geradores(v, g);
        IniciarEnv(&v->ve, g, G_VOLENV, G_VOLENV_TECLA_SEGURA, G_VOLENV_TECLA_DECAI, v->tecla);
        IniciarEnv(&v->me, g, G_MODENV, G_MODENV_TECLA_SEGURA, G_MODENV_TECLA_DECAI, v->tecla);
        IniciarLfo(&v->mod, g[G_MODLFO_ATRASO], g[G_MODLFO_FREQ]);
        IniciarLfo(&v->vib, g[G_VIBLFO_ATRASO], g[G_VIBLFO_FREQ]);
        Avaliar(v);
        v->fc_coef = -1.0f;
        s_notas++;
    }
    int ativas = 0;
    for (int i = 0; i < MUSICA_VOZES; i++) ativas += s_voz[i].ativa;
    if (ativas > s_vozes_max) s_vozes_max = ativas;
}

static void Desligar(int canal, int nota)
{
    for (int i = 0; i < MUSICA_VOZES; i++) {
        Voz *v = &s_voz[i];
        if (v->ativa && v->canal == canal && v->nota == nota && v->ve.estagio < 5) {
            if (s_canal[canal].cc[64] >= 64) v->solta_pedida = 1;
            else Soltar(v);
        }
    }
}

/* um controle mudou: as vozes do canal refazem os moduladores no próximo bloco */
static void Reavaliar(int canal)
{
    for (int i = 0; i < MUSICA_VOZES; i++)
        if (s_voz[i].ativa && s_voz[i].canal == canal) s_voz[i].reavaliar = 1;
}

static void Evento(const MusicaEvento *e)
{
    int ch = e->canal & 15;
    Canal *c = &s_canal[ch];
    switch (e->tipo) {
    case MUSICA_EV_LIGA: Ligar(ch, e->d1, e->d2); break;
    case MUSICA_EV_DESLIGA: Desligar(ch, e->d1); break;
    case MUSICA_EV_PROGRAMA: c->programa = e->d1; break;
    case MUSICA_EV_PITCH:
        c->bend = e->d1 | (e->d2 << 7);
        Reavaliar(ch);
        break;
    case MUSICA_EV_PRESSAO:
        c->pressao = e->d1;
        Reavaliar(ch);
        break;
    case MUSICA_EV_CONTROLE: {
        int n = e->d1 & 0x7F, val = e->d2 & 0x7F;
        if (n == 120) { /* tudo em silêncio já */
            for (int i = 0; i < MUSICA_VOZES; i++)
                if (s_voz[i].ativa && s_voz[i].canal == ch) s_voz[i].ativa = 0;
            break;
        }
        if (n == 123) { /* todas as notas soltas */
            for (int i = 0; i < MUSICA_VOZES; i++)
                if (s_voz[i].ativa && s_voz[i].canal == ch) Soltar(&s_voz[i]);
            break;
        }
        if (n == 121) { /* os controles voltam ao padrão */
            ZerarCanal(c, 1);
            Reavaliar(ch);
            break;
        }
        c->cc[n] = (unsigned char)val;
        if (n == 6 && c->cc[101] == 0 && c->cc[100] == 0) c->faixa_bend = val; /* RPN 0: a faixa do pitch bend */
        if (n == 64 && val < 64)
            for (int i = 0; i < MUSICA_VOZES; i++)
                if (s_voz[i].ativa && s_voz[i].canal == ch && s_voz[i].solta_pedida) Soltar(&s_voz[i]);
        Reavaliar(ch);
        break;
    }
    case MUSICA_EV_FIM:
        if (s_repetir) s_prox = -1; /* recomeça no próximo bloco */
        else s_tocando = 0;
        break;
    }
}

/* ------------------------------------------------------------------ o mixer */

/* o filtro passa-baixa de 2 polos (o biquad do "RBJ Audio EQ Cookbook"), com o Q em cB acima do ganho de corrente
 * contínua como no SoundFont, e o ganho compensado pela ressonância */
static void Coeficientes(Voz *v, float fc_cents)
{
    float f = Hz(fc_cents);
    if (f > 0.45f * MUSICA_TAXA) f = 0.45f * MUSICA_TAXA;
    if (f < 20.0f) f = 20.0f;
    float q = v->q < 0.0f ? 0.0f : v->q > 960.0f ? 960.0f : v->q;
    float qlin = powf(10.0f, q / 200.0f) * 0.70710678f; /* 0 cB = Q de Butterworth */
    float w = 6.2831853f * f / (float)MUSICA_TAXA, cw = cosf(w), alfa = sinf(w) / (2.0f * qlin), a0 = 1.0f + alfa;
    float ganho = 1.0f / sqrtf(qlin / 0.70710678f);
    v->b1 = (1.0f - cw) / a0 * ganho;
    v->b0 = v->b2 = v->b1 * 0.5f;
    v->a1 = -2.0f * cw / a0;
    v->a2 = (1.0f - alfa) / a0;
    v->fc_coef = fc_cents;
}

/* o reverb: o Freeverb (domínio público, de Jezar) em versão pequena: 4 pentes e 2 passa-tudo por lado, à taxa de saída */
#define REV_PENTES 2
static const int s_pente_tam[REV_PENTES] = { 607, 738 };
static const int s_passa_tam[1] = { 271 };
#define REV_ESPALHA 12
static float s_pente[2][REV_PENTES][760], s_pente_filtro[2][REV_PENTES];
static int s_pente_i[2][REV_PENTES];
static float s_passa[2][1][320];
static int s_passa_i[2][1];

static void Reverb(const float *in, float *mix, int n)
{
    const float sala = 0.80f, amortece = 0.24f, molhado = 1.0f;
    for (int i = 0; i < n; i++) {
        float x = in[i] * 0.065f;
        for (int lado = 0; lado < 2; lado++) {
            float out = 0.0f;
            for (int k = 0; k < REV_PENTES; k++) {
                int tam = s_pente_tam[k] + lado * REV_ESPALHA, *p = &s_pente_i[lado][k];
                float y = s_pente[lado][k][*p];
                s_pente_filtro[lado][k] = y * (1.0f - amortece) + s_pente_filtro[lado][k] * amortece;
                s_pente[lado][k][*p] = x + s_pente_filtro[lado][k] * sala;
                if (++*p >= tam) *p = 0;
                out += y;
            }
            {
                int tam = s_passa_tam[0] + lado * REV_ESPALHA, *p = &s_passa_i[lado][0];
                float b = s_passa[lado][0][*p];
                s_passa[lado][0][*p] = out + b * 0.5f;
                out = b - out;
                if (++*p >= tam) *p = 0;
            }
            mix[2 * i + lado] += out * molhado;
        }
    }
}

/* o chorus: uma linha de atraso de ~12 ms com o atraso variando 3 ms por um seno de 0,6 Hz (o lado direito na outra fase) */
#define CHO_TAM 1024
static float s_cho_linha[CHO_TAM], s_cho_fase;
static int s_cho_i;

static float s_cho_lut[256];
static int s_cho_lut_ok;

static void Chorus(const float *in, float *mix, int n)
{
    if (!s_cho_lut_ok) {
        for (int k = 0; k < 256; k++) s_cho_lut[k] = sinf(6.2831853f * (float)k / 256.0f);
        s_cho_lut_ok = 1;
    }
    for (int i = 0; i < n; i++) {
        s_cho_linha[s_cho_i] = in[i];
        s_cho_fase += 0.6f / (float)MUSICA_TAXA;
        if (s_cho_fase >= 1.0f) s_cho_fase -= 1.0f;
        float sn = s_cho_lut[(int)(s_cho_fase * 256.0f) & 255];
        for (int lado = 0; lado < 2; lado++) {
            float atraso = 288.0f + 72.0f * (lado ? -sn : sn);
            float pos = (float)s_cho_i - atraso;
            if (pos < 0.0f) pos += CHO_TAM;
            int a = (int)pos, b = (a + 1) & (CHO_TAM - 1);
            float fr = pos - (float)a;
            mix[2 * i + lado] += (s_cho_linha[a] + (s_cho_linha[b] - s_cho_linha[a]) * fr) * 0.5f;
        }
        s_cho_i = (s_cho_i + 1) & (CHO_TAM - 1);
    }
}

static int s_efeitos_restam; /* blocos que o reverb ainda soa depois do último envio */

/* mistura n amostras estéreo em s_mix */
static float Clamp01(float x) { return x < 0.0f ? 0.0f : (x > 1.0f ? 1.0f : x); }

void Musica_Camadas(unsigned int calma, unsigned int tensao, unsigned int persegue, float troca_s, float raio_m)
{
    s_cam_canais[0] = calma & 0xFFFFu;
    s_cam_canais[1] = tensao & 0xFFFFu;
    s_cam_canais[2] = persegue & 0xFFFFu;
    s_cam_passo = 1.0f / ((troca_s > 0.05f ? troca_s : 0.05f) * (float)MUSICA_TAXA);
    int ligadas = (s_cam_canais[0] | s_cam_canais[1] | s_cam_canais[2]) != 0u;
    s_cam_raio = ligadas ? (raio_m > 0.1f ? raio_m : 0.1f) : 0.0f;
    for (int k = 0; k < 3; k++) s_cam_vol[k] = s_cam_alvo[k] = ligadas && k > 0 ? 0.0f : 1.0f; /* começa na calma */
}

float Musica_CamadasRaio(void) { return s_cam_raio; }

void Musica_Ameaca(float a)
{
    if (s_cam_raio <= 0.0f) return;
    a = Clamp01(a);
    float alta = Clamp01(2.0f * a - 1.0f);
    s_cam_alvo[0] = 1.0f - 0.7f * alta; /* a calma fica por baixo, a 30% na perseguição */
    s_cam_alvo[1] = Clamp01(2.0f * a);
    s_cam_alvo[2] = alta;
}

float Musica_CamadaVolume(int k) { return k >= 0 && k < 3 ? s_cam_vol[k] : 0.0f; }

/* o volume das camadas anda até o alvo pelo bloco; a voz do canal de uma camada toca com o volume dela */
static void AndarCamadas(int n)
{
    if (s_cam_raio <= 0.0f) return;
    float d = s_cam_passo * (float)n;
    for (int k = 0; k < 3; k++) {
        float e = s_cam_alvo[k] - s_cam_vol[k];
        s_cam_vol[k] = e > d ? s_cam_vol[k] + d : (e < -d ? s_cam_vol[k] - d : s_cam_alvo[k]);
    }
}

static float GanhoCanal(int canal)
{
    if (s_cam_raio <= 0.0f) return 1.0f;
    for (int k = 0; k < 3; k++)
        if (s_cam_canais[k] & (1u << canal)) return s_cam_vol[k];
    return 1.0f;
}

static void Misturar(int n)
{
    AndarCamadas(n);
    memset(s_mix, 0, (size_t)n * 2 * sizeof(float));
    memset(s_rev_in, 0, (size_t)n * sizeof(float));
    memset(s_cho_in, 0, (size_t)n * sizeof(float));
    int rev = 0, cho = 0;
    for (int i = 0; i < MUSICA_VOZES; i++) {
        Voz *v = &s_voz[i];
        if (!v->ativa) continue;
        if (v->reavaliar) Avaliar(v);
        const MusicaZona *z = v->z;
        int laco_ok = (z->modo & 1) && z->laco_fim > z->laco_ini && z->laco_fim <= v->n;
        for (int k = 0; k < n && v->ativa; k += BLOCO) {
            int m = n - k < BLOCO ? n - k : BLOCO;
            float dt = (float)m / (float)MUSICA_TAXA;
            AndarEnv(&v->ve, dt);
            AndarEnv(&v->me, dt);
            AndarLfo(&v->mod, m);
            AndarLfo(&v->vib, m);
            if (v->ve.estagio == 6) {
                v->ativa = 0;
                break;
            }
            float me = v->me.valor, ml = v->mod.valor;
            float cents = v->cents + v->vib.valor * v->vib_tom + ml * v->modlfo_tom + me * v->modenv_tom;
            float aten_tot = v->aten + ml * v->modlfo_vol;
            if (!v->cache_ok || fabsf(cents - v->cents_c) > 1e-3f) {
                v->cents_c = cents;
                v->passo_c = powf(2.0f, cents / 1200.0f) * (float)v->taxa / (float)MUSICA_TAXA;
            }
            if (!v->cache_ok || fabsf(aten_tot - v->aten_c) > 1e-3f) {
                v->aten_c = aten_tot;
                v->aten_amp_c = CbAmp(aten_tot) * (MESTRE * (1.0f / 32768.0f));
            }
            if (!v->cache_ok || fabsf(v->pan - v->pan_c) > 1e-4f) {
                float ang = (v->pan + 1.0f) * 0.78539816f;
                v->pan_c = v->pan;
                v->gl_c = cosf(ang);
                v->gr_c = sinf(ang);
            }
            float ea;
            if (v->ve.estagio == 0) ea = 0.0f;
            else if (v->ve.estagio == 1) ea = v->ve.valor;
            else {
                if (!v->cache_ok || fabsf(v->ve.valor - v->env_val_c) > 1e-4f) {
                    v->env_val_c = v->ve.valor;
                    v->env_amp_c = CbAmp((1.0f - v->ve.valor) * ATEN_MAX);
                }
                ea = v->env_amp_c;
            }
            v->cache_ok = 1;
            float passo = v->passo_c;
            float amp = ea * v->aten_amp_c * GanhoCanal(v->canal);
            if (v->filtro) {
                float fc = v->fc + ml * v->modlfo_fc + me * v->modenv_fc;
                if (fabsf(fc - v->fc_coef) > 5.0f) Coeficientes(v, fc);
            }
            float gl = v->gl_c, gr = v->gr_c;
            float a0 = v->amp_ant, da = (amp - a0) / (float)m;
            v->amp_ant = amp;
            /* no "laço até soltar" (modo 3) o laço para quando a nota é solta */
            int laco = laco_ok && !(z->modo == 3 && v->ve.estagio >= 5);
            float er = v->envio_rev, ec = v->envio_cho;
            rev |= er > 0.0f;
            cho |= ec > 0.0f;
            for (int j = 0; j < m; j++) {
                int ip = (int)v->pos, prox = ip + 1;
                if (laco && prox >= z->laco_fim) prox = z->laco_ini; /* a amostra seguinte, no laço, é a do começo */
                if (ip >= v->n || (!laco && prox >= v->n)) {
                    v->ativa = 0;
                    break;
                }
                float fr = v->pos - (float)ip;
                float s = (float)v->pcm[ip] + ((float)v->pcm[prox] - (float)v->pcm[ip]) * fr;
                if (v->filtro) {
                    float y = v->b0 * s + v->b1 * v->x1 + v->b2 * v->x2 - v->a1 * v->y1 - v->a2 * v->y2;
                    v->x2 = v->x1;
                    v->x1 = s;
                    v->y2 = v->y1;
                    v->y1 = y;
                    s = y;
                }
                s *= a0 + da * (float)j;
                int o = k + j;
                s_mix[2 * o] += s * gl;
                s_mix[2 * o + 1] += s * gr;
                if (er > 0.0f) s_rev_in[o] += s * er;
                if (ec > 0.0f) s_cho_in[o] += s * ec;
                v->pos += passo;
                if (laco && v->pos >= (float)z->laco_fim) v->pos -= (float)(z->laco_fim - z->laco_ini);
            }
        }
    }
    /* o reverb ainda soa ~2 s depois do último envio (o rabo); o chorus só enquanto há envio */
    if (rev) s_efeitos_restam = 2 * MUSICA_TAXA / n + 1;
    if (rev || s_efeitos_restam > 0) {
        Reverb(s_rev_in, s_mix, n);
        if (!rev) s_efeitos_restam--;
    }
    if (cho) Chorus(s_cho_in, s_mix, n);
}

/* ------------------------------------------------------------------ o sequenciador */

static void LimparEfeitos(void)
{
    memset(s_pente, 0, sizeof s_pente);
    memset(s_pente_filtro, 0, sizeof s_pente_filtro);
    memset(s_passa, 0, sizeof s_passa);
    memset(s_cho_linha, 0, sizeof s_cho_linha);
    s_efeitos_restam = 0;
}

static void Usar(const Fonte *f)
{
    memset(s_voz, 0, sizeof s_voz);
    ZerarCanais();
    LimparEfeitos();
    s_f = *f;
    s_prox = 0;
    s_tempo = 0;
    s_notas = s_vozes_max = s_nivel = s_pico = s_blocos = 0;
}

static float s_volume = 1.0f; /* o volume das opções (Musica_Volume) */

static int s_mono;
void Musica_Mono(int mono) { s_mono = mono != 0; }

void Musica_Volume(int pct) { s_volume = (float)(pct < 0 ? 0 : (pct > 100 ? 100 : pct)) / 100.0f; }

void Musica_VolumeCena(int pct) { s_volume_cena = (float)(pct < 0 ? 0 : (pct > 100 ? 100 : pct)) / 100.0f; }

static const Banco *BancoAtual(void)
{
    if (!s_b_pronto) {
        Banco b = { g_MusicaEventos, g_MusicaFaixas, g_MusicaFaixasCount, g_MusicaZonas, g_MusicaZonasCount, g_MusicaPcm, g_MusicaAmostras, g_MusicaMods };
        s_b = b;
        s_b_pronto = 1;
    }
    return &s_b;
}

/* a vaga da faixa em áudio n (musica_audio.h): a k-ésima faixa em áudio do banco fica na vaga k */
static int VagaDaFaixa(int n)
{
    const Banco *b = BancoAtual();
    int k = 0;
    for (int i = 0; i < n && i < b->n_faixas; i++) k += b->faixas[i].ogg != 0;
    return k < MUSAUDIO_VAGAS - 1 ? k : -1;
}

int Musica_PrepararAudio(char *msg, int max)
{
    const Banco *b = BancoAtual();
    int prontas = 0, faltou = 0;
    u32 t0 = cpu_ticks();
    for (int i = 0; i < b->n_faixas; i++) {
        if (!b->faixas[i].ogg) continue;
        int v = VagaDaFaixa(i);
        if (v >= 0 && MusAudio_Preparar(v, b->faixas[i].ogg, b->faixas[i].ogg_tam)) prontas++;
        else faltou++;
    }
    snprintf(msg, (size_t)max, "%d faixa(s) em audio preparada(s) em %u ms%s%s", prontas, (unsigned)((cpu_ticks() - t0) / 294912u),
             faltou ? "; nao preparou: " : "", faltou ? MusAudio_Erro() : "");
    return faltou == 0 ? prontas : -1;
}

static void UsarFaixa(int n, int repetir)
{
    const Banco *b = BancoAtual();
    Fonte f = { b->ev + b->faixas[n].ev_ini, b->faixas[n].ev_n, b->zonas, b->n_zonas, b->pcm, b->amostras, b->mods };
    Usar(&f);
    s_repetir = repetir;
    s_faixa = n;
    s_audio = b->faixas[n].ogg != 0;
    if (s_audio) {
        /* a vaga já preparada no carregamento (a troca não engasga); se não foi, prepara agora */
        int v = VagaDaFaixa(n);
        if (v >= 0 && !MusAudio_Pronta(v)) MusAudio_Preparar(v, b->faixas[n].ogg, b->faixas[n].ogg_tam);
        s_tocando = v >= 0 && MusAudio_Tocar(v);
    } else {
        MusAudio_Parar();
        s_tocando = f.n_ev > 0;
    }
}

/* o passo do fade por amostra de saída para durar tantos quadros */
static float PassoFade(int quadros)
{
    return 1.0f / ((float)quadros * (float)MUSICA_TAXA / 60.0f);
}

int Musica_TocarFaixa(int n, int repetir, int fade)
{
    const Banco *b = BancoAtual();
    if (n < 0 || n >= b->n_faixas) return 0;
    if (s_pronto) Som_FormatoFluxo(MUSICA_TAXA, 2);
    if (fade <= 0) {
        UsarFaixa(n, repetir);
        s_proxima = -1;
        s_fade = 1.0f;
        s_fade_passo = 0.0f;
        return 1;
    }
    s_fade_vel = PassoFade(fade);
    if (!s_tocando) {
        /* nada tocando: a nova sobe do zero */
        UsarFaixa(n, repetir);
        s_proxima = -1;
        s_fade = 0.0f;
        s_fade_passo = s_fade_vel;
        return 1;
    }
    s_proxima = n;
    s_proxima_repetir = repetir;
    s_fade_passo = -s_fade_vel;
    return 1;
}

static int s_nc = -1, s_nc_repetir, s_nc_fade; /* F45: a faixa que espera o compasso (-1 = nenhuma) */
static unsigned int s_nc_trocou;              /* o tempo (em amostras de 48000) da última troca no compasso */

int Musica_TocarFaixaNoCompasso(int n, int repetir, int fade)
{
    const Banco *b = BancoAtual();
    if (n < 0 || n >= b->n_faixas) return 0;
    unsigned int c = s_faixa >= 0 && s_faixa < b->n_faixas ? b->faixas[s_faixa].compasso : 0u;
    if (!s_tocando || s_audio || c == 0u) {
        s_nc = -1;
        return Musica_TocarFaixa(n, repetir, fade);
    }
    s_nc = n;
    s_nc_repetir = repetir;
    s_nc_fade = fade;
    return 1;
}

/* F45: no bloco que passa a virada do compasso, a faixa que esperava entra */
static void TrocarNoCompasso(unsigned int ini, unsigned int fim)
{
    if (s_nc < 0) return;
    const Banco *b = BancoAtual();
    unsigned int c = s_faixa >= 0 && s_faixa < b->n_faixas ? b->faixas[s_faixa].compasso : 0u;
    if (c != 0u && ini / c == fim / c) return;
    int k = s_nc;
    s_nc = -1;
    s_nc_trocou = c != 0u ? fim / c * c : fim;
    Musica_TocarFaixa(k, s_nc_repetir, s_nc_fade);
}

void Musica_Parar(int fade)
{
    s_nc = -1;
    if (fade <= 0 || !s_tocando) {
        s_tocando = 0;
        s_proxima = -1;
        s_faixa = -1;
        s_fade = 1.0f;
        s_fade_passo = 0.0f;
        memset(s_voz, 0, sizeof s_voz);
        MusAudio_Parar();
        s_audio = 0;
        return;
    }
    s_proxima = -2;
    s_fade_passo = -PassoFade(fade);
}

int Musica_FaixaPorNome(const char *nome)
{
    const Banco *b = BancoAtual();
    for (int i = 0; nome && i < b->n_faixas; i++)
        if (b->faixas[i].nome && strcmp(b->faixas[i].nome, nome) == 0) return i;
    return -1;
}

int Musica_Faixa(void)
{
    return s_proxima >= 0 ? s_proxima : (s_proxima == -2 || !s_tocando ? -1 : s_faixa);
}

int Musica_Faixas(void)
{
    return BancoAtual()->n_faixas;
}

const char *Musica_NomeFaixa(int n)
{
    const Banco *b = BancoAtual();
    return n >= 0 && n < b->n_faixas && b->faixas[n].nome ? b->faixas[n].nome : "";
}

/* avança o sequenciador e gera n amostras em s_saida */
static void Gerar(int n)
{
    if (s_prox < 0) {
        s_prox = 0;
        s_tempo = 0;
    }
    /* os eventos dentro deste bloco (o tempo dos eventos é de 48000/s; a saída, MUSICA_TAXA) */
    unsigned int fim = s_tempo + (unsigned int)n * (48000 / MUSICA_TAXA), ini = s_tempo;
    while (s_tocando && s_prox >= 0 && s_prox < s_f.n_ev && s_f.ev[s_prox].amostra < fim) Evento(&s_f.ev[s_prox++]);
    s_tempo = fim;
    TrocarNoCompasso(ini, fim);
    Misturar(n);
    /* a faixa em áudio (item 42a): o Vorbis no lugar das notas */
    if (s_audio && s_tocando && MusAudio_Misturar(s_mix, n, s_repetir) < n && !MusAudio_Aberta()) {
        s_tocando = 0;
        s_audio = 0;
    }
    /* a voz em fluxo (item 29c, voz.c) por cima da música, que abaixa pela metade enquanto ela fala */
    int com_voz = Voz_Tocando();
    float musica = s_volume * s_volume_cena * (com_voz ? 0.5f : 1.0f);
    /* o fade da troca de faixa (item 49i): o ganho anda amostra a amostra; no zero, a próxima entra (ou para) */
    for (int i = 0; i < n; i++) {
        float g = musica * s_fade;
        s_mix[2 * i] *= g;
        s_mix[2 * i + 1] *= g;
        if (s_fade_passo != 0.0f) {
            s_fade += s_fade_passo;
            if (s_fade >= 1.0f) {
                s_fade = 1.0f;
                s_fade_passo = 0.0f;
            } else if (s_fade <= 0.0f) {
                s_fade = 0.0f;
                s_fade_passo = 0.0f;
            }
        }
    }
    if (s_fade <= 0.0f && s_fade_passo == 0.0f && s_proxima != -1) {
        if (s_proxima == -2) {
            s_tocando = 0;
            s_faixa = -1;
            memset(s_voz, 0, sizeof s_voz);
            MusAudio_Parar();
            s_audio = 0;
            s_fade = 1.0f;
        } else {
            UsarFaixa(s_proxima, s_proxima_repetir);
            s_fade_passo = s_fade_vel;
        }
        s_proxima = -1;
    }
    int pico = 0;
    for (int i = 0; i < 2 * n; i++) {
        float x = s_mix[i];
        int v = x > 32767.0f ? 32767 : x < -32768.0f ? -32768 : (int)x;
        s_saida[i] = (short)v;
        if (v > pico) pico = v;
        if (-v > pico) pico = -v;
    }
    int com_amb = Amb_Tocando();
    if (com_voz || com_amb) {
        /* a voz e o ambiente (item 49j) em 16 bits somados à música pela MMI (simd.c, item 30), com a saturação nas duas
         * pontas */
        static float vf[2 * 512];
        static short vs[2 * 512] __attribute__((aligned(16)));
        int m2 = n > 512 ? 512 : n;
        for (int i = 0; i < 2 * m2; i++) vf[i] = 0.0f;
        if (com_voz) Voz_Misturar(vf, m2);
        if (com_amb) Amb_Misturar(vf, m2);
        for (int i = 0; i < 2 * m2; i++) {
            float x = vf[i];
            vs[i] = (short)(x > 32767.0f ? 32767 : x < -32768.0f ? -32768 : (int)x);
        }
        Simd_SomarSat16(s_saida, vs, 2 * m2);
    }
    s_nivel = pico;
    if (pico > s_pico) s_pico = pico;
    s_blocos++;
}

int Musica_Iniciar(void)
{
    if (s_pronto) return 1;
    if (!Som_FormatoFluxo(MUSICA_TAXA, 2)) return 0;
    s_pronto = 1;
    return 1;
}

void Musica_Tocar(int repetir)
{
    if (BancoAtual()->n_faixas > 0) {
        Musica_TocarFaixa(0, repetir, 0);
        return;
    }
    Fonte f = { g_MusicaEventos, g_MusicaEventosCount, g_MusicaZonas, g_MusicaZonasCount, g_MusicaPcm, g_MusicaAmostras, g_MusicaMods };
    Usar(&f);
    if (s_pronto) Som_FormatoFluxo(MUSICA_TAXA, 2); /* um vídeo pode ter trocado o formato do fluxo */
    s_repetir = repetir;
    s_tocando = g_MusicaEventosCount > 0;
    s_faixa = -1;
}

void Musica_Quadro(void)
{
    if (!s_pronto || (!s_tocando && !Voz_Tocando() && !Amb_Tocando())) return; /* a voz e o ambiente saem pelo mesmo fluxo, com ou sem música */
    if (!Som_FormatoFluxo(MUSICA_TAXA, 2)) return; /* depois de um vídeo com som, o fluxo volta ao formato da música */
    /* mantém o fluxo do audsrv alimentado p/ 30 fps (2x384 = 768 amostras = 32 ms, sem espiral de FPS!) */
    for (int b = 0; b < 2 && audsrv_available() >= 384 * 4; b++) {
        Gerar(384);
        if (s_mono)
            for (int i = 0; i < 384; i++) s_saida[2 * i] = s_saida[2 * i + 1] = (short)((s_saida[2 * i] + s_saida[2 * i + 1]) >> 1);
        audsrv_play_audio((const char *)s_saida, 384 * 4);
    }
}

void Musica_Estado(int *notas, int *vozes_max, int *nivel, int *blocos)
{
    *notas = s_notas;
    *vozes_max = s_vozes_max;
    *nivel = s_pico;
    *blocos = s_blocos;
}

/* ------------------------------------------------------------------ MUSICATEST */

/* os moduladores padrão da especificação SoundFont 2.04 (8.4), escritos a partir da especificação (nenhum código do
 * FluidSynth, que é LGPL, entra aqui); o do corte do filtro só vale acima da velocidade 64, como os sintetizadores
 * costumam fazer. São os mesmos que o Ps2Musica.cs põe em toda zona (o teste de unidade do C# confere as duas listas) */
static const MusicaMod s_mods_padrao[] = {
    { 0x0502, G_ATEN, 960, 0x0000, 0 },     /* velocidade -> atenuação (côncava, do máximo para o mínimo) */
    { 0x0102, G_FC, -2400, 0x0C02, 0 },     /* velocidade -> corte do filtro (só acima de 64: a fonte 2 é a chave) */
    { 0x000D, G_VIBLFO_TOM, 50, 0x0000, 0 }, /* pressão do canal -> vibrato */
    { 0x0081, G_VIBLFO_TOM, 50, 0x0000, 0 }, /* CC1 (modulação) -> vibrato */
    { 0x0587, G_ATEN, 960, 0x0000, 0 },     /* CC7 (volume) -> atenuação */
    { 0x028A, G_PAN, 1000, 0x0000, 0 },     /* CC10 (pan) -> pan */
    { 0x058B, G_ATEN, 960, 0x0000, 0 },     /* CC11 (expressão) -> atenuação */
    { 0x00DB, G_REVERB, 200, 0x0000, 0 },   /* CC91 -> envio ao reverb */
    { 0x00DD, G_CHORUS, 200, 0x0000, 0 },   /* CC93 -> envio ao chorus */
    { 0x020E, G_FINO, 12700, 0x0010, 0 },   /* pitch bend -> afinação, vezes a faixa do RPN 0 */
};
#define MODS_PADRAO (int)(sizeof s_mods_padrao / sizeof s_mods_padrao[0])

/* os geradores com os valores padrão da especificação */
static void ZonaPadrao(MusicaZona *z)
{
    memset(z, 0, sizeof *z);
    z->nota_max = z->vel_max = 127;
    z->g[G_FC] = 13500;
    for (int i = 21; i <= 28; i++)
        if (i != 22 && i != 24) z->g[i] = -12000;
    z->g[30] = -12000;
    for (int i = 33; i <= 36; i++) z->g[i] = -12000;
    z->g[38] = -12000;
    z->g[G_TECLA] = z->g[G_VEL] = -1;
    z->g[G_ESCALA] = 100;
    z->mod_n = MODS_PADRAO;
}

static short Tc(float s) { return (short)lrintf(1200.0f * log2f(s)); }

/* a frequência pelo número de cruzamentos do zero (subindo) no canal esquerdo de s_saida */
static float Frequencia(const short *s, int n)
{
    int cruz = 0, primeiro = -1, ultimo = -1;
    for (int i = 1; i < n; i++)
        if (s[2 * (i - 1)] < 0 && s[2 * i] >= 0) {
            if (primeiro < 0) primeiro = i;
            ultimo = i;
            cruz++;
        }
    if (cruz < 2) return 0.0f;
    return (float)(cruz - 1) * (float)MUSICA_TAXA / (float)(ultimo - primeiro);
}

static float Rms(const short *s, int n)
{
    float a = 0.0f;
    for (int i = 0; i < n; i++) a += (float)s[2 * i] * (float)s[2 * i];
    return sqrtf(a / (float)n);
}

/* toca os eventos e devolve a média RMS (canal esquerdo) dos blocos b0..b1 de 480 amostras; f0/f1: o menor e o maior tom
 * medido bloco a bloco nesses blocos */
static float Tocar(const MusicaEvento *ev, int n_ev, const MusicaZona *zona, int b0, int b1, float *f0, float *f1)
{
    static short seno[64];
    for (int i = 0; i < 64; i++) seno[i] = (short)(16000.0f * sinf(6.2831853f * (float)i / 64.0f));
    static const MusicaAmostra am = { 0, 64, 28160 }; /* um ciclo em 64 amostras a 28160 Hz = 440 Hz (nota-raiz 69) */
    Fonte f = { ev, n_ev, zona, 1, seno, &am, s_mods_padrao };
    Usar(&f);
    s_repetir = 0;
    s_tocando = 1;
    float soma = 0.0f, menor = 1e9f, maior = 0.0f;
    for (int b = 0; b <= b1; b++) {
        Gerar(480);
        if (b < b0) continue;
        soma += Rms(s_saida, 480);
        float fr = Frequencia(s_saida, 480);
        if (fr > 0.0f && fr < menor) menor = fr;
        if (fr > maior) maior = fr;
    }
    if (f0) *f0 = menor;
    if (f1) *f1 = maior;
    return soma / (float)(b1 - b0 + 1);
}

int Musica_Teste(char *msg, int max)
{
    MusicaZona zona;
    ZonaPadrao(&zona);
    zona.raiz = 69;
    zona.laco_fim = 64;
    zona.modo = 1;
    zona.g[34] = Tc(0.002f);
    zona.g[36] = Tc(0.01f);
    zona.g[38] = Tc(0.03f);
    /* 1) o tom: lá 440 de 0 a 0,25 s; lá 880 (nota 81) de 0,3 a 0,55 s; fim em 0,8 s (blocos de 20 ms) */
    static const MusicaEvento ev1[] = {
        { 0, MUSICA_EV_LIGA, 0, 69, 127 },     { 12000, MUSICA_EV_DESLIGA, 0, 69, 0 },
        { 14400, MUSICA_EV_LIGA, 0, 81, 127 }, { 26400, MUSICA_EV_DESLIGA, 0, 81, 0 },
        { 38400, MUSICA_EV_FIM, 0, 0, 0 },
    };
    Fonte f = { ev1, 5, &zona, 1, 0, 0, s_mods_padrao };
    float f1 = 0, f2 = 0;
    int silencio = 1, notas = 0;
    u32 t0 = cpu_ticks();
    {
        static short seno[64];
        for (int i = 0; i < 64; i++) seno[i] = (short)(16000.0f * sinf(6.2831853f * (float)i / 64.0f));
        static const MusicaAmostra am = { 0, 64, 28160 };
        f.pcm = seno;
        f.amostras = &am;
        Usar(&f);
        s_repetir = 0;
        s_tocando = 1;
        for (int b = 0; b < 40; b++) {
            Gerar(480);
            if (b == 5) f1 = Frequencia(s_saida, 480);
            if (b == 21) f2 = Frequencia(s_saida, 480);
            if (b >= 32 && s_nivel > 0) silencio = 0;
        }
        notas = s_notas;
    }
    u32 ciclos = cpu_ticks() - t0;
    int ok_tom = notas == 2 && fabsf(f1 - 440.0f) < 6.0f && fabsf(f2 - 880.0f) < 12.0f && silencio;
    /* 2) o filtro: o lá 1760 (nota 93) com o corte em 440 Hz (6900 cents) cai mais de 15 dB (2 polos, 2 oitavas
     * acima); o lá 220 (nota 57), abaixo do corte, quase não muda */
    MusicaEvento ev2[] = { { 0, MUSICA_EV_LIGA, 0, 93, 127 }, { 48000, MUSICA_EV_FIM, 0, 0, 0 } };
    float aberto = Tocar(ev2, 2, &zona, 10, 20, 0, 0);
    MusicaZona zf = zona;
    zf.g[G_FC] = 6900;
    float fechado = Tocar(ev2, 2, &zf, 10, 20, 0, 0);
    ev2[0].d1 = 57;
    float grave_aberto = Tocar(ev2, 2, &zona, 10, 20, 0, 0), grave = Tocar(ev2, 2, &zf, 10, 20, 0, 0);
    float corte_db = 20.0f * log10f(fechado / (aberto > 0 ? aberto : 1)), grave_db = 20.0f * log10f(grave / (grave_aberto > 0 ? grave_aberto : 1));
    int ok_filtro = corte_db < -15.0f && grave_db > -3.5f;
    /* 3) o vibrato: com o CC1 no máximo (50 cents a 8,2 Hz), o tom medido em blocos de 20 ms varia mais de 3%; sem ele,
     * menos de 1% */
    MusicaEvento ev3[] = { { 0, MUSICA_EV_CONTROLE, 0, 1, 127 }, { 0, MUSICA_EV_LIGA, 0, 69, 127 }, { 96000, MUSICA_EV_FIM, 0, 0, 0 } };
    float v0, v1, s0, s1;
    Tocar(ev3, 3, &zona, 5, 30, &v0, &v1);
    ev3[0].d2 = 0;
    Tocar(ev3, 3, &zona, 5, 30, &s0, &s1);
    float vib = v1 / (v0 > 0 ? v0 : 1), sem_vib = s1 / (s0 > 0 ? s0 : 1);
    int ok_vib = vib > 1.03f && sem_vib < 1.01f;
    /* 4) o pitch bend com a faixa de 12 semitons pelo RPN 0: o bend no máximo leva o lá 440 a ~880 */
    static const MusicaEvento ev4[] = {
        { 0, MUSICA_EV_CONTROLE, 0, 101, 0 }, { 0, MUSICA_EV_CONTROLE, 0, 100, 0 }, { 0, MUSICA_EV_CONTROLE, 0, 6, 12 },
        { 0, MUSICA_EV_PITCH, 0, 127, 127 }, { 0, MUSICA_EV_LIGA, 0, 69, 127 },     { 48000, MUSICA_EV_FIM, 0, 0, 0 },
    };
    float b0, b1;
    Tocar(ev4, 6, &zona, 5, 10, &b0, &b1);
    int ok_bend = fabsf(b0 - 880.0f) < 18.0f;
    /* 5) a velocidade: 40 contra 127 cai o que a curva côncava do modulador padrão manda (960 cB x côncava(1 - 40/127)) */
    MusicaEvento ev5[] = { { 0, MUSICA_EV_LIGA, 0, 69, 127 }, { 48000, MUSICA_EV_FIM, 0, 0, 0 } };
    float forte = Tocar(ev5, 2, &zona, 5, 10, 0, 0);
    ev5[0].d2 = 40;
    float fraco = Tocar(ev5, 2, &zona, 5, 10, 0, 0);
    /* atenuação em cB = 960 x côncava(1 - x) = 960 x (-(20/96) log10(x^2)), com x = 40/127; em dB = cB / 10 */
    float x = 40.0f / 127.0f, esperado_db = -(960.0f * (-(20.0f / 96.0f) * log10f(x * x))) / 10.0f;
    float vel_db = 20.0f * log10f(fraco / (forte > 0 ? forte : 1));
    int ok_vel = fabsf(vel_db - esperado_db) < 1.0f;
    /* 6) o reverb: com o CC91 no máximo (envio de 20%), depois da nota acabar (solta de 30 ms) ainda há som de 100 a
     * 300 ms; sem ele, silêncio */
    MusicaEvento ev6[] = { { 0, MUSICA_EV_CONTROLE, 0, 91, 127 }, { 0, MUSICA_EV_LIGA, 0, 69, 127 }, { 4800, MUSICA_EV_DESLIGA, 0, 69, 0 },
                           { 96000, MUSICA_EV_FIM, 0, 0, 0 } };
    float rabo = Tocar(ev6, 4, &zona, 10, 15, 0, 0);
    ev6[0].d2 = 0;
    float seco = Tocar(ev6, 4, &zona, 10, 15, 0, 0);
    int ok_rev = rabo > 20.0f && seco < 1.0f;
    /* 7) a classe exclusiva: duas notas da mesma classe; 50 ms depois da 2ª, só ela soa */
    MusicaZona zx = zona;
    zx.classe = 1;
    static const MusicaEvento ev7[] = { { 0, MUSICA_EV_LIGA, 0, 69, 127 }, { 2400, MUSICA_EV_LIGA, 0, 72, 127 }, { 48000, MUSICA_EV_FIM, 0, 0, 0 } };
    Tocar(ev7, 3, &zx, 0, 5, 0, 0);
    int ativas = 0;
    for (int i = 0; i < MUSICA_VOZES; i++) ativas += s_voz[i].ativa;
    int ok_excl = ativas == 1 && s_notas == 2;
    /* o custo com 16 vozes juntas, com o filtro e o reverb ligados: 1 s de mistura (o EE a 294,912 MHz) */
    MusicaEvento ev8[] = { { 0, MUSICA_EV_CONTROLE, 0, 91, 100 }, { 96000, MUSICA_EV_FIM, 0, 0, 0 } };
    static short seno8[64];
    for (int i = 0; i < 64; i++) seno8[i] = (short)(16000.0f * sinf(6.2831853f * (float)i / 64.0f));
    static const MusicaAmostra am8 = { 0, 64, 28160 };
    Fonte f8 = { ev8, 2, &zf, 1, seno8, &am8, s_mods_padrao };
    Usar(&f8);
    s_tocando = 1;
    Gerar(32);
    for (int k = 0; k < 16; k++) Ligar(0, 57 + k, 100);
    u32 t1 = cpu_ticks();
    for (int b = 0; b < 50; b++) Misturar(480);
    u32 ms16 = (cpu_ticks() - t1) / 294912u;
    memset(s_voz, 0, sizeof s_voz);
    s_tocando = 0;
    int ok = ok_tom && ok_filtro && ok_vib && ok_bend && ok_vel && ok_rev && ok_excl;
    snprintf(msg, (size_t)max,
             "notas %d, tom %.1f e %.1f Hz, silencio %d; filtro %.1f dB (grave %.1f); vibrato %.3f (sem %.3f); bend %.0f Hz; "
             "velocidade %.1f dB (esperado %.1f); reverb %.0f (seco %.0f); exclusiva %d voz; 0,8 s em %u ms; 16 vozes com filtro e reverb: %u ms por segundo",
             notas, (double)f1, (double)f2, silencio, (double)corte_db, (double)grave_db, (double)vib, (double)sem_vib, (double)b0,
             (double)vel_db, (double)esperado_db, (double)rabo, (double)seco, ativas, ciclos / 294912u, ms16);
    return ok;
}

/* as duas faixas de teste (o MUSICAFAIXA e o MUSICACOMBATE): a "calma" (o lá 69 segurado 10 s) e a "chefe" (o lá 81) */
static Banco BancoDuasFaixas(void)
{
    static MusicaZona zona;
    ZonaPadrao(&zona);
    zona.raiz = 69;
    zona.laco_fim = 64;
    zona.modo = 1;
    zona.g[34] = Tc(0.002f);
    zona.g[36] = Tc(0.01f);
    zona.g[38] = Tc(0.03f);
    static short seno[64];
    for (int i = 0; i < 64; i++) seno[i] = (short)(16000.0f * sinf(6.2831853f * (float)i / 64.0f));
    static const MusicaAmostra am = { 0, 64, 28160 };
    /* a faixa "calma" (o lá 69 segurado 10 s) e a "chefe" (o lá 81 segurado 10 s), cada uma com o fim dela */
    static const MusicaEvento ev[] = {
        { 0, MUSICA_EV_LIGA, 0, 69, 127 }, { 480000, MUSICA_EV_DESLIGA, 0, 69, 0 }, { 480000, MUSICA_EV_FIM, 0, 0, 0 },
        { 0, MUSICA_EV_LIGA, 0, 81, 127 }, { 480000, MUSICA_EV_DESLIGA, 0, 81, 0 }, { 480000, MUSICA_EV_FIM, 0, 0, 0 },
    };
    static const MusicaFaixa fx[] = { { "calma", 0, 3, 0, 0, 0 }, { "chefe", 3, 3, 0, 0, 0 } };
    Banco t = { ev, fx, 2, &zona, 1, seno, &am, s_mods_padrao };
    return t;
}

int Musica_TesteFaixas(char *msg, int max)
{
    Banco antes = *BancoAtual();
    s_b = BancoDuasFaixas();
    int erros = 0;
    float vol_antes = s_volume;
    s_volume = 1.0f;
    s_volume_cena = 1.0f;
    int a = Musica_FaixaPorNome("calma"), c = Musica_FaixaPorNome("chefe");
    erros += a != 0 || c != 1 || Musica_FaixaPorNome("nao_tem") != -1 || Musica_Faixas() != 2 || strcmp(Musica_NomeFaixa(1), "chefe") != 0;
    erros += !Musica_TocarFaixa(a, 1, 0) || Musica_TocarFaixa(5, 1, 0);
    for (int b = 0; b < 10; b++) Gerar(480); /* 0,2 s: o envelope chegou no sustentar */
    int cheio = s_nivel;
    /* metade do volume da cena = o nível pela metade */
    Musica_VolumeCena(50);
    Gerar(480);
    int metade = s_nivel;
    Musica_VolumeCena(100);
    Gerar(480);
    erros += cheio < 500 || metade < cheio * 4 / 10 || metade > cheio * 6 / 10 || Musica_Faixa() != 0;
    /* a troca com fade de 6 quadros (0,1 s = 2400 amostras = 5 blocos de 480): a primeira abaixa, a segunda entra do zero */
    Musica_TocarFaixa(c, 1, 6);
    erros += Musica_Faixa() != 1 || s_faixa != 0;
    Gerar(480);
    Gerar(480); /* o 2º bloco já começa no ganho 0,8 */
    int caindo = s_nivel;
    for (int b = 0; b < 5; b++) Gerar(480);
    int trocou = s_faixa == 1 && s_tocando, entrando = s_nivel;
    for (int b = 0; b < 10; b++) Gerar(480);
    int subiu = s_nivel;
    erros += caindo >= cheio || !trocou || entrando >= cheio || subiu < cheio * 8 / 10 || s_fade != 1.0f;
    /* parar com fade: depois do fade, nada toca */
    Musica_Parar(6);
    for (int b = 0; b < 8; b++) Gerar(480);
    erros += s_tocando || Musica_Faixa() != -1;
    /* de volta ao banco do projeto, parado */
    s_b = antes;
    Musica_Parar(0);
    s_volume = vol_antes;
    snprintf(msg, (size_t)max, "2 faixas pelo nome; o nivel cheio %d, na metade do volume da cena %d; o fade da troca: %d caindo, %d na entrada da nova, %d de volta; o parar com fade",
             cheio, metade, caindo, entrando, subiu);
    return erros == 0;
}

int Musica_TesteCompasso(char *msg, int max)
{
    Banco antes = *BancoAtual();
    s_b = BancoDuasFaixas();
    /* as mesmas duas faixas, com o compasso de 9600 amostras (0,2 s) e depois sem compasso */
    static MusicaFaixa fx[2];
    memcpy(fx, s_b.faixas, sizeof fx);
    fx[0].compasso = fx[1].compasso = 9600u;
    s_b.faixas = fx;
    int erros = 0;
    Musica_TocarFaixa(0, 1, 0);
    for (int b = 0; b < 3; b++) Gerar(480);
    unsigned int pedido = s_tempo;
    erros += !Musica_TocarFaixaNoCompasso(1, 1, 0) || s_faixa != 0;
    int blocos = 0;
    while (s_faixa == 0 && blocos < 40) {
        Gerar(480);
        blocos++;
    }
    unsigned int trocou = s_nc_trocou;
    erros += s_faixa != 1 || trocou % 9600u != 0u || trocou <= pedido || trocou - pedido > 9600u;
    /* sem o compasso: na hora */
    fx[0].compasso = fx[1].compasso = 0u;
    erros += !Musica_TocarFaixaNoCompasso(0, 1, 0) || s_faixa != 0;
    s_b = antes;
    Musica_Parar(0);
    snprintf(msg, (size_t)max, "a troca pedida em %u entrou em %u (o compasso de 9600, %d bloco(s) depois); sem compasso, na hora: %s",
             pedido, trocou, blocos, s_faixa == -1 ? "parada no fim" : "?");
    return erros == 0;
}

/* MUSICACAMADAS (F32): as camadas nos canais 0, 1 e 2, a troca de 1,5 s, um quadro de 1/60 s (400 amostras) por vez:
 * a ameaça 0,5 põe a tensão (a metade em 0,75 s), 1 a perseguição com a calma a 30%, 0 volta à calma; nenhum quadro
 * muda o volume mais que o passo; o canal fora das camadas fica cheio; desligadas, tudo cheio. */
int Musica_TesteCamadas(char *msg, int max)
{
    unsigned int canais[3];
    float vol[3], alvo[3], passo = s_cam_passo, raio = s_cam_raio;
    memcpy(canais, s_cam_canais, sizeof canais);
    memcpy(vol, s_cam_vol, sizeof vol);
    memcpy(alvo, s_cam_alvo, sizeof alvo);
    Musica_Camadas(1u, 2u, 4u, 1.5f, 10.0f);
    int erros = s_cam_vol[0] != 1.0f || s_cam_vol[1] != 0.0f || s_cam_vol[2] != 0.0f;
    const float pq = 400.0f / (1.5f * (float)MUSICA_TAXA) + 1e-4f; /* o máximo por quadro */
    float salto = 0.0f, meio = 0.0f, r[3][3];
    static const float ameacas[3] = { 0.5f, 1.0f, 0.0f };
    for (int f = 0; f < 3; f++) {
        Musica_Ameaca(ameacas[f]);
        for (int q = 0; q < 100; q++) {
            float a = s_cam_vol[f == 0 ? 1 : 2];
            AndarCamadas(400);
            float d = fabsf(s_cam_vol[f == 0 ? 1 : 2] - a);
            if (d > salto) salto = d;
            if (f == 0 && q == 44) meio = s_cam_vol[1];
        }
        memcpy(r[f], s_cam_vol, sizeof r[f]);
    }
    erros += fabsf(meio - 0.5f) > 0.02f;
    erros += r[0][0] != 1.0f || r[0][1] != 1.0f || r[0][2] != 0.0f;
    erros += fabsf(r[1][0] - 0.3f) > 1e-4f || r[1][1] != 1.0f || r[1][2] != 1.0f;
    erros += r[2][0] != 1.0f || r[2][1] != 0.0f || r[2][2] != 0.0f;
    erros += salto > pq;
    Musica_Ameaca(1.0f);
    AndarCamadas(400);
    erros += GanhoCanal(2) != s_cam_vol[2] || GanhoCanal(5) != 1.0f;
    Musica_Camadas(0u, 0u, 0u, 1.5f, 10.0f);
    erros += GanhoCanal(1) != 1.0f || Musica_CamadasRaio() != 0.0f;
    memcpy(s_cam_canais, canais, sizeof canais);
    memcpy(s_cam_vol, vol, sizeof vol);
    memcpy(s_cam_alvo, alvo, sizeof alvo);
    s_cam_passo = passo;
    s_cam_raio = raio;
    snprintf(msg, (size_t)max, "ameaca 0,5: tensao %.2f em 0,75 s, (%.2f %.2f %.2f) em 1,7 s; 1: (%.2f %.2f %.2f); 0: (%.2f %.2f %.2f); o maior passo por quadro %.4f (teto %.4f)",
             (double)meio, (double)r[0][0], (double)r[0][1], (double)r[0][2], (double)r[1][0], (double)r[1][1], (double)r[1][2],
             (double)r[2][0], (double)r[2][1], (double)r[2][2], (double)salto, (double)pq);
    return erros == 0;
}

/* MUSICACOMBATE (item 50g): a música de combate automática com as duas faixas de teste, fora da linha, um quadro de
 * 1/60 s (400 amostras) por vez: sem inimigo nada muda; o 1º que persegue troca para a de combate com o fade; um
 * instante sem ninguém não volta (a espera); a espera inteira sem ninguém volta para a de antes com o fade; o script que
 * troca a música no meio manda (a engine não briga); o desligar devolve a de antes. */
int Musica_TesteCombate(char *msg, int max)
{
    Banco antes = *BancoAtual();
    s_b = BancoDuasFaixas();
    float vol_antes = s_volume;
    s_volume = 1.0f;
    s_volume_cena = 1.0f;
    int erros = 0;
    const int calma = 0, luta = 1;
    Musica_TocarFaixa(calma, 1, 0);
    for (int q = 0; q < 12; q++) Gerar(400);
    int cheio = s_nivel;
    erros += !MusCombate_Definir(luta, 6, 12, 30) || MusCombate_Definir(5, 6, 12, 30);
    MusCombate_Definir(luta, 6, 12, 30);
    /* ninguém perseguindo: a calma segue */
    for (int q = 0; q < 20; q++) {
        MusCombate_Quadro(0);
        Gerar(400);
    }
    int sem_inimigo = Musica_Faixa() == calma && !MusCombate_EmCombate() && s_faixa == calma;
    erros += !sem_inimigo;
    /* um inimigo persegue: a faixa de combate entra pelo fade (6 quadros caindo, 6 subindo) */
    int q_troca = -1, menor = cheio;
    for (int q = 0; q < 40; q++) {
        MusCombate_Quadro(1);
        Gerar(400);
        if (q_troca < 0 && s_faixa == luta) q_troca = q;
        if (s_nivel < menor) menor = s_nivel;
    }
    int luta_cheia = s_nivel;
    erros += !MusCombate_EmCombate() || s_faixa != luta || Musica_Faixa() != luta || q_troca < 4 || q_troca > 7 ||
             menor > cheio / 2 || luta_cheia < cheio * 8 / 10 || MusCombate_Anterior() != calma;
    /* 10 quadros sem ninguém (perdeu o jogador de vista) e de novo perseguindo: não volta */
    for (int q = 0; q < 10; q++) {
        MusCombate_Quadro(0);
        Gerar(400);
    }
    MusCombate_Quadro(1);
    Gerar(400);
    int ent, sai;
    MusCombate_Contagem(&ent, &sai);
    int segurou = MusCombate_EmCombate() && s_faixa == luta && ent == 1 && sai == 0;
    erros += !segurou;
    /* ninguém mais: na espera (30 quadros) volta para a calma, com o fade de saída (12 + 12) */
    int q_volta = -1;
    for (int q = 0; q < 60; q++) {
        MusCombate_Quadro(0);
        Gerar(400);
        if (q_volta < 0 && !MusCombate_EmCombate()) q_volta = q;
    }
    int volta_cheia = s_nivel;
    MusCombate_Contagem(&ent, &sai);
    erros += q_volta != 29 || s_faixa != calma || Musica_Faixa() != calma || s_fade != 1.0f || volta_cheia < cheio * 8 / 10 || sai != 1;
    /* o script troca a música no meio do combate: a engine não devolve a de antes nem volta para a luta */
    for (int q = 0; q < 20; q++) {
        MusCombate_Quadro(1);
        Gerar(400);
    }
    Musica_TocarFaixa(calma, 1, 0); /* o ps2.musica do script */
    int brigou = 0;
    for (int q = 0; q < 40; q++) {
        MusCombate_Quadro(1);
        Gerar(400);
        brigou += Musica_Faixa() != calma || MusCombate_EmCombate();
    }
    erros += brigou;
    /* o combate acabou (a espera sem ninguém) e um inimigo novo: a engine volta a trocar */
    for (int q = 0; q < 30; q++) {
        MusCombate_Quadro(0);
        Gerar(400);
    }
    MusCombate_Quadro(1);
    MusCombate_Contagem(&ent, &sai);
    int de_novo = MusCombate_EmCombate() && Musica_Faixa() == luta && ent == 3;
    erros += !de_novo;
    /* a troca de sala desliga: a de antes volta */
    MusCombate_Desligar();
    erros += Musica_Faixa() != calma || MusCombate_Faixa() != -1 || MusCombate_EmCombate();
    MusCombate_Quadro(1);
    erros += MusCombate_EmCombate();
    s_b = antes;
    Musica_Parar(0);
    s_volume = vol_antes;
    snprintf(msg, (size_t)max, "a luta entrou no quadro %d do fade (nivel %d -> %d -> %d); %s; a calma voltou %d quadros depois do ultimo (nivel %d); o script %s; de novo %s; o desligar devolveu",
             q_troca, cheio, menor, luta_cheia, segurou ? "10 quadros sem ninguem segurou" : "VOLTOU num instante", q_volta + 1, volta_cheia,
             brigou ? "e a engine BRIGARAM" : "mandou", de_novo ? "entrou" : "NAO entrou");
    return erros == 0;
}

int Musica_TesteAudio(const unsigned char *ogg, int tamanho, char *msg, int max)
{
    static const MusicaEvento nada[1] = { { 0, MUSICA_EV_FIM, 0, 0, 0 } };
    MusicaFaixa fx[1] = { { "audio", 0, 0, ogg, tamanho, 0 } };
    Banco antes = *BancoAtual();
    Banco t = { nada, fx, 1, 0, 0, 0, 0, s_mods_padrao };
    s_b = t;
    float vol_antes = s_volume;
    s_volume = 1.0f;
    s_volume_cena = 1.0f;
    int erros = 0;
    /* 0,5 s com laço: o nível e o tom (os cruzamentos do zero do canal esquerdo) */
    struct mallinfo m0 = mallinfo();
    int preparou = MusAudio_Preparar(0, ogg, tamanho);
    int kb = (mallinfo().uordblks - m0.uordblks) / 1024;
    int abriu = preparou && Musica_TocarFaixa(0, 1, 0);
    int us_cab, us_init, us_tocar;
    MusAudio_Custo(&us_cab, &us_init, &us_tocar);
    int cruzou = 0, ant = 0, pico = 0;
    for (int b = 0; b < 25; b++) {
        Gerar(480);
        for (int i = 0; i < 480; i++) {
            int v = s_saida[2 * i];
            if (b >= 5 && ((v >= 0) != (ant >= 0))) cruzou++;
            if (b >= 5 && (v > pico || -v > pico)) pico = v > 0 ? v : -v;
            ant = v;
        }
    }
    float tom = (float)cruzou / 2.0f / (20.0f * 480.0f / 24000.0f); /* os 20 blocos medidos = 0,4 s */
    /* mais 1 s: o arquivo tem 1 s, então ele voltou ao começo e continua tocando */
    for (int b = 0; b < 50; b++) Gerar(480);
    int voltas = MusAudio_Voltas(), tocando = s_tocando, us_volta;
    MusAudio_Custo(&us_cab, &us_init, &us_volta); /* a volta ao começo do laço: só o reinício */
    /* sem repetir: depois de 1,2 s, parou */
    Musica_TocarFaixa(0, 0, 0);
    for (int b = 0; b < 60; b++) Gerar(480);
    int parou = !s_tocando;
    erros += !abriu || pico < 1000 || tom < 430.0f || tom > 450.0f || voltas < 1 || !tocando || !parou || Musica_Faixa() != -1;
    erros += us_tocar > 2000 || us_volta > 2000; /* tocar e voltar ao começo cabem num quadro (o preparo, não: é do carregamento) */
    Musica_Parar(0);
    MusAudio_Liberar(0);
    s_b = antes;
    s_volume = vol_antes;
    snprintf(msg, (size_t)max, "a faixa em Vorbis: o pico %d, o tom %.1f Hz (esperado 440), o laco %d volta(s), sem repetir parou; o preparo %d ms (no carregamento, %d KB), o tocar %d us e a volta %d us%s%s",
             pico, (double)tom, voltas, (us_cab + us_init) / 1000, kb, us_tocar, us_volta, abriu ? "" : "; nao abriu: ", abriu ? "" : MusAudio_Erro());
    return erros == 0;
}
