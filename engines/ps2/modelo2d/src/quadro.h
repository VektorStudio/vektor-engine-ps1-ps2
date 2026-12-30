/* DT-451 (03/12/2026): o quadro.h do 2D, só para os arquivos do vídeo copiados da engine 3D (tela_video.c, video.c,
 * som_video.c, ogg_leitor.c; o Makefile o põe neles com -include). O 2D não sobrepõe quadros: não há quadro em voo. */
#ifndef PS2_QUADRO_H
#define PS2_QUADRO_H

#define Quadro_Esperar() ((void)0)

#endif
