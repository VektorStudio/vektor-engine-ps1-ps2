/**
 * ==============================================================================
 * PS1 ENGINE - FONTES E TÍTULOS (fonts.json do Studio, gerado em font_data.c)
 * ==============================================================================
 * Cada fonte é um atlas de 4 bits (16 cores) na VRAM, depois das texturas: índice 0 = transparente, 1 = contorno,
 * 2..15 = do contorno ao branco. Cada letra vira um POLY_GT4 cuja cor dos cantos multiplica a textura (128 = a cor
 * do atlas): assim a mesma fonte sai em qualquer cor, com degradê de cima para baixo e com sombra (a mesma letra na
 * cor da sombra, deslocada). Os efeitos (aparecer, máquina de escrever, piscar, deslizar, tremer, onda) dependem
 * só do tempo (ms) que o chamador passa. As contas são as mesmas da prévia do Studio (FontAtlas.Draw).
 *
 * Os textos chegam em UTF-8 (com acento). A fonte da BIOS não tem acento: Text_Ascii tira os acentos para o
 * FntPrint (igual ao GameFlowDef.ForBiosFont do Studio).
 * ==============================================================================
 */
#ifndef FONT_H
#define FONT_H

#include <stdbool.h>
#include <stdint.h>
#include "font_data.h"

/* Tempos padrão dos efeitos quando o estilo tem speed = 0 */
#define TEXT_FADE_MS   600u   /* aparecer: do preto à cor */
#define TEXT_BLINK_MS  500u   /* piscar: aceso, apagado */
#define TEXT_SLIDE_MS  400u   /* deslizar: sobe 24 px até o lugar */
#define TEXT_TYPE_CPS  20u    /* máquina de escrever: letras por segundo */
#define TEXT_SLIDE_PX  24

/* Carrega os atlas do CD para a VRAM (usa a memória da sala 1: chame antes da 1ª sala). Mostra FONTLOAD. */
void Font_Init(void);

/* O estilo dá para desenhar (existe, tem fonte própria e a fonte carregou)? */
bool Text_StyleReady(int style);
/* Estilo de um uso (TEXT_USE_*) que dá para desenhar, ou -1 (escreva com a fonte da BIOS, como antes). */
int Text_UseStyle(int use);

/* Relógio para os efeitos (ms desde que o console ligou, pelos quadros de vídeo). */
uint32_t Text_NowMs(void);

/* UTF-8 -> ASCII para a fonte da BIOS (À..ÿ sem acento; o resto vira '?'). Devolve um de 8 buffers que giram. */
const char *Text_Ascii(const char *utf8);

/* Largura (pixels da tela) da linha mais larga e altura total (linhas x passo). */
int Text_Measure(int style, const char *utf8);
int Text_Height(int style, const char *utf8);
/* Passo entre linhas (pixels). */
int Text_LineStep(int style);

/*
 * Desenha no índice ot (OT invertida: o que é posto antes no mesmo índice é desenhado por último, então desenhe o
 * texto ANTES das caixas que ficam atrás dele no mesmo índice). x = referência do alinhamento, y = topo da 1ª
 * linha. '\n' quebra a linha. Devolve quantas letras desenhou.
 */
int Text_Draw(uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size,
              int style, const char *utf8, int x, int y, uint32_t t_ms);
/* Igual, com várias linhas (a máquina de escrever segue de uma para a outra). */
int Text_DrawLines(uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size,
                   int style, const char *const *lines, uint32_t count, int x, int y, uint32_t t_ms);
/*
 * Um uso (TEXT_USE_*) com o estilo dele: x pelo alinhamento do estilo (24, 160 ou 296), y = topo da 1ª linha ou,
 * com center_y, o meio do bloco. Devolve false se o uso não tem estilo (escreva com a fonte da BIOS, como antes).
 */
/* Fonte da BIOS numa tela de 480 linhas: pula as 30 linhas a mais (bottom = 1, texto de baixo) ou metade delas
 * (bottom = 0, texto do meio), antes das quebras de linha de sempre. Com 240 linhas não faz nada. */
void Text_BiosPad(int bottom);

bool Text_DrawUse(uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size,
                  int use, const char *const *lines, uint32_t count, int y, bool center_y, uint32_t t_ms);
/* O mesmo com o número do estilo (a mensagem de um objeto); false = esse estilo não dá para desenhar. */
bool Text_DrawIndex(uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size,
                    int st, const char *const *lines, uint32_t count, int y, bool center_y, uint32_t t_ms);
/* Com um estilo montado na hora (o autoteste desliga a sombra e alinha à esquerda). */
int Text_DrawStyle(uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size,
                   const TextStyle *st, const char *const *lines, uint32_t count, int x, int y, uint32_t t_ms);
/* Alguma fonte bitmap PT-BR esta carregada na VRAM? */
bool Font_HasBitmap(void);
/* Desenha texto UTF-8 (com acentos PT-BR) usando estilo do uso ou a 1a fonte bitmap carregada.
 * Retorna true se desenhou via GPU; false se nenhuma fonte bitmap esta carregada (fallback BIOS). */
bool Font_DrawUiText(uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size,
                     int use, const char *utf8, int x, int y, uint8_t r, uint8_t g, uint8_t b);

#endif
