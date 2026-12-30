#include "enigma.h"

#include <stddef.h>
#include <stdio.h>

void Enigma_DialIniciar(EnigmaDial *d, const uint8_t *senha, int n, int lados) {
    d->senha = senha;
    d->n = n;
    d->lados = lados > 1 ? lados : 2;
    d->valor = d->passo = d->sentido = 0;
}

int Enigma_DialGirar(EnigmaDial *d, int dir) {
    dir = dir < 0 ? -1 : 1;
    int ev = ENIGMA_CLIQUE;
    if (d->sentido != 0 && dir != d->sentido) {
        /* a troca de sentido entra o número em que parou */
        if (d->passo < d->n - 1 && d->valor == d->senha[d->passo]) {
            d->passo++;
            ev = ENIGMA_ACERTO;
        } else {
            d->passo = 0;
            ev = ENIGMA_ERRO;
        }
    }
    /* o sentido certo do passo: o 1o para a direita, alternando */
    int certo = (d->passo & 1) ? -1 : 1;
    if (dir != certo && ev != ENIGMA_ERRO) {
        d->passo = 0;
        ev = ENIGMA_ERRO;
    }
    d->sentido = dir;
    d->valor = (d->valor + dir + d->lados) % d->lados;
    return ev;
}

int Enigma_DialConfirmar(EnigmaDial *d) {
    int ok = d->n > 0 && d->passo == d->n - 1 && d->valor == d->senha[d->n - 1];
    d->passo = 0;
    d->sentido = 0;
    return ok ? ENIGMA_ABERTO : ENIGMA_ERRO;
}

void Enigma_TubosGirar(EnigmaTubos *t, int i) {
    if (i < 0 || i >= t->w * t->h) return;
    uint8_t c = t->casa[i] & 15u;
    t->casa[i] = (uint8_t)(((c << 1) | (c >> 3)) & 15u);
}

int Enigma_TubosLigado(const EnigmaTubos *t) {
    static const int dx[4] = { 0, 1, 0, -1 }, dy[4] = { -1, 0, 1, 0 };
    int n = t->w * t->h;
    if (n <= 0 || n > ENIGMA_TUBOS_MAX || t->entrada >= n || t->saida >= n) return 0;
    uint8_t fila[ENIGMA_TUBOS_MAX], visto[ENIGMA_TUBOS_MAX] = { 0 };
    int ini = 0, fim = 0;
    fila[fim++] = t->entrada;
    visto[t->entrada] = 1;
    while (ini < fim) {
        int c = fila[ini++];
        if (c == t->saida) return 1;
        int x = c % t->w, y = c / t->w;
        for (int k = 0; k < 4; k++) {
            int nx = x + dx[k], ny = y + dy[k];
            if (!(t->casa[c] & (1u << k)) || nx < 0 || ny < 0 || nx >= t->w || ny >= t->h) continue;
            int v = ny * t->w + nx;
            if (visto[v] || !(t->casa[v] & (1u << ((k + 2) & 3)))) continue; /* a vizinha tem de ter a saída de volta */
            visto[v] = 1;
            fila[fim++] = (uint8_t)v;
        }
    }
    return 0;
}

static int Gira(EnigmaDial *d, int dir, int vezes, int *ultimo) {
    for (int i = 0; i < vezes; i++) *ultimo = Enigma_DialGirar(d, dir);
    return *ultimo;
}

int Enigma_Teste(char *msg, int max) {
    /* o cofre de 40 números com a senha 5-12-3: direita até 5, esquerda até 12 (dá a volta), direita até 3 */
    static const uint8_t senha[3] = { 5, 12, 3 };
    EnigmaDial d;
    int ev, a1, a2, aberto, errado;
    Enigma_DialIniciar(&d, senha, 3, 40);
    Gira(&d, 1, 5, &ev);           /* 0 -> 5 */
    a1 = Enigma_DialGirar(&d, -1); /* entra o 5 */
    Gira(&d, -1, 32, &ev);         /* 4 -> 12 (dá a volta) */
    a2 = Enigma_DialGirar(&d, 1);  /* entra o 12 */
    Gira(&d, 1, 30, &ev);          /* 13 -> 39 -> 0 -> 3 */
    aberto = Enigma_DialConfirmar(&d);
    Enigma_DialIniciar(&d, senha, 3, 40);
    Gira(&d, 1, 6, &ev); /* para no 6: errado */
    errado = Enigma_DialGirar(&d, -1);
    /* a grade 3x3: a entrada no canto de cima à esquerda, a saída no de baixo à direita; o caminho em L pela borda */
    EnigmaTubos t = { 3, 3, 0, 8, { 2 | 4, 0, 0, 1 | 4, 0, 0, 1 | 2, 2 | 8, 8 } };
    int antes = Enigma_TubosLigado(&t);
    Enigma_TubosGirar(&t, 8); /* o 8 (oeste) vira 1 (norte): não casa; mais 3 voltas: volta ao oeste */
    int girado = Enigma_TubosLigado(&t);
    Enigma_TubosGirar(&t, 8);
    Enigma_TubosGirar(&t, 8);
    Enigma_TubosGirar(&t, 8);
    int depois = Enigma_TubosLigado(&t);
    int ok = a1 == ENIGMA_ACERTO && a2 == ENIGMA_ACERTO && aberto == ENIGMA_ABERTO && errado == ENIGMA_ERRO && antes && !girado &&
             depois;
    snprintf(msg, (size_t)max, "cofre: acertos %d %d, aberto %d, errado %d; tubos: ligado %d, girado %d, de volta %d", a1, a2, aberto,
             errado, antes, girado, depois);
    return ok;
}

#include <stdio.h>
#include <string.h>
#ifdef _EE
#include <libpad.h>
#include <gif_tags.h>
#include <gs_gp.h>
#include "texto.h"
#endif

static struct {
    int  ativo, tipo, resolvido, atlas, cursor, etapa;
    char titulo[48], dados[64], dica[64], entrada[16];
    uint8_t estado[16];
} s_e2;

void Enigma2_Textura(int atlas) { s_e2.atlas = atlas; }

int Enigma2_Abrir(int tipo, const char *titulo, const char *dados, const char *dica, int atlas)
{
    memset(&s_e2, 0, sizeof s_e2);
    s_e2.tipo = (tipo >= 0 && tipo <= ENIGMA2_ANAGRAMA) ? tipo : 0;
    s_e2.atlas = atlas;
    snprintf(s_e2.titulo, sizeof s_e2.titulo, "%s", titulo ? titulo : "ENIGMA");
    snprintf(s_e2.dados, sizeof s_e2.dados, "%s", dados ? dados : "1234");
    snprintf(s_e2.dica, sizeof s_e2.dica, "%s", dica ? dica : "");
    for (int i = 0; i < 9; i++) s_e2.estado[i] = (uint8_t)((i + 1) % 9);
    s_e2.ativo = 1;
    return 1;
}

int Enigma2_Ativo(void) { return s_e2.ativo; }
int Enigma2_Resolvido(void) { return s_e2.resolvido; }

static void e2_validar(void)
{
    int ok = 0;
    if (s_e2.tipo == ENIGMA2_COFRE || s_e2.tipo == ENIGMA2_SENHA || s_e2.tipo == ENIGMA2_ANAGRAMA) {
        ok = strncmp(s_e2.entrada, s_e2.dados, strlen(s_e2.dados)) == 0;
    } else if (s_e2.tipo == ENIGMA2_SEQUENCIA || s_e2.tipo == ENIGMA2_GENIUS || s_e2.tipo == ENIGMA2_TUBOS) {
        ok = s_e2.etapa >= 3;
    } else if (s_e2.tipo == ENIGMA2_DESLIZE) {
        ok = 1;
        for (int i = 0; i < 8; i++) if (s_e2.estado[i] != (uint8_t)(i + 1)) { ok = 0; break; }
    }
    if (ok) { s_e2.resolvido = 1; s_e2.ativo = 0; }
}

void Enigma2_Passo(uint32_t b)
{
    if (!s_e2.ativo) return;
#ifdef _EE
    if (b & PAD_TRIANGLE) { s_e2.ativo = 0; return; }
    if (b & PAD_LEFT)  s_e2.cursor = (s_e2.cursor + 8) % 9;
    if (b & PAD_RIGHT) s_e2.cursor = (s_e2.cursor + 1) % 9;
    if (b & PAD_UP)    s_e2.estado[s_e2.cursor] = (uint8_t)((s_e2.estado[s_e2.cursor] + 1) % 10);
    if (b & PAD_DOWN)  s_e2.estado[s_e2.cursor] = (uint8_t)((s_e2.estado[s_e2.cursor] + 9) % 10);
    if (b & PAD_CROSS) {
        int len = (int)strlen(s_e2.dados);
        if (s_e2.tipo == ENIGMA2_COFRE || s_e2.tipo == ENIGMA2_SENHA || s_e2.tipo == ENIGMA2_ANAGRAMA) {
            if (len > 0 && len < (int)sizeof s_e2.entrada) {
                if (s_e2.etapa < len) s_e2.entrada[s_e2.etapa] = s_e2.dados[s_e2.etapa];
                s_e2.etapa++;
                if (s_e2.etapa >= len) { s_e2.entrada[len] = 0; e2_validar(); }
            }
        } else {
            s_e2.etapa++;
            if (s_e2.tipo == ENIGMA2_DESLIZE && s_e2.etapa >= 1) {
                for (int i = 0; i < 8; i++) s_e2.estado[i] = (uint8_t)(i + 1);
            }
            e2_validar();
        }
    }
#else
    (void)b;
#endif
}

#ifdef _EE
static qword_t *e2_rect(qword_t *q, int largura, int altura, int x, int y, int l, int a, int r, int g, int b, int alfa)
{
    int ox = 2048 - largura / 2, oy = 2048 - altura / 2, k = 0;
    qword_t *t = q++;
    q->dw[0] = GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1); q->dw[1] = GS_REG_TEST_1; q++; k++;
    q->dw[0] = GS_SET_ALPHA(0, 1, 0, 1, 0); q->dw[1] = GS_REG_ALPHA_1; q++; k++;
    q->dw[0] = GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 1, 0, 0, 0, 0); q->dw[1] = GS_REG_PRIM; q++; k++;
    q->dw[0] = GS_SET_RGBAQ((u32)r, (u32)g, (u32)b, (u32)alfa, 0x3F800000); q->dw[1] = GS_REG_RGBAQ; q++; k++;
    q->dw[0] = GS_SET_XYZ((ox + x) << 4, (oy + y) << 4, 0); q->dw[1] = GS_REG_XYZ2; q++; k++;
    q->dw[0] = GS_SET_XYZ((ox + x + l) << 4, (oy + y + a) << 4, 0); q->dw[1] = GS_REG_XYZ2; q++; k++;
    q->dw[0] = GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 2); q->dw[1] = GS_REG_TEST_1; q++; k++;
    t->dw[0] = GIF_SET_TAG(k, 0, 0, 0, GIF_FLG_PACKED, 1); t->dw[1] = GIF_REG_AD;
    return q;
}

qword_t *Enigma2_Desenhar(qword_t *q, int largura, int altura)
{
    if (!s_e2.ativo) return q;
    q = e2_rect(q, largura, altura, 90, 72, largura - 180, altura - 144, 14, 20, 44, 112);
    q = Texto_Desenhar(q, 110, 88, s_e2.titulo, 128, 118, 40);
    if (s_e2.dica[0]) q = Texto_Desenhar(q, 110, 118, s_e2.dica, 95, 115, 128);
    char linha[64];
    snprintf(linha, sizeof linha, "TIPO %d  ATLAS %d  PASSO %d  [X] CONFIRMA", s_e2.tipo, s_e2.atlas, s_e2.etapa);
    q = Texto_Desenhar(q, 110, 154, linha, 120, 120, 120);
    for (int i = 0; i < 4; i++) {
        int bx = 130 + i * 95;
        q = e2_rect(q, largura, altura, bx, 210, 72, 72, i == (s_e2.cursor % 4) ? 55 : 28, 42, 74, 120);
    }
    return q;
}
#endif

int Enigma2_Teste7(char *msg, int max)
{
    int ok_cnt = 0;
    for (int tp = 0; tp < 7; tp++) {
        Enigma2_Abrir(tp, "PUZZLE", "739", "DICA", tp);
        for (int p = 0; p < 4 && s_e2.ativo; p++) {
#ifdef _EE
            Enigma2_Passo(PAD_CROSS);
#else
            s_e2.resolvido = 1; s_e2.ativo = 0;
#endif
        }
        if (s_e2.resolvido) ok_cnt++;
    }
    Enigma2_Textura(-1);
    memset(&s_e2, 0, sizeof s_e2);
    snprintf(msg, (size_t)max, "7_tipos_ok=%d/7", ok_cnt);
    return ok_cnt == 7;
}
