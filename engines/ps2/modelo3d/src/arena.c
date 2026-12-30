#include "arena.h"

#include <string.h>

/* o cabeçalho de cada bloco: 16 bytes, para os dados ficarem alinhados a um qword */
typedef struct {
    unsigned int tam;     /* do bloco inteiro, com o cabeçalho (múltiplo de 16) */
    unsigned int tam_ant; /* do bloco de antes (0 = é o primeiro) */
    unsigned int livre;
    unsigned int _livre;
} Cab;

#define CAB ((unsigned int)sizeof(Cab))

static Cab *Prox(Arena *a, Cab *b)
{
    unsigned char *p = (unsigned char *)b + b->tam;
    return p < a->ini + a->tam ? (Cab *)p : 0;
}

static Cab *Ant(Cab *b) { return b->tam_ant ? (Cab *)((unsigned char *)b - b->tam_ant) : 0; }

void Arena_Iniciar(Arena *a, void *memoria, size_t tam)
{
    a->ini = (unsigned char *)memoria;
    a->tam = tam & ~(size_t)15;
    a->usado = a->pico = 0;
    a->dica = a->ini;
    Cab *b = (Cab *)a->ini;
    b->tam = (unsigned int)a->tam;
    b->tam_ant = 0;
    b->livre = 1;
}

/* corta o bloco em dois se sobrar espaço para outro bloco (o resto fica livre) */
static void Cortar(Arena *a, Cab *b, unsigned int precisa)
{
    if (b->tam < precisa + 2 * CAB) return;
    Cab *r = (Cab *)((unsigned char *)b + precisa);
    r->tam = b->tam - precisa;
    r->tam_ant = precisa;
    r->livre = 1;
    b->tam = precisa;
    Cab *n = Prox(a, r);
    if (n) n->tam_ant = r->tam;
}

static void *Arena_Alocar(Arena *a, size_t n)
{
    if (n == 0 || n > a->tam) return 0;
    unsigned int precisa = (unsigned int)((n + CAB + 15) & ~(size_t)15);
    /* o primeiro livre que serve, da dica até o fim e depois do começo até a dica */
    for (int volta = 0; volta < 2; volta++) {
        Cab *b = (Cab *)(volta ? a->ini : a->dica), *fim = volta ? (Cab *)a->dica : 0;
        for (; b && b != fim; b = Prox(a, b)) {
            if (!b->livre || b->tam < precisa) continue;
            Cortar(a, b, precisa);
            b->livre = 0;
            a->usado += b->tam;
            if (a->usado > a->pico) a->pico = a->usado;
            Cab *d = Prox(a, b);
            a->dica = d ? (unsigned char *)d : a->ini;
            return (unsigned char *)b + CAB;
        }
    }
    return 0;
}

static void Arena_Liberar(Arena *a, void *p)
{
    if (!p) return;
    Cab *b = (Cab *)((unsigned char *)p - CAB);
    b->livre = 1;
    a->usado -= b->tam;
    /* junta com o de depois e com o de antes, se estiverem livres */
    Cab *n = Prox(a, b);
    if (n && n->livre) {
        if (a->dica == (unsigned char *)n) a->dica = (unsigned char *)b;
        b->tam += n->tam;
    }
    Cab *ant = Ant(b);
    if (ant && ant->livre) {
        if (a->dica == (unsigned char *)b) a->dica = (unsigned char *)ant;
        ant->tam += b->tam;
        b = ant;
    }
    n = Prox(a, b);
    if (n) n->tam_ant = b->tam;
}

void *Arena_Realocar(Arena *a, void *p, size_t n)
{
    if (!p) return Arena_Alocar(a, n);
    if (n == 0) {
        Arena_Liberar(a, p);
        return 0;
    }
    Cab *b = (Cab *)((unsigned char *)p - CAB);
    unsigned int precisa = (unsigned int)((n + CAB + 15) & ~(size_t)15);
    if (precisa <= b->tam) { /* diminuir: corta no lugar */
        unsigned int antes = b->tam;
        Cortar(a, b, precisa);
        if (b->tam != antes) {
            a->usado -= antes - b->tam;
            Cab *r = Prox(a, b), *rn = r ? Prox(a, r) : 0;
            if (r && rn && rn->livre) { /* o resto junta com o livre de depois */
                if (a->dica == (unsigned char *)rn) a->dica = (unsigned char *)r;
                r->tam += rn->tam;
                Cab *d = Prox(a, r);
                if (d) d->tam_ant = r->tam;
            }
        }
        return p;
    }
    /* crescer no lugar, se o bloco de depois estiver livre e couber */
    Cab *nx = Prox(a, b);
    if (nx && nx->livre && b->tam + nx->tam >= precisa) {
        if (a->dica == (unsigned char *)nx) a->dica = a->ini;
        unsigned int antes = b->tam;
        b->tam += nx->tam;
        Cab *d = Prox(a, b);
        if (d) d->tam_ant = b->tam;
        Cortar(a, b, precisa);
        a->usado += b->tam - antes;
        if (a->usado > a->pico) a->pico = a->usado;
        return p;
    }
    void *q = Arena_Alocar(a, n);
    if (!q) return 0;
    memcpy(q, p, b->tam - CAB);
    Arena_Liberar(a, p);
    return q;
}
