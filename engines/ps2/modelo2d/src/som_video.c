#include "som_video.h"

#include <stdio.h>
#include <string.h>
#include <timer.h>
#include <audsrv.h>
#include <vorbis/codec.h>
#include "ogg_leitor.h"
#include "som.h"

#define PACOTE_MAX (64 * 1024)
#define BLOCO 1024 /* amostras por canal mandadas por vez ao audsrv */

static OggLeitor s_ogg;
static vorbis_info s_vi;
static vorbis_comment s_vc;
static vorbis_dsp_state s_vd;
static vorbis_block s_vb;
static int s_aberto, s_fim, s_canais, s_enviadas;
static short s_buf[BLOCO * 2];
static int s_buf_n; /* amostras por canal já decodificadas em s_buf */
static char s_erro[96];

const char *SomVideo_Erro(void) { return s_erro; }
int SomVideo_Amostras(void) { return s_enviadas; }

/* P31 (14/11/2026): a sincronia medida. O relógio do som são as amostras que já saíram do anel do audsrv: as mandadas
 * menos as que ainda estão nele (os bytes livres do anel vazio, medidos no Abrir, menos os livres agora). Não conta o
 * que o IOP ainda guarda depois do anel (o SPU2): o desvio medido é o do anel. */
static int s_anel_vazio, s_sinc_n, s_sinc_maior;
static long long s_sinc_soma;

static int TocadoUs(void)
{
    if (s_aberto < 2 || s_canais <= 0 || s_vi.rate <= 0) return -1;
    int no_anel = (s_anel_vazio - audsrv_available()) / (s_canais * 2);
    int tocadas = s_enviadas - (no_anel > 0 ? no_anel : 0);
    if (tocadas < 0) tocadas = 0;
    return (int)((long long)tocadas * 1000000 / s_vi.rate);
}

void SomVideo_SincQuadro(int mostrados, unsigned int us_por_quadro)
{
    int som = TocadoUs();
    if (som < 0 || mostrados < 1) return;
    int desvio = (int)((long long)(mostrados - 1) * us_por_quadro) - som;
    s_sinc_n++;
    s_sinc_soma += desvio;
    if ((desvio < 0 ? -desvio : desvio) > (s_sinc_maior < 0 ? -s_sinc_maior : s_sinc_maior)) s_sinc_maior = desvio;
}

int SomVideo_Sinc(int *medio_us, int *maior_us)
{
    if (medio_us) *medio_us = s_sinc_n > 0 ? (int)(s_sinc_soma / s_sinc_n) : 0;
    if (maior_us) *maior_us = s_sinc_maior;
    return s_sinc_n;
}

static void Limpar(void)
{
    if (s_aberto >= 2) {
        vorbis_block_clear(&s_vb);
        vorbis_dsp_clear(&s_vd);
    }
    if (s_aberto >= 1) {
        vorbis_comment_clear(&s_vc);
        vorbis_info_clear(&s_vi);
        Ogg_Fechar(&s_ogg);
    }
    s_aberto = 0;
}

/* acha o fluxo Vorbis e lê os 3 cabeçalhos; 0 = não tem (s_erro vazio) ou erro */
static int AbrirDecodificador(const unsigned char *ogg, int tamanho)
{
    Limpar();
    s_erro[0] = 0;
    s_fim = 0;
    s_buf_n = 0;
    s_enviadas = 0;
    if (!ogg || tamanho < 64) return 0;
    if (!Ogg_Iniciar(&s_ogg, ogg, tamanho, PACOTE_MAX)) {
        snprintf(s_erro, sizeof s_erro, "%s", s_ogg.erro);
        return 0;
    }
    vorbis_info_init(&s_vi);
    vorbis_comment_init(&s_vc);
    s_aberto = 1;
    ogg_packet op;
    for (;;) {
        if (!Ogg_ProximoFluxo(&s_ogg, &op)) {
            Limpar(); /* sem fluxo Vorbis: o vídeo é mudo (não é erro) */
            return 0;
        }
        if (vorbis_synthesis_idheader(&op)) break;
    }
    for (int cab = 0; cab < 3; cab++) {
        if (cab > 0 && !Ogg_Pacote(&s_ogg, &op)) {
            snprintf(s_erro, sizeof s_erro, "faltam cabecalhos do Vorbis");
            Limpar();
            return 0;
        }
        int r = vorbis_synthesis_headerin(&s_vi, &s_vc, &op);
        if (r != 0) {
            snprintf(s_erro, sizeof s_erro, "cabecalho %d do Vorbis errado (%d)", cab + 1, r);
            Limpar();
            return 0;
        }
    }
    if (s_vi.channels < 1 || s_vi.channels > 2) {
        snprintf(s_erro, sizeof s_erro, "o som tem %d canais (aceita 1 ou 2)", s_vi.channels);
        Limpar();
        return 0;
    }
    if (vorbis_synthesis_init(&s_vd, &s_vi) != 0 || vorbis_block_init(&s_vd, &s_vb) != 0) {
        snprintf(s_erro, sizeof s_erro, "vorbis_synthesis_init falhou");
        Limpar();
        return 0;
    }
    s_aberto = 2;
    s_canais = s_vi.channels;
    return 1;
}

/* completa s_buf até BLOCO amostras por canal (ou até o fim do som) */
static void Encher(void)
{
    while (s_buf_n < BLOCO && !s_fim) {
        float **pcm;
        int n = vorbis_synthesis_pcmout(&s_vd, &pcm);
        if (n > 0) {
            if (n > BLOCO - s_buf_n) n = BLOCO - s_buf_n;
            for (int c = 0; c < s_canais; c++) {
                const float *src = pcm[c];
                short *o = s_buf + s_buf_n * s_canais + c;
                for (int i = 0; i < n; i++, o += s_canais) {
                    int v = (int)(src[i] * 32767.0f);
                    *o = (short)(v > 32767 ? 32767 : v < -32768 ? -32768 : v);
                }
            }
            s_buf_n += n;
            vorbis_synthesis_read(&s_vd, n);
            continue;
        }
        ogg_packet op;
        if (!Ogg_Pacote(&s_ogg, &op)) {
            if (s_ogg.erro[0]) snprintf(s_erro, sizeof s_erro, "%s", s_ogg.erro);
            s_fim = 1;
            break;
        }
        if (vorbis_synthesis(&s_vb, &op) == 0) vorbis_synthesis_blockin(&s_vd, &s_vb);
    }
}

int SomVideo_Abrir(const unsigned char *ogg, int tamanho)
{
    if (!AbrirDecodificador(ogg, tamanho)) return 0;
    if (!Som_FormatoFluxo((int)s_vi.rate, s_canais)) {
        snprintf(s_erro, sizeof s_erro, "o audsrv nao aceitou %ld Hz: %s", s_vi.rate, Som_Erro());
        Limpar();
        return 0;
    }
    s_anel_vazio = audsrv_available(); /* P31: o anel ainda vazio (o formato acabou de ser posto) */
    s_sinc_n = 0;
    s_sinc_soma = 0;
    s_sinc_maior = 0;
    SomVideo_Alimentar();
    return 1;
}

void SomVideo_Alimentar(void)
{
    if (s_aberto < 2) return;
    for (;;) {
        Encher();
        if (s_buf_n == 0) return;
        int bytes = s_buf_n * s_canais * 2;
        if (audsrv_available() < bytes) return;
        audsrv_play_audio((const char *)s_buf, bytes);
        s_enviadas += s_buf_n;
        s_buf_n = 0;
    }
}

void SomVideo_Fechar(void)
{
    if (s_aberto >= 2) {
        audsrv_stop_audio();
        Som_FluxoParado(); /* a música religa o fluxo com o formato dela (mesmo que seja igual ao do vídeo) */
    }
    Limpar();
}

int SomVideo_Teste(const unsigned char *ogg, int tamanho, int *taxa, int *amostras, float *tom, char *msg, int max)
{
    *taxa = *amostras = 0;
    *tom = 0.0f;
    u32 t0 = cpu_ticks();
    if (!AbrirDecodificador(ogg, tamanho)) {
        snprintf(msg, (size_t)max, "%s", s_erro[0] ? s_erro : "o Ogg nao tem som Vorbis");
        return 0;
    }
    /* o tom: cruzamentos do zero (subindo) no 1º canal, do 2º décimo de segundo em diante (o começo do Vorbis tem a
     * subida do filtro) */
    int cruz = 0, primeiro = -1, ultimo = -1, total = 0, inicio = (int)s_vi.rate / 10;
    short ant = 0;
    for (;;) {
        Encher();
        if (s_buf_n == 0) break;
        for (int i = 0; i < s_buf_n; i++, total++) {
            short s = s_buf[i * s_canais];
            if (total > inicio && ant < 0 && s >= 0) {
                if (primeiro < 0) primeiro = total;
                ultimo = total;
                cruz++;
            }
            ant = s;
        }
        s_buf_n = 0;
    }
    u32 ciclos = cpu_ticks() - t0;
    *taxa = (int)s_vi.rate;
    *amostras = total;
    if (cruz >= 2) *tom = (float)(cruz - 1) * (float)s_vi.rate / (float)(ultimo - primeiro);
    float seg = s_vi.rate > 0 ? (float)total / (float)s_vi.rate : 0.0f;
    snprintf(msg, (size_t)max, "Vorbis %ld Hz, %d canal(is), %d amostras (%.2f s), tom %.1f Hz; %u ms de EE por segundo de som",
             s_vi.rate, s_canais, total, (double)seg, (double)*tom, seg > 0 ? (unsigned)((float)(ciclos / 294912u) / seg) : 0u);
    int ok = !s_erro[0];
    Limpar();
    return ok;
}
