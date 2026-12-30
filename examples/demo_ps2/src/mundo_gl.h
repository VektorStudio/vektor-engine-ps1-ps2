/*
 * O desenho pelo ps2gl ("desenho": "ps2gl"; mundo_gl.cpp): o GS, as texturas, o quadro e o texto pela API estilo
 * OpenGL do ps2gl (LGPL-2.1), que desenha pela VU1 com os microprogramas dele.
 */
#ifndef PS2_MUNDO_GL_H
#define PS2_MUNDO_GL_H

#include <draw.h>
#include "mundo.h"
#include "mpeg.h"

/* Liga o GS pelo ps2gl: duas telas de 640x448x32, zbuffer de 32 bits e as vagas das texturas. frame recebe a tela 0
 * (para ler de volta); paginas = as páginas de 8 KB da VRAM usadas. 1 = pronto. */
int Gl_Iniciar(framebuffer_t *frame, int *paginas);
/* A fonte do texto vira uma textura do ps2gl (RGBA). */
int Gl_TextoIniciar(int *bytes);
/* Desenha o quadro (dentro de Gl_Comecar/Gl_Terminar). Devolve os triângulos. */
/* Os atores: as posições (já no mundo), as cores e o S/T de todos, um atrás do outro; e, de cada ator, o começo, quantos
 * vértices, o tipo e a paleta (DT-310: a textura do tipo, na variação de cor da entidade). */
int Mundo_DesenharGl(Mundo *m, const VECTOR *mpos, const VECTOR *mcor, const VECTOR *jcor, const VECTOR *mst, const int *inicio, const int *verts, const int *modelo, int n_ped,
                     const VECTOR *apos, const VECTOR *acor, const VECTOR *ast, const int (*aseg)[4], int a_qtd);
/* DT-310: quantas texturas de ator (tipo x variação) o ps2gl fez na carga. */
int Gl_TexturasAtores(void);
void Gl_Comecar(void);
/* Fecha o quadro e espera o anterior acabar; pronta recebe a tela já desenhada (para os autotestes lerem). */
void Gl_Terminar(framebuffer_t *pronta);
/* Espera o retraço, troca as telas e manda desenhar o quadro montado. */
void Gl_Trocar(void);
/* Toca um vídeo Theora na tela inteira pelo ps2gl (a versão do tela_video.c); devolve os quadros mostrados. */
typedef unsigned int (*GlBotoes)(void);
int Gl_TocarVideo(const unsigned char *dados, int tamanho, GlBotoes botoes, int *pulou);
/* O mesmo para o MPEG (no IPU, quadro a quadro); res recebe a medida do último quadro, como no Mpeg_Tocar. */
int Gl_TocarMpeg(const unsigned char *dados, int tamanho, const unsigned char *som, int som_tam, GlBotoes botoes, int *pulou,
                 MpegResultado *res);
const char *Gl_VideoErro(void);
/* DT-234: a textura do jogador refeita com a CLUT de uma variação de cor por faixa (256 entradas, a ordem CSM1 do GS);
 * 1 = trocou. E se o jogador tem textura (sem ela, não há o que trocar). */
int Gl_PaletaJogador(const unsigned int *clut);
int Gl_TemTexturaJogador(void);
/* PALETATELA no ps2gl: a textura do jogador com a base e com a variação que mais troca, lidas da tela (-1 = sem paletas). */
int Gl_TestePaletaTela(framebuffer_t *frame, const unsigned int *pals, int n, char *msg, int max);

#endif
