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

typedef struct {
    int n;
    float passo, amortecimento, rigidez, gravidade;
    float repouso[FILME_MAX_ELOS][3]; /* a forma de repouso, relativa à âncora */
    float elo[FILME_MAX_ELOS];
    float x[FILME_MAX_ELOS][3], antes[FILME_MAX_ELOS][3];
    float acumulado;
    int descartados;
} FilmeCorrente;

/* FILMEMAT: cada conta contra a versão errada do código colado no pedido do item 54. 1 = OK. */
int FilmeMat_Teste(char *msg, int max);

#endif
