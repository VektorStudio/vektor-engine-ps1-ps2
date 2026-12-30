/**
 * ==============================================================================
 * PS1 ENGINE - REPRODUÇÃO DE MÚSICA RED BOOK (CD-DA / XA) (CAPÍTULO 3 - SDD)
 * ==============================================================================
 * Controlador de áudio Red Book para o leitor ótico de CD-ROM do PlayStation 1.
 * Hardware Target: Sony PlayStation 1 (MIPS R3000A / PSn00bSDK).
 *
 * Restrições e Limites de Silício:
 * - Comandos de hardware do leitor: CdlGetTD, CdlSetmode, CdlSetloc, CdlPlay, CdlStop, CdlPause.
 * - A faixa é localizada por CdlGetTD e tocada com CdlSetloc + CdlPlay SEM parâmetro (DT-54): o parâmetro
 *   de faixa do CdlPlay é ignorado logo após ligar o console (psx-spx, "Play") e alguns emuladores não o
 *   suportam (PSn00bSDK, psxcd.h).
 * - Repetição: modo CdlModeDA|CdlModeAP; no fim da faixa o drive pausa e gera INT4 (CdlDataEnd); o callback
 *   só marca a pendência e CDAudio_Update recomeça a faixa (DT-55; mesmo esquema do tuto3 da Sony).
 * - O leitor tem um só cabeçote: qualquer CdRead (assets, streaming) interrompe a música; a sala que troca
 *   de música chama CDAudio_FadeIn/CrossFade de novo depois de carregar.
 * - Leitura direta das faixas Red Book pelo cabeçote laser sem consumir CPU.
 * - Volume de áudio CD roteado para o mixer estéreo da SPU (0..32767).
 * - Atenuação suave de volume (Fade-In / Fade-Out / Crossfade) via interpolação
 *   estritamente linear e inteira em 32-bit (ZERO FLOAT / ZERO DOUBLE).
 * - Zero Malloc / Free no loop principal de gameplay.
 * ==============================================================================
 */

#ifndef CD_AUDIO_H
#define CD_AUDIO_H

#include <stdint.h>
#include <stdbool.h>
#include <stddef.h>

#define CD_AUDIO_MAX_VOLUME         0x7FFF  /* Volume estéreo máximo (32767) */
#define CD_AUDIO_DEFAULT_VOLUME     0x5000  /* Volume padrão balanceado (~62%) */
#define CD_AUDIO_MIN_TRACK          1       /* Primeira faixa válida */
#define CD_AUDIO_MAX_TRACK          99      /* Última faixa válida */

/**
 * Estados da Máquina de Reprodução do Leitor de CD
 */
typedef enum {
    CD_AUDIO_STOPPED = 0,
    CD_AUDIO_PLAYING,
    CD_AUDIO_PAUSED,
    CD_AUDIO_FADING_OUT,
    CD_AUDIO_FADING_IN,
    CD_AUDIO_SEEKING
} CdAudioState;

/**
 * Estado do Módulo de Atenuação Suave de Volume (Fade / Crossfade)
 */
typedef struct {
    int16_t current_vol_l;
    int16_t current_vol_r;
    int16_t start_vol_l;
    int16_t start_vol_r;
    int16_t target_vol_l;
    int16_t target_vol_r;
    int16_t fade_step;
    int16_t fade_total;
    uint8_t next_track;
    int16_t next_fade_in_frames;
    bool    active;
} CdAudioFade;

/**
 * Contexto Geral do Subsistema de Áudio CD
 */
typedef struct {
    CdAudioState state;
    uint8_t      current_track;
    int16_t      vol_left;
    int16_t      vol_right;
    CdAudioFade  fade;
    bool         initialized;
    bool         loop;          /* recomeçar a faixa quando ela acaba (padrão: sim) */
    uint8_t      start_loc[3];  /* início da faixa atual (BCD m:s:f absoluto, de CdlGetTD) */
    uint16_t     repeat_count;  /* quantas vezes a faixa recomeçou (telemetria/autoteste) */
} CdAudioContext;

/* ==============================================================================
 * API DE CONTROLE DE HARDWARE E FAIXAS DE CD-DA
 * ============================================================================== */

/**
 * Inicializa o subsistema de áudio CD e configura volume padrão na SPU.
 * Retorna true em sucesso.
 */
bool CDAudio_Init(void);

/**
 * Inicia a reprodução da faixa Red Book especificada no leitor de CD-ROM.
 * Devolve false se a faixa não existe no disco (CdlGetTD com erro) ou se o leitor está ocupado.
 */
bool CDAudio_PlayTrack(uint8_t track_num);

/**
 * Liga/desliga a repetição automática da faixa no fim (CdlDataEnd). Ligada por padrão.
 */
void CDAudio_SetLoop(bool loop);

/**
 * Lê a posição atual do leitor pelo subcanal Q (CdlGetlocP). Devolve false se o comando falhar.
 * track/index e os tempos vêm em BCD, como o drive os entrega.
 */
bool CDAudio_GetPosition(uint8_t *track_bcd, uint8_t *index_bcd, int *track_sectors, int *abs_lba);

/**
 * Início (LBA) da faixa e início (LBA) da faixa seguinte, pelo CdlGetTD. Atenção:
 *  - o drive só devolve m:s (precisão de 1 s; o DuckStation arredonda para cima);
 *  - CdlGetTD aponta o INDEX 01: o "fim" inclui o pregap da faixa seguinte (150 setores = 2 s nos discos
 *    do tools/cdrom_master.py). Na última faixa o fim é o do disco (CdlGetTD 0).
 */
bool CDAudio_GetTrackRange(uint8_t track_num, int *start_lba, int *end_lba);

/**
 * Posiciona a reprodução da faixa atual em um LBA absoluto (usado no autoteste da repetição).
 */
bool CDAudio_PlayFromLba(int lba);

/**
 * Para a rotação e reprodução do leitor de CD ótico (CdlStop).
 */
bool CDAudio_Stop(void);

/* H2 (27/10): a música do CD-DA para sem comando no leitor (sem o CdlStop do fim do fade nem o CdlPause): a leitura de
 * dados que vem logo depois toma o leitor e a música se cala. Cancela o fade em andamento (o fim dele mandaria o leitor
 * parar no meio da leitura). */
void CDAudio_CutForRead(void);

/**
 * Pausa temporariamente a reprodução da faixa ativa (CdlPause).
 */
bool CDAudio_Pause(void);

/**
 * Retoma a reprodução da faixa pausada (CdlPlay).
 */
bool CDAudio_Resume(void);

/**
 * Posiciona o cabeçote no início da faixa (CdlSetloc + CdlSeekP: o SeekL não funciona em setores de áudio).
 */
bool CDAudio_Seek(uint8_t track_num);

/* ==============================================================================
 * CONTROLE DE VOLUME ESTÉREO E ATENUAÇÃO SUAVE (FADE / CROSSFADE)
 * ============================================================================== */

/**
 * Aplica diretamente os volumes estéreo esquerdo e direito ao mixer da SPU.
 */
void CDAudio_SetVolume(int16_t vol_left, int16_t vol_right);

/** Regrava no hardware o volume atual (depois de mudar o volume da música nas Opções). */
void CDAudio_RefreshVolume(void);

/**
 * Inicia atenuação suave (Fade Out) do volume atual até zero em N quadros.
 */
void CDAudio_FadeOut(int duration_frames);

/**
 * Inicia a faixa especificada e eleva suavemente o volume de zero até o alvo em N quadros.
 */
void CDAudio_FadeIn(uint8_t track_num, int duration_frames, int16_t target_vol_l, int16_t target_vol_r);

/**
 * Realiza transição gradual entre faixas (Fade Out da atual seguido de Fade In da próxima).
 */
void CDAudio_CrossFade(uint8_t next_track, int fade_out_frames, int fade_in_frames);
/* Igual, chegando no volume dado (as salas têm volumes diferentes). */
void CDAudio_CrossFadeVol(uint8_t next_track, int fade_out_frames, int fade_in_frames, int16_t volume);

/**
 * Atualização não-bloqueante por frame. Processa passos do fade com interpolação inteira.
 */
void CDAudio_Update(void);

/**
 * Hook de atualização contínua do fade de áudio no laço principal do jogo.
 */
void CDAudio_UpdateFade(void);
/* DT-333: o volume da música em % do de agora (o ducking das falas nas cenas); anda até lá em ~0,25 s no UpdateFade. */
void CDAudio_SetDuck(uint32_t percent);
uint32_t CDAudio_Duck(void);

/* ==============================================================================
 * CONSULTAS E TELEMETRIA DE HARDWARE
 * ============================================================================== */

/**
 * Retorna o estado atual da máquina de estados do leitor.
 */
CdAudioState CDAudio_GetState(void);

/**
 * Retorna o número da faixa em reprodução ativa (0 se parada).
 */
uint8_t CDAudio_GetCurrentTrack(void);

/**
 * Obtém os valores de volume estéreo atualmente aplicados ao mixer.
 */
void CDAudio_GetVolume(int16_t *out_left, int16_t *out_right);

/**
 * Obtém ponteiro imutável para a estrutura de contexto do subsistema.
 */
const CdAudioContext* CDAudio_GetContext(void);

#endif /* CD_AUDIO_H */
