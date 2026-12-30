/*
 * A música em áudio (item 42a, a DT-111): uma faixa que é um Ogg Vorbis (a música gerada pelo ACE-Step na Produção IA,
 * ou um .ogg/.wav do projeto, que o Studio converte para Vorbis, 24000 Hz, estéreo) em vez de um MIDI. O Vorbis é
 * decodificado no EE, com o mesmo leitor de Ogg e o libvorbis do som dos vídeos (som_video.c), mas com os decodificadores
 * próprios: o som de um vídeo e a música não brigam.
 * Preparar o decodificador de um Vorbis (o vorbis_synthesis_init, que monta as tabelas dos livros de código) custa ~80 ms
 * de EE: feito na hora da troca, o quadro engasgaria. Por isso cada faixa em áudio tem a sua vaga, preparada uma vez no
 * carregamento (MusAudio_Preparar); tocar, trocar e voltar ao começo do laço só reiniciam o decodificador já pronto
 * (o vorbis_synthesis_restart), o que é barato. O musica.c chama MusAudio_Misturar no lugar do sequenciador quando a
 * faixa é de áudio, e o resto (o volume, o fade da troca, a voz e o ambiente por cima) é o mesmo das faixas MIDI.
 */
#ifndef PS2_MUSICA_AUDIO_H
#define PS2_MUSICA_AUDIO_H

#define MUSAUDIO_VAGAS 8 /* faixas em áudio preparadas ao mesmo tempo (a última é do MUSICAUDIO) */

/* Prepara a vaga com o Ogg (não copia os dados). 1 = pronto; 0 = não é Vorbis de 24000 Hz com 1 ou 2 canais
 * (MusAudio_Erro diz) ou a vaga não existe. */
int MusAudio_Preparar(int vaga, const unsigned char *ogg, int tamanho);
/* Solta a memória da vaga. */
void MusAudio_Liberar(int vaga);
int MusAudio_Pronta(int vaga);
/* Começa a vaga do começo (a que tocava para). 0 = a vaga não está pronta. */
int MusAudio_Tocar(int vaga);
void MusAudio_Parar(void);
/* Soma n amostras estéreo (a 24000 Hz) da vaga que toca em mix, na escala de 16 bits. No fim: com repetir, volta ao
 * começo; sem, para. Devolve as amostras que tinham som (n = tocou tudo; menos = acabou). */
int MusAudio_Misturar(float *mix, int n, int repetir);
/* 1 enquanto uma vaga toca. */
int MusAudio_Aberta(void);
/* As amostras (por canal) tocadas desde o tocar e as voltas do laço. */
int MusAudio_Tocadas(void);
int MusAudio_Voltas(void);
const char *MusAudio_Erro(void);
/* Os microssegundos do último preparo (os cabeçalhos e o decodificador) e do último tocar/voltar ao começo. */
void MusAudio_Custo(int *us_cab, int *us_init, int *us_tocar);

#endif
