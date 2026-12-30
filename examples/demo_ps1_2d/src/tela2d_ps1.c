/* A parte do PS1 da engine 2D (ver tela2d.h): o desenho pela GPU (SPRT, POLY_FT4 para o espelhado, TILE e a fonte do
 * SDK), o som pelo SPU (os blocos ADPCM na RAM de som a partir de 0x1010) e o save pelas funções de arquivo da BIOS. */
#include <stdint.h>
#include <psxgpu.h>
#include <psxapi.h>
#include <psxetc.h>
#include <psxpad.h>
#include <psxspu.h>
#include "tela2d.h"

static void BiosComeca(void);  /* DT-423: o kernel no controle das interrupções no cartão */
static void BiosTermina(void);

#define OT_LEN 2048
#define PRIM_BYTES 98304
#define SPU_INICIO 0x1010
#define VOZES 8

static DISPENV s_disp[2];
static DRAWENV s_draw[2];
static uint32_t s_ot[2][OT_LEN];
static uint8_t s_prim[2][PRIM_BYTES];
static int s_buf, s_z, s_tpage_atual, s_prims, s_faltou, s_ultimo_y;
static uint8_t *s_p;
static uint8_t s_pad[2][34];

typedef struct { uint16_t tpage, clut; int y; } T2Vram;
static T2Vram s_vram[T2_ATLAS_MAX];
static uint32_t s_som_addr[N2S_N];
static int s_voz;

static uint8_t s_card[8192] __attribute__((aligned(4)));

static void *Prim(int bytes)
{
    void *p;
    if (s_p + bytes > s_prim[s_buf] + PRIM_BYTES) { s_faltou = 1; return 0; }
    p = s_p;
    s_p += bytes;
    s_prims++;
    return p;
}

/* a ordem da lista: o primeiro pedido vai no fim da OT (a GPU anda do fim para o começo), então desenha primeiro */
static void Por(void *p)
{
    addPrim(&s_ot[s_buf][s_z], p);
    if (s_z > 0) s_z--;
}

static void Texturas(void)
{
    int a;
    for (a = 0; a < g_Atlas2dCount && a < T2_ATLAS_MAX; a++)
    {
        const T2Atlas *at = &g_Atlas2d[a];
        RECT r;
        int x = 320 + 64 * (a % 10), y = (a / 10) * 256;
        r.x = (short)x;
        r.y = (short)y;
        r.w = (short)(at->bits == 8 ? at->w / 2 : at->w / 4);
        r.h = (short)at->h;
        LoadImage(&r, (const uint32_t *)at->tex);
        DrawSync(0);
        r.x = 0;
        r.y = (short)(480 + a);
        r.w = (short)(at->bits == 8 ? 256 : 16);
        r.h = 1;
        LoadImage(&r, (const uint32_t *)at->clut);
        DrawSync(0);
        s_vram[a].tpage = (uint16_t)getTPage(at->bits == 8 ? 1 : 0, 0, x, y);
        s_vram[a].clut = (uint16_t)getClut(0, 480 + a);
        s_vram[a].y = y;
    }
}

static void Sons(void)
{
    uint32_t addr = SPU_INICIO;
    int s;
    SpuInit();
    SpuSetCommonMasterVolume(0x3FFF, 0x3FFF);
    SpuSetKey(0, 0x00FFFFFF);
    for (s = 0; s < N2S_N; s++)
    {
        s_som_addr[s] = addr;
        SpuSetTransferMode(SPU_TRANSFER_BY_DMA);
        SpuSetTransferStartAddr(addr);
        SpuWrite((const uint32_t *)g_Sons2d[s].dados, (size_t)g_Sons2d[s].tamanho);
        SpuIsTransferCompleted(SPU_TRANSFER_WAIT);
        addr += ((uint32_t)g_Sons2d[s].tamanho + 15u) & ~15u;
    }
}

void T2_Iniciar(void)
{
    int i;
    ResetGraph(0);
    SetDefDispEnv(&s_disp[0], 0, 0, T2_TELA_W, T2_TELA_H);
    SetDefDrawEnv(&s_draw[0], 0, 240, T2_TELA_W, T2_TELA_H);
    SetDefDispEnv(&s_disp[1], 0, 240, T2_TELA_W, T2_TELA_H);
    SetDefDrawEnv(&s_draw[1], 0, 0, T2_TELA_W, T2_TELA_H);
    for (i = 0; i < 2; i++)
    {
        s_draw[i].isbg = 1;
        setRGB0(&s_draw[i], 0, 0, 0);
    }
    PutDispEnv(&s_disp[0]);
    PutDrawEnv(&s_draw[0]);
    FntLoad(960, 0);
    Texturas();
    SetDispMask(1);
    Sons();
    InitPAD(s_pad[0], 34, s_pad[1], 34);
    StartPAD();
    ChangeClearPAD(0);
    /* o cartão pela BIOS, como o jogo 3D (memcard.c): os controles continuam funcionando junto */
    EnterCriticalSection();
    InitCARD(1);
    StartCARD();
    ChangeClearPAD(0);
    ExitCriticalSection();
    BiosComeca();
    _bu_init();
    BiosTermina();
}

/*
 * DT-423: o cartão com o kernel no controle das interrupções. O PSn00bSDK pendura o tratador dele no kernel
 * (HookEntryInt) e tira da BIOS a confirmação do VBlank e dos timers (ChangeClearPAD/RCnt 0): o driver de cartão da
 * BIOS fica sem o que precisa e, com a CPU no tempo do console (o Interpretador do DuckStation, o cache de instruções
 * simulado), o cartão não responde (o evento de "sem resposta" no _card_info). Durante cada operação de cartão o
 * StopCallback do SDK (como no memcard.c do jogo 3D) devolve o controle ao kernel, e o RestartCallback o pega de volta; a GPU termina antes.
 */
static void BiosComeca(void)
{
    DrawSync(0);
    StopCallback();
    EnterCriticalSection();
    StartPAD();
    StartCARD();
    ExitCriticalSection();
}

static void BiosTermina(void)
{
    RestartCallback();
}

unsigned int T2_Botoes(void)
{
    const PADTYPE *p = (const PADTYPE *)s_pad[0];
    unsigned int b = 0, apertado;
    if (p->stat != 0) return 0;
    apertado = (unsigned int)(~p->btn) & 0xFFFFu;
    if (apertado & PAD_LEFT) b |= N2B_ESQ;
    if (apertado & PAD_RIGHT) b |= N2B_DIR;
    if (apertado & PAD_UP) b |= N2B_CIMA;
    if (apertado & PAD_DOWN) b |= N2B_BAIXO;
    if (apertado & PAD_CROSS) b |= N2B_A;
    if (apertado & (PAD_SQUARE | PAD_CIRCLE)) b |= N2B_B;
    if (apertado & PAD_START) b |= N2B_START;
    if (apertado & PAD_SELECT) b |= N2B_SELECT;
    return b;
}

void T2_Comecar(void)
{
    ClearOTagR(s_ot[s_buf], OT_LEN);
    s_p = s_prim[s_buf];
    s_z = OT_LEN - 1;
    s_tpage_atual = -1;
    s_prims = 0;
    s_faltou = 0;
}

void T2_Terminar(void)
{
    DrawSync(0);
    VSync(0);
    PutDispEnv(&s_disp[s_buf]);
    PutDrawEnv(&s_draw[s_buf]);
    s_ultimo_y = s_draw[s_buf].clip.y;
    DrawOTag(s_ot[s_buf] + OT_LEN - 1);
    s_buf ^= 1;
}

void T2_LerLinha(int y, unsigned short *px)
{
    RECT r;
    DrawSync(0);
    r.x = 0;
    r.y = (short)(s_ultimo_y + y);
    r.w = T2_TELA_W;
    r.h = 1;
    StoreImage(&r, (uint32_t *)px);
    DrawSync(0);
}

int T2_ConferirAtlas(int a)
{
    static uint32_t linha[64];
    const T2Atlas *at = &g_Atlas2d[a];
    const uint8_t *b = (const uint8_t *)linha;
    RECT r;
    int i, n = at->bits == 8 ? at->w : at->w / 2;
    r.x = (short)(320 + 64 * (a % 10));
    r.y = (short)s_vram[a].y;
    r.w = (short)(n / 2);
    r.h = 1;
    StoreImage(&r, linha);
    DrawSync(0);
    for (i = 0; i < n; i++)
        if (b[i] != at->tex[i]) return 0;
    return 1;
}

int T2_ConferirSom(int s)
{
    static uint32_t buf[128];
    const uint8_t *b = (const uint8_t *)buf;
    int i, n = g_Sons2d[s].tamanho < 512 ? g_Sons2d[s].tamanho : 512;
    SpuSetTransferStartAddr(s_som_addr[s]);
    SpuRead(buf, (size_t)n);
    SpuIsTransferCompleted(SPU_TRANSFER_WAIT);
    for (i = 0; i < n; i++)
        if (b[i] != g_Sons2d[s].dados[i]) return 0;
    return 1;
}

int T2_Primitivos(void) { return s_prims; }
int T2_Faltou(void) { return s_faltou; }

/* ---------- o que o núcleo pede ---------- */

static void Tpage(int atlas)
{
    DR_TPAGE *t;
    if (s_tpage_atual == atlas) return;
    t = (DR_TPAGE *)Prim(sizeof(DR_TPAGE));
    if (!t) return;
    setDrawTPage(t, 0, 0, s_vram[atlas].tpage);
    Por(t);
    s_tpage_atual = atlas;
}

static void Sprt(int atlas, int u, int v, int w, int h, int sx, int sy, int pisca)
{
    SPRT *p;
    Tpage(atlas);
    p = (SPRT *)Prim(sizeof(SPRT));
    if (!p) return;
    setSprt(p);
    setXY0(p, sx, sy);
    setWH(p, w, h);
    setUV0(p, u, v);
    setRGB0(p, 128, 128, 128);
    p->clut = s_vram[atlas].clut;
    if (pisca) setSemiTrans(p, 1);
    Por(p);
}

void C2_Bloco(int atlas, int u, int v, int tam, int sx, int sy)
{
    if (atlas < 0 || atlas >= g_Atlas2dCount || sx >= T2_TELA_W || sy >= T2_TELA_H || sx + tam <= 0 || sy + tam <= 0) return;
    Sprt(atlas, u, v, tam, tam, sx, sy, 0);
}

void C2_Sprite(int atlas, int u, int v, int w, int h, int sx, int sy, int espelho, int pisca)
{
    POLY_FT4 *p;
    int ua, ub;
    if (atlas < 0 || atlas >= g_Atlas2dCount) return;
    if (!espelho)
    {
        Sprt(atlas, u, v, w, h, sx, sy, pisca);
        return;
    }
    /* virado: o SPRT do PS1 não vira; o POLY_FT4 com o u ao contrário (o texel u+w-1 na esquerda) */
    p = (POLY_FT4 *)Prim(sizeof(POLY_FT4));
    if (!p) return;
    if (u > 0) { ua = u + w - 1; ub = u - 1; }
    else { ua = u + w; ub = u; }
    if (ua > 255) ua = 255;
    setPolyFT4(p);
    setXY4(p, sx, sy, sx + w, sy, sx, sy + h, sx + w, sy + h);
    setUV4(p, ua, v, ub, v, ua, v + h, ub, v + h);
    setRGB0(p, 128, 128, 128);
    p->tpage = s_vram[atlas].tpage;
    p->clut = s_vram[atlas].clut;
    if (pisca) setSemiTrans(p, 1);
    Por(p);
    s_tpage_atual = -1; /* o polígono troca a página de textura da GPU */
}

void C2_Retangulo(int x, int y, int w, int h, int r, int g, int b)
{
    TILE *t;
    if (w <= 0 || h <= 0) return;
    t = (TILE *)Prim(sizeof(TILE));
    if (!t) return;
    setTile(t);
    setXY0(t, x, y);
    setWH(t, w, h);
    setRGB0(t, r, g, b);
    Por(t);
}

void C2_Texto(int x, int y, const char *s)
{
    int n = 0;
    while (s[n]) n++;
    if (s_p + (n + 2) * (int)sizeof(SPRT_8) + 16 > s_prim[s_buf] + PRIM_BYTES) { s_faltou = 1; return; }
    s_p = (uint8_t *)FntSort(&s_ot[s_buf][s_z], s_p, x, y, s);
    if (s_z > 0) s_z--;
    s_prims += n;
    s_tpage_atual = -1;
}

void C2_Som(int som)
{
    int v;
    if (som < 0 || som >= N2S_N) return;
    v = s_voz;
    s_voz = (s_voz + 1) % VOZES;
    SpuSetKey(0, 1u << v);
    SpuSetVoiceVolume(v, 0x2800, 0x2800);
    SpuSetVoicePitch(v, getSPUSampleRate(g_Sons2d[som].taxa));
    SpuSetVoiceStartAddr(v, s_som_addr[som]);
    SpuSetVoiceADSR(v, 0, 0, 0, 3, 15);
    SpuSetKey(1, 1u << v);
}

static void Caminho(char *c)
{
    const char *d = "bu00:";
    int n = 0, i;
    while (*d) c[n++] = *d++;
    for (i = 0; g_Save2dNome[i] && n < 30; i++) c[n++] = g_Save2dNome[i];
    c[n] = 0;
}

/* o save: um bloco de 8 KB com o cabeçalho "SC" e os bytes do núcleo logo depois (as funções de arquivo da BIOS: sem
 * o FASYNC são síncronas; o tamanho de read/write é múltiplo de 128) */
int C2_Salvar(const unsigned char *dados, int n)
{
    char path[32];
    int i, fd, gravou;
    for (i = 0; i < 8192; i++) s_card[i] = 0;
    for (i = 0; i < 512; i++) s_card[i] = g_Save2dCab[i];
    for (i = 0; i < n && i < 512; i++) s_card[512 + i] = dados[i];
    Caminho(path);
    BiosComeca();
    fd = open(path, 0x0002); /* escrever */
    if (fd < 0)
    {
        fd = open(path, 0x0200 | (1 << 16)); /* criar com 1 bloco */
        if (fd >= 0)
        {
            close(fd);
            fd = open(path, 0x0002);
        }
    }
    gravou = fd >= 0 ? write(fd, s_card, 8192) : -1;
    if (fd >= 0) close(fd);
    BiosTermina();
    return gravou == 8192;
}

int C2_Carregar(unsigned char *dados, int n)
{
    char path[32];
    int i, fd, leu;
    Caminho(path);
    BiosComeca();
    fd = open(path, 0x0001); /* ler */
    leu = fd >= 0 ? read(fd, s_card, 8192) : -1;
    if (fd >= 0) close(fd);
    BiosTermina();
    if (leu != 8192 || s_card[0] != 'S' || s_card[1] != 'C') return 0;
    for (i = 0; i < n; i++) dados[i] = s_card[512 + i];
    return 1;
}
