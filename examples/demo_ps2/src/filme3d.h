/*
 * O Filme 3D (item 54d, o modo "em tempo real no jogo"): uma tomada do app de captura (o .PSMOV3D) posta no personagem
 * do jogador pela aba 🎬 Filme 3D do Studio. O Studio grava:
 *   - o corpo, os dedos e a mandíbula como o clipe "f3d_nome" do jogador (as matrizes de todos os ossos por quadro, no
 *     g_PersIa, como os clipes do .glb);
 *   - o rosto (o peso de cada alvo de morph por quadro, 0 a 255) e a câmera (a posição e o alvo por quadro, no espaço da
 *     âncora: os pés do ator na origem, olhando +Z) no src/filme3d_ia.c (Filme3dIa);
 *   - o áudio no disco (VOZ/F3Dnn.VAG, tocado em fluxo pelo voz.c).
 * O tempo do filme é o da grade do console: cada quadro do filme dura "passo" VSyncs (2 = 29,97 por segundo no NTSC, a
 * metade da TV), contados pelos passos da lógica (um por VSync, também no modo de 30 fps), nunca 1/60 s fixo: assim a
 * imagem não escorrega do som (3,6 s por hora a 60 Hz cravados). Entre dois quadros do filme, a pose é interpolada.
 *
 * A cena cinematográfica toca o filme pela marca "filme" (cinematica.h, CIN_FILME: o nome e a âncora x, z e os graus) e o
 * Lua por ps2.filme(nome, x, z, graus), ps2.filme_tocando() e ps2.filme_parar(). Enquanto toca: o jogador fica na âncora,
 * os ossos dele vêm do filme (Filme3d_Aplicar, no lugar do clipe do estado), os alvos de morph do rosto também, e a
 * câmera é a do filme (se ele tem câmera).
 */
#ifndef PS2_FILME3D_H
#define PS2_FILME3D_H

#include "personagem_ia.h"

typedef struct {
    const char *nome;            /* o nome do filme (o da aba Filme 3D) */
    const char *clipe;           /* o clipe do jogador (f3d_nome) */
    int quadros;                 /* os quadros do filme */
    int passo;                   /* VSyncs por quadro do filme (2: 29,97 por segundo no NTSC) */
    int morphs;                  /* os alvos de morph por quadro (os do personagem, na ordem dele) */
    const float *cam;            /* quadros x 6: a posição e o alvo da câmera no espaço da âncora (0 = sem câmera) */
    const unsigned char *pesos;  /* quadros x morphs: o peso de cada alvo de 0 a 255 (0 = sem rosto) */
    const char *voz;             /* o áudio no disco ("VOZ/F3Dnn.VAG"; "" = sem áudio) */
} Filme3dIa;

/* gerados pelo Studio (src/filme3d_ia.c, Filme3dExportar.GerarPs2); vazio = nenhum filme */
extern const Filme3dIa g_Filmes3d[];
extern const int g_Filmes3dCount;

/* Começa o filme pelo nome, com a âncora (x, z em metros; yaw em radianos, 0 = +Z). 0 = o filme não existe ou o
 * jogador não tem o clipe dele (o boneco da engine, ou o build sem o filme). */
int Filme3d_Tocar(const char *nome, float x, float z, float yaw);
/* DT-330: o filme pelo nome na tabela de agora (NULL = não tem), para tocar num ator (ps2.entidade_filme). */
const Filme3dIa *Filme3d_Achar(const char *nome);
/* Para (a voz, os pesos do rosto voltam a 0). */
void Filme3d_Parar(void);
int Filme3d_Tocando(void);
/* Um passo da lógica (um VSync). Devolve 1 enquanto toca; no último quadro o filme para sozinho. */
int Filme3d_Quadro(void);
/* A âncora do filme que toca (x, z, yaw). 0 = nenhum. */
int Filme3d_Ancora(float *x, float *z, float *yaw);
/* A altura do chão na âncora (o mundo põe o jogador lá e diz a altura: a câmera do filme sobe junto). */
void Filme3d_Chao(float y);
/* Os ossos do jogador no lugar do clipe (n = os ossos do personagem; o personagem.c chama depois do clipe do estado) e os
 * pesos do rosto. 1 = pôs. */
int Filme3d_Aplicar(float (*ossos)[12], int n);
/* A câmera do filme agora (no espaço do jogo: a âncora girada e levada), como o Cin_Camera: a posição e a rotação do
 * create_world_view (pitch, yaw, 0). 0 = sem câmera (o filme sem câmera ou nenhum tocando). */
int Filme3d_Camera(float *pos, float *rot);
/* O quadro do filme agora e a fração até o próximo (0 a 1). -1 = nenhum. */
int Filme3d_QuadroAtual(float *frac);
/* Os pesos do rosto agora (0 a 1; n = quantos cabem). Devolve quantos o filme tem. */
int Filme3d_Pesos(float *pesos, int n);

/* Os autotestes usam uma tabela e um personagem montados na memória (nulo = os do jogo). */
void Filme3d_Usar(const Filme3dIa *tabela, int n, const PersIa *p);

/* FILME3DTEST: um filme montado na memória (3 quadros de 2 ossos, passo 2) num personagem de teste: o quadro e a fração
 * pelos VSyncs (o meio entre dois quadros é a média das matrizes), o fim depois de quadros x passo VSyncs (não 60 por
 * segundo), a câmera girada pela âncora (90°: o +Z da âncora vira o +X do mundo) e levada ao chão, os pesos do rosto, o
 * filme que não existe e o clipe que falta; e a marca "filme" da cena cinematográfica tocando e parando com o Start.
 * 1 = certo. */
int Filme3d_Teste(char *msg, int max);
/* FILMEJOGO (o build com um filme do Studio, a rodada "filme 3D (54d)" do gate): o primeiro filme da tabela no jogador de
 * verdade: o clipe achado pelo nome, com os mesmos quadros, a matriz de um osso no quadro do meio igual à que o Studio
 * calculou (g_Filme3dConf) e a câmera do quadro do meio. 1 = certo, -1 = sem filme (SKIP). */
int Filme3d_TesteJogo(char *msg, int max);

/* a conferência do FILMEJOGO (gerada pelo Studio no filme3d_ia.c): o quadro, o osso e a matriz dele (12 floats) e a
 * câmera (6) nesse quadro, do filme 0 */
typedef struct {
    int quadro, osso;
    float mat[12];
    float cam[6];
} Filme3dConf;
extern const Filme3dConf g_Filme3dConf;

#endif
