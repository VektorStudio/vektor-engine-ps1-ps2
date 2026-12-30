/*
 * A camada 2D do PS2 (item 43g da fila do documento mestre): o HUD e os menus desenhados na tela por cima do 3D, sem
 * gravar o Z (a mira continua lendo o Z do mundo). Até C2D_MAX itens, cada um num número (0 a C2D_MAX-1) que é também a
 * ordem: o 0 é desenhado primeiro e o maior fica por cima. Os textos (ps2.texto) e o diálogo vão por cima de todos.
 *   - retângulo: a cor e o alfa (128 = cheio; menos que isso, misturado com o que está atrás);
 *   - barra: o fundo escuro e a parte cheia pelo valor (0 a 1), como a barra de vida;
 *   - imagem: um quadro de um atlas dos sprites (assets/sprites, os mesmos do ps2.sprite), na escala dada, com o fundo
 *     transparente recortado pelo teste de alfa.
 * As coordenadas são pixels da tela (640x448, o 0,0 em cima à esquerda), como as do ps2.texto. A camada fica entre as
 * salas (o HUD não some na troca). No ps2gl ela não aparece.
 * No Lua: ps2.retangulo(n, x, y, l, a, r, g, b [, alfa]), ps2.barra(n, x, y, l, a, valor, r, g, b),
 * ps2.imagem2d(n, atlas, quadro, x, y [, escala]), ps2.camada2d_apagar(n), ps2.camada2d_limpar().
 */
#ifndef PS2_CAMADA2D_H
#define PS2_CAMADA2D_H

#define C2D_MAX 32

enum { C2D_NADA, C2D_RETANGULO, C2D_BARRA, C2D_IMAGEM };

typedef struct {
    int tipo;
    int x, y, l, a;       /* pixels */
    int r, g, b, alfa;    /* 0..255 a cor; o alfa de 0 a 128 */
    float valor;          /* a barra: de 0 a 1 */
    int atlas;            /* a imagem: o atlas (o número do g_SpritesIa) */
    int u, v, ul, ua;     /* o retângulo do quadro no atlas (texels) */
} C2dItem;

/* 1 = guardou; 0 = n fora de 0..C2D_MAX-1 ou o atlas/quadro não existe */
int C2d_Retangulo(int n, int x, int y, int l, int a, int r, int g, int b, int alfa);
int C2d_Barra(int n, int x, int y, int l, int a, float valor, int r, int g, int b);
int C2d_Imagem(int n, int atlas, int quadro, int x, int y, float escala);
/* a imagem com o retângulo do atlas dado à mão (o autoteste usa a textura dele) */
int C2d_ImagemRet(int n, int atlas, int u, int v, int ul, int ua, int x, int y, float escala);
void C2d_Apagar(int n);
void C2d_Limpar(void);
/* O item n (0 = nada nele). */
const C2dItem *C2d_Item(int n);
int C2d_Usados(void);

/* CAMADA2DTEST (a lógica, sem a tela): os limites (n, o alfa, o valor da barra), a ordem e a imagem do atlas. 1 = certo. */
int C2d_Teste(char *msg, int max);

#endif
