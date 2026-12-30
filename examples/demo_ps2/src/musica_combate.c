#include "musica_combate.h"
#include "musica.h"

static int s_faixa = -1, s_fade_entrar = 60, s_fade_sair = 120, s_espera = 180;
static int s_em, s_anterior = -1, s_sem, s_entradas, s_saidas;
static int s_suspenso; /* o script trocou a música no meio do combate: a engine espera o combate acabar */

int MusCombate_Definir(int faixa, int fade_entrar, int fade_sair, int espera)
{
    if (faixa >= Musica_Faixas()) return 0;
    MusCombate_Desligar();
    s_faixa = faixa < 0 ? -1 : faixa;
    s_fade_entrar = fade_entrar < 0 ? 0 : fade_entrar;
    s_fade_sair = fade_sair < 0 ? 0 : fade_sair;
    s_espera = espera < 1 ? 1 : espera;
    s_entradas = s_saidas = 0;
    return 1;
}

/* a volta: a faixa de antes com o fade de saída (ou o silêncio, se não tocava nada) */
static void Voltar(void)
{
    s_em = 0;
    s_sem = 0;
    s_saidas++;
    if (s_anterior == s_faixa) return; /* o combate já tocava antes: nada muda */
    if (s_anterior >= 0) Musica_TocarFaixa(s_anterior, 1, s_fade_sair);
    else Musica_Parar(s_fade_sair);
}

void MusCombate_Desligar(void)
{
    if (s_em && Musica_Faixa() == s_faixa) Voltar();
    s_em = 0;
    s_sem = 0;
    s_suspenso = 0;
    s_faixa = -1;
}

void MusCombate_Quadro(int perseguindo)
{
    if (s_faixa < 0) return;
    if (s_em && Musica_Faixa() != s_faixa) {
        /* o script trocou a música no meio do combate: ele manda até este combate acabar */
        s_em = 0;
        s_sem = 0;
        s_suspenso = 1;
    }
    if (s_suspenso) {
        if (perseguindo > 0) s_sem = 0;
        else if (++s_sem >= s_espera) {
            s_suspenso = 0;
            s_sem = 0;
        }
        return;
    }
    if (perseguindo > 0) {
        s_sem = 0;
        if (!s_em) {
            s_em = 1;
            s_entradas++;
            s_anterior = Musica_Faixa();
            if (s_anterior != s_faixa) Musica_TocarFaixa(s_faixa, 1, s_fade_entrar);
        }
    } else if (s_em && ++s_sem >= s_espera) Voltar();
}

int MusCombate_EmCombate(void) { return s_em; }
int MusCombate_Faixa(void) { return s_faixa; }
int MusCombate_Anterior(void) { return s_em ? s_anterior : -1; }

void MusCombate_Contagem(int *entradas, int *saidas)
{
    if (entradas) *entradas = s_entradas;
    if (saidas) *saidas = s_saidas;
}
