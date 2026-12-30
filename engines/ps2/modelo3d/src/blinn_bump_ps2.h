/*
 * Blinn-Phong + Bump Mapping otimizados para o PlayStation 2 (EE MIPS R5900 + VU1 + Graphics Synthesizer).
 *
 * Arquitetura híbrida fiel ao silício do PS2 (C99 estrito, zero double, zero malloc em runtime, sem powf no hotpath):
 *   1. Especular Blinn-Phong com vetor metade H = normalize(L + V), exponenciação rápida por quadrados sucessivos
 *      com interpolação suave entre potências de 2 (2..128) e termo Fresnel de Schlick barato ((1 - N·V)^4).
 *   2. Base TBN (Tangente, Bitangente, Normal) real com ortogonalização Gram-Schmidt e handedness (±1) a partir de
 *      (pos, uv, nrm) com proteção contra triângulos/UVs degenerados.
 *   3. Bump Mapping no Espaço Tangente: transforma L e V para TBN, perturba a normal usando mapa de normal compacto
 *      (RGB uint8) ou gradiente sintético micro-relevo determinístico (sem gastar VRAM extra quando o objeto não envia mapa),
 *      recalculando tanto a difusa (N_ts·L_ts) quanto o brilho especular Blinn-Phong ((N_ts·H_ts)^n).
 *   4. Conversor Sobel 3×3 Heightmap → Normal Map Tangent-Space toroidal (sem costuras de tiling).
 *   5. Deslocamento de UV Emboss (2º passe subtrativo/aditivo no GS) para superfícies grandes com poucos vértices.
 *   6. Gerador de Matcap Especular Blinn-Phong + Fresnel 64×64 RGBA (16 KB na VRAM do GS) pronto para VU1Motor_Reflexo
 *      — brilho Blinn-Phong por pixel real no Graphics Synthesizer a 60 FPS!
 */
#ifndef PS2_BLINN_BUMP_PS2_H
#define PS2_BLINN_BUMP_PS2_H

#include <stdint.h>
#include <stddef.h>

#define BLINN_MATCAP_LADO     64
#define BLINN_NORMAL_MAX_LADO 64
#define BLINN_MAX_NORMAIS     16
#define BLINN_SHININESS_MIN   2.0f
#define BLINN_SHININESS_MAX   128.0f

/* Origem do normal map aplicado em BlinnBump_AplicarMalha */
enum {
    BLINN_ORIGEM_AUTO       = 0, /* PC (g_NormaisIa / registrado) -> textura indexada (Sobel) -> procedural */
    BLINN_ORIGEM_PC         = 1, /* somente normal map do PC; sem ele cai para procedural */
    BLINN_ORIGEM_TEXTURA    = 2, /* sempre deriva Sobel 3x3 toroidal da própria textura do modelo */
    BLINN_ORIGEM_PROCEDURAL = 3  /* força micro-relevo procedural */
};

/* Normal map compacto tangent-space RGB empacotado no build (src/colisoes_ia.c, símbolos fracos) */
typedef struct {
    const char *modelo;
    int largura;
    int altura;
    const uint8_t *rgb;
} Ps2NormalIa;

extern const Ps2NormalIa g_NormaisIa[] __attribute__((weak));
extern const int g_NormaisIaCount __attribute__((weak));

typedef struct __attribute__((aligned(16))) {
    float forca;      /* Intensidade especular (0.0 = desligado .. 2.0) */
    float brilho;     /* Expoente Blinn-Phong (2.0 .. 128.0) */
    float bump;       /* Intensidade da perturbação bump tangent-space (0.0 .. 2.0) */
    float fresnel;    /* Intensidade de Fresnel Schlick rasante (0.0 .. 1.0) */
    float cor[3];     /* Cor do reflexo especular (0.0 .. 2.0) */
    float escala_uv;  /* Escala de frequência UV do micro-relevo (padrão 1.0) */
} VktBlinnMaterial;

typedef struct __attribute__((aligned(16))) {
    float t[3];       /* Tangente unitária */
    float handedness; /* +1.0 ou -1.0 para UVs espelhados */
    float b[3];       /* Bitangente unitária */
    float pad;
} VktTangente16;

/* Estado global de iluminação/câmera para Blinn-Phong (controlável via Lua ou lido de Luz_Ler) */
void BlinnBump_Limpar(void);
void BlinnBump_DefinirLuz(float dx, float dy, float dz, float r, float g, float b);
void BlinnBump_DefinirCamera(float x, float y, float z);
int  BlinnBump_Versao(void);
void BlinnBump_MarcarAlterado(void);

/* Matemática rápida sem powf */
float BlinnBump_PowRapido(float base, float exp_val);
float BlinnBump_FresnelSchlick(float n_dot_v, float f0);
float BlinnBump_RugosidadeParaBrilho(float rugosidade);

/* Avaliação escalar Blinn-Phong completa (retorna rgb somado em out_spec[3]) */
void BlinnBump_AvaliarVertice(const float normal[3], const float view_dir[3],
                              const float light_dir[3], const float light_rgb[3],
                              const VktBlinnMaterial *mat, float out_spec[3]);

/* Base TBN por triângulo (3 vértices consecutivos) e por malha */
int BlinnBump_CalcularTBNTriangulo(const float p0[3], const float p1[3], const float p2[3],
                                   const float uv0[2], const float uv1[2], const float uv2[2],
                                   const float n_ref[3], VktTangente16 *out_tb);

/* Bump mapping no espaço tangente: perturba normal com normal map (ou micro-relevo toroidal se tex_rgb == NULL) */
void BlinnBump_AmostrarNormalTS(const uint8_t *normal_rgb, int largura, int altura,
                                float u, float v, float forca_bump, float out_n_ts[3]);

/* Deslocamento de UV para Emboss Bump Mapping em 2 passes no Graphics Synthesizer */
void BlinnBump_DeslocamentoEmbossUV(const float t[3], const float b[3], const float light_dir[3],
                                    float escala_uv, float *out_du, float *out_dv);

/* Conversor Sobel 3×3 Heightmap 8-bit → Normal Map Tangent-Space RGB (tiling toroidal sem costuras) */
int BlinnBump_HeightParaNormal(const uint8_t *height, int largura, int altura,
                               float forca, uint8_t *out_normal_rgb);

/* Aplicação em lote sobre malha de mundo.c (stride 4 floats em pos, nrm, st e cor) */
void BlinnBump_AplicarMalha(float (*cor_rgba)[4], const float (*pos)[4],
                            const float (*nrm)[4], const float (*st)[4], int verts,
                            const VktBlinnMaterial *mat, const uint8_t *normal_rgb, int nm_w, int nm_h);

/* Gera textura RGBA32 64×64 (16 KB) com lóbulo Blinn-Phong + Fresnel para 2º passe VU1Motor_Reflexo */
void BlinnBump_GerarMatcap64(uint32_t *out_rgba, float brilho, float forca, float fresnel,
                             float sr, float sg, float sb);

/* Origem e registro de normal maps reais por objeto (zero malloc em runtime) */
void BlinnBump_DefinirOrigem(int modo);
int  BlinnBump_OrigemAtual(void);
int  BlinnBump_RegistrarNormal(const char *modelo, const uint8_t *rgb, int largura, int altura);
void BlinnBump_LimparNormais(void);
const uint8_t *BlinnBump_BuscarNormal(const char *modelo, int *out_w, int *out_h, const char **out_fonte);
const uint8_t *BlinnBump_DerivarDePaleta(const char *chave, const uint8_t *tex, const unsigned int *clut,
                                         int tex_lado, int tex_bits, float forca, int *out_w, int *out_h);

/* Autoteste de boot dev (desligado em PS2_ENTREGA) — verifica zero malloc, TBN, Sobel, Blinn e Emboss */
int BlinnBump_Teste(char *msg, int max);
/* Autoteste BLINNNORMALTEST — valida normal map real registrado, Sobel CSM1 8-bit / 4-bit e diferença vs NULL */
int BlinnBump_TesteNormalReal(char *msg, int max);

#endif
