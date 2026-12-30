/*
 * Vídeo MPEG-1/MPEG-2 decodificado no IPU (o decodificador de hardware do PS2), pelo libmpeg do ps2sdk (AFL-2.0; a
 * cópia com a correção da corrida da conversão de cor fica em src/libmpeg). Cada quadro sai do IPU em blocos de 16x16
 * RGBA, vai para a VRAM (na área do zbuffer, que o jogo limpa depois) e é desenhado na tela inteira.
 * O fluxo é MPEG de vídeo elementar (.m2v), 4:2:0, lados múltiplos de 16, até 640x448 (1120 macroblocos: a conversão
 * de cor vai em pedaços de 1023, corrigida na cópia do libmpeg, DT-90); o conversor do Studio (Ps2Projeto.GerarVideos)
 * já entrega assim e repete o último quadro (o libmpeg não entrega o último). No desenho "ps2gl" (que é dono do GS) o
 * quadro sai em linhas pelo Mpeg_Proximo e vira uma textura do ps2gl (Gl_TocarMpeg, em mundo_gl.cpp).
 */
#ifndef PS2_MPEG_H
#define PS2_MPEG_H

#include <tamtypes.h>
#include <draw.h>

#ifdef __cplusplus
extern "C" {
#endif

typedef struct {
    int quadros;      /* quadros mostrados */
    int largura, altura;
    int r, g, b;      /* a cor do pixel do meio do último quadro (para conferir) */
    int fora;         /* bytes mudados na área de guarda depois do quadro (o IPU escreveu fora): tem de ser 0 */
    int rf, gf, bf;   /* a do último macrobloco (canto de baixo à direita: acima de 1023 macroblocos, vem do 2º pedaço) */
} MpegResultado;

/* Toca o fluxo inteiro (no ritmo dele; som: o Ogg Vorbis que acompanha o vídeo, ou 0 = mudo: o tempo de cada quadro que vem no cabeçalho). botoes: lido a cada quadro; Start
 * ou X pulam (pulou = 1). sem_esperar = 1 decodifica o mais rápido possível (autoteste). 1 = tocou, 0 = não abriu. */
int Mpeg_Tocar(const void *dados, int tamanho, const unsigned char *som, int som_tam, framebuffer_t *frame, zbuffer_t *z,
               u32 (*botoes)(void), int sem_esperar, int *pulou, MpegResultado *res);

/* HE7 (28/11/2026): o mesmo, com o fluxo lido do disco aos poucos (o caminho do Disco_LerParte, como "VIDEO/X.M2V"): um
 * anel de 256 KB enchido por uma thread de leitura no lugar do arquivo inteiro na RAM. O vídeo longo (o de 60 s em
 * 640x448 tem 18 MB, mais que o heap) toca inteiro. */
int Mpeg_TocarArquivo(const char *caminho, const unsigned char *som, int som_tam, framebuffer_t *frame, zbuffer_t *z,
                      u32 (*botoes)(void), int sem_esperar, int *pulou, MpegResultado *res);
/* Os pedaços lidos e as vezes que o vídeo esperou o disco no último fluxo, e 1 se a leitura falhou. */
void Mpeg_FluxoEstado(int *pedacos, int *esperas, int *erro);

/* Quadro a quadro, sem tocar no GS (para o ps2gl): abre (1 = ok), devolve cada quadro em RGBA por linhas (0 = acabou;
 * a memória é do módulo e vale até o próximo quadro) e fecha medindo o último quadro como o Mpeg_Tocar. */
int Mpeg_Abrir(const void *dados, int tamanho);
/* Empresta uma memória para o quadro do vídeo (o pacote de desenho do jogo, parado enquanto o vídeo toca): um quadro de
 * 640x448 precisa de 1,15 MB, que num jogo grande pode não sobrar no heap. 0 = sem empréstimo. */
void Mpeg_EmprestarMemoria(void *p, int bytes);
/* O próximo Mpeg_Abrir ou Mpeg_Tocar destes dados usa o fluxo onde ele está, sem copiar: p alinhado em 64 e com espaço até
 * o múltiplo de 2048 acima de tamanho + 4. Um vídeo do disco, de vários MB, não precisa de duas cópias na RAM. */
void Mpeg_FluxoNoLugar(void *p);
/* Empresta memória (alinhada em 64) só para a arena do decodificador; (0, 0) devolve. */
void Mpeg_EmprestarArena(void *p, int bytes);
/* Por que o último vídeo não abriu (vazio = abriu). */
const char *Mpeg_Erro(void);
const unsigned int *Mpeg_Proximo(int *largura, int *altura, int *ms_por_quadro);
/* O mesmo, com o quadro de mais de 512 de largura já pela metade (a textura do ps2gl): devolve a imagem de
 * (largura / passo) x (altura / passo) em linhas seguidas, a largura e a altura originais e o passo (1 ou 2). A cópia em
 * linhas fica com 1/4 do tamanho (287 KB em vez de 1,15 MB no 640x448). */
const unsigned int *Mpeg_ProximoReduzido(int *largura, int *altura, int *ms_por_quadro, int *passo);
void Mpeg_Fechar(MpegResultado *res);

/* Uma imagem parada na VRAM (a abertura em fases, M12 do porte do PS1; fora do ps2gl): o 1º quadro do fluxo decodificado
 * pelo IPU e posto na VRAM uma vez só (na área do zbuffer, ou, com a tela de 16 bits, numa reserva de 640x448 devolvida no
 * Mpeg_ImagemFechar). O decodificador é fechado logo depois: só a VRAM fica ocupada. 1 = ok (largura e altura da imagem). */
int Mpeg_ImagemAbrir(const void *dados, int tamanho, const zbuffer_t *z, int *largura, int *altura);
/* A tela inteira limpa com a cor (r, g, b) e a imagem aberta no meio, no tamanho dela (cabendo na tela), as duas com o
 * brilho dado: 128 = como são, 0 = preto (o fade sai da cor do vértice, TEXTURE_FUNCTION_MODULATE). Sem imagem aberta,
 * só a cor. Desenha no frame dado e espera o GS terminar. */
void Mpeg_ImagemDesenhar(framebuffer_t *frame, zbuffer_t *z, int r, int g, int b, int brilho);
void Mpeg_ImagemFechar(void);

#ifdef __cplusplus
}
#endif

#endif
