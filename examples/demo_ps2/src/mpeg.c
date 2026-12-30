/*
 * O vídeo MPEG pelo IPU (ver mpeg.h). Achado e corrigido em 2026-10-13 (DT-89): a cadeia que leva os blocos à VRAM
 * era reservada com 1 qword a menos (a tag END escrevia além do fim) e estragava a memória vizinha do malloc; o vídeo
 * travava esperando o GS (o pacote de desenho apontava para o endereço 0). Uma chamada ao IOP mudava a ordem das
 * alocações e escondia o erro (o "paliativo" antigo).
 */
#include "mpeg.h"

#define MPEG_GUARDA 4096

#include <string.h>
#include <malloc.h>
#include <kernel.h>
#include <ee_regs.h>
#include <dma.h>
#include <dma_tags.h>
#include <gif_tags.h>
#include <gs_gp.h>
#include <gs_psm.h>
#include <stdio.h>
#include <graph.h>
#include <packet.h>
#include <draw.h>
#include <draw2d.h>
#include <timer.h>
#include <libpad.h>
#include "libmpeg/libmpeg.h"
#include "som_video.h"
#include "cache.h"
#include "spr.h"

volatile int g_spr_fase = SPR_FASE_LIVRE; /* P39: a fase do scratchpad (spr.h) */

/* o estado de uma reprodução (os dois callbacks do libmpeg recebem um ponteiro para ele) */
typedef struct {
    unsigned char *fluxo;      /* o fluxo, completado até um múltiplo de 2048 */
    int tamanho, enviado;
    unsigned char *imagem;     /* o quadro decodificado: blocos de 16x16 RGBA, em ordem de macrobloco */
    MPEGSequenceInfo *info;
    packet_t *transferir;      /* a cadeia de DMA que manda os blocos para a VRAM */
    int vram, largura_buffer;  /* onde o quadro fica na VRAM (em blocos de 64 palavras) */
    int para_vram;             /* 1 = monta a cadeia para a VRAM (Mpeg_Tocar); 0 = quadro a quadro (Mpeg_Proximo) */
    unsigned int *linear;      /* o quadro em linhas (só no quadro a quadro) */
    int emprestada;            /* 1 = a imagem é a memória emprestada (não é liberada) */
    unsigned char *arena;      /* os 3 quadros do decodificador (MPEG_UsarArena) */
    int arena_emprestada, fluxo_emprestado;
} Estado;

/* a memória emprestada para o quadro (Mpeg_EmprestarMemoria): o pacote de desenho do jogo, parado enquanto o vídeo toca */
static unsigned char *s_emp;
static int s_emp_tam;
static char s_erro[96];

void Mpeg_EmprestarMemoria(void *p, int bytes)
{
    s_emp = (unsigned char *)p;
    s_emp_tam = p ? bytes : 0;
}

const char *Mpeg_Erro(void) { return s_erro; }

/* a largura e a altura do cabeçalho da sequência (00 00 01 B3: 12 bits cada); 0 = não achou */
static int LadosDoCabecalho(const unsigned char *d, int n, int *l, int *a)
{
    for (int i = 0; i + 7 < n && i < 4096; i++)
        if (d[i] == 0 && d[i + 1] == 0 && d[i + 2] == 1 && d[i + 3] == 0xB3) {
            *l = (d[i + 4] << 4) | (d[i + 5] >> 4);
            *a = ((d[i + 5] & 0x0F) << 8) | d[i + 6];
            return *l > 0 && *a > 0;
        }
    return 0;
}

/* o libmpeg pede mais fluxo: manda o próximo pedaço de 2048 bytes ao IPU; 0 = acabou */
static int MandarFluxo(void *p)
{
    Estado *e = (Estado *)p;
    if (e->enviado >= e->tamanho) return 0;
    dma_channel_wait(DMA_CHANNEL_toIPU, 0);
    dma_channel_send_normal(DMA_CHANNEL_toIPU, e->fluxo + e->enviado, 2048 >> 4, 0, 0);
    e->enviado += 2048;
    return 1;
}

/* para os canais 3 e 4 (IPU <-> memória) e reinicia o IPU: depois do fim do vídeo nada pode continuar escrevendo no
 * quadro ou lendo o fluxo, que vão ser liberados (o mesmo jeito de parar do _ipu_suspend do libmpeg) */
static void PararIpu(void)
{
    int intr = DIntr();
    u32 enabler = *R_EE_D_ENABLER;
    *R_EE_D_ENABLEW = enabler | 0x10000;
    EE_SYNCL();
    *R_EE_D4_CHCR &= ~0x100;
    *R_EE_D3_CHCR &= ~0x100;
    *R_EE_D_ENABLEW = enabler;
    if (intr) EIntr();
    *R_EE_IPU_CTRL = 1u << 30; /* RST */
    while (*R_EE_IPU_CTRL & 0x80000000u)
        ;
}

/* o libmpeg achou o cabeçalho da sequência: reserva o quadro e monta a cadeia que leva cada macrobloco à VRAM */
static void *Sequencia(void *p, MPEGSequenceInfo *si)
{
    Estado *e = (Estado *)p;
    e->info = si;
    /* a imagem já foi reservada no Abrir (pelo cabeçalho lido antes): devolver 0 aqui travaria o libmpeg */
    if (!e->imagem) return 0;
    e->largura_buffer = (si->m_Width + 63) >> 6;
    if (!e->para_vram || !e->transferir) return e->imagem;
    qword_t *q = e->transferir->data;
    DMATAG_CNT(q, 3, 0, 0, 0);
    q++;
    PACK_GIFTAG(q, GIF_SET_TAG(2, 0, 0, 0, 0, 1), GIF_REG_AD);
    q++;
    PACK_GIFTAG(q, GS_SET_TRXREG(16, 16), GS_REG_TRXREG);
    q++;
    PACK_GIFTAG(q, GS_SET_BITBLTBUF(0, 0, 0, e->vram, e->largura_buffer, GS_PSM_32), GS_REG_BITBLTBUF);
    q++;
    unsigned char *bloco = e->imagem;
    for (int y = 0; y < si->m_Height; y += 16) {
        for (int x = 0; x < si->m_Width; x += 16, bloco += 1024) {
            DMATAG_CNT(q, 4, 0, 0, 0);
            q++;
            PACK_GIFTAG(q, GIF_SET_TAG(2, 0, 0, 0, 0, 1), GIF_REG_AD);
            q++;
            PACK_GIFTAG(q, GS_SET_TRXPOS(0, 0, x, y, 0), GS_REG_TRXPOS);
            q++;
            PACK_GIFTAG(q, GS_SET_TRXDIR(0), GS_REG_TRXDIR);
            q++;
            PACK_GIFTAG(q, GIF_SET_TAG(64, 1, 0, 0, 2, 0), 0); /* 64 qwords de imagem (16x16x4 bytes) */
            q++;
            DMATAG_REF(q, 64, (unsigned)bloco, 0, 0, 0);
            q++;
        }
    }
    DMATAG_END(q, 0, 0, 0, 0);
    q++;
    e->transferir->qwc = q - e->transferir->data;
    return e->imagem;
}

/* desenha o quadro que está na VRAM esticado na tela inteira */
static void Desenhar(Estado *e, framebuffer_t *frame, zbuffer_t *z)
{
    static packet_t *p;
    if (!p) p = packet_init(64, PACKET_NORMAL);
    qword_t *q = p->data;
    texbuffer_t tex = { .address = (unsigned)(e->vram * 64), .width = (unsigned)(e->largura_buffer * 64), .psm = GS_PSM_32 };
    tex.info.width = draw_log2(e->info->m_Width);
    tex.info.height = draw_log2(e->info->m_Height);
    tex.info.components = TEXTURE_COMPONENTS_RGB;
    tex.info.function = TEXTURE_FUNCTION_DECAL;
    clutbuffer_t clut = { .address = 0, .psm = 0, .storage_mode = CLUT_STORAGE_MODE1, .start = 0, .load_method = CLUT_NO_LOAD };
    lod_t lod = { .calculation = LOD_USE_K, .max_level = 0, .mag_filter = LOD_MAG_LINEAR, .min_filter = LOD_MIN_LINEAR, .l = 0, .k = 0.0f };
    texwrap_t wrap = { .horizontal = WRAP_CLAMP, .vertical = WRAP_CLAMP, .minu = 0, .maxu = 0, .minv = 0, .maxv = 0 };
    atest_t at = { .enable = DRAW_DISABLE, .method = ATEST_METHOD_ALLPASS, .compval = 0, .keep = ATEST_KEEP_FRAMEBUFFER };
    dtest_t dt = { .enable = DRAW_DISABLE, .pass = DRAW_DISABLE };
    ztest_t zt = { .enable = DRAW_ENABLE, .method = ZTEST_METHOD_ALLPASS };
    q = draw_pixel_test(q, 0, &at, &dt, &zt);
    /* o quadro do vídeo fica na área do zbuffer (32 bits): o retângulo não pode gravar o Z, senão apaga a textura que
     * ele mesmo está lendo (no PS2 de verdade e no Play!, a tela sai preta) */
    zbuffer_t zsem = *z;
    zsem.mask = 1;
    q = draw_zbuffer(q, 0, &zsem);
    q = draw_texture_sampling(q, 0, &lod);
    q = draw_texture_wrapping(q, 0, &wrap);
    q = draw_texturebuffer(q, 0, &tex, &clut);
    texrect_t r;
    memset(&r, 0, sizeof r);
    r.color.r = r.color.g = r.color.b = 0x80;
    r.color.a = 0x80;
    r.color.q = 1.0f;
    r.v0.x = -(float)frame->width / 2;
    r.v0.y = -(float)frame->height / 2;
    r.v1.x = (float)frame->width / 2 - 1;
    r.v1.y = (float)frame->height / 2 - 1;
    r.t0.u = 0;
    r.t0.v = 0;
    r.t1.u = (float)e->info->m_Width;
    r.t1.v = (float)e->info->m_Height;
    q = draw_rect_textured(q, 0, &r);
    /* volta a gravar o Z (o jogo limpa o zbuffer a cada quadro) */
    zbuffer_t zb = *z;
    zb.mask = 0;
    q = draw_zbuffer(q, 0, &zb);
    q = draw_finish(q);
    dma_channel_wait(DMA_CHANNEL_GIF, 0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, p->data, q - p->data, 0, 0);
    draw_wait_finish();
}

/* 07/11/2026: o fluxo que o chamador já leu num lugar que dá (Mpeg_FluxoNoLugar): usado sem copiar */
static unsigned char *s_fluxo_no_lugar;

void Mpeg_FluxoNoLugar(void *p) { s_fluxo_no_lugar = (unsigned char *)p; }

/* 07/11/2026: um 2º empréstimo, só para a arena do decodificador (Mpeg_EmprestarArena) */
static unsigned char *s_emp_arena;
static int s_emp_arena_tam;

void Mpeg_EmprestarArena(void *p, int bytes)
{
    s_emp_arena = (unsigned char *)p;
    s_emp_arena_tam = p ? bytes : 0;
}

/* prepara o fluxo e o libmpeg (comum ao Mpeg_Tocar e ao Mpeg_Abrir) */
static int Abrir(Estado *e, const void *dados, int tamanho)
{
    s_erro[0] = 0;
    if (!dados || tamanho < 16) return 0;
    /* P39: o libmpeg escreve no scratchpad (spr.h); com a área na fase do jogo, o vídeo não abre (antes de pedir memória) */
    if (g_spr_fase == SPR_FASE_JOGO) {
        snprintf(s_erro, sizeof s_erro, "o scratchpad esta com o jogo (spr.h)");
        return 0;
    }
    /* a memória do quadro antes de começar: o libmpeg trava se o pedido dela falhar no meio. Vem da memória emprestada
     * (o pacote de desenho do jogo, parado durante o vídeo) se couber; senão, do heap; sem nenhuma, o vídeo não toca */
    int l = 0, a = 0;
    if (!LadosDoCabecalho((const unsigned char *)dados, tamanho, &l, &a)) {
        snprintf(s_erro, sizeof s_erro, "o fluxo nao tem o cabecalho da sequencia MPEG");
        return 0;
    }
    /* FR7 (21/11/2026, a revisão dos agy): o IPU entrega macroblocos inteiros de 16 x 16 e a cadeia para a VRAM anda de 16
     * em 16 até cobrir o quadro; com um lado do cabeçalho fora do múltiplo de 16 (200, por exemplo), a imagem e a cadeia
     * contadas pelo lado cru ficavam pequenas. Os lados vão para o múltiplo de 16 de cima (os de hoje já são). */
    l = (l + 15) & ~15;
    a = (a + 15) & ~15;
    int bytes = l * a * 4 + MPEG_GUARDA;
    int arena = (int)((MPEG_TamanhoArena(l, a) + 63) & ~63u); /* os 3 quadros do decodificador (1,3 MB em 640x448) */
    int fluxo = (tamanho + 4 + 2047) & ~2047;
    int usado = (bytes + 63) & ~63;
    if (s_emp && s_emp_tam >= usado) {
        dma_channel_wait(DMA_CHANNEL_GIF, 0); /* o pacote não pode estar indo para o GS */
        dma_channel_wait(DMA_CHANNEL_VIF1, 0);
        e->imagem = s_emp;
        e->emprestada = 1;
    } else e->imagem = (unsigned char *)memalign(64, (size_t)bytes);
    if (!e->imagem) {
        snprintf(s_erro, sizeof s_erro, "sem memoria para o quadro de %dx%d (%d KB)", l, a, bytes / 1024);
        return 0;
    }
    /* a arena do libmpeg e o fluxo também vêm do empréstimo, no que couber depois da imagem; senão, do heap */
    if (e->emprestada && s_emp_tam >= usado + arena) {
        e->arena = s_emp + usado;
        e->arena_emprestada = 1;
        usado += arena;
    } else if (s_emp_arena && s_emp_arena_tam >= arena) {
        e->arena = s_emp_arena;
        e->arena_emprestada = 1;
    } else e->arena = (unsigned char *)memalign(64, (size_t)arena);
    if (!e->arena) {
        snprintf(s_erro, sizeof s_erro, "sem memoria para o decodificador de %dx%d (%d KB)", l, a, arena / 1024);
        if (!e->emprestada) free(e->imagem);
        e->imagem = 0;
        return 0;
    }
    MPEG_UsarArena(e->arena, (unsigned int)arena);
    if (s_fluxo_no_lugar == (const unsigned char *)dados) {
        e->fluxo = s_fluxo_no_lugar;
        e->fluxo_emprestado = 1;
    } else if (e->emprestada && s_emp_tam >= usado + fluxo) {
        e->fluxo = s_emp + usado;
        e->fluxo_emprestado = 1;
    }
    memset(e->imagem + l * a * 4, 0xA5, MPEG_GUARDA); /* a área de guarda (o autoteste confere que o IPU não escreveu fora) */
    Cache_ParaDma(e->imagem, (unsigned)bytes); /* P22: o fim é o último byte (cache.h) */
    if (e->para_vram) {
        e->transferir = packet_init(5 + 6 * (l >> 4) * (a >> 4), PACKET_NORMAL); /* 4 do começo, 6 por bloco e a tag END */
        if (!e->transferir) {
            snprintf(s_erro, sizeof s_erro, "sem memoria para a cadeia do quadro");
            if (!e->emprestada) free(e->imagem);
            if (!e->arena_emprestada) free(e->arena);
            e->imagem = 0;
            e->arena = 0;
            e->fluxo = 0;
            return 0;
        }
    }
    /* o IPU recebe o fluxo em pedaços de 2048 bytes: completa com o código de fim de sequência e zeros */
    e->tamanho = fluxo;
    if (!e->fluxo) e->fluxo = (unsigned char *)memalign(64, e->tamanho);
    if (!e->fluxo) {
        snprintf(s_erro, sizeof s_erro, "sem memoria para o fluxo (%d KB)", fluxo / 1024);
        /* FR7: devolve o que já foi pedido (como na falha da cadeia, acima) */
        if (e->transferir) packet_free(e->transferir);
        e->transferir = 0;
        if (!e->emprestada) free(e->imagem);
        if (!e->arena_emprestada) free(e->arena);
        e->imagem = 0;
        e->arena = 0;
        return 0;
    }
    s_fluxo_no_lugar = 0;
    if (e->fluxo != (const unsigned char *)dados) memcpy(e->fluxo, dados, (size_t)tamanho);
    memset(e->fluxo + tamanho, 0, (size_t)(e->tamanho - tamanho));
    e->fluxo[tamanho + 2] = 0x01;
    e->fluxo[tamanho + 3] = 0xB7;
    FlushCache(0);
    dma_channel_initialize(DMA_CHANNEL_toIPU, NULL, 0);
    static s64 pts_atual;
    Spr_Pegar(SPR_FASE_VIDEO); /* P39: não falha aqui (o começo do Abrir já recusou a fase do jogo) */
    MPEG_Initialize(MandarFluxo, e, Sequencia, e, &pts_atual);
    return 1;
}

/* mede o último quadro (as cores e a área de guarda), para o libmpeg e o IPU e libera tudo */
static void Fechar(Estado *e, MpegResultado *res)
{
    if (e->info && e->imagem) {
        res->largura = e->info->m_Width;
        res->altura = e->info->m_Height;
        /* o pixel do meio: o macrobloco dele e a posição dentro (o IPU escreveu por DMA: tira da cache antes de ler) */
        int x = res->largura / 2, y = res->altura / 2, mbw = res->largura >> 4;
        unsigned char *px = e->imagem + ((y >> 4) * mbw + (x >> 4)) * 1024 + ((y & 15) * 16 + (x & 15)) * 4;
        int bytes = ((res->largura + 15) & ~15) * ((res->altura + 15) & ~15) * 4; /* FR7: a guarda depois dos macroblocos inteiros, como no Abrir */
        /* P22 (B14): com "+ bytes + MPEG_GUARDA" a linha de 64 bytes depois do buffer (de outro dono no malloc) também era
         * descartada sem gravar; o cache.h passa o último byte */
        Cache_DoDma(e->imagem, (unsigned)(bytes + MPEG_GUARDA));
        res->r = px[0];
        res->g = px[1];
        res->b = px[2];
        int nmb = mbw * (res->altura >> 4);
        unsigned char *pf = e->imagem + (nmb - 1) * 1024 + (8 * 16 + 8) * 4;
        res->rf = pf[0];
        res->gf = pf[1];
        res->bf = pf[2];
        res->fora = 0;
        for (int i = 0; i < MPEG_GUARDA; i++) res->fora += e->imagem[bytes + i] != 0xA5;
    }
    if (e->fluxo) {
        MPEG_Destroy();
        PararIpu();
        Spr_Soltar(SPR_FASE_VIDEO); /* P39 */
    }
    dma_channel_wait(DMA_CHANNEL_GIF, 0);
    if (e->transferir) packet_free(e->transferir);
    if (!e->emprestada) free(e->imagem);
    if (!e->arena_emprestada) free(e->arena);
    if (!e->fluxo_emprestado) free(e->fluxo);
    MPEG_UsarArena(0, 0);
    free(e->linear);
    memset(e, 0, sizeof *e);
}

int Mpeg_Tocar(const void *dados, int tamanho, const unsigned char *som, int som_tam, framebuffer_t *frame, zbuffer_t *z,
               u32 (*botoes)(void), int sem_esperar, int *pulou, MpegResultado *res)
{
    Quadro_Esperar(); /* DT-303: o vídeo usa a memória do 2º pacote do quadro (Mpeg_EmprestarMemoria) */
    memset(res, 0, sizeof *res);
    *pulou = 0;
    Estado e;
    memset(&e, 0, sizeof e);
    /* o quadro fica na área do zbuffer (o vídeo não usa o z; o jogo limpa o z a cada quadro depois). Com o zbuffer de 16
     * bits (PS2_TELA16), a área dele tem metade do tamanho de um quadro de 640x448 em 32 bits: o quadro vai para a VRAM
     * livre do fim (reservada só durante o vídeo e devolvida no fim; sem espaço, o vídeo não toca) */
#ifdef PS2_TELA16
    (void)z;
    int reserva = graph_vram_allocate(640, 448, GS_PSM_32, GRAPH_ALIGN_PAGE);
    if (reserva < 0) return 0;
    e.vram = reserva / 64;
#else
    e.vram = (int)(z->address / 64);
#endif
    e.para_vram = 1;
    if (!Abrir(&e, dados, tamanho)) {
        Fechar(&e, res);
#ifdef PS2_TELA16
        graph_vram_free(reserva);
#endif
        return 0;
    }
    if (som) SomVideo_Abrir(som, som_tam); /* o som do vídeo (.ogg à parte: o .m2v não tem som) */
    s64 pts = 0;
    int tocou = 0, segurando = botoes && (botoes() & (PAD_START | PAD_CROSS)) != 0;
    u64 passou = 0;
    u32 antes = cpu_ticks();
    while (MPEG_Picture(e.imagem, &pts)) {
        tocou = 1;
        res->quadros++;
        SomVideo_Alimentar();
        dma_channel_wait(DMA_CHANNEL_GIF, 0);
        dma_channel_send_chain(DMA_CHANNEL_GIF, e.transferir->data, e.transferir->qwc, 0, 0);
        dma_channel_wait(DMA_CHANNEL_GIF, 0);
        Desenhar(&e, frame, z);
        /* o ritmo do vídeo: o tempo de cada quadro (ms) vem no cabeçalho da sequência; o relógio é o do EE */
        u64 por_quadro = (u64)(e.info && e.info->m_MSPerFrame > 0 ? e.info->m_MSPerFrame : 33) * 294912ull;
        if (som) SomVideo_SincQuadro(res->quadros, (unsigned)(por_quadro * 1000ull / 294912ull)); /* P31 */
        while (!sem_esperar) {
            u32 agora = cpu_ticks();
            passou += (u32)(agora - antes);
            antes = agora;
            if (passou >= por_quadro * (u64)res->quadros) break;
            SomVideo_Alimentar();
            graph_wait_vsync();
        }
        if (botoes) {
            u32 b = botoes() & (PAD_START | PAD_CROSS);
            if (!b) segurando = 0;
            else if (!segurando) {
                *pulou = 1;
                break;
            }
        }
    }
    if (som) SomVideo_Fechar();
    Fechar(&e, res);
#ifdef PS2_TELA16
    graph_vram_free(reserva);
#endif
    return tocou;
}

/* ------------------------------------------------------------------ uma imagem parada na VRAM (a abertura, M12) */

static int s_img_aberta, s_img_reserva = -1, s_img_vram, s_img_lbuf, s_img_l, s_img_a;

void Mpeg_ImagemFechar(void)
{
    if (s_img_reserva >= 0) graph_vram_free(s_img_reserva);
    s_img_reserva = -1;
    s_img_aberta = 0;
}

int Mpeg_ImagemAbrir(const void *dados, int tamanho, const zbuffer_t *z, int *largura, int *altura)
{
    Mpeg_ImagemFechar();
    Quadro_Esperar(); /* a memória emprestada é a do pacote do quadro */
    Estado e;
    memset(&e, 0, sizeof e);
#ifdef PS2_TELA16
    (void)z;
    s_img_reserva = graph_vram_allocate(640, 448, GS_PSM_32, GRAPH_ALIGN_PAGE);
    if (s_img_reserva < 0) {
        snprintf(s_erro, sizeof s_erro, "sem VRAM para a imagem (640x448 de 32 bits)");
        return 0;
    }
    e.vram = s_img_reserva / 64;
#else
    e.vram = (int)(z->address / 64);
#endif
    e.para_vram = 1;
    MpegResultado res;
    memset(&res, 0, sizeof res);
    if (!Abrir(&e, dados, tamanho)) {
        Fechar(&e, &res);
        Mpeg_ImagemFechar();
        return 0;
    }
    s64 pts = 0;
    int ok = MPEG_Picture(e.imagem, &pts) && e.info && e.transferir;
    if (ok) {
        dma_channel_wait(DMA_CHANNEL_GIF, 0);
        dma_channel_send_chain(DMA_CHANNEL_GIF, e.transferir->data, e.transferir->qwc, 0, 0);
        dma_channel_wait(DMA_CHANNEL_GIF, 0);
        s_img_vram = e.vram;
        s_img_lbuf = e.largura_buffer;
        s_img_l = e.info->m_Width;
        s_img_a = e.info->m_Height;
    } else if (!s_erro[0]) snprintf(s_erro, sizeof s_erro, "o IPU nao entregou o quadro da imagem");
    Fechar(&e, &res);
    if (!ok) {
        Mpeg_ImagemFechar();
        return 0;
    }
    s_img_aberta = 1;
    *largura = s_img_l;
    *altura = s_img_a;
    return 1;
}

void Mpeg_ImagemDesenhar(framebuffer_t *frame, zbuffer_t *z, int r, int g, int b, int brilho)
{
    static packet_t *p;
    if (!p) p = packet_init(48, PACKET_NORMAL);
    if (brilho < 0) brilho = 0;
    if (brilho > 128) brilho = 128;
    qword_t *q = p->data;
    atest_t at = { .enable = DRAW_DISABLE, .method = ATEST_METHOD_ALLPASS, .compval = 0, .keep = ATEST_KEEP_FRAMEBUFFER };
    dtest_t dt = { .enable = DRAW_DISABLE, .pass = DRAW_DISABLE };
    ztest_t zt = { .enable = DRAW_ENABLE, .method = ZTEST_METHOD_ALLPASS };
    q = draw_pixel_test(q, 0, &at, &dt, &zt);
    /* sem gravar o Z: fora da tela de 16 bits, a imagem fica na área do zbuffer (como no Mpeg_Tocar) */
    zbuffer_t zsem = *z;
    zsem.mask = 1;
    q = draw_zbuffer(q, 0, &zsem);
    q = draw_clear(q, 0, 2048.0f - frame->width / 2, 2048.0f - frame->height / 2, frame->width, frame->height,
                   r * brilho / 128, g * brilho / 128, b * brilho / 128);
    if (s_img_aberta) {
        texbuffer_t tex = { .address = (unsigned)(s_img_vram * 64), .width = (unsigned)(s_img_lbuf * 64), .psm = GS_PSM_32 };
        tex.info.width = draw_log2(s_img_l);
        tex.info.height = draw_log2(s_img_a);
        tex.info.components = TEXTURE_COMPONENTS_RGB;
        tex.info.function = TEXTURE_FUNCTION_MODULATE;
        clutbuffer_t clut = { .address = 0, .psm = 0, .storage_mode = CLUT_STORAGE_MODE1, .start = 0, .load_method = CLUT_NO_LOAD };
        lod_t lod = { .calculation = LOD_USE_K, .max_level = 0, .mag_filter = LOD_MAG_LINEAR, .min_filter = LOD_MIN_LINEAR, .l = 0, .k = 0.0f };
        texwrap_t wrap = { .horizontal = WRAP_CLAMP, .vertical = WRAP_CLAMP, .minu = 0, .maxu = 0, .minv = 0, .maxv = 0 };
        q = draw_texture_sampling(q, 0, &lod);
        q = draw_texture_wrapping(q, 0, &wrap);
        q = draw_texturebuffer(q, 0, &tex, &clut);
        /* no tamanho da imagem, no meio; maior que a tela, encolhe mantendo a proporção */
        float l = (float)s_img_l, a = (float)s_img_a, s = 1.0f;
        if (l * s > (float)frame->width) s = (float)frame->width / l;
        if (a * s > (float)frame->height) s = (float)frame->height / a;
        l *= s;
        a *= s;
        texrect_t tr;
        memset(&tr, 0, sizeof tr);
        tr.color.r = tr.color.g = tr.color.b = (unsigned char)brilho;
        tr.color.a = 0x80;
        tr.color.q = 1.0f;
        tr.v0.x = -l / 2;
        tr.v0.y = -a / 2;
        tr.v1.x = l / 2 - 1;
        tr.v1.y = a / 2 - 1;
        tr.t1.u = (float)s_img_l;
        tr.t1.v = (float)s_img_a;
        q = draw_rect_textured(q, 0, &tr);
    }
    zbuffer_t zb = *z;
    zb.mask = 0;
    q = draw_zbuffer(q, 0, &zb);
    q = draw_finish(q);
    FlushCache(0);
    dma_channel_wait(DMA_CHANNEL_GIF, 0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, p->data, q - p->data, 0, 0);
    draw_wait_finish();
}

/* ------------------------------------------------------------------ quadro a quadro (o desenho ps2gl) */

static Estado s_q;
static int s_q_quadros;

int Mpeg_Abrir(const void *dados, int tamanho)
{
    Quadro_Esperar(); /* DT-303: o vídeo usa a memória do 2º pacote do quadro (Mpeg_EmprestarMemoria) */
    Fechar(&s_q, &(MpegResultado){ 0 });
    s_q_quadros = 0;
    return Abrir(&s_q, dados, tamanho);
}

/* reduzir: o quadro de mais de 512 de largura sai pela metade (um pixel a cada 2 nas linhas pares: a cópia em linhas
 * com 1/4 do tamanho). O passo é decidido depois do MPEG_Picture: o cabeçalho (s_q.info) só existe depois dele. */
static const unsigned int *Proximo(int *largura, int *altura, int *ms_por_quadro, int reduzir, int *passo_saida)
{
    s64 pts = 0;
    if (!s_q.fluxo || !MPEG_Picture(s_q.imagem, &pts) || !s_q.info) return 0;
    int w = s_q.info->m_Width, h = s_q.info->m_Height, passo = reduzir && w > 512 ? 2 : 1, mbw = w >> 4, lw = w / passo;
    *passo_saida = passo;
    if (!s_q.linear) s_q.linear = (unsigned int *)memalign(64, (size_t)(lw * (h / passo)) * 4u);
    if (!s_q.linear) return 0;
    Cache_DoDma(s_q.imagem, (unsigned)(w * h * 4)); /* P22: o fim é o último byte (cache.h) */
    /* os blocos de 16x16 do IPU viram linhas: cada linha de um bloco são 16 pixels seguidos */
    const unsigned int *src = (const unsigned int *)s_q.imagem;
    for (int by = 0; by < h >> 4; by++)
        for (int bx = 0; bx < mbw; bx++, src += 256)
            for (int y = 0; y < 16; y += passo) {
                unsigned int *dst = s_q.linear + ((by * 16 + y) / passo) * lw + bx * (16 / passo);
                if (passo == 1) memcpy(dst, src + y * 16, 64);
                else for (int x = 0; x < 16 / passo; x++) dst[x] = src[y * 16 + x * passo];
            }
    s_q_quadros++;
    *largura = w;
    *altura = h;
    *ms_por_quadro = s_q.info->m_MSPerFrame > 0 ? s_q.info->m_MSPerFrame : 33;
    return s_q.linear;
}

const unsigned int *Mpeg_Proximo(int *largura, int *altura, int *ms_por_quadro)
{
    int passo;
    return Proximo(largura, altura, ms_por_quadro, 0, &passo);
}

const unsigned int *Mpeg_ProximoReduzido(int *largura, int *altura, int *ms_por_quadro, int *passo)
{
    *passo = 1;
    return Proximo(largura, altura, ms_por_quadro, 1, passo);
}

void Mpeg_Fechar(MpegResultado *res)
{
    MpegResultado lixo;
    if (!res) res = &lixo;
    memset(res, 0, sizeof *res);
    res->quadros = s_q_quadros;
    Fechar(&s_q, res);
}
