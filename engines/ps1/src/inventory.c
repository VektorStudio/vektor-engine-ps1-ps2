#include "inventory.h"

#include <stdio.h>
#include <string.h>

static uint16_t s_count[INVENTORY_ITEMS];

void Inventory_Clear(void) { memset(s_count, 0, sizeof(s_count)); }

bool Inventory_Add(uint32_t item_id, uint32_t n) {
    if (item_id < 1u || item_id > INVENTORY_ITEMS || n == 0u) return false;
    uint32_t v = s_count[item_id - 1u] + n;
    s_count[item_id - 1u] = (uint16_t)(v > INVENTORY_MAX ? INVENTORY_MAX : v);
    return true;
}

uint32_t Inventory_Remove(uint32_t item_id, uint32_t n) {
    if (item_id < 1u || item_id > INVENTORY_ITEMS) return 0u;
    uint32_t have = s_count[item_id - 1u], take = n < have ? n : have;
    s_count[item_id - 1u] = (uint16_t)(have - take);
    return take;
}

uint32_t Inventory_Count(uint32_t item_id) {
    return item_id >= 1u && item_id <= INVENTORY_ITEMS ? s_count[item_id - 1u] : 0u;
}

void Inventory_Get(uint16_t out[INVENTORY_ITEMS]) { memcpy(out, s_count, sizeof(s_count)); }

void Inventory_Set(const uint16_t in[INVENTORY_ITEMS]) {
    for (uint32_t i = 0; i < INVENTORY_ITEMS; i++) s_count[i] = in[i] > INVENTORY_MAX ? (uint16_t)INVENTORY_MAX : in[i];
}

void Inventory_FromBits(uint32_t items) {
    for (uint32_t i = 0; i < INVENTORY_ITEMS; i++) s_count[i] = (items >> i) & 1u ? 1u : 0u;
}

/* F49: as combinações e o segredo da inspeção */
static const InventoryRecipe *s_rec;
static int s_rec_n;

void Inventory_SetRecipes(const InventoryRecipe *tab, int n) {
    s_rec = tab;
    s_rec_n = tab ? n : 0;
}

uint32_t Inventory_Combine(uint32_t a, uint32_t b) {
    for (int i = 0; i < s_rec_n; i++) {
        const InventoryRecipe *r = &s_rec[i];
        uint32_t qa = r->qa, qb = r->qb;
        if (r->a == a && r->b == b) {
        } else if (r->a == b && r->b == a) {
            qa = r->qb;
            qb = r->qa;
        } else
            continue;
        if (a == b ? Inventory_Count(a) < qa + qb : Inventory_Count(a) < qa || Inventory_Count(b) < qb) return 0u;
        Inventory_Remove(a, qa);
        Inventory_Remove(b, qb);
        Inventory_Add(r->res, r->qres);
        return r->res;
    }
    return 0u;
}

uint32_t Inventory_Reveal(const InventorySecret *s, int giro_item) {
    int d = (giro_item - s->giro) & 4095;
    if (d > 2048) d = 4096 - d;
    if (d > s->folga || Inventory_Count(s->item) == 0u) return 0u;
    Inventory_Remove(s->item, 1u);
    Inventory_Add(s->novo, 1u);
    return s->novo;
}

int Inventory_CombineTest(char *msg, int max) {
    /* 1 pólvora + 1 cartucho = 1 bala; 2 ervas iguais = 1 remédio; a caixa (5) com o símbolo no giro 1024 vira a chave (6) */
    static const InventoryRecipe tab[2] = { { 1, 1, 2, 1, 3, 1 }, { 4, 1, 4, 1, 7, 1 } };
    static const InventorySecret seg = { 5, 6, 1024, 128 };
    uint16_t guardado[INVENTORY_ITEMS];
    Inventory_Get(guardado);
    const InventoryRecipe *rec_antes = s_rec;
    int rec_n_antes = s_rec_n;
    Inventory_Clear();
    Inventory_SetRecipes(tab, 2);
    Inventory_Add(1, 2);
    Inventory_Add(2, 1);
    Inventory_Add(4, 3);
    Inventory_Add(5, 1);
    uint32_t r1 = Inventory_Combine(2, 1);                                 /* a ordem trocada vale */
    uint32_t r2 = Inventory_Combine(1, 2);                                 /* sem cartucho: nada */
    uint32_t r3 = Inventory_Combine(4, 4), r4 = Inventory_Combine(4, 4);   /* 3 ervas: 1 remédio e sobra 1 */
    uint32_t r5 = Inventory_Combine(1, 4);                                 /* sem receita */
    uint32_t s1 = Inventory_Reveal(&seg, 3000);                            /* de costas: nada */
    uint32_t s2 = Inventory_Reveal(&seg, 1100);                            /* de frente: a chave */
    uint32_t s3 = Inventory_Reveal(&seg, 1024);                            /* a caixa já foi */
    int ok = r1 == 3u && r2 == 0u && r3 == 7u && r4 == 0u && r5 == 0u && s1 == 0u && s2 == 6u && s3 == 0u &&
             Inventory_Count(1) == 1u && Inventory_Count(2) == 0u && Inventory_Count(3) == 1u && Inventory_Count(4) == 1u &&
             Inventory_Count(7) == 1u && Inventory_Count(5) == 0u && Inventory_Count(6) == 1u;
    snprintf(msg, (size_t)max, "combinar %u %u %u %u %u, segredo %u %u %u; polvora %u bala %u ervas %u remedio %u chave %u",
             (unsigned)r1, (unsigned)r2, (unsigned)r3, (unsigned)r4, (unsigned)r5, (unsigned)s1, (unsigned)s2, (unsigned)s3,
             (unsigned)Inventory_Count(1), (unsigned)Inventory_Count(3), (unsigned)Inventory_Count(4), (unsigned)Inventory_Count(7),
             (unsigned)Inventory_Count(6));
    Inventory_Set(guardado);
    Inventory_SetRecipes(rec_antes, rec_n_antes);
    return ok;
}
