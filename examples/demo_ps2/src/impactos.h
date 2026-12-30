/*
 * Os impactos prontos (o porte do impact.c do PS1, 07/11/2026): cada tipo é uma explosão de partículas (particulas.c)
 * com a quantidade, a velocidade, a vida, o tamanho e a cor certos, para o jogo não precisar acertar os números:
 *   - IMPACTO_SANGUE: vermelho escuro, cai com a gravidade, médio;
 *   - IMPACTO_FAISCA: amarelo-branco, rápido e curto (o tiro no metal);
 *   - IMPACTO_POEIRA: cinza, lento e grande (o tiro na parede, o passo pesado);
 *   - IMPACTO_RESPINGO: azulado, médio (a água, a poça);
 *   - IMPACTO_LABAREDA: laranja, sobe devagar (o fogo no inimigo, a explosão).
 * No Lua: ps2.impacto("sangue", x, y, z [, forca]); a força (0,5 a 3) multiplica a quantidade e a velocidade.
 */
#ifndef PS2_IMPACTOS_H
#define PS2_IMPACTOS_H

enum { IMPACTO_SANGUE, IMPACTO_FAISCA, IMPACTO_POEIRA, IMPACTO_RESPINGO, IMPACTO_LABAREDA, IMPACTO_TIPOS };

/* O tipo pelo nome ("sangue", "faisca", "poeira", "respingo", "labareda"); -1 = não existe. */
int Impacto_Tipo(const char *nome);
/* Cria o impacto; devolve quantas partículas couberam (0 com o tipo errado). */
int Impacto_Criar(int tipo, float x, float y, float z, float forca);
/* IMPACTOTEST: cada tipo cria partículas, a força 2 cria mais que a 1, o tipo errado cria nenhuma. */
int Impacto_Teste(char *msg, int max);

#endif
