/*
 * A versão do save (o porte do H4 do PS1, 08/11/2026). O save do jogo (ps2.salvar) é um texto do script; aqui ele ganha
 * um cabeçalho "PS2V<versão>\n" com a versão do jogo que o gravou, para o jogo novo saber que o save é de antes e
 * converter o que mudou. E o "lugar bom": a posição de um save de outra versão pode ter ficado dentro de uma parede ou
 * de um objeto que mudou de lugar; Save_LugarBom empurra o ponto para fora das caixas de colisão, pelo lado mais perto.
 * No Lua: ps2.salvar(texto [, versao]); ps2.carregar() -> texto, versao (0 = save sem versão, o de antes); ps2.lugar_bom(x, z)
 * -> x, z, mudou.
 */
#ifndef PS2_SAVEVER_H
#define PS2_SAVEVER_H

#include <stdint.h>
#include "jogador.h"

/* Monta o save com o cabeçalho em out (até max bytes); devolve o tamanho ou -1 se não cabe. */
int Save_Montar(char *out, int max, int versao, const char *texto, int n);
/* Lê o cabeçalho: devolve onde o texto começa e a versão em *versao (0 e 0 = um save sem cabeçalho, o de antes). */
int Save_Ler(const char *buf, int n, int *versao);
/* Tira (x, z) de dentro das caixas que barram o jogador (as que sobem acima de 0,3 m), com a folga raio, pelo lado
 * mais perto; até 8 passadas (uma caixa ao lado da outra). Devolve 1 se mudou, 0 se já estava num lugar bom. */
int Save_LugarBom(const Caixa *caixas, int n, float raio, float *x, float *z);
/* SAVEVERTEST: o cabeçalho volta com a versão e o texto, o save de antes lê como versão 0, o ponto dentro da parede
 * sai para o lado mais perto e o bom fica onde está. 1 = certo. */
int Save_Teste(char *msg, int max);

/* Item 10/15: auto-save de checkpoint com cooldown (protege o Memory Card contra gravacoes seguidas) e checksum FNV-1a. */
typedef struct {
    char sala[32];
    float x, y, z;
    float yaw;
    uint32_t flags;
    int quadro;
} SaveCheckpoint;

#define SAVE_CHECKPOINT_COOLDOWN_PADRAO 1800 /* 30 s a 60 Hz */

void Save_CheckpointReset(void);
void Save_CheckpointConfig(int cooldown_quadros);
int  Save_CheckpointPodeGravar(int quadro_atual);
int  Save_CheckpointGravar(const char *sala, float x, float y, float z, float yaw, uint32_t flags,
                           int quadro_atual, int forcar, char *out_buf, int out_max);
int  Save_CheckpointLer(const char *buf, int n, SaveCheckpoint *out);
int  Save_TesteCheckpoint(char *msg, int max);

#endif
