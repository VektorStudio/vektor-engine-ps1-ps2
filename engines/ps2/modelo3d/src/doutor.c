#include "doutor.h"
#include "texto.h"
#include "crash.h"
#include "inspetor.h"
#include "depurar.h"
#include "pilha.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <stdarg.h>
#include <math.h>
#include <kernel.h>
#include <unistd.h>
#include <graph.h>
#include <draw.h>
#include <draw2d.h>
#include <timer.h>
#include <libpad.h>

/* os registradores (o manual do EE e o do GS): o CHCR do DMA (o bit 8 é o STR, "transferindo"), o CSR do GS (o bit 1 é
 * o FINISH) e o BGCOLOR do GS (a cor do fundo do circuito de saída: R nos bits 0-7, G 8-15, B 16-23) */
#define D1_CHCR ((volatile u32 *)0x10009000)
#define D2_CHCR ((volatile u32 *)0x1000A000)
#define GS_CSR ((volatile u64 *)0x12001000)
#define GS_BGCOLOR ((volatile u64 *)0x120000E0)
#define TICKS_S 294912000u /* o contador do EE (COP0 Count) */

static const char *const NOMES[DOUTOR_ERROS] = {
    "ERR_ALIGN_16", "ERR_CACHE_HAZARD", "ERR_VU1_OVERFLOW", "ERR_VIF", "ERR_CADEIA", "ERR_GS_GUARD_BAND", "ERR_VRAM_OVERLAP",
};

static void (*s_log)(const char *fmt, ...);
static int s_erros[DOUTOR_ERROS];
static char s_detalhe[DOUTOR_ERROS][64];
static int s_silencio, s_teste_erro;
static int s_panico; /* 1 = um erro do validador chama a tela de crash (Doutor_Panico) */
static DoutorVu1 s_vu1 = { 448, 896, 2048, 0 };
static int s_frame_ini = -1, s_frame_fim, s_z_ini = -1, s_z_fim;
static int s_barras;
static u32 s_botoes_antes;
static u32 s_t_comeco, s_t_envio;
static int s_us_ee, s_us_dma, s_us_vu1, s_us_gs;

static void Erro(int cod, const char *fmt, ...) __attribute__((format(printf, 2, 3)));
static void Erro(int cod, const char *fmt, ...)
{
    if (s_silencio) {
        if (s_teste_erro < 0) s_teste_erro = cod;
        return;
    }
    s_erros[cod]++;
    if (s_erros[cod] > 1) return;
    va_list ap;
    va_start(ap, fmt);
    vsnprintf(s_detalhe[cod], sizeof s_detalhe[cod], fmt, ap);
    va_end(ap);
    if (s_log) s_log("PS2ENGINE:DOUTOR FAIL %s %s", NOMES[cod], s_detalhe[cod]);
    if (s_panico) {
        static char motivo[120];
        snprintf(motivo, sizeof motivo, "DOUTOR %s %s", NOMES[cod], s_detalhe[cod]);
        Crash_Panico(motivo);
    }
}

void Doutor_Iniciar(void (*log)(const char *fmt, ...), const framebuffer_t *frame, const zbuffer_t *z)
{
    s_log = log;
    if (frame) {
        s_frame_ini = (int)frame->address;
        s_frame_fim = s_frame_ini + graph_vram_size((int)frame->width, (int)frame->height, (int)frame->psm, GRAPH_ALIGN_PAGE);
    }
    if (frame && z) {
        s_z_ini = (int)z->address;
        s_z_fim = s_z_ini + graph_vram_size((int)frame->width, (int)frame->height, (int)z->zsm, GRAPH_ALIGN_PAGE);
    }
}

void Doutor_Vu1(const DoutorVu1 *vu1) { s_vu1 = *vu1; }

/* ------------------------------------------------------------------ o validador */

/* o estado dos comandos VIF: quantas palavras de dados ainda faltam do comando aberto */
typedef struct {
    int falta;
    int tags, unpacks, mscal, direct;
} Vif;

/* passa n palavras de 32 bits pelos comandos VIF; 0 = erro */
static int VifPalavras(Vif *v, const u32 *w, int n)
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
            /* UNPACK: vn = componentes - 1, vl = 32/16/8/5 bits; o destino em qwords, o bit 15 soma o TOPS (o buffer atual) */
            int vn = (cmd >> 2) & 3, vl = cmd & 3, elems = num ? num : 256;
            int bits = vl == 3 ? 16 : (32 >> vl), comps = vl == 3 ? 1 : vn + 1;
            v->falta = (elems * comps * bits / 8 + 3) / 4;
            int dest = imm & 0x3FF;
            v->unpacks++;
            if (imm & 0x8000) {
                if (dest + elems > s_vu1.metade) {
                    Erro(DOUTOR_VU1_OVERFLOW, "UNPACK no buffer duplo: %d + %d qwords > %d", dest, elems, s_vu1.metade);
                    return 0;
                }
            } else if (dest < s_vu1.area_fixa || dest + elems > 1024) {
                Erro(DOUTOR_VU1_OVERFLOW, "UNPACK absoluto em %d..%d (a area fixa e %d..1023)", dest, dest + elems - 1, s_vu1.area_fixa);
                return 0;
            }
            continue;
        }
        switch (cmd) {
        case 0x00: case 0x01: case 0x02: case 0x03: case 0x04: case 0x05: case 0x06: case 0x07:
        case 0x10: case 0x11: case 0x13: case 0x17:
            break; /* NOP, STCYCL, OFFSET, BASE, ITOP, STMOD, MSKPATH3, MARK, FLUSHE, FLUSH, FLUSHA, MSCNT */
        case 0x14: case 0x15:
            v->mscal++;
            if (imm >= s_vu1.programa) {
                Erro(DOUTOR_VIF, "MSCAL em %d (o microprograma tem %d instrucoes)", imm, s_vu1.programa);
                return 0;
            }
            if (imm < s_vu1.tabela) {
                Erro(DOUTOR_VIF, "MSCAL em %d, dentro da tabela de entradas (as %d primeiras instrucoes sao dados)", imm, s_vu1.tabela);
                return 0;
            }
            break;
        case 0x20: v->falta = 1; break; /* STMASK */
        case 0x30: case 0x31: v->falta = 4; break; /* STROW, STCOL */
        case 0x4A: v->falta = (num ? num : 256) * 2; break; /* MPG */
        case 0x50: case 0x51: /* DIRECT, DIRECTHL */
            v->direct++;
            v->falta = (imm ? imm : 65536) * 4;
            break;
        default:
            Erro(DOUTOR_VIF, "comando VIF 0x%02X desconhecido (palavra 0x%08X)", cmd, (unsigned)c);
            return 0;
        }
    }
    return 1;
}

/* um endereço de dados que o DMA pode ler: a RAM (32 MB) ou os espelhos sem cache (0x2...) e acelerado (0x3..., o UCAB),
 * fora do 1º MB, que é do kernel (o mapa de memória do psdevwiki: o UCAB começa em 0x30100000) */
static int NaRam(u32 a)
{
    u32 f = a & 0x0FFFFFFFu;
    return f >= 0x00100000u && f < 0x02000000u && (a >> 28) <= 3 && (a >> 28) != 1;
}

int Doutor_ValidarCadeia(const void *inicio, int tte, int cache_limpo)
{
    Vif v;
    memset(&v, 0, sizeof v);
    const u8 *p = (const u8 *)inicio;
    for (int n = 0; n < 200000; n++) {
        if (((u32)p & 15) != 0) {
            Erro(DOUTOR_ALIGN_16, "tag %d em 0x%08X", n, (unsigned)(u32)p);
            return 0;
        }
        if (!NaRam((u32)p)) {
            Erro(DOUTOR_CADEIA, "tag %d fora da RAM: 0x%08X", n, (unsigned)(u32)p);
            return 0;
        }
        u64 tag = *(const u64 *)p;
        int qwc = (int)(tag & 0xFFFF), id = (int)((tag >> 28) & 7);
        u32 end = (u32)((tag >> 32) & 0x7FFFFFFFu);
        v.tags++;
        if (tte && !VifPalavras(&v, (const u32 *)(p + 8), 2)) return 0;
        const u8 *dados = p + 16, *prox = 0;
        int fim = 0;
        switch (id) {
        case 1: prox = dados + qwc * 16; break;       /* CNT */
        case 2: prox = (const u8 *)end; break;        /* NEXT */
        case 3: case 4:                               /* REF, REFS */
            dados = (const u8 *)end;
            prox = p + 16;
            break;
        case 7: fim = 1; break;                        /* END */
        case 0: dados = (const u8 *)end; fim = 1; break; /* REFE */
        default:
            Erro(DOUTOR_CADEIA, "tag %d com o ID %d (CALL/RET: a engine nao usa)", n, id);
            return 0;
        }
        if (qwc > 0) {
            if (((u32)dados & 15) != 0) {
                Erro(DOUTOR_ALIGN_16, "dados da tag %d em 0x%08X", n, (unsigned)(u32)dados);
                return 0;
            }
            if (!NaRam((u32)dados)) {
                Erro(DOUTOR_CADEIA, "dados da tag %d fora da RAM: 0x%08X", n, (unsigned)(u32)dados);
                return 0;
            }
            if (!cache_limpo && ((u32)dados >> 28) == 0) {
                Erro(DOUTOR_CACHE_HAZARD, "dados da tag %d em 0x%08X com cache e sem FlushCache", n, (unsigned)(u32)dados);
                return 0;
            }
            if (tte && !VifPalavras(&v, (const u32 *)dados, qwc * 4)) return 0;
        }
        if (fim) {
            if (tte && v.falta > 0) {
                Erro(DOUTOR_VIF, "a cadeia acabou no meio de um comando VIF (faltaram %d palavras)", v.falta);
                return 0;
            }
            return 1;
        }
        p = prox;
    }
    Erro(DOUTOR_CADEIA, "a cadeia passou de 200000 tags sem END");
    return 0;
}

void Doutor_Silencio(int ligar) { s_silencio = ligar ? 1 : 0; }

int Doutor_Matriz(const char *qual, const float *m)
{
    for (int i = 0; i < 16; i++) {
        u32 b;
        memcpy(&b, &m[i], 4);
        /* o expoente todo em 1 (o padrão de infinito/NaN do IEEE, que a FPU do EE não trata) ou um número que estoura a
         * grade de 4096 do GS mesmo depois da divisão por w */
        if (((b >> 23) & 0xFF) == 0xFF || fabsf(m[i]) > 1e15f) {
            Erro(DOUTOR_GS_GUARD_BAND, "%s[%d] = 0x%08X", qual, i, (unsigned)b);
            return 0;
        }
    }
    return 1;
}

int Doutor_Vram(const char *qual, int endereco, int palavras)
{
    int fim = endereco + palavras;
    if (endereco < 0 || fim > 1024 * 1024) {
        Erro(DOUTOR_VRAM_OVERLAP, "%s em %d..%d fora dos 4 MB", qual, endereco, fim);
        return 0;
    }
    if ((s_frame_ini >= 0 && endereco < s_frame_fim && fim > s_frame_ini) || (s_z_ini >= 0 && endereco < s_z_fim && fim > s_z_ini)) {
        Erro(DOUTOR_VRAM_OVERLAP, "%s em %d..%d em cima da tela (%d..%d) ou do zbuffer (%d..%d)", qual, endereco, fim, s_frame_ini, s_frame_fim,
             s_z_ini, s_z_fim);
        return 0;
    }
    Inspetor_Marcar(qual, endereco, palavras); /* o inspetor de VRAM mostra o que passou */
    return 1;
}

int Doutor_ErrosTotal(void)
{
    int t = 0;
    for (int i = 0; i < DOUTOR_ERROS; i++) t += s_erros[i];
    return t;
}

/* ------------------------------------------------------------------ o tempo do quadro */

static void Fundo(u32 rgb)
{
    if (s_barras) *GS_BGCOLOR = rgb;
}

void Doutor_Quadro(u32 botoes)
{
    const u32 combo = PAD_L1 | PAD_R1 | PAD_SELECT;
    /* (M13) com o L2 ou o R2 juntos, o combo é o do menu de depuração */
    if ((botoes & combo) == combo && (s_botoes_antes & combo) != combo && !(botoes & (PAD_L2 | PAD_R2))) {
        Doutor_Barras(!s_barras);
        if (s_log) s_log("PS2ENGINE:DOUTORBARRAS %s (L1 + R1 + Select)", s_barras ? "ligadas" : "desligadas");
    }
    s_botoes_antes = botoes;
}

void Doutor_Barras(int ligadas)
{
    s_barras = ligadas;
    if (!ligadas) *GS_BGCOLOR = 0;
}

void Doutor_Comeco(void)
{
    s_t_comeco = cpu_ticks();
    Fundo(0x800000); /* azul: o EE */
}

static int s_ee_medido; /* o Doutor_FimEE já mediu o EE deste quadro (DT-303) */

void Doutor_FimEE(void)
{
    s_us_ee = (int)((u64)(cpu_ticks() - s_t_comeco) * 1000000u / TICKS_S);
    s_ee_medido = 1;
}

void Doutor_Envio(void)
{
    s_t_envio = cpu_ticks();
    if (!s_ee_medido) s_us_ee = (int)((u64)(s_t_envio - s_t_comeco) * 1000000u / TICKS_S);
    s_ee_medido = 0;
    Fundo(0x00C0C0); /* amarelo: o DMA */
}

static int Vu1Ocupada(void)
{
    int st;
    __asm__ __volatile__("cfc2 %0, $vi29" : "=r"(st));
    return (st & 0x100) != 0; /* VBS1 */
}

/* FR5: a linha do tempo (ver doutor.h) */
#define GIF_STAT ((volatile u32 *)0x10003020)
#define LINHA_MAX 512
#define LINHA_PASSO (TICKS_S / 200000u) /* 5 µs */
typedef struct {
    u16 us;   /* desde o envio */
    u8 bits;  /* 1 DMA1, 2 DMA2, 4 VU1, 8 OPH, 16 o GS acabou (FINISH) */
    u8 apath; /* o APATH cru (0 a 3) */
    u8 fqc;   /* 0 a 16 */
} LinhaAmostra;
static LinhaAmostra s_linha[LINHA_MAX];
static int s_linha_n, s_linha_pedida;

void Doutor_LinhaPedir(void)
{
    s_linha_pedida = 1;
}

int Doutor_LinhaAmostras(void)
{
    return s_linha_n;
}

static void LinhaAnotar(u32 t)
{
    if (s_linha_n >= LINHA_MAX) return;
    u32 us = (u32)((u64)(t - s_t_envio) * 1000000u / TICKS_S);
    u32 gif = *GIF_STAT;
    LinhaAmostra *a = &s_linha[s_linha_n++];
    a->us = (u16)(us > 65535u ? 65535u : us);
    a->bits = (u8)(((*D1_CHCR & 0x100) ? 1 : 0) | ((*D2_CHCR & 0x100) ? 2 : 0) | (Vu1Ocupada() ? 4 : 0) | ((gif >> 9) & 1 ? 8 : 0) |
                   ((*GS_CSR & 2) ? 16 : 0));
    a->apath = (u8)((gif >> 10) & 3);
    a->fqc = (u8)((gif >> 24) & 31);
}

int Doutor_LinhaGravar(const char *arquivo)
{
    if (s_linha_n == 0) return 0;
    FILE *f = fopen(arquivo, "w");
    if (!f) return 0;
    fprintf(f, "us,dma1,dma2,vu1,gif_oph,gif_apath,gif_fqc,gs_acabou\n");
    for (int i = 0; i < s_linha_n; i++) {
        const LinhaAmostra *a = &s_linha[i];
        fprintf(f, "%u,%d,%d,%d,%d,%u,%u,%d\n", (unsigned)a->us, a->bits & 1, (a->bits >> 1) & 1, (a->bits >> 2) & 1, (a->bits >> 3) & 1,
                (unsigned)a->apath, (unsigned)a->fqc, (a->bits >> 4) & 1);
    }
    fclose(f);
    return 1;
}

void Doutor_LinhaResumo(char *msg, int max)
{
    int n = s_linha_n, d1 = 0, d2 = 0, vu = 0, oph = 0, fqc = 0, fqc_max = 0;
    for (int i = 0; i < n; i++) {
        const LinhaAmostra *a = &s_linha[i];
        d1 += a->bits & 1;
        d2 += (a->bits >> 1) & 1;
        vu += (a->bits >> 2) & 1;
        oph += (a->bits >> 3) & 1;
        fqc += a->fqc;
        if (a->fqc > fqc_max) fqc_max = a->fqc;
    }
    if (n == 0) {
        snprintf(msg, (size_t)max, "nenhuma amostra");
        return;
    }
    snprintf(msg, (size_t)max, "%d amostras de 5 us (%u us): DMA1 %d%%, DMA2 %d%%, VU1 %d%%, GIF mandando %d%%, fila do GIF media %d/10 e maxima %d quadwords",
             n, (unsigned)s_linha[n - 1].us, d1 * 100 / n, d2 * 100 / n, vu * 100 / n, oph * 100 / n, fqc * 10 / n, fqc_max);
}

void Doutor_EsperarQuadro(int canal_vif1)
{
    volatile u32 *chcr = canal_vif1 ? D1_CHCR : D2_CHCR;
    int dma_ok = 0, vu_ok = !canal_vif1, gs_ok = 0;
    u32 t_dma = s_t_envio, t_vu = s_t_envio, t_gs = s_t_envio;
    int linha = s_linha_pedida;
    u32 t_linha = s_t_envio;
    if (linha) {
        s_linha_pedida = 0;
        s_linha_n = 0;
    }
    for (;;) {
        u32 t = cpu_ticks();
        if (linha && t - t_linha >= LINHA_PASSO) {
            t_linha = t;
            LinhaAnotar(t);
        }
        if (!dma_ok && !(*chcr & 0x100)) {
            dma_ok = 1;
            t_dma = t;
            Fundo(0xC000C0); /* roxo: a VU1 */
        }
        if (dma_ok && !vu_ok && !Vu1Ocupada()) {
            vu_ok = 1;
            t_vu = t;
            Fundo(0x0000C0); /* vermelho: o GS */
        }
        if (!gs_ok && (*GS_CSR & 2)) {
            gs_ok = 1;
            t_gs = t;
        }
        if (dma_ok && vu_ok && gs_ok) break;
        if (t - s_t_envio > TICKS_S / 2) break; /* meio segundo: o draw_wait_finish abaixo segue esperando como antes */
    }
    if (linha) LinhaAnotar(cpu_ticks()); /* o estado no fim (o quadro já podia ter acabado quando o EE chegou aqui) */
    draw_wait_finish();
    Fundo(0);
    s_us_dma = (int)((u64)(t_dma - s_t_envio) * 1000000u / TICKS_S);
    s_us_vu1 = canal_vif1 ? (int)((u64)(t_vu - s_t_envio) * 1000000u / TICKS_S) : 0;
    s_us_gs = (int)((u64)(t_gs - s_t_envio) * 1000000u / TICKS_S);
}

void Doutor_Tempos(int *ee, int *dma, int *vu1, int *gs)
{
    *ee = s_us_ee;
    *dma = s_us_dma;
    *vu1 = s_us_vu1;
    *gs = s_us_gs;
}

qword_t *Doutor_Desenhar(qword_t *q, const framebuffer_t *frame)
{
    q = Dep_Desenhar(q, frame); /* o menu de depuração (M13), aberto só nos builds de teste */
    int total = Doutor_ErrosTotal();
    if (!s_barras && total == 0) return q;
    int mx = (int)frame->width / 2, my = (int)frame->height / 2;
    if (s_barras) {
        atest_t at = { .enable = DRAW_DISABLE, .method = ATEST_METHOD_GREATER, .compval = 0, .keep = ATEST_KEEP_FRAMEBUFFER };
        dtest_t dt = { .enable = DRAW_DISABLE, .pass = DRAW_DISABLE };
        ztest_t zt = { .enable = DRAW_ENABLE, .method = ZTEST_METHOD_ALLPASS };
        q = draw_pixel_test(q, 0, &at, &dt, &zt);
        /* 100% = um quadro: 16.667 us no NTSC, 20.000 no PAL; a barra de 100% tem 200 pixels (até 300 = 150%) */
        int orc = graph_get_region() == GRAPH_MODE_PAL ? 20000 : 16667;
        const int us[4] = { s_us_ee, s_us_dma, s_us_vu1, s_us_gs };
        const u8 cor[4][3] = { { 40, 60, 255 }, { 255, 220, 0 }, { 190, 60, 255 }, { 255, 40, 40 } };
        rect_t r;
        r.color.a = 0x80;
        r.color.q = 1.0f;
        r.v0.z = r.v1.z = 0xFFFFFFFFu;
        for (int i = 0; i < 4; i++) {
            int w = us[i] * 200 / orc;
            if (w > 300) w = 300;
            if (w < 1) w = 1;
            r.color.r = cor[i][0];
            r.color.g = cor[i][1];
            r.color.b = cor[i][2];
            r.v0.x = (float)(24 - mx);
            r.v0.y = (float)(2 + i * 4 - my);
            r.v1.x = (float)(24 + w - mx);
            r.v1.y = (float)(2 + i * 4 + 3 - my);
            q = draw_rect_filled(q, 0, &r);
        }
        /* a marca de 100% (1 quadro) */
        r.color.r = r.color.g = r.color.b = 255;
        r.v0.x = (float)(224 - mx);
        r.v1.x = (float)(225 - mx);
        r.v0.y = (float)(1 - my);
        r.v1.y = (float)(18 - my);
        q = draw_rect_filled(q, 0, &r);
        zt.method = ZTEST_METHOD_GREATER_EQUAL;
        q = draw_pixel_test(q, 0, &at, &dt, &zt);
        char t[96];
        snprintf(t, sizeof t, "EE %d.%d DMA %d.%d VU1 %d.%d GS %d.%d ms", s_us_ee / 1000, s_us_ee % 1000 / 100, s_us_dma / 1000,
                 s_us_dma % 1000 / 100, s_us_vu1 / 1000, s_us_vu1 % 1000 / 100, s_us_gs / 1000, s_us_gs % 1000 / 100);
        q = Texto_Desenhar(q, 24, (int)frame->height - 24, t, 110, 110, 110);
    }
    /* os erros do validador (cada código com a contagem), acima da linha dos tempos */
    int lin = 0;
    for (int i = 0; i < DOUTOR_ERROS; i++) {
        if (!s_erros[i]) continue;
        char t[96];
        snprintf(t, sizeof t, "%s x%d", NOMES[i], s_erros[i]);
        q = Texto_Desenhar(q, 24, (int)frame->height - 40 - lin * 14, t, 128, 40, 40);
        lin++;
    }
    return q;
}

/* ------------------------------------------------------------------ o autoteste */

#define TAG(qwc, id, end) ((u64)(qwc) | ((u64)(id) << 28) | ((u64)(u32)(end) << 32))
#define VIF(cmd, num, imm) (((u32)(cmd) << 24) | ((u32)(num) << 16) | (u32)(imm))

static int Caso(const void *cadeia, int tte, int limpo, int esperado)
{
    s_silencio = 1;
    s_teste_erro = -1;
    int ok = Doutor_ValidarCadeia(cadeia, tte, limpo);
    s_silencio = 0;
    return esperado < 0 ? ok : (!ok && s_teste_erro == esperado);
}

int Doutor_Teste(char *msg, int max)
{
    static u64 c[16][2] __attribute__((aligned(16)));
    static u8 dados[64] __attribute__((aligned(16)));
    int passou = 0, total = 0;
    char falhas[64] = "";
#define CONFERE(nome, cond)                                                                                                            \
    do {                                                                                                                               \
        total++;                                                                                                                       \
        if (cond) passou++;                                                                                                            \
        else if (strlen(falhas) + strlen(nome) + 2 < sizeof falhas) {                                                                  \
            strcat(falhas, " ");                                                                                                       \
            strcat(falhas, nome);                                                                                                      \
        }                                                                                                                              \
    } while (0)
    /* 1. certa: CNT com STCYCL + UNPACK de 1 qword no buffer atual, CNT com FLUSH + MSCAL na 1ª entrada (depois da
     *    tabela de entradas do começo do microprograma), END */
    memset(c, 0, sizeof c);
    c[0][0] = TAG(1, 1, 0);
    c[0][1] = (u64)VIF(0x01, 0, 0x0101) | ((u64)VIF(0x6C, 1, 0x8000) << 32);
    c[2][0] = TAG(0, 1, 0);
    c[2][1] = (u64)VIF(0x11, 0, 0) | ((u64)VIF(0x14, 0, (u32)s_vu1.tabela) << 32);
    c[3][0] = TAG(0, 7, 0);
    CONFERE("certa", Caso(c, 1, 1, -1));
    /* 2. REF para dados fora do alinhamento de 16 */
    memset(c, 0, sizeof c);
    c[0][0] = TAG(1, 3, (u32)(dados + 4));
    c[0][1] = (u64)VIF(0x01, 0, 0x0101) | ((u64)VIF(0x6C, 1, 0x8000) << 32);
    c[1][0] = TAG(0, 7, 0);
    CONFERE("align", Caso(c, 1, 1, DOUTOR_ALIGN_16));
    /* 3. REF em memória com cache sem FlushCache */
    c[0][0] = TAG(1, 3, (u32)dados);
    CONFERE("cache", Caso(c, 1, 0, DOUTOR_CACHE_HAZARD));
    /* 4. UNPACK no buffer duplo passando da metade */
    memset(c, 0, sizeof c);
    c[0][0] = TAG(0, 1, 0);
    c[0][1] = (u64)VIF(0x01, 0, 0x0101) | ((u64)VIF(0x6C, 16, 0x8000 | (s_vu1.metade - 8)) << 32);
    c[1][0] = TAG(0, 7, 0);
    CONFERE("estouro", Caso(c, 1, 1, DOUTOR_VU1_OVERFLOW));
    /* 5. UNPACK absoluto dentro do buffer duplo */
    c[0][1] = (u64)VIF(0x01, 0, 0x0101) | ((u64)VIF(0x6C, 4, 100) << 32);
    CONFERE("absoluto", Caso(c, 1, 1, DOUTOR_VU1_OVERFLOW));
    /* 6. um comando VIF que não existe */
    c[0][1] = (u64)VIF(0x3F, 0, 0);
    CONFERE("vif", Caso(c, 1, 1, DOUTOR_VIF));
    /* 7. MSCAL fora do microprograma */
    c[0][1] = (u64)VIF(0x14, 0, s_vu1.programa + 10);
    CONFERE("mscal", Caso(c, 1, 1, DOUTOR_VIF));
    /* 7b. MSCAL dentro da tabela de entradas (dados, não instruções; DT-103) */
    if (s_vu1.tabela > 0) {
        c[0][1] = (u64)VIF(0x14, 0, 0);
        CONFERE("tabela", Caso(c, 1, 1, DOUTOR_VIF));
    }
    /* 8. uma tag CALL */
    memset(c, 0, sizeof c);
    c[0][0] = TAG(0, 5, (u32)c[4]);
    CONFERE("call", Caso(c, 1, 1, DOUTOR_CADEIA));
    /* 8b. uma REF com dados no 1º MB (a memória do kernel) */
    memset(c, 0, sizeof c);
    c[0][0] = TAG(1, 3, 0x00080000u);
    c[1][0] = TAG(0, 7, 0);
    CONFERE("kernel", Caso(c, 0, 1, DOUTOR_CADEIA));
    /* 9. a cadeia do GIF (sem VIF): CNT + END certa */
    memset(c, 0, sizeof c);
    c[0][0] = TAG(1, 1, 0);
    c[2][0] = TAG(0, 7, 0);
    CONFERE("gif", Caso(c, 0, 1, -1));
    /* 10. uma matriz com o padrão de infinito e outra com 1e20 */
    {
        float m[16] = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };
        int ok1 = 0, ok2 = 0, ok3 = 0;
        s_silencio = 1;
        s_teste_erro = -1;
        ok1 = Doutor_Matriz("teste", m);
        u32 inf = 0x7F800000u;
        memcpy(&m[5], &inf, 4);
        ok2 = !Doutor_Matriz("teste", m) && s_teste_erro == DOUTOR_GS_GUARD_BAND;
        m[5] = 1e20f;
        s_teste_erro = -1;
        ok3 = !Doutor_Matriz("teste", m) && s_teste_erro == DOUTOR_GS_GUARD_BAND;
        s_silencio = 0;
        CONFERE("matriz", ok1 && ok2 && ok3);
    }
    /* 11. uma textura em cima da tela (só com a tela conhecida: fora do ps2gl) */
    if (s_frame_ini >= 0) {
        s_silencio = 1;
        s_teste_erro = -1;
        int ok = !Doutor_Vram("teste", s_frame_ini + 64, 256) && s_teste_erro == DOUTOR_VRAM_OVERLAP && Doutor_Vram("teste", s_z_fim, 256);
        s_silencio = 0;
        CONFERE("vram", ok);
    }
#undef CONFERE
    snprintf(msg, (size_t)max, "%d de %d casos do validador (certa, alinhamento, cache, estouro e absoluto na VU1, VIF, MSCAL, CALL, kernel, GIF, matriz%s)%s%s",
             passou, total, s_frame_ini >= 0 ? ", VRAM" : "", falhas[0] ? "; erraram:" : "", falhas);
    return passou == total;
}

/* ------------------------------------------------------------------ o mapa da memória (item 43e, DT-105) */

/* os símbolos do linkfile do ps2sdk: o fim do programa (o _end, depois do bss), o começo do bss e o tamanho da pilha */
extern char _end[], _fbss[], _stack_size[];

u32 Doutor_HeapUsado(void)
{
    char *topo = (char *)sbrk(0);
    return topo && topo != (char *)-1 && topo > _end ? (u32)(topo - _end) : 0;
}

static int s_monitor;
static u32 s_monitor_limite = 1024u * 1024u;

void Doutor_Monitor(int ligar, int limite_kb)
{
    s_monitor = ligar ? 1 : 0;
    s_monitor_limite = (u32)(limite_kb > 0 ? limite_kb : 1024) * 1024u;
}

int Doutor_MonitorLigado(void) { return s_monitor; }

void Doutor_Folgas(u32 *heap, u32 *pilha)
{
    u32 topo = ((u32)_end & 0x0FFFFFFFu) + Doutor_HeapUsado(), fim = (u32)EndOfHeap() & 0x0FFFFFFFu;
    int pu = Pilha_Usada(), pt = Pilha_Tamanho();
    *heap = fim > topo ? fim - topo : 0u;
    *pilha = pt > pu ? (u32)(pt - pu) : 0u;
}

int Doutor_MonitorTexto(char *t, int max, u32 heap_livre, u32 pilha_livre, int tri_vu1, int tri_ee, int vozes, unsigned spu_usada,
                        unsigned spu_total)
{
    int alerta = heap_livre < s_monitor_limite;
    snprintf(t, (size_t)max, "%sheap %u KB pilha %u KB VU1 %d EE %d voz %d/24 SPU2 %u/%u KB", alerta ? "! " : "", (unsigned)(heap_livre / 1024u),
             (unsigned)(pilha_livre / 1024u), tri_vu1, tri_ee, vozes, spu_usada / 1024u, spu_total / 1024u);
    return alerta;
}

int Doutor_TesteMonitor(char *msg, int max)
{
    int lig = s_monitor;
    u32 lim = s_monitor_limite;
    char a[96], b[96], c[96];
    int erros = 0;
    Doutor_Monitor(1, 0);
    int al_a = Doutor_MonitorTexto(a, sizeof a, 3u * 1024u * 1024u, 100u * 1024u, 12000, 300, 5, 800u * 1024u, 1900u * 1024u);
    erros += al_a || strcmp(a, "heap 3072 KB pilha 100 KB VU1 12000 EE 300 voz 5/24 SPU2 800/1900 KB") != 0;
    int al_b = Doutor_MonitorTexto(b, sizeof b, 1024u * 1024u - 1u, 100u * 1024u, 0, 0, 0, 0u, 1900u * 1024u);
    erros += !al_b || b[0] != '!';
    Doutor_Monitor(1, 512); /* o limite configurado: 1023 KB já não alerta */
    erros += Doutor_MonitorTexto(c, sizeof c, 1024u * 1024u - 1u, 100u * 1024u, 0, 0, 0, 0u, 1900u * 1024u);
    u32 h, p;
    Doutor_Folgas(&h, &p);
    erros += h == 0u || p == 0u;
    s_monitor = lig;
    s_monitor_limite = lim;
    snprintf(msg, (size_t)max, "\"%s\"; abaixo de 1 MB: \"%.2s...\"; com 512 KB, sem alerta; agora heap %u KB e pilha %u KB livres", a, b,
             (unsigned)(h / 1024u), (unsigned)(p / 1024u));
    return erros == 0;
}

int Doutor_Memoria(char *msg, int max)
{
    u32 fim = (u32)_end & 0x0FFFFFFFu, bss = (u32)(_end - _fbss), pilha = (u32)_stack_size, total = (u32)GetMemorySize();
    /* o heap vai do _end ao EndOfHeap (o _heap_size do linkfile: até a arena do nível, DT-105) */
    u32 heap_fim = (u32)EndOfHeap() & 0x0FFFFFFFu;
    u32 livre = heap_fim > fim ? heap_fim - fim : 0;
    /* o maior bloco que o malloc dá agora (busca binária de 64 KB em 64 KB), solto logo depois */
    u32 lo = 0, hi = livre / 65536u;
    while (lo < hi) {
        u32 meio = (lo + hi + 1) / 2;
        void *p = malloc((size_t)meio * 65536u);
        if (p) {
            free(p);
            lo = meio;
        } else hi = meio - 1;
    }
    u32 maior = lo * 64u;
    snprintf(msg, (size_t)max, "o programa vai ate 0x%07X (%u KB, o bss %u KB); a RAM tem %u MB; o heap tem %u KB (a pilha, %u KB, e a arena ficam fora); o maior bloco do malloc %u KB%s",
             (unsigned)fim, (unsigned)(fim / 1024u), (unsigned)(bss / 1024u), (unsigned)(total >> 20), (unsigned)(livre / 1024u), (unsigned)(pilha / 1024u),
             (unsigned)maior, maior < 4096u ? " (AVISO: menos de 4 MB para o heap: o video e o som podem faltar)" : "");
    return fim > 0x100000u && fim < total && maior >= 1024u;
}
