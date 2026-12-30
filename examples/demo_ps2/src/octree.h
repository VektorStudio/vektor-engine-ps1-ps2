/*
 * Colisão por octree com o scratchpad (item 7 da fila do documento mestre, 2.2/7.5). As caixas paradas do mundo (o cubo,
 * as caixas dos objetos, mais tarde os cenários) vão para uma octree montada ao carregar: cada nó divide o espaço em 8;
 * uma folha guarda as caixas que tocam nela (até OCT_FOLHA, ou na profundidade máxima). A cada quadro, o jogador pede
 * só as caixas perto dele (a região que ele alcança no passo); elas vêm na ordem do vetor original (a colisão empurra
 * caixa por caixa: a ordem tem de ser a mesma de antes) e são copiadas para o scratchpad do EE (16 KB de memória rápida
 * dentro do chip), onde o laço da colisão as lê sem passar pelo cache.
 *
 * O mapa do scratchpad (0x70000000, 16 KB):
 *   0x0000..0x3BFF  o libmpeg (os blocos e a compensação de movimento do MPEG no IPU);
 *   0x3C00..0x3FFF  a colisão: até SPR_COLISAO_MAX caixas candidatas (mais que isso, ficam na RAM).
 */
#ifndef PS2_OCTREE_H
#define PS2_OCTREE_H

#include "jogador.h"

#define OCT_MAX_CAIXAS 1024
#define OCT_MAX_NOS 1024
#define OCT_MAX_REFS 8192
#define OCT_FOLHA 6
#define OCT_PROF 6

#define SPR_BASE 0x70000000u
#define SPR_COLISAO_OFS 0x3C00u
#define SPR_COLISAO_MAX ((0x4000u - SPR_COLISAO_OFS) / sizeof(Caixa))

typedef struct {
    float min[3], max[3];
    int filho;           /* o 1º dos 8 filhos (seguidos); -1 = folha */
    int ref_ini, ref_n;  /* as caixas da folha (índices em refs) */
} OctNo;

typedef struct {
    OctNo nos[OCT_MAX_NOS];
    int refs[OCT_MAX_REFS];
    int n_nos, n_refs, n_caixas, pronta;
    const Caixa *caixas; /* as caixas da montagem (a consulta confere cada uma) */
    int marca[OCT_MAX_CAIXAS], carimbo;
} Octree;

/* Monta a octree das n caixas. 1 = ok; 0 = não coube (mais caixas, nós ou referências que o máximo: quem usa pega
 * todas as caixas). */
int Octree_Montar(Octree *o, const Caixa *c, int n);
/* As caixas que tocam a região (mn, mx), em ordem crescente de índice (as das folhas que tocam a região, conferidas uma
 * a uma). Devolve quantas (até max). As caixas da montagem não podem mudar de lugar depois. */
int Octree_Consultar(Octree *o, const float *mn, const float *mx, int *saida, int max);
/* Um passo do jogador só com as caixas perto dele (pela octree, copiadas para o scratchpad), igual ao Jogador_Passo com
 * todas. Sem octree pronta, usa todas. */
void Octree_PassoJogador(Octree *o, Jogador *j, const Caixa *todas, int n, float dx, float dz, int pular);
/* OCTREETEST: 300 caixas sorteadas, 200 consultas iguais à força bruta (as mesmas caixas, na mesma ordem); o scratchpad
 * grava e lê; e 600 passos do jogador num campo de caixas com a octree iguais (bit a bit) aos com todas. 1 = OK. */
int Octree_Teste(char *msg, int max);

#endif
