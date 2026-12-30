#include "rw.h"
#include "orwf.h"
#include "rw_txdps2.h"
#include "disco.h"
#include "luz.h"
#include "doutor.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <malloc.h>
#include <math.h>
#include <fcntl.h>
#include <unistd.h>
#include <kernel.h>
#include <dma.h>
#include <graph.h>
#include <packet.h>
#include <gs_psm.h>
#include <gs_gp.h>
#include <gif_tags.h>

static RwModelo s_mod[RW_MAX_MODELOS];
static RwTextura s_tex[RW_MAX_TEXTURAS];
static int s_n_tex;

/* a memória da sala (item 26b): com o modo de sala ligado, o que os modelos pedem vem de uma arena fixa (a RAM da sala) e
 * as texturas de um espaço fixo da VRAM; Rw_SalaComecar volta os dois para o zero (sem vazamento nem fragmentação) */
#ifdef PS2_DESENHO_PS2GL
/* DT-500 (29/11): no ps2gl (só de teste, fora da ISO) o maior bloco livre na hora da arena é de 3659 KB (o heap de
 * 10,6 MB cheio, 72 KB livres nele; medido no RWCICLO): 2 MB cabem com folga e sobram para as salas de teste (KB) */
#define RW_ARENA_SALA (2 * 1024 * 1024)
#else
#define RW_ARENA_SALA (4 * 1024 * 1024)
#endif
#ifndef PS2_DESENHO_PS2GL
#define RW_VRAM_SALA 131072 /* 512 KB (palavras de 32 bits): comporta texturas PSMT8 de ate 256x256 */
#else
#define RW_VRAM_SALA 65536
#endif
static unsigned char *s_arena;
static size_t s_arena_uso;
static int s_vram_sala = -1, s_vram_uso, s_em_sala, s_tex_globais;

static void *Mem(size_t t)
{
    if (!s_em_sala) return memalign(16, t);
    if (!s_arena) s_arena = (unsigned char *)memalign(64, RW_ARENA_SALA);
    size_t o = (s_arena_uso + 15) & ~(size_t)15;
    if (!s_arena || o + t > RW_ARENA_SALA) return 0;
    s_arena_uso = o + t;
    return s_arena + o;
}

/*
 * P26 (13/11/2026): o bloco da arena do orwf numa carga. Antes o orwf fazia um calloc por objeto (centenas por DFF ou TXD)
 * numa lista que crescia por realloc, e um free por objeto no fim. Agora há um pedido só ao heap por carga, do tamanho do
 * arquivo x RW_ORWF_FATOR + RW_ORWF_BASE, solto no fim: nada fica preso entre as cargas. Não é um buffer fixo porque a
 * memória fixa a mais quebra o Farol no Play! (docs/notas_de_campo/ps2-play-texgs.md). O maior uso visto fica em
 * s_orwf_pico (o RWCICLO escreve). Sem espaço, o orwf devolve ORWF_ERR_NOMEM e a carga falha com o aviso.
 */
#define RW_ORWF_FATOR 4
#define RW_ORWF_BASE (64 * 1024)
static size_t s_orwf_pico, s_orwf_pico_arquivo;
static size_t s_orwf_tam_arquivo;

static void OrwfPedir(orwf_arena *a, size_t tam_arquivo)
{
    size_t t = tam_arquivo * RW_ORWF_FATOR + RW_ORWF_BASE;
    s_orwf_tam_arquivo = tam_arquivo;
    orwf_arena_usar(a, memalign(16, t), t);
}

static void OrwfSoltar(orwf_arena *a)
{
    if (a->used > s_orwf_pico) {
        s_orwf_pico = a->used;
        s_orwf_pico_arquivo = s_orwf_tam_arquivo;
    }
    free(a->base);
    orwf_arena_usar(a, 0, 0);
}

static void Solta(void *p)
{
    if (s_arena && (unsigned char *)p >= s_arena && (unsigned char *)p < s_arena + RW_ARENA_SALA) return; /* da arena: some no recomeço */
    free(p);
}

static void Liberar(RwModelo *m)
{
    Solta(m->pos);
    Solta(m->nrm);
    Solta(m->st);
    Solta(m->cor);
    Solta(m->cor_luz);
    Solta(m->cor_i);
    memset(m, 0, sizeof *m);
}

static int Reservar(RwModelo *m, int n)
{
    size_t t = (size_t)(n > 0 ? n : 1) * 16;
    m->pos = (VECTOR *)Mem(t);
    m->nrm = (VECTOR *)Mem(t);
    m->st = (VECTOR *)Mem(t);
    m->cor = (VECTOR *)Mem(t);
    m->cor_luz = (VECTOR *)Mem(t);
    m->cor_i = (u32(*)[4])Mem(t);
    if (!m->pos || !m->nrm || !m->st || !m->cor || !m->cor_luz || !m->cor_i) return 0;
    m->n = 0;
    return 1;
}

/* a lista de materiais do RenderWare: cada entrada é -1 (um material novo, o próximo da lista dos únicos) ou o número de
 * uma entrada anterior (o mesmo material de novo); devolve o material único da entrada i */
static int Unico(const int32_t *refs, uint32_t n, uint32_t i, int prof)
{
    if (i >= n || prof > 64) return -1;
    if (!refs || refs[i] < 0) {
        int u = 0;
        for (uint32_t j = 0; j < i; j++) u += !refs || refs[j] < 0;
        return u;
    }
    if ((uint32_t)refs[i] >= i) return -1;
    return Unico(refs, n, (uint32_t)refs[i], prof + 1);
}

static const orwf_material *Material(const int32_t *refs, const orwf_material *unicos, uint32_t n, uint32_t i)
{
    if (!unicos) return 0;
    int u = Unico(refs, n, i, 0), total = 0;
    for (uint32_t j = 0; j < n; j++) total += !refs || refs[j] < 0;
    return u >= 0 && u < total ? &unicos[u] : 0;
}

/* a textura de um material (pelo nome, sem diferença de maiúsculas), ou -1 */
static int TexturaDe(const orwf_material *mat)
{
    if (!mat || !mat->texture || !mat->texture->name) return -1;
    for (int i = 0; i < s_n_tex; i++) {
        const char *a = s_tex[i].nome, *b = mat->texture->name;
        while (*a && *b && (*a | 32) == (*b | 32)) {
            a++;
            b++;
        }
        if (!*a && !*b) return s_tex[i].na_vram ? i : -1;
    }
    return -1;
}

/* começa uma parte nova (os triângulos de uma textura) se a última já tem vértices; 0 = partes demais */
static int Parte(RwModelo *m, int tex)
{
    if (m->partes > 0 && m->parte[m->partes - 1].n == 0) {
        m->parte[m->partes - 1].tex = tex;
        return 1;
    }
    if (m->partes >= RW_MAX_PARTES) return 0;
    RwParte *p = &m->parte[m->partes++];
    p->ini = m->n;
    p->n = 0;
    p->tex = tex;
    return 1;
}

/* um vértice: a posição já no espaço do modelo, a normal (ou 0), o S/T e a cor = prelit x material (255 = 1,0) */
static void Vertice(RwModelo *m, const float *p, const float *n, const orwf_uv *uv, const orwf_rgba *pre, const orwf_material *mat)
{
    int k = m->n++;
    m->parte[m->partes - 1].n++;
    m->st[k][0] = uv ? uv->u : 0.0f;
    m->st[k][1] = uv ? uv->v : 0.0f;
    m->st[k][2] = 0.0f;
    m->st[k][3] = 1.0f;
    for (int e = 0; e < 3; e++) {
        m->pos[k][e] = p[e];
        m->nrm[k][e] = n ? n[e] : 0.0f;
        if (p[e] < m->min[e]) m->min[e] = p[e];
        if (p[e] > m->max[e]) m->max[e] = p[e];
    }
    m->pos[k][3] = 1.0f;
    m->nrm[k][3] = 0.0f;
    float c[4] = { 1.0f, 1.0f, 1.0f, 1.0f };
    if (pre) {
        c[0] = pre->r / 255.0f;
        c[1] = pre->g / 255.0f;
        c[2] = pre->b / 255.0f;
        c[3] = pre->a / 255.0f;
    }
    if (mat) {
        c[0] *= mat->color.r / 255.0f;
        c[1] *= mat->color.g / 255.0f;
        c[2] *= mat->color.b / 255.0f;
        c[3] *= mat->color.a / 255.0f;
    }
    for (int e = 0; e < 4; e++) {
        m->cor[k][e] = c[e];
        m->cor_luz[k][e] = c[e];
        m->cor_i[k][e] = (u32)(c[e] * 128.0f + 0.5f);
    }
}

static void Comecar(RwModelo *m)
{
    for (int e = 0; e < 3; e++) {
        m->min[e] = 1e30f;
        m->max[e] = -1e30f;
    }
}

/* a matriz de mundo de cada moldura (direita, cima, frente, posição: v' = x*D + y*C + z*F + P), composta com as mães */
static int Molduras(const orwf_clump *c, float (*w)[12])
{
    char pronta[256];
    uint32_t n = c->num_frames > 256 ? 256 : c->num_frames;
    memset(pronta, 0, sizeof pronta);
    for (int volta = 0; volta < 256; volta++) {
        int faltou = 0;
        for (uint32_t i = 0; i < n; i++) {
            if (pronta[i]) continue;
            const orwf_frame *f = &c->frames[i];
            float l[12];
            for (int e = 0; e < 3; e++) {
                l[e] = f->right[e];
                l[3 + e] = f->up[e];
                l[6 + e] = f->at[e];
                l[9 + e] = f->pos[e];
            }
            if (f->parent < 0 || (uint32_t)f->parent >= n) {
                memcpy(w[i], l, sizeof l);
                pronta[i] = 1;
            } else if (pronta[f->parent]) {
                const float *p = w[f->parent];
                for (int lin = 0; lin < 4; lin++)
                    for (int e = 0; e < 3; e++)
                        w[i][lin * 3 + e] = l[lin * 3] * p[e] + l[lin * 3 + 1] * p[3 + e] + l[lin * 3 + 2] * p[6 + e] + (lin == 3 ? p[9 + e] : 0.0f);
                pronta[i] = 1;
            } else faltou = 1;
        }
        if (!faltou) return 1;
    }
    return 0; /* um ciclo nas mães */
}

static int DeClump(RwModelo *m, const orwf_clump *c, char *erro, int max)
{
    static float w[256][12];
    if (c->num_frames > 256 || !Molduras(c, w)) {
        snprintf(erro, (size_t)max, "molduras demais ou em ciclo (%u)", (unsigned)c->num_frames);
        return 0;
    }
    int total = 0;
    for (uint32_t a = 0; a < c->num_atomics; a++) {
        const orwf_atomic *at = &c->atomics[a];
        if (at->geometry < 0 || (uint32_t)at->geometry >= c->num_geometries) continue;
        const orwf_geometry *g = &c->geometries[at->geometry];
        if (g->tris && g->morph && g->morph[0].verts) total += (int)g->num_tris * 3;
    }
    if (total <= 0 || total > RW_MAX_VERTS) {
        snprintf(erro, (size_t)max, "%d vertices de triangulos (de 1 a %d)", total, RW_MAX_VERTS);
        return 0;
    }
    if (!Reservar(m, total)) {
        snprintf(erro, (size_t)max, "sem memoria para %d vertices", total);
        return 0;
    }
    Comecar(m);
    /* uma passada por textura (-1 = sem): os triângulos de cada uma ficam juntos, numa parte */
    for (int tx = -1; tx < s_n_tex; tx++) {
        if (!Parte(m, tx)) {
            snprintf(erro, (size_t)max, "texturas demais num modelo (ate %d)", RW_MAX_PARTES);
            return 0;
        }
        for (uint32_t a = 0; a < c->num_atomics; a++) {
            const orwf_atomic *at = &c->atomics[a];
            if (at->geometry < 0 || (uint32_t)at->geometry >= c->num_geometries) continue;
            const orwf_geometry *g = &c->geometries[at->geometry];
            if (!g->tris || !g->morph || !g->morph[0].verts) continue;
            const float *mw = (at->frame >= 0 && (uint32_t)at->frame < c->num_frames) ? w[at->frame] : 0;
            static const float ident[12] = { 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0 };
            if (!mw) mw = ident;
            const orwf_v3 *vs = g->morph[0].verts, *ns = g->morph[0].normals;
            for (uint32_t t = 0; t < g->num_tris; t++) {
                const orwf_tri *tr = &g->tris[t];
                const orwf_material *mat = Material(g->mat_refs, g->materials, g->num_materials, tr->mat);
                if (TexturaDe(mat) != tx) continue;
                for (int k = 0; k < 3; k++) {
                    uint32_t v = tr->v[k] < g->num_verts ? tr->v[k] : 0;
                    float p[3], nn[3];
                    for (int e = 0; e < 3; e++) {
                        p[e] = vs[v].x * mw[e] + vs[v].y * mw[3 + e] + vs[v].z * mw[6 + e] + mw[9 + e];
                        if (ns) nn[e] = ns[v].x * mw[e] + ns[v].y * mw[3 + e] + ns[v].z * mw[6 + e];
                    }
                    Vertice(m, p, ns ? nn : 0, g->uv[0] ? &g->uv[0][v] : 0, g->prelit ? &g->prelit[v] : 0, mat);
                }
                m->tris++;
            }
            if (tx == -1) m->atomics++;
        }
    }
    if (m->partes > 0 && m->parte[m->partes - 1].n == 0) m->partes--;
    return 1;
}

/* P39 (13/11/2026): a árvore de setores é percorrida por laço com pilha fixa, não por recursão (a profundidade vem do
 * arquivo). O orwf já recusa mais de 64 níveis de blocos e 128 de setores; a pilha cabe a árvore mais funda que ele
 * aceita (cada nível empilha no máximo 1 irmão), e se encher a carga é recusada em vez de estourar a pilha do EE. */
#define RW_SETOR_PILHA 130

/* o próximo setor atômico na ordem esquerda -> direita; 0 no fim; *cheia = 1 se a pilha encheu */
static const orwf_sector *ProximoAtomico(const orwf_sector **pilha, int *topo, int *cheia)
{
    while (*topo > 0) {
        const orwf_sector *s = pilha[--*topo];
        if (!s) continue;
        if (s->is_atomic) return s;
        if (*topo + 2 > RW_SETOR_PILHA) {
            *cheia = 1;
            return 0;
        }
        pilha[(*topo)++] = s->right; /* a direita embaixo: a esquerda sai primeiro, como na recursão de antes */
        pilha[(*topo)++] = s->left;
    }
    return 0;
}

/* os vértices de triângulos do mundo; -1 se a árvore é funda demais */
static int ContarSetor(const orwf_sector *raiz)
{
    const orwf_sector *pilha[RW_SETOR_PILHA];
    int topo = 0, cheia = 0, total = 0;
    pilha[topo++] = raiz;
    for (const orwf_sector *s; (s = ProximoAtomico(pilha, &topo, &cheia)) != 0;)
        if (s->verts && s->tris) total += (int)s->num_tris * 3;
    return cheia ? -1 : total;
}

static void SetorAtomicoParaModelo(RwModelo *m, const orwf_world *wd, const orwf_sector *s, int tx)
{
    if (!s->verts || !s->tris) return;
    for (uint32_t t = 0; t < s->num_tris; t++) {
        const orwf_wtri *tr = &s->tris[t];
        const orwf_material *mat = Material(wd->mat_refs, wd->materials, wd->num_materials, (uint32_t)s->mat_base + tr->mat);
        if (TexturaDe(mat) != tx) continue;
        for (int k = 0; k < 3; k++) {
            uint32_t v = tr->v[k] < s->num_verts ? tr->v[k] : 0;
            float p[3] = { s->verts[v].x, s->verts[v].y, s->verts[v].z }, nn[3];
            if (s->normals)
                for (int e = 0; e < 3; e++) nn[e] = (float)s->normals[v * 4 + e] / 128.0f;
            Vertice(m, p, s->normals ? nn : 0, s->uv[0] ? &s->uv[0][v] : 0, s->prelit ? &s->prelit[v] : 0, mat);
        }
        m->tris++;
    }
    if (tx == -1) m->setores++; /* uma vez por setor (a passada sem textura passa por todos) */
}

/* 0 se a árvore é funda demais (o ContarSetor já recusou antes; aqui é a mesma conta) */
static int SetorParaModelo(RwModelo *m, const orwf_world *wd, const orwf_sector *raiz, int tx)
{
    const orwf_sector *pilha[RW_SETOR_PILHA];
    int topo = 0, cheia = 0;
    pilha[topo++] = raiz;
    for (const orwf_sector *s; (s = ProximoAtomico(pilha, &topo, &cheia)) != 0;)
        SetorAtomicoParaModelo(m, wd, s, tx);
    return !cheia;
}

static int DeMundo(RwModelo *m, const orwf_world *wd, char *erro, int max)
{
    if (wd->format & ORWF_GEO_NATIVE) {
        snprintf(erro, (size_t)max, "mundo com geometria nativa: ainda nao (item 23 da fila)");
        return 0;
    }
    int total = ContarSetor(wd->root);
    if (total < 0) {
        snprintf(erro, (size_t)max, "arvore de setores funda demais (mais de %d)", RW_SETOR_PILHA);
        return 0;
    }
    if (total == 0 || total > RW_MAX_VERTS) {
        snprintf(erro, (size_t)max, "%d vertices de triangulos no mundo (de 1 a %d)", total, RW_MAX_VERTS);
        return 0;
    }
    if (!Reservar(m, total)) {
        snprintf(erro, (size_t)max, "sem memoria para %d vertices", total);
        return 0;
    }
    Comecar(m);
    for (int tx = -1; tx < s_n_tex; tx++) {
        if (!Parte(m, tx)) {
            snprintf(erro, (size_t)max, "texturas demais num mundo (ate %d)", RW_MAX_PARTES);
            return 0;
        }
        if (!SetorParaModelo(m, wd, wd->root, tx)) {
            snprintf(erro, (size_t)max, "arvore de setores funda demais (mais de %d)", RW_SETOR_PILHA);
            return 0;
        }
    }
    if (m->partes > 0 && m->parte[m->partes - 1].n == 0) m->partes--;
    return 1;
}

/* ------------------------------------------------------------------ as texturas do .txd */

static void SubirPsm(const void *dados, int w, int h, int psm, int endereco, int largura_buffer)
{
    static packet_t *p;
    if (!p) p = packet_init(256, PACKET_NORMAL);
    qword_t *q = p->data;
    q = draw_texture_transfer(q, (void *)dados, w, h, psm, endereco, largura_buffer);
    q = draw_texture_flush(q);
    FlushCache(0);
    dma_channel_send_chain(DMA_CHANNEL_GIF, p->data, q - p->data, 0, 0);
    dma_wait_fast();
}

static void Subir(const void *dados, int w, int h, int endereco, int largura_buffer)
{
    SubirPsm(dados, w, h, GS_PSM_32, endereco, largura_buffer);
}

/* o lado na VRAM: a potência de 2 mais perto de baixo (de 8 até 128) */
static int Lado(int v)
{
    int l = 8;
    while (l * 2 <= v && l * 2 <= RW_TEX_LADO_MAX) l *= 2;
    return l;
}

/* a versão do RenderWare do struct de 64 bytes do raster de uma textura nativa (o 4º filho do bloco 0x15): a regra do
 * librw para os 4 bits arrumados depende dela */
static uint32_t VersaoRaster(const orwf_chunk *tn)
{
    int k = 0;
    for (const orwf_chunk *c = tn ? tn->child : 0; c; c = c->next, k++) {
        if (k != 3 || c->type != ORWF_ID_STRUCT) continue;
        if (c->is_container && c->child) return RwTxdPs2_Versao(c->child->libid);
        if (!c->is_container && c->size >= 12)
            return RwTxdPs2_Versao((uint32_t)c->data[8] | ((uint32_t)c->data[9] << 8) | ((uint32_t)c->data[10] << 16) | ((uint32_t)c->data[11] << 24));
    }
    return 0;
}

/* a textura nativa de PS2 (DT-106) em RGBA, pelo leitor próprio (rw_txdps2.c) */
static int Ps2ParaRgba(const orwf_native_texture *nt, const orwf_chunk *tn, uint8_t *rgba, char *erro, int max)
{
    RwTxdPs2Raster r;
    r.largura = nt->ps2.width;
    r.altura = nt->ps2.height;
    r.prof = nt->ps2.depth;
    r.formato = nt->ps2.raster_format;
    r.versao = nt->ps2.version;
    r.versao_rw = VersaoRaster(tn);
    r.tam_texels = nt->ps2.pixel_size;
    r.tam_paleta = nt->ps2.palette_size;
    r.dados = nt->ps2.data;
    r.tam_dados = nt->ps2.data_size;
    return RwTxdPs2_Rgba(&r, rgba, erro, max);
}

/* Lê um .txd da memória e sobe as texturas para a VRAM. Devolve quantas subiram (e as ignoradas em *ignoradas), ou -1. */
static int Rw_TxdDeBuffer(const unsigned char *buf, size_t tam, int *ignoradas, char *erro, int max)
{
    Quadro_Esperar(); /* DT-303: o que a cadeia em voo lê por referência muda aqui */
    *ignoradas = 0;
    orwf_arena a = { 0, 0, 0 };
    OrwfPedir(&a, tam);
    orwf_chunk *raiz = 0;
    orwf_err e = orwf_parse(&a, buf, tam, &raiz);
    const orwf_chunk *c = raiz;
    while (e == ORWF_OK && c && c->type != ORWF_ID_TEXDICT) c = c->next;
    orwf_txd *txd = 0;
    if (e == ORWF_OK && c) e = orwf_txd_read(&a, c, &txd);
    if (e != ORWF_OK || !c || !txd) {
        snprintf(erro, (size_t)max, "%s", e != ORWF_OK ? orwf_strerror(e) : "nao e um dicionario de texturas (.txd)");
        OrwfSoltar(&a);
        return -1;
    }
    int subiram = 0;
    /* P26 (13/11/2026): um buffer só para todas as texturas do TXD (o da maior, lida e reduzida), em vez de um malloc e
     * um memalign por textura; solto no fim. Do heap e não fixo: a memória fixa a mais quebra o Farol no Play! */
    size_t maior_rgba = 0, maior_px = 0;
    for (int i = 0; i < txd->num_textures; i++) {
        int w = txd->textures[i].width, h = txd->textures[i].height;
        if (w <= 0 || h <= 0 || w > 4096 || h > 4096) continue;
        if ((size_t)w * (size_t)h * 4 > maior_rgba) maior_rgba = (size_t)w * (size_t)h * 4;
        if ((size_t)Lado(w) * (size_t)Lado(h) * 4 > maior_px) maior_px = (size_t)Lado(w) * (size_t)Lado(h) * 4;
    }
    uint8_t *rgba_txd = maior_rgba ? (uint8_t *)memalign(64, maior_rgba) : 0;
    u32 *px_txd = maior_px ? (u32 *)memalign(64, maior_px) : 0;
    const orwf_chunk *tn = c->child;
    for (int i = 0; i < txd->num_textures && s_n_tex < RW_MAX_TEXTURAS; i++, tn = tn ? tn->next : 0) {
        while (tn && tn->type != ORWF_ID_TEXNATIVE) tn = tn->next; /* o bloco 0x15 desta textura (a versão do raster) */
        const orwf_native_texture *nt = &txd->textures[i];
        int w0 = nt->width, h0 = nt->height;
        uint8_t *rgba = w0 > 0 && h0 > 0 && w0 <= 4096 && h0 <= 4096 ? rgba_txd : 0;
        char ep[120];
        int lida = rgba && (nt->platform == ORWF_PLATFORM_PS2 ? Ps2ParaRgba(nt, tn, rgba, ep, sizeof ep) == 0 : orwf_texture_to_rgba(nt, 0, rgba) == ORWF_OK);
        if (!lida) {
            /* um formato que não é lido (ex.: a de 24 bits do PS2) */
            (*ignoradas)++;
            continue;
        }
        RwTextura *tx = &s_tex[s_n_tex];
        memset(tx, 0, sizeof *tx);
        snprintf(tx->nome, sizeof tx->nome, "%.32s", nt->name);
        tx->w = Lado(w0);
        tx->h = Lado(h0);
        /* reduz (ou repete) para o lado da VRAM, o vizinho mais perto; >128 px usa PSMT8 + CLUT (1/4 VRAM) */
        u32 *px = px_txd; /* P26: o buffer do TXD (cabe a maior reduzida) */
        int usar8 = (tx->w > 128 || tx->h > 128);
        int bw = tx->w < 64 ? 64 : tx->w;
        int end = -1, cend = -1;
        if (px) {
            for (int y = 0; y < tx->h; y++)
                for (int x = 0; x < tx->w; x++) {
                    const uint8_t *s = rgba + ((size_t)(y * h0 / tx->h) * (size_t)w0 + (size_t)(x * w0 / tx->w)) * 4;
                    px[y * tx->w + x] = (u32)s[0] | ((u32)s[1] << 8) | ((u32)s[2] << 16) | ((u32)((s[3] + 1) >> 1) << 24);
                    if (s[3] < 128) tx->alfa = 1;
                }
        }
        if (px && usar8) {
            int p_tex = graph_vram_size(bw, tx->h, GS_PSM_8, GRAPH_ALIGN_BLOCK);
            int p_clut = graph_vram_size(16, 16, GS_PSM_32, GRAPH_ALIGN_BLOCK);
            if (s_em_sala) {
                if (s_vram_sala < 0) {
                    s_vram_sala = graph_vram_allocate(512, 256, GS_PSM_32, GRAPH_ALIGN_PAGE);
                    if (s_vram_sala >= 0) Doutor_Vram("textura da sala", s_vram_sala, RW_VRAM_SALA);
                }
                if (s_vram_sala >= 0 && s_vram_uso + ((p_tex + 63) & ~63) + ((p_clut + 63) & ~63) <= RW_VRAM_SALA) {
                    end = s_vram_sala + s_vram_uso;
                    s_vram_uso += (p_tex + 63) & ~63;
                    cend = s_vram_sala + s_vram_uso;
                    s_vram_uso += (p_clut + 63) & ~63;
                }
            } else {
                end = graph_vram_allocate(bw, tx->h, GS_PSM_8, GRAPH_ALIGN_BLOCK);
                cend = end >= 0 ? graph_vram_allocate(16, 16, GS_PSM_32, GRAPH_ALIGN_BLOCK) : -1;
                if (end >= 0 && cend < 0) { graph_vram_free(end); end = -1; }
            }
        } else if (px && s_em_sala) {
            int palavras = graph_vram_size(bw, tx->h, GS_PSM_32, GRAPH_ALIGN_BLOCK);
            if (s_vram_sala < 0) {
                s_vram_sala = graph_vram_allocate(512, 256, GS_PSM_32, GRAPH_ALIGN_PAGE);
                if (s_vram_sala >= 0) Doutor_Vram("textura da sala", s_vram_sala, RW_VRAM_SALA);
            }
            if (s_vram_sala >= 0 && s_vram_uso + palavras <= RW_VRAM_SALA) {
                end = s_vram_sala + s_vram_uso;
                s_vram_uso += (palavras + 63) & ~63;
            }
        } else if (px) end = graph_vram_allocate(bw, tx->h, GS_PSM_32, GRAPH_ALIGN_BLOCK);
        if (end >= 0 && usar8 && cend >= 0) {
            static u32 pal8[256] __attribute__((aligned(64)));
            uint8_t *idx8 = (uint8_t *)rgba_txd;
            int n_pal = 0;
            for (int p = 0; p < tx->w * tx->h; p++) {
                u32 col = px[p];
                /* quantizacao uniforme 3-3-2 rapida ou tabela exata ate 256 */
                int found = -1;
                for (int k = 0; k < n_pal; k++) if (pal8[k] == col) { found = k; break; }
                if (found < 0 && n_pal < 256) { found = n_pal; pal8[n_pal++] = col; }
                if (found < 0) {
                    u32 r3 = ((col >> 5) & 7u), g3 = ((col >> 13) & 7u), b2 = ((col >> 22) & 3u);
                    found = (int)((r3 << 5) | (g3 << 2) | b2);
                    pal8[found] = col;
                }
                idx8[p] = (uint8_t)found;
            }
            SubirPsm(idx8, tx->w, tx->h, GS_PSM_8, end, bw);
            SubirPsm(pal8, 16, 16, GS_PSM_32, cend, 64);
            tx->tex.address = (u32)end;
            tx->tex.width = (u32)bw;
            tx->tex.psm = GS_PSM_8;
            tx->tex.info.width = (unsigned char)draw_log2(tx->w);
            tx->tex.info.height = (unsigned char)draw_log2(tx->h);
            tx->tex.info.components = tx->alfa ? TEXTURE_COMPONENTS_RGBA : TEXTURE_COMPONENTS_RGB;
            tx->tex.info.function = TEXTURE_FUNCTION_MODULATE;
            tx->clut.address = (u32)cend;
            tx->clut.psm = GS_PSM_32;
            tx->clut.storage_mode = CLUT_STORAGE_MODE1;
            tx->clut.start = 0;
            tx->clut.load_method = CLUT_LOAD;
            draw_texturebuffer(tx->tex0, 0, &tx->tex, &tx->clut);
            tx->pre_alfa[0].dw[0] = GIF_SET_TAG(2, 0, 0, 0, GIF_FLG_PACKED, 1);
            tx->pre_alfa[0].dw[1] = GIF_REG_AD;
            tx->pre_alfa[1] = tx->tex0[1];
            tx->pre_alfa[2].dw[0] = GS_SET_TEST(1, 5, 0x40, 0, 0, 0, 1, 2);
            tx->pre_alfa[2].dw[1] = GS_REG_TEST_1;
            tx->na_vram = 1;
            subiram++;
        } else if (end >= 0) {
            Subir(px, tx->w, tx->h, end, bw);
            if (!s_em_sala) Doutor_Vram("textura", end, graph_vram_size(bw, tx->h, GS_PSM_32, GRAPH_ALIGN_BLOCK));
            tx->tex.address = (u32)end;
            tx->tex.width = (u32)bw;
            tx->tex.psm = GS_PSM_32;
            tx->tex.info.width = (unsigned char)draw_log2(tx->w);
            tx->tex.info.height = (unsigned char)draw_log2(tx->h);
            tx->tex.info.components = tx->alfa ? TEXTURE_COMPONENTS_RGBA : TEXTURE_COMPONENTS_RGB;
            tx->tex.info.function = TEXTURE_FUNCTION_MODULATE;
            tx->clut.psm = GS_PSM_32;
            tx->clut.load_method = CLUT_NO_LOAD;
            draw_texturebuffer(tx->tex0, 0, &tx->tex, &tx->clut);
            /* com alfa: o mesmo TEX0 e o teste de alfa (o pixel com alfa < 64 de 128 não pinta nem grava o Z) */
            tx->pre_alfa[0].dw[0] = GIF_SET_TAG(2, 0, 0, 0, GIF_FLG_PACKED, 1);
            tx->pre_alfa[0].dw[1] = GIF_REG_AD;
            tx->pre_alfa[1] = tx->tex0[1];
            tx->pre_alfa[2].dw[0] = GS_SET_TEST(1, 5, 0x40, 0, 0, 0, 1, 2);
            tx->pre_alfa[2].dw[1] = GS_REG_TEST_1;
            tx->na_vram = 1;
            subiram++;
        } else (*ignoradas)++;
        s_n_tex++;
    }
    free(px_txd);
    free(rgba_txd);
    OrwfSoltar(&a);
    return subiram;
}

static unsigned char *LerArquivo(const char *caminho, int *tam)
{
    *tam = Disco_Tamanho(caminho);
    unsigned char *buf = 0;
    if (*tam > 0) {
        buf = (unsigned char *)memalign(64, (size_t)*tam);
        if (buf && Disco_Ler(caminho, buf, *tam) != *tam) {
            free(buf);
            buf = 0;
        }
        return buf;
    }
    /* sem o disco (pelo ps2link ou no emulador): o mesmo caminho no host: do PC */
    char h[160];
    snprintf(h, sizeof h, "host:%s", caminho);
    int fd = open(h, O_RDONLY);
    if (fd < 0) return 0;
    *tam = (int)lseek(fd, 0, SEEK_END);
    lseek(fd, 0, SEEK_SET);
    buf = *tam > 0 ? (unsigned char *)memalign(64, (size_t)*tam) : 0;
    if (buf && read(fd, buf, (size_t)*tam) != *tam) {
        free(buf);
        buf = 0;
    }
    close(fd);
    return buf;
}

int Rw_CarregarTxd(const char *caminho, int *ignoradas, char *erro, int max)
{
    int tam = 0;
    unsigned char *buf = LerArquivo(caminho, &tam);
    if (!buf) {
        snprintf(erro, (size_t)max, "nao achei %s (nem no disco nem no host:)", caminho);
        return -1;
    }
    int n = Rw_TxdDeBuffer(buf, (size_t)tam, ignoradas, erro, max);
    free(buf);
    return n;
}

const RwTextura *Rw_Textura(int i) { return i >= 0 && i < s_n_tex ? &s_tex[i] : 0; }

/* ------------------------------------------------------------------ a geometria nativa de PS2 (item 23) */

/* O .dff "nativo de PS2" guarda, por malha, a cadeia de DMA que o jogo mandava para a VIF1 (o formato que o librw, MIT,
 * documenta no ps2.cpp: por lote, STMOD; STCYCL; UNPACK de cada atributo e ITOP; MSCALF/MSCNT; os atributos "quebrados"
 * vão por REF para dados depois da cadeia). Aqui a cadeia é lida como a VIF leria: cada UNPACK é reconhecido pelo
 * formato (V3/V4-32 = a posição, o V4 com o bit ADC no w; V2-32 = o S/T; V4-8 sem sinal = a cor; V3/V4-8 com sinal = a
 * normal, de -127 a 127) e cada MSCAL fecha um lote (uma faixa de triângulos ou uma lista, conforme a malha). O
 * resultado vira uma geometria comum, que segue o mesmo caminho do .dff de PC. */

#define NAT_LOTE 256

typedef struct {
    /* a saída (contar = 1: só conta) */
    int contar;
    orwf_v3 *v, *n;
    orwf_uv *uv;
    orwf_rgba *c;
    orwf_tri *t;
    uint32_t nv, nt;
    int tem_n, tem_c, tem_uv;
    int faixa;
    uint16_t mat;
    /* o lote atual */
    float bp[NAT_LOTE][4];
    uint32_t badc[NAT_LOTE];
    float buv[NAT_LOTE][2], bn[NAT_LOTE][3];
    uint8_t bc[NAT_LOTE][4];
    int bnum, b_uv, b_c, b_n;
    /* o comando da VIF que ainda espera dados */
    int falta, unpack;
    uint32_t codigo;
    uint8_t buf[NAT_LOTE * 16];
    int pos;
    int erro;
} Nat;

static uint32_t Rd32(const uint8_t *p) { return (uint32_t)p[0] | ((uint32_t)p[1] << 8) | ((uint32_t)p[2] << 16) | ((uint32_t)p[3] << 24); }

static int MesmoPonto(const float *a, const float *b) { return a[0] == b[0] && a[1] == b[1] && a[2] == b[2]; }

static void NatFimLote(Nat *n)
{
    int k = n->bnum;
    if (k > 0 && !n->contar) {
        for (int i = 0; i < k; i++) {
            uint32_t o = n->nv + (uint32_t)i;
            n->v[o].x = n->bp[i][0];
            n->v[o].y = n->bp[i][1];
            n->v[o].z = n->bp[i][2];
            if (n->b_n) {
                n->n[o].x = n->bn[i][0];
                n->n[o].y = n->bn[i][1];
                n->n[o].z = n->bn[i][2];
            }
            if (n->b_uv) {
                n->uv[o].u = n->buv[i][0];
                n->uv[o].v = n->buv[i][1];
            }
            if (n->b_c) {
                n->c[o].r = n->bc[i][0];
                n->c[o].g = n->bc[i][1];
                n->c[o].b = n->bc[i][2];
                n->c[o].a = n->bc[i][3];
            }
        }
    }
    /* os triângulos: na faixa, cada vértice a partir do 3º fecha um (sem os degenerados, da costura das faixas, e sem os
     * marcados pelo ADC); na lista, de 3 em 3 */
    for (int i = 2; i < k; i++) {
        int a, b, c;
        if (n->faixa) {
            /* na faixa, um triângulo sim, outro não, vem com a volta invertida: troca os 2 primeiros nos ímpares (a volta
             * do original, conferida contra o cubo do librw) */
            a = (i - 2) & 1 ? i - 1 : i - 2;
            b = (i - 2) & 1 ? i - 2 : i - 1;
            c = i;
            if (n->badc[i] & 0x8000u) continue;
        } else {
            if (i % 3 != 2) continue;
            a = i - 2;
            b = i - 1;
            c = i;
        }
        if (MesmoPonto(n->bp[a], n->bp[b]) || MesmoPonto(n->bp[b], n->bp[c]) || MesmoPonto(n->bp[a], n->bp[c])) continue;
        if (!n->contar) {
            orwf_tri *tr = &n->t[n->nt];
            tr->v[0] = (uint16_t)(n->nv + (uint32_t)a);
            tr->v[1] = (uint16_t)(n->nv + (uint32_t)b);
            tr->v[2] = (uint16_t)(n->nv + (uint32_t)c);
            tr->mat = n->mat;
        }
        n->nt++;
    }
    n->nv += (uint32_t)k;
    n->tem_n |= n->b_n;
    n->tem_c |= n->b_c;
    n->tem_uv |= n->b_uv;
    n->bnum = n->b_uv = n->b_c = n->b_n = 0;
}

/* os dados de um UNPACK completos em buf: o atributo pelo formato */
static void NatUnpack(Nat *n)
{
    uint32_t w = n->codigo;
    int cmd = (int)((w >> 24) & 0x7F), num = (int)((w >> 16) & 0xFF), usn = (int)((w >> 14) & 1);
    int vn = (cmd >> 2) & 3, vl = cmd & 3, comps = vn + 1;
    if (num == 0) num = 256;
    if (num > NAT_LOTE) {
        n->erro = 1;
        return;
    }
    const uint8_t *d = n->buf;
    if (vl == 0 && (comps == 3 || comps == 4)) { /* a posição */
        for (int i = 0; i < num; i++) {
            for (int e = 0; e < 3; e++) {
                uint32_t b = Rd32(d + (i * comps + e) * 4);
                memcpy(&n->bp[i][e], &b, 4);
            }
            n->badc[i] = comps == 4 ? Rd32(d + (i * comps + 3) * 4) : 0;
        }
        n->bnum = num;
    } else if (vl == 0 && comps == 2) { /* o S/T */
        for (int i = 0; i < num; i++)
            for (int e = 0; e < 2; e++) {
                uint32_t b = Rd32(d + (i * 2 + e) * 4);
                memcpy(&n->buv[i][e], &b, 4);
            }
        n->b_uv = 1;
    } else if (vl == 2 && comps == 4 && usn) { /* a cor */
        for (int i = 0; i < num; i++)
            for (int e = 0; e < 4; e++) n->bc[i][e] = d[i * 4 + e];
        n->b_c = 1;
    } else if (vl == 2 && (comps == 3 || comps == 4) && !usn) { /* a normal */
        for (int i = 0; i < num; i++)
            for (int e = 0; e < 3; e++) n->bn[i][e] = (float)(int8_t)d[i * comps + e] / 127.0f;
        n->b_n = 1;
    }
    /* outros formatos (os pesos do skin, o 2º S/T) ficam de fora */
}

/* as palavras da VIF (o fluxo continua de uma tag para a outra) */
static void NatVif(Nat *n, const uint8_t *p, uint32_t bytes)
{
    for (uint32_t i = 0; i + 4 <= bytes && !n->erro; i += 4) {
        uint32_t w = Rd32(p + i);
        if (n->falta > 0) {
            if (n->unpack && n->pos + 4 <= (int)sizeof n->buf) {
                memcpy(n->buf + n->pos, p + i, 4);
                n->pos += 4;
            }
            n->falta -= 4;
            if (n->falta <= 0 && n->unpack) NatUnpack(n);
            continue;
        }
        int cmd = (int)((w >> 24) & 0x7F), num = (int)((w >> 16) & 0xFF), imm = (int)(w & 0xFFFF);
        if ((cmd & 0x60) == 0x60) {
            int vn = (cmd >> 2) & 3, vl = cmd & 3, el = num ? num : 256;
            int bytes_el = vl == 3 ? 2 : (vn + 1) * (4 >> vl);
            n->codigo = w;
            n->unpack = 1;
            n->pos = 0;
            n->falta = (el * bytes_el + 3) & ~3;
            if (n->falta > (int)sizeof n->buf) {
                n->erro = 1;
                return;
            }
            if (n->falta == 0) NatUnpack(n);
            continue;
        }
        n->unpack = 0;
        switch (cmd) {
        case 0x20: n->falta = 4; break;                          /* STMASK */
        case 0x30: case 0x31: n->falta = 16; break;              /* STROW, STCOL */
        case 0x4A: n->falta = (num ? num : 256) * 8; break;      /* MPG */
        case 0x50: case 0x51: n->falta = (imm ? imm : 65536) * 16; break; /* DIRECT, DIRECTHL */
        case 0x14: case 0x15: case 0x17: NatFimLote(n); break;   /* MSCAL, MSCALF, MSCNT: o lote acabou */
        default: break;
        }
    }
}

/* a cadeia de DMA de uma malha (os endereços do REF e do NEXT em qwords a partir do começo dos dados) */
static void NatMalha(Nat *n, const uint8_t *d, uint32_t tam)
{
    uint32_t q = 0;
    n->falta = 0;
    for (int voltas = 0; q + 16 <= tam && voltas < 100000 && !n->erro; voltas++) {
        uint32_t lo = Rd32(d + q), hi = Rd32(d + q + 4);
        uint32_t qwc = lo & 0xFFFF, id = (lo >> 28) & 7, end = (hi & 0x7FFFFFFF) * 16;
        NatVif(n, d + q + 8, 8);
        if (id == 1) { /* CNT */
            if (q + 16 + qwc * 16 > tam) break;
            NatVif(n, d + q + 16, qwc * 16);
            q += 16 + qwc * 16;
        } else if (id == 3 || id == 4) { /* REF, REFS */
            if (end + qwc * 16 <= tam) NatVif(n, d + end, qwc * 16);
            q += 16;
        } else if (id == 2) { /* NEXT */
            if (q + 16 + qwc * 16 <= tam) NatVif(n, d + q + 16, qwc * 16);
            if (end <= q) break;
            q = end;
        } else if (id == 6 || id == 7) { /* RET, END: o fim */
            if (q + 16 + qwc * 16 <= tam) NatVif(n, d + q + 16, qwc * 16);
            break;
        } else break;
    }
    if (n->bnum > 0) NatFimLote(n); /* um lote sem o MSCAL no fim */
}

/* os bytes do bloco nativo (o 0x510) de uma geometria, sem o cabeçalho do STRUCT */
static const uint8_t *NatBloco(const orwf_geometry *g, uint32_t *tam)
{
    /* o ext_other da orwf é a lista das extensões (irmãs), na ordem do arquivo */
    for (const orwf_chunk *c = g->ext_other; c; c = c->next) {
        if (c->type != ORWF_ID_NATIVEDATA) continue;
        if (c->is_container) {
            const orwf_chunk *s = orwf_chunk_find(c, ORWF_ID_STRUCT);
            if (s && !s->is_container) {
                *tam = s->size;
                return s->data;
            }
        } else if (c->size >= 12 && Rd32(c->data) == ORWF_ID_STRUCT) {
            *tam = c->size - 12;
            return c->data + 12;
        }
    }
    return 0;
}

/* troca a geometria nativa de PS2 pela comum (na memória da arena). 0 = não deu (erro diz por quê) */
static int NatParaComum(orwf_arena *a, orwf_geometry *g, char *erro, int max)
{
    uint32_t tam = 0;
    const uint8_t *d = NatBloco(g, &tam);
    if (!d || tam < 4) {
        snprintf(erro, (size_t)max, "geometria nativa sem o bloco de dados (0x510)");
        return 0;
    }
    if (Rd32(d) != 4) { /* o rwID do PS2 no bloco nativo */
        snprintf(erro, (size_t)max, "geometria nativa de outra plataforma (%u), nao do PS2", (unsigned)Rd32(d));
        return 0;
    }
    if (!g->has_binmesh || g->num_meshes == 0) {
        snprintf(erro, (size_t)max, "geometria nativa sem a lista de malhas (binmesh)");
        return 0;
    }
    static Nat n;
    for (int passada = 0; passada < 2; passada++) {
        uint32_t nv = n.nv, nt = n.nt;
        orwf_v3 *v = n.v, *nn = n.n;
        orwf_uv *uv = n.uv;
        orwf_rgba *c = n.c;
        orwf_tri *t = n.t;
        memset(&n, 0, sizeof n);
        n.contar = passada == 0;
        if (passada == 1) {
            if (nv == 0 || nv > 65535 || nt == 0) {
                snprintf(erro, (size_t)max, "geometria nativa com %u vertices e %u triangulos", (unsigned)nv, (unsigned)nt);
                return 0;
            }
            n.v = v = (orwf_v3 *)orwf_alloc(a, nv * sizeof *v);
            n.n = nn = (orwf_v3 *)orwf_alloc(a, nv * sizeof *nn);
            n.uv = uv = (orwf_uv *)orwf_alloc(a, nv * sizeof *uv);
            n.c = c = (orwf_rgba *)orwf_alloc(a, nv * sizeof *c);
            n.t = t = (orwf_tri *)orwf_alloc(a, nt * sizeof *t);
            if (!v || !nn || !uv || !c || !t) {
                snprintf(erro, (size_t)max, "sem memoria para a geometria nativa");
                return 0;
            }
        }
        uint32_t o = 4;
        for (uint32_t m = 0; m < g->num_meshes && !n.erro; m++) {
            if (o + 8 > tam) {
                n.erro = 1;
                break;
            }
            uint32_t sz = Rd32(d + o);
            o += 8;
            if (o + sz > tam) {
                n.erro = 1;
                break;
            }
            n.faixa = (g->mesh_flags & 1) != 0;
            n.mat = (uint16_t)g->meshes[m].material;
            NatMalha(&n, d + o, sz);
            o += sz;
        }
        if (n.erro) {
            snprintf(erro, (size_t)max, "a cadeia de DMA da geometria nativa esta fora do formato");
            return 0;
        }
    }
    orwf_morph_target *mt = (orwf_morph_target *)orwf_alloc(a, sizeof *mt);
    if (!mt) return 0;
    mt->verts = n.v;
    mt->normals = n.tem_n ? n.n : 0;
    g->morph = mt;
    g->num_morph = 1;
    g->uv[0] = n.tem_uv ? n.uv : 0;
    g->prelit = n.tem_c ? n.c : 0;
    g->tris = n.t;
    g->num_tris = n.nt;
    g->num_verts = n.nv;
    g->flags &= ~(uint32_t)ORWF_GEO_NATIVE;
    return 1;
}

void Rw_SalaModo(int ligado)
{
    if (ligado && !s_em_sala) s_tex_globais = s_n_tex; /* as texturas de antes ficam (as do jogo inteiro) */
    if (!ligado && s_em_sala) {
        /* desligado: os modelos da sala somem e a arena volta para o sistema (os 4 MB só existem enquanto houver salas) */
        Rw_SalaComecar();
        free(s_arena);
        s_arena = 0;
    }
    s_em_sala = ligado ? 1 : 0;
}

void Rw_SalaComecar(void)
{
    Quadro_Esperar(); /* DT-303: o que a cadeia em voo lê por referência muda aqui */
    for (int i = 0; i < RW_MAX_MODELOS; i++)
        if (s_mod[i].usado && s_mod[i].da_sala) memset(&s_mod[i], 0, sizeof s_mod[i]);
    s_arena_uso = 0;
    s_vram_uso = 0;
    if (s_n_tex > s_tex_globais) s_n_tex = s_tex_globais;
}

void Rw_SalaUso(int *ram, int *vram, int *modelos)
{
    int n = 0;
    for (int i = 0; i < RW_MAX_MODELOS; i++) n += s_mod[i].usado && s_mod[i].da_sala;
    *ram = (int)s_arena_uso;
    *vram = s_vram_uso * 4;
    *modelos = n;
}

int Rw_DeBuffer(const unsigned char *buf, size_t tam, float x, float y, float z, char *erro, int max)
{
    Quadro_Esperar(); /* DT-303: o que a cadeia em voo lê por referência muda aqui */
    int id = 0;
    while (id < RW_MAX_MODELOS && s_mod[id].usado) id++;
    if (id >= RW_MAX_MODELOS) {
        snprintf(erro, (size_t)max, "ja tem %d modelos RenderWare", RW_MAX_MODELOS);
        return -1;
    }
    orwf_arena a = { 0, 0, 0 };
    OrwfPedir(&a, tam);
    orwf_chunk *raiz = 0;
    orwf_err e = orwf_parse(&a, buf, tam, &raiz);
    int ok = 0;
    RwModelo *m = &s_mod[id];
    memset(m, 0, sizeof *m);
    if (e != ORWF_OK) snprintf(erro, (size_t)max, "orwf: %s", orwf_strerror(e));
    else {
        const orwf_chunk *c = raiz;
        while (c && c->type != ORWF_ID_CLUMP && c->type != ORWF_ID_WORLD) c = c->next;
        if (!c) snprintf(erro, (size_t)max, "nem clump (.dff) nem mundo (.bsp) no arquivo");
        else if (c->type == ORWF_ID_CLUMP) {
            orwf_clump *cl = 0;
            e = orwf_clump_read(&a, c, &cl);
            if (e != ORWF_OK) snprintf(erro, (size_t)max, "orwf (clump): %s", orwf_strerror(e));
            else {
                /* a geometria nativa de PS2 vira a comum antes */
                ok = 1;
                for (uint32_t gi = 0; gi < cl->num_geometries && ok; gi++)
                    if (cl->geometries[gi].flags & ORWF_GEO_NATIVE) {
                        ok = NatParaComum(&a, &cl->geometries[gi], erro, max);
                        if (ok) m->nativas++;
                    }
                if (ok) ok = DeClump(m, cl, erro, max);
            }
        } else {
            orwf_world *wd = 0;
            e = orwf_world_read(&a, c, &wd);
            if (e != ORWF_OK) snprintf(erro, (size_t)max, "orwf (mundo): %s", orwf_strerror(e));
            else ok = DeMundo(m, wd, erro, max);
        }
    }
    OrwfSoltar(&a);
    if (!ok) {
        Liberar(m);
        return -1;
    }
    /* sem normais no arquivo: as da engine (suaves, quinas vivas) */
    int tem_normal = 0;
    for (int k = 0; k < m->n && !tem_normal; k++) tem_normal = m->nrm[k][0] != 0.0f || m->nrm[k][1] != 0.0f || m->nrm[k][2] != 0.0f;
    if (!tem_normal) Luz_Normais(m->nrm, (const float *)m->pos, 4, m->n, 1);
    m->x = x;
    m->y = y;
    m->z = z;
    m->usado = 1;
    m->da_sala = s_em_sala;
    return id;
}

int Rw_Carregar(const char *caminho, float x, float y, float z, char *erro, int max)
{
    int tam = 0;
    unsigned char *buf = LerArquivo(caminho, &tam);
    if (!buf) {
        snprintf(erro, (size_t)max, "nao achei %s (nem no disco nem no host:)", caminho);
        return -1;
    }
    int id = Rw_DeBuffer(buf, (size_t)tam, x, y, z, erro, max);
    free(buf);
    return id;
}

RwModelo *Rw_Modelo(int id) { return id >= 0 && id < RW_MAX_MODELOS && s_mod[id].usado ? &s_mod[id] : 0; }

int Rw_Instancias(int id, const float *xyzw, int n)
{
    RwModelo *m = Rw_Modelo(id);
    if (!m || n < 0 || n > RW_MAX_INST) return 0;
    for (int k = 0; k < n; k++)
        for (int e = 0; e < 4; e++) m->inst[k][e] = xyzw[4 * k + e];
    m->n_inst = n;
    return 1;
}

int Rw_Sombra(int id, int ligar)
{
    RwModelo *m = Rw_Modelo(id);
    if (!m) return 0;
    m->sombra = ligar != 0;
    return 1;
}

void Rw_Girar(int id, float yaw)
{
    RwModelo *m = Rw_Modelo(id);
    if (m) m->yaw = yaw;
}

void Rw_Mover(int id, float x, float y, float z)
{
    RwModelo *m = Rw_Modelo(id);
    if (!m) return;
    m->x = x;
    m->y = y;
    m->z = z;
}

int Rw_UvAnim(int id, float vel_u, float vel_v)
{
    RwModelo *m = Rw_Modelo(id);
    if (!m) return 0;
    m->uv_vel_u = vel_u;
    m->uv_vel_v = vel_v;
    return 1;
}

int Rw_MatFx(int id, float brilho, float r, float g, float b)
{
    RwModelo *m = Rw_Modelo(id);
    if (!m) return 0;
    m->matfx_brilho = brilho > 0.0f ? brilho : 0.0f;
    m->matfx_cor[0] = r;
    m->matfx_cor[1] = g;
    m->matfx_cor[2] = b;
    return 1;
}

void Rw_AtualizarEfeitos(float dt)
{
    if (dt <= 0.0f) return;
    for (int i = 0; i < RW_MAX_MODELOS; i++) {
        RwModelo *m = &s_mod[i];
        if (!m->usado || !m->st) continue;
        if (m->uv_vel_u != 0.0f || m->uv_vel_v != 0.0f) {
            float du = m->uv_vel_u * dt, dv = m->uv_vel_v * dt;
            for (int k = 0; k < m->n; k++) {
                m->st[k][0] += du;
                m->st[k][1] += dv;
                if (m->st[k][0] > 4.0f) m->st[k][0] -= 4.0f;
                else if (m->st[k][0] < -4.0f) m->st[k][0] += 4.0f;
                if (m->st[k][1] > 4.0f) m->st[k][1] -= 4.0f;
                else if (m->st[k][1] < -4.0f) m->st[k][1] += 4.0f;
            }
        }
        if (m->matfx_brilho > 0.0f && m->cor_i && m->cor) {
            m->matfx_fase += dt * 3.0f;
            float env = 0.5f + 0.5f * sinf(m->matfx_fase);
            float boost = m->matfx_brilho * env * 0.35f;
            for (int k = 0; k < m->n; k++) {
                for (int e = 0; e < 3; e++) {
                    float v = m->cor[k][e] + boost * m->matfx_cor[e];
                    if (v > 2.0f) v = 2.0f;
                    m->cor_i[k][e] = (u32)(v * 128.0f);
                }
            }
        }
    }
}

void Rw_Apagar(int id)
{
    Quadro_Esperar(); /* DT-303: o que a cadeia em voo lê por referência muda aqui */
    RwModelo *m = Rw_Modelo(id);
    if (m) Liberar(m);
}

/* ------------------------------------------------------------------ o autoteste */

/* serializa a árvore de um chunk para um buffer novo */
static unsigned char *Serializar(const orwf_chunk *c, size_t *tam)
{
    *tam = orwf_serialized_size(c, 0);
    unsigned char *b = (unsigned char *)memalign(64, *tam);
    if (b) orwf_serialize(c, b, 0);
    return b;
}

int Rw_Teste(char *msg, int max, int *id_teste)
{
    *id_teste = -1;
    orwf_arena a = { 0, 0, 0 };
    OrwfPedir(&a, 0); /* o teste monta os objetos para gravar: o bloco de base */
    /* o clump: um cubo de lado 1 na moldura 1, filha da 0, deslocada 2 m para cima; cor pré-iluminada (200, 40, 40) e o
     * material (255, 255, 128): (200, 40, 20) no fim, na escala da engine 100, 20, 10 */
    static orwf_v3 v[8];
    static orwf_rgba pre[8];
    static const uint16_t fc[12][3] = { { 0, 1, 3 }, { 0, 3, 2 }, { 4, 6, 7 }, { 4, 7, 5 }, { 0, 4, 5 }, { 0, 5, 1 },
                                        { 2, 3, 7 }, { 2, 7, 6 }, { 0, 2, 6 }, { 0, 6, 4 }, { 1, 5, 7 }, { 1, 7, 3 } };
    static orwf_tri tris[12];
    for (int i = 0; i < 8; i++) {
        v[i].x = (i & 1) ? 0.5f : -0.5f;
        v[i].y = (i & 2) ? 0.5f : -0.5f;
        v[i].z = (i & 4) ? 0.5f : -0.5f;
        pre[i].r = 200;
        pre[i].g = 40;
        pre[i].b = 40;
        pre[i].a = 255;
    }
    for (int t = 0; t < 12; t++) {
        for (int k = 0; k < 3; k++) tris[t].v[k] = fc[t][k];
        tris[t].mat = 0;
    }
    orwf_clump cl;
    orwf_frame fr[2];
    orwf_geometry g;
    orwf_atomic at;
    orwf_material mat;
    orwf_morph_target mt;
    int32_t ref = -1;
    memset(&cl, 0, sizeof cl);
    memset(fr, 0, sizeof fr);
    memset(&g, 0, sizeof g);
    memset(&at, 0, sizeof at);
    memset(&mat, 0, sizeof mat);
    memset(&mt, 0, sizeof mt);
    for (int i = 0; i < 2; i++) {
        fr[i].right[0] = fr[i].up[1] = fr[i].at[2] = 1.0f;
        fr[i].parent = i - 1;
    }
    fr[1].pos[1] = 2.0f;
    mat.color.r = 255;
    mat.color.g = 255;
    mat.color.b = 128;
    mat.color.a = 255;
    mat.ambient = mat.specular = mat.diffuse = 1.0f;
    mt.sphere[3] = 1.0f;
    mt.verts = v;
    g.flags = ORWF_GEO_POSITIONS | ORWF_GEO_PRELIT | ORWF_GEO_LIGHT | ORWF_GEO_MODULATE;
    g.num_verts = 8;
    g.num_tris = 12;
    g.num_morph = 1;
    g.prelit = pre;
    g.tris = tris;
    g.morph = &mt;
    g.num_materials = 1;
    g.mat_refs = &ref;
    g.materials = &mat;
    at.frame = 1;
    at.geometry = 0;
    at.flags = 5;
    cl.version = 0x36003;
    cl.build = 0xFFFF;
    cl.num_frames = 2;
    cl.frames = fr;
    cl.num_geometries = 1;
    cl.geometries = &g;
    cl.num_atomics = 1;
    cl.atomics = &at;
    orwf_chunk *cc = 0;
    size_t tam_dff = 0, tam_bsp = 0;
    unsigned char *dff = 0, *bsp = 0;
    if (orwf_clump_write(&a, &cl, &cc) == ORWF_OK) dff = Serializar(cc, &tam_dff);
    /* o mundo: 1 setor atômico com 2 triângulos (um quadrado no chão de 4 m), com normais e prelit verde */
    static orwf_v3 wv[4] = { { -2, 0, -2 }, { 2, 0, -2 }, { 2, 0, 2 }, { -2, 0, 2 } };
    static int8_t wn[16] = { 0, 127, 0, 0, 0, 127, 0, 0, 0, 127, 0, 0, 0, 127, 0, 0 };
    static orwf_rgba wp[4] = { { 40, 200, 40, 255 }, { 40, 200, 40, 255 }, { 40, 200, 40, 255 }, { 40, 200, 40, 255 } };
    static orwf_wtri wt[2] = { { { 0, 1, 2 }, 0 }, { { 0, 2, 3 }, 0 } };
    orwf_world wd;
    orwf_sector sec;
    orwf_material wm;
    int32_t wref = -1;
    memset(&wd, 0, sizeof wd);
    memset(&sec, 0, sizeof sec);
    memset(&wm, 0, sizeof wm);
    wm.color.r = wm.color.g = wm.color.b = wm.color.a = 255;
    wm.ambient = wm.specular = wm.diffuse = 1.0f;
    sec.is_atomic = 1;
    sec.num_tris = 2;
    sec.num_verts = 4;
    sec.inf[0] = sec.inf[2] = -2.0f;
    sec.sup[0] = sec.sup[2] = 2.0f;
    sec.verts = wv;
    sec.normals = wn;
    sec.prelit = wp;
    sec.tris = wt;
    wd.version = 0x36003;
    wd.build = 0xFFFF;
    wd.root_is_atomic = 1;
    wd.num_tris = 2;
    wd.num_verts = 4;
    wd.num_atomic_sectors = 1;
    wd.format = ORWF_GEO_POSITIONS | ORWF_GEO_NORMALS | ORWF_GEO_PRELIT | ORWF_GEO_LIGHT;
    wd.has_bbox = 1;
    wd.bbox_sup[0] = wd.bbox_sup[2] = 2.0f;
    wd.bbox_inf[0] = wd.bbox_inf[2] = -2.0f;
    wd.num_materials = 1;
    wd.mat_refs = &wref;
    wd.materials = &wm;
    wd.root = &sec;
    orwf_chunk *wc = 0;
    if (orwf_world_write(&a, &wd, &wc) == ORWF_OK) bsp = Serializar(wc, &tam_bsp);
    OrwfSoltar(&a);
    if (!dff || !bsp) {
        free(dff);
        free(bsp);
        snprintf(msg, (size_t)max, "a orwf nao gravou o clump ou o mundo de teste");
        return 0;
    }
    char e1[120] = "", e2[120] = "", e3[120] = "";
    int id = Rw_DeBuffer(dff, tam_dff, 0, 0, 0, e1, sizeof e1);
    int idm = Rw_DeBuffer(bsp, tam_bsp, 0, 0, 0, e2, sizeof e2);
    /* e um arquivo cortado ao meio: erro, sem travar */
    int idr = Rw_DeBuffer(dff, tam_dff / 2, 0, 0, 0, e3, sizeof e3);
    free(dff);
    free(bsp);
    RwModelo *m = Rw_Modelo(id), *w = Rw_Modelo(idm);
    int ok = m && w && idr < 0;
    float pior_n = 0.0f;
    if (m) {
        ok = ok && m->n == 36 && m->tris == 12 && fabsf(m->min[1] - 1.5f) < 1e-5f && fabsf(m->max[1] - 2.5f) < 1e-5f && fabsf(m->min[0] + 0.5f) < 1e-5f;
        ok = ok && m->cor_i[0][0] == 100 && m->cor_i[0][1] == 20 && m->cor_i[0][2] == 10 && m->cor_i[0][3] == 128;
        for (int k = 0; k < m->n; k++) {
            float l = sqrtf(m->nrm[k][0] * m->nrm[k][0] + m->nrm[k][1] * m->nrm[k][1] + m->nrm[k][2] * m->nrm[k][2]);
            if (fabsf(l - 1.0f) > pior_n) pior_n = fabsf(l - 1.0f);
        }
        ok = ok && pior_n < 1e-3f;
    }
    if (w) ok = ok && w->n == 6 && w->setores == 1 && w->cor_i[0][1] == 100 && w->nrm[0][1] > 0.99f;
    snprintf(msg, (size_t)max, "orwf no EE: clump de %u bytes -> %d triangulos (y de %.2f a %.2f com a moldura), cor %u,%u,%u, normais a %.4f de 1; mundo de %u bytes -> %d triangulos em %d setor; o cortado: %s%s%s",
             (unsigned)tam_dff, m ? m->tris : -1, (double)(m ? m->min[1] : 0.0f), (double)(m ? m->max[1] : 0.0f), m ? (unsigned)m->cor_i[0][0] : 0u,
             m ? (unsigned)m->cor_i[0][1] : 0u, m ? (unsigned)m->cor_i[0][2] : 0u, (double)pior_n, (unsigned)tam_bsp, w ? w->tris : -1, w ? w->setores : -1,
             idr < 0 ? e3 : "ACEITO (errado)", m ? "" : "; clump: ", m ? "" : e1);
    if (!w && e2[0]) {
        size_t l = strlen(msg);
        snprintf(msg + l, (size_t)max - l, "; mundo: %s", e2);
    }
    if (w) Rw_Apagar(idm);
    if (idr >= 0) Rw_Apagar(idr);
    *id_teste = m ? id : -1;
    return ok;
}

int Rw_TesteTxd(char *msg, int max, int *id)
{
    *id = -1;
    orwf_arena a = { 0, 0, 0 };
    OrwfPedir(&a, 0); /* o teste monta os objetos para gravar: o bloco de base */
    /* o xadrez 16x16 de blocos 8x8: (200, 60, 30) e (30, 90, 220) */
    static uint8_t rgba[16 * 16 * 4];
    for (int y = 0; y < 16; y++)
        for (int x = 0; x < 16; x++) {
            uint8_t *p = rgba + (y * 16 + x) * 4;
            int k = ((x >> 3) ^ (y >> 3)) & 1;
            p[0] = k ? 30 : 200;
            p[1] = k ? 90 : 60;
            p[2] = k ? 220 : 30;
            p[3] = 255;
        }
    orwf_txd txd;
    orwf_native_texture nt;
    memset(&txd, 0, sizeof txd);
    orwf_chunk *tc = 0, *cc = 0;
    size_t tam_txd = 0, tam_dff = 0;
    unsigned char *btxd = 0, *bdff = 0;
    if (orwf_texture_from_rgba(&a, &nt, "XadrezTeste", rgba, 16, 16, 0) == ORWF_OK) {
        txd.version = 0x36003;
        txd.build = 0xFFFF;
        txd.num_textures = 1;
        txd.textures = &nt;
        if (orwf_txd_write(&a, &txd, &tc) == ORWF_OK) btxd = Serializar(tc, &tam_txd);
    }
    /* o quadrado de 2 m no plano XY, o S/T de 0 a 1, o material com a textura "xadrezteste" (outra caixa: a busca não
     * diferencia maiúsculas) e a cor pré-iluminada branca */
    static orwf_v3 v[4] = { { -1, -1, 0 }, { 1, -1, 0 }, { 1, 1, 0 }, { -1, 1, 0 } };
    static orwf_uv uv[4] = { { 0, 0 }, { 1, 0 }, { 1, 1 }, { 0, 1 } };
    static orwf_rgba pre[4] = { { 255, 255, 255, 255 }, { 255, 255, 255, 255 }, { 255, 255, 255, 255 }, { 255, 255, 255, 255 } };
    static orwf_tri tris[2] = { { { 0, 1, 2 }, 0 }, { { 0, 2, 3 }, 0 } };
    orwf_clump cl;
    orwf_frame fr;
    orwf_geometry g;
    orwf_atomic at;
    orwf_material mat;
    orwf_texture tx;
    orwf_morph_target mt;
    int32_t ref = -1;
    memset(&cl, 0, sizeof cl);
    memset(&fr, 0, sizeof fr);
    memset(&g, 0, sizeof g);
    memset(&at, 0, sizeof at);
    memset(&mat, 0, sizeof mat);
    memset(&tx, 0, sizeof tx);
    memset(&mt, 0, sizeof mt);
    fr.right[0] = fr.up[1] = fr.at[2] = 1.0f;
    fr.parent = -1;
    tx.filter = 1;
    tx.addr_u = tx.addr_v = 1;
    tx.name = (char *)"xadrezteste";
    tx.mask = (char *)"";
    mat.color.r = mat.color.g = mat.color.b = mat.color.a = 255;
    mat.ambient = mat.specular = mat.diffuse = 1.0f;
    mat.texture = &tx;
    mt.sphere[3] = 1.5f;
    mt.verts = v;
    g.flags = ORWF_GEO_POSITIONS | ORWF_GEO_TEXTURED | ORWF_GEO_PRELIT | ORWF_GEO_LIGHT | ORWF_GEO_MODULATE;
    g.num_tex_sets = 1;
    g.num_verts = 4;
    g.num_tris = 2;
    g.num_morph = 1;
    g.prelit = pre;
    g.uv[0] = uv;
    g.tris = tris;
    g.morph = &mt;
    g.num_materials = 1;
    g.mat_refs = &ref;
    g.materials = &mat;
    at.frame = 0;
    at.geometry = 0;
    at.flags = 5;
    cl.version = 0x36003;
    cl.build = 0xFFFF;
    cl.num_frames = 1;
    cl.frames = &fr;
    cl.num_geometries = 1;
    cl.geometries = &g;
    cl.num_atomics = 1;
    cl.atomics = &at;
    if (orwf_clump_write(&a, &cl, &cc) == ORWF_OK) bdff = Serializar(cc, &tam_dff);
    OrwfSoltar(&a);
    if (!btxd || !bdff) {
        free(btxd);
        free(bdff);
        snprintf(msg, (size_t)max, "a orwf nao gravou o .txd ou o clump de teste");
        return 0;
    }
    char e1[120] = "", e2[120] = "";
    int ign = 0, sub = Rw_TxdDeBuffer(btxd, tam_txd, &ign, e1, sizeof e1);
    int m_id = Rw_DeBuffer(bdff, tam_dff, 0, 0, 0, e2, sizeof e2);
    free(btxd);
    free(bdff);
    RwModelo *m = Rw_Modelo(m_id);
    const RwTextura *t0 = m && m->partes > 0 ? Rw_Textura(m->parte[0].tex) : 0;
    int ok = sub == 1 && ign == 0 && m && m->partes == 1 && m->parte[0].n == 6 && t0 && t0->w == 16 && t0->h == 16 && m->st[1][0] == 1.0f;
    snprintf(msg, (size_t)max, ".txd de %u bytes: %d textura(s) na VRAM (%dx%d), %d ignorada(s)%s%s; o quadrado: %d parte(s), a 1a com %d vertices e a textura '%s'",
             (unsigned)tam_txd, sub, t0 ? t0->w : 0, t0 ? t0->h : 0, ign, e1[0] ? "; " : "", e1, m ? m->partes : -1, m && m->partes ? m->parte[0].n : 0,
             t0 ? t0->nome : (e2[0] ? e2 : "nenhuma"));
    *id = m ? m_id : -1;
    return ok;
}

int Rw_TesteAlfa(char *msg, int max, int *id)
{
    *id = -1;
    orwf_arena a = { 0, 0, 0 };
    OrwfPedir(&a, 0); /* o teste monta os objetos para gravar: o bloco de base */
    /* o xadrez 16x16 de blocos 8x8: (200, 60, 30) e (30, 90, 220) */
    static uint8_t rgba[16 * 16 * 4];
    for (int y = 0; y < 16; y++)
        for (int x = 0; x < 16; x++) {
            uint8_t *p = rgba + (y * 16 + x) * 4;
            int opaco = x >= 8; /* a metade esquerda transparente (vermelha), a direita opaca (verde) */
            p[0] = opaco ? 30 : 220;
            p[1] = opaco ? 200 : 30;
            p[2] = 30;
            p[3] = opaco ? 255 : 0;
        }
    orwf_txd txd;
    orwf_native_texture nt;
    memset(&txd, 0, sizeof txd);
    orwf_chunk *tc = 0, *cc = 0;
    size_t tam_txd = 0, tam_dff = 0;
    unsigned char *btxd = 0, *bdff = 0;
    if (orwf_texture_from_rgba(&a, &nt, "AlfaTeste", rgba, 16, 16, 0) == ORWF_OK) {
        txd.version = 0x36003;
        txd.build = 0xFFFF;
        txd.num_textures = 1;
        txd.textures = &nt;
        if (orwf_txd_write(&a, &txd, &tc) == ORWF_OK) btxd = Serializar(tc, &tam_txd);
    }
    /* o quadrado de 2 m no plano XY, o S/T de 0 a 1, o material com a textura "alfateste" (outra caixa: a busca não
     * diferencia maiúsculas) e a cor pré-iluminada branca */
    static orwf_v3 v[4] = { { -1, -1, 0 }, { 1, -1, 0 }, { 1, 1, 0 }, { -1, 1, 0 } };
    static orwf_uv uv[4] = { { 0, 0 }, { 1, 0 }, { 1, 1 }, { 0, 1 } };
    static orwf_rgba pre[4] = { { 255, 255, 255, 255 }, { 255, 255, 255, 255 }, { 255, 255, 255, 255 }, { 255, 255, 255, 255 } };
    static orwf_tri tris[2] = { { { 0, 1, 2 }, 0 }, { { 0, 2, 3 }, 0 } };
    orwf_clump cl;
    orwf_frame fr;
    orwf_geometry g;
    orwf_atomic at;
    orwf_material mat;
    orwf_texture tx;
    orwf_morph_target mt;
    int32_t ref = -1;
    memset(&cl, 0, sizeof cl);
    memset(&fr, 0, sizeof fr);
    memset(&g, 0, sizeof g);
    memset(&at, 0, sizeof at);
    memset(&mat, 0, sizeof mat);
    memset(&tx, 0, sizeof tx);
    memset(&mt, 0, sizeof mt);
    fr.right[0] = fr.up[1] = fr.at[2] = 1.0f;
    fr.parent = -1;
    tx.filter = 1;
    tx.addr_u = tx.addr_v = 1;
    tx.name = (char *)"alfateste";
    tx.mask = (char *)"";
    mat.color.r = mat.color.g = mat.color.b = mat.color.a = 255;
    mat.ambient = mat.specular = mat.diffuse = 1.0f;
    mat.texture = &tx;
    mt.sphere[3] = 1.5f;
    mt.verts = v;
    g.flags = ORWF_GEO_POSITIONS | ORWF_GEO_TEXTURED | ORWF_GEO_PRELIT | ORWF_GEO_LIGHT | ORWF_GEO_MODULATE;
    g.num_tex_sets = 1;
    g.num_verts = 4;
    g.num_tris = 2;
    g.num_morph = 1;
    g.prelit = pre;
    g.uv[0] = uv;
    g.tris = tris;
    g.morph = &mt;
    g.num_materials = 1;
    g.mat_refs = &ref;
    g.materials = &mat;
    at.frame = 0;
    at.geometry = 0;
    at.flags = 5;
    cl.version = 0x36003;
    cl.build = 0xFFFF;
    cl.num_frames = 1;
    cl.frames = &fr;
    cl.num_geometries = 1;
    cl.geometries = &g;
    cl.num_atomics = 1;
    cl.atomics = &at;
    if (orwf_clump_write(&a, &cl, &cc) == ORWF_OK) bdff = Serializar(cc, &tam_dff);
    OrwfSoltar(&a);
    if (!btxd || !bdff) {
        free(btxd);
        free(bdff);
        snprintf(msg, (size_t)max, "a orwf nao gravou o .txd ou o clump de teste");
        return 0;
    }
    char e1[120] = "", e2[120] = "";
    int ign = 0, sub = Rw_TxdDeBuffer(btxd, tam_txd, &ign, e1, sizeof e1);
    int m_id = Rw_DeBuffer(bdff, tam_dff, 0, 0, 0, e2, sizeof e2);
    free(btxd);
    free(bdff);
    RwModelo *m = Rw_Modelo(m_id);
    const RwTextura *t0 = m && m->partes > 0 ? Rw_Textura(m->parte[0].tex) : 0;
    int ok = sub == 1 && m && t0 && t0->alfa;
    snprintf(msg, (size_t)max, "o .txd com alfa: %d textura(s), marcada com alfa: %d", sub, t0 ? t0->alfa : -1);
    *id = m ? m_id : -1;
    return ok;
}

extern const unsigned char g_RwCuboListaComum[], g_RwCuboListaPs2[], g_RwCuboFaixaComum[], g_RwCuboFaixaPs2[];
extern const size_t g_RwCuboListaComumTam, g_RwCuboListaPs2Tam, g_RwCuboFaixaComumTam, g_RwCuboFaixaPs2Tam;

/* os triângulos de a e de b iguais (em qualquer ordem dos triângulos e dos vértices): a posição exata, a cor, o S/T e a
 * normal (até 1/127, a precisão do nativo). Devolve quantos de a não acharam par em b. */
static int Diferentes(const RwModelo *a, const RwModelo *b)
{
    int faltam = 0;
    for (int i = 0; i + 2 < a->n; i += 3) {
        int achou = 0;
        for (int j = 0; j + 2 < b->n && !achou; j += 3)
            for (int r = 0; r < 3 && !achou; r++) {
                int ok = 1;
                for (int k = 0; k < 3 && ok; k++) {
                    int va = i + k, vb = j + (k + r) % 3;
                    for (int e = 0; e < 3 && ok; e++) {
                        if (a->pos[va][e] != b->pos[vb][e]) ok = 0;
                        if (fabsf(a->nrm[va][e] - b->nrm[vb][e]) > 0.02f) ok = 0;
                    }
                    for (int e = 0; e < 4 && ok; e++)
                        if (a->cor_i[va][e] != b->cor_i[vb][e]) ok = 0;
                    if (ok && (a->st[va][0] != b->st[vb][0] || a->st[va][1] != b->st[vb][1])) ok = 0;
                }
                achou = ok;
            }
        if (!achou) faltam++;
    }
    return faltam;
}

typedef struct { const char *nome; const unsigned char *dados; size_t tam; int largura, altura; uint32_t soma; } RwTxdPs2Teste;
extern const int g_RwTxdPs2TestesN;
extern const RwTxdPs2Teste g_RwTxdPs2Testes[];

int Rw_TesteTxdPs2(char *msg, int max, int vram)
{
    int certas = 0;
    char ruim[160] = "";
    for (int k = 0; k < g_RwTxdPs2TestesN; k++) {
        const RwTxdPs2Teste *t = &g_RwTxdPs2Testes[k];
        orwf_arena a = { 0, 0, 0 };
        OrwfPedir(&a, t->tam);
        orwf_chunk *raiz = 0;
        orwf_txd *txd = 0;
        const orwf_chunk *c = 0;
        if (orwf_parse(&a, t->dados, t->tam, &raiz) == ORWF_OK)
            for (c = raiz; c && c->type != ORWF_ID_TEXDICT; c = c->next) {
            }
        uint8_t *rgba = (uint8_t *)malloc((size_t)t->largura * (size_t)t->altura * 4);
        char e[120] = "";
        if (c && rgba && orwf_txd_read(&a, c, &txd) == ORWF_OK && txd->num_textures == 1 && txd->textures[0].platform == ORWF_PLATFORM_PS2) {
            const orwf_chunk *tn = c->child;
            while (tn && tn->type != ORWF_ID_TEXNATIVE) tn = tn->next;
            if (Ps2ParaRgba(&txd->textures[0], tn, rgba, e, sizeof e) == 0) {
                uint32_t s = RwTxdPs2_Soma(rgba, (size_t)t->largura * (size_t)t->altura * 4);
                if (s == t->soma) certas++;
                else if (!ruim[0]) snprintf(ruim, sizeof ruim, "%s: soma %08X, o librw %08X", t->nome, (unsigned)s, (unsigned)t->soma);
            } else if (!ruim[0]) snprintf(ruim, sizeof ruim, "%s: %s", t->nome, e);
        } else if (!ruim[0]) snprintf(ruim, sizeof ruim, "%s: a orwf nao leu o .txd", t->nome);
        free(rgba);
        OrwfSoltar(&a);
    }
    int subiu = -1, ign = -1;
    if (vram && certas == g_RwTxdPs2TestesN) {
        char e[120];
        const RwTxdPs2Teste *t = &g_RwTxdPs2Testes[3]; /* o de 8 bits 64x64 */
        subiu = Rw_TxdDeBuffer(t->dados, t->tam, &ign, e, sizeof e);
    }
    int ok = certas == g_RwTxdPs2TestesN && (!vram || (subiu == 1 && ign == 0));
    if (ok)
        snprintf(msg, (size_t)max, "%d texturas nativas de PS2 do librw (4, 8, 16 e 32 bits; 4 bits com e sem o arranjo) iguais ao librw%s", certas,
                 vram ? "; a de 8 bits na VRAM sem ser ignorada" : "");
    else
        snprintf(msg, (size_t)max, "%d de %d iguais ao librw (%s); na VRAM %d, ignoradas %d", certas, g_RwTxdPs2TestesN, ruim, subiu, ign);
    return ok;
}

int Rw_TesteNativo(char *msg, int max)
{
    char e[4][120] = { "", "", "", "" };
    int id[4] = { Rw_DeBuffer(g_RwCuboListaComum, g_RwCuboListaComumTam, 0, 0, 0, e[0], 120),
                  Rw_DeBuffer(g_RwCuboListaPs2, g_RwCuboListaPs2Tam, 0, 0, 0, e[1], 120),
                  Rw_DeBuffer(g_RwCuboFaixaComum, g_RwCuboFaixaComumTam, 0, 0, 0, e[2], 120),
                  Rw_DeBuffer(g_RwCuboFaixaPs2, g_RwCuboFaixaPs2Tam, 0, 0, 0, e[3], 120) };
    RwModelo *m[4];
    for (int k = 0; k < 4; k++) m[k] = Rw_Modelo(id[k]);
    int dif[4] = { -1, -1, -1, -1 };
    if (m[0] && m[1]) {
        dif[0] = Diferentes(m[1], m[0]);
        dif[1] = Diferentes(m[0], m[1]);
    }
    if (m[2] && m[3]) {
        dif[2] = Diferentes(m[3], m[2]);
        dif[3] = Diferentes(m[2], m[3]);
    }
    int ok = m[0] && m[1] && m[2] && m[3] && m[1]->nativas == 1 && m[3]->nativas == 1 && m[1]->tris == 12 && m[3]->tris == 12 && dif[0] == 0 &&
             dif[1] == 0 && dif[2] == 0 && dif[3] == 0;
    snprintf(msg, (size_t)max, "o cubo nativo de PS2 do librw (lista: %d triangulos; faixa com 2 materiais: %d) igual ao comum da orwf: %d/%d e %d/%d triangulos sem par%s%s%s%s",
             m[1] ? m[1]->tris : -1, m[3] ? m[3]->tris : -1, dif[0], dif[1], dif[2], dif[3], e[1][0] ? "; lista: " : "", e[1], e[3][0] ? "; faixa: " : "", e[3]);
    for (int k = 0; k < 4; k++) Rw_Apagar(id[k]);
    return ok;
}

int Rw_TesteCiclo(char *msg, int max, int vram)
{
    const unsigned char *bufs[4] = { g_RwCuboListaComum, g_RwCuboListaPs2, g_RwCuboFaixaComum, g_RwCuboFaixaPs2 };
    const size_t tams[4] = { g_RwCuboListaComumTam, g_RwCuboListaPs2Tam, g_RwCuboFaixaComumTam, g_RwCuboFaixaPs2Tam };
    int estava = s_em_sala, falhas = 0, ram_min = 1 << 30, ram_max = -1;
    long heap0 = 0;
    char e[120] = "", primeiro[120] = "";
    struct mallinfo mi0 = mallinfo();
    Rw_SalaModo(1);
    /* a arena da sala antes da 1ª carga: senão ela nasce em cima do bloco do orwf daquela carga, e o bloco solto deixa um
     * buraco embaixo dela; o jogo que aloca depois do teste cai em outros endereços (o Farol perdia 1 quadro na ilha) */
    if (!s_arena) s_arena = (unsigned char *)memalign(64, RW_ARENA_SALA);
    Rw_SalaComecar();
    for (int c = 0; c < 50; c++) {
        for (int k = 0; k < 4; k++)
            if (Rw_DeBuffer(bufs[k], tams[k], 0, 0, 0, e, sizeof e) < 0) {
                falhas++;
                if (!primeiro[0]) snprintf(primeiro, sizeof primeiro, "modelo %d: %s", k, e);
            }
        if (vram) {
            int ign = 0;
            const RwTxdPs2Teste *t = &g_RwTxdPs2Testes[3]; /* o de 8 bits 64x64 */
            if (Rw_TxdDeBuffer(t->dados, t->tam, &ign, e, sizeof e) != 1) {
                falhas++;
                if (!primeiro[0]) snprintf(primeiro, sizeof primeiro, ".txd: %s", e);
            }
        }
        int ram, vr, mods;
        Rw_SalaUso(&ram, &vr, &mods);
        if (ram < ram_min) ram_min = ram;
        if (ram > ram_max) ram_max = ram;
        Rw_SalaComecar();
        if (c == 0) heap0 = (long)mallinfo().uordblks; /* depois da 1ª volta: a arena da sala e o pacote do Subir já existem */
    }
    long heap1 = (long)mallinfo().uordblks;
    if (!estava) Rw_SalaModo(0);
    /* o teste inteiro devolve o heap como achou (sem o modo de sala de antes e sem o .txd, cujo pacote do Subir fica) */
    struct mallinfo mi1 = mallinfo();
    long fora = estava || vram ? 0 : (long)mi1.uordblks - (long)mi0.uordblks;
    long topo = (long)mi1.arena - (long)mi0.arena;
    int ok = falhas == 0 && heap1 == heap0 && ram_min == ram_max && fora == 0;
    /* curta quando passa: a demonstração reinicia e emenda os dois boots no mesmo registro (LOG_MAX do main.c) */
    if (ok)
        snprintf(msg, (size_t)max, "50x%s: heap %+ld, fim %+ld (topo %+ld), sala %d B, orwf %u B", vram ? " +txd" : "", heap1 - heap0,
                 fora, topo, ram_max, (unsigned)s_orwf_pico);
    else
        snprintf(msg, (size_t)max, "50 ciclos de 4 modelos%s: o heap %ld -> %ld bytes, %+ld bytes presos no fim (topo %+ld), a RAM da sala %d a %d bytes; a maior arena do orwf usou %u bytes (arquivo de %u)%s%s",
                 vram ? " e 1 .txd" : "", heap0, heap1, fora, topo, ram_min, ram_max, (unsigned)s_orwf_pico, (unsigned)s_orwf_pico_arquivo,
                 primeiro[0] ? "; " : "", primeiro);
    return ok;
}

int Rw_TesteSetores(char *msg, int max)
{
    /* uma corrente de planos (cada um com um atômico de 1 triângulo à direita) montada à mão: com 100 níveis conta os
     * 100 atômicos; com 200 é recusada (-1) sem descer por recursão. Um bloco só no heap, solto no fim (sem buraco). */
    enum { NIVEIS = 200 };
    orwf_sector *s = (orwf_sector *)calloc(2 * NIVEIS + 1, sizeof *s);
    static orwf_v3 v[3];
    static orwf_wtri t;
    if (!s) {
        snprintf(msg, (size_t)max, "sem memoria para a arvore de teste");
        return 0;
    }
    int r[2];
    for (int caso = 0; caso < 2; caso++) {
        int n = caso == 0 ? 100 : NIVEIS;
        orwf_sector *folha = &s[2 * NIVEIS];
        memset(s, 0, (2 * NIVEIS + 1) * sizeof *s);
        for (int i = 0; i < n; i++) {
            orwf_sector *plano = &s[i], *atom = &s[NIVEIS + i];
            atom->is_atomic = 1;
            atom->num_tris = 1;
            atom->num_verts = 3;
            atom->verts = v;
            atom->tris = &t;
            plano->right = atom;
            plano->left = i + 1 < n ? &s[i + 1] : folha;
        }
        folha->is_atomic = 1; /* sem triângulos */
        r[caso] = ContarSetor(&s[0]);
    }
    free(s);
    int ok = r[0] == 100 * 3 && r[1] == -1;
    snprintf(msg, (size_t)max, "100 niveis: %d vertices (esperado 300); %d niveis: %d (esperado -1, recusada); pilha de %d", r[0], NIVEIS, r[1],
             RW_SETOR_PILHA);
    return ok;
}
