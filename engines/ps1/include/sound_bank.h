/**
 * ==============================================================================
 * PS1 ENGINE - SONS DO JOGO (BANCO DE EFEITOS NA SPU)
 * ==============================================================================
 * Os espaços de som (tiro, passo, jogador ferido, porta, menu...) são escolhidos no Studio (aba Sons) a partir da
 * biblioteca de sons local e convertidos para VAG (\ASSETS\AUDIO\M_<ID>.VAG). src/sound_bank_data.c (gerado, fora
 * do git) lista os que existem; sem ele vale o banco vazio de sound_bank.c e o jogo fica sem esses sons.
 * Área da Sound RAM: 0x1800 (fim dos sons globais) até 0x60000 (378 KB). Depois dos espaços vêm os sustos do
 * music.json (\ASSETS\AUDIO\S_<ID>.VAG), tocados pelo id como os outros.
 * ==============================================================================
 */

#ifndef SOUND_BANK_H
#define SOUND_BANK_H

#include <stdint.h>
#include "spu_audio.h"

typedef struct {
    const char *id;        /* "TIRO", "PASSO", ... (GameSounds.Slots no Core) */
    const char *cd_path;   /* "\\ASSETS\\AUDIO\\M_TIRO.VAG;1" */
    uint32_t    rate;      /* Hz */
    uint16_t    volume;    /* 0..100 */
    uint32_t    bytes;     /* dados ADPCM */
    uint32_t variation; /* variação de tom a cada vez que toca, em centésimos de semitom (0 = sempre igual) */
    uint8_t     group;     /* grupo de vozes (SPU_GROUP_*: interface, jogador, inimigos, ambiente, cena) */
} SoundBankEntry;

extern const SoundBankEntry g_SoundBank[];
extern const uint32_t       g_SoundBankCount;

#define SOUND_BANK_SPU_START 0x1800
#define SOUND_BANK_SPU_END   0x60000 /* o teto de sempre (o eco maior, 96 KB, cabe acima) */

/* H1: o teto do banco neste projeto (o build calcula pelo maior eco das salas: com eco pequeno, os sons ganham o espaço
 * que o eco não usa). Sem o banco gerado vale SOUND_BANK_SPU_END. */
extern const uint32_t g_SoundBankSpuEnd;

/* Lê os VAG do CD para a Sound RAM e confere lendo de volta. Devolve quantos foram carregados. */
int SoundBank_Init(void);
uint32_t SoundBank_Loaded(void);

/* H1: o primeiro endereço da Sound RAM depois do banco carregado */
uint32_t SoundBank_End(void);
/* Índice do som pelo id, ou -1 se não existe ou não foi carregado. */
int SoundBank_Find(const char *id);
/* Toca o som pelo id com o volume dele (escala 0..100 extra). Devolve a voz ou -1 (sem som: nada acontece). */
int Sound_Play(const char *id);
int Sound_PlayScaled(const char *id, uint16_t volume_percent);
/* Troca o volume de uma voz que já toca o som id (o laço da tensão da música, D1). */
void Sound_SetVoiceScaled(int voice, const char *id, uint16_t volume_percent);

/*
 * Som no mundo: o ouvinte (o jogador, com a frente dele em Q12) e a posição do som (unidades, 1 m = 1024). Volume
 * pela distância (cheio até SOUND_NEAR, some em SOUND_FAR: aí nem toca) e pan pela direção (direita/esquerda de quem
 * ouve). A prioridade na disputa por voz é o volume já com a distância: o som de longe não cala o de perto.
 */
#define SOUND_NEAR (2 * 1024)
#define SOUND_FAR  (24 * 1024)
void Sound_SetListener(int32_t x, int32_t z, int32_t front_x, int32_t front_z);
int  Sound_PlayAt(const char *id, int32_t x, int32_t z);
/*
 * O som atrás da parede (item 52b): Sound_PlayAt lança 1 raio entre quem ouve e o som (a função do jogo, contra a
 * colisão da sala: Collision_LineOfSight); com a parede no meio, o som sai com SOUND_OCCLUDED_Q12 do volume (a SPU do
 * PS1 não tem filtro por voz: só o volume). No máximo SOUND_RAYS_PER_FRAME raios por quadro (o Sound_SetListener do
 * quadro zera a conta): os sons além disso tocam sem o raio, como antes. O volume abafado é escolha do jogo (40%, uns
 * 8 dB a menos), não valor de hardware.
 */
#define SOUND_RAYS_PER_FRAME 4
#define SOUND_OCCLUDED_Q12   1638 /* 40% do volume (Q12) */
/* fn(x0, z0, x1, z1) = 1 se a linha está livre, 0 se há parede no meio; NULL desliga. */
void Sound_SetOccluder(int (*fn)(int32_t x0, int32_t z0, int32_t x1, int32_t z1));
/* Os volumes de um som de volume vol em (x, z) com o raio (o que o Sound_PlayAt usa): 1 = abafado, 0 = à vista ou sem
 * raio, -1 = longe demais (os dois 0). Conta no limite de raios do quadro. */
int Sound_PlaceGains(int32_t x, int32_t z, uint16_t vol, uint16_t *left, uint16_t *right);
/* Raios lançados desde o começo, quantos acharam parede e quantos sons ficaram sem raio (o limite do quadro). */
void Sound_RayStats(uint32_t *rays, uint32_t *blocked, uint32_t *skipped);
/*
 * O som abafado (DT-181): a SPU não tem filtro por voz, então o abafado mais grave é uma CÓPIA do som feita no PC com
 * um passa-baixa (o Studio grava "abafar" no sounds.json; a cópia entra no banco como "<ID>~", A_<ID>.VAG no CD, e
 * ocupa a Sound RAM dela). Com a parede no meio, Sound_PlayAt toca a cópia (com os 40% de volume de sempre); sem a
 * cópia, só o volume baixa, como antes. A cópia vale para o som inteiro: um som longo que fica atrás da parede depois
 * de começar só muda o volume (Sound_PlacedUpdate).
 */
int SoundBank_Muffled(int index);          /* índice da cópia abafada do som, ou -1 */
uint32_t Sound_MuffledPlayed(void);        /* quantas vezes a cópia abafada tocou (autoteste) */
/*
 * Os sons longos com lugar (DT-182): Sound_PlayAt guarda o som que dura SOUND_PLACED_MIN_VBL quadros ou mais (até
 * SOUND_PLACED_MAX ao mesmo tempo; cheio, sai o que acaba primeiro). Sound_PlacedUpdate (uma vez por quadro, depois do
 * Sound_SetListener) refaz o volume e o lado pela posição de quem ouve e lança o raio da parede de cada um a cada
 * SOUND_PLACED_RAY_EVERY quadros, dentro do limite de SOUND_RAYS_PER_FRAME; o volume anda metade do caminho por quadro
 * (sem estalo). Os sons curtos (passos, golpes) seguem com o volume do começo. Sound_PlacedMove muda o lugar do som.
 */
#define SOUND_PLACED_MAX       4
#define SOUND_PLACED_MIN_VBL   45  /* 3/4 de segundo */
#define SOUND_PLACED_RAY_EVERY 4
uint32_t Sound_PlacedUpdate(uint32_t vblanks); /* devolve quantos sons foram refeitos */
void Sound_PlacedMove(int voice, int32_t x, int32_t z);
/*
 * P28 (14/11/2026): o Doppler dos sons longos com lugar, desligado por padrão (Sound_SetDoppler). A cada quadro, a
 * velocidade com que o som e quem ouve se aproximam (pela distância de um quadro para o outro) muda o pitch da voz:
 * pitch = base * (1 + v / c), c = 343 m/s, entre SOUND_DOPPLER_MIN_Q12 e SOUND_DOPPLER_MAX_Q12 (o carro que passa
 * fica mais agudo chegando e mais grave indo embora). O pitch anda metade do caminho por quadro. O PS2 não tem (DT-482).
 */
#define SOUND_DOPPLER_MIN_Q12 3277 /* 0,8 */
#define SOUND_DOPPLER_MAX_Q12 5120 /* 1,25 */
void Sound_SetDoppler(int on);
int Sound_DopplerOn(void);
/* O fator (Q12) pela velocidade de aproximação em unidades por segundo (+ = chegando). */
uint32_t Sound_DopplerQ12(int32_t v_ups);
/* O pitch do começo e o de agora do som com lugar na voz (1 = está na lista). */
int Sound_PlacedPitch(int voice, uint16_t *base, uint16_t *agora);
/*
 * H2 (11/11/2026): o som da sala ao lado. O som nasce do outro lado de uma porta e chega por ela: o volume pela soma
 * das distâncias (de quem ouve até o meio da porta, mais "alem" unidades do outro lado até o som), o lado (pan) pela
 * direção da porta. Com a porta fechada, a cópia abafada do som (DT-181) e SOUND_DOOR_CLOSED_Q12 do volume (-12 dB:
 * 1/4; o mesmo dos 6 dB por metade do volume da SPU, linear). Sem raio de parede (a porta é a passagem). -1 = longe
 * demais ou sem o som. O som do inimigo da sala ao lado (main.c) usa este.
 */
#define SOUND_DOOR_CLOSED_Q12 1024
int Sound_PlayThroughDoor(const char *id, int32_t door_x, int32_t door_z, int32_t alem, int fechada);
uint32_t Sound_PlacedCount(void);
int Sound_PlacedBlocked(int voice);            /* 1 = atrás da parede, 0 = à vista, -1 = a voz não está na lista */
/* Volumes esquerdo e direito de um som de volume vol na posição (x, z) (0..vol; para o autoteste). */
void Sound_SpatialGains(int32_t x, int32_t z, uint16_t vol, uint16_t *left, uint16_t *right);
/* Som com o tom modulado por outro (vibrato/sirene: a moduladora toca muda na voz de antes). Grupo do som. */
int  Sound_PlayModulated(const char *id, const char *modulator_id);
/* Toca num grupo escolhido (as cenas usam SPU_GROUP_CENA) ou em qualquer voz (SPU_GROUP_ANY: autoteste). */
int  Sound_PlayInGroup(const char *id, uint8_t group, uint16_t volume_percent);
/* Endereço na Sound RAM e duração em quadros de vídeo (para o autoteste). */
uint32_t SoundBank_Address(int index);
uint32_t SoundBank_DurationVblanks(int index, uint32_t video_hz);

#endif /* SOUND_BANK_H */
