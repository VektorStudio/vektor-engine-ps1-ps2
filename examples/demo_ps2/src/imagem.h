/*
 * Imagens comprimidas decodificadas pelo IPU (7.6 do documento mestre): uma imagem vira um quadro MPEG-2 (o Studio
 * converte os .png de assets/telas pelo FFmpeg do projeto; o arquivo fica ~100 vezes menor que a imagem crua de 32 bits), e o
 * IPU (o decodificador de hardware) a descomprime na hora de usar, pelo mesmo mpeg.c do vídeo:
 * - Imagem_Tela: a imagem inteira na tela (a tela de carregamento enquanto o jogo carrega);
 * - Imagem_Rgba: o quadro em RGBA na RAM (a memória é do módulo mpeg, vale até o próximo uso);
 * - Imagem_Textura: o quadro direto para a VRAM como textura de 32 bits (lados potência de 2, até 1024).
 * As imagens do projeto ficam na tabela g_ImagensIa (imagens_ia.c, gerada no build).
 */
#ifndef PS2_IMAGEM_H
#define PS2_IMAGEM_H

#include <tamtypes.h>
#include <draw.h>
#include "mpeg.h"

typedef struct {
    const char *nome;            /* o nome do arquivo sem a extensão ("carregando") */
    const unsigned char *dados;  /* o quadro MPEG-2 (.m2v, 2 quadros iguais: o libmpeg não entrega o último) */
    int tamanho;
    int largura, altura;         /* da imagem original (múltiplos de 16) */
} Ps2ImagemIa;

extern const Ps2ImagemIa g_ImagensIa[];
extern const int g_ImagensIaCount;

/* A imagem de nome "nome" da tabela, ou NULL. */
const Ps2ImagemIa *Imagem_Achar(const char *nome);
/* Decodifica e desenha a imagem na tela inteira. 1 = ok. */
int Imagem_Tela(const void *m2v, int tamanho, framebuffer_t *frame, zbuffer_t *z, MpegResultado *res);
/* Decodifica o 1º quadro em RGBA (R nos bits de baixo); NULL se não abriu. Feche com Imagem_Fechar. */
const unsigned int *Imagem_Rgba(const void *m2v, int tamanho, int *largura, int *altura);
void Imagem_Fechar(void);
/* Decodifica e manda para a VRAM como textura de 32 bits; preenche tex. Devolve os bytes de VRAM ou 0. (Fora do ps2gl.) */
int Imagem_Textura(const void *m2v, int tamanho, texbuffer_t *tex);
/* DT-454 (10/11): os qwords que o pacote do envio de uma textura de l x a em 32 bits precisa (o draw_texture_transfer
 * e o draw_texture_flush). A conta é folgada: blocos de 512 qwords da imagem, 4 qwords por bloco, mais 16 do começo e
 * do fim (o libdraw parte a imagem em blocos maiores; o fonte dele não está no projeto). */
int Imagem_PacoteQwords(int l, int a);
/* IMAGEMPACOTE: o envio montado "a seco" (sem mandar) de texturas de 8x8 a 1024x1024, num pacote do tamanho da conta com
 * uma guarda depois: o tamanho usado cabe e a guarda fica intacta. 1 = certo. */
int Imagem_TestePacote(char *msg, int max);

#endif
