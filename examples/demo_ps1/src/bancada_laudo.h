/*
 * Bancada de diagnóstico (P75): o motor de laudo, o MESMO arquivo nas duas engines (PS1: projects/MeuJogoPS1/src/;
 * PS2: engines/ps2/bancada/src/). C99, sem float, sem malloc e sem recursão.
 *
 * Os dados (famílias, sintomas, componentes, pesos, fonte e confiança) vêm de dados/bancada/componentes.json, gerados
 * pelo tools/bancada/gerar_base.py em bancada_base_dados.c/.h. O laudo nunca afirma defeito: lista onde MEDIR, do mais
 * provável ao menos provável, com o porquê e a confiança de cada dado.
 */
#ifndef BANCADA_LAUDO_H
#define BANCADA_LAUDO_H

#include <stdarg.h>
#include "bancada_base_dados.h"

/* a confiança de um dado (ordem do desempate: manual > comunidade > a confirmar) */
enum { BANCADA_CONF_MANUAL = 0, BANCADA_CONF_COMUNIDADE = 1, BANCADA_CONF_A_CONFIRMAR = 2 };
/* quem confirmou o sintoma */
enum { BANCADA_QUEM_NINGUEM = 0, BANCADA_QUEM_ENGINE = 1, BANCADA_QUEM_TECNICO = 2 };

typedef struct {
    unsigned char sintoma;    /* o índice BANCADA_S_* */
    unsigned char peso;       /* 1 possível, 2 provável, 3 muito provável */
} BancadaPeso;

typedef struct {
    const char *id;
    const char *nome;
    const char *descricao;
    const char *como_detecta;
    const char *tecnico_confirma;
} BancadaSintoma;

typedef struct {
    const char *id;
    const char *nome;
    unsigned char console;    /* 1 = PS1, 2 = PS2 */
    unsigned char confianca;
    const char *fonte;
} BancadaFamilia;

typedef struct {
    const char *designador;
    const char *categoria;
    const char *marcacao;     /* "" = sem */
    const char *malha;        /* "" = sem */
    const char *topologia;    /* o que alimenta; "" = sem */
    const char *procedimento; /* passos separados por '\n', sempre começando por medir */
    const char *fonte;
    const char *nota;         /* "" = sem */
    const char *placas;       /* "GH-010,GH-012"; "" = todas as placas das famílias */
    unsigned int familias;    /* bit i = família i (g_BancadaFamilias) */
    int tensao_mV;            /* -1 = sem dado */
    int corrente_mA;          /* -1 = sem dado */
    int bobina_min_mOhm;      /* -1 = sem dado */
    int bobina_max_mOhm;
    unsigned char confianca;
    unsigned char topologia_confianca;
    unsigned char n_pesos;
    unsigned char primeiro_peso; /* índice em g_BancadaPesos */
} BancadaComponente;

typedef struct {
    unsigned char mecha_major;
    unsigned char mecha_minor_min, mecha_minor_max;
    unsigned char familia;    /* índice da família */
    unsigned char confianca;
    const char *chassi;
    const char *regra;
} BancadaIdentPs2;

extern const BancadaFamilia g_BancadaFamilias[];
extern const int g_BancadaFamiliasN;
extern const BancadaSintoma g_BancadaSintomas[];
extern const int g_BancadaSintomasN;
extern const BancadaComponente g_BancadaComponentes[];
extern const int g_BancadaComponentesN;
extern const BancadaPeso g_BancadaPesos[];
extern const BancadaIdentPs2 g_BancadaIdentPs2[];
extern const int g_BancadaIdentPs2N;

/* o estado de cada sintoma na sessão: intensidade 0..3 e quem confirmou */
typedef struct {
    unsigned char intensidade[BANCADA_SINTOMAS];
    unsigned char quem[BANCADA_SINTOMAS];
} BancadaSintomas;

/* um item do laudo: o componente e a pontuação (soma de peso x intensidade) */
typedef struct {
    short componente;
    short pontos;
} BancadaItem;

/* Zera o estado dos sintomas. */
void Bancada_SintomasZerar(BancadaSintomas *s);
/* Marca um sintoma (fica com a maior intensidade; o técnico prevalece sobre a engine na mesma intensidade). */
void Bancada_SintomaMarcar(BancadaSintomas *s, int sintoma, int intensidade, int quem);
/* Índice do sintoma pelo id ("leitor_instavel"), ou -1. */
int Bancada_SintomaPorId(const char *id);
/* Índice da família pelo id, ou -1. */
int Bancada_FamiliaPorId(const char *id);

/* O laudo: os componentes da família (e da placa, se dada e listada) com pontuação > 0, do mais provável ao menos
 * provável; desempate pela confiança (manual primeiro) e depois pela ordem da base. placa = "" ou NULL: todas.
 * Devolve quantos itens foram para itens (no máximo max). */
int Bancada_Laudo(int familia, const char *placa, const BancadaSintomas *s, BancadaItem *itens, int max);

/* A família provável do PS2 pelo Mechacon (major.minor); -1 sem regra. regra_out (opcional) = o índice da regra. */
int Bancada_FamiliaPs2PorMechacon(int major, int minor, int *regra_out);

/* Acrescenta texto formatado a buf (capacidade cap) a partir de *pos, sem nunca passar do buffer: o que não couber é
 * cortado e *pos para em cap - 1 (o texto continua terminado em 0). Devolve 1 se coube inteiro, 0 se cortou. */
int bancada_texto_anexar(char *buf, int cap, int *pos, const char *fmt, ...) __attribute__((format(printf, 4, 5)));
int bancada_texto_anexarv(char *buf, int cap, int *pos, const char *fmt, va_list ap);

/* Um número em milésimos formatado com vírgula decimal e a unidade: (8000, 1, "V") -> "8,0 V"; (800, 2, "A") ->
 * "0,80 A"; (4600, 1, "Ω") -> "4,6 Ω". casas: 0 a 3 (arredonda). Devolve buf. */
char *bancada_fmt_milesimos(char *buf, int cap, int milesimos, int casas, const char *unidade);

/* O nome da confiança em pt-BR ("manual de serviço", "comunidade", "a confirmar"). */
const char *Bancada_ConfiancaNome(int confianca);

/* O laudo inteiro em texto (UTF-8, pt-BR): os sintomas marcados (e quem confirmou) e cada item com a pontuação, o porquê
 * (os sintomas que pesaram), os dados com unidade, o procedimento e a fonte com a confiança. Devolve 1 se coube. */
int Bancada_LaudoTexto(char *buf, int cap, int *pos, int familia, const char *placa, const BancadaSintomas *s,
                       const BancadaItem *itens, int n);

/* LAUDOTEST: casos fixos do motor (a ordem, o desempate, o corte da placa e o anexar no limite). 1 = certo. */
int Bancada_TesteLaudo(char *msg, int max);

#endif
