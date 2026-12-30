/**
 * O diário de testes no cartão de memória (25/10, pedido do usuário): no console de verdade não há TTY, então o disco de
 * teste anota o que der errado e grava num arquivo próprio do cartão da porta 1 ("<código do save>DIARIO", 1 bloco), que
 * o usuário traz para o PC (o cartão via SD) e o leitor tools/diario_cartao.py transforma num relatório.
 *
 * O que entra:
 *   - os eventos (tipo, sala, quadro e dois números): o quadro acima do orçamento, o jogador fora da sala ou caindo pelo
 *     chão, a pilha quase cheia, a troca de sala demorada, a morte, o final, o início de cada sessão;
 *   - as linhas do TTY com FAIL, timeout, ERRO ou "falhou" (o printf passa pelo diário: o --wrap=printf do disco de teste);
 *   - por sala: as visitas, os quadros, o pior quadro e quantos passaram do orçamento.
 * O arquivo continua de uma sessão para a outra (o boot lê o que já havia); os eventos e as linhas são anéis.
 *
 * Os ganchos do laço do jogo só existem com PS1_DIARIO (make DIARIO=1: o disco de teste); as funções existem sempre
 * (o DIARIOTEST do gate grava e relê). A gravação é feita na troca de sala, com a tela preta (o cartão trava ~1 s).
 */

#ifndef DIARIO_H
#define DIARIO_H

#include <stdbool.h>
#include <stdint.h>

#define DIARIO_MAGIC        0x52414944u /* "DIAR" */
#define DIARIO_VERSAO       2u  /* 2 (27/10, E2): o mapa de calor de cada sala e o lugar das mortes */
#define DIARIO_SALAS        16
#define DIARIO_CALOR        8   /* o mapa de calor: a sala dividida em 8 x 8 casas */
#define DIARIO_CALOR_PASSO  30u /* +1 na casa a cada 30 quadros de jogo nela (cerca de 1 s a 30 quadros/s) */
#define DIARIO_EVENTOS      128
#define DIARIO_LINHAS       44
#define DIARIO_LINHA_TAM    80

/* os tipos de evento (o leitor do PC usa os mesmos números) */
#define DIARIO_EV_SESSAO       1  /* a = a sessão (1, 2, ...) */
#define DIARIO_EV_QUADRO_LENTO 2  /* a = linhas de CPU, b = o orçamento */
#define DIARIO_EV_FORA_DA_SALA 3  /* a = x, b = z (unidades) */
#define DIARIO_EV_CAIU         4  /* a = y (unidades; positivo = abaixo do chão) */
#define DIARIO_EV_TROCA_LENTA  5  /* a = vblanks da troca, b = a sala de antes */
#define DIARIO_EV_PILHA        6  /* a = bytes livres */
#define DIARIO_EV_TEXTO        7  /* a = o índice da linha (DIARIO_LINHAS) */
#define DIARIO_EV_MORTE        8  /* a = x, b = z (unidades: onde o jogador morreu) */
#define DIARIO_EV_FINAL        9  /* a = o final (0 = o do roteiro) */
#define DIARIO_EV_CARTAO       10 /* a = o código da gravação anterior que falhou */
#define DIARIO_EV_RELATO       11 /* G4: o relato do testador (o menu de depuração): a = x, b = z (unidades) */

typedef struct {
    uint8_t tipo, sala;
    uint16_t extra;
    uint32_t quadro;
    int32_t a, b;
} DiarioEvento;

typedef struct {
    uint16_t visitas, pior_linhas;
    uint32_t quadros;
    uint16_t acima, anomalias;
} DiarioSala;

typedef struct {
    uint32_t magic;
    uint16_t versao, sessoes;
    uint32_t gravacoes;
    uint32_t quadros;        /* quadros de jogo somados de todas as sessões */
    uint16_t pior_linhas, pior_sala;
    uint16_t pilha_min, orcamento;
    uint32_t eventos_total;  /* todos já anotados (o anel guarda os DIARIO_EVENTOS últimos) */
    uint32_t linhas_total;
    uint32_t checksum;       /* XOR das palavras do bloco de dados, sem este campo */
    DiarioSala salas[DIARIO_SALAS];
    DiarioEvento eventos[DIARIO_EVENTOS];
    char linhas[DIARIO_LINHAS][DIARIO_LINHA_TAM];
    /* E2: por sala, as casas do mapa de calor (a caixa da sala em 8 x 8; a linha 0 no -Z, a coluna 0 no -X): o tempo
     * que o jogador passou em cada uma (+1 a cada DIARIO_CALOR_PASSO quadros, para em 255) */
    uint8_t calor[DIARIO_SALAS][DIARIO_CALOR * DIARIO_CALOR];
} DiarioDados;

/* o nome do arquivo no cartão (o código do save + "DIARIO") */
const char *Diario_Nome(void);

/* boot: lê o diário do cartão (se houver e estiver inteiro) e abre uma sessão nova; sem cartão, começa vazio */
void Diario_Init(void);
/* zera tudo (o autoteste) */
void Diario_Limpar(void);
void Diario_Evento(uint8_t tipo, uint32_t sala, int32_t a, int32_t b);
/* uma linha do TTY: guarda se tiver " FAIL", timeout, ERRO ou "falhou" (sem o "\n") */
void Diario_Texto(const char *linha);
/* G4: a linha entra sempre (o relato do testador, sem o filtro das falhas) */
void Diario_Linha(const char *linha);
/* um quadro de jogo: o custo, o orçamento, a sala, os pés do jogador (unidades) e os limites da sala (NULL: sem) */
void Diario_Quadro(uint32_t quadro, uint32_t cpu_linhas, uint32_t orcamento, uint32_t sala, int32_t x, int32_t y, int32_t z,
                   const int16_t *limite_min, const int16_t *limite_max, bool morto, uint32_t pilha_livre);
/* a troca de sala terminou de carregar (a tela ainda preta): conta a visita e a duração */
void Diario_Troca(uint32_t de, uint32_t para, uint32_t vblanks);
/* grava no cartão (0 = ok) */
int Diario_Gravar(void);
/* os dados de agora (o autoteste compara com o que voltou do cartão) */
const DiarioDados *Diario_Dados(void);
/* lê o arquivo do cartão em out (false: não há ou está estragado) */
bool Diario_Ler(DiarioDados *out);

#endif /* DIARIO_H */
