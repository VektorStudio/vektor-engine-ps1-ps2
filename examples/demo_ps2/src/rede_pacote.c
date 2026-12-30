#include "rede_pacote.h"

#include <stdio.h>
#include <string.h>
#include <math.h>
#include <stdint.h>

/* ------------------------------------------------------------------ o pacote */

static unsigned int s_tab[256];
static int s_tab_pronta;

unsigned int Rede_Crc32(const unsigned char *b, int n)
{
    if (!s_tab_pronta) {
        for (unsigned int i = 0; i < 256; i++) {
            unsigned int c = i;
            for (int k = 0; k < 8; k++) c = c & 1 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            s_tab[i] = c;
        }
        s_tab_pronta = 1;
    }
    unsigned int c = 0xFFFFFFFFu;
    for (int i = 0; i < n; i++) c = s_tab[(c ^ b[i]) & 0xFF] ^ (c >> 8);
    return c ^ 0xFFFFFFFFu;
}

static void Por16(unsigned char *b, unsigned int v)
{
    b[0] = (unsigned char)v;
    b[1] = (unsigned char)(v >> 8);
}

static void Por32(unsigned char *b, unsigned int v)
{
    Por16(b, v & 0xFFFF);
    Por16(b + 2, v >> 16);
}

static unsigned int Ler16(const unsigned char *b) { return (unsigned int)b[0] | (unsigned int)b[1] << 8; }
static unsigned int Ler32(const unsigned char *b) { return Ler16(b) | Ler16(b + 2) << 16; }

void Rede_Montar(const RedePacote *p, unsigned char *out)
{
    out[0] = (unsigned char)(REDE_VERSAO << 4 | (p->tipo & 15));
    out[1] = p->de;
    Por16(out + 2, p->seq);
    Por16(out + 4, p->ack);
    Por16(out + 6, p->ack_bits);
    memcpy(out + 8, p->d, REDE_DADOS);
    Por32(out + 28, Rede_Crc32(out, 28));
}

int Rede_Ler(const unsigned char *in, int n, RedePacote *p)
{
    if (n != REDE_PACOTE || in[0] >> 4 != REDE_VERSAO || (in[0] & 15) >= RP_TIPOS) return 0;
    if (Ler32(in + 28) != Rede_Crc32(in, 28)) return 0;
    p->tipo = in[0] & 15;
    p->de = in[1];
    p->seq = (unsigned short)Ler16(in + 2);
    p->ack = (unsigned short)Ler16(in + 4);
    p->ack_bits = (unsigned short)Ler16(in + 6);
    memcpy(p->d, in + 8, REDE_DADOS);
    return 1;
}

static int Metros16(float v)
{
    float e = v * REDE_ESCALA;
    int i = (int)(e < 0.0f ? e - 0.5f : e + 0.5f);
    return i < -32768 ? -32768 : i > 32767 ? 32767 : i;
}

void Rede_EstadoPor(RedePacote *p, const RedeEstado *e)
{
    unsigned char *d = p->d;
    Por32(d, e->tempo);
    Por16(d + 4, (unsigned int)Metros16(e->x) & 0xFFFF);
    Por16(d + 6, (unsigned int)Metros16(e->y) & 0xFFFF);
    Por16(d + 8, (unsigned int)Metros16(e->z) & 0xFFFF);
    float y = fmodf(e->yaw, 6.2831853f);
    if (y < 0.0f) y += 6.2831853f;
    Por16(d + 10, (unsigned int)(y * (65536.0f / 6.2831853f) + 0.5f) & 0xFFFF);
    d[12] = e->anim;
    d[13] = e->hp;
    Por16(d + 14, e->acoes);
    Por32(d + 16, e->extra);
}

void Rede_EstadoDe(const RedePacote *p, RedeEstado *e)
{
    const unsigned char *d = p->d;
    e->tempo = Ler32(d);
    e->x = (float)(short)Ler16(d + 4) / REDE_ESCALA;
    e->y = (float)(short)Ler16(d + 6) / REDE_ESCALA;
    e->z = (float)(short)Ler16(d + 8) / REDE_ESCALA;
    e->yaw = (float)Ler16(d + 10) * (6.2831853f / 65536.0f);
    e->anim = d[12];
    e->hp = d[13];
    e->acoes = (unsigned short)Ler16(d + 14);
    e->extra = Ler32(d + 16);
}

/* ------------------------------------------------------------------ o canal */

void Canal_Iniciar(RedeCanal *c)
{
    memset(c, 0, sizeof *c);
    c->rtt = -1.0f;
}

int Canal_Enviar(RedeCanal *c, RedePacote *p, int confiavel, int quadro)
{
    if (confiavel) {
        int livre = -1;
        for (int i = 0; i < REDE_CONFIAVEIS && livre < 0; i++)
            if (!c->pend[i].usado) livre = i;
        if (livre < 0) return 0;
        p->d[REDE_DADOS - 1] = c->rid_out++;
        c->pend[livre].usado = 1;
        c->pend[livre].quando = quadro;
        c->pend[livre].p = *p;
        c->pend[livre].seq[0] = c->seq_out;
        c->pend[livre].n_seq = 1;
    }
    p->seq = c->seq_out++;
    p->ack = c->seq_in;
    p->ack_bits = (unsigned short)(c->recebeu ? c->bits_in & 0xFFFF : 0);
    c->env_seq[p->seq & 63] = p->seq;
    c->env_quadro[p->seq & 63] = quadro;
    return 1;
}

/* a sequência s foi confirmada pelo ack e pelos bits que chegaram */
static int Confirmada(unsigned short s, unsigned short ack, unsigned short bits)
{
    unsigned short dif = (unsigned short)(ack - s);
    return dif == 0 || (dif >= 1 && dif <= 16 && (bits >> (dif - 1) & 1));
}

int Canal_Receber(RedeCanal *c, const unsigned char *b, int n, RedePacote *p, int quadro)
{
    if (!Rede_Ler(b, n, p)) {
        c->quebrados++;
        return 0;
    }
    /* a janela das sequências que chegaram */
    if (!c->recebeu) {
        c->recebeu = 1;
        c->seq_in = p->seq;
        c->bits_in = 0;
    } else {
        short dif = (short)(unsigned short)(p->seq - c->seq_in);
        if (dif > 0) {
            c->bits_in = dif >= 32 ? 0 : c->bits_in << dif;
            if (dif <= 32) c->bits_in |= 1u << (dif - 1);
            c->seq_in = p->seq;
        } else if (dif == 0) {
            c->repetidos++;
            return 0;
        } else {
            int k = -dif - 1;
            if (k >= 32) {
                c->velhos++;
                return 0;
            }
            if (c->bits_in >> k & 1) {
                c->repetidos++;
                return 0;
            }
            c->bits_in |= 1u << k;
        }
    }
    /* os acks: os confiáveis confirmados saem da fila; o ping pela sequência mais nova confirmada */
    for (int i = 0; i < REDE_CONFIAVEIS; i++) {
        RedePendente *e = &c->pend[i];
        for (int k = 0; e->usado && k < e->n_seq; k++)
            if (Confirmada(e->seq[k], p->ack, p->ack_bits)) {
                e->usado = 0;
                c->confirmados++;
            }
    }
    if (c->env_seq[p->ack & 63] == p->ack && c->env_quadro[p->ack & 63] >= 0) {
        float r = (float)(quadro - c->env_quadro[p->ack & 63]);
        c->rtt = c->rtt < 0.0f ? r : c->rtt + (r - c->rtt) * 0.1f;
        c->env_quadro[p->ack & 63] = -1; /* cada sequência mede uma vez */
    }
    /* o confiável já entregue (um reenvio que chegou depois do original) */
    if (p->tipo != RP_ESTADO && p->tipo != RP_PING && p->tipo != RP_PONG) {
        unsigned int rid = p->d[REDE_DADOS - 1];
        if (c->vistos[rid >> 3] >> (rid & 7) & 1) {
            c->repetidos++;
            return 0;
        }
        c->vistos[rid >> 3] |= (unsigned char)(1u << (rid & 7));
        unsigned int velho = (rid + 128) & 255; /* a metade de trás da roda volta a valer */
        c->vistos[velho >> 3] &= (unsigned char)~(1u << (velho & 7));
    }
    c->aceitos++;
    return 1;
}

int Canal_Reenviar(RedeCanal *c, RedePacote *p, int quadro)
{
    int espera = REDE_REENVIO;
    if (c->rtt * 1.5f > (float)espera) espera = (int)(c->rtt * 1.5f);
    for (int i = 0; i < REDE_CONFIAVEIS; i++) {
        RedePendente *e = &c->pend[i];
        if (!e->usado || quadro - e->quando < espera) continue;
        *p = e->p;
        e->quando = quadro;
        if (e->n_seq == REDE_PEND_SEQS) memmove(&e->seq[0], &e->seq[1], sizeof e->seq[0] * (REDE_PEND_SEQS - 1));
        else e->n_seq++;
        e->seq[e->n_seq - 1] = c->seq_out;
        p->seq = c->seq_out++;
        p->ack = c->seq_in;
        p->ack_bits = (unsigned short)(c->recebeu ? c->bits_in & 0xFFFF : 0);
        c->env_seq[p->seq & 63] = p->seq;
        c->env_quadro[p->seq & 63] = -1; /* o reenvio não mede o ping */
        c->reenvios++;
        return 1;
    }
    return 0;
}

int Canal_Pendentes(const RedeCanal *c)
{
    int n = 0;
    for (int i = 0; i < REDE_CONFIAVEIS; i++) n += c->pend[i].usado;
    return n;
}

/* ------------------------------------------------------------------ os retratos */

void Retratos_Iniciar(RedeRetratos *r)
{
    memset(r, 0, sizeof *r);
    r->ultimo = -1.0f;
    r->atraso = (float)REDE_ATRASO;
}

void Retratos_Por(RedeRetratos *r, const RedeEstado *e, int quadro)
{
    float amostra = (float)e->tempo - (float)quadro;
    if (!r->tem_offset || amostra > r->offset) r->offset = amostra; /* chegou mais rápido que todos: é o atraso mínimo */
    else r->offset += (amostra - r->offset) * 0.02f;               /* e cai devagar, se a rede ficou mais lenta */
    r->tem_offset = 1;
    r->jitter += (r->offset - amostra - r->jitter) * 0.05f;
    /* em ordem pelo tempo; o repetido sai; cheio, o mais velho sai */
    int i = r->n;
    for (int k = 0; k < r->n; k++)
        if (r->r[k].tempo == e->tempo) return;
    while (i > 0 && r->r[i - 1].tempo > e->tempo) i--;
    if (r->n == REDE_RETRATOS) {
        if (i == 0) return; /* mais velho que todos os guardados */
        memmove(&r->r[0], &r->r[1], sizeof r->r[0] * (size_t)(i - 1));
        r->r[i - 1] = *e;
        return;
    }
    memmove(&r->r[i + 1], &r->r[i], sizeof r->r[0] * (size_t)(r->n - i));
    r->r[i] = *e;
    r->n++;
}

static float Angulo(float a, float b, float f)
{
    float d = b - a;
    while (d > 3.1415927f) d -= 6.2831853f;
    while (d < -3.1415927f) d += 6.2831853f;
    return a + d * f;
}

static void Misturar(const RedeEstado *a, const RedeEstado *b, float f, RedeEstado *e)
{
    *e = f < 0.5f ? *a : *b;
    e->x = a->x + (b->x - a->x) * f;
    e->y = a->y + (b->y - a->y) * f;
    e->z = a->z + (b->z - a->z) * f;
    e->yaw = Angulo(a->yaw, b->yaw, f);
}

/* A posição pela curva de Hermite (item 52): o retrato de antes (p) e o de depois (q) dão a velocidade em a e em b, e o
 * boneco faz a curva em vez de andar em linha reta entre os pontos e virar no canto. Sem p ou q, a velocidade é a do
 * próprio trecho. */
static float Tangente(float vp, float tp, float va, float ta, float vb, float tb, int tem)
{
    return tem ? (vb - vp) / (tb - tp) : (vb - va) / (tb - ta);
}

static void Hermite(const RedeEstado *p, const RedeEstado *a, const RedeEstado *b, const RedeEstado *q, float t, RedeEstado *e)
{
    float t0 = (float)a->tempo, t1 = (float)b->tempo, h = t1 - t0, s = (t - t0) / h, s2 = s * s, s3 = s2 * s;
    float h00 = 2.0f * s3 - 3.0f * s2 + 1.0f, h10 = s3 - 2.0f * s2 + s, h01 = -2.0f * s3 + 3.0f * s2, h11 = s3 - s2;
    const float va[3] = { a->x, a->y, a->z }, vb[3] = { b->x, b->y, b->z };
    float out[3];
    for (int i = 0; i < 3; i++) {
        float vp = p ? (i == 0 ? p->x : i == 1 ? p->y : p->z) : 0.0f, vq = q ? (i == 0 ? q->x : i == 1 ? q->y : q->z) : 0.0f;
        float ma = Tangente(vp, p ? (float)p->tempo : 0.0f, va[i], t0, vb[i], t1, p != 0);
        float mb = q ? (vq - va[i]) / ((float)q->tempo - t0) : (vb[i] - va[i]) / h;
        out[i] = h00 * va[i] + h10 * h * ma + h01 * vb[i] + h11 * h * mb;
    }
    e->x = out[0];
    e->y = out[1];
    e->z = out[2];
}

int Retratos_Pegar(RedeRetratos *r, int quadro, RedeEstado *e, float *t)
{
    if (r->n == 0) return 0;
    /* o atraso segue a variação da rede: o intervalo dos envios mais 2 vezes a variação, nunca menos que REDE_ATRASO */
    float quer = (float)REDE_ENVIO + 1.0f + 2.0f * r->jitter;
    if (quer < (float)REDE_ATRASO) quer = (float)REDE_ATRASO;
    float passo = quer - r->atraso;
    r->atraso += passo > 0.05f ? 0.05f : passo < -0.05f ? -0.05f : passo;
    /* o relógio do desenho anda 1 quadro por quadro e se acerta com o tempo pedido no máximo 10% (o boneco anda um
     * pouco mais rápido ou mais devagar, sem saltar quando um pacote chega mais cedo); longe demais (o começo, ou a
     * volta depois de um tempo sem nada), vai direto */
    float pedido = (float)quadro + r->offset - r->atraso, alvo;
    if (r->ultimo < 0.0f || pedido - r->ultimo > 30.0f || pedido - r->ultimo < -30.0f) alvo = pedido;
    else {
        float d = pedido - (r->ultimo + 1.0f);
        alvo = r->ultimo + 1.0f + (d > 0.1f ? 0.1f : d < -0.1f ? -0.1f : d);
    }
    if (alvo < r->ultimo) alvo = r->ultimo; /* não volta */
    r->ultimo = alvo;
    if (t) *t = alvo;
    const RedeEstado *v = &r->r[0], *n = &r->r[r->n - 1];
    if (alvo <= (float)v->tempo) {
        *e = *v;
        r->parados++;
        return 3;
    }
    for (int k = 0; k + 1 < r->n; k++)
        if (alvo <= (float)r->r[k + 1].tempo) {
            const RedeEstado *a = &r->r[k], *b = &r->r[k + 1];
            Misturar(a, b, (alvo - (float)a->tempo) / (float)(b->tempo - a->tempo), e);
            Hermite(k > 0 ? &r->r[k - 1] : 0, a, b, k + 2 < r->n ? &r->r[k + 2] : 0, alvo, e);
            r->interpolados++;
            return 1;
        }
    /* depois do último: anda pela velocidade dos dois últimos, até REDE_EXTRAPOLA quadros */
    if (r->n >= 2) {
        const RedeEstado *a = &r->r[r->n - 2];
        float passo = alvo - (float)n->tempo;
        if (passo > (float)REDE_EXTRAPOLA) passo = (float)REDE_EXTRAPOLA;
        Misturar(a, n, 1.0f + passo / (float)(n->tempo - a->tempo), e);
        r->extrapolados++;
        return 2;
    }
    *e = *n;
    r->parados++;
    return 3;
}

/* ------------------------------------------------------------------ os autotestes */

int Rede_TestePacote(char *msg, int max)
{
    int erros = 0;
    /* o CRC-32 conhecido: "123456789" = CBF43926 */
    unsigned int crc = Rede_Crc32((const unsigned char *)"123456789", 9);
    erros += crc != 0xCBF43926u;
    /* o pacote conhecido (o mesmo do Ps2RedeTests.PacoteConhecidoTemOsMesmosBytesDoJogo) */
    RedePacote p;
    memset(&p, 0, sizeof p);
    p.tipo = RP_ESTADO;
    p.de = 3;
    p.seq = 0x1234;
    p.ack = 0x1230;
    p.ack_bits = 0x8001;
    RedeEstado e = { 600, 1.5f, -2.25f, 100.0f, 3.1415927f, 2, 90, 0x0101, 7 };
    Rede_EstadoPor(&p, &e);
    unsigned char b[REDE_PACOTE];
    Rede_Montar(&p, b);
    static const unsigned char esperado[28] = { 0x10, 0x03, 0x34, 0x12, 0x30, 0x12, 0x01, 0x80, 0x58, 0x02, 0x00, 0x00, 0x60, 0x00,
                                                0x70, 0xFF, 0x00, 0x19, 0x00, 0x80, 0x02, 0x5A, 0x01, 0x01, 0x07, 0x00, 0x00, 0x00 };
    int bytes_certos = memcmp(b, esperado, 28) == 0;
    erros += !bytes_certos;
    unsigned int crc_pacote = Ler32(b + 28);
    RedePacote q;
    RedeEstado f;
    int leu = Rede_Ler(b, REDE_PACOTE, &q);
    Rede_EstadoDe(&q, &f);
    erros += !leu || q.tipo != RP_ESTADO || q.de != 3 || q.seq != 0x1234 || q.ack != 0x1230 || q.ack_bits != 0x8001;
    erros += f.tempo != 600 || f.x != 1.5f || f.y != -2.25f || f.z != 100.0f || fabsf(f.yaw - 3.1415927f) > 0.0001f || f.anim != 2 ||
             f.hp != 90 || f.acoes != 0x0101 || f.extra != 7;
    /* cada um dos 256 bits trocado: o CRC recusa todos; o tamanho errado e a versão errada também */
    int recusados = 0;
    for (int bit = 0; bit < REDE_PACOTE * 8; bit++) {
        unsigned char c[REDE_PACOTE];
        memcpy(c, b, sizeof c);
        c[bit >> 3] ^= (unsigned char)(1u << (bit & 7));
        recusados += !Rede_Ler(c, REDE_PACOTE, &q);
    }
    erros += recusados != REDE_PACOTE * 8 || Rede_Ler(b, REDE_PACOTE - 1, &q);
    /* a posição longe é cortada no limite (sem dar a volta para o outro lado) */
    RedeEstado longe = { 0, 9999.0f, -9999.0f, 0, 0, 0, 0, 0, 0 };
    Rede_EstadoPor(&p, &longe);
    Rede_EstadoDe(&p, &f);
    erros += f.x < 511.0f || f.y > -511.0f;
    /* a sequência que dá a volta: o 65535 e depois o 0 são novos; o 65535 de novo é repetido */
    RedeCanal a, d;
    Canal_Iniciar(&a);
    Canal_Iniciar(&d);
    a.seq_out = 65534;
    int novos = 0;
    for (int k = 0; k < 4; k++) {
        RedePacote x;
        memset(&x, 0, sizeof x);
        Canal_Enviar(&a, &x, 0, k);
        Rede_Montar(&x, b);
        novos += Canal_Receber(&d, b, REDE_PACOTE, &q, k);
    }
    a.seq_out = 65535;
    RedePacote x;
    memset(&x, 0, sizeof x);
    Canal_Enviar(&a, &x, 0, 5);
    Rede_Montar(&x, b);
    int repetido = Canal_Receber(&d, b, REDE_PACOTE, &q, 5);
    erros += novos != 4 || repetido || d.seq_in != 1 || d.repetidos != 1;
    snprintf(msg, (size_t)max, "CRC-32 de \"123456789\" = %08X; o pacote conhecido %s (CRC %08X), leu de volta igual; %d de 256 bits trocados recusados; a sequencia deu a volta (65534..1) sem perder nem repetir",
             crc, bytes_certos ? "com os bytes certos" : "com os bytes ERRADOS", crc_pacote, recusados);
    return erros == 0;
}

#define frases 30
/* a rede de mentira do REDECAOS: os pacotes no caminho, cada um com o quadro em que chega */
#define CAOS_FILA 256
typedef struct {
    unsigned char b[REDE_PACOTE];
    int chega, para; /* para: 0 = vai para o B, 1 = para o A */
    int quebrado;
} CaosPacote;

static unsigned int s_semente;
static unsigned int Sorte(unsigned int n)
{
    s_semente = s_semente * 1103515245u + 12345u;
    return (s_semente >> 16 & 0x7FFF) % n;
}

static CaosPacote s_fila[CAOS_FILA];
static int s_fila_n, s_quebrados_mandados, s_quebrados_chegaram, s_perdidos, s_repetidos_mandados;

static void Mandar(const RedePacote *p, int para, int quadro, int perda, int base, int variacao)
{
    unsigned char b[REDE_PACOTE];
    Rede_Montar(p, b);
    if ((int)Sorte(100) < perda) {
        s_perdidos++;
        return;
    }
    int copias = Sorte(100) < 3 ? 2 : 1; /* 3% chegam duas vezes */
    s_repetidos_mandados += copias - 1;
    for (int c = 0; c < copias && s_fila_n < CAOS_FILA; c++) {
        CaosPacote *f = &s_fila[s_fila_n++];
        memcpy(f->b, b, sizeof b);
        f->chega = quadro + base + (int)Sorte((unsigned int)variacao + 1);
        f->para = para;
        f->quebrado = Sorte(100) < 2; /* 2% chegam com um bit trocado */
        if (f->quebrado) {
            f->b[Sorte(REDE_PACOTE)] ^= (unsigned char)(1u << Sorte(8));
            s_quebrados_mandados++;
        }
    }
}

/* o caminho do jogador A: corre em zigue-zague (até ~4,7 m/s) */
static void Caminho(float t, float *x, float *z)
{
    *x = 3.0f * sinf(t * 0.02f);
    *z = t * 0.05f;
}

/* os perfis da rede de mentira: 0 a de casa, 1 a ruim, 2 a do pedido 52 (a latência indo de 15 a 80 ms devagar, o jitter
 * de 15 ms, 2% de perda) */
static int Atraso(int perfil, int q)
{
    /* (3% dos pacotes atrasam mais 5 quadros e chegam depois do seguinte: a ordem trocada) */
    if (perfil == 2) return 1 + (int)(4.0f * (0.5f + 0.5f * sinf((float)q * 0.004f)) + 0.5f) + (int)Sorte(2) + (Sorte(100) < 3 ? 5 : 0);
    return 4 + (int)Sorte(perfil ? 16 : 7);
}

int Rede_TesteCaos(int perfil, unsigned int (*relogio)(void), char *msg, int max)
{
    static const int perdas[3] = { 10, 25, 2 };
    static const char *const nomes[3] = { "rede de casa (10% perdidos, 4 a 10 quadros)", "rede ruim (25% perdidos, 4 a 19 quadros)",
                                          "pedido 52 (2% perdidos, 15 a 80 ms, jitter 15 ms)" };
    const int perda = perdas[perfil], quadros = 1800;
    static RedeCanal a, b;
    static RedeRetratos ret;
    Canal_Iniciar(&a);
    Canal_Iniciar(&b);
    Retratos_Iniciar(&ret);
    s_semente = perfil == 1 ? 0xC0FFEEu : perfil == 2 ? 0x52520052u : 0x5EED50Au;
    s_fila_n = s_quebrados_mandados = s_quebrados_chegaram = s_perdidos = s_repetidos_mandados = 0;
    int entregues[frases], fora_de_ordem = 0, ultima_seq = -1;
    memset(entregues, 0, sizeof entregues);
    int frase = 0, desenhados = 0, sem_nada = 0;
    float pior = 0.0f, soma = 0.0f, salto = 0.0f, ant_x = 0.0f, ant_z = 0.0f;
    int tem_ant = 0;
    unsigned int custo_pior = 0;
    for (int q = 0; q < quadros; q++) {
        /* o A manda o estado a cada REDE_ENVIO quadros, e uma frase (confiável) a cada 50, e os reenvios */
        RedePacote p;
        if (q % REDE_ENVIO == 0) {
            memset(&p, 0, sizeof p);
            p.tipo = RP_ESTADO;
            p.de = 1;
            RedeEstado e;
            memset(&e, 0, sizeof e);
            e.tempo = (unsigned int)q;
            Caminho((float)q, &e.x, &e.z);
            e.hp = 100;
            Rede_EstadoPor(&p, &e);
            Canal_Enviar(&a, &p, 0, q);
            Mandar(&p, 0, q, perda, Atraso(perfil, q), 0);
        }
        if (q % 50 == 25 && frase < frases) {
            memset(&p, 0, sizeof p);
            p.tipo = RP_FRASE;
            p.de = 1;
            p.d[0] = (unsigned char)frase;
            if (Canal_Enviar(&a, &p, 1, q)) {
                Mandar(&p, 0, q, perda, Atraso(perfil, q), 0);
                frase++;
            }
        }
        while (Canal_Reenviar(&a, &p, q)) Mandar(&p, 0, q, perda, Atraso(perfil, q), 0);
        /* o B devolve o estado dele (é o que leva os acks para o A) */
        if (q % REDE_ENVIO == 1) {
            memset(&p, 0, sizeof p);
            p.tipo = RP_ESTADO;
            p.de = 2;
            Canal_Enviar(&b, &p, 0, q);
            Mandar(&p, 1, q, perda, Atraso(perfil, q), 0);
        }
        /* o que chegou neste quadro e o desenho do A no B: o que o jogo faz por quadro (medido) */
        unsigned int t0 = relogio ? relogio() : 0;
        for (int i = 0; i < s_fila_n;) {
            if (s_fila[i].chega > q) {
                i++;
                continue;
            }
            RedePacote r;
            s_quebrados_chegaram += s_fila[i].quebrado;
            if (s_fila[i].para == 0) {
                if (Canal_Receber(&b, s_fila[i].b, REDE_PACOTE, &r, q)) {
                    if (r.tipo == RP_ESTADO) {
                        RedeEstado e;
                        Rede_EstadoDe(&r, &e);
                        if ((int)e.tempo < ultima_seq) fora_de_ordem++;
                        else ultima_seq = (int)e.tempo;
                        Retratos_Por(&ret, &e, q);
                    } else if (r.tipo == RP_FRASE && r.d[0] < frases) entregues[r.d[0]]++;
                }
            } else Canal_Receber(&a, s_fila[i].b, REDE_PACOTE, &r, q);
            s_fila[i] = s_fila[--s_fila_n];
        }
        RedeEstado e;
        float t;
        int como = Retratos_Pegar(&ret, q, &e, &t);
        if (relogio) {
            unsigned int c = relogio() - t0;
            if (q >= 60 && c > custo_pior) custo_pior = c;
        }
        if (q < 60) continue; /* o começo: ainda enchendo */
        if (!como) {
            sem_nada++;
            continue;
        }
        float vx, vz;
        Caminho(t, &vx, &vz);
        float erro = sqrtf((e.x - vx) * (e.x - vx) + (e.z - vz) * (e.z - vz));
        if (erro > pior) pior = erro;
        soma += erro;
        desenhados++;
        if (tem_ant) {
            float s = sqrtf((e.x - ant_x) * (e.x - ant_x) + (e.z - ant_z) * (e.z - ant_z));
            if (s > salto) salto = s;
        }
        ant_x = e.x;
        ant_z = e.z;
        tem_ant = 1;
    }
    int uma_vez = 0, nunca = 0, duas = 0;
    for (int k = 0; k < frases; k++) {
        uma_vez += entregues[k] == 1;
        nunca += entregues[k] == 0;
        duas += entregues[k] > 1;
    }
    float media = desenhados ? soma / (float)desenhados : 0.0f;
    int total = ret.interpolados + ret.extrapolados + ret.parados;
    int pct_inter = total ? ret.interpolados * 100 / total : 0;
    /* o custo por quadro no EE (294,912 MHz: us = ciclos / 295): bem abaixo do quadro de 16,7 ms (os 60 fps) */
    int custo_us = (int)(custo_pior / 295u);
    int erros = 0;
    erros += uma_vez != frases || nunca || duas || sem_nada;
    erros += b.quebrados == 0 || b.quebrados + a.quebrados != s_quebrados_chegaram || fora_de_ordem == 0;
    erros += salto > 0.15f; /* o caminho anda até ~0,08 m por quadro: um passo acima de 0,15 m seria o boneco saltando */
    erros += relogio && custo_us > 1000;
    if (perfil == 1) erros += media > 0.15f || pior > 1.0f || pct_inter < 70;
    else erros += media > 0.03f || pior > 0.35f || pct_inter < 95;
    snprintf(msg, (size_t)max, "%s: erro medio %.3f m, pior %.3f, maior passo %.3f; %d%% interpolado; frases %d/%d uma vez (%d reenvios); %d quebrados de %d; %d fora de ordem; pior quadro %d us",
             nomes[perfil], (double)media, (double)pior, (double)salto, pct_inter, uma_vez, frases, a.reenvios, b.quebrados + a.quebrados,
             s_quebrados_chegaram, fora_de_ordem, custo_us);
    return erros == 0;
}

/* ------------------------------------------------------------------ o lote: o bloco da troca com a rede (item 52) */

int Lote_Por(RedeLote *l, const unsigned char *b)
{
    if (l->n_saida >= REDE_LOTE) {
        l->cheio++;
        return 0;
    }
    memcpy(l->saida + REDE_PACOTE * l->n_saida++, b, REDE_PACOTE);
    return 1;
}

int Lote_Pegar(RedeLote *l, unsigned char *b)
{
    if (l->lidos >= l->n_entrada) return 0;
    memcpy(b, l->entrada + REDE_PACOTE * l->lidos++, REDE_PACOTE);
    return REDE_PACOTE;
}

int Lote_Trocar(RedeLote *l, int (*enviar)(const unsigned char *b, int n), int (*ler)(unsigned char *b, int max))
{
    if (l->n_saida > 0) {
        int n = l->n_saida * REDE_PACOTE;
        enviar(l->saida, n);
        l->bytes_saida += (unsigned int)n;
        l->n_saida = 0;
    }
    /* o que chegou: um datagrama (k x 32 bytes); o que sobrar da troca de antes, que o jogo não leu, sai antes */
    int r = ler(l->entrada, REDE_LOTE * REDE_PACOTE);
    l->n_entrada = r > 0 ? r / REDE_PACOTE : 0;
    l->lidos = 0;
    if (r > 0) l->bytes_entrada += (unsigned int)r;
    l->trocas++;
    return l->n_entrada;
}

/* o REDELOTE: um lado de uma sala de 4 jogadores por 600 quadros, com o servidor de mentira devolvendo o estado dos 3
 * outros a cada troca */
static RedeLote s_lote_teste __attribute__((aligned(64)));
static int s_envios, s_leituras, s_maior;
static int LoteEnviar(const unsigned char *b, int n)
{
    (void)b;
    s_envios++;
    if (n > s_maior) s_maior = n;
    return n;
}
static int LoteLer(unsigned char *b, int max)
{
    s_leituras++;
    int n = 3 * REDE_PACOTE < max ? 3 * REDE_PACOTE : max;
    for (int k = 0; k < 3; k++) {
        RedePacote p;
        memset(&p, 0, sizeof p);
        p.tipo = RP_ESTADO;
        p.de = (unsigned char)(2 + k);
        p.seq = (unsigned short)s_leituras;
        Rede_Montar(&p, b + REDE_PACOTE * k);
    }
    return n;
}

int Rede_TesteLote(char *msg, int max)
{
    RedeLote *l = &s_lote_teste;
    memset(l, 0, sizeof *l);
    s_envios = s_leituras = s_maior = 0;
    int erros = 0, quadros = 600, pegos = 0, certos = 0;
    unsigned char b[REDE_PACOTE];
    for (int q = 0; q < quadros; q++) {
        /* o jogo: o estado a cada REDE_ENVIO quadros, um confiável de vez em quando, o ack do que chegou */
        RedePacote p;
        memset(&p, 0, sizeof p);
        if (q % REDE_ENVIO == 0) {
            p.tipo = RP_ESTADO;
            Rede_Montar(&p, b);
            Lote_Por(l, b);
        }
        if (q % 40 == 7) {
            p.tipo = RP_EVENTO;
            Rede_Montar(&p, b);
            Lote_Por(l, b);
        }
        /* a troca com a rede só a cada REDE_ENVIO quadros */
        if (q % REDE_ENVIO == 0) Lote_Trocar(l, LoteEnviar, LoteLer);
        RedePacote r;
        while (Lote_Pegar(l, b)) {
            pegos++;
            certos += Rede_Ler(b, REDE_PACOTE, &r) && r.tipo == RP_ESTADO && r.de >= 2 && r.de <= 4;
        }
    }
    /* o lote cheio descarta (e conta) */
    for (int k = 0; k < REDE_LOTE + 1; k++) Lote_Por(l, b);
    int cheio = l->cheio == 1 && l->n_saida == REDE_LOTE;
    int alinhado = ((uintptr_t)l->saida & 63) == 0 && ((uintptr_t)l->entrada & 63) == 0;
    int segundos = quadros / 60;
    int kbs_saida = (int)(l->bytes_saida / (unsigned int)segundos), kbs_entrada = (int)(l->bytes_entrada / (unsigned int)segundos);
    erros += s_envios > quadros / REDE_ENVIO || s_leituras > quadros / REDE_ENVIO || pegos != 3 * s_leituras || certos != pegos;
    erros += !cheio || !alinhado || kbs_saida + kbs_entrada > 48 * 1024;
    snprintf(msg, (size_t)max, "%d quadros: %d envios e %d leituras (1 troca a cada %d quadros), o maior envio %d bytes; %d B/s saindo e %d B/s chegando (teto 48 KB/s); bloco de 64 bytes %s; lote cheio %s",
             quadros, s_envios, s_leituras, REDE_ENVIO, s_maior, kbs_saida, kbs_entrada, alinhado ? "alinhado" : "DESALINHADO", cheio ? "descarta e conta" : "ERRADO");
    return erros == 0;
}
