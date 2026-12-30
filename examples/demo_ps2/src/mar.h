/*
 * A água do mar e da praia (bloco AQ, 17/11/2026; a análise em docs/pesquisas/2026-11-16_agua_praia_ps1_ps2.md). O jeito
 * simples, como o fogo do Doom: uma textura de 64 x 64 refeita a cada quadro no EE a partir de
 *   - a grade de dois buffers da equação da onda: novo = (soma dos 4 vizinhos >> 1) - antigo, menos novo >> 5 (o
 *     amortecimento); os pingos sorteados e o que cai na água (Mar_Jogar) abrem os anéis;
 *   - o ruído lento das manchas (a "massa" da espuma): duas grades de chaves (8 x 8 e 16 x 16) que trocam de chave a
 *     cada ~1 s e ~0,5 s, com a curva suave entre a chave velha e a nova.
 * A soma vira a cor pela paleta: o azul do vale, o claro da crista e a espuma (#bec0b1, medida nos GIFs do usuário), a
 * borda da espuma no xadrez de Bayer 4 x 4. O limiar da espuma sai do histograma do quadro para ela cobrir ~25% (a média
 * medida nos GIFs). A grade emenda nas 4 bordas (os vizinhos dão a volta): a textura repete no mundo (texel = 1 m) e
 * desliza com a correnteza (o deslocamento só muda onde se lê a grade).
 * O desenho (mundo.c): uma malha plana no nível da água, a cor do vértice pela profundidade (o raso transparente
 * mostrando o terreno, o fundo mais escuro), a textura multiplicada por ela.
 * No Lua: ps2.mar(x, z, largura, profundidade, nivel [, correnteza_x, correnteza_z]) e ps2.mar_jogar(x, z, forca).
 */
#ifndef PS2_MAR_H
#define PS2_MAR_H

#include <tamtypes.h>

#define MAR_LADO 64       /* a textura e a grade da onda */
#define MAR_TEXEL_M 0.25f /* metros por texel no mundo (a textura repete a cada 16 m; com 1 m o texel virava um quadrado
                           * enorme perto da câmera, e o pontilhado dos GIFs é fino) */
#define MAR_ESPUMA_ALVO 25 /* % da água coberta de espuma (a média dos GIFs: 25,4%) */

typedef struct Mar_s {
    short onda[2][MAR_LADO * MAR_LADO]; /* os dois buffers (o atual e o antigo) */
    int atual;
    unsigned char chave8[2][8 * 8], chave16[2][16 * 16]; /* as manchas: a chave velha e a nova */
    unsigned int semente;
    int quadro;
    int desl_x, desl_z;       /* o deslizamento da correnteza, em 1/65536 de texel */
    int corr_x, corr_z;       /* a correnteza: 1/65536 de texel por quadro */
    int pingos;               /* 1 = sorteia pingos (o mar vivo); o teste do anel desliga */
    int espuma_pct10;         /* a espuma do último quadro, em décimos de % */
    int limiar;               /* o limiar do último quadro (0..511) */
} Mar;

void Mar_Iniciar(Mar *m, unsigned int semente);
/* A correnteza em metros por segundo (60 quadros). */
void Mar_Correnteza(Mar *m, float vx, float vz);
/* Um quadro: anda a onda, as manchas e a correnteza e escreve a textura RGBA (64 x 64, 32 bits, o alfa 0x80) em dest. */
void Mar_Passo(Mar *m, u32 *dest);
/* FR1 (20/11/2026): os cpu_ticks de cada passo do Mar_Passo desde a última leitura (a onda, as manchas e a soma, o
 * limiar, a cor), e zera. */
void Mar_PassoTempos(u32 t[4]);
/* Algo cai ou mexe na água no ponto (x, z) do mundo: soma forca (até ~2000) nos 3 x 3 texels dali (o anel). */
void Mar_Jogar(Mar *m, float x, float z, int forca);
/* A onda da grade no ponto (x, z) do mundo, de -1 a 1 (para a física e a altura de quem boia). */
float Mar_Onda(const Mar *m, float x, float z);
/*
 * AQ9: os objetos que boiam. Cada boia é um bloco de lado L (a altura também L) com 4 pontos de apoio nos cantos: em cada
 * um o empuxo cresce com o quanto o canto está abaixo da superfície (com a onda); a soma empata com o peso quando o bloco
 * afunda "densidade" da altura; a diferença entre os cantos inclina o bloco (o giro em X e em Z), a resistência freia a
 * subida e o giro, e a correnteza leva a boia que está na água. A entidade ligada (ent >= 0) anda junto (mundo.c).
 */
#define MAR_BOIAS 16
typedef struct {
    int usado, ent;
    float x, y, z, vy, lado, dens, incl_x, incl_z, vix, viz;
} MarBoia;
int Mar_BoiaCriar(float x, float y, float z, float lado, float dens, int ent);
const MarBoia *Mar_BoiaLer(int id);
void Mar_BoiasLimpar(void);
/* um passo de todas: sup(x, z) = a superfície ali (ou um valor muito baixo sem água); cx, cz = a correnteza em m/s */
void Mar_BoiasPasso(float (*sup)(float, float), float cx, float cz, float dt);
/* BOIATEST: um bloco de 1 m com densidade 0,4 numa onda de 15 cm assenta com 0,4 m abaixo da superfície, sobe e desce com
 * ela e inclina com a onda; o bloco mais denso afunda mais. 1 = certo. */
int Mar_TesteBoia(char *msg, int max);
/*
 * AQ8: as ondas de verdade na malha (a soma de Gerstner). Três ondas de comprimentos 14, 8 e 11 m (amplitudes 20, 10 e 7
 * cm vezes a escala; a malha tem placas de até 2,5 m, a onda mais curta tem de ter mais de 2 placas), em direções diferentes, com a velocidade da água funda (w = raiz(g k)); a crista pontuda pelo
 * deslocamento horizontal (Q = 0,5). O seno por uma tabela de 256 pontos (a FPU do EE não tem o seno). A mesma conta dá a
 * altura para quem boia (mundo.c, MarSuperficie) e para a malha desenhada.
 */
void Mar_Gerstner(float escala, float x, float z, float t, float *dy, float *dx, float *dz);
/* a soma das amplitudes (para a caixa dos blocos) */
float Mar_GerstnerAmplitude(float escala);
/* GERSTNERTEST: em 20 s num ponto a altura média fica em 0, o pico e o vale passam da metade da soma das amplitudes sem
 * passar dela, e o deslocamento de lado (a crista pontuda) anda junto. 1 = certo. */
int Mar_TesteGerstner(char *msg, int max);
/* MARTEST: a espuma cobre 20 a 30% e muda com o tempo (o mar aberto: "muda no lugar"), o anel se espalha, a correnteza
 * desliza a textura, a cor da espuma é a dos GIFs. 1 = certo. */
int Mar_Teste(char *msg, int max);

#endif
