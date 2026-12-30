#include "ps1_libc.h"
#include "ps1_kernel.h"

#if defined(__GNUC__) && !defined(__mips__)
#pragma GCC diagnostic ignored "-Wnonnull-compare"
#endif

/* ========================================================================== */
/* PSEUDOALEATÓRIO DETERMINÍSTICO (SONY LCG - PÁGINAS 2-30 E 2-34)            */
/* ========================================================================== */

static uint32_t s_rand_seed = 1;

void srand(unsigned int seed) {
    s_rand_seed = (uint32_t)seed;
}

int rand(void) {
    s_rand_seed = s_rand_seed * 1103515245u + 12345u;
    return (int)((s_rand_seed / 65536u) % 32768u);
}

/* ========================================================================== */
/* ORDENAÇÃO E BUSCA DETERMINÍSTICA SEM HEAP (PÁGINAS 2-8 E 2-29)             */
/* ========================================================================== */

static void swap_elements(uint8_t *a, uint8_t *b, size_t w) {
    if (a == b) return;
    while (w >= 4 && (((uintptr_t)a | (uintptr_t)b) & 3) == 0) {
        uint32_t tmp = *(uint32_t *)(void *)a;
        *(uint32_t *)(void *)a = *(uint32_t *)(void *)b;
        *(uint32_t *)(void *)b = tmp;
        a += 4;
        b += 4;
        w -= 4;
    }
    while (w > 0) {
        uint8_t tmp = *a;
        *a = *b;
        *b = tmp;
        ++a;
        ++b;
        --w;
    }
}

static void insertion_sort(uint8_t *base, size_t n, size_t w, int (*fcmp)(const void *, const void *)) {
    for (size_t i = 1; i < n; ++i) {
        size_t j = i;
        while (j > 0 && fcmp(base + (j - 1) * w, base + j * w) > 0) {
            swap_elements(base + (j - 1) * w, base + j * w, w);
            --j;
        }
    }
}

typedef struct {
    size_t lo;
    size_t hi;
} PartitionRange;

static size_t partition_step(uint8_t *b, size_t lo, size_t hi, size_t w, int (*fcmp)(const void *, const void *)) {
    size_t mid = lo + (hi - lo) / 2;
    swap_elements(b + mid * w, b + hi * w, w);
    uint8_t *pivot = b + hi * w;
    size_t i = lo;
    for (size_t j = lo; j < hi; ++j) {
        if (fcmp(b + j * w, pivot) <= 0) {
            swap_elements(b + i * w, b + j * w, w);
            i++;
        }
    }
    swap_elements(b + i * w, b + hi * w, w);
    return i;
}

void qsort(void *base, size_t n, size_t w, int (*fcmp)(const void *, const void *)) {
    if (!base || n < 2 || w == 0 || !fcmp) return;
    if (n <= 7) {
        insertion_sort((uint8_t *)base, n, w, fcmp);
        return;
    }
    /* AU1 (16/11/2026, PS1-A01-ERR-004): a versão herdada empilhava os dois lados numa pilha de 14 e, quando ela
     * enchia, jogava a faixa fora em silêncio (o vetor saía mal ordenado). Agora a faixa maior vai para a pilha e o
     * laço segue na menor: cada faixa empilhada tem no máximo metade da anterior, então 32 entradas bastam para
     * qualquer n de 32 bits (32 * 8 = 256 bytes de pilha) e nada é descartado. */
    uint8_t *b = (uint8_t *)base;
    PartitionRange stack[32];
    int top = 0;
    stack[0].lo = 0;
    stack[0].hi = n - 1;

    while (top >= 0) {
        size_t lo = stack[top].lo;
        size_t hi = stack[top].hi;
        top--;
        while (hi > lo) {
            if ((hi - lo + 1) <= 7) {
                insertion_sort(b + lo * w, hi - lo + 1, w, fcmp);
                break;
            }
            size_t p = partition_step(b, lo, hi, w, fcmp);
            size_t esq = p - lo;  /* elementos à esquerda do pivô */
            size_t dir = hi - p;  /* elementos à direita */
            if (esq > dir) {
                if (esq > 1) { top++; stack[top].lo = lo; stack[top].hi = p - 1; }
                if (dir == 0) break;
                lo = p + 1;
            } else {
                if (dir > 1) { top++; stack[top].lo = p + 1; stack[top].hi = hi; }
                if (esq == 0) break;
                hi = p - 1;
            }
        }
    }
}

void *bsearch(const void *key, const void *base, size_t n, size_t w, int (*fcmp)(const void *, const void *)) {
    if (!key || !base || n == 0 || w == 0 || !fcmp) return NULL;
    size_t lo = 0;
    size_t hi = n;
    while (lo < hi) {
        size_t mid = lo + (hi - lo) / 2;
        const void *elem = (const uint8_t *)base + (mid * w);
        int cmp = fcmp(key, elem);
        if (cmp == 0) return (void *)elem;
        if (cmp < 0) hi = mid;
        else lo = mid + 1;
    }
    return NULL;
}

/* ========================================================================== */
/* ARITMÉTICA E CONVERSÃO NUMÉRICA (PÁGINAS 2-4, 2-5, 2-49 E 2-50)            */
/* ========================================================================== */

static int is_whitespace(char c) {
    return (c == ' ' || c == '\t' || c == '\n' || c == '\r' || c == '\f' || c == '\v');
}

static int char_to_digit(char c) {
    if (c >= '0' && c <= '9') return c - '0';
    if (c >= 'a' && c <= 'z') return c - 'a' + 10;
    if (c >= 'A' && c <= 'Z') return c - 'A' + 10;
    return -1;
}

static const char *parse_base_prefix(const char *s, int *base) {
    if (s[0] == '0') {
        if ((s[1] == 'x' || s[1] == 'X') && (*base == 0 || *base == 16)) {
            *base = 16;
            return s + 2;
        }
        if ((s[1] == 'b' || s[1] == 'B') && (*base == 0 || *base == 2)) {
            *base = 2;
            return s + 2;
        }
        if ((s[1] == 'o' || s[1] == 'O') && (*base == 0 || *base == 8)) {
            *base = 8;
            return s + 2;
        }
        if (*base == 0) {
            *base = 8;
            return s + 1;
        }
    }
    if (*base == 0) *base = 10;
    return s;
}

unsigned long strtoul(const char *str, char **endp, int base) {
    if (!str) return 0;
    const char *s = str;
    while (is_whitespace(*s)) s++;
    int neg = 0;
    if (*s == '-') { neg = 1; s++; }
    else if (*s == '+') { s++; }

    s = parse_base_prefix(s, &base);
    if (base < 2 || base > 36) return 0;

    unsigned long acc = 0;
    unsigned long cutoff = ULONG_MAX / (unsigned long)base;
    unsigned long cutlim = ULONG_MAX % (unsigned long)base;
    int any = 0;
    int ovf = 0;

    for (;;) {
        int d = char_to_digit(*s);
        if (d < 0 || d >= base) break;
        if (ovf || acc > cutoff || (acc == cutoff && (unsigned long)d > cutlim)) {
            ovf = 1;
        } else {
            acc = acc * (unsigned long)base + (unsigned long)d;
        }
        any = 1;
        s++;
    }
    if (endp) *endp = (char *)(any ? s : str);
    if (ovf) return ULONG_MAX;
    return neg ? (unsigned long)(-(long)acc) : acc;
}

__attribute__((weak)) long strtol(const char *str, char **endp, int base) {
    if (!str) return 0;
    const char *s = str;
    while (is_whitespace(*s)) s++;
    int neg = 0;
    if (*s == '-') { neg = 1; s++; }
    else if (*s == '+') { s++; }

    s = parse_base_prefix(s, &base);
    if (base < 2 || base > 36) return 0;

    unsigned long acc = 0;
    unsigned long lim = neg ? ((unsigned long)LONG_MAX + 1UL) : (unsigned long)LONG_MAX;
    unsigned long cutoff = lim / (unsigned long)base;
    unsigned long cutlim = lim % (unsigned long)base;
    int any = 0;
    int ovf = 0;

    for (;;) {
        int d = char_to_digit(*s);
        if (d < 0 || d >= base) break;
        if (ovf || acc > cutoff || (acc == cutoff && (unsigned long)d > cutlim)) {
            ovf = 1;
        } else {
            acc = acc * (unsigned long)base + (unsigned long)d;
        }
        any = 1;
        s++;
    }
    if (endp) *endp = (char *)(any ? s : str);
    if (ovf) return neg ? LONG_MIN : LONG_MAX;
    return neg ? (long)(-(long)acc) : (long)acc;
}

int atoi(const char *str) {
    return (int)strtol(str, NULL, 10);
}

long atol(const char *str) {
    return strtol(str, NULL, 10);
}

int abs(int n) {
    return (n < 0) ? -n : n;
}

long labs(long n) {
    return (n < 0) ? -n : n;
}

/* ========================================================================== */
/* MANIPULAÇÃO DE MEMÓRIA (PÁGINAS 2-6, 2-7, 2-20 A 2-23)                      */
/* ========================================================================== */

__attribute__((weak)) void *memmove(void *dest, const void *src, size_t n) {
    if (!dest || !src || n == 0 || dest == src) return dest;
    uint8_t *d = (uint8_t *)dest;
    const uint8_t *s = (const uint8_t *)src;
    if (d < s) {
        for (size_t i = 0; i < n; ++i) d[i] = s[i];
    } else {
        for (size_t i = n; i > 0; --i) d[i - 1] = s[i - 1];
    }
    return dest;
}

__attribute__((weak)) void *memcpy(void *dest, const void *src, size_t n) {
    return memmove(dest, src, n);
}

__attribute__((weak)) void *memset(void *dest, int c, size_t n) {
    if (!dest || n == 0) return dest;
    uint8_t *d = (uint8_t *)dest;
    for (size_t i = 0; i < n; ++i) d[i] = (uint8_t)c;
    return dest;
}

__attribute__((weak)) int memcmp(const void *s1, const void *s2, size_t n) {
    if (!s1 || !s2 || n == 0) return 0;
    const uint8_t *p1 = (const uint8_t *)s1;
    const uint8_t *p2 = (const uint8_t *)s2;
    for (size_t i = 0; i < n; ++i) {
        if (p1[i] != p2[i]) return (int)p1[i] - (int)p2[i];
    }
    return 0;
}

__attribute__((weak)) void *memchr(const void *s, int c, size_t n) {
    if (!s) return NULL;
    const uint8_t *p = (const uint8_t *)s;
    uint8_t target = (uint8_t)c;
    for (size_t i = 0; i < n; ++i) {
        if (p[i] == target) return (void *)(p + i);
    }
    return NULL;
}

void bcopy(const void *src, void *dest, size_t n) {
    (void)memmove(dest, src, n);
}

void bzero(void *dest, size_t n) {
    (void)memset(dest, 0, n);
}

int bcmp(const void *s1, const void *s2, size_t n) {
    return memcmp(s1, s2, n);
}

/* ========================================================================== */
/* MANIPULAÇÃO DE STRINGS (PÁGINAS 2-35 A 2-48)                                */
/* ========================================================================== */

__attribute__((weak)) size_t strlen(const char *s) {
    if (!s) return 0;
    size_t len = 0;
    while (s[len] != '\0') len++;
    return len;
}

__attribute__((weak)) char *strcpy(char *dest, const char *src) {
    if (!dest || !src) return dest;
    size_t i = 0;
    while (src[i] != '\0') {
        dest[i] = src[i];
        i++;
    }
    dest[i] = '\0';
    return dest;
}

__attribute__((weak)) char *strncpy(char *dest, const char *src, size_t n) {
    if (!dest || !src || n == 0) return dest;
    size_t i = 0;
    while (i < n && src[i] != '\0') {
        dest[i] = src[i];
        i++;
    }
    while (i < n) {
        dest[i] = '\0';
        i++;
    }
    return dest;
}

__attribute__((weak)) char *strcat(char *dest, const char *src) {
    if (!dest || !src) return dest;
    size_t d_len = strlen(dest);
    size_t i = 0;
    while (src[i] != '\0') {
        dest[d_len + i] = src[i];
        i++;
    }
    dest[d_len + i] = '\0';
    return dest;
}

__attribute__((weak)) char *strncat(char *dest, const char *src, size_t n) {
    if (!dest || !src || n == 0) return dest;
    size_t d_len = strlen(dest);
    size_t i = 0;
    while (i < n && src[i] != '\0') {
        dest[d_len + i] = src[i];
        i++;
    }
    dest[d_len + i] = '\0';
    return dest;
}

__attribute__((weak)) int strcmp(const char *s1, const char *s2) {
    if (!s1 || !s2) return (s1 == s2) ? 0 : (s1 ? 1 : -1);
    while (*s1 && (*s1 == *s2)) {
        s1++;
        s2++;
    }
    return (int)(uint8_t)*s1 - (int)(uint8_t)*s2;
}

__attribute__((weak)) int strncmp(const char *s1, const char *s2, size_t n) {
    if (n == 0 || !s1 || !s2) return 0;
    while (n > 1 && *s1 && (*s1 == *s2)) {
        s1++;
        s2++;
        n--;
    }
    return (int)(uint8_t)*s1 - (int)(uint8_t)*s2;
}

__attribute__((weak)) char *strchr(const char *s, int c) {
    if (!s) return NULL;
    char target = (char)c;
    while (*s) {
        if (*s == target) return (char *)s;
        s++;
    }
    return (target == '\0') ? (char *)s : NULL;
}

__attribute__((weak)) char *strrchr(const char *s, int c) {
    if (!s) return NULL;
    char target = (char)c;
    const char *last = NULL;
    while (*s) {
        if (*s == target) last = s;
        s++;
    }
    if (target == '\0') return (char *)s;
    return (char *)last;
}

__attribute__((weak)) char *strstr(const char *haystack, const char *needle) {
    if (!haystack || !needle) return NULL;
    if (*needle == '\0') return (char *)haystack;
    size_t n_len = strlen(needle);
    while (*haystack) {
        if (*haystack == *needle && memcmp(haystack, needle, n_len) == 0) {
            return (char *)haystack;
        }
        haystack++;
    }
    return NULL;
}

size_t strspn(const char *s, const char *accept) {
    if (!s || !accept) return 0;
    size_t count = 0;
    while (*s) {
        if (!strchr(accept, *s)) break;
        count++;
        s++;
    }
    return count;
}

size_t strcspn(const char *s, const char *reject) {
    if (!s || !reject) return 0;
    size_t count = 0;
    while (*s) {
        if (strchr(reject, *s)) break;
        count++;
        s++;
    }
    return count;
}

__attribute__((weak)) char *strpbrk(const char *s, const char *accept) {
    if (!s || !accept) return NULL;
    while (*s) {
        if (strchr(accept, *s)) return (char *)s;
        s++;
    }
    return NULL;
}

static char *s_strtok_next = NULL;

__attribute__((weak)) char *strtok(char *str, const char *delim) {
    if (str) s_strtok_next = str;
    if (!s_strtok_next) return NULL;

    s_strtok_next += strspn(s_strtok_next, delim);
    if (*s_strtok_next == '\0') {
        s_strtok_next = NULL;
        return NULL;
    }
    char *token = s_strtok_next;
    s_strtok_next += strcspn(s_strtok_next, delim);
    if (*s_strtok_next != '\0') {
        *s_strtok_next = '\0';
        s_strtok_next++;
    } else {
        s_strtok_next = NULL;
    }
    return token;
}

/* ========================================================================== */
/* PROTEÇÃO DE CONCORRÊNCIA EM I/O SERIAL (PÁGINA 2-25)                        */
/* ========================================================================== */

static volatile int s_ps1_io_lock = 0;
static uint32_t     s_ps1_io_contention_count = 0;

void ps1_io_lock_acquire(void) {
    while (s_ps1_io_lock != 0) {
        s_ps1_io_contention_count++;
#if defined(__mips__)
        __asm__ volatile("nop");
#endif
    }
    s_ps1_io_lock = 1;
}

void ps1_io_lock_release(void) {
    s_ps1_io_lock = 0;
}

int ps1_io_is_locked(void) {
    return s_ps1_io_lock;
}

uint32_t ps1_io_get_contention_count(void) {
    return s_ps1_io_contention_count;
}

int ps1_safe_putchar(int c) {
    ps1_io_lock_acquire();
#if defined(__mips__)
    /* Emit direct to Sony BIOS TTY Hook 0x3C / SIO */
    register int ch __asm__("$a0") = c;
    __asm__ volatile("li $t1, 0x3C; jalr $t1; nop" : : "r"(ch) : "$v0", "$v1", "$a1", "$a2", "$a3", "$t0", "$t1", "$t2", "$ra");
#else
    (void)c;
#endif
    ps1_io_lock_release();
    return c;
}

int ps1_safe_puts(const char *s) {
    if (!s) return -1;
    ps1_io_lock_acquire();
    while (*s) {
#if defined(__mips__)
        register int ch __asm__("$a0") = *s;
        __asm__ volatile("li $t1, 0x3C; jalr $t1; nop" : : "r"(ch) : "$v0", "$v1", "$a1", "$a2", "$a3", "$t0", "$t1", "$t2", "$ra");
#endif
        s++;
    }
#if defined(__mips__)
    register int newline __asm__("$a0") = '\n';
    __asm__ volatile("li $t1, 0x3C; jalr $t1; nop" : : "r"(newline) : "$v0", "$v1", "$a1", "$a2", "$a3", "$t0", "$t1", "$t2", "$ra");
#endif
    ps1_io_lock_release();
    return 0;
}

static size_t format_unsigned(char *buf, size_t max, uint32_t val, int base, int uppercase) {
    char tmp[32];
    int idx = 0;
    const char *digits = uppercase ? "0123456789ABCDEF" : "0123456789abcdef";
    if (val == 0) tmp[idx++] = '0';
    while (val > 0 && idx < 31) {
        tmp[idx++] = digits[val % (uint32_t)base];
        val /= (uint32_t)base;
    }
    size_t written = 0;
    while (idx > 0 && written + 1 < max) {
        buf[written++] = tmp[--idx];
    }
    return written;
}

int ps1_safe_vsnprintf(char *buf, size_t maxlen, const char *fmt, va_list args) {
    if (!buf || maxlen == 0 || !fmt) return 0;
    size_t out_pos = 0;
    while (*fmt && out_pos + 1 < maxlen) {
        if (*fmt != '%') {
            buf[out_pos++] = *fmt++;
            continue;
        }
        fmt++;
        /* AU1 (PS1-A01-ERR-005): um '%' no fim do formato copiava o '\0' e o ponteiro passava do fim do texto */
        if (*fmt == '\0') break;
        if (*fmt == '%') { buf[out_pos++] = '%'; fmt++; continue; }
        if (*fmt == 's') {
            const char *str_arg = va_arg(args, const char *);
            if (!str_arg) str_arg = "(null)";
            while (*str_arg && out_pos + 1 < maxlen) buf[out_pos++] = *str_arg++;
            fmt++;
        } else if (*fmt == 'd' || *fmt == 'i') {
            int32_t v = va_arg(args, int32_t);
            uint32_t mag = (uint32_t)v;
            if (v < 0) {
                if (out_pos + 1 < maxlen) buf[out_pos++] = '-';
                mag = 0u - mag; /* AU1 (PS1-A01-ERR-005): o -v estourava no INT32_MIN; em sem sinal é definido */
            }
            out_pos += format_unsigned(buf + out_pos, maxlen - out_pos, mag, 10, 0);
            fmt++;
        } else if (*fmt == 'u') {
            uint32_t v = va_arg(args, uint32_t);
            out_pos += format_unsigned(buf + out_pos, maxlen - out_pos, v, 10, 0);
            fmt++;
        } else if (*fmt == 'x' || *fmt == 'X') {
            uint32_t v = va_arg(args, uint32_t);
            out_pos += format_unsigned(buf + out_pos, maxlen - out_pos, v, 16, (*fmt == 'X'));
            fmt++;
        } else if (*fmt == 'c') {
            char c_arg = (char)va_arg(args, int);
            buf[out_pos++] = c_arg;
            fmt++;
        } else if (*fmt == 'f' || *fmt == 'e' || *fmt == 'E' || *fmt == 'g' || *fmt == 'G') {
            /* Bloqueio estrito de formatos de ponto flutuante em tempo de execução */
            const char *poison = "[FPU_BLOQUEADO]";
            while (*poison && out_pos + 1 < maxlen) buf[out_pos++] = *poison++;
            fmt++;
        } else {
            buf[out_pos++] = *fmt++;
        }
    }
    buf[out_pos] = '\0';
    return (int)out_pos;
}

int ps1_safe_snprintf(char *buf, size_t maxlen, const char *fmt, ...) {
    va_list args;
    va_start(args, fmt);
    int written = ps1_safe_vsnprintf(buf, maxlen, fmt, args);
    va_end(args);
    return written;
}

int ps1_safe_printf(const char *fmt, ...) {
    char temp_buf[256];
    va_list args;
    va_start(args, fmt);
    int count = ps1_safe_vsnprintf(temp_buf, sizeof(temp_buf), fmt, args);
    va_end(args);
    ps1_safe_puts(temp_buf);
    return count;
}
