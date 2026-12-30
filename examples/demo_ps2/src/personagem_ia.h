/*
 * O personagem do jogador importado (src/personagem_ia.c, gerado pelo Ps2Personagem do Studio a partir de um GLB com
 * skin em assets/personagem ou de um personagem pronto do Studio). Vazio (g_PersIaVerts = 0): o jogo usa o boneco da
 * engine (personagem.c).
 * - os vértices em triângulos soltos, no espaço de ligação (bind), com a cor, o S,T e até 2 ossos (os pesos em 255
 *   avos, somando 255; as diretrizes de hardware do projeto pedem 1 ou 2 ossos por vértice);
 * - os clipes: as matrizes de todos os ossos em cada quadro (30 por segundo), 3 linhas de 4 floats cada (saída = M x
 *   [x y z 1]), que levam o vértice direto para o espaço do jogo (em volta dos pés, 1,70 m, Y para cima, olhando +Z);
 * - a textura de 8 bits (a paleta na ordem CSM1), se tiver.
 */
#ifndef PS2_PERSONAGEM_IA_H
#define PS2_PERSONAGEM_IA_H

typedef struct {
    const char *nome;
    int quadros, laco;
    int inicio; /* a 1ª matriz do clipe em g_PersIaMat (em matrizes de 12 floats) */
} PersIaClipe;

extern const int g_PersIaVerts, g_PersIaOssos, g_PersIaClipesCount;
extern const float g_PersIaPos[], g_PersIaCor[], g_PersIaSt[], g_PersIaMat[];
extern const unsigned char g_PersIaOsso[], g_PersIaPeso[];
extern const PersIaClipe g_PersIaClipes[];
extern const int g_PersIaParado, g_PersIaAndar, g_PersIaPular; /* o clipe de cada estado (-1 = não tem) */
/* a caixa (min x, y, z; max x, y, z) que cabe o personagem em todos os quadros de todos os clipes, sem o giro */
extern const float g_PersIaCaixa[6];
extern const int g_PersIaTexLado;
extern const unsigned char g_PersIaTex[];
extern const unsigned int g_PersIaClut[];
/* o autoteste PERSIA: o clipe, o quadro e o vértice, e a posição que o Studio calculou para ele */
extern const int g_PersIaTeste[3];
extern const float g_PersIaTesteEsperado[3];
/* o esqueleto (o IK dos pés e o "olhar para", item 14 da fila): o pai de cada osso (-1 = raiz), a junta de cada osso no
 * espaço de ligação (a matriz do quadro leva para o jogo), as 2 pernas (coxa, canela e o osso que leva o tornozelo; -1 =
 * o personagem não tem 2 pernas reconhecidas), o tornozelo de cada perna no espaço desse osso e a cabeça (-1 = não tem) */
extern const int g_PersIaPai[], g_PersIaPernas[6], g_PersIaCabeca;
extern const float g_PersIaJunta[], g_PersIaPePonto[6];
/* os alvos de morph (DT-102; os "morph targets" do GLB): quantos (até PERS_MAX_MORPHS), o nome de cada um e os deltas no
 * espaço de ligação (alvo após alvo, 3 floats por vértice) */
extern const int g_PersIaMorphsN;
extern const char g_PersIaMorphNomes[][32];
/* Os clipes da mistura escolhidos no projeto (DT-193, a aba 🧱 Modelos 3D: o "mistura" do ps2projeto.json): o nome do
 * correr, do lado esquerdo e do lado direito; "" = pelo nome do clipe (correr/run, lado esquerdo/left, lado direito/right),
 * "-" = nenhum (o andar fica com tudo). Vai no personagem_ia.c também no build do disco (os nomes valem para o personagem
 * do pacote). Fraco: o personagem_ia.c de um Studio antigo não tem. */
extern const char g_PersIaMistura[3][32] __attribute__((weak));
extern const float g_PersIaMorphDelta[];
/* a paleta por faixas (item 53f, o editor de personagem): a textura em índices com as cores da pele, dos olhos, do cabelo e
 * das roupas em trechos fixos da paleta; aqui as CLUTs da base e das variações (paleta após paleta, 256 cada, na ordem
 * CSM1). 0 = só a CLUT de sempre (g_PersIaClut). Trocar de paleta é trocar só a CLUT: a textura não muda */
#define PERS_MAX_PALETAS 8
extern const int g_PersIaPaletasN;
extern const unsigned int g_PersIaPaletas[];

/* O personagem em uso (o jogo lê sempre por aqui): o do ELF (g_PersIaElf, no fim do personagem_ia.c) ou o do pacote do
 * disco (a entrada "personagem/jogador", tipo 3: o build do disco leva o personagem_ia.c vazio e o ELF fica menor). */
typedef struct {
    int verts, ossos, clipes_n;
    const float *pos, *cor, *st, *mat;
    const unsigned char *osso, *peso;
    const PersIaClipe *clipes;
    int parado, andar, pular;
    float caixa[6];
    int tex_lado;
    const unsigned char *tex;
    const unsigned int *clut;
    int teste[3];
    float teste_esp[3];
    const int *pai;
    const float *junta;
    int pernas[6];
    float pe_ponto[6];
    int cabeca;
    int morphs_n;
    const char (*morph_nomes)[32];
    const float *morph_delta;
    int paletas_n;                /* 0 ou de 2 a PERS_MAX_PALETAS (item 53f) */
    const unsigned int *paletas;  /* paletas_n x 256, ordem CSM1 */
    int mandibula1;               /* DT-180: o osso da mandíbula + 1 (0 = não tem); o lip-sync do jogador gira ele na fala */
} PersIa;
extern const PersIa g_PersIaElf;
extern PersIa g_PersIa;
/* Usa o do ELF (o começo do jogo). */
void PersIa_UsarEmbutido(void);
/* Usa o do bloco do pacote (o Ps2Personagem.Bloco do Studio; os dados ficam na memória do pacote). 1 = certo. */
int PersIa_DoPacote(const unsigned char *d, int n);

#endif
