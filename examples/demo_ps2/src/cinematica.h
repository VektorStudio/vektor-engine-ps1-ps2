/*
 * As cenas cinematográficas (item 49h): uma linha do tempo de marcas, em segundos, tocada pelo jogo:
 *   - CIN_CAMERA: a câmera em (x, y, z) olhando para (ax, ay, az); entre duas marcas ela desliza (suave no começo e no
 *     fim); depois da última, fica parada; antes da primeira, é a câmera do jogo;
 *   - CIN_FALA: a legenda "quem: texto" por tantos segundos e, se tiver, a voz do disco (voz.c, o caminho do .VAG);
 *   - CIN_ANDAR: a entidade n vai até (x, z) em tantos segundos (a reta, virada para onde vai, no estado de andar: o
 *     ator anima o clipe de andar) e para (o estado parado);
 *   - CIN_ESTADO: o estado da entidade n (parado, andar, atacar, dano, morto: o clipe do ator vem junto);
 *   - CIN_ESCURO: a tela escurece (ou clareia) até o alfa dado (0 a 128) em tantos segundos;
 *   - CIN_MUSICA: o volume da música na cena (0 a 100, vezes o das opções; volta a 100 no fim) e, com o nome de uma
 *     faixa (texto), a troca para ela com 1 s de fade (item 49i);
 *   - CIN_FIM: a cena acaba (sem ela, acaba quando a última marca termina);
 *   - CIN_FILME: o filme da aba Filme 3D (item 54d, filme3d.h) com o nome no texto e a âncora x, z e os graus: o
 *     jogador vai para a âncora e toca o filme (o corpo, o rosto, a câmera e o áudio); o Start para o filme;
 *   - CIN_FLASH: o flash da pista do Filme 3D (item 57): a tela fica branca no alfa dado (0 a 128) e volta ao normal em
 *     linha reta em tantos segundos (a camada 2D número 28); com o Start, o flash que passou não aparece.
 * O tempo é o da TV NTSC: cada quadro da cena é 1/59,94 s (1001/60000), não 1/60 (a cena e o som não escorregam).
 * Enquanto ela toca, o jogador não anda (os botões não vão para o jogo), as entidades seguem o roteiro (sem a máquina de
 * estados, Ent_Roteiro), as faixas pretas de cinema aparecem (a camada 2D, números 30 e 31; o escuro no 29) e o Start
 * pula para o fim: o que faltava vale na hora (os estados, a música, o escuro no alfa final, quem andava já no ponto).
 * No fim, a câmera volta à do jogo, as faixas somem (o escuro fica se acabou escuro: o jogo apaga com
 * ps2.camada2d_apagar(29) depois de trocar de sala) e o Lua recebe cinematica_fim(nome).
 * No Lua: ps2.cinematica(nome, { {t = 0, filme = {"nome", x, z, graus}}, {t = 0, camera = {x, y, z, ax, ay, az}}, {t = 1, fala = {"Velho", "Cuidado.", 3,
 * "VOZ/F1.VAG"}}, {t = 1, andar = {n, x, z, 2}}, {t = 3, estado = {n, "atacar"}}, {t = 4, escuro = {128, 1}},
 * {t = 4, musica = 30}, {t = 4, musica = {"chefe", 100}}, {t = 4.5, flash = {128, 0.25}}, {t = 5, fim = true} }), ps2.cinematica_tocando() e
 * ps2.cinematica_pular().
 */
#ifndef PS2_CINEMATICA_H
#define PS2_CINEMATICA_H

#define CIN_MARCAS 64
#define CIN_TEXTO 96
#define CIN_ANDANDO 8
#define CIN_FAIXA_ALTURA 56 /* pixels de cada faixa preta (na tela de 640x448) */
#define CIN_C2D_FLASH 28
#define CIN_C2D_ESCURO 29
#define CIN_C2D_FAIXA1 30
#define CIN_C2D_FAIXA2 31

enum { CIN_CAMERA, CIN_FALA, CIN_ANDAR, CIN_ESTADO, CIN_ESCURO, CIN_MUSICA, CIN_FIM, CIN_FILME, CIN_FLASH };

typedef struct {
    float t;
    int tipo;
    /* câmera: x, y, z, ax, ay, az; fala: segundos; andar: entidade, x, z, segundos; estado: entidade, estado;
     * escuro: alfa, segundos; música: volume; filme: x, z, graus; flash: alfa, segundos */
    float v[6];
    char texto[CIN_TEXTO]; /* fala: "quem: texto"; música: o nome da faixa (vazio = só o volume); filme: o nome */
    char voz[40];          /* fala: o caminho do .VAG no disco (vazio = sem voz) */
} CinMarca;

/* Começa uma cena nova (para a que tocava, sem o fim); as marcas vêm depois, em qualquer ordem. */
void Cin_Nova(const char *nome);
/* Uma marca. 0 = cheio ou tipo errado. */
int Cin_Marca(const CinMarca *m);
/* Toca a cena montada (as marcas do tempo 0 valem já). 0 = sem marcas. */
int Cin_Tocar(void);
/* Um quadro (um VSync, 1/59,94 s): pular = 1 no quadro em que o Start foi apertado. Devolve 1 enquanto toca. */
int Cin_Quadro(int pular);
/* A câmera da cena neste quadro (a posição e a rotação pitch, yaw, 0 do create_world_view). 0 = a do jogo. */
int Cin_Camera(float *pos, float *rot);
/* P37: a curva Catmull-Rom de um número entre p1 e p2 (t de 0 a 1); a marca de câmera com o texto "curva" (o Lua:
 * camera = {x, y, z, ax, ay, az, "curva"}) vai até a próxima por ela, com a de antes e a de depois */
float Cin_Curva(float p0, float p1, float p2, float p3, float t);
int Cin_Tocando(void);
const char *Cin_Nome(void);
/* As marcas que já valeram na cena de agora (o teste confere que cada uma vale uma vez). */
int Cin_Disparadas(void);
/* 1 no quadro em que a cena acabou (o main chama o cinematica_fim do Lua); zera ao ler. */
int Cin_Acabou(void);
/* CINEMATEST: uma cena de teste com 2 câmeras, uma fala, uma entidade andando, o estado, o escuro e o fim: a câmera no
 * meio do caminho (o deslize suave), a entidade no meio e depois no ponto, a legenda, o estado na hora certa, o escuro, o
 * fim avisado; e de novo com o Start logo no começo: tudo do fim valendo na hora. 1 = certo. */
int Cin_Teste(char *msg, int max);

#endif
