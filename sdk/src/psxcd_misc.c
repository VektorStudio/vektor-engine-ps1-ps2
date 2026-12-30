#include "ps1_opt.h"
#include <stdint.h>
#include <string.h>
#include <psxcd.h>
#include <hwregs_c.h>

#ifndef DMA_CD
#define DMA_CD 3
#endif

CdlLOC *CdIntToPos(int i, CdlLOC *p) {
    if (!p) return 0;
    i += 150;
    p->minute = itob(i / (75 * 60));
    p->second = itob((i / 75) % 60);
    p->sector = itob(i % 75);
    return p;
}

int CdPosToInt(const CdlLOC *p) {
    if (!p) return 0;
    return (
        (btoi(p->minute) * (75 * 60)) +
        (btoi(p->second) * 75) +
        btoi(p->sector)
    ) - 150;
}

int CdGetSector(void *madr, int size) {
    if (!madr || size <= 0) return 0;

    DMA_MADR(DMA_CD) = (uint32_t)(uintptr_t)madr;
    DMA_BCR(DMA_CD)  = (uint32_t)(size | (1 << 16));
    DMA_CHCR(DMA_CD) = 0x11000000;

    while (DMA_CHCR(DMA_CD) & (1 << 24)) {
        __asm__ volatile("");
    }

    return 1;
}

/* Portado do PSn00bSDK v0.24 (libpsn00b/psxcd/misc.c, (C) 2020-2022 Lameguy64,
 * spicyjpeg, MPL-2.0): CdGetSector2, CdDataSync, CdGetRegion, CdUnlock e CdGetToc,
 * que o header já declarava. */

#define DATA_SYNC_TIMEOUT 0x100000

static const char *_unlock_strings[] = {
    "", "Licensed by", "Sony", "Computer", "Entertainment", "", ""
};

static const char *const _unlock_regions[] = {
    "of America", /* CdlRegionSCEA */
    "(Europe)",   /* CdlRegionSCEE */
    "World wide"  /* CdlRegionSCEW */
};

int CdGetSector2(void *madr, int size) {
    if (!madr || size <= 0) return 0;

    DMA_MADR(DMA_CD) = (uint32_t)(uintptr_t)madr;
    DMA_BCR(DMA_CD)  = (uint32_t)(size | (1 << 16));
    DMA_CHCR(DMA_CD) = 0x11400100; /* 1 palavra a cada 16 ciclos da CPU */
    return 1;
}

int CdDataSync(int mode) {
    if (mode)
        return (DMA_CHCR(DMA_CD) >> 24) & 1;

    for (int i = DATA_SYNC_TIMEOUT; i; i--) {
        if (!(DMA_CHCR(DMA_CD) & (1 << 24)))
            return 0;
    }
    return -1;
}

CdlRegionCode CdGetRegion(void) {
    uint8_t param;
    uint8_t result[16];

    /* Firmware C0 (SCPH-1000) não tem o teste 0x22; D0+ é unidade de depuração. */
    param = 0x20;
    memset(result, 0, 4);
    if (!CdCommand(CdlTest, &param, 1, result))
        return CdlRegionUnknown;
    if (result[3] == 0xc0)
        return CdlRegionSCEI;
    if (result[3] >= 0xd0)
        return CdlRegionDebug;

    param = 0x22;
    memset(result, 0, 16);
    if (!CdCommand(CdlTest, &param, 1, result))
        return CdlRegionUnknown;

    const char *r = (const char *)result;
    if (!strcmp(r, "for Japan"))  return CdlRegionSCEI;
    if (!strcmp(r, "for U/C"))    return CdlRegionSCEA;
    if (!strcmp(r, "for Europe")) return CdlRegionSCEE;
    if (!strcmp(r, "for NETNA") || !strcmp(r, "for NETEU")) return CdlRegionSCEW;
    if (!strcmp(r, "for US/AEP")) return CdlRegionDebug;
    return CdlRegionUnknown;
}

int CdUnlock(CdlRegionCode region) {
    if (region <= CdlRegionSCEI)
        return 0;
    if (region >= CdlRegionDebug)
        return 1;

    _unlock_strings[5] = _unlock_regions[region - CdlRegionSCEA];

    for (int i = 0; i < 7; i++) {
        uint8_t result[4];

        if (!CdCommand((CdlCommand)(0x50 + i), _unlock_strings[i],
                       (int)strlen(_unlock_strings[i]), result))
            return 0;
        if (!(result[0] & CdlStatError) || (result[1] != 0x40))
            return 0;
    }
    return CdCommand(CdlNop, 0, 0, 0);
}

int CdGetToc(CdlLOC *toc) {
    uint8_t result[4];

    if (!toc) return 0;
    if (!CdCommand(CdlGetTN, 0, 0, result))
        return 0;
    if (CdSync(1, 0) != CdlComplete)
        return 0;

    int first  = btoi(result[1]);
    int tracks = btoi(result[2]) + 1 - first;

    for (int i = 0; i < tracks; i++) {
        uint8_t track = itob(first + i);

        if (!CdCommand(CdlGetTD, &track, 1, result))
            return 0;
        if (CdSync(1, 0) != CdlComplete)
            return 0;

        toc[i].minute = result[1];
        toc[i].second = result[2];
        toc[i].sector = 0;
        toc[i].track  = track;
    }
    return tracks;
}

int CdMix(const CdlATV *vol) {
    if (!vol) return 0;

    CD_REG(0) = 2;
    CD_REG(2) = vol->val0;
    CD_REG(3) = vol->val1;

    CD_REG(0) = 3;
    CD_REG(1) = vol->val2;
    CD_REG(2) = vol->val3;

    CD_REG(3) = 0x20;
    return 1;
}
