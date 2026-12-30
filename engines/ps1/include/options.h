/*
 * OPÇÕES DO JOGADOR (menu → Opções). Os itens que a tela mostra e os valores com que o jogo começa vêm do roteiro
 * (g_GameFlow.opt_*, Game Director → Estrutura do jogo). O jogador muda na tela; os valores vão para o cartão junto
 * com o save (memcard.c, um bloco "OPTS" depois do save do jogo: saves antigos continuam valendo).
 *
 * - brilho: um retângulo da tela inteira que soma (mais claro) ou subtrai (mais escuro) 8 por passo em cada cor, com
 *   a mistura da GPU (B+F ou B−F); no 0 não desenha nada (não custa nada);
 * - volumes: a música é o volume do CD na SPU (CD-DA e XA); os efeitos, o volume de cada voz ao tocar;
 * - mono: as vozes com o mesmo volume nos dois lados e o CD misturado (CdMix: cada lado recebe metade dos dois);
 * - dificuldade: o dano que o jogador recebe (fácil 1/2, normal, difícil 2x);
 * - velocidade do texto: as mensagens aparecem letra a letra (15, 30 ou 60 letras por segundo, ou na hora);
 * - mira automática: ao mirar, o jogador vira para o inimigo vivo mais perto à frente (até 60 graus de cada lado);
 * - resolução: as larguras que o roteiro libera (SCREEN_WIDTHS, altura 240); troca na hora (Screen_ApplyWidth).
 */
#ifndef OPTIONS_H
#define OPTIONS_H

#include <stdint.h>
#include <stdbool.h>
#include <psxgpu.h>

/* bits de g_GameFlow.opt_items: os itens que a tela mostra (mesma ordem do GameOptionsDef.Items do Studio) */
#define OPT_ITEM_BRILHO      (1u << 0)
#define OPT_ITEM_MUSICA      (1u << 1)
#define OPT_ITEM_EFEITOS     (1u << 2)
#define OPT_ITEM_SOM         (1u << 3)
#define OPT_ITEM_DIFICULDADE (1u << 4)
#define OPT_ITEM_TEXTO       (1u << 5)
#define OPT_ITEM_MIRA        (1u << 6)
#define OPT_ITEM_CARTAO      (1u << 7)
#define OPT_ITEM_RESOLUCAO   (1u << 8)  /* só aparece com SCREEN_WIDTH_COUNT > 1 */
#define OPT_ITEM_BOTOES      (1u << 9)  /* C2: trocar os botões (abre a lista das ações) */
#define OPT_ITEM_IDIOMA      (1u << 10) /* E3: português ou inglês; só aparece se o jogo tem a tradução */
#define OPT_ITEM_VIBRACAO    (1u << 11) /* C1: a vibração do DualShock (desligada por padrão; vai no bloco das preferências) */
#define OPT_ITEM_COUNT       12u

typedef struct Options {
    int8_t brightness;   /* -4..4 */
    uint8_t music;       /* 0..10 */
    uint8_t sfx;         /* 0..10 */
    uint8_t mono;        /* 0 = estéreo, 1 = mono */
    uint8_t difficulty;  /* 0 = fácil, 1 = normal, 2 = difícil */
    uint8_t text_speed;  /* 0 = lenta, 1 = normal, 2 = rápida, 3 = na hora */
    uint8_t auto_aim;    /* 0/1 */
    uint8_t width;       /* índice em SCREEN_WIDTHS (0 = a largura do roteiro) */
} Options;

extern Options g_Options;

/* Os valores com que o jogo começa (o roteiro) */
void Options_Reset(void);

/* Põe os volumes e o mono no hardware (chamar depois de mudar g_Options) */
void Options_Apply(void);

/* Confere e corta para as faixas válidas (o que vem do cartão pode ser de outra versão) */
void Options_Clamp(Options *o);

/* Volume de uma voz ao tocar: mono (média dos lados) e o volume dos efeitos */
void Options_ScaleVoice(int16_t *left, int16_t *right);

/* Volume do CD na SPU com o volume da música (0..0x7FFF) */
int16_t Options_ScaleMusic(int16_t vol);

/* Dano que o jogador recebe com a dificuldade (no mínimo 1 se o dano era positivo) */
int32_t Options_ScaleDamage(int32_t amount);

/* Quantas letras de uma mensagem aparecem depois de ms milissegundos (0xFFFFFFFF = todas) */
uint32_t Options_VisibleChars(uint32_t ms);

/*
 * Brilho: monta o DR_TPAGE (modo de mistura) e o TILE da tela inteira em prims e põe no índice 0 da OT (desenhado
 * por último). Devolve os bytes usados (0 com brilho 0 ou sem espaço).
 */
uint32_t Options_BuildBrightness(int8_t brightness, uint32_t *ot0, uint8_t *prims, uint32_t room, int16_t w, int16_t h);

/* Rótulo e valor de cada item para a tela de Opções (texto da fonte da BIOS, sem acento) */
const char *Options_ItemName(uint32_t item);
void Options_ItemValue(uint32_t item, char *out, uint32_t size);

/* Muda o valor do item (dir = -1 ou +1); devolve true se mudou */
bool Options_Change(uint32_t item, int32_t dir);

/* A largura da tela escolhida (SCREEN_WIDTHS[width]; sem larguras liberadas, SCREEN_W) */
int16_t Options_ScreenWidth(void);

#endif
