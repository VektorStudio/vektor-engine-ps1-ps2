/*
 * A música de combate automática (item 50g). A sala diz qual faixa é a de combate (ps2.musica_combate("luta") no
 * entrar_sala); a cada quadro o jogo conta os inimigos que perseguem o jogador (Ent_Perseguindo: perseguir, atacar ou
 * atordoado). Quando o 1º começa, a faixa de combate entra com o fade; quando nenhum persegue por "espera" quadros
 * seguidos, a faixa de antes volta com o fade (do começo dela). A espera evita a música ir e voltar quando o inimigo
 * perde o jogador de vista por um instante.
 * Se o script trocar a música no meio do combate (ps2.musica, o chefe), o script manda: a engine não devolve a faixa de
 * antes. A troca de sala desliga (MusCombate_Desligar): o entrar_sala da sala nova liga de novo, se quiser.
 */
#ifndef PS2_MUSICA_COMBATE_H
#define PS2_MUSICA_COMBATE_H

/* A faixa de combate (o número da faixa; -1 desliga) e os tempos, em quadros de 1/60 s: o fade de entrada, o de saída e
 * a espera sem ninguém perseguindo antes de voltar. 1 = certo; 0 = a faixa não existe. */
int MusCombate_Definir(int faixa, int fade_entrar, int fade_sair, int espera);
/* Desliga: se o combate estava tocando, a faixa de antes volta com o fade de saída. */
void MusCombate_Desligar(void);
/* Um quadro: perseguindo = quantos inimigos perseguem o jogador agora. */
void MusCombate_Quadro(int perseguindo);
/* 1 enquanto a música de combate toca por causa dos inimigos. */
int MusCombate_EmCombate(void);
/* A faixa de combate da sala (-1 = desligada) e a que volta no fim (-1 = nenhuma: a música para). */
int MusCombate_Faixa(void);
int MusCombate_Anterior(void);
/* Quantas vezes entrou e saiu do combate desde o Definir (para o teste e o registro). */
void MusCombate_Contagem(int *entradas, int *saidas);

#endif
