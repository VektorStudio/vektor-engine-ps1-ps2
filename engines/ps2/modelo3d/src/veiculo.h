/*
 * MV1 (28/11/2026, o bloco MV da fila): o veículo do PS2, só a lógica (a prova desenha caixas). A conta é a do carro do
 * PS1 (o KC1), agora em 3D e em float: um corpo rígido (a posição, a orientação, a velocidade e o giro) apoiado em 4
 * rodas, cada uma um raio do ponto de montagem para baixo (pelo "para cima" do carro) até o chão.
 *  - A mola e o amortecedor: F = k·x + c·(dx/dt), nunca puxando; no fim do curso, o batente (10 vezes a mola).
 *  - O pneu: a força do lado sai do ângulo de deriva pela tabela do pneu (8 pontos de 0 a 16 graus, a fração do atrito
 *    de pico) vezes o atrito vezes a carga na roda; a da frente é a tração e o freio. As duas juntas ficam dentro do
 *    círculo de atrito (mu·carga); passou, escorrega.
 *  - O motor e o câmbio: a curva de torque (8 pontos de 0 ao rpm máximo, a fração do torque máximo), as marchas, o
 *    diferencial, o raio da roda e a eficiência; a troca automática pela rotação. A tração vai às rodas de trás.
 *  - O freio nas 4 (a parte da frente pela divisão), o freio de mão nas de trás: travadas, o pneu desliza com o atrito de
 *    deslize nas duas direções.
 *  - O ar (F = c·v²) e o rolamento.
 *  - A batida (MV1b): os 8 cantos da caixa do corpo contra o chão e as caixas do mundo, pelo impulso de corpo rígido
 *    (a restituição e o atrito de deslize); é o que deixa o carro capotar e ficar de teto no chão. O dano soma o impulso
 *    de cada batida acima do limiar. Tombado (meio segundo de teto para baixo com as rodas no ar), o jogo desvira.
 * Os números do carro (a massa, as medidas, a mola, a tabela do pneu, o torque) são do jogo, não da engine: a engine
 * não traz carro nenhum (a documentação de veículos, o capítulo 18, ainda não veio; regra 3). Os autotestes usam um
 * conjunto de teste e conferem as leis: a parada no limite do pneu em v²/(2·mu·g), a curva no máximo mu·g, a força do
 * motor pela conta, o peso nas molas igual a m·g.
 * Determinístico (a mesma entrada dá o mesmo carro), passo fixo de 1/60 s em 2 subpassos. Sem malloc nem double.
 * Custo: por carro e por quadro, 2 subpassos de 4 rodas (cerca de 300 operações de float, 4 atan2f e 8 sqrtf) e 4
 * perguntas da altura do chão; nada no pacote do quadro nem na VRAM.
 */
#ifndef PS2_VEICULO_H
#define PS2_VEICULO_H

#define VEICULO_RODAS 4      /* 0 frente esquerda, 1 frente direita, 2 trás esquerda, 3 trás direita */
#define VEICULO_PNEU_PONTOS 8 /* a tabela do pneu: 8 pontos iguais de 0 a 16 graus de deriva */
#define VEICULO_TORQUE_PONTOS 8
#define VEICULO_MARCHAS 6
#define VEICULO_G 9.81f      /* m/s² */

typedef struct {
    float massa;                    /* kg */
    float comprimento, largura, altura; /* m, a caixa do corpo (a inércia sai dela, como de uma caixa cheia) */
    float eixo_frente, eixo_tras;   /* m do centro de massa até cada eixo (para a frente, para trás) */
    float bitola;                   /* m entre as rodas da esquerda e da direita */
    float montagem;                 /* m do centro de massa até o ponto de montagem da roda, para baixo */
    float raio_roda;                /* m */
    float mola;                     /* N/m em cada roda */
    float amortecedor;              /* N·s/m em cada roda */
    float curso;                    /* m, o quanto a mola encolhe até o batente */
    float atrito;                   /* o atrito de pico do pneu com o chão (mu) */
    float atrito_deslize;           /* o atrito com a roda travada ou derrapando de lado */
    float pneu[VEICULO_PNEU_PONTOS]; /* a fração do atrito na força do lado, por ângulo de deriva (0 a 16 graus, 8 pontos iguais) */
    float torque_max;               /* N·m no pico da curva */
    float torque[VEICULO_TORQUE_PONTOS]; /* a fração do torque máximo de 0 ao rpm_max (8 pontos iguais) */
    float rpm_lenta, rpm_max, rpm_sobe, rpm_desce;
    int marchas;                    /* 1 a VEICULO_MARCHAS */
    float relacao[VEICULO_MARCHAS]; /* a relação de cada marcha (a 1ª a maior) */
    float relacao_re;
    float diferencial, eficiencia;  /* a relação final e a fração da força que chega à roda */
    float freio_max;                /* N de freio no total, com o pedal todo */
    float freio_frente;             /* a fração do freio na frente (0 a 1) */
    float volante_max;              /* rad, o ângulo máximo das rodas da frente */
    float arrasto;                  /* N por (m/s)² */
    float rolamento;                /* N, contra o movimento */
    /* a batida (MV1b): a caixa do corpo vai do ponto de montagem das rodas para cima (a altura), do tamanho do carro */
    float restituicao;              /* 0 a 1: quanto da velocidade de encontro volta na batida */
    float dano_limiar;              /* N·s: a batida abaixo disto não estraga */
    float dano_total;               /* N·s acima do limiar, somados, até o carro ficar todo estragado (dano 1) */
} VeiculoParams;

/* Uma caixa do mundo (a parede, o poste, o outro carro parado), alinhada aos eixos, em metros. */
typedef struct {
    float min[3], max[3];
} VeiculoCaixa;

/* Onde o carro anda: a altura do chão (nula = o plano y = 0) e as caixas em que ele bate. */
typedef struct {
    float (*chao)(float x, float z, void *u);
    void *u;
    const VeiculoCaixa *caixas;
    int n;
} VeiculoMundo;

typedef struct {
    float acelerador, freio;        /* 0 a 1 */
    float volante;                  /* -1 (esquerda) a 1 (direita) */
    int freio_mao, re;              /* 1 = puxado; 1 = a ré engatada */
} VeiculoControle;

typedef struct {
    float pos[3];                   /* o centro de massa, m */
    float rot[9];                   /* as colunas: o lado (direita), o para cima e a frente do carro, no mundo */
    float vel[3], giro[3];          /* m/s e rad/s, no mundo */
    float comp[VEICULO_RODAS];      /* o quanto cada mola está encolhida (m; 0 = a roda no ar) */
    float carga[VEICULO_RODAS];     /* N, a força da mola em cada roda no último subpasso */
    int no_chao[VEICULO_RODAS];
    int marcha;                     /* 0 = a 1ª */
    float rpm;
    float acel_lado, acel_frente;   /* m/s² no corpo do carro, a média do último quadro (o HUD e os testes) */
    int escorregando;               /* 1 = alguma roda passou do círculo de atrito no último quadro */
    float inercia[3];               /* kg·m², a diagonal no corpo (lado, cima, frente) */
    float impulso;                  /* N·s, a maior batida (a soma dos cantos num subpasso) do último quadro */
    float dano;                     /* 0 a 1 */
    int quadros_tombado;            /* quadros seguidos com o teto para baixo de lado e as rodas no ar */
    int tombado;                    /* 1 = meio segundo assim: o jogo pode desvirar */
} Veiculo;

/* O carro parado, de pé, com o centro de massa em (x, y, z) e virado para o rumo (rad; 0 = para +z, + = para a direita). */
void Veiculo_Iniciar(Veiculo *v, const VeiculoParams *p, float x, float y, float z, float rumo);
/* Um quadro (1/60 s, em 2 subpassos). m: o chão e as caixas (nulo = o plano y = 0, sem caixas). */
void Veiculo_Passo(Veiculo *v, const VeiculoParams *p, const VeiculoControle *c, const VeiculoMundo *m);
/* Põe o carro tombado de pé no mesmo lugar e no mesmo rumo, parado, logo acima do chão (o dano fica). */
void Veiculo_Desvirar(Veiculo *v, const VeiculoParams *p, const VeiculoMundo *m);
/* A velocidade para a frente (m/s, + = para a frente) e o rumo (rad) do carro. */
float Veiculo_Velocidade(const Veiculo *v);
float Veiculo_Rumo(const Veiculo *v);
/* VEICULOTEST: o peso nas molas, a parada no limite do pneu, a curva, a força do motor, o freio de mão e a repetição. */
int Veiculo_Teste(char *msg, int max);
/* VEICULOBATIDA (MV1b): a batida na parede (o impulso é a conta do momento, o dano acima do limiar), capotar com o giro
 * forte e não com o fraco, o carro de teto no chão (tombado) e o desvirar. */
int Veiculo_TesteBatida(char *msg, int max);

/* ------------------------------------------------------------------ MV2: entrar, dirigir e a câmera que segue
 * A porta do motorista fica do lado esquerdo, no meio do carro, VEICULO_PORTA_FORA para fora da lataria. Só se entra perto
 * dela (VEICULO_PORTA_RAIO) com o carro quase parado (VEICULO_ENTRA_VEL); são escolhas de jogo, ajustáveis, não física.
 * O controle (o DualShock 2 pelo controle.c): R2 acelera e L2 freia pela pressão; L2 com o carro parado engata a ré e
 * vira o acelerador dela; R1 puxa o freio de mão; o analógico esquerdo vira o volante. A câmera usa a que segue
 * (Camera_Calcular) com o carro como alvo e o yaw atrás dele, que alcança o rumo pela fração VEICULO_CAMERA_SEGUE por quadro. */
#include "controle.h"
#define VEICULO_PORTA_RAIO 1.2f   /* m da porta */
#define VEICULO_PORTA_FORA 0.6f   /* m para fora da lataria */
#define VEICULO_ENTRA_VEL 1.0f    /* m/s */
#define VEICULO_CAMERA_SEGUE 0.08f
/* A porta do motorista (x, y, z): o y é o do centro de massa. */
void Veiculo_Porta(const Veiculo *v, const VeiculoParams *p, float *porta);
/* 1 = o jogador em j (os pés) pode entrar. */
int Veiculo_PodeEntrar(const Veiculo *v, const VeiculoParams *p, const float *j);
/* Onde o jogador sai: a porta, no chão (m nulo = o plano y = 0). */
void Veiculo_Saida(const Veiculo *v, const VeiculoParams *p, const VeiculoMundo *m, float *j);
/* O controle do quadro a partir do DualShock (o v diz se o carro está parado, para a ré). */
void Veiculo_DoControle(const Veiculo *v, const ControleEstado *e, VeiculoControle *c);
/* O yaw da câmera que segue, no próximo quadro (na convenção do Camera_Calcular: ela olha para -sen, -cos do yaw). */
float Veiculo_CameraYaw(const Veiculo *v, float yaw_antes);
/* VEICULOENTRA: a porta e a distância, a saída fora da lataria e no chão, o controle (acelerar, a ré, o volante, o freio
 * de mão) e a câmera que acaba atrás do carro depois da curva. */
int Veiculo_TesteEntra(char *msg, int max);

#endif
