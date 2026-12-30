/*
 * Bancada do PS2 (P77 Fase B, o Checkup geral): as sondas que o modo Rápido não faz. Só medidas reais; o que só o técnico
 * vê é pergunta na tela (a vibração, a imagem na TV).
 *
 * Fontes de comportamento (sem código copiado): o mapa da memória das VUs vista pelo EE (VU0: microprograma em
 * 0x11000000 e dados em 0x11004000, 4 KB cada; VU1: microprograma em 0x11008000 e dados em 0x1100C000, 16 KB cada; o
 * manual do EE e o ps2tek); o matrix_multiply do math3d do ps2sdk, que roda na VU0 em modo macro (vmulax/vmadd); o
 * retorno da partida de um módulo do IOP (loadcore.h do ps2sdk: 0 = ficou residente, 1 = saiu sem ficar, o que o
 * ps2dev9.irx faz quando não acha o DEV9).
 */
#include "bancada.h"
#include "controle.h"
#include "usb.h"

#include <stdio.h>
#include <string.h>
#include <malloc.h>
#include <math.h>
#include <dirent.h>
#include <kernel.h>
#include <sifrpc.h>
#include <loadfile.h>
#include <smod.h>
#include <libcdvd.h>
#include <libpad.h>
#include <math3d.h>
#include <audsrv.h>
#include <netman.h>
#include <librm.h>
#include <timer.h>
#include "som_iop.h"

BancadaGeral g_Geral;

/* ------------------------------------------------------------------ VU0/VU1 (memórias) e o cálculo da VU0 e da FPU */

/* March C- com acessos de 64 bits (ld/sd), salvando e devolvendo o conteúdo; devolve os erros */
static u64 s_vu_copia[2048] __attribute__((aligned(64)));
static int MarchVu(u32 endereco, u32 bytes, u32 *primeiro)
{
    volatile u64 *p = (volatile u64 *)endereco;
    u32 n = bytes / 8u;
    int erros = 0;
    for (u32 i = 0; i < n; i++) s_vu_copia[i] = p[i];
#define ERRO(i) do { if (!erros && primeiro) *primeiro = endereco + (u32)(i) * 8u; erros++; } while (0)
    const u64 z = 0, u = ~(u64)0;
    for (u32 i = 0; i < n; i++) p[i] = z;
    for (u32 i = 0; i < n; i++) { if (p[i] != z) ERRO(i); p[i] = u; }
    for (u32 i = 0; i < n; i++) { if (p[i] != u) ERRO(i); p[i] = z; }
    for (u32 i = n; i-- > 0;) { if (p[i] != z) ERRO(i); p[i] = u; }
    for (u32 i = n; i-- > 0;) { if (p[i] != u) ERRO(i); p[i] = z; }
    for (u32 i = 0; i < n; i++) if (p[i] != z) ERRO(i);
    for (u32 i = 0; i < n; i++) p[i] = ((u64)(endereco + i * 8u) << 32) | ((endereco + i * 8u) ^ 0xA5A5u);
    for (u32 i = 0; i < n; i++) if (p[i] != (((u64)(endereco + i * 8u) << 32) | ((endereco + i * 8u) ^ 0xA5A5u))) ERRO(i);
#undef ERRO
    for (u32 i = 0; i < n; i++) p[i] = s_vu_copia[i];
    return erros;
}

/* o núcleo da VU0 (modo macro): 4000 produtos de matriz encadeados, com as matrizes de partida fixas; o CRC dos bits */
static u32 NucleoVu0(void)
{
    static MATRIX a __attribute__((aligned(16))), b __attribute__((aligned(16))), c __attribute__((aligned(16)));
    for (int i = 0; i < 16; i++) {
        a[i] = (float)((i * 7) % 11) * 0.03125f + 0.5f;
        b[i] = (float)((i * 5) % 13) * 0.015625f - 0.1f;
    }
    for (int k = 0; k < 4000; k++) {
        matrix_multiply(c, a, b);
        /* volta para perto de 1 a cada passo (sem estourar nem zerar): divide pela soma da diagonal */
        float s = c[0] + c[5] + c[10] + c[15];
        if (s < 0.0f) s = -s;
        if (s < 0.001f) s = 1.0f;
        for (int i = 0; i < 16; i++) a[i] = c[i] / s + 0.0001f * (float)i;
    }
    return Bancada_Crc32(0, a, sizeof a);
}

/* o núcleo da FPU: contas escalares com raiz e divisão; o CRC dos bits */
static u32 NucleoFpu(void)
{
    float v[8];
    for (int i = 0; i < 8; i++) v[i] = 1.0f + (float)i * 0.125f;
    for (int k = 0; k < 20000; k++) {
        int i = k & 7;
        float x = v[i] * 1.0001f + v[(i + 3) & 7] * 0.5f;
        v[i] = sqrtf(x * x + 1.0f) / (1.0f + v[(i + 5) & 7] * 0.001f);
        if (v[i] > 1000.0f) v[i] *= 0.001f;
    }
    return Bancada_Crc32(0, v, sizeof v);
}

int Sonda_VuPasso(int modo)
{
    (void)modo;
    BancadaGeral *g = &g_Geral;
    Sonda_DefinirMensagem("VU0/VU1: memórias e cálculo (duas execuções iguais)...");
    static const struct {
        u32 end, tam;
    } areas[4] = { { 0x11000000u, 4096u }, { 0x11004000u, 4096u }, { 0x11008000u, 16384u }, { 0x1100C000u, 16384u } };
    g->vu_erros = 0;
    for (int i = 0; i < 4; i++) {
        u32 primeiro = 0;
        int e = MarchVu(areas[i].end, areas[i].tam, &primeiro);
        g->vu_area_erros[i] = e;
        if (e && !g->vu_erros) g->vu_primeiro_erro = primeiro;
        g->vu_erros += e;
    }
    g->vu_mem_medida = 1;
    g->vu0_crc1 = NucleoVu0();
    g->vu0_crc2 = NucleoVu0();
    g->fpu_crc1 = NucleoFpu();
    g->fpu_crc2 = NucleoFpu();
    g->calc_medido = 1;
    /* a referência de um console bom do mesmo BIOS e Mechacon (gravada quando o técnico marcou um console como bom): a
     * FPU e a VU do PS2 não são IEEE, então a referência só vem de um console de verdade, não do PC */
    u32 rv = 0, rf = 0;
    g->ref_tem = Bancada_LerReferencia(&rv, &rf);
    if (g->ref_tem) {
        g->ref_vu0_igual = rv == g->vu0_crc1;
        g->ref_fpu_igual = rf == g->fpu_crc1;
        Bancada_Log("PS2ENGINE:BANCADA REFERENCIA VU0 %s e FPU %s a do console bom de referencia", g->ref_vu0_igual ? "igual" : "DIFERENTE",
                    g->ref_fpu_igual ? "igual" : "DIFERENTE");
    } else {
        Bancada_Log("PS2ENGINE:BANCADA REFERENCIA ainda nao ha um console bom de referencia para este BIOS e Mechacon");
    }
    Bancada_Log("PS2ENGINE:BANCADA VU %s memorias VU0 %d/%d e VU1 %d/%d erros (microprograma/dados); calculo VU0 %08X %s, FPU %08X %s",
                g->vu_erros || g->vu0_crc1 != g->vu0_crc2 || g->fpu_crc1 != g->fpu_crc2 ? "FAIL" : "OK", g->vu_area_erros[0], g->vu_area_erros[1],
                g->vu_area_erros[2], g->vu_area_erros[3], (unsigned)g->vu0_crc1, g->vu0_crc1 == g->vu0_crc2 ? "estavel" : "INSTAVEL", (unsigned)g->fpu_crc1,
                g->fpu_crc1 == g->fpu_crc2 ? "estavel" : "INSTAVEL");
    return 1;
}

/* ------------------------------------------------------------------ expansão: DEV9 e USB */

extern unsigned char ps2dev9_irx[];
extern unsigned int size_ps2dev9_irx;

static int s_exp_passo;
/* o resultado da 1ª carga do ps2dev9 neste boot: o SondasGeral_Reiniciar não zera. Carregar de novo um dev9 que já está no
 * IOP sai "sem ficar" (a biblioteca já registrada) e virava "a baia não respondeu" na 2ª sessão (achado C5, 13/11) */
static int s_dev9_feito, s_dev9_id, s_dev9_ret, s_dev9_alheio;

int Sonda_ExpansaoPasso(int modo, u32 novos)
{
    (void)modo;
    BancadaGeral *g = &g_Geral;
    if (s_exp_passo == 0) {
        Sonda_DefinirMensagem("Expansão: a baia DEV9 (rede/HD) e o USB...");
        if (!s_dev9_feito) {
            /* um "dev9" que já estava no IOP antes da bancada (deixado pelo loader, o OPL por exemplo): a carga não diria
             * nada sobre a baia, então fica "não medido" */
            smod_mod_info_t info;
            if (smod_get_mod_by_name("dev9", &info)) {
                s_dev9_alheio = 1;
                s_dev9_id = info.id;
                s_dev9_ret = -1;
            } else {
                s_dev9_ret = -1;
                s_dev9_id = SifExecModuleBuffer(ps2dev9_irx, size_ps2dev9_irx, 0, NULL, &s_dev9_ret);
            }
            s_dev9_feito = 1;
        }
        int id = s_dev9_id, r = s_dev9_ret;
        g->dev9_id = id;
        g->dev9_ret = r;
        g->dev9_alheio = s_dev9_alheio;
        g->dev9_ok = !s_dev9_alheio && id >= 0 && r == 0;
        g->dev9_medido = !s_dev9_alheio;
        g->usb_estado = g_Med.origem_tipo == ORIGEM_PENDRIVE ? 3 : Usb_Iniciar(); /* 3 = a bancada abriu do pendrive */
        g->usb_medido = 1;
        /* BC12: a velocidade do pendrive de onde a bancada abriu (só dentro de BANCADA/) */
        Sonda_DefinirMensagem("Expansão: medindo a velocidade do pendrive (4 MB gravados e lidos em BANCADA/)...");
        g->usb_vel_medida = Bancada_VelocidadePendrive(&g->usb_kbs_grava, &g->usb_kbs_le, &g->usb_vel_errados);
        Bancada_Log("PS2ENGINE:BANCADA EXPANSAO dev9 id=%d ret=%d (%s); usb=%d", id, r,
                    s_dev9_alheio ? "ja estava no IOP antes da bancada: nao medido"
                                  : (g->dev9_ok ? "respondeu: ficou residente" : (id >= 0 ? "o modulo saiu sem ficar: sem DEV9" : "o modulo nao carregou")),
                    g->usb_estado);
        /* nas FAT o DEV9 é a baia de expansão (pode estar vazia): a pergunta separa "sem adaptador" de "com defeito" */
        int slim = g_Med.familia >= 0 && strstr(g_BancadaFamilias[g_Med.familia].id, "slim") != NULL;
        s_exp_passo = g->dev9_medido && !g->dev9_ok && !slim ? 1 : 2;
        if (g->dev9_medido && !g->dev9_ok && slim) g->dev9_resposta = 3; /* no Slim o DEV9 é interno */
        return 0;
    }
    if (s_exp_passo == 1) {
        Sonda_DefinirMensagem("A baia de expansão não respondeu.\nHá adaptador de rede ou HD instalado atrás do console?\nX = sim   CÍRCULO = não");
#ifdef BANCADA_TESTE
        novos |= PAD_CIRCLE;
#endif
        if (novos & PAD_CROSS) g->dev9_resposta = 1;
        else if (novos & PAD_CIRCLE) g->dev9_resposta = 2;
        else return 0;
        s_exp_passo = 2;
        return 0;
    }
    s_exp_passo = 0;
    return 1;
}

/* ------------------------------------------------------------------ SIF: o tempo de ida e volta de um pedido ao IOP */

static int CompararU32(const void *a, const void *b)
{
    u32 x = *(const u32 *)a, y = *(const u32 *)b;
    return x < y ? -1 : (x > y ? 1 : 0);
}

/* a raiz inteira de um u64 (Newton, sem float) */
static u64 RaizU64(u64 v)
{
    if (v < 2) return v;
    u64 x = v, y = (x + 1) / 2;
    while (y < x) {
        x = y;
        y = (x + v / x) / 2;
    }
    return x;
}

/* espera o próximo VSync (o bit VSINT do CSR do GS; limpo escrevendo 1) e devolve o Count do EE nesse instante; 0 = não veio */
static u32 ProximoVsync(void)
{
    volatile u64 *csr = (volatile u64 *)0x12001000;
    *csr = 8;
    u32 t0 = Bancada_Ciclos();
    while (!(*csr & 8))
        if (Bancada_Ciclos() - t0 > 40u * BANCADA_CICLOS_POR_MS) return 0;
    return Bancada_Ciclos();
}

/* os relógios: (1) o intervalo entre VSyncs pelo contador do EE (média e desvio padrão de 120 intervalos); (2) os ciclos do
 * EE contados entre viradas de segundo do relógio do Mechacon, por 10 segundos: os dois cristais são independentes, e a
 * diferença em ppm é o quanto um anda em relação ao outro (a borda do segundo é achada perguntando ao Mechacon sem parar:
 * a incerteza é o tempo de um pedido, ~0,1 ms, ou ~10 ppm em 10 s) */
static void MedirRelogios(BancadaGeral *g)
{
    u32 iv[120];
    u32 a = ProximoVsync();
    int n = 0;
    for (int i = 0; i < 120 && a; i++) {
        u32 b = ProximoVsync();
        if (!b) break;
        iv[n++] = b - a;
        a = b;
    }
    if (n >= 10) {
        u64 soma = 0, q = 0;
        u32 mn = 0xFFFFFFFFu, mx = 0;
        for (int i = 0; i < n; i++) {
            soma += iv[i];
            if (iv[i] < mn) mn = iv[i];
            if (iv[i] > mx) mx = iv[i];
        }
        u64 media = soma / (u64)n;
        for (int i = 0; i < n; i++) {
            s64 d = (s64)iv[i] - (s64)media;
            q += (u64)(d * d);
        }
        u64 desvio_ciclos = RaizU64(q / (u64)n);
        g->vsync_quadros = n;
        g->vsync_us_media = Bancada_Us((u32)media);
        g->vsync_us_min = Bancada_Us(mn);
        g->vsync_us_max = Bancada_Us(mx);
        g->vsync_ns_desvio = (u32)(desvio_ciclos * 1000000u / BANCADA_CICLOS_POR_MS);
    }
    /* os segundos do Mechacon; com o relógio já visto parado na Identificação, não espera os 14 s (o quadro longo dava a
     * volta no tempo da sonda: o baixo 4 da revisão final) */
    if (g_Med.rtc_medido && g_Med.rtc_andando == 0) return;
    Bancada_PassoAgora("Relógios: o relógio do Mechacon contra o do EE (até 14 s)..."); /* H7: o sceCdReadClock bloqueia sem prazo */
    sceCdCLOCK c;
    int seg0 = -1, viradas = 0;
    u64 ciclos = 0;
    u32 ultimo = 0, prazo = Bancada_Ciclos();
    u64 espera = 0;
    while (viradas <= 10) {
        u32 agora = Bancada_Ciclos();
        espera += agora - prazo;
        prazo = agora;
        if (espera > 14ull * 294912000ull) break; /* o relógio não virou em 14 s: não mede */
        if (sceCdReadClock(&c) != 1) break;
        int s = c.second;
        u32 t = Bancada_Ciclos();
        if (seg0 < 0) {
            seg0 = s;
            continue;
        }
        if (s != seg0) {
            if (viradas > 0) ciclos += t - ultimo;
            ultimo = t;
            seg0 = s;
            viradas++;
        }
    }
    if (viradas > 10) {
        g->relogio_segundos = 10;
        s64 esperado = 10ll * 294912000ll;
        g->relogio_ppm = (int)(((s64)ciclos - esperado) * 1000000ll / esperado);
        g->relogio_medido = 1;
    }
}

int Sonda_SifPasso(int modo)
{
    (void)modo;
    BancadaGeral *g = &g_Geral;
    static u32 t[300];
    if (g->sif_medido && !g->relogio_medido && !g->vsync_quadros) {
        MedirRelogios(g);
        if (g->relogio_medido)
            Bancada_Log("PS2ENGINE:BANCADA RELOGIO EE contra o relogio do Mechacon em %d s: %+d ppm; VSync %u us em media (min %u, max %u), desvio %u ns em %d quadros",
                        g->relogio_segundos, g->relogio_ppm, (unsigned)g->vsync_us_media, (unsigned)g->vsync_us_min, (unsigned)g->vsync_us_max,
                        (unsigned)g->vsync_ns_desvio, g->vsync_quadros);
        else
            Bancada_Log("PS2ENGINE:BANCADA RELOGIO nao medido (o relogio do Mechacon nao virou o segundo); VSync %u us, desvio %u ns em %d quadros",
                        (unsigned)g->vsync_us_media, (unsigned)g->vsync_ns_desvio, g->vsync_quadros);
        return 1;
    }
    if (g->sif_medido) return 1;
    Bancada_PassoAgora("SIF: 300 pedidos ao IOP, cada um cronometrado..."); /* H7: o sceCdStatus bloqueia o EE sem prazo */
    /* o pedido: o estado do leitor (sceCdStatus), um comando curto que vai ao IOP e volta */
    for (int i = 0; i < 300; i++) {
        u32 t0 = Bancada_Ciclos();
        sceCdStatus();
        t[i] = Bancada_Us(Bancada_Ciclos() - t0);
    }
    /* a ordenação por inserção (300 itens, sem recursão) */
    for (int i = 1; i < 300; i++) {
        u32 v = t[i];
        int j = i - 1;
        while (j >= 0 && CompararU32(&t[j], &v) > 0) {
            t[j + 1] = t[j];
            j--;
        }
        t[j + 1] = v;
    }
    g->sif_min = t[0];
    g->sif_mediana = t[150];
    g->sif_p95 = t[284];
    g->sif_max = t[299];
    g->sif_acima_05ms = 0;
    for (int i = 0; i < 300; i++)
        if (t[i] > 500u) g->sif_acima_05ms++;
    g->sif_medido = 1;
    Bancada_Log("PS2ENGINE:BANCADA SIF %s 300 pedidos: minimo %u us, mediana %u us, p95 %u us, maximo %u us, %d acima de 0,5 ms",
                g->sif_max > 100000u ? "FAIL" : "OK", (unsigned)g->sif_min, (unsigned)g->sif_mediana, (unsigned)g->sif_p95, (unsigned)g->sif_max, g->sif_acima_05ms);
    /* o próximo quadro mede os relógios (a tela fica parada ~13 s: o aviso vai antes) */
    Sonda_DefinirMensagem("Relógios: comparando o cristal do EE com o relógio do Mechacon por ~12 s.\nA tela fica parada nesse tempo; não desligue.");
    return 0;
}

/* ------------------------------------------------------------------ vibração (guiada) */

static int s_vib_passo, s_vib_quadros;

int Sonda_VibracaoPasso(u32 novos)
{
    BancadaGeral *g = &g_Geral;
#ifdef BANCADA_TESTE
    if (s_vib_passo == 0 || s_vib_passo == 2) novos |= PAD_CROSS;
#endif
    switch (s_vib_passo) {
    case 0:
        Sonda_DefinirMensagem("Vibração: segure o controle da porta 1 e aperte X.\nOs dois motores vão ligar por 1 segundo.");
        if (novos & PAD_CROSS) {
            Controle_VibracaoLigada(1);
            Controle_Vibrar(60, 220, 60);
            s_vib_quadros = 0;
            s_vib_passo = 1;
        }
        return 0;
    case 1:
        Sonda_DefinirMensagem("Vibrando...");
        if (++s_vib_quadros < 70) return 0;
        s_vib_passo = 2;
        return 0;
    case 2:
        Sonda_DefinirMensagem("O controle vibrou?\nX = sim   CÍRCULO = não");
        if (novos & PAD_CROSS) {
            g->vib_resultado = 1; /* vibrou com o 1º controle */
            s_vib_passo = 0;
            g->vib_medida = 1;
            Bancada_Log("PS2ENGINE:BANCADA VIBRACAO vibrou (o tecnico respondeu)");
            return 1;
        }
        if (novos & PAD_CIRCLE) s_vib_passo = 3;
        return 0;
    case 3:
        Sonda_DefinirMensagem("Troque por outro controle que você sabe que é bom e aperte X.\nTRIÂNGULO = não tenho outro controle.");
        if (novos & PAD_CROSS) {
            /* o controle novo chega sem o DualShock e sem o mapa dos motores: a configuração recomeça e a vibração só
             * sai quando ela termina (passo 6); sem isso o 2º controle nunca vibrava e o laudo culpava a linha dos
             * motores do console (achado C6, 13/11) */
            Controle_Reconfigurar();
            s_vib_quadros = 0;
            s_vib_passo = 6;
        }
        if (novos & PAD_TRIANGLE) {
            g->vib_resultado = 4; /* não vibrou e não houve outro controle */
            g->vib_medida = 1;
            s_vib_passo = 0;
            Bancada_Log("PS2ENGINE:BANCADA VIBRACAO nao vibrou; sem 2o controle para separar controle de console");
            return 1;
        }
        return 0;
    case 4:
        Sonda_DefinirMensagem("Vibrando o segundo controle...");
        if (++s_vib_quadros < 70) return 0;
        s_vib_passo = 5;
        return 0;
    case 5:
        Sonda_DefinirMensagem("O segundo controle vibrou?\nX = sim   CÍRCULO = não");
        if (novos & (PAD_CROSS | PAD_CIRCLE)) {
            g->vib_resultado = (novos & PAD_CROSS) ? 2 : 3; /* 2 = o 1º controle é que falha; 3 = os dois falham: o console */
            g->vib_medida = 1;
            s_vib_passo = 0;
            Bancada_Log("PS2ENGINE:BANCADA VIBRACAO %s", g->vib_resultado == 2 ? "o 2o controle vibrou: o defeito e do 1o controle"
                                                                                   : "os dois controles nao vibraram: a linha dos motores do console");
            return 1;
        }
        return 0;
    case 6: { /* esperando o 2º controle ficar pronto (até 5 s) */
        Sonda_DefinirMensagem("Configurando o segundo controle...");
        int mp, pr, mo;
        if (Controle_Info(&mp, &pr, &mo)) {
            if (!mo) {
                /* o 2º controle não tem motores (ou não respondeu): não dá para separar controle de console */
                g->vib_resultado = 4;
                g->vib_medida = 1;
                s_vib_passo = 0;
                Bancada_Log("PS2ENGINE:BANCADA VIBRACAO o 2o controle nao tem motores configurados: sem separar controle de console");
                return 1;
            }
            Controle_Vibrar(60, 220, 60);
            s_vib_quadros = 0;
            s_vib_passo = 4;
        } else if (++s_vib_quadros > 300) {
            g->vib_resultado = 4;
            g->vib_medida = 1;
            s_vib_passo = 0;
            Bancada_Log("PS2ENGINE:BANCADA VIBRACAO o 2o controle nao configurou em 5 s");
            return 1;
        }
        return 0;
    }
    }
    s_vib_passo = 0;
    return 1;
}

/* ------------------------------------------------------------------ vídeo (guiado) */

int g_VideoTela; /* o que o bancada.c desenha: 0 nada, 1 barras de cor, 2 grade */
static int s_vid_passo;

int Sonda_VideoPasso(u32 novos)
{
    BancadaGeral *g = &g_Geral;
#ifdef BANCADA_TESTE
    novos |= s_vid_passo == 2 ? PAD_UP : PAD_CROSS;
#endif
    switch (s_vid_passo) {
    case 0:
        g_VideoTela = 1;
        Sonda_DefinirMensagem("As 8 barras aparecem nítidas e nas cores: branco, amarelo, ciano, verde, magenta, vermelho, azul, preto?\nX = sim   CÍRCULO = não");
        if (novos & (PAD_CROSS | PAD_CIRCLE)) {
            g->vid_barras = (novos & PAD_CROSS) ? 1 : 2;
            s_vid_passo = 1;
        }
        return 0;
    case 1:
        g_VideoTela = 2;
        Sonda_DefinirMensagem("A grade está inteira, reta e sem tremer, de borda a borda?\nX = sim   CÍRCULO = não");
        if (novos & (PAD_CROSS | PAD_CIRCLE)) {
            g->vid_grade = (novos & PAD_CROSS) ? 1 : 2;
            s_vid_passo = 2;
        }
        return 0;
    case 2:
        g_VideoTela = 0;
        Sonda_DefinirMensagem("Qual cabo está ligado na TV?\nCima = composto (AV)   Direita = componente   Baixo = RGB/SCART   Esquerda = S-Video");
        if (novos & PAD_UP) g->vid_cabo = 1;
        else if (novos & PAD_RIGHT) g->vid_cabo = 2;
        else if (novos & PAD_DOWN) g->vid_cabo = 3;
        else if (novos & PAD_LEFT) g->vid_cabo = 4;
        else return 0;
        g->vid_medido = 1;
        s_vid_passo = 0;
        Bancada_Log("PS2ENGINE:BANCADA VIDEO barras=%s grade=%s cabo=%d (respostas do tecnico)", g->vid_barras == 1 ? "certas" : "ERRADAS",
                    g->vid_grade == 1 ? "certa" : "ERRADA", g->vid_cabo);
        return 1;
    }
    s_vid_passo = 0;
    return 1;
}

/* ------------------------------------------------------------------ estabilidade sob carga (o modo Geral + deriva) */

#ifdef BANCADA_TESTE
#define CARGA_SEGUNDOS 20 /* o gate não espera 5 minutos */
#else
#define CARGA_SEGUNDOS 300
#endif
static u8 *s_carga_ram;
static u64 s_carga_ciclos;      /* o tempo da carga até agora (somado quadro a quadro: o Count dá a volta em 14,5 s) */
static u32 s_carga_ultimo;
static u64 s_carga_soma_vu0[CARGA_INTERVALOS];
static u32 s_carga_n[CARGA_INTERVALOS], s_carga_vu0_ref, s_carga_fpu_ref, s_carga_pos;

int Sonda_CargaPasso(int modo)
{
    (void)modo;
    BancadaGeral *g = &g_Geral;
    u32 agora = Bancada_Ciclos();
    if (!s_carga_ram) {
        s_carga_ram = (u8 *)memalign(64, 1024u * 1024u);
        if (!s_carga_ram) {
            Bancada_Log("PS2ENGINE:BANCADA CARGA nao medida: sem 1 MB livre");
            return 1;
        }
        s_carga_ciclos = 0;
        s_carga_ultimo = agora;
        s_carga_pos = 0;
        memset(s_carga_soma_vu0, 0, sizeof s_carga_soma_vu0);
        memset(s_carga_n, 0, sizeof s_carga_n);
        memset(g->carga_erros, 0, sizeof g->carga_erros);
        g->carga_erros_total = 0;
        g->carga_voltas = 0;
        s_carga_vu0_ref = NucleoVu0();
        s_carga_fpu_ref = NucleoFpu();
        /* BC11: a temperatura antes da carga */
        g->carga_temp_ok = Bancada_Temperatura(&g->carga_temp_antes_mc);
        FlushCache(0);
        return 0;
    }
    s_carga_ciclos += agora - s_carga_ultimo;
    s_carga_ultimo = agora;
    u64 total = (u64)CARGA_SEGUNDOS * 294912000ull;
    int iv = (int)(s_carga_ciclos * CARGA_INTERVALOS / total);
    if (iv < CARGA_INTERVALOS) {
        u32 resta = (u32)((total - s_carga_ciclos) / 294912000ull);
        Sonda_DefinirMensagem("Estabilidade sob carga: VU0, FPU e RDRAM sem parar.\nFaltam %u min %02u s (o defeito que só aparece quente).", (unsigned)(resta / 60u),
                              (unsigned)(resta % 60u));
        /* um quadro de trabalho: o núcleo da VU0 (cronometrado), o da FPU e 64 KB da RDRAM (March C- sem cache) */
        u32 t0 = Bancada_Ciclos();
        u32 v = NucleoVu0();
        s_carga_soma_vu0[iv] += Bancada_Us(Bancada_Ciclos() - t0);
        s_carga_n[iv]++;
        u32 f = NucleoFpu();
        u32 primeiro = 0;
        volatile u32 *p = (volatile u32 *)(((u32)(s_carga_ram + s_carga_pos) & 0x1FFFFFFFu) | 0x20000000u);
        int e = Bancada_MarchC(p, 16384u, &primeiro);
        s_carga_pos = (s_carga_pos + 65536u) % (1024u * 1024u);
        e += (v != s_carga_vu0_ref) + (f != s_carga_fpu_ref);
        g->carga_erros[iv] += e;
        g->carga_erros_total += e;
        g->carga_voltas++;
        return 0;
    }
    FlushCache(0);
    free(s_carga_ram);
    s_carga_ram = 0;
    for (int i = 0; i < CARGA_INTERVALOS; i++) g->carga_us_vu0[i] = s_carga_n[i] ? (u32)(s_carga_soma_vu0[i] / s_carga_n[i]) : 0;
    g->carga_segundos = CARGA_SEGUNDOS;
    g->carga_medida = 1;
    /* BC11: a temperatura depois da carga (a deriva térmica de verdade, com o sensor do Mechacon) */
    if (g->carga_temp_ok) g->carga_temp_ok = Bancada_Temperatura(&g->carga_temp_depois_mc);
    if (g->carga_temp_ok)
        Bancada_Log("PS2ENGINE:BANCADA TEMPERATURA na carga: %d,%03d C antes e %d,%03d C depois", g->carga_temp_antes_mc / 1000, g->carga_temp_antes_mc % 1000,
                    g->carga_temp_depois_mc / 1000, g->carga_temp_depois_mc % 1000);
    Bancada_Log("PS2ENGINE:BANCADA CARGA %s %d s, %d voltas; nucleo da VU0 %u us no 1o decimo e %u us no ultimo; %d erro(s)", g->carga_erros_total ? "FAIL" : "OK",
                CARGA_SEGUNDOS, g->carga_voltas, (unsigned)g->carga_us_vu0[0], (unsigned)g->carga_us_vu0[CARGA_INTERVALOS - 1], g->carga_erros_total);
    /* o leitor de novo, quente */
    Sonda_DefinirMensagem("Leitor de novo, depois da carga...");
    Sonda_LeitorQuente();
    return 1;
}

/* ------------------------------------------------------------------ o som (BC17)
 * 1) A memória do SPU2: o som_iop.irx (engines/ps2/bancada/iop_som, sobre o libsd.irx do ps2sdk) escreve, lê e confere a
 *    faixa dos sons (som_iop.h), antes do audsrv.
 * 2) O tom guiado: o audsrv.irx do ps2sdk toca uma onda quadrada de ~857 Hz por 0,5 s só na esquerda e depois só na
 *    direita (o pan do audsrv: -100 e 100); o técnico diz se ouviu só daquele lado. Os módulos ficam no IOP (uma carga
 *    por boot). Nada é gravado no console. */
extern unsigned char libsd_irx[], som_iop_irx[], audsrv_irx[];
extern unsigned int size_libsd_irx, size_som_iop_irx, size_audsrv_irx;

static int s_som_passo, s_som_mods; /* mods: 0 = não tentado, 1 = libsd e som_iop prontos, -1 = falhou */
static int s_som_audsrv;            /* 0 = não tentado, 1 = pronto, -1 = falhou */
static SifRpcClientData_t s_som_cli;
static union {
    SomIopPedido p;
    u8 linha[64];
} s_som_tx __attribute__((aligned(64)));
static union {
    SomIopResposta r;
    u8 linha[64];
} s_som_rx __attribute__((aligned(64)));
/* o tom: o cabeçalho APCM do audsrv (16 bytes: "APCM", versão 1, 1 canal, sem laço, pitch 4096 = 48 kHz, amostras) e
 * 858 blocos de ADPCM (filtro 0, shift 2: o nibble vira nib << 10): 28 amostras em +7 e 28 em -8, ~857 Hz, ~0,5 s */
#define TOM_BLOCOS 858
static u8 s_tom_dados[16 + TOM_BLOCOS * 16] __attribute__((aligned(64)));
static audsrv_adpcm_t s_tom;

static int SomModulos(char *motivo, int max)
{
    if (s_som_mods) return s_som_mods == 1;
    s_som_mods = -1;
    smod_mod_info_t info;
    int r = 0, id;
    if (!smod_get_mod_by_name("libsd", &info) && ((id = SifExecModuleBuffer(libsd_irx, size_libsd_irx, 0, NULL, &r)) < 0 || r < 0)) {
        snprintf(motivo, (size_t)max, "o libsd.irx não carregou (id %d, retorno %d)", id, r);
        return 0;
    }
    if ((id = SifExecModuleBuffer(som_iop_irx, size_som_iop_irx, 0, NULL, &r)) < 0 || r != 0) {
        snprintf(motivo, (size_t)max, "o som_iop.irx não carregou (id %d, retorno %d)", id, r);
        return 0;
    }
    u32 t0 = Bancada_Ciclos();
    memset(&s_som_cli, 0, sizeof s_som_cli);
    while (!s_som_cli.server) {
        if (SifBindRpc(&s_som_cli, SOM_IOP_RPC, 0) < 0 || Bancada_Ciclos() - t0 > 1000u * BANCADA_CICLOS_POR_MS) {
            snprintf(motivo, (size_t)max, "o som_iop.irx não respondeu");
            return 0;
        }
    }
    s_som_mods = 1;
    return 1;
}

static const SomIopResposta *SomChamar(u32 funcao)
{
    memset(&s_som_tx, 0, sizeof s_som_tx);
    s_som_tx.p.funcao = funcao;
    memset(&s_som_rx, 0, sizeof s_som_rx);
    FlushCache(0);
    /* com prazo (a revisão de 14/11): o teste inteiro leva ~3,4 s no PCSX2; cada transferência tem 2 s no IOP; aqui 60 s */
    int r = Bancada_RpcComPrazo(&s_som_cli, &s_som_tx, sizeof s_som_tx, &s_som_rx, sizeof s_som_rx, 60000u);
    if (r < 0) s_som_mods = -1; /* o IOP não respondeu: o módulo não é mais chamado nesta execução */
    return r == 1 ? &s_som_rx.r : NULL;
}

static int SomAudsrv(char *motivo, int max)
{
    if (s_som_audsrv) return s_som_audsrv == 1;
    s_som_audsrv = -1;
    smod_mod_info_t info;
    int r = 0, id;
    /* o retorno 1 do módulo é o "saiu sem ficar" (NO_RESIDENT_END): sem o servidor no IOP, o audsrv_init do EE ficaria no
     * SifBindRpc sem prazo para sempre (a revisão de 14/11, H2) */
    if (!smod_get_mod_by_name("audsrv", &info) && ((id = SifExecModuleBuffer(audsrv_irx, size_audsrv_irx, 0, NULL, &r)) < 0 || r < 0 || r == 1)) {
        snprintf(motivo, (size_t)max, "o audsrv.irx não carregou (id %d, retorno %d)", id, r);
        return 0;
    }
    if ((r = audsrv_init()) != 0 || (r = audsrv_adpcm_init()) != 0) {
        snprintf(motivo, (size_t)max, "o audsrv não iniciou (%d)", r);
        return 0;
    }
    audsrv_set_volume(MAX_VOLUME);
    s_som_audsrv = 1;
    return 1;
}

/* o tom na memória de som: a cada sessão, DEPOIS do teste da memória (o teste escreve por cima da área onde o audsrv põe
 * os sons, a partir de 0x5010: a revisão de 14/11 achou o tom apagado na 2ª sessão do mesmo boot) */
static int s_tom_carregado;
static int SomCarregarTom(char *motivo, int max)
{
    if (s_tom_carregado) audsrv_free_adpcm(&s_tom);
    s_tom_carregado = 0;
    memset(s_tom_dados, 0, sizeof s_tom_dados);
    memcpy(s_tom_dados, "APCM", 4);
    s_tom_dados[4] = 1; /* versão */
    s_tom_dados[5] = 1; /* canais */
    u32 pitch = 4096u, amostras = TOM_BLOCOS * 28u;
    memcpy(s_tom_dados + 8, &pitch, 4);
    memcpy(s_tom_dados + 12, &amostras, 4);
    for (int b = 0; b < TOM_BLOCOS; b++) {
        u8 *q = s_tom_dados + 16 + 16 * b;
        q[0] = 0x02;                       /* filtro 0, shift 2 */
        q[1] = b == TOM_BLOCOS - 1 ? 1 : 0; /* o último bloco: o fim */
        memset(q + 2, (b & 1) ? 0x88 : 0x77, 14);
    }
    FlushCache(0); /* o audsrv manda os dados por DMA ao IOP */
    if (audsrv_load_adpcm(&s_tom, s_tom_dados, (int)sizeof s_tom_dados) != 0) {
        snprintf(motivo, (size_t)max, "o tom não foi para a memória de som");
        return 0;
    }
    s_tom_carregado = 1;
    return 1;
}

/* um canal novo a cada toque (o audsrv recusa tocar num canal que ainda está tocando: o tom da direita, pedido logo depois
 * do da esquerda, não saía); devolve o canal, ou negativo se o audsrv recusou */
static int s_som_canal;
static int SomTocar(int pan)
{
    int ch = s_som_canal;
    s_som_canal = (s_som_canal + 1) % 8;
    audsrv_adpcm_set_volume_and_pan(ch, MAX_VOLUME, pan);
    return audsrv_ch_play_adpcm(ch, &s_tom) < 0 ? -1 : ch;
}

/* o tom tocando de verdade no SPU2: o audsrv_is_adpcm_playing pergunta ao IOP pelo estado da voz (a revisão de 14/11: o
 * gate provava o tom só pela resposta automática do técnico) */
static int s_som_ch_atual = -1, s_som_conferido;

int Sonda_SomPasso(int modo, u32 novos)
{
    (void)modo;
    BancadaGeral *g = &g_Geral;
    switch (s_som_passo) {
    case 0: {
        Sonda_DefinirMensagem("Som: testando a memória de som (SPU2)...");
        if (!SomModulos(g->som_motivo, sizeof g->som_motivo)) {
            Bancada_Log("PS2ENGINE:BANCADA SOM RAM nao medida: %s", g->som_motivo);
        } else {
            const SomIopResposta *r = SomChamar(SOM_IOP_RAM);
            g->som_ram_resultado = r ? r->ok : 0;
            if (r && r->ok == 1) {
                g->som_ram_kb = r->kb;
                g->som_ram_erros = r->erros;
                g->som_ram_primeiro = r->primeiro;
                g->som_ram_ms = r->us / 1000u;
                Bancada_Log("PS2ENGINE:BANCADA SOM RAM %s %u KB da memoria de som testados (0x%X a 0x%X), %u palavra(s) errada(s)%s, %u ms",
                            r->erros ? "FAIL" : "OK", (unsigned)r->kb, SOM_IOP_INI, SOM_IOP_FIM, (unsigned)r->erros, r->erros ? " (veja a primeira no relatorio)" : "",
                            (unsigned)(r->us / 1000u));
            } else {
                snprintf(g->som_motivo, sizeof g->som_motivo, "%s", r && r->ok == -2 ? "uma transferência de DMA passou do prazo de 2 s" : "o teste não rodou");
                Bancada_Log("PS2ENGINE:BANCADA SOM RAM nao medida: %s", g->som_motivo);
            }
        }
        s_som_passo = SomAudsrv(g->som_motivo, sizeof g->som_motivo) && SomCarregarTom(g->som_motivo, sizeof g->som_motivo) ? 1 : 9;
        if (s_som_passo == 9) Bancada_Log("PS2ENGINE:BANCADA SOM tom nao tocado: %s", g->som_motivo);
        return 0;
    }
    case 1:
    case 3:
        s_som_ch_atual = SomTocar(s_som_passo == 1 ? -100 : 100);
        s_som_conferido = 0;
        s_som_passo++;
        return 0;
    case 2:
    case 4: {
        int esq = s_som_passo == 2;
        Sonda_DefinirMensagem("Som: tocando um tom só no lado %s.\nOuviu SÓ na %s? X = sim   CÍRCULO = não (ou dos dois lados)\nQUADRADO = tocar de novo   "
                              "TRIÂNGULO = pular (sem caixa de som)",
                              esq ? "ESQUERDO" : "DIREITO", esq ? "esquerda" : "direita");
        /* a conferência no SPU2, uns quadros depois do pedido (o SPU2 liga a voz no ciclo seguinte: a mesma espera do
         * SPU2CHEIO da engine, som.c): 1 = a voz estava tocando, 2 = não */
        if (s_som_conferido < 6) {
            if (++s_som_conferido == 6) {
                int tocando = s_som_ch_atual >= 0 && audsrv_is_adpcm_playing(s_som_ch_atual, &s_tom) == 1;
                if (esq) g->som_tocou_esq = tocando ? 1 : 2;
                else g->som_tocou_dir = tocando ? 1 : 2;
            }
            return 0;
        }
#ifdef BANCADA_TESTE
        novos |= PAD_CROSS;
#endif
        int resp = (novos & PAD_CROSS) ? 1 : (novos & PAD_CIRCLE) ? 2 : (novos & PAD_TRIANGLE) ? 3 : 0;
        if (novos & PAD_SQUARE) {
            s_som_passo--;
            return 0;
        }
        if (!resp) return 0;
        if (esq) g->som_esq = resp;
        else g->som_dir = resp;
        s_som_passo++;
        if (s_som_passo < 5) return 0;
        Bancada_Log("PS2ENGINE:BANCADA SOM tom esquerda=%s direita=%s; no SPU2 a voz tocou: esquerda=%s direita=%s",
                    g->som_esq == 1 ? "ouviu" : g->som_esq == 2 ? "NAO" : "pulado", g->som_dir == 1 ? "ouviu" : g->som_dir == 2 ? "NAO" : "pulado",
                    g->som_tocou_esq == 1 ? "sim" : "NAO", g->som_tocou_dir == 1 ? "sim" : "NAO");
        s_som_passo = 0;
        return 1;
    }
    default:
        s_som_passo = 0;
        return 1;
    }
}

/* ------------------------------------------------------------------ a porta de rede (BC20)
 * Com o DEV9 no ar (a sonda da Expansão), o netman.irx e o smap.irx do ps2sdk (os mesmos da engine, rede.c) e o
 * NetManIoctl do EE: o MAC lido do chip (o chip responde?) e, com o cabo ligado pelo técnico, o estado do link e a
 * velocidade negociada. Nenhum pacote é enviado (não há pilha de rede carregada). */
extern unsigned char netman_irx[], smap_irx[];
extern unsigned int size_netman_irx, size_smap_irx;
static int s_rede_passo, s_rede_mods; /* mods: 0 = não tentado, 1 = prontos, -1 = falhou */
static u64 s_rede_t0;

static u32 RedeMs(void) { return (u32)((GetTimerSystemTime() - s_rede_t0) * 2u / BANCADA_CICLOS_POR_MS); }

int Sonda_RedePasso(int modo, u32 novos)
{
    (void)modo;
    BancadaGeral *g = &g_Geral;
    switch (s_rede_passo) {
    case 0: {
        Sonda_DefinirMensagem("Rede: ligando o chip de rede (o MAC)...");
        if (!g->dev9_ok && !g->dev9_alheio) {
            /* no Slim a rede é embutida: sem o DEV9 ela "não foi medida" (o DEV9 interno não respondeu, ou a Expansão não
             * rodou), nunca "não se aplica" (a revisão de 14/11, H3); só no FAT sem a placa é que não se aplica */
            int slim = g_Med.familia_provavel == BANCADA_F_PS2_SLIM_7000X || g_Med.familia_provavel == BANCADA_F_PS2_SLIM_9000X;
            snprintf(g->rede_motivo, sizeof g->rede_motivo, "%s",
                     slim ? "o DEV9 interno do Slim não respondeu (ou a Expansão não rodou nesta sessão)" : "sem o DEV9 (a baia de expansão vazia, ou a Expansão não foi feita)");
            Bancada_Log("PS2ENGINE:BANCADA REDE nao medida: %s", g->rede_motivo);
            if (!slim) Sonda_FimComo(SONDA_NAO_SE_APLICA);
            return 1;
        }
        if (!s_rede_mods) {
            smod_mod_info_t info;
            int r = 0, id = 0;
            s_rede_mods = -1;
            /* o retorno 1 = o módulo não ficou: o NetManInit ficaria no SifBindRpc sem prazo (H2) */
            if (!smod_get_mod_by_name("netman", &info) && ((id = SifExecModuleBuffer(netman_irx, size_netman_irx, 0, NULL, &r)) < 0 || r < 0 || r == 1))
                snprintf(g->rede_motivo, sizeof g->rede_motivo, "o netman.irx não carregou (id %d, retorno %d)", id, r);
            else if ((id = SifExecModuleBuffer(smap_irx, size_smap_irx, 0, NULL, &r)) < 0 || r < 0 || r == 1)
                snprintf(g->rede_motivo, sizeof g->rede_motivo, "o smap.irx não carregou (id %d, retorno %d): sem o chip de rede", id, r);
            else if (NetManInit() != 0)
                snprintf(g->rede_motivo, sizeof g->rede_motivo, "o NetManInit do EE falhou");
            else
                s_rede_mods = 1;
        }
        if (s_rede_mods != 1) {
            Bancada_Log("PS2ENGINE:BANCADA REDE nao medida: %s", g->rede_motivo);
            return 1;
        }
        memset(g->rede_mac, 0, sizeof g->rede_mac);
        g->rede_mac_ok = NetManIoctl(NETMAN_NETIF_IOCTL_ETH_GET_MAC, NULL, 0, g->rede_mac, sizeof g->rede_mac) >= 0 &&
                         (g->rede_mac[0] | g->rede_mac[1] | g->rede_mac[2] | g->rede_mac[3] | g->rede_mac[4] | g->rede_mac[5]) != 0;
        s_rede_passo = 1;
        return 0;
    }
    case 1:
        Sonda_DefinirMensagem("Rede: o chip respondeu (MAC %02X:%02X:%02X:%02X:%02X:%02X).\nLigue o cabo de rede (a outra ponta num roteador ou PC ligado) e "
                              "aperte X.\nCÍRCULO = sem cabo agora (pular o teste do link)",
                              g->rede_mac[0], g->rede_mac[1], g->rede_mac[2], g->rede_mac[3], g->rede_mac[4], g->rede_mac[5]);
#ifdef BANCADA_TESTE
        novos |= PAD_CROSS;
#endif
        if (novos & PAD_CIRCLE) {
            g->rede_resultado = 3;
            Bancada_Log("PS2ENGINE:BANCADA REDE mac=%s link=pulado (o tecnico estava sem cabo)", g->rede_mac_ok ? "lido" : "NAO LIDO");
            s_rede_passo = 0;
            return 1;
        }
        if (!(novos & PAD_CROSS)) return 0;
        s_rede_t0 = GetTimerSystemTime();
        s_rede_passo = 2;
        return 0;
    case 2:
        /* o link sobe depois da negociação (alguns segundos): até 8 s */
        Sonda_DefinirMensagem("Rede: esperando o link com o cabo (até 8 s)...");
        if (NetManIoctl(NETMAN_NETIF_IOCTL_GET_LINK_STATUS, NULL, 0, NULL, 0) == NETMAN_NETIF_ETH_LINK_STATE_UP) {
            g->rede_resultado = 1;
            g->rede_ms = RedeMs();
            g->rede_modo = NetManIoctl(NETMAN_NETIF_IOCTL_ETH_GET_LINK_MODE, NULL, 0, NULL, 0) & ~NETMAN_NETIF_ETH_LINK_DISABLE_PAUSE;
        } else if (RedeMs() > 8000u) {
            g->rede_resultado = 2;
            g->rede_ms = RedeMs();
        } else {
            return 0;
        }
        Bancada_Log("PS2ENGINE:BANCADA REDE mac=%s link=%s modo=%d em %u ms", g->rede_mac_ok ? "lido" : "NAO LIDO", g->rede_resultado == 1 ? "no ar" : "SEM LINK",
                    g->rede_modo, (unsigned)g->rede_ms);
        s_rede_passo = 0;
        return 1;
    default:
        s_rede_passo = 0;
        return 1;
    }
}

/* ------------------------------------------------------------------ o receptor infravermelho (BC21)
 * Os SCPH-5x0xx e todos os Slim têm o receptor do controle remoto de DVD embutido (psdevwiki, "Remote Control"). O
 * rmman2.irx do ps2sdk e o librm do EE (RMMan_Init escolhe o servidor do rmman2) leem o receptor; o técnico aponta o
 * controle remoto e aperta uma tecla, e a bancada mostra o código que chegou. Nos outros modelos não se aplica (o receptor
 * deles é o adaptador da porta do controle, que não é testado aqui). Só leitura. */
extern unsigned char rmman2_irx[];
extern unsigned int size_rmman2_irx;
static int s_ir_passo, s_ir_mods;
static u64 s_ir_t0;
static u8 s_ir_buf[256] __attribute__((aligned(64)));

static int TemReceptorEmbutido(void)
{
    if (g_Med.familia >= 0 && strstr(g_BancadaFamilias[g_Med.familia].id, "slim")) return 1;
    return strncmp(g_Med.modelo, "SCPH-5", 6) == 0;
}

int Sonda_InfravermelhoPasso(int modo, u32 novos)
{
    (void)modo;
    BancadaGeral *g = &g_Geral;
    if (s_ir_passo == 0) {
        if (!TemReceptorEmbutido()) {
            g->ir_resultado = 4;
            Bancada_Log("PS2ENGINE:BANCADA INFRAVERMELHO nao se aplica: o modelo nao tem o receptor embutido (so os SCPH-5x0xx e os Slim)");
            Sonda_FimComo(SONDA_NAO_SE_APLICA);
            return 1;
        }
        if (!s_ir_mods) {
            smod_mod_info_t info;
            int r = 0, id = 0;
            s_ir_mods = -1;
            /* o retorno 1 = o módulo não ficou: o RMMan_Init ficaria no SifBindRpc sem prazo (H2) */
            if (!smod_get_mod_by_name("rmman2", &info) && ((id = SifExecModuleBuffer(rmman2_irx, size_rmman2_irx, 0, NULL, &r)) < 0 || r < 0 || r == 1))
                snprintf(g->ir_motivo, sizeof g->ir_motivo, "o rmman2.irx não carregou (id %d, retorno %d)", id, r);
            else if (RMMan_Init() != 1)
                snprintf(g->ir_motivo, sizeof g->ir_motivo, "o RMMan_Init não achou o servidor do rmman2");
            else if (!RMMan_Open(0, 0, s_ir_buf))
                snprintf(g->ir_motivo, sizeof g->ir_motivo, "o RMMan_Open falhou");
            else
                s_ir_mods = 1;
        }
        if (s_ir_mods != 1) {
            Bancada_Log("PS2ENGINE:BANCADA INFRAVERMELHO nao medido: %s", g->ir_motivo);
            return 1;
        }
        s_ir_t0 = GetTimerSystemTime();
        s_ir_passo = 1;
        return 0;
    }
    u32 ms = (u32)((GetTimerSystemTime() - s_ir_t0) * 2u / BANCADA_CICLOS_POR_MS);
    Sonda_DefinirMensagem("Infravermelho: aponte o controle remoto de DVD para o console e aperte qualquer tecla.\n"
                          "Esperando %u s. TRIÂNGULO = pular (sem controle remoto)",
                          (unsigned)(ms < 20000u ? (20000u - ms) / 1000u : 0u));
    struct remote_data d;
    memset(&d, 0, sizeof d);
    RMMan_Read(0, 0, &d);
    if (d.status == RM_KEYPRESSED && d.button != RM_RELEASED && d.button != RM_IDLE) {
        g->ir_resultado = 1;
        g->ir_tecla = d.button;
    } else if (novos & PAD_TRIANGLE) {
        g->ir_resultado = 3;
    } else if (ms > 20000u) {
        g->ir_resultado = 2;
    } else {
#ifdef BANCADA_TESTE
        if (ms > 1000u) g->ir_resultado = 3; /* o PCSX2 não tem controle remoto: o gate pula */
        else
#endif
            return 0;
    }
    Bancada_Log("PS2ENGINE:BANCADA INFRAVERMELHO %s tecla=0x%08X", g->ir_resultado == 1 ? "recebeu" : g->ir_resultado == 2 ? "NADA em 20 s" : "pulado",
                (unsigned)g->ir_tecla);
    if (g->ir_resultado == 3) Sonda_FimComo(SONDA_PULADA);
    s_ir_passo = 0;
    return 1;
}

/* ------------------------------------------------------------------ as duas portas USB (BC22)
 * O técnico liga um pendrive numa porta USB; a bancada espera o pendrive aparecer (mass0:). Depois ele passa o pendrive
 * para a OUTRA porta: a bancada espera o pendrive sumir e aparecer de novo (assim a segunda porta é provada, e não a
 * primeira de novo). A pilha de armazenamento é a da engine (usbd + bdm + fatfs + usbmass_bd, as mesmas do disco.c).
 * Só leitura: a raiz do pendrive é aberta e fechada. */
extern unsigned char bdm_irx[], bdmfs_fatfs_irx[], usbmass_bd_irx[];
extern unsigned int size_bdm_irx, size_bdmfs_fatfs_irx, size_usbmass_bd_irx;
static int s_usbp_passo, s_usbp_pilha;
static u64 s_usbp_t0;

static int PendrivePresente(void)
{
    DIR *d = opendir("mass0:/");
    if (!d) return 0;
    closedir(d);
    return 1;
}

static u32 UsbpMs(void) { return (u32)((GetTimerSystemTime() - s_usbp_t0) * 2u / BANCADA_CICLOS_POR_MS); }

int Sonda_PortasUsbPasso(int modo, u32 novos)
{
    (void)modo;
    BancadaGeral *g = &g_Geral;
#ifdef BANCADA_TESTE
    novos |= PAD_TRIANGLE; /* o PCSX2 do gate não tem pendrive USB (o host: faz esse papel): pula */
#endif
    if (s_usbp_passo == 0) {
        if (!s_usbp_pilha) {
            s_usbp_pilha = -1;
            smod_mod_info_t info;
            int u = Usb_Iniciar(), ok = u != 0;
            if (ok && !smod_get_mod_by_name("bdm", &info)) {
                int r = 0;
                ok = SifExecModuleBuffer(bdm_irx, size_bdm_irx, 0, NULL, &r) >= 0 && SifExecModuleBuffer(bdmfs_fatfs_irx, size_bdmfs_fatfs_irx, 0, NULL, &r) >= 0 &&
                     SifExecModuleBuffer(usbmass_bd_irx, size_usbmass_bd_irx, 0, NULL, &r) >= 0;
            }
            if (ok) s_usbp_pilha = 1;
            else snprintf(g->usbp_motivo, sizeof g->usbp_motivo, "a pilha USB de armazenamento não carregou (o usbd: %d)", u);
        }
        if (s_usbp_pilha != 1) {
            Bancada_Log("PS2ENGINE:BANCADA PORTASUSB nao medidas: %s", g->usbp_motivo);
            return 1;
        }
        s_usbp_passo = 1;
        return 0;
    }
    /* os passos: 1 = pede a 1ª porta (X); 2 = espera o pendrive aparecer (15 s); 3 = pede para tirar e espera ele sumir
     * (30 s); 4 = pede a outra porta e espera ele aparecer (30 s); 5 = fim */
    int presente = s_usbp_passo >= 2 && s_usbp_passo <= 4 ? PendrivePresente() : 0;
    switch (s_usbp_passo) {
    case 1:
        /* com um pendrive já ligado (o da própria bancada, aberta pelo OPL), a 1ª porta "funcionaria" sem o técnico fazer
         * nada: antes de começar, o mass0: tem de sumir (a revisão de 14/11) */
        if (PendrivePresente()) {
            Sonda_DefinirMensagem("Portas USB: tire TODOS os pendrives das portas USB (a bancada precisa ver o pendrive chegar).\n"
                                  "%sTRIÂNGULO = pular",
                                  g_Med.origem_tipo == ORIGEM_PENDRIVE ? "O da bancada pode sair agora e voltar no fim.\n" : "");
            if (novos & PAD_TRIANGLE) {
                g->usbp_a = g->usbp_b = 3;
                s_usbp_passo = 5;
            }
            break;
        }
        Sonda_DefinirMensagem("Portas USB: ligue um pendrive em UMA das portas USB (só nela) e aperte X.\nTRIÂNGULO = pular (sem pendrive)");
        if (novos & PAD_TRIANGLE) {
            g->usbp_a = g->usbp_b = 3;
            s_usbp_passo = 5;
        } else if (novos & PAD_CROSS) {
            s_usbp_t0 = GetTimerSystemTime();
            s_usbp_passo = 2;
        }
        break;
    case 2:
        Sonda_DefinirMensagem("Portas USB: procurando o pendrive na primeira porta (até 15 s)...");
        if (presente || UsbpMs() > 15000u) {
            g->usbp_a = presente ? 1 : 2;
            s_usbp_t0 = GetTimerSystemTime();
            s_usbp_passo = 3;
        }
        break;
    case 3:
        Sonda_DefinirMensagem("Portas USB: agora TIRE o pendrive desta porta (a bancada espera ele sumir).\nTRIÂNGULO = pular a outra porta");
        if (novos & PAD_TRIANGLE) {
            g->usbp_b = 3;
            s_usbp_passo = 5;
        } else if (!presente) {
            s_usbp_t0 = GetTimerSystemTime();
            s_usbp_passo = 4;
        } else if (UsbpMs() > 30000u) {
            g->usbp_b = 3; /* o pendrive não saiu: a 2ª porta fica sem teste */
            s_usbp_passo = 5;
        }
        break;
    case 4:
        Sonda_DefinirMensagem("Portas USB: ligue o pendrive na OUTRA porta USB (até 30 s)...");
        if (presente || UsbpMs() > 30000u) {
            g->usbp_b = presente ? 1 : 2;
            s_usbp_passo = 5;
        }
        break;
    default:
        break;
    }
    if (s_usbp_passo != 5) return 0;
    static const char *const nome[] = { "-", "funcionou", "NAO achou o pendrive", "pulada" };
    Bancada_Log("PS2ENGINE:BANCADA PORTASUSB primeira=%s segunda=%s", nome[g->usbp_a & 3], nome[g->usbp_b & 3]);
    if (g->usbp_a == 3 && g->usbp_b == 3) Sonda_FimComo(SONDA_PULADA);
    s_usbp_passo = 0;
    return 1;
}

void SondasGeral_Reiniciar(void)
{
    if (s_carga_ram) {
        free(s_carga_ram);
        s_carga_ram = 0;
    }
    memset(&g_Geral, 0, sizeof g_Geral);
    s_exp_passo = s_vib_passo = s_vib_quadros = s_vid_passo = s_som_passo = s_rede_passo = s_ir_passo = s_usbp_passo = 0;
    g_VideoTela = 0;
}

const char *Bancada_NomeCabo(int c)
{
    static const char *const n[] = { "não informado", "composto (AV)", "componente", "RGB/SCART", "S-Video" };
    return c >= 0 && c <= 4 ? n[c] : "?";
}
