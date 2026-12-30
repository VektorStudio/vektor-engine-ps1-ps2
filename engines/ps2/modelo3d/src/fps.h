/*
 * O FPS em tempo real (pedido de 2026-10-16): a duração de cada volta do laço do jogo pelo relógio do EE (294,912 MHz),
 * os quadros do último segundo e o pior quadro dele. Nos builds de teste (o padrão; FPS=nao no Makefile, como na ISO
 * final, tira da tela) o número fica no canto de cima da tela, verde em 58 ou mais, amarelo de 45 a 57 e vermelho abaixo.
 * O Lua lê pelo ps2.fps() (a rodada de percurso do gate anda pelo mapa medindo) e liga ou desliga com ps2.fps_mostrar.
 */
#ifndef PS2_FPS_H
#define PS2_FPS_H

#include <tamtypes.h>

/* Uma volta do laço (chamar uma vez por quadro, sempre no mesmo ponto). Devolve 1 quando fechou um segundo novo. */
int Fps_Quadro(u32 ticks_agora);
/* Os quadros do último segundo fechado, o pior quadro dele (em microssegundos) e a última volta (em microssegundos). */
void Fps_Medida(int *fps, int *pior_us, int *ultimo_us);
/* O texto da tela ("FPS 60  17 ms": os quadros e o pior quadro do último segundo) e a cor dele; devolve 0 se ainda não fechou o 1º segundo. */
int Fps_Texto(char *t, int max, int *r, int *g, int *b);
/* Mostrar na tela: o padrão é o do build (1 nos de teste, 0 com FPS=nao). */
void Fps_Mostrar(int ligar);
int Fps_Mostrando(void);
/* FPSTEST: a conta com voltas conhecidas (60 de 16,7 ms, uma de 40 ms) */
int Fps_Teste(char *msg, int max);

/*
 * MJ10 (28/11/2026): o medidor por subsistema. Cada parte soma os ticks dela no quadro (Fps_Medir); o Fps_MedidorQuadro
 * fecha o quadro (o desenho conta sem o skin, que sai dele pelo Fps_MedirDentro) e a cada 30 quadros sai a média.
 * Liga com ps2.medidor(true) ou com L1 + R1 + Start; nos builds de teste a linha fica embaixo do FPS.
 */
enum { MED_DESENHO, MED_SKIN, MED_IA, MED_LUA, MED_SOM, MED_PARTES };
void Fps_Medir(int parte, u32 ticks);
/* O tempo de uma parte medido dentro de outra (o skin dentro do Mundo_Desenhar): soma numa e tira da outra. */
void Fps_MedirDentro(int parte, int dentro_de, u32 ticks);
/* Devolve 1 quando saiu uma média nova. */
int Fps_MedidorQuadro(void);
/* As médias em microssegundos por quadro (0 até a 1ª média). */
void Fps_MedidorMedias(int us[MED_PARTES]);
int Fps_MedidorTexto(char *t, int max);
void Fps_MedidorMostrar(int ligar);
int Fps_MedidorMostrando(void);

#endif
