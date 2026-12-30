#ifndef LUZ_VIVA_H
#define LUZ_VIVA_H
/*
 * A luz viva (RV19, 08/12/2026; o usuário: "meio-termo"): o cenário continua pintado (a luz assada, regra 29) e só
 * 2 luzes do setor mais a lanterna do jogador são calculadas a cada quadro, e só nos vértices dos objetos que elas
 * alcançam. Serve para o que a luz assada não faz: piscar (a emergência, a lâmpada falhando), tremer (o fogo) e a
 * lanterna que clareia a parede de frente e não a de lado.
 *   - a luz pontual: (1 - d²/R²)² / (1 + 0,15 d) x max(0, N.L)
 *   - a lanterna: o cone de 12 graus (cheio) a 28 graus (apagado), 1 / (1 + 0,06 d + 0,012 d²) x max(0, N.L) x 1,45
 * Tudo em float, sem pow nem exp; a cor soma na cor assada do vértice (1,0 = 128 no GS; até 255 = 2 vezes).
 * A luz não faz sombra: atravessa a parede até o alcance (por isso o alcance é curto).
 */
#define LUZ_VIVAS_SETOR 2

/* Apaga as luzes do setor e a lanterna. */
void LuzViva_Limpar(void);
/* A luz i (0 ou 1) do setor: o lugar, a cor (pode passar de 1,0), o alcance em metros (<= 0 apaga), quantas piscadas por
 * segundo (0 = acesa parada) e a parte da força que não pisca (0 a 1). Devolve 0 se o i não existe. */
int LuzViva_Por(int i, float x, float y, float z, float r, float g, float b, float alcance, float pisca_hz, float fundo);
/* A lanterna calculada: ligada ou não, o alcance e a cor. Se a lanterna do jogador está acesa, o lugar e a direção vêm a
 * cada quadro (LuzViva_Facho). */
void LuzViva_Lanterna(int ligar, float alcance, float r, float g, float b);
void LuzViva_Facho(int acesa, const float *origem, const float *direcao);
/* O quadro (60 por segundo): a força de cada luz que pisca. */
void LuzViva_Quadro(int quadro);
/* Muda quando alguma luz mudou (de lugar, de força, acendeu ou apagou): as cores só são refeitas quando ela muda. */
int LuzViva_Versao(void);
/* Quantas estão acesas agora (0 a 3) e quantas o jogo pediu (a lanterna pedida conta mesmo apagada). */
int LuzViva_Ativas(void);
int LuzViva_Pedidas(void);
/* Alguma luz acesa alcança a caixa (mn, mx)? A pontual pela esfera do alcance; a lanterna pela esfera que envolve o cone
 * (o que está atrás do jogador fica de fora). */
int LuzViva_TocaCaixa(const float *mn, const float *mx);
/* Soma em cor (r, g, b) a luz viva que chega ao vértice (pos, a normal unitária nrm). */
void LuzViva_Somar(float *cor, const float *pos, const float *nrm);
/* Pinta n vértices de um objeto (4 valores por vértice em cada vetor): a cor inteira para a VU1 (ci: 128 = 1,0, o teto em
 * 255, o alfa 0x80) e a cor em float (viva: a cor assada mais a luz, para o recorte do EE), a partir da cor assada. */
void LuzViva_Pintar(unsigned int *ci, float *viva, const float *cor, const float *pos, const float *nrm, int n);
/* LUZVIVATEST: a conta da pontual, o corte no alcance, o piscar, o cone da lanterna, as caixas fora do alcance e a pintura. */
int LuzViva_Teste(char *msg, int max);

#endif
