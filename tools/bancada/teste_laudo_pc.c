/* P75: o LAUDOTEST do motor de laudo compilado no PC (o mesmo bancada_laudo.c das duas engines, com a base gerada).
 * O tools/bancada/test_bancada.py compila com o gcc do PC e roda; imprime o laudo de exemplo para conferir o texto. */
#include "bancada_laudo.h"

#include <stdio.h>

int main(void)
{
    char msg[300];
    int ok = Bancada_TesteLaudo(msg, sizeof msg);
    printf("LAUDOTEST %s %s\n", ok ? "OK" : "FAIL", msg);
    if (!ok) return 1;
    BancadaSintomas s;
    BancadaItem itens[8];
    static char laudo[8192];
    int pos = 0;
    Bancada_SintomasZerar(&s);
    Bancada_SintomaMarcar(&s, BANCADA_S_LEITOR_INSTAVEL, 2, BANCADA_QUEM_ENGINE);
    Bancada_SintomaMarcar(&s, BANCADA_S_VIBRACAO_NAO_FUNCIONA, 3, BANCADA_QUEM_TECNICO);
    int n = Bancada_Laudo(BANCADA_F_PS2_SLIM_7000X, "GH-035", &s, itens, 8);
    Bancada_LaudoTexto(laudo, sizeof laudo, &pos, BANCADA_F_PS2_SLIM_7000X, "GH-035", &s, itens, n);
    fputs(laudo, stdout);
    return 0;
}
