/*
 * Os assets do jogo (os objetos e os sons da Produção IA): embutidos no ELF (src/modelos_ia.c e src/sons_ia.c, o build
 * normal) ou num pacote no disco (ASSETS/PACOTE.BIN, o build do disco: ps1cli ps2 iso, com PS2_ASSETS_DISCO). O jogo usa
 * sempre g_Modelos / g_Sons, que apontam para um ou para o outro.
 *
 * O formato do pacote (little-endian; o Ps2Projeto.GerarPacote do Studio grava):
 * - cabeçalho de 32 bytes: "PS2P", versão 1, objetos, sons, tamanho do arquivo, FNV-1a dos bytes 32 em diante, 0, 0;
 * - cada objeto (alinhado a 16): nome (32), vértices, lado da textura (0 = sem), 0, 0; posições e cores (3 floats por
 *   vértice cada); com textura: S/T (2 floats por vértice), os índices (lado x lado) e a paleta (256 x 4 bytes); cada
 *   bloco completado até 16 bytes;
 * - cada som (alinhado a 64): nome (32), tamanho, taxa, amostras, 0, completado até 64; os dados completados até 64.
 * A versão 2 (a que o Studio grava desde o item 8 do documento mestre; a 1 continua lida):
 * - cabeçalho de 64 bytes: "PS2P", 2, entradas, tamanho, FNV-1a do diretório, objetos, sons;
 * - o diretório em 64, em ordem de chave: 32 bytes por entrada (a chave FNV-1a de "modelo/nome" ou "som/nome", o tipo
 *   1/2, o início, múltiplo de 2048, os bytes no disco, os descomprimidos, a compressão 0/1 = LZ4, o FNV-1a dos
 *   descomprimidos e a ordem dentro do tipo);
 * - cada entrada num setor (2048), lida sozinha (Disco_LerParte) e descomprimida (lz4.c): o objeto com nome, vértices,
 *   lado, bits e as marcas (bit 0: os índices já arrumados para o GS, lidos em PSMCT32; nas texturas de lado 128 e 256),
 *   e os blocos da versão 1; o som igual à versão 1.
 */
#ifndef PS2_PACOTE_H
#define PS2_PACOTE_H

#include <tamtypes.h>
#include "modelos_ia.h"
#include "som.h"

/* Aponta g_Modelos / g_Sons para as tabelas embutidas no ELF (o começo de todo jogo). */
void Pacote_UsarEmbutidos(void);
/* Lê o pacote do disco (caminho como no Disco_Ler, ex.: "ASSETS/PACOTE.BIN"), confere e passa a usar os assets dele.
 * 1 = pronto; 0 = erro (a mensagem em Pacote_Erro; os assets continuam os embutidos). */
int Pacote_Carregar(const char *caminho);
const char *Pacote_Erro(void);
/* bytes do pacote carregado (0 se nenhum) */
int Pacote_Bytes(void);
/* No tex_bits de um objeto do pacote: os índices vêm arrumados para o GS (sobem como PSMCT32; os bits de baixo são 4/8). */
#define PACOTE_TEX_GS 0x100
/* F24: a textura ganha os mipmaps ao carregar (a marca 4 do objeto; os índices em linhas) */
#define PACOTE_TEX_MIP 0x200
/* A ordem do objeto (tipo 1) ou do som (2) com esse nome, pelo diretório da versão 2 (busca binária pela chave);
 * -1 = não achou (ou o pacote é da versão 1). */
int Pacote_Achar(int tipo, const char *nome);
/* O último pacote: a versão (0 = nenhum), as entradas, quantas vieram em LZ4, quantas texturas vieram arrumadas para o
 * GS e os bytes descomprimidos. */
void Pacote_Info(int *versao, int *entradas, int *comprimidas, int *arrumadas, int *bytes_reais);
/* Os lotes prontos da VU1 de um objeto parado (item 8; "lotePronto" no objeto.json): n lotes, o prefixo que eles
 * esperam (2 = o TEX0 da textura; 0 = sem textura), e, para cada lote i, tab[i] = (vértices, o início em qwords, qwords,
 * 0) nos dados (os códigos da VIF e os vértices, prontos para uma referência da cadeia; ver Ps2Projeto.LotesVu1). */
typedef struct {
    float desq[16] __attribute__((aligned(16))); /* no formato menor ("LOTC", HE2): a volta da quantização como matriz (a
                                                  * linha x matriz da libmath3d), posta antes da do pedaço */
    int n, p, qwords;
    int compacto;                                /* 1 = "LOTC" (posição em 16 bits, cor em 8; o STROW e o STMOD no lote) */
    float passo[3], minimo[3];
    const int (*tab)[4];
    const u128 *dados;
} PacoteLotes;
/* A base que o STROW soma ao inteiro de 16 bits da posição no "LOTC" (o float de 0x4B000000 + n = 2^23 + n). */
#define PACOTE_LOTE_BASE 8388608.0f
/* Os lotes do objeto (a ordem em g_Modelos) que veio do pacote; NULL = não tem (ou os objetos são os do ELF). */
const PacoteLotes *Pacote_Lotes(int modelo);
/* 1 = o personagem do jogador veio do pacote (a entrada "personagem/jogador", tipo 3; o build do disco). */
int Pacote_TemPersonagem(void);

#ifdef PS2_PACOTE_SALAS
/* HE2 etapa 2 (22/11), o modo sala ("pacoteSalas" no ps2projeto.json, PACOTE_SALAS no make): no boot o pacote lê só o
 * diretório, os sons e o personagem; os objetos ficam no disco (g_Modelos[k] com verts 0 e nome NULL) até a sala pôr um.
 * Cada objeto vai para uma região fixa da RAM (PACOTE_SALA_KB), que volta ao zero na troca de sala. */
/* 1 = o pacote está no modo sala (o build do disco com o PACOTE_SALAS e o pacote v2 lido). */
int Pacote_ModoSala(void);
/* Lê o objeto k do disco para a sala (nada se já está). 1 = pronto; 0 = não coube ou a entrada está quebrada. */
int Pacote_ObjetoCarregar(int k);
/* O objeto pelo nome, lido do disco se preciso; -1 = não há. */
int Pacote_ObjetoPorNome(const char *nome);
/* A troca de sala: espera a cadeia em voo e esquece todos os objetos (a região volta ao zero). */
void Pacote_SalaComecar(void);
/* Os objetos lidos nesta sala, as leituras que falharam, os bytes usados, o pico do jogo e o tamanho da região. */
void Pacote_SalaInfo(int *lidos, int *falhas, int *uso, int *pico, int *cap);
/* HE2 etapa 3 (28/11/2026): pede os objetos da sala vizinha (os números do g_Modelos, na ordem da prioridade) para a
 * leitura em segundo plano; o pedido novo troca o de antes. Devolve quantos entraram na fila (0 fora do modo sala). */
int Pacote_VizinhaPedir(const int *objetos, int n);
/* Desde o boot: os objetos pedidos, os que ficaram prontos no buffer; e os desta sala que vieram dele. */
void Pacote_VizinhaInfo(int *pedidos, int *prontos, int *usados);
/* HE2 etapa 3 (pedaço 3): 1 = tudo o que o último pedido pôs na fila já está pronto no buffer (a troca não espera o disco). */
int Pacote_VizinhaCompleta(void);
#endif

#endif
