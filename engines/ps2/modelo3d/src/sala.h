/*
 * As salas isoladas e as portas (item 26b da fila do documento mestre, o grupo B do blueprint).
 * Cada sala é carregada sozinha: na troca, a tela escurece (o fade do GS, SALA_FADE quadros), tudo o que a sala anterior
 * carregou some de uma vez (a arena da RAM e o espaço de texturas da VRAM voltam para o zero: Rw_SalaComecar, sem
 * vazamento nem fragmentação), o script carrega a nova (a função entrar_sala(nome) do Lua chama ps2.rw_modelo,
 * ps2.rw_texturas e ps2.porta), o jogador vai para o ponto de chegada e a tela clareia.
 * As portas são caixas no mundo: o jogador entrou numa, a troca começa para a sala de destino, no ponto dado. Depois de
 * chegar, as portas só valem quando o jogador sai de todas (para não voltar na hora, se chegou em cima de uma).
 */
#ifndef PS2_SALA_H
#define PS2_SALA_H

#include <tamtypes.h>
#include <draw.h>

#define SALA_PORTAS 16
#define SALA_FADE 20 /* quadros para escurecer e para clarear */
#define SALA_NOME 32

/* quem carrega a sala nova (o main.c: o Lua entrar_sala) */
typedef void (*SalaEntrar)(const char *nome);

void Sala_Iniciar(SalaEntrar entrar);
/* Pede a troca para a sala nome, com o jogador em (x, y, z) virado para yaw (radianos). 0 = já está trocando. */
int Sala_Ir(const char *nome, float x, float y, float z, float yaw);
/* Uma porta da sala atual (a caixa de min a max no mundo) para a sala destino, no ponto (x, y, z, yaw). 0 = não cabe. */
int Sala_Porta(const float *min, const float *max, const char *destino, float x, float y, float z, float yaw);
/* Tranca a última porta dada pela marca do mundo (marcas.c): ela só abre com a marca ligada (marca 0 = destrancada).
 * 0 = não há porta. */
int Sala_PortaMarca(int marca);
/* M7 (o porte do PS1, 08/11/2026): o modelo da última porta dada (o objeto obj do ps2.objeto, 0-based) gira 90 graus em
 * volta da dobradiça (Mundo_ObjetoDobradica: lado < 0 a ponta do começo, > 0 a do fim) enquanto a tela escurece na
 * troca por esta porta; sentido > 0 abre girando para um lado, < 0 para o outro. 0 = não há porta ou objeto. */
int Sala_PortaModelo(int obj, int lado, int sentido);
/* A porta trancada em que o jogador acabou de entrar (1 = a primeira da sala), uma vez por entrada; 0 = nenhuma. O
 * script toca o som da maçaneta ou abre o diálogo da chave. */
int Sala_Trancada(void);
/* Um quadro com o jogador em (px, py, pz): as portas e a troca. Devolve 1 no quadro em que o jogador tem de ir para o
 * ponto de chegada (chegada = x, y, z, yaw). */
int Sala_Quadro(float px, float py, float pz, float *chegada);
/* 0..128: o escuro do fade agora (0 = sem; enquanto não for 0, o jogo não recebe os botões) */
int Sala_Escuro(void);
/* HE2 etapa 3 (pedaço 3): 1 = a última troca foi direta, sem o fade (a sala vizinha inteira já estava no buffer). */
int Sala_TrocaDireta(void);
/* A sala de destino do pedido da vizinha (o 2º argumento do ps2.sala_vizinha): só a troca para ela pode ser direta. */
void Sala_VizinhaPara(const char *nome);
const char *Sala_Atual(void);
int Sala_Portas(void);
/* A porta i da sala atual (0..Sala_Portas()-1): a caixa, o destino e a marca que a tranca (0 = aberta). 0 = não há.
 * (O robô de QA, item 52a, entra em cada uma e confere que leva para o destino.) */
int Sala_PortaInfo(int i, float *min, float *max, const char **destino, int *marca);
/* A caixa da porta i da sala atual (min e max no mundo). 0 = não há essa porta. (o PORTAPASSA, item 52c) */
int Sala_PortaCaixa(int i, float *min, float *max);
/* A chegada da porta i da sala atual (x, y, z, yaw na sala de destino). 0 = não há. (o menu de depuração, M13) */
int Sala_PortaChegada(int i, float *chegada);
/* Acrescenta o fade no pacote (A+D, um retângulo preto da tela inteira com o alfa do escuro; nada se é 0). */
qword_t *Sala_DesenharFade(qword_t *q, const framebuffer_t *tela);
/* SALATEST: duas salas de teste (A com 2 cubos e uma porta, B com 1 cubo) pela lógica e pela memória: o fade sobe até
 * 128 e desce, a sala nova é carregada uma vez, a porta leva para B no ponto certo, a RAM da sala volta (B usa a metade
 * de A, e A de novo usa o mesmo de antes), as portas de A somem em B; a porta trancada pela marca não abre (e avisa uma vez) até a marca ligar. ler != 0: e o fade de 50% lido da tela. */
int Sala_Teste(const framebuffer_t *tela, const zbuffer_t *z, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int), char *msg, int max);
/* SALACICLO (item 48f): SALA_CICLOS trocas entre duas salas, cada uma criando 20 entidades pelos spawns (o máximo do
 * aviso de custo) e apagando todas: as 20 nascem sempre, nenhuma sobra, a RAM de cada sala é a mesma a cada volta, o heap
 * do sistema (o malloc) não cresce nem 1 byte e a arena da sala volta para o zero no fim. 1 = certo. */
#define SALA_CICLOS 20
int Sala_TesteCiclo(char *msg, int max);
/* PORTAGIRO (M7): uma porta de teste com o 1º modelo da Produção IA: no meio do escurecer o modelo girou 45 graus, no
 * fim 90, e a dobradiça ficou no mesmo lugar do mundo. 1 = certo, 0 = errado, -1 = o projeto não tem modelo. */
int Sala_TestePortaModelo(char *msg, int max);

#endif
