#include "ps2_hw_opt.h"

#include <stdio.h>
#include <string.h>

#ifdef _EE
#include <gs_gp.h>
#include <gif_tags.h>
#endif

/* ------------------------------------------------------------------ 1) Scratchpad RAM 16 KB */

#ifdef _EE
static uint8_t *const s_spr_base = (uint8_t *)PS2_SPR_ADDR;
#else
static uint8_t s_spr_host[PS2_SPR_CAP_BYTES] __attribute__((aligned(64)));
static uint8_t *const s_spr_base = s_spr_host;
#endif

static uint32_t s_spr_off;
static uint32_t s_spr_pico;

static uint32_t align_up_u32(uint32_t v, uint32_t a)
{
    uint32_t m = a - 1u;
    return (v + m) & ~m;
}

void Ps2Spr_Reset(void)
{
    s_spr_off = 0u;
}

void *Ps2Spr_Alloc(uint32_t bytes, uint32_t align)
{
    if (bytes == 0u) return NULL;
    /* exige potencia de 2 (0 usa alinhamento padrao DMA de 16 bytes) */
    if (align == 0u) align = 16u;
    if ((align & (align - 1u)) != 0u) return NULL;
    if (align < 16u) align = 16u;

    uint32_t off = align_up_u32(s_spr_off, align);
    if (off >= PS2_SPR_CAP_BYTES || bytes > PS2_SPR_CAP_BYTES - off) {
        return NULL;
    }
    void *p = (void *)(s_spr_base + off);
    s_spr_off = off + bytes;
    if (s_spr_off > s_spr_pico) s_spr_pico = s_spr_off;
    return p;
}

void Ps2Spr_Stats(uint32_t *out_usado, uint32_t *out_pico, uint32_t *out_cap)
{
    if (out_usado) *out_usado = s_spr_off;
    if (out_pico)  *out_pico = s_spr_pico;
    if (out_cap)   *out_cap = PS2_SPR_CAP_BYTES;
}

/* ------------------------------------------------------------------ 2) Batch VU0 macro-mode SIMD */

#ifdef _EE
static inline float vu0_dist_sq_xyz(const float cam[4], const float sph[4])
{
    float d[4] __attribute__((aligned(16)));
    __asm__ __volatile__(
        "lqc2 $vf1, 0x00(%1)\n"
        "lqc2 $vf2, 0x00(%2)\n"
        "vsub.xyz $vf3, $vf2, $vf1\n"
        "vmul.xyz $vf4, $vf3, $vf3\n"
        "sqc2 $vf4, 0x00(%0)\n"
        : : "r"(d), "r"(cam), "r"(sph) : "memory");
    return d[0] + d[1] + d[2];
}
#endif

void Ps2Hw_DistSqLote(const float cam[3], const float (*esferas)[4], int n, float *out_dist_sq)
{
    if (!cam || !esferas || !out_dist_sq || n <= 0) return;
#ifdef _EE
    float c4[4] __attribute__((aligned(16))) = { cam[0], cam[1], cam[2], 0.0f };
    for (int i = 0; i < n; i++) {
        out_dist_sq[i] = vu0_dist_sq_xyz(c4, esferas[i]);
    }
#else
    float cx = cam[0], cy = cam[1], cz = cam[2];
    for (int i = 0; i < n; i++) {
        float dx = esferas[i][0] - cx;
        float dy = esferas[i][1] - cy;
        float dz = esferas[i][2] - cz;
        out_dist_sq[i] = dx * dx + dy * dy + dz * dz;
    }
#endif
}

int Ps2Hw_CullEsferasLote(const float cam[3], float max_dist, const float (*esferas)[4], int n,
                          int *out_idx, int max_out)
{
    if (!cam || !esferas || n <= 0 || max_dist < 0.0f) return 0;
    int vis = 0;
    int tem_out = (out_idx != NULL && max_out > 0);
#ifdef _EE
    float c4[4] __attribute__((aligned(16))) = { cam[0], cam[1], cam[2], 0.0f };
#else
    float cx = cam[0], cy = cam[1], cz = cam[2];
#endif
    for (int i = 0; i < n; i++) {
        float r = esferas[i][3] > 0.0f ? esferas[i][3] : 0.0f;
        float lim = max_dist + r;
        float d2;
#ifdef _EE
        d2 = vu0_dist_sq_xyz(c4, esferas[i]);
#else
        float dx = esferas[i][0] - cx;
        float dy = esferas[i][1] - cy;
        float dz = esferas[i][2] - cz;
        d2 = dx * dx + dy * dy + dz * dz;
#endif
        if (d2 <= lim * lim) {
            if (tem_out && vis < max_out) out_idx[vis] = i;
            vis++;
        }
    }
    return vis;
}

/* ------------------------------------------------------------------ 3) Field Rendering (640x224 em 480i) */

static int s_field_on;
static int s_field_par;
static int s_letterbox_px;

void Ps2Hw_Iniciar(void)
{
    s_spr_off = 0u;
    s_spr_pico = 0u;
    s_field_par = 0;
    s_letterbox_px = 0;
#ifdef PS2_FIELD_RENDER
    s_field_on = 1;
#else
    s_field_on = 0;
#endif
}

void Ps2Hw_Letterbox(int linhas_barra)
{
    if (linhas_barra < 0) linhas_barra = 0;
    if (linhas_barra > 96) linhas_barra = 96;
    s_letterbox_px = linhas_barra;
}

int Ps2Hw_LetterboxAtual(void)
{
    return s_letterbox_px;
}

void Ps2Hw_FieldRender(int ligar)
{
    s_field_on = ligar ? 1 : 0;
}

int Ps2Hw_FieldAtivo(void)
{
    return s_field_on;
}

int Ps2Hw_FieldParidade(void)
{
    return s_field_par;
}

void Ps2Hw_FieldAlternar(void)
{
    s_field_par ^= 1;
}

#ifdef _EE
static inline qword_t *hw_ad(qword_t *q, u64 v, u64 r)
{
    q->dw[0] = v;
    q->dw[1] = r;
    return q + 1;
}

qword_t *Ps2Hw_FieldAplicar(qword_t *q, const framebuffer_t *frame)
{
    if ((!s_field_on && s_letterbox_px <= 0) || !frame) return q;
    int w = (int)frame->width;
    int h = (int)frame->height;
    /* Field 480i sem piscar: alterna offset vertical em +0,5 px (8 em 1/16 px) + letterbox opcional via SCISSOR. */
    int ox = (2048 - w / 2) << 4;
    int oy = ((2048 - h / 2) << 4) + (s_field_on && s_field_par ? 8 : 0);
    int bar = s_letterbox_px;
    if (bar * 2 >= h) bar = h / 4;
    int y0 = bar;
    int y1 = h - 1 - bar;

    qword_t *tag = q++;
    q = hw_ad(q, GS_SET_XYOFFSET(ox, oy), GS_REG_XYOFFSET_1);
    q = hw_ad(q, GS_SET_SCISSOR(0, w - 1, y0, y1), GS_REG_SCISSOR_1);
    tag->dw[0] = GIF_SET_TAG(2, 0, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    if (s_field_on) Ps2Hw_FieldAlternar();
    return q;
}

qword_t *Ps2Hw_FieldRestaurar(qword_t *q, const framebuffer_t *frame)
{
    if ((!s_field_on && s_letterbox_px <= 0) || !frame) return q;
    int w = (int)frame->width;
    int h = (int)frame->height;
    int ox = (2048 - w / 2) << 4;
    int oy = (2048 - h / 2) << 4;
    qword_t *tag = q++;
    q = hw_ad(q, GS_SET_XYOFFSET(ox, oy), GS_REG_XYOFFSET_1);
    q = hw_ad(q, GS_SET_SCISSOR(0, w - 1, 0, h - 1), GS_REG_SCISSOR_1);
    tag->dw[0] = GIF_SET_TAG(2, 0, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    return q;
}
#endif

/* ------------------------------------------------------------------ 4) Orcamento de eDRAM (Z-buffer) */

uint32_t Ps2Hw_ZBudgetBytes(int largura, int altura, int zsm)
{
    if (largura <= 0 || altura <= 0) return 0u;
    uint32_t px = (uint32_t)largura * (uint32_t)altura;
    if (zsm == PS2_ZSM_16) return px * 2u;
    return px * 4u; /* PSMZ32 e PSMZ24 ocupam 4 bytes/pixel no GS (PSMZ24 libera 8 bits superiores) */
}

int Ps2Hw_ZCompativelFundo(int zsm)
{
    /* fundo.c exige Z 32-bit para o Z pre-renderizado (.FND) */
    return zsm == PS2_ZSM_32 ? 1 : 0;
}

/* ------------------------------------------------------------------ Autoteste HWOPTTEST */

int Ps2Hw_Teste(char *msg, int max)
{
    int bad = 0;

    /* 1) Scratchpad 16 KB: alinhamento 16B, overflow recusado e reset */
    Ps2Spr_Reset();
    void *p1 = Ps2Spr_Alloc(128u, 16u);
    void *p2 = Ps2Spr_Alloc(64u, 64u);
    void *p_over = Ps2Spr_Alloc(PS2_SPR_CAP_BYTES + 16u, 16u);
    void *p_bad_align = Ps2Spr_Alloc(16u, 12u);
    uint32_t usado = 0u, pico = 0u, cap = 0u;
    Ps2Spr_Stats(&usado, &pico, &cap);
    int ok_spr = (p1 != NULL && p2 != NULL && p_over == NULL && p_bad_align == NULL &&
                  (((uintptr_t)p1 & 15u) == 0u) && (((uintptr_t)p2 & 63u) == 0u) &&
                  cap == PS2_SPR_CAP_BYTES && pico >= 192u);
    if (!ok_spr) bad++;

    /* 2) VU0 macro-mode vs referencia C99 */
    static const float esf[4][4] __attribute__((aligned(16))) = {
        {  3.0f, 0.0f,  4.0f, 0.5f }, /* dist=5.0 -> dentro (<= 6.0 + 0.5) */
        { 10.0f, 0.0f,  0.0f, 1.0f }, /* dist=10.0 -> fora (> 6.0 + 1.0) */
        {  0.0f, 0.0f, -6.4f, 0.5f }, /* dist=6.4 -> dentro por causa do raio */
        {  0.0f, 8.0f,  0.0f, 0.2f }, /* dist=8.0 -> fora */
    };
    const float cam[3] = { 0.0f, 0.0f, 0.0f };
    float d2[4] = { 0.0f, 0.0f, 0.0f, 0.0f };
    int idx[4] = { -1, -1, -1, -1 };
    Ps2Hw_DistSqLote(cam, esf, 4, d2);
    int nvis = Ps2Hw_CullEsferasLote(cam, 6.0f, esf, 4, idx, 4);
    float err = d2[0] - 25.0f;
    if (err < 0.0f) err = -err;
    int ok_vu0 = (err < 0.001f && nvis == 2 && idx[0] == 0 && idx[1] == 2);
    if (!ok_vu0) bad++;

    /* 3) Field Rendering toggle + paridade + letterbox GS clamp */
    int prev_field = Ps2Hw_FieldAtivo();
    int prev_lb = Ps2Hw_LetterboxAtual();
    Ps2Hw_FieldRender(1);
    int par0 = Ps2Hw_FieldParidade();
    Ps2Hw_FieldAlternar();
    int par1 = Ps2Hw_FieldParidade();
    Ps2Hw_Letterbox(32);
    int ok_lb = (Ps2Hw_LetterboxAtual() == 32);
    Ps2Hw_Letterbox(999);
    ok_lb = ok_lb && (Ps2Hw_LetterboxAtual() == 96);
    int ok_field = (Ps2Hw_FieldAtivo() == 1 && par0 != par1 && ok_lb);
    if (!ok_field) bad++;
    Ps2Hw_FieldRender(prev_field);
    Ps2Hw_Letterbox(prev_lb);

    /* 4) Orcamento Z-buffer 640x448 */
    uint32_t z32 = Ps2Hw_ZBudgetBytes(640, 448, PS2_ZSM_32);
    uint32_t z16 = Ps2Hw_ZBudgetBytes(640, 448, PS2_ZSM_16);
    uint32_t econ = z32 - z16;
    int ok_z = (z32 == 1146880u && z16 == 573440u && econ == 573440u &&
                Ps2Hw_ZCompativelFundo(PS2_ZSM_32) == 1 &&
                Ps2Hw_ZCompativelFundo(PS2_ZSM_16) == 0);
    if (!ok_z) bad++;

    Ps2Spr_Reset();
    if (msg) {
        snprintf(msg, (size_t)max, "spr=%d(%u/%uB) vu0=%d(vis=%d) field=%d z_econ=%uKB(ok=%d)",
                 ok_spr, (unsigned)pico, (unsigned)cap, ok_vu0, nvis, ok_field,
                 (unsigned)(econ / 1024u), ok_z);
    }
    return bad == 0;
}
