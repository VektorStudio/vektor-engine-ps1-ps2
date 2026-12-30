/* CP5 (04/12/2026): os ganchos do código do jogo (a pasta codigo/ do projeto, API em GanchosDoJogo.cs). Cada um é
 * "fraco": o jogo que define o seu (os .c da pasta codigo/, que o Makefile junta) vence no link; o que não define fica com este,
 * que não muda nada. A engine chama cada um no seu ponto (main.c, interaction.c, game_combat.c; o salvar e o carregar no
 * memcard.c, bloco "JOGO"). Entra pelo #include no fim do main.c, não por um .o próprio. */
#include "ganchos_jogo.h"

#define FRACO __attribute__((weak))

FRACO void jogo_iniciar(void) {}
FRACO void jogo_quadro(int quadro) { (void)quadro; }
FRACO void jogo_entrar_sala(int sala) { (void)sala; }
FRACO void jogo_sair_sala(int sala) { (void)sala; }
FRACO void jogo_pegar_item(int item, int quantidade) { (void)item; (void)quantidade; }
FRACO int jogo_interagir(int alvo) { (void)alvo; return 0; }
FRACO void jogo_bater(int alvo, int dano) { (void)alvo; (void)dano; }
FRACO int jogo_levar_golpe(int dano) { return dano; }
FRACO void jogo_morrer(void) {}
FRACO int jogo_salvar(unsigned char *dados, int maximo) { (void)dados; (void)maximo; return 0; }
FRACO void jogo_carregar(const unsigned char *dados, int tamanho) { (void)dados; (void)tamanho; }
