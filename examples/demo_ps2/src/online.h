/*
 * A partida online (item 50d/50f): depois que o lobby começa a partida (LOBBY_JOGO), este módulo manda o estado do
 * jogador a cada REDE_ENVIO quadros (a posição, o giro, o clipe, a vida e a sala do mapa), recebe o dos outros e os
 * desenha como entidades ENT_REMOTO (com o ator escolhido pelo jogo, ps2.online_ator) pela interpolação dos retratos
 * (rede_pacote.c). Os outros só aparecem quando estão na mesma sala do mapa. Os eventos do jogo (o inimigo morto, a porta
 * aberta, o item pego) vão confiáveis para todos (ps2.online_evento) e chegam no online_evento(quem, tipo, a, b, c, d)
 * do script. O servidor troca o líder quando ele sai; a partida segue (cada um roda o mundo dele: o cooperativo é pelos
 * eventos).
 */
#ifndef PS2_ONLINE_H
#define PS2_ONLINE_H

#include "lobby.h"

#define ONLINE_REMOTOS (LOBBY_JOGADORES - 1)
#define ONLINE_EVENTOS 16

/* A partida começou neste lobby (ele fica com a conversa). */
void Online_Comecar(Lobby *l);
int Online_Ativo(void);
Lobby *Online_Lobby(void);
/* O ator (atores_ia.c) dos outros jogadores; -1 = nenhum (só a posição, sem desenho). */
void Online_Ator(int tipo);
int Online_AtorAtual(void);
/* A faixa da música do lobby (o ps2.musica_lobby; a escolhida no Studio): toca em laço enquanto o lobby está aberto e
 * troca com o fade para a da sala quando a partida começa. -1 = nenhuma (a música do jogo segue). */
void Online_MusicaLobby(int faixa);
int Online_MusicaDoLobby(void);
/* A música do lobby (TESTE_AUDIO_LOBBY_E_LOOP_SALA): ao abrir o lobby, a faixa do lobby entra com o fade (e não
 * recomeça enquanto ele está aberto: trocar de página não mexe na música); ao fechar sem partida, a de antes volta com o
 * fade; com a partida, a sala decide: no 1º quadro da partida, se a sala não pôs a faixa dela, a do lobby sai com o fade
 * (Online_MusicaPartida devolve 1). */
#define ONLINE_FADE_LOBBY 60
void Online_MusicaAbriu(void);
void Online_MusicaFechou(int partida);
int Online_MusicaPartida(void);
/* O item do cartão que vai para a sala de espera (DT-163; ps2.online_item): o número do inventário do jogo (0 = nenhum)
 * e a quantidade. -1 (o padrão) = o 1º item do INVENT.BIN do cartão (ou o 1º do inventário do jogo). */
void Online_Item(int n, int qtd);
int Online_ItemEscolhido(int *qtd);
/* As falas gravadas da roda de frases (DT-163): a frase n (1..LOBBY_FRASES) que chega toca a voz <prefixo><n>.VAG do disco
 * (pelo voz.c, em fluxo), quando o arquivo existe. O padrão é VOZ/RODA (o Studio grava as 8 em disco/VOZ pela voz da IA);
 * prefixo = 0 desliga (ps2.online_falas(false)). */
#define ONLINE_FALAS_PADRAO "VOZ/RODA"
/* O item do cartão em 3D na sala de espera (DT-350, com o Lobby_ItemModo em LOBBY_ITEM_3D): o jogo diz o modelo de cada
 * item (o número do inventário -> um modelo da Produção IA ou importado, como o ps2.objeto) e, se quiser, o osso da mão do
 * ator dos outros (o nome do osso; sem ele, ou no ator sem esse osso, o item flutua girando ao lado do personagem, na
 * altura da cintura). O meu item fica ao lado do meu personagem. modelo < 0 tira o item da lista. 1 = guardou. */
#define ONLINE_ITENS_3D 16
int Online_ItemModelo(int n, int modelo, const char *osso, float escala);
void Online_ItensModelosLimpar(void);
/* Um quadro da sala de espera: os itens 3D de quem está nela; ent[k] = a entidade do jogador k da sala (-1 = sem, como o
 * meu); eu = a minha posição e o meu giro (x, y, z, yaw). Fora da sala de espera (ou no modo só texto), os itens somem. */
void Online_ItensQuadro(const Lobby *l, const int *ent, const float *eu, int quadro);
void Online_ItensLimpar(void);
/* O objeto do item 3D do jogador k da sala (-1 = nenhum). */
int Online_ItemObjeto(int k);
void Online_Falas(const char *prefixo);
int Online_CaminhoFala(int frase, char *t, int max);
/* Um quadro da partida: o meu estado (sala = o número da sala do mapa, Online_Sala) sai; o dos outros chega e as
 * entidades andam. */
void Online_Quadro(int quadro, float x, float y, float z, float yaw, int anim, int hp, unsigned int sala);
/* O número de uma sala do mapa (pelo nome). */
unsigned int Online_Sala(const char *nome);
/* Um evento do jogo para os outros (confiável): o tipo (0..255) e até 4 números. 1 = saiu. */
int Online_Evento(int tipo, const int *v, int n);
/* O próximo evento que chegou: quem mandou, o tipo e os 4 números. 1 = tinha. */
int Online_ProximoEvento(int *quem, int *tipo, int *v);
/* O outro jogador k (0..ONLINE_REMOTOS-1): o número, a entidade (ou -1, em outra sala) e a posição. 0 = não tem. */
int Online_Remoto(int k, int *id, int *ent, float *pos);
/* A luta por botões (item 55, E8; luta_rede.h): o índice do meu lutador (a minha ordem na sala) e a saída de um pacote
 * da luta (os botões sem confirmação, a soma confiável). Os RP_BOTOES e as somas que chegam vão para a instância 0 do
 * luta_rede.c (pelo índice de quem mandou na sala). */
int Online_MeuIndice(void);
int Online_LutaMandar(RedePacote *p, int confiavel);
/* Sai da partida e do servidor; as entidades dos outros somem. */
void Online_Sair(int quadro);
/* COOPTEST: um lobby de mentira na partida: o estado do outro jogador chegando com atraso e fora de ordem vira a
 * entidade ENT_REMOTO andando junto com ele (sem saltar), o clipe pelo estado, sem contar para a música de combate; o
 * evento chega uma vez; na outra sala do mapa some; quando ele sai da sala, some; o meu estado sai a cada 3 quadros. */
int Online_Teste(char *msg, int max);
/* LOBBYMUSICA: a música do lobby num mixer de mentira: entra com o fade, 600 quadros do lobby com 9 trocas de página sem
 * recomeçar, a partida numa sala com faixa (fica a da sala) e sem (a do lobby sai com o fade), a volta pela pausa (a de
 * antes) e sem a música do lobby (nada muda). 1 = certo. */
int Online_TesteMusica(char *msg, int max);
/* FALARODA: o caminho de cada fala gravada (1..8), fora da faixa e com as falas desligadas. 1 = certo. */
int Online_TesteFalas(char *msg, int max);
/* ITEM3DTEST (DT-350): o item 3D da sala de espera (ver Online_TesteItem3D). 1 = certo, -1 = o jogo não tem modelos. */
int Online_TesteItem3D(char *msg, int max);

#endif
