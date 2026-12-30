/* O painel de diagnóstico do jogo de teste do console: ver diagnostico.h. */
#include "diagnostico.h"
#include "controle.h"
#include "mundo.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <kernel.h>
#include <timer.h>
#include <libpad.h>
#ifdef PS2_DESENHO_VU1
#include "vu1.h"
#endif

int g_DiagSkinEE, g_DiagSemTex, g_DiagPersEE;
int g_DiagVuJog, g_DiagSkinVu;

/* os códigos: E + a posição do autoteste nesta lista (a mesma tabela de docs/ps2/TESTE_NO_CONSOLE.md); 999 = outro */
static const char *const NOMES[] = {
    "INIT_FAIL", "INIT_GS_OK", "VRAMTEST", "MATHTEST", "JOGADORTEST", "ANIMTEST", "PERSIA", "RECORTETEST", "CARTAOTEST",
    "CARTAOPC", "DISCOTEST", "PACOTETEST", "MODELTEST", "TEXTEST", "TEX4TEST", "TERRENO", "TERRENOJOGO", "SOMLOAD",
    "SOMTEST", "TEXTOLOAD", "TEXTOTEST", "LUATEST", "LUAJOGO", "MUSICATEST", "MUSICA", "USBTEST", "VIDEOTEST", "VIDEOSOM",
    "MPEGTEST", "MPEGGRANDE", "INTRO", "PADTEST", "DRAWTEST", "TELATEST", "VU1TEST", "SKINVU", "IOPPATCH", "REGISTROMC",
    "RESUMO", "LUZTEST", "FAIXATEST", "FAIXAVU", "PARTICULATEST", "PARTICULATELA", "SOMBRATEST", "SOMBRATELA", "LODTEST", "LODTELA", "OCTREETEST", "LZ4TEST", "TEXGS", "ESTRESSEDMA", "ESTRESSEFLOAT", "ESTRESSEGS", "ESTRESSESIF", "CRASHTEST", "CONTROLETEST", "TELALARGA", "AGUATEST", "AGUATELA", "IKTEST", "IKJOGO", "BLOOMTEST", "NEBLINATEST", "REFLEXOVU", "REFLEXOTELA", "INSPETORVRAM", "RECARGATEST", "ANELTEST", "MIRATEST", "MIRAJOGO", "UCABTEST", "RWTEST", "RWTELA", "RWTXDTEST", "RWTXDTELA", "RWNATIVO", "RECORTEVU", "RECORTETELA", "FLUXOTEST", "MARCASTEST", "SALATEST", "CAMERATEST", "CAMPOTEST", "ENTIDADETEST", "DIALOGOTEST", "DIALOGOTELA", "RWINSTTEST", "RWALFATEST", "SOMBRAPLANAR", "DECALTEST", "DECALTELA", "PAUSATEST", "PAUSATELA", "SOM3DTEST", "SOM3DJOGO", "CREDITOSTEST", "CREDITOSTELA", "REVERBTEST", "VOZTEST", "VOZDISCO", "SIMDTEST", "SPRITETEST", "SPRITETELA", "CAMADA2DTEST", "CAMADA2DTELA", "MEMMAPA", "INVTEST", "DOFTESTE", "SPAWNTEST", "SALACICLO", "IKRAMPA", "LUAQUADRO", "SPU2CHEIO", "OBJETOTEST", "LUZASSADATEST", "ATORTEST", "ATORJOGO", "CINEMATEST", "CINEJOGO", "MUSICAFAIXA", "AMBTEST", "AMBJOGO", "FITATEST", "FITAGRAVOU", "REPLAYTEST", "MUSICAUDIO",
};
#define N_NOMES ((int)(sizeof NOMES / sizeof NOMES[0]))
#define MAX_FALHAS 5
#define LINHA0 8 /* as linhas de texto do painel: 8..23 (o mundo.h do jogo de teste tem 24) */
#define PAINEL_X 420
#define PAINEL_Y 40
#define PASSO_Y 11

static void (*s_log)(const char *fmt, ...);
static int s_ok, s_falhas, s_pulos;
static char s_codigos[MAX_FALHAS][40];
static int s_n_codigos;
static u32 s_antes, s_tempo_acum;
static int s_quadros_acum, s_fps, s_lentos;
static u32 s_botoes_antes;

void Diag_Iniciar(void (*log)(const char *fmt, ...))
{
    s_log = log;
    if (s_log) s_log("PS2ENGINE:DIAG OK painel de diagnostico do jogo de teste (Select + Quadrado/Triangulo/Bola: as chaves de teste; L1 + R1 + Select: as barras do doutor)");
}

void Diag_Linha(const char *linha)
{
    if (strncmp(linha, "PS2ENGINE:", 10) != 0) return;
    const char *nome = linha + 10, *esp = strchr(nome, ' ');
    int ehfalha = 0;
    if (!esp) {
        if (strcmp(nome, "INIT_FAIL") == 0) ehfalha = 1; /* sem espaço: só o nome */
        else return;
    } else if (strncmp(esp, " OK", 3) == 0) {
        s_ok++;
        return;
    } else if (strncmp(esp, " SKIP", 5) == 0) {
        s_pulos++;
        return;
    } else if (strncmp(esp, " FAIL", 5) == 0 || strncmp(nome, "INIT_FAIL", 9) == 0) ehfalha = 1;
    if (!ehfalha) return;
    s_falhas++;
    size_t n = esp ? (size_t)(esp - nome) : strlen(nome);
    int cod = 999;
    for (int i = 0; i < N_NOMES; i++)
        if (strlen(NOMES[i]) == n && strncmp(NOMES[i], nome, n) == 0) cod = i + 1;
    /* o detalhe: o 1º número depois do nome (o que o autoteste mediu) */
    long det = 0;
    int achou = 0;
    for (const char *p = esp ? esp : nome + n; *p && !achou; p++) {
        if ((*p >= '0' && *p <= '9') || (*p == '-' && p[1] >= '0' && p[1] <= '9')) {
            det = strtol(p, 0, 10);
            achou = 1;
        }
    }
    if (s_n_codigos < MAX_FALHAS) {
        char nm[12];
        size_t c = n < sizeof nm - 1 ? n : sizeof nm - 1;
        memcpy(nm, nome, c);
        nm[c] = 0;
        snprintf(s_codigos[s_n_codigos++], sizeof s_codigos[0], "E%02d.%ld %s", cod, det, nm);
    }
}

static void Linha(Mundo *m, int i, const char *t, int r, int g, int b)
{
    Mundo_Texto(m, LINHA0 + i, PAINEL_X, PAINEL_Y + i * PASSO_Y, t, r, g, b);
}

static void Chave(const char *qual, int valor)
{
    if (s_log)
        s_log("PS2ENGINE:DIAGCHAVE %s=%d (skin_ee=%d sem_tex=%d pers_ee=%d)", qual, valor, g_DiagSkinEE, g_DiagSemTex, g_DiagPersEE);
}

u32 Diag_Quadro(void *mundo, u32 botoes, int quadro)
{
    Mundo *m = (Mundo *)mundo;
    /* o tempo do quadro pelo contador do EE (294.912.000 por segundo): mais de 2 vsyncs é um quadro lento */
    u32 agora = cpu_ticks();
    if (quadro > 0) {
        u32 dt = agora - s_antes;
        s_tempo_acum += dt;
        s_quadros_acum++;
        if (dt > 294912000u / 60u * 2u + 294912000u / 600u) s_lentos++;
        if (s_quadros_acum >= 30) {
            s_fps = (int)((294912000.0f * (float)s_quadros_acum) / (float)s_tempo_acum + 0.5f);
            s_tempo_acum = 0;
            s_quadros_acum = 0;
        }
    }
    s_antes = agora;
    /* as chaves: só na hora que aperta, com Select segurado */
    u32 novos = botoes & ~s_botoes_antes;
    s_botoes_antes = botoes;
    if (botoes & PAD_SELECT) {
        if (novos & PAD_SQUARE) {
            g_DiagSkinEE ^= 1;
            Chave("skin_ee", g_DiagSkinEE);
        }
        if (novos & PAD_TRIANGLE) {
            g_DiagSemTex ^= 1;
            Chave("sem_tex", g_DiagSemTex);
        }
        if (novos & PAD_CIRCLE) {
            g_DiagPersEE ^= 1;
            Chave("pers_ee", g_DiagPersEE);
        }
        /* Select + R1: 1 s dos 2 motores (o grande a 180), para sentir a vibração no console */
        if ((novos & PAD_R1) && !(botoes & PAD_L2)) {
            Controle_Vibrar(60, 180, 60);
            Chave("vibrar", 1);
        }
        /* Select + L2 + R2: uma leitura desalinhada de propósito, para ver a tela de crash (8.8) no console */
        if ((botoes & (PAD_L2 | PAD_R2)) == (PAD_L2 | PAD_R2) && (novos & (PAD_L2 | PAD_R2))) {
            Chave("crash", 1);
            volatile u32 *p = (volatile u32 *)0x00100003;
            (void)*p;
        }
        botoes &= ~(u32)(PAD_SELECT | PAD_SQUARE | PAD_TRIANGLE | PAD_CIRCLE);
    }
    if (quadro % 10 != 0) return botoes; /* o painel muda a cada 10 quadros (dá para ler) */
    char t[MUNDO_TEXTO_MAX];
    int i = 0;
    snprintf(t, sizeof t, "DIAG Q%d %dFPS", quadro, s_fps);
    Linha(m, i++, t, 110, 110, 110);
    snprintf(t, sizeof t, "OK%d FAIL%d SKIP%d", s_ok, s_falhas, s_pulos);
    Linha(m, i++, t, s_falhas ? 128 : 40, s_falhas ? 40 : 128, 40);
    for (int k = 0; k < MAX_FALHAS; k++) {
        if (k < s_n_codigos) Linha(m, i++, s_codigos[k], 128, 40, 40);
        else Linha(m, i++, k == 0 ? "sem falhas" : "", 70, 70, 70);
    }
    snprintf(t, sizeof t, "PERS %s %s", g_DiagSkinVu ? "VU-SKIN" : (g_DiagVuJog ? "VU" : "EE"), (g_DiagSemTex ? "SEM-TEX" : "TEX"));
    Linha(m, i++, t, 110, 110, 128);
    /* ao vivo: o que o console não conseguiu fazer agora (os códigos 70+) */
    char vivo[MUNDO_TEXTO_MAX] = "VIVO";
    int lotes = 0, faltou = 0;
#ifdef PS2_DESENHO_VU1
    lotes = Vu1_Lotes();
    faltou = Vu1_Faltou();
#endif
    snprintf(t, sizeof t, "VU1 L%d T%d EE%d", lotes, m->tri_vu1, m->tri_ee);
    Linha(m, i++, t, 110, 110, 110);
    int st = padGetState(0, 0);
    if (faltou) strcat(vivo, " E70");
    if (s_lentos > 0) strcat(vivo, " E71");
    if (st != PAD_STATE_STABLE && st != PAD_STATE_FINDCTP1) strcat(vivo, " E72");
#ifdef PS2_DESENHO_VU1
    if (quadro > 120 && m->tri_vu1 == 0) strcat(vivo, " E73");
#endif
    if (strlen(vivo) == 4) strcat(vivo, " ok");
    Linha(m, i++, vivo, strlen(vivo) > 7 ? 128 : 40, strlen(vivo) > 7 ? 40 : 128, 40);
    snprintf(t, sizeof t, "LENTOS %d TELAS 2", s_lentos);
    Linha(m, i++, t, 110, 110, 110);
    snprintf(t, sizeof t, "SEL+QUA skin %s", g_DiagSkinEE ? "EE" : "VU");
    Linha(m, i++, t, 90, 90, 120);
    snprintf(t, sizeof t, "SEL+TRI textura %s", g_DiagSemTex ? "NAO" : "SIM");
    Linha(m, i++, t, 90, 90, 120);
    snprintf(t, sizeof t, "SEL+BOL pers %s", g_DiagPersEE ? "EE" : "VU");
    Linha(m, i++, t, 90, 90, 120);
    Linha(m, i++, "L1+R1+SEL barras", 90, 90, 120);
    /* a BIOS do console (o rom0:ROMVER que o main.c leu): "2.30 A" no SCPH-90001 */
    extern char g_RomVer[];
    if (g_RomVer[0]) snprintf(t, sizeof t, "BIOS %c.%c%c %c %.8s", g_RomVer[1], g_RomVer[2], g_RomVer[3], g_RomVer[4], g_RomVer + 6);
    else snprintf(t, sizeof t, "BIOS do emulador");
    Linha(m, i++, t, 110, 110, 110);
    return botoes;
}
