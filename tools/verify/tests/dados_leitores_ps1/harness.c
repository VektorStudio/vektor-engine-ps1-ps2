/*
 * AU3 (16/11/2026): o teste dos leitores de TMD e de TIM do PS1 no PC.
 *
 * O test_leitores_ps1.py extrai do engines/ps1/src/room_render.c o Tmd_BindStart, o Tmd_BindStep e o Tmd_Bind de
 * verdade (com os tipos do room_render.h) e compila com este arquivo e o engines/ps1/include/tim_check.h. Os
 * argumentos são os arquivos .tmd e .tim do projeto: cada um tem de ser aceito (nenhum arquivo bom recusado). Depois,
 * arquivos estragados de propósito têm de ser recusados (PS1-A03-ERR-001 a ERR-005).
 * Cada falha sai numa linha "FALHA ..."; o código de saída é o número de falhas (até 255).
 */
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "tim_check.h"
#include "tmd_extraido.h" /* gerado pelo teste: os tipos e as funções do room_render.c */

static int falhas = 0, conferidos = 0;

static void falha(const char *o, const char *n)
{
    falhas++;
    printf("FALHA %s: %s\n", o, n);
}

static uint8_t *le(const char *nome, uint32_t *n)
{
    FILE *f = fopen(nome, "rb");
    if (!f) return NULL;
    fseek(f, 0, SEEK_END);
    long t = ftell(f);
    fseek(f, 0, SEEK_SET);
    uint8_t *b = (uint8_t *)malloc((size_t)t + 8);
    if (fread(b, 1, (size_t)t, f) != (size_t)t) t = 0;
    fclose(f);
    *n = (uint32_t)t;
    return b;
}

static void w32(uint8_t *p, uint32_t v)
{
    p[0] = (uint8_t)v;
    p[1] = (uint8_t)(v >> 8);
    p[2] = (uint8_t)(v >> 16);
    p[3] = (uint8_t)(v >> 24);
}

/* um TMD mínimo válido: 3 vértices, 1 normal, 1 triângulo liso (F3) */
static uint32_t tmd_minimo(uint8_t *d)
{
    memset(d, 0, 256);
    w32(d, 0x41);
    w32(d + 4, 0);      /* FIXP = 0: deslocamentos desde a tabela de objetos */
    w32(d + 8, 1);
    uint8_t *o = d + 12; /* a tabela de objetos: 28 bytes */
    w32(o + 0, 28);      /* vert_top */
    w32(o + 4, 3);
    w32(o + 8, 28 + 24); /* norm_top */
    w32(o + 12, 1);
    w32(o + 16, 28 + 24 + 8); /* prim_top */
    w32(o + 20, 1);
    uint8_t *v = o + 28;
    v[0] = 10; v[8 + 2] = 10; v[16 + 4] = 10;
    uint8_t *p = o + 28 + 24 + 8; /* F3: olen, ilen = 3, flag, mode 0x20; RGB+code; NORM0 VERT0; VERT1 VERT2 */
    p[0] = 3; p[1] = 3; p[2] = 0; p[3] = 0x20;
    p[10] = 0; p[12] = 1; p[14] = 2;
    return 12 + 28 + 24 + 8 + 16;
}

static void testa_tmd_estragados(void)
{
    static uint8_t d[256] __attribute__((aligned(4)));
    TmdModel m;
    uint32_t n = tmd_minimo(d);
    conferidos++;
    if (!Tmd_Bind(&m, d, n) || m.f3_count != 1) falha("TMD minimo", "o arquivo bom foi recusado");

    /* ERR-001: o nvert enorme dava a volta no nvert * 8 */
    n = tmd_minimo(d);
    w32(d + 12 + 4, 0x20000000u);
    conferidos++;
    if (Tmd_Bind(&m, d, n)) falha("TMD com nvert 0x20000000", "aceito (a soma dava a volta nos 32 bits)");
    n = tmd_minimo(d);
    w32(d + 12 + 12, 0x20000001u);
    conferidos++;
    if (Tmd_Bind(&m, d, n)) falha("TMD com nnorm enorme", "aceito");
    n = tmd_minimo(d);
    w32(d + 12 + 20, 0x40000000u);
    conferidos++;
    if (Tmd_Bind(&m, d, n)) falha("TMD com nprim enorme", "aceito");
    n = tmd_minimo(d);
    w32(d + 12 + 0, 0xFFFFFFF0u);
    conferidos++;
    if (Tmd_Bind(&m, d, n)) falha("TMD com vert_top perto de 2^32", "aceito");

    /* ERR-002: a tabela de primitivas fora do múltiplo de 4 */
    n = tmd_minimo(d);
    w32(d + 12 + 16, 28 + 24 + 8 + 2);
    conferidos++;
    if (Tmd_Bind(&m, d, n + 4)) falha("TMD com prim_top torto", "aceito (exceção de endereço no desenho)");

    /* ERR-004: o arquivo cortado no meio do cabeçalho da primitiva */
    n = tmd_minimo(d);
    conferidos++;
    if (Tmd_Bind(&m, d, n - 14)) falha("TMD cortado na primitiva", "aceito");

    /* o índice de vértice fora */
    n = tmd_minimo(d);
    d[12 + 28 + 24 + 8 + 14] = 3;
    conferidos++;
    if (Tmd_Bind(&m, d, n)) falha("TMD com vértice 3 de 3", "aceito");

    /* ERR-003: a esfera de um modelo do tamanho máximo (o meio-eixo de 32767 nos três eixos) */
    {
        TmdBindJob j;
        n = tmd_minimo(d);
        int16_t *v = (int16_t *)(void *)(d + 12 + 28);
        v[0] = -32768; v[1] = -32768; v[2] = -32768;
        v[4] = 32767; v[5] = 32767; v[6] = 32767;
        conferidos++;
        if (!Tmd_BindStart(&j, &m, d, n) || Tmd_BindStep(&j, 0xFFFFFFFFu) != 1) falha("TMD grande", "recusado");
        else if (m.radius < 56750 || m.radius > 56760) {
            char b[64];
            snprintf(b, sizeof b, "o raio saiu %ld (o certo ~56755)", (long)m.radius);
            falha("TMD grande", b);
        }
    }
}

static void testa_tim_estragadas(void)
{
    static uint32_t t[64];
    TimInfo ti;
    uint8_t *b = (uint8_t *)t;
    /* uma TIM de 4 bits boa: paleta de 16 cores em 0,480 e pixels 4x4 unidades em 320,0 */
    memset(t, 0, sizeof t);
    t[0] = 0x10; t[1] = 8;
    t[2] = 12 + 32; b[12] = 0; b[14] = 224; b[15] = 1; b[16] = 16; b[18] = 1;   /* x 0, y 480, w 16, h 1 */
    uint32_t px = 8 + 44;
    t[px / 4] = 12 + 32; b[px + 4] = 64; b[px + 5] = 1; b[px + 8] = 4; b[px + 10] = 4; /* x 320, y 0, w 4, h 4 */
    uint32_t n = px + 44;
    conferidos++;
    if (!Tim_Check(t, n, &ti) || ti.pix_x != 320 || ti.clut_y != 480 || ti.mode != 0) falha("TIM boa", "recusada ou lida errada");

    conferidos++;
    if (Tim_Check(t, n - 4, &ti)) falha("TIM cortada", "aceita (os pixels passam do que foi lido)");
    t[2] = 12 + 34;
    conferidos++;
    if (Tim_Check(t, n, &ti)) falha("TIM com paleta de tamanho torto", "aceita (leitura de 32 bits torta)");
    t[2] = 12 + 32;
    t[1] = 0; /* 4 bits sem paleta */
    conferidos++;
    if (Tim_Check(t, n, &ti)) falha("TIM de 4 bits sem paleta", "aceita");
    t[1] = 3 | 8; /* 24 bits */
    conferidos++;
    if (Tim_Check(t, n, &ti)) falha("TIM de 24 bits", "aceita");
    t[1] = 8;
    b[px + 8] = 0; b[px + 9] = 4; /* largura 1024: passa da VRAM */
    conferidos++;
    if (Tim_Check(t, n, &ti)) falha("TIM fora da VRAM", "aceita");
    b[px + 8] = 4; b[px + 9] = 0;
    b[px + 10] = 200; /* altura 200: os dados não cabem no bloco */
    conferidos++;
    if (Tim_Check(t, n, &ti)) falha("TIM com altura maior que os dados", "aceita");
    b[px + 10] = 4;
    conferidos++;
    if (Tim_Check(b + 2, n, &ti)) falha("TIM fora do alinhamento", "aceita");
    /* uma TIM de 16 bits sem paleta é aceita, e a paleta fica vazia (o assets.c supunha sempre a paleta) */
    {
        static uint32_t u[16];
        uint8_t *c = (uint8_t *)u;
        memset(u, 0, sizeof u);
        u[0] = 0x10; u[1] = 2;
        u[2] = 12 + 8; c[12] = 0; c[13] = 2; c[16] = 2; c[18] = 2; /* x 512, y 0, w 2, h 2 */
        conferidos++;
        if (!Tim_Check(u, 8 + 20, &ti) || ti.has_clut || ti.clut != NULL || ti.pix_x != 512) falha("TIM de 16 bits", "lida errada");
    }
}

int main(int argc, char **argv)
{
    int tmd = 0, tim = 0;
    for (int i = 1; i < argc; i++) {
        uint32_t n = 0;
        uint8_t *b = le(argv[i], &n);
        if (!b) continue;
        size_t l = strlen(argv[i]);
        int eh_tim = l > 4 && (argv[i][l - 1] | 32) == 'm' && (argv[i][l - 2] | 32) == 'i';
        conferidos++;
        if (eh_tim) {
            TimInfo ti;
            tim++;
            if (!Tim_Check(b, n, &ti)) falha(argv[i], "a TIM do projeto foi recusada");
        } else {
            TmdModel m;
            tmd++;
            if (!Tmd_Bind(&m, b, n)) falha(argv[i], "o TMD do projeto foi recusado");
        }
        free(b);
    }
    testa_tmd_estragados();
    testa_tim_estragadas();
    printf("ARQUIVOS %d TMD e %d TIM\n", tmd, tim);
    printf("CONFERIDOS %d FALHAS %d\n", conferidos, falhas);
    return falhas > 255 ? 255 : falhas;
}
