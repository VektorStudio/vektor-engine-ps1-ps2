/*
 * PS1 ENGINE - SPRITES 2D NO MUNDO 3D (ver include/sprite3d.h)
 */
#define _PSXGTE_NO_INLINE_NORMALCLIP 1 /* como no room_render.c: o NormalClip vem do ps1_libgte.h */
#include <stdio.h>
#include <string.h>
#include "sprite3d.h"
#include "assets.h"
#include "game_combat.h" /* Combat_Isqrt */
#include "ps1_libgte.h"
#include "screen.h"
#include <psxgpu.h>

#define SPR1_BAD_FLAGS ((1u << 17) | (1u << 14) | (1u << 13)) /* divisão saturada, SX saturado, SY saturado */

typedef struct {
    uint8_t vivo, atlas, modo, fps;
    uint16_t ini, n, quadro;  /* n = os quadros de uma direção */
    uint8_t direcoes;         /* 1 = sem direções (DT-340) */
    int16_t frente;           /* graus no chão (0 = +Z, 90 = +X) */
    uint32_t acc; /* vblanks desde o começo da animação */
    int32_t x, y, z, altura;
} Sprite;

static Sprite s_spr[SPR1_MAX];
static int8_t s_postos[SPR1_MAX]; /* o id de cada posto da sala atual (-1 = não entrou) */
static uint32_t s_postos_n;
static SpriteTextura s_tex[SPR1_ATLAS_MAX];

uint32_t Sprites_CarregarAtlas(void) {
    uint32_t n = 0;
    for (uint32_t a = 0; a < g_SpriteAtlasCount && a < SPR1_ATLAS_MAX; a++) {
        StandardTexture st;
        memset(&st, 0, sizeof(st));
        Assets_LoadTimToVram(g_SpriteAtlas[a].cd_path, &st);
        if (st.vram_rect.w == 0) continue; /* não abriu (o TEXLOAD FAIL já foi para o TTY) */
        uint32_t tp = (st.tpage >> 7) & 3; /* 0 = 4 bits, 1 = 8 bits */
        s_tex[a].tpage = (uint16_t)st.tpage;
        s_tex[a].clut = (uint16_t)st.clut;
        s_tex[a].u0 = (uint8_t)((st.vram_rect.x & 63) << (tp == 0 ? 2 : tp == 1 ? 1 : 0));
        s_tex[a].v0 = (uint8_t)(st.vram_rect.y & 255);
        s_tex[a].pronto = 1;
        n++;
    }
    return n;
}

void Sprites_UsarTextura(uint32_t a, const SpriteTextura *t) {
    if (a < SPR1_ATLAS_MAX) s_tex[a] = *t;
}

void Sprites_Limpar(void) { memset(s_spr, 0, sizeof(s_spr)); }

static const SpriteAtlasDef *s_atlas_teste; /* o atlas do autoteste (o número SPR1_ATLAS_MAX - 1 fica com ele) */

static const SpriteAtlasDef *Atlas(uint32_t a) {
    if (s_atlas_teste && a == SPR1_ATLAS_MAX - 1) return s_atlas_teste;
    return a < g_SpriteAtlasCount && a < SPR1_ATLAS_MAX ? &g_SpriteAtlas[a] : NULL;
}

int Sprites_Criar(uint32_t a, int32_t x, int32_t y, int32_t z, int32_t altura) {
    const SpriteAtlasDef *d = Atlas(a);
    if (!d || d->quadros == 0) return -1;
    for (int i = 0; i < SPR1_MAX; i++) {
        if (s_spr[i].vivo) continue;
        Sprite *s = &s_spr[i];
        memset(s, 0, sizeof(*s));
        s->vivo = 1;
        s->atlas = (uint8_t)a;
        s->modo = d->modo;
        s->fps = d->fps;
        s->direcoes = d->direcoes > 1 && d->quadros % d->direcoes == 0 ? d->direcoes : 1;
        s->n = (uint16_t)(d->quadros / s->direcoes);
        s->x = x;
        s->y = y;
        s->z = z;
        s->altura = altura > 0 ? altura : (d->altura > 0 ? d->altura : 1024);
        return i;
    }
    return -1;
}

static Sprite *Pegar(int id) { return id >= 0 && id < SPR1_MAX && s_spr[id].vivo ? &s_spr[id] : NULL; }

void Sprites_Apagar(int id) {
    Sprite *s = Pegar(id);
    if (s) s->vivo = 0;
}

int Sprites_Quadro(int id, uint32_t q) {
    Sprite *s = Pegar(id);
    const SpriteAtlasDef *d = s ? Atlas(s->atlas) : NULL;
    if (!d || q >= s->n) return 0;
    s->quadro = (uint16_t)q;
    s->fps = 0;
    return 1;
}

int Sprites_Modo(int id, uint32_t modo) {
    Sprite *s = Pegar(id);
    if (!s || modo > SPR1_ESFERICO) return 0;
    s->modo = (uint8_t)modo;
    return 1;
}

int Sprites_Frente(int id, int32_t graus) {
    Sprite *s = Pegar(id);
    if (!s) return 0;
    graus %= 360;
    s->frente = (int16_t)(graus < 0 ? graus + 360 : graus);
    return 1;
}

uint32_t Sprites_DirecaoDaCamera(uint32_t direcoes, int32_t frente_graus, int32_t dx, int32_t dz) {
    if (direcoes <= 1) return 0;
    /* o ângulo da câmera em volta do sprite (0 = na frente dele, 90 = no lado +X), como o render3d desenha */
    int32_t rel = Combat_Atan2Deg(dx, dz) - frente_graus;
    rel %= 360;
    if (rel < 0) rel += 360;
    if (direcoes == 2) return rel > 0 && rel < 180 ? 1u : 0u; /* 0 = direita (câmera a 270), 1 = esquerda (a 90) */
    uint32_t passo = 360u / direcoes;
    return ((uint32_t)rel + passo / 2u) / passo % direcoes;
}

int Sprites_DoPosto(uint32_t n) { return n < s_postos_n ? s_postos[n] : -1; }

uint32_t Sprites_EntrarSala(uint16_t sala) {
    Sprites_Limpar();
    s_postos_n = 0;
    uint32_t n = 0;
    for (uint32_t i = 0; i < g_SpritePostosCount; i++) {
        const SpritePosto *p = &g_SpritePostos[i];
        if (p->sala != sala) continue;
        int id = Sprites_Criar(p->atlas, p->x, p->y, p->z, p->altura);
        if (s_postos_n < SPR1_MAX) s_postos[s_postos_n++] = (int8_t)id;
        if (id < 0) continue;
        Sprites_Frente(id, p->frente);
        if (p->fps == 0) Sprites_Quadro(id, p->quadro);
        else {
            s_spr[id].quadro = p->quadro;
            if (p->fps != 255) s_spr[id].fps = p->fps;
        }
        n++;
    }
    return n;
}

void Sprites_Passo(uint32_t vblanks) {
    for (int i = 0; i < SPR1_MAX; i++) {
        Sprite *s = &s_spr[i];
        if (!s->vivo || s->fps == 0 || s->n <= 1) continue;
        s->acc += vblanks;
        uint32_t ciclo = (uint32_t)s->n * 60u; /* a volta inteira, em vblanks x fps */
        uint32_t t = (s->acc * s->fps) % ciclo;
        s->quadro = (uint16_t)(s->ini + t / 60u);
    }
}

uint32_t Sprites_Vivos(void) {
    uint32_t n = 0;
    for (int i = 0; i < SPR1_MAX; i++) n += s_spr[i].vivo;
    return n;
}

/* Um sprite na OT: os cantos locais em volta do pé (o lado da câmera vezes a meia largura, o alto vezes a altura), a vista
 * vezes a posição do pé na GTE, a profundidade média de 3 cantos (AVSZ3, como as paredes) na OT. 1 = desenhado. */
static int DesenharUm(const Sprite *s, const MATRIX *view, uint32_t *ot, uint32_t ot_length, uint8_t *pool, uint32_t *offset,
                      uint32_t pool_size) {
    const SpriteAtlasDef *d = Atlas(s->atlas);
    const SpriteTextura *t = &s_tex[s->atlas];
    if (!d || !t->pronto || *offset + sizeof(POLY_FT4) > pool_size) return 0;
    uint32_t q = s->quadro < s->n ? s->quadro : 0;
    if (s->direcoes > 1) {
        /* DT-340: a câmera no mundo (a vista é R e t: a câmera fica em -Rᵀt) e a direção pelo ângulo até ela */
        int32_t cx = -((view->m[0][0] * view->t[0] + view->m[1][0] * view->t[1] + view->m[2][0] * view->t[2]) >> 12);
        int32_t cz = -((view->m[0][2] * view->t[0] + view->m[1][2] * view->t[1] + view->m[2][2] * view->t[2]) >> 12);
        q += Sprites_DirecaoDaCamera(s->direcoes, s->frente, cx - s->x, cz - s->z) * s->n;
    }
    const uint16_t *r = d->ret + 4 * q;
    int32_t h = s->altura, w = r[3] ? h * r[2] / r[3] : h;
    /* o lado (Q12) e o alto (Q12) no mundo; a vista é a rotação do mundo para a câmera (as linhas são os eixos dela) */
    int32_t lx, ly, lz, ax, ay, az;
    if (s->modo == SPR1_CILINDRICO) {
        lx = view->m[0][0];
        lz = view->m[0][2];
        int32_t len = (int32_t)Combat_Isqrt((uint32_t)(lx * lx + lz * lz));
        if (len <= 0) {
            lx = 4096;
            lz = 0;
        } else {
            lx = lx * 4096 / len;
            lz = lz * 4096 / len;
        }
        ly = 0;
        ax = 0;
        ay = -4096; /* o Y do mundo do PS1 é para baixo */
        az = 0;
    } else {
        lx = view->m[0][0];
        ly = view->m[0][1];
        lz = view->m[0][2];
        ax = -view->m[1][0];
        ay = -view->m[1][1];
        az = -view->m[1][2];
    }
    int32_t hw = w / 2;
    SVECTOR tl, tr, bl, br;
    bl.vx = (int16_t)(-(lx * hw) >> 12);
    bl.vy = (int16_t)(-(ly * hw) >> 12);
    bl.vz = (int16_t)(-(lz * hw) >> 12);
    br.vx = (int16_t)(-bl.vx);
    br.vy = (int16_t)(-bl.vy);
    br.vz = (int16_t)(-bl.vz);
    int16_t dx = (int16_t)((ax * h) >> 12), dy = (int16_t)((ay * h) >> 12), dz = (int16_t)((az * h) >> 12);
    tl.vx = (int16_t)(bl.vx + dx);
    tl.vy = (int16_t)(bl.vy + dy);
    tl.vz = (int16_t)(bl.vz + dz);
    tr.vx = (int16_t)(br.vx + dx);
    tr.vy = (int16_t)(br.vy + dy);
    tr.vz = (int16_t)(br.vz + dz);
    MATRIX world, mv;
    memset(&world, 0, sizeof(world));
    world.m[0][0] = world.m[1][1] = world.m[2][2] = 4096;
    world.t[0] = s->x;
    world.t[1] = s->y;
    world.t[2] = s->z;
    CompMatrix((MATRIX *)view, &world, &mv);
    Screen_SetGteMatrix(&mv);
    POLY_FT4 *p = (POLY_FT4 *)(pool + *offset);
    gte_ldv3(&tl, &tr, &bl);
    gte_rtpt();
    uint32_t flag;
    gte_stflg(&flag);
    gte_stsxy3(&p->x0, &p->x1, &p->x2);
    long otz;
    gte_avsz3();
    gte_stotz(&otz);
    gte_ldv0(&br);
    gte_rtps();
    uint32_t flag2;
    gte_stflg(&flag2);
    gte_stsxy(&p->x3);
    if (((flag | flag2) & SPR1_BAD_FLAGS) != 0) return 0;
    if (otz <= 0 || otz >= (long)ot_length) return 0;
    /* inteiro fora da tela de um lado */
    if ((p->x0 < 0 && p->x1 < 0 && p->x2 < 0 && p->x3 < 0) || (p->x0 >= SCREEN_W && p->x1 >= SCREEN_W && p->x2 >= SCREEN_W && p->x3 >= SCREEN_W) ||
        (p->y0 < 0 && p->y1 < 0 && p->y2 < 0 && p->y3 < 0) || (p->y0 >= SCREEN_H && p->y1 >= SCREEN_H && p->y2 >= SCREEN_H && p->y3 >= SCREEN_H))
        return 0;
    setPolyFT4(p);
    setRGB0(p, 128, 128, 128); /* a textura como está */
    uint8_t u0 = (uint8_t)(t->u0 + r[0]), v0 = (uint8_t)(t->v0 + r[1]);
    uint8_t u1 = (uint8_t)(u0 + r[2] - 1), v1 = (uint8_t)(v0 + r[3] - 1);
    setUV4(p, u0, v0, u1, v0, u0, v1, u1, v1);
    p->clut = t->clut;
    p->tpage = t->tpage;
    addPrim(ot + otz, p);
    *offset += sizeof(POLY_FT4);
    return 1;
}

uint32_t Sprites_Desenhar(const MATRIX *view, uint32_t *ot, uint32_t ot_length, uint8_t *pool, uint32_t *offset, uint32_t pool_size) {
    uint32_t n = 0;
    for (int i = 0; i < SPR1_MAX; i++)
        if (s_spr[i].vivo) n += (uint32_t)DesenharUm(&s_spr[i], view, ot, ot_length, pool, offset, pool_size);
    return n;
}

/*
 * SPRITETEST (autoteste do começo, como o da neblina): desenha FORA da tela (VRAM 704,256, 64x64) e lê de volta.
 * O atlas do teste: 16x16 em 4 bits em (640,256), a paleta em (640,272): a borda de 2 texels é a cor 0 (0x0000, o
 * transparente da GPU), o meio é vermelho. A câmera olha reto (sem giro); o pé do sprite a H unidades de distância (1
 * unidade = 1 pixel), 32 de alto e 32 de largo, no meio da área. Na OT: uma parede azul ATRÁS do sprite (índice maior)
 * na metade direita e uma verde NA FRENTE (índice menor) na metade esquerda. Esperado: a verde por cima do sprite, o
 * sprite por cima da azul, a borda transparente mostrando o fundo (sem pintar), e a animação trocando de quadro no tempo.
 */
static const uint16_t s_ret_teste[8] = { 0, 0, 16, 16, 0, 0, 16, 16 };
static const SpriteAtlasDef s_def_teste = { "teste", "", 2, s_ret_teste, 32, 10, SPR1_CILINDRICO, 1 };

int Sprites_Desenhar2D(uint32_t a, uint32_t q, int32_t x, int32_t y_baixo, uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size) {
    if (a >= g_SpriteAtlasCount || a >= SPR1_ATLAS_MAX) return 0;
    const SpriteAtlasDef *d = &g_SpriteAtlas[a];
    const SpriteTextura *t = &s_tex[a];
    if (!t->pronto || q >= d->quadros || *offset + sizeof(POLY_FT4) > pool_size) return 0;
    const uint16_t *r = &d->ret[q * 4u];
    int32_t w = r[2], h = r[3];
    POLY_FT4 *p = (POLY_FT4 *)(pool + *offset);
    setPolyFT4(p);
    setRGB0(p, 128, 128, 128);
    setXY4(p, x, y_baixo - h, x + w, y_baixo - h, x, y_baixo, x + w, y_baixo);
    uint8_t u0 = (uint8_t)(t->u0 + r[0]), v0 = (uint8_t)(t->v0 + r[1]);
    uint8_t u1 = (uint8_t)(u0 + w - 1), v1 = (uint8_t)(v0 + h - 1);
    setUV4(p, u0, v0, u1, v0, u0, v1, u1, v1);
    p->clut = t->clut;
    p->tpage = t->tpage;
    addPrim(ot + 1, p);
    *offset += sizeof(POLY_FT4);
    return 1;
}

void Sprites_AutoTeste(void) {
    static uint16_t tex[16 * 4] __attribute__((aligned(4))); /* 16 linhas de 4 palavras (4 texels cada) */
    static uint16_t clut[16] __attribute__((aligned(4)));
    uint32_t *readback = g_SelfTestReadback; /* 29/10: os 8 KB comuns com o SHADOWBLOBTEST (characters.h) */
    uint32_t *ot = g_SelfTestOt; /* o ZSF3 do InitGeom põe o sprite a H de distância perto do índice 64 (03/11: a OT comum) */
    static uint8_t prims[3 * sizeof(POLY_FT4)] __attribute__((aligned(4)));
    for (int y = 0; y < 16; y++)
        for (int w = 0; w < 4; w++) {
            uint16_t v = 0;
            for (int k = 0; k < 4; k++) {
                int x = w * 4 + k;
                int idx = (x < 2 || x > 13 || y < 2 || y > 13) ? 0 : 1;
                v |= (uint16_t)(idx << (4 * k));
            }
            tex[y * 4 + w] = v;
        }
    memset(clut, 0, sizeof(clut));
    clut[1] = (uint16_t)(25 | (5 << 5) | (5 << 10)); /* vermelho 25 */
    RECT tr = { 640, 256, 4, 16 }, cr = { 640, 272, 16, 1 };
    LoadImage(&tr, (const uint32_t *)tex);
    LoadImage(&cr, (const uint32_t *)clut);
    DrawSync(0);
    SpriteTextura t;
    t.tpage = (uint16_t)getTPage(0, 0, 640, 256);
    t.clut = (uint16_t)getClut(640, 272);
    t.u0 = 0;
    t.v0 = 0;
    t.pronto = 1;
    Sprite antes[SPR1_MAX];
    SpriteTextura tex_antes = s_tex[SPR1_ATLAS_MAX - 1];
    memcpy(antes, s_spr, sizeof(antes));
    s_atlas_teste = &s_def_teste;
    Sprites_Limpar();
    Sprites_UsarTextura(SPR1_ATLAS_MAX - 1, &t);
    int32_t hgeo = 0, ofx = 0, ofy = 0;
    gte_ReadGeomScreen(&hgeo);
    gte_ReadGeomOffset(&ofx, &ofy);
    /* o pé no meio da área: y = 16 (para baixo) a partir do centro, a H de distância (1 unidade = 1 pixel) */
    int id = Sprites_Criar(SPR1_ATLAS_MAX - 1, 0, 16, hgeo, 32);
    MATRIX view;
    memset(&view, 0, sizeof(view));
    view.m[0][0] = view.m[1][1] = view.m[2][2] = 4096;
    DRAWENV env;
    SetDefDrawEnv(&env, 704, 256, 64, 64);
    env.ofs[0] = (int16_t)(32 - ofx); /* o deslocamento é relativo à área: o centro da GTE vai para o meio dela */
    env.ofs[1] = (int16_t)(32 - ofy);
    env.isbg = 1;
    setRGB0(&env, 40, 40, 40);
    env.dtd = 0;
    ClearOTagR(ot, 1024);
    uint32_t off = 0;
    int desenhou = DesenharUm(&s_spr[id], &view, ot, 1024, prims, &off, sizeof(prims));
    /* o índice do sprite: o mesmo AVSZ3 das paredes (a média dos Z vezes o ZSF3); as paredes um antes e um depois */
    long otz_spr = 0;
    gte_stotz(&otz_spr);
    /* P06 (13/11/2026): se o DesenharUm saiu cedo, o OTZ é o que sobrou da última conta da GTE (até 65535, ou 0): as
     * paredes iriam para antes do começo ou depois do fim da OT de 1024. Fora de 2..1021 (e sem espaço no buffer), elas
     * não entram, e o ok_desenho abaixo já reprova. */
    int paredes = otz_spr >= 2 && otz_spr <= 1021 && off + 2u * sizeof(POLY_F4) <= sizeof(prims);
    if (paredes) {
        POLY_F4 *atras = (POLY_F4 *)(prims + off), *frente = atras + 1;
        setPolyF4(atras);
        setRGB0(atras, 0, 0, 200);
        setXY4(atras, ofx + 4, ofy - 24, ofx + 24, ofy - 24, ofx + 4, ofy + 24, ofx + 24, ofy + 24);
        setPolyF4(frente);
        setRGB0(frente, 0, 200, 0);
        setXY4(frente, ofx - 16, ofy - 24, ofx - 4, ofy - 24, ofx - 16, ofy + 24, ofx - 4, ofy + 24);
        long i_atras = otz_spr + 1, i_frente = otz_spr - 1;
        addPrim(ot + i_atras, atras);
        addPrim(ot + i_frente, frente);
    }
    DrawOTagEnv(ot + 1023, &env);
    DrawSync(0);
    RECT rr = { 704, 256, 64, 64 };
    StoreImage(&rr, readback);
    DrawSync(0);
    const uint16_t *px = (const uint16_t *)readback;
    /* o sprite vai de x -16 a 16 e de y -16 a 16 em volta do centro (32, 32 na área) */
    uint16_t p_frente = px[32 * 64 + (32 - 10)], p_meio = px[32 * 64 + (32 + 8)], p_borda = px[32 * 64 + (32 + 15)], p_topo = px[(32 - 15) * 64 + 32];
    int r_meio = p_meio & 31, g_frente = (p_frente >> 5) & 31, b_borda = (p_borda >> 10) & 31, r_topo = p_topo & 31;
    int ok_desenho = desenhou && paredes;
    int ok_frente = g_frente == 25 && (p_frente & 31) == 0;          /* a parede da frente por cima */
    int ok_meio = r_meio == 25;                                       /* o sprite por cima da parede de trás */
    int ok_borda = b_borda == 25 && (p_borda & 31) == 0;              /* a borda transparente deixa a azul aparecer */
    int ok_topo = r_topo == 5 && ((p_topo >> 5) & 31) == 5;           /* e o fundo (40 >> 3 = 5) em cima */
    /* a animação: 10 por segundo, 2 quadros: 6 vblanks = o quadro 1; mais 6 = o 0 de novo */
    Sprites_Passo(6);
    uint16_t q_a = s_spr[id].quadro;
    Sprites_Passo(6);
    uint16_t q_b = s_spr[id].quadro;
    int ok_anim = q_a == 1 && q_b == 0;
    int ok = ok_desenho && ok_frente && ok_meio && ok_borda && ok_topo && ok_anim;
    printf(ok ? "PS1ENGINE:SPRITETEST OK otz=%ld frente=%04X meio=%04X borda=%04X topo=%04X quadros=%u,%u\n"
              : "PS1ENGINE:SPRITETEST FAIL otz=%ld frente=%04X meio=%04X borda=%04X topo=%04X quadros=%u,%u\n",
           otz_spr, p_frente, p_meio, p_borda, p_topo, q_a, q_b);

    /* SPRDIRTEST (DT-340): a direção pelo ângulo da câmera. Frente 0 (+Z): a câmera em +Z vê a d0, em +X a d2, atrás a
     * d4, em -X a d6, na diagonal (+X, +Z) a d1; virado 90 graus, a câmera em +X vê a frente. Com 2: +X = esquerda (1).
     * E o quadro desenhado: um atlas de 8 direções com 2 quadros cada anda só dentro da direção. */
    uint32_t d_z = Sprites_DirecaoDaCamera(8, 0, 0, 1000), d_x = Sprites_DirecaoDaCamera(8, 0, 1000, 0);
    uint32_t d_tras = Sprites_DirecaoDaCamera(8, 0, 0, -1000), d_mx = Sprites_DirecaoDaCamera(8, 0, -1000, 0);
    uint32_t d_diag = Sprites_DirecaoDaCamera(8, 0, 700, 700), d_virado = Sprites_DirecaoDaCamera(8, 90, 1000, 0);
    uint32_t d_dois = Sprites_DirecaoDaCamera(2, 0, 1000, 0), d_um = Sprites_DirecaoDaCamera(1, 0, 1000, 0);
    static const uint16_t ret8[16 * 4] = { 0 };
    static const SpriteAtlasDef def8 = { "dir8", "", 16, ret8, 32, 10, SPR1_CILINDRICO, 8 };
    s_atlas_teste = &def8;
    Sprites_Limpar();
    int id8 = Sprites_Criar(SPR1_ATLAS_MAX - 1, 0, 0, 0, 32);
    Sprites_Passo(6);
    Sprites_Passo(6);
    Sprites_Passo(6);
    int ok_n = id8 >= 0 && s_spr[id8].n == 2 && s_spr[id8].direcoes == 8 && s_spr[id8].quadro == 1 && Sprites_Quadro(id8, 1) && !Sprites_Quadro(id8, 2);
    int ok_dir = d_z == 0 && d_x == 2 && d_tras == 4 && d_mx == 6 && d_diag == 1 && d_virado == 0 && d_dois == 1 && d_um == 0 && ok_n;
    printf(ok_dir ? "PS1ENGINE:SPRDIRTEST OK direcoes=%u,%u,%u,%u,%u,%u dois=%u\n" : "PS1ENGINE:SPRDIRTEST FAIL direcoes=%u,%u,%u,%u,%u,%u dois=%u\n",
           (unsigned)d_z, (unsigned)d_x, (unsigned)d_tras, (unsigned)d_mx, (unsigned)d_diag, (unsigned)d_virado, (unsigned)d_dois);
    memcpy(s_spr, antes, sizeof(antes));
    s_tex[SPR1_ATLAS_MAX - 1] = tex_antes;
    s_atlas_teste = NULL;
}
