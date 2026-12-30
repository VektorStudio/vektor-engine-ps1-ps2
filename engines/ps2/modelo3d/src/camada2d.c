#include "camada2d.h"
#include "sprite3d.h"

#include <stdio.h>
#include <string.h>

static C2dItem s_itens[C2D_MAX];

static int Limite(int v, int lo, int hi) { return v < lo ? lo : v > hi ? hi : v; }

static C2dItem *Novo(int n, int tipo, int x, int y, int l, int a)
{
    if (n < 0 || n >= C2D_MAX || l <= 0 || a <= 0) return 0;
    C2dItem *it = &s_itens[n];
    memset(it, 0, sizeof *it);
    it->tipo = tipo;
    it->x = x;
    it->y = y;
    it->l = l;
    it->a = a;
    it->r = it->g = it->b = 255;
    it->alfa = 128;
    return it;
}

int C2d_Retangulo(int n, int x, int y, int l, int a, int r, int g, int b, int alfa)
{
    C2dItem *it = Novo(n, C2D_RETANGULO, x, y, l, a);
    if (!it) return 0;
    it->r = Limite(r, 0, 255);
    it->g = Limite(g, 0, 255);
    it->b = Limite(b, 0, 255);
    it->alfa = Limite(alfa, 0, 128);
    return 1;
}

int C2d_Barra(int n, int x, int y, int l, int a, float valor, int r, int g, int b)
{
    C2dItem *it = Novo(n, C2D_BARRA, x, y, l, a);
    if (!it) return 0;
    it->r = Limite(r, 0, 255);
    it->g = Limite(g, 0, 255);
    it->b = Limite(b, 0, 255);
    it->valor = valor < 0.0f ? 0.0f : valor > 1.0f ? 1.0f : valor;
    return 1;
}

int C2d_ImagemRet(int n, int atlas, int u, int v, int ul, int ua, int x, int y, float escala)
{
    if (escala <= 0.0f || ul <= 0 || ua <= 0) return 0;
    C2dItem *it = Novo(n, C2D_IMAGEM, x, y, (int)((float)ul * escala + 0.5f), (int)((float)ua * escala + 0.5f));
    if (!it) return 0;
    it->atlas = atlas;
    it->u = u;
    it->v = v;
    it->ul = ul;
    it->ua = ua;
    return 1;
}

int C2d_Imagem(int n, int atlas, int quadro, int x, int y, float escala)
{
    if (atlas < 0 || atlas >= g_SpritesIaCount || atlas >= SPR_ATLAS_MAX) return 0;
    const Ps2SpriteIa *a = &g_SpritesIa[atlas];
    if (quadro < 0 || quadro >= a->quadros) return 0;
    const unsigned short *r = a->ret + 4 * quadro;
    return C2d_ImagemRet(n, atlas, r[0], r[1], r[2], r[3], x, y, escala);
}

void C2d_Apagar(int n)
{
    if (n >= 0 && n < C2D_MAX) s_itens[n].tipo = C2D_NADA;
}

void C2d_Limpar(void) { memset(s_itens, 0, sizeof s_itens); }

const C2dItem *C2d_Item(int n) { return n >= 0 && n < C2D_MAX && s_itens[n].tipo != C2D_NADA ? &s_itens[n] : 0; }

int C2d_Usados(void)
{
    int k = 0;
    for (int i = 0; i < C2D_MAX; i++) k += s_itens[i].tipo != C2D_NADA;
    return k;
}

int C2d_Teste(char *msg, int max)
{
    C2dItem antes[C2D_MAX];
    memcpy(antes, s_itens, sizeof antes);
    C2d_Limpar();
    int erros = 0;
    /* os limites: o número fora, o tamanho zero, a cor e o alfa cortados, o valor da barra entre 0 e 1 */
    erros += C2d_Retangulo(-1, 0, 0, 10, 10, 1, 2, 3, 128) != 0 || C2d_Retangulo(C2D_MAX, 0, 0, 10, 10, 1, 2, 3, 128) != 0;
    erros += C2d_Retangulo(0, 0, 0, 0, 10, 1, 2, 3, 128) != 0;
    erros += C2d_Retangulo(3, 10, 20, 30, 40, 300, -5, 7, 200) != 1;
    const C2dItem *r = C2d_Item(3);
    erros += !r || r->r != 255 || r->g != 0 || r->b != 7 || r->alfa != 128 || r->x != 10 || r->l != 30;
    C2d_Barra(1, 0, 0, 100, 8, 1.5f, 0, 255, 0);
    float v1 = C2d_Item(1) ? C2d_Item(1)->valor : -1.0f;
    C2d_Barra(1, 0, 0, 100, 8, -0.5f, 0, 255, 0);
    float v0 = C2d_Item(1) ? C2d_Item(1)->valor : -1.0f;
    erros += v1 != 1.0f || v0 != 0.0f;
    /* a imagem: o tamanho pela escala; o atlas que não existe recusado */
    C2d_ImagemRet(5, 0, 8, 0, 8, 16, 100, 100, 2.0f);
    const C2dItem *im = C2d_Item(5);
    erros += !im || im->l != 16 || im->a != 32 || im->u != 8;
    int im_l = im ? im->l : 0, im_a = im ? im->a : 0;
    erros += C2d_Imagem(6, -1, 0, 0, 0, 1.0f) != 0 || C2d_Imagem(6, SPR_ATLAS_MAX, 0, 0, 0, 1.0f) != 0;
    int usados = C2d_Usados();
    C2d_Apagar(3);
    int depois = C2d_Usados();
    erros += usados != 3 || depois != 2 || C2d_Item(3) != 0;
    memcpy(s_itens, antes, sizeof antes);
    snprintf(msg, (size_t)max, "limites recusados e cortados; a barra entre 0 e 1 (%.1f e %.1f); a imagem na escala 2: %dx%d; %d itens, %d depois de apagar um",
             (double)v1, (double)v0, im_l, im_a, usados, depois);
    return erros == 0;
}
