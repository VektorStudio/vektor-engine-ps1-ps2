/**
 * ==============================================================================
 * PS1 ENGINE - PERSONAGENS ANIMADOS (PEÇAS RÍGIDAS)
 * ==============================================================================
 * Os personagens são montados e animados no Viewport 3D do Studio (capítulo 5) e gravados em characters/. O
 * CharacterBuilder (Core) gera src/characters_data.c com:
 *   - a malha de cada peça (vértices em unidades do mundo, 1 m = 1024, no espaço da peça; triângulos lisos);
 *   - cada clipe já calculado: por quadro, a MATRIX de cada peça no espaço do personagem (rotação Q12 + posição).
 * O jogo só escolhe o quadro e compõe: mundo do personagem · pose da peça, depois vista · mundo na GTE. Nenhum seno,
 * cosseno ou hierarquia é calculado no PS1.
 * Memória: a malha e as poses ficam no CD (\ASSETS\CHARS\PERSnn.CHR); o executável tem só a tabela. O jogador (e quem
 * não é inimigo) é lido na partida e fica; os inimigos de uma sala são lidos ao entrar nela (Combat_EnterRoom), num
 * espaço fixo do tamanho do maior grupo (calculado pelo Studio). Personagem não lido não é desenhado.
 * Tempo: os clipes são de 30 quadros por segundo; o avanço usa os quadros de vídeo passados (VSync(-1)), então a
 * velocidade não muda se o jogo cair de 60 para 30 quadros por segundo.
 * ==============================================================================
 */

#ifndef CHARACTERS_H
#define CHARACTERS_H

#include <stdint.h>
#include <psxgte.h>
#include "room_render.h" /* RenderTri e RoomRender_DrawTris */

typedef struct {
    const char      *name;
    const SVECTOR   *verts;  /* NULL até o personagem ser lido do CD */
    uint16_t         vert_count;
    uint16_t         tri_count;
    const RenderTri *tris;
} CharPart;

/* Pose de uma peça (DT-77): quatérnio da rotação em Q14 (16384 = 1,0; w, x, y, z) e posição em unidades. O PS1
 * monta a matriz (e interpola entre duas poses) com as contas do CharPoseCodec do Studio. */
typedef struct {
    int16_t q[4];
    int16_t t[3];
    int16_t pad;
} CharPose;

typedef struct {
    const char   *name;
    uint16_t      frame_count; /* poses guardadas (15 ou 30 por segundo: o fps) */
    uint8_t       loop;   /* 1 = volta ao começo; 0 = para na última pose */
    uint8_t       fps;    /* poses por segundo (15 ou 30, o que o Studio escolheu pelo erro da interpolação) */
    uint8_t       step_count; /* quadros em que um pé toca o chão (som de passo), calculados no Studio pela animação */
    uint8_t       steps[4];
    const CharPose *poses; /* frame_count x part_count: poses[pose * part_count + peça]; NULL até ser lido do CD */
} CharClip;

/* Papel e movimento (CharacterProfile do Core) */
#define CHAR_ROLE_NEUTRO   0
#define CHAR_ROLE_JOGADOR  1
#define CHAR_ROLE_INIMIGO  2
#define CHAR_MOVE_CHAO     0
#define CHAR_MOVE_VOO      1

/* Perfil de jogo: distâncias em unidades do mundo (1 m = 1024), velocidades em unidades por segundo. */
typedef struct {
    uint8_t  role;
    uint8_t  movement;
    uint16_t health;
    uint16_t attack_damage;
    uint16_t attack_hit_frame;   /* quadro do clipe "atacar" em que o golpe acerta */
    int32_t  walk_speed;
    int32_t  run_speed;
    int32_t  sight_range;
    int32_t  attack_range;
    uint32_t attack_cooldown_ms;
    int32_t  fly_height;
    int32_t  hit_radius;
    int32_t  body_height;
    uint32_t poison_ms;          /* veneno que o golpe deixa no jogador (0 = não envenena) */
} CharProfile;

/* A conferência do PALETATEST (item 53f): a variação, a peça, o triângulo e a cor que o Studio calculou para ele. */
typedef struct {
    uint8_t  palette;  /* 1.. (a 0 é a base) */
    uint8_t  part;
    uint16_t tri;
    uint8_t  r, g, b, pad;
} CharBandCheck;

typedef struct {
    const char     *name;
    uint8_t         part_count;
    uint8_t         clip_count;
    const CharPart *parts;
    const CharClip *clips;
    CharProfile     profile;
} CharModel;

/* As variações de cor por faixa de um personagem (item 53f, o editor de personagem): o índice dele em g_Characters,
 * quantas (count x CHAR_BANDS em tints; a variação k, de 1 a count, usa tints[(k - 1) * CHAR_BANDS]; a 0 é a base) e a
 * conferência do PALETATEST. Só os personagens que têm entram; sem nenhum, o characters_data.c não traz a tabela (os
 * símbolos são fracos: os gerados antes do 53 continuam valendo). */
typedef struct {
    uint8_t              character;
    uint8_t              count;
    const CharBandTint  *tints;
    const CharBandCheck *check;
} CharPaletteSet;
extern const CharPaletteSet g_CharPalettes[] __attribute__((weak));
extern const uint32_t       g_CharPaletteSetCount __attribute__((weak));

/* O rosto com textura (DT-233, o editor de personagem): no PS1 o personagem é de cor por triângulo; o rosto ganha uma TIM
 * de 4 bits com uma célula por expressão (a 0 é a neutra), lado a lado. Os triângulos do rosto ficam no fim da peça da
 * cabeça (de tri_first ao fim) e apontam para a célula 0 (uv: 6 bytes por triângulo, já na página); trocar de expressão
 * é somar cell_w * k ao U. A TIM vem do CD (cd_path) com o lugar na VRAM gravado nela; pixel_sum é a soma das palavras
 * dos pixels (o ROSTOTEST confere lendo a VRAM). Só os personagens que têm entram (os símbolos são fracos). */
typedef struct {
    uint8_t              character;
    uint8_t              part;
    uint8_t              cells;
    uint8_t              cell_w;
    uint16_t             tri_first;
    uint16_t             tpage;
    uint16_t             clut;
    const uint8_t       *uv;
    const char          *cd_path;
    const char *const   *names;
    uint32_t             pixel_sum;
} CharFace;
extern const CharFace g_CharFaces[] __attribute__((weak));
extern const uint32_t g_CharFaceCount __attribute__((weak));

/* O corpo com textura (27/10): a TIM do corpo (4 ou 8 bits, numa página; o lugar na VRAM gravado nela) e, por peça, os
 * tex_tris primeiros triângulos com textura e a UV de cada um (6 bytes, já na página; NULL = a peça fica lisa); os que
 * vêm depois saem lisos (as peças presas) e o rosto, se a peça tem, fica por último. pixel_sum é a soma das palavras dos
 * pixels (o PELETEST confere lendo a VRAM). Só os personagens que têm entram. */
typedef struct {
    uint8_t                  character;
    uint8_t                  part_count;
    uint16_t                 tpage;
    uint16_t                 clut;
    const uint8_t *const    *uv;
    const uint16_t          *tex_tris;
    const char              *cd_path;
    uint32_t                 pixel_sum;
} CharSkin;
extern const CharSkin g_CharSkins[] __attribute__((weak));
extern const uint32_t g_CharSkinCount __attribute__((weak));

/* As variações da pele (29/10): o retângulo da TIM da pele que muda (x e w em unidades de 16 bits da VRAM, y e h em
 * linhas, a partir do canto da TIM), as palavras dele (os índices da paleta da pele) e a soma das palavras da textura
 * inteira com a variação (o PELEVARTEST confere). O roteiro troca com "pele "Personagem" "nome"". */
typedef struct {
    uint8_t                  character;
    const char              *name;
    int16_t                  x, y, w, h;
    const uint16_t          *pix;
    const uint16_t          *orig;    /* o mesmo retângulo da pele original (a volta, sem guardar na RAM) */
    uint32_t                 sum;
} CharSkinPatch;
extern const CharSkinPatch g_CharSkinPatches[] __attribute__((weak));
extern const uint32_t g_CharSkinPatchCount __attribute__((weak));

/* Gerados em src/characters_data.c */
extern const CharModel g_Characters[];
extern const uint32_t  g_CharacterCount;

/* Onde ler cada personagem (mesmo índice de g_Characters): o arquivo do CD (cabeçalho "PCHR" de 16 bytes), o tamanho,
 * a soma dos bytes depois do cabeçalho (conferida ao ler), se fica sempre (não é inimigo) e onde cada vértice,
 * triângulo e pose começa no arquivo (2 por peça; 1 por clipe). */
typedef struct {
    const char     *cd_path;
    uint32_t        bytes;
    uint32_t        checksum;
    uint8_t         permanent;
    CharPart       *parts;
    const uint32_t *part_offs;
    CharClip       *clips;
    const uint32_t *clip_offs;
} CharData;
extern const CharData g_CharData[];
extern uint8_t        g_CharLoaded[];
extern uint8_t        g_CharPool[];
extern const uint32_t g_CharPoolBytes;

/* Lê do CD quem fica sempre (o jogador). 1 = todos lidos. */
int Characters_LoadPermanent(void);
/* Solta os inimigos (o espaço deles volta a ficar livre; não são mais desenhados até serem lidos de novo). */
void Characters_ReleaseEnemies(void);
/* Garante o personagem na memória (lê do CD se precisar; sem espaço, solta os inimigos e lê). 1 = pronto. */
int Character_Require(const CharModel *model);
int Character_IsLoaded(const CharModel *model);
/* Bytes do espaço em uso e quantas leituras do CD já foram feitas (autoteste). */
uint32_t Characters_PoolUsed(void);
uint32_t Characters_Reads(void);

/* Um personagem em cena: qual modelo, qual clipe e em que quadro. */
typedef struct {
    const CharModel *model;
    int16_t          clip;      /* -1 = nenhum */
    uint16_t         frame;
    uint32_t         acc;       /* resto do tempo (quadros de vídeo x fps) */
    uint16_t         hz;        /* 60 ou 50: a fração entre duas poses é acc / hz */
    uint8_t          finished;  /* clipe sem laço chegou ao fim */
    uint8_t          palette;   /* a variação de cor por faixa (item 53f; 0 = a base) */
    uint8_t          face;      /* a expressão do rosto com textura (DT-233; 0 = a neutra) */
    /* F26: a troca suave: a pose de onde veio (clipe e quadro, parada) pesa troca/4096 e some em CHAR_TROCA_MS */
    int16_t          de_clip;
    uint16_t         de_frame;
    uint16_t         troca;
    uint16_t         soltas;    /* F60: as peças que se soltaram (bit por peça, as 16 primeiras): não são desenhadas */
} CharInstance;
#define CHAR_TROCA_MS 150 /* F26: a janela da troca de clipe (a mesma faixa de 0,1 a 0,2 s dos atores do PS2) */

/* Bloco 1 (29/10): a postura da mira do jogador: o tronco inclina (tilt, ângulo de 4096 por volta; + para cima) e a
 * cabeça olha (look, + para a direita), só no próximo desenho deste modelo. NULL ou os dois 0 desliga. */
void Character_SetAimPose(const CharModel *model, int32_t tilt, int32_t look);
/* a postura posta agora (os NPCs usam a mesma para a cabeça e devolvem a do jogador depois) */
void Character_GetAimPose(const CharModel **model, int32_t *tilt, int32_t *look);
const CharModel *Character_Find(const char *name);
int  Character_FindClip(const CharModel *model, const char *clip_name);
void Character_Init(CharInstance *c, const CharModel *model);
/* Troca de clipe (restart = 1 recomeça mesmo se já for o atual). */
void Character_Play(CharInstance *c, int clip, int restart);
/* Avança pelo tempo: vblanks = quadros de vídeo passados; video_hz = 60 (NTSC) ou 50 (PAL). */
void Character_Advance(CharInstance *c, uint32_t vblanks, uint32_t video_hz);
/* Matriz (espaço do personagem) da peça agora: a pose atual interpolada com a próxima. false = sem pose. */
int Character_PoseMatrix(const CharInstance *c, uint32_t part, MATRIX *out);
/* A matriz de uma pose guardada (key) ou entre ela e a próxima (frac em Q12), para o autoteste. */
void Character_PoseAt(const CharModel *model, int clip, uint32_t key, uint32_t part, int32_t frac, MATRIX *out);

/*
 * A mistura de animações (item 52d, o "blend space 2D"; as mesmas contas do AnimationBlend e do CharPoseCodec.Blend do
 * Studio, conferidas contra a conta em double nos testes do C#). Cada camada é uma instância com o próprio clipe e
 * quadro; os pesos em Q12 somam 4096. A 1ª camada é a base (ponha a de maior peso): cada outra entra como
 * base += ((pose - base) * peso) >> 12, com o quatérnio virado para o lado da base. Com 2 camadas é a mesma conta da
 * interpolação entre dois quadros (Character_PoseAt), bit a bit.
 */
enum { BLEND_PARADO, BLEND_ANDAR, BLEND_CORRER, BLEND_LADO_ESQ, BLEND_LADO_DIR, BLEND_N };
#define BLEND_LEAN_MAX 91 /* a inclinação máxima nas curvas: 8 graus (91/4096 de volta) */
/* Os pesos pela velocidade no espaço do personagem (f para a frente, s para o lado, + = direita) e as velocidades de
 * andar e correr, todas na mesma unidade: parado, andar, correr, lado esquerdo e lado direito (sem o clipe, 0). */
void Blend_Weights(int32_t f, int32_t s, int32_t walk, int32_t run, int has_run, int has_left, int has_right, int32_t w[BLEND_N]);
/* A inclinação que o corpo quer na curva (1/4096 de volta, + = direita): θ = v·ω/g, até BLEND_LEAN_MAX; a velocidade
 * em fix16 (m/s) e o giro em 1/4096 de volta por segundo. */
int32_t Blend_LeanTarget(int32_t speed_fix16, int32_t turn_units_per_s);
/* Um quadro de vídeo da inclinação: 1/8 do que falta, pelo menos 1 (chega ao alvo exato). */
int32_t Blend_LeanStep(int32_t lean, int32_t target);
/* A matriz da peça com as camadas misturadas. 0 = alguma camada sem pose. */
int Character_BlendMatrix(const CharInstance *const *layers, const int32_t *w, int n, uint32_t part, MATRIX *out);
/*
 * P28 (14/11/2026): a máscara por peça. Cada camada além da base pode ter uma máscara (masks[k], 0..255 por peça; NULL =
 * o corpo inteiro): o peso dela na peça é w[k] * mask / 256, e 255 vale o peso inteiro. A base fica com o resto, então a
 * peça nunca encolhe. Assim as pernas correm (a base) e o tronco mira (a camada com TRONCO). As máscaras saem das pernas
 * que o Studio grava para o IK (Character_Legs: a coxa e a canela) e do "Quadril"; o tronco é o resto. Sem as pernas, só
 * o TODO.
 */
enum { CHAR_MASCARA_TODO, CHAR_MASCARA_TRONCO, CHAR_MASCARA_PERNAS };
#define CHAR_MASCARA_PECAS 64 /* as peças que a máscara guarda (as de depois ficam com o peso inteiro) */
int Character_Mask(const CharModel *model, int which, uint8_t out[CHAR_MASCARA_PECAS]);
int Character_BlendMatrixMask(const CharInstance *const *layers, const int32_t *w, const uint8_t *const *masks, int n, uint32_t part,
                              MATRIX *out);
/*
 * P28: o root motion. O clipe sem laço em que a peça "Quadril" anda mais de CHAR_RAIZ_MIN no chão, do 1º ao último
 * quadro (rolar, um bote, um passo de captura), move o dono dele: a cada quadro o Character_RootStep diz o que falta
 * andar no mundo (pela frente fx, fz em Q12, a mesma matriz do desenho dos inimigos); quem move passa pela colisão e
 * diz quanto andou (Character_RootMoved); o desenho desconta o que já andou (Character_RootOffset: subtraia da posição
 * do mundo), então o pé apoiado não desliza e o IK das solas vê o pé no lugar certo. O resto (os clipes que andam no
 * lugar) segue a velocidade do perfil, como antes. Tudo inteiro, sem divisão de 64 bits.
 */
#define CHAR_RAIZ_MIN 102 /* 10 cm */
typedef struct {
    int16_t  clip1;     /* o clipe com root motion tocando + 1 (0 = nenhum: a struct zerada já vale) */
    int16_t  visto1;    /* o clipe do último quadro + 1 (o começo de outro zera) */
    uint16_t quadro;    /* o último quadro visto (voltar = recomeçou) */
    uint16_t pad;
    int32_t  ini[2];    /* o quadril (x, z no espaço do personagem) no quadro 0 */
    int32_t  andou_w[2]; /* o que o dono já andou por ele no mundo, de verdade (o desconto do desenho, exato) */
} CharRaiz;
void Character_RootReset(CharRaiz *r); /* (a struct zerada já vale: nenhum clipe) */
int Character_ClipHasRoot(const CharModel *model, int clip);
/* 1 = andar (*wx, *wz) no mundo neste quadro (pode ser 0, 0). */
int Character_RootStep(const CharInstance *c, CharRaiz *r, int32_t fx, int32_t fz, int32_t *wx, int32_t *wz);
void Character_RootMoved(CharRaiz *r, int32_t wx, int32_t wz, int32_t fx, int32_t fz);
void Character_RootOffset(const CharRaiz *r, int32_t fx, int32_t fz, int32_t *ox, int32_t *oz);
/* Desenha com as camadas misturadas e as máscaras (masks = NULL: o Character_DrawBlend). */
uint32_t Character_DrawBlendMask(const CharInstance *const *layers, const int32_t *w, const uint8_t *const *masks, int n, const MATRIX *world,
                                 const MATRIX *view, uint32_t *ot, uint32_t ot_length, uint8_t *prim_pool, uint32_t *prim_offset,
                                 uint32_t pool_size);
/* Desenha com as camadas misturadas (o modelo é o da 1ª camada). */
uint32_t Character_DrawBlend(const CharInstance *const *layers, const int32_t *w, int n, const MATRIX *world, const MATRIX *view,
                             uint32_t *ot, uint32_t ot_length, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size);

/*
 * O IK dos pés (DT-190): o Studio acha as pernas de cada personagem (a coxa e a canela, a peça que pende dela até o chão)
 * e grava aqui, no executável (o .CHR do CD não muda), a coxa, a canela e a sola no espaço da canela (unidades). O jogo
 * mede o chão embaixo de cada sola (Collision_GroundY) e, antes de desenhar, cada perna é resolvida com as 2 juntas: o
 * joelho dobra até o quadril alcançar a sola no lugar novo (a lei dos cossenos, sem seno nem cosseno: só raízes) e a
 * perna inteira gira no quadril para apontar para ela. O pé só sobe (dy < 0): quando o chão desce embaixo de um pé, o
 * jogo abaixa o corpo inteiro e a outra perna dobra. Tudo em Q12 e unidades; o custo de 1 perna é medido no IKPESTEST.
 */
#define CHAR_LEGS_MAX  4
#define CHAR_IK_MAX_DY 460 /* o pé sobe ou desce até 45 cm (um degrau e meio) */
typedef struct {
    uint8_t thigh, shin; /* as peças (índice em parts) */
    int16_t sole[3];     /* a sola no espaço da canela (unidades) */
} CharLeg;
typedef struct {
    uint8_t character, leg_count; /* o índice em g_Characters e quantas pernas */
    CharLeg legs[CHAR_LEGS_MAX];
} CharLegSet;
extern const CharLegSet g_CharLegs[] __attribute__((weak));
extern const uint32_t   g_CharLegSetCount __attribute__((weak));
const CharLegSet *Character_Legs(const CharModel *model);
/* As solas de agora (espaço do personagem, sem o IK), de uma instância (w = NULL, n = 1) ou das camadas da mistura.
 * Devolve quantas pernas (0 = o modelo não tem). */
int Character_Soles(const CharInstance *const *layers, const int32_t *w, int n, int32_t out[CHAR_LEGS_MAX][3]);
/* Uma perna: a sola sobe dy (unidades, Y para baixo: negativo = para cima). Muda as duas matrizes (espaço do
 * personagem). 1 = mudou. */
int Character_SolveLeg(MATRIX *thigh, MATRIX *shin, const int16_t sole[3], int32_t dy);
/* O próximo desenho deste modelo (Character_Draw ou Character_DrawBlend) resolve as pernas com estes dy (um por perna);
 * vale uma vez. */
void Character_SetFootIK(const CharModel *model, const int32_t dy[CHAR_LEGS_MAX]);
/* Pernas resolvidas desde o começo (autoteste e painel). */
uint32_t Character_IkSolves(void);

/* Conferência do autoteste (gerada pelo Studio): a matriz original de 2 quadros do 1º personagem. */
typedef struct {
    uint8_t  character;  /* 255 = sem conferência */
    uint8_t  clip;
    uint16_t key;
    uint8_t  part;
    int32_t  frac;       /* 0 = a pose guardada; 2048 = o quadro do meio (interpolado) */
    MATRIX   expected;
} CharPoseCheck;
extern const CharPoseCheck g_CharPoseCheck[2];
/* As faixas da variação de cor (item 53f; NULL = a base ou o modelo não tem) e quantas variações o modelo tem (0 = nenhuma). */
const CharBandTint *Character_Palette(const CharModel *model, uint8_t palette);
uint8_t Character_PaletteCount(const CharModel *model);
/* O conjunto de variações do modelo (NULL = não tem). */
const CharPaletteSet *Character_PaletteSet(const CharModel *model);
/* O rosto com textura do modelo (DT-233; NULL = não tem), a TIM dele na VRAM (1 = está; o Character_Require já põe), a
 * expressão pelo nome (-1 = não tem), a troca (fora das células volta à neutra), o U somado agora e a soma dos pixels
 * lidos da VRAM (autoteste). Na fala (o lip-sync), quem tem a expressão "boca aberta" abre a boca no rosto também. */
const CharFace *Character_Face(const CharModel *model);
int Character_LoadFace(const CharModel *model);

/* O corpo com textura (27/10): a TIM do corpo vai para a VRAM (1 = pronta ou nada a fazer com ela); a soma lida de volta. */
const CharSkin *Character_Skin(const CharModel *model);
int Character_LoadSkin(const CharModel *model);
uint32_t Character_SkinVramSum(const CharModel *model);
/* A variação da pele pelo nome (29/10): copia o retângulo dela para a VRAM, guardando o original (uma variação de cada
 * vez no jogo inteiro: a anterior volta antes). name NULL ou "" = a pele original de volta. 1 = feito; 0 = o personagem
 * não tem a variação ou a pele dele ainda não está na VRAM. Character_SkinPatchReset volta tudo (o jogo novo, o
 * carregar). */
int Character_SkinPatch(const CharModel *model, const char *name);
void Character_SkinPatchReset(void);

/* 29/10 e 03/11 (DT-445): o retorno de 64x64 da VRAM e a OT comuns aos autotestes (04/12: dentro da área comum) */
#include "selftest_area.h"
int Character_FindExpression(const CharModel *model, const char *name);
void Character_SetExpression(CharInstance *c, uint8_t expression);
uint8_t Character_FaceUOffset(const CharInstance *c);
uint32_t Character_FaceVramSum(const CharModel *model);
/* Triângulos do modelo (todas as peças). */
uint32_t Character_TriangleCount(const CharModel *model);
/* F60: as peças que o último desenho de personagem mandou desenhar (o MEMBROTEST) */
uint32_t Character_PecasDesenhadas(void);
/* F60: as tampas de junta (o disco escuro onde a peça solta estava) que o último desenho de personagem pôs na tela */
uint32_t Character_TampasDesenhadas(void);
/* Desenha o personagem com a matriz de mundo dele; devolve os triângulos que entraram na OT. */
uint32_t Character_Draw(const CharInstance *c, const MATRIX *world, const MATRIX *view, uint32_t *ot, uint32_t ot_length,
                        uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size);
/* F62: o mesmo desenho no modo fantasma (liso na cor r, g, b, somado à tela: RoomRender_Fantasma) */
uint32_t Character_DrawFantasma(const CharInstance *c, const MATRIX *world, const MATRIX *view, uint32_t *ot, uint32_t ot_length,
                                uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size, uint8_t r, uint8_t g, uint8_t b);
/* F60 (08/12): uma peça só (a solta, que virou pedaço), com a matriz de mundo do pedaço */
uint32_t Character_DrawPeca(const CharModel *m, uint32_t p, const MATRIX *world, const MATRIX *view, uint32_t *ot, uint32_t ot_length,
                            uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size);

/*
 * A sombra no chão do jogador e dos monstros (23/10, a pedido do usuário): uma mancha redonda embaixo dos pés, como nos
 * jogos do PS1 (Resident Evil, Silent Hill): 8 triângulos em leque no modo de subtrair da GPU (o modo 2 do DR_TPAGE, o
 * mesmo do escurecer da troca de sala), o meio mais escuro (o degradê sumindo nas bordas). No chão (ground_y, Y para
 * baixo) mesmo com o personagem no ar; na OT logo atrás do personagem. Devolve os triângulos (0 = fora da tela).
 */
#define CHAR_SHADOW_RADIUS 300 /* unidades (1 m = 1024): ~30 cm, o raio da colisão do jogador */
#define CHAR_SHADOW_DARK   56  /* quanto o meio escurece (de 255) */
/* DT-445: o leque de 8 triângulos no chão com a cor do meio (r, g, b; a borda preta), o modo de mistura da GPU (abr) e o
 * ajuste na OT (otz_bias): a sombra (Character_DrawShadow) e a mancha da lanterna (room_render.c) */
uint32_t Character_DrawFan(int32_t x, int32_t ground_y, int32_t z, int32_t radius, const MATRIX *view, uint32_t *ot, uint32_t ot_length,
                           uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size, uint8_t r, uint8_t g, uint8_t b, int abr,
                           int otz_bias);
uint32_t Character_DrawShadow(int32_t x, int32_t ground_y, int32_t z, int32_t radius, const MATRIX *view, uint32_t *ot, uint32_t ot_length,
                              uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size);
/* SHADOWBLOBTEST: a sombra desenhada fora da tela e lida de volta: o meio escuro, a borda quase sem mudar, fora intacto. */
void Character_ShadowSelfTest(void);

#endif /* CHARACTERS_H */
