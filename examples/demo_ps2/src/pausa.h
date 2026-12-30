/*
 * A pausa (item 28e do Anexo C, blueprint D). O Start, no jogo, congela tudo: o script, as entidades, o jogador e as
 * salas param. A tela mostra a última imagem do jogo, reduzida e esticada de volta (desfocada) e escurecida, com o item
 * escolhido pelo script girando no meio e o texto "PAUSA". Outro Start volta.
 *
 * A captura usa a imagem pequena do bloom (efeitos.c, 160x112 na VRAM). Ela é feita uma vez, no quadro em que a pausa
 * começa, a partir do que acabou de ser desenhado. Depois, cada quadro de pausa desenha só um retângulo e o item: o
 * mundo não é desenhado.
 *
 * Este módulo tem a lógica (os botões entram, o estado e o ângulo saem); o mundo.c desenha. Ligada por padrão com o
 * menu (MENU=sim); o script liga ou desliga com ps2.pausa(ligar).
 */
#ifndef PS2_PAUSA_H
#define PS2_PAUSA_H

#include <tamtypes.h>

/* PAUSA_FOTO (item 52d): o modo foto, aberto da pausa pelo Triângulo: o mundo é desenhado de novo (parado) pela câmera
 * solta (camera.h), sem o HUD; o Triângulo volta para a pausa (a tela é guardada de novo pela câmera do jogo) e o Start
 * volta para o jogo, igual a como estava. */
enum { PAUSA_FORA, PAUSA_CAPTURAR, PAUSA_ABERTA, PAUSA_FOTO };

#define PAUSA_GIRO 0.03f   /* radianos por quadro do item (~1 volta a cada 3,5 s) */
#define PAUSA_ESCURO 0x50  /* o fundo vezes 80/128 */

void Pausa_Ligar(int ligada);  /* 0 = o Start não pausa (o jogo usa o Start) */
int Pausa_Ligada(void);
void Pausa_Item(int id);       /* o modelo RenderWare que gira (-1 = nenhum) */
int Pausa_QualItem(void);
/* Um quadro com os botões segurados agora (no jogo): devolve o estado. PAUSA_CAPTURAR vem uma vez, no quadro do Start:
 * esse quadro ainda desenha o mundo e guarda a imagem; depois, PAUSA_ABERTA até o próximo Start. */
int Pausa_Quadro(u32 botoes);
int Pausa_Estado(void);
float Pausa_Angulo(void);
void Pausa_Fechar(void);       /* volta para o jogo (na troca de sala, no menu) */
void Pausa_FotoLigar(int ligado); /* o modo foto (item 52d): ligado por padrão (ps2.modo_foto) */
int Pausa_FotoLigada(void);
/* FOTOTEST (a pausa): Start abre, Triângulo vai para o modo foto (o ângulo do item para), Triângulo volta (guarda a tela de
 * novo), Start no modo foto volta para o jogo, e com o modo foto desligado o Triângulo não faz nada. 1 = OK. */
int Pausa_TesteFoto(char *msg, int max);
/* PAUSATEST: a lógica pelo roteiro de botões (o Start segurado não repete; desligada não pausa; o ângulo anda só aberta). */
int Pausa_Teste(char *msg, int max);

#endif
