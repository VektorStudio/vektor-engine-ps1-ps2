/**
 * ==============================================================================
 * PS1 ENGINE - DESENHO DA SALA (ver include/room_render.h)
 * ==============================================================================
 */

/* a libgte do jogo declara NormalClip com outra assinatura: o psxgte.h não pode trazer a versão inline */
#define _PSXGTE_NO_INLINE_NORMALCLIP 1
#include <stdio.h>
#include "room_render.h"
#include "scene_manager.h" /* SCENE_ARENA_SIZE: a luz pronta da sala do outro lado da porta (item 59a) */
#include "assets.h"
#include "atmosphere.h"
#include "game_combat.h" /* Combat_Isqrt */
#include "interaction.h" /* entidade de um item pego some */
#include "room_state.h" /* o que o script esconde, gira e apaga (22/10) */
#include "weather.h"    /* N1: o céu fecha com chuva e clareia no relâmpago */
#include "ps1_libgte.h"
#include "ps1_spad_map.h" /* P01: a pilha da subdivisão no scratchpad */
#include "screen.h"
#include <psxgpu.h>
#include <string.h>

/* Luz direcional fixa (Q12, normalizada), apontando PARA a luz: de cima (-Y), um pouco à direita e à frente.
 * O viewport usa a mesma direção na "Prévia PS1" (Viewport3DControl.Ps1Light). */
#define LIGHT_X  1241
#define LIGHT_Y (-3310)
#define LIGHT_Z (-2069)

static const MATRIX s_default_view = { { { 4096, 0, 0 }, { 0, 4096, 0 }, { 0, 0, 4096 } }, { 0, 0, 0 } };

static const RoomDefinition *s_room;
/*
 * Cenário da sala em peças: a sala inteira (um TMD) ou, com carregamento por distância (room->cell_count > 0), as
 * células carregadas nas vagas da arena. Cada peça tem o seu TMD, a luz pronta e a faixa dela na tabela de pedaços.
 */
#define ROOM_MAX_PIECES 32
#define ROOM_MAX_CHUNKS 256
#define ROOM_PIECE_FREE (-1)
#define ROOM_PIECE_WHOLE 0x7FFF
typedef struct {
    TmdModel model;
    CVECTOR *lit;            /* luz pronta: 3 cores por primitiva (ou NULL: calcula a cada quadro) */
    uint8_t *slot;           /* vaga na arena (células) */
    uint16_t chunk_first;    /* faixa [chunk_first, +chunk_count) da tabela de pedaços da sala */
    uint16_t chunk_count;
    int16_t cell;            /* célula carregada, ROOM_PIECE_FREE (vaga livre) ou ROOM_PIECE_WHOLE (a sala inteira) */
    uint8_t chunks_ok;       /* os pedaços conferem com o TMD (senão desenha tudo, sem recorte) */
    uint8_t pad;
    uint8_t *lit_mem;        /* onde a luz pronta foi (ou tentou ser) montada e quanto cabe: o apagar_luz refaz nela */
    uint32_t lit_cap;
} RoomPiece;
static RoomPiece s_pieces[ROOM_MAX_PIECES];
static uint32_t s_piece_count;               /* peças em uso: 1 (a sala inteira) ou o número de vagas */
static uint32_t s_slot_tmd_bytes, s_slot_bytes;
static uint32_t s_tex_mask_loaded;           /* texturas da sala já na VRAM (bits de room->textures) */
static uint32_t s_room_tmd_bytes; /* o TMD da sala inteira no começo da arena (item 59a) */
static int32_t s_focus[3];                   /* onde está o jogador (unidades): centro do carregamento */
static uint32_t s_cells_loaded, s_cells_dropped, s_cells_no_slot;
static TmdModel s_entity_model[ROOM_MAX_ENTITIES];
static TmdModel s_entity_lod[ROOM_MAX_ENTITIES][3]; /* LOD1..LOD3 (um nível sem arquivo repete o anterior) */
static uint32_t s_lod_drawn[4];
static uint32_t s_entity_count;
static uint32_t s_loaded_tris;
static uint32_t s_rejected; /* triângulos descartados no último quadro (GTE saturada ou grande demais para a GPU) */
static uint32_t s_lost;     /* R5: os pedaços na tela jogados fora no último nível da divisão (o buraco perto da câmera) */
/*
 * TEXTURA PERTO DA CÂMERA (ideia do PSoXide, "classic affine rendering"; código próprio): a GPU do PS1 mapeia a
 * textura sem perspectiva (afim), e o erro cresce com o tamanho do triângulo na tela e com a diferença de profundidade
 * entre os vértices. Erro estimado em pixels: tamanho × (z_max − z_min) / (z_max + z_min). Acima do limite, o
 * triângulo texturizado é dividido em 4 no espaço do modelo (antes da projeção: dividir na tela não corrige nada) pelo
 * split_tri, até RR_AFFINE_SPLITS níveis (256 pedaços; ver o G1b abaixo). 0 = desligado.
 */
/* G1b (11/11/2026): até 4 níveis (eram 2). O AFFINETEST mediu, com a parede a 30 cm e 15 graus, 88,5 px de erro que sobrava
 * com 2 níveis (213 sem divisão). Os 2 níveis de antes valem sempre; os 2 a mais, só enquanto houver orçamento de pedaços
 * no quadro (RR_AFFINE_ORCAMENTO, como a subdivisão da lanterna): a parede colada na câmera não multiplica o quadro por 16 */
#define RR_AFFINE_SPLITS 4
#define RR_AFFINE_LIVRES 2      /* os níveis que não gastam orçamento */
#ifndef RR_AFFINE_ORCAMENTO
#define RR_AFFINE_ORCAMENTO 96  /* pedaços a mais por quadro além dos 2 níveis (o custo medido no TEXSUBTEST e no gate de sala) */
#endif
static uint32_t s_affine_orc;   /* o orçamento que ainda cabe neste quadro */
/* DT-476: o nível máximo da divisão afim no quadro todo (o mesmo para todos os triângulos: vizinhos decidem igual) e os
 * pedaços a mais que o quadro pediu além dos níveis livres (o próximo quadro desce para os níveis livres se passou do
 * orçamento, e volta quando cabe) */
static int s_affine_niveis = RR_AFFINE_SPLITS;
static int s_affine_cap = RR_AFFINE_SPLITS; /* teto configurado pelo jogo/sala (0..RR_AFFINE_SPLITS) */
static uint32_t s_affine_pedido;
static int32_t s_affine_err;     /* limite em pixels (RoomRender_SetTextureCorrection) */
static uint32_t s_affine_splits; /* divisões por textura no último quadro */
static uint32_t s_tex_loaded;   /* texturas da sala na VRAM */
static int s_culling = 1;
static const MATRIX *s_view_override;
/* item 6: a câmera do gatilho em que o jogador está (NULL = a da sala) */
static const MATRIX *s_zone_view;
static int s_zone_idx = -1;
static uint32_t s_culled_chunks, s_culled_entities;
static uint32_t s_tex_drawn;    /* triângulos com textura no último quadro */
static const uint8_t s_gray128[3] = { 128, 128, 128 }; /* cor de base das faces com textura: 128 = cor da textura */

static uint32_t rd32(const uint8_t *p) {
    return (uint32_t)p[0] | ((uint32_t)p[1] << 8) | ((uint32_t)p[2] << 16) | ((uint32_t)p[3] << 24);
}

static uint16_t rd16(const uint8_t *p) {
    return (uint16_t)(p[0] | (p[1] << 8));
}

bool Tmd_BindStart(TmdBindJob *j, TmdModel *m, const uint8_t *data, uint32_t size) {
    memset(m, 0, sizeof(*m));
    memset(j, 0, sizeof(*j));
    if (!data || size < 12 + 28 || ((uintptr_t)data & 3) != 0) return false;
    if (rd32(data) != 0x41 || rd32(data + 8) < 1) return false;
    uint32_t flags = rd32(data + 4);
    const uint8_t *obj = data + 12;
    /* FIXP = 0: offsets relativos ao início da tabela de objetos; FIXP = 1: ao início do arquivo */
    const uint8_t *base = (flags & 1) ? data : obj;
    uint32_t vert_top = rd32(obj), nvert = rd32(obj + 4), norm_top = rd32(obj + 8), nnorm = rd32(obj + 12);
    uint32_t prim_top = rd32(obj + 16), nprim = rd32(obj + 20);
    uint32_t base_off = (uint32_t)(base - data);
    /* AU3 (16/11/2026, PS1-A03-ERR-001): cada contagem e cada deslocamento limitados ao tamanho do arquivo ANTES das
     * somas: com um nvert de 0x20000000 o nvert * 8 dava a volta nos 32 bits e um TMD estragado passava pela conferência
     * (o desenho lia fora do arquivo). Cada primitiva tem 4 bytes ou mais: nprim <= size / 4. */
    if (nvert > size / 8u || nnorm > size / 8u || nprim > size / 4u) return false;
    if (vert_top > size || norm_top > size || prim_top > size) return false;
    if (base_off + vert_top + nvert * 8 > size || base_off + norm_top + nnorm * 8 > size || base_off + prim_top > size) return false;
    if (((base_off + vert_top) & 3) || ((base_off + norm_top) & 3)) return false;
    /* AU3 (PS1-A03-ERR-002): o desenho lê as primitivas em meias palavras e palavras ("alinhada em 4", room_render.c
     * draw_*): uma tabela de primitivas fora do múltiplo de 4 dava exceção de endereço no R3000 */
    if ((base_off + prim_top) & 3) return false;
    m->verts = (const SVECTOR *)(base + vert_top);
    m->vert_count = nvert;
    m->normals = (const SVECTOR *)(base + norm_top);
    m->normal_count = nnorm;
    m->prims = base + prim_top;
    m->prim_count = nprim;
    j->m = m;
    j->data = data;
    j->size = size;
    j->base_off = base_off;
    j->vert_top = vert_top;
    j->norm_top = norm_top;
    j->nvert = nvert;
    j->nnorm = nnorm;
    j->nprim = nprim;
    j->p = m->prims;
    for (int k = 0; k < 3; k++) {
        j->lo[k] = 32767;
        j->hi[k] = -32768;
    }
    return true;
}

int Tmd_BindStep(TmdBindJob *j, uint32_t max) {
    TmdModel *m = j->m;
    const uint8_t *data = j->data;
    if (j->stage == 2) return 1;
    if (j->stage == 0) {
        /* esfera que envolve os vértices (para o recorte das entidades) */
        for (; j->v < j->nvert && max > 0; j->v++, max--) {
            int32_t c[3] = { m->verts[j->v].vx, m->verts[j->v].vy, m->verts[j->v].vz };
            for (int k = 0; k < 3; k++) {
                if (c[k] < j->lo[k]) j->lo[k] = c[k];
                if (c[k] > j->hi[k]) j->hi[k] = c[k];
            }
        }
        if (j->v < j->nvert) return 0;
        if (j->nvert > 0) {
            m->center.vx = (int16_t)((j->lo[0] + j->hi[0]) / 2);
            m->center.vy = (int16_t)((j->lo[1] + j->hi[1]) / 2);
            m->center.vz = (int16_t)((j->lo[2] + j->hi[2]) / 2);
            /* AU3 (PS1-A03-ERR-003): a soma em sem sinal (cada meio-eixo até 32767: a soma vai até 3 x 2^30 e passava do
             * int32; o resultado em bits era o mesmo, mas o estouro com sinal é indefinido no C) */
            uint32_t dx = (uint32_t)(j->hi[0] - j->lo[0]) / 2u, dy = (uint32_t)(j->hi[1] - j->lo[1]) / 2u,
                     dz = (uint32_t)(j->hi[2] - j->lo[2]) / 2u;
            m->radius = (int32_t)Combat_Isqrt(dx * dx + dy * dy + dz * dz) + 1;
        }
        j->stage = 1;
    }
    /* percorre os pacotes conferindo tamanho e índices (um TMD estragado não pode travar o console) */
    const uint32_t nvert = j->nvert, nnorm = j->nnorm, nprim = j->nprim, size = j->size;
    const uint8_t *p = j->p;
    for (; j->i < nprim && max > 0; j->i++, max--) {
        /* AU3 (PS1-A03-ERR-004): o cabeçalho de 4 bytes da primitiva tem de caber antes de ler o p[1] e o p[3] */
        if ((uint32_t)(p - data) + 4 > size) return -1;
        uint32_t ilen = p[1];
        if ((uint32_t)(p - data) + 4 + ilen * 4 > size) return -1;
        if ((p[3] & 0xFC) == 0x20 && ilen == 3) {
            uint16_t n = rd16(p + 8), a = rd16(p + 10), b = rd16(p + 12), c = rd16(p + 14);
            if (n >= nnorm || a >= nvert || b >= nvert || c >= nvert) return -1;
            m->f3_count++;
        } else if ((p[3] & 0xFC) == 0x24 && ilen == 5) {
            /* plano com textura (Filefrmt): U0 V0 CBA | U1 V1 TSB | U2 V2 0 | NORM0 VERT0 | VERT1 VERT2 */
            uint16_t n = rd16(p + 16), a = rd16(p + 18), b = rd16(p + 20), c = rd16(p + 22);
            if (n >= nnorm || a >= nvert || b >= nvert || c >= nvert) return -1;
            m->f3_count++;
            m->ft3_count++;
        }
        p += 4 + ilen * 4;
    }
    j->p = p;
    if (j->i < nprim) return 0;
    m->prim_bytes = (uint32_t)(p - m->prims);
    /* a oclusão de ambiente (item 52a): o bloco "AOC1" logo depois do fim do TMD (o maior fim entre as primitivas, os
     * vértices e as normais), com uma entrada por primitiva; sem ele (ou com outro tamanho), nada muda */
    {
        uint32_t fim = (uint32_t)(p - data);
        uint32_t fv = j->base_off + j->vert_top + nvert * 8, fn = j->base_off + j->norm_top + nnorm * 8;
        if (fv > fim) fim = fv;
        if (fn > fim) fim = fn;
        fim = (fim + 3u) & ~3u;
        if (fim + 8u <= size && rd32(data + fim) == 0x31434F41u && rd32(data + fim + 4) == nprim && fim + 8u + nprim * 9u <= size)
            m->ao = data + fim + 8;
        /* item 60d: a normal suave de cada canto, logo depois (o PC grava a oclusão primeiro, se houver) */
        if (m->ao) fim += 8u + ((nprim * 9u + 3u) & ~3u);
        if (fim + 8u <= size && rd32(data + fim) == 0x314E4D53u && rd32(data + fim + 4) == nprim && fim + 8u + nprim * 9u <= size)
            m->smooth = (const int8_t *)(data + fim + 8);
        /* A2: a luz assada ("LUZ1"), depois dos dois (o PC grava nessa ordem) */
        if (m->smooth) fim += 8u + ((nprim * 9u + 3u) & ~3u);
        if (fim + 8u <= size && rd32(data + fim) == 0x315A554Cu && rd32(data + fim + 4) == nprim && fim + 8u + nprim * 9u <= size)
            m->luz = data + fim + 8;
    }
    j->stage = 2;
    return 1;
}

bool Tmd_Bind(TmdModel *m, const uint8_t *data, uint32_t size) {
    TmdBindJob j;
    if (!Tmd_BindStart(&j, m, data, size)) return false;
    return Tmd_BindStep(&j, 0xFFFFFFFFu) == 1;
}

/* os pedaços apontam para primitivas que existem no TMD? (senão desenha tudo, sem recorte) */
static int chunks_valid(const RoomChunk *chunks, uint32_t count, const TmdModel *m) {
    if (!chunks || count == 0) return 0;
    uint32_t total = 0;
    for (uint32_t i = 0; i < count; i++) {
        const RoomChunk *c = &chunks[i];
        if (c->prim_offset >= m->prim_bytes) return 0;
        const uint8_t *p = m->prims + c->prim_offset;
        for (uint32_t k = 0; k < c->prim_count; k++) {
            if ((uint32_t)(p - m->prims) + 4 > m->prim_bytes) return 0;
            p += 4 + p[1] * 4;
        }
        total += c->prim_count;
    }
    return total == m->prim_count;
}

int RoomRender_SphereVisible(const MATRIX *view, int32_t x, int32_t y, int32_t z, int32_t radius) {
    /* centro na câmera: v' = R·v + t (R em Q12, t em unidades) */
    int32_t cx = ((view->m[0][0] * x + view->m[0][1] * y + view->m[0][2] * z) >> 12) + view->t[0];
    int32_t cy = ((view->m[1][0] * x + view->m[1][1] * y + view->m[1][2] * z) >> 12) + view->t[1];
    int32_t cz = ((view->m[2][0] * x + view->m[2][1] * y + view->m[2][2] * z) >> 12) + view->t[2];
    if (cz + radius < 16) return 0; /* inteira atrás da câmera */
    /* inteira além do fim da neblina: lá tudo tem a cor da neblina (= o fundo), não aparece */
    int32_t fog_far = Atmosphere_FogFar();
    if (fog_far > 0 && cz - radius > fog_far) return 0;
    /* planos laterais: |x|·H = z·160 (meia tela 320) e |y|·H = z·120; distância ao plano = (x·H − z·160) / √(H² + 160²) */
    static int32_t s_h = -1, lx, ly;
    int32_t h = Atmosphere_CurrentH();
    if (h != s_h) { /* as raízes só mudam com o campo de visão */
        s_h = h;
        lx = (int32_t)Combat_Isqrt((uint32_t)(h * h + 160 * 160));
        ly = (int32_t)Combat_Isqrt((uint32_t)(h * h + 120 * 120));
    }
    if (cx * h - cz * 160 > radius * lx) return 0;
    if (-cx * h - cz * 160 > radius * lx) return 0;
    if (cy * h - cz * 120 > radius * ly) return 0;
    if (-cy * h - cz * 120 > radius * ly) return 0;
    return 1;
}

void RoomRender_SetCulling(int on) { s_culling = on; }


void RoomRender_SetViewOverride(const MATRIX *view) { s_view_override = view; }
const MATRIX *RoomRender_ViewOverride(void) { return s_view_override; }

uint32_t RoomRender_CulledChunks(void) { return s_culled_chunks; }

uint32_t RoomRender_CulledEntities(void) { return s_culled_entities; }

/* A (22/10): a sala que a troca já leu do CD (cd_stream, na tela de carregamento) está no começo da arena: não lê de
 * novo. Vale uma vez, para o mesmo arquivo na mesma arena; se o TMD não conferir, lê do CD como sempre. */
static const char *s_pre_name;
static const uint8_t *s_pre_arena;
static uint32_t s_pre_bytes;
static uint32_t s_pre_used; /* quantas vezes a sala lida foi aproveitada (o TRANSTEST olha) */
/* 0 aproveitada (ou, com a sala lida de novo, a marca dela sumiu antes do load_model); 2 outro arquivo; 3 a arena já tinha algo; 4 outra arena; 5 0 bytes; 6 não cabe;
 * 7 o TMD lido não conferiu */
static uint32_t s_pre_motivo;

uint32_t RoomRender_PreloadMotivo(void) { return s_pre_motivo; }

void RoomRender_SetPreloaded(const char *tmd_name, const uint8_t *arena, uint32_t bytes) {
    s_pre_motivo = 0;
    s_pre_name = tmd_name;
    s_pre_arena = arena;
    s_pre_bytes = bytes;
}

uint32_t RoomRender_PreloadedUsed(void) { return s_pre_used; }

static int load_model(TmdModel *m, const char *cd_path, uint8_t *arena, uint32_t capacity, uint32_t *used) {
    uint32_t room_left = capacity - *used;
    if (*used == 0 && s_pre_name && arena == s_pre_arena && cd_path && strcmp(cd_path, s_pre_name) == 0 && s_pre_bytes > 0 &&
        s_pre_bytes <= room_left && Tmd_Bind(m, arena, s_pre_bytes)) {
        s_pre_name = NULL;
        s_pre_used++;
        *used += (s_pre_bytes + 2047u) / 2048u * 2048u;
        return (int)m->f3_count;
    }
    /* 13/11/2026: por que a sala lida pela troca foi recusada (o TRANSPREP do main.c escreve; o TRANSTEST só via "lida de
     * novo", e a falha dependia do lugar do código na memória) */
    if (!s_pre_name) { /* nada a dizer: ou não havia sala lida, ou o nome dela já tinha sumido (o TRANSPREP mostra 0) */ }
    else if (!cd_path || strcmp(cd_path, s_pre_name) != 0) s_pre_motivo = 2;
    else if (*used != 0) s_pre_motivo = 3;
    else if (arena != s_pre_arena) s_pre_motivo = 4;
    else if (s_pre_bytes == 0) s_pre_motivo = 5;
    else if (s_pre_bytes > room_left) s_pre_motivo = 6;
    else s_pre_motivo = 7; /* o TMD lido não conferiu */
    s_pre_name = NULL;
    int size = Assets_ReadCdFile(cd_path, arena + *used, (int)room_left);
    if (size < 0) {
        printf("PS1ENGINE:ROOM FAIL %s (%s)\n", cd_path, size == -1 ? "não está no CD" : "não cabe na arena");
        return -1;
    }
    if (!Tmd_Bind(m, arena + *used, (uint32_t)size)) {
        printf("PS1ENGINE:ROOM FAIL %s (TMD inválido)\n", cd_path);
        return -1;
    }
    *used += ((uint32_t)size + 2047u) / 2048u * 2048u; /* o CD lê setores inteiros */
    return (int)m->f3_count;
}

static uint8_t s_all_points; /* bits das luzes pontuais da sala (0 = sem luz pontual); contas junto da luz, abaixo */
static int s_ao_enabled = 1;  /* a oclusão de ambiente na luz pronta (item 52a); o autoteste desliga para comparar */
static uint32_t s_ao_corners; /* vértices escurecidos pela oclusão nas luzes prontas desde a ativação da sala */
static int s_luz_enabled = 1;  /* A2: a luz assada do PC na luz pronta; o autoteste desliga para comparar */
static uint32_t s_luz_corners; /* cantos com a luz assada desde a ativação da sala */
static uint8_t s_baked_points; /* bits das luzes pontuais que já estão na luz assada (flags & 1): o cenário não soma */
static int s_smooth_enabled = 1;  /* item 60d: a normal suave na luz pronta; o autoteste desliga para comparar */
static uint32_t s_smooth_corners; /* cantos com a normal suave desde a ativação da sala */
static uint32_t s_point_lit;
static void points_activate(const RoomDefinition *room);
static void lit_cache_build(RoomPiece *pc, uint8_t *mem, uint32_t size);

/* texturas da sala (bits de room->textures) que ainda não estão na VRAM; o lugar de cada uma já vem gravado na TIM */
/*
 * A paleta animada (item 58, 1c): as faixas da paleta das texturas da sala que giram. A faixa original é lida da VRAM
 * quando a textura chega (StoreImage); a cada passo, a faixa girada vai de volta (LoadImage de poucas cores).
 */
#define ROOM_PAL_MAX 8
#define ROOM_PAL_COLORS 64
typedef struct {
    const RoomPalCycle *c;
    uint8_t ready, off;
    uint16_t acc;
    uint16_t orig[ROOM_PAL_COLORS];
    uint16_t up[ROOM_PAL_COLORS];
} PalState;
static PalState s_pal[ROOM_PAL_MAX] __attribute__((aligned(4)));
static uint32_t s_pal_count, s_pal_steps;
static void tex_far_setup(const RoomDefinition *room); /* textura até (item 58, 1a), mais abaixo */

static void pal_reset(const RoomDefinition *room) {
    s_pal_count = 0;
    for (uint32_t i = 0; room && i < room->pal_cycle_count && i < ROOM_PAL_MAX; i++) {
        const RoomPalCycle *c = &room->pal_cycles[i];
        if (c->count < 2 || c->count > ROOM_PAL_COLORS || c->frames == 0) continue;
        memset(&s_pal[s_pal_count], 0, sizeof(PalState));
        s_pal[s_pal_count++].c = c;
    }
}

/* um passo da faixa: anda vblanks; com a textura na VRAM (loaded), lê a faixa original na 1ª vez e, a cada passo,
 * manda a faixa girada (a cor i da faixa passa a ser a i + off da original). Devolve 1 se mandou para a VRAM. */
static int pal_tick(PalState *p, uint32_t vblanks, int loaded) {
    const RoomPalCycle *c = p->c;
    RECT r = { (int16_t)(c->clut_x + c->first), (int16_t)c->clut_y, (int16_t)c->count, 1 };
    if (!p->ready) {
        if (!loaded) return 0;
        DrawSync(0);
        StoreImage(&r, (uint32_t *)p->orig);
        DrawSync(0);
        p->ready = 1;
    }
    p->acc = (uint16_t)(p->acc + vblanks);
    if (p->acc < c->frames) return 0;
    p->off = (uint8_t)((p->off + p->acc / c->frames) % c->count);
    p->acc = (uint16_t)(p->acc % c->frames);
    for (uint32_t i = 0; i < c->count; i++) p->up[i] = p->orig[(i + p->off) % c->count];
    LoadImage(&r, (uint32_t *)p->up);
    s_pal_steps++;
    return 1;
}

void RoomRender_TickPalette(uint32_t vblanks) {
    for (uint32_t i = 0; i < s_pal_count; i++) {
        PalState *p = &s_pal[i];
        (void)pal_tick(p, vblanks, (s_tex_mask_loaded >> p->c->tex) & 1u);
    }
}

uint32_t RoomRender_PaletteSteps(void) { return s_pal_steps; }

void RoomRender_PaletteSelfTest(void) {
    /* uma paleta de 16 cores fora das texturas (VRAM 704,440): a faixa das cores 2 a 5 gira a cada 3 quadros */
    static const RoomPalCycle c = { 704, 440, 0, 2, 4, 3 };
    static uint16_t pal[16] __attribute__((aligned(4)));
    static uint16_t back[16] __attribute__((aligned(4)));
    static PalState p __attribute__((aligned(4)));
    for (int i = 0; i < 16; i++) pal[i] = (uint16_t)(0x0400 + i); /* cores diferentes e nenhuma transparente */
    RECT r = { 704, 440, 16, 1 };
    LoadImage(&r, (uint32_t *)pal);
    DrawSync(0);
    memset(&p, 0, sizeof(p));
    p.c = &c;
    int antes = pal_tick(&p, 2, 1);        /* 2 quadros: ainda não */
    int passo1 = pal_tick(&p, 1, 1);       /* 3: um passo */
    DrawSync(0);
    StoreImage(&r, (uint32_t *)back);
    DrawSync(0);
    bool um = back[2] == pal[3] && back[3] == pal[4] && back[4] == pal[5] && back[5] == pal[2] && back[1] == pal[1] &&
              back[6] == pal[6];
    int passo2 = pal_tick(&p, 9, 1);       /* +9 = 3 passos: off = 4 % 4 = 0, a faixa volta à original */
    DrawSync(0);
    StoreImage(&r, (uint32_t *)back);
    DrawSync(0);
    bool volta = back[2] == pal[2] && back[5] == pal[5] && p.off == 0;
    bool ok = !antes && passo1 && passo2 && um && volta;
    printf(ok ? "PS1ENGINE:PALCYCLETEST OK a faixa 2..5 girou um passo em 3 quadros (lida da VRAM) e voltou depois de 4 passos\n"
              : "PS1ENGINE:PALCYCLETEST FAIL antes=%d passo1=%d passo2=%d um=%d volta=%d cor2=%04x\n", antes, passo1, passo2,
           (int)um, (int)volta, (unsigned)back[2]);
}

static void load_textures(uint32_t mask) {
    const char *paths[32];
    uint32_t count = 0u;
    for (uint32_t i = 0; i < s_room->texture_count && i < ROOM_MAX_TEXTURES && i < 32; i++) {
        if (!(mask & (1u << i)) || (s_tex_mask_loaded & (1u << i))) continue;
        paths[count++] = s_room->textures[i];
        s_tex_mask_loaded |= 1u << i;
    }
    if (count > 0u) s_tex_loaded += Assets_LoadTimsBatch(paths, count);
}

void RoomRender_SetFocus(int32_t x, int32_t y, int32_t z) {
    s_focus[0] = x;
    s_focus[1] = y;
    s_focus[2] = z;
}

/* distância no chão (XZ) entre o jogador e a célula, ao quadrado, em 1/16 de unidade (cabe em 32 bits) */
static int32_t cell_d2(const RoomCell *c) {
    int32_t dx = (c->center.vx - s_focus[0]) >> 4, dz = (c->center.vz - s_focus[2]) >> 4;
    return dx * dx + dz * dz;
}

/* a célula encosta no círculo de carregamento (+ folga, em 1/16 de unidade: 64 = 1 m, para não carregar e soltar) */
static int cell_near(const RoomCell *c, int32_t slack) {
    int32_t reach = ((s_room->load_radius + c->radius) >> 4) + slack;
    return cell_d2(c) < reach * reach;
}

static int cell_loaded(int32_t cell) {
    for (uint32_t i = 0; i < s_piece_count; i++) {
        if (s_pieces[i].cell == cell) return 1;
    }
    return 0;
}

int RoomRender_Stream(int max_loads) {
    const RoomDefinition *room = s_room;
    if (!room || room->cell_count == 0 || s_piece_count == 0) return 0;
    /* solta o que ficou longe (com 1 m de folga) */
    for (uint32_t i = 0; i < s_piece_count; i++) {
        RoomPiece *pc = &s_pieces[i];
        if (pc->cell < 0 || pc->cell == ROOM_PIECE_WHOLE) continue;
        if (cell_near(&room->cells[pc->cell], 64)) continue;
        s_loaded_tris -= pc->model.f3_count;
        pc->cell = ROOM_PIECE_FREE;
        pc->lit = NULL;
        s_cells_dropped++;
    }
    /* carrega a célula necessária mais perto (o CD lê com o jogo parado: poucas por quadro) */
    int loads = 0;
    while (loads < max_loads) {
        int32_t best = -1, best_d = 0x7FFFFFFF;
        for (uint32_t c = 0; c < room->cell_count && c < 0x7FFF; c++) {
            if (!cell_near(&room->cells[c], 0) || cell_loaded((int32_t)c)) continue;
            int32_t d = cell_d2(&room->cells[c]);
            if (d < best_d) {
                best_d = d;
                best = (int32_t)c;
            }
        }
        if (best < 0) break;
        RoomPiece *slot = NULL;
        for (uint32_t i = 0; i < s_piece_count && !slot; i++) {
            if (s_pieces[i].cell == ROOM_PIECE_FREE) slot = &s_pieces[i];
        }
        if (!slot) {
            /* sem vaga livre: sai a célula carregada mais longe que já não é necessária (está só na folga de 1 m) */
            int32_t far_d = -1;
            for (uint32_t i = 0; i < s_piece_count; i++) {
                RoomPiece *pc = &s_pieces[i];
                if (pc->cell < 0 || pc->cell == ROOM_PIECE_WHOLE || cell_near(&room->cells[pc->cell], 0)) continue;
                int32_t d = cell_d2(&room->cells[pc->cell]);
                if (d > far_d) {
                    far_d = d;
                    slot = pc;
                }
            }
            if (!slot) {
                s_cells_no_slot++; /* todas as vagas com células necessárias: aumente a arena ou diminua o raio */
                break;
            }
            s_loaded_tris -= slot->model.f3_count;
            slot->cell = ROOM_PIECE_FREE;
            slot->lit = NULL;
            s_cells_dropped++;
        }
        const RoomCell *cell = &room->cells[best];
        uint32_t used = 0;
        if (load_model(&slot->model, cell->tmd_asset, slot->slot, s_slot_tmd_bytes, &used) < 0) break;
        slot->chunk_first = cell->chunk_first;
        slot->chunk_count = cell->chunk_count;
        slot->chunks_ok = (uint8_t)chunks_valid(room->chunks + cell->chunk_first, cell->chunk_count, &slot->model);
        slot->cell = (int16_t)best;
        lit_cache_build(slot, slot->slot + s_slot_tmd_bytes, s_slot_bytes - s_slot_tmd_bytes);
        load_textures(cell->texture_mask);
        s_loaded_tris += slot->model.f3_count;
        s_cells_loaded++;
        loads++;
    }
    return loads;
}

uint32_t RoomRender_CellsResident(void) {
    uint32_t n = 0;
    for (uint32_t i = 0; i < s_piece_count; i++) n += s_pieces[i].cell >= 0 && s_pieces[i].cell != ROOM_PIECE_WHOLE;
    return n;
}

int RoomRender_CellIsResident(uint32_t cell) { return cell_loaded((int32_t)cell); }

uint32_t RoomRender_CellSlots(void) { return s_room && s_room->cell_count > 0 ? s_piece_count : 0; }

uint32_t RoomRender_CellsNoSlot(void) { return s_cells_no_slot; }

static uint32_t s_activate_tex_vb; /* item 58, 0: as texturas da última ativação (do CD para a VRAM), em vblanks */
static uint32_t s_activate_used;   /* G3 (11/11/2026): os bytes da arena que a última ativação ocupou (o ARENATEST) */
uint32_t RoomRender_ActivateUsed(void) { return s_activate_used; }
uint32_t RoomRender_ActivateTexVblanks(void) { return s_activate_tex_vb; }

int RoomRender_Activate(const RoomDefinition *room, uint8_t *arena, uint32_t capacity) {
    s_room = room;
    s_zone_view = NULL; /* a sala nova começa pela câmera dela, até o jogador estar num gatilho */
    s_zone_idx = -1;
    s_piece_count = 0;
    s_entity_count = 0;
    s_loaded_tris = 0;
    s_tex_loaded = 0;
    s_tex_mask_loaded = 0;
    s_all_points = 0;
    s_point_lit = 0;
    s_ao_corners = 0;
    s_smooth_corners = 0;
    s_luz_corners = 0;
    s_cells_loaded = s_cells_dropped = s_cells_no_slot = 0;
    if (!room) return 0;
    points_activate(room);
    /* só as texturas que esta sala usa vão para a VRAM; com células, só as das entidades agora (o resto vem com a
     * célula que usa) */
    uint32_t t_tex = (uint32_t)VSync(-1);
    load_textures(room->cell_count > 0 ? room->always_texture_mask : 0xFFFFFFFFu);
    s_activate_tex_vb = (uint32_t)VSync(-1) - t_tex;
    pal_reset(room);
    tex_far_setup(room);
    if (room->texture_count > 0) {
        printf("PS1ENGINE:TEXROOM sala=%u texturas=%u carregadas=%u\n", (unsigned)room->id, (unsigned)room->texture_count,
               (unsigned)s_tex_loaded);
    }
    uint32_t used = 0;
    if (room->tmd_asset_name && room->cell_count == 0) {
        RoomPiece *pc = &s_pieces[0];
        memset(pc, 0, sizeof(*pc));
        int n = load_model(&pc->model, room->tmd_asset_name, arena, capacity, &used);
        if (n < 0) return -1;
        s_room_tmd_bytes = used; /* o TMD fica no começo da arena (item 59a) */
        pc->cell = ROOM_PIECE_WHOLE;
        pc->chunk_first = 0;
        pc->chunk_count = (uint16_t)room->chunk_count;
        pc->chunks_ok = (uint8_t)chunks_valid(room->chunks, room->chunk_count, &pc->model);
        s_piece_count = 1;
        s_loaded_tris += (uint32_t)n;
        if (room->chunk_count > 0 && !pc->chunks_ok) printf("PS1ENGINE:ROOM aviso: pedacos da sala %u nao conferem com o TMD (sem recorte)\n", (unsigned)room->id);
    }
    for (uint32_t i = 0; i < room->entity_count && i < ROOM_MAX_ENTITIES; i++) {
        /* malha já carregada por outra entidade? reaproveita */
        int found = -1;
        for (uint32_t j = 0; j < i; j++) {
            if (strcmp(room->entities[j].mesh_asset, room->entities[i].mesh_asset) == 0) found = (int)j;
        }
        if (found >= 0) {
            s_entity_model[i] = s_entity_model[found];
        } else if (load_model(&s_entity_model[i], room->entities[i].mesh_asset, arena, capacity, &used) < 0) {
            return -1;
        }
        s_loaded_tris += s_entity_model[i].f3_count;
        /* níveis de detalhe: cada um do CD (reaproveita se outra entidade já leu o mesmo); sem arquivo = o anterior */
        for (int k = 0; k < 3; k++) {
            const char *lp = room->entities[i].lod_assets[k];
            const TmdModel *prev = k == 0 ? &s_entity_model[i] : &s_entity_lod[i][k - 1];
            int same = -1;
            for (uint32_t j = 0; lp && j < i; j++) {
                if (room->entities[j].lod_assets[k] && strcmp(room->entities[j].lod_assets[k], lp) == 0) same = (int)j;
            }
            if (!lp) s_entity_lod[i][k] = *prev;
            else if (same >= 0) s_entity_lod[i][k] = s_entity_lod[same][k];
            else if (load_model(&s_entity_lod[i][k], lp, arena, capacity, &used) < 0) return -1;
        }
        s_entity_count++;
    }
    if (s_piece_count == 1) {
        /* luz do cenário já calculada (depois dos modelos, no resto da arena) */
        lit_cache_build(&s_pieces[0], arena + used, capacity - used);
    } else if (room->cell_count > 0) {
        /* vagas para as células: do tamanho da maior (TMD em setores inteiros + a luz pronta) */
        uint32_t max_bytes = 0, max_prims = 0;
        for (uint32_t c = 0; c < room->cell_count; c++) {
            if (room->cells[c].tmd_bytes > max_bytes) max_bytes = room->cells[c].tmd_bytes;
            if (room->cells[c].prim_count > max_prims) max_prims = room->cells[c].prim_count;
        }
        s_slot_tmd_bytes = (max_bytes + 2047u) / 2048u * 2048u;
        s_slot_bytes = s_slot_tmd_bytes + ((max_prims * 3 * (uint32_t)sizeof(CVECTOR) + 3u) & ~3u);
        uint32_t n = s_slot_bytes > 0 ? (capacity - used) / s_slot_bytes : 0;
        if (n > ROOM_MAX_PIECES) n = ROOM_MAX_PIECES;
        for (uint32_t i = 0; i < n; i++) {
            memset(&s_pieces[i], 0, sizeof(s_pieces[i]));
            s_pieces[i].slot = arena + used + i * s_slot_bytes;
            s_pieces[i].cell = ROOM_PIECE_FREE;
        }
        s_piece_count = n;
        if (n == 0) printf("PS1ENGINE:ROOM aviso: a arena da sala %u nao tem vaga para nenhuma celula\n", (unsigned)room->id);
        while (RoomRender_Stream(1) > 0) {
        }
        printf("PS1ENGINE:CELLS sala=%u celulas=%u vagas=%u carregadas=%u (%u KB por vaga)\n", (unsigned)room->id,
               (unsigned)room->cell_count, (unsigned)n, (unsigned)RoomRender_CellsResident(), (unsigned)(s_slot_bytes / 1024u));
    }
    s_activate_used = used;
    return (int)s_loaded_tris;
}

/* o tremor da câmera (item 52d): o deslocamento na tela (unidades da vista) e o giro em volta do eixo da vista */
static int16_t s_shake_dx, s_shake_dy, s_shake_roll;
static MATRIX s_shaken;

static int16_t s_tilt_roll; /* H3: a inclinação da câmera pelo índice de tensão */
void RoomRender_SetTilt(int32_t roll) { s_tilt_roll = (int16_t)roll; }

void RoomRender_SetShake(int32_t dx, int32_t dy, int32_t roll) {
    s_shake_dx = (int16_t)dx;
    s_shake_dy = (int16_t)dy;
    s_shake_roll = (int16_t)roll;
}

static int zone_has(const RoomCamZone *z, int32_t x, int32_t z_) { return x >= z->x0 && x <= z->x1 && z_ >= z->z0 && z_ <= z->z1; }

void RoomRender_ForceCameraZone(int idx) {
    const RoomDefinition *r = s_room;
    if (!r || idx < 0 || idx >= (int)r->cam_zone_count || !r->cam_zones) {
        s_zone_view = NULL;
        s_zone_idx = -1;
        return;
    }
    s_zone_idx = idx;
    s_zone_view = &r->cam_zones[idx].view;
}

int RoomRender_CameraZone(int32_t x, int32_t z) {
    const RoomDefinition *r = s_room;
    if (!r || r->cam_zone_count == 0 || !r->cam_zones) {
        s_zone_view = NULL;
        s_zone_idx = -1;
        return -1;
    }
    /* a atual fica enquanto o jogador estiver no gatilho dela */
    if (s_zone_idx >= 0 && s_zone_idx < (int)r->cam_zone_count && zone_has(&r->cam_zones[s_zone_idx], x, z)) return s_zone_idx;
    for (int i = 0; i < (int)r->cam_zone_count; i++) {
        if (!zone_has(&r->cam_zones[i], x, z)) continue;
        s_zone_idx = i;
        s_zone_view = &r->cam_zones[i].view;
        return i;
    }
    return s_zone_idx; /* fora de todos: fica a última */
}

const MATRIX *RoomRender_View(void) {
    const MATRIX *v = s_view_override ? s_view_override : s_zone_view ? s_zone_view : (s_room && s_room->camera) ? s_room->camera : &s_default_view;
    if (!s_shake_dx && !s_shake_dy && !s_shake_roll && !s_tilt_roll) return v; /* sem tremor: a vista de sempre, a mesma matriz */
    /* V' = Rz(giro) * V + (dx, dy, 0): a imagem toda gira e anda um pouco; a câmera da sala não muda (H3: o giro soma a
     * inclinação da tensão) */
    int32_t giro = s_shake_roll + s_tilt_roll;
    int32_t c = icos(giro), s = isin(giro);
    for (int j = 0; j < 3; j++) {
        int32_t m0 = v->m[0][j], m1 = v->m[1][j];
        s_shaken.m[0][j] = (int16_t)((c * m0 - s * m1) >> 12);
        s_shaken.m[1][j] = (int16_t)((s * m0 + c * m1) >> 12);
        s_shaken.m[2][j] = v->m[2][j];
    }
    int64_t t0 = v->t[0], t1 = v->t[1];
    s_shaken.t[0] = (int32_t)((c * t0 - s * t1) >> 12) + s_shake_dx;
    s_shaken.t[1] = (int32_t)((s * t0 + c * t1) >> 12) + s_shake_dy;
    s_shaken.t[2] = v->t[2];
    return &s_shaken;
}

const RoomDefinition *RoomRender_ActiveRoom(void) { return s_room; }

uint32_t RoomRender_LoadedTriangles(void) { return s_loaded_tris; }

uint32_t RoomRender_EntityCount(void) { return s_entity_count; }

int RoomRender_EntityLodFor(uint32_t i, int32_t depth) {
    if (!s_room || i >= s_entity_count) return 0;
    int level = 0;
    while (level < 3 && s_room->entities[i].lod_dist[level] > 0 && depth >= s_room->entities[i].lod_dist[level]) level++;
    return level;
}

uint32_t RoomRender_EntityLodTriangles(uint32_t i, int level) {
    if (i >= s_entity_count || level < 0 || level > 3) return 0;
    return level == 0 ? s_entity_model[i].f3_count : s_entity_lod[i][level - 1].f3_count;
}

uint32_t RoomRender_LodDrawn(int level) { return level >= 0 && level < 4 ? s_lod_drawn[level] : 0; }

uint32_t RoomRender_RejectedTriangles(void) { return s_rejected; }

uint32_t RoomRender_LostTriangles(void) { return s_lost; }

void RoomRender_SetTextureCorrection(int32_t max_error_px) { s_affine_err = max_error_px > 0 ? max_error_px : 0; }
int32_t RoomRender_GetTextureCorrection(void) { return s_affine_err; }
void RoomRender_SetAffineLevelCap(int max_levels) {
    if (max_levels < 0) max_levels = 0;
    if (max_levels > RR_AFFINE_SPLITS) max_levels = RR_AFFINE_SPLITS;
    s_affine_cap = max_levels;
    if (s_affine_niveis > s_affine_cap) s_affine_niveis = s_affine_cap;
}
int RoomRender_AffineSplits(void) { return s_affine_cap; }

uint32_t RoomRender_TextureSplits(void) { return s_affine_splits; }

uint32_t RoomRender_TexturesLoaded(void) { return s_tex_loaded; }

uint32_t RoomRender_TexturedDrawn(void) { return s_tex_drawn; }

/*
 * Luz: 50% + 50% do cosseno entre a normal (no mundo) e a direção da luz. Em vez de girar cada normal para o mundo
 * (9 multiplicações por triângulo), a luz é levada uma vez para o espaço do modelo: n·(Rᵀ·L) = (R·n)·L.
 * rot: rotação do modelo no mundo (ou NULL = identidade).
 */
/* luz da sala (direção, ambiente e cor em Q12); sem sala, a de sempre: 50% + 50% do cosseno, de cima à direita */
static const RoomLight s_default_light = { { LIGHT_X, LIGHT_Y, LIGHT_Z }, { 2048, 2048, 2048 }, { 2048, 2048, 2048 }, 0, { { { 0, 0, 0 }, 0, { 0, 0, 0 }, 0 } } };
static RoomLight s_dyn_light;
static int s_dyn_light_on;

void RoomRender_SetDynamicLight(const RoomLight *light) {
    if (!light) {
        s_dyn_light_on = 0;
        return;
    }
    s_dyn_light = *light;
    s_dyn_light_on = 1;
}

static const RoomLight *room_light(void) { return s_dyn_light_on ? &s_dyn_light : (s_room ? &s_room->light : &s_default_light); }

/*
 * Luzes pontuais (postes, lâmpadas): sem raiz quadrada e sem divisão por triângulo. A distância fica ao quadrado e o
 * "1/r²" de cada luz é calculado uma vez ao entrar na sala (s_point_inv). Cada pedaço do cenário guarda quais luzes
 * alcançam a esfera dele (s_chunk_points): longe de todo poste, o triângulo não paga nada. A mesma conta está no
 * Studio (PointLightMath.cs) e no verify.py (POINTTEST).
 */
static uint32_t s_point_inv[ROOM_MAX_POINT_LIGHTS];
static uint8_t s_chunk_points[ROOM_MAX_CHUNKS];
static int s_points_enabled = 1; /* o autoteste desliga para medir o custo */
static uint32_t s_gouraud_drawn; /* triângulos desenhados com degradê (Gouraud) no último RoomRender_Draw */

/*
 * Luz do cenário calculada uma vez, ao entrar na sala: o cenário e as luzes da sala não se mexem, então a cor de cada
 * triângulo (luz direcional + ambiente + postes) é sempre a mesma. Como nos jogos de PS1 (luz "assada"), o quadro só
 * copia a cor (4 bytes por triângulo, no resto da arena da sala). Sem espaço na arena, calcula a cada quadro como antes.
 */
static uint16_t s_chunk_first[ROOM_MAX_CHUNKS]; /* índice da 1ª primitiva de cada pedaço no TMD dele (para achar a cor no cache) */

static void point_inv(const RoomLight *L, uint32_t inv[ROOM_MAX_POINT_LIGHTS]) {
    for (uint32_t i = 0; i < L->point_count && i < ROOM_MAX_POINT_LIGHTS; i++) {
        int32_t r = L->points[i].radius;
        int32_t r2s = (r * r) >> 10;
        inv[i] = r2s > 0 ? 268435456u / (uint32_t)r2s : 0;
    }
}

/* força da luz (Q12, 0..4096) no ponto; n = normal da face (Q12) ou NULL (modelo inteiro, sem lado) */
static int32_t point_att(const RoomPointLight *p, uint32_t inv, int32_t x, int32_t y, int32_t z, const SVECTOR *n) {
    int32_t r = p->radius;
    int32_t dx = x - p->pos[0], dy = y - p->pos[1], dz = z - p->pos[2];
    if (dx <= -r || dx >= r || dy <= -r || dy >= r || dz <= -r || dz >= r) return 0;
    int32_t d2 = dx * dx + dy * dy + dz * dz;
    if (d2 >= r * r) return 0;
    if (n && -(n->vx * dx + n->vy * dy + n->vz * dz) <= 0) return 0; /* face de costas para a luz */
    /* faixa (P17): sem sinal; d2 < r² e inv = 2^28 / (r² >> 10) (point_inv), então (d2 >> 10) x inv fica perto de 2^28,
     * longe de 2^32 */
    int32_t t = (int32_t)(((uint32_t)(d2 >> 10) * inv) >> 16);      /* d²/r² em Q12 */
    int32_t a = 4096 - t;
    if (a < 0) a = 0;
    return (a * a) >> 12; /* queda suave: (1 - d²/r²)² */
}

/* soma das luzes pontuais (bits em mask) no ponto, por canal em Q12 */
static int point_sum(const RoomLight *L, const uint32_t *inv, uint8_t mask, int32_t x, int32_t y, int32_t z,
                     const SVECTOR *n, int32_t add[3]) {
    int any = 0;
    for (uint32_t i = 0; i < L->point_count && i < ROOM_MAX_POINT_LIGHTS; i++) {
        if (!(mask & (1u << i))) continue;
        int32_t a = point_att(&L->points[i], inv[i], x, y, z, n);
        if (!a) continue;
        add[0] += (L->points[i].color[0] * a) >> 12;
        add[1] += (L->points[i].color[1] * a) >> 12;
        add[2] += (L->points[i].color[2] * a) >> 12;
        any = 1;
    }
    return any;
}

/* ao entrar na sala: 1/r² de cada luz e quais luzes alcançam cada pedaço do cenário (esfera contra esfera) */
static void points_activate(const RoomDefinition *room) {
    const RoomLight *L = &room->light;
    s_all_points = 0;
    point_inv(L, s_point_inv);
    for (uint32_t i = 0; i < L->point_count && i < ROOM_MAX_POINT_LIGHTS; i++) s_all_points |= (uint8_t)(1u << i);
    s_all_points &= (uint8_t)~RoomState_LightsOff(room->id); /* as luzes que o script apagou (apagar_luz) */
    s_baked_points = 0;
    for (uint32_t i = 0; i < L->point_count && i < ROOM_MAX_POINT_LIGHTS; i++)
        if (L->points[i].flags & 1u) s_baked_points |= (uint8_t)(1u << i);
    for (uint32_t k = 0; k < room->chunk_count && k < sizeof(s_chunk_points); k++) {
        const RoomChunk *ch = &room->chunks[k];
        uint8_t m = 0;
        for (uint32_t i = 0; i < L->point_count && i < ROOM_MAX_POINT_LIGHTS; i++) {
            const RoomPointLight *p = &L->points[i];
            /* em 1/16 de unidade para o quadrado caber em 32 bits; +2 de folga cobre o arredondamento */
            int32_t dx = (ch->center.vx - p->pos[0]) >> 4, dy = (ch->center.vy - p->pos[1]) >> 4, dz = (ch->center.vz - p->pos[2]) >> 4;
            int32_t reach = ((ch->radius + p->radius) >> 4) + 2;
            if (dx * dx + dy * dy + dz * dz < reach * reach) m |= (uint8_t)(1u << i);
        }
        s_chunk_points[k] = m;
    }
}

void RoomRender_SetPointLights(int on) { s_points_enabled = on; }

static void lit_cache_build(RoomPiece *pc, uint8_t *mem, uint32_t size);

uint8_t RoomRender_PointMask(void) { return s_all_points; }

void RoomRender_Relight(void) {
    if (!s_room) return;
    points_activate(s_room);
    /* a luz pronta de cada peça carregada, de novo, no mesmo lugar (o custo é o da entrada na sala, uma vez) */
    for (uint32_t i = 0; i < s_piece_count; i++) {
        RoomPiece *pc = &s_pieces[i];
        if (pc->cell == ROOM_PIECE_FREE || !pc->lit_mem) continue;
        lit_cache_build(pc, pc->lit_mem, pc->lit_cap);
    }
}

const MATRIX *RoomRender_EntityWorld(uint32_t i, MATRIX *tmp) {
    const MATRIX *w = &s_room->entities[i].world;
    int32_t a = RoomState_Angle(s_room->id, i);
    if (a == 0) return w;
    /* o giro do script em volta do eixo de pé da própria entidade: m' = m . Ry (o Ry antes, no espaço do modelo) */
    int32_t c = icos(a), s = isin(a);
    for (int r = 0; r < 3; r++) {
        int32_t m0 = w->m[r][0], m1 = w->m[r][1], m2 = w->m[r][2];
        tmp->m[r][0] = (int16_t)((m0 * c - m2 * s) >> 12);
        tmp->m[r][1] = (int16_t)m1;
        tmp->m[r][2] = (int16_t)((m0 * s + m2 * c) >> 12);
    }
    tmp->t[0] = w->t[0];
    tmp->t[1] = w->t[1];
    tmp->t[2] = w->t[2];
    return tmp;
}

int RoomRender_EntityBola(uint32_t i, int32_t c[3], int32_t *raio, uint8_t rgb[3]) {
    if (!s_room || i >= s_entity_count || !s_entity_model[i].verts) return 0;
    MATRIX girada;
    const MATRIX *w = RoomRender_EntityWorld(i, &girada);
    const TmdModel *em = &s_entity_model[i];
    const SVECTOR *k = &em->center;
    for (int e = 0; e < 3; e++) c[e] = ((w->m[e][0] * k->vx + w->m[e][1] * k->vy + w->m[e][2] * k->vz) >> 12) + w->t[e];
    int32_t a = w->m[0][0] >> 2, b = w->m[1][0] >> 2, d = w->m[2][0] >> 2; /* a escala pela 1ª coluna (Q10) */
    *raio = (em->radius * ((int32_t)Combat_Isqrt((uint32_t)(a * a + b * b + d * d)) << 2)) >> 12;
    rgb[0] = rgb[1] = rgb[2] = 128; /* o TMD só com textura: cinza */
    const uint8_t *p = em->prims;
    for (uint32_t n = 0; n < em->prim_count; n++) {
        const uint32_t ilen = p[1], code = p[3] & 0xFC;
        if (code == 0x20 && ilen == 3) { /* o F3 liso: a cor depois do cabeçalho */
            rgb[0] = p[4], rgb[1] = p[5], rgb[2] = p[6];
            break;
        }
        p += 4 + ilen * 4;
    }
    return 1;
}

void RoomRender_SetAo(int on) { s_ao_enabled = on; }
void RoomRender_SetLuzAssada(int on) { s_luz_enabled = on; }
uint32_t RoomRender_LuzCorners(void) { return s_luz_corners; }

uint32_t RoomRender_AoCorners(void) { return s_ao_corners; }
void RoomRender_SetSmooth(int on) { s_smooth_enabled = on; }
uint32_t RoomRender_SmoothCorners(void) { return s_smooth_corners; }

/* a normal suave do canto j da primitiva i (item 60d): os bytes x 127 viram Q12 (x 32, 127 x 32 = 4064 ~ 1,0) */
static void smooth_normal(const int8_t *s, uint32_t i, int j, SVECTOR *n) {
    const int8_t *q = s + i * 9u + (uint32_t)j * 3u;
    n->vx = (int16_t)(q[0] * 32);
    n->vy = (int16_t)(q[1] * 32);
    n->vz = (int16_t)(q[2] * 32);
    n->pad = 0;
}

uint8_t RoomRender_AoApply(uint8_t c, uint8_t f) {
    uint32_t v = ((uint32_t)c * f) >> 7;
    return (uint8_t)(v > 255u ? 255u : v);
}

uint32_t RoomRender_PointLitTriangles(void) { return s_point_lit; }

uint32_t RoomRender_GouraudDrawn(void) { return s_gouraud_drawn; }

const TmdModel *RoomRender_RoomModelForTest(void) { return s_piece_count > 0 && s_pieces[0].cell != ROOM_PIECE_FREE ? &s_pieces[0].model : NULL; }

static void light_local(const MATRIX *rot, int32_t out[3]) {
    const int16_t *d = room_light()->dir;
    if (!rot) {
        out[0] = d[0];
        out[1] = d[1];
        out[2] = d[2];
        return;
    }
    out[0] = (rot->m[0][0] * d[0] + rot->m[1][0] * d[1] + rot->m[2][0] * d[2]) >> 12;
    out[1] = (rot->m[0][1] * d[0] + rot->m[1][1] * d[1] + rot->m[2][1] * d[2]) >> 12;
    out[2] = (rot->m[0][2] * d[0] + rot->m[1][2] * d[1] + rot->m[2][2] * d[2]) >> 12;
}

/* Distância entre o menor e o maior de três valores (tamanho do triângulo na tela, em um eixo) */
static int32_t span3(int32_t a, int32_t b, int32_t c);

/* o erro afim estimado passa do limite? (sem divisão: tamanho × (zmax − zmin) > limite × (zmax + zmin)) */
static inline int affine_over(int32_t x0, int32_t y0, int32_t x1, int32_t y1, int32_t x2, int32_t y2, const int32_t *sz) {
    int32_t zmin = sz[0], zmax = sz[0];
    if (sz[1] < zmin) zmin = sz[1];
    if (sz[2] < zmin) zmin = sz[2];
    if (sz[1] > zmax) zmax = sz[1];
    if (sz[2] > zmax) zmax = sz[2];
    if (zmin <= 0) return 0; /* colado na câmera: o caminho de perto cuida */
    int32_t sx = span3(x0, x1, x2), sy = span3(y0, y1, y2);
    int32_t span = sx > sy ? sx : sy;
    return span * (zmax - zmin) > s_affine_err * (zmax + zmin);
}

/*
 * DT-476 (14/11/2026): o erro afim de uma ARESTA (a mesma conta do affine_over, só com as 2 pontas): a divisão passou a
 * ser por aresta para os dois triângulos que dividem uma aresta decidirem igual (eles veem as mesmas 2 pontas
 * projetadas). Pela conta do triângulo inteiro, um dividia e o vizinho não: a aresta ficava com um ponto no meio de um
 * lado só (T-junction), e o PS1 deixava a fresta de 1 pixel (a linha pontilhada no chão) e os quadrados desencontrados.
 */
static inline int edge_over(int32_t xa, int32_t ya, int32_t za, int32_t xb, int32_t yb, int32_t zb) {
    if (za <= 0 || zb <= 0) return 0;
    int32_t dx = xa - xb, dy = ya - yb, dz = za - zb;
    if (dx < 0) dx = -dx;
    if (dy < 0) dy = -dy;
    if (dz < 0) dz = -dz;
    return (dx > dy ? dx : dy) * dz > s_affine_err * (za + zb);
}

static int32_t span3(int32_t a, int32_t b, int32_t c) {
    int32_t lo = a < b ? a : b, hi = a < b ? b : a;
    if (c < lo) lo = c;
    if (c > hi) hi = c;
    return hi - lo;
}

/*
 * Triângulos colados na câmera estouram a tela da GTE (SX/SY saturam em -1024..+1023) ou passam do limite da GPU
 * (1023 x 511 px) e sairiam deformados ou sumiriam inteiros. Como os jogos de PS1 fazem: divide o triângulo em 4
 * (pontos médios, no espaço do modelo) e tenta de novo, até RR_NEAR_SPLITS níveis. Só os pedaços que ainda
 * estouram no último nível são descartados (contados em s_rejected). R5 (01/11): o que cruza o plano da câmera é cortado
 * no plano (near_clip) em vez de dividido, e o que está inteiro entre a câmera e o plano (z < H: colado na lente) sai na
 * hora: dividido, ele seguia estourado até o último nível (o custo) e era contado como buraco.
 */
#define RR_NEAR_SPLITS 3
#define RR_CORTADO 16 /* no depth: o pedaço já cortado no plano da câmera (não corta de novo); o nível é depth & 15 */
/* P01: sem recursão (o draw_tri_pilha percorre os pedaços por uma pilha de trabalho no scratchpad) */
#define RR_SCREEN_W SCREEN_W /* a tela do jogo, com o centro no SetGeomOffset do main.c (screen.h) */
#define RR_SCREEN_H SCREEN_H
#define RR_BAD_FLAGS ((1u << 17) | (1u << 14) | (1u << 13)) /* divisão saturada, SX saturado, SY saturado */

/*
 * Chão por trás de tudo: a Ordering Table ordena pela profundidade MÉDIA do triângulo (AVSZ3). Um triângulo de piso de
 * 4 m tem a média mais perto da câmera que um objeto pequeno em cima dele (bloco, baú, inimigo) e era pintado por cima
 * de parte dele. Como nos jogos de PS1, as faces do cenário voltadas para cima (normal Y <= -0,9, Y para baixo) e no
 * nível do chão (até 30 cm de altura) vão para o fim da OT, desenhadas primeiro; entre elas, a mais alta vai depois
 * (tapete, fogo, marcas por cima do piso). Numa sala fechada nada fica abaixo do chão, então a ordem continua certa.
 * Mesas e caixotes mais altos ordenam pela média, como o resto.
 */
#define RR_FLOOR_NY (-3686)
#define RR_FLOOR_MAX_H 307 /* 30 cm (1 m = 1024) */

typedef struct {
    uint32_t *ot;
    uint32_t ot_length;
    uint8_t *pool;
    uint32_t *offset;
    uint32_t pool_size;
    CVECTOR lit;              /* cor do triângulo já com a luz (calculada só se algum pedaço for desenhado) */
    uint8_t lit_ready;
    const SVECTOR *normal;    /* normal do triângulo (Q12, espaço do modelo) */
    const uint8_t *rgb;       /* cor de base do triângulo */
    int32_t light[3];         /* direção da luz no espaço do modelo */
    uint32_t drawn;
    uint8_t floor_back;       /* modelo da sala: chão vai para o fim da OT */
    uint16_t tpage, clut;     /* do triângulo com textura atual (TSB e CBA do TMD) */
    int32_t amb[3], col[3];   /* luz da sala (Q12), copiada uma vez por modelo */
    uint8_t gray_light;       /* os 3 canais iguais: uma conta só por triângulo (como sempre foi) */
    uint8_t point_mask;       /* luzes pontuais que alcançam o pedaço atual (só o cenário da sala) */
    const SVECTOR *tv[3];     /* vértices originais do triângulo (centro para as luzes pontuais) */
    const RoomLight *room;    /* luz da sala (luzes pontuais) */
    const uint32_t *inv;      /* 1/r² de cada luz pontual */
    const CVECTOR *lit_cache; /* cor pronta de cada vértice (3 por primitiva, cenário da sala) ou NULL */
    uint8_t semi, semi_abr;   /* DT-421: o triângulo misturado (o bit ABE do TMD) e, sem textura, o modo (ABR) */
} DrawCtx;

/* copia a luz da sala para o contexto (uma vez por modelo, não por triângulo) */
static void ctx_room_light(DrawCtx *c) {
    const RoomLight *L = room_light();
    for (int k = 0; k < 3; k++) {
        c->amb[k] = L->ambient[k];
        c->col[k] = L->color[k];
    }
    c->gray_light = L->ambient[0] == L->ambient[1] && L->ambient[1] == L->ambient[2] && L->color[0] == L->color[1] && L->color[1] == L->color[2];
    c->room = L;
    c->inv = s_point_inv;
}

/*
 * A4: a luz do modelo pelas sondas da sala: a grade a 1 m do chão (a luz assada que chega de todos os lados) lida entre
 * os 4 pontos em volta (bilinear, Q8). Fora da grade vale a borda.
 */
int RoomRender_ProbeLight(const RoomDefinition *room, int32_t x, int32_t z, int32_t amb[3], int32_t *sol) {
    if (!room || !room->probes || !room->probe_nx || !room->probe_nz || !room->probe_step) return 0;
    int32_t nx = room->probe_nx, nz = room->probe_nz;
    int32_t fx = ((x - room->probe_x0) << 8) / (int32_t)room->probe_step;
    int32_t fz = ((z - room->probe_z0) << 8) / (int32_t)room->probe_step;
    if (fx < 0) fx = 0;
    if (fz < 0) fz = 0;
    if (fx > (nx - 1) << 8) fx = (nx - 1) << 8;
    if (fz > (nz - 1) << 8) fz = (nz - 1) << 8;
    int32_t ix = fx >> 8, iz = fz >> 8, tx = fx & 255, tz = fz & 255;
    int32_t ix1 = ix + 1 < nx ? ix + 1 : ix, iz1 = iz + 1 < nz ? iz + 1 : iz;
    const uint8_t *p00 = room->probes + (uint32_t)(iz * nx + ix) * 4u, *p10 = room->probes + (uint32_t)(iz * nx + ix1) * 4u;
    const uint8_t *p01 = room->probes + (uint32_t)(iz1 * nx + ix) * 4u, *p11 = room->probes + (uint32_t)(iz1 * nx + ix1) * 4u;
    for (int k = 0; k < 4; k++) {
        int32_t a = p00[k] * (256 - tx) + p10[k] * tx, b = p01[k] * (256 - tx) + p11[k] * tx;
        int32_t v = (a * (256 - tz) + b * tz) >> 16; /* 0..255; faixa (P17): a e b <= 255 x 256, a soma <= 2^24 */
        if (k < 3) amb[k] = v << 5;                   /* 128 = 4096 (Q12) */
        else *sol = v;
    }
    return 1;
}

/* modelo inteiro (entidade ou personagem) perto de um poste: as luzes pontuais, pela posição dele, somam na luz
 * ambiente do modelo (uma conta por modelo, não por triângulo) */
/* 29/10: a luz do lugar de um personagem inteiro (a sonda e as lâmpadas no centro dele), calculada uma vez no começo do
 * desenho e usada por todas as peças: era refeita em cada peça (cerca de 1,3 linha cada, 16 linhas por quadro na Claire) */
static int s_model_light_on;
static int32_t s_model_amb[3], s_model_col[3];
static uint8_t s_model_gray;
static uint8_t s_model_burn; /* 29/10: o corpo queimando (RoomRender_SetModelBurn) */

static void ctx_model_points(DrawCtx *c, const MATRIX *world) {
    if (s_model_light_on) {
        for (int k = 0; k < 3; k++) {
            c->amb[k] = s_model_amb[k];
            c->col[k] = s_model_col[k];
        }
        c->gray_light = s_model_gray;
        return;
    }
    /* A4: na sala com a luz assada, o modelo pega a luz do lugar (a sonda) no lugar do ambiente; a luz direcional vale
     * só na parte que chega ali (o sol bloqueado pelo telhado não acende o personagem); as lâmpadas fixas já estão na
     * sonda, então só as ligáveis somam por cima */
    int32_t pamb[3], sol;
    if (world && s_luz_enabled && RoomRender_ProbeLight(s_room, world->t[0], world->t[2], pamb, &sol)) {
        for (int k = 0; k < 3; k++) {
            c->amb[k] = pamb[k];
            c->col[k] = (c->col[k] * sol) >> 7;
        }
        c->gray_light = c->amb[0] == c->amb[1] && c->amb[1] == c->amb[2] && c->col[0] == c->col[1] && c->col[1] == c->col[2];
        uint8_t vivas = (uint8_t)(s_all_points & ~s_baked_points);
        if (!s_points_enabled || !vivas) return;
        int32_t add[3] = { 0, 0, 0 };
        if (!point_sum(c->room, c->inv, vivas, world->t[0], world->t[1], world->t[2], NULL, add)) return;
        for (int k = 0; k < 3; k++) c->amb[k] += add[k];
        c->gray_light = c->gray_light && add[0] == add[1] && add[1] == add[2];
        return;
    }
    if (!s_points_enabled || !s_all_points || !world) return;
    int32_t add[3] = { 0, 0, 0 };
    if (!point_sum(c->room, c->inv, s_all_points, world->t[0], world->t[1], world->t[2], NULL, add)) return;
    for (int k = 0; k < 3; k++) c->amb[k] += add[k];
    c->gray_light = c->gray_light && add[0] == add[1] && add[1] == add[2];
}

void RoomRender_BeginModelLight(const MATRIX *world) {
    DrawCtx c;
    memset(&c, 0, sizeof(c));
    s_model_light_on = 0;
    ctx_room_light(&c);
    /* no meio do corpo (0,9 m acima dos pés; o Y do PS1 cresce para baixo), como a média das peças de antes */
    MATRIX meio = *world;
    meio.t[1] -= 922;
    ctx_model_points(&c, &meio);
    for (int k = 0; k < 3; k++) {
        s_model_amb[k] = c.amb[k];
        s_model_col[k] = c.col[k];
    }
    s_model_gray = c.gray_light;
    if (s_model_burn) {
        /* 29/10: o corpo queimando: a luz cai até ~13% (o carvão) e o fogo soma o laranja por cima (mais vermelho que
         * verde, nada de azul); a luz cinza vira colorida para o laranja aparecer */
        int32_t esc = 4096 - (int32_t)s_model_burn * 14;
        for (int k = 0; k < 3; k++) {
            s_model_amb[k] = s_model_amb[k] * esc >> 12;
            s_model_col[k] = s_model_col[k] * esc >> 12;
        }
        if (s_model_gray) {
            s_model_amb[1] = s_model_amb[2] = s_model_amb[0];
            s_model_col[1] = s_model_col[2] = s_model_col[0];
            s_model_gray = 0;
        }
        int32_t brilho = 255 - (int32_t)s_model_burn / 2; /* o fogo é mais forte no começo e vai baixando */
        s_model_amb[0] += brilho * 6;
        s_model_amb[1] += brilho * 2;
    }
    s_model_light_on = 1;
}

void RoomRender_SetModelBurn(uint8_t burn) { s_model_burn = burn; }

int32_t RoomRender_ModelLightGB(void) { return s_model_amb[1] + s_model_amb[2] + s_model_col[1] + s_model_col[2]; }

void RoomRender_EndModelLight(void) { s_model_light_on = 0; }

/* Cor com a luz, na primeira vez que um pedaço do triângulo vai para a tela (os de costas não pagam a conta). */
/*
 * Cor de uma face no ponto (x, y, z): luz da sala pela normal (ambiente + cor x cos) e as luzes pontuais (bits em
 * mask) pela distância até o ponto, por canal, limitada a 255. Devolve 1 se algum poste alcançou o ponto.
 */
static int shade_at(const DrawCtx *c, uint8_t mask, int32_t x, int32_t y, int32_t z, CVECTOR *out) {
    int32_t d = (c->normal->vx * c->light[0] + c->normal->vy * c->light[1] + c->normal->vz * c->light[2]) >> 12;
    if (d < 0) d = 0;
    if (d > 4096) d = 4096;
    int32_t r, g, b;
    int32_t add[3] = { 0, 0, 0 };
    int lit_by_point = mask ? point_sum(c->room, c->inv, mask, x, y, z, c->normal, add) : 0;
    if (c->gray_light && !lit_by_point) {
        int32_t s = c->amb[0] + ((c->col[0] * d) >> 12);
        r = (c->rgb[0] * s) >> 12;
        g = (c->rgb[1] * s) >> 12;
        b = (c->rgb[2] * s) >> 12;
    } else {
        r = (c->rgb[0] * (c->amb[0] + ((c->col[0] * d) >> 12) + add[0])) >> 12;
        g = (c->rgb[1] * (c->amb[1] + ((c->col[1] * d) >> 12) + add[1])) >> 12;
        b = (c->rgb[2] * (c->amb[2] + ((c->col[2] * d) >> 12) + add[2])) >> 12;
    }
    out->r = (uint8_t)(r > 255 ? 255 : r);
    out->g = (uint8_t)(g > 255 ? 255 : g);
    out->b = (uint8_t)(b > 255 ? 255 : b);
    return lit_by_point;
}

/* Cor lisa com a luz, na primeira vez que um pedaço do triângulo vai para a tela (os de costas não pagam a conta).
 * Sem a luz pronta da sala (lit_cache_build), os postes valem pelo centro do triângulo. */
static void ctx_light(DrawCtx *c) {
    if (c->lit_ready) return;
    int32_t x = 0, y = 0, z = 0;
    if (c->point_mask) {
        /* centro do triângulo: soma x 21845 >> 16 (~ /3, sem divisão). Faixa (P17): 3 x 32767 x 21845 = 2.147.385.345,
         * a 98 mil de 2^31: NÃO aumente a constante nem some um quarto termo */
        const SVECTOR *a = c->tv[0], *e = c->tv[1], *f = c->tv[2];
        x = (((int32_t)a->vx + e->vx + f->vx) * 21845) >> 16;
        y = (((int32_t)a->vy + e->vy + f->vy) * 21845) >> 16;
        z = (((int32_t)a->vz + e->vz + f->vz) * 21845) >> 16;
    }
    shade_at(c, c->point_mask, x, y, z, &c->lit);
    c->lit_ready = 1;
}

static void mid(const SVECTOR *a, const SVECTOR *b, SVECTOR *out) {
    out->vx = (int16_t)(((int32_t)a->vx + b->vx) >> 1);
    out->vy = (int16_t)(((int32_t)a->vy + b->vy) >> 1);
    out->vz = (int16_t)(((int32_t)a->vz + b->vz) >> 1);
    out->pad = 0;
}

static void mid_rgb(const CVECTOR *a, const CVECTOR *b, CVECTOR *out) {
    out->r = (uint8_t)((a->r + b->r) >> 1);
    out->g = (uint8_t)((a->g + b->g) >> 1);
    out->b = (uint8_t)((a->b + b->b) >> 1);
    out->cd = 0;
}

/*
 * P01 (13/11/2026): a subdivisão sem recursão. Antes, draw_tri chamava split_tri e near_clip, que chamavam draw_tri de
 * novo (até 4 níveis, com os pontos médios, as cores e a UV de cada nível na pilha de C). Agora o draw_tri_one desenha um
 * triângulo e só diz se ele precisa ser dividido ou cortado; os pedaços vão para uma pilha de trabalho fixa no scratchpad
 * (o mapa em include/ps1_spad_map.h), e o laço do draw_tri_pilha tira um por vez. Os filhos entram ao contrário (a pilha
 * é LIFO), então a ordem de desenho é a mesma da recursão: a, b, d, e. O caminho comum (o triângulo que não divide) não
 * copia nada: só o que divide entra na pilha.
 */
typedef struct {
    SVECTOR v[3];  /* 24 B */
    CVECTOR c[3];  /* 12 B, alinhadas a 4 (o gte_ldrgb3 lê palavras) */
    uint8_t uv[6];
    uint8_t depth; /* o nível (bits 0-3) e o RR_CORTADO */
    uint8_t flags; /* 1: tem UV; 2: tem cor por vértice */
} RrWork;
_Static_assert(sizeof(RrWork) == 44 && (sizeof(RrWork) & 3u) == 0, "o item da pilha da subdivisao tem 44 bytes, multiplo de 4");

/* o pior caso de itens ao mesmo tempo: cada divisão tira 1 e põe 4 (+3) até a profundidade máxima, mais 1 do corte no plano
 * (tira 1 e põe 2); e 1 lugar para o item que está sendo desenhado */
#define RR_WORK_PROF (RR_NEAR_SPLITS > RR_AFFINE_SPLITS ? RR_NEAR_SPLITS : RR_AFFINE_SPLITS)
#define RR_WORK_MAX (1 + 3 * RR_WORK_PROF + 1)
#define RR_WORK_BASE ((RrWork *)SPAD_PTR(SPAD_SUBDIV_INICIO))
_Static_assert((RR_WORK_MAX + 1) * sizeof(RrWork) <= SPAD_SUBDIV_TAM, "a pilha da subdivisao passa da area dela no scratchpad");

volatile uint8_t g_spad_fase = SPAD_FASE_JOGO;
static int s_work_topo;

/* põe um pedaço na pilha; cheia (não acontece pela conta de cima), ele é contado como perdido e sai, sem escrever fora */
static void push_work(const SVECTOR *v0, const SVECTOR *v1, const SVECTOR *v2, const uint8_t *uv, const CVECTOR *vc, int depth) {
    if (s_work_topo >= RR_WORK_MAX) {
        s_rejected++;
        s_lost++;
        return;
    }
    RrWork *w = &RR_WORK_BASE[s_work_topo++];
    w->v[0] = *v0;
    w->v[1] = *v1;
    w->v[2] = *v2;
    w->depth = (uint8_t)depth;
    w->flags = (uint8_t)((uv ? 1 : 0) | (vc ? 2 : 0));
    if (uv)
        for (int k = 0; k < 6; k++) w->uv[k] = uv[k];
    if (vc) {
        w->c[0] = vc[0];
        w->c[1] = vc[1];
        w->c[2] = vc[2];
    }
}

/*
 * Triângulo com a projeção estourada (vértice atrás ou colado na câmera): antes de dividir, os 3 vértices vão para o
 * espaço da câmera (RTV0TR da GTE: R·v + T) e, se os três estão do lado de fora de um mesmo plano da vista (atrás do
 * plano próximo, ou além da esquerda, direita, cima ou baixo da tela), o triângulo não aparece: sai sem dividir.
 * Medido na Casa Fechada: as paredes atrás da câmera de canto eram divididas até 64 pedaços cada para nada.
 * Folga de 8 pixels nas bordas (o plano usa 168/128 em vez de 160/120).
 */
static int __attribute__((noinline)) outside_view(const SVECTOR *v0, const SVECTOR *v1, const SVECTOR *v2) {
    int32_t p[3][3];
    const SVECTOR *v[3] = { v0, v1, v2 };
    for (int i = 0; i < 3; i++) {
        gte_ldv0(v[i]);
        gte_rtv0tr();
        gte_stlvnl(p[i]);
    }
    int32_t h = Atmosphere_CurrentH();
    int behind = 1, right = 1, left = 1, below = 1, above = 1;
    for (int i = 0; i < 3; i++) {
        int32_t x = p[i][0], y = p[i][1], z = p[i][2];
        if (z >= 16) behind = 0;
        /* x/y já vêm esticados para a tela (Screen_SetGteMatrix): a borda escala junto */
        if (!(x * h > z * SX(168))) right = 0;
        if (!(-x * h > z * SX(168))) left = 0;
        if (!(y * h > z * 128)) below = 0;
        if (!(-y * h > z * 128)) above = 0;
    }
    return behind | right | left | below | above;
}

/* R5: onde o pedaço está em relação ao plano z = H da câmera: 0 na frente, 1 cruzando, 2 inteiro antes dele (colado na
 * lente ou atrás da câmera) */
static int __attribute__((noinline)) sz_plano(const SVECTOR *v0, const SVECTOR *v1, const SVECTOR *v2) {
    const SVECTOR *v[3] = { v0, v1, v2 };
    int32_t zn = Atmosphere_CurrentH();
    int atras = 0, frente = 0;
    for (int i = 0; i < 3; i++) {
        int32_t p[3];
        gte_ldv0(v[i]);
        gte_rtv0tr();
        gte_stlvnl(p);
        if (p[2] < zn) atras = 1;
        else frente = 1;
    }
    return !atras ? 0 : (frente ? 1 : 2);
}

/*
 * R5 (01/11): o pedaço que ainda cruza o plano da câmera depois das RR_NEAR_SPLITS divisões era jogado fora e virava
 * um buraco perto da câmera (o robô achou 26 de 259 pontos com até 20 pedaços perdidos). Como os jogos de PS1 fazem:
 * corta o triângulo no plano z = H (a profundidade é linear no espaço do modelo, então o ponto do corte sai da
 * interpolação dos vértices do modelo) e desenha a parte da frente: 1 triângulo (dois vértices atrás) ou 2 (um atrás).
 * A UV e as cores vão junto. Os pedaços cortados levam RR_CORTADO no depth (não são cortados de novo).
 *
 * P21 (13/11/2026), a escolha, para ninguém "corrigir" de volta: a diretiva pedia, no triângulo que cruza o plano
 * (min_sz < 64 e max_sz >= 64), a divisão forçada de nível 2 (16 pedaços). O corte no plano é melhor: sai 1 ou 2
 * triângulos em vez de 16 (menos GTE e menos GPU), e o pedaço de trás some inteiro em vez de sobrar como buraco no último
 * nível da divisão. A prova é o gate de sala e o robô (verify.py sala/emulator), que contam os pedaços perdidos pelo
 * s_lost (RoomRender_LostTriangles): com o corte, eles não aparecem perto da câmera.
 */
static void __attribute__((noinline)) near_clip(DrawCtx *c, const SVECTOR *v0, const SVECTOR *v1, const SVECTOR *v2,
                                                const uint8_t *uv, const CVECTOR *vc, int depth) {
    const SVECTOR *v[3] = { v0, v1, v2 };
    int32_t z[3];
    for (int i = 0; i < 3; i++) {
        int32_t p[3];
        gte_ldv0(v[i]);
        gte_rtv0tr();
        gte_stlvnl(p);
        z[i] = p[2];
    }
    int32_t zn = Atmosphere_CurrentH();
    SVECTOR o[4];
    uint8_t ou[8] = { 0 };
    CVECTOR oc[4] = { { 0 } };
    int n = 0;
    for (int i = 0; i < 3; i++) {
        int j = i == 2 ? 0 : i + 1;
        int fi = z[i] >= zn, fj = z[j] >= zn;
        if (fi) {
            o[n] = *v[i];
            if (uv) {
                ou[2 * n] = uv[2 * i];
                ou[2 * n + 1] = uv[2 * i + 1];
            }
            if (vc) oc[n] = vc[i];
            n++;
        }
        if (fi != fj) {
            int32_t t = ((zn - z[i]) << 12) / (z[j] - z[i]); /* Q12: de v[i] até o plano */
            o[n].vx = (int16_t)(v[i]->vx + (((v[j]->vx - v[i]->vx) * t) >> 12));
            o[n].vy = (int16_t)(v[i]->vy + (((v[j]->vy - v[i]->vy) * t) >> 12));
            o[n].vz = (int16_t)(v[i]->vz + (((v[j]->vz - v[i]->vz) * t) >> 12));
            o[n].pad = 0;
            if (uv) {
                ou[2 * n] = (uint8_t)(uv[2 * i] + (((uv[2 * j] - uv[2 * i]) * t) >> 12));
                ou[2 * n + 1] = (uint8_t)(uv[2 * i + 1] + (((uv[2 * j + 1] - uv[2 * i + 1]) * t) >> 12));
            }
            if (vc) {
                oc[n].r = (uint8_t)(vc[i].r + (((vc[j].r - vc[i].r) * t) >> 12));
                oc[n].g = (uint8_t)(vc[i].g + (((vc[j].g - vc[i].g) * t) >> 12));
                oc[n].b = (uint8_t)(vc[i].b + (((vc[j].b - vc[i].b) * t) >> 12));
                oc[n].cd = vc[i].cd;
            }
            n++;
        }
    }
    if (n < 3) return; /* inteiro atrás do plano */
    (void)c;
    /* P01: para a pilha, o 2º pedaço antes (sai depois do 1º, a ordem de antes) */
    if (n == 4) {
        uint8_t u2[6] = { ou[0], ou[1], ou[4], ou[5], ou[6], ou[7] };
        CVECTOR c2[3] __attribute__((aligned(4))) = { oc[0], oc[2], oc[3] };
        push_work(&o[0], &o[2], &o[3], uv ? u2 : NULL, vc ? c2 : NULL, depth | RR_CORTADO);
    }
    CVECTOR c1[3] __attribute__((aligned(4))) = { oc[0], oc[1], oc[2] };
    push_work(&o[0], &o[1], &o[2], uv ? ou : NULL, vc ? c1 : NULL, depth | RR_CORTADO);
}

/*
 * Triângulo colado na câmera: divide em 4 (pontos médios) e tenta de novo; a UV e as cores vão junto. Fica fora do
 * draw_tri (é raro): o código que roda em todo triângulo continua pequeno e cabe na cache de instruções (4 KB).
 */
static void __attribute__((noinline)) split_tri(DrawCtx *c, const SVECTOR *v0, const SVECTOR *v1, const SVECTOR *v2,
                                                const uint8_t *uv, const CVECTOR *vc, int depth) {
    SVECTOR m01, m12, m20;
    mid(v0, v1, &m01);
    mid(v1, v2, &m12);
    mid(v2, v0, &m20);
    /* os 4 pedaços mantêm a ordem dos vértices (mesma face para fora) */
    CVECTOR ca[3] __attribute__((aligned(4))), cb[3] __attribute__((aligned(4)));
    CVECTOR cd[3] __attribute__((aligned(4))), ce[3] __attribute__((aligned(4)));
    const CVECTOR *pa = NULL, *pb = NULL, *pd = NULL, *pe = NULL;
    if (vc) {
        CVECTOR c01, c12, c20;
        mid_rgb(&vc[0], &vc[1], &c01);
        mid_rgb(&vc[1], &vc[2], &c12);
        mid_rgb(&vc[2], &vc[0], &c20);
        ca[0] = vc[0]; ca[1] = c01; ca[2] = c20;
        cb[0] = c01; cb[1] = vc[1]; cb[2] = c12;
        cd[0] = c20; cd[1] = c12; cd[2] = vc[2];
        ce[0] = c01; ce[1] = c12; ce[2] = c20;
        pa = ca; pb = cb; pd = cd; pe = ce;
    }
    if (uv) {
        uint8_t a[6], b[6], d[6], e[6];
        uint8_t u01 = (uint8_t)((uv[0] + uv[2]) >> 1), w01 = (uint8_t)((uv[1] + uv[3]) >> 1);
        uint8_t u12 = (uint8_t)((uv[2] + uv[4]) >> 1), w12 = (uint8_t)((uv[3] + uv[5]) >> 1);
        uint8_t u20 = (uint8_t)((uv[4] + uv[0]) >> 1), w20 = (uint8_t)((uv[5] + uv[1]) >> 1);
        a[0] = uv[0]; a[1] = uv[1]; a[2] = u01; a[3] = w01; a[4] = u20; a[5] = w20;
        b[0] = u01; b[1] = w01; b[2] = uv[2]; b[3] = uv[3]; b[4] = u12; b[5] = w12;
        d[0] = u20; d[1] = w20; d[2] = u12; d[3] = w12; d[4] = uv[4]; d[5] = uv[5];
        e[0] = u01; e[1] = w01; e[2] = u12; e[3] = w12; e[4] = u20; e[5] = w20;
        /* P01: para a pilha, ao contrário (saem a, b, d, e, a ordem da recursão de antes) */
        push_work(&m01, &m12, &m20, e, pe, depth + 1);
        push_work(&m20, &m12, v2, d, pd, depth + 1);
        push_work(&m01, v1, &m12, b, pb, depth + 1);
        push_work(v0, &m01, &m20, a, pa, depth + 1);
    } else {
        push_work(&m01, &m12, &m20, NULL, pe, depth + 1);
        push_work(&m20, &m12, v2, NULL, pd, depth + 1);
        push_work(&m01, v1, &m12, NULL, pb, depth + 1);
        push_work(v0, &m01, &m20, NULL, pa, depth + 1);
    }
    (void)c;
}

/*
 * DT-476 (14/11/2026): a divisão de 1 ou 2 arestas (as 3 são o split_tri). Os vértices giram (a mesma ordem, a mesma
 * face) para a aresta que divide ficar sempre no mesmo lugar: com 1 aresta (a-b, o meio m), os pedaços (a, m, c) e
 * (m, b, c); com 2 (a-b e b-c, os meios m1 e m2; c-a fica inteira), (m1, b, m2), (a, m1, m2) e (a, m2, c). A diagonal de
 * dentro (a-m2) não é de ninguém, e o ponto do meio de cada aresta é a mesma conta dos dois lados (mid, mid_rgb e a
 * média dos UV são simétricas): sem fresta.
 */
static void __attribute__((noinline)) split_edges(const SVECTOR *v0, const SVECTOR *v1, const SVECTOR *v2, const uint8_t *uv,
                                                  const CVECTOR *vc, int depth, int arestas) {
    const SVECTOR *v[3] = { v0, v1, v2 };
    int dois = arestas == 3 || arestas == 5 || arestas == 6;
    /* k: com 1 aresta, a que divide (a = v[k], b = v[k+1]); com 2, a que fica inteira (c = v[k], a = v[k+1]) */
    int k = dois ? (arestas == 6 ? 0 : arestas == 5 ? 1 : 2) : (arestas == 1 ? 0 : arestas == 2 ? 1 : 2);
    int ia = dois ? (k + 1) % 3 : k, ib = (ia + 1) % 3, ic = (ia + 2) % 3;
    const SVECTOR *a = v[ia], *b = v[ib], *cc = v[ic];
    uint8_t ua[2] = { 0, 0 }, ub[2] = { 0, 0 }, uc[2] = { 0, 0 };
    if (uv) {
        ua[0] = uv[ia * 2]; ua[1] = uv[ia * 2 + 1];
        ub[0] = uv[ib * 2]; ub[1] = uv[ib * 2 + 1];
        uc[0] = uv[ic * 2]; uc[1] = uv[ic * 2 + 1];
    }
    CVECTOR ca = { 0, 0, 0, 0 }, cb = { 0, 0, 0, 0 }, ccor = { 0, 0, 0, 0 };
    if (vc) {
        ca = vc[ia];
        cb = vc[ib];
        ccor = vc[ic];
    }
    SVECTOR m1;
    mid(a, b, &m1);
    uint8_t um1[2] = { (uint8_t)((ua[0] + ub[0]) >> 1), (uint8_t)((ua[1] + ub[1]) >> 1) };
    CVECTOR cm1;
    mid_rgb(&ca, &cb, &cm1);
    uint8_t t[6] __attribute__((aligned(4)));
    CVECTOR tc[3] __attribute__((aligned(4)));
#define PEDACO(p0, p1, p2, u0, u1, u2, c0, c1, c2)                                                                  \
    do {                                                                                                            \
        t[0] = (u0)[0]; t[1] = (u0)[1]; t[2] = (u1)[0]; t[3] = (u1)[1]; t[4] = (u2)[0]; t[5] = (u2)[1];             \
        tc[0] = (c0); tc[1] = (c1); tc[2] = (c2);                                                                   \
        push_work((p0), (p1), (p2), uv ? t : NULL, vc ? tc : NULL, depth + 1);                                      \
    } while (0)
    if (!dois) {
        /* para a pilha, ao contrário (sai primeiro o 1º) */
        PEDACO(&m1, b, cc, um1, ub, uc, cm1, cb, ccor);
        PEDACO(a, &m1, cc, ua, um1, uc, ca, cm1, ccor);
    } else {
        SVECTOR m2;
        mid(b, cc, &m2);
        uint8_t um2[2] = { (uint8_t)((ub[0] + uc[0]) >> 1), (uint8_t)((ub[1] + uc[1]) >> 1) };
        CVECTOR cm2;
        mid_rgb(&cb, &ccor, &cm2);
        PEDACO(a, &m2, cc, ua, um2, uc, ca, cm2, ccor);
        PEDACO(a, &m1, &m2, ua, um1, um2, ca, cm1, cm2);
        PEDACO(&m1, b, &m2, um1, ub, um2, cm1, cb, cm2);
    }
#undef PEDACO
}

/*
 * Degradê (Gouraud) perto de um poste: a cor de cada vértice vai para a GPU, que interpola. A neblina escurece as 3
 * cores numa instrução só da GTE (DPCT, com o IR0 do 3º vértice do RTPT, como o DPCS do liso). vc alinhado em 4.
 * Devolve o tamanho da primitiva.
 */
static uint32_t __attribute__((noinline)) emit_gouraud(DrawCtx *c, uint8_t *dst, const POLY_F3 *shape, const uint8_t *uv,
                                                       const CVECTOR *vc, long otz) {
    gte_ldrgb3(&vc[0], &vc[1], &vc[2]);
    gte_dpct();
    if (uv) {
        POLY_GT3 *t = (POLY_GT3 *)dst;
        gte_strgb3_gt3(t);
        setPolyGT3(t); /* depois do strgb3: o código da primitiva vem do CODE da GTE */
        setXY3(t, shape->x0, shape->y0, shape->x1, shape->y1, shape->x2, shape->y2);
        setUV3(t, uv[0], uv[1], uv[2], uv[3], uv[4], uv[5]);
        t->clut = c->clut;
        t->tpage = c->tpage;
        addPrim(c->ot + otz, t);
        s_tex_drawn++;
        s_gouraud_drawn++;
        return sizeof(POLY_GT3);
    }
    POLY_G3 *g = (POLY_G3 *)dst;
    gte_strgb3_g3(g);
    setPolyG3(g);
    setXY3(g, shape->x0, shape->y0, shape->x1, shape->y1, shape->x2, shape->y2);
    addPrim(c->ot + otz, g);
    s_gouraud_drawn++;
    return sizeof(POLY_G3);
}

/*
 * DT-421: o triângulo misturado (o bit ABE do TMD: vidro, água, fumaça). A primitiva ganha o bit da mistura; com
 * textura o modo vem da página (o TSB do TMD já tem o ABR); sem textura o modo vai num DR_TPAGE no mesmo índice da
 * OT, posto depois dela (na OT invertida, desenhado antes: a mesma coisa do clarão do screen_fx).
 */
static uint32_t s_semi_drawn;
static uint32_t s_semi_lost; /* P06: misturados que saíram opacos por falta de espaço para o DR_TPAGE */

/* P06 (13/11/2026): o draw_tri só segue com espaço para um POLY_GT3; o maior misturado sem textura (POLY_G3) mais o
 * DR_TPAGE cabe nele, então o DR_TPAGE nunca falta ali. O semi_mark confere de novo antes de marcar a primitiva: sem
 * espaço, ela fica opaca (e conta), nunca misturada com o modo do último tpage. */
_Static_assert(sizeof(POLY_G3) + sizeof(DR_TPAGE) <= sizeof(POLY_GT3) && sizeof(POLY_F3) + sizeof(DR_TPAGE) <= sizeof(POLY_GT3),
               "o misturado sem textura e o DR_TPAGE cabem na reserva do draw_tri");

/* P02 (14/11/2026), a escolha, para ninguém "corrigir" de volta: a diretiva pedia uma 2ª OT só para os misturados,
 * desenhada depois de toda a opaca. No PS1 isso erra: a GPU não tem Z-buffer, a ordem da OT é a única coisa que põe um
 * objeto na frente do outro, e o misturado desenhado depois de tudo apareceria na frente das paredes que estão entre ele
 * e a câmera (a fumaça atrás da parede por cima dela). Na mesma OT, na profundidade dele, o misturado é desenhado depois
 * do que está atrás (e se mistura com isso) e antes do que está na frente (que o cobre): o certo sem Z-buffer. A 2ª
 * lista só vale com Z-buffer (o PS2: lá o misturado não grava o Z, P25). */
static void semi_mark(DrawCtx *c, void *prim, long otz, int textured) {
    if (!c->semi) return;
    if (!textured && *c->offset + sizeof(DR_TPAGE) > c->pool_size) {
        s_semi_lost++;
        return;
    }
    setSemiTrans(prim, 1);
    s_semi_drawn++;
    if (textured) return;
    DR_TPAGE *tp = (DR_TPAGE *)(c->pool + *c->offset);
    setDrawTPage(tp, 0, 1, getTPage(0, c->semi_abr, 0, 0));
    addPrim(c->ot + otz, tp);
    *c->offset += sizeof(DR_TPAGE);
}

uint32_t RoomRender_SemiDrawn(void) { return s_semi_drawn; }

/* F62 (08/12/2026): o modo fantasma dos modelos com textura (o RoomRender_DrawTrisTex dos personagens): o triângulo sai
 * liso (POLY_F3) na cor dada, iluminado, somado à tela (o ABR 1: B + F) com o DR_TPAGE dele. Sem textura porque a mistura
 * de um texel só acontece com o bit STP dele, que as texturas dos personagens não têm. */
static uint8_t s_fant_liga, s_fant_rgb[3];
static uint32_t s_fant_tris;
void RoomRender_Fantasma(int ligar, uint8_t r, uint8_t g, uint8_t b) {
    s_fant_liga = ligar ? 1 : 0;
    s_fant_rgb[0] = r;
    s_fant_rgb[1] = g;
    s_fant_rgb[2] = b;
    if (ligar) s_fant_tris = 0;
}
uint32_t RoomRender_FantasmaTris(void) { return s_fant_tris; }
uint32_t RoomRender_SemiLost(void) { return s_semi_lost; }

/*
 * uv: NULL (liso) ou 6 bytes u0 v0 u1 v1 u2 v2 (texels na página de textura de c->tpage).
 * vc: NULL (uma cor, c->lit) ou a cor de cada vértice (degradê onde um poste ilumina, para a poça de luz aparecer
 * mesmo em triângulos grandes de chão).
 */
/* P01: o que o draw_tri_one pede depois de olhar o triângulo */
enum { RR_FEITO = 0, RR_DIVIDIR = 1, RR_CORTAR = 2, RR_ARESTAS = 8 /* DT-476: 8 + as arestas (bit 0 = v0-v1, 1 = v1-v2, 2 = v2-v0) */ };
/* P18: prende o valor neste ponto do código (o asm vazio "usa e muda" o registrador): a conta feita entre o RTPT e a
 * leitura da GTE fica ali, em vez de o GCC descê-la para depois da leitura (e a CPU esperar parada) */
#define RR_FIXA(x) __asm__ volatile("" : "+r"(x))

static int __attribute__((noinline)) draw_tri_one(DrawCtx *c, const SVECTOR *v0, const SVECTOR *v1, const SVECTOR *v2, const uint8_t *uv,
                                                  const CVECTOR *vc, int depth) {
    gte_ldv3(v0, v1, v2);
    gte_rtpt();
    /* P18 (14/11/2026): o que não depende da GTE vai entre o RTPT e a 1ª leitura dela (o RTPT leva 23 ciclos e a CPU
     * trava na leitura até ele acabar); o RR_FIXA prende a conta aqui (o GCC a levaria para depois da leitura) */
    uint32_t off = *c->offset;
    RR_FIXA(off);
    if (off + sizeof(POLY_GT3) > c->pool_size) return RR_FEITO; /* buffer do quadro cheio (a maior primitiva) */
    uint8_t *dst = c->pool + off;
    RR_FIXA(dst);
    /* FLAG da GTE (psx-spx): lido antes do NCLIP, que o zera */
    uint32_t flag;
    gte_stflg(&flag);
    int32_t sz[3];
    gte_stsz3c(sz);
    /* posições na tela: no liso vão direto para a primitiva; no texturizado e no degradê, para um F3 de apoio */
    POLY_F3 shape;
    POLY_F3 *poly = (!uv && !vc) ? (POLY_F3 *)dst : &shape;
    gte_stsxy3(&poly->x0, &poly->x1, &poly->x2);
    /* inteiro fora da tela, do mesmo lado: não aparece e não precisa ser dividido. A coordenada saturada ainda diz
     * de que lado o vértice está; só não vale quando a divisão estourou (vértice colado ou atrás da câmera). */
    if (!(flag & (1u << 17))) {
        if ((poly->x0 < 0 && poly->x1 < 0 && poly->x2 < 0) || (poly->y0 < 0 && poly->y1 < 0 && poly->y2 < 0) ||
            (poly->x0 >= RR_SCREEN_W && poly->x1 >= RR_SCREEN_W && poly->x2 >= RR_SCREEN_W) ||
            (poly->y0 >= RR_SCREEN_H && poly->y1 >= RR_SCREEN_H && poly->y2 >= RR_SCREEN_H)) {
            return RR_FEITO;
        }
    }
    bool bad = (flag & RR_BAD_FLAGS) != 0;
    if (!bad) {
        long opz;
        gte_nclip();
        gte_stopz(&opz);
        /* NCLIP (psx-spx): MAC0 = produto vetorial na tela (Y para baixo). Faces voltadas para a câmera, com a
         * ordem de vértices do TMD da engine (normal para fora), dão valor NEGATIVO (WorldBuilderTests). */
        if (opz >= 0) return RR_FEITO;
        bad = span3(poly->x0, poly->x1, poly->x2) > 1023 || span3(poly->y0, poly->y1, poly->y2) > 511;
    }
    if (bad) {
        /* inteiro atrás da câmera (SZ satura em 0), ou inteiro fora de um lado da vista: nada a dividir */
        if ((sz[0] == 0 && sz[1] == 0 && sz[2] == 0) || outside_view(v0, v1, v2)) {
            s_rejected++;
            return RR_FEITO;
        }
        int plano = sz_plano(v0, v1, v2);
        if (plano == 2) { /* inteiro antes do plano da câmera: não aparece */
            s_rejected++;
            return RR_FEITO;
        }
        if (plano == 1 && !(depth & RR_CORTADO)) return RR_CORTAR; /* cruza o plano da câmera: corta em vez de dividir */
        if ((depth & 15) >= RR_NEAR_SPLITS) {
            s_rejected++;
            s_lost++; /* na tela e ainda estourado (já cortado, ou grande demais sem cruzar o plano): vira um buraco */
            return RR_FEITO;
        }
        return RR_DIVIDIR;
    }
    if (uv && s_affine_err && (depth & 15) < RR_AFFINE_SPLITS) {
        /* DT-476: a divisão por aresta (edge_over): cada aresta que entorta demais ganha o ponto do meio; 1, 2 ou 3
         * arestas viram 2, 3 ou 4 pedaços. O nível máximo é o do quadro todo (s_affine_niveis, decidido no começo dele
         * pelo que o quadro anterior pediu): o orçamento que acabava no meio do quadro também fazia vizinhos diferentes */
        int arestas = edge_over(poly->x0, poly->y0, sz[0], poly->x1, poly->y1, sz[1]) |
                      edge_over(poly->x1, poly->y1, sz[1], poly->x2, poly->y2, sz[2]) << 1 |
                      edge_over(poly->x2, poly->y2, sz[2], poly->x0, poly->y0, sz[0]) << 2;
        if (arestas) {
            int pedacos = (arestas & 1) + ((arestas >> 1) & 1) + ((arestas >> 2) & 1); /* = os pedaços a mais */
            if ((depth & 15) >= RR_AFFINE_LIVRES) s_affine_pedido += (uint32_t)pedacos;
            if ((depth & 15) < s_affine_niveis && (depth & 15) < s_affine_cap) {
                s_affine_splits++;
                return RR_ARESTAS + arestas; /* (e tenta de novo em cada pedaço) */
            }
        }
    }
    long otz;
    gte_avsz3();
    gte_stotz(&otz);
    if (otz <= 0 || otz >= (long)c->ot_length) return RR_FEITO;
    if (c->floor_back && c->normal->vy <= RR_FLOOR_NY) {
        /* 3 x a altura média (para cima), no espaço da sala = mundo; sem divisão (cara no R3000A) */
        int32_t h3 = -((int32_t)v0->vy + v1->vy + v2->vy);
        if (h3 <= 3 * RR_FLOOR_MAX_H) otz = (long)c->ot_length - 1 - (h3 > 0 ? (h3 * 85) >> 10 : 0); /* chão por trás; h/4 ~ h3*85/1024 */
    }
    if (vc) {
        *c->offset += emit_gouraud(c, dst, &shape, uv, vc, otz);
        semi_mark(c, dst, otz, uv != NULL);
        c->drawn++;
        return RR_FEITO;
    }
    ctx_light(c); /* só CPU: não mexe nos registradores da GTE */
    CVECTOR fogged;
    Atmosphere_FogColor(&c->lit, &fogged); /* IR0 do 3º vértice do RTPT */
    uint32_t size;
    if (uv) {
        /* textura modulada pela luz (128 = cor da textura) e escurecida pela neblina */
        POLY_FT3 *tpoly = (POLY_FT3 *)dst;
        setPolyFT3(tpoly);
        setXY3(tpoly, shape.x0, shape.y0, shape.x1, shape.y1, shape.x2, shape.y2);
        setRGB0(tpoly, fogged.r, fogged.g, fogged.b);
        setUV3(tpoly, uv[0], uv[1], uv[2], uv[3], uv[4], uv[5]);
        tpoly->clut = c->clut;
        tpoly->tpage = c->tpage;
        addPrim(c->ot + otz, tpoly);
        s_tex_drawn++;
        size = sizeof(POLY_FT3);
    } else {
        setPolyF3(poly);
        setRGB0(poly, fogged.r, fogged.g, fogged.b);
        addPrim(c->ot + otz, poly);
        size = sizeof(POLY_F3);
    }
    *c->offset += size;
    semi_mark(c, dst, otz, uv != NULL);
    c->drawn++;
    return RR_FEITO;
}

/* P01: os pedaços de um triângulo que pediu divisão ou corte, pela pilha de trabalho do scratchpad, até ela esvaziar */
static void __attribute__((noinline)) draw_tri_pilha(DrawCtx *c, const SVECTOR *v0, const SVECTOR *v1, const SVECTOR *v2, const uint8_t *uv,
                                                     const CVECTOR *vc, int depth, int pede) {
    if (g_spad_fase != SPAD_FASE_JOGO) { /* a área é da tabela do vídeo agora (não acontece: o vídeo não desenha a sala) */
        s_rejected++;
        s_lost++;
        return;
    }
    RrWork *atual = &RR_WORK_BASE[RR_WORK_MAX]; /* o lugar do que está sendo desenhado, fora da pilha */
    s_work_topo = 0;
    for (;;) {
        if (pede == RR_CORTAR) near_clip(c, v0, v1, v2, uv, vc, depth);
        else if (pede == RR_DIVIDIR || pede == RR_ARESTAS + 7) split_tri(c, v0, v1, v2, uv, vc, depth);
        else if (pede > RR_ARESTAS) split_edges(v0, v1, v2, uv, vc, depth, pede - RR_ARESTAS);
        if (s_work_topo == 0) return;
        *atual = RR_WORK_BASE[--s_work_topo];
        v0 = &atual->v[0];
        v1 = &atual->v[1];
        v2 = &atual->v[2];
        uv = (atual->flags & 1) ? atual->uv : NULL;
        vc = (atual->flags & 2) ? atual->c : NULL;
        depth = atual->depth;
        pede = draw_tri_one(c, v0, v1, v2, uv, vc, depth);
    }
}

/* o triângulo da sala: o caminho comum é uma chamada só; o que divide ou corta vai para a pilha (P01, sem recursão) */
static inline __attribute__((always_inline)) void draw_tri(DrawCtx *c, const SVECTOR *v0, const SVECTOR *v1, const SVECTOR *v2,
                                                           const uint8_t *uv, const CVECTOR *vc, int depth) {
    int pede = draw_tri_one(c, v0, v1, v2, uv, vc, depth);
    if (pede != RR_FEITO) draw_tri_pilha(c, v0, v1, v2, uv, vc, depth, pede);
}

/* ------------------------------------------------------------------ lanterna */
static struct {
    uint8_t on, r, g, b;
    int32_t x, y, z, fx, fz, range, cos_in, cos_out;
    int32_t tan_out; /* tangente da borda externa (Q12), para o teste das esferas dos pedaços */
    int32_t bx0, bx1, by0, by1, bz0, bz1; /* caixa que envolve o cone: descarte só com comparações */
    int32_t co2, ci2, inv_cone;            /* cos² das bordas (Q12) e 1/(ci² − co²) (Q12): a conta sem raiz */
} s_flash;
static uint8_t s_flash_frame = 1;         /* marca do desenho atual (as intensidades valem só nele) */
static uint32_t s_flash_lit;
/* a sombra da lanterna (23/10): as caixas de colisão da sala que caem dentro da caixa do cone (as que podem tapar o facho
 * neste quadro, separadas uma vez por quadro) e quantos vértices elas taparam */
#define FLASH_SHADOW_BOXES 16
static const RoomCollider *s_flash_boxes[FLASH_SHADOW_BOXES];
static uint32_t s_flash_nbox, s_flash_shadowed;
static uint8_t s_flash_shadows = 1; /* o autoteste desliga para medir o custo */
static int flash_blocked(int32_t x, int32_t y, int32_t z);
static uint8_t s_flash_here = 1; /* o pedaço que está sendo desenhado pode receber a lanterna */
#ifdef PS1_SELFTEST_SALA
static uint32_t s_fe[6]; /* RoomRender_FlashEtapas */
#define FLASH_ETAPA(i) (s_fe[i]++)
void RoomRender_FlashEtapas(uint32_t out[6]) {
    for (int i = 0; i < 6; i++) out[i] = s_fe[i];
}
#else
#define FLASH_ETAPA(i) ((void)0)
#endif

void RoomRender_SetFlashlight(int on, int32_t x, int32_t y, int32_t z, int32_t fx, int32_t fz, int32_t range,
                              int32_t cos_in, int32_t cos_out, uint8_t r, uint8_t g, uint8_t b) {
    s_flash.on = (uint8_t)(on && range > 0 && cos_in > cos_out);
    s_flash.x = x;
    s_flash.y = y;
    s_flash.z = z;
    s_flash.fx = fx;
    s_flash.fz = fz;
    s_flash.range = range;
    s_flash.cos_in = cos_in;
    s_flash.cos_out = cos_out;
    s_flash.r = r;
    s_flash.g = g;
    s_flash.b = b;
    if (s_flash.on) {
        int32_t c = cos_out < 64 ? 64 : cos_out;
        int32_t sn = (int32_t)Combat_Isqrt((uint32_t)(4096 * 4096 - c * c));
        s_flash.tan_out = sn * 4096 / c;
        /* o cone vai da lanterna até a tampa (centro a "range" na frente, raio range·tan): a caixa dos dois */
        int32_t cx = x + ((fx * range) >> 12), cz = z + ((fz * range) >> 12);
        int32_t rr = (int32_t)(((int64_t)range * s_flash.tan_out) >> 12) + 256;
        if (rr > range) rr = range;
        s_flash.bx0 = (x < cx ? x : cx) - rr;
        s_flash.bx1 = (x > cx ? x : cx) + rr;
        s_flash.bz0 = (z < cz ? z : cz) - rr;
        s_flash.bz1 = (z > cz ? z : cz) + rr;
        s_flash.by0 = y - rr;
        s_flash.by1 = y + rr;
        s_flash.co2 = (cos_out * cos_out) >> 12;
        s_flash.ci2 = (cos_in * cos_in) >> 12;
        s_flash.inv_cone = s_flash.ci2 > s_flash.co2 ? 16777216 / (s_flash.ci2 - s_flash.co2) : 0;
    }
    /* as caixas que podem tapar o facho: as da sala dentro da caixa do cone (as de item já pego e as das entidades
     * escondidas não tapam, como na colisão) */
    s_flash_nbox = 0;
    s_flash_shadowed = 0;
    if (s_flash.on && s_flash_shadows && s_room && s_room->colliders) {
        uint32_t items = Interaction_Items();
        for (uint32_t i = 0; i < s_room->collider_count && s_flash_nbox < FLASH_SHADOW_BOXES; i++) {
            const RoomCollider *b = &s_room->colliders[i];
            if (b->x1 < s_flash.bx0 || b->x0 > s_flash.bx1 || b->z1 < s_flash.bz0 || b->z0 > s_flash.bz1 || b->y1 < s_flash.by0 || b->y0 > s_flash.by1) continue;
            if (b->item_id && b->item_id <= 32u && (items & (1u << (b->item_id - 1u)))) continue; /* AU9 (PS1-A09-ERR-002) */
            if (COLLIDER_ENTITY(b) && RoomState_Hidden(s_room->id, COLLIDER_ENTITY(b) - 1u)) continue;
            s_flash_boxes[s_flash_nbox++] = b;
        }
    }
    if (++s_flash_frame == 0) s_flash_frame = 1;
#ifdef PS1_SELFTEST_SALA
    for (int i = 0; i < 6; i++) s_fe[i] = 0;
#endif
}

/* A esfera (centro, raio) de um pedaço da sala pode ser tocada pela lanterna? Conservador: só diz não quando tem certeza
 * (além do alcance, atrás, ou fora do cone com a folga do raio). Uma raiz por pedaço, não por triângulo. */
static int flash_touches(const SVECTOR *c, int32_t radius) {
    /* 29/10: antes das raízes (feitas em software, duas por pedaço), a caixa do cone: a maioria dos pedaços da sala fica
     * fora dela e sai só com comparações (o terreno de fora tem mais de 100 pedaços) */
    if (c->vx + radius < s_flash.bx0 || c->vx - radius > s_flash.bx1 || c->vz + radius < s_flash.bz0 ||
        c->vz - radius > s_flash.bz1 || c->vy + radius < s_flash.by0 || c->vy - radius > s_flash.by1)
        return 0;
    int32_t dx = c->vx - s_flash.x, dy = c->vy - s_flash.y, dz = c->vz - s_flash.z;
    int32_t sx = dx >> 4, sy = dy >> 4, sz = dz >> 4;
    int32_t d = (int32_t)Combat_Isqrt((uint32_t)(sx * sx + sy * sy + sz * sz)) << 4;
    if (d - radius >= s_flash.range) return 0;
    int32_t along = (dx * s_flash.fx + dz * s_flash.fz) >> 12;
    if (along + radius <= 0) return 0;
    if (d <= radius) return 1;
    int32_t a = along > 0 ? along : 0;
    int32_t lat2 = (d >> 4) * (d >> 4) - (a >> 4) * (a >> 4); /* lateral², em 1/256 */
    int32_t lat = lat2 > 0 ? (int32_t)Combat_Isqrt((uint32_t)lat2) << 4 : 0;
    /* fora do cone: a distância lateral passa da borda do cone na altura do centro + o raio (com folga de 1/cos) */
    int32_t edge = (int32_t)(((int64_t)(a + radius) * s_flash.tan_out) >> 12) + radius + radius / 2;
    return lat <= edge;
}

uint32_t RoomRender_FlashLitTriangles(void) { return s_flash_lit; }
uint32_t RoomRender_FlashShadowed(void) { return s_flash_shadowed; }
void RoomRender_SetFlashShadows(int on) { s_flash_shadows = (uint8_t)(on != 0); }

/* a conta da sombra numa sala de mentira: a lanterna na origem olhando +Z, uma parede de 10 cm em z = 2 m (de x -1 a 1 m,
 * do chão a 1,8 m): o ponto atrás dela (z = 3 m) na sombra; o ponto ao lado (x = 2 m) não; o ponto na face da parede não
 * (a parede não tapa a si mesma); e o chão perto da lanterna (z = 1 m) não */
int RoomRender_FlashShadowMath(void) {
    static const RoomCollider wall = { -1024, 2048, 1024, 2150, -1843, 0, 0, 0 };
    static RoomDefinition fake;
    const RoomDefinition *antes = s_room;
    memset(&fake, 0, sizeof(fake));
    fake.colliders = &wall;
    fake.collider_count = 1;
    s_room = &fake;
    uint8_t sh = s_flash_shadows;
    s_flash_shadows = 1;
    RoomRender_SetFlashlight(1, 0, -1100, 0, 0, 4096, 6 * 1024, 3900, 3000, 200, 200, 180);
    int atras = flash_blocked(0, 0, 3 * 1024), lado = flash_blocked(2048, 0, 3 * 1024), face = flash_blocked(0, -900, 2048),
        perto = flash_blocked(0, 0, 1024);
    uint32_t caixas = s_flash_nbox;
    RoomRender_SetFlashlight(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
    s_flash_shadows = sh;
    s_room = antes;
    return caixas == 1 && atras && !lado && !face && !perto;
}

/* 31/10: as caixas da sombra que encostam na caixa que junta a lanterna e a esfera do pedaço da sala. O segmento da
 * lanterna até um vértice do pedaço fica dentro dela, então a caixa de fora nunca tapa: o resultado é o mesmo, e o vértice
 * testa só essas (eram as 16 em todo vértice do cone). 0xFFFF fora do desenho por pedaços. */
static uint16_t s_flash_chunk_mask = 0xFFFFu;

static uint16_t flash_chunk_boxes(const SVECTOR *c, int32_t radius) {
    radius += 4; /* o centro do pedaço sai arredondado do build (até ~2 unidades): a folga garante o mesmo resultado */
    int32_t hx0 = c->vx - radius, hx1 = c->vx + radius, hy0 = c->vy - radius, hy1 = c->vy + radius;
    int32_t hz0 = c->vz - radius, hz1 = c->vz + radius;
    if (s_flash.x < hx0) hx0 = s_flash.x;
    if (s_flash.x > hx1) hx1 = s_flash.x;
    if (s_flash.y < hy0) hy0 = s_flash.y;
    if (s_flash.y > hy1) hy1 = s_flash.y;
    if (s_flash.z < hz0) hz0 = s_flash.z;
    if (s_flash.z > hz1) hz1 = s_flash.z;
    uint16_t mask = 0;
    for (uint32_t i = 0; i < s_flash_nbox; i++) {
        const RoomCollider *b = s_flash_boxes[i];
        if (b->x1 < hx0 || b->x0 > hx1 || b->z1 < hz0 || b->z0 > hz1 || b->y1 < hy0 || b->y0 > hy1) continue;
        mask |= (uint16_t)(1u << i);
    }
    return mask;
}

/* O segmento da lanterna até o ponto (x, y, z) passa por dentro de alguma caixa separada? A caixa que tem o ponto (com a
 * folga de 12,5 cm: a parede, o móvel ou o degrau a que a superfície pertence) não conta; o fim do segmento para 1/32
 * antes do ponto. Inteiros: o t do segmento em Q12. */
static int flash_blocked(int32_t x, int32_t y, int32_t z) {
    int32_t d[3] = { x - s_flash.x, y - s_flash.y, z - s_flash.z }, p[3] = { s_flash.x, s_flash.y, s_flash.z };
    /* a caixa do segmento: a caixa que nem encosta nela não é testada (o caso de quase todas: só comparações) */
    int32_t sx0 = x < s_flash.x ? x : s_flash.x, sx1 = x < s_flash.x ? s_flash.x : x;
    int32_t sy0 = y < s_flash.y ? y : s_flash.y, sy1 = y < s_flash.y ? s_flash.y : y;
    int32_t sz0 = z < s_flash.z ? z : s_flash.z, sz1 = z < s_flash.z ? s_flash.z : z;
    for (uint32_t i = 0; i < s_flash_nbox; i++) {
        if (!((s_flash_chunk_mask >> i) & 1u)) continue; /* não encosta no volume lanterna + pedaço (flash_chunk_boxes) */
        const RoomCollider *b = s_flash_boxes[i];
        if (b->x1 < sx0 || b->x0 > sx1 || b->z1 < sz0 || b->z0 > sz1 || b->y1 < sy0 || b->y0 > sy1) continue;
        if (x >= b->x0 - 128 && x <= b->x1 + 128 && z >= b->z0 - 128 && z <= b->z1 + 128 && y >= b->y0 - 128 && y <= b->y1 + 128) continue;
        int32_t lo[3] = { b->x0, b->y0, b->z0 }, hi[3] = { b->x1, b->y1, b->z1 };
        int32_t t0 = 0, t1 = 4096 - 128;
        int hit = 1;
        for (int e = 0; e < 3 && hit; e++) {
            if (d[e] == 0) {
                if (p[e] < lo[e] || p[e] > hi[e]) hit = 0;
                continue;
            }
            /* em 32 bits (a divisão do próprio R3000; a de 64 bits é por software): |lo − p| < 2^16, vezes 4096 cabe */
            int32_t u = ((lo[e] - p[e]) << 12) / d[e], v = ((hi[e] - p[e]) << 12) / d[e];
            if (u > v) { int32_t t = u; u = v; v = t; }
            if (u > t0) t0 = u;
            if (v < t1) t1 = v;
            if (t0 > t1) hit = 0;
        }
        if (hit) return 1;
    }
    return 0;
}

/*
 * P17 (13/11/2026): cos² = along² x 4096 / d2, sem estourar. O along² << 12 em 32 bits passava de 2^31 com o along acima
 * de 724 (a lanterna com mais de ~11,3 m de alcance): no alcance de 16 m a luz sumia no fim do facho e no de 20 m (o
 * máximo do Studio) já a 70% dele. Duas divisões de 32 bits, de 6 bits do 4096 cada (aa << 6 e o resto << 6 cabem até
 * ~90 m de alcance; o Studio limita a 20 m): o mesmo número da conta em 64 bits, sem o __divdi3.
 */
static int32_t flash_cos2(int32_t aa, int32_t d2) {
    int32_t q1 = (aa << 6) / d2, r1 = (aa << 6) - q1 * d2;
    return (q1 << 6) + (r1 << 6) / d2;
}

/* A conta da World.Flashlight.Intensity do Studio, linha por linha (inteiros; os quadrados em 1/16 para não estourar). */
int32_t RoomRender_FlashIntensity(int32_t x, int32_t y, int32_t z) {
    if (!s_flash.on) return 0;
    int32_t dx = x - s_flash.x, dy = y - s_flash.y, dz = z - s_flash.z;
    int32_t sx = dx >> 4, sy = dy >> 4, sz = dz >> 4, r = s_flash.range >> 4;
    int32_t d2 = sx * sx + sy * sy + sz * sz, r2 = r * r;
    if (d2 >= r2) return 0;
    /* faixa (P17): fx e fz em Q12 (a direção normalizada para 4096, main.c) e |(dx, dz)| < alcance: a soma fica abaixo de
     * alcance x 4096 (2^27 com 30 m), longe de 2^31 */
    int32_t along = (dx * s_flash.fx + dz * s_flash.fz) >> 16; /* em 1/16 de unidade */
    if (along <= 0) return 0;
    int32_t cone;
    if (d2 > 0 && s_flash.co2 < 4096 && s_flash.ci2 > s_flash.co2 && s_flash.ci2 <= 4096) {
        /* 31/10: a mesma conta sem a divisão fora da borda do cone (~36 ciclos por vértice): com q = a2 / d2 truncado,
         * q <= co2 é a2 < (co2 + 1)·d2 e q >= ci2 é a2 >= ci2·d2 (multiplicação de 64 bits: uma instrução no R3000) */
        int64_t a2 = (int64_t)(along * along) << 12; /* P17: em 64 bits (ver o flash_cos2) */
        if (a2 < (int64_t)(s_flash.co2 + 1) * d2) return 0;
        if (a2 >= (int64_t)s_flash.ci2 * d2) cone = 4096;
        else cone = ((flash_cos2(along * along, d2) - s_flash.co2) * s_flash.inv_cone) >> 12;
    } else {
        int32_t cos2 = d2 == 0 ? 4096 : flash_cos2(along * along, d2);
        if (cos2 > 4096) cos2 = 4096;
        if (cos2 <= s_flash.co2) return 0;
        cone = cos2 >= s_flash.ci2 || s_flash.ci2 <= s_flash.co2 ? 4096 : ((cos2 - s_flash.co2) * s_flash.inv_cone) >> 12;
    }
    if (cone > 4096) cone = 4096;
    int32_t atten = (((r2 - d2) >> 4) << 12) / (r2 >> 4 > 0 ? r2 >> 4 : 1);
    return (cone * atten) >> 12;
}

static uint8_t sat8(int32_t v) { return (uint8_t)(v > 255 ? 255 : v); }

/* Intensidade da lanterna em cada vértice do modelo que vai ser desenhado (uma conta por vértice, não por triângulo: um
 * vértice é dividido por vários triângulos). Descarte só com somas e 3 multiplicações; a conta exata (a do Studio) só nos
 * que estão no cone. */
/* 29/10: 8192 (eram 4096): o terreno de fora tem 6 a 8 mil vértices e, acima do limite, a lanterna não acende a sala
 * (3 bytes por vértice: 24 KB) */
#define FLASH_MAX_VERTS 8192
static uint16_t s_flash_vi[FLASH_MAX_VERTS];
static uint8_t s_flash_vi_ok;

static uint8_t s_flash_mark[FLASH_MAX_VERTS];   /* = s_flash_frame: a intensidade deste vértice já foi feita */
static const SVECTOR *s_flash_verts;           /* vértices do modelo que está sendo desenhado */

static void flash_vertices(const TmdModel *m) {
    s_flash_vi_ok = (uint8_t)(s_flash.on && m->verts && m->vert_count <= FLASH_MAX_VERTS);
    s_flash_verts = m->verts;
    if (s_flash_vi_ok) {
        /* matriz de luz da GTE = frente e lado da lanterna; BK = −(matriz · lanterna): LLM·V + BK = (frente, lado) */
        int32_t fx = s_flash.fx, fz = s_flash.fz;
        /* DT-435 (29/10): direto nos registradores (a 1ª linha = frente, a 2ª = lado, a 3ª zero), como o gte_model_light:
         * o gte_SetLightMatrix de um MATRIX da pilha depende de o compilador gravar a matriz antes do asm */
        uint32_t l1112 = (uint16_t)(int16_t)fx;                                                       /* L11 = fx, L12 = 0 */
        uint32_t l1321 = (uint16_t)(int16_t)fz | (uint32_t)(uint16_t)(int16_t)fz << 16;               /* L13 = fz, L21 = fz */
        uint32_t l2223 = (uint32_t)(uint16_t)(int16_t)-fx << 16;                                      /* L22 = 0, L23 = -fx */
        __asm__ volatile("ctc2 %0, $8; ctc2 %1, $9; ctc2 %2, $10; ctc2 $0, $11; ctc2 $0, $12;" : : "r"(l1112), "r"(l1321), "r"(l2223));
        gte_ldbkdir(-((fx * s_flash.x + fz * s_flash.z) >> 12), -((fz * s_flash.x - fx * s_flash.z) >> 12), 0);
        if (++s_flash_frame == 0) s_flash_frame = 1; /* outro modelo: as marcas antigas não valem */
        if (s_flash_frame == 1) memset(s_flash_mark, 0, sizeof(s_flash_mark));
    }
}

/* intensidade de um vértice, feita uma vez por desenho (o vértice é de vários triângulos) */
static uint16_t flash_vertex(uint32_t i) {
    if (s_flash_mark[i] == s_flash_frame) return s_flash_vi[i];
    s_flash_mark[i] = s_flash_frame;
    FLASH_ETAPA(2);
    const SVECTOR *v = &s_flash_verts[i];
    uint16_t out = 0;
    if (v->vx >= s_flash.bx0 && v->vx <= s_flash.bx1 && v->vz >= s_flash.bz0 && v->vz <= s_flash.bz1 &&
        v->vy >= s_flash.by0 && v->vy <= s_flash.by1) {
        /* cone em caixa: a frente e o lado do vértice vêm da GTE (LLM·V + BK, programada em flash_vertices; o MVMVA
         * só escreve MAC/IR 1-3, e o desenho depois usa SXY, SZ e IR0, que ficam intactos) */
        FLASH_ETAPA(3);
        int32_t dy = v->vy - s_flash.y;
        int32_t r[3];
        gte_ldv0(v);
        gte_llv0bk();
        gte_stlvnl(r);
        int32_t along = r[0];
        /* 31/10 (DT-443): além do alcance (com 64 de folga: a frente da GTE erra 1 ou 2 unidades e a conta exata trunca
         * em 1/16) a conta exata dá 0; e o eixo do facho é deitado, então a distância até ele é a raiz de lado² + altura²:
         * o círculo (com a mesma folga de 256) tira os cantos do quadrado, que ficam fora do cone */
        if (along > 0 && along < s_flash.range + 64) {
            int32_t lat = r[1], edge = ((along * s_flash.tan_out) >> 12) + 256;
            if (lat < 0) lat = -lat;
            if (dy < 0) dy = -dy;
            if (lat <= edge && dy <= edge && lat * lat + dy * dy <= edge * edge) {
                FLASH_ETAPA(4);
                out = (uint16_t)RoomRender_FlashIntensity(v->vx, v->vy, v->vz);
                /* a sombra da lanterna (23/10): uma parede ou um móvel no caminho tapa o facho */
                if (out && s_flash_nbox && flash_blocked(v->vx, v->vy, v->vz)) {
                    out = 0;
                    s_flash_shadowed++;
                }
            }
        }
    }
    s_flash_vi[i] = out;
    return out;
}

/* 31/10 (DT-443): os 3 vértices do mesmo lado de fora da caixa do cone (em X ou em Z): nenhum acende, então o
 * flash_light_idx daria 0. No laço, sem a chamada: no quintal do Hollow quase todo pedaço visível encosta no cone (o chão
 * vem em pedaços de ~3 m) e a chamada em cada triângulo tirava o laço da cache de instruções. */
static inline int flash_tri_fora(const SVECTOR *a, const SVECTOR *b, const SVECTOR *c) {
    int32_t x0 = s_flash.bx0, x1 = s_flash.bx1;
    if ((a->vx < x0 && b->vx < x0 && c->vx < x0) || (a->vx > x1 && b->vx > x1 && c->vx > x1)) return 1;
    int32_t z0 = s_flash.bz0, z1 = s_flash.bz1;
    return (a->vz < z0 && b->vz < z0 && c->vz < z0) || (a->vz > z1 && b->vz > z1 && c->vz > z1);
}

/* 31/10 (DT-443): a prova dos descartes ligeiros. Com a lanterna do jogo (alcance e cone dados) na altura da mão, em 4
 * direções, pontos sorteados na caixa do cone passam pelo caminho de verdade do vértice (flash_vertex, a frente e o lado
 * pela GTE, sem a sombra) e têm de dar o mesmo número que a conta exata (a do Studio). Devolve os pontos que diferiram;
 * em *pontos e *acesos, quantos foram testados e quantos acenderam. */
int RoomRender_FlashCoarseSelfTest(int32_t range, int32_t cos_in, int32_t cos_out, uint32_t *pontos, uint32_t *acesos) {
    static const int16_t dirs[4][2] = { { 0, 4096 }, { 2896, 2896 }, { 4096, 0 }, { -2896, 2896 } };
    static SVECTOR lote[256];
    static TmdModel falso;
    uint8_t sh = s_flash_shadows;
    s_flash_shadows = 0;
    uint32_t seed = 12345u, n = 0, lit = 0;
    int bad = 0;
    for (int d = 0; d < 4; d++) {
        RoomRender_SetFlashlight(1, 0, -1280, 0, dirs[d][0], dirs[d][1], range, cos_in, cos_out, 255, 255, 255);
        int32_t wx = s_flash.bx1 - s_flash.bx0 + 1, wy = s_flash.by1 - s_flash.by0 + 1, wz = s_flash.bz1 - s_flash.bz0 + 1;
        for (int k = 0; k < 80; k++) {
            for (int i = 0; i < 256; i++) {
                seed = seed * 1103515245u + 12345u;
                lote[i].vx = (int16_t)(s_flash.bx0 + (int32_t)((seed >> 8) % (uint32_t)wx));
                seed = seed * 1103515245u + 12345u;
                lote[i].vy = (int16_t)(s_flash.by0 + (int32_t)((seed >> 8) % (uint32_t)wy));
                seed = seed * 1103515245u + 12345u;
                lote[i].vz = (int16_t)(s_flash.bz0 + (int32_t)((seed >> 8) % (uint32_t)wz));
            }
            falso.verts = lote;
            falso.vert_count = 256;
            flash_vertices(&falso);
            for (uint32_t i = 0; i < 256; i++) {
                int32_t got = flash_vertex(i), want = RoomRender_FlashIntensity(lote[i].vx, lote[i].vy, lote[i].vz);
                if (got != want) bad++;
                if (want > 0) lit++;
                n++;
            }
        }
    }
    s_flash_shadows = sh;
    RoomRender_SetFlashlight(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
    s_flash_vi_ok = 0;
    *pontos = n;
    *acesos = lit;
    return bad;
}

/* fora da linha (noinline, chamada só nos triângulos que a lanterna toca): o laço rápido do cenário tem de caber na
 * cache de instruções de 4 KB do R3000 */
static int __attribute__((noinline)) flash_light_idx(uint32_t a, uint32_t b, uint32_t c, const CVECTOR *k3, CVECTOR *out) {
    FLASH_ETAPA(1);
    /* 31/10 (DT-443): a caixa do cone lida uma vez por triângulo (sem cache de dados, cada campo de s_flash é uma ida à
     * RAM): o vértice fora dela dá 0, como no flash_vertex, sem a chamada, a marca e as 6 comparações relidas */
    const int32_t bx0 = s_flash.bx0, bx1 = s_flash.bx1, by0 = s_flash.by0, by1 = s_flash.by1, bz0 = s_flash.bz0, bz1 = s_flash.bz1;
    const SVECTOR *vs = s_flash_verts;
    const uint32_t idx[3] = { a, b, c };
    int32_t in[3];
    for (int i = 0; i < 3; i++) {
        const SVECTOR *v = &vs[idx[i]];
        int32_t x = v->vx, y = v->vy, z = v->vz;
        in[i] = (x < bx0 || x > bx1 || z < bz0 || z > bz1 || y < by0 || y > by1) ? 0 : flash_vertex(idx[i]);
    }
    if (!(in[0] | in[1] | in[2])) return 0;
    FLASH_ETAPA(5);
    for (int i = 0; i < 3; i++) {
        out[i].r = sat8(k3[i].r + ((s_flash.r * in[i]) >> 12));
        out[i].g = sat8(k3[i].g + ((s_flash.g * in[i]) >> 12));
        out[i].b = sat8(k3[i].b + ((s_flash.b * in[i]) >> 12));
        out[i].cd = k3[i].cd;
    }
    s_flash_lit++;
    return 1;
}


static uint8_t s_entity_flash = 1;
static uint8_t s_entity_flash_active;
static const MATRIX *s_entity_flash_world;
static uint32_t s_entity_flash_tris;

void RoomRender_SetEntityFlash(int on) { s_entity_flash = (uint8_t)(on != 0); }
uint32_t RoomRender_EntityFlashTriangles(void) { return s_entity_flash_tris; }

static int entity_in_flash_box(const TmdModel *m, const MATRIX *world) {
    if (!s_flash.on || !m || !world) return 0;
    int32_t cx = ((world->m[0][0] * m->center.vx + world->m[0][1] * m->center.vy + world->m[0][2] * m->center.vz) >> 12) + world->t[0];
    int32_t cy = ((world->m[1][0] * m->center.vx + world->m[1][1] * m->center.vy + world->m[1][2] * m->center.vz) >> 12) + world->t[1];
    int32_t cz = ((world->m[2][0] * m->center.vx + world->m[2][1] * m->center.vy + world->m[2][2] * m->center.vz) >> 12) + world->t[2];
    int32_t r = m->radius > 0 ? m->radius * 2 : 1024;
    if (cx + r < s_flash.bx0 || cx - r > s_flash.bx1) return 0;
    if (cy + r < s_flash.by0 || cy - r > s_flash.by1) return 0;
    if (cz + r < s_flash.bz0 || cz - r > s_flash.bz1) return 0;
    int32_t dx = cx - s_flash.x, dz = cz - s_flash.z;
    int32_t fwd = (dx * s_flash.fx + dz * s_flash.fz) >> 12;
    if (fwd + r < 0 || fwd - r > s_flash.range) return 0;
    return 1;
}

static int32_t entity_vertex_flash(const MATRIX *w, const SVECTOR *v) {
    int32_t wx = ((w->m[0][0] * v->vx + w->m[0][1] * v->vy + w->m[0][2] * v->vz) >> 12) + w->t[0];
    int32_t wy = ((w->m[1][0] * v->vx + w->m[1][1] * v->vy + w->m[1][2] * v->vz) >> 12) + w->t[1];
    int32_t wz = ((w->m[2][0] * v->vx + w->m[2][1] * v->vy + w->m[2][2] * v->vz) >> 12) + w->t[2];
    if (wx < s_flash.bx0 || wx > s_flash.bx1 || wz < s_flash.bz0 || wz > s_flash.bz1 || wy < s_flash.by0 || wy > s_flash.by1)
        return 0;
    return RoomRender_FlashIntensity(wx, wy, wz);
}

static void draw_prims(DrawCtx *c, const TmdModel *m, const uint8_t *p, uint32_t count, uint32_t first, uint32_t *offset,
                       uint32_t pool_size);

static uint32_t draw_model(const TmdModel *m, const MATRIX *world, const MATRIX *view, uint32_t *ot, uint32_t ot_length,
                           uint8_t *pool, uint32_t *offset, uint32_t pool_size) {
    MATRIX mv;
    CompMatrix((MATRIX *)view, (MATRIX *)world, &mv); /* vista · mundo */
    Screen_SetGteMatrix(&mv);
    DrawCtx c;
    memset(&c, 0, sizeof(c));
    c.ot = ot;
    c.ot_length = ot_length;
    c.pool = pool;
    c.offset = offset;
    c.pool_size = pool_size;
    light_local(world, c.light);
    ctx_room_light(&c);
    ctx_model_points(&c, world);
    s_entity_flash_world = world;
    s_entity_flash_active = (uint8_t)(s_entity_flash && entity_in_flash_box(m, world));
    draw_prims(&c, m, m->prims, m->prim_count, 0, offset, pool_size);
    s_entity_flash_active = 0;
    s_entity_flash_world = NULL;
    return c.drawn;
}

/*
 * O reflexo de metal (item 60e), como os carros do Gran Turismo: a UV de cada canto na textura de reflexo sai da normal
 * suave do canto (o bloco SMN1 do TMD) girada para a vista: a normal para a direita lê a direita da textura, para cima
 * o alto (o céu), de frente o meio. A textura é desenhada outra vez sobre o objeto, somada (a mistura B + F da GPU,
 * ABR 1), na força da entidade. Custa os triângulos do objeto mais uma vez; só as entidades marcadas.
 */
static uint32_t s_reflexo_drawn;

uint32_t RoomRender_ReflexoDrawn(void) { return s_reflexo_drawn; }

/* a UV (0..63 na textura) da normal n (Q12, espaço do modelo) pela matriz mv (rotação e escala do modelo na vista) */
static void reflexo_uv(const MATRIX *mv, const SVECTOR *n, uint8_t *u, uint8_t *v) {
    int32_t x = ((int32_t)mv->m[0][0] * n->vx + (int32_t)mv->m[0][1] * n->vy + (int32_t)mv->m[0][2] * n->vz) >> 12;
    int32_t y = ((int32_t)mv->m[1][0] * n->vx + (int32_t)mv->m[1][1] * n->vy + (int32_t)mv->m[1][2] * n->vz) >> 12;
    int32_t z = ((int32_t)mv->m[2][0] * n->vx + (int32_t)mv->m[2][1] * n->vy + (int32_t)mv->m[2][2] * n->vz) >> 12;
    int32_t len = (int32_t)Combat_Isqrt((uint32_t)(x * x + y * y + z * z));
    if (len <= 0) len = 1;
    *u = (uint8_t)(32 + x * 31 / len);
    *v = (uint8_t)(32 + y * 31 / len);
}

static uint32_t draw_reflexo(const RoomDefinition *room, const TmdModel *m, const MATRIX *world, const MATRIX *view, uint8_t strength,
                             uint32_t *ot, uint32_t ot_length, uint8_t *pool, uint32_t *offset, uint32_t pool_size) {
    if (!room || !room->refl_on || !m->smooth || !strength) return 0;
    MATRIX mv;
    CompMatrix((MATRIX *)view, (MATRIX *)world, &mv);
    Screen_SetGteMatrix(&mv);
    const uint16_t tpage = (uint16_t)((room->refl_tpage & ~0x60u) | 0x20u); /* ABR 1: B + F (somar) */
    const uint8_t c = (uint8_t)(strength >> 1); /* 255 -> 127 (128 = a textura como está) */
    const long ot_len = (long)ot_length;
    uint32_t drawn = 0;
    const uint8_t *p = m->prims;
    for (uint32_t i = 0; i < m->prim_count; i++) {
        const uint32_t ilen = p[1], code = p[3] & 0xFC;
        const uint8_t *q = p;
        p += 4 + ilen * 4;
        const SVECTOR *v0, *v1, *v2;
        if (code == 0x24 && ilen == 5) {
            v0 = &m->verts[rd16(q + 18)];
            v1 = &m->verts[rd16(q + 20)];
            v2 = &m->verts[rd16(q + 22)];
        } else if (code == 0x20 && ilen == 3) {
            v0 = &m->verts[rd16(q + 10)];
            v1 = &m->verts[rd16(q + 12)];
            v2 = &m->verts[rd16(q + 14)];
        } else {
            continue;
        }
        gte_ldv3(v0, v1, v2);
        gte_rtpt();
        uint32_t off = *offset; /* P18: entre o RTPT e a leitura da GTE */
        RR_FIXA(off);
        if (off + sizeof(POLY_FT3) > pool_size) break;
        uint32_t flag;
        gte_stflg(&flag);
        if (flag & RR_BAD_FLAGS) continue;
        long opz;
        gte_nclip();
        POLY_FT3 *t = (POLY_FT3 *)(pool + off); /* overlap GTE/CPU: prepara ponteiro enquanto NCLIP roda (8 ciclos) */
        RR_FIXA(t);
        gte_stopz(&opz);
        if (opz >= 0) continue;
        gte_stsxy3(&t->x0, &t->x1, &t->x2);
        if ((t->x0 < 0 && t->x1 < 0 && t->x2 < 0) || (t->y0 < 0 && t->y1 < 0 && t->y2 < 0) ||
            (t->x0 >= RR_SCREEN_W && t->x1 >= RR_SCREEN_W && t->x2 >= RR_SCREEN_W) ||
            (t->y0 >= RR_SCREEN_H && t->y1 >= RR_SCREEN_H && t->y2 >= RR_SCREEN_H))
            continue;
        if (span3(t->x0, t->x1, t->x2) > 1023 || span3(t->y0, t->y1, t->y2) > 511) continue;
        long otz;
        gte_avsz3();
        gte_stotz(&otz);
        if (otz <= 1 || otz >= ot_len) continue;
        uint8_t uv[6];
        for (int j = 0; j < 3; j++) {
            SVECTOR n;
            smooth_normal(m->smooth, i, j, &n);
            reflexo_uv(&mv, &n, &uv[j * 2], &uv[j * 2 + 1]);
        }
        setPolyFT3(t);
        setSemiTrans(t, 1);
        setRGB0(t, c, c, c);
        setUV3(t, (uint8_t)(room->refl_u + uv[0]), (uint8_t)(room->refl_v + uv[1]), (uint8_t)(room->refl_u + uv[2]),
               (uint8_t)(room->refl_v + uv[3]), (uint8_t)(room->refl_u + uv[4]), (uint8_t)(room->refl_v + uv[5]));
        t->clut = room->refl_clut;
        t->tpage = tpage;
        addPrim(ot + otz - 1, t); /* um passo mais perto: sai depois do triângulo do objeto, por cima dele */
        *offset = off + sizeof(POLY_FT3);
        drawn++;
    }
    s_reflexo_drawn += drawn;
    return drawn;
}

/* uma peça do cenário (a sala inteira ou uma célula): coordenadas já no mundo, chão por trás, luz pronta */
static uint32_t draw_piece(const RoomPiece *pc, const MATRIX *view, uint32_t *ot, uint32_t ot_length, uint8_t *pool,
                           uint32_t *offset, uint32_t pool_size) {
    const TmdModel *m = &pc->model;
    flash_vertices(m); /* a lanterna nesta peça: as intensidades dos vértices são feitas quando um triângulo precisa */
    Screen_SetGteMatrix(view);
    DrawCtx c;
    memset(&c, 0, sizeof(c));
    c.ot = ot;
    c.ot_length = ot_length;
    c.pool = pool;
    c.offset = offset;
    c.pool_size = pool_size;
    c.floor_back = 1; /* só o cenário da sala (as entidades e personagens ordenam pela média) */
    light_local(NULL, c.light);
    ctx_room_light(&c);
    uint8_t scenery_points = s_points_enabled ? s_all_points : 0;
    c.lit_cache = s_points_enabled ? pc->lit : NULL;
    if (s_culling && pc->chunks_ok && pc->chunk_first + pc->chunk_count <= ROOM_MAX_CHUNKS) {
        /* cenário em pedaços: o que está fora da câmera (ou além da neblina) nem passa pela GTE. Primeiro todos os
         * testes, depois todos os desenhos: intercalar os dois tirava o código de desenho da cache de instruções (4 KB
         * no R3000A) a cada pedaço. */
        static uint8_t s_vis[ROOM_MAX_CHUNKS];
        uint32_t f = pc->chunk_first, n = pc->chunk_count;
        for (uint32_t k = f; k < f + n; k++) {
            const RoomChunk *ch = &s_room->chunks[k];
            uint8_t v = (uint8_t)RoomRender_SphereVisible(view, ch->center.vx, ch->center.vy, ch->center.vz, ch->radius);
            s_vis[k] = v;
            if (!v) s_culled_chunks++;
        }
        for (uint32_t k = f; k < f + n; k++) {
            if (!s_vis[k]) continue;
            const RoomChunk *ch = &s_room->chunks[k];
            c.point_mask = (uint8_t)(s_chunk_points[k] & scenery_points);
            s_flash_here = (uint8_t)(s_flash_vi_ok && flash_touches(&ch->center, ch->radius));
            if (s_flash_here) FLASH_ETAPA(0);
            if (s_flash_here && s_flash_nbox) s_flash_chunk_mask = flash_chunk_boxes(&ch->center, ch->radius);
            draw_prims(&c, m, m->prims + ch->prim_offset, ch->prim_count, s_chunk_first[k], offset, pool_size);
        }
        s_flash_here = 1;
        s_flash_chunk_mask = 0xFFFFu;
        return c.drawn;
    }
    c.point_mask = scenery_points;
    draw_prims(&c, m, m->prims, m->prim_count, 0, offset, pool_size);
    return c.drawn;
}

/*
 * Laço rápido do cenário da sala com a luz pronta (o caso de quase todo triângulo do jogo). Medido no emulador
 * (PERFTEST): o caminho geral gastava ~3x o trabalho da GTE em idas à memória (o R3000A não tem cache de dados; cada
 * campo do contexto e cada parâmetro é uma leitura da RAM). Aqui o triângulo comum passa inteiro dentro do laço, com
 * tudo em registradores: projeta (RTPT), descarta os de costas (NCLIP), fora da tela, profundidade (AVSZ3), chão por
 * trás, e a cor pronta escurecida pela neblina na própria GTE (DPCS grava direto na primitiva). Só o raro (colado na
 * câmera, grande demais para a GPU, ou com degradê perto de um poste) vai para o draw_tri, que faz a mesma conta.
 * O resultado na tela é o mesmo do caminho geral (a esteira compara as imagens).
 */
/*
 * Textura até (item 58, 1a): além da profundidade da sala (tex_far), o triângulo com textura sai liso (F3) na cor média
 * da textura vezes a luz pronta (128 = a cor da textura). A cor média vem da paleta do triângulo (a última achada fica
 * guardada: os triângulos de uma textura costumam vir juntos no TMD).
 */
static long s_tex_far_otz;         /* tex_far em índice da OT (AVSZ3 com o ZSF3 do InitGeom: média do Z / 4); 0 = desligado */
static int32_t s_tex_far_override = -1; /* o autoteste troca a distância da sala (-1 = a da sala) */
static uint32_t s_tex_far_flat;    /* triângulos com textura desenhados lisos no último desenho */
static uint16_t s_mean_clut = 0xFFFF;
static CVECTOR s_mean_col;

static void tex_far_setup(const RoomDefinition *room) {
    int32_t far = s_tex_far_override >= 0 ? s_tex_far_override : (room ? room->tex_far : 0);
    s_tex_far_otz = far > 0 && room && room->tex_mean_count > 0 ? far >> 2 : 0;
    s_mean_clut = 0xFFFF;
}

void RoomRender_SetTexFar(int32_t units) {
    s_tex_far_override = units;
    tex_far_setup(s_room);
}

uint32_t RoomRender_TexFarFlat(void) { return s_tex_far_flat; }

/* a cor média da paleta clut (0 = não achou: fica com textura) */
static int tex_mean(uint16_t clut, CVECTOR *out) {
    if (clut != s_mean_clut) {
        const RoomDefinition *r = s_room;
        uint32_t i = 0;
        while (i < r->tex_mean_count && r->tex_means[i].clut != clut) i++;
        if (i == r->tex_mean_count) return 0;
        s_mean_clut = clut;
        s_mean_col.r = r->tex_means[i].r;
        s_mean_col.g = r->tex_means[i].g;
        s_mean_col.b = r->tex_means[i].b;
    }
    *out = s_mean_col;
    return 1;
}

static inline uint8_t mod128(uint8_t c, uint8_t k) {
    uint32_t v = ((uint32_t)c * k) >> 7;
    return (uint8_t)(v > 255u ? 255u : v);
}

/* DT-421: a face misturada do cenário com a luz pronta, pelo caminho geral (fora do laço rápido: lá cabe na cache) */
static void __attribute__((noinline)) draw_semi_lit(DrawCtx *c, const uint8_t *p, const CVECTOR *k3, const SVECTOR *normals,
                                                    const SVECTOR *v0, const SVECTOR *v1, const SVECTOR *v2, int textured) {
    const uint16_t *h = (const uint16_t *)p;
    int smooth = *(const uint32_t *)&k3[0] != *(const uint32_t *)&k3[1] || *(const uint32_t *)&k3[0] != *(const uint32_t *)&k3[2];
    c->lit = k3[0];
    c->lit_ready = 1;
    c->tv[0] = v0;
    c->tv[1] = v1;
    c->tv[2] = v2;
    c->semi = 1;
    c->semi_abr = (uint8_t)((p[2] >> 4) & 3);
    if (textured) {
        uint8_t uv[6] = { p[4], p[5], p[8], p[9], p[12], p[13] };
        c->clut = h[3];
        c->tpage = h[5];
        c->normal = &normals[h[8]];
        c->rgb = s_gray128;
        draw_tri(c, v0, v1, v2, uv, smooth ? k3 : NULL, 0);
    } else {
        c->normal = &normals[h[4]];
        c->rgb = p + 4;
        draw_tri(c, v0, v1, v2, NULL, smooth ? k3 : NULL, 0);
    }
    c->semi = 0;
}

static void draw_prims_fast(DrawCtx *cp, const TmdModel *m, const uint8_t *p, uint32_t count, uint32_t first) {
    uint32_t *ot = cp->ot;
    const long ot_len = (long)cp->ot_length;
    uint8_t *pool = cp->pool;
    uint32_t *offset = cp->offset;
    const uint32_t pool_size = cp->pool_size;
    const SVECTOR *verts = m->verts;
    const SVECTOR *normals = m->normals;
    const CVECTOR *k3 = &cp->lit_cache[first * 3];
    const int floor_back = cp->floor_back;
    uint32_t drawn = 0, tex = 0;
    for (uint32_t i = 0; i < count; i++, k3 += 3) {
        const uint16_t *h = (const uint16_t *)p; /* primitiva do TMD alinhada em 4: meias palavras diretas */
        const uint32_t ilen = p[1], code = p[3] & 0xFC;
        const uint32_t step = 4 + ilen * 4;
        const int textured = code == 0x24 && ilen == 5;
        if (!textured && !(code == 0x20 && ilen == 3)) {
            p += step;
            continue;
        }
        uint32_t off = *offset;
        if (off + sizeof(POLY_GT3) > pool_size) break; /* buffer do quadro cheio: o resto fica para trás */
        const SVECTOR *v0, *v1, *v2;
        if (textured) {
            v0 = &verts[h[9]];
            v1 = &verts[h[10]];
            v2 = &verts[h[11]];
        } else {
            v0 = &verts[h[5]];
            v1 = &verts[h[6]];
            v2 = &verts[h[7]];
        }
        if (p[3] & 2) { /* DT-421: misturada */
            draw_semi_lit(cp, p, k3, normals, v0, v1, v2, textured);
            p += step;
            continue;
        }
        gte_ldv3(v0, v1, v2);
        gte_rtpt();
        int smooth = *(const uint32_t *)&k3[0] != *(const uint32_t *)&k3[1] ||
                     *(const uint32_t *)&k3[0] != *(const uint32_t *)&k3[2];
        RR_FIXA(smooth); /* P18: entre o RTPT e a leitura da GTE */
        uint32_t flag;
        gte_stflg(&flag);
        const CVECTOR *kc = k3; /* as cores deste triângulo: as prontas, ou com a lanterna somada */
        CVECTOR kk[3];
        if (!(flag & RR_BAD_FLAGS)) {
            long opz;
            gte_nclip();
            gte_stopz(&opz);
            if (opz >= 0) {
                p += step;
                continue;
            }
            {
                /* 12/11/2026 (LANT2, o Hollow): inteiro fora da tela, do mesmo lado, sai aqui, antes da luz da lanterna (antes
                 * pagava a luz e só saía depois). Os SXY do RTPT ainda estão na GTE (o NCLIP só os lê) */
                int32_t s0, s1, s2;
                __asm__ volatile("mfc2 %0, $12; mfc2 %1, $13; mfc2 %2, $14; nop" : "=r"(s0), "=r"(s1), "=r"(s2));
                const int32_t a0 = (int16_t)s0, a1 = (int16_t)s1, a2 = (int16_t)s2, b0 = s0 >> 16, b1 = s1 >> 16, b2 = s2 >> 16;
                if ((a0 < 0 && a1 < 0 && a2 < 0) || (b0 < 0 && b1 < 0 && b2 < 0) ||
                    (a0 >= RR_SCREEN_W && a1 >= RR_SCREEN_W && a2 >= RR_SCREEN_W) ||
                    (b0 >= RR_SCREEN_H && b1 >= RR_SCREEN_H && b2 >= RR_SCREEN_H)) {
                    p += step;
                    continue;
                }
            }
            if (s_flash_vi_ok && s_flash_here && !flash_tri_fora(v0, v1, v2) &&
                (textured ? flash_light_idx(h[9], h[10], h[11], k3, kk) : flash_light_idx(h[5], h[6], h[7], k3, kk))) {
                kc = kk;
                smooth = 1; /* a lanterna faz degradê: G3/GT3 (o RTPT ainda está na GTE: só leitura de memória no meio) */
            }
            /* posições direto na primitiva do tipo certo (F3: x0 em +8, +12, +16; FT3 e G3: +8, +16, +24;
             * GT3: +8, +20, +32). Degradê (cores diferentes nos vértices, perto de um poste): G3 ou GT3. */
            uint8_t *dst = pool + off;
            POLY_F3 *f = (POLY_F3 *)dst;
            POLY_FT3 *t = (POLY_FT3 *)dst;
            POLY_G3 *g = (POLY_G3 *)dst;
            POLY_GT3 *gt = (POLY_GT3 *)dst;
            int16_t x0, y0, x1, y1, x2, y2;
            if (smooth && textured) {
                gte_stsxy3(&gt->x0, &gt->x1, &gt->x2);
                x0 = gt->x0; y0 = gt->y0; x1 = gt->x1; y1 = gt->y1; x2 = gt->x2; y2 = gt->y2;
            } else if (textured || smooth) {
                gte_stsxy3(&t->x0, &t->x1, &t->x2); /* FT3 e G3 têm as posições nos mesmos lugares */
                x0 = t->x0; y0 = t->y0; x1 = t->x1; y1 = t->y1; x2 = t->x2; y2 = t->y2;
            } else {
                gte_stsxy3(&f->x0, &f->x1, &f->x2);
                x0 = f->x0; y0 = f->y0; x1 = f->x1; y1 = f->y1; x2 = f->x2; y2 = f->y2;
            }
            if ((x0 < 0 && x1 < 0 && x2 < 0) || (y0 < 0 && y1 < 0 && y2 < 0) ||
                (x0 >= RR_SCREEN_W && x1 >= RR_SCREEN_W && x2 >= RR_SCREEN_W) ||
                (y0 >= RR_SCREEN_H && y1 >= RR_SCREEN_H && y2 >= RR_SCREEN_H)) {
                p += step;
                continue;
            }
            if (span3(x0, x1, x2) <= 1023 && span3(y0, y1, y2) <= 511) {
                if (textured && s_affine_err) {
                    int32_t sz[3];
                    gte_stsz3c(sz);
                    /* textura entortaria: divide. DT-476: pela mesma conta das arestas do caminho geral (se fosse pela do
                     * triângulo, este podia ir inteiro enquanto o vizinho divide a aresta comum: a fresta) */
                    if (edge_over(x0, y0, sz[0], x1, y1, sz[1]) || edge_over(x1, y1, sz[1], x2, y2, sz[2]) ||
                        edge_over(x2, y2, sz[2], x0, y0, sz[0]))
                        goto general;
                }
                long otz;
                gte_avsz3();
                gte_stotz(&otz);
                if (otz <= 0 || otz >= ot_len) {
                    p += step;
                    continue;
                }
                if (floor_back && normals[textured ? h[8] : h[4]].vy <= RR_FLOOR_NY) {
                    int32_t h3 = -((int32_t)v0->vy + v1->vy + v2->vy);
                    if (h3 <= 3 * RR_FLOOR_MAX_H) otz = ot_len - 1 - (h3 > 0 ? (h3 * 85) >> 10 : 0);
                }
                if (smooth) {
                    /* degradê: as 3 cores prontas escurecidas pela neblina numa instrução (DPCT, IR0 do 3º vértice) */
                    gte_ldrgb3(&kc[0], &kc[1], &kc[2]);
                    gte_dpct();
                    if (textured) {
                        gte_strgb3_gt3(gt);
                        setPolyGT3(gt);
                        setUV3(gt, p[4], p[5], p[8], p[9], p[12], p[13]);
                        gt->clut = h[3];
                        gt->tpage = h[5];
                        addPrim(ot + otz, gt);
                        *offset = off + sizeof(POLY_GT3);
                        tex++;
                    } else {
                        gte_strgb3_g3(g);
                        setPolyG3(g);
                        addPrim(ot + otz, g);
                        *offset = off + sizeof(POLY_G3);
                    }
                    s_gouraud_drawn++;
                    drawn++;
                    p += step;
                    continue;
                }
                CVECTOR mean;
                if (textured && s_tex_far_otz && otz >= s_tex_far_otz && tex_mean(h[3], &mean)) {
                    /* longe: liso na cor média da textura vezes a luz, escurecido pela neblina (item 58, 1a) */
                    CVECTOR lit = { mod128(mean.r, kc[0].r), mod128(mean.g, kc[0].g), mod128(mean.b, kc[0].b), 0 };
                    gte_ldrgb(&lit);
                    gte_dpcs();
                    gte_strgb(&f->r0);
                    setPolyF3(f);
                    setXY3(f, x0, y0, x1, y1, x2, y2);
                    addPrim(ot + otz, f);
                    *offset = off + sizeof(POLY_F3);
                    s_tex_far_flat++;
                    drawn++;
                    p += step;
                    continue;
                }
                /* cor pronta escurecida pela neblina (IR0 do 3º vértice do RTPT), gravada pela GTE na primitiva; o
                 * código da primitiva vem depois (o strgb grava o byte de código junto) */
                gte_ldrgb(&kc[0]);
                gte_dpcs();
                if (textured) {
                    gte_strgb(&t->r0);
                    setPolyFT3(t);
                    setUV3(t, p[4], p[5], p[8], p[9], p[12], p[13]);
                    t->clut = h[3];
                    t->tpage = h[5];
                    addPrim(ot + otz, t);
                    *offset = off + sizeof(POLY_FT3);
                    tex++;
                } else {
                    gte_strgb(&f->r0);
                    setPolyF3(f);
                    addPrim(ot + otz, f);
                    *offset = off + sizeof(POLY_F3);
                }
                drawn++;
                p += step;
                continue;
            }
        }
        /* raro: o caminho geral (divide o que está colado na câmera, é grande demais para a GPU ou entortaria a textura) */
    general:;
        DrawCtx *c = cp;
        c->lit = k3[0];
        c->lit_ready = 1;
        c->tv[0] = v0;
        c->tv[1] = v1;
        c->tv[2] = v2;

        if (textured) {
            uint8_t uv[6] = { p[4], p[5], p[8], p[9], p[12], p[13] };
            c->clut = h[3];
            c->tpage = h[5];
            c->normal = &normals[h[8]];
            c->rgb = s_gray128;
            draw_tri(c, v0, v1, v2, uv, smooth ? k3 : NULL, 0);
        } else {
            c->normal = &normals[h[4]];
            c->rgb = p + 4;
            draw_tri(c, v0, v1, v2, NULL, smooth ? k3 : NULL, 0);
        }

        p += step;
    }
    cp->drawn += drawn;
    s_tex_drawn += tex;
}

static void draw_prims(DrawCtx *cp, const TmdModel *m, const uint8_t *p, uint32_t count, uint32_t first, uint32_t *offset,
                       uint32_t pool_size) {
    if (cp->lit_cache) {
        draw_prims_fast(cp, m, p, count, first);
        return;
    }
    DrawCtx c = *cp;
    for (uint32_t i = 0; i < count; i++) {
        uint32_t ilen = p[1];
        const CVECTOR *vc = NULL;
        if (c.lit_cache) {
            /* cor já calculada na entrada da sala: igual nos 3 vértices = liso; diferente (poste perto) = degradê */
            const CVECTOR *k3 = &c.lit_cache[(first + i) * 3];
            c.lit = k3[0];
            c.lit_ready = 1;
            if (*(const uint32_t *)&k3[0] != *(const uint32_t *)&k3[1] || *(const uint32_t *)&k3[0] != *(const uint32_t *)&k3[2]) vc = k3;
        }
        if ((p[3] & 0xFC) == 0x20 && ilen == 3) {
            if (*offset + sizeof(POLY_F3) > pool_size) break; /* buffer do quadro cheio: o resto fica para trás */
            c.normal = &m->normals[rd16(p + 8)];
            c.rgb = p + 4;
            c.lit_ready = c.lit_cache != NULL;
            c.tv[0] = &m->verts[rd16(p + 10)];
            c.tv[1] = &m->verts[rd16(p + 12)];
            c.tv[2] = &m->verts[rd16(p + 14)];
            c.semi = (uint8_t)((p[3] & 2) != 0); /* DT-421 */
            c.semi_abr = (uint8_t)((p[2] >> 4) & 3);
            CVECTOR flash_k[3];
            if (!vc && s_entity_flash_active && s_entity_flash_world) {
                int32_t i0 = entity_vertex_flash(s_entity_flash_world, c.tv[0]);
                int32_t i1 = entity_vertex_flash(s_entity_flash_world, c.tv[1]);
                int32_t i2 = entity_vertex_flash(s_entity_flash_world, c.tv[2]);
                if (i0 | i1 | i2) {
                    ctx_light(&c);
                    const int32_t iv[3] = { i0, i1, i2 };
                    for (int k = 0; k < 3; k++) {
                        flash_k[k].r = sat8(c.lit.r + ((s_flash.r * iv[k]) >> 12));
                        flash_k[k].g = sat8(c.lit.g + ((s_flash.g * iv[k]) >> 12));
                        flash_k[k].b = sat8(c.lit.b + ((s_flash.b * iv[k]) >> 12));
                        flash_k[k].cd = c.lit.cd;
                    }
                    c.lit_ready = 1;
                    vc = flash_k;
                    s_entity_flash_tris++;
                }
            }
            draw_tri(&c, c.tv[0], c.tv[1], c.tv[2], NULL, vc, 0);
        } else if ((p[3] & 0xFC) == 0x24 && ilen == 5) {
            if (*offset + sizeof(POLY_FT3) > pool_size) break;
            uint8_t uv[6] = { p[4], p[5], p[8], p[9], p[12], p[13] };
            c.clut = rd16(p + 6);
            c.tpage = rd16(p + 10);
            c.normal = &m->normals[rd16(p + 16)];
            c.rgb = s_gray128;
            c.lit_ready = c.lit_cache != NULL;
            c.tv[0] = &m->verts[rd16(p + 18)];
            c.tv[1] = &m->verts[rd16(p + 20)];
            c.tv[2] = &m->verts[rd16(p + 22)];
            c.semi = (uint8_t)((p[3] & 2) != 0); /* DT-421: o modo vem da página (TSB) */
            CVECTOR flash_k[3];
            if (!vc && s_entity_flash_active && s_entity_flash_world) {
                int32_t i0 = entity_vertex_flash(s_entity_flash_world, c.tv[0]);
                int32_t i1 = entity_vertex_flash(s_entity_flash_world, c.tv[1]);
                int32_t i2 = entity_vertex_flash(s_entity_flash_world, c.tv[2]);
                if (i0 | i1 | i2) {
                    ctx_light(&c);
                    const int32_t iv[3] = { i0, i1, i2 };
                    for (int k = 0; k < 3; k++) {
                        flash_k[k].r = sat8(c.lit.r + ((s_flash.r * iv[k]) >> 12));
                        flash_k[k].g = sat8(c.lit.g + ((s_flash.g * iv[k]) >> 12));
                        flash_k[k].b = sat8(c.lit.b + ((s_flash.b * iv[k]) >> 12));
                        flash_k[k].cd = c.lit.cd;
                    }
                    c.lit_ready = 1;
                    vc = flash_k;
                    s_entity_flash_tris++;
                }
            }
            draw_tri(&c, c.tv[0], c.tv[1], c.tv[2], uv, vc, 0);
        }
        p += 4 + ilen * 4;
    }
    cp->drawn = c.drawn;
}

static const CharBandTint *s_band_tint; /* item 53f: as faixas do personagem que está sendo desenhado (NULL = sem) */

void RoomRender_SetBandTint(const CharBandTint *tints) { s_band_tint = tints; }

void RoomRender_BandColor(const RenderTri *t, const CharBandTint *tints, uint8_t out[3]) {
    out[0] = t->r;
    out[1] = t->g;
    out[2] = t->b;
    if (!tints || t->pad == 0 || t->pad > CHAR_BANDS) return;
    const CharBandTint *k = &tints[t->pad - 1];
    if (!k->on) return;
    uint32_t lum = ((uint32_t)t->r * 77u + (uint32_t)t->g * 150u + (uint32_t)t->b * 29u) >> 8;
    uint32_t q = (lum * k->inv_lum) >> 8; /* o brilho do triângulo sobre o médio da faixa, Q8 */
    uint32_t r = ((uint32_t)k->r * q) >> 8, g = ((uint32_t)k->g * q) >> 8, b = ((uint32_t)k->b * q) >> 8;
    out[0] = (uint8_t)(r > 255 ? 255 : r);
    out[1] = (uint8_t)(g > 255 ? 255 : g);
    out[2] = (uint8_t)(b > 255 ? 255 : b);
}

/*
 * 29/10 (B): a luz do triângulo de personagem pela GTE. A conta é a mesma do ctx_light dos modelos,
 *   cor = base · (ambiente + cor_da_luz · max(0, normal · luz)), e depois a neblina,
 * só que numa instrução (NCDS) em vez de 9 multiplicações no processador: a matriz de luz (LLM) tem a direção da luz
 * no espaço da peça na 1ª linha, a de cor (LCM) a cor da luz na 1ª coluna e o fundo (BK) a ambiente, todos em Q12; a
 * cor de base vai no RGBC e a neblina usa o IR0 do RTPT, como o DPCS de antes (psx-spx, "GTE Lighting").
 */
/* a normal do RenderTri fica no byte 10 de uma estrutura de 18 (não alinhada em 4): o lwc2 do gte_ldv0 daria a exceção
 * de endereço no console (o modo rápido do emulador deixa passar, o interpretador não). Por meias-palavras e mtc2. */
static inline void gte_ldnormal(const SVECTOR *n) {
    uint32_t xy = ((uint32_t)(uint16_t)n->vx) | ((uint32_t)(uint16_t)n->vy << 16);
    int32_t z = n->vz;
    __asm__ volatile("mtc2 %0, $0; mtc2 %1, $1; nop; nop;" : : "r"(xy), "r"(z));
}

static void gte_model_light(const DrawCtx *c) {
    /* direto nos registradores, sem passar por um MATRIX na pilha: o gte_SetLightMatrix lê a memória dentro do asm sem
     * avisar o compilador, e com -O2 a matriz local nem chegava a ser gravada (as duas matrizes ficavam zeradas) */
    uint32_t l1112 = ((uint32_t)(uint16_t)c->light[0]) | ((uint32_t)(uint16_t)c->light[1] << 16);
    uint32_t l1321 = (uint16_t)c->light[2];
    uint32_t lr12 = (uint16_t)c->col[0], lr3g1 = (uint32_t)(uint16_t)c->col[1] << 16, lb12 = (uint16_t)c->col[2];
    __asm__ volatile("ctc2 %0, $8; ctc2 %1, $9; ctc2 $0, $10; ctc2 $0, $11; ctc2 $0, $12;" : : "r"(l1112), "r"(l1321));
    __asm__ volatile("ctc2 %0, $16; ctc2 %1, $17; ctc2 $0, $18; ctc2 %2, $19; ctc2 $0, $20;" : : "r"(lr12), "r"(lr3g1), "r"(lb12));
    int32_t r = c->amb[0], g = c->amb[1], b = c->amb[2];
    __asm__ volatile("ctc2 %0, $13; ctc2 %1, $14; ctc2 %2, $15;" : : "r"(r), "r"(g), "r"(b)); /* BK em Q12, sem o SHL 4 */
}

uint32_t RoomRender_DrawTris(const SVECTOR *verts, const RenderTri *tris, uint32_t tri_count, const MATRIX *world,
                             const MATRIX *view, uint32_t *ot, uint32_t ot_length, uint8_t *prim_pool,
                             uint32_t *prim_offset, uint32_t pool_size) {
    MATRIX mv;
    CompMatrix((MATRIX *)view, (MATRIX *)world, &mv); /* vista · mundo */
    Screen_SetGteMatrix(&mv);
    DrawCtx c;
    memset(&c, 0, sizeof(c));
    c.ot = ot;
    c.ot_length = ot_length;
    c.pool = prim_pool;
    c.offset = prim_offset;
    c.pool_size = pool_size;
    light_local(world, c.light);
    ctx_room_light(&c);
    ctx_model_points(&c, world);
    /*
     * Laço rápido (como o draw_prims_fast do cenário): o triângulo comum passa inteiro aqui, com tudo em registradores;
     * a luz é a mesma conta do ctx_light (luz da sala pela normal, postes já somados na ambiente do modelo) e a neblina
     * vai pela GTE direto na primitiva. Só o raro (colado na câmera, grande demais para a GPU) usa o draw_tri.
     */
    gte_model_light(&c);
    const long ot_len = (long)ot_length;
    uint32_t drawn = 0;
    CVECTOR col __attribute__((aligned(4)));
    col.cd = 0;
    const CharBandTint *tint = s_band_tint;
    uint8_t trgb[3];
    for (uint32_t i = 0; i < tri_count; i++) {
        uint32_t off = *prim_offset;
        if (off + sizeof(POLY_GT3) > pool_size) break; /* buffer do quadro cheio */
        const RenderTri *t = &tris[i];
        /* a cor de base: a do triângulo, ou a da variação da faixa dele (item 53f) */
        const SVECTOR *v0 = &verts[t->i0], *v1 = &verts[t->i1], *v2 = &verts[t->i2];
        gte_ldv3(v0, v1, v2);
        gte_rtpt();
        /* P18: a cor de base entre o RTPT e a leitura da GTE (o RoomRender_BandColor não usa a GTE) */
        const uint8_t *base = &t->r;
        if (tint && t->pad) {
            RoomRender_BandColor(t, tint, trgb);
            base = trgb;
        }
        if (s_fant_liga) base = s_fant_rgb; /* F62: o fantasma na cor dele */
        RR_FIXA(base);
        uint32_t flag;
        gte_stflg(&flag);
        if (!(flag & RR_BAD_FLAGS)) {
            long opz;
            gte_nclip();
            gte_stopz(&opz);
            if (opz >= 0) continue;
            POLY_F3 *f = (POLY_F3 *)(prim_pool + off);
            gte_stsxy3(&f->x0, &f->x1, &f->x2);
            int16_t x0 = f->x0, y0 = f->y0, x1 = f->x1, y1 = f->y1, x2 = f->x2, y2 = f->y2;
            if ((x0 < 0 && x1 < 0 && x2 < 0) || (y0 < 0 && y1 < 0 && y2 < 0) ||
                (x0 >= RR_SCREEN_W && x1 >= RR_SCREEN_W && x2 >= RR_SCREEN_W) ||
                (y0 >= RR_SCREEN_H && y1 >= RR_SCREEN_H && y2 >= RR_SCREEN_H)) {
                continue;
            }
            if (span3(x0, x1, x2) <= 1023 && span3(y0, y1, y2) <= 511) {
                long otz;
                gte_avsz3();
                gte_stotz(&otz);
                if (otz <= 0 || otz >= ot_len) continue;
                /* a conta do ctx_light (sem luz pontual por triângulo nos modelos) pela GTE: a luz, a cor e a neblina */
                col.r = base[0];
                col.g = base[1];
                col.b = base[2];
                gte_ldnormal(&t->n);
                gte_ldrgb(&col);
                gte_ncds();
                gte_strgb(&f->r0);
                setPolyF3(f);
                addPrim(ot + otz, f);
                *prim_offset = off + sizeof(POLY_F3);
                if (s_fant_liga) { /* F62: somado (o DR_TPAGE do modo antes dele na OT; cabe na reserva do POLY_GT3) */
                    setSemiTrans(f, 1);
                    DR_TPAGE *tp = (DR_TPAGE *)(prim_pool + off + sizeof(POLY_F3));
                    setDrawTPage(tp, 0, 1, getTPage(0, 1, 0, 0));
                    addPrim(ot + otz, tp);
                    *prim_offset = off + sizeof(POLY_F3) + sizeof(DR_TPAGE);
                    s_fant_tris++;
                }
                drawn++;
                continue;
            }
        }
        /* raro: o caminho geral */
        c.normal = &t->n;
        c.rgb = base;
        c.lit_ready = 0;
        c.semi = s_fant_liga;
        c.semi_abr = s_fant_liga;
        draw_tri(&c, v0, v1, v2, NULL, NULL, 0);
        gte_model_light(&c); /* o caminho geral usa os registradores de luz da GTE: a luz do laço rápido de volta */
    }
    return c.drawn + drawn;
}

uint32_t RoomRender_DrawTrisTex(const SVECTOR *verts, const RenderTri *tris, const uint8_t *uv, uint32_t tri_count, uint8_t u_add,
                                uint16_t tpage, uint16_t clut, const MATRIX *world, const MATRIX *view, uint32_t *ot,
                                uint32_t ot_length, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size) {
    MATRIX mv;
    CompMatrix((MATRIX *)view, (MATRIX *)world, &mv); /* vista · mundo */
    Screen_SetGteMatrix(&mv);
    DrawCtx c;
    memset(&c, 0, sizeof(c));
    c.ot = ot;
    c.ot_length = ot_length;
    c.pool = prim_pool;
    c.offset = prim_offset;
    c.pool_size = pool_size;
    c.tpage = tpage;
    c.clut = clut;
    light_local(world, c.light);
    ctx_room_light(&c);
    ctx_model_points(&c, world);
    /* a cor de base cinza 128: a textura sai como é, modulada pela luz e pela neblina (o caminho do FT3 da sala) */
    static const uint8_t cinza[3] = { 128, 128, 128 };
    /*
     * 28/10, o laço rápido com textura (o mesmo do RoomRender_DrawTris): os personagens de peças rígidas são todos com
     * textura e passavam um a um pelo draw_tri. Aqui o triângulo comum vai inteiro em registradores: a luz da sala pela
     * normal (a conta do ctx_light dos modelos, com a base 128), a neblina pela GTE e o FT3 direto no espaço do quadro.
     * Sem a divisão da textura torta (os triângulos dos personagens são pequenos na tela); o raro (colado na câmera,
     * grande demais para a GPU) usa o draw_tri.
     */
    gte_model_light(&c);
    const long ot_len = (long)ot_length;
    uint32_t drawn = 0;
    CVECTOR col __attribute__((aligned(4)));
    col.r = col.g = col.b = 128;
    col.cd = 0;
    if (s_fant_liga) { /* F62: liso, somado, na cor do fantasma (o caminho geral pelo semi_mark) */
        col.r = s_fant_rgb[0];
        col.g = s_fant_rgb[1];
        col.b = s_fant_rgb[2];
        c.semi = 1;
        c.semi_abr = 1;
    }
    for (uint32_t i = 0; i < tri_count; i++) {
        const RenderTri *t = &tris[i];
        const SVECTOR *v0 = &verts[t->i0], *v1 = &verts[t->i1], *v2 = &verts[t->i2];
        gte_ldv3(v0, v1, v2);
        gte_rtpt();
        /* P18: entre o RTPT e a leitura da GTE */
        uint32_t off = *prim_offset;
        RR_FIXA(off);
        if (off + sizeof(POLY_GT3) > pool_size) break; /* buffer do quadro cheio */
        const uint8_t *q = &uv[i * 6];
        RR_FIXA(q);
        uint32_t flag;
        gte_stflg(&flag);
        if (s_fant_liga && !(flag & RR_BAD_FLAGS)) {
            /* F62: o POLY_F3 somado e o DR_TPAGE do modo (cabem na reserva do POLY_GT3: o _Static_assert do semi_mark) */
            long opz;
            gte_nclip();
            gte_stopz(&opz);
            if (opz >= 0) continue;
            POLY_F3 *f = (POLY_F3 *)(prim_pool + off);
            gte_stsxy3(&f->x0, &f->x1, &f->x2);
            int16_t x0 = f->x0, y0 = f->y0, x1 = f->x1, y1 = f->y1, x2 = f->x2, y2 = f->y2;
            if ((x0 < 0 && x1 < 0 && x2 < 0) || (y0 < 0 && y1 < 0 && y2 < 0) ||
                (x0 >= RR_SCREEN_W && x1 >= RR_SCREEN_W && x2 >= RR_SCREEN_W) ||
                (y0 >= RR_SCREEN_H && y1 >= RR_SCREEN_H && y2 >= RR_SCREEN_H) || span3(x0, x1, x2) > 1023 || span3(y0, y1, y2) > 511)
                continue;
            long otz;
            gte_avsz3();
            gte_stotz(&otz);
            if (otz <= 0 || otz >= ot_len) continue;
            gte_ldnormal(&t->n);
            gte_ldrgb(&col);
            gte_ncds();
            gte_strgb(&f->r0);
            setPolyF3(f);
            setSemiTrans(f, 1);
            addPrim(ot + otz, f);
            DR_TPAGE *tp = (DR_TPAGE *)(prim_pool + off + sizeof(POLY_F3));
            setDrawTPage(tp, 0, 1, getTPage(0, 1, 0, 0));
            addPrim(ot + otz, tp); /* (a OT desenha o último posto primeiro: o modo antes do triângulo) */
            *prim_offset = off + sizeof(POLY_F3) + sizeof(DR_TPAGE);
            s_fant_tris++;
            drawn++;
            continue;
        }
        if (!(flag & RR_BAD_FLAGS) && !s_fant_liga) {
            long opz;
            gte_nclip();
            POLY_FT3 *f = (POLY_FT3 *)(prim_pool + off); /* overlap GTE/CPU: prepara header enquanto NCLIP roda */
            uint8_t u0 = (uint8_t)(q[0] + u_add), u2 = (uint8_t)(q[2] + u_add), u4 = (uint8_t)(q[4] + u_add);
            RR_FIXA(u0);
            gte_stopz(&opz);
            if (opz >= 0) continue;
            gte_stsxy3(&f->x0, &f->x1, &f->x2);
            int16_t x0 = f->x0, y0 = f->y0, x1 = f->x1, y1 = f->y1, x2 = f->x2, y2 = f->y2;
            if ((x0 < 0 && x1 < 0 && x2 < 0) || (y0 < 0 && y1 < 0 && y2 < 0) ||
                (x0 >= RR_SCREEN_W && x1 >= RR_SCREEN_W && x2 >= RR_SCREEN_W) ||
                (y0 >= RR_SCREEN_H && y1 >= RR_SCREEN_H && y2 >= RR_SCREEN_H)) {
                continue;
            }
            if (span3(x0, x1, x2) <= 1023 && span3(y0, y1, y2) <= 511) {
                long otz;
                gte_avsz3();
                setUV3(f, u0, q[1], u2, q[3], u4, q[5]); /* overlap GTE/CPU: grava UV/clut/tpage durante AVSZ3 */
                f->clut = clut;
                f->tpage = tpage;
                RR_FIXA(f->tpage);
                gte_stotz(&otz);
                if (otz <= 0 || otz >= ot_len) continue;
                gte_ldnormal(&t->n); /* a luz pela GTE (gte_model_light), com a base 128 no RGBC e a neblina */
                gte_ldrgb(&col);
                gte_ncds();
                gte_strgb(&f->r0);
                setPolyFT3(f); /* depois do strgb: o código da primitiva vem do CODE da GTE */
                addPrim(ot + otz, f);
                *prim_offset = off + sizeof(POLY_FT3);
                s_tex_drawn++;
                drawn++;
                continue;
            }
        }
        /* raro: o caminho geral */
        uint8_t u[6] = { (uint8_t)(q[0] + u_add), q[1], (uint8_t)(q[2] + u_add), q[3], (uint8_t)(q[4] + u_add), q[5] };
        c.normal = &t->n;
        c.rgb = s_fant_liga ? s_fant_rgb : cinza;
        c.lit_ready = 0;
        draw_tri(&c, v0, v1, v2, s_fant_liga ? NULL : u, NULL, 0);
        gte_model_light(&c); /* o caminho geral usa os registradores de luz da GTE: a luz do laço rápido de volta */
    }
    return c.drawn + drawn;
}

/*
 * Item 59a: a sala do outro lado de uma porta sem tela de carregamento. O TMD dela (na outra arena) é desenhado com a
 * translação da porta (a origem dela nas coordenadas desta sala), numa lista própria pendurada no fim da lista do
 * quadro (desenhada antes de tudo), entre dois DR_AREA: a GPU só pinta dentro do retângulo da abertura na tela, e a sala
 * de cá, desenhada depois, cobre o resto. Só os pedaços na vista; a luz é a da outra sala, calculada no desenho (sem a
 * luz pronta), sem a lanterna e sem as luzes pontuais.
 */
#define LINK_OT_LEN 512
static struct {
    const RoomDefinition *room;
    TmdModel model;
    MATRIX world;
    SVECTOR opening[4];
    CVECTOR *lit;            /* a luz pronta da outra sala (3 cores por primitiva), na arena dela depois do TMD */
    uint8_t on, chunks_ok;
} s_link;
static uint16_t s_link_chunk_first[ROOM_MAX_CHUNKS]; /* a 1ª primitiva de cada pedaço da outra sala */

/* a luz pronta da outra sala, uma cor por primitiva com a luz dela (sem postes nem oclusão), e a 1ª primitiva de cada
 * pedaço: o desenho dela vai pelo laço rápido, como o da sala de cá */
/* a montagem da luz pronta da outra sala (item 59b: em pedaços, um pouco por quadro, no trabalho em segundo plano) */
static struct {
    CVECTOR *mem;
    uint32_t i, off, k;
    uint8_t active;
} s_link_build;

/* monta até max primitivas da luz pronta; 1 = acabou (a abertura passa a mostrar a sala) */
static int link_lit_step(uint32_t max) {
    if (!s_link_build.active) return 1;
    const TmdModel *m = &s_link.model;
    const RoomDefinition *b = s_link.room;
    const RoomDefinition *here = s_room;
    s_room = b;
    DrawCtx c;
    memset(&c, 0, sizeof(c));
    light_local(NULL, c.light);
    ctx_room_light(&c);
    CVECTOR *cache = s_link_build.mem;
    const uint8_t *p = m->prims + s_link_build.off;
    uint32_t n = 0;
    while (s_link_build.i < m->prim_count && n < max) {
        uint32_t i = s_link_build.i;
        while (s_link_build.k < b->chunk_count && s_link_build.k < ROOM_MAX_CHUNKS && b->chunks[s_link_build.k].prim_offset == s_link_build.off)
            s_link_chunk_first[s_link_build.k++] = (uint16_t)i;
        uint32_t ilen = p[1], code = p[3] & 0xFC;
        CVECTOR col = { 0, 0, 0, 0 };
        if ((code == 0x20 && ilen == 3) || (code == 0x24 && ilen == 5)) {
            c.normal = &m->normals[rd16(p + (code == 0x20 ? 8 : 16))];
            c.rgb = code == 0x20 ? p + 4 : s_gray128;
            c.point_mask = 0;
            c.lit_ready = 0;
            ctx_light(&c);
            col = c.lit;
        }
        cache[i * 3] = cache[i * 3 + 1] = cache[i * 3 + 2] = col;
        s_link_build.off += 4 + ilen * 4;
        p += 4 + ilen * 4;
        s_link_build.i++;
        n++;
    }
    s_room = here;
    if (s_link_build.i < m->prim_count) return 0;
    s_link_build.active = 0;
    s_link.chunks_ok = (uint8_t)(s_link_build.k == b->chunk_count && b->chunk_count <= ROOM_MAX_CHUNKS);
    s_link.lit = cache;
    s_link.on = 1;
    return 1;
}

static uint32_t s_link_ot[2][LINK_OT_LEN];
static uint32_t s_link_buf, s_link_drawn, s_link_culled;
static RECT s_link_rect;

uint32_t RoomRender_RoomTmdBytes(void) { return s_room_tmd_bytes; }

/* prepara a outra sala sem montar a luz (a abertura só mostra quando a luz acabar) */
/* o TMD da sala vizinha sendo conferido em pedaços (o Hollow Creek, 25/10: de uma vez, 155 linhas num quadro) */
static TmdBindJob s_link_bind;
static uint8_t s_link_binding;
static const uint8_t *s_link_tmd;
static uint32_t s_link_size;

/* o fim do preparo, depois de o TMD conferido: o lugar da luz pronta na arena */
static void link_bind_finish(void) {
    const uint8_t *tmd = s_link_tmd;
    uint32_t size = s_link_size;
    /* a luz pronta logo depois do TMD, na mesma arena (o tamanho é o da arena das salas); sem lugar, a sala aparece
     * com a luz calculada no desenho */
    uint32_t used = (size + 3u) & ~3u;
    if (used < SCENE_ARENA_SIZE && s_link.model.prim_count * 3u * sizeof(CVECTOR) <= SCENE_ARENA_SIZE - used) {
        memset(&s_link_build, 0, sizeof(s_link_build));
        s_link_build.mem = (CVECTOR *)((uint8_t *)tmd + used);
        s_link_build.active = 1;
    } else {
        s_link.on = 1;
    }
}

int RoomRender_SetLinkStaged(const RoomDefinition *other, const uint8_t *tmd, uint32_t size, const SVECTOR *offset, const SVECTOR *opening) {
    s_link.on = 0;
    s_link.lit = NULL;
    s_link_build.active = 0;
    s_link_binding = 0;
    if (!other || !tmd || !offset || !opening || !Tmd_BindStart(&s_link_bind, &s_link.model, tmd, size)) return 0;
    s_link.room = other;
    memset(&s_link.world, 0, sizeof(s_link.world));
    s_link.world.m[0][0] = s_link.world.m[1][1] = s_link.world.m[2][2] = 4096;
    s_link.world.t[0] = offset->vx;
    s_link.world.t[1] = offset->vy;
    s_link.world.t[2] = offset->vz;
    memcpy(s_link.opening, opening, sizeof(s_link.opening));
    s_link_tmd = tmd;
    s_link_size = size;
    s_link_binding = 1; /* o TMD é conferido pelo RoomRender_LinkBuildStep, em pedaços */
    return 1;
}

int RoomRender_LinkBuildStep(uint32_t max_prims) {
    if (s_link_binding) {
        /* conferir um vértice ou um triângulo custa bem menos que a luz de um triângulo: 4 vezes o pedaço da luz */
        int r = Tmd_BindStep(&s_link_bind, max_prims >= 0x3FFFFFFFu ? 0xFFFFFFFFu : max_prims * 4u);
        if (r == 0) return 0;
        s_link_binding = 0;
        if (r < 0) {
            s_link.room = NULL; /* o TMD estragado: a sala vizinha não aparece */
            return 1;
        }
        link_bind_finish();
        return 0;
    }
    return link_lit_step(max_prims);
}

int RoomRender_SetLink(const RoomDefinition *other, const uint8_t *tmd, uint32_t size, const SVECTOR *offset, const SVECTOR *opening) {
    if (!RoomRender_SetLinkStaged(other, tmd, size, offset, opening)) return 0;
    while (!RoomRender_LinkBuildStep(0xFFFFFFFFu)) {
    }
    if (!s_link.room) return 0;
    return 1;
}

void RoomRender_ClearLink(void) { s_link.on = 0; }

const RoomDefinition *RoomRender_LinkRoom(void) { return s_link.on ? s_link.room : NULL; }

uint32_t RoomRender_LinkDrawn(void) { return s_link_drawn; }

uint32_t RoomRender_LinkCulled(void) { return s_link_culled; }

void RoomRender_LinkRect(int16_t *x, int16_t *y, int16_t *w, int16_t *h) {
    *x = s_link_rect.x;
    *y = s_link_rect.y;
    *w = s_link_rect.w;
    *h = s_link_rect.h;
}

/* a abertura na tela: o retângulo dos 4 cantos (em pixels da tela, dentro de w x h); 0 = fora da tela ou atrás da
 * câmera. Um canto atrás da câmera e outro na frente: a tela inteira (o recorte não vale ali). */
static int link_rect(const MATRIX *view, int16_t w, int16_t h, RECT *r) {
    int32_t x0 = 32767, y0 = 32767, x1 = -32768, y1 = -32768;
    int behind = 0;
    Screen_SetGteMatrix(view);
    for (int k = 0; k < 4; k++) {
        const SVECTOR *v = &s_link.opening[k];
        int32_t z = ((view->m[2][0] * v->vx + view->m[2][1] * v->vy + view->m[2][2] * v->vz) >> 12) + view->t[2];
        if (z <= 16) {
            behind++;
            continue;
        }
        long sxy = 0, p = 0, flag = 0;
        RotTransPers((SVECTOR *)v, &sxy, &p, &flag);
        int32_t sx = (int16_t)(sxy & 0xFFFF), sy = (int16_t)(sxy >> 16);
        if (sx < x0) x0 = sx;
        if (sx > x1) x1 = sx;
        if (sy < y0) y0 = sy;
        if (sy > y1) y1 = sy;
    }
    if (behind == 4) return 0;
    if (behind > 0) {
        x0 = 0;
        y0 = 0;
        x1 = w - 1;
        y1 = h - 1;
    }
    if (x1 < 0 || y1 < 0 || x0 >= w || y0 >= h) return 0;
    if (x0 < 0) x0 = 0;
    if (y0 < 0) y0 = 0;
    if (x1 > w - 1) x1 = w - 1;
    if (y1 > h - 1) y1 = h - 1;
    r->x = (int16_t)x0;
    r->y = (int16_t)y0;
    r->w = (int16_t)(x1 - x0 + 1);
    r->h = (int16_t)(y1 - y0 + 1);
    return r->w > 0 && r->h > 0;
}

/* o pedaço da outra sala cai no retângulo da abertura na tela? (a esfera projetada; colada na câmera: sim) */
static int link_chunk_in_rect(const MATRIX *view, int32_t x, int32_t y, int32_t z, int32_t radius, const RECT *r, int16_t w, int16_t h) {
    int32_t cz = ((view->m[2][0] * x + view->m[2][1] * y + view->m[2][2] * z) >> 12) + view->t[2];
    if (cz + radius < 16) return 0;
    if (cz - radius <= 16) return 1;
    int32_t cx = ((view->m[0][0] * x + view->m[0][1] * y + view->m[0][2] * z) >> 12) + view->t[0];
    int32_t cy = ((view->m[1][0] * x + view->m[1][1] * y + view->m[1][2] * z) >> 12) + view->t[1];
    int32_t hh = Atmosphere_CurrentH();
    int32_t sx = cx * hh / cz + w / 2, sy = cy * hh / cz + h / 2, sr = radius * hh / (cz - radius) + 1;
    return sx + sr >= r->x && sx - sr < r->x + r->w && sy + sr >= r->y && sy - sr < r->y + r->h;
}

uint32_t RoomRender_DrawLink(uint32_t *ot, uint32_t ot_length, uint8_t *pool, uint32_t *offset, uint32_t pool_size, int16_t draw_x,
                             int16_t draw_y, int16_t w, int16_t h) {
    s_link_drawn = 0;
    s_link_culled = 0;
    memset(&s_link_rect, 0, sizeof(s_link_rect));
    if (!s_link.on || !ot || ot_length == 0) return 0;
    const MATRIX *view = RoomRender_View();
    RECT r;
    if (!link_rect(view, w, h, &r)) return 0;
    if (*offset + 2u * sizeof(DR_AREA) > pool_size) return 0;
    s_link_rect = r;
    s_link_buf ^= 1u;
    uint32_t *lot = s_link_ot[s_link_buf];
    ClearOTagR(lot, LINK_OT_LEN);
    /* a outra sala desenhada como uma entidade grande: a luz dela, sem a lanterna e sem os postes desta sala */
    const RoomDefinition *here = s_room;
    int points = s_points_enabled;
    uint8_t flash = s_flash_vi_ok;
    s_room = s_link.room;
    s_points_enabled = 0;
    s_flash_vi_ok = 0;
    MATRIX mv;
    CompMatrix((MATRIX *)view, &s_link.world, &mv);
    Screen_SetGteMatrix(&mv);
    /* 27/10: a lista da outra sala tem LINK_OT_LEN índices, e o AVSZ3 usa o ZSF3 do InitGeom, feito para a lista do
     * quadro (ot_length): sem a escala, só o que estava a até ~2 m da câmera cabia (o resto passava do fim e sumia; a
     * sala aberta do Hollow Creek saía com 0 triângulos pela abertura). O ZSF3 e o ZSF4 (os registradores 29 e 30
     * da GTE, psxgte_initgeom.s) ficam na mesma proporção durante o desenho e voltam no fim */
    uint32_t zsf3, zsf4;
    __asm__ volatile("cfc2 %0, $29\n\tnop" : "=r"(zsf3));
    __asm__ volatile("cfc2 %0, $30\n\tnop" : "=r"(zsf4));
    if (ot_length > LINK_OT_LEN) {
        uint32_t z3 = zsf3 * LINK_OT_LEN / ot_length, z4 = zsf4 * LINK_OT_LEN / ot_length;
        __asm__ volatile("ctc2 %0, $29" : : "r"(z3));
        __asm__ volatile("ctc2 %0, $30" : : "r"(z4));
    }
    DrawCtx c;
    memset(&c, 0, sizeof(c));
    c.ot = lot;
    c.ot_length = LINK_OT_LEN;
    c.pool = pool;
    c.offset = offset;
    c.pool_size = pool_size - 2u * sizeof(DR_AREA);
    light_local(&s_link.world, c.light);
    ctx_room_light(&c);
    c.lit_cache = s_link.lit; /* com a luz pronta: o laço rápido */
    const TmdModel *m = &s_link.model;
    const RoomDefinition *b = s_link.room;
    if (b->chunk_count > 0 && s_link.chunks_ok && chunks_valid(b->chunks, b->chunk_count, m)) {
        for (uint32_t k = 0; k < b->chunk_count; k++) {
            const RoomChunk *ch = &b->chunks[k];
            /* na vista e no retângulo da abertura: o resto nem passa pela GTE */
            int32_t wx = ch->center.vx + s_link.world.t[0], wy = ch->center.vy + s_link.world.t[1], wz = ch->center.vz + s_link.world.t[2];
            if (!RoomRender_SphereVisible(view, wx, wy, wz, ch->radius) || !link_chunk_in_rect(view, wx, wy, wz, ch->radius, &r, w, h)) {
                s_link_culled++;
                continue;
            }
            draw_prims(&c, m, m->prims + ch->prim_offset, ch->prim_count, s_link_chunk_first[k], offset, c.pool_size);
        }
    } else {
        draw_prims(&c, m, m->prims, m->prim_count, 0, offset, c.pool_size);
    }
    s_room = here;
    s_points_enabled = points;
    s_flash_vi_ok = flash;
    __asm__ volatile("ctc2 %0, $29" : : "r"(zsf3));
    __asm__ volatile("ctc2 %0, $30" : : "r"(zsf4));
    Screen_SetGteMatrix(view);
    s_link_drawn = c.drawn;
    /* no fim da lista do quadro (desenhado antes de tudo): o recorte na abertura, a outra sala, a tela inteira de volta */
    uint32_t *slot = ot + ot_length - 1;
    DR_AREA *full = (DR_AREA *)&pool[*offset];
    setDrawAreaXY(full, draw_x, draw_y, draw_x + w - 1, draw_y + h - 1);
    addPrim(slot, full);
    *offset += sizeof(DR_AREA);
    addPrims(slot, lot + LINK_OT_LEN - 1, lot);
    DR_AREA *clip = (DR_AREA *)&pool[*offset];
    setDrawAreaXY(clip, draw_x + r.x, draw_y + r.y, draw_x + r.x + r.w - 1, draw_y + r.y + r.h - 1);
    addPrim(slot, clip);
    *offset += sizeof(DR_AREA);
    return s_link_drawn;
}

/*
 * Item 59c: o fundo da abertura sem a outra sala. Enquanto a sala de lá é lida (59b) ou quando ela não deve ser
 * desenhada (longe demais, quadro caro), a abertura mostra um quadro em degradê na cor média da sala de lá (a das
 * texturas dela, a mesma do "textura até"), escurecido pela neblina, na profundidade da abertura: o que está na frente
 * dela cobre o quadro. Um polígono só.
 */
static void link_mean_color(const RoomDefinition *b, CVECTOR *out) {
    uint32_t r = 0, g = 0, bl = 0, n = 0;
    for (uint32_t i = 0; b && i < b->tex_mean_count; i++) {
        r += b->tex_means[i].r;
        g += b->tex_means[i].g;
        bl += b->tex_means[i].b;
        n++;
    }
    if (n == 0) { /* sem textura: o cinza da luz da sala */
        out->r = out->g = out->b = 96;
    } else {
        out->r = (uint8_t)(r / n);
        out->g = (uint8_t)(g / n);
        out->b = (uint8_t)(bl / n);
    }
    out->cd = 0;
}

uint32_t RoomRender_DrawOpeningFill(uint32_t *ot, uint32_t ot_length, uint8_t *pool, uint32_t *offset, uint32_t pool_size,
                                    const RoomDefinition *other, const SVECTOR *opening) {
    if (!ot || !opening || *offset + sizeof(POLY_G4) > pool_size) return 0;
    const MATRIX *view = RoomRender_View();
    Screen_SetGteMatrix(view);
    int16_t xy[4][2];
    int32_t zsum = 0;
    CVECTOR mean, fog[4];
    link_mean_color(other, &mean);
    for (int k = 0; k < 4; k++) {
        const SVECTOR *v = &opening[k];
        int32_t z = ((view->m[2][0] * v->vx + view->m[2][1] * v->vy + view->m[2][2] * v->vz) >> 12) + view->t[2];
        if (z <= 16) return 0; /* um canto atrás da câmera: sem o quadro (a abertura colada na câmera) */
        long sxy = 0, p = 0, flag = 0;
        RotTransPers((SVECTOR *)v, &sxy, &p, &flag);
        xy[k][0] = (int16_t)(sxy & 0xFFFF);
        xy[k][1] = (int16_t)(sxy >> 16);
        zsum += z;
        /* em cima a cor média, embaixo mais escura; a neblina pela profundidade deste canto (IR0 do RotTransPers) */
        CVECTOR c = mean;
        if (k >= 2) {
            c.r = (uint8_t)(c.r * 3 / 4);
            c.g = (uint8_t)(c.g * 3 / 4);
            c.b = (uint8_t)(c.b * 3 / 4);
        }
        Atmosphere_FogColor(&c, &fog[k]);
    }
    long otz = (zsum / 4) >> 2;
    if (otz <= 0 || otz >= (long)ot_length) return 0;
    POLY_G4 *q = (POLY_G4 *)&pool[*offset];
    setPolyG4(q);
    /* G4: 0, 1 em cima; 2, 3 embaixo, em zigue-zague (0-1 / 3-2 dos cantos da abertura) */
    setXY4(q, xy[0][0], xy[0][1], xy[1][0], xy[1][1], xy[3][0], xy[3][1], xy[2][0], xy[2][1]);
    setRGB0(q, fog[0].r, fog[0].g, fog[0].b);
    setRGB1(q, fog[1].r, fog[1].g, fog[1].b);
    setRGB2(q, fog[3].r, fog[3].g, fog[3].b);
    setRGB3(q, fog[2].r, fog[2].g, fog[2].b);
    addPrim(ot + otz, q);
    *offset += sizeof(POLY_G4);
    return 1;
}

/*
 * DT-445 (03/11): a mancha da lanterna no chão. A luz por vértice só aparece onde há vértice no cone; no chão de fora (um
 * vértice a cada 2 m) a lanterna curta não acendia nada. Como nos jogos de PS1: um leque de 8 triângulos no chão à frente
 * da mão (o centro a 55% do alcance, o raio de 40% dele), aditivo, com a metade da cor da lanterna no meio e preto na
 * borda (o preto não soma nada). Custa 8 triângulos e não depende da malha da sala. O chão: 1,25 m abaixo da mão
 * (FLASH_HAND_Y no main.c).
 */
#define FLASH_SPOT_HAND 1280
/* o leque comum da sombra (character.c); declarado aqui (o characters.h briga com nomes deste arquivo) */
uint32_t Character_DrawFan(int32_t x, int32_t ground_y, int32_t z, int32_t radius, const MATRIX *view, uint32_t *ot, uint32_t ot_length,
                           uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size, uint8_t r, uint8_t g, uint8_t b, int abr,
                           int otz_bias);
static uint32_t s_flash_spot;
/* a OT comum aos autotestes (character.c; o characters.h briga com nomes deste arquivo) */
#include "selftest_area.h"
static uint8_t s_flash_funnel; /* o jogo escolhe (game_flow.json "flashlightFunnel") */
void RoomRender_SetFlashFunnel(int on) { s_flash_funnel = (uint8_t)(on != 0); }

/*
 * DT-445 (03/11, pedido do usuário: a luz "em funil"): na lanterna longa, o facho no chão como 3 manchas em fila no eixo,
 * cada uma mais longe e mais larga (a largura do cone naquela distância), mais fracas no fim: juntas, um funil que abre
 * para a frente. A luz por vértice continua nas paredes e nos objetos; as manchas cobrem o chão de fora, que tem um
 * vértice a cada 2 m. 24 triângulos aditivos pelo leque comum (o código do funil em grade custava 1,3 KB e a pilha não
 * tinha essa folga).
 */
static void flash_funnel(const MATRIX *view, uint32_t *ot, uint32_t ot_length, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size) {
    static const uint8_t onde[3] = { 30, 55, 80 }, forca[3] = { 3, 3, 2 }; /* % do alcance; cor em oitavos */
    for (int k = 0; k < 3; k++) {
        int32_t d = s_flash.range * onde[k] / 100;
        int32_t raio = (int32_t)(((int64_t)d * s_flash.tan_out) >> 12);
        if (Character_DrawFan(s_flash.x + ((s_flash.fx * d) >> 12), s_flash.y + FLASH_SPOT_HAND, s_flash.z + ((s_flash.fz * d) >> 12),
                              raio, view, ot, ot_length, prim_pool, prim_offset, pool_size, s_flash.r * forca[k] >> 3,
                              s_flash.g * forca[k] >> 3, s_flash.b * forca[k] >> 3, 1, -1))
            s_flash_spot++;
    }
}

static void flash_spot(const MATRIX *view, uint32_t *ot, uint32_t ot_length, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size) {
    if (s_flash.on && s_flash.range > 3072 && s_flash_funnel) {
        flash_funnel(view, ot, ot_length, prim_pool, prim_offset, pool_size);
        return;
    }
    /* só na lanterna curta (até 3 m): na longa a luz por vértice já aparece no chão e a mancha ficava grande demais */
    if (!s_flash.on || s_flash.range > 3072) return;
    int32_t cx = s_flash.x + ((s_flash.fx * s_flash.range * 55 / 100) >> 12);
    int32_t cz = s_flash.z + ((s_flash.fz * s_flash.range * 55 / 100) >> 12);
    /* somar (1), um pouco na frente do chão em que ela está */
    if (Character_DrawFan(cx, s_flash.y + FLASH_SPOT_HAND, cz, s_flash.range * 40 / 100, view, ot, ot_length, prim_pool, prim_offset,
                          pool_size, s_flash.r >> 1, s_flash.g >> 1, s_flash.b >> 1, 1, -1))
        s_flash_spot++;
}

uint32_t RoomRender_FlashSpotDrawn(void) { return s_flash_spot; }

void RoomRender_DrawContactShadow(int32_t x, int32_t y, int32_t z, int32_t radius, const MATRIX *view, uint32_t *ot,
                                  uint32_t ot_length, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size) {
    if (radius <= 0 || !view || !ot || !prim_pool || !prim_offset) return;
    /* ABR 2 (B - F, subtrativo), igual à sombra do jogador em character.c */
    (void)Character_DrawFan(x, y, z, radius, view, ot, ot_length, prim_pool, prim_offset, pool_size, 72, 72, 72, 2, -2);
}

int RoomRender_EntityFlashSelfTest(char *msg) {
    static const SVECTOR verts[3] PS1_ALIGNED4 = { { 0, -256, 0, 0 }, { -256, 256, 0, 0 }, { 256, 256, 0, 0 } };
    static const SVECTOR norms[1] PS1_ALIGNED4 = { { 0, 0, -4096, 0 } };
    static const uint8_t prim[16] PS1_ALIGNED4 = { 0, 3, 0, 0x20, 128, 128, 128, 0, 0, 0, 0, 0, 1, 0, 2, 0 };
    TmdModel mdl;
    memset(&mdl, 0, sizeof(mdl));
    mdl.verts = verts;
    mdl.vert_count = 3;
    mdl.normals = norms;
    mdl.normal_count = 1;
    mdl.prims = prim;
    mdl.prim_count = 1;
    mdl.radius = 400;

    MATRIX view PS1_ALIGNED4, world PS1_ALIGNED4;
    memset(&view, 0, sizeof(view));
    memset(&world, 0, sizeof(world));
    view.m[0][0] = view.m[1][1] = view.m[2][2] = 4096;
    world.m[0][0] = world.m[1][1] = world.m[2][2] = 4096;
    world.t[2] = 2048; /* 2 m na frente da câmera */
    __asm__ volatile("" ::: "memory");

    uint32_t prev_tris = s_entity_flash_tris;
    uint8_t prev_sh = s_flash_shadows;
    s_flash_shadows = 0;
    s_entity_flash_tris = 0;
    RoomRender_SetFlashlight(1, 0, 0, 0, 0, 4096, 6144, 3800, 2800, 255, 220, 180);

    ClearOTagR(g_SelfTestOt, 1024);
    DrawSync(0);
    uint32_t off = 0;
    uint32_t drawn_front = draw_model(&mdl, &world, &view, g_SelfTestOt, 1024, (uint8_t *)g_SelfTestReadback, &off,
                                      sizeof(g_SelfTestReadback));
    uint32_t lit_front = s_entity_flash_tris;

    /* Agora atrás da lanterna: não deve entrar no cone */
    world.t[2] = -2048;
    int in_behind = entity_in_flash_box(&mdl, &world);

    /* Testa sombra de contato sem estouro */
    RoomRender_DrawContactShadow(0, 256, 2048, 384, &view, g_SelfTestOt, 1024, (uint8_t *)g_SelfTestReadback, &off,
                                 sizeof(g_SelfTestReadback));

    RoomRender_SetFlashlight(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
    s_flash_shadows = prev_sh;
    s_entity_flash_tris = prev_tris;
    int ok = (drawn_front == 1 && lit_front == 1 && !in_behind && off > sizeof(POLY_G3));
    if (msg) {
        snprintf(msg, 128, "drawn=%u lit=%u behind=%d bytes=%u", (unsigned)drawn_front, (unsigned)lit_front, in_behind,
                 (unsigned)off);
    }
    return ok;
}

/*
 * DT-445 (03/11, as referências do usuário): o halo da lanterna. Um losango de brilho (4 triângulos, o meio na cor da
 * lanterna, as pontas pretas) e 2 raios finos (um deitado, 3 vezes mais longo, e um em pé), aditivos, na mão, na frente
 * do personagem. A força vem de quanto o facho aponta para a câmera: de costas para ela some.
 */
static uint32_t halo_losango(int16_t cx, int16_t cy, int32_t rx, int32_t ry, uint8_t r, uint8_t g, uint8_t b, uint32_t *slot,
                             uint8_t *pool, uint32_t *offset) {
    static const int8_t q[5][2] = { { 1, 0 }, { 0, 1 }, { -1, 0 }, { 0, -1 }, { 1, 0 } };
    for (int k = 0; k < 4; k++) {
        POLY_G3 *p = (POLY_G3 *)(pool + *offset);
        setPolyG3(p);
        setSemiTrans(p, 1);
        setXY3(p, cx, cy, cx + q[k][0] * rx, cy + q[k][1] * ry, cx + q[k + 1][0] * rx, cy + q[k + 1][1] * ry);
        setRGB0(p, r, g, b);
        setRGB1(p, 0, 0, 0);
        setRGB2(p, 0, 0, 0);
        addPrim(slot, p);
        *offset += sizeof(POLY_G3);
    }
    return 4;
}

void RoomRender_DrawFlashHalo(uint32_t *ot, uint32_t ot_length, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size) {
    if (!s_flash.on || !ot || *prim_offset + 12u * sizeof(POLY_G3) + sizeof(DR_TPAGE) > pool_size) return;
    const MATRIX *view = RoomRender_View();
    /* a frente da câmera no mundo é a 3a linha da vista: o facho contra ela (negativo = aponta para a câmera) */
    int32_t para = -((s_flash.fx * view->m[2][0] + s_flash.fz * view->m[2][2]) >> 12);
    if (para < 600) return; /* de lado ou de costas para a câmera: sem halo */
    Screen_SetGteMatrix(view);
    SVECTOR v = { (int16_t)(s_flash.x + (s_flash.fx >> 4)), (int16_t)s_flash.y, (int16_t)(s_flash.z + (s_flash.fz >> 4)), 0 };
    int16_t sxy[2];
    long sz;
    uint32_t flag;
    gte_ldv0(&v);
    gte_rtps();
    gte_stflg(&flag);
    if (flag & ((1u << 17) | (1u << 14) | (1u << 13))) return;
    gte_stsxy(sxy);
    gte_stsz(&sz);
    long otz = (sz >> 2) - 4; /* na frente do personagem */
    if (otz <= 0 || otz >= (long)ot_length || sz <= 0) return;
    int32_t raio = 40000 / sz;
    if (raio < 3) raio = 3;
    if (raio > 28) raio = 28;
    uint8_t r = (uint8_t)(s_flash.r * para >> 12), g = (uint8_t)(s_flash.g * para >> 12), b = (uint8_t)(s_flash.b * para >> 12);
    halo_losango(sxy[0], sxy[1], raio, raio, r, g, b, ot + otz, prim_pool, prim_offset);
    halo_losango(sxy[0], sxy[1], raio * 3, 1, r, g, b, ot + otz, prim_pool, prim_offset);
    halo_losango(sxy[0], sxy[1], 1, raio * 2, r >> 1, g >> 1, b >> 1, ot + otz, prim_pool, prim_offset);
    DR_TPAGE *tp = (DR_TPAGE *)(prim_pool + *prim_offset);
    setDrawTPage(tp, 0, 1, getTPage(0, 1, 0, 0));
    addPrim(ot + otz, tp);
    *prim_offset += sizeof(DR_TPAGE);
}

/* ------------------------------------------------------------------ o céu (N1, 11/11/2026) */
/* O degradê atrás de tudo (no fim da tabela de ordem): do alto da tela (sky_top) pelo meio (sky_mid, a 40% do caminho)
 * até o horizonte, que é a cor de fundo (a da neblina): o céu some nela sem emenda. O horizonte é onde a frente da
 * câmera deitada no chão cai na tela. As estrelas são direções fixas do mundo (só a rotação da câmera as move: estão
 * no infinito), sorteadas pela semente da sala na primeira vez que ela é desenhada; cada uma pisca no ritmo dela e
 * some perto do horizonte. Com chuva ou neve o céu fica fechado (sem estrelas). O relâmpago clareia o céu. */
#define SKY_MAX_STARS 96
#define SKY_FADE_PX 24 /* as estrelas somem nos últimos 24 pixels antes do horizonte (a névoa baixa) */
static SVECTOR s_sky_dir[SKY_MAX_STARS];
static uint8_t s_sky_base[SKY_MAX_STARS], s_sky_fase[SKY_MAX_STARS], s_sky_tom[SKY_MAX_STARS];
static const RoomDefinition *s_sky_room;
static uint32_t s_sky_n, s_sky_tick, s_sky_stars_drawn, s_sky_drawn;
static int32_t s_sky_horizon;

uint32_t RoomRender_SkyStarsDrawn(void) { return s_sky_stars_drawn; }
uint32_t RoomRender_SkyDrawn(void) { return s_sky_drawn; }
int32_t RoomRender_SkyHorizon(void) { return s_sky_horizon; }

static void __attribute__((noinline, optimize("Os"))) sky_prepare(const RoomDefinition *r) {
    s_sky_room = r;
    s_sky_n = 0;
    uint32_t n = r->sky_stars > SKY_MAX_STARS ? SKY_MAX_STARS : r->sky_stars;
    uint32_t s = (uint32_t)r->sky_seed * 2654435761u + 0x9E37u;
    for (uint32_t i = 0; i < n; i++) {
        s = s * 1664525u + 1013904223u;
        int32_t az = (int32_t)(s >> 20); /* 0..4095: a volta inteira */
        s = s * 1664525u + 1013904223u;
        int32_t el = 23 + (int32_t)((s >> 16) % 660u); /* de 2 a 60 graus acima do horizonte (4096 = uma volta) */
        int32_t ce = icos(el), se = isin(el);
        s_sky_dir[i].vx = (int16_t)((ce * isin(az)) >> 12);
        s_sky_dir[i].vy = (int16_t)-se; /* y do PS1 para baixo: acima = negativo */
        s_sky_dir[i].vz = (int16_t)((ce * icos(az)) >> 12);
        s = s * 1664525u + 1013904223u;
        s_sky_base[i] = (uint8_t)(((uint32_t)r->sky_bright * (96u + ((s >> 8) & 159u))) >> 8);
        s_sky_fase[i] = (uint8_t)(s >> 24);
        s_sky_tom[i] = (uint8_t)((s >> 4) & 3u);
    }
    s_sky_n = n;
}

static inline uint8_t sky_mix(uint32_t a, uint32_t b, int32_t k) { return (uint8_t)((int32_t)a + ((((int32_t)b - (int32_t)a) * k) >> 8)); }

#include "sky_oot.c"
#include "tentaculo.c"

static uint32_t __attribute__((noinline, optimize("Os"))) sky_draw(const RoomDefinition *r, const MATRIX *v, uint32_t *ot, uint32_t ot_len,
                                                                    uint8_t *pool, uint32_t *off, uint32_t pool_size) {
    s_sky_stars_drawn = 0;
    s_sky_drawn = 0;
    if (!r) return 0;
    if (r->sky_oot_flags != 0u) return SkyOot_Draw(r, v, ot, ot_len, pool, off, pool_size);
    if (!(r->sky_top & 0x01000000u)) return 0;
    if (r != s_sky_room) sky_prepare(r);
    s_sky_tick++;
    /* o horizonte: a frente da câmera deitada (sem o y) levada à câmera; y/z na tela pela distância de projeção */
    int32_t fx = v->m[2][0], fz = v->m[2][2];
    int32_t yc = (v->m[1][0] * fx + v->m[1][2] * fz) >> 12, zc = (v->m[2][0] * fx + v->m[2][2] * fz) >> 12;
    int32_t h = Atmosphere_CurrentH();
    int32_t hy = zc > 64 ? RR_SCREEN_H / 2 + h * yc / zc : RR_SCREEN_H;
    if (hy > RR_SCREEN_H + 64) hy = RR_SCREEN_H + 64;
    s_sky_horizon = hy;
    if (hy <= 0) return 0; /* olhando para o chão: o céu fica fora da tela */
    uint8_t br, bg, bb;
    Atmosphere_GetClearColor(&br, &bg, &bb);
    uint32_t top = r->sky_top, mid = r->sky_mid;
    uint8_t c[3][3] = { { (uint8_t)(top >> 16), (uint8_t)(top >> 8), (uint8_t)top }, { 0, 0, 0 }, { br, bg, bb } };
    for (int k = 0; k < 3; k++) c[1][k] = (mid & 0x01000000u) ? (uint8_t)(mid >> (16 - 8 * k)) : (uint8_t)((c[0][k] + c[2][k]) / 2);
    /* o relâmpago: o céu inteiro puxado para o branco azulado pela força do clarão (a mesma cor da neblina no clarão) */
    int32_t glow = (int32_t)Weather_BoltGlow();
    if (glow) {
        static const uint8_t claro[3] = { 220, 225, 255 };
        for (int j = 0; j < 3; j++)
            for (int k = 0; k < 3; k++) c[j][k] = sky_mix(c[j][k], claro[k], glow * (j == 2 ? 1 : 2) / 3);
    }
    uint32_t *fundo = ot + ot_len - 1;
    /* as estrelas primeiro: na mesma entrada da tabela, o que entra depois é desenhado antes (o degradê fica por baixo) */
    if (r->weather_kind == 0 && Weather_Kind() == 0) {
        for (uint32_t i = 0; i < s_sky_n; i++) {
            const SVECTOR *d = &s_sky_dir[i];
            int32_t z = (v->m[2][0] * d->vx + v->m[2][1] * d->vy + v->m[2][2] * d->vz) >> 12;
            if (z < 256) continue; /* atrás ou de lado demais */
            int32_t x = (v->m[0][0] * d->vx + v->m[0][1] * d->vy + v->m[0][2] * d->vz) >> 12;
            int32_t y = (v->m[1][0] * d->vx + v->m[1][1] * d->vy + v->m[1][2] * d->vz) >> 12;
            int32_t sx = RR_SCREEN_W / 2 + h * x / z, sy = RR_SCREEN_H / 2 + h * y / z;
            if (sx < 0 || sx >= RR_SCREEN_W || sy < 0 || sy >= hy - 2) continue;
            if (*off + sizeof(TILE) > pool_size) break;
            /* o piscar: uma onda em triângulo de 64 passos, na fase e no ritmo de cada estrela (3/4 a 1 do brilho) */
            uint32_t t = (s_sky_tick * (2u + (i & 3u)) + s_sky_fase[i]) & 63u;
            int32_t onda = (int32_t)(t < 32u ? t : 63u - t);
            int32_t b = (s_sky_base[i] * (96 + onda)) >> 7;
            if (sy > hy - SKY_FADE_PX) b = b * (hy - sy) / SKY_FADE_PX;
            if (b < 8) continue;
            uint8_t cr = (uint8_t)b, cg = (uint8_t)b, cb = (uint8_t)b;
            if (s_sky_tom[i] == 0) { /* fria */
                cr = (uint8_t)(b * 3 / 4);
                cg = (uint8_t)(b * 7 / 8);
            } else if (s_sky_tom[i] == 1) { /* quente */
                cb = (uint8_t)(b * 3 / 4);
                cg = (uint8_t)(b * 7 / 8);
            }
            TILE *tl = (TILE *)(pool + *off);
            setTile(tl);
            setXY0(tl, sx, sy);
            setWH(tl, 1, 1);
            setRGB0(tl, cr, cg, cb);
            addPrim(fundo, tl);
            *off += sizeof(TILE);
            s_sky_stars_drawn++;
        }
    }
    /* o degradê: do alto ao meio (40% do caminho) e do meio ao horizonte (que passa da tela quando a câmera olha alto) */
    int32_t ym = hy * 2 / 5, yb = hy < RR_SCREEN_H ? hy : RR_SCREEN_H;
    for (int f = 1; f >= 0; f--) {
        int32_t y0 = f ? ym : 0, y1 = f ? yb : ym;
        if (y1 <= y0 || y0 >= RR_SCREEN_H) continue;
        if (*off + sizeof(POLY_G4) > pool_size) break;
        const uint8_t *a = c[f], *b = c[f + 1];
        uint8_t e[3]; /* a cor no pé da faixa: no horizonte, ou onde a tela acaba antes dele */
        for (int k = 0; k < 3; k++) e[k] = f && hy > yb ? sky_mix(a[k], b[k], (yb - ym) * 256 / (hy - ym)) : b[k];
        POLY_G4 *q = (POLY_G4 *)(pool + *off);
        setPolyG4(q);
        setXY4(q, 0, y0, RR_SCREEN_W, y0, 0, y1, RR_SCREEN_W, y1);
        setRGB0(q, a[0], a[1], a[2]);
        setRGB1(q, a[0], a[1], a[2]);
        setRGB2(q, e[0], e[1], e[2]);
        setRGB3(q, e[0], e[1], e[2]);
        addPrim(fundo, q);
        *off += sizeof(POLY_G4);
        s_sky_drawn++;
    }
    return s_sky_drawn + s_sky_stars_drawn;
}

uint32_t RoomRender_DrawSky(const RoomDefinition *r, const MATRIX *v, uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *off,
                            uint32_t pool_size) {
    return sky_draw(r, v, ot, ot_len, pool, off, pool_size);
}

uint32_t RoomRender_Draw(uint32_t *ot, uint32_t ot_length, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size) {
    s_rejected = 0;
    s_lost = 0;
    s_affine_splits = 0;
    s_affine_orc = RR_AFFINE_ORCAMENTO;
    /* DT-476: o nível do quadro pelo que o anterior pediu (com ele inteiro, todos os triângulos decidem pelo mesmo) */
    s_affine_niveis = s_affine_pedido > RR_AFFINE_ORCAMENTO ? RR_AFFINE_LIVRES : RR_AFFINE_SPLITS;
    s_affine_pedido = 0;
    s_tex_drawn = 0;
    s_tex_far_flat = 0;
    s_culled_chunks = 0;
    s_culled_entities = 0;
    s_reflexo_drawn = 0;
    s_gouraud_drawn = 0;
    s_flash_lit = 0;
    s_flash_spot = 0;
    s_lod_drawn[0] = s_lod_drawn[1] = s_lod_drawn[2] = s_lod_drawn[3] = 0;
    if (!s_room) return 0;
    const MATRIX *view = RoomRender_View();
    uint32_t drawn = 0;
    for (uint32_t i = 0; i < s_piece_count; i++) {
        if (s_pieces[i].cell == ROOM_PIECE_FREE) continue;
        drawn += draw_piece(&s_pieces[i], view, ot, ot_length, prim_pool, prim_offset, pool_size);
    }
    for (uint32_t i = 0; i < s_entity_count; i++) {
        if (s_room->entities[i].item_id && Interaction_Has(s_room->entities[i].item_id)) continue; /* o item já foi pego */
        if (RoomState_Hidden(s_room->id, i)) continue;                                                      /* o script escondeu */
        MATRIX girada;
        const MATRIX *w = RoomRender_EntityWorld(i, &girada);
        const TmdModel *em = &s_entity_model[i];
        if (s_culling) {
            /* esfera do modelo levada ao mundo: centro pela matriz, raio pela maior escala das colunas */
            int32_t x = ((w->m[0][0] * em->center.vx + w->m[0][1] * em->center.vy + w->m[0][2] * em->center.vz) >> 12) + w->t[0];
            int32_t y = ((w->m[1][0] * em->center.vx + w->m[1][1] * em->center.vy + w->m[1][2] * em->center.vz) >> 12) + w->t[1];
            int32_t z = ((w->m[2][0] * em->center.vx + w->m[2][1] * em->center.vy + w->m[2][2] * em->center.vz) >> 12) + w->t[2];
            int32_t smax = 0;
            for (int k = 0; k < 3; k++) {
                int32_t a = w->m[0][k] >> 2, b = w->m[1][k] >> 2, cc = w->m[2][k] >> 2; /* Q10: o quadrado cabe em 32 bits */
                int32_t s = (int32_t)Combat_Isqrt((uint32_t)(a * a + b * b + cc * cc)) << 2;
                if (s > smax) smax = s;
            }
            if (!RoomRender_SphereVisible(view, x, y, z, ((em->radius * smax) >> 12) + 1)) {
                s_culled_entities++;
                continue;
            }
        }
        /* nível de detalhe pela profundidade do centro na câmera (a esfera do recorte é a da malha inteira) */
        int32_t cx = ((w->m[0][0] * em->center.vx + w->m[0][1] * em->center.vy + w->m[0][2] * em->center.vz) >> 12) + w->t[0];
        int32_t cy = ((w->m[1][0] * em->center.vx + w->m[1][1] * em->center.vy + w->m[1][2] * em->center.vz) >> 12) + w->t[1];
        int32_t cz = ((w->m[2][0] * em->center.vx + w->m[2][1] * em->center.vy + w->m[2][2] * em->center.vz) >> 12) + w->t[2];
        int32_t depth = ((view->m[2][0] * cx + view->m[2][1] * cy + view->m[2][2] * cz) >> 12) + view->t[2];
        int level = RoomRender_EntityLodFor(i, depth);
        s_lod_drawn[level]++;
        const TmdModel *lm = level == 0 ? em : &s_entity_lod[i][level - 1];
        drawn += draw_model(lm, w, view, ot, ot_length, prim_pool, prim_offset, pool_size);
        if (s_room->entities[i].reflexo) /* item 60e: o reflexo de metal, somado por cima */
            draw_reflexo(s_room, lm, w, view, s_room->entities[i].reflexo, ot, ot_length, prim_pool, prim_offset, pool_size);
    }
    flash_spot(view, ot, ot_length, prim_pool, prim_offset, pool_size); /* DT-445: a mancha da lanterna no chão */
    /* N1: o céu por último na entrada do fundo da tabela (o chão plano também mora nela; o último posto é o primeiro
     * desenhado): fica atrás de tudo. Fora da conta dos triângulos */
    (void)sky_draw(s_room, view, ot, ot_length, prim_pool, prim_offset, pool_size);
    return drawn;
}

void RoomRender_ShadeForTest(const RoomLight *light, const uint8_t rgb[3], int32_t d, CVECTOR *out) {
    /* a mesma ctx_light do desenho, com a luz dada e o cosseno pronto */
    DrawCtx c;
    memset(&c, 0, sizeof(c));
    SVECTOR n = { 0, 0, 4096, 0 };
    c.normal = &n;
    c.light[2] = d;
    c.rgb = rgb;
    for (int k = 0; k < 3; k++) {
        c.amb[k] = light->ambient[k];
        c.col[k] = light->color[k];
    }
    c.gray_light = light->ambient[0] == light->ambient[1] && light->ambient[1] == light->ambient[2] &&
                   light->color[0] == light->color[1] && light->color[1] == light->color[2];
    ctx_light(&c);
    *out = c.lit;
}

void RoomRender_ShadeAtForTest(const RoomLight *light, const uint8_t rgb[3], const SVECTOR *point, const SVECTOR *n, CVECTOR *out) {
    /* a mesma shade_at da luz pronta do cenário (luz da sala pela normal e os postes pela distância até o ponto) */
    static uint32_t inv[ROOM_MAX_POINT_LIGHTS];
    DrawCtx c;
    memset(&c, 0, sizeof(c));
    point_inv(light, inv);
    c.normal = n;
    c.light[0] = light->dir[0];
    c.light[1] = light->dir[1];
    c.light[2] = light->dir[2];
    c.rgb = rgb;
    for (int k = 0; k < 3; k++) {
        c.amb[k] = light->ambient[k];
        c.col[k] = light->color[k];
    }
    c.gray_light = light->ambient[0] == light->ambient[1] && light->ambient[1] == light->ambient[2] &&
                   light->color[0] == light->color[1] && light->color[1] == light->color[2];
    c.room = light;
    c.inv = inv;
    uint8_t mask = (uint8_t)((1u << (light->point_count < ROOM_MAX_POINT_LIGHTS ? light->point_count : ROOM_MAX_POINT_LIGHTS)) - 1u);
    shade_at(&c, mask, point->vx, point->vy, point->vz, out);
}

/*
 * A2: a cor de um canto com a luz assada do PC: a cor de base x o byte do canto (/128, até 255) e, por cima, só as
 * lâmpadas que o PC não assou (as "ligáveis", em mask), pela distância até o canto, como a shade_at.
 */
static void luz_corner(const DrawCtx *c, const uint8_t f[3], uint8_t mask, const SVECTOR *v, CVECTOR *out) {
    int32_t add[3] = { 0, 0, 0 };
    if (mask) point_sum(c->room, c->inv, mask, v->vx, v->vy, v->vz, c->normal, add);
    for (int k = 0; k < 3; k++) {
        int32_t x = ((int32_t)c->rgb[k] * f[k]) >> 7;
        x += (c->rgb[k] * add[k]) >> 12;
        (&out->r)[k] = (uint8_t)(x > 255 ? 255 : x);
    }
}

/* calcula a cor de cada primitiva do cenário com a luz da sala (a mesma ctx_light do desenho) e guarda na arena */
static void lit_cache_build(RoomPiece *pc, uint8_t *mem, uint32_t size) {
    const RoomDefinition *room = s_room;
    const TmdModel *m = &pc->model;
    uint32_t need = m->prim_count * 3 * sizeof(CVECTOR);
    pc->lit = NULL;
    if (need > size || ((uintptr_t)mem & 3) || pc->chunk_first + pc->chunk_count > ROOM_MAX_CHUNKS) {
        printf("PS1ENGINE:ROOM aviso: sem espaco para a luz pronta da sala %u (calcula a cada quadro)\n", (unsigned)room->id);
        return;
    }
    pc->lit_mem = mem;
    pc->lit_cap = size;
    CVECTOR *cache = (CVECTOR *)mem;
    DrawCtx c;
    memset(&c, 0, sizeof(c));
    light_local(NULL, c.light);
    ctx_room_light(&c);
    c.point_mask = s_all_points;
    const uint8_t *p = m->prims;
    const uint8_t *ao = s_ao_enabled ? m->ao : NULL;
    const int8_t *sm = s_smooth_enabled ? m->smooth : NULL;
    const uint8_t *luz = s_luz_enabled ? m->luz : NULL;
    uint8_t vivas = (uint8_t)(s_all_points & ~s_baked_points); /* as lâmpadas que o console ainda acende */
    uint32_t off = 0, k = pc->chunk_first, kend = (uint32_t)pc->chunk_first + pc->chunk_count;
    for (uint32_t i = 0; i < m->prim_count; i++) {
        while (k < kend && room->chunks[k].prim_offset == off) s_chunk_first[k++] = (uint16_t)i;
        uint32_t ilen = p[1];
        CVECTOR *k3 = &cache[i * 3];
        memset(k3, 0, 3 * sizeof(CVECTOR));
        const SVECTOR *v[3] = { NULL, NULL, NULL };
        if ((p[3] & 0xFC) == 0x20 && ilen == 3) {
            c.normal = &m->normals[rd16(p + 8)];
            c.rgb = p + 4;
            v[0] = &m->verts[rd16(p + 10)];
            v[1] = &m->verts[rd16(p + 12)];
            v[2] = &m->verts[rd16(p + 14)];
        } else if ((p[3] & 0xFC) == 0x24 && ilen == 5) {
            c.normal = &m->normals[rd16(p + 16)];
            c.rgb = s_gray128;
            v[0] = &m->verts[rd16(p + 18)];
            v[1] = &m->verts[rd16(p + 20)];
            v[2] = &m->verts[rd16(p + 22)];
        }
        if (v[0] && luz) {
            /* A2: a luz assada no PC (sombras, rebatimento e oclusão já dentro); só as lâmpadas ligáveis por cima */
            for (int j = 0; j < 3; j++) luz_corner(&c, luz + i * 9u + (uint32_t)j * 3u, vivas, v[j], &k3[j]);
            s_luz_corners += 3;
        } else if (v[0]) {
            /* a cor em cada vértice (os postes pela distância até o vértice); a GPU faz o degradê entre elas */
            int lit = 0;
            if (sm) {
                /* item 60d: cada canto com a normal suave dele; a GPU faz o degradê e a luz passa para a face vizinha */
                const SVECTOR *face = c.normal;
                SVECTOR sn;
                for (int j = 0; j < 3; j++) {
                    smooth_normal(sm, i, j, &sn);
                    c.normal = &sn;
                    lit |= shade_at(&c, s_all_points, v[j]->vx, v[j]->vy, v[j]->vz, &k3[j]);
                }
                c.normal = face;
                s_smooth_corners += 3;
            } else {
                for (int j = 0; j < 3; j++) lit |= shade_at(&c, s_all_points, v[j]->vx, v[j]->vy, v[j]->vz, &k3[j]);
            }
            s_point_lit += (uint32_t)lit;
            if (ao) {
                /* a oclusão de ambiente e o rebote de cor (item 52a), já calculados no PC: uma multiplicação por vértice */
                const uint8_t *f = ao + i * 9u;
                for (int j = 0; j < 3; j++, f += 3) {
                    if ((f[0] & f[1] & f[2]) == 128u) continue;
                    k3[j].r = RoomRender_AoApply(k3[j].r, f[0]);
                    k3[j].g = RoomRender_AoApply(k3[j].g, f[1]);
                    k3[j].b = RoomRender_AoApply(k3[j].b, f[2]);
                    s_ao_corners++;
                }
            }
        }
        off += 4 + ilen * 4;
        p += 4 + ilen * 4;
    }
    pc->lit = cache;
}

/* CAMZONETEST (item 6): uma sala de mentira com dois gatilhos, o 0 de x -2048 a 0 e o 1 de x -512 a 2048 (sobrepostos
 * de -512 a 0). Fora de todos: a câmera da sala; no 0: a dele; andando para o 1 pela sobreposição: fica a 0 até sair
 * dela; no 1: a dele; fora de tudo de novo: fica a 1 (a última). */
void RoomRender_CameraZoneSelfTest(void) {
    static RoomCamZone zones[2];
    static RoomDefinition fake;
    static MATRIX cam_room;
    memset(zones, 0, sizeof(zones));
    memset(&fake, 0, sizeof(fake));
    zones[0].x0 = -2048; zones[0].z0 = -1024; zones[0].x1 = 0;    zones[0].z1 = 1024;
    zones[1].x0 = -512;  zones[1].z0 = -1024; zones[1].x1 = 2048; zones[1].z1 = 1024;
    zones[0].view.t[2] = 1000;
    zones[1].view.t[2] = 2000;
    cam_room.t[2] = 3000;
    fake.camera = &cam_room;
    fake.cam_zone_count = 2;
    fake.cam_zones = zones;
    const RoomDefinition *antes = s_room;
    const MATRIX *ov = s_view_override;
    const MATRIX *zv = s_zone_view;
    int zi = s_zone_idx;
    s_room = &fake;
    s_view_override = NULL;
    s_zone_view = NULL;
    s_zone_idx = -1;
    int a = RoomRender_CameraZone(0, 5000);            /* fora: a da sala */
    int32_t va = RoomRender_View()->t[2];
    int b = RoomRender_CameraZone(-1500, 0);           /* no 0 */
    int c = RoomRender_CameraZone(-256, 0);            /* na sobreposição vindo do 0: fica o 0 */
    int d = RoomRender_CameraZone(1000, 0);            /* no 1 */
    int e = RoomRender_CameraZone(5000, 5000);         /* fora: fica o 1 */
    int32_t ve = RoomRender_View()->t[2];
    int ok = a == -1 && va == 3000 && b == 0 && c == 0 && d == 1 && e == 1 && ve == 2000;
    s_room = antes;
    s_view_override = ov;
    s_zone_view = zv;
    s_zone_idx = zi;
    printf(ok ? "PS1ENGINE:CAMZONETEST OK zonas=%d,%d,%d,%d,%d vistas=%d,%d\n" : "PS1ENGINE:CAMZONETEST FAIL zonas=%d,%d,%d,%d,%d vistas=%d,%d\n",
           a, b, c, d, e, (int)va, (int)ve);
}

/*
 * SMOOTHTEST (item 60d): um TMD feito aqui, como o PC grava: dois triângulos lisos dobrados na aresta x = 0 (um telhado
 * de 30 graus para cada lado) e o bloco "SMN1" com a normal suave nos cantos da aresta (a média das duas faces, a
 * vertical) e a da face nos cantos de fora. Confere: o Tmd_Bind acha o bloco; sem o bloco a luz dos dois lados da
 * aresta é diferente (o degrau); com ele, os cantos da aresta têm a mesma cor nos dois triângulos.
 */
static TmdModel s_smooth_tmd; /* o TMD do SMOOTHTEST (o REFLEXOTEST desenha ele) */

/*
 * LUZTEST (A2, 26/10): um TMD feito à mão (1 triângulo liso, cor 128/100/50) com o bloco LUZ1 logo depois (sem os
 * blocos AOC1 e SMN1) e uma sala de mentira com duas lâmpadas iguais em cima do triângulo: a 1ª marcada como assada
 * (flags 1), a 2ª ligável. A cor de cada canto tem de ser a cor de base x o byte do PC (/128, até 255) mais só a 2ª
 * lâmpada; sem o bloco (o mesmo TMD cortado antes dele), Tmd_Bind deixa luz = NULL.
 */
/*
 * PROBETEST (A4, 26/10): uma sala de mentira com a grade de 2 x 2 sondas a cada 1 m: no canto vale o ponto, no meio a
 * média dos 4, fora da grade a borda; e o sol do ponto (0..128) sai junto.
 */
int RoomRender_ProbeSelfTest(char *msg) {
    static const uint8_t g[16] __attribute__((aligned(4))) = { 0, 0, 0, 0, 128, 128, 128, 128, 64, 0, 0, 128, 255, 255, 255, 0 };
    static RoomDefinition room;
    memset(&room, 0, sizeof(room));
    room.probes = g;
    room.probe_x0 = 0;
    room.probe_z0 = 0;
    room.probe_step = 1024;
    room.probe_nx = 2;
    room.probe_nz = 2;
    int32_t a0[3] = { 0 }, a1[3] = { 0 }, a2[3] = { 0 }, a3[3] = { 0 }, s0 = 0, s1 = 0, s2 = 0, s3 = 0;
    int ok = RoomRender_ProbeLight(&room, 0, 0, a0, &s0) && RoomRender_ProbeLight(&room, 512, 512, a1, &s1) &&
             RoomRender_ProbeLight(&room, 4000, 4000, a2, &s2) && RoomRender_ProbeLight(&room, -500, 1024, a3, &s3);
    /* o meio: R = (0 + 128 + 64 + 255) / 4 = 111 (x 32 = 3552); o sol (0 + 128 + 128 + 0) / 4 = 64 */
    ok = ok && a0[0] == 0 && s0 == 0 && a1[0] >= 3520 && a1[0] <= 3584 && s1 >= 63 && s1 <= 64 && a2[0] == 255 * 32 && s2 == 0 &&
         a3[0] == 64 * 32 && s3 == 128;
    room.probes = NULL;
    int none = !RoomRender_ProbeLight(&room, 0, 0, a0, &s0);
    if (msg)
        sprintf(msg, "canto %d, meio %d (sol %d), fora %d, borda %d (sol %d); sem sondas %d", (int)a0[0], (int)a1[0], (int)s1, (int)a2[0],
                (int)a3[0], (int)s3, none);
    return ok && none;
}

int RoomRender_LuzSelfTest(char *msg) {
    static uint32_t buf[48];
    uint8_t *d = (uint8_t *)buf;
    memset(buf, 0, sizeof(buf));
    d[0] = 0x41; d[8] = 1;
    uint8_t *obj = d + 12;
    const uint32_t prim_top = 28, vert_top = 28 + 16, norm_top = 28 + 16 + 24;
    uint32_t tab[6] = { vert_top, 3, norm_top, 1, prim_top, 1 };
    for (int k = 0; k < 6; k++) { obj[k * 4] = (uint8_t)tab[k]; obj[k * 4 + 1] = (uint8_t)(tab[k] >> 8); }
    uint8_t *p = obj + prim_top;
    p[0] = 4; p[1] = 3; p[3] = 0x20; p[4] = 128; p[5] = 100; p[6] = 50; p[7] = 0x20;
    p[8] = 0; p[10] = 0; p[12] = 1; p[14] = 2;
    SVECTOR *v = (SVECTOR *)(obj + vert_top);
    v[0].vx = -512; v[0].vz = -512;
    v[1].vx = 512;  v[1].vz = -512;
    v[2].vx = 0;    v[2].vz = 512;
    SVECTOR *n = (SVECTOR *)(obj + norm_top);
    n[0].vy = -4096; /* para cima */
    uint8_t *b = obj + norm_top + 8;
    b[0] = 'L'; b[1] = 'U'; b[2] = 'Z'; b[3] = '1'; b[4] = 1;
    static const uint8_t fat[9] = { 200, 128, 64, 128, 128, 128, 255, 255, 255 };
    memcpy(b + 8, fat, 9);
    uint32_t size = (uint32_t)(b - d) + 8u + 12u;
    TmdModel m, m2;
    int bound = Tmd_Bind(&m, d, size) && m.luz != NULL && m.ao == NULL && m.smooth == NULL;
    int bound_plain = Tmd_Bind(&m2, d, (uint32_t)(b - d)) && m2.luz == NULL;

    RoomLight light;
    memset(&light, 0, sizeof(light));
    light.point_count = 2;
    for (int i = 0; i < 2; i++) {
        light.points[i].pos[1] = -1024; /* 1 m acima do centro */
        light.points[i].radius = 4096;
        for (int k = 0; k < 3; k++) light.points[i].color[k] = 2048;
    }
    light.points[0].flags = 1;
    static uint32_t inv[ROOM_MAX_POINT_LIGHTS];
    point_inv(&light, inv);
    DrawCtx c;
    memset(&c, 0, sizeof(c));
    c.room = &light;
    c.inv = inv;
    c.normal = &n[0];
    c.rgb = p + 4;
    uint8_t baked = 0;
    for (int i = 0; i < 2; i++) if (light.points[i].flags & 1u) baked |= (uint8_t)(1u << i);
    uint8_t vivas = (uint8_t)(3u & ~baked);
    int ok = bound && bound_plain && vivas == 2u;
    CVECTOR out[3];
    unsigned diff = 0;
    for (int j = 0; j < 3 && m.luz; j++) {
        luz_corner(&c, m.luz + j * 3, vivas, &v[j], &out[j]);
        /* o esperado, à parte: a base x o byte e a 2ª lâmpada sozinha (a mesma queda da point_att) */
        int32_t add[3] = { 0, 0, 0 };
        point_sum(&light, inv, 2u, v[j].vx, v[j].vy, v[j].vz, &n[0], add);
        for (int k = 0; k < 3; k++) {
            int32_t e = ((int32_t)p[4 + k] * fat[j * 3 + k]) >> 7;
            e += (p[4 + k] * add[k]) >> 12;
            if (e > 255) e = 255;
            if ((&out[j].r)[k] != e) diff++;
        }
        if (add[0] <= 0) ok = 0; /* a lâmpada ligável tem de alcançar o canto */
    }
    ok = ok && diff == 0 && out[0].r > out[1].r && out[2].r == 255;
    if (msg)
        sprintf(msg, "bloco lido %d (sem bloco %d); cantos %d/%d/%d, %d/%d/%d, %d/%d/%d; diferencas %u; so a lampada ligavel somou",
                bound, bound_plain, out[0].r, out[0].g, out[0].b, out[1].r, out[1].g, out[1].b, out[2].r, out[2].g, out[2].b, diff);
    return ok;
}

int RoomRender_SmoothSelfTest(char *msg) {
    static uint32_t buf[64];
    uint8_t *d = (uint8_t *)buf;
    memset(buf, 0, sizeof(buf));
    /* cabeçalho: id 0x41, flags 0 (offsets a partir da tabela de objetos), 1 objeto */
    d[0] = 0x41; d[8] = 1;
    uint8_t *obj = d + 12;
    const uint32_t prim_top = 28, vert_top = 28 + 32, norm_top = 28 + 32 + 32;
    uint32_t tab[6] = { vert_top, 4, norm_top, 2, prim_top, 2 };
    for (int k = 0; k < 6; k++) { obj[k * 4] = (uint8_t)tab[k]; obj[k * 4 + 1] = (uint8_t)(tab[k] >> 8); }
    /* as primitivas F3: olen 4, ilen 3, flag 0, modo 0x20, cor 128, normal, 3 vértices */
    static const uint16_t idx[2][4] = { { 0, 0, 1, 2 }, { 1, 0, 3, 1 } };
    for (int t = 0; t < 2; t++) {
        uint8_t *p = obj + prim_top + t * 16;
        p[0] = 4; p[1] = 3; p[3] = 0x20; p[4] = p[5] = p[6] = 128; p[7] = 0x20;
        for (int k = 0; k < 4; k++) { p[8 + k * 2] = (uint8_t)idx[t][k]; p[9 + k * 2] = 0; }
    }
    /* vértices (Y para baixo): a aresta de (0,-500,-500) a (0,-500,500), as abas descendo para x = +-866 */
    SVECTOR *v = (SVECTOR *)(obj + vert_top);
    v[0].vx = 0;    v[0].vy = -500; v[0].vz = -500;
    v[1].vx = 0;    v[1].vy = -500; v[1].vz = 500;
    v[2].vx = 866;  v[2].vy = 0;    v[2].vz = -500;
    v[3].vx = -866; v[3].vy = 0;    v[3].vz = -500;
    /* as normais das faces (Q12): para cima (-Y) e inclinadas 30 graus para cada lado */
    SVECTOR *n = (SVECTOR *)(obj + norm_top);
    n[0].vx = 2048;  n[0].vy = -3547;
    n[1].vx = -2048; n[1].vy = -3547;
    /* o bloco SMN1: canto na aresta = (0, -127, 0); canto de fora = a da face (x 127 / 4096) */
    uint8_t *b = obj + norm_top + 16;
    b[0] = 'S'; b[1] = 'M'; b[2] = 'N'; b[3] = '1'; b[4] = 2;
    int8_t *sn = (int8_t *)(b + 8);
    static const uint16_t corner[2][3] = { { 0, 1, 2 }, { 0, 3, 1 } }; /* os vértices de cada canto */
    for (int t = 0; t < 2; t++) {
        for (int j = 0; j < 3; j++) {
            int8_t *q = sn + t * 9 + j * 3;
            if (corner[t][j] <= 1) { q[0] = 0; q[1] = -127; q[2] = 0; }
            else { q[0] = (int8_t)(n[t].vx * 127 / 4096); q[1] = (int8_t)(n[t].vy * 127 / 4096); q[2] = 0; }
        }
    }
    uint32_t size = (uint32_t)(b - d) + 8u + 20u;
    TmdModel m;
    int bound = Tmd_Bind(&m, d, size) && m.smooth != NULL;
    s_smooth_tmd = m;
    TmdModel m2;
    int bound_plain = Tmd_Bind(&m2, d, (uint32_t)(b - d)) && m2.smooth == NULL; /* sem o bloco: NULL */
    /* a luz de cima e de lado (vinda de +X): a aba da direita (+X) é mais clara que a da esquerda */
    RoomLight light;
    memset(&light, 0, sizeof(light));
    for (int k = 0; k < 3; k++) { light.ambient[k] = 1024; light.color[k] = 3072; /* Q12 */ }
    light.dir[0] = 2896; light.dir[1] = -2896; light.dir[2] = 0;
    static const uint8_t rgb[3] = { 128, 128, 128 };
    CVECTOR flat[2], smooth[2];
    for (int t = 0; t < 2; t++) {
        /* o canto do vértice 0 (o primeiro de cada triângulo, na aresta) */
        RoomRender_ShadeAtForTest(&light, rgb, &v[0], &n[t], &flat[t]);
        SVECTOR s;
        smooth_normal(m.smooth ? m.smooth : sn, (uint32_t)t, 0, &s);
        RoomRender_ShadeAtForTest(&light, rgb, &v[0], &s, &smooth[t]);
    }
    int step = flat[0].r != flat[1].r;
    int same = smooth[0].r == smooth[1].r && smooth[0].g == smooth[1].g && smooth[0].b == smooth[1].b;
    int ok = bound && bound_plain && step && same;
    if (msg)
        sprintf(msg, "bloco lido %d (sem bloco %d); aresta sem suavizar %u x %u, suavizada %u x %u",
                bound, bound_plain, (unsigned)flat[0].r, (unsigned)flat[1].r, (unsigned)smooth[0].r, (unsigned)smooth[1].r);
    return ok;
}

/*
 * REFLEXOTEST (item 60e): a UV do reflexo e a 2ª passada.
 *   - a conta: a normal vista de frente lê o meio da textura (32, 32); para a direita, a direita (63); para cima, o
 *     alto (1);
 *   - o TMD do SMOOTHTEST (as normais suaves no bloco) desenhado de frente com uma sala de mentira com a textura de
 *     reflexo: as duas faces saem como FT3 somadas (semitransparente, ABR 1), na página e na paleta da sala, com o
 *     canto da aresta (a normal de frente) no meio da textura.
 */
int RoomRender_ReflexoSelfTest(char *msg) {
    MATRIX id;
    memset(&id, 0, sizeof(id));
    id.m[0][0] = id.m[1][1] = id.m[2][2] = 4096;
    SVECTOR front = { 0, 0, -4096, 0 }, right = { 4096, 0, 0, 0 }, up = { 0, -4096, 0, 0 };
    uint8_t fu, fv, ru, rv, uu, uv;
    reflexo_uv(&id, &front, &fu, &fv);
    reflexo_uv(&id, &right, &ru, &rv);
    reflexo_uv(&id, &up, &uu, &uv);
    int math = fu == 32 && fv == 32 && ru == 63 && rv == 32 && uu == 32 && uv == 1;
    /* o TMD do SMOOTHTEST: o telhado com a normal da aresta para cima (-Y) */
    char tmp[160];
    RoomRender_SmoothSelfTest(tmp);
    int built = s_smooth_tmd.smooth != NULL; /* o SMOOTHTEST deixa o modelo dele aqui */
    /* a vista: o modelo girado 90 graus em X (o -Y dele vira o -Z da vista, de frente para a câmera) e espelhado em X
     * (a volta dos triângulos fica a da frente), a 3 m */
    MATRIX world, view;
    memset(&world, 0, sizeof(world));
    world.m[0][0] = -4096;
    world.m[1][2] = -4096;
    world.m[2][1] = 4096;
    memset(&view, 0, sizeof(view));
    view.m[0][0] = view.m[1][1] = view.m[2][2] = 4096;
    view.t[2] = 3000;
    static RoomDefinition fake;
    memset(&fake, 0, sizeof(fake));
    fake.refl_on = 1;
    fake.refl_tpage = 0x0045; /* uma página qualquer com ABR 2 (o desenho tem de trocar para 1) */
    fake.refl_clut = 0x7801;
    fake.refl_u = 64;
    fake.refl_v = 0;
    uint32_t *ot = g_SelfTestOt; /* a profundidade da GTE (ZSF3) do jogo cabe em 1024 a 3 m (03/11: a OT comum) */
    static uint8_t pool[4 * sizeof(POLY_FT3)];
    ClearOTagR(ot, 1024);
    uint32_t off = 0;
    uint32_t n = built ? draw_reflexo(&fake, &s_smooth_tmd, &world, &view, 255, ot, 1024, pool, &off, sizeof(pool)) : 0;
    const POLY_FT3 *t = (const POLY_FT3 *)pool;
    int prim = n == 2 && (t->code & 2) && (t->tpage & 0x60) == 0x20 && (t->tpage & 0x1F) == 0x05 && t->clut == 0x7801 &&
               t->r0 == 127 && t->u0 == 64 + 32 && t->v0 == 32;
    int ok = math && built && prim;
    if (msg)
        sprintf(msg, "conta %d (frente %u,%u direita %u,%u cima %u,%u); %u faces somadas, pagina %04x, canto da aresta %u,%u",
                math, fu, fv, ru, rv, uu, uv, (unsigned)n, (unsigned)(n ? t->tpage : 0), (unsigned)(n ? t->u0 : 0), (unsigned)(n ? t->v0 : 0));
    return ok;
}

/*
 * SEMITRANSTEST (DT-421): um TMD de um triângulo liso misturado (o bit ABE, o modo 1 = soma nos bits 4-5 da flag) e
 * vermelho, desenhado pelo caminho de desenho do jogo numa área fora da tela (VRAM 704,400, 16x16) com o fundo azul:
 * misturado, o pixel do meio tem o vermelho do triângulo e o azul do fundo (B + F); o mesmo triângulo opaco apaga o
 * azul. Confere também o código da primitiva (o bit da mistura) e o DR_TPAGE com o modo.
 */
int RoomRender_SemiSelfTest(char *msg) {
    static uint32_t buf[32];
    memset(buf, 0, sizeof(buf));
    uint8_t *d = (uint8_t *)buf;
    d[0] = 0x41; d[8] = 1;
    uint8_t *obj = d + 12;
    const uint32_t prim_top = 28, vert_top = 28 + 16, norm_top = 28 + 16 + 24;
    uint32_t tab[6] = { vert_top, 3, norm_top, 1, prim_top, 1 };
    for (int k = 0; k < 6; k++) { obj[k * 4] = (uint8_t)tab[k]; obj[k * 4 + 1] = (uint8_t)(tab[k] >> 8); }
    uint8_t *p = obj + prim_top;
    p[0] = 4; p[1] = 3; p[2] = 1 << 4; p[3] = 0x22; p[4] = 200; p[5] = 0; p[6] = 0; p[7] = 0x22;
    p[10] = 0; p[12] = 1; p[14] = 2; /* normal 0, vértices 0 1 2 */
    SVECTOR *v = (SVECTOR *)(obj + vert_top);
    v[0].vx = -60; v[0].vy = -60; v[1].vx = 0; v[1].vy = 60; v[2].vx = 60; v[2].vy = -60;
    SVECTOR *n = (SVECTOR *)(obj + norm_top);
    n[0].vz = -4096;
    TmdModel m;
    int bound = Tmd_Bind(&m, d, (uint32_t)(norm_top + 8 + 12));
    MATRIX mv;
    memset(&mv, 0, sizeof(mv));
    mv.m[0][0] = mv.m[1][1] = mv.m[2][2] = 4096;
    mv.t[2] = 1000;
    uint32_t *ot = g_SelfTestOt; /* 03/11: a OT comum aos autotestes */
    static uint8_t pool[256] __attribute__((aligned(4)));
    static uint32_t readback[16 * 16 / 2] __attribute__((aligned(4)));
    int blue[2] = { -1, -1 }, red[2] = { -1, -1 }, code = 0, dr = 0, cx = 0, cy = 0, cheio = 1;
    /* passes 2 e 3 (P06): o pool quase cheio. Com 1 byte a menos que a reserva do draw_tri nada sai; com a reserva exata,
     * sai o triângulo misturado com o DR_TPAGE. Nunca um misturado sem o modo dele. */
    for (int pass = 0; pass < 4 && bound; pass++) {
        Screen_SetGteMatrix(&mv);
        DrawCtx c;
        memset(&c, 0, sizeof(c));
        uint32_t off = 0;
        c.ot = ot;
        c.ot_length = 1024;
        c.pool = pool;
        c.offset = &off;
        c.pool_size = pass == 2 ? sizeof(POLY_GT3) - 1u : pass == 3 ? sizeof(POLY_GT3) : sizeof(pool);
        c.lit.r = 200;
        c.lit_ready = 1;
        c.normal = &m.normals[0];
        c.rgb = p + 4;
        c.tv[0] = &v[0]; c.tv[1] = &v[1]; c.tv[2] = &v[2];
        c.semi = pass != 1;
        c.semi_abr = (uint8_t)((p[2] >> 4) & 3);
        ClearOTagR(ot, 1024);
        draw_tri(&c, &v[0], &v[1], &v[2], NULL, NULL, 0);
        const POLY_F3 *tri = (const POLY_F3 *)pool;
        if (pass == 2) {
            if (off != 0) cheio = 0;
            continue;
        }
        if (pass == 3) {
            if (off != sizeof(POLY_F3) + sizeof(DR_TPAGE) || !(tri->code & 2)) cheio = 0;
            continue;
        }
        if (pass == 0) {
            code = (tri->code & 2) != 0;
            dr = off == sizeof(POLY_F3) + sizeof(DR_TPAGE);
        }
        /* o centro do triângulo projetado (lido da primitiva) cai no meio da área de 16x16 */
        cx = (tri->x0 + tri->x1 + tri->x2) / 3;
        cy = (tri->y0 + tri->y1 + tri->y2) / 3;
        DRAWENV env;
        SetDefDrawEnv(&env, 704, 400, 16, 16);
        env.ofs[0] = (int16_t)(8 - cx); /* o deslocamento é a partir do canto da área (clip + ofs, psxgpu_env.c) */
        env.ofs[1] = (int16_t)(8 - cy);
        env.isbg = 1;
        setRGB0(&env, 0, 0, 160);
        env.dtd = 0;
        DrawOTagEnv(ot + 1023, &env);
        DrawSync(0);
        RECT rr = { 704, 400, 16, 16 };
        StoreImage(&rr, readback);
        DrawSync(0);
        uint16_t px = ((const uint16_t *)readback)[8 * 16 + 8];
        red[pass] = px & 31;
        blue[pass] = (px >> 10) & 31;
    }
    /* 5 bits: o fundo azul 160 >> 3 = 20 */
    int ok = bound && code && dr && red[0] > 0 && blue[0] >= 18 && red[1] > 0 && blue[1] == 0 && cheio;
    if (msg)
        sprintf(msg, "TMD %d; primitiva com o bit da mistura %d e o modo no DR_TPAGE %d; no centro (%d, %d): misturado vermelho %d azul %d, opaco vermelho %d azul %d (5 bits); pool quase cheio %s",
                bound, code, dr, cx, cy, red[0], blue[0], red[1], blue[1], cheio ? "ok" : "ERRADO"); /* cabe nos 200 do main.c */
    return ok;
}
