/*
 * O modo demonstração do PS2 (M12 do porte do PS1, 10/11): com a tela de título parada (nenhum botão) pelos segundos do
 * "demonstracao" do ps2projeto.json (o DEMO_SEGUNDOS do Makefile; 0 = desligado), o jogo toca a fita DEMO.BIN (do disco,
 * cdrom0:\DEMO.BIN, posto pelo disco/DEMO.BIN do projeto; ou do host:DEMO.BIN) como se alguém jogasse. Qualquer botão do
 * controle de verdade, ou o fim da fita, termina a demonstração; aí o jogo volta ao título pelo reinício do programa
 * (o main.c: o LoadExecPS2 do próprio ELF com o argumento "titulo", que pula a abertura e a intro). O reinício é o que
 * zera tudo o que a demonstração mudou (o Lua, as salas, as entidades, o inventário).
 *
 * A fita é a mesma do fita.c (a gravada por um build FITA=gravar começa no quadro 0 do laço, que num jogo com o menu é a
 * tela de título; o Fita_Demo a põe para repetir). Este módulo tem só a lógica do tempo parado e do fim.
 */
#ifndef PS2_DEMO_H
#define PS2_DEMO_H

#include <tamtypes.h>

enum { DEMO_NADA, DEMO_COMECAR, DEMO_TOCANDO, DEMO_ACABAR };
enum { DEMO_FIM_BOTAO = 1, DEMO_FIM_FITA = 2 };

/* quadros parados no título até a demonstração (0 = desligada) */
void Demo_Iniciar(int quadros_parado);
/* Um quadro: no_titulo = a tela de título está na tela; botoes = os do controle de verdade; fita_tocando = a fita ainda
 * entrega quadros. Devolve DEMO_COMECAR no quadro em que o tempo parado acabou (quem chama carrega a fita e chama
 * Demo_Tocar, ou Demo_Desligar se não há fita), DEMO_TOCANDO enquanto toca e DEMO_ACABAR no quadro do fim. */
int Demo_Quadro(int no_titulo, u32 botoes, int fita_tocando);
void Demo_Tocar(void);
void Demo_Desligar(void);
int Demo_Tocando(void);
/* por que acabou (DEMO_FIM_BOTAO ou DEMO_FIM_FITA) */
int Demo_Fim(void);
/* DEMOTEST (a lógica): o tempo parado, o botão que zera a conta, fora do título não conta, o botão segurado quando a
 * demonstração começa não a termina, o botão novo termina, o fim da fita termina, desligada não começa. 1 = certo. */
int Demo_Teste(char *msg, int max);

#endif
