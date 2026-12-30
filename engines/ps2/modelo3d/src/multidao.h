/*
 * U2 (28/11/2026): a multidão. Até MULT_MAX NPCs leves de 32 bytes num vetor fixo, com a lista de livres em O(1) (nada de
 * malloc no laço). Cada um anda num laço de pontos (Mult_Pontos: um caminho para todos, cada NPC começa num ponto e
 * anda na sua velocidade) pelas faixas da IA do U1 (perto todo quadro, longe a cada 4, 16 ou 64, andando o passo
 * inteiro). Só os MULT_LUGARES mais perto do jogador (até MULT_VISTA m) aparecem: cada um vai para um dos 32 lugares de
 * desenho, entidades ENT_MULTIDAO reservadas uma vez, com o ator do tipo (o modelo do ator fica uma vez só na memória);
 * a entidade só recebe a posição, o giro e o andar. Perto do jogador, Mult_Promover tira o NPC da multidão e o põe como
 * entidade de verdade (ENT_NPC, com o mesmo ator), para conversar ou reagir.
 */
#ifndef PS2_MULTIDAO_H
#define PS2_MULTIDAO_H

#define MULT_MAX 1024
#define MULT_LUGARES 32
#define MULT_PONTOS 32
#define MULT_VISTA 30.0f

/* Cria n NPCs do ator (o número do atores_ia.c; -1 = sem desenho) espalhados nos pontos do caminho. Devolve quantos
 * couberam. */
int Mult_Criar(int ator, int n);
/* Apaga um (O(1)) e todos. */
void Mult_Apagar(int id);
void Mult_Limpar(void);
/* O caminho em laço (x, z em pares, até MULT_PONTOS pontos). */
void Mult_Pontos(const float *xz, int n);
/* Um quadro: anda, escolhe os MULT_LUGARES mais perto do jogador e põe nos lugares de desenho. */
void Mult_Quadro(const float *jog);
/* Os vivos, os desenhados no último quadro e o NPC mais perto do jogador (-1 = nenhum). */
int Mult_Vivos(void);
int Mult_Desenhados(void);
/* Tira o NPC mais perto do jogador (até max_m metros) da multidão e o cria como ENT_NPC; devolve a entidade ou -1. */
int Mult_Promover(const float *jog, float max_m);
/* MULTIDAOTEST: criar e apagar os 1.024 (a lista de livres íntegra, a ordem O(1)), andar pelo caminho e os 32 lugares
 * com os mais perto. 1 = OK. */
int Mult_Teste(char *msg, int max);

#endif
