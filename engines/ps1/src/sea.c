#include "ps1_libgte.h" /* antes de tudo: o NormalClip dele, não o do psxgte.h */
#include "sea.h"
#include <psxgpu.h>
#include <inline_c.h>
#include <stdio.h>
#include <string.h>
#include "ps1_profiler.h"
#include "screen.h"
#include "atmosphere.h"
#include "collision.h"

#define L 32
#define M (L - 1)
#define TEXEL 128           /* unidades por texel (12,5 cm): a textura repete a cada 4 m */
#define TILE 1024           /* a placa da grade (1 m = 8 texels) */
#define GRID 12             /* placas de lado (12 m), com o meio 5 m à frente da câmera */
#define FAIXA 64            /* a borda da espuma no xadrez de Bayer (larga: o pontilhado fino dos GIFs) */
#define ALVO 25             /* % de espuma (a média dos GIFs do usuário: 25,4%) */
#define VRAM_X0 800         /* as duas áreas da textura (8 x 32 unidades cada, 4 bits) e a paleta, na página 768,256 */
#define VRAM_X1 808
#define VRAM_Y 400
#define CLUT_X 800
#define CLUT_Y 440

static int16_t s_onda[2][L * L];
static int s_atual;
static uint8_t s_ch[2][8 * 8];
static uint32_t s_seed = 0x5EA5EA01u, s_quadro, s_foam10;
static int32_t s_desl_x, s_desl_z, s_resto_x, s_resto_z; /* o deslizamento em unidades e o resto da divisão por 60 */
static int s_slot, s_pingos = 1;
static const RoomDefinition *s_room;
static int16_t s_area[4], s_level, s_bits, s_corr[2];
static uint8_t s_tex[2][L * L / 2] __attribute__((aligned(4)));

/* as paletas (15 bits, 0xBGR; nenhuma cor 0x0000, que é a transparente da GPU): 0 o vale, 1 o meio, 2 a crista, 3 a espuma */
#define RGB15(r, g, b) (uint16_t)(((b) >> 3) << 10 | ((g) >> 3) << 5 | ((r) >> 3))
static const uint16_t c_pal[2][4] = {
    { RGB15(0x14, 0x2c, 0x50), RGB15(0x1c, 0x38, 0x60), RGB15(0x2c, 0x4c, 0x78), RGB15(0x84, 0x98, 0xa8) }, /* azul escuro */
    { RGB15(0x10, 0x70, 0x88), RGB15(0x18, 0x84, 0x9c), RGB15(0x30, 0xa0, 0xb4), RGB15(0xc8, 0xe4, 0xe8) }, /* ciano */
};
static const uint8_t c_bayer[4][4] = { { 0, 8, 2, 10 }, { 12, 4, 14, 6 }, { 3, 11, 1, 9 }, { 15, 7, 13, 5 } };

static uint32_t rnd(void) {
    s_seed = s_seed * 1103515245u + 12345u;
    return s_seed >> 16;
}

static void novas_chaves(void) {
    memcpy(s_ch[0], s_ch[1], sizeof s_ch[0]);
    for (int i = 0; i < 64; i++) s_ch[1][i] = (uint8_t)rnd();
}

static void reiniciar(void) {
    memset(s_onda, 0, sizeof s_onda);
    s_atual = 0;
    s_quadro = 0;
    s_desl_x = s_desl_z = s_resto_x = s_resto_z = 0;
    novas_chaves();
    novas_chaves();
}

static void enviar_paleta(void) {
    static uint16_t clut[16] __attribute__((aligned(4)));
    const uint16_t *p = c_pal[(s_bits & 1) ? 1 : 0];
    for (int i = 0; i < 16; i++) clut[i] = p[i < 4 ? i : 0];
    RECT r = { CLUT_X, CLUT_Y, 16, 1 };
    LoadImage(&r, (const uint32_t *)clut);
}

void Sea_SetRoom(const RoomDefinition *room) {
    s_room = room;
    if (!room || !(room->sea[5] & 0x80)) {
        s_bits = 0;
        return;
    }
    for (int i = 0; i < 4; i++) s_area[i] = room->sea[i];
    s_level = room->sea[4];
    s_bits = room->sea[5];
    s_corr[0] = room->sea[6];
    s_corr[1] = room->sea[7];
    reiniciar();
    enviar_paleta();
}

int Sea_Active(void) { return (s_bits & 0x80) != 0; }
int32_t Sea_Level(void) { return s_level; }
uint32_t Sea_FoamPct10(void) { return s_foam10; }

int Sea_Inside(int32_t x, int32_t z) {
    return Sea_Active() && x >= s_area[0] && x <= s_area[2] && z >= s_area[1] && z <= s_area[3];
}

static int celula(int32_t v, int32_t desl) { return (int)(((v >> 7) + (desl >> 7)) & M); } /* >> 7 = / TEXEL */

void Sea_Splash(int32_t x, int32_t z, int32_t forca) {
    int cx = celula(x, s_desl_x), cy = celula(z, s_desl_z);
    int16_t *cur = s_onda[s_atual];
    for (int j = -1; j <= 1; j++)
        for (int i = -1; i <= 1; i++) {
            int k = ((cy + j) & M) * L + ((cx + i) & M);
            int32_t v = cur[k] + forca;
            cur[k] = (int16_t)(v > 8000 ? 8000 : v < -8000 ? -8000 : v);
        }
}

int32_t Sea_Wave(int32_t x, int32_t z) {
    int32_t v = s_onda[s_atual][celula(z, s_desl_z) * L + celula(x, s_desl_x)];
    v = v * 1024 / 2000;
    return v > 1024 ? 1024 : v < -1024 ? -1024 : v;
}

/* ------------------------------------------------------------------ AQ10: o jogador na água */
#define BOIA 1331      /* 1,3 m: o empuxo empata com a gravidade */
#define CABECA 1690    /* 1,65 m: a cabeça embaixo */
#define FUNDO_SEM 2048 /* sem chão embaixo: o fundo 2 m abaixo do nível */
#define GRAV8 (3 * 256) /* o GRAVITY do collision.h (3 unidades por passo²) em Q8 */
static int32_t s_vy8;        /* a velocidade vertical na água (unidades por passo, Q8; + = para baixo) */
static int32_t s_folego = 65536;
static int s_submerso, s_dentro, s_nado; /* s_nado: o passo de antes foi o da água */

static int32_t superficie(int32_t x, int32_t z) { return s_level - ((Sea_Wave(x, z) * 150) >> 10); } /* a onda até 15 cm */

int32_t Sea_WalkQ8(int32_t x, int32_t z, int32_t foot_y) {
    if (!Sea_Inside(x, z)) return 256;
    int32_t i = foot_y - superficie(x, z);
    if (i <= 0) return 256;
    return 256 - 128 * (i > BOIA ? BOIA : i) / BOIA;
}

int Sea_Submerged(void) { return s_submerso; }
int Sea_Drowning(void) { return s_submerso && s_folego <= 0; }

int Sea_Swim(const RoomDefinition *room, int32_t x, int32_t z, int32_t *foot_y, int32_t *fall, int dive) {
    if (!Sea_Inside(x, z)) {
        s_dentro = s_submerso = s_nado = 0;
        s_folego = s_folego + 364 > 65536 ? 65536 : s_folego + 364;
        return 0;
    }
    int32_t s = superficie(x, z), i = *foot_y - s, g;
    int chao = room && Collision_GroundY(room, x, z, *foot_y, &g);
    if (i <= 0 && chao) { /* em cima do cais ou da areia: o passo de sempre */
        s_dentro = s_submerso = s_nado = 0;
        s_folego = s_folego + 364 > 65536 ? 65536 : s_folego + 364;
        return 0;
    }
    if (!chao || g > s_level + FUNDO_SEM) g = s_level + FUNDO_SEM;
    if (!s_nado) s_vy8 = *fall * 256; /* o passo de antes era o de sempre: a queda continua com a velocidade dele */
    if (!s_dentro && i > 0 && s_vy8 > 8 * 256) Sea_Splash(x, z, 2000); /* o espirro de quem cai na água */
    s_nado = 1;
    s_dentro = i > 0;
    s_vy8 += GRAV8;
    if (i > 0) {
        int32_t emp = i * 256 / BOIA;
        if (emp > 410) emp = 410; /* 1,6 G */
        s_vy8 -= 3 * emp;
        if (dive) s_vy8 += GRAV8 * 3 / 2;
        s_vy8 -= (s_vy8 * 13) >> 8; /* a resistência: ~3 por segundo */
    }
    *foot_y += (s_vy8 + 128) >> 8; /* arredondado: o >> sozinho puxaria 1 unidade para cima a cada passo */
    if (*foot_y >= g) {
        *foot_y = g;
        if (s_vy8 > 0) s_vy8 = 0;
    }
    *fall = 0;
    i = *foot_y - s;
    s_submerso = i > CABECA;
    s_folego += s_submerso ? -73 : 364; /* 15 s embaixo, 3 s para voltar (60 passos por segundo) */
    s_folego = s_folego < 0 ? 0 : s_folego > 65536 ? 65536 : s_folego;
    return 1;
}

static int suave(int t) { return (t * t * (768 - 2 * t)) >> 16; } /* 3t^2 - 2t^3 em 0..256 */

/* a 1ª metade do passo da água: a onda, as chaves, as manchas, a correnteza, a soma e o limiar da espuma (~25%) */
static uint16_t s_soma[L * L];
static int s_lim;
static int16_t s_mancha[16 * 16]; /* as manchas em meia resolução (16 x 16, um valor para 2 x 2 texels) */
static void passo_onda(uint32_t vblanks) {
    int16_t *cur = s_onda[s_atual], *old = s_onda[s_atual ^ 1];
    for (int y = 0; y < L; y++) {
        const int16_t *cima = cur + ((y - 1) & M) * L, *baixo = cur + ((y + 1) & M) * L, *lin = cur + y * L;
        int16_t *o = old + y * L;
        for (int x = 0; x < L; x++) {
            int32_t v = ((lin[(x - 1) & M] + lin[(x + 1) & M] + cima[x] + baixo[x]) >> 1) - o[x];
            v -= v >> 5;
            o[x] = (int16_t)(v > 8000 ? 8000 : v < -8000 ? -8000 : v);
        }
    }
    s_atual ^= 1;
    cur = s_onda[s_atual];
    if (s_pingos)
        for (int k = 0; k < 2; k++) {
            uint32_t r = rnd();
            int f = 300 + (int)(rnd() % 700);
            cur[r & (L * L - 1)] = (int16_t)((r & 0x8000) ? f : -f);
        }
    /* as chaves trocam a cada ~0,7 s (40 vblanks), contadas em vblanks (a textura é refeita em quadros alternados) */
    int fase = (int)(s_quadro % 40u);
    if (fase < (int)vblanks) novas_chaves();
    int t = suave(fase * 256 / 40), ch[64];
    for (int i = 0; i < 64; i++) ch[i] = s_ch[0][i] + (((s_ch[1][i] - s_ch[0][i]) * t) >> 8);
    s_quadro += vblanks;
    /* as manchas em meia resolução (16 x 16, um valor para 2 x 2 texels): 4 vezes menos contas na CPU */
    int16_t *mancha = s_mancha;
    for (int y = 0; y < 16; y++)
        for (int x = 0; x < 16; x++) {
            int cx = x >> 1, cy = y >> 1, fx = (x & 1) * 128, fy = (y & 1) * 128, x1 = (cx + 1) & 7, y1 = (cy + 1) & 7;
            int a = ch[cy * 8 + cx] + (((ch[cy * 8 + x1] - ch[cy * 8 + cx]) * fx) >> 8);
            int b = ch[y1 * 8 + cx] + (((ch[y1 * 8 + x1] - ch[y1 * 8 + cx]) * fx) >> 8);
            mancha[y * 16 + x] = (int16_t)(a + (((b - a) * fy) >> 8));
        }
    /* a correnteza: unidades por segundo, 60 vblanks por segundo */
    s_resto_x += s_corr[0] * (int32_t)vblanks;
    s_resto_z += s_corr[1] * (int32_t)vblanks;
    s_desl_x += s_resto_x / 60;
    s_desl_z += s_resto_z / 60;
    s_resto_x %= 60;
    s_resto_z %= 60;
}

/* a 2ª parte: a soma em 0..511 (as manchas e a onda; o bit 0x8000 marca a crista), o histograma e o limiar */
static void passo_soma(void) {
    const int16_t *cur = s_onda[s_atual], *mancha = s_mancha;
    int ox = s_desl_x >> 7, oz = s_desl_z >> 7;
    static uint16_t hist[512];
    memset(hist, 0, sizeof hist);
    for (int y = 0; y < L; y++) {
        const int gy = (y + oz) & M;
        const int16_t *lin = cur + gy * L, *mlin = mancha + (gy >> 1) * 16;
        uint16_t *sl = s_soma + y * L;
        for (int x = 0; x < L; x++) {
            int gx = (x + ox) & M, ov = lin[gx], on = ov >> 4;
            on = on > 96 ? 96 : on < -96 ? -96 : on;
            int s = 128 + mlin[gx >> 1] + on;
            s = s < 0 ? 0 : s > 511 ? 511 : s;
            hist[s]++;
            sl[x] = (uint16_t)(s | (ov > 600 ? 0x8000 : 0));
        }
    }
    /* de cima para baixo: o que fica acima do limiar conta inteiro e a faixa de Bayer [lim - FAIXA, lim) um pouco abaixo
     * da metade */
    /* a faixa: o valor s vira espuma em (s - base) / FAIXA dos texels (os do Bayer abaixo); a soma pesada T = soma de
     * hist[s] * (s - base) e a contagem C da faixa andam juntas quando o limiar desce um (sem laço dentro do laço: o PS1) */
    int alvo = L * L * ALVO / 100, lim = 511, acum = hist[511], base = lim - FAIXA;
    int32_t T = 0, C = 0;
    for (int s = base; s < lim; s++) {
        T += hist[s] * (s - base);
        C += hist[s];
    }
    while (lim > FAIXA && acum + T / FAIXA < alvo) {
        int32_t h = hist[lim - 1];
        C = C - h + hist[base - 1];
        T = T - h * (FAIXA - 1) - hist[base - 1] + C;
        lim--;
        base--;
        acum += h;
    }
    s_lim = lim;
}

/* a 2ª metade: a cor de cada texel pela soma e pelo limiar (dois texels por byte) */
static void cores(uint8_t *dest) {
    const int lim = s_lim, base = lim - FAIXA, meio = lim - FAIXA - 40, espuma = (s_bits & 2) == 0;
    int n = 0;
    for (int y = 0; y < L; y++) {
        const uint16_t *sl = s_soma + y * L;
        const uint8_t *by = c_bayer[y & 3];
        uint8_t *d = dest + y * (L / 2);
        for (int x = 0; x < L; x += 2) {
            int c2[2];
            for (int e = 0; e < 2; e++) {
                int v = sl[x + e], s = v & 0x1FF;
                if (espuma && (s >= lim || (s >= base && ((s - base) << 4) > by[(x + e) & 3] * FAIXA))) {
                    c2[e] = 3;
                    n++;
                } else
                    c2[e] = (v & 0x8000) ? 2 : s >= meio ? 1 : 0;
            }
            d[x >> 1] = (uint8_t)(c2[0] | (c2[1] << 4));
        }
    }
    s_foam10 = (uint32_t)(n * 1000 / (L * L));
}

static void passo(uint32_t vblanks, uint8_t *dest) {
    passo_onda(vblanks);
    passo_soma();
    cores(dest);
}

void Sea_Step(uint32_t vblanks) {
    if (Sea_Active()) passo(vblanks ? vblanks : 1, s_tex[s_slot]);
}

/* projeta um ponto relativo à câmera: 1 = na frente e dentro dos limites da GPU */
static int projeta(int32_t x, int32_t y, int32_t z, int16_t *sx, int16_t *sy, uint32_t *otz, CVECTOR *cor) {
    SVECTOR v = { (int16_t)x, (int16_t)y, (int16_t)z, 0 };
    long sxy = 0, p = 0, flag = 0;
    long oz = RotTransPers(&v, &sxy, &p, &flag);
    if (flag & (1u << 17 | 1u << 18)) return 0; /* atrás ou perto demais da câmera */
    *sx = (int16_t)(sxy & 0xFFFF);
    *sy = (int16_t)(sxy >> 16);
    if (*sx < -900 || *sx > 900 + SCREEN_W || *sy < -900 || *sy > 900 + SCREEN_H) return 0;
    static const CVECTOR branco = { 128, 128, 128, 0 };
    Atmosphere_FogColor(&branco, cor);
    *otz = (uint32_t)oz;
    return 1;
}

uint32_t Sea_Draw(const MATRIX *view, uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size,
                  uint32_t vblanks) {
    if (!Sea_Active() || !view) return 0;
    /* a textura é refeita em três quadros (10 por segundo a 30 fps): a onda, a soma e o limiar, as cores e o envio (cada
     * quadro paga um terço); os vblanks somados: o mar anda no mesmo tempo */
    static uint32_t s_pend, s_vez;
    s_pend += vblanks ? vblanks : 1;
    uint32_t fase = s_vez++ % 3u;
    if (fase == 0u) {
        passo_onda(s_pend);
        s_pend = 0;
    } else if (fase == 1u)
        passo_soma();
    else {
        s_slot ^= 1;
        cores(s_tex[s_slot]);
        RECT tr = { (int16_t)(s_slot ? VRAM_X1 : VRAM_X0), VRAM_Y, L / 4, L };
        LoadImage(&tr, (const uint32_t *)s_tex[s_slot]);
    }
    /* a câmera no mundo: c = -Rᵀ·t; os pontos vão relativos a ela */
    const int32_t cx = -(((int32_t)view->m[0][0] * view->t[0] + (int32_t)view->m[1][0] * view->t[1] + (int32_t)view->m[2][0] * view->t[2]) >> 12);
    const int32_t cy = -(((int32_t)view->m[0][1] * view->t[0] + (int32_t)view->m[1][1] * view->t[1] + (int32_t)view->m[2][1] * view->t[2]) >> 12);
    const int32_t cz = -(((int32_t)view->m[0][2] * view->t[0] + (int32_t)view->m[1][2] * view->t[1] + (int32_t)view->m[2][2] * view->t[2]) >> 12);
    MATRIX m = *view;
    m.t[0] = m.t[1] = m.t[2] = 0;
    Screen_SetGteMatrix(&m);
    /* a grade de placas de 1 m com o meio 5 m à frente da câmera (a linha 3 da vista é a frente dela no mundo; centrada
     * na câmera, metade dos pontos ficava atrás dela), recortada pela área */
    const int32_t fx = cx + ((view->m[2][0] * 5) >> 2), fz = cz + ((view->m[2][2] * 5) >> 2); /* 5 m = 5120 = 4096 * 5 / 4 */
    int32_t i0 = (fx >> 10) - GRID / 2, j0 = (fz >> 10) - GRID / 2;
    static int16_t px[GRID + 1][GRID + 1], py[GRID + 1][GRID + 1];
    static uint32_t pz[GRID + 1][GRID + 1];
    static CVECTOR pc[GRID + 1][GRID + 1];
    static uint8_t ok[GRID + 1][GRID + 1];
    const int32_t dy = s_level - cy;
    for (int j = 0; j <= GRID; j++)
        for (int i = 0; i <= GRID; i++) {
            int32_t x = (i0 + i) * TILE, z = (j0 + j) * TILE;
            x = x < s_area[0] ? s_area[0] : x > s_area[2] ? s_area[2] : x;
            z = z < s_area[1] ? s_area[1] : z > s_area[3] ? s_area[3] : z;
            ok[j][i] = (uint8_t)projeta(x - cx, dy, z - cz, &px[j][i], &py[j][i], &pz[j][i], &pc[j][i]);
        }
    const uint16_t tpage = getTPage(0, 0, 768, 256), clut = getClut(CLUT_X, CLUT_Y);
    const int ub = (s_slot ? VRAM_X1 : VRAM_X0) * 4 - 768 * 4, vb = VRAM_Y - 256;
    uint32_t off = *offset, n = 0;
    for (int j = 0; j < GRID; j++)
        for (int i = 0; i < GRID; i++) {
            int32_t x0 = (i0 + i) * TILE, z0 = (j0 + j) * TILE;
            if (x0 + TILE <= s_area[0] || x0 >= s_area[2] || z0 + TILE <= s_area[1] || z0 >= s_area[3]) continue; /* fora da área */
            if (!ok[j][i] || !ok[j][i + 1] || !ok[j + 1][i] || !ok[j + 1][i + 1]) continue;
            uint32_t oz = pz[j][i];
            if (pz[j][i + 1] > oz) oz = pz[j][i + 1];
            if (pz[j + 1][i] > oz) oz = pz[j + 1][i];
            if (pz[j + 1][i + 1] > oz) oz = pz[j + 1][i + 1];
            oz += 128; /* o mar é a superfície mais baixa: atrás do que está em cima dele (o cais, os caixotes; ~0,5 m) */
            if (oz <= 2 || oz >= ot_len) continue;
            if (off + sizeof(POLY_FT4) > pool_size) break;
            POLY_FT4 *f = (POLY_FT4 *)(pool + off);
            setPolyFT4(f);
            setXY4(f, px[j][i], py[j][i], px[j][i + 1], py[j][i + 1], px[j + 1][i], py[j + 1][i], px[j + 1][i + 1], py[j + 1][i + 1]);
            int u0 = ub + ((i0 + i) & 3) * 8, v0 = vb + ((j0 + j) & 3) * 8;
            setUV4(f, u0, v0, u0 + 7, v0, u0, v0 + 7, u0 + 7, v0 + 7);
            f->tpage = tpage;
            f->clut = clut;
            setRGB0(f, pc[j][i].r, pc[j][i].g, pc[j][i].b);
            addPrim(ot + oz, f);
            off += sizeof(POLY_FT4);
            n++;
        }
    *offset = off;
    return n;
}

void Sea_SelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size) {
    static RoomDefinition fake;
    memset(&fake, 0, sizeof(fake));
    fake.sea[0] = -16384; fake.sea[1] = -16384; fake.sea[2] = 16384; fake.sea[3] = 16384;
    fake.sea[4] = 0; fake.sea[5] = 0x80; fake.sea[6] = 3072; fake.sea[7] = 0; /* correnteza de 3 m/s em x */
    const RoomDefinition *room0 = s_room;
    Sea_SetRoom(&fake);
    /* a vista do PUDDLETEST: ~20 graus para baixo, a câmera 1,6 m acima da água */
    MATRIX view;
    memset(&view, 0, sizeof(view));
    view.m[0][0] = 4096;
    view.m[1][1] = 3849; view.m[1][2] = -1401;
    view.m[2][1] = 1401; view.m[2][2] = 3849;
    view.t[1] = (3849 * 1638) >> 12;
    view.t[2] = (1401 * 1638) >> 12;
    /* 4 s de mar (120 quadros a 30 fps): a espuma a cada quadro depois do 1º segundo e a troca em 0,1 s e em 1 s */
    static uint8_t m0[L * L / 2], m3[L * L / 2], m30[L * L / 2];
    uint32_t pmin = 1000, pmax = 0, soma = 0, cnt = 0, prim = 0;
    for (uint32_t q = 1; q <= 120; q++) {
        uint32_t off = 0;
        ClearOTagR(ot, ot_len);
        prim = Sea_Draw(&view, ot, ot_len, pool, &off, pool_size, 2);
        if (q > 30) {
            pmin = s_foam10 < pmin ? s_foam10 : pmin;
            pmax = s_foam10 > pmax ? s_foam10 : pmax;
            soma += s_foam10;
            cnt++;
        }
        if (q == 60) memcpy(m0, s_tex[s_slot], sizeof m0);
        if (q == 63) memcpy(m3, s_tex[s_slot], sizeof m3);
        if (q == 90) memcpy(m30, s_tex[s_slot], sizeof m30);
    }
    uint32_t base = 0, mud01 = 0, mud1 = 0;
    for (int i = 0; i < L * L; i++) {
        int a = (m0[i >> 1] >> ((i & 1) * 4)) & 15;
        if (a != 3) continue;
        base++;
        mud01 += ((m3[i >> 1] >> ((i & 1) * 4)) & 15) != 3;
        mud1 += ((m30[i >> 1] >> ((i & 1) * 4)) & 15) != 3;
    }
    uint32_t p01 = base ? mud01 * 100 / base : 0, p1 = base ? mud1 * 100 / base : 0, media = soma / cnt;
    /* o anel: sem pingos, um peso no meio; 12 passos depois a onda chegou a 6..14 texels dali */
    reiniciar();
    s_pingos = 0;
    s_corr[0] = 0;
    Sea_Splash(16 * TEXEL + 64, 16 * TEXEL + 64, 2000);
    for (int q = 0; q < 12; q++) passo(2, s_tex[s_slot]);
    uint32_t anel = 0;
    for (int y = 0; y < L; y++)
        for (int x = 0; x < L; x++) {
            int ddx = x - 16, ddy = y - 16, d2 = ddx * ddx + ddy * ddy, v = s_onda[s_atual][y * L + x];
            if ((v > 20 || v < -20) && d2 >= 36 && d2 <= 196) anel++;
        }
    s_pingos = 1;
    /* a correnteza de 3 m/s anda 3072 unidades em 60 vblanks */
    s_corr[0] = 3072;
    int32_t d0 = s_desl_x;
    for (int q = 0; q < 30; q++) passo(2, s_tex[s_slot]);
    int32_t andou = s_desl_x - d0;
    /* AQ10: o nado (a sala de teste sem chão: o fundo 2 m abaixo do nível); cai de 2 m acima, boia, mergulha 3 s
     * segurando, solta e volta, e 20 s embaixo o fôlego acaba */
    s_pingos = 0;
    memset(s_onda, 0, sizeof s_onda);
    int32_t py = -2048, pf = 0, imin = 99999, imax = -99999;
    s_nado = s_dentro = s_submerso = 0;
    s_folego = 65536;
    for (int q = 0; q < 600; q++) {
        Sea_Swim(&fake, 0, 0, &py, &pf, 0);
        if (q >= 480) {
            int32_t i = py - s_level;
            imin = i < imin ? i : imin;
            imax = i > imax ? i : imax;
        }
    }
    int boia = imin > BOIA - 360 && imax < BOIA + 360 && !Sea_Submerged();
    for (int q = 0; q < 180; q++) Sea_Swim(&fake, 0, 0, &py, &pf, 1);
    int32_t fundo = py - s_level;
    int afundou = fundo >= FUNDO_SEM - 16 && Sea_Submerged();
    for (int q = 0; q < 240; q++) Sea_Swim(&fake, 0, 0, &py, &pf, 0);
    int32_t volta = py - s_level;
    int voltou = !Sea_Submerged() && volta > BOIA - 410 && volta < BOIA + 410;
    for (int q = 0; q < 1200; q++) Sea_Swim(&fake, 0, 0, &py, &pf, 1);
    int afoga = Sea_Drowning();
    s_pingos = 1;
    s_folego = 65536;
    s_dentro = s_submerso = s_nado = 0;
    int nado = boia && afundou && voltou && afoga;
    printf(nado ? "PS1ENGINE:SEASWIM OK boia com os pes %d a %d unidades abaixo da superficie (alvo %d), mergulhou ate %d (o fundo %d), soltou e voltou a %d, 20 s embaixo: afogando\n"
                : "PS1ENGINE:SEASWIM FAIL boia com os pes %d a %d unidades abaixo da superficie (alvo %d), mergulhou ate %d (o fundo %d), soltou e voltou a %d, afogando %d\n",
           (int)imin, (int)imax, BOIA, (int)fundo, FUNDO_SEM, (int)volta, afoga);
    /* o custo de um quadro do mar na tela: o pior dos três quadros (a onda, a soma, as cores) */
    uint32_t off = 0;
    uint16_t cpu = 0;
    for (int k = 0; k < 3; k++) {
        off = 0;
        ClearOTagR(ot, ot_len);
        DrawSync(0);
        VSync(0);
        uint16_t mark = Profiler_Mark();
        prim = Sea_Draw(&view, ot, ot_len, pool, &off, pool_size, 2);
        uint16_t c = Profiler_GetRasterScanlines(mark);
        cpu = c > cpu ? c : cpu;
    }
    uint16_t gm = Profiler_Mark();
    DrawOTag(ot + (ot_len - 1));
    DrawSync(0);
    uint16_t gpu = Profiler_GetRasterScanlines(gm);
    int ok = media >= 210 && media <= 290 && p01 >= 5 && p1 >= 40 && anel >= 40 && andou >= 3000 && andou <= 3100 && prim >= 50 &&
             cpu <= 100 && gpu <= 60; /* a CPU e a GPU andam juntas no quadro (a GPU desenha o anterior): cada uma com o seu teto */
    printf(ok ? "PS1ENGINE:SEATEST OK espuma media %u.%u%% (de %u.%u a %u.%u; alvo 25), trocou %u%% em 0,1 s e %u%% em 1 s, anel %u texels, correnteza %d unidades em 1 s (3 m/s), %u placas na tela, custo CPU %u + GPU %u linhas\n"
              : "PS1ENGINE:SEATEST FAIL espuma media %u.%u%% (de %u.%u a %u.%u; alvo 25), trocou %u%% em 0,1 s e %u%% em 1 s, anel %u texels, correnteza %d unidades em 1 s (3 m/s), %u placas na tela, custo CPU %u + GPU %u linhas\n",
           (unsigned)(media / 10), (unsigned)(media % 10), (unsigned)(pmin / 10), (unsigned)(pmin % 10), (unsigned)(pmax / 10), (unsigned)(pmax % 10),
           (unsigned)p01, (unsigned)p1, (unsigned)anel, (int)andou, (unsigned)prim, (unsigned)cpu, (unsigned)gpu);
    Sea_SetRoom(room0);
}
