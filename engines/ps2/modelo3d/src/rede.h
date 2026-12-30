/*
 * A rede do PS2 (item 50c): a placa de rede (o adaptador do PS2 "gordo" ou a porta do slim) pelo ps2sdk instalado, com
 * a pilha TCP/IP (o lwIP) rodando no IOP:
 *   ps2dev9.irx (a placa), netman.irx (o gerente da rede), smap.irx (o chip SMAP, a ethernet), ps2ip-nm.irx (o TCP/IP no
 *   IOP) e ps2ips.irx (a ponte: o EE chama socket/sendto/recvfrom pela RPC do SIF).
 * O TCP/IP no IOP deixa a RAM do EE livre (o lwIP ali pesaria ~200 KB no EE); cada chamada de socket é uma ida e volta no
 * SIF (o custo fica medido em Rede_Custo).
 *
 * A rede só liga quando o jogo pede (o "Jogar online" do menu, ou ps2.rede_ligar()): carregar o ps2dev9 num emulador sem
 * a placa (o Play!) ou num console sem ela não pode atrapalhar o resto do jogo. Se o ps2link já carregou a rede (o jogo
 * rodando pelo PC), a pilha dele é reaproveitada sem recarregar nada nem mudar o IP: recarregar o smap derrubaria a
 * ligação com o PC.
 *
 * Só no build com REDE=sim (o "online": true do ps2projeto.json) os módulos vão dentro do ELF (~142 KB); sem, a rede diz
 * REDE_SEM_SUPORTE e o resto do jogo é o mesmo.
 *
 * A configuração (REDE.CFG, texto no cartão, a pasta do jogo): DHCP ou o IP fixo, o servidor do PC e o nome do jogador.
 */
#ifndef PS2_REDE_H
#define PS2_REDE_H

#define REDE_PORTA 27200 /* a mesma do ps1cli ps2 servidor */

/* a velocidade da placa (RM5, as opções do sceNtgui2 da Sony de 2002: o PHYCONFIG): automática, 10 ou 100 Mbps, meia ou
 * inteira (half/full duplex). A automática serve quase sempre; a fixa é para o roteador que não negocia direito. */
enum { REDE_VEL_AUTO, REDE_VEL_10, REDE_VEL_10_FULL, REDE_VEL_100, REDE_VEL_100_FULL, REDE_VELOCIDADES };

typedef struct {
    int dhcp;                                 /* 1 = o roteador dá o IP; 0 = o IP fixo abaixo */
    unsigned char ip[4], mascara[4], roteador[4];
    unsigned char servidor[4];                /* o PC com o ps1cli ps2 servidor */
    int porta;
    char nome[13];                            /* o nome do jogador (até 12 letras) */
    unsigned char dns[4], dns2[4];            /* RM5: o DNS do IP fixo (0.0.0.0 = nenhum; com DHCP, o do roteador) */
    int velocidade;                           /* RM5: REDE_VEL_* */
} RedeCfg;

/* "AUTO", "10", "10 FULL", "100", "100 FULL" (a tela) e o nome no REDE.CFG ("auto", "10", "10full", "100", "100full") */
const char *Rede_NomeVelocidade(int v);

/* REDE_SEM_CABO: o cabo saiu com a rede pronta (o netman diz o link); volta a REDE_PRONTA quando o cabo volta */
enum { REDE_DESLIGADA, REDE_ESPERANDO_IP, REDE_PRONTA, REDE_ERRO, REDE_SEM_PLACA, REDE_SEM_SUPORTE, REDE_SEM_CABO };

void Rede_CfgPadrao(RedeCfg *c);
/* O texto do REDE.CFG (uma opção por linha, "nome=valor"). Devolve o tamanho. */
int Rede_CfgTexto(const RedeCfg *c, char *out, int max);
/* "a.b.c.d" (cada parte de 0 a 255) em ip. 1 = certo. */
int Rede_LerIp(const char *s, unsigned char *ip);
/* Lê o texto (o que faltar fica o padrão; linha estranha é ignorada). 1 = tinha pelo menos o servidor certo. */
int Rede_CfgLer(RedeCfg *c, const char *txt, int n);

/* Liga a rede com a configuração: carrega os módulos (ou reaproveita os do ps2link) e pede o IP. Não espera o DHCP: o
 * Rede_Quadro anda. Devolve o estado (REDE_ESPERANDO_IP, REDE_PRONTA, REDE_SEM_PLACA, REDE_SEM_SUPORTE ou REDE_ERRO). */
int Rede_Ligar(const RedeCfg *c);
/* Um quadro: espera o IP (até 15 s) e abre o socket UDP; pronta, faz a troca a cada REDE_ENVIO quadros e confere o cabo
 * (1 vez por segundo). */
void Rede_Quadro(int quadro);
int Rede_Estado(void);
const char *Rede_NomeEstado(int e);
/* O porquê do estado (o erro, ou "pelo ps2link", "DHCP"...). */
const char *Rede_Mensagem(void);
void Rede_MeuIp(unsigned char ip[4]);
/* Põe um pacote (32 bytes) para o servidor no lote: sai na próxima troca (a cada REDE_ENVIO quadros, no Rede_Quadro: um
 * sendto com todos e um recvfrom). 1 = entrou no lote. */
int Rede_Mandar(const unsigned char *b, int n);
/* Um pacote que chegou do servidor na última troca (os de outros endereços são jogados fora). 32, ou 0 se não tem. */
int Rede_Receber(unsigned char *b, int max);
/* Fecha o socket (os módulos ficam no IOP: tirar não é seguro). */
void Rede_Desligar(void);
/* O custo das chamadas pela RPC (o tempo do EE esperando o IOP): a média e a pior, em microssegundos, e quantas. */
void Rede_Custo(int *media_us, int *pior_us, int *chamadas);

/* REDEIOP: a pilha de verdade (só no build REDE_TESTE, no PCSX2 com rede ou no console): liga pelo DHCP, espera o IP, e
 * o OLA com o servidor do PC (o ps1cli ps2 servidor) tem de voltar com o número. 1 = certo; 0 = falhou; -1 = sem a placa
 * de rede; -2 = compilado sem a rede. */
int Rede_TesteIop(const unsigned char *servidor, char *msg, int max);
/* RM6 (o teste no console de uma vez só): o OLA recebido pelo jeito 0..3 (recvfrom com cache, sem cache, recv, 32 bytes),
 * com os bytes do 1º datagrama; 1 = o número do jogador chegou por esse jeito. Precisa da rede pronta (depois do REDEIOP). */
int Rede_DiagRecepcao(int jeito, char *msg, int max);
/* RM5, o TESTAR da tela da rede: com a rede pronta, pergunta o host ao DNS (uma RPC que espera a resposta). 1 = achou
 * (o endereço em ip); 0 = não achou; -2 = sem a rede no build. */
int Rede_TesteDns(const char *host, unsigned char ip[4]);

/* REDECFG: o REDE.CFG de ida e volta (o DHCP, o IP fixo, o servidor, a porta, o nome), linha errada ignorada, número
 * fora da faixa recusado. 1 = certo. */
int Rede_TesteCfg(char *msg, int max);

#endif
