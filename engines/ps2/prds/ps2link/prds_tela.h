/*
 * PRDS (PlayStation Remote Development & Diagnostic System), a tela do ps2link na TV (PRDS3, 18/11/2026).
 *
 * O ps2link de fábrica escreve meia dúzia de linhas e fica parado. Esta tela fica viva enquanto ele espera o PC:
 * o fundo animado em 640x448 desenhado pelo GS (sem imagem guardada: cabe nos ~138 KB que o ps2link tem abaixo de
 * 0x100000), o estado da rede, o tempo de espera e um menu no controle 1 (reiniciar o console, que volta ao OPL pelo
 * carregador do cartão; reiniciar o ps2link). Antes de o PC mandar um programa (execee) ou o reset, a tela para,
 * fecha o controle e devolve o GS: o programa que chega encontra o console como o ps2link de fábrica deixava.
 *
 * Os arquivos vivem em engines/ps2/prds/ps2link/ e entram na fonte do ps2link pelo tools/ps2_setup/ps2link.sh.
 */
#ifndef PRDS_TELA_H
#define PRDS_TELA_H

/* Carrega o SIO2MAN e o PADMAN da ROM e abre o controle 1. O main do ps2link chama logo depois dos módulos dele e
 * ANTES do initCmdRpc: o tratador do SIF0 que o initCmdRpc instala come respostas de RPC pedidas depois. */
void Prds_ControlePreparar(void);

/* Liga a tela e roda o laço dela na thread que chamou (a principal do ps2link). Só volta se a tela não puder ligar
 * (sem o vsync): aí o ps2link segue como o de fábrica. */
void Prds_TelaRodar(void);

/* Pede à tela que pare e espera ela parar (o controle fechado, o GS devolvido ao texto do libdebug). Chamado pela
 * thread de comandos antes do execee e do reset. Seguro de chamar com a tela já parada ou nunca ligada. */
void Prds_TelaParar(void);

/* 1 com a tela viva: o texto do libdebug (scr_printf) não pode ser escrito, porque ele manda o próprio DMA ao GS no
 * meio do quadro da tela (o dumpmem com a tela aberta não gravava nada; o SCPH-90006, 18/11) */
int Prds_TelaAtiva(void);

#endif
