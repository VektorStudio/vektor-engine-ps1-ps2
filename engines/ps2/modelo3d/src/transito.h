/*
 * MV4 (28/11/2026, o bloco MV da fila): o trânsito do PS2, só a lógica. Os carros da IA andam pelas faixas da malha de
 * ruas do Studio (o arquivo RUA1 do Ps2Malha, MV3: as faixas já deslocadas, o comprimento e as ligações prontos; o console
 * não monta nada). Cada carro é um ponto numa faixa (a faixa, os metros andados e a velocidade), sem o corpo rígido do
 * veiculo.c (o carro do jogador é o veículo; os da IA são baratos).
 *  - A distância do da frente pelo IDM, o Intelligent Driver Model (Treiber, Hennecke e Helbing, "Congested traffic states
 *    in empirical observations and microscopic simulations", Phys. Rev. E 62, 2000):
 *    a = a_max·[1 − (v/v0)^4 − (s_quer/s)²], s_quer = s0 + v·T + v·Δv/(2·√(a_max·b)). O da frente é o carro na mesma faixa ou na
 *    próxima que ele vai pegar; o sinal fechado é um carro parado na linha.
 *  - O semáforo: 2 fases (as do Ps2Malha), o verde e o amarelo de cada uma; no amarelo, para quem ainda consegue frear com
 *    o b; quem não consegue, passa.
 *  - Na ponta da faixa, ele pega uma das ligações (sorteada, determinística) e entra nela pela curva: o salto entre o fim
 *    de uma faixa e o começo da outra some em TRANSITO_CURVA metros.
 * Os números do motorista (a_max, b, T, s0) e o carro (o comprimento) são do jogo (TransitoParams); os testes usam os do
 * artigo do IDM. Vagas fixas (TRANSITO_MAX), sem malloc nem double; passo fixo de 1/60 s.
 */
#ifndef PS2_TRANSITO_H
#define PS2_TRANSITO_H

#define TRANSITO_MAX 32
#define TRANSITO_CURVA 6.0f /* m: onde a curva de uma faixa para a outra se desfaz (visual) */

/* As tabelas do arquivo RUA1 (o Ps2Malha.Gravar), lidas no lugar. */
typedef struct {
    float x, z;
    short sinal; /* -1 = sem */
    unsigned short cruzamento; /* 1 = 3 ruas ou mais: sem semáforo, um carro por vez (MV4b) */
} RuaNo;
typedef struct {
    unsigned short de, para;
    float ix, iz, fx, fz, vel, comprimento;
    unsigned short rua, trecho, fase, primeira, quantas, pad;
} RuaFaixa;
typedef struct {
    unsigned short no, pad;
    float verde, amarelo; /* s */
} RuaSinal;

typedef struct {
    float a_max, b;     /* m/s²: a aceleração e a freada confortável */
    float T, s0;        /* s e m: o tempo até o da frente e a distância parada */
    float comprimento;  /* m, o carro */
    float largura;      /* m, o carro (o obstáculo que pega a faixa) */
    float fator_min;    /* os motoristas que nascem querem de fator_min a 1 da velocidade da rua */
} TransitoParams;

typedef struct {
    int ativo;
    int faixa, prox;    /* a faixa de agora e a próxima */
    float s, v;         /* m andados na faixa e m/s */
    float fator;        /* o motorista: a fração da velocidade da rua que ele quer */
    float desvio[2];    /* o salto da curva que ainda falta desfazer (x, z) */
    float base, curva;  /* o desvio some de s = base até base + curva */
    float trav[4], trav_l; /* a travessia do cruzamento (MV8): s < 0 na faixa nova anda na Bézier do fim da outra (trav[0..1])
                            * pelo canto (trav[2..3]) até o começo desta, de trav_l metros */
    int reserva;        /* o cruzamento que ele está passando (-1 = nenhum) */
    int espera, espera_no; /* os quadros esperando a vez no cruzamento espera_no (-1 = não espera): vai quem espera há mais */
    int troca;          /* a faixa ao lado para onde ele vai desviar no quadro (-1 = fica) */
    float x, z, rumo;   /* onde ele está (rumo: 0 = para +z, + = para a direita) */
} TransitoCarro;

/* Lê a malha (o RUA1 inteiro, alinhado a 4; fica apontado, não copiado). 1 = certo. Tira todos os carros. */
int Transito_Malha(const void *dados, int tamanho);
void Transito_Params(const TransitoParams *p);
/* Põe um carro na faixa, a s metros do começo, a v m/s, com o fator do motorista. Devolve a vaga ou -1. */
int Transito_Por(int faixa, float s, float v, float fator);
void Transito_Tirar(int i);
/* Um quadro (1/60 s). */
void Transito_Passo(void);
const TransitoCarro *Transito_Carro(int i);
const RuaFaixa *Transito_Faixa(int i);
int Transito_Faixas(void);
/* O semáforo da faixa no fim dela: 0 = verde (ou sem semáforo), 1 = amarelo, 2 = vermelho. */
int Transito_Luz(int faixa);
/* TRANSITOTEST: o da frente pelo IDM (chega à distância de equilíbrio e nunca abaixo de s0), o vermelho (para antes da
 * linha e sai no verde) e a curva sem salto. */
int Transito_Teste(char *msg, int max);

/* MV4b:
 *  - o cruzamento sem semáforo: quem chega perto (o que precisa para frear, mais s0 e 5 m) pega o cruzamento; os outros
 *    param na linha até ele passar (o carro inteiro e s0 depois do nó). Um por vez, na ordem das vagas.
 *  - os obstáculos (círculos x, z e raio: a caixa parada, o carro do jogador): na faixa, é um carro parado; perto, o carro
 *    passa para a faixa ao lado do mesmo trecho, se ela estiver livre e houver distância dos carros dela, e desfaz o
 *    salto em TRANSITO_TROCA metros; sem faixa livre, para atrás.
 *  - em volta do jogador: some quem passa de raio_some; nasce (parado, de fator_min a 1) quem cai entre raio_nasce e
 *    raio_some e fora da vista (mais de 60 graus da frente da câmera), longe dos carros da faixa. */
#define TRANSITO_TROCA 15.0f
/* xzr: n obstáculos de 3 floats (x, z, raio); fica apontado. */
void Transito_Obstaculos(const float *xzr, int n);
/* j: o jogador (x, z); olhar: a frente da câmera no chão (x, z, comprimento 1). Até 8 tentativas de nascer por chamada. */
void Transito_Povoar(const float *j, const float *olhar, float raio_nasce, float raio_some, int quantos);
int Transito_Ativos(void);
/* TRANSITOCRUZA: dois carros no cruzamento sem semáforo (nunca os dois dentro, os dois passam), o desvio do obstáculo
 * pela faixa ao lado, a parada atrás dele na rua de uma faixa e o nascer e sumir em volta do jogador. */
int Transito_TesteCruza(char *msg, int max);

/* MV7: a população pelo orçamento. As zonas do jogo (retângulos no chão, a primeira que contém o ponto vale) dizem
 * quantos carros e quantas pessoas cada hora do dia quer; a vaga é fixa (TRANSITO_MAX carros; as pessoas esperam a
 * multidão do U2). O Transito_Povoar enche até o orçamento e, se o orçamento cai, tira um carro por chamada, o mais longe
 * dos que estão fora da vista (nunca na frente da câmera). As faixas de distância do U1 entram com ele. */
typedef struct {
    float min[2], max[2];          /* x, z */
    unsigned char carros[24], pessoas[24];
} TransitoZona;
/* fica apontado */
void Transito_Zonas(const TransitoZona *z, int n);
/* Os carros que o ponto quer na hora (0 a 23; capado em TRANSITO_MAX); pessoas (pode ser nulo): as pessoas. Fora das
 * zonas, 0. */
int Transito_Orcamento(float x, float z, int hora, int *pessoas);
/* Os cpu_ticks do EE do último Transito_Passo (0 no PC). */
unsigned int Transito_Ticks(void);
/* TRANSITOORC: o orçamento pela zona e pela hora, o povoar que enche e esvazia fora da vista e o EE do passo com 32. */
int Transito_TesteOrcamento(char *msg, int max);

#endif
