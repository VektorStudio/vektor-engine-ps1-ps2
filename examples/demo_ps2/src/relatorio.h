/*
 * O relatório da versão de teste (18/11/2026, o item 3 do teste no console do usuário): o jogo grava, na pasta
 * RELATORIO/ ao lado do ELF (pela aba Apps do OPL, no pendrive: mass:/APPS/<JOGO>_TESTE/RELATORIO/), o registro inteiro
 * (REGISTRO.TXT) e fotos da tela (FOTO_NNN.PPM, 640x448), para o usuário trazer ao PC o que aconteceu no console de
 * verdade. Só no build RELATORIO=sim (o ps1cli ps2 entrega --teste); a versão final não tem nada disto.
 *
 * - O registro é gravado nos marcos do boot (Rel_Marco: se o console travar no boot, o arquivo diz até onde foi), a cada
 *   troca de sala e a cada 30 s (o cartão e a USB são lentos: nunca a cada linha).
 * - Por sala: os quadros, o FPS médio, o pior quadro em ms, os quadros lentos (acima de 20 ms) e a memória (o heap).
 * - As fotos: 2 s depois de entrar em cada sala, no 1º quadro acima de 40 ms de cada sala e quando o jogador aperta
 *   L1 + R1 + L2 + R2 juntos (até REL_FOTOS_MAX). Gravar uma foto leva ~1 s: o jogo para nesse instante.
 * O montador do PC (tools/ps2_relatorio/montar_relatorio.py) junta tudo numa página com as fotos.
 * Pela lista de jogos do OPL (a ISO), o pendrive é do OPL e o jogo não grava nele: o relatório só sai pela aba Apps.
 */
#ifndef PS2_RELATORIO_H
#define PS2_RELATORIO_H

#include <tamtypes.h>

#define REL_FOTOS_MAX 40
#define REL_SALA_MAX 32

typedef struct {
    void (*log)(const char *fmt, ...) __attribute__((format(printf, 1, 2)));
    /* o registro inteiro até agora (o buffer do main.c) */
    const char *(*registro)(int *n);
    /* grava a tela pronta em arq (o GravarFoto do main.c) */
    void (*foto)(void *frame, const char *arq);
} RelAcoes;

/* A pasta RELATORIO/ dentro da raiz dos arquivos do jogo (a do ELF). 1 = gravou o primeiro registro. */
int Rel_Iniciar(const RelAcoes *a, const char *raiz);
int Rel_Ligado(void);
/* Um marco do boot ou do jogo: a linha no registro e o arquivo regravado. */
void Rel_Marco(const char *nome);
/* Grava o REGISTRO.TXT agora (se mudou). */
void Rel_Gravar(void);
/* Uma volta do laço: o tempo desde a anterior (ticks do EE), a sala, os botões seguros e a tela pronta deste quadro. */
void Rel_Quadro(u32 agora, const char *sala, int quadro, u32 botoes, void *frame);

/* As contas de uma sala (o resumo e o teste). */
typedef struct {
    char sala[REL_SALA_MAX];
    int quadros, lentos;
    u64 soma;       /* ticks (64 bits: em 32, o relógio de 294,9 MHz estoura em 14,5 s) */
    u32 pior;       /* ticks */
} RelSala;
/* Soma um quadro de dt ticks na sala; 1 = foi lento (acima de 20 ms). */
int Rel_Somar(RelSala *s, u32 dt);
/* O FPS médio em décimos (600 = 60,0) e o pior quadro em décimos de ms. */
void Rel_Medidas(const RelSala *s, int *fps10, int *pior_ms10);
/* RELATORIOTEST: as contas de uma sala (60 quadros de 16,7 ms e 2 de 50 ms; e 30 s a 60 fps, que estourava a soma de
 * 32 bits). 1 = certo. */
int Rel_Teste(char *msg, int max);

#endif
