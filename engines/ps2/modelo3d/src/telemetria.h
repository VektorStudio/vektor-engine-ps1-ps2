/*
 * PRDS: a telemetria do jogo (PRDS3/U10, 19/11/2026, pedido do usuário: "ao invés de entregar imagem em tempo real,
 * entregar códigos do que está acontecendo", para um script no PC achar o que houve e o porquê pela posição no mapa).
 *
 * Na versão de teste (RELATORIO=sim), o jogo escreve linhas curtas no registro, que chegam ao PC pelo ps2link (o log do
 * udptty, provado no SCPH-90006 em 18/11) e vão para o REGISTRO.TXT do pendrive:
 *   PRDS:POS q=<quadro> sala=<sala> x= y= z= cam=<graus> chao=<0/1> ms=<tempo do quadro>     (10 vezes por segundo)
 *   PRDS:EVT q=<quadro> tipo=<tipo> sala=<sala> x= y= z= <o que mais o tipo diz>              (quando acontece)
 * Os tipos:
 *   sala    a troca de sala (de=, para=, carga= os ms do quadro da troca, que leva a carga da sala nova)
 *   lento   um quadro acima de 20 ms (ms=), no máximo um a cada meio segundo
 *   queda   os pés mais de 1,5 m abaixo do chão daquele ponto (chao=): o jogador atravessou o piso
 *   preso   o controle pede para andar há 1,5 s e o jogador andou menos de 10 cm
 *   salto   o jogador mudou mais de 3 m de lugar de um quadro para o outro, sem trocar de sala
 * O script tools/prds/telemetria.py lê o registro, desenha o caminho e aponta onde cada coisa aconteceu.
 *
 * O módulo é só a conta: não lê o controle nem o relógio. O laço do jogo passa tudo a cada quadro.
 */
#ifndef PS2_TELEMETRIA_H
#define PS2_TELEMETRIA_H

#include <tamtypes.h>

typedef void (*TelemLog)(const char *linha);

typedef struct {
    u32 ticks;        /* o relógio do EE (cpu_ticks) neste quadro */
    int quadro;
    const char *sala; /* o nome da sala (Sala_Atual); NULL = sem sala */
    float x, y, z;    /* os pés do jogador */
    float cam;        /* a direção da câmera, em radianos */
    int no_chao;
    int tem_chao;     /* 1 se chao_y vale (o jogo sabe a altura do chão em x, z) */
    float chao_y;
    int quer_andar;   /* o controle pede para andar neste quadro */
} TelemQuadro;

void Telem_Iniciar(TelemLog log);
void Telem_Quadro(const TelemQuadro *q);

/* o autoteste da conta (em todos os builds): uma caminhada simulada que tem de dar exatamente os eventos esperados */
int Telem_Teste(char *msg, int max);

/* ES16: a volta à Central PRDS (o pedido do usuário, 19/11: um botão para voltar ao menu da ferramenta). Aberto por ela, o
 * jogo recebe "CENTRAL=<o caminho da Central>" (e, no gate, "PRDS_VOLTA=<quadro>", a volta sozinha). SELECT + START
 * seguros por 2 s carregam a Central de novo pela BIOS (LoadExecPS2), com o argumento VOLTOU. Fora da Central, nada muda.
 * O Telem_CentralQuadro só volta se a BIOS recusou o caminho (devolve 1); senão, não volta mais. */
void Telem_CentralArg(int argc, char **argv, TelemLog log);
int Telem_CentralQuadro(int quadro, u32 botoes);

#ifdef PS2_REDE
/* ES16: aberto pela Central PRDS, o jogo recebe o argumento "PRDS=<o PC>:<porta>" e manda as mesmas linhas também ao PC
 * por UDP (o tools/prds/central_pc.py grava). O Telem_RedeArg liga a rede do jogo pelo DHCP (rede.c) e devolve 1 se achou o
 * argumento; o Telem_RedeQuadro, a cada quadro, manda até 8 linhas da fila. O endereço do PC nunca vai para o registro. */
int Telem_RedeArg(int argc, char **argv);
void Telem_RedeQuadro(void);
#endif

#endif
