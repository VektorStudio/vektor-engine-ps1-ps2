/* O agente do jogo (ver prds_agente.h). */
#include <stdio.h>
#include <string.h>

#include "prds_agente.h"

static PrdsEnviar s_enviar;
static void *s_ctx;
static PrdsRelogio s_relogio;
static float s_tiques_ms = 1.0f;
static uint32_t s_q, s_linhas_quadro, s_cortadas;
static uint32_t s_custo; /* em tiques do relógio */
/* o resumo dos quadros */
static uint32_t s_n;
static float s_soma_ms, s_pior_ms;
/* o último quadro em que cada entidade saiu (o id módulo PRDS_AG_ENT_MAX) */
static uint32_t s_ent_q[PRDS_AG_ENT_MAX];
static uint8_t s_ent_viu[PRDS_AG_ENT_MAX];

static uint32_t Agora(void) { return s_relogio ? s_relogio() : 0u; }

/* manda uma linha, dentro do limite do quadro (a crítica passa sempre) */
static int Mandar(const char *l, int critica)
{
    if (!s_enviar) return 0;
    if (!critica && s_linhas_quadro >= PRDS_AG_LINHAS_POR_QUADRO) {
        s_cortadas++;
        return 0;
    }
    s_linhas_quadro++;
    s_enviar(l, critica, s_ctx);
    return 1;
}

/* um nome sem espaço (o formato chave=valor) */
static const char *Nome(const char *s) { return s && *s && !strchr(s, ' ') ? s : "-"; }

void PrdsAg_Iniciar(PrdsEnviar enviar, void *ctx, PrdsRelogio relogio, uint32_t tiques_por_ms)
{
    s_enviar = enviar;
    s_ctx = ctx;
    s_relogio = relogio;
    s_tiques_ms = tiques_por_ms ? (float)tiques_por_ms : 1.0f;
    s_q = s_linhas_quadro = s_cortadas = s_custo = s_n = 0;
    s_soma_ms = s_pior_ms = 0.0f;
    memset(s_ent_viu, 0, sizeof s_ent_viu);
}

void PrdsAg_Quadro(uint32_t q, float ms)
{
    uint32_t t0 = Agora();
    s_q = q;
    s_linhas_quadro = 0;
    s_n++;
    s_soma_ms += ms;
    if (ms > s_pior_ms) s_pior_ms = ms;
    if (s_n >= PRDS_AG_RESUMO_A_CADA) {
        char l[200];
        float med = s_soma_ms / (float)s_n;
        snprintf(l, sizeof l, "PRDS:AG q=%u fps=%.1f ms_med=%.2f ms_pior=%.2f cortadas=%u custo_ms=%.3f", (unsigned)q,
                 (double)(med > 0.0f ? 1000.0f / med : 0.0f), (double)med, (double)s_pior_ms, (unsigned)s_cortadas,
                 (double)PrdsAg_CustoMs());
        Mandar(l, 0);
        s_n = 0;
        s_soma_ms = s_pior_ms = 0.0f;
    }
    s_custo += Agora() - t0;
}

void PrdsAg_Entidade(int id, const char *tipo, float x, float y, float z, const char *estado, const char *anim)
{
    uint32_t t0 = Agora();
    unsigned k = (unsigned)id % PRDS_AG_ENT_MAX;
    if (!s_ent_viu[k] || s_q - s_ent_q[k] >= PRDS_AG_ENT_A_CADA) {
        char l[200];
        snprintf(l, sizeof l, "PRDS:ENT q=%u id=%d tipo=%s x=%.2f y=%.2f z=%.2f ia=%s anim=%s", (unsigned)s_q, id, Nome(tipo),
                 (double)x, (double)y, (double)z, Nome(estado), Nome(anim));
        if (Mandar(l, 0)) { /* cortada: tenta de novo no próximo quadro */
            s_ent_viu[k] = 1;
            s_ent_q[k] = s_q;
        }
    }
    s_custo += Agora() - t0;
}

/* os eventos: uma linha cada, com o quadro */
#define EVENTO(...)                                            \
    do {                                                       \
        uint32_t t0_ = Agora();                                \
        char l_[200];                                          \
        snprintf(l_, sizeof l_, __VA_ARGS__);                  \
        Mandar(l_, 0);                                         \
        s_custo += Agora() - t0_;                              \
    } while (0)

void PrdsAg_Colisao(int a, int b, float x, float y, float z)
{
    EVENTO("PRDS:EVT q=%u tipo=colisao a=%d b=%d x=%.2f y=%.2f z=%.2f", (unsigned)s_q, a, b, (double)x, (double)y, (double)z);
}

void PrdsAg_Hitbox(int atacante, int alvo, float dano)
{
    EVENTO("PRDS:EVT q=%u tipo=hitbox de=%d em=%d dano=%.1f", (unsigned)s_q, atacante, alvo, (double)dano);
}

void PrdsAg_Audio(const char *evento, int canal)
{
    EVENTO("PRDS:EVT q=%u tipo=audio evento=%s canal=%d", (unsigned)s_q, Nome(evento), canal);
}

void PrdsAg_Recurso(const char *tipo, const char *nome, uint32_t bytes)
{
    EVENTO("PRDS:REC q=%u tipo=%s nome=%s bytes=%u", (unsigned)s_q, Nome(tipo), Nome(nome), (unsigned)bytes);
}

void PrdsAg_Memoria(uint32_t usado, uint32_t livre, uint32_t alocacoes)
{
    EVENTO("PRDS:MEMJ q=%u usado=%u livre=%u alocacoes=%u", (unsigned)s_q, (unsigned)usado, (unsigned)livre, (unsigned)alocacoes);
}

void PrdsAg_Desenho(uint32_t triangulos, uint32_t lotes, uint32_t texturas_kb)
{
    EVENTO("PRDS:DES q=%u triangulos=%u lotes=%u texturas_kb=%u", (unsigned)s_q, (unsigned)triangulos, (unsigned)lotes, (unsigned)texturas_kb);
}

void PrdsAg_Fisica(uint32_t corpos, uint32_t testes, float ms)
{
    EVENTO("PRDS:FIS q=%u corpos=%u testes=%u ms=%.2f", (unsigned)s_q, (unsigned)corpos, (unsigned)testes, (double)ms);
}

void PrdsAg_Excecao(uint32_t codigo, uint32_t pc, const char *texto)
{
    uint32_t t0 = Agora();
    char l[200];
    snprintf(l, sizeof l, "PRDS:EXC q=%u codigo=%u pc=%08X texto=%s", (unsigned)s_q, (unsigned)codigo, (unsigned)pc, Nome(texto));
    Mandar(l, 1);
    s_custo += Agora() - t0;
}

float PrdsAg_CustoMs(void) { return (float)s_custo / s_tiques_ms; }
uint32_t PrdsAg_Cortadas(void) { return s_cortadas; }
