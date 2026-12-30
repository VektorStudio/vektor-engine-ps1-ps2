/*
 * O fundo pré-renderizado com câmera fixa (HE17, 22/11/2026; docs/ps2/FUNDO_PRE_RENDERIZADO.md).
 * Cada fundo é um .FND feito no PC (ps1cli ps2 fundo): a imagem de 640x448 em 256 cores, o Z da mesma cena e a câmera.
 * Com a câmera na zona do fundo (camera.c, CAMERA_FUNDO), o quadro começa pelo fundo no lugar da limpeza da tela:
 *   - a imagem fica na VRAM (287 KB e a paleta), subida uma vez por troca de fundo;
 *   - o Z sobe a cada quadro para o zbuffer (1,1 MB pela VIF1, antes da parte 1 do quadro);
 *   - a imagem é desenhada em faixas de 32 pixels sem gravar o Z; o jogador e os atores vêm depois, pelo teste de Z.
 * Só no desenho pela VU1 (o padrão). A memória (1,4 MB na RAM e a área da VRAM) é pedida no primeiro fundo e fica.
 */
#ifndef PS2_FUNDO_H
#define PS2_FUNDO_H

#include <tamtypes.h>
#include <draw.h>

#define FUNDO_MAX 16
#define FUNDO_L 640
#define FUNDO_A 448

/* Lê o .FND do disco (ou do host:) e devolve o id (0..FUNDO_MAX-1), ou -1 com o motivo em erro. pos e alvo saem com a
 * câmera do arquivo (podem ser 0). */
int Fundo_Carregar(const char *caminho, float *pos, float *alvo, char *erro, int max);
/* O mesmo com o arquivo já na memória (o buffer passa a ser do fundo.c: memalign(64), liberado no Fundo_Limpar). */
int Fundo_DeMemoria(unsigned char *buf, int tam, float *pos, float *alvo, char *erro, int max);
/* Apaga os fundos da sala (a memória dos arquivos; a área da VRAM e os buffers ficam para a próxima). */
void Fundo_Limpar(void);
int Fundo_Quantos(void);
/* O fundo deste quadro (-1 = nenhum): prepara a imagem e o Z se mudou (espera o quadro em voo). 1 = há fundo. */
int Fundo_Usar(int id, const zbuffer_t *z);
int Fundo_Ativo(void); /* o fundo deste quadro, ou -1 */
/* Na cadeia da VIF1 do quadro (antes da parte 1): a imagem (se mudou) e o Z. */
void Fundo_Enviar(void);
/* Na parte 1, no lugar do draw_clear: a imagem em faixas, sem gravar o Z, e o ZBUF de volta. */
qword_t *Fundo_Desenhar(qword_t *q, const framebuffer_t *frame, const zbuffer_t *z);
/* FUNDOTEST: um fundo de duas cores (a metade esquerda a 3 m, a direita a 20 m) montado na memória como um .FND (o Z em
 * LZ4), enviado pelo GIF; um quadrado vermelho a 8 m por cima; lido de volta da tela. 1 = certo. */
int Fundo_Teste(framebuffer_t *frame, zbuffer_t *z, char *msg, int max);

#endif
