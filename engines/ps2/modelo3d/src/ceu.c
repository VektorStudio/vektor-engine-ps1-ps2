#include "ceu.h"
#include "recorte.h"
#include "disco.h"
#include "mundo.h"
#include "clima.h"
#include "efeitos.h"
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <malloc.h>
#include <fcntl.h>
#include <unistd.h>
#include <kernel.h>
#include <dma.h>
#include <graph.h>
#include <packet.h>
#include <gs_psm.h>
#include <gs_gp.h>
#include <gif_tags.h>
#include "quadro.h"

/* o meio lado do cubo em metros: dentro do plano longe (2000) até no canto (173 m) e longe do perto (1 m) */
#define CEU_R 100.0f
/* cada face: 2 triângulos; recortada pelo plano perto vira um leque de até 5 */
#define CEU_SAIDA (CEU_FACES * 2 * 5 * 3)

static texbuffer_t s_tex[CEU_FACES];
static clutbuffer_t s_clut[CEU_FACES];
static int s_vram_ok, s_ligado, s_lado;
static int s_cv_ligado; /* N3: o céu vivo (no fim do arquivo) */
static VECTOR s_pos[CEU_FACES][6], s_st[CEU_FACES][6], s_cor[6];
static xyz_t s_xyz[CEU_SAIDA] __attribute__((aligned(16)));
static color_t s_rgba[CEU_SAIDA] __attribute__((aligned(16)));
static texel_t s_stq[CEU_SAIDA] __attribute__((aligned(16)));

/* o centro, a direita e o alto de cada face vistos de dentro (a ordem do arquivo; ceu.h) */
static const float CENTRO[CEU_FACES][3] = { { 0, 0, -1 }, { 0, 0, 1 }, { 1, 0, 0 }, { -1, 0, 0 }, { 0, 1, 0 }, { 0, -1, 0 } };
static const float DIREITA[CEU_FACES][3] = { { 1, 0, 0 }, { -1, 0, 0 }, { 0, 0, 1 }, { 0, 0, -1 }, { 1, 0, 0 }, { 1, 0, 0 } };
static const float ALTO[CEU_FACES][3] = { { 0, 1, 0 }, { 0, 1, 0 }, { 0, 1, 0 }, { 0, 1, 0 }, { 0, 0, 1 }, { 0, 0, -1 } };

static u32 Le32(const unsigned char *p) { return (u32)p[0] | (u32)p[1] << 8 | (u32)p[2] << 16 | (u32)p[3] << 24; }

/* os 2 triângulos de cada face: o ponto (u, v) da imagem (u da esquerda para a direita, v de cima para baixo) fica em
 * R * (centro + (2u - 1) direita + (1 - 2v) alto); o S/T meio texel para dentro das bordas (a costura não pega a
 * borda da face vizinha) */
static void MontarCubo(int lado)
{
    static const float UV[6][2] = { { 0, 0 }, { 1, 0 }, { 0, 1 }, { 1, 0 }, { 1, 1 }, { 0, 1 } };
    float m = 0.5f / (float)lado;
    for (int f = 0; f < CEU_FACES; f++)
        for (int k = 0; k < 6; k++) {
            float u = UV[k][0], v = UV[k][1];
            for (int e = 0; e < 3; e++) s_pos[f][k][e] = CEU_R * (CENTRO[f][e] + (2.0f * u - 1.0f) * DIREITA[f][e] + (1.0f - 2.0f * v) * ALTO[f][e]);
            s_pos[f][k][3] = 1.0f;
            s_st[f][k][0] = m + u * (1.0f - 2.0f * m);
            s_st[f][k][1] = m + v * (1.0f - 2.0f * m);
            s_st[f][k][2] = s_st[f][k][3] = 0.0f;
        }
    for (int k = 0; k < 6; k++) s_cor[k][0] = s_cor[k][1] = s_cor[k][2] = s_cor[k][3] = 1.0f;
}

static void Enviar(const void *dados, int largura, int altura, int psm, int endereco, int largura_buffer)
{
    static packet_t *p;
    if (!p) p = packet_init(256, PACKET_NORMAL);
    qword_t *q = p->data;
    q = draw_texture_transfer(q, (void *)dados, largura, altura, psm, endereco, largura_buffer);
    q = draw_texture_flush(q);
    FlushCache(0);
    dma_channel_send_chain(DMA_CHANNEL_GIF, p->data, q - p->data, 0, 0);
    dma_wait_fast();
}

static int Vram(void)
{
    if (s_vram_ok) return 1;
    for (int f = 0; f < CEU_FACES; f++) {
        int t = graph_vram_allocate(CEU_LADO_MAX, CEU_LADO_MAX, GS_PSM_8, GRAPH_ALIGN_BLOCK);
        int c = t < 0 ? -1 : graph_vram_allocate(16, 16, GS_PSM_32, GRAPH_ALIGN_BLOCK);
        if (t < 0 || c < 0) return 0; /* (o que coube fica perdido: só no limite da VRAM) */
        s_tex[f].address = (u32)t;
        s_tex[f].psm = GS_PSM_8;
        s_tex[f].info.components = TEXTURE_COMPONENTS_RGB;
        s_tex[f].info.function = TEXTURE_FUNCTION_MODULATE;
        s_clut[f].address = (u32)c;
        s_clut[f].psm = GS_PSM_32;
        s_clut[f].storage_mode = CLUT_STORAGE_MODE1;
        s_clut[f].start = 0;
        s_clut[f].load_method = CLUT_LOAD;
    }
    s_vram_ok = 1;
    return 1;
}

static int Ceu_DeMemoria(const unsigned char *buf, int tam, char *erro, int max)
{
    if (tam < CEU_CAB || memcmp(buf, "CEU1", 4) != 0) {
        snprintf(erro, (size_t)max, "nao e um .CEU v1 (%d bytes)", tam);
        return 0;
    }
    int lado = buf[4] | buf[5] << 8;
    if ((lado != 32 && lado != 64 && lado != 128) || Le32(buf + 8) != CEU_FACES) {
        snprintf(erro, (size_t)max, "ceu de lado %d e %u faces (aceito: 32, 64 ou 128 e 6 faces)", lado, (unsigned)Le32(buf + 8));
        return 0;
    }
    int face = 1024 + lado * lado;
    if (tam != CEU_CAB + CEU_FACES * face) {
        snprintf(erro, (size_t)max, "o .CEU de lado %d tem %d bytes (esperado %d)", lado, tam, CEU_CAB + CEU_FACES * face);
        return 0;
    }
    if (!Vram()) {
        snprintf(erro, (size_t)max, "sem VRAM para as 6 faces do ceu (%d KB)", CEU_FACES * (CEU_LADO_MAX * CEU_LADO_MAX + 1024) / 1024);
        return 0;
    }
    /* a subida lê da RAM pelo DMA: os índices numa cópia alinhada (o buffer do chamador pode não ser) e a paleta na
     * ordem do CSM1 (em cada 32 cores, as de 8 a 15 trocam com as de 16 a 23) */
    static u32 pal[256] __attribute__((aligned(64)));
    unsigned char *ind = (unsigned char *)memalign(64, (size_t)(lado * lado));
    if (!ind) {
        snprintf(erro, (size_t)max, "sem %d bytes de RAM para subir uma face", lado * lado);
        return 0;
    }
    Quadro_Esperar(); /* o quadro em voo pode estar lendo as faces de antes */
    for (int f = 0; f < CEU_FACES; f++) {
        const unsigned char *b = buf + CEU_CAB + f * face;
        for (int i = 0; i < 256; i++) pal[(i & 0xE7) | ((i & 0x08) << 1) | ((i & 0x10) >> 1)] = (Le32(b + 4 * i) & 0x00FFFFFFu) | 0x80000000u;
        memcpy(ind, b + 1024, (size_t)(lado * lado));
        int buf_l = lado < 64 ? 64 : lado;
        s_tex[f].width = (u32)buf_l;
        s_tex[f].info.width = (unsigned char)draw_log2(lado);
        s_tex[f].info.height = (unsigned char)draw_log2(lado);
        Enviar(ind, lado, lado, GS_PSM_8, (int)s_tex[f].address, buf_l);
        Enviar(pal, 16, 16, GS_PSM_32, (int)s_clut[f].address, 64);
    }
    free(ind);
    MontarCubo(lado);
    s_lado = lado;
    s_ligado = 1;
    s_cv_ligado = 0; /* N3: um céu só */
    return 1;
}

int Ceu_Carregar(const char *caminho, char *erro, int max)
{
    int tam = Disco_Tamanho(caminho);
    unsigned char *buf = 0;
    if (tam > 0) {
        buf = (unsigned char *)memalign(64, (size_t)tam);
        if (buf && Disco_Ler(caminho, buf, tam) != tam) {
            free(buf);
            buf = 0;
        }
    } else {
        /* sem o disco (pelo ps2link ou no emulador): o mesmo caminho no host: do PC */
        char h[160];
        snprintf(h, sizeof h, "host:%s", caminho);
        int fd = open(h, O_RDONLY);
        if (fd >= 0) {
            tam = (int)lseek(fd, 0, SEEK_END);
            lseek(fd, 0, SEEK_SET);
            buf = tam > 0 ? (unsigned char *)memalign(64, (size_t)tam) : 0;
            if (buf && read(fd, buf, (size_t)tam) != tam) {
                free(buf);
                buf = 0;
            }
            close(fd);
        }
    }
    if (!buf) {
        snprintf(erro, (size_t)max, "nao achei %s (nem no disco nem no host:)", caminho);
        return 0;
    }
    int ok = Ceu_DeMemoria(buf, tam, erro, max);
    free(buf);
    return ok;
}

void Ceu_Desligar(void) { s_ligado = s_cv_ligado = 0; }
int Ceu_Ligado(void) { return s_ligado; }

static qword_t *AD(qword_t *q, u64 v, u64 r)
{
    q->dw[0] = v;
    q->dw[1] = r;
    return q + 1;
}

qword_t *Ceu_Emitir(qword_t *q, MATRIX local_screen, const zbuffer_t *z, int *orcamento)
{
    if (!s_ligado) return q;
    Saida s = { s_xyz, s_rgba, s_stq, 0, CEU_SAIDA, 0, orcamento };
    int ini[CEU_FACES], n[CEU_FACES], total = 0;
    for (int f = 0; f < CEU_FACES; f++) {
        ini[f] = s.n;
        Recorte_Triangulos(s_pos[f], s_cor, s_st[f], 6, local_screen, &s);
        n[f] = s.n - ini[f];
        total += n[f];
    }
    if (total == 0) return q;
    /* sem gravar o Z e sem testar (o Z da limpeza fica para a sala) */
    q->dw[0] = GIF_SET_TAG(2, 0, 0, 0, GIF_FLG_PACKED, 1);
    q->dw[1] = GIF_REG_AD;
    q++;
    q = AD(q, GS_SET_ZBUF(z->address >> 11, z->zsm, 1), GS_REG_ZBUF_1);
    q = AD(q, GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1);
    lod_t lod = { .calculation = LOD_USE_K, .max_level = 0, .mag_filter = LOD_MAG_NEAREST, .min_filter = LOD_MIN_NEAREST, .l = 0, .k = 0.0f };
    texwrap_t wrap = { .horizontal = WRAP_CLAMP, .vertical = WRAP_CLAMP, .minu = 0, .maxu = 0, .minv = 0, .maxv = 0 };
    q = draw_texture_sampling(q, 0, &lod);
    q = draw_texture_wrapping(q, 0, &wrap);
    prim_t prim = { .type = PRIM_TRIANGLE, .shading = PRIM_SHADE_FLAT, .mapping = DRAW_ENABLE, .fogging = DRAW_DISABLE,
                    .blending = DRAW_DISABLE, .antialiasing = DRAW_DISABLE, .mapping_type = PRIM_MAP_ST, .colorfix = PRIM_UNFIXED };
    color_t cor = { .r = 0x80, .g = 0x80, .b = 0x80, .a = 0x80, .q = 1.0f };
    for (int f = 0; f < CEU_FACES; f++) {
        if (n[f] == 0) continue;
        q = draw_texturebuffer(q, 0, &s_tex[f], &s_clut[f]);
        u64 *dw = (u64 *)draw_prim_start(q, 0, &prim, &cor);
        for (int i = ini[f]; i < ini[f] + n[f]; i++) {
            *dw++ = s_rgba[i].rgbaq;
            *dw++ = s_stq[i].uv;
            *dw++ = s_xyz[i].xyz;
        }
        if ((u32)dw % 16) *dw++ = 0; /* fecha o qword */
        q = draw_prim_end((qword_t *)dw, 3, DRAW_STQ_REGLIST);
    }
    q->dw[0] = GIF_SET_TAG(1, 0, 0, 0, GIF_FLG_PACKED, 1);
    q->dw[1] = GIF_REG_AD;
    q++;
    q = AD(q, GS_SET_ZBUF(z->address >> 11, z->zsm, z->mask), GS_REG_ZBUF_1);
    return draw_enable_tests(q, 0, (zbuffer_t *)z); /* os testes de sempre, como depois do draw_clear */
}

/* ------------------------------------------------------------------ CEUTEST */

/* as cores do teste (o R no byte de baixo): 1 vermelho e 2 verde (a frente, metade esquerda e direita), 3 azul (trás),
 * 4 amarelo (direita), 5 ciano (esquerda), 6 branco (cima), 7 magenta (baixo) */
static const u32 COR_TESTE[8] = { 0, 0x0000FFu, 0x00FF00u, 0xFF0000u, 0x00FFFFu, 0xFFFF00u, 0xFFFFFFu, 0xFF00FFu };

/* a cor lida mais perto de uma das 7 (cada canal acima de 0xA0 ou abaixo de 0x60), ou 0 */
static int QualCor(u32 v)
{
    int r = (int)(v & 0xFF), g = (int)((v >> 8) & 0xFF), b = (int)((v >> 16) & 0xFF);
    for (int i = 1; i < 8; i++) {
        u32 c = COR_TESTE[i];
        int cr = (int)(c & 0xFF), cg = (int)((c >> 8) & 0xFF), cb = (int)((c >> 16) & 0xFF);
        if ((cr ? r > 0xA0 : r < 0x60) && (cg ? g > 0xA0 : g < 0x60) && (cb ? b > 0xA0 : b < 0x60)) return i;
    }
    return 0;
}

/* um quadro só com o céu (ou só o fundo limpo, com_ceu 0), na pose (pitch, yaw), e a linha do meio da tela lida em 3
 * pontos (1/4, 1/2, 3/4). O pacote é emprestado do heap só durante o teste (16 KB fixos fariam falta no Farol). */
static int Vista(framebuffer_t *frame, zbuffer_t *z, MATRIX vs, float pitch, float yaw, int com_ceu, int cores[3], u32 lidos[3])
{
    qword_t *pac = (qword_t *)memalign(64, 1024 * sizeof(qword_t));
    if (!pac) return 0;
    VECTOR zero = { 0, 0, 0, 1 }, rot = { pitch, yaw, 0, 1 };
    MATRIX lw, wv, ls;
    create_local_world(lw, zero, zero);
    create_world_view(wv, zero, rot);
    create_local_screen(ls, lw, wv, vs);
    int ox = 2048 - (int)frame->width / 2, oy = 2048 - (int)frame->height / 2;
    qword_t *q = pac, *tag = q++;
    q = AD(q, GS_SET_FRAME(frame->address >> 11, frame->width >> 6, frame->psm, frame->mask), GS_REG_FRAME_1);
    q = AD(q, GS_SET_XYOFFSET((u32)ox << 4, (u32)oy << 4), GS_REG_XYOFFSET_1);
    q = AD(q, GS_SET_SCISSOR(0, frame->width - 1, 0, frame->height - 1), GS_REG_SCISSOR_1);
    tag->dw[0] = GIF_SET_TAG(3, 0, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    q = draw_disable_tests(q, 0, z);
    q = draw_clear(q, 0, (float)ox, (float)oy, frame->width, frame->height, 0x10, 0x10, 0x18);
    q = draw_enable_tests(q, 0, z);
    if (com_ceu == 1) q = Ceu_Emitir(q, ls, z, 0);
    else if (com_ceu == 2) q = CeuVivo_Emitir(q, ls, z, 0, 0.0f, 0.0f); /* N3 */
    q = draw_finish(q);
    Quadro_Esperar();
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    dma_wait_fast();
    draw_wait_finish();
    free(pac);
    u32 *linha = (u32 *)memalign(64, frame->width * 4 * 2);
    if (!linha) return 0;
    Tela_Ler(frame, linha, 0, (int)frame->height / 2, (int)frame->width, 2);
    for (int i = 0; i < 3; i++) {
        lidos[i] = linha[(int)frame->width * (i + 1) / 4] & 0xFFFFFF;
        cores[i] = QualCor(lidos[i]);
    }
    free(linha);
    return 1;
}

int Ceu_Teste(framebuffer_t *frame, zbuffer_t *z, MATRIX view_screen, char *msg, int max)
{
    const int lado = 32, face = 1024 + lado * lado, tam = CEU_CAB + CEU_FACES * face;
    unsigned char *b = (unsigned char *)memalign(64, (size_t)tam);
    if (!b) {
        snprintf(msg, (size_t)max, "sem %d bytes de RAM para o ceu de teste", tam);
        return -1;
    }
    memset(b, 0, (size_t)tam);
    memcpy(b, "CEU1", 4);
    b[4] = lado;
    b[8] = CEU_FACES;
    /* a face de cada cor: a frente com a metade esquerda vermelha e a direita verde (o espelhado aparece) */
    static const int COR_FACE[CEU_FACES] = { 1, 3, 4, 5, 6, 7 };
    for (int f = 0; f < CEU_FACES; f++) {
        unsigned char *p = b + CEU_CAB + f * face;
        for (int i = 1; i < 8; i++) {
            u32 c = COR_TESTE[i] | 0x80000000u;
            memcpy(p + 4 * i, &c, 4);
        }
        for (int y = 0; y < lado; y++)
            for (int x = 0; x < lado; x++) p[1024 + y * lado + x] = (unsigned char)(f == 0 && x >= lado / 2 ? 2 : COR_FACE[f]);
    }
    int ligado_antes = s_ligado;
    char erro[96];
    if (!Ceu_DeMemoria(b, tam, erro, sizeof erro)) {
        free(b);
        snprintf(msg, (size_t)max, "o ceu de teste recusado: %s", erro);
        /* sem VRAM livre neste modo (a tela de 480p, o anel forçado): o jogo também recusa o céu aqui, nada a conferir */
        return strstr(erro, "VRAM") ? -1 : 0;
    }
    free(b);
    int cores[3];
    u32 lidos[3];
    /* a leitura da tela devolve o que se desenha? um quadro só com o fundo limpo (10 10 18): se o meio da tela não vier
     * nessa cor, a leitura não serve neste modo (como no FUNDOTEST), SKIP com os números */
    {
        if (!Vista(frame, z, view_screen, 0.0f, 0.0f, 0, cores, lidos)) {
            s_ligado = ligado_antes;
            snprintf(msg, (size_t)max, "sem RAM para ler a linha da tela");
            return -1;
        }
        int r = (int)(lidos[1] & 0xFF), g = (int)((lidos[1] >> 8) & 0xFF), bl = (int)((lidos[1] >> 16) & 0xFF);
        if (r > 0x20 || g > 0x20 || bl > 0x28 || bl < 0x08) {
            s_ligado = 0;
            snprintf(msg, (size_t)max, "a leitura da tela nao devolve o desenho neste modo: o fundo limpo 181010 lido %06X", (unsigned)lidos[1]);
            return -1;
        }
    }
    /* as poses e o que o meio da tela tem de mostrar (a frente: vermelho a 1/4 e verde a 3/4) */
    static const float POSE[6][2] = { { 0, 0 }, { 0, 1.5707963f }, { 0, 3.1415927f }, { 0, -1.5707963f }, { 1.3f, 0 }, { -1.3f, 0 } };
    static const int MEIO[6] = { 0, 5, 3, 4, 6, 7 };
    static const char *NOME[6] = { "frente", "yaw +90", "yaw 180", "yaw -90", "cima", "baixo" };
    int certos = 0, k = 0;
    k +=snprintf(msg + k, (size_t)(max - k), "ceu de %d px:", lado);
    for (int v = 0; v < 6; v++) {
        if (!Vista(frame, z, view_screen, POSE[v][0], POSE[v][1], 1, cores, lidos)) {
            s_ligado = ligado_antes;
            snprintf(msg, (size_t)max, "sem RAM para ler a linha da tela");
            return -1;
        }
        int ok = v == 0 ? cores[0] == 1 && cores[2] == 2 : cores[1] == MEIO[v];
        certos += ok;
        if (k < max) k += snprintf(msg + k, (size_t)(max - k), " %s %06X/%06X/%06X%s", NOME[v], (unsigned)lidos[0], (unsigned)lidos[1], (unsigned)lidos[2], ok ? "" : " ERRADO");
    }
    /* as faces de teste ficaram na VRAM: o céu fica desligado (o teste roda no boot, antes de qualquer sala) */
    s_ligado = 0;
    (void)ligado_antes;
    if (certos == 0 && cores[0] == 0 && cores[1] == 0 && cores[2] == 0) {
        /* nenhuma cor do céu em nenhuma pose: a leitura não devolve o desenho (o Play!, como no FUNDOTEST) */
        return -1;
    }
    if (k < max) snprintf(msg + k, (size_t)(max - k), "; %d de 6 poses certas", certos);
    return certos == 6;
}

/* ------------------------------------------------------------------ N3: o céu vivo */

#define CV_SEG 12
#define CV_ANEIS 6
#define CV_CUPULA (CV_SEG * (CV_ANEIS - 1) * 2) /* 120 triângulos */
#define CV_NUV 5                                /* a grade de cada camada de nuvens: 5 x 5 células */
#define CV_NUV_TRI (CV_NUV * CV_NUV * 2)
#define CV_ESTRELAS 48
#define CV_LUA 12
#define CV_LISO (CV_CUPULA + CV_ESTRELAS + CV_LUA) /* os triângulos sem textura */
#define CV_ENTRADA (CV_LISO > CV_NUV_TRI ? CV_LISO : CV_NUV_TRI)
/* a saída: cada triângulo com 3 vértices e a folga do recorte (os cortados pelos lados da tela viram leques) */
#define CV_SAIDA ((CV_LISO + CEU_VIVO_CAMADAS * CV_NUV_TRI) * 3 * 3 / 2)
#define CV_NUV_LADO 260.0f /* metros do centro à borda de cada camada */

static CeuVivo s_cv;
static float s_cv_t, s_cv_fechado;
static VECTOR s_cv_pos[CV_NUV_TRI * 3], s_cv_cor[CV_ENTRADA * 3], s_cv_st[CV_NUV_TRI * 3];
/* a cúpula, as estrelas e a lua montadas uma vez (CvLisoMontar): a posição e o peso da cor de cada vértice */
static VECTOR s_cv_lpos[CV_LISO * 3];
static float s_cv_lpeso[CV_LISO * 3];
static int s_cv_lmontado;
static xyz_t s_cv_xyz[CV_SAIDA] __attribute__((aligned(16)));
static color_t s_cv_rgba[CV_SAIDA] __attribute__((aligned(16)));
static texel_t s_cv_stq[CV_SAIDA] __attribute__((aligned(16)));

/* as elevações dos anéis da cúpula (radianos): um abaixo do horizonte (a sala não mostra o fundo preto) e o zênite */
static const float CV_ELEV[CV_ANEIS] = { -0.35f, 0.0f, 0.17f, 0.44f, 0.87f, 1.5707963f };

static float Clamp01(float v) { return v < 0.0f ? 0.0f : (v > 1.0f ? 1.0f : v); }

static void CvVert(int i, float x, float y, float z, const float *c, float a)
{
    s_cv_pos[i][0] = x;
    s_cv_pos[i][1] = y;
    s_cv_pos[i][2] = z;
    s_cv_pos[i][3] = 1.0f;
    for (int e = 0; e < 3; e++) s_cv_cor[i][e] = c[e] > 1.99f ? 1.99f : c[e];
    s_cv_cor[i][3] = a;
}


static void CvLPos(int i, float x, float y, float z, float peso)
{
    s_cv_lpos[i][0] = x;
    s_cv_lpos[i][1] = y;
    s_cv_lpos[i][2] = z;
    s_cv_lpos[i][3] = 1.0f;
    s_cv_lpeso[i] = peso;
}

static void CvCor(int i, const float *c)
{
    for (int e = 0; e < 3; e++) s_cv_cor[i][e] = c[e] > 1.99f ? 1.99f : c[e];
    s_cv_cor[i][3] = 1.0f;
}

/* monta uma vez a cúpula, as estrelas e a lua (o seno, o cosseno e a potência ficam fora do quadro); o peso é o t do
 * degradê na cúpula e a luz da estrela */
static void CvLisoMontar(void)
{
    if (s_cv_lmontado) return;
    int n = 0;
    for (int r = 0; r + 1 < CV_ANEIS; r++)
        for (int s = 0; s < CV_SEG; s++) {
            int ids[6][2] = { { r, s }, { r + 1, s }, { r, s + 1 }, { r, s + 1 }, { r + 1, s }, { r + 1, s + 1 } };
            for (int k = 0; k < 6; k++) {
                float e = CV_ELEV[ids[k][0]], a = (float)ids[k][1] * (6.2831853f / CV_SEG);
                CvLPos(n++, CEU_R * cosf(e) * sinf(a), CEU_R * sinf(e), -CEU_R * cosf(e) * cosf(a), e <= 0.0f ? 0.0f : powf(sinf(e), 0.6f));
            }
        }
    /* as estrelas: triângulos de 30 cm a 98 m (um pixel), sorteados sempre iguais, acima de 10 graus */
    u32 semente = 777u;
    for (int i = 0; i < CV_ESTRELAS; i++) {
        semente = semente * 1103515245u + 12345u;
        float a = (float)((semente >> 16) & 0x7FFF) / 32767.0f * 6.2831853f;
        semente = semente * 1103515245u + 12345u;
        float e = 0.18f + (float)((semente >> 16) & 0x7FFF) / 32767.0f * 1.25f, luz = 0.55f + 0.45f * (float)(semente & 0xFF) / 255.0f;
        float d = CEU_R * 0.98f, x = d * cosf(e) * sinf(a), y = d * sinf(e), z = -d * cosf(e) * cosf(a);
        float rx = cosf(a) * 0.3f, rz = sinf(a) * 0.3f; /* para o lado, na horizontal */
        CvLPos(n++, x - rx, y - 0.2f, z - rz, luz);
        CvLPos(n++, x + rx, y - 0.2f, z + rz, luz);
        CvLPos(n++, x, y + 0.3f, z, luz);
    }
    /* a lua: um leque de 12 fatias, 5 m de raio a 97 m, alta no céu do lado de -Z */
    static const float LUA[3] = { 0.35f, 0.55f, -0.76f };
    float l = sqrtf(LUA[0] * LUA[0] + LUA[1] * LUA[1] + LUA[2] * LUA[2]), cen[3], dir[3], up[3];
    for (int i = 0; i < 3; i++) cen[i] = LUA[i] / l * CEU_R * 0.97f;
    /* a base do disco: dir na horizontal, perpendicular ao centro; up = centro x dir */
    float h = sqrtf(cen[0] * cen[0] + cen[2] * cen[2]);
    dir[0] = cen[2] / h;
    dir[1] = 0.0f;
    dir[2] = -cen[0] / h;
    up[0] = (cen[1] * dir[2] - cen[2] * dir[1]) / (CEU_R * 0.97f);
    up[1] = (cen[2] * dir[0] - cen[0] * dir[2]) / (CEU_R * 0.97f);
    up[2] = (cen[0] * dir[1] - cen[1] * dir[0]) / (CEU_R * 0.97f);
    for (int i = 0; i < CV_LUA; i++) {
        float a0 = (float)i * (6.2831853f / CV_LUA), a1 = (float)(i + 1) * (6.2831853f / CV_LUA);
        CvLPos(n++, cen[0], cen[1], cen[2], 0.0f);
        CvLPos(n++, cen[0] + 5.0f * (cosf(a0) * dir[0] + sinf(a0) * up[0]), cen[1] + 5.0f * (cosf(a0) * dir[1] + sinf(a0) * up[1]),
               cen[2] + 5.0f * (cosf(a0) * dir[2] + sinf(a0) * up[2]), 0.0f);
        CvLPos(n++, cen[0] + 5.0f * (cosf(a1) * dir[0] + sinf(a1) * up[0]), cen[1] + 5.0f * (cosf(a1) * dir[1] + sinf(a1) * up[1]),
               cen[2] + 5.0f * (cosf(a1) * dir[2] + sinf(a1) * up[2]), 0.0f);
    }
    s_cv_lmontado = 1;
}

/* por quadro, só a cor da cúpula, das estrelas e da lua (o fechado f e o relâmpago); devolve os vértices */
static int CvLiso(float f, float clarao)
{
    static const float CINZA_Z[3] = { 0.20f, 0.22f, 0.25f }, CINZA_H[3] = { 0.42f, 0.44f, 0.47f };
    float zen[3], hor[3];
    for (int i = 0; i < 3; i++) {
        zen[i] = s_cv.zenite[i] + (CINZA_Z[i] - s_cv.zenite[i]) * 0.85f * f + clarao * 0.5f;
        hor[i] = s_cv.horizonte[i] + (CINZA_H[i] - s_cv.horizonte[i]) * 0.75f * f + clarao * 0.5f;
    }
    int n = 0;
    for (; n < CV_CUPULA * 3; n++) {
        float t = s_cv_lpeso[n], c[3];
        for (int i = 0; i < 3; i++) c[i] = hor[i] + (zen[i] - hor[i]) * t;
        CvCor(n, c);
    }
    if (!s_cv.noite) return n;
    for (int i = 0; i < CV_ESTRELAS * 3; i++, n++) {
        float luz = s_cv_lpeso[n] * (1.0f - f), c[3] = { luz, luz, luz * 0.95f }; /* somem com o fechado */
        CvCor(n, c);
    }
    float lc[3] = { 0.95f * (1.0f - 0.85f * f), 0.93f * (1.0f - 0.85f * f), 0.82f * (1.0f - 0.85f * f) };
    for (int i = 0; i < CV_LUA * 3; i++) CvCor(n++, lc);
    return n;
}

/* a camada k das nuvens: o plano a 25 + 15k m acima da câmera, a textura repetindo a cada 90 (1 + k/2) m levada pelo
 * vento (a de cima mais lenta: a distância) e pelo passo do jogador; o alfa some do meio para a borda (o horizonte) e
 * engrossa com o fechado (o alfa do vértice passa de 1: o GS multiplica pelo da textura) */
static int CvNuvem(int k, float f, float clarao, float cam_x, float cam_z)
{
    float vx, vz;
    Clima_Vento(&vx, &vz);
    vx += s_cv.vento[0];
    vz += s_cv.vento[1];
    float alto = 25.0f + 15.0f * (float)k, escala = 90.0f * (1.0f + 0.5f * (float)k), vel = 1.0f / (1.0f + 0.5f * (float)k);
    float ou = fmodf((cam_x + vx * vel * s_cv_t) / escala, 1.0f), ov = fmodf((cam_z + vz * vel * s_cv_t) / escala, 1.0f);
    float peso = s_cv.cobertura * (1.0f + f) * (k == 0 ? 1.0f : (k == 1 ? 0.7f : 0.5f));
    float c[3];
    for (int i = 0; i < 3; i++) {
        static const float CLARA[3] = { 0.94f, 0.95f, 0.98f }, ESCURA[3] = { 0.30f, 0.31f, 0.35f };
        c[i] = CLARA[i] + (ESCURA[i] - CLARA[i]) * 0.8f * f + clarao * 0.9f; /* o relâmpago acende por dentro */
    }
    int n = 0, st = 0;
    for (int gz = 0; gz < CV_NUV; gz++)
        for (int gx = 0; gx < CV_NUV; gx++) {
            static const int CANTO[6][2] = { { 0, 0 }, { 0, 1 }, { 1, 0 }, { 1, 0 }, { 0, 1 }, { 1, 1 } };
            for (int v = 0; v < 6; v++) {
                float x = ((float)(gx + CANTO[v][0]) / CV_NUV * 2.0f - 1.0f) * CV_NUV_LADO;
                float z = ((float)(gz + CANTO[v][1]) / CV_NUV * 2.0f - 1.0f) * CV_NUV_LADO;
                float r2 = (x * x + z * z) / (CV_NUV_LADO * CV_NUV_LADO);
                CvVert(n++, x, alto, z, c, peso * Clamp01(1.0f - r2));
                s_cv_st[st][0] = x / escala + ou;
                s_cv_st[st][1] = z / escala + ov;
                s_cv_st[st][2] = s_cv_st[st][3] = 0.0f;
                st++;
            }
        }
    return n;
}

int CeuVivo_Ligar(const CeuVivo *c)
{
    int lado;
    if (!c || Efeitos_TexturaNevoa(&lado) < 0) return 0;
    s_cv = *c;
    if (s_cv.nuvens < 0) s_cv.nuvens = 0;
    if (s_cv.nuvens > CEU_VIVO_CAMADAS) s_cv.nuvens = CEU_VIVO_CAMADAS;
    s_cv.cobertura = Clamp01(s_cv.cobertura);
    for (int i = 0; i < 3; i++) {
        s_cv.zenite[i] = Clamp01(s_cv.zenite[i]);
        s_cv.horizonte[i] = Clamp01(s_cv.horizonte[i]);
    }
    s_ligado = 0; /* um céu só */
    CvLisoMontar();
    s_cv_ligado = 1;
    return 1;
}

int CeuVivo_Ligado(void) { return s_cv_ligado; }

qword_t *CeuVivo_Emitir(qword_t *q, MATRIX local_screen, const zbuffer_t *z, int *orcamento, float cam_x, float cam_z)
{
    int lado, tex = Efeitos_TexturaNevoa(&lado);
    if (!s_cv_ligado || tex < 0) return q;
    s_cv_t += 1.0f / 60.0f;
    int tipo = Clima_TipoAtual();
    float alvo = tipo == CLIMA_CHUVA ? Clima_Intensidade() : (tipo == CLIMA_NEVE ? 0.6f * Clima_Intensidade() : 0.0f);
    s_cv_fechado += (alvo - s_cv_fechado) * 0.01f; /* fecha e abre devagar (metade em ~1 s) */
    float f = s_cv_fechado, clarao = (float)Clima_Clarao() / 128.0f;
    Saida s = { s_cv_xyz, s_cv_rgba, s_cv_stq, 0, CV_SAIDA, 0, orcamento };
    Recorte_Descarte(0.0f);
    int liso = Recorte_Triangulos(s_cv_lpos, s_cv_cor, NULL, CvLiso(f, clarao), local_screen, &s);
    int ini[CEU_VIVO_CAMADAS], qt[CEU_VIVO_CAMADAS], nuvens = 0;
    Recorte_Alfa(1);
    for (int k = 0; k < s_cv.nuvens; k++) {
        ini[k] = s.n;
        qt[k] = Recorte_Triangulos(s_cv_pos, s_cv_cor, s_cv_st, CvNuvem(k, f, clarao, cam_x, cam_z), local_screen, &s);
        nuvens += qt[k];
    }
    Recorte_Alfa(0);
    /* sem gravar o Z e sem testar, como o cubo */
    q->dw[0] = GIF_SET_TAG(2, 0, 0, 0, GIF_FLG_PACKED, 1);
    q->dw[1] = GIF_REG_AD;
    q++;
    q = AD(q, GS_SET_ZBUF(z->address >> 11, z->zsm, 1), GS_REG_ZBUF_1);
    q = AD(q, GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1);
    color_t cor = { .r = 0x80, .g = 0x80, .b = 0x80, .a = 0x80, .q = 1.0f };
    if (liso > 0) {
        prim_t prim = { .type = PRIM_TRIANGLE, .shading = PRIM_SHADE_GOURAUD, .mapping = DRAW_DISABLE, .fogging = DRAW_DISABLE,
                        .blending = DRAW_DISABLE, .antialiasing = DRAW_DISABLE, .mapping_type = PRIM_MAP_ST, .colorfix = PRIM_UNFIXED };
        q = draw_prim_start(q, 0, &prim, &cor);
        for (int i = 0; i < liso; i++) {
            q->dw[0] = s_cv_rgba[i].rgbaq;
            q->dw[1] = s_cv_xyz[i].xyz;
            q++;
        }
        q = draw_prim_end(q, 2, DRAW_RGBAQ_REGLIST);
    }
    if (nuvens > 0) {
        q->dw[0] = GIF_SET_TAG(4, 0, 0, 0, GIF_FLG_PACKED, 1);
        q->dw[1] = GIF_REG_AD;
        q++;
        q = AD(q, GS_SET_TEX0(tex >> 6, 1, GS_PSM_32, 6, 6, 1, 0, 0, 0, 0, 0, 0), GS_REG_TEX0_1);
        q = AD(q, GS_SET_TEX1(0, 0, 1, 1, 0, 0, 0), GS_REG_TEX1_1); /* bilinear: os fiapos sem quadriculado */
        q = AD(q, GS_SET_CLAMP(0, 0, 0, 0, 0, 0), GS_REG_CLAMP_1);    /* a textura repete */
        q = AD(q, GS_SET_ALPHA(0, 1, 0, 1, 0), GS_REG_ALPHA_1);       /* (Cs - Cd) * As + Cd */
        prim_t prim = { .type = PRIM_TRIANGLE, .shading = PRIM_SHADE_GOURAUD, .mapping = DRAW_ENABLE, .fogging = DRAW_DISABLE,
                        .blending = DRAW_ENABLE, .antialiasing = DRAW_DISABLE, .mapping_type = PRIM_MAP_ST, .colorfix = PRIM_UNFIXED };
        for (int k = 0; k < s_cv.nuvens; k++) {
            if (qt[k] == 0) continue;
            u64 *dw = (u64 *)draw_prim_start(q, 0, &prim, &cor);
            for (int i = ini[k]; i < ini[k] + qt[k]; i++) {
                *dw++ = s_cv_rgba[i].rgbaq;
                *dw++ = s_cv_stq[i].uv;
                *dw++ = s_cv_xyz[i].xyz;
            }
            if ((u32)dw % 16) *dw++ = 0; /* fecha o qword */
            q = draw_prim_end((qword_t *)dw, 3, DRAW_STQ_REGLIST);
        }
        q->dw[0] = GIF_SET_TAG(1, 0, 0, 0, GIF_FLG_PACKED, 1);
        q->dw[1] = GIF_REG_AD;
        q++;
        q = AD(q, GS_SET_TEX1(0, 0, 0, 0, 0, 0, 0), GS_REG_TEX1_1);
    }
    q->dw[0] = GIF_SET_TAG(1, 0, 0, 0, GIF_FLG_PACKED, 1);
    q->dw[1] = GIF_REG_AD;
    q++;
    q = AD(q, GS_SET_ZBUF(z->address >> 11, z->zsm, z->mask), GS_REG_ZBUF_1);
    return draw_enable_tests(q, 0, (zbuffer_t *)z);
}

/* a soma dos 3 canais de um pixel lido (o R no byte de baixo) */
static int Luz(u32 v) { return (int)(v & 0xFF) + (int)((v >> 8) & 0xFF) + (int)((v >> 16) & 0xFF); }

int CeuVivo_Teste(framebuffer_t *frame, zbuffer_t *z, MATRIX view_screen, char *msg, int max)
{
    int cores[3];
    u32 fundo[3], cima[3], hor[3], n0[3], n1[3], chuva[3];
    if (!Vista(frame, z, view_screen, 0.0f, 0.0f, 0, cores, fundo)) {
        snprintf(msg, (size_t)max, "sem RAM para ler a linha da tela");
        return -1;
    }
    int r = (int)(fundo[1] & 0xFF), g = (int)((fundo[1] >> 8) & 0xFF), b = (int)((fundo[1] >> 16) & 0xFF);
    if (r > 0x20 || g > 0x20 || b > 0x28 || b < 0x08) {
        snprintf(msg, (size_t)max, "a leitura da tela nao devolve o desenho neste modo: o fundo limpo 181010 lido %06X", (unsigned)fundo[1]);
        return -1;
    }
    CeuVivo antes = s_cv;
    int ligado_antes = s_cv_ligado, cubo_antes = s_ligado;
    float t_antes = s_cv_t, f_antes = s_cv_fechado;
    CeuVivo c = { { 0.15f, 0.30f, 0.75f }, { 0.75f, 0.80f, 0.85f }, 0, 0.0f, { 0.0f, 0.0f }, 0 };
    if (!CeuVivo_Ligar(&c)) {
        snprintf(msg, (size_t)max, "sem a textura da nevoa na VRAM");
        return -1;
    }
    s_cv_fechado = 0.0f;
    int ok = Vista(frame, z, view_screen, 1.3f, 0.0f, 2, cores, cima) && Vista(frame, z, view_screen, -0.05f, 0.0f, 2, cores, hor);
    /* as nuvens: uma camada cheia, vento de 8 m/s; o mesmo quadro olhando para cima antes e depois de 2 s */
    s_cv.nuvens = 1;
    s_cv.cobertura = 1.0f;
    s_cv.vento[0] = 8.0f;
    ok = ok && Vista(frame, z, view_screen, 1.2f, 0.3f, 2, cores, n0);
    s_cv_t += 2.0f;
    ok = ok && Vista(frame, z, view_screen, 1.2f, 0.3f, 2, cores, n1);
    /* a chuva forte: o céu fechado, o horizonte mais escuro */
    s_cv.nuvens = 0;
    s_cv_fechado = 1.0f;
    ok = ok && Vista(frame, z, view_screen, -0.05f, 0.0f, 2, cores, chuva);
    s_cv = antes;
    s_cv_ligado = ligado_antes;
    s_ligado = cubo_antes;
    s_cv_t = t_antes;
    s_cv_fechado = f_antes;
    if (!ok) {
        snprintf(msg, (size_t)max, "sem RAM para ler a linha da tela");
        return -1;
    }
    int zb = (int)((cima[1] >> 16) & 0xFF), zr = (int)(cima[1] & 0xFF);
    int azul = zb > zr + 0x30, degrade = Luz(hor[1]) > Luz(cima[1]) + 0x60;
    int andou = 0;
    for (int i = 0; i < 3; i++) andou += abs(Luz(n1[i]) - Luz(n0[i]));
    int nuvem = abs(Luz(n0[0]) - Luz(cima[0])) + abs(Luz(n0[1]) - Luz(cima[1])) + abs(Luz(n0[2]) - Luz(cima[2])) > 12;
    int escuro = Luz(chuva[1]) + 0x60 < Luz(hor[1]);
    snprintf(msg, (size_t)max, "o zenite %06X (azul %s), o horizonte %06X (mais claro %s); as nuvens %06X/%06X/%06X e 2 s depois "
             "%06X/%06X/%06X (andaram %d, aparecem %s); com a chuva o horizonte %06X (mais escuro %s)",
             (unsigned)cima[1], azul ? "sim" : "NAO", (unsigned)hor[1], degrade ? "sim" : "NAO", (unsigned)n0[0], (unsigned)n0[1],
             (unsigned)n0[2], (unsigned)n1[0], (unsigned)n1[1], (unsigned)n1[2], andou, nuvem ? "sim" : "NAO", (unsigned)chuva[1],
             escuro ? "sim" : "NAO");
    return azul && degrade && andou > 12 && nuvem && escuro;
}

static CeuCiclo s_ciclo = { 0, 10.0f, 180.0f };

void CeuVivo_Ciclo(float hora_ini, float duracao_dia_s)
{
    while (hora_ini < 0.0f) hora_ini += 24.0f;
    while (hora_ini >= 24.0f) hora_ini -= 24.0f;
    s_ciclo.hora = hora_ini;
    s_ciclo.duracao_dia_s = duracao_dia_s;
    s_ciclo.ativo = duracao_dia_s > 0.0f ? 1 : 0;
}

int CeuVivo_CicloAtivo(void) { return s_ciclo.ativo; }

float CeuVivo_Hora(void) { return s_ciclo.hora; }

void CeuVivo_DefinirHora(float hora)
{
    while (hora < 0.0f) hora += 24.0f;
    while (hora >= 24.0f) hora -= 24.0f;
    s_ciclo.hora = hora;
}

static void Mix3(const float a[3], const float b[3], float t, float out[3])
{
    if (t < 0.0f) t = 0.0f;
    if (t > 1.0f) t = 1.0f;
    for (int i = 0; i < 3; i++) out[i] = a[i] + (b[i] - a[i]) * t;
}

void CeuVivo_PassoCiclo(float dt, float sol_dir[3], float luz_cor[3], float amb_cor[3])
{
    static const float Z_NOITE[3] = { 0.03f, 0.04f, 0.12f }, H_NOITE[3] = { 0.07f, 0.10f, 0.22f };
    static const float Z_ALVA[3]  = { 0.24f, 0.22f, 0.48f }, H_ALVA[3]  = { 0.88f, 0.48f, 0.28f };
    static const float Z_DIA[3]   = { 0.14f, 0.36f, 0.82f }, H_DIA[3]   = { 0.68f, 0.84f, 0.96f };
    static const float Z_OCASO[3] = { 0.28f, 0.18f, 0.38f }, H_OCASO[3] = { 0.94f, 0.40f, 0.18f };
    static const float L_NOITE[3] = { 0.25f, 0.30f, 0.50f }, A_NOITE[3] = { 0.12f, 0.14f, 0.24f };
    static const float L_ALVA[3]  = { 0.95f, 0.65f, 0.45f }, A_ALVA[3]  = { 0.36f, 0.28f, 0.26f };
    static const float L_DIA[3]   = { 1.00f, 0.96f, 0.90f }, A_DIA[3]   = { 0.42f, 0.44f, 0.48f };
    static const float L_OCASO[3] = { 0.98f, 0.55f, 0.32f }, A_OCASO[3] = { 0.38f, 0.26f, 0.24f };

    if (s_ciclo.ativo && s_ciclo.duracao_dia_s > 0.0f && dt > 0.0f) {
        s_ciclo.hora += (24.0f / s_ciclo.duracao_dia_s) * dt;
        while (s_ciclo.hora >= 24.0f) s_ciclo.hora -= 24.0f;
    }
    float h = s_ciclo.hora;
    float zen[3], hor[3], lcol[3], acol[3];
    if (h >= 5.0f && h < 7.0f) {
        float t = (h - 5.0f) * 0.5f;
        Mix3(Z_NOITE, Z_ALVA, t, zen); Mix3(H_NOITE, H_ALVA, t, hor);
        Mix3(L_NOITE, L_ALVA, t, lcol); Mix3(A_NOITE, A_ALVA, t, acol);
    } else if (h >= 7.0f && h < 9.0f) {
        float t = (h - 7.0f) * 0.5f;
        Mix3(Z_ALVA, Z_DIA, t, zen); Mix3(H_ALVA, H_DIA, t, hor);
        Mix3(L_ALVA, L_DIA, t, lcol); Mix3(A_ALVA, A_DIA, t, acol);
    } else if (h >= 9.0f && h < 17.0f) {
        Mix3(Z_DIA, Z_DIA, 1.0f, zen); Mix3(H_DIA, H_DIA, 1.0f, hor);
        Mix3(L_DIA, L_DIA, 1.0f, lcol); Mix3(A_DIA, A_DIA, 1.0f, acol);
    } else if (h >= 17.0f && h < 19.5f) {
        float t = (h - 17.0f) / 2.5f;
        Mix3(Z_DIA, Z_OCASO, t, zen); Mix3(H_DIA, H_OCASO, t, hor);
        Mix3(L_DIA, L_OCASO, t, lcol); Mix3(A_DIA, A_OCASO, t, acol);
    } else if (h >= 19.5f && h < 21.0f) {
        float t = (h - 19.5f) / 1.5f;
        Mix3(Z_OCASO, Z_NOITE, t, zen); Mix3(H_OCASO, H_NOITE, t, hor);
        Mix3(L_OCASO, L_NOITE, t, lcol); Mix3(A_OCASO, A_NOITE, t, acol);
    } else {
        Mix3(Z_NOITE, Z_NOITE, 1.0f, zen); Mix3(H_NOITE, H_NOITE, 1.0f, hor);
        Mix3(L_NOITE, L_NOITE, 1.0f, lcol); Mix3(A_NOITE, A_NOITE, 1.0f, acol);
    }

    if (s_cv_ligado) {
        for (int i = 0; i < 3; i++) {
            s_cv.zenite[i] = zen[i];
            s_cv.horizonte[i] = hor[i];
        }
        s_cv.noite = (h < 6.0f || h >= 19.0f) ? 1 : 0;
    }

    float ang = (h - 6.0f) * (3.1415927f / 12.0f);
    if (sol_dir) {
        sol_dir[0] = cosf(ang);
        sol_dir[1] = -sinf(ang);
        sol_dir[2] = -0.35f;
    }
    if (luz_cor) for (int i = 0; i < 3; i++) luz_cor[i] = lcol[i];
    if (amb_cor) for (int i = 0; i < 3; i++) amb_cor[i] = acol[i];
}

int CeuVivo_TesteCiclo(char *msg, int max)
{
    CeuCiclo ant = s_ciclo;
    float sd[3], lc_dia[3], ac_dia[3], lc_noite[3], ac_noite[3];
    CeuVivo_Ciclo(12.0f, 24.0f);
    CeuVivo_PassoCiclo(0.0f, sd, lc_dia, ac_dia);
    CeuVivo_DefinirHora(23.0f);
    CeuVivo_PassoCiclo(1.0f, sd, lc_noite, ac_noite);
    int ok = lc_dia[0] > 0.9f && lc_noite[0] < 0.4f && s_ciclo.hora >= 0.0f && s_ciclo.hora <= 2.0f;
    s_ciclo = ant;
    snprintf(msg, (size_t)max, "dia=%.2f noite=%.2f hora_pos=%0.2f", (double)lc_dia[0], (double)lc_noite[0], (double)s_ciclo.hora);
    return ok;
}
