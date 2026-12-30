/**
 * ==============================================================================
 * PS1 ENGINE - GESTOR DE SOUND RAM E CANAIS SPU (CAPÍTULO 2 - SDD)
 * ==============================================================================
 * Implementação em C99 estrito para PlayStation 1 (MIPS R3000A / PSn00bSDK).
 * Zero Float, Zero Malloc, Paridade Total com o Silício da SPU.
 * ==============================================================================
 */

#include "spu_audio.h"
#include "options.h"
#include <string.h>

#ifdef __mips__
#include <psxspu.h>
#include <psxetc.h>
#include <stdio.h>
#include <psxgpu.h>
#include <hwregs_c.h>

#ifndef SPU_ON
#define SPU_ON                          1
#define SPU_OFF                         0
#endif

typedef struct {
    int16_t  mvol_left;
    int16_t  mvol_right;
} SpuCommonAttr;

typedef struct {
    uint32_t voice;   /* número do canal (0..23), não máscara */
    int16_t  volume_left;
    int16_t  volume_right;
    uint16_t pitch;
    uint32_t addr;
    uint16_t a_mode, s_mode, r_mode;
    uint16_t ar, dr, sr, rr;
} SpuVoiceAttr;

static inline void SpuSetCommonAttr(const SpuCommonAttr *attr) {
    SpuSetCommonMasterVolume(attr->mvol_left, attr->mvol_right);
}
static inline void SpuSetVoiceAttr(const SpuVoiceAttr *attr) {
    SpuSetVoiceVolume(attr->voice, attr->volume_left, attr->volume_right);
    SpuSetVoicePitch(attr->voice, attr->pitch);
    SpuSetVoiceStartAddr(attr->voice, attr->addr);
    SpuSetVoiceADSR(attr->voice, attr->ar, attr->dr, attr->sr, attr->rr, 0xF);
}
/* Registradores de configuração do reverb: 32 halfwords em 1F801DC0h..1F801DFEh (dAPF1 ... vRIN) */
#define SPU_REVERB_CFG(i) _MMIO16(IOBASE | (0x1dc0 + 2 * (i)))
#else
/* Definições de compatibilidade para compilação e testes em host x86 */
#define SPU_ON                          1
#define SPU_OFF                         0
#define SPU_TRANSFER_BY_DMA             0
#define SPU_TRANSFER_WAIT               1

typedef struct {
    int16_t  mvol_left;
    int16_t  mvol_right;
} SpuCommonAttr;

typedef struct {
    uint32_t voice;   /* número do canal (0..23), não máscara */
    int16_t  volume_left;
    int16_t  volume_right;
    uint16_t pitch;
    uint32_t addr;
    uint16_t a_mode, s_mode, r_mode;
    uint16_t ar, dr, sr, rr;
} SpuVoiceAttr;

static inline void SpuInit(void) {}
static inline void SpuSetCommonAttr(const SpuCommonAttr *attr) { (void)attr; }
static inline void SpuSetTransferMode(int mode) { (void)mode; }
static inline void SpuSetTransferStartAddr(uint32_t addr) { (void)addr; }
static inline void SpuWrite(const uint32_t *data, uint32_t size) { (void)data; (void)size; }
static inline void SpuIsTransferCompleted(int flag) { (void)flag; }
static inline void SpuSetVoiceAttr(const SpuVoiceAttr *attr) { (void)attr; }
static inline void SpuSetKey(int state, uint32_t mask) { (void)state; (void)mask; }
#endif

/*
 * Presets de reverb (DT-14). Fontes, conferidas entre si:
 *  - tamanhos da área: Sony, Run-time Library 3.0 Reference, p. 638 (citado no BBS de suporte da SCEA):
 *    Room 9920, Studio A 8000, Studio B 18496, Studio C 28640, Hall 44512, Space 63168, Echo 98368,
 *    Delay 98368, Pipe 15360 bytes;
 *  - valores dos 32 registradores: nocash psx-spx, "SPU Reverb Examples" (mesmos tamanhos, 1:1).
 * Índice = SPU_REV_MODE_* da libspu. Ordem dos registradores: dAPF1 dAPF2 vIIR vCOMB1..4 vWALL vAPF1 vAPF2
 * mLSAME mRSAME mLCOMB1 mRCOMB1 mLCOMB2 mRCOMB2 dLSAME dRSAME mLDIFF mRDIFF mLCOMB3 mRCOMB3 mLCOMB4 mRCOMB4
 * dLDIFF dRDIFF mLAPF1 mRAPF1 mLAPF2 mRAPF2 vLIN vRIN.
 */
static const uint32_t s_ReverbSize[SPU_REVERB_MODE_COUNT] = {
    0, 0x26C0, 0x1F40, 0x4840, 0x6FE0, 0xADE0, 0xF6C0, 0x18040, 0x18040, 0x3C00
};

static const uint16_t s_ReverbRegs[SPU_REVERB_MODE_COUNT][32] = {
    /* 0 OFF */
    { 0x0000,0x0000,0x0000,0x0000,0x0000,0x0000,0x0000,0x0000, 0x0000,0x0000,0x0001,0x0001,0x0001,0x0001,0x0001,0x0001,
      0x0000,0x0000,0x0001,0x0001,0x0001,0x0001,0x0001,0x0001, 0x0000,0x0000,0x0001,0x0001,0x0001,0x0001,0x0000,0x0000 },
    /* 1 ROOM */
    { 0x007D,0x005B,0x6D80,0x54B8,0xBED0,0x0000,0x0000,0xBA80, 0x5800,0x5300,0x04D6,0x0333,0x03F0,0x0227,0x0374,0x01EF,
      0x0334,0x01B5,0x0000,0x0000,0x0000,0x0000,0x0000,0x0000, 0x0000,0x0000,0x01B4,0x0136,0x00B8,0x005C,0x8000,0x8000 },
    /* 2 STUDIO_A (Studio Small) */
    { 0x0033,0x0025,0x70F0,0x4FA8,0xBCE0,0x4410,0xC0F0,0x9C00, 0x5280,0x4EC0,0x03E4,0x031B,0x03A4,0x02AF,0x0372,0x0266,
      0x031C,0x025D,0x025C,0x018E,0x022F,0x0135,0x01D2,0x00B7, 0x018F,0x00B5,0x00B4,0x0080,0x004C,0x0026,0x8000,0x8000 },
    /* 3 STUDIO_B (Studio Medium) */
    { 0x00B1,0x007F,0x70F0,0x4FA8,0xBCE0,0x4510,0xBEF0,0xB4C0, 0x5280,0x4EC0,0x0904,0x076B,0x0824,0x065F,0x07A2,0x0616,
      0x076C,0x05ED,0x05EC,0x042E,0x050F,0x0305,0x0462,0x02B7, 0x042F,0x0265,0x0264,0x01B2,0x0100,0x0080,0x8000,0x8000 },
    /* 4 STUDIO_C (Studio Large) */
    { 0x00E3,0x00A9,0x6F60,0x4FA8,0xBCE0,0x4510,0xBEF0,0xA680, 0x5680,0x52C0,0x0DFB,0x0B58,0x0D09,0x0A3C,0x0BD9,0x0973,
      0x0B59,0x08DA,0x08D9,0x05E9,0x07EC,0x04B0,0x06EF,0x03D2, 0x05EA,0x031D,0x031C,0x0238,0x0154,0x00AA,0x8000,0x8000 },
    /* 5 HALL */
    { 0x01A5,0x0139,0x6000,0x5000,0x4C00,0xB800,0xBC00,0xC000, 0x6000,0x5C00,0x15BA,0x11BB,0x14C2,0x10BD,0x11BC,0x0DC1,
      0x11C0,0x0DC3,0x0DC0,0x09C1,0x0BC4,0x07C1,0x0A00,0x06CD, 0x09C2,0x05C1,0x05C0,0x041A,0x0274,0x013A,0x8000,0x8000 },
    /* 6 SPACE (Space Echo) */
    { 0x033D,0x0231,0x7E00,0x5000,0xB400,0xB000,0x4C00,0xB000, 0x6000,0x5400,0x1ED6,0x1A31,0x1D14,0x183B,0x1BC2,0x16B2,
      0x1A32,0x15EF,0x15EE,0x1055,0x1334,0x0F2D,0x11F6,0x0C5D, 0x1056,0x0AE1,0x0AE0,0x07A2,0x0464,0x0232,0x8000,0x8000 },
    /* 7 ECHO (Chaos Echo) */
    { 0x0001,0x0001,0x7FFF,0x7FFF,0x0000,0x0000,0x0000,0x8100, 0x0000,0x0000,0x1FFF,0x0FFF,0x1005,0x0005,0x0000,0x0000,
      0x1005,0x0005,0x0000,0x0000,0x0000,0x0000,0x0000,0x0000, 0x0000,0x0000,0x1004,0x1002,0x0004,0x0002,0x8000,0x8000 },
    /* 8 DELAY (one-shot echo) */
    { 0x0001,0x0001,0x7FFF,0x7FFF,0x0000,0x0000,0x0000,0x0000, 0x0000,0x0000,0x1FFF,0x0FFF,0x1005,0x0005,0x0000,0x0000,
      0x1005,0x0005,0x0000,0x0000,0x0000,0x0000,0x0000,0x0000, 0x0000,0x0000,0x1004,0x1002,0x0004,0x0002,0x8000,0x8000 },
    /* 9 PIPE (Half Echo) */
    { 0x0017,0x0013,0x70F0,0x4FA8,0xBCE0,0x4510,0xBEF0,0x8500, 0x5F80,0x54C0,0x0371,0x02AF,0x02E5,0x01DF,0x02B0,0x01D7,
      0x0358,0x026A,0x01D6,0x011E,0x012D,0x00B1,0x011F,0x0059, 0x01A0,0x00E3,0x0058,0x0040,0x0028,0x0014,0x8000,0x8000 },
};

/* A área é arredondada para cima em blocos de 2 KB: a limpeza por DMA usa blocos de 2 KB (o DMA arredonda
 * tamanhos que não são múltiplos de 64 bytes e escreveria além de 0x7FFFF). Área maior que a mínima é válida. */
#define SPU_REVERB_ALIGN 2048u

const uint16_t *SPU_GetReverbPreset(SpuReverbType type) {
    int mode = (int)type;
    return (mode >= 0 && mode < SPU_REVERB_MODE_COUNT) ? s_ReverbRegs[mode] : NULL;
}

uint32_t SPU_GetReverbWorkAreaStart(SpuReverbType type) {
    int mode = (int)type;
    if (mode <= 0 || mode >= SPU_REVERB_MODE_COUNT) return SPU_RAM_TOTAL_SIZE;
    uint32_t size = (s_ReverbSize[mode] + SPU_REVERB_ALIGN - 1) & ~(SPU_REVERB_ALIGN - 1);
    return SPU_RAM_TOTAL_SIZE - size;
}

/* Estado global das 24 vozes da SPU */
static SpuVoiceState s_Voices[SPU_MAX_VOICES];
static SpuTelemetry  s_Telemetry;
static uint32_t      s_RoomAllocPtr = SPU_RAM_ROOM_START;
/* H1: a área de sala começa onde o banco de sons termina (o banco pode passar de 0x60000 quando o eco das salas do
 * projeto é pequeno; o build calcula o teto pelo maior eco usado) */
static uint32_t      s_RoomZoneStart = SPU_RAM_ROOM_START;
static uint32_t      s_ReverbStart = SPU_RAM_TOTAL_SIZE; /* início da área do reverb ligado (topo = desligado) */
static uint32_t      s_SoundRate[TOTAL_GLOBAL_SOUNDS];  /* taxa real (Hz) de cada som carregado; 0 = não carregado */

uint16_t SPU_PitchFromRate(uint32_t rate_hz, uint16_t speed_q12) {
    /* 4096 = 44100 Hz (Sony, BBS SCEA: pitch = (taxa << 12) / 44100) */
    uint32_t p = (rate_hz * (uint32_t)speed_q12) / 44100u;
    return (uint16_t)(p > 0x3FFFu ? 0x3FFFu : p);
}

void SPU_MarkSoundLoaded(uint16_t sound_id, uint32_t rate_hz) {
    if (sound_id < TOTAL_GLOBAL_SOUNDS) s_SoundRate[sound_id] = rate_hz;
}

void SPU_Init(void) {
    SpuInit();

    SpuCommonAttr c_attr;
    c_attr.mvol_left = SPU_MAX_VOLUME;
    c_attr.mvol_right = SPU_MAX_VOLUME;
    SpuSetCommonAttr(&c_attr);

    for (int i = 0; i < SPU_MAX_VOICES; ++i) {
        s_Voices[i].active = false;
        s_Voices[i].sound_id = 0;
        s_Voices[i].volume_left = 0;
        s_Voices[i].volume_right = 0;
        s_Voices[i].pitch = SPU_DEFAULT_PITCH;
        s_Voices[i].spu_addr = 0;
        s_Voices[i].age_frames = 0;
    }

    SpuSetKey(SPU_OFF, 0x00FFFFFF); /* Desliga as 24 vozes no boot */

    s_RoomZoneStart = SPU_RAM_ROOM_START;
    s_RoomAllocPtr = SPU_RAM_ROOM_START;
    s_ReverbStart = SPU_RAM_TOTAL_SIZE;
    s_Telemetry.room_allocated_bytes = 0;
    s_Telemetry.active_voice_count = 0;
    s_Telemetry.dma_transfers_count = 0;
    s_Telemetry.current_reverb = SPU_REVERB_OFF;
    s_Telemetry.reverb_depth = 0;
}

bool SPU_UploadSample(uint32_t spu_addr, const uint8_t *data, uint32_t size) {
    if (!data || size == 0) return false;
    if ((spu_addr & 0x0F) != 0 || (size & 0x0F) != 0) return false;

    const uint8_t *raw_data = data;
    uint32_t raw_size = size;

    /* Detecta se inclui o cabecalho de 48 bytes Sony 'VAGp' */
    if (size > 48 && data[0] == 'V' && data[1] == 'A' && data[2] == 'G' && data[3] == 'p') {
        raw_data = data + 48;
        raw_size = size - 48;
    }
    /* AU7 (16/11/2026, PS1-A07-ERR-001): a amostra cabe na RAM de som (512 KB). Os dois chamadores de hoje conferem o
     * espaço deles antes (o banco e os sons globais); esta é a conferência de último caso, para nenhuma escrita passar
     * do fim (a conta em 64 bits: um endereço perto de 2^32 dava a volta) */
    if ((uint64_t)spu_addr + raw_size > SPU_RAM_TOTAL_SIZE) return false;

    SpuSetTransferMode(SPU_TRANSFER_BY_DMA);
    SpuSetTransferStartAddr(spu_addr);
    SpuWrite((const uint32_t*)raw_data, raw_size);
    SpuIsTransferCompleted(SPU_TRANSFER_WAIT);

    s_Telemetry.dma_transfers_count++;
    return true;
}

/* grupos: primeira voz e tamanho (a soma é 24) */
static const uint8_t s_group_first[SPU_GROUP_COUNT] = { 0, 2, 8, 16, 22 };
static const uint8_t s_group_size[SPU_GROUP_COUNT] = { 2, 6, 8, 6, 2 };
static uint32_t s_play_seq;

uint8_t SPU_GroupFirst(uint8_t group) { return group < SPU_GROUP_COUNT ? s_group_first[group] : 0; }
uint8_t SPU_GroupSize(uint8_t group) { return group < SPU_GROUP_COUNT ? s_group_size[group] : SPU_MAX_VOICES; }

/* ENDX (psx-spx "Voice Status"): bit da voz = chegou ao fim da amostra; zera quando a SPU processa o ligar da voz */
static uint32_t ReadEndx(void) {
#ifdef __mips__
    return (uint32_t)SPU_CHAN_STATUS1 | ((uint32_t)SPU_CHAN_STATUS2 << 16);
#else
    return 0;
#endif
}

/* quadros de vídeo desde o boot (para saber se a voz ligou neste quadro) */
static uint32_t NowVbl(void) {
#ifdef __mips__
    return (uint32_t)VSync(-1);
#else
    return 0;
#endif
}

/* As vozes que já terminaram (ENDX) voltam a ficar livres. */
/*
 * P33 (13/11/2026): a voz roubada não é religada no mesmo quadro. O KEY_ON reinicia o envelope do zero na hora: com a voz
 * roubada ainda alta, a onda saltava para zero e estalava. Agora ela recebe o KEY_OFF (o release que o
 * ConfigureVoiceHardware já deixa curto, rr = 3, linear) e o som novo fica guardado aqui; o KEY_ON sai num quadro
 * seguinte (SPU_ComecarAdiados), com o release já no fim. 16 ms de atraso no som novo não se ouve.
 */
typedef struct {
    uint8_t  ativo;
    uint16_t vl, vr, pitch;
    uint32_t addr;
    uint32_t vbl; /* o quadro do roubo: o KEY_ON só num quadro depois */
} SpuAdiado;
static SpuAdiado s_adiado[SPU_MAX_VOICES];
static uint32_t s_adiados_total;

/* a voz sai pelo release (KEY_OFF) e o som novo espera o próximo quadro; a voz fica reservada (ativa) para ele */
static void Adiar(int voice, uint32_t spu_addr, uint16_t vol_l, uint16_t vol_r, uint16_t pitch) {
    SpuSetKey(SPU_OFF, (uint32_t)(1 << voice));
    s_adiado[voice].ativo = 1;
    s_adiado[voice].addr = spu_addr;
    s_adiado[voice].vl = vol_l;
    s_adiado[voice].vr = vol_r;
    s_adiado[voice].pitch = pitch;
    s_adiado[voice].vbl = NowVbl();
    s_adiados_total++;
}

static void ConfigureVoiceHardware(int voice, uint32_t spu_addr, uint16_t vol_l, uint16_t vol_r, uint16_t pitch);

void SPU_ComecarAdiados(void) {
    uint32_t agora = NowVbl();
    for (int v = 0; v < SPU_MAX_VOICES; v++) {
        if (!s_adiado[v].ativo || s_adiado[v].vbl == agora) continue;
        s_adiado[v].ativo = 0;
        ConfigureVoiceHardware(v, s_adiado[v].addr, s_adiado[v].vl, s_adiado[v].vr, s_adiado[v].pitch);
        s_Voices[v].start_vbl = agora; /* o ENDX deste quadro ainda é o do som roubado */
    }
}

uint32_t SPU_AdiadosTotal(void) { return s_adiados_total; }

int SPU_AdiadosPendentes(void) {
    int n = 0;
    for (int v = 0; v < SPU_MAX_VOICES; v++) n += s_adiado[v].ativo;
    return n;
}

static void ReleaseEnded(int first, int count) {
    SPU_ComecarAdiados();
    uint32_t endx = ReadEndx();
    for (int i = first; i < first + count && i < SPU_MAX_VOICES; ++i) {
        /* ligada neste quadro: o bit ainda pode ser o do som anterior; a esperando o KEY_ON (P33) também não terminou */
        /* (14/11/2026) 2 quadros desde o KEY_ON, não só "outro quadro": o som ligado no fim do quadro N e lido logo
         * depois do VBlank (já no N+1) ainda via o ENDX do som anterior, e a voz saía livre na hora (o SPUGROUPTEST
         * reprovou assim: 2 vozes ocupadas viraram 1). O som de menos de 2 quadros fica ocupado 1 quadro a mais. */
        if (s_Voices[i].active && !s_adiado[i].ativo && (endx & (1u << i)) && NowVbl() - s_Voices[i].start_vbl >= 2u) {
            s_Voices[i].active = false;
            if (s_Telemetry.active_voice_count > 0) s_Telemetry.active_voice_count--;
        }
    }
}

static uint32_t s_pmon;

void SPU_SetPitchModulation(int voice, bool on) {
    if (voice <= 0 || voice >= SPU_MAX_VOICES) return; /* a voz 0 não tem modulação */
    if (on) s_pmon |= 1u << voice;
    else s_pmon &= ~(1u << voice);
#ifdef __mips__
    SPU_FM_MODE1 = (uint16_t)(s_pmon & 0xFFFFu);
    SPU_FM_MODE2 = (uint16_t)(s_pmon >> 16);
#endif
}

uint32_t SPU_PitchModulationMask(void) {
#ifdef __mips__
    return (uint32_t)SPU_FM_MODE1 | ((uint32_t)SPU_FM_MODE2 << 16);
#else
    return s_pmon;
#endif
}

uint32_t SPU_GroupActive(uint8_t group) {
    int first = SPU_GroupFirst(group), count = SPU_GroupSize(group);
    ReleaseEnded(first, count);
    uint32_t n = 0;
    for (int i = first; i < first + count; ++i) n += s_Voices[i].active ? 1u : 0u;
    return n;
}

static int FindFreeVoice(void) {
    for (int i = 0; i < SPU_MAX_VOICES; ++i) {
        if (!s_Voices[i].active) return i;
    }
    return -1;
}

static int StealLowestVolumeVoice(uint16_t req_vol_l, uint16_t req_vol_r) {
    uint32_t req_combined = ((uint32_t)req_vol_l + req_vol_r) >> 1;
    uint32_t min_combined = 0xFFFFFFFF;
    int victim = -1;

    for (int i = 0; i < SPU_MAX_VOICES; ++i) {
        uint32_t comb = ((uint32_t)s_Voices[i].volume_left + s_Voices[i].volume_right) >> 1;
        if (comb < min_combined) {
            min_combined = comb;
            victim = i;
        }
    }

    if (victim >= 0 && req_combined >= min_combined) {
        SPU_StopSound(victim); /* P33: só a conta; quem chama faz o Adiar (KEY_OFF e o KEY_ON no quadro seguinte) */
        return victim;
    }
    return -1;
}

static void ConfigureVoiceHardware(int voice, uint32_t spu_addr,
                                  uint16_t vol_l, uint16_t vol_r, uint16_t pitch) {
    SpuVoiceAttr v_attr;
    memset(&v_attr, 0, sizeof(v_attr));
    /* número do canal (0..23): antes era a máscara 1<<voz, e volume/pitch/endereço/ADSR iam para o canal
     * errado — da voz 5 em diante, para fora da área de vozes da SPU (DT-60) */
    v_attr.voice = (uint32_t)voice;
    v_attr.volume_left = (int16_t)vol_l;
    v_attr.volume_right = (int16_t)vol_r;
    Options_ScaleVoice(&v_attr.volume_left, &v_attr.volume_right); /* volume dos efeitos e mono (Opções) */
    v_attr.pitch = pitch;
    v_attr.addr = spu_addr;
    v_attr.a_mode = 0; /* Linear */
    v_attr.s_mode = 0;
    v_attr.r_mode = 0;
    v_attr.ar = 0;     /* Ataque imediato */
    v_attr.dr = 0;
    v_attr.sr = 0x3FFF;
    v_attr.rr = 3;     /* Liberacao suave anti-popping */

    SpuSetVoiceAttr(&v_attr);
    SpuSetKey(SPU_ON, (uint32_t)(1 << voice));
}

int SPU_PlaySound(uint16_t sound_id, uint16_t volume_left, uint16_t volume_right, uint16_t speed_q12) {
    if (sound_id >= TOTAL_GLOBAL_SOUNDS) return -1;
    if (s_SoundRate[sound_id] == 0) return -1; /* nada na Sound RAM: tocar seria tocar lixo (DT-58) */
    uint16_t pitch = SPU_PitchFromRate(s_SoundRate[sound_id], speed_q12);

    /* AU7 (PS1-A07-ERR-002): como o SPU_PlaySample, as vozes que já acabaram ficam livres antes da busca (antes uma
     * voz terminada parecia ocupada e um som era roubado sem precisar) */
    ReleaseEnded(0, SPU_MAX_VOICES);
    int voice = FindFreeVoice();
    bool roubada = false;
    if (voice < 0) {
        voice = StealLowestVolumeVoice(volume_left, volume_right);
        if (voice < 0) return -1; /* Som descartado pois todos sao mais prioritarios */
        roubada = true;
    }

    uint32_t spu_addr = g_SpuSoundTable[sound_id].spu_offset;
    if (roubada) Adiar(voice, spu_addr, volume_left, volume_right, pitch); /* P33: sem estalo */
    else ConfigureVoiceHardware(voice, spu_addr, volume_left, volume_right, pitch);

    s_Voices[voice].active = true;
    s_Voices[voice].sound_id = sound_id;
    s_Voices[voice].volume_left = volume_left;
    s_Voices[voice].volume_right = volume_right;
    s_Voices[voice].pitch = pitch;
    s_Voices[voice].spu_addr = spu_addr;
    /* AU7 (PS1-A07-ERR-002): o quadro do KEY_ON, a idade, a prioridade e o grupo, como nos outros caminhos. Antes o
     * start_vbl ficava o do som anterior da voz: o ReleaseEnded (que espera 2 quadros desde o KEY_ON para não ler o
     * ENDX do som antigo, 14/11) liberava a voz logo depois de ligar; e a prioridade e o grupo velhos entravam na
     * escolha da voz a roubar dentro dos grupos */
    s_Voices[voice].age_frames = ++s_play_seq;
    s_Voices[voice].start_vbl = NowVbl();
    s_Voices[voice].priority = (uint16_t)(volume_left > volume_right ? volume_left : volume_right);
    s_Voices[voice].group = SPU_GROUP_ANY;

    s_Telemetry.active_voice_count++;
    return voice;
}

int SPU_PlaySampleIn(uint8_t group, uint32_t spu_addr, uint32_t rate_hz, uint16_t volume_left, uint16_t volume_right,
                     uint16_t priority) {
    if (group == SPU_GROUP_ANY) return SPU_PlaySample(spu_addr, rate_hz, volume_left, volume_right);
    if (rate_hz == 0 || spu_addr < SPU_RAM_GLOBAL_START || group >= SPU_GROUP_COUNT) return -1;
    int first = s_group_first[group], count = s_group_size[group];
    ReleaseEnded(first, count);
    int voice = -1;
    bool roubada = false;
    for (int i = first; i < first + count; ++i) {
        if (!s_Voices[i].active) {
            voice = i;
            break;
        }
    }
    if (voice < 0) {
        roubada = true;
        /* grupo cheio: a de menor prioridade (no empate, a mais antiga) cede, se não for mais importante */
        int victim = first;
        for (int i = first + 1; i < first + count; ++i) {
            if (s_Voices[i].priority < s_Voices[victim].priority ||
                (s_Voices[i].priority == s_Voices[victim].priority && s_Voices[i].age_frames < s_Voices[victim].age_frames)) {
                victim = i;
            }
        }
        if (s_Voices[victim].priority > priority) return -1;
        SPU_StopSound(victim);
        voice = victim;
    }
    uint16_t pitch = SPU_PitchFromRate(rate_hz, SPU_DEFAULT_PITCH);
    if (roubada) Adiar(voice, spu_addr, volume_left, volume_right, pitch); /* P33: a voz roubada religa no quadro seguinte */
    else ConfigureVoiceHardware(voice, spu_addr, volume_left, volume_right, pitch);
    s_Voices[voice].active = true;
    s_Voices[voice].sound_id = 0xFFFF;
    s_Voices[voice].volume_left = volume_left;
    s_Voices[voice].volume_right = volume_right;
    s_Voices[voice].pitch = pitch;
    s_Voices[voice].spu_addr = spu_addr;
    s_Voices[voice].age_frames = ++s_play_seq;
    s_Voices[voice].start_vbl = NowVbl();
    s_Voices[voice].priority = priority;
    s_Voices[voice].group = group;
    s_Telemetry.active_voice_count++;
    return voice;
}

int SPU_PlayModulated(uint8_t group, uint32_t carrier_addr, uint32_t carrier_rate, uint32_t mod_addr, uint32_t mod_rate,
                      uint16_t volume_left, uint16_t volume_right) {
    if (group >= SPU_GROUP_COUNT || carrier_rate == 0 || mod_rate == 0) return -1;
    int first = s_group_first[group], count = s_group_size[group];
    ReleaseEnded(first, count);
    /* um par livre (n-1 moduladora, n som) dentro do grupo, sem a voz 0 como som */
    int carrier = -1;
    for (int v = first + 1; v < first + count; v++) {
        if (v >= 1 && !s_Voices[v - 1].active && !s_Voices[v].active) {
            carrier = v;
            break;
        }
    }
    if (carrier < 0) return -1;
    int mod = carrier - 1;
    SPU_SetPitchModulation(mod, false);
    SPU_SetPitchModulation(carrier, true);
    uint16_t vmax = volume_left > volume_right ? volume_left : volume_right;
    /* a moduladora em volume 0: a saída dela mexe no tom do som, mas não aparece na mistura */
    ConfigureVoiceHardware(mod, mod_addr, 0, 0, SPU_PitchFromRate(mod_rate, SPU_DEFAULT_PITCH));
    ConfigureVoiceHardware(carrier, carrier_addr, volume_left, volume_right, SPU_PitchFromRate(carrier_rate, SPU_DEFAULT_PITCH));
    for (int k = 0; k < 2; k++) {
        int v = k == 0 ? mod : carrier;
        s_Voices[v].active = true;
        s_Voices[v].sound_id = 0xFFFF;
        s_Voices[v].volume_left = k == 0 ? 0 : volume_left;
        s_Voices[v].volume_right = k == 0 ? 0 : volume_right;
        s_Voices[v].spu_addr = k == 0 ? mod_addr : carrier_addr;
        s_Voices[v].age_frames = ++s_play_seq;
        s_Voices[v].start_vbl = NowVbl();
        s_Voices[v].priority = vmax;
        s_Voices[v].group = group;
        s_Telemetry.active_voice_count++;
    }
    return carrier;
}

int SPU_PlaySample(uint32_t spu_addr, uint32_t rate_hz, uint16_t volume_left, uint16_t volume_right) {
    if (rate_hz == 0 || spu_addr < SPU_RAM_GLOBAL_START) return -1;
    uint16_t pitch = SPU_PitchFromRate(rate_hz, SPU_DEFAULT_PITCH);
    ReleaseEnded(0, SPU_MAX_VOICES);
    int voice = FindFreeVoice();
    bool roubada = false;
    if (voice < 0) {
        voice = StealLowestVolumeVoice(volume_left, volume_right);
        if (voice < 0) return -1;
        roubada = true;
    }
    if (roubada) Adiar(voice, spu_addr, volume_left, volume_right, pitch); /* P33: sem estalo */
    else ConfigureVoiceHardware(voice, spu_addr, volume_left, volume_right, pitch);
    s_Voices[voice].active = true;
    s_Voices[voice].sound_id = 0xFFFF; /* amostra do banco (não é da tabela global) */
    s_Voices[voice].volume_left = volume_left;
    s_Voices[voice].volume_right = volume_right;
    s_Voices[voice].pitch = pitch;
    s_Voices[voice].spu_addr = spu_addr;
    s_Voices[voice].age_frames = ++s_play_seq;
    s_Voices[voice].start_vbl = NowVbl();
    s_Voices[voice].priority = (uint16_t)(volume_left > volume_right ? volume_left : volume_right);
    s_Voices[voice].group = SPU_GROUP_ANY;
    s_Telemetry.active_voice_count++;
    return voice;
}

void SPU_StopSound(int voice) {
    if (voice < 0 || voice >= SPU_MAX_VOICES) return;
    if (!s_Voices[voice].active) return;

    SpuSetKey(SPU_OFF, (uint32_t)(1 << voice));
    s_adiado[voice].ativo = 0; /* P33: o som que esperava o KEY_ON também sai */
    s_Voices[voice].active = false;
    s_Voices[voice].sound_id = 0;
    s_Voices[voice].age_frames = 0;

    if (s_Telemetry.active_voice_count > 0) {
        s_Telemetry.active_voice_count--;
    }
}

void SPU_StopAllSounds(void) {
    SpuSetKey(SPU_OFF, 0x00FFFFFF);
    for (int i = 0; i < SPU_MAX_VOICES; ++i) {
        s_adiado[i].ativo = 0; /* P33 */
        s_Voices[i].active = false;
        s_Voices[i].sound_id = 0;
        s_Voices[i].age_frames = 0;
    }
    s_Telemetry.active_voice_count = 0;
}

#ifdef __mips__
/* 2 KB de zeros para limpar a área de trabalho por DMA (a Libref manda limpar antes de ligar: lixo vira ruído) */
static uint32_t s_ReverbZero[SPU_REVERB_ALIGN / 4] __attribute__((aligned(4)));
#endif

bool SPU_SetReverb(SpuReverbType type, int16_t depth) {
    int mode = (int)type;
    if (mode < 0 || mode >= SPU_REVERB_MODE_COUNT) return false;

#ifdef __mips__
    /* Desliga antes de mexer na área ou nos registradores (Libref: SpuReserveReverbWorkArea) */
    SPU_CTRL &= ~0x0080;
    SPU_REVERB_ON1 = 0;
    SPU_REVERB_ON2 = 0;
    SPU_REVERB_VOL_L = 0;
    SPU_REVERB_VOL_R = 0;
#endif

    if (mode == SPU_REVERB_OFF) {
        s_ReverbStart = SPU_RAM_TOTAL_SIZE;
        s_Telemetry.current_reverb = SPU_REVERB_OFF;
        s_Telemetry.reverb_depth = 0;
        return true;
    }

    uint32_t start = SPU_GetReverbWorkAreaStart(type);
    if (s_RoomAllocPtr > start || s_RoomZoneStart > start) {
        return false; /* amostras da sala ou do banco (H1) já ocupam o espaço que este modo precisa */
    }

#ifdef __mips__
    for (int i = 0; i < 32; ++i) {
        SPU_REVERB_CFG(i) = s_ReverbRegs[mode][i];
    }
    SpuSetReverbAddr(start);

    SpuSetTransferMode(SPU_TRANSFER_BY_DMA);
    for (uint32_t off = start; off < SPU_RAM_TOTAL_SIZE; off += SPU_REVERB_ALIGN) {
        SpuSetTransferStartAddr(off);
        SpuWrite(s_ReverbZero, SPU_REVERB_ALIGN);
        SpuIsTransferCompleted(SPU_TRANSFER_WAIT);
    }

    SPU_REVERB_VOL_L = (uint16_t)depth;
    SPU_REVERB_VOL_R = (uint16_t)depth;
    /* Todas as vozes passam pelo reverb do ambiente (o reverb é por sala no grafo) */
    SPU_REVERB_ON1 = 0xFFFF;
    SPU_REVERB_ON2 = 0x00FF;
    SPU_CTRL |= 0x0080;
#endif

    s_ReverbStart = start;
    s_Telemetry.current_reverb = type;
    s_Telemetry.reverb_depth = depth;
    return true;
}

bool SPU_InitReverbMode(SpuReverbType mode, int16_t depth) {
    return SPU_SetReverb(mode, depth);
}

uint32_t SPU_AllocRoomMemory(uint32_t size) {
    if (size == 0) return 0;
    uint32_t aligned_size = (size + 63) & ~63u; /* DMA da SPU em blocos de 64 bytes (DT-52) */

    uint32_t limit = s_RoomZoneStart + SPU_RAM_ROOM_SIZE;
    if (limit > s_ReverbStart) limit = s_ReverbStart; /* não invade a área do reverb (Echo/Delay passam de 64 KB) */
    if (s_RoomAllocPtr + aligned_size > limit) {
        return 0; /* Estouro de memoria na Zona de Sala */
    }

    uint32_t addr = s_RoomAllocPtr;
    s_RoomAllocPtr += aligned_size;
    s_Telemetry.room_allocated_bytes += aligned_size;
    return addr;
}

void SPU_SetRoomZoneStart(uint32_t addr) {
    addr = (addr + 63u) & ~63u;
    if (addr < SPU_RAM_ROOM_START) addr = SPU_RAM_ROOM_START;
    s_RoomZoneStart = addr;
    s_RoomAllocPtr = addr;
    s_Telemetry.room_allocated_bytes = 0;
}

uint32_t SPU_GetRoomZoneStart(void) { return s_RoomZoneStart; }

void SPU_ResetRoomMemory(void) {
    uint32_t fim = s_RoomAllocPtr;
    s_RoomAllocPtr = s_RoomZoneStart;
    s_Telemetry.room_allocated_bytes = 0;

    /* Interrompe vozes que estavam reproduzindo amostras da zona de sala (só o que foi alocado: o banco fica antes) */
    for (int i = 0; i < SPU_MAX_VOICES; ++i) {
        if (s_Voices[i].active &&
            s_Voices[i].spu_addr >= s_RoomZoneStart &&
            s_Voices[i].spu_addr < fim) {
            SPU_StopSound(i);
        }
    }
}

void SPU_Update(void) {
    SPU_ComecarAdiados(); /* P33 */
    for (int i = 0; i < SPU_MAX_VOICES; ++i) {
        if (s_Voices[i].active) {
            s_Voices[i].age_frames++;
        }
    }
}

int SPU_PlayVoz(uint8_t group, uint32_t spu_addr, uint16_t pitch, uint16_t volume, uint16_t ar, uint16_t rr) {
    int voice = SPU_PlaySampleIn(group, spu_addr, 11025u, volume, volume, 0x7FFF);
    if (voice < 0) return voice;
#ifdef __mips__
    SpuSetVoicePitch(voice, pitch);
    /* o sustain como o de sempre (nível cheio, a queda mais lenta); só o ataque e a soltura mudam */
    SpuSetVoiceADSR(voice, ar & 0x7Fu, 0, 0x7Fu, rr & 0x1Fu, 0xF);
#else
    (void)ar;
    (void)rr;
#endif
    s_Voices[voice].pitch = pitch;
    return voice;
}

void SPU_SetVoicePitch(int voice, uint16_t pitch) {
    if (voice < 0 || voice >= SPU_MAX_VOICES || !s_Voices[voice].active) return;
#ifdef __mips__
    SpuSetVoicePitch(voice, pitch);
#endif
    s_Voices[voice].pitch = pitch;
}

void SPU_SetVoiceVolume(int voice, uint16_t volume_left, uint16_t volume_right) {
    if (voice < 0 || voice >= SPU_MAX_VOICES) return;
    int16_t l = (int16_t)volume_left, r = (int16_t)volume_right;
    Options_ScaleVoice(&l, &r); /* o volume dos efeitos e o mono das Opções, como no começo do som */
#ifdef __mips__
    SPU_CH_VOL_L(voice) = (uint16_t)l;
    SPU_CH_VOL_R(voice) = (uint16_t)r;
#endif
    s_Voices[voice].volume_left = volume_left;
    s_Voices[voice].volume_right = volume_right;
    s_Voices[voice].priority = volume_left > volume_right ? volume_left : volume_right;
}

const SpuVoiceState* SPU_GetVoiceState(int voice) {
    if (voice < 0 || voice >= SPU_MAX_VOICES) return NULL;
    return &s_Voices[voice];
}

const SpuTelemetry* SPU_GetTelemetry(void) {
    return &s_Telemetry;
}

bool SPU_UploadVAGToRam(uint32_t spu_addr, const uint8_t *data, uint32_t size) {
    if (!data || size < 48) return false;
    return SPU_UploadSample(spu_addr, data + 48, size - 48);
}

/* ------------------------------------------------------------------ Interpolacao de reverb por zonas (Q12, zero float) */
typedef struct {
    int32_t x0, z0, x1, z1;
    int32_t border_u;
    SpuReverbType mode;
    uint16_t depth;
    uint8_t used;
    uint8_t pad;
} Ps1ReverbZone;

static Ps1ReverbZone s_rev_zones[SPU_REVERB_ZONES_MAX];
static int s_rev_zone_count;
static uint16_t s_rev_depth_cur;
static SpuReverbType s_rev_mode_cur = SPU_REVERB_OFF;

void SPU_ReverbZoneClear(void) {
    memset(s_rev_zones, 0, sizeof(s_rev_zones));
    s_rev_zone_count = 0;
    s_rev_depth_cur = 0;
    s_rev_mode_cur = SPU_REVERB_OFF;
}

int SPU_ReverbZoneAdd(int32_t x0, int32_t z0, int32_t x1, int32_t z1,
                      SpuReverbType mode, uint16_t depth, int32_t border_u) {
    if (s_rev_zone_count >= SPU_REVERB_ZONES_MAX) return -1;
    Ps1ReverbZone *z = &s_rev_zones[s_rev_zone_count];
    z->x0 = x0 < x1 ? x0 : x1;
    z->x1 = x1 > x0 ? x1 : x0;
    z->z0 = z0 < z1 ? z0 : z1;
    z->z1 = z1 > z0 ? z1 : z0;
    z->border_u = border_u > 0 ? border_u : 1024;
    z->mode = mode;
    z->depth = depth > SPU_MAX_VOLUME ? SPU_MAX_VOLUME : depth;
    z->used = 1;
    return s_rev_zone_count++;
}

static uint32_t IsqrtU32(uint32_t n) {
    uint32_t x = n, c = 0, d = 1u << 30;
    while (d > n) d >>= 2;
    while (d != 0) {
        if (x >= c + d) { x -= c + d; c = (c >> 1) + d; }
        else c >>= 1;
        d >>= 2;
    }
    return c;
}

uint16_t SPU_ReverbZoneUpdate(int32_t px, int32_t pz, uint16_t step_max, SpuReverbType *out_mode) {
    int32_t best_w = 0;
    int best_i = -1;
    for (int i = 0; i < s_rev_zone_count; i++) {
        const Ps1ReverbZone *z = &s_rev_zones[i];
        if (!z->used) continue;
        int32_t dx = px < z->x0 ? z->x0 - px : (px > z->x1 ? px - z->x1 : 0);
        int32_t dz = pz < z->z0 ? z->z0 - pz : (pz > z->z1 ? pz - z->z1 : 0);
        int32_t w;
        if (dx == 0 && dz == 0) {
            w = 4096;
        } else {
            uint32_t dist = IsqrtU32((uint32_t)(dx * dx + dz * dz));
            if ((int32_t)dist >= z->border_u) w = 0;
            else w = (int32_t)(((int64_t)(z->border_u - (int32_t)dist) * 4096) / z->border_u);
        }
        if (w > best_w) { best_w = w; best_i = i; }
    }
    uint16_t target = best_i >= 0 ? (uint16_t)(((uint32_t)s_rev_zones[best_i].depth * (uint32_t)best_w) >> 12) : 0;
    SpuReverbType target_mode = best_i >= 0 ? s_rev_zones[best_i].mode : SPU_REVERB_OFF;

    if (s_rev_mode_cur != target_mode) {
        if (s_rev_depth_cur <= 256u) {
            s_rev_mode_cur = target_mode;
        } else {
            target = 0;
        }
    }
    if (step_max == 0) {
        s_rev_depth_cur = target;
    } else if (s_rev_depth_cur < target) {
        uint32_t next = (uint32_t)s_rev_depth_cur + step_max;
        s_rev_depth_cur = next > target ? target : (uint16_t)next;
    } else if (s_rev_depth_cur > target) {
        s_rev_depth_cur = s_rev_depth_cur > (uint16_t)(target + step_max) ? (uint16_t)(s_rev_depth_cur - step_max) : target;
    }
    if (out_mode) *out_mode = s_rev_mode_cur;
    return s_rev_depth_cur;
}

int SPU_ReverbZoneSelfTest(char *msg, int max) {
    SPU_ReverbZoneClear();
    SPU_ReverbZoneAdd(0, 0, 4096, 4096, SPU_REVERB_HALL, 8000, 2048);
    SpuReverbType m = SPU_REVERB_OFF;
    uint16_t d0 = SPU_ReverbZoneUpdate(10000, 1000, 0, &m);
    uint16_t d1 = SPU_ReverbZoneUpdate(5120, 1000, 0, &m); /* 50% da borda */
    uint16_t d2 = SPU_ReverbZoneUpdate(2000, 2000, 0, &m); /* dentro */
    int ok = (d0 == 0 && d1 >= 3900 && d1 <= 4100 && d2 == 8000 && m == SPU_REVERB_HALL);
    SPU_ReverbZoneClear();
    snprintf(msg, (size_t)max, "fora=%u borda50=%u dentro=%u modo=%d", (unsigned)d0, (unsigned)d1, (unsigned)d2, (int)m);
    return ok;
}
