/*
 * OPÇÕES DO JOGADOR (ver include/options.h).
 */
#include <stdio.h>
#include <psxcd.h>
#include <psxgpu.h>
#include "options.h"
#include "lang.h"
#include "vibra.h"
#include "game_flow.h"
#include "cd_audio.h"
#include "screen.h"

#if SCREEN_WIDTH_COUNT > 1
static const int16_t s_widths[SCREEN_WIDTH_COUNT] = SCREEN_WIDTHS;
#endif

int16_t Options_ScreenWidth(void) {
#if SCREEN_WIDTH_COUNT > 1
    return s_widths[g_Options.width < SCREEN_WIDTH_COUNT ? g_Options.width : 0];
#else
    return (int16_t)SCREEN_W;
#endif
}

Options g_Options;

void Options_Clamp(Options *o) {
    if (o->brightness < -4) o->brightness = -4;
    if (o->brightness > 4) o->brightness = 4;
    if (o->music > 10) o->music = 10;
    if (o->sfx > 10) o->sfx = 10;
    o->mono = o->mono ? 1 : 0;
    if (o->difficulty > 2) o->difficulty = 1;
    if (o->text_speed > 3) o->text_speed = 1;
    o->auto_aim = o->auto_aim ? 1 : 0;
    if (o->width >= SCREEN_WIDTH_COUNT) o->width = 0;
}

void Options_Reset(void) {
    g_Options.brightness = g_GameFlow.opt_brightness;
    g_Options.music = g_GameFlow.opt_music;
    g_Options.sfx = g_GameFlow.opt_sfx;
    g_Options.mono = g_GameFlow.opt_mono;
    g_Options.difficulty = g_GameFlow.opt_difficulty;
    g_Options.text_speed = g_GameFlow.opt_text_speed;
    g_Options.auto_aim = g_GameFlow.opt_auto_aim;
    g_Options.width = 0; /* a largura do roteiro */
    Options_Clamp(&g_Options);
}

void Options_Apply(void) {
    Options_Clamp(&g_Options);
    CDAudio_RefreshVolume(); /* o volume do CD passa pelo Options_ScaleMusic */
#ifdef __mips__
    /* CD → SPU (psxcd.h, CdlATV): 128 = 100%. Estéreo: cada lado no seu; mono: cada lado recebe metade dos dois */
    CdlATV atv;
    if (g_Options.mono) {
        atv.val0 = 64; atv.val1 = 64; atv.val2 = 64; atv.val3 = 64;
    } else {
        atv.val0 = 128; atv.val1 = 0; atv.val2 = 128; atv.val3 = 0;
    }
    CdMix(&atv);
#endif
#if SCREEN_WIDTH_COUNT > 1
    Screen_ApplyWidth(Options_ScreenWidth());
#endif
}

void Options_ScaleVoice(int16_t *left, int16_t *right) {
    int32_t l = *left, r = *right;
    if (g_Options.mono) l = r = (l + r) / 2;
    *left = (int16_t)(l * g_Options.sfx / 10);
    *right = (int16_t)(r * g_Options.sfx / 10);
}

int16_t Options_ScaleMusic(int16_t vol) {
    return (int16_t)((int32_t)vol * g_Options.music / 10);
}

int32_t Options_ScaleDamage(int32_t amount) {
    static const int32_t pct[3] = { 50, 100, 200 };
    if (amount <= 0) return amount;
    int32_t a = amount * pct[g_Options.difficulty > 2 ? 1 : g_Options.difficulty] / 100;
    return a < 1 ? 1 : a;
}

uint32_t Options_VisibleChars(uint32_t ms) {
    static const uint32_t cps[3] = { 15, 30, 60 }; /* letras por segundo */
    if (g_Options.text_speed >= 3) return 0xFFFFFFFFu;
    return ms * cps[g_Options.text_speed] / 1000u;
}

uint32_t Options_BuildBrightness(int8_t brightness, uint32_t *ot0, uint8_t *prims, uint32_t room, int16_t w, int16_t h) {
    uint32_t need = sizeof(DR_TPAGE) * 2 + sizeof(TILE);
    if (brightness == 0 || room < need) return 0;
    int32_t k = (brightness < 0 ? -brightness : brightness) * 8;
    DR_TPAGE *set = (DR_TPAGE *)prims;
    TILE *t = (TILE *)(prims + sizeof(DR_TPAGE));
    DR_TPAGE *back = (DR_TPAGE *)(prims + sizeof(DR_TPAGE) + sizeof(TILE));
    /* mistura da GPU: 1 = fundo + cor (mais claro), 2 = fundo − cor (mais escuro) */
    setDrawTPage(set, 0, 0, getTPage(0, brightness > 0 ? 1 : 2, 0, 0));
    setTile(t);
    setSemiTrans(t, 1);
    setRGB0(t, k, k, k);
    setXY0(t, 0, 0);
    setWH(t, w, h);
    setDrawTPage(back, 0, 0, getTPage(0, 0, 0, 0)); /* volta à mistura padrão (metade de cada) */
    /* addPrim põe na frente: a ordem de execução fica set, TILE, back */
    addPrim(ot0, back);
    addPrim(ot0, t);
    addPrim(ot0, set);
    return need;
}

const char *Options_ItemName(uint32_t item) {
    static const char *const names[OPT_ITEM_COUNT] = {
        "BRILHO", "MUSICA", "EFEITOS", "SOM", "DIFICULDADE", "TEXTO", "MIRA AUTOMATICA", "CARTAO DE MEMORIA", "RESOLUCAO", "BOTOES", "IDIOMA", "VIBRACAO",
    };
    return item < OPT_ITEM_COUNT ? Lang_Text(names[item]) : "?";
}

void Options_ItemValue(uint32_t item, char *out, uint32_t size) {
    static const char *const diff[3] = { "FACIL", "NORMAL", "DIFICIL" };
    static const char *const speed[4] = { "LENTO", "NORMAL", "RAPIDO", "NA HORA" };
    switch (item) {
    case 0: snprintf(out, size, "%+d", (int)g_Options.brightness); break;
    case 1: snprintf(out, size, "%u/10", (unsigned)g_Options.music); break;
    case 2: snprintf(out, size, "%u/10", (unsigned)g_Options.sfx); break;
    case 3: snprintf(out, size, "%s", Lang_Text(g_Options.mono ? "MONO" : "ESTEREO")); break;
    case 4: snprintf(out, size, "%s", Lang_Text(diff[g_Options.difficulty % 3u])); break;
    case 5: snprintf(out, size, "%s", Lang_Text(speed[g_Options.text_speed & 3u])); break;
    case 6: snprintf(out, size, "%s", Lang_Text(g_Options.auto_aim ? "LIGADA" : "DESLIGADA")); break;
    case 8: snprintf(out, size, "%dx%d", (int)Options_ScreenWidth(), (int)SCREEN_H); break;
    case 10: snprintf(out, size, "%s", g_Lang == LANG_EN ? "ENGLISH" : "PORTUGUES"); break;
    case 11: snprintf(out, size, "%s", Lang_Text(Vibra_Ligada() ? "LIGADA" : "DESLIGADA")); break;
    default: snprintf(out, size, "%s", "[X]"); break;
    }
}

bool Options_Change(uint32_t item, int32_t dir) {
    Options before = g_Options;
    switch (item) {
    case 0: g_Options.brightness = (int8_t)(g_Options.brightness + dir); break;
    case 1: g_Options.music = (uint8_t)((int32_t)g_Options.music + dir < 0 ? 0 : g_Options.music + dir); break;
    case 2: g_Options.sfx = (uint8_t)((int32_t)g_Options.sfx + dir < 0 ? 0 : g_Options.sfx + dir); break;
    case 3: g_Options.mono ^= 1u; break;
    case 4: g_Options.difficulty = (uint8_t)(((int32_t)g_Options.difficulty + dir + 3) % 3); break;
    case 5: g_Options.text_speed = (uint8_t)(((int32_t)g_Options.text_speed + dir + 4) % 4); break;
    case 6: g_Options.auto_aim ^= 1u; break;
    case 8: g_Options.width = (uint8_t)(((int32_t)g_Options.width + dir + (int32_t)SCREEN_WIDTH_COUNT) % (int32_t)SCREEN_WIDTH_COUNT); break;
    case 10:
        /* E3: o idioma fica fora do g_Options (o bloco das opções no cartão não muda de tamanho): vai no bloco das
         * preferências (memcard.c) */
        if (g_LangEnCount == 0u) return false;
        g_Lang = g_Lang == LANG_EN ? LANG_PT : LANG_EN;
        return true;
    case 11:
        /* C1: também no bloco das preferências; ao ligar, um tremor curto para o jogador sentir */
        Vibra_Ligar(!Vibra_Ligada());
        Vibra_Pulso(160, 250, true);
        return true;
    default: return false;
    }
    Options_Clamp(&g_Options);
    bool changed = before.brightness != g_Options.brightness || before.music != g_Options.music || before.sfx != g_Options.sfx ||
                   before.mono != g_Options.mono || before.difficulty != g_Options.difficulty ||
                   before.text_speed != g_Options.text_speed || before.auto_aim != g_Options.auto_aim || before.width != g_Options.width;
    if (changed) Options_Apply();
    return changed;
}
