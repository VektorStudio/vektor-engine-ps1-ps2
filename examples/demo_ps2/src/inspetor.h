/*
 * O inspetor de VRAM na tela (item 16 da fila do documento mestre, 4.3): as 512 páginas de 8 KB da memória do GS
 * (4 MB) numa grade de 32 x 16 quadradinhos, cada um com a cor do que ocupa a página: as telas, o zbuffer, as
 * texturas, as paletas, a fonte, o bloom, o resto (imagens, vídeo) e o livre. As áreas vêm do que a engine reservou
 * (Inspetor_Marcar; o Doutor_Vram marca o que confere). Ligado pelo Lua (ps2.inspetor_vram) ou por SELECT + R3.
 * Não no ps2gl (lá a VRAM é da biblioteca).
 */
#ifndef PS2_INSPETOR_H
#define PS2_INSPETOR_H

#include <tamtypes.h>
#include <draw.h>

#define INSPETOR_PAGINAS 512   /* 4 MB / 8 KB */
#define INSPETOR_PAGINA 2048   /* palavras de 32 bits numa página */
#define INSPETOR_COLUNAS 32
#define INSPETOR_AREAS 160
/* os qwords do desenho (o fundo, 512 quadradinhos de 3 qwords, o TEST de volta e a GIFTAG) */
#define INSPETOR_QWORDS (INSPETOR_PAGINAS * 3 + 16)

/* as categorias (e a cor de cada uma no desenho) */
enum { INSP_LIVRE, INSP_TELA, INSP_Z, INSP_TEXTURA, INSP_PALETA, INSP_FONTE, INSP_BLOOM, INSP_OUTRO, INSP_ANEL, INSP_CATEGORIAS };
extern const u8 INSPETOR_CORES[INSP_CATEGORIAS][3];

/* Marca uma área reservada (em palavras de 32 bits, como o graph_vram_allocate devolve); a categoria sai do nome. */
void Inspetor_Marcar(const char *qual, int endereco, int palavras);
/* A categoria de cada página (o que vem por último ganha) e quantas páginas estão ocupadas. */
int Inspetor_Paginas(u8 *categorias);
/* O fim (em palavras) da área reservada mais alta: o que vem depois está livre (a reserva do GS é em sequência). */
int Inspetor_Fim(void);
/* Liga ou desliga o desenho; e o estado. */
void Inspetor_Ligar(int ligar);
int Inspetor_Ligado(void);
/* O texto da legenda (as cores e o total usado). */
void Inspetor_Legenda(char *texto, int max);
/* Acrescenta a grade no pacote (A+D, por cima de tudo e antes do texto), se ligado; x, y = o canto na tela. */
qword_t *Inspetor_Desenhar(qword_t *q, const framebuffer_t *tela, const zbuffer_t *z, int x, int y);
/* O canto da grade que o jogo usa (no alto, à direita) */
#define INSPETOR_X(w) ((w) - 16 - INSPETOR_COLUNAS * 11)
#define INSPETOR_Y 40
/* INSPETORVRAM: a página da 1ª tela, a do zbuffer e uma livre têm as categorias certas, e a grade desenhada e lida da tela
 * mostra as cores delas no lugar certo. tela1/z = os endereços (em palavras). 1 = certo. */
int Inspetor_Teste(const framebuffer_t *tela, const zbuffer_t *z, int tela1, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int),
                   char *msg, int max);

#endif
