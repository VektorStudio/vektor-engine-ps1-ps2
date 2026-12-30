/* PRDS4: o lado C do protocolo compilado no PC (o test_prds_protocolo.py compara a saída com o tools/prds/protocolo.py).
 *   montar <canal> <tipo> <flags> <seq> <tempo> <carga_hex>   imprime o quadro em hex
 *   ler <quadro_hex>                                         imprime "OK canal tipo flags seq tempo carga_hex" ou "ERRO n"
 *   seq <s1> <s2> ...                                        imprime "recebidos perdidos repetidos fora_de_ordem"
 *   fila <c|n>...                                            põe um quadro de 1 byte (o índice) por letra; imprime a
 *                                                            ordem de saída e "recusados descartados" */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "prds_protocolo.h"

static uint8_t s_a[4096], s_b[4096];

static int DeHex(const char *h, uint8_t *o)
{
    int n = (int)strlen(h) / 2;
    for (int i = 0; i < n; i++) {
        unsigned v;
        sscanf(h + 2 * i, "%2x", &v);
        o[i] = (uint8_t)v;
    }
    return n;
}

static void Hex(const uint8_t *d, int n)
{
    for (int i = 0; i < n; i++) printf("%02x", d[i]);
}

int main(int argc, char **argv)
{
    if (argc < 2) return 2;
    if (!strcmp(argv[1], "montar") && argc == 8) {
        int n = DeHex(argv[7], s_a);
        int t = Prds_Montar(s_b, sizeof s_b, atoi(argv[2]), atoi(argv[3]), atoi(argv[4]), (uint32_t)strtoul(argv[5], 0, 10),
                            (uint32_t)strtoul(argv[6], 0, 10), s_a, n);
        if (t < 0) {
            printf("ERRO\n");
            return 0;
        }
        Hex(s_b, t);
        printf("\n");
        return 0;
    }
    if (!strcmp(argv[1], "ler") && argc == 3) {
        int n = DeHex(argv[2], s_a), usados;
        PrdsQuadro q;
        int r = Prds_Ler(s_a, n, &q, s_b, sizeof s_b, &usados);
        if (r != PRDS_OK) {
            printf("ERRO %d\n", r);
            return 0;
        }
        printf("OK %d %d %d %u %u ", q.canal, q.tipo, q.flags, (unsigned)q.seq, (unsigned)q.tempo_us);
        Hex(s_b, q.original);
        printf(" %d\n", usados);
        return 0;
    }
    if (!strcmp(argv[1], "seq")) {
        PrdsSeq s;
        memset(&s, 0, sizeof s);
        for (int i = 2; i < argc; i++) Prds_SeqVer(&s, (uint32_t)strtoul(argv[i], 0, 10));
        printf("%u %u %u %u\n", (unsigned)s.recebidos, (unsigned)s.perdidos, (unsigned)s.repetidos, (unsigned)s.fora_de_ordem);
        return 0;
    }
    if (!strcmp(argv[1], "fila") && argc == 3) {
        static PrdsFila f;
        Prds_FilaZerar(&f);
        for (int i = 0; argv[2][i]; i++) {
            uint8_t b = (uint8_t)i;
            Prds_FilaPor(&f, &b, 1, argv[2][i] == 'c');
        }
        uint8_t o;
        while (Prds_FilaTirar(&f, &o, 1) == 1) printf("%d ", o);
        printf("| %u %u\n", (unsigned)f.recusados, (unsigned)f.descartados);
        return 0;
    }
    return 2;
}
