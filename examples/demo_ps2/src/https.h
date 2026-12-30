/*
 * O HTTPS dos jogos de PS2 (RM1, 23/11/2026): o cliente HTTP/1.1 e HTTPS (TLS 1.2 e 1.3) sobre a rede que a engine já
 * liga (rede.c: o TCP/IP no IOP, item 50c). É o equivalente de hoje à configuração e aos protocolos que a Sony dava aos
 * jogos de 2002 (o Network Adaptor Start-Up Disc), com bibliotecas livres do ps2dev:
 *   o curl 8.17 (o HTTP, o gzip pelo zlib, os redirecionamentos) e o wolfSSL 5.8.2 (o TLS).
 *
 * Como roda sem travar o quadro: o curl_multi anda um passo por Https_Quadro; os sockets saem sem espera (o FIONBIO com
 * o 1 do lwIP, como o rede.c, pelo CURLOPT_SOCKOPTFUNCTION: o O_NONBLOCK do newlib não vale no lwIP do IOP).
 *
 * O que trava um pouco, e só uma vez por endereço: o DNS. O curl pediria o getaddrinfo, que o libps2ips não liga ao
 * libcglue; o módulo pergunta ao IOP (ps2ipc_gethostbyname, uma RPC que espera a resposta do DNS) e entrega o endereço
 * ao curl pelo CURLOPT_RESOLVE. Fica guardado (HTTPS_DNS_MAX endereços).
 *
 * A hora: o TLS confere a validade do certificado pela data, e o console do usuário (SCPH-90006) não guarda a data. O
 * primeiro pedido pergunta a hora ao SNTP (UDP 123, sem espera) e acerta o relógio do libcglue
 * (_ps2sdk_rtc_offset_from_busclk), que o wolfSSL usa. Sem a hora da rede, o HTTPS não é tentado (HTTPS_ERRO).
 *
 * As raízes de confiança: o pacote da Mozilla (certifi 2026.10.23, MPL-2.0; dados/raizes.pem) embutido no ELF. Cada raiz
 * é conferida no wolfSSL, dez por quadro, no primeiro pedido; as recusadas ficam de fora do pacote que vai ao curl.
 *
 * A memória: o curl e o wolfSSL alocam durante o pedido (o malloc fica dentro deles; o jogo só paga enquanto pede).
 * O corpo da resposta vai para um bloco fixo de HTTPS_CORPO_MAX bytes por pedido; o que passar disso é cortado
 * (Https_Estado diz "cortado").
 *
 * Só no build com HTTPS=sim (junto com REDE=sim). Sem ele, tudo devolve HTTPS_SEM_SUPORTE e o jogo é o mesmo.
 * A licença: o wolfSSL é GPLv3. O jogo que for distribuído com HTTPS=sim sai sob a GPL (lacuna do bloco RM da fila).
 */
#ifndef PS2_HTTPS_H
#define PS2_HTTPS_H

#define HTTPS_PEDIDOS 4            /* pedidos ao mesmo tempo */
#define HTTPS_CORPO_MAX (64 * 1024) /* bytes guardados de cada resposta */
#define HTTPS_DNS_MAX 8

enum {
    HTTPS_LIVRE,        /* o lugar está vago */
    HTTPS_ESPERANDO,    /* esperando a rede, as raízes ou a hora */
    HTTPS_ANDANDO,      /* a transferência anda */
    HTTPS_PRONTO,       /* a resposta chegou (o código HTTP em *codigo) */
    HTTPS_ERRO,         /* falhou (o porquê em Https_Erro) */
    HTTPS_SEM_SUPORTE   /* o jogo foi compilado sem HTTPS=sim */
};

/* Começa um GET. Devolve o número do pedido (0..HTTPS_PEDIDOS-1) ou -1 (sem lugar, sem suporte ou URL ruim). */
int Https_Pedir(const char *url);
/* Um passo de tudo (a cada quadro, no laço do jogo): as raízes, a hora, o DNS e o curl. */
void Https_Quadro(void);
/* O estado do pedido; *codigo recebe o código HTTP (200, 404...) quando pronto. */
int Https_Estado(int id, long *codigo);
/* O corpo da resposta (até HTTPS_CORPO_MAX bytes, terminado em zero) e o tamanho; NULL se não está pronto. */
const char *Https_Corpo(int id, int *tam);
/* O porquê do erro, ou a versão do TLS e a cifra quando pronto ("TLSv1.3 TLS13-AES128-GCM-SHA256"). */
const char *Https_Mensagem(int id);
/* Solta o lugar do pedido (o corpo deixa de valer). */
void Https_Soltar(int id);
const char *Https_NomeEstado(int e);

/* ------------------------------------------------------------------ o WebSocket (RM3, 23/11/2026)
 * ws:// e wss:// pelo curl (RFC 6455, a máscara e os quadros são do curl), nos mesmos lugares dos pedidos (HTTPS_PEDIDOS
 * no total), com o mesmo DNS, a mesma hora e as mesmas raízes. O curl abre a ligação no modo "só conectar"
 * (CURLOPT_CONNECT_ONLY = 2): depois do aperto de mão, cada quadro do jogo lê o que chegou (curl_ws_recv, sem esperar)
 * e junta os pedaços de cada mensagem. As mensagens chegadas ficam numa fila (no bloco do corpo: HTTPS_CORPO_MAX bytes)
 * até o jogo tirar; cada mensagem tem até HTTPS_WS_MSG_MAX bytes (a maior é jogada fora, e a mensagem avisa). */
#define HTTPS_WS_MSG_MAX 8192

/* Abre a ligação; o número (o mesmo espaço dos pedidos) ou -1. Https_Estado: ESPERANDO, ANDANDO (o aperto de mão),
 * PRONTO (aberta), ERRO (inclusive fechada pelo servidor: a mensagem diz). */
int Https_WsAbrir(const char *url);
/* Manda uma mensagem de texto (binario = 1: binária). 1 = foi; 0 = a ligação não está aberta ou o curl recusou. */
int Https_WsMandar(int id, const char *dados, int n, int binario);
/* Tira a próxima mensagem da fila para dados (até max); devolve o tamanho, ou -1 se a fila está vazia. */
int Https_WsReceber(int id, char *dados, int max);
/* Fecha (manda o quadro de fechar) e solta o lugar. */
void Https_WsFechar(int id);

/* A fila de mensagens (sempre compilada: o autoteste confere): cada mensagem é [2 bytes do tamanho][os bytes].
 * Por: 1 = entrou; 0 = não coube. Tirar: o tamanho, ou -1 se vazia (a mensagem maior que max é cortada em max). */
int Https_FilaPor(char *fila, int *usado, int cap, const char *msg, int n);
int Https_FilaTirar(char *fila, int *usado, char *saida, int max);

/* WSTEST (sem rede): o curl com ws e wss, a URL wss montada (o host e a porta), e a fila de mensagens (a ordem, a cheia,
 * a vazia, os bytes de volta iguais). 1 = certo; 0 = falhou; -2 = sem HTTPS=sim. */
int Https_TesteWs(char *msg, int max);

/* A hora do SNTP: os 48 bytes da resposta em segundos desde 1970; 0 se a resposta não é de um servidor válido.
 * (Sempre compilado: o autoteste confere a conta.) */
unsigned int Https_LerSntp(const unsigned char *pacote, int n);

/* HTTPSTEST (sem rede): as raízes no wolfSSL (pelo menos 100 aceitas), o curl com TLS e o wolfSSL, a URL montada pelo
 * curl (o host, a porta e o caminho) e a conta do SNTP com um pacote conhecido. 1 = certo; 0 = falhou; -2 = sem
 * HTTPS=sim. */
int Https_Teste(char *msg, int max);
/* HTTPSREDE (só no build REDE_TESTE, com a rede pronta): a hora pelo SNTP e um GET de https://example.com/ com o
 * certificado conferido. 1 = certo; 0 = falhou; -1 = sem a placa; -2 = sem HTTPS=sim. */
int Https_TesteRede(char *msg, int max);

#endif
