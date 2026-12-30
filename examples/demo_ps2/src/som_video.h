/*
 * O som dos vídeos: Vorbis (Xiph.Org, libvorbis do ps2sdk-ports, licença BSD) decodificado no EE e mandado para o
 * fluxo de PCM do audsrv (o mesmo da música; som.c troca o formato quando precisa). O Vorbis vem de um arquivo Ogg na
 * memória: o próprio .ogv do vídeo Theora (o som fica junto) ou o .ogg que acompanha um vídeo MPEG (o .m2v não tem
 * som). O conversor do Studio (Ps2Projeto.IntroVideo) grava o som em Vorbis, 24000 Hz, estéreo.
 * O ritmo: quem toca o vídeo chama SomVideo_Alimentar a cada quadro; o som vai na frente o que couber no buffer do
 * audsrv, e o vídeo segue o relógio do EE desde o começo (os dois começam juntos).
 */
#ifndef PS2_SOM_VIDEO_H
#define PS2_SOM_VIDEO_H

#ifdef __cplusplus
extern "C" {
#endif

/* Acha o fluxo Vorbis no Ogg (não copia os dados) e prepara o audsrv. 1 = vai tocar; 0 = não tem som (SomVideo_Erro
 * vazio) ou deu erro (SomVideo_Erro diz qual). */
int SomVideo_Abrir(const unsigned char *ogg, int tamanho);
/* Decodifica e manda ao audsrv o que couber no buffer dele (chamar a cada quadro do vídeo). */
void SomVideo_Alimentar(void);
/* Para o som (o que ficou no buffer do audsrv é cortado) e libera o decodificador. */
void SomVideo_Fechar(void);
/* As amostras (por canal) mandadas ao audsrv desde o SomVideo_Abrir. */
int SomVideo_Amostras(void);
const char *SomVideo_Erro(void);
/* P31: a sincronia. Chamar logo depois de mostrar um quadro (o 1º é o 1): o desvio = a hora do quadro no vídeo
 * ((mostrados - 1) x o tempo do quadro) menos o som já tocado; positivo = o vídeo na frente. SomVideo_Sinc devolve
 * quantos quadros mediu, o desvio médio e o de maior tamanho (com o sinal), em microssegundos. */
void SomVideo_SincQuadro(int mostrados, unsigned int us_por_quadro);
int SomVideo_Sinc(int *medio_us, int *maior_us);

/* Autoteste: decodifica todo o som do Ogg sem tocar e mede a taxa, os canais, as amostras, o tom (cruzamentos do zero
 * no 1º canal) e o tempo de EE. 1 = decodificou; msg recebe as medidas. */
int SomVideo_Teste(const unsigned char *ogg, int tamanho, int *taxa, int *amostras, float *tom, char *msg, int max);

#ifdef __cplusplus
}
#endif

#endif
