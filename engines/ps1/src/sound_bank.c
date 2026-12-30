/**
 * ==============================================================================
 * PS1 ENGINE - SONS DO JOGO (ver include/sound_bank.h)
 * ==============================================================================
 */

/* o lipsync.h traz o characters.h (ps1_libgte.h declara NormalClip; a inline do psxgte.h conflitaria) */
#define _PSXGTE_NO_INLINE_NORMALCLIP 1
#include "sound_bank.h"
#include "spu_audio.h"
#include "assets.h"
#include "lipsync.h"
#include "cd_stream.h"
#include "hotreload.h"
#include <psxspu.h>
#include <string.h>
#include <stdio.h>

/* O banco vazio fica em sound_bank_default.c (símbolos fracos), não aqui: no mesmo arquivo o compilador usaria a
 * contagem 0 direto (otimização) e ignoraria o banco gerado em sound_bank_data.c. */

#define SOUND_BANK_MAX 120 /* 38 espaços (o trovão e a chuva, item 61c; o coração e o armário, H1) + até 32 sustos (music.json) + 15 falas + as cópias abafadas (DT-181) */
static uint32_t s_addr[SOUND_BANK_MAX];
static uint8_t  s_loaded[SOUND_BANK_MAX];
static uint32_t s_loaded_count;
static uint32_t s_bank_end = SOUND_BANK_SPU_START; /* H1: o primeiro endereço livre depois do banco */

/* Um VAG de até 64 KB (8 s a 11025 Hz ou 2,9 s a 22050 Hz). 30/10: no buffer de leitura do assets.c (o banco carrega
 * uma vez, no começo, e cada VAG vai inteiro para a SPU antes do próximo): 64 KB de RAM a menos */

static uint32_t be32(const uint8_t *p) {
    return ((uint32_t)p[0] << 24) | ((uint32_t)p[1] << 16) | ((uint32_t)p[2] << 8) | p[3];
}

/*
 * 01/11: a partida lia os sons um por um (54 no Hollow Creek): cada leitura pagava a busca da cabeça do CD, e o banco
 * levava ~400 quadros (6,8 s). Agora os sons vão pela ordem no disco (a posição do índice, DT-418) e uma leitura de
 * até 64 KB traz vários de uma vez: o som seguinte que já está na janela lida não volta ao disco. A janela nunca passa
 * do fim do último som (não lê além do que existe). Sem o índice, ou no modo ao vivo (os sons vêm do PC), lê um por um.
 */
static uint32_t s_lba[SOUND_BANK_MAX], s_bytes[SOUND_BANK_MAX];
static uint8_t s_ordem[SOUND_BANK_MAX];

static uint32_t banco_pela_ordem_do_disco(uint32_t n) {
    for (uint32_t i = 0; i < n; i++) {
        if (!CdIndex_Find(g_SoundBank[i].cd_path, &s_lba[i], &s_bytes[i])) return 0;
        uint32_t j = i;
        while (j > 0 && s_lba[s_ordem[j - 1]] > s_lba[i]) {
            s_ordem[j] = s_ordem[j - 1];
            j--;
        }
        s_ordem[j] = (uint8_t)i;
    }
    return n;
}

/* o VAG do som i: da janela já lida ou de uma leitura nova a partir dele; devolve o ponteiro e os bytes (ou NULL) */
static const uint8_t *som_do_disco(uint32_t i, uint32_t n, uint8_t *buf, int cap, uint32_t *wl, uint32_t *wn, int *got) {
    uint32_t sec = (s_bytes[i] + 2047u) / 2048u, max = (uint32_t)cap / 2048u;
    if (sec == 0 || sec > max) return NULL;
    if (s_lba[i] < *wl || s_lba[i] + sec > *wl + *wn) {
        uint32_t fim = s_lba[i] + sec;
        for (uint32_t k = 0; k < n; k++) {
            uint32_t f = s_lba[k] + (s_bytes[k] + 2047u) / 2048u;
            if (s_lba[k] >= s_lba[i] && f > fim && f - s_lba[i] <= max) fim = f;
        }
        if (Assets_ReadCdSectors(s_lba[i], (int)(fim - s_lba[i]), buf) < 0) {
            *wn = 0;
            return NULL;
        }
        *wl = s_lba[i];
        *wn = fim - s_lba[i];
    }
    *got = (int)s_bytes[i];
    return buf + (s_lba[i] - *wl) * 2048u;
}

int SoundBank_Init(void) {
    static uint32_t verify[16] __attribute__((aligned(4)));
    uint32_t addr = SOUND_BANK_SPU_START;
    int cap = 0;
    uint8_t *buf = (uint8_t *)Assets_FileBuffer(&cap);
    uint32_t n = g_SoundBankCount < SOUND_BANK_MAX ? g_SoundBankCount : SOUND_BANK_MAX;
    uint32_t pela_ordem = HotReload_Active() ? 0 : banco_pela_ordem_do_disco(n), wl = 0, wn = 0;
    s_loaded_count = 0;
    memset(s_loaded, 0, sizeof(s_loaded));
    for (uint32_t k = 0; k < n; k++) {
        uint32_t i = pela_ordem ? s_ordem[k] : k;
        const SoundBankEntry *e = &g_SoundBank[i];
        int got = -1;
        const uint8_t *vag = pela_ordem ? som_do_disco(i, n, buf, cap, &wl, &wn, &got) : NULL;
        if (!vag) {
            vag = buf;
            wn = 0; /* a leitura de um som só usa o mesmo buffer: a janela se perde */
            got = Assets_ReadCdFile(e->cd_path, buf, cap);
        }
        if (got < 48 + 16 || vag[0] != 'V' || vag[1] != 'A' || vag[2] != 'G' || vag[3] != 'p') {
            printf("PS1ENGINE:SOUND %s FAIL arquivo ausente ou não é VAG (%d)\n", e->id, got);
            continue;
        }
        uint32_t data = be32(vag + 12);
        uint32_t dma = (data + 63u) & ~63u; /* o DMA da SPU escreve em blocos de 64 bytes */
        if (data == 0 || 48 + data > (uint32_t)got || addr + dma > g_SoundBankSpuEnd) {
            printf("PS1ENGINE:SOUND %s FAIL %u bytes não cabem\n", e->id, (unsigned)data);
            continue;
        }
        if (!SPU_UploadSample(addr, vag + 48, data)) {
            printf("PS1ENGINE:SOUND %s FAIL upload\n", e->id);
            continue;
        }
        /* confere os primeiros 64 bytes lendo de volta da Sound RAM */
        SpuSetTransferStartAddr(addr);
        SpuRead(verify, sizeof(verify));
        SpuIsTransferCompleted(SPU_TRANSFER_WAIT);
        if (memcmp(verify, vag + 48, sizeof(verify)) != 0) {
            printf("PS1ENGINE:SOUND %s FAIL leitura de volta diferente\n", e->id);
            continue;
        }
        s_addr[i] = addr;
        s_loaded[i] = 1;
        s_loaded_count++;
        addr += dma;
    }
    s_bank_end = addr;
    SPU_SetRoomZoneStart(addr); /* H1: a área de sala (e o eco, acima dela) começa onde o banco acaba */
    return (int)s_loaded_count;
}

uint32_t SoundBank_Loaded(void) { return s_loaded_count; }

uint32_t SoundBank_End(void) { return s_bank_end; }

int SoundBank_Find(const char *id) {
    for (uint32_t i = 0; i < g_SoundBankCount && i < SOUND_BANK_MAX; i++) {
        if (s_loaded[i] && strcmp(g_SoundBank[i].id, id) == 0) return (int)i;
    }
    return -1;
}

/* a taxa com a variação de tom do som (passos não soam repetidos) */
static uint32_t sound_rate(int i) {
    uint32_t rate = g_SoundBank[i].rate;
    if (g_SoundBank[i].variation > 0) {
        /* tom um pouco diferente a cada vez (passos não soam repetidos): ± variation centésimos de semitom;
         * 1 centésimo ≈ 1/1731 da taxa (2^(1/1200) − 1) */
        static uint32_t s_rng = 12345u;
        static int16_t s_ult[SOUND_BANK_MAX]; /* G4 (11/11/2026): o tom anterior de cada som + 1000 (0 = ainda não tocou) */
        s_rng = s_rng * 1103515245u + 12345u;
        int32_t span = (int32_t)g_SoundBank[i].variation;
        int32_t cents = (int32_t)((s_rng >> 16) % (uint32_t)(2 * span + 1)) - span;
        /* o mesmo tom duas vezes seguidas soa como a mesma gravação: pelo menos 3 centésimos do anterior (1 centésimo é
         * ~1,2 unidade do registrador de pitch a 22 kHz: o vizinho podia cair no mesmo valor), andando 3 por vez e voltando
         * ao começo da faixa */
        if (i < SOUND_BANK_MAX && s_ult[i] != 0 && span >= 3) {
            int32_t ant = s_ult[i] - 1000;
            for (int k = 0; k < 4 && cents - ant < 3 && ant - cents < 3; k++) {
                cents += 3;
                if (cents > span) cents -= 2 * span + 1;
            }
        }
        if (i < SOUND_BANK_MAX) s_ult[i] = (int16_t)(cents + 1000);
        rate = (uint32_t)((int32_t)rate + (int32_t)rate * cents / 1731);
    }
    return rate;
}

static uint16_t sound_volume(int i, uint16_t volume_percent) {
    return (uint16_t)((uint32_t)SPU_MAX_VOLUME * g_SoundBank[i].volume / 100u * volume_percent / 100u);
}

int Sound_PlayInGroup(const char *id, uint8_t group, uint16_t volume_percent) {
    int i = SoundBank_Find(id);
    if (i < 0) return -1;
    uint16_t v = sound_volume(i, volume_percent);
    int voice = SPU_PlaySampleIn(group, s_addr[i], sound_rate(i), v, v, v);
    if (voice >= 0) LipSync_OnSound(id, voice); /* a fala com tabela mexe a boca de quem fala (item 52b) */
    return voice;
}

int Sound_PlayModulated(const char *id, const char *modulator_id) {
    int i = SoundBank_Find(id), m = SoundBank_Find(modulator_id);
    if (i < 0 || m < 0) return -1;
    uint16_t v = sound_volume(i, 100);
    return SPU_PlayModulated(g_SoundBank[i].group, s_addr[i], sound_rate(i), s_addr[m], g_SoundBank[m].rate, v, v);
}

int Sound_PlayScaled(const char *id, uint16_t volume_percent) {
    int i = SoundBank_Find(id);
    if (i < 0) return -1;
    return Sound_PlayInGroup(id, g_SoundBank[i].group, volume_percent);
}

int Sound_Play(const char *id) { return Sound_PlayScaled(id, 100); }

void Sound_SetVoiceScaled(int voice, const char *id, uint16_t volume_percent) {
    int i = SoundBank_Find(id);
    if (i < 0 || voice < 0) return;
    uint16_t v = sound_volume(i, volume_percent);
    SPU_SetVoiceVolume(voice, v, v);
}

/* ouvinte: posição (unidades) e a frente (Q12); a direita é a frente girada 90° (x' = z, z' = −x) */
static int32_t s_lx, s_lz, s_lfx, s_lfz = 4096;

/* o raio do som atrás da parede (item 52b) */
static int (*s_occluder)(int32_t x0, int32_t z0, int32_t x1, int32_t z1);
static uint32_t s_rays_frame, s_rays, s_rays_blocked, s_rays_skipped;

void Sound_SetOccluder(int (*fn)(int32_t x0, int32_t z0, int32_t x1, int32_t z1)) { s_occluder = fn; }

void Sound_RayStats(uint32_t *rays, uint32_t *blocked, uint32_t *skipped) {
    *rays = s_rays;
    *blocked = s_rays_blocked;
    *skipped = s_rays_skipped;
}

void Sound_SetListener(int32_t x, int32_t z, int32_t front_x, int32_t front_z) {
    s_rays_frame = 0; /* um quadro novo: a conta dos raios recomeça */
    s_lx = x;
    s_lz = z;
    s_lfx = front_x;
    s_lfz = front_z;
}

static uint32_t isqrt32(uint32_t v) {
    uint32_t r = 0, bit = 1u << 30;
    while (bit > v) bit >>= 2;
    while (bit) {
        if (v >= r + bit) {
            v -= r + bit;
            r = (r >> 1) + bit;
        } else {
            r >>= 1;
        }
        bit >>= 2;
    }
    return r;
}

void Sound_SpatialGains(int32_t x, int32_t z, uint16_t vol, uint16_t *left, uint16_t *right) {
    int32_t dx = x - s_lx, dz = z - s_lz;
    /* distância em unidades (até ~46 km sem estourar: dx e dz cabem em 15 bits depois de /2 se preciso) */
    uint32_t adx = (uint32_t)(dx < 0 ? -dx : dx), adz = (uint32_t)(dz < 0 ? -dz : dz);
    if (adx > 32767u || adz > 32767u) {
        *left = *right = 0;
        return;
    }
    uint32_t d = isqrt32(adx * adx + adz * adz);
    uint32_t gain = d <= (uint32_t)SOUND_NEAR ? 4096u : d >= (uint32_t)SOUND_FAR ? 0u
                  : 4096u * ((uint32_t)SOUND_FAR - d) / (uint32_t)(SOUND_FAR - SOUND_NEAR);
    uint32_t v = (uint32_t)vol * gain >> 12;
    int32_t pan = 0; /* −4096 = toda à esquerda, +4096 = toda à direita */
    if (d > 0) {
        pan = (dx * s_lfz - dz * s_lfx) / (int32_t)d; /* projeção na direita de quem ouve */
        if (pan > 4096) pan = 4096;
        if (pan < -4096) pan = -4096;
    }
    int32_t att = pan * 3 / 4; /* o lado de lá fica com no mínimo 1/4 (não some de um ouvido) */
    if (pan >= 0) {
        *right = (uint16_t)v;
        *left = (uint16_t)(v * (uint32_t)(4096 - att) >> 12);
    } else {
        *left = (uint16_t)v;
        *right = (uint16_t)(v * (uint32_t)(4096 + att) >> 12);
    }
}

/* a cópia abafada do som (DT-181): a entrada "<ID>~" do banco, feita no PC com o passa-baixa; -1 = não tem */
int SoundBank_Muffled(int index) {
    if (index < 0 || (uint32_t)index >= g_SoundBankCount) return -1;
    char name[24];
    uint32_t n = 0;
    for (const char *c = g_SoundBank[index].id; *c && n + 2 < sizeof(name); c++) name[n++] = *c;
    name[n++] = '~';
    name[n] = 0;
    return SoundBank_Find(name);
}

static uint32_t s_muffled_played;
uint32_t Sound_MuffledPlayed(void) { return s_muffled_played; }

/*
 * Os sons longos com lugar (DT-182): o volume, o lado e o raio refeitos a cada quadro (Sound_PlacedUpdate), enquanto
 * a voz é a mesma (o quadro de início da voz confere que ninguém a roubou) e o som não acabou.
 */
typedef struct {
    int8_t   voice;   /* -1 = livre */
    uint8_t  blocked; /* o último raio achou parede */
    uint8_t  phase;   /* o quadro do raio dele (um a cada SOUND_PLACED_RAY_EVERY) */
    uint8_t  pad;
    uint32_t start;   /* o quadro em que a voz começou (SpuVoiceState.start_vbl): ninguém roubou a voz */
    int32_t  x, z;
    uint16_t vol;     /* o volume do som sem a distância */
    uint16_t cur_l, cur_r;
    uint32_t left_vbl; /* quadros de vídeo que faltam */
    /* P28: o Doppler: o pitch do começo, o de agora e a distância do quadro anterior (unidades; -1 = ainda não mediu) */
    uint16_t base_pitch, cur_pitch;
    int32_t  d_antes;
} PlacedSound;

static int s_doppler; /* P28: desligado por padrão */

void Sound_SetDoppler(int on) { s_doppler = on ? 1 : 0; }
int Sound_DopplerOn(void) { return s_doppler; }

uint32_t Sound_DopplerQ12(int32_t v_ups) {
    /* f = 1 + v / c, c = 343 m/s = 351232 unidades/s; em 32 bits: v limitado antes da conta */
    if (v_ups > 100000) v_ups = 100000;
    if (v_ups < -100000) v_ups = -100000;
    int32_t f = 4096 + (int32_t)((v_ups * 64) / (351232 / 64));
    if (f < SOUND_DOPPLER_MIN_Q12) f = SOUND_DOPPLER_MIN_Q12;
    if (f > SOUND_DOPPLER_MAX_Q12) f = SOUND_DOPPLER_MAX_Q12;
    return (uint32_t)f;
}
static PlacedSound s_placed[SOUND_PLACED_MAX];
static uint32_t s_placed_tick, s_placed_updates;

static void placed_init(void) {
    static int done;
    if (done) return;
    done = 1;
    for (int k = 0; k < SOUND_PLACED_MAX; k++) s_placed[k].voice = -1;
}

static int placed_alive(const PlacedSound *p) {
    if (p->voice < 0 || p->left_vbl == 0) return 0;
    const SpuVoiceState *st = SPU_GetVoiceState(p->voice);
    return st && st->active && st->start_vbl == p->start;
}

static void placed_add(int voice, int index, int32_t x, int32_t z, int blocked, uint16_t l, uint16_t r, uint32_t rate) {
    placed_init();
    uint32_t dur = SoundBank_DurationVblanks(index, 60);
    if (voice < 0 || dur < SOUND_PLACED_MIN_VBL) return; /* curto: fica com o volume do começo */
    const SpuVoiceState *st = SPU_GetVoiceState(voice);
    if (!st) return;
    int slot = -1;
    for (int k = 0; k < SOUND_PLACED_MAX && slot < 0; k++) {
        if (!placed_alive(&s_placed[k]) || s_placed[k].voice == voice) slot = k;
    }
    if (slot < 0) { /* todos ocupados: sai o que acaba primeiro */
        slot = 0;
        for (int k = 1; k < SOUND_PLACED_MAX; k++)
            if (s_placed[k].left_vbl < s_placed[slot].left_vbl) slot = k;
    }
    PlacedSound *p = &s_placed[slot];
    p->voice = (int8_t)voice;
    p->start = st->start_vbl;
    p->blocked = (uint8_t)(blocked == 1);
    p->phase = (uint8_t)(s_placed_tick + (uint32_t)slot);
    p->x = x;
    p->z = z;
    p->vol = sound_volume(index, 100);
    p->cur_l = l;
    p->cur_r = r;
    p->left_vbl = dur;
    p->base_pitch = p->cur_pitch = SPU_PitchFromRate(rate, 4096);
    p->d_antes = -1;
}

int Sound_PlayAt(const char *id, int32_t x, int32_t z) {
    int i = SoundBank_Find(id);
    if (i < 0) return -1;
    uint16_t l, r;
    int blocked = Sound_PlaceGains(x, z, sound_volume(i, 100), &l, &r);
    if (blocked < 0) return -1; /* longe demais: nem disputa voz */
    int src = i;
    if (blocked == 1) { /* parede no meio: a cópia abafada (mais grave), se o som tem (DT-181) */
        int m = SoundBank_Muffled(i);
        if (m >= 0) {
            src = m;
            s_muffled_played++;
        }
    }
    uint32_t rate = sound_rate(i);
    int voice = SPU_PlaySampleIn(g_SoundBank[i].group, s_addr[src], rate, l, r, l > r ? l : r);
    placed_add(voice, i, x, z, blocked, l, r, rate);
    return voice;
}

int Sound_PlayThroughDoor(const char *id, int32_t door_x, int32_t door_z, int32_t alem, int fechada) {
    int i = SoundBank_Find(id);
    if (i < 0 || alem < 0) return -1;
    int32_t dx = door_x - s_lx, dz = door_z - s_lz;
    uint32_t adx = (uint32_t)(dx < 0 ? -dx : dx), adz = (uint32_t)(dz < 0 ? -dz : dz);
    if (adx > 32767u || adz > 32767u) return -1;
    uint32_t perto = isqrt32(adx * adx + adz * adz), total = perto + (uint32_t)alem;
    if (total >= (uint32_t)SOUND_FAR) return -1;
    /* o som posto na reta de quem ouve até a porta, à distância do caminho inteiro (o lado continua o da porta); em
     * dx em 1/16: a conta cabe em 32 bits (2048 x 24576) */
    int32_t vx = s_lx, vz = s_lz + (int32_t)total;
    if (perto > 0) {
        vx = s_lx + dx / 16 * (int32_t)total / (int32_t)(perto / 16 > 0 ? perto / 16 : 1);
        vz = s_lz + dz / 16 * (int32_t)total / (int32_t)(perto / 16 > 0 ? perto / 16 : 1);
    }
    uint16_t l, r;
    Sound_SpatialGains(vx, vz, sound_volume(i, 100), &l, &r);
    int src = i;
    if (fechada) {
        l = (uint16_t)((uint32_t)l * SOUND_DOOR_CLOSED_Q12 >> 12);
        r = (uint16_t)((uint32_t)r * SOUND_DOOR_CLOSED_Q12 >> 12);
        int m = SoundBank_Muffled(i);
        if (m >= 0) {
            src = m;
            s_muffled_played++;
        }
    }
    if (l == 0 && r == 0) return -1;
    return SPU_PlaySampleIn(g_SoundBank[i].group, s_addr[src], sound_rate(i), l, r, l > r ? l : r);
}

void Sound_PlacedMove(int voice, int32_t x, int32_t z) {
    placed_init();
    for (int k = 0; k < SOUND_PLACED_MAX; k++) {
        if (s_placed[k].voice == voice && placed_alive(&s_placed[k])) {
            s_placed[k].x = x;
            s_placed[k].z = z;
        }
    }
}

static uint16_t placed_step(uint16_t cur, uint16_t target) {
    int32_t d = (int32_t)target - (int32_t)cur;
    if (d > -8 && d < 8) return target;
    return (uint16_t)((int32_t)cur + d / 2); /* metade do caminho por quadro: sem estalo na troca */
}

uint32_t Sound_PlacedUpdate(uint32_t vblanks) {
    placed_init();
    uint32_t n = 0;
    s_placed_tick++;
    for (int k = 0; k < SOUND_PLACED_MAX; k++) {
        PlacedSound *p = &s_placed[k];
        if (p->voice < 0) continue;
        if (!placed_alive(p)) {
            p->voice = -1;
            continue;
        }
        p->left_vbl = p->left_vbl > vblanks ? p->left_vbl - vblanks : 0;
        uint16_t l, r;
        Sound_SpatialGains(p->x, p->z, p->vol, &l, &r);
        /* o raio: um a cada SOUND_PLACED_RAY_EVERY quadros por som, dentro do limite do quadro */
        if (s_occluder && ((s_placed_tick + p->phase) % SOUND_PLACED_RAY_EVERY) == 0u && (l || r)) {
            if (s_rays_frame < SOUND_RAYS_PER_FRAME) {
                s_rays_frame++;
                s_rays++;
                p->blocked = (uint8_t)!s_occluder(s_lx, s_lz, p->x, p->z);
                if (p->blocked) s_rays_blocked++;
            } else {
                s_rays_skipped++;
            }
        }
        if (p->blocked) {
            l = (uint16_t)((uint32_t)l * SOUND_OCCLUDED_Q12 >> 12);
            r = (uint16_t)((uint32_t)r * SOUND_OCCLUDED_Q12 >> 12);
        }
        uint16_t nl = placed_step(p->cur_l, l), nr = placed_step(p->cur_r, r);
        if (nl != p->cur_l || nr != p->cur_r) {
            p->cur_l = nl;
            p->cur_r = nr;
            SPU_SetVoiceVolume(p->voice, nl, nr);
        }
        /* P28: o Doppler (ligado pelo jogo): a velocidade de aproximação pela distância de um quadro para o outro (quem
         * ouve e o som andando contam juntos), o pitch anda metade do caminho por quadro */
        if (s_doppler && vblanks > 0u) {
            int32_t dx = p->x - s_lx, dz = p->z - s_lz;
            uint32_t adx = (uint32_t)(dx < 0 ? -dx : dx), adz = (uint32_t)(dz < 0 ? -dz : dz);
            int32_t d = adx <= 32767u && adz <= 32767u ? (int32_t)isqrt32(adx * adx + adz * adz) : 46340;
            if (p->d_antes >= 0) {
                int32_t v = (p->d_antes - d) * 60 / (int32_t)vblanks; /* unidades por segundo (+ = chegando) */
                uint32_t alvo = (uint32_t)p->base_pitch * Sound_DopplerQ12(v) >> 12;
                if (alvo > 0x3FFFu) alvo = 0x3FFFu;
                int32_t dp = (int32_t)alvo - (int32_t)p->cur_pitch;
                uint16_t np = (uint16_t)(dp > -2 && dp < 2 ? (int32_t)alvo : (int32_t)p->cur_pitch + dp / 2);
                if (np != p->cur_pitch) {
                    p->cur_pitch = np;
                    SPU_SetVoicePitch(p->voice, np);
                }
            }
            p->d_antes = d;
        }
        n++;
    }
    s_placed_updates += n;
    return n;
}

int Sound_PlacedPitch(int voice, uint16_t *base, uint16_t *agora) {
    placed_init();
    for (int k = 0; k < SOUND_PLACED_MAX; k++)
        if (s_placed[k].voice == voice && placed_alive(&s_placed[k])) {
            *base = s_placed[k].base_pitch;
            *agora = s_placed[k].cur_pitch;
            return 1;
        }
    return 0;
}

uint32_t Sound_PlacedCount(void) {
    placed_init();
    uint32_t n = 0;
    for (int k = 0; k < SOUND_PLACED_MAX; k++) n += placed_alive(&s_placed[k]) ? 1u : 0u;
    return n;
}

int Sound_PlacedBlocked(int voice) {
    placed_init();
    for (int k = 0; k < SOUND_PLACED_MAX; k++)
        if (s_placed[k].voice == voice && placed_alive(&s_placed[k])) return s_placed[k].blocked;
    return -1;
}

int Sound_PlaceGains(int32_t x, int32_t z, uint16_t vol, uint16_t *left, uint16_t *right) {
    uint16_t l, r;
    Sound_SpatialGains(x, z, vol, &l, &r);
    int blocked = 0;
    if (l == 0 && r == 0) {
        *left = *right = 0;
        return -1;
    }
    if (s_occluder) {
        if (s_rays_frame < SOUND_RAYS_PER_FRAME) {
            s_rays_frame++;
            s_rays++;
            if (!s_occluder(s_lx, s_lz, x, z)) { /* parede no meio: abafado */
                s_rays_blocked++;
                l = (uint16_t)((uint32_t)l * SOUND_OCCLUDED_Q12 >> 12);
                r = (uint16_t)((uint32_t)r * SOUND_OCCLUDED_Q12 >> 12);
                blocked = 1;
            }
        } else {
            s_rays_skipped++;
        }
    }
    *left = l;
    *right = r;
    return blocked;
}

uint32_t SoundBank_Address(int index) { return index >= 0 && index < SOUND_BANK_MAX ? s_addr[index] : 0; }

uint32_t SoundBank_DurationVblanks(int index, uint32_t video_hz) {
    if (index < 0 || (uint32_t)index >= g_SoundBankCount || g_SoundBank[index].rate == 0) return 0;
    /* 16 bytes ADPCM = 28 amostras */
    uint32_t samples = g_SoundBank[index].bytes / 16u * 28u;
    return samples * video_hz / g_SoundBank[index].rate + 1u;
}
