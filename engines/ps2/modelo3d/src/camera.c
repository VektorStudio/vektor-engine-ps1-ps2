#include "camera.h"

#include <stdio.h>
#include <string.h>
#include <math.h>
#include <tamtypes.h>
#include <math3d.h>
#include <libpad.h>

typedef struct {
    float min[3], max[3];
    int modo, n, fundo;
    float p[CAMERA_PONTOS][3];
} Zona;

static Zona s_z[CAMERA_ZONAS];
static int s_n, s_fundo_atual = -1;
/* a câmera suave: a posição e o alvo de agora (e se já começou) */
static float s_pos[3], s_alvo[3];
static int s_ativa, s_modo_antes = CAMERA_SEGUE;
static float s_primeira, s_pitch; /* HE18: a altura dos olhos (0 = terceira pessoa) e o pitch da mira */

static float s_ombro[3]; /* RV1: a distância atrás, a altura e o lado (a distância 0 = desligada) */

void Camera_Ombro(float distancia, float altura, float lado)
{
    s_ombro[0] = distancia > 0.0f ? distancia : 0.0f;
    s_ombro[1] = altura;
    s_ombro[2] = lado;
}
int Camera_OmbroLigada(void) { return s_ombro[0] > 0.0f; }

float Camera_Laser(const float *pos, const float *rot, const float *origem, float max,
                   float (*raio)(const float *de, const float *dir, float max, float *normal), float *ponto, int *bateu)
{
    float nrm[3], cp = cosf(rot[0]);
    const float dir[3] = { -cp * sinf(rot[1]), sinf(rot[0]), -cp * cosf(rot[1]) };
    float d = raio(pos, dir, max, nrm);
    int b = d >= 0.0f;
    if (!b) d = max;
    float cano[3], tam = 0.0f;
    for (int e = 0; e < 3; e++) {
        ponto[e] = pos[e] + dir[e] * d;
        cano[e] = ponto[e] - origem[e];
        tam += cano[e] * cano[e];
    }
    tam = sqrtf(tam);
    if (tam > 1e-4f) {
        /* do cano até o ponto: o que estiver no caminho para o laser antes */
        for (int e = 0; e < 3; e++) cano[e] /= tam;
        float d2 = raio(origem, cano, tam, nrm);
        if (d2 >= 0.0f && d2 < tam - 0.02f) {
            for (int e = 0; e < 3; e++) ponto[e] = origem[e] + cano[e] * d2;
            tam = d2;
            b = 1;
        }
    }
    if (bateu) *bateu = b;
    return tam;
}

void Camera_PrimeiraPessoa(float altura) { s_primeira = altura > 0.0f ? altura : 0.0f; }
float Camera_PrimeiraAltura(void) { return s_primeira; }
void Camera_Pitch(float pitch)
{
    s_pitch = pitch > CAMERA_PITCH_MAX ? CAMERA_PITCH_MAX : (pitch < -CAMERA_PITCH_MAX ? -CAMERA_PITCH_MAX : pitch);
}

static void Copia(float *a, const float *b)
{
    a[0] = b[0];
    a[1] = b[1];
    a[2] = b[2];
}

static int Nova(const float *min, const float *max, int modo)
{
    if (s_n >= CAMERA_ZONAS) return -1;
    Zona *z = &s_z[s_n];
    memset(z, 0, sizeof *z);
    for (int e = 0; e < 3; e++) {
        z->min[e] = min[e] < max[e] ? min[e] : max[e];
        z->max[e] = min[e] < max[e] ? max[e] : min[e];
    }
    z->modo = modo;
    return s_n++;
}

int Camera_Fixa(const float *min, const float *max, const float *ponto)
{
    int i = Nova(min, max, CAMERA_FIXA);
    if (i < 0) return 0;
    Copia(s_z[i].p[0], ponto);
    s_z[i].n = 1;
    return 1;
}

int Camera_Trilho(const float *min, const float *max, const float *pontos, int n)
{
    if (n < 2 || n > CAMERA_PONTOS) return 0;
    int i = Nova(min, max, CAMERA_TRILHO);
    if (i < 0) return 0;
    for (int k = 0; k < n; k++) Copia(s_z[i].p[k], pontos + 3 * k);
    s_z[i].n = n;
    return 1;
}

int Camera_FundoZona(const float *min, const float *max, const float *pos, const float *alvo, int fundo)
{
    int i = Nova(min, max, CAMERA_FUNDO);
    if (i < 0) return 0;
    Copia(s_z[i].p[0], pos);
    Copia(s_z[i].p[1], alvo);
    s_z[i].n = 2;
    s_z[i].fundo = fundo;
    return 1;
}

int Camera_FundoAtual(void) { return s_fundo_atual; }

void Camera_Limpar(void)
{
    s_n = 0;
    s_fundo_atual = -1;
}

void Camera_Olhar(const float *olho, const float *alvo, float *pitch, float *yaw)
{
    /* a câmera da engine com o yaw y e o pitch p olha para (-sen y cos p, sen p, -cos y cos p) */
    float dx = alvo[0] - olho[0], dy = alvo[1] - olho[1], dz = alvo[2] - olho[2];
    *yaw = atan2f(-dx, -dz);
    *pitch = atan2f(dy, sqrtf(dx * dx + dz * dz));
}

/* o ponto do trilho mais perto do jogador: o segmento e a fração pela projeção, a posição pela Catmull-Rom */
static void PontoTrilho(const Zona *z, const float *j, float *saida)
{
    int melhor = 0;
    float melhor_d = 1e30f, melhor_u = 0.0f;
    for (int i = 0; i + 1 < z->n; i++) {
        const float *a = z->p[i], *b = z->p[i + 1];
        float ab[3] = { b[0] - a[0], b[1] - a[1], b[2] - a[2] }, aj[3] = { j[0] - a[0], j[1] - a[1], j[2] - a[2] };
        float l2 = ab[0] * ab[0] + ab[1] * ab[1] + ab[2] * ab[2];
        float u = l2 > 0.0f ? (aj[0] * ab[0] + aj[1] * ab[1] + aj[2] * ab[2]) / l2 : 0.0f;
        if (u < 0.0f) u = 0.0f;
        if (u > 1.0f) u = 1.0f;
        float d = 0.0f;
        for (int e = 0; e < 3; e++) {
            float q = a[e] + ab[e] * u - j[e];
            d += q * q;
        }
        if (d < melhor_d) {
            melhor_d = d;
            melhor = i;
            melhor_u = u;
        }
    }
    const float *p0 = z->p[melhor > 0 ? melhor - 1 : melhor], *p1 = z->p[melhor], *p2 = z->p[melhor + 1],
                *p3 = z->p[melhor + 2 < z->n ? melhor + 2 : melhor + 1];
    float u = melhor_u, u2 = u * u, u3 = u2 * u;
    for (int e = 0; e < 3; e++)
        saida[e] = 0.5f * ((2.0f * p1[e]) + (-p0[e] + p2[e]) * u + (2.0f * p0[e] - 5.0f * p1[e] + 4.0f * p2[e] - p3[e]) * u2 +
                           (-p0[e] + 3.0f * p1[e] - 3.0f * p2[e] + p3[e]) * u3);
}

/* item 55, E2: a câmera lateral da luta */
static int s_luta, s_luta_n, s_luta_frente = 1;
static float s_luta_min = 6.0f, s_luta_max = 22.0f, s_luta_margem = 1.5f, s_luta_altura = 1.0f;
static float s_luta_px[2] = { 1000.0f, 1000.0f };
static float s_luta_pes[CAMERA_LUTA_ALVOS][3];

void Camera_Luta(int ligar, float dist_min, float dist_max, float margem, float altura, int frente)
{
    s_luta = ligar;
    if (dist_min > 1.0f) s_luta_min = dist_min;
    if (dist_max > s_luta_min) s_luta_max = dist_max;
    if (margem >= 0.0f) s_luta_margem = margem;
    s_luta_altura = altura;
    s_luta_frente = frente < 0 ? -1 : 1;
}

int Camera_LutaLigada(void) { return s_luta; }

void Camera_LutaEscala(float px_por_m_x, float px_por_m_y)
{
    if (px_por_m_x > 0.0f) s_luta_px[0] = px_por_m_x;
    if (px_por_m_y > 0.0f) s_luta_px[1] = px_por_m_y;
}

void Camera_LutaAlvos(const float (*pes)[3], int n)
{
    s_luta_n = n < 0 ? 0 : (n > CAMERA_LUTA_ALVOS ? CAMERA_LUTA_ALVOS : n);
    for (int k = 0; k < s_luta_n; k++) Copia(s_luta_pes[k], pes[k]);
}

int Camera_LutaQuer(float *pos, float *alvo)
{
    if (s_luta_n <= 0) return 0;
    float x0 = 1e9f, x1 = -1e9f, y0 = 1e9f, y1 = -1e9f, z = 0.0f;
    for (int k = 0; k < s_luta_n; k++) {
        const float *p = s_luta_pes[k];
        if (p[0] < x0) x0 = p[0];
        if (p[0] > x1) x1 = p[0];
        if (p[1] < y0) y0 = p[1];
        if (p[1] + CAMERA_LUTA_ALTURA_CORPO > y1) y1 = p[1] + CAMERA_LUTA_ALTURA_CORPO;
        z += p[2];
    }
    z /= (float)s_luta_n;
    float cx = (x0 + x1) * 0.5f, cy = (y0 + y1) * 0.5f;
    float meia_l = (x1 - x0) * 0.5f + s_luta_margem, meia_a = (y1 - y0) * 0.5f + s_luta_margem * 0.5f;
    /* a d metros, 1 m de lado vira px/d pixels: a meia largura tem de caber em 90% da meia tela (320 x 224) */
    float d = meia_l * s_luta_px[0] / (320.0f * 0.9f), da = meia_a * s_luta_px[1] / (224.0f * 0.9f);
    if (da > d) d = da;
    if (d < s_luta_min) d = s_luta_min;
    if (d > s_luta_max) d = s_luta_max;
    pos[0] = cx;
    pos[1] = cy + s_luta_altura;
    pos[2] = z - (float)s_luta_frente * d;
    alvo[0] = cx;
    alvo[1] = cy;
    alvo[2] = z;
    return 1;
}

/* item 52d: o amortecimento e o olhar adiante (0 e 0 = a câmera de antes) */
static float s_amort, s_adiante;
static float s_seg[3], s_vel[3], s_j_antes[3];
static int s_seg_ok;

void Camera_Suave(float amortecimento, float adiante)
{
    s_amort = amortecimento < 0.0f ? 0.0f : amortecimento > 0.95f ? 0.95f : amortecimento;
    s_adiante = adiante < 0.0f ? 0.0f : adiante > 1.5f ? 1.5f : adiante;
    s_seg_ok = 0;
}

/* o ponto que a câmera segue: corre atrás dos pés (o amortecimento) e vai à frente pela velocidade (o olhar adiante) */
static void Seguir(const float *j, float *saida)
{
    float dx = j[0] - s_seg[0], dy = j[1] - s_seg[1], dz = j[2] - s_seg[2];
    if (!s_seg_ok || dx * dx + dy * dy + dz * dz > 25.0f) {
        /* o começo ou um salto (a troca de sala): vai junto */
        Copia(s_seg, j);
        Copia(s_j_antes, j);
        s_vel[0] = s_vel[1] = s_vel[2] = 0.0f;
        s_seg_ok = 1;
    }
    /* a velocidade no chão (m/s), suavizada (o começo e a parada não dão tranco) */
    for (int e = 0; e < 3; e += 2) s_vel[e] += ((j[e] - s_j_antes[e]) * 60.0f - s_vel[e]) * 0.1f;
    Copia(s_j_antes, j);
    float ad[3] = { s_vel[0] * s_adiante, 0.0f, s_vel[2] * s_adiante };
    float l = sqrtf(ad[0] * ad[0] + ad[2] * ad[2]);
    if (l > 2.5f) {
        ad[0] *= 2.5f / l;
        ad[2] *= 2.5f / l;
    }
    for (int e = 0; e < 3; e++) s_seg[e] += (j[e] + ad[e] - s_seg[e]) * (1.0f - s_amort);
    Copia(saida, s_seg);
}

int Camera_Calcular(const float *j_pes, float yaw, float distancia, float *pos, float *rot, float *yaw_efetivo)
{
    /* a câmera que segue, com o amortecimento e o olhar adiante (item 52d), segue o ponto em vez dos pés */
    float j_seg[3];
    const float *j = j_pes;
    int suave = s_amort > 0.0f || s_adiante > 0.0f;
    if (!suave) s_seg_ok = 0;
    int zona = -1;
    for (int i = 0; i < s_n && zona < 0; i++)
        if (j[0] >= s_z[i].min[0] && j[0] <= s_z[i].max[0] && j[1] >= s_z[i].min[1] && j[1] <= s_z[i].max[1] && j[2] >= s_z[i].min[2] &&
            j[2] <= s_z[i].max[2])
            zona = i;
    int modo = zona < 0 ? CAMERA_SEGUE : s_z[zona].modo;
    float luta_pos[3], luta_alvo[3];
    if (s_luta && Camera_LutaQuer(luta_pos, luta_alvo)) modo = CAMERA_LUTA; /* a luta 2.5D (item 55, E2) manda */
    s_fundo_atual = -1;
    if (modo == CAMERA_FUNDO) {
        /* HE17: o fundo pré-renderizado: a pose exata da imagem, cortando (sem deslizar nem seguir o jogador) */
        const Zona *zf = &s_z[zona];
        Copia(pos, zf->p[0]);
        Camera_Olhar(zf->p[0], zf->p[1], &rot[0], &rot[1]);
        rot[2] = 0.0f;
        *yaw_efetivo = rot[1];
        Copia(s_pos, zf->p[0]);
        Copia(s_alvo, zf->p[1]);
        s_ativa = 1;
        s_modo_antes = CAMERA_FUNDO;
        s_seg_ok = 0;
        s_fundo_atual = zf->fundo;
        return modo;
    }
    if (modo == CAMERA_SEGUE && s_primeira > 0.0f) {
        /* HE18: os olhos do jogador, exatos (sem deslizar: a mira responde no mesmo quadro) */
        pos[0] = j_pes[0];
        pos[1] = j_pes[1] + s_primeira;
        pos[2] = j_pes[2];
        rot[0] = s_pitch;
        rot[1] = yaw;
        rot[2] = 0.0f;
        *yaw_efetivo = yaw;
        Copia(s_pos, pos);
        s_alvo[0] = pos[0] - sinf(yaw);
        s_alvo[1] = pos[1];
        s_alvo[2] = pos[2] - cosf(yaw);
        s_ativa = 1;
        s_modo_antes = CAMERA_SEGUE;
        s_seg_ok = 0;
        return CAMERA_PRIMEIRA;
    }
    if (modo == CAMERA_SEGUE && s_ombro[0] > 0.0f) {
        /* RV1: sobre o ombro, exata (a mira responde no mesmo quadro): atrás (sen yaw, cos yaw) e à direita (cos yaw, -sen yaw) */
        float s = sinf(yaw), c = cosf(yaw);
        pos[0] = j_pes[0] + s_ombro[0] * s + s_ombro[2] * c;
        pos[1] = j_pes[1] + s_ombro[1];
        pos[2] = j_pes[2] + s_ombro[0] * c - s_ombro[2] * s;
        rot[0] = s_pitch;
        rot[1] = yaw;
        rot[2] = 0.0f;
        *yaw_efetivo = yaw;
        Copia(s_pos, pos);
        s_alvo[0] = pos[0] - s;
        s_alvo[1] = pos[1];
        s_alvo[2] = pos[2] - c;
        s_ativa = 1;
        s_modo_antes = CAMERA_SEGUE;
        s_seg_ok = 0;
        return CAMERA_SEGUE;
    }
    if (modo == CAMERA_SEGUE && suave) {
        Seguir(j_pes, j_seg);
        j = j_seg;
    } else s_seg_ok = 0;
    /* o que a câmera quer agora: a posição e o alvo */
    float quer_pos[3], quer_alvo[3] = { j[0], j[1] + 1.0f, j[2] };
    if (modo == CAMERA_LUTA) {
        Copia(quer_pos, luta_pos);
        Copia(quer_alvo, luta_alvo);
    } else if (modo == CAMERA_SEGUE) {
        quer_pos[0] = j[0] + distancia * sinf(yaw);
        quer_pos[1] = j[1] + 3.0f;
        quer_pos[2] = j[2] + distancia * cosf(yaw);
    } else if (modo == CAMERA_FIXA) Copia(quer_pos, s_z[zona].p[0]);
    else PontoTrilho(&s_z[zona], j, quer_pos);
    if (modo == CAMERA_SEGUE && s_modo_antes == CAMERA_SEGUE) {
        /* a câmera de sempre, exata (o pitch fixo de -0,3) */
        Copia(pos, quer_pos);
        rot[0] = -0.3f;
        rot[1] = yaw;
        rot[2] = 0.0f;
        *yaw_efetivo = yaw;
        Copia(s_pos, quer_pos);
        Copia(s_alvo, quer_alvo);
        s_ativa = 1;
        return modo;
    }
    if (!s_ativa) {
        Copia(s_pos, quer_pos);
        Copia(s_alvo, quer_alvo);
        s_ativa = 1;
    }
    /* desliza: 15% por quadro; perto o bastante, chega (e na câmera que segue, volta ao exato) */
    float falta = 0.0f, fr = modo == CAMERA_LUTA ? 0.25f : 0.15f; /* a da luta acompanha mais rápido (os lutadores correm) */
    for (int e = 0; e < 3; e++) {
        s_pos[e] += (quer_pos[e] - s_pos[e]) * fr;
        s_alvo[e] += (quer_alvo[e] - s_alvo[e]) * fr;
        falta += fabsf(quer_pos[e] - s_pos[e]) + fabsf(quer_alvo[e] - s_alvo[e]);
    }
    if (falta < 0.01f) {
        Copia(s_pos, quer_pos);
        Copia(s_alvo, quer_alvo);
        s_modo_antes = modo;
    } else s_modo_antes = modo == CAMERA_SEGUE ? CAMERA_FIXA : modo; /* (ainda chegando) */
    Copia(pos, s_pos);
    Camera_Olhar(s_pos, s_alvo, &rot[0], &rot[1]);
    rot[2] = 0.0f;
    *yaw_efetivo = rot[1];
    return modo;
}

void Camera_AcimaDoChao(float *pos, float *rot, const float *j, float chao)
{
    const float folga = 0.5f;
    if (pos[1] >= chao + folga) return;
    pos[1] = chao + folga;
    const float alvo[3] = { j[0], j[1] + 1.0f, j[2] };
    Camera_Olhar(pos, alvo, &rot[0], &rot[1]);
}

/* PRIMEIRATEST (HE18): os olhos na altura certa, o pitch limitado a 85 graus, um ponto à frente (no yaw e no pitch) no
 * eixo da vista e na frente da câmera, a zona fixa por cima e a volta à terceira pessoa. 1 = certo. */
int Camera_TestePrimeira(char *msg, int max)
{
    int erros = 0;
    Camera_Limpar();
    s_ativa = 0;
    s_modo_antes = CAMERA_SEGUE;
    float pos[3], rot[3], ye;
    const float j[3] = { 2.0f, 0.5f, -3.0f }, yaw = 0.7f;
    Camera_PrimeiraPessoa(1.64f);
    Camera_Pitch(2.0f); /* além do limite */
    int m0 = Camera_Calcular(j, yaw, 8.0f, pos, rot, &ye);
    float pitch_max = rot[0];
    erros += m0 != CAMERA_PRIMEIRA || pos[0] != j[0] || fabsf(pos[1] - (j[1] + 1.64f)) > 1e-5f || pos[2] != j[2] || pitch_max != CAMERA_PITCH_MAX || ye != yaw;
    Camera_Pitch(-2.0f);
    Camera_Calcular(j, yaw, 8.0f, pos, rot, &ye);
    float pitch_min = rot[0];
    erros += pitch_min != -CAMERA_PITCH_MAX;
    /* um ponto 5 m à frente, 0,5 rad para cima: no eixo da vista e na frente (o mesmo sinal de z do alvo da câmera
     * que segue, que está sempre na frente dela) */
    Camera_Pitch(0.5f);
    Camera_Calcular(j, yaw, 8.0f, pos, rot, &ye);
    MATRIX wv;
    VECTOR cp = { pos[0], pos[1], pos[2], 1 }, cr = { rot[0], rot[1], rot[2], 1 }, v, vs;
    VECTOR p = { pos[0] - 5.0f * cosf(0.5f) * sinf(yaw), pos[1] + 5.0f * sinf(0.5f), pos[2] - 5.0f * cosf(0.5f) * cosf(yaw), 1 };
    create_world_view(wv, cp, cr);
    vector_apply(v, p, wv);
    float eixo = fabsf(v[0]) + fabsf(v[1]);
    Camera_PrimeiraPessoa(0.0f);
    s_ativa = 0;
    s_modo_antes = CAMERA_SEGUE;
    Camera_Calcular(j, yaw, 8.0f, pos, rot, &ye);
    VECTOR sp = { pos[0], pos[1], pos[2], 1 }, sr = { rot[0], rot[1], rot[2], 1 }, alvo = { j[0], j[1] + 1.0f, j[2], 1 };
    create_world_view(wv, sp, sr);
    vector_apply(vs, alvo, wv);
    int frente = (v[2] > 0.0f) == (vs[2] > 0.0f);
    erros += eixo > 1e-3f || !frente;
    /* a zona fixa vale por cima da primeira pessoa */
    Camera_PrimeiraPessoa(1.64f);
    const float mn[3] = { 0, -1, -5 }, mx[3] = { 4, 3, -1 }, ponto[3] = { 6, 4, 2 };
    Camera_Fixa(mn, mx, ponto);
    int m1 = Camera_Calcular(j, yaw, 8.0f, pos, rot, &ye);
    Camera_Limpar();
    /* desligada: a terceira pessoa de sempre */
    Camera_PrimeiraPessoa(0.0f);
    Camera_Pitch(0.0f);
    s_ativa = 0;
    s_modo_antes = CAMERA_SEGUE;
    int m2 = Camera_Calcular(j, yaw, 8.0f, pos, rot, &ye);
    erros += m1 != CAMERA_FIXA || m2 != CAMERA_SEGUE || rot[0] != -0.3f;
    snprintf(msg, (size_t)max, "os olhos a %.2f m dos pes; o pitch limitado a %.4f e %.4f rad (85 graus); o ponto a frente a %.5f do eixo da vista e %s; a zona fixa por cima (modo %d) e a volta a terceira pessoa (modo %d)",
             (double)1.64f, (double)pitch_max, (double)pitch_min, (double)eixo, frente ? "na frente" : "ATRAS", m1, m2);
    return erros == 0;
}

/* RV1: o mundo de mentira do OMBROTEST: a parede em z = -10 e, se ligada, a mureta em z = -4 até 1,4 m de altura */
static int s_teste_mureta;
static float RaioOmbroTeste(const float *de, const float *dir, float max, float *normal)
{
    const float zs[2] = { -4.0f, -10.0f };
    float melhor = -1.0f;
    for (int k = 0; k < 2; k++) {
        if (dir[2] >= -1e-6f || de[2] <= zs[k]) continue;
        float t = (zs[k] - de[2]) / dir[2];
        if (t > max || (k == 0 && (!s_teste_mureta || de[1] + dir[1] * t >= 1.4f))) continue;
        if (melhor < 0.0f || t < melhor) melhor = t;
    }
    normal[0] = normal[1] = 0.0f;
    normal[2] = 1.0f;
    return melhor;
}

int Camera_TesteOmbro(char *msg, int max)
{
    int erros = 0;
    Camera_Limpar();
    s_ativa = 0;
    s_modo_antes = CAMERA_SEGUE;
    float pos[3], rot[3], ye;
    const float j[3] = { 2.0f, 0.5f, -3.0f }, yaw = 0.7f, dist = 2.0f, alt = 1.5f, lado = 0.5f;
    Camera_Ombro(dist, alt, lado);
    Camera_Pitch(0.0f);
    int m0 = Camera_Calcular(j, yaw, 8.0f, pos, rot, &ye);
    /* o jogador (na altura da câmera) visto por ela: lado metros para o lado, dist metros à frente, no meio da altura */
    MATRIX wv;
    VECTOR cp = { pos[0], pos[1], pos[2], 1 }, cr = { rot[0], rot[1], rot[2], 1 }, pj = { j[0], j[1] + alt, j[2], 1 }, v;
    create_world_view(wv, cp, cr);
    vector_apply(v, pj, wv);
    erros += m0 != CAMERA_SEGUE || !Camera_OmbroLigada() || fabsf(fabsf(v[0]) - lado) > 1e-3f || fabsf(v[1]) > 1e-3f || fabsf(fabsf(v[2]) - dist) > 1e-3f || ye != yaw;
    Camera_Pitch(0.4f);
    Camera_Calcular(j, yaw, 8.0f, pos, rot, &ye);
    erros += rot[0] != 0.4f || rot[1] != yaw;
    /* o laser: o jogador na origem olhando para -Z; a parede a 10 m; o cano 0,2 m abaixo e 0,3 m ao lado da câmera */
    const float j0[3] = { 0, 0, 0 }, cano[3] = { 0.2f, 1.3f, -0.3f };
    float ponto[3];
    int bateu = 0;
    Camera_Pitch(0.0f);
    Camera_Calcular(j0, 0.0f, 8.0f, pos, rot, &ye);
    s_teste_mureta = 0;
    float d_parede = Camera_Laser(pos, rot, cano, 50.0f, RaioOmbroTeste, ponto, &bateu);
    erros += !bateu || fabsf(ponto[0] - lado) > 1e-3f || fabsf(ponto[1] - alt) > 1e-3f || fabsf(ponto[2] + 10.0f) > 1e-3f || fabsf(d_parede - 9.7067f) > 1e-2f;
    /* fora do alcance: o ponto no fim do alcance, sem bater */
    float d_longe = Camera_Laser(pos, rot, cano, 5.0f, RaioOmbroTeste, ponto, &bateu);
    erros += bateu || fabsf(ponto[2] - (pos[2] - 5.0f)) > 1e-3f || d_longe <= 0.0f;
    /* a mureta que a câmera vê por cima e o cano não: o laser para nela */
    s_teste_mureta = 1;
    float d_mureta = Camera_Laser(pos, rot, cano, 50.0f, RaioOmbroTeste, ponto, &bateu);
    s_teste_mureta = 0;
    erros += !bateu || fabsf(ponto[2] + 4.0f) > 1e-3f || d_mureta >= d_parede;
    /* desligada: a terceira pessoa de sempre */
    Camera_Ombro(0.0f, 0.0f, 0.0f);
    s_ativa = 0;
    s_modo_antes = CAMERA_SEGUE;
    int m1 = Camera_Calcular(j, yaw, 8.0f, pos, rot, &ye);
    erros += m1 != CAMERA_SEGUE || Camera_OmbroLigada() || rot[0] != -0.3f;
    snprintf(msg, (size_t)max, "o jogador a %.3f m do lado e %.3f m a frente da camera (pedido %.1f e %.1f); o pitch da mira vale; o laser na parede a %.3f m do cano, no fim do alcance a %.3f m e na mureta a %.3f m; desligada volta a camera de sempre",
             (double)fabsf(v[0]), (double)fabsf(v[2]), (double)lado, (double)dist, (double)d_parede, (double)d_longe, (double)d_mureta);
    return erros == 0;
}

int Camera_Teste(char *msg, int max)
{
    int erros = 0;
    Camera_Limpar();
    s_ativa = 0;
    s_modo_antes = CAMERA_SEGUE;
    float pos[3], rot[3], ye;
    const float j[3] = { 2.0f, 0.0f, -3.0f };
    /* sem zona: a câmera de antes */
    int m0 = Camera_Calcular(j, 1.0f, 8.0f, pos, rot, &ye);
    erros += m0 != CAMERA_SEGUE || fabsf(pos[0] - (2.0f + 8.0f * sinf(1.0f))) > 1e-5f || fabsf(pos[1] - 3.0f) > 1e-5f || rot[0] != -0.3f || rot[1] != 1.0f;
    /* a zona fixa em volta do jogador: depois de deslizar, parada no ponto e olhando para ele */
    const float mn[3] = { 0, -1, -5 }, mx[3] = { 4, 3, -1 }, ponto[3] = { 6, 4, 2 };
    Camera_Fixa(mn, mx, ponto);
    int quadros = 0, m1 = 0;
    for (; quadros < 200; quadros++) {
        m1 = Camera_Calcular(j, 1.0f, 8.0f, pos, rot, &ye);
        if (pos[0] == ponto[0] && pos[1] == ponto[1] && pos[2] == ponto[2]) break;
    }
    erros += m1 != CAMERA_FIXA || quadros >= 200;
    /* o jogador (o alvo, 1 m acima dos pés) no eixo da vista, pela world_view de verdade */
    VECTOR cp = { pos[0], pos[1], pos[2], 1 }, cr = { rot[0], rot[1], rot[2], 1 }, alvo = { j[0], j[1] + 1.0f, j[2], 1 }, v;
    MATRIX wv;
    create_world_view(wv, cp, cr);
    vector_apply(v, alvo, wv);
    float fora_do_eixo = fabsf(v[0]) + fabsf(v[1]);
    erros += fora_do_eixo > 1e-3f;
    /* o trilho reto em x (de -10 a 10, a 5 m de altura e z = 6): a câmera no x do jogador */
    Camera_Limpar();
    const float tmn[3] = { -20, -5, -20 }, tmx[3] = { 20, 5, 20 }, pts[12] = { -10, 5, 6, -3, 5, 6, 3, 5, 6, 10, 5, 6 };
    Camera_Trilho(tmn, tmx, pts, 4);
    for (int k = 0; k < 200; k++) Camera_Calcular(j, 1.0f, 8.0f, pos, rot, &ye);
    erros += fabsf(pos[0] - j[0]) > 0.05f || fabsf(pos[1] - 5.0f) > 0.01f || fabsf(pos[2] - 6.0f) > 0.01f;
    float trilho_x = pos[0];
    /* saindo de todas as zonas: volta à câmera de sempre, exata */
    Camera_Limpar();
    int volta = 0;
    for (; volta < 300; volta++) {
        Camera_Calcular(j, 1.0f, 8.0f, pos, rot, &ye);
        if (rot[0] == -0.3f && rot[1] == 1.0f) break;
    }
    erros += volta >= 300;
    Camera_Limpar();
    s_ativa = 0;
    s_modo_antes = CAMERA_SEGUE;
    /* dentro do morro (DT-110): o chão 10 m acima da câmera; ela sobe para 0,5 m acima dele e o jogador fica no eixo */
    float cp2[3] = { 10.0f, 3.0f, 0.0f }, cr2[3] = { -0.3f, 1.0f, 0.0f };
    Camera_AcimaDoChao(cp2, cr2, j, 13.0f);
    VECTOR cv = { cp2[0], cp2[1], cp2[2], 1 }, crv = { cr2[0], cr2[1], cr2[2], 1 }, v2;
    create_world_view(wv, cv, crv);
    vector_apply(v2, alvo, wv);
    float morro_eixo = fabsf(v2[0]) + fabsf(v2[1]);
    erros += fabsf(cp2[1] - 13.5f) > 1e-5f || morro_eixo > 1e-3f;
    /* acima do chão: nada muda */
    float cp3[3] = { 10.0f, 3.0f, 0.0f }, cr3[3] = { -0.3f, 1.0f, 0.0f };
    Camera_AcimaDoChao(cp3, cr3, j, 0.0f);
    erros += cp3[1] != 3.0f || cr3[0] != -0.3f || cr3[1] != 1.0f;
    snprintf(msg, (size_t)max, "sem zona a camera de antes; a fixa chegou ao ponto em %d quadros com o jogador a %.4f do eixo da vista; no trilho a camera em x = %.3f (o jogador em 2); de volta a que segue em %d quadros; dentro do morro subiu para %.2f m com o jogador a %.4f do eixo",
             quadros, (double)fora_do_eixo, (double)trilho_x, volta, (double)cp2[1], (double)morro_eixo);
    return erros == 0;
}
/* ------------------------------------------------------------------ o braço que encosta na parede (item 52d) */

static int s_parede;
static float s_braco = 1.0f;

void Camera_Parede(int ligar)
{
    s_parede = ligar != 0;
    s_braco = 1.0f;
}

static float Camera_Entra(const float *a, const float *b, const Caixa *c, float folga)
{
    float t0 = 0.0f, t1 = 1.0f;
    for (int e = 0; e < 3; e++) {
        float mn = c->min[e] - folga, mx = c->max[e] + folga, d = b[e] - a[e];
        if (fabsf(d) < 1e-9f) {
            if (a[e] < mn || a[e] > mx) return 2.0f;
            continue;
        }
        float ta = (mn - a[e]) / d, tb = (mx - a[e]) / d;
        if (ta > tb) {
            float x = ta;
            ta = tb;
            tb = x;
        }
        if (ta > t0) t0 = ta;
        if (tb < t1) t1 = tb;
        if (t0 > t1) return 2.0f;
    }
    return t0 > 0.0f ? t0 : 2.0f; /* começa dentro da caixa (ou encostado nela): não dá para fazer melhor */
}

float Camera_Braco(float *pos, float *rot, const float *j, const Caixa *caixas, int n)
{
    if (!s_parede) return 1.0f;
    const float piv[3] = { j[0], j[1] + 1.5f, j[2] };
    float t = 1.0f;
    for (int k = 0; k < n; k++) {
        float e = Camera_Entra(piv, pos, &caixas[k], CAMERA_FOLGA_PAREDE);
        if (e < t) t = e;
    }
    /* encolhe na hora (a parede não pode aparecer na frente); cresce de volta aos poucos */
    if (t < s_braco) s_braco = t;
    else {
        s_braco += 0.05f;
        if (s_braco > t) s_braco = t;
    }
    if (s_braco >= 1.0f) {
        s_braco = 1.0f;
        return 1.0f;
    }
    for (int e = 0; e < 3; e++) pos[e] = piv[e] + (pos[e] - piv[e]) * s_braco;
    if (s_ombro[0] > 0.0f) return s_braco; /* RV1: sobre o ombro a mira não muda */
    const float alvo[3] = { j[0], j[1] + 1.0f, j[2] };
    Camera_Olhar(pos, alvo, &rot[0], &rot[1]);
    rot[2] = 0.0f;
    return s_braco;
}

/* ------------------------------------------------------------------ o tremor por trauma (item 52d) */

static float s_trauma;
static unsigned s_tq;

void Camera_Tremor(float quanto)
{
    s_trauma += quanto;
    if (s_trauma > 1.0f) s_trauma = 1.0f;
    if (s_trauma < 0.0f) s_trauma = 0.0f;
}

float Camera_Trauma(void) { return s_trauma; }

void Camera_TremorQuadro(float *pos, float *rot)
{
    if (s_trauma <= 0.0f) return; /* sem trauma: a câmera exata */
    s_tq++;
    float sh = s_trauma * s_trauma, t = (float)(s_tq & 4095u);
    rot[0] += 0.05f * sh * sinf(t * 0.91f);
    rot[1] += 0.05f * sh * sinf(t * 1.37f + 1.0f);
    rot[2] += 0.04f * sh * sinf(t * 0.53f + 2.0f);
    pos[1] += 0.06f * sh * sinf(t * 1.13f + 3.0f);
    s_trauma -= 1.0f / 60.0f;
    if (s_trauma < 1e-6f) s_trauma = 0.0f;
}

/* ------------------------------------------------------------------ o modo foto (item 52d) */

static float s_foto_pos[3], s_foto_rot[3];

void Camera_FotoComecar(const float *pos, const float *rot)
{
    Copia(s_foto_pos, pos);
    Copia(s_foto_rot, rot);
    s_foto_rot[2] = 0.0f;
}

void Camera_FotoPosicao(float *pos) { Copia(pos, s_foto_pos); }

void Camera_FotoQuadro(u32 botoes, const float *j, float chao, float *pos, float *rot)
{
    const float anda = 0.08f, gira = 0.03f;
    if (botoes & PAD_L1) s_foto_rot[1] += gira;
    if (botoes & PAD_R1) s_foto_rot[1] -= gira;
    if (botoes & PAD_SQUARE) s_foto_rot[0] += gira;
    if (botoes & PAD_CIRCLE) s_foto_rot[0] -= gira;
    if (s_foto_rot[0] > 1.4f) s_foto_rot[0] = 1.4f;
    if (s_foto_rot[0] < -1.4f) s_foto_rot[0] = -1.4f;
    /* a frente da vista no chão (-sen yaw, -cos yaw) e a direita (cos yaw, -sen yaw) */
    float sy = sinf(s_foto_rot[1]), cy = cosf(s_foto_rot[1]), f = 0.0f, l = 0.0f;
    if (botoes & PAD_UP) f += anda;
    if (botoes & PAD_DOWN) f -= anda;
    if (botoes & PAD_RIGHT) l += anda;
    if (botoes & PAD_LEFT) l -= anda;
    s_foto_pos[0] += -sy * f + cy * l;
    s_foto_pos[2] += -cy * f - sy * l;
    if (botoes & PAD_L2) s_foto_pos[1] -= anda;
    if (botoes & PAD_R2) s_foto_pos[1] += anda;
    /* até CAMERA_FOTO_RAIO do jogador (o meio do corpo) e 0,3 m acima do chão */
    const float centro[3] = { j[0], j[1] + 1.0f, j[2] };
    float d[3] = { s_foto_pos[0] - centro[0], s_foto_pos[1] - centro[1], s_foto_pos[2] - centro[2] };
    float dl = sqrtf(d[0] * d[0] + d[1] * d[1] + d[2] * d[2]);
    if (dl > CAMERA_FOTO_RAIO)
        for (int e = 0; e < 3; e++) s_foto_pos[e] = centro[e] + d[e] * (CAMERA_FOTO_RAIO / dl);
    if (s_foto_pos[1] < chao + 0.3f) s_foto_pos[1] = chao + 0.3f;
    Copia(pos, s_foto_pos);
    Copia(rot, s_foto_rot);
}

/* ------------------------------------------------------------------ os autotestes (item 52d) */

int Camera_TesteSuave(char *msg, int max)
{
    int erros = 0;
    float guarda_a = s_amort, guarda_d = s_adiante;
    Camera_Limpar();
    s_ativa = 0;
    s_modo_antes = CAMERA_SEGUE;
    float pos[3], rot[3], ye;
    /* o amortecimento: o jogador anda 2 m de uma vez; a câmera desliza (no 1º quadro, 20% do caminho) e chega na exata */
    Camera_Suave(0.8f, 0.0f);
    float j[3] = { 0.0f, 0.0f, 0.0f };
    Camera_Calcular(j, 0.5f, 8.0f, pos, rot, &ye);
    j[0] = 2.0f;
    Camera_Calcular(j, 0.5f, 8.0f, pos, rot, &ye);
    float exato0 = 2.0f + 8.0f * sinf(0.5f), primeiro = (pos[0] - 8.0f * sinf(0.5f)) / 2.0f;
    erros += fabsf(primeiro - 0.2f) > 1e-4f || rot[0] != -0.3f || rot[1] != 0.5f;
    int chegou = 0;
    for (; chegou < 200 && fabsf(pos[0] - exato0) > 1e-3f; chegou++) Camera_Calcular(j, 0.5f, 8.0f, pos, rot, &ye);
    erros += chegou >= 200;
    /* o olhar adiante: andando a 3 m/s em +X por 2 s, com 0,5 s: a câmera segue um ponto 1,5 m à frente */
    Camera_Suave(0.0f, 0.5f);
    for (int q = 0; q < 120; q++) {
        j[0] += 3.0f / 60.0f;
        Camera_Calcular(j, 0.5f, 8.0f, pos, rot, &ye);
    }
    float adiante = pos[0] - 8.0f * sinf(0.5f) - j[0];
    erros += fabsf(adiante - 1.5f) > 0.05f;
    /* o salto de sala (mais de 5 m): vai junto */
    Camera_Suave(0.8f, 0.0f);
    Camera_Calcular(j, 0.5f, 8.0f, pos, rot, &ye);
    j[0] += 30.0f;
    Camera_Calcular(j, 0.5f, 8.0f, pos, rot, &ye);
    erros += fabsf(pos[0] - (j[0] + 8.0f * sinf(0.5f))) > 1e-4f;
    /* desligado: a câmera de antes, exata */
    Camera_Suave(0.0f, 0.0f);
    Camera_Calcular(j, 0.5f, 8.0f, pos, rot, &ye);
    erros += pos[0] != j[0] + 8.0f * sinf(0.5f) || pos[1] != j[1] + 3.0f;
    /* o tremor: dois golpes param no máximo; treme; em 1 s volta a 0 e a câmera é exata */
    s_trauma = 0.0f;
    Camera_Tremor(0.7f);
    Camera_Tremor(0.7f);
    int maximo = s_trauma == 1.0f, tremeu = 0, quadros = 0;
    const float p0[3] = { 1, 2, 3 }, r0[3] = { -0.3f, 0.5f, 0.0f };
    for (; quadros < 120 && s_trauma > 0.0f; quadros++) {
        float p[3], r[3];
        Copia(p, p0);
        Copia(r, r0);
        Camera_TremorQuadro(p, r);
        tremeu += r[0] != r0[0] || r[1] != r0[1] || r[2] != r0[2] || p[1] != p0[1];
    }
    float p[3], r[3];
    Copia(p, p0);
    Copia(r, r0);
    Camera_TremorQuadro(p, r);
    int exata = p[0] == p0[0] && p[1] == p0[1] && p[2] == p0[2] && r[0] == r0[0] && r[1] == r0[1] && r[2] == r0[2];
    erros += !maximo || tremeu < 55 || quadros > 61 || !exata;
    Camera_Suave(guarda_a, guarda_d);
    Camera_Limpar();
    s_ativa = 0;
    s_modo_antes = CAMERA_SEGUE;
    snprintf(msg, (size_t)max, "amortecida: %.0f%% no 1o quadro, chegou em %d quadros; adiante %.2f m (0,5 s a 3 m/s); o salto de sala vai junto; desligada, a de antes; o tremor no maximo, tremeu %d quadros, voltou a 0 em %d e a camera ficou exata",
             (double)(primeiro * 100.0f), chegou, (double)adiante, tremeu, quadros);
    return erros == 0;
}

int Camera_TesteBraco(char *msg, int max)
{
    int erros = 0, ligada = s_parede;
    Camera_Parede(1);
    Camera_Limpar();
    s_ativa = 0;
    s_modo_antes = CAMERA_SEGUE;
    /* a sala: x e z de -5 a 5, paredes de 0,5 m de espessura e 4 m de altura (e o teto não entra: a câmera fica a 3 m) */
    const Caixa sala[4] = {
        { { -5.5f, 0.0f, -5.5f }, { 5.5f, 4.0f, -5.0f }, 0 }, { { -5.5f, 0.0f, 5.0f }, { 5.5f, 4.0f, 5.5f }, 0 },
        { { -5.5f, 0.0f, -5.0f }, { -5.0f, 4.0f, 5.0f }, 0 }, { { 5.0f, 0.0f, -5.0f }, { 5.5f, 4.0f, 5.0f }, 0 },
    };
    static const float pontos[5][3] = { { 0, 0, 0 }, { 3, 0, 2 }, { -4, 0, -4 }, { 4.2f, 0, -1 }, { -1, 0, 4.4f } };
    int casos = 0, encurtou = 0, atravessou = 0, fora = 0;
    float ye;
    for (int k = 0; k < 5; k++)
        for (int g = 0; g < 36; g++) {
            float pos[3], rot[3], yaw = (float)g * (6.2831853f / 36.0f);
            Camera_Calcular(pontos[k], yaw, 8.0f, pos, rot, &ye);
            float f = Camera_Braco(pos, rot, pontos[k], sala, 4);
            const float piv[3] = { pontos[k][0], pontos[k][1] + 1.5f, pontos[k][2] };
            for (int b = 0; b < 4; b++) atravessou += Camera_Entra(piv, pos, &sala[b], 0.0f) <= 1.0f;
            fora += pos[0] <= -5.0f || pos[0] >= 5.0f || pos[2] <= -5.0f || pos[2] >= 5.0f;
            encurtou += f < 1.0f;
            casos++;
        }
    erros += atravessou > 0 || fora > 0 || encurtou == 0;
    /* sem parede no caminho: nada muda (o braço cresceu de volta) */
    const float j[3] = { 0, 0, 0 };
    float pos[3], rot[3], p1[3], r1[3];
    int cresceu = 0;
    s_braco = 0.2f; /* começa encurtado (a parede acabou de sair do caminho) */
    for (; cresceu < 60; cresceu++) {
        Camera_Calcular(j, 0.0f, 3.0f, pos, rot, &ye);
        Copia(p1, pos);
        Copia(r1, rot);
        if (Camera_Braco(pos, rot, j, sala, 4) >= 1.0f) break;
    }
    erros += cresceu < 2 || cresceu >= 60 || pos[0] != p1[0] || pos[1] != p1[1] || pos[2] != p1[2] || rot[0] != r1[0] || rot[1] != r1[1];
    /* desligado: nada muda, nem com a parede */
    Camera_Parede(0);
    Camera_Calcular(pontos[0], 0.0f, 8.0f, pos, rot, &ye);
    Copia(p1, pos);
    erros += Camera_Braco(pos, rot, pontos[0], sala, 4) != 1.0f || pos[2] != p1[2];
    Camera_Parede(ligada);
    snprintf(msg, (size_t)max, "%d posicoes da camera numa sala de 4 paredes: %d com o braco encurtado, %d do outro lado da parede, %d fora da sala; sem parede no caminho voltou ao inteiro em %d quadros e nada mudou; desligado nada muda",
             casos, encurtou, atravessou, fora, cresceu);
    return erros == 0;
}

int Camera_TesteFoto(char *msg, int max)
{
    int erros = 0;
    const float j[3] = { 0, 0, 0 }, p0[3] = { 0, 4, 8 }, r0[3] = { -0.3f, 0.0f, 0.0f };
    float pos[3], rot[3];
    Camera_FotoComecar(p0, r0);
    for (int q = 0; q < 50; q++) Camera_FotoQuadro(PAD_UP, j, 0.0f, pos, rot);
    float andou = p0[2] - pos[2]; /* a vista olha para -Z com o yaw 0 */
    erros += fabsf(andou - 4.0f) > 1e-3f;
    for (int q = 0; q < 1000; q++) Camera_FotoQuadro(PAD_DOWN | PAD_R1, j, 0.0f, pos, rot);
    float d = sqrtf(pos[0] * pos[0] + (pos[1] - 1.0f) * (pos[1] - 1.0f) + pos[2] * pos[2]);
    erros += d > CAMERA_FOTO_RAIO + 1e-3f;
    for (int q = 0; q < 1000; q++) Camera_FotoQuadro(PAD_L2 | PAD_SQUARE, j, 0.0f, pos, rot);
    erros += pos[1] < 0.3f - 1e-4f || rot[0] > 1.4f + 1e-6f;
    snprintf(msg, (size_t)max, "a camera solta andou %.2f m em 50 quadros, ficou a %.2f m do jogador (o limite e %.0f) e a %.2f m do chao", (double)andou, (double)d,
             (double)CAMERA_FOTO_RAIO, (double)pos[1]);
    return erros == 0;
}

/* ------------------------------------------------------------------ CAMERALUTA (item 55, E2) */

/* o ponto p visto pela câmera (pos, rot) e a tela (vs): os pixels a partir do meio (x para a direita, y para baixo); 0 = atrás */
static int NaTela(const float *vs, const float *pos, const float *rot, const float *p, float *px, float *py)
{
    MATRIX wv, id, ls;
    VECTOR cp = { pos[0], pos[1], pos[2], 1.0f }, cr = { rot[0], rot[1], rot[2], 1.0f }, v = { p[0], p[1], p[2], 1.0f }, h;
    matrix_unit(id);
    create_world_view(wv, cp, cr);
    create_local_screen(ls, id, wv, (float *)vs);
    vector_apply(h, v, ls);
    if (h[3] <= 0.0f) return 0;
    *px = h[0] / h[3] * 2048.0f;
    *py = h[1] / h[3] * 2048.0f;
    return 1;
}

int Camera_TesteLuta(const float *vs, char *msg, int max)
{
    int luta = s_luta, n_ant = s_luta_n;
    float pes_ant[CAMERA_LUTA_ALVOS][3];
    memcpy(pes_ant, s_luta_pes, sizeof pes_ant);
    int zonas = s_n;
    s_n = 0;
    Camera_LutaEscala(fabsf(vs[0]) * 2048.0f, fabsf(vs[5]) * 2048.0f);
    Camera_Luta(1, 6.0f, 22.0f, 1.5f, 1.0f, 1);
    static const float cenas[][4][3] = {
        { { -1.0f, 0.0f, 0.0f }, { 1.0f, 0.0f, 0.0f } },                                          /* 2 perto */
        { { -7.5f, 0.0f, 0.0f }, { 7.5f, 0.0f, 0.0f } },                                          /* 2 nas pontas */
        { { -7.0f, 0.0f, 0.0f }, { -6.0f, 2.5f, 0.0f }, { 5.0f, 0.0f, 0.0f }, { 7.5f, 1.2f, 0.0f } }, /* 4, dois no ar */
        { { 2.0f, 0.0f, 0.0f }, { 3.0f, 0.0f, 0.0f }, { 3.5f, 0.0f, 0.0f }, { 4.0f, 3.0f, 0.0f } },  /* 4 juntos à direita */
    };
    static const int ns[] = { 2, 2, 4, 4 };
    float dist[4] = { 0 }, pior_x = 0.0f, pior_y = 0.0f;
    int fora = 0, lado = 1, atras = 0;
    for (int c = 0; c < 4; c++) {
        Camera_LutaAlvos(cenas[c], ns[c]);
        float pos[3], rot[3], ye, j[3] = { cenas[c][0][0], cenas[c][0][1], cenas[c][0][2] };
        for (int q = 0; q < 120; q++) Camera_Calcular(j, 0.0f, 8.0f, pos, rot, &ye); /* desliza e chega */
        dist[c] = -pos[2];
        lado &= fabsf(rot[1]) < 0.01f || fabsf(fabsf(rot[1]) - 3.14159265f) < 0.01f; /* olhando para +z, de lado para o plano */
        for (int k = 0; k < ns[c]; k++)
            for (int a = 0; a < 2; a++) {
                const float p[3] = { cenas[c][k][0], cenas[c][k][1] + (a ? CAMERA_LUTA_ALTURA_CORPO : 0.0f), cenas[c][k][2] };
                float px, py;
                if (!NaTela(vs, pos, rot, p, &px, &py)) {
                    atras++;
                    continue;
                }
                if (fabsf(px) > pior_x) pior_x = fabsf(px);
                if (fabsf(py) > pior_y) pior_y = fabsf(py);
                fora += fabsf(px) > 320.0f * 0.97f || fabsf(py) > 224.0f * 0.97f;
            }
    }
    int zoom = dist[1] > dist[0] + 1.0f && dist[0] >= 6.0f - 0.01f && dist[1] <= 22.0f + 0.01f;
    /* devolve o que o jogo tinha */
    s_luta = luta;
    s_n = zonas;
    Camera_LutaAlvos((const float(*)[3])pes_ant, n_ant);
    s_ativa = 0;
    s_modo_antes = CAMERA_SEGUE;
    int ok = fora == 0 && atras == 0 && zoom && lado;
    snprintf(msg, (size_t)max,
             "4 cenas (2 perto, 2 nas pontas, 4 com 2 no ar, 4 juntos): pes e cabecas fora da tela %d, atras %d; o mais longe do meio %.0f x %.0f px "
             "(meia tela 320 x 224); distancia %.1f / %.1f / %.1f / %.1f m (de 6 a 22); de lado para o plano %d",
             fora, atras, (double)pior_x, (double)pior_y, (double)dist[0], (double)dist[1], (double)dist[2], (double)dist[3], lado);
    return ok;
}

/* ------------------------------------------------------------------ Lock-On, Tremor Direcional, Curva Analógico & Game Feel */

static int   s_lock_ativo;
static float s_lock_alvo[3];
static float s_lock_altura = 1.2f;

static float s_tdir_vec[3];
static float s_tdir_forca;

static int s_hitstop;
static int s_buf[GAMEFEEL_MAX_ACOES];
static int s_coyote;

static float gf_wrap_pi(float a)
{
    const float pi = 3.14159265f;
    while (a > pi) a -= 2.0f * pi;
    while (a < -pi) a += 2.0f * pi;
    return a;
}

void Camera_LockOn(const float *alvo, float altura_alvo)
{
    if (!alvo) { s_lock_ativo = 0; return; }
    s_lock_alvo[0] = alvo[0];
    s_lock_alvo[1] = alvo[1];
    s_lock_alvo[2] = alvo[2];
    s_lock_altura = altura_alvo >= 0.0f ? altura_alvo : 1.2f;
    s_lock_ativo = 1;
}

void Camera_LockOff(void) { s_lock_ativo = 0; }
int  Camera_LockAtivo(void) { return s_lock_ativo; }

int Camera_LockAplicar(const float *pos_cam, float *rot, float suavizacao)
{
    float p_alvo[3], pitch_q, yaw_q, t;
    if (!s_lock_ativo || !pos_cam || !rot) return 0;
    p_alvo[0] = s_lock_alvo[0];
    p_alvo[1] = s_lock_alvo[1] + s_lock_altura;
    p_alvo[2] = s_lock_alvo[2];
    Camera_Olhar(pos_cam, p_alvo, &pitch_q, &yaw_q);
    if (pitch_q > CAMERA_PITCH_MAX) pitch_q = CAMERA_PITCH_MAX;
    if (pitch_q < -CAMERA_PITCH_MAX) pitch_q = -CAMERA_PITCH_MAX;
    t = suavizacao <= 0.0f ? 1.0f : (suavizacao > 1.0f ? 1.0f : suavizacao);
    rot[0] += (pitch_q - rot[0]) * t;
    rot[1] += gf_wrap_pi(yaw_q - rot[1]) * t;
    return 1;
}

void Camera_TremorDirecional(float dx, float dy, float dz, float forca)
{
    float len2 = dx * dx + dy * dy + dz * dz;
    float f = forca < 0.0f ? 0.0f : (forca > 1.5f ? 1.5f : forca);
    if (len2 < 1e-8f || f <= 0.0f) return;
    float inv = 1.0f / sqrtf(len2);
    s_tdir_vec[0] = dx * inv;
    s_tdir_vec[1] = dy * inv;
    s_tdir_vec[2] = dz * inv;
    if (f > s_tdir_forca) s_tdir_forca = f;
}

void Camera_TremorDirQuadro(float *pos, float *rot)
{
    if (s_tdir_forca <= 0.001f) { s_tdir_forca = 0.0f; return; }
    if (pos) {
        pos[0] += s_tdir_vec[0] * s_tdir_forca * 0.14f;
        pos[1] += s_tdir_vec[1] * s_tdir_forca * 0.10f;
        pos[2] += s_tdir_vec[2] * s_tdir_forca * 0.14f;
    }
    if (rot) {
        rot[0] += s_tdir_vec[1] * s_tdir_forca * 0.045f;
        rot[1] += -s_tdir_vec[0] * s_tdir_forca * 0.035f;
    }
    s_tdir_forca *= 0.72f;
    if (s_tdir_forca < 0.005f) s_tdir_forca = 0.0f;
}

float Camera_CurvaAnalogico(float eixo, float zona_morta, float expoente, float sensibilidade)
{
    float sinal = eixo < 0.0f ? -1.0f : 1.0f;
    float a = fabsf(eixo);
    float zm = zona_morta < 0.0f ? 0.0f : (zona_morta > 0.6f ? 0.6f : zona_morta);
    float exp_c = expoente < 1.0f ? 1.0f : (expoente > 3.0f ? 3.0f : expoente);
    float sens = sensibilidade <= 0.0f ? 1.0f : sensibilidade;
    if (a <= zm) return 0.0f;
    float t = (a - zm) / (1.0f - zm);
    if (t > 1.0f) t = 1.0f;
    /* Curva suave sem powf: mistura linear/quadrática/cúbica */
    float t2 = t * t;
    float cur;
    if (exp_c <= 2.0f) cur = t + (t2 - t) * (exp_c - 1.0f);
    else cur = t2 + (t2 * t - t2) * (exp_c - 2.0f);
    return sinal * cur * sens;
}

void GameFeel_Hitstop(int quadros)
{
    if (quadros > s_hitstop) s_hitstop = quadros > 30 ? 30 : quadros;
}

int GameFeel_HitstopPasso(void)
{
    if (s_hitstop <= 0) return 0;
    s_hitstop--;
    return 1;
}

int GameFeel_EmHitstop(void) { return s_hitstop > 0; }

void GameFeel_BufferMarcar(int acao, int quadros)
{
    if (acao < 0 || acao >= GAMEFEEL_MAX_ACOES) return;
    int q = quadros > 0 ? (quadros > 30 ? 30 : quadros) : 8;
    if (q > s_buf[acao]) s_buf[acao] = q;
}

int GameFeel_BufferConsumir(int acao)
{
    if (acao < 0 || acao >= GAMEFEEL_MAX_ACOES || s_buf[acao] <= 0) return 0;
    s_buf[acao] = 0;
    return 1;
}

void GameFeel_BufferPasso(void)
{
    for (int i = 0; i < GAMEFEEL_MAX_ACOES; i++)
        if (s_buf[i] > 0) s_buf[i]--;
}

void GameFeel_CoyoteAtualizar(int no_chao, int janela_quadros)
{
    if (no_chao) {
        s_coyote = janela_quadros > 0 ? (janela_quadros > 20 ? 20 : janela_quadros) : 6;
    } else if (s_coyote > 0) {
        s_coyote--;
    }
}

int  GameFeel_PodePular(int no_chao) { return no_chao || s_coyote > 0; }
void GameFeel_CoyoteConsumir(void) { s_coyote = 0; }

void GameFeel_Limpar(void)
{
    s_lock_ativo = 0;
    s_tdir_forca = 0.0f;
    s_hitstop = 0;
    s_coyote = 0;
    memset(s_buf, 0, sizeof(s_buf));
}

int GameFeel_Teste(char *msg, int max)
{
    GameFeel_Limpar();
    /* 1. Lock-on */
    const float olho[3] = { 0.0f, 1.5f, 4.0f };
    const float alvo[3] = { 4.0f, 0.0f, 0.0f };
    float rot[3] = { 0.0f, 0.0f, 0.0f };
    Camera_LockOn(alvo, 1.5f);
    for (int i = 0; i < 40; i++) Camera_LockAplicar(olho, rot, 0.25f);
    float yaw_esp = atan2f(-4.0f, 4.0f);
    int lock_ok = Camera_LockAtivo() && fabsf(gf_wrap_pi(rot[1] - yaw_esp)) < 0.02f;
    Camera_LockOff();

    /* 2. Tremor direcional */
    float p[3] = { 0.0f, 0.0f, 0.0f }, r[3] = { 0.0f, 0.0f, 0.0f };
    Camera_TremorDirecional(1.0f, 0.0f, 0.0f, 1.0f);
    Camera_TremorDirQuadro(p, r);
    float kick = p[0];
    for (int i = 0; i < 40; i++) Camera_TremorDirQuadro(p, r);
    int tdir_ok = kick > 0.05f && s_tdir_forca == 0.0f;

    /* 3. Curva exponencial de analógico */
    float dz = Camera_CurvaAnalogico(0.10f, 0.15f, 2.0f, 1.0f);
    float meio = Camera_CurvaAnalogico(0.575f, 0.15f, 2.0f, 1.0f); /* t = 0.5 -> 0.25 */
    float cheio = Camera_CurvaAnalogico(-1.0f, 0.15f, 2.0f, 1.5f);
    int curva_ok = dz == 0.0f && fabsf(meio - 0.25f) < 0.01f && fabsf(cheio + 1.5f) < 0.01f;

    /* 4. Hitstop */
    GameFeel_Hitstop(4);
    int hs_c = 0;
    while (GameFeel_HitstopPasso()) hs_c++;

    /* 5. Input buffer */
    GameFeel_BufferMarcar(2, 5);
    GameFeel_BufferPasso();
    int b1 = GameFeel_BufferConsumir(2);
    int b2 = GameFeel_BufferConsumir(2);

    /* 6. Coyote time */
    GameFeel_CoyoteAtualizar(1, 6);
    GameFeel_CoyoteAtualizar(0, 6);
    int cy1 = GameFeel_PodePular(0);
    GameFeel_CoyoteConsumir();
    int cy2 = GameFeel_PodePular(0);

    GameFeel_Limpar();
    int ok = lock_ok && tdir_ok && curva_ok && hs_c == 4 && b1 == 1 && b2 == 0 && cy1 == 1 && cy2 == 0;
    snprintf(msg, (size_t)max,
             "lock=%s tdir=%.2f curva=(0,%.2f,%.2f) hitstop=%d buf=(%d,%d) coyote=(%d,%d)",
             lock_ok ? "OK" : "ERRO", (double)kick, (double)meio, (double)cheio, hs_c, b1, b2, cy1, cy2);
    return ok;
}
