/*
 * AU1 (16/11/2026): o teste das funções da libc do SDK do PS1 no PC.
 *
 * O test_libc_sdk_ps1.py extrai as funções de verdade de sdk/src (libc_vsprintf.c, libc_string.c e ps1_libc.c),
 * renomeadas com o sufixo _sdk, e compila tudo com gcc -m32 (o long de 32 bits, como no R3000). Este arquivo chama
 * cada uma e confere o resultado: o vsnprintf contra o snprintf do PC (o da mingw, conforme o C99), o resto contra os
 * valores esperados escritos aqui. Cada falha sai numa linha "FALHA ..."; o código de saída é o número de falhas.
 */
#include <stdarg.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

int vsnprintf_sdk(char *string, unsigned int size, const char *fmt, va_list ap);
int libc_ulltoa_sdk(unsigned long i, char *dst, int n);
long long strtoll_sdk(const char *str, char **str_end, int base);
long strtol_sdk(const char *str, char **str_end, int base);
void qsort_sdk(void *base, size_t n, size_t w, int (*fcmp)(const void *, const void *));
int ps1_safe_vsnprintf_sdk(char *buf, size_t maxlen, const char *fmt, va_list args);

static int falhas = 0;
static int conferidos = 0;

static void sdk_fmt(char *out, unsigned int n, const char *fmt, ...)
{
    va_list ap;
    va_start(ap, fmt);
    vsnprintf_sdk(out, n, fmt, ap);
    va_end(ap);
}

static int safe_fmt(char *out, size_t n, const char *fmt, ...)
{
    va_list ap;
    int r;
    va_start(ap, fmt);
    r = ps1_safe_vsnprintf_sdk(out, n, fmt, ap);
    va_end(ap);
    return r;
}

static void confere_texto(const char *onde, const char *obtido, const char *esperado)
{
    conferidos++;
    if (strcmp(obtido, esperado) != 0) {
        falhas++;
        printf("FALHA %s: saiu [%s], o certo e [%s]\n", onde, obtido, esperado);
    }
}

/* PS1-A01-ERR-001, ERR-002 e ERR-006: o decimal, o octal e o sinal com largura do vsnprintf, contra o snprintf do PC */
static void testa_vsprintf(void)
{
    static const uint32_t valores[] = {
        0u, 1u, 9u, 10u, 99u, 100u, 12345u, 65535u, 276447231u, 276447232u, 999999999u, 1000000000u,
        1409999999u, 2000000000u, 2147483647u, 2147483648u, 3000000000u, 4294967295u
    };
    static const char *fmts_u[] = { "%u", "%x", "%X", "%o", "%12u", "%-12u|", "%012u", "%08x", "%3u" };
    static const char *fmts_d[] = { "%d", "%i", "%12d", "%-12d|", "%012d", "%+d", "%3d", "%+12d", "%+012d", "%-+8d|" };
    char a[64], b[64], onde[64];
    size_t i, f;

    for (i = 0; i < sizeof(valores) / sizeof(valores[0]); i++) {
        for (f = 0; f < sizeof(fmts_u) / sizeof(fmts_u[0]); f++) {
            sdk_fmt(a, sizeof a, fmts_u[f], (unsigned)valores[i]);
            snprintf(b, sizeof b, fmts_u[f], (unsigned)valores[i]);
            snprintf(onde, sizeof onde, "vsnprintf(\"%s\", %u)", fmts_u[f], (unsigned)valores[i]);
            confere_texto(onde, a, b);
        }
        for (f = 0; f < sizeof(fmts_d) / sizeof(fmts_d[0]); f++) {
            /* os dois sinais em cada formato; a largura com espaços no negativo é o PS1-A01-ERR-006 */
            int lado;
            int v = (int)valores[i];
            for (lado = 0; lado < 2; lado++) {
                if (lado) v = (int)(0u - (unsigned)v); /* o oposto, sem o estouro do -v no INT_MIN */
                sdk_fmt(a, sizeof a, fmts_d[f], v);
                snprintf(b, sizeof b, fmts_d[f], v);
                snprintf(onde, sizeof onde, "vsnprintf(\"%s\", %d)", fmts_d[f], v);
                confere_texto(onde, a, b);
            }
        }
        /* o libc_ulltoa: o número inteiro e o corte em 3 caracteres (sem o '\0', como o contrato dele) */
        libc_ulltoa_sdk(valores[i], a, 32);
        snprintf(b, sizeof b, "%lu", (unsigned long)valores[i]);
        snprintf(onde, sizeof onde, "libc_ulltoa(%u)", (unsigned)valores[i]);
        confere_texto(onde, a, b);
        memset(a, 0, sizeof a);
        {
            int n = libc_ulltoa_sdk(valores[i], a, 3);
            b[3] = 0;
            conferidos++;
            if (n != (int)strlen(b) || strncmp(a, b, 3) != 0) {
                falhas++;
                printf("FALHA libc_ulltoa(%u, n=3): devolveu %d [%s]\n", (unsigned)valores[i], n, a);
            }
        }
    }
    /* o buffer pequeno: nunca passa do tamanho, e termina em '\0' */
    memset(a, 'Z', sizeof a);
    sdk_fmt(a, 5, "%u", 4294967295u);
    confere_texto("vsnprintf(tamanho 5, 4294967295)", a, "4294");
    conferidos++;
    if (a[5] != 'Z') {
        falhas++;
        printf("FALHA vsnprintf(tamanho 5) escreveu depois do fim\n");
    }
}

/* PS1-A01-ERR-003: o strtoll e o strtol */
typedef struct {
    const char *texto;
    int base;
    long long valor;
    int fim; /* onde o str_end tem de parar, em caracteres desde o começo */
} CasoNumero;

static void testa_strtol(void)
{
    static const CasoNumero casos_ll[] = {
        { "05", 10, 5, 2 },            { "010", 10, 10, 3 },          { "0", 10, 0, 1 },
        { "12a", 10, 12, 2 },          { "abc", 10, 0, 0 },           { "19", 8, 1, 1 },
        { "0x1F", 16, 31, 4 },         { "0x1F", 0, 31, 4 },          { "0x1F", 10, 0, 1 },
        { "0x", 16, 0, 1 },            { "0xg", 0, 0, 1 },            { "  -42z", 10, -42, 5 },
        { "+7", 10, 7, 2 },            { "  -", 10, 0, 0 },           { "", 10, 0, 0 },
        { "zz", 36, 1295, 2 },         { "0b101", 0, 5, 5 },          { "0o17", 0, 15, 4 },
        { "017", 0, 17, 3 },           { "017", 8, 15, 3 },           { "7", 1, 0, 0 },
        { "7", 37, 0, 0 },             { "- 5", 10, 0, 0 },
        { "9223372036854775807", 10, 9223372036854775807LL, 19 },
        { "9223372036854775808", 10, 9223372036854775807LL, 19 },
        { "-9223372036854775808", 10, (-9223372036854775807LL - 1), 20 },
        { "-9223372036854775809", 10, (-9223372036854775807LL - 1), 20 },
        { "99999999999999999999", 10, 9223372036854775807LL, 20 },
    };
    static const CasoNumero casos_l[] = {
        { "2147483647", 10, 2147483647LL, 10 },   { "2147483648", 10, 2147483647LL, 10 },
        { "-2147483648", 10, -2147483648LL, 11 }, { "-2147483649", 10, -2147483648LL, 11 },
        { "ffffffff", 16, 2147483647LL, 8 },      { "-7fffffff", 16, -2147483647LL, 9 },
        { "123", 10, 123, 3 },                    { "05", 10, 5, 2 },
    };
    size_t i;
    char *fim;

    for (i = 0; i < sizeof(casos_ll) / sizeof(casos_ll[0]); i++) {
        const CasoNumero *c = &casos_ll[i];
        fim = (char *)0x1;
        long long v = strtoll_sdk(c->texto, &fim, c->base);
        conferidos++;
        if (v != c->valor || fim != c->texto + c->fim) {
            falhas++;
            printf("FALHA strtoll(\"%s\", %d): %lld fim +%d; o certo e %lld fim +%d\n", c->texto, c->base, v,
                (int)(fim - c->texto), c->valor, c->fim);
        }
    }
    for (i = 0; i < sizeof(casos_l) / sizeof(casos_l[0]); i++) {
        const CasoNumero *c = &casos_l[i];
        fim = (char *)0x1;
        long v = strtol_sdk(c->texto, &fim, c->base);
        conferidos++;
        if ((long long)v != c->valor || fim != c->texto + c->fim) {
            falhas++;
            printf("FALHA strtol(\"%s\", %d): %ld fim +%d; o certo e %lld fim +%d\n", c->texto, c->base, v,
                (int)(fim - c->texto), c->valor, c->fim);
        }
    }
    conferidos++;
    if (strtoll_sdk(NULL, NULL, 10) != 0 || strtol_sdk("5", NULL, 10) != 5) {
        falhas++;
        printf("FALHA strtol sem o str_end\n");
    }
}

/* PS1-A01-ERR-004: o qsort ordena tudo, sem descartar faixa */
static int compara_int(const void *a, const void *b)
{
    int x = *(const int *)a, y = *(const int *)b;
    return (x > y) - (x < y);
}

static void testa_qsort(void)
{
    static int v[6000];
    static const int tamanhos[] = { 0, 1, 2, 7, 8, 9, 50, 1000, 6000 };
    size_t t;
    int tipo;
    unsigned semente = 12345u;

    for (t = 0; t < sizeof(tamanhos) / sizeof(tamanhos[0]); t++) {
        int n = tamanhos[t];
        for (tipo = 0; tipo < 5; tipo++) {
            long long soma = 0, soma2 = 0;
            int i;
            for (i = 0; i < n; i++) {
                switch (tipo) {
                    case 0: semente = semente * 1103515245u + 12345u; v[i] = (int)(semente >> 8) % 100000; break;
                    case 1: v[i] = i; break;                   /* já ordenado */
                    case 2: v[i] = n - i; break;               /* ao contrário */
                    case 3: v[i] = 7; break;                   /* todos iguais */
                    default: v[i] = (i % 2) ? i : n - i; break; /* dentes de serra */
                }
                soma += v[i];
            }
            qsort_sdk(v, (size_t)n, sizeof(int), compara_int);
            for (i = 0; i < n; i++) soma2 += v[i];
            conferidos++;
            for (i = 1; i < n; i++) {
                if (v[i - 1] > v[i]) break;
            }
            if (i < n || soma != soma2) {
                falhas++;
                printf("FALHA qsort(n=%d, tipo %d): fora de ordem na posicao %d ou soma diferente\n", n, tipo, i);
            }
        }
    }
}

/* PS1-A01-ERR-005: o ps1_safe_vsnprintf */
static void testa_safe(void)
{
    char a[64];
    {
        /* o '%' no fim: o texto e também a contagem (a versão herdada copiava o '\0' e seguia lendo depois do fim,
         * o que o texto não mostra, mas a contagem sim) */
        static const char formatos[2][8] = { "abc%", "XYZWVUT" };
        int n = safe_fmt(a, sizeof a, formatos[0]);
        confere_texto("ps1_safe(\"abc%\")", a, "abc");
        conferidos++;
        if (n != 3) {
            falhas++;
            printf("FALHA ps1_safe(\"abc%%\") devolveu %d caracteres, o certo e 3\n", n);
        }
    }
    safe_fmt(a, sizeof a, "%d", (int32_t)(-2147483647 - 1));
    confere_texto("ps1_safe(\"%d\", INT32_MIN)", a, "-2147483648");
    safe_fmt(a, sizeof a, "%d/%u/%x/%s", -5, 4294967295u, 0xBEEFu, "ok");
    confere_texto("ps1_safe(misto)", a, "-5/4294967295/beef/ok");
    safe_fmt(a, 1, "abc");
    confere_texto("ps1_safe(tamanho 1)", a, "");
    memset(a, 'Z', sizeof a);
    safe_fmt(a, 6, "%s", "texto comprido");
    confere_texto("ps1_safe(tamanho 6)", a, "texto");
}

int main(void)
{
    testa_vsprintf();
    testa_strtol();
    testa_qsort();
    testa_safe();
    printf("CONFERIDOS %d FALHAS %d\n", conferidos, falhas);
    return falhas > 255 ? 255 : falhas;
}
