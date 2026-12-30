#ifndef PS1_LIBC_H
#define PS1_LIBC_H

#include <stdint.h>
#include <stddef.h>
#include <stdbool.h>
#include <stdarg.h>

#ifdef __cplusplus
extern "C" {
#endif

/* ========================================================================== */
/* CONSTANTES DA BIBLIOTECA C PADRÃO SONY (LIBREF46 PÁGINAS 2-3 A 2-53)       */
/* ========================================================================== */

#ifndef RAND_MAX
#define RAND_MAX 32767
#endif

#ifndef LONG_MAX
#define LONG_MAX 2147483647L
#endif

#ifndef LONG_MIN
#define LONG_MIN (-2147483647L - 1L)
#endif

#ifndef ULONG_MAX
#define ULONG_MAX 4294967295UL
#endif

/* ========================================================================== */
/* DESVIOS NÃO-LOCAIS (setjmp / longjmp - PÁGINAS 2-18 E 2-32)                 */
/* ========================================================================== */

#if defined(__mips__)
typedef int32_t jmp_buf[12] __attribute__((aligned(4)));
int  setjmp(jmp_buf env);
void longjmp(jmp_buf env, int val);
#else
#include <setjmp.h>
#endif

/* ========================================================================== */
/* REDIRECIONAMENTO DE COMPATIBILIDADE HOST WINDOWS                           */
/* ========================================================================== */

#if defined(_WIN32) && !defined(__mips__)
#ifdef abs
#undef abs
#endif
#ifdef labs
#undef labs
#endif
#define qsort       ps1_qsort
#define bsearch     ps1_bsearch
#define strtol      ps1_strtol
#define strtoul     ps1_strtoul
#define atoi        ps1_atoi
#define atol        ps1_atol
#define abs         ps1_abs
#define labs        ps1_labs
#define rand        ps1_rand
#define srand       ps1_srand
#define bcopy       ps1_bcopy
#define bzero       ps1_bzero
#define bcmp        ps1_bcmp
#define memmove     ps1_memmove
#define strspn      ps1_strspn
#define strcspn     ps1_strcspn
#define strtok      ps1_strtok
#endif

/* ========================================================================== */
/* PROTÓTIPOS DAS FUNÇÕES DA STANDARD C LIBRARY SONY LIBREF46                 */
/* ========================================================================== */

/* --- A. Ordenação e Busca Determinística sem Heap --- */
void  qsort(void *base, size_t n, size_t w, int (*fcmp)(const void *, const void *));
void *bsearch(const void *key, const void *base, size_t n, size_t w, int (*fcmp)(const void *, const void *));

/* --- B. Aritmética e Conversão Numérica --- */
long          strtol(const char *str, char **endp, int base);
unsigned long strtoul(const char *str, char **endp, int base);
int           atoi(const char *str);
long          atol(const char *str);
int           abs(int n);
long          labs(long n);

/* --- C. Pseudoaleatório Determinístico (Sony LCG) --- */
int  rand(void);
void srand(unsigned int seed);

/* --- D. Manipulação de Memória --- */
void *memcpy(void *dest, const void *src, size_t n);
void *memmove(void *dest, const void *src, size_t n);
void *memset(void *dest, int c, size_t n);
int   memcmp(const void *s1, const void *s2, size_t n);
void *memchr(const void *s, int c, size_t n);
void  bcopy(const void *src, void *dest, size_t n);
void  bzero(void *dest, size_t n);
int   bcmp(const void *s1, const void *s2, size_t n);

/* --- E. Manipulação de Strings --- */
char  *strcpy(char *dest, const char *src);
char  *strncpy(char *dest, const char *src, size_t n);
char  *strcat(char *dest, const char *src);
char  *strncat(char *dest, const char *src, size_t n);
int    strcmp(const char *s1, const char *s2);
int    strncmp(const char *s1, const char *s2, size_t n);
size_t strlen(const char *s);
char  *strchr(const char *s, int c);
char  *strrchr(const char *s, int c);
char  *strstr(const char *haystack, const char *needle);
size_t strspn(const char *s, const char *accept);
size_t strcspn(const char *s, const char *reject);
char  *strpbrk(const char *s, const char *accept);
char  *strtok(char *str, const char *delim);

/* --- F. Proteção de Concorrência e Emissão Serial I/O --- */
void ps1_io_lock_acquire(void);
void ps1_io_lock_release(void);
int  ps1_io_is_locked(void);
uint32_t ps1_io_get_contention_count(void);

int ps1_safe_putchar(int c);
int ps1_safe_puts(const char *s);
int ps1_safe_printf(const char *fmt, ...);
int ps1_safe_vsnprintf(char *buf, size_t maxlen, const char *fmt, va_list args);
int ps1_safe_snprintf(char *buf, size_t maxlen, const char *fmt, ...);

#ifdef __cplusplus
}
#endif

#endif /* PS1_LIBC_H */
