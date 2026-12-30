/*
 * F61: o corpo mole (ragdoll). Seis pontos com Verlet (a velocidade é a diferença entre a posição de agora e a do quadro
 * anterior) e as hastes de distância entre eles, resolvidas em algumas voltas; o chão é um plano em y = chao com atrito.
 * As hastes vão pela VU0 em modo macro no EE (as instruções da VU0 no fluxo do EE, como o simd.c); no PC, pela mesma conta
 * em C. Os ossos do modelo seguem os pontos: cada osso liga dois pontos, e a matriz dele é a rotação que leva o osso da
 * pose de bind para a direção de agora, com a junta de cima no ponto (Ragdoll_Osso).
 *
 * Os pontos: 0 a cabeça, 1 o peito, 2 a mão esquerda, 3 a mão direita, 4 o pé esquerdo, 5 o pé direito.
 */
#ifndef PS2_RAGDOLL_H
#define PS2_RAGDOLL_H

#define RAGDOLL_PONTOS 6
#define RAGDOLL_HASTES 9
#define RAGDOLL_VOLTAS 8 /* as voltas das hastes por passo */

enum { RAGDOLL_CABECA, RAGDOLL_PEITO, RAGDOLL_MAO_E, RAGDOLL_MAO_D, RAGDOLL_PE_E, RAGDOLL_PE_D };

typedef struct {
    float p[RAGDOLL_PONTOS][4] __attribute__((aligned(16)));    /* a posição de agora (w sem uso) */
    float ant[RAGDOLL_PONTOS][4] __attribute__((aligned(16)));  /* a do passo anterior */
    float haste[RAGDOLL_HASTES][4] __attribute__((aligned(16))); /* x = o comprimento, y = 0,5 (cada ponta anda a metade), w = o piso de d² */
    float chao;
    int parado; /* quantos passos seguidos quase sem mexer (>= 30: dormiu) */
} Ragdoll;

/* Começa na pose dada (6 pontos x, y, z): as hastes ficam com os comprimentos dela; v = a velocidade inicial (m/s). */
void Ragdoll_Iniciar(Ragdoll *r, const float pontos[RAGDOLL_PONTOS][3], const float v[3], float chao);
/* Um passo de dt segundos: a gravidade, o Verlet, as hastes (vu0 = 1: pela VU0 no EE; no PC sempre em C) e o chão. */
void Ragdoll_Passo(Ragdoll *r, float dt, int vu0);
/* O pior desvio das hastes (|d - comprimento| / comprimento). */
float Ragdoll_Desvio(const Ragdoll *r);
/* A matriz do osso que vai do ponto a ao ponto b, em 3 linhas de 4 (a mesma das matrizes dos clipes: v' = R v + t): a
 * rotação mais curta que leva (bind_b - bind_a) para (p[b] - p[a]), com bind_a levado a p[a]. */
void Ragdoll_Osso(const Ragdoll *r, int a, int b, const float bind_a[3], const float bind_b[3], float m[12]);

/* Que haste cada osso do esqueleto segue: o tronco (peito → cabeça), um braço (peito → mão) ou uma perna (peito → pé),
 * e os 6 pontos na pose de bind. Os dedos seguem a mão; o que não é braço nem perna segue o tronco. */
#define RAGDOLL_MAX_OSSOS 128
typedef struct {
    float bind[RAGDOLL_PONTOS][3];
    unsigned char ponta[RAGDOLL_MAX_OSSOS]; /* o ponto da outra ponta da haste (a de cima é sempre o peito) */
    int osso[RAGDOLL_PONTOS];               /* o osso de cada ponto */
    int ossos;
} RagdollMapa;
/* Monta pelo esqueleto (pai e junta de bind de cada osso, como no PersIa), os ossos das pernas (o 3º de cada trio é o
 * do tornozelo) e o da cabeça, e as mãos pelos nomes ("LeftHand", "mixamorig:LeftHand", "mao_e"...). 1 = achou os 6. */
int Ragdoll_Mapa(RagdollMapa *m, const int *pai, const float *junta, int ossos, const char *const *nomes, const int pernas[6], int cabeca);
/* Os 6 pontos a partir das matrizes de agora (o quadro do clipe em que o corpo amoleceu). */
void Ragdoll_PontosDaPose(const RagdollMapa *m, const float (*ossos)[12], float pontos[RAGDOLL_PONTOS][3]);
/* As matrizes de todos os ossos pelos pontos de agora. */
void Ragdoll_Ossos(const Ragdoll *r, const RagdollMapa *m, float (*ossos)[12]);
/* RAGDOLLTEST: solta o corpo de 2 m com um empurrão: as hastes não esticam, o corpo para no chão sem atravessar e o osso
 * segue os pontos; no EE, a VU0 dá o mesmo que a conta em C. 1 = certo. */
int Ragdoll_Teste(char *msg, int max);

#endif
