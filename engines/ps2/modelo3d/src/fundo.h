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
#define FUNDO_CAMADAS_MAX 8

/* Camada animada sobre o fundo pre-renderizado (neon, brilho, nevoa, fumaca, agua) com teste de Z opcional. */
typedef struct {
    int   ativo;
    int   z_teste;      /* 1 = respeita o zbuffer (atores passam atras/na frente), 0 = sem teste de Z */
    float x, y, w, h;   /* retangulo em pixels da tela (640x448) */
    float z_metros;     /* profundidade em metros (convertida para Z do GS) */
    unsigned char r, g, b, a;
    int   modo;         /* 0 = alpha normal, 1 = aditivo (brilho/neon), 2 = subtrativo (sombra/fumaca) */
    float scroll_x;     /* deslocamento continuo em px/s */
    float scroll_y;
    float flicker_hz;   /* frequencia de piscar (0 = constante) */
    float pulse_amp;    /* amplitude de respiracao do alpha 0..1 */
    float fase_x, fase_y, tempo;
} FundoCamada;

/* Lê o .FND do disco (ou do host:) e devolve o id (0..FUNDO_MAX-1), ou -1 com o motivo em erro. pos e alvo saem com a
 * câmera do arquivo (podem ser 0). */
int Fundo_Carregar(const char *caminho, float *pos, float *alvo, char *erro, int max);
/* Apaga os fundos da sala (a memória dos arquivos; a área da VRAM e os buffers ficam para a próxima). */
void Fundo_Limpar(void);
/* O fundo deste quadro (-1 = nenhum): prepara a imagem e o Z se mudou (espera o quadro em voo). 1 = há fundo. */
int Fundo_Usar(int id, const zbuffer_t *z);
/* Na cadeia da VIF1 do quadro (antes da parte 1): a imagem (se mudou) e o Z. */
void Fundo_Enviar(void);
/* Na parte 1, no lugar do draw_clear: a imagem em faixas, sem gravar o Z, e o ZBUF de volta. */
qword_t *Fundo_Desenhar(qword_t *q, const framebuffer_t *frame, const zbuffer_t *z);
/* Camadas animadas sobre o fundo pre-renderizado (zero malloc). */
void Fundo_CamadaLimpar(void);
int  Fundo_CamadaAdd(float x, float y, float w, float h, float z_metros,
                     int r, int g, int b, int a, int modo,
                     float scroll_x, float scroll_y, float flicker_hz, float pulse_amp, int z_teste);
void Fundo_CamadaAtiva(int id, int ativo);
int  Fundo_CamadaCont(void);
void Fundo_CamadaPasso(float dt_seg);
/* Desenha as camadas animadas ativas apos os atores 3D, respeitando o zbuffer quando z_teste=1. */
qword_t *Fundo_DesenharCamadas(qword_t *q, const framebuffer_t *frame, const zbuffer_t *z);
/* FUNDOCAMADATEST: verifica cadastro, passo de animacao, flicker/scroll e emissao sem malloc. */
int  Fundo_CamadaTeste(char *msg, int max);
/* FUNDOTEST: um fundo de duas cores (a metade esquerda a 3 m, a direita a 20 m) montado na memória como um .FND (o Z em
 * LZ4), enviado pelo GIF; um quadrado vermelho a 8 m por cima; lido de volta da tela. 1 = certo. */
int Fundo_Teste(framebuffer_t *frame, zbuffer_t *z, char *msg, int max);

#endif
