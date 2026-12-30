/*
 * O lip-sync das falas (item 52b do Anexo C). O Studio analisa cada fala no build (Core/Audio/LipSync.cs: o envelope e os
 * cruzamentos por zero de janelas de 1/15 s) e grava as tabelas em src/boca_ia.c (Ps2Projeto.GerarBoca): uma por voz do
 * disco ("VOZ/FAROL1.VAG", o ps2.voz) e uma por fala da Produção IA ("faroleiro/fala1", o ps2.som). Cada passo é um byte:
 * (visema << 6) | abertura, com a abertura de 0 a 63 e o visema 0 fechada, 1 aberta (a), 2 estreita (e, i), 3 redonda (o, u).
 * O PS2 não faz conta de áudio:
 *   - a voz do disco (voz.c): o passo vem das amostras que a mistura já tocou (a 24000 Hz: 1600 por passo), então a boca
 *     anda junto com o som mesmo quando o disco atrasa a leitura;
 *   - o som da RAM de som (som.c): o passo vem dos quadros desde o Som_Tocar (4 por passo a 60 quadros por segundo), e a
 *     fala acaba quando o canal para.
 * A boca: o osso da mandíbula (o nome com "mandib", "queixo" ou "jaw") do ator de quem fala gira em volta do X do espaço
 * de ligação, na junta do osso: BOCA_GRAUS com a abertura 63 (o LipSync.MandibulaGraus do Studio). Quem fala: a entidade
 * do último "falar" (o triângulo perto do NPC) ou a do ps2.falante(n). O ator sem o osso não mexe a boca (a tabela anda;
 * ps2.boca() devolve a abertura e o visema para o script). O jogador (DT-180) fala pelo ps2.falante("jogador"): o osso
 * dele vem do Studio (o PersIa.mandibula1, achado pelo mesmo nome). Os morph targets do rosto (a DT-102) usam o Boca_Visema.
 */
#ifndef PS2_BOCA_H
#define PS2_BOCA_H

#include "personagem_ia.h"

#define BOCA_HZ 15
#define BOCA_ABERTURA_MAX 63
#define BOCA_GRAUS 18                     /* o giro da mandíbula com a abertura 63 */
#define BOCA_AMOSTRAS_PASSO (24000 / BOCA_HZ) /* a mistura da voz é a 24000 Hz */

typedef struct {
    const char *nome;          /* "VOZ/FAROL1.VAG" (ps2.voz) ou "objeto/fala" (o nome do som) */
    int passos;
    const unsigned char *t;    /* passos bytes */
} Ps2BocaIa;

extern const Ps2BocaIa g_BocaIa[]; /* src/boca_ia.c, gerado pelo Studio */
extern const int g_BocaIaCount;

/* A tabela pelo nome (sem diferença de maiúsculas no caminho do disco); -1 = não tem. */
int Boca_Tabela(const char *nome);
/* A voz do disco começou (o ps2.voz): a tabela dela, se tiver. */
void Boca_Voz(const char *caminho);
/* O som som começou no canal (o ps2.som): a tabela dele, se tiver. */
void Boca_Som(int som, int canal);
/* Começa direto (o autoteste): voz = 1 segue as amostras da voz; 0 segue os quadros e o canal (canal < 0: só a tabela). */
void Boca_Comecar(const unsigned char *t, int passos, int voz, int som, int canal);
void Boca_Parar(void);
/* Quem fala: a entidade (o id do Ent_Pegar; -1 = ninguém; BOCA_JOGADOR = o personagem do jogador). */
#define BOCA_JOGADOR (-2)
void Boca_Falante(int ent);
int Boca_FalanteAtual(void);
/* Um quadro (o relógio do som da RAM de som e o fim da fala). */
void Boca_Quadro(void);
/* O byte da fala agora (0 = ninguém fala ou acabou). */
int Boca_Passo(void);
/* O passo depois de n amostras da voz tocadas (o autoteste). */
int Boca_PassoDaAmostra(int n);
/* A abertura de 0 a 63 e o visema (0..3) agora: para os morph targets do rosto (DT-102) e o ps2.boca(). */
int Boca_Visema(int *visema);
/* O giro da mandíbula de um passo, em radianos. */
float Boca_GiroRad(int passo);
/* O osso da mandíbula do tipo de ator (-1 = não tem). */
int Boca_OssoMandibula(int tipo);
/* A mandíbula de quem fala nas matrizes dos ossos do ator (depois do Ator_Ossos): nada se ent não é quem fala. */
void Boca_AplicarAtor(int ent, int tipo, float (*ossos)[12]);
/* A mandíbula do jogador nas matrizes dos ossos dele (depois dos clipes): nada se o jogador não é quem fala ou o
 * personagem não tem o osso (p->mandibula1 = 0). */
void Boca_AplicarJogador(const PersIa *p, float (*ossos)[12]);
/* Gira o osso (e os filhos dele) em volta do X na junta: M = M · T(j) Rx(rad) T(-j). */
void Boca_Girar(const PersIa *p, int osso, float rad, float (*ossos)[12]);
/* BOCATEST: o passo pelas amostras; uma voz de 2 s na memória tocada pela mistura com a boca no passo certo a cada
 * pedaço e fechada no fim; o giro da mandíbula num esqueleto de teste (o queixo desce e vai para trás), quem não fala
 * fica parado, o nome "Mandíbula" com acento e a boca do jogador (só quando ele fala). 1 = certo. */
int Boca_Teste(char *msg, int max);

#endif
