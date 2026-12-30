/* F50 (04/12/2026) + Expansao Puzzle Engine (7 arquetipos jogaveis):
 * Cofre rotativo, Circuito/Tubos, Senha/Teclado, Sequencia de alavancas,
 * Quebra-cabeca deslizante 3x3, Luzes logicas (Lights Out) e Charada logica. */
#ifndef ENIGMA_H
#define ENIGMA_H

#include <stdbool.h>
#include <stdint.h>

enum {
    ENIGMA_COFRE      = 0,
    ENIGMA_TUBOS      = 1,
    ENIGMA_CODIGO     = 2,
    ENIGMA_SEQUENCIA  = 3,
    ENIGMA_DESLIZANTE = 4,
    ENIGMA_LUZES      = 5,
    ENIGMA_CHARADA    = 6,
    ENIGMA_TIPOS      = 7
};

/* O mostrador: "lados" números (0..lados-1); a senha são n números, o 1o girando para a direita (+1), o 2o para a
 * esquerda, alternando. Trocar o sentido entra o número em que parou; o último entra no Confirmar. */
typedef struct {
    const uint8_t *senha;
    int n, lados;
    int valor, passo, sentido; /* sentido: o do giro atual (0 = ainda não girou) */
} EnigmaDial;

enum { ENIGMA_NADA = 0, ENIGMA_CLIQUE = 1, ENIGMA_ACERTO = 2, ENIGMA_ABERTO = 3, ENIGMA_ERRO = -1 };

void Enigma_DialIniciar(EnigmaDial *d, const uint8_t *senha, int n, int lados);
/* um passo (+1 direita, -1 esquerda): ENIGMA_CLIQUE, ou ACERTO (vibração curta) / ERRO quando a troca de sentido entrou um
 * número */
int Enigma_DialGirar(EnigmaDial *d, int dir);
/* entra o último número: ENIGMA_ABERTO ou ENIGMA_ERRO (e volta ao começo) */
int Enigma_DialConfirmar(EnigmaDial *d);

/* A grade de tubos (até 8x8): cada casa tem as saídas em 4 bits (1 norte, 2 leste, 4 sul, 8 oeste); girar roda 90° no
 * sentido do relógio. Ligado = a busca em largura vai da casa de entrada à de saída pelas saídas que se encontram. */
#define ENIGMA_TUBOS_MAX 64
typedef struct {
    uint8_t w, h, entrada, saida;
    uint8_t casa[ENIGMA_TUBOS_MAX];
} EnigmaTubos;

void Enigma_TubosGirar(EnigmaTubos *t, int i);
int Enigma_TubosLigado(const EnigmaTubos *t);

/* ---- Sessao interativa de puzzle em jogo ---- */
void Enigma_Reset(void);
/* Define a textura TIM do CD (\ASSETS\TEXTURES\...) para o proximo puzzle aberto via Enigma_Abrir. */
void Enigma_DefinirTextura(const char *cd_path);
void Enigma_Abrir(uint8_t tipo, const char *titulo, const char *dados, const char *dica, uint8_t flag_ok, uint8_t item_ok);
bool Enigma_Ativo(void);
bool Enigma_ResolvidoUltimo(void);
/* Retorna evento de som pendente para o main.c tocar: ENIGMA_NADA, ENIGMA_CLIQUE, ENIGMA_ACERTO, ENIGMA_ABERTO, ENIGMA_ERRO */
int Enigma_TomarSom(void);
void Enigma_Passo(uint16_t botoes_novos, uint32_t vblanks);
void Enigma_Desenhar(uint32_t *ot, uint32_t ot_len, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size);
void Enigma_DesenharTexto(void);

/* o autoteste (ENIGMATEST, no emulador e no PC): valida todos os 7 tipos de puzzle. 1 = certo */
int Enigma_Teste(char *msg, int max);

#endif
