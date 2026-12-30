/*
 * O CLIMA (item 61a): chuva, neve e folhas em volta da câmera.
 *
 * Um pool fixo de WEATHER_MAX partículas vive numa caixa de 4 m de lado que "dá a volta" (a caixa toroidal): cada
 * partícula guarda a posição no mundo só pelos 12 bits de baixo (& 4095) e é desenhada no representante mais perto do
 * centro da caixa, 2 m à frente da câmera. A câmera anda e as partículas continuam em volta dela, sem nascer de novo nem sumir na borda.
 *   - chuva: a gota é uma linha do topo (escuro) ao pé (claro), somada à tela (a mistura B + F da GPU), do tamanho do
 *     caminho dela em 2 quadros; abaixo do chão (y = 0, Y para baixo) vira o respingo, um traço curto no chão;
 *   - neve: um ponto branco (2x2 perto, 1x1 longe) caindo devagar e balançando de lado (seno pela fase);
 *   - folhas: um triângulo pequeno marrom ou laranja, girando, balançando mais que a neve.
 * O vento (da sala ou do script) soma a todas. A sala dá o tipo, as partículas e o vento (rooms.json "clima"); o
 * script troca na hora (clima chuva 80).
 */
#ifndef PS1_WEATHER_H
#define PS1_WEATHER_H

#include <stdint.h>
#include <psxgte.h>
#include "world_rooms.h"

#define WEATHER_MAX 96
#define WEATHER_NONE 0
#define WEATHER_RAIN 1
#define WEATHER_SNOW 2
#define WEATHER_LEAVES 3

/* o clima da sala (na entrada dela) */
void Weather_SetRoom(const RoomDefinition *room);
/* o clima agora: tipo, quantas partículas (até WEATHER_MAX) e o vento em unidades por quadro Q4 */
void Weather_Set(uint8_t kind, uint32_t count, int16_t wind_x, int16_t wind_z);
/* o comando do script: intensidade 0..100 (255 = a da sala, ou 60 sem ela) */
void Weather_Script(uint8_t kind, uint8_t intensity);
uint8_t Weather_Kind(void);
/* N1: a força do clarão do relâmpago agora (0 = nenhum, até 255): o céu clareia junto */
uint32_t Weather_BoltGlow(void);
uint32_t Weather_Count(void);
/* anda o tempo (vblanks quadros de vídeo) e desenha pela vista; devolve quantas primitivas saíram */
uint32_t Weather_Draw(const MATRIX *view, uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *offset, uint32_t pool_size,
                      uint32_t vblanks);
/*
 * O raio (item 61b): o clarão da tela (o do screen_fx), o raio desenhado (uma linha quebrada do alto da tela até o
 * horizonte, com um galho), a cor da neblina da GTE piscando junto e o trovão depois do atraso do som: a 343 m/s, a 60
 * quadros por segundo, (metros x 716) >> 12 quadros (0,175 por metro). O trovão é o som "trovao" do banco, se o projeto
 * tem um (o Studio faz um no sintetizador). metros: 0 a 3000; força: 1 a 255.
 */
void Weather_Bolt(uint32_t meters, uint8_t strength);
/* os quadros de atraso do trovão para a distância (a conta acima) */
uint32_t Weather_ThunderDelay(uint32_t meters);
/* WEATHERTEST: a caixa toroidal, o vento, o respingo e o custo do pool cheio de cada tipo; BOLTTEST: o raio */
void Weather_SelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size);
void Weather_BoltSelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size);
/*
 * As poças (item 61e): os retângulos do chão da sala (rooms.json "pocas") desenhados por cima do chão, somados: o
 * brilho do céu, as ondas das gotas quando chove (3 anéis por poça que abrem e somem) e, no raio, o clarão e o raio
 * espelhado dentro da poça. O cenário não é desenhado de novo (custaria a sala outra vez). O Weather_Draw desenha.
 * PUDDLETEST: a poça na tela, as ondas, o clarão, o raio espelhado e o custo.
 */
void Weather_PuddleSelfTest(uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t pool_size);

#endif
