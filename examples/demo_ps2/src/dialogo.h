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

/* largura: a medida em pixels de uma linha (o Texto_Largura; no PC, o teste dá a dele). */
void Dialogo_Iniciar(int (*largura)(const char *));
/* Acrescenta uma fala (quem fala e o texto) na fila; velocidade em letras por quadro (0 = 1). Devolve o número da fala
 * (1, 2, ...) ou 0 se a fila está cheia. */
int Dialogo_Falar(const char *nome, const char *texto, int velocidade);
int Dialogo_Aberto(void);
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
/* O que mostrar agora: o nome, as linhas da página até a letra da máquina de escrever, se a página está completa e a
 * legenda. Devolve quantas linhas. */
int Dialogo_Linhas(const char **nome, char linhas[DIALOGO_LINHAS][DIALOGO_LINHA_MAX], int *completa, const char **legenda);
/* As páginas de um texto pela largura: devolve quantas (para o teste). */
int Dialogo_Paginas(const char *texto);
#ifndef DIALOGO_SO_LOGICA
#include <draw.h>
/* Acrescenta a caixa, o nome, as linhas e a legenda no pacote (nada se não tem); a tela de largura x altura. */
qword_t *Dialogo_Desenhar(qword_t *q, int largura, int altura);
/* DIALOGOTELA: a caixa com o nome desenhada sobre um cinza e lida da tela (escura dentro, o nome amarelo). 1 = certo. */
int Dialogo_TesteTela(const framebuffer_t *tela, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int), char *msg, int max);
#endif
/* DIALOGOTEST: a quebra pela largura (as palavras inteiras, as páginas), a máquina de escrever com as letras acentuadas
 * inteiras, o X que completa e o que passa, a fila de 2 falas e o fim avisado, e a legenda que some no tempo. 1 = certo. */
int Dialogo_Teste(char *msg, int max);

#endif
