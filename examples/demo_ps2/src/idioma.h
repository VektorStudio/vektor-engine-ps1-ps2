/*
 * Os idiomas do jogo (o porte das tabelas de texto do PS1; reescrito pelo Claude Code em 08/11/2026, regra 18).
 * O idioma 0 é o português, o do próprio texto do jogo: Idioma_Texto devolve o texto como veio. Cada idioma a mais é
 * uma tabela de pares (o hash FNV-1a de 32 bits do texto em português -> o texto traduzido), em ordem crescente do
 * hash, achada por busca binária. Quem guarda as tabelas e os textos é quem registra (o script.c copia os do Lua).
 * No Lua: ps2.idioma_tabela(nome, {...}), ps2.idioma([n]), ps2.traduzir(texto); o ps2.texto, a legenda e o diálogo
 * já passam pelo Idioma_Texto.
 */
#ifndef PS2_IDIOMA_H
#define PS2_IDIOMA_H

#define IDIOMA_MAX 8 /* o português e mais 7 */

typedef struct {
    unsigned int hash;
    const char *texto;
} IdiomaPar;

typedef struct {
    const char *nome;
    const IdiomaPar *pares; /* em ordem crescente do hash */
    int n;
} IdiomaTabela;

/* O hash FNV-1a de 32 bits do texto (NULL = o hash do texto vazio). */
unsigned int Idioma_Hash(const char *s);
/* Registra um idioma; devolve o número dele (1..IDIOMA_MAX-1) ou 0 se não cabe ou a tabela está errada. */
int Idioma_Registrar(const IdiomaTabela *t);
/* Escolhe o idioma (o número fora dos registrados volta ao português). */
void Idioma_Escolher(int id);
int Idioma_Atual(void);
/* O nome do idioma ("Português" para o 0; "" para um número que não existe). */
const char *Idioma_Nome(int id);
/* O texto no idioma escolhido; sem tradução, o próprio texto. */
const char *Idioma_Texto(const char *s);
/* Tira os idiomas registrados (volta ao português só). */
void Idioma_Limpar(void);
/* LANGTEST: o português passa direto, a tradução é achada, o texto sem par volta igual, a tabela fora de ordem é
 * recusada e o número que não existe volta ao português. */
int Idioma_Teste(char *msg, int max);

#endif
