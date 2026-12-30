/*
 * Central PRDS (ES16, 19/11/2026): a ferramenta de teste e de diagnóstico do PS2, numa ISO aberta pelo OPL.
 *
 * Parada, a Central só tem a tela, o controle e a rede ligados. As medidas do hardware rodam quando o usuário pede.
 * A lista de jogos junta os do próprio disco (JOGOS.TXT na ISO) e os do PC (pela rede); ao abrir um jogo, a Central
 * fecha tudo e passa a máquina inteira para ele (o salto próprio da memória alta põe o ELF por cima da Central; o jogo
 * da engine zera o IOP e liga a própria rede). Com o argumento PRDS, o jogo da engine manda a telemetria ao PC.
 *
 * Nenhum endereço de rede (IP, máscara, roteador, MAC) aparece na tela, no registro ou no que vai ao PC.
 *
 * Build: make (o console) | make CENTRAL_TESTE=1 (o roteiro do gate, aperta os botões sozinho) | make ENTREGA=1.
 */
#include <tamtypes.h>
#include <kernel.h>
#include <timer.h>
#include <stdio.h>
#include <stdlib.h>
#include <malloc.h>
#include <string.h>
#include <math.h>
#include <fcntl.h>
#include <unistd.h>
#include <sys/stat.h>
#include <dirent.h>
#include <sifrpc.h>
#include <loadfile.h>
#include <iopcontrol.h>
#include <iopheap.h>
#include <sbv_patches.h>
#include <libpad.h>
#include <libmc.h>
#include <libcdvd.h>
#include <graph.h>
#include <gs_psm.h>
#include <delaythread.h>

#include "central_tela.h"
#include "central_rede.h"
#include "central_medidas.h"

#define VERSAO "1.0"
#define TICKS_MS 294912.0f

extern unsigned char usbd_irx[], bdm_irx[], bdmfs_fatfs_irx[], usbmass_bd_irx[];
extern unsigned int size_usbd_irx, size_bdm_irx, size_bdmfs_fatfs_irx, size_usbmass_bd_irx;

static void Log(const char *s)
{
    printf("PS2ENGINE:CENTRAL %s\n", s);
}

/* ------------------------------------------------------------------ o controle */

static char s_padbuf[256] __attribute__((aligned(64)));
static int s_pad_ok;

static u32 PadLer(void)
{
    struct padButtonStatus b;
    if (!s_pad_ok) return 0;
    int st = padGetState(0, 0);
    if (st != PAD_STATE_STABLE && st != PAD_STATE_FINDCTP1) return 0;
    if (padRead(0, 0, &b) == 0) return 0;
    return 0xFFFFu ^ b.btns;
}

/* ------------------------------------------------------------------ os jogos */

enum { ORIGEM_DISCO, ORIGEM_PC };
typedef struct {
    char nome[REDE_NOME_MAX];
    int bytes, origem;
} Jogo;
#define JOGOS_MAX 48
static Jogo s_jogos[JOGOS_MAX];
static int s_njogos, s_njogos_disco;

/* O disco, lido ANTES de zerar o IOP (o 1º teste no SCPH-90006, 19/11: o jogo [disco] não abriu). Aberta pelo OPL, a ISO
 * é emulada pelos módulos do OPL dentro do IOP, e zerar o IOP apaga a emulação: depois disso o cdrom0: não lê mais a ISO.
 * Então, com o IOP do OPL ainda de pé, a Central guarda na memória o JOGOS.TXT, o PRDS.CFG e os jogos (até 12 MB); para
 * abrir um jogo do disco, a cópia vai para o buffer alto e abre pelo salto próprio (PassarAMaquina). Sem a cópia (o
 * PCSX2 do gate, que tem o disco de verdade), o jogo é lido do cdrom0: na hora. */
#define DISCO_GUARDA_MAX (12 * 1024 * 1024)
static u8 *s_disco_elf[JOGOS_MAX];
static char s_cfg_disco[1024];

static int LerArquivoTodo(const char *caminho, u8 *dst, int max)
{
    int fd = open(caminho, O_RDONLY);
    if (fd < 0) return -1;
    int total = 0;
    while (total < max) {
        int r = read(fd, dst + total, max - total > 65536 ? 65536 : max - total);
        if (r <= 0) break;
        total += r;
    }
    close(fd);
    return total;
}

/* o JOGOS.TXT do disco: uma linha por jogo, "NOME.ELF bytes" (gerado na montagem da ISO). guardar: lê os jogos e o
 * PRDS.CFG para a memória também (antes de zerar o IOP) */
static void LerJogosDoDisco(int guardar)
{
    s_njogos = s_njogos_disco = 0;
    char buf[2048];
    int fd = open("cdrom0:\\JOGOS.TXT;1", O_RDONLY);
    if (fd < 0) {
        Log("JOGOS o disco nao tem o JOGOS.TXT (nenhum jogo dentro da ISO)");
        return;
    }
    int n = read(fd, buf, sizeof buf - 1);
    close(fd);
    if (n <= 0) return;
    buf[n] = 0;
    char *l = strtok(buf, "\r\n");
    while (l && s_njogos < JOGOS_MAX) {
        Jogo *j = &s_jogos[s_njogos];
        if (sscanf(l, "%47s %d", j->nome, &j->bytes) == 2) {
            j->origem = ORIGEM_DISCO;
            s_njogos++;
        }
        l = strtok(NULL, "\r\n");
    }
    s_njogos_disco = s_njogos;
    printf("PS2ENGINE:CENTRAL JOGOS %d jogo(s) dentro do disco\n", s_njogos_disco);
    if (!guardar) return;
    int guardados = 0, soma = 0;
    for (int i = 0; i < s_njogos_disco; i++) {
        Jogo *j = &s_jogos[i];
        if (j->bytes <= 0 || soma + j->bytes > DISCO_GUARDA_MAX) continue;
        u8 *d = (u8 *)memalign(64, (size_t)j->bytes);
        if (!d) continue;
        char c[96];
        snprintf(c, sizeof c, "cdrom0:\\JOGOS\\%.47s;1", j->nome);
        if (LerArquivoTodo(c, d, j->bytes) == j->bytes) {
            s_disco_elf[i] = d;
            soma += j->bytes;
            guardados++;
        } else free(d);
    }
    int nc = LerArquivoTodo("cdrom0:\\PRDS.CFG;1", (u8 *)s_cfg_disco, (int)sizeof s_cfg_disco - 1);
    s_cfg_disco[nc > 0 ? nc : 0] = 0;
    printf("PS2ENGINE:CENTRAL DISCO lido antes de zerar o IOP: %d jogo(s) na memoria (%d KB), PRDS.CFG %s\n", guardados, soma / 1024,
           nc > 0 ? "lido" : "ausente");
}

static void JuntarJogosDoPc(void)
{
    s_njogos = s_njogos_disco;
    for (int i = 0; i < Rede_ListaN() && s_njogos < JOGOS_MAX; i++) {
        Jogo *j = &s_jogos[s_njogos++];
        strncpy(j->nome, Rede_ListaNome(i), sizeof j->nome - 1);
        j->nome[sizeof j->nome - 1] = 0;
        j->bytes = Rede_ListaBytes(i);
        j->origem = ORIGEM_PC;
    }
}

/* ------------------------------------------------------------------ o pendrive (o PRDS.CFG e o diagnóstico) */

static char s_origem[160];
static int s_no_pc; /* aberta pelo host: (o PCSX2 do gate): o jogo do PC vai para o host: */
static int s_voltou; /* carregada de novo por um jogo (o argumento VOLTOU: SELECT + START no jogo) */
#ifdef CENTRAL_TESTE
static int s_teste_volta; /* o gate pede ao jogo do disco que volte sozinho */
#endif

/* o pendrive: o nome do aparelho que respondeu ("mass:" ou "mass0:"), se grava, e o que os módulos devolveram (o 5º teste
 * no SCPH-90006, 20/11: "não deu para criar mass:/PRDS/JOGO.ELF"; a linha PRDS:INICIO leva tudo ao PC) */
static char s_dev[8] = "mass:";
static int s_pd_achado, s_pd_grava, s_pd_mod[4], s_pd_res[4];
static float s_pd_segundos;
static char s_cfg_fonte[24] = "nenhum";
static int s_inicio_mandado;

static void LigarPendrive(void)
{
    unsigned char *irx[4] = { usbd_irx, bdm_irx, bdmfs_fatfs_irx, usbmass_bd_irx };
    unsigned int tam[4] = { size_usbd_irx, size_bdm_irx, size_bdmfs_fatfs_irx, size_usbmass_bd_irx };
    for (int k = 0; k < 4; k++) {
        s_pd_res[k] = 0;
        s_pd_mod[k] = SifExecModuleBuffer(irx[k], tam[k], 0, NULL, &s_pd_res[k]);
    }
    printf("PS2ENGINE:CENTRAL PENDRIVE modulos usbd=%d/%d bdm=%d/%d fatfs=%d/%d usbmass=%d/%d\n", s_pd_mod[0], s_pd_res[0], s_pd_mod[1],
           s_pd_res[1], s_pd_mod[2], s_pd_res[2], s_pd_mod[3], s_pd_res[3]);
}

/* procura o pendrive pelos dois nomes (por até 10 s: o USB 1.1 do console demora a apresentar o aparelho) e testa a
 * gravação com um arquivo pequeno (criado e apagado) */
static void DetectarPendrive(void)
{
    const char *nomes[2] = { "mass:", "mass0:" };
    u32 t0 = cpu_ticks();
    for (int t = 0; t < 100 && !s_pd_achado; t++) {
        for (int k = 0; k < 2 && !s_pd_achado; k++) {
            char c[48];
            snprintf(c, sizeof c, "%s/", nomes[k]);
            DIR *dd = opendir(c);
            if (dd) {
                closedir(dd);
                strcpy(s_dev, nomes[k]);
                s_pd_achado = 1;
            }
        }
        if (!s_pd_achado) DelayThread(100 * 1000);
    }
    s_pd_segundos = (float)(cpu_ticks() - t0) / (TICKS_MS * 1000.0f);
    if (s_pd_achado) {
        char c[48];
        snprintf(c, sizeof c, "%s/PRDS", s_dev);
        mkdir(c, 0777);
        snprintf(c, sizeof c, "%s/PRDS/TESTE.TMP", s_dev);
        int fd = open(c, O_WRONLY | O_CREAT | O_TRUNC, 0666);
        if (fd >= 0) {
            s_pd_grava = write(fd, "PRDS", 4) == 4;
            close(fd);
            remove(c);
        }
    }
    printf("PS2ENGINE:CENTRAL PENDRIVE %s (%.1f s), grava=%s\n", s_pd_achado ? s_dev : "nao achado", (double)s_pd_segundos,
           s_pd_grava ? "sim" : "nao");
}

/* (20/11: o jogo não passa mais pelo pendrive; ele fica só para o PRDS.CFG e o diagnóstico da linha PRDS:INICIO) */

/* ------------------------------------------------------------------ o estado da tela */

enum { T_MENU, T_JOGOS, T_ABRINDO };
enum { ITEM_REDE, ITEM_MEDIR, ITEM_JOGOS, ITEM_TELEMETRIA, ITEM_MONITOR, ITEM_OPL, ITENS };
static const char *const s_itens[ITENS] = { "Rede e ping", "Medir o hardware", "Jogos", "Telemetria", "Monitor no PC", "Voltar ao OPL" };

static int s_tela = T_MENU, s_sel, s_sel_jogo, s_confirma;
static int s_telemetria = 1;
/* ES18, o monitor: a tela reduzida para a janela do PC. 0 desligado; 1 normal (160x112, 5 por segundo, o padrão); 2 alta
 * (320x224, 2,5 por segundo: o texto pequeno fica legível) */
enum { MON_DESLIGADO, MON_NORMAL, MON_ALTA, MON_MODOS };
static int s_monitor = MON_NORMAL;
static u16 s_mini[MEIO_L * MEIO_A] __attribute__((aligned(64)));
static float s_monitor_ms, s_monitor_pior_ms;
/* a confirmação do PC (VISTO): o último quadro confirmado e o vsync em que ele chegou */
static int s_visto_ult;
static u32 s_visto_vs;

/* 1 se o PC confirmou um quadro do monitor nos últimos 3 s */
static int MonitorVistoAgora(void)
{
    int v = Rede_MonitorVisto(NULL);
    if (v != s_visto_ult) {
        s_visto_ult = v;
        s_visto_vs = Tela_Vsyncs();
    }
    return v > 0 && Tela_Vsyncs() - s_visto_vs < 180u;
}
static Medidas s_medidas;
static int s_mc_ok; /* PRDS11: o MCMAN e o MCSERV da ROM carregados */
static int s_medido, s_medir_passo = -1; /* s_medir_passo: o próximo passo da medição (-1 = parada) */
static int s_vram_teste;
static char s_aviso[120];
static int s_aviso_q;
static float s_fps, s_quadro_ms;
static u32 s_quadros;

/* o jogo sendo trazido (direto para o buffer alto, em blocos conferidos) */
static int s_abrindo_jogo, s_abrindo_fase; /* fase: 0 trazendo e gravando, 2 e 3 abrindo, -1 erro */

static void Avisar(const char *s)
{
    strncpy(s_aviso, s, sizeof s_aviso - 1);
    s_aviso[sizeof s_aviso - 1] = 0;
    s_aviso_q = 300;
    Log(s);
}

static void Mandar(const char *l)
{
    printf("PS2ENGINE:%s\n", l);
    if (s_telemetria) Rede_Linha(l);
}

/* ------------------------------------------------------------------ abrir um jogo: a Central sai da memória */

/* 20/11: o carregador próprio. O elf-loader do ps2sdk (até aqui) lia o ELF pelo aparelho e punha o código dele em
 * 0x84000 e os argumentos em 0x88000: dentro do OPL, essa faixa é do núcleo do OPL, e o jogo [disco] deixou a TV sem
 * imagem no SCPH-90006; o [PC] dependia do pendrive, que é do OPL. Agora o ELF inteiro fica num buffer no alto da memória
 * (ALTO_BUF, 5 MB, abaixo da pilha da Central, que mora no fim da RAM), é conferido, e um trecho em assembly copiado para
 * ALTO_SALTO (src/central_salto.S) copia os segmentos para o lugar deles, zera o resto e chama o ExecPS2 da BIOS.
 * Nada abaixo de 0x100000 é tocado. Os argumentos vão pelo SetArg do ps2sdk (para a área da BIOS, como o ExecPS2 dele). */
#define ALTO_BUF 0x01A00000u
#define ALTO_MAX 0x00500000u
#define ALTO_SALTO 0x01F00000u
#define ALTO_INFO 0x01F00400u
#define SALTO_ITENS_MAX 16

extern char central_salto[], central_salto_fim[];
extern char **_kExecArg;
const char *SetArg(const char *filename, int argc, char *argv[]);
void TerminateLibrary(void);

static u8 *BufAlto(void) { return (u8 *)ALTO_BUF; }

/* o buffer alto livre? (a memória da Central, o heap, tem de acabar antes dele; com folga de 1 MB enquanto ela roda) */
static int AltoLivre(int folga)
{
    u32 topo = (u32)sbrk(0);
    return topo + (u32)folga <= ALTO_BUF;
}

static u32 Le32(const u8 *p) { return (u32)p[0] | (u32)p[1] << 8 | (u32)p[2] << 16 | (u32)p[3] << 24; }
static u32 Le16(const u8 *p) { return (u32)p[0] | (u32)p[1] << 8; }

/* confere o ELF do buffer alto e monta a tabela do salto; 0 = recusado (o motivo em erro) */
static int MontarSalto(int n, u32 *info, char *erro, int max)
{
    const u8 *e = BufAlto();
    if (n < 52 || e[0] != 0x7F || e[1] != 'E' || e[2] != 'L' || e[3] != 'F' || e[4] != 1 || Le16(e + 18) != 8) {
        snprintf(erro, (size_t)max, "não é um ELF de 32 bits do MIPS (o EE)");
        return 0;
    }
    u32 entrada = Le32(e + 24), phoff = Le32(e + 28), phsz = Le16(e + 42), phn = Le16(e + 44);
    if (phsz < 32 || phoff + phsz * phn > (u32)n) {
        snprintf(erro, (size_t)max, "o cabeçalho do ELF está cortado");
        return 0;
    }
    int itens = 0, entrada_ok = 0;
    for (u32 k = 0; k < phn; k++) {
        const u8 *p = e + phoff + k * phsz;
        if (Le32(p) != 1) continue; /* só PT_LOAD */
        u32 off = Le32(p + 4), va = Le32(p + 8), fsz = Le32(p + 16), msz = Le32(p + 20);
        if (msz == 0) continue;
        if (va < 0x100000u || va + msz > ALTO_BUF || fsz > msz || off + fsz > (u32)n) {
            snprintf(erro, (size_t)max, "um segmento do jogo cai fora de 1 MB a 26 MB (o núcleo do OPL ou o buffer)");
            return 0;
        }
        if (itens >= SALTO_ITENS_MAX) {
            snprintf(erro, (size_t)max, "o ELF tem segmentos demais");
            return 0;
        }
        u32 *it = info + 4 + itens * 4;
        it[0] = va;
        it[1] = ALTO_BUF + off;
        it[2] = fsz;
        it[3] = msz - fsz;
        if (entrada >= va && entrada < va + msz) entrada_ok = 1;
        itens++;
    }
    if (!itens || !entrada_ok) {
        snprintf(erro, (size_t)max, "o ELF não tem onde começar (a entrada fora dos segmentos)");
        return 0;
    }
    info[0] = (u32)itens;
    info[1] = entrada;
    return itens;
}

static void PassarAMaquina(const char *caminho, int origem, int bytes)
{
    static char arg_prds[48], arg_central[180], arg_volta[32];
    static char arg0[160];
    char *argv[4];
    int nargs = 0;
    snprintf(arg0, sizeof arg0, "%s", caminho);
    argv[nargs++] = arg0;
    /* o jogo da engine liga a própria rede e manda a telemetria ao PC (telemetria.c, Telem_RedeArg) */
    if (s_telemetria && Rede_ArgPrds(arg_prds, sizeof arg_prds)) argv[nargs++] = arg_prds;
    /* a volta: SELECT + START por 2 s no jogo da engine carregam a Central de novo por este caminho (Telem_CentralArg) */
    snprintf(arg_central, sizeof arg_central, "CENTRAL=%s", s_origem);
    argv[nargs++] = arg_central;
#ifdef CENTRAL_TESTE
    /* o gate: o jogo volta sozinho no quadro 600 (10 s), como se o usuário segurasse SELECT + START */
    if (s_teste_volta) {
        snprintf(arg_volta, sizeof arg_volta, "PRDS_VOLTA=600");
        argv[nargs++] = arg_volta;
    }
#else
    (void)arg_volta;
#endif
    u32 *info = (u32 *)ALTO_INFO;
    char erro[100];
    if (!MontarSalto(bytes, info, erro, sizeof erro)) {
        s_abrindo_fase = -1;
        char t[160];
        snprintf(t, sizeof t, "O jogo não abriu: %s.", erro);
        Avisar(t);
        Mandar("PRDS:ABRIR recusado (o ELF)");
        return;
    }
    u32 sp;
    __asm__ volatile("move %0, $29" : "=r"(sp));
    if (!AltoLivre(0) || sp < ALTO_SALTO + 0x10000u) {
        s_abrindo_fase = -1;
        Avisar("O jogo não abriu: a memória da Central chegou ao espaço do jogo.");
        Mandar("PRDS:ABRIR recusado (a memoria)");
        return;
    }
    /* os nomes dos argumentos (até o '='; o valor do PRDS= tem o endereço do PC e não sai) */
    char nomes[64] = "";
    for (int i = 1; i < nargs; i++) {
        const char *ig = strchr(argv[i], '=');
        int k = ig ? (int)(ig - argv[i]) : (int)strlen(argv[i]);
        snprintf(nomes + strlen(nomes), sizeof nomes - strlen(nomes), "%s%.*s", i > 1 ? "," : "", k > 12 ? 12 : k, argv[i]);
    }
    char t[200];
    snprintf(t, sizeof t, "PRDS:ABRIR de=%s bytes=%d segmentos=%u argumentos=%d(%s) carregador=alto", origem == ORIGEM_DISCO ? "disco" : "pc", bytes,
             (unsigned)info[0], nargs, nomes);
    Mandar(t);
    printf("PS2ENGINE:CENTRAL ABRIR %s (de %s, %d bytes, %u segmento(s), pelo salto alto): a Central sai da memoria\n", caminho,
           origem == ORIGEM_DISCO ? "o disco" : "o PC", bytes, (unsigned)info[0]);
    /* a fila inteira sai pela rede antes de fechá-la, com esta linha no fim (até 1,5 s; sem o PC, não espera) */
    for (int k = 0; k < 75 && s_telemetria && Rede_Estado() == REDE_CONECTADA && Rede_Pendentes() > 0; k++) DelayThread(20 * 1000);
    DelayThread(100 * 1000);
    Rede_Parar();
    DisableIntc(INTC_VBLANK_S);
    padPortClose(0, 0);
    padEnd();
    /* o IOP zerado, com os módulos básicos da ROM, como o elf-loader fazia (o gate de 20/11: sem isso, o netman e o smap
     * da Central ficavam no IOP e a rede do jogo nunca ficava pronta) */
    SifInitRpc(0);
    while (!SifIopReset(NULL, 0)) {
    }
    while (!SifIopSync()) {
    }
    SifInitRpc(0);
    SifLoadFileInit();
    SifLoadModule("rom0:SIO2MAN", 0, NULL);
    SifLoadModule("rom0:MCMAN", 0, NULL);
    SifLoadModule("rom0:MCSERV", 0, NULL);
    SifLoadFileExit();
    SifExitRpc();
    /* os argumentos vão para a área da BIOS (o ExecPS2 do ps2sdk faz o mesmo); o jogo os recebe pelo crt0 dele */
    SetArg("", nargs, argv);
    info[2] = (u32)nargs;
    info[3] = (u32)&_kExecArg[1];
    memcpy((void *)ALTO_SALTO, central_salto, (size_t)(central_salto_fim - central_salto));
    TerminateLibrary();
    FlushCache(0);
    FlushCache(2);
    ((void (*)(u32 *))ALTO_SALTO)(info);
    /* não volta */
}

static void ComecarAbrir(int k)
{
    Jogo *j = &s_jogos[k];
    s_abrindo_jogo = k;
    s_tela = T_ABRINDO;
    if (j->bytes <= 0 || (u32)j->bytes > ALTO_MAX) {
        s_abrindo_fase = -1;
        char t[120];
        snprintf(t, sizeof t, "O jogo tem %d KB: o espaço para ele é de %u KB.", j->bytes / 1024, ALTO_MAX / 1024);
        Avisar(t);
        return;
    }
    if (!AltoLivre(1024 * 1024)) {
        s_abrindo_fase = -1;
        Avisar("A memória da Central chegou ao espaço do jogo.");
        return;
    }
    if (j->origem == ORIGEM_DISCO) {
        s_abrindo_fase = 2;
        return;
    }
    /* o jogo do PC vem em blocos conferidos direto para o buffer alto (sem o pendrive: ele é do OPL) */
    if (!Rede_PedirArquivoMem(j->nome, BufAlto(), (int)ALTO_MAX)) {
        s_abrindo_fase = -1;
        Avisar("A rede está ocupada ou sem o PC.");
        return;
    }
    s_abrindo_fase = 0;
}

static void AndarAbrir(void)
{
    Jogo *j = &s_jogos[s_abrindo_jogo];
    if (s_abrindo_fase == 0) {
        int feito, total, res;
        Rede_Arquivo(&feito, &total, &res);
        if (res < 0) {
            s_abrindo_fase = -1;
            Avisar(Rede_Erro());
        } else if (res > 0) {
            /* a última conferência, logo antes de abrir: o buffer alto inteiro contra o CRC que o PC mandou */
            if (Rede_Crc32(BufAlto(), j->bytes) != Rede_ArquivoCrc()) {
                s_abrindo_fase = -1;
                Avisar("O jogo chegou certo, mas mudou na memória antes de abrir (o CRC não confere).");
                Mandar("PRDS:ABRIR recusado (o crc do buffer alto mudou)");
            } else {
                Log("ABRIR o jogo do PC chegou na memoria alta e foi conferido, abrindo");
                s_abrindo_fase = 3;
            }
        }
    } else if (s_abrindo_fase == 2) {
        /* o jogo do disco: a cópia guardada na memória antes de zerar o IOP; sem ela (o PCSX2 do gate, com o disco de
         * verdade, ou um jogo maior que a guarda), lido agora do cdrom0: */
        int ok = 0;
        if (s_disco_elf[s_abrindo_jogo]) {
            memcpy(BufAlto(), s_disco_elf[s_abrindo_jogo], (size_t)j->bytes);
            ok = memcmp(BufAlto(), s_disco_elf[s_abrindo_jogo], (size_t)j->bytes) == 0;
        } else {
            char c[96];
            snprintf(c, sizeof c, "cdrom0:\\JOGOS\\%s;1", j->nome);
            ok = LerArquivoTodo(c, BufAlto(), j->bytes) == j->bytes;
        }
        if (!ok) {
            s_abrindo_fase = -1;
            Avisar("O jogo do disco não foi lido (nem a cópia da memória, nem o cdrom0:).");
        } else s_abrindo_fase = 3; /* um quadro com "abrindo" na tela antes */
    } else if (s_abrindo_fase == 3) {
        char c[160];
        if (j->origem == ORIGEM_DISCO) snprintf(c, sizeof c, "cdrom0:\\JOGOS\\%s;1", j->nome);
        else snprintf(c, sizeof c, "rede:%s", j->nome);
        PassarAMaquina(c, j->origem, j->bytes);
    }
}

/* ------------------------------------------------------------------ o desenho */

static u32 Branco(void) { return Tela_RGBA(255, 255, 255, 128); }
static u32 Suave(void) { return Tela_RGBA(200, 230, 255, 115); }
static u32 Verde(void) { return Tela_RGBA(150, 255, 190, 128); }
static u32 Laranja(void) { return Tela_RGBA(255, 200, 130, 128); }

static void Cabecalho(float t)
{
    const char *tit = "CENTRAL PRDS";
    float x = 40.0f;
    for (int i = 0; tit[i]; i++) {
        char um[2] = { tit[i], 0 };
        float y = 22.0f + 4.0f * sinf(t * 3.0f + (float)i * 0.55f);
        Tela_Texto(x + 3.0f, y + 3.0f, 4, Tela_RGBA(0, 20, 60, 70), um);
        Tela_Texto(x, y, 4, Tela_Matiz(t * 0.12f + (float)i * 0.07f, 128), um);
        x += 24.0f;
    }
    Tela_TextoSombra(42.0f, 60.0f, 1, Suave(), "diagnóstico do PS2 e jogos pela rede  -  versão " VERSAO);
    Tela_Anel(586.0f, 46.0f, t);
}

/* o LED e o texto do estado da rede, sempre no alto */
static void EstadoRede(float t)
{
    RedeEstado e = Rede_Estado();
    u32 cor = e == REDE_CONECTADA ? Tela_RGBA(80, 255, 120, 110) : (e == REDE_SEM_CABO || e == REDE_SEM_IP) ? Tela_RGBA(255, 80, 60, 110)
                                                                                                              : Tela_RGBA(255, 200, 60, 110);
    float p = 0.6f + 0.4f * sinf(t * 4.0f);
    Tela_Led(40.0f, 80.0f, 18.0f, (cor & 0x00FFFFFFu) | ((u32)(70.0f + 50.0f * p) << 24));
    char l[96];
    snprintf(l, sizeof l, "Rede: %s", Rede_EstadoTexto());
    Tela_TextoSombra(62.0f, 84.0f, 1, Branco(), l);
    /* o monitor: o PC está recebendo a tela? (a confirmação VISTO de cada quadro) */
    if (e == REDE_CONECTADA && s_monitor != MON_DESLIGADO) {
        int visto = MonitorVistoAgora();
        Tela_TextoSombra(62.0f + (float)Tela_Largura(l, 1) + 18.0f, 84.0f, 1, visto ? Verde() : Laranja(),
                         visto ? "Monitor: o PC está vendo" : "Monitor: o PC não confirmou");
    }
    snprintf(l, sizeof l, "%.0f fps  %.1f ms", (double)s_fps, (double)s_quadro_ms);
    Tela_TextoSombra(600.0f - (float)Tela_Largura(l, 1), 84.0f, 1, Suave(), l);
}

static void Linha2(float x, float *y, u32 cor, const char *s)
{
    Tela_TextoSombra(x, *y, 1, cor, s);
    *y += 13.0f;
}

static void PainelRede(float x, float y)
{
    char l[96];
    const RedePing *p = Rede_Ping();
    Linha2(x, &y, Branco(), "A rede do console");
    y += 4.0f;
    snprintf(l, sizeof l, "Estado: %s", Rede_EstadoTexto());
    Linha2(x, &y, Suave(), l);
    snprintf(l, sizeof l, "Cabo: %s", Rede_Link());
    Linha2(x, &y, Suave(), l);
    if (Rede_SegundosDhcp() >= 0.0f) {
        snprintf(l, sizeof l, "Endereço: pronto em %.1f s (oculto)", (double)Rede_SegundosDhcp());
        Linha2(x, &y, Suave(), l);
    } else Linha2(x, &y, Suave(), "Endereço: esperando");
    snprintf(l, sizeof l, "Linhas mandadas ao PC: %d", Rede_LinhasMandadas());
    Linha2(x, &y, Suave(), l);
    y += 8.0f;
    Linha2(x, &y, Branco(), "Ping (TCP, 4 idas e voltas)");
    y += 4.0f;
    if (p->enviados == 0) Linha2(x, &y, Suave(), "Aperte X para medir.");
    else {
        snprintf(l, sizeof l, "Respostas: %d de %d (%d perdidas)", p->recebidos, p->enviados, p->enviados - p->recebidos);
        Linha2(x, &y, p->recebidos == p->enviados ? Verde() : Laranja(), l);
        snprintf(l, sizeof l, "Mínimo %.3f ms   médio %.3f ms", (double)p->min, (double)p->med);
        Linha2(x, &y, Suave(), l);
        snprintf(l, sizeof l, "Máximo %.3f ms   desvio %.3f ms", (double)p->max, (double)p->desvio);
        Linha2(x, &y, Suave(), l);
        Tela_Medidor(x, y + 2.0f, x + 250.0f, y + 12.0f, p->med / 20.0f, Tela_RGBA(90, 220, 255, 0));
        y += 18.0f;
    }
    if (Rede_Estado() == REDE_SEM_CFG) {
        y += 6.0f;
        Linha2(x, &y, Laranja(), "Falta o PRDS.CFG no pendrive (pasta PRDS).");
        Linha2(x, &y, Laranja(), "No PC: python tools/prds/central_pc.py --cfg");
    }
}

static void Medida(float x, float *y, const char *nome, const char *valor, int classe)
{
    char l[96];
    snprintf(l, sizeof l, "%s: %s", nome, valor);
    Tela_TextoSombra(x, *y, 1, classe == CLASSE_INDISPONIVEL ? Laranja() : Suave(), l);
    const char *c = Medidas_Classe(classe);
    Tela_TextoSombra(x + 258.0f - (float)Tela_Largura(c, 1), *y, 1, Tela_RGBA(150, 200, 255, 90), c);
    *y += 13.0f;
}

static void PainelMedidas(float x, float y)
{
    char v[64];
    const Medidas *m = &s_medidas;
    Linha2(x, &y, Branco(), "O hardware (medido quando você pede)");
    y += 4.0f;
    if (s_medir_passo >= 0) {
        /* a medição andando: o nome do teste e a barra */
        snprintf(v, sizeof v, "Medindo %d de %d: %s", s_medir_passo + 1, MEDIDAS_PASSOS, Medidas_NomePasso(s_medir_passo));
        Linha2(x, &y, Verde(), v);
        Tela_Medidor(x, y + 2.0f, x + 270.0f, y + 14.0f, (float)s_medir_passo / (float)MEDIDAS_PASSOS, Tela_RGBA(90, 220, 255, 0));
        y += 22.0f;
        Linha2(x, &y, Suave(), "O Mechacon pode levar alguns segundos.");
        return;
    }
    if (!s_medido) {
        Linha2(x, &y, Suave(), "Aperte X para medir.");
        Linha2(x, &y, Suave(), "Parada, a Central não mexe no hardware.");
        return;
    }
    Medida(x, &y, "BIOS", m->romver, m->romver_classe);
    snprintf(v, sizeof v, "%.1f MB livres de 32", (double)m->ram_maior_bloco / (1024.0 * 1024.0));
    Medida(x, &y, "RAM", v, m->ram_classe);
    Tela_Medidor(x, y, x + 250.0f, y + 6.0f, 1.0f - (float)m->ram_maior_bloco / (32.0f * 1024.0f * 1024.0f), Tela_RGBA(90, 220, 255, 0));
    y += 10.0f;
    snprintf(v, sizeof v, "%u KB usados de 4096", (unsigned)(m->vram_usada / 1024u));
    Medida(x, &y, "VRAM", v, CLASSE_CALCULADO);
    Tela_Medidor(x, y, x + 250.0f, y + 6.0f, (float)m->vram_usada / (4.0f * 1024.0f * 1024.0f), Tela_RGBA(120, 255, 200, 0));
    y += 10.0f;
    snprintf(v, sizeof v, "%.0f MIPS, %.0f MFLOPS", (double)m->ee_mips, (double)m->ee_mflops);
    Medida(x, &y, "EE", v, m->ee_classe);
    snprintf(v, sizeof v, "%s, %.0f M vetores/s", m->vu0_ok ? "conta certa" : "CONTA ERRADA", (double)m->vu0_mvec);
    Medida(x, &y, "VU0", v, m->vu0_classe);
    snprintf(v, sizeof v, "VU0 %s, VU1 %s", m->vu0_mem_ok ? "ok" : "ERRO", m->vu1_mem_ok ? "ok" : "ERRO");
    Medida(x, &y, "Memória VU", v, m->vu1_classe);
    snprintf(v, sizeof v, "%s, %.0f MB/s", m->vif1_ok ? "ok" : "ERRO", (double)m->vif1_mbs);
    Medida(x, &y, "DMA VIF1", v, m->vu1_classe);
    snprintf(v, sizeof v, "%.0f MB/s", (double)m->gif_mbs);
    Medida(x, &y, "DMA GIF", v, m->gif_classe);
    if (m->mecha_ok) snprintf(v, sizeof v, "versão %d.%d", m->mecha_maior, m->mecha_menor);
    else snprintf(v, sizeof v, "a versão não respondeu");
    Medida(x, &y, "Mechacon", v, m->mecha_ok ? CLASSE_MEDIDO : CLASSE_INDISPONIVEL);
    if (m->temperatura_classe == CLASSE_MEDIDO) snprintf(v, sizeof v, "%.1f graus", (double)m->temperatura);
    else snprintf(v, sizeof v, "sem resposta (stat 0x%02X, %d tent.)", (unsigned)m->temp_stat & 0xFFu, m->temp_tentativas);
    Medida(x, &y, "Temperatura", v, m->temperatura_classe);
}

static void PainelJogos(float x, float y)
{
    char l[96];
    Linha2(x, &y, Branco(), "Os jogos");
    y += 4.0f;
    snprintf(l, sizeof l, "%d dentro do disco", s_njogos_disco);
    Linha2(x, &y, Suave(), l);
    if (Rede_ListaPronta()) snprintf(l, sizeof l, "%d no PC (pela rede)", Rede_ListaN());
    else snprintf(l, sizeof l, "no PC: %s", Rede_Estado() == REDE_CONECTADA ? "aperte X para ver" : "sem o PC");
    Linha2(x, &y, Suave(), l);
    y += 8.0f;
    Linha2(x, &y, Suave(), "Ao abrir, a Central sai da memória e");
    Linha2(x, &y, Suave(), "o jogo fica com o console inteiro.");
    Linha2(x, &y, Suave(), "Os jogos da engine mandam a telemetria;");
    Linha2(x, &y, Suave(), "os de fora (homebrew) abrem sem ela.");
    Linha2(x, &y, Verde(), "No jogo da engine: SELECT + START por 2 s");
    Linha2(x, &y, Verde(), "voltam ao menu da Central.");
    Linha2(x, &y, Laranja(), "Jogo comercial em ISO não abre por aqui:");
    Linha2(x, &y, Laranja(), "use o OPL (pendrive ou rede SMB).");
}

static void PainelTelemetria(float x, float y)
{
    char l[96];
    Linha2(x, &y, Branco(), "A telemetria da Central");
    y += 4.0f;
    Linha2(x, &y, s_telemetria ? Verde() : Laranja(), s_telemetria ? "Ligada: o FPS e o quadro a cada segundo" : "Desligada");
    Linha2(x, &y, Suave(), "Linhas PRDS:CENTRAL e PRDS:HW ao PC,");
    Linha2(x, &y, Suave(), "lidas pelo tools/prds/telemetria.py.");
    snprintf(l, sizeof l, "Mandadas até agora: %d", Rede_LinhasMandadas());
    Linha2(x, &y, Suave(), l);
    Linha2(x, &y, Suave(), "Nenhum endereço de rede vai junto.");
}

static void PainelOpl(float x, float y)
{
    Linha2(x, &y, Branco(), "Voltar ao OPL");
    y += 4.0f;
    Linha2(x, &y, Suave(), "Reinicia pela BIOS, sem cortar a energia;");
    Linha2(x, &y, Suave(), "o carregador do cartão abre o OPL.");
    Linha2(x, &y, Suave(), "Com disco na bandeja, abre o disco.");
}

static void PainelMonitor(float x, float y)
{
    char l[96];
    Linha2(x, &y, Branco(), "O monitor no PC");
    y += 4.0f;
    if (s_monitor == MON_NORMAL) {
        Linha2(x, &y, Verde(), "Normal: 160x112, 5 quadros por segundo");
        Linha2(x, &y, Suave(), "35 KB por quadro. X: passa para o alta.");
    } else if (s_monitor == MON_ALTA) {
        Linha2(x, &y, Verde(), "Alta: 320x224, 2,5 quadros por segundo");
        Linha2(x, &y, Suave(), "140 KB por quadro. X: desliga.");
    } else {
        Linha2(x, &y, Laranja(), "Desligado. X: liga no normal.");
        Linha2(x, &y, Suave(), " ");
    }
    Linha2(x, &y, Suave(), "O GS reduz a tela (a média de cada 4x4");
    Linha2(x, &y, Suave(), "pixels) e o EE lê só a parte pequena.");
    snprintf(l, sizeof l, "Quadros mandados: %d", Rede_QuadrosMandados());
    Linha2(x, &y, Suave(), l);
    if (MonitorVistoAgora()) {
        snprintf(l, sizeof l, "O PC confirmou o quadro %d: está vendo", s_visto_ult);
        Linha2(x, &y, Verde(), l);
    } else if (s_visto_ult > 0) {
        snprintf(l, sizeof l, "O PC confirmou até o %d e parou", s_visto_ult);
        Linha2(x, &y, Laranja(), l);
    } else Linha2(x, &y, Laranja(), "O PC ainda não confirmou nenhum quadro");
    snprintf(l, sizeof l, "Custo: %.2f ms por captura (pior %.2f)", (double)s_monitor_ms, (double)s_monitor_pior_ms);
    Linha2(x, &y, Suave(), l);
    y += 6.0f;
    Linha2(x, &y, Suave(), "No PC, a janela:");
    Linha2(x, &y, Verde(), "python tools/prds/central_pc.py --janela");
}

static void DesenharMenu(float t)
{
    Tela_Painel(30.0f, 104.0f, 286.0f, 396.0f);
    Tela_Painel(300.0f, 104.0f, 610.0f, 396.0f);
    float y0 = 124.0f, passo = 30.0f;
    Tela_Barra(38.0f, y0 + (float)s_sel * passo - 6.0f, 278.0f, y0 + (float)s_sel * passo + 20.0f, t);
    for (int i = 0; i < ITENS; i++) {
        float y = y0 + (float)i * passo;
        if (i == s_sel) Tela_TextoSombra(44.0f, y, 2, Tela_RGBA(255, 255, 160, 128), ">");
        Tela_TextoSombra(62.0f, y, 2, Branco(), s_itens[i]);
    }
    float px = 316.0f, py = 120.0f;
    switch (s_sel) {
    case ITEM_REDE: PainelRede(px, py); break;
    case ITEM_MEDIR: PainelMedidas(px, py); break;
    case ITEM_JOGOS: PainelJogos(px, py); break;
    case ITEM_TELEMETRIA: PainelTelemetria(px, py); break;
    case ITEM_MONITOR: PainelMonitor(px, py); break;
    case ITEM_OPL: PainelOpl(px, py); break;
    }
    if (s_confirma > 0) Tela_TextoSombra(44.0f, 372.0f, 1, Tela_RGBA(255, 230, 120, 128), "Aperte X de novo para confirmar.");
    else Tela_TextoSombra(44.0f, 372.0f, 1, Suave(), s_pad_ok ? "Cima/baixo: escolher   X: confirmar" : "Controle 1 não encontrado.");
}

static void DesenharJogos(float t)
{
    Tela_Painel(30.0f, 104.0f, 610.0f, 396.0f);
    Tela_TextoSombra(44.0f, 112.0f, 2, Branco(), "Jogos");
    Tela_TextoSombra(150.0f, 118.0f, 1, Suave(), "X abrir   O voltar   Triângulo: ver os do PC de novo");
    Tela_TextoSombra(44.0f, 368.0f, 1, Verde(), "Dentro do jogo da engine: SELECT + START por 2 s voltam a este menu.");
    if (s_njogos == 0) {
        Tela_TextoSombra(44.0f, 150.0f, 1, Suave(), "Nenhum jogo: o disco não tem e o PC ainda não mandou a lista.");
        return;
    }
    int primeiro = s_sel_jogo > 10 ? s_sel_jogo - 10 : 0;
    for (int i = primeiro; i < s_njogos && i < primeiro + 12; i++) {
        float y = 144.0f + (float)(i - primeiro) * 20.0f;
        if (i == s_sel_jogo) Tela_Barra(38.0f, y - 4.0f, 602.0f, y + 14.0f, t);
        char l[96];
        snprintf(l, sizeof l, "%s", s_jogos[i].nome);
        Tela_TextoSombra(52.0f, y, 1, Branco(), l);
        snprintf(l, sizeof l, "%.1f MB", (double)s_jogos[i].bytes / (1024.0 * 1024.0));
        Tela_TextoSombra(440.0f, y, 1, Suave(), l);
        Tela_TextoSombra(520.0f, y, 1, s_jogos[i].origem == ORIGEM_DISCO ? Verde() : Tela_RGBA(140, 210, 255, 128),
                         s_jogos[i].origem == ORIGEM_DISCO ? "[disco]" : "[PC]");
    }
}

static void DesenharAbrindo(float t)
{
    (void)t;
    Jogo *j = &s_jogos[s_abrindo_jogo];
    char l[120];
    Tela_Painel(80.0f, 160.0f, 560.0f, 320.0f);
    snprintf(l, sizeof l, "Abrindo %s", j->nome);
    Tela_TextoSombra(100.0f, 178.0f, 2, Branco(), l);
    int feito, total, res;
    Rede_Arquivo(&feito, &total, &res);
    if (s_abrindo_fase == 0) {
        if (total > 0 && feito >= total) snprintf(l, sizeof l, "Conferindo os blocos na memória...");
        else
            snprintf(l, sizeof l, "Trazendo pelo cabo para a memória: %.1f de %.1f MB", (double)feito / 1048576.0,
                     (double)(total > 0 ? total : j->bytes) / 1048576.0);
        Tela_TextoSombra(100.0f, 214.0f, 1, Suave(), l);
        Tela_Medidor(100.0f, 234.0f, 540.0f, 250.0f, total > 0 ? (float)feito / (float)total : 0.0f, Tela_RGBA(90, 220, 255, 0));
    } else if (s_abrindo_fase >= 2) Tela_TextoSombra(100.0f, 214.0f, 1, Verde(), "Passando o console para o jogo...");
    else {
        Tela_TextoSombra(100.0f, 214.0f, 1, Laranja(), "Não abriu:");
        Tela_TextoSombra(100.0f, 230.0f, 1, Laranja(), s_aviso);
        Tela_TextoSombra(100.0f, 290.0f, 1, Suave(), "O: voltar");
    }
}

static void Desenhar(float t)
{
    Tela_Fundo(t);
    Cabecalho(t);
    EstadoRede(t);
    if (s_tela == T_MENU) DesenharMenu(t);
    else if (s_tela == T_JOGOS) DesenharJogos(t);
    else DesenharAbrindo(t);
    if (s_aviso_q > 0 && s_tela != T_ABRINDO) Tela_TextoSombra(44.0f, 384.0f, 1, Tela_RGBA(255, 210, 150, 128), s_aviso);
    const char *f = "CENTRAL PRDS   *   Rede, ping, medidas do hardware e jogos pelo cabo   *   "
                    "O endereço de rede nunca aparece na tela   *   ";
    float lf = (float)Tela_Largura(f, 2);
    Tela_Texto((float)TELA_L - fmodf(t * 70.0f, lf + (float)TELA_L), 414.0f, 2, Tela_RGBA(220, 240, 255, 110), f);
}

/* ------------------------------------------------------------------ as ações */

/* um passo da medição por quadro (a barra na tela anda); no fim, os números vão para o painel e para o PC */
static Medidas s_medindo;

/* PRDS11: o adaptador do Memory Card, só leitura: o slot 1 (tipo, formatado, livre) e a lista das pastas da raiz (os saves),
 * nas linhas PRDS:MC. Uma vez, depois das medidas; nada é aberto nem escrito no cartão. */
#define MC_LISTA_MAX 32
static sceMcTblGetDir s_mc_lista[MC_LISTA_MAX] __attribute__((aligned(64)));

static int McEsperar(void)
{
    int cmd = 0, r = -999;
    u64 t0 = GetTimerSystemTime();
    while (mcSync(1, &cmd, &r) == 0)
        if (GetTimerSystemTime() - t0 > 2ull * 147456000ull) return -998; /* 2 s: sem resposta do MCSERV */
    return r;
}

static void ListarCartao(void)
{
    char l[160];
    int tipo = 0, livre = 0, formatado = 0;
    if (mcInit(MC_TYPE_MC) < 0) {
        Mandar("PRDS:MC slot=1 erro=mcInit");
        return;
    }
    mcGetInfo(0, 0, &tipo, &livre, &formatado);
    int r = McEsperar();
    snprintf(l, sizeof l, "PRDS:MC slot=1 resposta=%d tipo=%d formatado=%d livre_kb=%d", r, tipo, formatado, livre);
    Mandar(l);
    if (tipo != MC_TYPE_PS2 || !formatado) return;
    mcGetDir(0, 0, "/*", 0, MC_LISTA_MAX, s_mc_lista);
    int n = McEsperar(), saves = 0;
    for (int i = 0; i < n && i < MC_LISTA_MAX; i++) {
        const sceMcTblGetDir *e = &s_mc_lista[i];
        if (!(e->AttrFile & MC_ATTR_SUBDIR) || e->EntryName[0] == '.') continue;
        snprintf(l, sizeof l, "PRDS:MC save=%.32s", (const char *)e->EntryName);
        Mandar(l);
        saves++;
    }
    snprintf(l, sizeof l, "PRDS:MC fim saves=%d lista=%d%s", saves, n, n >= MC_LISTA_MAX ? " cortada" : "");
    Mandar(l);
}

static void MedirPasso(void)
{
    if (s_medir_passo < 0) return;
    Medidas_Passo(&s_medindo, s_medir_passo, s_vram_teste);
    if (++s_medir_passo < MEDIDAS_PASSOS) return;
    s_medindo.vram_usada = Tela_VramUsada() + (s_vram_teste > 0 ? 256u * 128u * 4u : 0u);
    s_medidas = s_medindo;
    char l[160];
    for (int i = 0; Medidas_Linha(&s_medidas, i, l, sizeof l); i++) Mandar(l);
    Rede_ConferirIop(l, sizeof l); /* PRDS5: o IOP ainda é o que a Central montou? */
    Mandar(l);
    if (s_mc_ok) ListarCartao();
    s_medido = 1;
    s_medir_passo = -1;
}

static void Acao(void)
{
    if (s_sel == ITEM_REDE) {
        if (!Rede_PedirPing(4)) Avisar("A rede ainda não está conectada ao PC.");
    } else if (s_sel == ITEM_MEDIR) {
        if (s_medir_passo < 0) s_medir_passo = 0; /* um teste por quadro, com a barra andando */
    } else if (s_sel == ITEM_JOGOS) {
        if (Rede_Estado() == REDE_CONECTADA) Rede_PedirLista();
        JuntarJogosDoPc();
        s_tela = T_JOGOS;
        s_sel_jogo = 0;
    } else if (s_sel == ITEM_TELEMETRIA) {
        s_telemetria = !s_telemetria;
    } else if (s_sel == ITEM_MONITOR) {
        s_monitor = (s_monitor + 1) % MON_MODOS; /* normal -> alta -> desligado -> normal */
    } else if (s_sel == ITEM_OPL) {
        if (s_confirma <= 0) {
            s_confirma = 180;
            return;
        }
        Log("OPL voltando pela BIOS (rom0:OSDSYS)");
        Rede_Parar();
        SifExitRpc();
        LoadExecPS2("rom0:OSDSYS", 0, NULL);
    }
}

static void Controle(u32 novo)
{
    if (s_tela == T_MENU) {
        if (novo & PAD_UP) s_sel = (s_sel + ITENS - 1) % ITENS, s_confirma = 0;
        if (novo & PAD_DOWN) s_sel = (s_sel + 1) % ITENS, s_confirma = 0;
        if (novo & PAD_CROSS) Acao();
        if (novo & PAD_CIRCLE) s_confirma = 0;
    } else if (s_tela == T_JOGOS) {
        if (s_njogos > 0) {
            if (novo & PAD_UP) s_sel_jogo = (s_sel_jogo + s_njogos - 1) % s_njogos;
            if (novo & PAD_DOWN) s_sel_jogo = (s_sel_jogo + 1) % s_njogos;
            if (novo & PAD_CROSS) ComecarAbrir(s_sel_jogo);
        }
        if (novo & PAD_TRIANGLE) Rede_PedirLista();
        if (novo & PAD_CIRCLE) s_tela = T_MENU;
    } else if (s_tela == T_ABRINDO && s_abrindo_fase < 0) {
        if (novo & PAD_CIRCLE) s_tela = T_JOGOS;
    }
}

/* ------------------------------------------------------------------ o roteiro do gate (CENTRAL_TESTE) */

#ifdef CENTRAL_TESTE
/* aperta os botões sozinho: espera a rede, faz o ping, mede, abre a lista e abre o primeiro jogo do PC */
static int s_roteiro, s_roteiro_q;

static u32 Roteiro(void)
{
    s_roteiro_q++;
    switch (s_roteiro) {
    case 0: /* a rede conectada (até 90 s) */
        if (Rede_Estado() == REDE_SEM_CFG && s_roteiro_q > 60) {
            /* o boot pela própria ISO, sem o PRDS.CFG: a rodada do jogo de dentro do disco */
            Log("TESTE sem o PC: o roteiro abre o jogo de dentro do disco");
            s_roteiro = 10, s_roteiro_q = 0;
        } else if (Rede_Estado() == REDE_CONECTADA) {
            Log("TESTE rede conectada");
            s_roteiro = 1, s_roteiro_q = 0;
        } else if (s_roteiro_q > 90 * 60) {
            Log("TESTE FAIL a rede nao conectou em 90 s");
            s_roteiro = 99;
        }
        return 0;
    case 1:
        if (s_roteiro_q == 30) {
            s_sel = ITEM_REDE;
            return PAD_CROSS;
        }
        if (s_roteiro_q > 60 && !Rede_Ocupada()) {
            const RedePing *p = Rede_Ping();
            printf("PS2ENGINE:CENTRAL TESTE ping %s %d/%d\n", p->recebidos == p->enviados && p->enviados == 4 ? "OK" : "FAIL", p->recebidos, p->enviados);
            s_roteiro = 2, s_roteiro_q = 0;
        }
        return 0;
    case 2:
        if (s_roteiro_q == 20) {
            s_sel = ITEM_MEDIR;
            return PAD_CROSS;
        }
        if (s_roteiro_q > 40 && s_medido) {
            Log(s_medidas.vu0_ok && s_medidas.vu1_mem_ok && s_medidas.vif1_ok ? "TESTE medidas OK" : "TESTE FAIL medidas com erro");
            s_roteiro = 3, s_roteiro_q = 0;
        }
        return 0;
    case 3:
        if (s_roteiro_q == 120) { /* dois segundos no painel das medidas (a foto); depois o monitor no modo alta (ES18 B) */
            s_sel = ITEM_MONITOR;
            return PAD_CROSS;
        }
        if (s_roteiro_q == 360) { /* quatro segundos no alta (10 quadros de 320x224 ao PC) */
            Log(s_monitor == MON_ALTA ? "TESTE monitor no modo alta" : "TESTE FAIL o monitor nao passou para o modo alta");
            printf("PS2ENGINE:CENTRAL TESTE monitor %s (o ultimo quadro confirmado: %d)\n",
                   MonitorVistoAgora() ? "visto pelo PC" : "FAIL o PC nao confirmou", Rede_MonitorVisto(NULL));
            s_sel = ITEM_JOGOS;
            return PAD_CROSS;
        }
        if (s_roteiro_q > 370 && Rede_ListaPronta()) {
            JuntarJogosDoPc();
            printf("PS2ENGINE:CENTRAL TESTE lista %d jogo(s) (%d do disco)\n", s_njogos, s_njogos_disco);
            s_roteiro = 4, s_roteiro_q = 0;
        }
        return 0;
    case 4:
        if (s_roteiro_q == 120) {
            for (int i = 0; i < s_njogos; i++)
                if (s_jogos[i].origem == ORIGEM_PC) {
                    s_sel_jogo = i;
                    return PAD_CROSS;
                }
            Log("TESTE FAIL nenhum jogo do PC na lista");
            s_roteiro = 99;
        }
        return 0;
    case 10:
        if (s_voltou) { /* o jogo voltou sozinho: a prova da volta; o roteiro para aqui (senão abriria o jogo de novo) */
            Log("TESTE volta OK: o jogo do disco voltou ao menu da Central");
            s_roteiro = 99;
            return 0;
        }
        s_teste_volta = 1;
        if (s_roteiro_q == 60) {
            s_sel = ITEM_JOGOS;
            return PAD_CROSS;
        }
        if (s_roteiro_q == 180) {
            printf("PS2ENGINE:CENTRAL TESTE lista do disco %d jogo(s)\n", s_njogos_disco);
            for (int i = 0; i < s_njogos; i++)
                if (s_jogos[i].origem == ORIGEM_DISCO) {
                    s_sel_jogo = i;
                    return PAD_CROSS;
                }
            Log("TESTE FAIL nenhum jogo dentro do disco");
            s_roteiro = 99;
        }
        return 0;
    }
    return 0;
}
#endif

/* ------------------------------------------------------------------ o começo */

static void IniciarIop(void)
{
    /* o IOP zerado antes (aberta pelo OPL, a Central recebe os módulos do OPL carregados: a lição da bancada, 14/11) */
    SifInitRpc(0);
    while (!SifIopReset("", 0)) {
    }
    while (!SifIopSync()) {
    }
    SifInitRpc(0);
    SifLoadFileInit();
    SifInitIopHeap();
    sbv_patch_enable_lmb();
    sbv_patch_disable_prefix_check();
    int a = SifLoadModule("rom0:SIO2MAN", 0, NULL), b = SifLoadModule("rom0:PADMAN", 0, NULL);
    if (a >= 0 && b >= 0) {
        padInit(0);
        s_pad_ok = padPortOpen(0, 0, s_padbuf) != 0;
    }
    /* o leitor e o serviço dele carregados na mão, como o PS2Temps faz (o pacote do usuário, 20/11): com o IOP zerado,
     * o CDVDMAN e o CDVDFSV da ROM; sem eles, os comandos S do Mechacon (a temperatura) não responderam no SCPH-90006.
     * Se um já estiver no IOP, o carregamento só recusa (sem efeito) */
    int cm = SifLoadModule("rom0:CDVDMAN", 0, NULL), cf = SifLoadModule("rom0:CDVDFSV", 0, NULL);
    s_mc_ok = a >= 0 && SifLoadModule("rom0:MCMAN", 0, NULL) >= 0 && SifLoadModule("rom0:MCSERV", 0, NULL) >= 0; /* PRDS11 */
    sceCdInit(SCECdINoD); /* o leitor sem esperar disco (a lição da bancada no SCPH-90006) */
    printf("PS2ENGINE:CENTRAL INIT SIO2MAN=%d PADMAN=%d CDVDMAN=%d CDVDFSV=%d controle=%d\n", a, b, cm, cf, s_pad_ok);
}

static void LerCfg(CentralCfg *cfg)
{
    char lugares[3][48];
    snprintf(lugares[0], sizeof lugares[0], "host:PRDS.CFG");
    snprintf(lugares[1], sizeof lugares[1], "%s/PRDS/PRDS.CFG", s_dev);
    snprintf(lugares[2], sizeof lugares[2], "%s/PRDS.CFG", s_dev);
    for (unsigned i = 0; i < 3; i++) {
        if (i == 0 && !s_no_pc) continue;
        if (i >= 1 && (s_no_pc || !s_pd_achado)) continue;
        int fd = open(lugares[i], O_RDONLY);
        if (fd < 0) continue;
        close(fd);
        if (Rede_LerCfg(lugares[i], cfg)) {
            snprintf(s_cfg_fonte, sizeof s_cfg_fonte, "%s", i == 0 ? "host" : "pendrive");
            printf("PS2ENGINE:CENTRAL CFG lido de %s (%s, servidor %s)\n", lugares[i], cfg->dhcp ? "DHCP" : "endereco fixo",
                   cfg->tem_servidor ? "configurado" : "FALTA");
            return;
        }
    }
    /* o PRDS.CFG de dentro da ISO, guardado na memória antes de zerar o IOP (LerJogosDoDisco) */
    if (s_cfg_disco[0] && Rede_LerCfgTexto(s_cfg_disco, cfg)) {
        snprintf(s_cfg_fonte, sizeof s_cfg_fonte, "iso");
        printf("PS2ENGINE:CENTRAL CFG lido de dentro da ISO (%s, servidor %s)\n", cfg->dhcp ? "DHCP" : "endereco fixo",
               cfg->tem_servidor ? "configurado" : "FALTA");
        return;
    }
    Rede_CfgPadrao(cfg);
    Log("CFG sem o PRDS.CFG: a rede liga pelo DHCP, sem saber onde esta o PC");
}

/* um passo do começo na tela (2 quadros: o texto aparece mesmo que o passo trave) e no registro */
static void Etapa(int n, const char *texto)
{
    printf("PS2ENGINE:CENTRAL ETAPA %d %s\n", n, texto);
    for (int k = 0; k < 2; k++) {
        float t = (float)Tela_Vsyncs() / 60.0f;
        char l[64];
        Tela_Comecar();
        Tela_Fundo(t);
        Cabecalho(t);
        Tela_Painel(80.0f, 160.0f, 560.0f, 300.0f);
        snprintf(l, sizeof l, "Começando (passo %d de 6)", n);
        Tela_TextoSombra(100.0f, 178.0f, 2, Branco(), l);
        Tela_TextoSombra(100.0f, 214.0f, 1, Verde(), texto);
        Tela_TextoSombra(100.0f, 270.0f, 1, Suave(), "Se a tela parar aqui, fotografe: este é o passo que travou.");
        Tela_Terminar();
    }
}

int main(int argc, char *argv[])
{
    snprintf(s_origem, sizeof s_origem, "%s", argc > 0 && argv[0] ? argv[0] : "");
    s_no_pc = strncmp(s_origem, "host:", 5) == 0;
    s_voltou = argc > 1 && argv[1] && strcmp(argv[1], "VOLTOU") == 0;
    printf("PS2ENGINE:CENTRAL INICIO versao %s (%s)%s%s\n", VERSAO, s_no_pc ? "aberta pelo host: do PC" : "aberta pelo disco ou pendrive",
           s_voltou ? " de volta de um jogo" : "",
#ifdef PS2_ENTREGA
           " entrega"
#else
           ""
#endif
    );
    /* a tela PRIMEIRO, e cada passo do começo escrito nela antes de acontecer (o 2º teste no SCPH-90006, 19/11: a TV
     * ficou com a imagem de antes, sem dizer onde a Central parou; a mesma lição da bancada em 14/11). O GS e o vsync não
     * dependem do IOP */
    ChangeThreadPriority(GetThreadId(), 0x50);
    if (!Tela_Ligar()) {
        Log("FAIL a tela nao ligou");
        SleepThread();
    }
    Etapa(1, "Ligando a Central...");
    /* aberta pelo disco (o OPL emulando a ISO): lê o disco ANTES de zerar o IOP (LerJogosDoDisco). O newlib do ps2sdk
     * liga o fileio de novo sozinho depois do SifIopReset (ele conta os reinícios do IOP) */
    int do_disco = strncmp(s_origem, "cdrom0:", 7) == 0;
    if (do_disco) {
        Etapa(2, "Lendo o disco (a lista, os jogos e o PRDS.CFG)...");
        SifInitRpc(0);
        LerJogosDoDisco(1);
    }
    Etapa(3, "Zerando o IOP e ligando o controle...");
    IniciarIop();
    if (!s_no_pc) {
        Etapa(4, "Ligando o pendrive (até 10 s)...");
        LigarPendrive();
        DetectarPendrive();
    }
    Etapa(5, "Lendo o PRDS.CFG (onde está o PC)...");
    CentralCfg cfg;
    LerCfg(&cfg);
    if (!do_disco) LerJogosDoDisco(0);

    s_vram_teste = graph_vram_allocate(256, 128, GS_PSM_32, GRAPH_ALIGN_BLOCK);
    Etapa(6, "Ligando a placa de rede...");
    Rede_Iniciar(&cfg);
    Log("PRONTA o menu na tela");
    if (s_voltou) Avisar("De volta do jogo: este é o menu da Central.");

    u32 antes = 0, ticks_soma = 0, q_seg = 0, vs_seg = Tela_Vsyncs();
    for (;;) {
        float t = (float)Tela_Vsyncs() / 60.0f;
        MedirPasso(); /* um passo da medição por quadro, se houver uma em curso */
        if (s_tela == T_ABRINDO) AndarAbrir();
        if (s_tela == T_JOGOS && Rede_ListaPronta()) JuntarJogosDoPc();

        Tela_Comecar();
        Desenhar(t);
        ticks_soma += Tela_Terminar();
        s_quadros++;
        q_seg++;
        Rede_Vigiar(); /* ES17: o prazo do ping bloqueante */
        /* o começo inteiro, para o PC (uma vez, na 1ª conexão): de onde veio o PRDS.CFG, o pendrive, os jogos do disco */
        if (!s_inicio_mandado && Rede_Estado() == REDE_CONECTADA) {
            int guardados = 0;
            for (int i = 0; i < s_njogos_disco; i++) guardados += s_disco_elf[i] != NULL;
            char l[240];
            snprintf(l, sizeof l,
                     "PRDS:INICIO origem=%s voltou=%d cfg=%s pendrive=%s pendrive_s=%.1f grava=%d usbd=%d/%d bdm=%d/%d fatfs=%d/%d usbmass=%d/%d "
                     "jogos_disco=%d guardados=%d",
                     s_no_pc ? "host" : (strncmp(s_origem, "cdrom0:", 7) == 0 ? "disco" : "outro"), s_voltou, s_cfg_fonte,
                     s_no_pc ? "-" : (s_pd_achado ? s_dev : "nao_achado"), (double)s_pd_segundos, s_pd_grava, s_pd_mod[0], s_pd_res[0],
                     s_pd_mod[1], s_pd_res[1], s_pd_mod[2], s_pd_res[2], s_pd_mod[3], s_pd_res[3], s_njogos_disco, guardados);
            Rede_Linha(l);
            Rede_ConferirIop(l, sizeof l);
            Mandar(l);
            s_inicio_mandado = 1;
        }
        /* ES18: a tela pequena ao PC (só com o PC conectado e a thread livre do quadro anterior) */
        /* a cada 12 quadros no normal (5 por segundo) e 24 no alta (2,5 por segundo, 4 vezes os bytes) */
        if (s_monitor != MON_DESLIGADO && s_quadros % (s_monitor == MON_ALTA ? 24u : 12u) == 0 && Rede_Estado() == REDE_CONECTADA) {
            u32 t0 = cpu_ticks();
            int ml = 0, ma = 0;
            if (Tela_Miniatura(s_mini, s_monitor == MON_ALTA, &ml, &ma)) {
                float ms = (float)(cpu_ticks() - t0) / TICKS_MS;
                s_monitor_ms = s_monitor_ms > 0.0f ? s_monitor_ms * 0.9f + ms * 0.1f : ms;
                if (ms > s_monitor_pior_ms) s_monitor_pior_ms = ms;
                Rede_MandarQuadro(s_mini, ml, ma);
            }
        }
        if (s_confirma > 0) s_confirma--;
        if (s_aviso_q > 0) s_aviso_q--;

        /* o FPS e o tempo do quadro (o trabalho do EE e do GS, sem a espera do vsync), uma vez por segundo */
        if (Tela_Vsyncs() - vs_seg >= 60) {
            u32 vs = Tela_Vsyncs() - vs_seg;
            s_fps = (float)q_seg * 60.0f / (float)vs;
            s_quadro_ms = (float)ticks_soma / (float)q_seg / TICKS_MS;
            if (s_telemetria) {
                char l[200];
                unsigned fr, fd;
                Rede_Fila(&fr, &fd);
                snprintf(l, sizeof l, "PRDS:CENTRAL q=%u fps=%.1f quadro_ms=%.2f rede=%d estourou=%d monitor=%d monitor_ms=%.2f monitor_pior_ms=%.2f fila_recusadas=%u fila_tiradas=%u",
                         (unsigned)s_quadros, (double)s_fps, (double)s_quadro_ms, (int)Rede_Estado(), Tela_Estourou(), Rede_QuadrosMandados(),
                         (double)s_monitor_ms, (double)s_monitor_pior_ms, fr, fd);
                if (Rede_Estado() == REDE_CONECTADA) Rede_Linha(l);
                if (s_quadros % 600u < 60u) printf("PS2ENGINE:%s\n", l);
            }
            vs_seg = Tela_Vsyncs();
            q_seg = 0;
            ticks_soma = 0;
        }

        u32 b = PadLer(), novo = b & ~antes;
        antes = b;
#ifdef CENTRAL_TESTE
        novo |= Roteiro();
#endif
        Controle(novo);
    }
    return 0;
}
