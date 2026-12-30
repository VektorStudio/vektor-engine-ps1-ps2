/*
 * A matemática do Filme 3D no console (item 54a; a mesma do Studio em src/Ps1Engine.Core/Filme3d/Filme3dMatematica.cs):
 * - FilmeMat_Slerp: o SLERP pelo caminho curto (q e -q são a mesma rotação) e, com o ângulo perto de zero, a
 *   interpolação linear normalizada (o SLERP dividiria por um seno quase zero). Quatérnio em (x, y, z, w);
 * - FilmeMat_Quadro / FilmeMat_Amostra: a grade do modo de vídeo (NTSC 60000/1001 Hz, PAL 50 Hz) pelo relógio das
 *   amostras do áudio, na taxa real do arquivo, em inteiros de 64 bits (60 Hz no lugar de 59,94 escorrega 3,6 s por hora);
 * - FilmeCorrente: o Verlet de uma corrente (cabelo, roupa) com passo fixo e no máximo FILME_MAX_PASSOS por quadro (o
 *   tempo que sobra num quadro lento é descartado, senão a mola explode);
 * - FilmeMat_CentroDeMassa: os 32 pontos com a tabela de Dempster (1955) publicada por Winter (2009), Tabela 4.1.
 * O olhar e a mão presos a um ponto usam o que já existe em ik.c (Ik_Olhar e Ik_DoisOssos).
 */
#ifndef PS2_FILME_MAT_H
#define PS2_FILME_MAT_H

#define FILME_MAX_ELOS 8
#define FILME_MAX_PASSOS 4

/* o modo de vídeo da grade */
enum { FILME_NTSC = 0, FILME_PAL = 1 };

void FilmeMat_Slerp(const float *a, const float *b, float t, float *saida);
/* o quadro da grade em que cai a amostra (para baixo) e a primeira amostra do quadro (para cima) */
long long FilmeMat_Quadro(long long amostra, int taxa, int modo);
long long FilmeMat_Amostra(long long quadro, int taxa, int modo);

typedef struct {
    int n;
    float passo, amortecimento, rigidez, gravidade;
    float repouso[FILME_MAX_ELOS][3]; /* a forma de repouso, relativa à âncora */
    float elo[FILME_MAX_ELOS];
    float x[FILME_MAX_ELOS][3], antes[FILME_MAX_ELOS][3];
    float acumulado;
    int descartados;
} FilmeCorrente;

void FilmeCorrente_Iniciar(FilmeCorrente *c, const float (*repouso)[3], int n, float passo, float amortecimento, float rigidez);
/* anda o tempo de um quadro com a âncora (e o giro dela, 3x3 linha a linha) deste quadro; devolve quantos passos deu */
int FilmeCorrente_Avancar(FilmeCorrente *c, float dt, const float *ancora, const float *giro);

/* p: os 32 pontos (x, y, z); c: o centro de massa */
void FilmeMat_CentroDeMassa(const float (*p)[3], float *c);

/* FILMEMAT: cada conta contra a versão errada do código colado no pedido do item 54. 1 = OK. */
int FilmeMat_Teste(char *msg, int max);

#endif
