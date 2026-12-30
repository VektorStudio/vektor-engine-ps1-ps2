/* A música em áudio (item 42a): ver musica_audio.h. */
#include "musica_audio.h"
#include "ogg_leitor.h"
#include <stdio.h>
#include <string.h>
#include <timer.h>
#include <vorbis/codec.h>

#define PACOTE_MAX (64 * 1024)

typedef struct {
    int pronta;
    const unsigned char *dados;
    int tam, canais;
    vorbis_info vi;
    vorbis_comment vc;
    vorbis_dsp_state vd;
    vorbis_block vb;
} Vaga;

static Vaga s_v[MUSAUDIO_VAGAS];
static OggLeitor s_ogg;       /* a leitura da vaga que toca */
static int s_ogg_aberto, s_atual = -1, s_tocadas, s_voltas;
static char s_erro[96];
static u32 s_t_cab, s_t_init, s_t_tocar;

const char *MusAudio_Erro(void) { return s_erro; }
int MusAudio_Aberta(void) { return s_atual >= 0; }
int MusAudio_Tocadas(void) { return s_tocadas; }
int MusAudio_Voltas(void) { return s_voltas; }
int MusAudio_Pronta(int vaga) { return vaga >= 0 && vaga < MUSAUDIO_VAGAS && s_v[vaga].pronta; }

void MusAudio_Custo(int *us_cab, int *us_init, int *us_tocar)
{
    *us_cab = (int)(s_t_cab / 295u);
    *us_init = (int)(s_t_init / 295u);
    *us_tocar = (int)(s_t_tocar / 295u);
}

static void FecharLeitura(void)
{
    if (s_ogg_aberto) Ogg_Fechar(&s_ogg);
    s_ogg_aberto = 0;
}

/* abre a leitura do Ogg da vaga e passa o 1º pacote do fluxo Vorbis (o de identificação); 0 = sem fluxo Vorbis */
static int AbrirLeitura(const Vaga *v, ogg_packet *op)
{
    FecharLeitura();
    if (!Ogg_Iniciar(&s_ogg, v->dados, v->tam, PACOTE_MAX)) {
        snprintf(s_erro, sizeof s_erro, "%s", s_ogg.erro);
        return 0;
    }
    s_ogg_aberto = 1;
    for (;;) {
        if (!Ogg_ProximoFluxo(&s_ogg, op)) {
            snprintf(s_erro, sizeof s_erro, "o arquivo nao tem um fluxo Vorbis");
            FecharLeitura();
            return 0;
        }
        if (vorbis_synthesis_idheader(op)) return 1;
    }
}

void MusAudio_Liberar(int vaga)
{
    if (vaga < 0 || vaga >= MUSAUDIO_VAGAS || !s_v[vaga].pronta) return;
    if (s_atual == vaga) MusAudio_Parar();
    Vaga *v = &s_v[vaga];
    vorbis_block_clear(&v->vb);
    vorbis_dsp_clear(&v->vd);
    vorbis_comment_clear(&v->vc);
    vorbis_info_clear(&v->vi);
    v->pronta = 0;
}

int MusAudio_Preparar(int vaga, const unsigned char *ogg, int tamanho)
{
    s_erro[0] = 0;
    if (vaga < 0 || vaga >= MUSAUDIO_VAGAS) {
        snprintf(s_erro, sizeof s_erro, "a vaga %d nao existe (de 0 a %d)", vaga, MUSAUDIO_VAGAS - 1);
        return 0;
    }
    MusAudio_Liberar(vaga);
    if (!ogg || tamanho < 64) {
        snprintf(s_erro, sizeof s_erro, "sem dados");
        return 0;
    }
    if (s_atual >= 0) MusAudio_Parar(); /* a leitura é uma só: a que tocava para */
    Vaga *v = &s_v[vaga];
    v->dados = ogg;
    v->tam = tamanho;
    u32 t0 = cpu_ticks();
    ogg_packet op;
    if (!AbrirLeitura(v, &op)) return 0;
    vorbis_info_init(&v->vi);
    vorbis_comment_init(&v->vc);
    int ok = 1;
    for (int cab = 0; cab < 3 && ok; cab++)
        ok = !(cab > 0 && !Ogg_Pacote(&s_ogg, &op)) && vorbis_synthesis_headerin(&v->vi, &v->vc, &op) == 0;
    FecharLeitura();
    if (!ok || v->vi.rate != 24000 || v->vi.channels < 1 || v->vi.channels > 2) {
        if (ok) snprintf(s_erro, sizeof s_erro, "o Vorbis tem %ld Hz e %d canais (a musica e de 24000 Hz, 1 ou 2 canais)", v->vi.rate, v->vi.channels);
        else snprintf(s_erro, sizeof s_erro, "os cabecalhos do Vorbis faltam ou estao errados");
        vorbis_comment_clear(&v->vc);
        vorbis_info_clear(&v->vi);
        return 0;
    }
    u32 t1 = cpu_ticks();
    s_t_cab = t1 - t0;
    if (vorbis_synthesis_init(&v->vd, &v->vi) != 0 || vorbis_block_init(&v->vd, &v->vb) != 0) {
        snprintf(s_erro, sizeof s_erro, "vorbis_synthesis_init falhou");
        vorbis_comment_clear(&v->vc);
        vorbis_info_clear(&v->vi);
        return 0;
    }
    s_t_init = cpu_ticks() - t1;
    v->canais = v->vi.channels;
    v->pronta = 1;
    return 1;
}

/* do começo: a leitura depois dos 3 cabeçalhos e o decodificador reiniciado (sem montar as tabelas de novo) */
static int DoComeco(int vaga)
{
    u32 t0 = cpu_ticks();
    Vaga *v = &s_v[vaga];
    ogg_packet op;
    if (!AbrirLeitura(v, &op)) return 0;
    for (int cab = 1; cab < 3; cab++)
        if (!Ogg_Pacote(&s_ogg, &op)) {
            snprintf(s_erro, sizeof s_erro, "os cabecalhos do Vorbis faltam");
            FecharLeitura();
            return 0;
        }
    vorbis_synthesis_restart(&v->vd);
    s_t_tocar = cpu_ticks() - t0;
    return 1;
}

int MusAudio_Tocar(int vaga)
{
    MusAudio_Parar();
    if (!MusAudio_Pronta(vaga) || !DoComeco(vaga)) return 0;
    s_atual = vaga;
    s_tocadas = s_voltas = 0;
    return 1;
}

void MusAudio_Parar(void)
{
    FecharLeitura();
    s_atual = -1;
}

int MusAudio_Misturar(float *mix, int n, int repetir)
{
    int feitas = 0, vazias = 0;
    while (s_atual >= 0 && feitas < n) {
        Vaga *v = &s_v[s_atual];
        float **pcm;
        int k = vorbis_synthesis_pcmout(&v->vd, &pcm);
        if (k > 0) {
            if (k > n - feitas) k = n - feitas;
            const float *l = pcm[0], *r = pcm[v->canais > 1 ? 1 : 0];
            float *o = mix + 2 * feitas;
            for (int i = 0; i < k; i++) {
                o[2 * i] += l[i] * 32767.0f;
                o[2 * i + 1] += r[i] * 32767.0f;
            }
            vorbis_synthesis_read(&v->vd, k);
            feitas += k;
            s_tocadas += k;
            vazias = 0;
            continue;
        }
        ogg_packet op;
        if (Ogg_Pacote(&s_ogg, &op)) {
            if (vorbis_synthesis(&v->vb, &op) == 0) vorbis_synthesis_blockin(&v->vd, &v->vb);
            continue;
        }
        /* o fim do arquivo: com repetir, de novo do começo (uma vez por chamada, para um arquivo sem som não travar) */
        if (!repetir || vazias++ > 0 || !DoComeco(s_atual)) {
            MusAudio_Parar();
            break;
        }
        s_voltas++;
    }
    return feitas;
}
