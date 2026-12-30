/*
 * PS1 ENGINE - SPRITES 2D NO MUNDO 3D (item 45b da fila): o desenho plano que sempre olha para a câmera (o billboard,
 * como os inimigos do Doom), com os quadros de uma animação tirados de um atlas.
 *   - O atlas vem do Studio (assets/sprites/<nome>/, os quadros em PNG; Ps1Sprites.Gerar): uma TIM em
 *     assets/textures/spr_NN.tim (8 bits até 128 de lado, 4 bits acima; a cor 0x0000 é a transparente da GPU) que o
 *     AssetCdStager leva para o CD e põe na VRAM sem cruzar a borda da página, e a tabela dos quadros em
 *     src/sprites_data.c. Os sprites de cada sala (o "sprites" do rooms.json) também vêm de lá.
 *   - Cada sprite tem o ponto do pé no mundo (unidades: 1 m = 1024), a altura e o modo: cilíndrico (gira só em volta do
 *     eixo Y: fica em pé com a câmera olhando de cima) ou esférico (de frente para a tela).
 *   - Sem Z-buffer no PS1: os 4 cantos passam pela GTE (a mesma matriz de vista das paredes) e o POLY_FT4 entra na tabela
 *     de ordenação (OT) pela profundidade média dos cantos, a mesma conta (AVSZ3) que ordena as paredes: o sprite fica
 *     na frente do que está atrás dele e atrás do que está na frente, sem uma ordem à parte.
 *   - Um canto com a divisão da GTE saturada (colado ou atrás da câmera) faz o sprite não ser desenhado naquele quadro.
 */
#ifndef PS1_SPRITE3D_H
#define PS1_SPRITE3D_H

#include <stdint.h>
#include <psxgte.h>

#define SPR1_MAX 32       /* sprites ao mesmo tempo */
#define SPR1_ATLAS_MAX 8  /* atlas no jogo (o Ps1Sprites.MaxAtlas do Studio) */

enum { SPR1_CILINDRICO = 0, SPR1_ESFERICO = 1 };

typedef struct {
    const char *nome;
    const char *cd_path;      /* "\\ASSETS\\TEXTURES\\SPR_00.TIM;1" */
    uint16_t quadros;
    const uint16_t *ret;      /* 4 por quadro: x, y, largura, altura em texels (dentro do atlas) */
    int32_t altura;           /* a altura padrão (unidades) */
    uint8_t fps;              /* a velocidade padrão da animação (0 = parado) */
    uint8_t modo;             /* SPR1_CILINDRICO ou SPR1_ESFERICO */
    uint8_t direcoes;         /* DT-340: 0 ou 1 = um desenho só; 8 (ou 2) = os quadros de cada direção um depois do
                               * outro (d0 de frente, d1 com a câmera 45 graus para o +X do sprite...; com 2: direita e
                               * esquerda), e o jogo escolhe a direção pelo ângulo entre a câmera e a frente do sprite */
} SpriteAtlasDef;

/* Um sprite posto numa sala pelo editor (o "sprites" do rooms.json). */
typedef struct {
    uint16_t sala;            /* o id da sala */
    uint8_t atlas;            /* o número no g_SpriteAtlas */
    uint8_t quadro;           /* o quadro inicial */
    int32_t x, y, z;          /* o pé (unidades) */
    int32_t altura;           /* 0 = a do atlas */
    uint8_t fps;              /* 255 = a do atlas; 0 = parado no quadro */
    int16_t frente;           /* graus no chão (0 = +Z, 90 = +X): a direção num atlas de 8 direções (DT-340) */
} SpritePosto;

extern const SpriteAtlasDef g_SpriteAtlas[];
extern const uint32_t g_SpriteAtlasCount;
extern const SpritePosto g_SpritePostos[];
extern const uint32_t g_SpritePostosCount;

/* A textura de um atlas na VRAM (a página, a paleta e o canto do atlas dentro da página). */
typedef struct {
    uint16_t tpage, clut;
    uint8_t u0, v0;
    uint8_t pronto;
} SpriteTextura;

/* Carrega as TIM dos atlas do CD para a VRAM (uma vez, no começo). Devolve quantos. */
uint32_t Sprites_CarregarAtlas(void);
/* Põe uma textura já na VRAM como o atlas a (o autoteste usa a dele). */
void Sprites_UsarTextura(uint32_t a, const SpriteTextura *t);

void Sprites_Limpar(void);
/* Os sprites da sala (os postos do rooms.json): apaga os de antes e cria os dela. Devolve quantos. */
uint32_t Sprites_EntrarSala(uint16_t sala);
/* Um sprite do atlas a com o pé em (x, y, z) unidades; altura 0 = a do atlas. -1 = cheio ou atlas errado. */
int Sprites_Criar(uint32_t a, int32_t x, int32_t y, int32_t z, int32_t altura);
void Sprites_Apagar(int id);
int Sprites_Quadro(int id, uint32_t q);
int Sprites_Modo(int id, uint32_t modo);
/* DT-340: para onde o sprite olha, em graus no chão (0 = +Z, 90 = +X); muda a direção desenhada num atlas com direções. */
int Sprites_Frente(int id, int32_t graus);
/* A direção (0..direcoes-1) para a câmera em (dx, dz) a partir do pé, com a frente em graus (a conta do desenho). */
uint32_t Sprites_DirecaoDaCamera(uint32_t direcoes, int32_t frente_graus, int32_t dx, int32_t dz);
/* O sprite n (0..) dos postos da sala atual, na ordem do rooms.json (-1 = não tem): o script vira pelo número dele. */
int Sprites_DoPosto(uint32_t n);
/* A animação anda vblanks quadros de 60 Hz. */
void Sprites_Passo(uint32_t vblanks);
uint32_t Sprites_Vivos(void);

/* Desenha os vivos com a vista dada (a do RoomRender_View): cada um vira um POLY_FT4 na OT. Devolve quantos foram. */
uint32_t Sprites_Desenhar(const MATRIX *view, uint32_t *ot, uint32_t ot_length, uint8_t *pool, uint32_t *offset, uint32_t pool_size);
/* EF59 (04/12): o quadro q do atlas a em 2D, do tamanho do quadro, com o canto de baixo à esquerda em (x, y_baixo), na
 * frente de tudo (ot[1]). 1 = desenhou; 0 = atlas sem textura, quadro que não existe ou o pool cheio. */
int Sprites_Desenhar2D(uint32_t a, uint32_t q, int32_t x, int32_t y_baixo, uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size);

/* SPRITETEST: o autoteste do começo (fora da tela, lido de volta; ver sprite3d.c). Escreve no TTY. */
void Sprites_AutoTeste(void);

#endif
