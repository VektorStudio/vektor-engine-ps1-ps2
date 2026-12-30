/*
 * O diário de testes no cartão de memória (diario.h). O bloco no cartão: o cabeçalho "SC" do save do jogo com o título
 * trocado para "DIARIO DE TESTE" (o ícone é o do jogo) e, depois dos 512 bytes, o DiarioDados.
 */

#include "diario.h"
#include "memcard.h"
#include "save_mc_data.h"
#include <stdarg.h>
#include <stdio.h>
#include <string.h>

#define ALIGN4 __attribute__((aligned(4)))

static DiarioDados s_d ALIGN4;
static uint8_t s_bloco[MEMCARD_BLOCK_SIZE] ALIGN4;
static uint32_t s_sala_atual = 0xFFFFFFFFu;
static uint32_t s_ultimo_lento;   /* o quadro do último "quadro lento" anotado (um por segundo, no máximo) */
static uint32_t s_ultimo_fora;    /* idem, o jogador fora da sala / caindo */
static bool s_estava_morto;
static int s_falha_cartao;        /* a última gravação que falhou (anotada na próxima que der certo) */
static char s_nome[24];

_Static_assert(sizeof(DiarioDados) + MEMCARD_HEADER_SIZE <= MEMCARD_BLOCK_SIZE, "o diario cabe em 1 bloco");

const char *Diario_Nome(void) {
    if (!s_nome[0]) {
        /* o código do save (BASLUS-00000) e "DIARIO" */
        size_t n = 0;
        for (; g_SaveMcFileName[n] && n < 12u; n++) s_nome[n] = g_SaveMcFileName[n];
        memcpy(s_nome + n, "DIARIO", 7);
    }
    return s_nome;
}

static uint32_t checksum(const DiarioDados *d) {
    const uint32_t *w = (const uint32_t *)d;
    uint32_t x = 0;
    for (uint32_t i = 0; i < sizeof(DiarioDados) / 4u; i++) {
        if (&w[i] != &d->checksum) x ^= w[i];
    }
    return x ^ 0x5A5A5A5Au;
}

void Diario_Limpar(void) {
    memset(&s_d, 0, sizeof(s_d));
    s_d.magic = DIARIO_MAGIC;
    s_d.versao = DIARIO_VERSAO;
    s_d.pilha_min = 0xFFFFu;
    s_sala_atual = 0xFFFFFFFFu;
    s_ultimo_lento = s_ultimo_fora = 0;
    s_estava_morto = false;
}

bool Diario_Ler(DiarioDados *out) {
    if (MemCard_ReadBlock(Diario_Nome(), s_bloco) != MEMCARD_STATUS_OK) return false;
    memcpy(out, s_bloco + MEMCARD_HEADER_SIZE, sizeof(DiarioDados));
    return out->magic == DIARIO_MAGIC && out->versao == DIARIO_VERSAO && out->checksum == checksum(out);
}

void Diario_Init(void) {
    if (!Diario_Ler(&s_d)) Diario_Limpar();
    s_sala_atual = 0xFFFFFFFFu;
    s_d.sessoes++;
    Diario_Evento(DIARIO_EV_SESSAO, 0, s_d.sessoes, 0);
}

void Diario_Evento(uint8_t tipo, uint32_t sala, int32_t a, int32_t b) {
    DiarioEvento *e = &s_d.eventos[s_d.eventos_total % DIARIO_EVENTOS];
    e->tipo = tipo;
    e->sala = (uint8_t)sala;
    e->extra = s_d.sessoes;
    e->quadro = s_d.quadros;
    e->a = a;
    e->b = b;
    s_d.eventos_total++;
    if (sala < DIARIO_SALAS && tipo != DIARIO_EV_SESSAO && tipo != DIARIO_EV_TEXTO) s_d.salas[sala].anomalias++;
}

static bool tem(const char *s, const char *p) {
    for (; *s; s++) {
        const char *a = s, *b = p;
        while (*a && *b && *a == *b) a++, b++;
        if (!*b) return true;
    }
    return false;
}

void Diario_Texto(const char *linha) {
    /* só o que é falha de verdade: o FAIL dos autotestes, o timeout do SDK, o ERRO e o "falhou" (o "falhas=0" das linhas
     * normais não entra) */
    if (!linha || !(tem(linha, " FAIL") || tem(linha, "timeout") || tem(linha, "ERRO") || tem(linha, "falhou"))) return;
    Diario_Linha(linha);
}

void Diario_Linha(const char *linha) {
    if (!linha) return;
    char *dest = s_d.linhas[s_d.linhas_total % DIARIO_LINHAS];
    size_t n = 0;
    for (; linha[n] && linha[n] != '\n' && n + 1 < DIARIO_LINHA_TAM; n++) dest[n] = linha[n];
    memset(dest + n, 0, DIARIO_LINHA_TAM - n);
    Diario_Evento(DIARIO_EV_TEXTO, s_sala_atual < DIARIO_SALAS ? s_sala_atual : 0, (int32_t)(s_d.linhas_total % DIARIO_LINHAS), 0);
    s_d.linhas_total++;
}

void Diario_Quadro(uint32_t quadro, uint32_t cpu_linhas, uint32_t orcamento, uint32_t sala, int32_t x, int32_t y, int32_t z,
                   const int16_t *limite_min, const int16_t *limite_max, bool morto, uint32_t pilha_livre) {
    (void)quadro;
    s_d.quadros++;
    s_d.orcamento = (uint16_t)orcamento;
    s_sala_atual = sala;
    DiarioSala *ds = sala < DIARIO_SALAS ? &s_d.salas[sala] : NULL;
    if (ds) {
        ds->quadros++;
        if (cpu_linhas > ds->pior_linhas) ds->pior_linhas = (uint16_t)cpu_linhas;
    }
    if (cpu_linhas > s_d.pior_linhas) {
        s_d.pior_linhas = (uint16_t)cpu_linhas;
        s_d.pior_sala = (uint16_t)sala;
    }
    if (cpu_linhas > orcamento) {
        if (ds) ds->acima++;
        if (!s_ultimo_lento || s_d.quadros - s_ultimo_lento >= 60u) { /* um por segundo, no máximo (0 = nunca) */
            s_ultimo_lento = s_d.quadros;
            Diario_Evento(DIARIO_EV_QUADRO_LENTO, sala, (int32_t)cpu_linhas, (int32_t)orcamento);
        }
    }
    if (pilha_livre < s_d.pilha_min) {
        bool primeira_vez_baixa = s_d.pilha_min >= 4096u && pilha_livre < 4096u;
        s_d.pilha_min = (uint16_t)(pilha_livre > 0xFFFFu ? 0xFFFFu : pilha_livre);
        if (primeira_vez_baixa) Diario_Evento(DIARIO_EV_PILHA, sala, (int32_t)pilha_livre, 0);
    }
    /* fora da sala: os pés além dos limites com 0,5 m de folga; caindo: 1 m abaixo do chão (Y para baixo) */
    if (limite_min && limite_max && (!s_ultimo_fora || s_d.quadros - s_ultimo_fora >= 60u)) {
        const int32_t folga = 512;
        if (x < limite_min[0] - folga || x > limite_max[0] + folga || z < limite_min[2] - folga || z > limite_max[2] + folga) {
            s_ultimo_fora = s_d.quadros;
            Diario_Evento(DIARIO_EV_FORA_DA_SALA, sala, x, z);
        } else if (y > limite_max[1] + 1024) {
            s_ultimo_fora = s_d.quadros;
            Diario_Evento(DIARIO_EV_CAIU, sala, y, 0);
        }
    }
    /* E2: o mapa de calor: a casa da sala onde estão os pés, +1 a cada DIARIO_CALOR_PASSO quadros nela */
    if (ds && limite_min && limite_max && (s_d.quadros % DIARIO_CALOR_PASSO) == 0u) {
        int32_t lx = limite_max[0] - limite_min[0], lz = limite_max[2] - limite_min[2];
        if (lx > 0 && lz > 0) {
            int32_t cx = (x - limite_min[0]) * DIARIO_CALOR / lx, cz = (z - limite_min[2]) * DIARIO_CALOR / lz;
            cx = cx < 0 ? 0 : (cx >= DIARIO_CALOR ? DIARIO_CALOR - 1 : cx);
            cz = cz < 0 ? 0 : (cz >= DIARIO_CALOR ? DIARIO_CALOR - 1 : cz);
            uint8_t *c = &s_d.calor[sala][cz * DIARIO_CALOR + cx];
            if (*c < 255u) (*c)++;
        }
    }
    if (morto && !s_estava_morto) Diario_Evento(DIARIO_EV_MORTE, sala, x, z); /* E2: onde morreu */
    s_estava_morto = morto;
}

void Diario_Troca(uint32_t de, uint32_t para, uint32_t vblanks) {
    if (para < DIARIO_SALAS) s_d.salas[para].visitas++;
    if (vblanks > 300u) Diario_Evento(DIARIO_EV_TROCA_LENTA, para, (int32_t)vblanks, (int32_t)de); /* mais de 5 s */
    s_sala_atual = para;
}

int Diario_Gravar(void) {
    if (s_falha_cartao) {
        Diario_Evento(DIARIO_EV_CARTAO, s_sala_atual < DIARIO_SALAS ? s_sala_atual : 0, s_falha_cartao, 0);
    }
    s_d.gravacoes++;
    s_d.checksum = checksum(&s_d);
    memcpy(s_bloco, g_SaveMcHeader, MEMCARD_HEADER_SIZE);
    /* o título (Shift-JIS, 64 bytes a partir do byte 4): "DIARIO DE TESTE" */
    static const char titulo[] = "DIARIO DE TESTE";
    memset(s_bloco + 4, 0, 64);
    for (uint32_t i = 0; titulo[i]; i++) {
        uint16_t c = titulo[i] == ' ' ? 0x8140u : (uint16_t)(0x8260u + (uint16_t)(titulo[i] - 'A'));
        s_bloco[4 + i * 2] = (uint8_t)(c >> 8);
        s_bloco[5 + i * 2] = (uint8_t)c;
    }
    memset(s_bloco + MEMCARD_HEADER_SIZE, 0, MEMCARD_BLOCK_SIZE - MEMCARD_HEADER_SIZE);
    memcpy(s_bloco + MEMCARD_HEADER_SIZE, &s_d, sizeof(s_d));
    int r = MemCard_WriteBlock(Diario_Nome(), s_bloco);
    s_falha_cartao = r == MEMCARD_STATUS_OK ? 0 : r;
    return r;
}

const DiarioDados *Diario_Dados(void) { return &s_d; }

#ifdef PS1_DIARIO
/*
 * O disco de teste liga o --wrap=printf: cada printf da engine passa por aqui, vai para o TTY como antes (o printf da BIOS,
 * o __real_printf) e as linhas com falha entram no diário.
 */
int __real_printf(const char *fmt, ...);

int __wrap_printf(const char *fmt, ...) {
    static char buf[1100];
    va_list ap;
    va_start(ap, fmt);
    int n = vsnprintf(buf, sizeof(buf), fmt, ap);
    va_end(ap);
    __real_printf("%s", buf);
    Diario_Texto(buf);
    return n;
}
#endif
