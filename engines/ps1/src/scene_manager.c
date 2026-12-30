/**
 * ==============================================================================
 * PS1 ENGINE - SCENE MANAGER & TRANSITION SUBSYSTEM (CAPÍTULOS 1 & 3)
 * ==============================================================================
 * Implementação do gestor de memória por arenas duplas e máquina de transições.
 * Hardware Target: Sony PlayStation 1 (MIPS R3000A / PSn00bSDK).
 * Restrições de Silício:
 * - Espaço de usuário (> 0x80010000, protegido contra Kernel < 64 KB).
 * - Zero Malloc / Zero Free / Zero Fragmentação via instant stack rewind.
 * - Zero Float / Double (Paridade total com o coprocessador GTE).
 * ==============================================================================
 */

#include "scene_manager.h"
#include "tim_check.h"
#include "spu_audio.h"
#include "cd_audio.h"
#include "cd_stream.h"
#include "atmosphere.h"
#include "music.h"
#include "screen_config.h"
#include <string.h>
#include <stdio.h>

#ifdef __mips__
#include <psxgpu.h>
#else
typedef struct {
    int16_t x, y, w, h;
} RECT;
typedef struct {
    uint32_t tag;
    uint8_t  r0, g0, b0, code;
    int16_t  x0, y0;
    int16_t  x1, y1;
    int16_t  x2, y2;
    int16_t  x3, y3;
} POLY_F4;
#define SetPolyF4(p)       ((p)->code = 0x28)
#define SetSemiTrans(p, v) ((p)->code |= ((v) ? 0x02 : 0x00))
#define AddPrim(ot, p)     do { (p)->tag = *(ot); *(ot) = (uint32_t)(uintptr_t)(p) & 0xFFFFFF; } while(0)
static int LoadImage(const RECT *r, const uint32_t *p) { (void)r; (void)p; return 1; }
static int StoreImage(const RECT *r, uint32_t *p) { (void)r; (void)p; return 1; }
static void DrawSync(int mode) { (void)mode; }
#endif

/* Buffers de memória estáticos contíguos na BSS do usuário (alinhados a 4 bytes) */
static uint8_t s_ArenaBufferA[SCENE_ARENA_SIZE] ALIGN4;
static uint8_t s_ArenaBufferB[SCENE_ARENA_SIZE] ALIGN4;

/* Estado global do gerenciador de cenários e transições */
static SceneManager s_SceneManager;

void SceneManager_Init(void) {
    s_SceneManager.arenas[ARENA_A].base_ptr = s_ArenaBufferA;
    s_SceneManager.arenas[ARENA_A].capacity = SCENE_ARENA_SIZE;
    s_SceneManager.arenas[ARENA_A].offset = 0;
    s_SceneManager.arenas[ARENA_A].current_room_id = 0;

    s_SceneManager.arenas[ARENA_B].base_ptr = s_ArenaBufferB;
    s_SceneManager.arenas[ARENA_B].capacity = SCENE_ARENA_SIZE;
    s_SceneManager.arenas[ARENA_B].offset = 0;
    s_SceneManager.arenas[ARENA_B].current_room_id = 0;

    s_SceneManager.active_arena_idx = ARENA_A;
    s_SceneManager.staging_arena_idx = ARENA_B;
    s_SceneManager.active_room = NULL;
    s_SceneManager.staging_room = NULL;
    s_SceneManager.trans_state = TRANSITION_STATE_IDLE;
    s_SceneManager.pending_portal = NULL;
    s_SceneManager.fade_alpha = 0;
    s_SceneManager.door_angle_q12 = 0;
    s_SceneManager.input_locked = false;
}

uint8_t *SceneManager_ArenaBuffer(int idx) {
    return idx == ARENA_B ? s_ArenaBufferB : s_ArenaBufferA;
}

void* SceneArena_Alloc(SceneArena *arena, size_t size) {
    if (!arena || size == 0) return NULL;

    size_t aligned_size = (size + 3) & ~((size_t)3);
    if (arena->offset + aligned_size > arena->capacity) {
        return NULL;
    }

    void *ptr = (void*)(arena->base_ptr + arena->offset);
    arena->offset += aligned_size;
    return ptr;
}

void SceneArena_Reset(SceneArena *arena) {
    if (!arena) return;
    arena->offset = 0;
    arena->current_room_id = 0;
}

void SceneManager_SwapArenas(void) {
    int old_active = s_SceneManager.active_arena_idx;
    s_SceneManager.active_arena_idx = s_SceneManager.staging_arena_idx;
    s_SceneManager.staging_arena_idx = old_active;

    s_SceneManager.active_room = s_SceneManager.staging_room;
    s_SceneManager.staging_room = NULL;

    SceneArena_Reset(&s_SceneManager.arenas[s_SceneManager.staging_arena_idx]);
}

/*
 * Item 59a: passar pela porta sem tela de carregamento. A sala de destino já está na arena de reserva (lida quando a
 * sala de cá entrou): ela vira a ativa, sem ler o CD e sem escurecer, e a de cá fica na reserva (os dados continuam lá,
 * para a porta de volta). A música e a neblina mudam como numa troca normal.
 */
static void SceneAudio_OnRoomSwap(const RoomDefinition *new_room, const RoomDefinition *old_room); /* mais abaixo */
bool SceneManager_SeamlessEnter(const PortalDefinition *portal) {
    if (!portal || s_SceneManager.trans_state != TRANSITION_STATE_IDLE) return false;
    const RoomDefinition *target = WorldRooms_GetRoom(portal->target_room_id);
    if (!target) return false;
    const RoomDefinition *from = s_SceneManager.active_room;
    s_SceneManager.staging_room = target;
    s_SceneManager.arenas[s_SceneManager.staging_arena_idx].current_room_id = target->id;
    SceneAudio_OnRoomSwap(target, from);
    int old_active = s_SceneManager.active_arena_idx;
    s_SceneManager.active_arena_idx = s_SceneManager.staging_arena_idx;
    s_SceneManager.staging_arena_idx = old_active;
    s_SceneManager.active_room = target;
    s_SceneManager.staging_room = NULL;
    s_SceneManager.arenas[s_SceneManager.staging_arena_idx].current_room_id = from ? from->id : 0;
    Atmosphere_ApplyWithFogColor((AtmospherePreset)target->atmosphere, target->fog_near, target->fog_far, target->fog_color);
    return true;
}

bool SceneManager_PrepareRoom(uint32_t target_room_id) {
    const RoomDefinition *room = WorldRooms_GetRoom(target_room_id);
    if (!room) return false;

    SceneArena *staging = &s_SceneManager.arenas[s_SceneManager.staging_arena_idx];
    SceneArena_Reset(staging);
    staging->current_room_id = target_room_id;
    s_SceneManager.staging_room = room;
    return true;
}

bool SceneManager_CheckPortalTrigger(const SVECTOR *player_pos, const PortalDefinition **out_portal) {
    if (!player_pos || !s_SceneManager.active_room || !out_portal) return false;
    const RoomDefinition *room = s_SceneManager.active_room;

    for (uint32_t i = 0; i < room->portal_count; ++i) {
        const PortalDefinition *p = &room->portals[i];
        const RoomAABB *box = &p->trigger_box;

        if (player_pos->vx >= box->min.vx && player_pos->vx <= box->max.vx &&
            player_pos->vy >= box->min.vy && player_pos->vy <= box->max.vy &&
            player_pos->vz >= box->min.vz && player_pos->vz <= box->max.vz) {
            *out_portal = p;
            return true;
        }
    }
    return false;
}

static void SceneAudio_OnPortalTrigger(const PortalDefinition *portal, const RoomDefinition *target_room, const RoomDefinition *cur_room) {
    if (portal && portal->transition_type == ROOM_TRANSITION_DOOR_ANIM) {
        SPU_PlaySound(SOUND_ID_DOOR_OPEN, SPU_MAX_VOLUME, SPU_MAX_VOLUME, SPU_DEFAULT_PITCH);
    }
    (void)target_room;
    (void)cur_room;
    /* H2 (27/10): a sala nova começa a ser lida agora, na porta: a música do CD para aqui (sem o fade, cujo fim mandava o
     * leitor parar no meio da leitura) e volta na sala nova (Music_PlayRoom na troca, ou retomada pelo Music_Tick) */
    CDAudio_CutForRead();
}

static void SceneAudio_OnRoomSwap(const RoomDefinition *target_room, const RoomDefinition *cur_room) {
    SPU_ResetRoomMemory();
    if (target_room) {
        SPU_SetReverb((SpuReverbType)target_room->reverb_mode, 0x3FFF);
        Atmosphere_ApplyWithFogColor((AtmospherePreset)target_room->atmosphere, target_room->fog_near, target_room->fog_far, target_room->fog_color);
        if (target_room->ambient_sfx_id > 0) {
            SPU_AllocRoomMemory(4096);
        }
        /* a música da sala nova (music.json); a perseguição volta a valer só se um inimigo daqui perseguir */
        Music_ResetChase();
        if (cur_room) Music_PlayRoom(target_room); /* outra faixa: fade cruzado; a mesma: só o volume da sala */
    }
}

static uint32_t s_read_start, s_read_vb; /* item 58, 0: quando a leitura da sala nova começou e quanto levou */
static bool s_read_early; /* H2: a leitura começou na porta (o escurecer não começa outra) */
static uint32_t s_read_tries; /* leituras da sala nova nesta troca (uma que deu erro é feita de novo, até 3) */
static bool s_no_tmd_stream; /* sala 100% pré-renderizada sem TMD: não dispara leitura de TMD no CD */

static void SceneStream_StartStagingRoom(const RoomDefinition *staging_room) {
    s_read_start = (uint32_t)VSync(-1);
    s_read_vb = 0;
    s_no_tmd_stream = !(staging_room && staging_room->tmd_asset_name && staging_room->tmd_asset_name[0]);
    if (!s_no_tmd_stream) {
        SceneArena *staging = SceneManager_GetStagingArena();
        CdStream_StartRead(staging_room->tmd_asset_name, staging->base_ptr, staging->capacity);
    }
}

/* o ponto de chegada de um carregamento sem porta (o menu): posto no jogador quando a sala nova entra, como o da porta;
 * antes de a sala entrar, a física do jogador ainda roda com as caixas da sala antiga */
static SVECTOR s_load_spawn;
static bool s_has_spawn;

bool SceneManager_TriggerPortal(const PortalDefinition *portal) {
    if (!portal || s_SceneManager.trans_state != TRANSITION_STATE_IDLE) return false;
    if (!SceneManager_PrepareRoom(portal->target_room_id)) return false;

    s_SceneManager.pending_portal = portal;
    s_SceneManager.input_locked = true;
    s_has_spawn = false;

    SceneAudio_OnPortalTrigger(portal, s_SceneManager.staging_room, s_SceneManager.active_room);
    /* H2 (27/10): a leitura da sala nova começa aqui, durante a porta e o escurecer (antes, só com a tela escura: o
     * leitor ficava parado 67 vblanks). Em 22/10 isto falhou porque o fim do fade da música mandava parar o leitor no
     * meio da leitura; agora a música para sem comando (CDAudio_CutForRead) e o Music_Tick não a retoma durante a troca */
    s_read_tries = 1;
    SceneStream_StartStagingRoom(s_SceneManager.staging_room);
    s_read_early = true;

    if (portal->transition_type == ROOM_TRANSITION_DOOR_ANIM) {
        s_SceneManager.trans_state = TRANSITION_STATE_DOOR_ANIM;
        s_SceneManager.door_angle_q12 = 0;
    } else {
        s_SceneManager.trans_state = TRANSITION_STATE_FADE_OUT;
        s_SceneManager.fade_alpha = 0;
    }
    return true;
}

/* C (22/10): as fases contam vblanks (o relógio do console, 60 por segundo), não quadros de jogo: num jogo de 30 quadros
 * por segundo a porta e o escurecer duravam o dobro */
static uint32_t s_vb = 1;

static void HandleDoorAnimState(void) {
    s_SceneManager.door_angle_q12 += (int16_t)(32 * s_vb);
    if (s_SceneManager.door_angle_q12 >= 1024) {
        s_SceneManager.door_angle_q12 = 1024;
        s_SceneManager.trans_state = TRANSITION_STATE_FADE_OUT;
    }
}

static uint32_t s_loading_min, s_loading_frames;
static bool s_swapped; /* a sala nova já entrou (na tela de carregamento) */

void SceneManager_SetLoadingMinFrames(uint32_t min_frames) { s_loading_min = min_frames; }
uint32_t SceneManager_LoadingFrames(void) { return s_loading_frames; }
uint32_t SceneManager_ReadVblanks(void) { return s_read_vb; }
uint32_t SceneManager_ReadTries(void) { return s_read_tries; }

static int16_t FadeStepForPending(uint32_t vb) {
    int16_t base = (s_SceneManager.pending_portal &&
                    s_SceneManager.pending_portal->transition_type == ROOM_TRANSITION_CORTE_PRERENDER) ? 32 : 16;
    return (int16_t)(base * (int32_t)vb);
}

static void HandleFadeOutState(void) {
    s_SceneManager.fade_alpha += FadeStepForPending(s_vb);
    if (s_SceneManager.fade_alpha >= 255) {
        s_SceneManager.fade_alpha = 255;
        /* a tela de carregamento: enquanto o CD lê e a sala nova é preparada, e no mínimo s_loading_min vblanks */
        s_loading_frames = 0;
        s_swapped = false;
        if (!s_read_early) { /* sem porta (o menu): a leitura começa agora */
            s_read_tries = 1;
            SceneStream_StartStagingRoom(s_SceneManager.staging_room);
        }
        s_read_early = false;
        s_SceneManager.trans_state = TRANSITION_STATE_STREAMING;
    }
}

static void HandleFadeInState(void) {
    s_SceneManager.fade_alpha -= FadeStepForPending(s_vb);
    if (s_SceneManager.fade_alpha <= 0) {
        s_SceneManager.fade_alpha = 0;
        s_SceneManager.input_locked = false;
        s_SceneManager.pending_portal = NULL;
        s_SceneManager.trans_state = TRANSITION_STATE_IDLE;
    }
}

static void HandleSwapAndSpawnState(SVECTOR *player_pos) {
    SceneAudio_OnRoomSwap(s_SceneManager.staging_room, s_SceneManager.active_room);
    SceneManager_SwapArenas();
    if (player_pos && s_SceneManager.pending_portal) {
        *player_pos = s_SceneManager.pending_portal->spawn_point;
    } else if (player_pos && s_has_spawn) {
        *player_pos = s_load_spawn;
    }
    s_has_spawn = false;
}

/*
 * D (22/10): o jogo começando pelo menu ("Novo jogo", "Continuar") passa pela mesma tela de carregamento das portas: a
 * tela já escura, a sala lida do CD sem parar o jogo, preparada e clareada. O lugar do jogador quem põe é o menu.
 */
bool SceneManager_StartLoad(uint32_t room_id, const SVECTOR *spawn) {
    if (s_SceneManager.trans_state != TRANSITION_STATE_IDLE) return false;
    if (!SceneManager_PrepareRoom(room_id)) return false;
    s_SceneManager.pending_portal = NULL;
    s_has_spawn = spawn != NULL;
    if (spawn) s_load_spawn = *spawn;
    s_SceneManager.input_locked = true;
    SceneAudio_OnPortalTrigger(NULL, s_SceneManager.staging_room, s_SceneManager.active_room);
    SceneStream_StartStagingRoom(s_SceneManager.staging_room);
    s_SceneManager.fade_alpha = 255;
    s_loading_frames = 0;
    s_swapped = false;
    s_read_tries = 1;
    s_SceneManager.trans_state = TRANSITION_STATE_STREAMING;
    return true;
}

/* o jogo começando numa sala que já está pronta (a do menu): só clareia a tela a partir do preto, sem ler o CD */
void SceneManager_StartFadeIn(void) {
    if (s_SceneManager.trans_state != TRANSITION_STATE_IDLE) return;
    s_SceneManager.pending_portal = NULL;
    s_SceneManager.input_locked = true;
    s_SceneManager.fade_alpha = 255;
    s_SceneManager.trans_state = TRANSITION_STATE_FADE_IN;
}

TransitionState SceneManager_UpdateTransition(SVECTOR *player_pos, uint32_t vblanks) {
    s_vb = vblanks < 1u ? 1u : (vblanks > 8u ? 8u : vblanks); /* um quadro muito longo não pula a fase inteira */
    if (CdStream_IsBusy()) {
        CdStream_Update();
    }
    switch (s_SceneManager.trans_state) {
        case TRANSITION_STATE_DOOR_ANIM:
            HandleDoorAnimState();
            break;

        case TRANSITION_STATE_FADE_OUT:
            HandleFadeOutState();
            break;

        case TRANSITION_STATE_STREAMING:
            s_loading_frames += s_vb;
            if (!s_swapped) {
                /*
                 * A (22/10): a sala lida entra já, ainda na tela de carregamento, e quem chama prepara tudo dela neste
                 * quadro (o SWAP_AND_SPAWN devolvido): antes isso acontecia no 1º quadro do clarear, com a imagem
                 * voltando, e o tempo mínimo da tela de carregamento corria só depois da leitura
                 */
                if (s_no_tmd_stream) {
                    s_read_vb = 0;
                    HandleSwapAndSpawnState(player_pos);
                    s_swapped = true;
                    return TRANSITION_STATE_SWAP_AND_SPAWN;
                } else if (!CdStream_IsBusy() && CdStream_GetState() == CD_STREAM_ERROR && s_read_tries < 3u) {
                    s_read_tries++;
                    SceneStream_StartStagingRoom(s_SceneManager.staging_room); /* a leitura falhou: de novo */
                } else if (!CdStream_IsBusy()) {
                    s_read_vb = (uint32_t)VSync(-1) - s_read_start;
                    HandleSwapAndSpawnState(player_pos);
                    s_swapped = true;
                    return TRANSITION_STATE_SWAP_AND_SPAWN;
                }
            } else if (s_loading_frames >= s_loading_min) {
                s_SceneManager.trans_state = TRANSITION_STATE_FADE_IN;
            }
            break;

        case TRANSITION_STATE_SWAP_AND_SPAWN:
            HandleSwapAndSpawnState(player_pos);
            break;

        case TRANSITION_STATE_FADE_IN:
            HandleFadeInState();
            break;

        default:
            break;
    }
    return s_SceneManager.trans_state;
}

/*
 * B (22/10): o escurecer de verdade. Antes era um quadrado preto meio transparente (modo 0, metade da tela + metade do
 * preto) com a mesma cor em todos os quadros: o valor do fade não mudava nada. Agora é o jeito do PS1: subtrair (modo
 * 2, B − F) um cinza do tamanho do fade, de 0 (nada) a 255 (preto). O modo vem do DR_TPAGE desenhado antes (na OT
 * invertida, o que é posto depois no mesmo índice é desenhado primeiro), como no fade das cenas.
 */
void SceneManager_RenderTransition(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset) {
    if (s_SceneManager.fade_alpha <= 0 || !ot || !prim_pool || !prim_offset) return;
    uint8_t level = (uint8_t)(s_SceneManager.fade_alpha > 255 ? 255 : s_SceneManager.fade_alpha);

    POLY_F4 *poly = (POLY_F4*)&prim_pool[*prim_offset];
    SetPolyF4(poly);
    SetSemiTrans(poly, 1);

    poly->x0 = 0;   poly->y0 = 0;
    poly->x1 = SCREEN_W; poly->y1 = 0;
    poly->x2 = 0;   poly->y2 = SCREEN_H;
    poly->x3 = SCREEN_W; poly->y3 = SCREEN_H;

    poly->r0 = level; poly->g0 = level; poly->b0 = level;

    AddPrim(ot, poly);
    *prim_offset += sizeof(POLY_F4);

    DR_TPAGE *tp = (DR_TPAGE *)&prim_pool[*prim_offset];
    setDrawTPage(tp, 0, 1, getTPage(0, 2, 0, 0));
    AddPrim(ot, tp);
    *prim_offset += sizeof(DR_TPAGE);
}

SceneArena* SceneManager_GetActiveArena(void) {
    return &s_SceneManager.arenas[s_SceneManager.active_arena_idx];
}

SceneArena* SceneManager_GetStagingArena(void) {
    return &s_SceneManager.arenas[s_SceneManager.staging_arena_idx];
}

const RoomDefinition* SceneManager_GetActiveRoom(void) {
    return s_SceneManager.active_room;
}

const RoomDefinition* SceneManager_GetStagingRoom(void) {
    return s_SceneManager.staging_room;
}

const PortalDefinition* SceneManager_PendingPortal(void) {
    return s_SceneManager.pending_portal;
}

bool SceneManager_IsInputLocked(void) {
    return s_SceneManager.input_locked;
}

int16_t SceneManager_GetFadeAlpha(void) {
    return s_SceneManager.fade_alpha;
}

int16_t SceneManager_GetDoorAngle(void) {
    return s_SceneManager.door_angle_q12;
}

TransitionState SceneManager_GetTransitionState(void) {
    return s_SceneManager.trans_state;
}

bool SceneManager_IsVramAreaSafe(int16_t x, int16_t y, int16_t w, int16_t h) {
    if (x < 0 || y < 0 || w <= 0 || h <= 0) return false;
    if ((x + w) > 1024 || (y + h) > 512) return false;
    if (x < SCREEN_W_MAX && y < 480) { /* os framebuffers (a maior largura que o jogo pode usar) */
        return false;
    }
    return true;
}

bool SceneManager_SafeLoadImage(int16_t x, int16_t y, int16_t w, int16_t h, const uint32_t *data) {
    if (!data || !SceneManager_IsVramAreaSafe(x, y, w, h)) {
        return false;
    }
    RECT rect;
    rect.x = x;
    rect.y = y;
    rect.w = w;
    rect.h = h;
    LoadImage(&rect, data);
    DrawSync(0);
    return true;
}

bool SceneManager_SafeStoreImage(int16_t x, int16_t y, int16_t w, int16_t h, uint32_t *dest) {
    if (!dest || x < 0 || y < 0 || w <= 0 || h <= 0) return false;
    if ((x + w) > 1024 || (y + h) > 512) return false;
    RECT rect;
    rect.x = x;
    rect.y = y;
    rect.w = w;
    rect.h = h;
    StoreImage(&rect, dest);
    DrawSync(0);
    return true;
}

bool SceneManager_UploadRoomTexture(const uint8_t *tim_data, size_t size) {
    /* AU3 (16/11/2026, PS1-A03-ERR-005): pela conferência única (tim_check.h): os dois blocos dentro do que foi lido,
     * o tamanho múltiplo de 4 (antes um tamanho de paleta torto levava a leitura de 32 bits a um endereço torto) e a
     * paleta que falha também recusa a textura (antes o resultado da paleta era ignorado) */
    TimInfo ti;
    if (!tim_data || !Tim_Check(tim_data, (uint32_t)size, &ti)) return false;
    if (ti.has_clut && !SceneManager_SafeLoadImage(ti.clut_x, ti.clut_y, ti.clut_w, ti.clut_h, ti.clut)) return false;
    return SceneManager_SafeLoadImage(ti.pix_x, ti.pix_y, ti.pix_w, ti.pix_h, ti.pix);
}

