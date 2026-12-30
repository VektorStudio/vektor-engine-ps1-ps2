/* Gerado pelo PS1 Engine Studio (CutsceneCodegen) a partir do cutscenes.json. Não edite à mão. */
#include "cutscene_data.h"

/* Saindo da cidade */
static const CutCameraKey s_c0_cam[3] = {
    { 0, {2560, -1434, 15872, 0}, -228, -68, 1, {0, 0, 0} },
    { 3000, {1229, -1843, 17920, 0}, -91, -46, 1, {0, 0, 0} },
    { 4500, {819, -2048, 18944, 0}, 0, -23, 0, {0, 0, 0} },
};
static const CutActorKey s_c0_act[2] = {
    { 0, {0, 0, 19456, 0}, 0, 0, 1 },
    { 3200, {0, 0, 23040, 0}, 0, 0, 0 },
};
static const CutText s_c0_txt[1] = {
    { 400, 3000, "", { "A NEBLINA FICA PARA TRAS.", NULL }, 1, 0, {0, 0}, { 0, 0, 0, 0 } },
};
static const CutSound s_c0_snd[1] = {
    { 3300, "PORTA" },
};
static const CutFade s_c0_fad[1] = {
    { 3400, 4500, 1, {0, 0, 0} },
};
static const CutShake s_c0_shk[1] = {
    { 3300, 2048, 0 },
};

const Cutscene g_Cutscenes[1] = {
    { "SAIDA", 4, 2, 1, 1, 1, { {-1024, -2048, -1024, 0}, {1024, 0, 1024, 0} }, 4500, 3, 2, 1, 1, 1, -1, s_c0_cam, s_c0_act, s_c0_txt, s_c0_snd, s_c0_fad, 1, 0, s_c0_shk, 0, 0, NULL },
};
const uint32_t g_CutsceneCount = 1;

const char *const g_CutsceneFilms[1] = { NULL };
const uint32_t g_CutsceneFilmCount = 0;

const int32_t g_CutsceneCheckIndex = 0;
const CutCheck g_CutsceneCheck[3] = {
    { 0, { { {3848, 0, 1404}, {146, 4074, -401}, {-1396, 426, 3827} }, { -7844, 2887, -13808 } } },
    { 2250, { { {4035, 0, 703}, {53, 4084, -306}, {-701, 310, 4024} }, { -4435, 3069, -16909 } } },
    { 4050, { { {4094, 0, 123}, {5, 4092, -176}, {-123, 176, 4090} }, { -1472, 2803, -18584 } } },
};
const uint32_t g_CutsceneCheckCount = 3;
