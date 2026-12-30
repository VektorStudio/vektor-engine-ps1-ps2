/*
 * A queda segura para 30 fps fixos (item 55, E5): se 8 dos últimos 60 quadros desenhados passarem de 13 ms de trabalho,
 * o jogo passa a desenhar 1 quadro a cada 2 VSyncs (30 fps fixos, sem tremer entre 30 e 60) até ter 3 janelas de 60
 * quadros seguidas sem nenhum estouro; aí volta a 60. A lógica continua a 60 Hz: no modo de 30, cada quadro desenhado
 * tem 2 passos da lógica (o laço do main.c roda o passo sem desenhar e depois o passo com o desenho).
 *
 * A regra e os números vêm do frame.h do protótipo base_60fps do Mesh Depth (mesh-depth/prototipos/base_60fps/src,
 * do mesmo dono da engine); aqui com os nomes da engine, o relógio do EE da engine (295 ticks por microssegundo, o mesmo
 * do fps.c, conferido pelo percurso a 60 fps) e um contador de VSyncs pelo tratador do INTC (VBLANK_S).
 *
 * Ligada pelo "queda30": true do ps2projeto.json (QUEDA30=sim no Makefile, PS2_QUEDA30). Desligada, nada muda.
 */
#ifndef PS2_RITMO_H
#define PS2_RITMO_H

#include <tamtypes.h>

#define RITMO_QUADRO_US 16683u    /* 1 VSync NTSC */
#define RITMO_ORCAMENTO_US 13000u /* a meta por quadro desenhado: 13 ms, ~3,6 ms de folga */
#define RITMO_JANELA 60u          /* quadros desenhados por janela */
#define RITMO_ESTOUROS 8u         /* quadros acima do orçamento na janela para cair a 30 */
#define RITMO_LIMPAS 3u           /* janelas seguidas sem estouro para voltar a 60 */
/* a contagem começa depois dos autotestes do começo (o RESUMO é no quadro 330): eles pesam de propósito */
#define RITMO_COMECO 360

enum { RITMO_60 = 0, RITMO_30 = 1 };

typedef struct {
    int modo;               /* RITMO_60 ou RITMO_30 */
    u32 ultimo_us;          /* o trabalho do último quadro desenhado */
    u32 quadros;            /* quadros desenhados na janela aberta */
    u32 estouros;           /* quadros acima do orçamento na janela aberta */
    u32 soma_us, pior_us;   /* da janela aberta */
    u32 limpas;             /* janelas limpas seguidas, no modo de 30 */
    u32 jan_media_us, jan_pior_us, jan_estouros; /* a última janela fechada */
    u32 trocas;             /* quantas vezes o modo mudou */
} Ritmo;

void Ritmo_Zerar(Ritmo *r);
/* Um quadro desenhado com trabalho_us de trabalho (a lógica dos passos dele e o desenho, sem a espera do VSync). Devolve
 * o modo depois do quadro. Cai para 30 no quadro que completa os RITMO_ESTOUROS da janela, sem esperar a janela fechar. */
int Ritmo_Registrar(Ritmo *r, u32 trabalho_us);

/* O contador de VSyncs (o tratador do VBLANK_S no INTC): ligar uma vez; o número de VSyncs desde que ligou. */
int Ritmo_IniciarVsync(void);
u32 Ritmo_Vsyncs(void);
/* Espera até o contador chegar a alvo (graph_wait_vsync enquanto não chega). */
void Ritmo_EsperarVsync(u32 alvo);

/* RITMOTEST: a regra com trabalhos conhecidos (60 quadros de 10 ms ficam em 60; 8 de 14 ms derrubam no 8º; 2 janelas
 * limpas não voltam; uma janela suja zera a contagem; 3 limpas voltam no fim da 3ª). 1 = OK. */
int Ritmo_Teste(char *msg, int max);

#endif
