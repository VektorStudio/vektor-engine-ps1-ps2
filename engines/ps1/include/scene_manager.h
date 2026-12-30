/**
 * ==============================================================================
 * PS1 ENGINE - SCENE MANAGER & TRANSITION SUBSYSTEM (CAPÍTULOS 1 & 3)
 * ==============================================================================
 * Gerenciador de memória linear estático para streaming e transição de cenários.
 * Hardware Target: Sony PlayStation 1 (MIPS R3000A / PSn00bSDK).
 * Restrições de Silício:
 * - Teto de 2 MB de RAM (0x80000000 a 0x801FFFFF).
 * - Proteção estrita dos 64 KB do Kernel (0x80000000 a 0x8000FFFF).
 * - Espaço de usuário iniciando em 0x80010000.
 * - Zero Malloc / Zero Free no loop principal de gameplay.
 * - Zero Float / Double (Aritmética fixa e coordenadas SVECTOR Q12).
 * ==============================================================================
 */

#ifndef SCENE_MANAGER_H
#define SCENE_MANAGER_H

#include <stdint.h>
#include <stddef.h>
#include <stdbool.h>
#include "ps1_opt.h"
#include "math_fix.h"
#include "world_rooms.h"
#include "spu_audio.h"
#include "cd_audio.h"

#define SCENE_ARENA_SIZE   (256 * 1024) /* 256 KB por arena (512 KB total para Arenas A e B) */

#define ARENA_A            0
#define ARENA_B            1

/**
 * Estrutura de Arena de Memória Linear (Stack Allocator)
 */
typedef struct {
    uint8_t *base_ptr;          /* Endereço base da arena (alinhado a 4 bytes) */
    size_t capacity;            /* Capacidade total da arena em bytes (SCENE_ARENA_SIZE) */
    size_t offset;              /* Posição atual de alocação (watermark) */
    uint32_t current_room_id;   /* ID da sala atualmente carregada nesta arena */
} SceneArena;

/**
 * Estados da Máquina de Transição de Salas
 */
typedef enum {
    TRANSITION_STATE_IDLE = 0,         /* Gameplay normal ativo */
    TRANSITION_STATE_FADE_OUT,         /* Escurecendo a tela via fade GPU */
    TRANSITION_STATE_DOOR_ANIM,        /* Rotacionando primitiva de porta 3D */
    TRANSITION_STATE_STREAMING,        /* Carregando setores do CD-ROM via DMA 3 */
    TRANSITION_STATE_SWAP_AND_SPAWN,   /* Alternando arenas e posicionando jogador */
    TRANSITION_STATE_FADE_IN           /* Clareando a tela */
} TransitionState;

/**
 * Gerenciador de Cenários, Arenas Duplas e Máquina de Transição
 */
typedef struct {
    SceneArena arenas[2];                 /* Arenas duplas: ARENA_A e ARENA_B */
    int active_arena_idx;                 /* Índice da arena principal (0 ou 1) */
    int staging_arena_idx;                /* Índice da arena secundária (1 ou 0) */
    const RoomDefinition *active_room;    /* Sala ativa na arena principal */
    const RoomDefinition *staging_room;   /* Sala em preparação na arena secundária */
    TransitionState trans_state;          /* Estado corrente da transição */
    const PortalDefinition *pending_portal;/* Portal que disparou a transição */
    int16_t fade_alpha;                   /* Intensidade do fade preto (0..255) */
    int16_t door_angle_q12;               /* Rotação da porta (0..1024 Q12) */
    bool input_locked;                    /* Bloqueio de entrada do controle */
} SceneManager;

/* Inicialização do subsistema de memória por arenas duplas */
void SceneManager_Init(void);

/* Alocação linear contígua alinhada a 4 bytes dentro de uma arena */
void* SceneArena_Alloc(SceneArena *arena, size_t size);

/* Reset instantâneo da arena (stack rewind) com zero fragmentação */
void SceneArena_Reset(SceneArena *arena);

/* Memória crua de uma arena (ARENA_A/ARENA_B, SCENE_ARENA_SIZE bytes), emprestada ao vídeo (fmv.c): a sala da
 * arena deixa de valer e tem de ser recarregada (RoomRender_Activate) depois. */
uint8_t *SceneManager_ArenaBuffer(int idx);

/* Alterna arenas ativa e secundária, limpando a arena anterior */
void SceneManager_SwapArenas(void);

/* Prepara a arena secundária (staging) com a sala alvo */
bool SceneManager_PrepareRoom(uint32_t target_room_id);

/* Verificação contínua de colisão AABB contra os portais da sala ativa */
bool SceneManager_CheckPortalTrigger(const SVECTOR *player_pos, const PortalDefinition **out_portal);

/* Aciona a transição para um portal específico */
bool SceneManager_TriggerPortal(const PortalDefinition *portal);

/* Atualiza a máquina de estados de transição e animações (chamar por frame) */
/* um quadro da troca; vblanks = os vblanks desde o quadro anterior (as fases contam tempo, não quadros). Devolve
 * TRANSITION_STATE_SWAP_AND_SPAWN no quadro em que a sala nova entrou (ainda na tela de carregamento): quem chama
 * prepara a sala nesse quadro. */
TransitionState SceneManager_UpdateTransition(SVECTOR *player_pos, uint32_t vblanks);

/* começa a carregar a sala pela tela de carregamento, sem porta (o "Novo jogo" e o "Continuar" do menu); spawn (em
 * unidades, como o da porta) vai para o jogador quando a sala nova entra (NULL: não muda). false se já há uma troca em
 * andamento ou a sala não existe */
bool SceneManager_StartLoad(uint32_t room_id, const SVECTOR *spawn);

/* o jogo começando numa sala que já está pronta: só o clarear a partir do preto (sem ler o CD) */
void SceneManager_StartFadeIn(void);

/* Renderiza primitiva de fade (POLY_F4 semi-transparente) na Ordering Table */
void SceneManager_RenderTransition(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset);

/* Acessores de estado */
SceneArena* SceneManager_GetActiveArena(void);
SceneArena* SceneManager_GetStagingArena(void);
const RoomDefinition* SceneManager_GetActiveRoom(void);
const RoomDefinition* SceneManager_GetStagingRoom(void);
const PortalDefinition* SceneManager_PendingPortal(void);
bool SceneManager_IsInputLocked(void);
int16_t SceneManager_GetFadeAlpha(void);
int16_t SceneManager_GetDoorAngle(void);
TransitionState SceneManager_GetTransitionState(void);

/* Tela de carregamento: fica pelo menos min_frames vblanks (60 por segundo) no estado de leitura (não pisca), e
 * quantos vblanks a última troca de sala passou carregando. */
void SceneManager_SetLoadingMinFrames(uint32_t min_frames);
/* Item 59a: entra na sala da porta sem tela de carregamento (já na arena de reserva), sem ler o CD nem escurecer. */
bool SceneManager_SeamlessEnter(const PortalDefinition *portal);
/* Item 58, 0 (23/10): o tempo da leitura da sala nova na última troca (do pedido ao CD terminar, em vblanks) e quantas
 * leituras ela levou (1 = sem erro). */
uint32_t SceneManager_ReadVblanks(void);
uint32_t SceneManager_ReadTries(void);
uint32_t SceneManager_LoadingFrames(void);

/* Alias canônico de transição de salas */
static inline bool World_ChangeRoom(uint32_t room_id) {
    return SceneManager_PrepareRoom(room_id);
}

/* Disparo canônico de voz na SPU */
static inline void SpuPlayVoice(uint16_t sound_id) {
    SPU_PlaySound(sound_id, SPU_MAX_VOLUME, SPU_MAX_VOLUME, SPU_DEFAULT_PITCH);
}

/* ==============================================================================
 * UPLOAD SEGURO PARA A VRAM (GPU) - PROTEÇÃO DE FRAMEBUFFERS
 * ============================================================================== */

/* Valida se uma área retangular na VRAM não colide com os Framebuffers ativos */
bool SceneManager_IsVramAreaSafe(int16_t x, int16_t y, int16_t w, int16_t h);

/* Envio seguro de dados para a VRAM via LoadImage sem corromper buffers */
bool SceneManager_SafeLoadImage(int16_t x, int16_t y, int16_t w, int16_t h, const uint32_t *data);

/* Leitura segura de bloco da VRAM via StoreImage para a RAM */
bool SceneManager_SafeStoreImage(int16_t x, int16_t y, int16_t w, int16_t h, uint32_t *dest);

/* Envio e sobrescrita limpa de textura TIM da sala para as páginas de VRAM */
bool SceneManager_UploadRoomTexture(const uint8_t *tim_data, size_t size);

#endif /* SCENE_MANAGER_H */
