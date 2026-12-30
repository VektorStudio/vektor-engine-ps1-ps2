/* O modo demonstração do PS2 (ver demo.h). */
#include "demo.h"

#include <stdio.h>

static int s_limite, s_parado, s_tocando, s_fim, s_desligada;
static u32 s_antes;

void Demo_Iniciar(int quadros_parado)
{
    s_limite = quadros_parado > 0 ? quadros_parado : 0;
    s_parado = s_tocando = s_fim = s_desligada = 0;
    s_antes = 0;
}

void Demo_Tocar(void)
{
    s_tocando = 1;
    s_fim = 0;
}

void Demo_Desligar(void)
{
    s_desligada = 1;
    s_tocando = 0;
}

int Demo_Tocando(void) { return s_tocando; }
int Demo_Fim(void) { return s_fim; }

int Demo_Quadro(int no_titulo, u32 botoes, int fita_tocando)
{
    u32 novos = botoes & ~s_antes;
    s_antes = botoes;
    if (s_tocando) {
        /* um botão apertado agora (o que já estava segurado quando ela começou não conta) ou a fita no fim */
        if (novos) s_fim = DEMO_FIM_BOTAO;
        else if (!fita_tocando) s_fim = DEMO_FIM_FITA;
        if (s_fim) {
            s_tocando = 0;
            s_desligada = 1; /* até o reinício */
            return DEMO_ACABAR;
        }
        return DEMO_TOCANDO;
    }
    if (s_limite <= 0 || s_desligada) return DEMO_NADA;
    if (!no_titulo || botoes) {
        s_parado = 0;
        return DEMO_NADA;
    }
    if (++s_parado >= s_limite) {
        s_parado = 0;
        return DEMO_COMECAR;
    }
    return DEMO_NADA;
}

int Demo_Teste(char *msg, int max)
{
    int erros = 0, comecou = -1;
    /* 1. 100 quadros parados no título: começa no 100º */
    Demo_Iniciar(100);
    for (int q = 1; q <= 120 && comecou < 0; q++)
        if (Demo_Quadro(1, 0, 0) == DEMO_COMECAR) comecou = q;
    erros += comecou != 100;
    /* 2. um botão no meio zera a conta; fora do título não conta */
    Demo_Iniciar(100);
    int r = DEMO_NADA, q2 = 0;
    for (int q = 1; q <= 60; q++) r |= Demo_Quadro(1, 0, 0);
    Demo_Quadro(1, 0x10, 0);
    for (int q = 1; q <= 50; q++) r |= Demo_Quadro(0, 0, 0);
    for (q2 = 1; q2 <= 200; q2++)
        if (Demo_Quadro(1, 0, 0) == DEMO_COMECAR) break;
    erros += r != DEMO_NADA || q2 != 100;
    /* 3. tocando: o botão segurado desde antes não termina; o fim da fita termina */
    Demo_Iniciar(10);
    Demo_Quadro(1, 0, 0);
    for (int q = 0; q < 9; q++) Demo_Quadro(1, 0, 0);
    Demo_Tocar();
    int t1 = Demo_Quadro(1, 0, 1), t2 = Demo_Quadro(0, 0, 1), t3 = Demo_Quadro(0, 0, 0), fim_fita = Demo_Fim();
    erros += t1 != DEMO_TOCANDO || t2 != DEMO_TOCANDO || t3 != DEMO_ACABAR || fim_fita != DEMO_FIM_FITA || Demo_Tocando();
    /* depois de acabar, não começa de novo sem o reinício */
    int de_novo = 0;
    for (int q = 0; q < 50; q++) de_novo |= Demo_Quadro(1, 0, 0) == DEMO_COMECAR;
    erros += de_novo;
    /* 4. o botão novo termina; o segurado não */
    Demo_Iniciar(5);
    Demo_Tocar();
    Demo_Quadro(0, 0x20, 1); /* novo agora: termina */
    int fim_botao = Demo_Fim();
    erros += fim_botao != DEMO_FIM_BOTAO;
    Demo_Iniciar(5);
    Demo_Quadro(1, 0x20, 0); /* segurado antes de tocar */
    Demo_Tocar();
    int seg = Demo_Quadro(0, 0x20, 1);
    erros += seg != DEMO_TOCANDO;
    /* 5. desligada (0) nunca começa; sem a fita (Demo_Desligar) também não */
    Demo_Iniciar(0);
    int nunca = 0;
    for (int q = 0; q < 300; q++) nunca |= Demo_Quadro(1, 0, 0) != DEMO_NADA;
    Demo_Iniciar(3);
    for (int q = 0; q < 3; q++) Demo_Quadro(1, 0, 0);
    Demo_Desligar();
    for (int q = 0; q < 10; q++) nunca |= Demo_Quadro(1, 0, 0) != DEMO_NADA;
    erros += nunca;
    snprintf(msg, (size_t)max, "comecou no quadro %d de 100 parado; com o botao no meio, %d quadros depois; fim pela fita %d, pelo botao %d; %d erro(s)",
             comecou, q2, fim_fita, fim_botao, erros);
    Demo_Iniciar(0);
    return erros == 0;
}
