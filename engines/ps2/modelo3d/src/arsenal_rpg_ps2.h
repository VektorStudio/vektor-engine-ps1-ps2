/*
 * PS2 ENGINE - ARSENAL UNIVERSAL, COMBATE EXTRA, LOJA NPC & RPG POR TURNOS
 */
#ifndef PS2_ARSENAL_RPG_H
#define PS2_ARSENAL_RPG_H

#include <tamtypes.h>

#define ARS2_MAX 16
#define PROJ2_MAX 24
#define LOJA2_MAX 8

enum {
    ARS2_ESPADA = 0,
    ARS2_PISTOLA = 1,
    ARS2_RIFLE = 2,
    ARS2_LANCA = 3,
    ARS2_ARCO = 4
};

typedef struct {
    int   ativa, tipo, mun_item;
    char  nome[24];
    int   dano;
    float alcance;
    float recarga_s;
} ArmaPs2;

typedef struct {
    int   ativo, de_jogador, dano;
    float x, y, z, vx, vy, vz, vida;
} ProjetilPs2;

void Ars2_Limpar(void);
int  Ars2_Registrar(const char *nome, int tipo, int dano, float alcance, float recarga_s, int mun_item);
int  Ars2_Equipar(int id);
int  Ars2_Atual(void);
int  Ars2_Quantidade(void);

/* Combate extra: bloqueio, esquiva com i-frames, lock-on, projeteis e barra de chefe */
void Comb2_Bloquear(int ativo);
int  Comb2_Bloqueando(void);
int  Comb2_Esquivar(float dir_x, float dir_z);
int  Comb2_Invulneravel(void);
void Comb2_LockOn(int entidade_id);
int  Comb2_Alvo(void);
int  Comb2_Projetil(float x, float y, float z, float vx, float vy, float vz, int dano, int de_jogador);
void Comb2_ChefeHud(const char *nome, int hp, int hp_max, int fase);

/* Inventario visual, RPG (XP/Nivel/Ouro), Loja NPC & Batalha por turnos */
void Inv2_Abrir(int abrir);
int  Inv2_Aberto(void);
void Rpg2_Ouro(int delta);
int  Rpg2_LerOuro(void);
int  Rpg2_Xp(int xp);
int  Rpg2_Nivel(void);

void Loja2_Limpar(void);
int  Loja2_Item(const char *nome, int item_id, int preco);
void Loja2_Abrir(int abrir);
int  Loja2_Aberta(void);
int  Loja2_Comprar(int idx);

void Batalha2_Iniciar(const char *inimigo, int hp, int atk);
int  Batalha2_Ativa(void);
int  Batalha2_Venceu(void);

void ArsenalRpg2_Passo(float dt, u32 botoes_novos);
int  ArsenalRpg2_Teste(char *msg, int max);

#ifdef _EE
#include <packet.h>
qword_t *ArsenalRpg2_Desenhar(qword_t *q, int largura, int altura);
#endif

#endif
