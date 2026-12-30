/* projects/MeuJogoPS1/src/discos.c
 *
 * Multi-CD (DT-119): que disco está no leitor e a troca de disco pela tampa. Ver include/discos.h.
 * Fontes: psx-spx, "CDROM - Status Commands" (bit 4 ShellOpen; o Nop limpa o bit quando a tampa está fechada; "the
 * game can then send Nop commands, looping until bit 4 is cleared to detect when the new disc has been inserted") e o
 * psxcd.h do PSn00bSDK (CdlNop, CdlStop, CdlStatShellOpen, CdSearchFile; o psxcd volta a ler o sistema de arquivos
 * depois que a tampa abre).
 */
#include "discos.h"
#include "cd_stream.h"
#include "world_rooms.h"
#include "music.h"
#include "cd_audio.h"
#include <psxcd.h>
#include <string.h>

extern const RoomDefinition g_WorldRooms[];
extern const uint32_t g_WorldRoomCount;
extern const uint8_t g_WorldRoomDisc[];
extern const uint8_t g_WorldDiscCount;
extern const char g_WorldDiscGameId[9];

#define FASE_PARADO      0
#define FASE_ABRIR       1   /* esperando o bit ShellOpen */
#define FASE_FECHAR      2   /* a tampa abriu: esperando o Nop sem o bit */
#define FASE_LER         3   /* a tampa fechou: lendo o DISCO.ID (o disco pode estar girando ainda) */

#define LER_A_CADA       30u /* quadros entre duas tentativas de ler o DISCO.ID (o disco girando) */
#define LER_TENTATIVAS   20u /* depois disso o disco não é deste jogo: DISCO ERRADO */

static int s_atual;          /* 0 = disco único */
static int s_pedido;
static int s_fase;
static uint32_t s_quadros, s_tentativas, s_tampa, s_errados;
static char s_msg[40];
static uint32_t s_buf[2048 / 4] __attribute__((aligned(4)));

/* Lê o DISCO.ID do disco do leitor: o número do disco (1..), 0 se não tem (disco único) e -1 se é de outro jogo ou
 * não deu para ler. */
static int ler_id(void) {
#if defined(__mips__)
    CdlFILE f;
    Music_CdBusy();
    if (!CdSearchFile(&f, "\\DISCO.ID;1")) return CdIsoError() == CdlIsoOkay ? 0 : -1;
    if (f.size <= 0 || f.size > (int)sizeof(s_buf) - 1) return -1;
    if (!CdControl(CdlSetloc, (const uint8_t *)&f.pos, NULL)) return -1;
    if (!CdRead(1, s_buf, CdlModeSpeed) || CdReadSync(0, NULL) != 0) return -1;
    char *t = (char *)s_buf;
    t[f.size] = 0;
    /* PS1DISCO \n id(8) \n disco \n total \n */
    if (strncmp(t, "PS1DISCO\n", 9) != 0) return -1;
    if (strncmp(t + 9, g_WorldDiscGameId, 8) != 0 || t[17] != '\n') return -1;
    int d = 0;
    for (const char *p = t + 18; *p >= '0' && *p <= '9'; p++) d = d * 10 + (*p - '0');
    return d >= 1 && d <= (int)g_WorldDiscCount ? d : -1;
#else
    return 0;
#endif
}

static void parar_disco(void) {
#if defined(__mips__)
    CDAudio_Stop();
    CdControlB(CdlStop, NULL, NULL); /* o motor para: a tampa já pode abrir (psx-spx: "some games send a Stop") */
#endif
}

static int status_nop(void) {
#if defined(__mips__)
    uint8_t res[4] = { 0 };
    CdControlB(CdlNop, NULL, res);
    return CdStatus();
#else
    return 0;
#endif
}

static void escrever(const char *a, int n) {
    int i = 0;
    for (; a[i] && i < (int)sizeof(s_msg) - 3; i++) s_msg[i] = a[i];
    if (n > 0) {
        s_msg[i++] = ' ';
        s_msg[i++] = (char)('0' + n);
    }
    s_msg[i] = 0;
}

void Discos_Init(void) {
    s_fase = FASE_PARADO;
    s_atual = g_WorldDiscCount > 1 ? ler_id() : 0;
    if (s_atual < 0) s_atual = 0; /* sem um DISCO.ID válido: trata como o disco com tudo */
    s_msg[0] = 0;
}

int Discos_Atual(void) { return s_atual; }

int Discos_Total(void) { return g_WorldDiscCount > 0 ? g_WorldDiscCount : 1; }

int Discos_DaSala(uint32_t room_id) {
    for (uint32_t i = 0; i < g_WorldRoomCount; i++) {
        if (g_WorldRooms[i].id == room_id) return g_WorldRoomDisc[i] ? g_WorldRoomDisc[i] : 1;
    }
    return 1;
}

bool Discos_SalaPresente(uint32_t room_id) { return s_atual == 0 || Discos_DaSala(room_id) == s_atual; }

void Discos_PedirTroca(int disco) {
    s_pedido = disco;
    s_quadros = s_tentativas = s_tampa = s_errados = 0;
    CdIndex_Clear(); /* DT-418: o índice era do disco que sai */
    parar_disco();
    s_fase = FASE_ABRIR;
    escrever("INSIRA O DISCO", disco);
}

void Discos_Cancelar(void) {
    s_fase = FASE_PARADO;
    s_msg[0] = 0;
#if defined(__mips__)
    CdControlB(CdlStandby, NULL, NULL); /* "starts the spindle motor if it was previously stopped" (psxcd.h) */
#endif
}

int Discos_Atualizar(void) {
    if (s_fase == FASE_PARADO) return DISCOS_OK;
    s_quadros++;
    if (s_fase == FASE_ABRIR) {
        if (status_nop() & CdlStatShellOpen) {
            s_tampa++;
            s_fase = FASE_FECHAR;
            escrever("TROQUE O DISCO E FECHE A TAMPA", 0);
        }
        return DISCOS_ESPERANDO;
    }
    if (s_fase == FASE_FECHAR) {
        if (!(status_nop() & CdlStatShellOpen)) {
            s_fase = FASE_LER;
            s_tentativas = 0;
            s_quadros = LER_A_CADA; /* a primeira tentativa já neste quadro */
            escrever("LENDO O DISCO", 0);
        }
        return DISCOS_ESPERANDO;
    }
    /* FASE_LER: uma tentativa a cada LER_A_CADA quadros (o disco acabou de entrar e pode estar girando) */
    if (s_quadros < LER_A_CADA) return DISCOS_ESPERANDO;
    s_quadros = 0;
    if (status_nop() & CdlStatShellOpen) { /* abriu de novo no meio da leitura */
        s_tampa++;
        s_fase = FASE_FECHAR;
        return DISCOS_ESPERANDO;
    }
    int d = ler_id();
    if (d == s_pedido) {
        s_atual = d;
        CdIndex_Load(); /* DT-418: o índice do disco novo */
        s_fase = FASE_PARADO;
        s_msg[0] = 0;
        return DISCOS_OK;
    }
    if (d < 0 && ++s_tentativas < LER_TENTATIVAS) return DISCOS_ESPERANDO;
    /* outro disco deste jogo, um disco de outro jogo ou sem DISCO.ID: para de novo e pede a troca */
    s_errados++;
    parar_disco();
    s_fase = FASE_ABRIR;
    escrever("DISCO ERRADO: INSIRA O DISCO", s_pedido);
    return DISCOS_ESPERANDO;
}

const char *Discos_Mensagem(void) { return s_msg; }

uint32_t Discos_TampaAbriu(void) { return s_tampa; }

uint32_t Discos_Errados(void) { return s_errados; }
