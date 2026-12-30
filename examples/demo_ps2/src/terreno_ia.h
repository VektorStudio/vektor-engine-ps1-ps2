/*
 * O terreno importado (src/terreno_ia.c, gerado pelo Ps2Terreno do Studio a partir de assets/terreno/altura.png e, se
 * tiver, assets/terreno/cor.png). Vazio (g_TerrLado = 0): o jogo usa o chão de xadrez da engine.
 * - g_TerrLado x g_TerrLado vértices, linha a linha de -Z para +Z, cada linha de -X para +X;
 * - g_TerrTamanho: o lado da grade em metros (centrada na origem);
 * - g_TerrAltura: a altura de cada vértice em metros (Y para cima);
 * - g_TerrCor: a cor de cada vértice (R, G, B de 0 a 1), já com a luz do relevo.
 */
#ifndef PS2_TERRENO_IA_H
#define PS2_TERRENO_IA_H

extern const int g_TerrLado;
extern const float g_TerrTamanho;
extern const float g_TerrAltura[];
extern const float g_TerrCor[];

/* A oclusão de ambiente no terreno (DT-200): calculada no PC no build (Ps2Oclusao) para cada versão de cada sala (a sala
 * como começa e as versões com as marcas do PERCURSO), com os objetos daquela versão tapando a luz. Os fatores da grade
 * (g_TerrLado x g_TerrLado vértices, R, G, B; 128 = nada muda) vêm nas mesmas corridas da tabela dos objetos
 * (modelos_ia.h). O mundo.c acha a versão pela sala e pelos objetos postos que acharam a oclusão deles na tabela dos
 * objetos (quantos e a soma de (índice + 1) x 2654435761 em 32 bits) e refaz as cores do terreno só quando a versão
 * achada muda (na troca de sala; nunca por quadro). Símbolos fracos: o projeto gerado por um Studio antigo fica sem ela. */
typedef struct {
    const char *sala;
    int objetos;                 /* os objetos postos que acharam a oclusão deles (g_OclusoesIa) */
    unsigned int assinatura;     /* a soma de (índice + 1) x 2654435761 deles, em 32 bits */
    int verts;                   /* g_TerrLado x g_TerrLado */
    int bytes;                   /* o tamanho das corridas */
    const unsigned char *corridas;
    int amostra;                 /* o vértice da grade mais escuro (o autoteste OCLUSAOTERRENO) */
    unsigned char esperado[3];   /* a cor inteira dele (128 = 1,0) que o PC calculou */
} Ps2OclusaoTerrIa;

extern const Ps2OclusaoTerrIa g_OclusoesTerrIa[] __attribute__((weak));
extern const int g_OclusoesTerrIaCount __attribute__((weak));

#endif
