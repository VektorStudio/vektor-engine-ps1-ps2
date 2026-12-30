/*
 * O céu da sala (HE8, 22/11/2026): um cubo de 6 faces em volta da câmera, desenhado logo depois da limpeza da tela, sem
 * gravar o Z (o ZTST ALWAYS com o ZMSK) e sem neblina: tudo o que a sala desenha depois fica na frente dele.
 * O arquivo .CEU (feito no PC: ps1cli ps2 ceu) tem as 6 imagens quadradas em 256 cores:
 *   - o cabeçalho de 16 bytes: "CEU1", o lado (u16: 32, 64 ou 128), 0 (u16), 6 (u32) e 0 (u32);
 *   - as 6 faces, na ordem frente (-Z), trás (+Z), direita (+X), esquerda (-X), cima (+Y) e baixo (-Y); cada uma com a
 *     paleta (256 cores RGBA, o R no byte de baixo) e os índices (lado x lado, a linha de cima primeiro).
 * Cada imagem é a vista de dentro do cubo: a frente é o que o jogador vê com o yaw 0 (olhando para -Z), com +X à
 * direita; as laterais com o +Y para cima; a de cima vista olhando para cima a partir da frente (o alto da imagem fica
 * para +Z) e a de baixo olhando para baixo (o alto da imagem fica para -Z).
 * A VRAM das 6 faces (até 128 px: 96 KB e as paletas) é pedida no primeiro céu e fica; a RAM do arquivo volta logo depois
 * da subida. No Lua: ps2.ceu("CEU/NOME.CEU") liga, ps2.ceu() desliga; a troca de sala desliga.
 */
#ifndef PS2_CEU_H
#define PS2_CEU_H

#include <tamtypes.h>
#include <draw.h>
#include <math3d.h>

#define CEU_FACES 6
#define CEU_LADO_MAX 128
#define CEU_CAB 16

/* Lê o .CEU do disco (ou do host:) e sobe as 6 faces para a VRAM. 1 = ligado; 0 com o motivo em erro. */
int Ceu_Carregar(const char *caminho, char *erro, int max);
/* O mesmo com o arquivo na memória (o buffer continua do chamador). */
int Ceu_DeMemoria(const unsigned char *buf, int tam, char *erro, int max);
void Ceu_Desligar(void);
int Ceu_Ligado(void);
/* No pacote do quadro, logo depois da limpeza: as 6 faces pela matriz local -> tela do cubo (o cubo centrado na câmera),
 * sem gravar o Z, e os testes de sempre de volta. orcamento: o do pacote do quadro (NULL = sem conta). */
qword_t *Ceu_Emitir(qword_t *q, MATRIX local_screen, const zbuffer_t *z, int *orcamento);
/* CEUTEST: um céu de 7 cores montado na memória, desenhado com a câmera na frente, virada para os lados, para cima e para
 * baixo; o meio da tela lido de volta tem a cor da face certa, e a frente não sai espelhada. 1 = certo; -1 = sem como
 * conferir (o emulador não devolve o desenho). */
int Ceu_Teste(framebuffer_t *frame, zbuffer_t *z, MATRIX view_screen, char *msg, int max);

#endif
