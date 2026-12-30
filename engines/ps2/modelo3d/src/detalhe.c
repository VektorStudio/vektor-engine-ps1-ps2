/* GP3: o capim e as pedrinhas por setor do terreno (detalhe.h) */
#include "detalhe.h"
#include <math.h>
#include <stdio.h>
#include <string.h>

typedef struct {
    int setor, n; /* setor -1 = vago */
    VECTOR pos[DET_VERTS] __attribute__((aligned(16)));
    VECTOR cor[DET_VERTS] __attribute__((aligned(16)));
} DetSlot;

static DetSlot s_slot[DET_SLOTS];
static DetalheDef s_def;
static int s_ligado;
static float s_tan; /* a tangente da inclinação máxima do capim */
static DetalheAltura s_alt;
static const TerrSetor *s_setores;
static int s_n_setores;

static void Esvaziar(void)
{
    for (int i = 0; i < DET_SLOTS; i++) s_slot[i].setor = -1;
}

void Detalhe_Chao(DetalheAltura altura, const TerrSetor *setores, int n)
{
    s_alt = altura;
    s_setores = setores;
    s_n_setores = altura && setores ? n : 0;
    Esvaziar();
}

static float Faixa(float v, float lo, float hi) { return v < lo ? lo : (v > hi ? hi : v); }

int Detalhe_Ligar(const DetalheDef *d)
{
    Esvaziar();
    s_ligado = 0;
    if (!d) return 0;
    s_def = *d;
    s_def.capim = (int)Faixa((float)s_def.capim, 0.0f, (float)DET_CAPIM_MAX);
    s_def.pedras = (int)Faixa((float)s_def.pedras, 0.0f, (float)DET_PEDRAS_MAX);
    s_def.raio = Faixa(s_def.raio, 1.0f, 200.0f);
    s_def.inclinacao = Faixa(s_def.inclinacao, 0.0f, 85.0f);
    for (int i = 0; i < 3; i++) {
        s_def.cor_capim[i] = Faixa(s_def.cor_capim[i], 0.0f, 1.0f);
        s_def.cor_pedra[i] = Faixa(s_def.cor_pedra[i], 0.0f, 1.0f);
    }
    s_tan = tanf(s_def.inclinacao * 0.017453293f);
    s_ligado = 1;
    return 1;
}

int Detalhe_Ligado(void) { return s_ligado; }

/* a distância da câmera à caixa do setor, no chão */
static float DistSetor(int s, float cx, float cz)
{
    const TerrSetor *st = &s_setores[s];
    float dx = cx < st->min[0] ? st->min[0] - cx : (cx > st->max[0] ? cx - st->max[0] : 0.0f);
    float dz = cz < st->min[2] ? st->min[2] - cz : (cz > st->max[2] ? cz - st->max[2] : 0.0f);
    return sqrtf(dx * dx + dz * dz);
}

static float Sorteio(u32 *e)
{
    *e = *e * 1103515245u + 12345u;
    return (float)((*e >> 16) & 0x7FFF) / 32767.0f;
}

static void Vert(VECTOR *pos, VECTOR *cor, int i, float x, float y, float z, const float *c, float luz)
{
    pos[i][0] = x;
    pos[i][1] = y;
    pos[i][2] = z;
    pos[i][3] = 1.0f;
    for (int e = 0; e < 3; e++) cor[i][e] = c[e] * luz > 1.99f ? 1.99f : c[e] * luz;
    cor[i][3] = 1.0f;
}

int Detalhe_Montar(int setor, VECTOR *pos, VECTOR *cor)
{
    if (!s_ligado || setor < 0 || setor >= s_n_setores) return 0;
    const TerrSetor *st = &s_setores[setor];
    float x0 = st->min[0], z0 = st->min[2], lx = st->max[0] - x0, lz = st->max[2] - z0;
    u32 e = (s_def.semente + 1u) * 2654435761u ^ (u32)(setor + 1) * 40503u;
    int n = 0;
    for (int i = 0; i < s_def.capim; i++) {
        /* os 6 sorteios saem sempre, nasça o fio ou não: o resto do setor não muda com a encosta */
        float x = x0 + Sorteio(&e) * lx, z = z0 + Sorteio(&e) * lz, giro = Sorteio(&e) * 6.2831853f;
        float alto = 0.22f + 0.30f * Sorteio(&e), tom = 0.75f + 0.45f * Sorteio(&e), torto = Sorteio(&e) - 0.5f;
        float gx = (s_alt(x + 0.25f, z) - s_alt(x - 0.25f, z)) * 2.0f, gz = (s_alt(x, z + 0.25f) - s_alt(x, z - 0.25f)) * 2.0f;
        if (gx * gx + gz * gz > s_tan * s_tan) continue;
        float c = cosf(giro) * 0.035f, s = sinf(giro) * 0.035f, y = s_alt(x, z);
        Vert(pos, cor, n++, x - c, s_alt(x - c, z - s), z - s, s_def.cor_capim, 0.55f * tom);
        Vert(pos, cor, n++, x + c, s_alt(x + c, z + s), z + s, s_def.cor_capim, 0.55f * tom);
        Vert(pos, cor, n++, x - s * torto * 3.0f, y + alto, z + c * torto * 3.0f, s_def.cor_capim, 1.15f * tom);
    }
    for (int i = 0; i < s_def.pedras; i++) {
        float x = x0 + Sorteio(&e) * lx, z = z0 + Sorteio(&e) * lz, r = 0.05f + 0.10f * Sorteio(&e);
        float giro = Sorteio(&e) * 6.2831853f, tom = 0.8f + 0.35f * Sorteio(&e), y = s_alt(x, z);
        float px[3], pz[3];
        for (int k = 0; k < 3; k++) {
            px[k] = x + r * cosf(giro + (float)k * 2.0943951f);
            pz[k] = z + r * sinf(giro + (float)k * 2.0943951f);
        }
        for (int k = 0; k < 3; k++) {
            int j = (k + 1) % 3;
            Vert(pos, cor, n++, px[k], s_alt(px[k], pz[k]) - 0.01f, pz[k], s_def.cor_pedra, 0.6f * tom);
            Vert(pos, cor, n++, px[j], s_alt(px[j], pz[j]) - 0.01f, pz[j], s_def.cor_pedra, 0.6f * tom);
            Vert(pos, cor, n++, x, y + r * 0.6f, z, s_def.cor_pedra, 1.0f * tom);
        }
    }
    return n;
}

int Detalhe_Passo(float cam_x, float cam_z)
{
    if (!s_ligado || s_n_setores <= 0) return -1;
    /* o setor mais perto, dentro do raio, que ainda não está guardado */
    int melhor = -1;
    float melhor_d = s_def.raio;
    for (int s = 0; s < s_n_setores; s++) {
        float d = DistSetor(s, cam_x, cam_z);
        if (d >= melhor_d) continue;
        int tem = 0;
        for (int i = 0; i < DET_SLOTS && !tem; i++) tem = s_slot[i].setor == s;
        if (!tem) {
            melhor = s;
            melhor_d = d;
        }
    }
    if (melhor < 0) return -1;
    /* o lugar: um vago ou o do setor mais longe que já saiu do raio */
    int lugar = -1;
    float longe = s_def.raio;
    for (int i = 0; i < DET_SLOTS; i++) {
        if (s_slot[i].setor < 0) {
            lugar = i;
            break;
        }
        float d = DistSetor(s_slot[i].setor, cam_x, cam_z);
        if (d >= longe) {
            lugar = i;
            longe = d;
        }
    }
    if (lugar < 0) return -1;
    s_slot[lugar].n = Detalhe_Montar(melhor, s_slot[lugar].pos, s_slot[lugar].cor);
    s_slot[lugar].setor = melhor;
    return melhor;
}

int Detalhe_Juntar(MATRIX local_screen, float cam_x, float cam_z, Saida *s)
{
    if (!s_ligado) return 0;
    int n = 0;
    Recorte_Descarte(0.0f); /* os fios têm as duas faces */
    for (int i = 0; i < DET_SLOTS; i++) {
        if (s_slot[i].setor < 0 || s_slot[i].n <= 0 || DistSetor(s_slot[i].setor, cam_x, cam_z) >= s_def.raio) continue;
        n += Recorte_Triangulos(s_slot[i].pos, s_slot[i].cor, NULL, s_slot[i].n, local_screen, s);
    }
    return n;
}

/* ------------------------------------------------------------------ DETALHETEST */

/* o chão do teste: ondulado, e uma rampa de 56 graus a partir de x = 8 */
static float AlturaTeste(float x, float z) { return (x > 8.0f ? 1.5f * (x - 8.0f) : 0.0f) + 0.2f * sinf(0.7f * z); }

int Detalhe_Teste(MATRIX view_screen, char *msg, int max)
{
    static TerrSetor setores[16];
    static VECTOR pa[DET_VERTS], ca[DET_VERTS], pb[DET_VERTS], cb[DET_VERTS];
    static xyz_t sxyz[DET_VERTS * 4] __attribute__((aligned(16)));
    static color_t srgba[DET_VERTS * 4] __attribute__((aligned(16)));
    /* guarda o estado do jogo */
    DetalheAltura alt0 = s_alt;
    const TerrSetor *set0 = s_setores;
    int n0 = s_n_setores, lig0 = s_ligado;
    DetalheDef def0 = s_def;
    for (int s = 0; s < 16; s++) {
        setores[s].min[0] = -32.0f + 16.0f * (float)(s % 4);
        setores[s].min[2] = -32.0f + 16.0f * (float)(s / 4);
        setores[s].max[0] = setores[s].min[0] + 16.0f;
        setores[s].max[2] = setores[s].min[2] + 16.0f;
        setores[s].min[1] = -1.0f;
        setores[s].max[1] = 40.0f;
    }
    Detalhe_Chao(AlturaTeste, setores, 16);
    DetalheDef d = { 48, 12, 18.0f, 30.0f, 7u, { 0.35f, 0.55f, 0.20f }, { 0.50f, 0.48f, 0.45f } };
    Detalhe_Ligar(&d);
    /* 1) o mesmo setor duas vezes sai igual; com outra semente, outro */
    int na = Detalhe_Montar(10, pa, ca), nb = Detalhe_Montar(10, pb, cb);
    int igual = na > 0 && na == nb && memcmp(pa, pb, sizeof(VECTOR) * (size_t)na) == 0;
    d.semente = 8u;
    Detalhe_Ligar(&d);
    nb = Detalhe_Montar(10, pb, cb);
    int outro = nb > 0 && (nb != na || memcmp(pa, pb, sizeof(VECTOR) * (size_t)na) != 0);
    d.semente = 7u;
    Detalhe_Ligar(&d);
    /* 2) as bases do capim no chão e dentro do setor; nenhum fio na rampa; o setor 10 (x de 0 a 16) tem capim dos dois
     * lados da conta: o plano tem, a rampa não */
    int fora = 0, alto = 0, rampa = 0, fios = 0, fios_plano = 0; /* (alto: as bases fora do chão) */
    for (int s = 0; s < 16; s++) {
        int n = Detalhe_Montar(s, pa, ca), nf = n - d.pedras * 9; /* o capim vem antes das pedras */
        for (int v = 0; v < n; v++) {
            if (pa[v][0] < setores[s].min[0] - 0.2f || pa[v][0] > setores[s].max[0] + 0.2f || pa[v][2] < setores[s].min[2] - 0.2f ||
                pa[v][2] > setores[s].max[2] + 0.2f)
                fora++;
        }
        for (int v = 0; v < nf; v += 3) {
            fios++;
            for (int k = 0; k < 2; k++)
                if (fabsf(pa[v + k][1] - AlturaTeste(pa[v + k][0], pa[v + k][2])) > 1e-4f) alto++;
            if (pa[v][0] > 8.3f) rampa++;
            if (s == 10 && pa[v][0] < 7.7f) fios_plano++;
        }
    }
    /* 3) da origem, com o raio 18: os 4 setores do meio e os 8 da borda (12), um por passo; o 13º passo não tem o que
     * fazer (os 4 cantos estão a 22,6 m) */
    int passos = 0, um_por_vez = 1;
    while (passos < 20) {
        int antes = 0, depois = 0;
        for (int i = 0; i < DET_SLOTS; i++) antes += s_slot[i].setor >= 0;
        if (Detalhe_Passo(0.0f, 0.0f) < 0) break;
        for (int i = 0; i < DET_SLOTS; i++) depois += s_slot[i].setor >= 0;
        if (depois != antes + 1) um_por_vez = 0;
        passos++;
    }
    /* 4) o desenho da origem, olhando para o -Z: escreve vértices */
    MATRIX mundo_vista, local_mundo, ls;
    VECTOR cam = { 0.0f, 1.7f, 0.0f, 1.0f }, rot = { 0.0f, 0.0f, 0.0f, 1.0f }, zero = { 0.0f, 0.0f, 0.0f, 1.0f };
    create_world_view(mundo_vista, cam, rot);
    create_local_world(local_mundo, zero, zero);
    create_local_screen(ls, local_mundo, mundo_vista, view_screen);
    Saida sa = { sxyz, srgba, 0, 0, DET_VERTS * 4, 0, 0 };
    int desenho = Detalhe_Juntar(ls, 0.0f, 0.0f, &sa);
    /* 5) andando para o canto (30, 30), o canto entra no lugar de um setor que ficou longe */
    int canto = -1;
    for (int k = 0; k < 20 && canto != 15; k++) {
        int g = Detalhe_Passo(30.0f, 30.0f);
        if (g < 0) break;
        if (g == 15) canto = g;
    }
    int ok = igual && outro && fora == 0 && alto == 0 && rampa == 0 && fios > 0 && fios_plano > 0 && passos == 12 && um_por_vez &&
             desenho > 0 && canto == 15;
    snprintf(msg, (size_t)max,
             "o setor igual %s, outra semente %s; %d fios (%d no plano do setor 10), %d na rampa, %d bases fora do chao, %d vertices fora do "
             "setor; %d passos ate encher (um por vez %s); o desenho %d vertices; o canto %s",
             igual ? "sim" : "NAO", outro ? "muda" : "IGUAL", fios, fios_plano, rampa, alto, fora, passos, um_por_vez ? "sim" : "NAO", desenho,
             canto == 15 ? "entrou" : "NAO entrou");
    /* devolve o estado do jogo */
    Detalhe_Chao(alt0, set0, n0);
    if (lig0) Detalhe_Ligar(&def0);
    else Detalhe_Ligar(NULL);
    return ok;
}
