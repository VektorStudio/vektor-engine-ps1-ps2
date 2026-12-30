/*
 * O inventário padrão do jogo (item 40e da fila do documento mestre): até INV_MAX itens, cada um com um número (1 a
 * 65535, o que o jogo quiser: 1 = chave, 2 = munição...) e a quantidade (até 65535). Vai para o cartão no INVENT.BIN da
 * pasta do save (com o cabeçalho "PS2S" e a soma do cartao.c): "PS2I", a versão 1, quantos e os pares (número,
 * quantidade). O Studio lê e muda esse arquivo nos cartões do PC (SavesPc.ListarPs2/GravarPs2) refazendo a soma.
 * No Lua: ps2.inventario_adicionar(n, qtd), ps2.inventario_remover(n, qtd), ps2.inventario_qtd(n), ps2.inventario()
 * (uma tabela {[n] = qtd}), ps2.inventario_limpar(), ps2.inventario_salvar(), ps2.inventario_carregar().
 */
#ifndef PS2_INVENTARIO_H
#define PS2_INVENTARIO_H

#define INV_MAX 64

void Inv_Limpar(void);
/* Soma qtd ao item n (cria se não tem). 0 = n fora de 1..65535, qtd <= 0 ou o inventário cheio. A quantidade para em 65535. */
int Inv_Adicionar(int n, int qtd);
/* Tira qtd do item n (some ao chegar a 0). Devolve quanto tirou de verdade. */
int Inv_Remover(int n, int qtd);
int Inv_Qtd(int n);
/* Os itens (na ordem em que entraram): quantos; ids e qtds recebem até max. */
int Inv_Itens(int *ids, int *qtds, int max);
/* O cartão: 1 = gravou / leu (sem o INVENT.BIN, Inv_Carregar limpa e devolve 0). */
int Inv_Salvar(void);
int Inv_Carregar(void);
/* O 1º item do INVENT.BIN do cartão, sem mexer no inventário do jogo (o item do cartão do lobby, DT-163). 0 = não tem. */
int Inv_PrimeiroDoCartao(int *id, int *qtd);
/* INVTEST: soma, tira, os limites, o cheio, e grava, limpa e lê de volta do cartão. O inventário do jogo volta no fim. 1 = certo. */
int Inv_Teste(char *msg, int max);

/* F49: as combinações (A + B = B + A) e o segredo da inspeção, a mesma lógica do inventory.c do PS1. A tabela vem do Lua
 * (ps2.receita); combinar consome qa de A e qb de B e soma qres do resultado. */
#define INV_RECEITAS 32
typedef struct {
    unsigned short a, qa, b, qb, res, qres;
} InvReceita;
void Inv_ReceitasLimpar(void);
/* 0 = a tabela cheia ou um número fora de 1..65535 */
int Inv_Receita(int a, int qa, int b, int qb, int res, int qres);
/* o item que saiu ou 0 (sem receita ou sem as quantidades: nada muda) */
int Inv_Combinar(int a, int b);
/* O segredo: no item inspecionado, o ponto no giro (graus) só vale de frente, até "folga" graus do giro do item. Com o
 * item no inventário e o ponto de frente, o item vira o "novo" (1 sai, 1 entra); devolve o novo ou 0. */
int Inv_Revelar(int item, int novo, float giro, float folga, float giro_item);
/* COMBINATEST: as duas, com a ordem trocada, a falta, as ervas iguais, sem receita e o segredo de costas e de frente. */
int Inv_TesteCombinar(char *msg, int max);

#endif
