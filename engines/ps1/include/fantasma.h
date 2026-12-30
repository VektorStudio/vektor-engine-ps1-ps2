/* F62 (04/12/2026): o fantasma do contra o tempo. A fita de posições (a cada FANTASMA_PASSO quadros, um quadro-chave com
 * a posição e o giro) gravada numa partida e tocada na seguinte: o boneco do fantasma segue a posição interpolada, sem
 * colisão. Só a lógica; o jogo desenha o boneco translúcido. */
#ifndef FANTASMA_H
#define FANTASMA_H

#include <stdint.h>

#define FANTASMA_PASSO 8

typedef struct {
    int32_t x, y, z;
    int16_t giro; /* 0..4095 */
    uint16_t pad;
} FantasmaChave;

/* as chaves ficam num vetor do jogo (16 bytes cada: 1024 dão ~136 s a 60 Hz), que escolhe onde (a RAM é curta) */
typedef struct {
    FantasmaChave *k;
    uint32_t max, n;
} FantasmaFita;

void Fantasma_Limpar(FantasmaFita *f, FantasmaChave *chaves, uint32_t max);
/* chamado a cada quadro da partida: guarda um quadro-chave a cada FANTASMA_PASSO (0 = cheia) */
int Fantasma_Gravar(FantasmaFita *f, uint32_t quadro, int32_t x, int32_t y, int32_t z, int giro);
/* a posição no quadro (interpolada entre as chaves; o giro pelo caminho mais curto); 0 = a fita acabou (fica na última) */
int Fantasma_Posicao(const FantasmaFita *f, uint32_t quadro, int32_t *x, int32_t *y, int32_t *z, int *giro);
/* a fita que o jogo toca agora (NULL = nenhuma): o main.c desenha o boneco do jogador translúcido na posição dela, um
 * quadro da fita por quadro do jogo, do começo */
void Fantasma_Tocar(const FantasmaFita *f);
/* a posição do quadro atual da fita tocada (e avança um quadro); 0 = nenhuma fita */
int Fantasma_Quadro(int32_t *x, int32_t *y, int32_t *z, int *giro);
/* o autoteste (FANTASMATEST, no emulador e no PC): grava um trajeto e confere a posição tocada. 1 = certo */
int Fantasma_Teste(char *msg, int max);

/* F63 (04/12/2026, do camera_carro.c): o zoom da câmera de TV pela distância ao alvo: de 75° (em perto ou menos) a 25°
 * (em longe ou mais). Devolve o H da GTE (160 / tan(FOV / 2), da tabela de 5 em 5 graus) e, se fov_dec, o FOV em
 * décimos de grau. */
int32_t CameraTv_Foco(int32_t dist, int32_t perto, int32_t longe, int32_t *fov_dec);

/* F63 (08/12/2026): as câmeras fixas do replay (o perto e o longe do zoom; 1 m = 1024) */
#define TV_PERTO (3 * 1024)
#define TV_LONGE (24 * 1024)
/* a câmera (das n posições fixas) mais perto do alvo; a distância dela vai em *dist. -1 = nenhuma */
int Fantasma_TvEscolher(const int32_t (*cams)[3], int n, const int32_t *alvo, int32_t *dist);
/* as câmeras de TV do jogo (o vetor fica com ele; n = 0 tira): tocando a fita, o main.c põe a vista da mais perto do
 * fantasma olhando para ele e o H do zoom */
void Fantasma_TvCameras(const int32_t (*cams)[3], int n);
/* a câmera de TV para o alvo (o fantasma do quadro anterior): o olho e o H. 0 = sem câmeras */
int Fantasma_TvQuadro(const int32_t *alvo, int32_t *olho, int *h);
/* o autoteste (FANTASMATVTEST): o ângulo e o H em duas distâncias e a escolha da câmera. 1 = certo */
int Fantasma_TesteTv(char *msg, int max);

#endif
