/* Gera cubo.dff: um cubo de 12 triângulos com cor pré-iluminada, S/T e normais, pela orwf (a biblioteca C99 MIT do
 * projeto). É a entrada do conversor do librw (converte.cpp), que faz a versão nativa de PS2 usada como referência no
 * teste da engine (item 23 da fila). Uso: gera_cubo saida.dff [faixa]
 * Com "faixa": a geometria pede faixas de triângulos (o librw monta as tristrips) e as faces 3 a 5 usam um 2º material
 * de cor (255, 128, 255): 2 malhas. */
#include "orwf.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

int main(int argc, char **argv)
{
    if (argc < 2) return 1;
    orwf_arena a = { 0, 0, 0 };
    static orwf_v3 v[24], n[24];
    static orwf_uv uv[24];
    static orwf_rgba pre[24];
    static orwf_tri tris[12];
    /* 6 faces de 4 vértices (cada face com a normal e a cor dela), lado 1 */
    static const float nf[6][3] = { { 1, 0, 0 }, { -1, 0, 0 }, { 0, 1, 0 }, { 0, -1, 0 }, { 0, 0, 1 }, { 0, 0, -1 } };
    static const unsigned char cor[6][3] = { { 200, 40, 40 }, { 40, 200, 40 }, { 40, 40, 200 }, { 200, 200, 40 }, { 40, 200, 200 }, { 200, 40, 200 } };
    for (int f = 0; f < 6; f++) {
        float nx = nf[f][0], ny = nf[f][1], nz = nf[f][2];
        /* dois eixos da face */
        float ux = ny != 0 || nz != 0 ? 1.0f : 0.0f, uy = 0.0f, uz = ny == 0 && nz == 0 ? 1.0f : 0.0f;
        float vx = ny * uz - nz * uy, vy = nz * ux - nx * uz, vz = nx * uy - ny * ux;
        for (int k = 0; k < 4; k++) {
            float s = (k == 1 || k == 2) ? 0.5f : -0.5f, t = (k >= 2) ? 0.5f : -0.5f;
            int i = f * 4 + k;
            v[i].x = 0.5f * nx + s * ux + t * vx;
            v[i].y = 0.5f * ny + s * uy + t * vy;
            v[i].z = 0.5f * nz + s * uz + t * vz;
            n[i].x = nx;
            n[i].y = ny;
            n[i].z = nz;
            uv[i].u = s + 0.5f;
            uv[i].v = t + 0.5f;
            pre[i].r = cor[f][0];
            pre[i].g = cor[f][1];
            pre[i].b = cor[f][2];
            pre[i].a = 255;
        }
        tris[f * 2].v[0] = (uint16_t)(f * 4);
        tris[f * 2].v[1] = (uint16_t)(f * 4 + 1);
        tris[f * 2].v[2] = (uint16_t)(f * 4 + 2);
        tris[f * 2 + 1].v[0] = (uint16_t)(f * 4);
        tris[f * 2 + 1].v[1] = (uint16_t)(f * 4 + 2);
        tris[f * 2 + 1].v[2] = (uint16_t)(f * 4 + 3);
        tris[f * 2].mat = tris[f * 2 + 1].mat = (uint16_t)(argc > 2 && f >= 3 ? 1 : 0);
    }
    orwf_clump cl;
    orwf_frame fr;
    orwf_geometry g;
    orwf_atomic at;
    orwf_material mat[2];
    orwf_morph_target mt;
    int32_t ref[2] = { -1, -1 };
    memset(&cl, 0, sizeof cl);
    memset(&fr, 0, sizeof fr);
    memset(&g, 0, sizeof g);
    memset(&at, 0, sizeof at);
    memset(mat, 0, sizeof mat);
    memset(&mt, 0, sizeof mt);
    fr.right[0] = fr.up[1] = fr.at[2] = 1.0f;
    fr.parent = -1;
    for (int k = 0; k < 2; k++) {
        mat[k].color.r = mat[k].color.b = mat[k].color.a = 255;
        mat[k].color.g = k ? 128 : 255;
        mat[k].ambient = mat[k].specular = mat[k].diffuse = 1.0f;
    }
    mt.sphere[3] = 0.9f;
    mt.verts = v;
    mt.normals = n;
    g.flags = (argc > 2 ? ORWF_GEO_TRISTRIP : 0) | ORWF_GEO_POSITIONS | ORWF_GEO_TEXTURED | ORWF_GEO_PRELIT | ORWF_GEO_NORMALS | ORWF_GEO_LIGHT | ORWF_GEO_MODULATE;
    g.num_tex_sets = 1;
    g.num_verts = 24;
    g.num_tris = 12;
    g.num_morph = 1;
    g.prelit = pre;
    g.uv[0] = uv;
    g.tris = tris;
    g.morph = &mt;
    g.num_materials = argc > 2 ? 2 : 1;
    g.mat_refs = ref;
    g.materials = mat;
    at.frame = 0;
    at.geometry = 0;
    at.flags = 5;
    cl.version = 0x34003;
    cl.build = 0xFFFF;
    cl.num_frames = 1;
    cl.frames = &fr;
    cl.num_geometries = 1;
    cl.geometries = &g;
    cl.num_atomics = 1;
    cl.atomics = &at;
    orwf_chunk *c = 0;
    if (orwf_clump_write(&a, &cl, &c) != ORWF_OK) return 2;
    orwf_err e = orwf_write_tree(argv[1], c);
    orwf_arena_free(&a);
    return e == ORWF_OK ? 0 : 3;
}
