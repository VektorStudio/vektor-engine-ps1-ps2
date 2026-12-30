/*
 * Uma área de memória fixa (um vetor estático, reservado uma vez) com alocar, liberar e realocar: as diretrizes de
 * hardware do projeto pedem nada de malloc/free durante o laço do jogo. Quem precisa de memória que vai e vem (o Lua)
 * usa uma arena; quando ela acaba, a alocação falha (o Lua dá "not enough memory", o jogo continua).
 * Os blocos ficam um atrás do outro, cada um com um cabeçalho de 16 bytes (o tamanho dele, o do anterior e se está
 * livre); liberar junta o bloco com os vizinhos livres; alocar procura o primeiro livre que serve a partir de onde a
 * última procura parou e corta o que sobra. Tudo alinhado a 16 bytes (um qword).
 */
#ifndef PS2_ARENA_H
#define PS2_ARENA_H

#include <stddef.h>

typedef struct {
    unsigned char *ini;
    size_t tam, usado, pico;
    unsigned char *dica; /* onde a próxima procura começa */
} Arena;

/* Prepara a arena sobre a memória dada (alinhada a 16; tam múltiplo de 16, pelo menos 64). */
void Arena_Iniciar(Arena *a, void *memoria, size_t tam);
void *Arena_Alocar(Arena *a, size_t n);
void Arena_Liberar(Arena *a, void *p);
/* Como o realloc: p NULL = alocar; n 0 = liberar (devolve NULL); sem espaço = NULL e p continua valendo. */
void *Arena_Realocar(Arena *a, void *p, size_t n);

#endif
