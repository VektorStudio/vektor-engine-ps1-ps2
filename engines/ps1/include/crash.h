#ifndef CRASH_H
#define CRASH_H

#include <stdint.h>

/*
 * C3 (27/10): a tela de erro. Se a CPU der erro (endereço ruim, barramento, instrução inválida, BREAK da divisão por
 * zero, estouro), o jogo mostra o lugar e a causa numa tela vermelha, em vez de congelar. Uma foto dela basta para
 * achar o erro. As interrupções e as chamadas ao sistema seguem para a BIOS como antes.
 */

/* Instala o desvio no vetor de exceção (0x80000080). Devolve 1 se instalou ou já estava, 0 se o vetor não tem o salto
 * da BIOS que se espera (aí não mexe em nada). */
int Crash_Install(void);

/* A tela de erro (chamada pelo desvio, com a pilha própria). Não volta. */
void Crash_Show(uint32_t epc, uint32_t cause, uint32_t badvaddr, uint32_t ra);

/* DB3 (21/11/2026): a asserção. No build de teste, a condição falsa abre a tela de erro com o arquivo, a linha e a
 * condição; no disco final (PS1_FINAL) some sem custo. */
void Crash_Afirma(const char *onde) __attribute__((noreturn));
/* DB7 (21/11/2026): os últimos acontecimentos (a troca de sala, o estado do jogo, o evento do roteiro) num anel de 6,
 * mostrados na tela de erro: o que aconteceu logo antes de travar. O texto é copiado (até 23 letras). */
void Crash_Registrar(const char *evento, int valor);
#define CRASH_STR2(x) #x
#define CRASH_STR(x) CRASH_STR2(x)
#ifdef PS1_FINAL
#define AFIRMA(c) ((void)0)
#else
#define AFIRMA(c) ((c) ? (void)0 : Crash_Afirma(__FILE__ ":" CRASH_STR(__LINE__) " " #c))
#endif

#endif
