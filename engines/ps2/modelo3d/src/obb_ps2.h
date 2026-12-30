/*
 * PS2 ENGINE - COLISAO 3D EM 2 FASES: ESFERA (BROAD-PHASE) + OBB ORIENTADA (SAT 15 EIXOS)
 *
 * Implementacao clean-room inspirada na arquitetura classica de 2 fases (esfera envolvente -> caixa orientada).
 * Zero malloc, matematica em float simples (-fsingle-precision-constant).
 * Ideal para portas giratorias, veiculos, caixas rotacionadas e hitboxes de espada/golpes.
 */
#ifndef PS2_OBB_H
#define PS2_OBB_H

typedef struct {
    float centro[3];    /* posicao no espaco do mundo (metros) */
    float meias[3];     /* metade de largura, altura e profundidade */
    float eixos[3][3];  /* base ortonormal (3 colunas/linhas unitarias: X, Y, Z locais) */
    float raio;         /* raio da esfera envolvente (broad-phase); <=0 calcula automaticamente */
} Obb3D;

/* Monta uma OBB a partir do centro, meias dimensoes e angulo yaw em radianos (giro em Y). */
void Obb_DeYaw(Obb3D *o, float cx, float cy, float cz, float hx, float hy, float hz, float yaw);

/* Monta uma OBB com base de eixos arbitraria (3 vetores unitarios). */
void Obb_DeEixos(Obb3D *o, const float centro[3], const float meias[3], const float eixos[3][3]);

/* Fase 1 (broad-phase esfera-esfera) + Fase 2 (narrow-phase SAT 15 eixos).
 * Se colidir, devolve 1 e preenche mtv[3] (vetor minimo de separacao para afastar A de B). */
int  Obb_Colide(const Obb3D *a, const Obb3D *b, float mtv[3]);

/* Teste rapido de ponto dentro da OBB. */
int  Obb_ContemPonto(const Obb3D *o, float px, float py, float pz);

/* Autoteste OBBTEST: separadas, sobrepostas axiais, rotacionadas 45 graus, broad-phase reject, MTV. */
int  Obb_Teste(char *msg, int max);

#endif
