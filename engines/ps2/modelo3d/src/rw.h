/*
 * Os modelos RenderWare dentro da engine (itens 21 e 22 da fila do documento mestre): a orwf (a biblioteca C99 MIT do
 * usuário, os arquivos orwf_*.c, a licença em orwf_LICENSE.txt) lê o .dff (clump), o .bsp (mundo) e o .txd (texturas)
 * no EE, e este módulo transforma em listas de triângulos (posição, cor, normal, S/T) para o desenho da engine (a VU1
 * quando a caixa está inteira na tela, o recorte do EE quando não). As molduras (frames) do .dff já são aplicadas na
 * carga: o modelo fica no espaço dele, e a instância tem uma posição no mundo.
 * A cor de cada vértice: a pré-iluminada (prelit) vezes a cor do material (RenderWare: 255 = 1,0), na escala da engine
 * (128 = 1,0). Sem normais no arquivo, a engine calcula (Luz_Normais).
 * As texturas: o .txd é lido antes dos modelos (Rw_CarregarTxd) e cada textura (D3D8/D3D9: paletadas, 16 e 32 bits,
 * DXT) vira RGBA pela orwf, num lado potência de 2 de 8 a 128, e sobe para a VRAM em 32 bits (PSMCT32, sem paleta). O
 * material do modelo acha a textura pelo nome; os triângulos de cada textura ficam juntos numa parte. A textura nativa
 * de PS2 (já no arranjo do GS, com os cabeçalhos de transferência) fica para depois (DT-106): conta como ignorada.
 * A geometria nativa de PS2 (item 23): a cadeia de DMA e os UNPACK da VIF de cada malha são lidos e viram a geometria
 * comum (rw.c, NatParaComum). Não no ps2gl (o desenho é da biblioteca).
 */
#ifndef PS2_RW_H
#define PS2_RW_H

#include <tamtypes.h>
#include <stddef.h>
#include <math3d.h>
#include <draw.h>

#define RW_MAX_MODELOS 16
#define RW_MAX_VERTS 30000 /* por modelo (3 por triângulo) */
#define RW_MAX_PARTES 32   /* texturas diferentes por modelo */
#define RW_MAX_TEXTURAS 64
#define RW_TEX_LADO_MAX 256
#define RW_MAX_INST 64     /* cópias de um modelo (o instancing, item 28a) */

typedef struct {
    int ini, n;            /* os vértices da parte */
    int tex;               /* a textura (Rw_Textura) ou -1 */
    int saida_ini, saida_n; /* o que o recorte do EE pôs na saída com textura neste quadro */
} RwParte;

typedef struct {
    int usado;
    int n;                 /* vértices (3 por triângulo) */
    VECTOR *pos, *nrm;     /* no espaço do modelo */
    VECTOR *st;            /* S, T (0, 1) */
    VECTOR *cor;           /* 0..1 (1 = 128 no GS), para o recorte do EE */
    VECTOR *cor_luz;       /* a cor com a luz do quadro (o caminho do EE) */
    u32 (*cor_i)[4];       /* inteiros (128 = 1,0), para a VU1 */
    float min[3], max[3];  /* a caixa no espaço do modelo */
    float x, y, z;         /* a posição no mundo */
    float yaw;             /* o giro em volta do y (as entidades, item 27): a frente +z vai para (sen, 0, cos) */
    int tris, atomics, setores;
    int nativas;           /* geometrias nativas de PS2 lidas (item 23) */
    int da_sala;           /* 1 = carregado com o modo de sala: some no Rw_SalaComecar (item 26b) */
    int partes;
    RwParte parte[RW_MAX_PARTES];
    int sombra;            /* 1 = projeta a sombra planar no chão (item 28c; as cópias também) */
    int n_inst;            /* 0 = uma vez em (x, y, z, yaw); senão as cópias abaixo (os mesmos vértices na RAM) */
    float inst[RW_MAX_INST][4]; /* x, y, z, yaw de cada cópia */
    float uv_vel_u, uv_vel_v;   /* UVAnim: velocidade S/T por segundo */
    float uv_off_u, uv_off_v;
    float matfx_brilho;         /* MatFX: brilho ambiental / metálico (0 = desligado) */
    float matfx_cor[3];
    float matfx_fase;
} RwModelo;

typedef struct {
    char nome[33];
    int w, h;              /* o lado na VRAM (potência de 2) */
    int na_vram;
    int alfa;              /* a textura tem pixels transparentes: as partes dela vão com o teste de alfa (item 28b) */
    texbuffer_t tex;
    clutbuffer_t clut;
    qword_t tex0[2] __attribute__((aligned(16))); /* A+D com o TEX0, o prefixo do lote da VU1 */
    qword_t pre_alfa[3] __attribute__((aligned(16))); /* A+D com o TEX0 e o TEST com o alfa (as com alfa) */
} RwTextura;

/* Lê um .dff (clump) ou .bsp (mundo) de um buffer e cria um modelo em (x, y, z). Devolve o número dele (0..15) ou -1
 * (erro diz por quê). */
int Rw_DeBuffer(const unsigned char *buf, size_t tam, float x, float y, float z, char *erro, int max);
/* O mesmo lendo o arquivo: do disco do jogo (Disco_Ler, "RW/CARRO.DFF") ou, sem o disco, de host:<caminho>. */
int Rw_Carregar(const char *caminho, float x, float y, float z, char *erro, int max);
/* Lê um .txd e sobe as texturas para a VRAM. Devolve quantas subiram (e quantas foram ignoradas em *ignoradas), ou -1. */
int Rw_CarregarTxd(const char *caminho, int *ignoradas, char *erro, int max);
RwModelo *Rw_Modelo(int id);
/* A memória da sala (item 26b, sala.c): ligado, os modelos e as texturas vêm de uma arena fixa da RAM (4 MB) e de um
 * espaço fixo da VRAM (256 KB); Rw_SalaComecar apaga os modelos da sala e volta as duas para o zero (as texturas e os
 * modelos de antes do modo ficam). Rw_SalaUso: os bytes de RAM e de VRAM em uso pela sala e quantos modelos. */
void Rw_SalaModo(int ligado);
void Rw_SalaComecar(void);
void Rw_SalaUso(int *ram, int *vram, int *modelos);
const RwTextura *Rw_Textura(int i);
void Rw_Mover(int id, float x, float y, float z);
void Rw_Girar(int id, float yaw);
/* UVAnim e MatFX em runtime (por modelo) */
int Rw_UvAnim(int id, float vel_u, float vel_v);
int Rw_MatFx(int id, float brilho, float r, float g, float b);
void Rw_AtualizarEfeitos(float dt);
/* As cópias do modelo (x, y, z, yaw de cada, até RW_MAX_INST); n = 0 volta a uma só. 1 = certo. */
int Rw_Instancias(int id, const float *xyzw, int n);
/* Liga (1) ou desliga (0) a sombra planar do modelo (item 28c; a direção da luz é a do Mundo_SombraLuz). 1 = o modelo existe. */
int Rw_Sombra(int id, int ligar);
/* RWINSTTEST: um cubo em 9 cópias (3 x 3) desenhado e lido da tela: os 9 lugares pintados e os vãos vazios.
 * RWALFATEST: um .txd com metade transparente: o transparente não pinta (o fundo aparece), o outro pinta. Os dois em
 * mundo.c (Mundo_TesteRwInst, Mundo_TesteRwAlfa). */
void Rw_Apagar(int id);
/* RWTEST: monta pela própria orwf um clump (um cubo de 12 triângulos com cor pré-iluminada, numa moldura filha com
 * deslocamento) e um mundo de 1 setor, grava, lê de volta por Rw_DeBuffer e confere os triângulos, a caixa com a
 * moldura aplicada, as cores e as normais. 1 = certo. O modelo de teste fica em *id_teste (para o RWTELA), ou -1. */
int Rw_Teste(char *msg, int max, int *id_teste);
/* RWTXDTEST: um .txd com uma textura 16x16 em xadrez (D3D9, 32 bits) e um quadrado com o material dela, gravados pela
 * orwf e lidos de volta: a textura na VRAM e o modelo com 1 parte texturizada. O modelo fica em *id (para o RWTXDTELA). */
int Rw_TesteTxd(char *msg, int max, int *id);
/* O quadrado do teste de alfa: um .txd 16x16 com a metade esquerda transparente (vermelha) e a direita opaca (verde). */
int Rw_TesteAlfa(char *msg, int max, int *id);
/* RWNATIVO (item 23): o cubo nativo de PS2 feito pelo librw (em lista e em faixa com 2 materiais, rw_nativo_teste.c)
 * lido pela engine e comparado triângulo a triângulo com o cubo comum de onde ele saiu. 1 = certo. */
int Rw_TesteNativo(char *msg, int max);
/* RWTXDPS2 (DT-106): os .txd nativos de PS2 gravados pelo librw (rw_txdps2_teste.c: 4, 8, 16 e 32 bits, com e sem o
 * arranjo do GS) lidos pelo leitor próprio, com a soma do RGBA igual à do librw; com vram, o de 8 bits sobe para a VRAM
 * pelo Rw_TxdDeBuffer (sem ser ignorado). 1 = certo. */
int Rw_TesteTxdPs2(char *msg, int max, int vram);
/* RWCICLO (P26, 13/11/2026): 50 vezes os 4 cubos (e, com vram, o .txd de 8 bits) carregados no modo de sala e soltos
 * pelo Rw_SalaComecar: o heap (mallinfo) e a RAM da sala não crescem; diz o maior uso da arena do orwf. 1 = certo. */
int Rw_TesteCiclo(char *msg, int max, int vram);
/* RWSETOR (P39, 13/11/2026): a árvore de setores percorrida por laço com pilha fixa: 100 níveis contam certo e 200
 * são recusados sem estourar a pilha do EE. 1 = certo. */
int Rw_TesteSetores(char *msg, int max);

#endif
