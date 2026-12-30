/**
 * ==============================================================================
 * PS1 ENGINE - COLISÃO COM O CENÁRIO (ver include/collision.h)
 * ==============================================================================
 */

#include "collision.h"
#include <string.h>
#include "interaction.h"
#include "room_state.h" /* a caixa da entidade que o script escondeu some com ela (22/10) */
#include <stdio.h>

/* CP3: a física que vale agora (collision.h); Param_Sala troca na entrada da sala */
int32_t g_FisDegrau = STEP_UP_PADRAO, g_FisSubida = STEP_RISE_PADRAO, g_FisGravidade = GRAVITY_PADRAO, g_FisQuedaMax = FALL_MAX_PADRAO,
        g_FisPulo = JUMP_SPEED_PADRAO, g_FisPermitirPulo = 1, g_FisImpedirQuedaBorda = 0, g_FisAlturaDanoQueda = 0;

#define BODY_HEIGHT 1843 /* 1,8 m: a faixa do corpo que as caixas ocupam */
#define RAMPA_COLA  160  /* F23: a descida por quadro que, na rampa, ainda é andar (não queda) */
#define DEGRAU_COLA 51   /* F23: fora da rampa, a descida que ainda é andar (5 cm: o pé da rampa) */

uint32_t Collision_Isqrt(uint32_t v) {
    uint32_t root = 0, bit = 1u << 30;
    while (bit > v) bit >>= 2;
    while (bit != 0) {
        if (v >= root + bit) {
            v -= root + bit;
            root = (root >> 1) + bit;
        } else {
            root >>= 1;
        }
        bit >>= 2;
    }
    return root;
}

static int32_t clamp32(int32_t v, int32_t lo, int32_t hi) { return v < lo ? lo : (v > hi ? hi : v); }

/* ------------------------------------------------------------------ as formas (KR3, 21/11/2026) */

/* Só no jogo que usa as formas: o Core põe o PS1_COLISAO_FORMAS no world_rooms.h quando uma sala tem círculo ou linha
 * (o KR4); sem elas o jogo não gasta nada (as contas custavam ~1,8 KB e a rodada do editor de personagem passou do limite
 * da pilha, 21/11). O teste do PC (PS1_HOST_TESTE) liga sempre. */
#if defined(PS1_HOST_TESTE) && !defined(PS1_COLISAO_FORMAS)
#define PS1_COLISAO_FORMAS 1
#endif
#ifdef PS1_COLISAO_FORMAS

/* O ponto da forma mais perto de (px, pz) e a folga em volta dela (o raio do círculo, a espessura da linha). */
static void forma_perto(const RoomCollider *b, int32_t px, int32_t pz, int32_t *cx, int32_t *cz, int32_t *folga) {
    if (b->item_id == COLLIDER_FORMA_CIRCULO) {
        *cx = (b->x0 + b->x1) / 2;
        *cz = (b->z0 + b->z1) / 2;
        *folga = (b->x1 - b->x0) / 2;
        return;
    }
    int32_t ax = b->x0, bx = b->x1, az = b->item_id == COLLIDER_FORMA_LINHA ? b->z0 : b->z1, bz = b->item_id == COLLIDER_FORMA_LINHA ? b->z1 : b->z0;
    int64_t dx = bx - ax, dz = bz - az, l2 = dx * dx + dz * dz;
    int64_t t = l2 > 0 ? ((int64_t)(px - ax) * dx + (int64_t)(pz - az) * dz) * 4096 / l2 : 0;
    t = t < 0 ? 0 : (t > 4096 ? 4096 : t);
    *cx = ax + (int32_t)(dx * t / 4096);
    *cz = az + (int32_t)(dz * t / 4096);
    *folga = COLLIDER_LINHA_ESPESSURA;
}

/* empurra (px, pz) para fora da forma: a distância do ponto mais perto tem de ser o raio + a folga */
static int forma_push(const RoomCollider *b, int32_t *ppx, int32_t *ppz, int32_t radius) {
    int32_t cx, cz, folga;
    forma_perto(b, *ppx, *ppz, &cx, &cz, &folga);
    int32_t lim = radius + folga;
    int64_t dx = *ppx - cx, dz = *ppz - cz, d2 = dx * dx + dz * dz;
    if (d2 >= (int64_t)lim * lim) return 0;
    int32_t d = (int32_t)Collision_Isqrt((uint32_t)d2);
    if (d == 0) { /* em cima da forma: sai para +x */
        dx = 1;
        dz = 0;
        d = 1;
    }
    *ppx = cx + (int32_t)(dx * lim / d);
    *ppz = cz + (int32_t)(dz * lim / d);
    return 1;
}

static int forma_penetra(const RoomCollider *b, int32_t x, int32_t z, int32_t r) {
    int32_t cx, cz, folga;
    forma_perto(b, x, z, &cx, &cz, &folga);
    int64_t lim = r + folga, dx = x - cx, dz = z - cz;
    return dx * dx + dz * dz < lim * lim;
}
#endif /* PS1_COLISAO_FORMAS */

/* ------------------------------------------------------------------ uma caixa (a mesma conta da varredura) */

/* F23: o topo da caixa no ponto (x, z) (preso à caixa): na rampa, de y1 (o lado baixo) a y0 (o alto) no sentido dela,
 * em Q12; nas outras, o y0. */
static inline int32_t piso_topo(const RoomCollider *b, int32_t x, int32_t z) {
    int32_t de, ate, p;
    switch (b->item_id) {
    case COLLIDER_RAMPA_MAIS_X: de = b->x0; ate = b->x1; p = x; break;
    case COLLIDER_RAMPA_MENOS_X: de = b->x1; ate = b->x0; p = x; break;
    case COLLIDER_RAMPA_MAIS_Z: de = b->z0; ate = b->z1; p = z; break;
    case COLLIDER_RAMPA_MENOS_Z: de = b->z1; ate = b->z0; p = z; break;
    default: return b->y0;
    }
    if (ate == de) return b->y0;
    int32_t t = (p - de) * 4096 / (ate - de);
    if (t < 0) t = 0;
    if (t > 4096) t = 4096;
    return b->y1 + (((int32_t)b->y0 - b->y1) * t >> 12);
}

/* Empurra (px, pz) para fora da caixa b; 1 = empurrou. É o corpo do laço de antes, sem mudar nada. */
static inline int box_push(const RoomDefinition *room, const RoomCollider *b, int32_t *ppx, int32_t *ppz, int32_t foot_y,
                           int32_t radius, int32_t r2, uint32_t items) {
    int32_t px = *ppx, pz = *ppz;
    /* primeiro o teste mais barato: a caixa está longe no chão (o caso de quase todas) */
    if (px + radius <= b->x0 || px - radius >= b->x1 || pz + radius <= b->z0 || pz - radius >= b->z1) return 0;
    /* AU9 (PS1-A09-ERR-002): o item de 1 a 32 (o item_id é de 8 bits: acima de 32 o deslocamento era indefinido no C) */
    if (b->item_id && b->item_id <= 32u && (items & (1u << (b->item_id - 1u)))) return 0; /* o item já foi pego: a caixa sumiu */
    if (COLLIDER_ENTITY(b) && RoomState_Hidden(room->id, COLLIDER_ENTITY(b) - 1u)) return 0;  /* a entidade dela foi escondida */
    int32_t topo = piso_topo(b, px, pz);                              /* F23: a rampa, no ponto (preso à caixa) */
    if (b->y1 < foot_y - BODY_HEIGHT || topo > foot_y) return 0;      /* fora da altura do corpo */
    if ((b->flags & COLLIDER_PISO) && topo >= foot_y - STEP_UP) return 0; /* chão baixo: sobe nele */
#ifdef PS1_COLISAO_FORMAS
    if (b->item_id >= COLLIDER_FORMA_CIRCULO) return forma_push(b, ppx, ppz, radius); /* KR3: o círculo ou a linha */
#endif
    int32_t cx = clamp32(px, b->x0, b->x1), cz = clamp32(pz, b->z0, b->z1);
    int32_t dx = px - cx, dz = pz - cz;
    int32_t d2 = dx * dx + dz * dz;
    if (d2 >= r2) return 0;
    if (d2 > 0) {
        int32_t d = (int32_t)Collision_Isqrt((uint32_t)d2);
        if (d == 0) d = 1;
        px = cx + dx * radius / d;
        pz = cz + dz * radius / d;
    } else {
        /* centro dentro da caixa: sai pelo lado mais perto */
        int32_t l = px - b->x0, rr = b->x1 - px, t = pz - b->z0, bt = b->z1 - pz;
        int32_t m = l < rr ? l : rr;
        if (t < m) m = t;
        if (bt < m) m = bt;
        if (m == l) px = b->x0 - radius;
        else if (m == rr) px = b->x1 + radius;
        else if (m == t) pz = b->z0 - radius;
        else pz = b->z1 + radius;
    }
    *ppx = px;
    *ppz = pz;
    return 1;
}

static inline int box_penetra(const RoomDefinition *room, const RoomCollider *b, int32_t x, int32_t z, int32_t foot_y,
                              int32_t r, uint32_t items) {
    if (x + r <= b->x0 || x - r >= b->x1 || z + r <= b->z0 || z - r >= b->z1) return 0;
    if (b->item_id && b->item_id <= 32u && (items & (1u << (b->item_id - 1u)))) return 0; /* AU9 */
    if (COLLIDER_ENTITY(b) && RoomState_Hidden(room->id, COLLIDER_ENTITY(b) - 1u)) return 0;
    int32_t topo = piso_topo(b, x, z); /* F23 */
    if (b->y1 < foot_y - BODY_HEIGHT || topo > foot_y) return 0;
    if ((b->flags & COLLIDER_PISO) && topo >= foot_y - STEP_UP) return 0;
#ifdef PS1_COLISAO_FORMAS
    if (b->item_id >= COLLIDER_FORMA_CIRCULO) return forma_penetra(b, x, z, r); /* KR3 */
#endif
    int32_t dx = x - clamp32(x, b->x0, b->x1), dz = z - clamp32(z, b->z0, b->z1);
    return dx * dx + dz * dz < r * r;
}

/* ------------------------------------------------------------------ a varredura (o jeito de antes) */

static int resolve_linear(const RoomDefinition *room, int32_t *x, int32_t *z, int32_t foot_y, int32_t radius) {
    int32_t px = *x, pz = *z, r2 = radius * radius;
    uint32_t items = Interaction_Items();
    /* 2ª passada só se a 1ª empurrou (canto entre duas caixas): no caso comum (longe de tudo) é uma passada só */
    for (int pass = 0; pass < 2; pass++) {
        int pushed = 0;
        const RoomCollider *b = room->colliders, *end = b + room->collider_count;
        for (; b < end; b++) pushed |= box_push(room, b, &px, &pz, foot_y, radius, r2, items);
        if (!pushed) break;
    }
    int moved = px != *x || pz != *z;
    *x = px;
    *z = pz;
    return moved;
}

static int penetra_linear(const RoomDefinition *room, int32_t x, int32_t z, int32_t foot_y, int32_t radius) {
    uint32_t items = Interaction_Items();
    const RoomCollider *b = room->colliders, *end = b + room->collider_count;
    for (; b < end; b++)
        if (box_penetra(room, b, x, z, foot_y, radius - 4, items)) return 1;
    return 0;
}

/* ------------------------------------------------------------------ a grade (F6) */

#define CG_SHIFT   12   /* células de 4 m (4096 unidades) */
#define CG_CELL    (1 << CG_SHIFT)
#define CG_N       16   /* 16 x 16 células: 64 m; fora disso, as células da borda guardam o resto */
#define CG_ENTRIES 1024 /* caixas nas células, somadas; acima disso a sala fica na varredura */
#define CG_MAXBOX  1024 /* caixas na sala; acima disso, a varredura */

static const RoomDefinition *s_cg_room;
static const RoomCollider *s_cg_boxes;
static uint16_t s_cg_count;
static int s_cg_ok;
static int32_t s_cg_x0, s_cg_z0;
static uint16_t s_cg_start[CG_N * CG_N + 1];
static uint16_t s_cg_ent[CG_ENTRIES];
static uint32_t s_cg_bits[CG_MAXBOX / 32];
static int s_cg_off; /* o COLLGRIDTEST desliga a grade para comparar com a varredura */

static int cg_cell(int32_t v, int32_t o) {
    int32_t c = (v - o) >> CG_SHIFT;
    return c < 0 ? 0 : (c >= CG_N ? CG_N - 1 : c);
}

/* a grade da sala (montada uma vez por sala: a mesma tabela de caixas não muda) */
static int cg_prepare(const RoomDefinition *room) {
    if (s_cg_off) return 0;
    if (room == s_cg_room && room->colliders == s_cg_boxes && room->collider_count == s_cg_count) return s_cg_ok;
    s_cg_room = room;
    s_cg_boxes = room->colliders;
    s_cg_count = room->collider_count;
    s_cg_ok = 0;
    uint32_t n = room->collider_count;
    if (n == 0 || n > CG_MAXBOX) return 0;
    int32_t x0 = room->colliders[0].x0, z0 = room->colliders[0].z0;
    for (uint32_t i = 1; i < n; i++) {
        if (room->colliders[i].x0 < x0) x0 = room->colliders[i].x0;
        if (room->colliders[i].z0 < z0) z0 = room->colliders[i].z0;
    }
    s_cg_x0 = x0;
    s_cg_z0 = z0;
    /* 1ª passada: quantas caixas em cada célula; 2ª: os índices, na ordem crescente */
    for (int c = 0; c <= CG_N * CG_N; c++) s_cg_start[c] = 0;
    uint32_t total = 0;
    for (uint32_t i = 0; i < n; i++) {
        const RoomCollider *b = &room->colliders[i];
        int cx0 = cg_cell(b->x0, x0), cx1 = cg_cell(b->x1, x0), cz0 = cg_cell(b->z0, z0), cz1 = cg_cell(b->z1, z0);
        total += (uint32_t)(cx1 - cx0 + 1) * (uint32_t)(cz1 - cz0 + 1);
        if (total > CG_ENTRIES) return 0;
        for (int cz = cz0; cz <= cz1; cz++)
            for (int cx = cx0; cx <= cx1; cx++) s_cg_start[cz * CG_N + cx + 1]++;
    }
    for (int c = 0; c < CG_N * CG_N; c++) s_cg_start[c + 1] = (uint16_t)(s_cg_start[c + 1] + s_cg_start[c]);
    static uint16_t fill[CG_N * CG_N];
    for (int c = 0; c < CG_N * CG_N; c++) fill[c] = s_cg_start[c];
    for (uint32_t i = 0; i < n; i++) {
        const RoomCollider *b = &room->colliders[i];
        int cx0 = cg_cell(b->x0, x0), cx1 = cg_cell(b->x1, x0), cz0 = cg_cell(b->z0, z0), cz1 = cg_cell(b->z1, z0);
        for (int cz = cz0; cz <= cz1; cz++)
            for (int cx = cx0; cx <= cx1; cx++) s_cg_ent[fill[cz * CG_N + cx]++] = (uint16_t)i;
    }
    s_cg_ok = 1;
    return 1;
}

/* marca no mapa de bits as caixas das células que cobrem o retângulo (as caixas saem depois em ordem de índice) */
static void cg_gather(int32_t qx0, int32_t qz0, int32_t qx1, int32_t qz1) {
    uint32_t words = ((uint32_t)s_cg_count + 31u) >> 5;
    for (uint32_t w = 0; w < words; w++) s_cg_bits[w] = 0;
    int cx0 = cg_cell(qx0, s_cg_x0), cx1 = cg_cell(qx1, s_cg_x0), cz0 = cg_cell(qz0, s_cg_z0), cz1 = cg_cell(qz1, s_cg_z0);
    for (int cz = cz0; cz <= cz1; cz++)
        for (int cx = cx0; cx <= cx1; cx++) {
            int c = cz * CG_N + cx;
            for (uint32_t e = s_cg_start[c]; e < s_cg_start[c + 1]; e++) s_cg_bits[s_cg_ent[e] >> 5] |= 1u << (s_cg_ent[e] & 31);
        }
}

int Collision_Resolve(const RoomDefinition *room, int32_t *x, int32_t *z, int32_t foot_y, int32_t radius) {
    if (!room || room->collider_count == 0 || !room->colliders) return 0;
    if (!cg_prepare(room)) return resolve_linear(room, x, z, foot_y, radius);
    int32_t px = *x, pz = *z, r2 = radius * radius;
    uint32_t items = Interaction_Items(), n = room->collider_count, words = (n + 31u) >> 5;
    for (int pass = 0; pass < 2; pass++) {
        int pushed = 0;
        /* as células em volta do ponto, com uma célula de folga: enquanto o ponto andar menos de uma célula nesta
         * passada, toda caixa que a varredura testaria está entre elas, e na mesma ordem */
        int32_t ox = px, oz = pz;
        cg_gather(ox - radius - CG_CELL, oz - radius - CG_CELL, ox + radius + CG_CELL, oz + radius + CG_CELL);
        int fora = 0;
        for (uint32_t w = 0; w < words && !fora; w++) {
            uint32_t bits = s_cg_bits[w];
            while (bits) {
                uint32_t bit = (uint32_t)__builtin_ctz(bits);
                bits &= bits - 1u;
                uint32_t i = (w << 5) + bit;
                if (box_push(room, &room->colliders[i], &px, &pz, foot_y, radius, r2, items)) {
                    pushed = 1;
                    if (px - ox > CG_CELL || ox - px > CG_CELL || pz - oz > CG_CELL || oz - pz > CG_CELL) {
                        /* o empurrão levou o ponto para longe das células: o resto da passada pela varredura, a partir
                         * da caixa seguinte (as de antes já foram vistas com o ponto perto, como na varredura) */
                        for (uint32_t j = i + 1u; j < n; j++) pushed |= box_push(room, &room->colliders[j], &px, &pz, foot_y, radius, r2, items);
                        fora = 1;
                        break;
                    }
                }
            }
        }
        if (!pushed) break;
    }
    int moved = px != *x || pz != *z;
    *x = px;
    *z = pz;
    return moved;
}

int Collision_Penetra(const RoomDefinition *room, int32_t x, int32_t z, int32_t foot_y, int32_t radius) {
    if (!room || room->collider_count == 0 || !room->colliders) return 0;
    if (!cg_prepare(room)) return penetra_linear(room, x, z, foot_y, radius);
    uint32_t items = Interaction_Items(), words = ((uint32_t)room->collider_count + 31u) >> 5;
    int32_t r = radius - 4;
    cg_gather(x - r, z - r, x + r, z + r);
    for (uint32_t w = 0; w < words; w++)
        for (uint32_t bits = s_cg_bits[w]; bits; bits &= bits - 1u)
            if (box_penetra(room, &room->colliders[(w << 5) + (uint32_t)__builtin_ctz(bits)], x, z, foot_y, r, items)) return 1;
    return 0;
}

int Collision_KeepInRoom(const RoomDefinition *room, int32_t *x, int32_t *z) {
    if (!room || !room->aabbs || room->aabb_count == 0) return 0;
    const RoomAABB *b = &room->aabbs[0];
    int32_t nx = clamp32(*x, b->min.vx, b->max.vx), nz = clamp32(*z, b->min.vz, b->max.vz);
    int held = nx != *x || nz != *z;
    *x = nx;
    *z = nz;
    return held;
}

/* A sala tem caixa de piso? Guardado por sala (a última consultada): numa sala sem piso, o Collision_GroundY e o
 * Collision_StepY saem na hora, sem percorrer as caixas (o jogador e cada inimigo chamam todo quadro). */
static const RoomDefinition *s_floor_room;
static const RoomCollider *s_floor_boxes;
static int s_floor_any;
/* F23: o último Collision_GroundY achou o chão numa rampa (o Collision_StepY cola os pés na descida) */
static int s_chao_rampa;

static int ground_boxes(const RoomDefinition *room, int32_t x, int32_t z, int32_t foot_y, int32_t *ground) {
    int any = 0;
    *ground = 0;
    s_chao_rampa = 0;
    if (!room || !room->colliders) return 0;
    if (room != s_floor_room || room->colliders != s_floor_boxes) {
        s_floor_room = room;
        s_floor_boxes = room->colliders;
        s_floor_any = 0;
        for (uint32_t i = 0; i < room->collider_count; i++) s_floor_any |= room->colliders[i].flags & COLLIDER_PISO;
    }
    if (!s_floor_any) return 0;
    if (cg_prepare(room)) {
        /* F6: só as caixas da célula do ponto (a caixa que contém o ponto está nela); o menor topo não depende da ordem */
        int32_t pit = 0;
        int found_solid = 0;
        int c = cg_cell(z, s_cg_z0) * CG_N + cg_cell(x, s_cg_x0);
        for (uint32_t e = s_cg_start[c]; e < s_cg_start[c + 1]; e++) {
            const RoomCollider *b = &room->colliders[s_cg_ent[e]];
            if (!(b->flags & COLLIDER_PISO)) continue;
            if (COLLIDER_ENTITY(b) && RoomState_Hidden(room->id, COLLIDER_ENTITY(b) - 1u)) continue;
            if (x < b->x0 || x >= b->x1 || z < b->z0 || z >= b->z1) continue;
            if (b->item_id == COLLIDER_QUEDA) {
                if (b->y0 > pit) pit = b->y0;
                continue;
            }
            int32_t topo = piso_topo(b, x, z); /* F23 */
            if (topo < foot_y - STEP_UP) continue;
            if (!found_solid || topo < *ground || (topo == *ground && COLLIDER_E_RAMPA(b))) { /* o pé da rampa ainda é rampa */
                *ground = topo;
                found_solid = 1;
                s_chao_rampa = COLLIDER_E_RAMPA(b);
            }
        }
        if (!found_solid && pit > 0) *ground = pit;
        return 1; /* a sala tem caixa de chão (o "any" da varredura) */
    }
    const RoomCollider *b = room->colliders, *end = b + room->collider_count;
    int32_t pit_lin = 0;
    int found_lin = 0;
    for (; b < end; b++) {
        if (!(b->flags & COLLIDER_PISO)) continue;
        any = 1;
        if (COLLIDER_ENTITY(b) && RoomState_Hidden(room->id, COLLIDER_ENTITY(b) - 1u)) continue; /* o piso de uma entidade escondida */
        if (x < b->x0 || x >= b->x1 || z < b->z0 || z >= b->z1) continue;
        if (b->item_id == COLLIDER_QUEDA) {
            if (b->y0 > pit_lin) pit_lin = b->y0;
            continue;
        }
        int32_t topo = piso_topo(b, x, z); /* F23 */
        if (topo < foot_y - STEP_UP) continue; /* alto demais: é parede */
        if (!found_lin || topo < *ground || (topo == *ground && COLLIDER_E_RAMPA(b))) { /* o pé da rampa ainda é rampa */
            *ground = topo;
            found_lin = 1;
            s_chao_rampa = COLLIDER_E_RAMPA(b);
        }
    }
    if (!found_lin && pit_lin > 0) *ground = pit_lin;
    return any;
}
/* 10/11/2026: o terreno da sala aberta (RoomDefinition.terrain_*): a altura do chão no triângulo da placa onde está o
 * ponto, com o mesmo corte da malha desenhada (o chão em que se pisa é o que se vê). 0 = fora da grade ou sala sem
 * terreno. u e v em Q12 dentro da placa; as alturas em unidades (negativo = para cima). */
static int terrain_y(const RoomDefinition *room, int32_t x, int32_t z, int32_t *y) {
    const int16_t *tx = room->terrain_x, *tz = room->terrain_z, *ty = room->terrain_y;
    if (!tx || !tz || !ty || !room->terrain_diag) return 0;
    int nx = room->terrain_nx, nz = room->terrain_nz;
    if (nx < 1 || nz < 1 || x < tx[0] || x > tx[nx] || z < tz[0] || z > tz[nz]) return 0;
    int ix = 0, iz = 0;
    while (ix < nx - 1 && x >= tx[ix + 1]) ix++;
    while (iz < nz - 1 && z >= tz[iz + 1]) iz++;
    int32_t u = ((x - tx[ix]) << 12) / (tx[ix + 1] - tx[ix]);
    int32_t v = ((z - tz[iz]) << 12) / (tz[iz + 1] - tz[iz]);
    int s = nz + 1;
    int32_t a = ty[ix * s + iz], b = ty[(ix + 1) * s + iz], c = ty[(ix + 1) * s + iz + 1], d = ty[ix * s + iz + 1];
    if (room->terrain_diag[ix * nz + iz] == 0)
        *y = u >= v ? a + ((u * (b - a) + v * (c - b)) >> 12) : a + ((u * (c - d) + v * (d - a)) >> 12);
    else
        *y = u + v <= 4096 ? a + ((u * (b - a) + v * (d - a)) >> 12) : c + (((4096 - u) * (d - c) + (4096 - v) * (b - c)) >> 12);
    return 1;
}

/* O chão em (x, z): o topo mais alto das caixas de piso (que não sejam parede para quem tem os pés em foot_y) e o
 * terreno, o que estiver mais alto. Sem caixa de piso nem terreno ali: 0 (o chão da sala). */
int Collision_GroundY(const RoomDefinition *room, int32_t x, int32_t z, int32_t foot_y, int32_t *ground) {
    int any = ground_boxes(room, x, z, foot_y, ground);
    int32_t t;
    if (!room || !terrain_y(room, x, z, &t)) return any;
    if (!any || t < *ground) {
        *ground = t;
        s_chao_rampa = 0;
    }
    return 1;
}

/* TERRAINTEST: uma sala de mentira com 2 placas de 1 m (a 1ª partida de (x0, z0) a (x1, z1), a 2ª ao contrário), os
 * cantos em alturas diferentes: os cantos dão a altura exata, o meio de cada triângulo dá a média dos 3 cantos dele,
 * fora da grade não vale, e uma caixa de piso mais alta que o terreno ganha. 1 = certo. */
int Collision_TerrainTest(char *msg, int max) {
    static const int16_t tx[3] = { 0, 1024, 2048 }, tz[2] = { 0, 1024 };
    /* [ix * 2 + iz]: (0,0) (0,1) (1,0) (1,1) (2,0) (2,1) */
    static const int16_t ty[6] = { 0, -300, -600, -900, -200, -100 };
    static const uint8_t td[2] = { 0, 1 };
    static RoomDefinition r;
    memset(&r, 0, sizeof r);
    r.terrain_x = tx;
    r.terrain_z = tz;
    r.terrain_y = ty;
    r.terrain_diag = td;
    r.terrain_nx = 2;
    r.terrain_nz = 1;
    int erros = 0;
    int32_t y;
    /* os cantos */
    static const int32_t cx[6] = { 0, 0, 1024, 1024, 2048, 2048 }, cz[6] = { 0, 1024, 0, 1024, 0, 1024 };
    for (int k = 0; k < 6; k++)
        if (!Collision_GroundY(&r, cx[k], cz[k], 0, &y) || y != ty[k]) erros |= 1;
    /* placa 0 (diagonal 0: de (0,0) a (1024,1024)): o meio do triângulo de baixo (u > v) e o de cima (u < v) */
    int32_t esp1 = (0 + -600 + -900) / 3, esp2 = (0 + -900 + -300) / 3;
    if (!Collision_GroundY(&r, 683, 341, 0, &y) || y < esp1 - 2 || y > esp1 + 2) erros |= 2;
    if (!Collision_GroundY(&r, 341, 683, 0, &y) || y < esp2 - 2 || y > esp2 + 2) erros |= 4;
    /* placa 1 (diagonal 1: de (2048,0) a (1024,1024)): perto de (1024,0) é o triângulo (a, b, d) e perto de (2048,1024),
     * o (b, c, d) */
    int32_t esp3 = (-600 + -200 + -900) / 3, esp4 = (-200 + -100 + -900) / 3;
    if (!Collision_GroundY(&r, 1024 + 341, 341, 0, &y) || y < esp3 - 2 || y > esp3 + 2) erros |= 8;
    if (!Collision_GroundY(&r, 1024 + 683, 683, 0, &y) || y < esp4 - 2 || y > esp4 + 2) erros |= 16;
    /* fora da grade: o chão da sala (0) */
    if (Collision_GroundY(&r, 3000, 500, 0, &y) || y != 0) erros |= 32;
    snprintf(msg, (size_t)max, "cantos exatos: %s; os meios dos 4 triangulos (2 cortes): %s %s %s %s; fora da grade: %s",
             erros & 1 ? "NAO" : "sim", erros & 2 ? "NAO" : "sim", erros & 4 ? "NAO" : "sim", erros & 8 ? "NAO" : "sim",
             erros & 16 ? "NAO" : "sim", erros & 32 ? "NAO" : "sim");
    return erros == 0;
}

int Collision_RampaTest(char *msg, int max) {
    /* a rampa de x 0..4 m sobe 2 m em +X; o patamar de 4..6 m na altura de cima; as duas com 1 m em Z */
    static const RoomCollider caixas[2] = {
        { 0, 0, 4096, 1024, -2048, 0, COLLIDER_RAMPA_MAIS_X, COLLIDER_PISO },
        { 4096, 0, 6144, 1024, -2048, 0, 0, COLLIDER_PISO },
    };
    static RoomDefinition r;
    memset(&r, 0, sizeof r);
    r.colliders = caixas;
    r.collider_count = 2;
    int32_t y = 1, meio = 1, pe = 0, queda = 0, x, ar = 0, barrado = 0;
    if (Collision_GroundY(&r, 2048, 512, -1024, &y)) meio = y; /* os pés na altura do meio (de 0 seria acima do degrau) */
    for (x = -512; x <= 5632; x += 48) { /* sobe andando */
        if (Collision_Penetra(&r, x, 512, pe, COLLISION_RADIUS)) barrado++;
        Collision_StepY(&r, x, 512, &pe, &queda, 0);
    }
    int32_t topo = pe;
    for (x = 5632; x >= -512; x -= 48) { /* desce andando */
        if (Collision_Penetra(&r, x, 512, pe, COLLISION_RADIUS)) barrado++;
        Collision_StepY(&r, x, 512, &pe, &queda, 0);
        if (queda != 0) ar++;
    }
    int lateral = Collision_Penetra(&r, 3000, -200, 0, COLLISION_RADIUS); /* do lado, no meio: barra */
    int pe_livre = !Collision_Penetra(&r, -200, 512, 0, COLLISION_RADIUS); /* no pé da rampa: entra */
    snprintf(msg, (size_t)max, "meio %d (-1024); subiu a %d (-2048), barrado %d; desceu a %d com %d quadro(s) no ar; lateral %s; pe %s",
             (int)meio, (int)topo, (int)barrado, (int)pe, (int)ar, lateral ? "barra" : "NAO barra", pe_livre ? "livre" : "BARRA");
    return meio >= -1026 && meio <= -1022 && topo == -2048 && barrado == 0 && pe == 0 && ar == 0 && lateral && pe_livre;
}


void Collision_Recuo(const RoomDefinition *room, int32_t *x, int32_t *z, int32_t foot_y, int32_t radius, int32_t *vx, int32_t *vz,
                     uint32_t vblanks) {
    uint32_t n = vblanks > 8u ? 8u : vblanks;
    while (n-- && (*vx || *vz)) {
        int32_t x0 = *x, z0 = *z;
        *x += *vx;
        *z += *vz;
        Collision_Resolve(room, x, z, foot_y, radius);
        Collision_KeepInRoom(room, x, z);
        if (Collision_Penetra(room, *x, *z, foot_y, radius) && !Collision_Penetra(room, x0, z0, foot_y, radius)) {
            *x = x0; /* o vão não cabe: fica onde estava */
            *z = z0;
        }
        int32_t andou = (*x - x0) * (*vx) + (*z - z0) * (*vz); /* o quanto andou na direção do empurrão */
        if (andou <= 0) { /* bateu na parede: o recuo acaba ali */
            *vx = 0;
            *vz = 0;
            break;
        }
        *vx = *vx * 3 / 4;
        *vz = *vz * 3 / 4;
    }
}

#ifdef PS1_HOST_TESTE
/* EF41: o recuo anda ~30 cm no aberto e para na parede, sem entrar nela (RECUOTEST no gate host). */
int Collision_RecuoTest(char *msg, int max) {
    if (g_WorldRoomCount == 0) {
        snprintf(msg, (size_t)max, "sem sala para copiar");
        return 0;
    }
    static const RoomCollider parede[1] = { { 1000, -2000, 1200, 2000, -2000, 0, 0, 0 } }; /* a parede em x = 1000 */
    RoomDefinition sala = g_WorldRooms[0];
    sala.colliders = parede;
    sala.collider_count = 1;
    s_cg_room = 0;
    int32_t r = COLLISION_RADIUS, erros = 0;
    /* 1. no aberto: 80 unidades por vblank, perdendo 1/4 a cada um, até parar */
    int32_t x = 0, z = 0, vx = -80, vz = 0;
    for (int q = 0; q < 30; q++) Collision_Recuo(&sala, &x, &z, 0, r, &vx, &vz, 1u);
    int32_t aberto = -x;
    erros += aberto < 250 || aberto > 350 || vx != 0 || z != 0;
    /* 2. contra a parede: começa a 100 dela e para encostado (o corpo não entra) */
    x = 1000 - r - 100, z = 0, vx = 80, vz = 0;
    for (int q = 0; q < 30; q++) Collision_Recuo(&sala, &x, &z, 0, r, &vx, &vz, 1u);
    int32_t folga = 1000 - x;
    erros += folga < r - 4 || vx != 0 || Collision_Penetra(&sala, x, z, 0, r);
    s_cg_room = 0;
    snprintf(msg, (size_t)max, "no aberto andou %d mm e parou; contra a parede parou a %d mm dela (o raio %d mm)", (int)(aberto * 1000 / 1024),
             (int)(folga * 1000 / 1024), (int)(r * 1000 / 1024));
    return erros == 0;
}

/* KR3: só nos testes do PC (o gate host): no console custava ~3,5 KB de RAM e a rodada do editor de personagem passou do
 * limite da pilha (21/11). As contas das formas (forma_push, forma_penetra) seguem no jogo. */
int Collision_FormasTest(char *msg, int max) {
    if (g_WorldRoomCount == 0) {
        snprintf(msg, (size_t)max, "sem sala para copiar");
        return 0;
    }
    /* uma sala de teste: a 1ª do jogo, com só as duas formas (a altura do corpo: os pés em y = 0) */
    static const RoomCollider formas[2] = {
        { -512, -512, 512, 512, -2000, 0, COLLIDER_FORMA_CIRCULO, 0 },  /* o círculo de 50 cm no meio */
        { 2000, -1000, 4000, 1000, -2000, 0, COLLIDER_FORMA_LINHA, 0 }, /* a linha de (2000,-1000) a (4000,1000) */
    };
    RoomDefinition sala = g_WorldRooms[0];
    sala.colliders = formas;
    sala.collider_count = 2;
    s_cg_room = 0;
    int32_t r = COLLISION_RADIUS, erros = 0;
    /* 1. dentro do círculo: sai para o raio dele + o do corpo (768), pela direção do centro */
    int32_t x = 300, z = 0;
    Collision_Resolve(&sala, &x, &z, 0, r);
    int32_t d1 = (int32_t)Collision_Isqrt((uint32_t)(x * x + z * z));
    erros += d1 < 764 || d1 > 772 || z != 0;
    /* 2. no canto da caixa, mas fora do círculo (a 848): a caixa empurraria, o círculo não */
    x = 600, z = 600;
    int mexeu2 = Collision_Resolve(&sala, &x, &z, 0, r);
    erros += mexeu2 || x != 600 || z != 600;
    /* 3. perto da linha (a 50 de (3000, 0)): sai para o raio + a espessura (320) da linha */
    x = 3000, z = 50;
    Collision_Resolve(&sala, &x, &z, 0, r);
    int64_t dist = ((int64_t)(x - 3000) - (int64_t)z) * 2896 / 4096; /* a distância com sinal até a linha z = x - 3000 */
    int32_t d3 = (int32_t)(dist < 0 ? -dist : dist);
    erros += d3 < 312 || d3 > 328;
    /* 4. a penetração conta pela forma: no canto da caixa do círculo não penetra; dentro dele, sim */
    erros += Collision_Penetra(&sala, 600, 600, 0, r) != 0;
    erros += Collision_Penetra(&sala, 100, 0, 0, r) != 1;
    s_cg_room = 0;
    snprintf(msg, (size_t)max, "circulo: de dentro para %d mm do centro; no canto da caixa (fora do circulo) %s; linha: a %d mm dela; "
             "penetra pela forma: %s",
             (int)(d1 * 1000 / 1024), mexeu2 ? "EMPURROU" : "nao empurra", (int)(d3 * 1000 / 1024), erros ? "NAO" : "sim");
    return erros == 0;
}
#endif

int Collision_GridTest(char *msg, int max) {
    uint32_t salas = 0, pontos = 0, erros = 0, grade = 0;
    uint32_t seed = 20261110u;
    for (uint32_t s = 0; s < g_WorldRoomCount; s++) {
        const RoomDefinition *room = &g_WorldRooms[s];
        if (!room->colliders || room->collider_count == 0) continue;
        salas++;
        s_cg_room = 0; /* monta de novo */
        int com_grade = cg_prepare(room);
        grade += (uint32_t)com_grade;
        int32_t x0 = room->colliders[0].x0, x1 = room->colliders[0].x1, z0 = room->colliders[0].z0, z1 = room->colliders[0].z1;
        for (uint32_t i = 1; i < room->collider_count; i++) {
            const RoomCollider *b = &room->colliders[i];
            if (b->x0 < x0) x0 = b->x0;
            if (b->x1 > x1) x1 = b->x1;
            if (b->z0 < z0) z0 = b->z0;
            if (b->z1 > z1) z1 = b->z1;
        }
        x0 -= 1024;
        x1 += 1024;
        z0 -= 1024;
        z1 += 1024;
        static const int32_t pes[3] = { 0, -358, -1024 };
        for (int k = 0; k < 600; k++) {
            seed = seed * 1103515245u + 12345u;
            int32_t px = x0 + (int32_t)((seed >> 8) % (uint32_t)(x1 - x0 + 1));
            seed = seed * 1103515245u + 12345u;
            int32_t pz = z0 + (int32_t)((seed >> 8) % (uint32_t)(z1 - z0 + 1));
            int32_t foot = pes[k % 3];
            int32_t gx = px, gz = pz, lx = px, lz = pz, gg = 0, lg = 0;
            int gm = Collision_Resolve(room, &gx, &gz, foot, COLLISION_RADIUS);
            int gp = Collision_Penetra(room, px, pz, foot, COLLISION_RADIUS);
            int ga = Collision_GroundY(room, px, pz, foot, &gg);
            s_cg_off = 1;
            int lm = Collision_Resolve(room, &lx, &lz, foot, COLLISION_RADIUS);
            int lp = Collision_Penetra(room, px, pz, foot, COLLISION_RADIUS);
            int la = Collision_GroundY(room, px, pz, foot, &lg);
            s_cg_off = 0;
            if (gm != lm || gx != lx || gz != lz || gp != lp || ga != la || gg != lg) erros++;
            pontos++;
        }
    }
    s_cg_room = 0;
    if (salas == 0) {
        snprintf(msg, (size_t)max, "nenhuma sala tem caixas de colisao");
        return 2;
    }
    snprintf(msg, (size_t)max, "%u sala(s), %u com a grade; %u pontos pela grade e pela varredura: %u diferenca(s)", (unsigned)salas,
             (unsigned)grade, (unsigned)pontos, (unsigned)erros);
    return erros == 0;
}

void Collision_StepY(const RoomDefinition *room, int32_t x, int32_t z, int32_t *foot_y, int32_t *fall, int32_t rest_y) {
    int32_t g;
    if (!Collision_GroundY(room, x, z, *foot_y, &g)) {
        if (*fall == 0 && *foot_y >= rest_y) return; /* sala sem piso e no chão: a altura não muda */
        g = rest_y;                                   /* no ar (pulo): volta à altura de onde saiu */
    }
    if (g < *foot_y) {
        *foot_y = *foot_y - STEP_RISE > g ? *foot_y - STEP_RISE : g; /* sobe o degrau aos poucos */
        *fall = 0;
    } else if (*fall == 0 && g - *foot_y <= (s_chao_rampa ? RAMPA_COLA : DEGRAU_COLA)) {
        *foot_y = g; /* F23: descendo a rampa andando, os pés colam nela (sem quadros no ar); o pé dela (até 5 cm) também */
    } else if (g > *foot_y) {
        *fall = *fall + GRAVITY > FALL_MAX ? FALL_MAX : *fall + GRAVITY;
        /* EF39 (21/11): subindo no pulo, a cabeça bate no teto (uma caixa entra no corpo na altura nova): começa a cair
         * na hora (o fall nunca fica 0 no ar, que é o sinal de pé no chão) */
        if (*fall < 0 && Collision_Penetra(room, x, z, *foot_y + *fall, COLLISION_RADIUS)) *fall = GRAVITY;
        *foot_y += *fall;
        if (*foot_y >= g) {
            *foot_y = g;
            *fall = 0;
        }
    } else {
        *fall = 0;
    }
}

int Collision_TryJump(const RoomDefinition *room, int32_t x, int32_t z, int32_t *foot_y, int32_t *fall, int32_t rest_y) {
    if (!g_FisPermitirPulo || g_FisPulo <= 0) return 0;
    int32_t g;
    if (!Collision_GroundY(room, x, z, *foot_y, &g)) g = rest_y;
    if (*fall != 0 || *foot_y != g) return 0; /* no ar ou subindo um degrau */
    *fall = -JUMP_SPEED;
    *foot_y += *fall;
    return 1;
}

int Collision_BordaSegura(const RoomDefinition *room, int32_t old_x, int32_t old_z, int32_t *x, int32_t *z, int32_t foot_y) {
    if (!g_FisImpedirQuedaBorda || !room || (*x == old_x && *z == old_z)) return 0;
    int32_t g = 0;
    if (!Collision_GroundY(room, *x, *z, foot_y, &g)) g = 0;
    if (g > foot_y + STEP_UP) {
        *x = old_x;
        *z = old_z;
        return 1;
    }
    return 0;
}

/* Corta [t0, t1] (Q12 ao longo do segmento) pela faixa lo..hi de um eixo; 0 = o segmento não passa pela faixa. */
static int slab(int32_t p0, int32_t d, int32_t lo, int32_t hi, int32_t *t0, int32_t *t1) {
    if (d == 0) return p0 >= lo && p0 <= hi;
    int32_t a = (lo - p0) * 4096 / d, b = (hi - p0) * 4096 / d;
    if (a > b) {
        int32_t t = a;
        a = b;
        b = t;
    }
    if (a > *t0) *t0 = a;
    if (b < *t1) *t1 = b;
    return *t0 <= *t1;
}

int Collision_LineOfSight(const RoomDefinition *room, int32_t x0, int32_t z0, int32_t x1, int32_t z1, int32_t y) {
    if (!room || room->collider_count == 0 || !room->colliders) return 1;
    uint32_t items = Interaction_Items();
    int32_t dx = x1 - x0, dz = z1 - z0;
    int32_t minx = dx < 0 ? x1 : x0, maxx = dx < 0 ? x0 : x1, minz = dz < 0 ? z1 : z0, maxz = dz < 0 ? z0 : z1;
    const RoomCollider *b = room->colliders, *end = b + room->collider_count;
    for (; b < end; b++) {
        if (maxx < b->x0 || minx > b->x1 || maxz < b->z0 || minz > b->z1) continue; /* longe do segmento */
        if (y < b->y0 || y > b->y1) continue;                                        /* abaixo ou acima dos olhos */
        if (b->item_id && b->item_id <= 32u && (items & (1u << (b->item_id - 1u)))) continue; /* AU9 */
        if (COLLIDER_ENTITY(b) && RoomState_Hidden(room->id, COLLIDER_ENTITY(b) - 1u)) continue;
        int32_t t0 = 0, t1 = 4096;
        if (slab(x0, dx, b->x0, b->x1, &t0, &t1) && slab(z0, dz, b->z0, b->z1, &t0, &t1)) return 0;
    }
    return 1;
}

uint8_t Collision_SurfaceAt(const RoomDefinition *room, int32_t x, int32_t z) {
    if (!room) return SURFACE_PADRAO;
    uint8_t kind = room->surface;
    uint32_t best = 0xFFFFFFFFu;
    for (uint32_t i = 0; i < room->surface_count && room->surfaces; i++) {
        const RoomSurface *s = &room->surfaces[i];
        if (x < s->x0 || x > s->x1 || z < s->z0 || z > s->z1) continue;
        uint32_t area = (uint32_t)(s->x1 - s->x0) * (uint32_t)(s->z1 - s->z0); /* a menor (tapete sobre o piso) vale */
        if (area < best) {
            best = area;
            kind = s->kind;
        }
    }
    return kind;
}
