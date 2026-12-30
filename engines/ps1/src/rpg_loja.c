#define _PSXGTE_NO_INLINE_NORMALCLIP 1
#include "rpg_loja.h"
#include "arsenal.h"
#include "font.h"
#include "game_combat.h"
#include "inventory.h"
#include "screen.h"
#include "script_vm.h"
#include <psxgpu.h>
#include <psxpad.h>
#include <stdio.h>
#include <string.h>

const RpgStats __attribute__((weak)) g_RpgInitialStats = {
    120, 0, 1, 24, 24, 14, 6, 12, 0
};

const RpgSpellDef __attribute__((weak)) g_RpgSpells[RPG_MAX_SPELLS] = {
    { "IGNIS",    6,  32, 0, 245, 110, 40 },
    { "CURA",     5, -40, 0, 75,  235, 125 },
    { "TROVAO",   10, 52, 1, 130, 200, 255 },
};
const uint8_t __attribute__((weak)) g_RpgSpellCount = 3;

const RpgShopDef __attribute__((weak)) g_RpgShops[RPG_MAX_SHOPS] = {
    { "MERCADOR CENTRAL", 4, { 2, 3, 4, 7, 0, 0 }, { 40, 120, 35, 50, 0, 0 } },
};
const uint8_t __attribute__((weak)) g_RpgShopCount = 1;

static RpgStats s_rpg;

/* Estado da loja */
static bool    s_shop_open = false;
static uint8_t s_shop_id = 0;
static int     s_shop_cur = 0;
static char    s_shop_msg[56];

/* Estado da batalha por turnos */
typedef struct {
    bool     active;
    uint8_t  enemy_id;
    uint8_t  win_flag;
    int      menu_cur;
    int32_t  ehp, ehp_max;
    int16_t  eatk, edef;
    uint16_t rew_xp, rew_gold;
    uint32_t enemy_wait_ms;
    bool     player_turn;
    char     log[64];
} TurnBattleState;

static TurnBattleState s_bat;

void Rpg_NewGame(void) {
    s_rpg = g_RpgInitialStats;
    if (s_rpg.level == 0) s_rpg.level = 1;
    s_shop_open = false;
    memset(&s_bat, 0, sizeof(s_bat));
}

const RpgStats *Rpg_Stats(void) { return &s_rpg; }
void Rpg_SetStats(const RpgStats *in) { if (in) s_rpg = *in; }

void Rpg_AddGold(int32_t delta) {
    int32_t ng = s_rpg.gold + delta;
    s_rpg.gold = ng < 0 ? 0 : ng;
}

uint32_t Rpg_XpForNext(uint16_t level) {
    uint32_t l = level < 1 ? 1u : level;
    return l * l * 50u;
}

int Rpg_AddXp(uint32_t xp) {
    s_rpg.xp += xp;
    int ups = 0;
    while (s_rpg.level < 99 && s_rpg.xp >= Rpg_XpForNext(s_rpg.level)) {
        s_rpg.level++;
        s_rpg.mp_max += 6;
        s_rpg.mp = s_rpg.mp_max;
        s_rpg.atk += 3;
        s_rpg.def += 2;
        s_rpg.spd += 2;
        s_rpg.hp_bonus += 15;
        ups++;
    }
    return ups;
}

bool Rpg_CastSpell(int idx, int32_t *out_power) {
    if (idx < 0 || idx >= (int)g_RpgSpellCount || idx >= RPG_MAX_SPELLS) return false;
    const RpgSpellDef *sp = &g_RpgSpells[idx];
    if (s_rpg.mp < (int16_t)sp->mp_cost) return false;
    s_rpg.mp = (int16_t)(s_rpg.mp - sp->mp_cost);
    if (sp->power < 0) {
        int32_t cur = Combat_PlayerHealth() + (-sp->power);
        int32_t mx = Combat_PlayerMaxHealth();
        Combat_SetPlayerHealth(cur > mx ? mx : cur);
    }
    if (out_power) *out_power = sp->power;
    return true;
}

/* ---- Loja ---- */

void Loja_Open(uint8_t shop_id) {
    s_shop_open = true;
    s_shop_id = shop_id < g_RpgShopCount ? shop_id : 0;
    s_shop_cur = 0;
    snprintf(s_shop_msg, sizeof(s_shop_msg), "X:COMPRAR   QUAD:VENDER   CIRC:SAIR");
}

void Loja_Close(void) { s_shop_open = false; }
bool Loja_IsOpen(void) { return s_shop_open; }

bool Loja_Update(uint16_t pressed) {
    if (!s_shop_open) return false;
    const RpgShopDef *sh = &g_RpgShops[s_shop_id];
    int cnt = sh->count > RPG_SHOP_ITEMS ? RPG_SHOP_ITEMS : sh->count;
    if (cnt <= 0 || (pressed & (PAD_CIRCLE | PAD_START))) { Loja_Close(); return false; }
    if (pressed & PAD_DOWN) s_shop_cur = (s_shop_cur + 1) % cnt;
    if (pressed & PAD_UP)   s_shop_cur = (s_shop_cur + cnt - 1) % cnt;

    uint32_t item_id = sh->items[s_shop_cur];
    uint16_t price = sh->prices[s_shop_cur];
    if (pressed & PAD_CROSS) {
        if (s_rpg.gold >= (int32_t)price && item_id >= 1u && item_id <= INVENTORY_ITEMS) {
            Rpg_AddGold(-(int32_t)price);
            Inventory_Add(item_id, 1u);
            snprintf(s_shop_msg, sizeof(s_shop_msg), "COMPROU ITEM #%u POR %uG", (unsigned)item_id, (unsigned)price);
        } else {
            snprintf(s_shop_msg, sizeof(s_shop_msg), "OURO INSUFICIENTE (%dG)", (int)s_rpg.gold);
        }
    }
    if (pressed & PAD_SQUARE) {
        if (item_id >= 1u && Inventory_Count(item_id) > 0) {
            Inventory_Remove(item_id, 1u);
            int32_t val = (int32_t)(price / 2u);
            if (val < 1) val = 1;
            Rpg_AddGold(val);
            snprintf(s_shop_msg, sizeof(s_shop_msg), "VENDEU ITEM #%u POR +%dG", (unsigned)item_id, (int)val);
        } else {
            snprintf(s_shop_msg, sizeof(s_shop_msg), "VOCE NAO POSSUI ESSE ITEM");
        }
    }
    return true;
}

void Loja_Render(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size) {
    (void)ot_len;
    if (!s_shop_open || !ot || !pool || !offset) return;
    const RpgShopDef *sh = &g_RpgShops[s_shop_id];
    int cnt = sh->count > RPG_SHOP_ITEMS ? RPG_SHOP_ITEMS : sh->count;

    char head[64];
    snprintf(head, sizeof(head), "%.28s  |  OURO: %dG", sh->title ? sh->title : "LOJA", (int)s_rpg.gold);
    Font_DrawUiText(ot, pool, offset, pool_size, 3, head, 30, 34, 250, 225, 110);

    for (int i = 0; i < cnt; i++) {
        const ItemMetaDef *im = Arsenal_ItemMeta(sh->items[i]);
        char line[64];
        snprintf(line, sizeof(line), "%s %-22s  %4uG (TEM %u)",
                 i == s_shop_cur ? ">" : " ",
                 im && im->name ? im->name : "ITEM",
                 (unsigned)sh->prices[i],
                 (unsigned)Inventory_Count(sh->items[i]));
        Font_DrawUiText(ot, pool, offset, pool_size, 3, line, 32, 62 + i * 18,
                        i == s_shop_cur ? 255 : 210, i == s_shop_cur ? 245 : 220, i == s_shop_cur ? 130 : 235);
    }
    Font_DrawUiText(ot, pool, offset, pool_size, 3, s_shop_msg, 30, 188, 175, 240, 175);

    if (*offset + sizeof(TILE) * 2 <= pool_size) {
        TILE *bg = (TILE *)(pool + *offset);
        setTile(bg); setXY0(bg, SX(22), SY(26)); setWH(bg, SX(276), SY(184));
        setRGB0(bg, 14, 18, 28); addPrim(ot, bg); *offset += sizeof(TILE);
        TILE *bd = (TILE *)(pool + *offset);
        setTile(bd); setXY0(bd, SX(20), SY(24)); setWH(bd, SX(280), SY(188));
        setRGB0(bd, 210, 175, 75); addPrim(ot, bd); *offset += sizeof(TILE);
    }
}

/* ---- Batalha por turnos ---- */

void Batalha_Start(uint8_t enemy_template, uint8_t win_flag) {
    memset(&s_bat, 0, sizeof(s_bat));
    s_bat.active = true;
    s_bat.enemy_id = enemy_template;
    s_bat.win_flag = win_flag;
    s_bat.ehp_max = s_bat.ehp = 60 + (int32_t)enemy_template * 35;
    s_bat.eatk = (int16_t)(10 + enemy_template * 5);
    s_bat.edef = (int16_t)(3 + enemy_template * 2);
    s_bat.rew_xp = (uint16_t)(40 + enemy_template * 35);
    s_bat.rew_gold = (uint16_t)(30 + enemy_template * 25);
    s_bat.player_turn = true;
    snprintf(s_bat.log, sizeof(s_bat.log), "BATALHA INICIADA! SEU TURNO.");
}

bool Batalha_Active(void) { return s_bat.active; }

bool Batalha_Update(uint16_t pressed, uint32_t dt_ms) {
    if (!s_bat.active) return false;
    if (!s_bat.player_turn) {
        if (s_bat.enemy_wait_ms > dt_ms) {
            s_bat.enemy_wait_ms -= dt_ms;
            return true;
        }
        int32_t dmg = (int32_t)s_bat.eatk - (int32_t)(s_rpg.def / 2);
        if (dmg < 2) dmg = 2;
        int32_t hp = Combat_PlayerHealth() - dmg;
        if (hp < 1) hp = 1;
        Combat_SetPlayerHealth(hp);
        s_bat.player_turn = true;
        snprintf(s_bat.log, sizeof(s_bat.log), "INIMIGO ATACOU! -%d HP", (int)dmg);
        return true;
    }

    if (pressed & PAD_DOWN) s_bat.menu_cur = (s_bat.menu_cur + 1) & 3;
    if (pressed & PAD_UP)   s_bat.menu_cur = (s_bat.menu_cur + 3) & 3;
    if (pressed & PAD_CROSS) {
        if (s_bat.menu_cur == 0) { /* ATACAR */
            int32_t dmg = (int32_t)s_rpg.atk * 2 - (int32_t)s_bat.edef;
            if (dmg < 5) dmg = 5;
            s_bat.ehp -= dmg;
            snprintf(s_bat.log, sizeof(s_bat.log), "ATAQUE CAUSOU %d DE DANO!", (int)dmg);
            s_bat.player_turn = false;
            s_bat.enemy_wait_ms = 550u;
        } else if (s_bat.menu_cur == 1) { /* MAGIA */
            int32_t pwr = 0;
            if (Rpg_CastSpell(0, &pwr) && pwr > 0) {
                s_bat.ehp -= pwr;
                snprintf(s_bat.log, sizeof(s_bat.log), "MAGIA IGNIS CAUSOU %d!", (int)pwr);
                s_bat.player_turn = false;
                s_bat.enemy_wait_ms = 550u;
            } else {
                snprintf(s_bat.log, sizeof(s_bat.log), "MP INSUFICIENTE!");
            }
        } else if (s_bat.menu_cur == 2) { /* ITEM (ERVA) */
            if (Inventory_Count(2u) > 0) {
                Arsenal_UseItem(2u);
                snprintf(s_bat.log, sizeof(s_bat.log), "USOU ERVA VERDE!");
                s_bat.player_turn = false;
                s_bat.enemy_wait_ms = 550u;
            } else {
                snprintf(s_bat.log, sizeof(s_bat.log), "SEM ITENS DE CURA!");
            }
        } else { /* FUGIR */
            s_bat.active = false;
            return false;
        }
        if (s_bat.ehp <= 0) {
            Rpg_AddGold(s_bat.rew_gold);
            Rpg_AddXp(s_bat.rew_xp);
            if (s_bat.win_flag > 0) Script_SetFlags(Script_Flags() | (1u << ((s_bat.win_flag - 1u) & 31u)));
            s_bat.active = false;
            return false;
        }
    }
    return true;
}

void Batalha_Render(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size) {
    (void)ot_len;
    if (!s_bat.active || !ot || !pool || !offset) return;
    static const char *const cmds[4] = { "ATACAR", "MAGIA", "ITEM", "FUGIR" };
    char st[64];
    snprintf(st, sizeof(st), "NV %u  HP %d  MP %d/%d  |  INIMIGO %d/%d",
             (unsigned)s_rpg.level, (int)Combat_PlayerHealth(), (int)s_rpg.mp, (int)s_rpg.mp_max,
             (int)(s_bat.ehp < 0 ? 0 : s_bat.ehp), (int)s_bat.ehp_max);
    Font_DrawUiText(ot, pool, offset, pool_size, 3, st, 24, 24, 245, 225, 130);
    Font_DrawUiText(ot, pool, offset, pool_size, 3, s_bat.log, 24, 134, 235, 240, 255);
    for (int i = 0; i < 4; i++) {
        char line[24];
        snprintf(line, sizeof(line), "%s %s", i == s_bat.menu_cur ? ">" : " ", cmds[i]);
        Font_DrawUiText(ot, pool, offset, pool_size, 3, line, 28, 154 + i * 14,
                        i == s_bat.menu_cur ? 255 : 195, i == s_bat.menu_cur ? 235 : 205, i == s_bat.menu_cur ? 95 : 225);
    }

    if (*offset + sizeof(TILE) * 3 <= pool_size) {
        /* Representacao do adversario no centro + caixa inferior */
        TILE *en = (TILE *)(pool + *offset);
        setTile(en); setXY0(en, SX(144), SY(62)); setWH(en, SX(32), SY(48));
        setRGB0(en, 200, 75, 85); addPrim(ot, en); *offset += sizeof(TILE);

        TILE *bx = (TILE *)(pool + *offset);
        setTile(bx); setXY0(bx, SX(16), SY(128)); setWH(bx, SX(288), SY(90));
        setRGB0(bx, 18, 26, 48); addPrim(ot, bx); *offset += sizeof(TILE);

        TILE *bg = (TILE *)(pool + *offset);
        setTile(bg); setXY0(bg, SX(14), SY(16)); setWH(bg, SX(292), SY(204));
        setRGB0(bg, 10, 14, 24); addPrim(ot, bg); *offset += sizeof(TILE);
    }
}

int RpgLoja_SelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size, char *msg, int max) {
    int bad = 0;
    uint16_t snap[INVENTORY_ITEMS];
    Inventory_Get(snap);
    int32_t hp_before = Combat_PlayerHealth();
    Inventory_Clear();
    Rpg_NewGame();

    int ups = Rpg_AddXp(120u);
    if (ups < 1 || Rpg_Stats()->level < 2u) bad++;
    Loja_Open(0);
    Loja_Update(PAD_CROSS); /* compra Erva por 40G */
    uint32_t off = 0;
    Loja_Render(ot, ot_len, pool, &off, pool_size);
    Loja_Close();
    if (Inventory_Count(2u) != 1u || off == 0) bad++;

    Batalha_Start(0, 5);
    for (int k = 0; k < 6 && Batalha_Active(); k++) {
        Batalha_Update(PAD_CROSS, 700u);
        Batalha_Update(0, 700u);
    }
    if (Batalha_Active()) bad++;

    Inventory_Set(snap);
    Combat_SetPlayerHealth(hp_before);
    snprintf(msg, (size_t)max, "nv=%u ups=%d ouro=%d compra=1 batalha_fim=1",
             (unsigned)Rpg_Stats()->level, ups, (int)Rpg_Stats()->gold);
    return bad == 0 ? 1 : 0;
}
