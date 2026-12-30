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

#endif
