#include "cartao.h"

#include <string.h>
#include <stdio.h>
#include <stdlib.h>
#include <malloc.h>
#include <kernel.h>
#include <sifrpc.h>
#include <loadfile.h>
#include <libmc.h>
#include "icone_ia.h"

/* os modos de abrir arquivo do IOP (ps2sdk iop/include/sys/fcntl.h), que o MCSERV usa */
#define IOP_O_RDONLY 0x0001
#define IOP_O_WRONLY 0x0002
#define IOP_O_CREAT 0x0200
#define IOP_O_TRUNC 0x0400

typedef struct {
    char magia[4]; /* "PS2S" */
    unsigned int versao, tamanho, soma;
} Cabecalho;

/*
 * P32 (12/11/2026, a análise Reversa, B13): o save à prova de desligamento. Cada save são duas cópias, A (o nome de
 * sempre: os saves de antes, da versão 1, continuam lidos como a cópia A) e B (o nome com um "B"), gravadas alternadas:
 * a gravação vai para a cópia inválida ou a mais velha, com a sequência seguinte, e é relida para conferir; a carga fica
 * com a válida de maior sequência. Um desligamento (ou o cartão tirado) no meio estraga só a cópia que estava sendo
 * escrita. O cabeçalho da versão 2 leva a sequência e o complemento dela (o cabeçalho rasgado não passa); a soma FNV-1a
 * dos dados continua. O custo: o dobro do arquivo de dados por save (o ícone não se repete).
 */
typedef struct {
    char magia[4]; /* "PS2S" */
    unsigned int versao, tamanho, soma; /* versao = 2 */
    unsigned int seq, seq_nao;          /* a sequência e ~seq */
    unsigned int livre[2];
} Cabecalho2;
_Static_assert(sizeof(Cabecalho2) == 32, "o cabeçalho da versão 2 tem 32 bytes (múltiplo de 16)");

static unsigned char s_buf[sizeof(Cabecalho2) + CARTAO_MAX] __attribute__((aligned(64)));
/* P32: a leitura das cópias (o s_buf guarda o save que vai ser gravado). No heap, só enquanto o save ou a carga anda:
 * 8 KB static a mais derrubam o TEXGS e o texto do disco do Farol no Play! (docs/notas_de_campo/ps2-play-texgs.md) */
#define LER_TAM ((int)sizeof(Cabecalho2) + CARTAO_MAX)
static unsigned char *s_ler;
static void LerSoltar(void)
{
    free(s_ler);
    s_ler = 0;
}
static int s_pronto;
static int s_copia_recuperada;

static unsigned int Fnv1a(const unsigned char *p, int n)
{
    unsigned int h = 2166136261u;
    for (int i = 0; i < n; i++) {
        h ^= p[i];
        h *= 16777619u;
    }
    return h;
}

/* espera a operação do libmc e devolve o resultado */
static int Esperar(void)
{
    int cmd, r;
    mcSync(0, &cmd, &r);
    return r;
}

static void Caminho(char *out, int max, const char *nome) { snprintf(out, (size_t)max, "%s/%.40s", CARTAO_PASTA, nome); }

/* P32: o nome da cópia B (o nome com um "B" no fim, ou a última letra trocada por "B" no nome de 31 letras) */
#define CARTAO_NOME_MAX 31
static void NomeB(char *out, int max, const char *nome)
{
    snprintf(out, (size_t)max, "%s", nome);
    int n = (int)strlen(out);
    if (n < CARTAO_NOME_MAX && n + 1 < max) {
        out[n] = 'B';
        out[n + 1] = 0;
    } else if (n > 0) {
        out[n - 1] = out[n - 1] == 'B' ? 'C' : 'B';
    }
}

/* P32: a sequência do save lido (lido bytes em b) se ele vale: 0 = versão 1 (de antes) que vale; -1 = estragado. *ofs e
 * *tam dão onde estão os dados. */
static int SeqValida(const unsigned char *b, int lido, int *ofs, int *tam)
{
    if (lido < (int)sizeof(Cabecalho) || memcmp(b, "PS2S", 4) != 0) return -1;
    const Cabecalho *c = (const Cabecalho *)b;
    int seq, o;
    if (c->versao == 1) {
        o = (int)sizeof(Cabecalho);
        seq = 0;
    } else if (c->versao == 2 && lido >= (int)sizeof(Cabecalho2)) {
        const Cabecalho2 *d = (const Cabecalho2 *)b;
        if (d->seq_nao != ~d->seq || d->seq == 0u || d->seq > 0x7FFFFFFFu) return -1;
        o = (int)sizeof(Cabecalho2);
        seq = (int)d->seq;
    } else {
        return -1;
    }
    if (c->tamanho > CARTAO_MAX || o + (int)c->tamanho != lido) return -1;
    if (Fnv1a(b + o, (int)c->tamanho) != c->soma) return -1;
    if (ofs) *ofs = o;
    if (tam) *tam = (int)c->tamanho;
    return seq;
}

int Cartao_CopiaRecuperada(void) { return s_copia_recuperada; }

int Cartao_Iniciar(void)
{
#ifdef PS2_MULTITAP
    /* com o multitap (item 55, E3) o controle usa o XSIO2MAN: o cartão vai pelos módulos X da ROM (o MCMAN antigo precisa
     * do SIO2MAN antigo e trava o IOP) e o libmc no modo XMC */
    if (SifLoadModule("rom0:XMCMAN", 0, NULL) < 0) return 0;
    if (SifLoadModule("rom0:XMCSERV", 0, NULL) < 0) return 0;
    if (mcInit(MC_TYPE_XMC) < 0) return 0;
#else
    if (SifLoadModule("rom0:MCMAN", 0, NULL) < 0) return 0;
    if (SifLoadModule("rom0:MCSERV", 0, NULL) < 0) return 0;
    if (mcInit(MC_TYPE_MC) < 0) return 0;
#endif
    s_pronto = 1;
    return 1;
}

int Cartao_Livre(void)
{
    int tipo = 0, livre = 0, formatado = 0;
    if (!s_pronto) return CARTAO_SEM_CARTAO;
    mcGetInfo(0, 0, &tipo, &livre, &formatado);
    int r = Esperar();
    if ((r != 0 && r != -1) || tipo != MC_TYPE_PS2 || !formatado) return CARTAO_SEM_CARTAO; /* -1 = cartão trocado, ainda vale */
    return livre;
}

/* ------------------------------------------------------------------ o save sem travar e o ícone da BIOS
 *
 * O save anda um passo por quadro (Cartao_Passo): cada passo pede uma operação ao libmc e confere com mcSync(MC_NOWAIT)
 * se ela acabou, sem esperar. Na 1ª gravação de cada sessão (e depois de trocar o cartão), a pasta ganha o icon.sys (o título e as luzes do navegador da
 * BIOS) e o JOGO.ICN (o modelo 3D, do icone_ia.c). */

enum {
    P_LIVRE, P_INFO, P_MKDIR, P_SYS_ABRE, P_SYS_GRAVA, P_SYS_FECHA, P_ICN_ABRE, P_ICN_GRAVA, P_ICN_FECHA, P_DEL_ABRE, P_DEL_GRAVA, P_DEL_FECHA,
    /* P32: as duas cópias lidas antes (qual recebe a gravação) e a gravada relida depois */
    P_LA_ABRE, P_LA_LE, P_LA_FECHA, P_LB_ABRE, P_LB_LE, P_LB_FECHA,
    P_ABRE, P_GRAVA, P_FECHA, P_CONF_ABRE, P_CONF_LE, P_CONF_FECHA
};
#define ICN_PEDACO 8192

static mcIcon s_icone __attribute__((aligned(64)));
_Static_assert(sizeof(mcIcon) == 964, "o icon.sys tem 964 bytes");
_Static_assert(sizeof(Cabecalho) % 16 == 0, "o cabeçalho do save vai junto dos dados alinhados");
static int s_passo = P_LIVRE, s_so_icone, s_tam_save, s_fd, s_ofs, s_resultado;
/* o ícone já foi gravado neste cartão nesta sessão: na 1ª vez ele é sempre regravado (outro jogo feito com a engine pode
 * ter deixado o dele na mesma pasta) e de novo quando o cartão é trocado */
static int s_icone_ok;
static char s_nome[40]; /* o nome do save (o caminho inteiro cabe nos 64 do Caminho) */
/* P32: o nome da cópia B, as sequências lidas (-1 = não existe ou estragada), a cópia que recebe a gravação (1 = B), se
 * já caiu para a A (sem espaço para criar a B) e a sequência nova */
static char s_nome_b[40];
static int s_seq_a, s_seq_b, s_alvo_b, s_tentou_a, s_seq_nova, s_conf;

static void MontarIconSys(void)
{
    memset(&s_icone, 0, sizeof s_icone);
    memcpy(s_icone.head, "PS2D", 4);
    s_icone.type = MCICON_TYPE_SAVED_DATA;
    s_icone.nlOffset = (unsigned short)g_IconeQuebra;
    s_icone.trans = 0x60;
    /* o fundo (os 4 cantos, de cima para baixo) e as 3 luzes + o ambiente: os valores do icon.sys de referência da Sony */
    static const int fundo[4][4] = { { 40, 40, 90, 0 }, { 40, 40, 90, 0 }, { 10, 10, 30, 0 }, { 10, 10, 30, 0 } };
    static const float dir[3][4] = { { 0.5f, 0.5f, 0.5f, 0 }, { 0.0f, 0.4f, -1.0f, 0 }, { -0.5f, -0.5f, 0.5f, 0 } };
    static const float cor[3][4] = { { 0.48f, 0.48f, 0.43f, 0 }, { 0.26f, 0.33f, 0.5f, 0 }, { 0.14f, 0.14f, 0.38f, 0 } };
    memcpy(s_icone.bgCol, fundo, sizeof fundo);
    memcpy(s_icone.lightDir, dir, sizeof dir);
    memcpy(s_icone.lightCol, cor, sizeof cor);
    s_icone.lightAmbient[0] = s_icone.lightAmbient[1] = s_icone.lightAmbient[2] = 0.24f;
    memcpy(s_icone.title, g_IconeTitulo, sizeof s_icone.title);
    strcpy((char *)s_icone.view, CARTAO_ICONE);
    strcpy((char *)s_icone.copy, CARTAO_ICONE);
    strcpy((char *)s_icone.del, g_IconeApagarTam > 0 ? CARTAO_ICONE_APAGAR : CARTAO_ICONE);
}

/* pede a operação do passo atual ao libmc */
static void Pedir(void)
{
    char caminho[64];
    switch (s_passo) {
    case P_INFO: {
        static int tipo, livre, formatado;
        mcGetInfo(0, 0, &tipo, &livre, &formatado);
        break;
    }
    case P_MKDIR: mcMkDir(0, 0, CARTAO_PASTA); break;
    case P_SYS_ABRE: Caminho(caminho, sizeof caminho, "icon.sys"); mcOpen(0, 0, caminho, IOP_O_WRONLY | IOP_O_CREAT | IOP_O_TRUNC); break;
    case P_SYS_GRAVA: mcWrite(s_fd, &s_icone, (int)sizeof s_icone); break;
    case P_ICN_ABRE: Caminho(caminho, sizeof caminho, CARTAO_ICONE); mcOpen(0, 0, caminho, IOP_O_WRONLY | IOP_O_CREAT | IOP_O_TRUNC); break;
    case P_ICN_GRAVA: {
        int n = g_IconeIcnTam - s_ofs > ICN_PEDACO ? ICN_PEDACO : g_IconeIcnTam - s_ofs;
        mcWrite(s_fd, (void *)(g_IconeIcn + s_ofs), n);
        break;
    }
    case P_DEL_ABRE: Caminho(caminho, sizeof caminho, CARTAO_ICONE_APAGAR); mcOpen(0, 0, caminho, IOP_O_WRONLY | IOP_O_CREAT | IOP_O_TRUNC); break;
    case P_DEL_GRAVA: {
        int n = g_IconeApagarTam - s_ofs > ICN_PEDACO ? ICN_PEDACO : g_IconeApagarTam - s_ofs;
        mcWrite(s_fd, (void *)(g_IconeApagar + s_ofs), n);
        break;
    }
    case P_LA_ABRE: Caminho(caminho, sizeof caminho, s_nome); mcOpen(0, 0, caminho, IOP_O_RDONLY); break;
    case P_LB_ABRE: Caminho(caminho, sizeof caminho, s_nome_b); mcOpen(0, 0, caminho, IOP_O_RDONLY); break;
    case P_LA_LE: case P_LB_LE: case P_CONF_LE: mcRead(s_fd, s_ler, LER_TAM); break;
    case P_ABRE:
        Caminho(caminho, sizeof caminho, s_alvo_b ? s_nome_b : s_nome);
        mcOpen(0, 0, caminho, IOP_O_WRONLY | IOP_O_CREAT | IOP_O_TRUNC);
        break;
    case P_CONF_ABRE: Caminho(caminho, sizeof caminho, s_alvo_b ? s_nome_b : s_nome); mcOpen(0, 0, caminho, IOP_O_RDONLY); break;
    case P_GRAVA: mcWrite(s_fd, s_buf, (int)sizeof(Cabecalho2) + s_tam_save); break;
    case P_SYS_FECHA: case P_ICN_FECHA: case P_DEL_FECHA: case P_FECHA: case P_LA_FECHA: case P_LB_FECHA: case P_CONF_FECHA:
        mcClose(s_fd);
        break;
    }
}

static void Ir(int passo)
{
    s_passo = passo;
    if (passo != P_LIVRE) Pedir();
}

static void Acabar(int resultado)
{
    s_resultado = resultado;
    s_passo = P_LIVRE;
    LerSoltar();
}

/* P32: com as duas cópias lidas, a que recebe a gravação (a inválida ou a mais velha) e a sequência seguinte */
static void Escolher(void)
{
    int maior = s_seq_a > s_seq_b ? s_seq_a : s_seq_b;
    s_seq_nova = maior < 0 ? 1 : maior + 1;
    s_alvo_b = s_seq_a < 0 ? 0 : s_seq_b < 0 ? 1 : (s_seq_a <= s_seq_b ? 0 : 1);
    Cabecalho2 *c = (Cabecalho2 *)s_buf;
    c->seq = (unsigned int)s_seq_nova;
    c->seq_nao = ~c->seq;
    Ir(P_ABRE);
}

/* a operação do passo atual acabou com o resultado r: o próximo passo */
static void Avancar(int r)
{
    switch (s_passo) {
    case P_LA_ABRE: if (r < 0) { s_seq_a = -1; Ir(P_LB_ABRE); } else { s_fd = r; Ir(P_LA_LE); } break;
    case P_LA_LE: s_seq_a = SeqValida(s_ler, r, 0, 0); Ir(P_LA_FECHA); break;
    case P_LA_FECHA: Ir(P_LB_ABRE); break;
    case P_LB_ABRE: if (r < 0) { s_seq_b = -1; Escolher(); } else { s_fd = r; Ir(P_LB_LE); } break;
    case P_LB_LE: s_seq_b = SeqValida(s_ler, r, 0, 0); Ir(P_LB_FECHA); break;
    case P_LB_FECHA: Escolher(); break;
    case P_INFO:
        if (r == -1) s_icone_ok = 0; /* -1 = o cartão foi trocado */
        Ir(r == 0 || r == -1 ? P_MKDIR : P_LIVRE);
        if (s_passo == P_LIVRE) Acabar(CARTAO_SEM_CARTAO);
        break;
    case P_MKDIR:
        if (r != 0 && r != -4) Acabar(CARTAO_ERRO_ES);
        else if (!s_icone_ok) Ir(P_SYS_ABRE);
        else if (s_so_icone) Acabar(0);
        else Ir(P_LA_ABRE); /* P32: as duas cópias primeiro */
        break;
    case P_SYS_ABRE: if (r < 0) Acabar(CARTAO_ERRO_ES); else { s_fd = r; Ir(P_SYS_GRAVA); } break;
    case P_SYS_GRAVA: if (r != (int)sizeof s_icone) Acabar(CARTAO_ERRO_ES); else Ir(P_SYS_FECHA); break;
    case P_SYS_FECHA: Ir(P_ICN_ABRE); break;
    case P_ICN_ABRE: if (r < 0) Acabar(CARTAO_ERRO_ES); else { s_fd = r; s_ofs = 0; Ir(P_ICN_GRAVA); } break;
    case P_ICN_GRAVA:
        if (r <= 0) {
            Acabar(CARTAO_ERRO_ES);
            break;
        }
        s_ofs += r;
        if (s_ofs < g_IconeIcnTam) Ir(P_ICN_GRAVA);
        else Ir(P_ICN_FECHA);
        break;
    case P_ICN_FECHA:
        if (g_IconeApagarTam > 0) {
            Ir(P_DEL_ABRE);
            break;
        }
        s_icone_ok = 1;
        if (s_so_icone) Acabar(0);
        else Ir(P_LA_ABRE);
        break;
    case P_DEL_ABRE: if (r < 0) Acabar(CARTAO_ERRO_ES); else { s_fd = r; s_ofs = 0; Ir(P_DEL_GRAVA); } break;
    case P_DEL_GRAVA:
        if (r <= 0) {
            Acabar(CARTAO_ERRO_ES);
            break;
        }
        s_ofs += r;
        if (s_ofs < g_IconeApagarTam) Ir(P_DEL_GRAVA);
        else Ir(P_DEL_FECHA);
        break;
    case P_DEL_FECHA:
        s_icone_ok = 1;
        if (s_so_icone) Acabar(0);
        else Ir(P_LA_ABRE);
        break;
    case P_ABRE:
        if (r >= 0) {
            s_fd = r;
            Ir(P_GRAVA);
        } else if (s_alvo_b && !s_tentou_a) {
            /* P32: não deu para criar a cópia B (o cartão cheio): grava na A, como antes (melhor uma cópia que nenhuma) */
            s_alvo_b = 0;
            s_tentou_a = 1;
            Ir(P_ABRE);
        } else {
            Acabar(CARTAO_ERRO_ES);
        }
        break;
    case P_GRAVA: s_ofs = r; Ir(P_FECHA); break;
    case P_FECHA:
        if (s_ofs == (int)sizeof(Cabecalho2) + s_tam_save && r == 0) Ir(P_CONF_ABRE);
        else Acabar(CARTAO_ERRO_ES);
        break;
    /* P32: a gravação só "existe" depois de relida e conferida; se falhar, a outra cópia continua valendo */
    case P_CONF_ABRE: if (r < 0) Acabar(CARTAO_ERRO_ES); else { s_fd = r; Ir(P_CONF_LE); } break;
    case P_CONF_LE: s_conf = SeqValida(s_ler, r, 0, 0); Ir(P_CONF_FECHA); break;
    case P_CONF_FECHA: Acabar(s_conf == s_seq_nova ? s_tam_save : CARTAO_ERRO_ES); break;
    }
}

static int Comecar(const char *nome, const void *dados, int tamanho, int so_icone)
{
    if (s_passo != P_LIVRE) return CARTAO_OCUPADO;
    if (!s_pronto) return CARTAO_SEM_CARTAO;
    if (tamanho < 0 || tamanho > CARTAO_MAX) return CARTAO_GRANDE;
    s_so_icone = so_icone;
    if (!so_icone) {
        s_ler = (unsigned char *)memalign(64, (size_t)LER_TAM);
        if (!s_ler) return CARTAO_ERRO_ES;
        /* P32: o cabeçalho da versão 2; a sequência entra no Escolher, depois de lidas as duas cópias */
        Cabecalho2 *c = (Cabecalho2 *)s_buf;
        memset(c, 0, sizeof *c);
        memcpy(c->magia, "PS2S", 4);
        c->versao = 2;
        c->tamanho = (unsigned int)tamanho;
        c->soma = Fnv1a((const unsigned char *)dados, tamanho);
        memcpy(s_buf + sizeof(Cabecalho2), dados, (size_t)tamanho);
        snprintf(s_nome, sizeof s_nome, "%s", nome);
        NomeB(s_nome_b, sizeof s_nome_b, s_nome);
        s_tam_save = tamanho;
        s_tentou_a = 0;
    }
    MontarIconSys();
    s_resultado = CARTAO_OCUPADO;
    Ir(P_INFO);
    return 0;
}

int Cartao_SalvarComecar(const char *nome, const void *dados, int tamanho) { return Comecar(nome, dados, tamanho, 0); }

const char *Cartao_Mensagem(int codigo)
{
    switch (codigo) {
    case CARTAO_SEM_CARTAO: return "SEM CARTAO DE MEMORIA (PS2) FORMATADO NA ENTRADA 1";
    case CARTAO_NAO_EXISTE: return "NENHUM JOGO SALVO NO CARTAO";
    case CARTAO_CORROMPIDO: return "O JOGO SALVO ESTA DANIFICADO";
    case CARTAO_ERRO_ES: return "NAO FOI POSSIVEL GRAVAR: CARTAO CHEIO OU RETIRADO";
    case CARTAO_GRANDE: return "O JOGO SALVO NAO CABE NO CARTAO";
    case CARTAO_OCUPADO: return "SALVANDO... NAO TIRE O CARTAO DE MEMORIA";
    default: return codigo < 0 ? "ERRO NO CARTAO DE MEMORIA" : "";
    }
}

int Cartao_Passo(void)
{
    if (s_passo == P_LIVRE) return s_resultado;
    int cmd, r;
    if (mcSync(MC_NOWAIT, &cmd, &r) == 1) Avancar(r);
    return s_passo == P_LIVRE ? s_resultado : CARTAO_OCUPADO;
}

/* o mesmo caminho, esperando cada passo (o save comum e o ícone antes do REGISTRO.TXT) */
static int Terminar(void)
{
    while (s_passo != P_LIVRE) {
        int cmd, r;
        mcSync(MC_WAIT, &cmd, &r);
        Avancar(r);
    }
    return s_resultado;
}

int Cartao_Salvar(const char *nome, const void *dados, int tamanho)
{
    int c = Comecar(nome, dados, tamanho, 0);
    return c < 0 ? c : Terminar();
}

static int Cartao_GarantirIcone(void)
{
    int c = Comecar("", 0, 0, 1);
    return c < 0 ? c : Terminar();
}

int Cartao_LerArquivo(const char *nome, void *dados, int max)
{
    if (Cartao_Livre() < 0) return CARTAO_SEM_CARTAO;
    char caminho[64];
    Caminho(caminho, sizeof caminho, nome);
    mcOpen(0, 0, caminho, IOP_O_RDONLY);
    int fd = Esperar();
    if (fd == -4) return CARTAO_NAO_EXISTE;
    if (fd < 0) return CARTAO_ERRO_ES;
    int total = 0;
    while (total < max) {
        int n = max - total > CARTAO_MAX ? CARTAO_MAX : max - total;
        mcRead(fd, s_buf, n);
        int lido = Esperar();
        if (lido <= 0) break;
        memcpy((unsigned char *)dados + total, s_buf, (size_t)lido);
        total += lido;
        if (lido < n) break;
    }
    mcClose(fd);
    Esperar();
    return total;
}

int Cartao_GravarTexto(const char *nome, const char *texto, int tamanho)
{
    if (tamanho < 0) return CARTAO_GRANDE;
    if (Cartao_Livre() < 0) return CARTAO_SEM_CARTAO;
    Cartao_GarantirIcone();
    mcMkDir(0, 0, CARTAO_PASTA);
    int r = Esperar();
    if (r != 0 && r != -4) return CARTAO_ERRO_ES;
    char caminho[64];
    Caminho(caminho, sizeof caminho, nome);
    mcOpen(0, 0, caminho, IOP_O_WRONLY | IOP_O_CREAT | IOP_O_TRUNC);
    int fd = Esperar();
    if (fd < 0) return CARTAO_ERRO_ES;
    /* em pedaços de CARTAO_MAX pelo buffer alinhado do módulo (o SIF manda da memória alinhada a 64) */
    int total = 0;
    while (total < tamanho) {
        int n = tamanho - total > CARTAO_MAX ? CARTAO_MAX : tamanho - total;
        memcpy(s_buf, texto + total, (size_t)n);
        mcWrite(fd, s_buf, n);
        if (Esperar() != n) break;
        total += n;
    }
    mcClose(fd);
    int fechou = Esperar();
    return total == tamanho && fechou == 0 ? total : CARTAO_ERRO_ES;
}

/* P32: lê o arquivo inteiro para buf (os bytes lidos, CARTAO_NAO_EXISTE ou CARTAO_ERRO_ES) */
static int LerCopia(const char *nome, unsigned char *buf, int max)
{
    char caminho[64];
    Caminho(caminho, sizeof caminho, nome);
    mcOpen(0, 0, caminho, IOP_O_RDONLY);
    int fd = Esperar();
    if (fd == -4) return CARTAO_NAO_EXISTE;
    if (fd < 0) return CARTAO_ERRO_ES;
    mcRead(fd, buf, max);
    int lido = Esperar();
    mcClose(fd);
    Esperar();
    return lido < 0 ? CARTAO_ERRO_ES : lido;
}

int Cartao_Carregar(const char *nome, void *dados, int max)
{
    s_copia_recuperada = 0;
    if (Cartao_Livre() < 0) return CARTAO_SEM_CARTAO;
    if (s_passo != P_LIVRE) return CARTAO_OCUPADO; /* os buffers são os do save que está andando */
    /* P32: as duas cópias (a A no s_buf, a B no s_ler) e a válida de maior sequência */
    char nb[40];
    NomeB(nb, sizeof nb, nome);
    s_ler = (unsigned char *)memalign(64, (size_t)LER_TAM);
    if (!s_ler) return CARTAO_ERRO_ES;
    int la = LerCopia(nome, s_buf, (int)sizeof s_buf), lb = LerCopia(nb, s_ler, LER_TAM);
    int oa = 0, ta = 0, ob = 0, tb = 0;
    int sa = la >= 0 ? SeqValida(s_buf, la, &oa, &ta) : -1, sb = lb >= 0 ? SeqValida(s_ler, lb, &ob, &tb) : -1;
    int usa_b = sb > sa;
    int tam = usa_b ? tb : ta, res;
    if (la == CARTAO_ERRO_ES && lb == CARTAO_ERRO_ES) res = CARTAO_ERRO_ES;
    else if (sa < 0 && sb < 0) res = (la >= 0 || lb >= 0) ? CARTAO_CORROMPIDO : CARTAO_NAO_EXISTE;
    else if (tam > max) res = CARTAO_GRANDE;
    else {
        /* a outra existe e está estragada: a última gravação foi interrompida; o jogo avisa o jogador */
        s_copia_recuperada = usa_b ? (la >= 0 && sa < 0) : (lb >= 0 && sb < 0);
        memcpy(dados, usa_b ? s_ler + ob : s_buf + oa, (size_t)tam);
        res = tam;
    }
    LerSoltar();
    return res;
}

int Cartao_Apagar(const char *nome)
{
    if (!s_pronto) return CARTAO_SEM_CARTAO;
    /* P32: as duas cópias; 0 se alguma foi apagada */
    char nb[40], caminho[64];
    NomeB(nb, sizeof nb, nome);
    int ok = 0, erro = 0;
    for (int k = 0; k < 2; k++) {
        Caminho(caminho, sizeof caminho, k ? nb : nome);
        mcDelete(0, 0, caminho);
        int r = Esperar();
        if (r == 0) ok = 1;
        else if (r != -4) erro = 1;
    }
    return ok ? 0 : (erro ? CARTAO_ERRO_ES : CARTAO_NAO_EXISTE);
}
