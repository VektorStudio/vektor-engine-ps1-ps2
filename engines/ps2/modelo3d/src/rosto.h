/*
 * O rosto do personagem (N22, 28/11/2026): o piscar sozinho e a expressão que entra e sai devagar, por cima dos alvos de
 * morph do personagem (DT-102). Os dois vão numa camada própria do morph (Personagem_MorphCamada): o peso que vale é o
 * maior entre o do jogo (ps2.morph, o lip-sync) e o da camada, então a fala não apaga o piscar nem a expressão.
 *   - o piscar: os alvos com "piscar" ou "blink" no nome (os do ARKit, eyeBlinkLeft e eyeBlinkRight, piscam juntos), a
 *     cada intervalo sorteado entre 0,5 e 1,5 vezes o pedido; a pálpebra desce em 3 quadros, fica 2 e sobe em 4;
 *   - a expressão: um alvo (o sorriso, a raiva) vai do peso de agora ao pedido no tempo pedido, em linha reta.
 * A conta é por quadro (Rosto_Quadro, 1/60 s) e no EE; só o peso muda, sem refazer os deltas (a versão do morph só muda
 * quando muda quais alvos estão ativos). São 2 alvos ativos de cada vez: no piscar com os 2 olhos, a boca espera 9 quadros.
 */
#ifndef PS2_ROSTO_H
#define PS2_ROSTO_H

#define ROSTO_EXPRESSOES 4 /* as expressões em transição ao mesmo tempo */

/* Liga ou desliga o piscar sozinho; intervalo em segundos (o meio do sorteio; <= 0 = 4 s). Devolve quantos alvos de piscar
 * o personagem tem (0 = não pisca). */
int Rosto_Piscar(int ligar, float intervalo);
/* Leva o alvo i ao peso (0 a 1) em segundos (0 = já). 0 = o alvo não existe. */
int Rosto_Expressao(int i, float peso, float segundos);
/* O quadro: anda o piscar e as expressões e põe os pesos na camada do morph. */
void Rosto_Quadro(float dt);
/* ROSTOTEST: o piscar e a expressão na camada (sem personagem: os pesos de mentira; com o personagem do jogo, os alvos
 * dele). 1 = certo. */
int Rosto_Teste(char *msg, int max);

#endif
