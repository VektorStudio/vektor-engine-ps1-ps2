#include "anel.h"
#include "doutor.h"

#include <string.h>
#include <graph.h>
#include <gs_gp.h>
#include <gs_psm.h>
#include <gif_tags.h>
#ifdef PS2_DESENHO_VU1
#include "vu1.h"
#endif

/* a largura do buffer do GS: múltiplos de 64; no PSMT4, de 128 (como o CarregarUma do mundo.c) */
static int Buffer(int lado, int bits) { return bits == 4 ? (lado < 128 ? 128 : lado) : (lado < 64 ? 64 : lado); }

int Anel_Iniciar(Anel *a, int espacos, int lado_max, const char *nome)
{
    memset(a, 0, sizeof *a);
    if (espacos < 1 || espacos > ANEL_MAX_ESPACOS) return 0;
    int b = Buffer(lado_max, 8);
    for (int i = 0; i < espacos; i++) {
        /* a textura numa página (a arrumada do PACOTE v2 pede) e a paleta logo depois, num bloco */
        int t = graph_vram_allocate(b, lado_max, GS_PSM_8, GRAPH_ALIGN_PAGE);
        int c = t >= 0 ? graph_vram_allocate(16, 16, GS_PSM_32, GRAPH_ALIGN_BLOCK) : -1;
        if (c < 0) return 0;
        Doutor_Vram(nome, t, graph_vram_size(b, lado_max, GS_PSM_8, GRAPH_ALIGN_PAGE));
        Doutor_Vram(nome, c, graph_vram_size(16, 16, GS_PSM_32, GRAPH_ALIGN_BLOCK));
        a->tex_end[i] = t;
        a->clut_end[i] = c;
    }
    a->espacos = espacos;
    a->lado_max = lado_max;
    return 1;
}

int Anel_Preparar(const Anel *a, AnelTex *t, const void *tex, const void *clut, int lado, int bits, int arrumada)
{
    memset(t, 0, sizeof *t);
    if (!a->espacos || lado > a->lado_max || !tex || !clut) return 0;
    if (((u32)tex & 15) || ((u32)clut & 15)) return 0; /* o DMA lê de 16 em 16 bytes */
    if (arrumada && (lado < 128 || lado % 128 != 0)) arrumada = 0;
    t->tex = tex;
    t->clut = clut;
    t->lado = lado;
    t->bits = bits;
    t->arrumada = arrumada;
    return 1;
}

void Anel_Comecar(Anel *a)
{
    a->proximo = 0;
    a->subidas = 0;
    a->acertos = 0;
}

#ifdef PS2_DESENHO_VU1
/* F5: o espaço da textura (acerto = 1) ou o que ela vai ocupar (o vazio ou o usado há mais tempo) */
static int Espaco(Anel *a, const AnelTex *t, int *acerto)
{
    int e = 0;
    for (int i = 0; i < a->espacos; i++) {
        if (a->dono_tex[i] == t->tex && a->dono_clut[i] == t->clut) {
            *acerto = 1;
            return i;
        }
        if (!a->dono_tex[i]) e = i, a->uso[i] = 0; /* (o vazio ganha: uso 0) */
        if (a->uso[i] < a->uso[e]) e = i;
    }
    *acerto = 0;
    return e;
}

/* o cabeçalho de uma subida (A+D: BITBLTBUF, TRXPOS, TRXREG, TRXDIR) e a GIFTAG da imagem */
static void Cabecalho(qword_t *c, int endereco, int largura_buffer, int psm, int w, int h, int qwords)
{
    c[0].dw[0] = GIF_SET_TAG(4, 0, 0, 0, GIF_FLG_PACKED, 1);
    c[0].dw[1] = GIF_REG_AD;
    c[1].dw[0] = GS_SET_BITBLTBUF(0, 0, 0, endereco >> 6, largura_buffer >> 6, psm);
    c[1].dw[1] = GS_REG_BITBLTBUF;
    c[2].dw[0] = GS_SET_TRXPOS(0, 0, 0, 0, 0);
    c[2].dw[1] = GS_REG_TRXPOS;
    c[3].dw[0] = GS_SET_TRXREG(w, h);
    c[3].dw[1] = GS_REG_TRXREG;
    c[4].dw[0] = GS_SET_TRXDIR(0);
    c[4].dw[1] = GS_REG_TRXDIR;
    c[5].dw[0] = GIF_SET_TAG(qwords, 0, 0, 0, GIF_FLG_IMAGE, 0);
    c[5].dw[1] = 0;
}

int Anel_Usar(Anel *a, const AnelTex *t, texbuffer_t *tb, clutbuffer_t *cb)
{
    if (!a->espacos || !t->tex) return 0;
    int acerto, e = Espaco(a, t, &acerto);
    a->uso[e] = ++a->relogio;
    int psm = t->bits == 4 ? GS_PSM_4 : GS_PSM_8, buf = Buffer(t->lado, t->bits);
    if (acerto) a->acertos++; /* F5: já está no espaço: só o TEX0 */
    else {
        a->dono_tex[e] = t->tex;
        a->dono_clut[e] = t->clut;
        int cl = t->bits == 4 ? 8 : 16, ca = t->bits == 4 ? 2 : 16;
        /* a imagem: a arrumada sobe como 32 bits (lado/2 de largura, como no CarregarUma); a outra no formato dela */
        int w = t->arrumada ? t->lado / 2 : t->lado, h = t->arrumada ? (t->bits == 4 ? t->lado / 4 : t->lado / 2) : t->lado;
        int ipsm = t->arrumada ? GS_PSM_32 : psm, ibuf = t->arrumada ? t->lado / 2 : buf;
        int bytes = t->arrumada ? w * h * 4 : t->lado * t->lado * t->bits / 8;
        qword_t c[13] __attribute__((aligned(16)));
        Cabecalho(c, a->tex_end[e], ibuf < 64 ? 64 : ibuf, ipsm, w, h, bytes / 16);
        Vu1_DiretoHL(c, 6, 1, 1);
        Vu1_DiretoHL((const qword_t *)t->tex, bytes / 16, 0, 0);
        Cabecalho(c, a->clut_end[e], 64, GS_PSM_32, cl, ca, cl * ca * 4 / 16);
        /* a paleta e, no fim, o TEXFLUSH (com EOP) */
        Vu1_DiretoHL(c, 6, 1, 0);
        Vu1_DiretoHL((const qword_t *)t->clut, cl * ca * 4 / 16, 0, 0);
        c[0].dw[0] = GIF_SET_TAG(1, 1, 0, 0, GIF_FLG_PACKED, 1);
        c[0].dw[1] = GIF_REG_AD;
        c[1].dw[0] = 1;
        c[1].dw[1] = GS_REG_TEXFLUSH;
        Vu1_DiretoHL(c, 2, 1, 0);
        a->subidas++;
    }
    memset(tb, 0, sizeof *tb);
    memset(cb, 0, sizeof *cb);
    tb->address = (u32)a->tex_end[e];
    tb->width = (u32)buf;
    tb->psm = (u32)psm;
    tb->info.width = (unsigned char)draw_log2(t->lado);
    tb->info.height = (unsigned char)draw_log2(t->lado);
    tb->info.components = TEXTURE_COMPONENTS_RGB;
    tb->info.function = TEXTURE_FUNCTION_MODULATE;
    cb->address = (u32)a->clut_end[e];
    cb->psm = GS_PSM_32;
    cb->storage_mode = CLUT_STORAGE_MODE1;
    cb->start = 0;
    cb->load_method = CLUT_LOAD;
    return 1;
}
#else
int Anel_Usar(Anel *a, const AnelTex *t, texbuffer_t *tb, clutbuffer_t *cb)
{
    (void)a;
    (void)t;
    (void)tb;
    (void)cb;
    return 0;
}
#endif
