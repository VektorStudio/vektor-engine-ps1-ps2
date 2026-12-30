/*
 * ATUALIZAÇÃO AO VIVO (hot reload): o Studio grava a sala, as texturas e os scripts recompilados numa pasta do PC
 * (projects/<jogo>/build/vivo) e aumenta o número em VIVO.TXT; o jogo, rodando no DuckStation com o PCDrv ligado
 * nessa pasta, percebe e recarrega a sala atual sem reiniciar. Ver docs/ATUALIZACAO_AO_VIVO.md.
 *
 * Só existe nos builds de desenvolvimento com PS1_HOTRELOAD (o Studio, "Ao vivo"): o PCDrv usa instruções "break" que
 * o emulador intercepta; num console de verdade elas travariam. Sem PS1_HOTRELOAD tudo aqui é vazio e o jogo lê só o CD.
 */
#ifndef HOTRELOAD_H
#define HOTRELOAD_H

#include <stdint.h>

/* Liga o PCDrv e lê a versão inicial. 1 = o emulador tem o PCDrv ligado. */
int HotReload_Init(void);
int HotReload_Active(void);
uint32_t HotReload_Version(void);

/* Lê um arquivo do CD ("\ASSETS\MODELS\SALA001.TMD;1") da pasta do PC (ASSETS\MODELS\SALA001.TMD), se estiver lá.
 * Devolve os bytes, -1 se não está na pasta (leia do CD) ou -2 se não cabe. */
int HotReload_ReadCdFile(const char *cd_path, void *buf, int max_bytes);

/* Lê um arquivo da raiz da pasta do PC (ex.: "EVENTOS.BIN"). Mesmos retornos. */
int HotReload_ReadFile(const char *pc_name, void *buf, int max_bytes);

/* A cada ~0,5 s lê VIVO.TXT; 1 = o Studio mandou uma versão nova (recarregue). */
int HotReload_Poll(uint32_t vblanks);

/* Grava um arquivo na pasta do PC (autoteste). Bytes gravados ou -1. */
int HotReload_WriteFile(const char *pc_name, const void *data, int bytes);

#endif
