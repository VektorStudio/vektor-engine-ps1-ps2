#include "hudvida.h"

#include <math.h>
#include <stdio.h>

static void Cor(float vida, int *r, int *g, int *b)
{
    if (vida < 0.25f) {
        *r = 220;
        *g = 40;
        *b = 30;
    } else if (vida < 0.6f) {
        *r = 220;
        *g = 190;
        *b = 40;
    } else {
        *r = 60;
        *g = 200;
        *b = 80;
    }
}

static int Por(HudRet *out, int n, int max, int x, int y, int l, int a, int r, int g, int b, int alfa)
{
    if (n >= max || l <= 0 || a <= 0) return n;
    out[n].x = x;
    out[n].y = y;
    out[n].l = l;
    out[n].a = a;
    out[n].r = r;
    out[n].g = g;
    out[n].b = b;
    out[n].alfa = alfa;
    return n + 1;
}

/* a forma do batimento num ciclo (0..1): a linha reta, o pico para cima, o vale e a onda pequena; -1..1 */
static float Batimento(float f)
{
    if (f < 0.40f) return 0.0f;
    if (f < 0.45f) return (f - 0.40f) / 0.05f;          /* sobe */
    if (f < 0.50f) return 1.0f - (f - 0.45f) / 0.05f * 1.6f; /* desce além do zero */
    if (f < 0.55f) return -0.6f + (f - 0.50f) / 0.05f * 0.6f;
    if (f < 0.75f) return 0.25f * sinf((f - 0.55f) / 0.20f * 3.14159265f); /* a onda pequena */
    return 0.0f;
}

int HudVida_Montar(int estilo, float vida, float tempo, int x, int y, int l, int a, HudRet *out, int max)
{
    if (!out || max <= 0 || l < 4 || a < 4) return 0;
    if (vida < 0.0f) vida = 0.0f;
    if (vida > 1.0f) vida = 1.0f;
    int r, g, b, n = 0;
    Cor(vida, &r, &g, &b);
    switch (estilo) {
    case HUD_SEGMENTOS: {
        const int seg = 10, vao = 1;
        int ls = (l - (seg - 1) * vao) / seg;
        if (ls < 1) ls = 1;
        int acesos = (int)ceilf(vida * (float)seg - 0.001f);
        for (int i = 0; i < seg; i++) {
            int sx = x + i * (ls + vao);
            if (i < acesos) n = Por(out, n, max, sx, y, ls, a, r, g, b, 128);
            else n = Por(out, n, max, sx, y, ls, a, 30, 30, 34, 96);
        }
        break;
    }
    case HUD_ECG: {
        n = Por(out, n, max, x, y, l, a, 8, 14, 10, 96); /* o fundo do monitor */
        /* o batimento: 1 ciclo por segundo com a vida cheia, 2 com a vida baixa; colunas de 2 pixels */
        float bpm = 1.0f + (1.0f - vida);
        int cols = l / 2, meio = y + a / 2;
        for (int c = 0; c < cols; c++) {
            float f = (float)c / (float)cols * 2.0f + tempo * bpm; /* 2 ciclos na largura */
            f -= floorf(f);
            int dy = (int)(Batimento(f) * (float)(a / 2 - 1));
            int topo = dy >= 0 ? meio - dy : meio, alt = dy >= 0 ? dy + 1 : -dy + 1;
            n = Por(out, n, max, x + c * 2, topo, 2, alt, r, g, b, 128);
        }
        break;
    }
    case HUD_ORBE: {
        /* o círculo em faixas de 2 pixels, cheio de baixo até a altura da vida */
        int d = l < a ? l : a, cx = x + l / 2, cy = y + a / 2, raio = d / 2;
        int nivel = y + a / 2 + raio - (int)(vida * (float)(2 * raio) + 0.5f);
        for (int fy = -raio; fy < raio; fy += 2) {
            float m = (float)fy + 1.0f;
            float meia = sqrtf((float)(raio * raio) - m * m);
            int w = (int)(meia * 2.0f);
            if (w < 1) continue;
            int ly = cy + fy;
            if (ly >= nivel) n = Por(out, n, max, cx - w / 2, ly, w, 2, r, g, b, 128);
            else n = Por(out, n, max, cx - w / 2, ly, w, 2, 26, 22, 30, 96);
        }
        break;
    }
    default: { /* HUD_BARRA */
        n = Por(out, n, max, x, y, l, a, 20, 20, 24, 96);                       /* o fundo */
        n = Por(out, n, max, x + 1, y + 1, (int)((float)(l - 2) * vida + 0.5f), a - 2, r, g, b, 128); /* a vida */
        n = Por(out, n, max, x, y, l, 1, 200, 200, 200, 128);                   /* a moldura */
        n = Por(out, n, max, x, y + a - 1, l, 1, 200, 200, 200, 128);
        n = Por(out, n, max, x, y, 1, a, 200, 200, 200, 128);
        n = Por(out, n, max, x + l - 1, y, 1, a, 200, 200, 200, 128);
        break;
    }
    }
    return n;
}

static int Dentro(const HudRet *r, int n, int x, int y, int l, int a)
{
    for (int i = 0; i < n; i++)
        if (r[i].x < x || r[i].y < y || r[i].x + r[i].l > x + l || r[i].y + r[i].a > y + a || r[i].l < 1 || r[i].a < 1) return 0;
    return 1;
}

int HudVida_Teste(char *msg, int max)
{
    HudRet r[64], r2[64];
    const int X = 20, Y = 30, L = 100, A = 12;
    /* a barra: o preenchimento é a vida */
    int nb = HudVida_Montar(HUD_BARRA, 0.5f, 0.0f, X, Y, L, A, r, 64);
    int largura = nb > 1 ? r[1].l : 0;
    int barra = nb == 6 && Dentro(r, nb, X, Y, L, A) && largura == 49 && r[1].r == 220 && r[1].g == 190; /* 50%: amarela */
    /* os segmentos: com 0,35 acendem 4 de 10, amarelos */
    int ns = HudVida_Montar(HUD_SEGMENTOS, 0.35f, 0.0f, X, Y, L, A, r, 64), acesos = 0;
    for (int i = 0; i < ns; i++) acesos += r[i].alfa == 128;
    int seg = ns == 10 && acesos == 4 && Dentro(r, ns, X, Y, L, A) && r[0].r == 220 && r[0].g == 190;
    /* o ECG anda com o tempo e cabe na caixa */
    int ne = HudVida_Montar(HUD_ECG, 1.0f, 0.0f, X, Y, L, 20, r, 64), ne2 = HudVida_Montar(HUD_ECG, 1.0f, 0.3f, X, Y, L, 20, r2, 64), mudou = 0;
    for (int i = 1; i < ne && i < ne2; i++) mudou += r[i].y != r2[i].y || r[i].a != r2[i].a;
    int ecg = ne == 51 && ne2 == 51 && Dentro(r, ne, X, Y, L, 20) && Dentro(r2, ne2, X, Y, L, 20) && mudou > 0;
    /* o orbe: com 0,1 só as faixas de baixo cheias, vermelhas */
    int no = HudVida_Montar(HUD_ORBE, 0.1f, 0.0f, X, Y, 40, 40, r, 64), cheias = 0, baixo = 1;
    for (int i = 0; i < no; i++)
        if (r[i].alfa == 128) {
            cheias++;
            if (r[i].y < Y + 30) baixo = 0;
        }
    int orbe = no >= 18 && cheias >= 1 && cheias <= 3 && baixo && Dentro(r, no, X, Y, 40, 40) && r[no - 1].r == 220 && r[no - 1].g == 40;
    /* o limite */
    int lim = HudVida_Montar(HUD_ECG, 0.5f, 0.0f, X, Y, L, A, r, 7) == 7 && HudVida_Montar(HUD_BARRA, 0.5f, 0.0f, X, Y, 2, A, r, 64) == 0;
    int ok = barra && seg && ecg && orbe && lim;
    if (msg)
        snprintf(msg, (size_t)max, "barra %d (vida 50%% = %d px), segmentos %d (%d acesos), ecg %d (%d colunas, %d mudaram), orbe %d (%d faixas, %d cheias), limite %d%s", barra, largura,
                 seg, acesos, ecg, ne - 1, mudou, orbe, no, cheias, lim, ok ? "" : " falhou");
    return ok;
}

#ifdef _EE
#include <gif_tags.h>
#include <gs_gp.h>
#include "ceu.h"
#include "fisica_mundo_ps2.h"
#include "texto.h"
#endif

static HudPs2Layout s_hud_cfg = { 24, 24, HUD_BARRA, 1, 520, 24, 88, 1, 1, 1 };
static float s_mm_minx = -10.0f, s_mm_minz = -10.0f, s_mm_maxx = 10.0f, s_mm_maxz = 10.0f, s_mm_px = 0.0f, s_mm_pz = 0.0f;

void HudPs2_Configurar(const HudPs2Layout *cfg)
{
    if (cfg) s_hud_cfg = *cfg;
}

HudPs2Layout HudPs2_ObterLayout(void) { return s_hud_cfg; }

void HudPs2_MinimapaEstado(float min_x, float min_z, float max_x, float max_z, float px, float pz)
{
    s_mm_minx = min_x; s_mm_minz = min_z;
    s_mm_maxx = max_x > min_x + 0.5f ? max_x : min_x + 1.0f;
    s_mm_maxz = max_z > min_z + 0.5f ? max_z : min_z + 1.0f;
    s_mm_px = px; s_mm_pz = pz;
}

/* ------------------------------------------------------------------ HUD seguro 480i/CRT */
static int s_hud_crt = 1;

void HudCrt_Ativar(int ligar) { s_hud_crt = ligar ? 1 : 0; }
int  HudCrt_Ativo(void) { return s_hud_crt; }
int  HudCrt_SnapY(int y) { return s_hud_crt ? (y & ~1) : y; }

int HudCrt_DitherQuadro(int frame, int x, int y)
{
    if (!s_hud_crt) return 0;
    /* dither temporal leve de +/-1 unidade alternando campo par/impar (reduz banding sem tremor) */
    return (((x + y + (frame & 1)) & 1) == 0) ? 1 : -1;
}

int HudCrt_Teste(char *msg, int max)
{
    int prev = s_hud_crt;
    HudCrt_Ativar(1);
    int s1 = HudCrt_SnapY(25);
    int s2 = HudCrt_SnapY(24);
    int d0 = HudCrt_DitherQuadro(0, 10, 10);
    int d1 = HudCrt_DitherQuadro(1, 10, 10);
    HudCrt_Ativar(0);
    int off = HudCrt_SnapY(25);
    HudCrt_Ativar(prev);
    int ok = (s1 == 24 && s2 == 24 && d0 == -d1 && off == 25);
    snprintf(msg, (size_t)max, "snap25=%d snap24=%d dither=(%d,%d) off=%d", s1, s2, d0, d1, off);
    return ok;
}

#ifdef _EE
static qword_t *hm_rect(qword_t *q, int largura, int altura, int x, int y, int l, int a, int r, int g, int b, int alfa)
{
    int ox = 2048 - largura / 2, oy = 2048 - altura / 2, k = 0;
    qword_t *t = q++;
    q->dw[0] = GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1); q->dw[1] = GS_REG_TEST_1; q++; k++;
    q->dw[0] = GS_SET_ALPHA(0, 1, 0, 1, 0); q->dw[1] = GS_REG_ALPHA_1; q++; k++;
    q->dw[0] = GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 1, 0, 0, 0, 0); q->dw[1] = GS_REG_PRIM; q++; k++;
    q->dw[0] = GS_SET_RGBAQ((u32)r, (u32)g, (u32)b, (u32)alfa, 0x3F800000); q->dw[1] = GS_REG_RGBAQ; q++; k++;
    q->dw[0] = GS_SET_XYZ((ox + x) << 4, (oy + y) << 4, 0); q->dw[1] = GS_REG_XYZ2; q++; k++;
    q->dw[0] = GS_SET_XYZ((ox + x + l) << 4, (oy + y + a) << 4, 0); q->dw[1] = GS_REG_XYZ2; q++; k++;
    q->dw[0] = GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 2); q->dw[1] = GS_REG_TEST_1; q++; k++;
    t->dw[0] = GIF_SET_TAG(k, 0, 0, 0, GIF_FLG_PACKED, 1); t->dw[1] = GIF_REG_AD;
    return q;
}

qword_t *HudPs2_DesenharMinimapa(qword_t *q, int largura, int altura)
{
    if (!s_hud_cfg.mostrar_minimap) return q;
    int tam = s_hud_cfg.minimap_tam > 24 ? s_hud_cfg.minimap_tam : 80;
    int mx = s_hud_cfg.minimap_x, my = s_hud_cfg.minimap_y;
    q = hm_rect(q, largura, altura, mx, my, tam, tam, 12, 18, 32, 96);
    float nx = (s_mm_px - s_mm_minx) / (s_mm_maxx - s_mm_minx);
    float nz = (s_mm_pz - s_mm_minz) / (s_mm_maxz - s_mm_minz);
    if (nx < 0.0f) nx = 0.0f;
    if (nx > 1.0f) nx = 1.0f;
    if (nz < 0.0f) nz = 0.0f;
    if (nz > 1.0f) nz = 1.0f;
    int px = mx + 2 + (int)(nx * (float)(tam - 8));
    int py = my + 2 + (int)(nz * (float)(tam - 8));
    q = hm_rect(q, largura, altura, px, py, 5, 5, 90, 230, 110, 128);
    if (s_hud_cfg.mostrar_relogio && CeuVivo_CicloAtivo()) {
        float h = CeuVivo_Hora();
        int hh = (int)h;
        int mm = (int)((h - (float)hh) * 60.0f);
        if (hh < 0) hh = 0;
        if (hh > 23) hh = 23;
        if (mm < 0) mm = 0;
        if (mm > 59) mm = 59;
        char rel[16];
        snprintf(rel, sizeof rel, "%02d:%02d", hh, mm);
        q = hm_rect(q, largura, altura, mx, my + tam + 4, tam, 18, 12, 18, 32, 96);
        q = Texto_Desenhar(q, mx + 8, my + tam + 18, rel, 128, 128, 128);
    }
    if (s_hud_cfg.mostrar_o2 && Fis2_NaAgua()) {
        float o2 = Fis2_Oxigenio() * 0.01f;
        if (o2 < 0.0f) o2 = 0.0f;
        if (o2 > 1.0f) o2 = 1.0f;
        int by = my + tam + (s_hud_cfg.mostrar_relogio && CeuVivo_CicloAtivo() ? 26 : 6);
        q = hm_rect(q, largura, altura, mx, by, tam, 10, 10, 22, 42, 110);
        int fill = (int)((float)(tam - 4) * o2);
        if (fill > 0)
            q = hm_rect(q, largura, altura, mx + 2, by + 2, fill, 6, 40, 200, 255, 128);
    }
    return q;
}
#endif

int HudPs2_TesteMinimap(char *msg, int max)
{
    HudPs2Layout ant = s_hud_cfg;
    HudPs2Layout c = { 16, 18, HUD_ORBE, 1, 510, 22, 96, 1, 1, 1 };
    HudPs2_Configurar(&c);
    HudPs2_MinimapaEstado(-10.0f, -10.0f, 10.0f, 10.0f, 5.0f, -5.0f);
    HudPs2Layout lido = HudPs2_ObterLayout();
    int ok = lido.minimap_x == 510 && lido.minimap_tam == 96 && lido.estilo == HUD_ORBE;
    s_hud_cfg = ant;
    snprintf(msg, (size_t)max, "mm=(%d,%d,%d) estilo=%d", lido.minimap_x, lido.minimap_y, lido.minimap_tam, lido.estilo);
    return ok;
}
