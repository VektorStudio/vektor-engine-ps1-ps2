/* Gerado pelo PS1 Engine Studio (GameFlowCodegen) a partir do game_flow.json. Não edite à mão. */
#include "game_flow.h"

static const char *const s_EndingLines[4] = {
    "VOCE ATRAVESSOU A NEBLINA",
    "E SAIU DA CIDADE.",
    "",
    "FIM",
};

const char *const g_TitleImage = "\\ASSETS\\SPLASH\\TITULO.TIM;1";
const uint8_t g_SplashDaEngine = 1;

static const char *const s_SplashLines[1] = {
    "FEITO COM A VEKTOR ENGINE",
};

static const SplashPhase s_SplashPhases[2] = {
    { NULL, NULL, 20, 40, 20, 90, 0, 0, 1, 0, 0, { 88, 0, 0 }, 0 },
    { NULL, NULL, 15, 30, 15, 0, 16, 64, 0, 0, 0, { 0, 16, 64 }, 0 },
};

const GameFlow g_GameFlow = {
    "MANSAO (EXEMPLO)",
    "APERTE START",
    "VEKTOR ENGINE 2026",
    4,
    { {-1536, -2048, 18432, 0}, {1536, 0, 20480, 0} },
    4,
    s_EndingLines,
    4,
    {0, 0, 8192, 0},
    "\\ASSETS\\SPLASH\\LOGO.TIM;1",
    1,
    s_SplashLines,
    30, 120, 30,
    1,
    0,
    "MENUOK",
    { 15, 23, 46 },
    2,
    s_SplashPhases,
    "CARREGANDO",
    20,
    1, 1, 255, 236, 190, 1, 0, 0,
    8192, 4006, 3849,
    0,
    4095, 0, 10, 10,
    0, 1, 1, 0,
    16, 2, 30, 20, 0, 0, 0, 0,
    1400, 4000,
    0, 6000, 0, 4000,
    1, 4, { 0, 0 },
    0, 25, 30, 30, 15, 0, 0, 0,
    300, 0,
};

/* FLASHTEST: x, y, z (unidades) e a intensidade esperada (Q12) da World.Flashlight do Studio */
const FlashCheck g_FlashCheck[12] = {
    { 0, 0, 2048, 3840 },
    { 0, 0, 4096, 3072 },
    { 0, 0, 7372, 789 },
    { 1024, 0, 2730, 0 },
    { 2048, 0, 2730, 0 },
    { 2730, -1024, 4096, 0 },
    { 4096, 0, 2048, 0 },
    { 0, 0, -2730, 0 },
    { 0, 0, 8704, 0 },
    { -1365, 819, 5461, 1092 },
    { 819, 0, 819, 0 },
    { 0, -1638, 2730, 0 },
};

const GameFlowEnding g_GameFlowEndings[1] = {
    { 0, NULL },
};
const uint32_t g_GameFlowEndingCount = 0;

/* P4: o orçamento declarado no certificacao.json (0 = o padrão da engine) */
const uint16_t g_OrcamentoLinhas = 0;
const uint16_t g_OrcamentoPilhaKb = 0;
