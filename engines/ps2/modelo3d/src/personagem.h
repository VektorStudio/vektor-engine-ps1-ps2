/*
 * O personagem animado do jogador (no lugar da caixa): um boneco de 6 partes (pernas, tronco, braços e cabeça), cada
 * uma uma caixa presa num pivô (o quadril, o ombro, o pescoço). A cada quadro a pose é refeita:
 * - andando: as pernas e os braços balançam em volta do pivô (seno da fase do passo; a fase anda com a distância
 *   percorrida, então o passo acompanha a velocidade);
 * - parado: o tronco e a cabeça sobem e descem de leve (a respiração) e os membros voltam para baixo;
 * - no ar: as pernas dobram e os braços sobem;
 * - o corpo vira, suave, para o lado em que anda.
 * As medidas somam a altura do jogador (JOG_ALTURA); os vértices saem em volta dos pés (0, 0, 0), como a caixa antiga.
 * Com um personagem importado (personagem_ia.c: um GLB com esqueleto ou um personagem pronto do Studio), ele entra no
 * lugar do boneco: o clipe sai do estado (parado, andar com a fase do passo, pular desde a saída do chão), as matrizes
 * dos ossos são interpoladas entre os quadros do clipe e cada vértice é a soma de até 2 ossos pelos pesos (no EE).
 */
#ifndef PS2_PERSONAGEM_H
#define PS2_PERSONAGEM_H

#include <math3d.h>

#define PERS_PARTES 6
#define PERS_VERTS (PERS_PARTES * 36) /* o boneco: 12 triângulos por caixa */
#ifndef PERS_MAX_VERTS
#define PERS_MAX_VERTS 13500 /* o personagem importado (personagem_ia.c): até 4500 triângulos (o teto do arquivo de diretrizes) */
#endif                       /* LP2: a entrega recebe o maior do projeto (PERS_MAX do make), e a memória fixa diminui */
#define PERS_MAX_OSSOS 128
#define PERS_PELVE_MAX 0.5f /* F31: o chão até 0,5 m abaixo do tornozelo desce a pelve; mais longe é o ar */
#define PERS_MAX_MORPHS 8             /* os alvos de morph do personagem (DT-102); 2 ativos de cada vez (os de maior peso) */
#define PERS_OSSOS_VU 30              /* com até 30 ossos, o skin vai pela VU1 (a paleta de 30 ossos da memória dela; depois dela, a luz) */
/* a mistura de animações (item 52d, o "blend space 2D"): os pesos de parado, andar, correr, lado esquerdo e lado direito */
enum { PERS_PARADO, PERS_ANDAR, PERS_CORRER, PERS_LADO_ESQ, PERS_LADO_DIR, PERS_MISTURA };
#define PERS_INCLINA_MAX 0.13962634f  /* a inclinação máxima nas curvas: 8 graus */

typedef struct {
    float fase;    /* do passo, em radianos */
    float tempo;   /* segundos (a respiração) */
    float yaw;     /* para onde o corpo olha (0 = +Z) */
    float balanco; /* 0 parado .. 1 andando (suaviza o começo e o fim do passo) */
    int no_ar;
    float tempo_ar; /* segundos desde que saiu do chão (o clipe do pulo) */
    int clipe;      /* o clipe do personagem importado na última pose (-1 = o boneco) */
    /* o IK dos pés e o "olhar para" (item 14 da fila): onde os pés do jogador estão no mundo (o mundo põe a cada quadro),
     * o alvo do olhar e o giro atual da cabeça; o quanto cada pé subiu no último quadro (metros) */
    float base[3];
    int olhando;
    float alvo[3];
    float olhar_yaw, olhar_pitch;
    float pe_subiu[2];
    float pelve; /* F31: o quanto a pelve desceu no último quadro (metros, <= 0): metade do pé mais baixo */
    /* a mistura de animações e a inclinação (item 52d): a velocidade suavizada no espaço do corpo (m/s; f para a frente,
     * s para a direita do corpo, o -X do personagem), os pesos do quadro (PERS_PARADO..) e a inclinação nas curvas
     * (radianos, + = para a esquerda, o +X: para dentro da curva quando o corpo vira para a esquerda) */
    float vel_f, vel_s;
    float peso[PERS_MISTURA];
    float inclina;
    /* a mira que trava o corpo (DT-193, ps2.mirar): 0 = o corpo vira para onde anda; 1 = fica virado para onde a câmera
     * olha (o mundo põe o mira_yaw a cada quadro); 2 = fica virado para o mira_yaw fixo. Com ela, andar de lado mistura
     * os clipes "lado esquerdo"/"lado direito" e andar para trás fica de costas */
    int mira;
    float mira_yaw;
} Personagem;

/* O chão embaixo de (x, z) no mundo, até a altura ymax (o terreno e o topo das caixas): o mundo põe; NULL = sem IK. */
extern float (*g_PersChao)(float x, float z, float ymax);

void Personagem_Iniciar(Personagem *p);
/* Um quadro (1/60 s): dx, dz = o quanto os pés andaram no mundo; no_ar = 1 se está pulando ou caindo. */
void Personagem_Passo(Personagem *p, float dx, float dz, int no_ar);
/* As posições dos vértices (3 por triângulo; Personagem_Verts() deles), em volta dos pés, já viradas pelo yaw: o
 * personagem importado (o clipe pelo estado: parado, andar, pular) ou o boneco. mn/mx (ou NULL) recebem a caixa da pose. */
void Personagem_Pose(Personagem *p, VECTOR *pos, float *mn, float *mx);
/* O personagem importado em duas partes (o Personagem_Pose faz as duas): o clipe do estado e as matrizes dos ossos neste
 * quadro (barato: os ossos, não os vértices), e o skin dos vértices no EE (para o recorte, o EE e o ps2gl). */
void Personagem_Animar(Personagem *p);
void Personagem_SkinEE(const Personagem *p, VECTOR *pos, float *mn, float *mx);
/* As normais do personagem importado no quadro (a luz, luz.h): as normais de ligação (bind, uma por vértice) pela
 * rotação dos mesmos 2 ossos com os mesmos pesos e pelo giro do corpo, sem normalizar de novo (a mesma conta da
 * entrada com skin e luz da VU1). Depois do Personagem_Animar. */
void Personagem_NormaisEE(const Personagem *p, const VECTOR *bind, VECTOR *nrm);
/* O skin pela VU1: 1 se o personagem importado tem até PERS_OSSOS_VU ossos. A paleta do quadro (as matrizes do
 * Personagem_Animar já com o giro do corpo, em colunas: osso * v = C0*x + C1*y + C2*z + C3) e os ossos dela; os dados
 * de skin de cada vértice (x = 896 + 4*osso0, y = 896 + 4*osso1, z e w = os pesos em float); e a caixa que cabe o
 * personagem em qualquer quadro de qualquer clipe, já virada (em volta dos pés). */
int Personagem_SkinVu(void);
/* A junta do osso b no mundo (pe = os pés do jogador). 0 = não tem o osso. */
int Personagem_OssoMundo(const Personagem *p, int b, const float pe[3], float out[3]);
int Personagem_Paleta(const Personagem *p, VECTOR (*colunas)[4]);
void Personagem_DadosSkin(u32 (*skin)[4], int base_paleta);
/* F60 (08/12): o membro que se solta do personagem importado (skin). Os triângulos cujo osso principal (o do 1º vértice)
 * desce do osso dado somem: o Personagem_Pose junta os 3 vértices de cada um (área zero) e o skin da VU1 usa o
 * Personagem_MembroSolto para fazer o mesmo nos dados de ligação. osso < 0 (ou a raiz) volta o corpo inteiro. Devolve os
 * triângulos escondidos; a lista sai pelo MembroSolto. A caixa (mn, mx) e a cor média deles para o pedaço. */
int Personagem_SoltarMembro(int osso);
int Personagem_MembroSolto(const unsigned short **tris);
int Personagem_MembroCaixa(float mn[3], float mx[3], float cor[3]);
/* MEMBROPS2TEST: 1 = OK, -1 = sem personagem importado */
int Personagem_TesteMembro(char *msg, int max);

/* Fisica secundaria em tempo real (mola amortecida para cabelo e busto, opcao B selecionavel em Lua).
 * Até 8 ossos; tipo 0 = cabelo (balanço/arrasto lateral e longitudinal + brisa leve), tipo 1 = busto (inércia vertical/lateral). */
#define PERS_FIS_MAX 8
void Personagem_FisicaSecundariaLimpar(void);
void Personagem_FisicaSecundariaLigar(int ligar);
int Personagem_FisicaSecundariaAtiva(void);
void Personagem_FisicaSecundariaOsso(int osso, float rigidez, float amortece, float ganho, int tipo);
void Personagem_Caixa(const Personagem *p, float *mn, float *mx);
/* O IK do personagem importado: 1 se ele tem 2 pernas reconhecidas (o Studio acha pelos nomes dos ossos); cabeca = 1 se
 * tem a cabeça (o "olhar para"). */
int Personagem_TemIK(int *cabeca);
/* IKJOGO: com o personagem de verdade, um chão 15 cm acima dos pés (os 2 tornozelos sobem até ele, com a coxa e a canela
 * do mesmo comprimento) e um alvo à direita por 30 quadros (a cabeça vira mais de 30 graus). 1 = OK; 2 = sem pernas. */
int Personagem_TesteIK(char *msg, int max);
/* A pose do boneco da engine (PERS_VERTS vértices), mesmo com um personagem importado. */
void Personagem_PoseBoneco(const Personagem *p, VECTOR *pos);
/* As cores dos vértices e (com textura, ou NULL) o S,T; o boneco: calça, camisa, pele, com um degradê por face. */
void Personagem_Cores(VECTOR *cor, VECTOR *st);
/* Os vértices do personagem do jogo: o importado (personagem_ia.c) ou os PERS_VERTS do boneco. */
int Personagem_Verts(void);
int Personagem_Importado(void);
/* A textura do personagem importado (8 bits, lado x lado) e a paleta; NULL = sem textura. */
const unsigned char *Personagem_Textura(int *lado, const unsigned int **clut);
/* PERSIA: o vértice de teste no quadro de teste, pelas matrizes e pesos do personagem_ia.c, igual ao que o Studio
 * calculou (até 3 mm somando os eixos). 1 = OK (msg diz). */
int Personagem_TesteIa(char *msg, int max);
/* O morph (DT-102): os alvos do personagem importado (os "morph targets" do GLB), o peso de cada um (0 = desligado) e os 2
 * ativos (os de maior peso diferente de 0: a VU1 soma 2 deltas por vértice; o skin do EE usa os mesmos 2). */
int Personagem_Morphs(void);
const char *Personagem_MorphNome(int i);
int Personagem_MorphIndice(const char *nome); /* -1 = não tem */
int Personagem_Morph(int i, float peso);      /* 0 = não tem esse alvo */
float Personagem_MorphPeso(int i);
/* N22: a camada do rosto (o piscar e a expressão, rosto.c): o peso que vale é o de maior |peso| entre o do jogo e este */
void Personagem_MorphCamada(int i, float peso);
int Personagem_MorphAtivos(int idx[2], float peso[2]); /* quantos (0, 1 ou 2) */
int Personagem_MorphVersao(void);                      /* muda quando muda quais alvos estão ativos */
/* Todos os pesos de uma vez (o lip-sync, item 52b: o rosto a cada quadro): pesos[i] para o alvo i, os que faltam em 0.
 * Devolve quantos alvos o personagem tem que foram postos. Os 2 de maior peso vão para a VU1. */
int Personagem_MorphPesos(const float *pesos, int n);
/* Os deltas dos 2 ativos intercalados (delta0, delta1 de cada vértice; zeros sem o 2º): 2 VECTOR por vértice. */
void Personagem_MorphDeltas(VECTOR *saida);
/* MORPHJOGO: os alvos do personagem do jogo, o "esticar" com peso 1 pelo skin do EE e quanto o vértice que mais anda
 * subiu (o gate confere com a conta do Studio). 1 = certo; -1 = o personagem não tem morph. */
int Personagem_TesteMorph(char *msg, int max);
/* BOCAJOGO (DT-180): o jogador fala (ps2.falante("jogador") com uma fala de boca aberta) e o Personagem_Animar gira a
 * mandíbula dele: a junta fica no lugar, o queixo (8 cm na frente e 5 cm abaixo da junta) desce, a cabeça não muda; com
 * outro falando, a mandíbula fica como estava. 1 = certo; -1 = o personagem não tem a mandíbula. */
int Personagem_TesteBoca(char *msg, int max);
/* DEDOSJOGO (DT-236): o clipe "fechar_mao" do editor contra o "parado": só os 6 ossos dos dedos giram, presos à mão.
 * 1 = certo, 0 = errado, -1 = o jogador não tem os dedos animados. */
int Personagem_TesteDedos(char *msg, int max);
/* DT-313 (23/10): um clipe do jogador pelo nome (o "apontar", o "fechar_mao"...) por cima do estado (parado, andar,
 * pulo) até acabar, ou em laço; depois volta ao estado. 1 = achou o clipe (o nome inteiro, sem diferença de maiúsculas). */
void Personagem_PararClipe(void);
/* O clipe tocando por cima (-1 = nenhum). */
int Personagem_ClipeTocando(void);
/* P28 (14/11/2026): a máscara por osso do clipe por cima. TODO = o corpo inteiro (o de sempre); TRONCO = o clipe só no
 * tronco, nos braços e na cabeça, e as pernas seguem a mistura do estado (andar mirando, acenar correndo); PERNAS = o
 * contrário. As pernas são as 2 que o Studio reconheceu (g_PersIa.pernas: a coxa e o que pende dela) e os ossos acima
 * delas até a raiz (o quadril); o tronco é o resto. Sem as 2 pernas, só o TODO. */
enum { PERS_MASCARA_TODO, PERS_MASCARA_TRONCO, PERS_MASCARA_PERNAS };
int Personagem_TocarClipeMascara(const char *nome, int laco, int mascara);
/* MASCARATEST: com a máscara PERNAS, as pernas iguais ao clipe por cima e o tronco igual ao estado, matriz por matriz. */
int Personagem_TesteMascara(char *msg, int max);
/* P28: o root motion. Um clipe sem laço cuja raiz (a junta do quadril) anda mais de PERS_RAIZ_MIN no chão, do 1º ao
 * último quadro, move o jogador quando toca por cima do estado com a máscara TODO (rolar, um passo, um salto da captura):
 * a cada quadro o Personagem_Animar pede o que falta andar (no mundo); o mundo move o jogador por esse caminho (com a
 * colisão, no lugar do controle) e diz quanto andou de verdade (Personagem_RaizAndou); a pose desconta o que já andou,
 * então o pé apoiado não desliza. O corpo não vira enquanto isso. */
#define PERS_RAIZ_MIN 0.1f
int Personagem_RaizPedido(float *wx, float *wz);
void Personagem_RaizAndou(const Personagem *p, float wx, float wz);
/* RAIZTEST: num personagem de teste (5 ossos, um clipe que anda 1,5 m), a distância andada igual à do clipe (< 1%) e o
 * pé apoiado parado no mundo enquanto o quadril anda. */
int Personagem_TesteRaiz(char *msg, int max);
/* CLIPETEST: o clipe por nome toca por cima do estado e volta ao estado no fim; o laço não acaba; o nome errado recusa. */
int Personagem_TesteClipe(char *msg, int max);
/* MISTURATEST: os pesos (os cantos e a soma), o boneco e o importado andando e parando (os pesos chegam ao clipe puro e
 * misturam no meio), o importado com um peso só igual à pose de antes e meio a meio igual à média, a inclinação (para o
 * lado da curva, até 8 graus, volta a 0 exato) e (DT-193) o correr (a 6 m/s o correr puro, a 4,5 m/s meio a meio; o
 * jogador a 6 m/s anda 10 cm por quadro e a velocidade fica entre 0 e 6) e a mira (o corpo travado, andando para o lado
 * chega ao "lado" puro e não vira; sem a mira, vira e o lado some). 1 = OK. */
int Personagem_TesteMistura(char *msg, int max);
/* O ângulo (radianos) da perna esquerda agora: para o autoteste. */
float Personagem_AnguloPerna(const Personagem *p);

#endif
