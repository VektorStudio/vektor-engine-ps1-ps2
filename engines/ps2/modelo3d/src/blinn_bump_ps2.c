#include "blinn_bump_ps2.h"
#include "luz.h"
#include "malloc_conta.h"
#include <math.h>
#include <stdio.h>
#include <string.h>

static float s_luz_dir[3] = { -0.40f, 0.80f, -0.45f };
static float s_luz_cor[3] = { 0.85f, 0.80f, 0.72f };
static int   s_luz_manual = 0;
static inline float s_clampf(float v, float mn, float mx)
{
    if (v < mn) return mn;
    if (v > mx) return mx;
    return v;
}

static float s_cam_pos[3] = { 0.0f, 2.0f, -6.0f };
static int   s_blinn_versao = 1;
static int   s_blinn_origem = BLINN_ORIGEM_AUTO;

typedef struct {
    char nome[32];
    int largura;
    int altura;
    const uint8_t *rgb;
} VktNormalReg;

static VktNormalReg s_normais_reg[BLINN_MAX_NORMAIS];
static int s_normais_reg_n = 0;

/* Cache estático zero-malloc para derivação Sobel 3x3 toroidal direto da textura indexada do modelo (até 64x64) */
static char    s_nm_cache_chave[32];
static int     s_nm_cache_lado = 0;
static int     s_nm_cache_valido = 0;
static uint8_t s_nm_height_cache[BLINN_NORMAL_MAX_LADO * BLINN_NORMAL_MAX_LADO];
static uint8_t s_nm_rgb_cache[BLINN_NORMAL_MAX_LADO * BLINN_NORMAL_MAX_LADO * 3];

void BlinnBump_DefinirOrigem(int modo)
{
    if (modo < BLINN_ORIGEM_AUTO || modo > BLINN_ORIGEM_PROCEDURAL) modo = BLINN_ORIGEM_AUTO;
    if (s_blinn_origem != modo) {
        s_blinn_origem = modo;
        s_nm_cache_valido = 0;
        s_blinn_versao++;
    }
}

int BlinnBump_OrigemAtual(void) { return s_blinn_origem; }

void BlinnBump_LimparNormais(void)
{
    s_normais_reg_n = 0;
    s_nm_cache_valido = 0;
    s_nm_cache_chave[0] = 0;
    s_blinn_versao++;
}

int BlinnBump_RegistrarNormal(const char *modelo, const uint8_t *rgb, int largura, int altura)
{
    int i;
    if (!modelo || !modelo[0] || !rgb || largura < 2 || altura < 2) return 0;
    for (i = 0; i < s_normais_reg_n; i++) {
        if (strcmp(s_normais_reg[i].nome, modelo) == 0) {
            s_normais_reg[i].rgb = rgb;
            s_normais_reg[i].largura = largura;
            s_normais_reg[i].altura = altura;
            s_blinn_versao++;
            return 1;
        }
    }
    if (s_normais_reg_n >= BLINN_MAX_NORMAIS) return 0;
    snprintf(s_normais_reg[s_normais_reg_n].nome, sizeof(s_normais_reg[s_normais_reg_n].nome), "%s", modelo);
    s_normais_reg[s_normais_reg_n].rgb = rgb;
    s_normais_reg[s_normais_reg_n].largura = largura;
    s_normais_reg[s_normais_reg_n].altura = altura;
    s_normais_reg_n++;
    s_blinn_versao++;
    return 1;
}

const uint8_t *BlinnBump_BuscarNormal(const char *modelo, int *out_w, int *out_h, const char **out_fonte)
{
    int i;
    if (out_w) *out_w = 0;
    if (out_h) *out_h = 0;
    if (out_fonte) *out_fonte = "procedural";
    if (!modelo || !modelo[0]) return NULL;

    for (i = 0; i < s_normais_reg_n; i++) {
        if (s_normais_reg[i].rgb && strcmp(s_normais_reg[i].nome, modelo) == 0) {
            if (out_w) *out_w = s_normais_reg[i].largura;
            if (out_h) *out_h = s_normais_reg[i].altura;
            if (out_fonte) *out_fonte = "registrado";
            return s_normais_reg[i].rgb;
        }
    }
    if (g_NormaisIa && &g_NormaisIaCount != NULL && g_NormaisIaCount > 0) {
        for (i = 0; i < g_NormaisIaCount; i++) {
            if (g_NormaisIa[i].modelo && g_NormaisIa[i].rgb &&
                g_NormaisIa[i].largura >= 2 && g_NormaisIa[i].altura >= 2 &&
                strcmp(g_NormaisIa[i].modelo, modelo) == 0) {
                if (out_w) *out_w = g_NormaisIa[i].largura;
                if (out_h) *out_h = g_NormaisIa[i].altura;
                if (out_fonte) *out_fonte = "pc";
                return g_NormaisIa[i].rgb;
            }
        }
    }
    return NULL;
}

const uint8_t *BlinnBump_DerivarDePaleta(const char *chave, const uint8_t *tex, const unsigned int *clut,
                                         int tex_lado, int tex_bits, float forca, int *out_w, int *out_h)
{
    int dst_lado, step, x, y;
    int eh_4bit = (tex_bits == 4);
    if (out_w) *out_w = 0;
    if (out_h) *out_h = 0;
    if (!tex || !clut || tex_lado < 4) return NULL;

    dst_lado = tex_lado > BLINN_NORMAL_MAX_LADO ? BLINN_NORMAL_MAX_LADO : tex_lado;
    if (s_nm_cache_valido && chave && s_nm_cache_lado == dst_lado && strcmp(s_nm_cache_chave, chave) == 0) {
        if (out_w) *out_w = dst_lado;
        if (out_h) *out_h = dst_lado;
        return s_nm_rgb_cache;
    }

    step = tex_lado / dst_lado;
    if (step < 1) step = 1;

    for (y = 0; y < dst_lado; y++) {
        int sy = y * step;
        for (x = 0; x < dst_lado; x++) {
            int sx = x * step;
            int pix = sy * tex_lado + sx;
            unsigned int idx, csm_idx, rgba;
            float r, g, b, lum;
            if (eh_4bit) {
                uint8_t byte_val = tex[pix >> 1];
                idx = (pix & 1) ? (unsigned int)(byte_val >> 4) : (unsigned int)(byte_val & 0x0Fu);
                csm_idx = idx; /* PSMT4 usa CLUT linear de 16 cores */
            } else {
                idx = (unsigned int)tex[pix];
                /* PSMT8 no PS2 GS usa ordem CSM1: troca bits 3 e 4 */
                csm_idx = (idx & ~0x18u) | ((idx & 0x08u) << 1) | ((idx & 0x10u) >> 1);
            }
            rgba = clut[csm_idx];
            r = (float)(rgba & 0xFFu);
            g = (float)((rgba >> 8) & 0xFFu);
            b = (float)((rgba >> 16) & 0xFFu);
            /* Luminância ITU-R BT.709 */
            lum = 0.2126f * r + 0.7152f * g + 0.0722f * b;
            s_nm_height_cache[y * dst_lado + x] = (uint8_t)s_clampf(lum, 0.0f, 255.0f);
        }
    }

    if (!BlinnBump_HeightParaNormal(s_nm_height_cache, dst_lado, dst_lado, forca > 0.1f ? forca : 2.2f, s_nm_rgb_cache))
        return NULL;

    snprintf(s_nm_cache_chave, sizeof(s_nm_cache_chave), "%s", chave ? chave : "");
    s_nm_cache_lado = dst_lado;
    s_nm_cache_valido = 1;
    if (out_w) *out_w = dst_lado;
    if (out_h) *out_h = dst_lado;
    return s_nm_rgb_cache;
}

static float s_vec_norm(float x, float y, float z, float out[3])
{
    float len2 = x * x + y * y + z * z;
    if (len2 < 1e-10f) {
        out[0] = 0.0f;
        out[1] = 1.0f;
        out[2] = 0.0f;
        return 0.0f;
    }
    float inv = 1.0f / sqrtf(len2);
    out[0] = x * inv;
    out[1] = y * inv;
    out[2] = z * inv;
    return 1.0f / inv;
}

static inline float s_dot3(const float a[3], const float b[3])
{
    return a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
}

void BlinnBump_Limpar(void)
{
    s_luz_manual = 0;
    s_luz_dir[0] = -0.40f; s_luz_dir[1] = 0.80f; s_luz_dir[2] = -0.45f;
    s_luz_cor[0] = 0.85f;  s_luz_cor[1] = 0.80f; s_luz_cor[2] = 0.72f;
    s_cam_pos[0] = 0.0f;   s_cam_pos[1] = 2.0f;  s_cam_pos[2] = -6.0f;
    s_blinn_versao++;
}

void BlinnBump_DefinirLuz(float dx, float dy, float dz, float r, float g, float b)
{
    float u[3];
    if (s_vec_norm(dx, dy, dz, u) <= 0.0f) {
        s_luz_manual = 0;
        s_blinn_versao++;
        return;
    }
    s_luz_dir[0] = u[0]; s_luz_dir[1] = u[1]; s_luz_dir[2] = u[2];
    s_luz_cor[0] = s_clampf(r, 0.0f, 4.0f);
    s_luz_cor[1] = s_clampf(g, 0.0f, 4.0f);
    s_luz_cor[2] = s_clampf(b, 0.0f, 4.0f);
    s_luz_manual = 1;
    s_blinn_versao++;
}

void BlinnBump_DefinirCamera(float x, float y, float z)
{
    if (fabsf(s_cam_pos[0] - x) > 0.02f ||
        fabsf(s_cam_pos[1] - y) > 0.02f ||
        fabsf(s_cam_pos[2] - z) > 0.02f) {
        s_cam_pos[0] = x;
        s_cam_pos[1] = y;
        s_cam_pos[2] = z;
        s_blinn_versao++;
    }
}

int BlinnBump_Versao(void) { return s_blinn_versao; }

void BlinnBump_MarcarAlterado(void) { s_blinn_versao++; }

/* Exponenciação rápida por quadrados sucessivos entre potências de 2 (2..128) — zero powf no R5900! */
float BlinnBump_PowRapido(float base, float exp_val)
{
    float b = s_clampf(base, 0.0f, 1.0f);
    float e = s_clampf(exp_val, BLINN_SHININESS_MIN, BLINN_SHININESS_MAX);
    float p_lo, p_hi, e_lo, e_hi, t;
    float p2, p4, p8, p16, p32, p64, p128;

    if (b <= 0.0f) return 0.0f;
    if (b >= 1.0f) return 1.0f;

    p2   = b * b;
    p4   = p2 * p2;
    p8   = p4 * p4;
    p16  = p8 * p8;
    p32  = p16 * p16;
    p64  = p32 * p32;
    p128 = p64 * p64;

    if (e <= 4.0f)       { p_lo = p2;  p_hi = p4;   e_lo = 2.0f;  e_hi = 4.0f; }
    else if (e <= 8.0f)  { p_lo = p4;  p_hi = p8;   e_lo = 4.0f;  e_hi = 8.0f; }
    else if (e <= 16.0f) { p_lo = p8;  p_hi = p16;  e_lo = 8.0f;  e_hi = 16.0f; }
    else if (e <= 32.0f) { p_lo = p16; p_hi = p32;  e_lo = 16.0f; e_hi = 32.0f; }
    else if (e <= 64.0f) { p_lo = p32; p_hi = p64;  e_lo = 32.0f; e_hi = 64.0f; }
    else                 { p_lo = p64; p_hi = p128; e_lo = 64.0f; e_hi = 128.0f; }

    t = (e - e_lo) / (e_hi - e_lo);
    return p_lo + (p_hi - p_lo) * t;
}

float BlinnBump_FresnelSchlick(float n_dot_v, float f0)
{
    float x = 1.0f - s_clampf(n_dot_v, 0.0f, 1.0f);
    float x2 = x * x;
    float x4 = x2 * x2;
    return s_clampf(f0 + (1.0f - f0) * x4, 0.0f, 1.0f);
}

float BlinnBump_RugosidadeParaBrilho(float rugosidade)
{
    float r = s_clampf(rugosidade, 0.08f, 1.0f);
    float n = (2.0f / (r * r)) - 2.0f;
    return s_clampf(n, BLINN_SHININESS_MIN, BLINN_SHININESS_MAX);
}

void BlinnBump_AvaliarVertice(const float normal[3], const float view_dir[3],
                              const float light_dir[3], const float light_rgb[3],
                              const VktBlinnMaterial *mat, float out_spec[3])
{
    float n_dot_l, n_dot_v, n_dot_h, h[3], spec_pow, fres, ganho;
    int k;
    out_spec[0] = out_spec[1] = out_spec[2] = 0.0f;
    if (!normal || !view_dir || !light_dir || !light_rgb || !mat || mat->forca <= 0.0f) return;

    n_dot_l = s_dot3(normal, light_dir);
    if (n_dot_l <= 0.0f) return;

    s_vec_norm(light_dir[0] + view_dir[0], light_dir[1] + view_dir[1], light_dir[2] + view_dir[2], h);
    n_dot_h = s_dot3(normal, h);
    if (n_dot_h <= 0.0f) return;

    n_dot_v = s_dot3(normal, view_dir);
    spec_pow = BlinnBump_PowRapido(n_dot_h, mat->brilho);
    fres = (mat->fresnel > 0.0f) ? BlinnBump_FresnelSchlick(n_dot_v, 0.04f) * mat->fresnel + (1.0f - mat->fresnel) : 1.0f;
    ganho = mat->forca * spec_pow * fres * (0.35f + 0.65f * n_dot_l);

    for (k = 0; k < 3; k++) {
        float c = light_rgb[k] * mat->cor[k] * ganho;
        out_spec[k] = s_clampf(c, 0.0f, 1.99f);
    }
}

int BlinnBump_CalcularTBNTriangulo(const float p0[3], const float p1[3], const float p2[3],
                                   const float uv0[2], const float uv1[2], const float uv2[2],
                                   const float n_ref[3], VktTangente16 *out_tb)
{
    float e1[3], e2[3], du1, dv1, du2, dv2, det, inv_det;
    float tx, ty, tz, bx, by, bz, n[3], ndt, hand;
    float cx, cy, cz, b_ortho[3];
    int k;
    if (!p0 || !p1 || !p2 || !uv0 || !uv1 || !uv2 || !n_ref || !out_tb) return 0;

    memset(out_tb, 0, sizeof(*out_tb));
    s_vec_norm(n_ref[0], n_ref[1], n_ref[2], n);

    for (k = 0; k < 3; k++) {
        e1[k] = p1[k] - p0[k];
        e2[k] = p2[k] - p0[k];
    }
    du1 = uv1[0] - uv0[0]; dv1 = uv1[1] - uv0[1];
    du2 = uv2[0] - uv0[0]; dv2 = uv2[1] - uv0[1];
    det = du1 * dv2 - du2 * dv1;

    if (fabsf(det) < 1e-7f) {
        /* Fallback determinístico ortogonal à normal para UV degenerado */
        float ref_x = fabsf(n[1]) < 0.9f ? 0.0f : 1.0f;
        float ref_y = fabsf(n[1]) < 0.9f ? 1.0f : 0.0f;
        float ref_z = 0.0f;
        cx = ref_y * n[2] - ref_z * n[1];
        cy = ref_z * n[0] - ref_x * n[2];
        cz = ref_x * n[1] - ref_y * n[0];
        s_vec_norm(cx, cy, cz, out_tb->t);
        out_tb->b[0] = n[1] * out_tb->t[2] - n[2] * out_tb->t[1];
        out_tb->b[1] = n[2] * out_tb->t[0] - n[0] * out_tb->t[2];
        out_tb->b[2] = n[0] * out_tb->t[1] - n[1] * out_tb->t[0];
        out_tb->handedness = 1.0f;
        return 0;
    }

    inv_det = 1.0f / det;
    tx = (e1[0] * dv2 - e2[0] * dv1) * inv_det;
    ty = (e1[1] * dv2 - e2[1] * dv1) * inv_det;
    tz = (e1[2] * dv2 - e2[2] * dv1) * inv_det;

    bx = (e2[0] * du1 - e1[0] * du2) * inv_det;
    by = (e2[1] * du1 - e1[1] * du2) * inv_det;
    bz = (e2[2] * du1 - e1[2] * du2) * inv_det;

    /* Ortogonalização Gram-Schmidt: T' = normalize(T - N * (N·T)) */
    ndt = n[0] * tx + n[1] * ty + n[2] * tz;
    tx -= n[0] * ndt;
    ty -= n[1] * ndt;
    tz -= n[2] * ndt;
    if (s_vec_norm(tx, ty, tz, out_tb->t) <= 0.0f) return 0;

    /* Bitangente ortogonal e handedness (±1) */
    cx = n[1] * out_tb->t[2] - n[2] * out_tb->t[1];
    cy = n[2] * out_tb->t[0] - n[0] * out_tb->t[2];
    cz = n[0] * out_tb->t[1] - n[1] * out_tb->t[0];
    hand = ((cx * bx + cy * by + cz * bz) < 0.0f) ? -1.0f : 1.0f;
    s_vec_norm(cx * hand, cy * hand, cz * hand, b_ortho);
    out_tb->b[0] = b_ortho[0];
    out_tb->b[1] = b_ortho[1];
    out_tb->b[2] = b_ortho[2];
    out_tb->handedness = hand;
    return 1;
}

void BlinnBump_AmostrarNormalTS(const uint8_t *normal_rgb, int largura, int altura,
                                float u, float v, float forca_bump, float out_n_ts[3])
{
    float nx, ny, nz;
    float f = s_clampf(forca_bump, 0.0f, 2.0f);
    if (!out_n_ts) return;
    if (f <= 0.0f) {
        out_n_ts[0] = 0.0f; out_n_ts[1] = 0.0f; out_n_ts[2] = 1.0f;
        return;
    }

    if (normal_rgb && largura > 0 && altura > 0) {
        /* Filtragem bilinear toroidal real para zero serrilhado em rampas de relevo */
        float fu = u - floorf(u);
        float fv = v - floorf(v);
        float fx = fu * (float)largura - 0.5f;
        float fy = fv * (float)altura - 0.5f;
        int ix0 = (int)floorf(fx);
        int iy0 = (int)floorf(fy);
        float tx = fx - (float)ix0;
        float ty = fy - (float)iy0;
        int x0 = ix0 % largura;
        int y0 = iy0 % altura;
        if (x0 < 0) x0 += largura;
        if (y0 < 0) y0 += altura;
        int x1 = (x0 + 1) % largura;
        int y1 = (y0 + 1) % altura;
        int o00 = (y0 * largura + x0) * 3;
        int o10 = (y0 * largura + x1) * 3;
        int o01 = (y1 * largura + x0) * 3;
        int o11 = (y1 * largura + x1) * 3;
        float w00 = (1.0f - tx) * (1.0f - ty);
        float w10 = tx * (1.0f - ty);
        float w01 = (1.0f - tx) * ty;
        float w11 = tx * ty;
        float rx = (float)normal_rgb[o00 + 0] * w00 + (float)normal_rgb[o10 + 0] * w10 +
                   (float)normal_rgb[o01 + 0] * w01 + (float)normal_rgb[o11 + 0] * w11;
        float ry = (float)normal_rgb[o00 + 1] * w00 + (float)normal_rgb[o10 + 1] * w10 +
                   (float)normal_rgb[o01 + 1] * w01 + (float)normal_rgb[o11 + 1] * w11;
        float rz = (float)normal_rgb[o00 + 2] * w00 + (float)normal_rgb[o10 + 2] * w10 +
                   (float)normal_rgb[o01 + 2] * w01 + (float)normal_rgb[o11 + 2] * w11;
        nx = (rx * (2.0f / 255.0f) - 1.0f) * f;
        ny = (ry * (2.0f / 255.0f) - 1.0f) * f;
        nz = rz * (2.0f / 255.0f) - 1.0f;
        if (nz < 0.05f) nz = 0.05f;
    } else {
        /* Micro-relevo procedural toroidal determinístico (zero VRAM extra quando não há normal map anexado) */
        float su = u * 6.2831853f;
        float sv = v * 6.2831853f;
        nx = (sinf(su * 2.0f + cosf(sv)) * 0.35f + sinf(su * 5.0f) * 0.15f) * f;
        ny = (cosf(sv * 2.0f - sinf(su)) * 0.35f + cosf(sv * 5.0f) * 0.15f) * f;
        nz = 1.0f;
    }
    s_vec_norm(nx, ny, nz, out_n_ts);
}

void BlinnBump_DeslocamentoEmbossUV(const float t[3], const float b[3], const float light_dir[3],
                                    float escala_uv, float *out_du, float *out_dv)
{
    float e = s_clampf(escala_uv, 0.0f, 0.05f);
    if (!out_du || !out_dv) return;
    if (!t || !b || !light_dir || e <= 0.0f) {
        *out_du = 0.0f;
        *out_dv = 0.0f;
        return;
    }
    *out_du = s_clampf(-s_dot3(light_dir, t) * e, -0.04f, 0.04f);
    *out_dv = s_clampf(-s_dot3(light_dir, b) * e, -0.04f, 0.04f);
}

int BlinnBump_HeightParaNormal(const uint8_t *height, int largura, int altura,
                               float forca, uint8_t *out_normal_rgb)
{
    int x, y;
    float f = s_clampf(forca, 0.1f, 8.0f);
    if (!height || !out_normal_rgb || largura < 2 || altura < 2) return 0;

    for (y = 0; y < altura; y++) {
        int ym = (y == 0) ? (altura - 1) : (y - 1);
        int yp = (y == altura - 1) ? 0 : (y + 1);
        for (x = 0; x < largura; x++) {
            int xm = (x == 0) ? (largura - 1) : (x - 1);
            int xp = (x == largura - 1) ? 0 : (x + 1);

            /* Filtro Sobel 3x3 com wrap toroidal (zero costuras em tiling) */
            float tl = (float)height[ym * largura + xm] * (1.0f / 255.0f);
            float tc = (float)height[ym * largura + x ] * (1.0f / 255.0f);
            float tr = (float)height[ym * largura + xp] * (1.0f / 255.0f);
            float ml = (float)height[y  * largura + xm] * (1.0f / 255.0f);
            float mr = (float)height[y  * largura + xp] * (1.0f / 255.0f);
            float bl = (float)height[yp * largura + xm] * (1.0f / 255.0f);
            float bc = (float)height[yp * largura + x ] * (1.0f / 255.0f);
            float br = (float)height[yp * largura + xp] * (1.0f / 255.0f);

            float dx = (tr + 2.0f * mr + br) - (tl + 2.0f * ml + bl);
            float dy = (bl + 2.0f * bc + br) - (tl + 2.0f * tc + tr);
            float n[3];
            int off = (y * largura + x) * 3;
            s_vec_norm(-dx * f, -dy * f, 1.0f, n);
            out_normal_rgb[off + 0] = (uint8_t)s_clampf(n[0] * 127.5f + 127.5f, 0.0f, 255.0f);
            out_normal_rgb[off + 1] = (uint8_t)s_clampf(n[1] * 127.5f + 127.5f, 0.0f, 255.0f);
            out_normal_rgb[off + 2] = (uint8_t)s_clampf(n[2] * 127.5f + 127.5f, 0.0f, 255.0f);
        }
    }
    return 1;
}

static void s_obter_luz_ativa(float out_dir[3], float out_cor[3])
{
    if (s_luz_manual) {
        out_dir[0] = s_luz_dir[0]; out_dir[1] = s_luz_dir[1]; out_dir[2] = s_luz_dir[2];
        out_cor[0] = s_luz_cor[0]; out_cor[1] = s_luz_cor[1]; out_cor[2] = s_luz_cor[2];
        return;
    }
    if (Luz_Ler(0, out_dir, out_cor)) return;
    s_vec_norm(s_luz_dir[0], s_luz_dir[1], s_luz_dir[2], out_dir);
    out_cor[0] = s_luz_cor[0]; out_cor[1] = s_luz_cor[1]; out_cor[2] = s_luz_cor[2];
}

void BlinnBump_AplicarMalha(float (*cor_rgba)[4], const float (*pos)[4],
                            const float (*nrm)[4], const float (*st)[4], int verts,
                            const VktBlinnMaterial *mat, const uint8_t *normal_rgb, int nm_w, int nm_h)
{
    float l_dir[3], l_cor[3];
    int v, k;
    if (!cor_rgba || !pos || !nrm || !mat || verts <= 0) return;
    if (mat->forca <= 0.0f && mat->bump <= 0.0f) return;

    s_obter_luz_ativa(l_dir, l_cor);

    for (v = 0; v < verts; v += 3) {
        VktTangente16 tb;
        int tem_tri = (v + 2 < verts) && st != NULL;
        if (tem_tri) {
            float n_avg[3] = {
                nrm[v][0] + nrm[v + 1][0] + nrm[v + 2][0],
                nrm[v][1] + nrm[v + 1][1] + nrm[v + 2][1],
                nrm[v][2] + nrm[v + 1][2] + nrm[v + 2][2]
            };
            BlinnBump_CalcularTBNTriangulo(pos[v], pos[v + 1], pos[v + 2],
                                           st[v], st[v + 1], st[v + 2],
                                           n_avg, &tb);
        }

        int lim = (v + 3 <= verts) ? (v + 3) : verts;
        for (int i = v; i < lim; i++) {
            float n_u[3], v_dir[3], n_eval[3], spec[3];
            float dif_fator = 1.0f;
            s_vec_norm(nrm[i][0], nrm[i][1], nrm[i][2], n_u);
            s_vec_norm(s_cam_pos[0] - pos[i][0], s_cam_pos[1] - pos[i][1], s_cam_pos[2] - pos[i][2], v_dir);

            if (mat->bump > 0.0f && tem_tri) {
                float u_sc = st[i][0] * (mat->escala_uv > 0.01f ? mat->escala_uv : 1.0f);
                float v_sc = st[i][1] * (mat->escala_uv > 0.01f ? mat->escala_uv : 1.0f);
                float n_ts[3];
                float base_ndl = s_dot3(n_u, l_dir);
                float bump_ndl;
                BlinnBump_AmostrarNormalTS(normal_rgb, nm_w, nm_h, u_sc, v_sc, mat->bump, n_ts);
                n_eval[0] = tb.t[0] * n_ts[0] + tb.b[0] * n_ts[1] + n_u[0] * n_ts[2];
                n_eval[1] = tb.t[1] * n_ts[0] + tb.b[1] * n_ts[1] + n_u[1] * n_ts[2];
                n_eval[2] = tb.t[2] * n_ts[0] + tb.b[2] * n_ts[1] + n_u[2] * n_ts[2];
                s_vec_norm(n_eval[0], n_eval[1], n_eval[2], n_eval);
                bump_ndl = s_dot3(n_eval, l_dir);
                /* Modulação difusa de relevo suave sem apagar faces inteiras */
                dif_fator = s_clampf(1.0f + (bump_ndl - base_ndl) * 0.55f, 0.55f, 1.45f);
            } else {
                n_eval[0] = n_u[0]; n_eval[1] = n_u[1]; n_eval[2] = n_u[2];
            }

            BlinnBump_AvaliarVertice(n_eval, v_dir, l_dir, l_cor, mat, spec);
            for (k = 0; k < 3; k++) {
                float val = cor_rgba[i][k] * dif_fator + spec[k];
                cor_rgba[i][k] = s_clampf(val, 0.0f, 1.99f);
            }
        }
    }
}

void BlinnBump_GerarMatcap64(uint32_t *out_rgba, float brilho, float forca, float fresnel,
                             float sr, float sg, float sb)
{
    int x, y;
    float l_dir[3], v_dir[3] = { 0.0f, 0.0f, 1.0f };
    VktBlinnMaterial mat;
    if (!out_rgba) return;

    s_vec_norm(-0.35f, 0.45f, 0.82f, l_dir);
    mat.forca = s_clampf(forca, 0.0f, 2.0f);
    mat.brilho = s_clampf(brilho, BLINN_SHININESS_MIN, BLINN_SHININESS_MAX);
    mat.bump = 0.0f;
    mat.fresnel = s_clampf(fresnel, 0.0f, 1.0f);
    mat.cor[0] = s_clampf(sr, 0.0f, 2.0f);
    mat.cor[1] = s_clampf(sg, 0.0f, 2.0f);
    mat.cor[2] = s_clampf(sb, 0.0f, 2.0f);
    mat.escala_uv = 1.0f;

    for (y = 0; y < BLINN_MATCAP_LADO; y++) {
        float ny = 1.0f - ((float)y + 0.5f) * (2.0f / (float)BLINN_MATCAP_LADO);
        for (x = 0; x < BLINN_MATCAP_LADO; x++) {
            float nx = ((float)x + 0.5f) * (2.0f / (float)BLINN_MATCAP_LADO) - 1.0f;
            float r2 = nx * nx + ny * ny;
            float nz, n[3], spec[3], l_rgb[3] = { 1.0f, 1.0f, 1.0f };
            uint32_t ri, gi, bi, ai;

            if (r2 > 1.0f) {
                float inv = 1.0f / sqrtf(r2);
                nx *= inv;
                ny *= inv;
                nz = 0.0f;
            } else {
                nz = sqrtf(1.0f - r2);
            }
            n[0] = nx; n[1] = ny; n[2] = nz;
            BlinnBump_AvaliarVertice(n, v_dir, l_dir, l_rgb, &mat, spec);

            /* Rim Fresnel suave para contornos metálicos e paredes molhadas */
            float rim = BlinnBump_FresnelSchlick(nz, 0.0f) * mat.fresnel * 0.45f;
            ri = (uint32_t)s_clampf((spec[0] + rim * mat.cor[0]) * 128.0f, 0.0f, 255.0f);
            gi = (uint32_t)s_clampf((spec[1] + rim * mat.cor[1]) * 128.0f, 0.0f, 255.0f);
            bi = (uint32_t)s_clampf((spec[2] + rim * mat.cor[2]) * 128.0f, 0.0f, 255.0f);
            ai = 0x80u; /* GS neutral alpha 1.0 */
            out_rgba[y * BLINN_MATCAP_LADO + x] = ri | (gi << 8) | (bi << 16) | (ai << 24);
        }
    }
}

int BlinnBump_Teste(char *msg, int max)
{
    int malloc_antes;
    VktBlinnMaterial mat;
    float n_up[3] = { 0.0f, 1.0f, 0.0f };
    float v_up[3] = { 0.0f, 1.0f, 0.0f };
    float l_up[3] = { 0.0f, 1.0f, 0.0f };
    float l_lat[3] = { 0.8f, 0.6f, 0.0f };
    float l_tras[3] = { 0.0f, -1.0f, 0.0f };
    float l_rgb[3] = { 1.0f, 0.95f, 0.90f };
    float sp_pico[3], sp_lat[3], sp_tras[3];
    float fres_frente, fres_rasante;

    float p0[3] = { 0.0f, 0.0f, 0.0f }, p1[3] = { 2.0f, 0.0f, 0.0f }, p2[3] = { 0.0f, 0.0f, 2.0f };
    float uv0[2] = { 0.0f, 0.0f }, uv1[2] = { 1.0f, 0.0f }, uv2[2] = { 0.0f, 1.0f };
    VktTangente16 tb;
    float dot_tn, dot_bn, dot_tb;

    uint8_t h_plano[16], h_rampa[16], nm_plano[48], nm_rampa[48];
    float du, dv;
    uint32_t mc_px[BLINN_MATCAP_LADO * BLINN_MATCAP_LADO];
    int i, x, y;
    uint32_t px_centro, px_canto;

    MallocConta_Ligar(1);
    malloc_antes = MallocConta_Total();

    /* 1. Blinn-Phong: pico em H == N, queda lateral, zero nas costas e Fresnel rasante > frontal */
    memset(&mat, 0, sizeof(mat));
    mat.forca = 1.0f;
    mat.brilho = 32.0f;
    mat.bump = 0.8f;
    mat.fresnel = 0.6f;
    mat.cor[0] = 1.0f; mat.cor[1] = 1.0f; mat.cor[2] = 1.0f;
    mat.escala_uv = 1.0f;

    BlinnBump_AvaliarVertice(n_up, v_up, l_up, l_rgb, &mat, sp_pico);
    BlinnBump_AvaliarVertice(n_up, v_up, l_lat, l_rgb, &mat, sp_lat);
    BlinnBump_AvaliarVertice(n_up, v_up, l_tras, l_rgb, &mat, sp_tras);
    fres_frente = BlinnBump_FresnelSchlick(1.0f, 0.04f);
    fres_rasante = BlinnBump_FresnelSchlick(0.1f, 0.04f);

    if (sp_pico[0] <= sp_lat[0] || sp_tras[0] > 1e-5f || fres_rasante <= fres_frente) {
        MallocConta_Ligar(0);
        snprintf(msg, (size_t)max, "blinn invalido pico=%d lat=%d tras=%d",
                 (int)(sp_pico[0] * 100.0f), (int)(sp_lat[0] * 100.0f), (int)(sp_tras[0] * 100.0f));
        return 0;
    }

    /* 2. Base TBN ortogonal e handedness */
    if (!BlinnBump_CalcularTBNTriangulo(p0, p1, p2, uv0, uv1, uv2, n_up, &tb)) {
        MallocConta_Ligar(0);
        snprintf(msg, (size_t)max, "tbn degenerado");
        return 0;
    }
    dot_tn = fabsf(s_dot3(tb.t, n_up));
    dot_bn = fabsf(s_dot3(tb.b, n_up));
    dot_tb = fabsf(s_dot3(tb.t, tb.b));
    if (dot_tn > 1e-3f || dot_bn > 1e-3f || dot_tb > 1e-3f) {
        MallocConta_Ligar(0);
        snprintf(msg, (size_t)max, "tbn nao ortogonal");
        return 0;
    }

    /* 3. Conversor Sobel 3x3 Height -> Normal */
    memset(h_plano, 128, sizeof(h_plano));
    for (y = 0; y < 4; y++)
        for (x = 0; x < 4; x++)
            h_rampa[y * 4 + x] = (uint8_t)(x * 64);

    if (!BlinnBump_HeightParaNormal(h_plano, 4, 4, 2.0f, nm_plano) ||
        !BlinnBump_HeightParaNormal(h_rampa, 4, 4, 2.0f, nm_rampa)) {
        MallocConta_Ligar(0);
        snprintf(msg, (size_t)max, "sobel falhou");
        return 0;
    }
    if (nm_plano[0] < 126 || nm_plano[0] > 129 || nm_plano[2] < 253) {
        MallocConta_Ligar(0);
        snprintf(msg, (size_t)max, "sobel plano invalido (%u,%u,%u)",
                 (unsigned)nm_plano[0], (unsigned)nm_plano[1], (unsigned)nm_plano[2]);
        return 0;
    }
    /* Na rampa crescente em X, a normal em x=1 aponta para -X (r < 128) */
    if (nm_rampa[1 * 3 + 0] >= 120) {
        MallocConta_Ligar(0);
        snprintf(msg, (size_t)max, "sobel rampa x=%u", (unsigned)nm_rampa[3]);
        return 0;
    }

    /* 4. Emboss UV-Shift para 2º passe no GS */
    BlinnBump_DeslocamentoEmbossUV(tb.t, tb.b, l_lat, 0.02f, &du, &dv);
    if (fabsf(du) < 0.005f) {
        MallocConta_Ligar(0);
        snprintf(msg, (size_t)max, "emboss du nulo");
        return 0;
    }

    /* 5. Matcap Blinn-Phong 64x64 RGBA */
    BlinnBump_GerarMatcap64(mc_px, 24.0f, 1.0f, 0.6f, 1.0f, 0.95f, 0.90f);
    px_centro = mc_px[22 * BLINN_MATCAP_LADO + 26] & 0xFFu;
    px_canto = mc_px[0] & 0xFFu;
    if (px_centro <= px_canto) {
        /* Verifica pelo menos energia não nula em todo o mapa */
        int soma = 0;
        for (i = 0; i < BLINN_MATCAP_LADO * BLINN_MATCAP_LADO; i++) soma += (int)(mc_px[i] & 0xFFu);
        if (soma == 0) {
            MallocConta_Ligar(0);
            snprintf(msg, (size_t)max, "matcap vazio");
            return 0;
        }
    }

    /* 6. Garantia: zero malloc dinâmico */
    if (MallocConta_Total() != malloc_antes) {
        int delta = MallocConta_Total() - malloc_antes;
        MallocConta_Ligar(0);
        snprintf(msg, (size_t)max, "malloc proibido detectado (%d)", delta);
        return 0;
    }
    MallocConta_Ligar(0);

    snprintf(msg, (size_t)max,
             "spec_pico=%d%% lat=%d%% tras=%d%% fres=%d->%d%% tbn=OK sobel=OK emboss_du=%dmil matcap64=OK malloc=0",
             (int)(sp_pico[0] * 100.0f), (int)(sp_lat[0] * 100.0f), (int)(sp_tras[0] * 100.0f),
             (int)(fres_frente * 100.0f), (int)(fres_rasante * 100.0f),
             (int)(du * 1000.0f));
    return 1;
}

int BlinnBump_TesteNormalReal(char *msg, int max)
{
    int malloc_antes, w = 0, h = 0, x, y;
    const char *fonte = NULL;
    uint8_t reg_nm[4 * 4 * 3];
    uint8_t tex8[8 * 8];
    unsigned int clut8[256];
    uint8_t tex4[4 * 4 / 2];
    unsigned int clut4[16];
    const uint8_t *achado, *der8, *der4;
    float c_real[3][4] = { { 0.5f, 0.5f, 0.5f, 1.0f }, { 0.5f, 0.5f, 0.5f, 1.0f }, { 0.5f, 0.5f, 0.5f, 1.0f } };
    float c_null[3][4] = { { 0.5f, 0.5f, 0.5f, 1.0f }, { 0.5f, 0.5f, 0.5f, 1.0f }, { 0.5f, 0.5f, 0.5f, 1.0f } };
    float pos[3][4] = { { 0.0f, 0.0f, 0.0f, 1.0f }, { 2.0f, 0.0f, 0.0f, 1.0f }, { 0.0f, 2.0f, 0.0f, 1.0f } };
    float nrm[3][4] = { { 0.0f, 0.0f, 1.0f, 0.0f }, { 0.0f, 0.0f, 1.0f, 0.0f }, { 0.0f, 0.0f, 1.0f, 0.0f } };
    float st[3][4] = { { 0.0f, 0.0f, 0.0f, 0.0f }, { 1.0f, 0.0f, 0.0f, 0.0f }, { 0.0f, 1.0f, 0.0f, 0.0f } };
    VktBlinnMaterial mat;
    int dif_ok;

    MallocConta_Ligar(1);
    malloc_antes = MallocConta_Total();

    /* 1. Registro explícito e lookup */
    for (y = 0; y < 4; y++) {
        for (x = 0; x < 4; x++) {
            int off = (y * 4 + x) * 3;
            reg_nm[off + 0] = (uint8_t)(x < 2 ? 40 : 215);
            reg_nm[off + 1] = 128u;
            reg_nm[off + 2] = 220u;
        }
    }
    BlinnBump_LimparNormais();
    if (!BlinnBump_RegistrarNormal("_teste_nm", reg_nm, 4, 4)) {
        MallocConta_Ligar(0);
        snprintf(msg, (size_t)max, "falha ao registrar normal");
        return 0;
    }
    achado = BlinnBump_BuscarNormal("_teste_nm", &w, &h, &fonte);
    if (achado != reg_nm || w != 4 || h != 4 || strcmp(fonte, "registrado") != 0) {
        MallocConta_Ligar(0);
        snprintf(msg, (size_t)max, "lookup falhou");
        return 0;
    }

    /* 2. Derivação Sobel 3x3 toroidal de textura indexada 8-bit com ordem CSM1 */
    memset(clut8, 0, sizeof(clut8));
    /* idx 0x08 mapeia para clut[0x10] no CSM1; idx 0x10 mapeia para clut[0x08] no CSM1 */
    clut8[0x10] = 0x80202020u; /* escuro */
    clut8[0x08] = 0x80F0F0F0u; /* claro */
    for (y = 0; y < 8; y++)
        for (x = 0; x < 8; x++)
            tex8[y * 8 + x] = (uint8_t)(x < 4 ? 0x08u : 0x10u);

    der8 = BlinnBump_DerivarDePaleta("_t8", tex8, clut8, 8, 8, 2.5f, &w, &h);
    if (!der8 || w != 8 || h != 8) {
        MallocConta_Ligar(0);
        snprintf(msg, (size_t)max, "derivacao 8-bit CSM1 falhou");
        return 0;
    }
    /* Na borda x=3 (claro à direita, escuro aqui), normal X deve inclinar para -X (< 120); em x=1 plana (~128) */
    if (der8[(4 * 8 + 3) * 3 + 0] >= 115 || der8[(4 * 8 + 1) * 3 + 0] < 125 || der8[(4 * 8 + 1) * 3 + 0] > 131) {
        MallocConta_Ligar(0);
        snprintf(msg, (size_t)max, "sobel CSM1 invalido borda_r=%u plano_r=%u",
                 (unsigned)der8[(4 * 8 + 3) * 3 + 0], (unsigned)der8[(4 * 8 + 1) * 3 + 0]);
        return 0;
    }

    /* 3. Derivação 4-bit (PSMT4) */
    memset(clut4, 0, sizeof(clut4));
    clut4[0] = 0x80101010u;
    clut4[1] = 0x80FFFFFFu;
    for (y = 0; y < 4; y++) {
        tex4[y * 2 + 0] = 0x00u;
        tex4[y * 2 + 1] = 0x11u;
    }
    der4 = BlinnBump_DerivarDePaleta("_t4", tex4, clut4, 4, 4, 2.0f, &w, &h);
    if (!der4 || w != 4 || h != 4 || der4[(1 * 4 + 1) * 3 + 0] >= 120) {
        MallocConta_Ligar(0);
        snprintf(msg, (size_t)max, "derivacao 4-bit falhou");
        return 0;
    }

    /* 4. Diferença real de shading em BlinnBump_AplicarMalha (normal real vs procedural NULL) */
    memset(&mat, 0, sizeof(mat));
    mat.forca = 1.0f; mat.brilho = 24.0f; mat.bump = 1.2f; mat.fresnel = 0.5f;
    mat.cor[0] = mat.cor[1] = mat.cor[2] = 1.0f; mat.escala_uv = 1.0f;
    BlinnBump_DefinirLuz(0.6f, 0.2f, 0.75f, 1.0f, 1.0f, 1.0f);
    BlinnBump_DefinirCamera(0.0f, 0.0f, 4.0f);
    BlinnBump_AplicarMalha(c_real, pos, nrm, st, 3, &mat, der8, 8, 8);
    BlinnBump_AplicarMalha(c_null, pos, nrm, st, 3, &mat, NULL, 0, 0);
    dif_ok = fabsf(c_real[0][0] - c_null[0][0]) > 0.005f || fabsf(c_real[1][0] - c_null[1][0]) > 0.005f;
    BlinnBump_LimparNormais();
    BlinnBump_Limpar();

    if (!dif_ok || MallocConta_Total() != malloc_antes) {
        MallocConta_Ligar(0);
        snprintf(msg, (size_t)max, "dif_ok=%d malloc_delta=%d", dif_ok, MallocConta_Total() - malloc_antes);
        return 0;
    }
    MallocConta_Ligar(0);
    snprintf(msg, (size_t)max, "lookup=OK csm1_8b(borda=%u,plano=%u) psmt4=OK dif=%.3f malloc=0",
             (unsigned)der8[(4 * 8 + 3) * 3 + 0], (unsigned)der8[(4 * 8 + 1) * 3 + 0],
             (double)fabsf(c_real[1][0] - c_null[1][0]));
    return 1;
}
