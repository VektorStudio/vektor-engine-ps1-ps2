/*
 * As marcas do mundo (item 26 da fila do documento mestre, o grupo B do blueprint): 4 KB = 32.768 marcas de sim/não que
 * o jogo usa para lembrar o que já aconteceu (a porta que destrancou, o item que pegou, o chefe que morreu, de cada
 * sala). Ficam na memória o jogo todo e vão para o cartão no save "MARCAS.BIN". No menu (fluxo.c), o Começar zera e o
 * Continuar lê do cartão. No Lua: ps2.marca(n) / ps2.marca(n, valor), ps2.marcas_salvar(), ps2.marcas_zerar().
 */
#ifndef PS2_MARCAS_H
#define PS2_MARCAS_H

#define MARCAS_BYTES 4096
#define MARCAS_TOTAL (MARCAS_BYTES * 8)

/* 0 ou 1 (fora de 0..32767: 0) */
int Marcas_Ler(int n);
/* liga (1) ou desliga (0); fora de 0..32767 não faz nada. Devolve 1 se mudou algo. */
int Marcas_Gravar(int n, int valor);
void Marcas_Zerar(void);
/* quantas estão ligadas */
int Marcas_Contar(void);
/* o cartão: 1 = gravou / leu (sem o save no cartão, Marcas_Carregar zera e devolve 0) */
int Marcas_Salvar(void);
int Marcas_Carregar(void);
/* MARCASTEST: liga as marcas das bordas e algumas no meio, grava no cartão, zera, lê de volta e confere; e as de fora do
 * limite recusadas. As marcas do jogo voltam como estavam no fim. 1 = certo. */
int Marcas_Teste(char *msg, int max);

#endif
