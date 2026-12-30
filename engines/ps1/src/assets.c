/* projects/MeuJogoPS1/src/assets.c */
#include "../include/assets.h"
#include "cd_stream.h"
#include "music.h"
#include "hotreload.h"
#include <psxspu.h>
#include <psxcd.h>
#include <stdio.h>
#include <string.h>
#include "spu_audio.h"
#include "assets_audio.h"
#include "tim_check.h"

#ifndef GetTPage
#define GetTPage(tp, abr, x, y) getTPage(tp, abr, x, y)
#endif
#ifndef GetClut
#define GetClut(x, y) getClut(x, y)
#endif

StandardTexture g_tex_pattern;
uint32_t       *g_model_cube_tmd = NULL;
uint32_t        g_spu_sfx_footstep_addr = 0x10100;

static int s_cd_tentativas, s_cd_tampa, s_cd_falhas_teste;

void Assets_CdUltimaLeitura(int *tentativas, int *tampa) {
    *tentativas = s_cd_tentativas;
    *tampa = s_cd_tampa;
}

void Assets_CdFalhasDeTeste(int n) { s_cd_falhas_teste = n; }

#if defined(__mips__)
/* a tampa aberta (ou aberta desde o último Nop): espera fechar; o Nop limpa o bit quando ela já fechou (psx-spx,
 * "CDROM - Status Commands"). Devolve 1 se esperou. */
static int espera_tampa(void) {
    uint8_t res[4] = { 0 };
    int esperou = 0;
    CdControlB(CdlNop, NULL, res);
    while (res[0] & CdlStatShellOpen) {
        if (!esperou) printf("PS1ENGINE:CD a tampa abriu: esperando fechar\n");
        esperou = 1;
        VSync(0);
        CdControlB(CdlNop, NULL, res);
    }
    if (esperou) CdControlB(CdlStandby, NULL, NULL); /* o motor volta a girar */
    return esperou;
}

/* lê os setores, com as tentativas e a espera da tampa; 0 ou -1 */
static int ler_setores(const CdlLOC *pos, int sectors, uint32_t *buf, const char *nome) {
    s_cd_tentativas = 0;
    s_cd_tampa = 0;
    for (;;) {
        s_cd_tentativas++;
        CdControl(CdlSetloc, (const uint8_t *)pos, NULL);
        CdRead(sectors, buf, CdlModeSpeed);
        int r = CdReadSync(0, NULL);
        if (s_cd_falhas_teste > 0) {
            s_cd_falhas_teste--; /* o autoteste: esta leitura conta como falha */
            r = -1;
        }
        if (r >= 0) return 0;
        if (s_cd_tentativas >= ASSETS_CD_TENTATIVAS) {
            printf("PS1ENGINE:CD ERRO %s nao leu em %d tentativas\n", nome, s_cd_tentativas);
            return -1;
        }
        s_cd_tampa += espera_tampa(); /* a tampa aberta no meio: espera fechar e lê de novo */
    }
}
#endif

static int CdReadFile(char *cd_filename, uint32_t *buf, int max_bytes) {
    Music_CdBusy(); /* a leitura para a música do CD: ela é retomada depois (Music_Tick) */
#if defined(__mips__)
    /* item 59b: a sala do outro lado da porta pode estar sendo lida em segundo plano (CdStream); a leitura daqui
     * espera ela terminar (o trabalho do segundo plano vê a leitura pronta e segue). Sem isso, as duas disputavam o
     * leitor e o personagem chegava pela metade (CHARLOAD FAIL no gate). */
    while (CdStream_IsBusy()) CdStream_Update();
    CdlFILE file_entry;
    uint32_t ilba, isize;
    if (CdIndex_Find(cd_filename, &ilba, &isize)) {
        file_entry.size = (int)isize; /* DT-418: pelo índice do disco */
        CdIntToPos((int)ilba, &file_entry.pos);
    } else if (!CdSearchFile(&file_entry, cd_filename)) {
        return -1;
    }
    int sectors = (int)((file_entry.size + 2047) / 2048);
    if (sectors * 2048 > max_bytes) {
        return (int)file_entry.size; /* chamador decide: arquivo maior que o buffer */
    }
    if (sectors <= 0) sectors = 1;
    if (ler_setores(&file_entry.pos, sectors, buf, cd_filename) < 0) return -1;
    return (int)file_entry.size;
#else
    (void)cd_filename;
    (void)buf;
    (void)max_bytes;
    return -1;
#endif
}

int Assets_ReadCdSectors(uint32_t lba, int sectors, void *buf) {
    Music_CdBusy();
#if defined(__mips__)
    while (CdStream_IsBusy()) CdStream_Update();
    CdlLOC pos;
    CdIntToPos((int)lba, &pos);
    return ler_setores(&pos, sectors, (uint32_t *)buf, "setores");
#else
    (void)lba;
    (void)sectors;
    (void)buf;
    return -1;
#endif
}

int Assets_ReadCdFile(const char *cd_path, void *buf, int max_bytes) {
    int live = HotReload_ReadCdFile(cd_path, buf, max_bytes); /* ao vivo: a cópia do Studio na pasta do PC vale */
    if (live >= 0 || live == -2) return live;
    int size = CdReadFile((char *)cd_path, (uint32_t *)buf, max_bytes);
    if (size < 0) return -1;
    if ((size + 2047) / 2048 * 2048 > max_bytes) return -2;
    return size;
}

/*
 * Carrega um arquivo TIM do CD e transfere para a VRAM (posições lidas do próprio cabeçalho, que o
 * AssetCdStager da engine define sem sobreposição). DT-41: antes lia só 1 setor (2048 B) num buffer
 * na pilha; uma TIM maior fazia o LoadImage ler além do fim do buffer.
 */
/*
 * Cache de residência na VRAM + pipeline em lote (ping-pong 2x36 KB sobre s_asset_file_buf):
 * se a TIM pedida já está carregada no mesmo retângulo (e paleta) da VRAM, evita nova leitura do CD e novo LoadImage,
 * mantendo inclusive a música CD-DA/XA tocando sem pausa na troca de sala.
 */
#define ASSET_FILE_BUF_BYTES (72 * 1024)
#define ASSETS_VRAM_CACHE_MAX 64
static uint32_t s_asset_file_buf[ASSET_FILE_BUF_BYTES / 4] __attribute__((aligned(4)));

typedef struct {
    uint32_t hash;
    uint32_t tpage;
    uint32_t clut;
    RECT     vram_rect;
    RECT     clut_rect;
    uint8_t  has_clut;
    uint8_t  valid;
    uint8_t  pad[2];
} AssetVramEntry;

static AssetVramEntry s_vram_cache[ASSETS_VRAM_CACHE_MAX];
static uint32_t s_vram_hits, s_vram_misses, s_vram_cursor;

static int rect_overlaps(const RECT *a, const RECT *b) {
    if (!a || !b || a->w <= 0 || a->h <= 0 || b->w <= 0 || b->h <= 0) return 0;
    if (a->x + a->w <= b->x || b->x + b->w <= a->x) return 0;
    if (a->y + a->h <= b->y || b->y + b->h <= a->y) return 0;
    return 1;
}

static void vram_cache_evict_overlap(const RECT *vr, const RECT *cr, int has_clut) {
    for (uint32_t i = 0; i < ASSETS_VRAM_CACHE_MAX; i++) {
        AssetVramEntry *e = &s_vram_cache[i];
        if (!e->valid) continue;
        if (rect_overlaps(&e->vram_rect, vr) || (e->has_clut && rect_overlaps(&e->clut_rect, vr)) ||
            (has_clut && (rect_overlaps(&e->vram_rect, cr) || (e->has_clut && rect_overlaps(&e->clut_rect, cr))))) {
            e->valid = 0u;
        }
    }
}

static int vram_cache_find(uint32_t hash, StandardTexture *out_tex) {
    for (uint32_t i = 0; i < ASSETS_VRAM_CACHE_MAX; i++) {
        const AssetVramEntry *e = &s_vram_cache[i];
        if (!e->valid || e->hash != hash) continue;
        if (out_tex) {
            out_tex->tpage     = e->tpage;
            out_tex->clut      = e->clut;
            out_tex->vram_rect = e->vram_rect;
            out_tex->clut_rect = e->clut_rect;
        }
        return 1;
    }
    return 0;
}

static void vram_cache_store(uint32_t hash, const StandardTexture *tex, uint8_t has_clut) {
    if (!tex) return;
    vram_cache_evict_overlap(&tex->vram_rect, &tex->clut_rect, (int)has_clut);
    uint32_t slot = s_vram_cursor % ASSETS_VRAM_CACHE_MAX;
    for (uint32_t i = 0; i < ASSETS_VRAM_CACHE_MAX; i++) {
        if (!s_vram_cache[i].valid) { slot = i; break; }
    }
    s_vram_cursor = (slot + 1u) % ASSETS_VRAM_CACHE_MAX;
    AssetVramEntry *dst = &s_vram_cache[slot];
    dst->hash      = hash;
    dst->tpage     = tex->tpage;
    dst->clut      = tex->clut;
    dst->vram_rect = tex->vram_rect;
    dst->clut_rect = tex->clut_rect;
    dst->has_clut  = has_clut;
    dst->valid     = 1u;
}

void Assets_VramCacheReset(void) {
    memset(s_vram_cache, 0, sizeof(s_vram_cache));
}

void Assets_VramCacheStats(uint32_t *hits, uint32_t *misses) {
    if (hits) *hits = s_vram_hits;
    if (misses) *misses = s_vram_misses;
}

void *Assets_FileBuffer(int *bytes) {
    if (bytes) *bytes = ASSET_FILE_BUF_BYTES;
    return s_asset_file_buf;
}

static int upload_tim_buf_to_vram(const char *cd_filename, const uint32_t *buf, uint32_t size, StandardTexture *out_tex, int do_sync) {
    TimInfo ti;
    if (!Tim_Check(buf, size, &ti)) {
        printf("PS1ENGINE:TEXLOAD FAIL %s (cabecalho da TIM)\n", cd_filename);
        return 0;
    }
    RECT clut_rect = { ti.clut_x, ti.clut_y, ti.clut_w, ti.clut_h };
    if (ti.has_clut) LoadImage(&clut_rect, ti.clut);
    RECT pix_rect = { ti.pix_x, ti.pix_y, ti.pix_w, ti.pix_h };
    LoadImage(&pix_rect, ti.pix);
    if (do_sync) DrawSync(0);

    out_tex->tpage     = GetTPage((int)ti.mode, 0, ti.pix_x, ti.pix_y);
    out_tex->clut      = ti.has_clut ? GetClut(ti.clut_x, ti.clut_y) : 0;
    out_tex->vram_rect = pix_rect;
    out_tex->clut_rect = clut_rect;
    vram_cache_store(CdIndex_Hash(cd_filename), out_tex, (uint8_t)ti.has_clut);
    return 1;
}

void Assets_LoadTimToVram(const char *cd_filename, StandardTexture *out_tex) {
    if (!cd_filename || !out_tex) return;
    uint32_t h = CdIndex_Hash(cd_filename);
    int live_size = HotReload_ReadCdFile(cd_filename, s_asset_file_buf, ASSET_FILE_BUF_BYTES);
    if (live_size == -1 && vram_cache_find(h, out_tex)) {
        s_vram_hits++;
        return;
    }
    s_vram_misses++;
    int size = live_size;
    if (size == -1) size = CdReadFile((char *)cd_filename, s_asset_file_buf, ASSET_FILE_BUF_BYTES);
    if (size <= 0) {
        printf("PS1ENGINE:TEXLOAD FAIL %s (nao encontrado)\n", cd_filename);
        return;
    }
    if (size > ASSET_FILE_BUF_BYTES) {
        printf("PS1ENGINE:TEXLOAD FAIL %s (%d bytes > buffer)\n", cd_filename, size);
        return;
    }
    if (!upload_tim_buf_to_vram(cd_filename, s_asset_file_buf, (uint32_t)size, out_tex, 1)) return;
    printf("PS1ENGINE:TEXLOAD OK %s img=%d,%d %dx%d clut=%d,%d\n", cd_filename,
           out_tex->vram_rect.x, out_tex->vram_rect.y, out_tex->vram_rect.w, out_tex->vram_rect.h,
           out_tex->clut_rect.x, out_tex->clut_rect.y);
}

uint32_t Assets_LoadTimsBatch(const char *const *paths, uint32_t count) {
    if (!paths || count == 0u) return 0u;
    uint32_t loaded = 0u;
    const uint32_t half_bytes = ASSET_FILE_BUF_BYTES / 2u; /* 36 KB por metade do ping-pong */
#if defined(__mips__)
    const char *pend[32];
    CdlLOC pend_pos[32];
    int pend_sec[32];
    uint32_t pend_size[32];
    uint32_t n_pend = 0u;

    for (uint32_t i = 0u; i < count; i++) {
        const char *p = paths[i];
        if (!p) continue;
        StandardTexture tmp;
        memset(&tmp, 0, sizeof(tmp));
        if (HotReload_ReadCdFile(p, s_asset_file_buf, 16) != -1) {
            Assets_LoadTimToVram(p, &tmp);
            if (tmp.vram_rect.w > 0) loaded++;
            continue;
        }
        if (vram_cache_find(CdIndex_Hash(p), &tmp)) {
            s_vram_hits++;
            if (tmp.vram_rect.w > 0) loaded++;
            continue;
        }
        if (n_pend >= 32u) {
            Assets_LoadTimToVram(p, &tmp);
            if (tmp.vram_rect.w > 0) loaded++;
            continue;
        }
        while (CdStream_IsBusy()) CdStream_Update();
        uint32_t ilba, isize;
        CdlFILE fe;
        if (CdIndex_Find(p, &ilba, &isize)) {
            fe.size = (int)isize;
            CdIntToPos((int)ilba, &fe.pos);
        } else if (!CdSearchFile(&fe, (char *)p)) {
            Assets_LoadTimToVram(p, &tmp);
            if (tmp.vram_rect.w > 0) loaded++;
            continue;
        }
        int sectors = ((int)fe.size + 2047) / 2048;
        if (sectors <= 0) sectors = 1;
        if ((uint32_t)(sectors * 2048) > half_bytes) {
            Assets_LoadTimToVram(p, &tmp);
            if (tmp.vram_rect.w > 0) loaded++;
            continue;
        }
        pend[n_pend]      = p;
        pend_pos[n_pend]  = fe.pos;
        pend_sec[n_pend]  = sectors;
        pend_size[n_pend] = (uint32_t)fe.size;
        n_pend++;
    }

    if (n_pend > 0u) {
        Music_CdBusy();
        uint32_t *half0 = s_asset_file_buf;
        uint32_t *half1 = s_asset_file_buf + (half_bytes / 4u);
        if (ler_setores(&pend_pos[0], pend_sec[0], half0, pend[0]) < 0) {
            for (uint32_t k = 0u; k < n_pend; k++) {
                StandardTexture tmp;
                memset(&tmp, 0, sizeof(tmp));
                Assets_LoadTimToVram(pend[k], &tmp);
                if (tmp.vram_rect.w > 0) loaded++;
            }
            return loaded;
        }

        int cur = 0;
        for (uint32_t k = 0u; k < n_pend; k++) {
            uint32_t *cur_buf  = (cur == 0) ? half0 : half1;
            uint32_t *next_buf = (cur == 0) ? half1 : half0;
            int async_ok = 0;
            if (k + 1u < n_pend) {
                if (CdControl(CdlSetloc, (const uint8_t *)&pend_pos[k + 1u], NULL) &&
                    CdRead(pend_sec[k + 1u], next_buf, CdlModeSpeed)) {
                    async_ok = 1;
                }
            }
            StandardTexture tmp;
            memset(&tmp, 0, sizeof(tmp));
            s_vram_misses++;
            /* Dispara GPU DMA (LoadImage) enquanto o próximo arquivo já lê do CD no outro half-buffer */
            if (upload_tim_buf_to_vram(pend[k], cur_buf, pend_size[k], &tmp, 0)) {
                loaded++;
                printf("PS1ENGINE:TEXLOAD OK %s img=%d,%d %dx%d clut=%d,%d (lote)\n", pend[k],
                       tmp.vram_rect.x, tmp.vram_rect.y, tmp.vram_rect.w, tmp.vram_rect.h,
                       tmp.clut_rect.x, tmp.clut_rect.y);
            }
            DrawSync(0);
            if (k + 1u < n_pend) {
                int r = async_ok ? CdReadSync(0, NULL) : -1;
                if (r < 0) {
                    if (ler_setores(&pend_pos[k + 1u], pend_sec[k + 1u], next_buf, pend[k + 1u]) < 0) {
                        next_buf[0] = 0u; /* upload_tim_buf_to_vram detecta cabeçalho inválido e loga erro */
                    }
                }
                cur ^= 1;
            }
        }
    }
    return loaded;
#else
    for (uint32_t i = 0u; i < count; i++) {
        StandardTexture tmp;
        memset(&tmp, 0, sizeof(tmp));
        Assets_LoadTimToVram(paths[i], &tmp);
        if (tmp.vram_rect.w > 0) loaded++;
    }
    return loaded;
#endif
}

int Assets_VramCacheSelfTest(char *msg) {
    uint32_t h0 = s_vram_hits;
    StandardTexture t1, t2;
    memset(&t1, 0, sizeof(t1));
    memset(&t2, 0, sizeof(t2));
    t1.tpage = GetTPage(0, 0, 768, 0);
    t1.clut  = GetClut(0, 482);
    t1.vram_rect = (RECT){ 768, 0, 16, 64 };
    t1.clut_rect = (RECT){ 0, 482, 16, 1 };
    vram_cache_store(CdIndex_Hash("\\ASSETS\\TEXTURES\\TEST_C1.TIM;1"), &t1, 1u);
    int hit = vram_cache_find(CdIndex_Hash("\\ASSETS\\TEXTURES\\TEST_C1.TIM;1"), &t2) && t2.tpage == t1.tpage;

    /* Gravar uma TIM no mesmo retângulo invalida automaticamente a antiga */
    t2.vram_rect = (RECT){ 768, 0, 16, 64 };
    t2.clut_rect = (RECT){ 0, 483, 16, 1 };
    vram_cache_store(CdIndex_Hash("\\ASSETS\\TEXTURES\\TEST_C2.TIM;1"), &t2, 1u);
    int evicted = !vram_cache_find(CdIndex_Hash("\\ASSETS\\TEXTURES\\TEST_C1.TIM;1"), NULL);
    vram_cache_evict_overlap(&t2.vram_rect, &t2.clut_rect, 1);

    int ok = hit && evicted;
    if (msg) snprintf(msg, 120, "hit=%d evicted=%d stats_hits=%u misses=%u", hit, evicted, (unsigned)h0, (unsigned)s_vram_misses);
    return ok;
}

void Assets_InitAndUploadAll(void) {
    /* Faz o upload da textura de teste padrão sintetizada */
    Assets_LoadTimToVram("\\ASSETS\\TEXTURES\\TEST_PAT.TIM;1", &g_tex_pattern);
    Assets_LoadGlobalSounds();
}

/* Mesma regra de nome do AssetCdStager.ToIsoBase (para nomes ASCII): maiúsculas, o que não é A-Z/0-9 vira '_',
 * sem '_' nas pontas, no máximo 8 caracteres; a extensão vai em maiúsculas. */
static void Assets_CdPath(const char *file, const char *folder, char *out, int cap) {
    char base[16], ext[8];
    int nb = 0, ne = 0;
    const char *dot = strrchr(file, '.');
    const char *end = dot ? dot : file + strlen(file);
    for (const char *p = file; p < end && nb < (int)sizeof(base) - 1; p++) {
        char c = *p;
        if (c >= 'a' && c <= 'z') c = (char)(c - 32);
        base[nb++] = ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) ? c : '_';
    }
    base[nb] = 0;
    int s0 = 0;
    while (base[s0] == '_') s0++;
    while (nb > s0 && base[nb - 1] == '_') base[--nb] = 0;
    if (nb - s0 > 8) base[s0 + 8] = 0;
    if (dot) {
        for (const char *p = dot + 1; *p && ne < (int)sizeof(ext) - 1; p++) {
            char c = *p;
            ext[ne++] = (c >= 'a' && c <= 'z') ? (char)(c - 32) : c;
        }
    }
    ext[ne] = 0;
    int n = 0;
    const char *parts[] = { "\\ASSETS\\", folder, "\\", base + s0, ".", ext, ";1" };
    for (unsigned i = 0; i < sizeof(parts) / sizeof(parts[0]); i++) {
        for (const char *p = parts[i]; *p && n < cap - 1; p++) out[n++] = *p;
    }
    out[n] = 0;
}

static uint32_t Assets_Be32(const uint8_t *p) {
    return ((uint32_t)p[0] << 24) | ((uint32_t)p[1] << 16) | ((uint32_t)p[2] << 8) | p[3];
}

int Assets_LoadGlobalSounds(void) {
    static uint32_t verify[16] __attribute__((aligned(4)));
    int loaded = 0;
    for (uint16_t id = 0; id < TOTAL_GLOBAL_SOUNDS; id++) {
        const SpuSoundEntry *e = &g_SpuSoundTable[id];
        char path[64];
        Assets_CdPath(e->filename, "AUDIO", path, sizeof(path));
        int got = CdReadFile(path, s_asset_file_buf, ASSET_FILE_BUF_BYTES);
        const uint8_t *b = (const uint8_t *)s_asset_file_buf;
        if (got < 48 + 16 || b[0] != 'V' || b[1] != 'A' || b[2] != 'G' || b[3] != 'p') {
            printf("PS1ENGINE:SFXLOAD FAIL %s (arquivo ausente ou não é VAG)\n", path);
            continue;
        }
        uint32_t data = Assets_Be32(b + 12);
        uint32_t rate = Assets_Be32(b + 16);
        uint32_t dma = (data + 63u) & ~63u; /* o DMA da SPU escreve em blocos de 64 bytes (DT-52) */
        if (data == 0 || 48 + data > (uint32_t)got || dma > e->size_bytes) {
            printf("PS1ENGINE:SFXLOAD FAIL %s (%u bytes não cabem nos %u reservados)\n", path,
                   (unsigned)dma, (unsigned)e->size_bytes);
            continue;
        }
        if (!SPU_UploadSample(e->spu_offset, b + 48, data)) {
            printf("PS1ENGINE:SFXLOAD FAIL %s (upload)\n", path);
            continue;
        }
        /* confere os primeiros 64 bytes lendo de volta da Sound RAM */
        SpuSetTransferStartAddr(e->spu_offset);
        SpuRead(verify, sizeof(verify));
        SpuIsTransferCompleted(SPU_TRANSFER_WAIT);
        if (memcmp(verify, b + 48, sizeof(verify)) != 0) {
            printf("PS1ENGINE:SFXLOAD FAIL %s (conteúdo na Sound RAM difere)\n", path);
            continue;
        }
        SPU_MarkSoundLoaded(id, rate);
        printf("PS1ENGINE:SFXLOAD OK %s %u Hz %u bytes @0x%05x\n", path, (unsigned)rate, (unsigned)data,
               (unsigned)e->spu_offset);
        loaded++;
    }
    return loaded;
}

void Assets_Init(void) {
    Assets_InitAndUploadAll();
}

