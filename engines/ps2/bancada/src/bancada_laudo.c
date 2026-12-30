/*
 * Bancada de diagnóstico (P75): o motor de laudo. O MESMO arquivo nas duas engines (o teste tools/bancada confere byte a
 * byte): projects/MeuJogoPS1/src/bancada_laudo.c e engines/ps2/bancada/src/bancada_laudo.c.
 * C99, sem float, sem malloc, sem recursão; o texto nunca passa do buffer (o erro 1.2/1 da auditoria do DIAG_CORE).
 */
#include "bancada_laudo.h"

#include <stdio.h>
#include <string.h>

void Bancada_SintomasZerar(BancadaSintomas *s)
{
    memset(s, 0, sizeof *s);
}

void Bancada_SintomaMarcar(BancadaSintomas *s, int sintoma, int intensidade, int quem)
{
    if (sintoma < 0 || sintoma >= BANCADA_SINTOMAS) return;
    if (intensidade < 0) intensidade = 0;
    if (intensidade > 3) intensidade = 3;
    if (intensidade > s->intensidade[sintoma] || (intensidade == s->intensidade[sintoma] && quem > s->quem[sintoma])) {
        s->intensidade[sintoma] = (unsigned char)intensidade;
        s->quem[sintoma] = (unsigned char)quem;
    }
}

int Bancada_SintomaPorId(const char *id)
{
    for (int i = 0; i < g_BancadaSintomasN; i++)
        if (strcmp(g_BancadaSintomas[i].id, id) == 0) return i;
    return -1;
}

int Bancada_FamiliaPorId(const char *id)
{
    for (int i = 0; i < g_BancadaFamiliasN; i++)
        if (strcmp(g_BancadaFamilias[i].id, id) == 0) return i;
    return -1;
}

/* 1 se a placa está na lista "GH-010,GH-012" (lista vazia = todas) */
static int PlacaNaLista(const char *lista, const char *placa)
{
    if (!lista[0] || !placa || !placa[0]) return 1;
    int n = (int)strlen(placa);
    const char *p = lista;
    while (*p) {
        const char *fim = strchr(p, ',');
        int k = fim ? (int)(fim - p) : (int)strlen(p);
        if (k == n && strncmp(p, placa, (size_t)n) == 0) return 1;
        if (!fim) break;
        p = fim + 1;
    }
    return 0;
}

/* a ordem do laudo: mais pontos primeiro; empate: a confiança melhor (manual = 0); depois a ordem da base */
static int Antes(const BancadaItem *a, const BancadaItem *b)
{
    if (a->pontos != b->pontos) return a->pontos > b->pontos;
    int ca = g_BancadaComponentes[a->componente].confianca, cb = g_BancadaComponentes[b->componente].confianca;
    if (ca != cb) return ca < cb;
    return a->componente < b->componente;
}

int Bancada_Laudo(int familia, const char *placa, const BancadaSintomas *s, BancadaItem *itens, int max)
{
    int n = 0;
    if (familia < 0 || familia >= g_BancadaFamiliasN || max <= 0) return 0;
    for (int c = 0; c < g_BancadaComponentesN; c++) {
        const BancadaComponente *k = &g_BancadaComponentes[c];
        if (!(k->familias & (1u << familia)) || !PlacaNaLista(k->placas, placa)) continue;
        int pontos = 0;
        for (int i = 0; i < k->n_pesos; i++) {
            const BancadaPeso *p = &g_BancadaPesos[k->primeiro_peso + i];
            pontos += p->peso * s->intensidade[p->sintoma];
        }
        if (pontos <= 0) continue;
        BancadaItem novo;
        novo.componente = (short)c;
        novo.pontos = (short)pontos;
        /* inserção ordenada; com a lista cheia, entra só se for antes do último */
        int pos = n;
        while (pos > 0 && Antes(&novo, &itens[pos - 1])) pos--;
        if (pos >= max) continue;
        int fim = n < max ? n : max - 1;
        for (int j = fim; j > pos; j--) itens[j] = itens[j - 1];
        itens[pos] = novo;
        if (n < max) n++;
    }
    return n;
}

int Bancada_FamiliaPs2PorMechacon(int major, int minor, int *regra_out)
{
    int coringa = -1;
    for (int i = 0; i < g_BancadaIdentPs2N; i++) {
        const BancadaIdentPs2 *r = &g_BancadaIdentPs2[i];
        if (r->mecha_major == 0) {
            coringa = i; /* a regra por exclusão (Mechacon até 4.x) */
            continue;
        }
        if (r->mecha_major == major && minor >= r->mecha_minor_min && minor <= r->mecha_minor_max) {
            if (regra_out) *regra_out = i;
            return r->familia;
        }
    }
    if (major >= 1 && major <= 4 && coringa >= 0) {
        if (regra_out) *regra_out = coringa;
        return g_BancadaIdentPs2[coringa].familia;
    }
    if (regra_out) *regra_out = -1;
    return -1;
}

int bancada_texto_anexarv(char *buf, int cap, int *pos, const char *fmt, va_list ap)
{
    if (!buf || cap <= 0) return 0;
    if (*pos < 0) *pos = 0;
    if (*pos >= cap - 1) {
        *pos = cap - 1;
        buf[cap - 1] = 0;
        return 0;
    }
    int livre = cap - *pos;
    int k = vsnprintf(buf + *pos, (unsigned int)livre, fmt, ap);
    if (k < 0) {
        buf[*pos] = 0;
        return 0;
    }
    if (k >= livre) {
        *pos = cap - 1;
        buf[cap - 1] = 0;
        return 0;
    }
    *pos += k;
    return 1;
}

int bancada_texto_anexar(char *buf, int cap, int *pos, const char *fmt, ...)
{
    va_list ap;
    va_start(ap, fmt);
    int r = bancada_texto_anexarv(buf, cap, pos, fmt, ap);
    va_end(ap);
    return r;
}

char *bancada_fmt_milesimos(char *buf, int cap, int milesimos, int casas, const char *unidade)
{
    static const int div[4] = { 1000, 100, 10, 1 };
    if (casas < 0) casas = 0;
    if (casas > 3) casas = 3;
    int neg = milesimos < 0;
    unsigned int v = (unsigned int)(neg ? -milesimos : milesimos);
    unsigned int passo = (unsigned int)div[casas];
    v = (v + passo / 2) / passo; /* arredondado para as casas pedidas */
    unsigned int escala = 1;
    for (int i = 0; i < casas; i++) escala *= 10;
    unsigned int inteiro = v / escala, frac = v % escala;
    int pos = 0;
    buf[0] = 0;
    bancada_texto_anexar(buf, cap, &pos, "%s%u", neg ? "-" : "", inteiro);
    if (casas > 0) {
        /* os zeros à esquerda da parte decimal montados à mão: o vsnprintf do SDK do PS1 não aceita a largura com '*' */
        char d[4];
        unsigned int f = frac;
        for (int i = casas - 1; i >= 0; i--) {
            d[i] = (char)('0' + f % 10u);
            f /= 10u;
        }
        d[casas] = 0;
        bancada_texto_anexar(buf, cap, &pos, ",%s", d);
    }
    if (unidade && unidade[0]) bancada_texto_anexar(buf, cap, &pos, " %s", unidade);
    return buf;
}

const char *Bancada_ConfiancaNome(int confianca)
{
    switch (confianca) {
    case BANCADA_CONF_MANUAL: return "manual de serviço";
    case BANCADA_CONF_COMUNIDADE: return "comunidade";
    default: return "a confirmar";
    }
}

static const char *QuemNome(int quem)
{
    return quem == BANCADA_QUEM_TECNICO ? "técnico" : (quem == BANCADA_QUEM_ENGINE ? "medido pela bancada" : "-");
}

int Bancada_LaudoTexto(char *buf, int cap, int *pos, int familia, const char *placa, const BancadaSintomas *s,
                       const BancadaItem *itens, int n)
{
    int ok = 1;
    char a[24], b[24];
    const char *fam = familia >= 0 && familia < g_BancadaFamiliasN ? g_BancadaFamilias[familia].nome : "(família não confirmada)";
    ok &= bancada_texto_anexar(buf, cap, pos, "LAUDO DA BANCADA\nFamília: %s\nPlaca: %s\n\nSintomas:\n", fam,
                               placa && placa[0] ? placa : "(não informada)");
    int algum = 0;
    for (int i = 0; i < BANCADA_SINTOMAS; i++) {
        if (!s->intensidade[i]) continue;
        algum = 1;
        ok &= bancada_texto_anexar(buf, cap, pos, "  - %s: intensidade %d (%s)\n", g_BancadaSintomas[i].nome, s->intensidade[i],
                                   QuemNome(s->quem[i]));
    }
    if (!algum) ok &= bancada_texto_anexar(buf, cap, pos, "  (nenhum sintoma marcado)\n");
    if (n == 0) {
        ok &= bancada_texto_anexar(buf, cap, pos, "\nNenhum componente da base ligado a estes sintomas nesta família.\n");
        return ok;
    }
    ok &= bancada_texto_anexar(buf, cap, pos,
                               "\nOnde medir, do mais provável ao menos provável (a bancada não afirma defeito: só aponta onde medir):\n");
    for (int i = 0; i < n; i++) {
        const BancadaComponente *k = &g_BancadaComponentes[itens[i].componente];
        ok &= bancada_texto_anexar(buf, cap, pos, "\n%d. %s (%s) - pontuação %d - %s\n", i + 1, k->designador, k->categoria,
                                   itens[i].pontos, i == 0 || itens[i].pontos * 2 > itens[0].pontos ? "mais provável" : "possível");
        ok &= bancada_texto_anexar(buf, cap, pos, "   Por quê:");
        for (int j = 0; j < k->n_pesos; j++) {
            const BancadaPeso *p = &g_BancadaPesos[k->primeiro_peso + j];
            if (s->intensidade[p->sintoma])
                ok &= bancada_texto_anexar(buf, cap, pos, " %s (peso %d x %d);", g_BancadaSintomas[p->sintoma].nome, p->peso,
                                           s->intensidade[p->sintoma]);
        }
        ok &= bancada_texto_anexar(buf, cap, pos, "\n");
        if (k->marcacao[0]) ok &= bancada_texto_anexar(buf, cap, pos, "   Marcação: %s\n", k->marcacao);
        if (k->malha[0]) ok &= bancada_texto_anexar(buf, cap, pos, "   Malha: %s\n", k->malha);
        if (k->tensao_mV >= 0) ok &= bancada_texto_anexar(buf, cap, pos, "   Tensão: %s\n", bancada_fmt_milesimos(a, sizeof a, k->tensao_mV, 1, "V"));
        if (k->corrente_mA >= 0) ok &= bancada_texto_anexar(buf, cap, pos, "   Corrente: %s\n", bancada_fmt_milesimos(a, sizeof a, k->corrente_mA, 2, "A"));
        if (k->bobina_min_mOhm >= 0)
            ok &= bancada_texto_anexar(buf, cap, pos, "   Bobina: %s a %s\n", bancada_fmt_milesimos(a, sizeof a, k->bobina_min_mOhm, 1, "Ω"),
                                       bancada_fmt_milesimos(b, sizeof b, k->bobina_max_mOhm, 1, "Ω"));
        if (k->topologia[0])
            ok &= bancada_texto_anexar(buf, cap, pos, "   Alimenta: %s (ligação: %s)\n", k->topologia, Bancada_ConfiancaNome(k->topologia_confianca));
        ok &= bancada_texto_anexar(buf, cap, pos, "   Como confirmar:\n");
        const char *p = k->procedimento;
        while (*p) {
            const char *fim = strchr(p, '\n');
            int len = fim ? (int)(fim - p) : (int)strlen(p);
            /* a linha copiada à mão: o vsnprintf do SDK do PS1 não tem a precisão ("%.*s") */
            char linha[200];
            int k = len < (int)sizeof linha - 1 ? len : (int)sizeof linha - 1;
            memcpy(linha, p, (size_t)k);
            linha[k] = 0;
            ok &= bancada_texto_anexar(buf, cap, pos, "     * %s\n", linha);
            if (!fim) break;
            p = fim + 1;
        }
        if (k->nota[0]) ok &= bancada_texto_anexar(buf, cap, pos, "   Atenção: %s\n", k->nota);
        ok &= bancada_texto_anexar(buf, cap, pos, "   Fonte: %s (confiança: %s)\n", k->fonte, Bancada_ConfiancaNome(k->confianca));
    }
    return ok;
}

/* ---- LAUDOTEST ---- */

static int Falha(char *msg, int max, const char *o_que)
{
    int pos = 0;
    msg[0] = 0;
    bancada_texto_anexar(msg, max, &pos, "%s", o_que);
    return 0;
}

int Bancada_TesteLaudo(char *msg, int max)
{
    BancadaSintomas s;
    BancadaItem itens[24];
    char t[64];
    int pos;

    /* 1) o anexar no limite: nunca passa do buffer e o texto fica terminado */
    /* com sentinelas depois do buffer: o vsnprintf do SDK do PS1 gravava o zero além do fim quando cortava (C1, 13/11) */
    struct { char b[8]; char sentinela[8]; } pq;
    char *pequeno = pq.b;
    pos = 0;
    memset(&pq, 'x', sizeof pq);
    int r1 = bancada_texto_anexar(pequeno, sizeof pq.b, &pos, "abc");
    int r2 = bancada_texto_anexar(pequeno, sizeof pq.b, &pos, "defghij");
    int r3 = bancada_texto_anexar(pequeno, sizeof pq.b, &pos, "k");
    if (!r1 || r2 || r3 || pos != 7 || pequeno[7] != 0 || strcmp(pequeno, "abcdefg") != 0)
        return Falha(msg, max, "anexar passou do buffer ou nao terminou o texto");
    for (int i = 0; i < (int)sizeof pq.sentinela; i++)
        if (pq.sentinela[i] != 'x') return Falha(msg, max, "o printf gravou depois do fim do buffer ao cortar o texto");

    /* 2) números com vírgula, sem float */
    if (strcmp(bancada_fmt_milesimos(t, sizeof t, 8000, 1, "V"), "8,0 V") || strcmp(bancada_fmt_milesimos(t, sizeof t, 800, 2, "A"), "0,80 A") ||
        strcmp(bancada_fmt_milesimos(t, sizeof t, 4650, 1, "Ω"), "4,7 Ω") || strcmp(bancada_fmt_milesimos(t, sizeof t, 2340, 2, "ms"), "2,34 ms") ||
        strcmp(bancada_fmt_milesimos(t, sizeof t, -31000, 0, "%"), "-31 %"))
        return Falha(msg, max, "formatacao em ponto fixo com virgula errada");

#if BANCADA_BASE_CONSOLE == 1
    /* no PS1 a base só tem as famílias do PS1: a vibração no modelo grande dá o PS602 (EXT +8V, peso 3: 9 pontos) em
     * primeiro e a ordem segue pontos e confiança */
    int fam = Bancada_FamiliaPorId("ps1_fat_pu18_pu22"), vib = Bancada_SintomaPorId("vibracao_nao_funciona");
    int foco = Bancada_SintomaPorId("leitor_sem_foco");
    if (fam < 0 || vib < 0 || foco < 0) return Falha(msg, max, "familia ou sintoma da base nao encontrado");
    Bancada_SintomasZerar(&s);
    Bancada_SintomaMarcar(&s, vib, 3, BANCADA_QUEM_TECNICO);
    int n = Bancada_Laudo(fam, "", &s, itens, 24);
    if (n < 1 || itens[0].pontos != 9 || strcmp(g_BancadaComponentes[itens[0].componente].designador, "PS602") != 0)
        return Falha(msg, max, "vibracao no PU-18/22/23 nao deu o PS602 com 9 pontos em primeiro");
    Bancada_SintomasZerar(&s);
    Bancada_SintomaMarcar(&s, foco, 3, BANCADA_QUEM_ENGINE);
    n = Bancada_Laudo(Bancada_FamiliaPorId("ps1_fat_pu18_pu22"), "", &s, itens, 24);
    for (int i = 1; i < n; i++) {
        int pa = itens[i - 1].pontos, pb = itens[i].pontos;
        int ca = g_BancadaComponentes[itens[i - 1].componente].confianca, cb = g_BancadaComponentes[itens[i].componente].confianca;
        if (pa < pb || (pa == pb && ca > cb)) return Falha(msg, max, "a ordem do laudo nao segue pontos e confianca");
    }
    if (Bancada_FamiliaPs2PorMechacon(6, 12, 0) != -1) return Falha(msg, max, "a base do PS1 nao devia ter a tabela do Mechacon");
    static struct { char b[600]; char sentinela[512]; } laudo;
    memset(laudo.sentinela, 0x5A, sizeof laudo.sentinela);
    pos = 0;
    Bancada_LaudoTexto(laudo.b, sizeof laudo.b, &pos, fam, "", &s, itens, n);
    if (pos != (int)strlen(laudo.b) || pos > (int)sizeof laudo.b - 1) return Falha(msg, max, "o texto do laudo passou do buffer");
    for (int i = 0; i < (int)sizeof laudo.sentinela; i++)
        if (laudo.sentinela[i] != 0x5A) return Falha(msg, max, "o texto do laudo gravou depois do fim do buffer");
#else
    /* 3) vibração no SCPH-50000: o PS007 (CON_+8V, manual) em primeiro */
    int fam = Bancada_FamiliaPorId("ps2_fat_v9_v10"), vib = Bancada_SintomaPorId("vibracao_nao_funciona");
    if (fam < 0 || vib < 0) return Falha(msg, max, "familia ou sintoma da base nao encontrado");
    Bancada_SintomasZerar(&s);
    Bancada_SintomaMarcar(&s, vib, 3, BANCADA_QUEM_TECNICO);
    int n = Bancada_Laudo(fam, "GH-023", &s, itens, 24);
    if (n < 1 || strcmp(g_BancadaComponentes[itens[0].componente].designador, "PS007") != 0 || itens[0].pontos != 9)
        return Falha(msg, max, "vibracao no GH-023 nao deu o PS007 com 9 pontos em primeiro");

    /* 3b) o relógio que não guarda a hora no SCPH-50000 (GH-026): a bateria BT101 (CR2032, manual) em primeiro, 9 pontos;
     * no Slim 9000x a bateria "a confirmar" (BC7) */
    int rtc = Bancada_SintomaPorId("relogio_nao_guarda_hora");
    if (rtc < 0) return Falha(msg, max, "sintoma do relogio nao encontrado na base");
    Bancada_SintomasZerar(&s);
    Bancada_SintomaMarcar(&s, rtc, 3, BANCADA_QUEM_ENGINE);
    n = Bancada_Laudo(fam, "GH-026", &s, itens, 24);
    if (n < 1 || strcmp(g_BancadaComponentes[itens[0].componente].designador, "BT101") != 0 || itens[0].pontos != 9)
        return Falha(msg, max, "relogio que nao guarda a hora no GH-026 nao deu o BT101 com 9 pontos em primeiro");
    n = Bancada_Laudo(Bancada_FamiliaPorId("ps2_slim_9000x"), "", &s, itens, 24);
    if (n < 1 || g_BancadaComponentes[itens[0].componente].categoria[0] != 'b')
        return Falha(msg, max, "relogio que nao guarda a hora no Slim 9000x nao deu a bateria em primeiro");

    /* 4) a ordem e o desempate: pontos decrescentes; no empate, a confiança melhor primeiro */
    int foco = Bancada_SintomaPorId("leitor_sem_foco");
    Bancada_SintomasZerar(&s);
    Bancada_SintomaMarcar(&s, foco, 3, BANCADA_QUEM_ENGINE);
    n = Bancada_Laudo(fam, "", &s, itens, 24);
    if (n < 4) return Falha(msg, max, "leitor sem foco deu menos de 4 itens no SCPH-50000");
    for (int i = 1; i < n; i++) {
        int pa = itens[i - 1].pontos, pb = itens[i].pontos;
        int ca = g_BancadaComponentes[itens[i - 1].componente].confianca, cb = g_BancadaComponentes[itens[i].componente].confianca;
        if (pa < pb || (pa == pb && ca > cb)) return Falha(msg, max, "a ordem do laudo nao segue pontos e confianca");
    }

    /* 5) o corte pela placa: o PS014 (CON_+3.4V) só existe no GH-023 */
    int ctrl = Bancada_SintomaPorId("controle_sem_resposta");
    Bancada_SintomasZerar(&s);
    Bancada_SintomaMarcar(&s, ctrl, 2, BANCADA_QUEM_ENGINE);
    int n23 = Bancada_Laudo(fam, "GH-023", &s, itens, 24);
    int n26 = Bancada_Laudo(fam, "GH-026", &s, itens, 24);
    if (n23 != n26 + 1) return Falha(msg, max, "o corte pela placa (PS014 so no GH-023) nao funcionou");

    /* 6) a lista cheia guarda os melhores: com max = 1 o primeiro é o mesmo do laudo inteiro */
    Bancada_SintomasZerar(&s);
    Bancada_SintomaMarcar(&s, foco, 3, BANCADA_QUEM_ENGINE);
    BancadaItem um;
    n = Bancada_Laudo(fam, "", &s, itens, 24);
    if (Bancada_Laudo(fam, "", &s, &um, 1) != 1 || um.componente != itens[0].componente)
        return Falha(msg, max, "com a lista cheia o laudo perdeu o mais provavel");

    /* 7) o Mechacon: 6.12 -> Slim 9000x; 5.6 -> SCPH-50000; 3.x -> FAT antiga (a confirmar) */
    if (Bancada_FamiliaPs2PorMechacon(6, 12, 0) != Bancada_FamiliaPorId("ps2_slim_9000x") ||
        Bancada_FamiliaPs2PorMechacon(5, 6, 0) != fam || Bancada_FamiliaPs2PorMechacon(6, 4, 0) != Bancada_FamiliaPorId("ps2_slim_7000x") ||
        Bancada_FamiliaPs2PorMechacon(3, 0, 0) != Bancada_FamiliaPorId("ps2_fat_v1_v8") || Bancada_FamiliaPs2PorMechacon(9, 0, 0) != -1)
        return Falha(msg, max, "a tabela Mechacon -> familia nao deu o esperado");

    /* 8) o texto do laudo cabe num buffer pequeno sem estourar */
    static char laudo[600];
    pos = 0;
    Bancada_LaudoTexto(laudo, sizeof laudo, &pos, fam, "GH-023", &s, itens, n);
    if (pos != (int)strlen(laudo) || pos > (int)sizeof laudo - 1) return Falha(msg, max, "o texto do laudo passou do buffer");
#endif

    pos = 0;
    msg[0] = 0;
    bancada_texto_anexar(msg, max, &pos, "%d componentes, %d sintomas, %d familias; ordem, desempate, placa, Mechacon e texto certos",
                         g_BancadaComponentesN, g_BancadaSintomasN, g_BancadaFamiliasN);
    return 1;
}
