/*
 * O diário de testes (o porte do diário do PS1; reescrito pelo Claude Code em 08/11/2026, regra 18): uma fila dos
 * últimos DIARIO_MAX acontecimentos da partida (entrou numa sala, quadro lento, morte, save, erro), que o jogo grava
 * no cartão (DIARIO.BIN) para quem testa ver depois por onde a partida passou.
 * O arquivo: "DIA2", u16 quantos, depois 8 bytes por entrada (u8 tipo, u8 sala, i16 valor, u32 quadro), do mais
 * antigo ao mais novo, e no fim a soma FNV-1a de 32 bits de tudo o que veio antes.
 */
#ifndef PS2_DIARIO_H
#define PS2_DIARIO_H

#define DIARIO_MAX 64

enum { DIARIO_SALA = 1, DIARIO_QUADRO_LENTO, DIARIO_MORTE, DIARIO_SAVE, DIARIO_ERRO, DIARIO_RELATO, DIARIO_RELATO_Z }; /* RELATO: o x em cm; RELATO_Z: o z (M13) */

/* Anota um acontecimento: o tipo, a sala (0..255, o número curto da sala), um valor (preso em -32768..32767) e o
 * quadro (0 = o contador do próprio diário, que conta as anotações). Com a fila cheia, a mais antiga sai. */
void Diario_Anotar(int tipo, int sala, int valor, unsigned int quadro);
/* Quantas entradas estão na fila. */
int Diario_Quantos(void);
/* A entrada i (0 = a mais antiga); devolve 0 se i está fora. */
int Diario_Entrada(int i, int *tipo, int *sala, int *valor, unsigned int *quadro);
/* Esvazia a fila. */
void Diario_Limpar(void);
/* Põe o arquivo em buf; devolve o tamanho ou -1 se não cabe. */
int Diario_Gravar(unsigned char *buf, int max);
/* Lê um arquivo de volta para a fila; devolve as entradas lidas ou -1 se ele está estragado. */
int Diario_Ler(const unsigned char *buf, int n);
/* DIARIOTEST: a fila guarda na ordem, a mais antiga sai quando enche, o arquivo volta igual e o estragado é recusado. */
int Diario_Teste(char *msg, int max);

#endif
