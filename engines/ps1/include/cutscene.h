/**
 * ==============================================================================
 * PS1 ENGINE - CENAS (CUTSCENES) FEITAS COM O MOTOR
 * ==============================================================================
 * As cenas vêm do cutscenes.json (editor de linha do tempo do Studio), geradas em cutscene_data.c. Enquanto uma cena
 * toca, o jogo não lê o controle (só START, que pula se a cena deixar), os inimigos esperam, a câmera segue os
 * pontos-chave (a vista vai pela RoomRender_SetViewOverride), o jogador segue a trilha dele (posição, giro, animação),
 * as legendas e os fades aparecem e os sons tocam nos instantes marcados. As cenas já vistas ficam em bits (no save).
 * ==============================================================================
 */
#ifndef CUTSCENE_H
#define CUTSCENE_H

#include <stdbool.h>
#include <stdint.h>
#include "cutscene_data.h"

/* Novo jogo: nenhuma cena vista, nenhuma tocando. */
void Cutscene_NewGame(void);

/* Cenas já vistas (bit i = g_Cutscenes[i]), para o save. */
uint32_t Cutscene_Seen(void);
void Cutscene_SetSeen(uint32_t seen);

/* A cena com o gatilho dado nesta sala (CUT_TRIGGER_AREA: com o jogador dentro da área, pés em unidades), que ainda
 * pode tocar (as de "uma vez só" já vistas não voltam), ou NULL. */
const Cutscene *Cutscene_Find(uint8_t trigger, uint32_t room, int32_t x, int32_t y, int32_t z);

/* Começa a cena (marca como vista). */
void Cutscene_Start(const Cutscene *c);
/* Termina a cena agora (a de vídeo acaba quando o vídeo acaba). */
void Cutscene_Finish(void);
bool Cutscene_Active(void);
const Cutscene *Cutscene_Current(void);
uint32_t Cutscene_TimeMs(void);

/* Um quadro: avança o tempo; skip = START apertado agora (pula para o fim se a cena deixar). Devolve true no quadro em
 * que a cena acaba. */
bool Cutscene_Update(uint32_t vblanks, uint32_t video_hz, bool skip);

/* Vista da câmera da cena no instante atual (pronta para a GTE). */
void Cutscene_View(MATRIX *out);
/* Vista da câmera da cena c no instante ms (o autoteste compara com a do Studio). */
void Cutscene_ViewAt(const Cutscene *c, uint32_t ms, MATRIX *out);
/* P37: a curva Catmull-Rom de um eixo entre p1 e p2 (t em Q12, 0..4096); o ease 2 ("curva") da câmera usa por eixo */
int32_t Cutscene_CurvaQ12(int32_t p0, int32_t p1, int32_t p2, int32_t p3, int32_t t);

/* Pose do jogador pela trilha dele (false = a cena não mexe no jogador). yaw em 4096 = 360; clip: CLIP_* do main.c. */
bool Cutscene_Actor(int32_t *x, int32_t *y, int32_t *z, int16_t *yaw, int *clip);

/* Faixas de cinema, legenda e fade (FntPrint antes do FntFlush do quadro). */
void Cutscene_Render(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size);

/* Para o autoteste: legenda ativa (linha 0, ou NULL), fade (0..255) e quantos sons já tocaram. */
const char *Cutscene_TextLine(void);
/* G7: desenha a legenda t (as linhas já com quem fala) no estilo "Legenda", com a cor e o tremor dela. false = o projeto
 * sem o estilo (a fonte da BIOS escreve, sem cor). */
bool Cutscene_DrawText(uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size, const CutText *t, const char *const *lines,
                       uint32_t n, uint32_t t_ms);
uint32_t Cutscene_FadeLevel(bool *white);
uint32_t Cutscene_SoundsPlayed(void);

/* Tremor das chaves da trilha "Tremor" que passaram desde a última vez (trauma em Q12, 4096 = 1,0; 0 = nenhum): o
 * main soma no tremor da câmera (Shake_Add) e o pedido zera. Pular a cena não treme. */
int32_t Cutscene_TakeShake(void);

#endif
