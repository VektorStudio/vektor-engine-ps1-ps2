/*
 * A captura de um quadro do PS2 (M13 do porte do PS1, 09/11). No PS1, a captura anda pela ordering table e escreve cada
 * pacote da GPU no TTY. No PS2, o quadro é uma cadeia de DMA: a da VIF1 (o desenho pela VU1, com os comandos VIF nas tags
 * e os UNPACK, MSCAL e DIRECT nos dados) ou a do GIF (o desenho pelo EE). Pedida a captura, o envio do próximo quadro
 * grava a cadeia inteira, já conferida pelo doutor, em host:<nome>.bin, e a tela pronta vai para host:<nome>.ppm.
 *
 * O arquivo (versão 1), todos os números em little-endian:
 *   16 bytes de cabeçalho: "PS2Q", a versão (u32 = 1), o caminho (u32: 1 = VIF1 com as tags levando comandos VIF,
 *   0 = GIF) e o número do quadro (u32);
 *   depois, cada tag na ordem em que o DMA anda: os 16 bytes da tag e os qwc qwords de dados dela (os da própria cadeia
 *   no CNT; os do endereço dela no REF, REFS e REFE). A última é o END (ou o REFE).
 * O tools/ps2debug/quadro.py lê o arquivo, separa os comandos VIF, os pacotes do GIF (o PRIM, os registradores A+D,
 * como o TEX0 de cada textura) e faz o relatório.
 *
 * Só no PC (o host:): rodando pelo disco ou num console sem o ps2link, a captura não grava e diz por quê.
 */
#ifndef PS2_CAPTURA_H
#define PS2_CAPTURA_H

#include <tamtypes.h>

#define CAPTURA_VERSAO 1
#define CAPTURA_NOME 24

typedef struct {
    int tags, qwords, bytes;   /* as tags de DMA, os qwords de dados e o tamanho do arquivo */
    int unpack, direct, mscal; /* os comandos VIF (na cadeia da VIF1) */
    int direct_qwords;         /* os qwords que o DIRECT passou ao GIF */
    unsigned soma;             /* a soma dos bytes gravados (o autoteste confere lendo de volta) */
    int erro;                  /* 0 = gravou; 1 = sem o host:; 2 = sem memória; 3 = a escrita falhou; 4 = a cadeia não acabou */
} CapturaInfo;

/* Pede a captura do próximo quadro em host:<nome>.bin e .ppm (nome NULL ou vazio = "quadro"; letras, números e _). */
void Captura_Pedir(const char *nome);
int Captura_Pedida(void);
/* O número do quadro que o laço vai mandar (o main.c, a cada volta): vai no cabeçalho da captura. */
void Captura_Marcar(unsigned quadro);
/* Logo antes do envio, com a cadeia já conferida pelo doutor: grava a cadeia, se pedida (tte = 1 na VIF1, 0 no GIF).
 * Devolve 1 se gravou agora. */
int Captura_Cadeia(const void *inicio, int tte);
/* Depois do quadro desenhado: 1 uma vez, com o nome do .ppm para a foto da tela (host:<nome>.ppm). */
int Captura_Feita(char *ppm, int max);
const CapturaInfo *Captura_Info(void);
/* Lê de volta o arquivo gravado e confere o tamanho e a soma (o CAPTURATEST): 1 = igual. */
int Captura_Conferir(char *msg, int max);
/* CAPTURACADEIA: uma cadeia montada aqui (CNT com UNPACK e MSCAL, REF com DIRECT, END) gravada num arquivo e lida de
 * volta; os números do caminho (as tags, os qwords, os comandos VIF) têm de bater. 1 = certo, 2 = sem o host: (SKIP). */
int Captura_Teste(const char *arquivo, char *msg, int max);

#endif
