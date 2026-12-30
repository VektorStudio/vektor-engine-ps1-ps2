/*
 * O reflexo (environment map) pela VU1 (item 15 da fila do documento mestre, seção 5.3).
 * O mapa é de esfera (sphere map): o S,T de cada vértice sai da normal dele já girada para o espaço da câmera,
 * S = 0,5 + 0,5 * nx e T = 0,5 - 0,5 * ny (o T = 0 é o alto da imagem: a normal virada para cima reflete o céu).
 * A VU1 faz essa conta (a entrada VU1Motor_Reflexo); o EE só manda a rotação da câmera e o objeto.
 * O desenho é uma segunda passada por cima do objeto, com os mesmos vértices (o mesmo Z: passa no teste GEQUAL) e
 * somada: Cd + Cs * força / 128. A imagem do mapa é feita pela engine (céu, horizonte e chão), 64x64 em 32 bits.
 */
#ifndef PS2_REFLEXO_H
#define PS2_REFLEXO_H

#include <tamtypes.h>

#define REFLEXO_TEX_LADO 64

/* a imagem do mapa (RGBA de 32 bits, R no byte de baixo como o GS quer), feita na primeira chamada */
const u32 *Reflexo_Textura(void);
/* Troca o mapa 64x64 do 2º passe VU1Motor_Reflexo por um matcap Blinn-Phong + Fresnel real (zero malloc). */
void Reflexo_UsarBlinn(float brilho, float forca, float fresnel, float sr, float sg, float sb);
/* Restaura o environment map procedural padrão (céu / horizonte / chão). */
void Reflexo_UsarPadrao(void);
/* Incrementa sempre que a textura em s_tex muda (para reenvio único de 16 KB ao GS). */
int Reflexo_Versao(void);
/* a escala e o deslocamento do S,T a partir da normal na câmera: (0,5, -0,5) e (0,5, 0,5) */
extern const float REFLEXO_ESCALA[4], REFLEXO_DESLOC[4];
/* a conta do EE (a referência do teste): rot = as 3 primeiras linhas da world_view (a normal na câmera = x*L0 + y*L1 +
 * z*L2) e o S,T que sai */
void Reflexo_ST(const float *rot, const float *nrm, float *s, float *t);

#endif
