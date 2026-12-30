/**
 * ==============================================================================
 * PROJETO PLAYSTATION 1 - GAME LOOP UNIFICADO (CAPÍTULO 5 - SDD)
 * ==============================================================================
 * Integração mestre dos subsistemas do PlayStation 1 (PSn00bSDK clean-room):
 * - Memória Linear por Arenas Duplas (0x80010000, Kernel 64 KB protegido).
 * - Grafo de Salas e Portais ('world_rooms.h' e 'world_rooms.c').
 * - Gerenciador de Transições com Fade GPU ('scene_manager.h' / 'scene_manager.c').
 * - Áudio SPU com 24 Vozes e Reverb ('spu_audio.h' / 'spu_audio.c').
 * - Trilha Sonora Red Book CD-DA com Fade ('cd_audio.h' / 'cd_audio.c').
 * - Streaming Assíncrono do CD-ROM em 2x ('cd_stream.h' / 'cd_stream.c').
 * - Regras de Silício: Zero Float, Ponto Fixo Q16.16 e GTE Q12.
 * ==============================================================================
 */

#include "ps1_opt.h"
#include <stdio.h>
#include <string.h>
#include "math_fix.h"
#include <stdint.h>
#include <stdbool.h>
#include <psxgpu.h>
#ifndef _PSXGTE_NO_INLINE_NORMALCLIP
#define _PSXGTE_NO_INLINE_NORMALCLIP 1
#endif
#include <psxgte.h>
#include <psxpad.h>
#include <psxapi.h>
#include <psxetc.h>
#include <psxcd.h>
#include <psxspu.h>
#include "assets.h"
#include "ganchos_jogo.h"
#include "assets_audio.h"
#include "world_rooms.h"
#include "scene_manager.h"
#include "tim_check.h"
#include "spu_audio.h"
#include "cd_audio.h"
#include "atmosphere.h"
#include "ps1_profiler.h"
#include "fog_layer.h"
#include "room_render.h"
#include "screen_fx.h"
#include "weather.h"
#include "sea.h"
#include "decal.h"
#include "anim_q15.h"
#include "obb_ps1.h"
#include "fundo_pre.h"
#include "fx_vram.h"
#include "sky_oot.h"
#include "characters.h"
#include "game_combat.h"
#include "sound_bank.h"
#include "captura.h"
#if __has_include("versao.h")
#include "versao.h" /* H4: a versão no save (o SAVEVERTEST confere) */
#endif
#ifndef JOGO_VERSAO
#define JOGO_VERSAO ""
#endif
#include "input_map.h"
#include "health_hud.h"
#include <hwregs_c.h>
#include "cd_stream.h"
#include "memcard.h"
#include "title_menu_data.h"
#include "credits_data.h"
#include "save_mc_data.h"
#include "game_flow.h"
#include "crash.h"
#include "lang.h"
#include "vibra.h"
#include "impact.h"
#include "caderno.h"
/* F1: a versão do jogo (gerada pelo build a partir do game_flow.json, da data e do git) */
#if defined(__has_include)
#if __has_include("versao.h")
#include "versao.h"
#endif
#endif
#ifndef JOGO_VERSAO
#define JOGO_VERSAO ""
#endif
#include "interaction.h"
#include "voz.h"
#include "npc.h"
#include "inventory.h"
#include "enigma.h"
#include "fantasma.h"
#include "pedacos.h"
#include "diario.h"
#ifdef PS1_TELEMETRIA
#include "telemetria.h" /* ES5: make TELEMETRIA=1 */
#endif
#include "cutscene.h"
#include "camera_follow.h"
#include "fmv.h"
#include "collision.h"
#include "nav.h"
#include "script_vm.h"
#include "room_state.h"
#include "screen.h"
#include "hotreload.h"
#include "options.h"
#include "stack_guard.h"
#include "tape.h"
#include "font.h"
#include "sprite3d.h"
#include "music.h"
#include "filme_q12.h"
#include "discos.h"
#include "lipsync.h"
#include "tentaculo.h"
#include "sky_oot.h"
#include "bios_boot.h"
#include "arsenal.h"
#include "combate_extra.h"
#include "fisica_mundo.h"
#include "coop2p.h"
#include "rpg_loja.h"
#include "motor2d.h"

static bool FmvSkip(void); /* START/X pula o vídeo (definida junto das cenas) */
static int  BiosBootSkip(void) { return FmvSkip() ? 1 : 0; }
static BiosBootCtx s_bios_boot;
static bool s_abertura_pulou; /* 07/11/2026: START ou X numa tela da abertura pula as que faltam, até o título */
/* O disco final (make FINAL=1) e o de análise (make DIARIO=1) pulam os autotestes da partida: só os builds do gate
 * os rodam. Antes o jogo levava quase um minuto até o título por causa deles (01/11). */
#if defined(PS1_FINAL) || defined(PS1_SELFTEST_SALA)
/* 10/11/2026: o gate rápido por sala (PS1_SELFTEST_SALA) também pula os autotestes: com eles, o build da sala caía no
 * jogo antes de medir (o robô nunca rodava e o gate `sala` não dava número nenhum) */
#define AUTOTESTES 0
#else
#define AUTOTESTES 1
#endif

static void PlaySplash(void); /* abertura do estúdio (imagem e texto legal), antes do vídeo de abertura */
static void TrocarDeDisco(int disco); /* Multi-CD: a tela "INSIRA O DISCO N" até o disco certo entrar (discos.c) */
static void GarantirDiscoDaSala(uint32_t room_id); /* pede a troca se a sala for de outro disco */
#ifdef PS1_SELFTEST_DISCO
static void Ps1_DiscSelfTest(void); /* DISCTEST: troca para o disco 2 e volta ao 1 (o DuckStation troca pelo .m3u) */
#endif
static void PlaySplashPhases(void); /* abertura em fases (cor, imagem, som, curva), depois da do estúdio */
#ifdef PS1_SELFTEST_GAMEPLAY
static void Ps1_LoadingSelfTest(void); /* tela de carregamento com uma leitura de verdade do CD */
#endif
static void Ps1_FontSelfTest(void); /* FONTTEST: a fonte de conferência igual à prévia do Studio */
static void Ps1_CoverSelfTest(void); /* COVERTEST: a capa da sala de som do CD para a tela, cor igual à do Studio */
static uint32_t SoundTest_LoadCovers(void); /* sala de som: lê todas as capas */
static void SoundTest_Play(int32_t sel); /* sala de som: X toca a música escolhida */
static void EnterSoundTest(void); /* sala de som (menu) */
#ifdef PS1_SELFTEST_GAMEPLAY
static void FmvShot(const DRAWENV *env); /* foto do último quadro do vídeo (jogo_tela_video.png) */
#endif
/* P08 (21/11/2026): os protótipos dos autotestes, que ficam em main_autotestes.c (incluído no fim deste arquivo) */
#include "main_autotestes.h"

#define OT_LENGTH          4096
#ifndef PRIM_POOL_SIZE /* 08/12: a rodada do editor do gate pede menos (o build de teste do herói maior não cabe nos 2 MB) */
#define PRIM_POOL_SIZE     (128 * 1024)
#endif

/* Estados do Fluxo de Jogo (Tela de Título, Gameplay 3D, Créditos Finais e Memory Card) */
typedef enum {
    GAME_STATE_TITLE_MENU = 0,
    GAME_STATE_PLAYING    = 1,
    GAME_STATE_CREDITS    = 2,
    GAME_STATE_SAVEMC     = 3,
    GAME_STATE_PRESS_START = 4, /* tela de início (título e "aperte START"): o jogo começa aqui */
    GAME_STATE_ENDING     = 5,  /* tela do final (roteiro do jogo), depois os créditos */
    GAME_STATE_SOUNDTEST  = 6,  /* sala de som (menu): ouvir as músicas do jogo */
    GAME_STATE_OPTIONS    = 7   /* Opções (menu): brilho, volumes, som, dificuldade, texto, mira, cartão */
} GameFlowState;

static GameFlowState s_game_state = GAME_STATE_PRESS_START;
static int32_t s_menu_selection = 0;
static uint32_t s_menu_pad_cooldown = 0;
static uint32_t s_tempo_vbl; /* EF57 (21/11): o tempo jogado em vblanks (sem as pausas), gravado no save em segundos */
/* ED4b (21/11): pelo menu de depuração do disco de teste: a câmera livre (o jogador voa sem colisão nem gravidade) e a
 * câmera lenta (o jogo anda 1 quadro a cada 4 ou 8; o desenho segue em todos) */
static bool s_dbg_livre;
static uint32_t s_dbg_lento, s_dbg_lento_soma;
/* EF1 (21/11): o menu de pausa do START (continuar, opções, voltar ao título); as opções abertas dele voltam ao jogo */
static bool s_pausa, s_opt_do_jogo;
static int32_t s_pausa_sel;
/* EF41 (21/11): o "hit stop": o tempo do jogo para alguns vblanks no golpe que acerta (o desenho segue), o peso do
 * acerto dos jogos de ação da época */
static uint32_t s_hitstop;
static int32_t s_credits_scroll_y_q16 = 0;
static int32_t s_credits_wait_frames = 0;

/* Buffers de Contexto Gráfico e Ordering Table (Double Buffering) */
static DISPENV s_disp_env[2];
static DRAWENV s_draw_env[2];
static uint32_t s_ot[2][OT_LENGTH] PS1_ALIGNED4;
static uint8_t  s_prim_pool[2][PRIM_POOL_SIZE] PS1_ALIGNED4;
static uint32_t s_prim_offset[2] = {0, 0};
static uint8_t  s_active_buf = 0;

/* Buffer de Controle Digital Sony PS1 via SIO */
static uint8_t s_pad_buff[2][34] PS1_ALIGNED4;

/* P08 (21/11/2026): as tabelas fixas (o cubo do jogador de teste e a porta), no mesmo lugar onde estavam */
#define MAIN_C_INCLUI_DADOS
#include "main_data.c"


/*
 * O som atrás da parede (item 52b): o raio de Sound_PlaceGains vai contra a colisão da sala ativa (Collision_LineOfSight),
 * na altura do ouvido de quem ouve (o jogador; o laço do jogo atualiza junto com o Sound_SetListener). O autoteste troca
 * a sala por uma de teste (s_occ_room).
 */
static uint32_t VideoHz(void);
#if !defined(PS1_RECORD) && !defined(PS1_REPLAY)
static void DemoInit(void); /* o modo demonstração (item 58, 4b) */
#endif
static int32_t s_sound_ear_y = -1331;
static const RoomDefinition *s_occ_room; /* NULL = a sala ativa */

static int SoundOccluder(int32_t x0, int32_t z0, int32_t x1, int32_t z1) {
    const RoomDefinition *room = s_occ_room ? s_occ_room : SceneManager_GetActiveRoom();
    return Collision_LineOfSight(room, x0, z0, x1, z1, s_sound_ear_y);
}


/* Som de ataque de cada inimigo pronto (pelo nome do personagem); outros usam IATACA. */
static const char *AttackSound(const CharModel *m) {
    static const char *const table[][2] = {
        { "Cão monstro", "CAO" }, { "Corvo", "CORVO" }, { "Aranha gigante", "ARANHA" }, { "Pessoa estranha", "ESTRAN" },
    };
    for (unsigned i = 0; m && i < sizeof(table) / sizeof(table[0]); i++) {
        if (strcmp(m->name, table[i][0]) == 0) return table[i][1];
    }
    return "IATACA";
}

/*
 * H2 (11/11/2026): o som da sala ao lado. A cada 8 a 14 s de jogo, um inimigo de uma sala vizinha (pelas portas da sala
 * ativa) que ainda pode aparecer (não vencido para sempre e com a flag dele) é ouvido pela porta: o som de ataque dele,
 * com o volume pelo caminho (até a porta e da chegada do outro lado até onde ele nasce) e, com a porta fechada (uma porta
 * comum, ou trancada sem a chave), abafado a -12 dB. A porta sem tela de carregamento (aberta) deixa o som passar inteiro.
 */
static uint32_t s_vizinho_espera = 600, s_vizinho_sorte = 12345u;
static void NeighborSounds_Update(uint32_t vblanks) {
    if (s_vizinho_espera > vblanks) {
        s_vizinho_espera -= vblanks;
        return;
    }
    s_vizinho_sorte = s_vizinho_sorte * 1103515245u + 12345u;
    s_vizinho_espera = 480u + (s_vizinho_sorte >> 16) % 361u; /* 8 a 14 s */
    const RoomDefinition *sala = SceneManager_GetActiveRoom();
    if (!sala || !sala->portals || sala->portal_count == 0) return;
    uint32_t vencidos[COMBAT_SPAWN_WORDS];
    Combat_SpawnBits(vencidos);
    uint32_t k0 = (s_vizinho_sorte >> 8) % sala->portal_count;
    for (uint32_t n = 0; n < sala->portal_count; n++) {
        const PortalDefinition *p = &sala->portals[(k0 + n) % sala->portal_count];
        const RoomDefinition *outra = WorldRooms_GetRoom(p->target_room_id);
        if (!outra || outra == sala || !outra->enemies) continue;
        for (uint32_t e = 0; e < outra->enemy_count; e++) {
            const RoomEnemy *en = &outra->enemies[e];
            if (en->once_bit != 0xFF && (vencidos[en->once_bit >> 5] & (1u << (en->once_bit & 31u)))) continue;
            if (en->flag && (((en->flag & 0x80) != 0) == Script_Flag(en->flag & 0x7Fu))) continue;
            int32_t ex = en->position.vx - p->spawn_point.vx, ez = en->position.vz - p->spawn_point.vz;
            uint32_t aex = (uint32_t)(ex < 0 ? -ex : ex), aez = (uint32_t)(ez < 0 ? -ez : ez);
            if (aex > 32767u || aez > 32767u) continue;
            int32_t alem = (int32_t)Combat_Isqrt(aex * aex + aez * aez);
            int trancada = p->requires_item && !Interaction_Has(p->requires_item); /* AU9 (PS1-A09-ERR-002): de 1 a 32 */
            int fechada = p->transition_type != ROOM_TRANSITION_SEAMLESS || trancada;
            Sound_PlayThroughDoor(AttackSound(Character_Find(en->character)), (p->trigger_box.min.vx + p->trigger_box.max.vx) / 2,
                                  (p->trigger_box.min.vz + p->trigger_box.max.vz) / 2, alem, fechada);
            return;
        }
    }
}

/* Sons dos eventos do combate do quadro */
static void PlayCombatSounds(void) {
    CombatEvent ev;
    while (Combat_PopEvent(&ev)) {
        if (ev.type != COMBAT_EV_SHOT && ev.type != COMBAT_EV_ENEMY_ATTACK) Crash_Registrar("COMBATE", ev.type); /* DB7 */
        switch (ev.type) {
        case COMBAT_EV_SHOT:         Sound_Play("TIRO"); break;
        case COMBAT_EV_PLAYER_HIT:   Sound_Play("JDANO"); s_hitstop = 4; break; /* EF41: o golpe pesa */
        case COMBAT_EV_PLAYER_DIE:   Sound_Play("JMORTE"); break;
        /* sons dos inimigos saem de onde eles estão: volume pela distância, pan pela direção */
        case COMBAT_EV_ENEMY_HIT:    Sound_PlayAt("IDANO", ev.x, ev.z); if (s_hitstop < 2) s_hitstop = 2; break;
        case COMBAT_EV_ENEMY_DIE:    Sound_PlayAt("IMORTE", ev.x, ev.z); Script_Post(SCRIPT_EV_INIMIGO_MORTO, 0); s_hitstop = 5; break;
        case COMBAT_EV_ENEMY_ATTACK: Sound_PlayAt(AttackSound(ev.model), ev.x, ev.z); break;
        case COMBAT_EV_HAZARD:       Sound_Play("PERIGO"); break;
        default: break;
        }
    }
}


/*
 * MUSICTEST: as músicas do music.json estão no disco no lugar que o Studio numerou. Cada faixa, pelo TOC (CdlGetTD),
 * tem de ter pelo menos os setores que o Studio calculou e no máximo isso + 225 (o pregap da faixa seguinte, 150 a
 * 224 setores, conta junto). Os usos e as salas apontam para faixas da lista. A 1ª música toca 1 s em silêncio e o
 * subcanal Q tem de dizer que é ela, avançando.
 */
static int Ps1_MusicXaSelfTest(void);
static void Ps1_MusicResumeSelfTest(void);


typedef struct {
    int32_t limite, niveis;
    uint32_t folhas, acima, pior; /* pior: o maior erro em décimos de pixel */
} AfConta;

/* pilha: af_tri repete no máximo 5 vezes (os níveis 0 a AF_NIVEIS_MAX; checagem de pilha) */
#define AF_NIVEIS_MAX 4

/*
 * Posição do jogador: fix16 em metros. Salas, portais e TMD: unidades do mundo (1 m = 1024). Conversão exata:
 * unidades = fix16 / 64. Antes o teste do portal comparava METROS INTEIROS com caixas em unidades e nunca
 * disparava (DT-70); a volta do ponto de chegada também tratava unidades como metros.
 */
static inline int16_t Fix16ToUnits(fix16_t v) { return (int16_t)(v >> 6); }
static inline fix16_t UnitsToFix16(int32_t u) { return (fix16_t)(u * 64); }
static void SaveConfereVersao(const RoomDefinition *room, fix16_t *pos_x, fix16_t *pos_y, fix16_t *pos_z); /* H4: o save de outra versão (mais abaixo) */

static void PlayerUnits(fix16_t x, fix16_t y, fix16_t z, SVECTOR *out) {
    out->vx = Fix16ToUnits(x);
    out->vy = Fix16ToUnits(y);
    out->vz = Fix16ToUnits(z);
    out->pad = 0;
}

/* Triângulos da sala que entraram na OT no último quadro (PERF) */
static uint32_t s_room_drawn;

/*
 * Jogador animado (capítulo 5 do Viewport 3D): o personagem "Jogador" de characters/ (ou o primeiro que houver).
 * Sem personagens, o jogo desenha o bloco de antes.
 */
static CharInstance s_player_char;
static bool s_has_player_char;
static uint32_t s_player_drawn;
static uint32_t s_player_tampas; /* F60: as tampas de junta do jogador no último quadro (o MEMBROTEST) */
static uint32_t s_player_pecas; /* F60: as peças do jogador desenhadas no último quadro (o MEMBROTEST) */
static uint32_t s_fant_drawn;   /* F62: os triângulos do fantasma no último quadro (o FANTASMADESENHO) */
static VECTOR s_jog_t;          /* F62: onde o jogador foi desenhado no último quadro (a fita do autoteste) */
static int32_t s_fant_pos[3];   /* F63: o peito do fantasma no último quadro (o alvo da câmera de TV) */
static bool s_fant_ok, s_tv_owned;
static MATRIX s_tv_view;
/* F51 (08/12/2026): a tela dividida. A metade de baixo (a 2ª câmera) vai numa OT tirada do começo do pool do quadro,
 * desenhada antes da OT de sempre (a de cima, com os efeitos e o HUD); um DR_AREA em cada metade corta a outra */
static bool s_div, s_div_m2;
static int32_t s_div_olho[3], s_div_alvo[3];
static MATRIX s_div_vista;
static uint32_t *s_div_ot[2];   /* a OT da metade de baixo do quadro do buffer (NULL = tela inteira) */
static uint32_t s_div_tris;     /* os triângulos da sala na metade de baixo no último quadro (o DIVIDIDAJOGO) */
static uint32_t s_div_quadros;  /* os quadros que saíram divididos */
static uint32_t s_ped_tris;     /* F60: os triângulos das peças soltas no último quadro (o TIROPECA) */
static uint32_t s_enemies_drawn; /* triângulos dos inimigos no último quadro */
/* custo (linhas de varredura do Timer 1) de cada parte do desenho no último quadro: base da regra de peso do Studio */
static uint16_t s_perf_room, s_perf_player, s_perf_enemies, s_perf_hud;
/* sala cujos inimigos estão criados; NULL força recriar (jogo novo, save carregado) */
static const RoomDefinition *s_combat_room;
enum { CLIP_PARADO, CLIP_ANDAR, CLIP_CORRER, CLIP_MIRAR, CLIP_ATIRAR, CLIP_ATINGIDO, CLIP_MORRER, CLIP_PULAR, CLIP_COUNT };
static const char *const s_clip_names[CLIP_COUNT] = { "parado", "andar", "correr", "mirar", "atirar", "ser atingido", "morrer", "pular" };
static bool s_in_air;      /* pulando ou caindo (PlayerPhysics) */
static bool s_jump_start;  /* o pulo começou neste quadro: o clipe "pular" recomeça */
static int s_player_clips[CLIP_COUNT];
/* entrada do quadro, lida em ProcessPlayerInput */
static bool s_in_move, s_in_run, s_in_aim, s_in_fire;
/* controle já traduzido pelo mapa de botões (controls_data.c), lido uma vez por quadro */
static GameInput s_input;

/*
 * A mistura de animações do jogador (item 52d, o "blend space 2D" do character.c): as camadas parado, andar, correr e
 * os lados (os clipes "lado esquerdo" e "lado direito", se o personagem tiver; sem eles anda de frente, como antes).
 * A velocidade do controle (no espaço do personagem, unidades por segundo) é suavizada, e os pesos saem dela: a troca
 * de parado para andar e de andar para correr vira uma mistura em vez de um pulo de pose. A camada do clipe que o jogo
 * escolheu é a própria s_player_char (o som dos passos continua nela); as outras andam no tempo delas e começam na
 * mesma fase do passo. Com um peso só no clipe escolhido, o desenho é o de antes (s_blend_on = 0).
 * A inclinação: o corpo inteiro inclina para dentro da curva (em volta da frente, a partir dos pés), θ = v·ω/g, até 8°.
 */
#define BLEND_WALK_UPS 1434 /* 1,4 m/s em unidades do mundo por segundo */
#define BLEND_RUN_UPS 4096  /* 4 m/s */
#define BLEND_SLOW_UPS 922  /* 0,9 m/s: de costas e de lado */
/* 01/11: as velocidades do jogo vêm do roteiro (game_flow.json, mm/s): em unidades por segundo (1024 por metro) para a
 * mistura e em fix16 por segundo para o andar. As constantes acima ficam para o BLENDTEST (os pesos pela conta). */
static inline int32_t BlendWalkUps(void) { return g_GameFlow.walk_mms * 1024 / 1000; }
static inline int32_t BlendRunUps(void) { return g_GameFlow.run_mms * 1024 / 1000; }
static inline int32_t PlayerSpeedFix16(bool run) { return (int32_t)FIX16_ONE * (run ? g_GameFlow.run_mms : g_GameFlow.walk_mms) / 1000; }
static CharInstance s_blend_layer[BLEND_N];
static int s_blend_clip[BLEND_N];
static int32_t s_blend_w[BLEND_N], s_blend_prev[BLEND_N];
static int32_t s_vel_f, s_vel_s; /* a velocidade suavizada no espaço do personagem */
static int32_t s_lean;           /* a inclinação agora (1/4096 de volta, + = direita) */
static bool s_blend_on;

/*
 * O tremor da câmera por "trauma" (item 52d): cada golpe soma trauma (0..4096); ele cai 4096 por segundo; o tremor é
 * trauma² (os golpes fracos quase não tremem), em senos de frequências diferentes (não repete nem parece um vaivém),
 * com a força do roteiro (game_flow.json, "tremor da câmera": 0 desligado .. 3 forte). A câmera fixa da sala não muda:
 * só a vista desenhada (RoomRender_SetShake).
 */
static int32_t s_trauma;
static uint32_t s_shake_t;
static void Shake_Add(int32_t q12) {
    s_trauma += q12;
    if (s_trauma > 4096) s_trauma = 4096;
}
static void Shake_Update(uint32_t vblanks, uint32_t hz) {
    static const int16_t amp[4] = { 0, 24, 48, 80 }, roll_amp[4] = { 0, 6, 11, 17 };
    uint32_t lvl = g_GameFlow.shake_level < 4 ? g_GameFlow.shake_level : 3;
    s_shake_t += vblanks;
    if (s_trauma > 0) s_trauma -= (int32_t)((4096u * vblanks + hz - 1u) / (hz ? hz : 60u));
    if (s_trauma <= 0 || lvl == 0) {
        s_trauma = 0;
        RoomRender_SetShake(0, 0, 0);
        return;
    }
    int32_t sh = (s_trauma * s_trauma) >> 12, t = (int32_t)(s_shake_t & 4095u); /* o seno repete a cada 4096 */
    RoomRender_SetShake((amp[lvl] * sh * isin(t * 397)) >> 24, (amp[lvl] * sh * isin(t * 541 + 1365)) >> 24,
                        (roll_amp[lvl] * sh * isin(t * 263 + 2730)) >> 24);
}

/*
 * A regra da conversa (o padrão da engine, pedido de 2026-10-16): com uma mensagem ou uma fala na tela, o jogador fica
 * parado, sem andar, pular, correr, mirar nem atirar, mesmo com os botões apertados. Depois que ela fecha, continua
 * travado até soltar todos esses botões (e o analógico voltar ao centro): quem segurava o direcional na conversa não sai
 * andando sozinho. Devolve se o jogador está travado neste quadro.
 */
static bool s_talk_lock;
static bool TalkFrozen(bool message_open, const GameInput *in) {
    bool held = in->forward || in->side || in->turn || in->run || in->aim || in->fire || Input_Held(in, ACT_PULAR);
    if (message_open) s_talk_lock = true;
    else if (s_talk_lock && !held) s_talk_lock = false;
    return s_talk_lock;
}
static int s_cut_clip = -1;   /* cena tocando: o clipe da trilha do jogador (-1 = o controle manda) */
static uint8_t s_floor_surface; /* terreno embaixo do jogador (SURFACE_*): escolhe o som dos passos */
static const char *s_prompt;    /* dica do "Interagir" neste quadro ("PEGAR", "EXAMINAR", "ABRIR") ou NULL */

/* som do passo pelo terreno (sem o som do terreno no banco, o passo padrão) */
static const char *StepSound(bool run) {
    static const char *const walk[9] = { "PASSO", "PMAD", "PPED", "PTER", "PMOL", "PGRA", "PMET", "PCAR", "PAGU" };
    static const char *const runs[9] = { "CORRER", "CMAD", "CPED", "CTER", "CMOL", "CGRA", "CMET", "CCAR", "CAGU" };
    uint8_t k = s_floor_surface < 9 ? s_floor_surface : 0;
    const char *id = run ? runs[k] : walk[k];
    return SoundBank_Find(id) >= 0 ? id : (run ? "CORRER" : "PASSO");
}
#ifdef PS1_SELFTEST_GAMEPLAY
static int s_force_clip = -1; /* esteira: clipe fixo para conferir a imagem */
static const PADTYPE *s_fake_pad; /* esteira: controle simulado no lugar do de verdade (INPUTPLAY) */
#endif

/* Animação do jogador pelo que ele faz (mesma regra do Studio, GameControls.Resolve) */
static int WantedClip(bool move, bool run, bool aim, bool fire) {
    if (aim) return fire ? CLIP_ATIRAR : CLIP_MIRAR;
    if (move) return run ? CLIP_CORRER : CLIP_ANDAR;
    return CLIP_PARADO;
}

/* Lê o controle do quadro (o de verdade, ou o simulado da esteira) */
/*
 * O controle deste quadro (o laço do jogo escolhe uma vez por volta): o da fita (gravar/repetir, tape.h), o simulado
 * da esteira ou o de verdade. Todo o jogo lê o controle por aqui. Antes do laço, nos builds de fita, um controle solto:
 * a abertura não pode ser pulada e a fita parte sempre do mesmo ponto.
 */
static const PADTYPE *s_frame_pad;
#if defined(PS1_SELFTEST_GAMEPLAY) || defined(PS1_RECORD) || defined(PS1_REPLAY)
static PADTYPE s_idle_pad = { 0, 0, 4, 0xFFFF, { { 128, 128, 128, 128, { 0 } } } };
#endif

static PADTYPE *Pad(void) {
    if (s_frame_pad) return (PADTYPE *)s_frame_pad;
#if defined(PS1_RECORD) || defined(PS1_REPLAY)
    return &s_idle_pad;
#else
    return (PADTYPE *)s_pad_buff[0];
#endif
}

static bool PadSolto_Atualiza(bool ligado, uint32_t vblanks);

static void ReadInput(void) {
    Input_Update(&s_input, Pad());
    PadSolto_Atualiza(s_input.connected != 0, 1u); /* 30/10: a regra do controle solto (em quadros lidos) */
}

static uint32_t VideoHz(void) { return GetVideoMode() == MODE_PAL ? 50u : 60u; }
/* EF57: os segundos jogados que vão para o save (as duas gravações e o TEMPOTEST usam a mesma conta) */
static uint32_t TempoJogoSegundos(void) { return s_tempo_vbl / VideoHz(); }

/*
 * 30/10 (a regra da Sony para o controle, TRC): o controle que sai da porta 1 no meio do jogo pausa tudo (os inimigos, o
 * tempo, os scripts) e mostra o aviso até ele voltar. Só depois de o controle ter estado ligado uma vez (o jogo que
 * começa sem controle segue como antes) e com meio segundo sem ele (um quadro perdido na leitura não pausa).
 */
#define PAD_SOLTO_QUADROS 30u
static bool s_pad_visto, s_pad_solto;
static uint32_t s_pad_sem;

static bool PadSolto_Atualiza(bool ligado, uint32_t vblanks) {
    if (ligado) {
        s_pad_visto = true;
        s_pad_sem = 0;
        s_pad_solto = false;
    } else if (s_pad_visto && !s_pad_solto) {
        s_pad_sem += vblanks ? vblanks : 1u;
        s_pad_solto = s_pad_sem >= PAD_SOLTO_QUADROS;
    }
    return s_pad_solto;
}

static void PadSolto_Desenha(void) {
    if (s_pad_solto) {
        Text_BiosPad(0);
        FntPrint(-1, "\n\n\n\n\n\n   %s\n\n   %s\n", Lang_Text("CONTROLE DESCONECTADO"), Lang_Text("CONECTE O CONTROLE NA PORTA 1"));
    } else if (CdStream_TampaAberta()) {
        /* P33: a tampa abriu no meio de uma leitura em segundo plano: o jogo espera e a leitura volta quando ela fechar */
        Text_BiosPad(0);
        FntPrint(-1, "\n\n\n\n\n\n   %s\n\n   %s\n", Lang_Text("TAMPA DO CD ABERTA"), Lang_Text("FECHE A TAMPA DO CONSOLE"));
    }
}

#ifdef PS1_SELFTEST_GAMEPLAY
#endif
#ifdef PS1_SELFTEST_GAMEPLAY
#endif

/*
 * PAINEL DE DEPURAÇÃO NA TELA (SELECT + L1 + R1 liga e desliga): FPS medido pelos quadros por segundo de vídeo,
 * triângulos da sala desenhados e o buffer de primitivas usado, objetos visíveis/total (entidades depois do recorte),
 * células carregadas, vozes da SPU tocando, RAM fixa (fim do .bss no mapa do linker, sem a pilha) e o custo do quadro
 * em linhas de varredura: CPU (até o fim da lógica e da montagem da OT) e GPU (esperando o DrawSync).
 */
static bool s_debug_overlay;
static uint32_t s_dbg_frames, s_dbg_vbl0, s_dbg_fps10;
static uint16_t s_dbg_cpu, s_dbg_gpu;
static uint16_t s_dbg_btn_prev;
extern char _bss_end[];

static void DebugOverlay_Toggle(void) {
    const PADTYPE *pad = Pad();
    uint16_t held = (uint16_t)~pad->btn, combo = PAD_SELECT | PAD_L1 | PAD_R1;
    if (pad->stat == 0 && (held & combo) == combo && (s_dbg_btn_prev & combo) != combo) s_debug_overlay = !s_debug_overlay;
    s_dbg_btn_prev = pad->stat == 0 ? held : 0;
}

/* um quadro desenhado; a cada segundo de vídeo, FPS = quadros × Hz / vblanks (×10, uma casa decimal) */
static void DebugOverlay_Tick(uint16_t cpu, uint16_t gpu) {
    s_dbg_cpu = cpu;
    s_dbg_gpu = gpu;
    s_dbg_frames++;
    uint32_t now = (uint32_t)VSync(-1), hz = VideoHz();
    if (s_dbg_vbl0 == 0) s_dbg_vbl0 = now;
    if (now - s_dbg_vbl0 >= hz) {
        s_dbg_fps10 = s_dbg_frames * hz * 10u / (now - s_dbg_vbl0);
        s_dbg_frames = 0;
        s_dbg_vbl0 = now;
    }
}

/* Recomeça a medição do fps (saiu do menu): o número mostrado é só o da tela atual, não o do menu, onde a leitura
 * do cartão trava alguns quadros */
static void DebugOverlay_ResetFps(void) {
    s_dbg_frames = 0;
    s_dbg_vbl0 = 0;
    s_dbg_fps10 = 0;
}

static uint32_t DebugOverlay_Voices(void) {
    uint32_t n = 0;
    for (uint8_t g = 0; g < SPU_GROUP_COUNT; g++) n += SPU_GroupActive(g);
    return n;
}

static void DebugOverlay_Print(uint32_t prim_bytes) {
    if (!s_debug_overlay) return;
    uint32_t total = RoomRender_EntityCount(), culled = RoomRender_CulledEntities();
    uint32_t lines = VideoHz() == 50u ? PROFILER_LINES_PER_FRAME_PAL : PROFILER_LINES_PER_FRAME_NTSC;
    FntPrint(-1, "FPS %u.%u TRI %u PRIM %uKB\n", (unsigned)(s_dbg_fps10 / 10u), (unsigned)(s_dbg_fps10 % 10u),
             (unsigned)s_room_drawn, (unsigned)(prim_bytes / 1024u));
    FntPrint(-1, "OBJ %u/%u CEL %u VOZ %u/24\n", (unsigned)(total > culled ? total - culled : 0u), (unsigned)total,
             (unsigned)RoomRender_CellsResident(), (unsigned)DebugOverlay_Voices());
    FntPrint(-1, "RAM %uKB CPU %u GPU %u/%u\n", (unsigned)(((uint32_t)_bss_end & 0x1FFFFFu) / 1024u),
             (unsigned)s_dbg_cpu, (unsigned)s_dbg_gpu, (unsigned)lines);
    {
        uint32_t vh = 0, vm = 0;
        Assets_VramCacheStats(&vh, &vm);
        const RoomDefinition *ar = SceneManager_GetActiveRoom();
        FntPrint(-1, "STK %uB TEX %u/%u SALA %u %s\n", (unsigned)Stack_FreeBytes(),
                 (unsigned)vh, (unsigned)vm, ar ? (unsigned)ar->id : 0u, VideoHz() == 50u ? "PAL" : "NTSC");
    }
}

/*
 * 30/10: a barra do tempo do quadro (no canto esquerdo, com o painel ligado): a CPU (verde) e a GPU (amarelo) do último
 * quadro, em linhas de varredura, de baixo para cima; a altura inteira são 2 quadros de vídeo (30 fps). A marca branca
 * é 1 quadro (60 fps) e a vermelha o orçamento do jogo (certificacao.json, P4; sem ele, os 2 quadros). Devolve as
 * alturas em pixels (para o autoteste).
 */
#define BARRA_Y0 24
#define BARRA_Y1 224
static void barra_tile(uint32_t *ot, uint8_t *pool, uint32_t *off, uint32_t size, int x, int y, int w, int h, uint8_t r, uint8_t g,
                       uint8_t b) {
    if (h <= 0 || w <= 0 || *off + sizeof(TILE) > size) return;
    TILE *t = (TILE *)(pool + *off);
    setTile(t);
    setRGB0(t, r, g, b);
    setXY0(t, x, y);
    setWH(t, w, h);
    addPrim(ot, t);
    *off += sizeof(TILE);
}

static void DebugOverlay_Bars(uint32_t *ot, uint8_t *pool, uint32_t *off, uint32_t size, int *h_cpu, int *h_gpu) {
    uint32_t lines = VideoHz() == 50u ? PROFILER_LINES_PER_FRAME_PAL : PROFILER_LINES_PER_FRAME_NTSC;
    uint32_t full = 2u * lines;
    int y0 = SY(BARRA_Y0), y1 = SY(BARRA_Y1), alt = y1 - y0, x = SX(4);
    uint32_t c = s_dbg_cpu < full ? s_dbg_cpu : full, g = s_dbg_gpu < full ? s_dbg_gpu : full;
    int hc = (int)(c * (uint32_t)alt / full), hg = (int)(g * (uint32_t)alt / full);
    uint32_t orc = (&g_OrcamentoLinhas && g_OrcamentoLinhas > 0 && g_OrcamentoLinhas < full) ? g_OrcamentoLinhas : full;
    int y_orc = y1 - (int)(orc * (uint32_t)alt / full), y_um = y1 - alt / 2;
    /* na frente: as marcas; depois as barras; atrás: o fundo (a OT invertida: o que entra antes no mesmo índice fica por cima) */
    barra_tile(ot, pool, off, size, x - 1, y_um, 14, 1, 255, 255, 255);
    barra_tile(ot, pool, off, size, x - 1, y_orc, 14, 1, 230, 40, 40);
    barra_tile(ot, pool, off, size, x, y1 - hc, 5, hc, 40, 200, 70);
    barra_tile(ot, pool, off, size, x + 7, y1 - hg, 5, hg, 230, 200, 40);
    barra_tile(ot, pool, off, size, x - 2, y0 - 1, 16, alt + 2, 12, 12, 16);
    if (h_cpu) *h_cpu = hc;
    if (h_gpu) *h_gpu = hg;
}

/* o modelo do jogador: o "Jogador", senão o personagem com o papel de jogador, senão o primeiro que não é inimigo */
static const CharModel *PlayerCharacter_Model(void) {
    const CharModel *m = Character_Find("Jogador");
    for (uint32_t i = 0; !m && i < g_CharacterCount; i++) {
        if (g_Characters[i].profile.role == CHAR_ROLE_JOGADOR) m = &g_Characters[i];
    }
    if (!m && g_CharacterCount > 0 && g_Characters[0].profile.role != CHAR_ROLE_INIMIGO) m = &g_Characters[0];
    return m;
}

static void PlayerCharacter_Init(void) {
    const CharModel *m = PlayerCharacter_Model();
    s_has_player_char = m != NULL && m->part_count > 0 && m->clip_count > 0;
    Character_SkinPatchReset(); /* 29/10: o jogo novo, o carregar e a volta do fim de jogo começam com as peles originais */
    Character_Init(&s_player_char, s_has_player_char ? m : NULL);
    for (int i = 0; i < CLIP_COUNT; i++) s_player_clips[i] = s_has_player_char ? Character_FindClip(m, s_clip_names[i]) : -1;
    if (s_has_player_char) Character_Play(&s_player_char, s_player_clips[CLIP_PARADO], 1);
    /* as camadas da mistura: parado, andar, correr e os lados (o nome que o Studio dá; AnimationBlend.ClipNames) */
    static const char *const blend_names[BLEND_N] = { "parado", "andar", "correr", "lado esquerdo", "lado direito" };
    for (int k = 0; k < BLEND_N; k++) {
        s_blend_clip[k] = s_has_player_char ? Character_FindClip(m, blend_names[k]) : -1;
        s_blend_w[k] = s_blend_prev[k] = 0;
    }
    s_vel_f = s_vel_s = s_lean = 0;
    s_blend_on = false;
    /* vida cheia = vida do perfil do personagem do jogador (100 se não houver personagem) */
    Combat_Init(s_has_player_char && m->profile.health ? (int32_t)m->profile.health : 100);
}

static uint32_t s_steps_played; /* passos tocados no jogo (autoteste STEPTEST) */

/* Quantos quadros de contato (passos) o clipe passa ao ir de before_frame até frame (com a volta do laço). */
static uint32_t StepsCrossed(const CharClip *cl, uint16_t before_frame, uint16_t frame) {
    uint32_t n = 0;
    for (uint32_t k = 0; k < cl->step_count; k++) {
        uint16_t s = cl->steps[k];
        if (frame >= before_frame ? (s > before_frame && s <= frame) : (s > before_frame || s <= frame)) n++;
    }
    return n;
}

/*
 * A mistura e a inclinação do quadro (item 52d): a velocidade e o giro que o controle pede, suavizados; os pesos; e as
 * camadas (want = o clipe que o jogo escolheu; fora de parado/andar/correr, ou numa cena, a mistura desliga).
 */
static void PlayerBlend_Update(uint32_t vblanks, int want) {
    uint32_t hz = VideoHz();
    bool moving = s_in_move && !s_in_aim && !Cutscene_Active() && !Interaction_MessageOpen();
    int32_t tf = 0, ts = 0, turn_ups = 0;
    if (moving) {
        /* as mesmas velocidades do ProcessPlayerInput */
        int32_t fwd = s_input.forward, side = s_input.side;
        int32_t ups = s_in_run ? BlendRunUps() : BlendWalkUps();
        if (fwd < 0 || (fwd == 0 && side != 0)) ups = BlendWalkUps() < BLEND_SLOW_UPS ? BlendWalkUps() : BLEND_SLOW_UPS;
        tf = (fwd * ups) >> 12;
        ts = (side * ups) >> 12;
        turn_ups = (s_input.turn * 16 * (int32_t)hz) >> 12; /* 1/4096 de volta por segundo, + = para a direita */
    }
    /* R14 (03/11): girando no lugar (o controle de tanque, sem andar), a mistura recebe 40% da velocidade do andar: a
     * personagem dá passos curtos enquanto vira, em vez de girar com os pés parados deslizando no chão. Só os pesos dos
     * clipes mudam; o corpo não sai do lugar */
    if (tf == 0 && ts == 0 && s_input.turn != 0 && !s_in_aim && !s_in_air && !Cutscene_Active() && !Interaction_MessageOpen() &&
        s_game_state == GAME_STATE_PLAYING && !SceneManager_IsInputLocked())
        tf = BlendWalkUps() * 2 / 5;
    int32_t lean_target = moving && !s_in_air ? Blend_LeanTarget((tf < 0 ? -tf : tf) * 64, turn_ups) : 0; /* unidades/s -> fix16 m/s */
    for (uint32_t i = 0; i < vblanks && i < 60u; i++) {
        s_vel_f = Blend_LeanStep(s_vel_f, tf); /* a mesma suavização: 1/8 por quadro, chega exato */
        s_vel_s = Blend_LeanStep(s_vel_s, ts);
        s_lean = Blend_LeanStep(s_lean, lean_target);
    }
    bool loco = s_has_player_char && (want == CLIP_PARADO || want == CLIP_ANDAR || want == CLIP_CORRER) && s_cut_clip < 0 &&
                s_blend_clip[BLEND_PARADO] >= 0 && s_blend_clip[BLEND_ANDAR] >= 0;
    if (!loco) {
        s_blend_on = false;
        for (int k = 0; k < BLEND_N; k++) s_blend_w[k] = s_blend_prev[k] = 0;
        return;
    }
    Blend_Weights(s_vel_f, s_vel_s, BlendWalkUps(), BlendRunUps(), s_blend_clip[BLEND_CORRER] >= 0, s_blend_clip[BLEND_LADO_ESQ] >= 0,
                  s_blend_clip[BLEND_LADO_DIR] >= 0, s_blend_w);
    const CharModel *m = s_player_char.model;
    int main_k = -1;
    for (int k = 0; k < BLEND_N && main_k < 0; k++)
        if (s_blend_clip[k] == s_player_char.clip) main_k = k;
    const CharClip *mc = s_player_char.clip >= 0 ? &m->clips[s_player_char.clip] : NULL;
    for (int k = 0; k < BLEND_N; k++) {
        if (s_blend_w[k] == 0 || s_blend_clip[k] < 0) {
            s_blend_prev[k] = 0;
            continue;
        }
        CharInstance *l = &s_blend_layer[k];
        if (k == main_k) {
            *l = s_player_char; /* o clipe escolhido: a própria instância (os passos tocam nela) */
        } else if (s_blend_prev[k] == 0) {
            /* a camada entra na mesma fase do passo do clipe escolhido */
            Character_Init(l, m);
            Character_Play(l, s_blend_clip[k], 1);
            const CharClip *cl = &m->clips[s_blend_clip[k]];
            if (mc && mc->frame_count > 0) l->frame = (uint16_t)((uint32_t)s_player_char.frame * cl->frame_count / mc->frame_count);
            l->hz = (uint16_t)hz;
        } else {
            Character_Advance(l, vblanks, hz);
        }
        s_blend_prev[k] = s_blend_w[k];
    }
    s_blend_on = !(main_k >= 0 && s_blend_w[main_k] == 4096);
}

/* As camadas do desenho: as 2 mais pesadas, a mais pesada primeiro (a base da mistura), com os pesos somando 4096 de
 * novo. A 3ª camada (só andando na diagonal com o clipe do lado, e leve) custaria 3 linhas a mais por quadro no PS1
 * (BLENDTEST: 1 camada 3 linhas, 3 camadas 10, medido no DuckStation). Devolve quantas. */
static int PlayerBlend_Layers(const CharInstance **layers, int32_t *w) {
    int n = 0;
    for (int k = 0; k < BLEND_N; k++) {
        if (s_blend_w[k] <= 0 || s_blend_clip[k] < 0) continue;
        layers[n] = &s_blend_layer[k];
        w[n] = s_blend_w[k];
        if (w[n] > w[0]) {
            const CharInstance *tl = layers[0];
            int32_t tw = w[0];
            layers[0] = layers[n];
            w[0] = w[n];
            layers[n] = tl;
            w[n] = tw;
        }
        n++;
    }
    if (n > 2) {
        /* a 2ª mais pesada vai para o lugar 1; as outras saem e o peso delas fica com a base */
        int j = 1;
        for (int i = 2; i < n; i++)
            if (w[i] > w[j]) j = i;
        layers[1] = layers[j];
        w[1] = w[j];
        n = 2;
        w[0] = 4096 - w[1];
    }
    return n;
}

/* 25/10: a arma presa a um item e a munição (g_GameFlow.weapon_item / ammo_item; 0 = sem a regra) */
static bool Weapon_ReadyFor(uint32_t item) {
    return item == 0 || Interaction_Has(item);
}

static bool Weapon_Ready(void) { return Weapon_ReadyFor(g_GameFlow.weapon_item); }

/* um tiro saiu: gasta 1 bala do item a; sem bala, o tiro não sai (false) e o clique seco toca (sem o som, nada) */
static bool Weapon_SpendFrom(uint32_t a) {
    if (a == 0) return true;
    if (Inventory_Remove(a, 1u) == 0u) {
        Sound_Play("VAZIO");
        return false;
    }
    if (Inventory_Count(a) == 0u) Interaction_SetItems(Interaction_Items() & ~(1u << (a - 1u))); /* acabou: se_item diz que não tem */
    return true;
}

static bool Weapon_Spend(void) { return Weapon_SpendFrom(g_GameFlow.ammo_item); }

/*
 * Escolhe o clipe pelo que o jogador está fazendo e avança o tempo. Devolve true no quadro em que um disparo
 * começa (o tiro sai uma vez por clipe "atirar"). Morrer e ser atingido mandam mais que a entrada.
 */
static bool PlayerCharacter_Update(uint32_t vblanks) {
    static bool s_was_reacting, s_was_dead;
    bool fired = false;
#ifdef PS1_SELFTEST_GAMEPLAY
    if (s_has_player_char && s_force_clip >= 0) {
        /* esteira: o clipe fixo vale mesmo se um inimigo acertar o jogador (a imagem e o CHARDRAW ficam estáveis) */
        Character_Play(&s_player_char, s_player_clips[s_force_clip], 0);
        Character_Advance(&s_player_char, vblanks, VideoHz());
        PlayerBlend_Update(vblanks, -1);
        return false;
    }
#endif
    if (!s_has_player_char) {
        /* sem personagem ainda dá para atirar: um disparo a cada vez que o botão é apertado */
        static bool s_fire_held;
        fired = s_in_fire && !s_fire_held;
        s_fire_held = s_in_fire;
        return fired;
    }
    if (Combat_PlayerDead()) {
        if (!s_was_dead) Shake_Add(4096); /* o tremor do golpe que mata */
        s_was_dead = true;
        Character_Play(&s_player_char, s_player_clips[CLIP_MORRER], 0);
        Character_Advance(&s_player_char, vblanks, VideoHz());
        PlayerBlend_Update(vblanks, -1);
        return false;
    }
    s_was_dead = false;
    if (Combat_PlayerReacting()) {
        if (!s_was_reacting) Shake_Add(2458); /* o tremor do golpe: 0,6 de trauma */
        Character_Play(&s_player_char, s_player_clips[CLIP_ATINGIDO], !s_was_reacting);
        s_was_reacting = true;
        Character_Advance(&s_player_char, vblanks, VideoHz());
        PlayerBlend_Update(vblanks, -1);
        return false;
    }
    s_was_reacting = false;
    if (s_cut_clip >= CUT_CLIP_FILME) {
        /* o filme da aba Filme 3D (item 54d): o clipe f3d_nome do jogador, achado pelo nome, do começo ao fim (sem laço);
         * o clipe tem 30 poses por segundo e anda pelos quadros de vídeo: 1 pose a cada 2 VSyncs, a grade de 29,97 */
        uint32_t k = (uint32_t)(s_cut_clip - CUT_CLIP_FILME);
        int f = k < g_CutsceneFilmCount ? Character_FindClip(s_player_char.model, g_CutsceneFilms[k]) : -1;
        if (f >= 0) {
            Character_Play(&s_player_char, f, 0);
            Character_Advance(&s_player_char, vblanks, VideoHz());
            PlayerBlend_Update(vblanks, -1);
            return false;
        }
        s_cut_clip = CLIP_PARADO; /* o build sem o clipe do filme: o jogador fica parado */
    }
    int want = s_cut_clip >= 0 ? s_cut_clip : WantedClip(s_in_move, s_in_run, s_in_aim, s_in_fire);
    if (s_cut_clip < 0 && Combat_SyncActive()) want = Combat_SyncPlayerHit() ? CLIP_ATINGIDO : CLIP_ATIRAR; /* Bloco 2 */
    /* no ar (pulo ou queda), sem mirar: o clipe "pular", se o personagem tiver (senão, o de sempre) */
    if (s_in_air && s_cut_clip < 0 && !s_in_aim && s_player_clips[CLIP_PULAR] >= 0) want = CLIP_PULAR;
#ifdef PS1_SELFTEST_GAMEPLAY
    if (s_force_clip >= 0) want = s_force_clip;
#endif
    int clip = s_player_clips[want] >= 0 ? s_player_clips[want] : s_player_clips[CLIP_PARADO];
    /* atirar segurando o botão: recomeça o disparo quando o anterior acaba; cada começo é um tiro */
    int before_clip = s_player_char.clip;
    bool restart = (want == CLIP_ATIRAR && s_player_char.finished) || (want == CLIP_PULAR && s_jump_start);
    s_jump_start = false;
    Character_Play(&s_player_char, clip, restart);
    fired = want == CLIP_ATIRAR && (restart || before_clip != s_player_char.clip) && s_cut_clip < 0; /* na cena, a pose não dispara */
    uint16_t before_frame = s_player_char.frame;
    Character_Advance(&s_player_char, vblanks, VideoHz());
    if ((want == CLIP_ANDAR || want == CLIP_CORRER) && s_player_char.clip >= 0) {
        /* contato dos pés: os quadros que o Studio achou na animação (o pé mais baixo troca); toca o passo quando o
         * quadro atual passa por um deles (com a volta do laço) */
        const CharClip *cl = &s_player_char.model->clips[s_player_char.clip];
        if (StepsCrossed(cl, before_frame, s_player_char.frame) > 0) {
            Sound_Play(StepSound(want == CLIP_CORRER));
            s_steps_played++;
        }
    }
    PlayerBlend_Update(vblanks, want);
    return fired;
}


/*
 * WEAPONTEST (25/10): a arma presa a um item e a munição contada (as regras do game_flow, com os itens 15 e 16 de teste):
 * sem o item não mira; com ele, sim; 2 balas dão 2 tiros e o 3º não sai; acabou, o item some dos itens (se_item);
 * sem item de munição, o tiro sempre sai. Os itens do jogo voltam como estavam.
 */
static const char *const *EndingLinesFor(uint32_t choice, uint32_t *n); /* (lá embaixo, perto do RenderEnding) */
static uint32_t EndingScrollFrames(void);


#if defined(PS1_SELFTEST_GAMEPLAY) || defined(PS1_SELFTEST_MC)
#endif

#if defined(PS1_SELFTEST_GAMEPLAY) || defined(PS1_SELFTEST_MC)

#endif

#ifdef PS1_SELFTEST_GAMEPLAY
#endif


static uint32_t FirstRoomId(void) {
    return g_WorldRoomCount > 0 ? g_WorldRooms[0].id : 0;
}

/* Sala do Novo jogo: a do roteiro (game_flow.json, Game Director > Estrutura do jogo), ou a primeira do rooms.json */
static uint32_t StartRoomId(void) {
    for (uint32_t i = 0; i < g_WorldRoomCount; i++) {
        if (g_GameFlow.start_room != 0 && g_WorldRooms[i].id == g_GameFlow.start_room) return g_GameFlow.start_room;
    }
    return FirstRoomId();
}


/* lanterna do jogador (roteiro): ligada agora? Na mão, 1,25 m acima dos pés (World.Flashlight.HandHeight) */
static bool s_flash_on;

/*
 * H3 (11/11/2026): o índice de tensão no jogo (só com o "tensao" ligado no game_flow.json). A escuridão pela luz ambiente
 * da sala (a lanterna acesa corta pela metade), a vida, os inimigos que perseguem a até 8 m e o tempo desde a última sala
 * sem inimigos. O índice segura a camada de tensão da música (e o coração no controle que ela liga); acima de 70, se o
 * jogo quiser, a câmera inclina e a mira treme.
 */
static uint32_t s_pti, s_pti_longe_ms;
static int32_t Pti_Update(const RoomDefinition *room, int32_t px, int32_t pz, uint32_t ms) {
    if (!g_GameFlow.pti_on || !room) {
        s_pti = 0;
        return 0;
    }
    if (room->enemy_count == 0) s_pti_longe_ms = 0; /* a sala segura */
    else if (s_pti_longe_ms < 3600000u) s_pti_longe_ms += ms;
    uint32_t claro = ((uint32_t)room->light.ambient[0] + room->light.ambient[1] + room->light.ambient[2]) * 100u / (3u * 4096u);
    uint32_t escuro = claro >= 100u ? 0u : 100u - claro;
    if (s_flash_on) escuro /= 2u;
    int32_t vmax = Combat_PlayerMaxHealth();
    uint32_t vida = vmax > 0 ? (uint32_t)(Combat_PlayerHealth() * 100 / vmax) : 100u;
    const uint8_t pesos[4] = { g_GameFlow.pti_escuro, g_GameFlow.pti_vida, g_GameFlow.pti_inimigos, g_GameFlow.pti_longe };
    uint32_t alvo = Pti_Index(pesos, g_GameFlow.pti_longe_s, escuro, vida, Combat_ChasingNear(px, pz, 8 * 1024), s_pti_longe_ms);
    /* anda ~50 por segundo (sem pulos) */
    uint32_t passo = ms / 20u + 1u;
    if (s_pti < alvo) s_pti = s_pti + passo > alvo ? alvo : s_pti + passo;
    else if (s_pti > alvo) s_pti = s_pti < alvo + passo ? alvo : s_pti - passo;
    Music_TensionFloor(s_pti);
    RoomRender_SetTilt(g_GameFlow.pti_inclinar ? Pti_Tilt(s_pti) : 0);
    /* o tremor da mira: um giro pequeno da frente do tiro, até 2 graus em 100 */
    if (!g_GameFlow.pti_tremer || s_pti <= 70u) return 0;
    static uint32_t sorte = 777u;
    sorte = sorte * 1103515245u + 12345u;
    int32_t amp = (int32_t)(s_pti - 70u) * 23 / 30; /* 2 graus = 23 */
    return (int32_t)((sorte >> 16) % (uint32_t)(2 * amp + 1)) - amp;
}
#define FLASH_HAND_Y (-1280)


/*
 * Neblina em imagem da sala (rooms.json → fogImage; fog_layer.c): a camada é montada quando a sala muda e o vento anda
 * a cada quadro de vídeo. Vai no índice 3 da OT: por cima da cena, por baixo do HUD e das mensagens (índices 0 a 2).
 */
static FogLayer s_room_fog;
static FogLayer s_room_fogx[2]; /* item 61d: as camadas a mais (a mesma textura, outra mistura, cor e vento) */
static const RoomDefinition *s_room_fog_of;

static void RoomFog_Setup(const RoomDefinition *r) {
    s_room_fog_of = r;
    memset(&s_room_fog, 0, sizeof(s_room_fog));
    memset(s_room_fogx, 0, sizeof(s_room_fogx));
    if (!r || !r->fogimg_on) return;
    s_room_fog.active = true;
    s_room_fog.semi_transparent = true;
    s_room_fog.blend = (FogBlendMode)r->fogimg_blend;
    s_room_fog.tex_mode = 0; /* 4 bits */
    s_room_fog.tex_x = r->fogimg_tex_x;
    s_room_fog.tex_y = r->fogimg_tex_y;
    s_room_fog.clut = r->fogimg_clut;
    s_room_fog.tex_w = s_room_fog.tex_h = 64;
    s_room_fog.speed_u_q12 = r->fogimg_su;
    s_room_fog.speed_v_q12 = r->fogimg_sv;
    s_room_fog.r = r->fogimg_r;
    s_room_fog.g = r->fogimg_g;
    s_room_fog.b = r->fogimg_b;
    s_room_fog.w = SCREEN_W;
    s_room_fog.h = SCREEN_H;
    for (uint32_t k = 0; k < r->fogx_count && k < 2u; k++) {
        FogLayer *x = &s_room_fogx[k];
        *x = s_room_fog;
        x->blend = (FogBlendMode)r->fogx_blend[k];
        x->r = r->fogx_rgb[k][0];
        x->g = r->fogx_rgb[k][1];
        x->b = r->fogx_rgb[k][2];
        x->speed_u_q12 = r->fogx_su[k];
        x->speed_v_q12 = r->fogx_sv[k];
        x->u_q12 = (int32_t)(k + 1) * 23 * 4096; /* começa em outro lugar da textura: as camadas não se repetem juntas */
        x->v_q12 = (int32_t)(k + 1) * 11 * 4096;
    }
}

static void RoomFog_Draw(uint32_t *ot, uint8_t *pool, uint32_t *off, uint32_t vblanks) {
    const RoomDefinition *r = SceneManager_GetActiveRoom();
    if (r != s_room_fog_of) RoomFog_Setup(r);
    if (!s_room_fog.active) return;
    for (uint32_t i = 0; i < vblanks && i < 4u; i++) FogLayer_Update(&s_room_fog); /* o vento no tempo, não no quadro */
    uint8_t *end = FogLayer_Render(&s_room_fog, ot + 3, pool + *off, pool + PRIM_POOL_SIZE);
    if (end) *off = (uint32_t)(end - pool);
    /* item 61d: as camadas a mais por cima (cada uma no seu vento) */
    for (uint32_t k = 0; k < 2u; k++) {
        if (!s_room_fogx[k].active) continue;
        for (uint32_t i = 0; i < vblanks && i < 4u; i++) FogLayer_Update(&s_room_fogx[k]);
        end = FogLayer_Render(&s_room_fogx[k], ot + 3, pool + *off, pool + PRIM_POOL_SIZE);
        if (end) *off = (uint32_t)(end - pool);
    }
}

#ifdef PS1_SELFTEST_GAMEPLAY
#endif


/*
 * Atualização ao vivo: o Studio mandou uma versão nova (VIVO.TXT). Os scripts de eventos (EVENTOS.BIN) e a sala atual
 * (TMD e texturas, que a leitura do CD agora pega da pasta do PC) são recarregados, sem reiniciar o jogo.
 */
#ifdef PS1_HOTRELOAD
static uint8_t s_live_buf[24 * 1024] __attribute__((aligned(4)));

static int HotReload_Apply(void) {
    int scripts = 0;
    int n = HotReload_ReadFile("EVENTOS.BIN", s_live_buf, (int)sizeof(s_live_buf));
    if (n > 0) scripts = Script_LoadBlob(s_live_buf, (uint32_t)n);
    SceneArena *arena = SceneManager_GetActiveArena();
    int tris = RoomRender_Activate(SceneManager_GetActiveRoom(), arena->base_ptr, (uint32_t)arena->capacity);
    s_room_fog_of = NULL;
    printf("PS1ENGINE:HOTRELOAD versao %u: sala recarregada (%d tri), scripts %s\n", (unsigned)HotReload_Version(), tris,
           scripts ? "novos" : "os mesmos");
    return tris > 0;
}
#else
static int HotReload_Apply(void) { return 0; }
#endif

#if defined(PS1_HOTRELOAD) && defined(PS1_SELFTEST_GAMEPLAY)
#endif


/* a expressão pedida pelo script ("expressao", DT-312) vai para o rosto deste personagem (no jogo, o jogador) */
static void apply_script_expression_to(CharInstance *c) {
    const char *nome = Script_TakeExpression();
    if (!nome || !c || !c->model) return;
    int k = Character_FindExpression(c->model, nome);
    if (k < 0) {
        printf("PS1ENGINE:SCRIPT a expressao '%s' nao existe no rosto do jogador\n", nome);
        return;
    }
    Character_SetExpression(c, (uint8_t)k);
}

static void apply_script_expression(void) { apply_script_expression_to(s_has_player_char ? &s_player_char : NULL); }


/*
 * Item 59a: a porta sem tela de carregamento. Ao entrar numa sala, a sala do outro lado (a 1ª porta desse tipo) é lida
 * para a arena de reserva junto com as texturas dela e passa a ser desenhada pela abertura (RoomRender_SetLink). Quem
 * acabou de passar pela porta já tem a sala de lá na reserva (s_seam_known): ela é vista de volta sem ler o CD.
 */
static uint32_t s_seam_known_id, s_seam_known_bytes; /* a sala cujo TMD está no começo da arena de reserva */
static const PortalDefinition *s_seam_portal;          /* a porta desenhada pela abertura nesta sala */
static uint32_t s_seam_reads, s_seam_crossings;        /* leituras do CD e passagens (o autoteste olha) */

static void SeamlessPrepare(const RoomDefinition *room) {
    RoomRender_ClearLink();
    s_seam_portal = NULL;
    const PortalDefinition *p = NULL;
    for (uint32_t i = 0; room && i < room->portal_count && !p; i++)
        if (room->portals[i].transition_type == ROOM_TRANSITION_SEAMLESS) p = &room->portals[i];
    const RoomDefinition *b = p ? WorldRooms_GetRoom(p->target_room_id) : NULL;
    if (!b || !b->tmd_asset_name || b->cell_count != 0) {
        s_seam_known_id = 0;
        return;
    }
    SceneArena *staging = SceneManager_GetStagingArena();
    if (s_seam_known_id != b->id) {
        int n = Assets_ReadCdFile(b->tmd_asset_name, staging->base_ptr, (int)staging->capacity);
        if (n <= 0) {
            s_seam_known_id = 0;
            return;
        }
        s_seam_reads++;
        s_seam_known_id = b->id;
        s_seam_known_bytes = (uint32_t)n;
        for (uint32_t t = 0; t < b->texture_count; t++) {
            StandardTexture tex;
            memset(&tex, 0, sizeof(tex));
            Assets_LoadTimToVram(b->textures[t], &tex);
        }
    }
    staging->current_room_id = b->id;
    if (RoomRender_SetLink(b, staging->base_ptr, s_seam_known_bytes, &p->link_offset, p->opening)) s_seam_portal = p;
}

/* passou da metade da caixa da porta, para o lado da outra sala? (a direção vem do centro da sala até a abertura) */
static bool SeamlessCrossed(const RoomDefinition *room, const PortalDefinition *p, const SVECTOR *pos) {
    const SVECTOR *o = p->opening;
    bool along_x = o[0].vx == o[1].vx; /* a abertura de pé no plano x = constante */
    int32_t mid = along_x ? o[0].vx : o[0].vz;
    if (!room || room->aabb_count == 0) return false;
    const RoomAABB *bx = &room->aabbs[0];
    int32_t center = along_x ? (bx->min.vx + bx->max.vx) / 2 : (bx->min.vz + bx->max.vz) / 2;
    int32_t here = along_x ? pos->vx : pos->vz;
    return center <= mid ? here > mid : here < mid;
}

/* entra na sala do outro lado: a de lá já está na reserva; o jogador e a câmera mudam de origem pela porta */
static bool SeamlessCross(const PortalDefinition *p, fix16_t *x, fix16_t *y, fix16_t *z) {
    const RoomDefinition *a = SceneManager_GetActiveRoom();
    uint32_t a_bytes = RoomRender_RoomTmdBytes(), b_bytes = s_seam_known_bytes;
    if (!a || s_seam_known_id != p->target_room_id || !SceneManager_SeamlessEnter(p)) return false;
    *x -= UnitsToFix16(p->link_offset.vx);
    *y -= UnitsToFix16(p->link_offset.vy);
    *z -= UnitsToFix16(p->link_offset.vz);
    const RoomDefinition *b = SceneManager_GetActiveRoom();
    RoomRender_SetPreloaded(b->tmd_asset_name, SceneManager_GetActiveArena()->base_ptr, b_bytes);
    s_seam_known_id = a->id; /* a sala de cá ficou na reserva: vista de volta sem ler o CD */
    s_seam_known_bytes = a_bytes;
    RoomRender_ClearLink();
    CameraFollow_Reset();
    s_seam_crossings++;
    printf("PS1ENGINE:SEAMLESS passou da sala %u para a %u sem tela de carregamento" "\n", (unsigned)a->id, (unsigned)b->id);
    return true;
}

/*
 * Item 59b: o vizinho pela porta sem tela de carregamento mais perto do jogador. Uma sala com mais de uma porta dessas
 * mostra a mais perto; trocar de vizinho lê a sala de lá em segundo plano (o CD lê enquanto o jogo roda): o TMD, depois
 * cada textura, mandada à VRAM 16 linhas por quadro, e no fim a abertura passa a mostrar a sala nova. Durante a troca a
 * abertura não mostra nada (59c: a foto da sala). Uma porta comum espera a leitura terminar antes de trocar de sala (a
 * troca usa a mesma leitura do CD).
 */
enum { SEAMJOB_IDLE = 0, SEAMJOB_TMD, SEAMJOB_TIM, SEAMJOB_UPLOAD, SEAMJOB_LIT };
#define SEAM_LIT_PRIMS 64 /* a luz pronta da sala de lá: primitivas por quadro */
#define SEAM_SLICE_ROWS 16
static struct {
    uint8_t state;
    const PortalDefinition *p;
    const RoomDefinition *b;
    uint32_t tmd_bytes, tex, frames;
    uint8_t *tim;
    uint16_t row;
} s_job;
static uint16_t s_job_worst;  /* o quadro mais caro do trabalho em segundo plano (linhas; o autoteste olha) */
static uint32_t s_job_slices; /* pedaços de textura mandados à VRAM */

/* a porta sem tela de carregamento mais perto do jogador (pelo centro da abertura, no chão) */
static const PortalDefinition *SeamlessNearest(const RoomDefinition *room, const SVECTOR *pos) {
    const PortalDefinition *best = NULL;
    int32_t best_d = 0x7FFFFFFF;
    for (uint32_t i = 0; room && i < room->portal_count; i++) {
        const PortalDefinition *p = &room->portals[i];
        if (p->transition_type != ROOM_TRANSITION_SEAMLESS) continue;
        int32_t cx = (p->opening[0].vx + p->opening[2].vx) / 2, cz = (p->opening[0].vz + p->opening[2].vz) / 2;
        int32_t dx = (cx - pos->vx) >> 4, dz = (cz - pos->vz) >> 4;
        int32_t d = dx * dx + dz * dz;
        if (d < best_d) {
            best_d = d;
            best = p;
        }
    }
    return best;
}

/* para o trabalho (espera a leitura em andamento terminar): a reserva deixa de ter uma sala conhecida */
static void SeamlessJobAbort(void) {
    if (s_job.state == SEAMJOB_IDLE) return;
    while (CdStream_IsBusy()) CdStream_Update();
    s_job.state = SEAMJOB_IDLE;
    s_seam_known_id = 0;
}

/* um pedaço da textura lida para a VRAM (a paleta junto com o 1º); true = a textura acabou */
static bool SeamlessTimSlice(void) {
    /* AU3 (16/11/2026, PS1-A03-ERR-005): o cabeçalho pela conferência única (tim_check.h), dentro da metade da reserva
     * em que a TIM foi lida (antes só a palavra 0x10: um bloco maior que a leitura mandava lixo para a VRAM) */
    TimInfo ti;
    if (!Tim_Check(s_job.tim, (uint32_t)(SceneManager_GetStagingArena()->capacity / 2u), &ti)) return true;
    if (ti.has_clut && s_job.row == 0) {
        RECT cr = { ti.clut_x, ti.clut_y, ti.clut_w, ti.clut_h };
        LoadImage(&cr, ti.clut);
    }
    int16_t x = ti.pix_x, y = ti.pix_y, w = ti.pix_w, h = ti.pix_h;
    int16_t n = (int16_t)(h - s_job.row < SEAM_SLICE_ROWS ? h - s_job.row : SEAM_SLICE_ROWS);
    if (n > 0) {
        RECT r = { x, (int16_t)(y + s_job.row), w, n };
        LoadImage(&r, (const uint32_t *)((const uint8_t *)ti.pix + (uint32_t)s_job.row * (uint32_t)w * 2u));
        s_job_slices++;
        s_job.row = (uint16_t)(s_job.row + n);
    }
    return s_job.row >= h;
}

/* a próxima textura da sala de lá (ou, sem mais nenhuma, a abertura passa a mostrar a sala) */
static void SeamlessNextTim(void) {
    SceneArena *st = SceneManager_GetStagingArena();
    if (s_job.tex < s_job.b->texture_count) {
        s_job.tim = st->base_ptr + st->capacity / 2;
        s_job.state = CdStream_StartRead(s_job.b->textures[s_job.tex], s_job.tim, st->capacity / 2) ? SEAMJOB_TIM : SEAMJOB_IDLE;
        return;
    }
    /* a luz pronta da sala de lá vai em pedaços (SEAMJOB_LIT): montada de uma vez custava ~100 linhas num quadro */
    s_job.state = RoomRender_SetLinkStaged(s_job.b, st->base_ptr, s_job.tmd_bytes, &s_job.p->link_offset, s_job.p->opening) ? SEAMJOB_LIT
                                                                                                                           : SEAMJOB_IDLE;
}

/* a cada quadro de jogo: o vizinho da porta mais perto, trocado em segundo plano */
static void SeamlessUpdate(const RoomDefinition *room, const SVECTOR *pos) {
    uint16_t mark = Profiler_Mark();
    if (SceneManager_GetTransitionState() != TRANSITION_STATE_IDLE) return;
    if (s_job.state == SEAMJOB_IDLE) {
        const PortalDefinition *p = SeamlessNearest(room, pos);
        if (!p || p == s_seam_portal) return;
        const RoomDefinition *b = WorldRooms_GetRoom(p->target_room_id);
        if (!b || !b->tmd_asset_name || b->cell_count != 0) return;
        SceneArena *st = SceneManager_GetStagingArena();
        if (s_seam_known_id == b->id) { /* já está na reserva */
            if (RoomRender_SetLink(b, st->base_ptr, s_seam_known_bytes, &p->link_offset, p->opening)) s_seam_portal = p;
            return;
        }
        if (CdStream_IsBusy()) return;
        RoomRender_ClearLink();
        s_seam_portal = NULL;
        s_seam_known_id = 0;
        if (!CdStream_StartRead(b->tmd_asset_name, st->base_ptr, st->capacity / 2)) return;
        s_seam_reads++;
        s_job.state = SEAMJOB_TMD;
        s_job.p = p;
        s_job.b = b;
        s_job.frames = 0;
    } else {
        s_job.frames++;
        if (s_job.state == SEAMJOB_LIT) {
            if (RoomRender_LinkBuildStep(SEAM_LIT_PRIMS)) {
                s_seam_portal = s_job.p;
                s_job.state = SEAMJOB_IDLE;
            }
        } else if (s_job.state == SEAMJOB_UPLOAD) {
            if (SeamlessTimSlice()) {
                s_job.tex++;
                SeamlessNextTim();
            }
        } else {
            CdStream_Update();
            if (CdStream_IsBusy()) return;
            if (CdStream_GetState() != CD_STREAM_COMPLETED) { /* a leitura falhou: tenta de novo depois */
                s_job.state = SEAMJOB_IDLE;
                s_seam_known_id = 0;
                return;
            }
            if (s_job.state == SEAMJOB_TMD) {
                s_job.tmd_bytes = CdStream_GetBytesRead();
                s_seam_known_id = s_job.b->id;
                s_seam_known_bytes = s_job.tmd_bytes;
                s_job.tex = 0;
                SeamlessNextTim();
            } else {
                s_job.row = 0;
                s_job.state = SEAMJOB_UPLOAD;
            }
        }
    }
    uint16_t c = Profiler_GetRasterScanlines(mark);
    if (c > s_job_worst) s_job_worst = c;
}


/*
 * Item 59c: a sala de lá ou o fundo da abertura. A sala de lá só é desenhada pronta (lida e com a luz montada), com a
 * abertura antes do fim da neblina (além dela tudo é a cor da neblina) e com o quadro anterior dentro de 90% do
 * orçamento do alvo de FPS; senão vai o fundo da abertura (um polígono). Durante a leitura em segundo plano, o fundo
 * aparece na abertura da porta que está sendo lida.
 */
static uint32_t s_last_frame_lines; /* a CPU do último quadro (PresentFrame) */
static uint32_t s_seam_fills, s_seam_links; /* quadros com o fundo e com a sala (o autoteste olha) */

static uint32_t seam_budget(void) {
    return g_GameFlow.fps_target == 30 ? 2u * PROFILER_LINES_PER_FRAME_NTSC : PROFILER_LINES_PER_FRAME_NTSC;
}

/* a abertura além do fim da neblina? (a profundidade do centro dela na câmera) */
static bool SeamlessBeyondFog(const PortalDefinition *p) {
    int32_t far = Atmosphere_FogFar();
    if (far <= 0) return false;
    const MATRIX *v = RoomRender_View();
    int32_t cx = (p->opening[0].vx + p->opening[2].vx) / 2, cy = (p->opening[0].vy + p->opening[2].vy) / 2,
            cz = (p->opening[0].vz + p->opening[2].vz) / 2;
    int32_t z = ((v->m[2][0] * cx + v->m[2][1] * cy + v->m[2][2] * cz) >> 12) + v->t[2];
    return z > far;
}

static void SeamlessDrawOpening(uint32_t *ot, uint8_t *pool, uint32_t *off, int16_t dx, int16_t dy, int16_t w, int16_t h) {
    const PortalDefinition *p = s_seam_portal;
    if (p && RoomRender_LinkRoom()) {
        bool caro = s_last_frame_lines * 10u > seam_budget() * 9u;
        if (!caro && !SeamlessBeyondFog(p)) {
            RoomRender_DrawLink(ot, OT_LENGTH, pool, off, PRIM_POOL_SIZE, dx, dy, w, h);
            s_seam_links++;
            return;
        }
        if (RoomRender_DrawOpeningFill(ot, OT_LENGTH, pool, off, PRIM_POOL_SIZE, RoomRender_LinkRoom(), p->opening)) s_seam_fills++;
        return;
    }
    if (s_job.state != SEAMJOB_IDLE && s_job.p && s_job.b) /* lendo a sala de lá: o fundo na abertura dela */
        if (RoomRender_DrawOpeningFill(ot, OT_LENGTH, pool, off, PRIM_POOL_SIZE, s_job.b, s_job.p->opening)) s_seam_fills++;
}


/*
 * SCRIPTOBJTEST (22/10): os comandos esconder, mostrar, girar, apagar_luz e acender_luz do eventos.ps1s, do bytecode
 * até a sala. O "quando sinal 90" do jogo de referência esconde o "Bau" da sala 1, gira ele 90 graus em 30 quadros e
 * apaga a luz 2 da sala 3; o "quando sinal 91" mostra o baú e acende a luz. Confere:
 *   - o baú escondido sai do desenho (nem desenhado nem recortado) e a caixa de colisão dele deixa a linha passar;
 *   - o giro anda (a metade em 15 quadros) e chega exato em 90 graus (1024 de 4096), e a matriz da entidade muda;
 *   - a sala 3 entra com a luz 2 apagada (a máscara das luzes pontuais) e, acesa com a sala ativa, a luz pronta é refeita;
 *   - mostrar e acender voltam ao que era.
 * SKIP se o projeto não tem o "Bau" na sala 1 nem o "quando sinal 90".
 */
static bool s_door_model; /* a porta desta troca tem modelo: não desenha a porta de um quadrado */

/*
 * 07/11/2026: a travessia (o gancho, a tirolesa): o jogador voa em linha reta até o destino, subindo "arco" unidades no meio
 * do caminho (Y para baixo: subir é menos). t * (f - t) vai a f * f / 4 no meio, então "u" vai de 0 a 4096; com f até 600, a
 * conta cabe em 32 bits.
 */
static struct {
    bool on;
    int32_t x0, y0, z0, x1, y1, z1, arc;
    int32_t chega_x, chega_y, chega_z; /* em outra sala: o destino, nas coordenadas dela */
    uint32_t t, frames, room;
    const RoomDefinition *sala;        /* a sala em que o voo começou: mudou, o voo acaba */
} s_trav;
#ifdef PS1_SELFTEST_GAMEPLAY
static int s_trav_teste;     /* TRAVESSIAJOGO: 0 esperando, 1 voando no laço de verdade, 2 acabou */
static int32_t s_trav_pico;  /* o ponto mais alto do voo (Y para baixo: o menor) */
#endif

static void Travessia_Ponto(int32_t x0, int32_t y0, int32_t z0, int32_t x1, int32_t y1, int32_t z1, int32_t arc, uint32_t t, uint32_t f,
                            int32_t *x, int32_t *y, int32_t *z) {
    if (t >= f) {
        *x = x1;
        *y = y1;
        *z = z1;
        return;
    }
    int32_t it = (int32_t)t, nf = (int32_t)f;
    int32_t u = it * (nf - it) * 4 / nf * 4096 / nf;
    *x = x0 + (x1 - x0) * it / nf;
    *y = y0 + (y1 - y0) * it / nf - ((arc * u) >> 12);
    *z = z0 + (z1 - z0) * it / nf;
}

/* 07/11/2026: o modelo da porta gira na duração da animação da porta (1024 / 32 = 32 vblanks); na volta ela já está aberta e
 * não gira de novo. true = esta porta tem modelo. */
static bool Porta_GiraModelo(const RoomDefinition *from, const PortalDefinition *portal) {
    if (!from || !portal->door_hash || portal->transition_type != ROOM_TRANSITION_DOOR_ANIM) return false;
    int porta = RoomState_FindEntity(from, portal->door_hash);
    if (porta < 0) return false;
    if (RoomState_Angle(from->id, (uint32_t)porta) == 0) RoomState_Spin(from->id, (uint32_t)porta, portal->door_degrees, 32u);
    return true;
}


#ifdef PS1_SELFTEST_GAMEPLAY
#endif


#ifdef PS1_SELFTEST_CAPTURA
#endif


#ifdef PS1_SELFTEST_GAMEPLAY

/* volta a sala ativa e a atmosfera limpa (a do jogo é aplicada depois dos autotestes) */
static void selftest_back_to_active_room(void) {
    SceneArena *arena = SceneManager_GetActiveArena();
    RoomRender_Activate(SceneManager_GetActiveRoom(), arena->base_ptr, (uint32_t)arena->capacity);
    Atmosphere_Apply(ATMOSPHERE_CLEAR);
}

/*
 * ARENATEST (G3, 11/11/2026): a longevidade da memória. 100 ativações de sala seguidas, passando por todas as salas do jogo
 * na arena de reserva (a mesma leitura do CD e a mesma montagem de uma troca de verdade), conferem que nada vaza nem cresce:
 * cada sala ocupa sempre os mesmos bytes da arena e carrega os mesmos triângulos que na 1a vez, e a pilha livre não muda.
 * A arena é de crescimento simples, zerada a cada sala (SceneArena_Reset): a fragmentação não existe por construção; o teste
 * prova que as tabelas fixas (as vagas das células, as texturas, a luz pronta) também voltam ao mesmo lugar.
 */
/* 100 na rodada principal do gate (PS1_ARENATEST_LONGO); 12 nas rodadas de prazo curto (o editor de personagem), que ainda
 * passam 3 vezes por cada sala */
#ifdef PS1_ARENATEST_LONGO
#define ARENA_TROCAS 100
#else
#define ARENA_TROCAS 12
#endif
#define ARENA_SALAS_MAX 32

/*
 * A regra de FPS do PS1 (22/10): o orçamento do quadro vem do alvo do roteiro (game_flow.json "framesPerSecond": 60 = 263
 * linhas de varredura do NTSC, 30 = 526) e o robô mede o quadro inteiro em cada ponto: a sala (CPU e GPU, room_frame)
 * mais o jogador em pé no ponto, os inimigos da sala nos lugares deles e a barra de vida (a CPU montando as primitivas;
 * a GPU deles é pequena perto da sala). Antes só a sala contava e o jogo de referência passava com 241 linhas medindo
 * 375 no quadro de verdade.
 */
static uint32_t robo_budget(void) {
    uint32_t hw = g_GameFlow.fps_target == 30 ? 2u * PROFILER_LINES_PER_FRAME_NTSC : PROFILER_LINES_PER_FRAME_NTSC;
    /* P4 (30/10): o jogo pode declarar um orçamento mais apertado (certificacao.json, "linhas_quadro"): a folga dele */
    if (&g_OrcamentoLinhas && g_OrcamentoLinhas > 0 && g_OrcamentoLinhas < hw) return g_OrcamentoLinhas;
    return hw;
}

#define ROBO_MAX_ENEMIES 8
static CharInstance s_robo_enemy[ROBO_MAX_ENEMIES];
static uint32_t s_robo_enemy_count;
static CharInstance s_robo_player; /* o robô roda antes do PlayerCharacter_Init: o jogador dele é uma instância própria */
static int s_robo_has_player = -1;

/* os inimigos da sala (os modelos carregados uma vez por sala) */
static void robo_prepare_chars(const RoomDefinition *room) {
    if (s_robo_has_player < 0) {
        const CharModel *pm = PlayerCharacter_Model();
        s_robo_has_player = pm && pm->part_count > 0 && Character_Require(pm);
        Character_Init(&s_robo_player, s_robo_has_player ? pm : NULL);
    }
    s_robo_enemy_count = 0;
    for (uint32_t e = 0; room->enemies && e < room->enemy_count && s_robo_enemy_count < ROBO_MAX_ENEMIES; e++) {
        const CharModel *m = Character_Find(room->enemies[e].character);
        if (!m || !Character_Require(m)) continue;
        Character_Init(&s_robo_enemy[s_robo_enemy_count++], m);
    }
}

/* a sala pela câmera dela: as linhas da CPU (montar a lista) e as da GPU (desenhar a lista), medidas separadas */
static void robo_room_lines(uint16_t *cpu, uint16_t *gpu) {
    uint32_t off = 0;
    ClearOTagR(s_ot[0], OT_LENGTH);
    RoomRender_Draw(s_ot[0], OT_LENGTH, s_prim_pool[0], &off, PRIM_POOL_SIZE); /* aquecimento da cache */
    ClearOTagR(s_ot[0], OT_LENGTH);
    off = 0;
    DRAWENV env = s_draw_env[0];
    env.isbg = 1;
    setRGB0(&env, 0, 0, 0);
    DrawSync(0);
    uint16_t mark = Profiler_Mark();
    RoomRender_Draw(s_ot[0], OT_LENGTH, s_prim_pool[0], &off, PRIM_POOL_SIZE);
    *cpu = Profiler_GetRasterScanlines(mark);
    DrawOTagEnv(s_ot[0] + (OT_LENGTH - 1), &env);
    DrawSync(0);
    *gpu = (uint16_t)(Profiler_GetRasterScanlines(mark) - *cpu);
}

/* o jogador no ponto, os inimigos e os NPCs da sala que a câmera vê e a barra de vida, pela câmera da sala: a CPU e a GPU */
static void robo_chars_lines(const RoomDefinition *room, int32_t x, int32_t foot, int32_t z, uint16_t *cpu, uint16_t *gpu) {
    uint32_t off = 0;
    ClearOTagR(s_ot[0], OT_LENGTH);
    DrawSync(0);
    uint16_t mark = Profiler_Mark();
    if (s_robo_has_player > 0) {
        MATRIX w = { { { 4096, 0, 0 }, { 0, 4096, 0 }, { 0, 0, 4096 } }, { x, foot, z } };
        Character_DrawShadow(x, foot, z, CHAR_SHADOW_RADIUS, RoomRender_View(), s_ot[0], OT_LENGTH, s_prim_pool[0], &off, PRIM_POOL_SIZE);
        Character_Draw(&s_robo_player, &w, RoomRender_View(), s_ot[0], OT_LENGTH, s_prim_pool[0], &off, PRIM_POOL_SIZE);
    }
    uint32_t k = 0;
    for (uint32_t e = 0; room->enemies && e < room->enemy_count && k < s_robo_enemy_count; e++) {
        const RoomEnemy *re = &room->enemies[e];
        if (!Character_Find(re->character)) continue;
        k++;
        /* o mesmo corte do Combat_DrawEnemies: fora da câmera nem passa pela GTE */
        if (!RoomRender_SphereVisible(RoomRender_View(), re->position.vx, re->position.vy - 768, re->position.vz, COMBAT_CHAR_CULL_RADIUS)) {
            continue;
        }
        int16_t fx = re->facing_x, fz = re->facing_z;
        MATRIX w = { { { fz, 0, fx }, { 0, 4096, 0 }, { (int16_t)-fx, 0, fz } }, { re->position.vx, re->position.vy, re->position.vz } };
        int32_t chao = 0;
        if (!Collision_GroundY(room, re->position.vx, re->position.vz, re->position.vy, &chao)) chao = 0;
        Character_DrawShadow(re->position.vx, chao, re->position.vz, CHAR_SHADOW_RADIUS, RoomRender_View(), s_ot[0], OT_LENGTH, s_prim_pool[0], &off,
                             PRIM_POOL_SIZE);
        Character_Draw(&s_robo_enemy[k - 1], &w, RoomRender_View(), s_ot[0], OT_LENGTH, s_prim_pool[0], &off, PRIM_POOL_SIZE);
    }
    /* R8 (01/11): os NPCs da sala também (o Arthur na chegada da estrada): a sala põe os dela, sem andar (0 quadros) */
    Npc_Update(room, x, z, 0u, 60u);
    Npc_Draw(s_ot[0], OT_LENGTH, s_prim_pool[0], &off, PRIM_POOL_SIZE);
    HUD_Draw(s_ot[0], s_prim_pool[0], &off, PRIM_POOL_SIZE);
    *cpu = Profiler_GetRasterScanlines(mark);
    DrawOTag(s_ot[0] + (OT_LENGTH - 1));
    DrawSync(0);
    *gpu = (uint16_t)(Profiler_GetRasterScanlines(mark) - *cpu);
}

/*
 * ROBOTEST (item 52a): o robô de QA anda sozinho por todas as salas, com a mesma colisão do jogo (Collision_Resolve e
 * Collision_StepY, os passos do PlayerPhysics a 4 m/s), e anota cada ponto:
 *   PS1ENGINE:ROBO sala=<id> x=<u> z=<u> linhas=<linhas do quadro> falhas=<n> [motivos]
 * Em cada ponto da grade da sala (os limites do rooms.json), anda 1 m para os 4 lados e confere a cada passo: não
 * atravessou nenhuma caixa (o segmento do passo não corta a caixa), não ficou dentro de uma (mais perto que o raio) e não
 * saiu dos limites da sala ("caiu do mapa"). As linhas: a sala desenhada pela câmera dela com o foco no ponto (as
 * células de perto carregadas), a CPU e a GPU. Os spawns dos inimigos (dentro da sala e fora das caixas) e as interações
 * e portas (alguém consegue ficar dentro da caixa delas) também. Antes, o detector: numa sala de teste com uma parede
 * fina, andando ele não acusa nada e um salto por cima dela é acusado. O Studio desenha o mapa de calor dessas linhas.
 */
#define ROBO_PASSO 68 /* 4 m/s a 60 quadros por segundo, em unidades (1 m = 1024) */
static bool robo_solid(const RoomCollider *b, int32_t foot_y) {
    if (b->item_id) return false; /* a caixa de um item some quando ele é pego: não conta */
    if (b->y1 < foot_y - 1843 || b->y0 > foot_y) return false;
    if ((b->flags & COLLIDER_PISO) && b->y0 >= foot_y - STEP_UP) return false;
    return true;
}

/* o centro está mais perto que o raio de alguma caixa sólida (folga de 4 unidades, os arredondamentos da conta)? */
static bool robo_inside(const RoomDefinition *room, int32_t x, int32_t z, int32_t foot_y) {
    for (uint32_t i = 0; i < room->collider_count; i++) {
        const RoomCollider *b = &room->colliders[i];
        if (!robo_solid(b, foot_y)) continue;
        int32_t cx = x < b->x0 ? b->x0 : (x > b->x1 ? b->x1 : x), cz = z < b->z0 ? b->z0 : (z > b->z1 ? b->z1 : z);
        int32_t dx = x - cx, dz = z - cz, r = COLLISION_RADIUS - 4;
        if (dx * dx + dz * dz < r * r) return true;
    }
    return false;
}

/* o segmento (x0, z0) -> (x1, z1) corta o miolo de alguma caixa sólida? (as faixas, 1 unidade para dentro) */
static bool robo_crossed(const RoomDefinition *room, int32_t x0, int32_t z0, int32_t x1, int32_t z1, int32_t foot_y) {
    for (uint32_t i = 0; i < room->collider_count; i++) {
        const RoomCollider *b = &room->colliders[i];
        if (!robo_solid(b, foot_y)) continue;
        int32_t bx0 = b->x0 + 1, bx1 = b->x1 - 1, bz0 = b->z0 + 1, bz1 = b->z1 - 1;
        if (bx0 >= bx1 || bz0 >= bz1) continue;
        /* t em 1/1024 do passo */
        int32_t t0 = 0, t1 = 1024, d[2] = { x1 - x0, z1 - z0 }, p[2] = { x0, z0 }, lo[2] = { bx0, bz0 }, hi[2] = { bx1, bz1 };
        bool hit = true;
        for (int e = 0; e < 2 && hit; e++) {
            if (d[e] == 0) {
                if (p[e] < lo[e] || p[e] > hi[e]) hit = false;
                continue;
            }
            int32_t u = (lo[e] - p[e]) * 1024 / d[e], v = (hi[e] - p[e]) * 1024 / d[e];
            if (u > v) { int32_t t = u; u = v; v = t; }
            if (u > t0) t0 = u;
            if (v < t1) t1 = v;
            if (t0 > t1) hit = false;
        }
        if (hit) return true;
    }
    return false;
}

/* alguém de pé cabe em algum ponto da caixa (5 x 5 pontos no chão)? */
static bool robo_reachable(const RoomDefinition *room, const RoomAABB *box, int32_t foot_y) {
    for (int i = 0; i < 5; i++)
        for (int k = 0; k < 5; k++) {
            int32_t x = box->min.vx + (box->max.vx - box->min.vx) * i / 4, z = box->min.vz + (box->max.vz - box->min.vz) * k / 4;
            if (!robo_inside(room, x, z, foot_y)) return true;
        }
    return false;
}

/* anda n passos de (x, z) na direção (dx, dz) pela colisão do jogo; devolve os motivos (bits): 1 atravessou, 2 dentro,
 * 4 saiu da sala */
static uint32_t robo_walk(const RoomDefinition *room, int32_t x, int32_t z, int32_t y, int32_t dx, int32_t dz, int n, const RoomAABB *lim) {
    uint32_t bad = 0;
    int32_t fall = 0, rest = y;
    for (int s = 0; s < n; s++) {
        int32_t px = x, pz = z;
        x += dx;
        z += dz;
        Collision_KeepInRoom(room, &x, &z); /* o mesmo passo do PlayerPhysics */
        Collision_Resolve(room, &x, &z, y, COLLISION_RADIUS);
        if (Collision_Penetra(room, x, z, y, COLLISION_RADIUS) && !Collision_Penetra(room, px, pz, y, COLLISION_RADIUS)) {
            x = px; /* DT-414: não cabe no vão, fica onde estava */
            z = pz;
        }
        Collision_StepY(room, x, z, &y, &fall, rest);
        if (fall == 0) rest = y;
        if (robo_crossed(room, px, pz, x, z, y)) bad |= 1u;
        if (robo_inside(room, x, z, y)) bad |= 2u;
        if (lim && (x < lim->min.vx - COLLISION_RADIUS || x > lim->max.vx + COLLISION_RADIUS || z < lim->min.vz - COLLISION_RADIUS ||
                    z > lim->max.vz + COLLISION_RADIUS))
            bad |= 4u;
    }
    return bad;
}

/* o robô em todas as salas (ROBOTEST) ou, no gate rápido (PS1_SELFTEST_SALA), numa sala só (so_sala = o id) e com a
 * lanterna: cada ponto mede também o quadro com ela acesa na mão, apontando para onde a câmera da sala olha */
static void Ps1_RoboSalas(uint32_t so_sala, int com_lanterna);

static void Ps1_RoboSalas(uint32_t so_sala, int com_lanterna) {
    /* o detector: uma parede fina (10 cm) de 2 m; andando contra ela não acusa nada; o salto de 30 cm por cima, acusa */
    static const RoomCollider wall = { 1024, -1024, 1126, 1024, -1843, 0, 0, 0 };
    static RoomDefinition wall_room;
    wall_room.collider_count = 1;
    wall_room.colliders = &wall;
    uint32_t walk_bad = robo_walk(&wall_room, 0, 0, 0, ROBO_PASSO, 0, 40, NULL);
    bool sees_jump = robo_crossed(&wall_room, 1000, 0, 1200, 0, 0), sees_inside = robo_inside(&wall_room, 1070, 0, 0);
    /* DT-414: o vão de 41 cm entre a parede (começa 15 cm acima do chão) e um móvel, da sala 1 da CasaFechada: o
     * jogador (51 cm) não passa e não fica dentro de nada */
    static const RoomCollider gap[2] = { { -4301, 4096, -922, 4301, -1843, -154, 0, 0 }, { -3482, 2867, -3277, 3686, -1024, -154, 0, 0 } };
    static RoomDefinition gap_room;
    gap_room.collider_count = 2;
    gap_room.colliders = gap;
    uint32_t gap_bad = robo_walk(&gap_room, -2304, 3840, 0, -ROBO_PASSO, 0, 15, NULL);
    if (gap_bad) printf("PS1ENGINE:ROBO vao_estreito falhas=%u\n", (unsigned)gap_bad);
    bool detector = walk_bad == 0 && gap_bad == 0 && sees_jump && sees_inside;

    SceneArena *spare = SceneManager_GetStagingArena();
    uint32_t rooms = 0, points = 0, skipped = 0, fails = 0, worst = 0, spawns = 0, inters = 0, doors = 0;
    static const int32_t dirs[4][2] = { { ROBO_PASSO, 0 }, { -ROBO_PASSO, 0 }, { 0, ROBO_PASSO }, { 0, -ROBO_PASSO } };
    for (uint32_t i = 0; i < g_WorldRoomCount; i++) {
        const RoomDefinition *room = &g_WorldRooms[i];
        if (so_sala && room->id != so_sala) continue;
        if (!room->aabbs || room->aabb_count == 0) continue;
        const RoomAABB *lim = &room->aabbs[0];
        int32_t w = lim->max.vx - lim->min.vx, d = lim->max.vz - lim->min.vz;
        if (w <= 2 * COLLISION_RADIUS || d <= 2 * COLLISION_RADIUS) continue;
        /* a grade: passo de 1,5 m, até 7 x 7 pontos por sala (salas grandes ficam com o passo maior) */
        int32_t step = 1536;
        while ((w / step + 1) * (d / step + 1) > 49) step += 512;
        RoomRender_SetFocus(lim->min.vx + w / 2, 0, lim->min.vz + d / 2);
        if (RoomRender_Activate(room, spare->base_ptr, (uint32_t)spare->capacity) < 0) {
            printf("PS1ENGINE:ROBO sala=%u nao carregou\n", (unsigned)room->id);
            fails++;
            continue;
        }
        Atmosphere_ApplyWithFogColor((AtmospherePreset)room->atmosphere, room->fog_near, room->fog_far, room->fog_color);
        rooms++;
        robo_prepare_chars(room);
        int32_t foot = 0;
        for (int32_t z = lim->min.vz + COLLISION_RADIUS; z <= lim->max.vz - COLLISION_RADIUS; z += step) {
            for (int32_t x = lim->min.vx + COLLISION_RADIUS; x <= lim->max.vx - COLLISION_RADIUS; x += step) {
                if (robo_inside(room, x, z, foot)) {
                    skipped++; /* o ponto da grade caiu dentro de um objeto: não é lugar de andar */
                    continue;
                }
                uint32_t bad = 0;
                for (int k = 0; k < 4; k++) bad |= robo_walk(room, x, z, foot, dirs[k][0], dirs[k][1], 15, lim);
                /* as linhas do quadro com o foco aqui (as células perto do ponto) */
                RoomRender_SetFocus(x, foot, z);
                while (room->cell_count > 0 && RoomRender_Stream(1) > 0) {
                }
                uint16_t room_cpu, room_gpu, chars_cpu, chars_gpu;
                robo_room_lines(&room_cpu, &room_gpu);
                robo_chars_lines(room, x, foot, z, &chars_cpu, &chars_gpu);
                /* no jogo a GPU desenha o quadro anterior enquanto a CPU monta o próximo (PresentFrame): o quadro custa
                 * o maior dos dois, não a soma */
                uint16_t cpu = (uint16_t)(room_cpu + chars_cpu), gpu = (uint16_t)(room_gpu + chars_gpu);
                uint16_t lines = cpu > gpu ? cpu : gpu;
                uint16_t sem_lanterna = lines, parte[4];
                uint32_t conta[5] = { 0, 0, 0, 0, 0 }; /* do lado mais caro: com textura, divididos, clareados, pedaços fora, perdidos */
                uint32_t etapa[7] = { 0, 0, 0, 0, 0, 0, 0 }; /* as etapas da lanterna no lado mais caro e o cenário sem a sombra (só o gate rápido) */
                if (com_lanterna) {
                    /* a lanterna na mão do jogador neste ponto: o quadro que conta é este. Na sala com a câmera que segue
                     * (DT-443), a vista é a do jogo: a câmera atrás dele, virado para os 4 lados, e vale o lado mais caro
                     * (a câmera fixa da sala vê a sala inteira e exagerava). Na câmera fixa, ele aponta para onde ela olha. */
                    static const int16_t lados[4][2] = { { 0, 4096 }, { 4096, 0 }, { 0, -4096 }, { -4096, 0 } };
                    int segue = room->follow_dist > 0;
                    lines = 0;
                    parte[0] = parte[1] = parte[2] = parte[3] = 0;
                    for (int k = 0; k < (segue ? 4 : 1); k++) {
                        int32_t fx, fz;
                        if (segue) {
                            fx = lados[k][0];
                            fz = lados[k][1];
                            CameraFollow_Reset();
                            CameraFollow_Update(room, x, foot, z, fx, fz, 1, 0, 0, 0);
                            RoomRender_SetViewOverride(CameraFollow_View());
                        } else {
                            const MATRIX *v = RoomRender_View();
                            fx = v->m[2][0];
                            fz = v->m[2][2];
                            uint32_t len = Combat_Isqrt((uint32_t)(fx * fx + fz * fz));
                            if (len > 0) {
                                fx = fx * 4096 / (int32_t)len;
                                fz = fz * 4096 / (int32_t)len;
                            }
                        }
                        robo_room_lines(&room_cpu, &room_gpu);
                        robo_chars_lines(room, x, foot, z, &chars_cpu, &chars_gpu);
                        uint16_t c0 = (uint16_t)(room_cpu + chars_cpu), g0 = (uint16_t)(room_gpu + chars_gpu);
                        RoomRender_SetFlashShadows(g_GameFlow.flash_shadows); /* a sombra como o jogo usa (DT-445) */
                        RoomRender_SetFlashlight(1, x, foot + FLASH_HAND_Y, z, fx, fz, g_GameFlow.flash_range, g_GameFlow.flash_cos_in,
                                                 g_GameFlow.flash_cos_out, g_GameFlow.flash_r, g_GameFlow.flash_g, g_GameFlow.flash_b);
                        robo_room_lines(&room_cpu, &room_gpu);
                        uint32_t c4[5] = { RoomRender_TexturedDrawn(), RoomRender_TextureSplits(), RoomRender_FlashLitTriangles(),
                                           RoomRender_CulledChunks(), RoomRender_LostTriangles() };
#ifdef PS1_SELFTEST_SALA
                        uint32_t e6[7];
                        RoomRender_FlashEtapas(e6);
                        {
                            /* o cenário com a lanterna e sem a sombra dela: quanto a sombra custa neste lado */
                            uint16_t sc, sg;
                            RoomRender_SetFlashShadows(0);
                            RoomRender_SetFlashlight(1, x, foot + FLASH_HAND_Y, z, fx, fz, g_GameFlow.flash_range, g_GameFlow.flash_cos_in,
                                                     g_GameFlow.flash_cos_out, g_GameFlow.flash_r, g_GameFlow.flash_g, g_GameFlow.flash_b);
                            robo_room_lines(&sc, &sg);
                            RoomRender_SetFlashShadows(g_GameFlow.flash_shadows);
                            e6[6] = sc;
                        }
#endif
                        RoomRender_SetFlashlight(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
                        cpu = (uint16_t)(room_cpu + chars_cpu);
                        gpu = (uint16_t)(room_gpu + chars_gpu);
                        uint16_t on = cpu > gpu ? cpu : gpu;
                        if (on > lines) {
                            lines = on;
                            sem_lanterna = c0 > g0 ? c0 : g0;
                            parte[0] = room_cpu;
                            parte[1] = room_gpu;
                            parte[2] = chars_cpu;
                            parte[3] = chars_gpu;
                            for (int q = 0; q < 5; q++) conta[q] = c4[q];
#ifdef PS1_SELFTEST_SALA
                            for (int q = 0; q < 7; q++) etapa[q] = e6[q];
#endif
                        }
                    }
                    if (segue) {
                        RoomRender_SetViewOverride(NULL);
                        CameraFollow_Reset();
                    }
                }
                if (lines > worst) worst = lines;
                uint32_t n = (uint32_t)((bad & 1u) != 0) + (uint32_t)((bad & 2u) != 0) + (uint32_t)((bad & 4u) != 0);
                if (lines > robo_budget()) n++;
                fails += n;
                points++;
                if (com_lanterna)
                    printf("PS1ENGINE:ROBO sala=%u x=%d z=%d linhas=%u sem_lanterna=%u falhas=%u%s%s%s%s cenario=%u/%u pers=%u/%u textura=%u divididos=%u clareados=%u pedacos_fora=%u"
                           " etapas=%u/%u/%u/%u/%u/%u cenario_sem_sombra=%u perdidos=%u\n",
                           (unsigned)room->id,
                           (int)x, (int)z, (unsigned)lines, (unsigned)sem_lanterna, (unsigned)n, (bad & 1u) ? " atravessou" : "",
                           (bad & 2u) ? " dentro" : "", (bad & 4u) ? " saiu_da_sala" : "", lines > robo_budget() ? " quadro_lento" : "",
                           (unsigned)parte[0], (unsigned)parte[1], (unsigned)parte[2], (unsigned)parte[3], (unsigned)conta[0], (unsigned)conta[1],
                           (unsigned)conta[2], (unsigned)conta[3], (unsigned)etapa[0], (unsigned)etapa[1], (unsigned)etapa[2],
                           (unsigned)etapa[3], (unsigned)etapa[4], (unsigned)etapa[5], (unsigned)etapa[6], (unsigned)conta[4]);
                else
                    printf("PS1ENGINE:ROBO sala=%u x=%d z=%d linhas=%u falhas=%u%s%s%s%s cenario=%u/%u pers=%u/%u\n", (unsigned)room->id, (int)x,
                           (int)z, (unsigned)lines, (unsigned)n, (bad & 1u) ? " atravessou" : "", (bad & 2u) ? " dentro" : "",
                           (bad & 4u) ? " saiu_da_sala" : "", lines > robo_budget() ? " quadro_lento" : "", (unsigned)room_cpu,
                           (unsigned)room_gpu, (unsigned)chars_cpu, (unsigned)chars_gpu);
            }
        }
        for (uint32_t e = 0; e < room->enemy_count; e++) {
            const SVECTOR *p = &room->enemies[e].position;
            bool in_room = p->vx >= lim->min.vx && p->vx <= lim->max.vx && p->vz >= lim->min.vz && p->vz <= lim->max.vz;
            bool ok = in_room && !robo_inside(room, p->vx, p->vz, p->vy);
            spawns++;
            if (!ok) {
                fails++;
                printf("PS1ENGINE:ROBO sala=%u x=%d z=%d linhas=0 falhas=1 spawn_%s\n", (unsigned)room->id, (int)p->vx, (int)p->vz,
                       in_room ? "dentro_de_caixa" : "fora_da_sala");
            }
        }
        for (uint32_t k = 0; k < room->interaction_count; k++) {
            if (room->interactions[k].kind == 3) continue; /* G10: o alvo se acerta de longe, com o tiro (sem lugar para ficar) */
            inters++;
            const RoomAABB *b = &room->interactions[k].box;
            if (!robo_reachable(room, b, b->max.vy)) {
                fails++;
                printf("PS1ENGINE:ROBO sala=%u x=%d z=%d linhas=0 falhas=1 interacao_sem_lugar\n", (unsigned)room->id,
                       (int)((b->min.vx + b->max.vx) / 2), (int)((b->min.vz + b->max.vz) / 2));
            }
        }
        for (uint32_t k = 0; k < room->portal_count; k++) {
            doors++;
            const RoomAABB *b = &room->portals[k].trigger_box;
            if (!robo_reachable(room, b, b->max.vy)) {
                fails++;
                printf("PS1ENGINE:ROBO sala=%u x=%d z=%d linhas=0 falhas=1 porta_sem_lugar\n", (unsigned)room->id,
                       (int)((b->min.vx + b->max.vx) / 2), (int)((b->min.vz + b->max.vz) / 2));
            }
        }
    }
    bool ok = detector && rooms > 0 && points > 0 && fails == 0;
    printf(ok ? "PS1ENGINE:ROBOTEST OK salas=%u pontos=%u pulados=%u spawns=%u interacoes=%u portas=%u falhas=%u pior=%u linhas (orcamento %u) detector=%d\n"
              : "PS1ENGINE:ROBOTEST FAIL salas=%u pontos=%u pulados=%u spawns=%u interacoes=%u portas=%u falhas=%u pior=%u linhas (orcamento %u) detector=%d\n",
           (unsigned)rooms, (unsigned)points, (unsigned)skipped, (unsigned)spawns, (unsigned)inters, (unsigned)doors, (unsigned)fails,
           (unsigned)worst, (unsigned)robo_budget(), (int)detector);
    selftest_back_to_active_room();
}
#endif

#ifdef PS1_FOTO_SALA
/* uma linha da tela pelo TTY em 4 partes de 80 pixels (o TTY corta a linha longa): o gate remonta a foto inteira */
static void foto_linha(uint32_t quadro, int y, const uint16_t *px) {
    static char hex[80 * 4 + 1];
    static const char dig[] = "0123456789ABCDEF";
    for (int p = 0; p < SCREEN_W / 80; p++) {
        for (int i = 0; i < 80; i++) {
            uint16_t c = (uint16_t)(px[p * 80 + i] & 0x7FFF);
            for (int d = 0; d < 4; d++) hex[i * 4 + d] = dig[(c >> (12 - 4 * d)) & 15];
        }
        hex[80 * 4] = 0;
        printf("PS1ENGINE:FBFULL quadro=%u linha=%d parte=%d %s\n", (unsigned)quadro, y, p, hex);
    }
}

/*
 * 11/11/2026 (o usuário: "as imagens estão borradas"): a foto inteira da sala, pixel por pixel, no gate de sala
 * (PS1_FOTO_SALA=1 verify.py sala): do meio da sala, a câmera do jogo virada para os 4 lados (a sala de câmera fixa: a
 * vista dela), a lanterna acesa como no jogo, o cenário e o céu, o fundo na cor da neblina (os personagens e a chuva
 * não entram). Os quadros 9100 a 9103 no TTY; o gate grava sala_<jogo>_<sala>_lado<k>.png.
 */
static void Ps1_FotoSala(const RoomDefinition *room) {
    static const int16_t lados[4][2] = { { 0, 4096 }, { 4096, 0 }, { 0, -4096 }, { -4096, 0 } };
    static uint16_t linha[SCREEN_W] __attribute__((aligned(4)));
    uint8_t br, bg, bb;
    Atmosphere_GetClearColor(&br, &bg, &bb);
    /* AQ (17/11): a sala com mar tira a foto do meio da área do mar (o Cais do FarolDoPs1 fica longe da origem) */
    Sea_SetRoom(room);
    const int32_t x = Sea_Active() ? ((int32_t)room->sea[0] + room->sea[2]) / 2 : 0, z = Sea_Active() ? ((int32_t)room->sea[1] + room->sea[3]) / 2 : 0,
                  foot = 0;
    int segue = room->follow_dist > 0;
    for (int k = 0; k < (segue ? 4 : 1); k++) {
        int32_t fx = lados[k][0], fz = lados[k][1];
        if (segue) {
            CameraFollow_Reset();
            CameraFollow_Update(room, x, foot, z, fx, fz, 1, 0, 0, 0);
            RoomRender_SetViewOverride(CameraFollow_View());
        }
        RoomRender_SetFocus(x, foot, z);
        if (g_GameFlow.flash_enabled) {
            RoomRender_SetFlashShadows(g_GameFlow.flash_shadows);
            RoomRender_SetFlashFunnel(g_GameFlow.flash_funnel);
            /* (14/11: a mira da lanterna por estilo, RoomRender_SetFlashAim, só existe no room_render do Hollow; a foto veio
             * de lá no 5fc37e8e e não compilava aqui: o build PS1_FOTO_SALA do gate sala falhava. O P07 junta as duas.) */
            RoomRender_SetFlashlight(1, x, foot + FLASH_HAND_Y, z, fx, fz, g_GameFlow.flash_range, g_GameFlow.flash_cos_in, g_GameFlow.flash_cos_out,
                                     g_GameFlow.flash_r, g_GameFlow.flash_g, g_GameFlow.flash_b);
        }
        uint32_t off = 0;
        ClearOTagR(s_ot[0], OT_LENGTH);
        RoomRender_Draw(s_ot[0], OT_LENGTH, s_prim_pool[0], &off, PRIM_POOL_SIZE);
        for (int q = 0; q < 29; q++) Sea_Step(2); /* 1 s de mar antes da foto */
        Sea_Draw(RoomRender_View(), s_ot[0], OT_LENGTH, s_prim_pool[0], &off, PRIM_POOL_SIZE, 2);
        DRAWENV env = s_draw_env[0];
        env.isbg = 1;
        setRGB0(&env, br, bg, bb);
        DrawSync(0);
        DrawOTagEnv(s_ot[0] + (OT_LENGTH - 1), &env);
        DrawSync(0);
        RoomRender_SetFlashlight(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        for (int y = 0; y < SCREEN_H; y++) {
            RECT r = { env.clip.x, (short)(env.clip.y + y), SCREEN_W, 1 };
            StoreImage(&r, (uint32_t *)linha);
            DrawSync(0);
            foto_linha(9100u + (uint32_t)k, y, linha);
        }
    }
    RoomRender_SetViewOverride(NULL);
    printf("PS1ENGINE:FOTOSALA sala=%u vistas=%d\n", (unsigned)room->id, segue ? 4 : 1);
}
#endif

#ifdef PS1_SELFTEST_SALA
/*
 * O gate rápido por sala (31/10, verify.py sala): o build com -DPS1_SELFTEST_SALA=<id> pula a abertura, o menu e os
 * outros autotestes, carrega a sala pedida e passa o robô só nela, cada ponto medido sem e com a lanterna (se o roteiro
 * tem lanterna). Mede para quem monta a sala; quem aprova o commit continua sendo o gate inteiro.
 */
static void Ps1_SalaRapida(void) {
    uint32_t id = (uint32_t)PS1_SELFTEST_SALA;
    const RoomDefinition *room = NULL;
    for (uint32_t i = 0; i < g_WorldRoomCount; i++)
        if (g_WorldRooms[i].id == id) room = &g_WorldRooms[i];
    if (!room) {
        printf("PS1ENGINE:SALATEST FIM FAIL a sala %u nao existe no rooms.json\n", (unsigned)id);
    } else {
        GarantirDiscoDaSala(id);
        SceneManager_PrepareRoom(id);
        SceneManager_SwapArenas();
        printf("PS1ENGINE:SALATEST sala=%u lanterna=%d orcamento=%u linhas\n", (unsigned)id, (int)g_GameFlow.flash_enabled, (unsigned)robo_budget());
        Ps1_RoboSalas(id, g_GameFlow.flash_enabled);
#ifdef PS1_FOTO_SALA
        Ps1_FotoSala(room); /* a foto inteira da sala (verify.py sala com PS1_FOTO_SALA=1) */
#endif
        printf("PS1ENGINE:SALATEST FIM\n");
    }
    for (;;) VSync(0);
}
#endif


/*
 * PORTAPASSA (item 52c): a porta recortada pelo Studio na parede. O gate corta a "Parede fundo" da sala 1 (ps1cli porta
 * cortar) e o portal 1 -> 2 passa a ser o vão. O jogador anda em linha reta, 4 cm por passo com a colisão do jogo
 * (Collision_Resolve), de 1,5 m de um lado do centro do portal até 1,5 m do outro: tem de chegar e entrar na área do
 * portal no caminho. A mesma caminhada 1,5 m ao lado do vão tem de parar na parede. Só no build com -DPS1_SELFTEST_PORTA.
 */
#ifdef PS1_SELFTEST_PORTA
#endif


/* P21 (13/11/2026): a cor de limpeza da tela (o DRAWENV do quadro) num lugar só: a cor da atmosfera, a mesma que vai
 * para o FarColor da GTE (Atmosphere_Apply*, gte_SetFarColor); as telas do roteiro em fundo preto. O laço do jogo e o
 * NEBLINACOR usam esta função, então o teste confere a cor que o quadro usa de verdade. */
static void CorDoFundo(GameFlowState estado, uint8_t *r, uint8_t *g, uint8_t *b) {
    Atmosphere_GetClearColor(r, g, b);
    if (estado == GAME_STATE_PRESS_START || estado == GAME_STATE_ENDING || estado == GAME_STATE_CREDITS || estado == GAME_STATE_SOUNDTEST ||
        estado == GAME_STATE_TITLE_MENU) {
        *r = *g = *b = 0; /* telas do roteiro em fundo preto */
    }
}


/* Marcadores TTY lidos pela esteira (tools/verify/verify.py emulator). Saem pelo printf da BIOS. */
#define PS1_TRACE(tag) printf("PS1ENGINE:" tag " q=%d\n", VSync(-1)) /* q = quadros desde o ResetGraph: o tempo de cada etapa */

#ifdef PS1_SELFTEST_MC
#endif

#ifdef PS1_SELFTEST_MC
#endif

/* Vídeo (buffers, saída ligada), GTE e controles, com os autotestes que só precisam deles. */
static void Init_VideoAndPad(void) {
    ResetGraph(0);

    /* VRAM: dois buffers de SCREEN_W x 240 um embaixo do outro, ou um só de SCREEN_W x 480 entrelaçado (screen.h) */
    Screen_DefaultEnvs(s_disp_env, s_draw_env);

    s_draw_env[0].isbg = 1;
    setRGB0(&s_draw_env[0], 20, 24, 30);
    s_draw_env[1].isbg = 1;
    setRGB0(&s_draw_env[1], 20, 24, 30);

    PutDispEnv(&s_disp_env[0]);
    Screen_PutDrawEnv(&s_draw_env[0]);

    /* Liga a saída de vídeo (GP1 0x03). Sem isso a tela fica preta mesmo com o loop desenhando. */
    SetDispMask(1);

    /* Inicializa Coprocessador Geométrico GTE */
    InitGeom();
    SetGeomOffset(SCREEN_W / 2, SCREEN_H / 2);
    SetGeomScreen(ATMO_DEFAULT_H);
    if (AUTOTESTES) Ps1_AtmosphereSelfTest();
    if (AUTOTESTES) Ps1_RasterSelfTest();
    if (AUTOTESTES) Ps1_UnalignedSelfTest();
    if (AUTOTESTES) Ps1_FogLayerSelfTest();
    if (AUTOTESTES) Ps1_TJunctionSelfTest(); /* K3: a fresta da subdivisão */
    if (AUTOTESTES) Ps1_AffineSelfTest();    /* G1: a textura firme perto da parede */
    if (AUTOTESTES) Sprites_AutoTeste(); /* os sprites 2D no mundo (item 45b): desenhados fora da tela e lidos de volta */
    if (AUTOTESTES) Character_ShadowSelfTest(); /* a sombra no chão do jogador e dos monstros (23/10) */
    if (AUTOTESTES) RoomRender_PaletteSelfTest(); /* a paleta animada (item 58, 1c) */
    if (AUTOTESTES) ScreenFx_SelfTest();          /* o relâmpago (item 58, 1c) */
#if SCREEN_INTERLACED
    if (AUTOTESTES) ScreenFx_FrameSelfTest((int16_t)s_draw_env[0].clip.y, -1, (int16_t)s_draw_env[0].clip.w, (int16_t)s_draw_env[0].clip.h);
#else
    if (AUTOTESTES) ScreenFx_FrameSelfTest((int16_t)s_draw_env[0].clip.y, (int16_t)s_disp_env[0].disp.y, (int16_t)s_draw_env[0].clip.w,
                           (int16_t)s_draw_env[0].clip.h); /* o rastro e a distorção (item 58, 2a/2b) */
#endif
    if (AUTOTESTES) RoomRender_CameraZoneSelfTest(); /* as câmeras com gatilho (item 6) */

    /* Inicializa Barramento Serial de Controles SIO */
    InitPAD(s_pad_buff[0], 34, s_pad_buff[1], 34);
    Vibra_Iniciar(s_pad_buff[0]); /* C1: com a vibração ligada, a leitura própria grava no mesmo buffer */
    StartPAD();
    /* 0 = o driver de controle da BIOS NÃO reconhece a IRQ de VBlank; senão o VSync() do SDK perde
     * quadros e imprime "VSync() timeout" (DT-40) */
    ChangeClearPAD(0);
}

/* SPU, CD, música, assets (do CD; ao vivo, da pasta do PC), sons, salas e cartão de memória. */
static void Init_SoundCdAssets(void) {
    /* Inicialização dos Subsistemas do Target */
    SPU_Init();
    PS1_TRACE("INIT_SPU_OK");
    if (AUTOTESTES) Ps1_SpuSelfTest();
    if (AUTOTESTES) Ps1_ReverbSelfTest();
    CdStream_Init();
    BiosBoot_Step(&s_bios_boot, "LENDO INDICE DO CD", 24u);
    CdIndex_Load(); /* DT-418: as posições dos arquivos do disco, lidas uma vez (as trocas de sala não procuram o nome) */
    if (AUTOTESTES) Ps1_ParamSelfTest(); /* CP1 (antes de carregar: o teste troca o bloco) */
    Param_Carregar(); /* CP1: o cd/PARAM.BIN (sem ele, os padrões) */
    CDAudio_Init();
    Options_Apply(); /* volume da música e mistura do CD (Opções) */
    RoomRender_SetTextureCorrection(g_GameFlow.tex_error_px); /* textura perto da câmera (roteiro) */
    FxVram_SetLetterbox(g_GameFlow.letterbox_mode); /* letterbox cinematografico (0=240, 1=208, 2=192) */
    if (AUTOTESTES) Ps1_CddaSelfTest();
    if (AUTOTESTES) Ps1_MusicSelfTest();
    PS1_TRACE("INIT_CD_OK");
    if (AUTOTESTES) Ps1_CdSelfTest();
    if (AUTOTESTES) Ps1_CdIndexSelfTest();
    BiosBoot_Step(&s_bios_boot, "CARREGANDO TEXTURAS", 52u);
    /* Assets são lidos do CD: só depois de o driver de CD estar inicializado (DT-42) */
    Assets_Init();
    Discos_Init(); /* Multi-CD: que disco está no leitor (o DISCO.ID; sem ele, o disco único com todas as salas) */
    if (Discos_Total() > 1) printf("PS1ENGINE:DISCOS disco=%d total=%d\n", Discos_Atual(), Discos_Total());
    HotReload_Init(); /* só nos builds ao vivo (PS1_HOTRELOAD): a pasta do PC do Studio vale antes do CD */
    if (Tape_Mode() == 2) {
        uint32_t q = Tape_Init();
        printf("PS1ENGINE:TAPE repetindo quadros=%u de=%s\n", (unsigned)q, Tape_FromPc() ? "PC" : "CD");
    }
    else if (Tape_Mode() == 1) Tape_Init();
#if !defined(PS1_RECORD) && !defined(PS1_REPLAY)
    DemoInit(); /* o modo demonstração (item 58, 4b): lê o DEMO.BIN do disco */
#endif
    BiosBoot_Step(&s_bios_boot, "CARREGANDO PERSONAGEM", 74u);
    Characters_LoadPermanent(); /* o jogador vem do CD (\ASSETS\CHARS): fica na memória o jogo todo */
    PS1_TRACE("INIT_ASSETS_OK");
    if (AUTOTESTES) Ps1_SfxSelfTest();
    BiosBoot_Step(&s_bios_boot, "INICIALIZANDO AUDIO", 90u);
    SoundBank_Init();
    PS1_TRACE("INIT_SONS_OK");
    if (AUTOTESTES) Ps1_SoundRoofSelfTest();
    Sound_SetOccluder(SoundOccluder); /* o som atrás da parede (item 52b) */
    if (AUTOTESTES) Ps1_SoundSelfTest();
    if (AUTOTESTES) Ps1_SpuRouboSelfTest(); /* P33: o roubo de voz sem estalo */
    if (AUTOTESTES) Ps1_PitchVariationSelfTest(); /* G4: o tom dos passos varia e não repete */
    if (AUTOTESTES) Ps1_SpuGroupSelfTest();
    if (AUTOTESTES) Ps1_DoorSoundSelfTest(); /* H2: o som da sala ao lado */
    if (AUTOTESTES) Ps1_PtiSelfTest();       /* H3: o índice de tensão */
#if defined(PS1_SELFTEST_GAMEPLAY) || defined(PS1_SELFTEST_MC)
    if (AUTOTESTES) Ps1_SkySelfTest();       /* N1: o céu da sala (com a área dos autotestes) */
#endif
    if (AUTOTESTES) Ps1_PitchModSelfTest();
    if (AUTOTESTES) Ps1_OcclusionSelfTest();
    if (AUTOTESTES) Ps1_PlacedSoundSelfTest();
    if (AUTOTESTES) Ps1_DopplerSelfTest(); /* P28: o Doppler (desligado por padrão) */
    if (AUTOTESTES) Ps1_LipSyncSelfTest();
    if (AUTOTESTES) {
        /* FILMEQ12 (DT-229, o item 54a no console): o Nlerp em Q12 pelo caminho curto e a matriz, iguais ao Studio */
        char fq[260];
        int fq_ok = FilmeQ12_Teste(fq, sizeof(fq));
        printf(fq_ok ? "PS1ENGINE:FILMEQ12 OK %s\n" : "PS1ENGINE:FILMEQ12 FAIL %s\n", fq);
    }
    SceneManager_Init();
    MemCard_Init();
    PS1_TRACE("INIT_SCENE_MEMCARD_OK");
#ifdef PS1_SELFTEST_MC
    if (AUTOTESTES) Ps1_McSelfTest();
    if (AUTOTESTES) Ps1_DiarioSelfTest();
#endif
#ifdef PS1_DIARIO
    Diario_Init(); /* o disco de teste: o diário do cartão continua de onde parou */
#endif
}

/* Abertura: logo e fases da tela inicial, depois o vídeo de abertura (antes da 1ª sala: usa a memória dela). */
static void PlayOpening(void) {
    /* vídeo de abertura (depois do logo da BIOS, antes da tela de início). Antes da 1ª sala: o vídeo usa a memória
     * das salas. A esteira toca o 1º vídeo mesmo sem abertura, para o STRTEST. */
    Fmv_Init();
    {
        int32_t intro = g_IntroVideo;
#ifdef PS1_SELFTEST_GAMEPLAY
        if (intro < 0 && g_VideoCount > 0) intro = 0;
        if (g_VideoCount == 0) printf("PS1ENGINE:STRTEST SKIP o jogo nao tem videos\n");
#endif
#ifdef PS1_SELFTEST_GAMEPLAY
        Fmv_ShotHook = FmvShot;
#endif
        Font_Init(); /* antes da abertura (o texto legal pode ter estilo) e da 1ª sala (usa a memória dela) */
        Sprites_CarregarAtlas(); /* os atlas dos sprites 2D (assets/sprites): as TIM já têm o lugar delas na VRAM */
        if (AUTOTESTES) Ps1_FontSelfTest();
        if (AUTOTESTES) Ps1_CoverSelfTest();
        /* 07/11/2026: a ordem é a abertura do estúdio, as fases e o vídeo do jogo; a Vektor Studios por último. O logo e a
         * cartela gerados pelo Studio são só dos autotestes, que conferem as cores deles. */
#ifndef PS1_SELFTEST_GAMEPLAY
        if (g_IntroDaEngine) intro = -1;
        if (!g_SplashDaEngine)
#endif
        PlaySplash();
        if (!s_abertura_pulou) PlaySplashPhases();
        SceneManager_SetLoadingMinFrames(g_GameFlow.loading_min_frames);
        if (intro >= 0 && !s_abertura_pulou) Fmv_Play((uint32_t)intro, FmvSkip, NULL);
#ifdef PS1_SELFTEST_GAMEPLAY
        Fmv_ShotHook = NULL;
#endif
        if (g_EngineVideo >= 0 && g_EngineVideo != intro && !s_abertura_pulou) {
            bool tocou = Fmv_Play((uint32_t)g_EngineVideo, FmvSkip, NULL);
            printf("PS1ENGINE:MARCA %s o video da engine%s\n", tocou ? "OK" : "FAIL", s_abertura_pulou ? " (o jogador pulou)" : "");
        }
    }
}

/* A primeira sala do mundo, o jogador, a barra e a atmosfera, com os autotestes que precisam da sala. */
static void StartFirstRoom(void) {
#ifdef PS1_SELFTEST_DISCO
    if (AUTOTESTES) Ps1_DiscSelfTest();
#endif
    GarantirDiscoDaSala(StartRoomId());
    SceneManager_PrepareRoom(StartRoomId());
    SceneManager_SwapArenas();
    if (AUTOTESTES) Ps1_RoomSelfTest();
#if defined(PS1_HOTRELOAD) && defined(PS1_SELFTEST_GAMEPLAY)
    if (AUTOTESTES) Ps1_HotReloadSelfTest();
#endif
    if (AUTOTESTES) Ps1_CullSelfTest();
    if (AUTOTESTES) Ps1_PerfSelfTest();
    if (AUTOTESTES) Ps1_GpuSelfTest();
    if (AUTOTESTES) Ps1_LightSelfTest();
    /* A2: o POINTTEST mede as lâmpadas acesas pelo console; numa sala com a luz assada elas já estão no PC, então ele
     * mede com a luz assada desligada (o mesmo caminho de antes) e liga de novo no fim */
    RoomRender_SetLuzAssada(0);
    if (AUTOTESTES) Ps1_PointLightSelfTestComLuzViva();
    RoomRender_SetLuzAssada(1);
    if (AUTOTESTES) Ps1_FlashSelfTest();
    if (AUTOTESTES) Ps1_FlashFaixaSelfTest(); /* P17: a lanterna de 20 m sem estouro */
    if (AUTOTESTES) Ps1_FogRoomSelfTest();
    if (AUTOTESTES) Ps1_StreamSelfTest();
    if (AUTOTESTES) Ps1_SeamlessSelfTest(); /* a porta sem tela de carregamento (item 59a) */
    if (AUTOTESTES) Ps1_Seamless2SelfTest(); /* o vizinho pela porta mais perto, lido em segundo plano (item 59b) */
    if (AUTOTESTES) Ps1_Seamless3SelfTest(); /* o fundo da abertura e a distância de desenho da sala de lá (item 59c) */
    if (AUTOTESTES) Ps1_ItemSelfTest();
    if (AUTOTESTES) Ps1_EscolhaSelfTest(); /* EF59 */
    if (AUTOTESTES) Ps1_ScriptObjSelfTest();
    if (AUTOTESTES) Ps1_EnemyIkSelfTest();
    if (AUTOTESTES) Ps1_FireSelfTest();
    if (AUTOTESTES) Ps1_ZoneClipSelfTest();
    if (AUTOTESTES) Ps1_CollisionSelfTest();
    if (AUTOTESTES) {
        /* 10/11/2026: o terreno da sala aberta (a altura dos pés no triângulo da malha) */
        char tm[200];
        printf(Collision_TerrainTest(tm, sizeof tm) ? "PS1ENGINE:TERRAINTEST OK %s\n" : "PS1ENGINE:TERRAINTEST FAIL %s\n", tm);
        /* F23: a rampa sem degraus (o topo interpolado, a descida colada, a lateral que barra) */
        printf(Collision_RampaTest(tm, sizeof tm) ? "PS1ENGINE:RAMPATEST OK %s\n" : "PS1ENGINE:RAMPATEST FAIL %s\n", tm);
    }
    if (AUTOTESTES) {
        /* F6 (10/11): a grade das caixas dá o mesmo resultado da varredura em todas as salas */
        char gm[160];
        int gr = Collision_GridTest(gm, sizeof gm);
        printf(gr == 1 ? "PS1ENGINE:COLLGRIDTEST OK %s\n" : (gr == 2 ? "PS1ENGINE:COLLGRIDTEST SKIP %s\n" : "PS1ENGINE:COLLGRIDTEST FAIL %s\n"), gm);
    }
#ifdef PS1_SELFTEST_GAMEPLAY
    if (AUTOTESTES) Ps1_AoSelfTest();   /* a oclusão de ambiente das salas (item 52a) */
    if (AUTOTESTES) Ps1_ArenaSelfTest(); /* G3: 100 ativações de sala sem vazar memória */
    if (AUTOTESTES) Ps1_LuzSelfTest();  /* a luz assada do PC (A2) */
    if (AUTOTESTES) Ps1_VariantSelfTest(); /* as variantes de paleta (B3) */
    {
        /* PROBETEST (A4): a luz dos personagens pelas sondas da sala (a grade lida entre os pontos) */
        char pm[160];
        int pok = RoomRender_ProbeSelfTest(pm);
        uint32_t com = 0;
        for (uint32_t i = 0; i < g_WorldRoomCount; i++) com += g_WorldRooms[i].probes != NULL;
        printf(pok ? "PS1ENGINE:PROBETEST OK %s; %u salas com sondas\n" : "PS1ENGINE:PROBETEST FAIL %s; %u salas com sondas\n", pm, (unsigned)com);
    }
    {
        /* SMOOTHTEST (item 60d): a luz suavizada (o bloco SMN1 que o PC grava no fim do TMD da sala) */
        char m[160];
        int ok = RoomRender_SmoothSelfTest(m);
        printf(ok ? "PS1ENGINE:SMOOTHTEST OK %s; na sala ativa %u cantos suavizados (rooms.json suavizacao)\n"
                  : "PS1ENGINE:SMOOTHTEST FAIL %s; na sala ativa %u cantos suavizados\n",
               m, (unsigned)RoomRender_SmoothCorners());
        /* REFLEXOTEST (item 60e): o reflexo de metal (a UV pela normal vista e a 2ª passada somada) */
        char r[200];
        int rok = RoomRender_ReflexoSelfTest(r);
        printf(rok ? "PS1ENGINE:REFLEXOTEST OK %s\n" : "PS1ENGINE:REFLEXOTEST FAIL %s\n", r);
        /* SEMITRANSTEST (DT-421): o vidro e a água (a face misturada do TMD) */
        int sok = RoomRender_SemiSelfTest(r);
        Screen_PutDrawEnv(&s_draw_env[0]); /* o teste desenha numa área de 16x16: a do jogo volta */
        printf(sok ? "PS1ENGINE:SEMITRANSTEST OK %s\n" : "PS1ENGINE:SEMITRANSTEST FAIL %s\n", r);
    }
    if (AUTOTESTES) Weather_SelfTest(s_ot[0], OT_LENGTH, s_prim_pool[0], PRIM_POOL_SIZE); /* WEATHERTEST: o clima (item 61a) */
    if (AUTOTESTES) Weather_BoltSelfTest(s_ot[0], OT_LENGTH, s_prim_pool[0], PRIM_POOL_SIZE); /* BOLTTEST: o raio e o trovão (item 61b) */
    if (AUTOTESTES) Ps1_FogLayersSelfTest(); /* FOGLAYERSTEST: a neblina em 3 camadas (item 61d) */
    if (AUTOTESTES) Weather_PuddleSelfTest(s_ot[0], OT_LENGTH, s_prim_pool[0], PRIM_POOL_SIZE); /* PUDDLETEST: as poças (item 61e) */
    if (AUTOTESTES) Sea_SelfTest(s_ot[0], OT_LENGTH, s_prim_pool[0], PRIM_POOL_SIZE); /* SEATEST: o mar (bloco AQ) */
    if (AUTOTESTES) Ps1_RoboSelfTest(); /* o robô de QA em todas as salas (item 52a) */
#endif
    if (AUTOTESTES) {
        char m[128];
        int ok = Decal_SelfTest(m);
        printf(ok ? "PS1ENGINE:DECALTEST OK %s\n" : "PS1ENGINE:DECALTEST FAIL %s\n", m);
        ok = FundoPre_SelfTest(m);
        printf(ok ? "PS1ENGINE:FUNDOPRETEST OK %s\n" : "PS1ENGINE:FUNDOPRETEST FAIL %s\n", m);
        ok = FxVram_LetterboxSelfTest(m, (int)sizeof(m));
        printf(ok ? "PS1ENGINE:LETTERBOXTEST OK %s\n" : "PS1ENGINE:LETTERBOXTEST FAIL %s\n", m);
        ok = FxVram_MoveImageSelfTest(m, (int)sizeof(m));
        printf(ok ? "PS1ENGINE:FXVRAMTEST OK %s\n" : "PS1ENGINE:FXVRAMTEST FAIL %s\n", m);
        ok = Assets_VramCacheSelfTest(m);
        printf(ok ? "PS1ENGINE:VRAMCACHE OK %s\n" : "PS1ENGINE:VRAMCACHE FAIL %s\n", m);
        ok = Tentaculo_SelfTest(s_ot[0], OT_LENGTH, s_prim_pool[0], PRIM_POOL_SIZE, m);
        printf(ok ? "PS1ENGINE:TENTACULO OK %s\n" : "PS1ENGINE:TENTACULO FAIL %s\n", m);
        ok = SkyOot_SelfTest(s_ot[0], OT_LENGTH, s_prim_pool[0], PRIM_POOL_SIZE, m);
        printf(ok ? "PS1ENGINE:SKYOOT OK %s\n" : "PS1ENGINE:SKYOOT FAIL %s\n", m);
        ok = Impact_PoeiraSelfTest(s_ot[0], OT_LENGTH, s_prim_pool[0], PRIM_POOL_SIZE, m);
        printf(ok ? "PS1ENGINE:POEIRA8X32 OK %s\n" : "PS1ENGINE:POEIRA8X32 FAIL %s\n", m);
        ok = RoomRender_EntityFlashSelfTest(m);
        printf(ok ? "PS1ENGINE:ENTFLASHTEST OK %s\n" : "PS1ENGINE:ENTFLASHTEST FAIL %s\n", m);
        ok = Enigma_Teste(m, (int)sizeof m);
        printf(ok ? "PS1ENGINE:ENIGMATEST OK %s\n" : "PS1ENGINE:ENIGMATEST FAIL %s\n", m);
        ok = Arsenal_SelfTest(s_ot[0], OT_LENGTH, s_prim_pool[0], PRIM_POOL_SIZE, m, (int)sizeof m);
        printf(ok ? "PS1ENGINE:ARSENALTEST OK %s\n" : "PS1ENGINE:ARSENALTEST FAIL %s\n", m);
        ok = CombateExtra_SelfTest(s_ot[0], OT_LENGTH, s_prim_pool[0], PRIM_POOL_SIZE, m, (int)sizeof m);
        printf(ok ? "PS1ENGINE:COMBATEXTRATEST OK %s\n" : "PS1ENGINE:COMBATEXTRATEST FAIL %s\n", m);
        ok = FisicaMundo_SelfTest(s_ot[0], OT_LENGTH, s_prim_pool[0], PRIM_POOL_SIZE, m, (int)sizeof m);
        printf(ok ? "PS1ENGINE:FISICAMUNDOTEST OK %s\n" : "PS1ENGINE:FISICAMUNDOTEST FAIL %s\n", m);
        ok = Coop2P_SelfTest(s_ot[0], OT_LENGTH, s_prim_pool[0], PRIM_POOL_SIZE, m, (int)sizeof m);
        printf(ok ? "PS1ENGINE:COOP2PTEST OK %s\n" : "PS1ENGINE:COOP2PTEST FAIL %s\n", m);
        ok = RpgLoja_SelfTest(s_ot[0], OT_LENGTH, s_prim_pool[0], PRIM_POOL_SIZE, m, (int)sizeof m);
        printf(ok ? "PS1ENGINE:RPGLOJATEST OK %s\n" : "PS1ENGINE:RPGLOJATEST FAIL %s\n", m);
        ok = HUD_LayoutSelfTest(s_ot[0], s_prim_pool[0], PRIM_POOL_SIZE, m, (int)sizeof m);
        printf(ok ? "PS1ENGINE:MINIMAPTEST OK %s\n" : "PS1ENGINE:MINIMAPTEST FAIL %s\n", m);
        ok = Motor2D_SelfTest(s_ot[0], OT_LENGTH, s_prim_pool[0], PRIM_POOL_SIZE, m, (int)sizeof m);
        printf(ok ? "PS1ENGINE:MOTOR2DTEST OK %s\n" : "PS1ENGINE:MOTOR2DTEST FAIL %s\n", m);
    }
    if (AUTOTESTES) Ps1_WalkSelfTest();
    if (AUTOTESTES) Ps1_JumpSelfTest();
    if (AUTOTESTES) Ps1_NavFloorSelfTest(SceneManager_GetActiveRoom()); /* na inicialização: refazer a grade custa caro no meio do jogo */
    if (AUTOTESTES) Ps1_Nav3SelfTest(SceneManager_GetActiveRoom());
    if (AUTOTESTES) Ps1_NavPilarSelfTest(SceneManager_GetActiveRoom()); /* H4: o inimigo contorna o pilar */
    if (AUTOTESTES) Ps1_PortalSelfTest();
    if (AUTOTESTES) Ps1_PortaPassaSelfTest();
    if (AUTOTESTES) Ps1_CharacterSelfTest();
    if (AUTOTESTES) Ps1_PaletteSelfTest();
    if (AUTOTESTES) Ps1_EnemyPaletteSelfTest();
    if (AUTOTESTES) Ps1_FaceSelfTest();
    if (AUTOTESTES) Ps1_SkinSelfTest();
    if (AUTOTESTES) Ps1_SkinPatchSelfTest();
    if (AUTOTESTES) Ps1_ExprSelfTest(); /* depois do rosto carregado (DT-312) */
    if (AUTOTESTES) Ps1_CharLoadSelfTest();
    if (AUTOTESTES) Ps1_CombatSelfTest();
    if (AUTOTESTES) Ps1_WeaponSelfTest();
    if (AUTOTESTES) {
        /* ENDINGTEST (25/10): "final N" escolhe as linhas do outro final N; 0 e fora da lista ficam com o do roteiro */
        uint32_t n0, nk, nx;
        bool ok = EndingLinesFor(0u, &n0) == g_GameFlow.ending_lines && n0 == g_GameFlow.ending_line_count &&
                  EndingLinesFor(g_GameFlowEndingCount + 1u, &nx) == g_GameFlow.ending_lines;
        for (uint32_t k = 1; k <= g_GameFlowEndingCount; k++)
            ok = ok && EndingLinesFor(k, &nk) == g_GameFlowEndings[k - 1u].lines && nk == g_GameFlowEndings[k - 1u].line_count;
        printf("PS1ENGINE:ENDING rolagem do final do roteiro: %u quadros (0 = cabe na tela)\n", (unsigned)EndingScrollFrames());
        if (g_GameFlowEndingCount == 0) printf("PS1ENGINE:ENDINGTEST SKIP o roteiro tem um final so\n");
        else printf(ok ? "PS1ENGINE:ENDINGTEST OK %u finais a mais, cada um com as suas linhas\n" : "PS1ENGINE:ENDINGTEST FAIL\n",
                    (unsigned)g_GameFlowEndingCount);
    }
    if (AUTOTESTES) Ps1_AiSelfTest();
#ifdef PS1_SELFTEST_GAMEPLAY
    if (AUTOTESTES) Ps1_InputSelfTest();
    if (AUTOTESTES) Ps1_PadSoltoSelfTest();
    if (AUTOTESTES) Ps1_CdRetrySelfTest(); /* 30/10: antes da linha do tempo do jogo (as leituras de CD não mexem nas fotos) */
    if (AUTOTESTES) Ps1_CdStreamSelfTest(); /* P33: o mesmo na leitura em segundo plano, com a tampa */
    if (AUTOTESTES) Ps1_PoisonSelfTest();
#endif
    PlayerCharacter_Init();
    if (AUTOTESTES) Ps1_StepSelfTest(); /* passos no ritmo dos pés (precisa dos clipes do jogador) */
    if (AUTOTESTES) Ps1_BlendSelfTest(); /* a mistura de animações e a inclinação (item 52d) */
    if (AUTOTESTES) Ps1_MaskSelfTest();  /* P28: a máscara por peça */
    if (AUTOTESTES) Ps1_RootSelfTest();  /* P28: o root motion */
    if (AUTOTESTES) Ps1_ShakeSelfTest(); /* o tremor da câmera (item 52d) */
    if (AUTOTESTES) Ps1_FollowCamSelfTest(); /* a câmera que segue e o modo foto (DT-191) */
    if (AUTOTESTES) Ps1_FootIkSelfTest(); /* o IK dos pés (DT-190) */
    if (AUTOTESTES) Ps1_IkGrandeSelfTest(); /* P05: pernas grandes sem estouro */
    if (AUTOTESTES) Ps1_MathFixSelfTest(); /* P04: a matemática fixa do math_fix.h */
#ifdef PS1_SELFTEST_GAMEPLAY
    if (AUTOTESTES) Ps1_TremerSelfTest(); /* o tremer dos scripts e a trilha de tremor das cenas (DT-192) */
#endif
    if (AUTOTESTES) Ps1_CutsceneSelfTest();
    if (AUTOTESTES) Ps1_CutCurvaSelfTest(); /* P37: a curva da câmera igual à do Studio */
    if (AUTOTESTES) Ps1_AreaSelfTest();     /* P34: as áreas de evento do roteiro */
    if (AUTOTESTES) Ps1_DuckSelfTest();
    if (AUTOTESTES) Ps1_FilmSelfTest(); /* o filme 3D (item 54d) no jogador, se uma cena usa */
    if (AUTOTESTES) Ps1_TrocaSelfTest(); /* F26: a troca suave de clipe */
#ifdef PS1_SELFTEST_CAPTURA
    if (AUTOTESTES) Ps1_CapturaSelfTest(); /* 31/10: o andar capturado (gate filme3d) */
#endif
    HUD_Init(); /* barra de vida: retrato do CD e estilo inicial do Studio */
#ifdef PS1_SELFTEST_GAMEPLAY
    if (AUTOTESTES) Ps1_HudSelfTest();
#endif

    const RoomDefinition *initial_room = SceneManager_GetActiveRoom();
    if (initial_room) {
        extern const uint8_t g_RoomVisualCfg[][5] __attribute__((weak));
        Atmosphere_ApplyWithFogColor((AtmospherePreset)initial_room->atmosphere, initial_room->fog_near, initial_room->fog_far, initial_room->fog_color);
        if (g_RoomVisualCfg) {
            for (uint32_t vi = 0; vi < g_WorldRoomCount; vi++) {
                if (g_WorldRooms[vi].id == initial_room->id) {
                    Atmosphere_SetRoomVisual(g_RoomVisualCfg[vi][1] ? 0u : 1u, (uint8_t)g_GameFlow.tex_error_px, 1u);
                    RoomRender_SetTextureCorrection(g_GameFlow.tex_error_px);
                    if (g_RoomVisualCfg[vi][3] > 0) Impact_SetRoomBudget(g_RoomVisualCfg[vi][3]);
                    CameraFollow_FreeSet(g_RoomVisualCfg[vi][4] ? 1 : 0, 0, 0);
                    break;
                }
            }
        }
    }
    /* a música começa pela tela (MusicForState no laço): a de início, depois a da sala */
    if (AUTOTESTES) Ps1_ScareSelfTest(); /* depois do banco de sons (SoundBank_Init) */
}

#if SCREEN_WIDTH_COUNT > 1
int16_t g_ScreenW = SCREEN_W_DEFAULT;
#endif

/* Troca a largura da tela no jogo (Opções): espera a GPU e o VSync, refaz os ambientes de vídeo (a VRAM das telas já
 * está reservada para a maior, SCREEN_W_MAX), o centro da GTE e a área da fonte da BIOS (o FntLoad zera os textos). */
void Screen_ApplyWidth(int16_t w) {
#if SCREEN_WIDTH_COUNT > 1
    if (w == g_ScreenW) return;
    DrawSync(0);
    VSync(0);
    g_ScreenW = w;
    Screen_DefaultEnvs(s_disp_env, s_draw_env);
    for (int i = 0; i < 2; i++) {
        s_draw_env[i].isbg = 1;
        setRGB0(&s_draw_env[i], 20, 24, 30);
    }
    SetGeomOffset(SCREEN_W / 2, SCREEN_H / 2);
    FntLoad(960, 256);
    FntOpen(FNT_X, FNT_Y, FNT_W, FNT_H, 0, 512);
#else
    (void)w;
#endif
}

void Ps1_InitSystem(void) {
    PS1_TRACE("INIT_BEGIN");
    Stack_Paint(); /* marca d'água da pilha: o que a pilha usar daqui em diante apaga a marca (stack_guard.h) */
    Options_Reset(); /* os valores do roteiro; o cartão pode trocar ao entrar no menu */
    Init_VideoAndPad();
    PS1_TRACE("INIT_GPU_GTE_PAD_OK");

    /* Inicializa fonte da BIOS antes de ligar a tela VEKTOR 32 Open System BIOS (elimina tela preta no boot) */
    FntLoad(960, 256);
    FntOpen(FNT_X, FNT_Y, FNT_W, FNT_H, 0, 512);
    BiosBoot_Begin(&s_bios_boot, s_disp_env, s_draw_env, s_ot[0], s_ot[1], OT_LENGTH,
                   s_prim_pool[0], s_prim_pool[1], PRIM_POOL_SIZE, &s_active_buf, SCREEN_W, SCREEN_H, BiosBootSkip);

    Init_SoundCdAssets();
    BiosBoot_Finish(&s_bios_boot, AUTOTESTES);

    /* Reabre a fonte da BIOS para interface e menu de silício após splash/boot */
    FntLoad(960, 256);
    FntOpen(FNT_X, FNT_Y, FNT_W, FNT_H, 0, 512); /* 36 colunas (30 na tela de 256), centrada (screen_config.h) */
#ifdef PS1_SELFTEST_GAMEPLAY
    Ps1_LoadingSelfTest(); /* depois da fonte da BIOS (a tela de carregamento escreve com ela) */
#endif

#ifdef PS1_SELFTEST_SALA
    Ps1_SalaRapida(); /* o gate rápido por sala: mede e fica parado */
#endif
    PlayOpening();
    Assets_VramCacheReset(); /* aberturas/FMVs podem sobrescrever VRAM antes da 1ª sala */
    /* Prepara e ativa a primeira sala do mundo pelo id dela (antes pedia a sala 0, que não existe, e só funcionava
     * porque a busca devolvia a primeira sala quando não achava o id) */
    StartFirstRoom();
}

/* Leitura de Entrada do Jogador com Bloqueio de Transição */
static void ProcessPlayerInput(fix16_t *pos_x, fix16_t *pos_z, SVECTOR *rot, uint32_t vblanks);

/*
 * PASSO FIXO DA FÍSICA: o jogador anda e a colisão empurra em passos de um quadro de vídeo (1/60 s ou 1/50 s), quantos
 * passaram desde o último laço (no máximo PHYS_MAX_STEPS: um travamento longo não vira um pulo atravessando paredes).
 * O resultado não depende de o jogo estar a 60 ou a 30 quadros por segundo.
 */
#define PHYS_MAX_STEPS 4u
static int32_t s_fall;   /* velocidade da queda (unidades por quadro; negativa = subindo no pulo), ver Collision_StepY */
static int32_t s_rest_y; /* altura em que o jogador estava parado (o chão de uma sala sem caixas de piso) */
static int32_t s_fall_start_y;
static const RoomPreBg *s_fundo_atual;

/* Tentáculos procedurais vivos da sala atual (Morpha / monstros / cipós, tentaculo.c) */
#define ROOM_MAX_TENTACLES 4
static TentaculoInst s_room_tentacles[ROOM_MAX_TENTACLES];
static uint8_t s_room_tentacle_count;
static const RoomDefinition *s_tentacle_room;

static void Tentaculos_EntrarSala(const RoomDefinition *room) {
    s_tentacle_room = room;
    s_room_tentacle_count = 0u;
    if (!room || !room->tentacles || room->tentacle_count == 0u) return;
    uint32_t n = room->tentacle_count;
    if (n > ROOM_MAX_TENTACLES) n = ROOM_MAX_TENTACLES;
    for (uint32_t i = 0u; i < n; i++) {
        const RoomTentacle *src = &room->tentacles[i];
        TentaculoInst *dst = &s_room_tentacles[i];
        SVECTOR bp = { src->bx, src->by, src->bz, 0 };
        SVECTOR tp = { src->tx, src->ty, src->tz, 0 };
        Tentaculo_Init(dst, bp, tp, src->nodes, src->length, src->semi);
        dst->amplitude   = src->amplitude;
        dst->r_base      = src->r_base;
        dst->r_tip       = src->r_tip;
        dst->curl_radius = src->curl_radius;
        dst->freq_q4     = src->freq_q4 > 0u ? src->freq_q4 : 16u;
        dst->col_base[0] = src->col_base[0];
        dst->col_base[1] = src->col_base[1];
        dst->col_base[2] = src->col_base[2];
        dst->col_tip[0]  = src->col_tip[0];
        dst->col_tip[1]  = src->col_tip[1];
        dst->col_tip[2]  = src->col_tip[2];
        Tentaculo_SetState(dst, (TentaculoEstado)src->mode, src->blend_q12);
    }
    s_room_tentacle_count = (uint8_t)n;
}

static void Tentaculos_Passo(const RoomDefinition *room, uint32_t vblanks, int32_t px, int32_t py, int32_t pz) {
    if (room != s_tentacle_room) Tentaculos_EntrarSala(room);
    if (s_room_tentacle_count == 0u) return;
    for (uint8_t i = 0u; i < s_room_tentacle_count; i++) {
        TentaculoInst *t = &s_room_tentacles[i];
        if (t->estado == TENT_LUNGE || t->estado == TENT_CURL) {
            int32_t dx = px - t->base_pos.vx;
            int32_t dz = pz - t->base_pos.vz;
            if (dx > -5120 && dx < 5120 && dz > -5120 && dz < 5120) {
                t->target_pos.vx = (int16_t)px;
                t->target_pos.vy = (int16_t)(py - 600);
                t->target_pos.vz = (int16_t)pz;
            }
        }
        Tentaculo_Update(t, vblanks);
    }
}

static void Tentaculos_Desenhar(void) {
    if (s_room_tentacle_count == 0u) return;
    const MATRIX *v = RoomRender_View();
    if (!v) return;
    for (uint8_t i = 0u; i < s_room_tentacle_count; i++) {
        Tentaculo_Draw(&s_room_tentacles[i], v, s_ot[s_active_buf], OT_LENGTH,
                       s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
    }
}

static void FundoPre_AplicarDaSala(const RoomDefinition *sala, int zona) {
    const RoomPreBg *bg = (sala && zona >= 0 && zona < (int)sala->cam_zone_count && sala->cam_zones && sala->cam_zones[zona].pre_bg)
        ? sala->cam_zones[zona].pre_bg
        : (sala ? sala->pre_bg : NULL);
    if (bg == s_fundo_atual) return;
    FundoPre_Reset();
    s_fundo_atual = bg;
    if (!bg || !bg->tim_left) return;
    StandardTexture tl = {0}, tr = {0};
    Assets_LoadTimToVram(bg->tim_left, &tl);
    if (bg->tim_right) Assets_LoadTimToVram(bg->tim_right, &tr);
    FundoPre_SetBackground(bg->tpage_left, bg->tpage_right, bg->clut, 0, 0, bg->is_15bit);
    if (bg->masks) {
        for (uint8_t i = 0; i < bg->mask_count && i < FUNDO_PRE_MAX_MASKS; i++) {
            const RoomBgMask *m = &bg->masks[i];
            uint8_t semi = (uint8_t)((m->flags & FUNDO_MASK_FLAG_SEMI) != 0u);
            if (m->flags & FUNDO_MASK_FLAG_POLY) {
                (void)FundoPre_AddPolyMask(m->px, m->py, m->pu, m->pv, m->otz, m->tpage, m->clut, semi);
            } else {
                (void)FundoPre_AddMaskEx(m->x, m->y, m->w, m->h, m->otz, m->u, m->v, m->tpage, m->clut, semi);
            }
        }
    }
    FundoPre_SetActive(1);
}

/* O jogador saiu da sala ou foi posto num lugar (porta, save, menu): esquece o pulo. */
static void PlayerLanded(void) {
    s_fall = 0;
    s_in_air = false;
    if (s_trav.on) s_in_aim = false; /* a pose de mira é do começo do voo */
    s_trav.on = false; /* porta, save ou menu no meio do voo: o voo acaba */
}

static void PlayerPhysics(const RoomDefinition *room, fix16_t *pos_x, fix16_t *pos_z, fix16_t *pos_y, SVECTOR *rot, uint32_t vblanks) {
    uint32_t steps = vblanks > PHYS_MAX_STEPS ? PHYS_MAX_STEPS : vblanks;
    if (steps == 0) {
        ProcessPlayerInput(pos_x, pos_z, rot, 0); /* lê o controle mesmo sem tempo passado */
        return;
    }
    bool jump = g_GameFlow.jump_enabled && Input_Pressed(&s_input, ACT_PULAR) != 0; /* um pulo por aperto (01/11: o jogo pode não ter) */
    for (uint32_t st = 0; st < steps; st++) {
        fix16_t old_x = *pos_x, old_z = *pos_z;
        ProcessPlayerInput(pos_x, pos_z, rot, 1);
        if (s_dbg_livre) { /* ED4b: a câmera livre: atravessa as paredes, sem gravidade; L1 sobe e R1 desce */
            const PADTYPE *p = Pad();
            int32_t vy = Fix16ToUnits(*pos_y);
            if (p && p->stat == 0 && !(p->btn & PAD_L1)) vy -= 40;
            if (p && p->stat == 0 && !(p->btn & PAD_R1)) vy += 40;
            *pos_y = UnitsToFix16(vy);
            s_fall = 0;
            continue;
        }
        int32_t ux = Fix16ToUnits(*pos_x), uz = Fix16ToUnits(*pos_z), uy = Fix16ToUnits(*pos_y), y0 = uy;
        /* AQ10: na água o passo fica mais lento pela fundura e o pulo, com o corpo afundado, vira o mergulho (segurado) */
        int32_t agua_q8 = Sea_WalkQ8(ux, uz, uy), dive = 0;
        if (agua_q8 < 256) {
            *pos_x = old_x + (fix16_t)(((int64_t)(*pos_x - old_x) * agua_q8) >> 8);
            *pos_z = old_z + (fix16_t)(((int64_t)(*pos_z - old_z) * agua_q8) >> 8);
            ux = Fix16ToUnits(*pos_x);
            uz = Fix16ToUnits(*pos_z);
            if (agua_q8 < 220) {
                dive = Input_Held(&s_input, ACT_PULAR);
                jump = false;
            }
        }
        if (!s_in_air) { s_rest_y = uy; s_fall_start_y = uy; }
        if (jump && Collision_TryJump(room, ux, uz, &uy, &s_fall, s_rest_y)) s_in_air = s_jump_start = true;
        jump = false;
        if (!s_in_air && Collision_BordaSegura(room, Fix16ToUnits(old_x), Fix16ToUnits(old_z), &ux, &uz, uy)) {
            *pos_x = old_x;
            *pos_z = old_z;
        }
        int32_t orig_ux = ux, orig_uz = uz;
        int held = Collision_KeepInRoom(room, &ux, &uz); /* não sai da sala (o robô de QA, item 52a) */
        if (Collision_Resolve(room, &ux, &uz, uy, COLLISION_RADIUS) || held) {
            /* DT-414: o vão é mais estreito que o jogador (os empurrões não acharam lugar): fica onde estava */
            if (Collision_Penetra(room, ux, uz, uy, COLLISION_RADIUS) &&
                !Collision_Penetra(room, Fix16ToUnits(old_x), Fix16ToUnits(old_z), uy, COLLISION_RADIUS)) {
                ux = Fix16ToUnits(old_x);
                uz = Fix16ToUnits(old_z);
                *pos_x = old_x;
                *pos_z = old_z;
            } else {
                if (ux != orig_ux) *pos_x = UnitsToFix16(ux);
                if (uz != orig_uz) *pos_z = UnitsToFix16(uz);
            }
        }
        {
            uint32_t dt_ms = vblanks * 1000u / (VideoHz() ? VideoHz() : 60u);
            int32_t dx_u = ux - Fix16ToUnits(old_x), dz_u = uz - Fix16ToUnits(old_z);
            int32_t fx0 = ux, fy0 = uy, fz0 = uz;
            Fisica_TryPush(room, ux, uy, uz, dx_u, dz_u);
            bool on_plat = false;
            Fisica_StepPlataformas(dt_ms, &ux, &uy, &uz, &on_plat);
            int32_t o2_dmg = 0;
            if (Fisica_UpdateAgua(ux, &uy, uz, (int16_t)dive, dt_ms, &o2_dmg)) {
                if (o2_dmg > 0) Combat_DamagePlayer(o2_dmg, false);
            }
            if (Fisica_UpdateEscada(&ux, &uy, &uz, s_input.forward, jump, dt_ms)) {
                s_fall = 0;
            } else if (jump && Fisica_TryLedgeGrab(room, ux, &uy, uz, rot->vy)) {
                s_fall = 0;
            }
            if (ux != fx0) *pos_x = UnitsToFix16(ux);
            if (uz != fz0) *pos_z = UnitsToFix16(uz);
            if (uy != fy0) *pos_y = UnitsToFix16(uy);
            (void)on_plat;
        }
        /* DT-439 (30/10): o NPC é sólido: sai do corpo dele (se o empurrão levar para dentro de uma parede, fica) */
        {
            int32_t nx = ux, nz = uz;
            int saiu = Npc_PushOut(&nx, &nz, COLLISION_RADIUS);
            saiu |= Combat_PushOut(&nx, &nz, COLLISION_RADIUS); /* EF40 (21/11): e do corpo dos inimigos */
            if (saiu && !Collision_Penetra(room, nx, nz, uy, COLLISION_RADIUS)) {
                ux = nx;
                uz = nz;
                *pos_x = UnitsToFix16(ux);
                *pos_z = UnitsToFix16(uz);
            }
        }
        /* degraus, rampas e andares: sobe o que está até um degrau acima dos pés, cai ao sair de cima */
        /* AQ10: no mar o nado (o empuxo, o mergulho, o fôlego) no lugar do passo de sempre; sem fôlego, 10 de vida por s */
        if (!Sea_Swim(room, ux, uz, &uy, &s_fall, dive)) Collision_StepY(room, ux, uz, &uy, &s_fall, s_rest_y);
        {
            static uint32_t s_afogando;
            if (Sea_Drowning() && ++s_afogando >= 60u) {
                s_afogando = 0;
                Combat_DamagePlayer(10, false);
            } else if (!Sea_Drowning())
                s_afogando = 0;
        }
        if (s_fall != 0) {
            if (!s_in_air || uy < s_fall_start_y) s_fall_start_y = uy;
            s_in_air = true;
        } else if (s_in_air) {
            s_in_air = false; /* pousou */
            if (g_FisAlturaDanoQueda > 0 && uy > s_fall_start_y) {
                int32_t drop = uy - s_fall_start_y;
                if (drop >= g_FisAlturaDanoQueda) {
                    int32_t dmg = 10 + ((drop - g_FisAlturaDanoQueda) >> 6);
                    if (dmg > 90) dmg = 90;
                    Combat_DamagePlayer(dmg, true);
                }
            }
        }
        if (uy != y0) *pos_y = UnitsToFix16(uy);
    }
}

#ifdef PS1_SELFTEST_GAMEPLAY


/*
 * AITEST: a IA por distância conta as vezes que cada inimigo pensou. Com o jogador a 40 m, 8 quadros = 2
 * atualizações (a cada 4); a 12 m, 4 (a cada 2); depois a sala volta ao começo (os inimigos no lugar).
 * PHYSTEST: o jogador correndo e girando por 60 quadros de vídeo chega ao mesmo lugar e ângulo andando a 60 laços
 * por segundo (1 quadro cada), a 30 (2) e a 15 (4): o passo fixo não depende da taxa do jogo.
 */
/*
 * JUMPANIMTEST: a animação do pulo. No ar, o jogador toca o clipe "pular" do personagem (recomeçando no pulo) e, no
 * chão, volta ao clipe de sempre; os inimigos da sala que andam têm o clipe "pular" (tocado quando estão no ar) e os
 * que voam não. O personagem volta ao estado de antes.
 */
static bool s_jump_pendente; /* (DT-404) o JUMPANIMTEST esperando a cena acabar */

#endif

static bool s_aim_was; /* mirava no passo anterior (a mira automática vira só ao começar a mirar) */

static int32_t s_folego_gasto; /* 01/11: o fôlego do jogador (Folego_Passo, game_combat.h) */
static uint8_t s_cansado;

static void ProcessPlayerInput(fix16_t *pos_x, fix16_t *pos_z, SVECTOR *rot, uint32_t vblanks) {
    s_in_move = s_in_run = s_in_aim = s_in_fire = false;
    if (SceneManager_IsInputLocked()) {
        return;
    }

    if (!s_input.connected) {
        return;
    }
    if (Combat_SyncActive()) {
        /* Bloco 2: na ação sincronizada o jogador fica preso de frente para o inimigo; no agarrão, X ou correr escapa */
        rot->vy = Combat_SyncPlayerYaw();
        if (Input_Pressed(&s_input, ACT_INTERAGIR) || Input_Pressed(&s_input, ACT_CORRER)) Combat_SyncMash();
        return;
    }
    if (Combat_PlayerDead() || Combat_PlayerReacting()) {
        return; /* caído ou recebendo um golpe: não anda nem atira */
    }

    /* Volta à tela de título (padrão START + SELECT; o botão vem do mapa de controles) */
    if (Input_Held(&s_input, ACT_TITULO)) {
        s_game_state = GAME_STATE_TITLE_MENU;
        s_menu_pad_cooldown = 20;
        return;
    }

    /*
     * Controle "tanque" (Resident Evil): girar no lugar, andar para onde o personagem olha, andar de lado; correr,
     * mirar (parado) e atirar. Os botões e o analógico vêm do mapa (input_map.c): frente, lado e giro em Q12, então
     * o analógico pela metade anda e gira pela metade. A frente vem da própria matriz da GTE (coluna Z de
     * RotMatrix). Velocidade em metros por segundo, pelo número de quadros de vídeo que passaram.
     */
    uint32_t hz = VideoHz();
    s_in_aim = s_input.aim;
    if (s_in_aim && !s_aim_was && Weapon_Ready()) Sound_Play("ENGAT"); /* Bloco 1: engatilhar ao levantar a arma */
    if (s_in_aim && !s_aim_was && g_Options.auto_aim) {
        /* mira automática (Opções): ao começar a mirar, vira para o inimigo mais perto à frente (até 60 graus) */
        int32_t a = Combat_AutoAim(Fix16ToUnits(*pos_x), Fix16ToUnits(*pos_z), rot->vy, 60);
        if (a >= 0) rot->vy = (int16_t)a;
    }
    s_aim_was = s_in_aim;
    s_in_fire = s_input.fire;
    if (!Weapon_Ready()) s_in_aim = s_in_fire = false; /* 25/10: sem a arma (o item do game_flow), nem mira nem tiro */
    /* G10 + Bloco 1: mirando, a frente sobe a mira para a cabeça e o trás desce para as pernas */
    Combat_SetAim(s_in_aim, s_input.forward > 2048 ? COMBAT_POSTURE_HIGH
                            : (s_input.forward < -2048 ? COMBAT_POSTURE_LOW : COMBAT_POSTURE_LEVEL));
    s_in_move = s_input.move;
    {
        /* 01/11: o fôlego (game_flow.json): correndo gasta, parado ou andando recupera; sem fôlego só anda e ofega */
        uint8_t antes = s_cansado;
        s_in_run = Folego_Passo(&s_folego_gasto, &s_cansado, s_input.run && s_in_move, g_GameFlow.stamina_ms,
                                g_GameFlow.stamina_recover_ms, (int32_t)(vblanks * 1000u / hz));
        if (s_cansado && !antes) { /* 10/11/2026: o ofego da vaga CANSA (a voz do jogador); o RESPIR antigo se o jogo não tem a nova */
            if (SoundBank_Find("CANSA") >= 0) Sound_Play("CANSA");
            else if (SoundBank_Find("RESPIR") >= 0) Sound_Play("RESPIR");
        }
    }
    rot->vy += (int16_t)((s_input.turn * 16 * (int32_t)vblanks) >> 12);
    rot->vy &= PS1_TRIG_LUT_MASK;
    if (!s_in_move) return;

    int32_t fwd = s_input.forward, side = s_input.side;
    MATRIX facing;
    RotMatrix(rot, &facing);
    /* andar e correr do roteiro (game_flow.json, mm/s; o padrão 1,4 e 4 m/s) em fix16 por segundo; de costas e de lado
     * mais devagar (0,9 m/s, ou o andar se for menor) */
    int32_t speed = PlayerSpeedFix16(s_in_run);
    if (fwd < 0 || (fwd == 0 && side != 0)) speed = (int32_t)FIX16_ONE * (g_GameFlow.walk_mms < 900 ? g_GameFlow.walk_mms : 900) / 1000;
    int32_t dist = speed / (int32_t)hz * (int32_t)vblanks;
    /* direção no mundo (Q12, até ~8192 na diagonal) vezes a distância do quadro */
    int32_t dx = (facing.m[0][2] * fwd + facing.m[0][0] * side) >> 12;
    int32_t dz = (facing.m[2][2] * fwd + facing.m[2][0] * side) >> 12;
    *pos_x += (fix16_t)((dx * dist) >> 12);
    *pos_z += (fix16_t)((dz * dist) >> 12);
}

/* O estado atual no Slot 0 (o atalho de salvar e, EF58, o comando "salvar" do roteiro: o autosave na sala ou no ponto) */
static int SalvarJogoAgora(fix16_t x, fix16_t y, fix16_t z, const SVECTOR *rot) {
    GameSavePayload save_data;
    save_data.magic = MEMCARD_GAME_MAGIC;
    save_data.version = 2;
    save_data.current_room = SceneManager_GetActiveRoom() ? SceneManager_GetActiveRoom()->id : 0;
    save_data.pos_x = (int32_t)x;
    save_data.pos_y = (int32_t)y;
    save_data.pos_z = (int32_t)z;
    save_data.rot_y = rot ? rot->vy : 0;
    save_data.health = (int16_t)Combat_PlayerHealth();
    save_data.flags = Interaction_Items() | (Cutscene_Seen() << 16); /* itens (bits 0-15) e cenas já vistas (16-31) */
    save_data.play_time_sec = TempoJogoSegundos();
    save_data.script_flags = Script_Flags();
    return MemCard_SaveGame(MEMCARD_SLOT_0, &save_data);
}

/* Atalhos de Salvamento e Carregamento Rápido em Memory Card */
static void ProcessMemCardShortcuts(fix16_t *pos_x, fix16_t *pos_y, fix16_t *pos_z, const SVECTOR *rot) {
    if (SceneManager_IsInputLocked()) return;
    /* uma operação por aperto (só no quadro em que a ação começa): gravar no cartão leva vários quadros; o "salvar" do
     * roteiro espera aqui o fade da sala acabar */
    bool save_combo = Input_Pressed(&s_input, ACT_SALVAR) || Script_TakeSalvar();
    bool load_combo = Input_Pressed(&s_input, ACT_CARREGAR);
    if (!save_combo && !load_combo) return;

    /* Salvar (padrão START + TRIANGLE): o estado atual no Slot 0 */
    if (save_combo) {
        int r = SalvarJogoAgora(*pos_x, *pos_y, *pos_z, rot);
        printf("PS1ENGINE:MEMCARD save r=%d\n", r);
        /* EF2 (21/11): o resultado para o jogador (antes só o printf) */
        const char *msg[1] = { Lang_Text(MemCard_Mensagem(r)) };
        Interaction_ShowMessage(msg, 1);
    }

    /* Carregar (padrão START + SQUARE): o estado salvo do Slot 0 */
    if (load_combo) {
        GameSavePayload load_data;
        if (MemCard_LoadGame(MEMCARD_SLOT_0, &load_data) == MEMCARD_STATUS_OK) {
            *pos_x = (fix16_t)load_data.pos_x;
            *pos_y = (fix16_t)load_data.pos_y;
            PlayerLanded();
            *pos_z = (fix16_t)load_data.pos_z;
            GarantirDiscoDaSala(load_data.current_room);
            if (!SceneManager_PrepareRoom(load_data.current_room)) SceneManager_PrepareRoom(FirstRoomId()); /* sala do save não existe mais: a primeira */
            SceneManager_SwapArenas();
            SaveConfereVersao(SceneManager_GetActiveRoom(), pos_x, pos_y, pos_z); /* H4: o save de outra versão do jogo não começa dentro de uma parede */
            Combat_SetPlayerHealth(load_data.health); /* a vida volta com o save */
            s_tempo_vbl = load_data.play_time_sec * VideoHz(); /* e o tempo jogado */
            Interaction_SetItems(load_data.flags & 0xFFFFu); /* e os itens */
            if (!MemCard_LoadInventory()) Inventory_FromBits(load_data.flags & 0xFFFFu); /* e as quantidades (save antigo: 1 de cada) */
            MemCard_LoadSpawns(); /* e os inimigos "uma vez só" já vencidos (save antigo: nenhum) */
            MemCard_LoadCaderno(); /* G9: e o caderno (save antigo: vazio) */
            Cutscene_SetSeen(load_data.flags >> 16);          /* e as cenas já vistas */
            Script_SetFlags(load_data.version >= 2 ? load_data.script_flags : 0u); /* e as flags dos scripts */
            MemCard_LoadScriptFlags(); /* 30/10: e as flags 33..255 (save antigo: desligadas) */
            MemCard_LoadJogo();        /* CP5b: e os bytes do código do jogo (save antigo: o jogo_carregar não vem) */
        }
    }
}

/*
 * H4 (27/10): o save de outra versão do jogo. A posição volta para um lugar bom da sala (dentro dos limites e fora das
 * caixas; senão a chegada de uma porta) e o TTY diz de que versão era o save. A mesma versão passa pela mesma conferência
 * (uma posição boa não muda).
 */
/* AU9 (16/11/2026, PS1-A09-ERR-001): a sala vem de quem chama. O "Continuar" do menu de título (ProcessTitleMenuAction)
 * não conferia a posição (só o carregar rápido conferia): o save de outra versão do jogo começava dentro de uma parede
 * por ali. A conferência usa só os dados fixos da sala (as caixas e as portas), então vale antes de ela carregar. */
static void SaveConfereVersao(const RoomDefinition *room, fix16_t *pos_x, fix16_t *pos_y, fix16_t *pos_z) {
    uint32_t conteudo = 0;
    char versao[MEMCARD_VERSAO_LEN];
    bool tem = MemCard_LoadVersao(&conteudo, versao);
    SVECTOR p;
    PlayerUnits(*pos_x, *pos_y, *pos_z, &p);
    int32_t x = p.vx, y = p.vy, z = p.vz;
    int mudou = MemCard_PosicaoSegura(room, &x, &y, &z);
    if (mudou) {
        *pos_x = UnitsToFix16(x);
        *pos_y = UnitsToFix16(y);
        *pos_z = UnitsToFix16(z);
    }
    printf("PS1ENGINE:SAVEVERSAO %s versao=%s conteudo=%08x agora=%08x posicao=%s\n",
           !tem ? "antigo" : (conteudo == MemCard_Assinatura() ? "igual" : "outra"), tem ? versao : "?", (unsigned)conteudo,
           (unsigned)MemCard_Assinatura(), mudou ? "corrigida" : "mantida");
}

/*
 * A medida das trocas de sala (22/10, TRANS): em vblanks (o relógio do console, 60 por segundo no NTSC), quanto durou
 * cada fase da transição e o pior quadro do caminho (um quadro longo é o jogo parado na tela). Uma linha no TTY por troca:
 *   PS1ENGINE:TRANS de=<sala|menu> para=<sala> porta=.. escurecer=.. carregar=.. clarear=.. total=.. pior_quadro=..
 * Cada quadro conta para a fase em que o jogo estava durante ele (a troca de sala e a sala nova preparada entram no
 * quadro em que acontecem).
 */
static struct {
    bool on;
    uint32_t de, para, last, total, pior;
    uint32_t fase[TRANSITION_STATE_FADE_IN + 1];
    TransitionState st;
    /* item 58, 0 (23/10): o "carregar" aberto: a leitura da sala do CD, as texturas, os modelos e o resto da preparação */
    uint32_t ler, tentativas, bytes, texturas, modelos, resto;
} s_trans;
static uint32_t s_trans_count; /* trocas medidas (o TRANSTEST olha) */

/* começa a medir: de = 0 é o menu */
static void TransMeasureBegin(uint32_t de, uint32_t para) {
    memset(&s_trans, 0, sizeof(s_trans));
    s_trans.on = true;
    s_trans.de = de;
    s_trans.para = para;
    s_trans.last = (uint32_t)VSync(-1);
    s_trans.st = SceneManager_GetTransitionState();
}

/* um quadro da troca: o tempo desde a última chamada vai para a fase em que o jogo estava; no fim, a linha TRANS */
static void TransMeasureFrame(TransitionState now) {
    if (!s_trans.on) return;
    uint32_t t = (uint32_t)VSync(-1), dt = t - s_trans.last;
    s_trans.last = t;
    s_trans.fase[s_trans.st] += dt;
    s_trans.total += dt;
    if (dt > s_trans.pior) s_trans.pior = dt;
    s_trans.st = now;
    if (now != TRANSITION_STATE_IDLE) return;
    s_trans.on = false;
    s_trans_count++;
    char de[12];
    if (s_trans.de == 0) strcpy(de, "menu");
    else sprintf(de, "%u", (unsigned)s_trans.de);
    printf("PS1ENGINE:TRANS de=%s para=%u porta=%u escurecer=%u carregar=%u clarear=%u total=%u pior_quadro=%u (vblanks, 60 por s)\n",
           de, (unsigned)s_trans.para, (unsigned)s_trans.fase[TRANSITION_STATE_DOOR_ANIM], (unsigned)s_trans.fase[TRANSITION_STATE_FADE_OUT],
           (unsigned)(s_trans.fase[TRANSITION_STATE_STREAMING] + s_trans.fase[TRANSITION_STATE_SWAP_AND_SPAWN]),
           (unsigned)(s_trans.fase[TRANSITION_STATE_FADE_IN] + s_trans.fase[TRANSITION_STATE_IDLE]), (unsigned)s_trans.total,
           (unsigned)s_trans.pior);
    /* o "carregar" aberto; a espera é o tempo mínimo da tela de carregamento (game_flow.json) que sobrou */
    uint32_t carregar = s_trans.fase[TRANSITION_STATE_STREAMING] + s_trans.fase[TRANSITION_STATE_SWAP_AND_SPAWN];
    uint32_t feito = s_trans.ler + s_trans.texturas + s_trans.modelos + s_trans.resto;
    printf("PS1ENGINE:TRANSFASES para=%u ler=%u (%u bytes, %u leitura%s) texturas=%u modelos=%u resto=%u espera=%u (vblanks)\n",
           (unsigned)s_trans.para, (unsigned)s_trans.ler, (unsigned)s_trans.bytes, (unsigned)s_trans.tentativas,
           s_trans.tentativas == 1u ? "" : "s", (unsigned)s_trans.texturas, (unsigned)s_trans.modelos, (unsigned)s_trans.resto,
           (unsigned)(carregar > feito ? carregar - feito : 0u));
}

/* Verificação e Disparo Contínuo de Portais do Grafo */
/* Portas: o jogador na área da porta vê "<botão>: ABRIR" e a porta só abre quando ele aperta "Interagir"; trancada sem
 * o item, mostra a mensagem. Devolve true se está numa porta (para a dica). */
static const PortalDefinition *s_portal_lock_msg;

static bool CheckAndTriggerPortals(fix16_t *pos_xp, fix16_t *pos_yp, fix16_t *pos_zp, bool pressed) {
    fix16_t pos_x = *pos_xp, pos_y = *pos_yp, pos_z = *pos_zp;
    SVECTOR player_pos;
    PlayerUnits(pos_x, pos_y, pos_z, &player_pos);

    const PortalDefinition *portal = NULL;
    if (!SceneManager_CheckPortalTrigger(&player_pos, &portal)) {
        s_portal_lock_msg = NULL;
        return false;
    }
    if (portal->transition_type == ROOM_TRANSITION_SEAMLESS) {
        /* sem tela de carregamento: passa andando, sem apertar nada */
        if (portal == s_seam_portal && SeamlessCrossed(SceneManager_GetActiveRoom(), portal, &player_pos))
            SeamlessCross(portal, pos_xp, pos_yp, pos_zp);
        return false;
    }
    if (portal->transition_type == ROOM_TRANSITION_PASSAGEM || portal->transition_type == ROOM_TRANSITION_CORTE_PRERENDER) {
        /* estrada, caminho ou passagem pré-renderizada: dispara automaticamente ao entrar na área */
        bool ok = Interaction_PortalAllowed(portal);
        if (!ok) {
            if (s_portal_lock_msg != portal) {
                s_portal_lock_msg = portal;
            }
            return false;
        }
        s_portal_lock_msg = NULL;
        SeamlessJobAbort();
        GarantirDiscoDaSala(portal->target_room_id);
        const RoomDefinition *from = SceneManager_GetActiveRoom();
        if (SceneManager_TriggerPortal(portal)) {
            TransMeasureBegin(from ? from->id : 0u, portal->target_room_id);
        }
        return false;
    }
    if (pressed && Interaction_PortalAllowed(portal)) {
        SeamlessJobAbort(); /* item 59b: a troca usa a mesma leitura do CD */
        GarantirDiscoDaSala(portal->target_room_id); /* Multi-CD: a sala do outro lado pode ser de outro disco */
        const RoomDefinition *from = SceneManager_GetActiveRoom();
        if (SceneManager_TriggerPortal(portal)) {
            Sound_Play("PORTA");
            s_door_model = Porta_GiraModelo(from, portal);
            TransMeasureBegin(from ? from->id : 0u, portal->target_room_id);
        }
    }
    return true;
}

static void BeginCutscene(const Cutscene *c, fix16_t *x, fix16_t *y, fix16_t *z, SVECTOR *rot);
static bool s_start_cut_pending; /* o "Novo jogo": a cena de abertura começa quando a sala inicial estiver pronta */

/*
 * A (22/10): a sala nova inteira preparada no quadro em que ela entra, ainda na tela de carregamento: a sala (as
 * texturas, os modelos e a luz pronta; o TMD que a troca leu do CD é aproveitado, sem ler de novo), os inimigos com os
 * personagens deles e os sprites. Antes isso acontecia no desenho do 1º quadro do clarear, com a imagem voltando.
 */
static void PrepareRoomForTransition(fix16_t *pos_x, fix16_t *pos_y, fix16_t *pos_z, SVECTOR *rot) {
    const RoomDefinition *room = SceneManager_GetActiveRoom();
    SceneArena *arena = SceneManager_GetActiveArena();
    uint32_t lidos = CdStream_GetBytesRead(), antes = RoomRender_PreloadedUsed();
#ifndef PS1_HOTRELOAD
    /* no modo ao vivo a sala pode vir do Studio (HotReload_ReadCdFile), não do CD: lê pelo caminho de sempre */
    if (room && room->tmd_asset_name && room->cell_count == 0 && CdStream_GetState() == CD_STREAM_COMPLETED) {
        RoomRender_SetPreloaded(room->tmd_asset_name, arena->base_ptr, lidos);
    }
#endif
    uint32_t t_ativar = (uint32_t)VSync(-1);
    RoomRender_Activate(room, arena->base_ptr, (uint32_t)arena->capacity);
    {
        const PortalDefinition *pp = SceneManager_PendingPortal();
        if (pp && pp->spawn_yaw >= 0 && rot) rot->vy = pp->spawn_yaw;
        int zona_chegada = (pp && pp->target_cam_zone >= 0)
            ? (int)pp->target_cam_zone
            : RoomRender_CameraZone(Fix16ToUnits(*pos_x), Fix16ToUnits(*pos_z));
        if (pp && pp->target_cam_zone >= 0) RoomRender_ForceCameraZone(zona_chegada);
        FundoPre_AplicarDaSala(room, zona_chegada);
        SkyOot_EnterRoom(room);
        Tentaculos_EntrarSala(room);
    }
    uint32_t ativar = (uint32_t)VSync(-1) - t_ativar, tex = RoomRender_ActivateTexVblanks();
    /* item 59a: a sala do outro lado de uma porta sem tela de carregamento, lida agora, ainda na tela de carregamento (a
     * reserva tem a sala de antes, não a de lá) */
    s_job.state = SEAMJOB_IDLE; /* item 59b: o trabalho da sala de antes acabou com a troca */
    s_seam_known_id = 0;
    SeamlessPrepare(room);
    s_trans.ler = SceneManager_ReadVblanks();
    s_trans.tentativas = SceneManager_ReadTries();
    s_trans.bytes = lidos;
    s_trans.texturas = tex;
    s_trans.modelos = ativar > tex ? ativar - tex : 0u;
    uint32_t t_resto = (uint32_t)VSync(-1);
    printf("PS1ENGINE:TRANSPREP sala=%u leitura %s, %u bytes, modelo %s (motivo %u)\n", room ? (unsigned)room->id : 0u,
           CdStream_GetState() == CD_STREAM_COMPLETED ? "completa" : "com erro", (unsigned)lidos,
           RoomRender_PreloadedUsed() != antes ? "aproveitado" : "lido de novo", (unsigned)RoomRender_PreloadMotivo());
    s_combat_room = room;
    Combat_EnterRoom(room);
    Sprites_EntrarSala(room ? (uint16_t)room->id : 0xFFFF);
    if (s_start_cut_pending) {
        s_start_cut_pending = false;
        BeginCutscene(Cutscene_Find(CUT_TRIGGER_START, StartRoomId(), 0, 0, 0), pos_x, pos_y, pos_z, NULL);
    }
    s_trans.resto = (uint32_t)VSync(-1) - t_resto;
#ifdef PS1_DIARIO
    {
        /* o diário de testes: a visita, a duração da troca até aqui e a gravação no cartão (a tela ainda preta) */
        uint32_t ate_aqui = 0;
        for (uint32_t f = 0; f <= TRANSITION_STATE_FADE_IN; f++) ate_aqui += s_trans.fase[f];
        Diario_Troca(s_trans.de, room ? room->id : 0u, ate_aqui);
        Diario_Gravar();
    }
#endif
}

/* Atualização por Frame das Transições, Streaming de CD e Áudio */
static void UpdateTransitionsAndStreaming(uint32_t vblanks, fix16_t *pos_x, fix16_t *pos_y, fix16_t *pos_z, SVECTOR *rot) {
    SVECTOR player_pos;
    PlayerUnits(*pos_x, *pos_y, *pos_z, &player_pos);

    TransitionState state = SceneManager_UpdateTransition(&player_pos, vblanks);
    if (state == TRANSITION_STATE_SWAP_AND_SPAWN || state == TRANSITION_STATE_FADE_IN) {
        *pos_x = UnitsToFix16(player_pos.vx);
        *pos_y = UnitsToFix16(player_pos.vy);
        PlayerLanded();
        *pos_z = UnitsToFix16(player_pos.vz);
    }
    if (state == TRANSITION_STATE_SWAP_AND_SPAWN) PrepareRoomForTransition(pos_x, pos_y, pos_z, rot);
    TransMeasureFrame(state);

    /* DT-417: um passo da música do CD por quadro (o UpdateFade já chama o Update; os dois andavam o fade em dobro) */
    CDAudio_UpdateFade();
}

/*
 * O IK dos pés do jogador (DT-190): o chão embaixo de cada sola da pose de agora (Collision_GroundY, as caixas de chão
 * da sala); o chão mais baixo que os pés abaixa o corpo inteiro e as pernas sobem até o chão delas (o pé só sobe). No
 * ar, numa cena e numa sala sem caixa de chão, nada muda.
 */
static int32_t s_ik_body;
static void PlayerFootIK(const CharInstance *const *layers, const int32_t *w, int n, MATRIX *world) {
    int32_t so[CHAR_LEGS_MAX][3], dy[CHAR_LEGS_MAX] = { 0 };
    const RoomDefinition *room = SceneManager_GetActiveRoom();
    int legs = (s_in_air || Cutscene_Active() || !room) ? 0 : Character_Soles(layers, w, n, so);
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
    s_ik_body = body;
    if (layers[0]) Character_SetFootIK(layers[0]->model, dy);
}

/* Renderização da Entidade do Jogador na Ordering Table */
static void RenderPlayerEntity(const SVECTOR *rot, fix16_t px, fix16_t py, fix16_t pz,
                               uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset) {
    MATRIX world_matrix;
    VECTOR translation;
    /* FR7 (21/11/2026, a revisão dos agy): Q16 para as unidades (1 m = 1024) por >> 6, o mesmo resultado do
     * (px * 1024) >> 16 sem o estouro da multiplicação a partir de 32 m da origem (o sinal virava) */
    translation.vx = (int32_t)(px >> 6);
    translation.vy = (int32_t)(py >> 6);
    translation.vz = (int32_t)(pz >> 6);
    s_jog_t = translation;

    /* a inclinação nas curvas (item 52d): o giro em volta da frente do personagem (o RotMatrix faz o Z primeiro) */
    SVECTOR leaned = *rot;
    leaned.vz = (int16_t)(leaned.vz + s_lean);
    RotMatrix(&leaned, &world_matrix);
    TransMatrix(&world_matrix, &translation);
    /* o jogador é visto pela câmera da sala (vista · mundo); sem câmera, a vista padrão é a identidade */
    if (s_has_player_char) {
        /* F62: o fantasma da fita tocada (o boneco do jogador, sem colisão, liso e somado à tela) */
        int32_t fx, fy, fz;
        int fg;
        s_fant_drawn = 0;
        s_fant_ok = !s_div_m2 && Fantasma_Quadro(&fx, &fy, &fz, &fg) != 0; /* F51: a fita anda uma vez, na metade de cima */
        if (s_fant_ok) {
            s_fant_pos[0] = fx;
            s_fant_pos[1] = fy - 768;
            s_fant_pos[2] = fz;
            MATRIX fm;
            SVECTOR fr = { 0, (int16_t)fg, 0, 0 };
            VECTOR ft;
            ft.vx = fx;
            ft.vy = fy;
            ft.vz = fz;
            RotMatrix(&fr, &fm);
            TransMatrix(&fm, &ft);
            if (RoomRender_SphereVisible(RoomRender_View(), fx, fy - 768, fz, COMBAT_CHAR_CULL_RADIUS))
                s_fant_drawn = Character_DrawFantasma(&s_player_char, &fm, RoomRender_View(), ot, OT_LENGTH, prim_pool, prim_offset,
                                                      PRIM_POOL_SIZE, 60, 90, 130);
        }
        /* fora da câmera (ex.: atrás dela): nem passa pela GTE */
        if (!RoomRender_SphereVisible(RoomRender_View(), translation.vx, translation.vy - 768, translation.vz, COMBAT_CHAR_CULL_RADIUS)) {
            s_player_drawn = 0;
            return;
        }
        /* personagem animado: as peças passam pela mesma rotina de desenho da sala (NCLIP, OT, luz, neblina) */
        const CharInstance *layers[BLEND_N];
        int32_t w[BLEND_N];
        int n = 1;
        layers[0] = &s_player_char;
        if (s_blend_on) n = PlayerBlend_Layers(layers, w); /* a mistura: as camadas com peso, a mais pesada primeiro (a base) */
        PlayerFootIK(layers, s_blend_on ? w : NULL, n, &world_matrix); /* o IK dos pés (DT-190) */
        {
            /* Bloco 1: a postura da mira (o tronco inclina 25 graus para a cabeça ou as pernas) e a cabeça olha o alvo */
            int pst = Combat_AimPosture();
            int32_t tilt = !s_in_aim ? 0 : (pst == COMBAT_POSTURE_HIGH ? 284 : (pst == COMBAT_POSTURE_LOW ? -284 : 0));
            int32_t look = s_in_aim ? Combat_AimLookDeg(translation.vx, translation.vz, rot->vy) * 4096 / 360 : 0;
            Character_SetAimPose(s_player_char.model, tilt, look);
            if (Combat_AimOnVital()) {
                /* o brilho no cano: 0,6 m à frente do peito, na altura da linha do tiro */
                int32_t fx = isin(rot->vy), fz = icos(rot->vy), h = Combat_AimHeight(pst);
                Impact_DrawGlint(RoomRender_View(), translation.vx + ((fx * 615) >> 12), translation.vy - h,
                                 translation.vz + ((fz * 615) >> 12), ot, OT_LENGTH, prim_pool, prim_offset, PRIM_POOL_SIZE);
            }
        }
        {
            /* a sombra no chão (23/10): no chão de baixo, mesmo no pulo */
            int32_t chao = 0;
            if (!Collision_GroundY(SceneManager_GetActiveRoom(), translation.vx, translation.vz, translation.vy, &chao)) chao = 0;
            Character_DrawShadow(translation.vx, chao, translation.vz, CHAR_SHADOW_RADIUS, RoomRender_View(), ot, OT_LENGTH, prim_pool,
                                 prim_offset, PRIM_POOL_SIZE);
        }
        if (s_blend_on) {
            s_player_drawn = Character_DrawBlend(layers, w, n, &world_matrix, RoomRender_View(), ot, OT_LENGTH, prim_pool,
                                                 prim_offset, PRIM_POOL_SIZE);
            s_player_pecas = Character_PecasDesenhadas(); /* F60 */
            s_player_tampas = Character_TampasDesenhadas();
            Character_SetAimPose(NULL, 0, 0);
            return;
        }
        s_player_drawn = Character_Draw(&s_player_char, &world_matrix, RoomRender_View(), ot, OT_LENGTH, prim_pool,
                                        prim_offset, PRIM_POOL_SIZE);
        s_player_pecas = Character_PecasDesenhadas(); /* F60 */
        s_player_tampas = Character_TampasDesenhadas();
        Character_SetAimPose(NULL, 0, 0);
        return;
    }
    MATRIX view_world;
    CompMatrix((MATRIX *)RoomRender_View(), &world_matrix, &view_world);
    Screen_SetGteMatrix(&view_world);

    for (int i = 0; i < 6; ++i) {
        long p, otz, flg;
        POLY_F4 *poly = (POLY_F4*)&prim_pool[*prim_offset];

        RotTransPers4(
            &s_cube_vertices[s_cube_faces[i][0]],
            &s_cube_vertices[s_cube_faces[i][1]],
            &s_cube_vertices[s_cube_faces[i][2]],
            &s_cube_vertices[s_cube_faces[i][3]],
            (long*)&poly->x0, (long*)&poly->x1,
            (long*)&poly->x2, (long*)&poly->x3,
            &p, &otz, &flg
        );

        if (p <= 0 || otz <= 0 || otz >= OT_LENGTH) {
            continue;
        }

        setPolyF4(poly);
        /* neblina da sala: DPCS com o IR0 do último RTPS (vértice 3), feito pela GTE */
        CVECTOR base = { (uint8_t)(s_face_colors[i] & 0xFF), (uint8_t)((s_face_colors[i] >> 8) & 0xFF),
                         (uint8_t)((s_face_colors[i] >> 16) & 0xFF), 0 };
        CVECTOR fogged;
        Atmosphere_FogColor(&base, &fogged);
        poly->r0 = fogged.r;
        poly->g0 = fogged.g;
        poly->b0 = fogged.b;

        AddPrim(ot + otz, poly);
        *prim_offset += sizeof(POLY_F4);
        if (*prim_offset >= (PRIM_POOL_SIZE - sizeof(POLY_F4))) {
            break;
        }
    }
}

/* Renderização da Porta 3D Durante Animação de Transição */
static void RenderDoorPrimitive(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset) {
    int16_t door_angle = SceneManager_GetDoorAngle();
    if (door_angle <= 0 || s_door_model) return;

    MATRIX door_matrix;
    SVECTOR door_rot = { 0, door_angle, 0, 0 };
    VECTOR door_pos = { 0, 0, 4096 };

    RotMatrix(&door_rot, &door_matrix);
    TransMatrix(&door_matrix, &door_pos);
    Screen_SetGteMatrix(&door_matrix);

    long p, otz, flg;
    if (*prim_offset + sizeof(POLY_F4) > PRIM_POOL_SIZE) return; /* FR7: o pool do quadro cheio (a porta fica de fora) */
    POLY_F4 *door_poly = (POLY_F4*)&prim_pool[*prim_offset];

    RotTransPers4(
        &s_door_vertices[0], &s_door_vertices[1],
        &s_door_vertices[2], &s_door_vertices[3],
        (long*)&door_poly->x0, (long*)&door_poly->x1,
        (long*)&door_poly->x2, (long*)&door_poly->x3,
        &p, &otz, &flg
    );

    if (otz > 0 && otz < OT_LENGTH) {
        setPolyF4(door_poly);
        CVECTOR base = { 160, 82, 45, 0 }, fogged;
        Atmosphere_FogColor(&base, &fogged);
        door_poly->r0 = fogged.r;
        door_poly->g0 = fogged.g;
        door_poly->b0 = fogged.b;
        AddPrim(ot + otz, door_poly);
        *prim_offset += sizeof(POLY_F4);
    }
}

/*
 * Roteiro do jogo (game_flow.json, gerado em game_flow_data.c): depois da logo da Sony (a BIOS desenha ao ligar),
 * tela de início com o título e "aperte START" piscando -> menu -> jogo -> área do final -> tela do final -> créditos
 * -> tela de início de novo. Fonte da BIOS: 36 colunas (FntOpen de 288 px; 30 na tela de 256).
 */
#define FLOW_COLUMNS FNT_COLS
static uint32_t s_flow_frames;        /* quadros de vídeo na tela atual (início e final) */
static bool s_credits_from_ending;    /* créditos depois do final voltam à tela de início; do menu, ao menu */
static bool s_start_held = true;      /* START já estava apertado (só vale apertar de novo) */

/* START apertado agora (borda): na tela de início e no final; a esteira não usa o controle de verdade */
static bool StartPressedNow(void) {
#ifdef PS1_SELFTEST_GAMEPLAY
    return false;
#else
    PADTYPE *pad = Pad();
    bool down = pad->stat == 0 && (!(pad->btn & PAD_START) || !(pad->btn & PAD_CROSS));
    bool pressed = down && !s_start_held;
    s_start_held = down;
    return pressed;
#endif
}

/* uma linha centrada na tela da BIOS (FNT_COLS colunas) */
static void FlowPrintCentered(const char *text) {
    text = Text_Ascii(text); /* a fonte da BIOS não tem acento */
    int len = (int)strlen(text);
    int pad = (FLOW_COLUMNS - len) / 2;
    static char spaces[36 + 1];
    int i = 0;
    for (; i < pad && i < FLOW_COLUMNS; i++) spaces[i] = ' ';
    spaces[i] = 0;
    FntPrint(-1, "%s%s\n", spaces, text);
}

static void EnterPressStart(void) {
    s_game_state = GAME_STATE_PRESS_START;
    s_flow_frames = 0;
    s_start_held = true;
}

static void ProcessPressStart(uint32_t vblanks) {
    s_flow_frames += vblanks;
    if (StartPressedNow()) {
        Sound_Play("MENUOK");
        s_game_state = GAME_STATE_TITLE_MENU;
        s_menu_pad_cooldown = 20;
    }
}

/* um texto do roteiro com o estilo do uso, centrado na linha row da fonte da BIOS; false = sem estilo */
static bool FlowDrawUse(int use, const char *text, int row, uint32_t t_ms) {
    const char *one[1] = { text };
    return Text_DrawUse(s_ot[s_active_buf], s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE,
                        use, one, 1, 16 + row * 8 + 4, true, t_ms);
}

static void RenderPressStart(void) {
    uint32_t t = s_flow_frames * 1000u / VideoHz();
    bool blink_on = (s_flow_frames / 30u) % 2u == 0u; /* pisca: meio segundo aceso, meio apagado */
    bool title = FlowDrawUse(TEXT_USE_TITLE, g_GameFlow.title, 8, t);
    /* "aperte START" com estilo: o efeito do estilo; sem efeito, pisca como antes */
    int st = Text_UseStyle(TEXT_USE_START);
    if (st >= 0 && (g_TextStyles[st].effect != TEXT_FX_NONE || blink_on)) FlowDrawUse(TEXT_USE_START, g_GameFlow.press_start, 15, t);
    bool footer = FlowDrawUse(TEXT_USE_FOOTER, g_GameFlow.footer, 23, t);
    Text_BiosPad(0);
    FntPrint(-1, "\n\n\n\n\n\n\n\n");
    if (!title) FlowPrintCentered(g_GameFlow.title);
    else FntPrint(-1, "\n");
    FntPrint(-1, "\n\n\n\n\n\n");
    if (st < 0 && blink_on) FlowPrintCentered(g_GameFlow.press_start);
    else FntPrint(-1, "\n");
    FntPrint(-1, "\n\n\n\n\n\n\n");
    if (!footer) FlowPrintCentered(g_GameFlow.footer);
    else FntPrint(-1, "\n");
    /* F1: a versão no pé da tela, para saber qual disco está no console */
    if (JOGO_VERSAO[0]) {
        FntPrint(-1, "\n\n");
        FlowPrintCentered(JOGO_VERSAO);
    }
}


/* ---- Vídeo gravado (FMV) ---- */
static bool StartPressedNow(void);
static void EnterEnding(void);

/* START ou X apertado agora (pular o vídeo); a esteira não aperta nada */
static bool FmvSkip(void) {
    if (!StartPressedNow()) return false;
    s_abertura_pulou = true;
    return true;
}

/* Toca o vídeo g_Videos[index]. O vídeo usa a memória das salas: a sala ativa é carregada de novo do CD depois, e a
 * música da sala volta. */
static void PlayGameVideo(int32_t index) {
    if (index < 0 || (uint32_t)index >= g_VideoCount) return;
    CDAudio_Stop();
    Music_CdBusy(); /* o vídeo usa o leitor: a música da sala volta depois */
    Fmv_Play((uint32_t)index, FmvSkip, NULL);
    s_seam_known_id = 0; /* o vídeo usou as arenas das salas (item 59a) */
    const RoomDefinition *room = SceneManager_GetActiveRoom();
    if (room) {
        SceneArena *arena = SceneManager_GetActiveArena();
        RoomRender_Activate(room, arena->base_ptr, (uint32_t)arena->capacity);
        Music_PlayRoom(room); /* o vídeo parou o CD-DA: a música da sala volta */
    }
}

/* ---- Cenas (cutscenes) ---- */
static bool s_ending_after_cut; /* a cena que toca agora é a "antes do final": quando acabar, vem o final */
static MATRIX s_cut_view;       /* a vista da câmera da cena (vai para a sala pela RoomRender_SetViewOverride) */

/* a cena acabou (ou o jogo saiu dela): volta a câmera da sala e o controle ao jogador */
/* G3: o "pular a cena" do menu de depuração (o disco de teste): vale no próximo quadro da cena */
static bool s_dbg_skip;

static void EndCutsceneView(void) {
    RoomRender_SetViewOverride(NULL);
    s_cut_clip = -1;
}

/* aplica a câmera e a trilha do jogador no instante atual da cena */
static void ApplyCutscenePose(fix16_t *x, fix16_t *y, fix16_t *z, SVECTOR *rot) {
    int32_t ax, ay, az;
    int16_t yaw;
    int clip;
    if (Cutscene_Actor(&ax, &ay, &az, &yaw, &clip)) {
        *x = (fix16_t)(ax * 64); /* unidades -> fix16 (1 unidade = 64) */
        *y = (fix16_t)(ay * 64);
        *z = (fix16_t)(az * 64);
        if (rot) rot->vy = yaw;
        s_cut_clip = clip;
    } else {
        s_cut_clip = CLIP_PARADO; /* cena sem trilha do jogador: ele fica parado onde está */
    }
    Cutscene_View(&s_cut_view);
    RoomRender_SetViewOverride(&s_cut_view);
}

static void BeginCutscene(const Cutscene *c, fix16_t *x, fix16_t *y, fix16_t *z, SVECTOR *rot) {
    if (!c) return;
    Cutscene_Start(c);
    if (c->video >= 0) {
        /* cena de vídeo: toca o vídeo inteiro (ou até pular) e acaba; a do final segue para o final no próximo quadro */
        PlayGameVideo(c->video);
        Cutscene_Finish();
        EndCutsceneView();
        if (s_ending_after_cut) {
            s_ending_after_cut = false;
            EnterEnding();
        }
        return;
    }
    ApplyCutscenePose(x, y, z, rot);
}

/* um quadro da cena: START (ou X) pula se ela deixar; no fim, a câmera volta e, se for a do final, vem o final */
static void UpdateCutscene(fix16_t *x, fix16_t *y, fix16_t *z, SVECTOR *rot, uint32_t vblanks) {
    bool pular = StartPressedNow() || s_dbg_skip;
    s_dbg_skip = false;
    if (!Cutscene_Update(vblanks, VideoHz(), pular)) {
        ApplyCutscenePose(x, y, z, rot);
        return;
    }
    EndCutsceneView();
    if (s_ending_after_cut) {
        s_ending_after_cut = false;
        EnterEnding();
    }
}

/* o jogador com os pés dentro da área do final (unidades, sala do final) termina o jogo */
static bool InEndingZone(fix16_t x, fix16_t y, fix16_t z) {
    const RoomDefinition *room = SceneManager_GetActiveRoom();
    if (g_GameFlow.ending_room == 0 || !room || room->id != g_GameFlow.ending_room) return false;
    const RoomAABB *b = &g_GameFlow.ending_box;
    int16_t ux = Fix16ToUnits(x), uy = Fix16ToUnits(y), uz = Fix16ToUnits(z);
    return ux >= b->min.vx && ux <= b->max.vx && uy >= b->min.vy && uy <= b->max.vy && uz >= b->min.vz && uz <= b->max.vz;
}

static void EnterEnding(void) {
#ifdef PS1_DIARIO
    Diario_Evento(DIARIO_EV_FINAL, SceneManager_GetActiveRoom() ? SceneManager_GetActiveRoom()->id : 0u, Script_EndingChoice(), 0);
    Diario_Gravar(); /* a tela do final ainda não desenhou nada: a trava do cartão não aparece */
#endif
    EndCutsceneView();
    s_game_state = GAME_STATE_ENDING;
#if defined(PS1_REPLAY)
    /* P2: a partida repetida chegou à tela do final (o gate "partida") */
    printf("PS1ENGINE:PARTIDA final quadro=%u\n", (unsigned)Tape_Frame());
#endif
    s_flow_frames = 0;
    s_start_held = true;
    Sound_Play("MENUOK");
    printf("PS1ENGINE:FLOW final sala=%u\n", (unsigned)g_GameFlow.ending_room);
}

static uint32_t EndingScrollFrames(void);

static void ProcessEnding(uint32_t vblanks) {
    s_flow_frames += vblanks;
    /* 25/10: o final que rola fica na tela até o texto passar inteiro (mais 1 s); o que cabe, o tempo do roteiro */
    uint32_t dura = g_GameFlow.ending_seconds * VideoHz(), rola = EndingScrollFrames();
    if (rola && rola + VideoHz() > dura) dura = rola + VideoHz();
    if (s_flow_frames >= dura || StartPressedNow()) {
        s_credits_scroll_y_q16 = 0;
        s_credits_wait_frames = 0;
        s_credits_from_ending = true;
        s_game_state = GAME_STATE_CREDITS;
    }
}

/* 25/10: as linhas do final escolhido (0 ou fora da lista = o do roteiro) */
static const char *const *EndingLinesFor(uint32_t choice, uint32_t *n) {
    if (choice >= 1u && choice <= g_GameFlowEndingCount && g_GameFlowEndings[choice - 1u].line_count > 0) {
        *n = g_GameFlowEndings[choice - 1u].line_count;
        return g_GameFlowEndings[choice - 1u].lines;
    }
    *n = g_GameFlow.ending_line_count;
    return g_GameFlow.ending_lines;
}

/*
 * 25/10: o texto do final que não cabe na tela rola de baixo para cima, como os créditos (o Hollow Creek tem finais de 12
 * linhas: com a linha em branco entre elas, 23 linhas não cabem nos 240 pontos). ENDING_SCROLL_PX_S pontos da tela de 240
 * linhas por segundo; o que cabe fica parado no meio, como antes.
 */
#define ENDING_SCROLL_PX_S 24
#define ENDING_FIT_PX      216 /* o bloco que passa disto (90% da altura) rola */

/* as linhas na tela (uma em branco entre elas) e a altura do bloco em pontos da tela de 240 linhas (0 sem estilo) */
static uint32_t EndingRows(const char **rows, uint32_t max, int *alto) {
    uint32_t n, k = 0;
    const char *const *ending = EndingLinesFor(Script_EndingChoice(), &n);
    for (uint32_t i = 0; i < n && k + 1u < max; i++) {
        if (i > 0) rows[k++] = "";
        rows[k++] = ending[i];
    }
    int st = Text_UseStyle(TEXT_USE_ENDING);
    *alto = st >= 0 ? (int)k * Text_LineStep(st) * 240 / SCREEN_H : 0;
    return k;
}

/* os quadros que a rolagem leva da entrada por baixo até a saída por cima (0 = cabe na tela) */
static uint32_t EndingScrollFrames(void) {
    static const char *rows[31];
    int alto;
    EndingRows(rows, 31u, &alto);
    if (alto <= ENDING_FIT_PX) return 0;
    return (uint32_t)(240 + alto) * VideoHz() / ENDING_SCROLL_PX_S;
}

static void RenderEnding(void) {
    uint32_t n;
    const char *const *ending = EndingLinesFor(Script_EndingChoice(), &n);
    /* com estilo: as linhas com uma em branco entre elas, no meio da tela; o bloco alto demais rola */
    if (Text_UseStyle(TEXT_USE_ENDING) >= 0) {
        static const char *lines[31];
        int alto;
        uint32_t k = EndingRows(lines, 31u, &alto);
        uint32_t ms = s_flow_frames * 1000u / VideoHz();
        if (alto > ENDING_FIT_PX) {
            int y = 240 - (int)(s_flow_frames * ENDING_SCROLL_PX_S / VideoHz());
            Text_DrawUse(s_ot[s_active_buf], s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE,
                         TEXT_USE_ENDING, lines, k, y, false, ms);
        } else {
            Text_DrawUse(s_ot[s_active_buf], s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE,
                         TEXT_USE_ENDING, lines, k, 120, true, ms);
        }
        return;
    }
    uint32_t top = n < 24u ? (24u - n * 2u) / 2u : 0u; /* linhas com uma em branco entre elas, no meio da tela */
    for (uint32_t i = 0; i < top; i++) FntPrint(-1, "\n");
    for (uint32_t i = 0; i < n; i++) {
        FlowPrintCentered(ending[i]);
        FntPrint(-1, "\n");
    }
}

/* fim dos créditos: depois do final volta ao início (jogo zerado); do menu, ao menu */
static void LeaveCredits(void) {
    s_credits_scroll_y_q16 = 0;
    s_credits_wait_frames = 0;
    if (s_credits_from_ending) {
        s_credits_from_ending = false;
        s_combat_room = NULL;  /* o próximo jogo começa com os inimigos vivos */
        PlayerCharacter_Init(); /* vida cheia */
        EnterPressStart();
    } else {
        s_game_state = GAME_STATE_TITLE_MENU;
    }
}

/* Renderização da Tela de Título e Menu com Orçamento de Silício */
/*
 * Continuar: só com um save válido no cartão. O cartão é lido uma vez ao entrar no menu (a BIOS bloqueia alguns
 * quadros); sem save, o botão fica apagado, o cursor pula por cima e apertar não faz nada.
 */
static bool s_menu_save_checked, s_menu_has_save;
static int s_menu_save_slot = MEMCARD_SLOT_0;
static int s_menu_save_status;
static GameSavePayload s_menu_save;
/* o inventário do save lido ao entrar no menu (item 48c): o Continuar e a gravação das opções usam este */
static uint16_t s_menu_inv[INVENTORY_ITEMS];
static bool s_menu_inv_ok;

static void TitleMenu_SaveInventory(void) {
    if (s_menu_inv_ok) Inventory_Set(s_menu_inv);
    else Inventory_FromBits(s_menu_save.flags & 0xFFFFu); /* save de antes das quantidades: 1 de cada item */
}

static void TitleMenu_CheckSave(void) {
    if (s_menu_save_checked) return;
    s_menu_save_checked = true;
    s_menu_save_status = MemCard_LoadGame(s_menu_save_slot, &s_menu_save);
    s_menu_has_save = s_menu_save_status == MEMCARD_STATUS_OK;
    Options saved;
    if (s_menu_has_save && MemCard_LoadOptions(&saved)) {
        g_Options = saved; /* as opções do jogador vêm com o save */
        Options_Apply();
    }
    if (s_menu_has_save) MemCard_LoadControls(); /* C2: e os botões trocados (save antigo: os do projeto) */
    s_menu_inv_ok = s_menu_has_save && MemCard_LoadInventory();
    if (s_menu_inv_ok) Inventory_Get(s_menu_inv);
}

static bool TitleMenu_Enabled(uint32_t i) {
    return i < g_TitleMenuButtonCount && (g_TitleMenuButtons[i].action != TITLE_MENU_ACTION_LOAD_GAME || s_menu_has_save);
}

/*
 * 01/11 (R7): o fundo da tela de início e do menu é a imagem da abertura do estúdio (o roteiro), lida para a arena livre
 * quando a tela abre e posta na tela a cada quadro depois de limpar (como a capa da sala de som). Sair para o jogo ou
 * para a sala de som usa a arena: a imagem é lida de novo na volta.
 */
static const uint16_t *s_menu_bg;
static int16_t s_menu_bg_w, s_menu_bg_h;
static bool s_menu_bg_lido;

static void MenuBg_Load(void) {
    s_menu_bg_lido = true;
    s_menu_bg = NULL;
    /* a imagem própria do título; sem ela, a da abertura, se for do jogo (o logo gerado não vira fundo) */
    const char *img = g_TitleImage ? g_TitleImage : (g_SplashDaEngine ? NULL : g_GameFlow.splash_image);
    if (!img) return;
    uint8_t *buf = SceneManager_GetStagingArena()->base_ptr;
    int n = Assets_ReadCdFile(img, buf, SCENE_ARENA_SIZE);
    const uint32_t *h = (const uint32_t *)buf;
    if (n > 20 && h[0] == 0x10 && (h[1] & 7) == 2) {
        const int16_t *b = (const int16_t *)(buf + 12);
        if (b[2] > 0 && b[3] > 0 && b[2] <= SCREEN_W && b[3] <= SCREEN_H && n >= 20 + b[2] * b[3] * 2) {
            s_menu_bg_w = b[2];
            s_menu_bg_h = b[3];
            s_menu_bg = (const uint16_t *)(buf + 20);
        }
    }
}

/* Depois de limpar a tela e antes das primitivas: a imagem centrada na área de desenho. */
static void MenuBg_Draw(const DRAWENV *env) {
    if (!s_menu_bg_lido) MenuBg_Load();
    if (!s_menu_bg) return;
    RECT r = { (int16_t)(env->clip.x + (env->clip.w - s_menu_bg_w) / 2), (int16_t)(env->clip.y + (env->clip.h - s_menu_bg_h) / 2),
               s_menu_bg_w, s_menu_bg_h };
    DrawSync(0);
    LoadImage(&r, (const uint32_t *)s_menu_bg);
}

/* Um retângulo liso (semitransparente: metade dele, metade do que está atrás) no índice z da OT. */
static void MenuBox(uint32_t *ot, uint8_t *pool, uint32_t *off, int z, int x0, int y0, int x1, int y1, uint8_t r, uint8_t g,
                    uint8_t b, bool semi) {
    if (*off + sizeof(POLY_F4) > PRIM_POOL_SIZE) return;
    POLY_F4 *p = (POLY_F4 *)&pool[*off];
    setPolyF4(p);
    setRGB0(p, r, g, b);
    setXY4(p, x0, y0, x1, y0, x0, y1, x1, y1);
    if (semi) setSemiTrans(p, 1);
    AddPrim(ot + z, p);
    *off += sizeof(POLY_F4);
}

/*
 * O menu (R7, 01/11): antes a barra andava 24 pixels por opção e o texto da BIOS 16, então ela saía do lugar a cada
 * opção para baixo. Agora cada opção tem a sua linha e a barra é calculada da mesma linha. Com as fontes do jogo: o
 * título no estilo do título e as opções no do "aperte START"; sem elas, a fonte da BIOS com a barra no passo dela.
 */
static void RenderTitleMenu(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset) {
    uint32_t t = s_flow_frames * 1000u / VideoHz();
    int st = Text_UseStyle(TEXT_USE_START);
    /* o véu: escurece a imagem do fundo para o texto ler (sem imagem, o fundo liso de sempre) */
    if (s_menu_bg) MenuBox(ot, prim_pool, prim_offset, OT_LENGTH - 2, 0, 0, SCREEN_W, SCREEN_H, 0, 0, 0, true);
    else MenuBox(ot, prim_pool, prim_offset, OT_LENGTH - 2, 0, 0, SCREEN_W, SCREEN_H, 16, 20, 34, false);
    if (st >= 0) {
        FlowDrawUse(TEXT_USE_TITLE, g_GameFlow.title, 6, t);
        /* as opções no estilo do "aperte START" sem o efeito dele (o deslizar começa 24 px abaixo: a opção ficava fora
         * da barra) */
        TextStyle so = g_TextStyles[st];
        so.effect = TEXT_FX_NONE;
        int x = so.align == TEXT_ALIGN_LEFT ? SX(24) : (so.align == TEXT_ALIGN_RIGHT ? SX(296) : SX(160));
        int passo = Text_LineStep(st) + SY(8);
        int y = SY(108);
        /* o painel atrás da lista: o texto lê por cima da imagem do fundo */
        MenuBox(ot, prim_pool, prim_offset, OT_LENGTH - 3, SX(56), y - SY(8), SX(264),
                y + (int)g_TitleMenuButtonCount * passo, 0, 0, 0, true);
        for (uint32_t i = 0; i < g_TitleMenuButtonCount; i++, y += passo) {
            char linha[48];
            const char *rotulo = g_TitleMenuButtons[i].label;
            bool sel = (int32_t)i == s_menu_selection;
            if (!TitleMenu_Enabled(i)) snprintf(linha, sizeof(linha), "(%s)", rotulo); /* apagado: Continuar sem save */
            else if (sel) snprintf(linha, sizeof(linha), "> %s <", rotulo);
            else snprintf(linha, sizeof(linha), "%s", rotulo);
            const char *uma[1] = { linha };
            Text_DrawStyle(ot, prim_pool, prim_offset, PRIM_POOL_SIZE, &so, uma, 1, x, y, t);
            if (sel) MenuBox(ot, prim_pool, prim_offset, OT_LENGTH - 4, SX(56), y - SY(3), SX(264), y + Text_LineStep(st) + SY(1),
                             110, 14, 10, true);
        }
        if (!FlowDrawUse(TEXT_USE_FOOTER, "D-PAD MOVER    X / START ESCOLHER", 27, t)) {
            Text_BiosPad(1);
            FntPrint(-1, "\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n  [D-PAD]: Mover   [X / START]: OK\n");
        }
        /* P32: a última gravação foi interrompida; o Continuar leva ao save anterior */
        if (s_menu_has_save && MemCard_CopiaRecuperada()) FntPrint(-1, "\n  %s\n", Lang_Text("O ULTIMO SAVE FALHOU: VOLTA O ANTERIOR"));
        return;
    }
    /* sem as fontes do jogo: a fonte da BIOS, 8 pixels por linha a partir de FNT_Y; a opção i fica na linha 6 + 2 i */
    MenuBox(ot, prim_pool, prim_offset, OT_LENGTH - 3, SX(32), FNT_Y + (6 + 2 * s_menu_selection) * 8 - 2, SX(288),
            FNT_Y + (6 + 2 * s_menu_selection) * 8 + 9, 35, 60, 120, false);
    FntPrint(-1, "\n  ================================\n");
    FlowPrintCentered(g_GameFlow.title);
    FntPrint(-1, "  ================================\n\n\n");
    for (uint32_t i = 0; i < g_TitleMenuButtonCount; i++) {
        if (!TitleMenu_Enabled(i)) {
            FntPrint(-1, "      (%s)\n\n", Text_Ascii(g_TitleMenuButtons[i].label)); /* apagado: Continuar sem save */
        } else if ((int32_t)i == s_menu_selection) {
            FntPrint(-1, "    >> %s <<\n\n", Text_Ascii(g_TitleMenuButtons[i].label));
        } else {
            FntPrint(-1, "       %s\n\n", Text_Ascii(g_TitleMenuButtons[i].label));
        }
    }
    FntPrint(-1, "\n\n  [D-PAD]: Mover   [X / START]: OK\n");
    /* P32: a última gravação foi interrompida; o Continuar leva ao save anterior */
    if (s_menu_has_save && MemCard_CopiaRecuperada()) FntPrint(-1, "\n  %s\n", Lang_Text("O ULTIMO SAVE FALHOU: VOLTA O ANTERIOR"));
    /* FntFlush acontece no laço principal, DEPOIS do DrawOTag (senão o fundo cobre o texto). */
}

/* Um passo do cursor (dir = -1 sobe, +1 desce), com a volta do fim ao começo, pulando os botões apagados */
static void TitleMenu_Step(int32_t dir) {
    int32_t n = (int32_t)g_TitleMenuButtonCount;
    for (int32_t k = 0; k < n; k++) {
        s_menu_selection = (s_menu_selection + dir + n) % n;
        if (TitleMenu_Enabled((uint32_t)s_menu_selection)) return;
    }
}

/* Navegação Vertical D-Pad no Menu de Título */
static void ProcessTitleMenuNav(const PADTYPE *pad) {
    if (s_menu_pad_cooldown > 0) {
        return;
    }
    if (!(pad->btn & PAD_UP)) {
        TitleMenu_Step(-1);
        s_menu_pad_cooldown = 10;
        Sound_Play("MENUMV");
    } else if (!(pad->btn & PAD_DOWN)) {
        TitleMenu_Step(1);
        s_menu_pad_cooldown = 10;
        Sound_Play("MENUMV");
    }
}

static void EnterOptions(void);

/* o carregamento sem porta com o lugar do jogador (fix16) como ponto de chegada: posto quando a sala nova entrar */
static bool StartLoadAt(uint32_t room_id, fix16_t x, fix16_t y, fix16_t z) {
    SVECTOR spawn;
    PlayerUnits(x, y, z, &spawn);
    return SceneManager_StartLoad(room_id, &spawn);
}

#if defined(PS1_DIARIO) || defined(PS1_SELFTEST_GAMEPLAY)
/*
 * G3 + G4 (27/10): o menu de depuração, só no disco de teste (o game_teste.cue, DIARIO=1; e no build do gate, para o
 * autoteste). L1 + L2 + R1 + R2 + SELECT abre e fecha (o jogo espera, como na mensagem). Os itens: ir para qualquer
 * sala, ficar invencível, pegar todos os itens, pular a cena, gravar no cartão o relato do testador (G4: um evento do
 * diário com a sala, a posição e a versão, e o diário gravado na hora) e ver a posição.
 */
#define DBG_SALA     0
#define DBG_DEUS     1
#define DBG_ITENS    2
#define DBG_CENA     3
#define DBG_RELATO   4
#define DBG_LIVRE    5 /* ED4b (21/11) */
#define DBG_LENTO    6
#define DBG_ARAME    7 /* F3 (28/11): o arame das caixas de colisão e das portas */
#define DBG_VRAM     8 /* F3: a VRAM inteira na tela */
#define DBG_FECHAR   9
#define DBG_COUNT    10
static bool s_dbg_open, s_dbg_god, s_dbg_arame, s_dbg_vram;
static int32_t s_dbg_sel, s_dbg_room;
static int32_t s_dbg_px __attribute__((unused)), s_dbg_pz __attribute__((unused)); /* usados só no disco de teste */
static const char *s_dbg_msg = "";

/* vai para a sala (o índice em g_WorldRooms), no meio do chão dela, pela troca de sala de sempre */
static bool Dbg_Warp(uint32_t idx) {
    if (idx >= g_WorldRoomCount || g_WorldRooms[idx].aabb_count == 0) return false;
    const RoomDefinition *r = &g_WorldRooms[idx];
    const RoomAABB *b = &r->aabbs[0];
    fix16_t x = UnitsToFix16((b->min.vx + b->max.vx) / 2), z = UnitsToFix16((b->min.vz + b->max.vz) / 2);
    return StartLoadAt(r->id, x, 0, z);
}

/* G4: o relato do testador no diário (a sala, a posição) e o diário gravado no cartão agora (0 = gravou) */
static int Dbg_Relato(int32_t x, int32_t z) {
    const RoomDefinition *r = SceneManager_GetActiveRoom();
    Diario_Linha("RELATO " JOGO_VERSAO); /* a linha antes: o relato fica como o último evento */
    Diario_Evento(DIARIO_EV_RELATO, r ? r->id : 0u, x, z);
    return Diario_Gravar();
}

__attribute__((unused)) static void Dbg_Input(const PADTYPE *pad, int32_t px, int32_t pz) {
    static uint32_t espera;
    if (espera) {
        espera--;
        return;
    }
    uint16_t down = (uint16_t)~pad->btn;
    if (down & PAD_UP) s_dbg_sel = (s_dbg_sel + DBG_COUNT - 1) % DBG_COUNT;
    else if (down & PAD_DOWN) s_dbg_sel = (s_dbg_sel + 1) % DBG_COUNT;
    else if ((down & (PAD_LEFT | PAD_RIGHT)) && s_dbg_sel == DBG_SALA && g_WorldRoomCount > 0)
        s_dbg_room = (s_dbg_room + ((down & PAD_LEFT) ? (int32_t)g_WorldRoomCount - 1 : 1)) % (int32_t)g_WorldRoomCount;
    else if (down & PAD_CROSS) {
        switch (s_dbg_sel) {
        case DBG_SALA: s_dbg_msg = Dbg_Warp((uint32_t)s_dbg_room) ? "INDO PARA A SALA" : "NAO DEU"; s_dbg_open = false; break;
        case DBG_DEUS: s_dbg_god = !s_dbg_god; Combat_SetGod(s_dbg_god); break;
        case DBG_ITENS: Interaction_SetItems(0xFFFFu); s_dbg_msg = "TODOS OS ITENS"; break;
        case DBG_CENA: s_dbg_skip = true; s_dbg_open = false; break;
        case DBG_RELATO: s_dbg_msg = Dbg_Relato(px, pz) == 0 ? "RELATO GRAVADO NO CARTAO" : "O CARTAO FALHOU"; break;
        case DBG_LIVRE: s_dbg_livre = !s_dbg_livre; break;
        case DBG_LENTO: s_dbg_lento = s_dbg_lento == 0u ? 4u : (s_dbg_lento == 4u ? 8u : 0u); s_dbg_lento_soma = 0; break;
        case DBG_ARAME: s_dbg_arame = !s_dbg_arame; break;
        case DBG_VRAM: s_dbg_vram = !s_dbg_vram; s_dbg_open = !s_dbg_vram; break; /* a VRAM fica na tela; o menu volta com o combo */
        default: s_dbg_open = false; break;
        }
    } else if (down & PAD_TRIANGLE) {
        s_dbg_open = false;
    } else {
        return;
    }
    espera = 10;
}

__attribute__((unused)) static void Dbg_Render(int32_t px, int32_t pz) {
    const RoomDefinition *r = SceneManager_GetActiveRoom();
    const RoomDefinition *alvo = s_dbg_room < (int32_t)g_WorldRoomCount ? &g_WorldRooms[s_dbg_room] : NULL;
    FntPrint(-1, "\n  == DEPURACAO (DISCO DE TESTE) ==\n\n");
    const char *nomes[DBG_COUNT] = { "SALA", "INVENCIVEL", "TODOS OS ITENS", "PULAR A CENA", "GRAVAR RELATO (CARTAO)",
                                     "CAMERA LIVRE (L1 SOBE, R1 DESCE)", "CAMERA LENTA", "ARAME DAS CAIXAS E PORTAS", "VER A VRAM",
                                     "FECHAR" };
    for (int32_t i = 0; i < DBG_COUNT; i++) {
        FntPrint(-1, i == s_dbg_sel ? "  >> %s" : "     %s", nomes[i]);
        if (i == DBG_SALA && alvo) FntPrint(-1, " %u %.14s", (unsigned)alvo->id, alvo->name ? Text_Ascii(alvo->name) : "");
        if (i == DBG_DEUS) FntPrint(-1, ": %s", s_dbg_god ? "SIM" : "NAO");
        if (i == DBG_LIVRE) FntPrint(-1, ": %s", s_dbg_livre ? "SIM" : "NAO");
        if (i == DBG_LENTO) FntPrint(-1, ": %s", s_dbg_lento == 0u ? "NAO" : (s_dbg_lento == 4u ? "1/4" : "1/8"));
        if (i == DBG_ARAME) FntPrint(-1, ": %s", s_dbg_arame ? "SIM" : "NAO");
        FntPrint(-1, "\n");
    }
    FntPrint(-1, "\n  SALA %u  X %d.%02d  Z %d.%02d\n  %s\n  %s\n", r ? (unsigned)r->id : 0u, (int)(px / 1024), (int)((px < 0 ? -px : px) % 1024 * 100 / 1024),
             (int)(pz / 1024), (int)((pz < 0 ? -pz : pz) % 1024 * 100 / 1024), JOGO_VERSAO, s_dbg_msg);
}

/* F3 (28/11/2026): o arame (LINE_F2) das caixas de colisão (verde) e das caixas das portas (amarelo) da sala, as 12 arestas
 * de cada uma pela câmera do jogo. Devolve quantas linhas entraram. */
static uint32_t Dbg_Arame(const RoomDefinition *r, const MATRIX *view, uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *off,
                          uint32_t pool_size) {
    if (!r) return 0;
    uint32_t n = 0;
    for (uint32_t k = 0; k < (uint32_t)r->collider_count + r->portal_count; k++) {
        int32_t a[3], b[3];
        uint8_t cr = 40, cg = 240, cb = 60;
        if (k < r->collider_count) {
            const RoomCollider *c = &r->colliders[k];
            a[0] = c->x0, a[1] = c->y0, a[2] = c->z0, b[0] = c->x1, b[1] = c->y1, b[2] = c->z1;
        } else {
            const RoomAABB *t = &r->portals[k - r->collider_count].trigger_box;
            a[0] = t->min.vx, a[1] = t->min.vy, a[2] = t->min.vz, b[0] = t->max.vx, b[1] = t->max.vy, b[2] = t->max.vz;
            cr = 250, cg = 220, cb = 40;
        }
        /* as 12 arestas: de cada um dos 8 cantos (bits x, y, z) para o vizinho que troca um eixo */
        for (int q = 0; q < 8; q++)
            for (int e = 0; e < 3; e++) {
                if (q & (1 << e)) continue;
                int q2 = q | (1 << e);
                n += (uint32_t)Impact_DrawLinha(view, (q & 1) ? b[0] : a[0], (q & 2) ? b[1] : a[1], (q & 4) ? b[2] : a[2], (q2 & 1) ? b[0] : a[0],
                                                (q2 & 2) ? b[1] : a[1], (q2 & 4) ? b[2] : a[2], cr, cg, cb, ot, ot_len, pool, off, pool_size);
            }
    }
    return n;
}

/* F3: a VRAM inteira (1024 x 512) na tela, em 8 páginas de 256 x 256 em 16 bits, cada uma em 80 x 80 (320 x 160 a
 * partir de y). Na frente de tudo (ot[0]). Devolve quantas primitivas entraram. */
static uint32_t Dbg_Vram(uint32_t *ot, uint8_t *pool, uint32_t *off, uint32_t pool_size, int16_t x0, int16_t y0, int16_t lado) {
    uint32_t n = 0;
    for (int p = 0; p < 8; p++) {
        if (*off + sizeof(POLY_FT4) > pool_size) break;
        POLY_FT4 *q = (POLY_FT4 *)(pool + *off);
        setPolyFT4(q);
        int16_t x = (int16_t)(x0 + (p % 4) * lado), y = (int16_t)(y0 + (p / 4) * lado);
        setXYWH(q, x, y, lado, lado);
        setUVWH(q, 0, 0, 255, 255);
        setRGB0(q, 128, 128, 128);
        q->tpage = getTPage(2, 0, (p % 4) * 256, (p / 4) * 256); /* 16 bits: uma página cobre 256 x 256 da VRAM */
        addPrim(ot, q);
        *off += sizeof(POLY_FT4);
        n++;
    }
    return n;
}
#endif

/* a sala já é a ativa e está preparada no desenho (a arena dela é a ativa): o menu não precisa ler nada do CD */
static bool RoomReadyForMenu(uint32_t room_id) {
    const RoomDefinition *r = WorldRooms_GetRoom(room_id);
    return r && SceneManager_GetActiveRoom() == r && RoomRender_ActiveRoom() == r;
}

/* Execução de Ações Confirmadas no Menu de Título */
static void ProcessTitleMenuAction(uint8_t action, fix16_t *pos_x, fix16_t *pos_y, fix16_t *pos_z) {
    if (action == TITLE_MENU_ACTION_LOAD_GAME && !s_menu_has_save) return; /* Continuar sem save: nada acontece */
    s_menu_save_checked = false; /* saiu do menu: na volta, o cartão é lido de novo */
    DebugOverlay_ResetFps();
    s_combat_room = NULL; /* jogo novo ou carregado: os inimigos da sala voltam vivos */
    Interaction_NewGame(); /* sem itens e sem mensagem (o carregar traz os itens do save) */
    Arsenal_Init();
    Rpg_NewGame();
    Boss_Clear();
    Proj_Reset();
    Defense_Reset();
    Fisica_Reset();
    Coop2P_SetMode(COOP2P_OFF, 0, 0, 0);
    Caderno_NovoJogo();    /* G9: o caderno vazio (o carregar traz o do save) */
    Enigma_Reset();
    Script_NewGame();      /* scripts: fila vazia, flags zeradas, e o evento "quando inicio" */
    RoomState_Reset();     /* nada escondido, girado ou apagado pelos scripts (22/10) */
    s_flash_on = g_GameFlow.flash_start_on != 0; /* lanterna como o roteiro manda */
    Combat_SetFlashlight(s_flash_on);
    Script_Post(SCRIPT_EV_INICIO, 0);
    Cutscene_NewGame();    /* nenhuma cena vista (o carregar traz as do save) */
    EndCutsceneView();
    if (action == TITLE_MENU_ACTION_NEW_GAME || action == TITLE_MENU_ACTION_LOAD_GAME) {
        TransMeasureBegin(0u, action == TITLE_MENU_ACTION_NEW_GAME ? StartRoomId() : s_menu_save.current_room);
        s_tempo_vbl = action == TITLE_MENU_ACTION_NEW_GAME ? 0u : s_menu_save.play_time_sec * VideoHz(); /* EF57 */
    }
    if (action == TITLE_MENU_ACTION_NEW_GAME) {
        /* onde o roteiro manda começar (unidades -> fix16: 1 unidade = 64) */
        *pos_x = (fix16_t)((int32_t)g_GameFlow.start_pos.vx * 64);
        *pos_y = (fix16_t)((int32_t)g_GameFlow.start_pos.vy * 64);
        PlayerLanded();
        *pos_z = (fix16_t)((int32_t)g_GameFlow.start_pos.vz * 64);
        GarantirDiscoDaSala(StartRoomId());
        /* D (22/10): pela tela de carregamento, como as portas (antes o menu parava enquanto a sala carregava e cortava
         * direto para o jogo); a cena de abertura começa quando a sala estiver pronta (PrepareRoomForTransition). A
         * sala inicial que já está pronta (a dos autotestes da abertura, a da volta ao menu) não é lida de novo: só os
         * inimigos (o desenho do 1º quadro, com a tela preta) e o clarear */
        if (RoomReadyForMenu(StartRoomId())) {
#ifdef PS1_DIARIO
            Diario_Troca(StartRoomId(), StartRoomId(), 0); /* a sala inicial já pronta não passa pela troca: conta a visita */
#endif
            SceneManager_StartFadeIn();
            BeginCutscene(Cutscene_Find(CUT_TRIGGER_START, StartRoomId(), 0, 0, 0), pos_x, pos_y, pos_z, NULL);
        } else if (StartLoadAt(StartRoomId(), *pos_x, *pos_y, *pos_z)) {
            s_start_cut_pending = true;
        } else {
            SceneManager_PrepareRoom(StartRoomId());
            SceneManager_SwapArenas();
            BeginCutscene(Cutscene_Find(CUT_TRIGGER_START, StartRoomId(), 0, 0, 0), pos_x, pos_y, pos_z, NULL);
        }
        s_game_state = GAME_STATE_PLAYING;
    } else if (action == TITLE_MENU_ACTION_LOAD_GAME) {
        /* o save lido (e conferido) ao entrar no menu */
        const GameSavePayload *load_data = &s_menu_save;
        *pos_x = (fix16_t)load_data->pos_x;
        *pos_y = (fix16_t)load_data->pos_y;
        PlayerLanded();
        *pos_z = (fix16_t)load_data->pos_z;
        GarantirDiscoDaSala(load_data->current_room);
        {
            /* AU9 (PS1-A09-ERR-001): a posição conferida como no carregar rápido (H4), na sala do save ou, se ela não
             * existe mais, na inicial (onde o jogo vai começar) */
            const RoomDefinition *sala = WorldRooms_GetRoom(load_data->current_room);
            SaveConfereVersao(sala ? sala : WorldRooms_GetRoom(StartRoomId()), pos_x, pos_y, pos_z);
        }
        /* D (22/10): pela tela de carregamento (ou só o clarear, se a sala do save já está pronta); a sala do save que
         * não existe mais vira a inicial */
        if (RoomReadyForMenu(load_data->current_room)) {
            SceneManager_StartFadeIn();
        } else if (!StartLoadAt(load_data->current_room, *pos_x, *pos_y, *pos_z) && !StartLoadAt(StartRoomId(), *pos_x, *pos_y, *pos_z)) {
            if (!SceneManager_PrepareRoom(load_data->current_room)) SceneManager_PrepareRoom(StartRoomId());
            SceneManager_SwapArenas();
        }
        Combat_SetPlayerHealth(load_data->health); /* a vida volta com o save */
        Interaction_SetItems(load_data->flags & 0xFFFFu);
        TitleMenu_SaveInventory(); /* e as quantidades do save */
        Cutscene_SetSeen(load_data->flags >> 16);
        s_game_state = GAME_STATE_PLAYING;
    } else if (action == TITLE_MENU_ACTION_CREDITS) {
        s_credits_scroll_y_q16 = 0;
        s_credits_wait_frames = 0;
        s_game_state = GAME_STATE_CREDITS;
    } else if (action == TITLE_MENU_ACTION_OPTIONS) {
        EnterOptions();
    } else if (action == TITLE_MENU_ACTION_SOUND_TEST) {
        EnterSoundTest();
    } else if (action == TITLE_MENU_ACTION_EXIT) {
        s_game_state = GAME_STATE_PRESS_START; /* "Sair": o jogo não desliga o PS1; volta à tela de início */
    } else {
        /* ação desconhecida: começa como jogo novo (nunca jogar sem sala) */
        GarantirDiscoDaSala(StartRoomId());
        SceneManager_PrepareRoom(StartRoomId());
        SceneManager_SwapArenas();
        s_game_state = GAME_STATE_PLAYING;
    }
}

/* Processamento Geral de Entrada na Tela de Título */
static void ProcessTitleMenuInput(fix16_t *pos_x, fix16_t *pos_y, fix16_t *pos_z) {
    TitleMenu_CheckSave();
    if (s_menu_pad_cooldown > 0) {
        s_menu_pad_cooldown--;
    }
#ifdef PS1_SELFTEST_GAMEPLAY
    /* esteira: o controle de verdade não vale (o emulador lê o teclado do PC); o roteiro escolhe "Novo jogo" */
    return;
#endif
    PADTYPE *pad = Pad();
    if (pad->stat != 0) return;

    ProcessTitleMenuNav(pad);

    if (s_menu_pad_cooldown == 0 && (!(pad->btn & PAD_CROSS) || !(pad->btn & PAD_START))) {
        s_menu_pad_cooldown = 20;
        uint8_t action = (s_menu_selection < (int32_t)g_TitleMenuButtonCount)
                         ? g_TitleMenuButtons[s_menu_selection].action : 1;
        if (TitleMenu_Enabled((uint32_t)s_menu_selection)) {
            Sound_Play("MENUOK");
            ProcessTitleMenuAction(action, pos_x, pos_y, pos_z);
        }
    }
}

/*
 * ---- Tela de Opções (menu → Opções) ----
 * Os itens que o roteiro liga (g_GameFlow.opt_items, Game Director → Estrutura do jogo) e "VOLTAR". Cima/baixo
 * escolhe, esquerda/direita muda (vale na hora), X no "CARTAO DE MEMORIA" abre a tela do cartão (e volta para cá),
 * triângulo ou "VOLTAR" volta ao menu. Se mudou algo e o cartão tem save, as opções vão para o cartão ao sair.
 */
static int32_t s_opt_sel;
static uint8_t s_opt_list[OPT_ITEM_COUNT + 1u]; /* os itens mostrados e o "VOLTAR" (= OPT_ITEM_COUNT) */
/* C2: a lista dos botões nas Opções (0 = fechada; 1 = escolhendo a ação; 2 = esperando o botão novo) */
static uint8_t s_remap;
static int32_t s_remap_sel; /* 0..INPUT_REMAP_COUNT (o último é "PADRAO DO JOGO") */
static uint32_t s_opt_count;
static bool s_opt_dirty;
static bool s_savemc_from_options;

static void EnterOptions(void) {
    s_opt_count = 0;
    for (uint32_t i = 0; i < OPT_ITEM_COUNT; i++) {
        if ((1u << i) == OPT_ITEM_IDIOMA && g_LangEnCount == 0u) continue; /* E3: sem a tradução, sem o item */
        if ((1u << i) == OPT_ITEM_RESOLUCAO && SCREEN_WIDTH_COUNT < 2) continue; /* nenhuma largura liberada */
        if (g_GameFlow.opt_items & (1u << i)) s_opt_list[s_opt_count++] = (uint8_t)i;
    }
    s_opt_list[s_opt_count++] = (uint8_t)OPT_ITEM_COUNT;
    if (!s_savemc_from_options) {
        s_opt_sel = 0;
        s_opt_dirty = false;
    }
    s_savemc_from_options = false;
    s_remap = 0; /* C2: a lista dos botões começa fechada */
    s_game_state = GAME_STATE_OPTIONS;
    s_menu_pad_cooldown = 15;
}

static void LeaveOptions(void) {
    if (s_opt_do_jogo) {
        /* EF1 (21/11): aberta pela pausa: volta ao jogo; as opções ficam na RAM e vão para o cartão no próximo save (o
         * save do menu, lido na tela de título, não é regravado por cima do jogo de agora) */
        s_opt_do_jogo = false;
        s_opt_dirty = false;
        s_game_state = GAME_STATE_PLAYING;
        s_menu_pad_cooldown = 15;
        return;
    }
    if (s_opt_dirty && s_menu_has_save) {
        /* com o save que já está no cartão (lido ao entrar no menu) */
        TitleMenu_SaveInventory(); /* o save regravado leva o inventário dele, não o da tela de título */
        int r = MemCard_SaveGame(s_menu_save_slot, &s_menu_save);
        printf("PS1ENGINE:OPTIONS gravadas no cartao (%d)\n", r);
    }
    s_opt_dirty = false;
    s_game_state = GAME_STATE_TITLE_MENU;
    s_menu_pad_cooldown = 15;
}

static void ProcessRemapInput(const PADTYPE *pad) {
    uint16_t down = (uint16_t)~pad->btn;
    if (s_remap == 2) {
        uint16_t b = down & (PAD_CROSS | PAD_SQUARE | PAD_TRIANGLE | PAD_CIRCLE | PAD_L1 | PAD_R1 | PAD_L2 | PAD_R2);
        if (!b) return;
        b &= (uint16_t)(0u - b); /* o primeiro botão apertado */
        if (Input_Rebind(g_InputRemap[s_remap_sel], b)) {
            s_opt_dirty = true;
            Sound_Play("MENUOK");
        } else {
            Sound_Play("MENUMV");
        }
        s_remap = 1;
        s_menu_pad_cooldown = 20;
        return;
    }
    int32_t n = INPUT_REMAP_COUNT + 1;
    if (down & PAD_UP) {
        s_remap_sel = (s_remap_sel + n - 1) % n;
        s_menu_pad_cooldown = 10;
        Sound_Play("MENUMV");
    } else if (down & PAD_DOWN) {
        s_remap_sel = (s_remap_sel + 1) % n;
        s_menu_pad_cooldown = 10;
        Sound_Play("MENUMV");
    } else if (down & (PAD_CROSS | PAD_START)) {
        if (s_remap_sel == INPUT_REMAP_COUNT) {
            Input_ResetBindings();
            s_opt_dirty = true;
        } else {
            s_remap = 2;
        }
        Sound_Play("MENUOK");
        s_menu_pad_cooldown = 20;
    } else if (down & PAD_TRIANGLE) {
        s_remap = 0;
        s_menu_pad_cooldown = 15;
    }
}

/* X no item escolhido: o cartão abre a tela dele; "VOLTAR" volta; os outros mudam para a direita */
static void OptionsActivate(void) {
    uint32_t item = s_opt_list[s_opt_sel];
    if (item == OPT_ITEM_COUNT) {
        LeaveOptions();
    } else if ((1u << item) == OPT_ITEM_BOTOES) {
        s_remap = 1;
        s_remap_sel = 0;
        s_menu_pad_cooldown = 15;
    } else if ((1u << item) == OPT_ITEM_CARTAO) {
        s_savemc_from_options = true;
        s_game_state = GAME_STATE_SAVEMC;
        s_menu_pad_cooldown = 15;
    } else if (Options_Change(item, 1)) {
        s_opt_dirty = true;
    }
}

/* Saída da tela do cartão: volta para as Opções se veio delas, senão para o menu */
static void LeaveSaveMc(void) {
    if (s_savemc_from_options) {
        EnterOptions();
    } else {
        s_game_state = GAME_STATE_TITLE_MENU;
    }
    s_menu_pad_cooldown = 20;
}

static void ProcessOptionsInput(void) {
    if (s_menu_pad_cooldown > 0) s_menu_pad_cooldown--;
#ifdef PS1_SELFTEST_GAMEPLAY
    return; /* esteira: o controle de verdade não vale; o OPTIONSTEST usa as funções */
#endif
    PADTYPE *pad = Pad();
    if (pad->stat != 0 || s_menu_pad_cooldown > 0) return;
    if (s_remap) {
        ProcessRemapInput(pad);
        return;
    }
    int32_t n = (int32_t)s_opt_count;
    if (!(pad->btn & PAD_UP)) {
        s_opt_sel = (s_opt_sel + n - 1) % n;
        s_menu_pad_cooldown = 10;
        Sound_Play("MENUMV");
    } else if (!(pad->btn & PAD_DOWN)) {
        s_opt_sel = (s_opt_sel + 1) % n;
        s_menu_pad_cooldown = 10;
        Sound_Play("MENUMV");
    } else if (!(pad->btn & PAD_LEFT) || !(pad->btn & PAD_RIGHT)) {
        uint32_t item = s_opt_list[s_opt_sel];
        if (item < OPT_ITEM_COUNT && Options_Change(item, !(pad->btn & PAD_LEFT) ? -1 : 1)) {
            s_opt_dirty = true;
            Sound_Play("MENUMV");
        }
        s_menu_pad_cooldown = 8;
    } else if (!(pad->btn & PAD_CROSS) || !(pad->btn & PAD_START)) {
        Sound_Play("MENUOK");
        s_menu_pad_cooldown = 15;
        OptionsActivate();
    } else if (!(pad->btn & PAD_TRIANGLE) || !(pad->btn & PAD_CIRCLE)) {
        LeaveOptions();
    }
}

static void RenderOptions(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset) {
    if (*prim_offset < (PRIM_POOL_SIZE - sizeof(POLY_F4) * 2)) {
        POLY_F4 *bg = (POLY_F4*)&prim_pool[*prim_offset];
        setPolyF4(bg);
        setRGB0(bg, 16, 20, 34);
        setXY4(bg, 0, 0, SCREEN_W, 0, 0, SCREEN_H, SCREEN_W, SCREEN_H);
        AddPrim(ot + (OT_LENGTH - 2), bg);
        *prim_offset += sizeof(POLY_F4);
        int16_t sel_y = (int16_t)SY(56 + (s_remap ? s_remap_sel : s_opt_sel) * 16);
        POLY_F4 *bar = (POLY_F4*)&prim_pool[*prim_offset];
        setPolyF4(bar);
        setRGB0(bar, 35, 60, 120);
        setXY4(bar, SX(24), sel_y, SX(296), sel_y, SX(24), (int16_t)(sel_y + SY(12)), SX(296), (int16_t)(sel_y + SY(12)));
        AddPrim(ot + 10, bar);
        *prim_offset += sizeof(POLY_F4);
    }
    FntPrint(-1, "\n  ================================\n");
    FlowPrintCentered(s_remap ? "BOTOES" : "OPCOES"); /* (o FlowPrintCentered traduz pelo Text_Ascii) */
    FntPrint(-1, "  ================================\n\n");
    if (s_remap) {
        /* C2: as ações e o botão de cada uma; o último volta ao padrão do jogo */
        for (int32_t i = 0; i <= INPUT_REMAP_COUNT; i++) {
            const char *name = Lang_Text(i < INPUT_REMAP_COUNT ? Input_ActionName(g_InputRemap[i]) : "PADRAO DO JOGO");
            const char *v = i < INPUT_REMAP_COUNT ? (s_remap == 2 && i == s_remap_sel ? "..." : Input_ButtonName(g_InputRemap[i])) : "";
            FntPrint(-1, i == s_remap_sel ? "  >> %-18s %s\n" : "     %-18s %s\n", name, v);
        }
        FntPrint(-1, "\n %s\n", Lang_Text(s_remap == 2 ? "APERTE O BOTAO NOVO" : "[X] trocar [TRIANGULO] voltar"));
        return;
    }
    for (uint32_t i = 0; i < s_opt_count; i++) {
        uint32_t item = s_opt_list[i];
        char v[16];
        v[0] = '\0';
        if (item < OPT_ITEM_COUNT) Options_ItemValue(item, v, sizeof(v));
        const char *name = item < OPT_ITEM_COUNT ? Options_ItemName(item) : Lang_Text("VOLTAR");
        if ((int32_t)i == s_opt_sel) {
            FntPrint(-1, "  >> %-18s %s\n", name, v);
        } else {
            FntPrint(-1, "     %-18s %s\n", name, v);
        }
    }
    FntPrint(-1, "\n %s\n %s\n", Lang_Text("[CIMA/BAIXO] item [ESQ/DIR] muda"), Lang_Text("[X] ok [TRIANGULO] voltar"));
    if (!s_menu_has_save) FntPrint(-1, " %s\n", Lang_Text("sem save: valem ate desligar"));
}

/* ---- Música de cada tela (music.json) ---- */
static GameFlowState s_music_state = (GameFlowState)255;
static bool s_music_gameover;
static const RoomDefinition *s_scare_room;

/* A tela mudou: a música dela (início, menu, final, créditos; no jogo, a da sala). Sem música para a tela, a que já
 * toca continua (ex.: créditos sem música própria seguem a do final). */
static void MusicForState(void) {
    if (s_game_state == s_music_state) return;
    s_music_state = s_game_state;
    s_music_gameover = false;
    Music_ResetChase();
    uint8_t t = 0;
    switch (s_game_state) {
    case GAME_STATE_PRESS_START: t = Music_UseTrack(MUSIC_USE_TITLE); Music_PlayTrack(t); break;
    case GAME_STATE_TITLE_MENU:
        t = Music_UseTrack(MUSIC_USE_MENU);
        if (!t) t = Music_UseTrack(MUSIC_USE_TITLE);
        Music_PlayTrack(t);
        break;
    case GAME_STATE_ENDING: Music_PlayTrack(Music_UseTrack(MUSIC_USE_ENDING)); break;
    case GAME_STATE_CREDITS: t = Music_UseTrack(MUSIC_USE_CREDITS); if (t) Music_PlayTrack(t); break;
    case GAME_STATE_PLAYING:
        s_scare_room = NULL; /* os sustos se armam na sala (laço do jogo) */
        Music_PlayRoom(SceneManager_GetActiveRoom());
        break;
    default: break; /* sala de som: o jogador escolhe; memory card: a música continua */
    }
}

/* ---- Sala de som (menu): as músicas do jogo com capa, título e duração ---- */
static int32_t s_snd_sel;
static uint32_t s_snd_sel_ms;                 /* quando a escolha mudou (efeito do título) */
#define SND_MAX_COVERS 13                     /* 13 x 18 KB cabem na arena livre de 256 KB */
static const uint16_t *s_snd_cover[SND_MAX_COVERS];

/* Lê as capas de todas as faixas de uma vez para a arena livre (a de preparar a próxima sala: no menu ninguém
 * carrega sala). Cada leitura do CD para a música do CD, então lê tudo de uma vez e a música volta depois. */
static uint32_t SoundTest_LoadCovers(void) {
    uint8_t *buf = SceneManager_GetStagingArena()->base_ptr;
    uint32_t used = 0, loaded = 0;
    for (uint32_t i = 0; i < SND_MAX_COVERS; i++) s_snd_cover[i] = NULL;
    for (uint32_t i = 0; i < g_MusicTrackCount && i < SND_MAX_COVERS; i++) {
        const char *cover = g_MusicTracks[i].cover;
        const uint32_t bytes = 20u + MUSIC_COVER_SIZE * MUSIC_COVER_SIZE * 2u;
        if (!cover || used + ((bytes + 2047u) & ~2047u) > SCENE_ARENA_SIZE) continue;
        int n = Assets_ReadCdFile(cover, buf + used, (int)(SCENE_ARENA_SIZE - used));
        const uint32_t *h = (const uint32_t *)(buf + used);
        const int16_t *wh = (const int16_t *)(buf + used + 16);
        if (n >= (int)bytes && h[0] == 0x10 && (h[1] & 7) == 2 && wh[0] == MUSIC_COVER_SIZE && wh[1] == MUSIC_COVER_SIZE) {
            s_snd_cover[i] = (const uint16_t *)(buf + used + 20);
            loaded++;
        }
        used += (bytes + 2047u) & ~2047u;
    }
    printf("PS1ENGINE:SOUNDROOM %u capas lidas\n", (unsigned)loaded);
    /* as leituras pararam a música: o Music_Tick retoma do ponto (Music_CdBusy foi avisado pelo assets.c) */
    return loaded;
}

/* X na sala de som: a música escolhida, do começo */
static void SoundTest_Play(int32_t sel) {
    Music_Restart(g_MusicTracks[sel].cd_track); /* do começo, mesmo se já era ela (XA ou CD-DA) */
}

static void EnterSoundTest(void) {
    s_game_state = GAME_STATE_SOUNDTEST;
    s_snd_sel = 0;
    s_snd_sel_ms = Text_NowMs();
    s_menu_pad_cooldown = 20;
    SoundTest_LoadCovers();
}

/* A capa da faixa escolhida vai direto para a tela (depois de limpar, antes das primitivas), à direita da lista. */
static void SoundTest_DrawCover(const DRAWENV *env) {
    if (s_snd_sel < 0 || s_snd_sel >= SND_MAX_COVERS || !s_snd_cover[s_snd_sel]) return;
    RECT r = { (int16_t)(env->clip.x + 208), (int16_t)(env->clip.y + 40), MUSIC_COVER_SIZE, MUSIC_COVER_SIZE };
    DrawSync(0);
    LoadImage(&r, (const uint32_t *)s_snd_cover[s_snd_sel]);
}

static void ProcessSoundTest(void) {
    if (s_menu_pad_cooldown > 0) {
        s_menu_pad_cooldown--;
        return;
    }
#ifdef PS1_SELFTEST_GAMEPLAY
    return;
#endif
    PADTYPE *pad = Pad();
    if (pad->stat != 0 || g_MusicTrackCount == 0) {
        if (pad->stat == 0 && !(pad->btn & PAD_TRIANGLE)) s_game_state = GAME_STATE_TITLE_MENU;
        return;
    }
    if (!(pad->btn & PAD_UP)) {
        s_snd_sel = s_snd_sel > 0 ? s_snd_sel - 1 : (int32_t)g_MusicTrackCount - 1;
        s_snd_sel_ms = Text_NowMs();
        Sound_Play("MENUMV");
        s_menu_pad_cooldown = 10;
    } else if (!(pad->btn & PAD_DOWN)) {
        s_snd_sel = s_snd_sel + 1 < (int32_t)g_MusicTrackCount ? s_snd_sel + 1 : 0;
        s_snd_sel_ms = Text_NowMs();
        Sound_Play("MENUMV");
        s_menu_pad_cooldown = 10;
    } else if (!(pad->btn & PAD_CROSS)) {
        SoundTest_Play(s_snd_sel);
        s_menu_pad_cooldown = 20;
    } else if (!(pad->btn & PAD_START)) {
        Music_PlayTrack(0);
        s_menu_pad_cooldown = 20;
    } else if (!(pad->btn & PAD_TRIANGLE) || !(pad->btn & PAD_CIRCLE)) {
        Sound_Play("MENUOK");
        s_game_state = GAME_STATE_TITLE_MENU;
        s_menu_pad_cooldown = 20;
    }
}

static void RenderSoundTest(void) {
    FntPrint(-1, "\n            SALA DE SOM\n\n");
    if (g_MusicTrackCount == 0) {
        FntPrint(-1, "  O jogo ainda nao tem musicas.\n  (aba Musicas do Studio)\n\n  TRIANGULO: voltar\n");
        return;
    }
    /* a lista à esquerda (a capa fica à direita, de x 208 a 304) */
    const int rows = 14;
    int first = s_snd_sel - rows / 2;
    if (first > (int)g_MusicTrackCount - rows) first = (int)g_MusicTrackCount - rows;
    if (first < 0) first = 0;
    uint8_t playing = CDAudio_GetCurrentTrack();
    int printed = 0;
    for (int i = first; i < first + rows && i < (int)g_MusicTrackCount; i++, printed++) {
        const MusicTrack *t = &g_MusicTracks[i];
        static char title[16];
        const char *a = Text_Ascii(t->title);
        int n = 0;
        for (; a[n] && n < 13; n++) title[n] = a[n];
        title[n] = 0;
        FntPrint(-1, "%s%s%02u %-13s%u:%02u\n", i == s_snd_sel ? ">" : " ", t->cd_track == playing ? "*" : " ", (unsigned)t->cd_track, title,
                 (unsigned)(t->seconds / 60u), (unsigned)(t->seconds % 60u));
    }
    for (; printed < rows + 3; printed++) FntPrint(-1, "\n");
    /* o título inteiro embaixo: com o estilo das legendas (fonts.json), senão na fonte da BIOS */
    const MusicTrack *sel = &g_MusicTracks[s_snd_sel];
    const char *one[1] = { sel->title };
    if (!Text_DrawUse(s_ot[s_active_buf], s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE,
                      TEXT_USE_SUBTITLE, one, 1, 176, false, Text_NowMs() - s_snd_sel_ms)) {
        FntPrint(-1, " %.34s\n", Text_Ascii(sel->title));
    } else {
        FntPrint(-1, "\n");
    }
    FntPrint(-1, "\n\n\n X: tocar  START: parar  TRIANGULO: voltar\n");
}

/* Processamento de Entrada do Rolador de Créditos */
static void ProcessCreditsInput(void) {
#ifdef PS1_SELFTEST_GAMEPLAY
    /* esteira: sem controle; os créditos correm 8x para o roteiro chegar ao fim */
    s_credits_scroll_y_q16 += g_CreditsDefinition.scroll_speed_q16 * 8;
    return;
#endif
    PADTYPE *pad = Pad();
    if (pad->stat != 0) return;

    if (g_CreditsDefinition.allow_skip && (!(pad->btn & PAD_CROSS) || !(pad->btn & PAD_START))) {
        LeaveCredits();
        return;
    }

    int32_t speed = g_CreditsDefinition.scroll_speed_q16;
    if (!(pad->btn & PAD_R1) || !(pad->btn & PAD_RIGHT)) {
        speed = (speed * 3);
    }
    s_credits_scroll_y_q16 += speed;
}

/* Renderização Bare-Metal dos Créditos Finais com BIOS FntPrint */
static void RenderCredits(void) {
    int32_t cur_y_px = s_credits_scroll_y_q16 >> 16;
    int32_t screen_h = 240;
    int32_t line_y = screen_h - cur_y_px;

    FntPrint(-1, "\n\n");
    for (uint32_t i = 0; i < g_CreditsDefinition.line_count; i++) {
        const Ps1CreditsLine *cl = &g_CreditsDefinition.lines[i];
        if (line_y >= -16 && line_y <= screen_h) {
            if (cl->style == 1) {
                FntPrint(-1, "      *** %s ***\n", cl->text);
            } else if (cl->style == 2) {
                FntPrint(-1, "    -- %s --\n", cl->text);
            } else if (cl->style == 3) {
                FntPrint(-1, "        (%s)\n", cl->text);
            } else {
                FntPrint(-1, "      %s\n", cl->text);
            }
        }
        line_y += 16;
    }

    int32_t total_h = (int32_t)(g_CreditsDefinition.line_count * 16);
    if (cur_y_px > total_h + screen_h) {
        s_credits_wait_frames++;
        if (s_credits_wait_frames >= g_CreditsDefinition.auto_return_delay_frames) LeaveCredits();
    }

    FntPrint(-1, "\n   [X / START]: Sair   [R1]: 3x FF\n");
    /* FntFlush acontece no laço principal, DEPOIS do DrawOTag (senão o fundo cobre o texto). */
}

/* Resultado da última gravação feita pela tela de Memory Card */
static int s_mc_last_result;
static bool s_mc_has_result, s_mc_confirma; /* EF2: o segundo aperto grava por cima do jogo salvo */

/* Processamento de Entrada da Tela de Memory Card Bare-Metal */
static void ProcessSaveMcInput(PADTYPE *pad) {
    if (s_menu_pad_cooldown > 0) {
        s_menu_pad_cooldown--;
    }
    if (pad->stat != 0) return;

    if (s_menu_pad_cooldown == 0 && (!(pad->btn & PAD_CROSS) || !(pad->btn & PAD_START)) && s_menu_has_save && !s_mc_confirma) {
        /* EF2 (21/11): já há um jogo salvo no cartão: o primeiro aperto pede a confirmação, o segundo grava por cima */
        s_mc_confirma = true;
        s_menu_pad_cooldown = 20;
    } else if (s_menu_pad_cooldown == 0 && (!(pad->btn & PAD_CROSS) || !(pad->btn & PAD_START))) {
        s_mc_confirma = false;
        GameSavePayload payload;
        payload.magic = MEMCARD_GAME_MAGIC;
        payload.version = 1;
        payload.current_room = SceneManager_GetActiveRoom() ? SceneManager_GetActiveRoom()->id : 0;
        payload.pos_x = 0;
        payload.pos_y = 0;
        payload.pos_z = TO_FIX16(8);
        payload.rot_y = 0;
        payload.health = 100;
        payload.flags = Interaction_Items() | (Cutscene_Seen() << 16);
        payload.play_time_sec = TempoJogoSegundos();
        payload.checksum = MemCard_CalculateChecksum(&payload);

        s_mc_last_result = MemCard_SaveGame(MEMCARD_SLOT_0, &payload);
        s_mc_has_result = true;
        s_menu_pad_cooldown = 20;
    } else if (s_menu_pad_cooldown == 0 && !(pad->btn & PAD_TRIANGLE)) {
        s_mc_confirma = false;
        LeaveSaveMc();
    }
}

/* Renderização Bare-Metal da Tela de Memory Card com BIOS FntPrint */
static void RenderSaveMcScreen(void) {
    FntPrint(-1, "\n  ================================\n");
    FntPrint(-1, "        === CARTAO DE MEMORIA ===\n"); /* EF2 (21/11): sem o nome da marca (publicar-jogo) */
    FntPrint(-1, "  ================================\n\n");
    FntPrint(-1, "  TITLE: %s\n", g_SaveMcTitle);
    FntPrint(-1, "  FILE:  %s\n", g_SaveMcFileName);
    FntPrint(-1, "  ICON FRAMES: %d | BLOCKS: %d (8 KB)\n", g_SaveMcHeader[2] & 0x0F, g_SaveMcHeader[3]);
    if (s_mc_confirma) {
        FntPrint(-1, "  %s\n  %s\n\n", Text_Ascii(Lang_Text("JA HA UM JOGO SALVO.")), Text_Ascii(Lang_Text("APERTE X DE NOVO PARA GRAVAR POR CIMA")));
    } else if (s_mc_has_result) {
        FntPrint(-1, "  %s\n\n", Text_Ascii(Lang_Text(MemCard_Mensagem(s_mc_last_result)))); /* EF2: o motivo, não só "FALHOU" */
    } else {
        FntPrint(-1, "\n");
    }
    FntPrint(-1, "  [CROSS/START] SALVAR NO SLOT 1\n");
    FntPrint(-1, "  [TRIANGLE]    RETORNAR AO MENU\n");
    /* FntFlush acontece no laço principal, DEPOIS do DrawOTag (senão o fundo cobre o texto). */
}

/*
 * Sonda de framebuffer para a esteira (tools/verify/verify.py emulator): lê de volta, da VRAM,
 * o buffer que acabou de ser desenhado e conta os pixels diferentes da cor de fundo.
 * Prova que a GPU recebeu e rasterizou primitivas (não depende de captura de tela do host).
 */
/* DT-438 (29/10): 8 linhas por leitura (eram 16): a mesma tela em mais leituras, 5 KB a menos na RAM do build */
#define PROBE_ROWS 8
static uint16_t s_probe_rows[SCREEN_W_MAX * PROBE_ROWS] __attribute__((aligned(4)));

#ifdef PS1_SELFTEST_GAMEPLAY
static uint32_t s_fb_dump_frame; /* quadro a fotografar além do 240 (roteiro: FlowShot) */
#endif

static void Ps1_ProbeFramebuffer(const DRAWENV *env, uint32_t frame);

#ifdef PS1_SELFTEST_GAMEPLAY
/*
 * OVERLAYTEST: jogando, com o jogador parado, conta os pixels claros (texto da fonte da BIOS) no canto do painel
 * (16..216 x 16..40) num quadro com o painel desligado e no quadro seguinte com ele ligado; o painel tem de acender
 * muitos pixels, e o FPS medido tem de estar perto do vídeo (a esteira roda a 60 ou 30 quadros/s).
 */
static uint32_t s_ovl_step, s_ovl_off;
static uint32_t OverlayBrightPixels(const DRAWENV *env) {
    static uint16_t row[200] PS1_ALIGNED4; /* o DMA (StoreImage) move palavras de 32 bits */
    uint32_t n = 0;
    DrawSync(0);
    for (int y = 16; y < 40; y++) {
        RECT r = { (short)(env->clip.x + FNT_X), (short)(env->clip.y + y), 200, 1 };
        StoreImage(&r, (uint32_t *)row);
        DrawSync(0);
        for (int x = 0; x < 200; x++) {
            uint16_t c = row[x];
            if ((c & 31) >= 20 && ((c >> 5) & 31) >= 20 && ((c >> 10) & 31) >= 20) n++;
        }
    }
    return n;
}

static void OverlaySelfTestStep(const DRAWENV *shown) {
    if (s_ovl_step >= 4 || s_game_state != GAME_STATE_PLAYING) return;
    /* depois da troca do começo do jogo: a média de fps (de cada segundo) recomeça, para medir um segundo inteiro depois
     * dela (o quadro longo da tela de carregamento não entra) */
    if (SceneManager_GetTransitionState() != TRANSITION_STATE_IDLE) {
        DebugOverlay_ResetFps();
        return;
    }
    if (s_dbg_fps10 == 0) return;
    switch (s_ovl_step) {
    case 0: /* este quadro saiu sem o painel */
        s_ovl_off = OverlayBrightPixels(shown);
        s_debug_overlay = true;
        s_ovl_step = 1;
        break;
    case 1: /* o próximo já é montado com o painel */
        s_ovl_step = 2;
        break;
    default: {
        uint32_t on = OverlayBrightPixels(shown);
        s_debug_overlay = false;
        s_ovl_step = 4;
        bool fps_ok = s_dbg_fps10 >= 150u && s_dbg_fps10 <= 610u;
        bool ok = on > s_ovl_off + 150u && fps_ok;
        printf(ok ? "PS1ENGINE:OVERLAYTEST OK pixels do painel %u (sem ele %u), fps=%u.%u tri=%u cpu=%u gpu=%u\n"
                  : "PS1ENGINE:OVERLAYTEST FAIL pixels %u (sem %u) fps=%u.%u tri=%u cpu=%u gpu=%u\n",
               (unsigned)on, (unsigned)s_ovl_off, (unsigned)(s_dbg_fps10 / 10u), (unsigned)(s_dbg_fps10 % 10u),
               (unsigned)s_room_drawn, (unsigned)s_dbg_cpu, (unsigned)s_dbg_gpu);
        break;
    }
    }
}
#endif

#ifdef PS1_SELFTEST_GAMEPLAY
static void FmvShot(const DRAWENV *env) {
    uint32_t old = s_fb_dump_frame;
    s_fb_dump_frame = 9000u; /* um número de quadro que o jogo não alcança no teste */
    printf("PS1ENGINE:FLOWSHOT tela=video quadro=9000\n");
    Ps1_ProbeFramebuffer(env, 9000u);
    s_fb_dump_frame = old;
}
#endif

/*
 * Abertura do estúdio (Game Director, submódulo 1): a imagem TIM de 16 bits do CD vai direto para a tela no meio
 * (LoadImage, sem usar a VRAM das texturas), com o texto legal embaixo; aparece, fica e some (um retângulo preto que
 * subtrai, como o fade das cenas). START/X pula se o roteiro deixar. A imagem é lida para a memória das salas (a 1ª
 * sala ainda não foi carregada). SPLASHTEST: no meio do tempo parado, a cor do centro da tela é a da imagem.
 */
static void PlaySplash(void) {
    const GameFlow *f = &g_GameFlow;
    if (!f->splash_image && f->splash_line_count == 0) {
#ifdef PS1_SELFTEST_GAMEPLAY
        printf("PS1ENGINE:SPLASHTEST SKIP o roteiro nao tem abertura do estudio\n");
#endif
        return;
    }
    const uint16_t *pixels = NULL;
    int16_t iw = 0, ih = 0;
    if (f->splash_image) {
        uint8_t *buf = SceneManager_ArenaBuffer(ARENA_A);
        int n = Assets_ReadCdFile(f->splash_image, buf, SCENE_ARENA_SIZE);
        const uint32_t *h = (const uint32_t *)buf;
        if (n > 20 && h[0] == 0x10 && (h[1] & 7) == 2) {
            const int16_t *b = (const int16_t *)(buf + 12);
            iw = b[2];
            ih = b[3];
            if (iw > 0 && ih > 0 && iw <= 320 && ih <= 240 && n >= 20 + iw * ih * 2) pixels = (const uint16_t *)(buf + 20);
        }
        if (!pixels) printf("PS1ENGINE:SPLASH imagem %s ilegivel (%d bytes)\n", f->splash_image, n);
    }
    if (f->splash_sound) Sound_Play(f->splash_sound);
    /* a música da abertura (music.json) pelo módulo de música (CD-DA ou XA); sem ela, a faixa antiga do roteiro */
    uint8_t splash_music = Music_UseTrack(MUSIC_USE_SPLASH);
    if (splash_music > 0) Music_PlayTrack(splash_music);
    else if (f->splash_track > 0) CDAudio_PlayTrack(f->splash_track);
    uint32_t total = (uint32_t)f->splash_fade_in + f->splash_hold + f->splash_fade_out;
#ifdef PS1_SELFTEST_GAMEPLAY
    uint32_t check_at = (uint32_t)f->splash_fade_in + f->splash_hold / 2u;
#endif
    printf("PS1ENGINE:SPLASH abertura do estudio (%u quadros)\n", (unsigned)total);
    for (uint32_t fr = 0; fr < total; fr++) {
        if (f->splash_skippable && FmvSkip()) break;
        ClearOTagR(s_ot[s_active_buf], OT_LENGTH);
        s_prim_offset[s_active_buf] = 0;
        uint32_t level = 0; /* quanto o preto cobre (0..255) */
        if (fr < f->splash_fade_in) level = 255u - fr * 255u / f->splash_fade_in;
        else if (fr >= (uint32_t)f->splash_fade_in + f->splash_hold) level = (fr - f->splash_fade_in - f->splash_hold) * 255u / (f->splash_fade_out ? f->splash_fade_out : 1u);
        if (level > 0) {
            uint8_t *pool = s_prim_pool[s_active_buf];
            POLY_F4 *p = (POLY_F4 *)(pool + s_prim_offset[s_active_buf]);
            setPolyF4(p);
            setSemiTrans(p, 1);
            setRGB0(p, (uint8_t)level, (uint8_t)level, (uint8_t)level);
            setXY4(p, 0, 0, SCREEN_W, 0, 0, SCREEN_H, SCREEN_W, SCREEN_H);
            addPrim(s_ot[s_active_buf], p);
            s_prim_offset[s_active_buf] += sizeof(POLY_F4);
            DR_TPAGE *tp = (DR_TPAGE *)(pool + s_prim_offset[s_active_buf]);
            setDrawTPage(tp, 0, 1, getTPage(0, 2, 0, 0)); /* subtrair: B - F escurece */
            addPrim(s_ot[s_active_buf], tp);
            s_prim_offset[s_active_buf] += sizeof(DR_TPAGE);
        }
        /* texto legal embaixo: com estilo (uso "Abertura"), posto depois do fade (desenhado antes: escurece junto) */
        bool styled = f->splash_line_count > 0 &&
                      Text_DrawUse(s_ot[s_active_buf], s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE,
                                   TEXT_USE_SPLASH, f->splash_lines, f->splash_line_count, 184, false, fr * 1000u / VideoHz());
        /* senão, na fonte da BIOS (linhas 22 em diante) */
        if (f->splash_line_count > 0 && !styled) {
            Text_BiosPad(1);
            FntPrint(-1, "\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n");
            for (uint32_t i = 0; i < f->splash_line_count; i++) FlowPrintCentered(f->splash_lines[i]);
        }
        DrawSync(0);
        VSync(0);
        PutDispEnv(&s_disp_env[s_active_buf]);
        setRGB0(&s_draw_env[s_active_buf], 0, 0, 0);
        Screen_PutDrawEnv(&s_draw_env[s_active_buf]);
        if (pixels) {
            const RECT *c = &s_draw_env[s_active_buf].clip;
            RECT r = { (int16_t)(c->x + (SCREEN_W - iw) / 2), (int16_t)(c->y + (SCREEN_H - ih) / 2), iw, ih };
            DrawSync(0);
            LoadImage(&r, (const uint32_t *)pixels);
            DrawSync(0);
        }
        DrawOTag(s_ot[s_active_buf] + (OT_LENGTH - 1));
        FntFlush(-1);
#ifdef PS1_SELFTEST_GAMEPLAY
        if (fr == check_at) {
            DrawSync(0);
            static uint16_t px[64] PS1_ALIGNED4; /* o DMA (StoreImage) move palavras de 32 bits */
            const RECT *c = &s_draw_env[s_active_buf].clip;
            RECT r = { (int16_t)(c->x + SCREEN_W / 2 - 4), (int16_t)(c->y + SCREEN_H / 2 - 4), 8, 8 };
            StoreImage(&r, (uint32_t *)px);
            DrawSync(0);
            uint32_t sr = 0, sg = 0, sb = 0;
            for (int i = 0; i < 64; i++) {
                sr += px[i] & 31;
                sg += (px[i] >> 5) & 31;
                sb += (px[i] >> 10) & 31;
            }
            int got[3] = { (int)(sr * 255 / (31 * 64)), (int)(sg * 255 / (31 * 64)), (int)(sb * 255 / (31 * 64)) }, worst = 0;
            for (int k = 0; k < 3; k++) {
                int d = got[k] - f->splash_check[k];
                if (d < 0) d = -d;
                if (d > worst) worst = d;
            }
            bool ok = !f->splash_image || (pixels && worst <= 8);
            printf(ok ? "PS1ENGINE:SPLASHTEST OK centro %d,%d,%d (imagem %d,%d,%d), %u linhas, %u quadros\n"
                      : "PS1ENGINE:SPLASHTEST FAIL centro %d,%d,%d (imagem %d,%d,%d), %u linhas, %u quadros\n",
                   got[0], got[1], got[2], f->splash_check[0], f->splash_check[1], f->splash_check[2], (unsigned)f->splash_line_count, (unsigned)total);
            uint32_t old = s_fb_dump_frame;
            s_fb_dump_frame = 9001u;
            printf("PS1ENGINE:FLOWSHOT tela=estudio quadro=9001\n");
            Ps1_ProbeFramebuffer(&s_draw_env[s_active_buf], 9001u);
            s_fb_dump_frame = old;
        }
#endif
        s_active_buf ^= 1;
    }
    if (splash_music > 0) Music_PlayTrack(0);
    else if (f->splash_track > 0) CDAudio_Stop();
}

/*
 * ABERTURA EM FASES (roteiro: splash_phases, depois da abertura do estúdio): cada fase é uma tela com a cor de fundo,
 * a imagem TIM de 16 bits no meio (se tem), o som ou a faixa, e o aparecer/ficar/sumir com a curva da fase (linear ou
 * suave: (1 - cos(pi*t)) / 2, pela tabela de cossenos em ponto fixo). START/X pula como a abertura do estúdio.
 * PHASETEST: no meio do "ficar" de cada fase, a cor média 8x8 do centro da tela é a esperada (a do fundo, ou o centro
 * da imagem), e a curva suave sai do preto mais devagar que a linear (no primeiro quarto do aparecer).
 */
static uint32_t SplashCurveLevel(uint32_t fr, uint32_t len, uint8_t curve) {
    /* quanto do preto ainda cobre ao aparecer (255 -> 0) na posição fr de len quadros */
    if (len == 0) return 0;
    uint32_t t = fr * 4096u / len; /* Q12 */
    if (curve == 1) t = (uint32_t)(4096 - icos((int)(t / 2u))) / 2u; /* suave: cos de 0..pi (icos do SDK: 4096 = 2pi, 2048 = pi) */
    return 255u - t * 255u / 4096u;
}

static void PlaySplashPhases(void) {
    const GameFlow *f = &g_GameFlow;
    if (f->splash_phase_count == 0) {
#ifdef PS1_SELFTEST_GAMEPLAY
        printf("PS1ENGINE:PHASETEST SKIP o roteiro nao tem abertura em fases\n");
#endif
        return;
    }
#ifdef PS1_SELFTEST_GAMEPLAY
    uint32_t phases_ok = 0;
    bool curve_ok = SplashCurveLevel(10, 40, 1) > SplashCurveLevel(10, 40, 0) && SplashCurveLevel(0, 40, 1) == 255u &&
                    SplashCurveLevel(40, 40, 1) == 0u;
#endif
    bool skipped = false;
    for (uint32_t ph = 0; ph < f->splash_phase_count && !skipped; ph++) {
        const SplashPhase *P = &f->splash_phases[ph];
        const uint16_t *pixels = NULL;
        int16_t iw = 0, ih = 0;
        if (P->image) {
            uint8_t *buf = SceneManager_ArenaBuffer(ARENA_A);
            int n = Assets_ReadCdFile(P->image, buf, SCENE_ARENA_SIZE);
            const uint32_t *h = (const uint32_t *)buf;
            if (n > 20 && h[0] == 0x10 && (h[1] & 7) == 2) {
                const int16_t *b = (const int16_t *)(buf + 12);
                iw = b[2];
                ih = b[3];
                if (iw > 0 && ih > 0 && iw <= 320 && ih <= 240 && n >= 20 + iw * ih * 2) pixels = (const uint16_t *)(buf + 20);
            }
            if (!pixels) printf("PS1ENGINE:SPLASH fase %u: imagem %s ilegivel (%d bytes)\n", (unsigned)ph + 1u, P->image, n);
        }
        if (P->sound) Sound_Play(P->sound);
        if (P->track > 0) CDAudio_PlayTrack(P->track);
        uint32_t total = (uint32_t)P->fade_in + P->hold + P->fade_out;
#ifdef PS1_SELFTEST_GAMEPLAY
        uint32_t check_at = (uint32_t)P->fade_in + P->hold / 2u;
#endif
        printf("PS1ENGINE:SPLASH fase %u de %u (%u quadros, curva %s)\n", (unsigned)ph + 1u, (unsigned)f->splash_phase_count,
               (unsigned)total, P->curve ? "suave" : "linear");
        for (uint32_t fr = 0; fr < total; fr++) {
            if (g_GameFlow.splash_skippable && FmvSkip()) {
                skipped = true;
                break;
            }
            ClearOTagR(s_ot[s_active_buf], OT_LENGTH);
            s_prim_offset[s_active_buf] = 0;
            uint32_t level = 0;
            if (fr < P->fade_in) level = SplashCurveLevel(fr, P->fade_in, P->curve);
            else if (fr >= (uint32_t)P->fade_in + P->hold) level = 255u - SplashCurveLevel(fr - P->fade_in - P->hold, P->fade_out ? P->fade_out : 1u, P->curve);
            if (level > 0) {
                uint8_t *pool = s_prim_pool[s_active_buf];
                POLY_F4 *pp = (POLY_F4 *)(pool + s_prim_offset[s_active_buf]);
                setPolyF4(pp);
                setSemiTrans(pp, 1);
                setRGB0(pp, (uint8_t)level, (uint8_t)level, (uint8_t)level);
                setXY4(pp, 0, 0, SCREEN_W, 0, 0, SCREEN_H, SCREEN_W, SCREEN_H);
                addPrim(s_ot[s_active_buf], pp);
                s_prim_offset[s_active_buf] += sizeof(POLY_F4);
                DR_TPAGE *tp = (DR_TPAGE *)(pool + s_prim_offset[s_active_buf]);
                setDrawTPage(tp, 0, 1, getTPage(0, 2, 0, 0)); /* subtrair: B - F escurece (fundo e imagem juntos) */
                addPrim(s_ot[s_active_buf], tp);
                s_prim_offset[s_active_buf] += sizeof(DR_TPAGE);
            }
            DrawSync(0);
            VSync(0);
            PutDispEnv(&s_disp_env[s_active_buf]);
            setRGB0(&s_draw_env[s_active_buf], P->r, P->g, P->b);
            Screen_PutDrawEnv(&s_draw_env[s_active_buf]);
            if (pixels) {
                const RECT *c = &s_draw_env[s_active_buf].clip;
                RECT r = { (int16_t)(c->x + (SCREEN_W - iw) / 2), (int16_t)(c->y + (SCREEN_H - ih) / 2), iw, ih };
                DrawSync(0);
                LoadImage(&r, (const uint32_t *)pixels);
                DrawSync(0);
            }
            DrawOTag(s_ot[s_active_buf] + (OT_LENGTH - 1));
            FntFlush(-1);
#ifdef PS1_SELFTEST_GAMEPLAY
            if (fr == check_at) {
                DrawSync(0);
                static uint16_t px[64] PS1_ALIGNED4; /* o DMA (StoreImage) move palavras de 32 bits */
                const RECT *c = &s_draw_env[s_active_buf].clip;
                RECT r = { (int16_t)(c->x + SCREEN_W / 2 - 4), (int16_t)(c->y + SCREEN_H / 2 - 4), 8, 8 };
                StoreImage(&r, (uint32_t *)px);
                DrawSync(0);
                uint32_t sr = 0, sg = 0, sb = 0;
                for (int i = 0; i < 64; i++) {
                    sr += px[i] & 31;
                    sg += (px[i] >> 5) & 31;
                    sb += (px[i] >> 10) & 31;
                }
                int got[3] = { (int)(sr * 255 / (31 * 64)), (int)(sg * 255 / (31 * 64)), (int)(sb * 255 / (31 * 64)) }, worst = 0;
                for (int k = 0; k < 3; k++) {
                    int d = got[k] - P->check[k];
                    if (d < 0) d = -d;
                    if (d > worst) worst = d;
                }
                if (worst <= 10) phases_ok++;
                else printf("PS1ENGINE:PHASETEST fase %u centro %d,%d,%d esperado %d,%d,%d\n", (unsigned)ph + 1u, got[0], got[1], got[2],
                            P->check[0], P->check[1], P->check[2]);
            }
#endif
            s_active_buf ^= 1;
        }
        if (P->track > 0) CDAudio_Stop();
    }
#ifdef PS1_SELFTEST_GAMEPLAY
    bool ok = phases_ok == f->splash_phase_count && curve_ok;
    printf(ok ? "PS1ENGINE:PHASETEST OK %u fases com a cor certa no centro, curva suave mais lenta no comeco\n"
              : "PS1ENGINE:PHASETEST FAIL %u de %u fases certas, curva %d\n",
           (unsigned)phases_ok, (unsigned)f->splash_phase_count, (int)curve_ok);
#endif
}

/*
 * TELA DE CARREGAMENTO (SplashEdit: loading screen): na troca de sala, com a tela já escura, enquanto o CD lê a sala
 * nova (estado STREAMING do scene_manager): o texto do roteiro com os pontos animados e quantos KB já vieram do CD.
 */
static void LoadingScreen_Print(uint32_t frame) {
    static const char *const dots[4] = { "", ".", "..", "..." };
    Text_BiosPad(0);
    FntPrint(-1, "\n\n\n\n\n\n\n\n\n\n\n\n\n");
    char line[64];
    snprintf(line, sizeof(line), "%s%s", g_GameFlow.loading_text ? g_GameFlow.loading_text : "CARREGANDO", dots[(frame / 15u) & 3u]);
    FlowPrintCentered(line);
    snprintf(line, sizeof(line), "%u KB", (unsigned)(CdStream_GetBytesRead() / 1024u));
    FlowPrintCentered(line);
}

/*
 * MULTI-CD (DT-119): a tela da troca de disco. O discos.c para o disco e acompanha a tampa pelo CdlNop; aqui só se
 * desenha a frase dele a cada quadro, até o disco pedido entrar. No autoteste, no máximo 60 s (o teste não fica preso).
 */
static void DesenharTelaDoDisco(void) {
    ClearOTagR(s_ot[s_active_buf], OT_LENGTH);
    s_prim_offset[s_active_buf] = 0;
    Text_BiosPad(0);
    FntPrint(-1, "\n\n\n\n\n\n\n\n\n\n\n\n\n");
    FlowPrintCentered(Discos_Mensagem());
    DrawSync(0);
    VSync(0);
    PutDispEnv(&s_disp_env[s_active_buf]);
    setRGB0(&s_draw_env[s_active_buf], 0, 0, 0);
    Screen_PutDrawEnv(&s_draw_env[s_active_buf]);
    DrawOTag(s_ot[s_active_buf] + (OT_LENGTH - 1));
    FntFlush(-1);
    s_active_buf ^= 1;
}

static void TrocarDeDisco(int disco) {
    uint32_t frames = 0;
    printf("PS1ENGINE:DISCOS pedindo o disco %d (no leitor: %d)\n", disco, Discos_Atual());
    Discos_PedirTroca(disco);
    while (Discos_Atualizar() != DISCOS_OK) {
        DesenharTelaDoDisco();
        frames++;
#ifdef PS1_SELFTEST_DISCO
        if (frames > 600u) { /* o autoteste não fica preso: o emulador do gate não troca o disco (DT-150) */
            Discos_Cancelar();
            break;
        }
#endif
    }
    printf("PS1ENGINE:DISCOS disco %d no leitor depois de %u quadros (tampa abriu %u vez(es), %u disco(s) errado(s))\n",
           Discos_Atual(), (unsigned)frames, (unsigned)Discos_TampaAbriu(), (unsigned)Discos_Errados());
}

static void GarantirDiscoDaSala(uint32_t room_id) {
    if (!Discos_SalaPresente(room_id)) TrocarDeDisco(Discos_DaSala(room_id));
}

#ifdef PS1_SELFTEST_DISCO
#endif

#ifdef PS1_SELFTEST_GAMEPLAY
#endif

static void Ps1_ProbeFramebuffer(const DRAWENV *env, uint32_t frame) {
    const uint16_t bg = (uint16_t)((20 >> 3) | ((24 >> 3) << 5) | ((30 >> 3) << 10));
    uint16_t colors[6] = { 0 };
    uint32_t counts[6] = { 0 };
    uint32_t total = 0, differs = 0, other = 0;
    uint32_t lit[2] = { 0, 0 }; /* pixels acesos (não pretos) nas linhas pares e ímpares (INTERLACETEST) */
    uint32_t pair_same = 0, pair_total = 0; /* pixel da linha par quase igual ao da ímpar logo abaixo (outro campo) */
    DrawSync(0);
    for (int y = 0; y < env->clip.h; y += PROBE_ROWS) {
        RECT r = { env->clip.x, (short)(env->clip.y + y), env->clip.w, PROBE_ROWS };
        StoreImage(&r, (uint32_t *)s_probe_rows);
        DrawSync(0);
#ifdef PS1_SELFTEST_GAMEPLAY
        /* esteira: cópia reduzida da tela (1 pixel em cada 4, 80x60) para a esteira remontar a imagem e conferir */
        for (int r = 0; r < PROBE_ROWS && (frame == 240u || frame == s_fb_dump_frame); r++) { /* só as fotos pedidas (o TTY é lento) */
            if (((y + r) % (SCREEN_H / 60)) != 0) continue;
            static char hex[80 * 4 + 1];
            static const char digits[] = "0123456789ABCDEF";
            for (int x = 0; x < 80; x++) {
                uint16_t c = (uint16_t)(s_probe_rows[r * SCREEN_W + x * SCREEN_W / 80] & 0x7FFF);
                for (int d = 0; d < 4; d++) hex[x * 4 + d] = digits[(c >> (12 - 4 * d)) & 15];
            }
            hex[80 * 4] = 0;
            printf("PS1ENGINE:FBDUMP quadro=%u linha=%d %s\n", (unsigned)frame, (y + r) / (SCREEN_H / 60), hex);
        }
#endif
#if defined(PS1_SELFTEST_GAMEPLAY) && defined(PS1_FOTO_INTEIRA)
        /* 11/11/2026 (o usuário: "as imagens estão borradas"): a foto inteira de um quadro do roteiro, pixel por pixel
         * (PS1_FOTO_INTEIRA = o número do quadro; o gate grava jogo_foto_<quadro>.png); a linha em 4 partes de 80 pixels
         * (o TTY corta a linha longa) */
        for (int r = 0; r < PROBE_ROWS && frame == (uint32_t)PS1_FOTO_INTEIRA; r++) {
            static char linha[80 * 4 + 1];
            static const char dig[] = "0123456789ABCDEF";
            for (int pt = 0; pt < SCREEN_W / 80; pt++) {
                for (int x = 0; x < 80; x++) {
                    uint16_t c = (uint16_t)(s_probe_rows[r * SCREEN_W + pt * 80 + x] & 0x7FFF);
                    for (int d = 0; d < 4; d++) linha[x * 4 + d] = dig[(c >> (12 - 4 * d)) & 15];
                }
                linha[80 * 4] = 0;
                printf("PS1ENGINE:FBFULL quadro=%u linha=%d parte=%d %s\n", (unsigned)frame, y + r, pt, linha);
            }
        }
#endif
        for (int i = 0; i < SCREEN_W * PROBE_ROWS; i++) {
            uint16_t c = (uint16_t)(s_probe_rows[i] & 0x7FFF);
            int k;
            total++;
            if (c != bg) differs++;
            if (c != 0) lit[(y + i / SCREEN_W) & 1]++;
            if (((i / SCREEN_W) & 1) == 0) {
                uint16_t d = (uint16_t)(s_probe_rows[i + SCREEN_W] & 0x7FFF);
                int dr = (c & 31) - (d & 31), dg = ((c >> 5) & 31) - ((d >> 5) & 31), db = ((c >> 10) & 31) - ((d >> 10) & 31);
                pair_total++;
                if (dr >= -4 && dr <= 4 && dg >= -4 && dg <= 4 && db >= -4 && db <= 4) pair_same++;
            }
            for (k = 0; k < 6 && counts[k] != 0 && colors[k] != c; k++) { }
            if (k < 6) { colors[k] = c; counts[k]++; } else { other++; }
        }
    }
    /* "desenhados" = pixels fora da cor dominante (o fundo); a cor de limpeza pode ser arredondada pela GPU */
    {
        uint32_t dominant = 0;
        for (int k = 0; k < 6; k++) { if (counts[k] > dominant) dominant = counts[k]; }
        differs = total - dominant;
    }
    printf("PS1ENGINE:FB_PROBE frame=%u pixels=%u desenhados=%u\n", (unsigned)frame, (unsigned)total, (unsigned)differs);
    for (int k = 0; k < 6 && counts[k] != 0; k++) {
        printf("PS1ENGINE:FB_COLOR bgr555=0x%04X pixels=%u\n", (unsigned)colors[k], (unsigned)counts[k]);
    }
    printf("PS1ENGINE:FB_COLOR outras=%u\n", (unsigned)other);
#ifdef PS1_SELFTEST_GAMEPLAY
    /* INTERLACETEST: na tela entrelaçada (um buffer só, o GPU desenha um campo por quadro) os dois campos têm a cena:
     * as linhas pares e as ímpares acendem quase o mesmo tanto (um campo nunca desenhado ficaria preto) */
    if (frame == 240u) {
#if SCREEN_INTERLACED
        uint32_t lo = lit[0] < lit[1] ? lit[0] : lit[1], hi = lit[0] < lit[1] ? lit[1] : lit[0];
        /* e são a MESMA cena: a linha de um campo e a do outro logo abaixo quase iguais (um campo velho, de outra tela,
         * não bate) */
        uint32_t same_pct = pair_total ? pair_same * 100u / pair_total : 0u;
        printf(hi > 0 && lo * 10u >= hi * 8u && same_pct >= 70u
                   ? "PS1ENGINE:INTERLACETEST OK %ux%u, campo par=%u impar=%u pixels acesos, linhas vizinhas iguais em %u%%\n"
                   : "PS1ENGINE:INTERLACETEST FAIL %ux%u, campo par=%u impar=%u pixels acesos, linhas vizinhas iguais em %u%%\n",
               (unsigned)SCREEN_W, (unsigned)SCREEN_H, (unsigned)lit[0], (unsigned)lit[1], (unsigned)same_pct);
#else
        printf("PS1ENGINE:INTERLACETEST SKIP tela %ux%u nao entrelacada\n", (unsigned)SCREEN_W, (unsigned)SCREEN_H);
#endif
    }
#else
    (void)lit;
    (void)pair_same;
    (void)pair_total;
#endif
}

/* DT-445 (03/11): as partes da lógica do quadro medidas no build da rota (o pico de ~2000 linhas: qual parte); fora
 * dele as marcas não viram nada */
#ifdef PS1_SELFTEST_ROTA
static uint16_t s_rota_parte[5]; /* interagir, inimigos+NPC+som, roteiro, sala (o stream e o vizinho), jogador */
#define ROTA_MEDE_INI(k) uint16_t rota_m##k = Profiler_Mark()
#define ROTA_MEDE_FIM(k) s_rota_parte[k] = Profiler_GetRasterScanlines(rota_m##k)
#else
#define ROTA_MEDE_INI(k)
#define ROTA_MEDE_FIM(k)
#endif

#ifdef PS1_SELFTEST_ROTA
/*
 * M4 (03/11): o piloto da rota (verify.py rota). O build com -DPS1_SELFTEST_ROTA joga a partida sozinho pela lista de
 * passos do include/rota_data.h do projeto (gerado pela ferramenta do jogo): andar até um ponto, interagir num ponto
 * (examinar, pegar: com o item esperado, repete até 3 vezes) e passar uma porta (andar até ela e apertar "Interagir"
 * até a sala mudar). A Claire anda no passo normal (sem correr) pelo controle simulado, virada para a próxima célula da
 * grade de caminho (Nav_DirectionTo, a mesma dos inimigos); as cenas tocam inteiras e cada mensagem nova fica 4 s na
 * tela antes do aperto que fecha. O tempo é contado em VSyncs do "Novo jogo" até a flag do fim (ROTA_FLAG_FIM) e o pior
 * quadro de cada sala sai no TTY. Só mede: não muda nada no jogo dos outros builds.
 */
typedef struct RotaPasso {
    uint8_t tipo;   /* ROTA_ANDAR, ROTA_INTERAGIR, ROTA_PORTA */
    uint8_t sala;   /* a sala em que o passo acontece */
    uint8_t arg;    /* INTERAGIR: o item que tem de vir (0 = só examinar); PORTA: a sala de destino */
    int16_t x, z;   /* o ponto (unidades; na PORTA, 0: o centro da caixa da porta) */
} RotaPasso;
enum { ROTA_ANDAR = 0, ROTA_INTERAGIR = 1, ROTA_PORTA = 2 };
#include "rota_data.h"

static PADTYPE s_rota_pad;
static uint32_t s_rota_q, s_rota_passo, s_rota_vbl, s_rota_inicio_vbl, s_rota_msg_t, s_rota_tentativas, s_rota_parado, s_rota_sem_sala;
static int32_t s_rota_melhor;
static const char *s_rota_msg;
static bool s_rota_comecou, s_rota_fim, s_rota_soltou;
static uint32_t s_rota_solta; /* quadros sem botão depois da mensagem (o TalkFrozen espera soltar) */
static uint32_t s_rota_desvio; /* quadros do desvio (o Arthur parado na frente, que a grade não vê) */
static int32_t s_rota_lado = 1;
/* a direção da grade, refeita a cada 10 quadros: o NPC que acompanha usa o mesmo campo (Nav_DirectionTo) com outro
 * alvo, e cada troca de alvo refaz a busca (milhares de linhas). Os 2 quadros depois da consulta ficam fora da medida:
 * o custo é do piloto, não do jogo */
static int32_t s_rota_ux, s_rota_uz;
static uint32_t s_rota_nav_q, s_rota_sem_medir;

static uint16_t s_rota_pior[32], s_rota_caros[32], s_rota_quadros[32];
/* ES7 (28/11/2026): o pior segundo de cada sala (os quadros por segundo x 10) e onde o jogador estava nele */
static uint16_t s_rota_fps10_min[32];
static int16_t s_rota_fps_x[32], s_rota_fps_z[32];
static uint32_t s_rota_janela_vbl, s_rota_janela_q, s_rota_janela_sala = 0xFFFFFFFFu;
static bool s_rota_alem; /* a porta: o alvo já é o ponto além dela */
static bool s_rota_falou; /* o aperto abriu a fala de um NPC (a mensagem com voz), não o objeto */

/* o orçamento do quadro: a mesma conta do robô (robo_budget, que só existe nos builds dele) */
static uint32_t rota_orcamento(void) {
    uint32_t hw = g_GameFlow.fps_target == 30 ? 2u * PROFILER_LINES_PER_FRAME_NTSC : PROFILER_LINES_PER_FRAME_NTSC;
    if (&g_OrcamentoLinhas && g_OrcamentoLinhas > 0 && g_OrcamentoLinhas < hw) return g_OrcamentoLinhas;
    return hw;
}

static void rota_fim(const char *como) {
    s_rota_fim = true;
    uint32_t hz = VideoHz(), seg = (s_rota_vbl - s_rota_inicio_vbl) / hz;
    uint32_t pior = 0;
    for (uint32_t i = 0; i < 32; i++) {
        if (!s_rota_pior[i]) continue;
        printf("PS1ENGINE:ROTA PIOR sala=%u linhas=%u quadros=%u acima_do_orcamento=%u fps_min=%u.%u em (%d,%d)\n", (unsigned)i,
               (unsigned)s_rota_pior[i], (unsigned)s_rota_quadros[i], (unsigned)s_rota_caros[i], (unsigned)(s_rota_fps10_min[i] / 10u),
               (unsigned)(s_rota_fps10_min[i] % 10u), (int)s_rota_fps_x[i], (int)s_rota_fps_z[i]);
        if (s_rota_pior[i] > pior) pior = s_rota_pior[i];
    }
    printf("PS1ENGINE:ROTA %s passos=%u/%u tempo=%u s (%u:%02u) pior=%u orcamento=%u\n", como, (unsigned)s_rota_passo,
           (unsigned)ROTA_PASSOS, (unsigned)seg, (unsigned)(seg / 60u), (unsigned)(seg % 60u), (unsigned)pior, (unsigned)rota_orcamento());
    printf("PS1ENGINE:ROTA ACABOU\n");
}

/* um quadro do piloto: escolhe os botões do controle simulado (o laço usa s_rota_pad) */
static void RotaStep(fix16_t *x, fix16_t *y, fix16_t *z, SVECTOR *rot, uint32_t vblanks) {
    uint16_t botoes = 0;
    s_rota_vbl += vblanks;
    s_rota_q++;
    s_rota_pad.type = PAD_ID_DIGITAL;
    s_rota_pad.btn = 0xFFFF;
    if (s_rota_fim) return;
    if (!s_rota_comecou) {
        /* a tela de início (e as aberturas antes dela) esperam o START: um toque a cada 30 quadros */
        if (s_game_state != GAME_STATE_TITLE_MENU) {
            if (s_rota_q % 30u == 0u) s_rota_pad.btn = (uint16_t)~PAD_START;
            return;
        }
        {
            ProcessTitleMenuAction(TITLE_MENU_ACTION_NEW_GAME, x, y, z);
            s_rota_comecou = true;
            s_rota_inicio_vbl = s_rota_vbl;
            printf("PS1ENGINE:ROTA comecou passos=%u\n", (unsigned)ROTA_PASSOS);
        }
        return;
    }
    const RoomDefinition *room = SceneManager_GetActiveRoom();
    uint32_t sala = room ? room->id : 0u;
    bool parado = s_game_state != GAME_STATE_PLAYING || SceneManager_GetTransitionState() != TRANSITION_STATE_IDLE;
    if (s_rota_sem_medir) s_rota_sem_medir--;
    else if (!parado && sala < 32u && s_rota_sem_sala > 2u) {
        /* o aviso só quando o pior da sala sobe: o printf de todo quadro caro entrava na medida do quadro seguinte */
        bool novo = s_last_frame_lines > s_rota_pior[sala];
        if (novo) s_rota_pior[sala] = (uint16_t)s_last_frame_lines;
        if (s_rota_quadros[sala] < 0xFFFFu) s_rota_quadros[sala]++;
        if (s_last_frame_lines > rota_orcamento() && s_rota_caros[sala] < 0xFFFFu) s_rota_caros[sala]++;
        /* ES7: a janela de 1 s por sala (recomeça ao trocar de sala); o fps dela x 10, o menor fica com a posição */
        if (sala != s_rota_janela_sala) {
            s_rota_janela_sala = sala;
            s_rota_janela_vbl = s_rota_janela_q = 0;
        }
        s_rota_janela_vbl += vblanks;
        s_rota_janela_q++;
        if (s_rota_janela_vbl >= VideoHz()) {
            uint32_t fps10 = s_rota_janela_q * 10u * VideoHz() / s_rota_janela_vbl;
            if (!s_rota_fps10_min[sala] || fps10 < s_rota_fps10_min[sala]) {
                s_rota_fps10_min[sala] = (uint16_t)(fps10 ? fps10 : 1u);
                s_rota_fps_x[sala] = (int16_t)Fix16ToUnits(*x);
                s_rota_fps_z[sala] = (int16_t)Fix16ToUnits(*z);
            }
            s_rota_janela_vbl = s_rota_janela_q = 0;
        }
        if (novo && s_last_frame_lines > rota_orcamento())
            printf("PS1ENGINE:ROTA QUADRO caro sala=%u linhas=%u em (%d,%d) passo=%u msg=%d cenario=%u pers=%u inim=%u hud=%u buscas=%u cd=%d\n",
                   (unsigned)sala, (unsigned)s_last_frame_lines, (int)Fix16ToUnits(*x), (int)Fix16ToUnits(*z), (unsigned)s_rota_passo,
                   (int)Interaction_MessageOpen(), (unsigned)s_perf_room, (unsigned)s_perf_player, (unsigned)s_perf_enemies,
                   (unsigned)s_perf_hud, (unsigned)Nav_Builds(), (int)CdStream_IsBusy());
        if (novo && s_last_frame_lines > 1000u)
            printf("PS1ENGINE:ROTA PARTES interagir=%u inimigos_npc_som=%u roteiro=%u sala_stream=%u jogador=%u\n",
                   (unsigned)s_rota_parte[0], (unsigned)s_rota_parte[1], (unsigned)s_rota_parte[2], (unsigned)s_rota_parte[3],
                   (unsigned)s_rota_parte[4]);
    }
    if (ROTA_FLAG_FIM && Script_Flag(ROTA_FLAG_FIM)) {
        rota_fim("FIM");
        return;
    }
    if (s_rota_vbl - s_rota_inicio_vbl > 60u * 60u * 40u) { /* 40 minutos: não acabou */
        rota_fim("TRAVOU (40 minutos)");
        return;
    }
    if (parado || Cutscene_Active()) { s_rota_sem_sala = 0; return; }
    /* o jogo segurando o controle (a trava das portas e das cenas, a reação a um golpe): espera sem contar */
    if (SceneManager_IsInputLocked() || Combat_PlayerReacting()) { s_rota_parado = 0; return; }
    s_rota_sem_sala++;
    /* a mensagem aberta: 4 s de leitura de cada uma nova, depois o aperto (o 1º completa o texto, o 2º fecha) */
    if (Interaction_MessageOpen()) {
        const char *m = Interaction_MessageLine(0);
        if (m != s_rota_msg) {
            s_rota_msg = m;
            s_rota_msg_t = 0;
            if (Interaction_MessageVoice() != VOZ_SEM_VOZ) s_rota_falou = true;
        }
        s_rota_msg_t += vblanks;
        if (s_rota_msg_t >= 240u && s_rota_soltou) {
            botoes |= g_Controls.binding[ACT_INTERAGIR];
            s_rota_msg_t = 200u; /* a próxima tentativa em 40 quadros */
        }
        s_rota_soltou = botoes == 0;
        s_rota_pad.btn = (uint16_t)~botoes;
        s_rota_solta = 6u;
        return;
    }
    s_rota_msg = NULL;
    if (s_rota_solta) { s_rota_solta--; return; } /* o jogo só solta a Claire com os botões soltos */
    if (s_rota_passo >= ROTA_PASSOS) {
        /* a rota acabou: espera a cena da sala (a emboscada liga a flag do fim), até 2 minutos */
        if (++s_rota_parado > 7200u) rota_fim("FIM SEM A FLAG");
        return;
    }
    const RotaPasso *p = &g_Rota[s_rota_passo];
    int32_t px = Fix16ToUnits(*x), py = Fix16ToUnits(*y), pz = Fix16ToUnits(*z);
    int32_t tx = p->x, tz = p->z;
    if (p->tipo == ROTA_PORTA) {
        if (sala == p->arg) { /* passou */
            printf("PS1ENGINE:ROTA %u porta sala=%u quadro=%u\n", (unsigned)s_rota_passo, (unsigned)sala, (unsigned)(s_rota_vbl - s_rota_inicio_vbl));
            s_rota_passo++; s_rota_melhor = 0x7FFFFFFF; s_rota_parado = 0; s_rota_ux = s_rota_uz = 0;
            return;
        }
        const PortalDefinition *pd = WorldRooms_FindPortal(room, p->arg);
        if (pd) {
            tx = (pd->trigger_box.min.vx + pd->trigger_box.max.vx) / 2;
            tz = (pd->trigger_box.min.vz + pd->trigger_box.max.vz) / 2;
            /* a porta sem tela de carregamento passa andando: o alvo fica 2 m além dela, para fora do meio da sala */
            int32_t l = (int32_t)Combat_Isqrt((uint32_t)((tx / 16) * (tx / 16) + (tz / 16) * (tz / 16))) * 16;
            int32_t cx = tx - px, cz = tz - pz;
            bool alem = l > 0 && cx * cx / 64 + cz * cz / 64 < 1200 * 1200 / 64;
            if (alem != s_rota_alem) { s_rota_alem = alem; s_rota_melhor = 0x7FFFFFFF; s_rota_parado = 0; }
            if (alem) {
                tx += tx * 2048 / l;
                tz += tz * 2048 / l;
            }
        }
    } else if (sala != p->sala) {
        printf("PS1ENGINE:ROTA TRAVOU passo=%u na sala %u (esperava a %u)\n", (unsigned)s_rota_passo, (unsigned)sala, (unsigned)p->sala);
        rota_fim("TRAVOU");
        return;
    }
    int32_t dx = tx - px, dz = tz - pz;
    int32_t d = (int32_t)Combat_Isqrt((uint32_t)(dx * dx + dz * dz));
    /* sem progresso: 10 s sem chegar 10 cm mais perto */
    if (d + 102 < s_rota_melhor) { s_rota_melhor = d; s_rota_parado = 0; } else s_rota_parado += vblanks;
    bool chegou = d < 460 || (s_rota_parado > 60u && d < 1024) ||
                  (p->tipo == ROTA_INTERAGIR && d < 1600 && Interaction_Prompt(room, px, py, pz) != NULL);
    if (p->tipo == ROTA_PORTA) chegou = false;
    if (!chegou && s_rota_parado > 600u) {
        printf("PS1ENGINE:ROTA TRAVOU passo=%u sala=%u em (%d,%d) indo para (%d,%d)\n", (unsigned)s_rota_passo, (unsigned)sala,
               (int)px, (int)pz, (int)tx, (int)tz);
        printf("PS1ENGINE:ROTA estado frente=%d move=%d fala=%d travada=%d ligado=%d sync=%d jogo=%d pad=%04x giro=%d\n",
               (int)s_input.forward, (int)s_in_move, (int)s_talk_lock, (int)SceneManager_IsInputLocked(), (int)s_input.connected,
               (int)Combat_SyncActive(), (int)s_game_state, (unsigned)s_rota_pad.btn, (int)rot->vy);
        for (uint32_t k = 0; k < Npc_Count(); k++)
            printf("PS1ENGINE:ROTA npc %u em (%d,%d)\n", (unsigned)k, (int)Npc_Get(k)->x, (int)Npc_Get(k)->z);
        rota_fim("TRAVOU");
        return;
    }
    if (!chegou) {
        if (room && Nav_LineFree(px, pz, tx, tz, py)) {
            s_rota_ux = dx; /* a linha livre: direto, sem a busca */
            s_rota_uz = dz;
        } else if (s_rota_q - s_rota_nav_q >= 10u || (s_rota_ux == 0 && s_rota_uz == 0)) {
            s_rota_nav_q = s_rota_q;
            s_rota_sem_medir = 3u;
            if (!room || !Nav_DirectionTo(px, py, pz, tx, py, tz, &s_rota_ux, &s_rota_uz) || (s_rota_ux == 0 && s_rota_uz == 0)) {
                s_rota_ux = dx;
                s_rota_uz = dz;
            }
        }
        int32_t ux = s_rota_ux, uz = s_rota_uz;
        int32_t giro = Combat_Atan2Deg(ux, uz) * 4096 / 360;
        /* 0,75 s sem avançar: alguém na frente (o NPC que acompanha para quando a Claire está perto). Desvia ~70 graus
         * por 50 quadros, cada vez para um lado, como o jogador daria a volta nele */
        if (s_rota_parado > 45u && !s_rota_desvio) { s_rota_desvio = 50u; s_rota_lado = -s_rota_lado; }
        if (s_rota_desvio) { s_rota_desvio--; giro += s_rota_lado * 800; }
        rot->vy = (int16_t)(giro & 4095);
        botoes |= g_Controls.binding[ACT_FRENTE];
        if (p->tipo == ROTA_PORTA && d < 3200 && s_rota_q % 30u == 0u) {
            /* só na área da porta do destino: a de outra porta (a que acabou de passar) levaria de volta */
            SVECTOR pe;
            const PortalDefinition *na = NULL;
            PlayerUnits(*x, *y, *z, &pe);
            if (SceneManager_CheckPortalTrigger(&pe, &na) && na && na->target_room_id == p->arg)
                botoes |= g_Controls.binding[ACT_INTERAGIR];
        }
    } else if (p->tipo == ROTA_ANDAR) {
        printf("PS1ENGINE:ROTA %u andar sala=%u quadro=%u\n", (unsigned)s_rota_passo, (unsigned)sala, (unsigned)(s_rota_vbl - s_rota_inicio_vbl));
        s_rota_passo++; s_rota_melhor = 0x7FFFFFFF; s_rota_parado = 0; s_rota_ux = s_rota_uz = 0;
    } else {
        /* INTERAGIR e PORTA: virado para o ponto, um aperto a cada 30 quadros */
        if (d > 0) rot->vy = (int16_t)((Combat_Atan2Deg(dx, dz) * 4096 / 360) & 4095);
        if (s_rota_falou) {
            /* falou com o NPC no lugar do objeto: não conta, e dá a volta para chegar por outro lado */
            s_rota_falou = false;
            if (s_rota_tentativas) s_rota_tentativas--;
            s_rota_desvio = 50u;
            s_rota_lado = -s_rota_lado;
            s_rota_melhor = 0x7FFFFFFF;
        }
        if (s_rota_desvio) {
            s_rota_desvio--;
            rot->vy = (int16_t)((Combat_Atan2Deg(dx, dz) * 4096 / 360 + s_rota_lado * 1024) & 4095);
            s_rota_pad.btn = (uint16_t)~g_Controls.binding[ACT_FRENTE];
            return;
        }
        bool feito = p->tipo == ROTA_INTERAGIR && (p->arg ? Interaction_Has(p->arg) : s_rota_tentativas > 0);
        if (feito) {
            printf("PS1ENGINE:ROTA %u interagir sala=%u item=%u quadro=%u\n", (unsigned)s_rota_passo, (unsigned)sala, (unsigned)p->arg,
                   (unsigned)(s_rota_vbl - s_rota_inicio_vbl));
            s_rota_passo++; s_rota_melhor = 0x7FFFFFFF; s_rota_parado = 0; s_rota_ux = s_rota_uz = 0; s_rota_tentativas = 0;
        } else if (s_rota_q % 30u == 0u) {
            if (p->tipo == ROTA_INTERAGIR && ++s_rota_tentativas > 8u) {
                printf("PS1ENGINE:ROTA TRAVOU passo=%u sala=%u: o item %u nao veio\n", (unsigned)s_rota_passo, (unsigned)sala, (unsigned)p->arg);
                rota_fim("TRAVOU");
                return;
            }
            botoes |= g_Controls.binding[ACT_INTERAGIR];
            s_rota_parado = 0;
        }
    }
    s_rota_pad.btn = (uint16_t)~botoes;
}
#endif

#ifdef PS1_SELFTEST_GAMEPLAY
/*
 * INPUTPLAY: o controle simulado passa pelo laço de verdade do jogo (leitura, mapa, movimento e animação).
 *   fase 1: 10 quadros com os botões de "andar para a frente" + "correr" do mapa -> o jogador corre a 4 m/s para a
 *           frente (a distância é conferida com o tempo que passou) e a animação é "correr";
 *   fase 2: 10 quadros com o controle no modo analógico e o direcional esquerdo todo para cima, sem botão ->
 *           com o analógico ligado no projeto (esquerdo Y = andar, correr no fim) corre do mesmo jeito; com ele
 *           desligado, o jogador fica parado.
 * Os inimigos ficam congelados do "Novo jogo" até o fim do teste (um golpe tiraria o controle do jogador). Depois,
 * tudo volta ao lugar.
 */
static int s_play_phase;            /* 0 esperando, 1 digital, 2 analógico, 3 pronto */
/* o quadro limite para o jogo liberar o controle: 230, ou 70 quadros depois do fim de uma cena (DT-404: um jogo que
 * começa com a cena do "Início do jogo", de vários segundos, passava do 230 com a cena ainda tocando) */
static uint32_t s_play_limite = 230u;
/* (DT-404) o giro do jogador logo antes do "Novo jogo": depois de uma cena que andou com ele, o teste volta ao começo do
 * roteiro com este giro (o lugar livre em que o teste roda num jogo sem a cena de abertura) */
static SVECTOR s_play_rot_inicio;
static uint32_t s_play_frames;
static PADTYPE s_play_pad;
static fix16_t s_play_x0, s_play_y0, s_play_z0, s_play_ex, s_play_ez;
static SVECTOR s_play_rot0;
static bool s_play_ok1;

static void play_expect_run(const SVECTOR *rot, uint32_t vblanks) {
    MATRIX facing;
    /* a física anda no máximo PHYS_MAX_STEPS quadros por volta do laço (um travamento não vira pulo): o esperado também */
    if (vblanks > PHYS_MAX_STEPS) vblanks = PHYS_MAX_STEPS;
    SVECTOR r = *rot;
    RotMatrix(&r, &facing);
    int32_t dist = PlayerSpeedFix16(true) / (int32_t)VideoHz() * (int32_t)vblanks; /* a corrida do roteiro */
    int32_t dx = (facing.m[0][2] * 4096) >> 12, dz = (facing.m[2][2] * 4096) >> 12;
    s_play_ex += (fix16_t)((dx * dist) >> 12);
    s_play_ez += (fix16_t)((dz * dist) >> 12);
}

/*
 * DT-484 (21/11/2026): o rumo livre para a corrida do teste. A corrida de 10 quadros anda 1,33 m; no FarolDoPs1 o jogador
 * começa a 1,1 m de um obstáculo e o teste reprovava pelo dado da sala, não pela engine. Antes de correr, sonda até 2 m à
 * frente, de 25 em 25 cm, contra as caixas da sala (Collision_Penetra, com o raio do jogador) e os limites dela
 * (Collision_KeepInRoom); com o rumo de agora bloqueado, gira de 45 em 45 graus até achar um livre (nenhum livre: fica o
 * de agora e o teste diz o que andou). O giro de antes volta no fim do teste (s_play_rot_orig).
 */
static SVECTOR s_play_rot_orig;

static void play_rumo_livre(fix16_t x, fix16_t y, fix16_t z, SVECTOR *rot) {
    const RoomDefinition *sala = SceneManager_GetActiveRoom();
    if (!sala) return;
    int32_t ux = (int32_t)(x >> 6), uy = (int32_t)(y >> 6), uz = (int32_t)(z >> 6);
    for (int k = 0; k < 8; k++) {
        SVECTOR r = *rot;
        r.vy = (int16_t)((rot->vy + k * 512) & 4095);
        MATRIX f;
        RotMatrix(&r, &f);
        bool livre = true;
        for (int32_t d = 256; d <= 2048 && livre; d += 256) {
            int32_t px = ux + ((f.m[0][2] * d) >> 12), pz = uz + ((f.m[2][2] * d) >> 12), kx = px, kz = pz;
            if (Collision_Penetra(sala, px, pz, uy, COLLISION_RADIUS)) livre = false;
            else if (Collision_KeepInRoom(sala, &kx, &kz) && (kx != px || kz != pz)) livre = false;
        }
        if (livre) {
            if (k) printf("PS1ENGINE:INPUTPLAY a frente estava bloqueada: corre girado %d graus\n", k * 45);
            *rot = r;
            return;
        }
    }
}

static bool play_check(fix16_t x, fix16_t z, int clip, const char *what) {
    bool clip_ok = !s_has_player_char || s_player_char.clip == s_player_clips[clip];
    bool ok = x - s_play_x0 == s_play_ex && z - s_play_z0 == s_play_ez && clip_ok;
    printf("PS1ENGINE:INPUTPLAY %s andou=(%d,%d) esperado=(%d,%d) clipe=%s\n", what,
           (int)(x - s_play_x0), (int)(z - s_play_z0), (int)s_play_ex, (int)s_play_ez,
           s_has_player_char && s_player_char.clip >= 0 ? s_player_char.model->clips[s_player_char.clip].name : "-");
    return ok;
}

static void InputPlayStep(uint32_t frame, fix16_t *x, fix16_t *y, fix16_t *z, SVECTOR *rot, uint32_t vblanks) {
    if (s_play_phase == 3) {
        /* TRAVESSIAJOGO: um voo de verdade pelo laço do jogo, logo depois do INPUTPLAY (o quadro 300 troca de sala): sobe 1 m e
         * volta ao mesmo ponto (o destino é o lugar de saída: não atravessa nada e os autotestes seguintes acham o jogador onde
         * estava). Cancelado por outro autoteste, reprova dizendo isso, em vez de o gate não achar o marcador. */
        (void)frame;
        if (s_trav_teste == 1 && !s_trav.on) {
            s_trav_teste = 2;
            printf("PS1ENGINE:TRAVESSIAJOGO FAIL o voo foi cancelado no quadro %u\n", (unsigned)frame);
        }
        if (s_trav_teste == 0 && !s_trav.on) {
            s_trav_teste = 1;
            s_trav.sala = SceneManager_GetActiveRoom();
            s_trav.on = true;
            s_trav.x0 = s_trav.x1 = Fix16ToUnits(*x);
            s_trav.y0 = s_trav.y1 = Fix16ToUnits(*y);
            s_trav.z0 = s_trav.z1 = Fix16ToUnits(*z);
            s_trav.arc = 1024;
            s_trav.t = 0;
            s_trav.frames = 40u;
            s_trav.room = 0u;
            s_trav_pico = s_trav.y0;
        }
        return;
    }
    if (s_play_phase == 0) {
        if (frame < 150u) s_play_rot_inicio = *rot; /* (DT-404) o giro antes do Novo jogo (quadro 150) e da cena */
        if ((Cutscene_Active() || Interaction_MessageOpen()) && frame + 70u > s_play_limite) s_play_limite = frame + 70u;
        /* DT-404: a mensagem da 1ª visita da sala (o eventos.ps1s) só fecha com o botão: o teste aperta "Interagir" (o 1º
         * aperto mostra o texto todo, o 2º fecha), como o jogador faria */
        if (Interaction_MessageOpen() && !Cutscene_Active()) {
            Interaction_Update(SceneManager_GetActiveRoom(), 0, 0, 0, true);
            if (!Interaction_MessageOpen()) printf("PS1ENGINE:INPUTPLAY fechou a mensagem da sala no quadro %u\n", (unsigned)frame);
            return;
        }
        if (frame >= s_play_limite) {
            printf("PS1ENGINE:INPUTPLAY FAIL o jogo nao liberou o controle ate o quadro %u (estado=%d travado=%d reagindo=%d)\n",
                   (unsigned)s_play_limite, (int)s_game_state, (int)SceneManager_IsInputLocked(), (int)Combat_PlayerReacting());
            s_play_phase = 3;
            s_force_clip = CLIP_ANDAR;
            return;
        }
        if (frame < 160u || s_game_state != GAME_STATE_PLAYING || SceneManager_IsInputLocked() || Cutscene_Active() || Interaction_MessageOpen() ||
            Combat_PlayerReacting() || Combat_PlayerDead()) return;
        if (s_play_limite > 230u) {
            /* DT-404: houve uma cena antes (a do "Início do jogo") e ela pode ter deixado o jogador encostado numa parede:
             * o teste roda no começo do roteiro, como num jogo sem a cena (o lugar é devolvido no fim do teste) */
            *x = (fix16_t)((int32_t)g_GameFlow.start_pos.vx * 64);
            *y = (fix16_t)((int32_t)g_GameFlow.start_pos.vy * 64);
            *z = (fix16_t)((int32_t)g_GameFlow.start_pos.vz * 64);
            *rot = s_play_rot_inicio;
        }
        s_play_rot_orig = *rot;
        play_rumo_livre(*x, *y, *z, rot); /* DT-484 */
        s_play_x0 = *x; s_play_y0 = *y; s_play_z0 = *z; s_play_rot0 = *rot;
        s_play_ex = s_play_ez = 0;
        memset(&s_play_pad, 0, sizeof(s_play_pad));
        s_play_pad.type = PAD_ID_DIGITAL;
        s_play_pad.btn = (uint16_t)~(g_Controls.binding[ACT_FRENTE] | g_Controls.binding[ACT_CORRER]);
        s_fake_pad = &s_play_pad;
        s_play_phase = 1;
        s_play_frames = 0;
    }
    if (s_play_frames == 10u) {
        if (s_play_phase == 1) {
            s_play_ok1 = play_check(*x, *z, CLIP_CORRER, "digital");
            *x = s_play_x0; *z = s_play_z0; *rot = s_play_rot0;
            s_play_ex = s_play_ez = 0;
            s_play_pad.type = PAD_ID_ANALOG;
            s_play_pad.btn = 0xFFFF;
            s_play_pad.rs_x = s_play_pad.rs_y = s_play_pad.ls_x = 128;
            s_play_pad.ls_y = 0;
            s_play_phase = 2;
            s_play_frames = 0;
        } else {
            bool analog_runs = g_Controls.analog_enabled && g_Controls.axis[1] == AXIS_ANDAR && g_Controls.run_at_edge;
            bool ok2;
            if (analog_runs || !g_Controls.analog_enabled) {
                ok2 = play_check(*x, *z, analog_runs ? CLIP_CORRER : CLIP_PARADO, analog_runs ? "analogico" : "analogico desligado");
            } else {
                printf("PS1ENGINE:INPUTPLAY analogico com outro mapa: fase 2 so conferida pelo INPUTTEST\n");
                ok2 = true;
            }
            printf(s_play_ok1 && ok2 ? "PS1ENGINE:INPUTPLAY OK\n" : "PS1ENGINE:INPUTPLAY FAIL\n");
            *x = s_play_x0; *y = s_play_y0; *z = s_play_z0; *rot = s_play_rot_orig; /* DT-484: o giro de antes do teste */
            s_fake_pad = NULL;
            s_play_phase = 3;
            s_force_clip = CLIP_ANDAR; /* a imagem do quadro 240 mostra o jogador andando */
            return;
        }
    }
    /* este quadro: o laço vai mover o jogador com estes vblanks */
    if (s_play_phase == 1 || (s_play_phase == 2 && g_Controls.analog_enabled && g_Controls.axis[1] == AXIS_ANDAR && g_Controls.run_at_edge)) {
        play_expect_run(rot, vblanks);
    }
    s_play_frames++;
}
#endif

#ifdef PS1_SELFTEST_GAMEPLAY
/*
 * HUDSHOT: depois do INPUTPLAY, cada estilo da barra de vida fica 12 quadros na tela num estado diferente e a área
 * dele é lida da VRAM e mandada pelo TTY (a esteira monta um PNG por estilo):
 *   ECG envenenado (55), BARRA logo depois de um golpe 80 -> 45 (rastro), ROSTO crítico (35), ORBE em perigo (25).
 * Os inimigos ficam congelados até o fim; depois a vida volta a 100 e o estilo ao inicial.
 * 27/10: os 4 estilos só no exemplo da engine (o gate passa PS1_SELFTEST_HUD_TODOS ao MeuJogoPS1); num jogo, só o
 * estilo escolhido aparece, nem no teste o jogador vê outra barra.
 */
#ifdef PS1_SELFTEST_HUD_TODOS
#define HUD_SHOT_PASSOS HUD_STYLE_COUNT
#define HUD_SHOT_ESTILO(k) (k)
#else
#define HUD_SHOT_PASSOS 1u
#define HUD_SHOT_ESTILO(k) ((uint32_t)g_HudDefaultStyle)
#endif
static int s_hud_shot = -1;          /* -1 esperando, 0..3 estilo na tela, 4 pronto */
static uint32_t s_hud_shot_start;
static uint32_t s_hud_shot_count;

typedef struct { int16_t x, y, w, h; } HudRect;
static const HudRect s_hud_rects[HUD_STYLE_COUNT] = {
    { 10, 180, 96, 48 },   /* ECG com a moldura */
    { 14, 204, 108, 20 },  /* barra */
    { 12, 180, 48, 52 },   /* retrato e a barrinha */
    { 8, 166, 68, 68 },    /* orbe com as pontas */
};

static void HudShotStep(uint32_t frame) {
    if (s_hud_shot == 4) return;
    if (s_hud_shot < 0) {
        if (s_play_phase != 3 || s_game_state != GAME_STATE_PLAYING) return;
        s_hud_shot = 0;
        s_hud_shot_start = frame;
    }
    uint32_t k = (frame - s_hud_shot_start) / 12u, sub = (frame - s_hud_shot_start) % 12u;
    if (k >= HUD_SHOT_PASSOS) {
        Combat_SetPlayerHealth(100);
        HUD_SetStyle((HealthHudStyle)g_HudDefaultStyle);
        printf(s_hud_shot_count == HUD_SHOT_PASSOS ? "PS1ENGINE:HUDSHOT OK estilos=%u\n" : "PS1ENGINE:HUDSHOT FAIL estilos=%u\n",
               (unsigned)s_hud_shot_count);
        s_hud_shot = 4;
        return;
    }
    uint32_t estilo = HUD_SHOT_ESTILO(k);
    s_hud_shot = (int)estilo;
    if (sub != 0 && !(estilo == 1 && sub == 3)) return;
    HUD_SetStyle((HealthHudStyle)estilo);
    switch (estilo) {
    case 0: Combat_SetPlayerHealth(55); Combat_PoisonPlayer(10000); break;
    case 1:
        if (sub == 0) Combat_SetPlayerHealth(80);
        else Combat_DamagePlayer(35, false); /* golpe: o rastro aparece */
        break;
    case 2: Combat_SetPlayerHealth(35); break;
    default: Combat_SetPlayerHealth(25); break;
    }
}

/*
 * FLOWTEST: o roteiro inteiro no laço do jogo, sem controle (a esteira faz o papel do jogador):
 *   tela de início (foto) -> START -> menu (foto; o roteiro de testes escolhe Novo jogo no quadro 150) -> jogo
 *   (INPUTPLAY e HUDSHOT) -> o jogador vai para a área do final -> tela do final (foto) -> créditos (foto) ->
 *   tela de início de novo (foto). Cada foto vai para tools/verify/saida/jogo_tela_<nome>.png.
 */
static int s_flow_phase;              /* 0 início, 1 menu/jogo, 7 passando pela porta, 2 indo ao final, 3 final, 4 créditos, 6 foto da volta, 5 pronto */
static bool s_flow_door_done;         /* o TRANSTEST já passou pela porta */
static uint32_t s_flow_door_from, s_flow_door_to, s_flow_door_count, s_flow_door_pre;
static uint32_t s_flow_mark;          /* quadro em que a fase atual começou */
static const char *s_fb_dump_name;

static void FlowShot(uint32_t frame, const char *name) {
    s_fb_dump_frame = frame;
    s_fb_dump_name = name;
}

static void FlowTestStep(uint32_t frame, fix16_t *pos_x, fix16_t *pos_y, fix16_t *pos_z) {
    if (s_flow_phase == 5) return;
    /* a cena que pode ser pulada é pulada, como o jogador faz (um jogo com a abertura longa, o Hollow Creek, 25/10:
     * esperar a cena inteira passava do tempo da rodada); só antes de ir ao final: a cena "antes do final" a fase 2
     * espera inteira. O CUTSCENETEST testa as cenas do começo ao fim */
    if (s_flow_phase == 1 && Cutscene_Active() && Cutscene_Current() && Cutscene_Current()->skippable) {
        Cutscene_Finish(); /* o mesmo que o START faz no UpdateCutscene: a cena acaba e a câmera e o jogador voltam */
        EndCutsceneView();
    }
    if (frame == 60u) {
        if (s_game_state != GAME_STATE_PRESS_START) {
            printf("PS1ENGINE:FLOWTEST FAIL o jogo nao comecou na tela de inicio (estado=%d)\n", (int)s_game_state);
            s_flow_phase = 5;
            return;
        }
        FlowShot(frame, "inicio");
    }
    if (frame == 100u && s_game_state == GAME_STATE_PRESS_START) {
        s_game_state = GAME_STATE_TITLE_MENU; /* o START da tela de início */
        s_menu_pad_cooldown = 20;
        s_flow_phase = 1;
    }
    if (frame == 120u) FlowShot(frame, "menu");
    if (s_flow_phase == 1 && s_hud_shot == 4 && frame > 300u && s_game_state == GAME_STATE_PLAYING && !s_flow_door_done) {
        /*
         * TRANSTEST (22/10): passa por uma porta da sala pelo caminho do jogo (SceneManager_TriggerPortal, a mesma do
         * botão Interagir): a troca tem de terminar (de volta ao jogo, na sala do outro lado) e mede cada fase (TRANS)
         */
        s_flow_door_done = true;
        const RoomDefinition *room = SceneManager_GetActiveRoom();
        const PortalDefinition *door = NULL;
        for (uint32_t i = 0; room && i < room->portal_count && !door; i++) {
            if (Interaction_PortalAllowed(&room->portals[i])) door = &room->portals[i];
        }
        if (!door) {
            printf("PS1ENGINE:TRANSTEST SKIP a sala %u nao tem porta aberta\n", room ? (unsigned)room->id : 0u);
        } else {
            GarantirDiscoDaSala(door->target_room_id);
            s_flow_door_from = room->id;
            s_flow_door_to = door->target_room_id;
            s_flow_door_count = s_trans_count;
            s_flow_door_pre = RoomRender_PreloadedUsed();
            if (SceneManager_TriggerPortal(door)) {
                TransMeasureBegin(room->id, door->target_room_id);
                s_flow_phase = 7;
                s_flow_mark = frame;
                return;
            }
            printf("PS1ENGINE:TRANSTEST FAIL a porta %u -> %u nao abriu\n", (unsigned)room->id, (unsigned)door->target_room_id);
        }
    }
    if (s_flow_phase == 7) {
        const RoomDefinition *now = SceneManager_GetActiveRoom();
        if (s_trans_count != s_flow_door_count && SceneManager_GetTransitionState() == TRANSITION_STATE_IDLE) {
            bool ok = now && now->id == s_flow_door_to && !SceneManager_IsInputLocked() && RoomRender_ActiveRoom() == now;
            /* a sala lida pela troca aproveitada (sem ler o TMD de novo); só nas salas inteiras (as de células leem aos
             * poucos) e fora do modo ao vivo */
            bool inteira = now && now->tmd_asset_name && now->cell_count == 0;
            bool reuso = RoomRender_PreloadedUsed() != s_flow_door_pre;
#ifndef PS1_HOTRELOAD
            if (inteira && !reuso) ok = false;
#endif
            printf(ok ? "PS1ENGINE:TRANSTEST OK porta %u -> %u em %u vblanks (pior quadro %u); de volta ao jogo na sala do outro lado, a sala lida pela troca %s\n"
                      : "PS1ENGINE:TRANSTEST FAIL porta %u -> %u em %u vblanks (pior quadro %u): a sala nao mudou, o controle ficou preso ou a sala foi lida de novo (%s)\n",
                   (unsigned)s_flow_door_from, (unsigned)s_flow_door_to, (unsigned)s_trans.total, (unsigned)s_trans.pior,
                   !inteira ? "(sala de celulas: le aos poucos)" : reuso ? "aproveitada" : "lida de novo");
            s_flow_phase = 1;
        } else if (frame - s_flow_mark > 900u) {
            printf("PS1ENGINE:TRANSTEST FAIL a troca %u -> %u nao terminou em 900 quadros (estado %d)\n", (unsigned)s_flow_door_from,
                   (unsigned)s_flow_door_to, (int)SceneManager_GetTransitionState());
            s_flow_phase = 1;
        }
        return;
    }
    if (s_flow_phase == 1 && s_hud_shot == 4 && frame > 300u && s_game_state == GAME_STATE_PLAYING) { /* depois das conferências do quadro 240 */
        if (g_GameFlow.ending_room == 0) {
            printf("PS1ENGINE:FLOWTEST SKIP o roteiro nao tem final\n");
            s_flow_phase = 5;
            return;
        }
        /* vai para a sala do final e pisa no meio da área (pés no chão dela), pela troca de sala do jogo (a tela de
         * carregamento: a música do CD para antes da leitura; 22/10, a leitura direta com a música XA da sala 2
         * correndo prendia o leitor) */
        GarantirDiscoDaSala(g_GameFlow.ending_room);
        const RoomAABB *b = &g_GameFlow.ending_box;
        int32_t y = 0;
        if (y < b->min.vy) y = b->min.vy;
        if (y > b->max.vy) y = b->max.vy;
        *pos_x = (fix16_t)((((int32_t)b->min.vx + b->max.vx) / 2) << 6);
        *pos_y = (fix16_t)(y << 6);
        PlayerLanded();
        *pos_z = (fix16_t)((((int32_t)b->min.vz + b->max.vz) / 2) << 6);
        if (!StartLoadAt(g_GameFlow.ending_room, *pos_x, *pos_y, *pos_z)) {
            SceneManager_PrepareRoom(g_GameFlow.ending_room);
            SceneManager_SwapArenas();
        }
        s_flow_phase = 2;
        s_flow_mark = frame;
        return;
    }
    if (s_flow_phase == 2) {
        /* 25/10: o final pode começar antes de a troca para a sala do final acabar (o jogador posto na área do final; no
         * Hollow Creek a troca ficava parada fora do jogo e o teste esperava para sempre): o estado do final vale primeiro */
        if (s_game_state == GAME_STATE_ENDING) {
            s_flow_phase = 3;
            s_flow_mark = frame;
            return;
        }
        if (SceneManager_GetTransitionState() != TRANSITION_STATE_IDLE) {
            s_flow_mark = frame; /* a tela de carregamento da sala do final: o prazo conta depois dela */
            return;
        }
        if (Cutscene_Active()) {
            /* a cena "antes do final" toca: espera ela acabar (sem tempo limite) e tira uma foto no meio */
            static bool s_cut_shot;
            if (!s_cut_shot && Cutscene_TimeMs() * 2u >= Cutscene_Current()->duration_ms) {
                FlowShot(frame, "cena");
                s_cut_shot = true;
            }
            s_flow_mark = frame;
            return;
        }
        if (s_game_state == GAME_STATE_ENDING) {
            s_flow_phase = 3;
            s_flow_mark = frame;
        } else if (frame - s_flow_mark > 120u) {
            printf("PS1ENGINE:FLOWTEST FAIL a area do final nao terminou o jogo (estado=%d)\n", (int)s_game_state);
            s_flow_phase = 5;
        }
        return;
    }
    if (s_flow_phase == 3) {
        if (frame - s_flow_mark == 60u) FlowShot(frame, "final");
        if (s_game_state == GAME_STATE_CREDITS) {
            s_flow_phase = 4;
            s_flow_mark = frame;
        }
        return;
    }
    if (s_flow_phase == 4) {
        if (frame - s_flow_mark == 40u) FlowShot(frame, "creditos");
        if (s_game_state == GAME_STATE_PRESS_START) {
            FlowShot(frame + 10u, "volta"); /* a foto antes do OK: a esteira para de ouvir quando vê todos os OK */
            s_flow_phase = 6;
            s_flow_mark = frame;
        } else if (frame - s_flow_mark > 3000u) {
            printf("PS1ENGINE:FLOWTEST FAIL os creditos nao terminaram\n");
            s_flow_phase = 5;
        }
        return;
    }
    if (s_flow_phase == 6 && frame == s_flow_mark + 12u) {
        printf("PS1ENGINE:FLOWTEST OK inicio -> menu -> jogo -> final (sala %u, %u s) -> creditos -> inicio\n",
               (unsigned)g_GameFlow.ending_room, (unsigned)g_GameFlow.ending_seconds);
        s_flow_phase = 5;
    }
}

/* Depois do quadro desenhado: manda a área do estilo na tela (hex BGR555 por linha) */
static void HudShotDump(const DRAWENV *env, uint32_t frame) {
    if (s_hud_shot < 0 || s_hud_shot > 3 || (frame - s_hud_shot_start) % 12u != 10u) return;
    const HudRect *r = &s_hud_rects[s_hud_shot];
    static char hex[128 * 4 + 1];
    static const char digits[] = "0123456789ABCDEF";
    DrawSync(0);
    for (int y = 0; y < r->h; y++) {
        RECT rr = { (short)(env->clip.x + r->x), (short)(env->clip.y + r->y + y), r->w, 1 };
        StoreImage(&rr, (uint32_t *)s_probe_rows);
        DrawSync(0);
        for (int x = 0; x < r->w; x++) {
            uint16_t c = (uint16_t)(s_probe_rows[x] & 0x7FFF);
            for (int d = 0; d < 4; d++) hex[x * 4 + d] = digits[(c >> (12 - 4 * d)) & 15];
        }
        hex[r->w * 4] = 0;
        printf("PS1ENGINE:HUDDUMP estilo=%s w=%d h=%d linha=%d %s\n", HUD_StyleName((HealthHudStyle)s_hud_shot), r->w, r->h, y, hex);
    }
    s_hud_shot_count++;
}
#endif

/* Laço Principal Canônico do Target com 60 FPS e Zero Ponto Flutuante */
/* Telas do roteiro e menus (início, final, título, créditos, teste de som, cartão): processa e desenha o quadro.
   Devolve false no jogo (o quadro é do GameplayUpdate/GameplayRender). */
static bool ScreenStateFrame(uint32_t vblanks, fix16_t *pos_x, fix16_t *pos_y, fix16_t *pos_z) {
    if (s_game_state == GAME_STATE_PRESS_START) {
        ProcessPressStart(vblanks);
        ClearOTagR(s_ot[s_active_buf], OT_LENGTH);
        s_prim_offset[s_active_buf] = 0;
        RenderPressStart();
    } else if (s_game_state == GAME_STATE_ENDING) {
        ProcessEnding(vblanks);
        ClearOTagR(s_ot[s_active_buf], OT_LENGTH);
        s_prim_offset[s_active_buf] = 0;
        RenderEnding();
    } else if (s_game_state == GAME_STATE_TITLE_MENU) {
        ProcessTitleMenuInput(pos_x, pos_y, pos_z);
        if (!TitleMenu_Enabled((uint32_t)s_menu_selection)) TitleMenu_Step(1);

        ClearOTagR(s_ot[s_active_buf], OT_LENGTH);
        s_prim_offset[s_active_buf] = 0;

        RenderTitleMenu(s_ot[s_active_buf], s_prim_pool[s_active_buf],
                        &s_prim_offset[s_active_buf]);
    } else if (s_game_state == GAME_STATE_CREDITS) {
        ProcessCreditsInput();

        ClearOTagR(s_ot[s_active_buf], OT_LENGTH);
        s_prim_offset[s_active_buf] = 0;

        RenderCredits();
    } else if (s_game_state == GAME_STATE_SOUNDTEST) {
        ProcessSoundTest();
        ClearOTagR(s_ot[s_active_buf], OT_LENGTH);
        s_prim_offset[s_active_buf] = 0;
        RenderSoundTest();
    } else if (s_game_state == GAME_STATE_SAVEMC) {
        ProcessSaveMcInput(Pad());

        ClearOTagR(s_ot[s_active_buf], OT_LENGTH);
        s_prim_offset[s_active_buf] = 0;

        RenderSaveMcScreen();
    } else if (s_game_state == GAME_STATE_OPTIONS) {
        ProcessOptionsInput();
        ClearOTagR(s_ot[s_active_buf], OT_LENGTH);
        s_prim_offset[s_active_buf] = 0;
        RenderOptions(s_ot[s_active_buf], s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf]);
    } else {
        return false;
    }
    return true;
}

/* a câmera de seguir e o modo foto (DT-191): a sala de agora (troca = começa no lugar), se a vista é a deles e a dica */
static const RoomDefinition *s_follow_room;
static bool s_follow_owned;
static uint32_t s_photo_hint;

/*
 * P08 (21/11/2026): o quadro do jogo em passos (o GameplayUpdate chama um por vez, na ordem de antes). Os passos dividem
 * o que o passo 1 decide (a cena tocando, o modo foto, o "Interagir", a pausa, a conversa travada) e o tiro do passo 4.
 * Cada passo é static e chamado uma vez: o compilador os põe de volta dentro do GameplayUpdate.
 */
typedef struct {
    bool in_cut, photo, interact, interact_used, paused, talk_frozen, fired;
} QuadroJogo;

/* Passo 1: o tremor, a cena tocando, o modo foto, o "Interagir" (NPC, objeto), o caderno, o menu de depuração e a pausa */
static void Quadro_Entrada(QuadroJogo *q, uint32_t vblanks, fix16_t *pos_x, fix16_t *pos_y, fix16_t *pos_z, SVECTOR *rotation) {
    Shake_Update(vblanks, VideoHz()); /* o tremor da câmera (item 52d) */
    /* 0. Cena tocando: o controle não mexe no jogador (START pula); senão, interagir (mensagem, item) */
    bool in_cut = Cutscene_Active();
    uint32_t frame_ms = vblanks * 1000u / (VideoHz() ? VideoHz() : 60u);
    {
        const PADTYPE *up = Pad();
        static uint16_t u_antes;
        uint16_t u_held = (up && up->stat == 0) ? (uint16_t)~up->btn : 0u;
        uint16_t u_ap = (uint16_t)(u_held & (uint16_t)~u_antes);
        u_antes = u_held;
        if (!in_cut && !Enigma_Ativo() && !s_pausa && !Caderno_Aberto() && !Interaction_MessageOpen()) {
            if (!Loja_IsOpen() && !Batalha_Active() && !Motor2D_Active() && (u_ap & PAD_SELECT) && (u_held & PAD_TRIANGLE)) InvUI_Toggle();
            if (InvUI_IsOpen()) InvUI_Update(u_ap, Text_NowMs());
            else if (Loja_IsOpen()) Loja_Update(u_ap);
            else if (Batalha_Active()) Batalha_Update(u_ap, frame_ms);
            else if (Motor2D_Active()) Motor2D_Step(s_pad_buff[0], s_pad_buff[1], frame_ms);
        }
    }
    /* o modo foto (DT-191): a ação FOTO congela o jogo e solta a câmera; de novo, volta */
    if (!in_cut && !Combat_GameOver() && Input_Pressed(&s_input, ACT_FOTO)) {
        CameraFollow_SetPhoto(!CameraFollow_Photo());
        s_photo_hint = CameraFollow_Photo() ? 150u : 0u;
        printf("PS1ENGINE:FOTO %s\n", CameraFollow_Photo() ? "ligado" : "desligado");
    }
    if ((in_cut || Combat_GameOver()) && CameraFollow_Photo()) CameraFollow_SetPhoto(0);
    bool photo = CameraFollow_Photo() != 0;
    bool in_enigma = Enigma_Ativo();
    if (in_enigma) {
        const PADTYPE *ep = Pad();
        static uint16_t e_held_antes;
        uint16_t e_held = ep->stat == 0 ? (uint16_t)~ep->btn : 0u;
        uint16_t e_ap = e_held & (uint16_t)~e_held_antes;
        e_held_antes = e_held;
        Enigma_Passo(e_ap, vblanks);
        int esom = Enigma_TomarSom();
        if (esom == ENIGMA_ABERTO) Sound_Play("ITEM");
        else if (esom == ENIGMA_ACERTO || esom == ENIGMA_CLIQUE) Sound_Play("PASSO");
    }
    bool interact = !photo && !s_pausa && !in_enigma && Input_Pressed(&s_input, ACT_INTERAGIR) != 0, interact_used = false;
    if (s_trav.on && !Interaction_MessageOpen()) interact = false; /* no ar não se interage: nem armário nem outro gancho em cadeia */
    if (in_cut) {
        UpdateCutscene(pos_x, pos_y, pos_z, rotation, vblanks);
    } else if (!in_enigma) {
        /* Bloco 3: "Interagir" perto e de frente para um NPC: ele fala (a mensagem com a voz dele) */
        if (interact && !Interaction_MessageOpen() &&
            Npc_TryTalk(Fix16ToUnits(*pos_x), Fix16ToUnits(*pos_z), isin(rotation->vy), icos(rotation->vy))) {
            interact_used = true;
        } else {
            ROTA_MEDE_INI(0);
            /* EF59: cima e baixo trocam a opção da mensagem com escolhas */
            if (Interaction_ChoiceOpen())
                Interaction_ChoiceMove((Input_Pressed(&s_input, ACT_TRAS) ? 1 : 0) - (Input_Pressed(&s_input, ACT_FRENTE) ? 1 : 0));
            interact_used = Interaction_Update(SceneManager_GetActiveRoom(), Fix16ToUnits(*pos_x), Fix16ToUnits(*pos_y), Fix16ToUnits(*pos_z), interact);
            ROTA_MEDE_FIM(0);
        }
    }
    {
        /* G9: um toque no SELECT (solto sem L1/L2/R1/R2 no meio: esses são os atalhos de depuração) abre e fecha o
         * caderno; aberto, as setas folheiam */
        const PADTYPE *cp = Pad();
        static uint16_t held_antes;
        static bool sel_sujo;
        const uint16_t ombros = PAD_L1 | PAD_L2 | PAD_R1 | PAD_R2;
        uint16_t held = cp->stat == 0 ? (uint16_t)~cp->btn : 0u;
        uint16_t apertou = held & (uint16_t)~held_antes, soltou = (uint16_t)~held & held_antes;
        if (held & PAD_SELECT && held & ombros) sel_sujo = true;
        if (apertou & PAD_SELECT) sel_sujo = (held & ombros) != 0;
        if (soltou & PAD_SELECT && !sel_sujo && !in_cut && !in_enigma && !Interaction_MessageOpen()) Caderno_Abrir(!Caderno_Aberto());
        else if (Caderno_Aberto()) Caderno_Botoes(apertou & (uint16_t)~PAD_SELECT);
        held_antes = held;
    }
    {
        /* EF1 (21/11): o menu de pausa: um toque no START (solto sem outro botão no meio: o START + quadrado salva e o
         * START + SELECT volta ao título, que seguem como antes) abre e fecha; o jogo espera como na mensagem */
        const PADTYPE *pp = Pad();
        static uint16_t p_antes;
        static bool st_sujo;
        uint16_t h = pp->stat == 0 ? (uint16_t)~pp->btn : 0u;
        uint16_t ap = h & (uint16_t)~p_antes, so = (uint16_t)~h & p_antes;
        if (ap & PAD_START) st_sujo = (h & (uint16_t)~PAD_START) != 0;
        else if ((h & PAD_START) && (h & (uint16_t)~PAD_START)) st_sujo = true;
        if ((so & PAD_START) && !st_sujo && !in_cut && !in_enigma && !photo && !Combat_GameOver() && !Interaction_MessageOpen() && !Caderno_Aberto()) {
            s_pausa = !s_pausa;
            s_pausa_sel = 0;
        } else if (s_pausa) {
            if (ap & PAD_UP) s_pausa_sel = (s_pausa_sel + 2) % 3;
            else if (ap & PAD_DOWN) s_pausa_sel = (s_pausa_sel + 1) % 3;
            else if (ap & (PAD_CIRCLE | PAD_TRIANGLE)) s_pausa = false;
            else if (ap & PAD_CROSS) {
                s_pausa = false;
                if (s_pausa_sel == 1) {
                    s_opt_do_jogo = true;
                    EnterOptions();
                } else if (s_pausa_sel == 2) {
                    s_game_state = GAME_STATE_TITLE_MENU;
                    s_menu_pad_cooldown = 20;
                }
            }
        }
        p_antes = h;
    }
#ifdef PS1_DIARIO
    {
        /* G3: L1 + L2 + R1 + R2 + SELECT abre e fecha o menu de depuração (só no disco de teste) */
        PADTYPE *dp = Pad();
        static bool combo_antes;
        bool combo = dp->stat == 0 && !(dp->btn & (PAD_L1 | PAD_L2 | PAD_R1 | PAD_R2 | PAD_SELECT));
        if (combo && !combo_antes) {
            s_dbg_open = !s_dbg_open;
            s_dbg_msg = "";
        }
        combo_antes = combo;
        s_dbg_px = Fix16ToUnits(*pos_x);
        s_dbg_pz = Fix16ToUnits(*pos_z);
        if (s_dbg_open && !combo && dp->stat == 0) Dbg_Input(dp, s_dbg_px, s_dbg_pz);
    }
    bool paused = in_cut || in_enigma || Interaction_MessageOpen() || photo || s_dbg_open || s_pausa || Caderno_Aberto() || InvUI_IsOpen() || Loja_IsOpen() || Batalha_Active() || Motor2D_Active() || s_pad_solto || CdStream_TampaAberta(); /* o menu de depuração, enigma e o caderno também esperam */
#else
    /* com a mensagem, a cena, o enigma, a foto, o caderno, o controle solto (30/10) ou a tampa do CD aberta no meio de uma leitura (P33), o jogo espera */
    bool paused = in_cut || in_enigma || Interaction_MessageOpen() || photo || s_pausa || Caderno_Aberto() || InvUI_IsOpen() || Loja_IsOpen() || Batalha_Active() || Motor2D_Active() || s_pad_solto || CdStream_TampaAberta();
#endif
    /* a regra da conversa: parado na mensagem e travado até soltar depois dela (sem a animação de andar nem o tiro) */
    bool talk_frozen = TalkFrozen(Interaction_MessageOpen() || in_enigma, &s_input);
    q->in_cut = in_cut;
    q->photo = photo;
    q->interact = interact;
    q->interact_used = interact_used;
    q->paused = paused;
    q->talk_frozen = talk_frozen;
}

/* Passo 2: o esconderijo (G8): entrar e sair do armário, e o coração com o inimigo perto */
static void Quadro_Esconderijo(const QuadroJogo *q, uint32_t vblanks, fix16_t *pos_x, fix16_t *pos_z) {
    const bool interact = q->interact, interact_used = q->interact_used;
    /* 1. Entrada do Controle e Orientação; o cenário empurra o jogador para fora (desliza nas paredes) */
    {
        /* G8: o esconderijo. "Interagir" num armário (tipo 2) entra, se nenhum inimigo está a menos de 3 m (ele viu); o
         * próximo "Interagir" sai. Dentro: parado, os inimigos perdem o rastro, a vista pelas frestas e o coração no
         * controle e no som CORACAO (se o projeto tem), mais rápido com o inimigo perto. */
        const RoomInteraction *h = Interaction_TakeHide();
        int32_t px = Fix16ToUnits(*pos_x), pz = Fix16ToUnits(*pos_z);
        static uint32_t coracao_ms;
        if (Combat_Hidden()) {
            if (!h && !(interact && !interact_used)) {
                /* fica */
            } else {
                Combat_SetHidden(false);
                if (SoundBank_Find("ARMAR") >= 0) Sound_Play("ARMAR");
                printf("PS1ENGINE:HIDE saiu\n");
            }
        } else if (h) {
            int32_t perto = Combat_NearestEnemyDist(px, pz);
            if (perto >= 0 && perto < 3 * 1024) {
                static const char *const nao[1] = { "NAO DA TEMPO: ELE ESTA VENDO" };
                Interaction_ShowMessage(nao, 1);
            } else {
                Combat_SetHidden(true);
                coracao_ms = 0;
                if (SoundBank_Find("ARMAR") >= 0) Sound_Play("ARMAR");
                printf("PS1ENGINE:HIDE entrou\n");
            }
        }
        if (Combat_Hidden()) {
            int32_t perto = Combat_NearestEnemyDist(px, pz);
            uint32_t periodo = perto >= 0 && perto < 8 * 1024 ? 350u + (uint32_t)perto * 450u / (8u * 1024u) : 900u;
            coracao_ms += vblanks * 1000u / VideoHz();
            if (coracao_ms >= periodo) {
                coracao_ms = 0;
                if (SoundBank_Find("CORAC") >= 0) Sound_Play("CORAC");
                Vibra_Pulso(perto >= 0 && perto < 4 * 1024 ? 180 : 90, 80, false);
            }
        }
    }
}

/* Passo 3: a travessia (o gancho: o voo até o destino) ou a física do jogador */
static void Quadro_Travessia(const QuadroJogo *q, uint32_t vblanks, fix16_t *pos_x, fix16_t *pos_y, fix16_t *pos_z, SVECTOR *rotation) {
    const bool in_cut = q->in_cut, paused = q->paused, talk_frozen = q->talk_frozen;
    /* 07/11/2026: a travessia: parado o controle e a física, o jogador voa até o destino: mira no começo, no ar depois */
    if (!s_trav.on && !paused && !Combat_Hidden()) {
        const RoomInteraction *tv = Interaction_TakeTravessia();
        if (tv) {
            s_trav.on = true;
            s_trav.x0 = Fix16ToUnits(*pos_x);
            s_trav.y0 = Fix16ToUnits(*pos_y);
            s_trav.z0 = Fix16ToUnits(*pos_z);
            s_trav.room = tv->trav_room;
            s_trav.sala = SceneManager_GetActiveRoom();
            s_trav.chega_x = tv->trav_x;
            s_trav.chega_y = tv->trav_y;
            s_trav.chega_z = tv->trav_z;
            if (s_trav.room) {
                /* o destino está nas coordenadas da outra sala: aqui o jogador só sobe, e a outra sala entra quando acaba */
                s_trav.x1 = s_trav.x0;
                s_trav.y1 = s_trav.y0 - tv->trav_arc;
                s_trav.z1 = s_trav.z0;
                s_trav.arc = 0;
            } else {
                s_trav.x1 = tv->trav_x;
                s_trav.y1 = tv->trav_y;
                s_trav.z1 = tv->trav_z;
                s_trav.arc = tv->trav_arc;
            }
            s_trav.t = 0;
            s_trav.frames = tv->trav_frames ? tv->trav_frames : 1u;
            if (!s_trav.room) rotation->vy = (int16_t)((Combat_Atan2Deg(s_trav.x1 - s_trav.x0, s_trav.z1 - s_trav.z0) * 4096 / 360) & 4095);
            if (SoundBank_Find("GANCHO") >= 0) Sound_Play("GANCHO");
            printf("PS1ENGINE:TRAVESSIA comecou sala=%u quadros=%u\n", (unsigned)s_trav.room, (unsigned)s_trav.frames);
        }
    }
    /* morreu, começou uma cena ou a sala mudou: o voo acaba onde está, e a gravidade faz o resto */
    if (s_trav.on && (in_cut || Combat_PlayerDead() || Combat_GameOver() || SceneManager_GetActiveRoom() != s_trav.sala)) {
        s_trav.on = false;
        s_in_aim = false;
        s_fall = 0;
        s_in_air = true;
    }
    if (s_trav.on && paused) {
        /* a mensagem ou o modo foto param o voo no lugar */
    } else if (s_trav.on) {
        s_trav.t += vblanks;
        int32_t tx, ty, tz;
        Travessia_Ponto(s_trav.x0, s_trav.y0, s_trav.z0, s_trav.x1, s_trav.y1, s_trav.z1, s_trav.arc, s_trav.t, s_trav.frames, &tx, &ty, &tz);
        *pos_x = UnitsToFix16(tx);
        *pos_y = UnitsToFix16(ty);
        *pos_z = UnitsToFix16(tz);
#ifdef PS1_SELFTEST_GAMEPLAY
        if (s_trav_teste == 1 && ty < s_trav_pico) s_trav_pico = ty;
#endif
        s_fall = 0;
        s_in_move = s_in_run = s_in_fire = false;
        s_in_aim = s_trav.t < s_trav.frames / 5u;
        s_in_air = !s_in_aim;
        if (s_trav.t >= s_trav.frames) {
            /* sem PlayerLanded nem s_rest_y: destino sem chão embaixo, o jogador cai até o chão de antes, em vez de ficar no ar */
            s_trav.on = false;
            s_fall = 0;
            s_in_aim = false;
            s_in_air = true;
            printf("PS1ENGINE:TRAVESSIA chegou\n");
#ifdef PS1_SELFTEST_GAMEPLAY
            if (s_trav_teste == 1) {
                s_trav_teste = 2;
                bool voou = s_trav_pico <= s_trav.y0 - 900 && Fix16ToUnits(*pos_y) == s_trav.y1 && Fix16ToUnits(*pos_x) == s_trav.x1 && Fix16ToUnits(*pos_z) == s_trav.z1;
                printf("PS1ENGINE:TRAVESSIAJOGO %s subiu %d de 1024 unidades e voltou ao ponto de saida\n", voou ? "OK" : "FAIL", (int)(s_trav.y0 - s_trav_pico));
            }
#endif
            if (s_trav.room) (void)StartLoadAt(s_trav.room, UnitsToFix16(s_trav.chega_x), UnitsToFix16(s_trav.chega_y), UnitsToFix16(s_trav.chega_z));
        }
    } else if (!paused && !talk_frozen && !Combat_Hidden()) {
        PlayerPhysics(SceneManager_GetActiveRoom(), pos_x, pos_z, pos_y, rotation, vblanks);
    }
}

/* Passo 4: a câmera da zona, o jogador (a animação e o tiro), a poeira dos passos e a munição; devolve se atirou */
static bool Quadro_Jogador(const QuadroJogo *q, uint32_t vblanks, fix16_t *pos_x, fix16_t *pos_y, fix16_t *pos_z) {
    const bool photo = q->photo, talk_frozen = q->talk_frozen;
    /* item 6: a câmera do gatilho em que o jogador está (sem gatilhos na sala, a câmera dela) */
    {
        /* G2: a troca de câmera dentro da mesma sala, com o escurecer rápido se o roteiro pede */
        static const RoomDefinition *zona_sala;
        static int zona_antes = -1;
        int zona = RoomRender_CameraZone(Fix16ToUnits(*pos_x), Fix16ToUnits(*pos_z));
        const RoomDefinition *sala = SceneManager_GetActiveRoom();
        if (sala != zona_sala || zona != zona_antes) FundoPre_AplicarDaSala(sala, zona);
        if (sala == zona_sala && zona != zona_antes && zona_antes >= 0 && zona >= 0 && g_GameFlow.camera_cut) ScreenFx_CutDark(10);
        zona_sala = sala;
        zona_antes = zona;
    }
    if (talk_frozen || Combat_Hidden()) s_in_move = s_in_run = s_in_aim = s_in_fire = false; /* G8: no armário, parado */
    s_floor_surface = Collision_SurfaceAt(SceneManager_GetActiveRoom(), Fix16ToUnits(*pos_x), Fix16ToUnits(*pos_z));
    uint32_t passos_antes = s_steps_played;
    ROTA_MEDE_INI(4);
    bool fired = PlayerCharacter_Update(photo ? 0u : vblanks); /* na foto, o jogador fica parado na pose */
    ROTA_MEDE_FIM(4);
    if (s_steps_played != passos_antes) {
        /* G6: a poeira do passo na terra e o respingo na água */
        if (s_floor_surface == SURFACE_TERRA) Impact_Spawn(IMPACT_POEIRA, Fix16ToUnits(*pos_x), Fix16ToUnits(*pos_y) - 40, Fix16ToUnits(*pos_z));
        else if (s_floor_surface == SURFACE_AGUA || s_floor_surface == SURFACE_MOLHADO)
            Impact_Spawn(IMPACT_RESPINGO, Fix16ToUnits(*pos_x), Fix16ToUnits(*pos_y) - 40, Fix16ToUnits(*pos_z));
    }
    if (fired && !Weapon_Spend()) fired = false; /* 25/10: a munição contada */
    return fired;
}

/* Passo 5: a tensão, o combate, os NPCs, o som (o ouvinte e os sons com lugar) e a câmera de seguir */
static void Quadro_Combate(QuadroJogo *q, uint32_t vblanks, fix16_t *pos_x, fix16_t *pos_y, fix16_t *pos_z, SVECTOR *rotation) {
    const bool fired = q->fired, paused = q->paused;
    bool photo = q->photo;
    {
        /* vida, zonas de perigo, inimigos e tiro; a frente do jogador vem da matriz da GTE */
        MATRIX facing;
        RotMatrix(rotation, &facing);
        uint32_t combat_vbl = vblanks;
#ifdef PS1_SELFTEST_GAMEPLAY
        if (s_play_phase < 3 || s_hud_shot < 4) combat_vbl = 0; /* INPUTPLAY e HUDSHOT: inimigos congelados */
#endif
        if (paused) combat_vbl = 0; /* mensagem na tela: os inimigos esperam */
        ROTA_MEDE_INI(1);
        /* H3: o índice de tensão (desligado por padrão) e o tremor da mira dele */
        int32_t treme = Pti_Update(SceneManager_GetActiveRoom(), Fix16ToUnits(*pos_x), Fix16ToUnits(*pos_z),
                                   paused ? 0u : vblanks * 1000u / VideoHz());
        int32_t mira_x = facing.m[0][2], mira_z = facing.m[2][2];
        if (treme) {
            int32_t ct = icos(treme), st = isin(treme);
            mira_x = (ct * facing.m[0][2] - st * facing.m[2][2]) >> 12;
            mira_z = (st * facing.m[0][2] + ct * facing.m[2][2]) >> 12;
        }
        bool gun_fired = fired;
        if (fired) {
            const WeaponDef *cw = Arsenal_Current();
            if (cw && cw->kind == ARMA_MELEE) {
                Melee_Swing(Fix16ToUnits(*pos_x), Fix16ToUnits(*pos_y), Fix16ToUnits(*pos_z), rotation->vy,
                            cw->range_u, cw->arc_deg, cw->damage);
                gun_fired = false;
            } else if (cw && cw->kind == ARMA_PROJETIL) {
                Proj_Spawn(Fix16ToUnits(*pos_x), Fix16ToUnits(*pos_y) - 1100, Fix16ToUnits(*pos_z),
                           (mira_x * 6144) >> 12, -cw->arc_deg, (mira_z * 6144) >> 12,
                           1800, cw->damage, cw->aoe_radius, true, 255, 190, 60);
                gun_fired = false;
            }
        }
        Combat_Update(SceneManager_GetActiveRoom(), Fix16ToUnits(*pos_x), Fix16ToUnits(*pos_y), Fix16ToUnits(*pos_z),
                      mira_x, mira_z, gun_fired, combat_vbl, VideoHz());
        Npc_Update(SceneManager_GetActiveRoom(), Fix16ToUnits(*pos_x), Fix16ToUnits(*pos_z), vblanks, VideoHz()); /* Bloco 3 */
        s_sound_ear_y = Fix16ToUnits(*pos_y) - 1331; /* o ouvido a 1,3 m (o raio do som atrás da parede) */
        Sound_SetListener(Fix16ToUnits(*pos_x), Fix16ToUnits(*pos_z), facing.m[0][2], facing.m[2][2]);
        Sound_PlacedUpdate(vblanks); /* os sons longos com lugar: o volume e o raio de novo (DT-182) */
        PlayCombatSounds();
        if (!paused) {
            uint32_t c_ms = vblanks * 1000u / (VideoHz() ? VideoHz() : 60u);
            int32_t pdmg = 0;
            Proj_Update(SceneManager_GetActiveRoom(), c_ms, Fix16ToUnits(*pos_x), Fix16ToUnits(*pos_y), Fix16ToUnits(*pos_z), &pdmg);
            if (pdmg > 0) Combat_DamagePlayer(Defense_ScaleDamage(Text_NowMs(), pdmg), true);
            Boss_UpdateFromCombat(c_ms);
            if (Coop2P_Active()) {
                int32_t vs_dmg = 0;
                Coop2P_Update(SceneManager_GetActiveRoom(), s_pad_buff[1], c_ms, Fix16ToUnits(*pos_x), Fix16ToUnits(*pos_y), Fix16ToUnits(*pos_z), &vs_dmg);
                if (vs_dmg > 0) Combat_DamagePlayer(vs_dmg, true);
            }
        }
        if (!paused) NeighborSounds_Update(vblanks); /* H2: o inimigo da sala ao lado, pela porta */
        ROTA_MEDE_FIM(1);
        /* a câmera de seguir e o modo foto (DT-191): a vista montada pelo jogador vai para a sala; as cenas ganham dela */
        const RoomDefinition *cam_room = SceneManager_GetActiveRoom();
        if (cam_room != s_follow_room) {
            s_follow_room = cam_room;
            CameraFollow_Reset();
            photo = false;
        }
        int cam_on = !Cutscene_Active() &&
                     CameraFollow_Update(cam_room, Fix16ToUnits(*pos_x), Fix16ToUnits(*pos_y), Fix16ToUnits(*pos_z), facing.m[0][2],
                                         facing.m[2][2], vblanks, photo ? s_input.turn : 0, photo ? s_input.forward : 0, photo ? s_input.side : 0);
        if (cam_on) {
            RoomRender_SetViewOverride(CameraFollow_View());
            s_follow_owned = true;
        } else if (s_follow_owned) {
            if (!Cutscene_Active()) RoomRender_SetViewOverride(NULL); /* a cena já pôs a dela */
            s_follow_owned = false;
        }
        /* F63: tocando a fita com câmeras de TV, a mais perto do fantasma olha para ele com o zoom pela distância */
        int32_t olho[3];
        int tv_h = 0;
        if (s_fant_ok && !Cutscene_Active() && Fantasma_TvQuadro(s_fant_pos, olho, &tv_h) && CameraFollow_LookAt(olho, s_fant_pos, &s_tv_view)) {
            RoomRender_SetViewOverride(&s_tv_view);
            Atmosphere_TrocarH(tv_h);
            s_tv_owned = true;
        } else if (s_tv_owned) {
            Atmosphere_TrocarH(0);
            if (!cam_on && !Cutscene_Active()) RoomRender_SetViewOverride(NULL);
            s_tv_owned = false;
        }
    }
    q->photo = photo; /* a sala nova desliga a foto (a câmera recomeça) */
}

/* Passo 6: a dica do modo foto, os sustos, o roteiro do projeto (eventos.ps1s), o tremor pedido e a música */
static void Quadro_Roteiro(const QuadroJogo *q, uint32_t vblanks, fix16_t *pos_x, fix16_t *pos_y, fix16_t *pos_z) {
    const bool paused = q->paused, interact = q->interact;
    if (s_photo_hint) {
        Text_BiosPad(0);
        FntPrint(-1, "\n  MODO FOTO: direcional gira, L1/R1 aproxima\n  aperte de novo para voltar\n");
        s_photo_hint = s_photo_hint > vblanks ? s_photo_hint - vblanks : 0u;
    }
    {
        /* música dinâmica (inimigo perseguindo) e sustos da sala (sem inimigo: só o suspense) */
        const RoomDefinition *here_room = SceneManager_GetActiveRoom();
        uint32_t ms = vblanks * 1000u / VideoHz();
        if (here_room != s_scare_room) {
            s_scare_room = here_room;
            Scare_EnterRoom(here_room);
            Param_Sala(here_room ? here_room->id : 0u); /* CP1: os parâmetros da sala (sem tabela dela, os globais) */
            if (here_room) Script_Post(SCRIPT_EV_ENTRAR_SALA, (uint16_t)here_room->id); /* "quando entrar_sala N" */
            Crash_Registrar("SALA", here_room ? (int)here_room->id : -1); /* DB7 */
        }
        /* P34: as áreas de evento do roteiro (entrar, ficar, sair) com o jogador onde está, antes da VM rodar */
        Script_Areas(here_room ? (uint16_t)here_room->id : 0u, (int32_t)(*pos_x >> 6), (int32_t)(*pos_z >> 6)); /* FR7: sem o estouro do * 1024 */
        /* scripts do projeto (eventos.ps1s): rodam sempre (a mensagem que eles abrem para o resto do jogo) */
        ROTA_MEDE_INI(2);
        Script_Update(vblanks);
        RoomState_Update(vblanks); /* os giros do "girar" andam */
        ROTA_MEDE_FIM(2);
        apply_script_expression(); /* o "expressao" no rosto do jogador (DT-312) */
        {
            int32_t tx, tz;
            if (Script_TakeTeleport(&tx, &tz)) {
                *pos_x = UnitsToFix16(tx);
                *pos_z = UnitsToFix16(tz);
            }
            /* o tremor pedido pelos "tremer N" e pelas chaves de tremor da cena (DT-192) */
            int32_t shake_q = Script_TakeShake() + Cutscene_TakeShake();
            if (shake_q > 0) Shake_Add(shake_q);
        }
        Music_Update(here_room, !paused && Combat_AnyChasing(), ms);
        /* D1: a camada de tensão pelo inimigo mais perto (parada no menu de pausa) */
        Music_Tension(paused ? -1 : Combat_NearestEnemyDist(Fix16ToUnits(*pos_x), Fix16ToUnits(*pos_z)), Combat_AnyChasing(), ms);
        if (!paused) Scare_Update(here_room, Fix16ToUnits(*pos_x), Fix16ToUnits(*pos_y), Fix16ToUnits(*pos_z), ms, interact);
        if (Combat_GameOver() && !s_music_gameover) {
            s_music_gameover = true;
            if (Music_UseTrack(MUSIC_USE_GAMEOVER)) Music_PlayTrack(Music_UseTrack(MUSIC_USE_GAMEOVER));
        }
    }
}

/* Passo 7: a lanterna, o HUD, o fim de jogo e os atalhos do cartão */
static void Quadro_HudEFim(const QuadroJogo *q, uint32_t vblanks, fix16_t *pos_x, fix16_t *pos_y, fix16_t *pos_z, SVECTOR *rotation) {
    const bool in_cut = q->in_cut, photo = q->photo;
    if (!photo && Input_Pressed(&s_input, ACT_LANTERNA) && g_GameFlow.flash_enabled) {
        s_flash_on = !s_flash_on;
        Combat_SetFlashlight(s_flash_on);
        if (Sound_Play("LANTER") < 0) Sound_Play("MENUMV"); /* o clique da lanterna (28/10: o espaço LANTER; sem ele, o do menu) */
    }
    HUD_Update(vblanks * 1000u / VideoHz());
    if (Combat_GameOver()) {
        PADTYPE *gpad = Pad();
        Text_BiosPad(0);
        FntPrint(-1, "\n\n\n\n\n\n\n\n\n            FIM DE JOGO\n\n      START: voltar ao titulo\n");
        if (gpad->stat == 0 && !(gpad->btn & PAD_START)) {
            s_game_state = GAME_STATE_TITLE_MENU; /* fim de jogo (morte): volta ao menu */
            s_menu_pad_cooldown = 20;
            PlayerCharacter_Init(); /* vida cheia e pose de pé para o próximo jogo */
        }
    }
    if (!in_cut && !photo) ProcessMemCardShortcuts(pos_x, pos_y, pos_z, rotation);
}

/* Passo 8: as portas, a dica do "Interagir", o final do jogo e as cenas por área */
static void Quadro_Portas(const QuadroJogo *q, fix16_t *pos_x, fix16_t *pos_y, fix16_t *pos_z, SVECTOR *rotation) {
    const bool in_cut = q->in_cut, interact = q->interact, interact_used = q->interact_used, paused = q->paused;

    /* 2. Verificação de Gatilhos de Portal no Grafo e Gatilhos Espaciais AABB (a cena não troca de sala) */
    if (!in_cut && !Cutscene_Active()) {
        bool at_door = !s_trav.on && CheckAndTriggerPortals(pos_x, pos_y, pos_z, interact && !interact_used && !paused); /* no ar não passa por porta nenhuma */
        const RoomDefinition *here = SceneManager_GetActiveRoom();
        /* dica na tela: o que "Interagir" faz aqui */
        s_prompt = paused || s_trav.on ? NULL : Interaction_Prompt(here, Fix16ToUnits(*pos_x), Fix16ToUnits(*pos_y), Fix16ToUnits(*pos_z));
        if (!s_prompt && at_door && !paused) s_prompt = "ABRIR";
        if (Script_TakeEndNow()) {
            EnterEnding(); /* 25/10: "terminar" no script (o tempo da fuga que acabou) */
        } else if (InEndingZone(*pos_x, *pos_y, *pos_z)) {
            /* roteiro: chegou ao final; com uma cena "antes do final" nesta sala, ela toca primeiro */
            const Cutscene *c = here ? Cutscene_Find(CUT_TRIGGER_ENDING, here->id, 0, 0, 0) : NULL;
            if (c) {
                s_ending_after_cut = true;
                BeginCutscene(c, pos_x, pos_y, pos_z, rotation);
            } else {
                EnterEnding();
            }
        } else if (here) {
            /* cena por área: o jogador entrou na área marcada no editor */
            BeginCutscene(Cutscene_Find(CUT_TRIGGER_AREA, here->id, Fix16ToUnits(*pos_x), Fix16ToUnits(*pos_y), Fix16ToUnits(*pos_z)),
                          pos_x, pos_y, pos_z, rotation);
        }
    }

}

/* Quadro do jogo, parte 1: cena, interação, física, combate, scripts, barra, portais e troca de sala (P08: em passos). */
static void GameplayUpdate(uint32_t vblanks, fix16_t *pos_x, fix16_t *pos_y, fix16_t *pos_z, SVECTOR *rotation) {
    QuadroJogo q;
    Quadro_Entrada(&q, vblanks, pos_x, pos_y, pos_z, rotation);
    if (!q.paused) s_tempo_vbl += vblanks; /* EF57: o tempo jogado não conta a pausa */
    Quadro_Esconderijo(&q, vblanks, pos_x, pos_z);
    Quadro_Travessia(&q, vblanks, pos_x, pos_y, pos_z, rotation);
    q.fired = Quadro_Jogador(&q, vblanks, pos_x, pos_y, pos_z);
    Quadro_Combate(&q, vblanks, pos_x, pos_y, pos_z, rotation);
    Quadro_Roteiro(&q, vblanks, pos_x, pos_y, pos_z);
    Quadro_HudEFim(&q, vblanks, pos_x, pos_y, pos_z, rotation);
    Quadro_Portas(&q, pos_x, pos_y, pos_z, rotation);
    /* EF64 (21/11): fora das cenas (que já abaixam pelo roteiro, DT-333), a música desce para 60% enquanto um personagem
     * fala e volta depois (o ducking anda devagar, sem estalo) */
    if (!Cutscene_Active()) CDAudio_SetDuck(Voz_Falando() ? 60u : 100u);
    /* 3. Atualização de Transições, Streaming de CD, Ciclo Dia/Noite, Tentáculos e Fade de Áudio */
    if (!q.paused) {
        const RoomDefinition *cur_r = SceneManager_GetActiveRoom();
        SkyOot_Tick(cur_r, vblanks);
        Tentaculos_Passo(cur_r, vblanks, Fix16ToUnits(*pos_x), Fix16ToUnits(*pos_y), Fix16ToUnits(*pos_z));
    }
    UpdateTransitionsAndStreaming(vblanks, pos_x, pos_y, pos_z, rotation);
}

/* Quadro do jogo, parte 2: monta a OT (sala, lanterna, jogador, inimigos, barra, neblina, cena, transição). */
/* F51: o DR_AREA de uma metade (1 = a de cima, 2 = a de baixo, 0 = a tela inteira) no fim do slot (o 1º a desenhar dele) */
static void DivididaArea(uint32_t *slot, int metade) {
    uint32_t *off = &s_prim_offset[s_active_buf];
    if (*off + sizeof(DR_AREA) > PRIM_POOL_SIZE) return;
    const RECT *c = &s_draw_env[s_active_buf].clip;
    int16_t h = (int16_t)(c->h / 2);
    RECT r = { c->x, (int16_t)(c->y + (metade == 2 ? h + 1 : 0)), c->w, (int16_t)(metade == 0 ? c->h : h - 1) };
    DR_AREA *a = (DR_AREA *)&s_prim_pool[s_active_buf][*off];
    setDrawArea(a, &r);
    addPrim(slot, a);
    *off += sizeof(DR_AREA);
}

/* F51: a metade de baixo pela câmera do jogo (olho, alvo): a sala, o jogador, os inimigos, os NPCs e os sprites numa OT
 * no começo do pool (reservada no GameplayRender), ligada à OT de sempre; devolve a OT (NULL = sem vista) */
static uint32_t *DivididaMetade2(const SVECTOR *rot, fix16_t px, fix16_t py, fix16_t pz) {
    uint8_t *pool = s_prim_pool[s_active_buf];
    uint32_t *off = &s_prim_offset[s_active_buf];
    uint32_t *ot2 = (uint32_t *)pool;
    if (!CameraFollow_LookAt(s_div_olho, s_div_alvo, &s_div_vista)) return NULL;
    ClearOTagR(ot2, OT_LENGTH);
    setaddr(&ot2[0], s_ot[s_active_buf] + OT_LENGTH - 1); /* o fim dela segue para a OT de sempre */
    const MATRIX *antes = RoomRender_ViewOverride();
    RoomRender_SetViewOverride(&s_div_vista);
    SetGeomOffset(SCREEN_W / 2, SCREEN_H * 3 / 4);
    s_div_m2 = true;
    s_div_tris = RoomRender_Draw(ot2, OT_LENGTH, pool, off, PRIM_POOL_SIZE);
    RenderPlayerEntity(rot, px, py, pz, ot2, pool, off);
    Combat_DrawEnemies(ot2, OT_LENGTH, pool, off, PRIM_POOL_SIZE);
    Npc_Draw(ot2, OT_LENGTH, pool, off, PRIM_POOL_SIZE);
    Sprites_Desenhar(RoomRender_View(), ot2, OT_LENGTH, pool, off, PRIM_POOL_SIZE);
    s_div_m2 = false;
    RoomRender_SetViewOverride(antes);
    SetGeomOffset(SCREEN_W / 2, SCREEN_H / 4); /* a de cima: o mesmo H, o centro na metade (a imagem cortada, não espremida) */
    DivididaArea(ot2 + OT_LENGTH - 1, 2);
    return ot2;
}

/* F60: os pedaços do jogo, um quadro: andam (o chão é o de onde o jogador está) e as peças soltas são desenhadas girando
 * no primeiro 1,5 s; os triângulos */
static uint32_t PedacosQuadro(int32_t jx, int32_t jy, int32_t jz) {
    if (!Pedacos_Ativos(&g_Pedacos)) return 0;
    int32_t chao = jy;
    if (!Collision_GroundY(SceneManager_GetActiveRoom(), jx, jz, jy, &chao)) chao = jy;
    Pedacos_Passo(&g_Pedacos, PEDACO_GRAVIDADE, chao);
    uint32_t tri = 0;
    for (int i = 0; i < PEDACOS_MAX; i++) {
        const Pedaco *p = &g_Pedacos.p[i];
        int caco = p->ativo && p->peca == PEDACO_SEM_PECA && g_PedacoCaco[i][3];
        if (!caco && (!p->ativo || !g_PedacoModelo[i] || p->peca == PEDACO_SEM_PECA)) continue;
        int32_t x = p->x >> PEDACO_Q, y = p->y >> PEDACO_Q, z = p->z >> PEDACO_Q;
        if (!RoomRender_SphereVisible(RoomRender_View(), x, y, z, 512)) continue;
        int32_t giro = (p->idade < 45 ? p->idade : 45) * 80;
        SVECTOR r = { (int16_t)(giro + i * 512), (int16_t)(giro * 3 / 2), 0, 0 };
        VECTOR t = { x, y, z };
        MATRIX w;
        RotMatrix(&r, &w);
        TransMatrix(&w, &t);
        if (caco) { /* F59: o caco do objeto quebrado, um tetraedro na cor dele */
            static SVECTOR v[4];
            static RenderTri tt[4];
            static const int8_t cv[4][3] = { { 0, -2, 0 }, { -2, 1, -1 }, { 2, 1, -1 }, { 0, 1, 2 } };
            static const uint8_t fi[4][3] = { { 0, 2, 1 }, { 0, 3, 2 }, { 0, 1, 3 }, { 1, 2, 3 } };
            int32_t s = g_PedacoCaco[i][3] * 2; /* 4 x o tamanho / 2 por passo de cv */
            for (int k = 0; k < 4; k++) v[k].vx = (int16_t)(cv[k][0] * s), v[k].vy = (int16_t)(cv[k][1] * s), v[k].vz = (int16_t)(cv[k][2] * s);
            for (int k = 0; k < 4; k++) {
                tt[k].i0 = fi[k][0], tt[k].i1 = fi[k][1], tt[k].i2 = fi[k][2];
                tt[k].r = g_PedacoCaco[i][0], tt[k].g = g_PedacoCaco[i][1], tt[k].b = g_PedacoCaco[i][2], tt[k].pad = 0;
                tt[k].n.vx = (int16_t)((cv[fi[k][0]][0] + cv[fi[k][1]][0] + cv[fi[k][2]][0]) * 1365); /* o meio da face, ~Q12 */
                tt[k].n.vy = (int16_t)((cv[fi[k][0]][1] + cv[fi[k][1]][1] + cv[fi[k][2]][1]) * 1365);
                tt[k].n.vz = (int16_t)((cv[fi[k][0]][2] + cv[fi[k][1]][2] + cv[fi[k][2]][2]) * 1365);
                tt[k].n.pad = 0;
            }
            tri += RoomRender_DrawTris(v, tt, 4, &w, RoomRender_View(), s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf],
                                       &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
            continue;
        }
        tri += Character_DrawPeca((const CharModel *)g_PedacoModelo[i], p->peca, &w, RoomRender_View(), s_ot[s_active_buf], OT_LENGTH,
                                  s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
    }
    s_ped_tris = tri;
    return tri;
}

int Objeto_Quebrar(uint32_t entidade, int vidro) {
    const RoomDefinition *room = SceneManager_GetActiveRoom();
    int32_t c[3], raio;
    uint8_t rgb[3];
    if (!room || RoomState_Hidden(room->id, entidade) || !RoomRender_EntityBola(entidade, c, &raio, rgb)) return 0;
    RoomState_SetHidden(room->id, entidade, 1); /* sai do desenho e da colisão */
    return Pedacos_SoltarCacos(c[0], c[1], c[2], raio, rgb[0], rgb[1], rgb[2], vidro);
}

void Tela_Dividida(int ligar, const int32_t olho[3], const int32_t alvo[3]) {
    s_div = ligar && olho && alvo;
    if (!s_div) return;
    for (int e = 0; e < 3; e++) {
        s_div_olho[e] = olho[e];
        s_div_alvo[e] = alvo[e];
    }
}

static void GameplayRender(uint32_t vblanks, fix16_t pos_x, fix16_t pos_y, fix16_t pos_z, SVECTOR *rotation) {
    static int quadro_jogo;
    jogo_quadro(quadro_jogo++); /* CP5: o código do jogo, antes do desenho */
    /* 4. Limpeza da Ordering Table e Primitivas */
    ClearOTagR(s_ot[s_active_buf], OT_LENGTH);
    s_prim_offset[s_active_buf] = s_div ? OT_LENGTH * sizeof(uint32_t) : 0; /* F51: a OT da metade de baixo */

    /* 5. Renderização dos Elementos da Cena na GPU: sala (TMD do viewport), entidades e jogador */
    /* carregamento por distância: o jogador é o centro (salas com células carregam/soltam aos poucos) */
    RoomRender_SetFocus(Fix16ToUnits(pos_x), Fix16ToUnits(pos_y), Fix16ToUnits(pos_z));
    /* na tela de carregamento quem prepara a sala é a troca (PrepareRoomForTransition): ler aqui do CD junto com a
     * leitura da sala nova estragava as duas (22/10: o personagem falhava e o TMD chegava errado) */
    bool loading = SceneManager_GetTransitionState() == TRANSITION_STATE_STREAMING;
    if (!loading && SceneManager_GetActiveRoom() != RoomRender_ActiveRoom()) {
        SceneArena *arena = SceneManager_GetActiveArena();
        RoomRender_Activate(SceneManager_GetActiveRoom(), arena->base_ptr, (uint32_t)arena->capacity);
        SeamlessPrepare(SceneManager_GetActiveRoom()); /* item 59a: a sala do outro lado da porta sem tela de carregamento */
    }
    ROTA_MEDE_INI(3);
    if (!loading) RoomRender_Stream(1);
    if (!loading) { /* item 59b: o vizinho pela porta sem tela de carregamento mais perto, trocado em segundo plano */
        SVECTOR pu;
        PlayerUnits(pos_x, pos_y, pos_z, &pu);
        SeamlessUpdate(SceneManager_GetActiveRoom(), &pu);
    }
    ROTA_MEDE_FIM(3);
    if (!loading) RoomRender_TickPalette(vblanks); /* a paleta animada da sala (item 58, 1c) */
    if (!loading && SceneManager_GetActiveRoom() != s_combat_room) {
        if (s_combat_room) jogo_sair_sala((int)s_combat_room->id); /* CP5: a sala que ficou para trás */
        s_combat_room = SceneManager_GetActiveRoom();
        if (s_combat_room) jogo_entrar_sala((int)s_combat_room->id);
        SkyOot_EnterRoom(s_combat_room);
        Combat_EnterRoom(s_combat_room); /* inimigos da sala (nova, ou recriados) */
        Pedacos_LimparJogo();            /* F60: os pedaços ficam na sala em que caíram */
        Sprites_EntrarSala(s_combat_room ? (uint16_t)s_combat_room->id : 0xFFFF); /* os sprites postos na sala pelo editor */
    }
    uint16_t part_mark = Profiler_Mark();
    {
        /* lanterna na mão do jogador, para onde ele olha. DT-445 (03/11, a "mira invisível" do usuário): o facho vai atrás
         * do corpo com um pequeno atraso, como a mão girando a lanterna (~1/8 do caminho por vblank) */
        static int32_t s_luz_dir[2];
        MATRIX hand;
        RotMatrix(rotation, &hand);
        int32_t lx = hand.m[0][2], lz = hand.m[2][2];
        if (s_luz_dir[0] | s_luz_dir[1]) {
            int32_t k = (int32_t)(vblanks > 6u ? 6u : vblanks);
            lx = s_luz_dir[0] + (lx - s_luz_dir[0]) * k / 8;
            lz = s_luz_dir[1] + (lz - s_luz_dir[1]) * k / 8;
            int32_t len = (int32_t)Combat_Isqrt((uint32_t)(lx * lx + lz * lz));
            if (len > 0) {
                lx = lx * 4096 / len;
                lz = lz * 4096 / len;
            }
        }
        s_luz_dir[0] = lx;
        s_luz_dir[1] = lz;
        RoomRender_SetFlashShadows(g_GameFlow.flash_shadows); /* o jogo escolhe (game_flow.json, DT-445) */
        RoomRender_SetFlashFunnel(g_GameFlow.flash_funnel);
        RoomRender_SetFlashlight(s_flash_on && g_GameFlow.flash_enabled, Fix16ToUnits(pos_x),
                                 Fix16ToUnits(pos_y) + FLASH_HAND_Y, Fix16ToUnits(pos_z), lx, lz,
                                 g_GameFlow.flash_range, g_GameFlow.flash_cos_in, g_GameFlow.flash_cos_out,
                                 g_GameFlow.flash_r, g_GameFlow.flash_g, g_GameFlow.flash_b);
    }
    s_div_ot[s_active_buf] = s_div && !loading ? DivididaMetade2(rotation, pos_x, pos_y, pos_z) : NULL; /* F51 */
    s_room_drawn = RoomRender_Draw(s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf],
                                   &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
    if (FundoPre_IsActive()) {
        (void)FundoPre_Draw(s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf],
                            &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
    }
    Tentaculos_Desenhar();
    if (Decal_Count() > 0) {
        (void)Decal_Draw(RoomRender_View(), s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf],
                         &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
    }
    /* item 59a: a sala do outro lado da porta sem tela de carregamento, pela abertura; 59c: o fundo da abertura no lugar
     * dela quando ela ainda está sendo lida, está além da neblina ou o quadro anterior passou de 90% do orçamento */
    SeamlessDrawOpening(s_ot[s_active_buf], s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf],
                        (int16_t)s_draw_env[s_active_buf].clip.x, (int16_t)s_draw_env[s_active_buf].clip.y,
                        (int16_t)s_draw_env[s_active_buf].clip.w, (int16_t)s_draw_env[s_active_buf].clip.h);
    s_perf_room = Profiler_GetRasterScanlines(part_mark);
    part_mark = Profiler_Mark();
    RenderPlayerEntity(rotation, pos_x, pos_y, pos_z,
                       s_ot[s_active_buf], s_prim_pool[s_active_buf],
                       &s_prim_offset[s_active_buf]);
    if (g_GameFlow.flash_funnel) /* DT-445: o halo da lanterna (o jogo com o funil) */
        RoomRender_DrawFlashHalo(s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
    s_perf_player = Profiler_GetRasterScanlines(part_mark);
    part_mark = Profiler_Mark();
    s_enemies_drawn = Combat_DrawEnemies(s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf],
                                         &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
    s_enemies_drawn += Npc_Draw(s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
    s_enemies_drawn += PedacosQuadro(Fix16ToUnits(pos_x), Fix16ToUnits(pos_y), Fix16ToUnits(pos_z)); /* F60 */
    Sprites_Passo(vblanks);
    Sprites_Desenhar(RoomRender_View(), s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
    s_perf_enemies = Profiler_GetRasterScanlines(part_mark);
    part_mark = Profiler_Mark();
    /* no modo foto a barra e a dica somem (DT-191) */
    if (!Cutscene_Active() && !CameraFollow_Photo()) HUD_Draw(s_ot[s_active_buf], s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
    if (g_GameFlow.ammo_item && Weapon_Ready() && !Cutscene_Active() && !CameraFollow_Photo()) {
        /* EF61 (21/11): as balas no canto de cima, à direita, no estilo do "aperte START" (sem a fonte própria, não aparece) */
        int st = Text_UseStyle(TEXT_USE_START);
        if (st >= 0) {
            TextStyle so = g_TextStyles[st];
            so.effect = TEXT_FX_NONE;
            so.align = TEXT_ALIGN_RIGHT;
            char balas[20];
            snprintf(balas, sizeof balas, "%s %u", Lang_Text("BALAS"), (unsigned)Inventory_Count(g_GameFlow.ammo_item));
            const char *uma[1] = { balas };
            Text_DrawStyle(s_ot[s_active_buf], s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE, &so, uma, 1,
                           SX(304), SY(10), Text_NowMs());
        }
    }
    Interaction_Render(s_ot[s_active_buf], s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
    if (!Cutscene_Active() && !CameraFollow_Photo()) Interaction_RenderPrompt(s_ot[s_active_buf], s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE,
                                                     Input_ButtonName(ACT_INTERAGIR), s_prompt);
    if (HotReload_Poll(vblanks)) { Assets_VramCacheReset(); HotReload_Apply(); } /* ao vivo: o Studio mandou uma versão nova */
    {
        /* o clima (item 61a): o da sala ao entrar nela (o script troca na hora); as partículas pela vista da sala */
        static const RoomDefinition *s_weather_of;
        const RoomDefinition *wr = SceneManager_GetActiveRoom();
        if (wr != s_weather_of) {
            s_weather_of = wr;
            Weather_SetRoom(wr);
            Sea_SetRoom(wr); /* AQ: o mar da sala */
            Impact_Clear(); /* G6: as partículas da sala de antes somem */
            Decal_Clear();
            FundoPre_Reset();
            Fisica_CarregarDaSala(wr ? wr->id : 0u);
            s_fundo_atual = NULL;
            Caderno_Sala(wr); /* G9: a sala vai para o caderno */
        }
        Sea_Draw(RoomRender_View(), s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf],
                 PRIM_POOL_SIZE, vblanks); /* AQ: o mar (opaco), antes do clima */
        Weather_Draw(RoomRender_View(), s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf],
                     PRIM_POOL_SIZE, vblanks);
        Impact_Draw(RoomRender_View(), s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf],
                    PRIM_POOL_SIZE, vblanks);
    }
    RoomFog_Draw(s_ot[s_active_buf], s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], vblanks);
    Cutscene_Render(s_ot[s_active_buf], s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
    if (Enigma_Ativo()) Enigma_Desenhar(s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
    Script_Render(s_ot[s_active_buf], s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
    /* 30/10: a 1ª página do caderno é o mapa da sala (primitivas lisas, na frente do cenário) */
    if (Caderno_Aberto() && Caderno_Pagina() == 0u)
        Caderno_DesenharMapa(s_ot[s_active_buf], s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE,
                             SceneManager_GetActiveRoom(), Fix16ToUnits(pos_x), Fix16ToUnits(pos_z), rotation->vy);
    if (!Cutscene_Active() && !CameraFollow_Photo() && !InvUI_IsOpen() && !Loja_IsOpen() && !Batalha_Active() && !Motor2D_Active()) {
        HUD_DrawMinimap(SceneManager_GetActiveRoom(), Fix16ToUnits(pos_x), Fix16ToUnits(pos_z), rotation->vy, 0,
                        s_ot[s_active_buf], s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
        HUD_DrawRpgBar(s_ot[s_active_buf], s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
        Boss_RenderHud(s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
        Coop2P_RenderHud(s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
    }
    Proj_Render(RoomRender_View(), s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
    Fisica_Render(RoomRender_View(), s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
    if (Coop2P_Active()) Coop2P_RenderPlayer2(RoomRender_View(), s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
    if (InvUI_IsOpen()) InvUI_Render(s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
    if (Loja_IsOpen()) Loja_Render(s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
    if (Batalha_Active()) Batalha_Render(s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
    if (Motor2D_Active()) Motor2D_Render(s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
    if (s_debug_overlay) DebugOverlay_Bars(s_ot[s_active_buf], s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE, NULL, NULL);
    s_perf_hud = Profiler_GetRasterScanlines(part_mark);

    RenderDoorPrimitive(s_ot[s_active_buf], s_prim_pool[s_active_buf],
                        &s_prim_offset[s_active_buf]);
#if defined(PS1_DIARIO) || defined(PS1_SELFTEST_GAMEPLAY)
    /* F3: o arame das caixas e das portas e a VRAM inteira, pelo menu de depuração */
    if (s_dbg_arame)
        Dbg_Arame(SceneManager_GetActiveRoom(), RoomRender_View(), s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf],
                  &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
    if (s_dbg_vram)
        Dbg_Vram(s_ot[s_active_buf], s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE, 0,
                 (int16_t)((SCREEN_H - 160) / 2), 80);
#endif
    /* o cabo da travessia: do peito do jogador (1 m acima dos pés) até o ponto de chegada, se é nesta sala */
    if (s_trav.on && !s_trav.room) {
        Impact_DrawCabo(RoomRender_View(), Fix16ToUnits(pos_x), Fix16ToUnits(pos_y) - 1024, Fix16ToUnits(pos_z), s_trav.x1, s_trav.y1 - 1024, s_trav.z1,
                        s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
    }

    /* o clarão do relâmpago (item 58, 1c), por cima da cena e por baixo do escurecer */
    if (ScreenFx_Tick(vblanks))
        ScreenFx_Draw(s_ot[s_active_buf], s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE, 0, 0,
                      (int16_t)SCREEN_W, (int16_t)SCREEN_H);
    /* G5: a granulação de filme do roteiro (fora das cenas a força fica a mesma; 0 = nada) */
    if (Combat_Hidden() && s_game_state == GAME_STATE_PLAYING) /* G8: a vista pelas frestas do armário */
        ScreenFx_SlitsDraw(s_ot[s_active_buf], s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE, (int16_t)SCREEN_W,
                           (int16_t)SCREEN_H);
    ScreenFx_CutDraw(s_ot[s_active_buf], s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE, (int16_t)SCREEN_W,
                     (int16_t)SCREEN_H, vblanks); /* G2: o escurecer da troca de câmera */
    ScreenFx_GrainDraw(s_ot[s_active_buf], s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE, (int16_t)SCREEN_W,
                       (int16_t)SCREEN_H);
    /* o rastro e a distorção (item 58, 2a/2b): a tela anterior é a que está à mostra enquanto esta é desenhada */
#if SCREEN_INTERLACED
    int16_t fx_prev = -1;
#else
    int16_t fx_prev = (int16_t)s_disp_env[s_active_buf].disp.y;
#endif
    ScreenFx_FrameFx(s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE,
                     (int16_t)s_draw_env[s_active_buf].clip.y, fx_prev, (int16_t)s_draw_env[s_active_buf].clip.w,
                     (int16_t)s_draw_env[s_active_buf].clip.h, vblanks);

    /* 6. Renderização da Camada de Transição/Fade na Raiz da OT (FR7: o POLY_F4 e o DR_TPAGE só com lugar no pool) */
    if (s_prim_offset[s_active_buf] + sizeof(POLY_F4) + sizeof(DR_TPAGE) <= PRIM_POOL_SIZE)
        SceneManager_RenderTransition(s_ot[s_active_buf],
                                      s_prim_pool[s_active_buf],
                                      &s_prim_offset[s_active_buf]);
    /* tela de carregamento: a tela já escureceu e o CD está lendo a sala nova */
    if (SceneManager_GetTransitionState() == TRANSITION_STATE_STREAMING) LoadingScreen_Print(SceneManager_LoadingFrames());
}

/* Espera a GPU e o VSync, troca o buffer, pinta o fundo e manda a OT. Devolve o custo (linhas) da CPU e da GPU. */
/* P16 (13/11/2026): o pico do pool de primitivas (os bytes do quadro mais cheio e a sala dele), para medir o tamanho
 * de que o jogo precisa de verdade antes de mexer no PRIM_POOL_SIZE (a linha POOL do PrintPerf). */
static uint32_t s_pool_pico, s_pool_pico_sala;

/* DT-491 (29/11, regra 16, vinda do Hollow): com o alvo de 30 (framesPerSecond no game_flow.json), a troca de tela
 * espera no mínimo 2 vblanks desde a anterior; com 60 nada muda. Nos autotestes do gate fica 1 (contam voltas a 60 Hz). */
#ifdef PS1_SELFTEST_GAMEPLAY
#define QUADRO_MIN_VBLANKS 1u
#else
#define QUADRO_MIN_VBLANKS (g_GameFlow.fps_target == 30 ? 2u : 1u)
#endif
static uint32_t s_ultima_troca;

#ifdef PS1_TELEMETRIA
/* ES5 (29/11/2026): as linhas PRDS pelo TTY, no jogo (o tools/prds/telemetria.py e a Cena do Studio leem) */
static void TelemTty(const char *l) { printf("%s\n", l); }

static void TelemetriaQuadro(uint32_t quadro, uint32_t vblanks, fix16_t px, fix16_t py, fix16_t pz, int16_t giro) {
    static int ligada;
    if (s_game_state != GAME_STATE_PLAYING || SceneManager_GetTransitionState() != TRANSITION_STATE_IDLE) return;
    if (!ligada) {
        Telem_Iniciar(TelemTty);
        ligada = 1;
    }
    const RoomDefinition *sala = SceneManager_GetActiveRoom();
    const PADTYPE *pad = Pad();
    int32_t ux = Fix16ToUnits(px), uy = Fix16ToUnits(py), uz = Fix16ToUnits(pz), chao = 0;
    TelemQuadro t;
    memset(&t, 0, sizeof t);
    t.quadro = (int32_t)quadro;
    t.ms10 = (int32_t)vblanks * 167; /* 1 vblank do NTSC = 16,7 ms */
    t.lento_ms10 = (g_GameFlow.fps_target == 30 ? 334 : 167) + 33; /* o orçamento do quadro e ~3 ms de folga */
    t.sala = sala ? sala->name : NULL;
    t.x = ux * 1000 / 1024; /* 1024 unidades = 1 m; o Y do PS1 desce: o registro sobe */
    t.y = -uy * 1000 / 1024;
    t.z = uz * 1000 / 1024;
    t.cam = (int32_t)giro * 360 / 4096; /* o rumo do jogador, em graus */
    t.tem_chao = sala && Collision_GroundY(sala, ux, uz, uy, &chao) ? 1 : 0;
    t.chao_y = -chao * 1000 / 1024;
    t.no_chao = t.tem_chao && (uy - chao < 20 && chao - uy < 20);
    t.quer_andar = pad && (~pad->btn & (PAD_UP | PAD_DOWN | PAD_LEFT | PAD_RIGHT)) != 0;
    Telem_Quadro(&t);
}
#endif

static void PresentFrame(uint16_t perf_mark, uint16_t *out_cpu, uint16_t *out_gpu) {
    if (s_prim_offset[s_active_buf] > s_pool_pico) {
        s_pool_pico = s_prim_offset[s_active_buf];
        s_pool_pico_sala = RoomRender_ActiveRoom() ? RoomRender_ActiveRoom()->id : 0u;
    }
    uint16_t perf_cpu = Profiler_GetRasterScanlines(perf_mark);
    DrawSync(0);
    uint16_t perf_gpu = (uint16_t)(Profiler_GetRasterScanlines(perf_mark) - perf_cpu);
    VSync(0);
    while ((uint32_t)VSync(-1) - s_ultima_troca < QUADRO_MIN_VBLANKS) VSync(0);
    s_ultima_troca = (uint32_t)VSync(-1);
    DebugOverlay_Toggle();
    DebugOverlay_Tick(perf_cpu, perf_gpu);

    PutDispEnv(&s_disp_env[s_active_buf]);
    /* fundo estático na cor da atmosfera (a "neblina infinita": não gira com a câmera) */
    {
        uint8_t br, bg, bb;
        CorDoFundo(s_game_state, &br, &bg, &bb); /* P21: a cor da atmosfera (= o FarColor da GTE), o NEBLINACOR confere */
        setRGB0(&s_draw_env[s_active_buf], br, bg, bb);
        Atmosphere_ApplyDitherFlag(&s_draw_env[s_active_buf].dtd);
    }
    Screen_PutDrawEnv(&s_draw_env[s_active_buf]);
    if (s_game_state == GAME_STATE_SOUNDTEST) SoundTest_DrawCover(&s_draw_env[s_active_buf]);
    if (s_game_state == GAME_STATE_PRESS_START || s_game_state == GAME_STATE_TITLE_MENU) MenuBg_Draw(&s_draw_env[s_active_buf]);
    else s_menu_bg_lido = false;

#ifdef PS1_DIARIO
    if (s_dbg_open && s_game_state == GAME_STATE_PLAYING) Dbg_Render(s_dbg_px, s_dbg_pz); /* G3 */
#endif
    if (s_pausa && s_game_state == GAME_STATE_PLAYING) {
        /* EF1 (21/11): o menu de pausa, no meio da tela */
        static const char *const itens[3] = { "CONTINUAR", "OPCOES", "VOLTAR AO TITULO" };
        FntPrint(-1, "\n\n\n\n\n\n\n               %s\n\n", Text_Ascii(Lang_Text("PAUSA")));
        for (int32_t i = 0; i < 3; i++)
            FntPrint(-1, "            %s %s\n", i == s_pausa_sel ? ">" : " ", Text_Ascii(Lang_Text(itens[i])));
    }
    /* G9: o caderno abre pelo SELECT em todo disco (30/10: o desenho estava só no disco de teste: o jogo pausava sem ele) */
    if (Caderno_Aberto() && s_game_state == GAME_STATE_PLAYING) Caderno_Desenhar();
    if (Enigma_Ativo() && s_game_state == GAME_STATE_PLAYING) Enigma_DesenharTexto();
    if (s_game_state == GAME_STATE_PLAYING) PadSolto_Desenha(); /* 30/10: o aviso do controle desconectado */
    DebugOverlay_Print(s_prim_offset[s_active_buf]);
#ifdef PS1_CAPTURA_QUADRO
    /* H7: o quadro N da partida sai inteiro no TTY antes de ir para a GPU (tools/ps1debug/quadro.py) */
    {
        static uint32_t s_cap_quadros;
        if (s_game_state == GAME_STATE_PLAYING && ++s_cap_quadros == (uint32_t)(PS1_CAPTURA_QUADRO))
            Captura_Despejar(s_ot[s_active_buf] + (OT_LENGTH - 1), s_cap_quadros);
    }
#endif
    if (s_div_ot[s_active_buf]) {
        /* F51: a de baixo (já cortada) primeiro; a de cima corta no começo da OT de sempre e o HUD (o slot 0) volta à tela
         * inteira */
        SetGeomOffset(SCREEN_W / 2, SCREEN_H / 2);
        DivididaArea(s_ot[s_active_buf] + (OT_LENGTH - 1), 1);
        DivididaArea(s_ot[s_active_buf], 0);
        DrawOTag(s_div_ot[s_active_buf] + (OT_LENGTH - 1));
        s_div_ot[s_active_buf] = NULL;
        s_div_quadros++;
    } else {
        if (FxVram_GetLetterbox() != FX_LETTERBOX_OFF) {
            (void)FxVram_EmitLetterbox(s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf],
                                       &s_prim_offset[s_active_buf], PRIM_POOL_SIZE,
                                       s_draw_env[s_active_buf].clip.x, s_draw_env[s_active_buf].clip.y);
        }
        DrawOTag(s_ot[s_active_buf] + (OT_LENGTH - 1));
    }
    FntFlush(-1); /* texto da BIOS por cima das primitivas do quadro */
    s_active_buf ^= 1;
    *out_cpu = perf_cpu;
    *out_gpu = perf_gpu;
}

#ifdef PS1_SELFTEST_GAMEPLAY

/* Autotestes do desenho no quadro 240 (sala, LOD, scripts, texturas, personagem, inimigos). */
/* CHARDRAW: o jogador na tela com o clipe "andar" (o INPUTPLAY fixa o clipe quando acaba) */
static bool s_chardraw_pendente; /* (DT-404) esperando a cena e o INPUTPLAY acabarem */

#endif

#ifdef PS1_SELFTEST_GAMEPLAY
#endif

#if defined(PS1_SELFTEST_GAMEPLAY) && SCREEN_WIDTH_COUNT > 1
#endif

#ifdef PS1_SELFTEST_GAMEPLAY


#ifdef PS1_SELFTEST_GAMEPLAY
#endif

#endif

/* Depois de mostrar o quadro: foto da tela nos quadros marcados e os autotestes dos builds de teste. */
static void FrameChecks(uint32_t frame, fix16_t *pos_x, fix16_t *pos_y, fix16_t *pos_z) {
    (void)pos_x; /* só os builds de teste mexem no jogador aqui */
    (void)pos_y;
    (void)pos_z;
#ifdef PS1_SELFTEST_CRASH
    /* C3: o erro de propósito (o gate "erro"): ler uma palavra num endereço ímpar (ENDERECO RUIM, causa 4) */
    if (frame == 300u) {
        printf("PS1ENGINE:CRASHTEST provocando o erro\n");
        /* o lw de verdade (com o endereço constante e ímpar, o compilador usaria lwl/lwr, que não dão erro) */
        uint32_t ruim = 0x80000001u, lido;
        __asm__ volatile("lw %0, 0(%1)\n\tnop" : "=r"(lido) : "r"(ruim) : "memory");
        printf("%u\n", (unsigned)lido);
    }
#endif
#ifdef PS1_SELFTEST_GAMEPLAY
    OverlaySelfTestStep(&s_draw_env[s_active_buf ^ 1]);
#endif

    if (frame == 120u) {
        Ps1_ProbeFramebuffer(&s_draw_env[s_active_buf ^ 1], frame);
    }
#ifdef PS1_SELFTEST_GAMEPLAY
    HudShotDump(&s_draw_env[s_active_buf ^ 1], frame);
    if (s_fb_dump_frame == frame && s_fb_dump_name) {
        printf("PS1ENGINE:FLOWSHOT tela=%s quadro=%u\n", s_fb_dump_name, (unsigned)(frame));
        if (frame != 120u && frame != 240u) Ps1_ProbeFramebuffer(&s_draw_env[s_active_buf ^ 1], frame);
    }
    /* esteira: sem ninguém apertando START, escolhe "Novo jogo" como o menu faria e confere a sala na tela */
    if (frame == 150u && s_game_state == GAME_STATE_TITLE_MENU) {
        Ps1_MenuSelfTest(pos_x, pos_y, pos_z);
        ProcessTitleMenuAction(TITLE_MENU_ACTION_NEW_GAME, pos_x, pos_y, pos_z);
        Ps1_StartRoomSelfTest();
        PS1_TRACE("SELFTEST novo jogo"); /* o INPUTPLAY roda logo depois e fixa o clipe "andar" para a imagem */
    }
    if (frame == 240u) {
        Ps1_DrawSelfTests(frame);
    }
    if (frame == 246u) Ps1_TensionSelfTest();
    if (frame == 247u) Ps1_RemapSelfTest();
    if (frame == 248u) Ps1_ResetSelfTest();
    if (frame == 248u) Ps1_LangSelfTest();
    if (frame == 249u) {
        Ps1_DebugMenuSelfTest();
        Ps1_DebugVisSelfTest(); /* F3 */
    }
    if (frame == 250u) Ps1_GrainSelfTest();
    if (frame == 251u) Ps1_VibraSelfTest();
    if (frame == 252u) Music_TenseSelfTest(); /* G1 */
    if (frame == 253u) Ps1_CamCutSelfTest();
    if (frame == 254u) Ps1_CutTextSelfTest();
    if (frame == 240u || frame == 300u) Ps1_TempoSelfTest(frame); /* EF57 */
    if (frame == 255u) Ps1_ImpactSelfTest();
    if (frame == 256u) Ps1_CadernoSelfTest();
    if (frame == 256u) Ps1_PerfBarSelfTest(); /* 30/10 */
    if (frame == 257u) Ps1_HideSelfTest();
    if (frame == 258u) {
        Ps1_AimSelfTest();
        Ps1_ZoneSelfTest();
        Ps1_SyncSelfTest();
        Ps1_VozSelfTest();
        Ps1_NpcSelfTest();
        Ps1_NpcSegueSelfTest();
        Ps1_NpcSolidSelfTest();
        Ps1_AiSenseSelfTest();
    }
    if (s_jump_pendente && !Cutscene_Active() && s_game_state == GAME_STATE_PLAYING) {
        s_jump_pendente = false;
        Ps1_JumpAnimSelfTest();
    }
    Ps1_MembroCheck(); /* F60: o quadro depois do CHARDRAW, com a peça solta */
    Ps1_FantasmaCheck(); /* F62: o boneco do fantasma 2 quadros depois do CHARDRAW */
    if (s_chardraw_pendente && !Cutscene_Active() && s_play_phase == 3 && s_game_state == GAME_STATE_PLAYING) {
        s_chardraw_pendente = false;
        Ps1_CharDrawSelfTest();
    }
    /* as duas fotos da textura perto da câmera: desligada e "alta" (8 px), para comparar a imagem */
    if (frame == 268u && s_game_state == GAME_STATE_PLAYING) {
        RoomRender_SetTextureCorrection(0);
        FlowShot(272u, "textura_sem");
    } else if (frame == 276u && s_game_state == GAME_STATE_PLAYING) {
        RoomRender_SetTextureCorrection(8);
        FlowShot(282u, "textura_com");
    } else if (frame == 284u) {
        RoomRender_SetTextureCorrection(g_GameFlow.tex_error_px);
    }
#if SCREEN_WIDTH_COUNT > 1
    Ps1_ResolutionSelfTest(frame);
#endif
#endif
}

/* A cada 60 quadros: FRAME, PERF e PERFPARTS no TTY (a regra de peso do Studio usa estes números). */
static void PrintPerf(uint32_t frame_counter, uint16_t perf_cpu, uint16_t perf_gpu) {
    printf("PS1ENGINE:FRAME %u\n", (unsigned)frame_counter);
    printf("PS1ENGINE:STACK quadro=%u usada=%u livre=%u bytes\n", (unsigned)frame_counter, (unsigned)Stack_UsedBytes(),
           (unsigned)Stack_FreeBytes());
    printf("PS1ENGINE:PERF quadro=%u cpu=%u linhas gpu=%u linhas (de %u) sala=%u tri desenhados=%u de %u\n",
           (unsigned)frame_counter, (unsigned)perf_cpu, (unsigned)perf_gpu, (unsigned)PROFILER_LINES_PER_FRAME_NTSC,
           RoomRender_ActiveRoom() ? (unsigned)RoomRender_ActiveRoom()->id : 0u, (unsigned)s_room_drawn,
           (unsigned)RoomRender_LoadedTriangles());
    /* P16: o pool de primitivas (o pico desde o boot, de 1 dos 2 buffers) */
    printf("PS1ENGINE:POOL quadro=%u pico=%u de %u bytes (sala %u)\n", (unsigned)frame_counter, (unsigned)s_pool_pico,
           (unsigned)PRIM_POOL_SIZE, (unsigned)s_pool_pico_sala);
    if (s_game_state == GAME_STATE_PLAYING) {
        /* custo de cada parte (linhas de 263): a regra de peso do Studio usa estes números */
        printf("PS1ENGINE:PERFPARTS quadro=%u sala=%u linhas/%u tri jogador=%u linhas/%u tri inimigos=%u linhas/%u tri barra=%u linhas estilo=%s fora da camera: pedacos=%u entidades=%u inimigos=%u dormindo=%u\n",
               (unsigned)frame_counter, (unsigned)s_perf_room, (unsigned)s_room_drawn, (unsigned)s_perf_player,
               (unsigned)s_player_drawn, (unsigned)s_perf_enemies, (unsigned)s_enemies_drawn, (unsigned)s_perf_hud,
               HUD_StyleName(HUD_GetStyle()), (unsigned)RoomRender_CulledChunks(), (unsigned)RoomRender_CulledEntities(),
               (unsigned)Combat_CulledEnemies(), (unsigned)Combat_SleepingEnemies());
    }
}

/* resumo do estado do jogo no quadro frame da fita: o que precisa sair igual na repetição e na demonstração */
static uint32_t StateHash(uint32_t frame, fix16_t x, fix16_t y, fix16_t z, const SVECTOR *rot) {
    const RoomDefinition *r = SceneManager_GetActiveRoom();
    uint32_t v[9] = { frame, r ? r->id : 0u, (uint32_t)x, (uint32_t)y, (uint32_t)z, (uint32_t)(uint16_t)rot->vy,
                      (uint32_t)Combat_PlayerHealth(), (uint32_t)s_game_state, Interaction_Items() };
    return Tape_Hash(v, 9);
}

#if defined(PS1_RECORD) || defined(PS1_REPLAY)
static uint32_t TapeStateHash(fix16_t x, fix16_t y, fix16_t z, const SVECTOR *rot) { return StateHash(Tape_Frame(), x, y, z, rot); }
#endif

#if !defined(PS1_RECORD) && !defined(PS1_REPLAY)
/*
 * O modo demonstração (item 58, 4b): com a tela de início parada os segundos do roteiro (demo_seconds) e o DEMO.BIN no
 * disco, o jogo volta ao estado do começo do laço (a tela de início, o jogador no lugar do boot) e toca a fita: o controle
 * e os VSyncs de cada quadro vêm dela. Um botão do controle de verdade ou o fim da fita voltam à tela de início, como a
 * saída do fim de jogo. No build de teste (PS1_DEMO_SELFTEST) começa no 1º quadro e confere o resumo do estado no quadro
 * final (DEMOTEST), como o REPLAYTEST.
 */
static uint32_t s_demo_frames;   /* quadros do DEMO.BIN (0 = sem demonstração) */
static bool s_demo_on;
static uint32_t s_demo_idle;     /* vblanks parado na tela de início */
static const PADTYPE *s_demo_pad;

static void DemoInit(void) {
    s_demo_frames = Demo_Load(); /* 0 = sem DEMO.BIN no disco */
    if (s_demo_frames) printf("PS1ENGINE:DEMO no disco quadros=%u\n", (unsigned)s_demo_frames);
}

static void DemoEnd(void) {
    s_demo_on = false;
    s_demo_idle = 0;
    s_game_state = GAME_STATE_PRESS_START;
    s_flow_frames = 0;
    s_menu_pad_cooldown = 20;
    PlayerCharacter_Init(); /* vida cheia e pose de pé, como na volta do fim de jogo */
}

static void DemoLoopTop(uint32_t *vblanks, fix16_t *x, fix16_t *y, fix16_t *z, SVECTOR *rot) {
    if (s_demo_frames == 0u) return;
    if (!s_demo_on) {
        bool start = false;
#ifdef PS1_DEMO_SELFTEST
        static bool tested;
        start = !tested;
        tested = true;
#else
        if (s_game_state == GAME_STATE_PRESS_START && g_GameFlow.demo_seconds) {
            s_demo_idle += *vblanks;
            start = s_demo_idle >= (uint32_t)g_GameFlow.demo_seconds * VideoHz();
        } else {
            s_demo_idle = 0;
        }
#endif
        if (!start) return;
        /* o estado do começo do laço (o que a gravação viu no quadro 0) */
        s_game_state = GAME_STATE_PRESS_START;
        s_flow_frames = 0;
        s_menu_selection = 0;
        s_menu_pad_cooldown = 0;
        *x = 0;
        *y = 0;
        *z = TO_FIX16(8);
        rot->vx = rot->vy = rot->vz = 0;
        Demo_Begin();
        s_demo_on = true;
        printf("PS1ENGINE:DEMO comecou quadros=%u\n", (unsigned)s_demo_frames);
    }
    const PADTYPE *real = (const PADTYPE *)s_pad_buff[0];
#ifndef PS1_SELFTEST_GAMEPLAY
    if (real->stat == 0 && real->btn != 0xFFFF && Demo_Frame() > 30u) { /* um botão de verdade: volta ao início */
        DemoEnd();
        return;
    }
#else
    (void)real;
#endif
    if (Demo_Frame() == Demo_EndFrame()) {
        uint32_t h = StateHash(Demo_Frame(), *x, *y, *z, rot);
#ifdef PS1_DEMO_SELFTEST
        if (h == Demo_EndHash())
            printf("PS1ENGINE:DEMOTEST OK %u quadros da demonstracao, estado igual ao gravado (%08X)\n", (unsigned)Demo_Frame(), (unsigned)h);
        else
            printf("PS1ENGINE:DEMOTEST FAIL quadro %u: estado %08X, gravado %08X\n", (unsigned)Demo_Frame(), (unsigned)h, (unsigned)Demo_EndHash());
#else
        (void)h;
#endif
    }
    s_demo_pad = Demo_Pad(vblanks);
    if (!s_demo_pad) DemoEnd();
}
#endif

#if defined(PS1_REPLAY)
static const PADTYPE *s_replay_pad;
#endif

/*
 * Topo do laço nos builds de fita. Gravação: para quando o Studio escreve "parar" em FITA.TXT (pasta do PC), quando a
 * fita enche ou, na esteira, no quadro 600; grava FITA.BIN com o resumo do estado. Repetição: no quadro final confere
 * o resumo (REPLAYTEST); pega o controle e os VSyncs gravados deste quadro.
 */
#if defined(PS1_RECORD) || defined(PS1_REPLAY)
static void TapeLoopTop(uint32_t *vblanks, fix16_t x, fix16_t y, fix16_t z, const SVECTOR *rot) {
#if defined(PS1_RECORD)
    (void)vblanks; /* a gravação guarda os VSyncs no Tape_Pad */
    static bool stopped;
    uint32_t f = Tape_Frame();
    bool stop = false; /* P2: a fita 2 não tem limite de quadros (vai aos pedaços para o PC) */
#ifdef PS1_SELFTEST_GAMEPLAY
#ifndef TAPE_TESTE_QUADROS
#define TAPE_TESTE_QUADROS 600u /* a esteira grava até aqui (o gate "partida" grava mais, para provar os pedaços) */
#endif
    if (f >= TAPE_TESTE_QUADROS) stop = true;
#endif
    if (!stop && f > 0u && (f % 30u) == 0u) {
        char cmd[8];
        int n = HotReload_ReadFile("FITA.TXT", cmd, (int)sizeof(cmd));
        stop = n >= 5 && memcmp(cmd, "parar", 5) == 0;
    }
    if (stop && !stopped) {
        stopped = true;
        uint32_t h = TapeStateHash(x, y, z, rot);
        int w = Tape_Stop(h);
        printf("PS1ENGINE:TAPE gravada quadros=%u resumo=%08X bytes=%d\n", (unsigned)f, (unsigned)h, w);
    }
#else
    if (Tape_Frames() > 0u && Tape_Frame() == Tape_EndFrame()) {
        uint32_t h = TapeStateHash(x, y, z, rot);
        if (h == Tape_EndHash()) {
            printf("PS1ENGINE:REPLAYTEST OK %u quadros repetidos, estado igual ao gravado (%08X)\n", (unsigned)Tape_EndFrame(), (unsigned)h);
        } else {
            printf("PS1ENGINE:REPLAYTEST FAIL quadro %u: estado %08X, gravado %08X\n", (unsigned)Tape_EndFrame(), (unsigned)h, (unsigned)Tape_EndHash());
        }
    }
    s_replay_pad = Tape_Pad(NULL, vblanks);
#endif
}
#endif

int main(void) {
    Ps1_InitSystem();

    PS1_TRACE("BOOT_OK");
    printf("PS1ENGINE:VERSAO %s\n", JOGO_VERSAO);
    ScreenFx_Grain(g_GameFlow.granulacao); /* G5: a granulação de filme do roteiro */
    /* C3: a tela de erro (o desvio no vetor de exceção; interrupções e chamadas ao sistema seguem para a BIOS) */
    printf("PS1ENGINE:CRASH %s\n", Crash_Install() ? "tela de erro instalada" : "SKIP o vetor da BIOS nao tem o salto esperado");
    uint32_t frame_counter = 0;

    SVECTOR rotation = { 0, 0, 0, 0 };
    fix16_t pos_x = 0;
    fix16_t pos_y = 0;
    fix16_t pos_z = TO_FIX16(8);
    uint32_t last_vblank = (uint32_t)VSync(-1);
    jogo_iniciar(); /* CP5: o código do jogo, uma vez, com a engine de pé */

    while (1) {
        /* quadros de vídeo desde o último laço (a animação e o andar usam o tempo, não o número de laços) */
        uint32_t now_vblank = (uint32_t)VSync(-1);
        uint32_t vblanks = now_vblank - last_vblank;
        last_vblank = now_vblank;
        if (vblanks == 0) vblanks = 1;
#ifdef PS1_SELFTEST_GAMEPLAY
        /* 11/11/2026: as fotos fixas do roteiro (quadros 272 e 282, a comparação H3 do gate) saem iguais em toda rodada: do
         * quadro 241 ao 290 o jogo anda em passo fixo (2 vblanks a 30 fps, 1 a 60), não no tempo real, que varia com a
         * leitura do CD antes (no Hollow, a chuva, o eletrocardiograma e o facho mudavam 3% da tela de uma rodada a outra) */
        if (frame_counter + 1u > 240u && frame_counter + 1u <= 290u) vblanks = g_GameFlow.fps_target == 30 ? 2u : 1u;
#endif
        /* custo do quadro em linhas de varredura (Timer 1): lógica+montagem da OT, depois espera da GPU */
        uint16_t perf_mark = Profiler_Mark();
#if defined(PS1_RECORD) || defined(PS1_REPLAY)
        TapeLoopTop(&vblanks, pos_x, pos_y, pos_z, &rotation);
#else
        DemoLoopTop(&vblanks, &pos_x, &pos_y, &pos_z, &rotation);
#endif
#ifdef PS1_SELFTEST_GAMEPLAY
        InputPlayStep(frame_counter + 1u, &pos_x, &pos_y, &pos_z, &rotation, vblanks);
        HudShotStep(frame_counter + 1u);
        FlowTestStep(frame_counter + 1u, &pos_x, &pos_y, &pos_z);
        {
            /* DT-445 (03/11): a foto do funil da lanterna: o jogador de costas para a câmera, a luz para onde ela olha */
            static int16_t vy_antes;
            if (frame_counter + 1u == 286u && s_game_state == GAME_STATE_PLAYING) {
                const MATRIX *v = RoomRender_View();
                vy_antes = rotation.vy;
                rotation.vy = (int16_t)((Combat_Atan2Deg(v->m[2][0], v->m[2][2]) * 4096 / 360) & 4095);
                FlowShot(294u, "lanterna");
            } else if (frame_counter + 1u == 300u && s_game_state == GAME_STATE_PLAYING) {
                rotation.vy = vy_antes;
            }
        }
#endif
#ifdef PS1_SELFTEST_ROTA
        RotaStep(&pos_x, &pos_y, &pos_z, &rotation, vblanks); /* M4: o piloto da rota */
#endif
        {
            const PADTYPE *eff = (const PADTYPE *)s_pad_buff[0];
#ifdef PS1_SELFTEST_GAMEPLAY
            eff = s_fake_pad ? s_fake_pad : &s_idle_pad; /* esteira: o controle simulado */
#endif
#ifdef PS1_SELFTEST_ROTA
            eff = &s_rota_pad; /* M4: o piloto da rota */
#endif
#if defined(PS1_RECORD)
            eff = Tape_Pad(eff, &vblanks); /* grava o controle e os VSyncs deste quadro */
#elif defined(PS1_REPLAY)
            eff = s_replay_pad;            /* o da fita (pego no topo do laço, com os VSyncs) */
#else
            if (s_demo_on && s_demo_pad) eff = s_demo_pad; /* a demonstração (item 58, 4b) */
#endif
            s_frame_pad = eff;
        }
        ReadInput();
        {
            static int estado_antes = -1; /* DB7: a troca de tela (título, menu, jogo, opções...) */
            if ((int)s_game_state != estado_antes) Crash_Registrar("ESTADO", (int)s_game_state);
            estado_antes = (int)s_game_state;
        }
        MusicForState();
        Music_Tick(); /* repete o XA no fim e retoma a música depois das leituras do CD */
        SPU_ComecarAdiados(); /* P33: o KEY_ON das vozes roubadas no quadro anterior (sem estalo) */
        if (!ScreenStateFrame(vblanks, &pos_x, &pos_y, &pos_z)) {
            uint32_t vb_jogo = vblanks;
            if (s_hitstop) { /* EF41: o tempo do jogo parado no golpe (o desenho segue) */
                s_hitstop = s_hitstop > vblanks ? s_hitstop - vblanks : 0u;
                vb_jogo = 0;
            } else if (s_dbg_lento) { /* ED4b: a câmera lenta: o tempo do jogo anda 1/4 ou 1/8 (o resto fica para os quadros seguintes) */
                s_dbg_lento_soma += vblanks;
                vb_jogo = s_dbg_lento_soma / s_dbg_lento;
                s_dbg_lento_soma %= s_dbg_lento;
            }
            GameplayUpdate(vb_jogo, &pos_x, &pos_y, &pos_z, &rotation);
            GameplayRender(vblanks, pos_x, pos_y, pos_z, &rotation);
        } else if (s_trauma) {
            s_trauma = 0; /* fora do jogo (menu, título) nada treme */
            RoomRender_SetShake(0, 0, 0);
        }
        /* brilho (Opções): por cima de tudo, em todas as telas; no 0 não desenha nada */
        s_prim_offset[s_active_buf] += Options_BuildBrightness(g_Options.brightness, s_ot[s_active_buf],
                                                               s_prim_pool[s_active_buf] + s_prim_offset[s_active_buf],
                                                               PRIM_POOL_SIZE - s_prim_offset[s_active_buf], SCREEN_W, SCREEN_H);

        /* 7. Sincronização de Vídeo e Alternância do Double Buffer */
        uint16_t perf_cpu, perf_gpu;
        PresentFrame(perf_mark, &perf_cpu, &perf_gpu);
        s_last_frame_lines = perf_cpu; /* item 59c: o quadro caro troca a sala de lá pelo fundo da abertura */
        FrameChecks(frame_counter + 1u, &pos_x, &pos_y, &pos_z);
#ifdef PS1_TELEMETRIA
        TelemetriaQuadro(frame_counter, vblanks, pos_x, pos_y, pos_z, rotation.vy);
#endif
#if defined(PS1_REPLAY)
        /* o custo de cada quadro, para o gráfico (tools/verify/vblank_chart.py) */
        /* P2: + a sala (a partida completa mede o pior quadro de cada uma) */
        printf("PS1ENGINE:VBL %u %u %u %u %u %u %u %u %u\n", (unsigned)Tape_Frame(), (unsigned)vblanks, (unsigned)perf_cpu,
               (unsigned)perf_gpu, (unsigned)s_perf_room, (unsigned)s_perf_player, (unsigned)s_perf_enemies, (unsigned)s_perf_hud,
               (unsigned)(SceneManager_GetActiveRoom() ? SceneManager_GetActiveRoom()->id : 0u));
#endif
        if ((++frame_counter % 60u) == 0u) PrintPerf(frame_counter, perf_cpu, perf_gpu);
#ifdef PS1_DIARIO
        if (s_game_state == GAME_STATE_PLAYING && SceneManager_GetTransitionState() == TRANSITION_STATE_IDLE) {
            const RoomDefinition *dr = SceneManager_GetActiveRoom();
            const int16_t *mn = dr && dr->aabb_count ? &dr->aabbs[0].min.vx : NULL;
            const int16_t *mx = dr && dr->aabb_count ? &dr->aabbs[0].max.vx : NULL;
            Diario_Quadro(frame_counter, perf_cpu, seam_budget(), dr ? dr->id : 0u, Fix16ToUnits(pos_x), Fix16ToUnits(pos_y),
                          Fix16ToUnits(pos_z), mn, mx, Combat_PlayerDead(), Stack_FreeBytes());
        }
#endif
    }

    return 0;
}

/* P08 (21/11/2026): os autotestes e as funções que só eles usam, no mesmo arquivo compilado (veem os static daqui) */
#define MAIN_C_INCLUI_AUTOTESTES
#include "bios_boot.c"
#include "main_autotestes.c"
#include "ganchos_jogo.c" /* CP5: os ganchos fracos aqui, e não no Makefile (os projetos de Makefile antigo seguem ligando) */
