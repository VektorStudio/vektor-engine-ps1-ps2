/*
 * Leitura própria de um arquivo Ogg (RFC 3533) que está na memória, um fluxo por vez: o vídeo (Theora, video.c) e o
 * som (Vorbis, som_video.c) leem o mesmo .ogv cada um com o seu leitor, na sua posição. O libogg do ps2sdk-ports não é
 * usado para isso: ele recusa as páginas cujo número de série tem o bit 31 ligado no PCSX2 com a BIOS de verdade (ver
 * ogg_leitor.c). Só o tipo ogg_packet do libogg é usado, porque é o que o libtheora e o libvorbis recebem.
 */
#ifndef PS2_OGG_LEITOR_H
#define PS2_OGG_LEITOR_H

#include <ogg/ogg.h>

typedef struct {
    const unsigned char *dados;
    int tam, pos;
    unsigned char serie[4];        /* o número de série do fluxo escolhido, como está no arquivo */
    unsigned char *pac;            /* o pacote sendo montado */
    int pac_n, pac_max;
    const unsigned char *pag;      /* a página atual: a tabela de segmentos e os dados */
    int seg_n, seg_i, dado_pos;
    ogg_int64_t pacotes;
    char erro[96];
} OggLeitor;

/* Começa a ler (não copia os dados). pac_max: o maior pacote aceito. 1 = ok (0: sem memória). */
int Ogg_Iniciar(OggLeitor *l, const unsigned char *dados, int tamanho, int pac_max);
/* Vai para o próximo fluxo do arquivo (a próxima página com a flag de começo de fluxo) e lê o 1º pacote dele.
 * 1 = achou (op tem o 1º cabeçalho), 0 = não há mais fluxos. */
int Ogg_ProximoFluxo(OggLeitor *l, ogg_packet *op);
/* O próximo pacote do fluxo escolhido; 0 = acabou (ou erro, em l->erro). */
int Ogg_Pacote(OggLeitor *l, ogg_packet *op);
void Ogg_Fechar(OggLeitor *l);

#endif
