#define _PSXGTE_NO_INLINE_NORMALCLIP 1
#include "arsenal.h"
#include "font.h"
#include "game_combat.h"
#include "screen.h"
#include "sound_bank.h"
#include <psxgpu.h>
#include <psxpad.h>
#include <stdio.h>
#include <string.h>

const WeaponDef __attribute__((weak)) g_ArsenalWeapons[ARSENAL_MAX_WEAPONS] = {
    { "pistola",  "PISTOLA 9MM",    ARMA_FOGO,     0, 0,  12, 28, 20480, 320, 900,  0,   0,    "TIRO", "ENGAT" },
    { "faca",     "FACA TATICA",    ARMA_MELEE,    0, 0,  0,  34, 1536,  280, 0,    70,  0,    NULL,   NULL },
    { "esping",   "ESPINGARDA",     ARMA_FOGO,     0, 0,  6,  65, 10240, 750, 1200, 0,   0,    "TIRO", "ENGAT" },
    { "granada",  "LANCA-GRANADAS", ARMA_PROJETIL, 0, 0,  4,  85, 14336, 900, 1300, 350, 2048, "TIRO", "ENGAT" },
};
const uint8_t __attribute__((weak)) g_ArsenalWeaponCount = 4;

const ItemMetaDef __attribute__((weak)) g_ArsenalItems[INVENTORY_ITEMS] = {
    { "CHAVE MESTRA",   "Abre portas trancadas do setor.",       ITEM_KIND_CHAVE,    0,   0,   235, 200, 60,  0 },
    { "ERVA VERDE",     "Restaura 45 pontos de vitalidade.",     ITEM_KIND_CURA,     45,  40,  70,  210, 95,  0 },
    { "KIT MEDICO",     "Restaura completamente a vitalidade.",  ITEM_KIND_CURA,     100, 120, 220, 70,  70,  0 },
    { "MUNICAO 9MM",    "Caixa de cartuchos padrao 9mm.",        ITEM_KIND_MUNICAO,  0,   35,  220, 175, 55,  0 },
    { "CARTUCHOS 12",   "Municao pesada para espingarda.",       ITEM_KIND_MUNICAO,  0,   60,  200, 90,  60,  0 },
    { "GRANADAS EXPL.", "Explosivos de impacto em area.",        ITEM_KIND_MUNICAO,  0,   95,  235, 120, 40,  0 },
    { "ANTIDOTO",       "Neutraliza veneno e restaura 25 HP.",   ITEM_KIND_CURA,     25,  50,  80,  160, 235, 0 },
    { "POLVORA",        "Material combinavel para criar balas.", ITEM_KIND_MATERIAL, 0,   25,  140, 140, 155, 0 },
};

const InventoryRecipe __attribute__((weak)) g_ArsenalRecipes[16] = {
    { 2, 1, 2, 1, 3, 1 }, /* 2 Ervas Verdes -> 1 Kit Medico */
    { 8, 1, 8, 1, 4, 5 }, /* 2 Polvoras -> 5 Municoes 9mm */
};
const uint8_t __attribute__((weak)) g_ArsenalRecipeCount = 2;

static int      s_cur_weapon = 0;
static uint16_t s_mag[ARSENAL_MAX_WEAPONS];
static uint32_t s_cooldown_until_ms = 0;
static uint32_t s_reload_until_ms = 0;

/* Estado da tela de inventario visual */
static bool     s_inv_open = false;
static int      s_inv_cursor = 0;
static int      s_inv_combine_src = -1;
static char     s_inv_status[64];

static const WeaponDef *weapon_at(int idx) {
    int n = Arsenal_WeaponCount();
    if (idx < 0 || idx >= n) return NULL;
    return &g_ArsenalWeapons[idx];
}

int Arsenal_WeaponCount(void) {
    int n = g_ArsenalWeaponCount;
    if (n > ARSENAL_MAX_WEAPONS) n = ARSENAL_MAX_WEAPONS;
    return n;
}

void Arsenal_Init(void) {
    s_cur_weapon = 0;
    s_cooldown_until_ms = 0;
    s_reload_until_ms = 0;
    s_inv_open = false;
    s_inv_cursor = 0;
    s_inv_combine_src = -1;
    s_inv_status[0] = '\0';
    int n = Arsenal_WeaponCount();
    for (int i = 0; i < n; i++) s_mag[i] = g_ArsenalWeapons[i].mag_size;
    if (g_ArsenalRecipeCount > 0) Inventory_SetRecipes(g_ArsenalRecipes, g_ArsenalRecipeCount);
}

bool Arsenal_HasWeapon(int idx) {
    const WeaponDef *w = weapon_at(idx);
    if (!w) return false;
    if (w->item_id == 0) return true;
    return Inventory_Count(w->item_id) > 0;
}

int Arsenal_CurrentIndex(void) { return s_cur_weapon; }

const WeaponDef *Arsenal_Current(void) { return weapon_at(s_cur_weapon); }

const WeaponDef *Arsenal_GetWeapon(int idx) { return weapon_at(idx); }

bool Arsenal_Equip(int idx) {
    if (!Arsenal_HasWeapon(idx)) return false;
    s_cur_weapon = idx;
    s_reload_until_ms = 0;
    return true;
}

int Arsenal_Cycle(int dir) {
    int n = Arsenal_WeaponCount();
    if (n <= 0) return -1;
    int step = dir < 0 ? -1 : 1;
    for (int k = 1; k <= n; k++) {
        int cand = (s_cur_weapon + step * k + n * 4) % n;
        if (Arsenal_HasWeapon(cand)) {
            Arsenal_Equip(cand);
            return cand;
        }
    }
    return s_cur_weapon;
}

uint16_t Arsenal_MagCount(int idx) {
    if (idx < 0 || idx >= ARSENAL_MAX_WEAPONS) return 0;
    return s_mag[idx];
}

bool Arsenal_IsReloading(uint32_t now_ms) {
    return s_reload_until_ms > now_ms;
}

bool Arsenal_Reload(uint32_t now_ms) {
    const WeaponDef *w = Arsenal_Current();
    if (!w || w->mag_size == 0) return false;
    uint16_t cur = s_mag[s_cur_weapon];
    if (cur >= w->mag_size) return false;
    uint16_t need = (uint16_t)(w->mag_size - cur);
    if (w->ammo_item > 0) {
        uint32_t avail = Inventory_Count(w->ammo_item);
        if (avail == 0) return false;
        uint32_t take = avail < need ? avail : need;
        Inventory_Remove(w->ammo_item, take);
        s_mag[s_cur_weapon] = (uint16_t)(cur + take);
    } else {
        s_mag[s_cur_weapon] = w->mag_size;
    }
    s_reload_until_ms = now_ms + w->reload_ms;
    if (w->sound_reload && SoundBank_Find(w->sound_reload) >= 0) Sound_Play(w->sound_reload);
    return true;
}

bool Arsenal_TryFire(uint32_t now_ms, const WeaponDef **out_w) {
    const WeaponDef *w = Arsenal_Current();
    if (!w || !Arsenal_HasWeapon(s_cur_weapon)) return false;
    if (now_ms < s_reload_until_ms || now_ms < s_cooldown_until_ms) return false;
    if (w->mag_size > 0) {
        if (s_mag[s_cur_weapon] == 0) {
            if (!Arsenal_Reload(now_ms)) return false;
            return false; /* iniciou recarga */
        }
        s_mag[s_cur_weapon]--;
    } else if (w->ammo_item > 0) {
        if (Inventory_Remove(w->ammo_item, 1u) == 0u) return false;
    }
    s_cooldown_until_ms = now_ms + w->cooldown_ms;
    if (w->sound_fire && SoundBank_Find(w->sound_fire) >= 0) Sound_Play(w->sound_fire);
    if (out_w) *out_w = w;
    return true;
}

const ItemMetaDef *Arsenal_ItemMeta(uint32_t item_id) {
    if (item_id < 1u || item_id > INVENTORY_ITEMS) return NULL;
    return &g_ArsenalItems[item_id - 1u];
}

const char *Arsenal_UseItem(uint32_t item_id) {
    if (item_id < 1u || item_id > INVENTORY_ITEMS || Inventory_Count(item_id) == 0u)
        return "ITEM INDISPONIVEL";
    /* Verifica se algum equipamento do arsenal corresponde a este item */
    int wn = Arsenal_WeaponCount();
    for (int i = 0; i < wn; i++) {
        if (g_ArsenalWeapons[i].item_id == item_id) {
            Arsenal_Equip(i);
            return "ARMA EQUIPADA";
        }
    }
    const ItemMetaDef *m = Arsenal_ItemMeta(item_id);
    if (m && m->kind == ITEM_KIND_CURA && m->heal_hp > 0) {
        int32_t hp = Combat_PlayerHealth();
        int32_t mx = Combat_PlayerMaxHealth();
        if (hp >= mx) return "VIDA JA ESTA CHEIA";
        int32_t nhp = hp + m->heal_hp;
        if (nhp > mx) nhp = mx;
        Combat_SetPlayerHealth(nhp);
        Inventory_Remove(item_id, 1u);
        return "VITALIDADE RESTAURADA";
    }
    return "EXAMINADO COM SUCESSO";
}

/* ---- Tela visual de inventario ---- */

void InvUI_Open(void) {
    s_inv_open = true;
    s_inv_combine_src = -1;
    snprintf(s_inv_status, sizeof(s_inv_status), "X:USAR/EQUIPAR  QUAD:COMBINAR  TRI:ARMA");
}

void InvUI_Close(void) {
    s_inv_open = false;
    s_inv_combine_src = -1;
}

bool InvUI_IsOpen(void) { return s_inv_open; }

void InvUI_Toggle(void) {
    if (s_inv_open) InvUI_Close();
    else InvUI_Open();
}

static uint32_t slot_to_item_id(int slot) { return (uint32_t)(slot + 1); }

bool InvUI_Update(uint16_t pressed, uint32_t now_ms) {
    (void)now_ms;
    if (!s_inv_open) return false;
    if (pressed & (PAD_CIRCLE | PAD_START)) {
        InvUI_Close();
        return false;
    }
    if (pressed & PAD_RIGHT) s_inv_cursor = (s_inv_cursor + 1) & 15;
    if (pressed & PAD_LEFT)  s_inv_cursor = (s_inv_cursor + 15) & 15;
    if (pressed & PAD_DOWN)  s_inv_cursor = (s_inv_cursor + 4) & 15;
    if (pressed & PAD_UP)    s_inv_cursor = (s_inv_cursor + 12) & 15;

    if (pressed & PAD_TRIANGLE) {
        int w = Arsenal_Cycle(1);
        const WeaponDef *wd = Arsenal_GetWeapon(w);
        snprintf(s_inv_status, sizeof(s_inv_status), "EQUIPADA: %.28s", wd && wd->name ? wd->name : "-");
    }
    if (pressed & PAD_CROSS) {
        uint32_t id = slot_to_item_id(s_inv_cursor);
        const char *msg = Arsenal_UseItem(id);
        snprintf(s_inv_status, sizeof(s_inv_status), "%.56s", msg ? msg : "OK");
        s_inv_combine_src = -1;
    }
    if (pressed & PAD_SQUARE) {
        uint32_t id = slot_to_item_id(s_inv_cursor);
        if (s_inv_combine_src < 0) {
            if (Inventory_Count(id) > 0) {
                s_inv_combine_src = (int)id;
                snprintf(s_inv_status, sizeof(s_inv_status), "ESCOLHA O 2o ITEM PARA COMBINAR...");
            } else {
                snprintf(s_inv_status, sizeof(s_inv_status), "SLOT VAZIO PARA COMBINAR");
            }
        } else {
            uint32_t res = Inventory_Combine((uint32_t)s_inv_combine_src, id);
            if (res > 0) {
                const ItemMetaDef *rm = Arsenal_ItemMeta(res);
                snprintf(s_inv_status, sizeof(s_inv_status), "COMBINADO -> %.26s", rm && rm->name ? rm->name : "NOVO ITEM");
            } else {
                snprintf(s_inv_status, sizeof(s_inv_status), "ESSES ITENS NAO COMBINAM");
            }
            s_inv_combine_src = -1;
        }
    }
    return true;
}

static void put_tile(uint32_t *ot, uint8_t *pool, uint32_t *off, uint32_t size,
                     int x, int y, int w, int h, uint8_t r, uint8_t g, uint8_t b) {
    if (*off + sizeof(TILE) > size) return;
    TILE *t = (TILE *)(pool + *off);
    setTile(t);
    setXY0(t, SX(x), SY(y));
    setWH(t, SX(w), SY(h));
    setRGB0(t, r, g, b);
    addPrim(ot, t);
    *off += sizeof(TILE);
}

void InvUI_Render(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size) {
    (void)ot_len;
    if (!s_inv_open || !ot || !pool || !offset) return;

    /* Em OT invertida, adicionamos texto antes e caixas depois no mesmo nivel ot[0] */
    const WeaponDef *cw = Arsenal_Current();
    uint32_t sel_id = slot_to_item_id(s_inv_cursor);
    const ItemMetaDef *sm = Arsenal_ItemMeta(sel_id);
    uint32_t cnt = Inventory_Count(sel_id);

    char hdr[64], info[64];
    snprintf(hdr, sizeof(hdr), "INVENTARIO  |  ARMA: %.20s (%u)", cw && cw->name ? cw->name : "-", (unsigned)Arsenal_MagCount(s_cur_weapon));
    if (cnt > 0 && sm && sm->name) {
        snprintf(info, sizeof(info), "%.24s x%u - %.28s", sm->name, (unsigned)cnt, sm->desc ? sm->desc : "");
    } else {
        snprintf(info, sizeof(info), "SLOT %02d VAZIO", s_inv_cursor + 1);
    }

    bool gpu_txt = Font_HasBitmap();
    if (gpu_txt) {
        Font_DrawUiText(ot, pool, offset, pool_size, 3, hdr, 26, 26, 245, 225, 130);
        Font_DrawUiText(ot, pool, offset, pool_size, 3, info, 26, 178, 220, 235, 255);
        Font_DrawUiText(ot, pool, offset, pool_size, 3, s_inv_status, 26, 196, 170, 235, 170);
    } else {
        FntPrint(-1, "\n\n  %s\n", Text_Ascii(hdr));
        FntPrint(-1, "\n\n\n\n\n\n\n\n\n\n\n\n\n\n  %s\n  %s\n", Text_Ascii(info), Text_Ascii(s_inv_status));
    }

    /* Desenho da grade 4x4 (frente primeiro -> fundo por ultimo em ot[0]) */
    for (int i = 0; i < 16; i++) {
        int gx = 32 + (i % 4) * 64;
        int gy = 48 + (i / 4) * 30;
        uint32_t id = slot_to_item_id(i);
        uint32_t q = Inventory_Count(id);
        const ItemMetaDef *im = Arsenal_ItemMeta(id);
        bool sel = (i == s_inv_cursor);
        bool comb = (s_inv_combine_src == (int)id);
        if (sel || comb) {
            put_tile(ot, pool, offset, pool_size, gx - 2, gy - 2, 56, 26,
                     comb ? 80 : 250, comb ? 235 : 220, comb ? 245 : 70);
        }
        if (q > 0 && im) {
            put_tile(ot, pool, offset, pool_size, gx + 4, gy + 4, 14, 14, im->r, im->g, im->b);
        }
        put_tile(ot, pool, offset, pool_size, gx, gy, 52, 22,
                 q > 0 ? 34 : 20, q > 0 ? 44 : 22, q > 0 ? 64 : 32);
    }

    /* Painel de fundo e bordas */
    put_tile(ot, pool, offset, pool_size, 18, 20, 284, 196, 14, 18, 28);
    put_tile(ot, pool, offset, pool_size, 16, 18, 288, 200, 95, 140, 210);
}

int Arsenal_SelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size, char *msg, int max) {
    uint16_t snap[INVENTORY_ITEMS];
    Inventory_Get(snap);
    int32_t hp_before = Combat_PlayerHealth();
    int bad = 0;

    Arsenal_Init();
    Inventory_Clear();
    Inventory_Add(2u, 2u); /* 2 Ervas Verdes */
    Inventory_Add(4u, 6u); /* 6 Municoes */

    int w0 = Arsenal_CurrentIndex();
    int w1 = Arsenal_Cycle(1);
    if (w1 == w0 || Arsenal_CurrentIndex() != w1) bad++;

    Arsenal_Equip(0);
    const WeaponDef *fired = NULL;
    uint16_t mag_before = Arsenal_MagCount(0);
    if (!Arsenal_TryFire(1000u, &fired) || !fired || Arsenal_MagCount(0) != mag_before - 1u) bad++;

    uint32_t res = Inventory_Combine(2u, 2u);
    if (res != 3u || Inventory_Count(3u) != 1u) bad++;

    Combat_SetPlayerHealth(40);
    Arsenal_UseItem(3u);
    if (Combat_PlayerHealth() <= 40) bad++;

    InvUI_Open();
    InvUI_Update(PAD_RIGHT, 1200u);
    uint32_t off = 0;
    InvUI_Render(ot, ot_len, pool, &off, pool_size);
    InvUI_Close();
    if (off == 0) bad++;

    Inventory_Set(snap);
    Combat_SetPlayerHealth(hp_before);
    snprintf(msg, (size_t)max, "armas=%d ciclo=%d->%d comb=%u ui=%uB", Arsenal_WeaponCount(), w0, w1, (unsigned)res, (unsigned)off);
    return bad == 0 ? 1 : 0;
}
