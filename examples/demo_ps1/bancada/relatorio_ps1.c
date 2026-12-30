/*
 * Bancada do PS1 (P78 Fase B): o relatório no cartão. O PS1 tem 15 blocos de 8 KB por cartão: cada sessão é 1 bloco
 * ("B?BANCADA-nnnn", o ? é a região da BIOS: A, E ou I) com o resumo das medidas e o laudo em UTF-8, e o índice é outro
 * bloco ("B?BANCADA-INDICE"). Antes de gravar, a bancada confere os blocos livres; sem espaço, avisa (nunca apaga nada
 * sozinha).
 *
 * O cabeçalho que a BIOS mostra (psx-spx, "Memory Card Data Format"): "SC", o ícone de 1 quadro (0x11), o número de
 * blocos, o título em Shift-JIS (64 bytes, sem acento possível), a paleta de 16 cores e o ícone de 16 x 16 a 4 bits. Os
 * dados começam no byte 512; os 4 últimos bytes do bloco são o CRC32 do resto (a conferência ao ler).
 */
#include "bancada_ps1.h"

#include <stdio.h>
#include <string.h>

static uint8_t s_bloco[8192];
static char s_txt[7670]; /* o bloco tem 7676 bytes úteis (512 a 8188): o texto e o zero cabem */

/* o título em Shift-JIS de largura cheia (JIS X 0208): espaço 0x8140, '-' 0x817C, '0'..'9' 0x824F.., 'A'..'Z' 0x8260.. */
static void Titulo(uint8_t *out, const char *s)
{
    int n = 0;
    for (; *s && n < 62; s++) {
        uint16_t c = 0x8140;
        if (*s >= 'A' && *s <= 'Z') c = (uint16_t)(0x8260 + (*s - 'A'));
        else if (*s >= '0' && *s <= '9') c = (uint16_t)(0x824F + (*s - '0'));
        else if (*s == '-') c = 0x817C;
        out[n++] = (uint8_t)(c >> 8);
        out[n++] = (uint8_t)(c & 0xFF);
    }
}

static void Cabecalho(uint8_t *b, const char *titulo)
{
    memset(b, 0, 512);
    b[0] = 'S';
    b[1] = 'C';
    b[2] = 0x11; /* o ícone com 1 quadro */
    b[3] = 1;    /* 1 bloco */
    Titulo(b + 4, titulo);
    /* a paleta (15 bits): 0 transparente, 1 verde, 2 branco */
    static const uint16_t clut[3] = { 0x0000, 0x03E0, 0x7FFF };
    for (int i = 0; i < 3; i++) {
        b[0x60 + i * 2] = (uint8_t)(clut[i] & 0xFF);
        b[0x60 + i * 2 + 1] = (uint8_t)(clut[i] >> 8);
    }
    /* o ícone: um quadro verde com uma faixa branca (uma "placa" com um traço de medida) */
    for (int y = 0; y < 16; y++)
        for (int x = 0; x < 16; x += 2) {
            int a = (y == 0 || y == 15 || x == 0) ? 1 : (y == 7 || y == 8 ? 2 : 1);
            int c = (y == 0 || y == 15 || x + 1 == 15) ? 1 : (y == 7 || y == 8 ? 2 : 1);
            b[0x80 + y * 8 + x / 2] = (uint8_t)(a | (c << 4));
        }
}

static char Regiao(void)
{
    char r = g_M.bios_ok ? g_M.bios_regiao : 'A';
    return r == 'E' ? 'E' : (r == 'J' ? 'I' : 'A');
}

static void Limpo(char *out, int max, const char *s)
{
    int n = 0;
    for (; *s && n < max - 1; s++) {
        char c = *s;
        if (c >= 'a' && c <= 'z') c = (char)(c - 'a' + 'A');
        if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.') out[n++] = c;
    }
    out[n] = 0;
}

void Relatorio_Id(char *out, int max)
{
    char serie[9]; /* até 8 letras (o vsnprintf do SDK do PS1 não tem a precisão "%.8s": o corte é aqui) */
    Limpo(serie, sizeof serie, g_M.serie[0] ? g_M.serie : "SEMSERIE");
    int pos = 0;
    out[0] = 0;
    const char *fam = g_M.familia == BANCADA_F_PSONE_PM41 ? "PSONE" : (g_M.familia == BANCADA_F_PS1_FAT_PU18_PU22 ? "PS1" : "PSX");
    bancada_texto_anexar(out, max, &pos, "%s-B%d.%d-%c-%s", fam, g_M.bios_maior, g_M.bios_menor, g_M.bios_ok ? g_M.bios_regiao : 'X', serie);
}

void Bancada_SintomasPs1(BancadaSintomas *s)
{
    const MedidasPs1 *m = &g_M;
    Bancada_SintomasZerar(s);
    if (m->ctrl_medido && !m->ctrl_presente) Bancada_SintomaMarcar(s, BANCADA_S_CONTROLE_SEM_RESPOSTA, 2, BANCADA_QUEM_ENGINE);
    if (m->mc_medido && m->mc_presente && !m->mc_cheio && !m->mc_teste_ok) Bancada_SintomaMarcar(s, BANCADA_S_CONTROLE_SEM_RESPOSTA, 1, BANCADA_QUEM_ENGINE);
    /* um erro achado conta mesmo numa sessão cancelada no meio do teste: é medida real (achado M11, 13/11) */
    if (m->ram_erros || (m->spr_medida && m->spr_erros)) Bancada_SintomaMarcar(s, BANCADA_S_RAM_COM_ERRO, 3, BANCADA_QUEM_ENGINE);
    if (m->vram_erros) Bancada_SintomaMarcar(s, BANCADA_S_VRAM_COM_ERRO, 3, BANCADA_QUEM_ENGINE);
    if (m->cd_medido == 1) {
        if (m->cd_divergentes) Bancada_SintomaMarcar(s, BANCADA_S_LEITOR_INSTAVEL, m->cd_divergentes >= 3 ? 3 : m->cd_divergentes, BANCADA_QUEM_ENGINE);
        if (m->padrao_errados) Bancada_SintomaMarcar(s, BANCADA_S_LEITOR_INSTAVEL, 3, BANCADA_QUEM_ENGINE);
        if (m->cd_erros) Bancada_SintomaMarcar(s, BANCADA_S_LEITURA_COM_MUITAS_RETENTATIVAS, m->cd_erros >= 3 ? 3 : m->cd_erros, BANCADA_QUEM_ENGINE);
        if (m->zona[0].medida && (!m->cd_us_busca_ida || !m->cd_us_busca_volta)) Bancada_SintomaMarcar(s, BANCADA_S_CARRINHO_LENTO_OU_TRAVADO, 2, BANCADA_QUEM_ENGINE);
    }
    if (m->vib_medida && m->vib_resultado == 3) Bancada_SintomaMarcar(s, BANCADA_S_VIBRACAO_NAO_FUNCIONA, 3, BANCADA_QUEM_TECNICO);
    if (m->vib_medida && m->vib_resultado == 4) Bancada_SintomaMarcar(s, BANCADA_S_VIBRACAO_NAO_FUNCIONA, 1, BANCADA_QUEM_TECNICO);
    /* a resposta dada vale mesmo com a sessão cancelada no meio do vídeo (o baixo 13 da revisão final) */
    if (m->vid_barras == 2 || m->vid_grade == 2) Bancada_SintomaMarcar(s, BANCADA_S_VIDEO_ESCURO_OU_SEM_COR, 3, BANCADA_QUEM_TECNICO);
    /* DT-471: a memória do SPU com erro, ou que não respondeu */
    if ((m->spu_resultado == 1 && m->spu_erros) || m->spu_resultado == -2) Bancada_SintomaMarcar(s, BANCADA_S_SPU_RAM_COM_ERRO, 3, BANCADA_QUEM_ENGINE);
    /* BC13: o PLUGE é informação, sem sintoma: as faixas são 1 a 4 passos dos 5 bits do PS1, e o "não" é quase sempre o
     * brilho da TV (achado M12, 13/11) */
}

static void Texto(char *b, int cap, int *p, const char *id, int sessao)
{
    const MedidasPs1 *m = &g_M;
    char a[24], c[24];
    bancada_texto_anexar(b, cap, p, "BANCADA DE DIAGNÓSTICO DO PS1 - versão %s\nConsole: %s   Sessão: %d   Modo: %s%s\n", BANCADA_PS1_VERSAO, id, sessao,
                         Modo_Nome(g_F.modo), g_F.cancelada ? " (CANCELADA: parcial)" : "");
    bancada_texto_anexar(b, cap, p, "BIOS: %s%s\nFamília: %s   Placa: %s   Série: %s\n", m->bios_ok ? m->bios : "não lida", m->ps2_modo_ps1 ? " (PS2 em modo PS1)" : "",
                         m->familia >= 0 ? g_BancadaFamilias[m->familia].nome : "não confirmada", m->placa[0] ? m->placa : "não informada",
                         m->serie[0] ? m->serie : "não informado");
    if (m->bios_crc) /* BC36 */
        bancada_texto_anexar(b, cap, p, "BIOS conferida (CRC32 %08X): %s (tabela do psx-spx: %s, %s)\n", (unsigned)m->bios_crc,
                             m->bios_conferida == 1   ? "igual à original"
                             : m->bios_conferida == 2 ? "DIFERENTE da original desta versão (modificada ou corrompida)"
                             : m->bios_conferida == 3 ? "igual a OUTRA versão da tabela"
                                                      : "fora da tabela (versão desconhecida)",
                             m->bios_tabela_txt, m->bios_tabela_onde);
    bancada_texto_anexar(b, cap, p, "Sondas:");
    for (int s = 0; s < SONDAS; s++)
        if (g_F.estado[s] != SONDA_FORA) bancada_texto_anexar(b, cap, p, " %s=%s;", Sonda_Nome(s), Sonda_NomeEstado(g_F.estado[s]));
    bancada_texto_anexar(b, cap, p, "\n");
    if (m->ctrl_medido)
        bancada_texto_anexar(b, cap, p, "Controle: %s%s", m->ctrl_presente ? (m->ctrl_tipo == 0x73 ? "analógico" : "digital") : "ausente",
                             m->ctrl_centro_medido ? "" :
                             (m->ctrl_presente && m->ctrl_tipo != 0x73 ? " (sem alavancas nem motor: o analógico e a vibração não foram medidos; use um DualShock)\n" : "\n"));
    if (m->ctrl_centro_medido)
        bancada_texto_anexar(b, cap, p, "; centro %d,%d %d,%d (128 = meio); variação parada %d\n", m->ctrl_lx, m->ctrl_ly, m->ctrl_rx, m->ctrl_ry, m->ctrl_ruido);
    if (m->ctrl_modelo) /* BC34 */
        bancada_texto_anexar(b, cap, p, "Modelo do controle (45h): %s\n",
                             m->ctrl_modelo == 1 ? "analógico / DualShock" : m->ctrl_modelo == 3 ? "DualShock 2" : m->ctrl_modelo < 0 ? "sem resposta" : "outro");
    if (m->bt_medido) { /* BC30 */
        static const uint32_t bits[16] = { 0x0010, 0x0020, 0x0040, 0x0080, 0x1000, 0x2000, 0x4000, 0x8000, 0x0400, 0x0800, 0x0100, 0x0200, 0x0001, 0x0008, 0x0002, 0x0004 };
        static const char *const nome[16] = { "cima", "direita", "baixo", "esquerda", "triângulo", "círculo", "X", "quadrado", "L1", "R1", "L2", "R2", "SELECT",
                                              "START", "L3", "R3" };
        uint32_t falhou = m->bt_pedidos & ~m->bt_ok;
        int n = 0;
        for (int i = 0; i < 16; i++) n += (m->bt_pedidos & bits[i]) != 0;
        bancada_texto_anexar(b, cap, p, "Botões (técnico): %d pedidos, %s", n, falhou ? "NÃO responderam:" : "todos responderam");
        for (int i = 0; i < 16; i++)
            if (falhou & bits[i]) bancada_texto_anexar(b, cap, p, " %s", nome[i]);
        if (m->bt_presos) {
            bancada_texto_anexar(b, cap, p, "; APERTADOS sem ninguém apertar:");
            for (int i = 0; i < 16; i++)
                if (m->bt_presos & bits[i]) bancada_texto_anexar(b, cap, p, " %s", nome[i]);
        }
        bancada_texto_anexar(b, cap, p, "\n");
    }
    if (m->an_medido)
        bancada_texto_anexar(b, cap, p, "Alavancas (curso, 0 a 255 é o inteiro): esquerda X %d-%d, Y %d-%d; direita X %d-%d, Y %d-%d\n", m->an_min[2], m->an_max[2],
                             m->an_min[3], m->an_max[3], m->an_min[0], m->an_max[0], m->an_min[1], m->an_max[1]);
    if (m->vib_medida) bancada_texto_anexar(b, cap, p, "Vibração (guiada): resultado %d (1 vibrou, 2 o 1º controle falha, 3 os dois falham, 4 sem 2º controle)\n", m->vib_resultado);
    /* sem arquivos E sem conseguir gravar: pode ser ausente, sem formato OU com defeito de gravação; a BIOS não separa os
     * três pelo diretório (o baixo 12 da revisão final): o texto diz os três, e o técnico confere se havia cartão */
    if (m->mc_medido && !m->mc_presente)
        bancada_texto_anexar(b, cap, p, "Cartão: sem resposta (ausente, sem formato ou com DEFEITO de gravação: confira se havia cartão no slot 1); "
                                        "blocos livres não medidos\n");
    else if (m->mc_medido && m->mc_cheio) bancada_texto_anexar(b, cap, p, "Cartão: cheio (0 blocos livres): o teste de gravar não foi feito\n");
    else if (m->mc_medido)
        bancada_texto_anexar(b, cap, p, "Cartão: teste %s; gravar %u ms, ler %u ms; %d blocos livres\n", m->mc_teste_ok ? "certo" : "FALHOU",
                             (unsigned)(m->mc_us_gravar / 1000u), (unsigned)(m->mc_us_ler / 1000u), m->mc_livres);
    if (m->ram_medida || m->ram_kb_testados)
        bancada_texto_anexar(b, cap, p, "RAM%s: %u de %u KB livres testados, %d erro(s)\n", m->ram_medida ? "" : " (PARCIAL: sessão cancelada)",
                             (unsigned)m->ram_kb_testados, (unsigned)m->ram_kb_livres, m->ram_erros);
    if (m->spr_medida) bancada_texto_anexar(b, cap, p, "Scratchpad: %d erro(s)\n", m->spr_erros);
    if (m->vram_medida) bancada_texto_anexar(b, cap, p, "VRAM: %d blocos de 8 KB, %d com erro\n", m->vram_blocos, m->vram_erros);
    if (m->cd_medido == -1) bancada_texto_anexar(b, cap, p, "Leitor: desligado (%s)\n", m->cd_aviso);
    else if (m->cd_medido == 1) {
        bancada_fmt_milesimos(a, sizeof a, (int)m->cd_us_busca_ida, 2, "ms");
        bancada_fmt_milesimos(c, sizeof c, (int)m->cd_us_busca_volta, 2, "ms");
        bancada_texto_anexar(b, cap, p, "Leitor: %u setores; pronto em %u ms; busca %s / %s\n", (unsigned)m->cd_setores, (unsigned)(m->cd_us_pronto / 1000u), a, c);
        for (int z = 0; z < 3; z++) {
            const ZonaPs1 *zn = &m->zona[z];
            if (!zn->medida) continue;
            bancada_fmt_milesimos(a, sizeof a, (int)(zn->us1 / (uint32_t)zn->setores), 2, "ms/setor");
            bancada_texto_anexar(b, cap, p, "  zona %d (LBA %u): %s%s\n", z + 1, (unsigned)zn->lba, a,
                                 zn->dupla ? (zn->crc1 == zn->crc2 ? "; 2 leituras iguais" : "; ASSINATURA DIFERENTE (leitura instável)") : "");
        }
        if (m->cd_padrao)
            bancada_texto_anexar(b, cap, p, "  Disco de teste: %d setores conferidos (LBA + CRC), %d errado(s)\n", m->padrao_conferidos, m->padrao_errados);
        else
            bancada_texto_anexar(b, cap, p, "  Disco qualquer: 'dado errado' só com o disco de teste; aqui só a dupla leitura\n");
    } else {
        bancada_texto_anexar(b, cap, p, "Leitor: não medido\n");
    }
    if (m->relogio_medido)
        bancada_texto_anexar(b, cap, p, "VSync: %u,%03u por segundo\n", (unsigned)(m->vsync_hz_mil / 1000u), (unsigned)(m->vsync_hz_mil % 1000u));
    /* BC25c: o relógio do vídeo (do teste "timers" dos ps1-tests) */
    if (m->relogio_medido)
        bancada_texto_anexar(b, cap, p, "Linhas por quadro: %u,%02u (NTSC 263, PAL 314)\n", (unsigned)(m->linhas_quadro_cem / 100u), (unsigned)(m->linhas_quadro_cem % 100u));
    if (m->pixel_medido) {
        int32_t dif = (int32_t)m->pixel_contados - (int32_t)m->pixel_esperados;
        int32_t ppm = m->pixel_esperados ? (int32_t)((int64_t)dif * 1000000 / (int64_t)m->pixel_esperados) : 0;
        bancada_texto_anexar(b, cap, p, "Relógio de pixel do GPU contra o da CPU: %u contados, %u esperados (%d ppm)%s\n", (unsigned)m->pixel_contados,
                             (unsigned)m->pixel_esperados, (int)ppm, ppm > 10000 || ppm < -10000 ? ": FORA (o cristal do GPU ou o da CPU)" : "");
    }
    if (m->mc_tudo_medido) /* BC31 */
        bancada_texto_anexar(b, cap, p, "Cartão inteiro (só lendo): %d bloco(s) dos arquivos lidos, %d com falha; o mais lento %u ms (%s)\n", m->mc_tudo_blocos,
                             m->mc_tudo_falhas, (unsigned)(m->mc_tudo_pior_us / 1000u), m->mc_tudo_pior[0] ? m->mc_tudo_pior : "-");
    if (m->mc_cru_medido) { /* BC35 */
        if (m->mc_cru_ok + m->mc_cru_ruins + m->mc_cru_soma + m->mc_cru_fim == 0)
            bancada_texto_anexar(b, cap, p, "Cartão setor por setor: o cartão não respondeu ao comando direto (não medido)\n");
        else
            bancada_texto_anexar(b, cap, p, "Cartão setor por setor (1024): %d certos, %d ESTRAGADOS (o cartão avisou), %d com a soma errada, %d sem o fim certo,"
                                            " %d sem resposta%s\n",
                                 m->mc_cru_ok, m->mc_cru_ruins, m->mc_cru_soma, m->mc_cru_fim, m->mc_cru_mudo, m->mc_cru_primeiro >= 0 ? "" : "");
        if (m->mc_cru_primeiro >= 0) bancada_texto_anexar(b, cap, p, "  o primeiro setor com problema: %d (o bloco %d)\n", m->mc_cru_primeiro, m->mc_cru_primeiro / 64);
    }
    /* DT-471: o som */
    if (m->spu_resultado == 1) {
        bancada_texto_anexar(b, cap, p, "Memória de som (SPU): %u KB testados, %u palavra(s) errada(s)", (unsigned)m->spu_kb, (unsigned)m->spu_erros);
        if (m->spu_erros) bancada_texto_anexar(b, cap, p, "; a primeira em 0x%X", (unsigned)m->spu_primeiro);
        bancada_texto_anexar(b, cap, p, "\n");
    } else if (m->spu_resultado == -2) {
        bancada_texto_anexar(b, cap, p, "Memória de som (SPU): uma transferência passou do prazo de 2 s (o SPU não respondeu)\n");
    } else if (m->spu_resultado == 5) {
        bancada_texto_anexar(b, cap, p, "Memória de som (SPU): NÃO CONFIÁVEL nesta versão: %u de %u palavras voltaram erradas (a partir de 0x%X), quase todas;"
                             " o teste por DMA da bancada falha no console (DT-481), não vira defeito. O tom guiado prova o som.\n",
                             (unsigned)m->spu_erros, (unsigned)(2u * (m->spu_kb * 1024u / 4u)), (unsigned)m->spu_primeiro);
    }
    if (m->spu_amostras) {
        bancada_texto_anexar(b, cap, p, "  amostras (lida/esperada):");
        for (int i = 0; i < m->spu_amostras && i < 4; i++)
            bancada_texto_anexar(b, cap, p, " %08X/%08X", (unsigned)m->spu_lida[i], (unsigned)m->spu_esperada[i]);
        bancada_texto_anexar(b, cap, p, "\n");
    }
    /* BC25b: o áudio do CD (as faixas do YEDS-18) */
    if (m->cda_resultado == 1) {
        static const char *const r[] = { "não respondido", "ouviu", "NÃO ouviu", "pulado" };
        bancada_texto_anexar(b, cap, p, "Áudio do CD (técnico): 1 kHz nos dois lados %s; só na esquerda %s; só na direita %s; o leitor na faixa certa (subcanal Q): %d de 3\n",
                             r[m->cda_resp[0] & 3], r[m->cda_resp[1] & 3], r[m->cda_resp[2] & 3], m->cda_faixa_ok[0] + m->cda_faixa_ok[1] + m->cda_faixa_ok[2]);
    } else if (m->cda_resultado == 4) {
        bancada_texto_anexar(b, cap, p, "Áudio do CD: não se aplica (este disco não tem as faixas de áudio)\n");
    }
    /* BC26: o leitor mais fundo */
    if (m->fundo_medido) {
        bancada_texto_anexar(b, cap, p, "Leitor (fundo): %s\n", m->cd_veredito_txt);
        for (int z = 0; z < 3; z++)
            bancada_texto_anexar(b, cap, p, "  zona %s: 1x média %u us, pior %u us, relidos %d, %u KB/s; 2x média %u us, pior %u us, relidos %d, %u KB/s\n",
                                 z == 0 ? "de dentro" : z == 1 ? "do meio" : "de fora", (unsigned)m->fundo[z][0].us_medio, (unsigned)m->fundo[z][0].us_pior,
                                 m->fundo[z][0].releituras, (unsigned)m->fundo[z][0].kb_s, (unsigned)m->fundo[z][1].us_medio, (unsigned)m->fundo[z][1].us_pior,
                                 m->fundo[z][1].releituras, (unsigned)m->fundo[z][1].kb_s);
        bancada_texto_anexar(b, cap, p, "  buscas (ms): dentro>fora %u, fora>dentro %u, dentro>meio %u, meio>fora %u, curtas %u e %u\n",
                             (unsigned)(m->busca_us[0] / 1000u), (unsigned)(m->busca_us[1] / 1000u), (unsigned)(m->busca_us[2] / 1000u),
                             (unsigned)(m->busca_us[3] / 1000u), (unsigned)(m->busca_us[4] / 1000u), (unsigned)(m->busca_us[5] / 1000u));
        if (m->scex_medido > 0)
            bancada_texto_anexar(b, cap, p, "  marca de região (SCEx) no começo do disco: %d lida(s), %d completa(s) (1 e 1 num original; 0 num CD-R sem chip)\n",
                                 m->scex_total, m->scex_ok);
        else
            bancada_texto_anexar(b, cap, p, "  marca de região (SCEx): o leitor não respondeu ao comando de teste\n");
        bancada_texto_anexar(b, cap, p, "  controlador do leitor: %02X/%02X/%02X, versão %02X; região do leitor: %s\n", m->cd_versao[0], m->cd_versao[1], m->cd_versao[2],
                             m->cd_versao[3], m->cd_regiao_leitor[0] ? m->cd_regiao_leitor : "sem resposta");
        /* BC32 (A): a identificação do disco pelo GetID. Recusado não entra no laudo: num CD-R sem chip é o esperado */
        if (m->cd_getid_n > 0) {
            char rg[5];
            for (int i = 0; i < 4; i++) rg[i] = (m->cd_getid[4 + i] >= 32 && m->cd_getid[4 + i] < 127) ? (char)m->cd_getid[4 + i] : '.';
            rg[4] = 0;
            bancada_texto_anexar(b, cap, p, "  identificação do disco (GetID): %s, tipo %02X, região '%s' (zeros = sem licença; recusado é o normal num CD-R sem chip)\n",
                                 (m->cd_getid[1] & 0x80) ? "recusado" : "aceito", m->cd_getid[2], rg);
        } else
            bancada_texto_anexar(b, cap, p, "  identificação do disco (GetID): o leitor não deu a 2ª resposta\n");
    }
    /* BC29: o leitor quente */
    if (m->deriva_medida) {
        int frio = 0, quente = 0;
        for (int z = 0; z < 3; z++)
            for (int v = 0; v < 2; v++) {
                frio += m->fundo[z][v].releituras;
                quente += m->fundo_quente[z][v].releituras;
            }
        bancada_texto_anexar(b, cap, p, "Leitor quente (depois de %d min lendo): relidos frio %d, quente %d%s\n", m->deriva_min, frio, quente,
                             quente > frio ? " (PIOROU quente: o laser perde força ao esquentar)" : (quente < frio ? " (melhorou quente)" : " (igual)"));
        for (int z = 0; z < 3; z++)
            bancada_texto_anexar(b, cap, p, "  quente zona %s: 1x média %u us, pior %u us; 2x média %u us, pior %u us\n", z == 0 ? "de dentro" : z == 1 ? "do meio" : "de fora",
                                 (unsigned)m->fundo_quente[z][0].us_medio, (unsigned)m->fundo_quente[z][0].us_pior, (unsigned)m->fundo_quente[z][1].us_medio,
                                 (unsigned)m->fundo_quente[z][1].us_pior);
    }
    /* BC28: o original contra o disco da bancada (CD-R) */
    if (m->orig_medido == 1) {
        int r1 = 0, r2 = 0, o1 = 0, o2 = 0;
        for (int z = 0; z < 3; z++) {
            r1 += m->fundo[z][0].releituras;
            r2 += m->fundo[z][1].releituras;
            o1 += m->fundo_orig[z][0].releituras;
            o2 += m->fundo_orig[z][1].releituras;
        }
        bancada_texto_anexar(b, cap, p, "Original contra CD-R: relidos 1x/2x no CD-R %d/%d, no original %d/%d; SCEx CD-R %d/%d, original %d/%d%s\n", r1, r2, o1, o2,
                             m->scex_total, m->scex_ok, m->orig_scex_total, m->orig_scex_ok,
                             (r1 + r2) > 0 && (o1 + o2) == 0 ? " (o original lê limpo e o CD-R não: o laser está no limite para CD-R)" : "");
        for (int z = 0; z < 3; z++)
            bancada_texto_anexar(b, cap, p, "  original zona %s: 1x média %u us, pior %u us; 2x média %u us, pior %u us\n", z == 0 ? "de dentro" : z == 1 ? "do meio" : "de fora",
                                 (unsigned)m->fundo_orig[z][0].us_medio, (unsigned)m->fundo_orig[z][0].us_pior, (unsigned)m->fundo_orig[z][1].us_medio,
                                 (unsigned)m->fundo_orig[z][1].us_pior);
    } else if (m->orig_medido == 2) {
        bancada_texto_anexar(b, cap, p, "Original contra CD-R: o leitor NÃO leu o jogo original\n");
    }
    if (m->orig_medido && m->orig_medido != 3 && !m->orig_volta)
        bancada_texto_anexar(b, cap, p, "  (o disco da bancada não voltou ao leitor: as sondas seguintes que leem o disco podem ter falhado)\n");
    /* BC25c */
    bancada_texto_anexar(b, cap, p, "GPU: versão %d (%s), GPUSTAT %08X\n", m->gpu_versao,
                         m->gpu_versao == 2 ? "o novo de 208 pinos" : m->gpu_versao == 0 ? "o antigo de 160 pinos" : "desconhecido", (unsigned)m->gpustat);
    if (m->mouse_medido)
        bancada_texto_anexar(b, cap, p, "Mouse (porta 2): movimento X %s, Y %s; botão esquerdo %s, direito %s\n", m->mouse_x ? "ok" : "NÃO",
                             m->mouse_y ? "ok" : "NÃO", m->mouse_esq ? "ok" : "NÃO", m->mouse_dir ? "ok" : "NÃO");
    if (m->tampa_resultado) {
        static const char *const tp[6] = { "", "abriu, fechou e o disco voltou a ler", "NÃO viu a tampa abrir (a chave da tampa?)", "pulada",
                                           "fechou, mas o disco NÃO voltou a ler", "NÃO viu a tampa fechar (a chave da tampa?)" };
        bancada_texto_anexar(b, cap, p, "Tampa do leitor (técnico): %s", tp[m->tampa_resultado % 6]);
        if (m->tampa_resultado == 1) bancada_texto_anexar(b, cap, p, "; o disco leu %u ms depois de fechar", (unsigned)m->tampa_ms_ler);
        bancada_texto_anexar(b, cap, p, "\n");
    }
    if (m->spu_esq || m->spu_dir) {
        static const char *const lado[] = { "não respondido", "ouviu só deste lado", "NÃO ouviu (ou ouviu dos dois)", "pulado" };
        bancada_texto_anexar(b, cap, p, "Som (técnico): esquerda %s; direita %s\n", lado[m->spu_esq & 3], lado[m->spu_dir & 3]);
    }
    /* as respostas dadas valem mesmo com a sessão cancelada no meio (o baixo 13); 0 = não respondida */
    if (m->vid_medido || m->vid_barras || m->vid_grade) {
        bancada_texto_anexar(b, cap, p, "Vídeo (técnico)%s: barras %s, grade %s\n", m->vid_medido ? "" : " (PARCIAL: a sessão parou no meio)",
                             m->vid_barras == 1 ? "certas" : (m->vid_barras == 2 ? "ERRADAS" : "não respondido"),
                             m->vid_grade == 1 ? "certa" : (m->vid_grade == 2 ? "ERRADA" : "não respondido"));
        /* BC13: os padrões do 240p Test Suite */
        bancada_texto_anexar(b, cap, p, "  PLUGE (o nível do preto): %s; borda (overscan): %s; nitidez (listras de 1 pixel): %s\n",
                             m->vid_pluge == 1 ? "certo"
                                               : (m->vid_pluge == 2 ? "as faixas escuras não apareceram (ajuste o brilho da TV e repita; só é defeito se nem a mais clara aparecer)"
                                                                    : "não respondido"),
                             m->vid_borda == 1 ? "inteira" : (m->vid_borda == 2 ? "cortada pela TV (não é defeito do console)" : "não respondido"),
                             m->vid_nitidez == 1 ? "nítida" : (m->vid_nitidez == 2 ? "borrada (o cabo composto borra; com RGB/S-Video é defeito)" : "não respondido"));
    }
    bancada_texto_anexar(b, cap, p, "Não medido nesta versão: GTE, a deriva térmica (a SPU só no Checkup geral).\n\n");
    BancadaSintomas s;
    BancadaItem it[6];
    Bancada_SintomasPs1(&s);
    int n = Bancada_Laudo(m->familia, m->placa, &s, it, 6);
    /* o laudo com 80 bytes de folga: se não couber no bloco, o texto termina com o aviso (achado M7, 13/11), e não some calado */
    const int folga = 80;
    Bancada_LaudoTexto(b, cap - folga, p, m->familia, m->placa, &s, it, n);
    if (*p >= cap - folga - 1) {
        *p = (int)strlen(b);
        bancada_texto_anexar(b, cap, p, "\n(LAUDO CORTADO: não coube no bloco; %d componente(s) no total, veja a tela)\n", n);
    }
}

int Relatorio_Salvar(char *resumo, int max)
{
    char id[40], nome[24], idx[24];
    int rp = 0;
    resumo[0] = 0;
    Relatorio_Id(id, sizeof id);
    char reg = Regiao();
    char prefixo[16];
    snprintf(prefixo, sizeof prefixo, "B%cBANCADA-0", reg);
    int livres = 0, maior = 0;
    Cartao_Contar(prefixo, &livres, &maior, NULL);
    snprintf(idx, sizeof idx, "B%cBANCADA-INDICE", reg);
    int tem_indice = Cartao_Ler(idx, s_bloco);
    int precisa = 1 + (tem_indice ? 0 : 1);
    if (livres < precisa) {
        bancada_texto_anexar(resumo, max, &rp, "Cartão sem espaço: precisa de %d bloco(s), tem %d. Apague uma sessão antiga no navegador da BIOS ou use outro cartão.",
                             precisa, livres);
        Bancada_Log("PS1ENGINE:BANCADA SALVAR FAIL sem espaco (%d livres)", livres);
        return 0;
    }
    /* o maior número já gravado + 1 (o técnico pode ter apagado uma do meio); e, por garantia, nunca por cima de uma que
     * exista: se o nome já está no cartão, o próximo (achado C2, 13/11) */
    int sessao = maior + 1;
    snprintf(nome, sizeof nome, "B%cBANCADA-%04d", reg, sessao);
    for (int tenta = 0; tenta < 16 && Cartao_Ler(nome, s_bloco); tenta++) {
        sessao++;
        snprintf(nome, sizeof nome, "B%cBANCADA-%04d", reg, sessao);
    }
    /* a sessão */
    int p = 0;
    s_txt[0] = 0;
    Texto(s_txt, sizeof s_txt, &p, id, sessao);
    char titulo[32];
    snprintf(titulo, sizeof titulo, "BANCADA %04d", sessao);
    Cabecalho(s_bloco, titulo);
    memcpy(s_bloco + 512, s_txt, (size_t)p);
    s_bloco[512 + p] = 0;
    uint32_t crc = Crc32(0, s_bloco, 8188);
    memcpy(s_bloco + 8188, &crc, 4);
    int ok = Cartao_Gravar(nome, s_bloco);
    /* confere lendo de volta */
    static uint8_t volta[8192];
    ok = ok && Cartao_Ler(nome, volta) && memcmp(volta, s_bloco, 8192) == 0;
    /* o índice: uma linha por sessão gravada neste cartão (refeito inteiro; a sessão já está gravada antes dele) */
    if (ok) {
        static char ind[7670];
        int ip = 0;
        static uint8_t antigo[8192];
        uint32_t crc_antigo = 0;
        char linha[160];
        int lp = 0;
        linha[0] = 0;
        bancada_texto_anexar(linha, sizeof linha, &lp, "%04d;%s;%s;%s;%s\n", sessao, id, g_M.familia >= 0 ? g_BancadaFamilias[g_M.familia].id : "", g_M.placa,
                             g_F.cancelada ? "parcial" : "completo");
        if (tem_indice && Cartao_Ler(idx, antigo)) memcpy(&crc_antigo, antigo + 8188, 4);
        /* o índice antigo só vale inteiro (o CRC confere); estragado, começa um novo (as sessões continuam no cartão) */
        if (tem_indice && memcmp(antigo, "SC", 2) == 0 && crc_antigo == Crc32(0, antigo, 8188)) {
            antigo[8187] = 0;
            /* cheio: as linhas mais antigas saem do índice (as sessões continuam no cartão) para a nova sempre entrar
             * (achado B3, 13/11); a 1ª linha é o cabeçalho e fica */
            char *velho = (char *)antigo + 512, *corpo = strchr(velho, '\n');
            int tirou = 0;
            while (corpo && (int)(strlen(velho) + (size_t)lp) >= (int)sizeof ind - 1) {
                char *nl = strchr(corpo + 1, '\n');
                if (!nl) break;
                memmove(corpo + 1, nl + 1, strlen(nl + 1) + 1);
                tirou++;
            }
            if (tirou) Bancada_Log("PS1ENGINE:BANCADA INDICE cheio: %d linha(s) antiga(s) tirada(s) do indice (as sessoes ficam no cartao)", tirou);
            bancada_texto_anexar(ind, sizeof ind, &ip, "%s", velho);
        } else {
            bancada_texto_anexar(ind, sizeof ind, &ip, "sessao;id;familia;placa;estado\n");
        }
        bancada_texto_anexar(ind, sizeof ind, &ip, "%s", linha);
        Cabecalho(s_bloco, "BANCADA INDICE");
        memcpy(s_bloco + 512, ind, (size_t)ip + 1);
        crc = Crc32(0, s_bloco, 8188);
        memcpy(s_bloco + 8188, &crc, 4);
        ok = Cartao_Gravar(idx, s_bloco);
    }
    bancada_texto_anexar(resumo, max, &rp, "%s em bu00:%s (1 bloco)", ok ? "Gravado" : "FALHOU", nome);
    Bancada_Log("PS1ENGINE:BANCADA SALVAR cartao %s bu00:%s", ok ? "OK" : "FAIL", nome);
    Bancada_Log("PS1ENGINE:BANCADA SESSAO id=%s numero=%d %s", id, sessao, g_F.cancelada ? "parcial" : "completa");
    return ok;
}
