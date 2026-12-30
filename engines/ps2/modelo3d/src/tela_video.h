/*
 * Tocar um vídeo Theora (video.c) na tela inteira: cada quadro vira uma textura de 32 bits na VRAM livre e um
 * retângulo com textura (filtro linear) cobre a tela; o ritmo é o do vídeo (o relógio do EE), não o da TV. Start ou X
 * pulam. Usado para a intro do projeto (assets/video/intro.*, convertida para .ogv pelo ps1cli/Studio).
 */
#ifndef PS2_TELA_VIDEO_H
#define PS2_TELA_VIDEO_H

#include <tamtypes.h>
#include <draw.h>

/* o vídeo de intro do projeto (src/video_intro.c, gerado pelo Ps2Projeto.GerarVideos): vazio = não tem */
extern const unsigned char g_VideoIntro[];
extern const int g_VideoIntroTamanho;
extern const int g_VideoIntroFormato; /* VIDEO_THEORA (.ogv, no EE) ou VIDEO_MPEG (.m2v, no IPU) */
/* o som da intro MPEG (Ogg Vorbis; o .m2v não tem som); vazio = mudo ou Theora (o som vai dentro do .ogv) */
extern const unsigned char g_VideoIntroSom[];
extern const int g_VideoIntroSomTamanho;
#define VIDEO_THEORA 0
#define VIDEO_MPEG 1

typedef u32 (*TelaVideoBotoes)(void);

/* Toca o .ogv (na memória). Devolve os quadros mostrados (0 se não abriu); pulou = 1 se o jogador pulou. */
int TelaVideo_Tocar(const unsigned char *dados, int tamanho, framebuffer_t *frame, zbuffer_t *z, TelaVideoBotoes botoes, int *pulou);
const char *TelaVideo_Erro(void);

#endif
