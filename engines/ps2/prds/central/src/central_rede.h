/*
 * Central PRDS (ES16): a rede.
 *
 * A pilha TCP/IP roda no próprio EE (o lwIP do libps2ip do ps2sdk, com o netman e o smap.irx), e não no IOP com a ponte
 * ps2ips: no ES2 (19/11) o recvfrom pela ponte entregava os bytes zerados no PCSX2. Uma thread própria liga a rede, acha
 * o PC e atende os pedidos da tela (o ping, a lista de jogos, trazer um arquivo), sem travar o desenho.
 *
 * O protocolo com o PC (tools/prds/central_pc.py), TCP na porta 4750, em linhas de texto terminadas em '\n':
 *   Central -> PC                 PC -> Central
 *   OLA CENTRAL <versão>          OLA PC <versão>
 *   PING <seq> <ticks>            PONG <seq> <ticks>
 *   LISTA                         ARQ <bytes> <nome> (uma por jogo) ... FIM <n>
 *   PEGA <nome>                   DADOS <bytes> <crc32 em hex> e os bytes logo depois; ou ERRO <texto>
 *   PRDS:<...>                    (nada: a telemetria em códigos, gravada no PC)
 *
 * Segurança (pedido do usuário, 19/11): nenhum endereço (IP, máscara, roteador, MAC) é escrito na tela, no registro ou
 * mandado ao PC. A configuração guarda os números só para ligar a rede.
 */
#ifndef CENTRAL_REDE_H
#define CENTRAL_REDE_H

#include <tamtypes.h>

#define REDE_PORTA_PC 4750
#define REDE_PORTA_TELEMETRIA 4751
#define REDE_LISTA_MAX 32
#define REDE_NOME_MAX 48

typedef struct {
    int dhcp;
    u8 ip[4], mascara[4], roteador[4];
    u8 servidor[4];
    int tem_servidor;
    int porta;
} CentralCfg;

typedef enum {
    REDE_DESLIGADA,
    REDE_LIGANDO,       /* os módulos e a pilha */
    REDE_SEM_CABO,      /* o link não subiu em 10 s */
    REDE_ESPERANDO_IP,  /* o DHCP */
    REDE_SEM_IP,        /* o DHCP não respondeu */
    REDE_PROCURANDO_PC, /* tentando o TCP com o PC */
    REDE_CONECTADA,
    REDE_SEM_CFG,       /* sem o PRDS.CFG: a rede liga, mas não sabe onde está o PC */
} RedeEstado;

typedef struct {
    int enviados, recebidos;
    float ultimo, min, med, max, desvio; /* em milissegundos (o relógio do EE: 3,4 ns por tique) */
} RedePing;

/* Lê o PRDS.CFG (texto: dhcp=1, ip=, mascara=, roteador=, servidor=, porta=). 1 = leu. */
int Rede_LerCfg(const char *caminho, CentralCfg *c);
/* O mesmo, de um texto já lido (o PRDS.CFG de dentro da ISO, lido antes de zerar o IOP). */
int Rede_LerCfgTexto(const char *texto, CentralCfg *c);
void Rede_CfgPadrao(CentralCfg *c);

/* Carrega os módulos do IOP da rede (ps2dev9, netman, smap) e começa a thread. Os módulos já com o IOP zerado. */
void Rede_Iniciar(const CentralCfg *c);

RedeEstado Rede_Estado(void);
const char *Rede_EstadoTexto(void);
/* "100 Mbit, full duplex", "10 Mbit, half duplex", "sem link" */
const char *Rede_Link(void);
/* os segundos que o DHCP levou (ou -1) */
float Rede_SegundosDhcp(void);

/* Os pedidos (0 = a rede está ocupada com outro ou desconectada). */
int Rede_PedirPing(int quantos);
int Rede_PedirLista(void);
/* traz o arquivo do PC em blocos conferidos e grava direto em caminho (o pendrive); no fim relê e confere de novo. O
 * andamento por Rede_Arquivo */
int Rede_PedirArquivo(const char *nome, const char *caminho);
/* o mesmo para a memória (20/11): os blocos conferidos vão para dst (até max bytes) e, no fim, cada bloco é conferido de
 * novo ali. Rede_ArquivoCrc: o CRC32 do arquivo inteiro, como o PC mandou */
int Rede_PedirArquivoMem(const char *nome, u8 *dst, int max);
unsigned Rede_ArquivoCrc(void);
unsigned Rede_Crc32(const void *d, int n);
int Rede_Ocupada(void);

const RedePing *Rede_Ping(void);
int Rede_ListaPronta(void);
int Rede_ListaN(void);
const char *Rede_ListaNome(int i);
int Rede_ListaBytes(int i);

/* andamento do arquivo: feito e total em bytes; resultado 0 andando, 1 certo (o CRC conferido), -1 erro */
void Rede_Arquivo(int *feito, int *total, int *resultado);
const char *Rede_Erro(void);

/* Manda uma linha de telemetria ao PC (fila de 32; sem o PC, a linha fica só no registro). */
void Rede_Linha(const char *linha);
int Rede_LinhasMandadas(void);
/* PRDS5: as linhas que a fila cheia recusou e as não críticas que um crítico tirou; as capacidades em comum com o PC
 * (as do PROTOCOLO_V1.md: com a da telemetria, cada linha vai num quadro v1) */
void Rede_Fila(unsigned *recusados, unsigned *descartados);
/* as linhas ainda na fila ou saindo agora (antes de sair da Central: esperar o 0) */
int Rede_Pendentes(void);
unsigned Rede_CapsPc(void);
/* PRDS5: confere no IOP se os módulos da rede ainda estão lá (o IOP reiniciado por fora) e escreve a linha PRDS:IOP.
 * 1 = tudo certo (ou a rede não foi carregada) */
int Rede_ConferirIop(char *l, int max);

/* ES18, o monitor: entrega um quadro pequeno (largura x altura pixels de 16 bits do GS) para a thread mandar ao PC pela
 * conexão TCP do controle: "TELA <número> <largura> <altura> <bytes>\n" e os bytes (little-endian, como o GS guarda).
 * 0 = a thread ainda manda o anterior ou está num pedido (o quadro fica para a próxima); 1 = aceito. */
int Rede_MandarQuadro(const u16 *px, int largura, int altura);
int Rede_QuadrosMandados(void);
/* O último quadro que o PC confirmou ("VISTO <n>": o central_pc.py montou a imagem) e há quantos segundos (só vale
 * abaixo de 14 s: o relógio do EE dá a volta). 0 = o PC ainda não confirmou nenhum. */
int Rede_MonitorVisto(float *segundos);

/* ES17: o vigia do ping (chamar a cada quadro, da thread da tela): fecha a conexão se o PC não responder em 2 s. */
void Rede_Vigiar(void);

/* Antes de passar a máquina a outro programa: fecha o socket e a pilha. */
void Rede_Parar(void);

/* O argumento para o jogo da engine mandar a telemetria ao PC: "PRDS=<o PC>:4751" (0 = sem o PC no PRDS.CFG). O texto
 * tem o endereço do PC: vai só no argv do jogo, nunca para a tela nem para o registro. */
int Rede_ArgPrds(char *out, int max);

#endif
