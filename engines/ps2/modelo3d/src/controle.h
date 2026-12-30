/*
 * O DualShock 2 completo (item 11 da fila do documento mestre, 8.7b): a pressão de 12 botões (0..255) e os 2 motores de
 * vibração. A configuração anda um passo por quadro (o controle leva quadros para trocar de modo): DualShock travado
 * (padSetMainMode), pressão ligada (padEnterPressMode, se o controle tiver) e os motores alinhados (padSetActAlign: o
 * pequeno no byte 0, o grande no 1). Usa o mesmo libpad e o mesmo rom0:PADMAN de antes (o que já roda no console pelo
 * OPL): se o módulo ou o controle não tiver a pressão ou os motores, o jogo segue sem eles (Controle_Info diz).
 * A vibração é uma mistura com tempo: Controle_Vibrar liga o motor pequeno (liga/desliga) e o grande (força 0..255) por
 * um número de quadros; vários pedidos ao mesmo tempo ficam com o maior de cada motor. O padSetActDirect (um pedido ao
 * IOP) só vai quando o valor muda.
 * No Lua: ps2.vibrar(segundos_pequeno, forca_grande, segundos_grande), ps2.pressao("x") -> 0..255 e
 * ps2.analogico() -> lx, ly, rx, ry (-1..1).
 */
#ifndef PS2_CONTROLE_H
#define PS2_CONTROLE_H

#include <tamtypes.h>

/* a ordem das pressões: direita, esquerda, cima, baixo, triângulo, bola, X, quadrado, L1, R1, L2, R2 */
enum { CTRL_P_DIREITA, CTRL_P_ESQUERDA, CTRL_P_CIMA, CTRL_P_BAIXO, CTRL_P_TRIANGULO, CTRL_P_BOLA, CTRL_P_X, CTRL_P_QUADRADO,
       CTRL_P_L1, CTRL_P_R1, CTRL_P_L2, CTRL_P_R2, CTRL_PRESSOES };

typedef struct {
    u32 botoes;                   /* 1 = apertado (os bits PAD_* do libpad) */
    unsigned char pressao[CTRL_PRESSOES];
    float lx, ly, rx, ry;         /* os direcionais analógicos, de -1 a 1 (0 no modo digital) */
} ControleEstado;

/* Um quadro: avança a configuração (quando o controle estiver pronto), lê o estado e manda a vibração. 0 = sem controle. */
int Controle_Passo(ControleEstado *e);
/* O que a configuração conseguiu: 0 = ainda configurando; 1 = pronta. modo: 0 digital, 1 DualShock; pressao e motores:
 * 1 = ligados. */
int Controle_Info(int *modo, int *pressao, int *motores);
/* Recomeça a configuração do controle (um controle novo plugado na porta chega sem o DualShock e sem os motores). */
void Controle_Reconfigurar(void);
/* Os 4 eixos crus do último quadro lido (0..255, 128 = meio; sem a zona morta do Eixo), na ordem lx, ly, rx, ry.
 * Devolve 1 se o último Controle_Passo leu o controle. Para medir o centro e o ruído dos analógicos (a bancada). */
int Controle_Cru(unsigned char cru[4]);
/* A vibração: o motor pequeno por quadros_pequeno quadros e o grande com a força dada por quadros_grande quadros. */
void Controle_Vibrar(int quadros_pequeno, int forca_grande, int quadros_grande);
/* F35: o mesmo com o envelope do motor grande: sobe de 0 à força em "sobe" quadros e desce a 0 nos "desce" do fim */
void Controle_VibrarEnvelope(int quadros_pequeno, int forca_grande, int quadros_grande, int sobe, int desce);
/* P00 item 1 (21/11/2026): cada disparo dura no máximo 2 s (120 quadros); tudo 0 no Controle_Vibrar (ou o ps2.vibrar(0))
 * para toda a vibração na hora, como esta */
void Controle_VibrarParar(void);
/* A vibração das opções do jogo: desligada, o Controle_Vibrar não faz nada. */
void Controle_VibracaoLigada(int ligada);
/* CONTROLETEST: a mistura da vibração (3 pedidos sobrepostos, quadro a quadro) e a leitura da pressão (com e sem o modo
 * de pressão) com dados de mentira. 1 = OK. */
int Controle_Teste(char *msg, int max);
/* HE18: a curva do analógico (0 na zona morta, sobe sem pular até 1); meio = a força no meio do curso útil. 1 = certo. */
int Controle_TesteCurva(float *meio);
/* o estado do último quadro (o main.c lê uma vez por quadro) */
extern ControleEstado g_Controle;

/* A troca de botões (o porte do input_map.c do PS1, 07/11): o botão físico "de" passa a valer o "para" e o contrário
 * (os bits PAD_* do libpad, um de cada vez). Controle_TrocaPadrao volta tudo. Controle_Mapear aplica a tabela aos botões
 * do quadro (o main.c chama logo depois de ler o controle). */
int Controle_Trocar(u32 de, u32 para);
void Controle_TrocaPadrao(void);
u32 Controle_Mapear(u32 botoes);
/* O controle solto (o PADSOLTO do PS1): 1 no quadro em que um controle que estava pronto deixou de responder (o main.c
 * abre a pausa); ok = o Controle_Passo deste quadro. */
int Controle_Soltou(int ok);
/* REMAPTEST e PADSOLTOTEST: a troca de X com bola (os dois sentidos e o resto igual), a volta ao padrão, a troca recusada
 * (dois bits juntos), e o soltar só na transição de pronto para sem controle. 1 = certo. */
int Controle_TesteTroca(char *msg, int max);

#endif
