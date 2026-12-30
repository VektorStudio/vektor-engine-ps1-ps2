/*
 * Os efeitos de tela (o porte do screen_fx.c do PS1, 07/11/2026), desenhados por cima do 3D e da neblina, antes do texto
 * e do HUD, em retângulos (SPRITE) do GS sem textura, sem testar nem gravar o Z:
 *   - o grão: TELAFX_GRAOS pontos de 2x2 pixels, claros e escuros, sorteados a cada quadro (o filme sujo), na força dada;
 *   - o escurecer no corte: a tela preta que clareia em n quadros (a troca de câmera ou de cena não "pula");
 *   - o clarão colorido: a tela inteira numa cor que some em n quadros (o vermelho do dano, o branco do susto);
 *   - a vinheta: as 4 bordas escurecidas em faixas (o centro claro);
 *   - o brilho (a opção do jogo): de -1 (mais escuro: preto por cima) a +1 (mais claro: somado), 0 = como é;
 *   - o eco (G2, 11/11/2026): a tela do quadro anterior (a outra das duas telas, que o GS já terminou de desenhar) lida
 *     como textura e misturada por cima do quadro atual numa força fixa (Cs * força + Cd * (1 - força)). Como o quadro
 *     anterior já trazia o eco dele, o rastro some aos poucos (alucinação, cansaço). Sem cópia nem VRAM a mais;
 *   - a gradação de cor (I3, 11/11/2026): uma reta por canal, cor = canal x ganho / 128 + soma. Uma passada por canal
 *     com a máscara de escrita do GS (o FBMSK do FRAME deixa só aquele canal mudar) e a mistura Cd x FIX / 128, e uma
 *     passada que soma a cor (Cs + Cd, só nos 3 canais). A curva livre pela paleta (a tela lida como índice) pede o
 *     arranjo dos blocos do PSMT8 sobre o PSMCT32, que não está na documentação daqui (DT-458).
 * Custa no máximo TELAFX_QWORDS qwords do pacote do quadro (já somados na parte fixa, MUNDO_QWORDS_FIXO). No ps2gl não
 * aparece.
 */
#ifndef PS2_TELAFX_H
#define PS2_TELAFX_H

#include <tamtypes.h>
#include <draw.h>

#define TELAFX_GRAOS 96
#define TELAFX_VINHETA 24 /* DT-485: os gomos do anel da vinheta */
#define TELAFX_QWORDS (16 + TELAFX_GRAOS * 3 + (TELAFX_VINHETA + 1) * 4 + 3 + 3 * 4 + 10 + 22)

/* O grão (0 = desliga, 1 = forte). */
void TelaFx_Grao(float forca);
/* Escurece a tela e clareia em n quadros (n <= 0 desliga). */
void TelaFx_Corte(int quadros);
/* A tela inteira na cor (0 a 255) com o alfa (0 a 128) que some em n quadros. */
void TelaFx_Clarao(int r, int g, int b, int alfa, int quadros);
/* A vinheta (0 = desliga, 1 = forte). */
void TelaFx_Vinheta(float forca);
/* DT-485: onde o escuro começa, em frações da meia tela (0,2 a 1; o padrão 0,55). */
void TelaFx_VinhetaRaio(float raio);
/* O brilho da opção do jogo (-1 a 1). */
void TelaFx_Brilho(float brilho);
float TelaFx_BrilhoAtual(void);
/* O eco (G2): a força da mistura da tela anterior, de 0 (desliga) a 0,5 (metade); o roteiro pede 0,2 a 0,35. */
void TelaFx_Eco(float forca);
float TelaFx_EcoAtual(void);
/* A gradação de cor (I3): o nome de um preset ("hospital", "frio", "sepia"; "" ou "nenhuma" desliga). 1 = achou. */
int TelaFx_Gradacao(const char *nome);
/* A gradação à mão: o ganho de cada canal em 128 avos (0 a 255; 128 = como é) e a soma (0 a 64). */
void TelaFx_GradacaoValores(int gr, int gg, int gb, int sr, int sg, int sb);

/* ---------------- HDR Falso + Tone Mapping (Reinhard/ACES) + LUT 1D / CLUT CSM1 ----------------
 * Calcula LUT 256 entradas por canal (exposição + tone mapping + curva S de contraste + tint) e exporta CLUT CSM1
 * pronta para o GS, além de projetar automaticamente o ganho/soma linear no passe nativo de TelaFx_Desenhar. */
enum {
    TELAFX_TM_NENHUM   = 0,
    TELAFX_TM_REINHARD = 1,
    TELAFX_TM_ACES     = 2
};

void TelaFx_HdrConfig(int modo_tm, float exposicao, float contraste);
void TelaFx_HdrAdaptar(float lum_cena, float velocidade);
int  TelaFx_HdrPreset(const char *nome);
void TelaFx_HdrEstado(int *modo_tm, float *exposicao, float *contraste);
const u32 *TelaFx_LutClut(void);
void TelaFx_LutAmostra(int entrada, int *r, int *g, int *b);
int  TelaFx_TesteHdrLut(char *msg, int max);
/* GRADACAOTELA (I3): a tela cinza (100, 100, 100) com ganhos 64/128/192 e somas 0/20/0 lida de volta: (50, 120, 150),
 * com folga na tela de 16 bits; o preset "hospital" deixa o verde acima do vermelho e do azul. 1 = certo. */
int TelaFx_TesteGradacao(const framebuffer_t *tela, const zbuffer_t *z, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int),
                         char *msg, int max);
/* VINHETATELA (DT-485): a faixa branca com a vinheta 1,0 lida do centro à borda: o centro limpo, a borda escura sem
 * ser preta e a descida gradual (sem subir nem degrau de mais de 60). 1 = certo. */
int TelaFx_TesteVinheta(const framebuffer_t *tela, const zbuffer_t *z, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int),
                        char *msg, int max);
/* As duas telas do quadro duplo (os endereços da VRAM em palavras, como o framebuffer_t.address): o eco lê a outra. */
void TelaFx_EcoTelas(int tela0, int tela1);
/* Um quadro: os contadores andam (o corte e o clarão somem). */
void TelaFx_Quadro(void);
/* O desenho (no pacote do quadro, depois da neblina e antes do texto). */
qword_t *TelaFx_Desenhar(qword_t *q, const framebuffer_t *tela, const zbuffer_t *z);
/* TELAFXTEST: o corte e o clarão somem no quadro certo, o grão sai igual com a mesma semente (e muda a cada quadro), o
 * brilho preso em -1..1 e o desenho cabe em TELAFX_QWORDS com tudo ligado. 1 = certo. */
int TelaFx_Teste(char *msg, int max);
/* ECOTELA (G2): pinta a tela anterior de vermelho e a atual de azul, desenha o eco de força 0,25 e lê a atual de volta:
 * o vermelho tem de sair em 25% (64 de 255, com folga da tela de 16 bits) e o azul em 75%; com o eco desligado, nada
 * muda. A tela atual fica suja (o teste roda antes do jogo). 1 = certo. */
int TelaFx_TesteEco(const framebuffer_t *tela, const zbuffer_t *z, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int),
                    char *msg, int max);

#endif
