/*
 * KC1 (21/11/2026, o kit de corrida, docs/PROJETO_KITS_DE_GENERO_2026-11-21.md): a física do carro do PS1, em inteiros.
 * O modelo de um eixo na frente e um atrás (o "modelo de bicicleta" dos jogos de corrida): o pneu agarra pelo ângulo
 * entre para onde a roda aponta e para onde ela anda e escorrega quando passa do limite (a aderência vezes o peso em cima
 * do eixo); a tração atrás, o freio nos dois eixos, o arrasto do ar e o atrito de rolamento. A derrapagem e o
 * subesterço saem sozinhos dos números do carro. Determinístico (o replay da fita vale para a corrida).
 * As unidades: mm, mm/s, N, kg; os ângulos do pneu em radianos Q12 (4096 = 1 rad); o rumo como o resto da engine
 * (4096 = uma volta; a frente é (sen, cos)); a posição em unidades do mundo (1024 = 1 m). Passo fixo de 1/60 s.
 */
#ifndef CARRO_H
#define CARRO_H

#include <stdint.h>

typedef struct {
    int32_t massa;        /* kg */
    int32_t inercia;      /* kg·m² (giro em volta do centro de massa) */
    int32_t cg_frente;    /* mm do centro de massa ao eixo da frente */
    int32_t cg_tras;      /* mm do centro de massa ao eixo de trás */
    int32_t rigidez_f;    /* N por radiano de deriva do eixo da frente */
    int32_t rigidez_t;    /* N por radiano de deriva do eixo de trás */
    int32_t aderencia;    /* o atrito do pneu, Q12 (4096 = 1,0) */
    int32_t tracao_max;   /* N na roda com o acelerador todo */
    int32_t freio_max;    /* N com o freio todo (60% na frente) */
    int32_t arrasto;      /* N por (m/s)², Q12 */
    int32_t rolamento;    /* N, o atrito de rolamento */
    int32_t volante_max;  /* o ângulo máximo da roda da frente, radianos Q12 */
    /* o motor e o câmbio (KC1, 21/11): sem marchas (0), a tração é a tracao_max de sempre */
    int32_t marchas;          /* 0 a 6 */
    int32_t relacao[6];       /* rpm do motor por m/s em cada marcha (a 1ª, a mais curta, é a maior) */
    int32_t rpm_lenta, rpm_max, rpm_sobe, rpm_desce; /* a troca automática: sobe e desce nestas rotações */
    int32_t torque[8];        /* a curva de torque, Q12 (4096 = o pico), em 8 pontos de 0 ao rpm_max */
    /* a suspensão (KC1, 28/11): 0 = o padrão (60 N/mm, 120 mm de curso, o centro de massa a 500 mm, a bitola de 1.500 mm) */
    int32_t mola;             /* N/mm em cada roda */
    int32_t curso;            /* mm, o quanto a roda sobe até bater */
    int32_t altura_cg;        /* mm do chão ao centro de massa (a transferência de peso na freada e na curva) */
    int32_t bitola;           /* mm entre as rodas da esquerda e da direita */
} CarroParams;

typedef struct {
    int32_t x, z;              /* unidades do mundo */
    int32_t rumo;              /* 4096 = uma volta */
    int32_t v_frente, v_lado;  /* mm/s no corpo do carro (o lado: + para a direita) */
    int32_t giro;              /* mrad/s (+ = para a direita) */
    int32_t resto_rumo, resto_x, resto_z; /* as frações guardadas entre os passos (nada se perde no inteiro) */
    int32_t acel_lado;         /* mm/s² da última passada (para o HUD e o teste) */
    uint8_t escorregando;      /* 1 = algum eixo passou do limite do pneu */
    uint8_t marcha;            /* 0 = a 1ª (com o câmbio) */
    int32_t rpm;               /* a rotação do motor (o conta-giros e o tom do som do motor) */
    int32_t acel_frente;       /* mm/s² da última passada (+ = acelerando): a transferência de peso da suspensão */
} Carro;

/* A suspensão das 4 rodas para o desenho (KC1, 28/11): as rodas 0 frente esquerda, 1 frente direita, 2 trás esquerda,
 * 3 trás direita. comp = o quanto cada mola está apertada (mm, de 0 ao curso); arfagem e rolagem do corpo em radianos
 * Q12 (+ = o nariz desce; + = o lado direito desce); altura = o meio das 4 rodas no chão (mm, para cima +). */
typedef struct {
    int32_t comp[4];
    int32_t arfagem, rolagem, altura;
} CarroSuspensao;

/* Seno e cosseno em Q12 de um ângulo de 4096 por volta (aproximação em inteiros, erro < 0,2%; roda no PC e no PS1). */
int32_t Carro_Sen(int32_t ang);
int32_t Carro_Cos(int32_t ang);

/* Um passo de 1/60 s. acelerador e freio de 0 a 4096; volante de -4096 (esquerda) a 4096 (direita). */
void Carro_Passo(Carro *c, const CarroParams *p, int32_t acelerador, int32_t freio, int32_t volante);

/* KC1: o autoteste (acelera, freia, faz a curva, passa do limite, repete igual). 1 = passou. */
int Carro_Teste(char *msg, int max);
/* Onde fica cada roda no mundo (unidades), na ordem do CarroSuspensao: para o jogo perguntar a altura do chão em cada uma. */
void Carro_Rodas(const Carro *c, const CarroParams *p, int32_t wx[4], int32_t wz[4]);
/* A suspensão: o peso em cada roda (o estático e a transferência pela acel_frente e pela acel_lado) e o chão debaixo de
 * cada uma (chao[i] em mm, para cima +) dão a compressão das molas, a arfagem e a rolagem do corpo. */
void Carro_Suspensao(const Carro *c, const CarroParams *p, const int32_t chao[4], CarroSuspensao *s);
/* KC1: o autoteste da suspensão (parado, freando, na curva, com um degrau debaixo de uma roda). 1 = passou. */
int Carro_SuspensaoTeste(char *msg, int max);

#endif
