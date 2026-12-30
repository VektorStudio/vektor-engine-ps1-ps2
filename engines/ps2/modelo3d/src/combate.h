/*
 * O combate do jogo de terror (o porte do PS1; reescrito pelo Claude Code em 08/11/2026, regra 18). Só a conta; quem
 * tira a vida é o jogo, pelo ps2.dano_pendente:
 *   - o fôlego: correr gasta (a corrida cheia dura 'segundos'), andar ou parar recupera na metade da velocidade; vazio,
 *     só volta a correr com 25%;
 *   - o veneno: um dano por segundo durante um tempo; curar tira;
 *   - as zonas de perigo: retângulos do chão (fogo, ácido, elétrico) que dão dano por segundo a quem está dentro;
 *   - esconder: o jogador escondido (no armário); a visão dos inimigos cai para 1 m (entidade.c).
 */
#ifndef PS2_COMBATE_H
#define PS2_COMBATE_H

#define COMBATE_ZONAS 16

enum { COMBATE_FOGO = 1, COMBATE_ACIDO, COMBATE_ELETRICO };

/* O fôlego: quanto dura a corrida cheia em segundos (0 = sem fôlego: corre sempre). Enche o fôlego. */
void Combate_Folego(float segundos);
/* Um passo do fôlego (dt em segundos; correndo = 1 gasta); devolve o fôlego de 0 a 1. Com dt = 0 só lê. */
float Combate_FolegoPasso(float dt, int correndo);
/* 1 se pode correr agora. */
int Combate_PodeCorrer(void);
/* O veneno: dano por segundo durante 'segundos' (o novo troca o de antes). */
void Combate_Envenenar(float dano_por_segundo, float segundos);
void Combate_Curar(void);
int Combate_Envenenado(void);
/* Um passo do veneno; devolve o dano deste passo. */
float Combate_VenenoPasso(float dt);
/* Uma zona de perigo no retângulo (x0, z0)-(x1, z1); devolve o número (0..COMBATE_ZONAS-1) ou -1. */
int Combate_Zona(float x0, float z0, float x1, float z1, float dano_por_segundo, int tipo);
void Combate_ZonasLimpar(void);
/* Um passo das zonas com o jogador em (x, z); devolve o dano e põe em *tipo o tipo da zona de maior dano (0 = fora). */
float Combate_ZonasPasso(float dt, float x, float z, int *tipo);
void Combate_Esconder(int escondido);
int Combate_Escondido(void);
/* COMBATETEST: o fôlego acaba correndo e volta parado, o veneno dá o dano certo e acaba no tempo, a zona só dá dano
 * dentro, o esconder liga e desliga. */
int Combate_Teste(char *msg, int max);

#endif
