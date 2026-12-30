#include "voz.h"

#include <stdio.h>
#include <string.h>
#include <stdlib.h>
#include <math.h>
#ifndef VOZ_SO_LOGICA
#include <kernel.h>
#include "disco.h"
#endif

/* os coeficientes do SPU x 64 (F0, F1): os mesmos do VagAdpcmEncoder do Studio */
static const int FILTROS[5][2] = { { 0, 0 }, { 60, 0 }, { 115, -52 }, { 98, -55 }, { 122, -60 } };

int Voz_Bloco(const unsigned char *b, short *saida, int *h1, int *h2)
{
    int shift = b[0] & 0x0F, filtro = (b[0] >> 4) & 0x07;
    if (filtro > 4) filtro = 4;
    if (shift > 12) shift = 12;
    for (int i = 0; i < 28; i++) {
        int nib = (b[2 + i / 2] >> ((i & 1) * 4)) & 0x0F;
        int s = (short)(nib << 12) >> shift;
        s += (*h1 * FILTROS[filtro][0] + *h2 * FILTROS[filtro][1]) >> 6;
        if (s > 32767) s = 32767;
        if (s < -32768) s = -32768;
        saida[i] = (short)s;
        *h2 = *h1;
        *h1 = s;
    }
    return b[1];
}

/* ------------------------------------------------------------------ a fonte e o anel */
typedef struct {
    volatile int cheio;  /* 0 = livre, 1 = com dados */
    int n;               /* bytes de dados */
    unsigned char d[VOZ_PEDACO] __attribute__((aligned(64)));
} Pedaco;

static Pedaco s_anel[VOZ_PEDACOS];
static char s_caminho[96];
static const unsigned char *s_mem;
static int s_total, s_lido;            /* o arquivo inteiro e quanto a thread já leu */
static volatile int s_ativa, s_fim_leitura, s_geracao;
static int s_ler_prox, s_usar, s_pos;  /* o pedaço que a thread enche a seguir; o que a mistura usa e o byte dentro dele */
static int s_taxa, s_dados, s_consumido; /* a taxa da voz, os bytes de ADPCM do arquivo e os já usados */
static int s_h1, s_h2, s_volume;
static short s_amostras[28];
static int s_na, s_ia;                 /* as amostras decodificadas do bloco atual e a próxima */
static unsigned int s_frac;            /* a posição entre duas amostras (16.16) */
static int s_atual, s_anterior;
static int s_pedacos, s_esperas, s_tocadas;

static int Be32(const unsigned char *p) { return (int)(((unsigned)p[0] << 24) | ((unsigned)p[1] << 16) | ((unsigned)p[2] << 8) | p[3]); }

/* lê o próximo pedaço da fonte (da thread, ou direto no teste sem thread) */
static int LerPedaco(Pedaco *pd, int g)
{
    int n = s_total - s_lido;
    if (n > VOZ_PEDACO) n = VOZ_PEDACO;
    if (n <= 0) return 0;
    if (s_mem) memcpy(pd->d, s_mem + s_lido, (size_t)n);
#ifndef VOZ_SO_LOGICA
    else if (Disco_LerParte(s_caminho, s_lido, pd->d, n) != n)
        return -1;
#else
    else
        return -1;
#endif
    /* FR7 (21/11/2026, a revisão dos agy): a voz trocada durante a leitura do disco (Comecar zerou o s_lido e o anel):
     * o pedaço lido é da voz antiga e não pode andar o s_lido nem marcar o anel da nova */
    if (g != s_geracao) return 0;
    s_lido += n;
    pd->n = n;
    pd->cheio = 1;
    s_pedacos++;
    return n;
}

/* enche os pedaços livres, em ordem */
static void Encher(void)
{
    while (s_ativa && !s_fim_leitura && !s_anel[s_ler_prox].cheio) {
        int g = s_geracao, r = LerPedaco(&s_anel[s_ler_prox], g);
        if (g != s_geracao) return; /* a voz foi trocada no meio */
        if (r <= 0) {
            s_fim_leitura = 1;
            return;
        }
        s_ler_prox = (s_ler_prox + 1) % VOZ_PEDACOS;
    }
}

#ifndef VOZ_SO_LOGICA
/* a thread de leitura: prioridade acima da do jogo, mas quase sempre parada (no semáforo ou esperando o IOP na
 * leitura): o jogo segue enquanto o disco trabalha */
static int s_sema = -1, s_thread = -1, s_prio_jogo = -1, s_prio_leitora = -1;
static unsigned char s_pilha[16 * 1024] __attribute__((aligned(16)));
extern void *_gp;

static void Leitora(void *arg)
{
    (void)arg;
    for (;;) {
        WaitSema(s_sema);
        Encher();
    }
}

int Voz_Iniciar(void)
{
    if (s_thread >= 0) return 1;
    ee_sema_t sm = { .init_count = 0, .max_count = 1, .option = 0 };
    s_sema = CreateSema(&sm);
    if (s_sema < 0) return 0;
    /* a leitora tem de ficar acima do jogo: o jogo começa na prioridade 1 (a mais alta que o ps2sdk usa); ele desce para a
     * 2 e a leitora fica na 1 (ela quase nunca está pronta: espera no semáforo ou o IOP terminar a leitura) */
    ee_thread_status_t st;
    int jogo = ReferThreadStatus(GetThreadId(), &st) >= 0 ? st.current_priority : 1;
    if (jogo <= 1) {
        ChangeThreadPriority(GetThreadId(), 2);
        jogo = 2;
    }
    int prio = jogo - 1;
    s_prio_jogo = jogo;
    s_prio_leitora = prio;
    ee_thread_t t = { .func = (void *)Leitora, .stack = s_pilha, .stack_size = sizeof s_pilha, .gp_reg = &_gp, .initial_priority = prio };
    s_thread = CreateThread(&t);
    if (s_thread < 0) return 0;
    StartThread(s_thread, NULL);
    return 1;
}

static void Pedir(void)
{
    if (s_sema >= 0) SignalSema(s_sema);
    else Encher();
}
#else
int Voz_Iniciar(void) { return 1; }
static void Pedir(void) { Encher(); }
#endif

static int Comecar(int volume)
{
    s_geracao++;
    for (int k = 0; k < VOZ_PEDACOS; k++) s_anel[k].cheio = 0;
    s_lido = 0;
    s_ler_prox = s_usar = s_pos = 0;
    s_fim_leitura = 0;
    s_h1 = s_h2 = 0;
    s_na = s_ia = 0;
    s_frac = 0x10000u; /* a 1ª saída já pega a 1ª amostra da voz */
    s_atual = s_anterior = 0;
    s_pedacos = s_esperas = s_tocadas = 0;
    s_consumido = 0;
    s_volume = volume < 0 ? 0 : (volume > 100 ? 100 : volume);
    s_ativa = 1;
    /* o 1º pedaço já aqui (o cabeçalho diz a taxa): sem ele, a voz não começa */
    Encher();
    Pedaco *pd = &s_anel[0];
    if (!pd->cheio || pd->n < 48 || memcmp(pd->d, "VAGp", 4) != 0) {
        s_ativa = 0;
        return 0;
    }
    s_dados = Be32(pd->d + 12);
    s_taxa = Be32(pd->d + 16);
    if (s_taxa < 4000 || s_taxa > 48000 || s_dados <= 0) {
        s_ativa = 0;
        return 0;
    }
    s_pos = 48;
    Pedir();
    return 1;
}

int Voz_Tocar(const char *caminho, int volume)
{
    s_ativa = 0;
    size_t t = strlen(caminho);
    if (t >= sizeof s_caminho) return 0;
    memcpy(s_caminho, caminho, t + 1);
    s_mem = 0;
#ifndef VOZ_SO_LOGICA
    s_total = Disco_Tamanho(caminho);
#else
    s_total = -1;
#endif
    if (s_total < 48) return 0;
    return Comecar(volume);
}

int Voz_TocarMemoria(const unsigned char *dados, int tamanho, int volume)
{
    s_ativa = 0;
    s_mem = dados;
    s_total = tamanho;
    if (!dados || tamanho < 48) return 0;
    return Comecar(volume);
}

void Voz_Parar(void)
{
    s_ativa = 0;
    s_geracao++;
}

int Voz_Tocando(void) { return s_ativa; }

void Voz_Estado(int *pedacos, int *esperas, int *amostras)
{
    *pedacos = s_pedacos;
    *esperas = s_esperas;
    *amostras = s_tocadas;
}

/* a próxima amostra decodificada da voz (na taxa dela); 0 = não há agora (esperando a leitura) e -1 = acabou */
static int Proxima(int *s)
{
    if (s_ia >= s_na) {
        if (s_consumido >= s_dados) return -1;
        Pedaco *pd = &s_anel[s_usar];
        if (!pd->cheio) return s_fim_leitura ? -1 : 0;
        if (s_pos + 16 > pd->n) {
            /* (os pedaços têm múltiplos de 16 bytes depois do cabeçalho de 48: o fim do pedaço é o fim de um bloco) */
            pd->cheio = 0;
            s_usar = (s_usar + 1) % VOZ_PEDACOS;
            s_pos = 0;
            Pedir();
            return Proxima(s);
        }
        int flags = Voz_Bloco(pd->d + s_pos, s_amostras, &s_h1, &s_h2);
        s_pos += 16;
        s_consumido += 16;
        s_na = 28;
        s_ia = 0;
        if (flags & 1) s_consumido = s_dados; /* o bloco com a marca de fim: este é o último */
    }
    *s = s_amostras[s_ia++];
    return 1;
}

static int s_geral = 100; /* ED2 (21/11): o volume da voz das opções, por cima do volume de cada fala */
void Voz_VolumeGeral(int v) { s_geral = v < 0 ? 0 : (v > 100 ? 100 : v); }

int Voz_Misturar(float *mix, int n)
{
    if (!s_ativa) return 0;
    unsigned int passo = (unsigned int)(((unsigned long long)s_taxa << 16) / 24000u);
    float vol = (float)(s_volume * s_geral) / 10000.0f;
    int com = 0;
    for (int i = 0; i < n; i++) {
        while (s_frac >= 0x10000u) {
            int s, r = Proxima(&s);
            if (r < 0) {
                s_ativa = 0;
                return com;
            }
            if (r == 0) {
                s_esperas++; /* a leitura atrasou: um pedaço de silêncio (o disco volta no próximo quadro) */
                return com;
            }
            s_anterior = s_atual;
            s_atual = s;
            s_frac -= 0x10000u;
        }
        /* a interpolação linear entre a amostra anterior e a atual */
        float t = (float)s_frac * (1.0f / 65536.0f);
        float v = ((float)s_anterior + ((float)s_atual - (float)s_anterior) * t) * vol;
        mix[2 * i] += v;
        mix[2 * i + 1] += v;
        s_frac += passo;
        com++;
        s_tocadas++;
    }
    return com;
}

/* ------------------------------------------------------------------ o teste */
/* uma voz de teste com o filtro 0: cada bloco com o shift em que as 28 amostras cabem nos nibbles (-8..7) */
static int GerarVag(unsigned char *o, int amostras, int taxa, short *decod)
{
    int blocos = (amostras + 27) / 28, dados = (blocos + 1) * 16;
    memset(o, 0, 48);
    memcpy(o, "VAGp", 4);
    o[7] = 0x20;
    o[12] = (unsigned char)(dados >> 24), o[13] = (unsigned char)(dados >> 16), o[14] = (unsigned char)(dados >> 8), o[15] = (unsigned char)dados;
    o[16] = (unsigned char)(taxa >> 24), o[17] = (unsigned char)(taxa >> 16), o[18] = (unsigned char)(taxa >> 8), o[19] = (unsigned char)taxa;
    for (int b = 0; b < blocos; b++) {
        unsigned char *k = o + 48 + 16 * b;
        short x[28];
        int maior = 0;
        for (int i = 0; i < 28; i++) {
            int a = b * 28 + i;
            x[i] = a < amostras ? (short)(8000.0f * sinf(6.2831853f * 440.0f * (float)a / (float)taxa)) : 0;
            if (abs(x[i]) > maior) maior = abs(x[i]);
        }
        int shift = 12;
        while (shift > 0 && (maior >> (12 - shift)) > 7) shift--;
        k[0] = (unsigned char)shift;
        k[1] = 0;
        for (int i = 0; i < 28; i++) {
            int passo = 1 << (12 - shift), nib = x[i] >= 0 ? (x[i] + passo / 2) / passo : -((-x[i] + passo / 2) / passo);
            if (nib > 7) nib = 7;
            if (nib < -8) nib = -8;
            k[2 + i / 2] |= (unsigned char)((nib & 0x0F) << ((i & 1) * 4));
        }
    }
    unsigned char *fim = o + 48 + 16 * blocos;
    memset(fim, 0, 16);
    fim[1] = 1; /* a marca de fim */
    int h1 = 0, h2 = 0, n = 0;
    for (int b = 0; b < blocos; b++, n += 28) Voz_Bloco(o + 48 + 16 * b, decod + n, &h1, &h2);
    return 48 + dados;
}

#ifndef VOZ_SO_LOGICA
static const char *Prioridades(void)
{
    static char p[48];
    snprintf(p, sizeof p, " (prioridade do jogo %d, da leitora %d)", s_prio_jogo, s_prio_leitora);
    return p;
}
#else
static const char *Prioridades(void) { return ""; }
#endif

int Voz_Teste(char *msg, int max)
{
    int erros = 0;
    /* (1) o bloco à mão: o filtro 4 (122, -60) e o shift 12 com o nibble 0, o histórico 1000 e 500: (122000 - 30000) >> 6 =
     * 1437; o filtro 0 e o shift 0 com os nibbles 1 e -8: 4096 e -32768 */
    unsigned char b[16] = { 0 };
    short s[28];
    int h1 = 1000, h2 = 500;
    b[0] = 0x4C;
    Voz_Bloco(b, s, &h1, &h2);
    int v0 = s[0];
    if (v0 != 1437) erros++;
    memset(b, 0, sizeof b);
    b[2] = 0x81; /* a amostra 0 = 1, a 1 = -8 */
    h1 = h2 = 0;
    Voz_Bloco(b, s, &h1, &h2);
    if (s[0] != 4096 || s[1] != -32768) erros++;
    /* (2) 3 s a 24000 Hz (41 KB: mais que o anel de 32 KB) tocados pela thread e misturados */
    const int amostras = 3 * 24000;
    unsigned char *vag = (unsigned char *)malloc(48 + ((amostras + 27) / 28 + 1) * 16);
    short *ref = (short *)calloc((size_t)((amostras + 27) / 28 * 28 + 28), sizeof(short)); /* + o bloco do fim (zeros) */
    float *mix = (float *)malloc(sizeof(float) * 2 * 512);
    if (!vag || !ref || !mix) {
        free(vag);
        free(ref);
        free(mix);
        snprintf(msg, (size_t)max, "sem memoria");
        return 0;
    }
    int tam = GerarVag(vag, amostras, 24000, ref);
    long long dif = 0;
    int tocadas = 0, voltas = 0, primeira = -1;
    if (!Voz_TocarMemoria(vag, tam, 100)) erros++;
    while (Voz_Tocando() && voltas++ < 1000) {
        for (int i = 0; i < 2 * 512; i++) mix[i] = 0.0f;
        int c = Voz_Misturar(mix, 512);
        for (int i = 0; i < c; i++, tocadas++) {
            /* a taxa da voz igual à da saída: a amostra i da saída é a i - 1 da voz (a interpolação começa entre 0 e a 1ª) */
            int k = tocadas - 1;
            float e = k >= 0 ? (float)ref[k] : 0.0f;
            float d = fabsf(mix[2 * i] - e) + fabsf(mix[2 * i + 1] - e);
            if (d > 0.5f && primeira < 0) primeira = tocadas;
            dif += (long long)d;
        }
    }
    int pedacos, esperas, total;
    Voz_Estado(&pedacos, &esperas, &total);
    free(vag);
    free(ref);
    free(mix);
    if (dif != 0 || tocadas < amostras || pedacos < 5) erros++;
    snprintf(msg, (size_t)max, "bloco %d (1437); %d pedacos, %d amostras, dif %lld (1a %d), %d esperas%s", v0, pedacos, tocadas, dif, primeira, esperas,
             Prioridades());
    return erros == 0;
}

#ifndef VOZ_SO_LOGICA
/* compara a voz que está tocando com ref (n amostras), misturando até acabar; devolve a diferença e as amostras */
static long long Comparar(const short *ref, int n, int *tocadas, int *voltas)
{
    static float mix[2 * 512];
    long long dif = 0;
    *tocadas = 0;
    *voltas = 0;
    while (Voz_Tocando() && (*voltas)++ < 200000) {
        for (int i = 0; i < 2 * 512; i++) mix[i] = 0.0f;
        int c = Voz_Misturar(mix, 512);
        for (int i = 0; i < c; i++, (*tocadas)++) {
            int k = *tocadas - 1;
            float e = k >= 0 && k < n ? (float)ref[k] : 0.0f;
            dif += (long long)(fabsf(mix[2 * i] - e) + fabsf(mix[2 * i + 1] - e));
        }
    }
    return dif;
}

int Voz_TesteDisco(char *msg, int max) { return Voz_TesteArquivo("VOZ/TESTE.VAG", msg, max); }

int Voz_TesteArquivo(const char *arq, char *msg, int max)
{
    int tam = Disco_Tamanho(arq);
    if (tam < 64) {
        snprintf(msg, (size_t)max, "%s nao esta no disco (%d)", arq, tam);
        return -1;
    }
    unsigned char *todo = (unsigned char *)malloc((size_t)tam);
    int blocos = (tam - 48) / 16;
    short *ref = (short *)calloc((size_t)blocos * 28 + 28, sizeof(short));
    if (!todo || !ref || Disco_Ler(arq, todo, tam) != tam) {
        free(todo);
        free(ref);
        snprintf(msg, (size_t)max, "nao leu %s inteiro", arq);
        return 0;
    }
    int h1 = 0, h2 = 0, n = 0;
    for (int b = 0; b < blocos; b++, n += 28)
        if (Voz_Bloco(todo + 48 + 16 * b, ref + n, &h1, &h2) & 1) break;
    free(todo);
    int tocadas = 0, voltas = 0;
    int comecou = Voz_Tocar(arq, 100);
    long long dif = comecou ? Comparar(ref, n, &tocadas, &voltas) : -1;
    free(ref);
    int pedacos, esperas, total;
    Voz_Estado(&pedacos, &esperas, &total);
    int ok = comecou && dif == 0 && tocadas >= n && pedacos >= (tam + VOZ_PEDACO - 1) / VOZ_PEDACO;
    snprintf(msg, (size_t)max, "%s%s (%d bytes) em %d pedacos pela thread, %d amostras iguais ao arquivo lido inteiro (diferenca %lld), %d esperas pelo disco",
             Disco_Raiz(), arq, tam, pedacos, tocadas, dif, esperas);
    return ok;
}
#endif
