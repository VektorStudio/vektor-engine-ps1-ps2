/*
 * A voz por fonema dos NPCs (Bloco 3, 29/10): ver voz.h.
 */
#define _PSXGTE_NO_INLINE_NORMALCLIP 1
#include "voz.h"
#include "lipsync.h"
#include "sound_bank.h"
#include "spu_audio.h"

/* o tom de cada timbre (Hz) e o ataque do ADSR (o campo de 7 bits do ADSR1: o deslocamento << 2 | o passo; quanto maior,
 * mais lento) */
static const struct {
    uint16_t hz;
    uint8_t ar;
    uint8_t vol;    /* % do volume do espaço FONEMA */
    uint8_t treme;  /* o tremor do tom (unidades de pitch) */
} k_timbre[VOZ_TIMBRES] = {
    { 105, 0x20, 100, 0 },  /* homem */
    { 205, 0x20, 95, 0 },   /* mulher */
    { 135, 0x2C, 85, 40 },  /* idoso: trêmulo, o ataque lento */
    { 62, 0x18, 110, 60 },  /* monstro: o tom treme irregular */
    { 150, 0x10, 70, 0 },   /* rádio: mais baixo, picotado */
};

/* o desvio de cada vogal no pitch (a abertura muda o tom da fala: o i um pouco mais alto, o u mais baixo) */
static const int16_t k_vogal[5] = { 0, 16, 40, -16, -32 };
/* a abertura da boca de cada fonema (0..63, a escala do lip-sync) */
static const uint8_t k_boca[VOZ_FONEMAS] = { 63, 44, 26, 44, 22, 0, 18, 10, 6, 12, 0, 14, 20, 24, 30, 0 };

static struct {
    uint8_t timbre, ativa, boca;
    int8_t canal;
    const CharModel *falante;
    int ultimo;
    uint16_t pitch;
    uint32_t tocados, letra, quadro;
} s_v = { VOZ_SEM_VOZ, 0, 0, -1, NULL, VOZ_SILENCIO, 0, 0, 0, 0 };

static uint32_t minuscula(uint32_t c) {
    if (c >= 'A' && c <= 'Z') return c + 32u;
    if (c >= 0xC0u && c <= 0xDEu && c != 0xD7u) return c + 32u; /* as maiúsculas com acento do Latin-1 */
    return c;
}

int Voz_Fonema(uint32_t cp, uint32_t prox) {
    uint32_t c = minuscula(cp), p = minuscula(prox);
    switch (c) {
    case 'a': case 0xE1: case 0xE0: case 0xE2: case 0xE3: case 0xE4: return VOZ_FN_A;
    case 'e': case 0xE9: case 0xEA: case 0xE8: case 0xEB: return VOZ_FN_E;
    case 'i': case 0xED: case 0xEC: case 0xEE: case 0xEF: case 'y': return VOZ_FN_I;
    case 'o': case 0xF3: case 0xF4: case 0xF5: case 0xF2: case 0xF6: return VOZ_FN_O;
    case 'u': case 0xFA: case 0xF9: case 0xFB: case 0xFC: case 'w': return VOZ_FN_U;
    case 'm': return VOZ_FN_M;
    case 'n': return p == 'h' ? VOZ_FN_I : VOZ_FN_N; /* o "nh" soa perto de um i nasal */
    case 's': case 'z': case 0xE7: return VOZ_FN_S;
    case 'c': return p == 'h' ? VOZ_FN_X : (p == 'e' || p == 'i' || p == 0xE9 || p == 0xEA || p == 0xED) ? VOZ_FN_S : VOZ_FN_K;
    case 'f': case 'v': return VOZ_FN_F;
    case 'x': case 'j': return VOZ_FN_X;
    case 'g': return (p == 'e' || p == 'i' || p == 0xE9 || p == 0xEA || p == 0xED) ? VOZ_FN_X : VOZ_FN_K;
    case 'k': case 'q': return VOZ_FN_K;
    case 'p': return VOZ_FN_P;
    case 't': case 'd': return VOZ_FN_T;
    case 'b': return VOZ_FN_B;
    case 'l': return p == 'h' ? VOZ_FN_I : VOZ_FN_L;
    case 'r': return VOZ_FN_R;
    case ',': case '.': case ';': case ':': case '!': case '?': return VOZ_PAUSA;
    default: return VOZ_SILENCIO; /* o h, o espaço, os números e os sinais */
    }
}

uint16_t Voz_Pitch(uint8_t timbre, int f, int32_t ate_fim, uint32_t letra) {
    if (timbre >= VOZ_TIMBRES) timbre = VOZ_HOMEM;
    /* 84 amostras por ciclo: o pitch (4096 = 44100 amostras por segundo) é o tom x 84 x 4096 / 44100 */
    int32_t p = (int32_t)k_timbre[timbre].hz * 84 * 4096 / 44100;
    if (f >= VOZ_FN_S && f <= VOZ_FN_X) return 0x1000; /* o chiado: o ruído no tom cheio (não muda com quem fala) */
    if (f >= VOZ_FN_P && f <= VOZ_FN_K) return 0x0C00; /* o estalo das plosivas surdas */
    if (f >= VOZ_FN_A && f <= VOZ_FN_U) p += k_vogal[f];
    /* a frase cai devagar (a declinação natural: 2 por letra, até -48) */
    int32_t cai = (int32_t)letra * 2;
    p -= cai > 48 ? 48 : cai;
    /* a pergunta sobe nas últimas letras antes do "?" (sobe mais quanto mais perto) */
    if (ate_fim >= 0 && ate_fim < VOZ_PERGUNTA_LETRAS)
        p += VOZ_PERGUNTA_SOBE * (VOZ_PERGUNTA_LETRAS - ate_fim) / VOZ_PERGUNTA_LETRAS;
    if (p < 0x100) p = 0x100;
    if (p > 0x3FFF) p = 0x3FFF;
    return (uint16_t)p;
}

static void soltar(void) {
    if (s_v.canal >= 0) {
        SPU_StopSound(s_v.canal);
        s_v.canal = -1;
    }
}

void Voz_Comecar(uint8_t timbre, const CharModel *falante) {
    soltar();
    s_v.timbre = timbre < VOZ_TIMBRES ? timbre : VOZ_HOMEM;
    s_v.falante = falante;
    s_v.ativa = 1;
    s_v.boca = 0;
    s_v.letra = 0;
    s_v.ultimo = VOZ_SILENCIO;
}

void Voz_Letra(uint32_t cp, uint32_t prox, int32_t ate_pergunta, int exclama) {
    if (!s_v.ativa) return;
    int f = Voz_Fonema(cp, prox);
    if (f < 0) {
        /* o espaço e a pontuação: a voz cala e a boca fecha; a pausa começa a frase de novo (a declinação volta) */
        soltar();
        s_v.boca = 0;
        if (f == VOZ_PAUSA) s_v.letra = 0;
        s_v.ultimo = f;
        return;
    }
    s_v.letra++;
    int idx = SoundBank_Find("FONEMA");
    uint32_t base = idx >= 0 ? SoundBank_Address(idx) : 0;
    uint16_t pitch = Voz_Pitch(s_v.timbre, f, ate_pergunta, s_v.letra);
    s_v.ultimo = f;
    s_v.pitch = pitch;
    s_v.boca = k_boca[f];
    if (!base) return; /* o banco sem o FONEMA: a boca mexe, sem som */
    uint32_t vol = (uint32_t)g_SoundBank[idx].volume * k_timbre[s_v.timbre].vol / 100u;
    if (exclama) vol = vol * 5u / 4u;
    if (vol > 100u) vol = 100u;
    uint16_t v = (uint16_t)(vol * 0x3FFFu / 100u);
    soltar();
    s_v.canal = (int8_t)SPU_PlayVoz(SPU_GROUP_CENA, base + (uint32_t)f * VOZ_FN_BYTES, pitch, v, exclama ? 0u : k_timbre[s_v.timbre].ar, 6u);
    if (s_v.canal >= 0) s_v.tocados++;
}

void Voz_Parar(void) {
    soltar();
    s_v.ativa = 0;
    s_v.boca = 0;
    s_v.falante = NULL;
}

void Voz_Quadro(void) {
    s_v.quadro++;
    if (!s_v.ativa || s_v.canal < 0) return;
    uint8_t t = k_timbre[s_v.timbre].treme;
    if (!t || s_v.ultimo < 0 || (s_v.ultimo >= VOZ_FN_S && s_v.ultimo <= VOZ_FN_K)) return;
    int32_t d;
    if (s_v.timbre == VOZ_MONSTRO) {
        /* o tremor irregular: um passo pseudoaleatório por quadro */
        uint32_t h = s_v.quadro * 1103515245u + 12345u;
        d = (int32_t)((h >> 16) % (2u * t + 1u)) - t;
    } else {
        /* o trêmulo do idoso: um triângulo de 6 quadros para cada lado (5 por segundo a 60 Hz) */
        int32_t ph = (int32_t)(s_v.quadro % 12u);
        d = (ph < 6 ? ph : 12 - ph) * 2 * t / 6 - t;
    }
    int32_t p = (int32_t)s_v.pitch + d;
    SPU_SetVoicePitch(s_v.canal, (uint16_t)(p < 0x100 ? 0x100 : p));
}

int Voz_Falando(void) { return s_v.ativa; }
uint8_t Voz_Timbre(void) { return s_v.timbre; }
const CharModel *Voz_Falante(void) { return s_v.ativa ? s_v.falante : NULL; }

int32_t Voz_MandibulaFor(const CharModel *model) {
    if (!s_v.ativa || !model || model != s_v.falante) return 0;
    return LipSync_JawQ12(s_v.boca);
}

int Voz_Canal(void) { return s_v.canal; }
int Voz_UltimoFonema(void) { return s_v.ultimo; }
uint16_t Voz_UltimoPitch(void) { return s_v.pitch; }
uint32_t Voz_Tocados(void) { return s_v.tocados; }
