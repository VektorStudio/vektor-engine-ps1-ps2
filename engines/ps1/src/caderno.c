/* G9 (27/10): o caderno do jogador (ver caderno.h). */
#include "caderno.h"
#include "font.h"
#include "lang.h"
#include "interaction.h"
#include "room_state.h"
#include "screen.h"
#include <psxgte.h>
#include <psxgpu.h>
#include <psxpad.h>
#include <string.h>

static CadernoDados s_d;
static bool s_aberto;
static uint32_t s_pagina;
static const RoomDefinition *s_mapa_sala; /* a sala do último mapa desenhado (o nome na página) */
static int32_t s_seta[4];                 /* a ponta e o meio da base da última seta (autoteste) */

static int32_t indice_da_sala(const RoomDefinition *room) {
    if (!room) return -1;
    for (uint32_t i = 0; i < g_WorldRoomCount && i < CADERNO_SALAS; i++) {
        if (&g_WorldRooms[i] == room || g_WorldRooms[i].id == room->id) return (int32_t)i;
    }
    return -1;
}

void Caderno_NovoJogo(void) {
    memset(&s_d, 0, sizeof(s_d));
    s_aberto = false;
    s_pagina = 0;
}

void Caderno_Sala(const RoomDefinition *room) {
    int32_t i = indice_da_sala(room);
    if (i >= 0) s_d.salas[i >> 5] |= 1u << (i & 31);
}

void Caderno_Nota(const RoomDefinition *room, uint32_t interacao) {
    int32_t i = indice_da_sala(room);
    if (i < 0 || interacao > 15u) return;
    uint16_t k = (uint16_t)((uint32_t)i * 16u + interacao);
    for (uint32_t n = 0; n < s_d.notas_n; n++) {
        if (s_d.notas[n] == k) return; /* já lida */
    }
    if (s_d.notas_n < CADERNO_NOTAS) s_d.notas[s_d.notas_n++] = k;
}

const CadernoDados *Caderno_Dados(void) { return &s_d; }

static const RoomInteraction *nota(uint16_t k) {
    uint32_t sala = k / 16u, it = k % 16u;
    if (sala >= g_WorldRoomCount) return NULL;
    const RoomDefinition *r = &g_WorldRooms[sala];
    if (it >= r->interaction_count || !r->interactions || r->interactions[it].kind != 0) return NULL;
    return &r->interactions[it];
}

bool Caderno_Carregar(const CadernoDados *d) {
    if (!d || d->notas_n > CADERNO_NOTAS) return false;
    for (uint32_t n = 0; n < d->notas_n; n++) {
        if (!nota(d->notas[n])) return false; /* o jogo mudou: o caderno do save não serve */
    }
    s_d = *d;
    return true;
}

uint32_t Caderno_SalasVistas(void) {
    uint32_t n = 0;
    for (uint32_t i = 0; i < g_WorldRoomCount && i < CADERNO_SALAS; i++) n += (s_d.salas[i >> 5] >> (i & 31)) & 1u;
    return n;
}

bool Caderno_Aberto(void) { return s_aberto; }

void Caderno_Abrir(bool on) {
    s_aberto = on;
    s_pagina = 0;
}

uint32_t Caderno_Pagina(void) { return s_pagina; }

void Caderno_Botoes(uint16_t apertou) {
    if (!s_aberto) return;
    uint32_t paginas = 2u + s_d.notas_n; /* o mapa, as salas e as notas */
    if (apertou & PAD_RIGHT) s_pagina = (s_pagina + 1u) % paginas;
    else if (apertou & PAD_LEFT) s_pagina = (s_pagina + paginas - 1u) % paginas;
    else if (apertou & (PAD_CROSS | PAD_CIRCLE | PAD_SELECT)) s_aberto = false;
}

void Caderno_Desenhar(void) {
    if (!s_aberto) return;
    uint32_t paginas = 2u + s_d.notas_n;
    FntPrint(-1, "\n  == %s ==   %u/%u\n\n", Lang_Text("CADERNO"), (unsigned)(s_pagina + 1u), (unsigned)paginas);
    if (s_pagina == 0) {
        /* o mapa vem por primitivas (Caderno_DesenharMapa); aqui só o nome da sala, por cima */
        const RoomDefinition *r = s_mapa_sala;
        FntPrint(-1, "  %s: %.24s\n", Lang_Text("MAPA"), Text_Ascii(r && r->name ? r->name : "?"));
        Text_BiosPad(1);
        FntPrint(-1, "\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n");
    } else if (s_pagina == 1) {
        FntPrint(-1, "  %s: %u / %u\n\n", Lang_Text("SALAS"), (unsigned)Caderno_SalasVistas(), (unsigned)g_WorldRoomCount);
        uint32_t linhas = 0;
        for (uint32_t i = 0; i < g_WorldRoomCount && i < CADERNO_SALAS && linhas < 16u; i++) {
            if (!((s_d.salas[i >> 5] >> (i & 31)) & 1u)) continue;
            const char *nome = g_WorldRooms[i].name ? g_WorldRooms[i].name : "?";
            FntPrint(-1, "  - %.30s\n", Text_Ascii(nome));
            linhas++;
        }
        FntPrint(-1, "\n  %s: %u\n", Lang_Text("NOTAS LIDAS"), (unsigned)s_d.notas_n);
    } else {
        const RoomInteraction *it = nota(s_d.notas[s_pagina - 2u]);
        const RoomDefinition *r = &g_WorldRooms[s_d.notas[s_pagina - 2u] / 16u];
        FntPrint(-1, "  %.30s\n\n", Text_Ascii(r->name ? r->name : "?"));
        for (uint32_t l = 0; it && l < it->line_count && l < 3u; l++) FntPrint(-1, "  %s\n", Text_Ascii(it->lines[l] ? it->lines[l] : ""));
    }
    FntPrint(-1, "\n  < >  %s     X  %s\n", Lang_Text("FOLHEAR"), Lang_Text("FECHAR"));
}

/* 30/10: o mapa da sala (ver caderno.h) */
static bool mapa_poe(uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size, uint32_t z, int32_t x0, int32_t y0,
                     int32_t x1, int32_t y1, uint8_t r, uint8_t g, uint8_t b) {
    if (*offset + sizeof(POLY_F4) > pool_size) return false;
    POLY_F4 *p = (POLY_F4 *)(pool + *offset);
    if (x1 - x0 < 1) x1 = x0 + 1; /* a parede fina ainda aparece (1 pixel) */
    if (y1 - y0 < 1) y1 = y0 + 1;
    setPolyF4(p);
    setRGB0(p, r, g, b);
    setXY4(p, x0, y0, x1, y0, x0, y1, x1, y1);
    addPrim(ot + z, p);
    *offset += sizeof(POLY_F4);
    return true;
}

void Caderno_MapaSeta(int32_t *ponta_x, int32_t *ponta_y, int32_t *base_x, int32_t *base_y) {
    *ponta_x = s_seta[0];
    *ponta_y = s_seta[1];
    *base_x = s_seta[2];
    *base_y = s_seta[3];
}

uint32_t Caderno_DesenharMapa(uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size, const RoomDefinition *room,
                              int32_t px, int32_t pz, int32_t yaw) {
    s_mapa_sala = room;
    if (!room) return 0;
    /* o tamanho da sala no chão: a 1ª caixa (os limites) ou, sem ela, o que as caixas de colisão cobrem */
    int32_t ax0, az0, ax1, az1;
    if (room->aabbs && room->aabb_count) {
        ax0 = room->aabbs[0].min.vx, az0 = room->aabbs[0].min.vz, ax1 = room->aabbs[0].max.vx, az1 = room->aabbs[0].max.vz;
    } else if (room->colliders && room->collider_count) {
        ax0 = az0 = 32767, ax1 = az1 = -32768;
        for (uint32_t i = 0; i < room->collider_count; i++) {
            const RoomCollider *c = &room->colliders[i];
            if (c->x0 < ax0) ax0 = c->x0;
            if (c->z0 < az0) az0 = c->z0;
            if (c->x1 > ax1) ax1 = c->x1;
            if (c->z1 > az1) az1 = c->z1;
        }
    } else {
        return 0;
    }
    int32_t ww = ax1 - ax0, wh = az1 - az0;
    if (ww < 256) ww = 256;
    if (wh < 256) wh = 256;
    /* a escala que cabe nos dois lados (pixels por unidade em Q10) e o meio */
    int32_t sx = (int32_t)(((uint32_t)SX(MAPA_W) << 10) / (uint32_t)ww), sy = (int32_t)(((uint32_t)SY(MAPA_H) << 10) / (uint32_t)wh);
    int32_t s = sx < sy ? sx : sy;
    if (s < 1) s = 1;
    int32_t mx = (ax0 + ax1) / 2, mz = (az0 + az1) / 2;
    int32_t cx = SX(MAPA_X0 + MAPA_W / 2), cy = SY(MAPA_Y0 + MAPA_H / 2);
#define MAPA_TX(x) (cx + ((((int32_t)(x)) - mx) * s >> 10))
#define MAPA_TY(z) (cy - ((((int32_t)(z)) - mz) * s >> 10))
    uint32_t n = 0;
    /* a seta do jogador (na frente de tudo): a ponta 9 pixels à frente, a base 5 atrás e 5 para cada lado */
    {
        int32_t fx = isin(yaw), fz = icos(yaw); /* a frente no chão (Q12) */
        int32_t ox = MAPA_TX(px), oy = MAPA_TY(pz);
        int32_t dx = fx * 9 >> 12, dy = -(fz * 9) >> 12, bx = -(fx * 5) >> 12, by = (fz * 5) >> 12;
        int32_t lx = fz * 5 >> 12, ly = fx * 5 >> 12; /* o lado (a frente girada 90 graus, na tela) */
        if (*offset + sizeof(POLY_F3) <= pool_size) {
            POLY_F3 *t = (POLY_F3 *)(pool + *offset);
            setPolyF3(t);
            setRGB0(t, 250, 210, 40);
            setXY3(t, ox + dx, oy + dy, ox + bx + lx, oy + by + ly, ox + bx - lx, oy + by - ly);
            addPrim(ot + 0, t);
            *offset += sizeof(POLY_F3);
            n++;
        }
        s_seta[0] = ox + dx, s_seta[1] = oy + dy, s_seta[2] = ox + bx, s_seta[3] = oy + by;
    }
    /* as portas: verde; vermelha = trancada (precisa de um item que o jogador não tem) */
    for (uint32_t i = 0; room->portals && i < room->portal_count; i++) {
        const PortalDefinition *d = &room->portals[i];
        bool trancada = d->requires_item && !Interaction_Has(d->requires_item);
        int32_t x0 = MAPA_TX(d->trigger_box.min.vx), x1 = MAPA_TX(d->trigger_box.max.vx);
        int32_t y0 = MAPA_TY(d->trigger_box.max.vz), y1 = MAPA_TY(d->trigger_box.min.vz);
        if (mapa_poe(ot, pool, offset, pool_size, 1, x0, y0, x1, y1, trancada ? 200 : 40, trancada ? 40 : 170, 50)) n++;
    }
    /* as paredes e os móveis (as caixas de colisão que não são chão e ainda estão lá) */
    for (uint32_t i = 0; room->colliders && i < room->collider_count; i++) {
        const RoomCollider *c = &room->colliders[i];
        if (c->flags & COLLIDER_PISO) continue;
        if (c->item_id && Interaction_Has(c->item_id)) continue;                                  /* o item já foi pego */
        if (COLLIDER_ENTITY(c) && RoomState_Hidden(room->id, COLLIDER_ENTITY(c) - 1u)) continue; /* escondida pelo script */
        if (mapa_poe(ot, pool, offset, pool_size, 1, MAPA_TX(c->x0), MAPA_TY(c->z1), MAPA_TX(c->x1), MAPA_TY(c->z0), 150, 146, 132)) n++;
    }
    /* o piso da sala e, atrás, o fundo do mapa */
    if (mapa_poe(ot, pool, offset, pool_size, 2, MAPA_TX(ax0), MAPA_TY(az1), MAPA_TX(ax1), MAPA_TY(az0), 34, 36, 46)) n++;
    if (mapa_poe(ot, pool, offset, pool_size, 2, SX(MAPA_X0 - 4), SY(MAPA_Y0 - 4), SX(MAPA_X0 + MAPA_W + 4), SY(MAPA_Y0 + MAPA_H + 4), 8, 8, 12)) n++;
#undef MAPA_TX
#undef MAPA_TY
    return n;
}
