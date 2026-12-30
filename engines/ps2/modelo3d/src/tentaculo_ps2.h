/*
 * PS2 ENGINE - TENTACULOS PROCEDURAIS (MORPHA)
 * Cadeias articuladas 3D com 5 modos (SWAY, LUNGE, CURL, RAISE, WHIP),
 * calculadas em ponto flutuante EE (sem double) para chefes, monstros e plantas.
 */
#ifndef PS2_TENTACULO_H
#define PS2_TENTACULO_H

#define TENT2_MAX     8
#define TENT2_SEG_MAX 20

enum {
    TENT2_SWAY = 0,
    TENT2_LUNGE = 1,
    TENT2_CURL = 2,
    TENT2_RAISE = 3,
    TENT2_WHIP = 4
};

typedef struct {
    int   ativo, modo, segmentos;
    float base[3], alvo[3];
    float comprimento, amplitude, raio_base, raio_ponta, freq;
    float tempo;
    float nos[TENT2_SEG_MAX + 1][3];
} TentaculoPs2;

void Tent2_Limpar(void);
int  Tent2_Adicionar(float x, float y, float z, float comp, int segs, int modo);
int  Tent2_Alvo(int id, float tx, float ty, float tz);
void Tent2_Passo(float dt);
const TentaculoPs2 *Tent2_Obter(int id);
int  Tent2_Avaliar(TentaculoPs2 *t, float dt);
int  Tent2_Teste(char *msg, int max);

#endif
