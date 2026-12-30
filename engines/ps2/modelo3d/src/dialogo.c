#include "dialogo.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>

typedef struct {
    char nome[48];
    char texto[DIALOGO_TEXTO];
    int velocidade, numero;
    char opcoes[DIALOGO_OPCOES][DIALOGO_OPCAO_MAX]; /* EF59 */
    int n_opcoes;
} Fala;
static int s_sel, s_escolhida; /* EF59: a opção marcada e a escolha da última fala fechada */

static Fala s_fila[DIALOGO_FILA];
static int s_ini, s_n, s_proximo_numero = 1;
static int (*s_largura)(const char *);
/* a fala aberta: as linhas todas (quebradas), a página e as letras já mostradas dela */
static char s_linhas[64][DIALOGO_LINHA_MAX];
static int s_n_linhas, s_pagina, s_letras, s_aberta;
static char s_legenda[DIALOGO_LINHA_MAX];
static int s_legenda_quadros;
static int s_legenda_ligada = 1;
static int s_legenda_fundo = 1;   /* 0 = sombra, 1 = faixa escura, 2 = alto contraste */
static int s_aspecto_16_9 = 0;    /* 1 = compensa largura da UI/legenda para TV 16:9 */

static int LarguraPadrao(const char *s)
{
    int n = 0;
    for (const unsigned char *c = (const unsigned char *)s; *c; c++) n += *c >= 0x20;
    return n * 10;
}

/* F42: a letra começa neste byte (o início de uma UTF-8; os códigos das tags, abaixo de 32, não são letras) */
static int EhLetra(unsigned char c) { return (c & 0xC0) != 0x80 && c >= 0x20; }

/* F42: as tags do texto trocadas pelos bytes de controle (dialogo.h); a tag que não se entende fica como está */
static void Tags(const char *in, char *out, int max)
{
    static const char *const cores[] = { "padrao", "vermelho", "verde", "azul", "amarelo", "ciano", "cinza", "laranja" };
    int o = 0;
    while (*in && o < max - 1) {
        const char *f = in[0] == '\\' && in[1] && in[2] == '[' ? strchr(in + 3, ']') : 0;
        int lv = f ? (int)(f - (in + 3)) : 0, cod = 0;
        if (f && lv > 0 && lv < 16) {
            char v[16];
            memcpy(v, in + 3, (size_t)lv);
            v[lv] = 0;
            int n = atoi(v);
            if (in[1] == 'c') {
                for (int k = 0; k < 8; k++)
                    if (strcmp(v, cores[k]) == 0) cod = DIALOGO_COR_PADRAO + k;
            } else if (in[1] == 's' && n >= 1 && n <= 4) {
                cod = DIALOGO_VEL_1 + n - 1;
            } else if (in[1] == 'p' && n >= 1) {
                n = (n + 3) / 6;
                cod = DIALOGO_PAUSA_1 + (n < 1 ? 1 : n > 16 ? 16 : n) - 1;
            } else if (in[1] == 'b' && o + lv + 2 < max - 1) {
                out[o++] = '[';
                memcpy(out + o, v, (size_t)lv);
                o += lv;
                out[o++] = ']';
                in = f + 1;
                continue;
            }
        }
        if (cod) {
            out[o++] = (char)cod;
            in = f + 1;
        } else {
            out[o++] = *in++;
        }
    }
    out[o] = 0;
}

static int s_trava; /* depois da conversa: o movimento travado até soltar (Dialogo_Entrada) */

void Dialogo_Iniciar(int (*largura)(const char *))
{
    s_trava = 0;
    s_sel = s_escolhida = 0;
    s_largura = largura ? largura : LarguraPadrao;
    s_ini = s_n = 0;
    s_proximo_numero = 1;
    s_aberta = 0;
    s_legenda[0] = 0;
    s_legenda_quadros = 0;
}

/* quebra o texto em linhas de até `largura` pixels, sem cortar palavras (uma palavra maior que a linha vai sozinha);
 * o \n força a linha nova */
int Dialogo_Quebrar(const char *t, int largura, char linhas[][DIALOGO_LINHA_MAX], int max)
{
    if (!s_largura) s_largura = LarguraPadrao;
    int n = 0;
    char atual[DIALOGO_LINHA_MAX] = "";
    const char *p = t;
    while (*p && n < max) {
        if (*p == '\n') {
            snprintf(linhas[n++], DIALOGO_LINHA_MAX, "%s", atual);
            atual[0] = 0;
            p++;
            continue;
        }
        if (*p == ' ') {
            p++;
            continue;
        }
        const char *f = p;
        while (*f && *f != ' ' && *f != '\n') f++;
        char palavra[DIALOGO_LINHA_MAX];
        int lp = (int)(f - p) < DIALOGO_LINHA_MAX - 1 ? (int)(f - p) : DIALOGO_LINHA_MAX - 1;
        memcpy(palavra, p, (size_t)lp);
        palavra[lp] = 0;
        char tenta[DIALOGO_LINHA_MAX * 2];
        snprintf(tenta, sizeof tenta, "%s%s%s", atual, atual[0] ? " " : "", palavra);
        if (atual[0] && (s_largura(tenta) > largura || strlen(tenta) >= DIALOGO_LINHA_MAX)) {
            snprintf(linhas[n++], DIALOGO_LINHA_MAX, "%s", atual);
            snprintf(atual, sizeof atual, "%s", palavra);
        } else {
            size_t lt = strlen(tenta) < sizeof atual - 1 ? strlen(tenta) : sizeof atual - 1;
            memcpy(atual, tenta, lt);
            atual[lt] = 0;
        }
        p = f;
    }
    if (atual[0] && n < max) snprintf(linhas[n++], DIALOGO_LINHA_MAX, "%s", atual);
    return n;
}

static int Quebrar(const char *t, char linhas[][DIALOGO_LINHA_MAX], int max) { return Dialogo_Quebrar(t, DIALOGO_LARGURA, linhas, max); }

int Dialogo_Paginas(const char *texto)
{
    static char l[64][DIALOGO_LINHA_MAX];
    if (!s_largura) s_largura = LarguraPadrao;
    int n = Quebrar(texto, l, 64);
    return (n + DIALOGO_LINHAS - 1) / DIALOGO_LINHAS;
}

/* F42: a pausa que falta (quadros), a velocidade de uma tag \s (0 = a da fala) e a letra cujas tags já valeram */
static int s_espera, s_vel, s_tags_de = -1;

static void Abrir(void)
{
    if (s_n == 0) {
        s_aberta = 0;
        return;
    }
    s_n_linhas = Quebrar(s_fila[s_ini].texto, s_linhas, 64);
    s_pagina = 0;
    s_letras = 0;
    s_sel = 0;
    s_aberta = 1;
    s_espera = s_vel = 0;
    s_tags_de = -1;
}

int Dialogo_Falar(const char *nome, const char *texto, int velocidade)
{
    if (!s_largura) s_largura = LarguraPadrao;
    if (s_n >= DIALOGO_FILA) return 0;
    Fala *f = &s_fila[(s_ini + s_n) % DIALOGO_FILA];
    snprintf(f->nome, sizeof f->nome, "%s", nome ? nome : "");
    Tags(texto ? texto : "", f->texto, (int)sizeof f->texto);
    f->velocidade = velocidade > 0 ? velocidade : 1;
    f->numero = s_proximo_numero++;
    f->n_opcoes = 0;
    s_n++;
    if (!s_aberta) Abrir();
    return f->numero;
}

int Dialogo_FalarEscolhas(const char *nome, const char *texto, int velocidade, const char *const *opcoes, int n)
{
    int num = Dialogo_Falar(nome, texto, velocidade);
    if (!num || !opcoes) return num;
    Fala *f = &s_fila[(s_ini + s_n - 1) % DIALOGO_FILA];
    if (n > DIALOGO_OPCOES) n = DIALOGO_OPCOES;
    for (int i = 0; i < n; i++) snprintf(f->opcoes[i], DIALOGO_OPCAO_MAX, "%s", opcoes[i] ? opcoes[i] : "");
    f->n_opcoes = n > 0 ? n : 0;
    return num;
}

int Dialogo_Aberto(void) { return s_aberta; }

static int s_ret_atlas = -1, s_ret_quadro; /* EF59: o retrato */

void Dialogo_Retrato(int atlas, int quadro)
{
    s_ret_atlas = atlas;
    s_ret_quadro = quadro;
}

int Dialogo_RetratoAtual(int *atlas, int *quadro)
{
    if (!s_aberta || s_ret_atlas < 0) return 0;
    *atlas = s_ret_atlas;
    *quadro = s_ret_quadro;
    return 1;
}

/* as letras (UTF-8: cada letra é 1 byte de início + os de continuação 10xxxxxx) da página atual */
static int LetrasPagina(void)
{
    int total = 0;
    for (int i = s_pagina * DIALOGO_LINHAS; i < s_n_linhas && i < (s_pagina + 1) * DIALOGO_LINHAS; i++)
        for (const unsigned char *c = (const unsigned char *)s_linhas[i]; *c; c++) total += EhLetra(*c);
    return total;
}

/* F42: mostra até passo letras, parando numa pausa (\p ou a pontuação): as tags antes da próxima letra valem uma vez */
static void Revelar(int passo, int total)
{
    while (passo-- > 0 && s_letras < total && s_espera == 0) {
        int k = 0, achou = 0;
        unsigned char antes = 0, depois = 0;
        for (int i = s_pagina * DIALOGO_LINHAS; i < s_n_linhas && i < (s_pagina + 1) * DIALOGO_LINHAS && !achou; i++) {
            for (const unsigned char *c = (const unsigned char *)s_linhas[i]; *c; c++) {
                if (EhLetra(*c)) {
                    if (k == s_letras) {
                        antes = *c;
                        depois = c[1];
                        achou = 1;
                        break;
                    }
                    k++;
                } else if (k == s_letras && s_tags_de != s_letras) {
                    if (*c >= DIALOGO_VEL_1 && *c <= DIALOGO_VEL_4) s_vel = *c - DIALOGO_VEL_1 + 1;
                    else if (*c >= DIALOGO_PAUSA_1 && *c <= DIALOGO_PAUSA_16) s_espera += 6 * (*c - DIALOGO_PAUSA_1 + 1);
                }
            }
        }
        if (s_tags_de != s_letras) {
            s_tags_de = s_letras;
            if (s_espera > 0) return;
        }
        s_letras++;
        /* a pontuação no fim de uma palavra (ou da linha) segura um pouco: o ponto 12 quadros, a vírgula 6 */
        if (depois == 0 || depois == ' ') s_espera += (antes == '.' || antes == '!' || antes == '?') ? 12 : (antes == ',' || antes == ';') ? 6 : 0;
    }
}

static int s_ritmo = 1, s_meio;
void Dialogo_Ritmo(int ritmo) { s_ritmo = ritmo < 0 ? 0 : (ritmo > 2 ? 2 : ritmo); }

int Dialogo_Quadro(int x_novo)
{
    if (s_legenda_quadros > 0 && --s_legenda_quadros == 0) s_legenda[0] = 0;
    if (!s_aberta) return 0;
    int total = LetrasPagina();
    if (s_letras < total) {
        int passo = s_vel ? s_vel : s_fila[s_ini].velocidade;
        if (s_ritmo == 2) passo *= 2;
        else if (s_ritmo == 0 && (s_meio ^= 1) == 0) passo = 0; /* lento: as letras de um quadro sim, outro não */
        if (s_espera > 0) s_espera--;
        else Revelar(passo, total);
        if (x_novo) { /* o X completa a página (e corta a pausa) */
            s_letras = total;
            s_espera = 0;
        }
        return 0;
    }
    if (!x_novo) return 0;
    /* completa e X: a próxima página, a próxima fala ou o fim */
    s_espera = 0;
    s_tags_de = -1;
    if ((s_pagina + 1) * DIALOGO_LINHAS < s_n_linhas) {
        s_pagina++;
        s_letras = 0;
        return 0;
    }
    int fechou = s_fila[s_ini].numero;
    s_escolhida = s_fila[s_ini].n_opcoes > 0 ? s_sel + 1 : 0;
    s_ini = (s_ini + 1) % DIALOGO_FILA;
    s_n--;
    Abrir();
    return fechou;
}

int Dialogo_Opcoes(const char *op[DIALOGO_OPCOES], int *sel)
{
    *sel = s_sel;
    if (!s_aberta || (s_pagina + 1) * DIALOGO_LINHAS < s_n_linhas || s_letras < LetrasPagina()) return 0;
    const Fala *f = &s_fila[s_ini];
    for (int i = 0; i < f->n_opcoes; i++) op[i] = f->opcoes[i];
    return f->n_opcoes;
}

void Dialogo_Direcao(int d)
{
    const char *op[DIALOGO_OPCOES];
    int sel, n = Dialogo_Opcoes(op, &sel);
    if (n > 0 && d != 0) s_sel = (s_sel + (d > 0 ? 1 : n - 1)) % n;
}

int Dialogo_Escolhida(void) { return s_escolhida; }

void Dialogo_Legenda(const char *texto, int quadros)
{
    if (!s_legenda_ligada && texto && texto[0]) return;
    Tags(texto ? texto : "", s_legenda, (int)sizeof s_legenda);
    s_legenda_quadros = s_legenda[0] ? (quadros > 0 ? quadros : 1) : 0;
}

void Dialogo_LegendaLigada(int ligada)
{
    s_legenda_ligada = ligada ? 1 : 0;
    if (!s_legenda_ligada) {
        s_legenda[0] = 0;
        s_legenda_quadros = 0;
    }
}

void Dialogo_LegendaFundo(int modo)
{
    if (modo < 0) modo = 0;
    if (modo > 2) modo = 2;
    s_legenda_fundo = modo;
}

void Dialogo_Aspecto16x9(int ativa)
{
    s_aspecto_16_9 = ativa ? 1 : 0;
}

void Dialogo_EstadoAcessibilidade(int *ligada, int *fundo, int *aspecto_16_9)
{
    if (ligada) *ligada = s_legenda_ligada;
    if (fundo) *fundo = s_legenda_fundo;
    if (aspecto_16_9) *aspecto_16_9 = s_aspecto_16_9;
}

static int LarguraUtil(void)
{
    /* Em 16:9 a TV estica pixels 4:3 em ~1.33x: reduz a largura util para 3/4 (420 px)
     * e centraliza o bloco para manter proporcao legivel sem esticar a UI. */
    return s_aspecto_16_9 ? (DIALOGO_LARGURA * 3) / 4 : DIALOGO_LARGURA;
}

int Dialogo_TesteAcessibilidade(char *msg, int max)
{
    int l_ant = s_legenda_ligada, f_ant = s_legenda_fundo, a_ant = s_aspecto_16_9;
    const char *nome, *leg;
    char li[DIALOGO_LINHAS][DIALOGO_LINHA_MAX];
    int completa;

    Dialogo_LegendaLigada(0);
    Dialogo_Legenda("Nao deveria aparecer", 60);
    Dialogo_Linhas(&nome, li, &completa, &leg);
    int ocultou = (leg == 0);

    Dialogo_LegendaLigada(1);
    Dialogo_LegendaFundo(9); /* deve saturar em 2 */
    Dialogo_Aspecto16x9(1);
    int gl, gf, ga;
    Dialogo_EstadoAcessibilidade(&gl, &gf, &ga);
    int w16 = LarguraUtil();
    Dialogo_Aspecto16x9(0);
    int w4 = LarguraUtil();

    Dialogo_Legenda("Teste acessibilidade", 60);
    Dialogo_Linhas(&nome, li, &completa, &leg);
    int mostrou = (leg != 0 && strcmp(leg, "Teste acessibilidade") == 0);

    Dialogo_Legenda("", 0);
    s_legenda_ligada = l_ant;
    s_legenda_fundo = f_ant;
    s_aspecto_16_9 = a_ant;

    int ok = ocultou && mostrou && gl == 1 && gf == 2 && ga == 1 && w16 == (DIALOGO_LARGURA * 3) / 4 && w4 == DIALOGO_LARGURA;
    if (msg)
        snprintf(msg, (size_t)max, "oculta=%d mostra=%d fundo_clamp=%d w4=%d w16=%d", ocultou, mostrou, gf, w4, w16);
    return ok;
}

int Dialogo_Linhas(const char **nome, char linhas[DIALOGO_LINHAS][DIALOGO_LINHA_MAX], int *completa, const char **legenda)
{
    *legenda = s_legenda[0] ? s_legenda : 0;
    *completa = 0;
    *nome = 0;
    if (!s_aberta) return 0;
    *nome = s_fila[s_ini].nome;
    int resta = s_letras, n = 0;
    for (int i = s_pagina * DIALOGO_LINHAS; i < s_n_linhas && i < (s_pagina + 1) * DIALOGO_LINHAS; i++, n++) {
        /* copia até as letras que já apareceram (uma letra UTF-8 vai inteira) */
        const unsigned char *c = (const unsigned char *)s_linhas[i];
        int b = 0;
        while (c[b]) {
            if (!EhLetra(c[b])) { /* F42: os códigos das tags vão junto (a cor vale para a letra seguinte) */
                b++;
                continue;
            }
            if (resta == 0) break;
            b++;
            while ((c[b] & 0xC0) == 0x80) b++;
            resta--;
        }
        memcpy(linhas[n], s_linhas[i], (size_t)b);
        linhas[n][b] = 0;
    }
    *completa = s_letras >= LetrasPagina();
    return n;
}

u32 Dialogo_Entrada(u32 botoes, int conversando, u32 movimento)
{
    if (conversando) {
        s_trava = 1;
        return 0;
    }
    if (s_trava) {
        if (botoes & movimento) return botoes & ~movimento;
        s_trava = 0;
    }
    return botoes;
}

int Dialogo_Teste(char *msg, int max)
{
    int (*antes)(const char *) = s_largura;
    Dialogo_Iniciar(antes);
    int erros = 0;
    /* a quebra: um texto de 40 palavras de 9 letras ("palavra01" ...) com a largura de cada linha < 560 */
    char longo[DIALOGO_TEXTO] = "";
    for (int i = 0; i < 40; i++) {
        size_t l = strlen(longo);
        snprintf(longo + l, sizeof longo - l, "%spalavra%02d", i ? " " : "", i);
    }
    static char l[64][DIALOGO_LINHA_MAX];
    int nl = Quebrar(longo, l, 64), maior = 0, palavras = 0;
    for (int i = 0; i < nl; i++) {
        int w = s_largura(l[i]);
        if (w > maior) maior = w;
        for (const char *c = l[i]; *c; c++) palavras += *c == 'p';
    }
    int paginas = Dialogo_Paginas(longo);
    erros += maior > DIALOGO_LARGURA || palavras != 40 || nl < 2 || paginas != (nl + 2) / 3;
    /* a máquina de escrever: "Ação já!" tem 8 letras (12 bytes não): na velocidade 1, 3 quadros = "Açã" */
    Dialogo_Falar("Velho", "Ação já!", 1);
    int f2 = Dialogo_Falar("Velho", longo, 2);
    const char *nome, *leg;
    char li[DIALOGO_LINHAS][DIALOGO_LINHA_MAX];
    int completa;
    for (int q = 0; q < 3; q++) Dialogo_Quadro(0);
    Dialogo_Linhas(&nome, li, &completa, &leg);
    erros += strcmp(li[0], "A\xc3\xa7\xc3\xa3") != 0 || completa || strcmp(nome, "Velho") != 0;
    char tres[DIALOGO_LINHA_MAX];
    memcpy(tres, li[0], sizeof tres);
    /* o X completa; outro X passa para a 2ª fala (a 1ª fecha) */
    erros += Dialogo_Quadro(1) != 0;
    Dialogo_Linhas(&nome, li, &completa, &leg);
    erros += !completa || strcmp(li[0], "Ação já!") != 0;
    int fechou1 = Dialogo_Quadro(1);
    erros += fechou1 != 1 || !Dialogo_Aberto();
    /* a 2ª: X em cada página (completa e passa) até fechar */
    int fechou2 = 0, voltas = 0;
    while (Dialogo_Aberto() && voltas++ < 100) {
        Dialogo_Quadro(1);
        int f = Dialogo_Quadro(1);
        if (f) fechou2 = f;
    }
    erros += fechou2 != f2 || Dialogo_Aberto();
    /* a legenda some no tempo */
    Dialogo_Legenda("— Quem está aí?", 3);
    Dialogo_Linhas(&nome, li, &completa, &leg);
    int tinha = leg != 0;
    for (int q = 0; q < 3; q++) Dialogo_Quadro(0);
    Dialogo_Linhas(&nome, li, &completa, &leg);
    erros += !tinha || leg != 0;
    Dialogo_Iniciar(antes);
    /* (a mensagem sem os acentos: o registro de algumas rodadas perde os bytes fora do ASCII) */
    int letras_tres = 0;
    for (const unsigned char *c = (const unsigned char *)tres; *c; c++) letras_tres += (*c & 0xC0) != 0x80;
    snprintf(msg, (size_t)max, "40 palavras em %d linhas (a maior com %d px de %d) e %d paginas; a fala acentuada letra a letra (3 quadros: %d letras, %d bytes), o X completa e passa; 2 falas na fila fechadas (%d e %d); a legenda sumiu no tempo",
             nl, maior, DIALOGO_LARGURA, paginas, letras_tres, (int)strlen(tres), fechou1, fechou2);
    return erros == 0;
}

/* F42: as letras mostradas na 1ª linha */
static int LetrasLinha0(void)
{
    const char *nome, *leg;
    char li[DIALOGO_LINHAS][DIALOGO_LINHA_MAX];
    int completa, n = 0;
    if (Dialogo_Linhas(&nome, li, &completa, &leg) < 1) return -1;
    for (const unsigned char *c = (const unsigned char *)li[0]; *c; c++) n += EhLetra(*c);
    return n;
}

int Dialogo_TesteTags(char *msg, int max)
{
    while (Dialogo_Aberto()) Dialogo_Quadro(1);
    int (*antes)(const char *) = s_largura;
    int ritmo = s_ritmo;
    Dialogo_Iniciar(0);
    s_ritmo = 1;
    /* 1. a cor, o ponto (12 quadros), a pausa de 30 quadros e o botão: "Oi" vermelho "X" ". " [pausa] "Fim [X]" */
    Dialogo_Falar("T", "Oi\\c[vermelho]X\\c[padrao]. \\p[30]Fim \\b[X]", 1);
    const char *nome, *leg;
    char li[DIALOGO_LINHAS][DIALOGO_LINHA_MAX];
    int completa, q = 0, l16, l47, l49;
    while (q < 16) Dialogo_Quadro(0), q++;
    l16 = LetrasLinha0(); /* "Oi", "X", "." e a espera do ponto */
    while (q < 47) Dialogo_Quadro(0), q++;
    l47 = LetrasLinha0(); /* o espaço e a pausa de 30 */
    while (q < 49) Dialogo_Quadro(0), q++;
    l49 = LetrasLinha0();
    Dialogo_Quadro(1);
    Dialogo_Linhas(&nome, li, &completa, &leg);
    int texto = strcmp(li[0], "Oi\x02X\x01. \x14" "Fim [X]") == 0 && completa;
    Dialogo_Quadro(1);
    /* 2. a velocidade: \s[3] vale a partir da 1ª letra (no 2º quadro, 1 + 3) */
    Dialogo_Falar("T", "\\s[3]abcdefgh", 1);
    Dialogo_Quadro(0);
    Dialogo_Quadro(0);
    int vel = LetrasLinha0();
    while (Dialogo_Aberto()) Dialogo_Quadro(1);
    /* 3. a tag que não se entende fica no texto */
    Dialogo_Falar("T", "\\c[roxo]a", 1);
    Dialogo_Quadro(1);
    Dialogo_Linhas(&nome, li, &completa, &leg);
    int literal = strcmp(li[0], "\\c[roxo]a") == 0;
    while (Dialogo_Aberto()) Dialogo_Quadro(1);
    Dialogo_Iniciar(antes);
    s_ritmo = ritmo;
    snprintf(msg, (size_t)max, "letras em 16, 47 e 49 quadros: %d, %d, %d (o ponto segura 12, a pausa 30); cor e botao no texto: %s; \\s[3]: %d letras em 2 quadros; tag desconhecida literal: %s",
             l16, l47, l49, texto ? "sim" : "NAO", vel, literal ? "sim" : "NAO");
    return l16 == 4 && l47 == 5 && l49 == 6 && texto && vel == 4 && literal;
}

int Dialogo_TesteEscolhas(char *msg, int max)
{
    int (*antes)(const char *) = s_largura;
    Dialogo_Iniciar(antes);
    static const char *const OP[3] = { "Sim", "Nao", "Talvez" };
    const char *op[DIALOGO_OPCOES];
    int sel, erros = 0;
    int f1 = Dialogo_FalarEscolhas("Velho", "Vai descer ao porao?", 1, OP, 3);
    int f2 = Dialogo_Falar("Velho", "Entao va.", 100);
    /* a página ainda escrevendo: as opções não aparecem e o direcional não mexe */
    Dialogo_Quadro(0);
    int cedo = Dialogo_Opcoes(op, &sel);
    Dialogo_Direcao(1);
    erros += cedo != 0 || sel != 0;
    Dialogo_Quadro(1); /* o X completa a página */
    int n = Dialogo_Opcoes(op, &sel);
    erros += n != 3 || strcmp(op[2], "Talvez") != 0 || sel != 0;
    int s[4];
    Dialogo_Direcao(1);
    Dialogo_Opcoes(op, &s[0]);
    Dialogo_Direcao(1);
    Dialogo_Opcoes(op, &s[1]);
    Dialogo_Direcao(1); /* dá a volta para a primeira */
    Dialogo_Opcoes(op, &s[2]);
    Dialogo_Direcao(-1); /* e para trás, a última */
    Dialogo_Opcoes(op, &s[3]);
    erros += s[0] != 1 || s[1] != 2 || s[2] != 0 || s[3] != 2;
    int fechou1 = Dialogo_Quadro(1), e1 = Dialogo_Escolhida();
    erros += fechou1 != f1 || e1 != 3;
    /* a 2ª fala, sem escolhas: o direcional não faz nada e a escolha é 0 */
    Dialogo_Quadro(0);
    erros += Dialogo_Opcoes(op, &sel) != 0;
    int fechou2 = Dialogo_Quadro(1), e2 = Dialogo_Escolhida();
    erros += fechou2 != f2 || e2 != 0 || Dialogo_Aberto();
    /* o retrato (04/12): só com a caixa aberta; vale para a fala seguinte até mudar; -1 tira */
    int ra, rq, fechada, aberta, tirado;
    Dialogo_Retrato(2, 5);
    fechada = Dialogo_RetratoAtual(&ra, &rq);
    Dialogo_Falar("Velho", "Olhe.", 100);
    aberta = Dialogo_RetratoAtual(&ra, &rq);
    erros += fechada || !aberta || ra != 2 || rq != 5;
    Dialogo_Retrato(-1, 0);
    tirado = Dialogo_RetratoAtual(&ra, &rq);
    erros += tirado;
    Dialogo_Iniciar(antes);
    snprintf(msg, (size_t)max, "antes da pagina completa %d opcoes; depois %d; baixo %d %d, a volta %d, cima %d; a 1a fala (%d) fechou com a "
             "escolha %d de 3; a 2a (%d), sem escolhas, com %d; retrato fechada=%d aberta=%d tirado=%d",
             cedo, n, s[0], s[1], s[2], s[3], fechou1, e1, fechou2, e2, fechada, aberta, tirado);
    return erros == 0;
}

#ifndef DIALOGO_SO_LOGICA
/* ------------------------------------------------------------------ o desenho */
#include "texto.h"
#include <stdlib.h>
#include <malloc.h>
#include <kernel.h>
#include <dma.h>
#include <gif_tags.h>
#include <gs_gp.h>

static qword_t *AD(qword_t *q, u64 v, u64 r)
{
    q->dw[0] = v;
    q->dw[1] = r;
    return q + 1;
}

#define CAIXA_X0 DIALOGO_CAIXA_X0
#define CAIXA_ALTURA DIALOGO_CAIXA_ALTURA

qword_t *Dialogo_Bloco(qword_t *q, int x, int y, int largura, int centro, const char *texto, int r, int g, int b)
{
    char ll[DIALOGO_BLOCO_LINHAS][DIALOGO_LINHA_MAX];
    int nl = Dialogo_Quebrar(texto, largura, ll, DIALOGO_BLOCO_LINHAS);
    for (int i = 0; i < nl; i++) {
        int lx = centro ? x + (largura - Texto_Largura(ll[i])) / 2 : x, ly = y + DIALOGO_ENTRELINHA * i;
        /* a sombra preta 2 px abaixo e à direita: a letra fica legível sobre o 3D claro e no filtro anti-tremor do 480i */
        q = Texto_Desenhar(q, lx + 2, ly + 2, ll[i], 0, 0, 0);
        q = Texto_Desenhar(q, lx, ly, ll[i], r, g, b);
    }
    return q;
}

qword_t *Dialogo_Desenhar(qword_t *q, int largura, int altura)
{
    const char *nome, *leg;
    char li[DIALOGO_LINHAS][DIALOGO_LINHA_MAX];
    int completa, n = Dialogo_Linhas(&nome, li, &completa, &leg);
    int y0 = altura - CAIXA_ALTURA - 18;
    if (s_aberta) {
        /* a caixa: um azul bem escuro meio transparente, (Cs - Cd) * As + Cd com As = 100 de 128 */
        int ox = 2048 - largura / 2, oy = 2048 - altura / 2, k = 0;
        qword_t *tag = q++;
        q = AD(q, GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1), k++;
        q = AD(q, GS_SET_ALPHA(0, 1, 0, 1, 0), GS_REG_ALPHA_1), k++;
        q = AD(q, GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 1, 0, 0, 0, 0), GS_REG_PRIM), k++;
        q = AD(q, GS_SET_RGBAQ(8, 10, 30, 100, 0x3F800000), GS_REG_RGBAQ), k++;
        q = AD(q, GS_SET_XYZ((ox + CAIXA_X0) << 4, (oy + y0) << 4, 0), GS_REG_XYZ2), k++;
        q = AD(q, GS_SET_XYZ((ox + largura - CAIXA_X0) << 4, (oy + y0 + CAIXA_ALTURA) << 4, 0), GS_REG_XYZ2), k++;
        q = AD(q, GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 2), GS_REG_TEST_1), k++;
        tag->dw[0] = GIF_SET_TAG(k, 0, 0, 0, GIF_FLG_PACKED, 1);
        tag->dw[1] = GIF_REG_AD;
        if (nome && nome[0]) q = Texto_Desenhar(q, CAIXA_X0 + 20, y0 + 6, nome, 128, 120, 40);
        for (int i = 0; i < n; i++) q = Texto_Desenhar(q, CAIXA_X0 + 20, y0 + 26 + 22 * i, li[i], 120, 120, 120);
        const char *op[DIALOGO_OPCOES];
        int sel, no = Dialogo_Opcoes(op, &sel);
        if (completa && no == 0) q = Texto_Desenhar(q, largura - CAIXA_X0 - 30, y0 + CAIXA_ALTURA - 24, ">", 128, 120, 40);
        if (no > 0) {
            /* EF59: as opções numa caixa menor em cima da do diálogo, à direita; a escolhida em amarelo com a seta */
            int ch = 12 + 22 * no, cy = y0 - ch - 6, cx = largura - CAIXA_X0 - 240, j = 0;
            qword_t *t2 = q++;
            q = AD(q, GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1), j++;
            q = AD(q, GS_SET_ALPHA(0, 1, 0, 1, 0), GS_REG_ALPHA_1), j++;
            q = AD(q, GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 1, 0, 0, 0, 0), GS_REG_PRIM), j++;
            q = AD(q, GS_SET_RGBAQ(8, 10, 30, 100, 0x3F800000), GS_REG_RGBAQ), j++;
            q = AD(q, GS_SET_XYZ((ox + cx) << 4, (oy + cy) << 4, 0), GS_REG_XYZ2), j++;
            q = AD(q, GS_SET_XYZ((ox + largura - CAIXA_X0) << 4, (oy + cy + ch) << 4, 0), GS_REG_XYZ2), j++;
            q = AD(q, GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 2), GS_REG_TEST_1), j++;
            t2->dw[0] = GIF_SET_TAG(j, 0, 0, 0, GIF_FLG_PACKED, 1);
            t2->dw[1] = GIF_REG_AD;
            for (int i = 0; i < no; i++) {
                if (i == sel) q = Texto_Desenhar(q, cx + 12, cy + 6 + 22 * i, ">", 128, 120, 40);
                q = Texto_Desenhar(q, cx + 32, cy + 6 + 22 * i, op[i], i == sel ? 128 : 120, 120, i == sel ? 40 : 120);
            }
        }
    }
    if (leg) {
        /* a legenda no meio, acima da caixa, com fundo configuravel (0=sombra, 1=faixa translucida, 2=alto contraste)
         * e compensacao de largura para TV 16:9 sem esticar a UI. */
        int lw = LarguraUtil();
        int lx0 = (largura - lw) / 2;
        char ll[DIALOGO_BLOCO_LINHAS][DIALOGO_LINHA_MAX];
        int nl = Dialogo_Quebrar(leg, lw, ll, DIALOGO_BLOCO_LINHAS);
        if (nl < 1) nl = 1;
        int ly0 = y0 - 30 - DIALOGO_ENTRELINHA * (nl - 1);
        if (s_legenda_fundo > 0) {
            int ox = 2048 - largura / 2, oy = 2048 - altura / 2, kf = 0;
            int bg_r = s_legenda_fundo == 2 ? 0 : 8;
            int bg_g = s_legenda_fundo == 2 ? 0 : 10;
            int bg_b = s_legenda_fundo == 2 ? 0 : 24;
            int bg_a = s_legenda_fundo == 2 ? 124 : 96;
            qword_t *tf = q++;
            q = AD(q, GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1), kf++;
            q = AD(q, GS_SET_ALPHA(0, 1, 0, 1, 0), GS_REG_ALPHA_1), kf++;
            q = AD(q, GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 1, 0, 0, 0, 0), GS_REG_PRIM), kf++;
            q = AD(q, GS_SET_RGBAQ(bg_r, bg_g, bg_b, bg_a, 0x3F800000), GS_REG_RGBAQ), kf++;
            q = AD(q, GS_SET_XYZ((ox + lx0 - 12) << 4, (oy + ly0 - 6) << 4, 0), GS_REG_XYZ2), kf++;
            q = AD(q, GS_SET_XYZ((ox + lx0 + lw + 12) << 4, (oy + ly0 + nl * DIALOGO_ENTRELINHA + 4) << 4, 0), GS_REG_XYZ2), kf++;
            q = AD(q, GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 2), GS_REG_TEST_1), kf++;
            tf->dw[0] = GIF_SET_TAG(kf, 0, 0, 0, GIF_FLG_PACKED, 1);
            tf->dw[1] = GIF_REG_AD;
        }
        q = Dialogo_Bloco(q, lx0, ly0, lw, 1, leg, 128, 128, 128);
    }
    return q;
}

int Dialogo_TesteTela(const framebuffer_t *tela, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int), char *msg, int max)
{
    int w = (int)tela->width, h = (int)tela->height, ox = 2048 - w / 2, oy = 2048 - h / 2;
    static qword_t pac[2048] __attribute__((aligned(64)));
    qword_t *q = pac, *tag = q++;
    int n = 0;
    /* um fundo cinza 200 embaixo; a caixa com o nome e uma linha por cima */
    q = AD(q, GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1), n++;
    q = AD(q, GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 0, 0, 0, 0, 0), GS_REG_PRIM), n++;
    q = AD(q, GS_SET_RGBAQ(200, 200, 200, 0x80, 0x3F800000), GS_REG_RGBAQ), n++;
    q = AD(q, GS_SET_XYZ(ox << 4, (oy + h - 160) << 4, 0), GS_REG_XYZ2), n++;
    q = AD(q, GS_SET_XYZ((ox + w) << 4, (oy + h) << 4, 0), GS_REG_XYZ2), n++;
    tag->dw[0] = GIF_SET_TAG(n, 0, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    int (*antes)(const char *) = s_largura;
    Dialogo_Iniciar(Texto_Largura);
    Dialogo_Falar("Velho", "Cuidado com o porão.", 100);
    Dialogo_Quadro(0);
    q = Dialogo_Desenhar(q, w, h);
    /* PM6: um bloco no meio, acima da caixa, com 2/3 da largura do texto (300 px na fonte de 16: o texto de 464 px):
     * quebra em 2 linhas, cada uma centralizada. DT-497: a largura vem da fonte do projeto (a ISO de teste usa a de 8) */
    static const char FRASE[] = "Siga a luz ate a igreja velha";
    int faixa = Texto_Largura(FRASE) * 2 / 3;
    q = Dialogo_Bloco(q, (w - faixa) / 2, h - 158, faixa, 1, FRASE, 128, 128, 128);
    Dialogo_Iniciar(antes);
    q->dw[0] = GIF_SET_TAG(1, 1, 0, 0, GIF_FLG_PACKED, 1);
    q->dw[1] = GIF_REG_AD;
    q++;
    q = AD(q, 1, GS_REG_FINISH);
    *(volatile u64 *)0x12001000 = 2;
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    dma_wait_fast();
    int voltas = 0;
    while (!(*(volatile u64 *)0x12001000 & 2) && ++voltas < 20000000)
        ;
    *(volatile u64 *)0x12001000 = 2;
    int y0 = h - CAIXA_ALTURA - 18;
    u32 *l = (u32 *)memalign(64, (size_t)w * 32 * 4);
    if (!l) {
        snprintf(msg, (size_t)max, "sem memoria");
        return 0;
    }
    /* as linhas do nome: os pixels amarelos (o nome) e, na mesma faixa, a caixa escura e o cinza fora dela */
    ler(tela, l, 0, y0 + 2, w, 32);
    int amarelos = 0;
    for (int i = 0; i < w * 32; i++) {
        u32 c = l[i];
        int r = (int)(c & 0xFF), g = (int)((c >> 8) & 0xFF), b = (int)((c >> 16) & 0xFF);
        amarelos += r > b + 40 && g > b + 30; /* o nome: o vermelho e o verde bem acima do azul */
    }
    int caixa = (int)(l[28 * w + 320] & 0xFF), fora = (int)(l[28 * w + 10] & 0xFF);
    /* o bloco: em cada faixa de linha (22 px), o branco da letra (o preto da sombra não conta) do x mínimo ao máximo */
    ler(tela, l, 0, h - 158, w, 32);
    int x0[2] = { w, w }, x1[2] = { -1, -1 }, sombra = 0;
    for (int y = 0; y < 32; y++) {
        int f = y < DIALOGO_ENTRELINHA ? 0 : 1;
        for (int x = 0; x < w; x++) {
            u32 c = l[y * w + x];
            int r = (int)(c & 0xFF), g = (int)((c >> 8) & 0xFF), b = (int)((c >> 16) & 0xFF);
            if (r > 230 && g > 230 && b > 230) {
                if (x < x0[f]) x0[f] = x;
                if (x > x1[f]) x1[f] = x;
            }
            sombra += r < 40 && g < 40 && b < 40;
        }
    }
    int meio0 = (x0[0] + x1[0]) / 2, meio1 = (x0[1] + x1[1]) / 2;
    int bloco = x1[0] > x0[0] && x1[1] > x0[1] && abs(meio0 - w / 2) <= 6 && abs(meio1 - w / 2) <= 6 && x1[0] - x0[0] <= faixa &&
                x1[1] - x0[1] < x1[0] - x0[0] && sombra > 50;
    free(l);
    snprintf(msg, (size_t)max, "a caixa do dialogo sobre o cinza 200: dentro %d (escura), fora %d; o nome com %d pixels amarelos; o bloco "
             "quebrado em 2 linhas centradas (x %d-%d e %d-%d, o meio %d e %d de %d), %d pixels de sombra",
             caixa, fora, amarelos, x0[0], x1[0], x0[1], x1[1], meio0, meio1, w / 2, sombra);
    return caixa < 80 && abs(fora - 200) <= 12 && amarelos > 20 && bloco;
}
#endif
