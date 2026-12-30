#include "reflexo.h"
#include "blinn_bump_ps2.h"

#include <math.h>

static u32 s_tex[REFLEXO_TEX_LADO * REFLEXO_TEX_LADO] __attribute__((aligned(64)));
static int s_tex_pronta;
static int s_tex_versao = 1;

const float REFLEXO_ESCALA[4] __attribute__((aligned(16))) = { 0.5f, -0.5f, 0.0f, 0.0f };
const float REFLEXO_DESLOC[4] __attribute__((aligned(16))) = { 0.5f, 0.5f, 0.0f, 0.0f };

/* as cores do mapa: o céu (com a normal para cima a partir de ny = 0,4 ele é chapado), o horizonte e o chão */
static const float CEU[3] = { 150.0f, 180.0f, 230.0f }, HORIZONTE[3] = { 230.0f, 230.0f, 220.0f }, CHAO[3] = { 70.0f, 60.0f, 50.0f },
                   FUNDO[3] = { 40.0f, 35.0f, 30.0f };

static float Mistura(float a, float b, float f) { return a + (b - a) * f; }

const u32 *Reflexo_Textura(void)
{
    if (!s_tex_pronta) {
        for (int y = 0; y < REFLEXO_TEX_LADO; y++)
            for (int x = 0; x < REFLEXO_TEX_LADO; x++) {
                /* o texel volta para a normal na câmera: nx = 2S - 1, ny = 1 - 2T; fora do círculo, a borda */
                float nx = ((float)x + 0.5f) / (REFLEXO_TEX_LADO / 2) - 1.0f, ny = 1.0f - ((float)y + 0.5f) / (REFLEXO_TEX_LADO / 2);
                float r = sqrtf(nx * nx + ny * ny);
                if (r > 1.0f) ny /= r;
                float c[3];
                for (int e = 0; e < 3; e++) {
                    if (ny >= 0.4f) c[e] = CEU[e];
                    else if (ny >= 0.0f) c[e] = Mistura(HORIZONTE[e], CEU[e], ny / 0.4f);
                    else if (ny >= -0.15f) c[e] = Mistura(HORIZONTE[e], CHAO[e], -ny / 0.15f);
                    else c[e] = Mistura(CHAO[e], FUNDO[e], (-ny - 0.15f) / 0.85f);
                }
                s_tex[y * REFLEXO_TEX_LADO + x] = (u32)c[0] | ((u32)c[1] << 8) | ((u32)c[2] << 16) | (0x80u << 24);
            }
        s_tex_pronta = 1;
    }
    return s_tex;
}

void Reflexo_UsarBlinn(float brilho, float forca, float fresnel, float sr, float sg, float sb)
{
    BlinnBump_GerarMatcap64((uint32_t *)s_tex, brilho, forca, fresnel, sr, sg, sb);
    s_tex_pronta = 1;
    s_tex_versao++;
}

void Reflexo_UsarPadrao(void)
{
    s_tex_pronta = 0;
    (void)Reflexo_Textura();
    s_tex_versao++;
}

int Reflexo_Versao(void) { return s_tex_versao; }

void Reflexo_ST(const float *rot, const float *nrm, float *s, float *t)
{
    float nx = rot[0] * nrm[0] + rot[4] * nrm[1] + rot[8] * nrm[2];
    float ny = rot[1] * nrm[0] + rot[5] * nrm[1] + rot[9] * nrm[2];
    *s = nx * REFLEXO_ESCALA[0] + REFLEXO_DESLOC[0];
    *t = ny * REFLEXO_ESCALA[1] + REFLEXO_DESLOC[1];
}
