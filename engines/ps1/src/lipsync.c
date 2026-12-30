/**
 * ==============================================================================
 * PS1 ENGINE - LIP-SYNC DAS FALAS (ver include/lipsync.h)
 * ==============================================================================
 */

/* o ps1_libgte.h (via world_rooms.h) declara NormalClip; a versão inline do psxgte.h conflitaria */
#define _PSXGTE_NO_INLINE_NORMALCLIP 1
#include "lipsync.h"
#include "spu_audio.h"
#include "voz.h"
#include <psxgpu.h>
#include <hwregs_c.h>
#include <string.h>

static const LipSyncEntry *s_entry;
static int s_voice = -1;
static uint32_t s_start, s_hz = 60;
static const CharModel *s_speaker; /* NULL = o primeiro personagem que tem a mandíbula */

void LipSync_Start(const LipSyncEntry *e, int voice) {
    s_entry = e;
    s_voice = voice;
    s_start = (uint32_t)VSync(-1);
    s_hz = GetVideoMode() == MODE_PAL ? 50u : 60u;
    s_speaker = e && e->speaker ? Character_Find(e->speaker) : NULL;
}

void LipSync_OnSound(const char *id, int voice) {
    for (uint32_t i = 0; i < g_LipSyncCount; i++) {
        if (g_LipSync[i].sound_id && strcmp(g_LipSync[i].sound_id, id) == 0) {
            LipSync_Start(&g_LipSync[i], voice);
            return;
        }
    }
}

void LipSync_Stop(void) { s_entry = NULL; }

const LipSyncEntry *LipSync_Active(void) { return s_entry; }

uint32_t LipSync_StepAt(uint32_t elapsed, uint32_t video_hz) {
    return video_hz ? elapsed * LIPSYNC_HZ / video_hz : 0;
}

uint8_t LipSync_Current(void) {
    if (!s_entry) return 0;
    uint32_t elapsed = (uint32_t)VSync(-1) - s_start;
    uint32_t k = LipSync_StepAt(elapsed, s_hz);
    /* a voz da SPU chegou ao fim da amostra (a fala acabou antes da tabela): a boca fecha. O fim é o bit da voz no ENDX
     * (1F801D9Ch, psx-spx "Voice Status": marca o fim e zera quando a voz liga); nos 2 primeiros quadros a SPU ainda está
     * ligando a voz e o bit pode ser o do som anterior. */
    uint32_t endx = (uint32_t)SPU_CHAN_STATUS1 | ((uint32_t)SPU_CHAN_STATUS2 << 16);
    int ended = s_voice >= 0 && elapsed > 2u && (endx & (1u << s_voice));
    if (k >= s_entry->steps || ended) {
        s_entry = NULL;
        return 0;
    }
    return s_entry->table[k];
}

int32_t LipSync_JawQ12(uint8_t step) {
    /* as contas do LipSync.GiroQ12 do Studio (inteiras, na mesma ordem) */
    return (int32_t)(step & LIPSYNC_ABERTURA_MAX) * LIPSYNC_JAW_GRAUS * 4096 / (360 * LIPSYNC_ABERTURA_MAX);
}

/* compara sem diferença de maiúsculas (só as letras sem acento) */
static int same_name(const char *a, const char *b) {
    for (; *a && *b; a++, b++) {
        char x = (*a >= 'A' && *a <= 'Z') ? (char)(*a + 32) : *a, y = (*b >= 'A' && *b <= 'Z') ? (char)(*b + 32) : *b;
        if (x != y) return 0;
    }
    return *a == *b;
}

int LipSync_JawPart(const CharModel *model) {
    static const char *const names[] = { "Mand\xc3\xad" "bula", "Mandibula", "Queixo", "Boca", "Jaw" };
    if (!model || !model->parts) return -1;
    for (uint32_t p = 0; p < model->part_count; p++) {
        const char *n = model->parts[p].name;
        if (!n) continue;
        for (uint32_t k = 0; k < sizeof(names) / sizeof(names[0]); k++) {
            if (same_name(n, names[k])) return (int)p;
        }
    }
    return -1;
}

int32_t LipSync_JawFor(const CharModel *model) {
    if (!s_entry) return Voz_MandibulaFor(model); /* sem fala gravada: a voz por fonema do NPC (Bloco 3) */
    if (!model) return 0;
    if (s_speaker) {
        if (model != s_speaker) return 0;
    } else {
        /* sem o personagem de quem fala: o primeiro do jogo que tem a mandíbula */
        const CharModel *first = NULL;
        for (uint32_t i = 0; i < g_CharacterCount && !first; i++) {
            if (LipSync_JawPart(&g_Characters[i]) >= 0) first = &g_Characters[i];
        }
        if (model != first) return 0;
    }
    return LipSync_JawQ12(LipSync_Current());
}

void LipSync_ApplyJaw(MATRIX *pose, int32_t giro_q12) {
    if (giro_q12 == 0) return;
    /* pose · Rx(-giro): só as colunas 1 e 2 mudam; a posição (a junta da peça) fica */
    int32_t s = isin((int)-giro_q12), c = icos((int)-giro_q12);
    for (int i = 0; i < 3; i++) {
        int32_t a = pose->m[i][1], b = pose->m[i][2];
        pose->m[i][1] = (int16_t)((a * c + b * s) >> 12);
        pose->m[i][2] = (int16_t)((b * c - a * s) >> 12);
    }
}
