#include "boca.h"

#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "ator.h"
#include "som.h"
#include "voz.h"

static const unsigned char *s_t;
static int s_passos, s_voz, s_som = -1, s_canal = -1, s_quadros;
static int s_falante = -1;

static int MesmoNome(const char *a, const char *b)
{
    for (; *a && *b; a++, b++) {
        char x = (*a >= 'a' && *a <= 'z') ? (char)(*a - 32) : *a, y = (*b >= 'a' && *b <= 'z') ? (char)(*b - 32) : *b;
        if (x != y) return 0;
    }
    return *a == *b;
}

int Boca_Tabela(const char *nome)
{
    if (!nome) return -1;
    for (int i = 0; i < g_BocaIaCount; i++)
        if (g_BocaIa[i].nome && MesmoNome(g_BocaIa[i].nome, nome)) return i;
    return -1;
}

void Boca_Comecar(const unsigned char *t, int passos, int voz, int som, int canal)
{
    s_t = t;
    s_passos = passos;
    s_voz = voz;
    s_som = som;
    s_canal = canal;
    s_quadros = 0;
}

void Boca_Parar(void) { s_t = 0; }

void Boca_Voz(const char *caminho)
{
    int i = Boca_Tabela(caminho);
    if (i >= 0) Boca_Comecar(g_BocaIa[i].t, g_BocaIa[i].passos, 1, -1, -1);
}

void Boca_Som(int som, int canal)
{
    if (som < 0 || som >= g_SonsCount || canal < 0) return;
    int i = Boca_Tabela(g_Sons[som].nome);
    if (i >= 0) Boca_Comecar(g_BocaIa[i].t, g_BocaIa[i].passos, 0, som, canal);
}

void Boca_Falante(int ent) { s_falante = ent; }
int Boca_FalanteAtual(void) { return s_falante; }

void Boca_Quadro(void)
{
    if (!s_t) return;
    if (s_voz) {
        if (!Voz_Tocando()) s_t = 0; /* a voz acabou ou foi parada: a boca fecha */
        return;
    }
    s_quadros++;
    /* o canal parou (o som acabou ou outro tomou o canal): a boca fecha; nos 2 primeiros quadros o SPU2 ainda liga a voz */
    if (s_canal >= 0 && s_quadros > 2 && !Som_Tocando(s_canal, s_som)) s_t = 0;
}

int Boca_PassoDaAmostra(int n) { return n < 0 ? 0 : n / BOCA_AMOSTRAS_PASSO; }

int Boca_Passo(void)
{
    if (!s_t) return 0;
    int k;
    if (s_voz) {
        int pedacos, esperas, amostras;
        Voz_Estado(&pedacos, &esperas, &amostras);
        k = Boca_PassoDaAmostra(amostras);
    } else {
        k = s_quadros * BOCA_HZ / 60;
    }
    if (k >= s_passos) {
        s_t = 0;
        return 0;
    }
    return s_t[k];
}

int Boca_Visema(int *visema)
{
    int p = Boca_Passo();
    if (visema) *visema = p >> 6;
    return p & BOCA_ABERTURA_MAX;
}

float Boca_GiroRad(int passo) { return (float)(passo & BOCA_ABERTURA_MAX) * ((float)BOCA_GRAUS * 3.14159265f / 180.0f) / (float)BOCA_ABERTURA_MAX; }

/* o nome tem o pedaço (sem diferença de maiúsculas) */
static int Tem(const char *nome, const char *pedaco)
{
    size_t n = strlen(pedaco);
    for (; *nome; nome++) {
        size_t k = 0;
        while (k < n && nome[k]) {
            char x = nome[k], y = pedaco[k];
            if (x >= 'A' && x <= 'Z') x = (char)(x + 32);
            if (x != y) break;
            k++;
        }
        if (k == n) return 1;
    }
    return 0;
}

/* o nome do osso da mandíbula: "mandib" (também "Mandí" "bula" com o í em UTF-8, que o editor de personagem grava),
 * "queixo" ou "jaw" */
static int EhMandibula(const char *n) { return Tem(n, "mandib") || Tem(n, "mand\xc3\xad" "b") || Tem(n, "queixo") || Tem(n, "jaw"); }

int Boca_OssoMandibula(int tipo)
{
    static signed char s_osso[ATORES_MAX];
    static unsigned char s_visto[ATORES_MAX];
    if (tipo < 0 || tipo >= ATORES_MAX || tipo >= g_AtoresIaCount) return -1;
    if (!s_visto[tipo]) {
        s_visto[tipo] = 1;
        s_osso[tipo] = -1;
        const AtorIa *a = &g_AtoresIa[tipo];
        for (int b = 0; a->ossos_nomes && a->p && b < a->p->ossos; b++) {
            const char *n = a->ossos_nomes[b];
            if (n && EhMandibula(n)) {
                s_osso[tipo] = (signed char)b;
                break;
            }
        }
    }
    return s_osso[tipo];
}

/* M = M · K, com K = T(j) Rx(a) T(-j) (as matrizes de 3 linhas de 4: saída = M x [x y z 1]) */
static void Pos(float *m, const float *j, float c, float s)
{
    float m1[3], m2[3];
    for (int r = 0; r < 3; r++) {
        m1[r] = m[r * 4 + 1] * c + m[r * 4 + 2] * s;
        m2[r] = -m[r * 4 + 1] * s + m[r * 4 + 2] * c;
    }
    /* a translação: M · (j - Rx·j) somada */
    float rj[3] = { j[0], j[1] * c - j[2] * s, j[1] * s + j[2] * c };
    float d[3] = { j[0] - rj[0], j[1] - rj[1], j[2] - rj[2] };
    for (int r = 0; r < 3; r++) {
        m[r * 4 + 3] += m[r * 4 + 0] * d[0] + m[r * 4 + 1] * d[1] + m[r * 4 + 2] * d[2];
        m[r * 4 + 1] = m1[r];
        m[r * 4 + 2] = m2[r];
    }
}

void Boca_Girar(const PersIa *p, int osso, float rad, float (*ossos)[12])
{
    if (!p || osso < 0 || osso >= p->ossos || rad == 0.0f) return;
    float c = cosf(rad), s = sinf(rad);
    const float *j = p->junta ? p->junta + osso * 3 : 0;
    float zero[3] = { 0, 0, 0 };
    for (int b = 0; b < p->ossos; b++) {
        /* o osso e quem descende dele (os dentes, a língua) */
        int x = b, desce = 0;
        for (int guarda = 0; x >= 0 && guarda < 256; guarda++) {
            if (x == osso) {
                desce = 1;
                break;
            }
            x = p->pai ? p->pai[x] : -1;
        }
        if (desce) Pos(ossos[b], j ? j : zero, c, s);
    }
}

void Boca_AplicarAtor(int ent, int tipo, float (*ossos)[12])
{
    if (!s_t || ent != s_falante) return;
    int osso = Boca_OssoMandibula(tipo);
    if (osso < 0) return;
    Boca_Girar(g_AtoresIa[tipo].p, osso, Boca_GiroRad(Boca_Passo()), ossos);
}

void Boca_AplicarJogador(const PersIa *p, float (*ossos)[12])
{
    if (!s_t || s_falante != BOCA_JOGADOR || !p || p->mandibula1 <= 0 || p->mandibula1 > p->ossos) return;
    Boca_Girar(p, p->mandibula1 - 1, Boca_GiroRad(Boca_Passo()), ossos);
}

/* ------------------------------------------------------------------ BOCATEST */

int Boca_Teste(char *msg, int max)
{
    static const unsigned char tab[32] = { 0x00, 0x7F, 0x9F, 0xC8, 0x00, 0x5A, 0x41, 0x00, 0x7F, 0x7F, 0x48, 0x90, 0xD0, 0x00, 0x60, 0x62,
                                           0x64, 0x66, 0x68, 0x6A, 0x6C, 0x6E, 0x70, 0x72, 0x74, 0x76, 0x78, 0x7A, 0x7C, 0x7E, 0x40, 0x00 };
    int erros = 0;
    /* 1: o passo pelas amostras (1600 por passo) */
    int t1 = Boca_PassoDaAmostra(0) == 0 && Boca_PassoDaAmostra(1599) == 0 && Boca_PassoDaAmostra(1600) == 1 && Boca_PassoDaAmostra(24000) == 15;
    erros += !t1;
    /* 2: uma voz de 2 s (silêncio, 48000 amostras a 24000 Hz) na memória, misturada em pedaços de 800 amostras */
    const int amostras = 2 * 24000, blocos = (amostras + 27) / 28;
    int tam = 48 + blocos * 16;
    unsigned char *vag = (unsigned char *)calloc((size_t)tam, 1);
    float *mix = (float *)malloc(800 * 2 * sizeof(float));
    int certos = 0, conferidos = 0, fechou = 0, primeiro_errado = -1;
    if (vag && mix) {
        memcpy(vag, "VAGp", 4);
        int dados = blocos * 16;
        vag[12] = (unsigned char)(dados >> 24); vag[13] = (unsigned char)(dados >> 16); vag[14] = (unsigned char)(dados >> 8); vag[15] = (unsigned char)dados;
        vag[18] = (unsigned char)(24000 >> 8); vag[19] = (unsigned char)(24000 & 0xFF);
        vag[48 + (blocos - 1) * 16 + 1] = 1; /* a marca de fim no último bloco */
        int antes = Voz_Tocando();
        if (!antes && Voz_TocarMemoria(vag, tam, 0)) {
            Boca_Comecar(tab, 32, 1, -1, -1);
            for (int volta = 0; volta < 200 && Voz_Tocando(); volta++) {
                memset(mix, 0, 800 * 2 * sizeof(float));
                Voz_Misturar(mix, 800);
                int pedacos, esperas, toc;
                Voz_Estado(&pedacos, &esperas, &toc);
                if (!Voz_Tocando()) break;
                int k = toc / BOCA_AMOSTRAS_PASSO, esperado = k < 32 ? tab[k] : 0;
                int got = Boca_Passo();
                conferidos++;
                if (got == esperado) certos++;
                else if (primeiro_errado < 0) primeiro_errado = k;
            }
            Boca_Quadro();
            fechou = Boca_Passo() == 0;
        }
        Voz_Parar();
    }
    free(vag);
    free(mix);
    int t2 = conferidos >= 50 && certos == conferidos && fechou;
    erros += !t2;
    /* 3: o giro num esqueleto de teste: a raiz e a mandíbula (a junta em 0, 1,5, 0,05), as matrizes identidade */
    static const int pai[2] = { -1, 0 };
    static const float junta[6] = { 0, 0, 0, 0, 1.5f, 0.05f };
    PersIa p;
    memset(&p, 0, sizeof p);
    p.ossos = 2;
    p.pai = pai;
    p.junta = junta;
    float ossos[2][12] = { { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0 }, { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0 } };
    float rad = Boca_GiroRad(0x7F);
    Boca_Girar(&p, 1, rad, ossos);
    /* o queixo em (0, 1,45, 0,13): 5 cm abaixo e 8 cm na frente da junta */
    float q[3] = { 0, 1.45f, 0.13f }, o[3];
    for (int r = 0; r < 3; r++) o[r] = ossos[1][r * 4] * q[0] + ossos[1][r * 4 + 1] * q[1] + ossos[1][r * 4 + 2] * q[2] + ossos[1][r * 4 + 3];
    float dy = o[1] - 1.5f, dz = o[2] - 0.05f, l2 = dy * dy + dz * dz, l0 = 0.05f * 0.05f + 0.08f * 0.08f;
    int raiz_igual = ossos[0][5] == 1.0f && ossos[0][3] == 0.0f;
    int t3 = fabsf(rad - 18.0f * 3.14159265f / 180.0f) < 1e-4f && o[1] < 1.45f - 0.01f && o[2] < 0.13f && fabsf(l2 - l0) < 1e-5f && raiz_igual;
    erros += !t3;
    /* 4: quem não fala fica parado (a fala de antes acabou: nada muda; e a entidade 3 não é a que fala) */
    float antes = ossos[1][5];
    Boca_Falante(1);
    Boca_Comecar(tab, 32, 0, -1, -1);
    Boca_AplicarAtor(3, 0, ossos);
    int t4 = ossos[1][5] == antes;
    erros += !t4;
    Boca_Parar();
    Boca_Falante(-1);
    /* 5 (DT-180): "Mandí" "bula" com acento é a mandíbula; a boca do jogador: o passo 1 (abertura 63, 4 quadros depois do
     * começo) gira o osso dele só quando ele é quem fala, e nada sem o osso (mandibula1 = 0) */
    int t5a = EhMandibula("Mand\xc3\xad" "bula") && EhMandibula("jaw_01") && !EhMandibula("Cabe\xc3\xa7" "a");
    float jog[2][12] = { { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0 }, { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0 } };
    p.mandibula1 = 2;
    Boca_Comecar(tab, 32, 0, -1, -1);
    for (int q = 0; q < 4; q++) Boca_Quadro();
    Boca_Falante(3);
    Boca_AplicarJogador(&p, jog);
    int parado_outro = jog[1][5] == 1.0f && jog[1][6] == 0.0f;
    Boca_Falante(BOCA_JOGADOR);
    p.mandibula1 = 0;
    Boca_AplicarJogador(&p, jog);
    int parado_sem = jog[1][5] == 1.0f;
    p.mandibula1 = 2;
    Boca_AplicarJogador(&p, jog);
    float cj = cosf(Boca_GiroRad(0x7F));
    int girou = fabsf(jog[1][5] - cj) < 1e-4f && jog[0][5] == 1.0f;
    int t5 = t5a && parado_outro && parado_sem && girou;
    erros += !t5;
    Boca_Parar();
    Boca_Falante(-1);
    char jogador[48];
    if (g_PersIa.mandibula1 > 0) snprintf(jogador, sizeof jogador, "jogador com a mandibula (osso %d)", g_PersIa.mandibula1 - 1);
    else snprintf(jogador, sizeof jogador, "jogador sem mandibula");
    /* quem do jogo tem a mandíbula */
    char quem[48] = "nenhum ator do jogo tem o osso da mandibula";
    for (int k = 0; k < g_AtoresIaCount && k < ATORES_MAX; k++) {
        if (Boca_OssoMandibula(k) >= 0) {
            snprintf(quem, sizeof quem, "o ator %s", g_AtoresIa[k].nome);
            break;
        }
    }
    /* o jogador e o ator primeiro: a linha do registro guarda até 255 caracteres */
    snprintf(msg, (size_t)max, "boca do jogador %d, %s; %s; voz de 2 s: %d/%d pedacos no passo certo%s, fechou %d; giro 63 = 18 graus, queixo (1,45; 0,13) -> (%.3f; %.3f); quem nao fala parado %d; %d tabela(s)",
             t5, jogador, quem, certos, conferidos, primeiro_errado >= 0 ? " (errou)" : "", fechou, (double)o[1], (double)o[2], t4, g_BocaIaCount);
    return erros == 0;
}
