/**
 * ==============================================================================
 * PS1 ENGINE - LIP-SYNC DAS FALAS (item 52b)
 * ==============================================================================
 * O Studio analisa cada fala da Produção IA no build (Core/Audio/LipSync.cs: o envelope e os cruzamentos por zero de
 * janelas de 1/15 s) e grava a tabela em src/sound_bank_data.c, junto do som da fala ("FAL01", "FAL02"...). Cada passo
 * é um byte: (visema << 6) | abertura, com a abertura de 0 a 63 e o visema 0 fechada, 1 aberta (a), 2 estreita (e, i)
 * e 3 redonda (o, u). O PS1 não faz conta de áudio: quando o som da fala começa (Sound_PlayInGroup), o passo vem dos
 * quadros de vídeo passados desde aquele instante (VSync(-1)), e a fala acaba no fim da tabela ou quando a voz da SPU
 * para (a fala cortada fecha a boca junto).
 * A boca: a peça "Mandíbula" (ou "Mandibula", "Queixo", "Boca", "Jaw") do personagem com o nome de quem fala (o nome
 * do objeto da Produção IA) gira em volta do X dela (a junta da peça) pela abertura: LIPSYNC_JAW_GRAUS com a boca toda
 * aberta, as mesmas contas do LipSync.GiroQ12 do Studio. Sem esse personagem, o primeiro que tem a peça mexe a boca.
 * Custo: uma busca pelo nome da peça e 6 multiplicações por personagem desenhado; nada quando ninguém fala.
 * ==============================================================================
 */
#ifndef LIPSYNC_H
#define LIPSYNC_H

#include <stdint.h>
#include <psxgte.h>
#include "characters.h"

#define LIPSYNC_HZ 15
#define LIPSYNC_ABERTURA_MAX 63
#define LIPSYNC_JAW_GRAUS 18 /* o giro da mandíbula com a abertura 63 (LipSync.MandibulaGraus do Studio) */

typedef struct {
    const char    *sound_id; /* o som da fala no banco ("FAL01") */
    const char    *speaker;  /* o nome de quem fala (o personagem com esse nome mexe a boca) */
    uint16_t       steps;
    const uint8_t *table;    /* steps bytes: (visema << 6) | abertura */
} LipSyncEntry;

/* Gerados em src/sound_bank_data.c (sem ele, os vazios de sound_bank_default.c) */
extern const LipSyncEntry g_LipSync[];
extern const uint32_t     g_LipSyncCount;

/* O som id começou na voz da SPU: se for uma fala com tabela, a boca começa a seguir. */
void LipSync_OnSound(const char *id, int voice);
/* Começa direto de uma entrada (o autoteste): voice < 0 = sem conferir a voz da SPU. */
void LipSync_Start(const LipSyncEntry *e, int voice);
void LipSync_Stop(void);
/* O passo da tabela depois de elapsed quadros de vídeo (video_hz 60 ou 50): elapsed * 15 / video_hz. */
uint32_t LipSync_StepAt(uint32_t elapsed, uint32_t video_hz);
/* O byte da fala agora (0 = ninguém fala ou a fala acabou). */
uint8_t LipSync_Current(void);
/* O giro da mandíbula (Q12: 4096 = uma volta) de um passo. */
int32_t LipSync_JawQ12(uint8_t step);
/* A peça da mandíbula do modelo (-1 = não tem). */
int LipSync_JawPart(const CharModel *model);
/* O giro da mandíbula do modelo agora (0 = não é quem fala, ou a boca está fechada). */
int32_t LipSync_JawFor(const CharModel *model);
/* A pose da peça girada em volta do X dela: pose = pose · Rx(-giro) (com o Y para baixo do PS1, o queixo desce). */
void LipSync_ApplyJaw(MATRIX *pose, int32_t giro_q12);
/* A entrada que está falando (NULL = nenhuma). */
const LipSyncEntry *LipSync_Active(void);

#endif /* LIPSYNC_H */
