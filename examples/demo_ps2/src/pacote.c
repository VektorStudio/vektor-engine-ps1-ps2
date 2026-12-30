#include "pacote.h"
#include "personagem_ia.h"

#include <stdio.h>
#include <string.h>
#include <malloc.h>
#include "disco.h"
#include "lz4.h"
#ifdef PS2_RELATORIO
#include "relatorio.h"
#endif

const Ps2ModeloIa *g_Modelos;
int g_ModelosCount;
const Ps2SomIa *g_Sons;
int g_SonsCount;

static char s_erro[96];
static int s_bytes;
/* a versão 2: o diretório (para o Pacote_Achar) e os números do último pacote */
static unsigned char *s_dir;
static int s_n_dir, s_versao, s_comprimidas, s_arrumadas, s_bytes_reais, s_com_lotes;

/* os lotes prontos da VU1 de cada objeto do pacote (item 8) */
static PacoteLotes s_lotes[MODELOS_MAX];

int Pacote_ComLotes(void) { return s_com_lotes; }
static int s_personagem; /* 1 = o personagem veio do pacote (tipo 3) */

int Pacote_TemPersonagem(void) { return s_personagem; }

#ifdef PS2_PACOTE_SALAS
/* HE2 etapa 2 (22/11): os objetos lidos do disco por sala. No boot fica só o diretório (onde está cada objeto); cada
 * objeto é lido na hora em que a sala o põe (Pacote_ObjetoCarregar) numa região fixa da RAM, que volta ao zero na troca
 * de sala (Pacote_SalaComecar): sem malloc por sala, sem vazamento nem fragmentação */
#ifndef PACOTE_SALA_KB
#define PACOTE_SALA_KB 4096
#endif
typedef struct {
    int ini, td, tr, comp;
    unsigned int soma;
} EntradaObjeto;
static EntradaObjeto s_ent[MODELOS_MAX];
static Ps2ModeloIa *s_ms; /* as tabelas dos objetos (o g_Modelos, que é const para o resto do jogo) */
static int s_nm;
static char s_caminho[64];
static unsigned char *s_sala;
static int s_sala_uso, s_sala_pico, s_sala_lidos, s_sala_falhas;
#endif

void Pacote_UsarEmbutidos(void)
{
    g_Modelos = g_ModelosIa;
    g_ModelosCount = g_ModelosIaCount;
    g_Sons = g_SonsIa;
    g_SonsCount = g_SonsIaCount;
}

const char *Pacote_Erro(void) { return s_erro; }

int Pacote_Bytes(void) { return s_bytes; }

static unsigned int Le32(const unsigned char *p) { return (unsigned)p[0] | (unsigned)p[1] << 8 | (unsigned)p[2] << 16 | (unsigned)p[3] << 24; }

static unsigned int Fnv1a(const unsigned char *p, int n)
{
    unsigned int h = 2166136261u;
    for (int i = 0; i < n; i++) {
        h ^= p[i];
        h *= 16777619u;
    }
    return h;
}

static int Falha(const char *m)
{
    snprintf(s_erro, sizeof s_erro, "%s", m);
    return 0;
}

static int CarregarV2(const char *caminho, int t);

int Pacote_Carregar(const char *caminho)
{
    Quadro_Esperar(); /* DT-303: o que a cadeia em voo lê por referência muda aqui */
    s_erro[0] = 0;
    s_versao = s_comprimidas = s_arrumadas = s_bytes_reais = s_com_lotes = 0;
    memset(s_lotes, 0, sizeof s_lotes);
    int t = Disco_Tamanho(caminho);
    if (t < 32) return Falha("o pacote nao existe no disco");
    {
        /* a versão: a 2 é lida entrada por entrada (cada uma num setor) */
        static unsigned char cab[64] __attribute__((aligned(64)));
        if (t >= 64 && Disco_LerParte(caminho, 0, cab, 64) == 64 && memcmp(cab, "PS2P", 4) == 0 && Le32(cab + 4) == 2) return CarregarV2(caminho, t);
    }
    unsigned char *d = (unsigned char *)memalign(64, (size_t)t);
    if (!d) return Falha("sem memoria para o pacote");
    if (Disco_Ler(caminho, d, t) != t) {
        free(d);
        return Falha("o pacote nao foi lido inteiro");
    }
    int nm = (int)Le32(d + 8), ns = (int)Le32(d + 12);
    if (memcmp(d, "PS2P", 4) != 0 || Le32(d + 4) != 1 || (int)Le32(d + 16) != t || nm < 0 || ns < 0 || nm > MODELOS_MAX || ns > SONS_MAX) {
        free(d);
        return Falha("cabecalho do pacote errado");
    }
    if (Fnv1a(d + 32, t - 32) != Le32(d + 20)) {
        free(d);
        return Falha("soma de conferencia do pacote errada");
    }
    Ps2ModeloIa *ms = (Ps2ModeloIa *)calloc((size_t)(nm > 0 ? nm : 1), sizeof *ms);
    Ps2SomIa *ss = (Ps2SomIa *)calloc((size_t)(ns > 0 ? ns : 1), sizeof *ss);
    if (!ms || !ss) {
        free(d);
        free(ms);
        free(ss);
        return Falha("sem memoria para as tabelas do pacote");
    }
    int o = 32;
#define ALINHAR(a) (o = (o + (a) - 1) & ~((a) - 1))
#define CABE(n) (o + (n) <= t)
    for (int i = 0; i < nm; i++) {
        ALINHAR(16);
        if (!CABE(48)) goto quebrado;
        ms[i].nome = (const char *)(d + o);
        d[o + 31] = 0;
        int verts = (int)Le32(d + o + 32), lado = (int)Le32(d + o + 36), bits = (int)Le32(d + o + 40);
        if (bits == 0) bits = 8;
        if (bits != 4 && bits != 8) goto quebrado;
        ms[i].tex_bits = 0;
        o += 48;
        /* FR7 (21/11/2026, a revisão dos agy): pela divisão, que não estoura (verts * 24 passava de 31 bits com um
         * arquivo falso e o CABE aceitava) */
        if (verts < 0 || verts % 3 != 0 || lado < 0 || lado > 256 || verts > (t - o) / 24) goto quebrado;
        ms[i].verts = verts;
        ms[i].pos = (const float *)(d + o);
        ms[i].cor = (const float *)(d + o + verts * 12);
        o += verts * 24;
        ALINHAR(16);
        if (lado > 0) {
            if (!CABE(verts * 8)) goto quebrado;
            ms[i].st = (const float *)(d + o);
            o += verts * 8;
            ALINHAR(16);
            int tb = bits == 4 ? lado * lado / 2 : lado * lado, cb = bits == 4 ? 64 : 1024;
            if (!CABE(tb)) goto quebrado;
            ms[i].tex = d + o;
            o += tb;
            ALINHAR(16);
            if (!CABE(cb)) goto quebrado;
            ms[i].clut = (const unsigned int *)(d + o);
            o += cb;
            ms[i].tex_lado = lado;
            ms[i].tex_bits = bits;
        }
    }
    for (int i = 0; i < ns; i++) {
        ALINHAR(64);
        if (!CABE(64)) goto quebrado;
        ss[i].nome = (const char *)(d + o);
        d[o + 31] = 0;
        ss[i].tamanho = (int)Le32(d + o + 32);
        ss[i].taxa = (int)Le32(d + o + 36);
        ss[i].amostras = (int)Le32(d + o + 40);
        o += 64;
        if (ss[i].tamanho < 16 || ss[i].taxa <= 0 || !CABE(ss[i].tamanho)) goto quebrado;
        ss[i].dados = d + o;
        o += ss[i].tamanho;
    }
#undef ALINHAR
#undef CABE
    g_Modelos = ms;
    g_ModelosCount = nm;
    g_Sons = ss;
    g_SonsCount = ns;
    s_bytes = t;
    s_versao = 1;
    s_bytes_reais = t;
    return 1;
quebrado:
    free(d);
    free(ms);
    free(ss);
    return Falha("o pacote esta quebrado (um bloco passa do fim)");
}

/* ------------------------------------------------------------------ a versão 2 */

const PacoteLotes *Pacote_Lotes(int modelo)
{
    return g_Modelos != g_ModelosIa && modelo >= 0 && modelo < MODELOS_MAX && s_lotes[modelo].n > 0 ? &s_lotes[modelo] : 0;
}

/* um objeto (os bytes descomprimidos da entrada, como na versão 1: nome, vértices, lado, bits, marcas e os blocos) */
static int ObjetoV2(Ps2ModeloIa *mo, PacoteLotes *lt, unsigned char *d, int t)
{
    if (t < 48) return 0;
    mo->nome = (const char *)d;
    d[31] = 0;
    int verts = (int)Le32(d + 32), lado = (int)Le32(d + 36), bits = (int)Le32(d + 40), marcas = (int)Le32(d + 44);
    if (verts < 0 || verts % 3 != 0 || lado < 0 || lado > 256 || (lado > 0 && bits != 4 && bits != 8)) return 0;
    int o = 48;
#define ALINHAR(a) (o = (o + (a) - 1) & ~((a) - 1))
#define CABE(n) ((n) >= 0 && o + (n) <= t)
    if (verts > (t - o) / 24 || !CABE(verts * 24)) return 0; /* FR7: pela divisão antes (o produto pode dar a volta) */
    mo->verts = verts;
    mo->pos = (const float *)(d + o);
    mo->cor = (const float *)(d + o + verts * 12);
    o += verts * 24;
    ALINHAR(16);
    if (lado > 0) {
        if (!CABE(verts * 8)) return 0;
        mo->st = (const float *)(d + o);
        o += verts * 8;
        ALINHAR(16);
        /* arrumada para o GS: o mesmo tamanho (8 bits: lado x lado; 4 bits: a metade), só a ordem dos bytes muda */
        int tb = bits == 4 ? lado * lado / 2 : lado * lado, cb = bits == 4 ? 64 : 1024;
        if (!CABE(tb)) return 0;
        mo->tex = d + o;
        o += tb;
        ALINHAR(16);
        if (!CABE(cb)) return 0;
        mo->clut = (const unsigned int *)(d + o);
        o += cb;
        mo->tex_lado = lado;
        mo->tex_bits = bits | ((marcas & 1) && lado >= 128 && lado % 128 == 0 ? PACOTE_TEX_GS : 0);
        if (mo->tex_bits & PACOTE_TEX_GS) s_arrumadas++;
    }
    /* os lotes prontos (marca 2): "LOTE", lotes, qwords dos dados, o prefixo; a tabela; os dados (alinhados a 16) */
    memset(lt, 0, sizeof *lt);
    if (marcas & 2) {
        ALINHAR(16);
        if (!CABE(16)) return 0;
        int compacto = memcmp(d + o, "LOTC", 4) == 0; /* o formato menor (HE2 etapa 2a): o passo e o mínimo depois */
        if (!compacto && memcmp(d + o, "LOTE", 4) != 0) return 0;
        int n = (int)Le32(d + o + 4), qw = (int)Le32(d + o + 8), p = (int)Le32(d + o + 12);
        o += 16;
        if (compacto) {
            if (!CABE(32)) return 0;
            float f[8];
            memcpy(f, d + o, sizeof f);
            o += 32;
            for (int e = 0; e < 3; e++) {
                /* nada de NaN, infinito ou passo zero (o arquivo pode vir quebrado) */
                if (!(f[e] > 0.0f && f[e] < 1.0e4f) || !(f[4 + e] > -1.0e6f && f[4 + e] < 1.0e6f)) return 0;
                lt->passo[e] = f[e];
                lt->minimo[e] = f[4 + e];
            }
            memset(lt->desq, 0, sizeof lt->desq);
            for (int e = 0; e < 3; e++) {
                lt->desq[e * 5] = f[e];
                lt->desq[12 + e] = f[4 + e] - f[e] * PACOTE_LOTE_BASE;
            }
            lt->desq[15] = 1.0f;
        }
        if (n <= 0 || qw <= 0 || (p != 0 && p != 2) || !CABE(n * 16)) return 0;
        const unsigned char *tab = d + o;
        o += n * 16;
        if (!CABE(qw * 16)) return 0;
        for (int i = 0; i < n; i++) {
            int k = (int)Le32(tab + 16 * i), ini = (int)Le32(tab + 16 * i + 4), q = (int)Le32(tab + 16 * i + 8);
            if (k <= 0 || k % 3 != 0 || ini < 0 || q <= 0 || ini + q > qw) return 0;
        }
        lt->n = n;
        lt->compacto = compacto;
        lt->p = p;
        lt->qwords = qw;
        lt->tab = (const int(*)[4])tab;
        lt->dados = (const u128 *)(d + o);
        s_com_lotes++;
    }
#undef ALINHAR
#undef CABE
    return 1;
}

static int SomV2(Ps2SomIa *so, unsigned char *d, int t)
{
    if (t < 64) return 0;
    so->nome = (const char *)d;
    d[31] = 0;
    so->tamanho = (int)Le32(d + 32);
    so->taxa = (int)Le32(d + 36);
    so->amostras = (int)Le32(d + 40);
    if (so->tamanho < 16 || so->taxa <= 0 || so->tamanho > t - 64) return 0;
    so->dados = d + 64;
    return 1;
}

static int CarregarV2(const char *caminho, int t)
{
    static unsigned char cab[64] __attribute__((aligned(64)));
    if (Disco_LerParte(caminho, 0, cab, 64) != 64) return Falha("o cabecalho do pacote nao foi lido");
    int n = (int)Le32(cab + 8), nm = (int)Le32(cab + 20), ns = (int)Le32(cab + 24), np = (int)Le32(cab + 28);
    if ((int)Le32(cab + 12) != t || n < 0 || n > MODELOS_MAX + SONS_MAX + 1 || nm < 0 || ns < 0 || nm > MODELOS_MAX || ns > SONS_MAX ||
        np < 0 || np > 1 || nm + ns + np != n ||
        64 + 32 * n > t)
        return Falha("cabecalho do pacote (v2) errado");
    unsigned char *dir = (unsigned char *)memalign(64, (size_t)(32 * n + 16));
    Ps2ModeloIa *ms = (Ps2ModeloIa *)calloc((size_t)(nm > 0 ? nm : 1), sizeof *ms);
    Ps2SomIa *ss = (Ps2SomIa *)calloc((size_t)(ns > 0 ? ns : 1), sizeof *ss);
    unsigned char *visto = (unsigned char *)calloc((size_t)(n > 0 ? n : 1), 1);
    const char *erro = 0;
    if (!dir || !ms || !ss || !visto) {
        erro = "sem memoria para o diretorio do pacote";
        goto falhou;
    }
    if (n > 0 && Disco_LerParte(caminho, 64, dir, 32 * n) != 32 * n) {
        erro = "o diretorio do pacote nao foi lido";
        goto falhou;
    }
    if (Fnv1a(dir, 32 * n) != Le32(cab + 16)) {
        erro = "soma de conferencia do diretorio errada";
        goto falhou;
    }
    for (int k = 0; k < n; k++) {
        const unsigned char *e = dir + 32 * k;
        int tipo = (int)Le32(e + 4), ini = (int)Le32(e + 8), td = (int)Le32(e + 12), tr = (int)Le32(e + 16), comp = (int)Le32(e + 20);
        int ordem = (int)Le32(e + 28);
        unsigned int soma = Le32(e + 24);
        if (k > 0 && Le32(e) < Le32(e - 32)) {
            erro = "o diretorio do pacote fora de ordem";
            goto falhou;
        }
        int lugar = tipo == 1 ? ordem : (tipo == 2 ? nm + ordem : nm + ns + ordem);
        if (tipo < 1 || tipo > 3 || ini % 2048 != 0 || ini < 64 + 32 * n || td <= 0 || tr <= 0 || ini > t - td || (comp != 0 && comp != 1) ||
            (comp == 0 && td != tr) || ordem < 0 || ordem >= (tipo == 1 ? nm : (tipo == 2 ? ns : np)) || visto[lugar]) {
            erro = "uma entrada do diretorio do pacote esta errada";
            goto falhou;
        }
        visto[lugar] = 1;
#ifdef PS2_PACOTE_SALAS
        if (tipo == 1) { /* o objeto fica no disco: a sala lê quando o puser (Pacote_ObjetoCarregar) */
            s_ent[ordem] = (EntradaObjeto){ ini, td, tr, comp, soma };
            continue;
        }
#endif
        /* a entrada: lida do setor dela e, se veio em LZ4, descomprimida (os dados ficam na memória: as tabelas apontam
         * para eles) */
        unsigned char *bruto = (unsigned char *)memalign(64, (size_t)td);
        if (!bruto) {
            erro = "sem memoria para uma entrada do pacote";
            goto falhou;
        }
        if (Disco_LerParte(caminho, ini, bruto, td) != td) {
            free(bruto);
            erro = "uma entrada do pacote nao foi lida";
            goto falhou;
        }
        unsigned char *d = bruto;
        if (comp == 1) {
            d = (unsigned char *)memalign(64, (size_t)tr);
            if (!d || Lz4_Descomprimir(bruto, td, d, tr) != tr) {
                free(bruto);
                free(d);
                erro = "uma entrada LZ4 do pacote esta quebrada";
                goto falhou;
            }
            free(bruto);
            s_comprimidas++;
        }
        if (Fnv1a(d, tr) != soma) {
            free(d);
            erro = "soma de conferencia de uma entrada errada";
            goto falhou;
        }
        if (!(tipo == 1 ? ObjetoV2(&ms[ordem], &s_lotes[ordem], d, tr) : (tipo == 2 ? SomV2(&ss[ordem], d, tr) : PersIa_DoPacote(d, tr)))) {
            free(d);
            erro = "uma entrada do pacote esta quebrada (um bloco passa do fim)";
            goto falhou;
        }
        s_bytes_reais += tr;
        if (tipo == 3) s_personagem = 1;
    }
#ifdef PS2_PACOTE_SALAS
    /* a região da sala: uma vez só (o pacote é lido uma vez por jogo) */
    if (!s_sala) s_sala = (unsigned char *)memalign(64, (size_t)PACOTE_SALA_KB * 1024);
    if (!s_sala) {
        erro = "sem memoria para a regiao dos objetos da sala";
        goto falhou;
    }
    s_ms = ms;
    s_nm = nm;
    snprintf(s_caminho, sizeof s_caminho, "%s", caminho);
    s_sala_uso = s_sala_pico = s_sala_lidos = s_sala_falhas = 0;
#endif
    free(visto);
    free(s_dir);
    s_dir = dir;
    s_n_dir = n;
    g_Modelos = ms;
    g_ModelosCount = nm;
    g_Sons = ss;
    g_SonsCount = ns;
    s_bytes = t;
    s_versao = 2;
    return 1;
falhou:
    /* (as entradas já lidas ficam: o jogo segue com os assets embutidos e o pacote não é mais usado) */
    free(dir);
    free(ms);
    free(ss);
    free(visto);
    s_comprimidas = s_arrumadas = s_bytes_reais = s_com_lotes = 0;
    return Falha(erro);
}

int Pacote_Achar(int tipo, const char *nome)
{
    if (!s_dir || !nome) return -1;
    char chave[48];
    snprintf(chave, sizeof chave, "%s%s", tipo == 1 ? "modelo/" : "som/", nome);
    unsigned int h = Fnv1a((const unsigned char *)chave, (int)strlen(chave));
    int lo = 0, hi = s_n_dir;
    while (lo < hi) { /* a 1ª entrada com a chave >= h */
        int m = (lo + hi) / 2;
        if (Le32(s_dir + 32 * m) < h) lo = m + 1;
        else hi = m;
    }
    for (int k = lo; k < s_n_dir && Le32(s_dir + 32 * k) == h; k++) {
        const unsigned char *e = s_dir + 32 * k;
        int ordem = (int)Le32(e + 28);
        if ((int)Le32(e + 4) != tipo) continue;
        const char *n = tipo == 1 ? g_Modelos[ordem].nome : g_Sons[ordem].nome;
        if (n && strcmp(n, nome) == 0) return ordem;
#ifdef PS2_PACOTE_SALAS
        if (tipo == 1 && !n) return ordem; /* o objeto ainda no disco: vale a chave (o nome é conferido ao ler) */
#endif
    }
    return -1;
}

#ifdef PS2_PACOTE_SALAS
int Pacote_ModoSala(void) { return s_ms != 0 && g_Modelos == s_ms; }

int Pacote_ObjetoCarregar(int k)
{
    if (!Pacote_ModoSala() || k < 0 || k >= s_nm) return 0;
    if (s_ms[k].verts > 0) return 1; /* já está na sala */
    const EntradaObjeto *e = &s_ent[k];
    int lugar = (s_sala_uso + 63) & ~63;
    if (e->tr <= 0 || e->tr > PACOTE_SALA_KB * 1024 - lugar) {
        s_sala_falhas++;
        return 0; /* não cabe na região da sala (o "pacoteSalaKb") */
    }
    unsigned char *d = s_sala + lugar, *bruto = d;
    if (e->comp == 1 && !(bruto = (unsigned char *)memalign(64, (size_t)e->td))) {
        s_sala_falhas++;
        return 0;
    }
    int ok = Disco_LerParte(s_caminho, e->ini, bruto, e->td) == e->td && (e->comp == 0 || Lz4_Descomprimir(bruto, e->td, d, e->tr) == e->tr);
    if (bruto != d) free(bruto);
    if (ok) ok = Fnv1a(d, e->tr) == e->soma;
    if (ok) {
        int lotes_antes = s_com_lotes;
        ok = ObjetoV2(&s_ms[k], &s_lotes[k], d, e->tr);
        if (!ok) s_com_lotes = lotes_antes;
    }
    if (!ok) {
        memset(&s_ms[k], 0, sizeof s_ms[k]);
        memset(&s_lotes[k], 0, sizeof s_lotes[k]);
        s_sala_falhas++;
        return 0;
    }
    s_sala_uso = lugar + e->tr;
    if (s_sala_uso > s_sala_pico) s_sala_pico = s_sala_uso;
    s_sala_lidos++;
#ifdef PS2_RELATORIO
    if ((s_sala_lidos & 15) == 1) { /* 22/11: o progresso da leitura no registro do pendrive (o console parou na 1a sala) */
        char m[64];
        snprintf(m, sizeof m, "objeto %d da sala lido do disco (%d KB)", s_sala_lidos, s_sala_uso / 1024);
        Rel_Marco(m);
    }
#endif
    return 1;
}

int Pacote_ObjetoPorNome(const char *nome)
{
    int k = Pacote_Achar(1, nome);
    if (k < 0 || !Pacote_ObjetoCarregar(k)) return -1;
    return strcmp(g_Modelos[k].nome, nome) == 0 ? k : -1; /* (a chave igual de outro nome: não é este) */
}

void Pacote_SalaComecar(void)
{
    if (!Pacote_ModoSala()) return;
    Quadro_Esperar(); /* DT-303: a cadeia em voo lê os lotes da sala que sai */
    for (int k = 0; k < s_nm; k++)
        if (s_ms[k].verts > 0 || s_ms[k].nome) {
            memset(&s_ms[k], 0, sizeof s_ms[k]);
            memset(&s_lotes[k], 0, sizeof s_lotes[k]);
        }
    s_sala_uso = s_sala_lidos = s_sala_falhas = 0;
    s_com_lotes = s_arrumadas = 0;
}

void Pacote_SalaInfo(int *lidos, int *falhas, int *uso, int *pico, int *cap)
{
    *lidos = s_sala_lidos;
    *falhas = s_sala_falhas;
    *uso = s_sala_uso;
    *pico = s_sala_pico;
    *cap = PACOTE_SALA_KB * 1024;
}
#endif

void Pacote_Info(int *versao, int *entradas, int *comprimidas, int *arrumadas, int *bytes_reais)
{
    *versao = s_versao;
    *entradas = s_versao == 2 ? s_n_dir : g_ModelosCount + g_SonsCount;
    *comprimidas = s_comprimidas;
    *arrumadas = s_arrumadas;
    *bytes_reais = s_bytes_reais;
}
