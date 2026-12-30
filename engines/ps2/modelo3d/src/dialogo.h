/*
 * Os diálogos e as legendas (item 27c da fila do documento mestre, o grupo C do blueprint).
 *   - Diálogo: a caixa escura embaixo da tela com o nome de quem fala (amarelo) e até 3 linhas; o texto aparece letra a
 *     letra (a máquina de escrever, letras UTF-8 inteiras, a velocidade em letras por quadro); o X completa a página e, já
 *     completa, passa para a próxima; na última, fecha e avisa o script (dialogo_fim(n)). Um texto longo é quebrado pela
 *     largura de verdade das letras (Texto_Largura) e dividido em páginas. Várias falas seguidas ficam na fila. Enquanto
 *     o diálogo está aberto, o jogo não recebe os botões (só o X do diálogo).
 *   - Legenda: uma linha no meio, acima da caixa, por um tempo (para as falas dubladas e os sons).
 * Este módulo tem a lógica (as páginas e o que aparece) e o desenho (a caixa e os textos num pacote A+D).
 */
#ifndef PS2_DIALOGO_H
#define PS2_DIALOGO_H

#include <tamtypes.h>

#define DIALOGO_FILA 16       /* falas esperando */
#define DIALOGO_TEXTO 512     /* bytes por fala */
#define DIALOGO_LINHAS 3      /* por página */
#define DIALOGO_LARGURA 560   /* pixels de texto por linha */
#define DIALOGO_LINHA_MAX 128 /* bytes por linha */
#define DIALOGO_BLOCO_LINHAS 3 /* PM6: linhas de um bloco (a legenda, o objetivo e as linhas do HUD com largura) */
#define DIALOGO_ENTRELINHA 22  /* pixels de uma linha à outra no bloco */
/* F42: as tags do texto viram bytes de controle (não são letras nem têm largura): \c[cor] os bytes 1 a 8 (o Texto_Desenhar
 * troca a cor), \s[1..4] a velocidade (11 a 14), \p[quadros] a pausa (16 a 31, de 6 em 6 quadros); \b[X] vira "[X]" */
enum { DIALOGO_COR_PADRAO = 1, DIALOGO_COR_LARANJA = 8, DIALOGO_VEL_1 = 11, DIALOGO_VEL_4 = 14, DIALOGO_PAUSA_1 = 16, DIALOGO_PAUSA_16 = 31 };

/* largura: a medida em pixels de uma linha (o Texto_Largura; no PC, o teste dá a dele). */
void Dialogo_Iniciar(int (*largura)(const char *));
/* Acrescenta uma fala (quem fala e o texto) na fila; velocidade em letras por quadro (0 = 1). Devolve o número da fala
 * (1, 2, ...) ou 0 se a fila está cheia. */
int Dialogo_Falar(const char *nome, const char *texto, int velocidade);
int Dialogo_Aberto(void);
/* EF59 (04/12): o retrato de quem fala, um quadro de um atlas de sprites (o Spr_Atlas), em cima da caixa, à esquerda;
 * vale para as falas seguintes até mudar. atlas < 0 tira. Dialogo_RetratoAtual: 1 com a caixa aberta e um retrato. */
#define DIALOGO_CAIXA_X0 30
#define DIALOGO_CAIXA_ALTURA 100
void Dialogo_Retrato(int atlas, int quadro);
int Dialogo_RetratoAtual(int *atlas, int *quadro);
/* 09/11 (a opção do menu): o ritmo das letras: 0 lento (metade), 1 normal, 2 rápido (o dobro). */
void Dialogo_Ritmo(int ritmo);
/* Um quadro; x_novo = o X apertado agora. Devolve o número da fala que acabou de fechar (o script é avisado) ou 0. */
int Dialogo_Quadro(int x_novo);
/*
 * A regra da conversa (o padrão da engine, pedido de 2026-10-16): enquanto o diálogo está aberto (ou no quadro em que
 * fechou), nenhum botão chega ao jogo, ao script e às entidades: o jogador fica parado, sem andar nem pular, mesmo com os
 * botões apertados. Depois de fechar, os botões de movimento (os bits de "movimento") continuam travados até o jogador
 * soltar todos eles: quem segurava o direcional ou o X na conversa não sai andando nem pula sozinho.
 * Devolve os botões que o jogo pode ver neste quadro.
 */
u32 Dialogo_Entrada(u32 botoes, int conversando, u32 movimento);
/* A legenda: o texto por quadros (60 = 1 s). Texto vazio apaga. */
void Dialogo_Legenda(const char *texto, int quadros);
/* Item 10/15 (Acessibilidade & 16:9 sem esticar UI):
 * - Dialogo_LegendaLigada: 0 desliga legendas (dialogos continuam abertos).
 * - Dialogo_LegendaFundo: 0 = so sombra, 1 = faixa escura translucida, 2 = alto contraste opaco.
 * - Dialogo_Aspecto16x9: 1 = compensa largura horizontal da UI/legendas para area segura 16:9 sem esticar. */
void Dialogo_LegendaLigada(int ligada);
void Dialogo_LegendaFundo(int modo);
void Dialogo_Aspecto16x9(int ativa);
void Dialogo_EstadoAcessibilidade(int *ligada, int *fundo, int *aspecto_16_9);
int Dialogo_TesteAcessibilidade(char *msg, int max);
/* O que mostrar agora: o nome, as linhas da página até a letra da máquina de escrever, se a página está completa e a
 * legenda. Devolve quantas linhas. */
int Dialogo_Linhas(const char **nome, char linhas[DIALOGO_LINHAS][DIALOGO_LINHA_MAX], int *completa, const char **legenda);
/* As páginas de um texto pela largura: devolve quantas (para o teste). */
int Dialogo_Paginas(const char *texto);
/* EF59: a fala com escolhas: depois da última página completa aparecem as opções (até DIALOGO_OPCOES); cima e baixo
 * mudam a escolhida (dá a volta) e o X fecha com ela. Devolve o número da fala, como o Dialogo_Falar. */
#define DIALOGO_OPCOES 4
#define DIALOGO_OPCAO_MAX 48
int Dialogo_FalarEscolhas(const char *nome, const char *texto, int velocidade, const char *const *opcoes, int n);
/* O direcional apertado agora: -1 cima, 1 baixo (0 nada). Só vale com as opções na tela. */
void Dialogo_Direcao(int d);
/* A escolha (1 a n) da fala que fechou por último; 0 se ela não tinha escolhas. */
int Dialogo_Escolhida(void);
/* As opções na tela agora e a escolhida (0 a n - 1). Devolve quantas (0 = nenhuma na tela). */
int Dialogo_Opcoes(const char *op[DIALOGO_OPCOES], int *sel);
/* DIALOGOESCOLHA: as opções só com a última página completa, cima e baixo com a volta, o X fecha com a escolhida e a fala
 * seguinte sem escolhas dá 0. 1 = certo. */
int Dialogo_TesteEscolhas(char *msg, int max);
/* DIALOGOTAGS (F42): a cor, a pausa da tag e da pontuação, a velocidade, o botão e a tag desconhecida (literal) */
int Dialogo_TesteTags(char *msg, int max);
/* PM6: quebra o texto em linhas de até `largura` pixels (palavras inteiras; o \n força a linha). Devolve quantas. */
int Dialogo_Quebrar(const char *texto, int largura, char linhas[][DIALOGO_LINHA_MAX], int max);
#ifndef DIALOGO_SO_LOGICA
#include <draw.h>
/* PM6: o texto quebrado em até DIALOGO_BLOCO_LINHAS linhas de `largura` pixels a partir de (x, y), cada linha centralizada
 * na faixa (centro = 1) ou à esquerda, com a sombra preta; a legenda e as linhas do HUD com largura passam por aqui. */
qword_t *Dialogo_Bloco(qword_t *q, int x, int y, int largura, int centro, const char *texto, int r, int g, int b);
/* Acrescenta a caixa, o nome, as linhas e a legenda no pacote (nada se não tem); a tela de largura x altura. */
qword_t *Dialogo_Desenhar(qword_t *q, int largura, int altura);
/* DIALOGOTELA: a caixa com o nome desenhada sobre um cinza e lida da tela (escura dentro, o nome amarelo). 1 = certo. */
int Dialogo_TesteTela(const framebuffer_t *tela, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int), char *msg, int max);
#endif
/* DIALOGOTEST: a quebra pela largura (as palavras inteiras, as páginas), a máquina de escrever com as letras acentuadas
 * inteiras, o X que completa e o que passa, a fila de 2 falas e o fim avisado, e a legenda que some no tempo. 1 = certo. */
int Dialogo_Teste(char *msg, int max);

#endif
