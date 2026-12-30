/**
 * ==============================================================================
 * PS1 ENGINE - PERSONAGENS ANIMADOS (ver include/characters.h)
 * ==============================================================================
 */

/* o ps1_libgte.h (via world_rooms.h) declara NormalClip; a versão inline do psxgte.h conflitaria */
#define _PSXGTE_NO_INLINE_NORMALCLIP 1
#include "characters.h"
#include "assets.h"
#include "lipsync.h"
#include "voz.h"
#include "ps1_libgte.h"
#include "screen.h"
#include <psxgpu.h>
#include <stdio.h>
#include <string.h>

/* o layout que o CharacterBuilder grava no .CHR (SVECTOR 8, RenderTri 18, CharPose 16 bytes) */
typedef char char_chr_svector_size[sizeof(SVECTOR) == 8 ? 1 : -1];
typedef char char_chr_tri_size[sizeof(RenderTri) == 18 ? 1 : -1];
typedef char char_chr_pose_size[sizeof(CharPose) == 16 ? 1 : -1];

static uint32_t s_pool_top;  /* bytes em uso no espaço */
static uint32_t s_perm_top;  /* até onde vão os que ficam sempre */
static uint32_t s_reads;

static int model_index(const CharModel *m) {
    if (!m || m < &g_Characters[0] || m >= &g_Characters[g_CharacterCount]) return -1;
    return (int)(m - &g_Characters[0]);
}

/* ------------------------------------------------------------------ o rosto com textura (DT-233) */
#define CHAR_MAX_FACES 16
static uint8_t s_face_loaded[CHAR_MAX_FACES];
static RECT    s_face_rect[CHAR_MAX_FACES];

static int face_index(const CharModel *model) {
    if (!&g_CharFaceCount || !g_CharFaces) return -1; /* o characters_data.c não tem a tabela */
    int i = model_index(model);
    if (i < 0) return -1;
    for (uint32_t k = 0; k < g_CharFaceCount && k < CHAR_MAX_FACES; k++)
        if (g_CharFaces[k].character == (uint8_t)i) return (int)k;
    return -1;
}

const CharFace *Character_Face(const CharModel *model) {
    int k = face_index(model);
    return k >= 0 ? &g_CharFaces[k] : NULL;
}

int Character_LoadFace(const CharModel *model) {
    int k = face_index(model);
    if (k < 0) return 0;
    if (s_face_loaded[k]) return 1;
    StandardTexture t;
    memset(&t, 0, sizeof(t));
    Assets_LoadTimToVram(g_CharFaces[k].cd_path, &t); /* o lugar na VRAM vem gravado na TIM (o alocador do projeto) */
    if (t.vram_rect.w == 0) return 0;
    s_face_rect[k] = t.vram_rect;
    s_face_loaded[k] = 1;
    return 1;
}

/* ------------------------------------------------------------------ o corpo com textura (27/10) */
#define CHAR_MAX_SKINS 16
static uint8_t s_skin_loaded[CHAR_MAX_SKINS];
static RECT    s_skin_rect[CHAR_MAX_SKINS];

static int skin_index(const CharModel *model) {
    if (!&g_CharSkinCount || !g_CharSkins) return -1; /* o characters_data.c não tem a tabela */
    int i = model_index(model);
    if (i < 0) return -1;
    for (uint32_t k = 0; k < g_CharSkinCount && k < CHAR_MAX_SKINS; k++)
        if (g_CharSkins[k].character == (uint8_t)i) return (int)k;
    return -1;
}

const CharSkin *Character_Skin(const CharModel *model) {
    int k = skin_index(model);
    return k >= 0 ? &g_CharSkins[k] : NULL;
}

int Character_LoadSkin(const CharModel *model) {
    int k = skin_index(model);
    if (k < 0) return 0;
    if (s_skin_loaded[k]) return 1;
    StandardTexture t;
    memset(&t, 0, sizeof(t));
    Assets_LoadTimToVram(g_CharSkins[k].cd_path, &t); /* o lugar na VRAM vem gravado na TIM (o alocador do projeto) */
    if (t.vram_rect.w == 0) return 0;
    s_skin_rect[k] = t.vram_rect;
    s_skin_loaded[k] = 1;
    return 1;
}

/* ------------------------------------------------------------------ as variações da pele (29/10) */
static int16_t  s_patch_on = -1; /* a variação aplicada agora (-1 = a pele original; o original vem do build) */
static RECT     s_patch_rect;

static void patch_restore(void) {
    if (s_patch_on < 0) return;
    LoadImage(&s_patch_rect, (const uint32_t *)g_CharSkinPatches[s_patch_on].orig);
    DrawSync(0);
    s_patch_on = -1;
}

int Character_SkinPatch(const CharModel *model, const char *name) {
    if (!name || !name[0]) {
        patch_restore();
        return 1;
    }
    if (!&g_CharSkinPatchCount || !g_CharSkinPatches) return 0;
    int i = model_index(model), k = skin_index(model);
    if (i < 0 || k < 0 || !s_skin_loaded[k]) return 0;
    for (uint32_t n = 0; n < g_CharSkinPatchCount; n++) {
        const CharSkinPatch *p = &g_CharSkinPatches[n];
        if (p->character != (uint8_t)i || strcmp(p->name, name) != 0) continue;
        if (s_patch_on == (int16_t)n) return 1;
        /* a área em número par de palavras: o DMA da GPU anda de 32 em 32 bits, e meia palavra a mais entra na fila de
         * comandos e trava o DrawSync (o CharacterBuilder.SkinPatch já gera par; aqui só não deixa travar) */
        if (!p->orig || (((uint32_t)p->w * (uint32_t)p->h) & 1u)) return 0;
        patch_restore();
        RECT r = { (int16_t)(s_skin_rect[k].x + p->x), (int16_t)(s_skin_rect[k].y + p->y), p->w, p->h };
        DrawSync(0);
        LoadImage(&r, (const uint32_t *)p->pix);
        DrawSync(0);
        s_patch_rect = r;
        s_patch_on = (int16_t)n;
        return 1;
    }
    return 0;
}

void Character_SkinPatchReset(void) { patch_restore(); }

uint32_t Character_SkinVramSum(const CharModel *model) {
    int k = skin_index(model);
    if (k < 0 || !s_skin_loaded[k]) return 0;
    static uint16_t buf[64 * 16] __attribute__((aligned(4))); /* em faixas de 16 linhas (a TIM do corpo: até 64 unidades de largura) */
    RECT r = s_skin_rect[k];
    uint32_t sum = 0;
    for (int16_t y = 0; y < r.h; y = (int16_t)(y + 16)) {
        RECT f = { r.x, (int16_t)(r.y + y), r.w, (int16_t)(r.h - y < 16 ? r.h - y : 16) };
        if (f.w > 64) return 0;
        StoreImage(&f, (uint32_t *)buf);
        DrawSync(0);
        for (uint32_t i = 0; i < (uint32_t)f.w * (uint32_t)f.h; i++) sum += buf[i];
    }
    return sum;
}

/* a UV do corpo da peça p e quantos triângulos do começo têm textura (NULL = lisa, ou a TIM não foi para a VRAM) */
static const uint8_t *skin_uv(const CharModel *model, uint32_t p, const CharSkin **out, uint32_t *n) {
    int k = skin_index(model);
    *n = 0;
    if (k < 0 || !s_skin_loaded[k] || p >= g_CharSkins[k].part_count || !g_CharSkins[k].uv[p]) return NULL;
    *out = &g_CharSkins[k];
    *n = g_CharSkins[k].tex_tris[p];
    return g_CharSkins[k].uv[p];
}

/* os triângulos [0, fim) da peça: os primeiros n com a textura do corpo, o resto liso */
static uint32_t draw_body(const CharPart *part, uint32_t fim, const uint8_t *suv, uint32_t n, const CharSkin *s, const MATRIX *part_world,
                          const MATRIX *view, uint32_t *ot, uint32_t ot_length, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size) {
    if (n > fim) n = fim;
    uint32_t d = 0;
    if (suv && n > 0)
        d = RoomRender_DrawTrisTex(part->verts, part->tris, suv, n, 0, s->tpage, s->clut, part_world, view, ot, ot_length, prim_pool,
                                   prim_offset, pool_size);
    else
        n = 0;
    if (fim > n)
        d += RoomRender_DrawTris(part->verts, part->tris + n, fim - n, part_world, view, ot, ot_length, prim_pool, prim_offset, pool_size);
    return d;
}

int Character_FindExpression(const CharModel *model, const char *name) {
    const CharFace *f = Character_Face(model);
    for (int k = 0; f && k < f->cells; k++)
        if (strcmp(f->names[k], name) == 0) return k;
    return -1;
}

void Character_SetExpression(CharInstance *c, uint8_t expression) {
    const CharFace *f = Character_Face(c->model);
    c->face = (f && expression < f->cells) ? expression : 0;
}

uint8_t Character_FaceUOffset(const CharInstance *c) {
    const CharFace *f = Character_Face(c->model);
    return f ? (uint8_t)(c->face * f->cell_w) : 0;
}

uint32_t Character_FaceVramSum(const CharModel *model) {
    int k = face_index(model);
    if (k < 0 || !s_face_loaded[k]) return 0;
    static uint16_t buf[64 * 32] __attribute__((aligned(4))); /* o DMA (StoreImage) move palavras */
    RECT r = s_face_rect[k];
    if (r.w <= 0 || r.w > 64) return 0;
    /* em faixas de linhas (28/10: o rosto do MakeHuman é uma TIM de 128x128 texels de 8 bits, 64x128 unidades) */
    uint32_t sum = 0;
    int faixa = (int)(sizeof(buf) / 2) / r.w;
    for (int y = 0; y < r.h; y += faixa) {
        RECT f = {r.x, (int16_t)(r.y + y), r.w, (int16_t)(r.h - y < faixa ? r.h - y : faixa)};
        StoreImage(&f, (uint32_t *)buf);
        DrawSync(0);
        for (uint32_t i = 0; i < (uint32_t)f.w * (uint32_t)f.h; i++) sum += buf[i];
    }
    return sum;
}

/* a peça p: com o rosto (os triângulos do fim da cabeça com a textura da célula da expressão) ou só os lisos */
static uint32_t draw_part(const CharModel *model, uint32_t p, uint8_t expression, const CharPart *part, const MATRIX *part_world,
                          const MATRIX *view, uint32_t *ot, uint32_t ot_length, uint8_t *prim_pool, uint32_t *prim_offset,
                          uint32_t pool_size) {
    int k = face_index(model);
    const CharSkin *s = NULL;
    uint32_t ntex;
    const uint8_t *suv = skin_uv(model, p, &s, &ntex);
    if (k >= 0 && s_face_loaded[k] && g_CharFaces[k].part == p && g_CharFaces[k].tri_first < part->tri_count) {
        const CharFace *f = &g_CharFaces[k];
        /* antes do rosto: o corpo com textura (27/10) e o liso */
        uint32_t n = draw_body(part, f->tri_first, suv, ntex, s, part_world, view, ot, ot_length, prim_pool, prim_offset, pool_size);
        uint8_t cell = expression < f->cells ? expression : 0;
        return n + RoomRender_DrawTrisTex(part->verts, part->tris + f->tri_first, f->uv, part->tri_count - f->tri_first,
                                          (uint8_t)(cell * f->cell_w), f->tpage, f->clut, part_world, view, ot, ot_length,
                                          prim_pool, prim_offset, pool_size);
    }
    return draw_body(part, part->tri_count, suv, ntex, s, part_world, view, ot, ot_length, prim_pool, prim_offset, pool_size);
}

/* a expressão desenhada agora: a da instância ou, na fala com a boca aberta, a "boca aberta" (se o rosto tem) */
static uint8_t face_now(const CharModel *model, uint8_t expression, int32_t jaw) {
    if (jaw != 0) {
        int open = Character_FindExpression(model, "boca aberta");
        if (open >= 0) return (uint8_t)open;
    }
    return expression;
}

static void unload(uint32_t i) {
    const CharData *d = &g_CharData[i];
    for (uint32_t p = 0; p < g_Characters[i].part_count; p++) {
        d->parts[p].verts = NULL;
        d->parts[p].tris = NULL;
    }
    for (uint32_t k = 0; k < g_Characters[i].clip_count; k++) d->clips[k].poses = NULL;
    g_CharLoaded[i] = 0;
}

/* Lê o personagem i no topo do espaço e liga as peças e os clipes aos dados. 0 = não coube ou o arquivo não confere. */
static int load_one(uint32_t i) {
    const CharData *d = &g_CharData[i];
    uint32_t room = (d->bytes + 2047u) & ~2047u; /* o CD lê setores inteiros */
    if (d->bytes < 16u || s_pool_top + room > g_CharPoolBytes) return 0;
    uint8_t *base = g_CharPool + s_pool_top;
    /* 01/11: a leitura do CD pode chegar corrompida (no console e no emulador, uma em muitas): a soma pega, e o arquivo
     * é lido de novo, até 3 vezes, antes de dar a falha (o gate do MeuJogoPS1 viu a 1ª leitura errada e a 2ª certa) */
    uint32_t sum = 0;
    for (int tentativa = 1;; tentativa++) {
        int n = Assets_ReadCdFile(d->cd_path, base, (int)room);
        s_reads++;
        if (n < (int)d->bytes) {
            printf("PS1ENGINE:CHARLOAD FAIL %s (%d de %u bytes)\n", d->cd_path, n, (unsigned)d->bytes);
            return 0;
        }
        sum = 0;
        for (uint32_t k = 16; k < d->bytes; k++) sum += base[k];
        if (memcmp(base, "PCHR", 4) == 0 && base[4] == 1 && base[6] == g_Characters[i].part_count &&
            base[8] == g_Characters[i].clip_count && sum == d->checksum) {
            if (tentativa > 1) printf("PS1ENGINE:CHARLOAD aviso: %s chegou certo na leitura %d\n", d->cd_path, tentativa);
            break;
        }
        if (tentativa >= 3) {
            printf("PS1ENGINE:CHARLOAD FAIL %s (cabecalho ou soma nao confere: %u x %u, %d leituras)\n", d->cd_path,
                   (unsigned)sum, (unsigned)d->checksum, tentativa);
            return 0;
        }
    }
    for (uint32_t p = 0; p < g_Characters[i].part_count; p++) {
        d->parts[p].verts = (const SVECTOR *)(base + d->part_offs[2 * p]);
        d->parts[p].tris = (const RenderTri *)(base + d->part_offs[2 * p + 1]);
    }
    for (uint32_t k = 0; k < g_Characters[i].clip_count; k++) d->clips[k].poses = (const CharPose *)(base + d->clip_offs[k]);
    g_CharLoaded[i] = 1;
    Character_LoadFace(&g_Characters[i]); /* o rosto com textura (DT-233): a TIM fica na VRAM */
    Character_LoadSkin(&g_Characters[i]); /* o corpo com textura (27/10): a TIM fica na VRAM */
    s_pool_top += room;
    return 1;
}

int Characters_LoadPermanent(void) {
    for (uint32_t i = 0; i < g_CharacterCount; i++) {
        if (g_CharLoaded[i]) unload(i);
    }
    s_pool_top = 0;
    int ok = 1;
    for (uint32_t i = 0; i < g_CharacterCount; i++) {
        if (g_CharData[i].permanent && !load_one(i)) ok = 0;
    }
    s_perm_top = s_pool_top;
    printf("PS1ENGINE:CHARLOAD fixos %u KB de %u KB do espaco\n", (unsigned)(s_perm_top / 1024u), (unsigned)(g_CharPoolBytes / 1024u));
    return ok;
}

void Characters_ReleaseEnemies(void) {
    for (uint32_t i = 0; i < g_CharacterCount; i++) {
        if (g_CharLoaded[i] && !g_CharData[i].permanent) unload(i);
    }
    s_pool_top = s_perm_top;
}

int Character_IsLoaded(const CharModel *model) {
    int i = model_index(model);
    return i >= 0 && g_CharLoaded[i];
}

int Character_Require(const CharModel *model) {
    int i = model_index(model);
    if (i < 0) return 0;
    if (g_CharLoaded[i]) return 1;
    if (load_one((uint32_t)i)) return 1;
    if (g_CharData[i].permanent) return 0;
    printf("PS1ENGINE:CHARLOAD aviso: soltou os inimigos para ler %s\n", model->name);
    Characters_ReleaseEnemies();
    return load_one((uint32_t)i);
}

uint32_t Characters_PoolUsed(void) { return s_pool_top; }
uint32_t Characters_Reads(void) { return s_reads; }

const CharModel *Character_Find(const char *name) {
    for (uint32_t i = 0; i < g_CharacterCount; i++) {
        if (strcmp(g_Characters[i].name, name) == 0) return &g_Characters[i];
    }
    return NULL;
}

int Character_FindClip(const CharModel *model, const char *clip_name) {
    if (!model) return -1;
    for (int i = 0; i < model->clip_count; i++) {
        if (strcmp(model->clips[i].name, clip_name) == 0) return i;
    }
    return -1;
}

void Character_Init(CharInstance *c, const CharModel *model) {
    memset(c, 0, sizeof(*c));
    c->model = model;
    c->clip = (model && model->clip_count > 0) ? 0 : -1;
}

void Character_Play(CharInstance *c, int clip, int restart) {
    if (!c->model || clip < 0 || clip >= c->model->clip_count) return;
    if (clip == c->clip && !restart) return;
    /* F26: só quem já estava animando (hz != 0) troca suave; a pose de agora fica parada e some aos poucos */
    if (c->clip >= 0 && c->hz != 0 && c->model->clips[c->clip].poses) {
        c->de_clip = c->clip;
        c->de_frame = c->frame;
        c->troca = 4096;
    }
    c->clip = (int16_t)clip;
    c->frame = 0;
    c->acc = 0;
    c->finished = 0;
}

void Character_Advance(CharInstance *c, uint32_t vblanks, uint32_t video_hz) {
    if (c->troca && video_hz) { /* F26: a pose de onde veio some em CHAR_TROCA_MS */
        uint32_t d = vblanks * 4096u * 1000u / (video_hz * CHAR_TROCA_MS);
        c->troca = d >= c->troca ? 0 : (uint16_t)(c->troca - d);
    }
    if (!c->model || c->clip < 0 || c->finished || video_hz == 0) return;
    const CharClip *cl = &c->model->clips[c->clip];
    if (vblanks > video_hz) vblanks = video_hz; /* pausa longa (carregamento): não pula mais que 1 s */
    c->hz = (uint16_t)video_hz;
    c->acc += vblanks * cl->fps;
    while (c->acc >= video_hz) {
        c->acc -= video_hz;
        if ((uint32_t)c->frame + 1u < cl->frame_count) {
            c->frame++;
        } else if (cl->loop) {
            c->frame = 0;
        } else {
            c->finished = 1; /* para na última pose */
            c->acc = 0;
            break;
        }
    }
}

/* Pose a, ou entre a e b na fração f (Q12), pelo caminho curto do quatérnio, sem montar a matriz (q[0..3] o quatérnio
 * Q14 sem normalizar, q[4..6] a posição). Contas iguais às do CharPoseCodec.Lerp do Studio. */
static void pose_sample(const CharPose *a, const CharPose *b, int32_t f, int32_t q[7]) {
    int32_t w = a->q[0], x = a->q[1], y = a->q[2], z = a->q[3];
    int32_t tx = a->t[0], ty = a->t[1], tz = a->t[2];
    if (b && f > 0) {
        int32_t bw = b->q[0], bx = b->q[1], by = b->q[2], bz = b->q[3];
        if (w * bw + x * bx + y * by + z * bz < 0) {
            bw = -bw;
            bx = -bx;
            by = -by;
            bz = -bz;
        }
        w += ((bw - w) * f) >> 12;
        x += ((bx - x) * f) >> 12;
        y += ((by - y) * f) >> 12;
        z += ((bz - z) * f) >> 12;
        tx += ((b->t[0] - tx) * f) >> 12;
        ty += ((b->t[1] - ty) * f) >> 12;
        tz += ((b->t[2] - tz) * f) >> 12;
    }
    q[0] = w;
    q[1] = x;
    q[2] = y;
    q[3] = z;
    q[4] = tx;
    q[5] = ty;
    q[6] = tz;
}

/* A matriz da pose; M = R(q)/|q|² (o quatérnio interpolado ou misturado não precisa ter tamanho 1). Contas iguais às do
 * CharPoseCodec.ToGte do Studio. */
static void quat_matrix(const int32_t q[7], MATRIX *m) {
    int32_t w = q[0], x = q[1], y = q[2], z = q[3];
    int32_t n2 = (w * w + x * x + y * y + z * z) >> 14;
    if (n2 <= 0) n2 = 1;
    int32_t s = (2 << 28) / n2; /* Q14 de 2/|q|² */
    int32_t xx = (x * x) >> 14, yy = (y * y) >> 14, zz = (z * z) >> 14;
    int32_t xy = (x * y) >> 14, xz = (x * z) >> 14, yz = (y * z) >> 14;
    int32_t wx = (w * x) >> 14, wy = (w * y) >> 14, wz = (w * z) >> 14;
    /* faixa (P17, as 9 multiplicações abaixo): s = 2^29 / n2 e cada soma (yy + zz, xy - wz...) vai até n2 em módulo,
     * então s x soma <= 2^29: longe de 2^31 */
    m->m[0][0] = (int16_t)(4096 - ((s * (yy + zz)) >> 16));
    m->m[0][1] = (int16_t)((s * (xy - wz)) >> 16);
    m->m[0][2] = (int16_t)((s * (xz + wy)) >> 16);
    m->m[1][0] = (int16_t)((s * (xy + wz)) >> 16);
    m->m[1][1] = (int16_t)(4096 - ((s * (xx + zz)) >> 16));
    m->m[1][2] = (int16_t)((s * (yz - wx)) >> 16);
    m->m[2][0] = (int16_t)((s * (xz - wy)) >> 16);
    m->m[2][1] = (int16_t)((s * (yz + wx)) >> 16);
    m->m[2][2] = (int16_t)(4096 - ((s * (xx + yy)) >> 16));
    m->t[0] = q[4];
    m->t[1] = q[5];
    m->t[2] = q[6];
}

static void pose_matrix(const CharPose *a, const CharPose *b, int32_t f, MATRIX *m) {
    int32_t q[7];
    pose_sample(a, b, f, q);
    quat_matrix(q, m);
}

void Character_PoseAt(const CharModel *model, int clip, uint32_t key, uint32_t part, int32_t frac, MATRIX *out) {
    const CharClip *cl = &model->clips[clip];
    if (!cl->poses) { /* não lido do CD */
        memset(out, 0, sizeof(*out));
        return;
    }
    uint32_t next = key + 1u < cl->frame_count ? key + 1u : (cl->loop ? 0u : key);
    pose_matrix(&cl->poses[key * model->part_count + part], &cl->poses[next * model->part_count + part], frac, out);
}

static int instance_sample(const CharInstance *c, uint32_t part, int32_t q[7]);

int Character_PoseMatrix(const CharInstance *c, uint32_t part, MATRIX *out) {
    if (!c->model || c->clip < 0 || part >= c->model->part_count || !c->model->clips[c->clip].poses) return 0;
    if (c->troca) { /* F26: no meio da troca, a mistura com a pose de onde veio */
        int32_t q[7];
        instance_sample(c, part, q);
        quat_matrix(q, out);
        return 1;
    }
    /* fração até a próxima pose: o resto do tempo (acc, em quadros de vídeo x fps) sobre a taxa de vídeo */
    int32_t frac = (c->finished || c->hz == 0) ? 0 : (int32_t)((c->acc << 12) / c->hz);
    Character_PoseAt(c->model, c->clip, c->frame, part, frac, out);
    return 1;
}

/* ------------------------------------------------------------------ a postura da mira (Bloco 1, 29/10) */

/*
 * Mirando, o tronco do jogador inclina para cima (a mira na cabeça) ou para baixo (nas pernas), girando em volta da
 * junta do tronco com a cabeça, os braços e a arma juntos; e a cabeça olha para o inimigo dentro do cone de 15 graus.
 * As poses das peças são do espaço do personagem (já com a hierarquia), então o giro vale para cada peça de cima.
 */
static const CharModel *s_aim_model;
static int32_t s_tilt_c = 4096, s_tilt_s, s_look_c = 4096, s_look_s;
static int32_t s_aim_pivot[3];
static int s_aim_pivot_ok;

static int32_t s_aim_tilt, s_aim_look;

void Character_GetAimPose(const CharModel **model, int32_t *tilt, int32_t *look) {
    *model = s_aim_model;
    *tilt = s_aim_tilt;
    *look = s_aim_look;
}

void Character_SetAimPose(const CharModel *model, int32_t tilt, int32_t look) {
    s_aim_model = (tilt || look) ? model : NULL;
    s_aim_tilt = tilt;
    s_aim_look = look;
    s_tilt_s = isin(tilt);
    s_tilt_c = icos(tilt);
    s_look_s = isin(look);
    s_look_c = icos(look);
}

static int aim_upper(const char *n) {
    return n && (!strncmp(n, "Tronco", 6) || !strncmp(n, "Cabe", 4) || !strncmp(n, "Bra", 3) || !strncmp(n, "Antebra", 7) ||
                 !strncmp(n, "Arma", 4));
}

static void aim_override(const CharModel *model, uint32_t p, MATRIX *pose) {
    if (model != s_aim_model) return;
    const char *n = model->parts[p].name;
    if (n && !strncmp(n, "Tronco", 6)) {
        s_aim_pivot[0] = pose->t[0];
        s_aim_pivot[1] = pose->t[1];
        s_aim_pivot[2] = pose->t[2];
        s_aim_pivot_ok = 1;
    }
    if (!s_aim_pivot_ok || !aim_upper(n)) return;
    /* em volta do eixo X (o lado do personagem) pela junta do tronco: y' = c.y - s.z, z' = s.y + c.z (Y para baixo:
     * o ângulo positivo leva a frente para cima) */
    int32_t c = s_tilt_c, s = s_tilt_s;
    for (int j = 0; j < 3; j++) {
        int32_t y = pose->m[1][j], z = pose->m[2][j];
        pose->m[1][j] = (int16_t)((c * y - s * z) >> 12);
        pose->m[2][j] = (int16_t)((s * y + c * z) >> 12);
    }
    int32_t ty = pose->t[1] - s_aim_pivot[1], tz = pose->t[2] - s_aim_pivot[2];
    pose->t[1] = s_aim_pivot[1] + ((c * ty - s * tz) >> 12);
    pose->t[2] = s_aim_pivot[2] + ((s * ty + c * tz) >> 12);
    if (!strncmp(n, "Cabe", 4) && s_look_s) {
        /* a cabeça olha: em volta do Y dela mesma, x' = c.x + s.z, z' = -s.x + c.z */
        int32_t lc = s_look_c, ls = s_look_s;
        for (int j = 0; j < 3; j++) {
            int32_t x = pose->m[0][j], z = pose->m[2][j];
            pose->m[0][j] = (int16_t)((lc * x + ls * z) >> 12);
            pose->m[2][j] = (int16_t)((-ls * x + lc * z) >> 12);
        }
    }
}

/* ------------------------------------------------------------------ o IK dos pés (DT-190) */

static const CharModel *s_ik_model;
static int32_t s_ik_dy[CHAR_LEGS_MAX];
static uint32_t s_ik_solves;
#define IK_PARTS (2 * CHAR_LEGS_MAX)
static uint8_t s_ik_part[IK_PARTS];
static MATRIX s_ik_mat[IK_PARTS];
static int s_ik_n;

const CharLegSet *Character_Legs(const CharModel *model) {
    int mi = model_index(model);
    if (mi < 0 || !&g_CharLegSetCount || !g_CharLegs) return NULL; /* o characters_data.c não tem a tabela */
    for (uint32_t i = 0; i < g_CharLegSetCount; i++)
        if (g_CharLegs[i].character == (uint8_t)mi) return &g_CharLegs[i];
    return NULL;
}

void Character_SetFootIK(const CharModel *model, const int32_t dy[CHAR_LEGS_MAX]) {
    s_ik_model = model;
    for (int i = 0; i < CHAR_LEGS_MAX; i++) s_ik_dy[i] = dy ? dy[i] : 0;
}

uint32_t Character_IkSolves(void) { return s_ik_solves; }

/* raiz inteira (para baixo) */
static uint32_t ik_isqrt(uint32_t v) {
    uint32_t r = 0, bit = 1u << 30;
    while (bit > v) bit >>= 2;
    while (bit) {
        if (v >= r + bit) {
            v -= r + bit;
            r = (r >> 1) + bit;
        } else {
            r >>= 1;
        }
        bit >>= 2;
    }
    return r;
}

/* o comprimento de um vetor de unidades (as pernas: até ~8 m por eixo cabem) */
static int32_t ik_len(const int32_t v[3]) {
    return (int32_t)ik_isqrt((uint32_t)(v[0] * v[0]) + (uint32_t)(v[1] * v[1]) + (uint32_t)(v[2] * v[2]));
}

/* o vetor com comprimento 4096 (Q12); devolve o comprimento de antes (0 = nulo) */
static int32_t ik_norm(int32_t v[3]) {
    int32_t l = ik_len(v);
    if (l > 0)
        for (int i = 0; i < 3; i++) v[i] = v[i] * 4096 / l;
    return l;
}

/* a rotação de ângulo (cos c, sen s em Q12) em volta do eixo n (Q12, tamanho 4096): a fórmula de Rodrigues */
static void ik_rot(const int32_t n[3], int32_t c, int32_t s, int32_t r[3][3]) {
    int32_t k = 4096 - c;
    int32_t x[3][3] = { { 0, -n[2], n[1] }, { n[2], 0, -n[0] }, { -n[1], n[0], 0 } };
    for (int i = 0; i < 3; i++)
        for (int j = 0; j < 3; j++) r[i][j] = (i == j ? c : 0) + ((s * x[i][j]) >> 12) + ((k * ((n[i] * n[j]) >> 12)) >> 12);
}

static void ik_rot_matrix(const int32_t r[3][3], MATRIX *m) {
    int32_t o[3][3];
    for (int i = 0; i < 3; i++)
        for (int j = 0; j < 3; j++) o[i][j] = (r[i][0] * m->m[0][j] + r[i][1] * m->m[1][j] + r[i][2] * m->m[2][j]) >> 12;
    for (int i = 0; i < 3; i++)
        for (int j = 0; j < 3; j++) m->m[i][j] = (int16_t)o[i][j];
}

static void ik_rot_vec(const int32_t r[3][3], const int32_t v[3], int32_t o[3]) {
    for (int i = 0; i < 3; i++) o[i] = (r[i][0] * v[0] + r[i][1] * v[1] + r[i][2] * v[2]) >> 12;
}

/* o seno (Q12, positivo) de um cosseno Q12. P05: o 4096² − c² não estoura porque quem chama limita c a ±4096 antes
 * (4096² = 2^24) */
static int32_t ik_sin(int32_t c) {
    int32_t q = 4096 * 4096 - c * c;
    return q > 0 ? (int32_t)ik_isqrt((uint32_t)q) : 0;
}

int Character_SolveLeg(MATRIX *th, MATRIX *sh, const int16_t sole[3], int32_t dy) {
    if (dy == 0) return 0;
    int32_t H[3] = { th->t[0], th->t[1], th->t[2] }, K[3] = { sh->t[0], sh->t[1], sh->t[2] }, A[3];
    for (int i = 0; i < 3; i++) A[i] = ((sh->m[i][0] * sole[0] + sh->m[i][1] * sole[1] + sh->m[i][2] * sole[2]) >> 12) + K[i];
    int32_t T[3] = { A[0], A[1] + dy, A[2] };
    int32_t t[3] = { K[0] - H[0], K[1] - H[1], K[2] - H[2] }, s[3] = { A[0] - K[0], A[1] - K[1], A[2] - K[2] };
    int32_t ht[3] = { T[0] - H[0], T[1] - H[1], T[2] - H[2] };
    int32_t L1 = ik_len(t), L2 = ik_len(s), d = ik_len(ht);
    if (L1 < 16 || L2 < 16) return 0;
    int32_t dmin = (L1 > L2 ? L1 - L2 : L2 - L1) + 4, dmax = L1 + L2 - 4;
    if (d > dmax) d = dmax;
    if (d < dmin) d = dmin;
    /* 1. o joelho: o ângulo de fora (entre a coxa e a canela) que dá a distância d (a lei dos cossenos). A diretiva dá
     * o de dentro, cos(joelho) = (l1² + l2² − d²) / (2·l1·l2); o de fora é o suplemento, cos = −(...): o sinal de menos
     * é de propósito, não "conserte".
     * P05 (13/11/2026): com L1 = L2 = 4096 (4 m), ((...) >> 6) * 4096 passava de 2^31. As três medidas descem pelo
     * mesmo deslocamento até a maior caber em 2048 (o cosseno é uma razão: a escala não muda); aí o numerador >> 6 fica
     * até 2^17 e vezes 4096 até 2^29. Até 2 m (as pernas comuns) nada muda. Faixa: pernas de 16 unidades até o
     * ik_len aguentar (uns 8 m por eixo); abaixo de 16 a função já sai antes */
    int32_t l1 = L1, l2 = L2, dd = d;
    while (l1 > 2048 || l2 > 2048 || dd > 2048) {
        l1 >>= 1;
        l2 >>= 1;
        dd >>= 1;
    }
    int32_t den = (2 * l1 * l2) >> 6;
    if (den <= 0) return 0;
    int32_t cd = -(((l1 * l1 + l2 * l2 - dd * dd) >> 6) * 4096 / den);
    int32_t tn[3] = { t[0], t[1], t[2] }, sn[3] = { s[0], s[1], s[2] };
    ik_norm(tn);
    ik_norm(sn);
    int32_t c0 = (tn[0] * sn[0] + tn[1] * sn[1] + tn[2] * sn[2]) >> 12;
    if (cd > 4096) cd = 4096;
    if (cd < -4096) cd = -4096;
    int32_t sd = ik_sin(cd), s0 = ik_sin(c0);
    int32_t cphi = (cd * c0 + sd * s0) >> 12, sphi = (sd * c0 - cd * s0) >> 12;
    /* o eixo da dobra: coxa × canela; com a perna reta, o -X da coxa (o joelho vai para a frente) */
    int32_t n[3] = { (tn[1] * sn[2] - tn[2] * sn[1]) >> 12, (tn[2] * sn[0] - tn[0] * sn[2]) >> 12, (tn[0] * sn[1] - tn[1] * sn[0]) >> 12 };
    if (ik_len(n) < 64) {
        n[0] = -th->m[0][0];
        n[1] = -th->m[1][0];
        n[2] = -th->m[2][0];
    }
    if (!ik_norm(n)) return 0;
    int32_t r1[3][3];
    ik_rot(n, cphi, sphi, r1);
    ik_rot_matrix(r1, sh);
    int32_t s2[3];
    ik_rot_vec(r1, s, s2);
    /* 2. a perna inteira gira no quadril: do quadril até a sola nova, para o quadril até o alvo */
    int32_t u[3] = { K[0] + s2[0] - H[0], K[1] + s2[1] - H[1], K[2] + s2[2] - H[2] }, v[3] = { ht[0], ht[1], ht[2] };
    ik_norm(u);
    ik_norm(v);
    int32_t m[3] = { (u[1] * v[2] - u[2] * v[1]) >> 12, (u[2] * v[0] - u[0] * v[2]) >> 12, (u[0] * v[1] - u[1] * v[0]) >> 12 };
    int32_t spsi = ik_len(m), cpsi = (u[0] * v[0] + u[1] * v[1] + u[2] * v[2]) >> 12;
    if (spsi >= 8 && ik_norm(m)) {
        int32_t r2[3][3], k2[3];
        ik_rot(m, cpsi, spsi, r2);
        ik_rot_matrix(r2, th);
        ik_rot_matrix(r2, sh);
        ik_rot_vec(r2, t, k2);
        sh->t[0] = H[0] + k2[0];
        sh->t[1] = H[1] + k2[1];
        sh->t[2] = H[2] + k2[2];
    }
    s_ik_solves++;
    return 1;
}

/* a pose da peça: de uma instância (w = NULL) ou das camadas da mistura */
static int ik_pose(const CharInstance *const *layers, const int32_t *w, int n, uint32_t p, MATRIX *out) {
    return w == NULL ? Character_PoseMatrix(layers[0], p, out) : Character_BlendMatrix(layers, w, n, p, out);
}

int Character_Soles(const CharInstance *const *layers, const int32_t *w, int n, int32_t out[CHAR_LEGS_MAX][3]) {
    const CharLegSet *ls = n > 0 && layers[0] ? Character_Legs(layers[0]->model) : NULL;
    if (!ls) return 0;
    int k = 0;
    for (; k < ls->leg_count && k < CHAR_LEGS_MAX; k++) {
        MATRIX sh;
        if (!ik_pose(layers, w, n, ls->legs[k].shin, &sh)) return 0;
        const int16_t *so = ls->legs[k].sole;
        for (int i = 0; i < 3; i++) out[k][i] = ((sh.m[i][0] * so[0] + sh.m[i][1] * so[1] + sh.m[i][2] * so[2]) >> 12) + sh.t[i];
    }
    return k;
}

/* antes do desenho: as pernas pedidas pelo Character_SetFootIK (só para este modelo, uma vez) */
static void ik_prepare(const CharModel *model, const CharInstance *const *layers, const int32_t *w, int n) {
    s_ik_n = 0;
    if (!model || model != s_ik_model) return;
    s_ik_model = NULL;
    const CharLegSet *ls = Character_Legs(model);
    for (int k = 0; ls && k < ls->leg_count && k < CHAR_LEGS_MAX; k++) {
        if (s_ik_dy[k] == 0) continue;
        MATRIX th, sh;
        if (!ik_pose(layers, w, n, ls->legs[k].thigh, &th) || !ik_pose(layers, w, n, ls->legs[k].shin, &sh)) continue;
        if (!Character_SolveLeg(&th, &sh, ls->legs[k].sole, s_ik_dy[k])) continue;
        s_ik_part[s_ik_n] = ls->legs[k].thigh;
        s_ik_mat[s_ik_n++] = th;
        s_ik_part[s_ik_n] = ls->legs[k].shin;
        s_ik_mat[s_ik_n++] = sh;
    }
}

/* a matriz da perna resolvida, se a peça é uma delas */
static int ik_override(uint32_t p, MATRIX *pose) {
    for (int i = 0; i < s_ik_n; i++) {
        if (s_ik_part[i] == p) {
            *pose = s_ik_mat[i];
            return 1;
        }
    }
    return 0;
}

/* F60: as peças que o último Character_Draw/DrawBlend mandou desenhar (fora as soltas e os acessórios longe) */
static uint16_t s_pecas_desenhadas;
uint32_t Character_PecasDesenhadas(void) { return s_pecas_desenhadas; }

uint32_t Character_TriangleCount(const CharModel *model) {
    uint32_t n = 0;
    for (uint32_t i = 0; model && i < model->part_count; i++) n += model->parts[i].tri_count;
    return n;
}

/* 10/11/2026: 9 m (eram 4): com a câmera que segue (3 m atrás e 3 m acima), o acessório de quem anda ao lado do
 * jogador sumia da mão (o Hollow Creek). */
#define CHAR_LOD_LONGE 9216 /* 9 m na frente da câmera */

/* o acessório preso num osso (a arma, a câmera de ombro): pelo nome (o índice não diz: no jogo de exemplo as pernas vêm
 * depois da arma, e o bicho de quatro patas tem mais peças) */
static int acessorio(const char *n) {
    return n && ((n[0] == 'A' && n[1] == 'r' && n[2] == 'm' && n[3] == 'a' && !n[4]) ||
                 (n[0] == 'C' && n[1] == 'a' && n[2] == 'm' && n[3] == 'e' && n[4] == 'r' && n[5] == 'a' && !n[6]));
}

/* F60 (08/12): a tampa da junta. Onde a peça se soltou fica um hexágono virado para a câmera, na origem da peça (a junta),
 * da grossura dela (a média das 2 medidas menores da caixa, ao meio) e na cor do 1º triângulo dela pela metade: o corte
 * escuro sem cor nova (cada jogo segue a cor do próprio modelo). As 2 voltas: a de costas a GPU corta. A grossura de cada
 * peça é medida uma vez (as 4 últimas guardadas). */
#define TAMPA_LADOS 6
static SVECTOR s_tampa_v[TAMPA_LADOS + 1];
static RenderTri s_tampa_t[TAMPA_LADOS * 2];
static uint16_t s_tampas;
static struct { const CharPart *part; int16_t raio; } s_tampa_raio[4];
static uint8_t s_tampa_prox;
uint32_t Character_TampasDesenhadas(void) { return s_tampas; }

static int32_t tampa_raio(const CharPart *part) {
    for (int k = 0; k < 4; k++)
        if (s_tampa_raio[k].part == part) return s_tampa_raio[k].raio;
    int32_t mn[3] = { 32767, 32767, 32767 }, mx[3] = { -32768, -32768, -32768 };
    for (uint32_t i = 0; i < part->vert_count; i++) {
        const int16_t v[3] = { part->verts[i].vx, part->verts[i].vy, part->verts[i].vz };
        for (int e = 0; e < 3; e++) {
            if (v[e] < mn[e]) mn[e] = v[e];
            if (v[e] > mx[e]) mx[e] = v[e];
        }
    }
    int32_t d[3] = { mx[0] - mn[0], mx[1] - mn[1], mx[2] - mn[2] };
    int maior = d[0] >= d[1] ? (d[0] >= d[2] ? 0 : 2) : (d[1] >= d[2] ? 1 : 2);
    int32_t r = (d[0] + d[1] + d[2] - d[maior]) / 4; /* a média das 2 menores, ao meio */
    if (r < 16) r = 16;
    if (r > 512) r = 512;
    s_tampa_raio[s_tampa_prox].part = part;
    s_tampa_raio[s_tampa_prox].raio = (int16_t)r;
    s_tampa_prox = (uint8_t)((s_tampa_prox + 1u) & 3u);
    return r;
}

static uint32_t draw_tampa(const CharPart *part, const MATRIX *part_world, const MATRIX *view, uint32_t *ot, uint32_t ot_length,
                           uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size) {
    if (!part->verts || !part->tri_count || !part->vert_count) return 0;
    static const int16_t cs[TAMPA_LADOS][2] = { { 4096, 0 }, { 2048, 3547 }, { -2048, 3547 }, { -4096, 0 }, { -2048, -3547 }, { 2048, -3547 } };
    int32_t r = tampa_raio(part);
    s_tampa_v[0].vx = s_tampa_v[0].vy = s_tampa_v[0].vz = 0;
    for (int k = 0; k < TAMPA_LADOS; k++) {
        s_tampa_v[k + 1].vx = (int16_t)((cs[k][0] * r) >> 12);
        s_tampa_v[k + 1].vy = (int16_t)((cs[k][1] * r) >> 12);
        s_tampa_v[k + 1].vz = 0;
    }
    const RenderTri *base = &part->tris[0];
    for (int k = 0; k < TAMPA_LADOS; k++) {
        uint16_t a = (uint16_t)(k + 1), b = (uint16_t)(k + 1 < TAMPA_LADOS ? k + 2 : 1);
        RenderTri *t = &s_tampa_t[k * 2];
        t[0].i0 = 0, t[0].i1 = a, t[0].i2 = b;
        t[1].i0 = 0, t[1].i1 = b, t[1].i2 = a;
        for (int s = 0; s < 2; s++) {
            t[s].r = (uint8_t)(base->r >> 1), t[s].g = (uint8_t)(base->g >> 1), t[s].b = (uint8_t)(base->b >> 1), t[s].pad = 0;
            t[s].n.vx = t[s].n.vy = 0;
            t[s].n.vz = s ? 4096 : -4096;
            t[s].n.pad = 0;
        }
    }
    /* virado para a câmera: a rotação inversa da vista (a transposta) e o lugar da junta */
    MATRIX bb;
    for (int i = 0; i < 3; i++)
        for (int j = 0; j < 3; j++) bb.m[i][j] = view->m[j][i];
    bb.t[0] = part_world->t[0], bb.t[1] = part_world->t[1], bb.t[2] = part_world->t[2];
    uint32_t n = RoomRender_DrawTris(s_tampa_v, s_tampa_t, TAMPA_LADOS * 2, &bb, view, ot, ot_length, prim_pool, prim_offset, pool_size);
    s_tampas += n > 0;
    return n;
}

uint32_t Character_Draw(const CharInstance *c, const MATRIX *world, const MATRIX *view, uint32_t *ot, uint32_t ot_length,
                        uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size) {
    uint32_t drawn = 0;
    if (!c->model) return 0;
    /* o lip-sync (item 52b): a mandíbula de quem fala gira pela tabela da fala */
    int jaw_part = (LipSync_Active() || Voz_Falante() == c->model) ? LipSync_JawPart(c->model) : -1; /* a fala ou a voz do NPC */
    int32_t jaw = jaw_part >= 0 ? LipSync_JawFor(c->model) : 0;
    /* a variação de cor por faixa desta instância (item 53f) e a expressão do rosto (DT-233) */
    RoomRender_SetBandTint(Character_Palette(c->model, c->palette));
    uint8_t expression = face_now(c->model, c->face, jaw);
    ik_prepare(c->model, &c, NULL, 1); /* o IK dos pés pedido para este desenho (DT-190) */
    if (s_aim_model) s_aim_pivot_ok = 0;
    RoomRender_BeginModelLight(world); /* a luz do lugar uma vez para o personagem todo (29/10) */
    /* DT-445 (03/11): o nível de detalhe sem memória nova. Os acessórios presos num osso (a arma, a câmera de ombro do
     * Arthur), com o personagem a mais de CHAR_LOD_LONGE da câmera, viram poucos pixels e não são desenhados. Uma malha
     * leve inteira não cabia: o espaço dos personagens (o grupo da sala de estar, com a Claire, o Arthur e o Otis) e a
     * pilha estão no limite */
    int32_t prof = ((view->m[2][0] * world->t[0] + view->m[2][1] * world->t[1] + view->m[2][2] * world->t[2]) >> 12) + view->t[2];
    int longe = prof > CHAR_LOD_LONGE;
    s_pecas_desenhadas = 0;
    s_tampas = 0;
    for (uint32_t p = 0; p < c->model->part_count; p++) {
        if (longe && acessorio(c->model->parts[p].name)) continue;
        if (p < 16u && ((c->soltas >> p) & 1u)) { /* F60: a peça solta vira pedaço (pedacos.c); fica a tampa da junta */
            MATRIX pose, pw;
            if (Character_PoseMatrix(c, p, &pose)) {
                CompMatrix((MATRIX *)world, &pose, &pw);
                drawn += draw_tampa(&c->model->parts[p], &pw, view, ot, ot_length, prim_pool, prim_offset, pool_size);
            }
            continue;
        }
        s_pecas_desenhadas++;
        MATRIX pose;
        if (!Character_PoseMatrix(c, p, &pose)) break;
        ik_override(p, &pose);
        if (s_aim_model == c->model) aim_override(c->model, p, &pose); /* a postura da mira (Bloco 1) */
        if ((int)p == jaw_part) LipSync_ApplyJaw(&pose, jaw);
        MATRIX part_world;
        CompMatrix((MATRIX *)world, &pose, &part_world); /* mundo do personagem · pose da peça */
        const CharPart *part = &c->model->parts[p];
        if (!part->verts) break; /* não lido do CD */
        drawn += draw_part(c->model, p, expression, part, &part_world, view, ot, ot_length, prim_pool, prim_offset, pool_size);
    }
    RoomRender_EndModelLight();
    RoomRender_SetBandTint(NULL);
    return drawn;
}

uint32_t Character_DrawPeca(const CharModel *m, uint32_t p, const MATRIX *world, const MATRIX *view, uint32_t *ot, uint32_t ot_length,
                            uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size) {
    if (!m || p >= m->part_count || !m->parts[p].verts) return 0;
    RoomRender_BeginModelLight(world);
    uint32_t n = draw_part(m, p, 0, &m->parts[p], world, view, ot, ot_length, prim_pool, prim_offset, pool_size);
    RoomRender_EndModelLight();
    return n;
}

uint32_t Character_DrawFantasma(const CharInstance *c, const MATRIX *world, const MATRIX *view, uint32_t *ot, uint32_t ot_length,
                                uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size, uint8_t r, uint8_t g, uint8_t b) {
    RoomRender_Fantasma(1, r, g, b);
    uint32_t n = Character_Draw(c, world, view, ot, ot_length, prim_pool, prim_offset, pool_size);
    RoomRender_Fantasma(0, 0, 0, 0);
    return n;
}

const CharPaletteSet *Character_PaletteSet(const CharModel *model) {
    if (!model || !&g_CharPaletteSetCount || !g_CharPalettes) return NULL; /* o characters_data.c não tem a tabela */
    uint32_t idx = (uint32_t)(model - g_Characters);
    for (uint32_t i = 0; i < g_CharPaletteSetCount; i++)
        if (g_CharPalettes[i].character == idx) return &g_CharPalettes[i];
    return NULL;
}

uint8_t Character_PaletteCount(const CharModel *model) {
    const CharPaletteSet *s = Character_PaletteSet(model);
    return s ? s->count : 0;
}

const CharBandTint *Character_Palette(const CharModel *model, uint8_t palette) {
    const CharPaletteSet *s = palette ? Character_PaletteSet(model) : NULL;
    if (!s || palette > s->count || !s->tints) return NULL;
    return &s->tints[(palette - 1) * CHAR_BANDS];
}

/* ------------------------------------------------------------------ a mistura de animações (item 52d) */

void Blend_Weights(int32_t f, int32_t s, int32_t walk, int32_t run, int has_run, int has_left, int has_right, int32_t w[BLEND_N]) {
    for (int k = 0; k < BLEND_N; k++) w[k] = 0;
    int32_t af = f < 0 ? -f : f, as = s < 0 ? -s : s, m = af > as ? af : as;
    if (m <= 0 || walk <= 0) {
        w[BLEND_PARADO] = 4096;
        return;
    }
    int side = s > 0 ? has_right : (s < 0 && has_left);
    int32_t a = side ? (int32_t)(((int64_t)as << 12) / (af + as)) : 0;
    int sc = s > 0 ? BLEND_LADO_DIR : BLEND_LADO_ESQ;
    if (m <= walk) {
        int32_t t = (int32_t)(((int64_t)m << 12) / walk);
        w[BLEND_ANDAR] = (t * (4096 - a)) >> 12;
        if (side) w[sc] = (t * a) >> 12;
    } else {
        int32_t u = 4096;
        if (run > walk) {
            int64_t uu = ((int64_t)(m - walk) << 12) / (run - walk);
            u = uu < 4096 ? (int32_t)uu : 4096;
        }
        if (side) w[sc] = a;
        w[BLEND_ANDAR] = ((4096 - a) * (4096 - u)) >> 12;
        w[has_run ? BLEND_CORRER : BLEND_ANDAR] += ((4096 - a) * u) >> 12;
    }
    w[BLEND_PARADO] = 4096 - w[BLEND_ANDAR] - w[BLEND_CORRER] - w[BLEND_LADO_ESQ] - w[BLEND_LADO_DIR];
}

int32_t Blend_LeanTarget(int32_t speed_fix16, int32_t turn_units_per_s) {
    int64_t u = ((int64_t)(speed_fix16 >> 8) * turn_units_per_s) / 2509; /* g = 9,8 m/s² x 256 */
    if (u > BLEND_LEAN_MAX) u = BLEND_LEAN_MAX;
    if (u < -BLEND_LEAN_MAX) u = -BLEND_LEAN_MAX;
    return (int32_t)u;
}

int32_t Blend_LeanStep(int32_t lean, int32_t target) {
    int32_t d = target - lean;
    if (d == 0) return lean;
    int32_t step = d / 8;
    if (step == 0) step = d > 0 ? 1 : -1;
    return lean + step;
}

/* F26: no meio da troca, a mistura com a pose de onde veio; fora da linha, para o caminho de sempre (troca 0) não
 * crescer (o BLENDTEST mede o custo da mistura em linhas) */
static __attribute__((noinline)) void troca_mistura(const CharInstance *c, uint32_t part, int32_t q[7]) {
    const CharClip *de = c->de_clip >= 0 && c->de_clip < c->model->clip_count ? &c->model->clips[c->de_clip] : NULL;
    if (!de || !de->poses || c->de_frame >= de->frame_count) return;
    int32_t p[7];
    pose_sample(&de->poses[c->de_frame * c->model->part_count + part], NULL, 0, p);
    if (q[0] * p[0] + q[1] * p[1] + q[2] * p[2] + q[3] * p[3] < 0)
        for (int k = 0; k < 4; k++) p[k] = -p[k];
    for (int k = 0; k < 7; k++) q[k] += ((p[k] - q[k]) * (int32_t)c->troca) >> 12;
}

/* a pose (quatérnio e posição) da peça na camada agora, como o Character_PoseMatrix */
static int instance_sample(const CharInstance *c, uint32_t part, int32_t q[7]) {
    if (!c->model || c->clip < 0 || part >= c->model->part_count) return 0;
    const CharClip *cl = &c->model->clips[c->clip];
    if (!cl->poses) return 0;
    int32_t frac = (c->finished || c->hz == 0) ? 0 : (int32_t)((c->acc << 12) / c->hz);
    uint32_t key = c->frame, next = key + 1u < cl->frame_count ? key + 1u : (cl->loop ? 0u : key);
    pose_sample(&cl->poses[key * c->model->part_count + part], &cl->poses[next * c->model->part_count + part], frac, q);
    if (c->troca) troca_mistura(c, part, q);
    return 1;
}

int Character_Mask(const CharModel *model, int which, uint8_t out[CHAR_MASCARA_PECAS]) {
    if (!model) return 0;
    if (which == CHAR_MASCARA_TODO) {
        memset(out, 255, CHAR_MASCARA_PECAS);
        return 1;
    }
    const CharLegSet *ls = Character_Legs(model);
    if (!ls || ls->leg_count == 0) return 0;
    uint8_t perna[CHAR_MASCARA_PECAS];
    memset(perna, 0, sizeof perna);
    for (uint32_t l = 0; l < ls->leg_count && l < CHAR_LEGS_MAX; l++) {
        if (ls->legs[l].thigh < CHAR_MASCARA_PECAS) perna[ls->legs[l].thigh] = 1;
        if (ls->legs[l].shin < CHAR_MASCARA_PECAS) perna[ls->legs[l].shin] = 1;
    }
    for (uint32_t p = 0; p < model->part_count && p < CHAR_MASCARA_PECAS; p++)
        if (model->parts[p].name && !strncmp(model->parts[p].name, "Quadril", 7)) perna[p] = 1;
    for (uint32_t p = 0; p < CHAR_MASCARA_PECAS; p++)
        out[p] = (uint8_t)(p >= model->part_count ? 255 : ((which == CHAR_MASCARA_PERNAS) == (perna[p] != 0) ? 255 : 0));
    return 1;
}

int Character_BlendMatrix(const CharInstance *const *layers, const int32_t *w, int n, uint32_t part, MATRIX *out) {
    return Character_BlendMatrixMask(layers, w, NULL, n, part, out);
}

/* ------------------------------------------------------------------ P28: o root motion */

static int pelvis_of(const CharModel *m) {
    for (uint32_t p = 0; m && p < m->part_count; p++)
        if (m->parts[p].name && !strncmp(m->parts[p].name, "Quadril", 7)) return (int)p;
    return -1;
}

int Character_ClipHasRoot(const CharModel *model, int clip) {
    int pv = pelvis_of(model);
    if (pv < 0 || clip < 0 || clip >= model->clip_count) return 0;
    const CharClip *cl = &model->clips[clip];
    if (cl->loop || !cl->poses || cl->frame_count < 2) return 0;
    const CharPose *a = &cl->poses[pv], *b = &cl->poses[(cl->frame_count - 1u) * model->part_count + (uint32_t)pv];
    int32_t dx = b->t[0] - a->t[0], dz = b->t[2] - a->t[2];
    return dx * dx + dz * dz > CHAR_RAIZ_MIN * CHAR_RAIZ_MIN;
}

/* o quadril (x, z) agora, entre as duas poses, como o instance_sample */
static void root_pos(const CharInstance *c, int pv, int32_t out[2]) {
    const CharClip *cl = &c->model->clips[c->clip];
    int32_t frac = (c->finished || c->hz == 0) ? 0 : (int32_t)((c->acc << 12) / c->hz);
    uint32_t key = c->frame, next = key + 1u < cl->frame_count ? key + 1u : key;
    const CharPose *a = &cl->poses[key * c->model->part_count + (uint32_t)pv], *b = &cl->poses[next * c->model->part_count + (uint32_t)pv];
    out[0] = a->t[0] + (((b->t[0] - a->t[0]) * frac) >> 12);
    out[1] = a->t[2] + (((b->t[2] - a->t[2]) * frac) >> 12);
}

void Character_RootReset(CharRaiz *r) { memset(r, 0, sizeof *r); }

int Character_RootStep(const CharInstance *c, CharRaiz *r, int32_t fx, int32_t fz, int32_t *wx, int32_t *wz) {
    *wx = *wz = 0;
    if (!c->model || c->clip < 0) {
        r->clip1 = r->visto1 = 0;
        return 0;
    }
    if (c->clip + 1 != r->visto1 || c->frame < r->quadro) {
        /* outro clipe (ou o mesmo de novo): o root motion recomeça, se o clipe tiver */
        r->clip1 = 0;
        r->andou_w[0] = r->andou_w[1] = 0;
        if (Character_ClipHasRoot(c->model, c->clip)) {
            int pv = pelvis_of(c->model);
            const CharPose *a = &c->model->clips[c->clip].poses[pv];
            r->ini[0] = a->t[0];
            r->ini[1] = a->t[2];
            r->clip1 = (int16_t)(c->clip + 1);
        }
    }
    r->visto1 = (int16_t)(c->clip + 1);
    r->quadro = c->frame;
    if (!r->clip1) return 0;
    int32_t p[2];
    root_pos(c, pelvis_of(c->model), p);
    /* o caminho todo desde o quadro 0 levado ao mundo pela frente do dono (a mesma matriz do desenho: linha X = (fz, 0,
     * fx), linha Z = (-fx, 0, fz)), arredondado uma vez; o pedido é o que falta dele (o arredondamento não acumula, e o
     * que a parede segurou volta a ser pedido) */
    int32_t tx = p[0] - r->ini[0], tz = p[1] - r->ini[1];
    *wx = ((fz * tx + fx * tz + 2048) >> 12) - r->andou_w[0];
    *wz = ((-fx * tx + fz * tz + 2048) >> 12) - r->andou_w[1];
    return 1;
}

void Character_RootMoved(CharRaiz *r, int32_t wx, int32_t wz, int32_t fx, int32_t fz) {
    (void)fx;
    (void)fz;
    if (!r->clip1) return;
    r->andou_w[0] += wx;
    r->andou_w[1] += wz;
}

void Character_RootOffset(const CharRaiz *r, int32_t fx, int32_t fz, int32_t *ox, int32_t *oz) {
    (void)fx;
    (void)fz;
    *ox = *oz = 0;
    if (!r->clip1) return;
    *ox = r->andou_w[0];
    *oz = r->andou_w[1];
}

int Character_BlendMatrixMask(const CharInstance *const *layers, const int32_t *w, const uint8_t *const *masks, int n, uint32_t part,
                              MATRIX *out) {
    int32_t b[7], acc[7], p[7];
    if (n <= 0 || !instance_sample(layers[0], part, b)) return 0;
    for (int k = 0; k < 7; k++) acc[k] = b[k];
    for (int i = 1; i < n; i++) {
        int32_t f = w[i];
        /* P28: o peso desta camada nesta peça (255 = inteiro; a base fica com o resto) */
        if (masks && masks[i] && part < CHAR_MASCARA_PECAS && masks[i][part] != 255) f = (f * masks[i][part]) >> 8;
        if (f <= 0) continue;
        if (!instance_sample(layers[i], part, p)) return 0;
        if (b[0] * p[0] + b[1] * p[1] + b[2] * p[2] + b[3] * p[3] < 0)
            for (int k = 0; k < 4; k++) p[k] = -p[k];
        for (int k = 0; k < 7; k++) acc[k] += ((p[k] - b[k]) * f) >> 12;
    }
    quat_matrix(acc, out);
    return 1;
}

uint32_t Character_DrawBlend(const CharInstance *const *layers, const int32_t *w, int n, const MATRIX *world, const MATRIX *view,
                             uint32_t *ot, uint32_t ot_length, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size) {
    return Character_DrawBlendMask(layers, w, NULL, n, world, view, ot, ot_length, prim_pool, prim_offset, pool_size);
}

uint32_t Character_DrawBlendMask(const CharInstance *const *layers, const int32_t *w, const uint8_t *const *masks, int n, const MATRIX *world,
                                 const MATRIX *view, uint32_t *ot, uint32_t ot_length, uint8_t *prim_pool, uint32_t *prim_offset,
                                 uint32_t pool_size) {
    uint32_t drawn = 0;
    const CharModel *model = n > 0 ? layers[0]->model : NULL;
    if (!model) return 0;
    RoomRender_SetBandTint(Character_Palette(model, layers[0]->palette));
    uint8_t expression = face_now(model, layers[0]->face, LipSync_Active() && LipSync_JawPart(model) >= 0 ? LipSync_JawFor(model) : 0);
    ik_prepare(model, layers, w, n); /* o IK dos pés pedido para este desenho (DT-190) */
    if (s_aim_model) s_aim_pivot_ok = 0;
    RoomRender_BeginModelLight(world);
    s_pecas_desenhadas = 0;
    s_tampas = 0;
    for (uint32_t p = 0; p < model->part_count; p++) {
        MATRIX pose, part_world;
        if (p < 16u && ((layers[0]->soltas >> p) & 1u)) { /* F60: a peça solta (a da camada base): a tampa da junta */
            if (Character_BlendMatrixMask(layers, w, masks, n, p, &pose)) {
                CompMatrix((MATRIX *)world, &pose, &part_world);
                drawn += draw_tampa(&model->parts[p], &part_world, view, ot, ot_length, prim_pool, prim_offset, pool_size);
            }
            continue;
        }
        s_pecas_desenhadas++;
        if (!Character_BlendMatrixMask(layers, w, masks, n, p, &pose)) break;
        ik_override(p, &pose);
        if (s_aim_model == model) aim_override(model, p, &pose); /* a postura da mira (Bloco 1) */
        CompMatrix((MATRIX *)world, &pose, &part_world);
        const CharPart *part = &model->parts[p];
        if (!part->verts) break;
        drawn += draw_part(model, p, expression, part, &part_world, view, ot, ot_length, prim_pool, prim_offset, pool_size);
    }
    RoomRender_EndModelLight();
    RoomRender_SetBandTint(NULL);
    return drawn;
}

/* ------------------------------------------------------------------ a sombra no chão (23/10) */

/* cosseno e seno (Q12) de 0, 45, 90... 315 graus: a borda do leque */
static const int16_t s_sh_cos[8] = { 4096, 2896, 0, -2896, -4096, -2896, 0, 2896 };
static const int16_t s_sh_sin[8] = { 0, 2896, 4096, 2896, 0, -2896, -4096, -2896 };

/* DT-445 (03/11): o leque no chão serve à sombra (subtrai, um pouco atrás do personagem) e à mancha da lanterna (soma,
 * um pouco na frente do chão): a cor do meio (a borda é preta), o modo de mistura da GPU e o ajuste na OT */
uint32_t Character_DrawFan(int32_t x, int32_t ground_y, int32_t z, int32_t radius, const MATRIX *view, uint32_t *ot, uint32_t ot_length,
                           uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size, uint8_t r, uint8_t g, uint8_t b, int abr,
                           int otz_bias) {
    if (!view || !ot || !prim_pool || !prim_offset || radius <= 0) return 0;
    if (*prim_offset + 8u * sizeof(POLY_G3) + sizeof(DR_TPAGE) > pool_size) return 0;
    if (x < -32000 || x > 32000 || z < -32000 || z > 32000 || ground_y < -32000 || ground_y > 32000) return 0;
    Screen_SetGteMatrix(view);
    /* o meio e a borda na tela (um pouco acima do chão: 2 unidades, Y para baixo) */
    SVECTOR v[9];
    int16_t gy = (int16_t)(ground_y - 2);
    v[0].vx = (int16_t)x;
    v[0].vy = gy;
    v[0].vz = (int16_t)z;
    for (int k = 0; k < 8; k++) {
        v[k + 1].vx = (int16_t)(x + ((s_sh_cos[k] * radius) >> 12));
        v[k + 1].vy = gy;
        v[k + 1].vz = (int16_t)(z + ((s_sh_sin[k] * radius) >> 12));
    }
    int16_t sxy[9][2];
    long otz_sum = 0;
    for (int k = 0; k < 9; k++) {
        uint32_t flag;
        gte_ldv0(&v[k]);
        gte_rtps();
        gte_stflg(&flag);
        if (flag & ((1u << 17) | (1u << 14) | (1u << 13))) return 0; /* atrás da câmera ou longe demais: nada */
        gte_stsxy(sxy[k]);
        long otz;
        gte_stsz(&otz);
        otz_sum += otz;
    }
    /* na OT: a profundidade média do leque (a mesma escala das paredes: SZ / 4), um pouco para trás do personagem, que
     * fica em cima dela */
    long otz = (otz_sum / 9) >> 2;
    otz += otz_bias;
    if (otz <= 0 || otz >= (long)ot_length) return 0;
    uint32_t n = 0;
    for (int k = 0; k < 8; k++) {
        POLY_G3 *p = (POLY_G3 *)(prim_pool + *prim_offset);
        setPolyG3(p);
        setSemiTrans(p, 1);
        int a = k + 1, c = (k + 1) % 8 + 1;
        setXY3(p, sxy[0][0], sxy[0][1], sxy[a][0], sxy[a][1], sxy[c][0], sxy[c][1]);
        setRGB0(p, r, g, b);
        setRGB1(p, 0, 0, 0);
        setRGB2(p, 0, 0, 0);
        addPrim(ot + otz, p);
        *prim_offset += sizeof(POLY_G3);
        n++;
    }
    /* o modo de mistura antes dos triângulos (na OT invertida, o último posto no índice é o primeiro desenhado) */
    DR_TPAGE *tp = (DR_TPAGE *)(prim_pool + *prim_offset);
    setDrawTPage(tp, 0, 1, getTPage(0, abr, 0, 0));
    addPrim(ot + otz, tp);
    *prim_offset += sizeof(DR_TPAGE);
    return n;
}

uint32_t Character_DrawShadow(int32_t x, int32_t ground_y, int32_t z, int32_t radius, const MATRIX *view, uint32_t *ot, uint32_t ot_length,
                              uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size) {
    /* subtrair (2), um pouco atrás do personagem, que fica em cima dela */
    return Character_DrawFan(x, ground_y, z, radius, view, ot, ot_length, prim_pool, prim_offset, pool_size, CHAR_SHADOW_DARK,
                             CHAR_SHADOW_DARK, CHAR_SHADOW_DARK, 2, 2);
}

uint32_t g_SelfTestArea[4096] __attribute__((aligned(4))); /* 04/12: o retorno, a OT e a área do main_autotestes (selftest_area.h) */

void Character_ShadowSelfTest(void) {
    /* fora da tela (VRAM 704,320, 64x64), o fundo cinza 100: a câmera reta, a sombra de raio H/2 a H de distância, no
     * chão que passa pelo meio da área (vista de frente, um disco achatado: o meio e a borda em X) */
    uint32_t *ot = g_SelfTestOt; /* 03/11: comum aos autotestes */
    static uint8_t prims[8 * sizeof(POLY_G3) + sizeof(DR_TPAGE)] __attribute__((aligned(4)));
    uint32_t *readback = g_SelfTestReadback; /* 29/10: comum com o SPRITETEST */
    int32_t hgeo = 0, ofx = 0, ofy = 0;
    gte_ReadGeomScreen(&hgeo);
    gte_ReadGeomOffset(&ofx, &ofy);
    MATRIX view;
    memset(&view, 0, sizeof(view));
    /* olha o chão de cima, inclinado (60 graus): o disco aparece como uma elipse larga */
    view.m[0][0] = 4096;
    view.m[1][1] = 2048;  view.m[1][2] = -3547;
    view.m[2][1] = 3547;  view.m[2][2] = 2048;
    view.t[2] = hgeo;
    DRAWENV env;
    SetDefDrawEnv(&env, 704, 320, 64, 64);
    env.ofs[0] = (int16_t)(32 - ofx);
    env.ofs[1] = (int16_t)(32 - ofy);
    env.isbg = 1;
    setRGB0(&env, 100, 100, 100);
    env.dtd = 0;
    ClearOTagR(ot, 1024);
    uint32_t off = 0;
    uint32_t tri = Character_DrawShadow(0, 0, 0, 24, &view, ot, 1024, prims, &off, sizeof(prims));
    DrawOTagEnv(ot + 1023, &env);
    DrawSync(0);
    RECT rr = { 704, 320, 64, 64 };
    StoreImage(&rr, readback);
    DrawSync(0);
    const uint16_t *px = (const uint16_t *)readback;
    int meio = px[32 * 64 + 32] & 31, borda = px[32 * 64 + 32 + 21] & 31, fora = px[32 * 64 + 2] & 31;
    /* 100 >> 3 = 12 (o fundo em 5 bits); o meio perde 56 >> 3 = 7 */
    int ok = tri == 8 && meio <= 6 && borda >= 10 && fora == 12;
    printf(ok ? "PS1ENGINE:SHADOWBLOBTEST OK %u triangulos; o fundo %d, o meio %d (escureceu), perto da borda %d\n"
              : "PS1ENGINE:SHADOWBLOBTEST FAIL %u triangulos; o fundo %d, o meio %d, perto da borda %d\n",
           (unsigned)tri, fora, meio, borda);
}
