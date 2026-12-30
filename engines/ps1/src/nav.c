/*
 * NAVEGAÇÃO DOS INIMIGOS (malha de navegação em grade, como o "navmesh" do SplashEdit, do jeito que cabe no PS1).
 *
 * Ao entrar na sala, o piso (a primeira caixa da sala) vira uma grade de células de NAV_CELL unidades (0,5 m), até
 * NAV_MAX x NAV_MAX. Cada célula tem até NAV_LEVELS lugares onde se fica em pé (nós): o chão e o topo das caixas de
 * piso (degrau, escada, plataforma, laje de andar), na altura que o Collision_GroundY daria. Um nó é bloqueado se a
 * colisão empurraria alguém parado no centro dele, com os pés naquela altura (a MESMA conta do collision.c).
 *
 * As passagens entre células seguem a física do jogador: saindo de um nó na altura h para a célula vizinha, chega-se
 * ao nó da altura do chão de lá para quem tem os pés em h (sobe até um degrau, ou cai). Então cair é só de ida e a
 * escada é o caminho para o andar de cima. Quando o jogador muda de nó, uma busca em largura (BFS, 8 vizinhos sem
 * cortar quina) escreve em cada nó a distância até ele; o inimigo anda para o vizinho de menor distância (campo de
 * fluxo: um só cálculo serve para todos os inimigos). Numa sala sem caixa de piso, cada célula tem só o nó do chão.
 * Um segundo campo (item 7, 23/10) leva a um alvo qualquer (Nav_DirectionTo), refeito só quando o alvo muda de nó.
 * Tudo inteiro, memória fixa (~120 KB com 3 níveis).
 */
#include "nav.h"
#include "collision.h"
#include <string.h>

#define NAV_NODES  (NAV_MAX * NAV_MAX * NAV_LEVELS)
#define NAV_NONE   0x7FFF /* nó que não existe ou bloqueado */
#define NAV_WALK_MAX 96   /* caixas de piso consideradas (as primeiras) */

static int16_t  s_hgt[NAV_NODES];   /* altura dos pés no nó (unidades) ou NAV_NONE */
static uint16_t s_trans[NAV_NODES]; /* para cada uma das 8 direções, 2 bits: o nível de chegada (3 = não passa) */
static uint16_t s_dist[NAV_NODES];
static uint16_t s_dist_to[NAV_NODES]; /* o campo do alvo qualquer (item 7) */
static uint16_t s_queue[NAV_NODES];
static const RoomCollider *s_walk[NAV_WALK_MAX];
static uint32_t s_walk_count;
static int      s_levels = 1; /* níveis em uso nesta sala: 1 sem caixa de piso (a busca custa o mesmo que uma grade plana) */
static int32_t  s_x0, s_z0;
static int32_t  s_w, s_h;
static int32_t  s_goal = -1;
static int32_t  s_goal_to = -1;
static uint32_t s_builds;

static const int8_t k_dx[8] = { 1, -1, 0, 0, 1, 1, -1, -1 };
static const int8_t k_dz[8] = { 0, 0, 1, -1, 1, -1, 1, -1 };
static const int8_t k_back[8] = { 1, 0, 3, 2, 7, 6, 5, 4 }; /* a direção contrária */

/* O Collision_GroundY só com as caixas de piso da sala (já separadas): rápido o bastante para a grade inteira. */
static int32_t ground(int32_t x, int32_t z, int32_t foot_y) {
    int32_t g = 0;
    for (uint32_t i = 0; i < s_walk_count; i++) {
        const RoomCollider *b = s_walk[i];
        if (x < b->x0 || x >= b->x1 || z < b->z0 || z >= b->z1) continue;
        if (b->y0 < foot_y - STEP_UP) continue;
        if (b->y0 < g) g = b->y0;
    }
    return g;
}

static int cell_of(int32_t x, int32_t z) {
    int32_t cx = (x - s_x0) / NAV_CELL, cz = (z - s_z0) / NAV_CELL;
    if (x < s_x0 || z < s_z0 || cx >= s_w || cz >= s_h) return -1;
    return (int)(cz * s_w + cx);
}

static int32_t center_x(int c) { return s_x0 + (c % s_w) * NAV_CELL + NAV_CELL / 2; }
static int32_t center_z(int c) { return s_z0 + (c / s_w) * NAV_CELL + NAV_CELL / 2; }

/* O nível da célula com o nó livre na altura h, ou -1. */
static int level_at(int c, int32_t h) {
    for (int l = 0; l < s_levels; l++) {
        if (s_hgt[c * NAV_LEVELS + l] == h) return l;
    }
    return -1;
}

/* O nó livre da célula mais perto da altura y, ou -1. */
static int node_near(int c, int32_t y) {
    int best = -1;
    int32_t bd = 0x7FFFFFFF;
    for (int l = 0; l < s_levels; l++) {
        int32_t h = s_hgt[c * NAV_LEVELS + l];
        if (h == NAV_NONE) continue;
        int32_t d = h > y ? h - y : y - h;
        if (d < bd) {
            bd = d;
            best = c * NAV_LEVELS + l;
        }
    }
    return best;
}

static int trans_of(int node, int k) { return (s_trans[node] >> (k * 2)) & 3; }

void Nav_EnterRoom(const RoomDefinition *room) {
    s_w = s_h = 0;
    s_goal = -1;
    s_goal_to = -1;
    s_walk_count = 0;
    if (!room || !room->aabbs || room->aabb_count == 0) return;
    const RoomAABB *b = &room->aabbs[0];
    s_x0 = b->min.vx;
    s_z0 = b->min.vz;
    s_w = (b->max.vx - b->min.vx + NAV_CELL - 1) / NAV_CELL;
    s_h = (b->max.vz - b->min.vz + NAV_CELL - 1) / NAV_CELL;
    if (s_w > NAV_MAX) s_w = NAV_MAX;
    if (s_h > NAV_MAX) s_h = NAV_MAX;
    if (s_w < 1 || s_h < 1) {
        s_w = s_h = 0;
        return;
    }
    for (uint32_t i = 0; room->colliders && i < room->collider_count && s_walk_count < NAV_WALK_MAX; i++) {
        if (room->colliders[i].flags & COLLIDER_PISO) s_walk[s_walk_count++] = &room->colliders[i];
    }
    s_levels = s_walk_count ? NAV_LEVELS : 1;
    /* os nós de cada célula: o chão e o topo de cada caixa de piso que cobre o centro, sem repetir */
    for (int c = 0; c < s_w * s_h; c++) {
        int32_t x = center_x(c), z = center_z(c);
        int n = 0;
        for (int l = 0; l < NAV_LEVELS; l++) s_hgt[c * NAV_LEVELS + l] = NAV_NONE;
        for (int32_t i = -1; i < (int32_t)s_walk_count && n < s_levels; i++) {
            if (i >= 0 && (x < s_walk[i]->x0 || x >= s_walk[i]->x1 || z < s_walk[i]->z0 || z >= s_walk[i]->z1)) continue;
            int32_t h = ground(x, z, i < 0 ? 0 : s_walk[i]->y0);
            if (level_at(c, h) >= 0) continue;
            int32_t tx = x, tz = z;
            /* bloqueado se a colisão empurraria quem está parado ali com os pés em h */
            if (Collision_Resolve(room, &tx, &tz, h, COLLISION_RADIUS)) continue;
            s_hgt[c * NAV_LEVELS + n++] = (int16_t)h;
        }
    }
    /* as passagens: primeiro as 4 retas, depois as diagonais (só se as duas retas do lado passam) */
    for (int node = 0; node < s_w * s_h * NAV_LEVELS; node++) {
        uint16_t t = 0xFFFFu;
        int32_t h = s_hgt[node];
        int c = node / NAV_LEVELS, cx = c % s_w, cz = c / s_w;
        if (h != NAV_NONE) {
            for (int k = 0; k < 8; k++) {
                int nx = cx + k_dx[k], nz = cz + k_dz[k];
                if (nx < 0 || nz < 0 || nx >= s_w || nz >= s_h) continue;
                if (k >= 4) {
                    int side_x = k_dx[k] > 0 ? 0 : 1, side_z = k_dz[k] > 0 ? 2 : 3; /* as duas retas do lado */
                    if (((t >> (side_x * 2)) & 3) == 3 || ((t >> (side_z * 2)) & 3) == 3) continue;
                }
                int nc = nz * s_w + nx;
                int l = level_at(nc, ground(center_x(nc), center_z(nc), h));
                if (l < 0) continue;
                t = (uint16_t)((t & ~(3u << (k * 2))) | ((uint32_t)l << (k * 2)));
            }
        }
        s_trans[node] = t;
    }
}

int Nav_Width(void) { return s_w; }
int Nav_Height(void) { return s_h; }

bool Nav_Blocked(int cx, int cz) {
    if (cx < 0 || cz < 0 || cx >= s_w || cz >= s_h) return true;
    return node_near(cz * s_w + cx, 0) < 0;
}

uint32_t Nav_Builds(void) { return s_builds; }

/* 03/11: a linha reta de (x0, z0) até (x1, z1) passa só por células com chão livre perto da altura y (a cada 1/2 célula).
 * Barata (sem busca): quem segue alguém anda direto quando ela está livre e só refaz o campo do alvo (a busca da grade
 * inteira, ~2000 linhas) quando há parede ou móvel no meio. */
bool Nav_LineFree(int32_t x0, int32_t z0, int32_t x1, int32_t z1, int32_t y) {
    if (s_w <= 0 || s_h <= 0) return false;
    int32_t dx = x1 - x0, dz = z1 - z0;
    int32_t ax = dx < 0 ? -dx : dx, az = dz < 0 ? -dz : dz;
    int32_t passos = (ax > az ? ax : az) / (NAV_CELL / 2) + 1;
    for (int32_t i = 0; i <= passos; i++) {
        int c = cell_of(x0 + dx * i / passos, z0 + dz * i / passos);
        if (c < 0) return false;
        int n = node_near(c, y);
        if (n < 0) return false;
        int32_t h = s_hgt[n] - y;
        if (h > STEP_UP || h < -STEP_UP) return false;
    }
    return true;
}

uint32_t Nav_BlockedCount(void) {
    uint32_t n = 0;
    for (int32_t i = 0; i < s_w * s_h; i++) n += node_near(i, 0) < 0;
    return n;
}

uint32_t Nav_NodeCount(void) {
    uint32_t n = 0;
    for (int32_t i = 0; i < s_w * s_h * NAV_LEVELS; i++) n += s_hgt[i] != NAV_NONE;
    return n;
}

/* o nó livre mais perto (o jogador encostado numa parede tem o centro da célula dentro da caixa) */
static int free_near(int c, int32_t y) {
    if (c < 0) return -1;
    int n = node_near(c, y);
    if (n >= 0) return n;
    int cx = c % s_w, cz = c / s_w;
    for (int r = 1; r <= 3; r++) {
        for (int dz = -r; dz <= r; dz++) {
            for (int dx = -r; dx <= r; dx++) {
                if (dx > -r && dx < r && dz > -r && dz < r) continue; /* só a borda do anel */
                int nx = cx + dx, nz = cz + dz;
                if (nx < 0 || nz < 0 || nx >= s_w || nz >= s_h) continue;
                n = node_near(nz * s_w + nx, y);
                if (n >= 0) return n;
            }
        }
    }
    return -1;
}

/* a busca em largura a partir do nó g, escrevendo a distância de cada nó até ele em dist */
static void flow_from(int g, uint16_t *dist) {
    int32_t n = s_w * s_h * NAV_LEVELS;
    for (int32_t i = 0; i < n; i++) dist[i] = NAV_FAR;
    uint32_t head = 0, tail = 0;
    dist[g] = 0;
    s_queue[tail++] = (uint16_t)g;
    /* busca de trás para a frente: quem chega neste nó (as passagens têm sentido: cair é só de ida) */
    while (head < tail) {
        int node = s_queue[head++];
        int c = node / NAV_LEVELS, l = node % NAV_LEVELS, cx = c % s_w, cz = c / s_w;
        for (int k = 0; k < 8; k++) {
            int nx = cx + k_dx[k], nz = cz + k_dz[k];
            if (nx < 0 || nz < 0 || nx >= s_w || nz >= s_h) continue;
            int nc = nz * s_w + nx;
            for (int pl = 0; pl < s_levels; pl++) {
                int p = nc * NAV_LEVELS + pl;
                if (dist[p] != NAV_FAR || s_hgt[p] == NAV_NONE) continue;
                if (trans_of(p, k_back[k]) != l) continue; /* de p, na direção contrária, chega-se a este nó? */
                dist[p] = (uint16_t)(dist[node] + 1);
                s_queue[tail++] = (uint16_t)p;
            }
        }
    }
}

void Nav_SetGoal(int32_t x, int32_t y, int32_t z) {
    int g = free_near(cell_of(x, z), y);
    if (g < 0 || g == s_goal) return;
    s_goal = g;
    s_builds++; /* só o campo do jogador conta (o NAVTEST olha) */
    flow_from(g, s_dist);
}

uint16_t Nav_DistanceAt(int32_t x, int32_t y, int32_t z) {
    int c = cell_of(x, z);
    if (c < 0 || s_goal < 0) return NAV_FAR;
    int n = node_near(c, y);
    return n < 0 ? NAV_FAR : s_dist[n];
}

/* a direção pelo campo dist (o do jogador ou o do alvo qualquer) */
static bool direction_in(const uint16_t *dist, int32_t x, int32_t y, int32_t z, int32_t *dir_x, int32_t *dir_z) {
    int c = cell_of(x, z);
    if (c < 0) return false;
    int node = node_near(c, y);
    if (node < 0 || dist[node] == NAV_FAR || dist[node] == 0) return false;
    int cx = c % s_w, cz = c / s_w, best = -1;
    uint16_t bd = dist[node];
    for (int k = 0; k < 8; k++) {
        int l = trans_of(node, k);
        if (l == 3) continue;
        uint16_t d = dist[((cz + k_dz[k]) * s_w + cx + k_dx[k]) * NAV_LEVELS + l];
        if (d < bd) {
            bd = d;
            best = k;
        }
    }
    if (best < 0) return false;
    /* para o centro da célula escolhida (Q12) */
    int32_t tx = s_x0 + (cx + k_dx[best]) * NAV_CELL + NAV_CELL / 2 - x;
    int32_t tz = s_z0 + (cz + k_dz[best]) * NAV_CELL + NAV_CELL / 2 - z;
    int32_t ax = tx < 0 ? -tx : tx, az = tz < 0 ? -tz : tz;
    int32_t len = ax > az ? ax + az / 2 : az + ax / 2; /* aproximação da norma (sem raiz) */
    if (len <= 0) return false;
    *dir_x = tx * 4096 / len;
    *dir_z = tz * 4096 / len;
    return true;
}

bool Nav_Direction(int32_t x, int32_t y, int32_t z, int32_t *dir_x, int32_t *dir_z) {
    return s_goal >= 0 && direction_in(s_dist, x, y, z, dir_x, dir_z);
}

/* o campo do alvo qualquer: refeito só quando o alvo muda de nó */
static bool target_field(int32_t tx, int32_t ty, int32_t tz) {
    int g = free_near(cell_of(tx, tz), ty);
    if (g < 0) return false;
    if (g != s_goal_to) {
        s_goal_to = g;
        flow_from(g, s_dist_to);
    }
    return true;
}

bool Nav_DirectionTo(int32_t x, int32_t y, int32_t z, int32_t tx, int32_t ty, int32_t tz, int32_t *dir_x, int32_t *dir_z) {
    return target_field(tx, ty, tz) && direction_in(s_dist_to, x, y, z, dir_x, dir_z);
}

uint16_t Nav_DistanceTo(int32_t x, int32_t y, int32_t z, int32_t tx, int32_t ty, int32_t tz) {
    int c = cell_of(x, z);
    if (c < 0 || !target_field(tx, ty, tz)) return NAV_FAR;
    int n = node_near(c, y);
    return n < 0 ? NAV_FAR : s_dist_to[n];
}
