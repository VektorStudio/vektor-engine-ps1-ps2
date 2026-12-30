/**
 * ==============================================================================
 * PS1 ENGINE - VIDA, DANO, ZONAS DE PERIGO E INIMIGOS (DT-75)
 * ==============================================================================
 * Vida do jogador (cheia = perfil do personagem do jogador, 100 por padrão), dano com reação ("ser atingido") e
 * morte ("morrer"), zonas de perigo das salas (dano por segundo), inimigos das salas (personagens de
 * characters_data.c com perfil de inimigo: perseguem, atacam, sofrem tiro e morrem) e o veneno.
 *
 * Unidades do mundo: 1 m = 1024; pés do personagem em Y = 0, para cima é -Y. Direções no plano XZ em Q12.
 * O tempo vem em quadros de vídeo (vblanks) e video_hz (60 NTSC / 50 PAL): nada depende da taxa de quadros.
 * Sem malloc e sem ponto flutuante.
 * ==============================================================================
 */

#ifndef GAME_COMBAT_H
#define GAME_COMBAT_H

#include "ai_vm.h"
#include <stdint.h>
#include <stdbool.h>
#include <psxgte.h>
#include "world_rooms.h"
#include "characters.h"

#define COMBAT_MAX_ENEMIES      8      /* por sala (WorldBuilder.MaxEnemiesPerRoom) */
#define COMBAT_SHOT_DAMAGE      25     /* CharacterProfile.ShotDamage */
#define COMBAT_RECUO            80     /* EF41: o empurrão do tiro (unidades por vblank; ~30 cm até parar) */
#define COMBAT_SHOT_RANGE       (20 * 1024)
#define COMBAT_INVULN_MS        1000   /* depois de um golpe, 1 s sem novo golpe (zonas continuam tirando vida) */
#define COMBAT_GAME_OVER_MS     2500   /* tempo deitado antes do "Fim de jogo" */
#define COMBAT_POISON_DPS       2      /* veneno: vida por segundo (não leva abaixo de 1) */
#define COMBAT_ACID_POISON_MS   4000   /* pisar no ácido envenena por 4 s (renovado enquanto estiver dentro) */

/* Estado de um inimigo */
#define ENEMY_IDLE    0
#define ENEMY_CHASE   1
#define ENEMY_ATTACK  2
#define ENEMY_HIT     3
#define ENEMY_DEAD    4

typedef struct {
    bool             active;
    const CharModel *model;
    const AiProgram *ai;          /* IA por script (ia/<nome>.ps1ia), ou NULL = a IA de sempre */
    AiMem            ai_mem;
    uint32_t         ai_state_ms; /* tempo no estado atual da IA */
    uint32_t         ai_ops;      /* instruções do último quadro da IA (painel/autoteste) */
    CharInstance     anim;
    int32_t          x, y, z;     /* pés (unidades) */
    int32_t          fall;        /* velocidade da queda (Collision_StepY) */
    int32_t          fx, fz;      /* para onde olha (Q12) */
    int32_t          health;
    uint8_t          state;
    uint8_t          hit_done;    /* o golpe deste ataque já foi aplicado */
    uint32_t         cooldown_ms;
    uint32_t         limp_ms;     /* Bloco 1: a perna atingida, manca (metade da velocidade) */
    uint8_t          grab;        /* Bloco 2: este golpe agarra (2) ou arremessa (3): a ação da IA */
    uint8_t          shoot;       /* Bloco 4: este ataque é o tiro de longe ("atirar") */
    uint16_t         stalk_ms;    /* Bloco 4: perseguindo entre salas (a IA pediu há pouco): segue pela porta */
    uint8_t          vaga;        /* E3: tem a vaga de ataque de perto (o diretor da sala, "vagas_ataque") */
    uint16_t         burn_ms;     /* 29/10: queimando: o tempo que falta até morrer (0 = não queima) */
    uint16_t         burn_total;  /* 29/10: o tempo total do fogo (o nível vem da razão); fica depois da morte (as brasas) */
    uint16_t         ember_ms;    /* 29/10: as brasas depois da morte pelo fogo */
    uint8_t          burn;        /* 29/10: o corpo escurecendo (0 = normal, 255 = carvão: RoomRender_SetModelBurn) */
    uint8_t          fire_tick;   /* 29/10: o contador das línguas de fogo (a altura de cada uma) */
    int16_t          clip_idle, clip_walk, clip_run, clip_attack, clip_hit, clip_die, clip_jump;
    int32_t          folego_gasto; /* 01/11: o fôlego gasto correndo (ms; ver Folego_Passo) */
    uint8_t          cansado;      /* 01/11: sem fôlego: só anda até recuperar */
    CharRaiz         raiz;         /* P28: o root motion do clipe (o bote que avança, o rolar) */
    int32_t          kb_x, kb_z;   /* EF41: o recuo do tiro (unidades por vblank; Collision_Recuo) */
    uint16_t         morto_ms;     /* Q5: o tempo desde a morte (até 65 s) */
    uint8_t          sumiu;        /* Q5: o corpo esmaeceu e saiu da tela; a vaga é a primeira do próximo spawn */
} Enemy;

/*
 * 01/11: o fôlego de quem corre (o jogador e os inimigos; os tempos vêm do game_flow.json). Correndo, gasta o tempo que
 * passou; parado ou andando, recupera o fôlego todo em `recupera` ms. Quando acaba, fica cansado e só anda até o gasto
 * cair a 60% (recuperou 40%). total 0 = corre sem cansar. Devolve se pode correr agora.
 */
static inline bool Folego_Passo(int32_t *gasto, uint8_t *cansado, bool quer, int32_t total, int32_t recupera, int32_t ms) {
    if (total <= 0) return quer;
    if (quer && !*cansado) {
        *gasto += ms;
        if (*gasto >= total) {
            *gasto = total;
            *cansado = 1;
        }
        return !*cansado;
    }
    int32_t r = recupera > 0 ? total / (recupera / 16 > 0 ? recupera / 16 : 1) * ms / 16 : total;
    *gasto = *gasto > r ? *gasto - r : 0;
    if (*cansado && *gasto * 10 <= total * 6) *cansado = 0;
    return false;
}

/* Vida do jogador: max = vida cheia. Também zera os inimigos. */
void Combat_Init(int32_t max_health);
int32_t Combat_PlayerHealth(void);
int32_t Combat_PlayerMaxHealth(void);
void Combat_SetFlashlight(int on);               /* a lanterna do jogador, para a IA dos inimigos ("lanterna") */
/*
 * Bloco 4 (29/10): o que a IA sente e faz a mais. O barulho: o tiro se ouve a COMBAT_OUVE_TIRO por 0,6 s; os passos,
 * correndo a COMBAT_OUVE_CORRER e andando a COMBAT_OUVE_ANDAR ("ouviu": 2 tiro, 1 passos). O alerta: "alertar" deixa a
 * sala em alerta por 10 s ("alerta" nos outros). A cobertura: a caixa sólida de pé (1 m ou mais de altura, até 4 m de
 * lado) mais perto, a até 8 m; o ponto atrás dela, do outro lado do jogador. O tiro de longe ("atirar"): vendo o
 * jogador, até a visão; acerta com 90% de perto até 30% no fim da visão. O perseguidor ("perseguir_entre_salas"): o
 * jogador sai da sala com ele no encalço, ele entra pela mesma porta 3 s depois (com a vida que tinha).
 */
#define COMBAT_OUVE_TIRO     15360
#define COMBAT_OUVE_CORRER   6144
#define COMBAT_OUVE_ANDAR    2560
#define COMBAT_ALERTA_MS     10000u
#define COMBAT_COBERTURA_MAX 8192
#define COMBAT_PERSEGUE_MS   3000u
/* o ponto atrás da cobertura mais perto do inimigo (de quem se esconde do jogador em px, pz); -1 sem nenhuma */
int32_t Combat_CoverPoint(const RoomDefinition *room, int32_t ex, int32_t ez, int32_t px, int32_t pz, int32_t *cx, int32_t *cz);
/* a chance do tiro de longe acertar (0 a 100) na distância */
int32_t Combat_ShootChance(uint32_t dist, int32_t sight);
uint32_t Combat_AlertMs(void);
/* o barulho que chega a esta distância agora (2 tiro, 1 passos, 0 nada): o "ouviu" da IA */
int32_t Combat_HeardAt(uint32_t dist);
/* autoteste: o inimigo i passa a perseguir entre salas */
void Combat_DebugSetStalk(uint32_t i);
/* o perseguidor esperando para entrar na sala (o modelo; NULL = nenhum) e quanto falta (ms) */
const CharModel *Combat_StalkerPending(uint32_t *wait_ms);
/*
 * G10 (27/10): a mira em parte do corpo e em objetos. Mirando com a frente apertada, a mira sobe para a cabeça (1,66 m):
 * o tiro que pega a cabeça tira o dobro. Os alvos da sala (interações do tipo 3, "alvo" no rooms.json: a válvula, o
 * galão) levam o tiro antes do inimigo que estiver atrás deles: faíscas no ponto e o evento "quando interagir SALA N" dos
 * scripts (o designer escreve o que acontece: a válvula fecha, o galão explode).
 */
void Combat_SetAimHigh(bool on);
bool Combat_AimHigh(void);
int32_t Combat_RayBox(const RoomAABB *b, int32_t px, int32_t py, int32_t pz, int32_t pfx, int32_t pfz); /* t ou -1 */
bool Combat_IsHeadshot(int32_t ey, int32_t body_height, int32_t hit_radius, int32_t shot_y);
/*
 * Bloco 1 (29/10): a mira sem retícula por parte do corpo. Três posturas com o R1: a de sempre (o peito, 1,35 m), a
 * alta (frente: a cabeça, 1,66 m) e a baixa (trás: as pernas, 0,6 m). O tiro passa pelas esferas das peças do inimigo
 * na pose do quadro (o centro e o raio de cada peça, das malhas do .CHR); a peça mais perto no caminho dá a zona:
 *   cabeça 2,5x e interrompe o ataque; tronco 1x; braço 0,7x e interrompe; perna 0,8x e o inimigo manca 4 s.
 * Sem peças com nome (um bicho) ou sem esfera no caminho: pela altura (a cabeça na mira alta, como no G10).
 */
#define COMBAT_POSTURE_LEVEL 0
#define COMBAT_POSTURE_HIGH  1
#define COMBAT_POSTURE_LOW   2
#define HIT_ZONE_NONE  0
#define HIT_ZONE_HEAD  1
#define HIT_ZONE_TORSO 2
#define HIT_ZONE_ARM   3
#define HIT_ZONE_LEG   4
#define COMBAT_LIMP_MS 4000
void Combat_SetAim(bool aiming, int posture);   /* a cada quadro, do main: mirando e a postura */
int Combat_AimPosture(void);
int32_t Combat_AimHeight(int posture);          /* a altura da linha do tiro acima dos pés (unidades) */
uint8_t Combat_ZoneOfPart(const char *name);    /* a zona pelo nome da peça (Cabeça, Tronco, Braço, Coxa...) */
int32_t Combat_ZoneDamage(uint8_t zone, int32_t base);
/* o raio (de o, na direção horizontal d em Q12, na altura oy) contra a esfera c/r: a distância ao longo do raio, ou -1 */
int32_t Combat_RaySphere(int32_t ox, int32_t oy, int32_t oz, int32_t dx, int32_t dz, int32_t cx, int32_t cy, int32_t cz, int32_t r);
uint8_t Combat_LastHitZone(void);               /* a zona do último tiro que pegou um inimigo */
bool Combat_AimOnVital(void);                   /* mirando, a linha do tiro passa pela cabeça de um inimigo agora */
/* o desvio (graus, -15..15) do inimigo mais perto dentro do cone de 15 graus da frente, para a cabeça olhar; 0 = nenhum */
int32_t Combat_AimLookDeg(int32_t px, int32_t pz, int32_t face_q12);
/*
 * Bloco 2 (29/10): as ações sincronizadas entre dois personagens (o jogador e um inimigo), num relógio só:
 *   AGARRÃO: o inimigo agarra o jogador pela frente (a ação "agarrar" da IA); o jogador escapa apertando X ou correr
 *            antes do quadro do golpe, senão leva o dobro do golpe;
 *   ARREMESSO: o mesmo do chefe ("arremessar" na IA): o golpe vale o triplo e escapar custa o dobro de apertos;
 *   FINALIZAÇÃO: o tiro de perto (até 1,4 m, à frente) num inimigo atordoado (levando um golpe ou mancando);
 *   EXECUÇÃO FURTIVA: o tiro de perto nas costas de um inimigo que não viu o jogador.
 * O inimigo fica preso na distância e no ângulo da ação (em 4 quadros, sem pulo) e a âncora corrige a distância pela
 * peça de verdade (a mão do inimigo no peito do jogador; o tronco dele na frente da arma). Sem animações em par: o
 * inimigo usa "atacar", "ser atingido" e "morrer" e o jogador "ser atingido" e "atirar".
 */
#define SYNC_NONE     0
#define SYNC_GRAPPLE  1
#define SYNC_FINISHER 2
#define SYNC_STEALTH  3
#define SYNC_THROW    4
#define SYNC_LERP_FRAMES 4
bool Combat_SyncActive(void);
uint8_t Combat_SyncType(void);
int16_t Combat_SyncPlayerYaw(void);      /* para onde o jogador olha durante a ação (4096 por volta) */
bool Combat_SyncPlayerHit(void);         /* o jogador faz "ser atingido" (agarrão) e não "atirar" */
void Combat_SyncMash(void);              /* um aperto de escape (X ou correr) no agarrão */
int16_t Combat_SyncEscape(void);         /* o escape (0..4096) */
uint8_t Combat_SyncLastResult(void);     /* a última: 1 escapou, 2 levou o golpe, 3 o inimigo caiu */
/* começa a ação com o inimigo i, o jogador em (px, pz); devolve se começou */
bool Combat_SyncStart(uint8_t type, int i, int32_t px, int32_t pz);
/* a distância entre os pés (unidades) agora, para o autoteste */
int32_t Combat_SyncDistance(void);
int32_t Combat_LastShotObject(void); /* a interação (índice) que o último tiro pegou, ou -1 */
void Combat_SetHidden(bool on);                  /* G8: escondido (no armário): os inimigos não o acham nem o ferem */
bool Combat_Hidden(void);
void Combat_SetGod(bool on);                     /* G3: o jogador não perde vida (menu de depuração do disco de teste) */
void Combat_SetPlayerHealth(int32_t health);     /* carregar jogo */

/* Tira vida do jogador. reaction = mostrar "ser atingido" (golpes) e respeitar a invulnerabilidade. Devolve se tirou. */
bool Combat_DamagePlayer(int32_t amount, bool reaction);
bool Combat_PlayerDead(void);
/* O jogador está na reação de "ser atingido" (a animação dele deve tocar esse clipe). */
bool Combat_PlayerReacting(void);
/* Morto há tempo suficiente: mostrar "Fim de jogo". */
bool Combat_GameOver(void);

/* Veneno (golpe de inimigo com poison_ms no perfil, zona de ácido): renova para o maior tempo, não soma. */
void Combat_PoisonPlayer(uint32_t ms);
bool Combat_PlayerPoisoned(void);
uint32_t Combat_PoisonMs(void);
/* Passa ms de veneno e tira a vida dele; devolve a vida tirada (o Combat_Update já chama). */
int32_t Combat_UpdatePoison(uint32_t ms);

/* Ao entrar numa sala: cria os inimigos dela. */
void Combat_EnterRoom(const RoomDefinition *room);
/* Lê do CD os inimigos da sala (soltando os da anterior). 1 = todos lidos. */
int Combat_LoadRoomCharacters(const RoomDefinition *room);

/*
 * IA por distância: o inimigo perto do jogador pensa a cada quadro; de COMBAT_AI_NEAR a COMBAT_AI_FAR, a cada 2
 * quadros; mais longe, a cada 4 (com o tempo acumulado, então anda e anima o mesmo tanto, só com menos passos). Os
 * inimigos se revezam (cada um num quadro) para espalhar o custo. Só nos quadros normais: um salto grande de tempo
 * (mais de 7 quadros de vídeo) atualiza todos.
 */
#define COMBAT_AI_NEAR (8 * 1024)
#define COMBAT_AI_FAR  (16 * 1024)
uint32_t Combat_AiPeriod(int32_t dx, int32_t dz);
/*
 * Dormindo fora da câmera (item 41d): o inimigo que ficou fora da câmera no último desenho, parado (sem perseguir, sem
 * atacar, sem reagir a golpe) e longe (além de COMBAT_AI_NEAR) pensa a cada COMBAT_AI_SLEEP quadros, com o tempo
 * acumulado (anda e anima o mesmo tanto quando acorda). Quem persegue ou ataca nunca dorme (pode vir por trás do
 * jogador); quem nasce de um spawn conta como na tela até o primeiro desenho dizer o contrário.
 */
#define COMBAT_AI_SLEEP 8u
uint32_t Combat_AiPeriodFor(int32_t dx, int32_t dz, int on_screen, uint8_t state);
/*
 * P28 (14/11/2026, o pedido do usuário): além de COMBAT_LONGE do jogador (no quadrado, como o período da IA: o maior
 * entre |dx| e |dz|, sem raiz), o inimigo e o NPC não são processados: sem a IA, sem o relógio do clipe (o tempo não
 * acumula, ele fica parado), sem o desenho, e o inimigo não conta como perseguindo. Volta a COMBAT_LONGE_VOLTA para
 * dentro (a folga não deixa piscar na borda). O PS2 usa o dobro (48 m, ENT_LONGE_PADRAO).
 */
#define COMBAT_LONGE       (24 * 1024)
#define COMBAT_LONGE_VOLTA (2 * 1024)
/* 1 = longe (estava = se já estava longe no quadro anterior). */
int Combat_Longe(int32_t dx, int32_t dz, int estava);
/* Inimigos longe no último Combat_Update (o autoteste LONGETEST). */
uint32_t Combat_FarEnemies(void);
/* Liga e desliga o limite (os autotestes do ritmo da IA, AITEST e DORMETEST, medem a 40 m sem ele). */
void Combat_DebugSetFarLimit(int on);
/* Inimigos que dormiram no último Combat_Update (painel PERFPARTS e autoteste DORMETEST). */
uint32_t Combat_SleepingEnemies(void);
/* Refaz o "na tela" de cada inimigo pela câmera da sala, sem desenhar (o desenho também refaz). */
void Combat_RefreshOnScreen(void);
/* Autoteste: põe o inimigo i num lugar e diz se ele está na tela (1) ou fora (0). */
void Combat_DebugPlaceEnemy(uint32_t i, int32_t x, int32_t y, int32_t z);
void Combat_DebugSetOnScreen(uint32_t i, int on_screen);
int Combat_EnemyOnScreen(uint32_t i);
/* Quantas vezes o inimigo i foi atualizado desde que a sala começou (autoteste). */
uint32_t Combat_AiUpdates(uint32_t i);
void Combat_EnemyPos(uint32_t i, int32_t *x, int32_t *z);

/*
 * Um passo de jogo: zonas de perigo da sala sobre o jogador, inimigos (perseguir, atacar) e o tiro do jogador
 * (fired = começou um disparo neste quadro, na direção (pfx, pfz) Q12).
 */
void Combat_Update(const RoomDefinition *room, int32_t px, int32_t py, int32_t pz, int32_t pfx, int32_t pfz,
                   bool fired, uint32_t vblanks, uint32_t video_hz);

/* Zonas de perigo: vida tirada agora (já aplicada), para o autoteste e a barra. */
int32_t Combat_ApplyHazards(const RoomDefinition *room, int32_t px, int32_t py, int32_t pz, uint32_t vblanks, uint32_t video_hz);

/* Tiro do jogador: devolve o índice do inimigo atingido ou -1. */
int Combat_Shoot(int32_t px, int32_t py, int32_t pz, int32_t pfx, int32_t pfz);
/* F60 (08/12/2026): solta a peça do inimigo (peca < 0 = a que o último tiro pegou nele; o jogo chama no jogo_bater): ela
 * some do desenho e vira um pedaço com física (pedacos.h). Devolve o índice do pedaço ou -1. A tampa da junta fica para o
 * Studio (a malha por junta, DIVIDAS_TECNICAS). */
int Combat_SoltarPeca(int alvo, int peca);

uint32_t Combat_EnemyCount(void);
const Enemy *Combat_GetEnemy(uint32_t i);
/* Para os autotestes: cria um inimigo com o modelo dado na posição/direção dadas. Devolve o índice ou -1. */
int Combat_SpawnEnemy(const CharModel *model, int32_t x, int32_t y, int32_t z, int32_t fx, int32_t fz);
/* A variação de cor de um inimigo que nasce (DT-232): chosen é o palette da entrada da sala (0 = em roda: a próxima de
 * *next, que avança; 1 = a base; k + 1 = a variação k, presa ao que o modelo tem) e count, as variações do modelo. */
uint8_t Combat_EnemyPalette(uint8_t chosen, uint8_t count, uint8_t *next);

/* Desenha os inimigos (pela câmera da sala). Devolve os triângulos dos inimigos na OT. A barra de vida fica em
 * health_hud.c. */
uint32_t Combat_DrawEnemies(uint32_t *ot, uint32_t ot_length, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size);
/* O IK dos pés dos inimigos (DT-361): liga/desliga (o autoteste mede o custo) e a conta de um inimigo (o chão embaixo de
 * cada sola na sala dada; o desenho passa a do último Combat_Update; a matriz de mundo desce o corpo e o próximo desenho do modelo resolve as
 * pernas). Devolve quantas pernas (0 = sem pernas, morto ou sem sala). */
void Combat_SetEnemyFootIK(int on);
int Combat_EnemyFootIK(const Enemy *e, const RoomDefinition *room, MATRIX *world);
/* Inimigos fora da câmera no último desenho (não passaram pela GTE). */
uint32_t Combat_CulledEnemies(void);

/* Esfera de um personagem para o recorte: centro na metade da altura do corpo, 1,5 m de raio (cobre braços e patas). */
#define COMBAT_CHAR_CULL_RADIUS 1536

/* Eventos do combate (para os sons): tirados com Combat_PopEvent depois de Combat_Update. */
#define COMBAT_EV_SHOT          1   /* o jogador disparou */
#define COMBAT_EV_PLAYER_HIT    2   /* golpe de inimigo no jogador */
#define COMBAT_EV_PLAYER_DIE    3
#define COMBAT_EV_ENEMY_HIT     4   /* tiro acertou e o inimigo ainda vive */
#define COMBAT_EV_ENEMY_DIE     5
#define COMBAT_EV_ENEMY_ATTACK  6   /* inimigo começou um ataque (model = quem) */
#define COMBAT_EV_HAZARD        7   /* zona de perigo queimou o jogador (no máximo um por segundo) */
#define COMBAT_EV_POISON        8   /* o jogador acabou de ser envenenado */
typedef struct {
    uint8_t          type;
    const CharModel *model;
    bool             at;          /* tem posição (inimigo): o som sai de lá */
    int32_t          x, z;        /* unidades */
} CombatEvent;
bool Combat_PopEvent(CombatEvent *out);

/* Algum inimigo da sala está perseguindo ou atacando o jogador (para a música dinâmica). */
bool Combat_AnyChasing(void);
/* H3: quantos inimigos vivos perseguem ou atacam a até raio unidades de (px, pz) (o índice de tensão) */
uint32_t Combat_ChasingNear(int32_t px, int32_t pz, int32_t raio);
int32_t Combat_NearestEnemyDist(int32_t px, int32_t pz); /* D1: o inimigo vivo mais perto (unidades; -1 = nenhum) */

/*
 * Os spawns (item 48d): as regras de cada inimigo da sala (RoomEnemy: ao mesmo tempo, total, proximidade, espera e
 * "uma vez só"). O Combat_EnterRoom faz nascer os "ao entrar"; o Combat_Update conta as mortes e faz nascer o resto. Os
 * bits do "uma vez só" (já vencidos) vão para o save (bloco SPWN do memcard.c).
 */
#include "spawn_bits.h" /* COMBAT_SPAWN_WORDS, Combat_SpawnBits e Combat_SetSpawnBits */
/* Autoteste: os números da entrada (os que nasceram, os que morreram e os vivos agora) e matar um inimigo. */
void Combat_SpawnCounts(uint32_t entry, uint32_t *spawned, uint32_t *killed, uint32_t *alive);
void Combat_DebugKillEnemy(uint32_t i);
/* 25/10: o inimigo i morre como num tiro (a animação "morrer" e o evento COMBAT_EV_ENEMY_DIE): matar_inimigos */
/* Aplica dano direto em um inimigo pelo indice (melee, projetil fis., 2P) com reacao e evento de morte. */
void Combat_ApplyDirectDamage(uint32_t i, int32_t damage);
void Combat_KillEnemy(uint32_t i);
/* 29/10: o inimigo i pega fogo: se debate (o clipe "queimar", ou o "ser atingido" de novo e de novo), não ataca, o corpo
 * escurece e as línguas de fogo sobem dele; em ms milissegundos ele morre (o "morrer") e as brasas ficam 3 s. O roteiro:
 * queimar_inimigos N. */
void Combat_BurnEnemy(uint32_t i, uint32_t ms);
/* 29/10: o clipe do golpe pela parte do corpo atingida (HIT_ZONE_*): "ser atingido cabeca", "ser atingido tronco",
 * "ser atingido braco" ou "ser atingido perna" se o personagem tiver; senão o padrao. */
int16_t Combat_ZoneHitClip(const CharModel *m, uint8_t zone, int16_t padrao);

/* Autoteste: muda a vida de um inimigo (a IA por script reage a ela). */
void Combat_DebugSetEnemyHealth(uint32_t i, int32_t health);
/* Autoteste (Bloco 2): o inimigo i fica atordoado (o "ser atingido"), como depois de um tiro. */
void Combat_ForceEnemyHit(uint32_t i);

/* atan2 inteiro em graus (-180..180), para o "angulo" da IA */
int32_t Combat_Atan2Deg(int32_t y, int32_t x);

/*
 * Mira automática (Opções): o ângulo (0..4095, o rot.vy do jogador) que aponta para o inimigo vivo mais perto, dentro
 * do alcance do tiro e a até max_deg graus de cada lado de para onde o jogador olha; -1 se não tem nenhum.
 */
int32_t Combat_AutoAim(int32_t px, int32_t pz, int32_t vy, int32_t max_deg);
/* EF40 (21/11/2026): empurra o ponto (o jogador, raio r) para fora dos inimigos vivos; 1 = mexeu. Parado na cena
 * sincronizada (agarrão, finalização). */
int Combat_PushOut(int32_t *px, int32_t *pz, int32_t r);

/* Raiz quadrada inteira (para distâncias) */
uint32_t Combat_Isqrt(uint32_t v);

#endif /* GAME_COMBAT_H */
