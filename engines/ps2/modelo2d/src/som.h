/* DT-451 (03/12/2026): o som.h do 2D, o que o som_video.c (copiado da engine 3D) pede do som: o fluxo PCM do audsrv,
 * que o 2D já carrega (tela2d_ps2.c, T2_Sons). As funções ficam no video2d.c. */
#ifndef PS2_SOM_H
#define PS2_SOM_H

/* o audsrv em PCM de 16 bits na taxa e nos canais do vídeo; 0 se falhou (o motivo no Som_Erro) */
int Som_FormatoFluxo(int taxa, int canais);
/* o fluxo parou: o próximo pede o formato de novo */
void Som_FluxoParado(void);
const char *Som_Erro(void);

#endif
