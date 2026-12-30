#include "video.h"

#include <stdio.h>
#include <string.h>
#include <malloc.h>
#include "ogg_leitor.h"
#include <theora/theoradec.h>

/* a leitura do Ogg é a do ogg_leitor.c (própria: o libogg falha com alguns números de série no PCSX2) */
#define PACOTE_MAX (512 * 1024)

static OggLeitor s_ogg;
static int s_aberto, s_fim;
static th_info s_ti;
static th_comment s_tc;
static th_dec_ctx *s_dec;
static VideoInfo s_info;
static u32 *s_rgba;
static char s_erro[96];

static int Falha(const char *msg)
{
    snprintf(s_erro, sizeof s_erro, "%s", msg);
    Video_Fechar();
    return 0;
}

int Video_Abrir(const unsigned char *dados, int tamanho)
{
    Quadro_Esperar(); /* DT-303: o vídeo desenha a tela dele: o quadro do jogo em voo termina antes */
    Video_Fechar();
    s_fim = 0;
    s_erro[0] = 0;
    if (!Ogg_Iniciar(&s_ogg, dados, tamanho, PACOTE_MAX)) return Falha(s_ogg.erro);
    th_info_init(&s_ti);
    th_comment_init(&s_tc);
    s_aberto = 1;
    /* acha o fluxo Theora: cada fluxo começa numa página com a flag 2, e o 1º pacote dele é o 1º cabeçalho */
    th_setup_info *setup = 0;
    ogg_packet op;
    for (;;) {
        if (!Ogg_ProximoFluxo(&s_ogg, &op)) return Falha("o arquivo nao tem um fluxo Theora");
        if (th_decode_headerin(&s_ti, &s_tc, &setup, &op) > 0) break;
        th_info_clear(&s_ti); /* outro fluxo (o som Vorbis, lido pelo som_video.c): fica de fora */
        th_comment_clear(&s_tc);
        th_info_init(&s_ti);
        th_comment_init(&s_tc);
    }
    /* os outros dois cabeçalhos (comentários e setup) vêm nas páginas seguintes deste fluxo */
    for (int cab = 1; cab < 3; cab++) {
        /* FR7 (21/11/2026, a revisão dos agy): o setup que o 1º cabeçalho já criou sai junto na falha */
        if (!Ogg_Pacote(&s_ogg, &op)) {
            th_setup_free(setup);
            return Falha("faltam cabecalhos do Theora");
        }
        if (th_decode_headerin(&s_ti, &s_tc, &setup, &op) <= 0) {
            th_setup_free(setup);
            return Falha("cabecalho do Theora errado");
        }
    }
    s_dec = th_decode_alloc(&s_ti, setup);
    th_setup_free(setup);
    if (!s_dec) return Falha("th_decode_alloc falhou");
    if (s_ti.pixel_fmt != TH_PF_420) return Falha("so o Theora 4:2:0 e aceito");
    s_rgba = (u32 *)memalign(64, (size_t)(s_ti.pic_width * s_ti.pic_height) * 4u);
    if (!s_rgba) return Falha("sem memoria para o quadro");
    memset(&s_info, 0, sizeof s_info);
    s_info.largura = (int)s_ti.pic_width;
    s_info.altura = (int)s_ti.pic_height;
    s_info.fps_num = (int)s_ti.fps_numerator;
    s_info.fps_den = (int)(s_ti.fps_denominator ? s_ti.fps_denominator : 1);
    s_info.rgba = s_rgba;
    return 1;
}

static inline unsigned Limitar(int v) { return v < 0 ? 0u : v > 255 ? 255u : (unsigned)v; }

/* YCbCr 4:2:0 (BT.601, faixa limitada) -> RGB, com os coeficientes inteiros de 8 bits da norma */
static void Converter(th_ycbcr_buffer yuv)
{
    int px = (int)s_ti.pic_x, py = (int)s_ti.pic_y, w = s_info.largura, h = s_info.altura;
    for (int y = 0; y < h; y++) {
        const unsigned char *ly = yuv[0].data + (py + y) * yuv[0].stride + px;
        const unsigned char *lu = yuv[1].data + ((py + y) >> 1) * yuv[1].stride;
        const unsigned char *lv = yuv[2].data + ((py + y) >> 1) * yuv[2].stride;
        u32 *o = s_rgba + y * w;
        for (int x = 0; x < w; x++) {
            int c = 298 * (ly[x] - 16), d = lu[(px + x) >> 1] - 128, e = lv[(px + x) >> 1] - 128;
            unsigned r = Limitar((c + 409 * e + 128) >> 8), g = Limitar((c - 100 * d - 208 * e + 128) >> 8), b = Limitar((c + 516 * d + 128) >> 8);
            o[x] = r | (g << 8) | (b << 16) | (0x80u << 24);
        }
    }
}

int Video_Proximo(void)
{
    if (!s_aberto || !s_dec) return -1;
    if (s_fim) return 0;
    ogg_packet op;
    if (!Ogg_Pacote(&s_ogg, &op)) {
        s_fim = 1;
        if (s_ogg.erro[0]) snprintf(s_erro, sizeof s_erro, "%s", s_ogg.erro);
        return s_erro[0] ? -1 : 0;
    }
    ogg_int64_t pos;
    int r = th_decode_packetin(s_dec, &op, &pos);
    if (r == TH_DUPFRAME) { /* o mesmo quadro de novo: a imagem não muda */
        s_info.quadros++;
        return 1;
    }
    if (r != 0) {
        snprintf(s_erro, sizeof s_erro, "th_decode_packetin %d no quadro %d", r, s_info.quadros);
        return -1;
    }
    th_ycbcr_buffer yuv;
    if (th_decode_ycbcr_out(s_dec, yuv) != 0) {
        snprintf(s_erro, sizeof s_erro, "th_decode_ycbcr_out falhou no quadro %d", s_info.quadros);
        return -1;
    }
    Converter(yuv);
    s_info.quadros++;
    return 1;
}

const VideoInfo *Video_Info(void) { return &s_info; }
const char *Video_Erro(void) { return s_erro; }

void Video_Fechar(void)
{
    if (!s_aberto) return;
    if (s_dec) th_decode_free(s_dec);
    s_dec = 0;
    th_info_clear(&s_ti);
    th_comment_clear(&s_tc);
    if (s_rgba) free(s_rgba);
    s_rgba = 0;
    Ogg_Fechar(&s_ogg);
    s_aberto = 0;
}
