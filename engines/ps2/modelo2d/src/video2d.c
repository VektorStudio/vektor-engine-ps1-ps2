/*
 * DT-451 parte B (03/12/2026): o vídeo da marca da engine (Vektor Studios) na abertura do jogo 2D do PS2, como no 3D. O
 * vídeo é Theora, dentro do ELF (src/video_intro.c, gerado pelo Ps2Projeto.GerarVideos com o vídeo da engine), tocado
 * pelo tela_video.c da engine 3D (copiado igual, com o video.c, o som_video.c e o ogg_leitor.c). Aqui fica o que eles
 * pedem do som da engine 3D: o fluxo PCM do audsrv, que o 2D já carregou (T2_Sons).
 */
#include "video2d.h"

#include <stdio.h>
#include <audsrv.h>
#include "som.h"
#include "tela2d.h"
#include "tela_video.h"

static int s_taxa, s_canais;
static char s_motivo[96];

int Som_FormatoFluxo(int taxa, int canais)
{
    if (taxa == s_taxa && canais == s_canais) return 1;
    struct audsrv_fmt_t fmt = { .freq = taxa, .bits = 16, .channels = canais };
    if (audsrv_set_format(&fmt) != 0) {
        snprintf(s_motivo, sizeof s_motivo, "audsrv_set_format %d Hz, %d canais: %s", taxa, canais, audsrv_get_error_string());
        return 0;
    }
    s_taxa = taxa;
    s_canais = canais;
    return 1;
}

void Som_FluxoParado(void) { s_taxa = s_canais = 0; }

const char *Som_Erro(void) { return s_motivo[0] ? s_motivo : audsrv_get_error_string(); }

int Video2d_Abertura(TelaVideoBotoes botoes, void (*log)(const char *fmt, ...))
{
    if (g_VideoIntroTamanho <= 0 || g_VideoIntroFormato != VIDEO_THEORA) {
        log("PS2ENGINE:MARCA SKIP o jogo nao tem o video da engine");
        return 0;
    }
    framebuffer_t *f;
    zbuffer_t *z;
    T2_Tela(&f, &z);
    int pulou = 0, n = TelaVideo_Tocar(g_VideoIntro, g_VideoIntroTamanho, f, z, botoes, &pulou);
    if (n > 0 && !TelaVideo_Erro()[0])
        log("PS2ENGINE:MARCA OK o video da engine no 2D: %d quadros%s", n, pulou ? " (o jogador pulou)" : "");
    else log("PS2ENGINE:MARCA FAIL %d quadros: %s", n, TelaVideo_Erro());
    return n;
}
