/*
 * Bancada do PS1 (P76 Fases A e B): as sondas. Só medidas reais; o que não foi medido fica "não medido".
 *
 * Fontes de comportamento (sem código copiado): o psx-spx (os timers, o mapa de memória, o buffer do controle da BIOS,
 * a string de versão da BIOS em 0xBFC7FF32, o CD-ROM, o PVD do ISO9660 no setor 16), o PSn00bSDK do projeto (psxcd,
 * psxgpu, psxapi) e o memcard.c do jogo (a troca de dono das interrupções durante o cartão, DT-423).
 */
#include "bancada_ps1.h"
#include "vibra.h"

#include <stdio.h>
#include <stdarg.h>
#include <string.h>
#include <psxapi.h>
#include <psxetc.h>
#include <psxgpu.h>
#include <psxcd.h>
#include <psxspu.h>
#include <hwregs_c.h>

MedidasPs1 g_M;

/* ------------------------------------------------------------------ relógios (psx-spx, "Timers")
 *
 * O geral: o root counter 1 contando linhas horizontais (o hblank: 15.734 por segundo no NTSC, 15.625 no PAL; 63,6 us por
 * tique). O hardware conta mesmo com as interrupções desligadas (o cartão pela BIOS) e os 16 bits só dão a volta em ~4 s:
 * as esperas da bancada leem bem antes disso. (O root counter 2 em sysclk/8 dava a volta em 15,5 ms, menos que um
 * quadro, e perdia voltas: o "808 VSyncs por segundo" da 1ª rodada.)
 * O fino: o root counter 2 em sysclk/8 (0,236 us), só na medida do VSync, lido sem parar enquanto espera. */

#define T0_CONTA (*(volatile uint32_t *)0x1F801100)
#define T0_MODO (*(volatile uint32_t *)0x1F801104)
#define T1_CONTA (*(volatile uint32_t *)0x1F801110)
#define T1_MODO (*(volatile uint32_t *)0x1F801114)
#define T2_CONTA (*(volatile uint32_t *)0x1F801120)
#define T2_MODO (*(volatile uint32_t *)0x1F801124)
#define GPUSTAT (*(volatile uint32_t *)0x1F801814)
static uint32_t s_rel_total, s_hz;
static uint16_t s_rel_ultimo;

void Relogio_Iniciar(void)
{
    T1_MODO = 0x0100u; /* bits 8-9 = 1: o hblank; contagem livre (escrever o modo zera a conta) */
    T2_MODO = 0x0200u; /* bits 8-9 = 2: o relógio do sistema / 8 */
    s_rel_ultimo = (uint16_t)T1_CONTA;
    s_rel_total = 0;
    /* o GPUSTAT bit 20: 0 = NTSC, 1 = PAL (as linhas por segundo: 53.693.175 / 3.413 e 53.203.425 / 3.406) */
    s_hz = (GPUSTAT & (1u << 20)) ? 15625u : 15734u;
}

uint32_t Relogio_Agora(void)
{
    uint16_t c = (uint16_t)T1_CONTA;
    s_rel_total += (uint16_t)(c - s_rel_ultimo);
    s_rel_ultimo = c;
    return s_rel_total;
}

uint32_t Relogio_Us(uint32_t t) { return (uint32_t)(((uint64_t)t * 1000000u) / s_hz); }

/* ------------------------------------------------------------------ CRC, March C- e mensagem */

static uint32_t s_tab[256];
uint32_t Crc32(uint32_t crc, const void *dados, uint32_t n)
{
    if (!s_tab[1])
        for (uint32_t i = 0; i < 256; i++) {
            uint32_t c = i;
            for (int k = 0; k < 8; k++) c = (c & 1u) ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            s_tab[i] = c;
        }
    const uint8_t *p = (const uint8_t *)dados;
    crc = ~crc;
    for (uint32_t i = 0; i < n; i++) crc = s_tab[(crc ^ p[i]) & 0xFFu] ^ (crc >> 8);
    return ~crc;
}

int MarchC(volatile uint32_t *p, uint32_t n, uint32_t *primeiro)
{
    int erros = 0;
#define ERRO(i) do { if (!erros && primeiro) *primeiro = (uint32_t)(p + (i)); erros++; } while (0)
    for (uint32_t i = 0; i < n; i++) p[i] = 0;
    for (uint32_t i = 0; i < n; i++) { if (p[i] != 0u) ERRO(i); p[i] = 0xFFFFFFFFu; }
    for (uint32_t i = 0; i < n; i++) { if (p[i] != 0xFFFFFFFFu) ERRO(i); p[i] = 0; }
    for (uint32_t i = n; i-- > 0;) { if (p[i] != 0u) ERRO(i); p[i] = 0xFFFFFFFFu; }
    for (uint32_t i = n; i-- > 0;) { if (p[i] != 0xFFFFFFFFu) ERRO(i); p[i] = 0; }
    for (uint32_t i = 0; i < n; i++) if (p[i] != 0u) ERRO(i);
    for (uint32_t i = 0; i < n; i++) p[i] = (uint32_t)(p + i) ^ 0x5A5A0000u;
    for (uint32_t i = 0; i < n; i++) if (p[i] != ((uint32_t)(p + i) ^ 0x5A5A0000u)) ERRO(i);
#undef ERRO
    return erros;
}

static char s_msg[240];
const char *Sonda_Mensagem(void) { return s_msg; }
void Sonda_Msg(const char *fmt, ...)
{
    va_list ap;
    va_start(ap, fmt);
    int pos = 0;
    s_msg[0] = 0;
    bancada_texto_anexarv(s_msg, sizeof s_msg, &pos, fmt, ap);
    va_end(ap);
}

/* ------------------------------------------------------------------ identificação */

void Sonda_Ident(void)
{
    MedidasPs1 *m = &g_M;
    /* a string de versão da BIOS (psx-spx): "System ROM Version x.y mm/dd/yy R"; só vale se for texto e começar assim */
    const volatile char *s = (const volatile char *)0xBFC7FF32;
    char b[40];
    int n = 0;
    while (n < 39 && s[n] >= 32 && s[n] < 127) {
        b[n] = s[n];
        n++;
    }
    b[n] = 0;
    m->bios_ok = n > 20 && strncmp(b, "System ROM Version ", 19) == 0;
    m->familia_provavel = -1;
    if (m->bios_ok) {
        memcpy(m->bios, b, (size_t)n + 1);
        const char *v = b + 19;
        m->bios_maior = v[0] >= '0' && v[0] <= '9' ? v[0] - '0' : -1;
        m->bios_menor = v[1] == '.' && v[2] >= '0' && v[2] <= '9' ? v[2] - '0' : -1;
        m->bios_regiao = b[n - 1];
        /* a família provável (psx-spx, as versões da BIOS): 4.4 e 4.5 são do PSone; 5.x é a do PS2 em modo PS1 */
        if (m->bios_maior == 5) m->ps2_modo_ps1 = 1;
        else if (m->bios_maior == 4 && m->bios_menor >= 4) m->familia_provavel = BANCADA_F_PSONE_PM41;
        else if (m->bios_maior >= 1) m->familia_provavel = BANCADA_F_PS1_FAT_PU18_PU22;
    }
    if (m->familia < 0) m->familia = m->familia_provavel;

    /* BC36: a BIOS inteira (512 KB) pelo CRC32, contra a tabela do psx-spx ("BIOS Versions": cada versão conhecida com o
     * CRC32; conferida no PC contra a 3.0a, 8D8CB7E4). A versão lida no texto e o CRC que bate dizem se a BIOS é a original */
    {
        static const struct {
            const char *ver;
            uint32_t crc;
            const char *onde;
        } t[] = { { "1.0j", 0x3B601FC8u, "SCPH-1000" }, { "1.1j", 0x3539DEF6u, "SCPH-3000" }, { "2.0a", 0x55847D8Cu, "DTL-H1001" },
                  { "2.0e", 0x9BB87C4Bu, "SCPH-1002" }, { "2.1j", 0xBC190209u, "SCPH-3500" }, { "2.1a", 0xAFF00F2Fu, "SCPH-1001" },
                  { "2.1e", 0x86C30531u, "SCPH-1002" }, { "2.2j", 0x24FC7E17u, "SCPH-5000" }, { "2.2a", 0x37157331u, "SCPH-1001" },
                  { "2.2e", 0x1E26792Fu, "SCPH-1002" }, { "2.2v", 0x446EC5B2u, "SCPH-5903" }, { "2.2d", 0xDECB22F5u, "DTL-H1100" },
                  { "3.0j", 0xFF3EEB8Cu, "SCPH-5500" }, { "3.0a", 0x8D8CB7E4u, "SCPH-5501/7003" }, { "3.0e", 0xD786F0B9u, "SCPH-5502/5552" },
                  { "4.0j", 0xEC541CD0u, "SCPH-7000/9000" }, { "4.1w", 0xB7C43DADu, "SCPH-7000W" }, { "4.1a", 0x502224B6u, "SCPH-7001/7501/7503/9001" },
                  { "4.1e", 0x318178BFu, "SCPH-7002/7502/9002" }, { "4.3j", 0xF2AF798Bu, "SCPH-100 (PSone)" }, { "4.4a", 0x6A0E22A0u, "SCPH-101 (PSone)" },
                  { "4.4e", 0x0BAD7EA9u, "SCPH-102 (PSone)" }, { "4.5a", 0x171BDCECu, "SCPH-101 (PSone)" }, { "4.5e", 0x76B880E5u, "SCPH-102 (PSone)" },
                  { "5.0t", 0xB7EF81A9u, "SCPH-10000 (PS2)" } };
        m->bios_crc = Crc32(0, (const void *)0xBFC00000, 512u * 1024u);
        m->bios_conferida = 0; /* 0 = a versão não está na tabela; 1 = o CRC bate com a versão lida; 2 = não bate; 3 = bate com outra */
        m->bios_tabela = -1;
        int pela_versao = -1;
        for (int i = 0; i < (int)(sizeof t / sizeof t[0]); i++) {
            if (t[i].crc == m->bios_crc) m->bios_tabela = i;
            if (m->bios_ok && m->bios_maior == t[i].ver[0] - '0' && m->bios_menor == t[i].ver[2] - '0' &&
                (m->bios_regiao | 0x20) == t[i].ver[3])
                pela_versao = i;
        }
        if (m->bios_tabela >= 0) m->bios_conferida = (pela_versao < 0 || pela_versao == m->bios_tabela) ? 1 : 3;
        else if (pela_versao >= 0) m->bios_conferida = 2;
        int i = m->bios_tabela >= 0 ? m->bios_tabela : pela_versao;
        snprintf(m->bios_tabela_txt, sizeof m->bios_tabela_txt, "%s", i >= 0 ? t[i].ver : "-");
        snprintf(m->bios_tabela_onde, sizeof m->bios_tabela_onde, "%s", i >= 0 ? t[i].onde : "-");
        Bancada_Log("PS1ENGINE:BANCADA BIOSCRC %08X %s (versao da tabela %s, %s)", (unsigned)m->bios_crc,
                    m->bios_conferida == 1 ? "confere com a tabela do psx-spx" : m->bios_conferida == 2 ? "NAO confere: a versao lida tem outro CRC (modificada ou corrompida)" :
                    m->bios_conferida == 3 ? "bate com OUTRA versao da tabela" : "fora da tabela do psx-spx",
                    m->bios_tabela_txt, m->bios_tabela_onde);
    }

    /* BC25c: a versão do GPU (psx-spx, "GPU Versions"; a ideia do gpu/version-detect do ps1-tests, reescrita). O GP1(10h)
     * com o índice 7 responde 2 no GPU novo de 208 pinos (dos PU-8 tardios em diante, PSone incluído); o antigo de 160 pinos
     * não conhece o índice 7. Para separar o antigo (versão 0) de um desconhecido (1): o E1 com o bit 12 ligado só aparece
     * no GPUSTAT do desconhecido. O E1 volta ao valor de antes (o bit 15 do GPUSTAT é o bit 11 do E1). */
    DrawSync(0);
    volatile uint32_t *gp0 = (volatile uint32_t *)0x1F801810, *gp1 = (volatile uint32_t *)0x1F801814;
    uint32_t stat = *gp1;
    m->gpustat = stat;
    *gp1 = 0x10000004u; /* um índice conhecido antes: o GPUREAD não fica com o valor de uma leitura velha */
    *gp1 = 0x10000007u;
    if ((*gp0 & 0x00FFFFFFu) == 2u) {
        m->gpu_versao = 2;
    } else {
        *gp0 = 0xE1001000u | (stat & 0x7FFu);
        (void)*gp0;
        m->gpu_versao = (*gp1 & 0x1000u) ? 1 : 0;
        *gp0 = 0xE1000000u | (stat & 0x7FFu) | (((stat >> 15) & 1u) << 11);
    }
    Bancada_Log("PS1ENGINE:BANCADA GPU versao=%d (%s) gpustat=%08X", m->gpu_versao,
                m->gpu_versao == 2 ? "o novo de 208 pinos: PU-8 tardio em diante, PSone" : m->gpu_versao == 0 ? "o antigo de 160 pinos: os primeiros PU-7 e PU-8" : "desconhecido",
                (unsigned)stat);
    Bancada_Log("PS1ENGINE:BANCADA IDENT bios=%s versao=%d.%d regiao=%c ps2_modo_ps1=%d familia_provavel=%s", m->bios_ok ? m->bios : "(nao lida)",
                m->bios_maior, m->bios_menor, m->bios_ok ? m->bios_regiao : '-', m->ps2_modo_ps1,
                m->familia_provavel >= 0 ? g_BancadaFamilias[m->familia_provavel].id : "(sem)");
}

/* ------------------------------------------------------------------ controle e vibração */

static int s_ct_passo, s_ct_q, s_ct_soma[4], s_ct_min[4], s_ct_max[4], s_ct_pediu;

/* BC30: os botões na ordem do pedido (L3 e R3 só no analógico) */
#define BT_L3 0x0002u
#define BT_R3 0x0004u
static const uint32_t s_bt_lista[16] = { BT_CIMA, BT_DIREITA, BT_BAIXO, BT_ESQUERDA, BT_TRIANGULO, BT_CIRCULO, BT_X, BT_QUADRADO,
                                         BT_L1, BT_R1, BT_L2, BT_R2, BT_SELECT, BT_START, BT_L3, BT_R3 };
static const char *const s_bt_nome[16] = { "CIMA", "DIREITA", "BAIXO", "ESQUERDA", "TRIÂNGULO", "CÍRCULO", "X", "QUADRADO",
                                           "L1", "R1", "L2", "R2", "SELECT", "START", "L3 (afundar a alavanca esquerda)", "R3 (afundar a direita)" };
static int s_bt_i;
static uint32_t s_bt_soltos;

int Sonda_ControleQuerSelect(void) { return s_ct_passo == 21 && s_bt_lista[s_bt_i] == BT_SELECT; }

/* os botões apertados agora (o buffer: ativo em 0) */
static uint32_t BotoesDoPad(const uint8_t *pad) { return pad[0] == 0 ? ~((uint32_t)pad[2] | ((uint32_t)pad[3] << 8)) & 0xFFFFu : 0; }

int Sonda_Controle(int modo, uint32_t novos, const uint8_t *pad)
{
    MedidasPs1 *m = &g_M;
#ifdef BANCADA_TESTE
    novos |= BT_X;
#endif
    switch (s_ct_passo) {
    case 0:
        Sonda_Msg("Procurando o controle na porta 1...");
        if (pad[0] == 0 && (pad[1] == 0x41 || pad[1] == 0x73)) {
            m->ctrl_presente = 1;
            m->ctrl_tipo = pad[1];
            /* BC27: no Geral, com o controle digital, a bancada pede um analógico antes (o digital não tem as alavancas nem
             * o motor: sem o pedido, o analógico e a vibração ficavam sem medida e o técnico não sabia por quê) */
            s_ct_passo = pad[1] == 0x73 ? 1 : (modo != MODO_RAPIDO && !s_ct_pediu ? 10 : 3);
            s_ct_q = 0;
        } else if (++s_ct_q > 180) {
            m->ctrl_medido = 1;
            Bancada_Log("PS1ENGINE:BANCADA CONTROLE ausente na porta 1 (3 s)");
            s_ct_passo = 0;
            return 1;
        }
        return 0;
    case 1:
        Sonda_Msg("Solte os dois analógicos e aperte X.");
        if (novos & BT_X) {
            s_ct_passo = 2;
            s_ct_q = 0;
            for (int i = 0; i < 4; i++) {
                s_ct_soma[i] = 0;
                s_ct_min[i] = 999;
                s_ct_max[i] = -1;
            }
        }
        return 0;
    case 2:
        Sonda_Msg("Medindo o centro dos analógicos...");
        if (++s_ct_q <= 20) return 0;
        for (int i = 0; i < 4; i++) {
            int v = pad[4 + i];
            s_ct_soma[i] += v;
            if (v < s_ct_min[i]) s_ct_min[i] = v;
            if (v > s_ct_max[i]) s_ct_max[i] = v;
        }
        if (s_ct_q < 80) return 0;
        m->ctrl_rx = s_ct_soma[0] / 60;
        m->ctrl_ry = s_ct_soma[1] / 60;
        m->ctrl_lx = s_ct_soma[2] / 60;
        m->ctrl_ly = s_ct_soma[3] / 60;
        m->ctrl_ruido = 0;
        for (int i = 0; i < 4; i++)
            if (s_ct_max[i] - s_ct_min[i] > m->ctrl_ruido) m->ctrl_ruido = s_ct_max[i] - s_ct_min[i];
        m->ctrl_centro_medido = 1;
        s_ct_passo = 3;
        return 0;
    case 3:
        m->ctrl_medido = 1;
        Bancada_Log("PS1ENGINE:BANCADA CONTROLE presente tipo=0x%02X centro=%d,%d %d,%d ruido=%d (0 a 255)", m->ctrl_tipo, m->ctrl_lx, m->ctrl_ly, m->ctrl_rx,
                    m->ctrl_ry, m->ctrl_ruido);
        if (modo == MODO_RAPIDO) {
            s_ct_passo = 0;
            return 1;
        }
        /* BC30: no Geral, os botões um por um (e as alavancas no analógico) antes da vibração */
        s_ct_q = 0;
        s_bt_i = 0;
        s_bt_soltos = 0xFFFFu;
        s_ct_passo = 20;
        return 0;
    case 40:
        /* a vibração só num controle analógico (0x73, o DualShock): o digital (SCPH-1080) não tem motor, e dois digitais
         * "sem vibrar" culpavam a linha dos motores do console (achado K3, 13/11) */
        if (m->ctrl_tipo != 0x73) {
            Bancada_Log("PS1ENGINE:BANCADA VIBRACAO nao medida: o controle e digital (tipo 0x%02X), sem motor", m->ctrl_tipo);
            s_ct_passo = 0;
            return 1;
        }
        s_ct_passo = 4;
        return 0;
    /* a vibração guiada (o software não sente o motor: o técnico responde) */
    case 4:
        Sonda_Msg("Vibração: segure o controle e aperte X (1 segundo de vibração).");
        if (novos & BT_X) {
            Vibra_Ligar(true);
            Vibra_PedirModelo(); /* BC34: o modelo do controle vem na mesma entrada no modo de configuração */
            Vibra_Pulso(255, 1000, false);
            Vibra_Pulso(255, 1000, true);
            s_ct_q = 0;
            s_ct_passo = 5;
        }
        return 0;
    case 5:
        Sonda_Msg("Vibrando...");
        if (++s_ct_q < 70) return 0;
        m->ctrl_modelo = Vibra_Modelo();
        Bancada_Log("PS1ENGINE:BANCADA CONTROLEMODELO 45h tipo=%d (1 = analogico/DualShock, 3 = DualShock 2; negativo = sem resposta)", m->ctrl_modelo);
        s_ct_passo = 6;
        return 0;
    case 6:
        Sonda_Msg("O controle vibrou?  X = sim   CÍRCULO = não");
        if (novos & BT_X) {
            m->vib_resultado = 1;
        } else if (novos & BT_CIRCULO) {
            s_ct_passo = 7;
            return 0;
        } else {
            return 0;
        }
        break;
    case 7:
        Sonda_Msg("Troque por outro controle bom e aperte X.\nTRIÂNGULO = não tenho outro.");
        if (novos & BT_X) {
            /* o controle novo chega com os motores travados (sem o comando 4Dh): o Vibra_DepoisDoCartao marca o
             * "destravar" do próximo quadro, como depois do cartão; sem isso o 2º controle nunca vibrava e o laudo
             * culpava a linha dos motores do console (achado C6, 13/11) */
            Vibra_DepoisDoCartao();
            Vibra_Pulso(255, 1000, false);
            Vibra_Pulso(255, 1000, true);
            s_ct_q = 0;
            s_ct_passo = 8;
            return 0;
        }
        if (!(novos & BT_TRIANGULO)) return 0;
        m->vib_resultado = 4;
        break;
    case 8:
        Sonda_Msg("Vibrando o segundo controle...");
        if (++s_ct_q < 70) return 0;
        /* o 2º controle respondeu ao comando dos motores (0x4D com F3 5A)? Sem isso ele não tem motor (digital): não separa
         * controle de console (K3) */
        if (!Vibra_Destravou()) {
            m->vib_resultado = 4;
            Bancada_Log("PS1ENGINE:BANCADA VIBRACAO o 2o controle nao respondeu ao comando dos motores (digital?): sem separar controle de console");
            break;
        }
        s_ct_passo = 9;
        return 0;
    case 9:
        Sonda_Msg("O segundo controle vibrou?  X = sim   CÍRCULO = não");
        if (novos & BT_X) m->vib_resultado = 2;
        else if (novos & BT_CIRCULO) m->vib_resultado = 3;
        else return 0;
        break;
    /* ---- BC30: botão por botão */
    case 20: /* 1 s com tudo solto: o bit que fica ligado o tempo todo é botão preso (ou sujeira no contato) */
        Sonda_Msg("Botões: SOLTE todos os botões e as alavancas...");
        s_bt_soltos &= BotoesDoPad(pad);
        if (++s_ct_q < 60) return 0;
        m->bt_presos = s_bt_soltos;
        m->bt_pedidos = m->bt_ok = 0;
        s_ct_q = 0;
        s_ct_passo = 21;
        return 0;
    case 21: {
        while (s_bt_i < 16 && (s_bt_lista[s_bt_i] == BT_L3 || s_bt_lista[s_bt_i] == BT_R3) && m->ctrl_tipo != 0x73) s_bt_i++;
        if (s_bt_i >= 16) {
            m->bt_medido = 1;
            uint32_t falhou = m->bt_pedidos & ~m->bt_ok;
            Bancada_Log("PS1ENGINE:BANCADA BOTOES pedidos=%04X responderam=%04X falharam=%04X presos=%04X", (unsigned)m->bt_pedidos, (unsigned)m->bt_ok,
                        (unsigned)falhou, (unsigned)m->bt_presos);
            s_ct_q = 0;
            s_ct_passo = m->ctrl_tipo == 0x73 ? 30 : 40;
            for (int i = 0; i < 4; i++) {
                m->an_min[i] = 255;
                m->an_max[i] = 0;
            }
            return 0;
        }
        uint32_t pedido = s_bt_lista[s_bt_i];
        Sonda_Msg("Botões: aperte %s   (%d de 16; %d s)", s_bt_nome[s_bt_i], s_bt_i + 1, 10 - s_ct_q / 60);
#ifdef BANCADA_TESTE
        if (s_ct_q == 5) novos |= pedido; /* o roteiro do gate aperta o botão pedido */
#endif
        m->bt_pedidos |= pedido;
        if (novos & pedido) {
            m->bt_ok |= pedido;
        } else if (++s_ct_q < 600) {
            return 0;
        }
        s_ct_q = 0;
        s_bt_i++;
        return 0;
    }
    case 30: /* as alavancas até o fim: a esquerda e depois a direita, 5 s cada */
    case 31: {
        int esq = s_ct_passo == 30, e0 = esq ? 2 : 0; /* o buffer: RX (4), RY (5), LX (6), LY (7) */
        Sonda_Msg("Alavanca %s: gire até o FIM, em círculos, por 5 s...", esq ? "ESQUERDA" : "DIREITA");
        if (pad[0] == 0 && pad[1] == 0x73)
            for (int i = e0; i < e0 + 2; i++) {
                int v = pad[4 + i];
                if (v < m->an_min[i]) m->an_min[i] = v;
                if (v > m->an_max[i]) m->an_max[i] = v;
            }
        if (++s_ct_q < 300) return 0;
        s_ct_q = 0;
        if (esq) {
            s_ct_passo = 31;
            return 0;
        }
        m->an_medido = 1;
        Bancada_Log("PS1ENGINE:BANCADA ANALOGICO curso LX %d a %d, LY %d a %d, RX %d a %d, RY %d a %d (0 a 255 = o curso inteiro)", m->an_min[2], m->an_max[2],
                    m->an_min[3], m->an_max[3], m->an_min[0], m->an_max[0], m->an_min[1], m->an_max[1]);
        s_ct_passo = 40;
        return 0;
    }
    case 10: /* BC27: o controle digital no Geral: o pedido do analógico */
        s_ct_pediu = 1;
        Sonda_Msg("O controle na porta 1 é DIGITAL: sem as alavancas e sem o motor.\n"
                  "Para medir o analógico e a vibração, troque por um DualShock agora.\n"
                  "X = seguir com o digital (o analógico e a vibração ficam sem medida)");
        if (pad[0] == 0 && pad[1] == 0x73) { /* trocou: o DualShock chegou */
            m->ctrl_tipo = 0x73;
            Bancada_Log("PS1ENGINE:BANCADA CONTROLE trocado pelo analogico (DualShock) a pedido da bancada");
            s_ct_passo = 1;
            return 0;
        }
        if (novos & BT_X) {
            m->ctrl_digital_ficou = 1;
            s_ct_passo = 3;
        }
        return 0;
    default:
        s_ct_passo = 0;
        return 1;
    }
    m->vib_medida = 1;
    Vibra_Ligar(false); /* a leitura própria da vibração sai: o leitor da BIOS volta sozinho para o resto da bancada */
    Bancada_Log("PS1ENGINE:BANCADA VIBRACAO resultado=%d (1 vibrou, 2 o 1o controle falha, 3 os dois falham, 4 sem 2o controle)", m->vib_resultado);
    s_ct_passo = 0;
    return 1;
}

/* ------------------------------------------------------------------ cartão pela BIOS */

#define BIOS_FREAD 0x0001
#define BIOS_FWRITE 0x0002
#define BIOS_FCREAT 0x0200

void Cartao_Iniciar(void)
{
    EnterCriticalSection();
    InitCARD(1);
    StartCARD();
    ChangeClearPAD(0);
    ExitCriticalSection();
    DrawSync(0);
    StopCallback();
    EnterCriticalSection();
    StartPAD();
    StartCARD();
    ExitCriticalSection();
    _bu_init();
    RestartCallback();
}

/* o cartão com o kernel no controle das interrupções (o memcard.c do jogo, DT-423) */
static void Bios(int liga)
{
    if (liga) {
        DrawSync(0);
        StopCallback();
        EnterCriticalSection();
        StartPAD();
        StartCARD();
        ExitCriticalSection();
    } else {
        RestartCallback();
        Vibra_DepoisDoCartao();
    }
}

int Cartao_Gravar(const char *nome, const uint8_t *bloco)
{
    char c[40] = "bu00:";
    strncat(c, nome, 30);
    Bios(1);
    int fd = open(c, BIOS_FWRITE);
    if (fd < 0) {
        fd = open(c, BIOS_FCREAT | (1 << 16));
        if (fd >= 0) close(fd);
        fd = open(c, BIOS_FWRITE);
    }
    int w = fd >= 0 ? write(fd, bloco, 8192) : -1;
    if (fd >= 0) close(fd);
    Bios(0);
    return w == 8192;
}

int Cartao_Ler(const char *nome, uint8_t *bloco)
{
    char c[40] = "bu00:";
    strncat(c, nome, 30);
    Bios(1);
    int fd = open(c, BIOS_FREAD);
    int r = fd >= 0 ? read(fd, bloco, 8192) : -1;
    if (fd >= 0) close(fd);
    Bios(0);
    return r == 8192;
}

int Cartao_Apagar(const char *nome)
{
    char c[40] = "bu00:";
    strncat(c, nome, 30);
    Bios(1);
    int r = erase(c);
    Bios(0);
    return r == 1;
}

int Cartao_Contar(const char *prefixo, int *livres, int *maior, int *arquivos)
{
    static struct DIRENTRY e;
    int usados = 0, n = 0, k = (int)strlen(prefixo), mx = 0, todos = 0;
    Bios(1);
    struct DIRENTRY *d = firstfile("bu00:*", &e);
    while (d) {
        usados += (e.size + 8191) / 8192;
        todos++;
        if (strncmp(e.name, prefixo, (size_t)k) == 0) {
            n++;
            /* o número no fim do nome (B?BANCADA-0007 -> 7): a sessão nova é o maior + 1, e não a contagem + 1, para não
             * regravar uma sessão depois que o técnico apaga uma antiga (achado C2, 13/11) */
            int fim = (int)strlen(e.name), ini = fim, v = 0;
            while (ini > 0 && e.name[ini - 1] >= '0' && e.name[ini - 1] <= '9') ini--;
            for (int i = ini; i < fim && i < ini + 6; i++) v = v * 10 + (e.name[i] - '0');
            if (ini < fim && v > mx) mx = v;
        }
        d = nextfile(&e);
    }
    Bios(0);
    if (livres) *livres = 15 - usados;
    if (maior) *maior = mx;
    if (arquivos) *arquivos = todos;
    return n;
}

static uint8_t s_bloco[8192], s_volta[8192];

/* ---- BC31: o cartão inteiro, só lendo. Cada arquivo do cartão lido pela BIOS, um bloco de 8 KB por quadro, com o tempo de
 * cada um; nada é gravado nem apagado. Os blocos livres não têm arquivo e a BIOS não os lê (a leitura setor a setor direto
 * no cartão é outra sonda, ainda não aprovada) */
static char s_mc_nome[15][21];
static int s_mc_blocos[15], s_mc_n, s_mc_i, s_mc_b, s_mc_passo, s_mc_fd = -1;

static int Cartao_LerTudo(void)
{
    MedidasPs1 *m = &g_M;
    if (s_mc_passo == 1) { /* a lista dos arquivos */
        static struct DIRENTRY e;
        s_mc_n = 0;
        Bios(1);
        struct DIRENTRY *d = firstfile("bu00:*", &e);
        while (d && s_mc_n < 15) {
            snprintf(s_mc_nome[s_mc_n], sizeof s_mc_nome[0], "%s", e.name);
            s_mc_blocos[s_mc_n] = (e.size + 8191) / 8192;
            s_mc_n++;
            d = nextfile(&e);
        }
        Bios(0);
        s_mc_i = s_mc_b = 0;
        s_mc_fd = -1;
        m->mc_tudo_blocos = m->mc_tudo_falhas = 0;
        m->mc_tudo_pior_us = 0;
        m->mc_tudo_pior[0] = 0;
        s_mc_passo = 2;
        return 0;
    }
    if (s_mc_i >= s_mc_n) {
        m->mc_tudo_medido = 1;
        Bancada_Log("PS1ENGINE:BANCADA CARTAOTUDO %d arquivo(s), %d bloco(s) lidos, %d com falha; o mais lento %u ms (%s)", s_mc_n, m->mc_tudo_blocos,
                    m->mc_tudo_falhas, (unsigned)(m->mc_tudo_pior_us / 1000u), m->mc_tudo_pior[0] ? m->mc_tudo_pior : "-");
        s_mc_passo = 0;
        return 1;
    }
    /* um arquivo por chamada, aberto, lido bloco a bloco e fechado na mesma vez (o arquivo não fica aberto entre os quadros,
     * com as interrupções de volta ao jogo); a mensagem aparece antes, no quadro anterior */
    if (!s_mc_b) {
        Sonda_Msg("Cartão inteiro (só lendo): arquivo %d de %d (%d bloco(s), ~2 s cada)...", s_mc_i + 1, s_mc_n, s_mc_blocos[s_mc_i]);
        s_mc_b = 1;
        return 0;
    }
    char c[40] = "bu00:";
    strncat(c, s_mc_nome[s_mc_i], 30);
    Bios(1);
    s_mc_fd = open(c, BIOS_FREAD);
    for (int b = 0; b < s_mc_blocos[s_mc_i]; b++) {
        uint32_t t0 = Relogio_Agora();
        int r = s_mc_fd >= 0 ? read(s_mc_fd, s_volta, 8192) : -1;
        uint32_t us = Relogio_Us(Relogio_Agora() - t0);
        m->mc_tudo_blocos++;
        if (r != 8192) m->mc_tudo_falhas++;
        if (us > m->mc_tudo_pior_us) {
            m->mc_tudo_pior_us = us;
            snprintf(m->mc_tudo_pior, sizeof m->mc_tudo_pior, "%.20s bloco %d", s_mc_nome[s_mc_i], b + 1);
        }
        if (r != 8192) {
            Bancada_Log("PS1ENGINE:BANCADA CARTAOTUDO falha ao ler %s bloco %d", s_mc_nome[s_mc_i], b + 1);
            break;
        }
    }
    if (s_mc_fd >= 0) close(s_mc_fd);
    s_mc_fd = -1;
    Bios(0);
    s_mc_i++;
    s_mc_b = 0;
    return 0;
}

/* ---- BC35: o cartão setor por setor, direto no cartão (psx-spx, "Memory Card Read Data Command (52h)"). O pacote:
 *   manda 81h 52h 00h 00h MSB LSB 00h 00h 00h 00h + 128 x 00h + 00h 00h
 *   volta  --  FLAG 5Ah 5Dh  --  --  5Ch 5Dh MSB LSB + 128 dados    + CHK 47h
 * CHK = o XOR do MSB, do LSB e dos 128 bytes; 47h ("G") = leitura boa. O cartão da Sony responde o endereço FFFFh para um
 * setor estragado e para sem os dados. Só LEITURA: o comando de gravar (57h) nunca é mandado (a auditoria confere). A conversa
 * é pelos registradores do SIO0 (o mesmo do vibra.c), com o leitor do controle e do cartão da BIOS parado durante a leitura. */
#define SIO_CR_TXEN 0x0001u
#define SIO_CR_DTR 0x0002u
#define SIO_CR_ACK 0x0010u
#define SIO_CR_RESET 0x0040u
#define SIO_CR_DSRIEN 0x1000u
#define SIO_SR_RXRDY 0x0002u
#define SIO_SR_IRQ 0x0200u

static void SioEspera(uint32_t n)
{
    for (volatile uint32_t i = 0; i < n; i++) {
    }
}

/* um setor; devolve 1 certo, 2 estragado (FFFFh), 3 soma errada, 4 sem o 47h, 0 sem resposta */
static int CartaoSetorCru(uint16_t setor)
{
    uint8_t rx[140];
    memset(rx, 0, sizeof rx);
    SIO_CTRL(0) = SIO_CR_TXEN | SIO_CR_DTR | SIO_CR_DSRIEN | SIO_CR_ACK; /* a porta 1 (o bit 13 em 0) */
    SioEspera(300);
    int got = 0;
    for (int i = 0; i < 140; i++) {
        uint8_t tx = i == 0 ? 0x81 : i == 1 ? 0x52 : i == 4 ? (uint8_t)(setor >> 8) : i == 5 ? (uint8_t)setor : 0x00;
        SIO_DATA(0) = tx;
        uint32_t t = 40000;
        while (!(SIO_STAT(0) & SIO_SR_RXRDY) && --t) {
        }
        if (!t) break;
        rx[i] = SIO_DATA(0);
        got++;
        if (i == 139) break;
        t = 40000; /* o cartão confirma cada byte com o /ACK, menos o último */
        while (!(SIO_STAT(0) & SIO_SR_IRQ) && --t) {
        }
        if (!t) break;
        SIO_CTRL(0) = SIO_CR_TXEN | SIO_CR_DTR | SIO_CR_DSRIEN | SIO_CR_ACK;
    }
    SIO_CTRL(0) = 0;
    SioEspera(300);
    if (got < 10 || rx[2] != 0x5A || rx[3] != 0x5D) return 0;
    if (rx[8] == 0xFF && rx[9] == 0xFF) return 2;
    if (got < 140) return 0;
    uint8_t chk = (uint8_t)(setor >> 8) ^ (uint8_t)setor;
    for (int i = 10; i < 138; i++) chk ^= rx[i];
    if (chk != rx[138]) return 3;
    if (rx[139] != 0x47) return 4;
    return 1;
}

static int s_cru_setor;

static int Cartao_LerCru(void)
{
    MedidasPs1 *m = &g_M;
    if (s_cru_setor == 0) {
        m->mc_cru_ok = m->mc_cru_ruins = m->mc_cru_soma = m->mc_cru_fim = m->mc_cru_mudo = 0;
        m->mc_cru_primeiro = -1;
    }
    Sonda_Msg("Cartão setor por setor (só lendo, direto no cartão): %d de 1024...", s_cru_setor);
    /* 32 setores por quadro, com o leitor do controle e do cartão da BIOS parado só durante eles */
    DrawSync(0);
    StopPAD();
    SIO_CTRL(0) = SIO_CR_RESET;
    SIO_MODE(0) = 0x000D;
    SIO_BAUD(0) = 0x0088;
    for (int k = 0; k < 32 && s_cru_setor < 1024; k++, s_cru_setor++) {
        int r = CartaoSetorCru((uint16_t)s_cru_setor);
        if (r == 1) m->mc_cru_ok++;
        else {
            if (r == 2) m->mc_cru_ruins++;
            else if (r == 3) m->mc_cru_soma++;
            else if (r == 4) m->mc_cru_fim++;
            else m->mc_cru_mudo++;
            if (m->mc_cru_primeiro < 0) m->mc_cru_primeiro = s_cru_setor;
        }
        /* o 1º setor sem resposta: o cartão não fala o comando direto (ou não há cartão): para aqui */
        if (s_cru_setor == 0 && r == 0) {
            s_cru_setor = 1024;
            break;
        }
    }
    StartPAD();
    ChangeClearPAD(0);
    if (s_cru_setor < 1024) return 0;
    m->mc_cru_medido = 1;
    Bancada_Log("PS1ENGINE:BANCADA CARTAOCRU 1024 setores: %d certos, %d estragados (FFFFh), %d soma errada, %d sem 47h, %d sem resposta; o 1o com problema %d",
                m->mc_cru_ok, m->mc_cru_ruins, m->mc_cru_soma, m->mc_cru_fim, m->mc_cru_mudo, m->mc_cru_primeiro);
    s_cru_setor = 0;
    return 1;
}

int Sonda_Cartao(int modo)
{
    MedidasPs1 *m = &g_M;
    if (s_mc_passo == 3) {
        if (!Cartao_LerCru()) return 0;
        s_mc_passo = 0;
        return 1;
    }
    if (s_mc_passo) {
        if (!Cartao_LerTudo()) return 0;
        s_mc_passo = 3; /* BC35 depois do BC31 */
        return 0;
    }
    Sonda_Msg("Cartão da porta 1: gravando, lendo e apagando um bloco de teste...");
    for (int i = 0; i < 8192; i++) s_bloco[i] = (uint8_t)(i * 13 + 7);
    memcpy(s_bloco, "SC", 2); /* um cabeçalho mínimo: a BIOS não estranha o arquivo enquanto ele existe */
    /* o diretório primeiro: com o cartão cheio a gravação falha sem que o cartão esteja ausente (achado M4, 13/11) */
    int arquivos = 0, livres = 0;
    Cartao_Contar("BA", &livres, NULL, &arquivos);
    m->mc_cheio = arquivos > 0 && livres <= 0;
    int ok = 0, lido = 0;
    if (!m->mc_cheio) {
        uint32_t t0 = Relogio_Agora();
        ok = Cartao_Gravar("BABANCTESTE", s_bloco);
        m->mc_us_gravar = Relogio_Us(Relogio_Agora() - t0);
        if (ok) {
            t0 = Relogio_Agora();
            lido = Cartao_Ler("BABANCTESTE", s_volta);
            m->mc_us_ler = Relogio_Us(Relogio_Agora() - t0);
            Cartao_Apagar("BABANCTESTE");
        }
    }
    /* presente: gravou, ou o diretório tem arquivos; sem nenhum dos dois o cartão não foi lido (ausente ou sem formato) e
     * os blocos livres ficam "não lido" (-1), nunca um número inventado */
    m->mc_presente = ok || arquivos > 0;
    m->mc_teste_ok = ok && lido && Crc32(0, s_bloco, 8192) == Crc32(0, s_volta, 8192);
    m->mc_livres = m->mc_presente ? livres : -1;
    m->mc_medido = 1;
    Bancada_Log("PS1ENGINE:BANCADA CARTAO %s gravar=%u us ler=%u us livres=%d blocos",
                m->mc_teste_ok ? "OK" : (m->mc_cheio ? "CHEIO" : (m->mc_presente ? "FAIL" : "AUSENTE")), (unsigned)m->mc_us_gravar, (unsigned)m->mc_us_ler,
                m->mc_livres);
    if (modo != MODO_RAPIDO && m->mc_presente) { /* BC31: no Geral, o cartão inteiro só lendo */
        s_mc_passo = 1;
        return 0;
    }
    return 1;
}

/* ------------------------------------------------------------------ RAM principal e scratchpad */

extern char _bss_end[];
static uint32_t s_ram_ini, s_ram_fim, s_ram_pos;

int Sonda_Ram(int modo)
{
    MedidasPs1 *m = &g_M;
    if (!s_ram_ini) {
        uint32_t sp;
        __asm__ volatile("move %0, $sp" : "=r"(sp));
        s_ram_ini = (((uint32_t)_bss_end + 4095u) & ~4095u) & 0x1FFFFFFFu;
        s_ram_fim = ((sp - 65536u) & ~4095u) & 0x1FFFFFFFu; /* 64 KB de folga para a pilha */
        s_ram_pos = s_ram_ini;
        m->ram_kb_livres = s_ram_fim > s_ram_ini ? (s_ram_fim - s_ram_ini) / 1024u : 0;
        m->ram_kb_testados = 0;
        m->ram_erros = 0;
    }
    /* a RAM livre inteira em todos os modos (o Rápido testava 4 KB de cada 64 KB e podia dizer "0 erro" fora da amostra:
     * BC9, 13/11, precisão antes de tempo) */
    (void)modo;
    uint32_t bloco = 32768u, passo = bloco;
    if (s_ram_pos + bloco <= s_ram_fim) {
        Sonda_Msg("RAM principal: %u de %u KB livres (March C-)...", (unsigned)((s_ram_pos - s_ram_ini) / 1024u), (unsigned)m->ram_kb_livres);
        uint32_t primeiro = 0;
        /* pelo segmento sem cache (KSEG1): a RAM de verdade */
        int e = MarchC((volatile uint32_t *)(0xA0000000u | s_ram_pos), bloco / 4u, &primeiro);
        if (e && !m->ram_erros) m->ram_primeiro_erro = primeiro & 0x1FFFFFFFu;
        m->ram_erros += e;
        m->ram_kb_testados += bloco / 1024u;
        s_ram_pos += passo;
        Relogio_Agora();
        return 0;
    }
    m->ram_medida = 1;
    s_ram_ini = 0;
    Bancada_Log("PS1ENGINE:BANCADA RAM %s %u KB testados de %u KB livres (o programa e a pilha ficam fora), %d erro(s)", m->ram_erros ? "FAIL" : "OK",
                (unsigned)m->ram_kb_testados, (unsigned)m->ram_kb_livres, m->ram_erros);
    return 1;
}

static uint32_t s_spr_copia[256];

int Sonda_Scratch(int modo)
{
    (void)modo;
    MedidasPs1 *m = &g_M;
    volatile uint32_t *spr = (volatile uint32_t *)0x1F800000;
    uint32_t primeiro = 0;
    EnterCriticalSection();
    for (int i = 0; i < 256; i++) s_spr_copia[i] = spr[i];
    m->spr_erros = MarchC(spr, 256, &primeiro);
    for (int i = 0; i < 256; i++) spr[i] = s_spr_copia[i];
    ExitCriticalSection();
    m->spr_medida = 1;
    Bancada_Log("PS1ENGINE:BANCADA SCRATCHPAD %s 1 KB, %d erro(s)", m->spr_erros ? "FAIL" : "OK", m->spr_erros);
    return 1;
}

/* ------------------------------------------------------------------ VRAM (fora das duas telas e da fonte) */

/* alinhados em 4 bytes: o DMA do LoadImage/StoreImage pede palavras (um vetor de uint16_t só garante 2: achado B13) */
static uint16_t s_vram_pad[64 * 64] __attribute__((aligned(4))), s_vram_volta[64 * 64] __attribute__((aligned(4)));
static int s_vram_bloco;

int Sonda_Vram(int modo)
{
    (void)modo; /* a mesma área em todos os modos (BC9) */
    MedidasPs1 *m = &g_M;
    /* a área testada: x de 320 a 959 (as telas ficam em x < 320; a fonte do SDK em x = 960), y de 0 a 511: 10 x 8 blocos de
     * 64 x 64 pixels de 16 bits (8 KB cada) */
    int total = 80;
    if (s_vram_bloco == 0) {
        m->vram_erros = 0;
        m->vram_blocos = 0;
    }
    for (int k = 0; k < 4 && s_vram_bloco < total; k++) {
        int b = s_vram_bloco, bx = 320 + (b % 10) * 64, by = (b / 10) * 64;
        RECT r = { (int16_t)bx, (int16_t)by, 64, 64 };
        for (int v = 0; v < 2; v++) {
            for (int i = 0; i < 64 * 64; i++) {
                uint16_t x = (uint16_t)((b << 8) ^ i ^ 0x5A3Cu);
                s_vram_pad[i] = v ? (uint16_t)~x : x;
            }
            LoadImage(&r, (const uint32_t *)s_vram_pad);
            DrawSync(0);
            memset(s_vram_volta, 0, sizeof s_vram_volta);
            StoreImage(&r, (uint32_t *)s_vram_volta);
            DrawSync(0);
            if (memcmp(s_vram_pad, s_vram_volta, sizeof s_vram_pad) != 0) {
                m->vram_erros++;
                break;
            }
        }
        m->vram_blocos++;
        s_vram_bloco += 1; /* todos os blocos em todos os modos (BC9) */
    }
    if (s_vram_bloco < total) {
        Sonda_Msg("VRAM: bloco %d de %d (64 x 64)...", s_vram_bloco, total);
        return 0;
    }
    s_vram_bloco = 0;
    m->vram_medida = 1;
    Bancada_Log("PS1ENGINE:BANCADA VRAM %s %d blocos de 8 KB testados (640 x 512 fora das telas e da fonte), %d com erro", m->vram_erros ? "FAIL" : "OK",
                m->vram_blocos, m->vram_erros);
    return 1;
}

/* ------------------------------------------------------------------ leitor de CD */

#define BLOCO_CD 32 /* setores por bloco das zonas (64 KB) */
static uint32_t s_cd[BLOCO_CD * 512];
static int s_cd_passo, s_cd_zona, s_cd_q;
/* 1 = sem disco: a tela só espera a resposta (X tenta de novo, CÍRCULO pula); antes o CdlInit com 20 s de prazo rodava a
 * cada quadro e congelava a tela (achado B11, 13/11) */
static int s_cd_sem_disco_espera;

/* espera um comando que bloqueia (o seek) com prazo, chamando o relógio; 1 = terminou bem */
static int CdEspera(uint32_t prazo_ms)
{
    uint32_t t0 = Relogio_Agora();
    for (;;) {
        int s = CdSync(1, 0);
        if (s == CdlComplete) return 1;
        if (s == CdlDiskError) return 0;
        if (Relogio_Us(Relogio_Agora() - t0) > prazo_ms * 1000u) return 0;
    }
}

static uint32_t CdLer(uint32_t lba, int n, int *erro);

/* BC25: a lista do menu Ferramentas (o FERRAM.TXT da raiz do disco: "ARQUIVO.EXE|nome|o que faz" por linha), lida com o
 * prazo do CdLer; devolve os bytes lidos (0 = sem o arquivo ou a leitura falhou) */
static int ArquivoTexto_Ler(const char *nome, char *buf, int max)
{
    CdlFILE f;
    buf[0] = 0;
    if (!CdSearchFile(&f, nome) || f.size == 0) return 0;
    int n = (int)((f.size + 2047u) / 2048u);
    if (n > 2) n = 2; /* até 4 KB: cabe a lista */
    int erro = 0;
    if (!CdLer((uint32_t)CdPosToInt(&f.pos), n, &erro)) return 0;
    int t = (int)f.size < max - 1 ? (int)f.size : max - 1;
    memcpy(buf, s_cd, (size_t)t);
    buf[t] = 0;
    return t;
}

int Ferramentas_Ler(char *buf, int max) { return ArquivoTexto_Ler("\\FERRAM.TXT;1", buf, max); }

/* ------------------------------------------------------------------ o áudio do CD (BC25b)
 * As faixas do YEDS-18 (o CD de teste de áudio da Sony) gravadas como faixas de áudio do disco da bancada (o FAIXAS.TXT:
 * "faixa do disco|faixa do YEDS-18|título"). O leitor toca o seno de 1 kHz nos dois lados, só na esquerda e só na direita
 * (as faixas 2, 8 e 10 do YEDS-18), pelo caminho do áudio de CD do PS1 (o leitor, o DAC e a mistura no SPU), e o técnico
 * diz se ouviu. A posição do leitor (o subcanal Q, CdlGetlocP) confirma que ele está na faixa pedida. Só leitura. */
static const int s_cda_yeds[3] = { 2, 8, 10 };
static const char *const s_cda_nome[3] = { "1 kHz nos DOIS lados", "1 kHz só na ESQUERDA", "1 kHz só na DIREITA" };
static char s_cda_txt[2048];
static int s_cda_passo, s_cda_q, s_cda_i, s_cda_faixa[3];

static int CdaFaixaDoDisco(int yeds)
{
    for (char *p = s_cda_txt; *p;) {
        int disco = 0, n = 0;
        while (*p >= '0' && *p <= '9') disco = disco * 10 + (*p++ - '0');
        if (*p == '|') p++;
        while (*p >= '0' && *p <= '9') n = n * 10 + (*p++ - '0');
        if (n == yeds && disco >= 2) return disco;
        while (*p && *p != '\n') p++;
        if (*p) p++;
    }
    return 0;
}

static int CdaTocar(int faixa)
{
    uint8_t t = (uint8_t)itob(faixa), r[8];
    memset(r, 0, sizeof r);
    if (!CdControlB(CdlGetTD, &t, r)) return 0;
    CdlLOC loc;
    loc.minute = r[1];
    loc.second = r[2];
    loc.sector = 0;
    loc.track = 0;
    uint8_t modo = CdlModeDA;
    CdlATV atv = { 128, 0, 128, 0 }; /* o canal esquerdo do CD no esquerdo do SPU, o direito no direito, a 100% */
    CdMix(&atv);
    SpuSetCommonCDVolume(0x3FFF, 0x3FFF);
    if (!CdControlB(CdlSetmode, &modo, 0) || !CdControlB(CdlSetloc, &loc, 0)) return 0;
    return CdControl(CdlPlay, 0, 0);
}

int Sonda_CdAudio(int modo, uint32_t novos)
{
    (void)modo;
    MedidasPs1 *m = &g_M;
    if (s_cda_passo == 0) {
        if (!ArquivoTexto_Ler("\\FAIXAS.TXT;1", s_cda_txt, sizeof s_cda_txt)) {
            m->cda_resultado = 4;
            Bancada_Log("PS1ENGINE:BANCADA CDAUDIO nao se aplica: o disco nao tem as faixas de audio (o FAIXAS.TXT)");
            return 1;
        }
        for (int i = 0; i < 3; i++) s_cda_faixa[i] = CdaFaixaDoDisco(s_cda_yeds[i]);
        s_cda_i = 0;
        s_cda_passo = 1;
        return 0;
    }
    if (s_cda_i >= 3) {
        CdControlB(CdlPause, 0, 0);
        uint8_t modo0 = 0;
        CdControlB(CdlSetmode, &modo0, 0);
        m->cda_resultado = 1;
        Bancada_Log("PS1ENGINE:BANCADA CDAUDIO dois=%s esquerda=%s direita=%s; a faixa certa no subcanal Q: %d de 3",
                    m->cda_resp[0] == 1 ? "ouviu" : m->cda_resp[0] == 2 ? "NAO" : "pulado", m->cda_resp[1] == 1 ? "ouviu" : m->cda_resp[1] == 2 ? "NAO" : "pulado",
                    m->cda_resp[2] == 1 ? "ouviu" : m->cda_resp[2] == 2 ? "NAO" : "pulado", m->cda_faixa_ok[0] + m->cda_faixa_ok[1] + m->cda_faixa_ok[2]);
        s_cda_passo = 0;
        return 1;
    }
    if (s_cda_passo == 1) {
        if (!s_cda_faixa[s_cda_i] || !CdaTocar(s_cda_faixa[s_cda_i])) {
            m->cda_resp[s_cda_i] = 3;
            s_cda_i++;
            return 0;
        }
        s_cda_q = 0;
        s_cda_passo = 2;
        return 0;
    }
    /* uns quadros depois: a posição do leitor pelo subcanal Q (a faixa tocando é a pedida?) */
    if (++s_cda_q == 45) {
        CdlLOCINFOP info;
        memset(&info, 0, sizeof info);
        if (CdControlB(CdlGetlocP, 0, (uint8_t *)&info)) m->cda_faixa_ok[s_cda_i] = btoi(info.track) == s_cda_faixa[s_cda_i];
    }
    Sonda_Msg("Áudio do CD: tocando o tom de %s.\nOuviu? X sim  O não  TRIÂNGULO pular", s_cda_nome[s_cda_i]);
    if (s_cda_q < 46) return 0;
#ifdef BANCADA_TESTE
    novos |= BT_X;
#endif
    int r = (novos & BT_X) ? 1 : (novos & BT_CIRCULO) ? 2 : (novos & BT_TRIANGULO) ? 3 : 0;
    if (!r) return 0;
    m->cda_resp[s_cda_i] = r;
    CdControlB(CdlPause, 0, 0);
    s_cda_i++;
    s_cda_passo = 1;
    return 0;
}

/* ------------------------------------------------------------------ mouse e tampa (BC25c) */

static int s_mo_q, s_mo_dx, s_mo_dy;

/* o mouse na porta 2 (a ideia do padtest, reescrita; psx-spx, "Mouse"): o tipo 0x12, os botões no 3º e 4º bytes (ativos em
 * 0: o direito no bit 10, o esquerdo no 11) e o movimento com sinal no 5º (X) e no 6º (Y). Sem mouse na porta 2 a sonda
 * só anota e segue (o controle da bancada fica na porta 1). 1 = acabou */
int Sonda_Mouse(const uint8_t *pad2)
{
    MedidasPs1 *m = &g_M;
    if (s_mo_q == 0 && !(pad2[0] == 0 && pad2[1] == 0x12)) {
        Bancada_Log("PS1ENGINE:BANCADA MOUSE nao ligado na porta 2 (nao medido)");
        return 1;
    }
    uint32_t bt = ~((uint32_t)pad2[2] | ((uint32_t)pad2[3] << 8)) & 0xFFFFu;
    if (pad2[0] == 0 && pad2[1] == 0x12) {
        int dx = (int8_t)pad2[4], dy = (int8_t)pad2[5];
        s_mo_dx += dx < 0 ? -dx : dx;
        s_mo_dy += dy < 0 ? -dy : dy;
        if (bt & 0x0800u) m->mouse_esq = 1;
        if (bt & 0x0400u) m->mouse_dir = 1;
    }
    m->mouse_x = s_mo_dx > 40;
    m->mouse_y = s_mo_dy > 40;
    Sonda_Msg("Mouse na porta 2: mova para os lados, para cima e para baixo, e aperte os dois botões.\n"
              "Movimento: %s %s   Botões: %s %s   (%d s)",
              m->mouse_x ? "X ok" : "X -", m->mouse_y ? "Y ok" : "Y -", m->mouse_esq ? "esq ok" : "esq -", m->mouse_dir ? "dir ok" : "dir -",
              (900 - s_mo_q) / 60);
    if (++s_mo_q < 900 && !(m->mouse_x && m->mouse_y && m->mouse_esq && m->mouse_dir)) return 0;
    m->mouse_medido = 1;
    Bancada_Log("PS1ENGINE:BANCADA MOUSE porta 2: movimento x=%s y=%s botoes esquerdo=%s direito=%s", m->mouse_x ? "ok" : "NAO",
                m->mouse_y ? "ok" : "NAO", m->mouse_esq ? "ok" : "NAO", m->mouse_dir ? "ok" : "NAO");
    s_mo_q = s_mo_dx = s_mo_dy = 0;
    return 1;
}

static uint32_t CdLer(uint32_t lba, int n, int *erro);
static int s_tp_passo, s_tp_q;
__attribute__((unused)) static uint32_t s_tp_t0;

/* o estado do leitor pelo Getstat (CdlNop); -1 = o comando não respondeu */
__attribute__((unused)) static int CdEstado(void)
{
    uint8_t r[32]; /* o SDK copia até 32 bytes de resposta (MAX_RESULT_SIZE do psxcd_common.c) */
    return CdControlB(CdlNop, 0, r) ? r[0] : -1;
}

/* a tampa (a ideia do cdrom/disc-swap do ps1-tests, reescrita; psx-spx, "CDROM Controller Status": o bit 4 do estado é a
 * tampa aberta, e fica ligado até um Getstat depois de fechar). O técnico abre e fecha; a bancada vê a chave da tampa nos
 * dois sentidos e confere que o disco volta a ler (o setor 16). A chave da tampa quebrada é defeito comum no PSone: o leitor
 * acha que a tampa está aberta e não gira. 1 = acabou */
int Sonda_Tampa(uint32_t novos)
{
    MedidasPs1 *m = &g_M;
#ifdef BANCADA_TESTE
    (void)novos;
    m->tampa_resultado = 3;
    Bancada_Log("PS1ENGINE:BANCADA TAMPA pulada: o emulador nao abre a tampa (fica para o console, DT-466)");
    return 1;
#else
    if (s_tp_passo < 2 && (novos & BT_TRIANGULO)) {
        m->tampa_resultado = 3;
        Bancada_Log("PS1ENGINE:BANCADA TAMPA pulada pelo tecnico");
        s_tp_passo = s_tp_q = 0;
        return 1;
    }
    ++s_tp_q;
    switch (s_tp_passo) {
    case 0:
        CdControlB(CdlPause, 0, 0);
        s_tp_t0 = Relogio_Agora();
        s_tp_q = 0;
        s_tp_passo = 1;
        return 0;
    case 1: /* esperando abrir */
        Sonda_Msg("Tampa do leitor: ABRA a tampa (o disco para de girar).\nTRIÂNGULO pula este teste.   (%d s)", 30 - (int)(s_tp_q / 60));
        if (s_tp_q % 10 == 0) {
            int e = CdEstado();
            if (e >= 0 && (e & 0x10)) {
                m->tampa_ms_abrir = Relogio_Us(Relogio_Agora() - s_tp_t0) / 1000u;
                s_tp_passo = 2;
                s_tp_q = 0;
                return 0;
            }
        }
        if (s_tp_q < 1800) return 0;
        m->tampa_resultado = 2;
        break;
    case 2: /* esperando fechar: o bit some no Getstat depois de fechada */
        Sonda_Msg("A bancada viu a tampa ABERTA.\nAgora FECHE a tampa, com o mesmo disco dentro.   (%d s)", 30 - (int)(s_tp_q / 60));
        if (s_tp_q % 10 == 0) {
            int e = CdEstado();
            if (e >= 0 && !(e & 0x10)) {
                s_tp_t0 = Relogio_Agora();
                s_tp_passo = 3;
                s_tp_q = 0;
                return 0;
            }
        }
        if (s_tp_q < 1800) return 0;
        m->tampa_resultado = 5;
        break;
    case 3: /* fechada: o disco volta a ler (o leitor gira, acha o índice e lê o setor 16) */
        Sonda_Msg("Tampa fechada. Esperando o disco ler de novo...   (%d s)", 20 - (int)(s_tp_q / 60));
        if (s_tp_q % 30 == 0) {
            int erro = 0;
            if (CdLer(16, 1, &erro)) {
                m->tampa_ms_ler = Relogio_Us(Relogio_Agora() - s_tp_t0) / 1000u;
                m->tampa_resultado = 1;
                break;
            }
        }
        if (s_tp_q < 1200) return 0;
        m->tampa_resultado = 4;
        break;
    }
    static const char *const txt[6] = { "", "abriu, fechou e o disco voltou a ler", "NAO viu a tampa abrir em 30 s (a chave da tampa?)", "pulada",
                                        "fechou mas o disco NAO voltou a ler em 20 s", "NAO viu a tampa fechar em 30 s (a chave da tampa?)" };
    Bancada_Log("PS1ENGINE:BANCADA TAMPA %s; abriu em %u ms, leu %u ms depois de fechar", txt[m->tampa_resultado], (unsigned)m->tampa_ms_abrir,
                (unsigned)m->tampa_ms_ler);
    s_tp_passo = s_tp_q = 0;
    return 1;
#endif
}

/* lê n setores de lba (velocidade dupla) e devolve o tempo em us (0 = falhou) */
static uint32_t CdLer(uint32_t lba, int n, int *erro)
{
    CdlLOC loc;
    CdIntToPos((int)lba, &loc);
    *erro = 0;
    uint32_t t0 = Relogio_Agora();
    if (!CdControl(CdlSetloc, &loc, 0) || !CdRead(n, s_cd, CdlModeSpeed)) {
        *erro = 1;
        return 0;
    }
    int r;
    while ((r = CdReadSync(1, 0)) > 0) {
        Relogio_Agora();
        if (Relogio_Us(Relogio_Agora() - t0) > 10000000u) {
            /* a leitura presa para de vez: sem o Pause ela seguia escrevendo no s_cd durante as leituras seguintes (B5) */
            CdControlB(CdlPause, 0, 0);
            *erro = 2;
            return 0;
        }
    }
    uint32_t us = Relogio_Us(Relogio_Agora() - t0);
    if (r < 0) {
        *erro = 3;
        return 0;
    }
    return us ? us : 1;
}

static uint32_t CdBusca(uint32_t lba)
{
    CdlLOC loc;
    CdIntToPos((int)lba, &loc);
    uint32_t t0 = Relogio_Agora();
    if (!CdControl(CdlSetloc, &loc, 0) || !CdControl(CdlSeekL, 0, 0) || !CdEspera(5000)) return 0;
    uint32_t us = Relogio_Us(Relogio_Agora() - t0);
    return us ? us : 1;
}

/* a assinatura de um bloco para a dupla leitura: FNV-1a de 32 bits. Não o CRC32: cada setor do PADRAO.BIN termina com o
 * CRC32 dele mesmo, e o CRC de "dado + CRC do dado" é sempre a mesma constante (a 1ª rodada deu 3C906EA2 em todas as
 * zonas): a comparação ficaria cega justamente no disco de teste */
static uint32_t Assinatura(const void *dados, uint32_t n)
{
    const uint8_t *p = (const uint8_t *)dados;
    uint32_t h = 2166136261u;
    for (uint32_t i = 0; i < n; i++) {
        h ^= p[i];
        h *= 16777619u;
    }
    return h;
}

/* o disco de teste: cada setor do PADRAO.BIN = "PADR", o índice do setor dentro do arquivo (o gerador não sabe o LBA
 * onde o arquivo cai; o índice = o LBA lido menos o início do arquivo pega igual um setor trocado), dados pseudoaleatórios
 * e o CRC32 dos 2044 primeiros bytes (tools/bancada/padrao.py) */
static int SetorPadraoCerto(const uint8_t *s, uint32_t indice)
{
    uint32_t l = (uint32_t)s[4] | ((uint32_t)s[5] << 8) | ((uint32_t)s[6] << 16) | ((uint32_t)s[7] << 24);
    uint32_t c = (uint32_t)s[2044] | ((uint32_t)s[2045] << 8) | ((uint32_t)s[2046] << 16) | ((uint32_t)s[2047] << 24);
    return memcmp(s, "PADR", 4) == 0 && l == indice && Crc32(0, s, 2044) == c;
}

static const char *NomeZona(int z) { return z == 0 ? "interna" : (z == 1 ? "media" : "externa"); }

/* ------------------------------------------------------------------ BC26: o leitor mais fundo */

/* lê n setores e mede a chegada de cada um (o CdReadSync devolve quantos faltam: cada vez que o número cai, chegou setor).
 * O 1º intervalo inclui a busca e a troca de velocidade e fica à parte (us_primeiro). Um intervalo acima do dobro do normal
 * (1x: 75 setores/s = 13,3 ms; 2x: 6,7 ms) quer dizer que o leitor perdeu o setor e releu. */
static void CdLerFundo(uint32_t lba, int n, int dupla, LeituraFundo *f)
{
    CdlLOC loc;
    CdIntToPos((int)lba, &loc);
    const uint32_t normal = dupla ? 6667u : 13333u;
    memset(f, 0, sizeof *f);
    uint32_t t0 = Relogio_Agora();
    if (!CdControl(CdlSetloc, &loc, 0) || !CdRead(n, s_cd, dupla ? CdlModeSpeed : 0)) {
        f->erro = 1;
        return;
    }
    int resta = n, r, primeiro = 1;
    uint32_t t_ant = t0, t_prim = t0;
    for (;;) {
        r = CdReadSync(1, 0);
        uint32_t agora = Relogio_Agora();
        if (r >= 0 && r < resta) {
            if (primeiro) {
                f->us_primeiro = Relogio_Us(agora - t0);
                t_prim = agora;
                primeiro = 0;
            } else {
                uint32_t d = Relogio_Us(agora - t_ant) / (uint32_t)(resta - r);
                if (d > f->us_pior) f->us_pior = d;
                if (d > 2u * normal) f->releituras += resta - r;
            }
            t_ant = agora;
            resta = r;
        }
        if (r <= 0) break;
        if (Relogio_Us(agora - t0) > 15000000u) {
            CdControlB(CdlPause, 0, 0);
            f->erro = 2;
            return;
        }
    }
    if (r < 0) {
        f->erro = 3;
        return;
    }
    uint32_t us = Relogio_Us(t_ant - t_prim);
    f->us_medio = n > 1 ? us / (uint32_t)(n - 1) : 0;
    f->kb_s = us ?(uint32_t)((uint64_t)(n - 1) * 2048u * 1000u / us) : 0; /* KB/s com K = 1000 bytes / 1,024 */
}

/* o comando de teste do leitor (19h). SÓ as subfunções que leem (psx-spx, "CDROM Test Commands"): 04h começa a contar o
 * SCEx (e liga o motor), 05h para e devolve os contadores, 20h devolve a data e a versão do controlador. As outras ajustam o
 * servo, o ganho e os registradores do decodificador: nunca são mandadas (a auditoria de segurança confere esta lista). */
static int CdTeste(uint8_t sub, uint8_t *res)
{
    if (sub != 0x04 && sub != 0x05 && sub != 0x20 && sub != 0x22) return 0; /* CdTeste_Permitido: 04h, 05h, 20h, 22h (a região, BC32) */
    /* o CdCommand já espera a resposta (com o prazo do SDK); o CdSync(1) só consulta, sem esperar, se ela foi erro */
    return CdCommand(CdlTest, &sub, 1, res) && CdSync(1, 0) != CdlDiskError;
}

static int s_fd_passo, s_fd_q, s_fd_sub;
__attribute__((unused)) static uint32_t s_orig_lba[3];
static uint8_t s_pvd_bancada[96]; /* o começo do PVD do disco da bancada: para reconhecer o disco quando ele volta (BC28) */

/* os passos do BC26 e do BC28 (um por quadro); 1 = acabou */
static int Leitor_Fundo(uint32_t novos)
{
    MedidasPs1 *m = &g_M;
    uint8_t res[32]; /* o SDK copia até 32 bytes de resposta (MAX_RESULT_SIZE); o 19h,22h devolve um texto */
    switch (s_fd_passo) {
    case 0: /* a versão do controlador do leitor; o PVD do disco da bancada guardado (BC28) */
        {
            int erro = 0;
            if (CdLer(16, 1, &erro)) memcpy(s_pvd_bancada, s_cd, sizeof s_pvd_bancada);
        }
        memset(res, 0, sizeof res);
        if (CdTeste(0x20, res)) memcpy(m->cd_versao, res, 4);
        Bancada_Log("PS1ENGINE:BANCADA LEITORFUNDO controlador 19h,20h: %02X/%02X/%02X versao %02X", m->cd_versao[0], m->cd_versao[1], m->cd_versao[2],
                    m->cd_versao[3]);
        /* BC32 (B): a região do controlador do leitor pelo 19h,22h (psx-spx: um texto como "for U/C", "for Europe", "for Japan") */
        memset(res, 0, sizeof res);
        m->cd_regiao_leitor[0] = 0;
        if (CdTeste(0x22, res)) {
            int n = 0;
            for (int i = 0; i < (int)sizeof m->cd_regiao_leitor - 1 && i < (int)sizeof res; i++)
                if (res[i] >= 32 && res[i] < 127) m->cd_regiao_leitor[n++] = (char)res[i];
            m->cd_regiao_leitor[n] = 0;
        }
        Bancada_Log("PS1ENGINE:BANCADA LEITORFUNDO regiao do leitor 19h,22h: '%s'", m->cd_regiao_leitor[0] ? m->cd_regiao_leitor : "(sem resposta)");
        /* DT-483: a 2ª resposta do GetID (o INT2), que o SDK agora guarda: o status, o aceito (bit 7 do 2º byte), o tipo e
         * a região "SCEx" nos bytes 4 a 7 (psx-spx, "CDROM Controller Command Summary", GetID) */
        {
            uint8_t *g = m->cd_getid;
            for (int i = 0; i < 8; i++) g[i] = 0;
            int ng = CdControlB(CdlGetID, 0, res) ? CdLastResponse(CdlComplete, g) : 0;
            m->cd_getid_n = ng;
            char rg[5] = { 0 };
            for (int i = 0; i < 4; i++) rg[i] = (g[4 + i] >= 32 && g[4 + i] < 127) ? (char)g[4 + i] : '.';
            Bancada_Log("PS1ENGINE:BANCADA LEITORFUNDO getid int2 %d bytes: %02X %02X %02X %02X %02X %02X %02X %02X '%s' recusado=%d", ng, g[0], g[1], g[2],
                        g[3], g[4], g[5], g[6], g[7], rg,
                        (g[1] >> 7) & 1);
        }
        s_fd_q = 0;
        s_fd_passo = 1;
        return 0;
    case 1: /* 1x e 2x nas 3 zonas: um bloco por quadro */
        if (s_fd_q < 6) {
            int z = s_fd_q / 2, dupla = s_fd_q % 2;
            Sonda_Msg("Leitor (fundo): zona %s em %s...", NomeZona(z), dupla ? "2x" : "1x");
            CdLerFundo(m->zona[z].lba, BLOCO_CD, dupla, &m->fundo[z][dupla]);
            Bancada_Log("PS1ENGINE:BANCADA LEITORFUNDO zona=%s %s primeiro=%u us medio=%u us pior=%u us releituras=%d taxa=%u KB/s erro=%d", NomeZona(z),
                        dupla ? "2x" : "1x", (unsigned)m->fundo[z][dupla].us_primeiro, (unsigned)m->fundo[z][dupla].us_medio, (unsigned)m->fundo[z][dupla].us_pior,
                        m->fundo[z][dupla].releituras, (unsigned)m->fundo[z][dupla].kb_s, m->fundo[z][dupla].erro);
            s_fd_q++;
            return 0;
        }
        s_fd_passo = 2;
        return 0;
    case 2: { /* as 6 buscas */
        Sonda_Msg("Leitor (fundo): 6 buscas medidas...");
        uint32_t d = m->zona[0].lba, me = m->zona[1].lba, f = m->zona[2].lba;
        CdBusca(d);
        m->busca_us[0] = CdBusca(f);
        m->busca_us[1] = CdBusca(d);
        m->busca_us[2] = CdBusca(me);
        m->busca_us[3] = CdBusca(f);
        CdBusca(d);
        m->busca_us[4] = CdBusca(d + 1000u);
        m->busca_us[5] = CdBusca(d);
        Bancada_Log("PS1ENGINE:BANCADA LEITORFUNDO buscas dentro>fora=%u fora>dentro=%u dentro>meio=%u meio>fora=%u curta+=%u curta-=%u us",
                    (unsigned)m->busca_us[0], (unsigned)m->busca_us[1], (unsigned)m->busca_us[2], (unsigned)m->busca_us[3], (unsigned)m->busca_us[4],
                    (unsigned)m->busca_us[5]);
        /* o SCEx: a cabeça no começo do disco (perto da entrada, onde o SCEx fica) e o 19h,04h */
        CdBusca(0);
        memset(res, 0, sizeof res);
        m->scex_medido = CdTeste(0x04, res) ? 1 : -1;
        s_fd_q = 0;
        s_fd_passo = 3;
        return 0;
    }
    case 3: /* 2 s contando (psx-spx: "espere 1 a 2 segundos") e o 19h,05h */
        Sonda_Msg("Leitor (fundo): lendo a marca de região (SCEx)...");
        if (m->scex_medido > 0 && ++s_fd_q < 120) return 0;
        if (m->scex_medido > 0) {
            memset(res, 0, sizeof res);
            if (CdTeste(0x05, res)) {
                m->scex_total = res[0];
                m->scex_ok = res[1];
            } else {
                m->scex_medido = -1;
            }
        }
        Bancada_Log("PS1ENGINE:BANCADA LEITORFUNDO scex %s total=%d certos=%d", m->scex_medido > 0 ? "lido" : "sem resposta", m->scex_total, m->scex_ok);
        /* o leitor de volta ao normal: um setor lido (o 19h,05h já parou a contagem) */
        {
            int erro = 0;
            CdLer(16, 1, &erro);
        }
        s_fd_passo = 4;
        return 0;
    case 4: { /* o veredito */
        int rel1 = 0, rel2 = 0, erros = 0, falhas_busca = 0, zona_pior = -1, rel_pior = 0;
        for (int z = 0; z < 3; z++) {
            rel1 += m->fundo[z][0].releituras;
            rel2 += m->fundo[z][1].releituras;
            erros += (m->fundo[z][0].erro != 0) + (m->fundo[z][1].erro != 0);
            int rz = m->fundo[z][0].releituras + m->fundo[z][1].releituras;
            if (rz > rel_pior) {
                rel_pior = rz;
                zona_pior = z;
            }
        }
        for (int i = 0; i < 6; i++) falhas_busca += m->busca_us[i] == 0;
        int pos = 0;
        m->cd_veredito_txt[0] = 0;
        if (erros || falhas_busca || m->cd_erros || m->padrao_errados) {
            m->cd_veredito = 3;
            bancada_texto_anexar(m->cd_veredito_txt, sizeof m->cd_veredito_txt, &pos, "RUIM: %d leitura(s) com erro, %d busca(s) que falharam%s",
                                 erros + m->cd_erros, falhas_busca, m->padrao_errados ? ", dado errado no disco de teste" : "");
        } else if (rel1 + rel2) {
            m->cd_veredito = 2;
            bancada_texto_anexar(m->cd_veredito_txt, sizeof m->cd_veredito_txt, &pos, "ATENÇÃO: o leitor releu %d setor(es) em 1x e %d em 2x (pior: zona %s)%s",
                                 rel1, rel2, zona_pior >= 0 ? NomeZona(zona_pior) : "-",
                                 rel2 > rel1 ? "; mais em 2x: laser ou motor no limite" : "");
        } else {
            m->cd_veredito = 1;
            bancada_texto_anexar(m->cd_veredito_txt, sizeof m->cd_veredito_txt, &pos, "BOM: leu as 3 zonas em 1x e 2x sem reler, e as 6 buscas responderam");
        }
        m->fundo_medido = 1;
        Bancada_Log("PS1ENGINE:BANCADA LEITORFUNDO veredito %s", m->cd_veredito_txt);
        s_fd_q = 0;
        s_fd_passo = 5;
        return 0;
    }
    /* ---- BC28: o mesmo num jogo ORIGINAL (o laser no limite lê o prensado e falha no CD-R). A troca é pela tampa, como na
     * sonda da tampa; nada é gravado no original. No fim o disco da bancada volta (as sondas seguintes leem dele) */
    case 5:
#ifdef BANCADA_TESTE
        (void)novos;
        m->orig_medido = 3;
        Bancada_Log("PS1ENGINE:BANCADA ORIGINAL pulado: o emulador nao troca o disco pela tampa (fica para o console, DT-466)");
        s_fd_passo = 0;
        return 1;
#else
        Sonda_Msg("Original contra CD-R: ABRA a tampa e ponha um jogo ORIGINAL de PS1.\nTRIÂNGULO pula esta parte.   (%d s)", 60 - s_fd_q / 60);
        if ((novos & BT_TRIANGULO) || ++s_fd_q > 3600) {
            m->orig_medido = 3;
            Bancada_Log("PS1ENGINE:BANCADA ORIGINAL pulado pelo tecnico");
            s_fd_passo = 0;
            return 1;
        }
        if (s_fd_q % 10 == 0) {
            int e = CdEstado();
            if (e >= 0 && (e & 0x10)) {
                s_fd_q = 0;
                s_fd_passo = 6;
            }
        }
        return 0;
    case 6: /* a tampa aberta: esperando fechar com o original */
        Sonda_Msg("Ponha o jogo ORIGINAL e FECHE a tampa.   (%d s)", 60 - s_fd_q / 60);
        if (++s_fd_q % 10 == 0) {
            int e = CdEstado();
            if (e >= 0 && !(e & 0x10)) {
                s_fd_q = 0;
                s_fd_passo = 7;
                return 0;
            }
        }
        if (s_fd_q > 3600) {
            m->orig_medido = 2;
            s_fd_q = 0;
            s_fd_sub = 0;
            s_fd_passo = 10;
        }
        return 0;
    case 7: { /* o original lido: o tamanho pelo PVD e as zonas (a mesma regra do disco da bancada) */
        Sonda_Msg("Lendo o jogo original...   (%d s)", 20 - s_fd_q / 60);
        int erro = 0;
        if (++s_fd_q % 30 == 0 && CdLer(16, 1, &erro)) {
            const uint8_t *p = (const uint8_t *)s_cd;
            if (memcmp(p + 1, "CD001", 5) == 0 && memcmp(p, s_pvd_bancada, sizeof s_pvd_bancada) == 0) {
                m->orig_medido = 3; /* o mesmo disco da bancada: não houve troca */
                Bancada_Log("PS1ENGINE:BANCADA ORIGINAL nao trocado: o disco no leitor e o da bancada");
                s_fd_passo = 0;
                return 1;
            }
            if (memcmp(p + 1, "CD001", 5) == 0) {
                m->orig_setores = (uint32_t)p[80] | ((uint32_t)p[81] << 8) | ((uint32_t)p[82] << 16) | ((uint32_t)p[83] << 24);
                uint32_t tam = m->orig_setores >= 256u ? m->orig_setores : 1024u;
                s_orig_lba[0] = tam >= 8192u ? 1000u : tam / 8u;
                s_orig_lba[1] = tam / 2u;
                s_orig_lba[2] = tam >= 8192u ? tam - 2500u : tam - BLOCO_CD - tam / 16u;
                s_fd_q = 0;
                s_fd_passo = 8;
                return 0;
            }
        }
        if (s_fd_q > 1200) {
            m->orig_medido = 2;
            Bancada_Log("PS1ENGINE:BANCADA ORIGINAL o leitor nao leu o original em 20 s");
            s_fd_q = 0;
            s_fd_sub = 0;
            s_fd_passo = 10;
        }
        return 0;
    }
    case 8: /* o original em 1x e 2x nas 3 zonas */
        if (s_fd_q < 6) {
            int z = s_fd_q / 2, dupla = s_fd_q % 2;
            Sonda_Msg("Original: zona %s em %s...", NomeZona(z), dupla ? "2x" : "1x");
            CdLerFundo(s_orig_lba[z], BLOCO_CD, dupla, &m->fundo_orig[z][dupla]);
            Bancada_Log("PS1ENGINE:BANCADA ORIGINAL zona=%s %s medio=%u us pior=%u us releituras=%d erro=%d", NomeZona(z), dupla ? "2x" : "1x",
                        (unsigned)m->fundo_orig[z][dupla].us_medio, (unsigned)m->fundo_orig[z][dupla].us_pior, m->fundo_orig[z][dupla].releituras,
                        m->fundo_orig[z][dupla].erro);
            s_fd_q++;
            return 0;
        }
        CdBusca(0);
        memset(res, 0, sizeof res);
        m->orig_scex_medido = CdTeste(0x04, res) ? 1 : -1;
        s_fd_q = 0;
        s_fd_passo = 9;
        return 0;
    case 9: /* o SCEx do original */
        Sonda_Msg("Original: lendo a marca de região (SCEx)...");
        if (m->orig_scex_medido > 0 && ++s_fd_q < 120) return 0;
        if (m->orig_scex_medido > 0) {
            memset(res, 0, sizeof res);
            if (CdTeste(0x05, res)) {
                m->orig_scex_total = res[0];
                m->orig_scex_ok = res[1];
            } else {
                m->orig_scex_medido = -1;
            }
        }
        m->orig_medido = 1;
        Bancada_Log("PS1ENGINE:BANCADA ORIGINAL scex total=%d certos=%d (no CD-R: %d e %d)", m->orig_scex_total, m->orig_scex_ok, m->scex_total, m->scex_ok);
        s_fd_q = 0;
        s_fd_sub = 0;
        s_fd_passo = 10;
        return 0;
    case 10: /* o disco da bancada de volta: abrir, trocar, fechar, e o PVD igual ao do começo */
        if (s_fd_sub == 0) {
            Sonda_Msg("Agora ABRA a tampa e ponha de volta o disco da BANCADA.   (%d s)", 120 - s_fd_q / 60);
            if (++s_fd_q % 10 == 0) {
                int e = CdEstado();
                if (e >= 0 && (e & 0x10)) s_fd_sub = 1;
            }
        } else if (s_fd_sub == 1) {
            Sonda_Msg("Ponha o disco da BANCADA e FECHE a tampa.   (%d s)", 120 - s_fd_q / 60);
            if (++s_fd_q % 10 == 0) {
                int e = CdEstado();
                if (e >= 0 && !(e & 0x10)) s_fd_sub = 2;
            }
        } else {
            Sonda_Msg("Lendo o disco da bancada...   (%d s)", 120 - s_fd_q / 60);
            int erro = 0;
            if (++s_fd_q % 30 == 0 && CdLer(16, 1, &erro) && memcmp(s_cd, s_pvd_bancada, sizeof s_pvd_bancada) == 0) {
                m->orig_volta = 1;
                Bancada_Log("PS1ENGINE:BANCADA ORIGINAL o disco da bancada voltou");
                s_fd_passo = 0;
                return 1;
            }
        }
        if (s_fd_q > 7200) {
            Bancada_Log("PS1ENGINE:BANCADA ORIGINAL o disco da bancada NAO voltou em 2 min: as sondas seguintes que leem o disco podem falhar");
            s_fd_passo = 0;
            return 1;
        }
        return 0;
#endif
    }
    s_fd_passo = 0;
    return 1;
}

/* ---- BC29: o leitor quente. Lê o disco sem parar (como num jogo: blocos nas 3 zonas) por DERIVA_MIN minutos e refaz as 6
 * leituras do teste fundo; o relatório compara frio e quente (o laser fraco piora quente). No gate, 20 s */
#ifdef BANCADA_TESTE
#define DERIVA_US 20000000u
#else
#define DERIVA_US (15u * 60u * 1000000u)
#endif
static int s_dv_passo, s_dv_k;
static uint32_t s_dv_t0;

int Sonda_Deriva(void)
{
    MedidasPs1 *m = &g_M;
    int erro = 0;
    switch (s_dv_passo) {
    case 0:
        if (!m->fundo_medido) {
            Bancada_Log("PS1ENGINE:BANCADA DERIVA nao medida: o teste fundo do leitor (frio) nao rodou nesta sessao");
            return 1;
        }
        s_dv_t0 = Relogio_Agora();
        s_dv_k = 0;
        s_dv_passo = 1;
        return 0;
    case 1: { /* lendo sem parar: 16 setores por quadro, rodando pelas 3 zonas */
        uint32_t us = Relogio_Us(Relogio_Agora() - s_dv_t0);
        uint32_t falta = us < DERIVA_US ? (DERIVA_US - us) / 1000000u : 0;
        Sonda_Msg("Leitor quente: lendo o disco sem parar para esquentar o laser.\nFaltam %u min %02u s. (SELECT cancela e salva)", (unsigned)(falta / 60u),
                  (unsigned)(falta % 60u));
        CdLer(m->zona[s_dv_k % 3].lba + (uint32_t)(s_dv_k / 3 % 8) * 16u, 16, &erro);
        s_dv_k++;
        if (us < DERIVA_US) return 0;
        m->deriva_min = (int)(us / 60000000u);
        s_dv_k = 0;
        s_dv_passo = 2;
        return 0;
    }
    case 2: /* as 6 leituras de novo, quente */
        if (s_dv_k < 6) {
            int z = s_dv_k / 2, dupla = s_dv_k % 2;
            Sonda_Msg("Leitor quente: zona %s em %s...", NomeZona(z), dupla ? "2x" : "1x");
            CdLerFundo(m->zona[z].lba, BLOCO_CD, dupla, &m->fundo_quente[z][dupla]);
            Bancada_Log("PS1ENGINE:BANCADA DERIVA zona=%s %s quente: medio=%u us pior=%u us releituras=%d (frio: %u us, %u us, %d)", NomeZona(z), dupla ? "2x" : "1x",
                        (unsigned)m->fundo_quente[z][dupla].us_medio, (unsigned)m->fundo_quente[z][dupla].us_pior, m->fundo_quente[z][dupla].releituras,
                        (unsigned)m->fundo[z][dupla].us_medio, (unsigned)m->fundo[z][dupla].us_pior, m->fundo[z][dupla].releituras);
            s_dv_k++;
            return 0;
        }
        {
            int frio = 0, quente = 0;
            for (int z = 0; z < 3; z++)
                for (int v = 0; v < 2; v++) {
                    frio += m->fundo[z][v].releituras;
                    quente += m->fundo_quente[z][v].releituras;
                }
            m->deriva_medida = 1;
            Bancada_Log("PS1ENGINE:BANCADA DERIVA %d min lendo: relidos frio=%d quente=%d%s", m->deriva_min, frio, quente,
                        quente > frio ? " (piorou quente: o laser perde forca ao esquentar)" : "");
        }
        s_dv_passo = 0;
        return 1;
    }
    s_dv_passo = 0;
    return 1;
}

int Sonda_Leitor(int modo, uint32_t novos)
{
    /* as 3 zonas e os 128 setores do disco de teste em todos os modos (BC9); o teste fundo (BC26) só fora do Rápido */
    MedidasPs1 *m = &g_M;
    int erro = 0;
    switch (s_cd_passo) {
    case 0: { /* o disco: o tempo do CdlInit até a identificação (CdlGetID) */
        if (s_cd_sem_disco_espera) {
            Sonda_Msg("Sem disco no leitor (ou a tampa está aberta).\nColoque um disco qualquer e aperte X.  CÍRCULO = pular o leitor.");
#ifdef BANCADA_TESTE
            novos |= BT_CIRCULO;
#endif
            if (novos & BT_CIRCULO) {
                s_cd_sem_disco_espera = 0;
                m->cd_sem_disco = 1;
                Bancada_Log("PS1ENGINE:BANCADA LEITOR SEM_DISCO o tecnico pulou (nao medido)");
                return 1;
            }
            if (novos & BT_X) {
                s_cd_sem_disco_espera = 0;
                Sonda_Msg("Leitor: iniciando e identificando o disco...");
            }
            return 0;
        }
        Sonda_Msg("Leitor: iniciando e identificando o disco...");
        uint8_t res[32]; /* o SDK copia até 32 bytes de resposta */
        uint32_t t0 = Relogio_Agora();
        CdControl(CdlInit, 0, 0);
        int ok = CdEspera(10000);
        ok = ok && CdControl(CdlGetID, 0, res) && CdEspera(10000);
        m->cd_us_pronto = Relogio_Us(Relogio_Agora() - t0);
        if (!ok) {
            s_cd_sem_disco_espera = 1; /* a pergunta fica na tela; o próximo CdlInit só no X */
            return 0;
        }
        /* o tamanho pelo PVD (setor 16) */
        m->cd_setores = 0;
        if (CdLer(16, 1, &erro)) {
            const uint8_t *p = (const uint8_t *)s_cd;
            if (memcmp(p + 1, "CD001", 5) == 0) m->cd_setores = (uint32_t)p[80] | ((uint32_t)p[81] << 8) | ((uint32_t)p[82] << 16) | ((uint32_t)p[83] << 24);
        }
        /* o disco de teste */
        CdlFILE f;
        if (CdSearchFile(&f, "\\PADRAO.BIN;1")) {
            m->cd_padrao = 1;
            m->padrao_lba = (uint32_t)CdPosToInt(&f.pos);
            m->padrao_setores = (uint32_t)f.size / 2048u;
        }
        uint32_t tam = m->cd_setores >= 256u ? m->cd_setores : 1024u;
        m->zona[0].lba = tam >= 8192u ? 1000u : tam / 8u;
        m->zona[1].lba = tam / 2u;
        m->zona[2].lba = tam >= 8192u ? tam - 2500u : tam - BLOCO_CD - tam / 16u;
        for (int z = 0; z < 3; z++) m->zona[z].setores = BLOCO_CD;
        s_cd_passo = 1;
        return 0;
    }
    case 1: /* a busca longa ida e volta; o leitor emulado (ODE: XStation, PSIO) responde quase na hora */
        Sonda_Msg("Leitor: busca longa (começo ao fim e volta)...");
        CdBusca(m->zona[0].lba);
        m->cd_us_busca_ida = CdBusca(m->zona[2].lba);
        m->cd_us_busca_volta = CdBusca(m->zona[0].lba);
        Bancada_Log("PS1ENGINE:BANCADA LEITOR setores=%u padrao=%d pronto=%u ms busca_ida=%u us busca_volta=%u us", (unsigned)m->cd_setores, m->cd_padrao,
                    (unsigned)(m->cd_us_pronto / 1000u), (unsigned)m->cd_us_busca_ida, (unsigned)m->cd_us_busca_volta);
        if (m->cd_setores && m->cd_us_busca_ida && m->cd_us_busca_ida + m->cd_us_busca_volta < 2000u) {
            m->cd_medido = -1;
            snprintf(m->cd_aviso, sizeof m->cd_aviso, "a busca de ponta a ponta levou %u us: o leitor óptico não está sendo usado (ODE)",
                     (unsigned)(m->cd_us_busca_ida + m->cd_us_busca_volta));
            Bancada_Log("PS1ENGINE:BANCADA MODOJOGO leitor emulado: sonda do leitor desligada");
            s_cd_passo = 0;
            return 1;
        }
        s_cd_zona = 0;
        s_cd_passo = 2;
        return 0;
    case 2: /* a 1ª passada nas 3 zonas */
        if (s_cd_zona < 3) {
            ZonaPs1 *z = &m->zona[s_cd_zona];
            Sonda_Msg("Leitor: zona %s...", NomeZona(s_cd_zona));
            z->us1 = CdLer(z->lba, z->setores, &z->erro1);
            z->crc1 = z->us1 ? Assinatura(s_cd, (uint32_t)z->setores * 2048u) : 0;
            z->medida = z->us1 != 0;
            if (z->erro1) m->cd_erros++;
            /* dentro do disco de teste, o 1º e o último setor do bloco conferidos contra o padrão (o bloco veio do lugar certo) */
            const char *conteudo = "-";
            if (m->cd_padrao && z->medida && z->lba >= m->padrao_lba && z->lba + (uint32_t)z->setores <= m->padrao_lba + m->padrao_setores) {
                const uint8_t *b = (const uint8_t *)s_cd;
                int certo = SetorPadraoCerto(b, z->lba - m->padrao_lba) &&
                            SetorPadraoCerto(b + ((uint32_t)z->setores - 1u) * 2048u, z->lba + (uint32_t)z->setores - 1u - m->padrao_lba);
                conteudo = certo ? "certo" : "ERRADO";
                m->padrao_conferidos += 2;
                if (!certo) {
                    if (!m->padrao_errados) m->padrao_primeiro_errado = z->lba;
                    m->padrao_errados++;
                }
            }
            Bancada_Log("PS1ENGINE:BANCADA LEITOR zona=%s passada=1 lba=%u tempo=%u us erro=%d assinatura=%08X conteudo=%s", NomeZona(s_cd_zona), (unsigned)z->lba,
                        (unsigned)z->us1, z->erro1, (unsigned)z->crc1, conteudo);
            s_cd_zona++;
            return 0;
        }
        s_cd_zona = 0; /* a dupla leitura nas três zonas em todos os modos (BC9) */
        s_cd_passo = 3;
        return 0;
    case 3: /* a dupla leitura (com uma leitura longe antes, para tirar o bloco do buffer do leitor) */
        if (s_cd_zona < 3) {
            ZonaPs1 *z = &m->zona[s_cd_zona];
            Sonda_Msg("Leitor: dupla leitura com CRC na zona %s...", NomeZona(s_cd_zona));
            CdLer(m->zona[s_cd_zona == 0 ? 2 : 0].lba, 1, &erro);
            z->us2 = CdLer(z->lba, z->setores, &z->erro2);
            z->crc2 = z->us2 ? Assinatura(s_cd, (uint32_t)z->setores * 2048u) : 0;
            z->dupla = z->us2 && z->us1;
            if (z->dupla) {
                m->cd_relidos++;
                if (z->crc1 != z->crc2) m->cd_divergentes++;
            }
            if (z->erro2) m->cd_erros++;
            Bancada_Log("PS1ENGINE:BANCADA LEITOR zona=%s passada=2 tempo=%u us erro=%d assinatura=%08X", NomeZona(s_cd_zona), (unsigned)z->us2, z->erro2,
                        (unsigned)z->crc2);
            s_cd_zona++;
            return 0;
        }
        s_cd_q = 0;
        s_cd_passo = 4;
        return 0;
    case 4: /* o disco de teste: setores espalhados do PADRAO.BIN conferidos (o "dado errado" de verdade) */
        if (m->cd_padrao && m->padrao_setores > 0) {
            int amostras = 128; /* os mesmos 128 setores do disco de teste em todos os modos (BC9) */
            for (int k = 0; k < 4 && s_cd_q < amostras; k++, s_cd_q++) {
                uint32_t lba = m->padrao_lba + (uint32_t)(((uint64_t)m->padrao_setores - 1u) * (uint64_t)s_cd_q / (uint64_t)(amostras - 1));
                if (!CdLer(lba, 1, &erro)) {
                    m->cd_erros++;
                    continue;
                }
                m->padrao_conferidos++;
                if (!SetorPadraoCerto((const uint8_t *)s_cd, lba - m->padrao_lba)) {
                    if (!m->padrao_errados) m->padrao_primeiro_errado = lba;
                    m->padrao_errados++;
                }
            }
            if (s_cd_q < amostras) {
                Sonda_Msg("Leitor: conferindo o disco de teste, setor %d de %d...", s_cd_q, amostras);
                return 0;
            }
            Bancada_Log("PS1ENGINE:BANCADA PADRAO %d setores do disco de teste conferidos, %d errado(s)", m->padrao_conferidos, m->padrao_errados);
        }
        m->cd_medido = 1;
        Bancada_Log("PS1ENGINE:BANCADA LEITOR %s dupla leitura em %d bloco(s): %d divergente(s); %d leitura(s) com erro",
                    m->cd_divergentes || m->cd_erros || m->padrao_errados ? "AVISO" : "OK", m->cd_relidos, m->cd_divergentes, m->cd_erros);
        if (modo != MODO_RAPIDO) { /* BC26: o teste fundo só no Geral (e no Escolher) */
            s_fd_passo = 0;
            s_cd_passo = 5;
            return 0;
        }
        s_cd_passo = 0;
        return 1;
    case 5:
        if (!Leitor_Fundo(novos)) return 0;
        s_cd_passo = 0;
        return 1;
    }
    s_cd_passo = 0;
    return 1;
}

/* ------------------------------------------------------------------ relógio e região: VSyncs por segundo */

int Sonda_Relogio(int modo)
{
    (void)modo;
    MedidasPs1 *m = &g_M;
    /* 60 VSyncs contados pelo contador do SDK (VSync(-1), sem esperar), com o root counter 2 lido sem parar no meio (a
     * soma das voltas de 16 bits nunca perde uma: cada leitura está a microssegundos da anterior). O relógio do vídeo e o da
     * CPU vêm de cristais diferentes: o resultado é a taxa de quadros medida pelo cristal da CPU. */
    uint32_t total = 0, prazo = 0;
    uint16_t ult = (uint16_t)T2_CONTA;
    int q0 = VSync(-1);
    while (VSync(-1) == q0 && ++prazo < 2000000u) ult = (uint16_t)T2_CONTA;
    int q1 = VSync(-1);
    ult = (uint16_t)T2_CONTA;
    uint32_t linhas0 = Relogio_Agora(); /* BC25c: o root counter 1 conta as linhas (o hblank) do GPU */
    prazo = 0;
    while (VSync(-1) - q1 < 60 && ++prazo < 60000000u) {
        uint16_t c = (uint16_t)T2_CONTA;
        total += (uint16_t)(c - ult);
        ult = c;
        Relogio_Agora();
    }
    uint32_t linhas = Relogio_Agora() - linhas0;
    if (VSync(-1) - q1 >= 60 && total) {
        /* VSyncs por segundo x 1000 = 60 x 4.233.600 x 1000 / tiques */
        m->vsync_hz_mil = (uint32_t)(((uint64_t)60u * 4233600u * 1000u) / total);
        m->relogio_medido = 1;
        /* BC25c (o teste "timers" dos ps1-tests, MIT, Jakub Czekański: num PS1 NTSC de verdade, 263 linhas por quadro):
         * as linhas por quadro x 100, contadas pelo hblank do GPU em 60 quadros */
        m->linhas_quadro_cem = linhas * 100u / 60u;
    }
    /* BC25c: o relógio de pixel do GPU contra o da CPU. O root counter 0 conta o relógio de pixel (a fonte 1, bits 8-9)
     * enquanto o root counter 2 conta 20.000 tiques de sysclk/8 (160.000 ciclos da CPU). O esperado, na largura de 320 da
     * bancada: o relógio do GPU / 8 (53.693.175 Hz no NTSC, 53.203.425 no PAL) sobre os 33.868.800 Hz da CPU (no registro
     * de referência dos ps1-tests, 1.000 ciclos da CPU dão 198 a 199 pixels no NTSC). Os dois cristais são independentes:
     * um GPU fora do cristal aparece aqui. O root counter 0 não é usado pela bancada e volta ao modo 0 no fim */
    T0_MODO = 0x0100u;
    uint16_t p0 = (uint16_t)T0_CONTA, t2u = (uint16_t)T2_CONTA;
    uint32_t pix = 0, t2 = 0;
    uint16_t pult = p0;
    prazo = 0;
    while (t2 < 20000u && ++prazo < 20000000u) {
        uint16_t c2 = (uint16_t)T2_CONTA, c0 = (uint16_t)T0_CONTA;
        t2 += (uint16_t)(c2 - t2u);
        t2u = c2;
        pix += (uint16_t)(c0 - pult);
        pult = c0;
    }
    T0_MODO = 0;
    if (t2 >= 20000u && pix) {
        uint64_t gpu = (GPUSTAT & (1u << 20)) ? 53203425u : 53693175u;
        uint32_t esperado = (uint32_t)((uint64_t)t2 * 8u * gpu / 8u / 33868800u);
        m->pixel_medido = 1;
        m->pixel_contados = pix;
        m->pixel_esperados = esperado;
    }
    Bancada_Log("PS1ENGINE:BANCADA RELOGIO %u,%03u VSyncs por segundo (sem entrelacar: NTSC ~59,83; PAL ~49,76); regiao da BIOS %c", (unsigned)(m->vsync_hz_mil / 1000u),
                (unsigned)(m->vsync_hz_mil % 1000u), m->bios_ok ? m->bios_regiao : '-');
    Bancada_Log("PS1ENGINE:BANCADA RELOGIOVIDEO %u,%02u linhas por quadro (NTSC 263, PAL 314); relogio de pixel: %u contados, %u esperados", (unsigned)(m->linhas_quadro_cem / 100u),
                (unsigned)(m->linhas_quadro_cem % 100u), (unsigned)m->pixel_contados, (unsigned)m->pixel_esperados);
    return 1;
}

/* ------------------------------------------------------------------ o som (SPU), DT-471
 * 1) A memória do SPU (512 KB): de SPU_INI a SPU_FIM, por DMA (SpuWrite e SpuRead do SDK), 64 KB de cada vez no buffer do
 *    leitor, com prazo de 2 s por transferência; um valor pelo endereço e o inverso. Fora: os 4 KB do começo (as áreas de
 *    captura que o SPU escreve sozinho), o bloco do bipe em 0x1010 (bancada_ps1.c) e o fim, onde o SpuInit do SDK põe o
 *    reverb (SPU_REVERB_ADDR = 0xfffe; o reverb fica desligado: SPU_CTRL = 0xc001).
 * 2) O tom guiado: a voz 22 toca o bloco do bipe (a onda quadrada de ~790 Hz que se repete) só na esquerda e depois só na
 *    direita, ~1 s cada; o técnico diz se ouviu só daquele lado. */
#define SPU_INI 0x1040u
#define SPU_FIM 0x7FFC0u
#define SPU_BLOCO 65536u
#define SPU_TOM_ADDR 0x1010u /* o bloco do bipe (bancada_ps1.c, BIPE_ADDR) */
#define SPU_TOM_VOZ 22
static int s_spu_passo, s_spu_quadros;

/* DT-481: o fim da transferência. O SpuIsTransferCompleted do SDK olha só o bit 10 do SPUSTAT ("ocupado"); no console ele
 * pode apagar entre os blocos de 16 palavras do DMA, com o canal 4 ainda andando: a bancada reescrevia o buffer no meio da
 * cópia e só o 1º bloco (64 bytes) chegava certo, que é o que o PSone do usuário mostrou (certo até 0x107F). Agora espera o
 * próprio DMA: o bit 24 do CHCR do canal 4 (psx-spx, "DMA Channels": 0 = parado/terminado) e depois o SPUSTAT livre. */
#define DMA4_CHCR (*(volatile uint32_t *)0x1F8010C8)
#define SPU_STATUS (*(volatile uint16_t *)0x1F801DAE)
static int SpuEsperar(void)
{
    uint32_t t0 = Relogio_Agora();
    while (DMA4_CHCR & 0x01000000u)
        if (Relogio_Us(Relogio_Agora() - t0) > 2000000u) return 0;
    while (SPU_STATUS & 0x0400u)
        if (Relogio_Us(Relogio_Agora() - t0) > 2000000u) return 0;
    return 1;
}

static uint32_t SpuValor(uint32_t endereco, uint32_t inv) { return (endereco ^ 0xA5C35A3Cu) ^ inv; }

static void SpuTestar(MedidasPs1 *m)
{
    m->spu_primeiro = 0xFFFFFFFFu;
    SpuSetTransferMode(SPU_TRANSFER_BY_DMA);
    for (int passada = 0; passada < 2; passada++) {
        uint32_t inv = passada ? 0xFFFFFFFFu : 0u;
        for (uint32_t a = SPU_INI; a < SPU_FIM; a += SPU_BLOCO) {
            uint32_t n = SPU_FIM - a < SPU_BLOCO ? SPU_FIM - a : SPU_BLOCO;
            for (uint32_t i = 0; i < n / 4u; i++) s_cd[i] = SpuValor(a + i * 4u, inv);
            SpuSetTransferStartAddr(a);
            SpuWrite(s_cd, n);
            if (!SpuEsperar()) {
                m->spu_resultado = -2;
                return;
            }
            for (uint32_t i = 0; i < n / 4u; i++) s_cd[i] = ~SpuValor(a + i * 4u, inv); /* o que não for lido fica errado */
            SpuSetTransferStartAddr(a);
            SpuRead(s_cd, n);
            if (!SpuEsperar()) {
                m->spu_resultado = -2;
                return;
            }
            for (uint32_t i = 0; i < n / 4u; i++) {
                if (s_cd[i] != SpuValor(a + i * 4u, inv)) {
                    if (m->spu_primeiro == 0xFFFFFFFFu) m->spu_primeiro = a + i * 4u;
                    /* DT-481: as 4 primeiras palavras erradas (a lida e a esperada), para ver o padrão no console */
                    if (m->spu_amostras < 4) {
                        m->spu_lida[m->spu_amostras] = s_cd[i];
                        m->spu_esperada[m->spu_amostras] = SpuValor(a + i * 4u, inv);
                        m->spu_amostras++;
                    }
                    m->spu_erros++;
                }
            }
        }
    }
    m->spu_kb = (SPU_FIM - SPU_INI) / 1024u;
    /* DT-481 (o PSone do usuário, 14/11): 260.016 palavras erradas, quase todas, a partir de 0x1080, mas o tom tocou certo
     * dos dois lados a partir da mesma memória. Uma RAM de som toda errada não tocaria nada: é a leitura por DMA da bancada
     * que não funciona no console (no DuckStation funciona). Com mais de 90% errado o resultado é "não confiável" (5) e não
     * vira sintoma do laudo; abaixo disso segue como erro. */
    uint32_t palavras = 2u * ((SPU_FIM - SPU_INI) / 4u);
    m->spu_resultado = (m->spu_erros > palavras / 10u * 9u) ? 5 : 1;
}

static void SpuTom(int esquerda)
{
    SpuSetVoiceStartAddr(SPU_TOM_VOZ, SPU_TOM_ADDR);
    SpuSetVoiceVolume(SPU_TOM_VOZ, esquerda ? 0x3000 : 0, esquerda ? 0 : 0x3000);
    SpuSetVoicePitch(SPU_TOM_VOZ, 0x0800);
    SpuSetVoiceADSR(SPU_TOM_VOZ, 0, 0, 0, 8, 15);
    SpuSetKey(1, 1u << SPU_TOM_VOZ);
    s_spu_quadros = 60;
}

/* chamada em todo quadro pelo laço principal (bancada_ps1.c): o tom dura ~1 s mesmo se a sessão for cancelada com o
 * SELECT no meio dele (a revisão de 14/11: o bloco se repete e tocava até a sessão seguinte) */
void Sonda_SpuQuadro(void)
{
    if (s_spu_quadros > 0 && --s_spu_quadros == 0) SpuSetKey(0, 1u << SPU_TOM_VOZ);
}

int Sonda_Spu(int modo, uint32_t novos)
{
    (void)modo;
    MedidasPs1 *m = &g_M;
    switch (s_spu_passo) {
    case 0:
        Sonda_Msg("Som: testando a memória do SPU (512 KB)...");
        SpuTestar(m);
        Bancada_Log("PS1ENGINE:BANCADA SPU %s %u KB da memoria de som testados (0x%X a 0x%X), %u palavra(s) errada(s)",
                    m->spu_resultado == 5 ? "NAOCONFIAVEL" : m->spu_resultado != 1 ? "PRAZO" : (m->spu_erros ? "FAIL" : "OK"), (unsigned)m->spu_kb, SPU_INI,
                    SPU_FIM, (unsigned)m->spu_erros);
        s_spu_passo = 1;
        return 0;
    case 1:
    case 3:
        SpuTom(s_spu_passo == 1);
        s_spu_passo++;
        return 0;
    default: {
        int esq = s_spu_passo == 2;
        Sonda_Msg(esq ? "Som: um tom só no lado ESQUERDO.\nOuviu SÓ na esquerda? X sim  O não  TRIÂNGULO pular  QUADRADO repetir"
                      : "Som: um tom só no lado DIREITO.\nOuviu SÓ na direita? X sim  O não  TRIÂNGULO pular  QUADRADO repetir");
#ifdef BANCADA_TESTE
        novos |= BT_X;
#endif
        if (novos & BT_QUADRADO) {
            s_spu_passo--;
            return 0;
        }
        int r = (novos & BT_X) ? 1 : (novos & BT_CIRCULO) ? 2 : (novos & BT_TRIANGULO) ? 3 : 0;
        if (!r) return 0;
        if (esq) m->spu_esq = r;
        else m->spu_dir = r;
        s_spu_passo++;
        if (s_spu_passo < 5) return 0;
        SpuSetKey(0, 1u << SPU_TOM_VOZ);
        s_spu_quadros = 0;
        Bancada_Log("PS1ENGINE:BANCADA SOM tom esquerda=%s direita=%s", m->spu_esq == 1 ? "ouviu" : m->spu_esq == 2 ? "NAO" : "pulado",
                    m->spu_dir == 1 ? "ouviu" : m->spu_dir == 2 ? "NAO" : "pulado");
        s_spu_passo = 0;
        return 1;
    }
    }
}

/* ------------------------------------------------------------------ vídeo (guiado) */

int g_VideoTela;
static int s_vid;

int Sonda_Video(uint32_t novos)
{
    MedidasPs1 *m = &g_M;
#ifdef BANCADA_TESTE
    novos |= BT_X;
#endif
    if (s_vid == 0) {
        g_VideoTela = 1;
        Sonda_Msg("As 8 barras estão nítidas e nas cores certas?\nX = sim   CÍRCULO = não");
        if (novos & (BT_X | BT_CIRCULO)) {
            m->vid_barras = (novos & BT_X) ? 1 : 2;
            s_vid = 1;
        }
        return 0;
    }
    if (s_vid == 1) {
        g_VideoTela = 2;
        Sonda_Msg("A grade está reta, inteira e sem tremer?\nX = sim   CÍRCULO = não");
        if (!(novos & (BT_X | BT_CIRCULO))) return 0;
        m->vid_grade = (novos & BT_X) ? 1 : 2;
        s_vid = 2;
        return 0;
    }
    /* BC13: os padrões do 240p Test Suite, desenhados pela bancada (não o EXE dele): o PLUGE, a borda e a nitidez */
    if (s_vid == 2) {
        g_VideoTela = 3;
        Sonda_Msg("PLUGE: ajuste o brilho da TV até ver as faixas.\nAs 4 faixas escuras aparecem separadas do preto?  X = sim   CÍRCULO = não");
        if (!(novos & (BT_X | BT_CIRCULO))) return 0;
        m->vid_pluge = (novos & BT_X) ? 1 : 2;
        s_vid = 3;
        return 0;
    }
    if (s_vid == 3) {
        g_VideoTela = 4;
        Sonda_Msg("A moldura branca aparece inteira nos quatro lados?\nX = sim   CÍRCULO = não (a TV corta: overscan)");
        if (!(novos & (BT_X | BT_CIRCULO))) return 0;
        m->vid_borda = (novos & BT_X) ? 1 : 2;
        s_vid = 4;
        return 0;
    }
    g_VideoTela = 5;
    Sonda_Msg("As listras finas aparecem separadas, sem virar cinza?\nX = sim   CÍRCULO = não (cabo ou TV borrando)");
    if (!(novos & (BT_X | BT_CIRCULO))) return 0;
    m->vid_nitidez = (novos & BT_X) ? 1 : 2;
    m->vid_medido = 1;
    g_VideoTela = 0;
    s_vid = 0;
    Bancada_Log("PS1ENGINE:BANCADA VIDEO barras=%s grade=%s pluge=%s borda=%s nitidez=%s (respostas do tecnico)", m->vid_barras == 1 ? "certas" : "ERRADAS",
                m->vid_grade == 1 ? "certa" : "ERRADA", m->vid_pluge == 1 ? "certo" : "ERRADO", m->vid_borda == 1 ? "inteira" : "CORTADA",
                m->vid_nitidez == 1 ? "nitida" : "BORRADA");
    return 1;
}

/* ------------------------------------------------------------------ reiniciar e autotestes */

void Sondas_Reiniciar(void)
{
    s_ct_passo = s_ct_q = s_ct_pediu = 0;
    s_ram_ini = 0;
    s_vram_bloco = 0;
    s_cd_passo = s_cd_zona = s_cd_q = 0;
    s_cd_sem_disco_espera = 0;
    s_vid = 0;
    g_VideoTela = 0;
    if (s_spu_quadros) SpuSetKey(0, 1u << SPU_TOM_VOZ); /* uma sessão cancelada no meio do tom não deixa o som tocando */
    s_spu_passo = s_spu_quadros = 0;
    if (s_cda_passo) CdControlB(CdlPause, 0, 0); /* o áudio do CD cancelado no meio para de tocar */
    s_cda_passo = s_cda_i = s_cda_q = 0;
    s_mo_q = s_mo_dx = s_mo_dy = 0;
    s_tp_passo = s_tp_q = 0;
    s_fd_passo = s_fd_q = s_fd_sub = 0;
    s_dv_passo = s_dv_k = 0;
    s_mc_passo = s_mc_i = s_mc_b = 0;
    s_cru_setor = 0;
}

int Teste_Crc(char *msg, int max)
{
    uint32_t c = Crc32(0, "123456789", 9);
    int pos = 0;
    msg[0] = 0;
    bancada_texto_anexar(msg, max, &pos, "CRC32(\"123456789\") = %08X (esperado CBF43926)", (unsigned)c);
    return c == 0xCBF43926u;
}

int Teste_March(char *msg, int max)
{
    static uint32_t area[256];
    uint32_t p = 0;
    int e = MarchC(area, 256, &p);
    int pos = 0;
    msg[0] = 0;
    bancada_texto_anexar(msg, max, &pos, "March C- em 1 KB: %d erro(s)", e);
    return e == 0;
}
