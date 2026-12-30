/**
 * ==============================================================================
 * PS1 ENGINE - MÚSICAS, AMBIENTES, MÚSICA DINÂMICA E SUSTOS (music.json do Studio)
 * ==============================================================================
 * As músicas são faixas de áudio do CD (CD-DA, 44,1 kHz): o drive toca sozinho, sem gastar a SPU. O Studio converte
 * e numera as faixas (a 1ª de áudio é a 2) e gera music_data.c: a faixa de cada tela (início, menu, final, créditos,
 * fim de jogo, abertura), a de cada sala (música + ambiente em loop já misturados na faixa) e a de perseguição.
 *
 * Música dinâmica: quando um inimigo persegue o jogador, a faixa de perseguição entra com fade cruzado; depois de
 * g_ChaseCalmMs sem perseguição, volta a da sala.
 *
 * Sustos: sons curtos do banco (SPU) que tocam sem inimigo — em tempos aleatórios na sala, ao pisar numa área ou um
 * tempo depois de entrar — com chance, "uma vez só" e relâmpago (a tela pisca de branco). O sorteio é um LCG igual
 * ao do Studio (ScareSim), conferido pelo autoteste SCARETEST.
 *
 * Formato XA (g_MusicXa): até 8 músicas intercaladas num arquivo (\ASSETS\XA\MUSn.XA, canal k = música k). O leitor
 * lê em velocidade dupla com CdlModeRT|CdlModeSF e o filtro (CdlSetfilter) escolhe o canal: trocar de música no mesmo
 * arquivo é só mudar o filtro, sem procurar no disco (a perseguição entra na hora, no mesmo ponto do tempo).
 *
 * Leituras do CD (salas, sons, capas) param a música, nos dois formatos: assets.c e cd_stream.c avisam
 * (Music_CdBusy) e, meio segundo depois da última leitura, Music_Tick retoma do ponto onde a música estaria (XA pelo
 * arquivo; CD-DA pela faixa), sem voltar ao começo.
 * ==============================================================================
 */
#ifndef MUSIC_H
#define MUSIC_H

#include <stdbool.h>
#include <stdint.h>
#include "music_data.h"
#include "world_rooms.h"

/* Toca a faixa do CD com fade (0 = silêncio). Mesma faixa: nada muda. */
void Music_PlayTrack(uint8_t cd_track);
/* Para o que estiver tocando (XA ou CD-DA) e toca a faixa do começo (sala de som: X). */
void Music_Restart(uint8_t cd_track);
/* Faixa de um uso (MUSIC_USE_*); 0 se o projeto não escolheu. */
uint8_t Music_UseTrack(int use);
/* Faixa da sala: a do music.json; sem músicas no projeto, o campo antigo da sala (rooms.json). */
uint8_t Music_RoomTrack(const RoomDefinition *room);
/* Volume da música na sala (% 0..200; 100 sem music.json). */
uint32_t Music_RoomVolume(const RoomDefinition *room);
/* Toca a música da sala no volume dela. */
void Music_PlayRoom(const RoomDefinition *room);
/* Toca a faixa no volume dado (% 0..200 do padrão). */
void Music_PlayTrackVol(uint8_t cd_track, uint32_t volume_percent);
const MusicTrack *Music_Find(uint8_t cd_track);

/* Uma leitura de dados do CD vai começar (a música para): retoma depois. */
void Music_CdBusy(void);
/* A cada quadro, em qualquer tela: repete o XA no fim e retoma a música depois das leituras. */
void Music_Tick(void);
/* Para os autotestes: a música foi retomada desde a última leitura? A posição absoluta do leitor (setor) agora. */
bool Music_Interrupted(void);
int Music_DrivePosition(void);

/* Música dinâmica: chamado a cada quadro de jogo. */
void Music_Update(const RoomDefinition *room, bool chasing, uint32_t ms);
/* Volta ao estado calmo (jogo novo, menu). */
void Music_ResetChase(void);
bool Music_Chasing(void);

/*
 * D1 (27/10): a camada de tensão. O laço TENSAO do banco de sons toca por cima da música da sala, no volume da
 * distância do inimigo vivo mais perto: a partir de 14 m ele entra, e a 3 m está no máximo; o volume anda devagar (cerca
 * de 1 s de 0 a 100). Na perseguição, a música de perseguição manda e a camada desce. Sem o som TENSAO, nada acontece.
 * dist em unidades (1 m = 1024); < 0 = nenhum inimigo.
 */
#define MUSIC_TENSION_FAR  (14 * 1024)
#define MUSIC_TENSION_NEAR (3 * 1024)
uint32_t Music_TensionLevel(int32_t dist);              /* a conta pura: 0..100 pela distância */
void Music_Tension(int32_t dist, bool chasing, uint32_t ms);
uint32_t Music_TensionNow(void);                         /* o nível de agora, suavizado (0..100) */
int Music_TensionVoice(void);                            /* a voz da SPU do laço (-1 = parado) */
/*
 * H3 (11/11/2026): o índice de tensão (PTI, 0 a 100). A conta pura: cada fator vai de 0 a 100 (a escuridão; a vida que
 * falta; os inimigos alertas por perto, cheio com 3; o tempo longe da última sala sem inimigos, cheio em longe_s) e o
 * índice é a média pesada pelos pesos do jogo (pesos[4]: escuro, vida, inimigos, longe). Music_TensionFloor: a camada
 * de tensão da música (e o coração no controle que ela liga) não desce abaixo do índice. Pti_Tilt: a inclinação da
 * câmera acima de 70 (de 4 graus em 71 a 7 graus em 100, em unidades de ângulo do PS1: 4096 = uma volta).
 */
uint32_t Pti_Index(const uint8_t pesos[4], uint32_t longe_s, uint32_t escuro, uint32_t vida, uint32_t alertas, uint32_t longe_ms);
int32_t Pti_Tilt(uint32_t pti);
void Music_TensionFloor(uint32_t level);
/*
 * G1 (27/10): a música adaptativa. A sala pode ter uma variante tensa da música (music.json, "tenseMusic"): com a tensão
 * em MUSIC_TENSE_ON o jogo troca para ela e, quando cai a MUSIC_TENSE_OFF, volta (a folga evita ficar trocando na borda).
 * No XA as duas ficam no mesmo arquivo e a troca é o filtro do canal: na hora, sem procurar no disco, no mesmo compasso.
 */
#define MUSIC_TENSE_ON  60u
#define MUSIC_TENSE_OFF 25u
uint8_t Music_RoomTenseTrack(const RoomDefinition *room);
bool Music_TenseWanted(bool on, uint32_t tension);       /* a regra com folga: liga em 60, desliga em 25 */
bool Music_TenseOn(void);
int Music_XaChannel(void);                               /* o canal XA de agora (-1 = sem XA) */
void Music_TenseSelfTest(void);

/* Sustos: entrar numa sala (arma os tempos), a cada quadro (x, y, z = pés em unidades) e o brilho do relâmpago. */
void Scare_Reset(uint32_t seed);
void Scare_EnterRoom(const RoomDefinition *room);
/* interact: o botão Interagir foi apertado agora (sustos "ao examinar"). */
void Scare_Update(const RoomDefinition *room, int32_t x, int32_t y, int32_t z, uint32_t ms, bool interact);
/* Relâmpago: brilho 0..255 (cai em ~300 ms); desenha um retângulo branco somando na tela. */
uint32_t Scare_Flash(void);
/* Autoteste: conta os sustos em vez de tocar. */
void Scare_SetDryRun(bool dry);
uint32_t Scare_Played(uint32_t index);

#endif
