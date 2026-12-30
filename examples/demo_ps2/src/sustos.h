/*
 * Os sustos (o porte dos sustos do PS1; reescrito pelo Claude Code em 08/11/2026, regra 18). Cada susto é de uma sala
 * (o número dela, o hash do nome) e dispara uma vez a cada entrada na sala:
 *   - SUSTO_AO_ENTRAR: depois de 'entrar' segundos dentro da sala;
 *   - SUSTO_AREA: quando o jogador pisa no retângulo (x0, z0)-(x1, z1) do chão.
 * Com a marca (> 0), dispara uma vez no jogo inteiro: só se a marca está desligada, e liga a marca ao disparar.
 * O disparo devolve os efeitos (o som, o clarão, o tremor da câmera, a vibração) para o main.c tocar.
 */
#ifndef PS2_SUSTOS_H
#define PS2_SUSTOS_H

#define SUSTOS_MAX 32

enum { SUSTO_AO_ENTRAR, SUSTO_AREA };
enum { SUSTO_SOM = 1, SUSTO_CLARAO = 2, SUSTO_TREMOR = 4, SUSTO_VIBRAR = 8 };

typedef struct {
    int indice;       /* o número do susto (o que o Sustos_Por devolveu) */
    int tipo_efeitos; /* SUSTO_SOM | SUSTO_CLARAO | ... */
    int som;          /* o som do banco (-1 = nenhum) */
    float tremor;     /* a força do tremor da câmera */
} SustoDisparo;

/* Põe um susto; devolve o número dele (0..SUSTOS_MAX-1) ou -1 se não cabe ou o gatilho é errado. */
int Sustos_Por(int sala, int gatilho, float entrar_s, float x0, float z0, float x1, float z1, int efeitos, int som, float tremor, int marca);
/* Tira todos. */
void Sustos_Limpar(void);
/* O jogador entrou na sala: os sustos dela se armam e o relógio da sala recomeça. */
void Sustos_EntrarSala(int sala);
/* Um quadro: confere os gatilhos dos sustos armados da sala atual; põe os disparos em out (até max) e devolve quantos.
 * marca_ligada e ligar_marca falam com as marcas do mundo (podem ser NULL: aí a marca é ignorada). */
int Sustos_Quadro(float dt, float x, float z, int (*marca_ligada)(int), void (*ligar_marca)(int), SustoDisparo *out, int max);
/* SCARETEST: o de entrar espera o tempo, o de área espera o pisar, cada um dispara uma vez por entrada, a outra sala
 * não dispara e o da marca só dispara uma vez no jogo. */
int Sustos_Teste(char *msg, int max);

#endif
