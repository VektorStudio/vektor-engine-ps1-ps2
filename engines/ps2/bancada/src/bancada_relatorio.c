/*
 * Bancada do PS2 (P78 Fase C): o relatório da sessão no cartão de memória e na pasta grande (pendrive/host), sempre
 * dentro de BANCADA/ (a regra de convivência com o OPL: nada fora de BANCADA/ é aberto para escrita; todo caminho sai de
 * Caminho(), e o test_bancada_base confere que nenhum open/mkdir tem caminho fixo fora de BANCADA).
 *
 * Layout (docs/bancada/FORMATO_RELATORIO.md):
 *   BANCADA/INDICE.CSV, CATALOGO_DE_BANCADA.TXT (só na pasta grande)
 *   BANCADA/CONSOLES/<ID>/FICHA.TXT, COMPARATIVO.TXT
 *   BANCADA/CONSOLES/<ID>/SESSAO_nnnn/LAUDO.TXT (os dois); MEDIDAS.CSV, LEITOR.CSV, MEMORIAS.TXT, CONTROLES.CSV,
 *     LEITOR_AMOSTRAS.CSV, RELATORIO.TXT, RELATORIO.HTML (só na pasta grande)
 * No cartão: a pasta /BANCADA com o icon.sys e o ícone (o título sem acento: a BIOS mostra Shift-JIS).
 * CSV com ";" e vírgula decimal (o Excel em pt-BR abre direto).
 */
#include "bancada.h"
#include "som_iop.h"

#include <stdio.h>
#include <string.h>
#include <malloc.h>
#include <stdlib.h>
#include <fcntl.h>
#include <unistd.h>
#include <dirent.h>
#include <sys/stat.h>
#include <errno.h>
#include <kernel.h>
#include <libmc.h>
#include <libcdvd.h>
#include <osd_config.h>
#include "icone_ia.h"

#define IOP_O_RDONLY 0x0001
#define IOP_O_WRONLY 0x0002
#define IOP_O_CREAT 0x0200
#define IOP_O_TRUNC 0x0400

enum { D_CARTAO = 0, D_GRANDE = 1 };

static char s_grande[160];       /* "mass:/OPL/BANCADA" (sem a barra no fim); "" = sem pasta grande */
static char s_grande_pai[160];   /* "mass:/OPL" quando a pasta OPL tiver de ser criada; "" = não */
static int s_grande_pronta;

const char *Bancada_NomeDestino(int d)
{
    return d == DESTINO_CARTAO ? "Cartão" : (d == DESTINO_PENDRIVE ? "Pendrive/HD" : "Os dois");
}

/* ------------------------------------------------------------------ a pasta grande pela origem */

static int PastaExiste(const char *p)
{
    DIR *d = opendir(p);
    if (!d) return 0;
    closedir(d);
    return 1;
}

/* a raiz do aparelho ("mass:/") ou, no host: (o PC do gate), a pasta do ELF */
static void Raiz(char *out, int max)
{
    const char *o = g_Med.origem;
    const char *dois = strchr(o, ':');
    int pos = 0;
    out[0] = 0;
    if (!dois) return;
    if (g_Med.origem_tipo == ORIGEM_HOST) {
        const char *fim = dois + 1;
        for (const char *c = dois + 1; *c; c++)
            if (*c == '/' || *c == '\\') fim = c + 1;
        bancada_texto_anexar(out, max, &pos, "%.*s", (int)(fim - o), o);
        return;
    }
    bancada_texto_anexar(out, max, &pos, "%.*s/", (int)(dois - o + 1), o);
}

const char *Bancada_PastaGrande(void)
{
    if (s_grande_pronta) return s_grande;
    s_grande_pronta = 1;
    s_grande[0] = s_grande_pai[0] = 0;
    int t = g_Med.origem_tipo;
    if (t != ORIGEM_PENDRIVE && t != ORIGEM_HOST) return s_grande; /* HD, rede, disco, cartão: só o cartão (dívida) */
    char raiz[128], p[160];
    Raiz(raiz, sizeof raiz);
    if (!raiz[0]) return s_grande;
    static const char *const marcas[] = { "OPL", "APPS", "CFG", "DVD", "CD" };
    int opl = 0;
    for (unsigned i = 0; i < sizeof marcas / sizeof marcas[0] && !opl; i++) {
        int pos = 0;
        bancada_texto_anexar(p, sizeof p, &pos, "%s%s", raiz, marcas[i]);
        opl = PastaExiste(p);
    }
    int pos = 0;
    if (opl) {
        bancada_texto_anexar(s_grande_pai, sizeof s_grande_pai, &pos, "%sOPL", raiz);
        pos = 0;
        bancada_texto_anexar(s_grande, sizeof s_grande, &pos, "%sOPL/BANCADA", raiz);
    } else {
        bancada_texto_anexar(s_grande, sizeof s_grande, &pos, "%sBANCADA", raiz);
    }
    return s_grande;
}

int Bancada_DestinoPadrao(void) { return Bancada_PastaGrande()[0] ? DESTINO_OS_DOIS : DESTINO_CARTAO; }

/* ------------------------------------------------------------------ escrita nos dois aparelhos */

/* um comando do libmc que passou do prazo e ainda corre no IOP (a revisão de 14/11, R10): enquanto ele não termina,
 * nenhum comando novo sai (o novo falharia, ou pegaria o resultado do velho como se fosse o seu) */
static int s_mc_travado;

/* 1 = o cartão pode receber um comando (o velho que passou do prazo, se havia, terminou: consultado sem esperar) */
static int McLivre(void)
{
    if (!s_mc_travado) return 1;
    int cmd = 0, r = 0;
    if (mcSync(1, &cmd, &r) == 0) return 0;
    s_mc_travado = 0;
    Bancada_Log("PS2ENGINE:BANCADA SALVAR o comando do cartao que tinha passado do prazo terminou (resultado %d)", r);
    return 1;
}

/* o resultado do último comando do libmc; mcSync que não devolve 1 é erro (achado B6, 13/11) */
static int McEsperar(void)
{
    /* com prazo de 10 s, como o da sonda do cartão (o baixo 8 da revisão final) */
    int cmd = 0, r = -999, s;
    u32 t0 = Bancada_Ciclos();
    while ((s = mcSync(1, &cmd, &r)) == 0)
        if (Bancada_Ciclos() - t0 > 10000u * BANCADA_CICLOS_POR_MS) {
            s_mc_travado = 1;
            Bancada_Log("PS2ENGINE:BANCADA SALVAR um comando do cartao passou de 10 s: o cartao fica travado ate ele terminar");
            return -998;
        }
    if (s != 1) return -999;
    return r;
}

/* o caminho inteiro de rel (relativo a BANCADA/) no destino; 0 = recusado (vazio, "..", ou não cabe) */
static int Caminho(int d, const char *rel, char *out, int max)
{
    if (strstr(rel, "..") || rel[0] == '/') return 0;
    int pos = 0;
    out[0] = 0;
    if (d == D_CARTAO) return bancada_texto_anexar(out, max, &pos, "/BANCADA%s%s", rel[0] ? "/" : "", rel);
    if (!s_grande[0]) return 0;
    return bancada_texto_anexar(out, max, &pos, "%s%s%s", s_grande, rel[0] ? "/" : "", rel);
}

static int CriarPasta(int d, const char *rel)
{
    char c[200];
    if (!Caminho(d, rel, c, sizeof c)) return 0;
    if (d == D_CARTAO) {
        if (!McLivre()) return 0;
        mcMkDir(0, 0, c);
        int r = McEsperar();
        return r == 0 || r == -4; /* -4 = já existe */
    }
    if (PastaExiste(c)) return 1;
    mkdir(c, 0777);
    return PastaExiste(c);
}

/* BC12: a velocidade do pendrive (como o PS2 RW Speed, do OPL): grava, lê de volta e confere um arquivo de 4 MB em
 * BANCADA/VELOCIDADE.TMP (nada fora da pasta da bancada) e apaga. 1 = medido. Os valores em KB/s; erros = blocos que
 * voltaram diferentes (o pendrive ou a porta USB corrompendo dado). A leitura logo depois da gravação pode vir em parte
 * do cache do IOP: o arquivo de 4 MB é maior que esse cache, para a medida ser do pendrive */
#define VEL_SEMENTE 0x9E3779B9u /* o gerador xorshift dos dados de teste (não é endereço) */
#define VEL_PASSO 0x85EBCA6Bu
int Bancada_VelocidadePendrive(u32 *kbs_grava, u32 *kbs_le, int *blocos_errados)
{
    char c[200];
    *kbs_grava = *kbs_le = 0;
    *blocos_errados = 0;
    if (!Bancada_PastaGrande()[0] || !Caminho(D_GRANDE, "VELOCIDADE.TMP", c, sizeof c)) return 0;
    /* a pasta BANCADA/ (e a OPL/, se for o caso) antes: no 1º uso do pendrive ela ainda não existe (M3) */
    if (s_grande_pai[0] && !PastaExiste(s_grande_pai)) mkdir(s_grande_pai, 0777);
    if (!CriarPasta(D_GRANDE, "")) {
        Bancada_Log("PS2ENGINE:BANCADA VELOCIDADE pendrive FAIL: nao deu para criar a pasta da bancada");
        return -1;
    }
    const u32 bloco = 256u * 1024u, blocos = 16u;
    u32 *buf = (u32 *)memalign(64, bloco), *volta = (u32 *)memalign(64, bloco);
    if (!buf || !volta) {
        free(buf);
        free(volta);
        return 0;
    }
    int ok = 0;
    *blocos_errados = 0;
    int fd = open(c, O_WRONLY | O_CREAT | O_TRUNC, 0666);
    if (fd >= 0) {
        /* os tempos somados em u64, um write/read por vez (cada um bem abaixo dos 14,56 s do Count): o intervalo único
         * dava a volta no pendrive lento e saía uma velocidade alta demais (M2); só o write/read conta, não a geração */
        u32 escritos = 0;
        u64 tg = 0;
        for (u32 b = 0; b < blocos; b++) {
            u32 x = VEL_SEMENTE ^ (b * VEL_PASSO);
            for (u32 i = 0; i < bloco / 4u; i++) {
                x ^= x << 13;
                x ^= x >> 17;
                x ^= x << 5;
                buf[i] = x;
            }
            u32 a = Bancada_Ciclos();
            int w = (int)write(fd, buf, bloco);
            tg += (u32)(Bancada_Ciclos() - a);
            if (w == (int)bloco) escritos++;
        }
        u32 a0 = Bancada_Ciclos();
        close(fd); /* o close descarrega o que ficou no cache: conta na gravação */
        tg += (u32)(Bancada_Ciclos() - a0);
        if (escritos != blocos) Bancada_Log("PS2ENGINE:BANCADA VELOCIDADE gravou %u de %u blocos", (unsigned)escritos, (unsigned)blocos);
        fd = open(c, O_RDONLY);
        if (fd >= 0 && escritos == blocos) {
            u32 lidos = 0;
            u64 tl_total = 0;
            for (u32 b = 0; b < blocos; b++) {
                u32 a = Bancada_Ciclos();
                int r = (int)read(fd, volta, bloco);
                tl_total += (u32)(Bancada_Ciclos() - a);
                if (r != (int)bloco) break;
                lidos++;
                u32 x = VEL_SEMENTE ^ (b * VEL_PASSO);
                for (u32 i = 0; i < bloco / 4u; i++) {
                    x ^= x << 13;
                    x ^= x >> 17;
                    x ^= x << 5;
                    if (volta[i] != x) {
                        (*blocos_errados)++;
                        break;
                    }
                }
            }
            close(fd);
            u32 ms_g = (u32)(tg / BANCADA_CICLOS_POR_MS), ms_l = (u32)(tl_total / BANCADA_CICLOS_POR_MS);
            *kbs_grava = ms_g ? (u32)((u64)blocos * bloco / 1024u * 1000u / ms_g) : 0;
            *kbs_le = ms_l ? (u32)((u64)lidos * bloco / 1024u * 1000u / ms_l) : 0;
            ok = lidos == blocos;
        } else if (fd >= 0) {
            close(fd);
        }
        /* o arquivo de teste sai; no host: do PCSX2 o remove deixa o nome travado e o arquivo não abre mais (a 2ª sessão
         * falhava): lá ele fica, dentro de BANCADA/, e é regravado a cada sessão */
        int no_pc = strncmp(c, "host:", 5) == 0;
        if (!no_pc) remove(c);
    }
    free(buf);
    free(volta);
    Bancada_Log("PS2ENGINE:BANCADA VELOCIDADE pendrive %s: gravar %u KB/s, ler %u KB/s, %d bloco(s) de 256 KB com dado errado", ok ? "medida" : "FAIL",
                (unsigned)*kbs_grava, (unsigned)*kbs_le, *blocos_errados);
    return ok ? 1 : -1; /* -1 = havia pendrive, mas a gravação ou a leitura falhou (não é "sem pendrive") */
}

static int Gravar(int d, const char *rel, const void *dados, int n)
{
    char c[200];
    if (!Caminho(d, rel, c, sizeof c)) return 0;
    if (d == D_CARTAO) {
        if (!McLivre()) return 0;
        mcOpen(0, 0, c, IOP_O_WRONLY | IOP_O_CREAT | IOP_O_TRUNC);
        int fd = McEsperar();
        if (fd < 0) return 0;
        int w = n;
        if (n > 0) {
            mcWrite(fd, dados, n);
            w = McEsperar();
        }
        if (!s_mc_travado) { /* com a gravação ainda correndo, o fechar ficaria na fila dela (R10) */
            mcClose(fd);
            McEsperar();
        }
        return w == n;
    }
    int fd = open(c, O_WRONLY | O_CREAT | O_TRUNC, 0666);
    if (fd < 0) {
        Bancada_Log("PS2ENGINE:BANCADA GRAVAR FAIL %s (abrir: %d)", c, fd);
        return 0;
    }
    int w = n > 0 ? (int)write(fd, dados, (size_t)n) : 0;
    close(fd);
    if (w != n) Bancada_Log("PS2ENGINE:BANCADA GRAVAR FAIL %s (%d de %d bytes)", c, w, n);
    return w == n;
}

/* lê o arquivo; o tamanho lido, -1 = NÃO EXISTE, -2 = existe ou não deu para saber (o erro de abrir que não é "não
 * existe", o cartão ocupado, o prazo do McEsperar, a leitura que falhou). Antes qualquer erro era -1, e o LerIndice
 * tratava um erro passageiro como "1º console" e regravava o índice só com esta sessão (a revisão de 14/11, R9) */
static int Ler(int d, const char *rel, char *dados, int max)
{
    char c[200];
    if (!Caminho(d, rel, c, sizeof c)) return -2;
    int n;
    if (d == D_CARTAO) {
        if (!McLivre()) return -2; /* o cartão travado num comando velho: "não deu para saber" (R10) */
        mcOpen(0, 0, c, IOP_O_RDONLY);
        int fd = McEsperar();
        if (fd == -4) return -1; /* o libmc: -4 = o arquivo não existe */
        if (fd < 0) return -2;
        mcRead(fd, dados, max - 1);
        n = McEsperar();
        if (!s_mc_travado) {
            mcClose(fd);
            McEsperar();
        }
    } else {
        errno = 0;
        int fd = open(c, O_RDONLY);
        if (fd < 0) return errno == ENOENT ? -1 : -2; /* o open do ps2sdk (libcglue) devolve -1 e põe o erro no errno */
        n = (int)read(fd, dados, (size_t)(max - 1));
        close(fd);
    }
    if (n < 0) return -2;
    dados[n] = 0;
    return n;
}

/* grava e confere lendo de volta */
static char s_conf[131072]; /* do tamanho do índice (IND_MAX): com 64 KB a conferência do índice grande sempre falhava (M1) */
static int GravarConferido(int d, const char *rel, const char *texto, int n)
{
    if (!Gravar(d, rel, texto, n)) return 0;
    int lido = Ler(d, rel, s_conf, sizeof s_conf);
    if (lido != n || memcmp(s_conf, texto, (size_t)n) != 0) {
        Bancada_Log("PS2ENGINE:BANCADA GRAVAR FAIL %s conferido: %d bytes lidos de %d", rel, lido, n);
        return 0;
    }
    return 1;
}

/* a regravação segura do índice, sem apagar nem trocar nome (no host: do PCSX2 o rename criou uma pasta e o remove
 * deixou o nome travado): a cópia de segurança INDICE.ANT recebe o índice novo e é conferida; só depois o INDICE.CSV.
 * Um desligamento no meio deixa um dos dois inteiro; a leitura (LerIndice) usa o .ANT quando o .CSV está cortado. */
static int GravarSeguro(int d, const char *rel, const char *texto, int n)
{
    char ant[96];
    int pos = 0;
    bancada_texto_anexar(ant, sizeof ant, &pos, "%.76s.ANT", rel);
    return GravarConferido(d, ant, texto, n) && GravarConferido(d, rel, texto, n);
}

/* o índice: o INDICE.CSV se ele estiver inteiro (o cabeçalho e o fim de linha no fim), senão a cópia INDICE.CSV.ANT.
 * 1 = lido inteiro; 0 = não existe (o 1º console); -1 = existe mas está cortado ou não coube no buffer. Com -1 a bancada
 * NÃO grava (um índice cortado tratado como vazio zerava a numeração e regravava a SESSAO_0001: achado C3, 13/11) */
static int LerIndice(int d, char *buf, int max)
{
    int n = Ler(d, "INDICE.CSV", buf, max);
    int existe = n != -1; /* o -2 (erro que não é "não existe") conta como existir: a bancada NÃO grava (R9) */
    if (n > 0 && n < max - 1 && strncmp(buf, "id;", 3) == 0 && buf[n - 1] == '\n') return 1;
    int m = Ler(d, "INDICE.CSV.ANT", buf, max);
    existe = existe || m != -1;
    if (m > 0 && m < max - 1 && strncmp(buf, "id;", 3) == 0 && buf[m - 1] == '\n') return 1;
    buf[0] = 0;
    return existe ? -1 : 0;
}

/* ------------------------------------------------------------------ referência, durações e apps */

static char s_tab_csv[65536]; /* REFERENCIAS.CSV: ~70 bytes por BIOS + Mechacon, cabem ~900 */

/* o destino de leitura das tabelas da oficina: a pasta grande se houver; senão o cartão */
static int DestinoTabela(void) { return Bancada_PastaGrande()[0] ? D_GRANDE : D_CARTAO; }

/* a chave da referência: a BIOS (ROMVER) e o Mechacon, que fixam a geração do EE/VU */
static void ChaveReferencia(char *out, int max)
{
    int pos = 0;
    out[0] = 0;
    bancada_texto_anexar(out, max, &pos, "%s-M%d.%d", g_Med.romver_ok ? g_Med.romver : "SEMBIOS", g_Med.mecha_major, g_Med.mecha_minor);
}

/* lê um número hexadecimal de 8 dígitos */
static u32 Hex8(const char *s)
{
    u32 v = 0;
    for (int i = 0; i < 8 && s[i]; i++) {
        char c = s[i];
        v = (v << 4) | (u32)(c >= '0' && c <= '9' ? c - '0' : (c >= 'A' && c <= 'F' ? c - 'A' + 10 : (c >= 'a' && c <= 'f' ? c - 'a' + 10 : 0)));
    }
    return v;
}

int Bancada_LerReferencia(u32 *vu0, u32 *fpu)
{
    char chave[48];
    ChaveReferencia(chave, sizeof chave);
    int d = DestinoTabela();
    if (Ler(d, "REFERENCIAS.CSV", s_tab_csv, sizeof s_tab_csv) <= 0) return 0;
    int k = (int)strlen(chave);
    const char *l = s_tab_csv;
    while (l && *l) {
        /* chave;vu0;fpu;console */
        if (strncmp(l, chave, (size_t)k) == 0 && l[k] == ';') {
            *vu0 = Hex8(l + k + 1);
            *fpu = Hex8(l + k + 10);
            return 1;
        }
        l = strchr(l, '\n');
        if (l) l++;
    }
    return 0;
}

/* as durações de um destino (sonda;modo;ms: a média das sessões gravadas, a nova pesa 1/4) */
static void LerDuracoesDe(int d, u32 *rapido, u32 *geral)
{
    if (Ler(d, "DURACOES.CSV", s_tab_csv, sizeof s_tab_csv) <= 0) return;
    const char *l = s_tab_csv;
    int n = 0;
    while (l && *l) {
        int s = -1, m = -1;
        u32 ms = 0;
        const char *c = l;
        if (*c >= '0' && *c <= '9') {
            s = 0;
            while (*c >= '0' && *c <= '9') s = s * 10 + (*c++ - '0');
            if (*c == ';') {
                c++;
                m = *c++ - '0';
                if (*c == ';') {
                    c++;
                    while (*c >= '0' && *c <= '9') ms = ms * 10u + (u32)(*c++ - '0');
                }
            }
        }
        if (s >= 0 && s < SONDAS && ms > 0) {
            if (m == 0) rapido[s] = ms;
            else if (m == 1) geral[s] = ms;
            n++;
        }
        l = strchr(l, '\n');
        if (l) l++;
    }
    Bancada_Log("PS2ENGINE:BANCADA DURACOES %d estimativa(s) recalibrada(s) pelas sessoes gravadas", n);
}

/* as estimativas da fila: as do destino das tabelas (o pendrive, quando há) */
void Bancada_LerDuracoes(u32 *rapido, u32 *geral) { LerDuracoesDe(DestinoTabela(), rapido, geral); }

/* a referência pode ser gravada: o técnico marcou o console como bom e o cálculo foi medido e estável nas duas execuções */
static int ReferenciaGravavel(void)
{
    return g_Geral.gravar_referencia && g_Geral.calc_medido && g_Geral.vu0_crc1 == g_Geral.vu0_crc2 && g_Geral.fpu_crc1 == g_Geral.fpu_crc2;
}

/* grava as durações (a média móvel: 3/4 da antiga + 1/4 da desta sessão), lidas do MESMO destino: antes vinham do pendrive
 * e iam para o cartão, e com "só Cartão" o do pendrive nunca mudava (a revisão de 14/11, R7) */
static void GravarDuracoes(int d)
{
    static u32 r[SONDAS], g[SONDAS];
    memset(r, 0, sizeof r);
    memset(g, 0, sizeof g);
    LerDuracoesDe(d, r, g);
    u32 *alvo = g_Fila.modo == MODO_RAPIDO ? r : g;
    for (int s = 0; s < SONDAS; s++) {
        if (g_Fila.estado[s] != SONDA_FEITA || !g_Fila.ms_medido[s]) continue;
        /* no modo Varredura o Leitor roda como no Rápido: só a varredura entra (na tabela do Geral, a única que ela tem); uma
         * varredura parada no meio não entra (baixaria a estimativa): o baixo 3 da revisão final */
        if (g_Fila.modo == MODO_VARREDURA && s != SONDA_VARREDURA) continue;
        if (s == SONDA_VARREDURA && (g_Med.var_parada || g_Med.var_lidos < g_Med.var_total)) continue;
        alvo[s] = alvo[s] ? (alvo[s] * 3u + g_Fila.ms_medido[s]) / 4u : g_Fila.ms_medido[s];
    }
    int pos = 0;
    s_tab_csv[0] = 0;
    bancada_texto_anexar(s_tab_csv, sizeof s_tab_csv, &pos, "sonda;modo;ms\n");
    for (int s = 0; s < SONDAS; s++) {
        if (r[s]) bancada_texto_anexar(s_tab_csv, sizeof s_tab_csv, &pos, "%d;0;%u\n", s, (unsigned)r[s]);
        if (g[s]) bancada_texto_anexar(s_tab_csv, sizeof s_tab_csv, &pos, "%d;1;%u\n", s, (unsigned)g[s]);
    }
    Gravar(d, "DURACOES.CSV", s_tab_csv, pos);
}

/* o ID do console (sem acento: é nome de pasta) */
static void Bancada_Id(char *out, int max);

/* a referência: acrescentada (ou trocada) a linha desta BIOS + Mechacon. 1 = gravada. Roda também no "salvar de novo"
 * (a linha é trocada pela chave, então regravar não duplica); antes o relatório dizia "virou a referência" sem ela ter
 * sido gravada (a revisão de 14/11, R2) */
static int GravarReferencia(int d)
{
    if (!ReferenciaGravavel()) return 0;
    static char novo[sizeof s_tab_csv];
    char chave[48], id[40];
    ChaveReferencia(chave, sizeof chave);
    Bancada_Id(id, sizeof id);
    int k = (int)strlen(chave), np = 0;
    novo[0] = 0;
    bancada_texto_anexar(novo, sizeof novo, &np, "chave;vu0;fpu;console_de_referencia\n");
    int lidos = Ler(d, "REFERENCIAS.CSV", s_tab_csv, sizeof s_tab_csv);
    /* a tabela que não coube na leitura não é regravada (o que passasse do buffer sumiria: achado B7, 13/11) */
    if (lidos >= (int)sizeof s_tab_csv - 1) {
        Bancada_Log("PS2ENGINE:BANCADA REFERENCIA nao gravada: REFERENCIAS.CSV com mais de %u KB", (unsigned)(sizeof s_tab_csv / 1024u));
        return 0;
    }
    if (lidos > 0) {
        const char *l = s_tab_csv;
        while (l && *l) {
            const char *fim = strchr(l, '\n');
            int len = fim ? (int)(fim - l) : (int)strlen(l);
            if (len > 0 && strncmp(l, "chave;", 6) != 0 && !(strncmp(l, chave, (size_t)k) == 0 && l[k] == ';')) {
                char linha[200];
                int c = len < (int)sizeof linha - 1 ? len : (int)sizeof linha - 1;
                memcpy(linha, l, (size_t)c);
                linha[c] = 0;
                bancada_texto_anexar(novo, sizeof novo, &np, "%s\n", linha);
            }
            l = fim ? fim + 1 : 0;
        }
    }
    bancada_texto_anexar(novo, sizeof novo, &np, "%s;%08X;%08X;%s\n", chave, (unsigned)g_Geral.vu0_crc1, (unsigned)g_Geral.fpu_crc1, id);
    if (!Gravar(d, "REFERENCIAS.CSV", novo, np)) {
        Bancada_Log("PS2ENGINE:BANCADA REFERENCIA FAIL nao deu para gravar o REFERENCIAS.CSV para %s", chave);
        return 0;
    }
    Bancada_Log("PS2ENGINE:BANCADA REFERENCIA gravada para %s (o tecnico marcou este console como bom)", chave);
    return 1;
}

int Bancada_ListarApps(char nome[][48], char caminho[][160], int max)
{
    char raiz[128], pasta[200], cfg[240];
    Raiz(raiz, sizeof raiz);
    if (!raiz[0]) return 0;
    int pos = 0, n = 0;
    bancada_texto_anexar(pasta, sizeof pasta, &pos, "%sAPPS", raiz);
    DIR *d = opendir(pasta);
    if (!d) return 0;
    struct dirent *e;
    while ((e = readdir(d)) != NULL && n < max) {
        if (e->d_name[0] == '.') continue;
        pos = 0;
        bancada_texto_anexar(cfg, sizeof cfg, &pos, "%s/%s/title.cfg", pasta, e->d_name);
        int fd = open(cfg, O_RDONLY);
        if (fd < 0) continue;
        char t[512];
        int k = (int)read(fd, t, sizeof t - 1);
        close(fd);
        if (k <= 0) continue;
        t[k] = 0;
        char titulo[48] = "", boot[64] = "";
        for (char *l = t; l && *l;) {
            char *fim = strpbrk(l, "\r\n");
            if (fim) *fim = 0;
            if (strncmp(l, "title=", 6) == 0) snprintf(titulo, sizeof titulo, "%s", l + 6);
            if (strncmp(l, "boot=", 5) == 0) snprintf(boot, sizeof boot, "%s", l + 5);
            l = fim ? fim + 1 : 0;
            while (l && (*l == '\r' || *l == '\n')) l++;
        }
        if (!boot[0]) continue;
        pos = 0;
        nome[n][0] = 0;
        bancada_texto_anexar(nome[n], 48, &pos, "%s", titulo[0] ? titulo : e->d_name); /* cortado em 47 letras, sem estourar */
        pos = 0;
        caminho[n][0] = 0;
        bancada_texto_anexar(caminho[n], 160, &pos, "%s/%s/%s", pasta, e->d_name, boot);
        n++;
    }
    closedir(d);
    return n;
}

/* ------------------------------------------------------------------ o ícone do cartão */

static mcIcon s_icone __attribute__((aligned(64)));

/* ASCII -> Shift-JIS de largura cheia (JIS X 0208): espaço 0x8140, '-' 0x817C, '0'..'9' 0x824F.., 'A'..'Z' 0x8260.. */
static int Sjis(u8 *out, const char *s)
{
    int n = 0;
    for (; *s; s++) {
        unsigned short c = 0x8140;
        if (*s >= 'A' && *s <= 'Z') c = (unsigned short)(0x8260 + (*s - 'A'));
        else if (*s >= '0' && *s <= '9') c = (unsigned short)(0x824F + (*s - '0'));
        else if (*s == '-') c = 0x817C;
        out[n++] = (u8)(c >> 8);
        out[n++] = (u8)(c & 0xFF);
    }
    return n;
}

static int GravarIcone(void);
/* a pasta /BANCADA do cartão sempre com o ícone, também quando é a sonda do cartão que a cria (o baixo 1 da revisão final:
 * sem o icon.sys o navegador da BIOS mostra a pasta como dado corrompido) */
int Bancada_IconeCartao(void) { return GravarIcone(); }

static int GravarIcone(void)
{
    memset(&s_icone, 0, sizeof s_icone);
    memcpy(s_icone.head, "PS2D", 4);
    s_icone.type = MCICON_TYPE_SAVED_DATA;
    u8 *titulo = (u8 *)s_icone.title; /* 68 bytes em Shift-JIS (o ps2sdk declara como 34 unsigned short) */
    int n1 = Sjis(titulo, "BANCADA");
    Sjis(titulo + n1, "RELATORIO DO CONSOLE");
    s_icone.nlOffset = (unsigned short)n1;
    s_icone.trans = 0x60;
    static const int fundo[4][4] = { { 20, 60, 40, 0 }, { 20, 60, 40, 0 }, { 5, 20, 10, 0 }, { 5, 20, 10, 0 } };
    static const float dir[3][4] = { { 0.5f, 0.5f, 0.5f, 0 }, { 0.0f, 0.4f, -1.0f, 0 }, { -0.5f, -0.5f, 0.5f, 0 } };
    static const float cor[3][4] = { { 0.5f, 0.5f, 0.5f, 0 }, { 0.3f, 0.3f, 0.3f, 0 }, { 0.2f, 0.2f, 0.2f, 0 } };
    memcpy(s_icone.bgCol, fundo, sizeof fundo);
    memcpy(s_icone.lightDir, dir, sizeof dir);
    memcpy(s_icone.lightCol, cor, sizeof cor);
    s_icone.lightAmbient[0] = s_icone.lightAmbient[1] = s_icone.lightAmbient[2] = 0.3f;
    strcpy((char *)s_icone.view, "BANCADA.ICN");
    strcpy((char *)s_icone.copy, "BANCADA.ICN");
    strcpy((char *)s_icone.del, "BANCADA.ICN");
    return Gravar(D_CARTAO, "icon.sys", &s_icone, sizeof s_icone) && Gravar(D_CARTAO, "BANCADA.ICN", g_IconeIcn, g_IconeIcnTam);
}

/* ------------------------------------------------------------------ o ID e as datas */

static void Limpo(char *out, int max, const char *s)
{
    int n = 0;
    for (; *s && n < max - 1; s++) {
        char c = *s;
        if (c >= 'a' && c <= 'z') c = (char)(c - 'a' + 'A');
        if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.') out[n++] = c;
    }
    out[n] = 0;
}

static void Bancada_Id(char *out, int max)
{
    const BancadaMedidas *m = &g_Med;
    const char *fam = "PS2";
    if (m->familia >= 0) fam = strstr(g_BancadaFamilias[m->familia].id, "slim") ? "SLIM" : "FAT";
    char modelo[24], serie[16];
    Limpo(modelo, sizeof modelo, m->modelo_ok ? m->modelo : "SEMMODELO");
    /* sem a série digitada, o ID do i.LINK (único por console, lido pelo sceCdRI) no lugar: dois consoles do mesmo modelo
     * sem série ficavam com o mesmo ID e misturavam as sessões e o relógio (achado K2, 13/11) */
    char il[12];
    if (m->ilink_ok) snprintf(il, sizeof il, "I%02X%02X%02X", m->ilink[5], m->ilink[6], m->ilink[7]);
    Limpo(serie, sizeof serie, m->serie[0] ? m->serie : (m->ilink_ok ? il : "SEMSERIE"));
    char reg = m->romver_ok ? m->romver[4] : 'X';
    int pos = 0;
    out[0] = 0;
    /* no máximo 31 letras (o nome de pasta do cartão) */
    bancada_texto_anexar(out, max < 32 ? max : 32, &pos, "%s-%.10s-M%d.%d-%c-%.8s", fam, modelo, m->mecha_major, m->mecha_minor, reg, serie);
}

static int Bcd(int b) { return (b >> 4) * 10 + (b & 15); }
static int DiasNoMes(int a, int m)
{
    static const int d[12] = { 31, 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31 };
    return m == 2 && (a % 4 == 0 && (a % 100 != 0 || a % 400 == 0)) ? 29 : d[m - 1];
}

/* a data no fuso do console: o relógio do PS2 guarda o horário do Japão (UTC+9; o ps2sdk, osd_config.h: "ps2 clock is in
 * JST time"); o fuso e o horário de verão vêm da configuração da BIOS (configGetTimezone, em minutos do UTC) */
static void Data(char *out, int max)
{
    sceCdCLOCK r;
    int pos = 0;
    out[0] = 0;
    /* o mesmo critério da Identificação (M4): só o erro de comando ou de registrador (4, 128) invalida a hora; os avisos
     * da bateria (1, 2) não */
    if (sceCdReadClock(&r) != 1 || (r.stat & 0x84)) {
        bancada_texto_anexar(out, max, &pos, "sem data (relógio não lido)");
        return;
    }
    int a = 2000 + Bcd(r.year), m = Bcd(r.month & 0x1F), d = Bcd(r.day), h = Bcd(r.hour), mi = Bcd(r.minute);
    if (m < 1 || m > 12 || d < 1 || d > 31) {
        bancada_texto_anexar(out, max, &pos, "sem data (relógio com valor inválido)");
        return;
    }
    int fuso = configGetTimezone() + (configIsDaylightSavingEnabled() ? 60 : 0);
    int minutos = h * 60 + mi - 540 + fuso; /* JST -> UTC -> o fuso do console */
    while (minutos < 0) {
        minutos += 1440;
        if (--d < 1) {
            if (--m < 1) {
                m = 12;
                a--;
            }
            d = DiasNoMes(a, m);
        }
    }
    while (minutos >= 1440) {
        minutos -= 1440;
        if (++d > DiasNoMes(a, m)) {
            d = 1;
            if (++m > 12) {
                m = 1;
                a++;
            }
        }
    }
    bancada_texto_anexar(out, max, &pos, "%04d-%02d-%02d %02d:%02d (fuso configurado na BIOS: UTC%+d:%02d; o relógio guarda %02d:%02d do Japão)", a, m, d,
                         minutos / 60, minutos % 60, fuso / 60, (fuso < 0 ? -fuso : fuso) % 60, h, mi);
}

/* a data curta para o INDICE.CSV ("AAAA-MM-DD HH:MM", sem ';'): os 16 primeiros caracteres da longa, ou "sem data". A
 * longa tem ';' e ~90 letras, criava uma coluna a mais e nunca cabia no campo "primeira" (achado M5, 13/11) */
static void DataCurta(char *out, int max, const char *longa)
{
    int ok = strlen(longa) >= 16 && longa[4] == '-' && longa[7] == '-' && longa[13] == ':';
    int n = ok ? 16 : 0;
    if (n > max - 1) n = max - 1;
    if (ok) memcpy(out, longa, (size_t)n);
    out[n] = 0;
    if (!ok) snprintf(out, (size_t)max, "sem data");
}

/* ------------------------------------------------------------------ os textos */

#define TXT_MAX 65536
/* o índice: 128 KB (~150 bytes por console com a data curta: perto de 870 consoles); o que não couber não é gravado */
#define IND_MAX 131072
static char s_txt[TXT_MAX], s_aux[TXT_MAX], s_ind[IND_MAX];

static const char *SimNao(int v) { return v ? "sim" : "não"; }

static void MsDe(char *out, int max, u32 us) { bancada_fmt_milesimos(out, max, (int)us, 2, "ms"); }

/* o texto de uma zona do leitor */
static void TextoLeitor(char *b, int cap, int *p)
{
    const BancadaMedidas *m = &g_Med;
    char a[24], c[24];
    bancada_texto_anexar(b, cap, p, "\nLEITOR (CD/DVD)\n");
    if (m->cd_medido == -1) {
        bancada_texto_anexar(b, cap, p, "  Desligado: a bancada foi aberta como jogo pelo OPL (%s).\n  Para testar o leitor, abra pela aba Apps do OPL (ou pelo LaunchELF).\n", m->modo_jogo_motivo);
        return;
    }
    if (!m->cd_medido) {
        bancada_texto_anexar(b, cap, p, "  Não medido%s.\n",
                             m->cd_disco_audio ? " (era um CD de música, sem setores de dados: o técnico pulou)"
                                               : (m->cd_disco_recusado ? " (o console recusou o disco, gravado ou de outra região: o técnico pulou)"
                                                                       : (m->cd_sem_disco ? " (sem disco: o técnico pulou)" : "")));
        return;
    }
    bancada_texto_anexar(b, cap, p, "  Tipo do disco: %d (código do libcdvd)\n  Tamanho: %u setores%s\n", m->cd_tipo, (unsigned)m->cd_setores,
                         m->cd_setores ? "" : " (sem PVD ISO9660: só a zona interna)");
    /* BC23: as camadas são lidas pelo módulo do IOP (o detalhe da troca de camada fica mais abaixo) */
    if (m->cd_tipo != SCECdPS2DVD && m->cd_tipo != SCECdDVDV)
        bancada_texto_anexar(b, cap, p, "  Camadas do DVD: não se aplica (o disco não é DVD)\n");
    else if (!m->dvd_camadas_lidas)
        bancada_texto_anexar(b, cap, p, "  Camadas do DVD: não lidas (o módulo do IOP não respondeu ou o comando falhou)\n");
    else
        bancada_texto_anexar(b, cap, p, "  Camadas do DVD: %s\n", m->dvd_dupla ? "2 (a troca de camada logo abaixo)" : "1");
    MsDe(a, sizeof a, m->cd_us_pronto);
    bancada_texto_anexar(b, cap, p, "  Até ficar pronto (girar + foco): %s\n", a);
    MsDe(a, sizeof a, m->cd_us_busca_ida);
    MsDe(c, sizeof c, m->cd_us_busca_volta);
    bancada_texto_anexar(b, cap, p, "  Busca longa: ida %s, volta %s\n", m->cd_us_busca_ida ? a : "falhou", m->cd_us_busca_volta ? c : "falhou");
    for (int z = 0; z < 3; z++) {
        const BancadaZona *zn = &m->zona[z];
        const char *nome = z == 0 ? "interna" : (z == 1 ? "média" : "externa");
        if (!zn->medida) {
            bancada_texto_anexar(b, cap, p, "  Zona %s: não medida\n", nome);
            continue;
        }
        bancada_fmt_milesimos(a, sizeof a, (int)(zn->us_leitura / (u32)zn->setores), 2, "ms/setor");
        bancada_texto_anexar(b, cap, p, "  Zona %s (LBA %u, %d setores): %s; erro %d", nome, (unsigned)zn->lba, zn->setores, a, zn->erro1);
        if (zn->dupla) {
            bancada_fmt_milesimos(c, sizeof c, (int)(zn->us_leitura2 / (u32)zn->setores), 2, "ms/setor");
            bancada_texto_anexar(b, cap, p, "; 2ª leitura %s, CRC %s", c, zn->crc1 == zn->crc2 ? "igual" : "DIFERENTE (leitura instável)");
        }
        if (zn->tripla) {
            bancada_fmt_milesimos(c, sizeof c, (int)(zn->us_leitura3 / (u32)zn->setores), 2, "ms/setor");
            bancada_texto_anexar(b, cap, p, "; 3ª leitura %s, CRC %s", c, zn->crc1 == zn->crc3 ? "igual" : "DIFERENTE (leitura instável)");
            bancada_fmt_milesimos(c, sizeof c, (int)Bancada_ZonaMediana(zn), 2, "ms/setor");
            bancada_texto_anexar(b, cap, p, "; mediana %s", c);
        }
        bancada_texto_anexar(b, cap, p, "\n");
    }
    /* o cuidado com o disco gravado (a revisão de 14/11): o laudo marca "sem foco" quando nenhuma zona saiu com o disco no
     * leitor, e a bancada não sabe se o disco é original. O DVD gravado do usuário (14/11) nem deu boot no SCPH-90006 */
    if (!m->zona[0].medida && !m->cd_sem_disco)
        bancada_texto_anexar(b, cap, p, "  CUIDADO: nenhuma zona foi lida com o disco no leitor. Num disco GRAVADO (CD-R, DVD-R, DVD-RW) isso também acontece "
                                        "com o leitor bom: a mídia gravada reflete menos que a prensada, e o leitor do PS2 lê pior. Repita com um disco "
                                        "ORIGINAL, limpo e sem risco antes de medir ou trocar o laser.\n");
    bancada_texto_anexar(b, cap, p, "  Releituras com CRC: %d bloco(s) relidos, %d divergente(s). Leituras com erro: %d.\n", m->cd_blocos_duplos, m->cd_blocos_divergentes,
                         m->cd_erros_leitura);
    if (m->cd_prazos)
        bancada_texto_anexar(b, cap, p, "  ATENÇÃO: %d comando(s) do leitor passaram de 20 s e foram interrompidos (leitura presa em retentativa ou carrinho travado).\n",
                             m->cd_prazos);
    /* DT-469: com o disco da bancada (BANCADA_PS2.iso) cada setor lido do PADRAO.BIN é conferido (LBA + CRC) */
    if (m->cd_padrao) {
        bancada_texto_anexar(b, cap, p, "  Disco de teste (PADRAO.BIN): %u leituras de setor conferidas nas zonas (cada zona é lida 3 vezes; o índice e o CRC32 "
                                        "de cada setor), %u com dado errado",
                             (unsigned)m->padrao_conferidos, (unsigned)m->padrao_errados);
        if (m->padrao_errados || m->var_padrao_errados)
            bancada_texto_anexar(b, cap, p, "; o primeiro no setor %u", (unsigned)m->padrao_primeiro_errado);
        bancada_texto_anexar(b, cap, p, ".\n");
    } else {
        bancada_texto_anexar(b, cap, p, "  Observação: 'dado errado' só é afirmado com o disco de teste (BANCADA_PS2.iso, com o PADRAO.BIN); com um disco qualquer a bancada só "
                                        "compara as leituras.\n");
    }
    if (m->cd_tentativa_feita)
        bancada_texto_anexar(b, cap, p, "  Com o mínimo de retentativas (trycount 1): %d bloco(s), %d erro(s), %d com assinatura diferente\n", m->cd_tentativa_lidas,
                             m->cd_tentativa_erros, m->cd_tentativa_divergentes);
    if (m->cd_iop_feito && !m->cd_iop_medido)
        bancada_texto_anexar(b, cap, p, "  Medido no IOP: não medido (o módulo leitor_iop.irx não respondeu: id %d, retorno %d); os tempos acima são do EE.\n",
                             m->cd_iop_id, m->cd_iop_ret);
    if (m->cd_iop_medido) {
        /* o tempo no IOP não tem a ida e volta pelo SIF: a diferença para o EE é o custo do caminho, não do leitor */
        bancada_texto_anexar(b, cap, p, "  Medido no IOP (o cdvdman direto, sem o SIF no meio; resolução de %u us):", (unsigned)m->cd_iop_passo_us);
        if (m->cd_iop_busca_ida || m->cd_iop_busca_volta) {
            char x1[24], x2[24];
            MsDe(x1, sizeof x1, m->cd_iop_busca_ida);
            MsDe(x2, sizeof x2, m->cd_iop_busca_volta);
            bancada_texto_anexar(b, cap, p, " busca longa ida %s, volta %s;", m->cd_iop_busca_ida ? x1 : "falhou", m->cd_iop_busca_volta ? x2 : "falhou");
        }
        bancada_texto_anexar(b, cap, p, "\n");
        for (int z = 0; z < 3; z++) {
            const BancadaZona *zn = &m->zona[z];
            if (!zn->medida) continue;
            if (!zn->us_iop)
                bancada_texto_anexar(b, cap, p, "    zona %d: a leitura no IOP falhou (erro %d)\n", z + 1, zn->erro_iop);
            else
                bancada_texto_anexar(b, cap, p, "    zona %d: %u us/setor no IOP (no EE: mediana %u us/setor); assinatura %s\n", z + 1,
                                     (unsigned)(zn->us_iop / (u32)zn->setores), (unsigned)Bancada_ZonaMediana(zn), zn->diverge_iop ? "DIFERENTE" : "igual");
        }
    }
    /* BC24: a bandeja das FAT */
    if (m->ban_resultado == 1)
        bancada_texto_anexar(b, cap, p, "  Bandeja: abriu em %u ms, fechou em %u ms, o disco ficou pronto em %u ms\n", (unsigned)m->ban_abrir_ms,
                             (unsigned)m->ban_fechar_ms, (unsigned)m->ban_pronto_ms);
    else if (m->ban_resultado == 2)
        bancada_texto_anexar(b, cap, p, "  Bandeja: NÃO abriu ou NÃO fechou em 10 s (a correia, o motor da bandeja ou algo preso)\n");
    else if (m->ban_resultado == 3)
        bancada_texto_anexar(b, cap, p, "  Bandeja: pulada pelo técnico\n");
    else if (m->ban_resultado == 4)
        bancada_texto_anexar(b, cap, p, "  Bandeja: não se aplica (o Slim tem a tampa de mola)\n");
    else if (m->ban_resultado == 5)
        bancada_texto_anexar(b, cap, p, "  Bandeja: abriu em %u ms e fechou em %u ms, mas o disco NÃO ficou pronto em 20 s (o leitor não reconheceu o disco "
                                        "depois de fechar)\n",
                             (unsigned)m->ban_abrir_ms, (unsigned)m->ban_fechar_ms);
    /* BC23: as camadas do DVD */
    if (m->dvd_camadas_lidas && m->dvd_dupla && m->dvd_troca_us) {
        char t1[24], t2[24];
        MsDe(t1, sizeof t1, m->dvd_troca_us);
        MsDe(t2, sizeof t2, m->dvd_busca_ref_us);
        bancada_texto_anexar(b, cap, p, "  DVD de 2 camadas: a camada 1 começa no setor %u; a troca de camada levou %s (a mesma distância só na camada 0: %s); "
                                        "a leitura no começo da camada 1 %s\n",
                             (unsigned)m->dvd_l1, t1, t2, m->dvd_l1_erro || !m->dvd_l1_us ? "FALHOU (o laser não acha a camada 1 direito)" : "foi certa");
    } else if (m->dvd_camadas_lidas && !m->dvd_dupla) {
        bancada_texto_anexar(b, cap, p, "  DVD de uma camada: a troca de camada não se aplica (use um DVD de 2 camadas para testá-la)\n");
    }
    for (int z = 0; z < 3; z++) {
        const BancadaZona *zn = &m->zona[z];
        if (!zn->us_quente) continue;
        bancada_texto_anexar(b, cap, p, "  Depois da carga (quente), zona %d: %u us/setor (frio: mediana %u); erro %d; assinatura %s\n", z + 1,
                             (unsigned)(zn->us_quente / (u32)zn->setores), (unsigned)Bancada_ZonaMediana(zn), zn->erro_quente, zn->diverge_quente ? "DIFERENTE" : "igual");
    }
    if (m->mapa_n > 0) {
        /* o resumo do mapa: as velocidades por setor e os 3 pontos mais lentos (a curva inteira e a análise de
         * periodicidade e degraus ficam no MAPA_SUPERFICIE.CSV e no tools/bancada/analisar.py do PC) */
        u32 v[MAPA_PONTOS];
        int n = 0, ruins = 0, pior[3] = { -1, -1, -1 };
        for (int i = 0; i < m->mapa_n; i++) {
            if (m->mapa_erro[i]) {
                ruins++;
                continue;
            }
            v[n++] = m->mapa_us_seq[i];
            for (int k = 0; k < 3; k++)
                if (pior[k] < 0 || m->mapa_us_seq[i] > m->mapa_us_seq[pior[k]]) {
                    for (int j = 2; j > k; j--) pior[j] = pior[j - 1];
                    pior[k] = i;
                    break;
                }
        }
        for (int i = 1; i < n; i++) {
            u32 x = v[i];
            int j = i - 1;
            while (j >= 0 && v[j] > x) {
                v[j + 1] = v[j];
                j--;
            }
            v[j + 1] = x;
        }
        bancada_texto_anexar(b, cap, p, "  Mapa da superfície: %d pontos do centro à borda; %d com erro de leitura\n", m->mapa_n, ruins);
        if (n > 0) {
            char x1[24], x2[24], x3[24], x4[24];
            bancada_fmt_milesimos(x1, sizeof x1, (int)(v[0] / MAPA_SETORES), 2, "ms");
            bancada_fmt_milesimos(x2, sizeof x2, (int)(v[n / 2] / MAPA_SETORES), 2, "ms");
            /* DT-469: o p95 do leitor sai dos pontos do mapa (as 3 passadas por zona não dão amostra); o posto mais perto */
            bancada_fmt_milesimos(x4, sizeof x4, (int)(v[(n * 95 + 99) / 100 - 1] / MAPA_SETORES), 2, "ms");
            bancada_fmt_milesimos(x3, sizeof x3, (int)(v[n - 1] / MAPA_SETORES), 2, "ms");
            bancada_texto_anexar(b, cap, p, "    leitura sequencial por setor: mínima %s, mediana %s, p95 %s, máxima %s\n", x1, x2, x4, x3);
            for (int k = 0; k < 3; k++)
                if (pior[k] >= 0) {
                    bancada_fmt_milesimos(x1, sizeof x1, (int)(m->mapa_us_seq[pior[k]] / MAPA_SETORES), 2, "ms");
                    bancada_texto_anexar(b, cap, p, "    lento %d: LBA %u (%u%% do disco), %s por setor\n", k + 1, (unsigned)m->mapa_lba[pior[k]],
                                         (unsigned)((u64)m->mapa_lba[pior[k]] * 100u / (m->cd_setores ? m->cd_setores : 1)), x1);
                }
        }
        bancada_texto_anexar(b, cap, p, "    (a curva inteira em MAPA_SUPERFICIE.CSV; a análise de periodicidade e degraus: tools/bancada/analisar.py no PC)\n");
    }
    /* BC10: a varredura completa do disco */
    if (m->var_medida) {
        bancada_texto_anexar(b, cap, p, "\nVARREDURA COMPLETA DO DISCO (todos os setores, só leitura)\n");
        u32 kbs = m->var_ms ? (u32)((u64)m->var_lidos * 2048u * 1000u / m->var_ms / 1024u) : 0;
        bancada_texto_anexar(b, cap, p, "  Lidos: %u de %u setores (%u MB) em %u min %02u s; velocidade média %u KB/s%s\n", (unsigned)m->var_lidos,
                             (unsigned)m->var_total, (unsigned)(m->var_lidos / 512u), (unsigned)(m->var_ms / 60000u), (unsigned)((m->var_ms / 1000u) % 60u),
                             (unsigned)kbs,
                             m->var_parada ? "" : (m->var_lidos < m->var_total ? " (CANCELADA antes do fim: o resto do disco não foi lido)" : ""));
        if (m->var_parada) bancada_texto_anexar(b, cap, p, "  PARADA: %s\n", m->var_motivo);
        bancada_texto_anexar(b, cap, p, "  Setores ilegíveis (não leram nem sozinhos, com as retentativas do leitor): %u\n", (unsigned)m->var_ruins);
        if (m->cd_padrao)
            bancada_texto_anexar(b, cap, p, "  Disco de teste: %u setores do PADRAO.BIN conferidos (índice e CRC32), %u com dado errado (lidos sem erro, mas diferentes do gravado)\n",
                                 (unsigned)m->var_padrao_conferidos, (unsigned)m->var_padrao_errados);
        for (int i = 0; i < m->var_nfaixas; i++)
            bancada_texto_anexar(b, cap, p, "    LBA %u a %u (%u setor(es), %u%% do disco)\n", (unsigned)m->var_faixa_ini[i], (unsigned)m->var_faixa_fim[i],
                                 (unsigned)(m->var_faixa_fim[i] - m->var_faixa_ini[i] + 1u), (unsigned)((u64)m->var_faixa_ini[i] * 100u / (m->var_total ? m->var_total : 1)));
        if (m->var_faixas_cheias) bancada_texto_anexar(b, cap, p, "    (mais faixas além das %d listadas: veja VARREDURA.CSV)\n", VAR_FAIXAS);
        bancada_texto_anexar(b, cap, p, "  Blocos lentos (mais de 4 vezes a mediana dos 31 anteriores: o leitor insistiu ali): %u de %u; mediana %u us por bloco de 32 setores\n",
                             (unsigned)m->var_lentos, (unsigned)m->var_blocos, (unsigned)m->var_us_mediana);
        bancada_texto_anexar(b, cap, p, "  Como ler: setores ilegíveis ou lentos num disco ORIGINAL e limpo apontam o leitor; num disco riscado ou gravado, "
                                        "apontam o disco. Para separar: o mesmo disco em outro console, ou outro disco neste. A varredura não mede os "
                                        "erros internos do leitor (C1/C2, PI/PO): o Mechacon não os entrega. O mapa do disco em 256 faixas fica em VARREDURA.CSV.\n");
    } else if (m->var_motivo[0]) {
        bancada_texto_anexar(b, cap, p, "\nVARREDURA COMPLETA DO DISCO: não medida (%s)\n", m->var_motivo);
    }
}

/* a expansão, o SIF e o vídeo (o Checkup geral) */
static void TextoGeral(char *b, int cap, int *p)
{
    const BancadaGeral *g = &g_Geral;
    const BancadaMedidas *m = &g_Med;
    bancada_texto_anexar(b, cap, p, "\nEXPANSÃO\n");
    if (!g->dev9_medido) {
        bancada_texto_anexar(b, cap, p, "  %s\n", g->dev9_alheio ? "DEV9 não medido: um módulo dev9 já estava no IOP antes da bancada (deixado pelo carregador)"
                                                                 : "Não medida");
    } else {
        static const char *const resp[] = { "", " (o técnico disse que há adaptador instalado)", " (o técnico disse que não há adaptador: normal)",
                                            " (no Slim o DEV9 é interno)" };
        bancada_texto_anexar(b, cap, p, "  DEV9 (o ps2dev9.irx do ps2sdk): %s (módulo %d, retorno %d)%s\n",
                             g->dev9_ok ? "respondeu" : "NÃO respondeu", g->dev9_id, g->dev9_ret, resp[g->dev9_resposta & 3]);
    }
    if (g->usb_medido) {
        static const char *const usb[] = { "a pilha USB não subiu", "a pilha USB subiu", "a pilha USB é a do carregador (OPL)", "lido: a bancada abriu do pendrive" };
        bancada_texto_anexar(b, cap, p, "  USB: %s\n  HD (ATA/SMART): não medido nesta versão\n", usb[g->usb_estado & 3]);
        /* BC12: como o PS2 RW Speed */
        if (g->usb_vel_medida == 1)
            bancada_texto_anexar(b, cap, p, "  Pendrive (4 MB em BANCADA/VELOCIDADE.TMP, como o PS2 RW Speed): gravar %u KB/s, ler %u KB/s; %s\n", (unsigned)g->usb_kbs_grava,
                                 (unsigned)g->usb_kbs_le,
                                 g->usb_vel_errados ? "ATENÇÃO: blocos voltaram DIFERENTES (o pendrive ou a porta USB corrompe dado)" : "o dado voltou igual");
    }
    if (g->usb_medido && g->usb_vel_medida != 1) {
        bancada_texto_anexar(b, cap, p, "  Pendrive: velocidade não medida (%s)\n",
                             g->usb_vel_medida < 0 ? "a gravação ou a leitura do arquivo de teste FALHOU: o pendrive cheio, protegido ou com defeito"
                                                   : "a bancada não abriu de um pendrive gravável");
    }
    bancada_texto_anexar(b, cap, p, "\nSIF (os pedidos do EE ao IOP)\n");
    if (g->sif_medido) {
        char a[24], c[24], d[24], e[24];
        bancada_fmt_milesimos(a, sizeof a, (int)g->sif_min, 3, "ms");
        bancada_fmt_milesimos(c, sizeof c, (int)g->sif_mediana, 3, "ms");
        bancada_fmt_milesimos(d, sizeof d, (int)g->sif_p95, 3, "ms");
        bancada_fmt_milesimos(e, sizeof e, (int)g->sif_max, 3, "ms");
        bancada_texto_anexar(b, cap, p, "  300 pedidos (o estado do leitor): mínimo %s, mediana %s, p95 %s, máximo %s; %d acima de 0,5 ms\n", a, c, d, e, g->sif_acima_05ms);
    } else {
        bancada_texto_anexar(b, cap, p, "  Não medido\n");
    }
    bancada_texto_anexar(b, cap, p, "\nRELÓGIOS\n");
    if (g->vsync_quadros) {
        char a[24], c[24], d[24];
        bancada_fmt_milesimos(a, sizeof a, (int)g->vsync_us_media, 3, "ms");
        bancada_fmt_milesimos(c, sizeof c, (int)g->vsync_us_min, 3, "ms");
        bancada_fmt_milesimos(d, sizeof d, (int)g->vsync_us_max, 3, "ms");
        bancada_texto_anexar(b, cap, p, "  VSync medido pelo EE: %s em média (de %s a %s), desvio padrão %u ns em %d quadros\n", a, c, d, (unsigned)g->vsync_ns_desvio,
                             g->vsync_quadros);
    } else {
        bancada_texto_anexar(b, cap, p, "  VSync: não medido\n");
    }
    if (g->relogio_medido)
        bancada_texto_anexar(b, cap, p, "  Cristal do EE contra o relógio do Mechacon (cristais independentes) em %d s: %+d ppm (incerteza ~10 ppm)\n"
                                        "    (a faixa normal sai da comparação entre consoles: tools/bancada/analisar.py)\n",
                             g->relogio_segundos, g->relogio_ppm);
    else
        bancada_texto_anexar(b, cap, p, "  Cristal do EE contra o relógio do Mechacon: não medido\n");
    bancada_texto_anexar(b, cap, p, "\nVÍDEO (respostas do técnico)\n");
    /* BC16: o ajuste "Saída de vídeo componente" da configuração do console (só lido) e o modo em que a bancada estava */
    bancada_texto_anexar(b, cap, p, "  Saída de vídeo do console (configuração): %s; a bancada estava em %s\n",
                         Bancada_VideoSaidaRgb() ? "RGB (pelo conversor HDMI de cabo componente a imagem sai verde ou preta: mude para Y Cb/Pb Cr/Pr)"
                                                 : "componente (Y Cb/Pb Cr/Pr)",
                         Bancada_VideoProgressivo() ? "480p" : "entrelaçado (480i/576i)");
    /* as respostas já dadas valem mesmo se a sessão foi cancelada no meio do vídeo (o baixo 13); 0 = não respondida */
    if (g->vid_medido || g->vid_barras || g->vid_grade)
        bancada_texto_anexar(b, cap, p, "  Barras de cor: %s; grade: %s; cabo: %s%s\n",
                             g->vid_barras == 1 ? "certas" : (g->vid_barras == 2 ? "ERRADAS" : "não respondido"),
                             g->vid_grade == 1 ? "certa" : (g->vid_grade == 2 ? "ERRADA" : "não respondido"), Bancada_NomeCabo(g->vid_cabo),
                             g->vid_medido ? "" : " (parcial: a sessão parou no meio do vídeo)");
    else
        bancada_texto_anexar(b, cap, p, "  Não feito\n");
    bancada_texto_anexar(b, cap, p, "\nREFERÊNCIA DO CÁLCULO\n");
    if (!g->calc_medido) bancada_texto_anexar(b, cap, p, "  Não medida\n");
    else if (g->ref_tem)
        bancada_texto_anexar(b, cap, p, "  Contra o console bom de referência com a mesma BIOS e o mesmo Mechacon: VU0 %s, FPU %s\n",
                             g->ref_vu0_igual ? "igual" : "DIFERENTE", g->ref_fpu_igual ? "igual" : "DIFERENTE");
    else bancada_texto_anexar(b, cap, p, "  Ainda não há referência para esta BIOS e este Mechacon (marque um console bom com TRIÂNGULO na tela de salvar)\n");
    /* o texto sai antes da gravação: diz o que vai ser tentado; o que aconteceu de fato sai na tela de salvar (R2) */
    if (ReferenciaGravavel())
        bancada_texto_anexar(b, cap, p, "  Este console foi marcado como BOM: a referência desta BIOS e deste Mechacon é gravada com esta sessão "
                                        "(REFERENCIAS.CSV; o resultado sai na tela de salvar)\n");
    else if (g->gravar_referencia)
        bancada_texto_anexar(b, cap, p, "  Este console foi marcado como BOM, mas NÃO vira a referência: o cálculo da VU0 e da FPU %s\n",
                             !g->calc_medido ? "não foi medido" : "deu diferente nas duas execuções (instável)");
    bancada_texto_anexar(b, cap, p, "\nESTABILIDADE SOB CARGA (Geral + deriva)\n");
    if (g->carga_medida) {
        bancada_texto_anexar(b, cap, p, "  %d s de VU0, FPU e RDRAM sem parar (%d voltas); erros: %d\n  O núcleo da VU0 por décimo do tempo (us):", g->carga_segundos,
                             g->carga_voltas, g->carga_erros_total);
        for (int i = 0; i < CARGA_INTERVALOS; i++) bancada_texto_anexar(b, cap, p, " %u%s", (unsigned)g->carga_us_vu0[i], g->carga_erros[i] ? "(erro)" : "");
        bancada_texto_anexar(b, cap, p, "\n  (o tempo tem de ficar igual: o PS2 não reduz a velocidade; um erro que só aparece no fim aponta defeito que esquenta)\n");
    } else {
        bancada_texto_anexar(b, cap, p, "  Não feita (só no modo Geral + deriva)\n");
    }
    bancada_texto_anexar(b, cap, p, "\nNVM DO MECHACON (backup só leitura)\n");
    if (g_Med.nvm_lidas)
        bancada_texto_anexar(b, cap, p, "  %d de 512 palavras lidas, CRC32 %08X; o backup ficou em NVM_BACKUP.BIN na pasta do console\n", g_Med.nvm_lidas,
                             (unsigned)Bancada_Crc32(0, g_Med.nvm, (u32)g_Med.nvm_lidas * 2u));
    else
        bancada_texto_anexar(b, cap, p, "  Não lida (o Mechacon respondeu com erro na 1ª palavra)\n");
    /* BC11: o sensor do Mechacon, pela consulta do PS2Temps (0x03/0xEF) */
    bancada_texto_anexar(b, cap, p, "\nTEMPERATURA (o sensor do Mechacon; a consulta do PS2Temps, comando 0x03/0xEF, só leitura)\n");
    if (m->temp_ok)
        bancada_texto_anexar(b, cap, p, "  No começo da sessão: %d,%03d °C\n", m->temp_mc / 1000, m->temp_mc % 1000);
    else
        bancada_texto_anexar(b, cap, p, "  Não medida: o Mechacon deste console não respondeu à consulta (os modelos sem o sensor, ou o emulador)\n");
    if (g->carga_temp_ok) {
        int d = g->carga_temp_depois_mc - g->carga_temp_antes_mc;
        bancada_texto_anexar(b, cap, p, "  Na carga de %d s: %d,%03d °C antes e %d,%03d °C depois (%s%d,%03d °C)\n", g->carga_segundos, g->carga_temp_antes_mc / 1000,
                             g->carga_temp_antes_mc % 1000, g->carga_temp_depois_mc / 1000, g->carga_temp_depois_mc % 1000, d < 0 ? "-" : "+", (d < 0 ? -d : d) / 1000,
                             (d < 0 ? -d : d) % 1000);
        bancada_texto_anexar(b, cap, p, "  (a faixa normal de cada modelo sai da comparação entre consoles no analisador do PC: nada é afirmado sem ela)\n");
    }
}

static void TextoMemorias(char *b, int cap, int *p)
{
    const BancadaMedidas *m = &g_Med;
    bancada_texto_anexar(b, cap, p, "\nMEMÓRIAS\n");
    if (m->ram_medida)
        bancada_texto_anexar(b, cap, p, "  RDRAM (32 MB): %u KB testados de %u KB livres (March C-, sem cache), %d erro(s)%s\n", (unsigned)m->ram_kb_testados,
                             (unsigned)m->ram_kb_livres, m->ram_erros, m->ram_erros ? "" : "");
    else
        bancada_texto_anexar(b, cap, p, m->ram_kb_testados ? "  RDRAM: PARCIAL (sessão cancelada): %u KB testados de %u KB livres, %d erro(s)\n"
                                                           : "  RDRAM: não medida\n",
                             (unsigned)m->ram_kb_testados, (unsigned)m->ram_kb_livres, m->ram_erros);
    if (m->ram_erros) bancada_texto_anexar(b, cap, p, "    primeiro endereço com erro: 0x%08X\n", (unsigned)m->ram_primeiro_erro);
    /* BC11: o padrão do TESTMODE, por canal e faixa (qual chip) */
    if (m->ram_tm_feito) {
        bancada_texto_anexar(b, cap, p, "  RDRAM, o padrão do rom0:TESTMODE (como o PS2 RDRAM Test): %u palavras conferidas\n", (unsigned)m->ram_tm_palavras);
        bancada_texto_anexar(b, cap, p, "    Faixa (4 MB)     Canal A   Canal B\n");
        for (int f = 0; f < 8; f++)
            bancada_texto_anexar(b, cap, p, "    %2d a %2d MB       %-7s   %-7s\n", f * 4, f * 4 + 4, m->ram_tm_erros[0][f] ? "NG" : "OK", m->ram_tm_erros[1][f] ? "NG" : "OK");
        int a = 0, bb = 0;
        for (int f = 0; f < 8; f++) {
            a += m->ram_tm_erros[0][f];
            bb += m->ram_tm_erros[1][f];
        }
        bancada_texto_anexar(b, cap, p, "    Canal A: %s (%d erro(s))   Canal B: %s (%d erro(s)). Os dois canais são os dois chips de RDRAM, intercalados de 16 em 16 "
                                        "bytes (a faixa sem a área do programa só cobre o que o malloc deu à bancada).\n",
                             a ? "NG" : "OK", a, bb ? "NG" : "OK", bb);
    }
    if (m->spr_medida)
        bancada_texto_anexar(b, cap, p, "  Scratchpad (16 KB): %d erro(s)\n", m->spr_erros);
    else
        bancada_texto_anexar(b, cap, p, "  Scratchpad: não medida\n");
    /* BC19: o cartão inteiro só lido */
    if (m->mct_medido) {
        bancada_texto_anexar(b, cap, p, "  Cartão inteiro (slot 1, só leitura): %u pasta(s), %u arquivo(s), %u KB lidos em %u ms; %u com erro de leitura%s\n",
                             (unsigned)m->mct_pastas, (unsigned)m->mct_arquivos, (unsigned)(m->mct_bytes / 1024u), (unsigned)m->mct_ms, (unsigned)m->mct_erros,
                             m->mct_cheio ? " (alguma pasta tinha mais de 64 itens: o resto não foi lido)" : "");
        for (u32 i = 0; i < m->mct_erros && i < MCT_RUINS; i++) bancada_texto_anexar(b, cap, p, "    com erro: %s\n", m->mct_ruins[i]);
    } else if (m->mct_feito) {
        bancada_texto_anexar(b, cap, p, "  Cartão inteiro: não medido (sem cartão de PS2 formatado no slot 1, ou a lista falhou)\n");
    }
    /* BC18: a RAM livre do IOP, testada pelo módulo da bancada no próprio IOP */
    if (m->iop_ram_medida) {
        bancada_texto_anexar(b, cap, p, "  RAM do IOP: %u KB testados (o bloco livre a partir de 0x%X; %u KB estavam livres), %u palavra(s) errada(s)",
                             (unsigned)m->iop_ram_kb, (unsigned)m->iop_ram_base, (unsigned)m->iop_ram_livre_kb, (unsigned)m->iop_ram_erros);
        if (m->iop_ram_erros) bancada_texto_anexar(b, cap, p, "; a primeira no endereço 0x%X", (unsigned)(m->iop_ram_base + m->iop_ram_primeiro));
        bancada_texto_anexar(b, cap, p, ". A parte ocupada pelos módulos do IOP não é testada.\n");
    } else if (m->iop_ram_feita) {
        bancada_texto_anexar(b, cap, p, "  RAM do IOP: não medida (o módulo do IOP não respondeu ou havia pouca memória livre)\n");
    }
    if (m->gs_medido)
        bancada_texto_anexar(b, cap, p, "  GS (4 MB): %d páginas de 8 KB testadas de %d livres, %d com erro%s\n", m->gs_paginas_testadas, m->gs_paginas_livres, m->gs_erros,
                             m->gs_erros ? " (ver a primeira)" : "");
    else
        bancada_texto_anexar(b, cap, p, "  GS: não medido\n");
    if (m->gs_erros) bancada_texto_anexar(b, cap, p, "    primeira página com erro: %d\n", m->gs_primeira_pagina_erro);
    const BancadaGeral *g = &g_Geral;
    if (g->vu_mem_medida)
        bancada_texto_anexar(b, cap, p, "  Memórias das VUs (pelo EE, 64 bits): VU0 microprograma %d, VU0 dados %d, VU1 microprograma %d, VU1 dados %d erro(s)\n",
                             g->vu_area_erros[0], g->vu_area_erros[1], g->vu_area_erros[2], g->vu_area_erros[3]);
    else
        bancada_texto_anexar(b, cap, p, "  Memórias das VUs: não medidas\n");
    if (g->calc_medido)
        bancada_texto_anexar(b, cap, p, "  Cálculo (duas execuções iguais = estável): VU0 em modo macro %08X %s; FPU %08X %s\n"
                                        "    (a comparação com um console bom do mesmo modelo ainda não existe: só a estabilidade)\n",
                             (unsigned)g->vu0_crc1, g->vu0_crc1 == g->vu0_crc2 ? "estável" : "INSTÁVEL", (unsigned)g->fpu_crc1,
                             g->fpu_crc1 == g->fpu_crc2 ? "estável" : "INSTÁVEL");
    else
        bancada_texto_anexar(b, cap, p, "  Cálculo da VU0/FPU: não medido\n");
    bancada_texto_anexar(b, cap, p, "\nCARTÕES\n");
    for (int s = 0; s < 2; s++) {
        if (!m->mc_medido[s]) {
            bancada_texto_anexar(b, cap, p, "  Slot %d: não medido\n", s + 1);
            continue;
        }
        bancada_texto_anexar(b, cap, p, "  Slot %d: tipo %d (%s), formatado: %s, livre: %d KB\n", s + 1, m->mc_tipo[s],
                             m->mc_tipo[s] == 2 ? "PS2" : (m->mc_tipo[s] == 1 ? "PS1" : "nenhum/desconhecido"), SimNao(m->mc_formatado[s]), m->mc_livre_kb[s]);
    }
    if (m->mc_teste_ok >= 0) {
        char a[24], c[24];
        MsDe(a, sizeof a, m->mc_us_gravar);
        MsDe(c, sizeof c, m->mc_us_ler);
        bancada_texto_anexar(b, cap, p, "  Teste no slot 1 (16 KB em BANCADA/TESTE.TMP): %s; gravar %s, ler %s\n", m->mc_teste_ok ? "certo" : "FALHOU", a, c);
    } else {
        bancada_texto_anexar(b, cap, p, "  Teste de gravação: não feito (%s)\n",
                             m->mc_sem_espaco ? "o slot 1 tem menos de 32 KB livres: cartão cheio não é defeito" : "sem cartão de PS2 formatado no slot 1");
    }
}

static void TextoControle(char *b, int cap, int *p)
{
    const BancadaMedidas *m = &g_Med;
    bancada_texto_anexar(b, cap, p, "\nCONTROLE (porta 1)\n");
    if (!m->ctrl_medido) {
        bancada_texto_anexar(b, cap, p, "  Não medido\n");
        return;
    }
    if (!m->ctrl_presente) {
        bancada_texto_anexar(b, cap, p, "  Nenhum controle respondeu em 5 s\n");
        return;
    }
    bancada_texto_anexar(b, cap, p, "  Modo: %s; pressão nos botões: %s; motores aceitos: %s\n", m->ctrl_modo ? "DualShock (analógico)" : "digital", SimNao(m->ctrl_pressao),
                         SimNao(m->ctrl_motores));
    if (m->ctrl_centro_medido) {
        char a[4][16];
        bancada_fmt_milesimos(a[0], 16, m->ctrl_lx, 3, "");
        bancada_fmt_milesimos(a[1], 16, m->ctrl_ly, 3, "");
        bancada_fmt_milesimos(a[2], 16, m->ctrl_rx, 3, "");
        bancada_fmt_milesimos(a[3], 16, m->ctrl_ry, 3, "");
        bancada_texto_anexar(b, cap, p, "  Centro em repouso (de -1 a 1): esquerdo %s, %s; direito %s, %s; maior variação parado: %d milésimos\n", a[0], a[1], a[2], a[3],
                             m->ctrl_ruido);
    }
    static const char *const vib[] = { "não feita (só no Checkup geral)", "vibrou (resposta do técnico)",
                                       "o 1º controle não vibrou e um 2º controle bom vibrou: o defeito é do 1º controle",
                                       "nem o 1º nem um 2º controle bom vibraram: a alimentação dos motores do console",
                                       "não vibrou e não havia um 2º controle para separar controle de console" };
    bancada_texto_anexar(b, cap, p, "  Vibração (guiada): %s\n", vib[g_Geral.vib_medida ? g_Geral.vib_resultado : 0]);
    /* BC20: a porta de rede */
    if (g_Geral.rede_resultado || g_Geral.rede_motivo[0]) {
        const BancadaGeral *gr = &g_Geral;
        static const char *const modo_rede[] = { "automático", "10 Mbit meio-duplex", "10 Mbit duplex", "100 Mbit meio-duplex", "100 Mbit duplex" };
        if (!gr->rede_resultado) {
            bancada_texto_anexar(b, cap, p, "  Rede: não medida (%s)\n", gr->rede_motivo);
        } else {
            bancada_texto_anexar(b, cap, p, "  Rede: o chip %s", gr->rede_mac_ok ? "respondeu" : "NÃO deu o MAC");
            if (gr->rede_mac_ok)
                bancada_texto_anexar(b, cap, p, " (MAC %02X:%02X:%02X:%02X:%02X:%02X)", gr->rede_mac[0], gr->rede_mac[1], gr->rede_mac[2], gr->rede_mac[3],
                                     gr->rede_mac[4], gr->rede_mac[5]);
            if (gr->rede_resultado == 1)
                bancada_texto_anexar(b, cap, p, "; link no ar em %u ms, %s\n", (unsigned)gr->rede_ms,
                                     gr->rede_modo >= 0 && gr->rede_modo <= 4 ? modo_rede[gr->rede_modo] : "velocidade não informada");
            else if (gr->rede_resultado == 2)
                bancada_texto_anexar(b, cap, p, "; SEM LINK em %u ms com o cabo ligado (confira o cabo e a outra ponta; com os dois bons, a porta "
                                                "ou o chip de rede)\n",
                                     (unsigned)gr->rede_ms);
            else
                bancada_texto_anexar(b, cap, p, "; o link não foi testado (sem cabo)\n");
        }
    }
    /* BC21: o receptor infravermelho embutido */
    if (g_Geral.ir_resultado || g_Geral.ir_motivo[0]) {
        const BancadaGeral *gi = &g_Geral;
        if (gi->ir_resultado == 1)
            bancada_texto_anexar(b, cap, p, "  Infravermelho (receptor embutido): recebeu a tecla 0x%08X do controle remoto\n", (unsigned)gi->ir_tecla);
        else if (gi->ir_resultado == 2)
            bancada_texto_anexar(b, cap, p, "  Infravermelho: NADA em 20 s com o controle remoto apontado (confira as pilhas do controle; com elas boas, o "
                                            "receptor ou a plaquinha dele)\n");
        else if (gi->ir_resultado == 3)
            bancada_texto_anexar(b, cap, p, "  Infravermelho: pulado (sem controle remoto)\n");
        else if (gi->ir_resultado == 4)
            bancada_texto_anexar(b, cap, p, "  Infravermelho: não se aplica (este modelo não tem o receptor embutido)\n");
        else
            bancada_texto_anexar(b, cap, p, "  Infravermelho: não medido (%s)\n", gi->ir_motivo);
    }
    /* BC22: as duas portas USB */
    if (g_Geral.usbp_a || g_Geral.usbp_b || g_Geral.usbp_motivo[0]) {
        static const char *const porta[] = { "não medida", "funcionou (o pendrive apareceu)", "NÃO achou o pendrive", "pulada" };
        if (g_Geral.usbp_motivo[0] && !g_Geral.usbp_a)
            bancada_texto_anexar(b, cap, p, "  Portas USB: não medidas (%s)\n", g_Geral.usbp_motivo);
        else
            bancada_texto_anexar(b, cap, p, "  Portas USB (uma de cada vez): a primeira %s; a segunda %s\n", porta[g_Geral.usbp_a & 3], porta[g_Geral.usbp_b & 3]);
    }
    /* BC17: o som */
    const BancadaGeral *gs = &g_Geral;
    if (gs->som_ram_resultado == 1) {
        bancada_texto_anexar(b, cap, p, "  Memória de som (SPU2): %u KB testados (0x%X a 0x%X, a faixa dos sons), %u palavra(s) errada(s)", (unsigned)gs->som_ram_kb,
                             SOM_IOP_INI, SOM_IOP_FIM, (unsigned)gs->som_ram_erros);
        if (gs->som_ram_erros) bancada_texto_anexar(b, cap, p, "; a primeira em 0x%X", (unsigned)gs->som_ram_primeiro);
        bancada_texto_anexar(b, cap, p, "\n");
    } else if (gs->som_motivo[0] || gs->som_esq || gs->som_dir) {
        bancada_texto_anexar(b, cap, p, "  Memória de som (SPU2): não medida (%s)\n", gs->som_motivo[0] ? gs->som_motivo : "?");
    }
    if (gs->som_esq || gs->som_dir) {
        static const char *const lado[] = { "não tocado", "ouviu só deste lado", "NÃO ouviu (ou ouviu dos dois lados)", "pulado pelo técnico" };
        bancada_texto_anexar(b, cap, p, "  Som (guiado): esquerda %s; direita %s\n", lado[gs->som_esq & 3], lado[gs->som_dir & 3]);
        if (gs->som_tocou_esq || gs->som_tocou_dir)
            bancada_texto_anexar(b, cap, p, "    No SPU2, a voz do tom tocou: esquerda %s, direita %s%s\n", gs->som_tocou_esq == 1 ? "sim" : "NÃO",
                                 gs->som_tocou_dir == 1 ? "sim" : "NÃO",
                                 gs->som_tocou_esq == 2 || gs->som_tocou_dir == 2 ? " (a voz não tocou: o chip de som ou o audsrv, não o cabo)" : "");
        if (gs->som_esq == 2 || gs->som_dir == 2)
            bancada_texto_anexar(b, cap, p, "    Um lado mudo com a memória de som certa aponta para a saída de áudio, o cabo ou a TV: troque o cabo e teste "
                                            "com outro aparelho antes de abrir o console.\n");
    }
}

static void TextoIdent(char *b, int cap, int *p, const char *id, int sessao, const char *data)
{
    const BancadaMedidas *m = &g_Med;
    bancada_texto_anexar(b, cap, p, "BANCADA DE DIAGNÓSTICO DO PS2 - versão %s\nConsole: %s\nSessão: %d   Data: %s\nModo: %s   Aberta por: %s (%s)\n",
                         BANCADA_VERSAO, id, sessao, data, Bancada_NomeModo(g_Fila.modo), Bancada_NomeOrigem(m->origem_tipo), m->origem);
    if (g_Fila.cancelada) bancada_texto_anexar(b, cap, p, "SESSÃO CANCELADA (SELECT): o relatório é parcial.\n");
    Bancada_ConsoleTexto(b, cap, p); /* BC8: a ficha do console no topo */
    bancada_texto_anexar(b, cap, p, "\nSONDAS\n");
    for (int s = 0; s < SONDAS; s++) {
        if (g_Fila.estado[s] == SONDA_FORA) continue;
        /* a coluna contada em letras (o %-28s conta bytes, e cada acento em UTF-8 tem 2) */
        const char *nome = Bancada_NomeSonda(s);
        int letras = 0;
        for (const char *c = nome; *c; c++)
            if (((unsigned char)*c & 0xC0) != 0x80) letras++;
        bancada_texto_anexar(b, cap, p, "  %s%*s %s", nome, letras < 28 ? 28 - letras : 0, "", Bancada_NomeEstado(g_Fila.estado[s]));
        if (g_Fila.estado[s] == SONDA_FEITA) bancada_texto_anexar(b, cap, p, " (%u ms)", (unsigned)g_Fila.ms_medido[s]);
        bancada_texto_anexar(b, cap, p, "\n");
    }
    bancada_texto_anexar(b, cap, p, "\nIDENTIFICAÇÃO\n");
    bancada_texto_anexar(b, cap, p, "  BIOS (rom0:ROMVER): %s\n", m->romver_ok ? m->romver : "não lido");
    if (m->romver_ok)
        bancada_texto_anexar(b, cap, p, "    versão %c.%c%c, região %c, %s, data %.4s-%.2s-%.2s\n", m->romver[1], m->romver[2], m->romver[3], m->romver[4],
                             m->romver[5] == 'C' ? "console" : (m->romver[5] == 'D' ? "desenvolvimento" : "outro tipo"), m->romver + 6, m->romver + 10, m->romver + 12);
    if (m->mecha_ok)
        bancada_texto_anexar(b, cap, p, "  Mechacon: %d.%d (região MagicGate %d, tipo %d; resposta de %d bytes)\n", m->mecha_major, m->mecha_minor, m->mecha_regiao, m->mecha_tipo,
                             m->mecha_bytes);
    else
        bancada_texto_anexar(b, cap, p, "  Mechacon: não lido\n");
    bancada_texto_anexar(b, cap, p, "  Modelo (sceCdRM): %s\n", m->modelo_ok ? m->modelo : "não lido (CDVDMAN antigo ou sem resposta)");
    if (m->ilink_ok)
        bancada_texto_anexar(b, cap, p, "  ID do i.LINK: %02X%02X%02X%02X%02X%02X%02X%02X\n", m->ilink[0], m->ilink[1], m->ilink[2], m->ilink[3], m->ilink[4], m->ilink[5],
                             m->ilink[6], m->ilink[7]);
    bancada_texto_anexar(b, cap, p, "  EE PRId: 0x%08X   FPU FCR0: 0x%08X   GS CSR: 0x%08X (ID 0x%02X, revisão 0x%02X)\n", (unsigned)m->prid, (unsigned)m->fcr0,
                         (unsigned)m->gs_csr, (unsigned)((m->gs_csr >> 24) & 0xFF), (unsigned)((m->gs_csr >> 16) & 0xFF));
    if (m->familia_mecha >= 0) {
        const BancadaIdentPs2 *r = m->regra >= 0 ? &g_BancadaIdentPs2[m->regra] : 0;
        bancada_texto_anexar(b, cap, p, "  Família pelo Mechacon: %s - %s (confiança: %s)\n", g_BancadaFamilias[m->familia_mecha].nome, r ? r->regra : "",
                             r ? Bancada_ConfiancaNome(r->confianca) : "-");
    } else {
        bancada_texto_anexar(b, cap, p, "  Família pelo Mechacon: sem regra para este Mechacon\n");
    }
    bancada_texto_anexar(b, cap, p, "  Família pela versão da BIOS: %s (regra do PS2Ident; confiança: comunidade)\n",
                         m->familia_rom >= 0 ? g_BancadaFamilias[m->familia_rom].nome : "sem regra para esta versão");
    if (m->ident_conflito)
        bancada_texto_anexar(b, cap, p, "  ATENÇÃO: o Mechacon e a BIOS não batem (Mechacon trocado, console modificado ou emulador). A tela propôs a da BIOS; "
                                        "vale a que o técnico confirmou olhando a placa.\n");
    bancada_texto_anexar(b, cap, p, "  Família confirmada pelo técnico: %s\n  Placa: %s   Número de série: %s\n",
                         m->familia >= 0 ? g_BancadaFamilias[m->familia].nome : "não confirmada", m->placa[0] ? m->placa : "não informada",
                         m->serie[0] ? m->serie : "não informado");
    /* BC7: o relógio do Mechacon e a bateria dele */
    bancada_texto_anexar(b, cap, p, "\nRELÓGIO DO CONSOLE (o do Mechacon, mantido pela bateria com o console desligado)\n");
    if (!m->rtc_medido) {
        bancada_texto_anexar(b, cap, p, "  Não medido (a sessão não chegou à Identificação).\n");
        return;
    }
    if (!m->rtc_lido) {
        bancada_texto_anexar(b, cap, p, "  NÃO RESPONDEU: o sceCdReadClock não devolveu a hora.\n");
    } else {
        if (m->rtc_valido)
            bancada_texto_anexar(b, cap, p, "  Hora crua do relógio (a do Japão, como o PS2 guarda): %04d-%02d-%02d %02d:%02d:%02d; stat %d\n", m->rtc_ano, m->rtc_mes, m->rtc_dia,
                                 m->rtc_hora, m->rtc_min, m->rtc_seg, m->rtc_stat);
        else
            bancada_texto_anexar(b, cap, p, "  DATA IMPOSSÍVEL no relógio (BCD inválido ou mês/dia/hora fora da faixa); stat %d\n", m->rtc_stat);
        bancada_texto_anexar(b, cap, p, "  %s\n", m->rtc_andando == 1 ? "Andando: o segundo virou na leitura."
                                                  : (m->rtc_andando == 0 ? "PARADO: o segundo não virou em 2,5 s." : "Andando: não medido."));
        /* M4: os avisos do próprio relógio (o stat, ps2sdk CdlRTCStat*) */
        if (m->rtc_stat & 2) bancada_texto_anexar(b, cap, p, "  O RELÓGIO AVISA: problema na TENSÃO DA BATERIA (stat bit 2).\n");
        if (m->rtc_stat & 1) bancada_texto_anexar(b, cap, p, "  O RELÓGIO AVISA: ele PAROU desde a última vez (stat bit 1: ficou sem energia).\n");
        if (m->rtc_stat & 4) bancada_texto_anexar(b, cap, p, "  O relógio avisa: problema no registrador de controle (stat bit 4).\n");
        if (m->rtc_stat & 128) bancada_texto_anexar(b, cap, p, "  O relógio avisa: erro de comando (stat bit 128).\n");
    }
    if (m->rtc_anterior_tem && m->rtc_valido) {
        if (m->rtc_voltou)
            bancada_texto_anexar(b, cap, p, "  NÃO GUARDA A HORA: o relógio está %u s ANTES da sessão anterior deste console. Ele perdeu a hora com o console "
                                            "desligado: a bateria do relógio (ou o caminho dela até o Mechacon).\n",
                                 (unsigned)(m->rtc_anterior - m->rtc_segundos));
        else
            bancada_texto_anexar(b, cap, p, "  Contra a sessão anterior: o relógio andou %u s para a frente (não perdeu a hora). Se a hora foi acertada no menu antes "
                                            "de abrir a bancada, esta comparação não prova nada: deixe o console fora da tomada por alguns minutos e rode de novo, "
                                            "sem acertar a hora.\n",
                                 (unsigned)(m->rtc_segundos - m->rtc_anterior));
    } else {
        bancada_texto_anexar(b, cap, p, "  Contra a sessão anterior: não medido (primeira sessão deste console, ou o índice não tinha a hora). Para provar a "
                                        "bateria: rode a bancada, desligue o console da tomada por alguns minutos, ligue sem acertar a hora e rode de novo.\n");
    }
}

/* as medidas que entram no comparativo (chave;valor;melhor) */
typedef struct {
    const char *chave, *nome, *unidade;
    int menor_melhor;
    int valor;
    int tem;
} Medida;

static int Medidas(Medida *v)
{
    const BancadaMedidas *m = &g_Med;
    int n = 0;
#define M(c, nm, u, mm, val, t) do { v[n].chave = c; v[n].nome = nm; v[n].unidade = u; v[n].menor_melhor = mm; v[n].valor = (int)(val); v[n].tem = (t); n++; } while (0)
    M("leitor_pronto_us", "Leitor: tempo até ficar pronto", "us", 1, m->cd_us_pronto, m->cd_medido == 1 && m->cd_us_pronto);
    M("leitor_busca_ida_us", "Leitor: busca longa (ida)", "us", 1, m->cd_us_busca_ida, m->cd_medido == 1 && m->cd_us_busca_ida);
    M("leitor_busca_volta_us", "Leitor: busca longa (volta)", "us", 1, m->cd_us_busca_volta, m->cd_medido == 1 && m->cd_us_busca_volta);
    for (int z = 0; z < 3; z++) {
        static const char *const ch[3] = { "leitor_interna_us_setor", "leitor_media_us_setor", "leitor_externa_us_setor" };
        static const char *const nm[3] = { "Leitor: zona interna, tempo por setor", "Leitor: zona média, tempo por setor", "Leitor: zona externa, tempo por setor" };
        M(ch[z], nm[z], "us", 1, Bancada_ZonaMediana(&m->zona[z]), m->cd_medido == 1 && m->zona[z].medida);
    }
    /* BC6: as buscas medidas no IOP (sem o SIF no meio) */
    M("leitor_iop_busca_ida_us", "Leitor no IOP: busca longa (ida)", "us", 1, m->cd_iop_busca_ida, m->cd_iop_medido && m->cd_iop_busca_ida);
    M("leitor_iop_busca_volta_us", "Leitor no IOP: busca longa (volta)", "us", 1, m->cd_iop_busca_volta, m->cd_iop_medido && m->cd_iop_busca_volta);
    M("leitor_blocos_divergentes", "Leitor: blocos com CRC diferente", "", 1, m->cd_blocos_divergentes, m->cd_medido == 1);
    M("leitor_erros", "Leitor: leituras com erro", "", 1, m->cd_erros_leitura, m->cd_medido == 1);
    M("ram_erros", "RDRAM: erros", "", 1, m->ram_erros, m->ram_medida);
    M("scratchpad_erros", "Scratchpad: erros", "", 1, m->spr_erros, m->spr_medida);
    M("iop_ram_erros", "RAM do IOP: palavras erradas", "", 1, m->iop_ram_erros, m->iop_ram_medida);
    M("cartao_todo_erros", "Cartão inteiro: arquivos com erro de leitura", "", 1, m->mct_erros, m->mct_medido);
    M("spu_ram_erros", "Memória de som (SPU2): palavras erradas", "", 1, g_Geral.som_ram_erros, g_Geral.som_ram_resultado == 1);
    M("gs_erros", "GS: páginas com erro", "", 1, m->gs_erros, m->gs_medido);
    M("cartao_gravar_us", "Cartão: gravar 16 KB", "us", 1, m->mc_us_gravar, m->mc_teste_ok > 0);
    M("controle_ruido", "Controle: variação parado (milésimos)", "", 1, m->ctrl_ruido, m->ctrl_centro_medido);
    M("sif_mediana_us", "SIF: mediana de um pedido ao IOP", "us", 1, g_Geral.sif_mediana, g_Geral.sif_medido);
    M("sif_maximo_us", "SIF: pior pedido ao IOP", "us", 1, g_Geral.sif_max, g_Geral.sif_medido);
    M("vu_erros", "VUs: erros nas memórias", "", 1, g_Geral.vu_erros, g_Geral.vu_mem_medida);
#undef M
    return n;
}

/* o valor de uma chave num MEDIDAS.CSV lido; 0 = não tem */
static int ValorDe(const char *csv, const char *chave, int *v)
{
    int k = (int)strlen(chave);
    const char *p = csv;
    while (p && *p) {
        if (strncmp(p, chave, (size_t)k) == 0 && p[k] == ';') {
            int s = 1, x = 0;
            const char *q = p + k + 1;
            if (*q == '-') {
                s = -1;
                q++;
            }
            if (*q < '0' || *q > '9') return 0;
            while (*q >= '0' && *q <= '9') x = x * 10 + (*q++ - '0');
            *v = s * x;
            return 1;
        }
        p = strchr(p, '\n');
        if (p) p++;
    }
    return 0;
}

static void Variacao(char *out, int max, int de, int para, int menor_melhor)
{
    int pos = 0;
    out[0] = 0;
    if (de == para) {
        bancada_texto_anexar(out, max, &pos, "igual");
        return;
    }
    const char *sentido = (para < de) == (menor_melhor != 0) ? "melhorou" : "piorou";
    if (de != 0) {
        long long d = ((long long)para - de) * 1000 / (de < 0 ? -(long long)de : de); /* em décimos de % */
        /* limite de ±999.999,9%: com uma referência minúscula o "pct * 100" estourava o int (achado B8, 13/11) */
        if (d > 9999999) d = 9999999;
        if (d < -9999999) d = -9999999;
        int pct = (int)d;
        char a[24];
        bancada_fmt_milesimos(a, sizeof a, pct * 100, 1, "%");
        bancada_texto_anexar(out, max, &pos, "%s%s, %s", pct > 0 ? "+" : "", a, sentido);
    } else {
        bancada_texto_anexar(out, max, &pos, "%s", sentido);
    }
}

/* ------------------------------------------------------------------ os sintomas da sessão */

void Bancada_SintomasDaSessao(BancadaSintomas *s)
{
    const BancadaMedidas *m = &g_Med;
    Bancada_SintomasZerar(s);
    if (m->ctrl_medido && !m->ctrl_presente) Bancada_SintomaMarcar(s, BANCADA_S_CONTROLE_SEM_RESPOSTA, 2, BANCADA_QUEM_ENGINE);
    if (m->mc_teste_ok == 0) Bancada_SintomaMarcar(s, BANCADA_S_CONTROLE_SEM_RESPOSTA, 1, BANCADA_QUEM_ENGINE); /* a mesma alimentação do SIO2 */
    /* um erro achado conta mesmo numa sessão cancelada: é medida real (M11) */
    if (m->ram_erros) Bancada_SintomaMarcar(s, BANCADA_S_RAM_COM_ERRO, 3, BANCADA_QUEM_ENGINE);
    {
        int tm = 0;
        for (int c = 0; c < 2; c++)
            for (int f = 0; f < 8; f++) tm += m->ram_tm_erros[c][f];
        if (tm) Bancada_SintomaMarcar(s, BANCADA_S_RAM_COM_ERRO, 3, BANCADA_QUEM_ENGINE);
    }
    if (m->spr_medida && m->spr_erros) Bancada_SintomaMarcar(s, BANCADA_S_RAM_COM_ERRO, 3, BANCADA_QUEM_ENGINE);
    /* BC17: a memória de som com erro (o sintoma da base: spu_ram_com_erro) */
    if (g_Geral.som_ram_resultado == 1 && g_Geral.som_ram_erros) Bancada_SintomaMarcar(s, BANCADA_S_SPU_RAM_COM_ERRO, 3, BANCADA_QUEM_ENGINE);
    if (m->gs_medido && m->gs_erros) Bancada_SintomaMarcar(s, BANCADA_S_VRAM_COM_ERRO, 3, BANCADA_QUEM_ENGINE);
    /* BC7: o relógio e a bateria. Voltar no tempo entre sessões é a prova direta (3); parado, sem resposta ou com data
     * impossível pesa 2 (pode ser a bateria ou o próprio relógio) */
    if (m->rtc_voltou) Bancada_SintomaMarcar(s, BANCADA_S_RELOGIO_NAO_GUARDA_HORA, 3, BANCADA_QUEM_ENGINE);
    /* BC10: setores ilegíveis na varredura. O disco pode ser o culpado (riscado ou gravado): no máximo 2, e 2 só com 100 ou
     * mais ou com a parada (M7); o texto manda repetir com outro disco para separar o disco do leitor */
    /* DT-469: um setor do disco de teste lido sem erro mas com o dado errado (o leitor entregou outra coisa) */
    if (m->padrao_errados || m->var_padrao_errados) Bancada_SintomaMarcar(s, BANCADA_S_LEITOR_INSTAVEL, 3, BANCADA_QUEM_ENGINE);
    if (m->var_medida && (m->var_ruins || m->var_parada))
        Bancada_SintomaMarcar(s, BANCADA_S_LEITURA_COM_MUITAS_RETENTATIVAS, m->var_parada || m->var_ruins >= 100 ? 2 : 1, BANCADA_QUEM_ENGINE);
    /* M4: o próprio relógio avisa (o stat do sceCdReadClock, documentado no ps2sdk): 2 = a tensão da bateria (3, o sinal
     * direto); 1 = parou desde a última vez (2) */
    if (m->rtc_medido && m->rtc_lido && (m->rtc_stat & 2)) Bancada_SintomaMarcar(s, BANCADA_S_RELOGIO_NAO_GUARDA_HORA, 3, BANCADA_QUEM_ENGINE);
    else if (m->rtc_medido && m->rtc_lido && (m->rtc_stat & 1)) Bancada_SintomaMarcar(s, BANCADA_S_RELOGIO_NAO_GUARDA_HORA, 2, BANCADA_QUEM_ENGINE);
    if (m->rtc_medido && (!m->rtc_lido || !m->rtc_valido || m->rtc_andando == 0)) Bancada_SintomaMarcar(s, BANCADA_S_RELOGIO_PARADO, 2, BANCADA_QUEM_ENGINE);
    if (m->cd_medido == 1) {
        if (!m->zona[0].medida && !m->cd_sem_disco) {
            /* com disco o leitor não chegou a ler: sem foco (provável) ou sem energia (possível) */
            Bancada_SintomaMarcar(s, BANCADA_S_LEITOR_SEM_FOCO, 2, BANCADA_QUEM_ENGINE);
            Bancada_SintomaMarcar(s, BANCADA_S_LEITOR_SEM_ENERGIA, 1, BANCADA_QUEM_ENGINE);
        }
        if (m->cd_blocos_divergentes)
            Bancada_SintomaMarcar(s, BANCADA_S_LEITOR_INSTAVEL, m->cd_blocos_divergentes >= 3 ? 3 : m->cd_blocos_divergentes, BANCADA_QUEM_ENGINE);
        if (m->cd_erros_leitura) Bancada_SintomaMarcar(s, BANCADA_S_LEITURA_COM_MUITAS_RETENTATIVAS, m->cd_erros_leitura >= 3 ? 3 : m->cd_erros_leitura, BANCADA_QUEM_ENGINE);
        if (m->zona[0].medida && (!m->cd_us_busca_ida || !m->cd_us_busca_volta)) Bancada_SintomaMarcar(s, BANCADA_S_CARRINHO_LENTO_OU_TRAVADO, 2, BANCADA_QUEM_ENGINE);
    }
    /* o Checkup geral */
    const BancadaGeral *g = &g_Geral;
    if ((g->vu_mem_medida && g->vu_erros) || (g->calc_medido && (g->vu0_crc1 != g->vu0_crc2 || g->fpu_crc1 != g->fpu_crc2)))
        Bancada_SintomaMarcar(s, BANCADA_S_ERRO_DE_CALCULO_CPU_GTE_VU, 3, BANCADA_QUEM_ENGINE);
    if (g->dev9_medido && !g->dev9_ok) {
        if (g->dev9_resposta == 1) Bancada_SintomaMarcar(s, BANCADA_S_DEV9_HDD_AUSENTE, 3, BANCADA_QUEM_TECNICO);
        /* no Slim a falha sozinha pesa 1: a detecção do dev9 já carregado depende do nome "dev9" do módulo do carregador;
         * se o nome for outro, a 2ª carga sai "sem ficar" sem ser defeito (o baixo 17 da revisão final) */
        else if (g->dev9_resposta == 3) Bancada_SintomaMarcar(s, BANCADA_S_DEV9_HDD_AUSENTE, 1, BANCADA_QUEM_ENGINE);
    }
    if (g->vib_medida && g->vib_resultado == 3) Bancada_SintomaMarcar(s, BANCADA_S_VIBRACAO_NAO_FUNCIONA, 3, BANCADA_QUEM_TECNICO);
    if (g->vib_medida && g->vib_resultado == 4) Bancada_SintomaMarcar(s, BANCADA_S_VIBRACAO_NAO_FUNCIONA, 1, BANCADA_QUEM_TECNICO);
    if (g->vid_barras == 2 || g->vid_grade == 2) Bancada_SintomaMarcar(s, BANCADA_S_VIDEO_ESCURO_OU_SEM_COR, 3, BANCADA_QUEM_TECNICO);
    /* a carga, a referência e a leitura com o mínimo de retentativas */
    if (g->carga_medida && g->carga_erros_total) Bancada_SintomaMarcar(s, BANCADA_S_ERRO_DE_CALCULO_CPU_GTE_VU, 3, BANCADA_QUEM_ENGINE);
    if (g->ref_tem && (!g->ref_vu0_igual || !g->ref_fpu_igual)) Bancada_SintomaMarcar(s, BANCADA_S_ERRO_DE_CALCULO_CPU_GTE_VU, 2, BANCADA_QUEM_ENGINE);
    if (m->cd_tentativa_feita && (m->cd_tentativa_erros || m->cd_tentativa_divergentes))
        Bancada_SintomaMarcar(s, BANCADA_S_LEITURA_COM_MUITAS_RETENTATIVAS, 1, BANCADA_QUEM_ENGINE);
}

/* ------------------------------------------------------------------ salvar */

static BancadaItem s_itens[16];

/* o laudo da sessão em b */
static int TextoLaudo(char *b, int cap, int *p)
{
    BancadaSintomas s;
    Bancada_SintomasDaSessao(&s);
    int n = Bancada_Laudo(g_Med.familia, g_Med.placa, &s, s_itens, 16);
    Bancada_LaudoTexto(b, cap, p, g_Med.familia, g_Med.placa, &s, s_itens, n);
    bancada_texto_anexar(b, cap, p, "\nO que esta versão ainda não mede (não é 'sem defeito': é 'não medido'): o microprograma da VU1, a parte da RAM do "
                                    "IOP ocupada pelos módulos, o HD (só a baia DEV9). Sondas fora do modo ou puladas: ver a lista de sondas.\n");
    return n;
}

static void Csv(char *b, int cap, int *p, const char *chave, int v) { bancada_texto_anexar(b, cap, p, "%s;%d\n", chave, v); }

/* as linhas do INDICE.CSV: troca (ou acrescenta) a deste console */
static int AtualizarIndice(char *ind, int cap, const char *id, int sessao, const char *data, const char *laudo1)
{
    static char novo[IND_MAX];
    int pos = 0, achou = 0;
    novo[0] = 0;
    /* relogio_s (BC7): a hora crua do relógio do Mechacon nesta sessão, em segundos desde 2000 (vazio = não lida); a
     * próxima sessão compara: relógio antes dela = perdeu a hora com o console desligado. Nas linhas antigas a coluna
     * não existe e a comparação fica "não medida" */
    bancada_texto_anexar(novo, sizeof novo, &pos, "id;familia;modelo;placa;sessoes;primeira;ultima;estado;ultimo_laudo;relogio_s\n");
    const char *l = ind;
    char primeira[32] = "";
    while (l && *l) {
        const char *fim = strchr(l, '\n');
        int len = fim ? (int)(fim - l) : (int)strlen(l);
        int k = (int)strlen(id);
        if (strncmp(l, "id;", 3) != 0 && len > 0) {
            if (strncmp(l, id, (size_t)k) == 0 && l[k] == ';') {
                achou = 1;
                /* a 1ª data é o 6º campo */
                const char *c = l;
                for (int f = 0; f < 5 && c; f++) {
                    c = memchr(c, ';', (size_t)(len - (c - l)));
                    if (c) c++;
                }
                if (c) {
                    const char *e = memchr(c, ';', (size_t)(len - (c - l)));
                    int n = e ? (int)(e - c) : 0;
                    if (n > 0 && n < (int)sizeof primeira) {
                        memcpy(primeira, c, (size_t)n);
                        primeira[n] = 0;
                    }
                }
            } else {
                bancada_texto_anexar(novo, sizeof novo, &pos, "%.*s\n", len, l);
            }
        }
        l = fim ? fim + 1 : 0;
    }
    (void)achou;
    const BancadaMedidas *m = &g_Med;
    char rlg[16] = "";
    if (m->rtc_lido && m->rtc_valido) snprintf(rlg, sizeof rlg, "%u", (unsigned)m->rtc_segundos);
    char l1[64];
    snprintf(l1, sizeof l1, "%s", laudo1);
    for (char *c = l1; *c; c++)
        if (*c == ';' || *c == '\n') *c = ',';
    bancada_texto_anexar(novo, sizeof novo, &pos, "%s;%s;%s;%s;%d;%s;%s;%s;%s;%s\n", id, m->familia >= 0 ? g_BancadaFamilias[m->familia].id : "", m->modelo_ok ? m->modelo : "",
                         m->placa, sessao, primeira[0] ? primeira : data, data, g_Fila.cancelada ? "parcial" : "completo", l1, rlg);
    /* não coube: o índice velho fica como está (nada é cortado nem perdido) e a bancada avisa */
    if (pos >= (int)sizeof novo - 1 || pos >= cap - 1) return 0;
    memcpy(ind, novo, (size_t)pos);
    ind[pos] = 0;
    return 1;
}

/* a hora do relógio gravada na última sessão deste console (a 10ª coluna, relogio_s); 0 = a linha não tem (antiga, ou
 * o relógio não foi lido) */
static int RelogioNoIndice(const char *ind, const char *id, u32 *seg)
{
    int k = (int)strlen(id);
    const char *l = ind;
    while (l && *l) {
        const char *fim = strchr(l, '\n');
        int len = fim ? (int)(fim - l) : (int)strlen(l);
        if (strncmp(l, id, (size_t)k) == 0 && l[k] == ';') {
            int campos = 1;
            const char *ult = l;
            for (int i = 0; i < len; i++)
                if (l[i] == ';') {
                    campos++;
                    ult = l + i + 1;
                }
            if (campos < 10 || ult >= l + len) return 0;
            u32 v = 0;
            for (const char *c = ult; c < l + len; c++) {
                if (*c == '\r') break;
                if (*c < '0' || *c > '9') return 0;
                v = v * 10u + (u32)(*c - '0');
            }
            *seg = v;
            return 1;
        }
        l = fim ? fim + 1 : 0;
    }
    return 0;
}

/* o número da última sessão deste console no INDICE.CSV (0 = nenhuma) */
static int SessoesNoIndice(const char *ind, const char *id)
{
    int k = (int)strlen(id);
    const char *l = ind;
    while (l && *l) {
        if (strncmp(l, id, (size_t)k) == 0 && l[k] == ';') {
            const char *c = l;
            for (int f = 0; f < 4 && c; f++) {
                c = strchr(c, ';');
                if (c) c++;
            }
            int v = 0;
            while (c && *c >= '0' && *c <= '9') v = v * 10 + (*c++ - '0');
            return v;
        }
        l = strchr(l, '\n');
        if (l) l++;
    }
    return 0;
}

static void Html(char *b, int cap, int *p, const char *id, int sessao, const char *data, const char *texto)
{
    const BancadaMedidas *m = &g_Med;
    bancada_texto_anexar(b, cap, p,
                         "<!doctype html><html lang=\"pt-BR\"><head><meta charset=\"utf-8\"><title>Bancada %s sessão %d</title>"
                         "<style>body{font-family:sans-serif;max-width:900px;margin:1em auto;padding:0 16px}pre{white-space:pre-wrap;background:#f4f4f4;padding:8px}"
                         "td,th{border:1px solid #999;padding:2px 6px}table{border-collapse:collapse}</style></head><body>"
                         "<h1>Bancada de diagnóstico do PS2</h1><p>Console <b>%s</b>, sessão %d, %s.</p>",
                         id, sessao, id, sessao, data);
    if (m->cd_medido == 1) {
        u32 maxv = 1;
        for (int z = 0; z < 3; z++) {
            const BancadaZona *zn = &m->zona[z];
            if (zn->medida && zn->us_leitura / (u32)zn->setores > maxv) maxv = zn->us_leitura / (u32)zn->setores;
            if (zn->dupla && zn->us_leitura2 / (u32)zn->setores > maxv) maxv = zn->us_leitura2 / (u32)zn->setores;
        }
        bancada_texto_anexar(b, cap, p, "<h2>Leitor: tempo por setor (1ª e 2ª leitura)</h2><svg width=\"600\" height=\"150\" role=\"img\" aria-label=\"tempo por setor por zona\">");
        for (int z = 0; z < 3; z++) {
            const BancadaZona *zn = &m->zona[z];
            if (!zn->medida) continue;
            int h1 = (int)(zn->us_leitura / (u32)zn->setores * 100u / maxv), h2 = zn->dupla ? (int)(zn->us_leitura2 / (u32)zn->setores * 100u / maxv) : 0;
            int x = 40 + z * 180;
            bancada_texto_anexar(b, cap, p, "<rect x=\"%d\" y=\"%d\" width=\"50\" height=\"%d\" fill=\"#3a6ea5\"/>", x, 120 - h1, h1);
            if (zn->dupla) bancada_texto_anexar(b, cap, p, "<rect x=\"%d\" y=\"%d\" width=\"50\" height=\"%d\" fill=\"%s\"/>", x + 55, 120 - h2, h2, zn->crc1 == zn->crc2 ? "#7aa6d6" : "#c0392b");
            bancada_texto_anexar(b, cap, p, "<text x=\"%d\" y=\"140\" font-size=\"12\">%s</text>", x, z == 0 ? "interna" : (z == 1 ? "média" : "externa"));
        }
        bancada_texto_anexar(b, cap, p, "</svg><p>Azul escuro: 1ª leitura; azul claro: 2ª leitura com a mesma assinatura; vermelho: assinatura diferente.</p>");
    }
    bancada_texto_anexar(b, cap, p, "<h2>Relatório</h2><pre>");
    /* 200 bytes reservados para o aviso e o fim do HTML: cortado, o arquivo sai com o aviso e fechado (o baixo 16) */
    const int fim = cap - 200;
    int cortado = 0;
    for (const char *c = texto; *c; c++) {
        if (*p >= fim - 8) { /* 8: o maior escape (&amp;) cabe sempre antes do limite */
            cortado = 1;
            break;
        }
        if (*c == '<') bancada_texto_anexar(b, fim, p, "&lt;");
        else if (*c == '>') bancada_texto_anexar(b, fim, p, "&gt;");
        else if (*c == '&') bancada_texto_anexar(b, fim, p, "&amp;");
        else bancada_texto_anexar(b, fim, p, "%c", *c);
    }
    if (cortado) bancada_texto_anexar(b, cap, p, "\n(O HTML FOI CORTADO: o relatório inteiro está no RELATORIO.TXT)\n");
    bancada_texto_anexar(b, cap, p, "</pre></body></html>\n");
}

/* a sessão já gravada nesta rodada de sondas (o "salvar de novo" regrava nela); zerada a cada fila nova */
static int s_sessao_gravada;
static char s_sessao_id[40];
static int s_sessao_dest[2]; /* 1 = este destino recebeu a sessão gravada (K1) */

int Bancada_Salvar(int destino, char *resumo, int max)
{
    char id[40], data[160], pasta[96], rel[160];
    int rpos = 0;
    resumo[0] = 0;
    Bancada_Id(id, sizeof id);
    Data(data, sizeof data);
    int quer[2] = { destino != DESTINO_PENDRIVE, destino != DESTINO_CARTAO };
    if (quer[D_GRANDE] && !Bancada_PastaGrande()[0]) {
        quer[D_GRANDE] = 0;
        quer[D_CARTAO] = 1;
        bancada_texto_anexar(resumo, max, &rpos, "Sem pendrive/HD gravável pela origem (%s): só o cartão.\n", Bancada_NomeOrigem(g_Med.origem_tipo));
    }
    /* a pasta BANCADA em cada destino (no pendrive, a OPL/ antes, se for o caso) */
    int ok[2] = { 0, 0 };
    if (quer[D_CARTAO]) {
        /* estáticas: o mcGetInfo escreve nelas quando o comando termina, e com o prazo estourado isso pode ser depois de
         * a função sair (nas locais, a pilha de outra função seria escrita: a revisão de 14/11, R10) */
        static int tipo, livre, form;
        tipo = livre = form = 0;
        if (McLivre()) {
            mcGetInfo(0, 0, &tipo, &livre, &form);
            if (McEsperar() == -998) tipo = form = 0;
        }
        ok[D_CARTAO] = tipo == 2 && form && CriarPasta(D_CARTAO, "") && GravarIcone();
        if (!ok[D_CARTAO]) bancada_texto_anexar(resumo, max, &rpos, "Cartão: sem cartão de PS2 formatado no slot 1 (ou sem espaço).\n");
    }
    if (quer[D_GRANDE]) {
        if (s_grande_pai[0] && !PastaExiste(s_grande_pai)) mkdir(s_grande_pai, 0777); /* só a OPL/ que guarda a BANCADA/ */
        ok[D_GRANDE] = CriarPasta(D_GRANDE, "");
        if (!ok[D_GRANDE]) bancada_texto_anexar(resumo, max, &rpos, "Pendrive/HD: não deu para criar %s.\n", s_grande);
    }
    if (!ok[0] && !ok[1]) return 0;
    /* um índice que existe mas está cortado: esse destino não é gravado (regravar com o índice "vazio" zerava a numeração
     * e escrevia por cima da SESSAO_0001: achado C3, 13/11) */
    for (int d = 0; d < 2; d++) {
        if (ok[d] && LerIndice(d, s_ind, sizeof s_ind) < 0) {
            ok[d] = 0;
            bancada_texto_anexar(resumo, max, &rpos, "%s: o INDICE.CSV está cortado ou grande demais; nada foi gravado aí (copie a pasta BANCADA para o PC).\n",
                                 d == D_CARTAO ? "Cartão" : "Pendrive/HD");
            Bancada_Log("PS2ENGINE:BANCADA SALVAR %s FAIL indice cortado: nada gravado", d == D_CARTAO ? "cartao" : "grande");
        }
    }
    if (!ok[0] && !ok[1]) return 0;
    char data_curta[24];
    DataCurta(data_curta, sizeof data_curta, data);
    /* o número da sessão: "salvar de novo" (QUADRADO) regrava na mesma sessão (achado B2); senão, o maior dos dois índices
     * + 1, e por garantia nunca uma SESSAO_nnnn que já tenha o LAUDO.TXT */
    /* regrava só se TODOS os destinos de agora receberam esta sessão antes: num destino novo, a sessão é numerada pelo
     * índice dele (salvar no cartão e depois no pendrive gravava por cima de uma SESSAO_nnnn antiga do pendrive: K1) */
    int sessao = 0, regravando = s_sessao_gravada > 0 && strcmp(s_sessao_id, id) == 0;
    for (int d = 0; d < 2; d++)
        if (ok[d] && !s_sessao_dest[d]) regravando = 0;
    /* a mesma rodada de sondas já gravada num destino (o "salvar de novo" que vira sessão nova no destino novo): o relógio
     * desta rodada já está no índice do 1º destino, e reler dava "andou 0 s" comparando a sessão com ela mesma, ou inventava
     * uma sessão anterior. A comparação da 1ª gravação vale (a revisão de 14/11, R3) */
    int mesma_rodada = s_sessao_gravada > 0 && strcmp(s_sessao_id, id) == 0;
    if (regravando) sessao = s_sessao_gravada;
    else {
        for (int d = 0; d < 2; d++) {
            if (!ok[d]) continue;
            LerIndice(d, s_ind, sizeof s_ind);
            int k = SessoesNoIndice(s_ind, id);
            if (k > sessao) sessao = k;
            /* a hora do relógio da sessão anterior (a mais recente dos dois destinos) */
            u32 ant = 0;
            /* sem série e sem i.LINK o ID não é único (SEMSERIE): a comparação do relógio não vale (K2) */
            int id_unico = g_Med.serie[0] || g_Med.ilink_ok;
            if (!mesma_rodada && id_unico && RelogioNoIndice(s_ind, id, &ant) && (!g_Med.rtc_anterior_tem || ant > g_Med.rtc_anterior)) {
                g_Med.rtc_anterior_tem = 1;
                g_Med.rtc_anterior = ant;
            }
        }
        sessao++;
        /* BC7: o relógio antes da sessão anterior = voltou no tempo com o console desligado (perdeu a energia: a bateria
         * do relógio ou o caminho dela). Só vale com as duas horas lidas e válidas */
        if (!mesma_rodada) g_Med.rtc_voltou = g_Med.rtc_anterior_tem && g_Med.rtc_lido && g_Med.rtc_valido && g_Med.rtc_segundos < g_Med.rtc_anterior;
        if (g_Med.rtc_anterior_tem && !mesma_rodada)
            Bancada_Log("PS2ENGINE:BANCADA RELOGIO contra a sessao anterior: agora %u s, antes %u s (desde 2000, hora crua): %s", (unsigned)g_Med.rtc_segundos,
                        (unsigned)g_Med.rtc_anterior, g_Med.rtc_voltou ? "VOLTOU NO TEMPO (perdeu a hora desligado)" : "andou para a frente");
        char um[4];
        for (int tenta = 0; tenta < 64; tenta++) {
            int existe = 0, pp0 = 0;
            bancada_texto_anexar(rel, sizeof rel, &pp0, "CONSOLES/%s/SESSAO_%04d/LAUDO.TXT", id, sessao);
            for (int d = 0; d < 2; d++)
                if (ok[d] && Ler(d, rel, um, sizeof um) >= 0) existe = 1;
            if (!existe) break;
            Bancada_Log("PS2ENGINE:BANCADA SALVAR a sessao %d ja existe na pasta: usando a seguinte", sessao);
            sessao++;
        }
    }
    /* os textos */
    int p = 0;
    TextoIdent(s_txt, TXT_MAX, &p, id, sessao, data);
    TextoControle(s_txt, TXT_MAX, &p);
    TextoMemorias(s_txt, TXT_MAX, &p);
    TextoLeitor(s_txt, TXT_MAX, &p);
    TextoGeral(s_txt, TXT_MAX, &p);
    bancada_texto_anexar(s_txt, TXT_MAX, &p, "\n");
    int laudo_ini = p;
    int n_itens = TextoLaudo(s_txt, TXT_MAX, &p);
    /* BM4: a última linha; o analisador do PC avisa o relatório da 1.1 em diante que chega sem ela (cortado ou interrompido) */
    bancada_texto_anexar(s_txt, TXT_MAX, &p, "\n%s\n", BANCADA_FIM);
    char laudo1[64] = "sem achados";
    if (n_itens > 0) {
        int lp = 0;
        bancada_texto_anexar(laudo1, sizeof laudo1, &lp, "medir %.40s", g_BancadaComponentes[s_itens[0].componente].designador);
    }
    /* as medidas da sessão e o comparativo (contra a 1ª e a anterior, lidas do mesmo destino) */
    static char med[4096], med1[4096], medant[4096], comp[8192];
    Medida v[32]; /* 21 medidas em 14/11 (BC17 a BC19): folga para as próximas */
    int nv = Medidas(v), mp = 0;
    med[0] = 0;
    bancada_texto_anexar(med, sizeof med, &mp, "chave;valor\nsessao;%d\n", sessao);
    for (int i = 0; i < nv; i++)
        if (v[i].tem) Csv(med, sizeof med, &mp, v[i].chave, v[i].valor);
    int cp = 0;
    comp[0] = 0;
    bancada_texto_anexar(comp, sizeof comp, &cp, "COMPARATIVO ANTES x DEPOIS - console %s, sessão %d (%s)\n\n", id, sessao, data);
    int fonte_comp = ok[D_GRANDE] ? D_GRANDE : D_CARTAO, tem1 = 0, temant = 0;
    if (sessao > 1) {
        pasta[0] = 0;
        int pp = 0;
        bancada_texto_anexar(rel, sizeof rel, &pp, "CONSOLES/%s/SESSAO_0001/MEDIDAS.CSV", id);
        tem1 = Ler(fonte_comp, rel, med1, sizeof med1) > 0;
        pp = 0;
        bancada_texto_anexar(rel, sizeof rel, &pp, "CONSOLES/%s/SESSAO_%04d/MEDIDAS.CSV", id, sessao - 1);
        temant = Ler(fonte_comp, rel, medant, sizeof medant) > 0;
    }
    if (!tem1 && !temant) {
        bancada_texto_anexar(comp, sizeof comp, &cp, "Primeira sessão deste console (nada para comparar).\n");
    } else {
        for (int i = 0; i < nv; i++) {
            if (!v[i].tem) continue;
            int a = 0, b = 0;
            char t1[48] = "-", t2[48] = "-";
            if (tem1 && ValorDe(med1, v[i].chave, &a)) Variacao(t1, sizeof t1, a, v[i].valor, v[i].menor_melhor);
            if (temant && ValorDe(medant, v[i].chave, &b)) Variacao(t2, sizeof t2, b, v[i].valor, v[i].menor_melhor);
            bancada_texto_anexar(comp, sizeof comp, &cp, "%s: agora %d %s | contra a 1ª: %s | contra a anterior: %s\n", v[i].nome, v[i].valor, v[i].unidade, t1, t2);
        }
    }
    /* grava */
    int pp = 0;
    bancada_texto_anexar(pasta, sizeof pasta, &pp, "CONSOLES/%s", id);
    int gravados[2] = { 0, 0 };
    for (int d = 0; d < 2; d++) {
        if (!ok[d]) continue;
        int bom = CriarPasta(d, "CONSOLES") && CriarPasta(d, pasta);
        pp = 0;
        bancada_texto_anexar(rel, sizeof rel, &pp, "%s/SESSAO_%04d", pasta, sessao);
        bom = bom && CriarPasta(d, rel);
        char arq[160];
#define ARQ(nome) (pp = 0, bancada_texto_anexar(arq, sizeof arq, &pp, "%s/%s", rel, nome), arq)
        /* a ficha (refeita a cada sessão) */
        int fp = 0;
        s_aux[0] = 0;
        TextoIdent(s_aux, TXT_MAX, &fp, id, sessao, data);
        pp = 0;
        bancada_texto_anexar(arq, sizeof arq, &pp, "%s/FICHA.TXT", pasta);
        bom = bom && Gravar(d, arq, s_aux, fp);
        bom = bom && Gravar(d, ARQ("LAUDO.TXT"), s_txt + laudo_ini, p - laudo_ini);
        pp = 0;
        bancada_texto_anexar(arq, sizeof arq, &pp, "%s/COMPARATIVO.TXT", pasta);
        bom = bom && Gravar(d, arq, comp, cp);
        bom = bom && Gravar(d, ARQ("MEDIDAS.CSV"), med, mp);
        if (d == D_GRANDE) {
            int lp = 0;
            static char csv[8192];
            csv[0] = 0;
            bancada_texto_anexar(csv, sizeof csv, &lp, "zona;lba;setores;passada;tempo_us;us_por_setor;erro;crc32;crc_igual\n");
            for (int z = 0; z < 3; z++) {
                const BancadaZona *zn = &g_Med.zona[z];
                if (!zn->medida) continue;
                const char *nm = z == 0 ? "interna" : (z == 1 ? "media" : "externa");
                bancada_texto_anexar(csv, sizeof csv, &lp, "%s;%u;%d;1;%u;%u;%d;%08X;%s\n", nm, (unsigned)zn->lba, zn->setores, (unsigned)zn->us_leitura,
                                     (unsigned)(zn->us_leitura / (u32)zn->setores), zn->erro1, (unsigned)zn->crc1, zn->dupla ? (zn->crc1 == zn->crc2 ? "sim" : "nao") : "");
                if (zn->dupla)
                    bancada_texto_anexar(csv, sizeof csv, &lp, "%s;%u;%d;2;%u;%u;%d;%08X;%s\n", nm, (unsigned)zn->lba, zn->setores, (unsigned)zn->us_leitura2,
                                         (unsigned)(zn->us_leitura2 / (u32)zn->setores), zn->erro2, (unsigned)zn->crc2, zn->crc1 == zn->crc2 ? "sim" : "nao");
                /* a 3ª passada (só no Geral), que o texto usa na mediana e antes não entrava em CSV nenhum (R6) */
                if (zn->tripla)
                    bancada_texto_anexar(csv, sizeof csv, &lp, "%s;%u;%d;3;%u;%u;%d;%08X;%s\n", nm, (unsigned)zn->lba, zn->setores, (unsigned)zn->us_leitura3,
                                         (unsigned)(zn->us_leitura3 / (u32)zn->setores), zn->erro3, (unsigned)zn->crc3, zn->crc1 == zn->crc3 ? "sim" : "nao");
            }
            bom = bom && Gravar(d, ARQ("LEITOR.CSV"), csv, lp);
            /* as outras medidas de cada zona, que não são passadas da dupla leitura: a leitura medida no IOP (BC6, sem o SIF
             * no meio) e a leitura quente depois da carga (Geral + deriva). Antes este arquivo era uma cópia do LEITOR.CSV (R6) */
            lp = 0;
            csv[0] = 0;
            bancada_texto_anexar(csv, sizeof csv, &lp, "zona;lba;setores;medida;tempo_us;us_por_setor;erro;diverge_da_1a\n");
            for (int z = 0; z < 3; z++) {
                const BancadaZona *zn = &g_Med.zona[z];
                if (!zn->medida) continue;
                const char *nm = z == 0 ? "interna" : (z == 1 ? "media" : "externa");
                if (zn->us_iop)
                    bancada_texto_anexar(csv, sizeof csv, &lp, "%s;%u;%d;iop;%u;%u;%d;%s\n", nm, (unsigned)zn->lba, zn->setores, (unsigned)zn->us_iop,
                                         (unsigned)(zn->us_iop / (u32)zn->setores), zn->erro_iop, zn->diverge_iop ? "sim" : "nao");
                if (zn->us_quente)
                    bancada_texto_anexar(csv, sizeof csv, &lp, "%s;%u;%d;quente;%u;%u;%d;%s\n", nm, (unsigned)zn->lba, zn->setores, (unsigned)zn->us_quente,
                                         (unsigned)(zn->us_quente / (u32)zn->setores), zn->erro_quente, zn->diverge_quente ? "sim" : "nao");
            }
            bom = bom && Gravar(d, ARQ("LEITOR_AMOSTRAS.CSV"), csv, lp);
            if (g_Med.mapa_n > 0) {
                static char mapa[16384];
                int mp3 = 0;
                mapa[0] = 0;
                bancada_texto_anexar(mapa, sizeof mapa, &mp3, "ponto;lba;posicao_pct_mil;busca_e_leitura_us;leitura_sequencial_us;setores;erro\n");
                for (int i = 0; i < g_Med.mapa_n; i++)
                    bancada_texto_anexar(mapa, sizeof mapa, &mp3, "%d;%u;%u;%u;%u;%d;%d\n", i, (unsigned)g_Med.mapa_lba[i],
                                         (unsigned)((u64)g_Med.mapa_lba[i] * 1000u / (g_Med.cd_setores ? g_Med.cd_setores : 1)), (unsigned)g_Med.mapa_us_busca[i],
                                         (unsigned)g_Med.mapa_us_seq[i], MAPA_SETORES, g_Med.mapa_erro[i]);
                bom = bom && Gravar(d, ARQ("MAPA_SUPERFICIE.CSV"), mapa, mp3);
            }
            if (g_Med.var_medida) {
                /* BC10: o mapa do disco inteiro em 256 faixas e os setores ilegíveis */
                static char var[24576];
                int vp = 0;
                const BancadaMedidas *mv = &g_Med;
                var[0] = 0;
                bancada_texto_anexar(var, sizeof var, &vp, "faixa;lba_inicio;lba_fim;blocos;us_medio_por_bloco;us_maximo;lentos;ilegiveis\n");
                for (int i = 0; i < VAR_MAPA; i++) {
                    u32 ini = (u32)(((u64)mv->var_total * (u32)i + VAR_MAPA - 1u) / VAR_MAPA), fim = (u32)(((u64)mv->var_total * (u32)(i + 1) + VAR_MAPA - 1u) / VAR_MAPA);
                    bancada_texto_anexar(var, sizeof var, &vp, "%d;%u;%u;%u;%u;%u;%u;%u\n", i, (unsigned)ini, (unsigned)(fim ? fim - 1u : 0u),
                                         (unsigned)mv->var_mapa_blocos[i], (unsigned)(mv->var_mapa_blocos[i] ? mv->var_mapa_soma_us[i] / mv->var_mapa_blocos[i] : 0u),
                                         (unsigned)mv->var_mapa_max_us[i], (unsigned)mv->var_mapa_lentos[i], (unsigned)mv->var_mapa_ruins[i]);
                }
                bancada_texto_anexar(var, sizeof var, &vp, "\nilegiveis_lba_inicio;ilegiveis_lba_fim\n");
                for (int i = 0; i < mv->var_nfaixas; i++)
                    bancada_texto_anexar(var, sizeof var, &vp, "%u;%u\n", (unsigned)mv->var_faixa_ini[i], (unsigned)mv->var_faixa_fim[i]);
                bom = bom && Gravar(d, ARQ("VARREDURA.CSV"), var, vp);
            }
            {
                /* os relógios e o SIF em CSV, para o analisador do PC comparar consoles */
                static char rlg[1024];
                int rp = 0;
                const BancadaGeral *g = &g_Geral;
                rlg[0] = 0;
                /* só as chaves medidas (como o MEDIDAS.CSV): o zero do que não foi medido entrava na frota do analisador
                 * como medida (achado M6, 13/11) */
                bancada_texto_anexar(rlg, sizeof rlg, &rp, "chave;valor\nrelogio_medido;%d\n", g->relogio_medido);
                if (g->relogio_medido) bancada_texto_anexar(rlg, sizeof rlg, &rp, "relogio_ppm;%d\n", g->relogio_ppm);
                if (g->vsync_quadros > 0)
                    bancada_texto_anexar(rlg, sizeof rlg, &rp, "vsync_us_media;%u\nvsync_ns_desvio;%u\n", (unsigned)g->vsync_us_media, (unsigned)g->vsync_ns_desvio);
                if (g->sif_medido)
                    bancada_texto_anexar(rlg, sizeof rlg, &rp, "sif_mediana_us;%u\nsif_p95_us;%u\nsif_max_us;%u\n", (unsigned)g->sif_mediana, (unsigned)g->sif_p95,
                                         (unsigned)g->sif_max);
                bom = bom && Gravar(d, ARQ("RELOGIOS.CSV"), rlg, rp);
            }
            {
                /* os sintomas da sessão e o laudo (o analisador do PC cruza com o SOLUCAO.CSV que o técnico preenche depois do
                 * conserto e sugere pesos novos para a base) */
                static char sin[4096];
                int sp = 0;
                BancadaSintomas s;
                Bancada_SintomasDaSessao(&s);
                sin[0] = 0;
                bancada_texto_anexar(sin, sizeof sin, &sp, "sintoma;intensidade;quem\n");
                for (int i = 0; i < BANCADA_SINTOMAS; i++)
                    if (s.intensidade[i])
                        bancada_texto_anexar(sin, sizeof sin, &sp, "%s;%d;%s\n", g_BancadaSintomas[i].id, s.intensidade[i],
                                             s.quem[i] == BANCADA_QUEM_TECNICO ? "tecnico" : "engine");
                bom = bom && Gravar(d, ARQ("SINTOMAS.CSV"), sin, sp);
            }
            lp = 0;
            csv[0] = 0;
            const BancadaMedidas *m = &g_Med;
            bancada_texto_anexar(csv, sizeof csv, &lp, "presente;modo;pressao;motores;centro_lx;centro_ly;centro_rx;centro_ry;variacao_parado\n%d;%s;%d;%d;%d;%d;%d;%d;%d\n",
                                 m->ctrl_presente, m->ctrl_modo ? "dualshock" : "digital", m->ctrl_pressao, m->ctrl_motores, m->ctrl_lx, m->ctrl_ly, m->ctrl_rx, m->ctrl_ry,
                                 m->ctrl_ruido);
            bom = bom && Gravar(d, ARQ("CONTROLES.CSV"), csv, lp);
            int mp2 = 0;
            s_aux[0] = 0;
            TextoMemorias(s_aux, TXT_MAX, &mp2);
            bom = bom && Gravar(d, ARQ("MEMORIAS.TXT"), s_aux, mp2);
            bom = bom && Gravar(d, ARQ("RELATORIO.TXT"), s_txt, p);
            int hp = 0;
            s_aux[0] = 0;
            Html(s_aux, TXT_MAX, &hp, id, sessao, data, s_txt);
            bom = bom && Gravar(d, ARQ("RELATORIO.HTML"), s_aux, hp);
            bom = bom && Gravar(d, "CATALOGO_DE_BANCADA.TXT", g_BancadaCatalogo, (int)strlen(g_BancadaCatalogo));
        }
#undef ARQ
        /* o backup da NVM (só lida; P77 Fase C): o binário e o texto com o CRC e a data, na pasta do console */
        if (g_Med.nvm_lidas > 0) {
            char arq[160], txt[600];
            pp = 0;
            bancada_texto_anexar(arq, sizeof arq, &pp, "%s/NVM_BACKUP.BIN", pasta);
            bom = bom && Gravar(d, arq, g_Med.nvm, g_Med.nvm_lidas * 2);
            /* e uma cópia dentro da sessão (BC7, parte D): o analisador do PC compara a NVM de uma sessão com a da anterior
             * para separar "a bateria do relógio" de "a configuração não grava" */
            pp = 0;
            bancada_texto_anexar(arq, sizeof arq, &pp, "%s/NVM_BACKUP.BIN", rel);
            bom = bom && Gravar(d, arq, g_Med.nvm, g_Med.nvm_lidas * 2);
            int tp = 0;
            txt[0] = 0;
            bancada_texto_anexar(txt, sizeof txt, &tp,
                                 "BACKUP DA NVM DO MECHACON (só leitura)\nConsole: %s\nData: %s\nPalavras lidas: %d de 512 (1 KB)%s\nCRC32: %08X\n\n"
                                 "Este backup serve para recuperar o console se outra ferramenta danificar a NVM. A bancada nunca grava nela.\n",
                                 id, data, g_Med.nvm_lidas, g_Med.nvm_erro ? " (parou num erro do Mechacon)" : "",
                                 (unsigned)Bancada_Crc32(0, g_Med.nvm, (u32)g_Med.nvm_lidas * 2u));
            pp = 0;
            bancada_texto_anexar(arq, sizeof arq, &pp, "%s/NVM_BACKUP.TXT", pasta);
            bom = bom && Gravar(d, arq, txt, tp);
        }
        if (!regravando) GravarDuracoes(d); /* as durações entram uma vez por sessão */
        if (g_Geral.gravar_referencia) {
            /* a referência entra também no "salvar de novo" (o técnico pode marcar o TRIÂNGULO só na 2ª vez): R2 */
            int ref = GravarReferencia(d);
            bancada_texto_anexar(resumo, max, &rpos, "%s: referência do cálculo %s\n", d == D_CARTAO ? "Cartão" : "Pendrive/HD",
                                 ref ? "gravada" : (ReferenciaGravavel() ? "NÃO gravada (o REFERENCIAS.CSV não coube ou não gravou)" : "não gravada (cálculo não medido ou instável)"));
        }
        /* o índice por último (regravação segura); se não couber, fica o velho, inteiro, e a sessão está gravada na pasta */
        if (LerIndice(d, s_ind, sizeof s_ind) >= 0 && AtualizarIndice(s_ind, sizeof s_ind, id, sessao, data_curta, laudo1))
            bom = bom && GravarSeguro(d, "INDICE.CSV", s_ind, (int)strlen(s_ind));
        else {
            bom = 0;
            bancada_texto_anexar(resumo, max, &rpos, "O INDICE.CSV não coube (mais de %d KB): a sessão foi gravada, o índice não.\n", IND_MAX / 1024);
        }
        gravados[d] = bom;
        char c[200];
        Caminho(d, rel, c, sizeof c);
        bancada_texto_anexar(resumo, max, &rpos, "%s: %s em %s%s\n", d == D_CARTAO ? "Cartão (slot 1)" : "Pendrive/HD", bom ? "gravado" : "FALHOU", d == D_CARTAO ? "mc0:" : "", c);
        Bancada_Log("PS2ENGINE:BANCADA SALVAR %s %s %s%s", d == D_CARTAO ? "cartao" : "grande", bom ? "OK" : "FAIL", d == D_CARTAO ? "mc0:" : "", c);
    }
    Bancada_Log("PS2ENGINE:BANCADA SESSAO id=%s numero=%d %s laudo_itens=%d%s", id, sessao, g_Fila.cancelada ? "parcial" : "completa", n_itens,
                regravando ? " (regravada)" : "");
    if (gravados[0] || gravados[1]) {
        if (!regravando) s_sessao_dest[0] = s_sessao_dest[1] = 0; /* uma sessão nova: só os destinos de agora a têm */
        s_sessao_gravada = sessao;
        snprintf(s_sessao_id, sizeof s_sessao_id, "%s", id);
        for (int d = 0; d < 2; d++)
            if (gravados[d]) s_sessao_dest[d] = 1;
    }
    return gravados[0] || gravados[1];
}

void Bancada_RelatorioNovaSessao(void)
{
    s_sessao_gravada = 0;
    s_sessao_id[0] = 0;
    s_sessao_dest[0] = s_sessao_dest[1] = 0;
}

int Bancada_TesteOrigem(char *msg, int max)
{
    /* a origem de cada aparelho e o caminho no cartão sempre dentro de /BANCADA */
    static const struct {
        const char *argv0;
        int tipo;
    } casos[] = { { "mass:/APPS/BANCADA/BANCADA.ELF", ORIGEM_PENDRIVE }, { "mass0:/BANCADA.ELF", ORIGEM_PENDRIVE }, { "hdd0:+OPL/BANCADA.ELF", ORIGEM_HD },
                  { "pfs0:/APPS/BANCADA.ELF", ORIGEM_HD }, { "smb0:BANCADA.ELF", ORIGEM_REDE }, { "cdrom0:\\BANCADA.ELF;1", ORIGEM_DISCO },
                  { "mc0:/BOOT/BANCADA.ELF", ORIGEM_CARTAO }, { "host:BANCADA.ELF", ORIGEM_HOST } };
    char guardada[160];
    int tipo_guardado = g_Med.origem_tipo;
    memcpy(guardada, g_Med.origem, sizeof guardada);
    int certo = 1, pos = 0;
    msg[0] = 0;
    for (unsigned i = 0; i < sizeof casos / sizeof casos[0]; i++) {
        Bancada_Origem(casos[i].argv0);
        if (g_Med.origem_tipo != casos[i].tipo) {
            certo = 0;
            bancada_texto_anexar(msg, max, &pos, "%s deu %d; ", casos[i].argv0, g_Med.origem_tipo);
        }
    }
    memcpy(g_Med.origem, guardada, sizeof guardada);
    g_Med.origem_tipo = tipo_guardado;
    char c[200];
    if (!Caminho(D_CARTAO, "CONSOLES/X/LAUDO.TXT", c, sizeof c) || strncmp(c, "/BANCADA/", 9) != 0) certo = 0;
    if (Caminho(D_CARTAO, "../CFG/x", c, sizeof c) || Caminho(D_CARTAO, "/CFG", c, sizeof c)) certo = 0;
    if (certo) bancada_texto_anexar(msg, max, &pos, "8 origens certas; caminho do cartao em /BANCADA; '..' e '/' recusados");
    return certo;
}
