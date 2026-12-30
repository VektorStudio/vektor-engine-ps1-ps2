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
void Ceu_Desligar(void);
int Ceu_Ligado(void);
/* No pacote do quadro, logo depois da limpeza: as 6 faces pela matriz local -> tela do cubo (o cubo centrado na câmera),
 * sem gravar o Z, e os testes de sempre de volta. orcamento: o do pacote do quadro (NULL = sem conta). */
qword_t *Ceu_Emitir(qword_t *q, MATRIX local_screen, const zbuffer_t *z, int *orcamento);
/* CEUTEST: um céu de 7 cores montado na memória, desenhado com a câmera na frente, virada para os lados, para cima e para
 * baixo; o meio da tela lido de volta tem a cor da face certa, e a frente não sai espelhada. 1 = certo; -1 = sem como
 * conferir (o emulador não devolve o desenho). */
int Ceu_Teste(framebuffer_t *frame, zbuffer_t *z, MATRIX view_screen, char *msg, int max);

/*
 * N3 (29/11/2026): o céu próprio do PS2, sem imagem (o "céu vivo"): a cúpula de 120 triângulos em volta da câmera com o
 * degradê do zênite até a cor do horizonte por vértice; até 3 camadas de nuvens (a textura do ruído que emenda da névoa,
 * a mesma da VRAM, num plano acima da câmera que some no horizonte pelo alfa do vértice), cada uma mais alta, mais lenta
 * e mais fraca, levadas pelo vento da sala (o do ps2.clima somado ao do céu) e pelo passo do jogador; com a chuva (e a
 * neve) o céu fecha devagar: escurece, as nuvens engrossam e escurecem; o relâmpago acende as nuvens por dentro; na
 * noite, a lua e as estrelas atrás das nuvens. No Lua: ps2.ceu{ zenite = {r, g, b}, horizonte = {r, g, b}, nuvens = 2,
 * cobertura = 0.6, vento = {x, z}, noite = false } (as cores de 0 a 255); ps2.ceu() desliga os dois céus.
 */
#define CEU_VIVO_CAMADAS 3

typedef struct {
    float zenite[3], horizonte[3]; /* 0 a 1 */
    int nuvens;                    /* 0 a CEU_VIVO_CAMADAS */
    float cobertura;               /* 0 a 1: o peso das nuvens */
    float vento[2];                /* m/s em x e z, somado ao do clima */
    int noite;                     /* 1 = a lua e as estrelas */
} CeuVivo;

/* Liga o céu vivo (desliga o .CEU) com a cópia de c. 1 = ligado; 0 = sem a textura da névoa (as nuvens) na VRAM. */
int CeuVivo_Ligar(const CeuVivo *c);
int CeuVivo_Ligado(void);
/* O quadro do céu vivo: o tempo (as nuvens andam), o fechar pela chuva e o clarão; cam_x e cam_z (o mundo) levam as
 * nuvens com o passo do jogador. O mesmo lugar e a mesma matriz do Ceu_Emitir. */
qword_t *CeuVivo_Emitir(qword_t *q, MATRIX local_screen, const zbuffer_t *z, int *orcamento, float cam_x, float cam_z);
/* CEUVIVOTEST: a tela lida olhando para cima (o zênite) e para o horizonte (o degradê), dois quadros com 2 s de vento
 * entre eles (as nuvens andaram) e com a chuva forte (o céu mais escuro). 1 = certo; -1 = sem como conferir. */
int CeuVivo_Teste(framebuffer_t *frame, zbuffer_t *z, MATRIX view_screen, char *msg, int max);

/* Ciclo Dia/Noite 24h continuo estilo OoT no CeuVivo */
typedef struct {
    int   ativo;
    float hora;            /* 0.0 .. 24.0 */
    float duracao_dia_s;   /* segundos reais para 24h completas */
} CeuCiclo;

void CeuVivo_Ciclo(float hora_ini, float duracao_dia_s);
int CeuVivo_CicloAtivo(void);
float CeuVivo_Hora(void);
void CeuVivo_DefinirHora(float hora);
void CeuVivo_PassoCiclo(float dt, float sol_dir[3], float luz_cor[3], float amb_cor[3]);
int CeuVivo_TesteCiclo(char *msg, int max);

#endif
