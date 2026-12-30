/*
 * Os créditos (item 29d do Anexo C, blueprint E): as linhas sobem pela tela, por cima de um fundo preto, de baixo até
 * sumirem em cima. A linha que começa com "#" é um título (amarelo); a vazia é um espaço. Quando a última some, os
 * créditos acabam (o main.c chama o creditos_fim() do script). Este módulo tem a lógica (a posição de cada linha por
 * quadro); o desenho usa o texto da engine.
 */
#ifndef PS2_CREDITOS_H
#define PS2_CREDITOS_H

#include <tamtypes.h>

#define CREDITOS_LINHAS 96
#define CREDITOS_CHARS 64
#define CREDITOS_ALTURA 24  /* pixels entre as linhas */

/* os avisos de terceiros (item 37): as linhas para o fim dos créditos (ps2.creditos_avisos) */
extern const char *const g_CreditosAvisos[];
extern const int g_CreditosAvisosN;
/* as atribuições dos assets do projeto (src/avisos_ia.c, gerado pelo Studio): vão depois das linhas acima */
extern const char *const g_AvisosProjeto[];
extern const int g_AvisosProjetoN;

/* Começa com as linhas dadas, subindo vel pixels por quadro (1 a 8), numa tela de altura h. */
void Creditos_Iniciar(const char *const *linhas, int n, int vel, int h);
void Creditos_Parar(void);
int Creditos_Ativos(void);
/* Um quadro: sobe. Devolve 1 no quadro em que acabam (a última linha passou do topo). */
int Creditos_Quadro(void);
/* A linha i: o texto (sem o "#"), o y na tela e se é título. 0 = não existe. */
int Creditos_Linha(int i, const char **texto, int *y, int *titulo);
int Creditos_Quantas(void);
/* CREDITOSTEST: 3 linhas (um título, um espaço, um nome) numa tela de 448, a 4 px por quadro: as posições, quando
 * acabam, o "#" tirado. 1 = certo. */
int Creditos_Teste(char *msg, int max);
void Creditos_Altura(int h); /* a altura da tela (o main.c, no começo): a de Creditos_Iniciar com h = 0 */
#ifndef CREDITOS_SO_LOGICA
#include <packet.h>
#include <draw.h>
/* O fundo preto na tela inteira e as linhas que estão na tela, no meio (fora do ps2gl). */
qword_t *Creditos_Desenhar(qword_t *q, int largura, int altura);
/* CREDITOSTELA: um título e um nome desenhados sobre um cinza e lidos da tela: o fundo preto, o título amarelo na altura
 * dele e o nome claro na dele. 1 = certo. */
int Creditos_TesteTela(const framebuffer_t *tela, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int), char *msg, int max);
#endif

#endif
