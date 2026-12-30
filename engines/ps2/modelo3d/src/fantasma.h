/* F62 (04/12/2026): o fantasma do contra o tempo no PS2, como o fantasma.c do PS1. A fita de posições (a cada
 * FANTASMA_PASSO quadros, a posição e o giro) gravada numa partida e tocada na seguinte; o boneco do fantasma segue a
 * posição interpolada, sem colisão. As chaves ficam num vetor do jogo. Só a lógica; o jogo desenha o boneco translúcido. */
#ifndef PS2_FANTASMA_H
#define PS2_FANTASMA_H

#define FANTASMA_PASSO 8

typedef struct {
    float x, y, z, giro; /* giro em radianos */
} FantasmaChave;

typedef struct {
    FantasmaChave *k;
    unsigned max, n;
} FantasmaFita;

void Fantasma_Limpar(FantasmaFita *f, FantasmaChave *chaves, unsigned max);
/* chamado a cada quadro da partida: guarda uma chave a cada FANTASMA_PASSO (0 = cheia) */
int Fantasma_Gravar(FantasmaFita *f, unsigned quadro, float x, float y, float z, float giro);
/* a posição no quadro (interpolada; o giro pelo caminho mais curto); 0 = a fita acabou (fica na última chave) */
int Fantasma_Posicao(const FantasmaFita *f, unsigned quadro, float *x, float *y, float *z, float *giro);
/* o autoteste (FANTASMATEST, no emulador e no PC). 1 = certo */
int Fantasma_Teste(char *msg, int max);

/* F63 (08/12/2026): as câmeras de TV do replay: o campo de visão vertical (em graus) pela distância ao alvo, 75 até
 * TV_PERTO metros, 25 de TV_LONGE em diante, linear entre os dois */
#define TV_PERTO 3.0f
#define TV_LONGE 24.0f
float Fantasma_TvFov(float distancia);
/* a câmera (das n posições fixas) mais perto do alvo; a distância dela vai em *dist. -1 = nenhuma */
int Fantasma_TvEscolher(const float (*cams)[3], int n, const float *alvo, float *dist);
/* o autoteste (FANTASMATVTEST): o ângulo em duas distâncias e a escolha da câmera. 1 = certo */
int Fantasma_TesteTv(char *msg, int max);

#endif
