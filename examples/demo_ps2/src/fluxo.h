/*
 * A estrutura do jogo (item 25 da fila do documento mestre, o grupo A do blueprint): a máquina de estados da tela de
 * título ("aperte Start"), do menu (Começar, Continuar, Opções), das opções e do carregamento com a barra, até o jogo.
 * Ligada pelo make (MENU=sim, o "menu": true do ps2projeto.json); sem ela o jogo começa direto, como antes.
 * Este módulo só tem a lógica (os botões entram, o estado e os textos saem): o main.c aplica as opções (o volume, a
 * vibração, a tela larga, a posição da tela), lê e grava o cartão e chama o Lua (novo_jogo() ou continuar(dados)).
 * O logo (o vídeo de abertura) já vem antes, pela intro do projeto.
 */
#ifndef PS2_FLUXO_H
#define PS2_FLUXO_H

#include <tamtypes.h>

/* FLUXO_ONLINE (item 50d): o lobby do jogo online (lobby.c) no lugar do menu; só com o online (Fluxo.online) */
enum { FLUXO_TITULO, FLUXO_MENU, FLUXO_OPCOES, FLUXO_CARREGANDO, FLUXO_JOGO, FLUXO_ONLINE };
enum { FLUXO_NADA, FLUXO_COMECAR, FLUXO_CONTINUAR, FLUXO_PARTIDA_ONLINE };

typedef struct {
    int musica, efeitos;   /* 0..100 */
    int vibracao;          /* 0 / 1 */
    int tela_larga;        /* 0 = a da BIOS, 1 = 16:9, 2 = 4:3 */
    int tela_x, tela_y;    /* o deslocamento da imagem na TV, em pixels (de -32 a 32) */
    /* 07/11 (o porte das opções do PS1): o cartão com as opções antigas (menor) não é lido e as padrão valem */
    int brilho;            /* de -5 a 5 (telafx.c: -1 a 1) */
    int dificuldade;       /* 0 fácil, 1 normal, 2 difícil (o jogo lê pelo ps2.opcoes) */
    int legendas;          /* 0 / 1 (o jogo lê pelo ps2.opcoes) */
    /* 09/11 (o resto do M10): o cartão com as opções de antes (menor) não é lido e as padrão valem */
    int idioma;            /* 0 = português; 1..7 = os registrados pelo ps2.idioma_tabela (idioma.c) */
    int mono;              /* 0 / 1: o som 3D e o ambiente no meio, a música e a voz com os dois lados somados */
    int texto;             /* a velocidade do texto dos diálogos: 0 lenta (metade), 1 normal, 2 rápida (o dobro) */
    int mira_auto;         /* 0 / 1 (o jogo lê pelo ps2.opcoes: quem mira é o script) */
    int botoes;            /* 0 = o X confirma; 1 = a bola confirma (troca X e bola no controle.c) */
    int pausa_solto;       /* 0 / 1: o controle solto abre a pausa */
    /* 17/11 (o teste no console do usuário): o cartão com as opções de antes (menor) não é lido e as padrão valem */
    int video;             /* 0 = TV de tubo (480i entrelaçado, NTSC); 1 = TV moderna (480p, só pelo cabo componente) */
    /* 21/11 (ED1, ED2): o cartão com as opções de antes (menor) não é lido e as padrão valem */
    int voz;               /* 0..100: o volume das falas */
    int cam_inverter;      /* 0 / 1: o giro da câmera ao contrário */
    int cam_sens;          /* 1..10: a velocidade do giro da câmera (5 = a de antes) */
} FluxoOpcoes;

typedef struct {
    int estado, item;
    int tem_save;          /* 1 = o cartão tem um jogo salvo (o Continuar aparece) */
    int pediu;             /* FLUXO_COMECAR ou FLUXO_CONTINUAR, no carregamento */
    int progresso;         /* 0..100, a barra do carregamento (quem carrega é que conta) */
    int quadros;           /* no estado atual */
    int opcoes_mudaram;    /* 1 = aplicar as opções (o main.c zera) */
    int salvar_opcoes;     /* 1 = gravar as opções no cartão (ao sair das opções) */
    u32 antes;             /* os botões do quadro anterior */
    FluxoOpcoes op;
    int online;            /* 1 = o jogo tem o online (o "JOGAR ONLINE" aparece no menu) */
    /* a troca para o 480p em teste: os quadros que faltam para voltar sozinho ao 480i (a TV de tubo com o cabo comum
     * fica preta no 480p); o X confirma. Sair das opções sem confirmar também volta. */
    int video_teste;
} Fluxo;

#define FLUXO_VIDEO_TESTE 600 /* 10 s a 60 quadros */

void Fluxo_Opcoes_Padrao(FluxoOpcoes *op);
void Fluxo_Iniciar(Fluxo *f, int tem_save, const FluxoOpcoes *op);
/* Um quadro com os botões segurados agora; devolve o estado. */
int Fluxo_Quadro(Fluxo *f, u32 botoes);
/* O carregamento acabou: vai para o jogo. */
void Fluxo_Pronto(Fluxo *f);
/* O lobby fechou (volta ao menu, no JOGAR ONLINE) ou a partida online começou (o carregamento, pediu = FLUXO_PARTIDA_ONLINE). */
void Fluxo_OnlineVoltou(Fluxo *f);
void Fluxo_OnlineComecou(Fluxo *f);
const char *Fluxo_Nome(int estado);
/* A linha i (0..7) dos textos da tela neste estado: devolve 0 se não tem; senão o texto e o lugar e a cor dele. */
int Fluxo_Linha(const Fluxo *f, int i, char *texto, int max, int *x, int *y, int *r, int *g, int *b);
/* FLUXOTEST: um roteiro de botões pela lógica (o título, o Continuar sem save pulado, as opções mudadas e de volta, o
 * Começar, o carregamento e o jogo; e com save, o Continuar). 1 = certo. */
int Fluxo_Teste(char *msg, int max);
/* Os botões do roteiro de teste do quadro (MENU_TESTE=sim: o gate passa pelo menu sem ninguém no controle). */
u32 Fluxo_RoteiroTeste(int quadro);

#endif
