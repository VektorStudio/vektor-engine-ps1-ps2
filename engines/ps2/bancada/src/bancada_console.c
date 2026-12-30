/*
 * A ficha do console (BC8, 13/11/2026): modelo, série, FAT ou Slim, região, padrão de vídeo, ano e número de série, para
 * o topo do relatório e para a tela.
 *
 * O que é MEDIDO no console (nada inventado):
 *   - o modelo, pelo sceCdRM ("SCPH-90006"; só nos CDVDMAN novos, ROMVER 0170 em diante: sondas.c);
 *   - a região da BIOS, pela 5ª letra do ROMVER, e a data da BIOS, pelos 8 últimos dígitos;
 *   - o padrão de vídeo da região, pelo graph_get_region do ps2sdk (o mesmo que os programas usam para escolher NTSC ou
 *     PAL), e a frequência de verdade do VSync quando o Checkup geral a mede (16.683 us = 59,94 Hz; 20.000 us = 50 Hz);
 *   - a família (FAT ou Slim), pelo Mechacon e pela BIOS (a regra do PS2Ident), confirmada pelo técnico.
 * O que vem de TABELA (com a fonte de cada linha): a série e o lançamento dela, e a região pelo sufixo do modelo. O que
 * não está na tabela sai "sem tabela", nunca um valor de palpite. O número de série da etiqueta não é legível pelo
 * software: é o que o técnico digita (com o ID do i.LINK, que o console guarda).
 */
#include "bancada.h"

#include <stdio.h>
#include <string.h>
#include <graph.h>

/* as séries: Wikipedia, "PlayStation 2 models" (lida em 13/11/2026). As FAT 3000x a 500xx: "2000–2004" no artigo, sem
 * o ano de cada uma; as 10000, 15000 e 18000: o desenho original, só no Japão */
typedef struct {
    int serie;
    const char *tipo, *lancamento, *nota;
} SeriePs2;

static const SeriePs2 s_series[] = {
    { 10000, "FAT", "2000 (o desenho original)", "só no Japão; slot PCMCIA; sem o DVD na BIOS" },
    { 15000, "FAT", "2000 (o desenho original)", "só no Japão; slot PCMCIA; sem o DVD na BIOS" },
    { 18000, "FAT", "2000 (o desenho original)", "só no Japão; slot PCMCIA; com o DVD embutido" },
    { 30000, "FAT", "família 3000x a 500xx: 2000 a 2004", "baia de expansão (rede e HD de 3,5\")" },
    { 35000, "FAT", "família 3000x a 500xx: 2000 a 2004", "baia de expansão" },
    { 37000, "FAT", "família 3000x a 500xx: 2000 a 2004", "revisão menor das 3000x" },
    { 39000, "FAT", "família 3000x a 500xx: 2000 a 2004", "revisão menor das 3000x" },
    { 50000, "FAT", "família 3000x a 500xx: 2000 a 2004", "sem i.LINK; receptor infravermelho; Mechacon com núcleo ARM" },
    { 70000, "Slim", "outubro de 2004", "rede embutida; sem baia de HD; fonte externa" },
    { 75000, "Slim", "fim de 2005", "IOP novo (PowerPC); compatibilidade com PS1 com problemas conhecidos" },
    { 77000, "Slim", "15/09/2006", "EE e GS num chip só" },
    { 79000, "Slim", "19/07/2007", "placa menor; EE, RDRAM, SPU2 e IOP num chip" },
    { 90000, "Slim", "22/11/2007 (Japão)", "fonte interna (liga direto na tomada)" },
};

/* a região pelo sufixo do modelo (os 2 últimos dígitos). Só os confirmados:
 *   01, 02, 06: Wikipedia, "PlayStation 2 models" (SCPH-90001 América do Norte, 90002 Austrália, 90006 Hong Kong);
 *   00, 04, 10, 11: PS2 Dev Wiki, "SKU Regioning" (pela busca, 13/11/2026; a página recusa leitura automática).
 * Os outros sufixos saem "sem tabela no projeto": vale a região da BIOS, que é medida */
typedef struct {
    int sufixo;
    const char *regiao;
} SufixoPs2;

static const SufixoPs2 s_sufixos[] = {
    { 0, "Japão" },
    { 1, "América do Norte" },
    { 2, "Austrália e Nova Zelândia" },
    { 4, "Europa, Oriente Médio e África" },
    { 6, "Hong Kong (Ásia)" },
    { 10, "América Latina (nas Slim)" },
    { 11, "México (só o SCPH-50011) ou Canadá (nas Slim)" },
};

/* a 5ª letra do ROMVER: o código do PCSX2 (pcsx2/ps2/BiosTools.cpp, LoadBiosVersion), lido em 13/11/2026 */
static const char *RegiaoBios(char c)
{
    switch (c) {
    case 'J': return "Japão";
    case 'A': return "EUA";
    case 'E': return "Europa";
    case 'H': return "Ásia";
    case 'C': return "China";
    default: return NULL;
    }
}

static int Bancada_ConsoleFicha(BancadaConsoleFicha *f)
{
    const BancadaMedidas *m = &g_Med;
    memset(f, 0, sizeof *f);
    f->numero = -1;
    f->sufixo = -1;
    /* o modelo: "SCPH-" e 5 dígitos */
    if (m->modelo_ok && strncmp(m->modelo, "SCPH-", 5) == 0) {
        int v = 0, d = 0;
        for (const char *c = m->modelo + 5; *c >= '0' && *c <= '9' && d < 6; c++, d++) v = v * 10 + (*c - '0');
        if (d == 5) {
            f->numero = v;
            f->sufixo = v % 100;
            int serie = v - v % 1000;
            for (unsigned i = 0; i < sizeof s_series / sizeof s_series[0]; i++)
                if (s_series[i].serie == serie) {
                    f->serie = s_series[i].serie;
                    f->tipo = s_series[i].tipo;
                    f->lancamento = s_series[i].lancamento;
                    f->nota = s_series[i].nota;
                }
            for (unsigned i = 0; i < sizeof s_sufixos / sizeof s_sufixos[0]; i++)
                if (s_sufixos[i].sufixo == f->sufixo) f->regiao_modelo = s_sufixos[i].regiao;
        }
    }
    /* FAT ou Slim sem o modelo: pela família (Mechacon e BIOS, confirmada pelo técnico) */
    if (!f->tipo && m->familia >= 0 && m->familia < g_BancadaFamiliasN) f->tipo = strstr(g_BancadaFamilias[m->familia].id, "slim") ? "Slim" : "FAT";
    f->tipo_pela_familia = f->tipo && !f->serie;
    if (m->romver_ok) {
        f->regiao_bios = RegiaoBios(m->romver[4]);
        f->letra_bios = m->romver[4];
        memcpy(f->data_bios, m->romver + 6, 4);
        f->data_bios[4] = '-';
        memcpy(f->data_bios + 5, m->romver + 10, 2);
        f->data_bios[7] = '-';
        memcpy(f->data_bios + 8, m->romver + 12, 2);
        f->data_bios[10] = 0;
    }
    f->video = m->video_regiao == GRAPH_MODE_PAL ? "PAL (50 Hz)" : (m->video_regiao == GRAPH_MODE_NTSC ? "NTSC (60 Hz)" : NULL);
    if (g_Geral.vsync_quadros > 0 && g_Geral.vsync_us_media > 0) f->vsync_mhz = (int)(1000000000ull / g_Geral.vsync_us_media);
    return f->numero >= 0 || f->tipo != NULL;
}

void Bancada_ConsoleTexto(char *b, int cap, int *p)
{
    const BancadaMedidas *m = &g_Med;
    BancadaConsoleFicha f;
    Bancada_ConsoleFicha(&f);
    bancada_texto_anexar(b, cap, p, "\nCONSOLE\n");
    if (f.numero >= 0) bancada_texto_anexar(b, cap, p, "  Modelo: %s (lido do console pelo sceCdRM)\n", m->modelo);
    else if (m->modelo_ok) /* lido, mas fora do formato SCPH-nnnnn (DTL-H, DESR...): o baixo 5 da revisão final */
        bancada_texto_anexar(b, cap, p, "  Modelo: %s (lido do console; fora da tabela SCPH-nnnnn do projeto)\n", m->modelo);
    else {
        /* o motivo pela BIOS de verdade: a frase "BIOS antes da 0170" saía também numa 0230 cujo sceCdRM falhou (a revisão
         * de 14/11). Antes da 0170 o comando nem é mandado (sondas.c); da 0170 em diante, ele foi mandado e não respondeu */
        int rom = m->romver_ok ? (m->romver[0] - '0') * 1000 + (m->romver[1] - '0') * 100 + (m->romver[2] - '0') * 10 + (m->romver[3] - '0') : -1;
        if (rom >= 0 && rom < 170)
            bancada_texto_anexar(b, cap, p, "  Modelo: não lido (a BIOS %.4s é anterior à 0170: o CDVDMAN dela não tem o sceCdRM)\n", m->romver);
        else if (rom >= 170)
            bancada_texto_anexar(b, cap, p, "  Modelo: não lido (a BIOS %.4s tem o sceCdRM, mas o comando falhou ou devolveu um texto ilegível)\n", m->romver);
        else
            bancada_texto_anexar(b, cap, p, "  Modelo: não lido (a BIOS não foi lida, e sem ela o sceCdRM não é mandado)\n");
    }
    if (f.tipo)
        bancada_texto_anexar(b, cap, p, "  Tipo: %s%s\n", f.tipo, f.tipo_pela_familia ? " (pela família do Mechacon e da BIOS)" : "");
    else
        bancada_texto_anexar(b, cap, p, "  Tipo: não identificado\n");
    if (f.serie)
        bancada_texto_anexar(b, cap, p, "  Série: SCPH-%05d; lançamento: %s; %s (Wikipedia, \"PlayStation 2 models\")\n", f.serie, f.lancamento, f.nota);
    else if (f.numero >= 0)
        bancada_texto_anexar(b, cap, p, "  Série: SCPH-%05d sem tabela no projeto\n", f.numero - f.numero % 1000);
    if (f.numero >= 0)
        bancada_texto_anexar(b, cap, p, "  Região pelo modelo (sufixo %02d): %s\n", f.sufixo, f.regiao_modelo ? f.regiao_modelo : "sem tabela no projeto (vale a da BIOS)");
    if (m->romver_ok)
        bancada_texto_anexar(b, cap, p, "  Região da BIOS (ROMVER, letra %c): %s\n  Data da BIOS: %s (o ano de fabricação do console não fica gravado: a data da BIOS é o "
                                        "limite de baixo)\n",
                             f.letra_bios, f.regiao_bios ? f.regiao_bios : "letra sem tabela", f.data_bios);
    if (f.video) bancada_texto_anexar(b, cap, p, "  Padrão de vídeo da região: %s (graph_get_region do ps2sdk)\n", f.video);
    if (f.vsync_mhz)
        bancada_texto_anexar(b, cap, p, "  Vídeo medido agora: %d,%03d Hz (o intervalo do VSync medido pelo EE)\n", f.vsync_mhz / 1000, f.vsync_mhz % 1000);
    bancada_texto_anexar(b, cap, p, "  Modos de vídeo que o GS gera (ps2sdk, graph.h): NTSC (até 640 x 448), PAL (até 640 x 512), 480p, 576p, 720p, 1080i e VGA; os "
                                    "progressivos e o HD dependem do cabo (componente) e do programa\n");
    bancada_texto_anexar(b, cap, p, "  Número de série (etiqueta, informado pelo técnico): %s\n", m->serie[0] ? m->serie : "não informado");
    if (m->ilink_ok)
        bancada_texto_anexar(b, cap, p, "  ID do i.LINK (guardado no console): %02X%02X%02X%02X%02X%02X%02X%02X\n", m->ilink[0], m->ilink[1], m->ilink[2], m->ilink[3], m->ilink[4],
                             m->ilink[5], m->ilink[6], m->ilink[7]);
}

/* a linha curta da tela: "SCPH-90006 · Slim · Hong Kong (Ásia) · NTSC (60 Hz)" */
void Bancada_ConsoleResumo(char *out, int max)
{
    const BancadaMedidas *m = &g_Med;
    BancadaConsoleFicha f;
    Bancada_ConsoleFicha(&f);
    int pos = 0;
    out[0] = 0;
    bancada_texto_anexar(out, max, &pos, "%s; %s; %s; %s", f.numero >= 0 ? m->modelo : "modelo não lido", f.tipo ? f.tipo : "tipo ?",
                         f.regiao_modelo ? f.regiao_modelo : (f.regiao_bios ? f.regiao_bios : "região ?"), f.video ? f.video : "vídeo ?");
}

/* o autoteste da ficha: o SCPH-90006 do usuário (regra 24) sai Slim, Hong Kong, série 90000 */
int Bancada_TesteConsole(char *msg, int max)
{
    BancadaMedidas guarda = g_Med;
    snprintf(g_Med.modelo, sizeof g_Med.modelo, "SCPH-90006");
    g_Med.modelo_ok = 1;
    memcpy(g_Med.romver, "0230HC20080220", 15);
    g_Med.romver_ok = 1;
    g_Med.video_regiao = GRAPH_MODE_NTSC;
    BancadaConsoleFicha f;
    Bancada_ConsoleFicha(&f);
    int ok = f.numero == 90006 && f.serie == 90000 && f.sufixo == 6 && f.tipo && strcmp(f.tipo, "Slim") == 0 && f.regiao_modelo &&
             strncmp(f.regiao_modelo, "Hong Kong", 9) == 0 && f.regiao_bios && strcmp(f.regiao_bios, "Ásia") == 0 && strcmp(f.data_bios, "2008-02-20") == 0;
    /* um modelo FAT e um sufixo fora da tabela */
    snprintf(g_Med.modelo, sizeof g_Med.modelo, "SCPH-39008");
    Bancada_ConsoleFicha(&f);
    ok = ok && f.serie == 39000 && strcmp(f.tipo, "FAT") == 0 && f.regiao_modelo == NULL;
    g_Med = guarda;
    snprintf(msg, (size_t)max, "%s", ok ? "SCPH-90006 = Slim, Hong Kong, serie 90000; SCPH-39008 = FAT, sufixo sem tabela" : "a ficha do console nao bate com a tabela");
    return ok;
}
