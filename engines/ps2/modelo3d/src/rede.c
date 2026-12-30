#include "rede.h"
#include "rede_pacote.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

/* ------------------------------------------------------------------ o REDE.CFG (sempre compilado) */

void Rede_CfgPadrao(RedeCfg *c)
{
    memset(c, 0, sizeof *c);
    c->dhcp = 1;
    static const unsigned char ip[4] = { 192, 168, 0, 80 }, m[4] = { 255, 255, 255, 0 }, r[4] = { 192, 168, 0, 1 };
    memcpy(c->ip, ip, 4);
    memcpy(c->mascara, m, 4);
    memcpy(c->roteador, r, 4);
    c->porta = REDE_PORTA;
    strcpy(c->nome, "JOGADOR");
}

static int Ip(char *o, int max, const char *nome, const unsigned char *ip)
{
    return snprintf(o, (size_t)max, "%s=%d.%d.%d.%d\n", nome, ip[0], ip[1], ip[2], ip[3]);
}

static const char *Rede_CfgVelocidade(int v);

int Rede_CfgTexto(const RedeCfg *c, char *out, int max)
{
    int n = snprintf(out, (size_t)max, "# REDE.CFG do jogo online (dhcp=1: o roteador da o IP)\ndhcp=%d\n", c->dhcp ? 1 : 0);
    n += Ip(out + n, max - n, "ip", c->ip);
    n += Ip(out + n, max - n, "mascara", c->mascara);
    n += Ip(out + n, max - n, "roteador", c->roteador);
    n += Ip(out + n, max - n, "servidor", c->servidor);
    n += snprintf(out + n, (size_t)(max - n), "porta=%d\nnome=%s\n", c->porta, c->nome);
    n += Ip(out + n, max - n, "dns", c->dns);
    n += Ip(out + n, max - n, "dns2", c->dns2);
    n += snprintf(out + n, (size_t)(max - n), "velocidade=%s\n", Rede_CfgVelocidade(c->velocidade));
    return n < max ? n : max - 1;
}

const char *Rede_NomeVelocidade(int v)
{
    static const char *const n[] = { "AUTO", "10", "10 FULL", "100", "100 FULL" };
    return v >= 0 && v < REDE_VELOCIDADES ? n[v] : "?";
}

static const char *Rede_CfgVelocidade(int v)
{
    static const char *const n[] = { "auto", "10", "10full", "100", "100full" };
    return v >= 0 && v < REDE_VELOCIDADES ? n[v] : "auto";
}

int Rede_LerIp(const char *s, unsigned char *ip)
{
    int v[4], k = 0;
    for (; k < 4; k++) {
        char *fim;
        long x = strtol(s, &fim, 10);
        if (fim == s || x < 0 || x > 255) return 0;
        v[k] = (int)x;
        s = fim;
        if (k < 3) {
            if (*s != '.') return 0;
            s++;
        }
    }
    if (*s && *s != '\r' && *s != '\n' && *s != ' ') return 0;
    for (k = 0; k < 4; k++) ip[k] = (unsigned char)v[k];
    return 1;
}

int Rede_CfgLer(RedeCfg *c, const char *txt, int n)
{
    Rede_CfgPadrao(c);
    int tem_servidor = 0;
    char linha[80];
    for (int i = 0; i < n;) {
        int k = 0;
        while (i < n && txt[i] != '\n') {
            if (k < (int)sizeof linha - 1) linha[k++] = txt[i];
            i++;
        }
        i++;
        while (k > 0 && (linha[k - 1] == '\r' || linha[k - 1] == ' ')) k--;
        linha[k] = 0;
        char *igual = strchr(linha, '=');
        if (linha[0] == '#' || !igual) continue;
        *igual = 0;
        const char *v = igual + 1;
        unsigned char ip[4];
        if (strcmp(linha, "dhcp") == 0) c->dhcp = atoi(v) != 0;
        else if (strcmp(linha, "ip") == 0 && Rede_LerIp(v, ip)) memcpy(c->ip, ip, 4);
        else if (strcmp(linha, "mascara") == 0 && Rede_LerIp(v, ip)) memcpy(c->mascara, ip, 4);
        else if (strcmp(linha, "roteador") == 0 && Rede_LerIp(v, ip)) memcpy(c->roteador, ip, 4);
        else if (strcmp(linha, "servidor") == 0 && Rede_LerIp(v, ip)) {
            memcpy(c->servidor, ip, 4);
            tem_servidor = ip[0] != 0;
        } else if (strcmp(linha, "porta") == 0) {
            int p = atoi(v);
            if (p > 0 && p < 65536) c->porta = p;
        } else if (strcmp(linha, "nome") == 0 && v[0]) {
            strncpy(c->nome, v, sizeof c->nome - 1);
            c->nome[sizeof c->nome - 1] = 0;
        } else if (strcmp(linha, "dns") == 0 && Rede_LerIp(v, ip)) memcpy(c->dns, ip, 4);
        else if (strcmp(linha, "dns2") == 0 && Rede_LerIp(v, ip)) memcpy(c->dns2, ip, 4);
        else if (strcmp(linha, "velocidade") == 0) {
            for (int k = 0; k < REDE_VELOCIDADES; k++)
                if (strcmp(v, Rede_CfgVelocidade(k)) == 0) c->velocidade = k; /* o nome estranho fica o padrão (auto) */
        }
    }
    return tem_servidor;
}

int Rede_TesteCfg(char *msg, int max)
{
    int erros = 0;
    RedeCfg a, b;
    Rede_CfgPadrao(&a);
    a.dhcp = 0;
    static const unsigned char ip[4] = { 10, 0, 0, 77 }, srv[4] = { 10, 0, 0, 252 };
    memcpy(a.ip, ip, 4);
    memcpy(a.servidor, srv, 4);
    a.porta = 47251;
    strcpy(a.nome, "FAROLEIRO");
    /* RM5: o DNS do IP fixo e a velocidade da placa */
    static const unsigned char dns[4] = { 1, 1, 1, 1 }, dns2[4] = { 8, 8, 8, 8 };
    memcpy(a.dns, dns, 4);
    memcpy(a.dns2, dns2, 4);
    a.velocidade = REDE_VEL_100_FULL;
    char t[400];
    int n = Rede_CfgTexto(&a, t, sizeof t);
    int ok = Rede_CfgLer(&b, t, n);
    erros += !ok || memcmp(&a, &b, sizeof a) != 0;
    /* o que o usuário pode ter estragado: linha sem "=", IP com 256, porta 0, CRLF do Windows; o resto fica */
    static const char ruim[] = "lixo\r\ndhcp=0\r\nip=192.0.2.256\r\nservidor=192.168.1.9\r\nporta=0\r\nnome=ANA\r\n";
    ok = Rede_CfgLer(&b, ruim, (int)sizeof ruim - 1);
    erros += !ok || b.dhcp != 0 || b.ip[3] != 80 || b.servidor[0] != 192 || b.servidor[3] != 9 || b.porta != REDE_PORTA || strcmp(b.nome, "ANA") != 0;
    /* sem o servidor: avisa (0) */
    erros += Rede_CfgLer(&b, "dhcp=1\n", 7) != 0;
    /* RM5: a velocidade estranha fica a automática; o DNS com 300 recusado; o REDE.CFG antigo (sem as linhas novas) lido */
    static const char vel[] = "servidor=192.0.2.1\nvelocidade=1000full\ndns=300.1.1.1\n";
    ok = Rede_CfgLer(&b, vel, (int)sizeof vel - 1);
    int vel_ok = ok && b.velocidade == REDE_VEL_AUTO && b.dns[0] == 0;
    static const char vel10[] = "servidor=192.0.2.1\nvelocidade=10\n";
    vel_ok &= Rede_CfgLer(&b, vel10, (int)sizeof vel10 - 1) && b.velocidade == REDE_VEL_10 && strcmp(Rede_NomeVelocidade(b.velocidade), "10") == 0;
    erros += !vel_ok;
    snprintf(msg, (size_t)max, "o REDE.CFG de ida e volta (%d bytes: IP fixo, DNS 1.1.1.1 e 8.8.8.8, 100 FULL, servidor, porta, nome) igual; o IP 256, a porta 0, "
             "a velocidade 1000full e o DNS 300 recusados, o CRLF aceito; sem servidor avisa", n);
    return erros == 0;
}

/* ------------------------------------------------------------------ a pilha (só no build com REDE=sim) */

static int s_estado = REDE_DESLIGADA;
static char s_msg[96] = "a rede nao foi ligada";
static unsigned char s_ip[4];
#ifdef PS2_REDE
static int s_ps2link;
static int s_sock = -1, s_quadro_ip;
static int s_iop_antes = -1, s_iop_depois = -1; /* o maior bloco livre do IOP antes e depois dos módulos (KB) */
static int IopMaiorBloco(void);
static RedeCfg s_cfg;
#endif
static unsigned int s_custo_soma, s_custo_pior, s_custo_n;

const char *Rede_NomeEstado(int e)
{
    static const char *const n[] = { "desligada", "esperando o IP", "pronta", "erro", "sem placa de rede", "sem suporte", "sem cabo" };
    return e >= 0 && e <= REDE_SEM_CABO ? n[e] : "?";
}

int Rede_Estado(void) { return s_estado; }
const char *Rede_Mensagem(void) { return s_msg; }
void Rede_MeuIp(unsigned char ip[4]) { memcpy(ip, s_ip, 4); }

void Rede_Custo(int *media_us, int *pior_us, int *chamadas)
{
    /* o EE roda a 294,912 MHz: us = ciclos / 295 */
    if (media_us) *media_us = s_custo_n ? (int)(s_custo_soma / s_custo_n / 295) : 0;
    if (pior_us) *pior_us = (int)(s_custo_pior / 295);
    if (chamadas) *chamadas = (int)s_custo_n;
}

#ifndef PS2_REDE

int Rede_Ligar(const RedeCfg *c)
{
    (void)c;
    s_estado = REDE_SEM_SUPORTE;
    snprintf(s_msg, sizeof s_msg, "o jogo foi compilado sem a rede (\"online\": false no ps2projeto.json)");
    return s_estado;
}
void Rede_Quadro(int quadro) { (void)quadro; }
int Rede_Mandar(const unsigned char *b, int n)
{
    (void)b;
    (void)n;
    return 0;
}
int Rede_Receber(unsigned char *b, int max)
{
    (void)b;
    (void)max;
    return 0;
}
void Rede_Desligar(void) {}
int Rede_TesteIop(const unsigned char *servidor, char *msg, int max)
{
    (void)servidor;
    snprintf(msg, (size_t)max, "o jogo foi compilado sem a rede (REDE=nao)");
    return -2;
}
int Rede_TesteDns(const char *host, unsigned char ip[4])
{
    (void)host;
    memset(ip, 0, 4);
    return -2;
}
int Rede_DiagRecepcao(int jeito, char *msg, int max)
{
    (void)jeito;
    snprintf(msg, (size_t)max, "o jogo foi compilado sem a rede (REDE=nao)");
    return -2;
}

#else

#include <kernel.h>
#include <sifrpc.h>
#include <loadfile.h>
#include <smod.h>
#include <timer.h>
#include <ps2ips.h>
#include <netman.h>
#include <iopheap.h>
#include <fcntl.h>
#include <ps2sdkapi.h>
#include <unistd.h>

/* os módulos do IOP, dentro do ELF (o Makefile faz os build/<nome>_irx.c pelo bin2c) */
extern unsigned char ps2dev9_irx[], netman_irx[], smap_irx[], ps2ipnm_irx[], ps2ips_irx[];
extern unsigned int size_ps2dev9_irx, size_netman_irx, size_smap_irx, size_ps2ipnm_irx, size_ps2ips_irx;

static int Carregar(const char *nome, unsigned char *irx, unsigned int tam, int nargs, const char *args)
{
    int r = 0, id = SifExecModuleBuffer(irx, tam, (u32)nargs, args, &r);
    if (id < 0) {
        snprintf(s_msg, sizeof s_msg, "o IOP recusou o %s (%d)", nome, id);
        return -1;
    }
    return r; /* 0 = ficou no IOP; 1 = terminou sem ficar (o ps2dev9 sem a placa) */
}

static int Carregado(const char *nome)
{
    smod_mod_info_t m;
    return smod_get_mod_by_name(nome, &m) != 0;
}

static void IpTexto(char *o, const unsigned char *ip) { sprintf(o, "%d.%d.%d.%d", ip[0], ip[1], ip[2], ip[3]); }

/* o NetManInit do EE (para perguntar o cabo e mudar a velocidade): -1 não tentado, 0 falhou, 1 pronto */
static int s_link_ok = -1;
/* RM6: 1 = o DHCP não deu DNS e o roteador virou o DNS */
static int s_dns_do_roteador;

/* o DNS e o "gethostbyname" do TCP/IP no IOP (libps2ips): sem declaração nos cabeçalhos do ps2sdk */
extern void ps2ipc_dns_setserver(u8 numdns, const ip_addr_t *dnsserver);
extern const ip_addr_t *ps2ipc_dns_getserver(u8 numdns);

/* o DNS que a pilha do IOP tem agora (o do DHCP ou o do REDE.CFG), em "a.b.c.d"; "nenhum" se 0.0.0.0 ou sem resposta */
static void DnsAtual(char *o, int max)
{
    const ip_addr_t *d = ps2ipc_dns_getserver(0);
    unsigned char b[4] = { 0, 0, 0, 0 };
    if (d) memcpy(b, d, 4);
    if (!b[0]) snprintf(o, (size_t)max, "nenhum");
    else snprintf(o, (size_t)max, "%d.%d.%d.%d", b[0], b[1], b[2], b[3]);
}
extern struct hostent *ps2ipc_gethostbyname(const char *nome);

int Rede_TesteDns(const char *host, unsigned char ip[4])
{
    memset(ip, 0, 4);
    if (s_estado != REDE_PRONTA) return 0;
    struct hostent *h = ps2ipc_gethostbyname(host);
    if (!h || !h->h_addr_list || !h->h_addr_list[0]) return 0;
    memcpy(ip, h->h_addr_list[0], 4);
    return 1;
}

/* RM5: a velocidade da placa pelo netman (o PHYCONFIG do sceNtgui2); a automática não mexe */
static void AplicarVelocidade(int v)
{
    static const int modo[REDE_VELOCIDADES] = { NETMAN_NETIF_ETH_LINK_MODE_AUTO, NETMAN_NETIF_ETH_LINK_MODE_10M_HDX,
                                                NETMAN_NETIF_ETH_LINK_MODE_10M_FDX, NETMAN_NETIF_ETH_LINK_MODE_100M_HDX,
                                                NETMAN_NETIF_ETH_LINK_MODE_100M_FDX };
    if (v <= REDE_VEL_AUTO || v >= REDE_VELOCIDADES) return;
    if (s_link_ok < 0) s_link_ok = NetManInit() == 0;
    if (s_link_ok) NetManSetLinkMode(modo[v]);
}

/* RM5: o DNS do IP fixo (com o DHCP, o roteador manda o dele) */
static void AplicarDns(const RedeCfg *c)
{
    const unsigned char *d[2] = { c->dns, c->dns2 };
    for (int k = 0; k < 2; k++) {
        if (!d[k][0]) continue;
        ip_addr_t a;
        memset(&a, 0, sizeof a);
        memcpy(&a, d[k], 4);
        ps2ipc_dns_setserver((u8)k, &a);
    }
}

int Rede_Ligar(const RedeCfg *c)
{
    if (s_estado == REDE_PRONTA || s_estado == REDE_ESPERANDO_IP) return s_estado;
    s_cfg = *c;
    s_ps2link = Carregado("TCP/IP Stack"); /* o ps2link (ou outro programa) já ligou a rede no IOP */
    s_iop_antes = s_ps2link ? -1 : IopMaiorBloco();
    if (!s_ps2link) {
        int r = Carregar("ps2dev9.irx", ps2dev9_irx, size_ps2dev9_irx, 0, 0);
        if (r != 0) {
            s_estado = r > 0 ? REDE_SEM_PLACA : REDE_ERRO;
            if (r > 0) snprintf(s_msg, sizeof s_msg, "sem o adaptador de rede (o DEV9 nao achou a placa)");
            return s_estado;
        }
        /* o ps2ip-nm recebe o IP, a máscara e o roteador: o fixo, ou com DHCP um endereço provisório (como o ps2ip.h do
         * ps2sdk pede), que o DHCP troca depois do ps2ip_setconfig */
        static const unsigned char prov_ip[4] = { 169, 254, 0, 1 }, prov_m[4] = { 255, 255, 0, 0 }, zero[4] = { 0, 0, 0, 0 };
        char args[64];
        int n = 0;
        IpTexto(args + n, c->dhcp ? prov_ip : c->ip);
        n += (int)strlen(args + n) + 1;
        IpTexto(args + n, c->dhcp ? prov_m : c->mascara);
        n += (int)strlen(args + n) + 1;
        IpTexto(args + n, c->dhcp ? zero : c->roteador);
        n += (int)strlen(args + n) + 1;
        if (Carregar("netman.irx", netman_irx, size_netman_irx, 0, 0) != 0) {
            s_estado = REDE_ERRO;
            return s_estado;
        }
        /* o smap que não fica no IOP: a baia existe, mas sem o chip de rede (o PCSX2 com a ethernet desligada) */
        r = Carregar("smap.irx", smap_irx, size_smap_irx, 0, 0);
        if (r != 0) {
            s_estado = r > 0 ? REDE_SEM_PLACA : REDE_ERRO;
            if (r > 0) snprintf(s_msg, sizeof s_msg, "sem o adaptador de rede (o SMAP nao achou o chip da ethernet)");
            return s_estado;
        }
        if (Carregar("ps2ip-nm.irx", ps2ipnm_irx, size_ps2ipnm_irx, n, args) != 0) {
            s_estado = REDE_ERRO;
            return s_estado;
        }
    }
    if (!Carregado("TCP/IP_Stack_RPC") && Carregar("ps2ips.irx", ps2ips_irx, size_ps2ips_irx, 0, 0) != 0) {
        s_estado = REDE_ERRO;
        return s_estado;
    }
    if (ps2ip_init() < 0) {
        s_estado = REDE_ERRO;
        snprintf(s_msg, sizeof s_msg, "a ponte do EE com o TCP/IP do IOP (ps2ip_init) falhou");
        return s_estado;
    }
    if (!s_ps2link) {
        t_ip_info info;
        memset(&info, 0, sizeof info);
        strcpy(info.netif_name, "sm0");
        if (ps2ip_getconfig("sm0", &info) < 0) {
            s_estado = REDE_ERRO;
            snprintf(s_msg, sizeof s_msg, "o TCP/IP nao achou a placa (sm0)");
            return s_estado;
        }
        info.dhcp_enabled = c->dhcp ? 1 : 0;
        if (!c->dhcp) {
            memcpy(&info.ipaddr, c->ip, 4);
            memcpy(&info.netmask, c->mascara, 4);
            memcpy(&info.gw, c->roteador, 4);
        }
        ps2ip_setconfig(&info);
        if (!c->dhcp) AplicarDns(c);
        AplicarVelocidade(c->velocidade);
    }
    s_iop_depois = s_ps2link ? -1 : IopMaiorBloco();
    s_estado = REDE_ESPERANDO_IP;
    s_quadro_ip = -1;
    snprintf(s_msg, sizeof s_msg, "%s", s_ps2link ? "pelo ps2link (a rede que ja estava ligada)" : (c->dhcp ? "esperando o DHCP" : "IP fixo"));
    return s_estado;
}

static void AbrirSocket(void)
{
    s_sock = socket(AF_INET, SOCK_DGRAM, IPPROTO_UDP);
    if (s_sock < 0) {
        s_estado = REDE_ERRO;
        snprintf(s_msg, sizeof s_msg, "o socket UDP nao abriu (%d)", s_sock);
        return;
    }
    /* sem esperar: o recvfrom volta na hora se não chegou nada. O FIONBIO com o 1 do lwIP: o fcntl(O_NONBLOCK) mandava o
     * O_NONBLOCK do newlib (0x4000), que o lwIP do IOP não entende (o dele é 1, tcpip.h), e o socket ficava bloqueante (o
     * jogo travava no recvfrom: achado no ES2, 19/11, no PCSX2 com a rede do gate) */
    {
        unsigned long sem_espera = 1;
        _ps2sdk_ioctl(s_sock, FIONBIO, &sem_espera);
    }
    s_estado = REDE_PRONTA;
}

/* a troca com o servidor (o lote, item 52): um sendto com tudo o que esperava e um recvfrom, a cada REDE_ENVIO quadros;
 * os buffers são o bloco fixo alinhado a 64 bytes do lote (o SIF copia de lá) */
static RedeLote s_lote __attribute__((aligned(64)));

static void Medir(unsigned int t0)
{
    unsigned int d = cpu_ticks() - t0;
    s_custo_soma += d;
    s_custo_n++;
    if (d > s_custo_pior) s_custo_pior = d;
}

static int SocketEnviar(const unsigned char *b, int n)
{
    struct sockaddr_in a;
    memset(&a, 0, sizeof a);
    a.sin_family = AF_INET;
    a.sin_port = htons((unsigned short)s_cfg.porta);
    memcpy(&a.sin_addr, s_cfg.servidor, 4);
    unsigned int t0 = cpu_ticks();
    int r = sendto(s_sock, b, (size_t)n, 0, (struct sockaddr *)&a, sizeof a);
    Medir(t0);
    return r;
}

/* RM6 (23/11, DT-494): o que o recvfrom viu, para o REDEIOP dizer se a resposta nem chegou ao PS2 ou chegou e foi
 * descartada (no console e no PCSX2 o OLA chegou ao servidor do PC e a resposta não voltou ao jogo) */
static int s_rx_ok, s_rx_fora, s_rx_tam, s_rx_erro = 1, s_rx_porta, s_rx_familia;
static unsigned char s_rx_de[4], s_rx_primeiro[REDE_PACOTE];
static int s_rx_tem_primeiro;

static int SocketLer(unsigned char *b, int max)
{
    struct sockaddr_in de;
    socklen_t tam = sizeof de;
    memset(&de, 0, sizeof de);
    unsigned int t0 = cpu_ticks();
    int r = recvfrom(s_sock, b, (size_t)max, 0, (struct sockaddr *)&de, &tam);
    Medir(t0);
    if (r <= 0) {
        if (r < 0) s_rx_erro = r;
        return 0;
    }
    s_rx_tam = r;
    if (!s_rx_tem_primeiro) {
        memcpy(s_rx_primeiro, b, REDE_PACOTE);
        s_rx_tem_primeiro = 1;
    }
    memcpy(s_rx_de, &de.sin_addr, 4);
    s_rx_porta = ntohs(de.sin_port);
    s_rx_familia = de.sin_family;
    /* de outro endereço: fora (só o servidor da configuração fala com o jogo). RM6 (23/11, no SCPH-90006): o recvfrom do
     * libps2ips não devolve o remetente (vem 0.0.0.0:0, família 0: 30 respostas certas do servidor descartadas assim, no
     * console e no PCSX2); o endereço zerado é "não informado" e passa, o endereço informado continua conferido */
    static const unsigned char zero[4] = { 0, 0, 0, 0 };
    int sem_remetente = memcmp(&de.sin_addr, zero, 4) == 0 && de.sin_port == 0;
    if (r % REDE_PACOTE != 0 || (!sem_remetente && (memcmp(&de.sin_addr, s_cfg.servidor, 4) != 0 || ntohs(de.sin_port) != s_cfg.porta))) {
        s_rx_fora++;
        return 0;
    }
    s_rx_ok++;
    return r;
}

/* o cabo (o "link" da placa, pelo netman do IOP): uma pergunta por segundo; sem cabo, a rede para sem travar o jogo */
static void ConferirCabo(int quadro)
{
    if (quadro % 60 != 0) return;
    if (s_link_ok < 0) s_link_ok = NetManInit() == 0;
    if (!s_link_ok) return;
    if (NetManIoctl(NETMAN_NETIF_IOCTL_GET_LINK_STATUS, NULL, 0, NULL, 0) != NETMAN_NETIF_ETH_LINK_STATE_UP) {
        s_estado = REDE_SEM_CABO;
        snprintf(s_msg, sizeof s_msg, "o cabo de rede saiu (ou o roteador desligou)");
    }
}

void Rede_Quadro(int quadro)
{
    if (s_estado == REDE_SEM_CABO) {
        /* o cabo voltou: a rede segue (o lobby decide se fala de novo com o servidor) */
        if (quadro % 60 == 0 && s_link_ok > 0 && NetManIoctl(NETMAN_NETIF_IOCTL_GET_LINK_STATUS, NULL, 0, NULL, 0) == NETMAN_NETIF_ETH_LINK_STATE_UP) {
            s_estado = REDE_PRONTA;
            snprintf(s_msg, sizeof s_msg, "o cabo voltou");
        }
        return;
    }
    if (s_estado == REDE_PRONTA) {
        ConferirCabo(quadro);
        if (s_estado == REDE_PRONTA && quadro % REDE_ENVIO == 0) Lote_Trocar(&s_lote, SocketEnviar, SocketLer);
        return;
    }
    if (s_estado != REDE_ESPERANDO_IP) return;
    if (s_quadro_ip < 0) s_quadro_ip = quadro;
    if ((quadro - s_quadro_ip) % 30 != 0) return; /* o getconfig é uma RPC: 2 vezes por segundo */
    t_ip_info info;
    memset(&info, 0, sizeof info);
    if (ps2ip_getconfig("sm0", &info) >= 0) {
        memcpy(s_ip, &info.ipaddr, 4);
        int pronto = (s_ip[0] | s_ip[1] | s_ip[2] | s_ip[3]) != 0 && (!info.dhcp_enabled || info.dhcp_status == DHCP_STATE_BOUND);
        if (pronto) {
            /* RM6: o DHCP sem DNS (o PCSX2 com a rede em Sockets deu "DNS nenhum", 23/11): o roteador vira o DNS (quase
             * todo roteador responde DNS, e o do PCSX2 também); o DNS do REDE.CFG, se tem, já foi posto no Rede_Ligar */
            if (!s_ps2link && info.dhcp_enabled) {
                char d[20];
                DnsAtual(d, sizeof d);
                unsigned char gw[4];
                memcpy(gw, &info.gw, 4);
                if (strcmp(d, "nenhum") == 0 && gw[0]) {
                    ip_addr_t a;
                    memset(&a, 0, sizeof a);
                    memcpy(&a, gw, 4);
                    ps2ipc_dns_setserver(0, &a);
                    s_dns_do_roteador = 1;
                }
            }
            AbrirSocket();
            if (s_estado == REDE_PRONTA) {
                char t[16];
                IpTexto(t, s_ip);
                snprintf(s_msg, sizeof s_msg, "IP %s (%s)", t, s_ps2link ? "do ps2link" : (info.dhcp_enabled ? "DHCP" : "fixo"));
                memset(&s_lote, 0, sizeof s_lote);
            }
            return;
        }
    }
    if (quadro - s_quadro_ip > 15 * 60) {
        s_estado = REDE_ERRO;
        snprintf(s_msg, sizeof s_msg, "%s", s_cfg.dhcp ? "o DHCP nao respondeu em 15 s (o cabo? o roteador?)" : "a placa nao ficou pronta em 15 s (o cabo?)");
    }
}

int Rede_Mandar(const unsigned char *b, int n)
{
    if (s_estado != REDE_PRONTA || n != REDE_PACOTE) return 0;
    return Lote_Por(&s_lote, b); /* sai na próxima troca */
}

int Rede_Receber(unsigned char *b, int max)
{
    if (s_estado != REDE_PRONTA || max < REDE_PACOTE) return 0;
    return Lote_Pegar(&s_lote, b);
}

/* o maior bloco que o IOP ainda dá (a busca pelo tamanho, alocando e soltando), em KB: o orçamento da rede é a diferença
 * de antes para depois dos módulos (o ps2sdk não tem como perguntar a memória livre do IOP) */
static int IopMaiorBloco(void)
{
    static int pronto;
    if (!pronto) pronto = SifInitIopHeap() >= 0;
    int lo = 0, hi = 2048; /* em KB */
    while (lo < hi) {
        int meio = (lo + hi + 1) / 2;
        void *p = SifAllocIopHeap(meio * 1024);
        if (p) {
            SifFreeIopHeap(p);
            lo = meio;
        } else hi = meio - 1;
    }
    return lo;
}

/* REDEIOP (o build REDE_TESTE, a rodada do PCSX2 com rede): liga a rede pelo DHCP, espera o IP (até 15 s), manda o OLA
 * do jogo online para o servidor do PC (o ps1cli ps2 servidor que o gate abriu) e espera o número do jogador, com o ping
 * e o custo das chamadas pela RPC. */
static void Esperar1Quadro(void)
{
    unsigned int t0 = cpu_ticks();
    while (cpu_ticks() - t0 < 294912000u / 60u) {}
}

int Rede_TesteIop(const unsigned char *servidor, char *msg, int max)
{
    RedeCfg c;
    Rede_CfgPadrao(&c);
    memcpy(c.servidor, servidor, 4);
    strcpy(c.nome, "REDEIOP");
    int q = 0;
    unsigned int t0 = cpu_ticks();
    int e = Rede_Ligar(&c);
    unsigned int t_mod = (cpu_ticks() - t0) / 294912u;
    if (e == REDE_SEM_PLACA || e == REDE_ERRO) {
        snprintf(msg, (size_t)max, "%s", s_msg);
        return e == REDE_SEM_PLACA ? -1 : 0;
    }
    while (Rede_Estado() == REDE_ESPERANDO_IP) {
        Rede_Quadro(q++);
        Esperar1Quadro();
    }
    if (Rede_Estado() != REDE_PRONTA) {
        snprintf(msg, (size_t)max, "os modulos em %u ms; %s", t_mod, s_msg);
        return 0;
    }
    int q_ip = q;
    static RedeCanal canal;
    Canal_Iniciar(&canal);
    RedePacote p;
    memset(&p, 0, sizeof p);
    p.tipo = RP_OLA;
    p.de = REDE_SEM_ID;
    memcpy(p.d, c.nome, 7);
    Canal_Enviar(&canal, &p, 1, q);
    unsigned char b[REDE_PACOTE];
    Rede_Montar(&p, b);
    Rede_Mandar(b, REDE_PACOTE);
    int id = -1, q_ola = q;
    for (int k = 0; k < 5 * 60 && id < 0; k++, q++) {
        RedePacote r;
        Rede_Quadro(q); /* a troca juntada (a cada REDE_ENVIO quadros) */
        int n = Rede_Receber(b, sizeof b);
        if (n > 0 && Canal_Receber(&canal, b, n, &r, q) && r.tipo == RP_OLA) id = r.d[0];
        while (Canal_Reenviar(&canal, &r, q)) {
            Rede_Montar(&r, b);
            Rede_Mandar(b, REDE_PACOTE);
        }
        Esperar1Quadro();
    }
    /* o TCHAU, para o servidor soltar o número */
    memset(&p, 0, sizeof p);
    p.tipo = RP_TCHAU;
    p.de = (unsigned char)id;
    Canal_Enviar(&canal, &p, 1, q);
    Rede_Montar(&p, b);
    Rede_Mandar(b, REDE_PACOTE);
    for (int k = 0; k < REDE_ENVIO; k++) Rede_Quadro(q++);
    int media, pior, n;
    Rede_Custo(&media, &pior, &n);
    int iop = s_iop_antes >= 0 && s_iop_depois >= 0 ? s_iop_antes - s_iop_depois : -1;
    char dns[40];
    DnsAtual(dns, sizeof dns); /* RM6: o DNS que o DHCP deu (o HTTPS precisa dele) */
    if (s_dns_do_roteador) strncat(dns, " (o roteador)", sizeof dns - strlen(dns) - 1);
    snprintf(msg, (size_t)max, "%s em %d quadros, DNS %s; modulos em %u ms (IOP %d KB); o servidor %d.%d.%d.%d %s em %d quadros; RPC media %d us, pior %d us (%d)",
             s_msg, q_ip, dns, t_mod, iop, servidor[0], servidor[1], servidor[2], servidor[3], id >= 0 ? "deu o numero" : "NAO respondeu",
             q - q_ola, media, pior, n);
    if (id < 0) {
        /* RM6: o que o recvfrom viu (aceitos, descartados pelo filtro, o último datagrama e o último erro) */
        size_t u = strlen(msg);
        if (u < (size_t)max)
            snprintf(msg + u, (size_t)max - u, "; recvfrom: %d aceitos, %d descartados (ultimo %d bytes de %d.%d.%d.%d:%d familia %d), ultimo retorno %d; %d trocas, saida %u bytes",
                     s_rx_ok, s_rx_fora, s_rx_tam, s_rx_de[0], s_rx_de[1], s_rx_de[2], s_rx_de[3], s_rx_porta, s_rx_familia, s_rx_erro,
                     s_lote.trocas, s_lote.bytes_saida);
        /* o canal (quebrados = o CRC ou a versão não bateram) e os bytes do 1º datagrama, para comparar com o do PC */
        u = strlen(msg);
        if (u < (size_t)max)
            snprintf(msg + u, (size_t)max - u, "; canal %d aceitos, %d quebrados, %d repetidos; 1o:", canal.aceitos, canal.quebrados, canal.repetidos);
        for (int k = 0; k < REDE_PACOTE && s_rx_tem_primeiro; k++) {
            u = strlen(msg);
            if (u + 3 < (size_t)max) snprintf(msg + u, (size_t)max - u, "%02x", s_rx_primeiro[k]);
        }
    }
    return id >= 0 && iop <= 384;
}

void Rede_Desligar(void)
{
    if (s_sock >= 0) close(s_sock);
    s_sock = -1;
    if (s_estado == REDE_PRONTA || s_estado == REDE_ESPERANDO_IP) s_estado = REDE_DESLIGADA;
    snprintf(s_msg, sizeof s_msg, "desligada pelo jogo");
}

/* RM6 (23/11, o teste no console de uma vez só): o mesmo OLA por quatro jeitos de receber, cada um num socket novo (o
 * servidor vê um jogador novo a cada um): 0 = o recvfrom no bloco alinhado de 512 (o jeito do jogo), 1 = o recvfrom na
 * memória sem cache (o mesmo bloco pelo UNCACHED_SEG), 2 = o recv sem o remetente, 3 = o recvfrom num bloco de 32 bytes.
 * Para cada um: quantos datagramas, os bytes do 1º, e se o pacote é bom (a versão e o CRC) e traz o número do jogador. */
static unsigned char s_diag_buf[512] __attribute__((aligned(64)));

int Rede_DiagRecepcao(int jeito, char *msg, int max)
{
    static const char *nomes[4] = { "recvfrom 512 com cache", "recvfrom 512 sem cache", "recv sem remetente", "recvfrom 32 bytes" };
    if (jeito < 0 || jeito > 3) return 0;
    if (s_estado != REDE_PRONTA) {
        snprintf(msg, (size_t)max, "%s: a rede nao esta pronta (%s)", nomes[jeito], s_msg);
        return 0;
    }
    int s = socket(AF_INET, SOCK_DGRAM, IPPROTO_UDP);
    if (s < 0) {
        snprintf(msg, (size_t)max, "%s: o socket nao abriu (%d)", nomes[jeito], s);
        return 0;
    }
    unsigned long sem_espera = 1;
    _ps2sdk_ioctl(s, FIONBIO, &sem_espera);
    RedePacote p;
    memset(&p, 0, sizeof p);
    p.tipo = RP_OLA;
    p.de = REDE_SEM_ID;
    memcpy(p.d, "DIAG", 4);
    p.d[4] = (unsigned char)('0' + jeito);
    unsigned char saida[REDE_PACOTE] __attribute__((aligned(64)));
    Rede_Montar(&p, saida);
    struct sockaddr_in a;
    memset(&a, 0, sizeof a);
    a.sin_family = AF_INET;
    a.sin_port = htons((unsigned short)s_cfg.porta);
    memcpy(&a.sin_addr, s_cfg.servidor, 4);
    int enviado = sendto(s, saida, REDE_PACOTE, 0, (struct sockaddr *)&a, sizeof a);
    unsigned char *buf = jeito == 1 ? (unsigned char *)UNCACHED_SEG(s_diag_buf) : s_diag_buf;
    int tam = jeito == 3 ? REDE_PACOTE : (int)sizeof s_diag_buf;
    unsigned char primeiro[REDE_PACOTE];
    int datagramas = 0, bons = 0, id = -1, r1 = 0, ultimo = 0;
    memset(primeiro, 0, sizeof primeiro);
    for (int q = 0; q < 90 && id < 0; q++) {
        memset(s_diag_buf, 0xEE, sizeof s_diag_buf);
        if (jeito == 1) FlushCache(0); /* o 0xEE vai para a memória antes de ler pelo endereço sem cache */
        struct sockaddr_in de;
        socklen_t dt = sizeof de;
        int r = jeito == 2 ? recv(s, buf, (size_t)tam, 0) : recvfrom(s, buf, (size_t)tam, 0, (struct sockaddr *)&de, &dt);
        ultimo = r;
        if (r > 0) {
            if (datagramas++ == 0) {
                r1 = r;
                memcpy(primeiro, buf, r < REDE_PACOTE ? r : REDE_PACOTE);
            }
            RedePacote rp;
            for (int k = 0; k + REDE_PACOTE <= r; k += REDE_PACOTE)
                if (Rede_Ler(buf + k, REDE_PACOTE, &rp)) {
                    bons++;
                    if (rp.tipo == RP_OLA && id < 0) id = rp.d[0];
                }
            continue; /* pode ter outro na fila: lê de novo no mesmo quadro */
        }
        Esperar1Quadro();
    }
    close(s);
    int n = snprintf(msg, (size_t)max, "%s: enviado %d, %d datagramas (1o com %d bytes), %d pacotes bons, numero %d, ultimo retorno %d; 1o:",
                     nomes[jeito], enviado, datagramas, r1, bons, id, ultimo);
    for (int k = 0; k < REDE_PACOTE && datagramas && n > 0 && n + 3 < max; k++) n += snprintf(msg + n, (size_t)(max - n), "%02x", primeiro[k]);
    return id >= 0;
}

#endif
