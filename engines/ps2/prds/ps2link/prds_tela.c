/* PRDS: a tela do ps2link na TV (ver prds_tela.h). */
#include <tamtypes.h>
#include <kernel.h>
#include <stdio.h>
#include <string.h>
#include <math.h>
#include <sifrpc.h>
#include <loadfile.h>
#include <libpad.h>
#include <debug.h>
#include <dma.h>
#include <dma_tags.h>
#include <gif_tags.h>
#include <gs_gp.h>
#include <gs_psm.h>
#include <graph.h>
#include <draw.h>
#include <packet.h>
#include <gs_privileged.h>
#include <screenshot.h>
#include <fcntl.h>
#include <unistd.h>
#include <elf-loader.h>

#include "prds_tela.h"

/* Os textos com números são montados à mão, sem o snprintf: no ps2link, o snprintf do newlib cria e apaga um semáforo
 * por chamada (os locks do libcglue), e a tela derrubava o EE com uma "Syscall exception" no DeleteSema (PCSX2, 18/11) */
static char *Por(char *d, const char *s)
{
    while (*s) *d++ = *s++;
    *d = 0;
    return d;
}

static char *Num(char *d, unsigned v, int digitos)
{
    char t[12];
    int n = 0;
    do {
        t[n++] = (char)('0' + v % 10u);
        v /= 10u;
    } while ((v || n < digitos) && n < 11);
    while (n) *d++ = t[--n];
    *d = 0;
    return d;
}

/* do ps2link e do libdebug */
extern const u8 msx[];          /* a fonte 8x8 do scr_printf (libdebug, font.c): 8 bytes por letra, o bit 7 à esquerda */
extern char if_conf[];          /* o IP, a máscara e o gateway, três textos seguidos (ps2link.c) */
extern int if_conf_len;
extern void pkoReset(void);     /* cmdHandler.c: reinicia o próprio ps2link */
extern void *_gp;

/* o desenho é feito em coordenadas de 640x448 e escalado para o modo de vídeo (480i, 480p ou 720p) */
#define L 640
#define A 448
#define HD_L 1280
#define HD_A 720
#define TEX_L 128
#define TEX_A 64
#define PACOTE_QW 4096                   /* 64 KB: o quadro inteiro numa ida só */

/* o pacote do quadro; no começo, a mesma memória monta a textura (128x64x4 = 32 KB) antes de ir ao GS */
/* O pacote fica na área do jogo, no alto da RAM, e não no .bss: o ps2link mora entre 0x94000 e 0x100000, com a pilha
 * fixa nos últimos 32 KB (0xF8000) e a memória dinâmica entre o fim do programa e a pilha. Com 64 KB no .bss, o
 * programa passava de 0xF8000: sem memória dinâmica nenhuma, o malloc do newlib devolvia NULL e o EE caía (a "TLB
 * store exception" no __retarget_lock_init_recursive, foto do SCPH-90006 em 18/11; e as quedas no PCSX2). A área do
 * jogo está livre enquanto o ps2link espera: a tela para antes de qualquer programa chegar. */
#define PACOTE_ENDERECO 0x00800000u /* 8 MB: longe do monitor (0x100000 e 0x400000) e do alto da RAM */
static qword_t *const s_pac = (qword_t *)PACOTE_ENDERECO;
static qword_t s_cab[64] __attribute__((aligned(64)));
static char s_padbuf[256] __attribute__((aligned(64)));

static qword_t *s_q, *s_tag, *s_fim;
static int s_estourou;
static int s_tela[2], s_desenho, s_tex;
static framebuffer_t s_frame;
static zbuffer_t s_z;
static int s_sema_parada = -1, s_thread = -1;
static volatile int s_estado;            /* 0 parada, 1 rodando, 2 parada pedida */
static int s_pad_ok;
static u32 s_quadros;
static float s_sx = 1.0f, s_sy = 1.0f;   /* a escala de 640x448 para o modo de vídeo */
enum { MODO_480I, MODO_480P, MODO_720P, MODO_1080I, MODOS };
static const char *const s_nome_modo[MODOS] = { "480i", "480p", "720p (1280x720)", "1080i (960x540 x2)" };
/* o 1080i: 1920x1080 em 16 bits são 4,15 MB, a VRAM inteira; a tela é desenhada em 960x540 (duas telas, 1 MB cada) e o
 * GS dobra a largura na saída (o MAGH) e mostra as 540 linhas em cada campo */
#define FHD_L 960
#define FHD_A 540
static int s_modo, s_modo_teste;          /* s_modo_teste: quadros até voltar ao 480i se não confirmar */
static volatile int s_pc_ok;              /* o último retrato chegou ao PC (o monitor, mais abaixo) */

/* ------------------------------------------------------------------ o pacote: A+D com o NLOOP contado no fim */

static void Reg(u64 v, u64 r)
{
    if (s_q >= s_fim) {
        s_estourou = 1;
        return;
    }
    s_q->dw[0] = v;
    s_q->dw[1] = r;
    s_q++;
}

static void Abrir(void)
{
    if (s_q >= s_fim) {
        s_estourou = 1;
        s_tag = 0;
        return;
    }
    s_tag = s_q++;
}

static void Fechar(void)
{
    if (!s_tag) return;
    int n = (int)(s_q - s_tag) - 1;
    s_tag->dw[0] = GIF_SET_TAG(n, 1, 0, 0, GIF_FLG_PACKED, 1);
    s_tag->dw[1] = GIF_REG_AD;
    s_tag = 0;
}

/* o tipo da primitiva do GS (o PRIM): 3 triângulos, 4 tira, 6 sprite */
static void Prim(int tipo, int gouraud, int textura, int mistura)
{
    Reg(GS_SET_PRIM(tipo, gouraud, textura, 0, mistura, 0, 1, 0, 0), GS_REG_PRIM);
}

static u64 Cor(u32 rgba)
{
    return GS_SET_RGBAQ(rgba & 0xFF, (rgba >> 8) & 0xFF, (rgba >> 16) & 0xFF, (rgba >> 24) & 0xFF, 0x3F800000);
}

static void Ponto(float x, float y, u32 rgba)
{
    Reg(Cor(rgba), GS_REG_RGBAQ);
    Reg(GS_SET_XYZ((int)((x * s_sx + 2048.0f) * 16.0f), (int)((y * s_sy + 2048.0f) * 16.0f), 0), GS_REG_XYZ2);
}

/* as misturas: normal (Cs - Cd) * As + Cd e somar (Cs - 0) * As + Cd; As = 0x80 é 1,0 */
static void MisturaNormal(void) { Reg(GS_SET_ALPHA(0, 1, 0, 1, 0x80), GS_REG_ALPHA); }
static void MisturaSomar(void) { Reg(GS_SET_ALPHA(0, 2, 0, 1, 0x80), GS_REG_ALPHA); }

static int Limitar(int v, int max)
{
    return v < 0 ? 0 : (v > max ? max : v);
}

static float Limitar01(float v)
{
    return v < 0.0f ? 0.0f : (v > 1.0f ? 1.0f : v);
}

static u32 RGBA(int r, int g, int b, int a)
{
    return (u32)Limitar(r, 255) | ((u32)Limitar(g, 255) << 8) | ((u32)Limitar(b, 255) << 16) | ((u32)Limitar(a, 128) << 24);
}

/* a cor pelo matiz (0..1), com a saturação e o brilho fixos do estilo */
static u32 Matiz(float h, int a)
{
    h = h - floorf(h);
    float r = Limitar01(fabsf(h * 6.0f - 3.0f) - 1.0f), g = Limitar01(2.0f - fabsf(h * 6.0f - 2.0f)),
          b = Limitar01(2.0f - fabsf(h * 6.0f - 4.0f));
    return RGBA((int)(90.0f + 165.0f * r), (int)(90.0f + 165.0f * g), (int)(90.0f + 165.0f * b), a);
}

/* ------------------------------------------------------------------ a textura: a fonte, os acentos, o brilho, a bolha */

/* os acentos nas duas linhas de cima das minúsculas (a fonte msx deixa as duas livres; o 'i' perde o pingo) */
static const struct {
    char base;
    u8 l0, l1, l7;
} s_acentos[12] = {
    { 'a', 0x10, 0x20, 0 }, { 'a', 0x40, 0x20, 0 }, { 'a', 0x20, 0x50, 0 }, { 'a', 0x68, 0xB0, 0 },   /* á à â ã */
    { 'e', 0x10, 0x20, 0 }, { 'e', 0x20, 0x50, 0 }, { 'i', 0x10, 0x20, 0 },                           /* é ê í */
    { 'o', 0x10, 0x20, 0 }, { 'o', 0x20, 0x50, 0 }, { 'o', 0x68, 0xB0, 0 },                           /* ó ô õ */
    { 'u', 0x10, 0x20, 0 }, { 'c', 0, 0, 0x20 },                                                      /* ú ç */
};

static void Letra(u32 *t, int slot, const u8 *g)
{
    int x0 = (slot % 16) * 8, y0 = (slot / 16) * 8;
    for (int y = 0; y < 8; y++)
        for (int x = 0; x < 8; x++)
            t[(y0 + y) * TEX_L + x0 + x] = (g[y] & (128 >> x)) ? 0x80808080u : 0u;
}

static void MontarTextura(u32 *t)
{
    memset(t, 0, TEX_L * TEX_A * 4);
    for (int c = 32; c < 128; c++) Letra(t, c - 32, &msx[c * 8]);
    for (int k = 0; k < 12; k++) {
        u8 g[8];
        memcpy(g, &msx[(int)s_acentos[k].base * 8], 8);
        if (s_acentos[k].l0 || s_acentos[k].l1) {
            g[0] = s_acentos[k].l0;
            g[1] = s_acentos[k].l1;
        }
        g[7] |= s_acentos[k].l7;
        Letra(t, 96 + k, g);
    }
    /* o brilho (96..111, 48..63) e a bolha de vidro (112..127, 48..63), 16x16 */
    for (int y = 0; y < 16; y++)
        for (int x = 0; x < 16; x++) {
            float dx = ((float)x - 7.5f) / 7.5f, dy = ((float)y - 7.5f) / 7.5f, d = sqrtf(dx * dx + dy * dy);
            float b = d < 1.0f ? (1.0f - d) * (1.0f - d) : 0.0f;
            t[(48 + y) * TEX_L + 96 + x] = 0x00808080u | ((u32)(b * 128.0f) << 24);
            float hx = dx + 0.35f, hy = dy + 0.35f, h = sqrtf(hx * hx + hy * hy);
            float v = 0.0f;
            if (d < 1.0f) v = 0.12f;
            if (d > 0.72f && d < 1.0f) v = 0.75f;
            if (h < 0.28f) v = 0.95f;
            t[(48 + y) * TEX_L + 112 + x] = 0x00808080u | ((u32)(v * 128.0f) << 24);
        }
}

static void MandarTextura(void)
{
    u32 *t = (u32 *)s_pac;
    MontarTextura(t);
    qword_t *q = draw_texture_transfer(s_cab, t, TEX_L, TEX_A, GS_PSM_32, s_tex, TEX_L);
    q = draw_texture_flush(q);
    FlushCache(0);
    dma_channel_send_chain(DMA_CHANNEL_GIF, s_cab, (int)(q - s_cab), 0, 0);
    dma_wait_fast();
}

static void UsarTextura(int filtro)
{
    Reg(GS_SET_TEX0(s_tex / 64, TEX_L / 64, GS_PSM_32, 7, 6, 1, 0, 0, 0, 0, 0, 0), GS_REG_TEX0);
    /* no 720p e no 1080i a escala não é inteira: o filtro bilinear deixa as letras lisas em vez de tortas */
    if (s_modo == MODO_720P || s_modo == MODO_1080I) filtro = 1;
    Reg(GS_SET_TEX1(0, 0, filtro, filtro, 0, 0, 0), GS_REG_TEX1);
    Reg(GS_SET_CLAMP(1, 1, 0, 0, 0, 0), GS_REG_CLAMP);
}

/* um pedaço da textura num retângulo da tela (sprite com UV em pixels), na cor do último CorDe */
static void CorDe(u32 rgba)
{
    Reg(Cor(rgba), GS_REG_RGBAQ);
}

static void Pedaco(float x, float y, float l, float a, int u, int v, int ul, int va)
{
    Reg(GS_SET_UV(u * 16, v * 16), GS_REG_UV);
    Reg(GS_SET_XYZ((int)((x * s_sx + 2048.0f) * 16.0f), (int)((y * s_sy + 2048.0f) * 16.0f), 0), GS_REG_XYZ2);
    Reg(GS_SET_UV((u + ul) * 16, (v + va) * 16), GS_REG_UV);
    Reg(GS_SET_XYZ((int)(((x + l) * s_sx + 2048.0f) * 16.0f), (int)(((y + a) * s_sy + 2048.0f) * 16.0f), 0), GS_REG_XYZ2);
}

/* ------------------------------------------------------------------ o texto (UTF-8 com os acentos do português) */

static int Slot(const unsigned char **p)
{
    unsigned c = **p;
    (*p)++;
    if (c < 0x80) return (c >= 32 && c < 128) ? (int)c - 32 : '?' - 32;
    if (c == 0xC3 && **p) {
        unsigned d = **p;
        (*p)++;
        switch (d) {
        case 0xA1: return 96;  case 0xA0: return 97;  case 0xA2: return 98;  case 0xA3: return 99;
        case 0xA9: return 100; case 0xAA: return 101; case 0xAD: return 102; case 0xB3: return 103;
        case 0xB4: return 104; case 0xB5: return 105; case 0xBA: return 106; case 0xA7: return 107;
        case 0x81: case 0x80: case 0x82: case 0x83: return 'A' - 32;
        case 0x89: case 0x8A: return 'E' - 32;
        case 0x93: case 0x94: case 0x95: return 'O' - 32;
        case 0x87: return 'C' - 32;
        default: return '?' - 32;
        }
    }
    while ((**p & 0xC0) == 0x80) (*p)++;
    return '?' - 32;
}

#define PASSO 6 /* a letra da msx tem 5 de largura: 6 por letra deixa o texto junto */

static int Largura(const char *s, int esc)
{
    int n = 0;
    const unsigned char *p = (const unsigned char *)s;
    while (*p) {
        Slot(&p);
        n++;
    }
    return n * PASSO * esc;
}

/* a textura já em uso (UsarTextura) e um PRIM de sprite com textura aberto */
static void Texto(float x, float y, int esc, u32 rgba, const char *s)
{
    const unsigned char *p = (const unsigned char *)s;
    CorDe(rgba);
    while (*p) {
        int k = Slot(&p);
        /* fora da tela não gasta pacote (a faixa que corre embaixo) */
        if (k != 0 && x > -8.0f * (float)esc && x < (float)L) Pedaco(x, y, 8.0f * (float)esc, 8.0f * (float)esc, (k % 16) * 8, (k / 16) * 8, 8, 8);
        x += (float)(PASSO * esc);
    }
}

/* a sombra só no texto grande: no pequeno ela dobraria o pacote sem aparecer */
static void TextoSombra(float x, float y, int esc, u32 rgba, const char *s)
{
    if (esc > 1) Texto(x + (float)esc, y + (float)esc, esc, RGBA(0, 10, 30, 70), s);
    Texto(x, y, esc, rgba, s);
}

/* ------------------------------------------------------------------ o controle 1 (o SIO2MAN e o PADMAN da ROM) */

/* Chamado pelo main do ps2link logo depois dos módulos dele e ANTES do initCmdRpc: o tratador do SIF0 do ps2link,
 * instalado ali, às vezes comia a resposta do SifLoadModule pedida depois, e a tela travava no PADMAN (PCSX2, 18/11) */
void Prds_ControlePreparar(void)
{
    s_pad_ok = 0;
    if (SifLoadModule("rom0:SIO2MAN", 0, NULL) < 0) return;
    if (SifLoadModule("rom0:PADMAN", 0, NULL) < 0) return;
    if (padInit(0) != 1) return;
    if (padPortOpen(0, 0, s_padbuf) == 0) return;
    s_pad_ok = 1;
}

static u32 PadLer(void)
{
    struct padButtonStatus b;
    if (!s_pad_ok) return 0;
    int st = padGetState(0, 0);
    if (st != PAD_STATE_STABLE && st != PAD_STATE_FINDCTP1) return 0;
    if (padRead(0, 0, &b) == 0) return 0;
    return 0xFFFFu ^ b.btns;
}

static void PadFechar(void)
{
    if (!s_pad_ok) return;
    padPortClose(0, 0);
    padEnd();
    s_pad_ok = 0;
}

/* ------------------------------------------------------------------ o vídeo */

/* Sem tratador de interrupção do vsync: com o iSignalSema num tratador próprio, o EE caía de vez em quando numa
 * "Syscall exception" dentro do kernel (PCSX2, várias rodadas em 18/11). A tela espera o vsync lendo o CSR do GS
 * (graph_wait_vsync); a thread de comandos do ps2link (prioridade 20) passa na frente assim que o PC fala. */

static int VideoLigar(void)
{
    ee_sema_t sem;
    memset(&sem, 0, sizeof sem); /* todos os campos: o attr com lixo da pilha é suspeito das quedas no kernel */
    sem.init_count = 0;
    sem.max_count = 1;
    s_sema_parada = CreateSema(&sem);
    if (s_sema_parada < 0) return 0;

    dma_channel_initialize(DMA_CHANNEL_GIF, NULL, 0);
    dma_channel_fast_waits(DMA_CHANNEL_GIF);

    s_frame.width = L;
    s_frame.height = A;
    s_frame.mask = 0;
    s_frame.psm = GS_PSM_32;
    /* as duas telas no tamanho da maior (1280x720 em 16 bits = 1,8 MB cada; a de 640x448 em 32 bits cabe dentro),
     * para trocar de modo sem mexer na VRAM: 3,7 MB das telas + 32 KB da textura, dentro dos 4 MB do GS */
    s_tela[0] = graph_vram_allocate(HD_L, HD_A, GS_PSM_16, GRAPH_ALIGN_PAGE);
    s_tela[1] = graph_vram_allocate(HD_L, HD_A, GS_PSM_16, GRAPH_ALIGN_PAGE);
    s_tex = graph_vram_allocate(TEX_L, TEX_A, GS_PSM_32, GRAPH_ALIGN_BLOCK);
    s_modo = MODO_480I;
    s_modo_teste = 0;
    s_sx = 1.0f;
    s_sy = 1.0f;
    s_frame.address = (unsigned)s_tela[0];
    /* sem zbuffer de verdade: o teste de Z sempre passa e nada é gravado (mask) */
    s_z.enable = DRAW_ENABLE;
    s_z.mask = 1;
    s_z.method = ZTEST_METHOD_ALLPASS;
    s_z.zsm = GS_ZBUF_32;
    s_z.address = (unsigned)s_tela[1];
    graph_initialize(s_tela[0], L, A, GS_PSM_32, 0, 0);
    s_desenho = 1;

    MandarTextura();
    return 1;
}

/* a tela pronta vai para a TV */
static void Mostrar(int endereco)
{
    if (s_modo == MODO_480I) graph_set_framebuffer_filtered(endereco, L, GS_PSM_32, 0, 0);
    else {
        /* sem o filtro anti-tremor, o graph_enable_output liga só o 2º circuito de leitura (o DISPFB2): os dois
         * apontam para a mesma tela */
        graph_set_framebuffer(0, endereco, (int)s_frame.width, (int)s_frame.psm, 0, 0);
        graph_set_framebuffer(1, endereco, (int)s_frame.width, (int)s_frame.psm, 0, 0);
    }
}

/* troca o modo de vídeo (com o GS parado: chamado entre dois quadros) */
static void VideoModo(int m)
{
    dma_wait_fast();
    s_modo = m;
    if (m == MODO_720P || m == MODO_1080I) {
        int l = m == MODO_720P ? HD_L : FHD_L, a = m == MODO_720P ? HD_A : FHD_A;
        s_frame.width = (unsigned)l;
        s_frame.height = (unsigned)a;
        s_frame.psm = GS_PSM_16;
        s_sx = (float)l / (float)L;
        s_sy = (float)a / (float)A;
        if (m == MODO_720P) graph_set_mode(GRAPH_MODE_NONINTERLACED, GRAPH_MODE_HDTV_720P, GRAPH_MODE_FRAME, GRAPH_DISABLE);
        /* o 1080i em FRAME: a tela de 540 linhas é lida inteira em cada campo (em FIELD o GS pediria 1080 linhas e
         * mostrava só a metade de cima; PCSX2, 18/11) */
        else graph_set_mode(GRAPH_MODE_INTERLACED, GRAPH_MODE_HDTV_1080I, GRAPH_MODE_FRAME, GRAPH_DISABLE);
        graph_set_screen(0, 0, l, a);
    } else {
        s_frame.width = L;
        s_frame.height = A;
        s_frame.psm = GS_PSM_32;
        s_sx = 1.0f;
        s_sy = 1.0f;
        if (m == MODO_480P) graph_set_mode(GRAPH_MODE_NONINTERLACED, GRAPH_MODE_HDTV_480P, GRAPH_MODE_FRAME, GRAPH_DISABLE);
        else graph_set_mode(GRAPH_MODE_INTERLACED, graph_get_region(), GRAPH_MODE_FIELD, GRAPH_ENABLE);
        graph_set_screen(0, 0, L, A);
        if (m == MODO_480P) {
            /* o libgraph põe o 480p com 1440 de largura (graph_mode.c): 1440 / 640 dá a ampliação 2 com sobra, e o GS
             * lia 720 pixels por linha de uma tela de 640 (a imagem andava para o lado; o SCPH-90006, 18/11). A largura
             * vai para 1280 (2 x 640), centrada nos 1440: o x 232 do libgraph + 80 */
            *GS_REG_DISPLAY1 = GS_SET_DISPLAY(232 + 80, 35, 1, 0, 1280 - 1, A - 1);
            *GS_REG_DISPLAY2 = GS_SET_DISPLAY(232 + 80, 35, 1, 0, 1280 - 1, A - 1);
        }
    }
    /* o graph_set_mode zera o GS (o CSR RESET) e deixa as saídas de imagem desligadas: religa como o graph_initialize
     * faz e manda a textura de novo (sem isto a TV ficava preta no 720p e no 1080i; PCSX2, 18/11) */
    graph_set_bgcolor(0, 0, 0);
    Mostrar(s_tela[s_desenho ^ 1]);
    graph_enable_output();
    MandarTextura();
}

static void VideoDesligar(void)
{
    dma_wait_fast();
}

/* ------------------------------------------------------------------ o desenho de um quadro */

static void Fundo(float t)
{
    float m = 0.5f + 0.5f * sinf(t * 0.15f);
    u32 cima = RGBA((int)(8.0f + 20.0f * m), (int)(30.0f + 20.0f * m), (int)(90.0f + 40.0f * m), 128);
    u32 baixo = RGBA(0, (int)(110.0f + 40.0f * m), (int)(150.0f + 30.0f * m), 128);
    Abrir();
    Prim(4, 1, 0, 0);
    Ponto(0, 0, cima);
    Ponto(L, 0, cima);
    Ponto(0, A, baixo);
    Ponto(L, A, baixo);
    Fechar();
}

/* os raios de luz girando devagar, de cima */
static void Raios(float t)
{
    Abrir();
    MisturaSomar();
    Prim(3, 1, 0, 1);
    for (int i = 0; i < 14; i++) {
        float a = t * 0.08f + (float)i * (6.2831853f / 14.0f), l = 0.09f;
        Ponto(320.0f, -60.0f, RGBA(140, 220, 255, 26));
        Ponto(320.0f + 900.0f * cosf(a - l), -60.0f + 900.0f * sinf(a - l), RGBA(140, 220, 255, 0));
        Ponto(320.0f + 900.0f * cosf(a + l), -60.0f + 900.0f * sinf(a + l), RGBA(140, 220, 255, 0));
    }
    Fechar();
}

/* as ondas de luz atravessando a tela (as fitas de 2005) */
static void Ondas(float t)
{
    static const float vel[3] = { 0.55f, 0.8f, 0.4f }, fase[3] = { 0.0f, 2.1f, 4.0f }, alt[3] = { 300.0f, 330.0f, 280.0f };
    Abrir();
    MisturaSomar();
    for (int k = 0; k < 3; k++)
        for (int metade = 0; metade < 2; metade++) {
            Prim(4, 1, 0, 1);
            for (int i = 0; i <= 20; i++) {
                float x = (float)i * 32.0f;
                float meio = alt[k] + 34.0f * sinf(x * 0.010f + t * vel[k] + fase[k]) + 12.0f * sinf(x * 0.027f - t * 1.2f);
                float esp = 16.0f + 10.0f * sinf(x * 0.019f + t * 0.7f + (float)k);
                u32 forte = k == 1 ? RGBA(120, 255, 230, 70) : RGBA(170, 220, 255, 60), nada = RGBA(170, 220, 255, 0);
                if (metade == 0) {
                    Ponto(x, meio - esp, nada);
                    Ponto(x, meio, forte);
                } else {
                    Ponto(x, meio, forte);
                    Ponto(x, meio + esp, nada);
                }
            }
        }
    Fechar();
}

/* as bolhas de vidro subindo (a textura da bolha, somando) */
static void Bolhas(float t)
{
    Abrir();
    MisturaSomar();
    UsarTextura(1);
    Prim(6, 0, 1, 1);
    CorDe(RGBA(170, 230, 255, 70));
    for (int i = 0; i < 32; i++) {
        float vel = 18.0f + (float)((i * 37) % 23);
        float y = (float)A + 40.0f - fmodf(t * vel + (float)(i * 53), (float)A + 80.0f);
        float x = fmodf((float)(i * 97), (float)L) + 14.0f * sinf(t * 0.9f + (float)i);
        float tam = 8.0f + (float)((i * 13) % 14);
        Pedaco(x, y, tam, tam, 112, 48, 16, 16);
    }
    Fechar();
}

/* o anel girando (o logo do PRDS): 12 pedaços com as cores correndo */
static void Anel(float cx, float cy, float t)
{
    Abrir();
    MisturaNormal();
    Prim(3, 1, 0, 1);
    for (int i = 0; i < 12; i++) {
        float a0 = t * 1.4f + (float)i * (6.2831853f / 12.0f), a1 = a0 + 6.2831853f / 12.0f - 0.08f;
        float r0 = 22.0f, r1 = 36.0f;
        float brilho = 0.5f + 0.5f * sinf(t * 4.0f - (float)i * 0.6f);
        u32 c = Matiz((float)i / 12.0f + t * 0.05f, (int)(60.0f + 68.0f * brilho));
        float x00 = cx + r0 * cosf(a0), y00 = cy + r0 * sinf(a0), x01 = cx + r1 * cosf(a0), y01 = cy + r1 * sinf(a0);
        float x10 = cx + r0 * cosf(a1), y10 = cy + r0 * sinf(a1), x11 = cx + r1 * cosf(a1), y11 = cy + r1 * sinf(a1);
        Ponto(x00, y00, c);
        Ponto(x01, y01, c);
        Ponto(x11, y11, c);
        Ponto(x00, y00, c);
        Ponto(x11, y11, c);
        Ponto(x10, y10, c);
    }
    Fechar();
}

/* o painel de vidro com o brilho em cima */
static void Painel(float x0, float y0, float x1, float y1)
{
    Abrir();
    MisturaNormal();
    Prim(4, 1, 0, 1);
    Ponto(x0, y0, RGBA(200, 235, 255, 34));
    Ponto(x1, y0, RGBA(200, 235, 255, 34));
    Ponto(x0, y1, RGBA(120, 190, 230, 14));
    Ponto(x1, y1, RGBA(120, 190, 230, 14));
    Prim(4, 1, 0, 1);
    Ponto(x0, y0, RGBA(255, 255, 255, 44));
    Ponto(x1, y0, RGBA(255, 255, 255, 44));
    Ponto(x0, y0 + 60.0f, RGBA(255, 255, 255, 0));
    Ponto(x1, y0 + 60.0f, RGBA(255, 255, 255, 0));
    Prim(6, 0, 0, 1);
    Ponto(x0, y0, RGBA(230, 250, 255, 100));
    Ponto(x1, y0 + 2.0f, RGBA(230, 250, 255, 100));
    Prim(6, 0, 0, 1);
    Ponto(x0, y1 - 2.0f, RGBA(0, 20, 50, 60));
    Ponto(x1, y1, RGBA(0, 20, 50, 60));
    Fechar();
}

/* a barra do item escolhido, pulsando */
static void Barra(float x0, float y0, float x1, float y1, float t)
{
    float p = 0.5f + 0.5f * sinf(t * 5.0f);
    Abrir();
    MisturaNormal();
    Prim(4, 1, 0, 1);
    Ponto(x0, y0, RGBA(90, 200, 255, (int)(70.0f + 40.0f * p)));
    Ponto(x1, y0, RGBA(40, 120, 255, (int)(40.0f + 30.0f * p)));
    Ponto(x0, y1, RGBA(20, 110, 220, (int)(70.0f + 40.0f * p)));
    Ponto(x1, y1, RGBA(10, 60, 180, (int)(40.0f + 30.0f * p)));
    Prim(4, 1, 0, 1);
    Ponto(x0, y0, RGBA(255, 255, 255, 60));
    Ponto(x1, y0, RGBA(255, 255, 255, 30));
    Ponto(x0, (y0 + y1) * 0.5f, RGBA(255, 255, 255, 6));
    Ponto(x1, (y0 + y1) * 0.5f, RGBA(255, 255, 255, 2));
    Fechar();
}

/* ------------------------------------------------------------------ o menu */

enum { ITEM_OPL, ITEM_PS2LINK, ITEM_ATUALIZAR, ITEM_MONITOR, ITEM_RES, ITEM_PING, ITEM_JOGOS, ITENS };
static const char *const s_itens[ITENS] = {
    "Reiniciar o console (volta ao OPL)",
    "Reiniciar o ps2link",
    "Atualizar o ps2link pelo PC",
    "Monitor no PC: ",
    "Resolução: ",
    "Ping na rede",
    "Jogos do PC",
};
static const int s_pronto[ITENS] = { 1, 1, 1, 1, 1, 0, 0 };
#define MENU_Y 188.0f
#define MENU_PASSO 21.0f
/* o monitor começa desligado: a gravação pelo cabo só depois do X do usuário (no SCPH-90006, em 18/11, a versão que
 * gravava desde a abertura deixou a TV preta e o console sem ping) */
static int s_monitor_ligado;
static int s_sel, s_confirma; /* s_confirma: quadros restantes para o 2º X */
static char s_aviso[96];
static int s_aviso_q;

static void Avisar(const char *s)
{
    strncpy(s_aviso, s, sizeof s_aviso - 1);
    s_aviso[sizeof s_aviso - 1] = 0;
    s_aviso_q = 180;
}

static const char *Conf(int n)
{
    const char *p = if_conf;
    for (int i = 0; i < n && p < if_conf + if_conf_len; i++) p += strlen(p) + 1;
    return p < if_conf + if_conf_len ? p : "?";
}

static void Desenhar(float t)
{
    char linha[96];
    Fundo(t);
    Raios(t);
    Ondas(t);
    Bolhas(t);
    Painel(36.0f, 104.0f, 604.0f, 396.0f);
    Anel(574.0f, 58.0f, t);
    {
        float y = MENU_Y + (float)s_sel * MENU_PASSO;
        Barra(46.0f, y - 3.0f, 594.0f, y + 19.0f, t);
    }

    Abrir();
    MisturaNormal();
    UsarTextura(0);
    Prim(6, 0, 1, 1);
    /* o título: as letras pulando, a cor correndo */
    {
        const char *tit = "PS2LINK";
        float x = 44.0f;
        for (int i = 0; tit[i]; i++) {
            char um[2] = { tit[i], 0 };
            float y = 26.0f + 5.0f * sinf(t * 3.0f + (float)i * 0.55f);
            Texto(x + 3.0f, y + 3.0f, 5, RGBA(0, 20, 60, 70), um);
            Texto(x, y, 5, Matiz(t * 0.12f + (float)i * 0.07f, 128), um);
            x += (float)(PASSO * 5);
        }
        TextoSombra(270.0f, 46.0f, 2, RGBA(220, 245, 255, 128), "+ PRDS");
        TextoSombra(270.0f, 70.0f, 1, RGBA(200, 230, 255, 110), "diagnóstico pela rede - SCPH-90006");
    }

    /* o estado da rede */
    Por(Por(linha, "IP do console: "), Conf(0));
    TextoSombra(56.0f, 120.0f, 2, RGBA(255, 255, 255, 128), linha);
    Por(Por(Por(Por(linha, "máscara "), Conf(1)), "   roteador "), Conf(2));
    TextoSombra(56.0f, 142.0f, 1, RGBA(200, 230, 255, 120), linha);
    {
        u32 s = s_quadros / 60u;
        Num(Por(Num(Por(linha, "Esperando o PC há "), s / 60u, 2), ":"), s % 60u, 2);
        TextoSombra(80.0f, 162.0f, 2, RGBA(170, 255, 190, 128), linha);
    }

    /* o menu */
    for (int i = 0; i < ITENS; i++) {
        float y = MENU_Y + (float)i * MENU_PASSO;
        u32 c = s_pronto[i] ? RGBA(255, 255, 255, 128) : RGBA(170, 190, 210, 90);
        if (i == s_sel) TextoSombra(52.0f, y, 2, RGBA(255, 255, 160, 128), ">");
        TextoSombra(74.0f, y, 2, c, s_itens[i]);
        if (i == ITEM_RES) TextoSombra(74.0f + (float)Largura(s_itens[i], 2), y, 2, RGBA(150, 255, 200, 128), s_nome_modo[s_modo]);
        if (i == ITEM_MONITOR)
            TextoSombra(74.0f + (float)Largura(s_itens[i], 2), y, 2, s_monitor_ligado ? RGBA(150, 255, 200, 128) : RGBA(255, 200, 140, 120),
                        s_monitor_ligado ? (s_pc_ok ? "ligado, chegando" : "ligado, sem o PC") : "desligado");
        if (!s_pronto[i]) Texto(74.0f + (float)Largura(s_itens[i], 2) + 12.0f, y + 4.0f, 1, RGBA(255, 200, 120, 110), "(em breve)");
    }
    if (s_modo_teste > 0) {
        Por(Num(Por(linha, "Está vendo? Aperte X para manter. Volta ao 480i em "), (unsigned)(s_modo_teste / 60 + 1), 1), " s.");
        TextoSombra(74.0f, 336.0f, 1, RGBA(255, 230, 120, 128), linha);
    } else if (s_confirma > 0) TextoSombra(74.0f, 336.0f, 1, RGBA(255, 230, 120, 128), "Aperte X de novo para confirmar.");
    else if (s_sel == ITEM_OPL) TextoSombra(74.0f, 336.0f, 1, RGBA(200, 230, 255, 110), "Com um disco na bandeja, o console abre o disco no lugar do OPL.");
    else if (s_sel == ITEM_ATUALIZAR) TextoSombra(74.0f, 336.0f, 1, RGBA(200, 230, 255, 110), "Carrega o PS2LINK.ELF mais novo do PC pelo cabo (o do pendrive não muda).");
    else if (s_sel == ITEM_MONITOR) TextoSombra(74.0f, 336.0f, 1, RGBA(200, 230, 255, 110), "Antes, abra no PC: python tools/prds/monitor_ps2.py");
    else if (s_sel == ITEM_RES) TextoSombra(74.0f, 336.0f, 1, RGBA(200, 230, 255, 110), "480p, 720p e 1080i só saem pelo cabo componente (YPbPr), numa TV que aceite.");
    if (s_aviso_q > 0) TextoSombra(74.0f, 352.0f, 1, RGBA(255, 210, 150, 128), s_aviso);
    TextoSombra(56.0f, 372.0f, 1, RGBA(190, 220, 245, 110),
                s_pad_ok ? "Cima/baixo: escolher    X: confirmar" : "Controle 1 não encontrado: o menu fica parado.");

    /* a faixa de baixo, correndo */
    {
        const char *f = "PS2LINK + PRDS   *   Abra o Studio no PC e mande o jogo pelo cabo   *   O console está pronto para "
                        "receber programas pela rede   *   ";
        float lf = (float)Largura(f, 2);
        float x = (float)L - fmodf(t * 70.0f, lf + (float)L);
        Texto(x, 416.0f, 2, RGBA(220, 240, 255, 110), f);
    }
    Fechar();

    /* o LED de "pronto" e o brilho das pontas da barra, somando */
    Abrir();
    MisturaSomar();
    UsarTextura(1);
    Prim(6, 0, 1, 1);
    {
        float p = 0.5f + 0.5f * sinf(t * 4.0f);
        CorDe(RGBA(80, 255, 120, (int)(60.0f + 68.0f * p)));
        Pedaco(52.0f, 160.0f, 20.0f, 20.0f, 96, 48, 16, 16);
        CorDe(RGBA(200, 255, 210, 128));
        Pedaco(57.0f, 165.0f, 10.0f, 10.0f, 96, 48, 16, 16);
    }
    Fechar();
}

/* ------------------------------------------------------------------ o monitor: a imagem para o PC */

/* A tela mostrada vai para a RAM do EE a partir de 0x100000 (a área do jogo, livre enquanto o ps2link espera; a tela
 * para antes de um programa chegar), reduzida à metade em 16 bits, e é gravada no PC pelo host: do ps2link (o mesmo
 * caminho do ps2engine.log, provado no SCPH-90006 em 18/11; o dumpmem do ps2client não trazia dado nenhum). O PC roda
 * o ps2client listen numa pasta (tools/prds/monitor_ps2.py) e lê o prds_monitor.bin. O formato (little-endian):
 *   0x00 "PRDS"  0x04 a sequência (u32)  0x08 a largura  0x0C a altura  0x10 o formato (2 = 16 bits, o PSMCT16)
 *   0x14 os bytes da imagem  0x40 a imagem (linha a linha)  depois da imagem: a sequência de novo (u32)
 * O PC aceita a cópia só com as duas sequências iguais (sem pegar um arquivo pela metade).
 * A gravação é feita na própria thread da tela, por isso o retrato é pequeno (cerca de 140 KB no 480i) e vai duas vezes
 * por segundo: a animação para só enquanto ele vai pelo cabo. Uma thread separada caía; a causa provável era a mesma das
 * outras quedas de 18/11 (o programa passava por cima da pilha do ps2link, ver PACOTE_ENDERECO) e a thread pode voltar
 * depois de provada no console. */
#define MONITOR_BASE 0x00100000u
#define MONITOR_DADOS (MONITOR_BASE + 0x40u)
#define MONITOR_CRU 0x00400000u /* a tela inteira, lida do GS, antes de reduzir */
#define MONITOR_PASSO 30        /* um retrato a cada 30 quadros: 2 por segundo */
static u32 s_monitor_seq;

static void MonitorRetratar(int endereco)
{
    u32 l = s_frame.width, a = s_frame.height, psm = s_frame.psm;
    u32 ml = l / 2u, ma = a / 2u, bytes = ml * ma * 2u;
    ps2_screenshot((void *)MONITOR_CRU, (unsigned)endereco / 64u, 0, 0, l, a, psm);
    /* a metade em 16 bits (um pixel de cada quatro): 5 bits de R, G e B, como o PSMCT16 do GS */
    u16 *d = (u16 *)MONITOR_DADOS;
    if (psm == GS_PSM_16) {
        const u16 *s = (const u16 *)MONITOR_CRU;
        for (u32 y = 0; y < ma; y++)
            for (u32 x = 0; x < ml; x++) *d++ = s[(y * 2u) * l + x * 2u];
    } else {
        const u32 *s = (const u32 *)MONITOR_CRU;
        for (u32 y = 0; y < ma; y++)
            for (u32 x = 0; x < ml; x++) {
                u32 p = s[(y * 2u) * l + x * 2u];
                *d++ = (u16)(((p >> 3) & 31u) | (((p >> 11) & 31u) << 5) | (((p >> 19) & 31u) << 10));
            }
    }
    u32 *cab = (u32 *)MONITOR_BASE;
    s_monitor_seq++;
    cab[0] = 0x53445250u; /* "PRDS" */
    cab[1] = s_monitor_seq;
    cab[2] = ml;
    cab[3] = ma;
    cab[4] = 2u;
    cab[5] = bytes;
    *(u32 *)(MONITOR_DADOS + bytes) = s_monitor_seq;
    int fd = open("host:prds_monitor.bin", O_WRONLY | O_CREAT | O_TRUNC);
    int ok = 0;
    if (fd >= 0) {
        ok = write(fd, (const void *)MONITOR_BASE, 0x40u + bytes + 4u) == (int)(0x40u + bytes + 4u);
        close(fd);
    }
    s_pc_ok = ok;
}

/* ------------------------------------------------------------------ o laço */

static void Acao(int item)
{
    if (!s_pronto[item]) {
        Avisar("Esta opção ainda não foi feita: vem na próxima versão.");
        return;
    }
    if (item == ITEM_MONITOR) {
        s_monitor_ligado = !s_monitor_ligado;
        s_pc_ok = 0;
        return;
    }
    if (item == ITEM_RES) {
        /* o próximo modo; fora do 480i, volta sozinho em 10 s se o usuário não confirmar (a TV pode não mostrar) */
        int m = (s_modo + 1) % MODOS;
        VideoModo(m);
        s_modo_teste = m == MODO_480I ? 0 : 600;
        return;
    }
    if (item == ITEM_ATUALIZAR) {
        /* o PC precisa estar oferecendo o PS2LINK.ELF (o ps2client listen do monitor, na pasta dele) */
        int fd = open("host:PS2LINK.ELF", O_RDONLY);
        if (fd < 0) {
            Avisar("O PC não oferece o PS2LINK.ELF: abra o monitor do PRDS no PC.");
            s_confirma = 0;
            return;
        }
        close(fd);
    }
    if (s_confirma <= 0) {
        s_confirma = 150;
        return;
    }
    s_confirma = 0;
    /* daqui em diante a tela não volta: fecha o controle, o retrato e o vsync antes de trocar de programa */
    PadFechar();
    VideoDesligar();
    s_estado = 0;
    if (item == ITEM_ATUALIZAR) {
        /* o elf-loader do ps2sdk põe um carregador no alto da RAM, lê o ELF novo pelo host: (os módulos do IOP de agora,
         * sem zerar o IOP) por cima deste e o executa; o ps2link novo começa do zero (o IP e a tela dele) */
        LoadELFFromFile("host:PS2LINK.ELF", 0, NULL);
        pkoReset(); /* só chega aqui se o carregamento falhou: volta ao ps2link de agora */
    } else if (item == ITEM_OPL) {
        /* o boot de novo pela BIOS, sem cortar a energia (provado no SCPH-90006 em 18/11: o controle sem fio
         * continuou ligado). O carregador do cartão de memória do usuário abre o OPL; com disco na bandeja, o disco */
        SifExitRpc();
        LoadExecPS2("rom0:OSDSYS", 0, NULL);
    } else {
        pkoReset();
    }
}

void Prds_TelaRodar(void)
{
    s_thread = GetThreadId();
    s_estado = 0;
    s_quadros = 0;
    s_sel = 0;
    s_confirma = 0;
    s_aviso_q = 0;
    s_monitor_ligado = 0;
    s_pc_ok = 0;
    if (!VideoLigar()) return;
    ChangeThreadPriority(s_thread, 100); /* abaixo da thread de comandos (20): o PC sempre passa na frente */
    s_estado = 1;

    u32 antes = 0;
    while (s_estado == 1) {
        float t = (float)s_quadros / 60.0f;
        s_frame.address = (unsigned)s_tela[s_desenho];
        s_q = s_pac;
        s_fim = s_pac + PACOTE_QW - 2;
        s_estourou = 0;
        s_q = draw_setup_environment(s_q, 0, &s_frame, &s_z);
        s_q = draw_primitive_xyoffset(s_q, 0, 2048, 2048);
        if (s_frame.psm == GS_PSM_16) {
            /* a tela de 16 bits: o pontilhado do GS tira as faixas do degradê */
            static char matriz[16] = { -4, 2, -3, 3, 0, -2, 1, -1, -3, 3, -4, 2, 1, -1, 0, -2 };
            s_q = draw_dither_matrix(s_q, matriz);
            s_q = draw_dithering(s_q, 1);
        }
        Desenhar(t);
        s_q = draw_finish(s_q);
        FlushCache(0);
        dma_channel_send_normal(DMA_CHANNEL_GIF, s_pac, (int)(s_q - s_pac), 0, 0);
        draw_wait_finish();

        graph_wait_vsync();
        Mostrar(s_tela[s_desenho]);
        if (s_monitor_ligado && s_quadros % MONITOR_PASSO == 0) MonitorRetratar(s_tela[s_desenho]);
        s_desenho ^= 1;
        s_quadros++;
        if (s_confirma > 0) s_confirma--;
        if (s_aviso_q > 0) s_aviso_q--;
        if (s_modo_teste > 0 && --s_modo_teste == 0) {
            VideoModo(MODO_480I);
            Avisar("A TV não confirmou: voltou ao 480i.");
        }

        u32 b = PadLer(), novo = b & ~antes;
        antes = b;
        if (novo & PAD_UP) {
            s_sel = (s_sel + ITENS - 1) % ITENS;
            s_confirma = 0;
        }
        if (novo & PAD_DOWN) {
            s_sel = (s_sel + 1) % ITENS;
            s_confirma = 0;
        }
        if ((novo & PAD_CROSS) && s_modo_teste > 0) {
            s_modo_teste = 0; /* o usuário viu: o modo fica */
            novo &= ~(u32)PAD_CROSS;
        }
        if (novo & PAD_CROSS) Acao(s_sel);
        if (novo & PAD_CIRCLE) s_confirma = 0;
    }

    /* a parada pedida pela thread de comandos: devolve o console como o ps2link de fábrica deixava */
    PadFechar();
    VideoDesligar();
    init_scr();
    s_estado = 0;
    SignalSema(s_sema_parada);
}

int Prds_TelaAtiva(void)
{
    return s_estado != 0;
}

void Prds_TelaParar(void)
{
    if (s_estado != 1) return;
    if (GetThreadId() == s_thread) {
        s_estado = 0;
        return;
    }
    s_estado = 2;
    WaitSema(s_sema_parada);
}
