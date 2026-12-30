/*
 * O jogador do modelo 3D do PS2: anda no chão (y = 0) e em cima das caixas, colide com as caixas (o cubo e os objetos
 * da Produção IA), pula e cai com gravidade. As contas são em metros e segundos, um passo por quadro (1/60 s), em float
 * (a FPU do EE). O gate ps2 refaz as mesmas contas em Python e compara com o JOGADORTEST.
 *
 * Regras (as mesmas do gate):
 * - o corpo é uma caixa de RAIO x ALTURA x RAIO em volta dos pés (x, y, z);
 * - a cada quadro: anda em X e resolve a colisão em X; depois anda em Z e resolve em Z (só no eixo que andou; a caixa
 *   que bate empurra o corpo para fora, encostado: max da caixa + RAIO ou min - RAIO); "dentro" quer dizer passar da
 *   face em mais de JOG_FOLGA (encostar não conta); uma caixa só bloqueia se o corpo está na altura dela (os pés abaixo
 *   do topo menos 1 cm e a cabeça acima da base);
 * - depois a gravidade: vy -= G * dt; y += vy * dt; o chão é 0 ou o topo de uma caixa embaixo do corpo (em X e Z) cujo
 *   topo esteja abaixo dos pés de antes do passo + 1 cm; se y ficou abaixo do chão, y = chão e vy = 0 (no chão);
 * - pular só no chão: vy = PULO.
 */
#ifndef PS2_JOGADOR_H
#define PS2_JOGADOR_H

#define JOG_RAIO 0.3f
#define JOG_ALTURA 1.7f
#define JOG_VELOCIDADE 3.0f  /* m/s */
#define JOG_G 9.8f           /* m/s² */
#define JOG_PULO 4.0f        /* m/s: sobe ~0,82 m */
#define JOG_DT (1.0f / 60.0f)
#define JOG_FOLGA 0.0001f    /* 0,1 mm: encostar não é colidir */
#define JOG_CAIXAS_MAX 72

/* MJ5: rampa != 0 faz da caixa uma cunha: o topo sobe de min[1] (o lado baixo) a max[1] (o lado alto) no sentido
 * JOG_RAMPA_*; o jogador sobe e desce andando (jogador.c). O resto (a câmera, a física, a luz) a vê como a caixa inteira. */
#define JOG_RAMPA_PASSO 0.1f /* MJ5: o quanto um quadro sobe ou desce na rampa */
enum { JOG_RAMPA_NADA, JOG_RAMPA_MAIS_X, JOG_RAMPA_MENOS_X, JOG_RAMPA_MAIS_Z, JOG_RAMPA_MENOS_Z };
typedef struct {
    float min[3], max[3];
    int rampa;
} Caixa;

typedef struct {
    float x, y, z, vy;
    int no_chao;
    /* AQ10 (17/11/2026): na água (os pés abaixo da superfície), submerso (a cabeça abaixo) e o fôlego (1 = cheio, 0 =
     * afogando) */
    int na_agua, submerso;
    float folego;
} Jogador;
/* AQ10: a água do jogador (o mar, mundo.c): a superfície (y, com a onda) em (x, z), ou JOG_SEM_AGUA ali; NULL = sem
 * água (o padrão: o JOGADORTEST e a conta do gate não mudam). Na água: o passo fica mais lento pela fundura (até a
 * metade), o empuxo cresce com o quanto o corpo afundou (empata com a gravidade a JOG_BOIA: a cabeça fora, subindo e
 * descendo com a onda) até 1,6 G, a resistência freia a subida e a descida (3 por segundo); na água funda o botão de
 * pular mergulha (1,5 G para baixo, até o fundo) e, solto, o empuxo traz de volta; com a cabeça embaixo o fôlego cai em
 * JOG_FOLEGO_S segundos e volta em 3 s fora d'água. */
#define JOG_SEM_AGUA (-1.0e30f)
#define JOG_BOIA 1.3f
#define JOG_FOLEGO_S 15.0f
extern float (*g_JogadorAgua)(float x, float z);

/* A velocidade do jogador em m/s (DT-193, ps2.velocidade): JOG_VELOCIDADE no começo (o JOGADORTEST e o gate contam com
 * ela); de 0 a JOG_CORRER (o dobro: o correr puro da mistura de animações). Acima do andar, a mistura leva ao "correr". */
#define JOG_CORRER (2.0f * JOG_VELOCIDADE)
extern float g_JogadorVelocidade;
/* Troca a velocidade (presa entre 0 e JOG_CORRER; v < 0 só lê) e devolve a que ficou. */
float Jogador_Velocidade(float v);

/* R3 (10/11, o retorno do Antigravity reescrito pelo Claude Code, regra 18): o degrau subido andando. O jogador no chão que
 * bate numa caixa cujo topo está até g_JogadorDegrau acima dos pés, e que cabe em cima dela (nenhuma caixa no corpo com os
 * pés no topo), sobe para o topo em vez de parar na face. 0 = desligado (o padrão: o JOGADORTEST e a conta do gate não
 * mudam); até JOG_DEGRAU_MAX. */
#define JOG_DEGRAU_MAX 0.5f
extern float g_JogadorDegrau;
/* Troca a altura do degrau (presa entre 0 e JOG_DEGRAU_MAX; d < 0 só lê) e devolve a que ficou. */
float Jogador_Degrau(float d);

/* CP1 (03/12/2026): a gravidade (m/s²), o pulo (m/s) e o fôlego (s) que valem agora: JOG_G, JOG_PULO e JOG_FOLEGO_S no
 * começo; o bloco dos parâmetros do projeto (param_ia.h) troca na entrada de cada sala. */
extern float g_JogadorGravidade, g_JogadorPulo, g_JogadorFolego;
/* Lê o bloco do parametros.json ("PRM1" em float; falso se não for um, e nada muda). */
int Jogador_ParamBloco(const unsigned char *b, unsigned int n);
/* Põe os valores da sala (o nome; sem tabela dela, os globais) na física e no jogador: a gravidade (id 1), o degrau (3),
 * o pulo (5), a velocidade (7) e o fôlego (8). Sem bloco lido, não mexe em nada (o ps2.velocidade do Lua segue valendo). */
void Jogador_ParamSala(const char *sala);
/* PARAMTEST: a leitura do bloco e a troca por sala (1 = passou; msg diz o que viu) */
int Jogador_ParamTeste(char *msg, int max);
/* DEGRAUTEST: uma escada de 3 degraus de 0,3 m subida andando com o degrau de 0,35 m (o jogador chega no alto, sem pular);
 * a mesma escada parada na face com o degrau desligado e com o de 0,2 m; e um teto baixo em cima do 2º degrau que recusa a
 * subida. 1 = certo. */
int Jogador_TesteDegrau(char *msg, int max);
/* QUINATEST (F22): o círculo contorna a quina de uma caixa, desliza na parede andando na diagonal e, com o centro dentro
 * da caixa, sai pelo lado de menor penetração. */
int Jogador_TesteQuina(char *msg, int max);
/* RAMPATEST (MJ5): a rampa de 4 m que sobe 2 m até um patamar: subida andando sem o degrau, a descida sem sair do chão e
 * a lateral da rampa (1,5 m de altura ali) que barra */
int Jogador_TesteRampa(char *msg, int max);
/* AGUAJOGTEST (AQ10): num mar de 4 m de fundo o jogador boia com os pés a JOG_BOIA da superfície subindo e descendo com a
 * onda, mergulha até o fundo segurando o botão, volta sozinho ao soltar, o fôlego acaba em 15 s embaixo e na água rasa
 * anda mais devagar. 1 = certo. */
int Jogador_TesteAgua(char *msg, int max);

void Jogador_Iniciar(Jogador *j, float x, float y, float z);
/* Um quadro: dx, dz em -1..1 (a direção no mundo, já girada pela câmera), pular = 1 para pular. */
void Jogador_Passo(Jogador *j, const Caixa *caixas, int n, float dx, float dz, int pular);
/* O chão fora das caixas: NULL = y = 0 (o padrão, o das regras acima); com terreno, a altura dele em (x, z). */
extern float (*g_JogadorChao)(float x, float z);

#endif
