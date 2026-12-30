/**
 * O inventário do jogador com quantidades (item 48c): até INVENTORY_ITEMS itens (ids 1..32, os mesmos das interações),
 * cada um com a quantidade (munição, chaves, peças). O "pegar item" das interações soma 1; os scripts podem somar ou
 * tirar mais. Vai para o cartão no bloco "INVT" logo depois do bloco das opções (memcard.c), com o checksum próprio:
 * cada save grava as quantidades de agora. Sem malloc, sem float.
 */

#ifndef INVENTORY_H
#define INVENTORY_H

#include <stdbool.h>
#include <stdint.h>

#define INVENTORY_ITEMS 32
#define INVENTORY_MAX   9999u

void Inventory_Clear(void);
/* Soma n ao item (1..32), até INVENTORY_MAX. false = id fora de 1..32 ou n = 0. */
bool Inventory_Add(uint32_t item_id, uint32_t n);
/* Tira até n do item; devolve quanto tirou. */
uint32_t Inventory_Remove(uint32_t item_id, uint32_t n);
uint32_t Inventory_Count(uint32_t item_id);
/* As quantidades de todos (para o save) e de volta (do save). */
void Inventory_Get(uint16_t out[INVENTORY_ITEMS]);
void Inventory_Set(const uint16_t in[INVENTORY_ITEMS]);
/* Um save de antes das quantidades: cada item que o jogador tinha (bit i-1 de items) vale 1. */
void Inventory_FromBits(uint32_t items);

/* F49: as combinações (A + B = B + A) e o segredo da inspeção. A tabela é do jogo (os ganchos em C); a engine só guarda
 * o ponteiro. Combinar consome qa de A e qb de B e soma qres do resultado; devolve o resultado ou 0 (sem receita ou sem
 * as quantidades: nada muda). */
typedef struct {
    uint8_t a, qa, b, qb, res, qres;
} InventoryRecipe;
void Inventory_SetRecipes(const InventoryRecipe *tab, int n);
uint32_t Inventory_Combine(uint32_t a, uint32_t b);
/* O segredo: no item inspecionado, o ponto no giro (0..4095) só vale de frente, a até "folga" do giro do item. Com o item
 * na mão e o ponto de frente, o item vira o "novo" (1 sai, 1 entra); devolve o novo ou 0. */
typedef struct {
    uint8_t item, novo;
    int16_t giro, folga;
} InventorySecret;
uint32_t Inventory_Reveal(const InventorySecret *s, int giro_item);
/* o autoteste das duas (o COMBINATEST, no emulador e no PC): 1 = certo */
int Inventory_CombineTest(char *msg, int max);

#endif /* INVENTORY_H */
