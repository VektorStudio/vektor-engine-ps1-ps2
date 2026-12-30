/* CP5: os pontos onde a engine chama o código do jogo (os mesmos do codigo/ganchos.h que o Studio gera, API 1). */
#ifndef GANCHOS_JOGO_H
#define GANCHOS_JOGO_H

void jogo_iniciar(void);
void jogo_quadro(int quadro);
void jogo_entrar_sala(int sala);
void jogo_sair_sala(int sala);
void jogo_pegar_item(int item, int quantidade);
int jogo_interagir(int alvo);
void jogo_bater(int alvo, int dano);
int jogo_levar_golpe(int dano);
void jogo_morrer(void);
int jogo_salvar(unsigned char *dados, int maximo);
void jogo_carregar(const unsigned char *dados, int tamanho);

#endif
