/*
 * Transformar e recortar triângulos para o GS. A matriz local -> tela (libmath3d) leva o mundo para coordenadas
 * homogêneas em que o espaço inteiro de desenho do GS (0 a 4095 em X e Y) é |x|, |y| <= w e a profundidade é |z| <= w.
 * O calculate_vertices do libmath3d zera os vértices fora desse volume (um triângulo meio fora vira um risco até o
 * centro); aqui cada triângulo é recortado contra os 6 planos (Sutherland-Hodgman, em coordenadas homogêneas, com a cor e
 * o S/T interpolados antes da divisão por w: perspectiva certa) e o polígono que sobra vira um leque de triângulos.
 * Os planos ficam em 0,99 w para o X e o Y não chegarem a 4096 (65536 em 12.4), que o GS não representa.
 */
#ifndef PS2_RECORTE_H
#define PS2_RECORTE_H

#include <math3d.h>
#include <draw.h>

#define RECORTE_LIMITE 0.99f

/* onde os triângulos recortados são escritos (prontos para o GS): stq pode ser NULL (sem textura) */
typedef struct {
    xyz_t *xyz;
    color_t *rgba;
    texel_t *stq;
    int n, max;    /* vértices escritos e o máximo */
    int faltou;    /* triângulos que não couberam */
    /* os qwords que sobram no pacote do quadro, divididos pelas saídas do mesmo quadro (NULL = sem conta): cada vértice
     * sem textura gasta 1, com textura 2 (1,5 no pacote e a folga dos cabeçalhos, a mesma conta do MUNDO_QWORDS). Sem
     * sobra o triângulo não entra (conta em faltou) em vez de passar do fim do pacote. */
    int *orcamento;
} Saida;

/* Transforma n vértices (3 por triângulo) por m, recorta e acrescenta à saída. cor: r, g, b em 0..1 (1 = 128 no GS);
 * st: s, t (pode ser NULL). Devolve os vértices escritos agora. */
int Recorte_Triangulos(const VECTOR *pos, const VECTOR *cor, const VECTOR *st, int n, MATRIX m, Saida *s);
/* O descarte das faces de um lado (DT-225, o casco do contorno): com s != 0, os próximos Recorte_Triangulos jogam fora o
 * triângulo com D * s > 0, D = det[(x, y, w) dos 3 vértices depois da matriz] (o lado da face visto da câmera, antes do
 * recorte e da divisão por w). 0 = desliga (o normal). */
void Recorte_Descarte(float s);
/* ROLAUV: soma (ds, dt) ao S, T dos próximos Recorte_Triangulos (a textura que corre; 0, 0 = desliga). */
void Recorte_RolarUV(float ds, float dt);
/* N3: com 1, o alfa de cada vértice vem do cor[3] (0 a 1, interpolado no recorte); 0 volta ao 0x80 de sempre. */
void Recorte_Alfa(int ligar);


#endif
