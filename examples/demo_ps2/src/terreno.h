/*
 * O terreno do jogo: uma grade regular de N x N vértices tirada de um mapa de altura (src/terreno_ia.c, gerado pelo
 * Ps2Terreno do Studio a partir de assets/terreno/altura.png; vazio = o chão de xadrez da engine). A grade fica centrada
 * na origem, com células quadradas de lado = tamanho / (N - 1), e é dividida em setores de TERR_SETOR x TERR_SETOR
 * células: cada setor tem a sua caixa, e o Mundo_Desenhar manda para a VU1 os setores inteiros na tela, o resto para o
 * recorte do EE, e não desenha os que estão fora (as diretrizes de hardware do projeto: grade em setores com recorte
 * pela caixa). Cada célula vira 2 triângulos com a diagonal do canto (x0, z0) ao (x1, z1), e a altura do chão em
 * qualquer ponto (Terreno_Altura) é a do triângulo desenhado: os pés ficam em cima da superfície que se vê.
 */
#ifndef PS2_TERRENO_H
#define PS2_TERRENO_H

#include <tamtypes.h>
#include <math3d.h>

#define TERR_MAX_LADO 65                                          /* até 64 x 64 células */
#define TERR_MAX_VERTS ((TERR_MAX_LADO - 1) * (TERR_MAX_LADO - 1) * 6)
#define TERR_SETOR 8                                              /* células por lado de um setor */
#define TERR_MAX_SETORES (((TERR_MAX_LADO - 1 + TERR_SETOR - 1) / TERR_SETOR) * ((TERR_MAX_LADO - 1 + TERR_SETOR - 1) / TERR_SETOR))

typedef struct {
    int inicio, verts;      /* os vértices do setor em pos/cor */
    int largura, altura;    /* as células do setor em x e em z (linha a linha de -Z para +Z, 6 vértices por célula) */
    float min[3], max[3];   /* a caixa do setor */
} TerrSetor;

/* 1 se o projeto tem terreno (o terreno_ia.c tem uma grade de pelo menos 2 x 2). */
int Terreno_Existe(void);
/* Monta os triângulos do terreno, setor por setor, em pos/cor (até TERR_MAX_VERTS); devolve os vértices. */
int Terreno_Montar(VECTOR *pos, VECTOR *cor);
/* Refaz as cores do terreno (as do Terreno_Montar, na mesma ordem) com os fatores de cada vértice da grade (grade: R, G, B
 * por vértice, 128 = nada muda; NULL = as cores de sempre): cor = g_TerrCor x (fator / 128). Devolve os vértices
 * escurecidos (os desenhados); *onde (pode ser NULL) recebe o 1º desenhado do vértice da grade "amostra" (-1 se não tem).
 * É da troca de sala (DT-200), nunca por quadro. */
int Terreno_Recolorir(VECTOR *cor, const unsigned char *grade, int amostra, int *onde);
/* Os setores (depois do Terreno_Montar). */
const TerrSetor *Terreno_Setores(int *n);
/* A altura do chão em (x, z), a do triângulo desenhado; fora da grade, a da borda mais perto. 0 sem terreno. */
float Terreno_Altura(float x, float z);
/* A menor altura do chão no retângulo [x0, x1] x [z0, z1]: a menor dos cantos de todas as células que tocam nele (cada
 * triângulo fica entre os cantos dele, então nenhum ponto do chão ali é mais baixo). *dentro = 1 se o retângulo está
 * inteiro na grade (fora dela não há chão desenhado). 0 sem terreno (e *dentro = 0). maior (pode ser NULL): a maior altura dos mesmos cantos
 * (nenhum ponto do chão ali é mais alto). */
float Terreno_MenorAlturaRet(float x0, float x1, float z0, float z1, int *dentro, float *maior);
/* O autoteste TERRENO: a altura nos vértices igual à da tabela, no meio de uma célula igual à do triângulo, os setores
 * cobrindo todos os triângulos e as caixas com todos os vértices. 1 = certo. */
int Terreno_Teste(char *msg, int max);

#endif
