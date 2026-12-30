/*
 * O menu de depuração do PS2 (M13 do porte do PS1, 09/11): o mesmo do disco de teste do PS1, só nos builds de teste
 * (os que mostram o FPS, PS2_FPS; a ISO final sai com FPS=nao e sem o menu).
 *
 * L1 + L2 + R1 + R2 + Select abre e fecha. Com ele aberto, o jogo espera (como na pausa). Os itens:
 *  - SALA: vai para uma sala conhecida (as que o jogador já viu, os destinos das portas delas e as que o Lua registrou
 *    com ps2.depurar_sala); esquerda e direita escolhem;
 *  - INVENCIVEL: o ataque das entidades e o dano pendente (veneno, zonas) não chegam ao script;
 *  - TODOS OS ITENS: quem sabe quais itens o jogo tem é o Lua: a engine chama depurar("itens");
 *  - PULAR A CENA: a cena cinematográfica que toca acaba agora;
 *  - GRAVAR RELATO: um evento DIARIO_RELATO no diário (a sala e a posição em cm) e o diário gravado no cartão;
 *  - CAPTURAR O QUADRO: a cadeia de DMA do próximo quadro em host:quadro.bin e a tela em host:quadro.ppm (captura.h);
 *  - FECHAR.
 * Toda ação também chama a função global depurar(acao) do Lua, se o jogo tiver uma ("sala", "invencivel", "itens",
 * "cena", "relato", "captura").
 *
 * Este módulo tem a lógica (os botões entram, o estado sai, as ações vão pelas funções dadas em Dep_Iniciar); o desenho
 * é o Dep_Desenhar, chamado pelo doutor por cima do quadro.
 */
#ifndef PS2_DEPURAR_MENU_H
#define PS2_DEPURAR_MENU_H

#include <tamtypes.h>

#define DEP_SALAS 32      /* salas conhecidas */
#define DEP_NOME 32       /* letras do nome de uma sala, com o \0 */
#define DEP_ESPERA 8      /* quadros entre dois movimentos do cursor (o botão seguro não dispara a lista) */

enum { DEP_SALA, DEP_INVENCIVEL, DEP_ITENS, DEP_CENA, DEP_RELATO, DEP_CAPTURA, DEP_FECHAR, DEP_ITENS_N };

typedef struct {
    int (*ir)(const char *sala, const float *chegada); /* 1 = a troca começou */
    int (*itens)(void);    /* chama o depurar("itens") do Lua; 1 = o jogo tem a função */
    int (*pular)(void);    /* 1 = havia uma cena tocando */
    int (*relato)(void);   /* 0 = gravou no cartão */
    void (*capturar)(void);
    void (*avisar_lua)(const char *acao); /* o depurar(acao) do Lua */
} DepAcoes;

void Dep_Iniciar(const DepAcoes *acoes);
/* Um quadro com os botões segurados agora (libpad). Devolve 1 enquanto o menu está aberto (o jogo espera). */
int Dep_Quadro(u32 botoes);
int Dep_Aberto(void);
int Dep_Invencivel(void);
void Dep_Fechar(void);
/* Uma sala conhecida e onde chegar nela (x, y, z, yaw); a mesma de novo só atualiza a chegada se ela não tinha uma. */
void Dep_Conhecer(const char *nome, float x, float y, float z, float yaw);
int Dep_Salas(void);
/* Onde o jogador está (a sala e a posição), a cada quadro: o menu mostra e o relato grava. */
void Dep_Onde(const char *sala, float x, float y, float z);
/* As linhas do menu, para o desenho e para o teste (linha 0 = o título; devolve quantas). */
#define DEP_LINHAS 12
#define DEP_LETRAS 48
int Dep_Linhas(char linhas[][DEP_LETRAS], int max);
int Dep_Selecionado(void);
const char *Dep_Mensagem(void);

/* os qwords do desenho do menu no pacote do quadro (a caixa e as linhas de texto: TEXTO_QWORDS de cada uma) */
#define DEP_QWORDS (24 + DEP_LINHAS * (DEP_LETRAS * 4 + 16))
#ifndef DEP_SEM_DESENHO
#include <draw.h>
/* O menu por cima do quadro (a caixa escura e as linhas); fechado, não desenha nada. */
qword_t *Dep_Desenhar(qword_t *q, const framebuffer_t *frame);
#endif

/* DEPURARTEST: o combo abre e fecha, o cursor anda, a sala que não existe é recusada, a conhecida vai, o invencível liga e
 * desliga, o relato e a captura chamam as funções e o Lua ouve cada ação. 1 = certo. */
int Dep_Teste(char *msg, int max);

#endif
