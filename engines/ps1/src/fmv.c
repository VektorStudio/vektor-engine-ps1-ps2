/**
 * ==============================================================================
 * PS1 ENGINE - VÍDEO GRAVADO (ver include/fmv.h)
 * ==============================================================================
 * Baseado no exemplo oficial "strvideo" do PSn00bSDK (spicyjpeg, licença MPL), com três mudanças:
 *  - um quadro fica pronto quando chega o ÚLTIMO pedaço dele (o exemplo esperava o 1º pedaço do quadro seguinte e
 *    perdia o último quadro do vídeo);
 *  - os buffers de quadro usam as arenas das salas (não cabem 320 KB a mais na RAM do jogo);
 *  - START/X pula, há tempo limite (o CD parou) e, no autoteste, a cor de 4 pontos do último quadro é lida da VRAM e
 *    comparada com a do vídeo original (g_VideoCheck, calculada pelo Studio).
 *
 * Um setor de vídeo do .STR tem 2048 bytes: cabeçalho de 32 (magic 0x0160, tipo 0x8001, pedaço n de m, número do
 * quadro, tamanho) e 2016 bytes do quadro comprimido (psx-spx, "CDROM File Video STR Streaming and BS Picture
 * Compression"). Os setores de som XA não chegam aqui: com CdlModeRT o drive os toca direto.
 * ==============================================================================
 */

#include "fmv.h"
#include "ps1_spad_map.h"
#include "cd_stream.h"
#include "scene_manager.h"
#include <psxapi.h>
#include <psxcd.h>
#include <psxetc.h>
#include <psxgpu.h>
#include <psxpress.h>
#include <stdio.h>
#include <string.h>

#define FMV_WIDTH 320
#define FMV_HEIGHT 240
#define SLICE_WORDS (16 * FMV_HEIGHT / 2) /* uma fatia de 16 pixels de largura, 16 bits por pixel */

typedef struct {
    uint16_t magic;        /* sempre 0x0160 */
    uint16_t type;         /* 0x8001 = quadro do MDEC */
    uint16_t sector_id;    /* pedaço deste quadro (0 = o primeiro) */
    uint16_t sector_count; /* quantos pedaços o quadro tem */
    uint32_t frame_id;     /* número do quadro (começa em 1) */
    uint32_t bs_length;
    uint16_t width, height;
    uint8_t bs_header[8];
    uint32_t reserved;
} StrHeader;

typedef struct {
    uint16_t width, height;
    uint32_t bs_data[0x2000];   /* quadro comprimido, como veio do CD (32 KB) */
    uint32_t mdec_data[0x8000]; /* descomprimido para o MDEC (128 KB) */
} FmvFrame;

typedef struct {
    FmvFrame *frames[2];
    int32_t frame_id;
    int32_t sectors_left;
    uint32_t dropped;
    RECT slice_pos;
    int32_t frame_width;
    volatile int8_t sector_pending, ready, ended;
    volatile int8_t cur_frame, ready_frame, cur_slice;
} FmvState;

static FmvState s_fmv;
static StrHeader s_header;                      /* o DMA do CD não escreve na pilha */
static uint32_t s_slices[2][SLICE_WORDS];
static DISPENV s_disp[2];
static DRAWENV s_draw[2];
void (*Fmv_ShotHook)(const DRAWENV *env);

void Fmv_Init(void) {
    DecDCTReset(0);
}

static void cd_sector(void) {
    CdGetSector(&s_header, sizeof(StrHeader) / 4);
    if (s_header.magic != 0x0160) {
        s_fmv.ended = 1; /* acabou o .STR (o drive já lê o arquivo seguinte) */
        return;
    }
    if (s_header.type != 0x8001) return;
    if ((int32_t)s_header.frame_id < s_fmv.frame_id) {
        s_fmv.ended = 1;
        return;
    }
    if ((int32_t)s_header.frame_id > s_fmv.frame_id) {
        if (s_fmv.sectors_left > 0) s_fmv.dropped++; /* o anterior ficou incompleto */
        s_fmv.frame_id = (int32_t)s_header.frame_id;
        s_fmv.sectors_left = s_header.sector_count;
        s_fmv.cur_frame ^= 1;
        FmvFrame *f = s_fmv.frames[(int)s_fmv.cur_frame];
        f->width = (uint16_t)((s_header.width + 15) & 0xfff0);
        f->height = (uint16_t)((s_header.height + 15) & 0xfff0);
    }
    FmvFrame *f = s_fmv.frames[(int)s_fmv.cur_frame];
    /* o bs_data tem 32 KB: cabem 16 pedaços de 2016 bytes (32.256); um pedaço além disso não é copiado */
    _Static_assert(16 * 2016 <= sizeof(((FmvFrame *)0)->bs_data), "o bs_data não cabe 16 pedaços do .STR");
    if (s_header.sector_id < 16) CdGetSector(&f->bs_data[2016 / 4 * s_header.sector_id], 2016 / 4);
    if (--s_fmv.sectors_left == 0) {
        s_fmv.ready_frame = s_fmv.cur_frame; /* chegou o último pedaço: o quadro está inteiro */
        s_fmv.ready = 1;
    }
}

static void mdec_dma(void) {
    /* o DMA do CD e o de saída do MDEC não podem andar juntos: o setor que chegou durante a fatia é lido agora */
    if (s_fmv.sector_pending) {
        cd_sector();
        s_fmv.sector_pending = 0;
    }
    LoadImage(&s_fmv.slice_pos, s_slices[(int)s_fmv.cur_slice]);
    s_fmv.cur_slice ^= 1;
    s_fmv.slice_pos.x += 16;
    if (s_fmv.slice_pos.x < s_fmv.frame_width) DecDCTout(s_slices[(int)s_fmv.cur_slice], 16 * s_fmv.slice_pos.h / 2);
}

static void cd_ready(CdlIntrResult event, uint8_t *payload) {
    (void)payload;
    if (event != CdlDataReady) return;
    if (DecDCTinSync(1)) s_fmv.sector_pending = 1;
    else cd_sector();
}

#ifdef PS1_SELFTEST_GAMEPLAY
/* média da cor de um quadrado 8x8 da VRAM (15 bits -> 0..255) */
static void sample(int16_t x, int16_t y, uint8_t out[3]) {
    static uint16_t px[64] __attribute__((aligned(4))); /* o DMA (StoreImage) move palavras de 32 bits */
    RECT r = { x, y, 8, 8 };
    StoreImage(&r, (uint32_t *)px);
    DrawSync(0);
    uint32_t sr = 0, sg = 0, sb = 0;
    for (int i = 0; i < 64; i++) {
        sr += px[i] & 31;
        sg += (px[i] >> 5) & 31;
        sb += (px[i] >> 10) & 31;
    }
    out[0] = (uint8_t)(sr * 255 / (31 * 64));
    out[1] = (uint8_t)(sg * 255 / (31 * 64));
    out[2] = (uint8_t)(sb * 255 / (31 * 64));
}

/* STRTEST: quadros certos, nenhum perdido nem recusado e a cor de 4 pontos do último quadro igual à do original */
static void report(uint32_t index, const FmvStats *st, int db) {
    const FmvVideo *v = &g_Videos[index];
    bool colors = true;
    int worst = 0;
    if (g_VideoCheck.video == (int32_t)index) {
        for (int k = 0; k < 4; k++) {
            uint8_t c[3];
            sample((int16_t)s_draw[db].clip.x + g_VideoCheck.x[k] - 4, (int16_t)s_draw[db].clip.y + g_VideoCheck.y[k] - 4, c);
            for (int ch = 0; ch < 3; ch++) {
                int d = (int)c[ch] - (int)g_VideoCheck.rgb[k][ch];
                if (d < 0) d = -d;
                if (d > worst) worst = d;
            }
            printf("PS1ENGINE:STRTEST ponto %d (%d,%d) = %d,%d,%d (original %d,%d,%d)\n", k, g_VideoCheck.x[k], g_VideoCheck.y[k],
                   c[0], c[1], c[2], g_VideoCheck.rgb[k][0], g_VideoCheck.rgb[k][1], g_VideoCheck.rgb[k][2]);
        }
        colors = worst <= 40; /* o MDEC perde detalhe (compressão) e a VRAM tem 5 bits por cor */
    }
    bool ok = st->frames == v->frames && st->dropped == 0 && st->errors == 0 && !st->timeout && colors;
    printf(ok ? "PS1ENGINE:STRTEST OK %s: %u de %u quadros, 0 perdidos, 0 recusados, cor do ultimo quadro (dif %d/255)\n"
              : "PS1ENGINE:STRTEST FAIL %s: %u de %u quadros, %u perdidos, %u recusados, tempo=%d, dif cor %d/255\n",
           v->id, (unsigned)st->frames, (unsigned)v->frames, ok ? worst : (int)st->dropped, (unsigned)st->errors, (int)st->timeout, worst);
}
#endif

bool Fmv_Play(uint32_t index, bool (*skip_pressed)(void), FmvStats *stats) {
    static FmvStats dummy;
    FmvStats *st = stats ? stats : &dummy;
    memset(st, 0, sizeof(*st));
    if (index >= g_VideoCount) return false;
    const FmvVideo *v = &g_Videos[index];
    CdlFILE file;
    uint32_t ilba, isize;
    if (CdIndex_Find(v->cd_path, &ilba, &isize)) {
        file.size = (int)isize; /* DT-418: pelo índice do disco */
        CdIntToPos((int)ilba, &file.pos);
    } else if (!CdSearchFile(&file, v->cd_path)) {
        printf("PS1ENGINE:FMV %s nao achado no CD\n", v->cd_path);
        return false;
    }

    /* os dois quadros nas arenas das salas (160 KB em cada uma de 256 KB) */
    _Static_assert(sizeof(FmvFrame) <= SCENE_ARENA_SIZE, "AU6: o quadro do vídeo não cabe numa arena da sala");
    s_fmv.frames[0] = (FmvFrame *)SceneManager_ArenaBuffer(ARENA_A);
    s_fmv.frames[1] = (FmvFrame *)SceneManager_ArenaBuffer(ARENA_B);
    s_fmv.frame_id = 0;
    s_fmv.sectors_left = 0;
    s_fmv.dropped = 0;
    s_fmv.sector_pending = s_fmv.ready = s_fmv.ended = 0;
    s_fmv.cur_frame = s_fmv.ready_frame = s_fmv.cur_slice = 0;

    /* tela própria: dois buffers de 320x240 (os mesmos lugares da VRAM do jogo), fundo preto */
    SetDefDispEnv(&s_disp[0], 0, 0, FMV_WIDTH, FMV_HEIGHT);
    SetDefDrawEnv(&s_draw[0], 0, FMV_HEIGHT, FMV_WIDTH, FMV_HEIGHT);
    SetDefDispEnv(&s_disp[1], 0, FMV_HEIGHT, FMV_WIDTH, FMV_HEIGHT);
    SetDefDrawEnv(&s_draw[1], 0, 0, FMV_WIDTH, FMV_HEIGHT);
    for (int i = 0; i < 2; i++) {
        setRGB0(&s_draw[i], 0, 0, 0);
        s_draw[i].isbg = 1;
        s_draw[i].dtd = 0;
    }
    int db = 0;
    DrawSync(0);
    PutDrawEnv(&s_draw[0]);
    PutDrawEnv(&s_draw[1]);
    PutDispEnv(&s_disp[0]);
    s_draw[0].isbg = s_draw[1].isbg = 0; /* daqui em diante o MDEC cobre a tela inteira */

    EnterCriticalSection();
    void *old_dma = GetDMACallback(DMA_MDEC_OUT);
    DMACallback(DMA_MDEC_OUT, &mdec_dma);
    CdlCB old_ready = CdReadyCallback(&cd_ready);
    ExitCriticalSection();
    /* a tabela no scratchpad deixa a descompressão mais rápida; o lugar dela é o do mapa (P20) */
    _Static_assert(sizeof(VLC_TableV2) == SPAD_VLC_TAM, "a VLC_TableV2 mudou de tamanho: refaça o ps1_spad_map.h");
    g_spad_fase = SPAD_FASE_VIDEO; /* P01: a área é da tabela até o fim do vídeo (a subdivisão confere) */
    DecDCTvlcCopyTableV2((VLC_TableV2 *)SPAD_PTR(SPAD_VLC_INICIO));

    CdSync(0, 0);
    uint8_t mode = CdlModeRT | CdlModeSpeed; /* velocidade dupla; o drive toca os setores de som XA sozinho */
    CdControl(CdlSetmode, &mode, 0);
    CdControl(CdlReadS, &file.pos, 0);
    printf("PS1ENGINE:FMV tocando %s (%u quadros)\n", v->id, (unsigned)v->frames);

    int32_t wait_start = VSync(-1);
    while (st->frames < v->frames) {
        if (skip_pressed && v->skippable && skip_pressed()) {
            st->skipped = true;
            break;
        }
        if (!s_fmv.ready) {
            if (s_fmv.ended) break;
            if (VSync(-1) - wait_start > 120) { /* 2 s sem quadro: o CD parou */
                st->timeout = true;
                break;
            }
            continue;
        }
        FmvFrame *f = s_fmv.frames[(int)s_fmv.ready_frame];
        s_fmv.ready = 0;
        wait_start = VSync(-1);
        /* AU6 (16/11/2026, PS1-A06-ERR-001): a largura e a altura vêm do cabeçalho do .STR. Maior que a tela, a fatia
         * do MDEC (16 x altura) passava do s_slices (que tem 240 linhas) e o desenho saía da área do buffer; 0 dava a
         * fatia vazia. O quadro assim conta como recusado e não é desenhado. */
        if (f->width == 0 || f->width > FMV_WIDTH || f->height == 0 || f->height > FMV_HEIGHT) {
            st->errors++;
            continue;
        }
        VLC_Context vlc;
        if (DecDCTvlcStart(&vlc, f->mdec_data, sizeof(f->mdec_data) / 4, f->bs_data) != 0) {
            st->errors++;
            continue;
        }
        /* espera o MDEC acabar o quadro anterior, mostra o buffer dele e decodifica este no outro */
        DecDCTinSync(0);
        DecDCToutSync(0);
        DrawSync(0);
        /* s_draw[k] fica na VRAM que s_disp[k ^ 1] mostra: o quadro anterior (em s_draw[db]) vai para a tela e o
         * novo é decodificado no outro buffer */
        PutDispEnv(&s_disp[db ^ 1]);
        db ^= 1;
        SetDispMask(1);
        DecDCTin(f->mdec_data, DECDCT_MODE_16BPP);
        s_fmv.slice_pos.x = (int16_t)(s_draw[db].clip.x + (FMV_WIDTH - f->width) / 2);
        s_fmv.slice_pos.y = (int16_t)(s_draw[db].clip.y + (FMV_HEIGHT - f->height) / 2);
        s_fmv.slice_pos.w = 16;
        s_fmv.slice_pos.h = (int16_t)f->height;
        s_fmv.frame_width = s_fmv.slice_pos.x + f->width;
        DecDCTout(s_slices[(int)s_fmv.cur_slice], 16 * s_fmv.slice_pos.h / 2);
        st->frames++;
    }
    /* o último quadro decodificado vai para a tela */
    DecDCTinSync(0);
    DecDCToutSync(0);
    DrawSync(0);
    PutDispEnv(&s_disp[db ^ 1]);
    st->dropped = s_fmv.dropped;

    CdControlB(CdlPause, 0, 0);
    mode = CdlModeSpeed;
    CdControlB(CdlSetmode, &mode, 0);
    EnterCriticalSection();
    CdReadyCallback(old_ready);
    DMACallback(DMA_MDEC_OUT, (void (*)(void))old_dma);
    ExitCriticalSection();
    g_spad_fase = SPAD_FASE_JOGO; /* P01: o MDEC parou; a área volta para a subdivisão */
    printf("PS1ENGINE:FMV fim %s: %u quadros, %u perdidos, %u recusados%s%s\n", v->id, (unsigned)st->frames, (unsigned)st->dropped,
           (unsigned)st->errors, st->skipped ? ", pulado" : "", st->timeout ? ", tempo esgotado" : "");
#ifdef PS1_SELFTEST_GAMEPLAY
    report(index, st, db);
    if (Fmv_ShotHook) Fmv_ShotHook(&s_draw[db]);
#endif
    return true;
}
