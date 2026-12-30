/*
 * Bancada do PS2 (P77 Fases A e B): as sondas. Cada uma anda um passo por quadro (a tela segue viva e o CÍRCULO/SELECT
 * respondem entre os passos). Só medidas reais: o que não foi medido fica com o "medido" em 0 e sai "não medido".
 *
 * Fontes de comportamento (sem código copiado): o ps2sdk (libcdvd, libmc, libpad; AFL-2.0) e os comentários dele sobre o
 * sceCdMV ("RR MM mm TT" nos módulos novos, "MM mm TT" no CDVDMAN antigo); o ECMA-119 (o PVD do ISO9660 no setor 16, o
 * tamanho do volume no byte 80); o GS User's Manual (o CSR no 0x12001000, ID e revisão nos bits 16..31); o manual do
 * EE (o PRId do COP0 e o FCR0 da FPU).
 */
#include "bancada.h"
#include "controle.h"
#include "gs_leitor.h"
#include "leitor_iop.h"

#include <stdio.h>
#include <stdarg.h>
#include <string.h>
#include <malloc.h>
#include <stdlib.h>
#include <fcntl.h>
#include <unistd.h>
#include <kernel.h>
#include <sifrpc.h>
#include <loadfile.h>
#include <timer.h>
#include <libcdvd.h>
#include <libmc.h>
#include <libpad.h>
#include <dma.h>
#include <draw.h>
#include <gs_psm.h>
#include <graph.h>

BancadaMedidas g_Med;

/* ------------------------------------------------------------------ relógio, CRC e mensagem */

u32 Bancada_Ciclos(void) { return cpu_ticks(); }

u32 Bancada_Us(u32 ciclos)
{
    /* ciclos * 1000 / 294912 em 64 bits (até 14,5 s cabe com folga) */
    return (u32)(((u64)ciclos * 1000u) / BANCADA_CICLOS_POR_MS);
}

static u32 s_tab_crc[256];
u32 Bancada_Crc32(u32 crc, const void *dados, u32 n)
{
    if (!s_tab_crc[1]) {
        for (u32 i = 0; i < 256; i++) {
            u32 c = i;
            for (int k = 0; k < 8; k++) c = (c & 1u) ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            s_tab_crc[i] = c;
        }
    }
    const u8 *p = (const u8 *)dados;
    crc = ~crc;
    for (u32 i = 0; i < n; i++) crc = s_tab_crc[(crc ^ p[i]) & 0xFFu] ^ (crc >> 8);
    return ~crc;
}

static char s_msg[320];
const char *Sonda_Mensagem(void) { return s_msg; }
void Sonda_DefinirMensagem(const char *fmt, ...)
{
    va_list ap;
    va_start(ap, fmt);
    int pos = 0;
    s_msg[0] = 0;
    bancada_texto_anexarv(s_msg, sizeof s_msg, &pos, fmt, ap);
    va_end(ap);
}

/* ------------------------------------------------------------------ March C- */

/* ⇑(w0) ⇑(r0,w1) ⇑(r1,w0) ⇓(r0,w1) ⇓(r1,w0) ⇑(r0), com o fundo 0 / 0xFFFFFFFF e depois o endereço na própria palavra
 * (pega linhas de endereço trocadas ou presas). Devolve os erros; primeiro = o endereço da 1ª palavra com erro. */
int Bancada_MarchC(volatile u32 *p, u32 n, u32 *primeiro)
{
    int erros = 0;
    const u32 z = 0u, u = 0xFFFFFFFFu;
#define MARCA(i) do { if (!erros && primeiro) *primeiro = (u32)(p + (i)); erros++; } while (0)
    for (u32 i = 0; i < n; i++) p[i] = z;
    for (u32 i = 0; i < n; i++) { if (p[i] != z) MARCA(i); p[i] = u; }
    for (u32 i = 0; i < n; i++) { if (p[i] != u) MARCA(i); p[i] = z; }
    for (u32 i = n; i-- > 0;) { if (p[i] != z) MARCA(i); p[i] = u; }
    for (u32 i = n; i-- > 0;) { if (p[i] != u) MARCA(i); p[i] = z; }
    for (u32 i = 0; i < n; i++) if (p[i] != z) MARCA(i);
    for (u32 i = 0; i < n; i++) p[i] = (u32)(p + i) ^ 0x5A5A0000u;
    for (u32 i = 0; i < n; i++) if (p[i] != ((u32)(p + i) ^ 0x5A5A0000u)) MARCA(i);
#undef MARCA
    return erros;
}

/* ------------------------------------------------------------------ origem (Fase B2) */

void Bancada_Origem(const char *argv0)
{
    BancadaMedidas *m = &g_Med;
    snprintf(m->origem, sizeof m->origem, "%s", argv0 ? argv0 : "");
    const char *o = m->origem;
    if (strncmp(o, "mass", 4) == 0) m->origem_tipo = ORIGEM_PENDRIVE;
    else if (strncmp(o, "hdd", 3) == 0 || strncmp(o, "pfs", 3) == 0) m->origem_tipo = ORIGEM_HD;
    else if (strncmp(o, "smb", 3) == 0) m->origem_tipo = ORIGEM_REDE;
    else if (strncmp(o, "cdrom", 5) == 0) m->origem_tipo = ORIGEM_DISCO;
    else if (strncmp(o, "mc", 2) == 0) m->origem_tipo = ORIGEM_CARTAO;
    else if (strncmp(o, "host", 4) == 0) m->origem_tipo = ORIGEM_HOST;
    else m->origem_tipo = ORIGEM_DESCONHECIDA;
}

/* ------------------------------------------------------------------ identificação (Fase A) */

static int Imprimivel(const char *s, int n)
{
    if (!s[0]) return 0;
    for (int i = 0; i < n && s[i]; i++)
        if ((unsigned char)s[i] < 32 || (unsigned char)s[i] > 126) return 0;
    return 1;
}

/* ------------------------------------------------------------------ o relógio do Mechacon (BC7)
 * O relógio do PS2 fica no Mechacon e só guarda a hora com o console desligado enquanto a bateria dele tiver carga.
 * Aqui: lê (sceCdReadClock, só leitura), confere se a data é possível e se o segundo vira (o relógio anda). A perda da
 * hora com o console desligado é provada entre sessões (bancada_relatorio.c: o relógio antes da sessão anterior). */

static int BcdOk(int v) { return (v & 0x0F) <= 9 && ((v >> 4) & 0x0F) <= 9; }
static int BcdV(int v) { return (v >> 4) * 10 + (v & 0x0F); }

/* segundos desde 2000-01-01 00:00 da data dada (sem fuso: a hora crua do relógio) */
static u32 SegundosDesde2000(int a, int m, int d, int h, int mi, int s)
{
    static const int acum[12] = { 0, 31, 59, 90, 120, 151, 181, 212, 243, 273, 304, 334 };
    u32 dias = 0;
    for (int y = 2000; y < a; y++) dias += (y % 4 == 0 && (y % 100 != 0 || y % 400 == 0)) ? 366u : 365u;
    dias += (u32)acum[m - 1] + (u32)(d - 1);
    if (m > 2 && (a % 4 == 0 && (a % 100 != 0 || a % 400 == 0))) dias++;
    return dias * 86400u + (u32)(h * 3600 + mi * 60 + s);
}

/* ------------------------------------------------------------------ a temperatura do Mechacon (BC11, o PS2Temps)
 * A consulta que o PS2Temps faz (o comando vem da libxcdvd do PS2Ident, do SP193): o comando S 0x03 com o subcomando 0xEF.
 * A resposta: stat no byte 0 (0 = certo) e a temperatura em 1/128 de grau Celsius nos bytes 1 e 2.
 * É a ÚNICA chamada de comando S cru da bancada: a auditoria de segurança confere que só esta função a faz e que o
 * subcomando é o 0xEF (a consulta). Os Mechacon que não têm o sensor devolvem stat diferente de 0, e sai "não medida".
 * noinline: o desmontador da auditoria tem de achar a chamada dentro desta função, com este nome. */
__attribute__((noinline)) int Bancada_Temperatura(int *mili_c)
{
    static const u8 consulta[1] = { 0xEF };
    u8 r[16];
    memset(r, 0xFF, sizeof r);
    if (sceCdApplySCmd(0x03, consulta, sizeof consulta, r) != 1 || r[0] != 0) return 0;
    u32 t = (u32)r[1] * 256u + r[2];
    /* só uma temperatura possível de um console ligado (0 a 100 °C) é aceita: a ordem dos bytes e a escala vêm do
     * PS2Temps, sem manual no projeto (o baixo 11 da revisão final); fora disso, "não medida" */
    if (t > 100u * 128u) return 0;
    *mili_c = (int)(t * 1000u / 128u);
    return 1;
}

static void Relogio_Ident(BancadaMedidas *m)
{
    sceCdCLOCK c;
    memset(&c, 0, sizeof c);
    m->rtc_medido = 1;
    m->rtc_andando = -1;
    int r = sceCdReadClock(&c);
    m->rtc_lido = r == 1;
    m->rtc_stat = c.stat;
    if (!m->rtc_lido) {
        Bancada_Log("PS2ENGINE:BANCADA RELOGIO nao respondeu (sceCdReadClock=%d)", r);
        return;
    }
    int mes = c.month & 0x1F; /* o bit 7 do mês não é parte do número (o Data do relatório faz o mesmo) */
    /* com erro de comando ou de registrador no stat (4, 128), a hora não vale (M4) */
    m->rtc_valido = !(c.stat & 0x84) && BcdOk(c.year) && BcdOk(mes) && BcdOk(c.day) && BcdOk(c.hour) && BcdOk(c.minute) && BcdOk(c.second);
    if (m->rtc_valido) {
        m->rtc_ano = 2000 + BcdV(c.year);
        m->rtc_mes = BcdV(mes);
        m->rtc_dia = BcdV(c.day);
        m->rtc_hora = BcdV(c.hour);
        m->rtc_min = BcdV(c.minute);
        m->rtc_seg = BcdV(c.second);
        m->rtc_valido = m->rtc_mes >= 1 && m->rtc_mes <= 12 && m->rtc_dia >= 1 && m->rtc_dia <= 31 && m->rtc_hora < 24 && m->rtc_min < 60 && m->rtc_seg < 60;
    }
    if (m->rtc_valido)
        m->rtc_segundos = SegundosDesde2000(m->rtc_ano, m->rtc_mes, m->rtc_dia, m->rtc_hora, m->rtc_min, m->rtc_seg);
    /* anda? lê de 50 em 50 ms até o segundo virar, por até 2,5 s (um relógio certo vira em no máximo 1 s) */
    int seg0 = c.second;
    u32 t0 = Bancada_Ciclos();
    m->rtc_andando = 0;
    while (Bancada_Ciclos() - t0 < 2500u * BANCADA_CICLOS_POR_MS) {
        u32 a = Bancada_Ciclos();
        while (Bancada_Ciclos() - a < 50u * BANCADA_CICLOS_POR_MS) {
        }
        if (sceCdReadClock(&c) != 1) {
            m->rtc_andando = -1; /* a leitura falhou no meio: "não medido", e não "parado" (M5) */
            break;
        }
        if (c.second != seg0) {
            m->rtc_andando = 1;
            break;
        }
    }
    Bancada_Log("PS2ENGINE:BANCADA RELOGIO stat=%d data=%s %04d-%02d-%02d %02d:%02d:%02d (hora crua, Japao) %s", m->rtc_stat,
                m->rtc_valido ? "valida" : "IMPOSSIVEL", m->rtc_ano, m->rtc_mes, m->rtc_dia, m->rtc_hora, m->rtc_min, m->rtc_seg,
                m->rtc_andando == 1 ? "andando" : m->rtc_andando == 0 ? "PARADO (o segundo nao virou em 2,5 s)" : "nao medido (a leitura falhou no meio)");
}

void Sonda_Ident(void)
{
    BancadaMedidas *m = &g_Med;
    /* o ROMVER (a BIOS): "VVVVRTAAAAMMDD" (versão, região, tipo, data) */
    int fd = open("rom0:ROMVER", O_RDONLY);
    if (fd >= 0) {
        int n = (int)read(fd, m->romver, sizeof m->romver - 1);
        close(fd);
        if (n >= 14) {
            m->romver[14] = 0;
            m->romver_ok = Imprimivel(m->romver, 14);
        }
    }
    /* o Mechacon: o buffer começa com 0xFF; o CDVDMAN antigo escreve 3 bytes (MM mm TT) e deixa o 4º, o novo escreve 4
     * (RR MM mm TT) */
    u8 mv[4] = { 0xFF, 0xFF, 0xFF, 0xFF };
    u32 st = 0;
    /* os comandos S do Mechacon (sceCdMV, RI, RM, NVM, o relógio e a temperatura) bloqueiam o EE sem prazo: cada bloco
     * diz antes onde está, para uma trava no console ficar localizada na tela e no log (a revisão de 14/11, H7) */
    Bancada_PassoAgora("Identificação: a versão do Mechacon e o i.LINK (comandos ao leitor)...");
    if (sceCdMV(mv, &st) == 1) {
        m->mecha_ok = 1;
        if (mv[3] != 0xFF) {
            m->mecha_bytes = 4;
            m->mecha_regiao = mv[0];
            m->mecha_major = mv[1];
            m->mecha_minor = mv[2];
            m->mecha_tipo = mv[3];
        } else {
            m->mecha_bytes = 3;
            m->mecha_major = mv[0];
            m->mecha_minor = mv[1];
            m->mecha_tipo = mv[2];
            m->mecha_regiao = (int)(st & 0x7Fu);
        }
    }
    u32 r = 0;
    if (sceCdRI(m->ilink, &r) == 1 && r == 0) m->ilink_ok = 1;
    char modelo[32];
    memset(modelo, 0, sizeof modelo);
    r = 0;
    /* o sceCdRM só existe nos CDVDMAN novos (o ps2sdk: "SUPPORTED IN XCDVDMAN ONLY"): só a partir da BIOS 1.70 */
    int rom = m->romver_ok ? (m->romver[0] - '0') * 1000 + (m->romver[1] - '0') * 100 + (m->romver[2] - '0') * 10 + (m->romver[3] - '0') : 0;
    if (rom >= 170) Bancada_PassoAgora("Identificação: o modelo gravado no console (sceCdRM)...");
    if (rom >= 170 && sceCdRM(modelo, &r) == 1 && r == 0 && Imprimivel(modelo, 16)) {
        modelo[sizeof m->modelo - 1] = 0;
        snprintf(m->modelo, sizeof m->modelo, "%s", modelo);
        m->modelo_ok = 1;
    }
    /* a NVM (EEPROM do Mechacon, 1 KB = 512 palavras, o PS2 Dev Wiki): só LEITURA, palavra a palavra; a bancada não tem
     * nenhuma chamada de escrita (o gate procura no ELF) */
    m->nvm_lidas = 0;
    m->nvm_erro = 0;
    Bancada_PassoAgora("Identificação: lendo a NVM do Mechacon (só leitura, 512 palavras)...");
    for (int i = 0; i < 512; i++) {
        u16 w = 0;
        u8 res = 0;
        if (sceCdReadNVM((u32)i, &w, &res) != 1 || res != 0) {
            m->nvm_erro = res ? res : -1;
            break;
        }
        m->nvm[i] = w;
        m->nvm_lidas++;
    }
    Bancada_Log("PS2ENGINE:BANCADA NVM %d de 512 palavras lidas (so leitura)%s, crc=%08X", m->nvm_lidas, m->nvm_erro ? ", parou num erro" : "",
                (unsigned)Bancada_Crc32(0, m->nvm, (u32)m->nvm_lidas * 2u));
    u32 prid, fcr0;
    __asm__ volatile("mfc0 %0, $15" : "=r"(prid));
    __asm__ volatile("cfc1 %0, $0" : "=r"(fcr0));
    m->prid = prid;
    m->fcr0 = fcr0;
    m->gs_csr = (u32)(*(volatile u64 *)0x12001000);
    m->familia_mecha = m->mecha_ok ? Bancada_FamiliaPs2PorMechacon(m->mecha_major, m->mecha_minor, &m->regra) : -1;
    /* a família pela versão da BIOS (o PS2Ident, ident.c: ROM 0170 = GH-023, 0190 = GH-026/029, 0200 = GH-032/035,
     * 0220/0230 = GH-070/071/072; antes de 0170, as FAT anteriores ao SCPH-50000). A BIOS é um chip da placa; o
     * Mechacon pode vir trocado ou emulado (o PCSX2 com a BIOS 1.60 responde 6.2): quando os dois não batem, vale o
     * ROMVER e a tela avisa */
    m->familia_rom = -1;
    if (m->romver_ok) {
        int v = (m->romver[0] - '0') * 1000 + (m->romver[1] - '0') * 100 + (m->romver[2] - '0') * 10 + (m->romver[3] - '0');
        if (v > 0 && v < 170) m->familia_rom = BANCADA_F_PS2_FAT_V1_V8;
        else if (v == 170 || v == 190) m->familia_rom = BANCADA_F_PS2_FAT_V9_V10;
        else if (v == 200) m->familia_rom = BANCADA_F_PS2_SLIM_7000X;
        /* a 0230 só no R-chassis (SCPH-90000, GH-072). A 0220 não decide sozinha: o PS2Ident (ident.c, a tabela dos
         * chassis) separa o P-chassis (90000, GH-070/071, "bootrom 0220") do N-chassis (79000) e dos 7x000 pelo Mechacon e
         * pelo ModelID, não pela ROM; aqui fica para o Mechacon (a revisão de 14/11, R8) */
        else if (v == 230) m->familia_rom = BANCADA_F_PS2_SLIM_9000X;
    }
    m->ident_conflito = m->familia_rom >= 0 && m->familia_mecha >= 0 && m->familia_rom != m->familia_mecha;
    m->familia_provavel = m->familia_rom >= 0 ? m->familia_rom : m->familia_mecha;
    if (m->familia < 0) m->familia = m->familia_provavel;
    Bancada_Log("PS2ENGINE:BANCADA IDENT romver=%s mecha=%s%d.%d (bytes %d, regiao %d, tipo %d) modelo=%s ilink=%s prid=0x%08X fcr0=0x%08X gs_csr=0x%08X familia pelo mechacon=%s pela bios=%s%s",
                m->romver_ok ? m->romver : "(nao lido)", m->mecha_ok ? "" : "(nao lido) ", m->mecha_major, m->mecha_minor, m->mecha_bytes,
                m->mecha_regiao, m->mecha_tipo, m->modelo_ok ? m->modelo : "(nao lido)", m->ilink_ok ? "lido" : "(nao lido)", (unsigned)m->prid,
                (unsigned)m->fcr0, (unsigned)m->gs_csr, m->familia_mecha >= 0 ? g_BancadaFamilias[m->familia_mecha].id : "(sem regra)",
                m->familia_rom >= 0 ? g_BancadaFamilias[m->familia_rom].id : "(sem regra)", m->ident_conflito ? " CONFLITO: vale a da BIOS, o tecnico confirma" : "");
    /* BC8: o padrão de vídeo da região, pelo próprio ps2sdk (o que os programas usam para escolher NTSC ou PAL) */
    m->video_regiao = graph_get_region();
    /* BC11: a temperatura do Mechacon no começo da sessão */
    Bancada_PassoAgora("Identificação: a temperatura do Mechacon...");
    m->temp_ok = Bancada_Temperatura(&m->temp_mc);
    if (m->temp_ok) Bancada_Log("PS2ENGINE:BANCADA TEMPERATURA %d,%03d C (o sensor do Mechacon, no comeco da sessao)", m->temp_mc / 1000, m->temp_mc % 1000);
    else Bancada_Log("PS2ENGINE:BANCADA TEMPERATURA nao medida (o Mechacon nao respondeu a consulta 0x03/0xEF)");
    {
        char r[96];
        Bancada_ConsoleResumo(r, sizeof r);
        Bancada_Log("PS2ENGINE:BANCADA CONSOLE %s; BIOS %c", r, m->romver_ok ? m->romver[4] : '?');
    }
    Bancada_PassoAgora("Identificação: o relógio do console (2,5 s para ver o segundo virar)...");
    Relogio_Ident(m);
}

/* ------------------------------------------------------------------ controle */

static int s_ctrl_passo, s_ctrl_quadros;
static int s_ctrl_soma[4], s_ctrl_min[4], s_ctrl_max[4], s_ctrl_n;

int Sonda_ControlePasso(int modo, u32 novos)
{
    (void)modo;
    BancadaMedidas *m = &g_Med;
    int modo_pad, pressao, motores;
    switch (s_ctrl_passo) {
    case 0: /* espera a configuração do DualShock (até 3 s) */
        Sonda_DefinirMensagem("Procurando o controle na porta 1...");
        /* a configuração recomeça a cada sessão: um controle trocado depois do boot herdava o modo, a pressão e os motores do
         * anterior (M10) */
        if (s_ctrl_quadros == 0) Controle_Reconfigurar();
        /* pronta E lido neste quadro: a configuração desiste em 4 s e fica "pronta" mesmo sem controle (achado B4, 13/11) */
        unsigned char cru0[4];
        if (Controle_Info(&modo_pad, &pressao, &motores) && Controle_Cru(cru0)) {
            m->ctrl_presente = 1;
            m->ctrl_modo = modo_pad;
            m->ctrl_pressao = pressao;
            m->ctrl_motores = motores;
            s_ctrl_passo = 1;
            s_ctrl_quadros = 0;
        } else if (++s_ctrl_quadros > 300) {
            m->ctrl_medido = 1;
            m->ctrl_presente = 0;
            Bancada_Log("PS2ENGINE:BANCADA CONTROLE ausente na porta 1 (5 s sem configurar e ler)");
            return 1;
        }
        return 0;
    case 1:
        Sonda_DefinirMensagem("Solte os dois analógicos (não toque neles) e aperte X.");
#ifdef BANCADA_TESTE
        novos |= PAD_CROSS;
#endif
        if (novos & PAD_CROSS) {
            s_ctrl_passo = 2;
            s_ctrl_quadros = 0;
            for (int i = 0; i < 4; i++) {
                s_ctrl_soma[i] = 0;
                s_ctrl_n = 0;
                s_ctrl_min[i] = 100000;
                s_ctrl_max[i] = -100000;
            }
        }
        return 0;
    case 2: { /* 20 quadros de espera (o dedo saindo) e 60 de amostra */
        Sonda_DefinirMensagem("Medindo o centro dos analógicos (1 s)...");
        if (++s_ctrl_quadros <= 20) return 0;
        /* os bytes crus do controle, sem a zona morta de 12% do jogo: um desvio de 10% (o defeito que esta medida existe
         * para pegar) saía "0" (achado M1, 13/11); 0..255 vira -1000..+1000 milésimos, 127,5 = o meio */
        unsigned char cru[4];
        int leu = Controle_Cru(cru); /* quadro sem leitura não entra na amostra (a média divide pelas amostras de fato) */
        if (leu) s_ctrl_n++;
        for (int i = 0; i < 4 && leu; i++) {
            int mil = ((int)cru[i] * 2000 - 255000) / 255;
            s_ctrl_soma[i] += mil;
            if (mil < s_ctrl_min[i]) s_ctrl_min[i] = mil;
            if (mil > s_ctrl_max[i]) s_ctrl_max[i] = mil;
        }
        if (s_ctrl_quadros < 80) return 0;
        int na = s_ctrl_n > 0 ? s_ctrl_n : 1;
        m->ctrl_lx = s_ctrl_soma[0] / na;
        m->ctrl_ly = s_ctrl_soma[1] / na;
        m->ctrl_rx = s_ctrl_soma[2] / na;
        m->ctrl_ry = s_ctrl_soma[3] / na;
        m->ctrl_ruido = 0;
        for (int i = 0; i < 4; i++)
            if (s_ctrl_max[i] - s_ctrl_min[i] > m->ctrl_ruido) m->ctrl_ruido = s_ctrl_max[i] - s_ctrl_min[i];
        m->ctrl_centro_medido = m->ctrl_modo == 1 && s_ctrl_n >= 30;
        m->ctrl_medido = 1;
        Bancada_Log("PS2ENGINE:BANCADA CONTROLE presente modo=%s pressao=%d motores=%d centro=%d,%d %d,%d ruido=%d (milesimos)",
                    m->ctrl_modo ? "dualshock" : "digital", m->ctrl_pressao, m->ctrl_motores, m->ctrl_lx, m->ctrl_ly, m->ctrl_rx, m->ctrl_ry, m->ctrl_ruido);
        /* no Checkup geral, a vibração guiada (o software não sente o motor: o técnico responde) */
        if (modo != MODO_RAPIDO && m->ctrl_motores) {
            s_ctrl_passo = 3;
            return 0;
        }
        s_ctrl_passo = 0;
        return 1;
    }
    case 3:
        if (!Sonda_VibracaoPasso(novos)) return 0;
        s_ctrl_passo = 0;
        return 1;
    }
    return 1;
}

/* ------------------------------------------------------------------ cartão */

#define IOP_O_RDONLY 0x0001
#define IOP_O_WRONLY 0x0002
#define IOP_O_CREAT 0x0200
#define IOP_O_TRUNC 0x0400

/* o resultado do último comando do libmc; o mcSync que não devolve 1 (nada pendente: o MCSERV não subiu) é erro, e o
 * resultado nunca sai sem valor (achado B6, 13/11) */
static int McEsperar(void)
{
    /* o mcSync(1) não bloqueia (0 = ainda rodando, 1 = terminou); prazo de 10 s: um cartão travado não trava a bancada (o
     * baixo 8 da revisão final) */
    int cmd = 0, r = -999, s;
    /* um comando que passou do prazo fica pendente no libmc: o próximo pedido falharia ou pegaria o resultado velho como
     * se fosse o seu (a revisão de 14/11). Depois de um prazo estourado, o cartão é dado como travado até o comando velho
     * terminar (consultado sem esperar) */
    static int travado;
    if (travado) {
        if (mcSync(1, &cmd, &r) == 0) return -998;
        travado = 0;
        Bancada_Log("PS2ENGINE:BANCADA CARTAO o comando que tinha passado do prazo terminou (resultado %d): o cartao volta a ser usado", r);
    }
    u32 t0 = Bancada_Ciclos();
    while ((s = mcSync(1, &cmd, &r)) == 0)
        if (Bancada_Ciclos() - t0 > 10000u * BANCADA_CICLOS_POR_MS) {
            travado = 1;
            Bancada_Log("PS2ENGINE:BANCADA CARTAO um comando passou de 10 s: o cartao fica travado ate ele terminar");
            return -998;
        }
    if (s != 1) return -999;
    return r;
}

/* os microssegundos de um intervalo do GetTimerSystemTime (64 bits, o relógio do barramento: metade do EE) */
static u32 UsDoSistema(u64 dt)
{
    u64 us = dt * 2u * 1000u / BANCADA_CICLOS_POR_MS;
    return us > 0xFFFFFFFFu ? 0xFFFFFFFFu : (u32)us;
}

static int s_mc_passo;
static u8 s_mc_buf[16384] __attribute__((aligned(64)));
static u8 s_mc_volta[16384] __attribute__((aligned(64)));

/* ------------------------------------------------------------------ o cartão inteiro só lido (BC19)
 * Todos os arquivos que já existem no cartão do slot 1, lidos do começo ao fim (mcOpen só leitura, mcRead em pedaços de
 * 16 KB, mcClose): um bloco ruim no meio dos saves aparece como leitura que falha ou volta curta. Nada é gravado nem
 * apagado. Uma pasta por quadro (a tela anda); até 64 pastas na raiz e 64 arquivos por pasta (o que passar fica contado
 * como não lido). */
#define MCT_MAX 64
/* alinhadas em 64: o mcGetDir as recebe do IOP (a revisão de 14/11) */
static sceMcTblGetDir s_mct_raiz[MCT_MAX] __attribute__((aligned(64))), s_mct_pasta[MCT_MAX] __attribute__((aligned(64)));
static int s_mct_passo, s_mct_n, s_mct_i;

static int NomeEspecial(const unsigned char *n) { return n[0] == '.' && (n[1] == 0 || (n[1] == '.' && n[2] == 0)); }

static void McLerArquivo(const char *caminho, u32 tamanho)
{
    BancadaMedidas *m = &g_Med;
    int erro = 0;
    u32 lidos = 0;
    mcOpen(0, 0, caminho, IOP_O_RDONLY);
    int fd = McEsperar();
    if (fd < 0) {
        erro = 1;
    } else {
        while (lidos < tamanho) {
            int n = (int)(tamanho - lidos < sizeof s_mc_volta ? tamanho - lidos : sizeof s_mc_volta);
            mcRead(fd, s_mc_volta, n);
            int r = McEsperar();
            if (r != n) {
                erro = 1;
                break;
            }
            lidos += (u32)r;
        }
        mcClose(fd);
        McEsperar();
    }
    m->mct_arquivos++;
    m->mct_bytes += lidos;
    if (erro) {
        if (m->mct_erros < MCT_RUINS) snprintf(m->mct_ruins[m->mct_erros], sizeof m->mct_ruins[0], "%s", caminho);
        m->mct_erros++;
        Bancada_Log("PS2ENGINE:BANCADA CARTAOTODO arquivo com erro de leitura: %s (%u de %u bytes)", caminho, (unsigned)lidos, (unsigned)tamanho);
    }
}

int Sonda_CartaoTodoPasso(int modo)
{
    (void)modo;
    BancadaMedidas *m = &g_Med;
    if (s_mct_passo == 0) {
        m->mct_feito = 1;
        if (m->mc_tipo[0] != 2 || !m->mc_formatado[0]) {
            Bancada_Log("PS2ENGINE:BANCADA CARTAOTODO nao medido: sem cartao de PS2 formatado no slot 1");
            return 1;
        }
        Sonda_DefinirMensagem("Cartão inteiro (só leitura): listando as pastas do slot 1...");
        m->mct_t0 = GetTimerSystemTime(); /* 64 bits: a leitura de um cartão cheio passa dos 14,56 s do Count */
        mcGetDir(0, 0, "/*", 0, MCT_MAX, s_mct_raiz);
        s_mct_n = McEsperar();
        if (s_mct_n < 0) {
            Bancada_Log("PS2ENGINE:BANCADA CARTAOTODO nao medido: a lista da raiz falhou (%d)", s_mct_n);
            return 1;
        }
        if (s_mct_n >= MCT_MAX) m->mct_cheio = 1;
        s_mct_i = 0;
        s_mct_passo = 1;
        return 0;
    }
    while (s_mct_i < s_mct_n) {
        const sceMcTblGetDir *e = &s_mct_raiz[s_mct_i++];
        if (NomeEspecial(e->EntryName)) continue;
        char cam[96];
        Sonda_DefinirMensagem("Cartão inteiro (só leitura): %d de %d: %s", s_mct_i, s_mct_n, (const char *)e->EntryName);
        if (!(e->AttrFile & MC_ATTR_SUBDIR)) {
            snprintf(cam, sizeof cam, "/%s", (const char *)e->EntryName);
            McLerArquivo(cam, e->FileSizeByte);
            return 0;
        }
        m->mct_pastas++;
        snprintf(cam, sizeof cam, "/%s/*", (const char *)e->EntryName);
        mcGetDir(0, 0, cam, 0, MCT_MAX, s_mct_pasta);
        int k = McEsperar();
        if (k < 0) {
            if (m->mct_erros < MCT_RUINS) snprintf(m->mct_ruins[m->mct_erros], sizeof m->mct_ruins[0], "/%s (a pasta)", (const char *)e->EntryName);
            m->mct_erros++;
            Bancada_Log("PS2ENGINE:BANCADA CARTAOTODO a pasta /%s nao foi listada (%d)", (const char *)e->EntryName, k);
            return 0;
        }
        if (k >= MCT_MAX) m->mct_cheio = 1;
        for (int j = 0; j < k; j++) {
            const sceMcTblGetDir *f = &s_mct_pasta[j];
            if (NomeEspecial(f->EntryName) || (f->AttrFile & MC_ATTR_SUBDIR)) continue;
            snprintf(cam, sizeof cam, "/%s/%s", (const char *)e->EntryName, (const char *)f->EntryName);
            McLerArquivo(cam, f->FileSizeByte);
        }
        return 0;
    }
    m->mct_medido = 1;
    m->mct_ms = (u32)((GetTimerSystemTime() - m->mct_t0) * 2u / BANCADA_CICLOS_POR_MS); /* o relógio do barramento é a metade do EE */
    Bancada_Log("PS2ENGINE:BANCADA CARTAOTODO %s %u pasta(s) e %u arquivo(s) lidos (%u KB) em %u ms, %u com erro%s", m->mct_erros ? "FAIL" : "OK",
                (unsigned)m->mct_pastas, (unsigned)m->mct_arquivos, (unsigned)(m->mct_bytes / 1024u), (unsigned)m->mct_ms, (unsigned)m->mct_erros,
                m->mct_cheio ? " (alguma pasta tinha mais de 64 itens: o resto não foi lido)" : "");
    s_mct_passo = 0;
    return 1;
}

int Sonda_CartaoPasso(int modo)
{
    (void)modo;
    BancadaMedidas *m = &g_Med;
    if (s_mc_passo < 2) {
        int porta = s_mc_passo, tipo = 0, livre = 0, formato = 0;
        Sonda_DefinirMensagem("Lendo o cartão do slot %d...", porta + 1);
        mcGetInfo(porta, 0, &tipo, &livre, &formato);
        int r = McEsperar();
        m->mc_medido[porta] = 1;
        m->mc_tipo[porta] = (r == 0 || r == -1 || r == -2) ? tipo : 0;
        m->mc_formatado[porta] = formato;
        m->mc_livre_kb[porta] = livre;
        Bancada_Log("PS2ENGINE:BANCADA CARTAO slot=%d resultado=%d tipo=%d formatado=%d livre=%d KB", porta + 1, r, tipo, formato, livre);
        s_mc_passo++;
        return 0;
    }
    /* gravar, ler e apagar BANCADA/TESTE.TMP (16 KB) no slot 1, se ele for de PS2 (tipo 2) e formatado */
    s_mc_passo = 0;
    m->mc_teste_ok = -1;
    if (m->mc_tipo[0] != 2 || !m->mc_formatado[0]) return 1;
    /* sem espaço para os 16 KB e a pasta, o teste não é feito: o cartão cheio não é defeito da alimentação do SIO2
     * (achado M3, 13/11) */
    /* a conta: os 16 KB do TESTE.TMP, a pasta, o icon.sys (~1 KB) e o BANCADA.ICN (~33 KB) que o Bancada_IconeCartao grava
     * antes, com folga. Com o limite antigo (32 KB) um cartão com 32 a ~52 KB livres falhava o teste por falta de espaço e
     * o laudo culpava a alimentação do SIO2 (a revisão de 14/11, achado R1) */
    if (m->mc_livre_kb[0] < 64) {
        m->mc_sem_espaco = 1;
        Bancada_Log("PS2ENGINE:BANCADA CARTAOTESTE nao feito: so %d KB livres no slot 1 (precisa de 64: o teste, a pasta e o icone)", m->mc_livre_kb[0]);
        return 1;
    }
    Sonda_DefinirMensagem("Gravando, lendo e apagando um arquivo de teste no cartão do slot 1...");
    for (int i = 0; i < (int)sizeof s_mc_buf; i++) s_mc_buf[i] = (u8)(i * 7 + 3);
    mcMkDir(0, 0, "/BANCADA");
    McEsperar();
    Bancada_IconeCartao(); /* o icon.sys junto da pasta (o baixo 1 da revisão final) */
    /* o tempo pelo relógio de 64 bits do sistema (o do barramento, metade do EE): abrir, gravar e fechar têm até 10 s de
     * prazo cada, e o Count de 32 bits dá a volta em 14,56 s; o cartão lento saía rápido (a revisão de 14/11, H5) */
    u64 t0 = GetTimerSystemTime();
    mcOpen(0, 0, "/BANCADA/TESTE.TMP", IOP_O_WRONLY | IOP_O_CREAT | IOP_O_TRUNC);
    int fd = McEsperar(), ok = 0;
    if (fd >= 0) {
        mcWrite(fd, s_mc_buf, sizeof s_mc_buf);
        int w = McEsperar();
        mcClose(fd);
        McEsperar();
        m->mc_us_gravar = UsDoSistema(GetTimerSystemTime() - t0);
        if (w == (int)sizeof s_mc_buf) {
            t0 = GetTimerSystemTime();
            mcOpen(0, 0, "/BANCADA/TESTE.TMP", IOP_O_RDONLY);
            fd = McEsperar();
            if (fd >= 0) {
                memset(s_mc_volta, 0, sizeof s_mc_volta);
                mcRead(fd, s_mc_volta, sizeof s_mc_volta);
                int lido = McEsperar();
                mcClose(fd);
                McEsperar();
                m->mc_us_ler = UsDoSistema(GetTimerSystemTime() - t0);
                ok = lido == (int)sizeof s_mc_volta && Bancada_Crc32(0, s_mc_buf, sizeof s_mc_buf) == Bancada_Crc32(0, s_mc_volta, sizeof s_mc_volta);
            }
        }
        mcDelete(0, 0, "/BANCADA/TESTE.TMP");
        McEsperar();
    }
    m->mc_teste_ok = ok;
    Bancada_Log("PS2ENGINE:BANCADA CARTAOTESTE %s 16 KB gravados em %u us e lidos em %u us", ok ? "OK" : "FAIL", (unsigned)m->mc_us_gravar,
                (unsigned)m->mc_us_ler);
    return 1;
}

/* ------------------------------------------------------------------ RDRAM */

static u8 *s_ram;
static u32 s_ram_tam, s_ram_pos;

/* ------------------------------------------------------------------ o teste da RDRAM do TESTMODE (BC11)
 * O comportamento do teste de fábrica (rom0:TESTMODE), como o PS2 RDRAM Test (krat0s) o reproduz:
 *   - os endereços seguem uma permutação de 23 bits: b = a >> 1; a ^= a >> 5; a = (a << 22) & 0x400000; a | b
 *     (as 8.388.607 palavras de 32 MB, numa ordem embaralhada que mistura linhas, bancos e os dois canais);
 *   - os valores seguem v = (0x19660D * v + 3) mod 0x10000000, a partir de 6;
 *   - uma passada grava, outra confere com a mesma sequência;
 *   - cada erro vai para o canal pelo bit 4 do endereço (A = 0, B = 1: os dois chips intercalados de 16 em 16 bytes) e
 *     para a faixa de 4 MB pelos bits 22 em diante.
 * Reescrito para a bancada:
 *   - só os endereços dentro do bloco que o malloc deu à bancada (o original usava uma faixa fixa);
 *   - pelo espelho sem cache (a RAM de verdade);
 *   - 2 milhões de passos por quadro (a tela e o SELECT continuam respondendo).
 * A tabela "canal A/B x 8 faixas" é a do TESTMODE (confiança: comunidade; sem manual que diga o mapa dos chips). */

static int s_tm_fase;    /* 0 = não começou; 1 = gravando; 2 = conferindo; 3 = feito */
static u32 s_tm_i, s_tm_end, s_tm_val, s_tm_ini, s_tm_fim;

static u32 TmEndereco(u32 a)
{
    u32 b = a >> 1;
    a ^= a >> 5;
    a = (a << 22) & 0x00400000u;
    return a | b;
}

static int RamTestmodePasso(BancadaMedidas *m)
{
    if (s_tm_fase == 3) return 1;
    if (s_tm_fase == 0) {
        s_tm_ini = (u32)s_ram & 0x1FFFFFFFu;
        s_tm_fim = s_tm_ini + (s_ram_tam & ~3u) - 4u;
        s_tm_fase = 1;
        s_tm_i = 0x7FFFFEu;
        s_tm_end = 1;
        s_tm_val = 6;
        memset(m->ram_tm_erros, 0, sizeof m->ram_tm_erros);
        m->ram_tm_palavras = 0;
        FlushCache(0);
    }
    Sonda_DefinirMensagem("RDRAM: o padrão do TESTMODE (%s)...", s_tm_fase == 1 ? "gravando" : "conferindo");
    for (u32 n = 0; n < 2000000u; n++) {
        s_tm_end = TmEndereco(s_tm_end);
        u32 fis = s_tm_end << 2;
        if (fis >= s_tm_ini && fis <= s_tm_fim) {
            s_tm_val = (0x0019660Du * s_tm_val + 3u) % 0x10000000u;
            volatile u32 *p = (volatile u32 *)(fis | 0x20000000u);
            if (s_tm_fase == 1) {
                *p = s_tm_val;
            } else {
                m->ram_tm_palavras++;
                if (*p != s_tm_val) {
                    int canal = (fis >> 4) & 1, faixa = (int)(fis >> 22);
                    if (faixa > 7) faixa = 7;
                    if (m->ram_tm_erros[canal][faixa] < 0xFFFFu) m->ram_tm_erros[canal][faixa]++;
                }
            }
        }
        if (s_tm_i-- == 0) { /* a passada acabou (o original vai de 0x7FFFFE até -1) */
            if (s_tm_fase == 1) {
                s_tm_fase = 2;
                s_tm_i = 0x7FFFFEu;
                s_tm_end = 1;
                s_tm_val = 6;
                return 0;
            }
            s_tm_fase = 3;
            int total = 0;
            for (int c = 0; c < 2; c++)
                for (int f = 0; f < 8; f++) total += m->ram_tm_erros[c][f];
            m->ram_tm_feito = 1;
            Bancada_Log("PS2ENGINE:BANCADA RDRAMTM %s padrao do TESTMODE: %u palavras conferidas, %d erro(s); canal A %s, canal B %s", total ? "FAIL" : "OK",
                        (unsigned)m->ram_tm_palavras, total,
                        (m->ram_tm_erros[0][0] | m->ram_tm_erros[0][1] | m->ram_tm_erros[0][2] | m->ram_tm_erros[0][3] | m->ram_tm_erros[0][4] |
                         m->ram_tm_erros[0][5] | m->ram_tm_erros[0][6] | m->ram_tm_erros[0][7]) ? "NG" : "OK",
                        (m->ram_tm_erros[1][0] | m->ram_tm_erros[1][1] | m->ram_tm_erros[1][2] | m->ram_tm_erros[1][3] | m->ram_tm_erros[1][4] |
                         m->ram_tm_erros[1][5] | m->ram_tm_erros[1][6] | m->ram_tm_erros[1][7]) ? "NG" : "OK");
            return 1;
        }
    }
    return 0;
}

int Sonda_RdramPasso(int modo)
{
    BancadaMedidas *m = &g_Med;
    if (!s_ram) {
        /* a área livre: o maior bloco que o malloc der (fora do ELF, da pilha e dos buffers da bancada), alinhado */
        for (u32 mb = 28; mb >= 1 && !s_ram; mb--) {
            s_ram = (u8 *)memalign(64, mb * 1024u * 1024u);
            if (s_ram) s_ram_tam = mb * 1024u * 1024u;
        }
        if (!s_ram) {
            m->ram_medida = 0;
            Bancada_Log("PS2ENGINE:BANCADA RDRAM nao medida: sem memoria livre");
            return 1;
        }
        m->ram_kb_livres = s_ram_tam / 1024u;
        m->ram_kb_testados = 0;
        m->ram_erros = 0;
        m->ram_us = 0;
        s_ram_pos = 0;
        FlushCache(0);
    }
    /* todos os modos: a RAM livre inteira, 256 KB por quadro. Sem cache (o espelho 0x20000000): a RAM de verdade. O Rápido
     * testava 16 KB de cada MB (1,6%) e podia dizer "0 erro" com um chip ruim fora da amostra (BC9, 13/11: precisão antes
     * de tempo) */
    (void)modo;
    u32 bloco = 256u * 1024u;
    u32 passo = bloco;
    if (s_ram_pos < s_ram_tam) {
        Sonda_DefinirMensagem("RDRAM: %u de %u MB livres (March C-, sem cache)...", (unsigned)(s_ram_pos >> 20), (unsigned)(s_ram_tam >> 20));
        volatile u32 *p = (volatile u32 *)(((u32)(s_ram + s_ram_pos) & 0x1FFFFFFFu) | 0x20000000u);
        u32 t0 = Bancada_Ciclos(), primeiro = 0;
        int e = Bancada_MarchC(p, bloco / 4u, &primeiro);
        m->ram_us += Bancada_Us(Bancada_Ciclos() - t0);
        if (e && !m->ram_erros) m->ram_primeiro_erro = primeiro & 0x1FFFFFFFu;
        m->ram_erros += e;
        m->ram_kb_testados += bloco / 1024u;
        s_ram_pos += passo;
        return 0;
    }
    /* BC11: o 2º teste, o padrão do rom0:TESTMODE (o mesmo da fábrica, pelo PS2 RDRAM Test do krat0s): diz o CANAL e a
     * faixa de 4 MB de cada erro, isto é, qual chip */
    m->ram_medida = 1; /* o March C- terminou: medido, mesmo que o TESTMODE seja cancelado (M11) */
    if (!RamTestmodePasso(m)) return 0;
    FlushCache(0);
    free(s_ram);
    s_ram = 0;
    m->ram_medida = 1;
    Bancada_Log("PS2ENGINE:BANCADA RDRAM %s %u KB testados de %u KB livres, %d erro(s)%s em %u ms", m->ram_erros ? "FAIL" : "OK",
                (unsigned)m->ram_kb_testados, (unsigned)m->ram_kb_livres, m->ram_erros, m->ram_erros ? " (ver o primeiro endereco)" : "",
                (unsigned)(m->ram_us / 1000u));
    return 1;
}

/* ------------------------------------------------------------------ scratchpad (16 KB) */

static u32 s_spr_copia[4096] __attribute__((aligned(64)));

int Sonda_ScratchPasso(int modo)
{
    (void)modo;
    BancadaMedidas *m = &g_Med;
    volatile u32 *spr = (volatile u32 *)0x70000000;
    u32 primeiro = 0;
    DI();
    for (int i = 0; i < 4096; i++) s_spr_copia[i] = spr[i];
    m->spr_erros = Bancada_MarchC(spr, 4096, &primeiro);
    for (int i = 0; i < 4096; i++) spr[i] = s_spr_copia[i];
    EI();
    m->spr_primeiro_erro = primeiro;
    m->spr_medida = 1;
    Bancada_Log("PS2ENGINE:BANCADA SCRATCHPAD %s 16 KB, %d erro(s)", m->spr_erros ? "FAIL" : "OK", m->spr_erros);
    return 1;
}

/* ------------------------------------------------------------------ GS (VRAM de 4 MB) */

static u32 s_gs_reservado; /* palavras ocupadas (a tela e a fonte) */
static int s_gs_pag;
static u32 s_gs_padrao[2048] __attribute__((aligned(64)));
static u32 s_gs_volta[2048] __attribute__((aligned(64)));
static qword_t s_gs_pacote[64] __attribute__((aligned(64)));

void BancadaGs_Reservada(u32 fim_palavras) { s_gs_reservado = fim_palavras; }

static void GsEnviarPagina(int pagina, const u32 *dados)
{
    qword_t *q = s_gs_pacote;
    q = draw_texture_transfer(q, (void *)dados, 64, 32, GS_PSM_32, pagina * 2048, 64);
    q = draw_texture_flush(q);
    FlushCache(0);
    dma_channel_send_chain(DMA_CHANNEL_GIF, s_gs_pacote, q - s_gs_pacote, 0, 0);
    Bancada_EsperarGif();
}

int Sonda_GsPasso(int modo)
{
    (void)modo; /* todas as páginas em todos os modos (BC9) */
    BancadaMedidas *m = &g_Med;
    int primeira = (int)((s_gs_reservado + 2047u) / 2048u);
    if (!m->gs_medido && s_gs_pag == 0) {
        s_gs_pag = primeira;
        m->gs_paginas_livres = 512 - primeira;
        m->gs_paginas_testadas = 0;
        m->gs_erros = 0;
        m->gs_primeira_pagina_erro = -1;
    }
    if (s_gs_pag < 512) {
        Sonda_DefinirMensagem("Memória de vídeo (GS): página %d de 512 (8 KB cada)...", s_gs_pag);
        for (int k = 0; k < 4 && s_gs_pag < 512; k++) {
            /* dois padrões: o endereço misturado e o inverso dele */
            for (int v = 0; v < 2; v++) {
                for (int i = 0; i < 2048; i++) {
                    u32 x = ((u32)s_gs_pag << 16) ^ (u32)i ^ 0xA5C30000u;
                    s_gs_padrao[i] = v ? ~x : x;
                }
                GsEnviarPagina(s_gs_pag, s_gs_padrao);
                memset(s_gs_volta, 0, sizeof s_gs_volta);
                if (!GsLer_Area(s_gs_volta, (u32)s_gs_pag * 32u, 64, GS_PSM_32, 0, 0, 64, 32) ||
                    memcmp(s_gs_padrao, s_gs_volta, sizeof s_gs_volta) != 0) {
                    if (m->gs_primeira_pagina_erro < 0) m->gs_primeira_pagina_erro = s_gs_pag;
                    m->gs_erros++;
                    break;
                }
            }
            m->gs_paginas_testadas++;
            s_gs_pag += 1; /* todas as páginas livres em todos os modos (o Rápido testava 1 de cada 8: BC9) */
        }
        return 0;
    }
    s_gs_pag = 0;
    m->gs_medido = 1;
    Bancada_Log("PS2ENGINE:BANCADA GS %s %d paginas testadas de %d livres (das 512 da VRAM), %d com erro", m->gs_erros ? "FAIL" : "OK",
                m->gs_paginas_testadas, m->gs_paginas_livres, m->gs_erros);
    return 1;
}

/* ------------------------------------------------------------------ leitor (CD/DVD) */

#define LEITOR_BLOCO 64 /* setores por bloco (128 KB) */
static u8 s_cd[LEITOR_BLOCO * 2048] __attribute__((aligned(64)));
static int s_cd_passo, s_cd_quadros, s_cd_zona, s_cd_pergunta, s_cd_terceira, s_cd_avisou;

/* lê n setores de lba e devolve o tempo em us (0 se falhou); erro = sceCdGetError */
static int s_cd_trycount;

/* a assinatura de um bloco na dupla leitura: FNV-1a de 32 bits. Não o CRC32: num disco de teste em que cada setor termina
 * com o CRC32 dele mesmo, o CRC de vários setores é constante (achado na bancada do PS1) e a comparação ficaria cega */
static u32 Assinatura(const void *dados, u32 n)
{
    const u8 *p = (const u8 *)dados;
    u32 h = 2166136261u;
    for (u32 i = 0; i < n; i++) {
        h ^= p[i];
        h *= 16777619u;
    }
    return h;
}

/* o tempo longo: o Count tem 32 bits e dá a volta em 14,56 s; somar os intervalos num u64 a cada consulta mede qualquer
 * espera (achados C4 e M8, 13/11: um laser fraco que levava 16 s saía "pronto em 1,4 s") */
typedef struct {
    u32 ultimo;
    u64 soma;
} Cronometro;

static void CronoIniciar(Cronometro *c)
{
    c->ultimo = Bancada_Ciclos();
    c->soma = 0;
}

static u64 CronoLer(Cronometro *c)
{
    u32 a = Bancada_Ciclos();
    c->soma += (u32)(a - c->ultimo);
    c->ultimo = a;
    return c->soma;
}

static u32 CronoUs(Cronometro *c)
{
    u64 us = CronoLer(c) * 1000u / BANCADA_CICLOS_POR_MS;
    return us > 0xFFFFFFFFu ? 0xFFFFFFFFu : (u32)us;
}

/* a espera do comando do leitor com prazo (a regra do projeto: toda espera de hardware tem limite): o sceCdSync(1) não
 * bloqueia (0 = terminou); no prazo, sceCdBreak e mais 2 s para o leitor parar. 1 = terminou; 0 = estourou o prazo */
#define CD_PRAZO_MS 20000u

static int CdEsperar(Cronometro *c)
{
    while (sceCdSync(1)) {
        if (CronoLer(c) > (u64)CD_PRAZO_MS * BANCADA_CICLOS_POR_MS) {
            sceCdBreak();
            Cronometro b;
            CronoIniciar(&b);
            while (sceCdSync(1) && CronoLer(&b) < 2000ull * BANCADA_CICLOS_POR_MS) {
            }
            g_Med.cd_prazos++;
            Bancada_Log("PS2ENGINE:BANCADA LEITOR PRAZO o comando passou de %u s: interrompido (sceCdBreak)", (unsigned)(CD_PRAZO_MS / 1000u));
            return 0;
        }
    }
    return 1;
}

static u32 CdLer(u32 lba, int n, int *erro)
{
    sceCdRMode modo;
    /* o campo de retentativas do libcdvd (o ps2sdk: "number of times to retry reads when an error occurs"): 0 nas leituras
     * normais (o valor dos exemplos do ps2sdk); 1 na passada "com o mínimo de retentativas" do Geral, que deixa aparecer o
     * erro que as retentativas escondem */
    modo.trycount = (u8)s_cd_trycount;
    modo.spindlctrl = SCECdSpinNom;
    modo.datapattern = SCECdSecS2048;
    modo.pad = 0;
    /* o DMA do leitor escreve direto na RAM: antes, as linhas do cache do buffer vão para a RAM (nenhuma linha suja
     * sobrescreve o que chegar); depois, saem do cache (o CRC e o PVD são lidos do que o leitor mandou, não do cache) */
    SyncDCache(s_cd, s_cd + (u32)n * 2048u - 1);
    Cronometro c;
    CronoIniciar(&c);
    int ok = sceCdRead(lba, (u32)n, s_cd, &modo);
    int no_prazo = ok ? CdEsperar(&c) : 1;
    u32 us = CronoUs(&c);
    InvalidDCache(s_cd, s_cd + (u32)n * 2048u - 1);
    *erro = sceCdGetError();
    if (!no_prazo) {
        *erro = -2; /* -2 = o prazo estourou (o leitor não terminou a leitura em 20 s) */
        return 0;
    }
    if (!ok) {
        if (!*erro) *erro = -1;
        return 0;
    }
    return us ? us : 1;
}

static u32 CdBusca(u32 lba)
{
    Cronometro c;
    CronoIniciar(&c);
    if (!sceCdSeek(lba)) return 0;
    if (!CdEsperar(&c)) return 0;
    u32 us = CronoUs(&c);
    return us ? us : 1;
}

static const char *NomeZona(int z) { return z == 0 ? "interna" : (z == 1 ? "media" : "externa"); }

/* ------------------------------------------------------------------ o disco de teste (DT-469)
 * Cada setor do PADRAO.BIN (tools/bancada/padrao.py, o mesmo do PS1): "PADR", o índice do setor dentro do arquivo (32 bits,
 * little-endian), 2036 bytes e o CRC32 (o do zlib, o mesmo do Bancada_Crc32) dos 2044 primeiros. Um setor trocado (índice
 * errado) ou com dado errado (CRC) é "dado errado" de verdade, coisa que um disco qualquer não permite afirmar */
static int SetorPadraoCerto(const u8 *s, u32 indice)
{
    u32 l = (u32)s[4] | ((u32)s[5] << 8) | ((u32)s[6] << 16) | ((u32)s[7] << 24);
    u32 c = (u32)s[2044] | ((u32)s[2045] << 8) | ((u32)s[2046] << 16) | ((u32)s[2047] << 24);
    return memcmp(s, "PADR", 4) == 0 && l == indice && Bancada_Crc32(0, s, 2044) == c;
}

static void LeitorPadraoLog(void)
{
    const BancadaMedidas *m = &g_Med;
    if (m->cd_padrao)
        Bancada_Log("PS2ENGINE:BANCADA PADRAO leitor: %u leituras de setor do disco de teste conferidas nas zonas (cada zona e lida 3 vezes), %u errada(s)",
                    (unsigned)m->padrao_conferidos,
                    (unsigned)m->padrao_errados);
}

/* confere os setores de um bloco lido em s_cd (n setores a partir de lba) que caem dentro do PADRAO.BIN; soma em
 * conferidos e errados e guarda o primeiro errado do disco */
static void PadraoConferir(u32 lba, u32 n, u32 *conferidos, u32 *errados)
{
    BancadaMedidas *m = &g_Med;
    if (!m->cd_padrao) return;
    for (u32 i = 0; i < n; i++) {
        u32 s = lba + i;
        if (s < m->padrao_lba || s >= m->padrao_lba + m->padrao_setores) continue;
        (*conferidos)++;
        if (!SetorPadraoCerto(s_cd + i * 2048u, s - m->padrao_lba)) {
            if (!m->padrao_errados && !m->var_padrao_errados) m->padrao_primeiro_errado = s;
            (*errados)++;
            if (*errados <= 8u) /* um disco estragado não enche o registro: os 8 primeiros */
                Bancada_Log("PS2ENGINE:BANCADA PADRAO setor %u do disco de teste com dado errado (indice %u no PADRAO.BIN)", (unsigned)s,
                        (unsigned)(s - m->padrao_lba));
        }
    }
}

/* ------------------------------------------------------------------ o leitor medido no IOP (BC6)
 * O módulo leitor_iop.irx (engines/ps2/bancada/iop, código próprio) lê e busca pelo cdvdman direto no IOP e mede com o
 * relógio do IOP: o tempo sai sem a ida e volta pelo SIF. Carregado uma vez por boot (fica residente); se não carregar ou
 * não responder, o leitor fica medido só no EE e o relatório diz "não medido no IOP". */
extern unsigned char leitor_iop_irx[];
extern unsigned int size_leitor_iop_irx;

static SifRpcClientData_t s_iop_cliente;
static int s_iop_estado, s_iop_id = -1, s_iop_ret = -1; /* estado: 0 = não tentado, 1 = pronto, -1 = falhou */
/* os buffers do RPC em linhas de cache inteiras (64 bytes): a invalidação depois da resposta não pega nada vizinho */
static union {
    LeitorIopPedido p;
    u8 linha[64];
} s_iop_tx __attribute__((aligned(64)));
static union {
    LeitorIopResposta r;
    u8 linha[64];
} s_iop_rx __attribute__((aligned(64)));

/* um pedido de RPC com prazo (a revisão de 14/11: o SifCallRpc que espera bloqueia sem prazo; um IOP travado congelava a
 * tela). O pedido sai sem esperar (SIF_RPC_M_NOWAIT) e o EE consulta o SifCheckStatRpc até o prazo. 1 = respondeu; 0 = o
 * envio falhou; -1 = o prazo estourou (o servidor do IOP é dado como perdido pelo chamador) */
int Bancada_RpcComPrazo(void *cliente, void *tx, int txs, void *rx, int rxs, u32 prazo_ms)
{
    SifRpcClientData_t *cd = (SifRpcClientData_t *)cliente;
    if (SifCallRpc(cd, 0, SIF_RPC_M_NOWAIT, tx, txs, rx, rxs, NULL, NULL) < 0) return 0;
    u64 t0 = GetTimerSystemTime();
    while (SifCheckStatRpc(cd)) {
        if ((GetTimerSystemTime() - t0) * 2u / BANCADA_CICLOS_POR_MS > prazo_ms) return -1;
    }
    InvalidDCache(rx, (u8 *)rx + rxs - 1);
    return 1;
}

/* um pedido ao IOP; NULL se o RPC falhou ou passou do prazo (o IOP tem 20 s + 2 s por comando do leitor; aqui 30 s) */
static const LeitorIopResposta *LeitorIop_Chamar(u32 funcao, u32 lba, u32 setores, u32 trycount)
{
    if (s_iop_estado == -2) return NULL; /* um pedido anterior passou do prazo: o servidor não é mais chamado */
    s_iop_tx.p.funcao = funcao;
    s_iop_tx.p.lba = lba;
    s_iop_tx.p.setores = setores;
    s_iop_tx.p.trycount = trycount;
    memset(&s_iop_rx, 0, sizeof s_iop_rx);
    FlushCache(0);
    int r = Bancada_RpcComPrazo(&s_iop_cliente, &s_iop_tx, sizeof s_iop_tx, &s_iop_rx, sizeof s_iop_rx, 30000u);
    if (r < 0) {
        s_iop_estado = -2;
        Bancada_Log("PS2ENGINE:BANCADA LEITORIOP o IOP nao respondeu em 30 s (pedido %u): o modulo deixa de ser usado nesta execucao", (unsigned)funcao);
    }
    return r == 1 ? &s_iop_rx.r : NULL;
}

static int LeitorIop_Iniciar(void)
{
    if (s_iop_estado) return s_iop_estado == 1;
    s_iop_estado = -1;
    s_iop_ret = -1;
    s_iop_id = SifExecModuleBuffer(leitor_iop_irx, size_leitor_iop_irx, 0, NULL, &s_iop_ret);
    if (s_iop_id < 0 || s_iop_ret != 0) return 0; /* 0 = MODULE_RESIDENT_END: o módulo ficou */
    /* o servidor sobe numa thread do IOP: o bind tenta por até 1 s */
    Cronometro c;
    CronoIniciar(&c);
    memset(&s_iop_cliente, 0, sizeof s_iop_cliente);
    for (;;) {
        if (SifBindRpc(&s_iop_cliente, LEITOR_IOP_RPC, 0) < 0) return 0;
        if (s_iop_cliente.server) break;
        if (CronoLer(&c) > 1000ull * BANCADA_CICLOS_POR_MS) return 0;
        u32 a = Bancada_Ciclos();
        while (Bancada_Ciclos() - a < BANCADA_CICLOS_POR_MS) {
        }
    }
    const LeitorIopResposta *r = LeitorIop_Chamar(LEITOR_IOP_PING, 0, 0, 0);
    if (!r || r->ok != 1 || r->versao != LEITOR_IOP_VERSAO) return 0;
    s_iop_estado = 1;
    return 1;
}

/* uma leitura no IOP: o tempo em us (0 se falhou), o erro (-2 = o prazo estourou) e a assinatura */
static u32 LeitorIop_Ler(u32 lba, int n, int *erro, u32 *assinatura)
{
    const LeitorIopResposta *r = LeitorIop_Chamar(LEITOR_IOP_LER, lba, (u32)n, 0);
    *assinatura = 0;
    if (!r) {
        *erro = -1;
        return 0;
    }
    if (r->ok == -2) g_Med.cd_prazos++;
    *erro = r->ok == -2 ? -2 : (r->ok == 1 ? 0 : (r->erro ? r->erro : -1));
    if (r->ok != 1) return 0;
    *assinatura = r->assinatura;
    return r->us ? r->us : 1;
}

static u32 LeitorIop_Buscar(u32 lba)
{
    const LeitorIopResposta *r = LeitorIop_Chamar(LEITOR_IOP_BUSCAR, lba, 0, 0);
    if (!r || r->ok != 1) {
        if (r && r->ok == -2) g_Med.cd_prazos++;
        return 0;
    }
    return r->us ? r->us : 1;
}

/* BC18: a RAM livre do IOP, testada pelo próprio módulo do IOP (o leitor_iop.irx: TestarRam). Uma chamada só (~1 s) */
int Sonda_IopRamPasso(int modo)
{
    (void)modo;
    BancadaMedidas *m = &g_Med;
    m->iop_ram_feita = 1;
    if (!LeitorIop_Iniciar()) {
        Bancada_Log("PS2ENGINE:BANCADA IOPRAM nao medida: o modulo do IOP nao respondeu (id=%d ret=%d)", s_iop_id, s_iop_ret);
        return 1;
    }
    const LeitorIopResposta *r = LeitorIop_Chamar(LEITOR_IOP_RAM, 0, 0, 0);
    if (!r || r->ok != 1) {
        Bancada_Log("PS2ENGINE:BANCADA IOPRAM nao medida: %s", r ? "pouca memoria livre no IOP (menos de 320 KB)" : "o pedido ao IOP falhou");
        return 1;
    }
    m->iop_ram_medida = 1;
    m->iop_ram_kb = r->kb;
    m->iop_ram_livre_kb = r->livre_kb;
    m->iop_ram_erros = (u32)r->erro;
    m->iop_ram_primeiro = r->primeiro;
    m->iop_ram_base = r->base;
    m->iop_ram_us = r->us;
    if (m->iop_ram_erros)
        Bancada_Log("PS2ENGINE:BANCADA IOPRAM FAIL %u KB testados de %u KB livres no IOP: %u palavra(s) errada(s), a primeira no endereco 0x%X",
                    (unsigned)m->iop_ram_kb, (unsigned)m->iop_ram_livre_kb, (unsigned)m->iop_ram_erros, (unsigned)(m->iop_ram_base + m->iop_ram_primeiro));
    else
        Bancada_Log("PS2ENGINE:BANCADA IOPRAM OK %u KB testados de %u KB livres no IOP (do endereco 0x%X), 0 erro(s), %u ms", (unsigned)m->iop_ram_kb,
                    (unsigned)m->iop_ram_livre_kb, (unsigned)m->iop_ram_base, (unsigned)(m->iop_ram_us / 1000u));
    return 1;
}

/* as buscas longas e uma leitura de cada zona medidas no IOP; a assinatura comparada com a 1ª passada (conta como mais
 * uma releitura) */
static void LeitorIop_Medir(void)
{
    BancadaMedidas *m = &g_Med;
    m->cd_iop_feito = 1;
    int pronto = LeitorIop_Iniciar();
    m->cd_iop_id = s_iop_id;
    m->cd_iop_ret = s_iop_ret;
    if (!pronto) {
        Bancada_Log("PS2ENGINE:BANCADA LEITORIOP nao medido: o modulo do IOP nao respondeu (id=%d ret=%d)", s_iop_id, s_iop_ret);
        return;
    }
    m->cd_iop_medido = 1;
    m->cd_iop_passo_us = LEITOR_IOP_PASSO_US;
    LeitorIop_Buscar(m->zona[0].lba);
    if (m->cd_setores) {
        m->cd_iop_busca_ida = LeitorIop_Buscar(m->zona[2].lba);
        m->cd_iop_busca_volta = LeitorIop_Buscar(m->zona[0].lba);
    }
    Bancada_Log("PS2ENGINE:BANCADA LEITORIOP busca ida=%u us volta=%u us no IOP (no EE: %u e %u us)", (unsigned)m->cd_iop_busca_ida,
                (unsigned)m->cd_iop_busca_volta, (unsigned)m->cd_us_busca_ida, (unsigned)m->cd_us_busca_volta);
    for (int z = 0; z < 3; z++) {
        BancadaZona *zn = &m->zona[z];
        if (!zn->medida) continue;
        int e = 0;
        u32 a = 0;
        /* longe antes: o bloco sai do buffer do leitor */
        if (m->cd_setores) LeitorIop_Ler(m->zona[z == 0 ? 2 : 0].lba, 1, &e, &a);
        else LeitorIop_Ler(zn->lba + 4096u, 1, &e, &a);
        zn->us_iop = LeitorIop_Ler(zn->lba, zn->setores, &zn->erro_iop, &a);
        zn->diverge_iop = zn->us_iop && a != zn->crc1;
        if (zn->erro_iop) m->cd_erros_leitura++;
        if (zn->us_iop) m->cd_blocos_duplos++;
        if (zn->diverge_iop) m->cd_blocos_divergentes++;
        Bancada_Log("PS2ENGINE:BANCADA LEITORIOP zona=%s %u us/setor no IOP (no EE: mediana %u us/setor) erro=%d assinatura %s", NomeZona(z),
                    (unsigned)(zn->us_iop / (u32)zn->setores), (unsigned)Bancada_ZonaMediana(zn), zn->erro_iop,
                    !zn->us_iop ? "nao lida" : (zn->diverge_iop ? "DIFERENTE" : "igual"));
    }
    /* BC23: as camadas do DVD (sceCdReadDvdDualInfo no IOP). Num DVD de 2 camadas: a busca que atravessa da camada 0
     * para a 1 (do setor l1 - 1024 ao l1 + 64) contra uma busca da mesma distância só na camada 0 (de l1 - 2112 a
     * l1 - 1024), e uma leitura de 64 setores no começo da camada 1. Um laser que acha uma camada e não a outra aparece aqui */
    if (m->cd_tipo != SCECdPS2DVD && m->cd_tipo != SCECdDVDV) {
        Bancada_Log("PS2ENGINE:BANCADA DVDCAMADAS nao se aplica: o disco no leitor nao e DVD (tipo %d)", m->cd_tipo);
        return;
    }
    const LeitorIopResposta *c = LeitorIop_Chamar(LEITOR_IOP_CAMADAS, 0, 0, 0);
    m->dvd_camadas_lidas = c && c->ok == 1;
    if (!m->dvd_camadas_lidas) {
        Bancada_Log("PS2ENGINE:BANCADA DVDCAMADAS nao lidas (o sceCdReadDvdDualInfo falhou)");
        return;
    }
    m->dvd_dupla = (int)c->kb;
    m->dvd_l1 = c->base;
    /* sem limitar pelo tamanho do PVD: no DVD9 do PS2 o PVD da camada 0 dá só o tamanho dela, e a camada 1 começa logo
     * depois desse fim (a revisão de 14/11) */
    if (!m->dvd_dupla || m->dvd_l1 < 4096u) {
        Bancada_Log("PS2ENGINE:BANCADA DVDCAMADAS %s", m->dvd_dupla ? "2 camadas, mas o inicio da camada 1 nao serve para o teste" : "uma camada so");
        return;
    }
    LeitorIop_Buscar(m->dvd_l1 - 2112u);
    m->dvd_busca_ref_us = LeitorIop_Buscar(m->dvd_l1 - 1024u);
    m->dvd_troca_us = LeitorIop_Buscar(m->dvd_l1 + 64u);
    int e = 0;
    u32 a = 0;
    m->dvd_l1_us = LeitorIop_Ler(m->dvd_l1, LEITOR_BLOCO, &e, &a);
    m->dvd_l1_erro = e;
    if (e) m->cd_erros_leitura++;
    Bancada_Log("PS2ENGINE:BANCADA DVDCAMADAS 2 camadas: a camada 1 comeca no setor %u; a troca de camada levou %u us (a mesma distancia na "
                "camada 0: %u us); 64 setores no comeco da camada 1 em %u us, erro=%d",
                (unsigned)m->dvd_l1, (unsigned)m->dvd_troca_us, (unsigned)m->dvd_busca_ref_us, (unsigned)m->dvd_l1_us, e);
}

/* uma passada numa zona: lê o bloco e guarda o tempo, o erro e o CRC */
/* uma passada (1, 2 ou 3) numa zona: lê o bloco e guarda o tempo, o erro e o CRC; a 2ª e a 3ª comparam com a 1ª */
static void CdPassada(int z, int passada)
{
    BancadaZona *zn = &g_Med.zona[z];
    int erro = 0;
    u32 us = CdLer(zn->lba, zn->setores, &erro);
    u32 crc = us ? Assinatura(s_cd, (u32)zn->setores * 2048u) : 0;
    if (us) PadraoConferir(zn->lba, (u32)zn->setores, &g_Med.padrao_conferidos, &g_Med.padrao_errados);
    if (passada == 1) {
        zn->us_leitura = us;
        zn->erro1 = erro;
        zn->crc1 = crc;
        zn->medida = us != 0;
    } else if (passada == 2) {
        zn->us_leitura2 = us;
        zn->erro2 = erro;
        zn->crc2 = crc;
        zn->dupla = us != 0 && zn->us_leitura != 0;
        if (zn->dupla) {
            g_Med.cd_blocos_duplos++;
            if (zn->crc1 != zn->crc2) g_Med.cd_blocos_divergentes++;
        }
    } else {
        zn->us_leitura3 = us;
        zn->erro3 = erro;
        zn->crc3 = crc;
        zn->tripla = us != 0 && zn->us_leitura != 0;
        if (zn->tripla) {
            g_Med.cd_blocos_duplos++;
            if (zn->crc1 != zn->crc3) g_Med.cd_blocos_divergentes++;
        }
    }
    if (erro) g_Med.cd_erros_leitura++;
    Bancada_Log("PS2ENGINE:BANCADA LEITOR zona=%s passada=%d lba=%u setores=%d tempo=%u us (%u us/setor) erro=%d crc=%08X", NomeZona(z), passada,
                (unsigned)zn->lba, zn->setores, (unsigned)us, (unsigned)(us / (u32)zn->setores), erro, (unsigned)crc);
}

/* a mediana do tempo por setor de uma zona (das passadas feitas: 1, 2 ou 3), em us */
u32 Bancada_ZonaMediana(const BancadaZona *zn)
{
    u32 v[3];
    int n = 0;
    if (zn->medida) v[n++] = zn->us_leitura / (u32)zn->setores;
    if (zn->dupla) v[n++] = zn->us_leitura2 / (u32)zn->setores;
    if (zn->tripla) v[n++] = zn->us_leitura3 / (u32)zn->setores;
    if (n == 0) return 0;
    if (n == 1) return v[0];
    if (n == 2) return (v[0] + v[1]) / 2u;
    u32 a = v[0], b = v[1], c = v[2];
    return a > b ? (b > c ? b : (a > c ? c : a)) : (a > c ? a : (b > c ? c : b));
}

int Sonda_LeitorPasso(int modo, u32 novos)
{
    BancadaMedidas *m = &g_Med;
    switch (s_cd_passo) {
    case 0: { /* há disco? */
        /* H7: o 1º comando S do leitor nesta sonda diz antes onde está (o case 0 se repete enquanto espera o disco: só uma
         * vez por sessão, pelo s_cd_avisou, zerado no Sondas_Reiniciar) */
        if (!s_cd_avisou) {
            s_cd_avisou = 1;
            Bancada_PassoAgora("Leitor: perguntando ao leitor o estado e o tipo do disco...");
        }
        m->cd_status_tampa = sceCdStatus();
        m->cd_tipo = sceCdGetDiskType();
        if (m->cd_tipo == SCECdNODISC || (m->cd_status_tampa >= 0 && (m->cd_status_tampa & SCECdStatShellOpen))) {
            Sonda_DefinirMensagem("Não há disco no leitor (ou a tampa está aberta).\nColoque um disco qualquer (original ou gravado), feche e aperte X.\nCÍRCULO = pular o leitor.");
#ifdef BANCADA_TESTE
            novos |= PAD_CIRCLE;
#endif
            if (novos & PAD_CIRCLE) {
                m->cd_sem_disco = 1;
                m->cd_medido = 0;
                Bancada_Log("PS2ENGINE:BANCADA LEITOR SEM_DISCO o tecnico pulou (nao medido)");
                s_cd_passo = 0;
                return 1;
            }
            return 0; /* o X só repete a pergunta: o laço volta aqui e confere de novo */
        }
        s_cd_passo = 1;
        return 0;
    }
    case 1: { /* do sceCdStandby até o disco pronto (o motor girando e o foco achado) */
        Sonda_DefinirMensagem("Leitor: girando o disco e achando o foco...");
        Cronometro c;
        CronoIniciar(&c);
        if (sceCdStandby()) CdEsperar(&c);
        int pronto = 0;
        /* até 20 s, medido no u64 (o Count dá a volta em 14,56 s: a diferença simples saía pequena no laser fraco) */
        while (!pronto && CronoLer(&c) < (u64)CD_PRAZO_MS * BANCADA_CICLOS_POR_MS) {
            pronto = sceCdDiskReady(1) == SCECdComplete;
            if (!pronto) {
                u32 a = Bancada_Ciclos();
                while (Bancada_Ciclos() - a < 10u * BANCADA_CICLOS_POR_MS) {
                }
            }
        }
        m->cd_us_pronto = CronoUs(&c);
        m->cd_tipo = sceCdGetDiskType();
        s_cd_quadros = 0;
        s_cd_passo = pronto ? 2 : 9;
        if (!pronto) Bancada_Log("PS2ENGINE:BANCADA LEITOR nao ficou pronto em %u ms (tipo %d)", (unsigned)(m->cd_us_pronto / 1000u), m->cd_tipo);
        return 0;
    }
    case 2: { /* o tipo do disco (sai do "detectando") */
        m->cd_tipo = sceCdGetDiskType();
        if (m->cd_tipo >= SCECdDETCT && m->cd_tipo <= SCECdDETCTDVDD) {
            Sonda_DefinirMensagem("Leitor: identificando o disco...");
            if (++s_cd_quadros < 600) return 0;
        }
        /* um disco que o console RECUSA (IllegalMedia: gravado sem desbloqueio, ou de outra região) não é defeito do laser:
         * o leitor fica "não medido" e a tela pede um original, como o CD de música (M9) */
        if (m->cd_tipo == SCECdIllegalMedia) {
            Sonda_DefinirMensagem("O console recusou este disco (gravado ou de outra região).\nUse um disco ORIGINAL da região do console e aperte X.\nCÍRCULO = pular o leitor.");
#ifdef BANCADA_TESTE
            novos |= PAD_CIRCLE;
#endif
            if (novos & PAD_CROSS) {
                s_cd_passo = 0;
                return 0;
            }
            if (novos & PAD_CIRCLE) {
                m->cd_medido = 0;
                m->cd_disco_recusado = 1;
                Bancada_Log("PS2ENGINE:BANCADA LEITOR DISCO_RECUSADO o tecnico pulou (nao medido: o console recusou o disco)");
                s_cd_passo = 0;
                return 1;
            }
            return 0;
        }
        if (m->cd_tipo == SCECdUNKNOWN || (m->cd_tipo >= SCECdDETCT && m->cd_tipo <= SCECdDETCTDVDD)) {
            s_cd_passo = 9;
            return 0;
        }
        /* um CD de música não tem setores de dados de 2048 bytes: toda leitura falharia e o laudo culparia o laser (achado
         * M2, 13/11). O leitor fica "não medido" e a tela pede um disco de dados */
        if (m->cd_tipo == SCECdCDDA) {
            Sonda_DefinirMensagem("Este disco é de música (CD de áudio): não serve para o teste.\nTroque por um disco de dados (jogo, CD ou DVD gravado) e aperte X.\nCÍRCULO = pular o leitor.");
#ifdef BANCADA_TESTE
            novos |= PAD_CIRCLE;
#endif
            if (novos & PAD_CROSS) {
                s_cd_passo = 0;
                return 0;
            }
            if (novos & PAD_CIRCLE) {
                m->cd_medido = 0;
                m->cd_disco_audio = 1;
                Bancada_Log("PS2ENGINE:BANCADA LEITOR DISCO_DE_AUDIO o tecnico pulou (nao medido: CD de musica nao tem setores de dados)");
                s_cd_passo = 0;
                return 1;
            }
            return 0;
        }
        /* o tamanho pelo PVD do ISO9660 (setor 16): "CD001" no byte 1 e o tamanho do volume no byte 80 */
        int erro = 0;
        m->cd_setores = 0;
        if (CdLer(16, 1, &erro) && memcmp(s_cd + 1, "CD001", 5) == 0)
            m->cd_setores = (u32)s_cd[80] | ((u32)s_cd[81] << 8) | ((u32)s_cd[82] << 16) | ((u32)s_cd[83] << 24);
        /* as camadas do DVD são lidas depois, pelo módulo próprio do IOP (BC23, dvd_dupla): o libcdvd do EE do ps2sdk não
         * traz o sceCdReadDvdDualInfo. O campo cd_dvd_duplo, que ficava sempre em -1, saiu (a revisão de 14/11, H6) */
        if (m->cd_setores < 256u) m->cd_setores = 0; /* sem PVD que preste: só a zona interna, a partir do setor 512 */
        /* DT-469: o disco de teste (a BANCADA_PS2.iso tem o PADRAO.BIN na raiz). A pasta raiz é lida pelo CdLer (com o
         * prazo de 20 s), e não pelo sceCdSearchFile, um RPC ao cdvdfsv sem prazo (a revisão de 14/11): o registro da raiz
         * fica no PVD (byte 156: o setor no byte 2 e o tamanho no byte 10, little-endian, ECMA-119) */
        m->cd_padrao = 0;
        if (m->cd_setores) {
            u32 raiz = (u32)s_cd[158] | ((u32)s_cd[159] << 8) | ((u32)s_cd[160] << 16) | ((u32)s_cd[161] << 24);
            u32 tam_raiz = (u32)s_cd[166] | ((u32)s_cd[167] << 8) | ((u32)s_cd[168] << 16) | ((u32)s_cd[169] << 24);
            int n_raiz = (int)((tam_raiz + 2047u) / 2048u);
            if (n_raiz > 4) n_raiz = 4; /* a raiz da ISO da bancada cabe num setor */
            if (raiz && raiz < m->cd_setores && n_raiz > 0 && CdLer(raiz, n_raiz, &erro)) {
                const u8 *d = s_cd, *fim = s_cd + n_raiz * 2048;
                while (d < fim) {
                    if (d[0] == 0) { /* fim dos registros deste setor: o próximo começa no setor seguinte */
                        d = s_cd + ((d - s_cd) / 2048 + 1) * 2048;
                        continue;
                    }
                    if (d[32] == 12 && memcmp(d + 33, "PADRAO.BIN;1", 12) == 0) {
                        u32 lba = (u32)d[2] | ((u32)d[3] << 8) | ((u32)d[4] << 16) | ((u32)d[5] << 24);
                        u32 tam = (u32)d[10] | ((u32)d[11] << 8) | ((u32)d[12] << 16) | ((u32)d[13] << 24);
                        if (tam >= 2048u) {
                            m->cd_padrao = 1;
                            m->padrao_lba = lba;
                            m->padrao_setores = tam / 2048u;
                        }
                        break;
                    }
                    d += d[0];
                }
            }
        }
        Bancada_Log("PS2ENGINE:BANCADA PADRAO %s", m->cd_padrao ? "o disco de teste (PADRAO.BIN) esta no leitor" : "o disco no leitor nao e o de teste: so as releituras comparadas");
        u32 tam = m->cd_setores ? m->cd_setores : 1024u;
        /* as zonas: perto do começo (depois do sistema de arquivos), no meio e perto do fim (antes da área final) */
        m->zona[0].lba = tam >= 8192u ? 1024u : tam / 8u;
        m->zona[1].lba = tam / 2u - LEITOR_BLOCO / 2u;
        m->zona[2].lba = tam >= 8192u ? tam - 512u : tam - LEITOR_BLOCO - tam / 16u;
        for (int z = 0; z < 3; z++) m->zona[z].setores = LEITOR_BLOCO;
        if (!m->cd_setores) m->zona[2].medida = m->zona[1].medida = 0;
        s_cd_passo = 3;
        return 0;
    }
    case 3: { /* a busca longa ida e volta; e o modo jogo do OPL */
        Sonda_DefinirMensagem("Leitor: busca longa (do começo ao fim do disco e de volta)...");
        CdBusca(m->zona[0].lba);
        m->cd_us_busca_ida = CdBusca(m->zona[2].lba);
        m->cd_us_busca_volta = CdBusca(m->zona[0].lba);
        Bancada_Log("PS2ENGINE:BANCADA LEITOR tipo=%d setores=%u pronto=%u ms busca_ida=%u us busca_volta=%u us", m->cd_tipo,
                    (unsigned)m->cd_setores, (unsigned)(m->cd_us_pronto / 1000u), (unsigned)m->cd_us_busca_ida,
                    (unsigned)m->cd_us_busca_volta);
        /* aberta como ISO pelo OPL: o OPL desvia o CDVD para o pendrive/HD/rede, e a "busca" de ponta a ponta do disco
         * vira um acesso a arquivo: menos de 2 ms ida e volta (um leitor de verdade leva dezenas a centenas de ms) */
        /* as duas buscas MEDIDAS (o CdBusca devolve 0 na falha): um carrinho travado dava 0 + 0 < 2 ms e desligava o leitor
         * como se fosse o OPL, e o defeito sumia do laudo (M8) */
        if (m->origem_tipo == ORIGEM_DISCO && m->cd_setores && m->cd_us_busca_ida && m->cd_us_busca_volta &&
            m->cd_us_busca_ida + m->cd_us_busca_volta < 2000u) {
            m->modo_jogo_opl = 1;
            snprintf(m->modo_jogo_motivo, sizeof m->modo_jogo_motivo, "aberta por cdrom0: e a busca de ponta a ponta levou %u us (um leitor real leva dezenas de ms)",
                     (unsigned)(m->cd_us_busca_ida + m->cd_us_busca_volta));
            m->cd_medido = -1;
            Bancada_Log("PS2ENGINE:BANCADA MODOJOGO OPL: sonda do leitor desligada (%s)", m->modo_jogo_motivo);
            s_cd_passo = 0;
            return 1;
        }
        s_cd_zona = 0;
        s_cd_passo = 4;
        return 0;
    }
    case 4: /* a 1ª passada nas três zonas */
        if (s_cd_zona < 3) {
            if (s_cd_zona > 0 && !m->cd_setores) {
                s_cd_zona = 3;
                return 0;
            }
            Sonda_DefinirMensagem("Leitor: lendo a zona %s (1ª passada)...", NomeZona(s_cd_zona));
            CdPassada(s_cd_zona, 1);
            s_cd_zona++;
            return 0;
        }
        /* a 2ª passada (dupla leitura) nas três zonas em todos os modos (o Rápido fazia só a externa: BC9). Antes de cada
         * uma, uma leitura longe tira o bloco do cache do leitor */
        s_cd_zona = 0;
        if (!m->cd_setores) s_cd_zona = 0;
        s_cd_passo = 5;
        return 0;
    case 5:
        if (s_cd_zona < 3 && (m->cd_setores || s_cd_zona == 0)) {
            Sonda_DefinirMensagem("Leitor: dupla leitura com CRC na zona %s...", NomeZona(s_cd_zona));
            int erro = 0, longe = s_cd_zona == 0 ? 2 : 0;
            if (!m->cd_setores) longe = -1;
            if (longe >= 0) CdLer(m->zona[longe].lba, 1, &erro);
            else CdLer(m->zona[0].lba + 4096u, 1, &erro);
            CdPassada(s_cd_zona, s_cd_terceira ? 3 : 2);
            s_cd_zona++;
            if (!m->cd_setores) s_cd_zona = 3;
            return 0;
        }
        /* a 3ª passada nas três zonas, em todos os modos (BC9): a mediana dos tempos e mais uma comparação de CRC */
        if (!s_cd_terceira) {
            s_cd_terceira = 1;
            s_cd_zona = 0;
            return 0;
        }
        s_cd_terceira = 0;
        /* todos os modos (BC9): uma leitura de cada zona com o mínimo de retentativas (trycount 1), o erro que as
         * retentativas escondem */
        if (!m->cd_tentativa_feita) {
            s_cd_trycount = 1;
            for (int z = 0; z < 3; z++) {
                if (!m->zona[z].medida) continue;
                int e = 0;
                u32 us = CdLer(m->zona[z].lba, m->zona[z].setores, &e);
                m->cd_tentativa_lidas++;
                if (e || !us) m->cd_tentativa_erros++;
                else if (Assinatura(s_cd, (u32)m->zona[z].setores * 2048u) != m->zona[z].crc1) m->cd_tentativa_divergentes++;
            }
            s_cd_trycount = 0;
            m->cd_tentativa_feita = 1;
            Bancada_Log("PS2ENGINE:BANCADA SEMRETENTATIVA %d bloco(s) com trycount 1: %d erro(s), %d com assinatura diferente", m->cd_tentativa_lidas,
                        m->cd_tentativa_erros, m->cd_tentativa_divergentes);
        }
        /* BC6, todos os modos: as buscas e uma leitura de cada zona medidas no IOP (sem o SIF no meio) */
        if (!m->cd_iop_feito) {
            Sonda_DefinirMensagem("Leitor: medindo no IOP (sem o SIF no meio)...");
            LeitorIop_Medir();
        }
        /* o Geral termina com o mapa da superfície (só com o tamanho do disco conhecido) */
        if (modo != MODO_RAPIDO && m->cd_setores >= 1024u && m->mapa_n == 0) {
            s_cd_passo = 6;
            return 0;
        }
        m->cd_medido = 1;
        LeitorPadraoLog();
        Bancada_Log("PS2ENGINE:BANCADA LEITOR %s dupla leitura em %d bloco(s): %d divergente(s); %d leitura(s) com erro",
                    m->cd_blocos_divergentes || m->cd_erros_leitura || m->padrao_errados ? "AVISO" : "OK", m->cd_blocos_duplos, m->cd_blocos_divergentes,
                    m->cd_erros_leitura);
        s_cd_passo = 0;
        return 1;
    case 6: /* o mapa da superfície: 4 pontos por quadro, do começo ao fim do disco */
        for (int k = 0; k < 4 && m->mapa_n < MAPA_PONTOS; k++) {
            int i = m->mapa_n;
            u32 util = m->cd_setores - 2u * MAPA_SETORES - 32u;
            u32 lba = 16u + (u32)(((u64)util * (u64)i) / (u64)(MAPA_PONTOS - 1));
            int e1 = 0, e2 = 0;
            m->mapa_lba[i] = lba;
            m->mapa_us_busca[i] = CdLer(lba, MAPA_SETORES, &e1);
            m->mapa_us_seq[i] = CdLer(lba + MAPA_SETORES, MAPA_SETORES, &e2);
            m->mapa_erro[i] = (unsigned char)((e1 ? 1 : 0) | (e2 ? 2 : 0) | (!m->mapa_us_busca[i] || !m->mapa_us_seq[i] ? 4 : 0));
            if (m->mapa_erro[i]) m->cd_erros_leitura++;
            m->mapa_n++;
        }
        Sonda_DefinirMensagem("Leitor: mapa da superfície, ponto %d de %d (do centro para a borda)...", m->mapa_n, MAPA_PONTOS);
        if (m->mapa_n < MAPA_PONTOS) return 0;
        {
            u32 mn = 0xFFFFFFFFu, mx = 0;
            int ruins = 0;
            for (int i = 0; i < m->mapa_n; i++) {
                if (m->mapa_erro[i]) {
                    ruins++;
                    continue;
                }
                if (m->mapa_us_seq[i] < mn) mn = m->mapa_us_seq[i];
                if (m->mapa_us_seq[i] > mx) mx = m->mapa_us_seq[i];
            }
            Bancada_Log("PS2ENGINE:BANCADA MAPA %d pontos de %u setores: leitura sequencial de %d setores entre %u e %u us, %d ponto(s) com erro",
                        m->mapa_n, (unsigned)m->cd_setores, MAPA_SETORES, (unsigned)(ruins == m->mapa_n ? 0 : mn), (unsigned)mx, ruins);
        }
        m->cd_medido = 1;
        LeitorPadraoLog();
        Bancada_Log("PS2ENGINE:BANCADA LEITOR %s releituras em %d bloco(s): %d divergente(s); %d leitura(s) com erro",
                    m->cd_blocos_divergentes || m->cd_erros_leitura || m->padrao_errados ? "AVISO" : "OK", m->cd_blocos_duplos, m->cd_blocos_divergentes,
                    m->cd_erros_leitura);
        s_cd_passo = 0;
        return 1;
    case 9: /* o disco não ficou pronto ou não foi identificado */
        m->cd_medido = 1;
        m->cd_erros_leitura++;
        Bancada_Log("PS2ENGINE:BANCADA LEITOR o disco nao foi identificado (tipo %d) em %u ms", m->cd_tipo, (unsigned)(m->cd_us_pronto / 1000u));
        s_cd_passo = 0;
        return 1;
    }
    (void)s_cd_pergunta;
    return 1;
}

/* ------------------------------------------------------------------ a bandeja das FAT (BC24)
 * O comando do leitor que abre e fecha a bandeja (sceCdTrayReq: o mesmo efeito do botão), com o tempo até a tampa abrir
 * (o bit "tampa aberta" do sceCdStatus), até fechar e até o disco ficar pronto de novo. Correia gasta e motor fraco
 * aparecem como tempo longo ou bandeja que não chega. Só nas FAT (os Slim têm a tampa de mola, sem motor). Guiado: o
 * técnico tira a mão e aperta X. No gate é pulada (o PCSX2 tiraria o disco que as sessões seguintes usam) */
static int s_ban_passo;
static u64 s_ban_t0;

static u32 BanMs(void) { return (u32)((GetTimerSystemTime() - s_ban_t0) * 2u / BANCADA_CICLOS_POR_MS); }
static int TampaAberta(void)
{
    int s = sceCdStatus();
    return s >= 0 && (s & SCECdStatShellOpen);
}

int Sonda_BandejaPasso(int modo, u32 novos)
{
    (void)modo;
    BancadaMedidas *m = &g_Med;
    u32 chk = 0;
    switch (s_ban_passo) {
    case 0:
        if (m->familia >= 0 && strstr(g_BancadaFamilias[m->familia].id, "slim")) {
            m->ban_resultado = 4;
            Bancada_Log("PS2ENGINE:BANCADA BANDEJA nao se aplica: o Slim tem a tampa de mola, sem motor");
            Sonda_FimComo(SONDA_NAO_SE_APLICA);
            return 1;
        }
        Sonda_DefinirMensagem("Bandeja: a bandeja vai ABRIR e FECHAR sozinha (o mesmo comando do botão).\nTire a mão da frente e aperte X.   "
                              "TRIÂNGULO = pular");
#ifdef BANCADA_TESTE
        novos |= PAD_TRIANGLE;
#endif
        if (novos & PAD_TRIANGLE) {
            m->ban_resultado = 3;
            Bancada_Log("PS2ENGINE:BANCADA BANDEJA pulada pelo tecnico");
            Sonda_FimComo(SONDA_PULADA);
            return 1;
        }
        if (!(novos & PAD_CROSS)) return 0;
        Bancada_PassoAgora("Bandeja: mandando abrir (comando ao leitor)..."); /* H7 */
        s_ban_t0 = GetTimerSystemTime();
        sceCdTrayReq(SCECdTrayOpen, &chk);
        s_ban_passo = 1;
        return 0;
    case 1:
        Sonda_DefinirMensagem("Bandeja: abrindo...");
        if (TampaAberta()) {
            m->ban_abrir_ms = BanMs();
            s_ban_t0 = GetTimerSystemTime();
            sceCdTrayReq(SCECdTrayClose, &chk);
            s_ban_passo = 2;
        } else if (BanMs() > 10000u) {
            m->ban_resultado = 2;
            Bancada_Log("PS2ENGINE:BANCADA BANDEJA NAO ABRIU em 10 s");
            s_ban_passo = 0;
            return 1;
        }
        return 0;
    case 2:
        Sonda_DefinirMensagem("Bandeja: fechando...");
        if (!TampaAberta()) {
            m->ban_fechar_ms = BanMs();
            s_ban_t0 = GetTimerSystemTime();
            s_ban_passo = 3;
        } else if (BanMs() > 10000u) {
            m->ban_resultado = 2;
            Bancada_Log("PS2ENGINE:BANCADA BANDEJA abriu em %u ms e NAO FECHOU em 10 s", (unsigned)m->ban_abrir_ms);
            s_ban_passo = 0;
            return 1;
        }
        return 0;
    default:
        Sonda_DefinirMensagem("Bandeja: esperando o disco ficar pronto de novo...");
        int pronto = sceCdDiskReady(1) == SCECdComplete;
        if (pronto || BanMs() > 20000u) {
            m->ban_pronto_ms = BanMs();
            /* 5 = fechou, mas o disco não ficou pronto em 20 s (o laser não reconheceu o disco: a revisão de 14/11) */
            m->ban_resultado = pronto ? 1 : 5;
            Bancada_Log("PS2ENGINE:BANCADA BANDEJA abriu em %u ms, fechou em %u ms, disco %s %u ms", (unsigned)m->ban_abrir_ms,
                        (unsigned)m->ban_fechar_ms, pronto ? "pronto em" : "NAO FICOU PRONTO em", (unsigned)m->ban_pronto_ms);
            s_ban_passo = 0;
            return 1;
        }
        return 0;
    }
}

/* ------------------------------------------------------------------ o leitor quente (depois da carga) */

void Sonda_LeitorQuente(void)
{
    BancadaMedidas *m = &g_Med;
    if (m->cd_medido != 1) return;
    for (int z = 0; z < 3; z++) {
        BancadaZona *zn = &m->zona[z];
        if (!zn->medida) continue;
        int e = 0;
        CdLer(m->zona[z == 0 ? 2 : 0].lba, 1, &e); /* longe antes: o bloco sai do buffer do leitor */
        zn->us_quente = CdLer(zn->lba, zn->setores, &zn->erro_quente);
        zn->diverge_quente = zn->us_quente && Assinatura(s_cd, (u32)zn->setores * 2048u) != zn->crc1;
        if (zn->erro_quente) m->cd_erros_leitura++;
        if (zn->us_quente) m->cd_blocos_duplos++; /* a releitura quente conta no total (o "X de Y" nunca passa de Y: B12) */
        if (zn->diverge_quente) m->cd_blocos_divergentes++;
        Bancada_Log("PS2ENGINE:BANCADA LEITORQUENTE zona=%s %u us/setor (frio: mediana %u us/setor) erro=%d assinatura %s", NomeZona(z),
                    (unsigned)(zn->us_quente / (u32)zn->setores), (unsigned)Bancada_ZonaMediana(zn), zn->erro_quente, zn->diverge_quente ? "DIFERENTE" : "igual");
    }
}

/* ------------------------------------------------------------------ reiniciar (a cada fila nova) */

/* ------------------------------------------------------------------ a varredura completa do disco (BC10)
 * Lê todos os setores do disco (o tamanho pelo PVD que o Leitor já leu), em blocos de 32 setores (64 KB), com as
 * retentativas normais do leitor e o prazo de 20 s por comando. Um bloco que falha é relido setor a setor: o que não lê
 * nem sozinho é "ilegível". Um bloco que leva mais de 4 vezes a mediana dos 31 anteriores é "lento" (o leitor insistiu
 * ali). Só leitura: o esforço é o de jogar o mesmo tempo. Para de insistir depois de 512 setores ilegíveis seguidos (1 MB).
 * Não separa sozinha "o disco" de "o leitor": isso pede outra referência (outro disco ou outro console). */

#define VAR_BLOCO 32
#define VAR_RUINS_SEGUIDOS 512
#define VAR_JANELA 31
static u32 s_var_lba, s_var_seguidos, s_var_janela[VAR_JANELA], s_var_nj;
static u32 s_var_releitura, s_var_rel_i; /* M6: o bloco ruim em releitura (setores) e o próximo setor dele */
static Cronometro s_var_crono;
static int s_var_ativa;

static int CompararU32Var(const void *a, const void *b)
{
    u32 x = *(const u32 *)a, y = *(const u32 *)b;
    return x < y ? -1 : (x > y ? 1 : 0);
}

static u32 VarMediana(void)
{
    u32 t[VAR_JANELA];
    u32 n = s_var_nj < VAR_JANELA ? s_var_nj : VAR_JANELA;
    if (!n) return 0;
    memcpy(t, s_var_janela, n * sizeof t[0]);
    qsort(t, n, sizeof t[0], CompararU32Var);
    return t[n / 2];
}

static void VarRuim(BancadaMedidas *m, u32 lba)
{
    m->var_ruins++;
    s_var_seguidos++;
    m->var_mapa_ruins[(u64)lba * VAR_MAPA / (m->var_total ? m->var_total : 1)]++;
    if (m->var_nfaixas > 0 && m->var_faixa_fim[m->var_nfaixas - 1] + 1 == lba) m->var_faixa_fim[m->var_nfaixas - 1] = lba;
    else if (m->var_nfaixas < VAR_FAIXAS) {
        m->var_faixa_ini[m->var_nfaixas] = m->var_faixa_fim[m->var_nfaixas] = lba;
        m->var_nfaixas++;
    } else
        m->var_faixas_cheias = 1;
}

int Sonda_VarreduraPasso(void)
{
    BancadaMedidas *m = &g_Med;
    if (!s_var_ativa) {
        /* precisa do Leitor desta sessão: o disco pronto, o tamanho pelo PVD e o modo jogo do OPL já conferido */
        if (m->cd_medido != 1 || m->cd_setores < 256u) {
            snprintf(m->var_motivo, sizeof m->var_motivo, "%s", m->cd_medido == -1 ? "aberta como jogo pelo OPL: o disco é desviado"
                                                                                    : "sem disco de dados lido pelo Leitor (sem o tamanho do disco)");
            Bancada_Log("PS2ENGINE:BANCADA VARREDURA nao medida: %s", m->var_motivo);
            return 1;
        }
        m->var_medida = 1;
        m->var_total = m->cd_setores;
        s_var_lba = s_var_seguidos = s_var_nj = s_var_releitura = s_var_rel_i = 0;
        CronoIniciar(&s_var_crono);
        s_var_ativa = 1;
        Bancada_Log("PS2ENGINE:BANCADA VARREDURA comecou: %u setores (%u MB)", (unsigned)m->var_total, (unsigned)(m->var_total / 512u));
    }
    /* um pedaço por quadro: blocos até passar de ~30 ms (a tela e o SELECT continuam respondendo) */
    Cronometro q;
    CronoIniciar(&q);
    while (s_var_lba < m->var_total) {
        u32 n = m->var_total - s_var_lba < VAR_BLOCO ? m->var_total - s_var_lba : VAR_BLOCO;
        int erro = 0;
        /* M6: o bloco que falhou é relido setor a setor EM PEDAÇOS (um setor por vez, com o teste dos 30 ms), seguindo no
         * próximo quadro; antes ele inteiro rodava num quadro só (minutos sem tela nem SELECT) */
        if (s_var_releitura) {
            int e1 = 0;
            u32 lba1 = s_var_lba + s_var_rel_i;
            int leu = CdLer(lba1, 1, &e1) != 0;
            if (e1 == -2) { /* o leitor não respondeu em 20 s: parar, sem contar o setor (não foi lido) */
                m->var_parada = 1;
                snprintf(m->var_motivo, sizeof m->var_motivo, "o leitor não respondeu em 20 s no setor %u: parada para não forçar", (unsigned)lba1);
                break;
            }
            if (leu) s_var_seguidos = 0;
            else VarRuim(m, lba1);
            s_var_rel_i++;
            m->var_lidos = s_var_lba + s_var_rel_i;
            if (s_var_seguidos >= VAR_RUINS_SEGUIDOS) {
                m->var_parada = 1;
                snprintf(m->var_motivo, sizeof m->var_motivo, "%u setores ilegíveis seguidos perto do setor %u: parada para não insistir",
                         (unsigned)VAR_RUINS_SEGUIDOS, (unsigned)lba1);
                break;
            }
            if (s_var_rel_i >= s_var_releitura) {
                s_var_lba += s_var_releitura;
                s_var_releitura = 0;
                m->var_blocos++;
            }
            if (CronoLer(&q) > 30ull * BANCADA_CICLOS_POR_MS) break;
            continue;
        }
        u32 us = CdLer(s_var_lba, (int)n, &erro);
        if (!us && erro == -2) { /* o prazo do bloco: o mesmo cuidado */
            m->var_parada = 1;
            snprintf(m->var_motivo, sizeof m->var_motivo, "o leitor não respondeu em 20 s perto do setor %u: parada para não forçar", (unsigned)s_var_lba);
            break;
        }
        if (us) {
            s_var_seguidos = 0;
            PadraoConferir(s_var_lba, n, &m->var_padrao_conferidos, &m->var_padrao_errados);
            u32 med = VarMediana();
            int lento = s_var_nj >= 8 && med > 0 && n == VAR_BLOCO && us > 4u * med;
            if (n == VAR_BLOCO) s_var_janela[s_var_nj++ % VAR_JANELA] = us;
            u32 b = (u32)((u64)s_var_lba * VAR_MAPA / m->var_total);
            m->var_mapa_soma_us[b] += us;
            if (us > m->var_mapa_max_us[b]) m->var_mapa_max_us[b] = us;
            m->var_mapa_blocos[b]++;
            m->var_blocos++;
            if (lento) {
                m->var_lentos++;
                m->var_mapa_lentos[b]++;
            }
        } else {
            /* o bloco falhou: a releitura setor a setor começa (em pedaços, no laço acima) */
            s_var_releitura = n;
            s_var_rel_i = 0;
            continue;
        }
        s_var_lba += n;
        m->var_lidos = s_var_lba;
        if (CronoLer(&q) > 30ull * BANCADA_CICLOS_POR_MS) break;
    }
    u32 ms = (u32)(CronoLer(&s_var_crono) / BANCADA_CICLOS_POR_MS);
    m->var_ms = ms;
    if (s_var_lba < m->var_total && !m->var_parada) {
        u32 pct = (u32)((u64)s_var_lba * 100u / m->var_total);
        u32 resta = s_var_lba ? (u32)((u64)ms * (m->var_total - s_var_lba) / s_var_lba / 1000u) : 0;
        Sonda_DefinirMensagem("Varredura do disco: %u%% (setor %u de %u)\nIlegíveis: %u   lentos: %u   restam cerca de %u min %02u s", (unsigned)pct,
                              (unsigned)s_var_lba, (unsigned)m->var_total, (unsigned)m->var_ruins, (unsigned)m->var_lentos, (unsigned)(resta / 60u),
                              (unsigned)(resta % 60u));
        return 0;
    }
    m->var_us_mediana = VarMediana();
    s_var_ativa = 0;
    u32 kbs = ms ? (u32)((u64)m->var_lidos * 2048u * 1000u / ms / 1024u) : 0; /* a velocidade média em KB/s */
    Bancada_Log("PS2ENGINE:BANCADA VARREDURA %s %u de %u setores em %u ms (%u KB/s); %u ilegivel(is) em %d faixa(s); %u bloco(s) lento(s) de %u; mediana %u us/bloco%s%s",
                m->var_ruins || m->var_parada ? "AVISO" : "OK", (unsigned)m->var_lidos, (unsigned)m->var_total, (unsigned)ms, (unsigned)kbs,
                (unsigned)m->var_ruins, m->var_nfaixas, (unsigned)m->var_lentos, (unsigned)m->var_blocos, (unsigned)m->var_us_mediana,
                m->var_parada ? "; PARADA: " : "", m->var_parada ? m->var_motivo : "");
    if (m->cd_padrao)
        Bancada_Log("PS2ENGINE:BANCADA PADRAO varredura: %u setores do disco de teste conferidos, %u errado(s)", (unsigned)m->var_padrao_conferidos,
                    (unsigned)m->var_padrao_errados);
    return 1;
}

void Sondas_Reiniciar(void)
{
    s_var_ativa = 0;
    s_tm_fase = 0;
    s_ctrl_passo = s_ctrl_quadros = 0;
    s_mc_passo = 0;
    if (s_ram) {
        free(s_ram);
        s_ram = 0;
    }
    s_ram_tam = s_ram_pos = 0;
    s_gs_pag = 0;
    s_cd_passo = s_cd_quadros = s_cd_zona = s_cd_terceira = s_cd_avisou = 0;
    /* a revisão de 14/11: o cartão inteiro e a bandeja cancelados no meio não deixam o passo para a sessão seguinte; a
     * bandeja aberta pelo teste é fechada */
    s_mct_passo = s_mct_n = s_mct_i = 0;
    if (s_ban_passo == 1 || s_ban_passo == 2) {
        u32 chk = 0;
        sceCdTrayReq(SCECdTrayClose, &chk);
    }
    s_ban_passo = 0;
    SondasGeral_Reiniciar();
}

/* ------------------------------------------------------------------ autotestes */

int Bancada_TesteMemoria(char *msg, int max)
{
    /* o March C- numa área boa não acha erro e deixa o padrão do endereço em cada palavra (a última fase) */
    static u32 area[1024] __attribute__((aligned(64)));
    u32 primeiro = 0;
    int e = Bancada_MarchC(area, 1024, &primeiro);
    int pos = 0;
    msg[0] = 0;
    bancada_texto_anexar(msg, max, &pos, "March C- em 4 KB com cache: %d erro(s)", e);
    for (int i = 0; i < 1024; i++)
        if (area[i] != ((u32)(area + i) ^ 0x5A5A0000u)) return 0;
    return e == 0;
}

int Bancada_TesteCrc(char *msg, int max)
{
    /* o valor de conferência do CRC-32 (zlib/PNG): "123456789" -> 0xCBF43926 */
    u32 c = Bancada_Crc32(0, "123456789", 9);
    int pos = 0;
    msg[0] = 0;
    bancada_texto_anexar(msg, max, &pos, "CRC32(\"123456789\") = %08X (esperado CBF43926)", (unsigned)c);
    return c == 0xCBF43926u;
}
