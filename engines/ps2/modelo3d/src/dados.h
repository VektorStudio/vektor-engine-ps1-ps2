/*
 * Os arquivos de dados do jogo (item 55, E4: o ps2.dados do Lua; ex.: o QUADROS.MDQ do combate do Mesh Depth). Ficam na
 * pasta dados/ do projeto: no build normal vão dentro do ELF (src/dados_ia.c, gerado pelo Studio); no build do disco, no
 * disco (DADOS/<NOME>) ou na pasta do ELF pela aba Apps do OPL, lidos na primeira vez que o jogo pede.
 */
#ifndef PS2_DADOS_H
#define PS2_DADOS_H

typedef struct {
    const char *nome; /* em maiúsculas, como no disco: "QUADROS.MDQ" */
    int tam;
    const unsigned char *bytes;
} DadosIa;

extern const DadosIa g_DadosIa[];
extern const int g_DadosIaCount;

/* Os bytes do arquivo (o nome sem a pasta, maiúsculas ou minúsculas) e o tamanho; NULL = não existe. Os bytes ficam na
 * memória até o fim do jogo. */
const unsigned char *Dados_Ler(const char *nome, int *tam);
/* DADOSTEST: um arquivo embutido achado pelo nome (em minúsculas também), o que não existe recusado. 1 = OK; -1 = o
 * projeto não tem dados. */
int Dados_Teste(char *msg, int max);

#endif
