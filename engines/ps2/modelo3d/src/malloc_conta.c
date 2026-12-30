/* P11 (14/11/2026): a conta das alocações dentro do quadro (ver malloc_conta.h). Sem alocar nada aqui: as tabelas são
 * estáticas, e o embrulho só soma e segue para o alocador de verdade (__real_...). */
#include "malloc_conta.h"

void *__real_malloc(size_t n);
void *__real_calloc(size_t n, size_t t);
void *__real_realloc(void *p, size_t n);
void *__real_memalign(size_t a, size_t n);
void *__wrap_malloc(size_t n);
void *__wrap_calloc(size_t n, size_t t);
void *__wrap_realloc(void *p, size_t n);
void *__wrap_memalign(size_t a, size_t n);

static volatile int s_ligada;
static int s_total, s_n;
static void *s_quem[MALLOC_CONTA_QUEM];
static size_t s_tam[MALLOC_CONTA_QUEM];
static int s_vezes[MALLOC_CONTA_QUEM];

static void Anotar(void *quem, size_t n)
{
    if (!s_ligada) return;
    s_total++;
    for (int i = 0; i < s_n; i++)
        if (s_quem[i] == quem) {
            s_vezes[i]++;
            return;
        }
    if (s_n < MALLOC_CONTA_QUEM) {
        s_quem[s_n] = quem;
        s_tam[s_n] = n;
        s_vezes[s_n] = 1;
        s_n++;
    }
}

void *__wrap_malloc(size_t n)
{
    Anotar(__builtin_return_address(0), n);
    return __real_malloc(n);
}

void *__wrap_calloc(size_t n, size_t t)
{
    Anotar(__builtin_return_address(0), n * t);
    return __real_calloc(n, t);
}

void *__wrap_realloc(void *p, size_t n)
{
    Anotar(__builtin_return_address(0), n);
    return __real_realloc(p, n);
}

void *__wrap_memalign(size_t a, size_t n)
{
    Anotar(__builtin_return_address(0), n);
    return __real_memalign(a, n);
}

void MallocConta_Ligar(int ligar) { s_ligada = ligar ? 1 : 0; }

int MallocConta_Pausar(void)
{
    int antes = s_ligada;
    s_ligada = 0;
    return antes;
}

void MallocConta_Voltar(int antes) { s_ligada = antes; }

int MallocConta_Total(void) { return s_total; }

int MallocConta_Lugares(void *const **quem, const size_t **tam, const int **vezes)
{
    if (quem) *quem = s_quem;
    if (tam) *tam = s_tam;
    if (vezes) *vezes = s_vezes;
    return s_n;
}
