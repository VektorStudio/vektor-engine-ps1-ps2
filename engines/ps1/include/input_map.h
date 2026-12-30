/**
 * ==============================================================================
 * PS1 ENGINE - CONTROLES DO JOGADOR (mapa de botões e analógico)
 * ==============================================================================
 * O botão (ou a combinação de dois) de cada ação vem de src/controls_data.c, gerado pelo Studio a partir do
 * controls.json do projeto (aba 🎮 Controles). A conta é a mesma do Studio (GameControls.Resolve, em C#):
 *   - ação apertada = todos os botões dela apertados; numa combinação apertada (ex.: START+△), as ações de um botão
 *     só que usam um desses botões não valem naquele quadro;
 *   - frente, lado e giro em Q12 (-4096..4096), somando direcional digital e analógico;
 *   - analógico: só quando o controle está no modo analógico (DualShock com a luz vermelha, ligada pelo jogador no
 *     botão ANALOG; o leitor da BIOS não liga sozinho) e o projeto deixa usar. Zona morta, Y para cima = positivo.
 * Sem controle (stat != 0): nada apertado.
 */
#ifndef INPUT_MAP_H
#define INPUT_MAP_H

#include <stdint.h>
#include <psxpad.h>

typedef enum {
    ACT_FRENTE, ACT_TRAS, ACT_GIRAR_ESQ, ACT_GIRAR_DIR, ACT_LADO_ESQ, ACT_LADO_DIR,
    ACT_CORRER, ACT_MIRAR, ACT_ATIRAR, ACT_SALVAR, ACT_CARREGAR, ACT_TITULO, ACT_INTERAGIR, ACT_LANTERNA,
    ACT_PULAR, ACT_FOTO,
    ACT_COUNT
} GameAction;

typedef enum { AXIS_NADA, AXIS_GIRAR, AXIS_ANDAR, AXIS_LADO } AxisFunction;

typedef struct {
    uint16_t binding[ACT_COUNT]; /* botões PAD_* da ação (1 = precisa estar apertado); 0 = sem botão */
    uint8_t  analog_enabled;     /* o projeto deixa usar o analógico */
    uint8_t  deadzone;           /* zona morta em unidades do direcional (0..127) */
    uint8_t  run_at_edge;        /* empurrar o eixo de andar até o fim corre */
    uint8_t  fire_needs_aim;     /* atirar só enquanto mira */
    uint8_t  axis[4];            /* AxisFunction de: esquerdo X, esquerdo Y, direito X, direito Y */
} ControlsConfig;

extern const ControlsConfig g_Controls;

#define INPUT_EDGE_Q12 3482 /* 85% do curso = "no fim" */

typedef struct {
    uint32_t held;      /* bit (1 << GameAction) por ação apertada neste quadro */
    uint32_t pressed;   /* ações que começaram neste quadro */
    int16_t  forward;   /* Q12: + frente */
    int16_t  side;      /* Q12: + direita */
    int16_t  turn;      /* Q12: + girar para a direita */
    uint8_t  run;       /* correndo (correr apertado ou eixo no fim) e indo para a frente */
    uint8_t  aim;       /* mirando (ou atirando) */
    uint8_t  fire;      /* atirando */
    uint8_t  move;      /* andando (não mira e tem frente ou lado) */
    uint8_t  analog;    /* o controle estava no modo analógico e o projeto deixa usar */
    uint8_t  connected;
} GameInput;

/* Lê o controle (pad pode ser NULL) com o mapa de g_Controls. Guarda o quadro anterior em in->held. */
void Input_Update(GameInput *in, const PADTYPE *pad);

/* Igual, com outro mapa (autoteste). */
void Input_UpdateWith(GameInput *in, const PADTYPE *pad, const ControlsConfig *cfg);

/* Nome do (primeiro) botão da ação no mapa do projeto, para as dicas na tela ("QUADRADO", "X", "L1"...). */
const char *Input_ButtonName(GameAction a);

/*
 * C2 (27/10): trocar os botões nas Opções. O jogo usa uma cópia do mapa do projeto; as ações de g_InputRemap que têm um
 * botão só podem ganhar outro botão da frente ou de cima (X, quadrado, triângulo, círculo, L1, R1, L2, R2). Quem já
 * tinha o botão novo fica com o antigo (troca). As combinações e o direcional não mudam. A troca vai para o cartão.
 */
#define INPUT_REMAP_COUNT 6
extern const GameAction g_InputRemap[INPUT_REMAP_COUNT];
const char *Input_ActionName(GameAction a);
uint16_t Input_Binding(GameAction a);                     /* o botão de agora (com a troca) */
int Input_Rebind(GameAction a, uint16_t button);          /* 1 = trocou; 0 = recusou (ação ou botão que não pode) */
void Input_ResetBindings(void);                            /* volta ao mapa do projeto */
void Input_GetRemap(uint16_t out[INPUT_REMAP_COUNT]);
int Input_SetRemap(const uint16_t in[INPUT_REMAP_COUNT]);  /* o que veio do cartão; 0 = inválido (fica o do projeto) */

static inline int Input_Held(const GameInput *in, GameAction a) { return (int)((in->held >> a) & 1u); }
static inline int Input_Pressed(const GameInput *in, GameAction a) { return (int)((in->pressed >> a) & 1u); }

/*
 * Item 12/15 (PS1 moderno, 100% ponto fixo Q12, zero float/double, zero malloc):
 *   - curva exponencial/quadratica de analogico para mira suave no centro e giro total na borda;
 *   - hitstop (congelamento de impacto em quadros);
 *   - buffer de pulo/esquiva/acao (8 slots em quadros);
 *   - coyote time (tolerancia apos sair da plataforma);
 *   - auto-aim opcional por cone em Q12 no plano XZ.
 */
#define MODERN_BUF_COUNT 8
#define MODERN_BUF_JUMP  0
#define MODERN_BUF_DODGE 1
#define MODERN_BUF_ACT   2

typedef struct {
    uint8_t hitstop_frames;
    uint8_t coyote_frames;
    uint8_t buffer_frames[MODERN_BUF_COUNT];
    uint8_t auto_aim_on;
    int16_t auto_aim_cos_q12;
} ModernFeelState;

int16_t Input_CurvaQ12(int16_t val_q12, int16_t peso_quad_q12);
void    Feel_Init(ModernFeelState *st);
void    Feel_Hitstop(ModernFeelState *st, uint8_t frames);
int     Feel_StepHitstop(ModernFeelState *st);
void    Feel_BufferPress(ModernFeelState *st, uint8_t slot, uint8_t frames);
int     Feel_BufferConsume(ModernFeelState *st, uint8_t slot);
void    Feel_StepBuffers(ModernFeelState *st, uint8_t frames);
void    Feel_UpdateCoyote(ModernFeelState *st, int on_ground, uint8_t grace_frames);
int     Feel_CanJump(const ModernFeelState *st);
int     Feel_ConsumeJump(ModernFeelState *st);
int     Feel_AutoAimSelect(int32_t px, int32_t pz, int32_t fx_q12, int32_t fz_q12,
                           const int32_t (*targets_xz)[2], int count, int32_t max_dist,
                           int16_t min_cos_q12, int32_t *out_fx_q12, int32_t *out_fz_q12);
int     Feel_SelfTest(char *msg, int max);

#ifdef PS1_SELFTEST_GAMEPLAY
/* Caso do autoteste INPUTTEST (gerado pelo Studio com a conta dele): o controle e o resultado esperado. */
typedef struct {
    uint16_t btn;           /* como o hardware entrega: 0 = apertado */
    uint8_t  type;          /* PAD_ID_DIGITAL ou PAD_ID_ANALOG */
    uint8_t  rs_x, rs_y, ls_x, ls_y;
    uint32_t held;
    int16_t  forward, side, turn;
    uint8_t  flags;         /* 1 correr, 2 mirar, 4 atirar, 8 andar */
    uint8_t  clip;          /* 0 parado, 1 andar, 2 correr, 3 mirar, 4 atirar */
} InputTestCase;

extern const InputTestCase g_InputTestCases[];
extern const uint32_t g_InputTestCaseCount;
#endif

#endif /* INPUT_MAP_H */
