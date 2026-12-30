/**
 * PS1 ENGINE - BANCO DE SONS VAZIO
 * Vale quando não há src/sound_bank_data.c (os sons convertidos da biblioteca local não vão para o git): os símbolos
 * são fracos, e o banco gerado, se existir, toma o lugar deles na ligação. Fica separado de sound_bank.c para o
 * compilador não usar estes valores direto lá.
 */

#define _PSXGTE_NO_INLINE_NORMALCLIP 1 /* o lipsync.h traz o characters.h (ver character.c) */
#include "sound_bank.h"

const SoundBankEntry g_SoundBank[1] __attribute__((weak)) = { { 0, 0, 0, 0, 0, 0, 0 } };
const uint32_t g_SoundBankCount __attribute__((weak)) = 0;
const uint32_t g_SoundBankSpuEnd __attribute__((weak)) = SOUND_BANK_SPU_END;

/* o lip-sync das falas (item 52b, lipsync.h): sem falas, nenhuma tabela */
#include "lipsync.h"
const LipSyncEntry g_LipSync[1] __attribute__((weak)) = { { 0, 0, 0, 0 } };
const uint32_t g_LipSyncCount __attribute__((weak)) = 0;
