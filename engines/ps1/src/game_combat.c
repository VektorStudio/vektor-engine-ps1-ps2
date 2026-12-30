/**
 * ==============================================================================
 * PS1 ENGINE - VIDA, DANO, ZONAS DE PERIGO E INIMIGOS (ver include/game_combat.h)
 * ==============================================================================
 */

/* o ps1_libgte.h (via world_rooms.h) declara NormalClip; a versão inline do psxgte.h conflitaria */
#define _PSXGTE_NO_INLINE_NORMALCLIP 1
#include "game_combat.h"
#include "vibra.h"
#include "impact.h"
#include "room_render.h"
#include "collision.h"
#include "nav.h"
#include "script_vm.h"
#include "sound_bank.h"
#include "options.h"
#include "game_flow.h"
#include <psxgte.h>
#include <psxgpu.h>
#include <string.h>
#include <stdio.h>
#include "ganchos_jogo.h"
#include "pedacos.h"

static int32_t  s_health, s_max_health;
static uint32_t s_invuln_ms;        /* sem reação a golpe enquanto > 0 */
static uint32_t s_react_ms;         /* tempo restante da reação "ser atingido" */
static uint32_t s_dead_ms;          /* tempo desde a morte */
static bool     s_dead;
static uint32_t s_hazard_acc;       /* resto (dano x quadros) das zonas de perigo */
static uint32_t s_poison_ms;        /* veneno restante */
static uint32_t s_poison_acc;       /* resto (dano x milissegundos) do veneno */
static Enemy    s_enemies[COMBAT_MAX_ENEMIES];
static uint32_t s_enemy_count;

/* os spawns (item 48d): por entrada da sala (room->enemies), quantos nasceram e quantos morreram, a espera até o
 * próximo e se já acabou; por vaga de inimigo, a entrada que o fez nascer (-1 = nenhuma) e se a morte já foi contada.
 * O "uma vez só" fica em bits (o save leva no bloco SPWN). */
typedef struct {
    uint8_t spawned, killed, done;
    uint16_t wait_ms;
} SpawnState;
static SpawnState s_spawn[COMBAT_MAX_ENEMIES];
static int8_t s_slot_entry[COMBAT_MAX_ENEMIES];
static uint8_t s_slot_counted[COMBAT_MAX_ENEMIES];
static uint32_t s_spawn_cleared[COMBAT_SPAWN_WORDS];
static const RoomDefinition *s_spawn_room;
static uint8_t s_next_palette; /* a roda das variações de cor (item 53f) */
static uint32_t s_ai_tick, s_ai_acc[COMBAT_MAX_ENEMIES], s_ai_updates[COMBAT_MAX_ENEMIES];
static uint8_t s_on_screen[COMBAT_MAX_ENEMIES]; /* 41d: estava na câmera no último desenho */
static uint8_t s_longe[COMBAT_MAX_ENEMIES];     /* P28: longe do jogador no último Combat_Update (parado) */
static uint32_t s_far;                          /* P28: quantos estavam longe */
static uint32_t s_sleeping;                     /* 41d: quantos dormiram no último Combat_Update */

#define REACT_MS 450 /* "ser atingido" tem 14 quadros a 30/s = 467 ms */

/* fila de eventos do quadro (sons); cheia, o mais novo é descartado */
#define EVENT_MAX 16
static CombatEvent s_events[EVENT_MAX];
static uint32_t s_ev_head, s_ev_count;

static void push_event_at(uint8_t type, const CharModel *model, bool at, int32_t x, int32_t z) {
    if (s_ev_count >= EVENT_MAX) return;
    s_events[(s_ev_head + s_ev_count) % EVENT_MAX] = (CombatEvent){ type, model, at, x, z };
    s_ev_count++;
}

static void push_event(uint8_t type, const CharModel *model) { push_event_at(type, model, false, 0, 0); }

bool Combat_PopEvent(CombatEvent *out) {
    if (s_ev_count == 0) return false;
    *out = s_events[s_ev_head];
    s_ev_head = (s_ev_head + 1) % EVENT_MAX;
    s_ev_count--;
    return true;
}

static bool s_hazard_damage; /* o próximo golpe vem de zona de perigo (evento HAZARD em vez de PLAYER_HIT) */

uint32_t Combat_Isqrt(uint32_t v) {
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

static uint32_t ms_of(uint32_t vblanks, uint32_t hz) { return hz ? vblanks * 1000u / hz : 0; }

static uint32_t dec_ms(uint32_t v, uint32_t ms) { return v > ms ? v - ms : 0; }

/* Bloco 2: a ação sincronizada entre o jogador e um inimigo (o código, mais abaixo) */
typedef struct {
    uint8_t  type;
    bool     active;
    int8_t   enemy;
    uint8_t  result;
    uint16_t frame, total, damage_frame;
    int32_t  lock;              /* a distância da ação entre os pés */
    int32_t  ux, uz;            /* do jogador para o inimigo (Q12) */
    int32_t  sx, sz;            /* onde o inimigo começou */
    int32_t  px, pz;            /* o jogador */
    int16_t  escape;            /* 0..4096 */
    bool     done_hit;
} CombatSync;
static CombatSync s_sync;
/* Bloco 4: o barulho do jogador, o alerta da sala e o perseguidor que vem pela porta */
static uint32_t s_shot_ms, s_alert_ms;
static int32_t s_step_r, s_prev_px, s_prev_pz, s_pfx, s_pfz = 4096;
static uint8_t s_prev_ok;
static uint32_t s_enemy_rng = 0x2545F491u; /* o sorteio do tiro de longe */
static struct {
    const CharModel *model;
    int32_t health, x, z;
    uint32_t wait_ms;
    uint8_t entry;
} s_stalker;
static void sync_reset(void);

void Combat_Init(int32_t max_health) {
    s_max_health = max_health > 0 ? max_health : 100;
    s_health = s_max_health;
    s_invuln_ms = s_react_ms = s_dead_ms = 0;
    s_dead = false;
    s_hazard_acc = 0;
    s_poison_ms = s_poison_acc = 0;
    memset(s_enemies, 0, sizeof(s_enemies));
    s_enemy_count = 0;
    s_ev_head = s_ev_count = 0;
    sync_reset();
    memset(&s_stalker, 0, sizeof(s_stalker));
    s_alert_ms = 0;
    s_shot_ms = 0;
}

int32_t Combat_PlayerHealth(void) { return s_health; }

static int32_t s_flashlight;

void Combat_SetFlashlight(int on) { s_flashlight = on != 0; }

int32_t Combat_PlayerMaxHealth(void) { return s_max_health; }

void Combat_SetPlayerHealth(int32_t health) {
    if (health > s_max_health) health = s_max_health;
    if (health < 1) health = 1; /* um save nunca começa morto */
    s_health = health;
    s_dead = false;
    s_dead_ms = s_react_ms = s_invuln_ms = 0;
    s_poison_ms = s_poison_acc = 0;
}

void Combat_PoisonPlayer(uint32_t ms) {
    if (s_dead || ms == 0) return;
    if (s_poison_ms == 0) push_event(COMBAT_EV_POISON, NULL);
    if (ms > s_poison_ms) s_poison_ms = ms; /* renova, não soma */
}

bool Combat_PlayerPoisoned(void) { return !s_dead && s_poison_ms > 0; }

uint32_t Combat_PoisonMs(void) { return s_dead ? 0 : s_poison_ms; }

/* Veneno: COMBAT_POISON_DPS de vida por segundo enquanto durar, sem levar abaixo de 1 (o veneno não mata). */
int32_t Combat_UpdatePoison(uint32_t ms) {
    if (s_dead || s_poison_ms == 0) return 0;
    if (ms > s_poison_ms) ms = s_poison_ms;
    s_poison_ms -= ms;
    s_poison_acc += COMBAT_POISON_DPS * ms;
    int32_t dmg = (int32_t)(s_poison_acc / 1000u);
    s_poison_acc %= 1000u;
    if (s_poison_ms == 0) s_poison_acc = 0;
    if (dmg > s_health - 1) dmg = s_health - 1;
    if (dmg <= 0) return 0;
    s_health -= dmg;
    return dmg;
}

static bool s_god; /* G3: invencível (o menu de depuração do disco de teste) */

void Combat_SetGod(bool on) { s_god = on; }

static bool s_hidden; /* G8 */
static uint8_t s_vagas; /* E3: as vagas de ataque de perto da sala (0 = sem diretor; vaga_pedir) */
void Combat_SetHidden(bool on) { s_hidden = on; }
bool Combat_Hidden(void) { return s_hidden; }

static int32_t s_last_px, s_last_py, s_last_pz; /* G6: onde o jogador estava no último Combat_Update (o sangue do golpe) */

bool Combat_DamagePlayer(int32_t amount, bool reaction) {
    if (s_dead || amount <= 0 || s_god || s_hidden) return false;
    amount = Options_ScaleDamage(amount); /* dificuldade (Opções) */
    if (reaction && s_invuln_ms > 0) return false;
    amount = jogo_levar_golpe(amount); /* CP5: o código do jogo decide o dano que vale */
    if (amount <= 0) return false;
    s_health -= amount;
    Vibra_Pulso(s_health <= 0 ? 255 : 200, s_health <= 0 ? 800u : 300u, true); /* C1: o golpe */
    Impact_Spawn(IMPACT_SANGUE, s_last_px, s_last_py - 1100, s_last_pz);    /* G6: o sangue no peito */
    if (s_health <= 0) {
        s_health = 0;
        s_dead = true;
        s_dead_ms = 0;
        s_react_ms = 0;
        push_event(COMBAT_EV_PLAYER_DIE, NULL);
        jogo_morrer(); /* CP5 */
        return true;
    }
    if (reaction) {
        s_invuln_ms = COMBAT_INVULN_MS;
        s_react_ms = REACT_MS;
        push_event(s_hazard_damage ? COMBAT_EV_HAZARD : COMBAT_EV_PLAYER_HIT, NULL);
    }
    return true;
}

bool Combat_PlayerDead(void) { return s_dead; }

bool Combat_PlayerReacting(void) { return !s_dead && s_react_ms > 0; }

bool Combat_GameOver(void) { return s_dead && s_dead_ms >= COMBAT_GAME_OVER_MS; }

/* --------------------------------------------------------------------- zonas de perigo */

static bool inside(const RoomAABB *b, int32_t x, int32_t y, int32_t z) {
    return x >= b->min.vx && x <= b->max.vx && y >= b->min.vy && y <= b->max.vy && z >= b->min.vz && z <= b->max.vz;
}

int32_t Combat_ApplyHazards(const RoomDefinition *room, int32_t px, int32_t py, int32_t pz, uint32_t vblanks, uint32_t video_hz) {
    if (!room || !room->hazards || s_dead || video_hz == 0) return 0;
    uint32_t dps = 0;
    for (uint32_t i = 0; i < room->hazard_count; i++) {
        /* os pés ficam em Y = 0; a caixa conta se o pé (ou um pouco acima) estiver dentro */
        if (inside(&room->hazards[i].box, px, py, pz) || inside(&room->hazards[i].box, px, py - 256, pz)) {
            if (room->hazards[i].damage_per_second > dps) dps = room->hazards[i].damage_per_second; /* a pior zona vale */
            if (room->hazards[i].kind == HAZARD_ACIDO) Combat_PoisonPlayer(COMBAT_ACID_POISON_MS); /* ácido envenena */
        }
    }
    if (dps == 0) {
        s_hazard_acc = 0;
        return 0;
    }
    s_hazard_acc += dps * vblanks;
    int32_t dmg = (int32_t)(s_hazard_acc / video_hz);
    s_hazard_acc %= video_hz;
    if (dmg > 0) {
        bool react = s_invuln_ms == 0; /* a reação aparece no máximo uma vez por segundo */
        int32_t before = s_health;
        if (react) {
            s_hazard_damage = true;
            Combat_DamagePlayer(dmg, true);
            s_hazard_damage = false;
        } else {
            Combat_DamagePlayer(dmg, false);
        }
        return before - s_health;
    }
    return 0;
}

/* --------------------------------------------------------------------- inimigos */

static int16_t clip(const CharModel *m, const char *name, int16_t fallback) {
    int c = Character_FindClip(m, name);
    return (int16_t)(c >= 0 ? c : fallback);
}

int Combat_SpawnEnemy(const CharModel *model, int32_t x, int32_t y, int32_t z, int32_t fx, int32_t fz) {
    if (!model || model->clip_count == 0) return -1;
    /* a vaga: a de um corpo que já sumiu (Q5), senão a próxima livre ou, cheio, a de um inimigo morto (com a morte já
     * contada pelo spawn) */
    uint32_t k = s_enemy_count;
    for (uint32_t j = 0; j < s_enemy_count; j++) {
        if (s_enemies[j].sumiu && (s_slot_entry[j] < 0 || s_slot_counted[j])) {
            k = j;
            break;
        }
    }
    if (k >= COMBAT_MAX_ENEMIES) {
        for (k = 0; k < COMBAT_MAX_ENEMIES; k++) {
            if (s_enemies[k].state == ENEMY_DEAD && (s_slot_entry[k] < 0 || s_slot_counted[k])) break;
        }
        if (k >= COMBAT_MAX_ENEMIES) return -1;
    }
    if (!Character_Require(model)) { /* malha e poses vêm do CD */
        printf("PS1ENGINE:COMBAT inimigo '%s' nao foi lido do CD\n", model->name);
        return -1;
    }
    Enemy *e = &s_enemies[k];
    s_slot_entry[k] = -1;
    s_slot_counted[k] = 0;
    s_ai_acc[k] = 0;
    s_ai_updates[k] = 0;
    memset(e, 0, sizeof(*e));
    e->active = true;
    e->model = model;
    e->ai = Ai_Find(model->name);
    Ai_Reset(e->ai, &e->ai_mem);
    Character_Init(&e->anim, model);
    /* as variações de cor por faixa (item 53f): cada inimigo do mesmo modelo que nasce pega a próxima (a 0 é a base); a
     * entrada da sala que escolheu uma (DT-232) troca depois, no spawn_entry */
    e->anim.palette = Combat_EnemyPalette(0, Character_PaletteCount(model), &s_next_palette);
    e->x = x;
    e->y = model->profile.movement == CHAR_MOVE_VOO ? -model->profile.fly_height : y;
    e->z = z;
    e->fx = fx;
    e->fz = fz;
    if (e->fx == 0 && e->fz == 0) e->fz = 4096;
    e->health = model->profile.health ? model->profile.health : 100;
    e->state = ENEMY_IDLE;
    e->clip_idle = clip(model, "parado", 0);
    e->clip_walk = clip(model, "andar", e->clip_idle);
    e->clip_run = clip(model, "correr", e->clip_walk);
    e->clip_attack = clip(model, "atacar", e->clip_idle);
    e->clip_hit = clip(model, "ser atingido", e->clip_idle);
    e->clip_die = clip(model, "morrer", e->clip_hit);
    e->clip_jump = clip(model, "pular", -1); /* no ar (caindo de uma beirada); sem ele, o clipe de sempre */
    Character_Play(&e->anim, e->clip_idle, 1);
    Character_RootReset(&e->raiz);
    s_on_screen[k] = 1; /* 41d: na tela até o primeiro desenho dizer o contrário */
    s_longe[k] = 0;
    if (k == s_enemy_count) s_enemy_count++;
    return (int)k;
}

uint32_t Combat_AiPeriod(int32_t dx, int32_t dz) {
    int32_t d = dx < 0 ? -dx : dx, b = dz < 0 ? -dz : dz;
    if (b > d) d = b; /* a maior das duas (quadrado): sem raiz no laço */
    return d > COMBAT_AI_FAR ? 4u : d > COMBAT_AI_NEAR ? 2u : 1u;
}

uint32_t Combat_AiPeriodFor(int32_t dx, int32_t dz, int on_screen, uint8_t state) {
    uint32_t p = Combat_AiPeriod(dx, dz);
    if (p > 1u && !on_screen && (state == ENEMY_IDLE || state == ENEMY_DEAD)) return COMBAT_AI_SLEEP;
    return p;
}

uint32_t Combat_SleepingEnemies(void) { return s_sleeping; }

static int s_longe_ligado = 1; /* P28: o limite de distância (os autotestes do ritmo da IA desligam) */

void Combat_DebugSetFarLimit(int on) { s_longe_ligado = on ? 1 : 0; }

int Combat_Longe(int32_t dx, int32_t dz, int estava) {
    int32_t d = dx < 0 ? -dx : dx, b = dz < 0 ? -dz : dz;
    if (b > d) d = b;
    return d > (estava ? COMBAT_LONGE - COMBAT_LONGE_VOLTA : COMBAT_LONGE);
}

uint32_t Combat_FarEnemies(void) { return s_far; }

static int enemy_visible(const Enemy *e) {
    return RoomRender_SphereVisible(RoomRender_View(), e->x, e->y - 768, e->z, COMBAT_CHAR_CULL_RADIUS);
}

void Combat_RefreshOnScreen(void) {
    for (uint32_t i = 0; i < s_enemy_count; i++) s_on_screen[i] = (uint8_t)(enemy_visible(&s_enemies[i]) ? 1 : 0);
}

void Combat_DebugPlaceEnemy(uint32_t i, int32_t x, int32_t y, int32_t z) {
    if (i >= s_enemy_count) return;
    s_enemies[i].x = x;
    s_enemies[i].y = y;
    s_enemies[i].z = z;
}

void Combat_DebugSetOnScreen(uint32_t i, int on_screen) {
    if (i < COMBAT_MAX_ENEMIES) s_on_screen[i] = (uint8_t)(on_screen ? 1 : 0);
}

int Combat_EnemyOnScreen(uint32_t i) { return i < s_enemy_count ? s_on_screen[i] : 0; }

uint32_t Combat_AiUpdates(uint32_t i) { return i < COMBAT_MAX_ENEMIES ? s_ai_updates[i] : 0u; }

void Combat_EnemyPos(uint32_t i, int32_t *x, int32_t *z) {
    *x = i < s_enemy_count ? s_enemies[i].x : 0;
    *z = i < s_enemy_count ? s_enemies[i].z : 0;
}

int Combat_LoadRoomCharacters(const RoomDefinition *room) {
    /* já estão todos na memória (voltar à mesma sala, autoteste recriando): nada a ler */
    int all = 1;
    for (uint32_t i = 0; room && room->enemies && i < room->enemy_count; i++) {
        const CharModel *m = Character_Find(room->enemies[i].character);
        if (m && !Character_IsLoaded(m)) all = 0;
    }
    if (all) return 1;
    Characters_ReleaseEnemies(); /* os da sala anterior saem; os desta entram no lugar */
    int ok = 1;
    for (uint32_t i = 0; room && room->enemies && i < room->enemy_count; i++) {
        const CharModel *m = Character_Find(room->enemies[i].character);
        if (m && !Character_Require(m)) ok = 0;
    }
    return ok;
}

static bool spawn_once_cleared(const RoomEnemy *re) {
    return re->once_bit != 0xFFu && re->once_bit < COMBAT_SPAWN_WORDS * 32u &&
           (s_spawn_cleared[re->once_bit >> 5] >> (re->once_bit & 31u)) & 1u;
}

/* a condição dos scripts: 0 = sempre; N = só com a flag N; 0x80 | N = só sem ela */
static bool spawn_flag_ok(const RoomEnemy *re) {
    if (!re->flag) return true;
    bool on = Script_Flag(re->flag & 0x3Fu);
    return (re->flag & 0x80u) ? !on : on;
}

uint8_t Combat_EnemyPalette(uint8_t chosen, uint8_t count, uint8_t *next) {
    if (count == 0) return 0;
    if (chosen == 0) return next ? (uint8_t)((*next)++ % (count + 1u)) : 0;
    return (uint8_t)(chosen - 1u > count ? count : chosen - 1u);
}

/* faz nascer um inimigo da entrada i da sala (no ponto dela) e conta */
static int spawn_entry(const RoomDefinition *room, uint32_t i) {
    const RoomEnemy *re = &room->enemies[i];
    const CharModel *m = Character_Find(re->character);
    if (!m) {
        printf("PS1ENGINE:COMBAT inimigo '%s' sem modelo em characters_data.c\n", re->character);
        s_spawn[i].done = 1;
        return -1;
    }
    int k = Combat_SpawnEnemy(m, re->position.vx, re->position.vy, re->position.vz, re->facing_x, re->facing_z);
    if (k < 0) return -1;
    /* a variação de cor escolhida no Studio para esta entrada (DT-232; 0 = fica a da roda) */
    if (re->palette) s_enemies[k].anim.palette = Combat_EnemyPalette(re->palette, Character_PaletteCount(m), NULL);
    s_slot_entry[k] = (int8_t)i;
    s_spawn[i].spawned++;
    s_spawn[i].wait_ms = re->cooldown_ms;
    return k;
}

void Combat_EnterRoom(const RoomDefinition *room) {
    /* Bloco 4: quem perseguia o jogador (pediu "perseguir_entre_salas" nos últimos 3 s) entra pela mesma porta depois */
    memset(&s_stalker, 0, sizeof(s_stalker));
    s_vagas = 0; /* E3: a sala nova começa sem diretor (a IA dela pede o seu) */
    for (uint32_t i = 0; i < s_enemy_count; i++) {
        const Enemy *e = &s_enemies[i];
        if (e->active && e->state != ENEMY_DEAD && e->stalk_ms) {
            s_stalker.model = e->model;
            s_stalker.health = e->health;
            s_stalker.wait_ms = COMBAT_PERSEGUE_MS;
            s_stalker.entry = 1; /* a porta: onde o jogador estiver no primeiro quadro da sala nova */
            break;
        }
    }
    s_alert_ms = 0;
    s_prev_ok = 0;
    Nav_EnterRoom(room); /* grade de navegação da sala (os inimigos contornam pilares e paredes) */
    memset(s_enemies, 0, sizeof(s_enemies));
    memset(s_ai_acc, 0, sizeof(s_ai_acc));
    memset(s_ai_updates, 0, sizeof(s_ai_updates));
    memset(s_spawn, 0, sizeof(s_spawn));
    memset(s_slot_entry, -1, sizeof(s_slot_entry));
    memset(s_slot_counted, 0, sizeof(s_slot_counted));
    s_enemy_count = 0;
    s_hazard_acc = 0;
    s_spawn_room = room;
    if (!room || !room->enemies) return;
    Combat_LoadRoomCharacters(room);
    for (uint32_t i = 0; i < room->enemy_count && i < COMBAT_MAX_ENEMIES; i++) {
        const RoomEnemy *re = &room->enemies[i];
        if (spawn_once_cleared(re)) { /* já vencido ("uma vez só"): não volta */
            s_spawn[i].done = 1;
            continue;
        }
        if (re->near || !spawn_flag_ok(re)) continue; /* nasce quando o jogador chegar perto, ou a flag ligar (Combat_Update) */
        /* ao entrar: os "ao mesmo tempo" de uma vez (até o total); os próximos esperam a vez no Combat_Update */
        uint32_t n = re->max_alive ? re->max_alive : 1u;
        if (re->total && n > re->total) n = re->total;
        for (uint32_t j = 0; j < n; j++) spawn_entry(room, i);
    }
}

/* um quadro dos spawns: conta as mortes, fecha o que acabou (e o bit do "uma vez só") e faz nascer quem pode */
static void spawn_tick(const RoomDefinition *room, int32_t px, int32_t pz, uint32_t ms) {
    if (!room || room != s_spawn_room || !room->enemies) return;
    for (uint32_t i = 0; i < room->enemy_count && i < COMBAT_MAX_ENEMIES; i++) {
        const RoomEnemy *re = &room->enemies[i];
        SpawnState *s = &s_spawn[i];
        if (s->done) continue;
        uint32_t alive = 0;
        for (uint32_t k = 0; k < s_enemy_count; k++) {
            if (s_slot_entry[k] != (int8_t)i) continue;
            if (s_enemies[k].state != ENEMY_DEAD) alive++;
            else if (!s_slot_counted[k]) {
                s_slot_counted[k] = 1;
                s->killed++;
            }
        }
        if (re->total && s->killed >= re->total) {
            s->done = 1;
            if (re->once_bit != 0xFFu && re->once_bit < COMBAT_SPAWN_WORDS * 32u) s_spawn_cleared[re->once_bit >> 5] |= 1u << (re->once_bit & 31u);
            continue;
        }
        s->wait_ms = (uint16_t)(s->wait_ms > ms ? s->wait_ms - ms : 0u);
        if ((re->total && s->spawned >= re->total) || alive >= (re->max_alive ? re->max_alive : 1u) || s->wait_ms) continue;
        if (!spawn_flag_ok(re)) continue;
        if (re->near) {
            int32_t dx = (px - re->position.vx) >> 4, dz = (pz - re->position.vz) >> 4; /* em 1/64 m: o quadrado cabe em 32 bits */
            int32_t r = (int32_t)re->near_dm * 1024 / 10 >> 4;
            if (dx * dx + dz * dz > r * r) continue;
        }
        spawn_entry(room, i);
    }
}

void Combat_SpawnBits(uint32_t out[COMBAT_SPAWN_WORDS]) { memcpy(out, s_spawn_cleared, sizeof(s_spawn_cleared)); }
void Combat_SetSpawnBits(const uint32_t in[COMBAT_SPAWN_WORDS]) {
    if (in) memcpy(s_spawn_cleared, in, sizeof(s_spawn_cleared));
    else memset(s_spawn_cleared, 0, sizeof(s_spawn_cleared));
}
void Combat_SpawnCounts(uint32_t entry, uint32_t *spawned, uint32_t *killed, uint32_t *alive) {
    *spawned = entry < COMBAT_MAX_ENEMIES ? s_spawn[entry].spawned : 0u;
    *killed = entry < COMBAT_MAX_ENEMIES ? s_spawn[entry].killed : 0u;
    *alive = 0;
    for (uint32_t k = 0; k < s_enemy_count; k++)
        if (s_slot_entry[k] == (int8_t)entry && s_enemies[k].state != ENEMY_DEAD) (*alive)++;
}
void Combat_DebugKillEnemy(uint32_t i) {
    if (i < s_enemy_count) {
        s_enemies[i].health = 0;
        s_enemies[i].state = ENEMY_DEAD;
    }
}

/* 29/10: o clipe do golpe pela parte do corpo ("ser atingido cabeca", "tronco", "braco" ou "perna", gravados no Filme 3D);
 * sem ele, o "ser atingido" de sempre */
int16_t Combat_ZoneHitClip(const CharModel *m, uint8_t zone, int16_t padrao) {
    static const char *const nomes[5] = { NULL, "ser atingido cabeca", "ser atingido tronco", "ser atingido braco", "ser atingido perna" };
    if (!m || zone == HIT_ZONE_NONE || zone > HIT_ZONE_LEG) return padrao;
    int c = Character_FindClip(m, nomes[zone]);
    return c >= 0 ? (int16_t)c : padrao;
}

void Combat_BurnEnemy(uint32_t i, uint32_t ms) {
    if (i >= s_enemy_count || s_enemies[i].state == ENEMY_DEAD || !ms) return;
    Enemy *e = &s_enemies[i];
    if (ms > 60000u) ms = 60000u;
    e->burn_ms = e->burn_total = (uint16_t)ms;
    e->burn = 1;
    e->state = ENEMY_HIT;
    int q = Character_FindClip(e->model, "queimar");
    Character_Play(&e->anim, q >= 0 ? q : e->clip_hit, 1);
}

/* 29/10: as línguas de fogo de um corpo queimando: a cada 2 quadros, numa altura do pé até a cabeça (o corpo inteiro) */
static void burn_flames(Enemy *e, uint32_t vblanks, uint32_t chance) {
    for (uint32_t f = 0; f < vblanks && f < 4u; f++) {
        e->fire_tick++;
        if ((e->fire_tick % chance) != 0u) continue;
        int32_t alto = (int32_t)e->model->profile.body_height * 3 / 2; /* a altura do corpo do perfil é a do peito */
        if (alto <= 0) alto = 1700;
        int32_t y = e->y - 150 - (int32_t)((e->fire_tick * 523u) % (uint32_t)alto);
        int32_t lado = (int32_t)((e->fire_tick * 197u) % 400u) - 200;
        Impact_Spawn(IMPACT_FOGO, e->x + ((e->fz * lado) >> 12), y, e->z - ((e->fx * lado) >> 12));
    }
}

void Combat_ApplyDirectDamage(uint32_t i, int32_t damage) {
    if (i >= s_enemy_count || s_enemies[i].state == ENEMY_DEAD || damage <= 0) return;
    Enemy *e = &s_enemies[i];
    e->health -= damage;
    e->vaga = 0;
    jogo_bater((int)i, (int)damage);
    Impact_Spawn(IMPACT_SANGUE, e->x, e->y - e->model->profile.body_height, e->z);
    if (e->health <= 0) {
        Combat_KillEnemy(i);
    } else {
        push_event_at(COMBAT_EV_ENEMY_HIT, e->model, true, e->x, e->z);
        if (e->state != ENEMY_ATTACK) {
            e->state = ENEMY_HIT;
            Character_Play(&e->anim, e->clip_hit, 1);
        }
    }
}

void Combat_KillEnemy(uint32_t i) {
    if (i >= s_enemy_count || s_enemies[i].state == ENEMY_DEAD) return;
    Enemy *e = &s_enemies[i];
    e->health = 0;
    e->state = ENEMY_DEAD;
    Character_Play(&e->anim, e->clip_die, 1);
    push_event_at(COMBAT_EV_ENEMY_DIE, e->model, true, e->x, e->z);
}

uint32_t Combat_EnemyCount(void) { return s_enemy_count; }

void Combat_DebugSetEnemyHealth(uint32_t i, int32_t health) {
    if (i < s_enemy_count) s_enemies[i].health = health;
}

void Combat_ForceEnemyHit(uint32_t i) {
    if (i >= s_enemy_count || s_enemies[i].state == ENEMY_DEAD) return;
    s_enemies[i].state = ENEMY_HIT;
    Character_Play(&s_enemies[i].anim, s_enemies[i].clip_hit, 1);
}

const Enemy *Combat_GetEnemy(uint32_t i) { return i < s_enemy_count ? &s_enemies[i] : NULL; }

/* Vira (fx, fz) em direção a (dx, dz) até max_steps passos de 3 graus (cos 3° = 4090, sin 3° = 214 em Q12). */
static void turn_towards(Enemy *e, int32_t dx, int32_t dz, uint32_t max_steps) {
    for (uint32_t s = 0; s < max_steps; s++) {
        int32_t cross = (e->fx * dz - e->fz * dx) >> 12;
        int32_t dot = (e->fx * dx + e->fz * dz) >> 12;
        if (dot > 0 && (cross < 220 && cross > -220)) break; /* já olhando (menos de ~3°) */
        int32_t sn = cross >= 0 ? 214 : -214;
        int32_t nfx = (e->fx * 4090 - e->fz * sn) >> 12;
        int32_t nfz = (e->fx * sn + e->fz * 4090) >> 12;
        e->fx = nfx;
        e->fz = nfz;
    }
    /* volta ao comprimento 4096 (os arredondamentos encolhem o vetor) */
    uint32_t len = Combat_Isqrt((uint32_t)(e->fx * e->fx + e->fz * e->fz));
    if (len > 0) {
        e->fx = e->fx * 4096 / (int32_t)len;
        e->fz = e->fz * 4096 / (int32_t)len;
    }
}

/* Depois do passo: quem voa ajusta a altura, fica dentro da sala e não atravessa o cenário. */
static void enemy_settle(Enemy *e, int32_t py, uint32_t dist, uint32_t vblanks, uint32_t hz, const RoomDefinition *room,
                         int32_t ex0, int32_t ez0) {
    const CharProfile *pr = &e->model->profile;
    /* quem voa desce até a altura do peito do jogador para atacar */
    if (pr->movement == CHAR_MOVE_VOO) {
        int32_t target = dist < (uint32_t)(pr->attack_range * 4) ? py - 1024 : -pr->fly_height;
        int32_t dy = target - e->y;
        int32_t vy = (int32_t)(2048u * vblanks / (hz ? hz : 60)); /* 2 m/s na vertical */
        e->y += dy > vy ? vy : (dy < -vy ? -vy : dy);
    }
    /* fica dentro da sala */
    if (room && room->aabbs && room->aabb_count > 0) {
        const RoomAABB *b = &room->aabbs[0];
        if (e->x < b->min.vx) e->x = b->min.vx;
        if (e->x > b->max.vx) e->x = b->max.vx;
        if (e->z < b->min.vz) e->z = b->min.vz;
        if (e->z > b->max.vz) e->z = b->max.vz;
    }
    /* e não atravessa o cenário (quem voa passa por cima: a altura dele fica fora da faixa das caixas) */
    if (Collision_Resolve(room, &e->x, &e->z, e->y, COLLISION_RADIUS) && Collision_Penetra(room, e->x, e->z, e->y, COLLISION_RADIUS) &&
        !Collision_Penetra(room, ex0, ez0, e->y, COLLISION_RADIUS)) {
        e->x = ex0; /* DT-414: o vão é mais estreito que ele; fica onde estava */
        e->z = ez0;
    }
    /* degraus, escada e andares: sobe e cai como o jogador (um passo por quadro de vídeo, até 4) */
    if (pr->movement != CHAR_MOVE_VOO) {
        uint32_t n = vblanks > 4u ? 4u : (vblanks ? vblanks : 1u);
        while (n--) Collision_StepY(room, e->x, e->z, &e->y, &e->fall, 0);
        if (e->fall != 0 && e->clip_jump >= 0) Character_Play(&e->anim, e->clip_jump, 0); /* no ar */
    }
}

/* atan2 inteiro em graus (-180..180), erro < 0,5°: octante + polinômio de atan em Q12 */
int32_t Combat_Atan2Deg(int32_t y, int32_t x) {
    if (x == 0 && y == 0) return 0;
    int32_t ax = x < 0 ? -x : x, ay = y < 0 ? -y : y;
    while (ax > 0x7FFF || ay > 0x7FFF) {
        ax >>= 1;
        ay >>= 1;
    }
    int32_t t = ax >= ay ? (ay << 12) / (ax ? ax : 1) : (ax << 12) / (ay ? ay : 1); /* 0..4096 */
    /* atan(t) em graus ≈ 45t − t(t−1)(14,11 + 3,94t) */
    int32_t term = (t * (t - 4096)) >> 12;
    int32_t k = 57795 + ((16138 * t) >> 12);
    int32_t deg = (45 * t - ((term * k) >> 12) + 2048) >> 12;
    if (ay > ax) deg = 90 - deg;
    if (x < 0) deg = 180 - deg;
    return y < 0 ? -deg : deg;
}

/* Gira (fx, fz) por graus (positivo = o mesmo lado do turn_towards). */
static void rotate_facing(Enemy *e, int32_t deg) {
    int32_t a = deg * 4096 / 360;
    int32_t c = icos(a), s = isin(a);
    int32_t nfx = (e->fx * c - e->fz * s) >> 12;
    int32_t nfz = (e->fx * s + e->fz * c) >> 12;
    e->fx = nfx;
    e->fz = nfz;
}

static void turn_towards(Enemy *e, int32_t dx, int32_t dz, uint32_t max_steps);

/* E3 (04/12/2026): o diretor de combate, como o ps2.vagas_ataque. Com "vagas_ataque N" na IA, no máximo N inimigos
 * atacam de perto: a vaga vai para quem chega a 4 m vendo o jogador e volta no golpe (quem golpeia segura até acabar),
 * no dano, na morte e sem visão; quem não tem vaga lê vaga = 0 e pode "rodear_jogador". Sem a instrução, vaga = 1. */
#define VAGA_PERTO 4096

static int32_t vaga_pedir(Enemy *e, uint32_t dist, int32_t visivel) {
    if (!s_vagas) return 1;
    if (!visivel || dist > VAGA_PERTO) e->vaga = 0;
    if (e->vaga) return 1;
    if (!visivel || dist > VAGA_PERTO) return 0;
    uint32_t n = 0;
    for (uint32_t k = 0; k < s_enemy_count; k++) {
        const Enemy *o = &s_enemies[k];
        if (o != e && o->active && o->state != ENEMY_DEAD && (o->vaga || (o->state == ENEMY_ATTACK && !o->shoot))) n++;
    }
    if (n >= s_vagas) return 0;
    e->vaga = 1;
    return 1;
}

/* IA por script: monta o que o inimigo sente, roda um quadro da VM e transforma a decisão em movimento. */
static void enemy_ai_script(Enemy *e, int32_t px, int32_t py, int32_t pz, uint32_t vblanks, uint32_t hz,
                            const RoomDefinition *room, int32_t dx, int32_t dz, uint32_t dist, uint32_t ms) {
    const CharProfile *pr = &e->model->profile;
    int32_t ex0 = e->x, ez0 = e->z; /* onde estava: o enemy_settle volta para cá num vão estreito demais (DT-414) */
    AiSense s;
    int32_t cross = (e->fx * dz - e->fz * dx) >> 12, dot = (e->fx * dx + e->fz * dz) >> 12;
    s.dist = (int32_t)dist;
    s.angle = Combat_Atan2Deg(cross, dot);
    s.visible = dist <= (uint32_t)pr->sight_range && s.angle <= 60 && s.angle >= -60 &&
                Collision_LineOfSight(room, e->x, e->z, px, pz, e->y - 1331); /* olhos a 1,3 m */
    s.health = e->health;
    s.health_max = pr->health;
    s.player_health = s_health;
    s.state_ms = (int32_t)e->ai_state_ms;
    s.anim_done = e->anim.finished;
    s.attack_range = pr->attack_range;
    s.sight_range = pr->sight_range;
    s.flashlight = s_flashlight;
    /* Bloco 4: o barulho, o jogador de costas, o alerta, os aliados e a cobertura */
    s.heard = Combat_HeardAt(dist);
    s.back = dist > 0 && (-dx * s_pfx - dz * s_pfz) < 0; /* a frente do jogador contra a direção dele até o inimigo */
    s.alert = s_alert_ms > 0;
    s.allies = 0;
    for (uint32_t k = 0; k < s_enemy_count; k++)
        if (&s_enemies[k] != e && s_enemies[k].active && s_enemies[k].state != ENEMY_DEAD) s.allies++;
    int32_t cvx = 0, cvz = 0;
    s.cover = Combat_CoverPoint(room, e->x, e->z, px, pz, &cvx, &cvz);
    s.vaga = vaga_pedir(e, dist, s.visible);
    AiIntent it;
    e->ai_ops = Ai_Tick(e->ai, &e->ai_mem, &s, &it);
    if (it.vagas > 0) s_vagas = (uint8_t)(it.vagas > 8 ? 8 : it.vagas); /* E3 */
    e->ai_state_ms = e->ai_mem.changed ? 0u : e->ai_state_ms + ms;
    if (it.sound >= 0 && it.sound < e->ai->string_count) Sound_PlayAt(e->ai->strings[it.sound], e->x, e->z);
    if (it.signal > 0) Script_Post(SCRIPT_EV_SINAL, (uint16_t)it.signal);
    if (it.alert) s_alert_ms = COMBAT_ALERTA_MS;          /* Bloco 4: a sala toda em alerta */
    if (it.stalk) e->stalk_ms = (uint16_t)COMBAT_PERSEGUE_MS;
    /* Bloco 4: o tiro de longe: vendo o jogador, até a visão (o golpe de perto: até o alcance) */
    bool tiro = it.attack == 4;
    if (it.attack && !tiro && !s.vaga) it.attack = 0; /* E3: sem a vaga, o golpe de perto espera a vez */
    if (it.attack && e->cooldown_ms == 0 && (tiro ? s.visible && dist <= (uint32_t)pr->sight_range : dist <= (uint32_t)pr->attack_range)) {
        if (!tiro) e->vaga = 0; /* E3: a vaga volta no golpe (o ENEMY_ATTACK segura a vez até acabar) */
        e->state = ENEMY_ATTACK;
        e->hit_done = 0;
        e->shoot = (uint8_t)tiro;
        e->grab = (uint8_t)(it.attack == 2 || it.attack == 3 ? it.attack : 0); /* Bloco 2: o golpe que agarra (2) ou arremessa (3) */
        Character_Play(&e->anim, e->clip_attack, 1);
        push_event_at(COMBAT_EV_ENEMY_ATTACK, e->model, true, e->x, e->z);
        return;
    }
    if (it.look && dist > 0) turn_towards(e, dx * 4096 / (int32_t)dist, dz * 4096 / (int32_t)dist, 4);
    if (it.turn) rotate_facing(e, (int32_t)((int32_t)ms * it.turn / 1000));
    int32_t step = 0;
    if (it.move != AI_MOVE_NONE) {
        uint32_t steps = (vblanks * 60u / (hz ? hz : 60)) * 2u; /* ~360°/s */
        if (!steps) steps = 1;
        if (it.move == AI_MOVE_TO && dist > 0) {
            int32_t ndx = dx * 4096 / (int32_t)dist, ndz = dz * 4096 / (int32_t)dist, gx, gz;
            if (pr->movement != CHAR_MOVE_VOO && dist > 1536u && Nav_Direction(e->x, e->y, e->z, &gx, &gz)) {
                ndx = gx;
                ndz = gz;
            }
            turn_towards(e, ndx, ndz, steps);
        } else if (it.move == AI_MOVE_RODEAR && dist > 0) {
            /* E3: entre 2,5 e 4 m do jogador, de lado (metade dos inimigos para cada lado); fora da faixa, volta a ela */
            int32_t ux = dx * 4096 / (int32_t)dist, uz = dz * 4096 / (int32_t)dist;
            int32_t lado = ((e - s_enemies) & 1) ? 1 : -1;
            if (dist < 2560u) turn_towards(e, -ux, -uz, steps);
            else if (dist > VAGA_PERTO) turn_towards(e, ux, uz, steps);
            else turn_towards(e, -uz * lado, ux * lado, steps);
        } else if (it.move == AI_MOVE_AWAY && dist > 0) {
            turn_towards(e, -dx * 4096 / (int32_t)dist, -dz * 4096 / (int32_t)dist, steps);
        } else if (it.move == AI_MOVE_COVER && s.cover >= 0) {
            /* Bloco 4: para trás da cobertura; chegando (30 cm), fica */
            int32_t gx = cvx - e->x, gz = cvz - e->z;
            uint32_t gd = Combat_Isqrt((uint32_t)(gx * gx + gz * gz));
            if (gd > 300u) turn_towards(e, gx * 4096 / (int32_t)gd, gz * 4096 / (int32_t)gd, steps);
            else it.move = AI_MOVE_NONE;
        }
        it.run = Folego_Passo(&e->folego_gasto, &e->cansado, it.run && it.move != AI_MOVE_NONE, g_GameFlow.enemy_stamina_ms,
                              g_GameFlow.enemy_recover_ms, (int32_t)(vblanks * 1000u / (hz ? hz : 60)));
        step = it.move == AI_MOVE_NONE ? 0 : (int32_t)((int64_t)(it.run ? pr->run_speed : pr->walk_speed) * vblanks / (hz ? hz : 60));
        if (e->limp_ms) step >>= 1; /* a perna atingida: metade da velocidade (Bloco 1) */
        /* para o jogador: para ao chegar no alcance (não entra nele) */
        if (it.move == AI_MOVE_TO && (uint32_t)step + (uint32_t)pr->attack_range / 2 > dist) {
            step = dist > (uint32_t)pr->attack_range / 2 ? (int32_t)(dist - (uint32_t)pr->attack_range / 2) : 0;
        }
        e->x += (e->fx * step) >> 12;
        e->z += (e->fz * step) >> 12;
    }
    int16_t clip = step > 0 ? (it.run ? e->clip_run : e->clip_walk) : e->clip_idle;
    if (it.anim >= 0 && it.anim < e->ai->string_count) {
        int c = Character_FindClip(e->model, e->ai->strings[it.anim]);
        if (c >= 0) clip = (int16_t)c;
    }
    Character_Play(&e->anim, clip, 0);
    e->state = it.move == AI_MOVE_TO ? ENEMY_CHASE : ENEMY_IDLE; /* a música dinâmica olha o "perseguindo" */
    enemy_settle(e, py, dist, vblanks, hz, room, ex0, ez0);
}

static void enemy_update(Enemy *e, int32_t px, int32_t py, int32_t pz, uint32_t vblanks, uint32_t hz, const RoomDefinition *room) {
    const CharProfile *pr = &e->model->profile;
    uint32_t ms = ms_of(vblanks, hz);
    Character_Advance(&e->anim, vblanks, hz);
    {
        /* P28: o clipe com root motion move o inimigo pelo caminho dele, com a colisão (o resto da IA segue igual) */
        int32_t wx, wz;
        if (Character_RootStep(&e->anim, &e->raiz, e->fx, e->fz, &wx, &wz) && (wx || wz)) {
            int32_t x0 = e->x, z0 = e->z;
            e->x += wx;
            e->z += wz;
            Collision_Resolve(room, &e->x, &e->z, e->y, COLLISION_RADIUS);
            Character_RootMoved(&e->raiz, e->x - x0, e->z - z0, e->fx, e->fz);
        }
    }
    if (e->kb_x || e->kb_z) Collision_Recuo(room, &e->x, &e->z, e->y, COLLISION_RADIUS, &e->kb_x, &e->kb_z, vblanks); /* EF41 */
    if (s_sync.active && e == &s_enemies[s_sync.enemy]) return; /* Bloco 2: preso na ação, quem manda é o sync_update */
    if (e->burn_ms) {
        /* 29/10: queimando: se debate no lugar, escurece e pega fogo; no fim do tempo, morre */
        e->burn_ms = (uint16_t)dec_ms(e->burn_ms, ms);
        uint32_t passou = (uint32_t)(e->burn_total - e->burn_ms);
        e->burn = (uint8_t)(passou * 255u / e->burn_total);
        if (e->burn == 0) e->burn = 1;
        burn_flames(e, vblanks, 2u);
        if (e->anim.finished) Character_Play(&e->anim, e->anim.clip, 1);
        if (!e->burn_ms) {
            e->burn = 255;
            e->ember_ms = 3000;
            Combat_KillEnemy((uint32_t)(e - s_enemies));
        }
        return;
    }
    if (e->ember_ms) {
        e->ember_ms = (uint16_t)dec_ms(e->ember_ms, ms);
        burn_flames(e, vblanks, 5u); /* as brasas: menos línguas */
    }
    if (e->state == ENEMY_DEAD) {
        /* cai até o chão: o piso embaixo dele (sala com pisos) ou o chão da sala */
        int32_t g;
        if (Collision_GroundY(room, e->x, e->z, e->y, &g)) {
            uint32_t n = vblanks > 4u ? 4u : (vblanks ? vblanks : 1u);
            while (n--) Collision_StepY(room, e->x, e->z, &e->y, &e->fall, 0);
        } else if (e->y < 0) {
            e->y += (int32_t)(4096u * vblanks / (hz ? hz : 60)); /* 4 m/s */
            if (e->y > 0) e->y = 0;
        }
        /* Q5 (28/11): o corpo que some: depois do tempo do game_flow, escurece em 1 s e sai (0 = o corpo fica) */
        if (g_GameFlow.corpo_some_s && !e->sumiu) {
            uint32_t t = (uint32_t)e->morto_ms + ms, limite = (uint32_t)g_GameFlow.corpo_some_s * 1000u;
            e->morto_ms = (uint16_t)(t > 65535u ? 65535u : t);
            if (t >= limite) {
                uint32_t f = t - limite;
                if (f >= 1000u) e->sumiu = 1;
                else if (e->burn < 255u) e->burn = (uint8_t)(f * 255u / 1000u) | 1u;
            }
        }
        return;
    }
    e->cooldown_ms = dec_ms(e->cooldown_ms, ms);
    e->limp_ms = dec_ms(e->limp_ms, ms);
    e->stalk_ms = (uint16_t)dec_ms(e->stalk_ms, ms);
    int32_t ex0 = e->x, ez0 = e->z; /* DT-414: o enemy_settle volta para cá se não couber */
    int32_t dx = px - e->x, dz = pz - e->z, dy = py - e->y;
    uint32_t dist = Combat_Isqrt((uint32_t)(dx * dx + dz * dz));
    /* em outro andar (mais de 1 m acima ou abaixo): a distância conta a altura, então não ataca através do piso e
     * vai pelo caminho da grade (a escada) */
    if (pr->movement != CHAR_MOVE_VOO && (dy > 1024 || dy < -1024)) dist = Combat_Isqrt((uint32_t)(dx * dx + dz * dz) + (uint32_t)(dy * dy));
    if (e->state == ENEMY_HIT) {
        if (e->anim.finished) e->state = ENEMY_CHASE;
        return;
    }
    if (e->state == ENEMY_ATTACK) {
        /* golpe no quadro do perfil, se o jogador ainda estiver perto */
        if (!e->hit_done && e->anim.frame >= pr->attack_hit_frame) {
            e->hit_done = 1;
            if (e->shoot) {
                /* Bloco 4: o tiro de longe: ainda vendo o jogador, acerta pela chance da distância */
                s_enemy_rng = s_enemy_rng * 1103515245u + 12345u;
                if (Collision_LineOfSight(room, e->x, e->z, px, pz, e->y - 1331) &&
                    (int32_t)((s_enemy_rng >> 16) % 100u) < Combat_ShootChance(dist, pr->sight_range))
                    Combat_DamagePlayer(pr->attack_damage, true);
            } else if (e->grab && dist <= (uint32_t)(pr->attack_range + pr->attack_range / 3) &&
                Combat_SyncStart(e->grab == 3 ? SYNC_THROW : SYNC_GRAPPLE, (int)(e - s_enemies), px, pz)) {
                e->grab = 0; /* Bloco 2: o golpe virou o agarrão */
            } else if (dist <= (uint32_t)(pr->attack_range + pr->attack_range / 3) && Combat_DamagePlayer(pr->attack_damage, true)) {
                Combat_PoisonPlayer(pr->poison_ms); /* golpe venenoso (aranha) */
            }
        }
        if (e->anim.finished) {
            e->state = ENEMY_CHASE;
            e->cooldown_ms = pr->attack_cooldown_ms;
        }
        return;
    }
    if (s_dead || s_hidden) { /* G8: com o jogador no armário, o inimigo perde o rastro e fica vigiando */
        e->state = ENEMY_IDLE;
        Character_Play(&e->anim, e->clip_idle, 0);
        return;
    }
    if (e->ai) { /* IA por script: decide no lugar do vigiar/perseguir de sempre */
        enemy_ai_script(e, px, py, pz, vblanks, hz, room, dx, dz, dist, ms);
        return;
    }
    if (e->state == ENEMY_IDLE && dist > (uint32_t)pr->sight_range) {
        Character_Play(&e->anim, e->clip_idle, 0);
        return;
    }
    e->state = ENEMY_CHASE;
    if (dist > 0) {
        int32_t ndx = dx * 4096 / (int32_t)dist, ndz = dz * 4096 / (int32_t)dist;
        /* longe e no chão: segue o caminho da grade (contorna o que está no meio); perto ou voando: reto */
        int32_t gx, gz;
        if (pr->movement != CHAR_MOVE_VOO && dist > 1536u && Nav_Direction(e->x, e->y, e->z, &gx, &gz)) {
            ndx = gx;
            ndz = gz;
        }
        uint32_t steps = (vblanks * 60u / (hz ? hz : 60)) * 2u; /* ~360°/s */
        turn_towards(e, ndx, ndz, steps ? steps : 1);
    }
    if (dist <= (uint32_t)pr->attack_range) {
        if (e->cooldown_ms == 0) {
            e->state = ENEMY_ATTACK;
            e->hit_done = 0;
            Character_Play(&e->anim, e->clip_attack, 1);
            push_event_at(COMBAT_EV_ENEMY_ATTACK, e->model, true, e->x, e->z);
        } else {
            Character_Play(&e->anim, e->clip_idle, 0);
        }
        return;
    }
    /* corre se estiver longe, anda quando chega perto */
    bool far = Folego_Passo(&e->folego_gasto, &e->cansado, dist > (uint32_t)(pr->attack_range * 3), g_GameFlow.enemy_stamina_ms,
                            g_GameFlow.enemy_recover_ms, (int32_t)(vblanks * 1000u / (hz ? hz : 60)));
    int32_t speed = far ? pr->run_speed : pr->walk_speed;
    Character_Play(&e->anim, far ? e->clip_run : e->clip_walk, 0);
    int32_t step = (int32_t)((int64_t)speed * vblanks / (hz ? hz : 60));
    if (e->limp_ms) step >>= 1; /* a perna atingida: metade da velocidade (Bloco 1) */
    if ((uint32_t)step > dist - (uint32_t)pr->attack_range / 2) step = (int32_t)(dist - (uint32_t)pr->attack_range / 2);
    if (step < 0) step = 0;
    e->x += (e->fx * step) >> 12;
    e->z += (e->fz * step) >> 12;
    enemy_settle(e, py, dist, vblanks, hz, room, ex0, ez0);
}

/* Inimigos não se atravessam: empurra os pares que estão perto demais. */
static void separate(void) {
    for (uint32_t i = 0; i < s_enemy_count; i++) {
        for (uint32_t j = i + 1; j < s_enemy_count; j++) {
            Enemy *a = &s_enemies[i], *b = &s_enemies[j];
            if (a->state == ENEMY_DEAD || b->state == ENEMY_DEAD) continue;
            int32_t dx = b->x - a->x, dz = b->z - a->z;
            int32_t min = a->model->profile.hit_radius + b->model->profile.hit_radius;
            uint32_t d = Combat_Isqrt((uint32_t)(dx * dx + dz * dz));
            if (d >= (uint32_t)min || d == 0) continue;
            int32_t push = (min - (int32_t)d) / 2;
            a->x -= dx * push / (int32_t)d;
            a->z -= dz * push / (int32_t)d;
            b->x += dx * push / (int32_t)d;
            b->z += dz * push / (int32_t)d;
        }
    }
}

/* EF40 (21/11/2026): o jogador sai do corpo dos inimigos vivos, como o Npc_PushOut faz com os NPCs (o raio de cada um é
 * o hit_radius do perfil). Fora da cena sincronizada (o agarrão e a finalização encostam os dois de propósito). */
int Combat_PushOut(int32_t *px, int32_t *pz, int32_t r) {
    if (s_sync.active) return 0;
    int moveu = 0;
    for (uint32_t i = 0; i < s_enemy_count; i++) {
        const Enemy *e = &s_enemies[i];
        if (e->state == ENEMY_DEAD) continue;
        int32_t min = e->model->profile.hit_radius + r;
        int32_t dx = *px - e->x, dz = *pz - e->z;
        if (dx >= min || dx <= -min || dz >= min || dz <= -min) continue;
        uint32_t d = Combat_Isqrt((uint32_t)(dx * dx + dz * dz));
        if (d >= (uint32_t)min || d == 0) continue; /* exatamente em cima: o quadro seguinte separa */
        *px = e->x + dx * min / (int32_t)d;
        *pz = e->z + dz * min / (int32_t)d;
        moveu = 1;
    }
    return moveu;
}

int32_t Combat_AutoAim(int32_t px, int32_t pz, int32_t vy, int32_t max_deg) {
    /* a frente do jogador é (sen vy, cos vy) (coluna Z do RotMatrix): o ângulo de um ponto é atan2(dx, dz) */
    int32_t face = (vy & 4095) * 360 / 4096;
    if (face > 180) face -= 360;
    int32_t best = -1;
    uint32_t best_d = (uint32_t)COMBAT_SHOT_RANGE + 1u;
    for (uint32_t i = 0; i < s_enemy_count; i++) {
        const Enemy *e = &s_enemies[i];
        if (e->state == ENEMY_DEAD) continue;
        int32_t dx = e->x - px, dz = e->z - pz;
        uint32_t d = Combat_Isqrt((uint32_t)(dx * dx + dz * dz));
        if (d >= best_d) continue;
        int32_t a = Combat_Atan2Deg(dx, dz), diff = a - face;
        while (diff > 180) diff -= 360;
        while (diff < -180) diff += 360;
        if (diff > max_deg || diff < -max_deg) continue;
        best_d = d;
        best = ((a < 0 ? a + 360 : a) * 4096 / 360) & 4095;
    }
    return best;
}

static const RoomDefinition *s_ik_room; /* a sala do último Combat_Update (o IK dos pés e os alvos do tiro, G10) */
static bool s_aim_high;
static int32_t s_last_obj = -1;
static bool s_aiming, s_aim_vital;
static int s_posture;
static uint8_t s_last_zone;
void Combat_SetAimHigh(bool on) { s_aim_high = on; }
bool Combat_AimHigh(void) { return s_aim_high; }
void Combat_SetAim(bool aiming, int posture) {
    s_aiming = aiming;
    s_posture = aiming ? posture : COMBAT_POSTURE_LEVEL;
    s_aim_high = s_posture == COMBAT_POSTURE_HIGH;
}
int Combat_AimPosture(void) { return s_posture; }
uint8_t Combat_LastHitZone(void) { return s_last_zone; }
bool Combat_AimOnVital(void) { return s_aiming && s_aim_vital; }
int32_t Combat_AimHeight(int posture) {
    return posture == COMBAT_POSTURE_HIGH ? 1700 : (posture == COMBAT_POSTURE_LOW ? 615 : 1382); /* 1,66 m, 0,6 m, 1,35 m */
}

uint8_t Combat_ZoneOfPart(const char *name) {
    if (!name) return HIT_ZONE_NONE;
    /* os nomes do conversor (UTF-8): Cabeça, Tronco, Quadril, Braço/Antebraço, Arma, Coxa, Canela, Pé */
    if (!strncmp(name, "Cabe", 4)) return HIT_ZONE_HEAD;
    if (!strncmp(name, "Tronco", 6) || !strncmp(name, "Quadril", 7)) return HIT_ZONE_TORSO;
    if (!strncmp(name, "Bra", 3) || !strncmp(name, "Antebra", 7) || !strncmp(name, "Arma", 4)) return HIT_ZONE_ARM;
    if (!strncmp(name, "Coxa", 4) || !strncmp(name, "Canela", 6) || !strncmp(name, "P\xc3\xa9", 3)) return HIT_ZONE_LEG;
    return HIT_ZONE_NONE;
}

int32_t Combat_ZoneDamage(uint8_t zone, int32_t base) {
    /* o multiplicador em Q8 (256 = 1x) */
    int32_t q8 = zone == HIT_ZONE_HEAD ? 640 : zone == HIT_ZONE_ARM ? 179 : zone == HIT_ZONE_LEG ? 205 : 256;
    int32_t d = (base * q8 + 128) >> 8;
    return d > 0 ? d : 1;
}

int32_t Combat_RaySphere(int32_t ox, int32_t oy, int32_t oz, int32_t dx, int32_t dz, int32_t cx, int32_t cy, int32_t cz, int32_t r) {
    int32_t vx = cx - ox, vy = cy - oy, vz = cz - oz;
    int32_t t = (vx * dx + vz * dz) >> 12; /* a distância ao longo do raio até o ponto mais perto do centro */
    if (t <= 0 || t > COMBAT_SHOT_RANGE) return -1;
    int32_t qx = vx - ((t * dx) >> 12), qz = vz - ((t * dz) >> 12);
    if (qx > r || qx < -r || vy > r || vy < -r || qz > r || qz < -r) return -1; /* longe: sem a conta (e sem estourar) */
    return (qx * qx + vy * vy + qz * qz) <= r * r ? t : -1;
}

/* o centro e o raio de cada peça, no espaço dela (das malhas lidas do CD), feitos uma vez por personagem */
#define ZONE_MODELS 4 /* os personagens de uma sala; o quinto troca o mais antigo (a pilha do build de teste é justa) */
#define ZONE_PARTS  20
typedef struct {
    const CharModel *model;
    int16_t c[ZONE_PARTS][3];
    int16_t r[ZONE_PARTS];
    uint8_t zone[ZONE_PARTS];
} ZoneModel;
static ZoneModel s_zone_models[ZONE_MODELS];
static uint8_t s_zone_next;

static const ZoneModel *zone_model(const CharModel *m) {
    for (int i = 0; i < ZONE_MODELS; i++)
        if (s_zone_models[i].model == m) return &s_zone_models[i];
    for (uint32_t p = 0; p < m->part_count; p++)
        if (!m->parts[p].verts) return NULL; /* ainda não lido do CD */
    {
        ZoneModel *z = &s_zone_models[s_zone_next];
        s_zone_next = (uint8_t)((s_zone_next + 1u) % ZONE_MODELS);
        for (uint32_t p = 0; p < m->part_count && p < ZONE_PARTS; p++) {
            const CharPart *pt = &m->parts[p];
            z->zone[p] = Combat_ZoneOfPart(pt->name);
            int32_t s[3] = { 0, 0, 0 }, n = pt->vert_count;
            for (int32_t v = 0; v < n; v++) {
                s[0] += pt->verts[v].vx;
                s[1] += pt->verts[v].vy;
                s[2] += pt->verts[v].vz;
            }
            if (n == 0) n = 1;
            for (int k = 0; k < 3; k++) z->c[p][k] = (int16_t)(s[k] / n);
            uint32_t big = 0;
            for (int32_t v = 0; v < pt->vert_count; v++) {
                int32_t ex = pt->verts[v].vx - z->c[p][0], ey = pt->verts[v].vy - z->c[p][1], ez = pt->verts[v].vz - z->c[p][2];
                uint32_t d = (uint32_t)(ex * ex + ey * ey + ez * ez);
                if (d > big) big = d;
            }
            /* a esfera dentro da peça (90% do mais longe): a peça comprida não engole as vizinhas */
            z->r[p] = (int16_t)(Combat_Isqrt(big) * 9 / 10);
        }
        z->model = m;
        return z;
    }
}

/* F60: a peça que o último tiro pegou (o enemy_zone), onde ela estava e a direção do tiro (o Combat_SoltarPeca) */
static int s_zona_peca = -1, s_zona_alvo = -1;
static int32_t s_zona_pos[3], s_zona_dir[2];

/* a zona que o tiro pega neste inimigo (a peça mais perto no caminho), ou HIT_ZONE_NONE */
static uint8_t enemy_zone(const Enemy *e, int32_t px, int32_t ray_y, int32_t pz, int32_t pfx, int32_t pfz) {
    const ZoneModel *z = zone_model(e->model);
    if (!z) return HIT_ZONE_NONE;
    int32_t fx = e->fx, fz = e->fz; /* a matriz do mundo do inimigo, como no desenho: gira em Y pela frente dele */
    uint8_t best = HIT_ZONE_NONE;
    uint32_t best_q = 0xFFFFFFFFu; /* a peça com o centro mais perto da linha, em proporção ao raio dela */
    for (uint32_t p = 0; p < e->model->part_count && p < ZONE_PARTS; p++) {
        if (z->zone[p] == HIT_ZONE_NONE || z->r[p] <= 0) continue;
        MATRIX pose;
        if (!Character_PoseMatrix(&e->anim, p, &pose)) break;
        int32_t lx = ((pose.m[0][0] * z->c[p][0] + pose.m[0][1] * z->c[p][1] + pose.m[0][2] * z->c[p][2]) >> 12) + pose.t[0];
        int32_t ly = ((pose.m[1][0] * z->c[p][0] + pose.m[1][1] * z->c[p][1] + pose.m[1][2] * z->c[p][2]) >> 12) + pose.t[1];
        int32_t lz = ((pose.m[2][0] * z->c[p][0] + pose.m[2][1] * z->c[p][1] + pose.m[2][2] * z->c[p][2]) >> 12) + pose.t[2];
        int32_t wx = ((fz * lx + fx * lz) >> 12) + e->x, wy = ly + e->y, wz = ((-fx * lx + fz * lz) >> 12) + e->z;
        int32_t r = z->r[p], t = Combat_RaySphere(px, ray_y, pz, pfx, pfz, wx, wy, wz, r);
        if (t < 0) continue;
        int32_t qx = wx - px - ((t * pfx) >> 12), qy = wy - ray_y, qz = wz - pz - ((t * pfz) >> 12);
        uint32_t q = (uint32_t)((qx * qx + qy * qy + qz * qz) / (r > 16 ? (r * r) >> 8 : 1));
        if (q < best_q) {
            best_q = q;
            best = z->zone[p];
            s_zona_peca = (int)p;
            s_zona_pos[0] = wx;
            s_zona_pos[1] = wy;
            s_zona_pos[2] = wz;
            s_zona_dir[0] = pfx;
            s_zona_dir[1] = pfz;
        }
    }
    return best;
}

int Combat_SoltarPeca(int alvo, int peca) {
    if (alvo < 0 || alvo >= COMBAT_MAX_ENEMIES || !s_enemies[alvo].active || !s_enemies[alvo].model) return -1;
    Enemy *e = &s_enemies[alvo];
    int ultima = alvo == s_zona_alvo && peca < 0;
    if (peca < 0) peca = alvo == s_zona_alvo ? s_zona_peca : -1;
    if (peca < 0 || peca >= 16 || (uint32_t)peca >= e->model->part_count || ((e->anim.soltas >> peca) & 1u)) return -1;
    e->anim.soltas |= (uint16_t)(1u << peca);
    /* o pedaço sai de onde a peça estava (o último tiro) ou do peito, para trás do tiro (ou da frente do inimigo) */
    int32_t x = ultima ? s_zona_pos[0] : e->x, y = ultima ? s_zona_pos[1] : e->y - 768, z = ultima ? s_zona_pos[2] : e->z;
    int32_t fx = ultima ? s_zona_dir[0] : -e->fx, fz = ultima ? s_zona_dir[1] : -e->fz;
    return Pedacos_SoltarPeca(e->model, peca, x, y, z, fx, fz);
}

/* ------------------------------------------------------------------ Bloco 2: as ações sincronizadas (29/10) */


static void sync_reset(void) {
    memset(&s_sync, 0, sizeof(s_sync));
    s_sync.enemy = -1;
}

bool Combat_SyncActive(void) { return s_sync.active; }
uint8_t Combat_SyncType(void) { return s_sync.active ? s_sync.type : SYNC_NONE; }
bool Combat_SyncPlayerHit(void) { return s_sync.type == SYNC_GRAPPLE || s_sync.type == SYNC_THROW; }
int16_t Combat_SyncEscape(void) { return s_sync.escape; }
uint8_t Combat_SyncLastResult(void) { return s_sync.result; }

int16_t Combat_SyncPlayerYaw(void) {
    /* a frente do jogador é (sen, cos) do ângulo: o ângulo de (ux, uz) */
    int32_t a = Combat_Atan2Deg(s_sync.ux, s_sync.uz);
    if (a < 0) a += 360;
    return (int16_t)((a * 4096 / 360) & 4095);
}

void Combat_SyncMash(void) {
    if (!s_sync.active || !Combat_SyncPlayerHit()) return;
    int32_t e = s_sync.escape + (s_sync.type == SYNC_THROW ? 256 : 512);
    s_sync.escape = (int16_t)(e > 4096 ? 4096 : e);
}

int32_t Combat_SyncDistance(void) {
    if (s_sync.enemy < 0) return -1;
    const Enemy *e = &s_enemies[s_sync.enemy];
    int32_t dx = e->x - s_sync.px, dz = e->z - s_sync.pz;
    return (int32_t)Combat_Isqrt((uint32_t)(dx * dx + dz * dz));
}

bool Combat_SyncStart(uint8_t type, int i, int32_t px, int32_t pz) {
    if (s_sync.active || i < 0 || (uint32_t)i >= s_enemy_count || s_dead) return false;
    Enemy *e = &s_enemies[i];
    if (e->state == ENEMY_DEAD) return false;
    int32_t dx = e->x - px, dz = e->z - pz;
    uint32_t d = Combat_Isqrt((uint32_t)(dx * dx + dz * dz));
    s_sync.ux = d ? dx * 4096 / (int32_t)d : 0;
    s_sync.uz = d ? dz * 4096 / (int32_t)d : 4096;
    s_sync.type = type;
    s_sync.enemy = (int8_t)i;
    s_sync.active = true;
    s_sync.frame = 0;
    s_sync.escape = 0;
    s_sync.done_hit = false;
    s_sync.sx = e->x;
    s_sync.sz = e->z;
    s_sync.px = px;
    s_sync.pz = pz;
    /* a distância de cada ação (entre os pés), os quadros (60 por segundo) e o quadro do golpe */
    switch (type) {
    case SYNC_GRAPPLE: s_sync.lock = 870; s_sync.total = 120; s_sync.damage_frame = 90; break;
    case SYNC_THROW: s_sync.lock = 900; s_sync.total = 120; s_sync.damage_frame = 90; break;
    case SYNC_FINISHER: s_sync.lock = 1000; s_sync.total = 45; s_sync.damage_frame = 20; break;
    default: s_sync.lock = 620; s_sync.total = 50; s_sync.damage_frame = 25; break; /* furtiva: bem perto, pelas costas */
    }
    /* o inimigo: o agarrão é o golpe dele; a finalização e a execução, a reação */
    e->state = ENEMY_ATTACK;
    e->hit_done = 1; /* o golpe comum não conta: quem decide é a ação */
    Character_Play(&e->anim, (type == SYNC_GRAPPLE || type == SYNC_THROW) ? e->clip_attack : e->clip_hit, 1);
    printf("PS1ENGINE:SYNC comecou tipo=%u inimigo=%d distancia=%d\n", (unsigned)type, i, (int)d);
    return true;
}

/* a âncora: a distância (ao longo da linha da ação) da peça de contato do inimigo até o jogador */
static int32_t sync_anchor(const Enemy *e, uint8_t zone, int32_t *got) {
    const ZoneModel *z = zone_model(e->model);
    if (!z) return 0;
    int32_t fx = e->fx, fz = e->fz;
    for (uint32_t p = 0; p < e->model->part_count && p < ZONE_PARTS; p++) {
        if (z->zone[p] != zone) continue;
        MATRIX pose;
        if (!Character_PoseMatrix(&e->anim, p, &pose)) return 0;
        int32_t lx = ((pose.m[0][0] * z->c[p][0] + pose.m[0][1] * z->c[p][1] + pose.m[0][2] * z->c[p][2]) >> 12) + pose.t[0];
        int32_t lz = ((pose.m[2][0] * z->c[p][0] + pose.m[2][1] * z->c[p][1] + pose.m[2][2] * z->c[p][2]) >> 12) + pose.t[2];
        int32_t wx = ((fz * lx + fx * lz) >> 12) + e->x, wz = ((-fx * lx + fz * lz) >> 12) + e->z;
        *got = (((wx - s_sync.px) * s_sync.ux + (wz - s_sync.pz) * s_sync.uz) >> 12);
        return 1;
    }
    return 0;
}

static void sync_update(int32_t px, int32_t pz, uint32_t vblanks, uint32_t hz) {
    if (!s_sync.active) return;
    Enemy *e = &s_enemies[s_sync.enemy];
    uint32_t ticks = (vblanks * 60u) / (hz ? hz : 60u);
    s_sync.frame = (uint16_t)(s_sync.frame + (ticks ? ticks : (vblanks ? 1u : 0u)));
    s_sync.px = px;
    s_sync.pz = pz;
    /* travado: na distância da ação, chegando lá em 4 quadros (Lerp Q12) */
    int32_t tx = px + ((s_sync.ux * s_sync.lock) >> 12), tz = pz + ((s_sync.uz * s_sync.lock) >> 12);
    int32_t k = s_sync.frame >= SYNC_LERP_FRAMES ? 4096 : (int32_t)s_sync.frame * 4096 / SYNC_LERP_FRAMES;
    e->x = s_sync.sx + (((tx - s_sync.sx) * k) >> 12);
    e->z = s_sync.sz + (((tz - s_sync.sz) * k) >> 12);
    /* de frente (agarrão, finalização) ou de costas (furtiva) para o jogador */
    if (s_sync.type == SYNC_STEALTH) {
        e->fx = s_sync.ux;
        e->fz = s_sync.uz;
    } else {
        e->fx = -s_sync.ux;
        e->fz = -s_sync.uz;
    }
    if (s_sync.frame >= SYNC_LERP_FRAMES) {
        /* a âncora: no agarrão a mão (o braço) do inimigo no peito do jogador (25 cm à frente); na finalização e na
         * execução, o tronco dele na frente da arma (a distância da ação menos 15 cm) */
        bool grab = Combat_SyncPlayerHit();
        int32_t got = 0, want = grab ? 256 : s_sync.lock - 154;
        if (sync_anchor(e, grab ? HIT_ZONE_ARM : HIT_ZONE_TORSO, &got)) {
            int32_t fix = want - got;
            if (fix > 300) fix = 300;
            if (fix < -300) fix = -300;
            e->x += (s_sync.ux * fix) >> 12;
            e->z += (s_sync.uz * fix) >> 12;
        }
    }
    if (Combat_SyncPlayerHit() && s_sync.escape >= 4096 && !s_sync.done_hit) {
        /* escapou: o inimigo é empurrado e cambaleia */
        s_sync.done_hit = true;
        s_sync.result = 1;
        e->x += (s_sync.ux * 820) >> 12;
        e->z += (s_sync.uz * 820) >> 12;
        e->state = ENEMY_HIT;
        Character_Play(&e->anim, e->clip_hit, 1);
        e->cooldown_ms = e->model->profile.attack_cooldown_ms * 2u;
        s_sync.active = false;
        printf("PS1ENGINE:SYNC escapou quadro=%u\n", (unsigned)s_sync.frame);
        return;
    }
    if (Combat_SyncPlayerHit() && s_sync.escape > 0) {
        int32_t d = s_sync.escape - (int32_t)(ticks ? ticks : 1u) * 20; /* depois da conferência (o aperto que chegou a 4096 vale); o escape cai devagar: tem de apertar sem parar */
        s_sync.escape = (int16_t)(d < 0 ? 0 : d);
    }
    if (!s_sync.done_hit && s_sync.frame >= s_sync.damage_frame) {
        s_sync.done_hit = true;
        if (Combat_SyncPlayerHit()) {
            int32_t mult = s_sync.type == SYNC_THROW ? 3 : 2;
            Combat_DamagePlayer((int32_t)e->model->profile.attack_damage * mult, true);
            Combat_PoisonPlayer(e->model->profile.poison_ms);
            s_sync.result = 2;
        } else {
            /* a finalização e a execução: 4 tiros de uma vez (o inimigo comum cai; o chefe só sente) */
            e->health -= 4 * COMBAT_SHOT_DAMAGE;
            jogo_bater((int)(e - s_enemies), 4 * COMBAT_SHOT_DAMAGE); /* CP5 */
            Impact_Spawn(IMPACT_SANGUE, e->x, e->y - 1229, e->z);
            if (e->health <= 0) {
                e->health = 0;
                e->state = ENEMY_DEAD;
                Character_Play(&e->anim, e->clip_die, 1);
                push_event_at(COMBAT_EV_ENEMY_DIE, e->model, true, e->x, e->z);
            } else {
                push_event_at(COMBAT_EV_ENEMY_HIT, e->model, true, e->x, e->z);
            }
            s_sync.result = 3;
        }
        printf("PS1ENGINE:SYNC golpe tipo=%u quadro=%u resultado=%u\n", (unsigned)s_sync.type, (unsigned)s_sync.frame, (unsigned)s_sync.result);
    }
    if (s_sync.frame >= s_sync.total) {
        s_sync.active = false;
        if (e->state != ENEMY_DEAD) {
            e->state = ENEMY_CHASE;
            e->cooldown_ms = e->model->profile.attack_cooldown_ms;
        }
    }
}

/* o tiro de perto que vira finalização (atordoado, à frente) ou execução (nas costas, sem ter visto o jogador) */
static bool sync_try_close(int32_t px, int32_t pz, int32_t pfx, int32_t pfz) {
    for (uint32_t i = 0; i < s_enemy_count; i++) {
        const Enemy *e = &s_enemies[i];
        if (e->state == ENEMY_DEAD) continue;
        int32_t dx = e->x - px, dz = e->z - pz;
        uint32_t d = Combat_Isqrt((uint32_t)(dx * dx + dz * dz));
        if (d == 0 || d > 1434) continue; /* 1,4 m */
        int32_t ux = dx * 4096 / (int32_t)d, uz = dz * 4096 / (int32_t)d;
        if (((ux * pfx + uz * pfz) >> 12) < 2896) continue; /* à frente do jogador (45 graus) */
        bool stunned = e->state == ENEMY_HIT || e->limp_ms > 0;
        bool back = ((e->fx * ux + e->fz * uz) >> 12) > 2048 && e->state == ENEMY_IDLE; /* olhando para longe */
        if (stunned) return Combat_SyncStart(SYNC_FINISHER, (int)i, px, pz);
        if (back) return Combat_SyncStart(SYNC_STEALTH, (int)i, px, pz);
    }
    return false;
}

int32_t Combat_AimLookDeg(int32_t px, int32_t pz, int32_t face_q12) {
    int32_t face = face_q12 * 360 / 4096, best = 0;
    uint32_t best_d = 0xFFFFFFFFu;
    for (uint32_t i = 0; i < s_enemy_count; i++) {
        const Enemy *e = &s_enemies[i];
        if (e->state == ENEMY_DEAD) continue;
        int32_t dx = e->x - px, dz = e->z - pz;
        uint32_t d = Combat_Isqrt((uint32_t)(dx * dx + dz * dz));
        if (d > COMBAT_SHOT_RANGE || d >= best_d) continue;
        int32_t diff = Combat_Atan2Deg(dx, dz) - face;
        while (diff > 180) diff -= 360;
        while (diff < -180) diff += 360;
        if (diff > 15 || diff < -15) continue;
        best_d = d;
        best = diff;
    }
    return best;
}
int32_t Combat_LastShotObject(void) { return s_last_obj; }

/* o tiro (de px, pz na direção pfx, pfz em Q12, na altura py) contra a caixa: a distância até entrar nela, ou -1 */
int32_t Combat_RayBox(const RoomAABB *b, int32_t px, int32_t py, int32_t pz, int32_t pfx, int32_t pfz) {
    if (!b || py < b->min.vy || py > b->max.vy) return -1;
    int64_t tn = 0, tf = (int64_t)COMBAT_SHOT_RANGE;
    const int32_t o[2] = { px, pz }, d[2] = { pfx, pfz }, lo[2] = { b->min.vx, b->min.vz }, hi[2] = { b->max.vx, b->max.vz };
    for (int k = 0; k < 2; k++) {
        if (d[k] == 0) {
            if (o[k] < lo[k] || o[k] > hi[k]) return -1;
            continue;
        }
        int64_t t1 = ((int64_t)(lo[k] - o[k]) << 12) / d[k], t2 = ((int64_t)(hi[k] - o[k]) << 12) / d[k];
        if (t1 > t2) {
            int64_t s = t1;
            t1 = t2;
            t2 = s;
        }
        if (t1 > tn) tn = t1;
        if (t2 < tf) tf = t2;
        if (tn > tf) return -1;
    }
    return (int32_t)tn;
}

/* a cabeça: o alto do corpo (e->y - 2 x a meia altura), meio raio para baixo; pega com a mira a até um raio dela */
bool Combat_IsHeadshot(int32_t ey, int32_t body_height, int32_t hit_radius, int32_t shot_y) {
    int32_t head = ey - 2 * body_height + hit_radius / 2, d = head - shot_y;
    return (d < 0 ? -d : d) <= hit_radius;
}

int Combat_Shoot(int32_t px, int32_t py, int32_t pz, int32_t pfx, int32_t pfz) {
    int best = -1;
    int32_t best_t = COMBAT_SHOT_RANGE + 1;
    int32_t chest = py - Combat_AimHeight(s_posture); /* a altura da linha do tiro: a postura da mira (Bloco 1) */
    s_last_obj = -1;
    for (uint32_t i = 0; i < s_enemy_count; i++) {
        Enemy *e = &s_enemies[i];
        if (e->state == ENEMY_DEAD) continue;
        const CharProfile *pr = &e->model->profile;
        int32_t dx = e->x - px, dz = e->z - pz;
        int32_t t = (dx * pfx + dz * pfz) >> 12; /* distância ao longo do tiro */
        if (t <= 0 || t > COMBAT_SHOT_RANGE) continue;
        int32_t lateral = (dx * pfz - dz * pfx) >> 12; /* distância de lado */
        if (lateral < 0) lateral = -lateral;
        if (lateral > pr->hit_radius) continue;
        int32_t body = e->y - pr->body_height;  /* centro do corpo */
        int32_t dy = body - chest;
        if (dy < 0) dy = -dy;
        if (dy > pr->body_height + pr->hit_radius) continue;
        if (t < best_t) {
            best_t = t;
            best = (int)i;
        }
    }
    /* G10: os alvos da sala na frente do inimigo levam o tiro */
    const RoomDefinition *room = s_ik_room;
    int32_t obj = -1, obj_t = best_t;
    for (uint32_t i = 0; room && room->interactions && i < room->interaction_count; i++) {
        if (room->interactions[i].kind != 3) continue;
        int32_t t = Combat_RayBox(&room->interactions[i].box, px, chest, pz, pfx, pfz);
        if (t >= 0 && t < obj_t) {
            obj_t = t;
            obj = (int32_t)i;
        }
    }
    if (obj >= 0) {
        s_last_obj = obj;
        Impact_Spawn(IMPACT_FAISCA, px + ((pfx * obj_t) >> 12), chest, pz + ((pfz * obj_t) >> 12));
        Script_Post(SCRIPT_EV_INTERAGIR, (uint16_t)((room->id << 4) | (uint32_t)(obj + 1)));
        printf("PS1ENGINE:ALVO sala=%u interacao=%d a %d.%02d m\n", (unsigned)room->id, (int)obj + 1, (int)(obj_t / 1024),
               (int)(obj_t % 1024 * 100 / 1024));
        return -1;
    }
    if (best >= 0) {
        Enemy *e = &s_enemies[best];
        s_zona_peca = -1;
        uint8_t zone = enemy_zone(e, px, chest, pz, pfx, pfz);
        s_zona_alvo = s_zona_peca >= 0 ? best : -1; /* F60: o jogo pode soltar a peça no jogo_bater */
        if (zone == HIT_ZONE_NONE) /* sem peças com nome ou sem esfera no caminho: pela altura, como no G10 */
            zone = s_aim_high && Combat_IsHeadshot(e->y, e->model->profile.body_height, e->model->profile.hit_radius, chest) ? HIT_ZONE_HEAD
                   : (s_posture == COMBAT_POSTURE_LOW ? HIT_ZONE_LEG : HIT_ZONE_TORSO);
        s_last_zone = zone;
        int32_t dano_zona = Combat_ZoneDamage(zone, COMBAT_SHOT_DAMAGE);
        e->health -= dano_zona;
        e->vaga = 0; /* E3: a vaga volta no dano */
        jogo_bater(best, (int)dano_zona); /* CP5 */
        if (zone == HIT_ZONE_LEG) e->limp_ms = COMBAT_LIMP_MS; /* a perna: manca */
        printf("PS1ENGINE:ZONA inimigo=%d zona=%u vida=%d\n", best, (unsigned)zone, (int)e->health);
        Impact_Spawn(IMPACT_SANGUE, e->x, chest, e->z); /* G6: o sangue na altura da mira */
        if (e->health <= 0) {
            e->health = 0;
            e->state = ENEMY_DEAD;
            Character_Play(&e->anim, e->clip_die, 1);
            push_event_at(COMBAT_EV_ENEMY_DIE, e->model, true, e->x, e->z);
        } else {
            push_event_at(COMBAT_EV_ENEMY_HIT, e->model, true, e->x, e->z);
            /* EF41: o tiro empurra o inimigo na direção dele (~30 cm, parando na parede) */
            e->kb_x = (pfx * COMBAT_RECUO) >> 12;
            e->kb_z = (pfz * COMBAT_RECUO) >> 12;
            /* a cabeça e o braço interrompem o golpe; o tronco e a perna não (Bloco 1) */
            if (e->state != ENEMY_ATTACK || zone == HIT_ZONE_HEAD || zone == HIT_ZONE_ARM) {
                e->state = ENEMY_HIT;
                Character_Play(&e->anim, Combat_ZoneHitClip(e->model, zone, e->clip_hit), 1);
            }
        }
    }
    return best;
}

/*
 * O IK dos pés dos inimigos (DT-361, 22/10): a mesma conta do jogador (PlayerFootIK no main, DT-190) para cada inimigo
 * com pernas que está na tela e a menos de ENEMY_IK_DEPTH da câmera: o chão embaixo de cada sola (as caixas de chão da
 * sala do último Combat_Update), o chão mais baixo abaixa o corpo (só no desenho; a posição do inimigo não muda) e as
 * pernas sobem até o chão delas. O custo é medido no IKINIMIGOTEST.
 */
#define ENEMY_IK_DEPTH (8 * 1024)
#define ENEMY_IK_MAX   1 /* inimigos com o IK por quadro, os mais perto: ~17 linhas cada no pior caso (IKINIMIGOTEST) */
static int s_enemy_ik = 1;

void Combat_SetEnemyFootIK(int on) { s_enemy_ik = on; }

int Combat_EnemyFootIK(const Enemy *e, const RoomDefinition *room, MATRIX *world) {
    if (!room || !e->active || e->state == ENEMY_DEAD || !Character_Legs(e->anim.model)) return 0;
    int32_t so[CHAR_LEGS_MAX][3], dy[CHAR_LEGS_MAX] = { 0 };
    const CharInstance *layers[1] = { &e->anim };
    int legs = Character_Soles(layers, NULL, 1, so);
    int32_t body = 0;
    for (int k = 0; k < legs; k++) {
        int32_t wx = ((world->m[0][0] * so[k][0] + world->m[0][1] * so[k][1] + world->m[0][2] * so[k][2]) >> 12) + world->t[0];
        int32_t wz = ((world->m[2][0] * so[k][0] + world->m[2][1] * so[k][1] + world->m[2][2] * so[k][2]) >> 12) + world->t[2];
        int32_t g;
        if (!Collision_GroundY(room, wx, wz, world->t[1], &g)) continue;
        int32_t d = g - world->t[1]; /* Y para baixo: + = o chão embaixo desta sola é mais baixo que os pés */
        if (d > CHAR_IK_MAX_DY) d = CHAR_IK_MAX_DY;
        if (d < -CHAR_IK_MAX_DY) d = -CHAR_IK_MAX_DY;
        dy[k] = d;
        if (d > body) body = d;
    }
    for (int k = 0; k < legs; k++) dy[k] -= body;
    world->t[1] += body;
    Character_SetFootIK(e->anim.model, dy);
    return legs;
}

void Combat_Update(const RoomDefinition *room, int32_t px, int32_t py, int32_t pz, int32_t pfx, int32_t pfz,
                   bool fired, uint32_t vblanks, uint32_t video_hz) {
    uint32_t ms = ms_of(vblanks, video_hz);
    s_last_px = px, s_last_py = py, s_last_pz = pz;
    s_ik_room = room;
    s_invuln_ms = dec_ms(s_invuln_ms, ms);
    s_react_ms = dec_ms(s_react_ms, ms);
    if (s_dead) s_dead_ms += ms;
    /* Bloco 1: mirando, a linha do tiro passa pela cabeça de um inimigo? (o brilho no cano e o pulso no controle) */
    bool vital = false;
    if (s_aiming && !s_dead) {
        int32_t ray_y = py - Combat_AimHeight(s_posture);
        for (uint32_t i = 0; i < s_enemy_count && !vital; i++) {
            const Enemy *e = &s_enemies[i];
            if (e->state == ENEMY_DEAD) continue;
            int32_t dx = e->x - px, dz = e->z - pz;
            if (((dx * pfx + dz * pfz) >> 12) <= 0) continue;
            vital = enemy_zone(e, px, ray_y, pz, pfx, pfz) == HIT_ZONE_HEAD;
        }
        if (vital && !s_aim_vital) Vibra_Pulso(60, 33, true); /* um quadro de pulso no motor pequeno ao alinhar */
    }
    s_aim_vital = vital;
    if (fired && !s_dead) {
        push_event(COMBAT_EV_SHOT, NULL);
        Vibra_Pulso(120, 100, true); /* C1: o coice da arma */
        /* Bloco 2: de perto, num atordoado ou nas costas, o tiro vira a finalização ou a execução */
        if (s_sync.active || !sync_try_close(px, pz, pfx, pfz)) Combat_Shoot(px, py, pz, pfx, pfz);
    }
    sync_update(px, pz, vblanks, video_hz);
    Combat_ApplyHazards(room, px, py, pz, vblanks, video_hz);
    Combat_UpdatePoison(ms);
    spawn_tick(room, px, pz, ms); /* os spawns (item 48d): as mortes contadas e quem nasce agora */
    /* Bloco 4: o barulho do jogador neste quadro (o tiro dura 0,6 s; os passos pela velocidade) e o alerta */
    s_shot_ms = fired && !s_dead ? 600u : dec_ms(s_shot_ms, ms);
    s_alert_ms = dec_ms(s_alert_ms, ms);
    s_pfx = pfx;
    s_pfz = pfz;
    s_step_r = 0;
    if (s_prev_ok && vblanks) {
        int32_t mx = px - s_prev_px, mz = pz - s_prev_pz;
        uint32_t vel = Combat_Isqrt((uint32_t)(mx * mx + mz * mz)) * (video_hz ? video_hz : 60u) / vblanks; /* unidades/s */
        s_step_r = vel > 2560u ? COMBAT_OUVE_CORRER : vel > 300u ? COMBAT_OUVE_ANDAR : 0;
    }
    s_prev_px = px;
    s_prev_pz = pz;
    s_prev_ok = 1;
    /* Bloco 4: o perseguidor entra pela porta (o lugar do jogador ao chegar) 3 s depois, se o jogador já saiu dela */
    if (s_stalker.model) {
        if (s_stalker.entry) {
            s_stalker.x = px;
            s_stalker.z = pz;
            s_stalker.entry = 0;
        }
        s_stalker.wait_ms = dec_ms(s_stalker.wait_ms, ms);
        int32_t sx = px - s_stalker.x, sz = pz - s_stalker.z;
        if (!s_stalker.wait_ms && sx * sx + sz * sz > 2048 * 2048) {
            int k = Combat_SpawnEnemy(s_stalker.model, s_stalker.x, 0, s_stalker.z, sx, sz);
            if (k >= 0) {
                int32_t g = 0;
                if (room && Collision_GroundY(room, s_stalker.x, s_stalker.z, 0, &g)) s_enemies[k].y = g;
                s_enemies[k].health = s_stalker.health;
                s_enemies[k].state = ENEMY_CHASE;
                s_enemies[k].stalk_ms = (uint16_t)COMBAT_PERSEGUE_MS;
                printf("PS1ENGINE:COMBAT o perseguidor %s entrou pela porta\n", s_stalker.model->name);
            }
            s_stalker.model = NULL;
        }
    }
    s_ai_tick++;
    /* o campo de fluxo só é refeito quando o jogador muda de célula ou de andar. 03/11: e só com inimigo na sala (quem
     * usa o campo): sem nenhum, a busca da grade inteira (~1700 linhas numa sala aberta de 24 x 30 m com o terreno em
     * níveis) travava o quadro a cada meio metro andado (o piloto da rota, M4) */
    if (s_enemy_count > 0) Nav_SetGoal(px, py, pz);
    s_sleeping = 0;
    s_far = 0;
    for (uint32_t i = 0; i < s_enemy_count; i++) {
        Enemy *e = &s_enemies[i];
        /* P28: longe do jogador, parado (o tempo não acumula) */
        s_longe[i] = (uint8_t)(s_longe_ligado && Combat_Longe(e->x - px, e->z - pz, s_longe[i]));
        if (s_longe[i]) {
            s_ai_acc[i] = 0;
            s_far++;
            continue;
        }
        s_ai_acc[i] += vblanks;
        /* longe: a cada 2 ou 4 quadros; fora da câmera e parado: dorme (a cada COMBAT_AI_SLEEP, item 41d) */
        uint32_t period = vblanks <= 7u ? Combat_AiPeriodFor(e->x - px, e->z - pz, s_on_screen[i], e->state) : 1u;
        if (period == COMBAT_AI_SLEEP) s_sleeping++;
        if (period > 1u && (s_ai_tick + i) % period != 0u) continue; /* longe: espera a vez dele */
        enemy_update(e, px, py, pz, s_ai_acc[i], video_hz, room);
        s_ai_acc[i] = 0;
        s_ai_updates[i]++;
    }
    separate();
}

/* --------------------------------------------------------------------- Bloco 4: a cobertura e o tiro de longe */

int32_t Combat_CoverPoint(const RoomDefinition *room, int32_t ex, int32_t ez, int32_t px, int32_t pz, int32_t *cx, int32_t *cz) {
    int32_t best = -1;
    if (!room || !room->colliders) return -1;
    for (uint32_t i = 0; i < room->collider_count; i++) {
        const RoomCollider *b = &room->colliders[i];
        int32_t hx = (b->x1 - b->x0) / 2, hz = (b->z1 - b->z0) / 2;
        /* de pé (o topo 1 m acima do chão, o pé no chão) e do tamanho de um móvel (até 4 m de lado) */
        if (b->y0 > -1024 || b->y1 < -200 || hx > 2048 || hz > 2048) continue;
        int32_t mx = (b->x0 + b->x1) / 2, mz = (b->z0 + b->z1) / 2;
        int32_t dx = mx - ex, dz = mz - ez;
        if (dx > COMBAT_COBERTURA_MAX || dx < -COMBAT_COBERTURA_MAX || dz > COMBAT_COBERTURA_MAX || dz < -COMBAT_COBERTURA_MAX) continue;
        uint32_t d = Combat_Isqrt((uint32_t)(dx * dx + dz * dz));
        if (d > (uint32_t)COMBAT_COBERTURA_MAX || (best >= 0 && d >= (uint32_t)best)) continue;
        /* o ponto do outro lado da caixa, longe do jogador: o centro mais a meia medida maior e 40 cm */
        int32_t ox = mx - px, oz = mz - pz;
        uint32_t od = Combat_Isqrt((uint32_t)(ox * ox + oz * oz));
        if (!od) continue;
        int32_t r = (hx > hz ? hx : hz) + 410;
        *cx = mx + ox * r / (int32_t)od;
        *cz = mz + oz * r / (int32_t)od;
        best = (int32_t)d;
    }
    return best;
}

int32_t Combat_ShootChance(uint32_t dist, int32_t sight) {
    if (sight <= 0) return 90;
    if (dist >= (uint32_t)sight) return 30;
    return 90 - (int32_t)(60u * dist / (uint32_t)sight);
}

uint32_t Combat_AlertMs(void) { return s_alert_ms; }

int32_t Combat_HeardAt(uint32_t dist) {
    return (s_shot_ms && dist <= (uint32_t)COMBAT_OUVE_TIRO) ? 2 : (s_step_r && dist <= (uint32_t)s_step_r) ? 1 : 0;
}

void Combat_DebugSetStalk(uint32_t i) {
    if (i < s_enemy_count) s_enemies[i].stalk_ms = (uint16_t)COMBAT_PERSEGUE_MS;
}

const CharModel *Combat_StalkerPending(uint32_t *wait_ms) {
    if (wait_ms) *wait_ms = s_stalker.wait_ms;
    return s_stalker.model;
}

/* --------------------------------------------------------------------- desenho */

static uint32_t s_culled_enemies;

uint32_t Combat_CulledEnemies(void) { return s_culled_enemies; }

uint32_t Combat_DrawEnemies(uint32_t *ot, uint32_t ot_length, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size) {
    uint32_t drawn = 0;
    s_culled_enemies = 0;
    const MATRIX *v = RoomRender_View();
    /* o IK dos pés só nos ENEMY_IK_MAX inimigos na tela mais perto da câmera, a menos de ENEMY_IK_DEPTH (o custo medido
     * no IKINIMIGOTEST: ~4 linhas por perna com todas no degrau; no chão plano nenhuma perna é resolvida) */
    int ik[ENEMY_IK_MAX];
    int32_t ik_depth[ENEMY_IK_MAX];
    for (int k = 0; k < ENEMY_IK_MAX; k++) {
        ik[k] = -1;
        ik_depth[k] = 0;
    }
    for (uint32_t i = 0; i < s_enemy_count; i++) {
        const Enemy *e = &s_enemies[i];
        /* fora da câmera (ou longe, P28): nem passa pela GTE */
        s_on_screen[i] = (uint8_t)(!s_longe[i] && enemy_visible(e));
        if (!s_on_screen[i]) {
            s_culled_enemies++;
            continue;
        }
        if (!s_enemy_ik) continue;
        int32_t depth = ((v->m[2][0] * e->x + v->m[2][1] * e->y + v->m[2][2] * e->z) >> 12) + v->t[2];
        if (depth >= ENEMY_IK_DEPTH) continue;
        /* entra no lugar do mais longe dos escolhidos (ou numa vaga) */
        int pior = 0;
        for (int k = 1; k < ENEMY_IK_MAX; k++) {
            if (ik[k] < 0 || (ik[pior] >= 0 && ik_depth[k] > ik_depth[pior])) pior = k;
        }
        if (ik[pior] < 0 || depth < ik_depth[pior]) {
            ik[pior] = (int)i;
            ik_depth[pior] = depth;
        }
    }
    for (uint32_t i = 0; i < s_enemy_count; i++) {
        if (!s_on_screen[i] || s_enemies[i].sumiu) continue; /* Q5: o corpo que já sumiu */
        const Enemy *e = &s_enemies[i];
        /* rotação em Y a partir da direção (coluna Z = frente, coluna X = direita), sem seno nem cosseno */
        MATRIX world = { { { (int16_t)e->fz, 0, (int16_t)e->fx }, { 0, 4096, 0 }, { (int16_t)-e->fx, 0, (int16_t)e->fz } },
                         { e->x, e->y, e->z } };
        {
            /* P28: o corpo desconta o que o root motion já andou (o pé apoiado fica no lugar; o IK vê o mesmo) */
            int32_t ox, oz;
            Character_RootOffset(&e->raiz, e->fx, e->fz, &ox, &oz);
            world.t[0] -= ox;
            world.t[2] -= oz;
        }
        for (int k = 0; k < ENEMY_IK_MAX; k++) {
            if (ik[k] == (int)i) Combat_EnemyFootIK(e, s_ik_room, &world);
        }
        /* a sombra no chão (23/10): no chão de baixo, mesmo para quem voa */
        int32_t chao = 0;
        if (!Collision_GroundY(s_ik_room, e->x, e->z, e->y, &chao)) chao = 0;
        Character_DrawShadow(e->x, chao, e->z, CHAR_SHADOW_RADIUS, v, ot, ot_length, prim_pool, prim_offset, pool_size);
        RoomRender_SetModelBurn(e->burn); /* 29/10: o corpo queimando escurece */
        drawn += Character_Draw(&e->anim, &world, v, ot, ot_length, prim_pool, prim_offset, pool_size);
        RoomRender_SetModelBurn(0);
    }
    return drawn;
}

/* D1: a distância (unidades, no chão) do inimigo vivo mais perto; -1 sem nenhum (a camada de tensão da música) */
int32_t Combat_NearestEnemyDist(int32_t px, int32_t pz) {
    int32_t best = -1;
    for (uint32_t i = 0; i < s_enemy_count; i++) {
        const Enemy *e = &s_enemies[i];
        if (!e->active || e->state == ENEMY_DEAD) continue;
        int32_t dx = e->x - px, dz = e->z - pz;
        int32_t d = (int32_t)Combat_Isqrt((uint32_t)(dx * dx + dz * dz));
        if (best < 0 || d < best) best = d;
    }
    return best;
}

uint32_t Combat_ChasingNear(int32_t px, int32_t pz, int32_t raio) {
    uint32_t n = 0;
    for (uint32_t i = 0; i < s_enemy_count; i++) {
        const Enemy *e = &s_enemies[i];
        if (!e->active || s_longe[i] || (e->state != ENEMY_CHASE && e->state != ENEMY_ATTACK)) continue;
        int32_t dx = e->x - px, dz = e->z - pz;
        if (dx > raio || dx < -raio || dz > raio || dz < -raio) continue;
        if ((int32_t)Combat_Isqrt((uint32_t)(dx * dx + dz * dz)) <= raio) n++;
    }
    return n;
}

bool Combat_AnyChasing(void) {
    for (uint32_t i = 0; i < s_enemy_count; i++) {
        const Enemy *e = &s_enemies[i];
        if (e->active && !s_longe[i] && (e->state == ENEMY_CHASE || e->state == ENEMY_ATTACK)) return true; /* (P28: o longe não conta) */
    }
    return false;
}
