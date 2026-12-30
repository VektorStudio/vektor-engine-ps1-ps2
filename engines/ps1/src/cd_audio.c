/**
 * ==============================================================================
 * PS1 ENGINE - REPRODUÇÃO DE MÚSICA RED BOOK (CD-DA / XA) (CAPÍTULO 3 - SDD)
 * ==============================================================================
 * Implementação do controlador de áudio Red Book para o leitor de CD do PS1.
 * Hardware Target: Sony PlayStation 1 (MIPS R3000A / PSn00bSDK).
 *
 * Paridade de Silício e Regras:
 * - Faixa localizada por CdlGetTD; reprodução por CdlSetloc + CdlPlay sem parâmetro (DT-54).
 * - Repetição no fim da faixa por CdlModeAP + CdlDataEnd (DT-55).
 * - Posicionamento em faixa de áudio por CdlSeekP (CdlSeekL só funciona em setores de dados, psxcd.h).
 * - Saída de áudio CD mixada no hardware de som da SPU.
 * - Cálculo de fade estritamente em ponto fixo e inteiros de 32-bit (ZERO FLOAT).
 * - Zero alocações dinâmicas no gameplay loop.
 * ==============================================================================
 */

#include "cd_audio.h"
#include "options.h"
#include <stdio.h>
#include <string.h>

#include <psxcd.h>
#include <psxspu.h>

/* Contexto estático e determinístico do driver */
static CdAudioContext s_Context;
/* marcado pelo callback de CdlDataEnd (contexto de IRQ); tratado em CDAudio_Update */
static volatile uint8_t s_TrackEnded;

static inline uint8_t bcd_encode(uint8_t val) {
    return (uint8_t)(((val / 10) << 4) | (val % 10));
}

static inline int bcd_decode(uint8_t v) {
    return (v >> 4) * 10 + (v & 15);
}

/* Envia um comando e espera a resposta; false se o leitor estava ocupado ou respondeu com erro (INT5) */
static bool cd_command(CdlCommand cmd, const void *param, uint8_t *result) {
    if (CdControl(cmd, param, result) != 1) return false;
    return CdSync(0, NULL) == CdlComplete;
}

/* INT4: fim da faixa (modo AP) ou do disco. Roda na IRQ: só marca (CdControl não pode ser usado aqui). */
static void cd_audio_data_end(CdlIntrResult irq, uint8_t *result) {
    (void)result;
    if (irq == CdlDataEnd) s_TrackEnded = 1;
}

bool CDAudio_GetTrackRange(uint8_t track_num, int *start_lba, int *end_lba) {
    uint8_t t, res[4] = {0};
    if (track_num < CD_AUDIO_MIN_TRACK || track_num > CD_AUDIO_MAX_TRACK) return false;
    t = bcd_encode(track_num);
    if (!cd_command(CdlGetTD, &t, res)) return false;
    CdlLOC loc = { res[1], res[2], 0, 0 };
    int start = CdPosToInt(&loc);
    /* fim = INDEX 01 da próxima faixa (inclui o pregap dela); na última, CdlGetTD(0) = fim do disco */
    t = bcd_encode((uint8_t)(track_num + 1));
    if (track_num == CD_AUDIO_MAX_TRACK || !cd_command(CdlGetTD, &t, res)) {
        t = 0;
        if (!cd_command(CdlGetTD, &t, res)) return false;
    }
    CdlLOC end = { res[1], res[2], 0, 0 };
    if (start_lba) *start_lba = start;
    if (end_lba) *end_lba = CdPosToInt(&end);
    return true;
}

static bool cd_play_from(const uint8_t loc_bcd[3]) {
    uint8_t mode = CdlModeDA | CdlModeAP;
    CdlLOC loc = { loc_bcd[0], loc_bcd[1], loc_bcd[2], 0 };
    if (!cd_command(CdlSetmode, &mode, NULL)) return false;
    if (!cd_command(CdlSetloc, &loc, NULL)) return false;
    s_TrackEnded = 0;
    return CdControl(CdlPlay, NULL, NULL) == 1; /* sem parâmetro: toca a partir do Setloc (DT-54) */
}

static inline int16_t clamp_volume(int32_t vol) {
    if (vol < 0) return 0;
    if (vol > CD_AUDIO_MAX_VOLUME) return CD_AUDIO_MAX_VOLUME;
    return (int16_t)vol;
}

/* DT-333 (23/10): o "ducking" (a música mais baixa nas falas das cenas): % do volume de agora, que anda até o pedido em
 * ~0,25 s (7 por quadro) para não estalar; vale para o CD-DA e o XA (os dois passam pelo volume do CD na SPU) */
static int32_t s_duck = 100, s_duck_alvo = 100;

static void CDAudio_ApplyHardwareVolume(int16_t vol_l, int16_t vol_r) {
    s_Context.vol_left = clamp_volume(vol_l);
    s_Context.vol_right = clamp_volume(vol_r);
#ifdef __mips__
    /* o volume da música (Opções) e o ducking só no hardware: o contexto guarda o volume pedido (fades e trocas de faixa) */
    SpuSetCommonCDVolume((int16_t)(Options_ScaleMusic(s_Context.vol_left) * s_duck / 100),
                         (int16_t)(Options_ScaleMusic(s_Context.vol_right) * s_duck / 100));
#endif
}

void CDAudio_SetDuck(uint32_t percent) { s_duck_alvo = percent > 100u ? 100 : (int32_t)percent; }
uint32_t CDAudio_Duck(void) { return (uint32_t)s_duck; }

void CDAudio_RefreshVolume(void) {
    CDAudio_ApplyHardwareVolume(s_Context.vol_left, s_Context.vol_right);
}

bool CDAudio_Init(void) {
    memset(&s_Context, 0, sizeof(CdAudioContext));
    s_Context.state = CD_AUDIO_STOPPED;
    s_Context.current_track = 0;
    s_Context.initialized = true;
    s_Context.loop = true;
    s_TrackEnded = 0;
    CdAutoPauseCallback(cd_audio_data_end);
    CDAudio_ApplyHardwareVolume(CD_AUDIO_DEFAULT_VOLUME, CD_AUDIO_DEFAULT_VOLUME);
    return true;
}

void CDAudio_SetLoop(bool loop) {
    s_Context.loop = loop;
}

bool CDAudio_GetPosition(uint8_t *track_bcd, uint8_t *index_bcd, int *track_sectors, int *abs_lba) {
    static CdlLOCINFOP info;
    if (!cd_command(CdlGetlocP, NULL, (uint8_t *)&info)) return false;
    if (track_bcd) *track_bcd = info.track;
    if (index_bcd) *index_bcd = info.index;
    if (track_sectors) {
        *track_sectors = (bcd_decode(info.track_minute) * 60 + bcd_decode(info.track_second)) * 75 +
                         bcd_decode(info.track_sector);
    }
    if (abs_lba) {
        CdlLOC loc = { info.minute, info.second, info.sector, 0 };
        *abs_lba = CdPosToInt(&loc);
    }
    return true;
}

bool CDAudio_PlayFromLba(int lba) {
    CdlLOC loc;
    CdIntToPos(lba, &loc);
    uint8_t bcd[3] = { loc.minute, loc.second, loc.sector };
    if (!cd_play_from(bcd)) return false;
    s_Context.state = CD_AUDIO_PLAYING;
    return true;
}

bool CDAudio_PlayTrack(uint8_t track_num) {
    uint8_t t, res[4] = {0};
    if (track_num < CD_AUDIO_MIN_TRACK || track_num > CD_AUDIO_MAX_TRACK) {
        return false;
    }
    /* DT-54: início da faixa pelo TOC (CdlGetTD devolve m:s em BCD; a faixa 1 é a de dados) */
    t = bcd_encode(track_num);
    if (!cd_command(CdlGetTD, &t, res)) {
        printf("PS1ENGINE:CDDA faixa %u ausente no disco\n", (unsigned)track_num);
        return false;
    }
    s_Context.start_loc[0] = res[1];
    s_Context.start_loc[1] = res[2];
    s_Context.start_loc[2] = 0;
    if (!cd_play_from(s_Context.start_loc)) {
        return false;
    }
    s_Context.current_track = track_num;
    s_Context.state = CD_AUDIO_PLAYING;
    s_Context.fade.active = false;
    return true;
}

bool CDAudio_Stop(void) {
    s_TrackEnded = 0;
    CdControl(CdlStop, 0, 0);
    s_Context.state = CD_AUDIO_STOPPED;
    s_Context.current_track = 0;
    s_Context.fade.active = false;
    return true;
}

void CDAudio_CutForRead(void) {
    s_TrackEnded = 0;
    s_Context.fade.active = false;
    if (s_Context.state != CD_AUDIO_STOPPED) s_Context.state = CD_AUDIO_PAUSED;
}

bool CDAudio_Pause(void) {
    if (s_Context.state != CD_AUDIO_PLAYING && s_Context.state != CD_AUDIO_FADING_IN) {
        return false;
    }
    CdControl(CdlPause, 0, 0);
    s_Context.state = CD_AUDIO_PAUSED;
    return true;
}

bool CDAudio_Resume(void) {
    if (s_Context.state != CD_AUDIO_PAUSED) {
        return false;
    }
    /* sem parâmetro: continua da posição atual (psx-spx, Play) */
    if (CdControl(CdlPlay, 0, 0) != 1) return false;
    s_Context.state = CD_AUDIO_PLAYING;
    return true;
}

bool CDAudio_Seek(uint8_t track_num) {
    int start;
    CdlLOC loc;
    if (!CDAudio_GetTrackRange(track_num, &start, NULL)) {
        return false;
    }
    CdIntToPos(start, &loc);
    /* CdlSeekP: o SeekL lê cabeçalhos de setor de dados e não funciona em CD-DA (psxcd.h) */
    if (CdControl(CdlSeekP, &loc, 0) != 1) return false;
    s_Context.current_track = track_num;
    s_Context.state = CD_AUDIO_SEEKING;
    return true;
}

void CDAudio_SetVolume(int16_t vol_left, int16_t vol_right) {
    s_Context.fade.active = false;
    CDAudio_ApplyHardwareVolume(vol_left, vol_right);
}

void CDAudio_FadeOut(int duration_frames) {
    int frames = duration_frames > 0 ? duration_frames : 1;
    s_Context.fade.start_vol_l = s_Context.vol_left;
    s_Context.fade.start_vol_r = s_Context.vol_right;
    s_Context.fade.target_vol_l = 0;
    s_Context.fade.target_vol_r = 0;
    s_Context.fade.fade_step = 0;
    s_Context.fade.fade_total = (int16_t)frames;
    s_Context.fade.next_track = 0;
    s_Context.fade.next_fade_in_frames = 0;
    s_Context.fade.active = true;
    s_Context.state = CD_AUDIO_FADING_OUT;
}

void CDAudio_FadeIn(uint8_t track_num, int duration_frames, int16_t target_vol_l, int16_t target_vol_r) {
    int frames = duration_frames > 0 ? duration_frames : 1;
    if (track_num >= CD_AUDIO_MIN_TRACK && track_num <= CD_AUDIO_MAX_TRACK) {
        CDAudio_PlayTrack(track_num);
    }
    CDAudio_ApplyHardwareVolume(0, 0);
    s_Context.fade.start_vol_l = 0;
    s_Context.fade.start_vol_r = 0;
    s_Context.fade.target_vol_l = clamp_volume(target_vol_l);
    s_Context.fade.target_vol_r = clamp_volume(target_vol_r);
    s_Context.fade.fade_step = 0;
    s_Context.fade.fade_total = (int16_t)frames;
    s_Context.fade.next_track = 0;
    s_Context.fade.active = true;
    s_Context.state = CD_AUDIO_FADING_IN;
}

static int16_t s_next_volume = CD_AUDIO_DEFAULT_VOLUME; /* volume de chegada do fade cruzado */

void CDAudio_CrossFade(uint8_t next_track, int fade_out_frames, int fade_in_frames) {
    CDAudio_CrossFadeVol(next_track, fade_out_frames, fade_in_frames, CD_AUDIO_DEFAULT_VOLUME);
}

void CDAudio_CrossFadeVol(uint8_t next_track, int fade_out_frames, int fade_in_frames, int16_t volume) {
    CDAudio_FadeOut(fade_out_frames);
    s_Context.fade.next_track = next_track;
    s_Context.fade.next_fade_in_frames = (int16_t)(fade_in_frames > 0 ? fade_in_frames : 1);
    s_next_volume = volume;
}

static void CDAudio_StepFade(void) {
    int32_t step = s_Context.fade.fade_step;
    int32_t total = s_Context.fade.fade_total;
    int32_t delta_l = s_Context.fade.target_vol_l - s_Context.fade.start_vol_l;
    int32_t delta_r = s_Context.fade.target_vol_r - s_Context.fade.start_vol_r;
    int16_t cur_l = (int16_t)(s_Context.fade.start_vol_l + (delta_l * step) / total);
    int16_t cur_r = (int16_t)(s_Context.fade.start_vol_r + (delta_r * step) / total);
    CDAudio_ApplyHardwareVolume(cur_l, cur_r);
}

static void CDAudio_FinishFade(void) {
    CDAudio_ApplyHardwareVolume(s_Context.fade.target_vol_l, s_Context.fade.target_vol_r);
    if (s_Context.state == CD_AUDIO_FADING_OUT) {
        if (s_Context.fade.next_track > 0) {
            uint8_t nxt = s_Context.fade.next_track;
            int16_t nxt_frames = s_Context.fade.next_fade_in_frames;
            CDAudio_FadeIn(nxt, nxt_frames, s_next_volume, s_next_volume);
        } else {
            CDAudio_Stop();
        }
    } else if (s_Context.state == CD_AUDIO_FADING_IN) {
        s_Context.state = CD_AUDIO_PLAYING;
        s_Context.fade.active = false;
    }
}

void CDAudio_Update(void) {
    /* DT-55: a faixa acabou (CdlDataEnd no modo AP). Só recomeça se o leitor ainda está no modo de música
     * (CdlModeDA): um CdRead troca o modo, e um INT4 vindo de leitura de dados não deve virar música. */
    if (s_TrackEnded) {
        bool playing = s_Context.state == CD_AUDIO_PLAYING || s_Context.state == CD_AUDIO_FADING_IN;
        if (!(s_Context.loop && playing && (CdMode() & CdlModeDA))) {
            s_TrackEnded = 0;
        } else if (cd_play_from(s_Context.start_loc)) {
            s_Context.repeat_count++;
        }
        /* se o leitor estava ocupado, s_TrackEnded continua marcado e tenta no próximo quadro */
    }
    if (!s_Context.fade.active) {
        return;
    }
    s_Context.fade.fade_step++;
    if (s_Context.fade.fade_step >= s_Context.fade.fade_total) {
        CDAudio_FinishFade();
    } else {
        CDAudio_StepFade();
    }
}

void CDAudio_UpdateFade(void) {
    CDAudio_Update();
    if (s_duck != s_duck_alvo) {
        int32_t d = s_duck_alvo - s_duck;
        s_duck += d > 7 ? 7 : (d < -7 ? -7 : d);
        CDAudio_RefreshVolume();
    }
}

CdAudioState CDAudio_GetState(void) {
    return s_Context.state;
}

uint8_t CDAudio_GetCurrentTrack(void) {
    return s_Context.current_track;
}

void CDAudio_GetVolume(int16_t *out_left, int16_t *out_right) {
    if (out_left)  *out_left  = s_Context.vol_left;
    if (out_right) *out_right = s_Context.vol_right;
}

const CdAudioContext* CDAudio_GetContext(void) {
    return &s_Context;
}
