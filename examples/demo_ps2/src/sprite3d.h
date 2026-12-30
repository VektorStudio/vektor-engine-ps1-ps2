/*
 * Os sprites 2D no mundo 3D (item 45c da fila do documento mestre): o desenho plano que sempre olha para a câmera (o
 * billboard, como os inimigos do Doom), com os quadros de uma animação tirados de um atlas.
 *   - O atlas vem do Studio (assets/sprites/<nome>/, os quadros em PNG; Ps2Sprites.Gerar escreve src/sprites_ia.c): uma
 *     textura de 8 bits (PSMT8) quadrada com a paleta na ordem CSM1, em que a cor 0 é a transparente (o alfa 0) e as outras
 *     têm o alfa 0x80; e a tabela dos quadros (o retângulo de cada um em texels).
 *   - Cada sprite tem o ponto do pé no mundo (x, y, z em metros), a altura em metros (a largura segue a proporção do
 *     quadro) e o modo: cilíndrico (gira só em volta do eixo Y: fica em pé mesmo com a câmera olhando de cima) ou esférico
 *     (de frente para a tela).
 *   - O EE faz os 4 cantos no mundo (o lado da câmera vezes a metade da largura, o alto vezes a altura) e os projeta pela
 *     matriz do mundo; o GS desenha uma faixa de 2 triângulos com a textura em perspectiva (S, T e Q), o teste de Z
 *     (GEQUAL, gravando o Z: uma parede na frente esconde o sprite e o sprite esconde o que está atrás) e o teste de alfa
 *     (só o alfa maior que 0 passa; o pixel reprovado não grava a cor nem o Z: o fundo do recorte não tapa nada).
 *   - Um sprite com algum canto fora do volume de recorte (atrás da câmera ou longe da faixa de guarda do GS) não é
 *     desenhado naquele quadro.
 * No Lua: ps2.sprite(atlas, x, y, z [, altura]) devolve o número; ps2.sprite_quadro, ps2.sprite_animar, ps2.sprite_mover,
 * ps2.sprite_modo e ps2.sprite_apagar. Os sprites são da sala: somem na troca de sala.
 */
#ifndef PS2_SPRITE3D_H
#define PS2_SPRITE3D_H

#include <tamtypes.h>
#include <math3d.h>

#define SPR_MAX 64        /* sprites ao mesmo tempo */
#define SPR_ATLAS_MAX 8   /* atlas no jogo (o Ps2Sprites.MaxAtlas do Studio) */

enum { SPR_CILINDRICO = 0, SPR_ESFERICO = 1 };

typedef struct {
    const char *nome;
    int lado;                        /* lado da textura (potência de 2, de 16 a 256) */
    const unsigned char *tex;        /* os índices (1 byte por pixel, linha a linha de cima para baixo) */
    const unsigned int *clut;        /* 256 cores, R | G<<8 | B<<16 | A<<24, na ordem CSM1; a 0 com A = 0 */
    int quadros;                     /* quantos */
    const unsigned short *ret;       /* 4 por quadro: x, y, largura, altura (texels) */
    float altura;                    /* a altura padrão no mundo (metros) */
    int fps;                         /* a velocidade padrão da animação (0 = parado) */
    int modo;                        /* SPR_CILINDRICO ou SPR_ESFERICO */
    int direcoes;                    /* DT-340: 0 ou 1 = um desenho só; 8 (ou 2) = os quadros de cada direção um depois do
                                      * outro (d0 de frente, d1 com a câmera 45 graus para o +X do sprite...; com 2: direita
                                      * e esquerda); a direção desenhada sai do ângulo entre a câmera e a frente do sprite */
} Ps2SpriteIa;

extern const Ps2SpriteIa g_SpritesIa[]; /* src/sprites_ia.c */
extern const int g_SpritesIaCount;

/* Apaga todos os sprites (a troca de sala). */
void Spr_Limpar(void);
/* O atlas pelo nome (-1 = não tem). */
int Spr_Atlas(const char *nome);
/* Um sprite do atlas a com o pé em (x, y, z); altura <= 0 = a do atlas. Começa no quadro 0, animando pelo fps do atlas
 * por todos os quadros. -1 = cheio ou atlas errado. */
int Spr_Criar(int atlas, float x, float y, float z, float altura);
void Spr_Apagar(int id);
int Spr_Mover(int id, float x, float y, float z);
/* Para no quadro q (a animação para). */
int Spr_Quadro(int id, int q);
/* Anima do quadro ini, n quadros, fps por segundo (em laço). */
int Spr_Animar(int id, int ini, int n, int fps);
int Spr_Modo(int id, int modo);
/* DT-340: para onde o sprite olha, em graus no chão (0 = +Z, 90 = +X). */
int Spr_Frente(int id, float graus);
/* A câmera no mundo (da matriz mundo -> vista: -t vezes a rotação transposta), para a direção dos sprites; o desenho chama
 * a cada quadro. */
void Spr_Camera(const float *world_view);
/* A direção (0..direcoes-1) para a câmera em (dx, dz) a partir do pé, com a frente em graus. */
int Spr_DirecaoDaCamera(int direcoes, float frente_graus, float dx, float dz);
/* Um quadro: a animação anda dt segundos. */
void Spr_Passo(float dt);
/* Os vivos (para o desenho): quantos. */
int Spr_Vivos(void);

/* O lado e o alto da câmera no mundo (da matriz mundo -> vista, como a do math3d: v' = v * M): a coluna 0 e a coluna 1 da
 * rotação. O alto é virado para o +Y do mundo e o lado para a direita da tela. */
void Spr_Eixos(const float *world_view, float *lado, float *alto);

/* Os 4 cantos no mundo do sprite i entre os vivos (a ordem da faixa: baixo-esquerda, cima-esquerda, baixo-direita,
 * cima-direita) e o retângulo do quadro em UV (u0, v0, u1, v1, de 0 a 1). Devolve o atlas (-1 = i fora). */
int Spr_Cantos(int i, const float *lado, const float *alto, VECTOR cantos[4], float uv[4]);

/* A conta do desenho de um sprite: m = mundo -> tela; os 4 cantos e o UV; escreve os 12 qwords da faixa (ST, RGBAQ, XYZ2
 * de cada canto, a cor 0x80 = a textura sem mudar). z16 = 1: o Z da tela de 16 bits. 0 = algum canto fora do volume (não
 * desenhar). */
int Spr_Projetar(MATRIX m, const VECTOR cantos[4], const float uv[4], int z16, u32 saida[12][4]);

/* SPRITETEST (a conta, sem a tela): os cantos de um sprite cilíndrico com a câmera de cima continuam na vertical; o
 * esférico fica de frente; a largura pela proporção do quadro; a animação troca de quadro no tempo certo e dá a volta; o
 * canto atrás da câmera recusa o desenho; e o máximo de sprites. 1 = certo. */
int Spr_Teste(char *msg, int max);

#endif
