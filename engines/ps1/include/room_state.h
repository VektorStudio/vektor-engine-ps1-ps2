/*
 * O ESTADO DAS SALAS QUE O SCRIPT MUDA (22/10): as entidades escondidas (o desenho e a colisão delas somem), o giro de
 * cada entidade em volta do eixo de pé (aos poucos, em quadros) e as luzes pontuais apagadas. Os comandos esconder,
 * mostrar, girar, apagar_luz e acender_luz do eventos.ps1s (script_vm.c) chegam aqui; o room_render.c e o collision.c
 * perguntam. Vale a partida inteira, mesmo trocando de sala (não vai no save: para lembrar depois de carregar, o script
 * liga uma flag e refaz no "quando entrar_sala").
 */
#ifndef ROOM_STATE_H
#define ROOM_STATE_H

#include <stdint.h>
#include "world_rooms.h"

#define ROOM_STATE_ROOMS 16  /* salas com alguma mudança ao mesmo tempo */
#define ROOM_STATE_SPINS 8   /* giros andando ao mesmo tempo */

/* o jogo novo (e o carregar): nada escondido, nada girado, todas as luzes acesas */
void RoomState_Reset(void);

/* a entidade da sala com este número do nome (o FNV-1a do nome no Viewport; ScriptCompiler.NomeHash) ou -1 */
int RoomState_FindEntity(const RoomDefinition *room, uint32_t name_hash);

/* a sala pelo número (0 = a sala onde o jogador está) ou NULL */
const RoomDefinition *RoomState_Room(uint32_t room_id);

void RoomState_SetHidden(uint32_t room_id, uint32_t entity, int hidden);
int RoomState_Hidden(uint32_t room_id, uint32_t entity);

/* gira a entidade mais "degrees" graus em "frames" quadros de vídeo (o giro de agora continua de onde está) */
void RoomState_Spin(uint32_t room_id, uint32_t entity, int32_t degrees, uint32_t frames);
/* o giro de agora em volta do eixo de pé (4096 = uma volta) */
int32_t RoomState_Angle(uint32_t room_id, uint32_t entity);

/* a luz pontual index (0..3) da sala: acesa ou apagada; na sala ativa, a luz pronta do cenário é refeita na hora */
void RoomState_SetLight(uint32_t room_id, uint32_t index, int on);
/* os bits das luzes pontuais apagadas da sala */
uint8_t RoomState_LightsOff(uint32_t room_id);

/* anda os giros (vblanks = quadros de vídeo desde a última vez) */
void RoomState_Update(uint32_t vblanks);

/* quantos giros ainda andam (o autoteste espera chegar a 0) */
uint32_t RoomState_Spinning(void);

/*
 * CP1 (03/12/2026): os parâmetros do jogo (o cd/PARAM.BIN que o Studio gera do parametros.json; o formato está no
 * ParametrosDoJogo.cs: "PRM1", a versão, os ids, o global e cada sala já resolvidos, os nomes das salas = o id).
 * Param_Bloco lê um bloco (falso se não for um PARAM.BIN: os padrões ficam); Param_Carregar lê o do disco no boot (sem o
 * arquivo, os padrões); Param_Sala escolhe a tabela da sala (sem tabela, a global); Param_Valor dá o valor do id na
 * sala escolhida, ou o padrão do chamador quando o bloco não tem o id. Os ids são os do ParametrosDoJogo.Ps1.
 */
#define PARAM_MAX 8
#define PARAM_SALAS_MAX 64
int Param_Bloco(const uint8_t *b, uint32_t n);
void Param_Carregar(void);
void Param_Sala(uint32_t room_id);
int32_t Param_Valor(uint16_t id, int32_t padrao);
/* quantos parâmetros e salas o bloco carregado tem (0 e 0 = sem bloco) */
void Param_Contagem(uint32_t *parametros, uint32_t *salas);

#endif
