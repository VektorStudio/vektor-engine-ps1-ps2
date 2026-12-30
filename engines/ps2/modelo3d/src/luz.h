/*
 * A luz da engine (item 3 da fila do documento mestre): 3 luzes direcionais e uma ambiente, somadas pelo EE numa matriz
 * de harmônicos esféricos de 1ª ordem (4 colunas: C0, C1, C2 e C3). Cada vértice fica com
 *     L = max(0, C0*nx + C1*ny + C2*nz + C3)   (por canal R, G, B)
 *     cor = min(cor * L, 255)                  (128 = 1,0, como no resto da engine)
 * Cada luz direcional de cor c, vinda da direção d (unitária, apontando PARA a luz), entra como c * (0,25 + 0,5 * n.d)
 * (a aproximação de 1ª ordem do max(0, n.d)): C0..C2 += 0,5 * c * d e C3 += 0,25 * c; a ambiente soma no C3.
 * A VU1 faz a conta por vértice (as entradas com Luz do vu1.vsm, a matriz nos endereços fixos 1016..1020, o mapa no vu1.h); o EE faz a
 * mesma conta para o que vai pelo recorte e pelo ps2gl (Luz_Cores). Com luz: os objetos da Produção IA e o personagem;
 * o chão, o cubo e o terreno ficam com as cores que já têm.
 */
#ifndef PS2_LUZ_H
#define PS2_LUZ_H

#include <math3d.h>

#define LUZ_DIRECIONAIS 3
#define LUZ_TETO (255.0f / 128.0f) /* o teto da cor depois da luz (255 no RGBAQ) */

/* A luz de fábrica é neutra (ambiente 1,0 e as direcionais desligadas: as cores ficam como eram antes da luz, e as
 * texturas com as cores exatas). Luz_Padrao liga as 3 luzes prontas: uma principal branca de cima e do lado da câmera,
 * uma de preenchimento azulada e uma de contorno por trás, com uma ambiente que deixa as faces de costas visíveis.
 * No Lua: luz_padrao(), luz_neutra(), luz(i, dx, dy, dz, r, g, b) e luz_ambiente(r, g, b). */
void Luz_Neutra(void);
void Luz_Padrao(void);
/* A luz direcional i (0..2): de onde ela vem (dx, dy, dz: não precisa ser unitária; 0, 0, 0 desliga) e a cor (1 = 128). */
void Luz_Direcional(int i, float dx, float dy, float dz, float r, float g, float b);
void Luz_Ambiente(float r, float g, float b);
/* Sobe a cada mudança (quem guarda cores já iluminadas confere e refaz). */
int Luz_Versao(void);
/* Lê a luz direcional i (0..2); retorna 1 se ativa (cor ou direção não nula). */
int Luz_Ler(int i, float out_dir[3], float out_cor[3]);
/* A matriz da VU1: c[0..3] = as colunas C0..C3 (w = 0) e c[4] = o teto (255, 255, 255, 0). */
void Luz_Matriz(VECTOR c[5]);

/* P12 (14/11/2026): o modo Half-Lambert, opcional (o SH segue o padrão). Cada direcional vale c * h², com
 * h = 0,5 * n.d + 0,5, cada uma avaliada à parte, mais a ambiente: L = amb + c0*h0² + c1*h1² + c2*h2². Mais contrastada
 * que o SH (a sombra fica mais funda do lado de trás). Vale para as entradas CorLuz, TexLuz e SkinLuz da VU1 e para as
 * contas do EE (o recorte, o desenho pelo EE e o ps2gl, pelo Luz_Cores); o cel da CorCel e da TexCel também (DT-479, com o
 * Luz_CoresCel); a SkinCel, o morph e o recorte da própria VU1 (RECORTE=vu1) seguem no SH. No Lua: luz_modo("sh" | "half_lambert"). */
#define LUZ_SH 0
#define LUZ_HALF_LAMBERT 1
void Luz_Modo(int modo);
int Luz_ModoAtual(void);
/* Os 8 qwords do Half-Lambert que vão no cabeçalho de cada lote (vu1.vsm): h[0..2] = as colunas x, y e z das 3 direções
 * já vezes 0,5 (a luz i na componente i), h[3] = (0,5, 0,5, 0,5, 0), h[4..6] = as cores c0..c2 e h[7] = a ambiente. */
#define LUZ_HL_QW 8
void Luz_MatrizHL(VECTOR h[LUZ_HL_QW]);
/* A mesma conta da VU1 no EE: saida = min(cor * L(normal), LUZ_TETO) (o w da cor passa igual), pelo modo atual. */
void Luz_Cores(VECTOR *saida, const VECTOR *cor, const VECTOR *normal, int n);
/* A conta do Half-Lambert no EE, qualquer que seja o modo (o espelho das entradas HL da VU1). */
void Luz_CoresHalfLambert(VECTOR *saida, const VECTOR *cor, const VECTOR *normal, int n);
/* A mesma conta das entradas Cel da VU1 (o cel-shading, item 55 E1; DT-225 para o recorte do EE): depois do max(0, L), a
 * luz arredondada para as faixas, L = int(L * faixas + 0,5) / faixas, por canal. */
void Luz_CoresCel(VECTOR *saida, const VECTOR *cor, const VECTOR *normal, int n, int faixas);

/* As normais de uma lista de triângulos soltos (3 vértices por triângulo; pos com passo floats entre os vértices). suave
 * = 1: os vértices na mesma posição somam as normais das faces que formam menos de 60 graus com a sua (as quinas ficam
 * vivas); 0: a normal da face. A virada das faces (a ordem dos vértices) não importa: se a maioria das faces aponta para
 * dentro (a soma de n.(centro da face - centro do modelo) negativa), todas viram. 1 = ok; 0 = sem memória (as normais
 * ficam as das faces). */
int Luz_Normais(VECTOR *nrm, const float *pos, int passo, int n, int suave);

#endif
