/*
 * GP3: o detalhe miúdo do chão (o capim e as pedrinhas), gerado no console por setor do terreno, pela semente da sala.
 *   - Cada setor perto da câmera (a caixa a menos de "raio" metros) ganha os seus fios de capim (1 triângulo em pé, a base
 *     escura e a ponta clara) e as suas pedrinhas (3 triângulos baixos), sorteados sempre iguais pela semente e pelo
 *     número do setor e assentados no chão (a altura do terreno em cada ponto); o capim não nasce na encosta mais
 *     inclinada que "inclinacao" graus.
 *   - A geração é espalhada pelos quadros: no máximo 1 setor por quadro (Detalhe_Passo), num cache de DET_SLOTS setores;
 *     o setor que fica longe cede o lugar. O seno e o cosseno do giro de cada fio só existem na geração: por quadro, os
 *     vértices prontos vão para o recorte, sem conta nenhuma (o mesmo modelo de fio repetido em cada ponto: o instancing
 *     montado uma vez).
 *   - O desenho entra na saída sem textura do mundo (a do terreno): o teste de Z do chão vale para eles.
 * No Lua: ps2.detalhe{capim = 48, pedras = 12, raio = 18, inclinacao = 30, semente = 1, cor_capim = {r, g, b},
 * cor_pedra = {r, g, b}} liga; ps2.detalhe() ou ps2.detalhe(false) desliga. A troca de sala refaz o cache.
 */
#ifndef PS2_DETALHE_H
#define PS2_DETALHE_H

#include <tamtypes.h>
#include <math3d.h>
#include "terreno.h"
#include "recorte.h"

#define DET_SLOTS 12      /* setores guardados */
#define DET_CAPIM_MAX 64  /* fios por setor */
#define DET_PEDRAS_MAX 16 /* pedrinhas por setor */
#define DET_VERTS (DET_CAPIM_MAX * 3 + DET_PEDRAS_MAX * 9)

typedef struct {
    int capim, pedras;   /* por setor (até DET_CAPIM_MAX e DET_PEDRAS_MAX) */
    float raio;          /* metros: os setores com a caixa mais perto que isso */
    float inclinacao;    /* graus: a encosta mais inclinada que ainda tem capim */
    u32 semente;         /* a da sala: o mesmo número dá o mesmo chão */
    float cor_capim[3];  /* 0 a 1 */
    float cor_pedra[3];
} DetalheDef;

/* A altura do chão em (x, z) (o Terreno_Altura no jogo; o autoteste usa a sua). */
typedef float (*DetalheAltura)(float x, float z);

/* De onde vem o chão: a altura e os setores (NULL ou 0 = sem chão, nada é gerado). Esvazia o cache. */
void Detalhe_Chao(DetalheAltura altura, const TerrSetor *setores, int n);
/* Liga com a definição (NULL = desliga). Esvazia o cache. Devolve 1 se ligou. */
int Detalhe_Ligar(const DetalheDef *d);
int Detalhe_Ligado(void);
/* Gera no máximo 1 setor (o mais perto que falta). Devolve o setor gerado ou -1 (nada a fazer). */
int Detalhe_Passo(float cam_x, float cam_z);
/* Manda para o recorte os setores guardados perto da câmera. Devolve os vértices escritos. */
int Detalhe_Juntar(MATRIX local_screen, float cam_x, float cam_z, Saida *s);
/* Monta o setor em pos/cor (DET_VERTS no máximo) sem mexer no cache; devolve os vértices. */
int Detalhe_Montar(int setor, VECTOR *pos, VECTOR *cor);
/* DETALHETEST: o mesmo setor sai igual com a mesma semente e diferente com outra; as bases no chão e dentro do setor; o
 * capim fora da encosta íngreme; 1 setor por passo até o cache encher; o setor longe cede o lugar; o desenho escreve
 * vértices. 1 = certo. */
int Detalhe_Teste(MATRIX view_screen, char *msg, int max);

#endif
