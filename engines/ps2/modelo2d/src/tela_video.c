#include "tela_video.h"

#include <stdio.h>
#include <kernel.h>
#include <dma.h>
#include <graph.h>
#include <packet.h>
#include <dma_tags.h>
#include <gif_tags.h>
#include <draw.h>
#include <draw2d.h>
#include <gs_psm.h>
#include <libpad.h>
#include <timer.h>
#include "video.h"
#include "som_video.h"

#define EE_HZ 294912000ull /* o relógio do EE (o cpu_ticks conta 1 por ciclo) */

static char s_erro[96];

const char *TelaVideo_Erro(void) { return s_erro; }

/* manda o quadro (RGBA de 32 bits) para a VRAM: o draw_texture_transfer monta a cadeia que aponta para os dados */
static void Enviar(packet_t *p, const u32 *rgba, int l, int a, int endereco, int largura_buffer)
{
    qword_t *q = p->data;
    q = draw_texture_transfer(q, (void *)rgba, l, a, GS_PSM_32, endereco, largura_buffer);
    q = draw_texture_flush(q);
    FlushCache(0);
    dma_channel_send_chain(DMA_CHANNEL_GIF, p->data, q - p->data, 0, 0);
    dma_wait_fast();
}

int TelaVideo_Tocar(const unsigned char *dados, int tamanho, framebuffer_t *frame, zbuffer_t *z, TelaVideoBotoes botoes, int *pulou)
{
    Quadro_Esperar(); /* DT-303: o vídeo desenha a tela dele: o quadro do jogo em voo termina antes */
    *pulou = 0;
    s_erro[0] = 0;
    if (!Video_Abrir(dados, tamanho)) {
        snprintf(s_erro, sizeof s_erro, "%s", Video_Erro());
        return 0;
    }
    const VideoInfo *vi = Video_Info();
    SomVideo_Abrir(dados, tamanho); /* o som Vorbis do mesmo .ogv, se tiver */
    int tl = 64, ta = 8; /* a textura: potências de 2 (o buffer do GS anda de 64 em 64) */
    while (tl < vi->largura) tl <<= 1;
    while (ta < vi->altura) ta <<= 1;
    int end = tl <= 1024 && ta <= 1024 ? graph_vram_allocate(tl, ta, GS_PSM_32, GRAPH_ALIGN_BLOCK) : -1;
    packet_t *envio = packet_init(512, PACKET_NORMAL), *desenho = packet_init(64, PACKET_NORMAL);
    if (end < 0 || !envio || !desenho) {
        snprintf(s_erro, sizeof s_erro, "sem VRAM para o quadro %dx%d (textura %dx%d)", vi->largura, vi->altura, tl, ta);
        SomVideo_Fechar();
        Video_Fechar();
        if (envio) packet_free(envio);
        if (desenho) packet_free(desenho);
        return 0;
    }
    texbuffer_t tex = { 0 };
    tex.address = end;
    tex.width = tl;
    tex.psm = GS_PSM_32;
    tex.info.width = draw_log2(tl);
    tex.info.height = draw_log2(ta);
    tex.info.components = TEXTURE_COMPONENTS_RGB;
    tex.info.function = TEXTURE_FUNCTION_DECAL;
    clutbuffer_t clut = { 0 };
    clut.psm = GS_PSM_32;
    clut.load_method = CLUT_NO_LOAD;
    lod_t lod = { .calculation = LOD_USE_K, .max_level = 0, .mag_filter = LOD_MAG_LINEAR, .min_filter = LOD_MIN_LINEAR, .l = 0, .k = 0.0f };
    /* o vídeo na tela inteira, mantendo a proporção da imagem (4:3 ocupa tudo; 16:9 fica com faixas pretas) */
    float largura = (float)frame->width, altura = largura * (float)vi->altura / (float)vi->largura * (448.0f / 480.0f);
    if (altura > (float)frame->height) {
        altura = (float)frame->height;
        largura = altura * (float)vi->largura / (float)vi->altura * (480.0f / 448.0f);
    }
    texrect_t r;
    r.color.r = r.color.g = r.color.b = r.color.a = 0x80;
    r.color.q = 1.0f;
    r.v0.x = -largura / 2.0f;
    r.v0.y = -altura / 2.0f;
    r.v0.z = 0;
    r.v1.x = largura / 2.0f - 1.0f;
    r.v1.y = altura / 2.0f - 1.0f;
    r.v1.z = 0;
    r.t0.u = 0.0f;
    r.t0.v = 0.0f;
    r.t1.u = (float)vi->largura;
    r.t1.v = (float)vi->altura;
    /* o tempo de cada quadro em ciclos do EE */
    u64 por_quadro = EE_HZ * (u64)vi->fps_den / (u64)(vi->fps_num > 0 ? vi->fps_num : 30);
    u64 passou = 0;
    u32 antes = cpu_ticks();
    int mostrados = 0, segurando = botoes && (botoes() & (PAD_START | PAD_CROSS)) != 0;
    for (;;) {
        SomVideo_Alimentar();
        int v = Video_Proximo();
        if (v != 1) {
            if (v < 0) snprintf(s_erro, sizeof s_erro, "%s", Video_Erro());
            break;
        }
        Enviar(envio, vi->rgba, vi->largura, vi->altura, end, tl);
        qword_t *tag = desenho->data, *q = tag + 1;
        q = draw_disable_tests(q, 0, z);
        q = draw_clear(q, 0, 2048.0f - frame->width / 2, 2048.0f - frame->height / 2, frame->width, frame->height, 0, 0, 0);
        q = draw_texture_sampling(q, 0, &lod);
        q = draw_texturebuffer(q, 0, &tex, &clut);
        q = draw_rect_textured(q, 0, &r);
        q = draw_enable_tests(q, 0, z);
        q = draw_finish(q);
        DMATAG_END(tag, (q - desenho->data) - 1, 0, 0, 0);
        FlushCache(0);
        dma_channel_send_chain(DMA_CHANNEL_GIF, desenho->data, q - desenho->data, 0, 0);
        dma_wait_fast();
        draw_wait_finish();
        mostrados++;
        SomVideo_SincQuadro(mostrados, (unsigned)(por_quadro * 1000000ull / EE_HZ)); /* P31: o desvio do som */
        /* espera a hora do próximo quadro (o vídeo manda no ritmo; a TV só mostra) */
        for (;;) {
            u32 agora = cpu_ticks();
            passou += (u32)(agora - antes);
            antes = agora;
            if (passou >= por_quadro * (u64)mostrados) break;
            SomVideo_Alimentar();
            graph_wait_vsync();
        }
        if (botoes) {
            u32 b = botoes() & (PAD_START | PAD_CROSS);
            if (!b) segurando = 0;
            else if (!segurando) {
                *pulou = 1;
                break;
            }
        }
    }
    graph_vram_free(end);
    packet_free(envio);
    packet_free(desenho);
    SomVideo_Fechar();
    Video_Fechar();
    return mostrados;
}
