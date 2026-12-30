/*
 * A abertura em fases do PS2 (M12 do porte do PS1, 10/11): antes da intro, cada fase é uma tela com a cor de fundo, a
 * imagem de assets/telas no meio (opcional) e o aparecer, o ficar e o sumir com a curva da fase (linear, ou suave:
 * (1 - cos(pi t)) / 2), como as splash_phases do PS1. Start ou X pulam o resto (se o projeto deixa).
 *
 * As fases vêm do "abertura" do ps2projeto.json; o build gera a tabela em src/abertura_ia.c (Ps2Abertura no Core). O
 * desenho é o Mpeg_ImagemAbrir/Desenhar do mpeg.c (a imagem decodificada pelo IPU uma vez só, na VRAM; o fade pela cor
 * do vértice); quem toca é o main.c, fora do ps2gl. Este módulo tem a tabela e a conta do brilho de cada quadro.
 */
#ifndef PS2_ABERTURA_H
#define PS2_ABERTURA_H

#include <tamtypes.h>

#define ABERTURA_FASES 6
#define ABERTURA_LINEAR 0
#define ABERTURA_SUAVE 1

typedef struct {
    const char *imagem;          /* o nome em assets/telas (o g_ImagensIa) ou 0: só a cor */
    unsigned char r, g, b;       /* o fundo (0..255) */
    unsigned char curva;         /* ABERTURA_LINEAR ou ABERTURA_SUAVE */
    unsigned short aparecer, ficar, sumir; /* quadros (60 por segundo) */
    unsigned char centro[3];     /* a cor esperada no meio da tela no meio do ficar (o Core tira da imagem ou do fundo) */
    unsigned char livre;
} Ps2FaseAbertura;

extern const Ps2FaseAbertura g_Abertura[];
extern const int g_AberturaCount;
extern const int g_AberturaPular; /* 1 = Start ou X pulam */

/* O brilho (0..128) da fase no quadro fr: o aparecer, o ficar em 128 e o sumir até 0. */
int Abertura_Brilho(const Ps2FaseAbertura *f, int fr);
int Abertura_Quadros(const Ps2FaseAbertura *f);
/* ABERTURATEST (a parte da conta): as pontas da curva, a suave mais lenta que a linear no começo do aparecer e mais
 * rápida no meio, o ficar em 128, o sumir espelhado e a fase de 0 quadros de aparecer. 1 = certo. */
int Abertura_Teste(char *msg, int max);

/* Boot estilizado original Vektor PS2 quando o projeto nao traz video/splash customizado */
int Abertura_BootEstilizado(int fr, float *brilho, float *escala, char *titulo, int max);
int Abertura_TesteBoot(char *msg, int max);

#endif
