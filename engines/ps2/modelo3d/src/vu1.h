/*
 * O desenho pela VU1 (microprograma próprio em vu1.vsm): o EE só monta os lotes (matriz, vértices, cores e S/T) e a
 * VU1 transforma, divide por w e manda os triângulos ao GS (XGKICK, o PATH1). Tudo vai numa cadeia só da VIF1, na
 * ordem certa: o que o EE já montou para o GS (limpar a tela, os triângulos recortados) entra pelo DIRECT (PATH2), os
 * lotes da VU1 em seguida, e por fim o texto (outro DIRECT), com um FLUSH entre as partes para nada se misturar.
 * O recorte (P24, 14/11/2026: o texto antigo dizia que ele só existia no EE): os objetos inteiros dentro da tela vão às
 * entradas comuns da VU1. Os que cruzam a borda passam pelo recorte do EE (recorte.c) no padrão; com RECORTE=vu1 os
 * objetos, e com SKINBORDA=vu1recorte os personagens, vão às entradas com recorte da própria VU1 (VU1Motor_Recorte e
 * VU1Motor_SkinRecorte: Vu1_ObjetoRecorte e Vu1_ObjetoSkinRecorte). A água e o terreno que cruzam a borda vão sempre
 * pelo EE, e no DESENHO=ee vai tudo. Quem escolhe o caminho de cada objeto é o mundo.c (a caixa contra a tela).
 */
#ifndef PS2_VU1_H
#define PS2_VU1_H

#include <tamtypes.h>
#include <math3d.h>
#include <packet.h>

/* a memória de dados da VU1 (1024 qwords): o buffer duplo em 0..447 e 448..895, a paleta de ossos do skin em 896..1015
 * (30 ossos de 4 qwords) e a luz em 1016..1021 (as 4 colunas da matriz de luz, o teto da cor e as faixas do cel: luz.h). Vértices por lote
 * (cabeçalho, matriz, escala, deslocamento, prefixo de até 2 qwords e GIFTAG = 10 qwords): sem textura 10 + 4n <= 448;
 * com textura 10 + 6n; com skin 10 + 7n (posição, cor, S/T e skin de entrada; S/T, cor e XYZ de saída). Com luz, mais
 * 1 qword de entrada por vértice (a normal): 10 + 5n, 10 + 7n e 10 + 8n. */
#define VU1_LOTE_COR 108
#define VU1_LOTE_TEX 72
#define VU1_LOTE_SKIN 60
#define VU1_LOTE_COR_LUZ 87
#define VU1_LOTE_TEX_LUZ 60
#define VU1_LOTE_SKIN_LUZ 54
/* I2: a Skin4Luz leva mais o skin2 (os ossos 2 e 3): 10 + 9n */
#define VU1_LOTE_SKIN4_LUZ 48
#define VU1_PALETA 896
#define VU1_OSSOS 30
#define VU1_LUZ 1016
/* P10 (14/11/2026): o mapa inteiro num lugar só. A área da luz tem 6 qwords (1016..1021): as 4 colunas da matriz, o teto
 * da cor (1020) e as faixas do cel-shading (VU1_CEL, 1021). O vu1.vsm usa os mesmos números escritos à mão (o dvp-as não
 * tem pré-processador): o gate ps2 confere que os endereços fixos do microprograma batem com estes. */
#define VU1_QWORDS 1024
#define VU1_LUZ_QW 6
#define VU1_TETO (VU1_LUZ + 4)
#define VU1_CEL (VU1_LUZ + 5)
_Static_assert(VU1_PALETA + 4 * VU1_OSSOS <= VU1_LUZ, "a paleta de ossos da VU1 invade a luz");
_Static_assert(VU1_PALETA >= 2 * 448, "a paleta de ossos da VU1 invade o buffer duplo");
_Static_assert(VU1_LUZ + VU1_LUZ_QW <= VU1_QWORDS, "a luz passa do fim da memoria da VU1");
_Static_assert(VU1_CEL == 1021 && VU1_TETO == 1020 && VU1_LUZ == 1016, "o vu1.vsm usa 1016..1021 escritos a mao");
/* as partículas: o cabeçalho tem 2 qwords a mais (o tamanho e o UV) e o prefixo vai até 4 (TEX0, ALPHA, ZBUF), copiado
 * também na saída: 11 + 2p + 8n <= 448 (P09: eram 54, que com p = 4 davam 451, 3 qwords dentro do outro buffer) */
#define VU1_LOTE_PART 53
/* a água: o cabeçalho de 11 qwords + o prefixo + a GIFTAG e 2 qwords de saída por vértice: até 108 colunas por fileira */
#define VU1_AGUA_COLUNAS 108
/* o reflexo: o cabeçalho de 12 qwords + o prefixo (até 7) + a GIFTAG, 3 qwords de entrada e 3 de saída por vértice:
 * 20 + 6n <= 448 */
#define VU1_LOTE_REFLEXO 69
/* o recorte na VU1: o cabeçalho de 13 qwords + o prefixo (até 2) + a GIFTAG, 4 qwords de entrada por vértice, 58 de
 * rascunho e até 6 triângulos de saída por triângulo de entrada (os 5 planos podem fazer um polígono de 8 vértices: 18
 * qwords por vértice de entrada): 77 + 22n <= 448 */
#define VU1_LOTE_RECORTE 15
/* o skin com o recorte (DT-300): 5 qwords de entrada por vértice (a posição, a cor, o S/T, o skin e a normal) e o prefixo
 * de até 3 (o TEX0 e o teste de alfa do recorte do cabelo): 73 + 2p + 23n <= 448 */
#define VU1_LOTE_SKIN_RECORTE 15
/* P09 (12/11/2026, análise Reversa A11): quanto um lote ocupa do meio buffer. O microprograma copia o prefixo de novo na
 * saída, então k vértices com o prefixo p ocupam fixo + 2p + k * (entrada + saída) qwords, e isso não passa de 448 (o
 * outro buffer começa em 448; no buffer 1, a paleta de ossos em 896). O fixo: 9 (o cabeçalho, a matriz, a escala, o
 * deslocamento e as 2 GIFTAGs) nas entradas de triângulos, no casco e no morph; 11 na partícula (o tamanho e o UV); 14 no
 * reflexo (a world_view e o S,T); 73 no recorte (13 + as 2 GIFTAGs + 58 de rascunho); 12 na água (sem entrada por
 * vértice). Por vértice: Cor 2+2, Tex 3+3, CorLuz 3+2, TexLuz 4+3, Skin e casco 4+3, SkinLuz 5+3, morph 7+3, partícula
 * 2+6, reflexo 3+3, água 0+2, recorte 4+18, skin com recorte 5+18. Um prefixo maior só encolhe o lote (vu1.c). */
#define VU1_OCUPA(fixo, p, k, por) ((fixo) + 2 * (p) + (k) * (por))
/* o maior prefixo GIF aceito (pacotes A+D: TEX0, TEX1, CLAMP, ALPHA, TEST, ZBUF... cabem com folga); acima disso, ou
 * negativo, o objeto é recusado e contado no Vu1_PrefixoRecusado */
#define VU1_PREFIXO_MAX 16
/* a água monta a saída em cima da própria GIFTAG (vu1.vsm, VU1Motor_Agua: VI06 = VI10): um prefixo apagaria a GIFTAG
 * antes de ela ser lida. Por isso, só sem prefixo (o mundo.c sempre manda 0). */
#define VU1_PREFIXO_MAX_AGUA 0

/* As entradas do microprograma, na ordem da tabela do começo do vu1.vsm (a palavra "VUT1", o número de entradas e o
 * endereço de cada uma em instruções de 64 bits; DT-103). */
enum { VU1E_COR, VU1E_TEX, VU1E_SKIN, VU1E_CORLUZ, VU1E_TEXLUZ, VU1E_SKINLUZ, VU1E_PARTICULA, VU1E_AGUA, VU1E_REFLEXO, VU1E_RECORTE,
       VU1E_TESTETPC, VU1E_LACO, VU1E_MORPH, VU1E_CORCEL, VU1E_TEXCEL, VU1E_SKINCEL, VU1E_SKINCASCO,
       VU1E_SKINRECORTE, VU1E_SKIN4LUZ, VU1E_FOLHAGEM, VU1_ENTRADAS };
#define VU1_TABELA_MAGICA 0x31545556u /* "VUT1" */
/* o morph com skin e luz (DT-102): 10 + 7n de entrada + 3n de saída <= 448 (42 vértices por lote) */
#define VU1_LOTE_MORPH 42
/* Item 11/15: folhagem com vento por vértice (peso em pos.w) + instancing: 10 + 2p + 6n <= 448 (69 vértices com p<=10) */
#define VU1_LOTE_FOLHAGEM 69
/* Manda o microprograma para a VU1 e liga o buffer duplo. 1 = pronto. */
int Vu1_Iniciar(void);
/* Começa uma cadeia fora do quadro do jogo (autotestes, a pausa): antes, o quadro em voo termina (Quadro_Esperar). */
void Vu1_Comecar(void);
/* Começa a cadeia do quadro do jogo, sem esperar o quadro em voo (DT-303: a outra das 2 cadeias). */
void Vu1_ComecarQuadro(void);
/* DT-303: ligar = 1: os vértices dos próximos Vu1_Objeto/Vu1_Faixa/Vu1_ObjetoLuz/Vu1_Particulas vão copiados no pacote
 * (para o que o EE reescreve a cada quadro: decals, sombra, partículas); 0: por referência (o padrão). */
void Vu1_Copiar(int ligar);
/* Acrescenta dados para o GS já prontos (pacotes GIF), pelo DIRECT, e espera o GS recebê-los (FLUSH). Até
 * VU1_DIRETO_COPIA qwords vão copiados no pacote (DT-303); mais que isso, por referência (têm de durar até o quadro
 * acabar: o pacote do quadro do EE é um de 2). */
#define VU1_DIRETO_COPIA 16
void Vu1_Direto(const qword_t *dados, int qwords);
/* O mesmo pelo DIRECTHL (o PATH3 em modo IMAGE não é interrompido por ele; o anel de texturas usa). copiar = 1: os
 * dados vão copiados para o pacote (podem ser de uma variável local); 0: por referência (têm de durar até o quadro
 * acabar). esperar = 1: um FLUSH antes (a VU1 acaba o lote anterior e o GIF entrega o que ele mandou). */
void Vu1_DiretoHL(const qword_t *dados, int qwords, int copiar, int esperar);
/* Acrescenta um objeto: n vértices (3 por triângulo) com a matriz local -> tela. cor: 4 inteiros por vértice (R, G, B,
 * A; 128 = 1,0). st: S, T por vértice ou NULL (sem textura). prefixo: p qwords GIF com EOP = 0 (ex.: o TEX0) ou NULL. */
void Vu1_Objeto(MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, int n, const qword_t *prefixo, int p);
/* Um objeto parado com os lotes prontos do PACOTE.BIN (item 8; Ps2Projeto.LotesVu1 do Studio): para cada lote i, o
 * cabeçalho com a matriz m (a do pedaço vezes a da câmera: os vértices estão no espaço do modelo), o prefixo e a GIFTAG, uma
 * referência a tab[i][2] qwords de dados a partir do qword tab[i][1] (os códigos da VIF e os vértices) e o MSCAL da entrada
 * sem luz (com ou sem textura, st). */
void Vu1_ObjetoPronto(MATRIX m, const void *dados, const int (*tab)[4], int n_lotes, int st, const qword_t *prefixo, int p);
/* Liga (1) ou desliga (0) a mistura pelo alfa (o ABE da PRIM) nos próximos Vu1_Objeto/Vu1_ObjetoLuz/Vu1_Faixa (a
 * sombra). O ALPHA do GS vai no prefixo. */
void Vu1_Mistura(int ligar);

/* A textura que corre (ROLAUV, 30/11): soma (ds, dt), em repetições da textura, ao S, T dos objetos seguintes nas
 * entradas Tex, TexLuz e TexCel (o cenário parado: rio, cachoeira, esteira, letreiro). Volte a (0, 0) depois. */
void Vu1_RolarUV(float ds, float dt);
/* O skin pela VU1 (o personagem com esqueleto): a paleta (n ossos de 4 colunas: osso * v = C0*x + C1*y + C2*z + C3) vai
 * para os endereços fixos VU1_PALETA.., uma vez por quadro, antes dos lotes do personagem. */
void Vu1_Paleta(const VECTOR (*colunas)[4], int n);
/* F55: a cor das sondas de luz (luz_assada.h) somada na ambiente dos próximos objetos com luz (o C3 do SH e a ambiente
 * do Half-Lambert), com um FLUSH antes, como o Vu1_Paleta; 0, 0, 0 volta à luz do quadro. */
void Vu1_LuzSoma(const float soma[3]);
/* Um objeto com skin: como o Vu1_Objeto com textura (st pode ser NULL: o S/T vai zerado e a PRIM sem textura), mais um
 * qword de skin por vértice (x = VU1_PALETA + 4*osso0, y = VU1_PALETA + 4*osso1, z = peso0 e w = peso1 em float). */
void Vu1_ObjetoSkin(MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, const u32 (*skin)[4], int n, const qword_t *prefixo, int p);
/* Os mesmos dois com luz (luz.h): mais a normal de cada vértice (x, y, z; unitária, no mesmo espaço da luz: o mundo). A
 * matriz de luz vai no começo de cada quadro (Vu1_Comecar), da luz atual do luz.c. */
void Vu1_ObjetoLuz(MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, const VECTOR *nrm, int n, const qword_t *prefixo, int p);
void Vu1_ObjetoSkinLuz(MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, const u32 (*skin)[4], const VECTOR *nrm, int n,
                       const qword_t *prefixo, int p);
/* I2: o mesmo com até 4 ossos por vértice: skin2 no formato do skin (os ossos 2 e 3: os endereços na paleta e os pesos;
 * a soma dos 4 pesos é 1). Sem o Half-Lambert nem o cel: o modelo que precisa de 4 ossos escolhe na exportação. */
void Vu1_ObjetoSkin4Luz(MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, const u32 (*skin)[4], const u32 (*skin2)[4],
                        const VECTOR *nrm, int n, const qword_t *prefixo, int p);
/* I2: a posição e a cor de vértices de 3 e 4 ossos pela Skin4Luz contra a conta do EE. */
int Vu1_TesteSkin4(char *msg, int max);
/* Uma faixa de triângulos (faixa.h: n vértices, cada um novo forma um triângulo com os 2 anteriores; os triângulos
 * degenerados das ligações não desenham nada), com ou sem textura (st) e com ou sem luz (nrm). Os lotes seguintes
 * repetem os 2 últimos vértices do anterior. */
void Vu1_Faixa(MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, const VECTOR *nrm, int n, const qword_t *prefixo, int p);
/* As partículas (particulas.h): cada uma vira um SPRITE com textura (UV em texels), misturado pelo alfa. tam = (sx, sy,
 * metade máxima, -1e6): a metade do lado na tela = tamanho * (sx, sy) / w. pos = (x, y, z, tamanho); cor em inteiros.
 * prefixo: a GIFTAG A+D com o TEX0 da textura do ponto, o ALPHA e o ZBUF sem gravar o Z. */
void Vu1_Particulas(MATRIX m, const float *tam, const VECTOR *pos, const u32 (*cor)[4], int n, const qword_t *prefixo, int p);
/* O autoteste PARTICULAVU: 3 partículas (na frente, atrás da câmera e colada nela) pela VU1; os 6 qwords de cada uma
 * iguais ao Particulas_Projetar do EE (os cantos até 2/16 de pixel) e a de trás com o ADC. 1 = igual. */
int Vu1_TesteParticulas(char *msg, int max);
/* Os testes de estresse do Doutor (item 9 da fila, 7.9). ESTRESSEDMA: 150.000 triângulos em faixas (50 x 3000, em 5
 * cadeias) pela VIF1 -> VU1 -> GS, com o tempo; sem faltar pacote, sem travar e sem erro do validador. ESTRESSEFLOAT:
 * vértices extremos (x = 1e30, w = 1e-35, w = 0, atrás da câmera) com o ADC ligado na saída da VU1, as matrizes
 * estouradas recusadas pelo Doutor e o GS respondendo depois. 1 = OK. */
int Vu1_EstresseDma(char *msg, int max);
int Vu1_EstresseFloat(char *msg, int max);
/* A água com ondas (agua.h): uma faixa por fileira da grade, os vértices feitos na própria VU1 no tempo dado. m = a matriz
 * local (o nível da água já nela) -> tela. */
struct Agua_s;
void Vu1_Agua(MATRIX m, const struct Agua_s *a, float tempo, const qword_t *prefixo, int p);
/* AGUATEST: uma fileira de 10 vértices pela VU1 com a cor e o XY iguais à conta do EE (Agua_Vertice) e o seno de 4 termos
 * perto do sinf. 1 = OK. */
int Vu1_TesteAgua(char *msg, int max);
/* O reflexo (reflexo.h): a 2ª passada de um objeto (ou de uma faixa, faixa = 1) com o S,T do mapa de esfera feito na
 * VU1 pela normal; vista = a world_view (só as 3 primeiras linhas contam); cor = 0: todos os vértices com 128 (o
 * mapa como está). O prefixo traz o TEX0 do mapa, o ALPHA da soma e o ZBUF sem gravar (até 7 qwords). */
void Vu1_Reflexo(MATRIX m, MATRIX vista, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *nrm, int n, const qword_t *prefixo, int p, int faixa);
/* REFLEXOVU: 3 vértices com normais e uma vista girada: o S,T, o Q e o XY da saída iguais à conta do EE. 1 = certo. */
int Vu1_TesteReflexo(char *msg, int max);
/* ROLAUV: o S,T da saída das entradas Tex, TexLuz e TexCel igual a (S + ds) * Q, (T + dt) * Q, com e sem deslocamento */
int Vu1_TesteRolaUV(char *msg, int max);
/* O recorte na VU1 (item 24, a opção RECORTE=vu1): os triângulos do objeto cortados pelo plano próximo dentro da VU1 (e pelos
 * 4 lados da faixa do GS: um triângulo vira de 0 a 6), com a luz e o S/T (st = 0: sem textura). sinal: d = w + sinal * z >= 0 do lado de dentro
 * (Vu1_SinalPerto); guarda: a faixa do GS em x/w e y/w (1 = os ±2048 em volta do centro). */
void Vu1_ObjetoRecorte(MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, const VECTOR *nrm, int n, const qword_t *prefixo, int p,
                       float sinal, float guarda);
/* O sinal do plano próximo para a projeção vs (a view_screen): +1 se o perto é z/w = -1, -1 se é +1. */
float Vu1_SinalPerto(const float *vs);
/* RECORTEVU: 4 triângulos (dentro, 1 vértice fora, 2 fora, todos fora) pela VU1 e pela conta do EE: o mesmo número de
 * vértices de saída, o S/T, a cor, o XY e o ADC. 1 = certo. */
int Vu1_TesteRecorte(char *msg, int max);
/* O skin com o recorte na VU1 (DT-300): o personagem com até 2 ossos por vértice (a paleta do Vu1_Paleta, o skin como no
 * Vu1_ObjetoSkinLuz) que cruza o plano próximo ou a faixa do GS, cortado como no Vu1_ObjetoRecorte, em vez de perder o
 * triângulo inteiro pelo ADC. nrm = NULL: sem luz (a cor do vértice como no Vu1_ObjetoSkin; a normal vai zerada). */
void Vu1_ObjetoSkinRecorte(MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, const u32 (*skin)[4], const VECTOR *nrm, int n,
                           const qword_t *prefixo, int p, float sinal, float guarda);
/* SKINRECORTEVU (DT-300): o skin de 2 ossos com o recorte pela VU1 contra o skin feito no EE seguido do Vu1_RecorteRef
 * (com e sem a luz). 1 = certo. */
int Vu1_TesteSkinRecorte(char *msg, int max);
/* UCABTEST (item 20, 2.2): o mesmo pacote escrito com cache e pelo UCAB, igual na RAM, e o tempo de cada um. 1 = certo. */
int Vu1_TesteUcab(char *msg, int max);
/* O autoteste LUZTEST: um triângulo pela entrada com luz (sem textura) e um pela com skin e luz, com uma luz de teste; as
 * cores de saída, lidas da memória de dados da VU1, iguais à conta do Luz_Cores no EE (até 1 por canal). 1 = igual. */
int Vu1_TesteLuz(char *msg, int max);
/* P12: o Half-Lambert (luz.h, LUZ_HALF_LAMBERT) pelas entradas CorLuz, TexLuz e SkinLuz contra a conta do EE (1008 vértices) */
int Vu1_TesteLuzHL(char *msg, int max);
/* O autoteste SKINVU: um triângulo de 3 vértices com 2 ossos de teste passa pela entrada com skin; a saída é lida da
 * memória de dados da VU1 (0x1100C000) e comparada com a mesma conta feita no EE. 1 = igual. */
int Vu1_TesteSkin(char *msg, int max);
/* A recarga do microprograma (DT-103; o host:vu1.bin do ps1cli ps2 recarregar --vu1): confere a tabela de entradas do
 * programa novo, manda pela VIF1 (MPG) com a VU1 parada, entre dois quadros, e passa a usar as entradas dele. 1 = trocado;
 * 0 = recusado (as entradas de antes continuam). */
int Vu1_Recarregar(const void *programa, u32 bytes, char *msg, int max);
/* RECARGAVU: o mesmo programa pela recarga (aceito, o skin certo), dois estragados recusados e, com host = 1 e o
 * host:vu1.bin presente, o programa novo com as entradas em outro lugar e o skin, o morph e a luz certos com ele; depois o
 * original de volta. 2 = certo com o arquivo do host; 1 = certo sem ele; 0 = errado. */
int Vu1_TesteRecarga(int host, char *msg, int max);
/* O morph pela VU1 (DT-102): o objeto com skin e luz, com a posição de ligação mudada antes do skin por 2 alvos de morph
 * (base + pesos[0] * delta0 + pesos[1] * delta1). delta: 2 VECTOR por vértice, intercalados (delta0, delta1). A normal não
 * muda. */
void Vu1_ObjetoSkinMorphLuz(MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, const u32 (*skin)[4], const VECTOR *nrm,
                            const VECTOR *delta, const float pesos[2], int n, const qword_t *prefixo, int p);
/* MORPHVU: 3 vértices com 2 ossos e 2 alvos de morph pela VU1; o XY e o Z da saída iguais à conta do EE (até 2/16 de
 * pixel) e diferentes de sem o morph. 1 = certo. */
int Vu1_TesteMorph(char *msg, int max);
/* VU1TPC (DT-101): a entrada de teste para pelo bit E e o TPC lido pela VU0 (Crash_LerTpcVu1) é o esperado; o laço
 * longo parado pelo Force Break tem o TPC dentro do laço (ou, se a VU1 já acabou, o do fim); e a VU1 roda de novo depois.
 * 1 = certo; -1 = o emulador não mapeia os registradores da VU1 na memória da VU0 (o Play!). */
int Vu1_TesteTpc(char *msg, int max);
/* O cel-shading (item 55, E1): ligado, os próximos objetos com luz (Vu1_ObjetoLuz, Vu1_Faixa com normal,
 * Vu1_ObjetoSkinLuz) vão pelas entradas com a luz em faixas; desligado, pelas de sempre. O número de faixas vale para o
 * quadro inteiro (vai com a luz no Vu1_Comecar; 2 a 8, o padrão 2). */
void Vu1_Cel(int ligar);
void Vu1_CelFaixas(int faixas);
int Vu1_CelFaixasAtual(void);
/* CELVU: um triângulo pela entrada com luz em faixas sem textura e um pela com skin, com uma luz de teste; as cores de
 * saída iguais à conta do EE com a luz arredondada para as faixas (até 1 por canal), e diferentes das sem faixas. 1 = certo. */
int Vu1_TesteCel(char *msg, int max);
/* O casco do contorno com as linhas de dentro (DT-225): o skin sem luz nem textura (como o Vu1_ObjetoSkin) com o descarte
 * das faces de um lado por triângulo, na VU1: o triângulo cujo produto vetorial na tela, (v1 - v0) x (v2 - v0), vezes f dá
 * mais que 0 não é desenhado (o ADC do 3º vértice). f = +1 ou -1 (o mundo.c acha o de cada ator). */
void Vu1_ObjetoSkinCasco(MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const u32 (*skin)[4], int n, float f, const qword_t *prefixo, int p);
/* VU1CASCO: 2 triângulos de voltas contrárias pela entrada do casco, com f = +1 e com f = -1: o ADC só no 3º vértice do
 * triângulo do lado descartado, igual à conta do EE, e a posição igual à da entrada com skin. 1 = certo. */
int Vu1_TesteCasco(char *msg, int max);
/* VU1PREFIXO (P09): em cada entrada, o prefixo 0, 2, o máximo e o máximo + 1: os aceitos ocupam até 448 qwords e os
 * lotes com o prefixo de sempre têm o tamanho de antes; o máximo + 1 (e o negativo) é recusado pelas funções de verdade,
 * sem nada ir para o pacote. 1 = certo. */
int Vu1_TestePrefixo(char *msg, int max);

/* Item 11/15: folhagem com vento por vértice (pos.w = peso 0..1; 0 mantém a raiz fixa) e instancing sem duplicar malha. */
void Vu1_Folhagem(MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, int n, const float vento[4],
                  const qword_t *prefixo, int p);
void Vu1_FolhagemInstancias(MATRIX view_screen, const VECTOR *inst_pos_esc, const float *inst_yaw, const float *inst_fase, int n_inst,
                            const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, int n_verts, const float vento_base[4], float tempo,
                            const qword_t *prefixo, int p);
int Vu1_TesteFolhagem(char *msg, int max);

/* Fecha a cadeia e manda pela VIF1. */
void Vu1_Enviar(void);
/* Triângulos mandados à VU1 no último quadro e lotes. */
int Vu1_Triangulos(void);
int Vu1_Lotes(void);
/* HT5: as trocas de textura (TEX0) do último quadro montado inteiro, nos prefixos dos lotes. */
int Vu1_TrocasTextura(void);
/* 1 se a cadeia do quadro não coube no pacote (algum objeto ficou sem desenhar). */
int Vu1_Faltou(void);
/* HE12 (21/11): os qwords usados pela cadeia do quadro montado e o tamanho do pacote (o "pacoteVu1Kb" do projeto x 64,
 * ou 24.000); o main.c anota o pico (VU1PICO), a medida para o projeto escolher o tamanho */
int Vu1_Usado(void);
int Vu1_PacoteQw(void);

#endif
