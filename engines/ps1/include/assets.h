/* projects/MeuJogoPS1/include/assets.h */
#ifndef ASSETS_H
#define ASSETS_H

#include <stdint.h>
#include <psxgpu.h>

typedef struct {
    uint32_t tpage;
    uint32_t clut;
    RECT     vram_rect;
    RECT     clut_rect;
} StandardTexture;

extern StandardTexture g_tex_pattern;
extern uint32_t       *g_model_cube_tmd;
extern uint32_t        g_spu_sfx_footstep_addr;

void Assets_Init(void);
void Assets_InitAndUploadAll(void);
void Assets_LoadTimToVram(const char *cd_filename, StandardTexture *out_tex);
/* Lote com pipeline duplo (CD DMA + GPU LoadImage em ping-pong) e cache residente de VRAM. */
uint32_t Assets_LoadTimsBatch(const char *const *paths, uint32_t count);
void Assets_VramCacheReset(void);
void Assets_VramCacheStats(uint32_t *hits, uint32_t *misses);
int  Assets_VramCacheSelfTest(char *msg);
/* Carrega os sons de g_SpuSoundTable do CD (\ASSETS\AUDIO\, nome 8.3 do AssetCdStager) para a Sound RAM.
 * Devolve quantos foram carregados e conferidos (DT-58). */
int  Assets_LoadGlobalSounds(void);
/* Lê um arquivo inteiro do CD para buf (alinhado a 4). Devolve o tamanho lido, -1 se não existe, -2 se não cabe. */
int  Assets_ReadCdFile(const char *cd_path, void *buf, int max_bytes);
/* 01/11: lê setores seguidos do disco (com as mesmas tentativas e a espera da tampa). Devolve 0 ou -1. */
int  Assets_ReadCdSectors(uint32_t lba, int sectors, void *buf);
/* 30/10: o buffer de 64 KB das leituras de passagem (as TIMs, os sons globais e o banco de sons, um de cada vez e sempre
 * terminados antes da próxima leitura: o LoadImage espera o DrawSync, o envio à SPU espera o DMA) */
void *Assets_FileBuffer(int *bytes);
/* 30/10 (a regra da Sony para a tampa do CD): a leitura que falha espera a tampa fechar (CdlNop, o bit ShellOpen) e lê
 * de novo, até ASSETS_CD_TENTATIVAS vezes. As tentativas da última leitura e quantas vezes a tampa estava aberta; o
 * autoteste força falhas nas próximas N leituras (Assets_CdFalhasDeTeste) para provar o caminho de novo. */
#define ASSETS_CD_TENTATIVAS 8
void Assets_CdUltimaLeitura(int *tentativas, int *tampa);
void Assets_CdFalhasDeTeste(int n);

#endif /* ASSETS_H */
