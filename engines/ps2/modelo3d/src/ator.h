/*
 * Os atores (item 49f): os personagens animados que não são o jogador (os inimigos, os NPCs, o chefe), cada tipo com o
 * esqueleto, os clipes e a textura dele (src/atores_ia.c, gerado pelo Studio do atores.json: os personagens prontos de
 * inimigo do Studio ou um .glb com esqueleto). O formato é o mesmo do personagem do jogador (PersIa, personagem_ia.h);
 * as contas também (as matrizes dos ossos interpoladas entre os quadros do clipe, até 2 ossos por vértice), mas com o
 * estado de cada um à parte: o jogador continua no personagem.c.
 * O clipe sai do estado da entidade (entidade.c): parado e olhar = "parado"; patrulha = "andar"; perseguir = "correr"
 * (ou "andar"); atacar = "atacar"; dano = "ser atingido"; morto = "morrer" (sem repetir: fica no último quadro).
 * Com até PERS_OSSOS_VU ossos o skin vai pela VU1 (a mesma entrada do jogador); senão, pelo EE.
 */
#ifndef PS2_ATOR_H
#define PS2_ATOR_H

#include <tamtypes.h>
#include <math3d.h>
#include "personagem.h"
#include "personagem_ia.h"

#define ATORES_MAX 8 /* tipos de ator no jogo */

typedef struct {
    const char *nome;
    const PersIa *p;
    int atacar, dano, morrer, correr; /* os clipes além dos do jogador (-1 = não tem) */
    const char *const *ossos_nomes;   /* o nome de cada osso (p->ossos deles; o ps2.hitbox_osso usa) */
} AtorIa;

extern const AtorIa g_AtoresIa[];
extern const int g_AtoresIaCount;

/* o tipo pelo nome (o "nome" do atores.json); -1 = não tem */
int Ator_PorNome(const char *nome);
/* o osso pelo nome no tipo; -1 = não tem */
int Ator_Osso(int tipo, const char *nome);
/* 1 se o tipo existe e os dados cabem na engine */
int Ator_Valido(int tipo);
/* o clipe e o quadro do estado (EST_* do entidade.h) depois de t segundos nele; repete se o clipe tem laço */
int Ator_Clipe(int tipo, int estado, float t, float *quadro);
/* as matrizes dos ossos (3 linhas de 4 cada) no clipe e no quadro */
void Ator_Ossos(int tipo, int clipe, float quadro, float (*ossos)[12]);
/* A troca suave de clipe (item 52d): as matrizes do estado com quadros nele; nos ATOR_MISTURA primeiros quadros depois
 * de uma troca, a pose do estado de antes (que continua andando: quadros_antes + quadros) some aos poucos. estado_antes
 * = -1 (ou o mesmo clipe): igual ao Ator_Clipe + Ator_Ossos. O desenho usa; a hitbox não (a regra do jogo não muda). */
#define ATOR_MISTURA 12 /* 0,2 s */
void Ator_OssosEstado(int tipo, int estado, int quadros, int estado_antes, int quadros_antes, float (*ossos)[12]);
/* o skin no EE: as posições já viradas pelo yaw e levadas para (x, y, z); mn/mx (ou NULL) a caixa */
void Ator_SkinEE(int tipo, const float (*ossos)[12], float yaw, const float *pos, VECTOR *saida, float *mn, float *mx);
/* (DT-225) O mesmo skin no EE com outras posições de ligação (base: uma por vértice, os mesmos ossos e pesos; o casco do
 * contorno). */
void Ator_SkinEEBase(int tipo, const float (*ossos)[12], float yaw, const float *pos, const VECTOR *base, VECTOR *saida);
/* (DT-225) As normais pelo skin no EE: a rotação dos mesmos 2 ossos com os mesmos pesos e o giro do corpo (a mesma conta da
 * entrada com skin e luz da VU1; sem normalizar, como lá). */
void Ator_SkinNormaisEE(int tipo, const float (*ossos)[12], float yaw, const VECTOR *nrm, VECTOR *saida);

/* a paleta da VU1 (como o Personagem_Paleta): as colunas de cada osso com o giro; devolve os ossos (0 = não vai pela VU1) */
int Ator_Paleta(int tipo, const float (*ossos)[12], float yaw, VECTOR (*colunas)[4]);
/* os dados de skin da VU1 (como o Personagem_DadosSkin) */
void Ator_DadosSkin(int tipo, u32 (*skin)[4], int base_paleta);
/* I2: o tipo tem vértice com o 3º osso (o atores.json "ossos4"); o skin2 dos ossos 2 e 3 para a Vu1_ObjetoSkin4Luz */
int Ator_Ossos4(int tipo);
void Ator_DadosSkin2(int tipo, u32 (*skin2)[4], int base_paleta);
/* a caixa que cabe o ator em qualquer quadro e giro (em volta dos pés) */
void Ator_Caixa(int tipo, float *mn, float *mx);
/* O IK dos pés do ator (DT-164, como o do jogador no personagem.c): depois das matrizes do quadro, o pé que ficaria
 * dentro do chão sobe (o joelho dobra no mesmo plano, a coxa e a canela com o mesmo comprimento). chao(x, z, ymax) é o
 * chão do mundo (g_PersChao); pos e yaw, os do ator. Só para o tipo com 2 pernas reconhecidas pelo Studio (as pernas
 * do esqueleto). subiu (ou NULL) recebe quanto cada pé subiu. Devolve quantas pernas mexeram (0 = nada). */
int Ator_IK(int tipo, float (*ossos)[12], float yaw, const float *pos, float (*chao)(float, float, float), float *subiu);
/* ATORIK: o 1º tipo com 2 pernas: o chão abaixo (nada muda), 15 cm acima (os tornozelos no chão, os ossos do mesmo
 * tamanho), quem ganha o IK (o remoto sempre, o inimigo só ligado) e o custo por ator (pelo relógio dado). 1 = certo,
 * -1 = o jogo não tem ator com 2 pernas. */
int Ator_TesteIK(unsigned int (*relogio)(void), char *msg, int max);
/* ATORTEST: em cada tipo, o vértice e o quadro que o Studio calculou (como o PERSIA), o clipe de cada estado e o "morrer"
 * parado no último quadro. 1 = certo, -1 = o jogo não tem atores. */
int Ator_Teste(char *msg, int max);

/* F7 (29/11): os sons nos quadros dos clipes do ator ("sons" no atores.json): o tipo, o clipe, o quadro (30 por segundo),
 * o nome do som (o da tabela g_Sons) e o tom extra em centésimos de semitom. A tabela vem do atores_ia.c; sem ela, vazia. */
typedef struct {
    int tipo, clipe;
    float quadro;
    const char *som;
    int cents;
} AtorSom;

#define ATOR_SONS_MAX 32
extern const AtorSom g_AtoresSons[];
extern const int g_AtoresSonsCount;

/* 1 se o tipo tem sons de clipe */
int Ator_TemSons(int tipo);
/* Toca os sons do clipe que o quadro passou de antes até agora (os quadros crus do Ator_Clipe; antes < 0 = o clipe começou
 * agora, conta o quadro 0), no ponto pos do mundo. Devolve quantos pediu. */
int Ator_SonsDoQuadro(int tipo, int clipe, float antes, float agora, const float *pos);
/* ATORSONSTEST: os sons de uma tabela de teste num clipe de 8 quadros com laço (17 em 8 voltas) e sem laço (o que passa do
 * fim não toca). 1 = certo. */
int Ator_TesteSons(char *msg, int max);

#endif
