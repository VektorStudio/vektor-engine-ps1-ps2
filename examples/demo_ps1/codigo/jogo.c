/* CP5 (04/12/2026): o jogo de teste dos ganchos. Conta cada chamada da engine e, a cada 300 quadros de jogo, mostra a
 * contagem no TTY (o gate emulator cobra a linha GANCHOSTEST). Não muda nada no jogo: o dano volta como veio. */
#include "ganchos.h"

int printf(const char *formato, ...); /* o do SDK (a conferência compila sem os cabeçalhos do console) */

static int n_iniciar, n_quadro, n_entrar, n_sair, n_item, n_interagir, n_bater, n_golpe, n_morrer;
static int ultima_sala = -1;
static int n_salvar, n_carregar_ok;

void jogo_iniciar(void) { n_iniciar++; }

void jogo_quadro(int quadro)
{
    n_quadro++;
    if (quadro % 300 != 299) return;
    int ok = n_iniciar == 1 && n_quadro == quadro + 1 && n_entrar >= 1 && ultima_sala >= 0;
    printf("PS1ENGINE:GANCHOSTEST %s iniciar=%d quadro=%d entrar=%d sair=%d sala=%d item=%d interagir=%d bater=%d golpe=%d morrer=%d salvar=%d carregar_ok=%d\n",
           ok ? "OK" : "FAIL", n_iniciar, n_quadro, n_entrar, n_sair, ultima_sala, n_item, n_interagir, n_bater, n_golpe, n_morrer,
           n_salvar, n_carregar_ok);
}

void jogo_entrar_sala(int sala) { n_entrar++; ultima_sala = sala; }
void jogo_sair_sala(int sala) { (void)sala; n_sair++; }
void jogo_pegar_item(int item, int quantidade) { (void)item; (void)quantidade; n_item++; }
int jogo_interagir(int alvo) { (void)alvo; n_interagir++; return 0; }
void jogo_bater(int alvo, int dano) { (void)alvo; (void)dano; n_bater++; }
int jogo_levar_golpe(int dano) { n_golpe++; return dano; }
void jogo_morrer(void) { n_morrer++; }

/* CP5b: 4 bytes no save ("CP5" e a contagem de quadros mod 256); o carregar confere a marca */
int jogo_salvar(unsigned char *dados, int maximo)
{
    if (maximo < 4) return 0;
    dados[0] = 'C'; dados[1] = 'P'; dados[2] = '5'; dados[3] = (unsigned char)n_quadro;
    n_salvar++;
    return 4;
}

void jogo_carregar(const unsigned char *dados, int tamanho)
{
    if (tamanho == 4 && dados[0] == 'C' && dados[1] == 'P' && dados[2] == '5') n_carregar_ok++;
}
