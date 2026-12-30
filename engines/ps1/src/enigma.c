#include "enigma.h"
#include "assets.h"
#include "font.h"
#include "screen.h"
#include <psxgpu.h>
#include <psxpad.h>
#include <stddef.h>
#include <stdio.h>
#include <string.h>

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

/* ============================================================================
 * SESSAO INTERATIVA DE PUZZLES (7 ARQUETIPOS)
 * ============================================================================ */
typedef struct {
    bool ativo;
    bool resolvido;
    bool ultimo_resolvido;
    uint8_t tipo;
    uint8_t flag_ok;
    uint8_t item_ok;
    uint8_t cur_x;
    uint8_t cur_y;
    uint8_t len;
    uint8_t passo;
    uint8_t correta;
    uint8_t mascara;
    uint16_t fim_timer;
    uint16_t erro_timer;
    int som_pendente;
    char titulo[36];
    char dica[44];
    /* Cofre */
    EnigmaDial dial;
    uint8_t cofre_senha[6];
    /* Tubos (ate 6x6 na UI) */
    EnigmaTubos tubos;
    /* Codigo / Sequencia / Deslizante / Luzes */
    uint8_t a[9];
    uint8_t b[9];
    /* Charada */
    char pergunta[64];
    char op[3][30];
    /* Textura customizada do puzzle (PNG -> TIM) */
    StandardTexture tex;
    bool tem_tex;
} EnigmaSessao;

static EnigmaSessao s_e;
static char s_tex_pendente[64];

static void copy_str(char *dst, size_t cap, const char *src) {
    if (!cap) return;
    if (!src) { dst[0] = '\0'; return; }
    size_t i = 0;
    while (src[i] && i + 1 < cap) { dst[i] = src[i]; i++; }
    dst[i] = '\0';
}

static int parse_csv_ints(const char *s, uint8_t *out, int max_n, int max_val, int min_val, const char **rest) {
    int n = 0;
    const char *p = s ? s : "";
    while (*p && *p != ';' && n < max_n) {
        while (*p == ' ' || *p == ',' || *p == '-') p++;
        if (!*p || *p == ';') break;
        if (*p < '0' || *p > '9') break;
        int v = 0;
        while (*p >= '0' && *p <= '9') { v = v * 10 + (*p - '0'); p++; }
        if (v < min_val) v = min_val;
        if (v > max_val) v = max_val;
        out[n++] = (uint8_t)v;
        if (*p == ',' || *p == '-' || *p == ' ') p++;
    }
    if (rest) *rest = p;
    return n;
}

static uint8_t char_to_pipe(char c) {
    switch (c) {
    case '|': return 1u | 4u;
    case '-': return 2u | 8u;
    case 'L': return 1u | 2u;
    case 'r': return 2u | 4u;
    case '7': return 4u | 8u;
    case 'J': return 8u | 1u;
    case 'T': return 1u | 2u | 4u;
    case '+': return 1u | 2u | 4u | 8u;
    default:  return 0u;
    }
}

static void init_cofre(const char *dados) {
    const char *rest = NULL;
    int lados = 40;
    int n = parse_csv_ints(dados, s_e.cofre_senha, 6, 99, 0, &rest);
    if (n <= 0) {
        s_e.cofre_senha[0] = 5; s_e.cofre_senha[1] = 12; s_e.cofre_senha[2] = 3;
        n = 3;
    }
    if (rest && *rest == ';') {
        rest++;
        int lv = 0;
        while (*rest >= '0' && *rest <= '9') { lv = lv * 10 + (*rest - '0'); rest++; }
        if (lv >= 4 && lv <= 99) lados = lv;
    }
    for (int i = 0; i < n; i++) {
        if (s_e.cofre_senha[i] >= (uint8_t)lados) s_e.cofre_senha[i] %= (uint8_t)lados;
    }
    Enigma_DialIniciar(&s_e.dial, s_e.cofre_senha, n, lados);
}

static void init_tubos(const char *dados) {
    memset(&s_e.tubos, 0, sizeof(s_e.tubos));
    if (dados && dados[0] >= '2' && dados[0] <= '6' && dados[1] == ',' && dados[2] >= '2' && dados[2] <= '6' && dados[3] == ';') {
        uint8_t w = (uint8_t)(dados[0] - '0');
        uint8_t h = (uint8_t)(dados[2] - '0');
        s_e.tubos.w = w;
        s_e.tubos.h = h;
        s_e.tubos.entrada = 0;
        s_e.tubos.saida = (uint8_t)(w * h - 1);
        const char *p = dados + 4;
        for (uint8_t y = 0; y < h; y++) {
            for (uint8_t x = 0; x < w; x++) {
                while (*p == ';') p++;
                if (*p) s_e.tubos.casa[y * w + x] = char_to_pipe(*p++);
            }
            while (*p && *p != ';') p++;
            if (*p == ';') p++;
        }
        return;
    }
    /* Preset 3x3 solucionavel (entrada 0,0 -> saida 2,2) com 2 pecas desalinhadas */
    s_e.tubos.w = 3; s_e.tubos.h = 3;
    s_e.tubos.entrada = 0; s_e.tubos.saida = 8;
    s_e.tubos.casa[0] = 1u | 2u;   /* girado: precisa virar 2|4 */
    s_e.tubos.casa[1] = 2u | 8u;
    s_e.tubos.casa[2] = 4u | 8u;
    s_e.tubos.casa[3] = 1u | 4u;
    s_e.tubos.casa[4] = 1u | 2u | 4u | 8u;
    s_e.tubos.casa[5] = 2u | 8u;   /* precisa virar 1|4 */
    s_e.tubos.casa[6] = 1u | 2u;
    s_e.tubos.casa[7] = 2u | 8u;
    s_e.tubos.casa[8] = 1u | 8u;   /* precisa virar 8 */
}

static void init_codigo(const char *dados) {
    uint8_t n = 0;
    if (dados) {
        for (const char *p = dados; *p && n < 6; p++) {
            if (*p >= '0' && *p <= '9') s_e.a[n++] = (uint8_t)(*p - '0');
        }
    }
    if (n < 3) {
        s_e.a[0] = 4; s_e.a[1] = 2; s_e.a[2] = 8; s_e.a[3] = 1;
        n = 4;
    }
    s_e.len = n;
    memset(s_e.b, 0, sizeof(s_e.b));
}

static void init_sequencia(const char *dados) {
    uint8_t tmp[6];
    int n = parse_csv_ints(dados, tmp, 6, 6, 1, NULL);
    if (n < 3) {
        tmp[0] = 3; tmp[1] = 1; tmp[2] = 4; tmp[3] = 2;
        n = 4;
    }
    uint8_t max_id = (uint8_t)n;
    for (int i = 0; i < n; i++) {
        if (tmp[i] > max_id && tmp[i] <= 6) max_id = tmp[i];
    }
    for (int i = 0; i < n; i++) s_e.a[i] = (uint8_t)(tmp[i] - 1u);
    s_e.len = (uint8_t)n;          /* passos na sequencia */
    s_e.correta = max_id;          /* quantidade de alavancas mostradas (3..6) */
    s_e.passo = 0;
    s_e.mascara = 0;
}

static int deslizante_solucionavel(const uint8_t g[9]) {
    int seen[9] = { 0 };
    for (int i = 0; i < 9; i++) {
        if (g[i] > 8 || seen[g[i]]) return 0;
        seen[g[i]] = 1;
    }
    int inv = 0;
    for (int i = 0; i < 9; i++) {
        if (g[i] == 0) continue;
        for (int j = i + 1; j < 9; j++) {
            if (g[j] != 0 && g[i] > g[j]) inv++;
        }
    }
    return (inv & 1) == 0;
}

static void init_deslizante(const char *dados) {
    uint8_t g[9];
    int n = 0;
    if (dados) {
        for (const char *p = dados; *p && n < 9; p++) {
            if (*p >= '0' && *p <= '8') g[n++] = (uint8_t)(*p - '0');
        }
    }
    if (n != 9 || !deslizante_solucionavel(g)) {
        /* 2 movimentos da solucao (facil de testar e jogar) */
        static const uint8_t def[9] = { 1, 2, 3, 4, 5, 0, 7, 8, 6 };
        memcpy(g, def, 9);
    }
    memcpy(s_e.a, g, 9);
    for (uint8_t i = 0; i < 9; i++) {
        if (s_e.a[i] == 0) { s_e.cur_x = i % 3; s_e.cur_y = i / 3; break; }
    }
}

static void init_luzes(const char *dados) {
    uint8_t l[9];
    int n = 0;
    if (dados) {
        for (const char *p = dados; *p && n < 9; p++) {
            if (*p == '0' || *p == '1') l[n++] = (uint8_t)(*p - '0');
        }
    }
    if (n != 9) {
        /* Cruz central desligada (apertar centro 1,1 resolve ou varios movimentos) */
        static const uint8_t def[9] = { 1, 0, 1, 0, 0, 0, 1, 0, 1 };
        memcpy(l, def, 9);
    }
    memcpy(s_e.a, l, 9);
    s_e.cur_x = 1;
    s_e.cur_y = 1;
}

static void init_charada(const char *dados) {
    copy_str(s_e.pergunta, sizeof(s_e.pergunta), "QUAL A RESPOSTA CORRETA?");
    copy_str(s_e.op[0], sizeof(s_e.op[0]), "OPCAO A");
    copy_str(s_e.op[1], sizeof(s_e.op[1]), "OPCAO B");
    copy_str(s_e.op[2], sizeof(s_e.op[2]), "OPCAO C");
    s_e.correta = 0;
    if (!dados || !dados[0]) return;
    const char *p = dados;
    const char *parts[5] = { NULL, NULL, NULL, NULL, NULL };
    int lens[5] = { 0, 0, 0, 0, 0 };
    int k = 0;
    parts[0] = p;
    while (*p && k < 5) {
        if (*p == '|') {
            k++;
            if (k < 5) parts[k] = p + 1;
        } else {
            lens[k]++;
        }
        p++;
    }
    if (parts[0] && lens[0] > 0) {
        int c = lens[0] < (int)sizeof(s_e.pergunta) - 1 ? lens[0] : (int)sizeof(s_e.pergunta) - 1;
        memcpy(s_e.pergunta, parts[0], (size_t)c);
        s_e.pergunta[c] = '\0';
    }
    for (int i = 0; i < 3; i++) {
        if (parts[i + 1] && lens[i + 1] > 0) {
            int c = lens[i + 1] < (int)sizeof(s_e.op[i]) - 1 ? lens[i + 1] : (int)sizeof(s_e.op[i]) - 1;
            memcpy(s_e.op[i], parts[i + 1], (size_t)c);
            s_e.op[i][c] = '\0';
        }
    }
    if (parts[4] && parts[4][0] >= '1' && parts[4][0] <= '3') s_e.correta = (uint8_t)(parts[4][0] - '1');
}

void Enigma_Reset(void) {
    memset(&s_e, 0, sizeof(s_e));
    s_tex_pendente[0] = '\0';
}

void Enigma_DefinirTextura(const char *cd_path) {
    copy_str(s_tex_pendente, sizeof(s_tex_pendente), cd_path ? cd_path : "");
}

void Enigma_Abrir(uint8_t tipo, const char *titulo, const char *dados, const char *dica, uint8_t flag_ok, uint8_t item_ok) {
    memset(&s_e, 0, sizeof(s_e));
    s_e.ativo = true;
    s_e.tipo = tipo < ENIGMA_TIPOS ? tipo : ENIGMA_CODIGO;
    s_e.flag_ok = flag_ok;
    s_e.item_ok = item_ok;
    if (s_tex_pendente[0]) {
        Assets_LoadTimToVram(s_tex_pendente, &s_e.tex);
        s_e.tem_tex = s_e.tex.vram_rect.w > 0 && s_e.tex.vram_rect.h > 0;
        s_tex_pendente[0] = '\0';
    }
    copy_str(s_e.titulo, sizeof(s_e.titulo), (titulo && titulo[0]) ? titulo : "ENIGMA");
    copy_str(s_e.dica, sizeof(s_e.dica), dica ? dica : "");
    switch (s_e.tipo) {
    case ENIGMA_COFRE:      init_cofre(dados); break;
    case ENIGMA_TUBOS:      init_tubos(dados); break;
    case ENIGMA_CODIGO:     init_codigo(dados); break;
    case ENIGMA_SEQUENCIA:  init_sequencia(dados); break;
    case ENIGMA_DESLIZANTE: init_deslizante(dados); break;
    case ENIGMA_LUZES:      init_luzes(dados); break;
    case ENIGMA_CHARADA:    init_charada(dados); break;
    default:                init_codigo(dados); break;
    }
}

bool Enigma_Ativo(void) { return s_e.ativo; }
bool Enigma_ResolvidoUltimo(void) { return s_e.ultimo_resolvido; }

int Enigma_TomarSom(void) {
    int s = s_e.som_pendente;
    s_e.som_pendente = ENIGMA_NADA;
    return s;
}

static void marcar_resolvido(void) {
    s_e.resolvido = true;
    s_e.ultimo_resolvido = true;
    s_e.fim_timer = 36;
    s_e.erro_timer = 0;
    s_e.som_pendente = ENIGMA_ABERTO;
}

static void marcar_erro(void) {
    s_e.erro_timer = 45;
    s_e.som_pendente = ENIGMA_ERRO;
}

static void toggle_luz(int x, int y) {
    if (x < 0 || x >= 3 || y < 0 || y >= 3) return;
    s_e.a[y * 3 + x] ^= 1u;
}

void Enigma_Passo(uint16_t botoes_novos, uint32_t vblanks) {
    if (!s_e.ativo) return;
    if (s_e.erro_timer > 0) s_e.erro_timer = s_e.erro_timer > vblanks ? (uint16_t)(s_e.erro_timer - vblanks) : 0u;
    if (s_e.fim_timer > 0) {
        if (botoes_novos & (PAD_CROSS | PAD_CIRCLE | PAD_TRIANGLE)) s_e.fim_timer = 0;
        else s_e.fim_timer = s_e.fim_timer > vblanks ? (uint16_t)(s_e.fim_timer - vblanks) : 0u;
        if (s_e.fim_timer == 0) s_e.ativo = false;
        return;
    }
    if (botoes_novos & (PAD_TRIANGLE | PAD_CIRCLE)) {
        s_e.ultimo_resolvido = false;
        s_e.ativo = false;
        return;
    }
    bool acao = (botoes_novos & (PAD_CROSS | PAD_SQUARE)) != 0;
    switch (s_e.tipo) {
    case ENIGMA_COFRE:
        if (botoes_novos & PAD_LEFT) {
            int ev = Enigma_DialGirar(&s_e.dial, -1);
            if (ev == ENIGMA_ERRO) marcar_erro();
            else s_e.som_pendente = ev;
        } else if (botoes_novos & PAD_RIGHT) {
            int ev = Enigma_DialGirar(&s_e.dial, 1);
            if (ev == ENIGMA_ERRO) marcar_erro();
            else s_e.som_pendente = ev;
        } else if (acao) {
            if (Enigma_DialConfirmar(&s_e.dial) == ENIGMA_ABERTO) marcar_resolvido();
            else marcar_erro();
        }
        break;
    case ENIGMA_TUBOS: {
        uint8_t w = s_e.tubos.w ? s_e.tubos.w : 1u, h = s_e.tubos.h ? s_e.tubos.h : 1u;
        if (botoes_novos & PAD_LEFT)  s_e.cur_x = (uint8_t)((s_e.cur_x + w - 1u) % w);
        if (botoes_novos & PAD_RIGHT) s_e.cur_x = (uint8_t)((s_e.cur_x + 1u) % w);
        if (botoes_novos & PAD_UP)    s_e.cur_y = (uint8_t)((s_e.cur_y + h - 1u) % h);
        if (botoes_novos & PAD_DOWN)  s_e.cur_y = (uint8_t)((s_e.cur_y + 1u) % h);
        if (acao) {
            Enigma_TubosGirar(&s_e.tubos, (int)s_e.cur_y * w + (int)s_e.cur_x);
            s_e.som_pendente = ENIGMA_CLIQUE;
            if (Enigma_TubosLigado(&s_e.tubos)) marcar_resolvido();
        }
        break;
    }
    case ENIGMA_CODIGO:
        if (botoes_novos & PAD_LEFT)  s_e.cur_x = (uint8_t)((s_e.cur_x + s_e.len - 1u) % s_e.len);
        if (botoes_novos & PAD_RIGHT) s_e.cur_x = (uint8_t)((s_e.cur_x + 1u) % s_e.len);
        if (botoes_novos & PAD_UP)   { s_e.b[s_e.cur_x] = (uint8_t)((s_e.b[s_e.cur_x] + 1u) % 10u); s_e.som_pendente = ENIGMA_CLIQUE; }
        if (botoes_novos & PAD_DOWN) { s_e.b[s_e.cur_x] = (uint8_t)((s_e.b[s_e.cur_x] + 9u) % 10u); s_e.som_pendente = ENIGMA_CLIQUE; }
        if (acao) {
            bool ok = true;
            for (uint8_t i = 0; i < s_e.len; i++) if (s_e.b[i] != s_e.a[i]) ok = false;
            if (ok) marcar_resolvido(); else marcar_erro();
        }
        break;
    case ENIGMA_SEQUENCIA:
        if (botoes_novos & PAD_LEFT)  s_e.cur_x = (uint8_t)((s_e.cur_x + s_e.correta - 1u) % s_e.correta);
        if (botoes_novos & PAD_RIGHT) s_e.cur_x = (uint8_t)((s_e.cur_x + 1u) % s_e.correta);
        if (acao) {
            if (s_e.cur_x == s_e.a[s_e.passo]) {
                s_e.mascara |= (uint8_t)(1u << s_e.cur_x);
                s_e.passo++;
                s_e.som_pendente = ENIGMA_ACERTO;
                if (s_e.passo >= s_e.len) marcar_resolvido();
            } else {
                s_e.passo = 0;
                s_e.mascara = 0;
                marcar_erro();
            }
        }
        break;
    case ENIGMA_DESLIZANTE:
        if (botoes_novos & PAD_LEFT)  s_e.cur_x = (uint8_t)((s_e.cur_x + 2u) % 3u);
        if (botoes_novos & PAD_RIGHT) s_e.cur_x = (uint8_t)((s_e.cur_x + 1u) % 3u);
        if (botoes_novos & PAD_UP)    s_e.cur_y = (uint8_t)((s_e.cur_y + 2u) % 3u);
        if (botoes_novos & PAD_DOWN)  s_e.cur_y = (uint8_t)((s_e.cur_y + 1u) % 3u);
        if (acao) {
            int zi = -1;
            for (int i = 0; i < 9; i++) if (s_e.a[i] == 0) { zi = i; break; }
            int ci = (int)s_e.cur_y * 3 + (int)s_e.cur_x;
            int zx = zi % 3, zy = zi / 3;
            int dx = (int)s_e.cur_x - zx, dy = (int)s_e.cur_y - zy;
            if ((dx < 0 ? -dx : dx) + (dy < 0 ? -dy : dy) == 1) {
                s_e.a[zi] = s_e.a[ci];
                s_e.a[ci] = 0;
                s_e.som_pendente = ENIGMA_CLIQUE;
                bool ok = true;
                for (int i = 0; i < 8; i++) if (s_e.a[i] != (uint8_t)(i + 1)) ok = false;
                if (ok && s_e.a[8] == 0) marcar_resolvido();
            } else {
                marcar_erro();
            }
        }
        break;
    case ENIGMA_LUZES:
        if (botoes_novos & PAD_LEFT)  s_e.cur_x = (uint8_t)((s_e.cur_x + 2u) % 3u);
        if (botoes_novos & PAD_RIGHT) s_e.cur_x = (uint8_t)((s_e.cur_x + 1u) % 3u);
        if (botoes_novos & PAD_UP)    s_e.cur_y = (uint8_t)((s_e.cur_y + 2u) % 3u);
        if (botoes_novos & PAD_DOWN)  s_e.cur_y = (uint8_t)((s_e.cur_y + 1u) % 3u);
        if (acao) {
            int cx = (int)s_e.cur_x, cy = (int)s_e.cur_y;
            toggle_luz(cx, cy);
            toggle_luz(cx - 1, cy);
            toggle_luz(cx + 1, cy);
            toggle_luz(cx, cy - 1);
            toggle_luz(cx, cy + 1);
            s_e.som_pendente = ENIGMA_CLIQUE;
            bool ok = true;
            for (int i = 0; i < 9; i++) if (!s_e.a[i]) ok = false;
            if (ok) marcar_resolvido();
        }
        break;
    case ENIGMA_CHARADA:
        if (botoes_novos & PAD_UP)   s_e.cur_y = (uint8_t)((s_e.cur_y + 2u) % 3u);
        if (botoes_novos & PAD_DOWN) s_e.cur_y = (uint8_t)((s_e.cur_y + 1u) % 3u);
        if (acao) {
            if (s_e.cur_y == s_e.correta) marcar_resolvido();
            else marcar_erro();
        }
        break;
    default: break;
    }
}

/* ============================================================================
 * DESENHO GPU + FONTE BIOS
 * ============================================================================ */
static void rect(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *off, uint32_t cap,
                 uint32_t z, int x0, int y0, int x1, int y1, uint8_t r, uint8_t g, uint8_t b, bool semi) {
    (void)ot_len;
    if (*off + sizeof(POLY_F4) > cap) return;
    POLY_F4 *p = (POLY_F4 *)(pool + *off);
    setPolyF4(p);
    if (semi) setSemiTrans(p, 1);
    setRGB0(p, r, g, b);
    setXY4(p, SX(x0), SY(y0), SX(x1), SY(y0), SX(x0), SY(y1), SX(x1), SY(y1));
    addPrim(ot + z, p);
    *off += sizeof(POLY_F4);
}

static void tex_uv_box(const StandardTexture *t, int col, int row, int cols, int rows,
                       uint8_t *u0, uint8_t *v0, uint8_t *u1, uint8_t *v1) {
    uint32_t tp = (t->tpage >> 7) & 3u;
    int per = tp == 0u ? 4 : (tp == 1u ? 2 : 1);
    int u_base = (t->vram_rect.x % 64) * per;
    int v_base = t->vram_rect.y % 256;
    int w = t->vram_rect.w * per;
    int h = t->vram_rect.h;
    int a = u_base + (col * w) / cols;
    int b = u_base + ((col + 1) * w) / cols - 1;
    int c = v_base + (row * h) / rows;
    int d = v_base + ((row + 1) * h) / rows - 1;
    if (b < a) b = a;
    if (d < c) d = c;
    if (a > 255) a = 255;
    if (b > 255) b = 255;
    if (c > 255) c = 255;
    if (d > 255) d = 255;
    *u0 = (uint8_t)a;
    *v0 = (uint8_t)c;
    *u1 = (uint8_t)b;
    *v1 = (uint8_t)d;
}

static void rect_tex(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *off, uint32_t cap,
                     uint32_t z, int x0, int y0, int x1, int y1, const StandardTexture *t,
                     uint8_t u0, uint8_t v0, uint8_t u1, uint8_t v1, uint8_t lum) {
    (void)ot_len;
    if (*off + sizeof(POLY_FT4) > cap) return;
    POLY_FT4 *p = (POLY_FT4 *)(pool + *off);
    setPolyFT4(p);
    setRGB0(p, lum, lum, lum);
    p->tpage = (uint16_t)t->tpage;
    p->clut = (uint16_t)t->clut;
    setUV4(p, u0, v0, u1, v0, u0, v1, u1, v1);
    setXY4(p, SX(x0), SY(y0), SX(x1), SY(y0), SX(x0), SY(y1), SX(x1), SY(y1));
    addPrim(ot + z, p);
    *off += sizeof(POLY_FT4);
}

void Enigma_Desenhar(uint32_t *ot, uint32_t ot_len, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size) {
    if (!s_e.ativo) return;
    uint32_t zf = ot_len > 2u ? 1u : 0u;
    uint32_t zm = ot_len > 2u ? 2u : 0u;
    uint8_t br = s_e.resolvido ? 40 : (s_e.erro_timer ? 210 : 90);
    uint8_t bg = s_e.resolvido ? 200 : (s_e.erro_timer ? 60 : 150);
    uint8_t bb = s_e.resolvido ? 90 : (s_e.erro_timer ? 60 : 230);

    switch (s_e.tipo) {
    case ENIGMA_COFRE: {
        int bar_w = (s_e.dial.valor * 160) / (s_e.dial.lados > 0 ? s_e.dial.lados : 40);
        rect(ot, ot_len, prim_pool, prim_offset, pool_size, zf, 80, 96, 240, 114, 34, 38, 52, false);
        rect(ot, ot_len, prim_pool, prim_offset, pool_size, 0, 80, 96, 80 + (bar_w > 4 ? bar_w : 4), 114, 230, 190, 50, false);
        for (int i = 0; i < s_e.dial.n; i++) {
            int px = 112 + i * 22;
            bool ac = i < s_e.dial.passo || s_e.resolvido;
            rect(ot, ot_len, prim_pool, prim_offset, pool_size, 0, px, 130, px + 14, 142, ac ? 60 : 50, ac ? 210 : 52, ac ? 90 : 66, false);
        }
        break;
    }
    case ENIGMA_TUBOS: {
        int w = s_e.tubos.w, h = s_e.tubos.h;
        int cell = 20, gx = 160 - (w * cell) / 2, gy = 68;
        for (int y = 0; y < h; y++) {
            for (int x = 0; x < w; x++) {
                int idx = y * w + x;
                int x0 = gx + x * cell + 1, y0 = gy + y * cell + 1, x1 = x0 + cell - 2, y1 = y0 + cell - 2;
                bool sel = (x == s_e.cur_x && y == s_e.cur_y);
                if (sel) rect(ot, ot_len, prim_pool, prim_offset, pool_size, zf, x0 - 1, y0 - 1, x1 + 1, y1 + 1, 250, 230, 80, false);
                uint8_t cr = idx == s_e.tubos.entrada ? 30 : (idx == s_e.tubos.saida ? 70 : 32);
                uint8_t cg = idx == s_e.tubos.entrada ? 90 : (idx == s_e.tubos.saida ? 60 : 38);
                uint8_t cb = idx == s_e.tubos.entrada ? 50 : (idx == s_e.tubos.saida ? 20 : 56);
                rect(ot, ot_len, prim_pool, prim_offset, pool_size, zf, x0, y0, x1, y1, cr, cg, cb, false);
                uint8_t c = s_e.tubos.casa[idx];
                int cx = (x0 + x1) / 2, cy = (y0 + y1) / 2;
                uint8_t pr = s_e.resolvido ? 80 : 90, pg = s_e.resolvido ? 240 : 200, pb = s_e.resolvido ? 110 : 250;
                if (c) rect(ot, ot_len, prim_pool, prim_offset, pool_size, 0, cx - 2, cy - 2, cx + 2, cy + 2, pr, pg, pb, false);
                if (c & 1u) rect(ot, ot_len, prim_pool, prim_offset, pool_size, 0, cx - 2, y0, cx + 2, cy + 1, pr, pg, pb, false);
                if (c & 2u) rect(ot, ot_len, prim_pool, prim_offset, pool_size, 0, cx - 1, cy - 2, x1, cy + 2, pr, pg, pb, false);
                if (c & 4u) rect(ot, ot_len, prim_pool, prim_offset, pool_size, 0, cx - 2, cy - 1, cx + 2, y1, pr, pg, pb, false);
                if (c & 8u) rect(ot, ot_len, prim_pool, prim_offset, pool_size, 0, x0, cy - 2, cx + 1, cy + 2, pr, pg, pb, false);
            }
        }
        break;
    }
    case ENIGMA_CODIGO: {
        int n = s_e.len;
        int sx = 160 - (n * 28) / 2;
        for (int i = 0; i < n; i++) {
            int x0 = sx + i * 28;
            bool sel = (i == s_e.cur_x);
            rect(ot, ot_len, prim_pool, prim_offset, pool_size, zf, x0, 88, x0 + 22, 118,
                 sel ? 220 : 48, sel ? 190 : 54, sel ? 50 : 76, false);
        }
        break;
    }
    case ENIGMA_SEQUENCIA: {
        int n = s_e.correta;
        int sx = 160 - (n * 30) / 2;
        for (int i = 0; i < n; i++) {
            int x0 = sx + i * 30;
            bool ac = (s_e.mascara & (1u << i)) != 0;
            bool sel = (i == s_e.cur_x);
            if (sel) rect(ot, ot_len, prim_pool, prim_offset, pool_size, zf, x0 - 2, 84, x0 + 24, 126, 250, 230, 80, false);
            rect(ot, ot_len, prim_pool, prim_offset, pool_size, 0, x0, 86, x0 + 22, 124,
                 ac ? 60 : 55, ac ? 210 : 58, ac ? 90 : 74, false);
        }
        break;
    }
    case ENIGMA_DESLIZANTE:
    case ENIGMA_LUZES: {
        int cell = 24, gx = 160 - (3 * cell) / 2, gy = 68;
        for (int y = 0; y < 3; y++) {
            for (int x = 0; x < 3; x++) {
                int idx = y * 3 + x;
                int x0 = gx + x * cell + 1, y0 = gy + y * cell + 1, x1 = x0 + cell - 2, y1 = y0 + cell - 2;
                bool sel = (x == s_e.cur_x && y == s_e.cur_y);
                if (sel) rect(ot, ot_len, prim_pool, prim_offset, pool_size, zf, x0 - 1, y0 - 1, x1 + 1, y1 + 1, 250, 230, 80, false);
                uint8_t v = s_e.a[idx];
                if (s_e.tipo == ENIGMA_LUZES) {
                    rect(ot, ot_len, prim_pool, prim_offset, pool_size, 0, x0, y0, x1, y1, v ? 245 : 36, v ? 210 : 40, v ? 70 : 54, false);
                } else {
                    bool ok_pos = (v > 0 && v == (uint8_t)(idx + 1));
                    if (s_e.tipo == ENIGMA_DESLIZANTE && s_e.tem_tex && v >= 1 && v <= 8) {
                        uint8_t u0, v0, u1, v1;
                        int tile = (int)(v - 1u);
                        tex_uv_box(&s_e.tex, tile % 3, tile / 3, 3, 3, &u0, &v0, &u1, &v1);
                        rect_tex(ot, ot_len, prim_pool, prim_offset, pool_size, 0, x0, y0, x1, y1,
                                 &s_e.tex, u0, v0, u1, v1, ok_pos ? 140 : 120);
                    } else {
                        rect(ot, ot_len, prim_pool, prim_offset, pool_size, 0, x0, y0, x1, y1,
                             v == 0 ? 18 : (ok_pos ? 46 : 56), v == 0 ? 20 : (ok_pos ? 150 : 95), v == 0 ? 28 : (ok_pos ? 78 : 165), false);
                    }
                }
            }
        }
        break;
    }
    case ENIGMA_CHARADA: {
        for (int i = 0; i < 3; i++) {
            int y0 = 104 + i * 20;
            bool sel = (i == s_e.cur_y);
            rect(ot, ot_len, prim_pool, prim_offset, pool_size, 0, 44, y0, 276, y0 + 16,
                 sel ? 60 : 28, sel ? 95 : 34, sel ? 155 : 50, false);
        }
        break;
    }
    default: break;
    }

    /* Fundo modal (textura customizada se houver + placa escura semitransparente) + borda (OT invertida) */
    if (Font_HasBitmap()) {
        Font_DrawUiText(ot, prim_pool, prim_offset, pool_size, 3, s_e.titulo, 42, 38, 250, 225, 130);
        if (s_e.dica[0]) Font_DrawUiText(ot, prim_pool, prim_offset, pool_size, 3, s_e.dica, 42, 188, 175, 225, 245);
        if (s_e.tipo == ENIGMA_CHARADA) {
            Font_DrawUiText(ot, prim_pool, prim_offset, pool_size, 3, s_e.pergunta, 42, 58, 235, 240, 255);
            for (int i = 0; i < 3; i++) {
                Font_DrawUiText(ot, prim_pool, prim_offset, pool_size, 3, s_e.op[i], 52, 107 + i * 20,
                                i == s_e.cur_y ? 255 : 210, i == s_e.cur_y ? 245 : 220, i == s_e.cur_y ? 120 : 235);
            }
        }
    }
    if (s_e.tem_tex && s_e.tipo != ENIGMA_DESLIZANTE) {
        uint8_t u0, v0, u1, v1;
        tex_uv_box(&s_e.tex, 0, 0, 1, 1, &u0, &v0, &u1, &v1);
        rect_tex(ot, ot_len, prim_pool, prim_offset, pool_size, zm, 34, 34, 286, 206, &s_e.tex, u0, v0, u1, v1, 84);
    }
    rect(ot, ot_len, prim_pool, prim_offset, pool_size, zm, 32, 32, 288, 208, 12, 14, 24, true);
    rect(ot, ot_len, prim_pool, prim_offset, pool_size, zm, 30, 30, 290, 32, br, bg, bb, false);
    rect(ot, ot_len, prim_pool, prim_offset, pool_size, zm, 30, 208, 290, 210, br, bg, bb, false);
    rect(ot, ot_len, prim_pool, prim_offset, pool_size, zm, 30, 30, 32, 210, br, bg, bb, false);
    rect(ot, ot_len, prim_pool, prim_offset, pool_size, zm, 288, 30, 290, 210, br, bg, bb, false);
}

void Enigma_DesenharTexto(void) {
    if (!s_e.ativo) return;
    if (Font_HasBitmap() && s_e.tipo == ENIGMA_CHARADA) return; /* charada ja renderizada com acentos PT-BR na GPU */
    FntPrint(-1, "\n\n\n      == %.28s ==\n\n", Text_Ascii(s_e.titulo));
    switch (s_e.tipo) {
    case ENIGMA_COFRE:
        FntPrint(-1, "      PASSO %d/%d   VALOR: %02d\n\n", s_e.dial.passo + 1, s_e.dial.n, s_e.dial.valor);
        FntPrint(-1, "      < ESQ   DIR >   X:ABRIR\n\n\n\n\n\n");
        break;
    case ENIGMA_TUBOS:
        FntPrint(-1, "      GRADE %ux%u (POS %u,%u)\n", (unsigned)s_e.tubos.w, (unsigned)s_e.tubos.h,
                 (unsigned)s_e.cur_x + 1u, (unsigned)s_e.cur_y + 1u);
        FntPrint(-1, "      LIGUE O CANTO SUP-ESQ AO INF-DIR\n\n\n\n\n\n\n");
        break;
    case ENIGMA_CODIGO: {
        char buf[32];
        int p = 0;
        for (uint8_t i = 0; i < s_e.len && p < 28; i++) {
            buf[p++] = (i == s_e.cur_x) ? '[' : ' ';
            buf[p++] = (char)('0' + s_e.b[i]);
            buf[p++] = (i == s_e.cur_x) ? ']' : ' ';
        }
        buf[p] = '\0';
        FntPrint(-1, "\n      SENHA: %s\n\n", buf);
        FntPrint(-1, "      ESQ/DIR:DIGITO  CIMA/BAIXO:0..9\n\n\n\n\n");
        break;
    }
    case ENIGMA_SEQUENCIA: {
        char buf[32];
        int p = 0;
        for (uint8_t i = 0; i < s_e.correta && p < 28; i++) {
            bool ac = (s_e.mascara & (1u << i)) != 0;
            buf[p++] = (i == s_e.cur_x) ? '>' : ' ';
            buf[p++] = (char)('1' + i);
            buf[p++] = ac ? '*' : '.';
            buf[p++] = ' ';
        }
        buf[p] = '\0';
        FntPrint(-1, "\n      ALAVANCAS (%u/%u): %s\n\n\n\n\n\n\n", (unsigned)s_e.passo, (unsigned)s_e.len, buf);
        break;
    }
    case ENIGMA_DESLIZANTE: {
        FntPrint(-1, "      QUEBRA-CABECA 3x3\n");
        for (int y = 0; y < 3; y++) {
            FntPrint(-1, "            ");
            for (int x = 0; x < 3; x++) {
                uint8_t v = s_e.a[y * 3 + x];
                bool sel = (x == s_e.cur_x && y == s_e.cur_y);
                FntPrint(-1, "%c%c%c", sel ? '[' : ' ', v ? (char)('0' + v) : '.', sel ? ']' : ' ');
            }
            FntPrint(-1, "\n");
        }
        FntPrint(-1, "\n\n\n\n\n");
        break;
    }
    case ENIGMA_LUZES:
        FntPrint(-1, "      ACENDA TODAS AS 9 LUZES\n");
        FntPrint(-1, "      CURSOR: (%u,%u)\n\n\n\n\n\n\n", (unsigned)s_e.cur_x + 1u, (unsigned)s_e.cur_y + 1u);
        break;
    case ENIGMA_CHARADA: {
        const char *q = Text_Ascii(s_e.pergunta);
        FntPrint(-1, "      %.28s\n", q);
        if (strlen(q) > 28) FntPrint(-1, "      %.28s\n", q + 28);
        else FntPrint(-1, "\n");
        FntPrint(-1, "\n");
        for (int i = 0; i < 3; i++)
            FntPrint(-1, "\n      %c %.24s\n", i == s_e.cur_y ? '>' : ' ', Text_Ascii(s_e.op[i]));
        FntPrint(-1, "\n");
        break;
    }
    default: break;
    }

    if (s_e.resolvido) FntPrint(-1, "\n      *** RESOLVIDO! ***\n");
    else if (s_e.erro_timer) FntPrint(-1, "\n      INCORRETO! TENTE OUTRA VEZ.\n");
    else if (s_e.dica[0]) FntPrint(-1, "\n      DICA: %.30s\n", Text_Ascii(s_e.dica));
    else FntPrint(-1, "\n\n");

    FntPrint(-1, "\n      SETAS:MOVER  X:CONFIRMAR  O:SAIR\n");
}

/* ============================================================================
 * AUTOTESTE COMPLETO DOS 7 ARQUETIPOS (ENIGMATEST)
 * ============================================================================ */
static int Gira(EnigmaDial *d, int dir, int vezes, int *ultimo) {
    for (int i = 0; i < vezes; i++) *ultimo = Enigma_DialGirar(d, dir);
    return *ultimo;
}

int Enigma_Teste(char *msg, int max) {
    /* 1. Cofre (logica original + sessao) */
    static const uint8_t senha[3] = { 5, 12, 3 };
    EnigmaDial d;
    int ev, a1, a2, aberto, errado;
    Enigma_DialIniciar(&d, senha, 3, 40);
    Gira(&d, 1, 5, &ev);
    a1 = Enigma_DialGirar(&d, -1);
    Gira(&d, -1, 32, &ev);
    a2 = Enigma_DialGirar(&d, 1);
    Gira(&d, 1, 30, &ev);
    aberto = Enigma_DialConfirmar(&d);
    Enigma_DialIniciar(&d, senha, 3, 40);
    Gira(&d, 1, 6, &ev);
    errado = Enigma_DialGirar(&d, -1);
    int ok_cofre = (a1 == ENIGMA_ACERTO && a2 == ENIGMA_ACERTO && aberto == ENIGMA_ABERTO && errado == ENIGMA_ERRO);

    /* 2. Tubos (grade 3x3) */
    EnigmaTubos t = { 3, 3, 0, 8, { 2 | 4, 0, 0, 1 | 4, 0, 0, 1 | 2, 2 | 8, 8 } };
    int antes = Enigma_TubosLigado(&t);
    Enigma_TubosGirar(&t, 8);
    int girado = Enigma_TubosLigado(&t);
    Enigma_TubosGirar(&t, 8); Enigma_TubosGirar(&t, 8); Enigma_TubosGirar(&t, 8);
    int depois = Enigma_TubosLigado(&t);
    int ok_tubos = (antes && !girado && depois);

    /* 3. Codigo 3 digitos "210" */
    Enigma_Abrir(ENIGMA_CODIGO, "TECLADO", "210", "", 0, 0);
    Enigma_Passo(PAD_CROSS, 1); /* 000 errado */
    int cod_err = !Enigma_ResolvidoUltimo();
    Enigma_Passo(PAD_UP, 1); Enigma_Passo(PAD_UP, 1); /* d0 = 2 */
    Enigma_Passo(PAD_RIGHT, 1);
    Enigma_Passo(PAD_UP, 1); /* d1 = 1 */
    Enigma_Passo(PAD_CROSS, 1);
    int ok_cod = cod_err && Enigma_ResolvidoUltimo();

    /* 4. Sequencia "2,1,3" */
    Enigma_Abrir(ENIGMA_SEQUENCIA, "ALAVANCAS", "2,1,3", "", 0, 0);
    Enigma_Passo(PAD_CROSS, 1); /* 1 errado */
    Enigma_Passo(PAD_RIGHT, 1); Enigma_Passo(PAD_CROSS, 1); /* 2 */
    Enigma_Passo(PAD_LEFT, 1);  Enigma_Passo(PAD_CROSS, 1); /* 1 */
    Enigma_Passo(PAD_RIGHT, 1); Enigma_Passo(PAD_RIGHT, 1); Enigma_Passo(PAD_CROSS, 1); /* 3 */
    int ok_seq = Enigma_ResolvidoUltimo();

    /* 5. Deslizante 3x3 (1 passo: 123456708 -> mover 8 da col 2 para col 1) */
    Enigma_Abrir(ENIGMA_DESLIZANTE, "QUADRO", "123456708", "", 0, 0);
    Enigma_Passo(PAD_RIGHT, 1); /* vai de (1,2) para (2,2) onde esta 8 */
    Enigma_Passo(PAD_CROSS, 1);
    int ok_desliz = Enigma_ResolvidoUltimo();

    /* 6. Luzes 3x3 (cruz desligada -> clicar centro (1,1) acende tudo) */
    Enigma_Abrir(ENIGMA_LUZES, "PAINEL", "101000101", "", 0, 0);
    Enigma_Passo(PAD_CROSS, 1);
    int ok_luz = Enigma_ResolvidoUltimo();

    /* 7. Charada (correta = 2) */
    Enigma_Abrir(ENIGMA_CHARADA, "ESFINGE", "Q?|A|B|C|2", "", 0, 0);
    Enigma_Passo(PAD_CROSS, 1); /* opcao 1 errada */
    int ch_err = !Enigma_ResolvidoUltimo();
    Enigma_Passo(PAD_DOWN, 1); Enigma_Passo(PAD_CROSS, 1); /* opcao 2 certa */
    int ok_char = ch_err && Enigma_ResolvidoUltimo();

    /* 8. Fatiamento UV 3x3 para textura do quebra-cabeca */
    StandardTexture stub_tex = { (uint32_t)(1u << 7), 0, { 0, 0, 48, 96 }, { 0, 0, 0, 0 } }; /* 96x96 em 8bpp */
    uint8_t u0 = 0, v0 = 0, u1 = 0, v1 = 0, u0b = 0, v0b = 0, u1b = 0, v1b = 0;
    tex_uv_box(&stub_tex, 0, 0, 3, 3, &u0, &v0, &u1, &v1);
    tex_uv_box(&stub_tex, 2, 2, 3, 3, &u0b, &v0b, &u1b, &v1b);
    int ok_uv = (u0 == 0 && v0 == 0 && u1 == 31 && v1 == 31 && u0b == 64 && v0b == 64 && u1b == 95 && v1b == 95);

    Enigma_Reset();
    int ok = ok_cofre && ok_tubos && ok_cod && ok_seq && ok_desliz && ok_luz && ok_char && ok_uv;
    snprintf(msg, (size_t)max, "7 tipos (%d%d%d%d%d%d%d) tex_uv=%d",
             ok_cofre, ok_tubos, ok_cod, ok_seq, ok_desliz, ok_luz, ok_char, ok_uv);
    return ok;
}
