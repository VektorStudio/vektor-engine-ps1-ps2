/*
 * O lobby do jogo online (item 50d): a lógica das telas, como o fluxo.c (os botões entram; os textos, os pacotes e o
 * estado saem). Quem desenha, liga a rede e grava o cartão é o main.c; o transporte (mandar e receber os 32 bytes) vem
 * de fora, para o teste (LOBBYTEST) rodar com um servidor de mentira, sem a placa de rede.
 *
 * As telas:
 *   REDE      a configuração (o REDE.CFG): DHCP sim/não, o IP fixo (com a máscara, o roteador e os 2 DNS), a
 *             velocidade da placa (RM5: AUTO, 10, 10 FULL, 100, 100 FULL; as opções do sceNtgui2 da Sony, sem PPP e
 *             sem modem), o servidor do PC, a porta e o nome; cada campo de texto abre o teclado na tela. "TESTAR"
 *             (RM5) liga a rede e mostra o IP e o DNS sem sair da tela; "CONECTAR" liga e fala com o servidor.
 *   TECLADO   as letras em 4 linhas: o direcional anda, X escreve, quadrado apaga, Start confirma, círculo desiste.
 *   LIGANDO   esperando o IP (o DHCP) e o número do servidor (o OLA).
 *   LISTA     as salas, 3 por página, só as que existem; L1/R1 trocam a página ("PAGINA 1 DE 9"); X entra (pede a
 *             senha se tem o cadeado); triângulo cria; quadrado abre os filtros; círculo volta.
 *   FILTROS   o que a lista mostra: o líder sozinho (o padrão), com vaga, cheias, esperando o Start, em jogo.
 *   CRIAR     as vagas (2 a 4) e a senha (sim/não).
 *   SENHA     4 botões (triângulo, círculo, X, quadrado): 256 senhas; 3 erros bloqueiam por 30 s (o servidor).
 *   ESPERA    a sala de espera: os jogadores (o líder, quem está pronto e o item do cartão de cada um, DT-163), o Start
 *             marca pronto; com todos prontos, o Start do líder começa; L2 abre a roda de frases (esquerda/direita
 *             escolhem, X fala; com as falas gravadas, a voz de cada frase toca: online.h); círculo sai.
 *   JOGO      a partida começou (a semente igual para todos): o jogo assume.
 */
#ifndef PS2_LOBBY_H
#define PS2_LOBBY_H

#include <tamtypes.h>
#include "rede.h"
#include "rede_pacote.h"

enum { LOBBY_FORA, LOBBY_REDE, LOBBY_TECLADO, LOBBY_LIGANDO, LOBBY_LISTA, LOBBY_FILTROS, LOBBY_CRIAR, LOBBY_SENHA, LOBBY_ESPERA, LOBBY_JOGO, LOBBY_ERRO };

#define LOBBY_POR_PAGINA 3
#define LOBBY_FRASES 8
#define LOBBY_JOGADORES 4
#define LOBBY_NOMES 16
#define LOBBY_ITEM_NOMES 16 /* os nomes dos itens que o jogo dá (ps2.online_itens) */
/* os bits do filtro (1 << a situação do servidor: Ps2SalaSituacao) */
enum { LS_SOZINHO, LS_COM_VAGA, LS_CHEIA, LS_EM_JOGO, LS_ESPERANDO_START, LS_SITUACOES };

typedef struct {
    int id, situacao, senha, jogadores, vagas, lider;
} LobbySalaInfo;

typedef struct {
    int estado, item, quadros;
    RedeCfg cfg;
    int salvar_cfg;          /* 1 = gravar o REDE.CFG no cartão (o main.c zera) */
    int ligar_rede;          /* 1 = o main.c liga a rede (Rede_Ligar) e devolve o estado em Lobby_RedeEstado */
    int rede;                /* o estado da rede (REDE_*), do main.c */
    int testando;            /* RM5: o TESTAR da tela REDE esperando a rede (o resultado vai para o msg) */
    /* o teclado */
    int campo, tecla, volta;
    char edit[16];
    /* a conversa com o servidor */
    RedeCanal canal;
    int meu_id, q_ola, q_pedido;
    /* a lista */
    int pagina, paginas, total, filtro, n_salas;
    LobbySalaInfo salas[LOBBY_POR_PAGINA];
    /* criar e a senha */
    int vagas, com_senha, criando, sala_alvo, senha_n;
    unsigned char senha_bot[4];
    int resposta;            /* a última resposta do servidor (RE_*), -1 = nenhuma */
    /* a sala de espera */
    int sala, lider, n_jog, ids[LOBBY_JOGADORES], prontos, situacao, vagas_sala, eu_pronto;
    unsigned int semente;
    /* o nome e o item do cartão de cada jogador (o RP_NOME: o número do inventário do jogo, 0 = nenhum, e a quantidade) */
    struct { int id; char nome[13]; int item, qtd; } nomes[LOBBY_NOMES];
    int meu_item, meu_item_qtd; /* o meu item do cartão (vai no OLA; o main.c escolhe antes de abrir) */
    int item_chegou;         /* o id + 1 de quem mandou o item (o main.c chama o online_item do Lua e zera) */
    int roda, roda_item;
    struct { int quem, frase, quadros; } balao;
    int frase_ouvida, frase_quem; /* a última frase que chegou (o main.c chama o Lua e zera) */
    int deve_ack, mandou_quadro; /* chegou um confiável: o ack sai neste quadro, nem que seja num ping */
    int comecou;             /* 1 no quadro em que a partida começou (o main.c zera) */
    char msg[64];
    u32 antes;
    /* na partida: os pacotes do jogo (o estado dos outros, os eventos) esperando o online.c */
    RedePacote fila[24];
    int n_fila;
    /* o transporte: mandar os 32 bytes para o servidor; receber um pacote (o tamanho, 0 = nada) */
    int (*mandar)(const unsigned char *b, int n);
    int (*receber)(unsigned char *b, int max);
} Lobby;

extern const char *const g_LobbyFrases[LOBBY_FRASES];

/* Abre o lobby: com a configuração do cartão (tem_cfg = 1, vai direto para o CONECTAR) ou a padrão. */
void Lobby_Abrir(Lobby *l, const RedeCfg *cfg, int (*mandar)(const unsigned char *, int), int (*receber)(unsigned char *, int));
/* Um quadro com os botões segurados agora; devolve o estado. */
int Lobby_Quadro(Lobby *l, u32 botoes, int quadro);
/* Sai da sala e do servidor (o TCHAU) e fecha o lobby. */
void Lobby_Fechar(Lobby *l, int quadro);
const char *Lobby_Nome(int estado);
/* O nome do jogador id (o que o servidor mandou), ou "JOGADOR n". */
const char *Lobby_NomeDe(const Lobby *l, int id);
/* O item do cartão do jogador id (o número; 0 = nenhum) e a quantidade. */
int Lobby_ItemDe(const Lobby *l, int id, int *qtd);
/* O nome do item n para a tela (o que o jogo deu em Lobby_NomeItem; senão "ITEM n"). */
const char *Lobby_TextoItem(int n);
/* O nome do item n (o jogo dá: ps2.online_itens); nome = 0 limpa todos. 1 = guardou. */
int Lobby_NomeItem(int n, const char *nome);
/* Como o item do cartão aparece na sala de espera (DT-350): LOBBY_ITEM_TEXTO (o padrão: ao lado do nome), LOBBY_ITEM_3D
 * (o modelo do item na mão ou ao lado do personagem, online.h) ou os dois (os bits juntos). */
#define LOBBY_ITEM_TEXTO 1
#define LOBBY_ITEM_3D 2
void Lobby_ItemModo(int modo);
int Lobby_ItemModoAtual(void);
/* A linha i (0..6) da tela: 0 = vazia; senão o texto, o lugar e a cor. */
int Lobby_Linha(const Lobby *l, int i, char *t, int max, int *x, int *y, int *r, int *g, int *b);
/* Manda um pacote do jogo pelo canal do lobby (o estado do jogador, um evento) durante a partida. 1 = saiu. */
int Lobby_Mandar(Lobby *l, RedePacote *p, int confiavel, int quadro);
/* O próximo pacote do jogo que chegou (RP_ESTADO ou RP_EVENTO, na partida). 1 = tinha. */
int Lobby_Pacote(Lobby *l, RedePacote *p);
/* O ping em ms (pelo ack; -1 = ainda não medido) e a cor dele na tela: verde < 40 ms, amarelo de 40 a 80, vermelho > 80. */
int Lobby_PingMs(const Lobby *l);
void Lobby_CorPing(int ms, int *r, int *g, int *b);
/* LOBBYTEST: o lobby inteiro com um servidor de mentira (as 25 salas em 9 páginas, L1/R1, os filtros, a senha errada e
 * a certa, a sala de espera com o item do cartão de cada um, as frases, o pronto e o Start do líder, a troca do líder) e
 * o teclado na tela escrevendo o IP do servidor. 1 = certo. */
int Lobby_Teste(char *msg, int max);
/* LOBBYREDETEST (RM5): a tela REDE com o DHCP e com o IP fixo (os 2 DNS), a velocidade pelo direcional, o DNS recusado,
 * aceito e vazio, e o TESTAR (pede a rede, avisa sem a placa, mostra o IP e o DNS com a rede pronta). 1 = certo. */
int Lobby_TesteRede(char *msg, int max);

#endif
