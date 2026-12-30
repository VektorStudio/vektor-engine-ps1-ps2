/* projects/MeuJogoPS1/src/music.c — músicas, música dinâmica e sustos (ver music.h). */
#include "music.h"
#include "vibra.h"
#include "screen_config.h"
#include <stdio.h>
#include <psxgpu.h>
#include "cd_audio.h"
#include "cd_stream.h"
#include "scene_manager.h"
#include "sound_bank.h"
#include "screen_fx.h"
#include <psxcd.h>

#define MUSIC_FADE_FRAMES 30   /* ~0,5 s de fade ao trocar de faixa */
#define SCARE_MAX 32

/* ---------------------------------------------------------------- músicas */

static uint8_t s_want;          /* faixa pedida (0 = silêncio) */
static uint32_t s_want_vol = 100; /* volume pedido (%) */
static uint32_t s_start_vbl;     /* quando a música pedida começou (a retomada calcula o ponto pelo tempo) */
static bool s_interrupted;       /* uma leitura de dados parou a música */
static uint32_t s_busy_vbl;      /* a última leitura */

static uint32_t video_hz(void) { return GetVideoMode() == MODE_PAL ? 50u : 60u; }

/* ---------------------------------------------------------------- XA */

static const char *s_xa_file;     /* arquivo localizado (CdSearchFile) */
static int s_xa_lba = -1;
static int s_xa_chan = -1;
static bool s_xa_on;

static bool xa_locate(const char *file) {
    if (file == s_xa_file && s_xa_lba >= 0) return true;
    uint32_t ilba, isize;
    if (CdIndex_Find(file, &ilba, &isize)) {
        s_xa_file = file; /* DT-418: pelo índice do disco */
        s_xa_lba = (int)ilba;
        return true;
    }
    CdlFILE f;
    if (!CdSearchFile(&f, file)) {
        printf("PS1ENGINE:MUSIC XA %s ausente\n", file);
        return false;
    }
    s_xa_file = file;
    s_xa_lba = CdPosToInt(&f.pos);
    return true;
}

static void xa_filter(int channel) {
    CdlFILTER flt = { 1, (uint8_t)channel, 0 }; /* arquivo 1 (XaMusic.FileNumber), canal da música */
    CdControlB(CdlSetfilter, &flt, 0);
    s_xa_chan = channel;
}

/* começa a ler o arquivo no setor offset (múltiplo de 8: o começo de um grupo de canais) */
static void xa_read_from(uint32_t offset) {
    CdlLOC loc;
    CdIntToPos(s_xa_lba + (int)(offset & ~7u), &loc);
    uint8_t mode = CdlModeRT | CdlModeSF | CdlModeSpeed;
    CdControlB(CdlSetmode, &mode, 0);
    xa_filter(s_xa_chan);
    /* esperando a resposta: logo depois de uma pausa o leitor pode recusar o comando; tenta de novo */
    for (int tries = 0; tries < 3; tries++) {
        if (CdControlB(CdlReadS, &loc, 0) == 1) break;
        VSync(0);
    }
    s_xa_on = true;
}

static void xa_stop(void) {
    if (!s_xa_on) return;
    CdControlB(CdlPause, 0, 0);
    uint8_t mode = CdlModeSpeed;
    CdControlB(CdlSetmode, &mode, 0);
    s_xa_on = false;
}

/* setores do arquivo lidos desde o começo da música (150 por segundo em velocidade dupla) */
static uint32_t xa_elapsed(void) { return ((uint32_t)VSync(-1) - s_start_vbl) * 150u / video_hz(); }
static bool s_chasing;
static uint32_t s_calm_ms;

const MusicTrack *Music_Find(uint8_t cd_track) {
    for (uint32_t i = 0; i < g_MusicTrackCount; i++) {
        if (g_MusicTracks[i].cd_track == cd_track) return &g_MusicTracks[i];
    }
    return NULL;
}

static int16_t cd_volume(uint32_t percent) {
    uint32_t v = (uint32_t)CD_AUDIO_DEFAULT_VOLUME * percent / 100u;
    return (int16_t)(v > 0x7FFFu ? 0x7FFFu : v);
}

static void xa_play(const MusicTrack *t, uint32_t volume_percent) {
    CDAudio_SetVolume(cd_volume(volume_percent), cd_volume(volume_percent));
    if (s_xa_on && !s_interrupted && t->xa_file == s_xa_file) {
        /* o mesmo arquivo: só troca o canal (na hora, no mesmo ponto do tempo) */
        if (t->xa_channel != s_xa_chan) xa_filter(t->xa_channel);
        return;
    }
    if (CDAudio_GetCurrentTrack() != 0) CDAudio_Stop(); /* trocando de CD-DA para XA */
    if (!xa_locate(t->xa_file)) return;
    s_xa_chan = t->xa_channel;
    s_start_vbl = (uint32_t)VSync(-1);
    s_interrupted = false;
    xa_read_from(0);
}

void Music_PlayTrackVol(uint8_t cd_track, uint32_t volume_percent) {
    const MusicTrack *xt = cd_track ? Music_Find(cd_track) : NULL;
    if (g_MusicXa && (xt || cd_track == 0)) {
        if (cd_track == 0) {
            xa_stop();
            s_want = 0;
            return;
        }
        if (cd_track == s_want && s_xa_on && !s_interrupted && volume_percent == s_want_vol) return;
        s_want = cd_track;
        s_want_vol = volume_percent;
        xa_play(xt, volume_percent);
        return;
    }
    bool same = cd_track == s_want && (cd_track == 0 || CDAudio_GetCurrentTrack() == cd_track);
    if (same) {
        /* a mesma faixa em outra sala: só o volume muda */
        if (cd_track && volume_percent != s_want_vol) CDAudio_SetVolume(cd_volume(volume_percent), cd_volume(volume_percent));
        s_want_vol = volume_percent;
        return;
    }
    s_want = cd_track;
    s_want_vol = volume_percent;
    s_start_vbl = (uint32_t)VSync(-1);
    s_interrupted = false;
    if (cd_track == 0) {
        if (CDAudio_GetCurrentTrack() != 0) CDAudio_FadeOut(MUSIC_FADE_FRAMES);
        return;
    }
    const MusicTrack *t = Music_Find(cd_track);
    int16_t vol = cd_volume(volume_percent);
    CDAudio_SetLoop(t ? t->loop != 0 : true);
    if (CDAudio_GetCurrentTrack() != 0) CDAudio_CrossFadeVol(cd_track, MUSIC_FADE_FRAMES / 2, MUSIC_FADE_FRAMES / 2, vol);
    else CDAudio_FadeIn(cd_track, MUSIC_FADE_FRAMES, vol, vol);
}

void Music_PlayTrack(uint8_t cd_track) { Music_PlayTrackVol(cd_track, 100u); }

void Music_Restart(uint8_t cd_track) {
    /* para de verdade e esquece o estado: sem isso, um CdlStop de fora deixava o módulo achando que o XA tocava
     * (só trocava o filtro com o leitor parado) e a mesma faixa não religava */
    xa_stop();
    if (CDAudio_GetCurrentTrack() != 0) CDAudio_Stop();
    s_xa_on = false;
    s_want = 0;
    s_interrupted = false;
    Music_PlayTrack(cd_track);
}

static int s_busy_pos = -1;      /* posição real do leitor (setor) quando a 1ª leitura parou a música */
static uint32_t s_busy_first_vbl; /* e quando */

void Music_CdBusy(void) {
    if (s_want == 0) return;
    if (!s_interrupted) {
        /* o ponto onde a música está de verdade (o leitor pode ter levado um tempo procurando quando ela começou) */
        s_busy_pos = Music_DrivePosition();
        s_busy_first_vbl = (uint32_t)VSync(-1);
    }
    s_interrupted = true;
    s_busy_vbl = (uint32_t)VSync(-1);
    s_xa_on = false; /* o modo de leitura de dados desliga o XA */
}

bool Music_Interrupted(void) { return s_interrupted; }

int Music_DrivePosition(void) {
    uint8_t trk = 0, idx = 0;
    int rel = 0, abs = -1;
    CDAudio_GetPosition(&trk, &idx, &rel, &abs);
    return abs;
}

/* retoma do ponto onde a música estaria agora (sem voltar ao começo) */
static void music_resume(void) {
    const MusicTrack *t = Music_Find(s_want);
    if (!t) return;
    s_interrupted = false;
    uint32_t now = (uint32_t)VSync(-1), hz = video_hz();
    if (g_MusicXa && t->xa_file) {
        if (!xa_locate(t->xa_file)) return;
        /* onde estava de verdade + o tempo parado (150 setores/s); sem a posição, pelo relógio da música */
        uint32_t at = s_busy_pos >= s_xa_lba && s_busy_pos < s_xa_lba + (int)t->sectors
                          ? (uint32_t)(s_busy_pos - s_xa_lba) + (now - s_busy_first_vbl) * 150u / hz
                          : xa_elapsed();
        if (t->sectors) at %= t->sectors;
        s_start_vbl = now - at * hz / 150u; /* o relógio da música acompanha (repetição no fim do arquivo) */
        s_xa_chan = t->xa_channel;
        CDAudio_SetVolume(cd_volume(s_want_vol), cd_volume(s_want_vol));
        xa_read_from(at);
        printf("PS1ENGINE:MUSIC retomada XA no setor %u\n", (unsigned)at);
        return;
    }
    int start = 0, end = 0;
    if (!CDAudio_GetTrackRange(s_want, &start, &end) || end - start <= 225) return;
    uint32_t len = (uint32_t)(end - start - 225); /* sem o pregap da faixa seguinte */
    /* onde estava de verdade + o tempo parado (75 setores/s); sem a posição, pelo relógio da música */
    uint32_t at = s_busy_pos >= start && s_busy_pos < end
                      ? (uint32_t)(s_busy_pos - start) + (now - s_busy_first_vbl) * 75u / hz
                      : (now - s_start_vbl) * 75u / hz;
    at %= len;
    CDAudio_SetLoop(t->loop != 0);
    CDAudio_PlayTrack(s_want);
    CDAudio_PlayFromLba(start + (int)at);
    CDAudio_SetVolume(cd_volume(s_want_vol), cd_volume(s_want_vol));
    printf("PS1ENGINE:MUSIC retomada CD-DA faixa %u no setor %u\n", (unsigned)s_want, (unsigned)at);
}

void Music_Tick(void) {
    if (s_want == 0) return;
    uint32_t now = (uint32_t)VSync(-1);
    if (s_interrupted) {
        /* meio segundo sem leitura nova (o carregamento por distância lê em pedaços); H2: nunca no meio de uma troca de
         * sala (a leitura começa na porta e as texturas da sala nova ainda vêm do CD) */
        if (!CdStream_IsBusy() && now - s_busy_vbl > video_hz() / 2u && SceneManager_GetTransitionState() == TRANSITION_STATE_IDLE)
            music_resume();
        return;
    }
    const MusicTrack *t = Music_Find(s_want);
    if (g_MusicXa && s_xa_on && t) {
        uint32_t el = xa_elapsed();
        if (!t->loop && el * 1000u / 150u > (uint32_t)t->seconds * 1000u) {
            xa_stop(); /* música sem repetição acabou */
        } else if (el >= t->sectors) {
            s_start_vbl = now; /* fim do arquivo: recomeça (as mais curtas já repetem dentro dele) */
            xa_read_from(0);
        }
    }
}

uint8_t Music_UseTrack(int use) {
    return use >= 0 && use < MUSIC_USE_COUNT ? g_MusicUse[use] : 0;
}

uint8_t Music_RoomTrack(const RoomDefinition *room) {
    if (!room) return 0;
    if (g_MusicTrackCount == 0) return room->cdda_track; /* projeto sem music.json: o campo antigo da sala */
    for (uint32_t i = 0; i < g_RoomMusicCount; i++) {
        if (g_RoomMusic[i].room == room->id) return g_RoomMusic[i].cd_track;
    }
    return 0;
}

uint32_t Music_RoomVolume(const RoomDefinition *room) {
    if (!room || g_MusicTrackCount == 0) return 100u;
    for (uint32_t i = 0; i < g_RoomMusicCount; i++) {
        if (g_RoomMusic[i].room == room->id) return g_RoomMusic[i].volume;
    }
    return 100u;
}

/* G1: a sala da música de agora e se a variante tensa está tocando */
static const RoomDefinition *s_music_room;
static bool s_tense_on;

uint8_t Music_RoomTenseTrack(const RoomDefinition *room) {
    if (!room) return 0;
    for (uint32_t i = 0; i < g_RoomMusicCount; i++) {
        if (g_RoomMusic[i].room == room->id) return g_RoomMusic[i].tense_track;
    }
    return 0;
}

void Music_PlayRoom(const RoomDefinition *room) {
    s_music_room = room;
    s_tense_on = false;
    Music_PlayTrackVol(Music_RoomTrack(room), Music_RoomVolume(room));
}

bool Music_TenseWanted(bool on, uint32_t tension) { return on ? tension > MUSIC_TENSE_OFF : tension >= MUSIC_TENSE_ON; }

bool Music_TenseOn(void) { return s_tense_on; }

int Music_XaChannel(void) { return s_xa_on ? s_xa_chan : -1; }

/* MUSICLAYERTEST: a folga da regra; e, na 1ª sala com variante, as duas no mesmo arquivo XA em canais diferentes, a
 * tensão alta troca o canal sem recomeçar o arquivo e a calma volta ao canal da sala */
void Music_TenseSelfTest(void) {
    bool regra = !Music_TenseWanted(false, 59) && Music_TenseWanted(false, 60) && Music_TenseWanted(true, 26) && !Music_TenseWanted(true, 25);
    const RoomMusic *rm = NULL;
    for (uint32_t i = 0; i < g_RoomMusicCount && !rm; i++) {
        if (g_RoomMusic[i].tense_track) rm = &g_RoomMusic[i];
    }
    if (!rm) {
        printf("PS1ENGINE:MUSICLAYERTEST %s regra=%d (o projeto sem variante tensa)\n", regra ? "OK" : "FAIL", (int)regra);
        return;
    }
    const MusicTrack *a = Music_Find(rm->cd_track), *t = Music_Find(rm->tense_track);
    bool mesmo = g_MusicXa && a && t && a->xa_file == t->xa_file && a->xa_channel != t->xa_channel;
    const RoomDefinition *antes = s_music_room;
    bool perseguia = s_chasing;
    s_chasing = false; /* a medição sem a perseguição (ela manda na música) */
    static RoomDefinition sala;
    sala.id = rm->room;
    Music_PlayRoom(&sala);
    int c0 = Music_XaChannel();
    uint32_t v0 = s_start_vbl;
    Music_Tension(1024, false, 2000); /* 1 m: a tensão no máximo de uma vez */
    int c1 = Music_XaChannel();
    bool tensa = Music_TenseOn() && v0 == s_start_vbl;
    Music_Tension(-1, false, 2000);
    int c2 = Music_XaChannel();
    bool calma = !Music_TenseOn() && v0 == s_start_vbl;
    bool ok = regra && (!g_MusicXa || (mesmo && a && t && c0 == a->xa_channel && c1 == t->xa_channel && c2 == c0 && tensa && calma));
    printf("PS1ENGINE:MUSICLAYERTEST %s regra=%d sala=%u canais %d -> %d -> %d (sala %d, tensa %d) mesmo_arquivo=%d sem_recomecar=%d\n",
           ok ? "OK" : "FAIL", (int)regra, (unsigned)rm->room, c0, c1, c2, a ? a->xa_channel : -1, t ? t->xa_channel : -1, (int)mesmo,
           (int)(tensa && calma));
    s_chasing = perseguia;
    if (antes) Music_PlayRoom(antes);
    if (perseguia && g_MusicUse[MUSIC_USE_CHASE]) Music_PlayTrack(g_MusicUse[MUSIC_USE_CHASE]);
}

static int s_tension_voice = -1;
static uint32_t s_tension;

void Music_ResetChase(void) {
    s_chasing = false;
    s_calm_ms = 0;
    if (s_tension_voice >= 0) SPU_StopSound(s_tension_voice);
    s_tension_voice = -1;
    s_tension = 0;
}

uint32_t Music_TensionLevel(int32_t dist) {
    if (dist < 0 || dist >= MUSIC_TENSION_FAR) return 0;
    if (dist <= MUSIC_TENSION_NEAR) return 100;
    return (uint32_t)(MUSIC_TENSION_FAR - dist) * 100u / (uint32_t)(MUSIC_TENSION_FAR - MUSIC_TENSION_NEAR);
}

uint32_t Music_TensionNow(void) { return s_tension; }

int Music_TensionVoice(void) { return s_tension_voice; }

static uint32_t s_tension_floor; /* H3: o índice de tensão como piso da camada */
void Music_TensionFloor(uint32_t level) { s_tension_floor = level > 100u ? 100u : level; }

uint32_t Pti_Index(const uint8_t pesos[4], uint32_t longe_s, uint32_t escuro, uint32_t vida, uint32_t alertas, uint32_t longe_ms) {
    uint32_t f[4];
    f[0] = escuro > 100u ? 100u : escuro;
    f[1] = vida >= 100u ? 0u : 100u - vida;
    f[2] = (alertas > 3u ? 3u : alertas) * 100u / 3u;
    f[3] = longe_s == 0 ? 0u : longe_ms / (longe_s * 10u);
    if (f[3] > 100u) f[3] = 100u;
    uint32_t soma = 0, peso = 0;
    for (int k = 0; k < 4; k++) {
        soma += (uint32_t)pesos[k] * f[k];
        peso += pesos[k];
    }
    return peso == 0 ? 0u : soma / peso;
}

int32_t Pti_Tilt(uint32_t pti) {
    if (pti <= 70u) return 0;
    if (pti > 100u) pti = 100u;
    /* 4 graus = 46 (4096 x 4 / 360 = 45,5) e 7 graus = 80 (79,6), em linha reta de 71 a 100 */
    return 46 + (int32_t)((pti - 71u) * 34u / 29u);
}

void Music_Tension(int32_t dist, bool chasing, uint32_t ms) {
    uint32_t alvo = chasing ? 0u : Music_TensionLevel(dist);
    if (!chasing && alvo < s_tension_floor) alvo = s_tension_floor; /* H3: o índice de tensão segura a camada */
    uint32_t passo = ms / 10u + 1u; /* ~100 por segundo */
    if (s_tension < alvo) s_tension = s_tension + passo > alvo ? alvo : s_tension + passo;
    else if (s_tension > alvo) s_tension = s_tension < alvo + passo ? alvo : s_tension - passo;
    if (s_tension > 0 && s_tension_voice < 0) {
        if (SoundBank_Find("TENSAO") >= 0) s_tension_voice = Sound_PlayScaled("TENSAO", (uint16_t)s_tension); /* sem o som, sem a camada */
    } else if (s_tension == 0 && s_tension_voice >= 0) {
        SPU_StopSound(s_tension_voice);
        s_tension_voice = -1;
    }
    if (s_tension_voice >= 0) Sound_SetVoiceScaled(s_tension_voice, "TENSAO", (uint16_t)s_tension);
    /* G1: a variante tensa da música da sala (no XA, o mesmo arquivo: só o canal troca, no mesmo ponto do tempo); na
     * perseguição, a música de perseguição manda */
    uint8_t tensa = Music_RoomTenseTrack(s_music_room);
    if (tensa && !s_chasing && !chasing) {
        bool quer = Music_TenseWanted(s_tense_on, s_tension);
        if (quer != s_tense_on) {
            s_tense_on = quer;
            printf("PS1ENGINE:MUSIC %s (tensao %u)\n", quer ? "variante tensa" : "volta a calma", (unsigned)s_tension);
            Music_PlayTrackVol(quer ? tensa : Music_RoomTrack(s_music_room), Music_RoomVolume(s_music_room));
        }
    }
    /* C1: o coração no controle com a tensão alta: de uma batida por segundo (40) a duas (100) */
    static uint32_t batida_ms;
    if (s_tension >= 40u) {
        uint32_t periodo = 1000u - (s_tension - 40u) * 500u / 60u;
        batida_ms += ms;
        if (batida_ms >= periodo) {
            batida_ms = 0;
            Vibra_Pulso((uint8_t)(60u + s_tension), 90, false);
        }
    } else {
        batida_ms = 0;
    }
}

bool Music_Chasing(void) { return s_chasing; }

void Music_Update(const RoomDefinition *room, bool chasing, uint32_t ms) {
    uint8_t chase = g_MusicUse[MUSIC_USE_CHASE];
    if (chase == 0) return;
    if (chasing) {
        s_calm_ms = 0;
        if (!s_chasing) {
            s_chasing = true;
            printf("PS1ENGINE:MUSIC perseguicao faixa %u\n", (unsigned)chase);
            Music_PlayTrack(chase);
        }
    } else if (s_chasing) {
        s_calm_ms += ms;
        if (s_calm_ms >= g_ChaseCalmMs) {
            s_chasing = false;
            printf("PS1ENGINE:MUSIC calmo, volta a faixa da sala\n");
            Music_PlayRoom(room);
        }
    }
}

/* ---------------------------------------------------------------- sustos */

static uint32_t s_seed = 12345u;
static int32_t s_timer[SCARE_MAX];   /* ms até a próxima vez (aleatório) ou até tocar (ao entrar); <0 = desarmado */
static uint8_t s_inside[SCARE_MAX];
static uint8_t s_done[SCARE_MAX];
static uint32_t s_played[SCARE_MAX];
static bool s_dry;
static uint32_t s_flash;             /* brilho do relâmpago 0..255 */

/* o mesmo sorteio do Studio (ScareSim): LCG de 32 bits, 15 bits de cima */
static uint32_t scare_rand(void) {
    s_seed = s_seed * 1103515245u + 12345u;
    return (s_seed >> 16) & 0x7FFFu;
}

static int32_t scare_interval(const MusicScare *s) {
    uint32_t span = s->max_ms > s->min_ms ? s->max_ms - s->min_ms : 0;
    uint32_t r = scare_rand();           /* duas chamadas em linhas separadas: a ordem é a mesma do Studio */
    r = (r << 15) | scare_rand();
    return (int32_t)(s->min_ms + (span ? r % (span + 1u) : 0u));
}

static bool scare_here(const MusicScare *s, const RoomDefinition *room) {
    return room && (s->room == 0 || s->room == room->id);
}

static void scare_fire(uint32_t i) {
    const MusicScare *s = &g_Scares[i];
    if (scare_rand() % 100u >= s->chance) return;
    s_played[i]++;
    if (s->once) s_done[i] = 1;
    if (s->flash) {
        s_flash = 255;
        /* o clarão desenhado é o do screen_fx (o mesmo do "relampago" do script): 300 ms, metade do branco, apagando */
        if (!s_dry) ScreenFx_Lightning(18, 127);
    }
    if (!s_dry) {
        if (s->vibrato) {
            Sound_PlayModulated(s->sound, "IDANO"); /* tom tremendo (PMON): voz de monstro */
        } else if (s->kind == SCARE_AREA || s->kind == SCARE_EXAMINE) {
            Sound_PlayAt(s->sound, ((int32_t)s->min[0] + s->max[0]) / 2, ((int32_t)s->min[2] + s->max[2]) / 2);
        } else {
            Sound_Play(s->sound);
        }
        printf("PS1ENGINE:SCARE %s\n", s->sound);
    }
}

void Scare_Reset(uint32_t seed) {
    s_seed = seed;
    for (uint32_t i = 0; i < SCARE_MAX; i++) {
        s_timer[i] = -1;
        s_inside[i] = 0;
        s_done[i] = 0;
        s_played[i] = 0;
    }
    s_flash = 0;
}

void Scare_SetDryRun(bool dry) { s_dry = dry; }

uint32_t Scare_Played(uint32_t index) { return index < SCARE_MAX ? s_played[index] : 0; }

void Scare_EnterRoom(const RoomDefinition *room) {
    for (uint32_t i = 0; i < g_ScareCount && i < SCARE_MAX; i++) {
        const MusicScare *s = &g_Scares[i];
        s_inside[i] = 0;
        s_timer[i] = -1;
        if (!scare_here(s, room) || s_done[i]) continue;
        if (s->kind == SCARE_RANDOM || s->kind == SCARE_ENTER) s_timer[i] = scare_interval(s);
    }
}

void Scare_Update(const RoomDefinition *room, int32_t x, int32_t y, int32_t z, uint32_t ms, bool interact) {
    s_flash = s_flash > ms * 255u / 300u ? s_flash - ms * 255u / 300u : 0u;
    for (uint32_t i = 0; i < g_ScareCount && i < SCARE_MAX; i++) {
        const MusicScare *s = &g_Scares[i];
        if (!scare_here(s, room) || s_done[i]) continue;
        if (s->kind == SCARE_AREA || s->kind == SCARE_EXAMINE) {
            bool in = x >= s->min[0] && x <= s->max[0] && y >= s->min[1] && y <= s->max[1] && z >= s->min[2] && z <= s->max[2];
            /* área: só ao entrar; examinar: Interagir apertado lá dentro */
            if (s->kind == SCARE_AREA ? (in && !s_inside[i]) : (in && interact)) scare_fire(i);
            s_inside[i] = in ? 1 : 0;
        } else if (s_timer[i] >= 0) {
            s_timer[i] -= (int32_t)ms;
            if (s_timer[i] < 0) {
                scare_fire(i);
                s_timer[i] = s->kind == SCARE_RANDOM && !s_done[i] ? scare_interval(s) : -1;
            }
        }
    }
}

uint32_t Scare_Flash(void) { return s_flash; }
