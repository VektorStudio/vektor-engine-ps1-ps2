/*
 * O streaming de vozes (item 29c do Anexo C, blueprint E): uma fala longa (um .VAG do disco, o formato que a esteira já
 * gera) toca sem ir inteira para a RAM nem para a RAM de som. Uma thread do EE lê o arquivo em pedaços de VOZ_PEDACO
 * bytes para um anel de VOZ_PEDACOS pedaços, enquanto o jogo segue. O ADPCM do SPU é decodificado no EE, com a mesma
 * conta do VagAdpcmEncoder do Studio, e misturado no fluxo PCM da música (24000 Hz estéreo), que abaixa a música pela
 * metade enquanto a voz fala.
 *
 * Também toca de um bloco da memória (o teste, ou uma voz que já está no pacote).
 */
#ifndef PS2_VOZ_H
#define PS2_VOZ_H

#define VOZ_PEDACO 8192   /* bytes por leitura (512 blocos de 16 = 14.336 amostras) */
#define VOZ_PEDACOS 4     /* o anel: 32 KB */

/* Liga a thread de leitura (uma vez). 1 = pronta. */
int Voz_Iniciar(void);
/* Toca do disco ("VOZ/FALA01.VAG") ou da memória (dados/tamanho, com o cabeçalho VAGp). volume de 0 a 100. 1 = começou. */
int Voz_Tocar(const char *caminho, int volume);
int Voz_TocarMemoria(const unsigned char *dados, int tamanho, int volume);
void Voz_Parar(void);
/* ED2 (21/11/2026): o volume geral da voz (0 a 100, das opções), multiplicado pelo de cada fala */
void Voz_VolumeGeral(int v);
int Voz_Tocando(void);
/* Soma n amostras estéreo (a 24000 Hz) da voz em mix (float, a escala de 16 bits). Devolve quantas tinham voz. */
int Voz_Misturar(float *mix, int n);
/* Decodifica um bloco de 16 bytes do ADPCM do SPU em 28 amostras (h1, h2 = o histórico, atualizado). Devolve as flags. */
int Voz_Bloco(const unsigned char *b, short *saida, int *h1, int *h2);
/* As contas da última voz: os pedaços lidos, as vezes em que a mistura esperou pela leitura e as amostras tocadas. */
void Voz_Estado(int *pedacos, int *esperas, int *amostras);
/* VOZTEST: (1) um bloco montado à mão decodificado com os 5 filtros e os shifts (os valores da conta); (2) uma voz de
 * 3 s gerada na memória tocada pela thread em pedaços e misturada, igual à decodificação de uma vez. 1 = certo. */
int Voz_Teste(char *msg, int max);
/* VOZDISCO (no boot pelo disco): VOZ/TESTE.VAG (o gate grava) tocado do disco pela thread em pedaços e comparado com o
 * mesmo arquivo lido inteiro e decodificado. 1 = certo, -1 = não está no disco. */
int Voz_TesteDisco(char *msg, int max);
/* O mesmo com outro arquivo do disco (ex.: a fala gravada da roda do lobby, VOZ/RODA1.VAG). */
int Voz_TesteArquivo(const char *arq, char *msg, int max);

#endif
