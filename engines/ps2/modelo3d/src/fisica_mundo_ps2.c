#include "fisica_mundo_ps2.h"
#include <math.h>
#include <stdio.h>
#include <string.h>

static struct { int ativa, sinal, acionada; float x, y, z, hw, px, pz; } s_caixas[FIS2_CAIXAS];
static struct { int ativa, ida; float x, y, z, dx, dy, dz, x0, y0, z0, x1, y1, z1, hw, vel; } s_plats[FIS2_PLATS];
static struct { int ativa; float x, z, y0, y1, raio; } s_escadas[FIS2_ESCADAS];
static struct { int ativa; float minx, maxx, minz, maxz, piso_y, sup_y; } s_aguas[FIS2_AGUAS];

static float s_oxigenio = 100.0f;
static int   s_in_agua = 0, s_in_escada = 0;

void Fis2_Limpar(void)
{
    memset(s_caixas, 0, sizeof s_caixas);
    memset(s_plats, 0, sizeof s_plats);
    memset(s_escadas, 0, sizeof s_escadas);
    memset(s_aguas, 0, sizeof s_aguas);
    s_oxigenio = 100.0f;
    s_in_agua = s_in_escada = 0;
}

int Fis2_AddCaixa(float x, float y, float z, float meia_larg, float placa_x, float placa_z, int sinal)
{
    for (int i = 0; i < FIS2_CAIXAS; i++) {
        if (!s_caixas[i].ativa) {
            s_caixas[i].ativa = 1;
            s_caixas[i].x = x; s_caixas[i].y = y; s_caixas[i].z = z;
            s_caixas[i].hw = meia_larg > 0.1f ? meia_larg : 0.45f;
            s_caixas[i].px = placa_x; s_caixas[i].pz = placa_z;
            s_caixas[i].sinal = sinal;
            s_caixas[i].acionada = 0;
            return i;
        }
    }
    return -1;
}

int Fis2_AddPlataforma(float x0, float y0, float z0, float x1, float y1, float z1, float meia_larg, float vel)
{
    for (int i = 0; i < FIS2_PLATS; i++) {
        if (!s_plats[i].ativa) {
            s_plats[i].ativa = 1; s_plats[i].ida = 1;
            s_plats[i].x = s_plats[i].x0 = x0; s_plats[i].y = s_plats[i].y0 = y0; s_plats[i].z = s_plats[i].z0 = z0;
            s_plats[i].x1 = x1; s_plats[i].y1 = y1; s_plats[i].z1 = z1;
            s_plats[i].hw = meia_larg > 0.2f ? meia_larg : 1.0f;
            s_plats[i].vel = vel > 0.05f ? vel : 1.5f;
            return i;
        }
    }
    return -1;
}

int Fis2_AddEscada(float x, float z, float y_base, float y_topo, float raio)
{
    for (int i = 0; i < FIS2_ESCADAS; i++) {
        if (!s_escadas[i].ativa) {
            s_escadas[i].ativa = 1;
            s_escadas[i].x = x; s_escadas[i].z = z;
            s_escadas[i].y0 = y_base; s_escadas[i].y1 = y_topo;
            s_escadas[i].raio = raio > 0.1f ? raio : 0.7f;
            return i;
        }
    }
    return -1;
}

int Fis2_AddAgua(float min_x, float max_x, float min_z, float max_z, float piso_y, float sup_y)
{
    for (int i = 0; i < FIS2_AGUAS; i++) {
        if (!s_aguas[i].ativa) {
            s_aguas[i].ativa = 1;
            s_aguas[i].minx = min_x < max_x ? min_x : max_x;
            s_aguas[i].maxx = min_x < max_x ? max_x : min_x;
            s_aguas[i].minz = min_z < max_z ? min_z : max_z;
            s_aguas[i].maxz = min_z < max_z ? max_z : min_z;
            s_aguas[i].piso_y = piso_y;
            s_aguas[i].sup_y = sup_y;
            return i;
        }
    }
    return -1;
}

int Fis2_SinalPlaca(int sinal)
{
    for (int i = 0; i < FIS2_CAIXAS; i++)
        if (s_caixas[i].ativa && s_caixas[i].sinal == sinal && s_caixas[i].acionada) return 1;
    return 0;
}

float Fis2_Oxigenio(void) { return s_oxigenio; }
int   Fis2_NaAgua(void) { return s_in_agua; }
int   Fis2_NaEscada(void) { return s_in_escada; }

int Fis2_CaixaInfo(int i, float *x, float *y, float *z, float *hw, int *acionada)
{
    if (i < 0 || i >= FIS2_CAIXAS || !s_caixas[i].ativa) return 0;
    if (x) *x = s_caixas[i].x;
    if (y) *y = s_caixas[i].y;
    if (z) *z = s_caixas[i].z;
    if (hw) *hw = s_caixas[i].hw;
    if (acionada) *acionada = s_caixas[i].acionada;
    return 1;
}

int Fis2_PlatInfo(int i, float *x, float *y, float *z, float *hw)
{
    if (i < 0 || i >= FIS2_PLATS || !s_plats[i].ativa) return 0;
    if (x) *x = s_plats[i].x;
    if (y) *y = s_plats[i].y;
    if (z) *z = s_plats[i].z;
    if (hw) *hw = s_plats[i].hw;
    return 1;
}

int Fis2_Passo(float dt, float *px, float *py, float *pz, float *vy, float mv_x, float mv_z, int pular)
{
    if (!px || !py || !pz) return 0;
    /* Caixas empurraveis */
    for (int i = 0; i < FIS2_CAIXAS; i++) {
        if (!s_caixas[i].ativa) continue;
        float dx = *px - s_caixas[i].x, dz = *pz - s_caixas[i].z;
        float r = s_caixas[i].hw + 0.35f;
        if (fabsf(dx) < r && fabsf(dz) < r && fabsf(*py - s_caixas[i].y) < 1.2f) {
            s_caixas[i].x += mv_x * dt * 0.65f;
            s_caixas[i].z += mv_z * dt * 0.65f;
        }
        float pdx = s_caixas[i].x - s_caixas[i].px, pdz = s_caixas[i].z - s_caixas[i].pz;
        s_caixas[i].acionada = (pdx * pdx + pdz * pdz) <= (s_caixas[i].hw * s_caixas[i].hw);
    }

    /* Plataformas moveis (PS2 usa +Y para cima) */
    for (int i = 0; i < FIS2_PLATS; i++) {
        if (!s_plats[i].ativa) continue;
        float tx = s_plats[i].ida ? s_plats[i].x1 : s_plats[i].x0;
        float ty = s_plats[i].ida ? s_plats[i].y1 : s_plats[i].y0;
        float tz = s_plats[i].ida ? s_plats[i].z1 : s_plats[i].z0;
        float ddx = tx - s_plats[i].x, ddy = ty - s_plats[i].y, ddz = tz - s_plats[i].z;
        float dist = sqrtf(ddx * ddx + ddy * ddy + ddz * ddz);
        float step = s_plats[i].vel * dt;
        float ox = s_plats[i].x, oy = s_plats[i].y, oz = s_plats[i].z;
        if (dist <= step || dist < 0.001f) {
            s_plats[i].x = tx; s_plats[i].y = ty; s_plats[i].z = tz;
            s_plats[i].ida = !s_plats[i].ida;
        } else {
            float k = step / dist;
            s_plats[i].x += ddx * k; s_plats[i].y += ddy * k; s_plats[i].z += ddz * k;
        }
        s_plats[i].dx = s_plats[i].x - ox;
        s_plats[i].dy = s_plats[i].y - oy;
        s_plats[i].dz = s_plats[i].z - oz;
        if (fabsf(*px - ox) <= s_plats[i].hw && fabsf(*pz - oz) <= s_plats[i].hw && fabsf(*py - oy) <= 0.35f) {
            *px += s_plats[i].dx; *py += s_plats[i].dy; *pz += s_plats[i].dz;
            if (vy) *vy = 0.0f;
        }
    }

    /* Escada vertical */
    s_in_escada = 0;
    for (int i = 0; i < FIS2_ESCADAS; i++) {
        if (!s_escadas[i].ativa) continue;
        float dx = *px - s_escadas[i].x, dz = *pz - s_escadas[i].z;
        if (dx * dx + dz * dz <= s_escadas[i].raio * s_escadas[i].raio && *py >= s_escadas[i].y0 - 0.2f && *py <= s_escadas[i].y1 + 0.3f) {
            s_in_escada = 1;
            if (mv_z > 0.05f || pular) *py += 2.2f * dt;
            else if (mv_z < -0.05f) *py -= 2.2f * dt;
            if (*py > s_escadas[i].y1) *py = s_escadas[i].y1;
            if (*py < s_escadas[i].y0) *py = s_escadas[i].y0;
            if (vy) *vy = 0.0f;
            break;
        }
    }

    /* Volume de agua com flutuacao e O2 */
    s_in_agua = 0;
    for (int i = 0; i < FIS2_AGUAS; i++) {
        if (!s_aguas[i].ativa) continue;
        if (*px >= s_aguas[i].minx && *px <= s_aguas[i].maxx && *pz >= s_aguas[i].minz && *pz <= s_aguas[i].maxz && *py < s_aguas[i].sup_y) {
            s_in_agua = 1;
            if (pular) *py += 1.6f * dt;
            if (*py > s_aguas[i].sup_y) *py = s_aguas[i].sup_y;
            if (*py < s_aguas[i].piso_y) *py = s_aguas[i].piso_y;
            s_oxigenio -= (*py + 0.9f < s_aguas[i].sup_y) ? (8.0f * dt) : (-15.0f * dt);
            if (s_oxigenio < 0.0f) s_oxigenio = 0.0f;
            if (s_oxigenio > 100.0f) s_oxigenio = 100.0f;
            break;
        }
    }
    if (!s_in_agua) {
        s_oxigenio += 20.0f * dt;
        if (s_oxigenio > 100.0f) s_oxigenio = 100.0f;
    }
    return s_in_agua || s_in_escada;
}

int Fis2_Teste(char *msg, int max)
{
    Fis2_Limpar();
    Fis2_AddCaixa(1.0f, 0.0f, 0.0f, 0.5f, 1.4f, 0.0f, 7);
    Fis2_AddPlataforma(5.0f, 0.0f, 0.0f, 5.0f, 3.0f, 0.0f, 1.0f, 2.0f);
    Fis2_AddEscada(-4.0f, 0.0f, 0.0f, 3.0f, 0.8f);
    Fis2_AddAgua(10.0f, 14.0f, -2.0f, 2.0f, -2.0f, 0.5f);

    float px = 1.0f, py = 0.0f, pz = 0.0f, vy = 0.0f;
    Fis2_Passo(0.5f, &px, &py, &pz, &vy, 1.2f, 0.0f, 0);
    int placa = Fis2_SinalPlaca(7);

    px = 5.0f; py = 0.0f; pz = 0.0f;
    Fis2_PlatInfo(0, NULL, &py, NULL, NULL);
    Fis2_Passo(0.5f, &px, &py, &pz, &vy, 0.0f, 0.0f, 0);
    float plat_y = py;

    px = -4.0f; py = 0.2f; pz = 0.0f;
    Fis2_Passo(0.5f, &px, &py, &pz, &vy, 0.0f, 1.0f, 0);
    float esc_y = py;

    px = 12.0f; py = -1.5f; pz = 0.0f;
    Fis2_Passo(1.0f, &px, &py, &pz, &vy, 0.0f, 0.0f, 0);
    float o2 = Fis2_Oxigenio();

    int ok = placa && plat_y > 0.5f && esc_y > 1.0f && s_in_agua && o2 < 99.0f;
    snprintf(msg, (size_t)max, "placa=%d plat_y=%.2f esc_y=%.2f o2=%.1f", placa, (double)plat_y, (double)esc_y, (double)o2);
    Fis2_Limpar();
    return ok;
}
