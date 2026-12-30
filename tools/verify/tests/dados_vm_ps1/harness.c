/*
 * AU4 (16/11/2026): o teste das duas máquinas virtuais do PS1 no PC.
 *
 * O test_vm_ps1.py compila com o gcc -m32 o engines/ps1/src/script_vm.c (com o PS1_HOTRELOAD, o arquivo de roteiro
 * ao vivo) e o engines/ps1/src/ai_vm.c de verdade junto com este arquivo, que troca o resto do jogo por funções que só
 * anotam o que receberam. Confere os achados PS1-A04-* do registro docs/ps1/AUDITORIA_PS1.md:
 *   - o roteiro com o item 0 e o 33 (fora dos 32 bits), o texto fora da tabela e a mensagem de 5 linhas;
 *   - a instrução cortada no fim do código (a VM para sem executar nem ler além);
 *   - o arquivo ao vivo estragado depois de um bom (o bom continua inteiro);
 *   - a IA com a instrução cortada no fim.
 * Cada falha sai numa linha "FALHA ..."; o código de saída é o número de falhas.
 */
#include <stdint.h>
#include <stdio.h>
#include <string.h>

#include "script_vm.h"
#include "enigma.h"
#include "interaction.h"
#include "sound_bank.h"
#include "music.h"
#include "cutscene.h"
#include "cutscene_data.h"
#include "room_state.h"
#include "sprite3d.h"
#include "screen_fx.h"
#include "weather.h"
#include "inventory.h"
#include "game_combat.h"
#include "ai_vm.h"

static int falhas = 0, conferidos = 0;
static void confere(int ok, const char *o)
{
    conferidos++;
    if (!ok) {
        falhas++;
        printf("FALHA %s\n", o);
    }
}

/* ---- o resto do jogo: só anota ---- */
static uint32_t s_items;
static char s_som[64];
static uint32_t s_msg_n;
static int s_sons;
const CharModel *Character_Find(const char *name) { (void)name; return NULL; }
int Character_SkinPatch(const CharModel *model, const char *name) { (void)model; (void)name; return 0; }
void Combat_BurnEnemy(uint32_t i, uint32_t ms) { (void)i; (void)ms; }
bool Combat_DamagePlayer(int32_t amount, bool reaction) { (void)amount; (void)reaction; return false; }
uint32_t Combat_EnemyCount(void) { return 0; }
const Enemy *Combat_GetEnemy(uint32_t i) { (void)i; return NULL; }
void Combat_KillEnemy(uint32_t i) { (void)i; }
int32_t Combat_PlayerHealth(void) { return 10; }
int32_t Combat_PlayerMaxHealth(void) { return 10; }
void Combat_SetPlayerHealth(int32_t health) { (void)health; }
void Cutscene_Start(const Cutscene *c) { (void)c; }
bool Interaction_Has(uint32_t item_id) { return item_id >= 1 && item_id <= 32 && (s_items >> (item_id - 1)) & 1u; }
uint32_t Interaction_Items(void) { return s_items; }
bool Interaction_MessageOpen(void) { return false; }
void Interaction_SetItems(uint32_t items) { s_items = items; }
void Interaction_ShowMessage(const char *const *lines, uint32_t count) { (void)lines; s_msg_n = count; }
void Interaction_ShowMessageVoice(const char *const *lines, uint32_t count, uint8_t timbre, const CharModel *falante) {
    (void)lines; (void)timbre; (void)falante; s_msg_n = count;
}
void Interaction_ShowChoice(const char *const *opcoes, uint32_t n) { (void)opcoes; s_msg_n = n; }
uint32_t Interaction_TakeChoice(void) { return 1u; }
void Interaction_Retrato(int atlas, uint32_t quadro) { (void)atlas; (void)quadro; }
void Enigma_Abrir(uint8_t tipo, const char *titulo, const char *dados, const char *dica, uint8_t flag_ok, uint8_t item_ok) {
    (void)tipo; (void)titulo; (void)dados; (void)dica; (void)flag_ok; (void)item_ok;
}
void Enigma_DefinirTextura(const char *cd_path) { (void)cd_path; }
bool Enigma_Ativo(void) { return false; }
bool Enigma_ResolvidoUltimo(void) { return false; }
void Rpg_AddGold(int32_t delta) { (void)delta; }
int Rpg_AddXp(uint32_t xp) { (void)xp; return 0; }
void Loja_Open(uint8_t shop_id) { (void)shop_id; }
bool Loja_IsOpen(void) { return false; }
void Batalha_Start(uint8_t enemy_template, uint8_t win_flag) { (void)enemy_template; (void)win_flag; }
bool Batalha_Active(void) { return false; }
void Boss_Bind(int enemy_idx, const char *name, uint8_t p2_pct, uint8_t p3_pct) { (void)enemy_idx; (void)name; (void)p2_pct; (void)p3_pct; }
void Coop2P_SetMode(int mode, int32_t sx, int32_t sy, int32_t sz) { (void)mode; (void)sx; (void)sy; (void)sz; }
const RoomDefinition *SceneManager_GetActiveRoom(void) { return NULL; }
void InvUI_Open(void) {}
bool InvUI_IsOpen(void) { return false; }
void Motor2D_Start(int mode, uint8_t win_flag) { (void)mode; (void)win_flag; }
bool Motor2D_Active(void) { return false; }
bool Inventory_Add(uint32_t item_id, uint32_t n) { (void)item_id; (void)n; return true; }
void Music_PlayTrack(uint8_t cd_track) { (void)cd_track; }
int RoomState_FindEntity(const RoomDefinition *room, uint32_t name_hash) { (void)room; (void)name_hash; return -1; }
const RoomDefinition *RoomState_Room(uint32_t room_id) { (void)room_id; return NULL; }
void RoomState_SetHidden(uint32_t room_id, uint32_t entity, int hidden) { (void)room_id; (void)entity; (void)hidden; }
void RoomState_SetLight(uint32_t room_id, uint32_t index, int on) { (void)room_id; (void)index; (void)on; }
void RoomState_Spin(uint32_t room_id, uint32_t entity, int32_t degrees, uint32_t frames) { (void)room_id; (void)entity; (void)degrees; (void)frames; }
void ScreenFx_Distort(uint32_t frames, uint8_t amp) { (void)frames; (void)amp; }
void ScreenFx_Lightning(uint32_t frames, uint8_t peak) { (void)frames; (void)peak; }
void ScreenFx_Trail(uint32_t frames) { (void)frames; }
int Sound_Play(const char *id) { snprintf(s_som, sizeof s_som, "%s", id ? id : "(NULL)"); s_sons++; return 0; }
int Sprites_DoPosto(uint32_t n) { (void)n; return -1; }
int Sprites_Frente(int id, int32_t graus) { (void)id; (void)graus; return 0; }
void Weather_Bolt(uint32_t meters, uint8_t strength) { (void)meters; (void)strength; }
void Weather_Script(uint8_t kind, uint8_t intensity) { (void)kind; (void)intensity; }
const Cutscene g_Cutscenes[1];
const uint32_t g_CutsceneCount = 0;
const uint8_t g_ScriptCode[1] = { 0 };
const uint32_t g_ScriptCodeSize = 1;
const char *const g_ScriptStrings[1] = { "" };
const ScriptHandler g_ScriptHandlers[1];
const uint32_t g_ScriptHandlerCount = 0;
const AiProgram g_AiPrograms[1];
const uint32_t g_AiProgramCount = 0;
const uint32_t g_AiCheckCount = 0;
const AiSense g_AiCheckSense[1];
const AiCheckStep g_AiCheckExpect[1];

/* monta o arquivo do roteiro ("PSCR" versão 1): um "quando" (sinal 1, no começo do código), o código e os textos */
static uint32_t monta(uint8_t *b, const uint8_t *code, uint32_t cs, const char *textos, uint32_t ntextos, uint32_t tam_textos)
{
    memset(b, 0, 512);
    memcpy(b, "PSCR", 4);
    b[4] = 1;
    b[6] = 1;
    b[8] = (uint8_t)cs;
    b[12] = (uint8_t)ntextos;
    b[16] = SCRIPT_EV_SINAL; /* o "quando": evento 6, argumento 1, deslocamento 0 */
    b[18] = 1;
    uint32_t pos = 16 + 8;
    memcpy(b + pos, code, cs);
    pos += (cs + 3u) & ~3u;
    memcpy(b + pos, textos, tam_textos);
    return pos + tam_textos;
}

static void roda(void)
{
    Script_Post(SCRIPT_EV_SINAL, 1);
    for (int i = 0; i < 4; i++) Script_Update(1);
}

static void testa_roteiro(void)
{
    static uint8_t b[512] __attribute__((aligned(4)));
    /* dar_item 0, dar_item 33, dar_item 3, som (texto 7, fora da tabela de 1), mensagem de 5 linhas, fim */
    static const uint8_t code[] = { 11, 0, 11, 33, 11, 3, 3, 7, 0, 2, 5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
    uint32_t n = monta(b, code, sizeof code, "ok", 1, 3);
    Script_NewGame();
    s_items = 0;
    confere(Script_LoadBlob(b, n) == 1, "o roteiro bom foi recusado");
    roda();
    confere(s_items == (1u << 2), "dar_item 0/33/3: só o item 3 (bit 2) deveria entrar");
    confere(s_sons == 1 && strcmp(s_som, "") == 0, "o som com o texto fora da tabela deveria receber o texto vazio");
    confere(s_msg_n == 3, "a mensagem de 5 linhas deveria mostrar só as 3 do s_msg");
    confere(Script_Running() == 0, "o roteiro deveria ter acabado");

    /* PS1-A04-ERR-001: teleportar (9 bytes) cortado: só 3 bytes no fim; a VM para sem teleportar */
    static const uint8_t cortado[] = { 15, 1, 2 };
    n = monta(b, cortado, sizeof cortado, "ok", 1, 3);
    Script_NewGame();
    confere(Script_LoadBlob(b, n) == 1, "o roteiro cortado deveria carregar (o corte é no código)");
    roda();
    int32_t x, z;
    confere(!Script_TakeTeleport(&x, &z), "a instrução cortada não pode executar");
    confere(Script_Running() == 0, "a linha da instrução cortada deveria parar");

    /* PS1-A04-ERR-004: um arquivo bom, depois um com o texto sem o 0 do fim: o 2º é recusado e o 1º segue inteiro */
    static const uint8_t bom[] = { 11, 5, 0 };
    n = monta(b, bom, sizeof bom, "ok", 1, 3);
    Script_NewGame();
    confere(Script_LoadBlob(b, n) == 1, "o roteiro bom foi recusado");
    static uint8_t ruim[512] __attribute__((aligned(4)));
    static const uint8_t outro[] = { 11, 9, 0 };
    uint32_t nr = monta(ruim, outro, sizeof outro, "sem-fim", 1, 7);
    confere(Script_LoadBlob(ruim, nr) == 0, "o roteiro com o texto sem o 0 do fim foi aceito");
    s_items = 0;
    roda();
    confere(s_items == (1u << 4), "depois do arquivo recusado, o roteiro anterior deveria seguir inteiro (dar_item 5)");
}

static void testa_ia(void)
{
    /* um estado: push 7, store 0, fim; e um cortado: push com só 2 bytes */
    static const uint8_t bom[] = { 1, 7, 0, 0, 0, 3, 0, 0 };
    static const uint8_t cortado[] = { 1, 7, 0 };
    static const uint16_t estados[1] = { 0 };
    static const int32_t vars[AI_MAX_VARS] = { 0 };
    AiProgram p = { "x", bom, sizeof bom, estados, 1, vars, NULL, 0, NULL };
    AiMem m;
    AiSense s;
    AiIntent it;
    memset(&s, 0, sizeof s);
    Ai_Reset(&p, &m);
    Ai_Tick(&p, &m, &s, &it);
    confere(m.vars[0] == 7, "a IA boa deveria guardar 7 na variável 0");
    p.code = cortado;
    p.code_size = sizeof cortado;
    Ai_Reset(&p, &m);
    uint32_t ops = Ai_Tick(&p, &m, &s, &it);
    confere(ops == 1 && m.vars[0] == 0, "a IA com o push cortado deveria parar na 1ª instrução sem empilhar");
}

int main(void)
{
    testa_roteiro();
    testa_ia();
    printf("CONFERIDOS %d FALHAS %d\n", conferidos, falhas);
    return falhas;
}
