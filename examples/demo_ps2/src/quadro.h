/*
 * O quadro em paralelo (DT-303): o EE monta o quadro N+1 enquanto o DMA, a VU1 e o GS desenham o quadro N.
 *
 * Antes, o laço mandava o quadro e esperava o GS acabar (Doutor_EsperarQuadro) antes de começar o próximo: o quadro
 * custava o EE mais o desenho, em série. Agora o main.c manda o quadro, registra o "fim" dele (Quadro_Enviado: esperar o
 * DMA, a VU1 e o GS, o vsync e mostrar a tela) e segue para a lógica e a montagem do próximo; o fim roda logo antes do
 * envio seguinte. O quadro passa a custar o maior dos dois, e a tela mostra o quadro um vsync depois.
 *
 * A regra que segura isso: nada pode mexer no GS, nos canais de DMA ou na memória que a cadeia em voo lê por referência
 * enquanto ela anda. Por isso:
 *  - com o PS2_SOBREPOR (SOBREPOR=sim no make, com DESENHO=vu1; o padrão é nao, ver o Makefile), este cabeçalho entra em todo arquivo da
 *    engine (-include) e troca os envios e as esperas de DMA do ps2sdk, o draw_wait_finish, o free e o realloc por
 *    versões que antes terminam o quadro em voo (Quadro_Esperar). Um autoteste que desenha e lê a tela, um carregamento
 *    que libera a memória antiga, tudo isso acha o quadro anterior pronto e mostrado, como antes;
 *  - o que o EE reescreve sem liberar (os objetos remontados, o terreno, o skin do jogador no EE, o morph, o leitor do
 *    GS pelo barramento) chama o Quadro_Esperar() antes, à mão;
 *  - o que o EE refaz a cada quadro e a cadeia lia por referência (as paletas de ossos, as voltas pequenas, os decals,
 *    a sombra, as partículas) vai copiado no pacote (vu1.c: Vu1_Paleta, Vu1_Direto, Vu1_Copiar).
 * Sem o PS2_SOBREPOR, nada é trocado e o Quadro_Esperar só roda o fim registrado (o laço fica em série, como antes).
 */
#ifndef PS2_QUADRO_H
#define PS2_QUADRO_H

#ifndef __ASSEMBLER__
#include <tamtypes.h>
#include <stdlib.h>
#include <malloc.h>
#include <dma.h>
#include <draw.h>
#include <screenshot.h>

/* O quadro acabou de ir para o DMA: fim() termina ele (espera o desenho, o vsync e mostra a tela). */
void Quadro_Enviado(void (*fim)(void));
/* 1 = um quadro mandado ainda não terminou (o fim não rodou). */
int Quadro_EmVoo(void);
/* Termina o quadro em voo, se houver (roda o fim registrado). Devolve 1 se havia um. arquivo e linha: quem pediu (as
 * barreiras antes da hora, fora do lugar do laço, ficam contadas por lugar no Quadro_Relatorio). */
int Quadro_EsperarDe(const char *arquivo, int linha);
#define Quadro_Esperar() Quadro_EsperarDe(__FILE__, __LINE__)
/* O lugar do laço (main.c), logo antes do envio do quadro seguinte: a barreira esperada (não conta como "cedo").
 * Devolve 1 se havia um quadro em voo. */
int Quadro_EsperarNoLugar(void);
/* A medida desde o começo (ou desde o último Quadro_Zerar): quadros terminados, quantos terminaram no lugar do laço,
 * quantos já estavam prontos quando o EE chegou (o desenho todo escondido atrás da montagem do seguinte), a espera média
 * e a maior (em us) e as barreiras cedo pelos 4 lugares que mais pararam o quadro. */
int Quadro_Relatorio(char *msg, int max);
void Quadro_Zerar(void);
/* Para o fim do main.c: o desenho já estava pronto quando a barreira chegou (o DMA, a VU1 e o GS parados). */
int Quadro_DesenhoPronto(void);

#ifdef PS2_SOBREPOR
/* os nomes entre parênteses chamam a função de verdade (o macro de função só troca o nome seguido de "(") */
#define dma_channel_send_chain(...) (Quadro_Esperar(), (dma_channel_send_chain)(__VA_ARGS__))
#define dma_channel_send_chain_ucab(...) (Quadro_Esperar(), (dma_channel_send_chain_ucab)(__VA_ARGS__))
#define dma_channel_send_normal(...) (Quadro_Esperar(), (dma_channel_send_normal)(__VA_ARGS__))
#define dma_channel_send_normal_ucab(...) (Quadro_Esperar(), (dma_channel_send_normal_ucab)(__VA_ARGS__))
#define dma_channel_send_packet2(...) (Quadro_Esperar(), (dma_channel_send_packet2)(__VA_ARGS__))
#define dma_channel_receive_normal(...) (Quadro_Esperar(), (dma_channel_receive_normal)(__VA_ARGS__))
#define dma_channel_receive_chain(...) (Quadro_Esperar(), (dma_channel_receive_chain)(__VA_ARGS__))
#define dma_channel_wait(...) (Quadro_Esperar(), (dma_channel_wait)(__VA_ARGS__))
#define dma_wait_fast() (Quadro_Esperar(), (dma_wait_fast)())
#define draw_wait_finish() (Quadro_Esperar(), (draw_wait_finish)())
#define ps2_screenshot(...) (Quadro_Esperar(), (ps2_screenshot)(__VA_ARGS__))
#define free(p) (Quadro_Esperar(), (free)(p))
#define realloc(p, n) (Quadro_Esperar(), (realloc)(p, n))
#endif
#endif /* __ASSEMBLER__ */

#endif
