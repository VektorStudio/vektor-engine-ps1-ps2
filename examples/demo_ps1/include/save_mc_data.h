/* Gerado pelo PS1 Engine Studio (MemoryCardFormat). Não edite à mão. */
#ifndef SAVE_MC_DATA_H
#define SAVE_MC_DATA_H

#include <stdint.h>

#define SAVE_MC_HEADER_SIZE 512

/* Nome do arquivo no cartão (ex.: "BASLUS-01001SAVE"); o caminho na BIOS é "bu00:" + nome */
extern const char g_SaveMcFileName[];
/* Título em ASCII, só para exibição no jogo (no cabeçalho ele vai em Shift-JIS) */
extern const char g_SaveMcTitle[];
/* Cabeçalho "SC" pronto: os primeiros 512 bytes do save */
extern const uint8_t g_SaveMcHeader[SAVE_MC_HEADER_SIZE];

#endif /* SAVE_MC_DATA_H */
