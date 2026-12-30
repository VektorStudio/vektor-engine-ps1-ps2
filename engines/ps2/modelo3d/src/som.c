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
#include "realismo_ps2.h"
#include "fps.h"
#include <math.h>

/* o libsd.irx e o audsrv.irx do ps2sdk (abertos), embutidos no ELF pelo bin2c (build/libsd_irx.c e build/audsrv_irx.c, gerados pelo Makefile):
 * o jogo não depende do LIBSD da ROM do console (a BIOS própria do Play! não tem) nem de arquivo de fora */
extern unsigned char libsd_irx[];
extern unsigned int size_libsd_irx;
extern unsigned char audsrv_irx[];
extern unsigned int size_audsrv_irx;

static audsrv_adpcm_t s_amostra[SONS_MAX];
static int s_carregado[SONS_MAX];
static unsigned s_spu_ini[SONS_MAX]; /* onde cada som ficou na RAM do SPU2 (a conta do audsrv: um atrás do outro) */
static unsigned s_spu_fim; /* F12: o fim do último som carregado */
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
        s_spu_fim = spu;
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

/* o índice da cópia abafada, ou -1 */
static int Som_Abafado(int som) { return som >= 0 && som < SONS_MAX && s_pronto ? s_abafado[som] : -1; }

static int s_volume_geral = 100;

/* os canais com posição (o audsrv tem 24 vozes de ADPCM) */
#define SOM3D_CANAIS 24
static struct {
    int som, volume;
    float pos[3], alcance;
    float ganho, alvo; /* a parede (item 52b): o ganho de agora e para onde ele vai */
    float dist;        /* DT-482: a distância do quadro anterior (< 0 = ainda não medida) */
    int tom, tom_ido;  /* DT-482: o tom com que tocou e o último mandado à voz pelo Doppler */
} s_c3d[SOM3D_CANAIS];
static int s_doppler; /* DT-482 (P28 do PS1): o Doppler dos sons com lugar, desligado por padrão */
static unsigned short s_geracao[SOM3D_CANAIS]; /* regra 84: soma a cada toque novo no canal (1..32767) */
static int s_vol_canal[SOM3D_CANAIS]; /* EF5 (21/11): o último volume posto em cada canal (o roubo leva o mais baixo) */
static int s_som_canal[SOM3D_CANAIS] = { -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1, -1 }; /* F12: o último som de cada canal */
static int s_roubos;                   /* quantas vozes já foram roubadas */

/* o raio do som atrás da parede (item 52b + oclusão gradual AbafaSom multi-parede) */
static int (*s_livre)(const float *de, const float *ate);
static float (*s_ganho_som)(const float *de, const float *ate, int *paredes);
static int s_rodizio, s_raios, s_abafados, s_raios_quadro;
static unsigned s_raio_pior;
static unsigned long long s_raio_soma;

void Som_Oclusor(int (*livre)(const float *de, const float *ate)) { s_livre = livre; }
void Som_OclusorGradual(float (*ganho_fn)(const float *de, const float *ate, int *paredes)) { s_ganho_som = ganho_fn; }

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
    if ((!s_livre && !s_ganho_som) || s_raios_quadro >= SOM_RAIOS_QUADRO) return 0;
    s_raios_quadro++;
    return 1;
}

float Som_OclusaoLinha(const float *de, const float *ate, int *paredes)
{
    if (paredes) *paredes = 0;
    if (!s_ganho_som && !s_livre) return 1.0f;
    u32 t0 = cpu_ticks();
    int p = 0;
    float g;
    if (s_ganho_som) {
        g = s_ganho_som(de, ate, &p);
    } else {
        int livre = s_livre(de, ate);
        g = livre ? 1.0f : SOM_ABAFADO;
        p = livre ? 0 : 1;
    }
    unsigned d = (unsigned)(cpu_ticks() - t0);
    if (g < VKT_SOM_GANHO_MIN) g = VKT_SOM_GANHO_MIN;
    if (g > 1.0f) g = 1.0f;
    s_raios++;
    s_raio_soma += d;
    if (d > s_raio_pior) s_raio_pior = d;
    if (g < 0.999f) s_abafados++;
    if (paredes) *paredes = p;
    return g;
}

int Som_Linha(const float *de, const float *ate)
{
    if (!s_livre && !s_ganho_som) return -1;
    int p = 0;
    float g = Som_OclusaoLinha(de, ate, &p);
    return g < 0.999f ? 0 : 1;
}

/* 1 raio do canal: o alvo do ganho contínuo (1.0 livre, ponderado por abafa_som / multi-parede) */
static void Raio(int canal, const float *vista)
{
    float cam[3];
    Som_CameraDaVista(vista, cam);
    int paredes = 0;
    s_c3d[canal].alvo = Som_OclusaoLinha(cam, s_c3d[canal].pos, &paredes);
}

void Som_VolumeGeral(int pct) { s_volume_geral = pct < 0 ? 0 : (pct > 100 ? 100 : pct); }

static int s_tom_extra; /* F7: o tom extra (centésimos de semitom) dos próximos toques */

void Som_TomExtra(int cents) { s_tom_extra = cents; }

/* VZ6 (28/11/2026): o tom de cada instância sorteado entre -1 e +1 semitom, em quartos (2^(k/48) para k de -4 a 4, em
 * Q12), pelo PITCH da voz logo depois do play (o audsrv manda ao IOP só a amostra; o tom é o do carregamento) */
static const int s_fator_tom[9] = { 3866, 3922, 3979, 4037, 4096, 4156, 4216, 4277, 4340 };
static unsigned s_semente_tom = 0x2545F491u;
static int s_variar_tom = 1;

void Som_VariarTom(int ligado) { s_variar_tom = ligado != 0; }

static int TomVariado(int base)
{
    if (!s_variar_tom) return base;
    s_semente_tom = s_semente_tom * 1664525u + 1013904223u;
    int t = (base * s_fator_tom[(s_semente_tom >> 16) % 9u] + 2048) >> 12;
    return t > 0x3FFF ? 0x3FFF : t;
}

/* F33 (04/12/2026): a prioridade do próximo Som_Tocar (SOM_PRIO_*: a interface 3, o jogador 2, os inimigos 1, o
 * ambiente 0); depois do toque volta à padrão */
static int s_prio_prox = SOM_PRIO_PADRAO;
static unsigned char s_prio_canal[SOM3D_CANAIS];

void Som_Prioridade(int prio) { s_prio_prox = prio < SOM_PRIO_AMBIENTE ? SOM_PRIO_AMBIENTE : (prio > SOM_PRIO_INTERFACE ? SOM_PRIO_INTERFACE : prio); }

int Som_EscolherRoubo(const int *vol, const unsigned char *prio, int n, int volume, int p)
{
    /* a voz tomável: de prioridade menor, ou igual e mais baixa que o som novo; entre elas, a de menor prioridade e,
     * empatando, a mais baixa */
    int alvo = -1;
    for (int k = 1; k < n; k++) {
        if (prio[k] > p || (prio[k] == p && vol[k] >= volume)) continue;
        if (alvo < 0 || prio[k] < prio[alvo] || (prio[k] == prio[alvo] && vol[k] < vol[alvo])) alvo = k;
    }
    return alvo;
}

int Som_TestePrioridade(char *msg, int max)
{
    /* 4 vozes (a 0 fica fora): a 1 interface baixa, a 2 inimigo alto, a 3 ambiente alto */
    const int vol[4] = { 0, 10, 100, 120 };
    const unsigned char pr[4] = { 0, SOM_PRIO_INTERFACE, SOM_PRIO_INIMIGO, SOM_PRIO_AMBIENTE };
    int jogador = Som_EscolherRoubo(vol, pr, 4, 50, SOM_PRIO_JOGADOR);     /* o ambiente vai primeiro, mesmo alto: 3 */
    int ambiente = Som_EscolherRoubo(vol, pr, 4, 110, SOM_PRIO_AMBIENTE);  /* ninguém abaixo e o 3 (120) não é mais baixo: -1 */
    int amb_alto = Som_EscolherRoubo(vol, pr, 4, 121, SOM_PRIO_AMBIENTE);  /* empate na prioridade, o 3 mais baixo: 3 */
    int interface = Som_EscolherRoubo(vol, pr, 4, 5, SOM_PRIO_INTERFACE);  /* o 3 (ambiente) antes do 1 (interface): 3 */
    const unsigned char so_ui[4] = { 0, SOM_PRIO_INTERFACE, SOM_PRIO_INTERFACE, SOM_PRIO_INTERFACE };
    int ui_cheia = Som_EscolherRoubo(vol, so_ui, 4, 50, SOM_PRIO_JOGADOR); /* tudo interface: o jogador não rouba: -1 */
    snprintf(msg, (size_t)max, "o jogador toma a voz %d (o ambiente), o ambiente %d e %d (mais alto), a interface %d, o jogador com tudo interface %d",
             jogador, ambiente, amb_alto, interface, ui_cheia);
    return jogador == 3 && ambiente == -1 && amb_alto == 3 && interface == 3 && ui_cheia == -1;
}

int Som_Tocar(int som, int volume)
{
    int prio = s_prio_prox; /* F33: vale só para este toque, mesmo recusado */
    s_prio_prox = SOM_PRIO_PADRAO;
    /* o som pedido audível não some pela escala (o volume 1 com o geral a 80% dava 0); o geral em 0 cala tudo */
    int v = volume * s_volume_geral / 100;
    volume = v == 0 && volume > 0 && s_volume_geral > 0 ? 1 : v;
    if (!s_pronto || som < 0 || som >= g_SonsCount || som >= SONS_MAX || !s_carregado[som]) return -1;
    int base = s_amostra[som].pitch;
    /* F7: 1 centésimo de semitom ≈ 1/1731; o tom vai à voz depois do play, como o do VZ6 */
    int tom = TomVariado(s_tom_extra ? base + base * s_tom_extra / 1731 : base);
    int canal = audsrv_ch_play_adpcm(-1, &s_amostra[som]);
    if (canal >= 0 && tom != base) Spu2_TomDaVoz(canal, tom);
    if (canal >= 0 && canal < SOM3D_CANAIS) {
        s_c3d[canal].tom = s_c3d[canal].tom_ido = tom;
        s_c3d[canal].dist = -1.0f;
    }
    if (canal == -AUDSRV_ERR_NO_MORE_CHANNELS && volume > 0) {
        /* EF5 (21/11) e F33 (04/12): as 24 vozes ocupadas: o som novo toma a voz de menor prioridade e, nela, a mais
         * baixa (a voz 0 fica fora, como na escolha do audsrv); o som de volume 0 nunca rouba */
        int alvo = Som_EscolherRoubo(s_vol_canal, s_prio_canal, SOM3D_CANAIS, volume, prio);
        if (alvo > 0 && Spu2_TocarNaVoz(alvo, tom, s_spu_ini[som])) {
            canal = alvo;
            s_roubos++;
        }
    }
    if (canal >= 0) audsrv_adpcm_set_volume_and_pan(canal, volume, 0);
    if (canal >= 0 && canal < SOM3D_CANAIS) {
        s_geracao[canal] = (unsigned short)((s_geracao[canal] + 1) & 0x7FFF);
        if (!s_geracao[canal]) s_geracao[canal] = 1;
        s_c3d[canal].som = 0;
        s_vol_canal[canal] = volume;
        s_prio_canal[canal] = (unsigned char)prio;
        s_som_canal[canal] = som;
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

/* DT-482: o Doppler (a conta do P28 do PS1, Sound_DopplerQ12): o fator 1 + v/343 (v = a distância que encurtou por
 * segundo, chegando é positivo), entre 0,8 e 1,25 */
float Som_DopplerFator(float v)
{
    float f = 1.0f + v * (1.0f / 343.0f);
    return f < 0.8f ? 0.8f : (f > 1.25f ? 1.25f : f);
}

void Som_Doppler(int ligar) { s_doppler = ligar != 0; }

/* a cada quadro, a distância de agora contra a do quadro anterior (pelo tempo do último quadro); o tom só vai à voz
 * quando muda mais de 1/256 (o pedido ao IOP custa) */
static void Doppler(int c, const float *vista)
{
    float v[3];
    Som_NaVista(vista, s_c3d[c].pos, v);
    float d = sqrtf(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]);
    int us;
    Fps_Medida(0, 0, &us);
    float dt = us > 1000 && us < 200000 ? (float)us * 1e-6f : 1.0f / 60.0f;
    if (s_c3d[c].dist >= 0.0f && s_c3d[c].tom > 0) {
        int tom = (int)((float)s_c3d[c].tom * Som_DopplerFator((s_c3d[c].dist - d) / dt) + 0.5f);
        tom = tom > 0x3FFF ? 0x3FFF : tom;
        int dif = tom - s_c3d[c].tom_ido;
        if ((dif < 0 ? -dif : dif) * 256 > s_c3d[c].tom && Spu2_TomDaVoz(c, tom)) s_c3d[c].tom_ido = tom;
    }
    s_c3d[c].dist = d;
}

/* DOPPLERTEST (DT-482): a conta (parado 1,0; chegando a 34,3 m/s 1,1; indo embora 0,9; os limites 0,8 e 1,25) e, com
 * som no projeto, o som 0 a 10 m que chega 0,5 m num quadro: o tom lido de volta da voz sobe; e se afastando, desce */
int Som_TesteDoppler(char *msg, int max)
{
    float f0 = Som_DopplerFator(0.0f), f1 = Som_DopplerFator(34.3f), f2 = Som_DopplerFator(-34.3f);
    float f3 = Som_DopplerFator(500.0f), f4 = Som_DopplerFator(-500.0f);
    int conta = f0 == 1.0f && f1 > 1.099f && f1 < 1.101f && f2 > 0.899f && f2 < 0.901f && f3 == 1.25f && f4 == 0.8f;
    if (!s_pronto || g_SonsCount <= 0 || !s_carregado[0]) {
        snprintf(msg, (size_t)max, "a conta: parado %.3f, chegando %.3f, indo %.3f, limites %.2f e %.2f; sem som no projeto, sem a voz",
                 (double)f0, (double)f1, (double)f2, (double)f3, (double)f4);
        return conta;
    }
    static const float vista[16] = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };
    int variar = s_variar_tom, ligado = s_doppler;
    s_variar_tom = 0;
    s_doppler = 1;
    float p[3] = { 0, 0, 10 };
    int c = Som_Tocar3d(0, 1, p, 50.0f, vista), base = -1, perto = -1, longe = -1;
    if (c >= 0 && c < SOM3D_CANAIS) {
        base = s_c3d[c].tom;
        Doppler(c, vista); /* a 1ª distância */
        s_c3d[c].pos[2] = 9.5f;
        Doppler(c, vista);
        perto = Spu2_LerTom(c);
        s_c3d[c].pos[2] = 10.5f;
        Doppler(c, vista);
        longe = Spu2_LerTom(c);
        audsrv_adpcm_set_volume_and_pan(c, 0, 0);
        s_c3d[c].som = 0;
    }
    s_variar_tom = variar;
    s_doppler = ligado;
    snprintf(msg, (size_t)max, "a conta: parado %.3f, chegando %.3f, indo %.3f, limites %.2f e %.2f; o som 0 no canal %d: o tom %d, chegando %d, "
             "indo embora %d", (double)f0, (double)f1, (double)f2, (double)f3, (double)f4, c, base, perto, longe);
    return conta && c >= 0 && perto > base && longe < base;
}

int Som_Tocar3d(int som, int volume, const float *pos, float alcance, const float *vista)
{
    /* o 1º raio antes de tocar (o som atrás da parede não começa alto): com parede e com a cópia abafada, toca a cópia
     * (DT-181; a cópia vale para o som inteiro, depois só o volume acompanha) */
    float alvo = 1.0f;
    if (Som_PedirRaio()) {
        float cam[3];
        int paredes = 0;
        Som_CameraDaVista(vista, cam);
        alvo = Som_OclusaoLinha(cam, pos, &paredes);
    }
    int tocar = som;
    if (alvo <= 0.75f && Som_Abafado(som) >= 0) {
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

int Som_Identidade(int canal)
{
    return canal < 0 || canal >= SOM3D_CANAIS ? -1 : canal + SOM3D_CANAIS * s_geracao[canal];
}

int Som_CanalDe(int id)
{
    if (id < SOM3D_CANAIS) return -1;
    int c = id % SOM3D_CANAIS;
    return id / SOM3D_CANAIS == s_geracao[c] ? c : -1;
}

void Som_Mover3d(int canal, const float *pos)
{
    if (canal < 0 || canal >= SOM3D_CANAIS || !s_c3d[canal].som) return;
    for (int e = 0; e < 3; e++) s_c3d[canal].pos[e] = pos[e];
}

static const float *s_ult_vista; /* F7: a vista do último quadro (o Som_Tocar3dAqui usa) */

int Som_Tocar3dAqui(int som, int volume, const float *pos)
{
    static const float identidade[16] = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };
    return Som_Tocar3d(som, volume, pos, SOM3D_ALCANCE, s_ult_vista ? s_ult_vista : identidade);
}

void Som_Quadro3d(const float *vista)
{
    s_ult_vista = vista;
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
        if (s_doppler) Doppler(c, vista);
    }
}

/* F12: as vozes tocando agora (uma consulta ao audsrv por canal: só para o monitor, de tempos em tempos) e os bytes dos
 * sons na RAM do SPU2 (do 0x5010 ao fim do último) e o espaço deles (até a área do reverb) */
int Som_VozesAtivas(void)
{
    int n = 0;
    if (!s_pronto) return 0;
    for (int k = 0; k < SOM3D_CANAIS; k++) n += s_som_canal[k] >= 0 && Som_Tocando(k, s_som_canal[k]);
    return n;
}

void Som_Ram(unsigned *usada, unsigned *total)
{
    *usada = s_spu_fim > 0x5010u ? s_spu_fim - 0x5010u : 0u;
    *total = (unsigned)REVERB_RAM_INICIO - 0x5010u;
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
    /* VZ6: o PITCH lido de volta de cada voz do som 0 (menos a roubada): todos entre -1 e +1 semitom do tom do som, com
     * pelo menos 3 tons diferentes nas vozes */
    int base = s_amostra[0].pitch, lo = (base * s_fator_tom[0]) >> 12, hi = (base * s_fator_tom[8] + 4095) >> 12;
    int lidos = 0, fora_tom = 0, difs = 0, tmin = 0x7FFF, tmax = -1, vistos[SOM3D_CANAIS + 1];
    for (int k = 0; k < s_tv_n; k++) {
        if (s_tv_canais[k] == s_tv_roubo) continue;
        int t = Spu2_LerTom(s_tv_canais[k]);
        if (t < 0) continue;
        lidos++;
        fora_tom += t < lo || t > hi;
        tmin = t < tmin ? t : tmin;
        tmax = t > tmax ? t : tmax;
        int novo = 1;
        for (int j = 0; j < difs; j++) novo &= vistos[j] != t;
        if (novo) vistos[difs++] = t;
    }
    int tom_ok = !s_variar_tom || (lidos >= SOM_VOZES_MIN - 1 && fora_tom == 0 && difs >= 3);
    snprintf(msg, (size_t)max, "%d vozes de ADPCM juntas, uma por quadro (%d tocando no SPU2%s, %d canais repetidos), a %da recusada (%d)%s; o roubo: a voz %d com o som %d (%s); %d som(ns) de 0x5010 a 0x%X, abaixo do reverb (0x%X): %d fora, %d encostados; o tom: %d vozes lidas de %d a %d (o som %d, de %d a %d com +-1 semitom), %d fora, %d tons diferentes",
             s_tv_n, tocando, curto ? ", o som e curto" : "", s_tv_repetidos, s_tv_n + 1, s_tv_recusa,
             s_tv_ligou ? " com o reverb eco ligado" : (reverb ? " com o reverb do jogo" : " (o reverb nao ligou)"), s_tv_roubo,
             s_tv_som_roubo, roubo_ok ? "tocando" : "NAO", sons, topo, (unsigned)REVERB_RAM_INICIO, fora, juntos,
             lidos, tmin, tmax, base, lo, hi, fora_tom, difs);
    /* até 24 (algum som do próprio jogo pode estar num canal); pelo menos SOM_VOZES_MIN juntas */
    return s_tv_n >= SOM_VOZES_MIN && s_tv_n <= SOM3D_CANAIS && s_tv_repetidos == 0 && s_tv_recusa == -AUDSRV_ERR_NO_MORE_CHANNELS &&
           (curto || tocando == s_tv_n - roubada) && fora == 0 && juntos == 0 && roubo_ok && tom_ok;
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
    float (*antes_g)(const float *, const float *, int *) = s_ganho_som;
    int t0 = s_abafados_tocados;
    s_ganho_som = 0; /* usa o oclusor binário de teste */
    s_livre = Teste_Parede; /* a parede no meio: toca a cópia */
    s_raios_quadro = 0;
    int ca = Som_Tocar3d(som, 0, pos, 0.0f, id); /* volume 0: o teste não faz barulho */
    int ta = ca >= 0 && ca < SOM3D_CANAIS ? s_c3d[ca].som - 1 : -2;
    s_livre = Teste_Livre; /* à vista: o som de sempre */
    s_raios_quadro = 0;
    int cb = Som_Tocar3d(som, 0, pos, 0.0f, id);
    int tb = cb >= 0 && cb < SOM3D_CANAIS ? s_c3d[cb].som - 1 : -2;
    s_livre = antes;
    s_ganho_som = antes_g;
    s_raios_quadro = 0;
    int tocadas = s_abafados_tocados - t0;
    snprintf(msg, (size_t)max, "'%s': atras da parede o canal %d tocou o som %d ('%s', a copia e %d), a vista o canal %d tocou %d; copias tocadas %d",
             g_Sons[som].nome, ca, ta, ta >= 0 && ta < g_SonsCount ? g_Sons[ta].nome : "?", s_abafado[som], cb, tb, tocadas);
    return ca >= 0 && cb >= 0 && ta == s_abafado[som] && tb == som && tocadas == 1;
}

int Som_TesteOclusaoReal(char *msg, int max)
{
    const float de[3] = { 0.0f, 1.0f, 0.0f };
    const float ate[3] = { 0.0f, 1.0f, 10.0f };
    const float mn1[3] = { -1.0f, 0.0f, 2.0f }, mx1[3] = { 1.0f, 3.0f, 2.4f };
    const float mn2[3] = { -1.0f, 0.0f, 6.0f }, mx2[3] = { 1.0f, 3.0f, 6.4f };
    int p0 = -1, p1 = -1, p2 = -1, pt = -1, pa = -1;
    Vkt_SomLimpar();
    float g0 = Vkt_SomAvaliarLinha(de, ate, &p0);
    int c1 = Vkt_SomRegistrarCaixa(mn1, mx1, 0.35f, 1u); /* madeira/vidro */
    float g1 = Vkt_SomAvaliarLinha(de, ate, &p1);
    int c2 = Vkt_SomRegistrarCaixa(mn2, mx2, 0.60f, 2u); /* parede concreto */
    float g2 = Vkt_SomAvaliarLinha(de, ate, &p2);
    Vkt_SomCaixaAtiva(c1, 0); /* porta aberta */
    float ga = Vkt_SomAvaliarLinha(de, ate, &pa);
    Vkt_SomLimpar();
    Vkt_SomRegistrarTransparente(mn1, mx1);
    int transp = Vkt_SomCaixaTransparente(mn1, mx1);
    float gt = Vkt_SomAvaliarLinha(de, ate, &pt);
    Vkt_SomLimpar();
    int ok = c1 >= 0 && c2 >= 0 &&
             p0 == 0 && g0 > 0.99f &&
             p1 == 1 && g1 > 0.63f && g1 < 0.67f &&
             p2 == 2 && g2 > 0.24f && g2 < 0.28f &&
             pa == 1 && ga > 0.38f && ga < 0.42f &&
             transp == 1 && pt == 0 && gt > 0.99f;
    snprintf(msg, (size_t)max,
             "livre=%.2f(%dp) madeira=%.2f(%dp) 2paredes=%.2f(%dp) porta_aberta=%.2f(%dp) transp=%d(%.2f)",
             (double)g0, p0, (double)g1, p1, (double)g2, p2, (double)ga, pa, transp, (double)gt);
    return ok;
}
