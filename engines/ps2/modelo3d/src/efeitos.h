/*
 * Os efeitos de tela do GS (item 15 da fila do documento mestre, seção 5).
 * - Bloom (5.1): a tela do quadro vira textura (o GS lê a própria tela) e é reduzida a 160x112 com o filtro bilinear;
 *   depois a imagem pequena volta esticada por cima da tela inteira (bilinear de novo: borrada) com a mistura aditiva
 *   Cd + Cs * força / 128. O claro "vaza" para os lados. Desligado por padrão (muda a aparência); no Lua,
 *   ps2.bloom(força de 0 a 128).
 * - Neblina pelo Z (5.2): 8 camadas de tela cheia, cada uma numa distância entre o começo e o fim da neblina (o Z dela
 *   pela mesma projeção do jogo), desenhadas com o teste de Z do GS (a camada só pinta onde a cena está mais longe que
 *   ela) e sem gravar o Z; a camada i mistura 1/(N - i + 1) da cor da neblina, e a soma dá a neblina linear pela
 *   distância, pixel a pixel. O fundo vazio (o Z zerado) fica com a cor cheia. Desligada por padrão; no Lua,
 *   ps2.neblina(comeco, fim, r, g, b) e ps2.neblina_desligar().
 * - Profundidade de campo pelo Z (5.2, item 43a): a tela vai para a imagem pequena do bloom (borrada) e volta em 8
 *   camadas pelo Z, como a neblina: nítido antes do foco, borrado aos poucos até o fim. Sem ler o Z como textura.
 *   Desligada por padrão; no Lua, ps2.profundidade(foco, fim) e ps2.profundidade_desligar().
 * Não no ps2gl (ele cuida do GS).
 */
#ifndef PS2_EFEITOS_H
#define PS2_EFEITOS_H

#include <tamtypes.h>
#include <draw.h>

#define EFEITOS_BLOOM_L 160
#define EFEITOS_BLOOM_A 112

/*
 * N25 (28/11/2026): a névoa que anda (a versão própria do PS2 da "neblina em imagem" do PS1, item 61): até
 * EFEITOS_NEVOA_CAMADAS camadas de tela inteira com uma textura de ruído que emenda (64 x 64, gerada no boot),
 * misturadas pelo alfa por cima do 3D e da neblina pelo Z, sem gravar o Z; cada camada de trás para a frente é maior,
 * anda mais rápido com o vento e pesa 0,7 da de trás. No Lua, ps2.nevoa(camadas, r, g, b, alfa, vento_u, vento_v) e
 * ps2.nevoa(0) para desligar. O vento em texels por segundo.
 */
#define EFEITOS_NEVOA_CAMADAS 3
void Efeitos_Nevoa(int camadas, int r, int g, int b, int alfa, float vento_u, float vento_v);
int Efeitos_NevoaCamadas(void);
/* N3: o endereço na VRAM da textura do ruído que emenda (o alfa nos fiapos; as nuvens do céu usam a mesma) e o lado
 * dela; -1 = não subiu */
int Efeitos_TexturaNevoa(int *lado);
qword_t *Efeitos_DesenharNevoa(qword_t *q, const framebuffer_t *tela, const zbuffer_t *z);
/* NEVOATEST: a textura varia e emenda nas bordas; na tela, 2 camadas brancas sobre o preto dão fiapos (o claro e o
 * escuro na mesma linha) e mudam depois de 1 s de vento. 1 = certo. */
int Efeitos_TesteNevoa(const framebuffer_t *tela, const zbuffer_t *z, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int), char *msg, int max);

/* Reserva a imagem pequena do bloom na VRAM (depois das texturas). 1 = coube. */
int Efeitos_Iniciar(const framebuffer_t *tela);
/* A força do bloom (0 = desligado, até 128). */
void Efeitos_Bloom(int forca);
/* P35: o limiar do bloom (0..254): só o que passa deste brilho acende, e o ganho volta na soma; 0 = a imagem inteira
 * (o bloom de antes, idêntico). Lua: ps2.bloom(forca [, limiar]). */
void Efeitos_BloomLimiar(int limiar);
/* Acrescenta as duas passadas do bloom no pacote (A+D, depois do desenho 3D e antes do texto), se estiver ligado e a
 * imagem pequena coube; tela = a tela que está sendo desenhada. Devolve o fim do pacote. */
qword_t *Efeitos_DesenharBloom(qword_t *q, const framebuffer_t *tela, const zbuffer_t *z);
/* A pausa (item 28e, pausa.h): guarda a tela que está sendo desenhada na imagem pequena do bloom (a média do bilinear)
 * e, nos quadros de pausa, a desenha esticada na tela inteira (desfocada), vezes escuro/128. O Z não é gravado nem
 * testado. Sem a imagem pequena na VRAM, não acrescenta nada (e Efeitos_TemPausa devolve 0). */
qword_t *Efeitos_CapturarPausa(qword_t *q, const framebuffer_t *tela, const zbuffer_t *z);
qword_t *Efeitos_FundoPausa(qword_t *q, const framebuffer_t *tela, const zbuffer_t *z, int escuro);
int Efeitos_TemPausa(void);
#define EFEITOS_NEBLINA_CAMADAS 8

/* A neblina: liga (de comeco a fim metros da câmera, a cor de 0 a 255) ou desliga (fim <= comeco). */
void Efeitos_Neblina(float comeco, float fim, int r, int g, int b);
/* AQ12: debaixo d'água (1) a neblina vira a da água funda (perto, verde-azulada escura), guardando a do jogo; 0 devolve a
 * do jogo (a que o jogo trocar enquanto isso fica guardada). */
void Efeitos_NeblinaAgua(int ligar);
/* AQ12: a luz que atravessa as ondas: a cor da água de baixo vezes k (1 = a de base); só debaixo d'água */
void Efeitos_NeblinaAguaLuz(float k);
/* O w (o da projeção, que cresce com a profundidade) do fim da neblina, pela matriz vista -> tela; 0 = sem neblina. Além
 * dele a última camada mistura 100%: o que estiver inteiro lá sai só com a cor da neblina (o mundo não desenha). */
float Efeitos_NeblinaFimW(const float *vs);
/* Acrescenta as camadas da neblina no pacote (A+D, depois do 3D e antes do bloom), se estiver ligada. */
qword_t *Efeitos_DesenharNeblina(qword_t *q, const framebuffer_t *tela, const zbuffer_t *z, const float *vs);
/* A profundidade do centro da tela (item 18 da fila, 8.3: o "depth picking"): lê do zbuffer, pela transferência do GS
 * para a RAM (local-to-host, o ps2_screenshot do ps2sdk), uma linha inteira (só certo a partir de x = 0) e devolve o Z
 * do pixel (x, y). 1 = leu. Só com o zbuffer de 32 bits (PSMZ32): no de 16 (PS2_TELA16) devolve 0 (DT-104). Tem de ser
 * chamado com o GS parado (o quadro acabado) e antes do próximo limpar o zbuffer. */
int Efeitos_LerZ(const zbuffer_t *z, int largura, int x, int y, u32 *valor);
/* O contrário do Efeitos_ZDaDistancia: a distância (metros na frente da câmera) de um Z; -1 = o fundo (Z zerado). */
float Efeitos_DistanciaDoZ(const float *vs, u32 z);
/* MIRATEST: um retângulo no centro da tela com o Z de 7,5 m e o fundo zerado, lidos de volta pelo zbuffer: 7,5 m e
 * "fundo". 1 = certo, -1 = não se aplica (o zbuffer de 16 bits). */
int Efeitos_TesteMira(const framebuffer_t *tela, const zbuffer_t *z, const float *vs, char *msg, int max);
/* NEBLINATEST: um retângulo a 2 m e outro a 40 m (com o Z de verdade) e o fundo vazio, a neblina de 5 a 30 m por cima,
 * lidos da tela: o perto quase igual, o longe e o fundo com a cor da neblina. 1 = certo. */
int Efeitos_TesteNeblina(const framebuffer_t *tela, const zbuffer_t *z, const float *vs, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int),
                         char *msg, int max);
/* BLOOMTEST: um quadrado branco num fundo preto, o bloom por cima, lido da tela: o branco continua, o claro vaza alguns
 * pixels para fora e o fundo longe continua preto. Com o limiar 180 (P35), um quadrado cinza 50% ao lado não brilha
 * (nada vaza dele) e o branco brilha. 1 = certo. */
int Efeitos_TesteBloom(const framebuffer_t *tela, const zbuffer_t *z, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int), char *msg, int max);
/* A profundidade de campo: liga (nítido até foco metros, todo borrado a partir de fim) ou desliga (fim <= foco). */
void Efeitos_Profundidade(float foco, float fim);
/* Acrescenta a profundidade de campo no pacote (A+D, depois do 3D e antes da neblina), se estiver ligada. */
qword_t *Efeitos_DesenharProfundidade(qword_t *q, const framebuffer_t *tela, const zbuffer_t *z, const float *vs);
/* O jeito da profundidade de campo (DT-102): 0 = as camadas pelo teste de Z (o padrão); 1 = o Z lido como textura (o
 * PSMT8H do zbuffer pela paleta dá o quanto borrar no alfa da tela, com o UV trocado pelo arranjo dos blocos do PSMZ32,
 * GS User's Manual 8.3.1; 2 passadas em vez de 8 e um degrau por valor do byte de cima do Z). Só na tela de 32 bits.
 * Devolve o jeito que ficou. */
int Efeitos_ProfundidadeModo(int modo);
/* DOFZ: 3 blocos com listras (2, 12 e 40 m), a profundidade de campo pelo Z por cima: o alfa de cada pixel igual ao da
 * paleta para o Z dele, as listras de perto nítidas, as do meio no meio e as de longe borradas. 1 = certo; -1 = não se
 * aplica (a tela de 16 bits). */
int Efeitos_TesteProfundidadeZ(const framebuffer_t *tela, const zbuffer_t *z, const float *vs, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int),
                               char *msg, int max);
/* DOFTESTE: listras finas a 2 m e a 40 m, o foco de 5 a 30 m por cima, lidas da tela: as de perto continuam com o
 * contraste alto e as de longe borradas. 1 = certo. */
int Efeitos_TesteProfundidade(const framebuffer_t *tela, const zbuffer_t *z, const float *vs, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int),
                              char *msg, int max);

#endif
