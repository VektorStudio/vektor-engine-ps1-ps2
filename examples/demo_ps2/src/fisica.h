/*
 * A física de corpos rígidos pelo ODE (TJ5a, 17/11/2026; o pedido do usuário: trazer o que o AthenaEnv e o Tyra têm de bom
 * "sem recriar do zero"). O ODE 0.5 (a biblioteca que o AthenaEnv usa, licença BSD) vai sem nenhuma mudança, compilado e
 * instalado pelo tools/ps2_setup/ode.sh; este arquivo é só a ponte entre ele, o mundo da engine e o Lua.
 *
 * O que o ODE faz aqui: até FISICA_MAX corpos (esfera, caixa e cápsula) com massa, gravidade, giro (a caixa tomba), quique,
 * atrito e a batida entre eles; o chão em y = 0 mais a altura do terreno; as caixas de colisão do mundo como paredes
 * paradas. O corpo parado dorme (não custa nada) até ser empurrado ou batido; na pausa, tudo para.
 * Os corpos não se desenham: o jogo põe o modelo na posição e no giro (em volta do eixo vertical) do corpo a cada quadro.
 * Sem a colisão por malha (trimesh): ela pede o OPCODE, de licença ainda a conferir (DT-492).
 */
#ifndef PS2_FISICA_H
#define PS2_FISICA_H

#include "jogador.h" /* Caixa */

#define FISICA_MAX 32

enum { FISICA_ESFERA = 0, FISICA_CAIXA = 1, FISICA_CAPSULA = 2 };

/* Cria um corpo. Esfera: a = raio. Caixa: a, b, c = os lados (x, y, z). Cápsula de pé: a = raio, b = a altura do meio
 * (sem as tampas). Massa em kg. Devolve o número (0..MAX-1) ou -1 (cheio, valor errado ou sem memória). */
int Fisica_Criar(int forma, float x, float y, float z, float a, float b, float c, float massa);
/* O quique e o atrito, de 0 a 1 (começam em 0,3 e 0,6). 0 = não existe. */
int Fisica_Material(int id, float quique, float atrito);
/* Soma a velocidade (m/s) e acorda. 0 = não existe. */
int Fisica_Empurrar(int id, float vx, float vy, float vz);
/* A posição, o giro em volta do eixo vertical (radianos, o do ps2.objeto_mover) e a matriz de giro 3x3 (por linhas; pode
 * ser NULL). Devolve 1 acordado, 2 dormindo, 0 não existe. */
int Fisica_Ler(int id, float *pos, float *giro_y, float *rot9);
/* Parado e acordado nesse lugar, sem giro. 0 = não existe. */
int Fisica_Colocar(int id, float x, float y, float z);
void Fisica_Apagar(int id);
/* Apaga todos os corpos (a troca de sala). */
void Fisica_Limpar(void);
/* Quantos existem e quantos estão acordados. */
int Fisica_Contar(int *acordados);
/* Anda um quadro (1/60 s) com as caixas do mundo como paredes (refeitas só quando mudam). */
void Fisica_Passo(const Caixa *caixas, int n_caixas);
/* Os ciclos do EE (cpu_ticks) do último passo e os bytes que o ODE tem pedidos agora (e o maior até aqui). */
unsigned Fisica_Ticks(void);
int Fisica_Bytes(int *pico);

/* FISICATEST: a esfera solta de 3 m para no chão e dorme; a esfera jogada contra uma parede não a atravessa; a caixa solta
 * girada tomba e fica com uma face no chão; a caixa empurrada para pelo atrito (perto de v² / 2µg); o 33º corpo é recusado;
 * a memória volta ao começo depois do Limpar; o custo de 32 corpos batendo num passo. 1 = certo. */
int Fisica_Teste(char *msg, int max);

#endif
