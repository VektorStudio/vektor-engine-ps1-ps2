#include "vigia.h"

#include "crash.h"

#include <kernel.h>
#include <stdio.h>
#include <string.h>

static volatile u32 s_conta;
static volatile int s_pausada;
static volatile const char *s_etapa = "(antes da 1a etapa)";
static u32 s_limite = VIGIA_LIMITE_VSYNCS;
static int s_ligada;
static char s_motivo[96];

/* Copia src para o fim de o (sem snprintf: roda dentro do tratador). Devolve a nova posição. */
static int Juntar(char *o, int p, int max, const char *src)
{
    while (*src && p < max - 1) o[p++] = *src++;
    o[p] = 0;
    return p;
}

static void MontarMotivo(u32 vsyncs)
{
    char num[12];
    int n = 0;
    u32 s = vsyncs / 60u;
    char tmp[12];
    do {
        tmp[n++] = (char)('0' + s % 10u);
        s /= 10u;
    } while (s && n < 11);
    for (int k = 0; k < n; k++) num[k] = tmp[n - 1 - k];
    num[n] = 0;
    int p = Juntar(s_motivo, 0, (int)sizeof s_motivo, "trava: sem quadro ha ");
    p = Juntar(s_motivo, p, (int)sizeof s_motivo, num);
    p = Juntar(s_motivo, p, (int)sizeof s_motivo, " s na etapa ");
    Juntar(s_motivo, p, (int)sizeof s_motivo, (const char *)s_etapa);
}

/* Um VSync: 1 = estourou o limite (o motivo já montado). */
static int Passo(void)
{
    if (s_pausada) return 0;
    if (++s_conta < s_limite) return 0;
    MontarMotivo(s_conta);
    return 1;
}

static s32 Vblank(s32 causa)
{
    (void)causa;
    if (s_ligada && Passo()) Crash_Panico(s_motivo);
    ExitHandler();
    return 0;
}

int Vigia_Iniciar(u32 limite_vsyncs)
{
    if (s_ligada) return 1;
    s_limite = limite_vsyncs ? limite_vsyncs : VIGIA_LIMITE_VSYNCS;
    s_conta = 0;
    if (AddIntcHandler(INTC_VBLANK_S, Vblank, -1) < 0) return 0;
    EnableIntc(INTC_VBLANK_S);
    s_ligada = 1;
    return 1;
}

void Vigia_Etapa(const char *nome)
{
    s_etapa = nome;
    s_conta = 0;
}

void Vigia_Bater(void) { s_conta = 0; }

void Vigia_Pausar(int pausa)
{
    s_conta = 0;
    s_pausada = pausa;
}

int Vigia_Teste(char *msg, int max)
{
    int ligada = s_ligada;
    s_ligada = 0; /* o tratador de verdade não conta durante o teste */
    u32 limite = s_limite;
    s_limite = 600u;
    Vigia_Etapa("teste");
    int cedo = 0;
    for (int i = 0; i < 599; i++) cedo += Passo();
    int estourou = Passo(); /* o 600º VSync */
    int texto_ok = strcmp(s_motivo, "trava: sem quadro ha 10 s na etapa teste") == 0;
    Vigia_Bater();
    int depois_bater = 0;
    for (int i = 0; i < 599; i++) depois_bater += Passo();
    Vigia_Pausar(1);
    int pausada = 0;
    for (int i = 0; i < 2000; i++) pausada += Passo();
    Vigia_Pausar(0);
    s_limite = limite;
    s_ligada = ligada;
    Vigia_Etapa("(antes da 1a etapa)");
    int ok = cedo == 0 && estourou == 1 && texto_ok && depois_bater == 0 && pausada == 0;
    snprintf(msg, (size_t)max, "599 VSyncs sem estouro (%d); o 600o estoura (%d): \"%s\"; depois da batida 599 sem estouro (%d); pausada 2000 (%d)",
             cedo, estourou, s_motivo, depois_bater, pausada);
    return ok;
}

/* ------------------------------------------------------------------ F53: a conferência do código */

extern char _ftext[], _etext[]; /* o começo e o fim do .text (linkfile) */

typedef struct {
    const u32 *ini;
    int palavras, pos, tem_ref;
    u32 soma, ref;
} SomaCodigo;

/* soma (girando 1 bit e somando: um byte trocado de lugar também muda) até `passo` palavras; no fim da volta compara com
 * a primeira volta. 1 = esta volta deu outra soma */
static int SomaPasso(SomaCodigo *s, int passo)
{
    int fim = s->pos + passo < s->palavras ? s->pos + passo : s->palavras;
    u32 v = s->soma;
    for (int k = s->pos; k < fim; k++) v = ((v << 1) | (v >> 31)) + s->ini[k];
    s->soma = v;
    s->pos = fim;
    if (fim < s->palavras) return 0;
    int mudou = s->tem_ref && v != s->ref;
    if (!s->tem_ref) s->ref = v, s->tem_ref = 1;
    s->soma = 0;
    s->pos = 0;
    return mudou;
}

static SomaCodigo s_codigo;

int Vigia_Codigo(int palavras)
{
    if (!s_codigo.ini) {
        s_codigo.ini = (const u32 *)_ftext;
        s_codigo.palavras = (int)((_etext - _ftext) / 4);
    }
    return SomaPasso(&s_codigo, palavras);
}

int Vigia_TesteCodigo(char *msg, int max)
{
    static u32 buf[1000];
    for (int k = 0; k < 1000; k++) buf[k] = (u32)k * 2654435761u;
    SomaCodigo s = { buf, 1000, 0, 0, 0, 0 };
    int mudou_limpo = 0, voltas = 0, n = 0;
    while (voltas < 2 && n++ < 100) { /* 2 voltas inteiras (a 1a guarda a soma) sem mudança */
        mudou_limpo += SomaPasso(&s, 128);
        voltas += s.pos == 0;
    }
    ((unsigned char *)buf)[1234] ^= 0x10; /* um byte estragado no meio */
    int achou = 0;
    n = 0;
    do achou |= SomaPasso(&s, 128);
    while (s.pos != 0 && n++ < 100);
    ((unsigned char *)buf)[1234] ^= 0x10;
    int volta_limpa = 0;
    n = 0;
    do volta_limpa |= SomaPasso(&s, 128);
    while (s.pos != 0 && n++ < 100);
    int cod = (int)((_etext - _ftext) / 1024);
    snprintf(msg, (size_t)max, "2 voltas limpas %s; o byte estragado %s; consertado, a volta %s; o .text tem %d KB (%d quadros a 1024 palavras)",
             mudou_limpo ? "MUDARAM" : "sem mudanca", achou ? "achado" : "NAO achado", volta_limpa ? "AINDA muda" : "volta igual", cod, cod / 4 + 1);
    return !mudou_limpo && achou && !volta_limpa && cod > 0;
}
