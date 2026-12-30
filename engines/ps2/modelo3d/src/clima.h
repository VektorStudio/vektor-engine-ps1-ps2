/*
 * O clima (o porte do weather.c do PS1, 07/11/2026): a chuva ou a neve numa caixa que acompanha a câmera, o relâmpago
 * com o trovão atrasado pela distância e as poças com os respingos da chuva.
 *   - a chuva: CLIMA_GOTAS riscos finos (o comprimento pela velocidade, de lado para a câmera), caindo a 9 m/s com o
 *     vento da sala; a neve: flocos pequenos caindo devagar e balançando. A intensidade (0 a 1) diz quantas caem.
 *     A caixa (12 x 10 x 12 m) dá a volta em torno da câmera: o que sai de um lado entra do outro (nada de malloc).
 *   - as poças: até CLIMA_POCAS manchas escuras no chão; com chuva, os respingos acendem e somem em cima delas.
 *   - o relâmpago: a tela pisca branca (o item C2D_MAX-1 da camada 2D enquanto pisca) e o trovão (um som do jogo) toca
 *     depois do atraso; no automático, um a cada intervalo sorteado (o sorteio é fixo: o mesmo jogo a cada vez).
 * Tudo vai pelo mesmo caminho dos decals (a textura redonda, mistura comum, testa o Z sem gravar). No ps2gl não aparece.
 */
#ifndef PS2_CLIMA_H
#define PS2_CLIMA_H

#include <tamtypes.h>
#include <math3d.h>

#define CLIMA_GOTAS 160
#define CLIMA_POCAS 8
#define CLIMA_RESPINGOS 32
#define CLIMA_VERTS ((CLIMA_GOTAS + CLIMA_POCAS + CLIMA_RESPINGOS) * 6)

enum { CLIMA_NADA = 0, CLIMA_CHUVA = 1, CLIMA_NEVE = 2 };

/* O tipo (CLIMA_NADA desliga), a intensidade (0 a 1) e o vento (m/s, no chão). */
void Clima_Tipo(int tipo, float intensidade, float vento_x, float vento_z);
int Clima_TipoAtual(void);
/* N3: a intensidade de agora (0 sem clima) e o vento (m/s), para o céu fechar e as nuvens andarem */
float Clima_Intensidade(void);
void Clima_Vento(float *x, float *z);
/* O brilho do relâmpago neste quadro (0 a 128; 0 = sem); o céu vivo (N3) clareia junto. */
int Clima_Clarao(void);
/* Um relâmpago agora; o trovão (o som do jogo, -1 = sem som) toca depois de atraso segundos. */
void Clima_Relampago(float atraso, int som_trovao, int volume);
/* Relâmpagos sozinhos: um a cada min..max segundos (0 desliga), com o trovão de 0,5 a 3 s depois. */
void Clima_RelampagoAuto(float min, float max, int som_trovao, int volume);
/* Uma poça no chão (y = a altura do chão ali) de raio r. Devolve o número (0..CLIMA_POCAS-1) ou -1 (cheio). */
int Clima_Poca(float x, float y, float z, float raio);
void Clima_PocasLimpar(void);
/* O quadro (1/60 s): a câmera (x, y, z) e para onde ela olha (yaw), o chão perto dela (y). */
void Clima_Quadro(float cx, float cy, float cz, float yaw, float chao_y);
/* Os triângulos da chuva (ou da neve), das poças e dos respingos (como Decal_Montar). Devolve os vértices. */
int Clima_Montar(VECTOR *pos, VECTOR *st, u32 (*cor_i)[4], VECTOR *cor, float *mn, float *mx);
/* CLIMATEST: a caixa dá a volta (nenhuma gota fora dela depois de 300 quadros), a quantidade pela intensidade, o risco da
 * chuva de lado para a câmera, a poça no chão, o relâmpago (o clarão e o trovão no quadro certo) e nada desligado. */
int Clima_Teste(char *msg, int max);

#endif
