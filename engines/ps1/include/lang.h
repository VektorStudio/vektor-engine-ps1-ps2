#ifndef LANG_H
#define LANG_H

#include <stdint.h>

/*
 * E3 (27/10): os idiomas. O jogo é escrito em português; a tabela em inglês (src/lang_data.c, gerada pelo build a partir
 * do traducao_en.json do projeto e dos textos da própria engine) diz, pelo hash de cada texto em português, o texto
 * em inglês. Lang_Text troca na hora de mostrar (o Text_Ascii e o Text_DrawStyle já passam por aqui): sem a tradução de
 * um texto, ele sai em português. O hash é o FNV-1a de 32 bits dos bytes UTF-8 (o mesmo do Studio, Idiomas.Hash).
 */

typedef struct {
    uint32_t hash;     /* FNV-1a do texto em português */
    const char *text;  /* o texto em inglês */
} LangEntry;

extern const LangEntry g_LangEn[];   /* em ordem de hash (a busca é binária) */
extern const uint32_t g_LangEnCount; /* 0 = o jogo não tem tradução (o item IDIOMA some das Opções) */

#define LANG_PT 0u
#define LANG_EN 1u

extern uint8_t g_Lang; /* o idioma escolhido (LANG_PT ou LANG_EN) */

uint32_t Lang_Hash(const char *s);
const char *Lang_Text(const char *pt);

#endif
