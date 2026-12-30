#include "telafx.h"

#include <gs_gp.h>
#include <gs_psm.h>
#include <gif_tags.h>
#include <dma.h>
#include <kernel.h>
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

static float s_grao, s_vinheta, s_brilho;
static float s_vinheta_raio = 0.55f; /* DT-485 */
static int s_corte, s_corte_n;
static int s_clarao, s_clarao_n, s_clarao_cor[4];
static u32 s_semente = 777u;
static int s_eco;                         /* G2: a força do eco em 128 avos (0 = desligado) */
static int s_eco_tela[2] = { -1, -1 };   /* as duas telas do quadro duplo */
static int s_grad_ganho[3] = { 128, 128, 128 }, s_grad_soma[3]; /* I3: a gradação de cor (128 = como é) */
/* HDR Falso + Tone Mapping + LUT 1D / CLUT CSM1 (256 entradas, zero malloc) */
static int   s_hdr_modo = TELAFX_TM_NENHUM;
static float s_hdr_exp = 1.0f;
static float s_hdr_contraste = 1.0f;
static float s_hdr_tint[3] = { 1.0f, 1.0f, 1.0f };
static float s_hdr_lift[3] = { 0.0f, 0.0f, 0.0f };
static u8    s_lut_rgb[3][256];
static u32   s_lut_clut[256] __attribute__((aligned(16)));
static int   s_lut_pronta = 0;

static float Preso(float v, float a, float b) { return v < a ? a : (v > b ? b : v); }

void TelaFx_Grao(float forca) { s_grao = Preso(forca, 0.0f, 1.0f); }
void TelaFx_Vinheta(float forca) { s_vinheta = Preso(forca, 0.0f, 1.0f); }
void TelaFx_VinhetaRaio(float raio) { s_vinheta_raio = Preso(raio, 0.2f, 1.0f); }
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

static float Tm_Reinhard(float x)
{
    if (x <= 0.0f) return 0.0f;
    return x / (1.0f + x);
}

static float Tm_Aces(float x)
{
    if (x <= 0.0f) return 0.0f;
    /* Aproximação filmic ACES (Narkowicz): barata e sem powf */
    float num = x * (2.51f * x + 0.03f);
    float den = x * (2.43f * x + 0.59f) + 0.14f;
    return Preso(num / den, 0.0f, 1.0f);
}

static void Hdr_ReconstruirLut(void)
{
    int i, c;
    int g_med[3] = { 0, 0, 0 }, s_med[3] = { 0, 0, 0 };
    for (i = 0; i < 256; i++) {
        float x = (float)i * (1.0f / 255.0f);
        u32 rgb[3];
        for (c = 0; c < 3; c++) {
            float v = x * s_hdr_exp * s_hdr_tint[c] + s_hdr_lift[c];
            if (v < 0.0f) v = 0.0f;
            if (s_hdr_modo == TELAFX_TM_REINHARD) v = Tm_Reinhard(v * 1.4f);
            else if (s_hdr_modo == TELAFX_TM_ACES) v = Tm_Aces(v);
            /* Curva S suave centrada em 0.5 (sem powf) */
            if (fabsf(s_hdr_contraste - 1.0f) > 0.001f) {
                float p = v - 0.5f;
                v = 0.5f + p * s_hdr_contraste;
            }
            v = Preso(v, 0.0f, 1.0f);
            u8 b = (u8)(v * 255.0f + 0.5f);
            s_lut_rgb[c][i] = b;
            rgb[c] = b;
        }
        /* Ordem CSM1 do PS2 GS (troca bits 3 e 4 para upload direto de paleta 8-bit) */
        int csm = (i & ~0x18) | ((i & 0x08) << 1) | ((i & 0x10) >> 1);
        s_lut_clut[csm] = rgb[0] | (rgb[1] << 8) | (rgb[2] << 16) | (0x80u << 24);
    }
    s_lut_pronta = 1;
    /* Projeta aproximação linear da LUT para o passe nativo do GS (sem swizzle PSMT8-sobre-PSMCT32) */
    for (c = 0; c < 3; c++) {
        int y0 = (int)s_lut_rgb[c][32];
        int y1 = (int)s_lut_rgb[c][200];
        int ganho = (y1 - y0) * 128 / (200 - 32);
        int soma = y0 - (32 * ganho) / 128;
        g_med[c] = Faixa(ganho, 0, 255);
        s_med[c] = Faixa(soma, 0, 64);
    }
    if (s_hdr_modo == TELAFX_TM_NENHUM && fabsf(s_hdr_exp - 1.0f) < 0.005f &&
        fabsf(s_hdr_contraste - 1.0f) < 0.005f &&
        fabsf(s_hdr_tint[0] - 1.0f) < 0.005f && fabsf(s_hdr_tint[1] - 1.0f) < 0.005f && fabsf(s_hdr_tint[2] - 1.0f) < 0.005f &&
        s_hdr_lift[0] == 0.0f && s_hdr_lift[1] == 0.0f && s_hdr_lift[2] == 0.0f) {
        TelaFx_GradacaoValores(128, 128, 128, 0, 0, 0);
    } else {
        TelaFx_GradacaoValores(g_med[0], g_med[1], g_med[2], s_med[0], s_med[1], s_med[2]);
    }
}

void TelaFx_HdrConfig(int modo_tm, float exposicao, float contraste)
{
    s_hdr_modo = Faixa(modo_tm, TELAFX_TM_NENHUM, TELAFX_TM_ACES);
    s_hdr_exp = Preso(exposicao, 0.25f, 4.0f);
    s_hdr_contraste = Preso(contraste, 0.5f, 2.0f);
    Hdr_ReconstruirLut();
}

void TelaFx_HdrAdaptar(float lum_cena, float velocidade)
{
    float lum = Preso(lum_cena, 0.08f, 1.5f);
    float vel = Preso(velocidade > 0.0f ? velocidade : 0.08f, 0.01f, 0.5f);
    float alvo_exp = Preso(0.45f / lum, 0.45f, 2.2f);
    s_hdr_exp += (alvo_exp - s_hdr_exp) * vel;
    Hdr_ReconstruirLut();
}

int TelaFx_HdrPreset(const char *nome)
{
    if (!nome || !nome[0] || strcmp(nome, "nenhuma") == 0) {
        s_hdr_tint[0] = s_hdr_tint[1] = s_hdr_tint[2] = 1.0f;
        s_hdr_lift[0] = s_hdr_lift[1] = s_hdr_lift[2] = 0.0f;
        TelaFx_HdrConfig(TELAFX_TM_NENHUM, 1.0f, 1.0f);
    } else if (strcmp(nome, "cinema_quente") == 0) {
        s_hdr_tint[0] = 1.12f; s_hdr_tint[1] = 1.01f; s_hdr_tint[2] = 0.86f;
        s_hdr_lift[0] = 0.02f; s_hdr_lift[1] = 0.01f; s_hdr_lift[2] = 0.0f;
        TelaFx_HdrConfig(TELAFX_TM_ACES, 1.05f, 1.18f);
    } else if (strcmp(nome, "cinema_frio") == 0) {
        s_hdr_tint[0] = 0.88f; s_hdr_tint[1] = 0.99f; s_hdr_tint[2] = 1.16f;
        s_hdr_lift[0] = 0.0f;  s_hdr_lift[1] = 0.01f; s_hdr_lift[2] = 0.03f;
        TelaFx_HdrConfig(TELAFX_TM_ACES, 1.02f, 1.15f);
    } else if (strcmp(nome, "noir") == 0) {
        s_hdr_tint[0] = 0.95f; s_hdr_tint[1] = 0.96f; s_hdr_tint[2] = 1.02f;
        s_hdr_lift[0] = 0.0f;  s_hdr_lift[1] = 0.0f;  s_hdr_lift[2] = 0.0f;
        TelaFx_HdrConfig(TELAFX_TM_ACES, 0.92f, 1.38f);
    } else if (strcmp(nome, "cyber") == 0) {
        s_hdr_tint[0] = 1.10f; s_hdr_tint[1] = 0.92f; s_hdr_tint[2] = 1.22f;
        s_hdr_lift[0] = 0.01f; s_hdr_lift[1] = 0.0f;  s_hdr_lift[2] = 0.04f;
        TelaFx_HdrConfig(TELAFX_TM_REINHARD, 1.15f, 1.22f);
    } else {
        return TelaFx_Gradacao(nome);
    }
    return 1;
}

void TelaFx_HdrEstado(int *modo_tm, float *exposicao, float *contraste)
{
    if (modo_tm) *modo_tm = s_hdr_modo;
    if (exposicao) *exposicao = s_hdr_exp;
    if (contraste) *contraste = s_hdr_contraste;
}

const u32 *TelaFx_LutClut(void)
{
    if (!s_lut_pronta) Hdr_ReconstruirLut();
    return s_lut_clut;
}

void TelaFx_LutAmostra(int entrada, int *r, int *g, int *b)
{
    if (!s_lut_pronta) Hdr_ReconstruirLut();
    int i = Faixa(entrada, 0, 255);
    if (r) *r = s_lut_rgb[0][i];
    if (g) *g = s_lut_rgb[1][i];
    if (b) *b = s_lut_rgb[2][i];
}

int TelaFx_TesteHdrLut(char *msg, int max)
{
    int gg[3] = { s_grad_ganho[0], s_grad_ganho[1], s_grad_ganho[2] };
    int gs[3] = { s_grad_soma[0], s_grad_soma[1], s_grad_soma[2] };
    int m_ant = s_hdr_modo;
    float e_ant = s_hdr_exp, c_ant = s_hdr_contraste;
    float t_ant[3] = { s_hdr_tint[0], s_hdr_tint[1], s_hdr_tint[2] };
    float l_ant[3] = { s_hdr_lift[0], s_hdr_lift[1], s_hdr_lift[2] };

    float rh = Tm_Reinhard(1.0f), ac0 = Tm_Aces(0.0f), ac1 = Tm_Aces(1.0f);
    /* Curva S de contraste */
    s_hdr_tint[0] = s_hdr_tint[1] = s_hdr_tint[2] = 1.0f;
    s_hdr_lift[0] = s_hdr_lift[1] = s_hdr_lift[2] = 0.0f;
    TelaFx_HdrConfig(TELAFX_TM_NENHUM, 1.0f, 1.4f);
    int r40 = 0, g40 = 0, b40 = 0, r215 = 0, g215 = 0, b215 = 0;
    TelaFx_LutAmostra(40, &r40, &g40, &b40);
    TelaFx_LutAmostra(215, &r215, &g215, &b215);

    /* Adaptação de exposição (escuro -> sol) */
    TelaFx_HdrConfig(TELAFX_TM_ACES, 1.0f, 1.0f);
    TelaFx_HdrAdaptar(0.15f, 0.25f);
    float exp_escuro = s_hdr_exp;
    TelaFx_HdrConfig(TELAFX_TM_ACES, 1.0f, 1.0f);
    TelaFx_HdrAdaptar(0.95f, 0.25f);
    float exp_sol = s_hdr_exp;

    /* Presets e CLUT CSM1 */
    int pr_ok = TelaFx_HdrPreset("cinema_quente") && TelaFx_HdrPreset("cinema_frio") &&
                TelaFx_HdrPreset("noir") && TelaFx_HdrPreset("cyber") && !TelaFx_HdrPreset("invalido_xyz");
    const u32 *clut = TelaFx_LutClut();
    int alpha_ok = ((clut[0] >> 24) == 0x80u) && ((clut[128] >> 24) == 0x80u) && ((clut[255] >> 24) == 0x80u);

    /* Restaura estado anterior */
    s_hdr_modo = m_ant; s_hdr_exp = e_ant; s_hdr_contraste = c_ant;
    s_hdr_tint[0] = t_ant[0]; s_hdr_tint[1] = t_ant[1]; s_hdr_tint[2] = t_ant[2];
    s_hdr_lift[0] = l_ant[0]; s_hdr_lift[1] = l_ant[1]; s_hdr_lift[2] = l_ant[2];
    Hdr_ReconstruirLut();
    TelaFx_GradacaoValores(gg[0], gg[1], gg[2], gs[0], gs[1], gs[2]);

    int ok = fabsf(rh - 0.5f) < 0.02f && ac0 < 0.02f && ac1 > 0.70f && ac1 < 0.90f &&
             r40 < 40 && r215 > 215 && exp_escuro > 1.05f && exp_sol < 0.92f &&
             pr_ok && alpha_ok;
    snprintf(msg, (size_t)max,
             "reinhard=%.2f aces=%.2f scurve=(%d,%d) exp=(escuro=%.2f,sol=%.2f) presets=%s clut_csm1=%s",
             (double)rh, (double)ac1, r40, r215, (double)exp_escuro, (double)exp_sol,
             pr_ok ? "OK" : "ERRO", alpha_ok ? "OK" : "ERRO");
    return ok;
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
    /* a vinheta (DT-485, 29/11): um anel de triângulos com o alfa por vértice (Gouraud), transparente na elipse do raio e
     * preto na elipse de fora (1,45 da meia tela: passa dos cantos); o GS degrada no meio e o recorte tira o que sai da
     * tela. O centro fica limpo e o escuro cresce devagar até os cantos (antes: 6 faixas duras de cada borda). */
    if (s_vinheta > 0.0f) {
        static float cs[TELAFX_VINHETA + 1][2];
        if (cs[0][0] == 0.0f)
            for (int i = 0; i <= TELAFX_VINHETA; i++) {
                float ang = 6.2831853f * (float)i / (float)TELAFX_VINHETA;
                cs[i][0] = cosf(ang);
                cs[i][1] = sinf(ang);
            }
        float mx = 0.5f * (float)w, my = 0.5f * (float)h, fora = 1.45f;
        u32 a = (u32)(s_vinheta * 128.0f);
        R(GS_SET_ALPHA(0, 1, 0, 1, 0), GS_REG_ALPHA_1); /* o brilho > 0 deixa a soma ligada */
        R(GS_SET_PRIM(GS_PRIM_TRIANGLE_STRIP, 1, 0, 0, 1, 0, 0, 0, 0), GS_REG_PRIM);
        for (int i = 0; i <= TELAFX_VINHETA; i++) {
            R(GS_SET_RGBAQ(0, 0, 0, 0, 0x3F800000), GS_REG_RGBAQ);
            R(GS_SET_XYZ((u32)((2048.0f + cs[i][0] * mx * s_vinheta_raio) * 16.0f), (u32)((2048.0f + cs[i][1] * my * s_vinheta_raio) * 16.0f), 0), GS_REG_XYZ2);
            R(GS_SET_RGBAQ(0, 0, 0, a, 0x3F800000), GS_REG_RGBAQ);
            R(GS_SET_XYZ((u32)((2048.0f + cs[i][0] * mx * fora) * 16.0f), (u32)((2048.0f + cs[i][1] * my * fora) * 16.0f), 0), GS_REG_XYZ2);
        }
        R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 1, 0, 0, 0, 0), GS_REG_PRIM);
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

/* VINHETATELA (DT-485): a faixa branca com a vinheta 1,0 e o raio 0,55, lida do centro à borda em 9 pontos */
int TelaFx_TesteVinheta(const framebuffer_t *tela, const zbuffer_t *z, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int),
                        char *msg, int max)
{
    int w = (int)tela->width;
    u32 *lido = (u32 *)memalign(64, (size_t)w * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria");
        return 0;
    }
    float g = s_grao, v = s_vinheta, b = s_brilho, r = s_vinheta_raio;
    int c = s_corte, cl = s_clarao, e = s_eco, gg[3] = { s_grad_ganho[0], s_grad_ganho[1], s_grad_ganho[2] },
        gs[3] = { s_grad_soma[0], s_grad_soma[1], s_grad_soma[2] };
    s_grao = s_brilho = 0.0f;
    s_corte = s_clarao = s_eco = 0;
    TelaFx_GradacaoValores(128, 128, 128, 0, 0, 0);
    s_vinheta = 1.0f;
    s_vinheta_raio = 0.55f;
    qword_t *q = Pintar(s_pac_teste, (int)tela->address, tela, 255, 255, 255);
    q = TelaFx_Desenhar(q, tela, z);
    int ok_gs = Mandar(s_pac_teste, q);
    ler(tela, lido, 0, 128, w, 1);
    int p[9];
    for (int i = 0; i < 9; i++) p[i] = (int)(lido[w / 2 - (w / 2 - 2) * i / 8] & 0xFF);
    free(lido);
    s_grao = g;
    s_vinheta = v;
    s_brilho = b;
    s_vinheta_raio = r;
    s_corte = c;
    s_clarao = cl;
    s_eco = e;
    TelaFx_GradacaoValores(gg[0], gg[1], gg[2], gs[0], gs[1], gs[2]);
    /* o centro limpo, a borda escura sem chegar ao preto e a descida sem degrau (cada passo é 1/8 da meia tela) */
    int f = tela->psm == GS_PSM_32 ? 3 : 13, desce = 1, degrau = 0;
    for (int i = 1; i < 9; i++) {
        if (p[i] > p[i - 1] + f) desce = 0;
        if (p[i - 1] - p[i] > degrau) degrau = p[i - 1] - p[i];
    }
    int ok = ok_gs && p[0] >= 255 - f && p[8] >= 30 && p[8] <= 170 && desce && degrau <= 60;
    snprintf(msg, (size_t)max, "branco com a vinheta 1,0, do centro a borda: %d %d %d %d %d %d %d %d %d (centro >= %d, borda de 30 a 170, sem subir, maior degrau %d de 60)%s",
             p[0], p[1], p[2], p[3], p[4], p[5], p[6], p[7], p[8], 255 - f, degrau, ok_gs ? "" : " (o GS nao terminou)");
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
