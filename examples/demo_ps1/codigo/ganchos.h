/* AUTO-GERADO pela engine (GanchosDoJogo): os pontos onde a engine chama o código do jogo. Não edite: a
 * atualização da engine refaz este arquivo; o código do jogo fica nos outros arquivos desta pasta. */
#ifndef JOGO_GANCHOS_H
#define JOGO_GANCHOS_H

#define JOGO_API_VERSAO 1

/* uma vez, depois que a engine sobe (API 1) */
void jogo_iniciar(void);
/* a cada quadro, antes do desenho (API 1) */
void jogo_quadro(int quadro);
/* a sala acabou de carregar (API 1) */
void jogo_entrar_sala(int sala);
/* antes de trocar de sala (API 1) */
void jogo_sair_sala(int sala);
/* o jogador pegou um item (API 1) */
void jogo_pegar_item(int item, int quantidade);
/* o jogador apertou ação em algo (1 = o jogo tratou) (API 1) */
int jogo_interagir(int alvo);
/* o jogador acertou um inimigo (API 1) */
void jogo_bater(int alvo, int dano);
/* o jogador vai levar dano (devolve o dano que vale) (API 1) */
int jogo_levar_golpe(int dano);
/* a vida do jogador chegou a 0 (API 1) */
void jogo_morrer(void);
/* devolve quantos bytes do jogo vão no save (API 1) */
int jogo_salvar(unsigned char *dados, int maximo);
/* os bytes do jogo voltando do save (API 1) */
void jogo_carregar(const unsigned char *dados, int tamanho);

#endif
