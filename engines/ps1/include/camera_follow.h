/**
 * ==============================================================================
 * PS1 ENGINE - A CÂMERA QUE SEGUE O JOGADOR E O MODO FOTO (DT-191)
 * ==============================================================================
 * A sala com câmera de seguir (follow_dist e follow_height da RoomDefinition, campo "seguir" da sala no Studio) troca a
 * câmera fixa (a matriz pronta do Studio) por uma vista montada a cada quadro pelo jogador:
 *   - o olho fica follow_dist atrás e follow_height acima dos pés, e olha para a cabeça um pouco adiante
 *     (CAMF_LOOK_AHEAD, o "olhar adiante");
 *   - o amortecimento: o olho anda CAMF_DAMP_Q12 do caminho por quadro de vídeo (vale igual a 60 ou 30 quadros);
 *   - o braço: a linha da cabeça ao olho é testada contra as caixas da sala (Collision_LineOfSight, a mesma do som e da
 *     IA) e encurta até antes da parede (CAMF_WALL_MARGIN), na hora (sem atravessar a parede no amortecimento).
 * O modo foto (a ação FOTO do mapa de controles, START + R1 por padrão) congela o jogo e solta a câmera para girar em
 * volta do jogador (direcional: gira e sobe/desce; L1/R1: perto/longe), com o mesmo braço contra as paredes; a barra de
 * vida e as dicas somem. Vale nas salas com a câmera fixa também.
 * Tudo em ponto fixo (Q12 e unidades: 1 m = 1024); nenhum float. A vista vai para a sala pela
 * RoomRender_SetViewOverride (as cenas usam a mesma porta e ganham dela enquanto tocam).
 * ==============================================================================
 */
#ifndef CAMERA_FOLLOW_H
#define CAMERA_FOLLOW_H

#include <stdint.h>
#include <psxgte.h>
#include "world_rooms.h"

#define CAMF_HEAD_Y      1331  /* a cabeça a 1,3 m dos pés (o ouvido do som atrás da parede) */
#define CAMF_LOOK_AHEAD   614  /* o ponto olhado fica 0,6 m adiante do jogador */
#define CAMF_DAMP_Q12     640  /* o olho anda 640/4096 (~16%) do caminho por quadro de vídeo */
#define CAMF_WALL_MARGIN  256  /* o olho fica 25 cm antes da parede */
#define CAMF_MIN_ARM      410  /* o braço nunca fica menor que 40 cm (colado na cabeça) */

/* A vista montada de um olho para um ponto (unidades): as linhas são a direita, o baixo e a frente da câmera (Q12) e
 * a translação leva o olho para (0, 0, 0). 0 = o olho e o ponto coincidem (nada muda). */
int CameraFollow_LookAt(const int32_t eye[3], const int32_t at[3], MATRIX *out);

/* O braço da cabeça até o olho desejado contra as caixas da sala: escreve o olho final (antes da parede). Devolve o
 * comprimento final em unidades. */
int32_t CameraFollow_Arm(const RoomDefinition *room, const int32_t head[3], const int32_t want[3], int32_t out[3]);

/* Sala nova (ou teleporte): o próximo quadro começa no lugar, sem amortecer. Também sai do modo foto. */
void CameraFollow_Reset(void);

/* Um quadro: os pés do jogador (unidades), a frente dele (Q12) e os quadros de vídeo passados. turn/pitch/zoom em Q12
 * (-4096..4096) só valem no modo foto. Devolve 1 se a vista desta sala é a montada aqui (a sala segue o jogador ou o
 * modo foto está ligado); 0 = a câmera fixa da sala. */
int CameraFollow_Update(const RoomDefinition *room, int32_t px, int32_t py, int32_t pz, int32_t fx, int32_t fz,
                        uint32_t vblanks, int32_t turn, int32_t pitch, int32_t zoom);
const MATRIX *CameraFollow_View(void);
/* O olho de agora (unidades), para o autoteste. */
void CameraFollow_Eye(int32_t eye[3]);

void CameraFollow_SetPhoto(int on);
int CameraFollow_Photo(void);

/* Item 12/15: camera livre / twin-stick (Q12 puro, zero float) + verificacao anti-parede apos amortecimento. */
void CameraFollow_FreeSet(int on, int32_t yaw_4096, int32_t pitch_4096);
int  CameraFollow_FreeActive(void);
void CameraFollow_FreeStep(int32_t right_x_q12, int32_t right_y_q12, int32_t sens_q12, uint32_t vblanks, int inv_y);
int  CameraFollow_UpdateModern(const RoomDefinition *room, int32_t px, int32_t py, int32_t pz, int32_t fx, int32_t fz,
                             uint32_t vblanks, int32_t right_x_q12, int32_t right_y_q12, int32_t sens_q12, int inv_y);

#endif
