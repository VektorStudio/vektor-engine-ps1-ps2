#include "personagem_ia.h"

#include <stdlib.h>
#include <string.h>

/* o personagem em uso: o do ELF (personagem_ia.c) ou o do pacote do disco (a entrada "personagem/jogador", tipo 3) */
PersIa g_PersIa;

void PersIa_UsarEmbutido(void) { g_PersIa = g_PersIaElf; }

static int Le32(const unsigned char *p) { return (int)((unsigned)p[0] | ((unsigned)p[1] << 8) | ((unsigned)p[2] << 16) | ((unsigned)p[3] << 24)); }

static float LeF(const unsigned char *p)
{
    union {
        unsigned u;
        float f;
    } x;
    x.u = (unsigned)Le32(p);
    return x.f;
}

/* O bloco (Ps2Personagem.Bloco do Studio), little-endian, cada parte começando num múltiplo de 16 (as paletas por faixa do
 * item 53f: quantas em 152, 0 nos blocos antigos, e as CLUTs no fim):
 * - o cabeçalho de 160 bytes: "PERS", 1, vértices, ossos, clipes, floats das matrizes, parado, andar, pular, lado da
 *   textura, cabeça, as 2 pernas (6), o teste (3); em 80: a caixa (6 floats), o esperado do teste (3), o tornozelo de
 *   cada perna (6); em 144: tem S,T (0/1), 0, 0, 0;
 * - as posições (3 floats por vértice), as cores (3), o S,T (2, se tem), os ossos (4 bytes), os pesos (4), as
 *   matrizes, os clipes (48 bytes cada: o nome em 32, os quadros, o laço, o início, 0), a textura (lado x lado) e a
 *   paleta (256 x 4), os pais (4 bytes por osso) e as juntas (3 floats por osso);
 * - com morph (DT-102; o número de alvos em 148, 0 nos blocos antigos): o nome de cada alvo (32 bytes) e os deltas (alvo
 *   após alvo, 3 floats por vértice);
 * - em 156 o osso da mandíbula + 1 (DT-180; 0 = não tem, como nos blocos antigos). */
int PersIa_DoPacote(const unsigned char *d, int n)
{
    if (n < 160 || memcmp(d, "PERS", 4) != 0 || Le32(d + 4) != 1) return 0;
    PersIa p;
    memset(&p, 0, sizeof p);
    p.verts = Le32(d + 8);
    p.ossos = Le32(d + 12);
    p.clipes_n = Le32(d + 16);
    int n_mat = Le32(d + 20);
    p.parado = Le32(d + 24);
    p.andar = Le32(d + 28);
    p.pular = Le32(d + 32);
    p.tex_lado = Le32(d + 36);
    p.cabeca = Le32(d + 40);
    for (int k = 0; k < 6; k++) p.pernas[k] = Le32(d + 44 + 4 * k);
    for (int k = 0; k < 3; k++) p.teste[k] = Le32(d + 68 + 4 * k);
    for (int k = 0; k < 6; k++) p.caixa[k] = LeF(d + 80 + 4 * k);
    for (int k = 0; k < 3; k++) p.teste_esp[k] = LeF(d + 104 + 4 * k);
    for (int k = 0; k < 6; k++) p.pe_ponto[k] = LeF(d + 116 + 4 * k);
    int tem_st = Le32(d + 144);
    int morphs = Le32(d + 148);
    int paletas = Le32(d + 152);
    int mandibula1 = Le32(d + 156);
    if (morphs < 0 || morphs > 8) return 0;
    if (paletas != 0 && (paletas < 2 || paletas > PERS_MAX_PALETAS || p.tex_lado <= 0)) return 0;
    if (p.verts <= 0 || p.ossos <= 0 || p.clipes_n <= 0 || n_mat < 0) return 0;
    if (mandibula1 < 0 || mandibula1 > p.ossos) return 0;
    p.mandibula1 = mandibula1;
    int o = 160;
#define PARTE(campo, tipo, bytes)                                                                                                      \
    do {                                                                                                                               \
        if (o + (bytes) > n) return 0;                                                                                                 \
        p.campo = (tipo)(d + o);                                                                                                       \
        o += ((bytes) + 15) & ~15;                                                                                                     \
    } while (0)
    PARTE(pos, const float *, p.verts * 12);
    PARTE(cor, const float *, p.verts * 12);
    if (tem_st) PARTE(st, const float *, p.verts * 8);
    else p.st = 0;
    PARTE(osso, const unsigned char *, p.verts * 4);
    PARTE(peso, const unsigned char *, p.verts * 4);
    PARTE(mat, const float *, n_mat * 4);
    /* os clipes: o nome fica no bloco, a tabela vai para a RAM (o PersIaClipe tem o ponteiro do nome) */
    if (o + p.clipes_n * 48 > n) return 0;
    const int o_clipes = o; /* AEC (24/11): a tabela só é reservada depois de todas as partes conferidas (não vaza) */
    o += p.clipes_n * 48;
    if (p.tex_lado > 0) {
        PARTE(tex, const unsigned char *, p.tex_lado * p.tex_lado);
        PARTE(clut, const unsigned int *, 256 * 4);
    }
    PARTE(pai, const int *, p.ossos * 4);
    PARTE(junta, const float *, p.ossos * 12);
    if (morphs > 0) {
        PARTE(morph_nomes, const char(*)[32], morphs * 32);
        PARTE(morph_delta, const float *, morphs * p.verts * 12);
        p.morphs_n = morphs;
    }
    if (paletas > 0) {
        PARTE(paletas, const unsigned int *, paletas * 256 * 4);
        p.paletas_n = paletas;
    }
#undef PARTE
    PersIaClipe *cl = (PersIaClipe *)malloc(sizeof(PersIaClipe) * (size_t)p.clipes_n);
    if (!cl) return 0;
    for (int k = 0; k < p.clipes_n; k++) {
        const unsigned char *c = d + o_clipes + 48 * k;
        cl[k].nome = (const char *)c;
        cl[k].quadros = Le32(c + 32);
        cl[k].laco = Le32(c + 36);
        cl[k].inicio = Le32(c + 40);
    }
    p.clipes = cl;
    g_PersIa = p;
    return 1;
}
