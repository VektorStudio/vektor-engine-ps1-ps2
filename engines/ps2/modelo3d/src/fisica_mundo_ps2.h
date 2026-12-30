/*
 * PS2 ENGINE - FISICA INTERATIVA DE LEVEL DESIGN (CAIXA/PLACA, PLATAFORMA, ESCADA, AGUA/O2)
 */
#ifndef PS2_FISICA_MUNDO_H
#define PS2_FISICA_MUNDO_H

#define FIS2_CAIXAS 12
#define FIS2_PLATS  12
#define FIS2_ESCADAS 12
#define FIS2_AGUAS  8

void  Fis2_Limpar(void);
int   Fis2_AddCaixa(float x, float y, float z, float meia_larg, float placa_x, float placa_z, int sinal);
int   Fis2_AddPlataforma(float x0, float y0, float z0, float x1, float y1, float z1, float meia_larg, float vel);
int   Fis2_AddEscada(float x, float z, float y_base, float y_topo, float raio);
int   Fis2_AddAgua(float min_x, float max_x, float min_z, float max_z, float piso_y, float sup_y);
int   Fis2_Passo(float dt, float *px, float *py, float *pz, float *vy, float mv_x, float mv_z, int pular);
int   Fis2_SinalPlaca(int sinal);
float Fis2_Oxigenio(void);
int   Fis2_NaAgua(void);
int   Fis2_NaEscada(void);
int   Fis2_CaixaInfo(int i, float *x, float *y, float *z, float *hw, int *acionada);
int   Fis2_PlatInfo(int i, float *x, float *y, float *z, float *hw);
int   Fis2_Teste(char *msg, int max);

#endif
