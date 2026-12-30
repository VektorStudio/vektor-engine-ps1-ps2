/* Gerado pelo PS1 Engine Studio (FontBuilder) a partir do fonts.json. Não edite à mão. */
#ifndef FONT_DATA_H
#define FONT_DATA_H

#include <stdint.h>

/* Letra no atlas (4 bits): posição e tamanho no atlas, deslocamento até a linha de base e o avanço (pixels). */
typedef struct { uint16_t code; uint8_t u, v, w, h; int8_t xoff, yoff; uint8_t adv, pad; } FontGlyph;

typedef struct {
    const char *id;
    const char *cd_path;        /* \ASSETS\FONTS\<ID>.TIM;1 */
    uint8_t line_h, ascent;
    uint16_t glyph_count;       /* em ordem de código (busca binária) */
    const FontGlyph *glyphs;
} GameFont;

#define TEXT_ALIGN_LEFT   0
#define TEXT_ALIGN_CENTER 1
#define TEXT_ALIGN_RIGHT  2
#define TEXT_FX_NONE      0
#define TEXT_FX_FADE      1
#define TEXT_FX_TYPE      2
#define TEXT_FX_BLINK     3
#define TEXT_FX_SLIDE     4
#define TEXT_FX_SHAKE     5
#define TEXT_FX_WAVE      6
#define TEXT_FONT_BIOS    255

typedef struct {
    uint8_t font;               /* índice em g_Fonts, ou TEXT_FONT_BIOS */
    uint8_t align, scale, effect;
    uint8_t r, g, b, r2, g2, b2; /* cor (em cima) e cor de baixo do degradê */
    uint8_t gradient, shadow, sr, sg, sb;
    int8_t letter, line;        /* espaço extra entre letras e linhas */
    uint8_t pad;
    uint16_t speed;             /* letras/s (máquina de escrever) ou ms (aparecer, piscar, deslizar) */
} TextStyle;

/* Usos (TextUse do Studio): o estilo de cada um, ou -1 = a fonte da BIOS (como antes) */
#define TEXT_USE_TITLE    0
#define TEXT_USE_START    1
#define TEXT_USE_FOOTER   2
#define TEXT_USE_MESSAGE  3
#define TEXT_USE_PROMPT   4
#define TEXT_USE_SUBTITLE 5
#define TEXT_USE_ENDING   6
#define TEXT_USE_SPLASH   7
#define TEXT_USE_COUNT    8

extern const GameFont g_Fonts[];
extern const uint32_t g_FontCount;
extern const TextStyle g_TextStyles[];
extern const uint32_t g_TextStyleCount;
extern const int8_t g_TextUse[TEXT_USE_COUNT];

/* Conferência do autoteste FONTTEST: um texto num estilo (desenhado em 40,40 num fundo preto), a largura que o
 * Studio mede, a cor (0..255) de um pixel do meio de uma letra (x, y a partir do ponto de desenho) e, no retângulo
 * box_w x box_h a partir do ponto de desenho, quantos pixels acendem e a soma das cores de 15 bits deles.
 * style = -1: sem fonte. */
typedef struct {
    int32_t style; const char *text; int32_t width; int32_t px, py; uint8_t rgb[3]; uint8_t pad;
    int32_t box_w, box_h; uint32_t lit, sum;
} FontCheck;
extern const FontCheck g_FontCheck;

#endif
