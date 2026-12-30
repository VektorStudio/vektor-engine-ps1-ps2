/* A captura de um quadro do PS2 (M13, 09/11): ver captura.h. */
#include "captura.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <stdint.h>
#include <fcntl.h>
#include <unistd.h>
#ifndef O_BINARY
#define O_BINARY 0
#endif

/* o endereço de uma tag virando ponteiro (no PC, o teste monta a cadeia num buffer e os endereços contam dele) */
#ifdef CAP_PC
static const u8 *s_pc_base;
#define PTR(a) (s_pc_base + (a))
#define ENDERECO(p) ((u32)((const u8 *)(p) - s_pc_base))
#else
#define PTR(a) ((const u8 *)(uintptr_t)(a))
#define ENDERECO(p) ((u32)(uintptr_t)(p))
#endif

#define CAP_BUF 16384 /* a escrita no host: vai em blocos (cada write é uma ida e volta ao PC) */
#define CAP_TAGS_MAX 200000

static char s_nome[CAPTURA_NOME];
static int s_pedida, s_feita;
static CapturaInfo s_info;
static char s_arq[CAPTURA_NOME + 16];

typedef struct {
    int fd, n;
    u8 *buf;
    CapturaInfo *info;
} Saida;

static int Escrever(Saida *s, const void *dados, int n)
{
    const u8 *d = (const u8 *)dados;
    for (int i = 0; i < n; i++) s->info->soma = s->info->soma * 31u + d[i];
    s->info->bytes += n;
    while (n > 0) {
        int cabe = CAP_BUF - s->n, k = n < cabe ? n : cabe;
        memcpy(s->buf + s->n, d, (size_t)k);
        s->n += k;
        d += k;
        n -= k;
        if (s->n == CAP_BUF) {
            if (write(s->fd, s->buf, CAP_BUF) != CAP_BUF) return 0;
            s->n = 0;
        }
    }
    return 1;
}

/* os comandos VIF de um trecho (as 2 palavras de cima da tag e os dados), com o que falta do comando anterior */
typedef struct {
    int falta, direct_falta;
} Vif;

static void VifContar(Vif *v, CapturaInfo *info, const u32 *w, int n)
{
    for (int i = 0; i < n; i++) {
        if (v->falta > 0) {
            int pula = v->falta < n - i ? v->falta : n - i;
            v->falta -= pula;
            i += pula - 1;
            continue;
        }
        u32 c = w[i];
        int cmd = (int)((c >> 24) & 0x7F), num = (int)((c >> 16) & 0xFF), imm = (int)(c & 0xFFFF);
        if (cmd >= 0x60) {
            int vn = (cmd >> 2) & 3, vl = cmd & 3, elems = num ? num : 256;
            int bits = vl == 3 ? 16 : (32 >> vl), comps = vl == 3 ? 1 : vn + 1;
            v->falta = (elems * comps * bits / 8 + 3) / 4;
            info->unpack++;
            continue;
        }
        switch (cmd) {
        case 0x14: case 0x15: info->mscal++; break;
        case 0x20: v->falta = 1; break;
        case 0x30: case 0x31: v->falta = 4; break;
        case 0x4A: v->falta = (num ? num : 256) * 2; break;
        case 0x50: case 0x51:
            info->direct++;
            info->direct_qwords += imm ? imm : 65536;
            v->falta = (imm ? imm : 65536) * 4;
            break;
        default: break;
        }
    }
}

/* anda pela cadeia como o DMA anda (os mesmos IDs que o doutor aceita) e grava cada tag com os dados dela */
static int Gravar(const char *arq, const void *inicio, int tte, unsigned quadro, CapturaInfo *info)
{
    memset(info, 0, sizeof *info);
    int fd = open(arq, O_WRONLY | O_CREAT | O_TRUNC | O_BINARY, 0644);
    if (fd < 0) {
        info->erro = 1;
        return 0;
    }
    Saida s = { fd, 0, (u8 *)malloc(CAP_BUF), info };
    if (!s.buf) {
        close(fd);
        info->erro = 2;
        return 0;
    }
    u32 cab[4] = { 0x51325350u /* "PS2Q" */, CAPTURA_VERSAO, (u32)(tte ? 1 : 0), quadro };
    int ok = Escrever(&s, cab, 16), fim = 0;
    Vif v = { 0, 0 };
    const u8 *p = (const u8 *)inicio;
    for (int n = 0; ok && !fim && n < CAP_TAGS_MAX; n++) {
        u64 tag = *(const u64 *)p;
        int qwc = (int)(tag & 0xFFFF), id = (int)((tag >> 28) & 7);
        u32 end = (u32)((tag >> 32) & 0x7FFFFFFFu);
        const u8 *dados = p + 16, *prox = 0;
        switch (id) {
        case 1: prox = dados + qwc * 16; break;           /* CNT */
        case 2: prox = PTR(end); break;                    /* NEXT */
        case 3: case 4: dados = PTR(end); prox = p + 16; break; /* REF, REFS */
        case 7: fim = 1; break;                            /* END */
        case 0: dados = PTR(end); fim = 1; break;          /* REFE */
        default: ok = 0; break;                            /* CALL/RET: a engine não usa (o doutor já recusa) */
        }
        if (!ok) break;
        info->tags++;
        info->qwords += qwc;
        if (tte) {
            VifContar(&v, info, (const u32 *)(p + 8), 2);
            VifContar(&v, info, (const u32 *)dados, qwc * 4);
        }
        ok = Escrever(&s, p, 16) && (qwc == 0 || Escrever(&s, dados, qwc * 16));
        p = prox;
    }
    if (ok && s.n > 0 && write(fd, s.buf, (size_t)s.n) != s.n) ok = 0;
    free(s.buf);
    close(fd);
    if (!ok) info->erro = 3;
    else if (!fim) info->erro = 4;
    return ok && fim;
}

void Captura_Pedir(const char *nome)
{
    int k = 0;
    if (nome)
        for (; nome[k] && k < CAPTURA_NOME - 1; k++) {
            char c = nome[k];
            s_nome[k] = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') ? c : '_';
        }
    s_nome[k] = 0;
    if (!k) snprintf(s_nome, sizeof s_nome, "quadro");
    s_pedida = 1;
    s_feita = 0;
}

int Captura_Pedida(void) { return s_pedida; }
const CapturaInfo *Captura_Info(void) { return &s_info; }

static unsigned s_quadro;
void Captura_Marcar(unsigned quadro) { s_quadro = quadro; }

int Captura_Cadeia(const void *inicio, int tte)
{
    if (!s_pedida) return 0;
    s_pedida = 0;
    snprintf(s_arq, sizeof s_arq, "host:%s.bin", s_nome);
    int ok = Gravar(s_arq, inicio, tte, s_quadro, &s_info);
    s_feita = 1; /* com ou sem erro: quem pediu fica sabendo pelo Captura_Info */
    return ok;
}

int Captura_Feita(char *ppm, int max)
{
    if (!s_feita) return 0;
    s_feita = 0;
    snprintf(ppm, (size_t)max, "host:%s.ppm", s_nome);
    return 1;
}

static int LerDeVolta(const char *arq, int *bytes, unsigned *soma)
{
    int fd = open(arq, O_RDONLY | O_BINARY);
    if (fd < 0) return 0;
    u8 *buf = (u8 *)malloc(CAP_BUF);
    if (!buf) {
        close(fd);
        return 0;
    }
    *bytes = 0;
    *soma = 0;
    int n;
    while ((n = (int)read(fd, buf, CAP_BUF)) > 0) {
        for (int i = 0; i < n; i++) *soma = *soma * 31u + buf[i];
        *bytes += n;
    }
    free(buf);
    close(fd);
    return 1;
}

int Captura_Conferir(char *msg, int max)
{
    int bytes = 0;
    unsigned soma = 0;
    if (s_info.erro) {
        static const char *const erros[5] = { "", "sem o host: do PC", "sem memoria", "a escrita falhou", "a cadeia nao acabou" };
        snprintf(msg, (size_t)max, "%s nao gravado: %s", s_arq, erros[s_info.erro < 5 ? s_info.erro : 3]);
        return 0;
    }
    if (!LerDeVolta(s_arq, &bytes, &soma)) {
        snprintf(msg, (size_t)max, "%s gravado mas nao abriu para ler de volta", s_arq);
        return 0;
    }
    int ok = bytes == s_info.bytes && soma == s_info.soma && s_info.tags > 0;
    snprintf(msg, (size_t)max, "%s: %d tags, %d qwords, %d bytes (lidos de volta %d, soma %s); VIF: %d UNPACK, %d MSCAL, %d DIRECT (%d qwords ao GIF)",
             s_arq, s_info.tags, s_info.qwords, s_info.bytes, bytes, soma == s_info.soma ? "igual" : "diferente", s_info.unpack, s_info.mscal, s_info.direct,
             s_info.direct_qwords);
    return ok;
}

/* ------------------------------------------------------------------ o autoteste */

int Captura_Teste(const char *arquivo, char *msg, int max)
{
    static u32 cad[3 * 4 + 2 * 4] __attribute__((aligned(16))); /* as 3 tags e os 2 qwords do CNT */
    static u32 ref[2 * 4] __attribute__((aligned(16)));          /* os dados do REF: o GIFtag e o PRIM */
#ifdef CAP_PC
    s_pc_base = (uintptr_t)cad < (uintptr_t)ref ? (const u8 *)cad : (const u8 *)ref;
#endif
    memset(cad, 0, sizeof cad);
    /* tag 0: CNT de 2 qwords; na tag, 2 NOP; nos dados: UNPACK V4-32 de 1 elemento no buffer (4 palavras), MSCAL 0 e 2 NOP */
    cad[0] = 2u | (1u << 28);
    cad[2] = 0;
    cad[3] = 0;
    cad[4] = (0x6Cu << 24) | (1u << 16) | 0x8000u;
    cad[5] = 0x3F800000u;
    cad[6] = 0x40000000u;
    cad[7] = 0x40400000u;
    cad[8] = 0x3F800000u;
    cad[9] = 0x14u << 24;
    cad[10] = 0;
    cad[11] = 0;
    /* tag 1: REF de 2 qwords para o ref[]; na tag, NOP e DIRECT de 2 qwords */
    cad[12] = 2u | (3u << 28);
    cad[13] = ENDERECO(ref);
    cad[14] = 0;
    cad[15] = (0x50u << 24) | 2u;
    /* tag 2: END sem dados */
    cad[16] = 7u << 28;
    /* o GIFtag (NLOOP 1, EOP, PACKED, 1 registrador A+D) e o PRIM = triângulo */
    memset(ref, 0, sizeof ref);
    ref[0] = 1u | (1u << 15);
    ref[1] = 1u << 28;
    ref[2] = 0xEu;
    ref[4] = 3u;
    ref[6] = 0x00u;
    CapturaInfo info;
    int gravou = Gravar(arquivo, cad, 1, 7u, &info);
    if (!gravou && info.erro == 1) {
        snprintf(msg, (size_t)max, "sem o host: do PC para gravar %s", arquivo);
        return 2;
    }
    int bytes = 0;
    unsigned soma = 0;
    int leu = gravou && LerDeVolta(arquivo, &bytes, &soma);
    int ok = leu && info.tags == 3 && info.qwords == 4 && info.bytes == 16 + 3 * 16 + 4 * 16 && bytes == info.bytes && soma == info.soma &&
             info.unpack == 1 && info.mscal == 1 && info.direct == 1 && info.direct_qwords == 2;
    snprintf(msg, (size_t)max, "a cadeia de teste em %s: %d tags, %d qwords, %d bytes (lidos %d, soma %s); VIF %d UNPACK, %d MSCAL, %d DIRECT de %d qwords; erro %d",
             arquivo, info.tags, info.qwords, info.bytes, bytes, soma == info.soma ? "igual" : "diferente", info.unpack, info.mscal, info.direct,
             info.direct_qwords, info.erro);
    return ok;
}
