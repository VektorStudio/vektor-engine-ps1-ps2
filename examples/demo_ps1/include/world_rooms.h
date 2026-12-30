/**
 * AUTO-GERADO PELO PS1 ROOM GRAPH COMPILER
 * Hardware Target: Sony PlayStation 1 (MIPS R3000A / PSn00bSDK)
 * Restricoes: Zero Float, Zero Malloc.
 * Unidade do mundo: a da GTE, 1 metro = 1024 (a mesma dos vértices do TMD). Eixos do PS1: Y para baixo.
 */

#ifndef WORLD_ROOMS_H
#define WORLD_ROOMS_H

#include <stdint.h>
#include <stddef.h>
#include <stdbool.h>
#include "ps1_opt.h"
#include "ps1_libgte.h"

/* Unidades por metro (posições, limites e portais das salas, vértices do TMD) */
#define WORLD_UNITS_PER_METER      1024

/* SVECTOR canônico (struct _SVECTOR) vem do psxgte.h: não redefinir aqui. */
#include "psxgte.h"

#define ROOM_TRANSITION_INSTANT          0
#define ROOM_TRANSITION_DOOR_ANIM        1
#define ROOM_TRANSITION_STREAMING        2
#define ROOM_TRANSITION_SEAMLESS         3 /* item 59: sem tela de carregamento (a sala do outro lado pela abertura) */
#define ROOM_TRANSITION_PASSAGEM         4 /* estrada / caminho / passagem automática (fade suave, sem botão) */
#define ROOM_TRANSITION_CORTE_PRERENDER  5 /* troca rápida entre telas pré-renderizadas (fade ágil, sem botão) */

typedef struct RoomAABB {
    SVECTOR min;
    SVECTOR max;
} RoomAABB;

typedef struct PortalDefinition {
    uint32_t target_room_id;
    uint32_t transition_type;
    RoomAABB trigger_box;
    SVECTOR spawn_point;
    uint32_t requires_item;        /* porta trancada: precisa deste item (0 = aberta) */
    const char *locked_text;       /* mensagem quando o jogador chega sem o item */
    /* sem tela de carregamento (item 59): a origem da sala de destino nas coordenadas desta e a abertura (4 cantos) */
    SVECTOR link_offset;
    SVECTOR opening[4];
    uint32_t door_hash;            /* a entidade que gira quando a porta abre (o número do nome; 0 = sem modelo) */
    int32_t door_degrees;          /* quantos graus ela gira */
    int16_t spawn_yaw;             /* direção de chegada em 0..4095 (-1 = mantém a direção atual) */
    int16_t target_cam_zone;       /* zona de câmera fixa ao chegar (-1 = automática pela posição) */
} PortalDefinition;

/* Luz pontual (poste, lâmpada, tocha): posição e alcance em unidades do mundo (1 m = 1024), cor por canal em Q12. */
typedef struct RoomPointLight {
    int16_t  pos[3];
    uint16_t radius;
    uint16_t color[3];
    uint16_t flags;   /* 1 = já está na luz assada da sala (A2): o cenário não soma de novo; os modelos somam */
} RoomPointLight;

#define ROOM_MAX_POINT_LIGHTS 4

/* Luz da sala (Q12): cor = base x (ambiente + cor x cos(normal, dir) + luzes pontuais), por canal; dir aponta PARA a
 * luz. As luzes pontuais só valem para as faces viradas para elas e dentro do alcance (room_render.c). */
typedef struct RoomLight {
    int16_t  dir[3];
    uint16_t ambient[3];
    uint16_t color[3];
    uint16_t point_count;
    RoomPointLight points[ROOM_MAX_POINT_LIGHTS];
} RoomLight;

/* Célula do carregamento por distância: TMD próprio, esfera (mundo), pedaços [chunk_first, +chunk_count) da tabela
 * da sala (prim_offset relativo ao TMD da célula), texturas da sala que usa (bits) e tamanhos para as vagas da arena. */
typedef struct RoomCell {
    const char *tmd_asset;
    SVECTOR  center;
    int32_t  radius;
    uint16_t chunk_first;
    uint16_t chunk_count;
    uint32_t texture_mask;
    uint32_t tmd_bytes;
    uint32_t prim_count;
} RoomCell;

/* Pedaço do cenário: primitivas [prim_offset, +prim_count) do TMD da sala e a esfera que as envolve (mundo). */
typedef struct RoomChunk {
    uint32_t prim_offset;          /* bytes a partir da primeira primitiva */
    uint16_t prim_count;
    uint16_t pad;
    SVECTOR  center;
    int32_t  radius;
} RoomChunk;

typedef struct RoomDefinition {
    uint32_t id;
    const char *name;
    const char *tmd_asset_name;
    const char *tim_asset_name;
    uint32_t aabb_count;
    const RoomAABB *aabbs;
    uint32_t portal_count;
    const PortalDefinition *portals;
    uint32_t estimated_ram_bytes;
    uint32_t ambient_sfx_id;
    uint8_t  cdda_track;
    uint8_t  reverb_mode;
    uint8_t  atmosphere;   /* AtmospherePreset (atmosphere.h): neblina/fundo/FOV da sala */
    uint8_t  pad_audio;
    const MATRIX *camera;          /* vista da câmera da sala (mundo -> câmera, pronta para a GTE) ou NULL */
    uint32_t entity_count;
    const struct RoomEntity *entities;
    uint32_t hazard_count;
    const struct RoomHazard *hazards;
    uint32_t enemy_count;
    const struct RoomEnemy *enemies;
    uint32_t texture_count;        /* texturas da sala (TIM no CD), carregadas na VRAM ao entrar */
    const char *const *textures;
    RoomLight light;               /* luz da sala (direção, ambiente, cor) */
    uint32_t chunk_count;          /* pedaços do cenário para o recorte pela câmera (0 = desenha tudo) */
    const RoomChunk *chunks;
    int32_t  fog_near;             /* neblina da sala em unidades (início e fim); 0 e 0 = a da atmosfera */
    int32_t  fog_far;
    uint32_t cell_count;           /* carregamento por distância: células do cenário (0 = a sala inteira no tmd) */
    const struct RoomCell *cells;
    int32_t  load_radius;          /* só as células a até esta distância do jogador ficam na memória (unidades) */
    uint32_t always_texture_mask;  /* com células: texturas sempre carregadas (as das entidades) */
    uint32_t interaction_count;    /* interações da sala (mensagens e itens) */
    const struct RoomInteraction *interactions;
    uint16_t collider_count;       /* caixas de colisão (collision.c): o jogador e os inimigos não atravessam */
    uint16_t surface_count;        /* áreas de piso com terreno (som dos passos) */
    const struct RoomCollider *colliders;
    const struct RoomSurface *surfaces;
    uint8_t  surface;              /* terreno do resto do piso (SURFACE_*; 0 = passo padrão) */
    uint8_t  pad_surface[3];
    /* neblina em imagem (fog_layer.c): ligada, mistura (ABR), cor; textura na VRAM (x em unidades, y) e paleta; vento por
     * quadro em texels Q12 */
    uint8_t  fogimg_on, fogimg_blend, fogimg_r, fogimg_g, fogimg_b, fogimg_pad[3];
    uint16_t fogimg_tex_x, fogimg_tex_y, fogimg_clut;
    int16_t  fogimg_su, fogimg_sv;
    /* a câmera que segue o jogador (DT-191, camera_follow.c): distância atrás e altura em unidades; 0 = a câmera fixa */
    uint16_t follow_dist, follow_height;
    /* as câmeras com gatilho (item 6, 23/10): com o jogador num retângulo, a sala é vista pela câmera dele; fora de
     * todos, fica a última (estilo Resident Evil). 0 = só a câmera da sala */
    uint16_t cam_zone_count, cam_zone_pad;
    const struct RoomCamZone *cam_zones;
    /* a cor livre da neblina da GTE e do fundo (23/10): 0 = a da atmosfera; 0x01RRGGBB = a cor */
    uint32_t fog_color;
    /* a paleta animada (item 58, 1c): faixas da paleta de texturas da sala que giram no jogo */
    uint16_t pal_cycle_count, pal_cycle_pad;
    const struct RoomPalCycle *pal_cycles;
    /* textura até (item 58, 1a): além desta profundidade (unidades), o triângulo com textura sai liso na cor média da
     * textura (tex_means, pela paleta); 0 = sempre com textura */
    int32_t tex_far;
    uint16_t tex_mean_count, tex_mean_pad;
    const struct RoomTexMean *tex_means;
    /* o reflexo de metal (item 60e): a textura de reflexo (página, paleta e o canto dela na página) para as entidades
     * com reflexo; refl_on = 0: nenhuma */
    uint16_t refl_tpage, refl_clut;
    uint8_t refl_u, refl_v, refl_on, refl_pad;
    /* o clima (item 61a): 0 nenhum, 1 chuva, 2 neve, 3 folhas; quantas partículas (até 96) e o vento em unidades por
     * quadro Q4 (16 = 1 unidade por quadro) */
    uint8_t weather_kind, weather_count;
    int16_t wind_x, wind_z, weather_pad;
    /* a neblina em imagem em camadas (item 61d): quantas camadas a mais (0 a 2) com a mesma textura; de cada uma, a
     * mistura (ABR), a cor e o vento por quadro em texels Q12 */
    uint8_t fogx_count, fogx_blend[2], fogx_pad;
    uint8_t fogx_rgb[2][3];
    int16_t fogx_su[2], fogx_sv[2];
    /* as poças (item 61e): retângulos no chão (y = 0) em unidades, x0 z0 x1 z1 */
    uint8_t puddle_count, puddle_pad[3];
    int16_t puddles[4][4];
    /* a luz dos personagens (A4): a grade da luz assada a 1 m do chão, do canto (probe_x0, probe_z0) a cada probe_step
     * unidades, probe_nx x probe_nz pontos de 4 bytes (R, G, B da luz que chega de todos os lados, 128 = 1,0; e a parte
     * do sol que chega, 0..128); NULL = a sala sem luz assada (os modelos usam a luz da sala, como sempre) */
    const uint8_t *probes;
    int16_t probe_x0, probe_z0;
    uint16_t probe_step;
    uint8_t probe_nx, probe_nz;
    /* os NPCs (Bloco 3, npc.c): os personagens neutros da sala que andam numa caixa, olham o jogador e falam */
    uint16_t npc_count, npc_pad;
    const struct RoomNpc *npcs;
    /* o terreno da sala aberta (10/11/2026): a altura do chão numa grade com o mesmo corte das placas da malha desenhada;
     * o Collision_GroundY tira a altura dos pés do triângulo certo dela. terrain_x (nx + 1) e terrain_z (nz + 1) em
     * unidades, crescentes; terrain_y [ix * (nz + 1) + iz] (negativo = para cima); terrain_diag [ix * nz + iz]: 0 = a placa
     * partida de (x0, z0) a (x1, z1), 1 = de (x1, z0) a (x0, z1). NULL = a sala sem terreno (o chão só pelas caixas) */
    const int16_t *terrain_x, *terrain_z, *terrain_y;
    const uint8_t *terrain_diag;
    uint8_t terrain_nx, terrain_nz, terrain_pad[2];
    /* o céu (N1, 11/11/2026): o degradê do alto (sky_top) passando pelo meio (sky_mid, a 40%; 0 = a média) até o
     * horizonte na cor da neblina, atrás de tudo; e sky_stars estrelas fixas em direções do mundo (a semente sky_seed),
     * piscando até sky_bright. 0x01RRGGBB; sky_top 0 = sem céu. Com chuva ou neve na sala, as estrelas não aparecem */
    uint32_t sky_top, sky_mid;
    uint8_t sky_stars, sky_bright;
    uint16_t sky_seed;
    /* o mar (bloco AQ, 17/11/2026; sea.c): x0, z0, x1, z1 e o nível (y) em unidades, os bits (0x80 ligado, 1 ciano,
     * 2 sem espuma) e a correnteza x, z em unidades por segundo; sea[5] = 0: a sala sem mar */
    int16_t sea[8];
    /* cenário pré-renderizado 320x240 da câmera principal (NULL = sala 3D padrão) */
    const struct RoomPreBg *pre_bg;
    /* céu OoT + ciclo dia/noite (sky_oot.h): bit0=ciclo, bit1=skybox nuvens, bit2=sol/lua, bit3=luz/neblina */
    uint8_t  sky_oot_flags;
    uint8_t  sky_oot_cloud_speed;
    uint16_t sky_oot_start_time;
    uint16_t sky_oot_day_secs;
    uint16_t sky_oot_pad;
    /* tentáculos procedurais vivos (tentaculo.c) */
    uint16_t tentacle_count;
    uint16_t tentacle_pad;
    const struct RoomTentacle *tentacles;
} RoomDefinition;

/* Tentáculo procedural em ponto fixo (tentaculo.c) */
typedef struct RoomTentacle {
    int16_t  bx, by, bz;
    int16_t  tx, ty, tz;
    int16_t  length, amplitude, r_base, r_tip, curl_radius;
    uint16_t blend_q12;
    uint8_t  nodes, mode, semi, freq_q4;
    uint8_t  col_base[3], col_tip[3], pad[2];
} RoomTentacle;

/* Máscara de profundidade para fundo pré-renderizado (cópia de trecho da imagem na OT) */
typedef struct RoomBgMask {
    int16_t x, y;
    uint16_t w, h, otz;
    uint8_t u, v;
    uint16_t tpage, clut;
    uint8_t flags, pad;
    int16_t px[4], py[4];
    uint8_t pu[4], pv[4];
    uint16_t pad2;
} RoomBgMask;

/* Par de TIMs 320x240 + máscaras de uma câmera fixa pré-renderizada */
typedef struct RoomPreBg {
    const char *tim_left, *tim_right;
    uint16_t tpage_left, tpage_right, clut;
    uint8_t is_15bit, mask_count;
    const RoomBgMask *masks;
} RoomPreBg;

/* A cor média de uma textura da sala (item 58, 1a), achada pela paleta (CBA) do triângulo. */
typedef struct RoomTexMean {
    uint16_t clut;
    uint8_t r, g, b, pad;
} RoomTexMean;

/* Uma faixa da paleta que gira: a paleta na VRAM (x, y), a textura (índice em textures, para saber se já carregou), a
 * 1ª cor, quantas (par, até 64) e os quadros de vídeo por passo. */
typedef struct RoomPalCycle {
    uint16_t clut_x, clut_y;
    uint8_t tex, first, count, frames;
} RoomPalCycle;

/* Uma câmera com gatilho: o retângulo no chão (unidades) e a vista dela (mundo -> câmera, pronta para a GTE). */
typedef struct RoomCamZone {
    int16_t x0, z0, x1, z1;
    MATRIX view;
    const struct RoomPreBg *pre_bg;
} RoomCamZone;

/* Caixa de colisão (unidades): no chão de (x0, z0) a (x1, z1), na altura de y0 a y1 (Y para baixo). Bloqueia o jogador e
 * os inimigos; item_id != 0: some quando o jogador pega o item. flags & COLLIDER_PISO: caixa de chão (degrau, rampa,
 * plataforma, andar): y0 = topo; quem tem os pés até um degrau abaixo do topo sobe nela, o resto bate como numa parede. */
#define COLLIDER_PISO 1
typedef struct RoomCollider {
    int16_t x0, z0, x1, z1, y0, y1;
    uint8_t item_id, flags;
} RoomCollider;
/* flags bits 1..7: a entidade da sala de onde a caixa veio + 1 (0 = cenário): some quando o script a esconde (room_state.c) */
#define COLLIDER_ENTITY(b) ((uint32_t)(b)->flags >> 1)

/* Terreno do piso (som dos passos) */
#define SURFACE_PADRAO   0
#define SURFACE_MADEIRA  1
#define SURFACE_PEDRA    2
#define SURFACE_TERRA    3
#define SURFACE_MOLHADO  4
#define SURFACE_GRAMA    5
#define SURFACE_METAL    6
#define SURFACE_CARPETE  7
#define SURFACE_AGUA     8
typedef struct RoomSurface {
    int16_t x0, z0, x1, z1;
    uint8_t kind, pad[3];
} RoomSurface;

/* Entidade da sala: malha própria (TMD no CD) desenhada com a própria matriz de mundo (GTE: v' = m·v + t). */
typedef struct RoomEntity {
    const char *mesh_asset;        /* caminho no CD, ex.: "\\ASSETS\\MODELS\\BAU.TMD;1" */
    MATRIX world;                  /* m em Q12 (4096 = 1,0; inclui a escala), t em unidades do mundo */
    uint32_t item_id;              /* entidade que é um item: some quando o jogador pega (0 = sempre aparece) */
    const char *lod_assets[3];     /* LOD1..LOD3 (~50%, 25%, 10% dos triângulos); NULL = usa o nível anterior */
    int32_t lod_dist[3];           /* profundidade na câmera (unidades) a partir da qual cada nível é usado; 0 = sem LOD */
    uint32_t name_hash;            /* o número do nome no Viewport (FNV-1a): o script esconde, mostra e gira por ele */
    uint8_t reflexo;               /* item 60e: a força do reflexo de metal (0 = nenhum, 255 = cheio) */
    uint8_t reflexo_pad[3];
} RoomEntity;

/* Interação da sala: o jogador dentro da caixa aperta "Interagir": mensagem (até 3 linhas) ou pega o item item_id
 * (lines[0] é o nome dele; a entidade com o mesmo item_id some). */
typedef struct RoomInteraction {
    RoomAABB box;                  /* unidades do mundo */
    uint8_t  kind;                 /* 0 = mensagem, 1 = item */
    uint8_t  item_id;              /* item: 1..16 */
    uint8_t  line_count;
    uint8_t  style;                /* o estilo de texto da mensagem: 0 = o do jogo; n = o estilo n-1 */
    const char *lines[3];
    /* a travessia (kind 5): onde chega (unidades), a sala (0 = esta), o arco (unidades) e os quadros de vídeo do voo */
    int16_t  trav_x, trav_y, trav_z;
    int16_t  trav_arc;
    uint16_t trav_room;
    uint16_t trav_frames;
} RoomInteraction;

/* Zona de perigo: o jogador com os pés dentro da caixa perde damage_per_second de vida (cheia = 100) por segundo. */
#define HAZARD_GENERICO  0
#define HAZARD_FOGO      1
#define HAZARD_ACIDO     2
#define HAZARD_ESPINHOS  3
#define HAZARD_ELETRICO  4
typedef struct RoomHazard {
    RoomAABB box;                  /* unidades do mundo */
    uint16_t damage_per_second;
    uint8_t  kind;                 /* HAZARD_* */
    uint8_t  pad;
} RoomHazard;

/* Inimigo da sala: personagem de characters_data.c pelo nome, pés em position, olhando para (facing_x, facing_z). As
 * regras de spawn (item 48d, o perfil do inimigo no Studio): quantos ao mesmo tempo, quantos no total, ao entrar ou pela
 * proximidade, a espera entre um e o próximo e o "uma vez só" (um bit do save). O padrão (1, 1, ao entrar) é o de sempre. */
typedef struct RoomEnemy {
    const char *character;
    SVECTOR position;              /* unidades do mundo */
    int16_t facing_x;              /* Q12 */
    int16_t facing_z;              /* Q12 */
    uint8_t max_alive;             /* ao mesmo tempo (1 a 8) */
    uint8_t total;                 /* no total enquanto o jogador está na sala (0 = sem fim) */
    uint8_t near;                  /* 1 = nasce quando o jogador chega a near_dm */
    uint8_t once_bit;              /* 0xFF = volta sempre; senão, o bit do "já vencido" (vai para o save) */
    uint16_t near_dm;              /* a distância da proximidade, em decímetros */
    uint16_t cooldown_ms;          /* a espera entre um nascer e o próximo */
    uint8_t palette;               /* a variação de cor (DT-232): 0 = em roda, 1 = a base, k + 1 = a variação k */
    uint8_t flag;                  /* 0 = sempre; N = só com a flag N dos scripts; 0x80 | N = só com ela desligada */
} RoomEnemy;

/* Bloco 3 (29/10): o NPC da sala: o personagem de characters_data.c pelo nome, os pés em position, olhando para
 * (facing_x, facing_z); anda devagar na caixa de half_w x half_d (meias medidas em volta de position; 0 = parado no
 * lugar), vira a cabeça para o jogador perto e fala as linhas com a voz por fonema no timbre (voz.h). */
typedef struct RoomNpc {
    const char *character;
    SVECTOR position;              /* unidades do mundo */
    int16_t facing_x, facing_z;    /* Q12 */
    uint16_t half_w, half_d;       /* unidades */
    uint8_t timbre, line_count, pad[2];
    const char *const *lines;
} RoomNpc;

typedef struct RoomDefinition WorldRoom;

extern const WorldRoom g_WorldRooms[];
extern const uint32_t g_WorldRoomCount;

/* Conferência do autoteste COLLISIONTEST: pontos da 1ª sala com colisão e onde o Studio (RoomCollision.ResolveUnits)
 * diz que o jogador fica depois de empurrado para fora das caixas (raio 256, pés em 0). */
typedef struct { uint32_t room_id; int32_t x, z, ex, ez; } CollisionCheck;
extern const CollisionCheck g_CollisionCheck[4];
extern const uint32_t g_CollisionCheckCount;

/* Conferência do FOGROOMTEST: a cor 15 da paleta da textura de neblina (FogTexture do Studio) e a 1ª unidade (4 texels)
 * da imagem, para ler da VRAM depois que a sala carregou a textura. */
extern const uint16_t g_FogImageCheck[2];

const RoomDefinition* WorldRooms_GetRoom(uint32_t room_id);
const PortalDefinition* WorldRooms_FindPortal(const RoomDefinition *room, uint32_t target_id);

#endif /* WORLD_ROOMS_H */
