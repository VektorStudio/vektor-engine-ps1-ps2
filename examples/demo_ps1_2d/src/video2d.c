/*
 * DT-451 (03/12/2026): o vídeo da marca da engine (Rumble Dex) na abertura do jogo 2D, pelo fmv.c do jogo 3D. Aqui
 * fica o que o fmv.c pede da engine 3D: as duas arenas (buffers próprios), o índice do CD (sem índice: o fmv.c procura
 * pelo CdSearchFile) e a fase do scratchpad. O build (Ps1ProjectBuilder) gera o video_data.c com o vídeo da marca e
 * põe o RUMBLE.STR em cd/ASSETS/VIDEO.
 */
#include <stdint.h>
#include <stdbool.h>
#include <stdio.h>
#include <psxcd.h>
#include <psxapi.h>
#include <psxspu.h>
#include "scene_manager.h"
#include "cd_stream.h"
#include "ps1_spad_map.h"
#include "fmv.h"
#include "video2d.h"
#include "tela2d.h"

static uint8_t s_arena[2][SCENE_ARENA_SIZE] __attribute__((aligned(8)));
volatile uint8_t g_spad_fase;

uint8_t *SceneManager_ArenaBuffer(int idx) { return s_arena[idx & 1]; }

bool CdIndex_Find(const char *path, uint32_t *lba, uint32_t *size)
{
    (void)path;
    (void)lba;
    (void)size;
    return false;
}

static bool Pular(void) { return (T2_Botoes() & (N2B_START | N2B_A)) != 0; }

void Video2d_Abertura(void)
{
    if (g_EngineVideo < 0) return;
    CdInit();
    /* o SpuInit zera o volume do CD e o 2D não tem o cd_audio.c que o liga: sem isto o som XA do vídeo sai mudo */
    SpuSetCommonCDVolume(0x3fff, 0x3fff);
    Fmv_Init();
    FmvStats st = { 0 };
    bool tocou = Fmv_Play((uint32_t)g_EngineVideo, Pular, &st);
    printf("PS1ENGINE:MARCA %s o video da engine no 2D: %u quadros, %u perdidos%s\n", tocou && (st.frames > 0 || st.skipped) ? "OK" : "FAIL",
           (unsigned)st.frames, (unsigned)st.dropped, st.skipped ? ", pulado" : "");
}
