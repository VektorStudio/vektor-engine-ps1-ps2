#include "sprite3d.h"

#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

typedef struct {
    int vivo;
    const Ps2SpriteIa *atlas;
    int indice;          /* o número do atlas no g_SpritesIa (o do teste: SPR_ATLAS_MAX) */
    float x, y, z, altura;
    int modo;
    int ini, n, fps, quadro; /* n = os quadros de uma direção */
    int direcoes;            /* 1 = sem direções (DT-340) */
    float frente;            /* graus no chão (0 = +Z, 90 = +X) */
    float t;
} Sprite;

static Sprite s_spr[SPR_MAX];
static float s_cam_x, s_cam_z; /* a câmera no mundo (Spr_Camera) */

void Spr_Limpar(void) { memset(s_spr, 0, sizeof s_spr); }

int Spr_Atlas(const char *nome)
{
    for (int i = 0; i < g_SpritesIaCount && i < SPR_ATLAS_MAX; i++)
        if (g_SpritesIa[i].nome && strcmp(g_SpritesIa[i].nome, nome) == 0) return i;
    return -1;
}

static int CriarCom(const Ps2SpriteIa *a, int indice, float x, float y, float z, float altura)
{
    if (!a || a->quadros <= 0) return -1;
    for (int i = 0; i < SPR_MAX; i++)
        if (!s_spr[i].vivo) {
            Sprite *s = &s_spr[i];
            memset(s, 0, sizeof *s);
            s->vivo = 1;
            s->atlas = a;
            s->indice = indice;
            s->x = x;
            s->y = y;
            s->z = z;
            s->altura = altura > 0.0f ? altura : (a->altura > 0.0f ? a->altura : 1.0f);
            s->modo = a->modo;
            s->ini = 0;
            s->direcoes = a->direcoes > 1 && a->quadros % a->direcoes == 0 ? a->direcoes : 1;
            s->n = a->quadros / s->direcoes;
            s->fps = a->fps;
            return i;
        }
    return -1;
}

int Spr_Criar(int atlas, float x, float y, float z, float altura)
{
    if (atlas < 0 || atlas >= g_SpritesIaCount || atlas >= SPR_ATLAS_MAX) return -1;
    return CriarCom(&g_SpritesIa[atlas], atlas, x, y, z, altura);
}

static Sprite *Pegar(int id) { return id >= 0 && id < SPR_MAX && s_spr[id].vivo ? &s_spr[id] : 0; }

void Spr_Apagar(int id)
{
    Sprite *s = Pegar(id);
    if (s) s->vivo = 0;
}

int Spr_Mover(int id, float x, float y, float z)
{
    Sprite *s = Pegar(id);
    if (!s) return 0;
    s->x = x;
    s->y = y;
    s->z = z;
    return 1;
}

int Spr_Quadro(int id, int q)
{
    Sprite *s = Pegar(id);
    if (!s || q < 0 || q >= s->atlas->quadros / s->direcoes) return 0;
    s->quadro = q;
    s->fps = 0;
    return 1;
}

int Spr_Animar(int id, int ini, int n, int fps)
{
    Sprite *s = Pegar(id);
    if (!s || ini < 0 || n <= 0 || ini + n > s->atlas->quadros / s->direcoes || fps < 0) return 0;
    s->ini = ini;
    s->n = n;
    s->fps = fps;
    s->t = 0.0f;
    s->quadro = ini;
    return 1;
}

int Spr_Frente(int id, float graus)
{
    Sprite *s = Pegar(id);
    if (!s) return 0;
    graus = fmodf(graus, 360.0f);
    s->frente = graus < 0.0f ? graus + 360.0f : graus;
    return 1;
}

void Spr_Camera(const float *wv)
{
    /* v' = v * M (as linhas 0 a 2 são a rotação, a 3 a translação): a câmera c tem c * R + t = 0, c = -t * R transposta */
    s_cam_x = -(wv[12] * wv[0] + wv[13] * wv[1] + wv[14] * wv[2]);
    s_cam_z = -(wv[12] * wv[8] + wv[13] * wv[9] + wv[14] * wv[10]);
}

/* A direção (0..direcoes-1) para a câmera em (dx, dz) a partir do pé, com a frente em graus. */
static int Spr_DirecaoDaCamera(int direcoes, float frente_graus, float dx, float dz)
{
    if (direcoes <= 1) return 0;
    /* o ângulo da câmera em volta do sprite (0 = na frente dele, 90 = no lado +X), como o render3d desenha */
    float rel = atan2f(dx, dz) * 57.2957795f - frente_graus;
    rel = fmodf(rel, 360.0f);
    if (rel < 0.0f) rel += 360.0f;
    if (direcoes == 2) return rel > 0.0f && rel < 180.0f ? 1 : 0; /* 0 = direita (câmera a 270), 1 = esquerda (a 90) */
    float passo = 360.0f / (float)direcoes;
    return (int)((rel + passo * 0.5f) / passo) % direcoes;
}

int Spr_Modo(int id, int modo)
{
    Sprite *s = Pegar(id);
    if (!s || (modo != SPR_CILINDRICO && modo != SPR_ESFERICO)) return 0;
    s->modo = modo;
    return 1;
}

void Spr_Passo(float dt)
{
    for (int i = 0; i < SPR_MAX; i++) {
        Sprite *s = &s_spr[i];
        if (!s->vivo || s->fps <= 0 || s->n <= 1) continue;
        s->t += dt;
        float ciclo = (float)s->n / (float)s->fps;
        while (s->t >= ciclo) s->t -= ciclo;
        int k = (int)(s->t * (float)s->fps);
        if (k >= s->n) k = s->n - 1;
        s->quadro = s->ini + k;
    }
}

int Spr_Vivos(void)
{
    int n = 0;
    for (int i = 0; i < SPR_MAX; i++) n += s_spr[i].vivo;
    return n;
}

static void Normal(float *v)
{
    float t = sqrtf(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
    if (t > 1e-6f)
        for (int e = 0; e < 3; e++) v[e] /= t;
}

void Spr_Eixos(const float *world_view, float *lado, float *alto)
{
    for (int e = 0; e < 3; e++) {
        lado[e] = world_view[e * 4];
        alto[e] = world_view[e * 4 + 1];
    }
    Normal(lado);
    Normal(alto);
    if (alto[1] < 0.0f)
        for (int e = 0; e < 3; e++) alto[e] = -alto[e];
}

int Spr_Cantos(int i, const float *lado, const float *alto, VECTOR cantos[4], float uv[4])
{
    const Sprite *s = 0;
    for (int k = 0, vistos = 0; k < SPR_MAX; k++)
        if (s_spr[k].vivo && vistos++ == i) {
            s = &s_spr[k];
            break;
        }
    if (!s) return -1;
    const Ps2SpriteIa *a = s->atlas;
    int q = s->quadro < s->n ? s->quadro : 0;
    if (s->direcoes > 1) q += Spr_DirecaoDaCamera(s->direcoes, s->frente, s_cam_x - s->x, s_cam_z - s->z) * s->n;
    const unsigned short *r = a->ret + 4 * q;
    float lt = (float)a->lado;
    uv[0] = (float)r[0] / lt;
    uv[1] = (float)r[1] / lt;
    uv[2] = (float)(r[0] + r[2]) / lt;
    uv[3] = (float)(r[1] + r[3]) / lt;
    float h = s->altura, w = r[3] ? h * (float)r[2] / (float)r[3] : h;
    float ld[3], al[3];
    if (s->modo == SPR_CILINDRICO) {
        /* só em volta do eixo Y: o lado no chão e o alto na vertical */
        ld[0] = lado[0];
        ld[1] = 0.0f;
        ld[2] = lado[2];
        if (ld[0] * ld[0] + ld[2] * ld[2] < 1e-8f) ld[0] = 1.0f;
        Normal(ld);
        al[0] = 0.0f;
        al[1] = 1.0f;
        al[2] = 0.0f;
    } else {
        for (int e = 0; e < 3; e++) {
            ld[e] = lado[e];
            al[e] = alto[e];
        }
    }
    const float p[3] = { s->x, s->y, s->z };
    for (int e = 0; e < 3; e++) {
        float esq = p[e] - ld[e] * w * 0.5f, dir = p[e] + ld[e] * w * 0.5f;
        cantos[0][e] = esq;
        cantos[1][e] = esq + al[e] * h;
        cantos[2][e] = dir;
        cantos[3][e] = dir + al[e] * h;
    }
    for (int c = 0; c < 4; c++) cantos[c][3] = 1.0f;
    return s->indice;
}

/* o FTOI4 da VU1 (o mesmo das partículas): x 16 e corta para o inteiro de 32 bits */
static u32 Ftoi4(float v)
{
    float f = v * 16.0f;
    if (f >= 2147483520.0f) return 0x7FFFFFFFu;
    if (f <= -2147483648.0f) return 0x80000000u;
    return (u32)(s32)f;
}

int Spr_Projetar(MATRIX m, const VECTOR cantos[4], const float uv[4], int z16, u32 saida[12][4])
{
    const float vz = z16 ? 32767.0f / 16.0f : 67108864.0f;
    /* o UV de cada canto na ordem da faixa: baixo-esquerda, cima-esquerda, baixo-direita, cima-direita */
    const float us[4] = { uv[0], uv[0], uv[2], uv[2] }, vs[4] = { uv[3], uv[1], uv[3], uv[1] };
    for (int c = 0; c < 4; c++) {
        float h[4];
        for (int e = 0; e < 4; e++) h[e] = m[e] * cantos[c][0] + m[4 + e] * cantos[c][1] + m[8 + e] * cantos[c][2] + m[12 + e];
        float w = h[3];
        if (!(w > 1e-6f) || fabsf(h[0]) > w || fabsf(h[1]) > w || fabsf(h[2]) > w) return 0;
        float q = 1.0f / w;
        u32 *st = saida[3 * c], *rgba = saida[3 * c + 1], *xyz = saida[3 * c + 2];
        float stq[4] = { us[c] * q, vs[c] * q, q, 0.0f };
        memcpy(st, stq, 16);
        rgba[0] = rgba[1] = rgba[2] = rgba[3] = 0x80;
        xyz[0] = Ftoi4(h[0] * q * 2048.0f + 2048.0f);
        xyz[1] = Ftoi4(h[1] * q * -2048.0f + 2048.0f);
        xyz[2] = Ftoi4(h[2] * q * vz + vz);
        xyz[3] = 0;
    }
    return 1;
}

/* ------------------------------------------------------------------ o teste */

/* o atlas do teste: 32x32, 4 quadros de 8x16 lado a lado (só a tabela importa aqui) */
static const unsigned short s_ret_teste[4 * 4] = { 0, 0, 8, 16, 8, 0, 8, 16, 16, 0, 8, 16, 24, 0, 8, 16 };
static const Ps2SpriteIa s_atlas_teste = { "teste", 32, 0, 0, 4, s_ret_teste, 2.0f, 10, SPR_CILINDRICO, 1 };
/* DT-340: 8 direções x 2 quadros (16 quadros de 8x16, 4 por linha, 4 linhas num atlas de 32x64) */
static const unsigned short s_ret_dir[16 * 4] = { 0, 0, 8, 16, 8, 0, 8, 16, 16, 0, 8, 16, 24, 0, 8, 16, 0, 16, 8, 16, 8, 16, 8, 16, 16, 16, 8, 16, 24, 16, 8, 16,
                                                  0, 32, 8, 16, 8, 32, 8, 16, 16, 32, 8, 16, 24, 32, 8, 16, 0, 48, 8, 16, 8, 48, 8, 16, 16, 48, 8, 16, 24, 48, 8, 16 };
static const Ps2SpriteIa s_atlas_dir = { "dir8", 64, 0, 0, 16, s_ret_dir, 2.0f, 10, SPR_CILINDRICO, 8 };

int Spr_Teste(char *msg, int max)
{
    Sprite antes[SPR_MAX];
    memcpy(antes, s_spr, sizeof antes);
    Spr_Limpar();
    int erros = 0;
    /* a câmera olhando 45 graus para baixo (a rotação em volta do X): a coluna 0 = (1, 0, 0), a 1 = (0, c, -s) */
    const float c45 = 0.70710678f;
    const float wv[16] = { 1, 0, 0, 0, 0, c45, c45, 0, 0, -c45, c45, 0, 0, 0, 0, 1 };
    float lado[3], alto[3];
    Spr_Eixos(wv, lado, alto);
    int id = CriarCom(&s_atlas_teste, SPR_ATLAS_MAX, 1.0f, 0.0f, -5.0f, 0.0f);
    VECTOR c[4];
    float uv[4];
    int at = Spr_Cantos(0, lado, alto, c, uv);
    /* cilíndrico: em pé (o de cima bem em cima do de baixo), 2 m de alto (o padrão do atlas), 1 m de largura (8x16) */
    float alt_cil = c[1][1] - c[0][1], larg = c[2][0] - c[0][0];
    int cil_ok = at == SPR_ATLAS_MAX && fabsf(c[1][0] - c[0][0]) < 1e-5f && fabsf(c[1][2] - c[0][2]) < 1e-5f && fabsf(alt_cil - 2.0f) < 1e-4f &&
                 fabsf(larg - 1.0f) < 1e-4f && fabsf(c[0][0] + c[2][0] - 2.0f) < 1e-4f && uv[0] == 0.0f && uv[2] == 0.25f && uv[3] == 0.5f;
    erros += !cil_ok;
    /* esférico: de frente para a tela (o alto inclinado como a câmera: o de cima vai para trás) */
    Spr_Modo(id, SPR_ESFERICO);
    Spr_Cantos(0, lado, alto, c, uv);
    int esf_ok = fabsf((c[1][1] - c[0][1]) - 2.0f * c45) < 1e-4f && fabsf((c[1][2] - c[0][2]) + 2.0f * c45) < 1e-4f;
    erros += !esf_ok;
    /* a animação: 10 por segundo, 4 quadros; 0,25 s = o quadro 2; mais 0,2 s = 0,45 s = o 4 = o 0 de novo (a volta) */
    Spr_Passo(0.25f);
    Spr_Cantos(0, lado, alto, c, uv);
    int q_a = (int)(uv[0] * 32.0f + 0.5f) / 8;
    Spr_Passo(0.2f);
    Spr_Cantos(0, lado, alto, c, uv);
    int q_b = (int)(uv[0] * 32.0f + 0.5f) / 8;
    Spr_Quadro(id, 3);
    Spr_Passo(1.0f);
    Spr_Cantos(0, lado, alto, c, uv);
    int q_c = (int)(uv[0] * 32.0f + 0.5f) / 8;
    erros += q_a != 2 || q_b != 0 || q_c != 3;
    /* a projeção: a matriz que põe x, y direto na tela (w = 1): o centro em 2048 e o canto da direita à direita; atrás da
     * câmera (w < 0): recusado */
    Spr_Modo(id, SPR_CILINDRICO);
    Spr_Mover(id, 0.0f, 0.0f, 0.0f);
    Spr_Cantos(0, lado, alto, c, uv);
    static u32 saida[12][4] __attribute__((aligned(16)));
    MATRIX tela __attribute__((aligned(16))) = { 0.01f, 0, 0, 0, 0, 0.01f, 0, 0, 0, 0, 0.01f, 0, 0, 0, 0.5f, 1.0f };
    int proj = Spr_Projetar(tela, (const VECTOR *)c, uv, 0, saida);
    s32 xe = (s32)saida[2][0], xd = (s32)saida[8][0], yb = (s32)saida[2][1], yc = (s32)saida[5][1];
    int proj_ok = proj && xe < 2048 * 16 && xd > 2048 * 16 && abs(xe + xd - 2 * 2048 * 16) <= 1 && yc < yb && yb == 2048 * 16;
    erros += !proj_ok;
    MATRIX atras __attribute__((aligned(16))) = { 0.01f, 0, 0, 0, 0, 0.01f, 0, 0, 0, 0, 0.01f, 0, 0, 0, 0.5f, -1.0f };
    int atras_ok = !Spr_Projetar(atras, (const VECTOR *)c, uv, 0, saida);
    erros += !atras_ok;
    /* o máximo */
    Spr_Limpar();
    int feitos = 0;
    for (int k = 0; k < SPR_MAX + 5; k++) feitos += CriarCom(&s_atlas_teste, SPR_ATLAS_MAX, 0, 0, 0, 1.0f) >= 0;
    int cheio = Spr_Vivos();
    Spr_Limpar();
    erros += feitos != SPR_MAX || cheio != SPR_MAX || Spr_Vivos() != 0 || Spr_Criar(-1, 0, 0, 0, 1) != -1;
    /* DT-340: a direção pelo ângulo da câmera (frente +Z: a câmera em +Z vê a d0, em +X a d2, atrás a d4, em -X a d6, na
     * diagonal a d1; virado 90 graus, em +X a d0; com 2, +X = esquerda) e o quadro desenhado: a câmera da matriz em
     * (10, 0, 0) olhando o sprite na origem vê a d2, o quadro 0 dela = o retângulo 4 (0, 16) */
    int dirs_ok = Spr_DirecaoDaCamera(8, 0, 0, 5) == 0 && Spr_DirecaoDaCamera(8, 0, 5, 0) == 2 && Spr_DirecaoDaCamera(8, 0, 0, -5) == 4 &&
                  Spr_DirecaoDaCamera(8, 0, -5, 0) == 6 && Spr_DirecaoDaCamera(8, 0, 3, 3) == 1 && Spr_DirecaoDaCamera(8, 90, 5, 0) == 0 &&
                  Spr_DirecaoDaCamera(2, 0, 5, 0) == 1 && Spr_DirecaoDaCamera(1, 0, 5, 0) == 0;
    int idd = CriarCom(&s_atlas_dir, SPR_ATLAS_MAX, 0, 0, 0, 1.0f);
    const float cam10[16] = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, -10, 0, 0, 1 }; /* v' = v + (-10, 0, 0): a câmera em x = 10 */
    Spr_Camera(cam10);
    Spr_Cantos(0, lado, alto, c, uv);
    int dir_quadro = (int)(uv[0] * 64.0f + 0.5f) / 8 + 4 * ((int)(uv[1] * 64.0f + 0.5f) / 16);
    int dir_n = idd >= 0 && s_spr[idd].n == 2 && Spr_Quadro(idd, 1) && !Spr_Quadro(idd, 2);
    dirs_ok = dirs_ok && dir_quadro == 4 && dir_n;
    erros += !dirs_ok;
    Spr_Limpar();
    memcpy(s_spr, antes, sizeof antes);
    snprintf(msg, (size_t)max, "cilindrico em pe com a camera a 45 graus %s (alto %.3f, largo %.3f); esferico inclinado %s; quadros pelo tempo %d, %d e parado %d (esperado 2, 0, 3); projecao %s, atras da camera %s; %d de %d criados; direcoes pela camera %s (quadro %d)",
             cil_ok ? "sim" : "NAO", (double)alt_cil, (double)larg, esf_ok ? "sim" : "NAO", q_a, q_b, q_c, proj_ok ? "certa" : "ERRADA", atras_ok ? "recusada" : "ACEITA", feitos, SPR_MAX + 5, dirs_ok ? "certas" : "ERRADAS", dir_quadro);
    return erros == 0;
}
