/* F59 (08/12/2026): os pedaços dos objetos que quebram, no PS2 (o pedacos.c do PS1 em float). Um vetor fixo de
 * PEDACOS_MAX (o mais velho é reciclado): cada pedaço cai com a gravidade, quica no chão perdendo metade da velocidade,
 * escorrega com atrito e dorme parado; o de vidro some em PEDACO_VIDRO_QUADROS. Metros e segundos, o Y para cima, o passo
 * de 1/60 s. Só a lógica; o jogo desenha. */
#ifndef PS2_PEDACOS_H
#define PS2_PEDACOS_H

#define PEDACOS_MAX 96
#define PEDACO_VIDRO_QUADROS 300 /* 5 s a 60 fps */
#define PEDACO_SEM_PECA 0xFF

typedef struct {
    float x, y, z;
    float vx, vy, vz; /* m/s */
    unsigned nasceu;  /* o quadro em que saiu (o menor é o reciclado) */
    unsigned short idade;
    unsigned char ativo, dormindo, vidro;
    unsigned char peca; /* F60: a parte do personagem que este pedaço desenha (PEDACO_SEM_PECA = o pedaço do objeto) */
} Pedaco2;

typedef struct {
    Pedaco2 p[PEDACOS_MAX];
    unsigned relogio;
} Pedacos2;

void Pedacos_Limpar(Pedacos2 *s);
/* solta um pedaço (posição em metros, velocidade em m/s); devolve o índice usado */
int Pedacos_Soltar(Pedacos2 *s, float x, float y, float z, float vx, float vy, float vz, int vidro);
/* um quadro de 1/60 s: g em m/s² (positivo, puxa para baixo), chao_y em metros */
void Pedacos_Passo(Pedacos2 *s, float g, float chao_y);
int Pedacos_Ativos(const Pedacos2 *s);
/* F59 (08/12): os pedaços do jogo. O objeto que quebra (Mundo_ObjetoQuebrar, ps2.quebrar) vira PEDACOS_CACOS cacos na cor
 * dele, do tamanho de 1/3 do raio, que saem do centro para os lados a ~2 m/s e para cima a ~3 m/s e param no chão de onde
 * ele estava (o da última quebra). As partículas (Particulas_Passo) andam os cacos e os desenham com elas (vu1 e ee). */
#define PEDACOS_CACOS 8
extern Pedacos2 g_PedacosJogo;
int Pedacos_Quebrar(float x, float y, float z, float raio, float chao, float r, float g, float b, int vidro);
/* um quadro dos cacos; escreve até max (x, y, z, tamanho) e (R, G, B, A em 0..255; o vidro some pelo A); devolve quantos */
int Pedacos_Quadro(float (*pos)[4], unsigned (*cor)[4], int max);
/* F60: o membro solto do personagem vira um pedaço (desenhado como os cacos, na cor média dele e do tamanho dele) que
 * sai da junta (x, y, z) e para no chão; devolve o índice */
int Pedacos_SoltarMembro(int osso, float x, float y, float z, float tam, float chao, float r, float g, float b);
void Pedacos_LimparJogo(void);
/* o autoteste (PEDACOSTEST, no emulador e no PC). 1 = certo */
int Pedacos_Teste(char *msg, int max);

#endif
