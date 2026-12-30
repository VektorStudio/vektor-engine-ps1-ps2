/*
 * Bancada de diagnóstico do PS2 (P77): o programa (BANCADA.ELF). A tela em pt-BR com a fonte da engine (texto.c), o menu
 * dos modos (Rápido, Checkup geral, Geral + deriva, Escolher), a fila de sondas com o tempo restante (CÍRCULO pula a
 * sonda; SELECT cancela salvando o que já foi medido), as perguntas ao técnico, o laudo do P75 e o relatório do P78.
 *
 * Build de teste (make BANCADA_TESTE=1): o roteiro do gate aperta os botões sozinho: os autotestes, uma sessão Rápida
 * salva nos dois destinos e uma sessão Geral cancelada no meio (o parcial salvo e o comparativo da 2ª sessão).
 */
#include "bancada.h"
#include "controle.h"
#include "texto.h"
#include "usb.h"
#include "disco.h"
#include "gs_leitor.h"

#include <stdio.h>
#include <stdarg.h>
#include <string.h>
#include <math.h>
#include <kernel.h>
#include <sifrpc.h>
#include <loadfile.h>
#include <iopcontrol.h>
#include <sbv_patches.h>
#include <libpad.h>
#include <libmc.h>
#include <libcdvd.h>
#include <dma.h>
#include <graph.h>
#include <gs_privileged.h> /* DT-495: o DISPLAY do 480p */
#include <draw.h>
#include <draw2d.h>
#include <elf-loader.h>
#include <gs_psm.h>
#include <timer.h>
#include <osd_config.h>

#define TELA_L 640
#define TELA_A 448

BancadaFila g_Fila;
ControleEstado g_Controle;

/* ------------------------------------------------------------------ registro */

void Bancada_Log(const char *fmt, ...)
{
    char linha[512];
    va_list ap;
    va_start(ap, fmt);
    int pos = 0;
    linha[0] = 0;
    bancada_texto_anexarv(linha, sizeof linha, &pos, fmt, ap);
    va_end(ap);
    printf("%s\n", linha);
}

/* a VRAM ocupada (o texto.c avisa a da fonte); o teste do GS só mexe do maior fim para a frente */
static u32 s_vram_fim;
static u32 s_fonte_ini;
int Doutor_Vram(const char *qual, int endereco, int palavras)
{
    if (strcmp(qual, "fonte") == 0 && endereco >= 0) s_fonte_ini = (u32)endereco;
    if (endereco >= 0 && (u32)(endereco + palavras) > s_vram_fim) s_vram_fim = (u32)(endereco + palavras);
    return 1;
}

/* TELATEST: as páginas da VRAM com a fonte e a paleta, copiadas no começo (pelo leitor do GS) e comparadas no fim: nenhuma
 * sonda pode escrever nelas (o defeito das letras virando blocos, 13/11) */
#define TELA_PAGINAS 16
static u32 s_tela_copia[TELA_PAGINAS][2048] __attribute__((aligned(64)));
static u32 s_tela_volta[2048] __attribute__((aligned(64)));
static int s_tela_p0, s_tela_n;
static void TelaCopiar(void)
{
    s_tela_p0 = (int)(s_fonte_ini / 2048u);
    s_tela_n = (int)((s_vram_fim + 2047u) / 2048u) - s_tela_p0;
    if (s_tela_n > TELA_PAGINAS) s_tela_n = TELA_PAGINAS;
    for (int k = 0; k < s_tela_n; k++) GsLer_Area(s_tela_copia[k], (u32)(s_tela_p0 + k) * 32u, 64, GS_PSM_32, 0, 0, 64, 32);
}
static int TelaConferir(void)
{
    int ruins = 0;
    for (int k = 0; k < s_tela_n; k++) {
        GsLer_Area(s_tela_volta, (u32)(s_tela_p0 + k) * 32u, 64, GS_PSM_32, 0, 0, 64, 32);
        if (memcmp(s_tela_volta, s_tela_copia[k], sizeof s_tela_volta) != 0) ruins++;
    }
    Bancada_Log("PS2ENGINE:BANCADA TELATEST %s %d pagina(s) da fonte e da paleta (de %d), %d mudada(s) depois das sondas", ruins || !s_tela_n ? "FAIL" : "OK",
                s_tela_n, s_tela_p0, ruins);
    return ruins == 0 && s_tela_n > 0; /* BM2: sem página copiada não há o que conferir (o log já diz FAIL) */
}

/* ------------------------------------------------------------------ nomes */

const char *Bancada_NomeSonda(int s)
{
    static const char *const n[SONDAS] = { "Identificação", "Controle e vibração", "Cartão de memória", "RDRAM (32 MB)", "Scratchpad (16 KB)",
                                           "VU0/VU1 e FPU", "Memória de vídeo (GS)", "Leitor (CD/DVD)", "Estabilidade sob carga", "Expansão (DEV9/USB)",
                                           "SIF e relógios", "Vídeo (guiado)", "Varredura do disco", "RAM do IOP (2 MB)", "Som (SPU2)",
                                           "Cartão inteiro (só leitura)", "Rede (o chip e o link)",
                                           "Infravermelho (controle remoto)", "Portas USB (uma de cada vez)", "Bandeja (FAT)" };
    return s >= 0 && s < SONDAS ? n[s] : "?";
}

const char *Bancada_NomeModo(int m)
{
    static const char *const n[MODOS] = { "Rápido", "Checkup geral", "Geral + deriva térmica", "Varredura completa do disco", "Escolher" };
    return m >= 0 && m < MODOS ? n[m] : "?";
}

const char *Bancada_NomeOrigem(int o)
{
    static const char *const n[] = { "desconhecida", "pendrive (mass:)", "HD interno", "rede (SMB)", "disco (cdrom0:)", "cartão de memória", "PC (host:)" };
    return o >= 0 && o <= ORIGEM_HOST ? n[o] : "?";
}

const char *Bancada_NomeEstado(int e)
{
    static const char *const n[] = { "-", "na fila", "rodando", "feita", "pulada", "cancelada", "ainda não disponível", "não medida (fora deste modo)",
                                     "não se aplica a este console" };
    return e >= 0 && e <= SONDA_NAO_SE_APLICA ? n[e] : "?";
}

/* as sondas que esta versão já faz */
static int Disponivel(int s) { return s >= 0 && s < SONDAS; }
/* as que o modo Rápido faz (as outras só no Geral e no Escolher) */
static int NoRapido(int s) { return s <= SONDA_SCRATCH || s == SONDA_GS || s == SONDA_LEITOR || s == SONDA_IOPRAM; }

/* a duração estimada de cada sonda em ms (Rápido, Geral): a tabela de partida, trocada pela média das sessões já gravadas
 * neste pendrive/cartão (BANCADA/DURACOES.CSV, lido no começo) */
static u32 s_dur_r[SONDAS], s_dur_g[SONDAS];
static u32 Estimado(int s, int modo)
{
    /* IDENT, CONTROLE, CARTAO, RDRAM, SCRATCH, VU, GS, LEITOR, CARGA, EXPANSAO, SIF, VIDEO */
    /* o Rápido (BC9) testa as memórias inteiras e o leitor nas 3 zonas com 3 passadas, como o Geral */
    /* a varredura (BC10): a de partida é 25 min (um DVD de uma camada; o tempo real fica no DURACOES.CSV) */
    /* ... VARREDURA, IOPRAM (BC18), SOM (BC17: a memória e as duas perguntas) */
    static const u32 r[SONDAS] = { 2800, 4000, 2500, 25000, 50, 0, 8000, 60000, 0, 0, 0, 0, 1500000, 1500, 0, 0, 0, 0, 0, 0 },
                     g[SONDAS] = { 2800, 15000, 2500, 25000, 50, 2000, 8000, 60000, 305000, 3000, 14000, 20000, 1500000, 1500, 8000, 30000, 10000, 8000, 20000,
                                   15000 };
    if (modo == MODO_RAPIDO) return s_dur_r[s] ? s_dur_r[s] : r[s];
    return s_dur_g[s] ? s_dur_g[s] : g[s];
}

/* ------------------------------------------------------------------ GS e desenho */

static framebuffer_t s_frame;
static zbuffer_t s_z;
static int s_telas[2], s_mostrando;
static u32 s_anim; /* quadros mostrados: o relógio da animação do modelinho */
static qword_t s_pac[24576] __attribute__((aligned(64)));
static qword_t *s_q;

/* as esperas do GIF e do FINISH do GS com prazo (a regra: toda espera de hardware tem limite; o dma_wait_fast e o
 * draw_wait_finish do ps2sdk esperam para sempre: o baixo 8 da revisão final). O dma_channel_wait conta voltas do laço:
 * 20 milhões são bem mais que o maior pacote da bancada, e o FINISH tem 200 ms (um quadro leva 16,7 ms) */
void Bancada_EsperarGif(void)
{
    if (dma_channel_wait(DMA_CHANNEL_GIF, 20000000) < 0) Bancada_Log("PS2ENGINE:BANCADA AVISO o canal do GIF nao terminou no prazo");
}

static void EsperarFinish(void)
{
    volatile u64 *csr = (volatile u64 *)0x12001000;
    u32 t0 = Bancada_Ciclos();
    while (!(*csr & 2)) {
        if (Bancada_Ciclos() - t0 > 200u * BANCADA_CICLOS_POR_MS) {
            Bancada_Log("PS2ENGINE:BANCADA AVISO o FINISH do GS nao chegou em 200 ms");
            break;
        }
    }
    *csr = 2; /* escrever 1 no bit FINISH limpa só esse aviso (GS User's Manual, o CSR) */
}

static void IniciarGs(void)
{
    s_frame.width = TELA_L;
    s_frame.height = TELA_A;
    s_frame.mask = 0;
    s_frame.psm = GS_PSM_32;
    s_telas[0] = graph_vram_allocate(TELA_L, TELA_A, GS_PSM_32, GRAPH_ALIGN_PAGE);
    s_telas[1] = graph_vram_allocate(TELA_L, TELA_A, GS_PSM_32, GRAPH_ALIGN_PAGE);
    s_frame.address = (unsigned)s_telas[1];
    s_mostrando = 0;
    /* um zbuffer próprio, que nunca é escrito (máscara 1): o texto.c liga o teste de profundidade (sempre passa) e, com o
     * zbuffer desligado, ele ficava no endereço 0, em cima da tela 1, e o GS do PCSX2 travava depois de 3 quadros */
    s_z.enable = DRAW_ENABLE;
    s_z.mask = 1;
    s_z.method = ZTEST_METHOD_ALLPASS;
    s_z.zsm = GS_ZBUF_32;
    s_z.address = graph_vram_allocate(TELA_L, TELA_A, GS_PSM_32, GRAPH_ALIGN_PAGE);
    Doutor_Vram("zbuffer", (int)s_z.address, graph_vram_size(TELA_L, TELA_A, GS_PSM_32, GRAPH_ALIGN_PAGE));
    Doutor_Vram("telas", s_telas[0], graph_vram_size(TELA_L, TELA_A, GS_PSM_32, GRAPH_ALIGN_PAGE));
    Doutor_Vram("telas", s_telas[1], graph_vram_size(TELA_L, TELA_A, GS_PSM_32, GRAPH_ALIGN_PAGE));
    graph_initialize(s_telas[0], TELA_L, TELA_A, GS_PSM_32, 0, 0);
    static qword_t ini[40] __attribute__((aligned(64)));
    qword_t *q = ini;
    q = draw_setup_environment(q, 0, &s_frame, &s_z);
    q = draw_primitive_xyoffset(q, 0, 2048 - TELA_L / 2, 2048 - TELA_A / 2);
    q = draw_finish(q);
    dma_channel_send_normal(DMA_CHANNEL_GIF, ini, q - ini, 0, 0);
    Bancada_EsperarGif();
}

/* ------------------------------------------------------------------ o modo de vídeo (BC16)
 * A bancada abre sempre no entrelaçado da região do console (480i no NTSC, 576i no PAL: o padrão do graph_initialize do
 * libgraph, o que a TV de tubo e o cabo composto mostram). O 480p (sem entrelaçar, só pelo cabo componente) é para o
 * conversor PS2→HDMI e as TVs que não aceitam 480i. L2 + R2 troca o modo em qualquer tela fora da fila de sondas (de olhos
 * fechados, com a tela preta); o modo novo só fica se o técnico apertar X em 15 s; senão, volta sozinho ao anterior (uma
 * tela preta nunca prende ninguém). Nada é gravado: no próximo boot é o entrelaçado de novo. Os registradores são os do
 * próprio libgraph (os mesmos do graph_initialize), como no Video480p da engine. */
#define VIDEO_CONF_MS 15000u
static int s_video_progressivo, s_video_anterior, s_video_conf, s_video_rgb;
static u64 s_video_t0;

static void VideoMostrar(void)
{
    /* no entrelaçado a TV recebe a tela com o filtro anti-tremor; no 480p, a tela inteira, sem filtro */
    if (s_video_progressivo) graph_set_framebuffer(0, s_telas[s_mostrando], TELA_L, GS_PSM_32, 0, 0);
    else graph_set_framebuffer_filtered(s_telas[s_mostrando], TELA_L, GS_PSM_32, 0, 0);
}

static const char *VideoNome(int progressivo)
{
    if (progressivo) return "480p (componente, para o conversor HDMI)";
    return graph_get_region() == GRAPH_MODE_PAL ? "576i PAL (TV de tubo)" : "480i NTSC (TV de tubo)";
}

static void VideoModo(int progressivo)
{
    if (progressivo) graph_set_mode(GRAPH_MODE_NONINTERLACED, GRAPH_MODE_HDTV_480P, GRAPH_MODE_FRAME, GRAPH_DISABLE);
    else graph_set_mode(GRAPH_MODE_INTERLACED, graph_get_region(), GRAPH_MODE_FIELD, GRAPH_ENABLE);
    graph_set_screen(0, 0, TELA_L, TELA_A);
    if (progressivo) {
        /* DT-495 (03/12): o 480p do libgraph tem 1440 de largura; 1280 (2 x 640) centrado, como o prds_tela.c (18/11) */
        *GS_REG_DISPLAY1 = GS_SET_DISPLAY(232 + 80, 35, 1, 0, 1280 - 1, TELA_A - 1);
        *GS_REG_DISPLAY2 = GS_SET_DISPLAY(232 + 80, 35, 1, 0, 1280 - 1, TELA_A - 1);
    }
    s_video_progressivo = progressivo;
    VideoMostrar();
    Bancada_Log("PS2ENGINE:BANCADA VIDEOMODO %s", VideoNome(progressivo));
}

/* os ms desde a troca (o relógio de 64 bits do kernel: o Count de 32 bits dá a volta em 14,56 s, antes dos 15 s) */
static u32 VideoMs(void)
{
    u64 t = GetTimerSystemTime();
    return t >= s_video_t0 ? (u32)((t - s_video_t0) * 2u / BANCADA_CICLOS_POR_MS) : VIDEO_CONF_MS;
}

/* a saída de vídeo da configuração do console (só lida da RAM do kernel: GetOsdConfigParam; nunca gravada). O conversor
 * PS2→HDMI pelo cabo componente precisa dela em "Y Cb/Pb Cr/Pr"; em RGB a imagem sai verde ou preta */
static int VideoSaidaRgb(void)
{
    ConfigParam c;
    memset(&c, 0, sizeof c);
    GetOsdConfigParam(&c);
    return c.videoOutput == VIDEO_OUTPUT_RGB;
}

int Bancada_VideoSaidaRgb(void) { return s_video_rgb; }
int Bancada_VideoProgressivo(void) { return s_video_progressivo; }

static void QuadroComecar(int r, int g, int b)
{
    s_q = s_pac;
    s_frame.address = (unsigned)s_telas[1 - s_mostrando];
    s_q = draw_framebuffer(s_q, 0, &s_frame);
    s_q = draw_clear(s_q, 0, 2048.0f - TELA_L / 2, 2048.0f - TELA_A / 2, TELA_L, TELA_A, r, g, b);
}

/* a espera do retraço com prazo (a regra do projeto: toda espera de hardware tem limite): o bit 3 do CSR (VSINT) liga no
 * começo do retraço vertical e é limpo escrevendo 1 nele (GS User's Manual, o CSR); 40 ms no máximo */
static void EsperarVsync(void)
{
    volatile u64 *csr = (volatile u64 *)0x12001000;
    *csr = 8;
    u32 t0 = Bancada_Ciclos();
    while (!(*csr & 8))
        if (Bancada_Ciclos() - t0 > 40u * BANCADA_CICLOS_POR_MS) return;
}

static void QuadroFim(void)
{
    s_q = draw_finish(s_q);
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, s_pac, s_q - s_pac, 0, 0);
    EsperarFinish();
    EsperarVsync();
    s_mostrando = 1 - s_mostrando;
    VideoMostrar();
    s_anim++;
}

/* uma linha (ou várias, com \n) na posição x, y da tela; devolve o y da linha seguinte */
static int Escrever(int x, int y, int r, int g, int b, const char *fmt, ...) __attribute__((format(printf, 6, 7)));
static int Escrever(int x, int y, int r, int g, int b, const char *fmt, ...)
{
    char t[640];
    va_list ap;
    va_start(ap, fmt);
    int pos = 0;
    t[0] = 0;
    bancada_texto_anexarv(t, sizeof t, &pos, fmt, ap);
    va_end(ap);
    if (s_q - s_pac + TEXTO_QWORDS(pos) < (int)(sizeof s_pac / sizeof s_pac[0]) - 64) s_q = Texto_Desenhar(s_q, x, y, t, r, g, b);
    int linhas = 1;
    for (int i = 0; t[i]; i++)
        if (t[i] == '\n') linhas++;
    return y + linhas * g_FonteLinha;
}

#define BRANCO 128, 128, 128
#define CINZA 80, 80, 80
#define VERDE 40, 150, 60
#define AMARELO 160, 140, 30
#define VERMELHO 170, 40, 40
#define SUAVE 96, 104, 120
#define DESTAQUE 168, 150, 60

/* ------------------------------------------------------------------ o visual (só desenho no quadro)
 * Tudo aqui são retângulos cheios e texto desenhados na tela que está sendo montada (as duas telas do começo da VRAM):
 * nenhuma textura nova, nenhum registrador além dos testes de pixel do próprio desenho, nenhuma espera a mais. A VRAM
 * testada pelo GS (as páginas depois da reserva) e a fonte conferida pelo TELATEST não são tocadas. */

#define FUNDO 10, 14, 24
#define CAB_A 56          /* altura da faixa de cima */
#define ROD_Y 404         /* começo da faixa de baixo (abaixo dela ficam ~44 linhas: a margem da TV) */
#define MARGEM 32

/* um retângulo cheio em pixels da tela (o libdraw recebe as coordenadas a partir do centro, como o texto.c); o texto
 * deixa o teste de profundidade em "maior ou igual" com o zbuffer nunca escrito, então cada retângulo põe o "sempre passa" */
static void Retangulo(int x, int y, int w, int h, int r, int g, int b)
{
    if (s_q - s_pac > (int)(sizeof s_pac / sizeof s_pac[0]) - 64 || w <= 0 || h <= 0) return;
    atest_t at = { .enable = DRAW_DISABLE, .method = ATEST_METHOD_ALLPASS, .compval = 0, .keep = ATEST_KEEP_FRAMEBUFFER };
    dtest_t dt = { .enable = DRAW_DISABLE, .pass = DRAW_DISABLE };
    ztest_t zt = { .enable = DRAW_ENABLE, .method = ZTEST_METHOD_ALLPASS };
    s_q = draw_pixel_test(s_q, 0, &at, &dt, &zt);
    rect_t rc;
    rc.v0.x = (float)(x - TELA_L / 2);
    rc.v0.y = (float)(y - TELA_A / 2);
    rc.v0.z = 0;
    rc.v1.x = (float)(x + w - TELA_L / 2);
    rc.v1.y = (float)(y + h - TELA_A / 2);
    rc.v1.z = 0;
    rc.color.r = (unsigned char)r;
    rc.color.g = (unsigned char)g;
    rc.color.b = (unsigned char)b;
    rc.color.a = 0x80;
    rc.color.q = 1.0f;
    s_q = draw_rect_filled(s_q, 0, &rc);
}

/* um painel: o fundo um pouco mais claro que a tela e a borda de 1 pixel */
static void Painel(int x, int y, int w, int h)
{
    Retangulo(x, y, w, h, 40, 54, 84);
    Retangulo(x + 1, y + 1, w - 2, h - 2, 18, 24, 40);
}

/* a faixa de cima: o título à esquerda, o complemento (a versão, o modo) à direita, e a linha de cor embaixo */
static void Cabecalho(const char *titulo, const char *direita)
{
    Retangulo(0, 0, TELA_L, CAB_A, 22, 36, 66);
    Retangulo(0, CAB_A, TELA_L, 2, 70, 140, 220);
    /* o texto a 26 linhas do topo: fora dos ~5% que a TV de tubo corta (overscan; BC16). A faixa de cor pode ir até a borda */
    Escrever(MARGEM, 26, BRANCO, "%s", titulo);
    if (direita && direita[0]) Escrever(TELA_L - MARGEM - Texto_Largura(direita), 26, SUAVE, "%s", direita);
}

/* a faixa de baixo com os botões da tela */
static void Rodape(const char *dicas)
{
    Retangulo(0, ROD_Y, TELA_L, TELA_A - ROD_Y, 16, 22, 36);
    Retangulo(0, ROD_Y, TELA_L, 1, 40, 54, 84);
    Escrever(MARGEM, ROD_Y + 8, SUAVE, "%s", dicas);
}

/* a linha escolhida de uma lista: a faixa por trás e a marca de cor à esquerda */
static void Selecao(int x, int y, int w, int h)
{
    Retangulo(x, y, w, h, 38, 62, 108);
    Retangulo(x, y, 4, h, 230, 180, 60);
}

/* uma barra de progresso de 0 a 1000 (milésimos) */
static void Barra(int x, int y, int w, int h, int mil)
{
    if (mil < 0) mil = 0;
    if (mil > 1000) mil = 1000;
    Retangulo(x, y, w, h, 40, 54, 84);
    Retangulo(x + 1, y + 1, w - 2, h - 2, 12, 16, 28);
    Retangulo(x + 1, y + 1, (w - 2) * mil / 1000, h - 2, 60, 150, 90);
}

/* ------------------------------------------------------------------ o modelinho 3D (o sinal de que a bancada está viva)
 * Um console fino estilizado (o corpo, a tampa redonda em cima e o disco girando por baixo dela, com a luz de ligado na
 * frente), girando devagar. É uma forma genérica desenhada aqui, sem arte nem marca de ninguém. A conta é em C puro no
 * EE (seno, cosseno e a projeção em float), sem a VU0, sem o math3d e sem textura: só triângulos chapados no quadro que
 * está sendo montado. Assim não encosta na VU (testada pela sonda), na VRAM testada nem na fonte. */

typedef struct { float x, y, z; } Ponto3;

static float s_ca, s_sa, s_ct, s_st;

static Ponto3 Girar(float x, float y, float z)
{
    Ponto3 p;
    float x1 = x * s_ca + z * s_sa, z1 = -x * s_sa + z * s_ca;
    p.x = x1;
    p.y = y * s_ct - z1 * s_st;
    p.z = y * s_st + z1 * s_ct;
    return p;
}

#define CAM_D 5.0f

static void Projetar(Ponto3 p, int cx, int cy, float esc, float *sx, float *sy)
{
    float f = CAM_D / (p.z + CAM_D);
    *sx = (float)cx + p.x * esc * f;
    *sy = (float)cy - p.y * esc * f;
}

static void Triangulo(float x0, float y0, float x1, float y1, float x2, float y2, int r, int g, int b)
{
    if (s_q - s_pac > (int)(sizeof s_pac / sizeof s_pac[0]) - 64) return;
    triangle_t t;
    t.v0.x = x0 - TELA_L / 2;
    t.v0.y = y0 - TELA_A / 2;
    t.v0.z = 0;
    t.v1.x = x1 - TELA_L / 2;
    t.v1.y = y1 - TELA_A / 2;
    t.v1.z = 0;
    t.v2.x = x2 - TELA_L / 2;
    t.v2.y = y2 - TELA_A / 2;
    t.v2.z = 0;
    t.color.r = (unsigned char)(r > 255 ? 255 : r);
    t.color.g = (unsigned char)(g > 255 ? 255 : g);
    t.color.b = (unsigned char)(b > 255 ? 255 : b);
    t.color.a = 0x80;
    t.color.q = 1.0f;
    s_q = draw_triangle_filled(s_q, 0, &t);
}

/* a luz de cada face: 0,35 de ambiente + 0,65 da luz de cima, da esquerda e da frente (em milésimos) */
static int Luz(Ponto3 n)
{
    float d = n.x * -0.40f + n.y * 0.80f + n.z * -0.45f;
    if (d < 0.0f) d = 0.0f;
    return 350 + (int)(d * 650.0f);
}

static void Modelo3D(int cx, int cy, float esc)
{
    float a = (float)(s_anim % 720u) * (6.2831853f / 720.0f), t = -0.50f;
    s_ca = cosf(a);
    s_sa = sinf(a);
    s_ct = cosf(t);
    s_st = sinf(t);
    atest_t at = { .enable = DRAW_DISABLE, .method = ATEST_METHOD_ALLPASS, .compval = 0, .keep = ATEST_KEEP_FRAMEBUFFER };
    dtest_t dt = { .enable = DRAW_DISABLE, .pass = DRAW_DISABLE };
    ztest_t zt = { .enable = DRAW_ENABLE, .method = ZTEST_METHOD_ALLPASS };
    s_q = draw_pixel_test(s_q, 0, &at, &dt, &zt);

    /* o corpo: uma caixa de 2,3 x 0,28 x 1,52 (as proporções de um console fino), com as faces de frente para a câmera */
    const float W = 1.15f, H = 0.14f, D = 0.76f;
    static const signed char face[6][4][3] = {
        { { -1, 1, -1 }, { 1, 1, -1 }, { 1, 1, 1 }, { -1, 1, 1 } },       /* cima */
        { { -1, -1, -1 }, { -1, -1, 1 }, { 1, -1, 1 }, { 1, -1, -1 } },   /* baixo */
        { { -1, -1, -1 }, { 1, -1, -1 }, { 1, 1, -1 }, { -1, 1, -1 } },   /* frente */
        { { -1, -1, 1 }, { -1, 1, 1 }, { 1, 1, 1 }, { 1, -1, 1 } },       /* trás */
        { { -1, -1, -1 }, { -1, 1, -1 }, { -1, 1, 1 }, { -1, -1, 1 } },   /* esquerda */
        { { 1, -1, -1 }, { 1, -1, 1 }, { 1, 1, 1 }, { 1, 1, -1 } } };     /* direita */
    static const signed char normal[6][3] = { { 0, 1, 0 }, { 0, -1, 0 }, { 0, 0, -1 }, { 0, 0, 1 }, { -1, 0, 0 }, { 1, 0, 0 } };
    int frente_visivel = 0;
    for (int f = 0; f < 6; f++) {
        Ponto3 n = Girar(normal[f][0], normal[f][1], normal[f][2]);
        Ponto3 c = Girar(normal[f][0] * W, normal[f][1] * H, normal[f][2] * D);
        /* a face aparece quando a normal aponta para a câmera (em z = -CAM_D) */
        if (n.x * c.x + n.y * c.y + n.z * (c.z + CAM_D) >= 0.0f) continue;
        if (f == 2) frente_visivel = 1;
        float sx[4], sy[4];
        for (int k = 0; k < 4; k++) Projetar(Girar(face[f][k][0] * W, face[f][k][1] * H, face[f][k][2] * D), cx, cy, esc, &sx[k], &sy[k]);
        int l = Luz(n);
        int r = 52 * l / 1000, g = 56 * l / 1000, b = 70 * l / 1000;
        if (f == 0) r += 6, g += 6, b += 10;
        Triangulo(sx[0], sy[0], sx[1], sy[1], sx[2], sy[2], r, g, b);
        Triangulo(sx[0], sy[0], sx[2], sy[2], sx[3], sy[3], r, g, b);
    }

    /* a tampa redonda em cima (um pouco para a esquerda) e, por cima dela, o brilho do disco girando 4 vezes mais rápido */
    enum { SEG = 20 }; /* AEC: constante de verdade (o const int fazia os vetores abaixo de tamanho variável) */
    const float LX = -0.30f, LZ = 0.05f, LR = 0.56f, LY = H + 0.004f;
    float px[SEG + 1], py[SEG + 1], ox, oy;
    Projetar(Girar(LX, LY, LZ), cx, cy, esc, &ox, &oy);
    for (int i = 0; i <= SEG; i++) {
        float ang = (float)i * (6.2831853f / (float)SEG);
        Projetar(Girar(LX + LR * cosf(ang), LY, LZ + LR * sinf(ang)), cx, cy, esc, &px[i], &py[i]);
    }
    int lt = Luz(Girar(0, 1, 0));
    for (int i = 0; i < SEG; i++) Triangulo(ox, oy, px[i], py[i], px[i + 1], py[i + 1], 30 * lt / 1000, 32 * lt / 1000, 42 * lt / 1000);
    float giro = (float)(s_anim % 180u) * (6.2831853f / 180.0f);
    for (int w = 0; w < 2; w++) {
        float a0 = giro + (float)w * 3.14159265f, a1 = a0 + 0.55f;
        float x0, y0, x1, y1, x2, y2, x3, y3;
        Projetar(Girar(LX + 0.18f * cosf(a0), LY, LZ + 0.18f * sinf(a0)), cx, cy, esc, &x0, &y0);
        Projetar(Girar(LX + 0.48f * cosf(a0), LY, LZ + 0.48f * sinf(a0)), cx, cy, esc, &x1, &y1);
        Projetar(Girar(LX + 0.48f * cosf(a1), LY, LZ + 0.48f * sinf(a1)), cx, cy, esc, &x2, &y2);
        Projetar(Girar(LX + 0.18f * cosf(a1), LY, LZ + 0.18f * sinf(a1)), cx, cy, esc, &x3, &y3);
        Triangulo(x0, y0, x1, y1, x2, y2, 70 * lt / 1000, 84 * lt / 1000, 120 * lt / 1000);
        Triangulo(x0, y0, x2, y2, x3, y3, 70 * lt / 1000, 84 * lt / 1000, 120 * lt / 1000);
    }
    /* o miolo do disco */
    for (int i = 0; i < SEG; i += 2) {
        float ang0 = (float)i * (6.2831853f / (float)SEG), ang1 = (float)(i + 2) * (6.2831853f / (float)SEG);
        float x1, y1, x2, y2;
        Projetar(Girar(LX + 0.09f * cosf(ang0), LY, LZ + 0.09f * sinf(ang0)), cx, cy, esc, &x1, &y1);
        Projetar(Girar(LX + 0.09f * cosf(ang1), LY, LZ + 0.09f * sinf(ang1)), cx, cy, esc, &x2, &y2);
        Triangulo(ox, oy, x1, y1, x2, y2, 90, 96, 112);
    }
    /* a luz de ligado na frente, à direita: pisca devagar enquanto a bancada trabalha */
    if (frente_visivel) {
        float lx, ly;
        Projetar(Girar(0.92f, 0.0f, -D - 0.004f), cx, cy, esc, &lx, &ly);
        int on = (s_anim / 30u) & 1u;
        Retangulo((int)lx - 2, (int)ly - 1, 4, 3, on ? 60 : 30, on ? 200 : 90, on ? 110 : 60);
    }
}

static const char *s_sub_passo;
static const char *s_iop_falha; /* H1: o módulo do controle que não subiu (a tela de erro no lugar de travar) */
static const char *const *s_car_etapas;
static int s_car_n, s_car_atual;

/* a tela de carregamento do começo: as etapas, a que está rodando em amarelo e as feitas com a marca verde; só desenho */
static void CarregandoQuadro(const char *const *etapas, int n, int atual)
{
    QuadroComecar(FUNDO);
    Cabecalho("Bancada de diagnóstico do PS2", BANCADA_VERSAO);
    Escrever(MARGEM, CAB_A + 22, SUAVE, "Preparando a bancada. Nada é gravado no console nesta etapa.");
    int y = CAB_A + 64;
    Painel(MARGEM, y - 12, TELA_L - 2 * MARGEM, n * 28 + 20);
    for (int i = 0; i < n; i++) {
        if (i < atual) Retangulo(MARGEM + 16, y + 5, 10, 10, 60, 170, 90);
        else if (i == atual) Retangulo(MARGEM + 16, y + 5, 10, 10, 230, 180, 60);
        else Retangulo(MARGEM + 16, y + 5, 10, 10, 50, 60, 80);
        if (i < atual) Escrever(MARGEM + 38, y, BRANCO, "%s", etapas[i]);
        else if (i == atual) Escrever(MARGEM + 38, y, DESTAQUE, "%s...", etapas[i]);
        else Escrever(MARGEM + 38, y, SUAVE, "%s", etapas[i]);
        y += 28;
    }
    Barra(MARGEM, y + 24, TELA_L - 2 * MARGEM, 12, atual * 1000 / n);
    /* o subpasso (o 1º teste no console travou em "Controle" sem dizer onde: 14/11) */
    if (s_sub_passo) Escrever(MARGEM, y + 44, SUAVE, "%s", s_sub_passo);
    Modelo3D(TELA_L - MARGEM - 110, CAB_A + 64 + n * 14 - 4, 62.0f);
    QuadroFim();
}

/* alguns quadros da etapa (o modelinho gira enquanto a etapa começa; ~0,2 s por etapa, ~1 s no boot inteiro) */
static void Carregando(const char *const *etapas, int n, int atual)
{
    s_car_etapas = etapas;
    s_car_n = n;
    s_car_atual = atual;
    for (int i = 0; i < 12; i++) CarregandoQuadro(etapas, n, atual);
}

/* o subpasso na tela antes de começar (2 quadros: o texto aparece mesmo que o passo trave) e no registro */
static void SubPasso(const char *texto)
{
    s_sub_passo = texto;
    Bancada_Log("PS2ENGINE:BANCADA CARREGANDO %s", texto);
    if (s_car_etapas)
        for (int i = 0; i < 2; i++) CarregandoQuadro(s_car_etapas, s_car_n, s_car_atual);
}

/* ------------------------------------------------------------------ controle (SIO2MAN + PADMAN da ROM) e módulos */

static char s_pad_buf[256] __attribute__((aligned(64)));

static int IniciarIop(void)
{
    /* o IOP zerado antes de carregar os módulos (o padrão do ps2sdk, o mesmo do modelo3d): aberta pelo OPL (a aba Apps), a
     * bancada recebia o IOP com os módulos do OPL ainda carregados e travava no controle, no SCPH-90006 do usuário
     * (14/11; no PCSX2 o IOP vem limpo e o erro não aparecia). A pilha USB do pendrive é carregada de novo pela própria
     * bancada (o disco.c) logo depois */
    SubPasso("Zerando o IOP (o processador de entrada e saída)...");
    /* BM2 (28/11): o reset e a sincronia com prazo de 5 s cada (o relógio do barramento é a metade do EE): num IOP com
     * defeito o laço sem fim travava a bancada antes de mostrar qualquer coisa; "o IOP não respondeu" já é o diagnóstico */
    u64 t0 = GetTimerSystemTime();
    while (!SifIopReset("", 0)) {
        if ((GetTimerSystemTime() - t0) * 2u / BANCADA_CICLOS_POR_MS > 5000u) {
            s_iop_falha = "O IOP não respondeu ao reset (SifIopReset, 5 s): o processador de entrada e saída do console não responde.";
            return 0;
        }
    }
    t0 = GetTimerSystemTime();
    while (!SifIopSync()) {
        if ((GetTimerSystemTime() - t0) * 2u / BANCADA_CICLOS_POR_MS > 5000u) {
            s_iop_falha = "O IOP não voltou do reset (SifIopSync, 5 s): o processador de entrada e saída do console não responde.";
            return 0;
        }
    }
    SifInitRpc(0);
    sbv_patch_enable_lmb();
    sbv_patch_disable_prefix_check();
    SubPasso("Carregando SIO2MAN e PADMAN (o controle)...");
    int a = SifLoadModule("rom0:SIO2MAN", 0, NULL), b = SifLoadModule("rom0:PADMAN", 0, NULL);
    SubPasso("Carregando MCMAN e MCSERV (o cartão)...");
    int c = SifLoadModule("rom0:MCMAN", 0, NULL), d = SifLoadModule("rom0:MCSERV", 0, NULL);
    Bancada_Log("PS2ENGINE:BANCADA MODULOS SIO2MAN=%d PADMAN=%d MCMAN=%d MCSERV=%d", a, b, c, d);
    /* o padInit e o mcInit fazem o SifBindRpc em laço sem prazo (o ps2sdk desmontado, a revisão de 14/11, H1): com o módulo
     * que não subiu, a bancada travava para sempre justamente no console com defeito. Sem o módulo, o Init não é chamado */
    int porta = -1, mc = -1;
    if (a >= 0 && b >= 0) {
        SubPasso("Ligando o controle (padInit e porta 1)...");
        padInit(0);
        porta = padPortOpen(0, 0, s_pad_buf);
    } else {
        s_iop_falha = "O controle não carregou (rom0:SIO2MAN ou rom0:PADMAN): a ROM ou o IOP do console não respondeu.";
    }
    if (c >= 0 && d >= 0) {
        SubPasso("Ligando o cartão (mcInit)...");
        mc = mcInit(MC_TYPE_MC);
    } else {
        Bancada_Log("PS2ENGINE:BANCADA INIT cartao NAO ligado: rom0:MCMAN=%d MCSERV=%d", c, d);
    }
    SubPasso("Ligando o leitor (sceCdInit)...");
    /* SCECdINoD: liga o serviço do leitor sem esperar disco. O SCECdINIT espera o leitor ficar pronto e travou para sempre
     * no SCPH-90006 do usuário (14/11, o 2º teste: parou em "Ligando o leitor"); a sonda do Leitor espera o disco depois,
     * com prazo e com a pergunta na tela */
    int cd = sceCdInit(SCECdINoD);
    Bancada_Log("PS2ENGINE:BANCADA INIT pad=%d mc=%d cdvd=%d", porta, mc, cd);
    s_sub_passo = NULL;
    return a >= 0 && b >= 0;
}

/* ------------------------------------------------------------------ as telas */

enum { T_MENU, T_ESCOLHER, T_FILA, T_FAMILIA, T_PLACA, T_SERIE, T_DESTINO, T_RESULTADO, T_FERRAMENTAS };

/* a aba Ferramentas (o lançador do P74): os apps em APPS/ do aparelho de origem (title.cfg do OPL) */
#define APPS_MAX 16
static char s_apps_nome[APPS_MAX][48], s_apps_caminho[APPS_MAX][160];
static int s_napps, s_confirmar;

static void AbrirApp(const char *caminho)
{
    Bancada_Log("PS2ENGINE:BANCADA FERRAMENTAS abrindo %s", caminho);
    /* o carregador de ELF do ps2sdk (elf-loader, AFL-2.0): lê o ELF pelo dispositivo atual (o mass: já montado) e roda; o
     * LoadExecPS2 da BIOS não enxerga o mass: da pilha USB */
    LoadELFFromFile(caminho, 0, NULL);
    Bancada_Log("PS2ENGINE:BANCADA FERRAMENTAS FAIL o ELF nao abriu: %s", caminho);
}
static int s_tela = T_MENU, s_cursor, s_escolha[SONDAS], s_aba;
static int s_destino;
static char s_resumo_salvar[1024];
static int s_salvou;

/* a digitação com o direcional: cima/baixo trocam a letra, esquerda/direita andam, X confirma, TRIÂNGULO apaga */
static const char s_letras[] = " 0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ-";
static char s_digitado[16];
static int s_dig_pos;

static void DigitarComecar(const char *inicial)
{
    memset(s_digitado, 0, sizeof s_digitado);
    snprintf(s_digitado, sizeof s_digitado, "%.15s", inicial);
    s_dig_pos = (int)strlen(s_digitado);
    if (s_dig_pos >= 15) s_dig_pos = 14;
}

static int DigitarPasso(u32 novos)
{
    int n = (int)sizeof s_letras - 1;
    char c = s_digitado[s_dig_pos] ? s_digitado[s_dig_pos] : ' ';
    int i = (int)(strchr(s_letras, c) ? strchr(s_letras, c) - s_letras : 0);
    if (novos & PAD_UP) i = (i + 1) % n;
    if (novos & PAD_DOWN) i = (i + n - 1) % n;
    if (novos & (PAD_UP | PAD_DOWN)) s_digitado[s_dig_pos] = s_letras[i];
    if ((novos & PAD_RIGHT) && s_dig_pos < 14 && s_digitado[s_dig_pos]) s_dig_pos++;
    if ((novos & PAD_LEFT) && s_dig_pos > 0) s_dig_pos--;
    if (novos & PAD_TRIANGLE) {
        s_digitado[s_dig_pos] = 0;
        if (s_dig_pos > 0) s_dig_pos--;
    }
    if (novos & PAD_CROSS) {
        /* tira os espaços do fim */
        for (int k = (int)strlen(s_digitado) - 1; k >= 0 && s_digitado[k] == ' '; k--) s_digitado[k] = 0;
        return 1;
    }
    return 0;
}

static void DesenharDigitar(const char *pergunta)
{
    Cabecalho("Identificação do console", "o técnico informa");
    int y = Escrever(MARGEM, CAB_A + 28, BRANCO, "%s", pergunta);
    y += 14;
    /* a caixa do texto, com a letra da posição atual marcada por trás */
    Painel(MARGEM, y, 360, 44);
    int x0 = MARGEM + 16, xc = x0, wc = 10;
    char um[2] = { 0, 0 };
    for (int i = 0; i < s_dig_pos && s_digitado[i]; i++) {
        um[0] = s_digitado[i];
        xc += Texto_Largura(um);
    }
    um[0] = s_digitado[s_dig_pos] ? s_digitado[s_dig_pos] : ' ';
    if (Texto_Largura(um) > wc) wc = Texto_Largura(um);
    Retangulo(xc - 1, y + 10, wc + 2, g_FonteLinha + 2, 70, 110, 170);
    Escrever(x0, y + 12, s_digitado[0] ? 160 : 90, s_digitado[0] ? 140 : 96, s_digitado[0] ? 30 : 110, "%s", s_digitado[0] ? s_digitado : "(vazio)");
    Escrever(MARGEM + 376, y + 12, SUAVE, "posição %d", s_dig_pos + 1);
    Escrever(MARGEM, y + 64, SUAVE, "Vazio = \"não informado\" no relatório (nada é inventado).");
    Rodape("Cima/baixo: letra   Esq./dir.: anda   TRIÂNGULO: apaga   X: confirma");
}

/* ------------------------------------------------------------------ a fila */

/* o tempo de cada sonda somado em ciclos (u64) e só dividido no fim: dividir por quadro perdia a fração de ms a cada
 * quadro, ~3% a menos no DURACOES.CSV (achado B1, 13/11) */
static u64 s_sonda_ciclos[SONDAS];

static int s_fim_como = SONDA_FEITA;
void Sonda_FimComo(int estado) { s_fim_como = estado; }

static void FilaMontar(int modo)
{
    s_fim_como = SONDA_FEITA;
    memset(&g_Fila, 0, sizeof g_Fila);
    memset(s_sonda_ciclos, 0, sizeof s_sonda_ciclos);
    g_Fila.modo = modo;
    g_Fila.atual = -1;
    for (int s = 0; s < SONDAS; s++) {
        int quer = modo == MODO_ESCOLHER ? s_escolha[s] : 1;
        if (!quer) continue;
        /* a carga só no Geral + deriva (e no Escolher); a varredura do disco só no modo dela (com a identificação e o leitor,
         * que acha o disco e o tamanho) e no Escolher */
        int fora = (modo == MODO_RAPIDO && !NoRapido(s)) || (modo == MODO_GERAL && s == SONDA_CARGA) ||
                   (modo != MODO_VARREDURA && modo != MODO_ESCOLHER && s == SONDA_VARREDURA) ||
                   (modo == MODO_VARREDURA && s != SONDA_IDENT && s != SONDA_LEITOR && s != SONDA_VARREDURA);
        if (fora) {
            g_Fila.estado[s] = SONDA_FORA_DO_MODO;
            continue;
        }
        g_Fila.estado[s] = Disponivel(s) ? SONDA_NA_FILA : SONDA_NAO_DISPONIVEL;
        g_Fila.ms_estimado[s] = Disponivel(s) ? Estimado(s, modo == MODO_RAPIDO ? MODO_RAPIDO : MODO_GERAL) : 0;
    }
    g_Fila.inicio_ciclos = Bancada_Ciclos();
    /* as sondas começam do passo 0 (uma pulada ou cancelada no meio não deixa estado para esta sessão) */
    Sondas_Reiniciar();
    Bancada_RelatorioNovaSessao();
    /* as medidas da sessão começam do zero (a identificação do técnico fica) */
    int familia = g_Med.familia;
    char placa[16], serie[16], origem[160];
    int origem_tipo = g_Med.origem_tipo;
    memcpy(placa, g_Med.placa, sizeof placa);
    memcpy(serie, g_Med.serie, sizeof serie);
    memcpy(origem, g_Med.origem, sizeof origem);
    memset(&g_Med, 0, sizeof g_Med);
    g_Med.familia = familia;
    g_Med.familia_provavel = -1;
    g_Med.familia_mecha = -1; /* "sem regra" é -1; o 0 do memset era a família do PS1 grande (a revisão de 14/11, R5) */
    g_Med.familia_rom = -1;
    g_Med.regra = -1;
    g_Med.mc_teste_ok = -1;
    memcpy(g_Med.placa, placa, sizeof placa);
    memcpy(g_Med.serie, serie, sizeof serie);
    memcpy(g_Med.origem, origem, sizeof origem);
    g_Med.origem_tipo = origem_tipo;
    Bancada_Log("PS2ENGINE:BANCADA FILA modo=%s", Bancada_NomeModo(modo));
}

static int s_sonda_inicio;
static u32 s_sonda_ciclos_ultimo;
/* o relógio de 64 bits do kernel (GetTimerSystemTime, o relógio do barramento a 147,456 MHz, a metade do EE): um quadro de
 * mais de 14,56 s (a espera do leitor) não dá a volta (o B15). Sem ele (0), fica a diferença de 32 bits do Count */
static u64 s_sonda_t64;

static void SondaSomar(int s, u32 agora)
{
    u64 t = GetTimerSystemTime();
    if (t && s_sonda_t64 && t >= s_sonda_t64) s_sonda_ciclos[s] += (t - s_sonda_t64) * 2u;
    else s_sonda_ciclos[s] += (u32)(agora - s_sonda_ciclos_ultimo);
    s_sonda_t64 = t;
    s_sonda_ciclos_ultimo = agora;
    g_Fila.ms_medido[s] = (u32)(s_sonda_ciclos[s] / BANCADA_CICLOS_POR_MS);
}

/* um passo da sonda atual; 1 = a fila acabou */
static int FilaPasso(u32 novos)
{
    BancadaFila *f = &g_Fila;
    u32 agora = Bancada_Ciclos();
    if (f->atual >= 0) SondaSomar(f->atual, agora);
    if (novos & PAD_SELECT) {
        /* cancelar: o que já foi medido fica; o resto vira "cancelada" */
        for (int s = 0; s < SONDAS; s++)
            if (f->estado[s] == SONDA_NA_FILA || f->estado[s] == SONDA_RODANDO) f->estado[s] = SONDA_CANCELADA;
        f->cancelada = 1;
        f->atual = -1;
        Bancada_Log("PS2ENGINE:BANCADA CANCELADA pelo SELECT: o parcial sera salvo");
        return 1;
    }
    if (f->atual < 0) {
        for (int s = 0; s < SONDAS && f->atual < 0; s++)
            if (f->estado[s] == SONDA_NA_FILA) f->atual = s;
        if (f->atual < 0) return 1;
        f->estado[f->atual] = SONDA_RODANDO;
        Bancada_Log("PS2ENGINE:BANCADA SONDA %s comecou", Bancada_NomeSonda(f->atual));
        s_sonda_inicio = 1;
        s_sonda_ciclos_ultimo = agora;
        s_sonda_t64 = GetTimerSystemTime();
        Sonda_DefinirMensagem("%s...", Bancada_NomeSonda(f->atual));
        return 0;
    }
    /* nas sondas com pergunta (controle e vibração, leitor, expansão, vídeo) o CÍRCULO é a resposta "não": não pula */
    int com_pergunta = f->atual == SONDA_LEITOR || f->atual == SONDA_IDENT || f->atual == SONDA_CONTROLE || f->atual == SONDA_EXPANSAO ||
                       f->atual == SONDA_VIDEO || f->atual == SONDA_SOM || f->atual == SONDA_REDE ||
                       f->atual == SONDA_INFRAVERMELHO || f->atual == SONDA_PORTAS_USB || f->atual == SONDA_BANDEJA;
    if ((novos & PAD_CIRCLE) && !com_pergunta) {
        f->estado[f->atual] = SONDA_PULADA;
        Bancada_Log("PS2ENGINE:BANCADA PULADA %s", Bancada_NomeSonda(f->atual));
        f->atual = -1;
        return 0;
    }
    /* na Varredura o Leitor roda como no Rápido (as 3 zonas e as 3 passadas, sem o mapa de 128 pontos: a varredura cobre o
     * disco inteiro) */
    int modo = f->modo == MODO_RAPIDO || f->modo == MODO_VARREDURA ? MODO_RAPIDO : MODO_GERAL, fim = 1;
    switch (f->atual) {
    case SONDA_IDENT: Sonda_Ident(); break;
    case SONDA_CONTROLE: fim = Sonda_ControlePasso(modo, novos); break;
    case SONDA_CARTAO: fim = Sonda_CartaoPasso(modo); break;
    case SONDA_RDRAM: fim = Sonda_RdramPasso(modo); break;
    case SONDA_SCRATCH: fim = Sonda_ScratchPasso(modo); break;
    case SONDA_GS: fim = Sonda_GsPasso(modo); break;
    case SONDA_LEITOR: fim = Sonda_LeitorPasso(modo, novos); break;
    case SONDA_VU: fim = Sonda_VuPasso(modo); break;
    case SONDA_EXPANSAO: fim = Sonda_ExpansaoPasso(modo, novos); break;
    case SONDA_ESTRESSE: fim = Sonda_SifPasso(modo); break;
    case SONDA_VIDEO: fim = Sonda_VideoPasso(novos); break;
    case SONDA_CARGA: fim = Sonda_CargaPasso(modo); break;
    case SONDA_VARREDURA: fim = Sonda_VarreduraPasso(); break;
    case SONDA_IOPRAM: fim = Sonda_IopRamPasso(modo); break;
    case SONDA_SOM: fim = Sonda_SomPasso(modo, novos); break;
    case SONDA_CARTAO_TODO: fim = Sonda_CartaoTodoPasso(modo); break;
    case SONDA_REDE: fim = Sonda_RedePasso(modo, novos); break;
    case SONDA_INFRAVERMELHO: fim = Sonda_InfravermelhoPasso(modo, novos); break;
    case SONDA_PORTAS_USB: fim = Sonda_PortasUsbPasso(modo, novos); break;
    case SONDA_BANDEJA: fim = Sonda_BandejaPasso(modo, novos); break;
    default: break;
    }
    s_sonda_inicio = 0;
    if (fim) {
        SondaSomar(f->atual, Bancada_Ciclos());
        f->estado[f->atual] = s_fim_como;
        s_fim_como = SONDA_FEITA;
        f->atual = -1;
    }
    return 0;
}

static u32 RestanteMs(void)
{
    u32 r = 0;
    for (int s = 0; s < SONDAS; s++) {
        if (g_Fila.estado[s] == SONDA_NA_FILA) r += g_Fila.ms_estimado[s];
        if (g_Fila.estado[s] == SONDA_RODANDO && g_Fila.ms_estimado[s] > g_Fila.ms_medido[s]) r += g_Fila.ms_estimado[s] - g_Fila.ms_medido[s];
    }
    return r;
}

/* as telas do vídeo guiado: as 8 barras de cor (cores cheias, 0 e 255 por canal) e a grade de 32 pixels */
static void DesenharVideo(void)
{
    /* o texto deixa o teste de profundidade em "maior ou igual" e o zbuffer nunca é escrito: os retângulos passam sempre */
    atest_t at = { .enable = DRAW_DISABLE, .method = ATEST_METHOD_ALLPASS, .compval = 0, .keep = ATEST_KEEP_FRAMEBUFFER };
    dtest_t dt = { .enable = DRAW_DISABLE, .pass = DRAW_DISABLE };
    ztest_t zt = { .enable = DRAW_ENABLE, .method = ZTEST_METHOD_ALLPASS };
    s_q = draw_pixel_test(s_q, 0, &at, &dt, &zt);
    if (g_VideoTela == 1) {
        static const unsigned char cor[8][3] = { { 255, 255, 255 }, { 255, 255, 0 }, { 0, 255, 255 }, { 0, 255, 0 },
                                                 { 255, 0, 255 },   { 255, 0, 0 },   { 0, 0, 255 },   { 0, 0, 0 } };
        for (int i = 0; i < 8; i++) Retangulo(i * (TELA_L / 8), 0, TELA_L / 8, 320, cor[i][0], cor[i][1], cor[i][2]);
    } else if (g_VideoTela == 2) {
        Retangulo(0, 0, TELA_L, TELA_A, 0, 0, 0);
        for (int x = 0; x <= TELA_L; x += 32) Retangulo(x == TELA_L ? x - 2 : x, 0, 2, 320, 255, 255, 255);
        for (int y = 0; y <= 320; y += 32) Retangulo(0, y == 320 ? y - 2 : y, TELA_L, 2, 255, 255, 255);
    }
    Escrever(40, 330, BRANCO, "%s", Sonda_Mensagem());
}

static void DesenharFila(void);

/* H7: a sonda roda no meio do quadro da fila (depois do DesenharFila e antes do QuadroFim do laço): uma mensagem posta
 * agora só iria à tela no fim do passo, e um comando S que trava nunca deixava o passo acabar. Aqui o quadro em curso
 * fecha, um quadro inteiro com o texto novo vai à tela, e um quadro novo fica aberto para o laço continuar */
void Bancada_PassoAgora(const char *texto)
{
    Sonda_DefinirMensagem("%s", texto);
    /* o log da bancada é sem acento (o terminal do PCSX2 e o do ps2link não mostram UTF-8): as letras acentuadas do
     * Latin-1 (UTF-8 0xC3 0x80..0xBF) viram a letra sem acento */
    static const char sem[] = "AAAAAAACEEEEIIIIDNOOOOOxOUUUUYTsaaaaaaaceeeeiiiidnooooo/ouuuuyty";
    char log[160];
    int n = 0;
    for (const unsigned char *c = (const unsigned char *)texto; *c && n < (int)sizeof log - 1; c++) {
        if (*c == 0xC3 && c[1] >= 0x80 && c[1] <= 0xBF) {
            log[n++] = sem[c[1] - 0x80];
            c++;
        } else if (*c < 0x80) {
            log[n++] = (char)*c;
        }
    }
    log[n] = 0;
    Bancada_Log("PS2ENGINE:BANCADA PASSO %s", log);
    QuadroFim();
    QuadroComecar(10, 14, 24);
    DesenharFila();
    QuadroFim();
    QuadroComecar(10, 14, 24);
    DesenharFila();
}

static void DesenharFila(void)
{
    if (g_VideoTela) {
        DesenharVideo();
        return;
    }
    char tit[64];
    snprintf(tit, sizeof tit, "Diagnóstico em andamento - %s", Bancada_NomeModo(g_Fila.modo));
    Cabecalho(tit, NULL);
    Modelo3D(TELA_L - MARGEM - 36, 28, 24.0f); /* o modelinho girando: a bancada está viva */
    u32 rest_ms = RestanteMs(), rest = rest_ms / 1000u, gasto = 0;
    int feitas = 0, total = 0;
    for (int s = 0; s < SONDAS; s++) {
        if (g_Fila.estado[s] == SONDA_FORA || g_Fila.estado[s] == SONDA_NAO_DISPONIVEL || g_Fila.estado[s] == SONDA_FORA_DO_MODO) continue;
        total++;
        gasto += g_Fila.ms_medido[s];
        if (g_Fila.estado[s] != SONDA_NA_FILA && g_Fila.estado[s] != SONDA_RODANDO) feitas++;
    }
    int y = CAB_A + 14;
    /* BM2: a sonda que passou da estimativa soma 0 ao restante; sem o aviso a tela dizia "Restam cerca de 0 min 00 s" com a
     * sonda ainda rodando, e o técnico achava que tinha travado */
    int passou = 0;
    for (int s = 0; s < SONDAS; s++)
        if (g_Fila.estado[s] == SONDA_RODANDO && g_Fila.ms_medido[s] >= g_Fila.ms_estimado[s]) passou = 1;
    if (passou && rest < 60u)
        Escrever(MARGEM, y, SUAVE, "Passou da estimativa: a sonda continua");
    else
        Escrever(MARGEM, y, SUAVE, "Restam cerca de %u min %02u s", (unsigned)(rest / 60u), (unsigned)(rest % 60u));
    char cont[40];
    snprintf(cont, sizeof cont, "%d de %d sondas", feitas, total);
    Escrever(TELA_L - MARGEM - Texto_Largura(cont), y, SUAVE, "%s", cont);
    /* a barra pelo tempo: o gasto sobre o gasto mais o que falta (as estimativas são as médias gravadas no DURACOES.CSV) */
    Barra(MARGEM, y + 24, TELA_L - 2 * MARGEM, 10, gasto + rest_ms ? (int)((u64)gasto * 1000u / (gasto + rest_ms)) : 0);
    y += 46;
    /* as sondas fora do modo (a carga no Geral, as do Geral no Rápido) não aparecem aqui: o relatório diz quais foram */
    /* no máximo FILA_LINHAS linhas, rolando com a sonda que roda (as 20 sondas do Geral não cabiam acima da mensagem e do
     * rodapé: a revisão de 14/11) */
#define FILA_LINHAS 10
    int idx[SONDAS], n = 0, rodando = 0;
    for (int s = 0; s < SONDAS; s++) {
        if (g_Fila.estado[s] == SONDA_FORA || g_Fila.estado[s] == SONDA_FORA_DO_MODO) continue;
        if (g_Fila.estado[s] == SONDA_RODANDO) rodando = n;
        idx[n++] = s;
    }
    int ini = 0, linhas = n < FILA_LINHAS ? n : FILA_LINHAS;
    if (n > FILA_LINHAS) {
        ini = rodando - 3;
        if (ini < 0) ini = 0;
        if (ini > n - FILA_LINHAS) ini = n - FILA_LINHAS;
    }
    Painel(MARGEM, y - 6, TELA_L - 2 * MARGEM, linhas * 18 + 10);
    for (int j = ini; j < ini + linhas; j++) {
        int s = idx[j], e = g_Fila.estado[s];
        char dir[48];
        if (e == SONDA_FEITA) {
            Retangulo(MARGEM + 14, y + 5, 9, 9, 60, 170, 90);
            Escrever(MARGEM + 32, y, BRANCO, "%s", Bancada_NomeSonda(s));
            snprintf(dir, sizeof dir, "feita, %u ms", (unsigned)g_Fila.ms_medido[s]);
            Escrever(TELA_L - MARGEM - 14 - Texto_Largura(dir), y, VERDE, "%s", dir);
        } else if (e == SONDA_RODANDO) {
            Retangulo(MARGEM + 2, y - 1, TELA_L - 2 * MARGEM - 4, 18, 38, 62, 108);
            Retangulo(MARGEM + 14, y + 5, 9, 9, 230, 180, 60);
            Escrever(MARGEM + 32, y, DESTAQUE, "%s", Bancada_NomeSonda(s));
            Escrever(TELA_L - MARGEM - 14 - Texto_Largura("rodando"), y, DESTAQUE, "rodando");
        } else if (e == SONDA_NA_FILA) {
            Retangulo(MARGEM + 14, y + 5, 9, 9, 70, 84, 110);
            Escrever(MARGEM + 32, y, 112, 116, 128, "%s", Bancada_NomeSonda(s));
            Escrever(TELA_L - MARGEM - 14 - Texto_Largura("na fila"), y, SUAVE, "na fila");
        } else {
            Retangulo(MARGEM + 14, y + 5, 9, 9, 44, 50, 64);
            Escrever(MARGEM + 32, y, CINZA, "%s", Bancada_NomeSonda(s));
            snprintf(dir, sizeof dir, "%s", Bancada_NomeEstado(e));
            Escrever(TELA_L - MARGEM - 14 - Texto_Largura(dir), y, CINZA, "%s", dir);
        }
        y += 18;
    }
    if (n > FILA_LINHAS) {
        char mais[48];
        snprintf(mais, sizeof mais, "sondas %d a %d de %d", ini + 1, ini + linhas, n);
        Escrever(TELA_L - MARGEM - Texto_Largura(mais), y + 2, SUAVE, "%s", mais);
        y += 16;
    }
    /* a mensagem da sonda (as perguntas ao técnico) numa caixa própria, logo abaixo da lista */
    const char *msg = Sonda_Mensagem();
    if (msg[0]) {
        int nl = 1;
        for (int i = 0; msg[i]; i++)
            if (msg[i] == '\n') nl++;
        int my = y + 12, mh = nl * g_FonteLinha + 12;
        if (my + mh > ROD_Y - 4) my = ROD_Y - 4 - mh;
        Retangulo(MARGEM, my, TELA_L - 2 * MARGEM, mh, 46, 40, 20);
        Retangulo(MARGEM, my, 4, mh, 230, 180, 60);
        Escrever(MARGEM + 14, my + 6, AMARELO, "%s", msg);
    }
    Rodape("CÍRCULO: pula a sonda atual   SELECT: cancela e salva o que já foi medido");
}

/* ------------------------------------------------------------------ resultado */

static void DesenharResultado(void)
{
    static const char *const abas[] = { "Resumo", "Leitor", "Controles", "Memórias", "Laudo" };
    Cabecalho("Resultado da sessão", g_Fila.cancelada ? "parcial (cancelada)" : "completa");
    /* as abas como etiquetas; a escolhida acesa */
    int ax = MARGEM;
    for (int i = 0; i < 5; i++) {
        int w = Texto_Largura(abas[i]) + 24;
        if (i == s_aba) {
            Retangulo(ax, CAB_A + 12, w, 26, 38, 62, 108);
            Retangulo(ax, CAB_A + 36, w, 2, 230, 180, 60);
            Escrever(ax + 12, CAB_A + 16, DESTAQUE, "%s", abas[i]);
        } else {
            Retangulo(ax, CAB_A + 12, w, 26, 22, 30, 48);
            Escrever(ax + 12, CAB_A + 16, SUAVE, "%s", abas[i]);
        }
        ax += w + 6;
    }
    Painel(MARGEM, CAB_A + 46, TELA_L - 2 * MARGEM, ROD_Y - CAB_A - 58);
    int y = CAB_A + 60;
    const BancadaMedidas *m = &g_Med;
    const int X = MARGEM + 16, P = 6; /* a margem dentro do painel e o respiro entre as linhas */
    if (s_aba == 0) {
        {
            char r[96];
            Bancada_ConsoleResumo(r, sizeof r);
            y = Escrever(X, y, 168, 150, 60, "%s", r) + P; /* BC8: modelo, FAT/Slim, região, vídeo */
        }
        y = Escrever(X, y, BRANCO, "Família: %s", m->familia >= 0 && m->familia < g_BancadaFamiliasN ? g_BancadaFamilias[m->familia].nome : "não confirmada") + P;
        y = Escrever(X, y, BRANCO, "Mechacon %d.%d   BIOS %s   Modelo %s", m->mecha_major, m->mecha_minor, m->romver_ok ? m->romver : "-", m->modelo_ok ? m->modelo : "-") + P;
        y = Escrever(X, y, BRANCO, "Aberta por: %s", Bancada_NomeOrigem(m->origem_tipo)) + P;
        /* BC7: o relógio do console (a bateria) */
        if (m->rtc_medido) {
            int ruim = m->rtc_voltou || !m->rtc_lido || !m->rtc_valido || m->rtc_andando == 0;
            y = Escrever(X, y, ruim ? 170 : 128, ruim ? 40 : 128, ruim ? 40 : 128, "Relógio: %s",
                         m->rtc_voltou ? "NÃO GUARDA A HORA (voltou no tempo desde a sessão anterior: a bateria)"
                                       : (!m->rtc_lido ? "não respondeu"
                                                       : (!m->rtc_valido ? "data impossível"
                                                                         : (m->rtc_andando == 0 ? "PARADO" : m->rtc_andando == 1 ? "andando" : "não medido (a leitura falhou no meio)")))) + P;
        }
        Retangulo(X, y + 4, TELA_L - 2 * X, 1, 40, 54, 84);
        if (s_salvou) y = Escrever(X, y + 14, VERDE, "%s", s_resumo_salvar);
        else y = Escrever(X, y + 14, VERMELHO, "%s", s_resumo_salvar[0] ? s_resumo_salvar : "(não salvo)");
    } else if (s_aba == 1) {
        if (m->cd_medido == -1) y = Escrever(X, y, AMARELO, "Leitor desligado: aberta como jogo pelo OPL.\nAbra pela aba Apps para testar o leitor.");
        else if (!m->cd_medido) y = Escrever(X, y, CINZA, "Leitor não medido.");
        else {
            y = Escrever(X, y, BRANCO, "Pronto em %u ms; busca longa %u / %u ms", (unsigned)(m->cd_us_pronto / 1000u), (unsigned)(m->cd_us_busca_ida / 1000u),
                         (unsigned)(m->cd_us_busca_volta / 1000u)) + P;
            for (int z = 0; z < 3; z++) {
                const BancadaZona *zn = &m->zona[z];
                if (!zn->medida) continue;
                int ruim = zn->dupla && zn->crc1 != zn->crc2;
                Retangulo(X, y + 5, 9, 9, ruim ? 190 : (zn->dupla ? 60 : 70), ruim ? 50 : (zn->dupla ? 170 : 84), ruim ? 50 : (zn->dupla ? 90 : 110));
                y = Escrever(X + 18, y, ruim ? 170 : 128, ruim ? 40 : 128, ruim ? 40 : 128, "Zona %d: %u us/setor%s", z + 1, (unsigned)(zn->us_leitura / (u32)zn->setores),
                             zn->dupla ? (zn->crc1 == zn->crc2 ? " - 2 leituras iguais" : " - CRC DIFERENTE") : "") + P;
            }
            y = Escrever(X, y, BRANCO, "Blocos divergentes: %d de %d; leituras com erro: %d", m->cd_blocos_divergentes, m->cd_blocos_duplos, m->cd_erros_leitura);
        }
    } else if (s_aba == 2) {
        if (!m->ctrl_medido) y = Escrever(X, y, CINZA, "Controle não medido.");
        else if (!m->ctrl_presente) y = Escrever(X, y, VERMELHO, "Nenhum controle respondeu na porta 1.");
        else y = Escrever(X, y, BRANCO, "%s; pressão %s; motores %s\nCentro: %d, %d / %d, %d (milésimos); variação parado %d", m->ctrl_modo ? "DualShock" : "digital",
                          m->ctrl_pressao ? "sim" : "não", m->ctrl_motores ? "sim" : "não", m->ctrl_lx, m->ctrl_ly, m->ctrl_rx, m->ctrl_ry, m->ctrl_ruido);
    } else if (s_aba == 3) {
        y = Escrever(X, y, m->ram_erros ? 170 : 128, m->ram_erros ? 40 : 128, m->ram_erros ? 40 : 128, "RDRAM: %u KB testados, %d erro(s)", (unsigned)m->ram_kb_testados, m->ram_erros) + P;
        y = Escrever(X, y, BRANCO, "Scratchpad: %s, %d erro(s)", m->spr_medida ? "medida" : "não medida", m->spr_erros) + P;
        y = Escrever(X, y, BRANCO, "GS: %d páginas testadas, %d com erro", m->gs_paginas_testadas, m->gs_erros) + P;
        y = Escrever(X, y, BRANCO, "Cartão slot 1: %d KB livres; teste %s", m->mc_livre_kb[0], m->mc_teste_ok < 0 ? "não feito" : (m->mc_teste_ok ? "certo" : "FALHOU"));
    } else {
        BancadaSintomas s;
        BancadaItem it[6];
        Bancada_SintomasDaSessao(&s);
        int n = Bancada_Laudo(m->familia, m->placa, &s, it, 6);
        if (!n) y = Escrever(X, y, VERDE, "Nenhum sintoma medido aponta componente.\n(O que não foi medido não entra: veja o relatório.)");
        for (int i = 0; i < n; i++) {
            const BancadaComponente *k = &g_BancadaComponentes[it[i].componente];
            if (i == 0) Selecao(X - 8, y - 3, TELA_L - 2 * X + 16, g_FonteLinha + 4);
            y = Escrever(X + 4, y, i == 0 ? 168 : 128, i == 0 ? 150 : 128, i == 0 ? 60 : 128, "%d. Meça %s (%s) - %d pontos - %s", i + 1, k->designador, k->categoria, it[i].pontos,
                         Bancada_ConfiancaNome(k->confianca)) + P;
        }
    }
    Rodape("L1/R1: troca a aba   START: nova sessão   QUADRADO: salvar de novo");
}

/* ------------------------------------------------------------------ o roteiro do gate */

#ifdef BANCADA_TESTE
static int s_roteiro, s_roteiro_quadros, s_rot_video;
/* os botões que o gate aperta neste quadro */
static u32 Roteiro(void)
{
    s_roteiro_quadros++;
    switch (s_tela) {
    case T_MENU:
        /* BC16, antes da 1ª sessão: o 480p sem o X (tem de voltar sozinho em 15 s), o 480p com o X (fica) e de volta ao
         * entrelaçado com o X */
        if (s_rot_video < 6) {
            switch (s_rot_video) {
            case 0: s_rot_video = 1; return PAD_L2 | PAD_R2;
            case 1:
                if (!s_video_conf) s_rot_video = 2;
                return 0;
            case 2: s_rot_video = 3; return PAD_L2 | PAD_R2;
            case 3:
                if (s_roteiro_quadros % 120 == 0) {
                    s_rot_video = 4;
                    return PAD_CROSS;
                }
                return 0;
            case 4:
                if (s_roteiro_quadros % 120 == 0) {
                    s_rot_video = 5;
                    return PAD_L2 | PAD_R2;
                }
                return 0;
            default:
                if (s_roteiro_quadros % 60 == 0) {
                    s_rot_video = 6;
                    return PAD_CROSS;
                }
                return 0;
            }
        }
        if (s_roteiro == 0) return PAD_CROSS; /* Rápido */
        /* a 2ª sessão: o Checkup geral inteiro; a 3ª: o Geral cancelado no meio */
        if (s_roteiro == 1 || s_roteiro == 2) {
            if (s_cursor != MODO_GERAL) return PAD_DOWN;
            return PAD_CROSS;
        }
        /* a 4ª sessão: o Geral + deriva (a carga curta do build de teste); depois a aba Ferramentas */
        if (s_roteiro == 3) return s_cursor != MODO_DERIVA ? PAD_DOWN : PAD_CROSS;
        /* a 5ª sessão: a varredura completa do disco (BC10, a ISO do gate inteira); depois a aba Ferramentas */
        if (s_roteiro == 4) return s_cursor != MODO_VARREDURA ? PAD_DOWN : PAD_CROSS;
        if (s_roteiro == 5) return s_cursor != MODOS ? PAD_DOWN : PAD_CROSS;
        if (s_roteiro == 6) {
            TelaConferir();
            Bancada_Log("PS2ENGINE:BANCADA FIM roteiro do gate completo");
            s_roteiro = 7;
        }
        return 0;
    case T_FERRAMENTAS:
        s_roteiro = 6;
        return PAD_TRIANGLE; /* só a lista: o gate não abre outro programa */
    case T_FILA:
        /* a 3ª sessão (Geral) é cancelada no meio da RDRAM: o parcial tem de ser salvo */
        if (s_roteiro == 2 && g_Fila.atual == SONDA_RDRAM && g_Med.ram_kb_testados >= 2048) return PAD_SELECT;
        return 0;
    case T_FAMILIA: return PAD_CROSS;
    case T_DESTINO:
        /* no Checkup geral (2ª sessão) o console é marcado como bom: a referência do cálculo; o Geral + deriva compara */
        if (s_roteiro == 1 && g_Geral.calc_medido && !g_Geral.gravar_referencia) return PAD_TRIANGLE;
        return PAD_CROSS;
    case T_PLACA:
    case T_SERIE:
        if (!s_digitado[0]) {
            snprintf(s_digitado, sizeof s_digitado, "%s", s_tela == T_PLACA ? "GH-TESTE" : "0000001");
            s_dig_pos = 0;
        }
        return PAD_CROSS;
    case T_RESULTADO:
        if (s_roteiro_quadros % 30 == 0) {
            s_roteiro++;
            return PAD_START;
        }
        return 0;
    }
    return 0;
}
#endif

/* ------------------------------------------------------------------ main */

static void Autotestes(void)
{
    char msg[300];
    int ok = Bancada_TesteLaudo(msg, sizeof msg);
    Bancada_Log("PS2ENGINE:BANCADA LAUDOTEST %s %s", ok ? "OK" : "FAIL", msg);
    ok = Bancada_TesteCrc(msg, sizeof msg);
    Bancada_Log("PS2ENGINE:BANCADA CRCTEST %s %s", ok ? "OK" : "FAIL", msg);
    ok = Bancada_TesteMemoria(msg, sizeof msg);
    Bancada_Log("PS2ENGINE:BANCADA MARCHTEST %s %s", ok ? "OK" : "FAIL", msg);
    ok = Bancada_TesteOrigem(msg, sizeof msg);
    Bancada_Log("PS2ENGINE:BANCADA ORIGEMTEST %s %s", ok ? "OK" : "FAIL", msg);
    ok = Bancada_TesteConsole(msg, sizeof msg);
    Bancada_Log("PS2ENGINE:BANCADA CONSOLETEST %s %s", ok ? "OK" : "FAIL", msg);
}

int main(int argc, char *argv[])
{
    SifInitRpc(0);
    const char *origem = argc > 0 && argv[0] ? argv[0] : "";
    memset(&g_Med, 0, sizeof g_Med);
    g_Med.familia = -1;
    g_Med.familia_provavel = -1;
    Bancada_Origem(origem);
    Bancada_Log("PS2ENGINE:BANCADA BOOT versao %s, aberta por %s (%s)", BANCADA_VERSAO, origem, Bancada_NomeOrigem(g_Med.origem_tipo));
    /* a tela vem primeiro (o GS e a fonte não dependem do IOP): assim o carregamento dos módulos já aparece na TV */
    dma_channel_initialize(DMA_CHANNEL_GIF, NULL, 0);
    dma_channel_fast_waits(DMA_CHANNEL_GIF);
    IniciarGs();
    s_video_rgb = VideoSaidaRgb();
    Bancada_Log("PS2ENGINE:BANCADA VIDEOMODO %s ao abrir; a saida de video do console esta em %s", VideoNome(0),
                s_video_rgb ? "RGB (o conversor HDMI pelo componente precisa de Y Cb/Pb Cr/Pr)" : "componente (Y Cb/Pb Cr/Pr)");
    int bytes = 0;
    Texto_Iniciar(TELA_L, TELA_A, &bytes);
    /* a VRAM ocupada medida pelo próprio alocador: o próximo endereço livre depois das telas, do zbuffer, da fonte E da
     * paleta da fonte (o texto.c só declara a textura; a paleta, logo depois, ficava fora da reserva e o teste do GS
     * escrevia por cima: as letras viravam blocos na tela) */
    int prox = graph_vram_allocate(64, 32, GS_PSM_32, GRAPH_ALIGN_PAGE);
    if (prox > 0 && (u32)prox > s_vram_fim) s_vram_fim = (u32)prox;
    BancadaGs_Reservada(s_vram_fim);
    TelaCopiar();
    Bancada_Log("PS2ENGINE:BANCADA GS telas e fonte ate a palavra %u (as paginas seguintes sao o teste da VRAM)", (unsigned)s_vram_fim);
    static const char *const etapas[] = { "Vídeo e fonte", "Controle (SIO2MAN e PADMAN da ROM do console)", "Pendrive (a pilha USB, só se a bancada veio dele)",
                                          "Autotestes do laudo, do CRC e da memória", "Pasta dos relatórios e tempos das sessões anteriores" };
    const int netapas = (int)(sizeof etapas / sizeof etapas[0]);
    Carregando(etapas, netapas, 1);
    IniciarIop();
    if (s_iop_falha) {
        /* H1: sem o controle a bancada não anda; a tela diz o porquê (o defeito em si já é o diagnóstico) e fica nela */
        Bancada_Log("PS2ENGINE:BANCADA FALHA %s", s_iop_falha);
        for (;;) {
            s_sub_passo = s_iop_falha;
            CarregandoQuadro(etapas, netapas, 1);
        }
    }
    Carregando(etapas, netapas, 2);
    /* o pendrive: a pilha USB de armazenamento da engine (disco.c) quando a bancada vem do mass: e o loader não deixou
     * uma no IOP */
    if (g_Med.origem_tipo == ORIGEM_PENDRIVE) {
        Disco_Origem(origem);
        int u = Disco_PrepararPasta("BANCADA.ELF");
        Bancada_Log("PS2ENGINE:BANCADA PENDRIVE %s %s", u ? "OK" : "FAIL", u ? Disco_Raiz() : Disco_ErroUsb());
    }
    Carregando(etapas, netapas, 3);
    Autotestes();
    Carregando(etapas, netapas, 4);
    Bancada_Log("PS2ENGINE:BANCADA PASTA destino grande '%s' (padrao: %s)", Bancada_PastaGrande(), Bancada_NomeDestino(Bancada_DestinoPadrao()));
    Bancada_LerDuracoes(s_dur_r, s_dur_g);
    Carregando(etapas, netapas, netapas);
    for (int s = 0; s < SONDAS; s++) s_escolha[s] = Disponivel(s) && s != SONDA_VARREDURA; /* a varredura longa só marcada de propósito */

    u32 antes = 0, quadros = 0;
    for (;;) {
        if (++quadros % 300 == 0) Bancada_Log("PS2ENGINE:BANCADA QUADRO %u tela=%d sonda=%d", (unsigned)quadros, s_tela, g_Fila.atual);
        Controle_Passo(&g_Controle);
        u32 botoes = g_Controle.botoes;
#ifdef BANCADA_TESTE
        botoes = Roteiro();
        antes = 0;
#endif
        u32 novos = botoes & ~antes;
        antes = botoes;
        /* BC16: L2 + R2 troca o modo de vídeo (fora da fila de sondas: a troca não cai no meio de uma medida) */
        if (s_tela != T_FILA && !s_video_conf && (botoes & (PAD_L2 | PAD_R2)) == (PAD_L2 | PAD_R2) && (novos & (PAD_L2 | PAD_R2))) {
            s_video_anterior = s_video_progressivo;
            VideoModo(!s_video_progressivo);
            s_video_conf = 1;
            s_video_t0 = GetTimerSystemTime();
            novos = 0;
        } else if (s_video_conf) {
            if (novos & PAD_CROSS) {
                s_video_conf = 0;
                Bancada_Log("PS2ENGINE:BANCADA VIDEOMODO confirmado: %s", VideoNome(s_video_progressivo));
            } else if (VideoMs() >= VIDEO_CONF_MS) {
                s_video_conf = 0;
                VideoModo(s_video_anterior);
                Bancada_Log("PS2ENGINE:BANCADA VIDEOMODO voltou sozinho (sem o X em 15 s): %s", VideoNome(s_video_progressivo));
            }
            novos = 0; /* enquanto a pergunta está na tela, os botões não mexem na tela de baixo */
        }
        QuadroComecar(10, 14, 24);
        switch (s_tela) {
        case T_MENU: {
            Cabecalho("Bancada de diagnóstico do PS2", BANCADA_VERSAO);
            int y = Escrever(MARGEM, CAB_A + 14, SUAVE, "Aberta por: %s.  Vídeo: %s (L2 + R2 troca)", Bancada_NomeOrigem(g_Med.origem_tipo),
                             s_video_progressivo ? "480p" : (graph_get_region() == GRAPH_MODE_PAL ? "576i" : "480i"));
            if (s_video_rgb)
                y = Escrever(MARGEM, y, AMARELO, "A saída de vídeo do console está em RGB: pelo conversor HDMI (cabo componente) a imagem sai\n"
                                                 "verde ou preta. No menu do console: Configuração do sistema > Y Cb/Pb Cr/Pr.");
            if (g_Med.origem_tipo == ORIGEM_DISCO)
                /* BC5: pelo disco da bancada (BANCADA_PS2.iso gravada) o leitor é testado; pela lista de jogos do OPL, não. A
                 * sonda do leitor separa os dois pela busca de ponta a ponta (o modo jogo do OPL) */
                y = Escrever(MARGEM, y, AMARELO, "Pelo disco da bancada o leitor é testado. Pela lista de JOGOS do OPL, não (o OPL\ndesvia o disco): a bancada percebe isso no teste do leitor e avisa.");
            y += 12;
            static const char *const desc[MODOS + 1] = { "5 a 10 min: identificação, relógio, controle, cartão, memórias inteiras e leitor",
                                                         "15 a 20 min: tudo o que esta versão mede, por inteiro (leitor nas 3 zonas)",
                                                         "cerca de 25 min: o geral + 5 min de carga e o leitor de novo, quente",
                                                         "15 a 40 min (DVD): lê todos os setores e mapeia os ilegíveis e os lentos",
                                                         "marque as sondas que quer rodar (X marca, CÍRCULO desmarca)",
                                                         "abrir outro app do pendrive (pasta APPS/): PS2Temps, HDDChecker..." };
            int alto = 46, topo = y;
            if (topo + (MODOS + 1) * alto + 8 > ROD_Y - 8) alto = (ROD_Y - 16 - topo) / (MODOS + 1);
            Painel(MARGEM, topo - 6, TELA_L - 2 * MARGEM, (MODOS + 1) * alto + 8);
            for (int i = 0; i <= MODOS; i++) {
                int sel = i == s_cursor, yi = topo + i * alto;
                if (sel) Selecao(MARGEM + 4, yi - 2, TELA_L - 2 * MARGEM - 8, alto - 4);
                if (i == MODOS) Retangulo(MARGEM + 16, yi - 4, TELA_L - 2 * MARGEM - 32, 1, 40, 54, 84);
                Escrever(MARGEM + 20, yi + 2, sel ? 168 : 128, sel ? 150 : 128, sel ? 60 : 128, "%s", i < MODOS ? Bancada_NomeModo(i) : "Ferramentas");
                Escrever(MARGEM + 20, yi + 2 + g_FonteLinha, SUAVE, "%s", desc[i]);
            }
            Rodape("Cima/baixo: escolhe   X: começa");
            if (novos & PAD_DOWN) s_cursor = (s_cursor + 1) % (MODOS + 1);
            if (novos & PAD_UP) s_cursor = (s_cursor + MODOS) % (MODOS + 1);
            if (novos & PAD_CROSS) {
                if (s_cursor == MODOS) {
                    s_napps = Bancada_ListarApps(s_apps_nome, s_apps_caminho, APPS_MAX);
                    Bancada_Log("PS2ENGINE:BANCADA FERRAMENTAS %d app(s) achados em APPS/ do aparelho de origem", s_napps);
                    s_cursor = 0;
                    s_confirmar = 0;
                    s_tela = T_FERRAMENTAS;
                } else if (s_cursor == MODO_ESCOLHER) {
                    s_tela = T_ESCOLHER;
                    s_cursor = 0;
                } else {
                    FilaMontar(s_cursor);
                    s_tela = T_FILA;
                }
            }
            break;
        }
        case T_ESCOLHER: {
            Cabecalho("Escolher as sondas", "modo Escolher");
            /* duas colunas (as 20 sondas de 14/11 não cabiam numa coluna só acima do rodapé: a revisão de 14/11); cima e baixo
             * andam pela lista inteira, e a coluna da direita continua a da esquerda */
            const int linhas = (SONDAS + 1) / 2, larg = (TELA_L - 2 * MARGEM) / 2;
            int y0 = CAB_A + 16, soma = 0;
            Painel(MARGEM, y0 - 6, TELA_L - 2 * MARGEM, linhas * 22 + 8);
            for (int s = 0; s < SONDAS; s++) {
                int sel = s == s_cursor, d = Disponivel(s);
                int x = MARGEM + (s / linhas) * larg, y = y0 + (s % linhas) * 22;
                if (s_escolha[s] && d) soma += (int)Estimado(s, MODO_GERAL);
                if (sel) Selecao(x + 4, y - 2, larg - 8, 21);
                /* a caixa de marcar: a borda e, marcada, o miolo verde */
                Retangulo(x + 14, y + 3, 12, 12, 90, 104, 130);
                Retangulo(x + 15, y + 4, 10, 10, 12, 16, 28);
                if (s_escolha[s] && d) Retangulo(x + 17, y + 6, 6, 6, 70, 190, 100);
                Escrever(x + 32, y, sel ? 168 : (d ? 128 : 80), sel ? 150 : (d ? 128 : 80), sel ? 60 : (d ? 128 : 80), "%s%s", Bancada_NomeSonda(s),
                         d ? "" : " (indisponível)");
            }
            Escrever(MARGEM, y0 + linhas * 22 + 12, AMARELO, "Tempo estimado: %d min %02d s", soma / 60000, (soma / 1000) % 60);
            Rodape("X: marca   CÍRCULO: desmarca   START: começa   TRIÂNGULO: volta");
            if (novos & PAD_DOWN) s_cursor = (s_cursor + 1) % SONDAS;
            if (novos & PAD_UP) s_cursor = (s_cursor + SONDAS - 1) % SONDAS;
            if (novos & PAD_CROSS) s_escolha[s_cursor] = Disponivel(s_cursor);
            if (novos & PAD_CIRCLE) s_escolha[s_cursor] = 0;
            if (novos & PAD_TRIANGLE) {
                s_tela = T_MENU;
                s_cursor = MODO_ESCOLHER;
            }
            if (novos & PAD_START) {
                s_escolha[SONDA_IDENT] = 1; /* o ID do console precisa da identificação */
                FilaMontar(MODO_ESCOLHER);
                s_tela = T_FILA;
            }
            break;
        }
        case T_FILA:
            DesenharFila();
            if (FilaPasso(novos)) {
                if (g_Med.familia < 0) g_Med.familia = g_Med.familia_provavel;
                s_cursor = g_Med.familia >= 0 ? g_Med.familia : 2;
                s_tela = T_FAMILIA;
            }
            break;
        case T_FAMILIA: {
            Cabecalho("Confirme a família do console", "identificação");
            int y = Escrever(MARGEM, CAB_A + 14, SUAVE, "Pelo Mechacon %d.%d: %s", g_Med.mecha_major, g_Med.mecha_minor,
                             g_Med.familia_mecha >= 0 ? g_BancadaFamilias[g_Med.familia_mecha].nome : "sem regra");
            y = Escrever(MARGEM, y, SUAVE, "Pela BIOS %.4s: %s", g_Med.romver_ok ? g_Med.romver : "----",
                         g_Med.familia_rom >= 0 ? g_BancadaFamilias[g_Med.familia_rom].nome : "sem regra");
            if (g_Med.ident_conflito) y = Escrever(MARGEM, y, AMARELO, "Os dois não batem: confira a placa (GH-xxx) e escolha a família certa.");
            y += 14;
            int nf = 0;
            for (int i = 0; i < g_BancadaFamiliasN; i++)
                if (g_BancadaFamilias[i].console == 2) nf++;
            Painel(MARGEM, y - 6, TELA_L - 2 * MARGEM, nf * 22 + 8);
            for (int i = 0; i < g_BancadaFamiliasN; i++) {
                if (g_BancadaFamilias[i].console != 2) continue;
                int sel = i == s_cursor;
                if (sel) Selecao(MARGEM + 4, y - 2, TELA_L - 2 * MARGEM - 8, 21);
                Escrever(MARGEM + 20, y, sel ? 168 : 128, sel ? 150 : 128, sel ? 60 : 128, "%s", g_BancadaFamilias[i].nome);
                y += 22;
            }
            Rodape("Cima/baixo: troca   X: confirma");
            if (novos & PAD_DOWN)
                do s_cursor = (s_cursor + 1) % g_BancadaFamiliasN; while (g_BancadaFamilias[s_cursor].console != 2);
            if (novos & PAD_UP)
                do s_cursor = (s_cursor + g_BancadaFamiliasN - 1) % g_BancadaFamiliasN; while (g_BancadaFamilias[s_cursor].console != 2);
            if (novos & PAD_CROSS) {
                g_Med.familia = s_cursor;
                DigitarComecar(g_Med.placa);
                s_tela = T_PLACA;
            }
            break;
        }
        case T_PLACA:
            DesenharDigitar("Qual é a placa? (o código GH-xxx impresso na placa-mãe)");
            if (DigitarPasso(novos)) {
                snprintf(g_Med.placa, sizeof g_Med.placa, "%s", s_digitado);
                DigitarComecar(g_Med.serie);
                s_tela = T_SERIE;
            }
            break;
        case T_SERIE:
            DesenharDigitar("Número de série (a etiqueta embaixo do console)");
            if (DigitarPasso(novos)) {
                snprintf(g_Med.serie, sizeof g_Med.serie, "%s", s_digitado);
                s_destino = Bancada_DestinoPadrao();
                s_tela = T_DESTINO;
            }
            break;
        case T_DESTINO: {
            Cabecalho("Onde salvar o relatório?", "salvar");
            int y = Escrever(MARGEM, CAB_A + 14, SUAVE, "Pasta do pendrive/HD: %s", Bancada_PastaGrande()[0] ? Bancada_PastaGrande() : "(nenhuma: não veio de um aparelho gravável)");
            y += 14;
            Painel(MARGEM, y - 6, TELA_L - 2 * MARGEM, 3 * 24 + 8);
            for (int d = 0; d < 3; d++) {
                int sel = d == s_destino;
                if (sel) Selecao(MARGEM + 4, y - 2, TELA_L - 2 * MARGEM - 8, 23);
                Escrever(MARGEM + 20, y + 1, sel ? 168 : 128, sel ? 150 : 128, sel ? 60 : 128, "%s", Bancada_NomeDestino(d));
                y += 24;
            }
            if (g_Geral.calc_medido) {
                y += 18;
                Retangulo(MARGEM + 2, y + 3, 12, 12, 90, 104, 130);
                Retangulo(MARGEM + 3, y + 4, 10, 10, 12, 16, 28);
                if (g_Geral.gravar_referencia) Retangulo(MARGEM + 5, y + 6, 6, 6, 70, 190, 100);
                y = Escrever(MARGEM + 22, y, g_Geral.gravar_referencia ? 168 : 128, g_Geral.gravar_referencia ? 150 : 128, g_Geral.gravar_referencia ? 60 : 128,
                             "Este console é BOM: gravar o cálculo dele como referência (TRIÂNGULO)");
                y = Escrever(MARGEM + 22, y, SUAVE, "Os próximos com a mesma BIOS e o mesmo Mechacon são comparados com ele.");
            }
            Escrever(MARGEM, ROD_Y - 26, SUAVE, "Só a pasta BANCADA/ é criada ou alterada; nada do OPL fora dela.");
            Rodape("Cima/baixo: troca   X: grava   CÍRCULO: não salvar");
            if ((novos & PAD_TRIANGLE) && g_Geral.calc_medido) g_Geral.gravar_referencia = !g_Geral.gravar_referencia;
            if (novos & PAD_DOWN) s_destino = (s_destino + 1) % 3;
            if (novos & PAD_UP) s_destino = (s_destino + 2) % 3;
            if (novos & (PAD_CROSS | PAD_CIRCLE)) {
                /* o CÍRCULO ("não salvar") num "salvar de novo" mantém o resultado da gravação anterior: zerar mostrava
                 * "(não salvo)" com a sessão gravada (a revisão de 14/11, R4) */
                if (novos & PAD_CROSS) {
                    s_salvou = 0;
                    s_resumo_salvar[0] = 0;
                    QuadroFim();
                    QuadroComecar(FUNDO);
                    Cabecalho("Gravando o relatório", Bancada_NomeDestino(s_destino));
                    Painel(MARGEM, 180, TELA_L - 2 * MARGEM, 64);
                    Retangulo(MARGEM, 180, 4, 64, 230, 180, 60);
                    Escrever(MARGEM + 20, 192, AMARELO, "Gravando... não desligue o console\nnem tire o cartão ou o pendrive.");
                    Modelo3D(TELA_L - MARGEM - 90, 212, 40.0f);
                    QuadroFim();
                    QuadroComecar(10, 14, 24);
                    s_salvou = Bancada_Salvar(s_destino, s_resumo_salvar, sizeof s_resumo_salvar);
                    TelaConferir(); /* a fonte e a paleta intactas depois das sondas */
                }
                s_aba = 0;
                s_tela = T_RESULTADO;
            }
            break;
        }
        case T_RESULTADO:
            DesenharResultado();
            if (novos & PAD_R1) s_aba = (s_aba + 1) % 5;
            if (novos & PAD_L1) s_aba = (s_aba + 4) % 5;
            if (novos & PAD_SQUARE) s_tela = T_DESTINO;
            if (novos & PAD_START) {
                s_tela = T_MENU;
                s_cursor = 0;
            }
            break;
        case T_FERRAMENTAS: {
            Cabecalho("Ferramentas", "outros apps do pendrive (APPS/)");
            int y = CAB_A + 20;
            if (!s_napps) y = Escrever(MARGEM, y, SUAVE, "Nenhum app com title.cfg em APPS/ no aparelho de onde a bancada abriu.");
            else {
                int vis = s_napps > 10 ? 10 : s_napps, ini = s_cursor >= vis ? s_cursor - vis + 1 : 0;
                Painel(MARGEM, y - 6, TELA_L - 2 * MARGEM, vis * 22 + 8);
                for (int i = ini; i < ini + vis; i++) {
                    int sel = i == s_cursor;
                    if (sel) Selecao(MARGEM + 4, y - 2, TELA_L - 2 * MARGEM - 8, 21);
                    Escrever(MARGEM + 20, y, sel ? 168 : 128, sel ? 150 : 128, sel ? 60 : 128, "%s", s_apps_nome[i]);
                    y += 22;
                }
            }
            if (s_confirmar && s_napps) {
                Retangulo(MARGEM, 300, TELA_L - 2 * MARGEM, 4 * g_FonteLinha + 14, 46, 40, 20);
                Retangulo(MARGEM, 300, 4, 4 * g_FonteLinha + 14, 230, 180, 60);
                Escrever(MARGEM + 14, 307, AMARELO, "Abrir \"%s\"? A bancada fecha (salve o relatório antes).\n"
                                                    "Ferramentas de terceiros podem gravar no console (NVM, HD):\n"
                                                    "a bancada não controla o que elas fazem.\n"
                                                    "X = abrir   CÍRCULO = voltar", s_apps_nome[s_cursor]);
            }
            Rodape("Cima/baixo: escolhe   X: abrir   TRIÂNGULO: volta ao menu");
            if (novos & PAD_DOWN && s_napps) s_cursor = (s_cursor + 1) % s_napps;
            if (novos & PAD_UP && s_napps) s_cursor = (s_cursor + s_napps - 1) % s_napps;
            if ((novos & PAD_CIRCLE) && s_confirmar) s_confirmar = 0;
            else if ((novos & PAD_CROSS) && s_napps) {
                if (!s_confirmar) s_confirmar = 1;
                else {
                    QuadroFim();
                    AbrirApp(s_apps_caminho[s_cursor]);
                    s_confirmar = 0;
                }
            }
            if (novos & PAD_TRIANGLE) {
                s_tela = T_MENU;
                s_cursor = MODOS;
            }
            break;
        }
        }
        if (s_video_conf) {
            /* a confirmação do modo novo, por cima da tela: o X fica; sem ele, a volta sozinha em 15 s */
            u32 falta = (VIDEO_CONF_MS - (VideoMs() < VIDEO_CONF_MS ? VideoMs() : VIDEO_CONF_MS) + 999u) / 1000u;
            Painel(MARGEM, 150, TELA_L - 2 * MARGEM, 4 * g_FonteLinha + 24);
            Escrever(MARGEM + 16, 162, AMARELO, "Vídeo: %s\nEstá vendo esta tela? Aperte X para manter este modo.\nSem o X, volta para %s em %u s.",
                     VideoNome(s_video_progressivo), VideoNome(s_video_anterior), (unsigned)falta);
        }
        QuadroFim();
    }
    return 0;
}
