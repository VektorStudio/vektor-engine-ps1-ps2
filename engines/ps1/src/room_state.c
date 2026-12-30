/*
 * O ESTADO DAS SALAS QUE O SCRIPT MUDA (ver room_state.h). Tudo estático: uma tabela pequena de salas mudadas (as
 * escondidas por bit, o giro de cada entidade e as luzes apagadas) e a lista dos giros que ainda andam.
 */
#include "room_state.h"
#include "room_render.h"
#include "scene_manager.h"
#include "assets.h"
#include "collision.h"
#include <stdio.h>
#include <string.h>

typedef struct {
    uint32_t id;                         /* 0 = vaga livre */
    uint32_t hidden;                     /* bit i = a entidade i escondida */
    uint8_t lights_off;                  /* bit i = a luz pontual i apagada */
    int16_t angle[ROOM_MAX_ENTITIES];    /* 4096 = uma volta */
} RoomChange;

typedef struct {
    int16_t slot, entity;
    /* frames == 0: a vaga está livre (a memória zerada do começo já vale como "nenhum giro") */
    int32_t start, total;                /* o ângulo de partida e quanto gira (4096 = uma volta) */
    uint32_t frames, done;               /* em quantos quadros e quantos já foram */
} Spin;

static RoomChange s_rooms[ROOM_STATE_ROOMS];
static Spin s_spins[ROOM_STATE_SPINS];

void RoomState_Reset(void) {
    memset(s_rooms, 0, sizeof(s_rooms));
    memset(s_spins, 0, sizeof(s_spins));
}

const RoomDefinition *RoomState_Room(uint32_t room_id) {
    if (room_id == 0) return SceneManager_GetActiveRoom();
    for (uint32_t i = 0; i < g_WorldRoomCount; i++) {
        if (g_WorldRooms[i].id == room_id) return &g_WorldRooms[i];
    }
    return NULL;
}

int RoomState_FindEntity(const RoomDefinition *room, uint32_t name_hash) {
    if (!room || !room->entities) return -1;
    for (uint32_t i = 0; i < room->entity_count && i < ROOM_MAX_ENTITIES; i++) {
        if (room->entities[i].name_hash == name_hash) return (int)i;
    }
    return -1;
}

/* a vaga da sala (criar = 1: pega uma livre se não houver) */
static RoomChange *find(uint32_t room_id, int create) {
    if (room_id == 0) return NULL;
    RoomChange *free_slot = NULL;
    for (int i = 0; i < ROOM_STATE_ROOMS; i++) {
        if (s_rooms[i].id == room_id) return &s_rooms[i];
        if (!s_rooms[i].id && !free_slot) free_slot = &s_rooms[i];
    }
    if (!create) return NULL;
    if (!free_slot) {
        printf("PS1ENGINE:ROOMSTATE aviso: mais de %d salas mudadas pelo script; a sala %u fica como estava\n", ROOM_STATE_ROOMS, (unsigned)room_id);
        return NULL;
    }
    memset(free_slot, 0, sizeof(*free_slot));
    free_slot->id = room_id;
    return free_slot;
}

void RoomState_SetHidden(uint32_t room_id, uint32_t entity, int hidden) {
    if (entity >= ROOM_MAX_ENTITIES) return;
    RoomChange *r = find(room_id, hidden);
    if (!r) return;
    if (hidden) r->hidden |= 1u << entity;
    else r->hidden &= ~(1u << entity);
}

int RoomState_Hidden(uint32_t room_id, uint32_t entity) {
    const RoomChange *r = entity < ROOM_MAX_ENTITIES ? find(room_id, 0) : NULL;
    return r && (r->hidden & (1u << entity)) != 0;
}

void RoomState_Spin(uint32_t room_id, uint32_t entity, int32_t degrees, uint32_t frames) {
    if (entity >= ROOM_MAX_ENTITIES || degrees == 0) return;
    RoomChange *r = find(room_id, 1);
    if (!r) return;
    int16_t slot = (int16_t)(r - s_rooms);
    Spin *sp = NULL;
    for (int i = 0; i < ROOM_STATE_SPINS && !sp; i++) {
        if (s_spins[i].frames && s_spins[i].slot == slot && s_spins[i].entity == (int16_t)entity) sp = &s_spins[i]; /* o giro novo troca o que andava */
    }
    for (int i = 0; i < ROOM_STATE_SPINS && !sp; i++) {
        if (!s_spins[i].frames) sp = &s_spins[i];
    }
    int32_t total = degrees * 4096 / 360; /* até 3600 graus = 40960: cabe folgado */
    if (!sp) {
        r->angle[entity] = (int16_t)(((r->angle[entity] + total) % 4096 + 4096) % 4096); /* sem vaga: gira de uma vez */
        return;
    }
    sp->slot = slot;
    sp->entity = (int16_t)entity;
    sp->start = r->angle[entity];
    sp->total = total;
    sp->frames = frames == 0 ? 1 : frames;
    sp->done = 0;
}

int32_t RoomState_Angle(uint32_t room_id, uint32_t entity) {
    const RoomChange *r = entity < ROOM_MAX_ENTITIES ? find(room_id, 0) : NULL;
    return r ? r->angle[entity] : 0;
}

void RoomState_SetLight(uint32_t room_id, uint32_t index, int on) {
    if (index >= ROOM_MAX_POINT_LIGHTS) return;
    RoomChange *r = find(room_id, !on);
    if (!r) return;
    uint8_t before = r->lights_off;
    if (on) r->lights_off &= (uint8_t)~(1u << index);
    else r->lights_off |= (uint8_t)(1u << index);
    const RoomDefinition *active = RoomRender_ActiveRoom();
    if (r->lights_off != before && active && active->id == room_id) RoomRender_Relight();
}

uint8_t RoomState_LightsOff(uint32_t room_id) {
    const RoomChange *r = find(room_id, 0);
    return r ? r->lights_off : 0;
}

void RoomState_Update(uint32_t vblanks) {
    for (int i = 0; i < ROOM_STATE_SPINS; i++) {
        Spin *sp = &s_spins[i];
        if (!sp->frames) continue;
        sp->done += vblanks;
        if (sp->done > sp->frames) sp->done = sp->frames;
        /* do ponto de partida até o alvo, na fração dos quadros que já foram: o último quadro chega no ângulo exato */
        int32_t a = sp->start + sp->total * (int32_t)sp->done / (int32_t)sp->frames;
        s_rooms[sp->slot].angle[sp->entity] = (int16_t)((a % 4096 + 4096) % 4096);
        if (sp->done >= sp->frames) sp->frames = 0;
    }
}

uint32_t RoomState_Spinning(void) {
    uint32_t n = 0;
    for (int i = 0; i < ROOM_STATE_SPINS; i++) n += s_spins[i].frames ? 1u : 0u;
    return n;
}

/* CP1: os parâmetros (room_state.h). Os valores ficam copiados do bloco: a tabela global e a de cada sala */
static uint32_t s_pn, s_ps;
static uint16_t s_pid[PARAM_MAX], s_psala[PARAM_SALAS_MAX];
static int32_t s_pglobal[PARAM_MAX], s_pval[PARAM_SALAS_MAX][PARAM_MAX];
static const int32_t *s_patual = s_pglobal;

/* CP3: a física da tabela escolhida nas variáveis do collision.h (os ids do ParametrosDoJogo.Ps1), uma vez por troca */
static void param_aplicar(void) {
    g_FisGravidade = Param_Valor(1, GRAVITY_PADRAO);
    g_FisQuedaMax = Param_Valor(2, FALL_MAX_PADRAO);
    g_FisDegrau = Param_Valor(3, STEP_UP_PADRAO);
    g_FisSubida = Param_Valor(4, STEP_RISE_PADRAO);
    g_FisPulo = Param_Valor(5, JUMP_SPEED_PADRAO);
    g_FisPermitirPulo = Param_Valor(7, 1);
    g_FisImpedirQuedaBorda = Param_Valor(8, 0);
    g_FisAlturaDanoQueda = Param_Valor(9, 0);
}

static uint32_t rd16le(const uint8_t *p) { return (uint32_t)p[0] | ((uint32_t)p[1] << 8); }
static int32_t rd32le(const uint8_t *p) { return (int32_t)((uint32_t)p[0] | ((uint32_t)p[1] << 8) | ((uint32_t)p[2] << 16) | ((uint32_t)p[3] << 24)); }

int Param_Bloco(const uint8_t *b, uint32_t n) {
    s_pn = s_ps = 0;
    s_patual = s_pglobal;
    param_aplicar(); /* até o bloco valer: os padrões */
    if (!b || n < 12 || memcmp(b, "PRM1", 4) != 0 || rd16le(b + 4) != 1 || rd16le(b + 10) != 0) return 0; /* 0 = inteiros (PS1) */
    uint32_t np = rd16le(b + 6), ns = rd16le(b + 8);
    if (np > PARAM_MAX || ns > PARAM_SALAS_MAX || n < 12u + np * 2u + (ns + 1u) * np * 4u + ns * 16u) {
        printf("PS1ENGINE:PARAM bloco recusado (%u parametros, %u salas, %u bytes; o maximo e %d e %d)\n", (unsigned)np, (unsigned)ns,
               (unsigned)n, PARAM_MAX, PARAM_SALAS_MAX);
        return 0;
    }
    const uint8_t *p = b + 12;
    for (uint32_t i = 0; i < np; i++, p += 2) s_pid[i] = (uint16_t)rd16le(p);
    for (uint32_t i = 0; i < np; i++, p += 4) s_pglobal[i] = rd32le(p);
    for (uint32_t s = 0; s < ns; s++)
        for (uint32_t i = 0; i < np; i++, p += 4) s_pval[s][i] = rd32le(p);
    for (uint32_t s = 0; s < ns; s++, p += 16) { /* o nome da sala é o id dela em decimal */
        uint32_t id = 0;
        for (int k = 0; k < 16 && p[k] >= '0' && p[k] <= '9'; k++) id = id * 10u + (uint32_t)(p[k] - '0');
        s_psala[s] = (uint16_t)id;
    }
    s_pn = np;
    s_ps = ns;
    param_aplicar();
    return 1;
}

void Param_Carregar(void) {
    int cap = 0;
    uint8_t *buf = (uint8_t *)Assets_FileBuffer(&cap);
    int n = Assets_ReadCdFile("\\PARAM.BIN;1", buf, cap);
    if (n > 0 && n <= cap && Param_Bloco(buf, (uint32_t)n))
        printf("PS1ENGINE:PARAM %u parametros, %u salas do PARAM.BIN\n", (unsigned)s_pn, (unsigned)s_ps);
    else
        Param_Bloco(NULL, 0); /* sem o arquivo: os padrões do código */
}

void Param_Sala(uint32_t room_id) {
    s_patual = s_pglobal;
    for (uint32_t s = 0; s < s_ps; s++)
        if (s_psala[s] == room_id) {
            s_patual = s_pval[s];
            break;
        }
    param_aplicar();
}

int32_t Param_Valor(uint16_t id, int32_t padrao) {
    for (uint32_t i = 0; i < s_pn; i++)
        if (s_pid[i] == id) return s_patual[i];
    return padrao;
}

void Param_Contagem(uint32_t *parametros, uint32_t *salas) {
    if (parametros) *parametros = s_pn;
    if (salas) *salas = s_ps;
}
