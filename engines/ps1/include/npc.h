/**
 * ==============================================================================
 * PS1 ENGINE - OS NPCs DA SALA (Bloco 3, 29/10)
 * ==============================================================================
 * O personagem Neutro marcado como NPC no Studio (o perfil: a caixa onde anda, o timbre e a fala) vem em
 * world_rooms_data.c (RoomDefinition.npcs). Ao entrar na sala, até NPC_MAX deles aparecem: o parado fica no lugar
 * com o clipe "parado" em laço; o da caixa anda devagar (NPC_PASSO por segundo, o clipe "andar") até um ponto sorteado
 * dentro dela, espera de 2 a 5 s e sorteia outro. A menos de NPC_OLHA_DIST do jogador, a cabeça vira para ele (até
 * NPC_OLHA_MAX para cada lado, aos poucos: a mesma postura da cabeça da mira, Character_SetAimPose). Com "Interagir"
 * a menos de NPC_FALA_DIST e de frente, o NPC vira para o jogador e fala: a mensagem com a voz por fonema no timbre dele
 * e a boca mexendo (voz.h).
 * 02/11 (o Arthur do Hollow Creek): pad[0] e pad[1] do RoomNpc são a flag do roteiro que mostra o NPC e a que tira (0 =
 * nenhuma; com ele fora: não anda, não fala, não bate e não é desenhado) e o bit 7 do timbre (NPC_SEGUIR) faz o NPC
 * acompanhar o jogador: com ele a mais de NPC_SEGUE_LONGE, anda (pela grade de navegação da sala, batendo nas caixas
 * pelo Collision_Resolve, no chão da sala) até NPC_SEGUE_PERTO; a mais de NPC_SEGUE_CORRE aperta o passo; ao entrar na
 * sala, aparece a 1 m do jogador, do lado do lugar dele na cena.
 * Custo: o desenho de cada NPC é o de um personagem; a conta de andar e olhar é de poucas multiplicações.
 * ==============================================================================
 */
#ifndef NPC_H
#define NPC_H

#include <stdbool.h>
#include <stdint.h>
#include "characters.h"
#include "world_rooms.h"

#define NPC_MAX 4
#define NPC_OLHA_DIST 2560  /* 2,5 m */
#define NPC_FALA_DIST 1434  /* 1,4 m */
#define NPC_OLHA_MAX 796    /* 70 graus (4096 por volta) */
#define NPC_PASSO 512       /* 0,5 m por segundo */
#define NPC_RAIO 300        /* DT-439: o raio do corpo do NPC sem o hit_radius no perfil (30 cm) */
#define NPC_SEGUIR 0x80     /* 02/11: no timbre, o NPC acompanha o jogador */
#define NPC_SEGUE_LONGE 2458 /* 2,4 m: o jogador mais longe que isso, o NPC vai atrás */
#define NPC_SEGUE_PERTO 1638 /* 1,6 m: chegou, para */
#define NPC_SEGUE_CORRE 4096 /* 4 m: aperta o passo */
#define NPC_SEGUE_PASSO 1434 /* 1,4 m/s (o andar do jogador) */
#define NPC_SEGUE_PASSO_LONGE 2458 /* 2,4 m/s */

typedef struct {
    const RoomNpc *def;
    CharInstance anim;
    int32_t x, y, z;
    int32_t fx, fz;         /* para onde olha o corpo (Q12) */
    int32_t tx, tz;         /* o ponto para onde anda */
    int32_t olhar;          /* o giro da cabeça agora (4096 por volta; + para a direita) */
    uint16_t espera;        /* quadros parado até sortear o próximo ponto */
    int16_t clip_parado, clip_andar;
    uint8_t andando;
    uint8_t fora;           /* 02/11: fora pela flag do roteiro */
    uint8_t longe;          /* P28: longe do jogador (Combat_Longe): parado e sem desenho; o que acompanha nunca */
} Npc;

/* Os NPCs da sala (chame a cada quadro: ao mudar de sala, eles aparecem de novo nos lugares). */
void Npc_Update(const RoomDefinition *room, int32_t px, int32_t pz, uint32_t vblanks, uint32_t hz);
/* DT-439 (30/10): o NPC é sólido: o jogador (no ponto *px, *pz, com o raio r) que entrou no raio do corpo de um NPC
 * (o hit_radius do perfil, ou NPC_RAIO) sai para fora dele, na direção de onde veio. 1 = empurrou. */
int Npc_PushOut(int32_t *px, int32_t *pz, int32_t r);
/* Começa os NPCs de uma lista (a sala ou o autoteste). */
void Npc_Spawn(const RoomNpc *defs, uint32_t count);
/* "Interagir": o NPC perto e na frente do jogador (px, pz olhando para pfx, pfz em Q12) fala. true = falou. */
bool Npc_TryTalk(int32_t px, int32_t pz, int32_t pfx, int32_t pfz);
uint32_t Npc_Draw(uint32_t *ot, uint32_t ot_length, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size);
uint32_t Npc_Count(void);
/* esquece a sala (o próximo Npc_Update com uma sala começa os NPCs dela; os autotestes usam a lista deles sem sala) */
void Npc_Reset(void);
const Npc *Npc_Get(uint32_t i);

#endif
