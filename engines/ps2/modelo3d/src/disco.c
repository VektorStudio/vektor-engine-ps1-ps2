#include "disco.h"

#include <stdio.h>
#include <string.h>
#include <fcntl.h>
#include <unistd.h>
#include <kernel.h>
#include <sifrpc.h>
#include <loadfile.h>
#include <timer.h>
#include "usb.h"

/* a raiz dos arquivos (item 55, E6): o disco (o padrão) ou a pasta do ELF */
static char s_raiz[160] = "cdrom0:\\";
static int s_pasta; /* 1 = a pasta do ELF (nomes com "/" e sem o ";1") */
static char s_erro_usb[400];

/* a raiz de um argv[0]: o aparelho e as pastas até a última barra ("mass:/APPS/X/JOGO.ELF" -> "mass:/APPS/X/"; sem barra,
 * só o aparelho: "host:jogo.elf" -> "host:"). Devolve 1 = pasta; 0 = o disco (cdrom0:); -1 = sem aparelho. */
static int RaizDe(const char *argv0, char *raiz, int max)
{
    if (!argv0 || !*argv0) return -1;
    if (strncmp(argv0, "cdrom", 5) == 0) {
        snprintf(raiz, (size_t)max, "cdrom0:\\");
        return 0;
    }
    const char *dois = strchr(argv0, ':');
    if (!dois) return -1;
    const char *fim = dois + 1;
    for (const char *c = dois + 1; *c; c++)
        if (*c == '/' || *c == '\\') fim = c + 1;
    int n = (int)(fim - argv0);
    if (n + 1 > max) return -1;
    memcpy(raiz, argv0, (size_t)n);
    raiz[n] = 0;
    return 1;
}

/* "PASTA/ARQ.EXT" -> "cdrom0:\PASTA\ARQ.EXT;1" (o nome ISO9660 com a versão) ou, numa pasta, a raiz + "PASTA/ARQ.EXT"
 * (as mesmas maiúsculas da ISO: o ps1cli ps2 opl grava os nomes assim; a barra é a que a raiz usa) */
static int CaminhoNa(char *out, int max, const char *raiz, int pasta, const char *caminho)
{
    int n = (int)strlen(raiz), k = (int)strlen(caminho);
    if (n + k + 3 > max) return 0;
    memcpy(out, raiz, (size_t)n);
    char barra = '/';
    if (!pasta) barra = '\\';
    else if (n > 0 && raiz[n - 1] == '\\') barra = '\\';
    for (int i = 0; i < k; i++) {
        char c = caminho[i];
        if (c == '/' || c == '\\') c = barra;
        else if (c >= 'a' && c <= 'z') c = (char)(c - 'a' + 'A');
        out[n++] = c;
    }
    if (pasta) out[n] = 0;
    else memcpy(out + n, ";1", 3);
    return 1;
}

static int Caminho(char *out, int max, const char *caminho) { return CaminhoNa(out, max, s_raiz, s_pasta, caminho); }

int Disco_Caminho(char *out, int max, const char *caminho) { return Caminho(out, max, caminho); }

int Disco_NoDisco(const char *origem) { return origem && strncmp(origem, "cdrom0:", 7) == 0; }

int Disco_Origem(const char *argv0)
{
    char r[sizeof s_raiz];
    int t = RaizDe(argv0, r, sizeof r);
    if (t < 0) return 0;
    memcpy(s_raiz, r, sizeof r);
    s_pasta = t;
    return 1;
}

int Disco_NaPasta(void) { return s_pasta; }
const char *Disco_Raiz(void) { return s_raiz; }
const char *Disco_ErroUsb(void) { return s_erro_usb; }

#ifdef PS2_ASSETS_DISCO
/* a pilha USB de armazenamento do ps2sdk (AFL-2.0), dentro do ELF só no build do disco (Makefile) */
extern unsigned char bdm_irx[], bdmfs_fatfs_irx[], usbmass_bd_irx[];
extern unsigned int size_bdm_irx, size_bdmfs_fatfs_irx, size_usbmass_bd_irx;
#endif

static int Abre(const char *arquivo)
{
    char c[200];
    if (!Caminho(c, sizeof c, arquivo)) return 0;
    int fd = open(c, O_RDONLY);
    if (fd < 0) return 0;
    close(fd);
    return 1;
}

int Disco_PrepararPasta(const char *arquivo_prova)
{
    s_erro_usb[0] = 0;
    if (Abre(arquivo_prova)) return 1;
    if (strncmp(s_raiz, "mass", 4) != 0) {
        snprintf(s_erro_usb, sizeof s_erro_usb, "%s%s nao abriu (fora do mass:, a engine nao carrega driver)", s_raiz, arquivo_prova);
        return 0;
    }
#ifdef PS2_ASSETS_DISCO
    /* o usbd (o da engine, ou o do loader já no IOP) e o armazenamento em bloco por cima dele */
    int u = Usb_Iniciar();
    const struct {
        const char *nome;
        unsigned char *irx;
        unsigned int *tam;
    } mods[] = { { "bdm.irx", bdm_irx, &size_bdm_irx },
                 { "bdmfs_fatfs.irx", bdmfs_fatfs_irx, &size_bdmfs_fatfs_irx },
                 { "usbmass_bd.irx", usbmass_bd_irx, &size_usbmass_bd_irx } };
    for (unsigned k = 0; k < sizeof mods / sizeof mods[0]; k++) {
        int r = 0, id = SifExecModuleBuffer(mods[k].irx, *mods[k].tam, 0, NULL, &r);
        if (id < 0 || r < 0) {
            snprintf(s_erro_usb, sizeof s_erro_usb, "%s nao carregou (id %d, resultado %d; o usbd: %d)", mods[k].nome, id, r, u);
            return 0;
        }
    }
    /* o pendrive leva um tempo para se apresentar: tenta por até 4 s */
    for (int t = 0; t < 40; t++) {
        if (Abre(arquivo_prova)) return 1;
        u32 t0 = cpu_ticks();
        while (cpu_ticks() - t0 < 29491200u) { /* 100 ms no relógio do EE */
        }
    }
    snprintf(s_erro_usb, sizeof s_erro_usb, "%s%s nao abriu nem com a pilha USB da engine (o usbd: %d)", s_raiz, arquivo_prova, u);
    return 0;
#else
    snprintf(s_erro_usb, sizeof s_erro_usb, "%s%s nao abriu (a pilha USB de armazenamento so vai no build do disco)", s_raiz, arquivo_prova);
    return 0;
#endif
}

int Disco_TesteRaiz(char *msg, int max)
{
    static const struct {
        const char *argv0, *esperado;
        int tipo;
    } casos[] = {
        { "cdrom0:\\JOGO.ELF;1", "cdrom0:\\ASSETS\\PACOTE.BIN;1", 0 },
        { "mass:/APPS/MESHDEPTH/JOGO.ELF", "mass:/APPS/MESHDEPTH/ASSETS/PACOTE.BIN", 1 },
        { "mass0:/APPS/MESH/jogo.elf", "mass0:/APPS/MESH/ASSETS/PACOTE.BIN", 1 },
        { "host:jogo.elf", "host:ASSETS/PACOTE.BIN", 1 },
        { "host:C:\\JOGOS\\MESH\\JOGO.ELF", "host:C:\\JOGOS\\MESH\\ASSETS\\PACOTE.BIN", 1 },
        { "pfs0:/APPS/MESH/JOGO.ELF", "pfs0:/APPS/MESH/ASSETS/PACOTE.BIN", 1 },
    };
    int certos = 0, n = (int)(sizeof casos / sizeof casos[0]);
    char raiz[160], c[200] = "", ruim[200] = "";
    for (int i = 0; i < n; i++) {
        int t = RaizDe(casos[i].argv0, raiz, sizeof raiz);
        if (t == casos[i].tipo && CaminhoNa(c, sizeof c, raiz, t, "assets/pacote.bin") && strcmp(c, casos[i].esperado) == 0) certos++;
        else if (!ruim[0]) snprintf(ruim, sizeof ruim, "; errado: %s -> %s", casos[i].argv0, c);
    }
    int sem = RaizDe("jogo.elf", raiz, sizeof raiz) < 0 && RaizDe("", raiz, sizeof raiz) < 0;
    snprintf(msg, (size_t)max, "%d de %d argv[0] com a raiz certa (cdrom0:, mass:, mass0:, host:, host com C:\\, pfs0:); sem aparelho recusado: %d%s",
             certos, n, sem, ruim);
    return certos == n && sem;
}

int Disco_Tamanho(const char *caminho)
{
    char c[200];
    if (!Caminho(c, sizeof c, caminho)) return DISCO_ERRO_ABRIR;
    int fd = open(c, O_RDONLY);
    if (fd < 0) return DISCO_ERRO_ABRIR;
    int t = (int)lseek(fd, 0, SEEK_END);
    close(fd);
    return t < 0 ? DISCO_ERRO_LER : t;
}

int Disco_Ler(const char *caminho, void *dados, int max)
{
    char c[200];
    if (!Caminho(c, sizeof c, caminho)) return DISCO_ERRO_ABRIR;
    return Disco_LerArquivo(c, dados, max);
}

/* EF4 (21/11/2026): o erro de leitura do DVD. O arquivo que abriu e não leu inteiro tenta de novo 3 vezes, com o aviso
 * na tela. O que não abre volta na hora, como antes, sem consultar o leitor: o gate de 21/11 mostrou que consultar o
 * estado do leitor (o sceCdInit e o sceCdStatus) a cada arquivo que não existe parava as rodadas pelo disco. A tampa
 * aberta (o sceCdStatus) fica para o teste no console (pendente no EF4). */
#define DISCO_TENTATIVAS 3
static void (*s_aviso)(const char *, const char *);
void Disco_AvisoFuncao(void (*f)(const char *, const char *)) { s_aviso = f; }
static void (*s_batida)(void);
void Disco_BatidaFuncao(void (*f)(void)) { s_batida = f; }

#define DISCO_PEDACO (256 * 1024) /* ~0,25 s pelo pendrive (USB 1.1): a vigia de trava ouve a batida a cada pedaço */

/* Lê n bytes em pedaços, batendo a cada um. Devolve o que leu. */
static int LerPedacos(int fd, char *dados, int n)
{
    int lido = 0;
    while (lido < n) {
        int pedir = n - lido > DISCO_PEDACO ? DISCO_PEDACO : n - lido;
        int k = (int)read(fd, dados + lido, (size_t)pedir);
        if (k <= 0) break;
        lido += k;
        if (s_batida) s_batida();
    }
    return lido;
}

static void Espera(u32 ms)
{
    u32 t0 = cpu_ticks();
    while (cpu_ticks() - t0 < ms * 294912u) {
    }
}

static int LerArquivoUma(const char *c, void *dados, int max);

int Disco_LerArquivo(const char *c, void *dados, int max)
{
    int r = LerArquivoUma(c, dados, max);
    if (r != DISCO_ERRO_LER || strncmp(c, "cdrom", 5) != 0) return r; /* só o erro no meio da leitura do DVD tenta de novo */
    for (int t = 0; t < DISCO_TENTATIVAS && r == DISCO_ERRO_LER; t++) {
        if (s_aviso) s_aviso("ERRO DE LEITURA DO DISCO", "TENTANDO DE NOVO...");
        printf("PS2ENGINE:DISCO erro de leitura em %s (tentativa %d)\n", c, t + 1);
        Espera(500);
        r = LerArquivoUma(c, dados, max);
    }
    return r;
}

static int LerArquivoUma(const char *c, void *dados, int max)
{
    int fd = open(c, O_RDONLY);
    if (fd < 0) return DISCO_ERRO_ABRIR;
    int t = (int)lseek(fd, 0, SEEK_END);
    if (t < 0 || lseek(fd, 0, SEEK_SET) != 0) {
        close(fd);
        return DISCO_ERRO_LER;
    }
    if (t > max) {
        close(fd);
        return DISCO_GRANDE;
    }
    int lido = LerPedacos(fd, (char *)dados, t);
    close(fd);
    return lido == t ? t : DISCO_ERRO_LER;
}

/* HE2 etapa 3 (28/11/2026): três leitores do disco ao mesmo tempo (o jogo, a voz em fluxo e a sala vizinha em segundo
 * plano): a leitura de um pedaço é uma de cada vez. A trava nasce na 1ª leitura (o boot, antes de qualquer thread). */
static int s_trava = -1;

static void Travar(void)
{
    if (s_trava < 0) {
        ee_sema_t s = { .init_count = 1, .max_count = 1, .option = 0 };
        s_trava = CreateSema(&s);
    }
    if (s_trava >= 0) WaitSema(s_trava);
}

static void Soltar(void)
{
    if (s_trava >= 0) SignalSema(s_trava);
}

static int LerParte(const char *c, int inicio, void *dados, int n)
{
    int fd = open(c, O_RDONLY);
    if (fd < 0) return DISCO_ERRO_ABRIR;
    if ((int)lseek(fd, inicio, SEEK_SET) != inicio) {
        close(fd);
        return DISCO_ERRO_LER;
    }
    int lido = LerPedacos(fd, (char *)dados, n);
    close(fd);
    return lido == n ? n : DISCO_ERRO_LER;
}

int Disco_LerParte(const char *caminho, int inicio, void *dados, int n)
{
    char c[200];
    if (!Caminho(c, sizeof c, caminho) || inicio < 0 || n < 0) return DISCO_ERRO_ABRIR;
    Travar();
    int r = LerParte(c, inicio, dados, n);
    Soltar();
    return r;
}
