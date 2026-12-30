#ifndef CADERNO_H
#define CADERNO_H
/*
 * G9 (27/10): o caderno do jogador, como nos survival horror: as salas por onde ele passou e as notas que ele leu (as
 * mensagens das interações "examinar" das salas, rooms.json). Jogando, um toque no SELECT (sem L1/L2/R1/R2) abre e
 * fecha; o jogo espera com ele aberto. 30/10: a página 1 é o mapa da sala (Caderno_DesenharMapa); a 2 lista as salas
 * visitadas; as outras, uma nota cada (esquerda/direita folheiam; X, círculo ou SELECT fecham). Vai no save (o bloco "CADR" do cartão): as salas em bits e as notas como
 * sala * 16 + a interação.
 */
#include <stdbool.h>
#include <stdint.h>
#include "world_rooms.h"

#define CADERNO_SALAS 64
#define CADERNO_NOTAS 24

typedef struct {
    uint32_t salas[CADERNO_SALAS / 32]; /* bit i = g_WorldRooms[i] visitada */
    uint16_t notas[CADERNO_NOTAS];      /* índice da sala * 16 + a interação, na ordem em que foram lidas */
    uint16_t notas_n;
    uint16_t pad;
} CadernoDados;

void Caderno_NovoJogo(void);
void Caderno_Sala(const RoomDefinition *room);
void Caderno_Nota(const RoomDefinition *room, uint32_t interacao);
const CadernoDados *Caderno_Dados(void);
bool Caderno_Carregar(const CadernoDados *d); /* recusa índices que não existem no jogo de agora */
uint32_t Caderno_SalasVistas(void);

/* a tela: abrir/fechar, o controle (bordas dos botões) e o desenho na fonte da BIOS */
bool Caderno_Aberto(void);
void Caderno_Abrir(bool on);
void Caderno_Botoes(uint16_t apertou); /* PAD_* apertados agora */
void Caderno_Desenhar(void);
uint32_t Caderno_Pagina(void);

/*
 * 30/10: o mapa da sala (a página 1 do caderno), só com primitivas lisas (nada de textura nem VRAM), do que a sala já
 * tem na RAM: o piso (os limites, a 1ª caixa da sala), as paredes e os móveis (as caixas de colisão; as dos itens já
 * pegos e as das entidades escondidas pelos scripts somem), as portas (verde; vermelha = trancada sem o item) e o
 * jogador (a seta pela direção; yaw em 4096 por volta). O norte do mapa é o +Z da sala. ot[0] fica na frente, ot[2]
 * atrás (a OT invertida). Devolve quantas primitivas pôs (0 = a sala sem limites nem caixas, ou o pool cheio).
 */
#define MAPA_X0 32
#define MAPA_Y0 36
#define MAPA_W  256
#define MAPA_H  164
uint32_t Caderno_DesenharMapa(uint32_t *ot, uint8_t *pool, uint32_t *offset, uint32_t pool_size, const RoomDefinition *room,
                              int32_t px, int32_t pz, int32_t yaw);
/* a última seta desenhada (para o autoteste): a ponta e o meio da base, na tela */
void Caderno_MapaSeta(int32_t *ponta_x, int32_t *ponta_y, int32_t *base_x, int32_t *base_y);

#endif
