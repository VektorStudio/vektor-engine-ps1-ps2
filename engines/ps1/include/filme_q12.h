/**
 * ==============================================================================
 * PS1 ENGINE - O QUATÉRNIO EM Q12 DO FILME 3D (DT-229, o item 54a no console)
 * ==============================================================================
 * As mesmas contas do Ps1QuatQ12 do Studio (src/Ps1Engine.Core/MathFix/Ps1QuaternionQ12.cs), em inteiros (o PS1 não
 * tem FPU): o quatérnio com 4096 = 1,0; o Nlerp pelo caminho curto (com o produto escalar negativo, b vira -b) e a
 * normalização pela raiz inteira; a matriz da GTE do quatérnio. Entre dois quadros vizinhos do filme (29,97 por
 * segundo) o ângulo é pequeno e o Nlerp fica perto do SLERP sem arco-cosseno nem seno.
 * O autoteste FILMEQ12 compara com a tabela que o Studio calculou (Filme3dTests.ATabelaDoQ12DoConsoleEADoStudio confere
 * que é a mesma) e roda a versão errada (sem o caminho curto) para ver que ela daria outro resultado.
 * ==============================================================================
 */
#ifndef FILME_Q12_H
#define FILME_Q12_H

#include <stdint.h>
#include <psxgte.h>

typedef struct {
    int32_t w, x, y, z;
} FilmeQ12;

/* a raiz inteira em Q12 (o IntegerSqrt do Studio) */
int32_t FilmeQ12_Raiz(int32_t v);
FilmeQ12 FilmeQ12_Normalizar(FilmeQ12 q);
/* t de 0 (a) a 4096 (b) */
FilmeQ12 FilmeQ12_Nlerp(FilmeQ12 a, FilmeQ12 b, int32_t t4096);
/* P03: o Slerp em inteiros (o acos pela busca no icos, uma divisão por sin ω); acima do produto 0,95 usa o Nlerp */
FilmeQ12 FilmeQ12_Slerp(FilmeQ12 a, FilmeQ12 b, int32_t t4096);
/* a matriz 3x3 da GTE (Q12) do quatérnio; a posição fica 0 */
void FilmeQ12_Matriz(FilmeQ12 q, MATRIX *m);
/* FILMEQ12: 1 = certo; msg com o resumo */
int FilmeQ12_Teste(char *msg, int max);

#endif
