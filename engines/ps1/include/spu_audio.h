/**
 * ==============================================================================
 * PS1 ENGINE - GESTOR DE SOUND RAM E CANAIS SPU (CAPÍTULO 2 - SDD)
 * ==============================================================================
 * Gerenciador de hardware para a Sound Processing Unit (SPU) do PlayStation 1.
 * Hardware Target: Sony PlayStation 1 (MIPS R3000A / PSn00bSDK).
 *
 * Restrições e Limites de Silício:
 * - 512 KB de Sound RAM (524.288 bytes contíguos de 0x00000 a 0x7FFFF).
 * - Particionamento rígido de memória:
 *   * Zona Baixa (0x0000 - 0x0FFF): 4 KB reservados pelo sistema de hardware.
 *   * Zona Global (0x1000 - 0x5FFFF): 380 KB para efeitos globais (passos, tiros, UI) e os sustos do music.json.
 *   * Zona de Sala (0x60000 - 0x66FFF): 28 KB para amostras dinâmicas de cenário (abaixo do maior reverb).
 *     Antes ia até 0x6FFFF e cruzava o reverb Echo/Delay (topo - 98368 bytes = 0x67FC0).
 *   * Reverb Work Area: no TOPO da RAM, do tamanho exigido pelo modo (de 8000 bytes no Studio A a
 *     98368 bytes no Echo/Delay, tabela oficial da Sony). Ver SPU_GetReverbWorkAreaStart().
 * - 24 Canais de Hardware independentes com volume estéreo e pitch ADPCM.
 * - Voice Stealing com política determinística baseada no menor volume de voz.
 * - Transferência direta via DMA Canal 4 (SPU DMA) em blocos alinhados a 16 bytes.
 * - Zero Float / Double (Aritmética estritamente inteira e ponto fixo).
 * - Zero Malloc / Free no loop principal de gameplay.
 * ==============================================================================
 */

#ifndef SPU_AUDIO_H
#define SPU_AUDIO_H

#include <stdint.h>
#include <stdbool.h>
#include <stddef.h>
#include "assets_audio.h"

/* Capacidade e Partições da Sound RAM (512 KB Total) */
#define SPU_RAM_TOTAL_SIZE            (512 * 1024)  /* 524.288 bytes totais */
#define SPU_RAM_SYSTEM_RESERVED       0x1000        /* 4 KB (0x0000 - 0x0FFF) */
#define SPU_RAM_GLOBAL_START          0x1000        /* Início da zona de efeitos globais */
#define SPU_RAM_GLOBAL_SIZE           0x5F000       /* 380 KB (0x1000 - 0x5FFFF) */
#define SPU_RAM_ROOM_START            0x60000       /* Início da zona dinâmica de sala */
#define SPU_RAM_ROOM_SIZE             0x7000        /* 28 KB (0x60000 - 0x66FFF) */
/* Início da área de reverb para os modos de até 64 KB (Room a Space). Echo e Delay usam mais: a área real
 * começa em SPU_GetReverbWorkAreaStart() e o alocador de sala nunca passa dela (DT-14/DT-46). */
#define SPU_RAM_REVERB_START          0x70000
#define SPU_RAM_REVERB_SIZE           0x10000

#define SPU_MAX_VOICES                24            /* 24 vozes de hardware da SPU */
#define SPU_MAX_VOLUME                0x3FFF        /* Volume estéreo máximo por canal */
#define SPU_DEFAULT_PITCH             4096          /* 4096 = 44,1 kHz (1.0x) */

/**
 * Modos de Reverberação Nativos da SPU
 */
typedef enum {
    /* Numeração oficial da libspu (SPU_REV_MODE_*), a mesma que o Studio grava no grafo de salas.
     * Antes HALL era 4, SPACE 5 e ECHO 6: uma sala "Hall" do Studio tocava como Space (DT-50). */
    SPU_REVERB_OFF = 0,
    SPU_REVERB_ROOM = 1,
    SPU_REVERB_STUDIO_SMALL = 2,
    SPU_REVERB_STUDIO_MEDIUM = 3,
    SPU_REVERB_STUDIO_LARGE = 4,
    SPU_REVERB_HALL = 5,
    SPU_REVERB_SPACE = 6,
    SPU_REVERB_ECHO = 7,
    SPU_REVERB_DELAY = 8,
    SPU_REVERB_PIPE = 9,
    SPU_REVERB_STUDIO = 2 /* Alias de compatibilidade */
} SpuReverbType;

#define SPU_REVERB_MODE_COUNT 10

/**
 * Estado Individual de cada uma das 24 Vozes da SPU
 */
typedef struct {
    bool     active;
    uint16_t sound_id;
    uint16_t volume_left;   /* 0..0x3FFF */
    uint16_t volume_right;  /* 0..0x3FFF */
    uint16_t pitch;         /* 4096 = 1.0x */
    uint32_t spu_addr;      /* Endereço base na SPU RAM */
    uint32_t age_frames;    /* ordem de início (o mais antigo é roubado primeiro no empate) */
    uint16_t priority;      /* volume já com a distância: quem tem menos cede a voz */
    uint8_t  group;         /* grupo de vozes (SPU_GROUP_*) */
    uint32_t start_vbl;     /* quadro em que ligou: o ENDX só vale 2 quadros depois (antes ainda pode mostrar o fim anterior) */
} SpuVoiceState;

/*
 * Grupos de vozes: as 24 vozes da SPU são repartidas de forma fixa, para um tipo de som nunca calar outro (os
 * passos não roubam a voz do menu, 8 inimigos atacando não calam o susto). Dentro do grupo, cheio, o som novo rouba
 * a voz de menor prioridade (volume com a distância) se tiver prioridade igual ou maior; senão não toca.
 */
#define SPU_GROUP_INTERFACE 0   /* vozes 0-1: menu */
#define SPU_GROUP_JOGADOR   1   /* vozes 2-7: tiro, passos, dano, itens, portas */
#define SPU_GROUP_INIMIGOS  2   /* vozes 8-15: ataques, dano e morte dos inimigos */
#define SPU_GROUP_AMBIENTE  3   /* vozes 16-21: sustos e sons da sala */
#define SPU_GROUP_CENA      4   /* vozes 22-23: sons das cenas (cutscenes) */
#define SPU_GROUP_COUNT     5
#define SPU_GROUP_ANY       0xFF /* qualquer voz (autoteste do banco inteiro) */

/**
 * Telemetria e Diagnóstico da Sound RAM e Canais
 */
typedef struct {
    uint32_t room_allocated_bytes;
    uint16_t active_voice_count;
    uint16_t dma_transfers_count;
    SpuReverbType current_reverb;
    int16_t  reverb_depth;
} SpuTelemetry;

#ifdef __cplusplus
extern "C" {
#endif

/* Inicializa o hardware de som via PSn00bSDK (SpuInit, SpuSetCommonAttr) e zera as 24 vozes */
void SPU_Init(void);

/* Transfere amostra VAG/ADPCM para a SPU RAM via DMA Canal 4 (SpuWrite) com alinhamento a 16 bytes */
bool SPU_UploadSample(uint32_t spu_addr, const uint8_t *data, uint32_t size);

/* Dispara efeito sonoro, alocando voz livre ou aplicando Voice Stealing na voz de menor volume.
 * speed_q12 = velocidade relativa em Q12 (4096 = tom original do arquivo, 2048 = metade). O registrador de
 * pitch é calculado pela taxa real do VAG: pitch = taxa * speed / 44100 (4096 = 44,1 kHz). Antes o valor
 * passado ia direto ao registrador e um VAG de 22,05 kHz tocava no dobro da velocidade (DT-59).
 * Devolve -1 se o som não foi carregado (SPU_MarkSoundLoaded). */
int SPU_PlaySound(uint16_t sound_id, uint16_t volume_left, uint16_t volume_right, uint16_t speed_q12);

/* Toca uma amostra já na Sound RAM (endereço e taxa dados): banco de sons do jogo (sound_bank.c). Devolve a voz ou -1. */
int SPU_PlaySample(uint32_t spu_addr, uint32_t rate_hz, uint16_t volume_left, uint16_t volume_right);

/* Registrador de pitch da SPU para uma taxa (Hz) e velocidade relativa (Q12); máximo 0x3FFF */
uint16_t SPU_PitchFromRate(uint32_t rate_hz, uint16_t speed_q12);

/* Informa que o som foi enviado à Sound RAM, com a taxa lida do cabeçalho do VAG */
void SPU_MarkSoundLoaded(uint16_t sound_id, uint32_t rate_hz);

/* Interrompe a reprodução de uma voz de hardware específica */
void SPU_StopSound(int voice);

/* Interrompe a reprodução de todas as 24 vozes da SPU */
void SPU_StopAllSounds(void);

/* Liga o reverb no modo pedido (presets oficiais nos registradores 1F801DC0h..FEh), com a área de trabalho
 * no topo da RAM, limpa antes de ligar. Devolve false se o modo for inválido ou se as amostras da zona de
 * sala já ocuparem o espaço que o modo precisa. depth = volume de saída do reverb (vLOUT/vROUT). */
bool SPU_SetReverb(SpuReverbType type, int16_t depth);

/* Endereço inicial da área de trabalho do reverb para o modo (0x80000 quando desligado) */
uint32_t SPU_GetReverbWorkAreaStart(SpuReverbType type);

/* Os 32 valores de registrador do preset (1F801DC0h..FEh), ou NULL para modo inválido */
const uint16_t *SPU_GetReverbPreset(SpuReverbType type);

/* Inicializa o modo de reverberação da SPU com SpuSetReverbModeType e reserva o buffer sem sobreescrever amostras */
bool SPU_InitReverbMode(SpuReverbType mode, int16_t depth);

/* Alocador linear estático de Sound RAM na Zona Dinâmica de Sala (0x60000 - 0x66FFF), em blocos de 64 bytes:
 * a transferência para a Sound RAM é feita em unidades de 64 bytes (libsnd 4.4, DT-52) */
uint32_t SPU_AllocRoomMemory(uint32_t size);

/* Reset instantâneo da Zona Dinâmica de Sala (stack rewind sem fragmentação) */
void SPU_ResetRoomMemory(void);

/* H1: a Zona de Sala começa no fim do banco de sons (SoundBank_Init chama; nunca antes de 0x60000). Um modo de reverb
 * cuja área começaria antes dela é recusado por SPU_SetReverb (o eco não apaga os sons). */
void SPU_SetRoomZoneStart(uint32_t addr);
uint32_t SPU_GetRoomZoneStart(void);

/* Primeira voz e quantidade de vozes de um grupo (a soma dos grupos é 24). */
uint8_t SPU_GroupFirst(uint8_t group);
uint8_t SPU_GroupSize(uint8_t group);

/* Toca uma amostra numa voz do grupo, com prioridade (ver SPU_GROUP_*). Devolve a voz ou -1 (não tocou). */
int SPU_PlaySampleIn(uint8_t group, uint32_t spu_addr, uint32_t rate_hz, uint16_t volume_left, uint16_t volume_right,
                     uint16_t priority);

/*
 * Modulação de tom (PMON, psx-spx "Pitch Modulation"): com o bit da voz n ligado, o tom dela varia pela saída da voz
 * n-1 (vibrato, sirene, voz de monstro). A voz 0 não tem modulação. SPU_PlayModulated usa um par de vozes seguidas do
 * grupo (a primeira toca a moduladora em volume 0; a segunda, o som): devolve a voz do som ou -1.
 */
void SPU_SetPitchModulation(int voice, bool on);
uint32_t SPU_PitchModulationMask(void);
int SPU_PlayModulated(uint8_t group, uint32_t carrier_addr, uint32_t carrier_rate, uint32_t mod_addr, uint32_t mod_rate,
                      uint16_t volume_left, uint16_t volume_right);

/* Vozes do grupo ainda tocando (as que chegaram ao fim da amostra, pelo ENDX da SPU, são liberadas antes). */
uint32_t SPU_GroupActive(uint8_t group);

/* Atualiza o rastreamento dos 24 canais a cada frame (deve ser chamado no loop de jogo) */
void SPU_Update(void);

/* P33 (13/11/2026): a voz roubada sai pelo release (KEY_OFF) e o som novo só recebe o KEY_ON num quadro seguinte (sem o
 * estalo do envelope zerado no meio da onda). Chamado a cada quadro pelo laço do jogo e antes de cada som novo. */
void SPU_ComecarAdiados(void);
/* quantos roubos foram adiados desde o boot e quantos esperam o KEY_ON agora (o autoteste SPUROUBOTEST) */
uint32_t SPU_AdiadosTotal(void);
int SPU_AdiadosPendentes(void);

/* Muda o volume de uma voz que já toca (o som longo com lugar, DT-182), com o volume dos efeitos e o mono das Opções;
 * a prioridade da voz passa a ser o volume novo. */
void SPU_SetVoiceVolume(int voice, uint16_t volume_left, uint16_t volume_right);

/* Bloco 3 (29/10): toca a amostra no grupo com o pitch dado (o registrador: 4096 = 44100 amostras por segundo) e o
 * ataque e a soltura do ADSR (ar: o campo de 7 bits do ADSR1, 0 = o mais rápido; rr: o de 5 bits do ADSR2). A voz por
 * fonema (voz.c) usa para o tom e o ataque de cada timbre. */
int SPU_PlayVoz(uint8_t group, uint32_t spu_addr, uint16_t pitch, uint16_t volume, uint16_t ar, uint16_t rr);
/* muda o tom da voz que já toca (o tremor do timbre) */
void SPU_SetVoicePitch(int voice, uint16_t pitch);

/* Acessores de inspeção e telemetria */
const SpuVoiceState* SPU_GetVoiceState(int voice);
const SpuTelemetry* SPU_GetTelemetry(void);

/* Upload canônico de arquivo VAG completo para a Sound RAM */
bool SPU_UploadVAGToRam(uint32_t spu_addr, const uint8_t *data, uint32_t size);

/* Interpolacao automatica de reverb por zonas ao cruzar portas/corredores (zero float, Q12) */
#define SPU_REVERB_ZONES_MAX 8
void SPU_ReverbZoneClear(void);
int  SPU_ReverbZoneAdd(int32_t x0, int32_t z0, int32_t x1, int32_t z1,
                       SpuReverbType mode, uint16_t depth, int32_t border_u);
/* Atualiza profundidade com rampa inteira suave (step_max por quadro evita estalo na SPU). */
uint16_t SPU_ReverbZoneUpdate(int32_t px, int32_t pz, uint16_t step_max, SpuReverbType *out_mode);
int SPU_ReverbZoneSelfTest(char *msg, int max);

#ifdef __cplusplus
}
#endif

#endif /* SPU_AUDIO_H */
