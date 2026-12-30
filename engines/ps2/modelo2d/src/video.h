/*
 * Vídeo em Theora (.ogv) decodificado no EE, com o libtheoradec (Xiph.Org, licença BSD; vem no ps2dev) e a leitura
 * própria do Ogg (ogg_leitor.c): o caminho que não usa o IPU (o MPEG no IPU é o mpeg.c). Cada quadro sai em YCbCr 4:2:0 e é convertido
 * para RGB aqui (BT.601, faixa limitada 16-235), pronto para virar textura no GS.
 * O vídeo fica inteiro na memória (do ELF ou lido do disco com o Disco_Ler); os vídeos do projeto são convertidos para
 * .ogv pelo ps1cli/Studio (Ps2Projeto.GerarVideos) e vão para o disco em VIDEO/.
 * O som (Vorbis) do mesmo .ogv é tocado pelo som_video.c, com outro leitor do Ogg.
 */
#ifndef PS2_VIDEO_H
#define PS2_VIDEO_H

#include <tamtypes.h>

typedef struct {
    int largura, altura;     /* da imagem (sem a borda de 16 do Theora) */
    int fps_num, fps_den;    /* quadros por segundo = num / den */
    int quadros;             /* quadros já entregues */
    const u32 *rgba;         /* o quadro atual: largura x altura, R | G<<8 | B<<16 | 0x80<<24 */
} VideoInfo;

/* Abre um .ogv que está na memória (não copia: os dados têm de continuar existindo). 1 = pronto. */
int Video_Abrir(const unsigned char *dados, int tamanho);
/* Decodifica o próximo quadro para o rgba. 1 = quadro novo, 0 = fim do vídeo, -1 = erro. */
int Video_Proximo(void);
const VideoInfo *Video_Info(void);
const char *Video_Erro(void);
void Video_Fechar(void);

#endif
