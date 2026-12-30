/* F50 (04/12/2026): os enigmas de mostrador (o cofre) e de circuito (a grade de tubos). Só a lógica: o jogo desenha e
 * toca o som/vibração pelo evento que cada passo devolve. */
#ifndef ENIGMA_H
#define ENIGMA_H

#include <stdint.h>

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

/* o autoteste (ENIGMATEST, no emulador e no PC): a senha certa e uma errada; a grade resolvida e uma não. 1 = certo */
int Enigma_Teste(char *msg, int max);

/* F50-EXT: UI GS interativa para os 7 tipos de enigma + suporte a textura atlas TIM2 editavel */
enum {
    ENIGMA2_COFRE = 0,
    ENIGMA2_TUBOS = 1,
    ENIGMA2_SEQUENCIA = 2,
    ENIGMA2_DESLIZE = 3,
    ENIGMA2_GENIUS = 4,
    ENIGMA2_SENHA = 5,
    ENIGMA2_ANAGRAMA = 6
};

void Enigma2_Textura(int atlas);
int  Enigma2_Abrir(int tipo, const char *titulo, const char *dados, const char *dica, int atlas);
int  Enigma2_Ativo(void);
int  Enigma2_Resolvido(void);
void Enigma2_Passo(uint32_t botoes_novos);
int  Enigma2_Teste7(char *msg, int max);
#ifdef _EE
#include <packet.h>
qword_t *Enigma2_Desenhar(qword_t *q, int largura, int altura);
#endif

#endif
