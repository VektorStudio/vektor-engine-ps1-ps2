#include "imagem.h"
#include "doutor.h"

#include <string.h>
#include <stdio.h>
#include <kernel.h>
#include <dma.h>
#include <graph.h>
#include <packet.h>
#include <gs_psm.h>
#ifdef PS2_DESENHO_PS2GL
#include "mundo_gl.h"
#endif

const Ps2ImagemIa *Imagem_Achar(const char *nome)
{
    for (int i = 0; i < g_ImagensIaCount; i++)
        if (g_ImagensIa[i].nome && strcmp(g_ImagensIa[i].nome, nome) == 0) return &g_ImagensIa[i];
    return 0;
}

int Imagem_Tela(const void *m2v, int tamanho, framebuffer_t *frame, zbuffer_t *z, MpegResultado *res)
{
    int pulou = 0;
#ifdef PS2_DESENHO_PS2GL
    (void)frame;
    (void)z;
    return Gl_TocarMpeg((const unsigned char *)m2v, tamanho, 0, 0, 0, &pulou, res) > 0;
#else
    return Mpeg_Tocar(m2v, tamanho, 0, 0, frame, z, 0, 1, &pulou, res);
#endif
}

const unsigned int *Imagem_Rgba(const void *m2v, int tamanho, int *largura, int *altura)
{
    int ms = 0;
    if (!Mpeg_Abrir(m2v, tamanho)) return 0;
    const unsigned int *p = Mpeg_Proximo(largura, altura, &ms);
    if (!p) Mpeg_Fechar(0);
    return p;
}

void Imagem_Fechar(void) { Mpeg_Fechar(0); }

int Imagem_PacoteQwords(int l, int a)
{
    int qwords_imagem = (l * a * 4 + 15) / 16;
    int blocos = (qwords_imagem + 511) / 512;
    return 16 + blocos * 4;
}

int Imagem_TestePacote(char *msg, int max)
{
#ifdef PS2_DESENHO_PS2GL
    snprintf(msg, (size_t)max, "no ps2gl a textura do IPU nao sobe pelo libdraw");
    return 2;
#else
    enum { GUARDA = 8 };
    int erros = 0, pior = 0, usados_1024 = 0;
    for (int lado = 8; lado <= 1024; lado *= 2) {
        int n = Imagem_PacoteQwords(lado, lado);
        packet_t *p = packet_init(n + GUARDA, PACKET_NORMAL);
        if (!p) {
            snprintf(msg, (size_t)max, "sem memoria para o pacote de %dx%d (%d qwords)", lado, lado, n + GUARDA);
            return 0;
        }
        memset(p->data, 0xA5, (size_t)(n + GUARDA) * 16);
        /* o endereço da imagem só vai para as tags (nada é lido nem mandado aqui) */
        qword_t *q = draw_texture_transfer(p->data, (void *)0x00100000, lado, lado, GS_PSM_32, 0, lado < 64 ? 64 : lado);
        q = draw_texture_flush(q);
        int usados = (int)(q - p->data), estragada = 0;
        const unsigned char *g = (const unsigned char *)(p->data + n);
        for (int i = 0; i < GUARDA * 16; i++) estragada += g[i] != 0xA5;
        if (usados > n || estragada) erros++;
        if (usados * 100 / n > pior) pior = usados * 100 / n;
        if (lado == 1024) usados_1024 = usados;
        packet_free(p);
    }
    snprintf(msg, (size_t)max, "8x8 a 1024x1024: o maior envio usou %d qwords (a conta da %d), no pior %d%% da conta; %d erro(s)",
             usados_1024, Imagem_PacoteQwords(1024, 1024), pior, erros);
    return erros == 0;
#endif
}

int Imagem_Textura(const void *m2v, int tamanho, texbuffer_t *tex)
{
#ifdef PS2_DESENHO_PS2GL
    (void)m2v;
    (void)tamanho;
    (void)tex;
    return 0;
#else
    int l = 0, a = 0;
    const unsigned int *rgba = Imagem_Rgba(m2v, tamanho, &l, &a);
    if (!rgba) return 0;
    int ok = l >= 8 && a >= 8 && l <= 1024 && a <= 1024 && (l & (l - 1)) == 0 && (a & (a - 1)) == 0;
    int bytes = 0;
    if (ok) {
        int buf = l < 64 ? 64 : l;
        int palavras = graph_vram_size(buf, a, GS_PSM_32, GRAPH_ALIGN_BLOCK);
        int end = graph_vram_allocate(buf, a, GS_PSM_32, GRAPH_ALIGN_BLOCK);
        if (end >= 0 && Doutor_Vram("imagem do IPU", end, palavras)) {
            packet_t *p = packet_init(Imagem_PacoteQwords(l, a), PACKET_NORMAL); /* DT-454: o tamanho pela imagem */
            if (p) {
                qword_t *q = draw_texture_transfer(p->data, (void *)rgba, l, a, GS_PSM_32, end, buf);
                q = draw_texture_flush(q);
                FlushCache(0);
                dma_channel_send_chain(DMA_CHANNEL_GIF, p->data, q - p->data, 0, 0);
                dma_wait_fast();
                packet_free(p);
                tex->address = (unsigned)end;
                tex->width = (unsigned)buf;
                tex->psm = GS_PSM_32;
                tex->info.width = draw_log2(l);
                tex->info.height = draw_log2(a);
                tex->info.components = TEXTURE_COMPONENTS_RGB;
                tex->info.function = TEXTURE_FUNCTION_MODULATE;
                bytes = palavras * 4;
            }
        }
    }
    Imagem_Fechar();
    return bytes;
#endif
}
