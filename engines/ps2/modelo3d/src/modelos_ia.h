/*
 * Os objetos da Produção IA no jogo de PS2: a tabela vem de src/modelos_ia.c, que o Studio/ps1cli gera a cada build
 * (Ps2Projeto.GerarModelos) a partir de assets/ia/<objeto>/. Cada modelo é uma lista de triângulos soltos (3 vértices
 * por triângulo), em metros, Y para cima, com a cor de cada vértice (0..1) e, se tiver textura, o S,T de cada vértice
 * e a textura de 8 bits (256 cores) ou de 4 bits (16 cores, PSMT4: metade da VRAM) com a paleta.
 */
#ifndef PS2_MODELOS_IA_H
#define PS2_MODELOS_IA_H

#define MODELOS_MAX_VERTS 30000 /* soma de todos os modelos (o Ps2Projeto.MaxVertsModelos do Studio); ~80 bytes por vértice na RAM */
#ifndef MODELOS_MAX
#define MODELOS_MAX 64 /* objetos no jogo (o Ps2Projeto.MaxModelos do Studio; o "modelosMax" do projeto muda: o MODELOS do make, HE2) */
#endif

typedef struct {
    const char *nome;
    int verts;                  /* múltiplo de 3 */
    const float *pos;           /* x, y, z por vértice */
    const float *cor;           /* r, g, b por vértice (1 = a cor da textura sem mudar) */
    const float *st;            /* s, t por vértice, em repetições da textura (o GS repete); 0 = sem textura */
    int tex_lado;               /* lado da textura (potência de 2, de 8 a 256); 0 = sem textura */
    const unsigned char *tex;   /* os índices da paleta, linha a linha de cima para baixo: 8 bits = 1 byte por pixel; 4 bits
                                 * = 2 pixels por byte (o da esquerda nos 4 bits de baixo, como o GS lê o PSMT4) */
    const unsigned int *clut;   /* as cores (R | G<<8 | B<<16 | A<<24, A = 0x80): 256 já na ordem CSM1 do GS (8 bits) ou 16
                                 * em ordem (4 bits) */
    int tex_bits;               /* 4 ou 8 (0 = 8: as tabelas sem o campo) */
} Ps2ModeloIa;

/* As caixas de colisão de um modelo (DT-112), pelo nome: as paredes de uma planta baixa (o colisao.json que a aba
 * 🧱 Modelagem 3D grava junto), que colidem uma a uma no lugar da caixa do objeto inteiro (que viraria um bloco maciço).
 * x0, y0, z0, x1, y1, z1 por caixa, no espaço do modelo (o mesmo do pos). Vêm do src/colisoes_ia.c (embutido nos dois
 * builds: são poucos bytes). */
typedef struct {
    const char *nome;
    int n;
    const float *caixas;
    const unsigned char *rampas; /* MJ5c: o sentido JOG_RAMPA_* de cada caixa no espaço do modelo (0 = caixa comum; nulo = nenhuma) */
} Ps2ColisaoIa;

extern const Ps2ColisaoIa g_ColisoesIa[];
extern const int g_ColisoesIaCount;

/* A oclusão de ambiente e o rebote de cor (item 52a): calculados no PC no build (Ps2Oclusao) para cada objeto posto em
 * cada sala, também no src/colisoes_ia.c. Na montagem da sala o mundo.c acha o objeto (a sala, o modelo e o lugar, com
 * folga de 1 cm) e multiplica as cores dos vértices dele uma vez: cor * fator / 128. Os fatores vêm em corridas: pares
 * (quantos vértices sem mudança, quantos com fator; 0 a 255 cada) seguidos dos R, G, B dos com fator. Símbolos fracos:
 * o projeto gerado por um Studio antigo, sem a tabela, só fica sem a oclusão. */
typedef struct {
    const char *sala;
    const char *modelo;
    float x, y, z, giro, escala;
    int verts;                  /* os vértices do modelo (o do jogo tem de ser igual) */
    int bytes;                  /* o tamanho das corridas */
    const unsigned char *corridas;
    /* MJ6 (27/11/2026): a luz assada (luz_assada.h) já feita no PC para a versão da sala em que o objeto entrou: a cor
     * final de cada vértice (R, G, B; 128 = 1,0; verts x 3 bytes) e a chave das lâmpadas, das caixas e dos objetos com
     * que o PC fez a conta (LuzAssada_Chave + a assinatura dos achados). O mundo.c copia no lugar do LuzAssada_Pintar só
     * com a mesma chave na montagem; senão pinta como antes. luz = 0: sem. */
    unsigned int luz_chave;
    const unsigned char *luz;
    /* F54 (07/12/2026): o lightmap das lâmpadas (Ps2LuzMapa): o lado (16 a 128, potência de 2; 0 = sem), os texels (lado x
     * lado, a luz em 128 = 1,0) e o S/T de cada vértice (0..1, verts x 2). Com ele, a luz acima não tem as lâmpadas: o
     * mundo.c põe o mapa no atlas da sala e desenha o 2º passe. */
    int lm_lado;
    const unsigned char *lm_tex;
    const float *lm_st;
} Ps2OclusaoIa;

extern const Ps2OclusaoIa g_OclusoesIa[] __attribute__((weak));
extern const int g_OclusoesIaCount __attribute__((weak));

extern const Ps2ModeloIa g_ModelosIa[]; /* os embutidos no ELF (src/modelos_ia.c) */
extern const int g_ModelosIaCount;
extern const Ps2ModeloIa *g_Modelos;    /* os que o jogo usa: os embutidos ou os do pacote do disco (pacote.c) */
extern int g_ModelosCount;

#endif
