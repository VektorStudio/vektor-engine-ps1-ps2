/*
 * O núcleo 2D (item 51d/51e): a regra dos jogos 2D, igual no PS1 e no PS2. Só inteiros (o PS1 não tem FPU), sem
 * biblioteca C (compila no -ffreestanding dos dois consoles), sem malloc. Cada console copia estes arquivos para o seu
 * src/ (o PS1 em projects/MeuJogoPS1_2D, o PS2 em engines/ps2/modelo2d) e faz só a parte dele (nucleo2d_console.h):
 * desenhar um bloco, um sprite, um retângulo e um texto, tocar um som e gravar/ler o save. A cópia é conferida por teste
 * (as três iguais à de engines/nucleo2d).
 *
 * Os 4 gêneros (a escolha do usuário em 16/10/2026):
 *   - N2_PLATAFORMA: gravidade, pulo, inimigos que andam e viram na beira, pisar no inimigo, itens e a saída;
 *   - N2_CIMA: visão de cima (RPG/aventura), anda nas 4 direções, o ataque na frente, inimigos que perseguem;
 *   - N2_NAVINHA: a tela rola sozinha, o tiro, as ondas de inimigos, muitos objetos na tela (N2_OBJ_MAX);
 *   - N2_LUTA: dois lutadores com sprites grandes, as caixas de golpe e de corpo POR QUADRO da animação, a vida, o round.
 * As peças comuns: o mapa de blocos em camadas com paralaxe, os sprites animados, a câmera, a colisão com o mapa e entre
 * os sprites, o HUD e o texto, o som, o menu (título, fases, pausa) e o save.
 *
 * Unidades: as posições em 1/16 de pixel (N2_FX); a tela lógica é a do console (PS1 320x240; PS2 320x224, desenhada em
 * dobro no 640x448). A âncora do sprite é o pé (embaixo, no meio): o x/y do objeto é o ponto da âncora.
 */
#ifndef NUCLEO2D_H
#define NUCLEO2D_H

#define N2_FX 4
#define N2_UM (1 << N2_FX)
#define N2_OBJ_MAX 160
#define N2_CAMADAS_MAX 4
#define N2_SAVE_BYTES 16
#define N2_SPR_MAX 32

/* os nomes padrão das animações (o sprite.json de cada sprite diz quais quadros são cada uma) */
enum { N2A_PARADO = 0, N2A_ANDAR, N2A_PULAR, N2A_ATAQUE, N2A_CHUTE, N2A_DANO, N2A_N };

enum { N2_PLATAFORMA = 0, N2_CIMA = 1, N2_NAVINHA = 2, N2_LUTA = 3 };

/* os botões (o console traduz o controle dele para estes) */
enum {
    N2B_ESQ = 1, N2B_DIR = 2, N2B_CIMA = 4, N2B_BAIXO = 8,
    N2B_A = 16,      /* pular / tiro / soco / atacar */
    N2B_B = 32,      /* chute (luta) */
    N2B_START = 64,  /* pausa / confirmar no menu */
    N2B_SELECT = 128
};

/* os sons que o núcleo pede (o console escolhe o som de cada um) */
enum { N2S_PULO = 0, N2S_TIRO, N2S_GOLPE, N2S_ITEM, N2S_DANO, N2S_MENU, N2S_VITORIA, N2S_N };

/* os tipos de objeto do mapa */
enum { N2O_NADA = 0, N2O_JOGADOR, N2O_INIMIGO, N2O_ITEM, N2O_SAIDA, N2O_RIVAL, N2O_TIRO, N2O_TIRO_INIMIGO, N2O_EFEITO };

/* um retângulo (pixels) */
typedef struct { short x, y, w, h; } N2Ret;

/* uma caixa de um quadro, relativa à âncora (x para a direita, y para baixo; o pé é y = 0): corpo (onde apanha) ou golpe */
enum { N2C_CORPO = 0, N2C_GOLPE = 1 };
typedef struct { short tipo, x, y, w, h; } N2Caixa;

/* uma animação: os quadros ini..ini+n-1 do sprite, a fps e se repete */
typedef struct { const char *nome; unsigned char ini, n, fps, laco; } N2Anim;

typedef struct {
    const char *nome;
    int atlas;                     /* o número do atlas no console */
    int quadros;
    const N2Ret *ret;              /* o retângulo de cada quadro no atlas */
    const short *ancora;           /* ax, ay de cada quadro (a âncora dentro do quadro) */
    const unsigned short *caixa_ini; /* quadros + 1 entradas: as caixas do quadro q vão de caixa_ini[q] a caixa_ini[q+1]-1 */
    const N2Caixa *caixas;
    int nanims;
    const N2Anim *anims;
} N2Sprite;

/* uma camada de blocos: os números dos blocos (0 = vazio) largura x altura, a paralaxe em % (100 = anda com a câmera) */
typedef struct {
    int paralaxe;
    int colide;
    const unsigned char *dados;
} N2Camada;

/* um objeto posto no mapa: x, y em pixels (o pé) */
typedef struct { unsigned char tipo, sprite, comport, extra; short x, y; } N2ObjDef;

typedef struct {
    const char *nome;
    int genero;
    int bloco;                     /* o lado do bloco em pixels (8, 16 ou 32) */
    int largura, altura;           /* em blocos */
    int tileset;                   /* o atlas dos blocos; o bloco n fica na coluna (n-1) % colunas, linha (n-1) / colunas */
    int tileset_colunas;
    int ncamadas;
    const N2Camada *camadas;
    int rolagem;                   /* navinha: 1/16 px por quadro que a câmera anda para a direita */
    int nobjs;
    const N2ObjDef *objs;
    unsigned char fundo_r, fundo_g, fundo_b;
    int musica;                    /* -1 = sem */
} N2Fase;

typedef struct {
    const char *titulo;
    int nfases;
    const N2Fase *fases;
    int nsprites;
    const N2Sprite *sprites;
} N2Jogo;

/* o objeto vivo */
typedef struct {
    unsigned char tipo, sprite, comport, espelho;
    unsigned char chao, parede, anim, quadro;
    unsigned char dir, ataque, morto, livre; /* dir: 0 direita, 1 esquerda, 2 cima, 3 baixo; ataque: quadros de ataque que faltam */
    int x, y, vx, vy;             /* 1/16 px */
    short vida, timer, invul, tq; /* tq: os quadros de jogo dentro do quadro da animação */
    short golpe, acertou;         /* luta: o número do golpe em curso e se ele já acertou */
    short caixa_w, caixa_h;       /* a caixa de colisão com o mapa (pixels; a âncora no pé) */
} N2Obj;

enum { N2E_TITULO = 0, N2E_JOGO, N2E_PAUSA, N2E_FIM, N2E_VITORIA };

typedef struct {
    const N2Jogo *jogo;
    const N2Fase *fase;
    int nfase;
    N2Obj obj[N2_OBJ_MAX];
    int nobj;                      /* o maior índice usado + 1 */
    int cam_x, cam_y;              /* 1/16 px: o canto de cima à esquerda da tela no mapa */
    int tela_w, tela_h;
    int estado, menu_sel, quadro;
    int pontos, vidas;
    int fase_liberada;             /* o save: até que fase o jogador chegou */
    int vivos_max;                 /* o pico de objetos vivos (navinha) */
    int def_spawn;                 /* navinha: o próximo objeto do mapa a aparecer */
    unsigned int semente;
    int vitorias[2];               /* luta: rounds de cada lado */
    unsigned int botoes, antes;
    signed char am[N2_SPR_MAX][N2A_N]; /* a animação de cada nome padrão em cada sprite (-1 = não tem) */
    int tiro_espera, round_espera;
    int recorde, feitas;          /* o save: o recorde de pontos e as fases terminadas (1 bit cada) */
    unsigned int antes_ia;        /* luta: os botões do rival no quadro anterior */
    int sem_save, sem_ia;         /* os autotestes: não gravar no cartão; o rival parado */
} N2Mundo;

/* o que o console faz (nucleo2d_console.h, implementado no backend de cada console) */
#include "nucleo2d_console.h"

/* começa: o jogo, o tamanho da tela lógica; mostra o título */
void N2_Iniciar(N2Mundo *m, const N2Jogo *jogo, int tela_w, int tela_h);
/* carrega a fase n (0..) e começa a jogar */
void N2_Fase(N2Mundo *m, int n);
/* um quadro de jogo com os botões apertados agora */
void N2_Quadro(N2Mundo *m, unsigned int botoes);
/* desenha tudo pelas funções do console */
void N2_Desenhar(const N2Mundo *m);

/* peças usadas pelo núcleo e pelos testes */
int N2_Solido(const N2Fase *f, int tx, int ty);
int N2_BlocoEm(const N2Fase *f, int camada, int tx, int ty);
int N2_Anim(const N2Sprite *s, const char *nome);
void N2_Animar(N2Obj *o, const N2Sprite *s, int anim);
int N2_CaixasSeTocam(const N2Mundo *m, const N2Obj *a, int tipo_a, const N2Obj *b, int tipo_b);
int N2_Novo(N2Mundo *m, int tipo, int sprite, int x, int y);
int N2_Vivos(const N2Mundo *m);
/* a posição na tela de uma camada com paralaxe (pixels) */
int N2_CamCamada(int cam, int paralaxe);
void N2_SaveMontar(const N2Mundo *m, unsigned char *d);
int N2_SaveLer(N2Mundo *m, const unsigned char *d);

/* os autotestes do núcleo (nucleo2d_teste.c): cada linha pelo log do console; devolve o número de falhas */
typedef void (*N2Log)(const char *linha);
int N2_AutoTeste(N2Log log);
/* joga a fase n do jogo com um robô por q quadros (o que ele aperta depende do gênero); devolve 1 se a fase andou */
int N2_RoboFase(N2Mundo *m, const N2Jogo *jogo, int n, int q, char *resumo, int tam);

/* texto sem a biblioteca C */
int N2_Fmt(char *dst, int tam, const char *fmt, const int *args, int nargs);

#endif
