/*
 * Os lutadores (item 55, E3 + E7 e a base do E4 e do E2): de 2 a 4 corpos no mesmo console ou pela rede, todos movidos
 * pela mesma entrada, "os botões do lutador N neste quadro" (16 bits no formato do ESPEC do combate do Mesh Depth).
 *
 * - A entrada: cada lutador local lê o controle dele (a porta 1 e a 2, ou as 4 entradas do multitap pelo libmtap no build
 *   MULTITAP=sim); o remoto recebe da rede (E8); a fita grava e repete os 4 de cada quadro. O 1º lutador lê a porta 1, o
 *   mesmo controle do jogador de hoje.
 * - O corpo: um ator (atores.json: o esqueleto, os clipes com nome, os ossos com nome), numa entidade ENT_LUTADOR (sem a
 *   máquina de estados; o desenho, o skin pela VU1 e as hitboxes por osso são os dos atores). Sem ator, o 1º lutador usa o
 *   corpo do jogador (o personagem do projeto). O jogador da engine (mundo.jog: a câmera, a sombra, o som) fica sempre
 *   onde o 1º lutador está.
 * - O movimento é em ponto fixo (E7: o mesmo resultado no PCSX2 e no console, sem a FPU): milímetros, milímetros por
 *   quadro e quadros de 60 Hz, como o ESPEC. A física da engine (andar, pular, gravidade, o chão, as plataformas de mão
 *   única do 2.5D e os limites da arena) vale para o lutador com a física ligada; com ela desligada, o script (o combate)
 *   põe a posição, a velocidade e o lado a cada quadro e a engine só desenha.
 * - O clipe: o script toca um clipe num quadro exato (E4: ps2.lutador_clipe(n, clipe, quadro)), sem mistura; virar de
 *   lado troca o giro na hora, sem misturar o clipe. O hitstop congela o lutador (a física e o quadro do clipe) N quadros.
 * - A soma do estado (E7): FNV-1a de 32 bits sobre todos os inteiros dos lutadores ativos (a fita e o online conferem).
 */
#ifndef PS2_LUTADOR_H
#define PS2_LUTADOR_H

#include <tamtypes.h>

#define LUT_MAX 4
#define LUT_PLATAFORMAS 16

/* os bits dos botões (os do ESPEC do combate: 0 a 8; os outros botões do DualShock 2 vão nos bits de cima) */
#define LB_ESQ 0x0001
#define LB_DIR 0x0002
#define LB_CIMA 0x0004
#define LB_BAIXO 0x0008
#define LB_ATQ 0x0010    /* quadrado */
#define LB_PULO 0x0020   /* X */
#define LB_HAB 0x0040    /* triângulo */
#define LB_ESP 0x0080    /* bola */
#define LB_GUARDA 0x0100 /* R1 */
#define LB_START 0x0200
#define LB_SELECT 0x0400
#define LB_L1 0x0800
#define LB_L2 0x1000
#define LB_R2 0x2000

/* de onde vêm os botões */
enum { LUT_LOCAL, LUT_REMOTO, LUT_SCRIPT };

typedef struct {
    int x0, x1, y; /* mm: uma plataforma de mão única (passa por baixo; para em cima caindo; baixo + X desce) */
} LutPlataforma;

typedef struct {
    int ativo, origem, porta, slot;
    int ent;            /* a entidade do corpo (ENT_LUTADOR) ou -1 (o corpo do jogador, só o 1º) */
    u16 botoes, botoes_ant;
    u16 prox;           /* os botões que o script (ou a rede) deu para o próximo quadro: entram com os controles */
    int x, y, z;        /* mm (z = o plano do 2.5D) */
    int vx, vy;         /* mm por quadro */
    int ex;             /* o empurrão (E4): mm por quadro somados ao andar; no chão cai pelo atrito a cada quadro */
    int atrito;         /* mm/quadro² que o empurrão perde no chão */
    int lado;           /* +1 olha para +x, -1 para -x */
    int no_chao, plataforma; /* plataforma: a que está embaixo (-1 = o chão) */
    int desce;          /* quadros atravessando a plataforma depois do baixo + X */
    int hitstop;        /* quadros congelado */
    int fisica;         /* 1 = a engine anda, pula e cai; 0 = o script põe a posição */
    int vel, pulo, grav; /* a física da engine: mm/quadro, mm/quadro, mm/quadro² */
    int clipe;          /* o clipe que o script deu (-1 = pelo estado: parado, andar, pular) */
    int quadro;         /* o quadro do clipe, em quadros de 60 Hz */
    int clipe_dado;     /* 1 = o script deu o quadro neste quadro (ele não anda sozinho) */
} Lutador;

/* Liga n lutadores (0 desliga todos), da porta de cada um (o multitap se houver) e com a física da engine ligada. 1 = certo. */
int Lut_Ligar(int n);
int Lut_Quantos(void);
Lutador *Lut_Pegar(int i); /* i de 0 a LUT_MAX - 1; NULL se não está ativo */
/* O corpo do lutador: o ator pelo número do atores_ia.c (-1 = o corpo do jogador, só para o 1º). 1 = certo. */
int Lut_Corpo(int i, int ator);
/* O plano da luta 2.5D (E2): com ele ligado, todo lutador fica no z dado (mm) em todo quadro (nenhum sai do plano). */
void Lut_Plano(int ligado, int z);
/* A arena: os limites em x e o chão (mm). */
void Lut_Arena(int xmin, int xmax, int chao);
void Lut_ArenaInfo(int *xmin, int *xmax, int *chao);
/* As plataformas de mão única (E2). Devolve o número ou -1. */
int Lut_Plataforma(int x0, int x1, int y);
void Lut_PlataformasLimpar(void);
int Lut_Plataformas(const LutPlataforma **p);
/* O chão embaixo de x para quem caiu de y0 até y1 (o chão da arena ou o topo de uma plataforma que ficou entre os dois);
 * descendo = 1 ignora as plataformas. Devolve a altura do chão (mm) e a plataforma em *qual (-1 = o chão). */
int Lut_ChaoEm(int x, int y0, int y1, int descendo, int *qual);

/* A entrada do quadro: os botões de cada lutador local pelo controle dele; botoes_porta1 = o que o jogo já leu da porta 1
 * (os bits PAD_* do libpad). Depois disto o script lê, a fita grava ou troca, e a rede entrega os remotos. */
void Lut_Entrada(u32 botoes_porta1);
/* Os botões do lutador (para a fita, o online e o script) e a troca neste quadro (a fita repetindo). */
u16 Lut_Botoes(int i);
void Lut_PorBotoes(int i, u16 b);
/* Os botões do próximo quadro de um lutador do script ou remoto (entram no Lut_Entrada, antes da fita gravar). */
void Lut_Proximos(int i, int origem, u16 b);
/* Os bits PAD_* do libpad no formato do ESPEC (e de volta, para o 1º lutador mexer o jogador). */
u16 Lut_DePad(u32 pad);
u32 Lut_ParaPad(u16 b);

/* Um quadro, depois do script: a física dos lutadores com ela ligada, o hitstop, o quadro dos clipes e o corpo de cada um
 * (a entidade e, para o 1º, o jogador: px/py/pz em metros, a posição que o mundo usa para a câmera). */
void Lut_Passo(float *jogador_xyz);
/* O clipe (pelo nome, no ator do lutador; -1 = pelo estado) no quadro dado (60 Hz). 1 = certo. */
int Lut_Clipe(int i, int clipe, int quadro);
int Lut_ClipePorNome(int i, const char *nome);
/* A soma do estado de todos os lutadores (FNV-1a de 32 bits dos inteiros, na ordem da estrutura). */
u32 Lut_Soma(void);
/* E2: os lutadores na tela pela câmera do quadro desenhado (a world_view e a view_screen do mundo): os pés e a cabeça (1,9
 * m acima) de cada um. Conta os quadros e os quadros com algum fora da tela (ou atrás da câmera), e o mais longe do meio. */
void Lut_ContarTela(const float *world_view, const float *view_screen);
void Lut_Tela(int *quadros, int *fora, int *pior_x, int *pior_y);
void Lut_TelaZerar(void);
/* Quantas portas e entradas o controle tem: o multitap achado (0 = não), as entradas abertas. */
void Lut_Portas(int *multitap, int *abertas);

/* MULTITAP (o build MULTITAP=sim): abre as entradas B, C e D da porta 1 (no quadro 120) e confere, depois (no 300), o
 * multitap achado e as 4 entradas com um controle pronto. 1 = OK; 0 = falhou; -1 = o build não tem o multitap. */
/* (MULTITAP) abre a porta 1 do multitap no libmtap, uma vez (antes do 1º padPortOpen, como o exemplo do ps2sdk) */
void Lut_MultitapPorta(void);
void Lut_MultitapAbrir(void);
int Lut_TesteMultitap(char *msg, int max);
/* LUTADORTEST: a física em ponto fixo (andar, pular, a gravidade, o chão, a plataforma por baixo e por cima, o baixo + X,
 * os limites) com 4 lutadores e botões de um roteiro, o resultado conferido número a número e a mesma soma em 2 rodadas;
 * os bits do controle no formato do ESPEC e de volta. 1 = OK. */
int Lut_Teste(char *msg, int max);
/* O empurrão (E4): com a física da engine, soma no empurrão (ex, que o atrito come no chão); sem ela, na velocidade. dvy
 * para cima tira do chão. */
void Lut_Empurrar(int i, int dvx, int dvy);
/* LUTAPITEST (E4): com o 1º ator do jogo, 2 lutadores frente a frente; o golpe (o clipe de ataque, a hitbox na ponta do
 * osso que mais avança, ativa do quadro 6 ao 8) acerta exatamente no quadro 6; a posição da hitbox é a do osso naquele
 * quadro do clipe, bit a bit igual em 2 rodadas; o hitstop segura o quadro do clipe; virar troca o giro na hora sem
 * misturar; o empurrão anda e o atrito o para. 1 = OK; -1 = o jogo não tem atores (SKIP). */
int Lut_TesteApi(char *msg, int max);

#endif
