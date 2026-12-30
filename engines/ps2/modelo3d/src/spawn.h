/*
 * Os spawns de entidades (item 41 da fila do documento mestre): o ponto onde os NPCs, os inimigos e os chefes aparecem
 * (as entidades do entidade.c), com a regra de quando e de quantos.
 *   - o gatilho: ao entrar na sala (no 1º quadro), pela proximidade do jogador (a distância dada) ou depois da onda
 *     anterior (o spawn "depois" acabou: criou todos e todos morreram);
 *   - o máximo ao mesmo tempo e o total (0 = sem fim, enquanto renascer);
 *   - o renascer: "sempre" (um morto volta depois da recarga, até o total) ou "uma vez" (com uma marca do marcas.c: quando
 *     o último morre a marca liga, e o spawn não cria mais nada, nem depois de salvar e carregar o jogo);
 *   - acima de SPAWN_AVISO entidades vivas, um aviso de custo no registro (o EE e a VU1 pagam por cada uma).
 * Os spawns são da sala: somem na troca, como as entidades. No Lua: ps2.spawn(tipo, x, y, z [, opções]) e
 * ps2.spawns_limpar().
 */
#ifndef PS2_SPAWN_H
#define PS2_SPAWN_H

#define SPAWN_MAX 32
#define SPAWN_ENT 8       /* entidades vivas de um spawn ao mesmo tempo */
#define SPAWN_AVISO 20

enum { SPAWN_ENTRAR, SPAWN_PERTO, SPAWN_ONDA };
enum { SPAWN_SEMPRE, SPAWN_UMA_VEZ };

typedef struct {
    int tipo;            /* ENT_NPC, ENT_MOB ou ENT_CHEFE */
    float x, y, z, yaw;
    int maximo;          /* ao mesmo tempo (1 a SPAWN_ENT) */
    int total;           /* quantos ao todo (0 = sem fim) */
    int gatilho;         /* SPAWN_ENTRAR, SPAWN_PERTO ou SPAWN_ONDA */
    float distancia;     /* SPAWN_PERTO: o jogador a até tantos metros */
    int depois;          /* SPAWN_ONDA: o spawn que tem de acabar antes */
    int renascer;        /* SPAWN_SEMPRE ou SPAWN_UMA_VEZ */
    int marca;           /* SPAWN_UMA_VEZ: a marca do mundo (1 a 32767) */
    int recarga;         /* SPAWN_SEMPRE: os quadros entre um morto e o próximo */
    int rw;              /* o modelo RenderWare (-1 = nenhum) */
    int ator;            /* o ator animado (ator.h, item 49f; -1 = nenhum) */
    /* a IA de cada entidade criada (07/11, o porte do perfil de IA do PS1); 0 = a de fábrica do tipo (entidade.c) */
    float visao, alcance, velocidade;
    int hp, ataque_recarga;
    int n_patrulha;      /* os pontos da patrulha (x, z de cada; 0 = nenhuma) */
    float patrulha[16];
} SpawnDef;

/* Um spawn com a regra dada. Devolve o número (0..SPAWN_MAX-1) ou -1 (cheio ou regra que não vale). */
int Spawn_Criar(const SpawnDef *d);
/* Apaga todos (a troca de sala; as entidades são do entidade.c, que também limpa). */
void Spawn_Limpar(void);
/* Um quadro: o jogador em j (x, y, z). Cria o que os gatilhos pedem, conta as mortes e liga as marcas. Devolve quantas
 * entidades este quadro criou. */
int Spawn_Quadro(const float *j);
/* Quantas entidades este spawn criou até agora e quantas estão vivas. */
int Spawn_Criados(int id);
int Spawn_Vivos(int id);
/* 1 = o spawn acabou (criou o total e todos morreram; ou a marca "uma vez" já estava ligada). */
int Spawn_Acabou(int id);
/* SPAWNTEST: o ao entrar, o pela proximidade, a onda depois da outra, o renascer "sempre" com a recarga e o "uma vez" pela
 * marca (que segue valendo depois de limpar e criar de novo). A marca usada volta como estava; as entidades e os spawns
 * ficam limpos (o teste roda antes do script do jogo). 1 = certo. */
int Spawn_Teste(char *msg, int max);

#endif
