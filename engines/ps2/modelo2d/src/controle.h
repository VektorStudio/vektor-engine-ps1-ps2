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
/* A vibração: o motor pequeno por quadros_pequeno quadros e o grande com a força dada por quadros_grande quadros. */
void Controle_Vibrar(int quadros_pequeno, int forca_grande, int quadros_grande);
/* o estado do último quadro (o main.c lê uma vez por quadro) */
extern ControleEstado g_Controle;

#endif
