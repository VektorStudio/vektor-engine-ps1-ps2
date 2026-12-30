#include "https.h"

#include <stdio.h>
#include <string.h>

/* ------------------------------------------------------------------ sempre compilado: o SNTP e os nomes */

#define NTP_PARA_UNIX 2208988800u /* segundos de 1900 a 1970 */

unsigned int Https_LerSntp(const unsigned char *p, int n)
{
    if (n < 48) return 0;
    /* modo 4 = servidor; estrato 0 é o "kiss of death" (o servidor manda parar) e acima de 15 não existe */
    if ((p[0] & 7) != 4 || p[1] == 0 || p[1] > 15) return 0;
    /* o carimbo de transmissão: bytes 40..43, segundos desde 1900, big-endian */
    unsigned int ntp = ((unsigned int)p[40] << 24) | ((unsigned int)p[41] << 16) | ((unsigned int)p[42] << 8) | p[43];
    return ntp > NTP_PARA_UNIX ? ntp - NTP_PARA_UNIX : 0;
}

int Https_FilaPor(char *fila, int *usado, int cap, const char *msg, int n)
{
    if (n < 0 || n > 0xFFFF || *usado + 2 + n > cap) return 0;
    fila[*usado] = (char)(n >> 8);
    fila[*usado + 1] = (char)(n & 0xFF);
    memcpy(fila + *usado + 2, msg, (size_t)n);
    *usado += 2 + n;
    return 1;
}

int Https_FilaTirar(char *fila, int *usado, char *saida, int max)
{
    if (*usado < 2) return -1;
    int n = ((unsigned char)fila[0] << 8) | (unsigned char)fila[1];
    int copia = n < max ? n : max;
    memcpy(saida, fila + 2, (size_t)copia);
    /* a fila anda para a frente (poucas mensagens pequenas por quadro: o memmove custa pouco) */
    memmove(fila, fila + 2 + n, (size_t)(*usado - 2 - n));
    *usado -= 2 + n;
    return copia;
}

const char *Https_NomeEstado(int e)
{
    static const char *const nomes[] = { "livre", "esperando", "andando", "pronto", "erro", "sem suporte" };
    return e >= 0 && e <= HTTPS_SEM_SUPORTE ? nomes[e] : "?";
}

#ifndef PS2_HTTPS

int Https_Pedir(const char *url) { (void)url; return -1; }
void Https_Quadro(void) {}
int Https_Estado(int id, long *codigo) { (void)id; if (codigo) *codigo = 0; return HTTPS_SEM_SUPORTE; }
const char *Https_Corpo(int id, int *tam) { (void)id; if (tam) *tam = 0; return NULL; }
const char *Https_Mensagem(int id) { (void)id; return "o jogo foi compilado sem HTTPS (HTTPS=sim)"; }
void Https_Soltar(int id) { (void)id; }

int Https_Teste(char *msg, int max)
{
    snprintf(msg, (size_t)max, "o jogo foi compilado sem HTTPS (HTTPS=sim, o \"https\": true do projeto)");
    return -2;
}

int Https_TesteRede(char *msg, int max) { return Https_Teste(msg, max); }

int Https_WsAbrir(const char *url) { (void)url; return -1; }
int Https_WsMandar(int id, const char *dados, int n, int binario) { (void)id; (void)dados; (void)n; (void)binario; return 0; }
int Https_WsReceber(int id, char *dados, int max) { (void)id; (void)dados; (void)max; return -1; }
void Https_WsFechar(int id) { (void)id; }
int Https_TesteWs(char *msg, int max) { return Https_Teste(msg, max); }

#else

#include <stdlib.h>
#include <kernel.h>
#include <timer.h>
#include <ps2ips.h>
#include <ps2sdkapi.h>
#include <unistd.h>
#include <curl/curl.h>
#include <wolfssl/options.h>
#include <wolfssl/ssl.h>
#include "rede.h"

/* o DNS do TCP/IP no IOP (libps2ips): sem declaração nos cabeçalhos do ps2sdk; o libcglue não liga o gethostbyname
 * dele (só os sockets) */
extern struct hostent *ps2ipc_gethostbyname(const char *nome);

extern unsigned char raizes_pem[];
extern unsigned int size_raizes_pem;

typedef struct {
    int estado;
    char url[256];
    char host[96];
    int porta;
    CURL *c;
    struct curl_slist *resolve;
    long codigo;
    char *corpo; /* HTTPS_CORPO_MAX + 1, alocado uma vez no primeiro pedido deste lugar (no WebSocket, a fila) */
    int tam, cortado;
    char msg[112];
    /* o WebSocket (RM3) */
    int ws;
    char *parcial;   /* HTTPS_WS_MSG_MAX: os pedaços da mensagem que está chegando */
    int parcial_tam, parcial_perdeu, perdidas;
} HttpsPedido;

static HttpsPedido s_p[HTTPS_PEDIDOS];
static CURLM *s_multi;

/* as raízes: conferidas dez por quadro no primeiro pedido */
static int s_raizes;             /* 0 não começou, 1 conferindo, 2 prontas, -1 nenhuma aceita */
static WOLFSSL_CERT_MANAGER *s_cm;
static char *s_aceitas;
static size_t s_aceitas_tam;
static unsigned int s_cursor;    /* onde a busca parou no pacote */
static int s_no_pacote, s_ok;

/* a hora: 0 não pedida, 1 esperando o SNTP, 2 certa, -1 falhou */
static int s_hora;
static int s_sntp = -1, s_sntp_tentativa;
static unsigned char s_sntp_ip[4];
static unsigned int s_sntp_ms;
static char s_hora_msg[96];

static struct { char host[96]; unsigned char ip[4]; } s_dns[HTTPS_DNS_MAX];
static int s_dns_n;

static unsigned int Ms(void)
{
    u32 s = 0, us = 0;
    TimerBusClock2USec(GetTimerSystemTime(), &s, &us);
    return s * 1000u + us / 1000u;
}

/* ------------------------------------------------------------------ as raízes */

static const char *Achar(const char *p, const char *fim, const char *s, size_t n)
{
    for (; p + n <= fim; p++)
        if (*p == *s && memcmp(p, s, n) == 0) return p;
    return NULL;
}

/* confere até n raízes; devolve 1 quando acabou o pacote */
static int RaizesPasso(int n)
{
    static const char ini[] = "-----BEGIN CERTIFICATE-----", fim_[] = "-----END CERTIFICATE-----";
    const char *base = (const char *)raizes_pem, *fim = base + size_raizes_pem;
    if (s_raizes == 0) {
        wolfSSL_Init();
        s_cm = wolfSSL_CertManagerNew();
        s_aceitas = malloc(size_raizes_pem + 1);
        if (!s_cm || !s_aceitas) {
            s_raizes = -1;
            return 1;
        }
        s_aceitas_tam = 0;
        s_cursor = 0;
        s_no_pacote = s_ok = 0;
        s_raizes = 1;
    }
    for (int k = 0; k < n; k++) {
        const char *a = Achar(base + s_cursor, fim, ini, sizeof ini - 1), *b;
        if (!a || !(b = Achar(a, fim, fim_, sizeof fim_ - 1))) {
            s_aceitas[s_aceitas_tam] = 0;
            wolfSSL_CertManagerFree(s_cm);
            s_cm = NULL;
            s_raizes = s_ok > 0 ? 2 : -1;
            return 1;
        }
        b += sizeof fim_ - 1;
        size_t tam = (size_t)(b - a);
        s_no_pacote++;
        if (wolfSSL_CertManagerLoadCABuffer(s_cm, (const unsigned char *)a, (long)tam, WOLFSSL_FILETYPE_PEM) == WOLFSSL_SUCCESS) {
            memcpy(s_aceitas + s_aceitas_tam, a, tam);
            s_aceitas_tam += tam;
            s_aceitas[s_aceitas_tam++] = '\n';
            s_ok++;
        }
        s_cursor = (unsigned int)(b - base);
    }
    return 0;
}

/* ------------------------------------------------------------------ o DNS e a hora */

/* trava até o DNS responder (uma RPC); guardado depois */
static int Dns(const char *host, unsigned char ip[4])
{
    for (int i = 0; i < s_dns_n; i++)
        if (strcmp(s_dns[i].host, host) == 0) {
            memcpy(ip, s_dns[i].ip, 4);
            return 1;
        }
    struct hostent *h = ps2ipc_gethostbyname(host);
    if (!h || !h->h_addr_list || !h->h_addr_list[0]) return 0;
    memcpy(ip, h->h_addr_list[0], 4);
    int i = s_dns_n < HTTPS_DNS_MAX ? s_dns_n++ : HTTPS_DNS_MAX - 1;
    snprintf(s_dns[i].host, sizeof s_dns[i].host, "%s", host);
    memcpy(s_dns[i].ip, ip, 4);
    return 1;
}

static void SemEspera(int s)
{
    /* o FIONBIO com o 1 do lwIP, como o rede.c: o O_NONBLOCK do newlib não vale no lwIP do IOP */
    unsigned long sem_espera = 1;
    _ps2sdk_ioctl(s, FIONBIO, &sem_espera);
}

static void SntpMandar(void)
{
    unsigned char p[48];
    struct sockaddr_in a;
    memset(p, 0, sizeof p);
    p[0] = 0x1B; /* versão 3, modo 3 (cliente) */
    memset(&a, 0, sizeof a);
    a.sin_family = AF_INET;
    a.sin_port = htons(123);
    memcpy(&a.sin_addr, s_sntp_ip, 4);
    sendto(s_sntp, p, sizeof p, 0, (struct sockaddr *)&a, sizeof a);
    s_sntp_ms = Ms();
    s_sntp_tentativa++;
}

/* um passo da hora; devolve 2 (certa), 1 (esperando) ou -1 */
static int HoraPasso(void)
{
    if (s_hora == 0) {
        if (!Dns("pool.ntp.org", s_sntp_ip)) {
            snprintf(s_hora_msg, sizeof s_hora_msg, "o DNS nao achou pool.ntp.org (a hora para o certificado)");
            return s_hora = -1;
        }
        s_sntp = socket(AF_INET, SOCK_DGRAM, IPPROTO_UDP);
        if (s_sntp < 0) {
            snprintf(s_hora_msg, sizeof s_hora_msg, "o socket do SNTP nao abriu (%d)", s_sntp);
            return s_hora = -1;
        }
        SemEspera(s_sntp);
        s_sntp_tentativa = 0;
        SntpMandar();
        s_hora = 1;
    }
    if (s_hora != 1) return s_hora;
    unsigned char p[64] __attribute__((aligned(64)));
    /* RM6 (23/11): o remetente de verdade, nunca NULL: o ps2ipc_recvfrom do ps2sdk copia o remetente e o tamanho sem
     * conferir o ponteiro (com NULL, gravava no endereço 0 do EE) */
    struct sockaddr_in de;
    socklen_t dt = sizeof de;
    int n = recvfrom(s_sntp, p, sizeof p, 0, (struct sockaddr *)&de, &dt);
    unsigned int unix_ = n >= 48 ? Https_LerSntp(p, n) : 0;
    if (unix_) {
        u32 s = 0, us = 0;
        TimerBusClock2USec(GetTimerSystemTime(), &s, &us);
        /* a hora do libcglue é este deslocamento (segundos) + o tempo desde o boot (conferido no libcglue.a) */
        _ps2sdk_rtc_offset_from_busclk = (s64)unix_ - (s64)s;
        close(s_sntp);
        s_sntp = -1;
        snprintf(s_hora_msg, sizeof s_hora_msg, "hora pelo SNTP: %u", unix_);
        return s_hora = 2;
    }
    if (Ms() - s_sntp_ms > 2000u) {
        if (s_sntp_tentativa >= 3) {
            close(s_sntp);
            s_sntp = -1;
            snprintf(s_hora_msg, sizeof s_hora_msg, "o SNTP (pool.ntp.org) nao respondeu em 3 tentativas de 2 s");
            return s_hora = -1;
        }
        SntpMandar();
    }
    return 1;
}

/* ------------------------------------------------------------------ o curl */

static size_t Receber(char *dados, size_t um, size_t n, void *arg)
{
    HttpsPedido *p = arg;
    size_t tam = um * n;
    if (p->msg[0] == 0) {
        struct curl_tlssessioninfo *info = NULL;
        if (curl_easy_getinfo(p->c, CURLINFO_TLS_SSL_PTR, &info) == CURLE_OK && info && info->internals &&
            info->backend == CURLSSLBACKEND_WOLFSSL) {
            WOLFSSL *ssl = (WOLFSSL *)info->internals;
            const char *v = wolfSSL_get_version(ssl), *c = wolfSSL_get_cipher_name(ssl);
            snprintf(p->msg, sizeof p->msg, "%s %s", v ? v : "?", c ? c : "?");
        }
    }
    int cabe = HTTPS_CORPO_MAX - p->tam;
    int vai = (int)tam < cabe ? (int)tam : cabe;
    if (vai > 0) {
        memcpy(p->corpo + p->tam, dados, (size_t)vai);
        p->tam += vai;
    }
    if ((int)tam > vai) p->cortado = 1;
    return tam;
}

static int AbrirSocket(void *arg, curl_socket_t s, curlsocktype tipo)
{
    (void)arg;
    (void)tipo;
    SemEspera((int)s);
    return CURL_SOCKOPT_OK;
}

static int HostDaUrl(const char *url, char *host, int max, int *porta)
{
    CURLU *u = curl_url();
    char *h = NULL, *pt = NULL;
    int ok = 0;
    if (u && curl_url_set(u, CURLUPART_URL, url, 0) == CURLUE_OK && curl_url_get(u, CURLUPART_HOST, &h, 0) == CURLUE_OK &&
        curl_url_get(u, CURLUPART_PORT, &pt, CURLU_DEFAULT_PORT) == CURLUE_OK) {
        snprintf(host, (size_t)max, "%s", h);
        *porta = atoi(pt);
        ok = *porta > 0;
    }
    curl_free(h);
    curl_free(pt);
    curl_url_cleanup(u);
    return ok;
}

static void Erro(HttpsPedido *p, const char *m)
{
    size_t n = strlen(m); /* cortado de propósito: a mensagem cabe na linha do registro */
    if (n >= sizeof p->msg) n = sizeof p->msg - 1;
    memcpy(p->msg, m, n);
    p->msg[n] = 0;
    p->estado = HTTPS_ERRO;
}

/* a rede, as raízes e a hora prontas: o DNS e o curl */
static void Comecar(HttpsPedido *p)
{
    unsigned char ip[4];
    char linha[160];
    if (!Dns(p->host, ip)) {
        snprintf(linha, sizeof linha, "o DNS nao achou %s", p->host);
        Erro(p, linha);
        return;
    }
    snprintf(linha, sizeof linha, "%s:%d:%d.%d.%d.%d", p->host, p->porta, ip[0], ip[1], ip[2], ip[3]);
    p->resolve = curl_slist_append(NULL, linha);
    p->c = curl_easy_init();
    if (!p->c || !p->resolve) {
        Erro(p, "o curl nao abriu o pedido (memoria?)");
        return;
    }
    struct curl_blob raizes = { s_aceitas, s_aceitas_tam, CURL_BLOB_NOCOPY };
    curl_easy_setopt(p->c, CURLOPT_URL, p->url);
    curl_easy_setopt(p->c, CURLOPT_RESOLVE, p->resolve);
    curl_easy_setopt(p->c, CURLOPT_CAINFO_BLOB, &raizes);
    curl_easy_setopt(p->c, CURLOPT_SSL_VERIFYPEER, 1L);
    curl_easy_setopt(p->c, CURLOPT_SSL_VERIFYHOST, 2L);
    curl_easy_setopt(p->c, CURLOPT_SSLVERSION, (long)CURL_SSLVERSION_TLSv1_2); /* TLS 1.0 e 1.1 aposentados (RFC 8996) */
    curl_easy_setopt(p->c, CURLOPT_FOLLOWLOCATION, 1L); /* só no mesmo endereço: outro host pediria o getaddrinfo */
    curl_easy_setopt(p->c, CURLOPT_MAXREDIRS, 5L);
    curl_easy_setopt(p->c, CURLOPT_CONNECTTIMEOUT, 15L);
    curl_easy_setopt(p->c, CURLOPT_TIMEOUT, 60L);
    curl_easy_setopt(p->c, CURLOPT_NOSIGNAL, 1L);
    curl_easy_setopt(p->c, CURLOPT_ACCEPT_ENCODING, "");
    curl_easy_setopt(p->c, CURLOPT_USERAGENT, "Vektor-PS2/1.0 (PlayStation 2)");
    curl_easy_setopt(p->c, CURLOPT_SOCKOPTFUNCTION, AbrirSocket);
    if (p->ws) {
        /* RM3: o aperto de mão do WebSocket e para; depois o curl_ws_recv e o curl_ws_send, sem esperar */
        curl_easy_setopt(p->c, CURLOPT_CONNECT_ONLY, 2L);
        curl_easy_setopt(p->c, CURLOPT_FOLLOWLOCATION, 0L);
    } else {
        curl_easy_setopt(p->c, CURLOPT_WRITEFUNCTION, Receber);
        curl_easy_setopt(p->c, CURLOPT_WRITEDATA, p);
    }
    curl_easy_setopt(p->c, CURLOPT_PRIVATE, p);
    curl_multi_add_handle(s_multi, p->c);
    p->estado = HTTPS_ANDANDO;
}

static void Fechar(HttpsPedido *p)
{
    if (p->c) {
        curl_multi_remove_handle(s_multi, p->c);
        curl_easy_cleanup(p->c);
        p->c = NULL;
    }
    curl_slist_free_all(p->resolve);
    p->resolve = NULL;
}

static int Abrir(const char *url, int ws)
{
    if (!s_multi) {
        if (curl_global_init(CURL_GLOBAL_DEFAULT) != CURLE_OK || !(s_multi = curl_multi_init())) return -1;
    }
    for (int i = 0; i < HTTPS_PEDIDOS; i++) {
        HttpsPedido *p = &s_p[i];
        if (p->estado != HTTPS_LIVRE) continue;
        if (!p->corpo && !(p->corpo = malloc(HTTPS_CORPO_MAX + 1))) return -1;
        if (ws && !p->parcial && !(p->parcial = malloc(HTTPS_WS_MSG_MAX))) return -1;
        if (strlen(url) >= sizeof p->url || !HostDaUrl(url, p->host, sizeof p->host, &p->porta)) return -1;
        snprintf(p->url, sizeof p->url, "%s", url);
        p->codigo = 0;
        p->tam = p->cortado = 0;
        p->msg[0] = 0;
        p->ws = ws;
        p->parcial_tam = p->parcial_perdeu = p->perdidas = 0;
        p->estado = HTTPS_ESPERANDO;
        return i;
    }
    return -1;
}

int Https_Pedir(const char *url) { return Abrir(url, 0); }

int Https_WsAbrir(const char *url)
{
    if (strncmp(url, "ws://", 5) != 0 && strncmp(url, "wss://", 6) != 0) return -1;
    return Abrir(url, 1);
}

/* lê o que chegou na ligação aberta (sem esperar), junta os pedaços e põe cada mensagem inteira na fila */
static void WsLer(HttpsPedido *p)
{
    static char pedaco[2048];
    for (int k = 0; k < 16 && p->estado == HTTPS_PRONTO; k++) {
        size_t n = 0;
        const struct curl_ws_frame *meta = NULL;
        CURLcode r = curl_ws_recv(p->c, pedaco, sizeof pedaco, &n, &meta);
        if (r == CURLE_AGAIN) return;
        if (r != CURLE_OK || !meta) {
            char t[112];
            snprintf(t, sizeof t, "a ligacao caiu (curl %d: %s)", (int)r, curl_easy_strerror(r));
            Erro(p, t);
            return;
        }
        if (meta->flags & CURLWS_CLOSE) {
            Erro(p, "o servidor fechou a ligacao");
            return;
        }
        if (meta->flags & (CURLWS_PING | CURLWS_PONG)) continue; /* o curl responde o ping sozinho */
        if (p->parcial_tam + (int)n > HTTPS_WS_MSG_MAX) p->parcial_perdeu = 1;
        else {
            memcpy(p->parcial + p->parcial_tam, pedaco, n);
            p->parcial_tam += (int)n;
        }
        if (meta->bytesleft == 0 && !(meta->flags & CURLWS_CONT)) {
            if (p->parcial_perdeu || !Https_FilaPor(p->corpo, &p->tam, HTTPS_CORPO_MAX, p->parcial, p->parcial_tam)) p->perdidas++;
            p->parcial_tam = p->parcial_perdeu = 0;
        }
    }
}

int Https_WsMandar(int id, const char *dados, int n, int binario)
{
    if (id < 0 || id >= HTTPS_PEDIDOS || !s_p[id].ws || s_p[id].estado != HTTPS_PRONTO || n < 0) return 0;
    size_t foi = 0;
    CURLcode r = curl_ws_send(s_p[id].c, dados, (size_t)n, &foi, 0, binario ? CURLWS_BINARY : CURLWS_TEXT);
    return r == CURLE_OK && foi == (size_t)n;
}

int Https_WsReceber(int id, char *dados, int max)
{
    if (id < 0 || id >= HTTPS_PEDIDOS || !s_p[id].ws || !s_p[id].corpo) return -1;
    return Https_FilaTirar(s_p[id].corpo, &s_p[id].tam, dados, max);
}

void Https_WsFechar(int id)
{
    if (id < 0 || id >= HTTPS_PEDIDOS || !s_p[id].ws) return;
    if (s_p[id].estado == HTTPS_PRONTO && s_p[id].c) {
        size_t foi = 0;
        curl_ws_send(s_p[id].c, "", 0, &foi, 0, CURLWS_CLOSE);
    }
    Https_Soltar(id);
}

void Https_Quadro(void)
{
    int esperando = 0;
    for (int i = 0; i < HTTPS_PEDIDOS; i++)
        if (s_p[i].estado == HTTPS_ESPERANDO) esperando = 1;
    if (esperando) {
        if (s_raizes == 0 || s_raizes == 1) RaizesPasso(10);
        int hora = s_raizes == 2 && Rede_Estado() == REDE_PRONTA ? HoraPasso() : 0;
        for (int i = 0; i < HTTPS_PEDIDOS; i++) {
            HttpsPedido *p = &s_p[i];
            if (p->estado != HTTPS_ESPERANDO) continue;
            if (Rede_Estado() != REDE_PRONTA) Erro(p, "a rede nao esta pronta (ps2.rede_ligar antes)");
            else if (s_raizes < 0) Erro(p, "nenhuma raiz de confianca foi aceita pelo wolfSSL");
            else if (hora < 0) Erro(p, s_hora_msg);
            else if (hora == 2) Comecar(p);
        }
    }
    if (!s_multi) return;
    for (int i = 0; i < HTTPS_PEDIDOS; i++)
        if (s_p[i].ws && s_p[i].estado == HTTPS_PRONTO) WsLer(&s_p[i]);
    int andando = 0;
    curl_multi_perform(s_multi, &andando);
    CURLMsg *m;
    int fila;
    while ((m = curl_multi_info_read(s_multi, &fila)) != NULL) {
        if (m->msg != CURLMSG_DONE) continue;
        char *priv = NULL;
        curl_easy_getinfo(m->easy_handle, CURLINFO_PRIVATE, &priv);
        HttpsPedido *p = (HttpsPedido *)priv;
        if (!p) continue;
        curl_easy_getinfo(p->c, CURLINFO_RESPONSE_CODE, &p->codigo);
        if (p->ws && m->data.result == CURLE_OK) {
            /* RM3: o aperto de mão acabou; a ligação fica aberta (o curl_ws_recv a cada quadro, no WsLer) */
            struct curl_tlssessioninfo *info = NULL;
            p->tam = 0;
            snprintf(p->msg, sizeof p->msg, "aberta (sem TLS)");
            if (curl_easy_getinfo(p->c, CURLINFO_TLS_SSL_PTR, &info) == CURLE_OK && info && info->internals &&
                info->backend == CURLSSLBACKEND_WOLFSSL) {
                WOLFSSL *ssl = (WOLFSSL *)info->internals;
                const char *v = wolfSSL_get_version(ssl), *c = wolfSSL_get_cipher_name(ssl);
                snprintf(p->msg, sizeof p->msg, "aberta, %s %s", v ? v : "?", c ? c : "?");
            }
            p->estado = HTTPS_PRONTO;
            continue;
        }
        if (m->data.result == CURLE_OK) p->estado = HTTPS_PRONTO;
        else {
            char t[112];
            snprintf(t, sizeof t, "curl %d: %s", (int)m->data.result, curl_easy_strerror(m->data.result));
            Erro(p, t);
        }
        p->corpo[p->tam] = 0;
        Fechar(p);
    }
}

int Https_Estado(int id, long *codigo)
{
    if (id < 0 || id >= HTTPS_PEDIDOS) return HTTPS_ERRO;
    if (codigo) *codigo = s_p[id].codigo;
    return s_p[id].estado;
}

const char *Https_Corpo(int id, int *tam)
{
    if (id < 0 || id >= HTTPS_PEDIDOS || s_p[id].estado != HTTPS_PRONTO) {
        if (tam) *tam = 0;
        return NULL;
    }
    if (tam) *tam = s_p[id].tam;
    return s_p[id].corpo;
}

const char *Https_Mensagem(int id)
{
    if (id < 0 || id >= HTTPS_PEDIDOS) return "pedido invalido";
    if (s_p[id].ws && s_p[id].perdidas > 0) {
        static char w[160];
        snprintf(w, sizeof w, "%s (%d mensagem(ns) jogada(s) fora: maior que %d bytes ou a fila cheia)", s_p[id].msg, s_p[id].perdidas,
                 HTTPS_WS_MSG_MAX);
        return w;
    }
    if (s_p[id].estado == HTTPS_PRONTO && s_p[id].cortado) {
        static char t[140];
        snprintf(t, sizeof t, "%s (cortado em %d bytes)", s_p[id].msg, HTTPS_CORPO_MAX);
        return t;
    }
    return s_p[id].msg;
}

void Https_Soltar(int id)
{
    if (id < 0 || id >= HTTPS_PEDIDOS) return;
    Fechar(&s_p[id]);
    s_p[id].estado = HTTPS_LIVRE;
}

/* ------------------------------------------------------------------ os autotestes */

int Https_Teste(char *msg, int max)
{
    /* 1) o curl com TLS, e o TLS é o wolfSSL */
    curl_version_info_data *v = curl_version_info(CURLVERSION_NOW);
    if (!v || !(v->features & CURL_VERSION_SSL) || !v->ssl_version || !strstr(v->ssl_version, "wolfSSL")) {
        snprintf(msg, (size_t)max, "o curl veio sem TLS ou sem o wolfSSL (%s)", v && v->ssl_version ? v->ssl_version : "?");
        return 0;
    }
    /* 2) a URL montada pelo curl */
    char host[96];
    int porta = 0, porta2 = 0;
    if (!HostDaUrl("https://www.exemplo.com.br:8443/caminho?x=1", host, sizeof host, &porta) || strcmp(host, "www.exemplo.com.br") != 0 ||
        porta != 8443 || !HostDaUrl("https://exemplo.org/", host, sizeof host, &porta2) || porta2 != 443) {
        snprintf(msg, (size_t)max, "a URL saiu errada do curl (host %s, portas %d e %d; esperava 8443 e 443)", host, porta, porta2);
        return 0;
    }
    /* 3) a conta do SNTP: uma resposta de servidor com a hora 1795000000 (11/11/2026) e uma de cliente (recusada) */
    unsigned char p[48];
    unsigned int ntp = 1795000000u + NTP_PARA_UNIX;
    memset(p, 0, sizeof p);
    p[0] = 0x1C; /* versão 3, modo 4 */
    p[1] = 2;
    p[40] = (unsigned char)(ntp >> 24);
    p[41] = (unsigned char)(ntp >> 16);
    p[42] = (unsigned char)(ntp >> 8);
    p[43] = (unsigned char)ntp;
    unsigned int t1 = Https_LerSntp(p, 48);
    p[0] = 0x1B;
    unsigned int t2 = Https_LerSntp(p, 48);
    if (t1 != 1795000000u || t2 != 0) {
        snprintf(msg, (size_t)max, "a conta do SNTP errou (%u, esperava 1795000000; o pacote de cliente deu %u)", t1, t2);
        return 0;
    }
    /* 4) as raízes, todas de uma vez */
    unsigned int t0 = Ms();
    if (s_raizes == 0) while (!RaizesPasso(16)) {}
    unsigned int ms = Ms() - t0;
    snprintf(msg, (size_t)max, "%s; %s; URL e SNTP certos; raizes: %d de %d aceitas pelo wolfSSL em %u ms", v->version, v->ssl_version,
             s_ok, s_no_pacote, ms);
    return s_raizes == 2 && s_ok >= 100;
}

int Https_TesteWs(char *msg, int max)
{
    /* 1) o curl veio com ws e wss */
    curl_version_info_data *v = curl_version_info(CURLVERSION_NOW);
    int ws = 0, wss = 0;
    for (const char *const *pr = v ? v->protocols : NULL; pr && *pr; pr++) {
        if (strcmp(*pr, "ws") == 0) ws = 1;
        if (strcmp(*pr, "wss") == 0) wss = 1;
    }
    if (!ws || !wss) {
        snprintf(msg, (size_t)max, "o curl veio sem o WebSocket (ws %d, wss %d)", ws, wss);
        return 0;
    }
    /* 2) a URL do WebSocket: o host e a porta (a 9443 dada, e a 80 do ws sem porta); a de https recusada no WsAbrir */
    char host[96];
    int porta = 0, porta2 = 0;
    if (!HostDaUrl("wss://jogo.exemplo.com:9443/lobby", host, sizeof host, &porta) || strcmp(host, "jogo.exemplo.com") != 0 ||
        porta != 9443 || !HostDaUrl("ws://exemplo.org/x", host, sizeof host, &porta2) || porta2 != 80 || Https_WsAbrir("https://exemplo.org/") != -1) {
        snprintf(msg, (size_t)max, "a URL do WebSocket saiu errada (host %s, portas %d e %d; esperava 9443 e 80)", host, porta, porta2);
        return 0;
    }
    /* 3) a fila de mensagens: a ordem, a que não cabe, a vazia e a cortada */
    char fila[64], saida[16];
    int usado = 0, ok = 1;
    ok &= Https_FilaPor(fila, &usado, sizeof fila, "um", 2);
    ok &= Https_FilaPor(fila, &usado, sizeof fila, "dois", 4);
    ok &= Https_FilaPor(fila, &usado, sizeof fila, "tres", 4);
    int usado3 = usado;
    char grande[60];
    memset(grande, 'x', sizeof grande);
    int coube = Https_FilaPor(fila, &usado, sizeof fila, grande, sizeof grande);
    int n1 = Https_FilaTirar(fila, &usado, saida, sizeof saida);
    ok &= n1 == 2 && memcmp(saida, "um", 2) == 0;
    int n2 = Https_FilaTirar(fila, &usado, saida, sizeof saida);
    ok &= n2 == 4 && memcmp(saida, "dois", 4) == 0;
    int n3 = Https_FilaTirar(fila, &usado, saida, sizeof saida);
    ok &= n3 == 4 && memcmp(saida, "tres", 4) == 0;
    int vazia = Https_FilaTirar(fila, &usado, saida, sizeof saida);
    ok &= Https_FilaPor(fila, &usado, sizeof fila, "abcdef", 6);
    int cortada = Https_FilaTirar(fila, &usado, saida, 3);
    ok &= cortada == 3 && memcmp(saida, "abc", 3) == 0 && usado == 0;
    ok &= usado3 == 16 && !coube && vazia == -1;
    snprintf(msg, (size_t)max, "curl com ws e wss; wss://jogo.exemplo.com:9443 e ws:// na 80; a fila: 3 mensagens em %d bytes, a de 60 %s, "
             "tiradas %d/%d/%d bytes na ordem, vazia %d, a cortada %d", usado3, coube ? "COUBE (errado)" : "recusada", n1, n2, n3, vazia, cortada);
    return ok;
}

int Https_TesteRede(char *msg, int max)
{
    if (Rede_Estado() != REDE_PRONTA) {
        snprintf(msg, (size_t)max, "a rede nao ficou pronta (%s)", Rede_Mensagem());
        return Rede_Estado() == REDE_SEM_PLACA ? -1 : 0;
    }
    unsigned int t0 = Ms();
    int id = Https_Pedir("https://example.com/");
    if (id < 0) {
        snprintf(msg, (size_t)max, "o pedido nao abriu");
        return 0;
    }
    long codigo = 0;
    int e;
    while ((e = Https_Estado(id, &codigo)) == HTTPS_ESPERANDO || e == HTTPS_ANDANDO) {
        Https_Quadro();
        unsigned int q = cpu_ticks();
        while (cpu_ticks() - q < 294912000u / 60u) {}
        if (Ms() - t0 > 60000u) break;
    }
    int tam = 0;
    const char *corpo = Https_Corpo(id, &tam);
    int ok = e == HTTPS_PRONTO && codigo == 200 && corpo && strstr(corpo, "Example Domain") != NULL;
    snprintf(msg, (size_t)max, "https://example.com/ -> %s %ld, %d bytes, %s; %s; em %u ms", Https_NomeEstado(e), codigo, tam,
             Https_Mensagem(id), s_hora_msg, Ms() - t0);
    Https_Soltar(id);
    return ok;
}

#endif
