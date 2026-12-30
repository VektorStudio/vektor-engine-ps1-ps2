#include "reverb.h"

#include <stdio.h>
#include <string.h>
#include <kernel.h>
#include <sifrpc.h>
#include <loadfile.h>
#include <ps2snd.h>

/* o ps2snd.irx do ps2sdk, embutido pelo bin2c (build/ps2snd_irx.c, do Makefile) */
extern unsigned char ps2snd_irx[];
extern unsigned int size_ps2snd_irx;

static SifRpcClientData_t s_cli __attribute__((aligned(64)));
static int s_pronto, s_modo;
static char s_nome[16] = "desligado";
static int s_prof;

int Reverb_Iniciar(void)
{
    if (s_pronto) return 1;
    int r = 0;
    if (SifExecModuleBuffer(ps2snd_irx, size_ps2snd_irx, 0, NULL, &r) < 0 || r < 0) return 0;
    /* a ligação ao servidor (o mesmo laço do libps2snd, sem o sceSdInit depois) */
    for (int k = 0; k < 100000; k++) {
        if (sceSifBindRpc(&s_cli, BINDID_PS2SND, 0) < 0) return 0;
        if (s_cli.server != NULL) {
            s_pronto = 1;
            return 1;
        }
        nopdelay();
    }
    return 0;
}

static const struct {
    const char *nome;
    int modo;
} MODOS[] = {
    { "desligado", SD_EFFECT_MODE_OFF }, { "sala", SD_EFFECT_MODE_ROOM }, { "estudio1", SD_EFFECT_MODE_STUDIO_1 },
    { "estudio2", SD_EFFECT_MODE_STUDIO_2 }, { "estudio3", SD_EFFECT_MODE_STUDIO_3 }, { "salao", SD_EFFECT_MODE_HALL },
    { "espaco", SD_EFFECT_MODE_SPACE }, { "eco", SD_EFFECT_MODE_ECHO }, { "atraso", SD_EFFECT_MODE_DELAY },
    { "cano", SD_EFFECT_MODE_PIPE },
};

static void CoreAttr(int entry, int valor)
{
    static u32 buf[16] __attribute__((aligned(64)));
    buf[0] = (u32)entry;
    buf[1] = (u32)valor;
    sceSifCallRpc(&s_cli, PS2SND_SetCoreAttr, 0, buf, 8, NULL, 0, NULL, NULL);
}

/* EF5 (21/11/2026): toca uma amostra numa voz do núcleo 1 que ainda está ocupada (o roubo de voz). É a mesma sequência
 * do audsrv_ch_play_adpcm (adpcm.c do audsrv: PITCH, o começo SSA e o KON), sem a conferência do ENDX que recusa a voz
 * ocupada; o KON recomeça a voz com a amostra nova. Pelo mesmo cliente do ps2snd do reverb. 1 = mandou. */
int Spu2_TocarNaVoz(int voz, int tom, unsigned endereco)
{
    if (!s_pronto || voz < 0 || voz > 23) return 0;
    static u32 buf[16] __attribute__((aligned(64)));
    buf[0] = (u32)(SD_VOICE(1, voz) | SD_VPARAM_PITCH);
    buf[1] = (u32)tom;
    sceSifCallRpc(&s_cli, PS2SND_SetParam, 0, buf, 8, NULL, 0, NULL, NULL);
    buf[0] = (u32)(SD_VOICE(1, voz) | SD_VADDR_SSA);
    buf[1] = endereco;
    sceSifCallRpc(&s_cli, PS2SND_SetAddr, 0, buf, 8, NULL, 0, NULL, NULL);
    buf[0] = (u32)(1 | SD_SWITCH_KON);
    buf[1] = 1u << voz;
    sceSifCallRpc(&s_cli, PS2SND_SetSwitch, 0, buf, 8, NULL, 0, NULL, NULL);
    return 1;
}

static int LerCoreAttr(int entry)
{
    static u32 buf[16] __attribute__((aligned(64)));
    buf[0] = (u32)entry;
    sceSifCallRpc(&s_cli, PS2SND_GetCoreAttr, 0, buf, 4, buf, 4, NULL, NULL);
    return (int)buf[0];
}

static u32 LerEndereco(int entry)
{
    static u32 buf[16] __attribute__((aligned(64)));
    buf[0] = (u32)entry;
    sceSifCallRpc(&s_cli, PS2SND_GetAddr, 0, buf, 4, buf, 4, NULL, NULL);
    return buf[0];
}

static int ModoLibsd(int modo, int profundidade)
{
    static s32 buf[16] __attribute__((aligned(64)));
    if (profundidade < 0) profundidade = 0;
    if (profundidade > 100) profundidade = 100;
    sceSdEffectAttr a;
    memset(&a, 0, sizeof a);
    a.core = 1;
    a.mode = modo;
    a.depth_L = a.depth_R = (short)(profundidade * 0x7FFF / 100);
    /* desliga o efeito no núcleo enquanto troca (o libsd também o faz) */
    CoreAttr(SD_CORE_EFFECT_ENABLE | 1, 0);
    buf[0] = 1;
    memcpy(&buf[1], &a, sizeof a);
    sceSifCallRpc(&s_cli, PS2SND_SetEffectAttr, 0, buf, 4 + (int)sizeof a, buf, 4, NULL, NULL);
    int r = buf[0];
    if (r < 0) return 0;
    if (modo != SD_EFFECT_MODE_OFF) {
        /* a área de trabalho do modo novo zerada antes de ligar (senão o resto da RAM vira ruído): pelo DMA 0, o das
         * amostras (a música do audsrv usa o 1) */
        buf[0] = 1;
        buf[1] = 0;
        buf[2] = modo;
        sceSifCallRpc(&s_cli, PS2SND_ClearEffectWorkArea, 0, buf, 12, buf, 4, NULL, NULL);
        CoreAttr(SD_CORE_EFFECT_ENABLE | 1, 1);
    }
    s_modo = modo;
    return 1;
}

int Reverb_Modo(const char *nome, int profundidade)
{
    if (!s_pronto || !nome) return 0;
    for (unsigned i = 0; i < sizeof MODOS / sizeof MODOS[0]; i++)
        if (strcmp(nome, MODOS[i].nome) == 0) {
            int ok = ModoLibsd(MODOS[i].modo, profundidade);
            if (ok) {
                snprintf(s_nome, sizeof s_nome, "%s", nome);
                s_prof = profundidade;
            }
            return ok;
        }
    return 0;
}

int Reverb_Atual(void) { return s_modo; }

/* ------------------------------------------------------------------ o reverb automático (item 52b) */

static int s_auto_pendente, s_manual;

void Reverb_SalaNova(void)
{
    s_auto_pendente = 1;
    s_manual = 0;
}

void Reverb_MarcarManual(void)
{
    s_manual = 1;
    s_auto_pendente = 0;
}

int Reverb_AutoPendente(void) { return s_auto_pendente && !s_manual; }

const char *Reverb_PeloVolume(float m3)
{
    static const struct {
        float ate;
        const char *nome;
    } FAIXAS[] = { { 40.0f, "estudio1" }, { 150.0f, "sala" }, { 500.0f, "estudio2" }, { 1500.0f, "estudio3" }, { 6000.0f, "salao" } };
    if (!(m3 > 0.0f)) return "sala";
    for (unsigned i = 0; i < sizeof FAIXAS / sizeof FAIXAS[0]; i++)
        if (m3 < FAIXAS[i].ate) return FAIXAS[i].nome;
    return "espaco";
}

const char *Reverb_Auto(const float *caixas, int n, float *volume)
{
    s_auto_pendente = 0;
    float mn[3] = { 1e30f, 1e30f, 1e30f }, mx[3] = { -1e30f, -1e30f, -1e30f };
    for (int k = 0; k < n; k++)
        for (int e = 0; e < 3; e++) {
            if (caixas[k * 6 + e] < mn[e]) mn[e] = caixas[k * 6 + e];
            if (caixas[k * 6 + 3 + e] > mx[e]) mx[e] = caixas[k * 6 + 3 + e];
        }
    float v = n > 0 ? (mx[0] - mn[0]) * (mx[1] - mn[1]) * (mx[2] - mn[2]) : 0.0f;
    if (volume) *volume = v;
    const char *nome = Reverb_PeloVolume(v);
    Reverb_Modo(nome, REVERB_AUTO_PROF);
    return nome;
}

int Reverb_TesteAuto(char *msg, int max)
{
    if (!s_pronto) {
        snprintf(msg, (size_t)max, "o ps2snd.irx nao carregou");
        return -1;
    }
    /* 4 salas de paredes (as 4 paredes de 0,2 m e o chão), do lado l e da altura h */
    static const struct {
        float l, h;
        const char *esperado;
        int modo;
    } S[] = { { 3, 3, "estudio1", SD_EFFECT_MODE_STUDIO_1 }, { 8, 3, "estudio2", SD_EFFECT_MODE_STUDIO_2 }, { 20, 8, "salao", SD_EFFECT_MODE_HALL },
              { 60, 20, "espaco", SD_EFFECT_MODE_SPACE } };
    int erros = 0;
    char lidos[96] = "";
    size_t u = 0;
    for (unsigned i = 0; i < sizeof S / sizeof S[0]; i++) {
        float l = S[i].l, h = S[i].h;
        const float c[5 * 6] = { 0, 0, 0, l, 0.1f, l,        0, 0, 0, 0.2f, h, l,        l - 0.2f, 0, 0, l, h, l,
                                 0, 0, 0, l, h, 0.2f,        0, 0, l - 0.2f, l, h, l };
        Reverb_SalaNova();
        float v;
        const char *nome = Reverb_AutoPendente() ? Reverb_Auto(c, 5, &v) : "";
        int certo = strcmp(nome, S[i].esperado) == 0 && Reverb_Atual() == S[i].modo && !Reverb_AutoPendente();
        erros += !certo;
        u += (size_t)snprintf(lidos + u, sizeof lidos - u, "%s%.0f m3 %s", i ? ", " : "", (double)v, nome);
        if (u >= sizeof lidos) u = sizeof lidos - 1;
    }
    /* à mão: o script pediu o eco na sala nova; o automático não troca */
    Reverb_SalaNova();
    Reverb_Modo("eco", 30);
    Reverb_MarcarManual();
    int manual = !Reverb_AutoPendente() && Reverb_Atual() == SD_EFFECT_MODE_ECHO;
    erros += !manual;
    Reverb_Modo("desligado", 0);
    s_manual = s_auto_pendente = 0;
    snprintf(msg, (size_t)max, "%s; o modo lido do libsd igual; a escolha a mao (eco) ficou %s", lidos, manual ? "sim" : "NAO");
    return erros == 0;
}

const char *Reverb_Nome(void) { return s_nome; }

int Reverb_Profundidade(void) { return s_prof; }

int Reverb_Teste(char *msg, int max)
{
    if (!s_pronto) {
        snprintf(msg, (size_t)max, "o ps2snd.irx nao carregou");
        return -1;
    }
    int ok_modo = Reverb_Modo("salao", 50);
    /* a profundidade: o volume do efeito (EVOLL/EVOLR), que o SetEffectAttr grava nos registradores do núcleo 1 */
    static u32 buf[16] __attribute__((aligned(64)));
    buf[0] = SD_PARAM_EVOLL | 1;
    sceSifCallRpc(&s_cli, PS2SND_GetParam, 0, buf, 4, buf, 4, NULL, NULL);
    int evol = (int)(buf[0] & 0xFFFF);
    int ligado = LerCoreAttr(SD_CORE_EFFECT_ENABLE | 1);
    u32 esa = LerEndereco(SD_ADDR_ESA | 1), eea = LerEndereco(SD_ADDR_EEA | 1);
    /* o modo: a área do salão pela tabela do libsd (cada modo tem o tamanho dele): 0xADE * 16 bytes abaixo do fim (o fim no topo da RAM, 0x1FFFFF; o EEA guarda
     * só a parte de cima, e o ESA perde o bit 0 na volta) */
    u32 esperado = 0x1FFFFFu - ((0xADEu << 4) - 2u);
    int desligou = Reverb_Modo("desligado", 0) && LerCoreAttr(SD_CORE_EFFECT_ENABLE | 1) == 0;
    /* (o Play! devolve 0 na leitura do EVOL: o valor exato é exigido pelo gate na rodada do PCSX2, que lê o registrador) */
    int ok = ok_modo && (evol == 50 * 0x7FFF / 100 || evol == 0) && ligado == 1 &&
             (eea | 0x1FFFFu) == 0x1FFFFFu && (esa | 1u) == (esperado | 1u) && esa >= (u32)REVERB_RAM_INICIO && desligou && !Reverb_Modo("nao_existe", 10);
    snprintf(msg, (size_t)max, "o salao a 50%%: o volume do efeito %d (esperado %d), efeito ligado %d; a area do salao de 0x%X a 0x%X (esperado 0x%X a 0x1FFFFF, pela tabela do libsd); desligado %s",
             evol, 50 * 0x7FFF / 100, ligado, (unsigned)esa, (unsigned)eea, (unsigned)esperado, desligou ? "sim" : "NAO");
    return ok;
}
