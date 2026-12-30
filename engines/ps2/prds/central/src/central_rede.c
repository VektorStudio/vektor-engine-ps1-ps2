/* Central PRDS: a rede (ver central_rede.h). */
#include <tamtypes.h>
#include <kernel.h>
#include <timer.h>
#include <delaythread.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <math.h>
#include <fcntl.h>
#include <unistd.h>
#include <sifrpc.h>
#include <loadfile.h>
#include <netman.h>
#include <ps2ip.h>
#include <ps2sdkapi.h>
#include <smod.h>

#include "central_rede.h"
#include "prds_protocolo.h"

#define TICKS_MS 294912.0f /* o relógio do EE: 294,912 MHz */

extern unsigned char ps2dev9_irx[], netman_irx[], smap_irx[];
extern unsigned int size_ps2dev9_irx, size_netman_irx, size_smap_irx;
extern void *_gp;

static CentralCfg s_cfg;
static volatile RedeEstado s_estado = REDE_DESLIGADA;
static char s_link[40] = "sem link";
static float s_dhcp_s = -1.0f;
static char s_erro[96];
static int s_sock = -1;
static volatile int s_parada;

/* os pedidos: a tela põe um e acorda a thread; a thread zera s_pedido quando acaba */
enum { P_NADA, P_PING, P_LISTA, P_ARQUIVO };
static volatile int s_pedido;
static int s_ping_quantos;
static char s_arq_nome[REDE_NOME_MAX];
static char s_arq_caminho[96]; /* o arquivo de destino (o pendrive, ou o host: no gate) */
static u8 *s_arq_mem; /* ou a memória (20/11: o jogo do PC vai para o buffer alto da Central, sem o pendrive) */
static int s_arq_mem_max;
static unsigned s_arq_crc_pc;
static volatile int s_arq_feito, s_arq_total, s_arq_resultado;
static int s_sema_pedido = -1, s_sema_fila = -1;

static RedePing s_ping;
static volatile int s_lista_pronta;
static int s_lista_n;
static char s_lista_nome[REDE_LISTA_MAX][REDE_NOME_MAX];
static int s_lista_bytes[REDE_LISTA_MAX];

/* a fila da telemetria (PRDS5, 28/11): os quadros do protocolo v1 (prds_protocolo.h), o crítico na frente. Com o PC
 * que não aceita o v1 (o OLA sem a capacidade da telemetria), a linha sai crua, como antes */
#define FILA_L 200 /* a linha mais comprida */
#define CAPS_CENTRAL (PRDS_C_TELEMETRIA | PRDS_C_CAPTURA_GS | PRDS_C_BATIDA | PRDS_C_PACKBITS | PRDS_C_MEMORIA_LER)
static PrdsFila s_pfila;
static u32 s_tel_seq;
static unsigned s_caps_pc;
static volatile int s_mandadas, s_enviando;
static int s_mod_rede[3] = {-1, -1, -1}; /* os ids dos módulos da rede no IOP (a conferência do IOP) */

static u8 s_pilha[16 * 1024] __attribute__((aligned(16)));

/* ------------------------------------------------------------------ o PRDS.CFG */

void Rede_CfgPadrao(CentralCfg *c)
{
    memset(c, 0, sizeof *c);
    c->dhcp = 1;
    c->porta = REDE_PORTA_PC;
}

static int LerIp(const char *s, u8 *ip)
{
    int v[4];
    if (sscanf(s, "%d.%d.%d.%d", &v[0], &v[1], &v[2], &v[3]) != 4) return 0;
    for (int i = 0; i < 4; i++) {
        if (v[i] < 0 || v[i] > 255) return 0;
        ip[i] = (u8)v[i];
    }
    return 1;
}

/* fecha o arquivo; o jogo recebido na memória usa fd = -2 (sem arquivo) */
static void FecharArq(int fd)
{
    if (fd >= 0) close(fd);
}

int Rede_LerCfg(const char *caminho, CentralCfg *c)
{
    char buf[1024];
    Rede_CfgPadrao(c);
    int fd = open(caminho, O_RDONLY);
    if (fd < 0) return 0;
    int n = read(fd, buf, sizeof buf - 1);
    FecharArq(fd);
    if (n <= 0) return 0;
    buf[n] = 0;
    return Rede_LerCfgTexto(buf, c);
}

int Rede_LerCfgTexto(const char *texto, CentralCfg *c)
{
    char buf[1024];
    Rede_CfgPadrao(c);
    strncpy(buf, texto, sizeof buf - 1);
    buf[sizeof buf - 1] = 0;
    if (!buf[0]) return 0;
    char *linha = strtok(buf, "\r\n");
    while (linha) {
        char *ig = strchr(linha, '=');
        if (linha[0] != '#' && ig) {
            *ig = 0;
            const char *k = linha, *v = ig + 1;
            if (!strcmp(k, "dhcp")) c->dhcp = atoi(v) != 0;
            else if (!strcmp(k, "ip")) LerIp(v, c->ip);
            else if (!strcmp(k, "mascara")) LerIp(v, c->mascara);
            else if (!strcmp(k, "roteador")) LerIp(v, c->roteador);
            else if (!strcmp(k, "servidor")) c->tem_servidor = LerIp(v, c->servidor);
            else if (!strcmp(k, "porta")) c->porta = atoi(v) > 0 ? atoi(v) : REDE_PORTA_PC;
        }
        linha = strtok(NULL, "\r\n");
    }
    return 1;
}

/* ------------------------------------------------------------------ o estado */

RedeEstado Rede_Estado(void) { return s_estado; }
const char *Rede_Link(void) { return s_link; }
float Rede_SegundosDhcp(void) { return s_dhcp_s; }
const RedePing *Rede_Ping(void) { return &s_ping; }
int Rede_ListaPronta(void) { return s_lista_pronta; }
int Rede_ListaN(void) { return s_lista_n; }
const char *Rede_ListaNome(int i) { return i >= 0 && i < s_lista_n ? s_lista_nome[i] : ""; }
int Rede_ListaBytes(int i) { return i >= 0 && i < s_lista_n ? s_lista_bytes[i] : 0; }
const char *Rede_Erro(void) { return s_erro; }
int Rede_LinhasMandadas(void) { return s_mandadas; }
int Rede_Ocupada(void) { return s_pedido != P_NADA || s_estado != REDE_CONECTADA; }

void Rede_Arquivo(int *feito, int *total, int *resultado)
{
    *feito = s_arq_feito;
    *total = s_arq_total;
    *resultado = s_arq_resultado;
}

const char *Rede_EstadoTexto(void)
{
    switch (s_estado) {
    case REDE_DESLIGADA: return "desligada";
    case REDE_LIGANDO: return "ligando a placa de rede...";
    case REDE_SEM_CABO: return "sem cabo (o link não subiu)";
    case REDE_ESPERANDO_IP: return "esperando o endereço (DHCP)...";
    case REDE_SEM_IP: return "o DHCP não respondeu";
    case REDE_PROCURANDO_PC: return "procurando o PC...";
    case REDE_CONECTADA: return "conectada ao PC";
    case REDE_SEM_CFG: return "sem o PRDS.CFG (onde está o PC?)";
    }
    return "?";
}

static void Erro(const char *s)
{
    strncpy(s_erro, s, sizeof s_erro - 1);
    s_erro[sizeof s_erro - 1] = 0;
}

/* ------------------------------------------------------------------ os pedidos da tela */

static int Pedir(int p)
{
    if (s_estado != REDE_CONECTADA || s_pedido != P_NADA) return 0;
    s_pedido = p;
    SignalSema(s_sema_pedido);
    return 1;
}

int Rede_PedirPing(int quantos)
{
    if (Rede_Ocupada()) return 0;
    s_ping_quantos = quantos;
    return Pedir(P_PING);
}

int Rede_PedirLista(void)
{
    if (Rede_Ocupada()) return 0;
    s_lista_pronta = 0;
    return Pedir(P_LISTA);
}

int Rede_PedirArquivo(const char *nome, const char *caminho)
{
    if (Rede_Ocupada()) return 0;
    strncpy(s_arq_nome, nome, sizeof s_arq_nome - 1);
    s_arq_nome[sizeof s_arq_nome - 1] = 0;
    strncpy(s_arq_caminho, caminho, sizeof s_arq_caminho - 1);
    s_arq_caminho[sizeof s_arq_caminho - 1] = 0;
    s_arq_mem = NULL;
    s_arq_feito = 0;
    s_arq_total = 0;
    s_arq_resultado = 0;
    return Pedir(P_ARQUIVO);
}

unsigned Rede_ArquivoCrc(void)
{
    return s_arq_crc_pc;
}

static u32 Crc32(const u8 *d, int n);
unsigned Rede_Crc32(const void *d, int n)
{
    return Crc32((const u8 *)d, n);
}

int Rede_PedirArquivoMem(const char *nome, u8 *dst, int max)
{
    if (Rede_Ocupada()) return 0;
    strncpy(s_arq_nome, nome, sizeof s_arq_nome - 1);
    s_arq_nome[sizeof s_arq_nome - 1] = 0;
    snprintf(s_arq_caminho, sizeof s_arq_caminho, "a memoria");
    s_arq_mem = dst;
    s_arq_mem_max = max;
    s_arq_feito = 0;
    s_arq_total = 0;
    s_arq_resultado = 0;
    return Pedir(P_ARQUIVO);
}

static u32 TempoUs(void)
{
    u32 s, us;
    TimerBusClock2USec(GetTimerSystemTime(), &s, &us);
    return s * 1000000u + us;
}

static int Critica(const char *l)
{
    return strstr(l, " FAIL") != NULL || strstr(l, "PRDS:IOP reiniciado") != NULL || strstr(l, "PRDS:EXC") != NULL;
}

void Rede_Linha(const char *linha)
{
    if (s_sema_fila < 0) return;
    int n = (int)strlen(linha);
    if (n > FILA_L) n = FILA_L;
    int crit = Critica(linha);
    u8 q[PRDS_FILA_L];
    WaitSema(s_sema_fila);
    /* fila cheia: o não crítico novo se perde (a telemetria nunca segura a tela); o crítico tira o não crítico mais velho */
    int t = Prds_Montar(q, sizeof q, PRDS_CANAL_TELEMETRIA, PRDS_T_LINHA, PRDS_F_COMPRIMIDO | (crit ? PRDS_F_CRITICO : 0),
                        ++s_tel_seq, TempoUs(), (const u8 *)linha, n);
    if (t > 0) Prds_FilaPor(&s_pfila, q, t, crit);
    SignalSema(s_sema_fila);
    if (s_sema_pedido >= 0) SignalSema(s_sema_pedido);
}

void Rede_Fila(unsigned *recusados, unsigned *descartados)
{
    *recusados = s_pfila.recusados;
    *descartados = s_pfila.descartados;
}

unsigned Rede_CapsPc(void) { return s_caps_pc; }

int Rede_ConferirIop(char *l, int max)
{
    /* PRDS5: a lista dos módulos do IOP (o smod do ps2sdk, só leitura) e os da rede que a Central carregou. Se eles
     * sumiram, o IOP foi reiniciado por fora: nada da rede vale mais (a recuperação é abrir a Central de novo) */
    u32 t0 = cpu_ticks();
    smod_mod_info_t a, b;
    int n = 0, achados = 0;
    smod_mod_info_t *cur = NULL;
    while (n < 128 && smod_get_next_mod(cur, n & 1 ? &a : &b) != 0) {
        smod_mod_info_t *m = n & 1 ? &a : &b;
        for (int k = 0; k < 3; k++)
            if (s_mod_rede[k] >= 0 && m->id == (u16)s_mod_rede[k]) achados++;
        cur = m;
        n++;
    }
    float ms = (float)(cpu_ticks() - t0) / TICKS_MS;
    int carregados = s_mod_rede[0] >= 0;
    int ok = !carregados || achados == 3;
    snprintf(l, (size_t)max, "PRDS:IOP%s modulos=%d rede=%s custo_ms=%.3f medido", ok ? "" : " reiniciado", n,
             !carregados ? "nao_carregada" : (ok ? "ok" : "sumiu"), (double)ms);
    if (!ok) Erro("o IOP foi reiniciado por fora: abra a Central de novo");
    return ok;
}

/* ------------------------------------------------------------------ o socket */

static void Fechar(void)
{
    if (s_sock >= 0) closesocket(s_sock);
    s_sock = -1;
}

static int MandarTudo(const void *d, int n)
{
    const u8 *p = (const u8 *)d;
    int prazo = 3000; /* 3 s */
    while (n > 0) {
        int r = send(s_sock, p, n, 0);
        if (r > 0) {
            p += r;
            n -= r;
            continue;
        }
        if (--prazo <= 0) return 0;
        DelayThread(1000);
    }
    return 1;
}

static int Mandar(const char *s)
{
    return MandarTudo(s, (int)strlen(s));
}

/* os bytes que chegaram e ainda não foram lidos */
static u8 s_rx[2048];
static int s_rx_n;

/* recebe até n bytes (o que já está no s_rx primeiro); espera até prazo_ms. Devolve quantos (0 = prazo, -1 = caiu) */
static int Receber(u8 *d, int n, int prazo_ms)
{
    if (s_rx_n > 0) {
        int k = s_rx_n < n ? s_rx_n : n;
        memcpy(d, s_rx, (size_t)k);
        memmove(s_rx, s_rx + k, (size_t)(s_rx_n - k));
        s_rx_n -= k;
        return k;
    }
    for (int t = 0; t < prazo_ms; t++) {
        int r = recv(s_sock, d, n, 0);
        if (r > 0) return r;
        if (r == 0) return -1; /* o PC fechou */
        DelayThread(1000);
    }
    return 0;
}

/* ES18: o PC confirma cada quadro do monitor com "VISTO <número>" (a Central mostra na tela que o PC está vendo) */
static volatile u32 s_mon_visto, s_mon_visto_ticks;

/* PRDS3 (28/11): a batida. Parada e conectada, a Central manda "BATIDA <n>" a cada 2 s e o PC devolve a mesma linha;
 * sem a resposta em 6 s (o cabo solto, o PC travado: o TCP não avisa), a conexão é refeita. Os intervalos ficam abaixo
 * dos 14,5 s em que o relógio de 32 bits do EE dá a volta (a conta em u32 vale). */
#define BATIDA_A_CADA_MS 2000.0f
#define BATIDA_PRAZO_MS 6000.0f
static u32 s_bat_enviada;
static int s_bat_pendente;
static unsigned s_bat_n, s_bat_ok;
static int s_voltas = -1; /* as reconexões depois da primeira */

/* PRDS9 (28/11): a leitura da memória pelo PC, SÓ LEITURA. "LER <endereço hex> <bytes>" vira "MEM <endereço> <bytes>
 * <crc32>" e os bytes, ou "MEMERRO <motivo>". Só a RAM do EE depois do núcleo (1 MB a 32 MB) e o scratchpad, até 4 KB
 * por pedido; cada leitura vai ao registro do PC (PRDS:MEM). Nada é escrito. */
#define LER_MAX 4096u
static volatile int s_ler_pedido;
static volatile u32 s_ler_end, s_ler_n;
static unsigned s_lidas;

static int LerPermitido(u32 a, u32 n)
{
    if (n == 0 || n > LER_MAX) return 0;
    if (a >= 0x00100000u && a + n <= 0x02000000u && a + n > a) return 1;   /* a RAM do EE, fora do núcleo */
    if (a >= 0x70000000u && a + n <= 0x70004000u) return 1;               /* o scratchpad (16 KB) */
    return 0;
}

static u32 Crc32(const u8 *d, int n);

static int ResponderLer(void)
{
    u32 a = s_ler_end, n = s_ler_n;
    s_ler_pedido = 0;
    char l[96];
    if (!LerPermitido(a, n)) {
        snprintf(l, sizeof l, "MEMERRO %08X %u fora da RAM do EE (1 a 32 MB) e do scratchpad, ou acima de %u bytes\n", (unsigned)a, (unsigned)n, LER_MAX);
        return Mandar(l);
    }
    static u8 copia[LER_MAX];
    memcpy(copia, (const void *)a, n); /* a cópia: o que vai ao PC é o que o CRC cobre */
    snprintf(l, sizeof l, "MEM %08X %u %08x\n", (unsigned)a, (unsigned)n, (unsigned)Crc32(copia, (int)n));
    s_lidas++;
    return Mandar(l) && MandarTudo(copia, (int)n);
}

/* tira a próxima linha completa do s_rx (sem o '\n'); as linhas VISTO são anotadas e puladas. 1 = tirou uma linha */
static int TirarLinha(char *l, int max)
{
    for (;;) {
        int i = 0;
        while (i < s_rx_n && s_rx[i] != '\n') i++;
        if (i >= s_rx_n) return 0;
        int k = i < max - 1 ? i : max - 1;
        memcpy(l, s_rx, (size_t)k);
        l[k] = 0;
        if (k > 0 && l[k - 1] == '\r') l[k - 1] = 0;
        memmove(s_rx, s_rx + i + 1, (size_t)(s_rx_n - i - 1));
        s_rx_n -= i + 1;
        unsigned v;
        if (sscanf(l, "VISTO %u", &v) == 1) {
            s_mon_visto = v;
            s_mon_visto_ticks = cpu_ticks();
            continue;
        }
        unsigned le_n;
        if (sscanf(l, "LER %x %u", &v, &le_n) == 2) { /* PRDS9: o pedido fica para a thread responder fora de um pedido */
            s_ler_end = v;
            s_ler_n = le_n;
            s_ler_pedido = 1;
            continue;
        }
        if (sscanf(l, "BATIDA %u", &v) == 1) {
            s_bat_pendente = 0;
            if (s_bat_ok++ == 0) printf("PS2ENGINE:CENTRAL REDE BATIDA OK o PC respondeu\n");
            continue;
        }
        return 1;
    }
}

/* uma linha (sem o '\n'); 1 = leu, 0 = prazo, -1 = caiu. passo_us: a espera entre as tentativas (1 ms; abaixo disso o
 * DelayThread não dorme e a thread do lwIP, que recebe os pacotes, para de rodar) */
static int LerLinhaPasso(char *l, int max, int prazo_ms, int passo_us)
{
    u32 t0 = cpu_ticks();
    for (;;) {
        if (TirarLinha(l, max)) return 1;
        if (s_rx_n >= (int)sizeof s_rx) s_rx_n = 0; /* linha comprida demais: descarta */
        int r = recv(s_sock, s_rx + s_rx_n, (int)sizeof s_rx - s_rx_n, 0);
        if (r > 0) {
            s_rx_n += r;
            continue;
        }
        if (r == 0) return -1;
        if ((float)(cpu_ticks() - t0) / TICKS_MS > (float)prazo_ms) return 0;
        DelayThread(passo_us);
    }
}

static int LerLinha(char *l, int max, int prazo_ms)
{
    return LerLinhaPasso(l, max, prazo_ms, 1000);
}

static int Conectar(void)
{
    Fechar();
    s_rx_n = 0;
    int s = socket(AF_INET, SOCK_STREAM, 0);
    if (s < 0) return 0;
    struct sockaddr_in a;
    memset(&a, 0, sizeof a);
    a.sin_family = AF_INET;
    a.sin_port = htons((unsigned short)s_cfg.porta);
    memcpy(&a.sin_addr, s_cfg.servidor, 4);
    if (connect(s, (struct sockaddr *)&a, sizeof a) < 0) {
        closesocket(s);
        return 0;
    }
    /* sem esperar no recv: o FIONBIO com o 1 do lwIP (o O_NONBLOCK do newlib, 0x4000, não é o dele: o ES2, 19/11) */
    unsigned long sem_espera = 1;
    _ps2sdk_ioctl(s, FIONBIO, &sem_espera);
    /* ES17: sem o Nagle (o lwIP segurava as linhas curtas do ping esperando juntar mais bytes) */
    int um = 1;
    setsockopt(s, IPPROTO_TCP, TCP_NODELAY, &um, sizeof um);
    s_sock = s;
    char l[64];
    /* PRDS5: a versão 2 do OLA leva as capacidades (o protocolo v1, docs/prds/PROTOCOLO_V1.md); o PC antigo responde
     * "OLA PC 1" sem elas, e a Central fala com ele como antes */
    snprintf(l, sizeof l, "OLA CENTRAL 2 caps=%x\n", CAPS_CENTRAL);
    if (!Mandar(l) || LerLinha(l, sizeof l, 3000) != 1 || strncmp(l, "OLA PC", 6) != 0) {
        printf("PS2ENGINE:CENTRAL REDE o PC nao respondeu ao OLA\n");
        Fechar();
        return 0;
    }
    const char *c = strstr(l, "caps=");
    s_caps_pc = c ? (unsigned)strtoul(c + 5, NULL, 16) & CAPS_CENTRAL : 0u;
    printf("PS2ENGINE:CENTRAL REDE capacidades em comum %x (%s)\n", s_caps_pc,
           s_caps_pc & PRDS_C_TELEMETRIA ? "a telemetria no protocolo v1" : "o PC antigo: as linhas cruas");
    return 1;
}

/* ------------------------------------------------------------------ os trabalhos */

/* ES17: o recv que dorme até a resposta chegar (o lwIP acorda a thread na hora): a medida é a do relógio do EE, sem os
 * passos de 1 ms da espera por tentativas. O lwIP do ps2sdk recusa o SO_RCVTIMEO (PCSX2, 19/11): o prazo é um vigia na
 * thread da tela (Rede_Vigiar), que fecha o socket se a resposta não vier em 2 s, e o recv volta com erro. O DelayThread
 * abaixo de 1 ms não dorme: a thread girava sem parar e a do lwIP não rodava (o ping perdeu os 20, 19/11). */
static int s_ping_bloqueante;
static volatile int s_ping_esperando;
static volatile u32 s_ping_desde;

static int PingBloqueante(int ligar)
{
    unsigned long sem_espera = ligar ? 0 : 1;
    if (s_sock < 0) return 0;
    _ps2sdk_ioctl(s_sock, FIONBIO, &sem_espera);
    return 1;
}

void Rede_Vigiar(void)
{
    if (s_ping_esperando && (u32)(cpu_ticks() - s_ping_desde) > (u32)(2000.0f * TICKS_MS)) {
        s_ping_esperando = 0;
        printf("PS2ENGINE:CENTRAL PING o PC nao respondeu em 2 s: a conexao e refeita\n");
        int s = s_sock;
        s_sock = -1; /* a thread da rede vê a conexão fechada e procura o PC de novo */
        if (s >= 0) closesocket(s); /* o recv bloqueado volta com erro */
    }
}

/* uma linha com o socket bloqueante: 1 = leu, 0 = o prazo, -1 = caiu */
static int LerLinhaBloqueante(char *l, int max)
{
    for (;;) {
        if (TirarLinha(l, max)) return 1;
        if (s_rx_n >= (int)sizeof s_rx) s_rx_n = 0;
        int r = recv(s_sock, s_rx + s_rx_n, (int)sizeof s_rx - s_rx_n, 0);
        if (r > 0) s_rx_n += r;
        else return r == 0 ? -1 : 0;
    }
}

static void FazerPing(void)
{
    char l[64], m[64];
    float soma = 0.0f, soma2 = 0.0f;
    memset(&s_ping, 0, sizeof s_ping);
    s_ping_bloqueante = PingBloqueante(1);
    printf("PS2ENGINE:CENTRAL PING a espera %s\n", s_ping_bloqueante ? "bloqueante (o recv dorme ate a resposta; o vigia de 2 s)" : "em passos de 1 ms");
    for (int i = 0; i < s_ping_quantos; i++) {
        u32 t0 = cpu_ticks();
        snprintf(m, sizeof m, "PING %d %u\n", i, (unsigned)t0);
        if (!Mandar(m)) break;
        s_ping.enviados++;
        int ok = 0;
        for (;;) {
            int r;
            if (s_ping_bloqueante) {
                s_ping_desde = t0;
                s_ping_esperando = 1;
                r = LerLinhaBloqueante(l, sizeof l);
                s_ping_esperando = 0;
            } else r = LerLinhaPasso(l, sizeof l, 1000, 1000);
            if (r != 1) break;
            int seq;
            if (sscanf(l, "PONG %d", &seq) == 1 && seq == i) {
                ok = 1;
                break;
            }
        }
        if (ok) {
            float ms = (float)(cpu_ticks() - t0) / TICKS_MS;
            s_ping.recebidos++;
            s_ping.ultimo = ms;
            soma += ms;
            soma2 += ms * ms;
            if (s_ping.recebidos == 1 || ms < s_ping.min) s_ping.min = ms;
            if (ms > s_ping.max) s_ping.max = ms;
            s_ping.med = soma / (float)s_ping.recebidos;
            float var = soma2 / (float)s_ping.recebidos - s_ping.med * s_ping.med;
            s_ping.desvio = var > 0.0f ? sqrtf(var) : 0.0f;
        }
        DelayThread(50 * 1000);
    }
    if (s_ping_bloqueante) PingBloqueante(0);
    printf("PS2ENGINE:CENTRAL PING enviados=%d recebidos=%d min=%.3f med=%.3f max=%.3f desvio=%.3f ms\n", s_ping.enviados, s_ping.recebidos,
           (double)s_ping.min, (double)s_ping.med, (double)s_ping.max, (double)s_ping.desvio);
    char t[160];
    snprintf(t, sizeof t, "PRDS:PING enviados=%d recebidos=%d min_ms=%.3f med_ms=%.3f max_ms=%.3f desvio_ms=%.3f", s_ping.enviados, s_ping.recebidos,
             (double)s_ping.min, (double)s_ping.med, (double)s_ping.max, (double)s_ping.desvio);
    Rede_Linha(t);
}

static void FazerLista(void)
{
    char l[128];
    s_lista_n = 0;
    if (!Mandar("LISTA\n")) return;
    for (;;) {
        if (LerLinha(l, sizeof l, 3000) != 1) {
            Erro("o PC não mandou a lista inteira");
            break;
        }
        if (!strncmp(l, "FIM", 3)) {
            s_lista_pronta = 1;
            break;
        }
        int bytes;
        char nome[REDE_NOME_MAX];
        if (sscanf(l, "ARQ %d %47s", &bytes, nome) == 2 && s_lista_n < REDE_LISTA_MAX) {
            strcpy(s_lista_nome[s_lista_n], nome);
            s_lista_bytes[s_lista_n] = bytes;
            s_lista_n++;
        }
    }
    printf("PS2ENGINE:CENTRAL LISTA %d jogo(s) no PC\n", s_lista_n);
}

static u32 s_crc_tab[256];

/* o CRC32 aos pedaços: c começa em 0xFFFFFFFF e o resultado final é c ^ 0xFFFFFFFF */
static u32 Crc32Cont(u32 c, const u8 *d, int n)
{
    if (!s_crc_tab[1])
        for (u32 i = 0; i < 256; i++) {
            u32 v = i;
            for (int k = 0; k < 8; k++) v = (v & 1) ? 0xEDB88320u ^ (v >> 1) : v >> 1;
            s_crc_tab[i] = v;
        }
    for (int i = 0; i < n; i++) c = s_crc_tab[(c ^ d[i]) & 0xFF] ^ (c >> 8);
    return c;
}

static u32 Crc32(const u8 *d, int n)
{
    return Crc32Cont(0xFFFFFFFFu, d, n) ^ 0xFFFFFFFFu;
}

/* O arquivo em blocos de 32 KB, cada um com o próprio CRC, e o bloco errado pedido de novo (até 3 vezes). No SCPH-90006
 * (20/11) o arquivo inteiro chegou com o CRC errado; em blocos, o MESMO bloco (o de 1769472) chegou errado 4 vezes,
 * dentro do buffer de 20 MB: o sinal de uma faixa da memória escrita por outro (não ruído da rede, que cairia em blocos
 * ao acaso). Agora cada bloco chega num buffer pequeno e fixo (s_bloco), é conferido ali e vai direto para o arquivo no
 * pendrive (sem o buffer grande); no fim o arquivo é relido e cada bloco conferido de novo. A linha PRDS:ARQUIVO diz o
 * que aconteceu (os blocos errados na chegada e na releitura). */
#define BLOCO 32768
#define BLOCOS_MAX 1024 /* 32 MB */
static u8 s_bloco[BLOCO] __attribute__((aligned(64)));
static u32 s_bloco_crc[BLOCOS_MAX];

static u32 Crc32Cont(u32 c, const u8 *d, int n);

static void FazerArquivo(void)
{
    char l[128];
    snprintf(l, sizeof l, "INFO %s\n", s_arq_nome);
    if (!Mandar(l) || LerLinha(l, sizeof l, 5000) != 1) {
        Erro("o PC não respondeu ao pedido do arquivo");
        s_arq_resultado = -1;
        return;
    }
    unsigned bytes = 0, crc = 0;
    if (sscanf(l, "DADOS %u %x", &bytes, &crc) != 2) {
        snprintf(s_erro, sizeof s_erro, "o PC recusou: %.80s", l);
        s_arq_resultado = -1;
        return;
    }
    if ((int)bytes > BLOCO * BLOCOS_MAX) {
        Erro("o arquivo passa de 32 MB");
        s_arq_resultado = -1;
        return;
    }
    s_arq_crc_pc = crc;
    if (s_arq_mem && (int)bytes > s_arq_mem_max) {
        snprintf(s_erro, sizeof s_erro, "o jogo tem %u KB: o espaco da Central para ele e de %d KB", bytes / 1024, s_arq_mem_max / 1024);
        s_arq_resultado = -1;
        return;
    }
    /* na memória não há arquivo: fd = -2 marca o modo e o close() de cada saída não faz nada (close(-2) só falha) */
    int fd = s_arq_mem ? -2 : open(s_arq_caminho, O_WRONLY | O_CREAT | O_TRUNC, 0666);
    if (fd == -1) {
        snprintf(s_erro, sizeof s_erro, "não deu para criar %.60s", s_arq_caminho);
        s_arq_resultado = -1;
        return;
    }
    s_arq_total = (int)bytes;
    u32 t0 = cpu_ticks(), c_todo = 0xFFFFFFFFu;
    int errados = 0, refeitos = 0, nb = 0;
    while (s_arq_feito < (int)bytes) {
        int pedir = (int)bytes - s_arq_feito < BLOCO ? (int)bytes - s_arq_feito : BLOCO;
        int certo = 0;
        unsigned b_crc = 0;
        for (int tent = 0; tent < 4 && !certo; tent++) {
            if (tent > 0) refeitos++;
            snprintf(l, sizeof l, "PARTE %s %d %d\n", s_arq_nome, s_arq_feito, pedir);
            unsigned b_ini = 0, b_tam = 0;
            if (!Mandar(l) || LerLinha(l, sizeof l, 10000) != 1 || sscanf(l, "BLOCO %u %u %x", &b_ini, &b_tam, &b_crc) != 3 ||
                (int)b_ini != s_arq_feito || (int)b_tam != pedir) {
                Erro("o PC não mandou o bloco pedido");
                s_arq_resultado = -1;
                FecharArq(fd);
                Fechar(); /* os bytes do bloco viriam no meio das linhas: recomeça a conexão */
                return;
            }
            int feito = 0;
            while (feito < pedir) {
                int r = Receber(s_bloco + feito, pedir - feito, 10000);
                if (r <= 0) {
                    Erro(r == 0 ? "o arquivo parou de chegar (10 s)" : "o PC fechou a conexão");
                    s_arq_resultado = -1;
                    FecharArq(fd);
                    Fechar();
                    return;
                }
                feito += r;
            }
            certo = Crc32(s_bloco, pedir) == b_crc;
            if (!certo) {
                errados++;
                printf("PS2ENGINE:CENTRAL ARQUIVO o bloco em %d chegou com o CRC errado (tentativa %d)\n", s_arq_feito, tent + 1);
            }
        }
        if (!certo) {
            char t[160];
            snprintf(t, sizeof t, "PRDS:ARQUIVO falhou bloco_em=%d errados=%d (o mesmo bloco errado 4 vezes no buffer pequeno: os dados ou a rede)",
                     s_arq_feito, errados);
            Rede_Linha(t);
            snprintf(s_erro, sizeof s_erro, "o bloco em %d chegou errado 4 vezes (a rede ou os dados)", s_arq_feito);
            s_arq_resultado = -1;
            FecharArq(fd);
            return;
        }
        if (s_arq_mem) memcpy(s_arq_mem + s_arq_feito, s_bloco, (size_t)pedir);
        else if (write(fd, s_bloco, (size_t)pedir) != pedir) {
            snprintf(s_erro, sizeof s_erro, "o pendrive não gravou o bloco em %d", s_arq_feito);
            s_arq_resultado = -1;
            FecharArq(fd);
            return;
        }
        s_bloco_crc[nb++] = b_crc;
        c_todo = Crc32Cont(c_todo, s_bloco, pedir);
        s_arq_feito += pedir;
    }
    FecharArq(fd);
    float s = (float)(cpu_ticks() - t0) / (TICKS_MS * 1000.0f);
    u32 c = c_todo ^ 0xFFFFFFFFu;

    /* a releitura: o arquivo gravado (ou a memória), bloco por bloco, contra os CRC do PC */
    int errados_leitura = 0, primeiro_errado = -1;
    if (s_arq_mem) {
        for (int k = 0; k < nb; k++) {
            int n = (int)bytes - k * BLOCO < BLOCO ? (int)bytes - k * BLOCO : BLOCO;
            if (Crc32(s_arq_mem + k * BLOCO, n) != s_bloco_crc[k]) {
                errados_leitura++;
                if (primeiro_errado < 0) primeiro_errado = k * BLOCO;
            }
        }
    } else if ((fd = open(s_arq_caminho, O_RDONLY)) < 0) errados_leitura = -1;
    else {
        for (int k = 0; k < nb; k++) {
            int n = (int)bytes - k * BLOCO < BLOCO ? (int)bytes - k * BLOCO : BLOCO;
            int lido = 0;
            while (lido < n) {
                int r = read(fd, s_bloco + lido, (size_t)(n - lido));
                if (r <= 0) break;
                lido += r;
            }
            if (lido != n || Crc32(s_bloco, n) != s_bloco_crc[k]) {
                errados_leitura++;
                if (primeiro_errado < 0) primeiro_errado = k * BLOCO;
            }
        }
        FecharArq(fd);
    }
    char t[200];
    snprintf(t, sizeof t, "PRDS:ARQUIVO bytes=%u blocos=%d errados=%d refeitos=%d segundos=%.2f crc_total=%s releitura_errados=%d primeiro_errado=%d",
             bytes, nb, errados, refeitos, (double)s, c == crc ? "ok" : "ERRADO", errados_leitura, primeiro_errado);
    Rede_Linha(t);
    if (c != crc || errados_leitura != 0) {
        if (c != crc) snprintf(s_erro, sizeof s_erro, "o CRC do todo não confere (%08x, o PC disse %08x)", (unsigned)c, crc);
        else snprintf(s_erro, sizeof s_erro, "o arquivo gravado não confere na releitura (%d bloco(s), o 1º em %d)", errados_leitura, primeiro_errado);
        s_arq_resultado = -1;
        return;
    }
    printf("PS2ENGINE:CENTRAL ARQUIVO %s %u bytes em %.2f s (CRC %08x conferido; %d bloco(s) refeito(s); relido e conferido)\n",
           s_arq_nome, bytes, (double)s, (unsigned)c, refeitos);
    s_arq_resultado = 1;
}

/* manda as linhas da fila; 0 = a conexão caiu */
static int EsvaziarFila(void)
{
    for (;;) {
        static u8 b[16 + PRDS_FILA_L];
        WaitSema(s_sema_fila);
        int n = Prds_FilaTirar(&s_pfila, b + 16, PRDS_FILA_L);
        if (n > 0) s_enviando = 1;
        SignalSema(s_sema_fila);
        if (n <= 0) return 1;
        const u8 *q = b + 16;
        int ok = 1;
        if (s_estado != REDE_CONECTADA) {
            /* sem o PC: a linha já foi para o registro */
        } else if (s_caps_pc & PRDS_C_TELEMETRIA) { /* PRDS5: o quadro v1 inteiro (o CRC, a sequência, o tempo) */
            /* a linha "QUADRO <n>" logo antes do quadro, num envio só (dois envios por linha atrasavam a fila: a linha do
             * ABRIR ficava para trás quando a Central saía, o gate de 28/11) */
            char cab[16];
            int c = snprintf(cab, sizeof cab, "QUADRO %d\n", n);
            memcpy(b + 16 - c, cab, (size_t)c);
            ok = MandarTudo(b + 16 - c, c + n);
        } else { /* o PC antigo: a linha crua */
            PrdsQuadro pq;
            char l[FILA_L + 2];
            if (Prds_Ler(q, n, &pq, (u8 *)l, FILA_L, NULL) == PRDS_OK) {
                l[pq.original] = '\n';
                l[pq.original + 1] = 0;
                ok = Mandar(l);
            }
        }
        s_mandadas++;
        s_enviando = 0;
        if (!ok) return 0;
    }
}

int Rede_Pendentes(void) { return s_pfila.n + s_enviando; }

/* ------------------------------------------------------------------ o monitor (ES18) */

#define MON_MAX_PX (320 * 224) /* o modo alta (ES18 B) */
static u16 s_mon_px[MON_MAX_PX];
static volatile int s_mon_pronto;
static int s_mon_l, s_mon_a;
static u32 s_mon_seq;
static volatile int s_mon_mandados;

int Rede_QuadrosMandados(void) { return s_mon_mandados; }

int Rede_MonitorVisto(float *segundos)
{
    if (!s_mon_visto) return 0;
    if (segundos) *segundos = (float)(u32)(cpu_ticks() - s_mon_visto_ticks) / (TICKS_MS * 1000.0f);
    return (int)s_mon_visto;
}

int Rede_MandarQuadro(const u16 *px, int largura, int altura)
{
    /* nada de monitor durante um ping, a lista ou um arquivo (o ping mede a rede sozinha) */
    if (s_estado != REDE_CONECTADA || s_mon_pronto || s_pedido != P_NADA || largura * altura > MON_MAX_PX) return 0;
    memcpy(s_mon_px, px, (size_t)(largura * altura * 2));
    s_mon_l = largura;
    s_mon_a = altura;
    s_mon_pronto = 1;
    SignalSema(s_sema_pedido);
    return 1;
}

/* O quadro vai pela própria conexão TCP do controle: "TELA <número> <largura> <altura> <bytes>\n" e os bytes. A 1ª versão
 * mandava por UDP (26 pacotes por quadro), e a rajada derrubava a conexão TCP no PCSX2 (o ping perdia tudo, 19/11); pelo
 * TCP, o próprio TCP segura o ritmo, e no console só a porta 4750 precisa passar pelo firewall. 0 = a conexão caiu. */
static int MandarMonitor(void)
{
    if (!s_mon_pronto) return 1;
    char cab[64];
    int bytes = s_mon_l * s_mon_a * 2;
    s_mon_seq++;
    snprintf(cab, sizeof cab, "TELA %u %d %d %d\n", (unsigned)s_mon_seq, s_mon_l, s_mon_a, bytes);
    int ok = Mandar(cab) && MandarTudo(s_mon_px, bytes);
    if (ok) s_mon_mandados++;
    s_mon_pronto = 0;
    return ok;
}

/* ------------------------------------------------------------------ a thread */

static int LinkUp(void)
{
    return NetManIoctl(NETMAN_NETIF_IOCTL_GET_LINK_STATUS, NULL, 0, NULL, 0) == NETMAN_NETIF_ETH_LINK_STATE_UP;
}

static int DhcpPronto(void)
{
    t_ip_info info;
    if (ps2ip_getconfig("sm0", &info) < 0) return 0;
    if (!info.dhcp_enabled) return 1;
    return info.dhcp_status == DHCP_STATE_BOUND;
}

static void LerLink(void)
{
    int m = NetManIoctl(NETMAN_NETIF_IOCTL_ETH_GET_LINK_MODE, NULL, 0, NULL, 0);
    switch (m & ~NETMAN_NETIF_ETH_LINK_DISABLE_PAUSE) {
    case NETMAN_NETIF_ETH_LINK_MODE_10M_HDX: strcpy(s_link, "10 Mbit, half duplex"); break;
    case NETMAN_NETIF_ETH_LINK_MODE_10M_FDX: strcpy(s_link, "10 Mbit, full duplex"); break;
    case NETMAN_NETIF_ETH_LINK_MODE_100M_HDX: strcpy(s_link, "100 Mbit, half duplex"); break;
    case NETMAN_NETIF_ETH_LINK_MODE_100M_FDX: strcpy(s_link, "100 Mbit, full duplex"); break;
    default: strcpy(s_link, "link no ar (modo desconhecido)"); break;
    }
}

static void Thread(void *arg)
{
    (void)arg;
    s_estado = REDE_LIGANDO;
    if (NetManInit() != 0) {
        Erro("o netman não ligou");
        s_estado = REDE_SEM_CABO;
        return;
    }
    struct ip4_addr ip, m, r;
    if (s_cfg.dhcp) {
        ip4_addr_set_zero(&ip);
        ip4_addr_set_zero(&m);
        ip4_addr_set_zero(&r);
    } else {
        IP4_ADDR(&ip, s_cfg.ip[0], s_cfg.ip[1], s_cfg.ip[2], s_cfg.ip[3]);
        IP4_ADDR(&m, s_cfg.mascara[0], s_cfg.mascara[1], s_cfg.mascara[2], s_cfg.mascara[3]);
        IP4_ADDR(&r, s_cfg.roteador[0], s_cfg.roteador[1], s_cfg.roteador[2], s_cfg.roteador[3]);
    }
    ps2ipInit(&ip, &m, &r);
    if (s_cfg.dhcp) {
        t_ip_info info;
        if (ps2ip_getconfig("sm0", &info) >= 0) {
            info.dhcp_enabled = 1;
            ps2ip_setconfig(&info);
        }
    }
    printf("PS2ENGINE:CENTRAL REDE pilha ligada (lwIP no EE; %s)\n", s_cfg.dhcp ? "DHCP" : "endereco fixo do PRDS.CFG");

    int t = 0;
    while (!LinkUp()) {
        if (++t > 100) {
            s_estado = REDE_SEM_CABO;
            printf("PS2ENGINE:CENTRAL REDE FAIL sem link em 10 s\n");
            t = 0;
        }
        DelayThread(100 * 1000);
    }
    LerLink();
    printf("PS2ENGINE:CENTRAL REDE link %s\n", s_link);

    s_estado = REDE_ESPERANDO_IP;
    u32 t0 = cpu_ticks();
    float esperou = 0.0f;
    while (!DhcpPronto()) {
        DelayThread(100 * 1000);
        esperou += 0.1f;
        if (esperou > 20.0f && s_estado != REDE_SEM_IP) {
            s_estado = REDE_SEM_IP;
            printf("PS2ENGINE:CENTRAL REDE FAIL o DHCP nao respondeu em 20 s\n");
        }
    }
    (void)t0;
    s_dhcp_s = s_cfg.dhcp ? esperou : 0.0f;
    printf("PS2ENGINE:CENTRAL REDE endereco pronto (%s, %.1f s; o endereco fica oculto)\n", s_cfg.dhcp ? "DHCP" : "fixo", (double)s_dhcp_s);

    if (!s_cfg.tem_servidor) {
        s_estado = REDE_SEM_CFG;
        printf("PS2ENGINE:CENTRAL REDE sem o servidor no PRDS.CFG: a rede fica ligada sem o PC\n");
        for (;;) {
            WaitSema(s_sema_pedido);
            EsvaziarFila();
        }
    }

    for (;;) {
        if (s_parada) {
            SleepThread();
            continue;
        }
        if (s_sock < 0) {
            s_estado = REDE_PROCURANDO_PC;
            if (!Conectar()) {
                DelayThread(2000 * 1000);
                continue;
            }
            s_estado = REDE_CONECTADA;
            s_voltas++;
            s_bat_pendente = 0;
            s_bat_enviada = cpu_ticks();
            printf("PS2ENGINE:CENTRAL REDE OK conectada ao PC (porta %d, volta %d)\n", s_cfg.porta, s_voltas);
        }
        /* espera um pedido ou uma linha da fila (ou meio segundo, para notar o PC que caiu) */
        PollSema(s_sema_pedido);
        if (s_pedido == P_NADA && s_pfila.n == 0 && !s_mon_pronto) DelayThread(20 * 1000);
        int p = s_pedido;
        if (p == P_PING) FazerPing();
        else if (p == P_LISTA) FazerLista();
        else if (p == P_ARQUIVO) FazerArquivo();
        s_pedido = P_NADA;
        if (p != P_NADA) { /* um pedido respondido também prova o PC vivo */
            s_bat_pendente = 0;
            s_bat_enviada = cpu_ticks();
        }
        if (s_sock >= 0) {
            float desde = (float)(u32)(cpu_ticks() - s_bat_enviada) / TICKS_MS;
            if (s_bat_pendente && desde > BATIDA_PRAZO_MS) {
                printf("PS2ENGINE:CENTRAL REDE o PC nao respondeu a batida %u em 6 s: procurando de novo\n", s_bat_n);
                Fechar();
                continue;
            }
            if (!s_bat_pendente && desde > BATIDA_A_CADA_MS) {
                char b[32];
                snprintf(b, sizeof b, "BATIDA %u\n", ++s_bat_n);
                if (!Mandar(b)) {
                    printf("PS2ENGINE:CENTRAL REDE a batida nao saiu: procurando de novo\n");
                    Fechar();
                    continue;
                }
                s_bat_pendente = 1;
                s_bat_enviada = cpu_ticks();
            }
        }
        if (s_ler_pedido && s_sock >= 0 && !ResponderLer()) {
            printf("PS2ENGINE:CENTRAL REDE a resposta da leitura nao saiu: procurando de novo\n");
            Fechar();
            continue;
        }
        if (!MandarMonitor() || !EsvaziarFila()) {
            printf("PS2ENGINE:CENTRAL REDE a conexao com o PC caiu: procurando de novo\n");
            Fechar();
        }
        /* o PC fechou sem avisar: um recv de 0 bytes */
        if (s_sock >= 0 && s_rx_n < (int)sizeof s_rx) {
            int r = recv(s_sock, s_rx + s_rx_n, (int)sizeof s_rx - s_rx_n, 0);
            if (r > 0) {
                s_rx_n += r;
                /* fora de um pedido, só chegam as confirmações VISTO do monitor: anota e descarta */
                char l[64];
                while (TirarLinha(l, sizeof l)) {
                }
            } else if (r == 0) {
                printf("PS2ENGINE:CENTRAL REDE o PC fechou a conexao: procurando de novo\n");
                Fechar();
            }
        }
    }
}

/* ------------------------------------------------------------------ começar e parar */

void Rede_Iniciar(const CentralCfg *c)
{
    s_cfg = *c;
    ee_sema_t sem;
    memset(&sem, 0, sizeof sem);
    sem.init_count = 0;
    sem.max_count = 1;
    s_sema_pedido = CreateSema(&sem);
    sem.init_count = 1;
    s_sema_fila = CreateSema(&sem);

    int r1 = 0, r2 = 0, r3 = 0;
    int a = SifExecModuleBuffer(ps2dev9_irx, size_ps2dev9_irx, 0, NULL, &r1);
    int b = SifExecModuleBuffer(netman_irx, size_netman_irx, 0, NULL, &r2);
    int d = SifExecModuleBuffer(smap_irx, size_smap_irx, 0, NULL, &r3);
    printf("PS2ENGINE:CENTRAL REDE modulos ps2dev9=%d/%d netman=%d/%d smap=%d/%d\n", a, r1, b, r2, d, r3);
    Prds_FilaZerar(&s_pfila);
    s_mod_rede[0] = a, s_mod_rede[1] = b, s_mod_rede[2] = d;
    if (a < 0 || b < 0 || d < 0 || r1 == 1) {
        Erro("os módulos da rede não carregaram (a placa DEV9 respondeu?)");
        s_estado = REDE_SEM_CABO;
        return;
    }

    ee_thread_t th;
    memset(&th, 0, sizeof th);
    th.func = (void *)Thread;
    th.stack = s_pilha;
    th.stack_size = sizeof s_pilha;
    th.gp_reg = &_gp;
    th.initial_priority = 0x40;
    int id = CreateThread(&th);
    if (id < 0 || StartThread(id, NULL) < 0) {
        Erro("a thread da rede não começou");
        s_estado = REDE_SEM_CABO;
    }
}

void Rede_Parar(void)
{
    s_parada = 1; /* a thread não procura o PC de novo (a Central está saindo) */
    Fechar();
}

int Rede_ArgPrds(char *out, int max)
{
    if (!s_cfg.tem_servidor) return 0;
    /* a telemetria na porta do controle + 1 (4750 -> 4751; o gate usa 4760 -> 4761, longe do console de verdade) */
    snprintf(out, (size_t)max, "PRDS=%d.%d.%d.%d:%d", s_cfg.servidor[0], s_cfg.servidor[1], s_cfg.servidor[2], s_cfg.servidor[3], s_cfg.porta + 1);
    return 1;
}
