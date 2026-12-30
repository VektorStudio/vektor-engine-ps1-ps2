#include "ceu.h"
#include "recorte.h"
#include "disco.h"
#include "mundo.h"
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

int Ceu_DeMemoria(const unsigned char *buf, int tam, char *erro, int max)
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

void Ceu_Desligar(void) { s_ligado = 0; }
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
    if (com_ceu) q = Ceu_Emitir(q, ls, z, 0);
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
