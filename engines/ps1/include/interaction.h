/**
 * ==============================================================================
 * PS1 ENGINE - INTERAÇÕES: MENSAGENS, ITENS E PORTAS TRANCADAS
 * ==============================================================================
 * Cada sala tem áreas (rooms.json "interactions", gerado em world_rooms_data.c) onde o jogador aperta "Interagir"
 * (ACT_INTERAGIR, QUADRADO no mapa padrão): mensagem (até 3 linhas numa caixa embaixo da tela) ou item (pega o item;
 * a entidade da sala ligada a ele some). Portais podem pedir um item (porta trancada) e mostram a mensagem de trancada
 * a cada chegada sem ele. Enquanto a mensagem está aberta o jogo para (o jogador não anda, os inimigos esperam) e
 * "Interagir" fecha. Os itens do jogador são bits (1 a 16) e vão no save (GameSavePayload.flags).
 * ==============================================================================
 */
#ifndef INTERACTION_H
#define INTERACTION_H

#include <stdbool.h>
#include <stdint.h>
#include "world_rooms.h"
#include "characters.h"

/* Novo jogo: sem itens, sem mensagem aberta. */
void Interaction_NewGame(void);

/* Itens do jogador (bit i-1 = item i), para o save. */
uint32_t Interaction_Items(void);
void Interaction_SetItems(uint32_t items);
bool Interaction_Has(uint32_t item_id);

/* Abre uma mensagem (até 3 linhas) como a das interações: o jogo para até "Interagir" fechar (scripts). */
void Interaction_ShowMessage(const char *const *lines, uint32_t count);
/* EF59: a mensagem com 2 ou 3 opções ("> " na marcada); ChoiceMove(+1 desce, -1 sobe, com a volta); "Interagir" fecha e
 * TakeChoice devolve a escolha 1..n uma vez (0 = nenhuma) */
void Interaction_ShowChoice(const char *const *opcoes, uint32_t n);
/* EF59 (04/12/2026): o retrato das mensagens seguintes (o quadro de um atlas de sprites, em cima da caixa, à esquerda),
 * até mudar; atlas < 0 tira. Interaction_RetratoAtual: 1 com a caixa aberta e um retrato. */
void Interaction_Retrato(int atlas, uint32_t quadro);
int Interaction_RetratoAtual(int *atlas, uint32_t *quadro);
bool Interaction_ChoiceOpen(void);
void Interaction_ChoiceMove(int d);
uint32_t Interaction_TakeChoice(void);
/* Bloco 3: a fala de um NPC: a mensagem com a voz por fonema no timbre (VOZ_HOMEM...; voz.h) e a boca de quem fala
 * (NULL = ninguém mexe a boca). VOZ_SEM_VOZ = igual à ShowMessage. */
void Interaction_ShowMessageVoice(const char *const *lines, uint32_t count, uint8_t timbre, const CharModel *falante);
/* o timbre da mensagem aberta (VOZ_SEM_VOZ: sem voz ou nenhuma aberta) */
uint8_t Interaction_MessageVoice(void);
/* a fala: as letras novas tocam o fonema (chamado pelo Interaction_Render; os autotestes chamam direto) */
void Interaction_VoiceTick(void);
/* fecha a mensagem aberta (e solta a voz) */
void Interaction_CloseMessage(void);

/* Mensagem aberta (o jogo para enquanto ela está na tela). */
bool Interaction_MessageOpen(void);
/* Linha i da mensagem aberta (NULL se não há), para os autotestes. */
const char *Interaction_MessageLine(uint32_t i);

/* Velocidade do texto (Opções): quantas letras da mensagem aparecem ms milissegundos depois de ela abrir, e se ela
 * já está toda na tela. Com o texto aparecendo, o primeiro "Interagir" mostra tudo; o segundo fecha. */
uint32_t Interaction_MessageVisible(uint32_t ms);
bool Interaction_MessageComplete(void);

/* Alcance do "Interagir": o jogador (pés em x, z) a até 55 cm de fora da caixa ainda alcança (a colisão deixa ele
 * encostado na mesa, não dentro dela). */
#define INTERACT_REACH 563

/* Um quadro de jogo: pressed = "Interagir" apertado agora (borda); posição dos pés em unidades do mundo. Devolve true se
 * o aperto foi usado (fechou a mensagem, abriu uma, pegou um item): aí a porta não abre no mesmo aperto. */
bool Interaction_Update(const RoomDefinition *room, int32_t x, int32_t y, int32_t z, bool pressed);

/* O que o "Interagir" faria aqui ("EXAMINAR", "PEGAR"), para a dica na tela; NULL = nada (ou mensagem aberta). */
const char *Interaction_Prompt(const RoomDefinition *room, int32_t x, int32_t y, int32_t z);

/* G8: o esconderijo (interação do tipo 2, "esconder" no rooms.json) que o "Interagir" pediu agora, ou NULL (o pedido
 * é lido uma vez). O main entra e sai do esconderijo. */
const RoomInteraction *Interaction_TakeHide(void);
/* 07/11/2026: a travessia (kind 5) em que o jogador apertou "Interagir", ou NULL; é lida uma vez. O main faz o voo. */
const RoomInteraction *Interaction_TakeTravessia(void);
/* Portal (porta): o jogador apertou "Interagir" nela. Trancada sem o item: mostra a mensagem e devolve false. */
bool Interaction_PortalAllowed(const PortalDefinition *portal);
/* (sem uso desde que as portas abrem com o botão; fica para compatibilidade) */
void Interaction_LeftPortals(void);

/* Dica embaixo da tela: "<botão>: <verbo>" (ex.: "QUADRADO: PEGAR"), no estilo do uso "Dica" (fonts.json) ou na
 * fonte da BIOS (aí chame antes do FntFlush do quadro). */
void Interaction_RenderPrompt(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size,
                              const char *button, const char *verb);

/* Caixa e texto da mensagem (estilo do uso "Mensagem" ou a fonte da BIOS; chame antes do FntFlush do quadro). */
void Interaction_Render(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size);

#endif
