#include "telafx.h"

#include <gs_gp.h>
#include <gs_psm.h>
#include <gif_tags.h>
#include <dma.h>
#include <kernel.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

static float s_grao, s_vinheta, s_brilho;
static int s_corte, s_corte_n;
static int s_clarao, s_clarao_n, s_clarao_cor[4];
static u32 s_semente = 777u;
static int s_eco;                         /* G2: a força do eco em 128 avos (0 = desligado) */
static int s_eco_tela[2] = { -1, -1 };   /* as duas telas do quadro duplo */
static int s_grad_ganho[3] = { 128, 128, 128 }, s_grad_soma[3]; /* I3: a gradação de cor (128 = como é) */

static float Preso(float v, float a, float b) { return v < a ? a : (v > b ? b : v); }

void TelaFx_Grao(float forca) { s_grao = Preso(forca, 0.0f, 1.0f); }
void TelaFx_Vinheta(float forca) { s_vinheta = Preso(forca, 0.0f, 1.0f); }
void TelaFx_Brilho(float brilho) { s_brilho = Preso(brilho, -1.0f, 1.0f); }
float TelaFx_BrilhoAtual(void) { return s_brilho; }
void TelaFx_Eco(float forca) { s_eco = (int)(Preso(forca, 0.0f, 0.5f) * 128.0f + 0.5f); }
float TelaFx_EcoAtual(void) { return (float)s_eco / 128.0f; }
static int Faixa(int v, int a, int b) { return v < a ? a : (v > b ? b : v); }

void TelaFx_GradacaoValores(int gr, int gg, int gb, int sr, int sg, int sb)
{
    s_grad_ganho[0] = Faixa(gr, 0, 255);
    s_grad_ganho[1] = Faixa(gg, 0, 255);
    s_grad_ganho[2] = Faixa(gb, 0, 255);
    s_grad_soma[0] = Faixa(sr, 0, 64);
    s_grad_soma[1] = Faixa(sg, 0, 64);
    s_grad_soma[2] = Faixa(sb, 0, 64);
}

/* os presets (escolha de estilo, não valor de hardware): o hospital esverdeado e frio; o frio azulado; o sépia aproximado
 * (quente e sem o azul: a reta por canal não mistura os canais, então não é o sépia de verdade) */
int TelaFx_Gradacao(const char *nome)
{
    if (!nome || !nome[0] || strcmp(nome, "nenhuma") == 0) TelaFx_GradacaoValores(128, 128, 128, 0, 0, 0);
    else if (strcmp(nome, "hospital") == 0) TelaFx_GradacaoValores(104, 136, 112, 0, 8, 2);
    else if (strcmp(nome, "frio") == 0) TelaFx_GradacaoValores(100, 118, 150, 0, 2, 8);
    else if (strcmp(nome, "sepia") == 0) TelaFx_GradacaoValores(150, 124, 82, 10, 4, 0);
    else return 0;
    return 1;
}

void TelaFx_EcoTelas(int tela0, int tela1)
{
    s_eco_tela[0] = tela0;
    s_eco_tela[1] = tela1;
}

static int Log2Acima(int v)
{
    int n = 0;
    while ((1 << n) < v) n++;
    return n;
}

void TelaFx_Corte(int quadros)
{
    s_corte = quadros > 0 ? quadros : 0;
    s_corte_n = s_corte;
}

void TelaFx_Clarao(int r, int g, int b, int alfa, int quadros)
{
    s_clarao_cor[0] = r < 0 ? 0 : (r > 255 ? 255 : r);
    s_clarao_cor[1] = g < 0 ? 0 : (g > 255 ? 255 : g);
    s_clarao_cor[2] = b < 0 ? 0 : (b > 255 ? 255 : b);
    s_clarao_cor[3] = alfa < 0 ? 0 : (alfa > 128 ? 128 : alfa);
    s_clarao = quadros > 0 ? quadros : 0;
    s_clarao_n = s_clarao;
}

void TelaFx_Quadro(void)
{
    if (s_corte > 0) s_corte--;
    if (s_clarao > 0) s_clarao--;
    s_semente = s_semente * 1664525u + 1013904223u; /* o grão muda a cada quadro */
}

static qword_t *AD(qword_t *q, u64 valor, u64 reg)
{
    q->dw[0] = valor;
    q->dw[1] = reg;
    return q + 1;
}

qword_t *TelaFx_Desenhar(qword_t *q, const framebuffer_t *tela, const zbuffer_t *z)
{
    int corte_a = s_corte_n > 0 ? 128 * s_corte / s_corte_n : 0;
    int clarao_a = s_clarao_n > 0 ? s_clarao_cor[3] * s_clarao / s_clarao_n : 0;
    int eco_de = -1; /* a outra tela: a do quadro anterior (o GS desenha o pacote em ordem, então ela já está pronta) */
    if (s_eco > 0 && s_eco_tela[0] >= 0 && s_eco_tela[1] >= 0) {
        if ((int)tela->address == s_eco_tela[0]) eco_de = s_eco_tela[1];
        else if ((int)tela->address == s_eco_tela[1]) eco_de = s_eco_tela[0];
    }
    int grad = s_grad_ganho[0] != 128 || s_grad_ganho[1] != 128 || s_grad_ganho[2] != 128 || s_grad_soma[0] || s_grad_soma[1] || s_grad_soma[2];
    if (s_grao <= 0.0f && s_vinheta <= 0.0f && s_brilho == 0.0f && corte_a == 0 && clarao_a == 0 && eco_de < 0 && !grad) return q;
    int w = (int)tela->width, h = (int)tela->height, ox = 2048 - w / 2, oy = 2048 - h / 2;
    qword_t *tag = q++;
    int n = 0;
#define R(v, r) (q = AD(q, (v), (r)), n++)
#define RET(x0, y0, x1, y1)                                                                                                        \
    (R(GS_SET_XYZ((u32)(ox + (x0)) << 4, (u32)(oy + (y0)) << 4, 0), GS_REG_XYZ2), R(GS_SET_XYZ((u32)(ox + (x1)) << 4, (u32)(oy + (y1)) << 4, 0), GS_REG_XYZ2))
    R(GS_SET_ZBUF(z->address >> 11, z->zsm, 1), GS_REG_ZBUF_1);         /* não grava o Z */
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1);               /* passa sempre */
    if (eco_de >= 0) {
        /* o eco: a tela anterior inteira como textura (sem filtro: pixel a pixel), Cs * FIX + Cd * (1 - FIX) */
        R(0, GS_REG_TEXFLUSH);
        R(GS_SET_TEX0((u32)eco_de >> 6, (u32)w >> 6, tela->psm, Log2Acima(w), Log2Acima(h), 0, 1, 0, 0, 0, 0, 0), GS_REG_TEX0_1);
        R(GS_SET_TEX1(0, 0, 0, 0, 0, 0, 0), GS_REG_TEX1_1);
        R(GS_SET_ALPHA(0, 1, 2, 1, s_eco), GS_REG_ALPHA_1);
        R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 1, 0, 1, 0, 1, 0, 0), GS_REG_PRIM);
        R(GS_SET_UV(0, 0), GS_REG_UV);
        R(GS_SET_XYZ((u32)ox << 4, (u32)oy << 4, 0), GS_REG_XYZ2);
        R(GS_SET_UV((u32)w << 4, (u32)h << 4), GS_REG_UV);
        R(GS_SET_XYZ((u32)(ox + w) << 4, (u32)(oy + h) << 4, 0), GS_REG_XYZ2);
    }
    R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 1, 0, 0, 0, 0), GS_REG_PRIM); /* sem textura, com mistura */
    if (grad) {
        /* a gradação: cada canal com o ganho dele (o FBMSK deixa só aquele canal mudar; Cd x FIX / 128), depois a soma
         * nos 3 canais (Cs + Cd; o alfa fica) */
        static const u32 so_canal[3] = { 0xFFFFFF00u, 0xFFFF00FFu, 0xFF00FFFFu };
        for (int c = 0; c < 3; c++) {
            if (s_grad_ganho[c] == 128) continue;
            R(GS_SET_FRAME(tela->address >> 11, (u32)w >> 6, tela->psm, so_canal[c]), GS_REG_FRAME_1);
            R(GS_SET_ALPHA(1, 2, 2, 2, (u32)s_grad_ganho[c]), GS_REG_ALPHA_1);
            RET(0, 0, w, h);
        }
        if (s_grad_soma[0] || s_grad_soma[1] || s_grad_soma[2]) {
            R(GS_SET_FRAME(tela->address >> 11, (u32)w >> 6, tela->psm, 0xFF000000u), GS_REG_FRAME_1);
            R(GS_SET_ALPHA(0, 2, 2, 1, 128), GS_REG_ALPHA_1);
            R(GS_SET_RGBAQ((u32)s_grad_soma[0], (u32)s_grad_soma[1], (u32)s_grad_soma[2], 0x80, 0x3F800000), GS_REG_RGBAQ);
            RET(0, 0, w, h);
        }
        R(GS_SET_FRAME(tela->address >> 11, (u32)w >> 6, tela->psm, tela->mask), GS_REG_FRAME_1);
    }
    R(GS_SET_ALPHA(0, 1, 0, 1, 0), GS_REG_ALPHA_1);                      /* (Cs - Cd) * As + Cd */
    /* o brilho: mais claro somando cinza ((Cs - 0) * As + Cd); mais escuro, preto por cima */
    if (s_brilho > 0.0f) {
        R(GS_SET_ALPHA(0, 2, 0, 1, 0), GS_REG_ALPHA_1);
        R(GS_SET_RGBAQ(255, 255, 255, (u32)(s_brilho * 48.0f), 0x3F800000), GS_REG_RGBAQ);
        RET(0, 0, w, h);
        R(GS_SET_ALPHA(0, 1, 0, 1, 0), GS_REG_ALPHA_1);
    } else if (s_brilho < 0.0f) {
        R(GS_SET_RGBAQ(0, 0, 0, (u32)(-s_brilho * 80.0f), 0x3F800000), GS_REG_RGBAQ);
        RET(0, 0, w, h);
    }
    /* a vinheta: faixas de cada borda, mais escuras por fora */
    if (s_vinheta > 0.0f) {
        int passo_x = w / 16, passo_y = h / 16;
        for (int k = 0; k < TELAFX_VINHETA; k++) {
            u32 a = (u32)(s_vinheta * 22.0f * (float)(TELAFX_VINHETA - k) / (float)TELAFX_VINHETA);
            R(GS_SET_RGBAQ(0, 0, 0, a, 0x3F800000), GS_REG_RGBAQ);
            int dx = passo_x * (k + 1), dy = passo_y * (k + 1);
            RET(0, 0, w, dy / 2 + passo_y / 2);          /* em cima */
            RET(0, h - dy / 2 - passo_y / 2, w, h);      /* embaixo */
            RET(0, 0, dx / 2 + passo_x / 2, h);          /* à esquerda */
            RET(w - dx / 2 - passo_x / 2, 0, w, h);      /* à direita */
        }
    }
    /* o grão: pontos de 2x2, metade claros e metade escuros, sorteados pela semente do quadro. P13 (14/11/2026): a troca
     * por um quad de tela inteira com uma textura de ruído não entra: são TELAFX_GRAOS (96) pontos, ~384 pixels e ~290
     * qwords por quadro; o quad pinta os 286.720 pixels da tela (640x448) e ocupa 16 KB de VRAM (64x64 em 32 bits), mais
     * caro no GS. A premissa da auditoria (milhares de sprites) não vale para este grão. */
    if (s_grao > 0.0f) {
        u32 sm = s_semente;
        u32 a = (u32)(s_grao * 48.0f);
        for (int i = 0; i < TELAFX_GRAOS; i++) {
            sm = sm * 1103515245u + 12345u;
            int x = (int)((sm >> 8) % (u32)(w - 2)), y = (int)((sm >> 20) % (u32)(h - 2));
            u32 c = (i & 1) ? 230 : 10;
            R(GS_SET_RGBAQ(c, c, c, a, 0x3F800000), GS_REG_RGBAQ);
            RET(x, y, x + 2, y + 2);
        }
    }
    if (clarao_a > 0) {
        R(GS_SET_RGBAQ((u32)s_clarao_cor[0], (u32)s_clarao_cor[1], (u32)s_clarao_cor[2], (u32)clarao_a, 0x3F800000), GS_REG_RGBAQ);
        RET(0, 0, w, h);
    }
    if (corte_a > 0) {
        R(GS_SET_RGBAQ(0, 0, 0, (u32)corte_a, 0x3F800000), GS_REG_RGBAQ);
        RET(0, 0, w, h);
    }
    R(GS_SET_ZBUF(z->address >> 11, z->zsm, z->mask), GS_REG_ZBUF_1);
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, z->method), GS_REG_TEST_1);
#undef RET
#undef R
    tag->dw[0] = GIF_SET_TAG(n, 1, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    return q;
}

/* o pacote dos autotestes (o TELAFXTEST, o ECOTELA e o GRADACAOTELA dividem um só): a ISO do Farol vai para o Play!
 * com a memória no limite e cada cópia static a mais derruba o TEXGS e o texto (docs/notas_de_campo/ps2-play-texgs.md) */
static qword_t s_pac_teste[TELAFX_QWORDS + 64] __attribute__((aligned(64)));

/* pinta um retângulo de cor chapada numa tela (o FRAME apontado para ela) */
static qword_t *Pintar(qword_t *q, int endereco, const framebuffer_t *tela, int r, int g, int b)
{
    int w = (int)tela->width, h = (int)tela->height, ox = 2048 - w / 2, oy = 2048 - h / 2;
    qword_t *tag = q++;
    int n = 0;
#define R(v, rg) (q = AD(q, (v), (rg)), n++)
    R(GS_SET_FRAME((u32)endereco >> 11, (u32)w >> 6, tela->psm, 0), GS_REG_FRAME_1);
    R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 0, 0, 0, 0, 0), GS_REG_PRIM);
    R(GS_SET_RGBAQ((u32)r, (u32)g, (u32)b, 0x80, 0x3F800000), GS_REG_RGBAQ);
    R(GS_SET_XYZ((u32)ox << 4, (u32)(oy + 96) << 4, 0), GS_REG_XYZ2);
    R(GS_SET_XYZ((u32)(ox + w) << 4, (u32)(oy + 160) << 4, 0), GS_REG_XYZ2);
#undef R
    tag->dw[0] = GIF_SET_TAG(n, 0, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    return q;
}

static int Mandar(qword_t *pac, qword_t *q)
{
    q->dw[0] = GIF_SET_TAG(1, 1, 0, 0, GIF_FLG_PACKED, 1);
    q->dw[1] = GIF_REG_AD;
    q++;
    q = AD(q, 1, GS_REG_FINISH);
    *(volatile u64 *)0x12001000 = 2;
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    dma_wait_fast();
    int voltas = 0;
    while (!(*(volatile u64 *)0x12001000 & 2) && ++voltas < 20000000)
        ;
    *(volatile u64 *)0x12001000 = 2;
    return voltas < 20000000;
}

int TelaFx_TesteEco(const framebuffer_t *tela, const zbuffer_t *z, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int),
                    char *msg, int max)
{
    if (s_eco_tela[0] < 0 || s_eco_tela[1] < 0) {
        snprintf(msg, (size_t)max, "as duas telas do eco nao foram dadas (TelaFx_EcoTelas)");
        return 0;
    }
    int atual = (int)tela->address, antes = atual == s_eco_tela[0] ? s_eco_tela[1] : s_eco_tela[0];
    int w = (int)tela->width;
    qword_t *pac = s_pac_teste;
    u32 *lido = (u32 *)memalign(64, (size_t)w * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria");
        return 0;
    }
    /* guarda os efeitos do jogo e deixa só o eco */
    float g = s_grao, v = s_vinheta, b = s_brilho;
    int c = s_corte, cl = s_clarao, e = s_eco;
    s_grao = s_vinheta = s_brilho = 0.0f;
    s_corte = s_clarao = 0;
    int cor[2][3], ok_gs = 1;
    for (int k = 0; k < 2; k++) {
        /* k = 0: o eco desligado (nada muda); k = 1: o eco de 0,25 */
        s_eco = k == 0 ? 0 : 32;
        qword_t *q = Pintar(pac, antes, tela, 255, 0, 0);
        q = Pintar(q, atual, tela, 0, 0, 255);
        q = TelaFx_Desenhar(q, tela, z);
        ok_gs &= Mandar(pac, q);
        ler(tela, lido, 0, 128, w, 1);
        u32 p = lido[w / 2];
        cor[k][0] = (int)(p & 0xFF);
        cor[k][1] = (int)((p >> 8) & 0xFF);
        cor[k][2] = (int)((p >> 16) & 0xFF);
    }
    free(lido);
    s_grao = g;
    s_vinheta = v;
    s_brilho = b;
    s_corte = c;
    s_clarao = cl;
    s_eco = e;
    /* o FRAME volta para a tela atual (o Pintar o deixou nela) */
    int ok = ok_gs && cor[0][0] <= 8 && cor[0][2] >= 240 && cor[1][0] >= 52 && cor[1][0] <= 76 && cor[1][2] >= 180 && cor[1][2] <= 204 &&
             cor[1][1] <= 8;
    snprintf(msg, (size_t)max, "tela anterior vermelha, atual azul: sem eco (%d,%d,%d), eco 0,25 (%d,%d,%d), esperado (64,0,191)%s",
             cor[0][0], cor[0][1], cor[0][2], cor[1][0], cor[1][1], cor[1][2], ok_gs ? "" : " (o GS nao terminou)");
    return ok;
}

int TelaFx_TesteGradacao(const framebuffer_t *tela, const zbuffer_t *z, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int),
                         char *msg, int max)
{
    int w = (int)tela->width;
    qword_t *pac = s_pac_teste;
    u32 *lido = (u32 *)memalign(64, (size_t)w * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria");
        return 0;
    }
    /* guarda os efeitos do jogo e deixa só a gradação */
    float g = s_grao, v = s_vinheta, b = s_brilho;
    int c = s_corte, cl = s_clarao, e = s_eco, gg[3] = { s_grad_ganho[0], s_grad_ganho[1], s_grad_ganho[2] },
        gs[3] = { s_grad_soma[0], s_grad_soma[1], s_grad_soma[2] };
    s_grao = s_vinheta = s_brilho = 0.0f;
    s_corte = s_clarao = s_eco = 0;
    int cor[2][3], ok_gs = 1;
    for (int k = 0; k < 2; k++) {
        if (k == 0) TelaFx_GradacaoValores(64, 128, 192, 0, 20, 0);
        else TelaFx_Gradacao("hospital");
        qword_t *q = Pintar(pac, (int)tela->address, tela, 100, 100, 100);
        q = TelaFx_Desenhar(q, tela, z);
        ok_gs &= Mandar(pac, q);
        ler(tela, lido, 0, 128, w, 1);
        u32 p = lido[w / 2];
        cor[k][0] = (int)(p & 0xFF);
        cor[k][1] = (int)((p >> 8) & 0xFF);
        cor[k][2] = (int)((p >> 16) & 0xFF);
    }
    free(lido);
    s_grao = g;
    s_vinheta = v;
    s_brilho = b;
    s_corte = c;
    s_clarao = cl;
    s_eco = e;
    TelaFx_GradacaoValores(gg[0], gg[1], gg[2], gs[0], gs[1], gs[2]);
    int nomes = TelaFx_Gradacao("frio") && TelaFx_Gradacao("sepia") && !TelaFx_Gradacao("nao_existe");
    TelaFx_GradacaoValores(gg[0], gg[1], gg[2], gs[0], gs[1], gs[2]);
    /* a tela de 16 bits guarda 5 bits por canal e tem o pontilhado (-4 a +3 antes do corte), em cada passada */
    int f = tela->psm == GS_PSM_32 ? 3 : 13;
    int perto = cor[0][0] >= 50 - f && cor[0][0] <= 50 + f && cor[0][1] >= 120 - f && cor[0][1] <= 120 + f && cor[0][2] >= 150 - f &&
                cor[0][2] <= 150 + f;
    int hospital = cor[1][1] > cor[1][0] && cor[1][1] > cor[1][2];
    int ok = ok_gs && perto && hospital && nomes;
    snprintf(msg, (size_t)max, "cinza 100 com ganhos 64/128/192 e somas 0/20/0: (%d,%d,%d), esperado (50,120,150); hospital (%d,%d,%d) com o verde acima%s%s",
             cor[0][0], cor[0][1], cor[0][2], cor[1][0], cor[1][1], cor[1][2], nomes ? "" : "; os nomes dos presets falharam",
             ok_gs ? "" : " (o GS nao terminou)");
    return ok;
}

int TelaFx_Teste(char *msg, int max)
{
    qword_t *pac = s_pac_teste;
    framebuffer_t tela = { 0 };
    zbuffer_t z = { 0 };
    tela.width = 640;
    tela.height = 448;
    z.method = 2;
    int ok = 1;
    const char *falhou = "";
    /* desligado: nada no pacote */
    TelaFx_Grao(0.0f);
    TelaFx_Vinheta(0.0f);
    TelaFx_Brilho(0.0f);
    TelaFx_Corte(0);
    TelaFx_Clarao(0, 0, 0, 0, 0);
    if (TelaFx_Desenhar(pac, &tela, &z) != pac) ok = 0, falhou = "desligado desenhou";
    /* o corte de 10 quadros: some depois do 10º passo */
    TelaFx_Corte(10);
    int some = -1;
    for (int k = 1; k <= 12; k++) {
        TelaFx_Quadro();
        if (some < 0 && TelaFx_Desenhar(pac, &tela, &z) == pac) some = k;
    }
    if (ok && some != 10) ok = 0, falhou = "corte";
    /* o clarão de 6 quadros */
    TelaFx_Clarao(200, 0, 0, 100, 6);
    some = -1;
    for (int k = 1; k <= 8; k++) {
        TelaFx_Quadro();
        if (some < 0 && TelaFx_Desenhar(pac, &tela, &z) == pac) some = k;
    }
    if (ok && some != 6) ok = 0, falhou = "clarao";
    /* o grão: a mesma semente dá o mesmo pacote; o quadro seguinte muda */
    TelaFx_Grao(1.0f);
    u32 sem = s_semente;
    qword_t *fim1 = TelaFx_Desenhar(pac, &tela, &z);
    u64 a1 = pac[6].dw[0]; /* o XYZ do 1º ponto */
    s_semente = sem;
    TelaFx_Desenhar(pac, &tela, &z);
    if (ok && pac[6].dw[0] != a1) ok = 0, falhou = "grao diferente com a mesma semente";
    TelaFx_Quadro();
    TelaFx_Desenhar(pac, &tela, &z);
    if (ok && pac[6].dw[0] == a1) ok = 0, falhou = "grao parado";
    /* o brilho preso */
    TelaFx_Brilho(3.0f);
    if (ok && TelaFx_BrilhoAtual() != 1.0f) ok = 0, falhou = "brilho";
    /* tudo ligado cabe */
    TelaFx_Vinheta(1.0f);
    int eco0 = s_eco_tela[0], eco1 = s_eco_tela[1];
    tela.address = 0;
    TelaFx_EcoTelas(0, 2240); /* duas telas de faz de conta (só o pacote é medido aqui) */
    TelaFx_Eco(0.35f);
    TelaFx_Corte(5);
    TelaFx_Clarao(255, 255, 255, 128, 5);
    qword_t *fim = TelaFx_Desenhar(pac, &tela, &z);
    int usados = (int)(fim - pac);
    if (ok && usados > TELAFX_QWORDS) ok = 0, falhou = "passou do TELAFX_QWORDS";
    TelaFx_Eco(9.0f);
    if (ok && TelaFx_EcoAtual() != 0.5f) ok = 0, falhou = "eco nao preso em 0,5";
    TelaFx_Eco(0.0f);
    TelaFx_EcoTelas(eco0, eco1);
    if (msg) snprintf(msg, (size_t)max, "corte e clarao somem no quadro certo, grao %d qwords, tudo ligado %d de %d qwords%s%s", (int)(fim1 - pac),
                      usados, TELAFX_QWORDS, ok ? "" : " falhou: ", falhou);
    TelaFx_Grao(0.0f);
    TelaFx_Vinheta(0.0f);
    TelaFx_Brilho(0.0f);
    TelaFx_Corte(0);
    TelaFx_Clarao(0, 0, 0, 0, 0);
    return ok;
}
