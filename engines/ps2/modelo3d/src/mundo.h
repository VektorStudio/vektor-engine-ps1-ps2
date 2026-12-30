/*
 * O mundo do modelo 3D do PS2: um chão quadriculado de 8 x 8 m, um cubo de 2 m e o jogador (jogador.c), que anda com o
 * direcional (em relação à câmera), pula com X e colide com o cubo e com os objetos da Produção IA (src/modelos_ia.c,
 * em fila na frente do cubo, cada um na sua medida). A câmera segue o jogador: L1/R1 giram, L2/R2 aproximam e afastam.
 * As contas são em ponto flutuante na FPU/VU0 do EE (libmath3d); o GS recebe triângulos Gouraud com zbuffer.
 */
#ifndef PS2_MUNDO_H
#define PS2_MUNDO_H

#include <tamtypes.h>
#include <math3d.h>
#include <packet.h>
#include <draw.h>
#include "modelos_ia.h"
#include "texto.h"
#include "jogador.h"
#include "recorte.h"
#include "personagem.h"
#include "terreno.h"

#define MUNDO_LADO 8          /* quadrados do chão por lado */
#define MUNDO_VERTS (MUNDO_LADO * MUNDO_LADO * 6 + 36)
#define MUNDO_TRIS (MUNDO_VERTS / 3)
#define MUNDO_TEXTOS 11       /* linhas de texto por cima do 3D (HUD): 0 o título, 1 a 6 do jogo, 7 o FPS, 8 o autoteste, 9 o medidor, 10 o monitor */
#define MUNDO_TEXTO_FPS 7     /* a linha do FPS (fps.h) */
#define MUNDO_TEXTO_TESTE 8   /* a linha do autoteste e dos avisos da recarga */
#define MUNDO_TEXTO_MEDIDOR 9 /* MJ10: o medidor por subsistema (fps.h) */
#define MUNDO_TEXTO_MONITOR 10 /* F12: o monitor de hardware (doutor.h) */
#define MUNDO_TEXTO_MAX 96    /* letras por linha, com o \0 */

typedef struct {
    int x, y, r, g, b;
    int largura, centro;         /* PM6: largura > 0 = quebra nessa largura (e centraliza na faixa com centro), com sombra */
    char texto[MUNDO_TEXTO_MAX]; /* vazio = não desenha */
} MundoTexto;

typedef struct {
    VECTOR pos[MUNDO_VERTS] __attribute__((aligned(128)));
    VECTOR cor[MUNDO_VERTS] __attribute__((aligned(128)));
    int n_chao, n;           /* vértices do chão e no total (chão + cubo) */
    /* o terreno do mapa de altura (terreno.c), no lugar do chão de xadrez (n_chao = 0), em setores */
    VECTOR tpos[TERR_MAX_VERTS] __attribute__((aligned(128)));
    VECTOR tcor[TERR_MAX_VERTS] __attribute__((aligned(128)));
    int n_terr;
    int terr_vu1, terr_ee, terr_fora; /* setores do último quadro: pela VU1, pelo recorte do EE e fora da tela */
    int n_modelos;           /* vértices dos objetos da Produção IA (em fila na frente do cubo, ou os posicionados) */
    int n_texturas;          /* objetos da IA com a textura na VRAM */
    Jogador jog;
    Caixa caixas[JOG_CAIXAS_MAX]; /* o que o jogador não atravessa: o cubo e a caixa de cada objeto da IA */
    int n_caixas;
    /* o personagem do jogador (personagem.c: o importado ou o boneco), em volta dos pés */
    VECTOR jpos[PERS_MAX_VERTS] __attribute__((aligned(128)));
    VECTOR jcor[PERS_MAX_VERTS] __attribute__((aligned(128)));
    VECTOR jst[PERS_MAX_VERTS] __attribute__((aligned(128))); /* o S,T (o importado com textura) */
    int n_j;                 /* vértices do personagem */
    float jmin[3], jmax[3];  /* a caixa da pose (em volta dos pés) */
    int skin_vu;             /* 1 = no último quadro o skin do personagem foi pela VU1 */
    Personagem pers;         /* a animação do personagem */
    int recorte_faltou;      /* triângulos que não couberam na saída do recorte no último quadro */
    int tri_vu1, tri_ee;     /* triângulos do último quadro desenhados pela VU1 e pelo recorte do EE */
    MundoTexto textos[MUNDO_TEXTOS];
    float yaw, distancia;
    int xadrez; /* (DT-223) as fileiras do chão de xadrez do mundo de teste mandadas no último quadro (VU1 e recorte) */
    int neblina_cortados; /* os setores do terreno e os objetos inteiros além do fim da neblina neste quadro (não desenhados) */
    MATRIX view_screen;
    int ultimo;              /* qwords do último pacote montado */
    int recorte_vu1; /* objetos cortados na VU1 (RECORTE=vu1), somados desde o começo */
    int transparentes; /* HE4: objetos desenhados por mistura (o vidro) no último quadro */
    int metades;       /* F51: as vistas 3D desenhadas no último quadro (2 na tela dividida) */
    int cam_modo;    /* a câmera deste quadro (camera.h: CAMERA_SEGUE, _FIXA, _TRILHO) */
    float cam_yaw;   /* e para onde ela olha (o direcional anda em relação a ela nas zonas) */
    int pausa;       /* pausa.h: PAUSA_FORA, _CAPTURAR (este quadro guarda a tela) ou _ABERTA (desenha só a pausa) */
    MATRIX vista;    /* a world_view do último quadro (o som 3D, item 29a) */
    /* os lutadores (item 55, E3; lutador.h): o jogador vai para onde o 1º lutador está (jog_alvo, em metros; o chão e o
     * lado), sem a física dele; jog_oculto = 1 quando o 1º lutador tem um ator como corpo (o personagem do jogador some) */
    int jog_externo, jog_alvo_chao, jog_oculto;
    float jog_alvo[3], jog_alvo_yaw;
} Mundo;

int Mundo_Iniciar(Mundo *m, float aspecto);
/* O visual de anime (item 55, E1): a luz em faixas por tipo de ator, por objeto (o modelo) e no jogador (as faixas do
 * quadro: Vu1_CelFaixas) e o contorno por tipo de ator (a espessura em metros, até 0,2; 0 = sem; a cor sólida). Pela VU1
 * (o ator inteiro na tela); pelo recorte do EE, sem as faixas e sem o contorno. 1 = certo. */
int Mundo_AtorCel(int ator, int ligar);
int Mundo_AtorContorno(int ator, float espessura, int r, int g, int b);
/* 1 = o contorno sai na tela; na de 16 bits não (o bit de alfa da tela não muda nos emuladores: a DT-107): o casco é
 * feito, mas não desenhado */
int Mundo_ContornoNaTela(void);
int Mundo_ModeloCel(int modelo, int ligar);
/* ROLAUV (30/11): a textura que corre no modelo (vs, vt em repetições da textura por segundo; 0, 0 = parada) */
int Mundo_ModeloRolarUV(int modelo, float vs, float vt);
void Mundo_JogadorCel(int ligar);
/* CONTORNOTELA: o contorno na tela de verdade (o alfa zerado, o corpo, o casco só fora da silhueta). 1 = certo; -1 = fora da
 * VU1. CONTORNOTEST: o casco do 1º ator na espessura pedida pela normal. 1 = certo; -1 = sem atores. */
int Mundo_TesteContornoTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max);
int Mundo_TesteContorno(char *msg, int max);
void Mundo_Atualizar(Mundo *m, u32 botoes);
/* ED1 (21/11/2026): a sensibilidade (1 a 10; 5 = o giro de antes) e o inverter da câmera, das opções */
void Mundo_CameraOpcoes(int sensibilidade, int inverter);
/* ED4b (21/11/2026): a câmera livre do build de teste (o main.c liga pelo SELECT+R3): o direcional voa pela sala sem
 * colisão nem gravidade, o L2 e o R2 descem e sobem, para achar os buracos do mapa a olho */
void Mundo_Livre(int liga);
int Mundo_LivreLigada(void);
/* Monta o pacote do quadro (limpa a tela e desenha); devolve os triângulos enviados. Com a VU1 (PS2_DESENHO_VU1), o
 * pacote do GS fica só com o que o EE desenha, e a cadeia da VIF1 (vu1.c) é montada junto: mande-a com Vu1_Enviar. */
int Mundo_Desenhar(Mundo *m, packet_t *p, framebuffer_t *frame, zbuffer_t *z);
/* As faixas de triângulos dos objetos da IA para a VU1 (faixa.h): quantos vértices soltos viraram faixa e quantos
 * vértices a faixa tem (0 e 0 fora do desenho pela VU1). 0 = alguma faixa não conferiu (esse objeto vai em lista). */
int Mundo_Faixas(int *soltos, int *faixa);
/* O LOD (lod.h): quantos objetos têm o nível 1 e o 2 (objs[1], objs[2]) e quantos foram desenhados em cada nível no
 * último quadro (quadro[0..2]). */
void Mundo_Lods(int *objs, int *quadro);
/* A câmera do quadro (item 52d; os dois desenhos usam): no modo foto, a câmera solta (com os botões do
 * Mundo_BotoesFoto); na pausa, a última câmera do jogo (nada anda, nem o amortecimento); senão a do jogo (camera.c), o
 * braço que encosta nas caixas, acima do terreno (acima_do_chao = 1), a cena cinematográfica e o tremor. */
void Mundo_CameraQuadro(Mundo *m, float *cam_pos, float *cam_rot, int acima_do_chao);
/* Os botões segurados neste quadro para a câmera solta do modo foto (o main põe; fora do modo foto, 0). */
void Mundo_BotoesFoto(u32 botoes);
/* Quantos itens do HUD (linhas de texto fora a do FPS, a camada 2D, o diálogo, os créditos) o último quadro desenhou. */
int Mundo_HudItens(void);
/* A octree das caixas do mundo (octree.h): os nós e as caixas; 1 = montada. */
int Mundo_Octree(int *nos, int *caixas);
int Mundo_UltimoTamanho(const Mundo *m);
/* Troca a proporção da tela (a tela larga, 8.2c: a do 16:9 aperta a escala horizontal em 0,75). */
void Mundo_Aspecto(Mundo *m, float aspecto);
/* A água do mundo (agua.h): liga com os valores dados (a->ativa = 0 ou NULL desliga) e a atual. */
struct Agua_s;
void Mundo_DefinirAgua(const struct Agua_s *a);
/* O mar do bloco AQ (mar.h): algo caiu ou mexeu na água em (x, z) (o anel; forca até ~2000). Sem o mar, nada. */
void Mundo_MarJogar(float x, float z, int forca);
/* AGUABLOCOS (DT-202): a água desenhada em blocos dá os mesmos vértices da inteira (as bordas dos blocos batem). */
int Mundo_TesteAguaBlocos(char *msg, int max);
/* TERRPEDACOS (DT-202): as fileiras dos pedaços do setor do terreno que cruza a borda cobrem o setor (cada vértice uma vez).
 * 1 = certo, 0 = errado, -1 = sem terreno. */
int Mundo_TesteTerrPedacos(char *msg, int max);
/* AGUATELA (fora do ps2gl): uma água de 16x8 quadrados desenhada (pela VU1 ou pelo EE) e lida da tela: a cor de água e o
 * azul variando com as ondas. 1 = certo. */
int Mundo_TesteAguaTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max);
/* P25: a água transparente não grava o Z (o que fica atrás e vem depois aparece); a opaca grava */
int Mundo_TesteAguaZ(framebuffer_t *frame, zbuffer_t *z, char *msg, int max);
/* RV32: 1 = a água de agora é a da foto (ps2.agua_foto: a textura de um modelo do jogo correndo com a correnteza). */
int Mundo_AguaFoto(void);
/* AGUAFOTOTEST (RV32, fora do ps2gl): a água com a foto monta com uma textura de teste, o S/T fica em poucas repetições e
 * anda com a correnteza, e a textura de 8 bits com a paleta sai na tela pelo prefixo dela. 1 = certo. */
int Mundo_TesteAguaFoto(Mundo *m, framebuffer_t *frame, zbuffer_t *z, char *msg, int max);
/* Manda as texturas de 8 bits e as paletas dos objetos da IA para a VRAM (depois da tela e do zbuffer). Devolve
 * quantas foram; bytes = VRAM usada; faltou = as que não couberam. */
int Mundo_CarregarTexturas(Mundo *m, int *bytes, int *faltou);
/* O autoteste TEX4: uma textura de 4 bits (PSMT4) de 16x16 vai para a VRAM, é desenhada no canto da tela e lida de volta;
 * cada pixel tem de ter a cor da paleta. 1 = certo. (Fora do ps2gl.) */
int Mundo_TesteTex4(framebuffer_t *frame, char *msg, int max);
/* F24, MIPTELA: um xadrez com os mipmaps do CarregarMips; o K fixo 0 lê o xadrez, o K 1 lê o nível 1 (o roxo). 1 = certo. */
int Mundo_TesteMipTela(framebuffer_t *frame, char *msg, int max);
/* TEXGS (fora do ps2gl): a 1ª textura que veio arrumada para o GS (PACOTE.BIN v2), desenhada 1 texel por pixel e lida de
 * volta: todos os pixels são cores da paleta dela e, no xadrez de 32 do gate, os blocos se alternam. 1 = certo; 2 = não
 * há textura arrumada (SKIP). */
int Mundo_TesteTexGs(framebuffer_t *frame, char *msg, int max);
/* O autoteste FAIXAVU (só no desenho pela VU1): a mesma grade de 32 triângulos desenhada pela VU1 como faixa
 * (Vu1_Faixa, TRISTRIP) e como lista (Vu1_Objeto), lidas da tela: os pixels iguais. 1 = certo. */
int Mundo_TesteFaixaVu(framebuffer_t *frame, zbuffer_t *z, char *msg, int max);
/* PARTICULATELA (fora do ps2gl): uma partícula desenhada (pela VU1 ou pelo EE) e lida da tela: o meio com a cor cheia,
 * a borda misturada pelo alfa da textura e o lado de fora sem mudar. 1 = certo. */
int Mundo_TesteParticulasTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max);
/* SPRITETELA (item 45c; fora do ps2gl): um sprite de 8 bits com a borda transparente entre uma parede atrás e uma na
 * frente, lido da tela: a da frente esconde, o meio do sprite tapa a de trás e segura uma sonda pelo Z, e a borda
 * transparente não grava nem a cor nem o Z. 1 = certo. */
int Mundo_TesteSpritesTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max);
/* CAMADA2DTELA (item 43g; fora do ps2gl): um retângulo cheio, um meio transparente por cima, uma barra pela metade e
 * uma imagem de atlas com a borda transparente, lidos da tela. 1 = certo. */
int Mundo_TesteCamada2dTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max);
/* ESTRESSEGS (fora do ps2gl): 30 camadas de partículas de 256x256 no mesmo lugar, misturadas: o tempo e o preenchimento do
 * GS, o meio com a cor da partícula e se há texturas arrumadas para o GS. 1 = certo. */
int Mundo_EstresseGs(framebuffer_t *frame, zbuffer_t *z, char *msg, int max);
/* SOMBRATEST: a grade da sombra no chão plano e sobre o cubo (o chão embaixo é o topo dele) e o raio pela altura. */
int Mundo_TesteSombra(Mundo *m, char *msg, int max);
/* LODTELA (fora do ps2gl): o nível pela distância com a projeção da câmera e uma grade densa no nível 0 e no 2 desenhadas
 * lado a lado pelo caminho do jogo e lidas da tela: a cobertura e a cor média parecidas. */
int Mundo_TesteLodTela(Mundo *m, framebuffer_t *frame, zbuffer_t *z, char *msg, int max);
/* SOMBRATELA (fora do ps2gl): a sombra desenhada (pela VU1 ou pelo EE) sobre um cinza 100 e lida da tela: o meio
 * escurece para ~38, a meio raio fica entre os dois e o lado de fora não muda. */
int Mundo_TesteSombraTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max);
/* A sombra planar (item 28c): a direção da luz das sombras dos modelos RenderWare marcados (Rw_Sombra); o padrão é
 * (0,3, -1, 0,2). Cada sombra cai no chão embaixo do modelo (o terreno ou o topo de uma caixa), achatada pela matriz do
 * Sombra_MatrizPlanar, escurecendo 50%, pela VU1 (inteira na tela) ou pelo recorte do EE. São 2 passadas (a 1ª zera o
 * bit de alfa da tela na silhueta, a 2ª escurece só onde ele está zerado e o liga de novo): cada pixel escurece uma vez,
 * mesmo onde as faces de cima e de baixo caem no mesmo lugar ou duas sombras se cruzam. Fora do ps2gl. */
void Mundo_SombraLuz(float dx, float dy, float dz);
/* SOMBRAPLANAR (fora do ps2gl): a conta da matriz (um ponto e a luz deitada) e a sombra de uma caixa fechada sobre um
 * cinza 100, lida da tela: o lugar deslocado pela luz, a metade do cinza onde as faces se sobrepõem (sem o DATE seria um
 * quarto) e o lado de fora sem mudar. 1 = certo. */
int Mundo_TestePlanarTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max);
/* LANTERNASOMBRA (N21, fora do ps2gl): a sombra que a lanterna projeta: a conta da luz pontual (na parede e no chão), o
 * facho (Lanterna_NoFacho: a esfera da frente sim; depois da parede, do lado e atrás do peito, não) e a caixa sobre o
 * cinza 100 lida da tela, crescida pela luz em (0, 4, 0). 1 = certo. */
int Mundo_TesteLanternaSombraTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max);
/* DECALTELA (fora do ps2gl): um decal vermelho de 2 m no chão desenhado (pela VU1 ou pelo EE) sobre um cinza 100 e lido
 * da tela: o meio vermelho cheio, a borda misturada pelo alfa da mancha e o lado de fora sem mudar. 1 = certo. */
int Mundo_TesteDecalTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max);
/* PAUSATELA (fora do ps2gl): a tela de teste (metade vermelha, metade verde) guardada pela captura da pausa e a tela da
 * pausa desenhada com o cubo id girando: o fundo escurecido nas duas metades, o cubo no meio e o meio diferente em
 * outro ângulo. 1 = certo. */
int Mundo_TestePausaTela(Mundo *m, framebuffer_t *frame, zbuffer_t *z, int id, char *msg, int max);
/* O reflexo (environment map, reflexo.h) do objeto da IA (0 = o 1º), força de 0 (sem) a 128; só no desenho pela VU1
 * e nos objetos inteiros na tela (os que passam pelo recorte do EE vão sem). 1 = o objeto existe. */
int Mundo_Reflexo(int objeto, int forca);
/* F54: liga ou desliga o lightmap das lâmpadas (a sala remonta: desligado, a luz volta à cor dos vértices); os objetos
 * com o mapa na montagem anterior */
int Mundo_LuzMapa(int ligar);
/* F62: a fita do fantasma: modo 1 grava o jogador (do começo), 2 toca (o boneco translúcido no lugar da fita, do começo),
 * 0 para; devolve as chaves da fita (modo 3: os quadros em que o fantasma foi desenhado desde o último tocar) */
int Mundo_Fantasma(int modo);
/* F63: põe uma câmera de TV do replay em pos (até 8; pos = 0 tira todas): tocando a fita, a mais perto do fantasma olha
 * para ele, com o zoom pela distância (75 graus perto, 25 longe). Devolve quantas há */
int Mundo_FantasmaTv(const float *pos);
/* F39: as cascas (pelos, grama) do objeto posto: n cascas (0 tira, até 8) até alt metros pela normal, vento de 0 a 1
 * balançando as de fora; só no desenho pela VU1. 1 = o objeto existe */
int Mundo_Cascas(int objeto, int n, float alt, float vento);
/* F51: a tela dividida: ligada, a metade de cima com a câmera do jogo e a de baixo com a 2ª (no pos, olhando o alvo; o
 * jogo atualiza a cada quadro); o LOD um nível abaixo. Só no desenho pela VU1 (nos outros, ligar devolve 0). ligar < 0:
 * devolve as vistas desenhadas no último quadro */
int Mundo_TelaDividida(int ligar, const float *pos, const float *alvo);
/* F39: a tela de um quadrado com o prefixo da casca do meio (o teste de alfa no ruído: 40 a 60% dos pixels acesos, na cor
 * da CLUT dela). 1 = certo */
int Mundo_TesteCascas(framebuffer_t *frame, zbuffer_t *z, char *msg, int max);
/*
 * Os objetos posicionados (item 49a): o jogo põe os modelos da Produção IA (g_Modelos) onde quer, quantas vezes quiser,
 * com o giro em volta de Y (0 = olhando para +Z) e a escala; colide = 0: o jogador passa (um tapete). Com o 1º
 * posicionado, a fila, o chão de xadrez e o cubo do mundo de teste somem (o terreno fica). A montagem é refeita no
 * começo do quadro seguinte (Mundo_ObjetosAtualizar): mover é para mudar o lugar, não para animar a cada quadro (cada
 * remontagem refaz a luz, os LODs e as faixas de todos). Até MUNDO_COLOCADOS objetos e MODELOS_MAX_VERTS vértices
 * somados (os que passarem ficam de fora: Mundo_ObjetosFaltaram). O ps2.reflexo passa a usar o número do posicionado.
 */
#define MUNDO_COLOCADOS MODELOS_MAX
int Mundo_ModeloPorNome(const char *nome);
int Mundo_ObjetoColocar(int modelo, float x, float y, float z, float yaw, float escala, int colide);
/* RV19: o objeto posto é uma casca vista por dentro (o túnel): as normais da luz apontam para o centro dele. 1 = feito. */
int Mundo_ObjetoPorDentro(int id, int dentro);
int Mundo_ObjetoGi(int id, int recebe);
int Mundo_ObjetoAbafaSom(int id, int ativo, float absorcao);
int Mundo_ObjetoBlinn(int id, float forca, float brilho, float bump, float sr, float sg, float sb, float fresnel);
int Mundo_ObjetoBlinnDesligar(int id);
const char *Mundo_ObjetoNormalInfo(int id, int *out_lado);
/* Roteamento automatico opcional de sombra em mapa + folhagem podada por instancia na VU1. */
void Mundo_RoteamentoAutoConfig(int usar_sombra_mapa, int usar_folhagem_vu1);
void Mundo_RoteamentoAutoEstado(int *usar_sombra_mapa, int *usar_folhagem_vu1);
int  Mundo_RoteamentoFolhagem(MATRIX view_screen, const VECTOR *inst_pos_esc, const float *inst_yaw,
                              const float *inst_fase, int n_inst, const VECTOR *pos, const u32 (*cor)[4],
                              const VECTOR *st, int n_verts, const float vento_base[4], float tempo,
                              const qword_t *prefixo, int p);
int Mundo_ObjetoMover(int id, float x, float y, float z, float yaw);
int Mundo_ObjetoEsconder(int id, int esconder);
/* Tira um objeto posicionado (o lugar fica livre; DT-350: o item 3D da sala de espera). 1 = tirou. */
int Mundo_ObjetoTirar(int id);
/* F59 (08/12): quebra o objeto posicionado id: ele some do desenho e das caixas do jogador e vira PEDACOS_CACOS cacos na cor
 * média dele (pedacos.h), que caem, quicam e dormem no chão de onde ele estava; vidro = somem em 5 s. Devolve os cacos
 * (0 = não há ou já quebrado). ps2.quebrar(id [, vidro]). */
int Mundo_ObjetoQuebrar(int id, int vidro);
/* F60 (08/12): o membro do jogador (o osso e os que descem dele) sai: os triângulos somem (o skin do EE e o da VU1) e o
 * pedaço sai da junta (pedacos.h). osso < 0 volta o corpo inteiro. Devolve os triângulos escondidos. ps2.soltar_membro. */
int Mundo_JogadorMembro(Mundo *m, int osso);
/* O objeto posicionado id: o modelo, o lugar e o giro (0 = não existe). */
int Mundo_ObjetoInfo(int id, int *modelo, float *pos, float *yaw);
/* M7 (o porte do PS1, 08/11/2026): a dobradiça do objeto id no espaço do modelo, já com a escala (h = x, y, z): na ponta do
 * lado mais comprido da malha (lado < 0 a do começo, > 0 a do fim), no meio da grossura e na altura 0. 0 = não há. */
int Mundo_ObjetoDobradica(int id, int lado, float *h);
/* 1 = o jogo já posicionou objetos (o mundo de teste saiu). Mundo_ObjetosSoltar: sem nenhum posicionado, o mundo de
 * teste volta (quem pôs objetos só por um momento, como o item 3D da sala de espera, devolve o mundo como estava). */
int Mundo_ObjetosPosicionados(void);
void Mundo_ObjetosSoltar(void);
void Mundo_ObjetosLimpar(void);
/* HE2 etapa 2 (22/11): a troca de sala no modo sala do pacote (PS2_PACOTE_SALAS): os pedaços da sala de antes param de
 * ser desenhados, as texturas dos objetos dela saem da região da VRAM da sala (VRAM_SALA_KB) e os objetos saem da RAM
 * (Pacote_SalaComecar). Sem o modo sala, nada. */
void Mundo_SalaComecar(void);
/* Uma vez por sala montada no modo sala: os objetos lidos do disco, a RAM e a VRAM da sala (a linha PACOTESALA do
 * registro). 0 = nada a contar. */
int Mundo_SalaRelatorio(char *msg, int max);
/* As paredes (DT-112): uma caixa de colisão sem desenho, de a a b (os cantos em qualquer ordem). Devolve o número (0..) ou
 * -1 (cheio ou sem volume). Saem no Mundo_ObjetosLimpar (a troca de sala) ou no Mundo_ParedesLimpar. */
#define MUNDO_PAREDES 48
int Mundo_Parede(const float *a, const float *b);
void Mundo_ParedesLimpar(void);
/* O som atrás da parede (item 52b): 1 se o segmento de de até ate não corta nenhuma caixa de colisão do mundo (pela
 * octree; a caixa que contém uma das pontas não conta: o som de dentro do gerador sai dele). É a função do Som_Oclusor. */
int Mundo_Linha(const float *de, const float *ate);
float Mundo_LinhaSom(const float *de, const float *ate, int *out_paredes);
/* A distância até a 1ª caixa do mundo no raio (de + dir * t, t de 0 a max; dir unitária) e a normal da face batida; < 0 =
 * nada (a lanterna, 07/11). A caixa com a origem dentro não conta. */
float Mundo_Raio(const float *de, const float *dir, float max, float *normal);
/* RV1 (08/12/2026): o laser da mira, só com a câmera sobre o ombro (Camera_Ombro): a linha vermelha do cano (altura
 * metros acima dos pés) até onde a câmera aponta, parando no 1º colisor, até alcance metros (1 a 100). Mundo_LaserPonto
 * devolve a distância do cano ao ponto do último quadro (< 0 = o laser não saiu) e se ele está num colisor. */
void Mundo_Laser(int ligar, float alcance, float altura);
/* RV9: o filtro bilinear nas texturas dos objetos do mundo (ps2.textura_filtro); desligado é como sempre foi */
void Mundo_TexturaFiltro(int ligar);
/* RV9: desenhar ou não o personagem do jogador (ps2.jogador_mostrar) */
void Mundo_JogadorMostrar(int mostrar);
float Mundo_LaserPonto(float *ponto, int *bateu);
/* RV2 (08/12/2026): o laser para na 1ª hitbox de entidade viva antes da parede. Mundo_LaserEntidade devolve a entidade
 * em que ele parou no último quadro (-1 = nenhuma); Mundo_LaserTiro atira pela linha do laser: a entidade atingida leva
 * o dano x o multiplicador da hitbox (devolve a entidade e o nome da hitbox, ou -1 na parede, no nada ou sem o laser). */
int Mundo_LaserEntidade(void);
int Mundo_LaserTiro(int dano, const char **hitbox);
/*
 * TJ5c (28/11/2026): as linhas de depuração (a ideia do desenho de depuração do Tyra). Mundo_Linha3d põe uma linha de a
 * até b (no mundo) para o próximo quadro, por cima do 3D e sem o teste de Z; Mundo_Caixa3d põe as 12 arestas de uma
 * caixa. Mundo_DepurarCaixas(1) desenha todas as caixas de colisão do mundo a cada quadro (até o limite). As linhas são
 * recortadas atrás da câmera e na banda de guarda do GS. 0 = a lista encheu.
 */
#define MUNDO_LINHAS 512
int Mundo_Linha3d(const float *a, const float *b, int r, int g, int bl);
int Mundo_Caixa3d(const float *mn, const float *mx, int r, int g, int bl);
void Mundo_DepurarCaixas(int ligar);
/* O recorte de uma linha em coordenadas homogêneas (x, y, z, w de cada ponta): w acima de 0,01 e |x|, |y| até 1,9 w.
 * 0 = toda fora; senão, as pontas recortadas. */
int Mundo_RecortarLinha(float *a, float *b);
/* LINHA3DTEST: o recorte (a linha que passa atrás da câmera e a que sai da banda de guarda) e a lista cheia. 1 = OK. */
int Mundo_TesteLinhas(char *msg, int max);
/* OCLUSAOSOM: com uma parede de 4 x 3 m a 6 m da câmera, o som a 12 m atrás dela sai com 40% do volume do mesmo som a
 * 12 m à vista; o som dentro da caixa não é abafado; o custo de 1000 raios (os ciclos do EE) e o limite do quadro. 1 = certo. */
int Mundo_TesteOclusaoSom(Mundo *m, char *msg, int max);
/* PAREDETEST: a parede nas caixas e na octree, a recusa sem volume e o limpar (volta ao mundo de teste) */
int Mundo_TesteParedes(Mundo *m, char *msg, int max);
/* NEBLINACORTE: o que está inteiro além do fim da neblina sai do desenho (e o que cruza o fim fica); -1 no ps2gl */
int Mundo_TesteCorteNeblina(Mundo *m, char *msg, int max);
/* Refaz a montagem se algo mudou: 1 = refez, 0 = nada mudou, -1 = sem memória. */
int Mundo_ObjetosAtualizar(Mundo *m);
/* RV19: quantos pedaços e vértices a luz viva (luz_viva.h) pintou na última mudança dela e o tempo da pintura neste
 * quadro, em microssegundos. */
void Mundo_LuzVivaConta(int *pedacos, int *verts, int *passo, int *us);
int Mundo_ObjetosFaltaram(void);
/* 1 = o jogo posicionou algum objeto ou parede (o chão de xadrez e o cubo do mundo de teste somem; DT-223) */
int Mundo_ObjetosPostos(void);
/* HE18: a mira da primeira pessoa: um passo da velocidade atrás do pedido (a aceleração e a inércia) */
float Mundo_MiraPasso(float vel, float pedido);
/* HE14: quantos objetos estão postos na sala agora (os ps2.objeto e os do cena.json) */
int Mundo_ObjetosContar(void);
/* A oclusão de ambiente (item 52a, modelos_ia.h): multiplica as cores pelos fatores das corridas (devolve os vértices
 * escurecidos); acha o objeto na tabela (a sala, o modelo, os vértices e o lugar com folga de 1 cm) ou 0; e, depois de
 * montar uma sala nova, o resumo dela uma vez (1 = tem o que anunciar). */
int Mundo_OclusaoNova(const char **sala, int *objetos, int *com, int *vertices);
/* A oclusão do terreno (DT-200, terreno_ia.h): as corridas viram os fatores da grade (R, G, B por vértice, 128 nos
 * neutros; devolve os com fator); e, depois de uma troca que pôs (ou tirou) a versão de uma sala no terreno, o
 * autoteste OCLUSAOTERRENO uma vez: 1 = a cor do vértice mais escuro é a do PC, 2 = não é, 0 = nada novo. */
int Mundo_OclusaoTerrenoNova(char *msg, int max);
/* MJ6: depois de montar uma sala nova em que a luz assada veio pronta do PC (Ps2OclusaoIa.luz), o autoteste LUZPC uma
 * vez: refaz a conta do LuzAssada_Pintar nesses objetos e compara com a cor do PC (1 = a mesma a até 1/128, 2 = não,
 * 0 = nada novo); a mensagem diz quantos objetos vieram do PC e o tempo da cópia contra o da pintura. Só fora da entrega. */
int Mundo_LuzPcNova(const Mundo *m, char *msg, int max);
/* O robô de QA (item 52a): o jogador agora contra as caixas da sala, com o passo desde (x0, z0): bits 1 = atravessou uma
 * caixa, 2 = está dentro de uma, 4 = caiu do mapa (1 m abaixo do chão); as entidades vivas (total) e quantas estão num
 * lugar ruim (dentro de uma caixa ou abaixo do chão); ROBOTEST: o detector numa parede de teste. */
int Mundo_RoboConferir(const Mundo *m, float x0, float z0);
int Mundo_RoboEntidades(const Mundo *m, int *total);
int Mundo_TesteRobo(char *msg, int max);
/* OCLUSAOTEST: as corridas (neutros, escuro, rebote vermelho), as mesmas corridas na grade do terreno (DT-200), o achar
 * (1 cm sim, 5 cm não, outra sala não) e, lido da tela, o cinza escurecido pelo fator na proporção certa */
int Mundo_TesteOclusao(framebuffer_t *frame, zbuffer_t *z, char *msg, int max);
/* Os atores animados desenhados no último quadro (item 49f): pela VU1 e pelo EE (o skin no EE e o recorte, ou o ps2gl). */
void Mundo_AtoresDesenhados(int *vu1, int *ee);
/* As paletas por faixa (item 53f, o editor de personagem): a do jogador (0 = a base; 1 = certo, 0 = não tem essa), quantas
 * o jogador e o ator do tipo t têm na VRAM (0 = só a de sempre) e quantos atores foram desenhados com uma variação no
 * último quadro. A troca é só da CLUT: a textura e a malha são as mesmas. */
int Mundo_PaletaJogador(int k);
int Mundo_PaletasJogador(void);
int Mundo_PaletasAtor(int t);
/* O IK dos pés dos atores no último quadro desenhado (DT-164): quantos atores passaram pelo IK e o tempo do EE (us). */
void Mundo_AtoresIK(int *atores, int *us);
/* FR1 (20/11/2026): a média por quadro do tempo do EE (us) em cada parte do mar desde a última leitura (a textura, as
 * ondas, o Fresnel, os vértices, a beira); devolve quantos quadros (0 = sem mar). Só no desenho VU1 e EE. */
int Mundo_MarTempos(int us[5]);
int Mundo_AtoresComPaleta(void);
/* PALETATELA (item 53f): a textura do jogador (ou do 1º ator com paletas) desenhada com a paleta 0 e com a 1; cada pixel
 * lido tem de ser a mesma entrada nas duas paletas, a variação muda os pixels das faixas trocadas e só eles. -1 = SKIP. */
int Mundo_TestePaletaTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max);
/* CABELOTELA (DT-230): as pontas recortadas pelo alfa na textura do jogador, lidas da tela (-1 = o jogador não tem). */
int Mundo_TesteCabeloTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max);
/* (ps2gl) os vértices dos atores de um quadro */
#define MUNDO_ATORES_GL 20000
/* OBJETOTEST: 2 cópias do 1º modelo (uma girada e dobrada) no lugar certo, com a mesma textura, a colisão de uma só,
 * esconder, mover, limpar e a volta à fila do mundo de teste. 1 = certo, -1 = sem objetos. */
int Mundo_TesteObjetos(Mundo *m, char *msg, int max);
/* Quantas texturas de objetos sobem pelo anel (anel.h: não couberam na VRAM; só no desenho pela VU1). */
int Mundo_TexturasNoAnel(void);
/* HE2: quantas texturas de objetos não subiram porque são iguais à de um objeto anterior (o mesmo material em células) */
int Mundo_TexturasRepetidas(void);
/* RECORTETELA (desenho pela VU1): um chão que cruza o plano próximo desenhado pelo recorte do EE e pelo da VU1 (item 24),
 * lidos da tela: a mesma cobertura. 1 = certo, 0 = errado, -1 = não se aplica. */
int Mundo_TesteRecorteTela(Mundo *m, framebuffer_t *frame, zbuffer_t *z, char *msg, int max);
/* RWTELA (fora do ps2gl): o cubo do RWTEST (rw.h, o modelo id) desenhado pelo mesmo caminho do jogo (a VU1 ou o recorte
 * do EE) e lido da tela. 1 = certo. */
int Mundo_TesteRwTela(framebuffer_t *frame, zbuffer_t *z, int id, char *msg, int max);
/* RWTXDTELA (fora do ps2gl): o quadrado do RWTXDTEST com a textura do .txd, desenhado e lido da tela: o xadrez. */
int Mundo_TesteRwTxdTela(framebuffer_t *frame, zbuffer_t *z, int id, char *msg, int max);
/* RWINSTTEST e RWALFATEST (fora do ps2gl): as 9 cópias do cubo e a textura com metade transparente, lidas da tela. */
int Mundo_TesteRwInst(framebuffer_t *frame, zbuffer_t *z, int id, char *msg, int max);
int Mundo_TesteRwAlfa(framebuffer_t *frame, zbuffer_t *z, int id, char *msg, int max);
/* A mira (8.3): o jogo pede (ps2.mira) e a engine lê o Z do centro da tela ao fim de cada quadro enquanto pedirem (até
 * 60 quadros depois do último pedido). Mundo_Mira devolve a distância do último quadro lido (-1 = o fundo ou ainda
 * nada) e marca o pedido; Mundo_LerMira é chamada pelo laço com o quadro acabado. */
float Mundo_Mira(Mundo *m);
void Mundo_LerMira(Mundo *m, const framebuffer_t *frame, const zbuffer_t *z);
/* DT-300: os quadros em que o jogador e os atores cruzaram a borda e foram cortados pela entrada do skin com o recorte da
 * VU1 (o "skinNaBorda": "vu1"), e os vértices do último de cada um. */
void Mundo_SkinRecorte(int *jogador, int *jog_verts, int *atores, int *at_verts);
/* ANELTEST (desenho pela VU1): 3 texturas por um anel de 2 espaços, desenhadas e lidas da tela, cada quadrado com a cor
 * dele. 1 = certo, 0 = errado, -1 = não se aplica. */
int Mundo_TesteAnel(framebuffer_t *frame, zbuffer_t *z, char *msg, int max);
/* TRANSPTEST (HE4): a paleta diz opaca, recorte ou mistura; na VU1, o azul de alfa 0x40 misturado sobre o vermelho e o
 * verde de alfa 0 recortado (o vermelho fica). 1 = OK, -1 = só a paleta (fora da VU1), 0 = errado. */
int Mundo_TesteTransparencia(framebuffer_t *frame, zbuffer_t *z, char *msg, int max);
/* Os lotes prontos do PACOTE.BIN (item 8): os objetos que vão por eles (conferidos ao carregar) e os recusados (a luz
 * assada mudou a cor, a textura não subiu...). LOTEPRONTO: o 1º objeto com lotes prontos desenhado pela VU1 duas vezes,
 * pelos lotes prontos (os vértices do modelo pela matriz do pedaço) e pelos vetores montados ao carregar, lado a lado:
 * as duas imagens iguais. 1 = certo; -1 = nenhum objeto com lotes prontos. (Só no desenho pela VU1.) */
int Mundo_LotesProntos(int *recusados);
int Mundo_TesteLotePronto(framebuffer_t *frame, zbuffer_t *z, char *msg, int max);
/* A recarga de uma textura pela rede (DT-103; o host:texN.bin do ps1cli ps2 recarregar --textura): o arquivo "PS2T" com
 * a ordem do objeto, o lado, os bits, os índices e a paleta; sobe por cima da área da textura do objeto (o mesmo lado e os
 * mesmos bits; não as que vão pelo anel). 1 = trocada. (Fora do ps2gl.) */
int Mundo_RecarregarTextura(const unsigned char *dados, int n, char *msg, int max);
/* RECARGATEX: a textura do 1º objeto com textura na VRAM recarregada (do host:texN.bin com host = 1 e o arquivo presente;
 * senão, feita aqui com a paleta invertida), a paleta lida de volta da VRAM igual à do arquivo, um arquivo de outro lado
 * recusado e a original de volta. 2 = certo com o arquivo do host; 1 = certo sem ele; 0 = errado; -1 = nada a testar. */
int Mundo_TesteRecargaTextura(int host, char *msg, int max);
/* REFLEXOTELA (desenho pela VU1): um quadrado cinza e o reflexo dele por cima, lidos da tela. 1 = certo, 0 = errado,
 * -1 = não se aplica (msg diz por quê). */
int Mundo_TesteReflexoTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max);
/* F54: o 2º passe do lightmap lido da tela (LUZMAPATEST). 1 = certo; -1 = sem a VU1 */
int Mundo_TesteLuzMapa(framebuffer_t *frame, zbuffer_t *z, char *msg, int max);
/* Lê um retângulo da tela (da VRAM) em RGBA de 32 bits (R nos bits de baixo), nas duas telas: a de 32 bits como está; a
 * de 16 (PS2_TELA16), cada canal de 5 bits esticado para 8 (c << 3 | c >> 2). dst tem de caber w x h x 4 bytes. */
void Tela_Ler(const framebuffer_t *frame, u32 *dst, int x, int y, int w, int h);
/* (o ps2_screenshot do libdebug só lê certo a partir de x = 0: leia faixas da largura da tela, ou o canto 16x16 em 0,0) */
/* Põe (ou troca) a linha de texto i do HUD: canto de cima à esquerda em (x, y) da tela, cor r,g,b (128 = a da fonte).
 * Texto vazio ou NULL apaga a linha. */
void Mundo_Texto(Mundo *m, int i, int x, int y, const char *texto, int r, int g, int b);
/* Os qwords que o pacote de um quadro pode precisar (3D, objetos com textura e o texto). */
/* o recorte pode até dobrar os vértices (um triângulo cortado vira 2 ou mais) */
#define MUNDO_SAIDA_SEM (2 * (MUNDO_VERTS + PERS_MAX_VERTS + TERR_MAX_VERTS) + 2 * MODELOS_MAX_VERTS) /* sem textura: 1 qword por vértice */
#define MUNDO_SAIDA_COM (2 * (MODELOS_MAX_VERTS + PERS_MAX_VERTS))                /* com textura: 1,5 qword por vértice */
/* a parte fixa: os cabeçalhos de cada objeto, o texto, as partículas pelo EE (6 qwords cada, PART_MAX), a profundidade de
 * campo pelo Z (os 560 sprites, DT-102), o inspetor de VRAM, o diálogo e os sprites (SPR_MAX x (13 + o prefixo de 4)) */
#include "telafx.h" /* TELAFX_QWORDS: os efeitos de tela (07/11) na parte fixa */
#include "depurar.h" /* DEP_QWORDS: o menu de depuração (M13) */
#define MUNDO_QWORDS_FIXO (TELAFX_QWORDS + 64 + MODELOS_MAX * 16 + MUNDO_TEXTOS * (2 * TEXTO_QWORDS(MUNDO_TEXTO_MAX) + 6 * 16) /* PM6: o bloco com sombra */ + 6 * 512 + 8 + 1600 + 1300 + \
                           6 * TEXTO_QWORDS(80) + 20 * TEXTO_QWORDS(64) + 24 + 64 * 17 + 4 + 32 * 16 + 8 + 64 + DEP_QWORDS + \
                           8 /* P25: o prefixo, as GIFTAGs e a volta da água pelo EE (EmitirAguaEE) */ + \
                           MUNDO_LINHAS * 4 + 8 /* TJ5c: as linhas de depuração */ + 40 /* N25: a névoa */ + \
                           24 /* N3: os cabeçalhos do céu vivo (os vértices dele vão pelo orçamento do recorte) */)
/* o pior caso de todos os limites (~5,3 MB): o tamanho do pacote quando o projeto não diz o dele */
#define MUNDO_QWORDS (MUNDO_SAIDA_SEM + 2 * MUNDO_SAIDA_COM + MUNDO_QWORDS_FIXO)
/* O pacote do quadro pelo uso do projeto (DT-143): o "pacoteKb" do ps2projeto.json (o PACOTE_KB do make) dá o tamanho
 * dos 2 pacotes; sem ele, MUNDO_QWORDS. Mundo_TamanhoPacote diz ao mundo quantos qwords o pacote tem: o que passa da
 * parte fixa vira o orçamento dos vértices do recorte em cada quadro (recorte.h), e o triângulo que não cabe fica de
 * fora em vez de passar do fim do pacote. */
void Mundo_TamanhoPacote(int qwords);
/* O mínimo do pacote pelos personagens com esqueleto (DT-143): o jogador uma vez e 'copias' de cada tipo de ator do projeto
 * (o "personagensNaTela" do ps2projeto.json: um jogo de luta com 4 lutadores do mesmo corpo põe 4), todos inteiros pelo
 * recorte do EE (2 qwords por vértice com textura, e o recorte pode dobrar), mais a parte fixa. tipos e verts: o que entrou
 * na conta. O main.c não deixa o pacote do "pacoteKb" ficar abaixo disto. */
int Mundo_PacoteMinimoPersonagens(const Mundo *m, int copias, int *tipos, int *verts);

#endif
