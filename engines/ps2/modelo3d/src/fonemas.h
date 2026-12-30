/*
 * A fala por fonemas (o porte da voz por fonema do PS1; reescrito pelo Claude Code em 08/11/2026, regra 18): o texto
 * em português vira uma fila de formas de boca com a duração de cada uma, para a boca de quem fala mexer sem áudio
 * (o ps2.fala do script.c monta a tabela da boca.c a partir dela). Lê o UTF-8 com os acentos do português.
 */
#ifndef PS2_FONEMAS_H
#define PS2_FONEMAS_H

/* As formas da boca (o índice que o script.c converte para o visema e a abertura da boca.c). */
enum {
    BOCA_FECHADA,   /* silêncio, pausa, m b p */
    BOCA_I,         /* i e (os lábios esticados, pouco abertos) */
    BOCA_A,         /* a (a mais aberta) */
    BOCA_O,         /* o u (redonda) */
    BOCA_DENTES,    /* f v s z x ch (os dentes à mostra) */
    BOCA_CONSOANTE, /* as outras consoantes (quase fechada) */
    BOCA_FORMAS
};

typedef struct {
    unsigned char boca;   /* BOCA_* */
    unsigned char quadros; /* a duração em quadros de 1/60 s (no mínimo 1) */
} Fonema;

/* Converte o texto; velocidade 1 = a fala normal (2 = o dobro da pressa; presa entre 0,25 e 4). Devolve quantos
 * fonemas couberam em f (até max). Letras repetidas da mesma forma se juntam numa só, com as durações somadas. */
int Fonemas_Texto(const char *texto, float velocidade, Fonema *f, int max);
/* FONEMASTEST: as vogais abrem, o m fecha, o acento é lido, a pontuação pausa, a pressa encurta e o limite é
 * respeitado. */
int Fonemas_Teste(char *msg, int max);

#endif
