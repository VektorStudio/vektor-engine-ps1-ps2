/*
 * A rede da luta por botões (item 55, E8): cada PS2 manda só os botões do lutador dele, um pacote por quadro (60 por
 * segundo) com 8 quadros seguidos contra a perda (RP_BOTOES: d[0..1] = o quadro mais novo do pacote, d[2..3] = até que
 * quadro eu já tenho os botões de todos os outros (o "recebi até"), os 2 em 16 bits; d[4..19] = os botões do mais novo e
 * dos 7 de antes, 2 bytes cada), e todos rodam a mesma luta com os mesmos botões. Normalmente o pacote leva os 8 últimos;
 * se alguém ainda não recebeu um quadro mais velho que eles (o "recebi até" dele ficou para trás: os 8 pacotes que o
 * levavam se perderam), o pacote leva os 8 a partir do que falta, até chegar. O botão local entra
 * LR_ATRASO quadros depois de apertado (o atraso de entrada: dá tempo de ele chegar no outro lado). O botão remoto que
 * ainda não chegou é previsto (o último que chegou); quando ele chega diferente do previsto, o script volta ao retrato do
 * quadro errado e refaz a luta até o quadro de agora (o rollback, até LR_VOLTA_MAX quadros). Sem botão de alguém por
 * mais de LR_VOLTA_MAX quadros, a luta espera (não dá para voltar tanto). A cada LR_SOMA_A_CADA quadros, a soma do
 * estado vai para os outros (um RP_EVENTO com o tipo LR_EVENTO_SOMA) e a de cada um é conferida: diferente = a luta
 * dessincronizou.
 *
 * O módulo não mexe na luta: o script do jogo guarda os retratos (o C.salvar do combate) e refaz os quadros; aqui ficam
 * os botões de cada quadro, a previsão, o quadro para onde voltar e as somas. O transporte é de quem chama: o online
 * (online.c, pelo servidor) ou a rede de mentira do teste (REDELUTA).
 */
#ifndef PS2_LUTA_REDE_H
#define PS2_LUTA_REDE_H

#include <tamtypes.h>
#include "lutador.h"
#include "rede_pacote.h"

#define LR_ATRASO 2
#define LR_VOLTA_MAX 8
#define LR_REPETE 8 /* os quadros em cada pacote */
#define LR_HIST 64  /* os quadros guardados de cada lutador (bem mais que a volta) */
#define LR_SOMA_A_CADA 30
#define LR_SOMAS 16
#define LR_EVENTO_SOMA 0xFE /* o tipo do RP_EVENTO com a soma (d[0]); o jogo não usa (os eventos do script vão de 0 a 253) */

typedef struct {
    int n, meu, atraso;
    int ligado;
    u16 conf[LUT_MAX][LR_HIST];  /* os botões que chegaram (ou os meus), por quadro */
    int conf_ate[LUT_MAX];       /* até que quadro cada lutador tem todos os botões (contínuo) */
    unsigned char tem[LUT_MAX][LR_HIST]; /* 1 = o quadro do anel tem o botão de verdade */
    u16 usado[LUT_MAX][LR_HIST]; /* o que a luta usou em cada quadro (o de verdade ou o previsto) */
    int rodado;                  /* os quadros que a luta já rodou (o próximo a rodar) */
    int volta;                   /* o 1º quadro já rodado com uma previsão errada (-1 = nenhum) */
    /* as somas: as minhas e as de cada lutador (o quadro e a soma) */
    int soma_q[LR_SOMAS];
    u32 soma_v[LR_SOMAS];
    int conferidas, diferentes, primeira_diferenca;
    /* os números: as previsões, as que erraram, as voltas, a maior volta, os quadros que esperaram, os pacotes */
    int previstos, errados, voltas, maior_volta, esperas, recebidos, velhos;
    int ack_de[LUT_MAX]; /* o "recebi até" que veio de cada um (o menor dos outros que ele tem) */
} LutaRede;

/* As 2 instâncias: k = 0 a do jogo (o online), 1 a do outro lado no teste. Começa a luta de n lutadores; meu = o índice do
 * lutador deste PS2. */
LutaRede *LR_Iniciar(int k, int n, int meu, int atraso);
LutaRede *LR_Pegar(int k);
/* O meu botão apertado no quadro local q: vale para o quadro q + atraso. Monta o RP_BOTOES em p (de = o meu índice).
 * Chamado de novo com um q já dado (a luta esperando), o botão não muda e o pacote sai de novo (o reenvio). */
void LR_Local(LutaRede *lr, int q, u16 botoes, RedePacote *p);
/* Um RP_BOTOES que chegou do lutador i (o índice na luta). */
void LR_Receber(LutaRede *lr, int i, const RedePacote *p);
/* 1 = a luta pode rodar o próximo quadro (ninguém está mais de LR_VOLTA_MAX quadros sem botão). */
int LR_PodeRodar(const LutaRede *lr);
/* Os botões de todos para o quadro f (o de verdade ou o previsto; o que foi usado fica guardado). Rodar o quadro f
 * (o próximo, ou um refeito na volta) usa estes. */
void LR_Entradas(LutaRede *lr, int f, u16 *saida);
/* 1 = o quadro f já tem os botões de verdade de todos (não volta mais: a soma dele vale). */
int LR_Final(const LutaRede *lr, int f);
/* O quadro rodado sobe (o script rodou o quadro f = rodado). */
void LR_Rodou(LutaRede *lr);
/* Para onde voltar: o 1º quadro com a previsão errada (o script restaura o retrato dele e refaz até o rodado), ou -1.
 * Zera o pedido. */
int LR_Volta(LutaRede *lr);
/* A minha soma do quadro f (a cada LR_SOMA_A_CADA): monta o RP_EVENTO em p; 1 = mandar. */
int LR_Soma(LutaRede *lr, int f, u32 soma, RedePacote *p);
/* Uma soma que chegou (o RP_EVENTO com LR_EVENTO_SOMA): confere com a minha do mesmo quadro. */
void LR_SomaRecebida(LutaRede *lr, const RedePacote *p);
/* O RP_EVENTO é uma soma da luta? */
int LR_EhSoma(const RedePacote *p);

/* A rede de mentira do teste (REDELUTA): as instâncias 0 e 1 ligadas com a perda e o atraso de um perfil (0 a rede de
 * casa: 10% perdidos, 4 a 10 quadros; 1 a ruim: 25%, 4 a 19; 2 a do pedido 52: 2%, 1 a 5 quadros e 3% fora de ordem) e
 * 1% dos pacotes estragados (o CRC recusa). Os pacotes vão em bytes (o mesmo Rede_Montar e Rede_Ler do online). */
void LR_TesteLigar(int perfil, u32 semente);
void LR_TesteMandar(int de, const RedePacote *p, int quadro);
/* O próximo pacote que chegou para a instância "para" até o quadro dado. 1 = tinha (em p). */
int LR_TesteChegou(int para, int quadro, RedePacote *p);
/* Os números da rede de mentira: mandados, perdidos, estragados (recusados) e entregues. */
void LR_TesteNumeros(int *mandados, int *perdidos, int *estragados, int *entregues);

#endif
