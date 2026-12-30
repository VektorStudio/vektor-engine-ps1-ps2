/* O protocolo PRDS v1 (ver prds_protocolo.h e docs/prds/PROTOCOLO_V1.md). */
#include <string.h>

#include "prds_protocolo.h"

/* ------------------------------------------------------------------ o CRC-32 (o do zlib, polinômio 0xEDB88320) */

static uint32_t s_tabela[256];
static int s_tabela_pronta;

uint32_t Prds_Crc32(uint32_t crc, const void *dados, int n)
{
    if (!s_tabela_pronta) {
        for (uint32_t i = 0; i < 256; i++) {
            uint32_t c = i;
            for (int k = 0; k < 8; k++) c = (c & 1) ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            s_tabela[i] = c;
        }
        s_tabela_pronta = 1;
    }
    const uint8_t *p = (const uint8_t *)dados;
    crc = ~crc;
    for (int i = 0; i < n; i++) crc = s_tabela[(crc ^ p[i]) & 0xFF] ^ (crc >> 8);
    return ~crc;
}

/* ------------------------------------------------------------------ PackBits */

int Prds_PackBits(const uint8_t *in, int n, uint8_t *out, int max)
{
    int o = 0, i = 0;
    while (i < n) {
        int rep = 1;
        while (i + rep < n && rep < 128 && in[i + rep] == in[i]) rep++;
        if (rep >= 2) {
            if (o + 2 > max) return -1;
            out[o++] = (uint8_t)(257 - rep); /* -(rep-1) */
            out[o++] = in[i];
            i += rep;
            continue;
        }
        /* os literais: até achar 2 iguais seguidos ou 128 bytes */
        int lit = 1;
        while (i + lit < n && lit < 128 && !(i + lit + 1 < n && in[i + lit] == in[i + lit + 1])) lit++;
        if (o + 1 + lit > max) return -1;
        out[o++] = (uint8_t)(lit - 1);
        memcpy(out + o, in + i, (size_t)lit);
        o += lit;
        i += lit;
    }
    return o;
}

int Prds_UnpackBits(const uint8_t *in, int n, uint8_t *out, int max)
{
    int o = 0, i = 0;
    while (i < n) {
        int h = in[i++];
        if (h < 128) {
            int lit = h + 1;
            if (i + lit > n || o + lit > max) return -1;
            memcpy(out + o, in + i, (size_t)lit);
            o += lit;
            i += lit;
        } else if (h > 128) {
            int rep = 257 - h;
            if (i >= n || o + rep > max) return -1;
            memset(out + o, in[i++], (size_t)rep);
            o += rep;
        }
    }
    return o;
}

/* ------------------------------------------------------------------ o quadro */

static void Por16(uint8_t *p, uint32_t v) { p[0] = (uint8_t)v; p[1] = (uint8_t)(v >> 8); }
static void Por32(uint8_t *p, uint32_t v) { Por16(p, v); Por16(p + 2, v >> 16); }
static uint32_t Ler16(const uint8_t *p) { return (uint32_t)p[0] | (uint32_t)p[1] << 8; }
static uint32_t Ler32(const uint8_t *p) { return Ler16(p) | Ler16(p + 2) << 16; }

int Prds_Montar(uint8_t *out, int max, int canal, int tipo, int flags, uint32_t seq, uint32_t tempo_us,
                const uint8_t *carga, int n)
{
    if (n < 0 || n > PRDS_CARGA_MAX || canal < 0 || canal >= PRDS_CANAIS || max < PRDS_CABECALHO) return -1;
    int fio = -1;
    if (n == 0) flags &= ~PRDS_F_COMPRIMIDO;
    if (flags & PRDS_F_COMPRIMIDO) {
        fio = Prds_PackBits(carga, n, out + PRDS_CABECALHO, (n < max - PRDS_CABECALHO ? n : max - PRDS_CABECALHO) - 1);
        if (fio < 0) flags &= ~PRDS_F_COMPRIMIDO; /* não ficou menor: vai cru */
    }
    if (!(flags & PRDS_F_COMPRIMIDO)) {
        if (PRDS_CABECALHO + n > max) return -1;
        memcpy(out + PRDS_CABECALHO, carga, (size_t)n);
        fio = n;
    }
    memcpy(out, "PRDS", 4);
    out[4] = PRDS_VERSAO;
    out[5] = (uint8_t)canal;
    out[6] = (uint8_t)flags;
    out[7] = (uint8_t)tipo;
    Por32(out + 8, seq);
    Por32(out + 12, tempo_us);
    Por16(out + 16, (uint32_t)fio);
    Por16(out + 18, (uint32_t)n);
    uint32_t c = Prds_Crc32(0, out, 20);
    c = Prds_Crc32(c, out + PRDS_CABECALHO, fio);
    Por32(out + 20, c);
    return PRDS_CABECALHO + fio;
}

int Prds_Ler(const uint8_t *in, int n, PrdsQuadro *q, uint8_t *carga, int max, int *usados)
{
    if (usados) *usados = 0;
    if (n < PRDS_CABECALHO) return PRDS_E_CURTO;
    if (memcmp(in, "PRDS", 4) != 0) return PRDS_E_MAGIA;
    q->versao = in[4];
    q->canal = in[5];
    q->flags = in[6];
    q->tipo = in[7];
    q->seq = Ler32(in + 8);
    q->tempo_us = Ler32(in + 12);
    q->tamanho = (uint16_t)Ler16(in + 16);
    q->original = (uint16_t)Ler16(in + 18);
    q->crc = Ler32(in + 20);
    if (q->versao != PRDS_VERSAO) return PRDS_E_VERSAO;
    if (q->canal >= PRDS_CANAIS) return PRDS_E_CANAL;
    if (q->tamanho > PRDS_CARGA_MAX || q->original > PRDS_CARGA_MAX || q->original > max) return PRDS_E_TAMANHO;
    if (n < PRDS_CABECALHO + q->tamanho) return PRDS_E_CURTO;
    uint32_t c = Prds_Crc32(0, in, 20);
    c = Prds_Crc32(c, in + PRDS_CABECALHO, q->tamanho);
    if (c != q->crc) return PRDS_E_CRC;
    if (q->flags & PRDS_F_COMPRIMIDO) {
        if (Prds_UnpackBits(in + PRDS_CABECALHO, q->tamanho, carga, max) != q->original) return PRDS_E_COMPRESSAO;
    } else {
        if (q->tamanho != q->original) return PRDS_E_TAMANHO;
        memcpy(carga, in + PRDS_CABECALHO, q->tamanho);
    }
    if (usados) *usados = PRDS_CABECALHO + q->tamanho;
    return PRDS_OK;
}

/* ------------------------------------------------------------------ a sequência */

int Prds_SeqVer(PrdsSeq *s, uint32_t seq)
{
    if (!s->comecou) {
        s->comecou = 1;
        s->esperada = seq + 1;
        s->janela = 1;
        s->recebidos++;
        return PRDS_SEQ_NOVO;
    }
    int32_t d = (int32_t)(seq - s->esperada);
    if (d >= 0) {
        s->perdidos += (uint32_t)d;
        s->janela = d >= 31 ? 1u : (s->janela << (d + 1)) | 1u;
        s->esperada = seq + 1;
        s->recebidos++;
        return d == 0 ? PRDS_SEQ_NOVO : PRDS_SEQ_SALTO;
    }
    uint32_t atras = (uint32_t)(-d) - 1; /* 0 = a última que chegou */
    if (atras < 32 && (s->janela >> atras) & 1u) {
        s->repetidos++;
    } else {
        s->fora_de_ordem++;
        s->recebidos++;
        if (s->perdidos) s->perdidos--; /* chegou atrasada: não estava perdida */
        if (atras < 32) s->janela |= 1u << atras;
    }
    return PRDS_SEQ_VELHO;
}

/* ------------------------------------------------------------------ a fila limitada */

void Prds_FilaZerar(PrdsFila *f) { memset(f, 0, sizeof *f); }

static void Tirar(PrdsFila *f, int i)
{
    for (int k = i; k + 1 < f->n; k++) {
        memcpy(f->dados[k], f->dados[k + 1], f->tam[k + 1]);
        f->tam[k] = f->tam[k + 1];
        f->critico[k] = f->critico[k + 1];
    }
    f->n--;
}

int Prds_FilaPor(PrdsFila *f, const uint8_t *quadro, int n, int critico)
{
    if (n <= 0 || n > PRDS_FILA_L) {
        f->recusados++;
        return 0;
    }
    if (f->n == PRDS_FILA_N) {
        int velho = -1;
        if (critico)
            for (int i = 0; i < f->n && velho < 0; i++)
                if (!f->critico[i]) velho = i;
        if (velho < 0) {
            f->recusados++;
            return 0;
        }
        Tirar(f, velho);
        f->descartados++;
    }
    memcpy(f->dados[f->n], quadro, (size_t)n);
    f->tam[f->n] = (uint16_t)n;
    f->critico[f->n] = (uint8_t)(critico != 0);
    f->n++;
    return 1;
}

int Prds_FilaTirar(PrdsFila *f, uint8_t *out, int max)
{
    if (f->n == 0) return 0;
    int i = 0;
    for (int k = 0; k < f->n; k++)
        if (f->critico[k]) {
            i = k;
            break;
        }
    int n = f->tam[i];
    if (n > max) return -1;
    memcpy(out, f->dados[i], (size_t)n);
    Tirar(f, i);
    return n;
}
