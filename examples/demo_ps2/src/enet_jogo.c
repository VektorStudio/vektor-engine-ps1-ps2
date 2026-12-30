#include "enet_jogo.h"

#include <stdio.h>
#include <string.h>

const char *EnetJogo_NomeEstado(int e)
{
    static const char *const n[] = { "desligado", "conectando", "conectado", "servindo", "erro", "sem suporte" };
    return e >= 0 && e <= ENETJOGO_SEM_SUPORTE ? n[e] : "?";
}

#ifndef PS2_REDE

int EnetJogo_Conectar(const char *ip, int porta) { (void)ip; (void)porta; return 0; }
int EnetJogo_Servir(int porta, int jogadores) { (void)porta; (void)jogadores; return 0; }
void EnetJogo_Quadro(void) {}
int EnetJogo_Estado(void) { return ENETJOGO_SEM_SUPORTE; }
const char *EnetJogo_Mensagem(void) { return "o jogo foi compilado sem a rede (REDE=sim: o \"online\" ou o \"https\" do projeto)"; }
int EnetJogo_Jogadores(void) { return 0; }
int EnetJogo_Mandar(const void *dados, int n, int canal) { (void)dados; (void)n; (void)canal; return 0; }
int EnetJogo_Receber(void *dados, int max, int *canal, int *jogador)
{
    (void)dados; (void)max; (void)canal; (void)jogador;
    return -1;
}
void EnetJogo_Sair(void) {}

int EnetJogo_Teste(char *msg, int max)
{
    snprintf(msg, (size_t)max, "%s", EnetJogo_Mensagem());
    return -2;
}

#else

#include <stdlib.h>
#include <ps2ips.h>
#include <ps2sdkapi.h>
#include <enet/enet.h>
#include "rede.h"
#include "https.h" /* a fila de mensagens (Https_FilaPor/Https_FilaTirar, sempre compilada) */

static int s_iniciado, s_estado = ENETJOGO_DESLIGADO, s_jogadores;
static ENetHost *s_host;
static ENetPeer *s_servidor; /* no cliente */
static enet_uint32 s_inicio;
static char s_msg[112] = "";
static char s_fila[ENETJOGO_FILA];
static int s_fila_usado;
static int s_perdidas;

int EnetJogo_Estado(void) { return s_estado; }
const char *EnetJogo_Mensagem(void) { return s_msg; }
int EnetJogo_Jogadores(void) { return s_jogadores; }

static int Iniciar(void)
{
    if (!s_iniciado) s_iniciado = enet_initialize() == 0 ? 1 : -1;
    return s_iniciado == 1;
}

/* o socket do ENet sem espera: o FIONBIO com o 1 do lwIP (o O_NONBLOCK do fcntl não vale no lwIP do IOP) */
static void SemEspera(ENetHost *h)
{
    unsigned long sem_espera = 1;
    _ps2sdk_ioctl(h->socket, FIONBIO, &sem_espera);
}

static int Erro(const char *m)
{
    snprintf(s_msg, sizeof s_msg, "%s", m);
    s_estado = ENETJOGO_ERRO;
    return 0;
}

static int Preparar(void)
{
    if (s_host) EnetJogo_Sair();
    if (!Iniciar()) return Erro("o enet_initialize falhou");
    if (Rede_Estado() != REDE_PRONTA) return Erro("a rede nao esta pronta (ps2.rede_ligar antes)");
    s_fila_usado = s_perdidas = s_jogadores = 0;
    return 1;
}

/* o IP "a.b.c.d" no endereço do ENet (na ordem da rede). Não pelo enet_address_set_host_ip: ele chama o inet_aton do
 * libcglue, que a pilha do IOP não liga (o ENETTEST pegou: "192.168.0.10" recusado no PS2); a leitura é a do REDE.CFG */
static int LerIp(ENetAddress *a, const char *ip)
{
    unsigned char b[4];
    if (!Rede_LerIp(ip, b)) return 0;
    memcpy(&a->host, b, 4);
    return 1;
}

int EnetJogo_Conectar(const char *ip, int porta)
{
    ENetAddress a;
    if (!Iniciar()) return Erro("o enet_initialize falhou");
    if (porta <= 0 || porta > 65535 || !LerIp(&a, ip)) return Erro("o IP ou a porta do servidor sao invalidos");
    if (!Preparar()) return 0;
    a.port = (enet_uint16)porta;
    s_host = enet_host_create(NULL, 1, ENETJOGO_CANAIS, 0, 0);
    if (!s_host) return Erro("o enet_host_create falhou (o socket pela RPC?)");
    SemEspera(s_host);
    s_servidor = enet_host_connect(s_host, &a, ENETJOGO_CANAIS, 0);
    if (!s_servidor) return Erro("o enet_host_connect falhou");
    s_inicio = enet_time_get();
    s_estado = ENETJOGO_CONECTANDO;
    snprintf(s_msg, sizeof s_msg, "conectando a %s:%d", ip, porta);
    return 1;
}

int EnetJogo_Servir(int porta, int jogadores)
{
    ENetAddress a;
    if (porta <= 0 || porta > 65535 || jogadores < 1 || jogadores > ENETJOGO_JOGADORES) return Erro("a porta ou o numero de jogadores sao invalidos");
    if (!Preparar()) return 0;
    a.host = ENET_HOST_ANY;
    a.port = (enet_uint16)porta;
    s_host = enet_host_create(&a, (size_t)jogadores, ENETJOGO_CANAIS, 0, 0);
    if (!s_host) return Erro("o enet_host_create falhou (a porta em uso?)");
    SemEspera(s_host);
    s_estado = ENETJOGO_SERVINDO;
    snprintf(s_msg, sizeof s_msg, "servindo na porta %d (ate %d jogadores)", porta, jogadores);
    return 1;
}

void EnetJogo_Quadro(void)
{
    ENetEvent ev;
    if (!s_host) return;
    if (s_estado == ENETJOGO_CONECTANDO && enet_time_get() - s_inicio > 10000) {
        Erro("o servidor nao respondeu em 10 s");
        enet_host_destroy(s_host);
        s_host = NULL;
        return;
    }
    for (int k = 0; k < 32 && s_host && enet_host_service(s_host, &ev, 0) > 0; k++) {
        if (ev.type == ENET_EVENT_TYPE_CONNECT) {
            s_jogadores++;
            if (s_estado == ENETJOGO_CONECTANDO) {
                s_estado = ENETJOGO_CONECTADO;
                snprintf(s_msg, sizeof s_msg, "conectado ao servidor");
            }
        } else if (ev.type == ENET_EVENT_TYPE_RECEIVE) {
            char m[2 + ENETJOGO_MSG_MAX];
            int n = (int)ev.packet->dataLength;
            if (n > ENETJOGO_MSG_MAX) s_perdidas++;
            else {
                m[0] = (char)ev.channelID;
                m[1] = (char)(ev.peer - s_host->peers);
                memcpy(m + 2, ev.packet->data, (size_t)n);
                if (!Https_FilaPor(s_fila, &s_fila_usado, sizeof s_fila, m, n + 2)) s_perdidas++;
            }
            enet_packet_destroy(ev.packet);
        } else if (ev.type == ENET_EVENT_TYPE_DISCONNECT) {
            if (s_jogadores > 0) s_jogadores--;
            if (s_estado == ENETJOGO_CONECTADO || s_estado == ENETJOGO_CONECTANDO) Erro("o servidor saiu (ou recusou a ligacao)");
        }
    }
}

int EnetJogo_Mandar(const void *dados, int n, int canal)
{
    if (!s_host || n < 0 || n > ENETJOGO_MSG_MAX || canal < 0 || canal >= ENETJOGO_CANAIS) return 0;
    if (s_estado != ENETJOGO_CONECTADO && s_estado != ENETJOGO_SERVINDO) return 0;
    ENetPacket *p = enet_packet_create(dados, (size_t)n, canal == 0 ? ENET_PACKET_FLAG_RELIABLE : 0);
    if (!p) return 0;
    if (s_estado == ENETJOGO_CONECTADO) {
        if (enet_peer_send(s_servidor, (enet_uint8)canal, p) != 0) {
            enet_packet_destroy(p);
            return 0;
        }
    } else enet_host_broadcast(s_host, (enet_uint8)canal, p);
    return 1;
}

int EnetJogo_Receber(void *dados, int max, int *canal, int *jogador)
{
    char m[2 + ENETJOGO_MSG_MAX];
    int n = Https_FilaTirar(s_fila, &s_fila_usado, m, sizeof m);
    if (n < 2) return -1;
    if (canal) *canal = (unsigned char)m[0];
    if (jogador) *jogador = (unsigned char)m[1];
    n -= 2;
    if (n > max) n = max;
    memcpy(dados, m + 2, (size_t)n);
    return n;
}

void EnetJogo_Sair(void)
{
    if (!s_host) return;
    if (s_servidor && s_estado == ENETJOGO_CONECTADO) {
        enet_peer_disconnect(s_servidor, 0);
        enet_host_flush(s_host);
    }
    enet_host_destroy(s_host);
    s_host = NULL;
    s_servidor = NULL;
    s_jogadores = 0;
    s_estado = ENETJOGO_DESLIGADO;
    snprintf(s_msg, sizeof s_msg, "desligado pelo jogo");
}

int EnetJogo_Teste(char *msg, int max)
{
    if (!Iniciar()) {
        snprintf(msg, (size_t)max, "o enet_initialize falhou");
        return 0;
    }
    /* 1) o CRC-32 do ENet (o mesmo do zlib e do Ethernet) de "123456789": 0xCBF43926, na ordem da rede */
    char texto[] = "123456789";
    ENetBuffer b;
    b.data = texto;
    b.dataLength = 9;
    unsigned int crc = ENET_NET_TO_HOST_32(enet_crc32(&b, 1));
    /* 2) o endereço no ENet: os 4 bytes na ordem da rede (pelo LerIp, não pelo inet_aton do libcglue) */
    ENetAddress a;
    static const unsigned char esperado[4] = { 192, 168, 0, 10 };
    int ip_ok = LerIp(&a, "192.168.0.10") && memcmp(&a.host, esperado, 4) == 0;
    int ip_ruim = !LerIp(&a, "999.1.1.1");
    /* 3) o pacote confiável: criado, aumentado, os bytes guardados */
    ENetPacket *p = enet_packet_create("abc", 3, ENET_PACKET_FLAG_RELIABLE);
    int pac_ok = p && (p->flags & ENET_PACKET_FLAG_RELIABLE) && enet_packet_resize(p, 10) == 0 && p->dataLength == 10 &&
                 memcmp(p->data, "abc", 3) == 0;
    if (p) enet_packet_destroy(p);
    /* 4) o cliente com IP inválido recusado com o porquê (sem tocar na rede) */
    int rec = EnetJogo_Conectar("999.1.1.1", 27300) == 0 && strstr(s_msg, "invalidos") != NULL;
    s_estado = ENETJOGO_DESLIGADO;
    snprintf(msg, (size_t)max, "ENet %u.%u.%u; CRC-32 de \"123456789\" %08X (esperado CBF43926); IP 192.168.0.10 %s, 999.1.1.1 %s; "
             "pacote confiavel %s; IP invalido no cliente %s",
             ENET_VERSION_GET_MAJOR(enet_linked_version()), ENET_VERSION_GET_MINOR(enet_linked_version()),
             ENET_VERSION_GET_PATCH(enet_linked_version()), crc, ip_ok ? "certo" : "ERRADO", ip_ruim ? "recusado" : "ACEITO",
             pac_ok ? "certo" : "ERRADO", rec ? "recusado" : "ACEITO");
    return crc == 0xCBF43926u && ip_ok && ip_ruim && pac_ok && rec;
}

#endif
