/*
 * A luz pré-calculada (item 49c): as lâmpadas da sala "pintadas" na cor dos vértices dos objetos quando a sala é montada
 * (na troca, com a tela preta), como os jogos de PS2 faziam para os cantos escuros e a luz de uma lâmpada. Cada vértice:
 *     luz = ambiente + soma(cor * atenuação * max(0, n.l) * visível)
 *     atenuação = (1 - d / alcance)^2 (0 depois do alcance)
 *     visível = 0 se a lâmpada tem sombra e o segmento do vértice até ela cruza a caixa de colisão de outro objeto
 *     cor final = cor do vértice * luz (até LUZ_ASSADA_TETO)
 * A luz da engine (luz.c) multiplica por cima: com o ps2.luz_neutra() fica só a assada. Sem nenhuma lâmpada, nada muda.
 * As lâmpadas são da sala: somem na troca. No Lua: ps2.luz_assada(x, y, z, r, g, b, alcance [, sombra]),
 * ps2.luz_assada_ambiente(r, g, b) e ps2.luzes_assadas_limpar().
 */
#ifndef PS2_LUZ_ASSADA_H
#define PS2_LUZ_ASSADA_H

#include <math3d.h>
#include "jogador.h"

#define LUZ_ASSADAS 16
#define LUZ_ASSADA_TETO 2.0f            /* a cor pode ficar até o dobro (o "estourado" perto da lâmpada) */
#define LUZ_ASSADA_AMBIENTE_PADRAO 0.25f /* com a 1ª lâmpada, o resto da sala fica nesta penumbra (ps2.luz_assada_ambiente muda) */

/* Uma lâmpada (a cor 1 = a cor do objeto sem mudar). 0..15 ou -1 (cheio ou alcance <= 0). */
int LuzAssada_Por(float x, float y, float z, float r, float g, float b, float alcance, int sombra);
void LuzAssada_Ambiente(float r, float g, float b);
void LuzAssada_Limpar(void);
int LuzAssada_Quantas(void);
/* Sobe a cada mudança (o mundo remonta os objetos quando muda). */
int LuzAssada_Versao(void);
/* Pinta as cores: cor[i] *= luz no ponto pos[i] com a normal nrm[i]. As caixas (o que faz sombra) sem a de índice
 * propria (-1 = nenhuma). Devolve quantos vértices ficaram na sombra de alguma lâmpada. */
int LuzAssada_Pintar(VECTOR *cor, const VECTOR *pos, const VECTOR *nrm, int n, const Caixa *caixas, int n_caixas, int propria);
/* MJ6: a chave das lâmpadas de agora, da ambiente, das paredes e de quantas caixas a sala tem (os números em 1/1024,
 * FNV-1a), a mesma do Ps2LuzAssada.Chave do PC: com ela igual, a cor que o PC assou vale (modelos_ia.h). */
unsigned int LuzAssada_Chave(const Caixa *paredes, int n_paredes, int n_caixas);
/* LUZASSADATEST: um vértice de frente para a lâmpada a meio alcance (a conta exata), um de costas (só a ambiente), um
 * atrás de uma caixa (na sombra), um longe (só a ambiente), o teto, e sem lâmpadas nada muda. 1 = certo. */
int LuzAssada_Teste(char *msg, int max);

/* F55: as sondas de luz. Uma grade a cada LUZ_SONDA_PASSO metros sobre o alcance das lâmpadas, montada com a sala (a
 * mesma conta dos vértices, sem o n.l: a luz que chega no ponto de todos os lados, com a sombra pelas caixas). A cor
 * de uma entidade é a das 8 sondas em volta, misturadas pela posição, e soma na ambiente dela (Vu1_LuzSoma). Sem
 * lâmpada, nenhuma sonda e nada muda. */
#define LUZ_SONDA_PASSO 2.0f
#define LUZ_SONDAS_EIXO 16 /* no máximo 16 x 4 x 16 sondas (o passo cresce se a sala for maior) */
#define LUZ_SONDAS_ALTURA 4
int LuzAssada_Sondas(const Caixa *caixas, int n_caixas);
/* A cor no ponto p (0 fora da grade). */
void LuzAssada_SondaCor(const float p[3], float cor[3]);
/* SONDATEST: anda um ponto por baixo de uma lâmpada vermelha (com uma parede fazendo sombra de um lado) e lê a cor. */
int LuzAssada_TesteSondas(char *msg, int max);

#endif
