/*
 * AE7 (28/11/2026): a cobertura do percurso do gate (só no build COBERTURA=sim, nunca na entrega). Cada arquivo compilado
 * com o --coverage -fprofile-info-section=gcov_info põe um ponteiro para os contadores dele na seção gcov_info (sem o
 * construtor nem o fopen do fim do programa, que no PS2 não servem). Depois do RESUMO dos autotestes, o
 * Cobertura_Gravar escreve tudo em host:cobertura.bin no formato de fluxo do GCC; no PC, o `gcov-tool merge-stream`
 * (o mesmo GCC 15.2) desfaz em .gcda e o gcov conta as linhas que nunca rodaram (tools/verify/cobertura_ps2.py).
 */
#ifdef PS2_COBERTURA
#include <stdio.h>
#include <stdlib.h>
#include <gcov.h>

extern const struct gcov_info *const __start_gcov_info[];
extern const struct gcov_info *const __stop_gcov_info[];

static void Despejar(const void *d, unsigned n, void *arg)
{
    fwrite(d, 1, n, (FILE *)arg);
}

static void Nome(const char *f, void *arg)
{
    __gcov_filename_to_gcfn(f, Despejar, arg);
}

static void *Reservar(unsigned n, void *arg)
{
    (void)arg;
    return malloc(n); /* só uma vez, no fim do percurso: fica para o fim do programa */
}

/* Os arquivos gravados, ou -1 sem o host:. */
int Cobertura_Gravar(void)
{
    FILE *f = fopen("host:cobertura.bin", "wb");
    if (!f) return -1;
    int n = 0;
    for (const struct gcov_info *const *i = __start_gcov_info; i < __stop_gcov_info; i++, n++)
        __gcov_info_to_gcda(*i, Nome, Despejar, Reservar, f);
    fclose(f);
    return n;
}
#endif
