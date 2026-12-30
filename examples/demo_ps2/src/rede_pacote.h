/*
 * O pacote da rede do jogo online (item 50a): código próprio, sem nada da rede do PS2 (só bytes): o mesmo formato do
 * servidor do PC (src/Ps1Engine.Core/Ps2/Rede/Ps2RedePacote.cs, o "ps1cli ps2 servidor").
 *
 * Todo pacote tem 32 bytes fixos (um UDP pequeno, sempre do mesmo tamanho):
 *   0     versão (4 bits de cima, REDE_VERSAO) e tipo (4 de baixo, RP_*)
 *   1     quem manda (o número do jogador que o servidor deu; 0xFF = ainda sem número)
 *   2..3  a sequência deste pacote (sobe 1 a cada envio, volta ao 0 depois do 65535)
 *   4..5  o ack: a sequência mais nova que chegou do outro lado
 *   6..7  os bits do ack: o bit k = chegou a sequência (ack - 1 - k), para as 16 de antes
 *   8..27 os dados (20 bytes; o que são depende do tipo)
 *   28..31 o CRC-32 (o do zip: polinômio 0xEDB88320) dos bytes 0..27
 * Os números de mais de 1 byte vão com o byte menor primeiro (o do EE e o do PC).
 *
 * O canal (RedeCanal) põe a sequência e o ack em cada pacote, joga fora o pacote quebrado (o CRC), o repetido e o velho
 * demais, e reenvia os confiáveis (entrar, pronto, frase...) até o outro lado confirmar pelo ack. O confiável leva o
 * número dele no último byte dos dados (d[19]): o reenvio sai com uma sequência nova, e quem recebe entrega cada número
 * uma vez só.
 *
 * Os retratos (RedeRetratos) são o de-jitter: o estado de outro jogador chega a cada 3 quadros, com atraso que varia,
 * fora de ordem ou faltando; o jogo desenha esse jogador um pouco no passado (o atraso, REDE_ATRASO quadros = 3 envios),
 * onde quase sempre há um retrato antes e um depois, e a posição sai da interpolação entre os dois. Faltando o de
 * depois (perda), anda um pouco para a frente pela velocidade (no máximo REDE_EXTRAPOLA quadros) e espera.
 */
#ifndef PS2_REDE_PACOTE_H
#define PS2_REDE_PACOTE_H

#define REDE_PACOTE 32
#define REDE_DADOS 20
#define REDE_VERSAO 1
#define REDE_SEM_ID 0xFF
#define REDE_ENVIO 3         /* o estado do jogador e a troca com a rede: a cada 3 quadros (20 por segundo; a sala tem até 4) */
#define REDE_ATRASO 9        /* o outro jogador é desenhado 9 quadros (150 ms) no passado (no mínimo) */
#define REDE_EXTRAPOLA 6     /* sem retrato novo, anda no máximo 6 quadros para a frente */
#define REDE_RETRATOS 8
#define REDE_CONFIAVEIS 8
#define REDE_REENVIO 10      /* o confiável sem ack é reenviado a cada 10 quadros */
#define REDE_ESCALA 64.0f    /* a posição vai em 1/64 m num número de 16 bits: de -512 a +512 m */

/* os tipos (4 bits) */
enum {
    RP_ESTADO = 0,      /* a posição do jogador (RedeEstado), a cada REDE_ENVIO quadros */
    RP_OLA = 1,         /* cliente -> servidor: quero um número (dados: o nome em 12 letras) */
    RP_TCHAU = 2,       /* saí (cliente) / você saiu (servidor) */
    RP_LISTA = 3,       /* cliente: a página d[0] das salas com os filtros d[1]; servidor: a página (RedeLista) */
    RP_CRIAR = 4,       /* cliente: cria uma sala (d[0] = vagas, d[1] = senha ou 0); servidor: a sala criada */
    RP_ENTRAR = 5,      /* cliente: entra na sala d[0] com a senha d[1]; servidor: a resposta (d[0] = sala, d[1] = RE_*) */
    RP_SALA = 6,        /* servidor: quem está na sala, quem está pronto e quem é o líder (RedeSala) */
    RP_PRONTO = 7,      /* cliente: d[0] = 1 pronto, 0 não */
    RP_FRASE = 8,       /* cliente: a frase d[0] da roda; servidor: a frase d[0] do jogador d[1] */
    RP_COMECAR = 9,     /* o líder começa; o servidor avisa a todos (d[0..3] = a semente) */
    RP_PING = 10,       /* d[0..3] = o quadro de quem mandou; o outro lado devolve igual em RP_PONG */
    RP_PONG = 11,
    RP_EVENTO = 12,     /* um evento do jogo (inimigo atingido, porta aberta...): d[0] = tipo, d[1..] = valores */
    RP_SAIR_SALA = 13,  /* volta para a lista */
    RP_NOME = 14,       /* servidor: o nome do jogador d[0] (d[1..12]) */
    RP_BOTOES = 15,     /* a luta por botões (item 55, E8; luta_rede.h): d[0..3] = o quadro, d[4..19] = os botões dele e dos 7 de antes */
    RP_TIPOS = 16
};

/* as respostas do RP_ENTRAR e do RP_CRIAR (d[1]) */
enum { RE_OK = 0, RE_CHEIA = 1, RE_SENHA = 2, RE_NAO_EXISTE = 3, RE_EM_JOGO = 4, RE_BLOQUEADO = 5, RE_SEM_SALA = 6 };

typedef struct {
    unsigned char tipo, de;
    unsigned short seq, ack, ack_bits;
    unsigned char d[REDE_DADOS];
} RedePacote;

/* o estado de um jogador (RP_ESTADO) */
typedef struct {
    unsigned int tempo;      /* o quadro de quem mandou */
    float x, y, z, yaw;
    unsigned char anim, hp;  /* o clipe (parado, andar, correr, pular...) e a vida */
    unsigned short acoes;    /* os botões de ação deste momento (atacar, usar...) */
    unsigned int extra;      /* o que o jogo quiser (a sala do mapa, o item na mão) */
} RedeEstado;

unsigned int Rede_Crc32(const unsigned char *b, int n);
/* Os 32 bytes do pacote (com o CRC). */
void Rede_Montar(const RedePacote *p, unsigned char *out);
/* Lê 32 bytes. 1 = certo; 0 = o tamanho, a versão, o tipo ou o CRC errados. */
int Rede_Ler(const unsigned char *in, int n, RedePacote *p);
void Rede_EstadoPor(RedePacote *p, const RedeEstado *e);
void Rede_EstadoDe(const RedePacote *p, RedeEstado *e);

/* ------------------------------------------------------------------ o canal: sequência, ack e os confiáveis */
#define REDE_PEND_SEQS 4 /* as últimas sequências de cada confiável: o ack de um envio anterior também vale */
typedef struct {
    int usado, quando, n_seq;
    unsigned short seq[REDE_PEND_SEQS];
    RedePacote p;
} RedePendente;

typedef struct {
    unsigned short seq_out;     /* a próxima sequência a mandar */
    unsigned short seq_in;      /* a mais nova que chegou */
    unsigned int bits_in;       /* as 32 antes dela (bit k = seq_in - 1 - k chegou) */
    int recebeu;
    unsigned char rid_out;      /* o número do próximo confiável */
    unsigned char vistos[32];   /* os números dos confiáveis já entregues (256 bits) */
    RedePendente pend[REDE_CONFIAVEIS];
    unsigned short env_seq[64]; /* o quadro de cada sequência mandada (para o ping pelo ack) */
    int env_quadro[64];
    float rtt;                  /* o tempo de ida e volta, em quadros (média) */
    int quebrados, repetidos, velhos, aceitos, reenvios, confirmados;
} RedeCanal;

void Canal_Iniciar(RedeCanal *c);
/* Prepara p para sair: a sequência, o ack e os bits. confiavel = 1: guarda (e põe o número em d[19]) para reenviar até
 * o ack; 0 = não cabe mais nenhum confiável na fila. Devolve 1. */
int Canal_Enviar(RedeCanal *c, RedePacote *p, int confiavel, int quadro);
/* Os bytes que chegaram. 1 = pacote novo em p (use); 0 = jogado fora (quebrado, repetido, velho, ou o confiável já
 * entregue). Os acks que vêm nele confirmam os confiáveis. */
int Canal_Receber(RedeCanal *c, const unsigned char *b, int n, RedePacote *p, int quadro);
/* Um confiável sem ack há REDE_REENVIO quadros (ou 1,5 x o ping, se for maior): sai de novo (com sequência nova) em p. 1 = há um para mandar. */
int Canal_Reenviar(RedeCanal *c, RedePacote *p, int quadro);
/* Quantos confiáveis esperam o ack. */
int Canal_Pendentes(const RedeCanal *c);

/* ------------------------------------------------------------------ o lote: a troca juntada com a rede (item 52)
 * Cada chamada de socket é uma ida e volta no SIF (a RPC do ps2ips): o jogo não chama o sendto e o recvfrom soltos a
 * cada pacote. Os pacotes que saem vão para um bloco fixo alinhado a 64 bytes; a cada REDE_ENVIO quadros sai um só
 * datagrama com todos (k x 32 bytes) e é lido um só datagrama que chegou (o servidor junta do mesmo jeito). */
#define REDE_LOTE 16 /* pacotes por troca (512 bytes) */
typedef struct {
    unsigned char saida[REDE_LOTE * REDE_PACOTE] __attribute__((aligned(64)));
    unsigned char entrada[REDE_LOTE * REDE_PACOTE] __attribute__((aligned(64)));
    int n_saida, n_entrada, lidos, cheio, trocas;
    unsigned int bytes_saida, bytes_entrada;
} RedeLote;

/* Põe um pacote (32 bytes) para a próxima troca. 0 = o lote está cheio (descartado e contado). */
int Lote_Por(RedeLote *l, const unsigned char *b);
/* Tira o próximo pacote que chegou na última troca (32 bytes em b). 0 = nenhum. */
int Lote_Pegar(RedeLote *l, unsigned char *b);
/* A troca: um envio com tudo o que esperava e uma leitura (enviar e ler são o socket). Devolve os pacotes que chegaram. */
int Lote_Trocar(RedeLote *l, int (*enviar)(const unsigned char *b, int n), int (*ler)(unsigned char *b, int max));

/* ------------------------------------------------------------------ os retratos: o de-jitter de outro jogador */
typedef struct {
    RedeEstado r[REDE_RETRATOS];
    int n;
    float offset;     /* o tempo de quem manda menos o quadro local (o maior visto, que cai devagar) */
    int tem_offset;
    float jitter;     /* quanto o atraso varia (a média de quanto cada retrato chega depois do mais rápido) */
    float atraso;     /* quantos quadros no passado o jogador é desenhado: REDE_ATRASO, ou mais se a rede varia muito;
                       * muda no máximo 0,05 por quadro (o boneco anda 5% mais devagar ou mais rápido, sem salto) */
    float ultimo;     /* o último tempo desenhado (não volta para trás) */
    int interpolados, extrapolados, parados;
} RedeRetratos;

void Retratos_Iniciar(RedeRetratos *r);
void Retratos_Por(RedeRetratos *r, const RedeEstado *e, int quadro);
/* O estado para desenhar neste quadro (o tempo em *t). 1 = entre dois retratos; 2 = andando para a frente (faltou o
 * retrato); 3 = parado no último; 0 = nenhum ainda. */
int Retratos_Pegar(RedeRetratos *r, int quadro, RedeEstado *e, float *t);

/* ------------------------------------------------------------------ os autotestes (fora da rede, no EE) */
/* REDEPACOTE: o pacote conhecido com os bytes certos (os mesmos do teste do C#), o CRC, a ida e a volta do estado, cada
 * bit trocado recusado, a sequência dando a volta no 65535. 1 = certo. */
int Rede_TestePacote(char *msg, int max);
/* REDECAOS: dois lados ligados por uma rede de mentira com perda, atraso variável, ordem trocada, pacote repetido e
 * pacote quebrado: o estado chega e é desenhado sem salto, cada confiável chega uma vez só, os quebrados são recusados.
 * perfil 0 (a rede de casa: 10% de perda, 4 a 10 quadros), 1 (a ruim: 25%, 4 a 19 quadros) ou 2 (o pedido 52: 2% de
 * perda, a latência de 15 a 80 ms e o jitter de 15 ms). relogio (o cpu_ticks do EE, ou 0): o pior quadro do que o jogo
 * faz (receber e desenhar o outro) tem de ficar abaixo de 1 ms (os 60 fps). 1 = certo. */
int Rede_TesteCaos(int perfil, unsigned int (*relogio)(void), char *msg, int max);
/* REDELOTE: a troca juntada (um envio e uma leitura a cada REDE_ENVIO quadros) numa sala de 4 por 600 quadros: as
 * trocas contadas, os bytes por segundo (o teto de 48 KB/s), o bloco alinhado a 64 bytes e o lote cheio descartando. */
int Rede_TesteLote(char *msg, int max);

#endif
