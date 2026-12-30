/**
 * ==============================================================================
 * PS1 ENGINE - A VOZ POR FONEMA DOS NPCs (Bloco 3, 29/10)
 * ==============================================================================
 * O Studio sintetiza no build um banco de 16 fonemas (Core/Audio/PhonemeVoice.cs: o espaço "FONEMA" do banco de sons,
 * um VAG de 768 bytes: cada fonema são 84 amostras, 3 blocos de 48 bytes). Enquanto a mensagem de um NPC aparece
 * letra a letra, cada letra nova toca o pedaço do fonema dela (o endereço do banco + 48 x fonema) numa voz do grupo da
 * cena, com o tom do timbre de quem fala (o registrador de pitch da SPU: 84 amostras por ciclo, então o pitch é o tom
 * vezes 84 x 4096 / 44100), o desvio de cada vogal e a entonação da frase: a pergunta (?) sobe +320 no pitch nas
 * últimas letras, a exclamação (!) fala mais alto e com o ataque seco, e a vírgula e o ponto calam a voz e seguram o
 * texto um pouco (a respiração). A mandíbula do NPC abre pela vogal (o mesmo giro do lip-sync).
 * Sem o FONEMA no banco (a Sound RAM cheia: ele é opcional), o texto aparece igual, sem som.
 * ==============================================================================
 */
#ifndef VOZ_H
#define VOZ_H

#include <stdint.h>
#include "characters.h"

/* a ordem do banco (PhonemeVoice.Names do Studio) */
#define VOZ_FN_A 0
#define VOZ_FN_E 1
#define VOZ_FN_I 2
#define VOZ_FN_O 3
#define VOZ_FN_U 4
#define VOZ_FN_M 5
#define VOZ_FN_N 6
#define VOZ_FN_S 7
#define VOZ_FN_F 8
#define VOZ_FN_X 9
#define VOZ_FN_P 10
#define VOZ_FN_T 11
#define VOZ_FN_K 12
#define VOZ_FN_L 13
#define VOZ_FN_R 14
#define VOZ_FN_B 15
#define VOZ_FONEMAS 16
#define VOZ_FN_BYTES 48   /* 84 amostras = 3 blocos de 16 bytes do ADPCM */
#define VOZ_SILENCIO (-1) /* espaço, pontuação, letra muda (o h) */
#define VOZ_PAUSA (-2)    /* a vírgula, o ponto: a voz cala e o texto segura (a respiração) */

/* os timbres de quem fala */
#define VOZ_HOMEM   0 /* grave */
#define VOZ_MULHER  1 /* aguda */
#define VOZ_IDOSO   2 /* trêmulo (o tom oscila) e o ataque lento */
#define VOZ_MONSTRO 3 /* gutural (bem grave, o tom treme irregular) */
#define VOZ_RADIO   4 /* a voz do rádio: o tom do meio, mais baixa e picotada */
#define VOZ_TIMBRES 5
#define VOZ_SEM_VOZ 0xFF /* a mensagem sem voz (o examinar, os avisos) */

#define VOZ_PERGUNTA_SOBE 320 /* o quanto a pergunta sobe no pitch nas últimas letras */
#define VOZ_PERGUNTA_LETRAS 6 /* em quantas letras antes do "?" */
#define VOZ_PAUSA_VIRGULA_MS 160
#define VOZ_PAUSA_PONTO_MS 320

/* O fonema da letra (o código Unicode, já com os acentos do português; a próxima letra decide o "c", o "ch" e o
 * "lh"/"nh") ou VOZ_SILENCIO / VOZ_PAUSA. */
int Voz_Fonema(uint32_t cp, uint32_t prox);

/* O pitch (registrador da SPU) do fonema f no timbre, com a pergunta a "ate_fim" letras do "?" (ou -1 sem pergunta). */
uint16_t Voz_Pitch(uint8_t timbre, int f, int32_t ate_fim, uint32_t letra);

/* Começa a fala de um NPC (timbre, quem mexe a boca: NULL = ninguém). */
void Voz_Comecar(uint8_t timbre, const CharModel *falante);
/* A letra que acabou de aparecer: toca o fonema dela. ate_pergunta: quantas letras até o "?" da frase (-1 sem);
 * exclama: a frase acaba em "!". */
void Voz_Letra(uint32_t cp, uint32_t prox, int32_t ate_pergunta, int exclama);
/* A fala acabou (a mensagem fechou ou todo o texto já apareceu): solta a voz e fecha a boca. */
void Voz_Parar(void);
/* Uma vez por quadro: o tremor do timbre, a boca fechando no silêncio. */
void Voz_Quadro(void);

int Voz_Falando(void);
uint8_t Voz_Timbre(void);
const CharModel *Voz_Falante(void);
/* o giro da mandíbula de quem fala agora (Q12, o mesmo do lip-sync); 0 para os outros */
int32_t Voz_MandibulaFor(const CharModel *model);
/* para o autoteste: a voz da SPU e o último fonema e pitch tocados */
int Voz_Canal(void);
int Voz_UltimoFonema(void);
uint16_t Voz_UltimoPitch(void);
uint32_t Voz_Tocados(void);

#endif
