/*
 * Os sons de ambiente (item 49j): o vento no pátio, a goteira no porão, a máquina na sala das caldeiras. Cada um é um som
 * do jogo (g_Sons) tocando em laço:
 *   - a zona: uma caixa no mundo; dentro dela o volume é cheio e, fora, cai em linha reta até zero na borda (metros);
 *     com um reverb (o nome do reverb.h), ele vale enquanto o jogador está dentro e a sala volta ao dela na saída;
 *   - o ponto: um lugar no mundo com o alcance; o volume e o lado (esquerda/direita) pela câmera, como o som 3D.
 * O audsrv não tem como parar uma voz do SPU2 em laço (só o volume), então o ambiente é misturado no EE, no mesmo fluxo
 * PCM da música e da voz (24000 Hz estéreo, musica.c): o ADPCM do som é decodificado aqui (Voz_Bloco), sem usar as 24
 * vozes. O volume desliza (sem estalo) e só os AMB_MIX mais altos tocam ao mesmo tempo. O volume dos efeitos das opções
 * vale para eles. Somem na troca de sala.
 * No Lua: ps2.ambiente(som, x0, y0, z0, x1, y1, z1 [, volume [, borda [, reverb]]]), ps2.ambiente_ponto(som, x, y, z
 * [, volume [, alcance]]) e ps2.ambientes_limpar().
 */
#ifndef PS2_AMBIENTE_H
#define PS2_AMBIENTE_H

#define AMB_MAX 16
#define AMB_MIX 6
#define AMB_BORDA 3.0f    /* metros de fade fora da zona, se não disser */
#define AMB_ALCANCE 12.0f /* o alcance padrão do ponto */

/* Uma zona (a caixa de min a max). reverb: o nome do reverb dentro dela (0 ou "" = o da sala). Devolve o número ou -1. */
int Amb_Zona(int som, const float *min, const float *max, int volume, float borda, const char *reverb);
/* Um ponto no mundo. Devolve o número ou -1. */
int Amb_Ponto(int som, const float *pos, int volume, float alcance);
void Amb_Apagar(int n);
void Amb_Limpar(void);
/* Um quadro: o jogador em j e a world_view da câmera (o lado dos pontos). Liga o fluxo da música se precisar. */
void Amb_Quadro(const float *j, const float *vista);
/* Soma n amostras estéreo do ambiente em mix (a escala de 16 bits). Devolve 1 se somou alguma coisa. */
int Amb_Misturar(float *mix, int n);
/* 1 enquanto algum ambiente soa (ou vai soar). */
int Amb_Tocando(void);
/* O volume dos efeitos das opções (0..100). */
void Amb_VolumeGeral(int pct);
/* O maior valor (a escala de 16 bits, com a fração: um som baixinho também conta) que o ambiente somou no fluxo desde a última chamada (zera ao ler). */
float Amb_Pico(void);
/* 1 se o ambiente n ainda existe (o AMBJOGO: a troca de sala apaga). */
int Amb_Existe(int n);
/* O que o ambiente n tem agora (o diagnóstico do AMBJOGO): o volume das opções, o alvo e o ganho de agora (o maior lado),
 * os blocos de ADPCM e a amostra decodificada de agora. */
void Amb_Estado(int n, float *geral, float *alvo, float *ganho, int *blocos, int *amostra);
/* O reverb que as zonas pediram agora ("" = o da sala). */
const char *Amb_Reverb(void);
/* AMBTEST: um som de teste em laço fora da linha: dentro da zona o nível cheio, na metade da borda a metade, longe nada; o
 * reverb da zona dentro e o da sala de volta fora; o ponto à direita mais alto na direita; o volume das opções; o
 * limpar em silêncio. 1 = certo. */
int Amb_Teste(char *msg, int max);

#endif
