/*
 * IA DOS PERSONAGENS POR SCRIPT (ia/<nome>.ps1ia -> src/ai_data.c, ver docs/IA_DOS_PERSONAGENS.md).
 *
 * Cada personagem pode ter um programa: uma máquina de estados em bytecode. A cada vez que a IA do inimigo roda
 * (game_combat.c, no ritmo de LOD da distância), o estado atual é executado do começo até o fim (ou até um "ir", que
 * troca de estado), e o que ele decidiu (andar, fugir, girar, atacar, clipe, som, sinal) vira movimento com a mesma
 * física, navegação e colisão dos inimigos de sempre. Pilha de 16 inteiros, até 8 variáveis por inimigo, no máximo
 * 256 instruções por vez (um laço errado não trava o jogo). Inteiros: distâncias em unidades (1 m = 1024), tempo em
 * ms, ângulos em graus. A mesma VM existe no Studio (AiCompiler.Tick) e o AIVMTEST confere as duas.
 */
#ifndef AI_VM_H
#define AI_VM_H

#include <stdint.h>

#define AI_MAX_VARS  8
#define AI_MAX_STACK 16
#define AI_MAX_OPS   256

/* movimento decidido */
#define AI_MOVE_NONE   0
#define AI_MOVE_TO     1   /* para o jogador (pela navegação) */
#define AI_MOVE_AWAY   2   /* foge do jogador */
#define AI_MOVE_AHEAD  3   /* para a frente (para onde olha) */
#define AI_MOVE_RODEAR 5   /* E3: rodeia o jogador entre 2,5 e 4 m (quem espera a vaga de ataque) */
#define AI_MOVE_COVER  4   /* Bloco 4: para trás da cobertura mais perto (a caixa sólida entre ele e o jogador) */

typedef struct AiProgram {
    const char           *character;   /* nome do personagem (characters_data.c) */
    const uint8_t        *code;
    uint16_t              code_size;
    const uint16_t       *states;      /* onde cada estado começa */
    uint8_t               state_count;
    const int32_t        *vars;        /* valores iniciais (AI_MAX_VARS) */
    const char *const    *strings;     /* clipes e sons */
    uint8_t               string_count;
    const char *const    *state_names;
} AiProgram;

/* o que o inimigo sente (preenchido pelo game_combat.c) */
typedef struct AiSense {
    int32_t dist, angle, visible, health, health_max, player_health, state_ms, anim_done, attack_range, sight_range;
    int32_t flashlight;  /* 27/10: a lanterna do jogador acesa (1) ou apagada (0): a função "lanterna" da IA */
    /* Bloco 4 (29/10): o barulho que chegou (0 nada, 1 passos, 2 tiro), o jogador de costas, o alerta de um aliado
     * (10 s), quantos aliados vivos na sala e a distância até a cobertura mais perto (-1 sem nenhuma) */
    int32_t heard, back, alert, allies, cover;
    int32_t vaga; /* E3 (04/12): este inimigo tem a vaga de ataque (1); sem "vagas_ataque" na sala, sempre 1 */
} AiSense;

/* o que a IA decidiu */
typedef struct AiIntent {
    int32_t move, run, look, attack, turn, anim, sound, signal, overrun;
    int32_t vagas;         /* E3: "vagas_ataque N": no máximo N atacando de perto na sala (0 = não mudou) */
    int32_t alert, stalk;  /* Bloco 4: alertar os aliados; seguir o jogador pela porta */
} AiIntent;

typedef struct AiMem {
    uint8_t  state;
    uint8_t  changed;    /* o último Ai_Tick trocou de estado */
    int32_t  vars[AI_MAX_VARS];
    uint32_t rand;
} AiMem;

/* conferência (AIVMTEST): o que o Studio decidiu em cada quadro */
typedef struct AiCheckStep {
    int32_t state, move, run, look, attack, turn, anim, sound, signal, alert, stalk, vagas;
} AiCheckStep;

extern const AiProgram   g_AiPrograms[];
extern const uint32_t    g_AiProgramCount;
extern const uint32_t    g_AiCheckCount;
extern const AiSense     g_AiCheckSense[];
extern const AiCheckStep g_AiCheckExpect[];

const AiProgram *Ai_Find(const char *character);
void Ai_Reset(const AiProgram *p, AiMem *m);
/* Um quadro: roda o estado atual. Devolve as instruções executadas. */
uint32_t Ai_Tick(const AiProgram *p, AiMem *m, const AiSense *s, AiIntent *out);

#endif
