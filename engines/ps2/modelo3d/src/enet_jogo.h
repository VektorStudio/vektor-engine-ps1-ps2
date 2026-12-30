/*
 * O ENet nas partidas (RM4, 23/11/2026): a entrega confiável e em ordem sobre UDP (o ENet 1.3 do ps2dev, licença MIT),
 * por canais, ao lado do protocolo próprio da engine (rede_pacote, item 50). Serve para a partida em rede local entre
 * consoles ou com um servidor que fale ENet (no PC: qualquer servidor ENet 1.3).
 *
 * Roda sobre a rede do rede.c (o TCP/IP no IOP): o ENet usa os sockets do libcglue, que o libps2ips leva pela RPC
 * (sendmsg, recvmsg, select). O socket do ENet sai sem espera pelo FIONBIO com o 1 do lwIP, como o rede.c: o fcntl
 * O_NONBLOCK que o ENet usa não vale no lwIP do IOP, e o enet_host_service travaria o quadro esperando pacote.
 *
 * Um lado por vez: cliente (EnetJogo_Conectar, um servidor) ou servidor (EnetJogo_Servir, até ENETJOGO_JOGADORES).
 * O que chega vai para uma fila de ENETJOGO_FILA bytes; cada mensagem tem até ENETJOGO_MSG_MAX bytes. Os endereços são
 * IPs ("192.168.0.10"), lidos pelo Rede_LerIp: o ENet pediria o getaddrinfo e o inet_aton, que a pilha do IOP não liga
 * ao libcglue (o enet_address_set_host_ip recusou "192.168.0.10" no PS2, no 1º gate do RM4).
 *
 * Só no build com REDE=sim (o "online" ou o "https" do projeto). Sem, tudo devolve ENETJOGO_SEM_SUPORTE.
 */
#ifndef PS2_ENET_JOGO_H
#define PS2_ENET_JOGO_H

#define ENETJOGO_JOGADORES 4
#define ENETJOGO_CANAIS 2       /* o 0 (confiável, em ordem) e o 1 (rápido, sem garantia) */
#define ENETJOGO_FILA 16384
#define ENETJOGO_MSG_MAX 1024

enum { ENETJOGO_DESLIGADO, ENETJOGO_CONECTANDO, ENETJOGO_CONECTADO, ENETJOGO_SERVINDO, ENETJOGO_ERRO, ENETJOGO_SEM_SUPORTE };

/* Cliente: liga ao servidor (ip "a.b.c.d", porta). 1 = começou (o estado anda no EnetJogo_Quadro); 0 = recusado. */
int EnetJogo_Conectar(const char *ip, int porta);
/* Servidor: espera até `jogadores` (1..ENETJOGO_JOGADORES) na porta. 1 = abriu. */
int EnetJogo_Servir(int porta, int jogadores);
/* Um quadro: o enet_host_service sem esperar (as conexões, as saídas e o que chegou vai para a fila). */
void EnetJogo_Quadro(void);
int EnetJogo_Estado(void);
const char *EnetJogo_NomeEstado(int e);
const char *EnetJogo_Mensagem(void);
/* Quantos jogadores estão ligados (no cliente: 1 = o servidor). */
int EnetJogo_Jogadores(void);
/* Manda a todos (no cliente, ao servidor). canal 0 = confiável e em ordem; 1 = rápido. 1 = entrou na fila de saída. */
int EnetJogo_Mandar(const void *dados, int n, int canal);
/* A próxima mensagem que chegou: o tamanho (ou -1 se não há), o canal e o jogador (0..). */
int EnetJogo_Receber(void *dados, int max, int *canal, int *jogador);
/* Desliga avisando o outro lado. */
void EnetJogo_Sair(void);

/* ENETTEST (sem rede): o ENet 1.3 inicia, o CRC-32 de "123456789" (0xCBF43926), o endereço "192.168.0.10" posto no do ENet,
 * o pacote confiável criado e aumentado com os bytes guardados, e o cliente recusado com IP inválido.
 * 1 = certo; 0 = falhou; -2 = sem REDE=sim. */
int EnetJogo_Teste(char *msg, int max);

#endif
