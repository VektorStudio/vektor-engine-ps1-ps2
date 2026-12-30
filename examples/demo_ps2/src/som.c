#include "som.h"

#include <stdio.h>
#include <string.h>
#include <kernel.h>
#include <sifrpc.h>
#include <loadfile.h>
#include <audsrv.h>
#include <timer.h>
#include "som3d.h"
#include "reverb.h"

/* o libsd.irx e o audsrv.irx do ps2sdk (abertos), embutidos no ELF pelo bin2c (build/libsd_irx.c e build/audsrv_irx.c, gerados pelo Makefile):
 * o jogo não depende do LIBSD da ROM do console (a BIOS própria do Play! não tem) nem de arquivo de fora */
extern unsigned char libsd_irx[];
extern unsigned int size_libsd_irx;
extern unsigned char audsrv_irx[];
extern unsigned int size_audsrv_irx;

static audsrv_adpcm_t s_amostra[SONS_MAX];
static int s_carregado[SONS_MAX];
static unsigned s_spu_ini[SONS_MAX]; /* onde cada som ficou na RAM do SPU2 (a conta do audsrv: um atrás do outro) */
static int s_pronto;

static char s_motivo[96] = "";

/* a cópia abafada de cada som (DT-181): o índice de "<nome>~" na tabela, ou -1 (achado no Som_Carregar) */
static int s_abafado[SONS_MAX];
static int s_abafados_tocados;

int Som_Iniciar(void)
{
    if (s_pronto) return 1; /* a música também chama: os módulos só carregam uma vez */
    int r = 0, id;
    if ((id = SifExecModuleBuffer(libsd_irx, size_libsd_irx, 0, NULL, &r)) < 0 || r < 0) {
        snprintf(s_motivo, sizeof s_motivo, "libsd.irx nao carregou (id %d, resultado %d)", id, r);
        return 0;
    }
    if ((id = SifExecModuleBuffer(audsrv_irx, size_audsrv_irx, 0, NULL, &r)) < 0 || r < 0) {
        snprintf(s_motivo, sizeof s_motivo, "audsrv.irx nao carregou (id %d, resultado %d)", id, r);
        return 0;
    }
    if ((id = audsrv_init()) != 0) {
        snprintf(s_motivo, sizeof s_motivo, "audsrv_init %d: %s", id, audsrv_get_error_string());
        return 0;
    }
    if ((id = audsrv_adpcm_init()) != 0) {
        snprintf(s_motivo, sizeof s_motivo, "audsrv_adpcm_init %d: %s", id, audsrv_get_error_string());
        return 0;
    }
    audsrv_set_volume(MAX_VOLUME);
    s_pronto = 1;
    return 1;
}

int Som_Carregar(int *bytes)
{
    int n = 0;
    *bytes = 0;
    if (!s_pronto) return 0;
    unsigned spu = 0x5010; /* onde o audsrv põe o próximo (adpcm.c dele: o 1º em 0x5010, os outros em seguida) */
    for (int i = 0; i < g_SonsCount && i < SONS_MAX; i++) {
        const Ps2SomIa *s = &g_Sons[i];
        /* o topo da RAM de som é do reverb (reverb.h): o som que passaria dali não vai */
        if (spu + (unsigned)(s->tamanho - 16) > (unsigned)REVERB_RAM_INICIO) {
            snprintf(s_motivo, sizeof s_motivo, "o som %d passaria da area do reverb (0x%X)", i, (unsigned)REVERB_RAM_INICIO);
            continue;
        }
        /* o audsrv manda os dados por DMA ao IOP: os dados da tabela têm de estar na RAM (FlushCache) */
        FlushCache(0);
        if (audsrv_load_adpcm(&s_amostra[i], (void *)s->dados, s->tamanho) != 0) continue;
        s_carregado[i] = 1;
        s_spu_ini[i] = spu;
        spu += (unsigned)(s->tamanho - 16);
        *bytes += s->tamanho - 16;
        n++;
    }
    /* as cópias abafadas pelo nome ("<nome>~"): uma vez, na carga (até 64 x 64 comparações) */
    for (int i = 0; i < SONS_MAX; i++) s_abafado[i] = -1;
    for (int i = 0; i < g_SonsCount && i < SONS_MAX; i++) {
        const char *a = g_Sons[i].nome;
        int la = (int)strlen(a);
        for (int j = 0; j < g_SonsCount && j < SONS_MAX; j++) {
            const char *b = g_Sons[j].nome;
            if (j != i && s_carregado[j] && (int)strlen(b) == la + 1 && b[la] == '~' && strncmp(a, b, (size_t)la) == 0) s_abafado[i] = j;
        }
    }
    return n;
}

int Som_Abafado(int som) { return som >= 0 && som < SONS_MAX && s_pronto ? s_abafado[som] : -1; }
int Som_AbafadosTocados(void) { return s_abafados_tocados; }

static int s_volume_geral = 100;

/* os canais com posição (o audsrv tem 24 vozes de ADPCM) */
#define SOM3D_CANAIS 24
static struct {
    int som, volume;
    float pos[3], alcance;
    float ganho, alvo; /* a parede (item 52b): o ganho de agora e para onde ele vai */
} s_c3d[SOM3D_CANAIS];
static int s_vol_canal[SOM3D_CANAIS]; /* EF5 (21/11): o último volume posto em cada canal (o roubo leva o mais baixo) */
static int s_roubos;                   /* quantas vozes já foram roubadas */

/* o raio do som atrás da parede (item 52b) */
static int (*s_livre)(const float *de, const float *ate);
static int s_rodizio, s_raios, s_abafados, s_raios_quadro;
static unsigned s_raio_pior;
static unsigned long long s_raio_soma;

void Som_Oclusor(int (*livre)(const float *de, const float *ate)) { s_livre = livre; }

void Som_Raios(int *raios, int *abafados, unsigned *pior, unsigned long long *soma)
{
    *raios = s_raios;
    *abafados = s_abafados;
    *pior = s_raio_pior;
    *soma = s_raio_soma;
}

void Som_CameraDaVista(const float *vista, float *cam)
{
    for (int i = 0; i < 3; i++) cam[i] = -(vista[12] * vista[i * 4] + vista[13] * vista[i * 4 + 1] + vista[14] * vista[i * 4 + 2]);
}

int Som_PedirRaio(void)
{
    if (!s_livre || s_raios_quadro >= SOM_RAIOS_QUADRO) return 0;
    s_raios_quadro++;
    return 1;
}

int Som_Linha(const float *de, const float *ate)
{
    if (!s_livre) return -1;
    u32 t0 = cpu_ticks();
    int livre = s_livre(de, ate);
    unsigned d = (unsigned)(cpu_ticks() - t0);
    s_raios++;
    s_raio_soma += d;
    if (d > s_raio_pior) s_raio_pior = d;
    if (!livre) s_abafados++;
    return livre;
}

/* 1 raio do canal: o alvo do ganho (1 à vista, SOM_ABAFADO atrás da parede) */
static void Raio(int canal, const float *vista)
{
    float cam[3];
    Som_CameraDaVista(vista, cam);
    s_c3d[canal].alvo = Som_Linha(cam, s_c3d[canal].pos) == 0 ? SOM_ABAFADO : 1.0f;
}

void Som_VolumeGeral(int pct) { s_volume_geral = pct < 0 ? 0 : (pct > 100 ? 100 : pct); }

int Som_Tocar(int som, int volume)
{
    /* o som pedido audível não some pela escala (o volume 1 com o geral a 80% dava 0); o geral em 0 cala tudo */
    int v = volume * s_volume_geral / 100;
    volume = v == 0 && volume > 0 && s_volume_geral > 0 ? 1 : v;
    if (!s_pronto || som < 0 || som >= g_SonsCount || som >= SONS_MAX || !s_carregado[som]) return -1;
    int canal = audsrv_ch_play_adpcm(-1, &s_amostra[som]);
    if (canal == -AUDSRV_ERR_NO_MORE_CHANNELS && volume > 0) {
        /* EF5 (21/11): as 24 vozes ocupadas: o som novo toma a voz mais baixa, se ela for mais baixa que ele (a voz 0
         * fica fora, como na escolha do audsrv); o som de volume 0 nunca rouba */
        int alvo = -1, menor = volume;
        for (int k = 1; k < SOM3D_CANAIS; k++)
            if (s_vol_canal[k] < menor) {
                menor = s_vol_canal[k];
                alvo = k;
            }
        if (alvo > 0 && Spu2_TocarNaVoz(alvo, s_amostra[som].pitch, s_spu_ini[som])) {
            canal = alvo;
            s_roubos++;
        }
    }
    if (canal >= 0) audsrv_adpcm_set_volume_and_pan(canal, volume, 0);
    if (canal >= 0 && canal < SOM3D_CANAIS) {
        s_c3d[canal].som = 0;
        s_vol_canal[canal] = volume;
    }
    return canal;
}


void Som_NaVista(const float *vista, const float *pos, float *v)
{
    for (int e = 0; e < 3; e++) v[e] = pos[0] * vista[e] + pos[1] * vista[4 + e] + pos[2] * vista[8 + e] + vista[12 + e];
}

void Som_Volume3d(const float *vista, const float *pos, float alcance, int volume, float ganho, int *vol, int *pan)
{
    float v[3];
    Som_NaVista(vista, pos, v);
    Som3d_Conta(v, alcance, volume, vol, pan);
    *vol = (int)((float)*vol * ganho + 0.5f);
}

static void Aplicar3d(int canal, const float *vista)
{
    int vol, pan;
    Som_Volume3d(vista, s_c3d[canal].pos, s_c3d[canal].alcance, s_c3d[canal].volume, s_c3d[canal].ganho, &vol, &pan);
    audsrv_adpcm_set_volume_and_pan(canal, vol, pan);
    s_vol_canal[canal] = vol;
}

int Som_Tocar3d(int som, int volume, const float *pos, float alcance, const float *vista)
{
    /* o 1º raio antes de tocar (o som atrás da parede não começa alto): com parede e com a cópia abafada, toca a cópia
     * (DT-181; a cópia vale para o som inteiro, depois só o volume acompanha) */
    float alvo = 1.0f;
    if (Som_PedirRaio()) {
        float cam[3];
        Som_CameraDaVista(vista, cam);
        alvo = Som_Linha(cam, pos) == 0 ? SOM_ABAFADO : 1.0f;
    }
    int tocar = som;
    if (alvo < 1.0f && Som_Abafado(som) >= 0) {
        tocar = Som_Abafado(som);
        s_abafados_tocados++;
    }
    int canal = Som_Tocar(tocar, volume); /* (o volume geral já entra aqui) */
    if (canal < 0 || canal >= SOM3D_CANAIS) return canal;
    s_c3d[canal].som = tocar + 1;
    s_c3d[canal].volume = volume * s_volume_geral / 100;
    for (int e = 0; e < 3; e++) s_c3d[canal].pos[e] = pos[e];
    s_c3d[canal].alcance = alcance > 0.0f ? alcance : SOM3D_ALCANCE;
    s_c3d[canal].alvo = alvo;
    s_c3d[canal].ganho = s_c3d[canal].alvo;
    Aplicar3d(canal, vista);
    return canal;
}

void Som_Mover3d(int canal, const float *pos)
{
    if (canal < 0 || canal >= SOM3D_CANAIS || !s_c3d[canal].som) return;
    for (int e = 0; e < 3; e++) s_c3d[canal].pos[e] = pos[e];
}

void Som_Quadro3d(const float *vista)
{
    if (!s_pronto) return;
    for (int c = 0; c < SOM3D_CANAIS; c++) {
        if (!s_c3d[c].som) continue;
        if (!Som_Tocando(c, s_c3d[c].som - 1)) s_c3d[c].som = 0; /* acabou (ou o canal foi para outro som) */
    }
    /* os raios do quadro: até SOM_RAIOS_QUADRO canais, em rodízio (24 canais: cada um a cada 6 quadros, no pior caso);
     * o que sobrar do limite vai para os pontos de ambiente (Amb_Quadro, logo depois) */
    s_raios_quadro = 0;
    for (int k = 0; k < SOM3D_CANAIS; k++) {
        int c = (s_rodizio + k) % SOM3D_CANAIS;
        if (!s_c3d[c].som) continue;
        if (!Som_PedirRaio()) break;
        Raio(c, vista);
        s_rodizio = (c + 1) % SOM3D_CANAIS;
    }
    for (int c = 0; c < SOM3D_CANAIS; c++) {
        if (!s_c3d[c].som) continue;
        s_c3d[c].ganho += (s_c3d[c].alvo - s_c3d[c].ganho) * 0.25f;
        Aplicar3d(c, vista);
    }
}

int Som_Tocando(int canal, int som)
{
    if (!s_pronto || canal < 0 || som < 0 || som >= SONS_MAX) return 0;
    return audsrv_is_adpcm_playing(canal, &s_amostra[som]) == 1;
}

/* o formato do fluxo do audsrv (um só, dividido entre a música e o som dos vídeos): só troca quando muda */
static int s_fluxo_taxa, s_fluxo_canais;

int Som_FormatoFluxo(int taxa, int canais)
{
    if (!Som_Iniciar()) return 0;
    if (taxa == s_fluxo_taxa && canais == s_fluxo_canais) return 1;
    struct audsrv_fmt_t fmt = { .freq = taxa, .bits = 16, .channels = canais };
    if (audsrv_set_format(&fmt) != 0) {
        snprintf(s_motivo, sizeof s_motivo, "audsrv_set_format %d Hz, %d canais: %s", taxa, canais, audsrv_get_error_string());
        return 0;
    }
    s_fluxo_taxa = taxa;
    s_fluxo_canais = canais;
    return 1;
}

void Som_FluxoParado(void) { s_fluxo_taxa = s_fluxo_canais = 0; }

const char *Som_Erro(void) { return s_motivo[0] ? s_motivo : audsrv_get_error_string(); }

/* ------------------------------------------------------------------ SPU2CHEIO (item 48f) */

static int s_tv_canais[SOM3D_CANAIS + 1], s_tv_n, s_tv_repetidos, s_tv_recusa, s_tv_ligou, s_tv_roubo = -99, s_tv_som_roubo;

/* O audsrv escolhe o canal pelo estado das vozes no SPU2, que só muda de um quadro para o outro (no Play!, pedir várias
 * no mesmo instante devolve o mesmo canal): por isso o teste pede uma voz por quadro. */
int Som_TesteVozesComecar(void)
{
    if (!s_pronto || g_SonsCount == 0 || !s_carregado[0]) return -1;
    /* o reverb ligado no maior modo (o eco: a área de trabalho maior) enquanto as vozes tocam; volta como estava */
    s_tv_ligou = Reverb_Atual() == 0 && Reverb_Modo("eco", 50);
    s_tv_n = s_tv_repetidos = s_tv_recusa = 0;
    s_tv_roubo = -99;
    return 0;
}

void Som_TesteVozesPasso(void)
{
    if (s_tv_recusa && s_tv_roubo == -99) {
        /* EF5 (21/11): com as vozes cheias (todas no volume 0), um som no volume 1 rouba a mais baixa: o 2º som, se houver,
         * para conferir depois que a voz tocou a amostra nova */
        s_tv_som_roubo = g_SonsCount > 1 && s_carregado[1] ? 1 : 0;
        s_tv_roubo = Som_Tocar(s_tv_som_roubo, 1);
        return;
    }
    if (s_tv_recusa || s_tv_n > SOM3D_CANAIS) return; /* já acabaram os canais */
    int c = Som_Tocar(0, 0); /* no volume 0: o teste não faz barulho */
    if (c < 0) {
        s_tv_recusa = c;
        return;
    }
    for (int j = 0; j < s_tv_n; j++) s_tv_repetidos += s_tv_canais[j] == c;
    s_tv_canais[s_tv_n++] = c;
}

int Som_TesteVozes(char *msg, int max)
{
    if (!s_pronto || g_SonsCount == 0 || !s_carregado[0]) {
        snprintf(msg, (size_t)max, "sem sons carregados no SPU2");
        return -1;
    }
    /* o SPU2 liga a voz no ciclo seguinte ao pedido: aqui (uns quadros depois) todas têm de estar tocando, se o som
     * dura mais que isso */
    int tocando = 0, curto = (int)((long long)g_Sons[0].amostras * 60 / g_Sons[0].taxa) < 10, roubada = 0;
    for (int k = 0; k < s_tv_n; k++) {
        tocando += Som_Tocando(s_tv_canais[k], 0);
        roubada |= s_tv_canais[k] == s_tv_roubo && s_tv_som_roubo != 0; /* EF5: a voz roubada toca o som novo */
    }
    int reverb = Reverb_Atual();
    if (s_tv_ligou) Reverb_Modo("desligado", 0);
    /* a RAM de som: cada som entre 0x5010 e o começo da área do reverb, sem encostar no outro */
    int sons = 0, fora = 0, juntos = 0;
    unsigned topo = 0;
    for (int i = 0; i < g_SonsCount && i < SONS_MAX; i++) {
        if (!s_carregado[i]) continue;
        sons++;
        unsigned ini = s_spu_ini[i], fim = ini + (unsigned)(g_Sons[i].tamanho - 16);
        if (ini < 0x5010u || fim > (unsigned)REVERB_RAM_INICIO) fora++;
        if (fim > topo) topo = fim;
        for (int j = 0; j < i; j++) {
            if (!s_carregado[j]) continue;
            unsigned ij = s_spu_ini[j], fj = ij + (unsigned)(g_Sons[j].tamanho - 16);
            if (ini < fj && ij < fim) juntos++;
        }
    }
    /* EF5 (21/11): o roubo: a voz roubada (de 1 a 23) tocando a amostra do som novo (o audsrv confere pelo ENDX e pelo
     * começo da voz na RAM do SPU2; o som curto pode já ter acabado) */
    int roubo_ok = s_tv_roubo >= 1 && s_tv_roubo < SOM3D_CANAIS &&
                   (curto || audsrv_is_adpcm_playing(s_tv_roubo, &s_amostra[s_tv_som_roubo]) == 1);
    snprintf(msg, (size_t)max, "%d vozes de ADPCM juntas, uma por quadro (%d tocando no SPU2%s, %d canais repetidos), a %da recusada (%d)%s; o roubo: a voz %d com o som %d (%s); %d som(ns) de 0x5010 a 0x%X, abaixo do reverb (0x%X): %d fora, %d encostados",
             s_tv_n, tocando, curto ? ", o som e curto" : "", s_tv_repetidos, s_tv_n + 1, s_tv_recusa,
             s_tv_ligou ? " com o reverb eco ligado" : (reverb ? " com o reverb do jogo" : " (o reverb nao ligou)"), s_tv_roubo,
             s_tv_som_roubo, roubo_ok ? "tocando" : "NAO", sons, topo, (unsigned)REVERB_RAM_INICIO, fora, juntos);
    /* até 24 (algum som do próprio jogo pode estar num canal); pelo menos SOM_VOZES_MIN juntas */
    return s_tv_n >= SOM_VOZES_MIN && s_tv_n <= SOM3D_CANAIS && s_tv_repetidos == 0 && s_tv_recusa == -AUDSRV_ERR_NO_MORE_CHANNELS &&
           (curto || tocando == s_tv_n - roubada) && fora == 0 && juntos == 0 && roubo_ok;
}

/* ------------------------------------------------------------------ ABAFADOSOM (DT-181) */

static int Teste_Parede(const float *de, const float *ate) { (void)de; (void)ate; return 0; }
static int Teste_Livre(const float *de, const float *ate) { (void)de; (void)ate; return 1; }

int Som_TesteAbafado(char *msg, int max)
{
    int som = -1;
    for (int i = 0; s_pronto && i < g_SonsCount && i < SONS_MAX && som < 0; i++)
        if (s_carregado[i] && s_abafado[i] >= 0) som = i;
    if (som < 0) {
        snprintf(msg, (size_t)max, "nenhum som com a copia abafada (sonsAbafados no ps2projeto.json)");
        return -1;
    }
    static const float id[16] = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };
    const float pos[3] = { 0.0f, 0.0f, 5.0f };
    int (*antes)(const float *, const float *) = s_livre;
    int t0 = s_abafados_tocados;
    s_livre = Teste_Parede; /* a parede no meio: toca a cópia */
    s_raios_quadro = 0;
    int ca = Som_Tocar3d(som, 0, pos, 0.0f, id); /* volume 0: o teste não faz barulho */
    int ta = ca >= 0 && ca < SOM3D_CANAIS ? s_c3d[ca].som - 1 : -2;
    s_livre = Teste_Livre; /* à vista: o som de sempre */
    s_raios_quadro = 0;
    int cb = Som_Tocar3d(som, 0, pos, 0.0f, id);
    int tb = cb >= 0 && cb < SOM3D_CANAIS ? s_c3d[cb].som - 1 : -2;
    s_livre = antes;
    s_raios_quadro = 0;
    int tocadas = s_abafados_tocados - t0;
    snprintf(msg, (size_t)max, "'%s': atras da parede o canal %d tocou o som %d ('%s', a copia e %d), a vista o canal %d tocou %d; copias tocadas %d",
             g_Sons[som].nome, ca, ta, ta >= 0 && ta < g_SonsCount ? g_Sons[ta].nome : "?", s_abafado[som], cb, tb, tocadas);
    return ca >= 0 && cb >= 0 && ta == s_abafado[som] && tb == som && tocadas == 1;
}
