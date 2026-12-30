/**
 * Memory card do PS1: salvar e carregar o estado do jogo pela BIOS (dispositivo "bu00:"/"bu10:").
 *
 * Arquivo no cartão: 1 bloco de 8192 bytes = cabeçalho "SC" de 512 bytes (g_SaveMcHeader, gerado pelo
 * Studio em save_mc_data.c: título Shift-JIS e ícone) + GameSavePayload + preenchimento com zeros.
 * Nome do arquivo: g_SaveMcFileName. Formato do cartão: docs/ e src/Ps1Engine.Core/Assets/Save.
 * Sem malloc, sem float. As chamadas de gravação/leitura bloqueiam até a BIOS terminar (alguns quadros).
 */

#ifndef MEMCARD_H
#define MEMCARD_H

#include <stdint.h>
#include <stddef.h>
#include <stdbool.h>
#include "ps1_opt.h"

#define MEMCARD_BLOCK_SIZE      8192    /* 8 KB por bloco */
#define MEMCARD_HEADER_SIZE     512     /* Cabeçalho "SC" */
#define MEMCARD_PAYLOAD_SIZE    (MEMCARD_BLOCK_SIZE - MEMCARD_HEADER_SIZE) /* 7680 bytes */

#define MEMCARD_GAME_MAGIC      0x53415645  /* "SAVE" */

#define MEMCARD_SLOT_0          0       /* "bu00:" (porta 1) */
#define MEMCARD_SLOT_1          1       /* "bu10:" (porta 2) */

typedef enum {
    MEMCARD_STATUS_OK             = 0,
    MEMCARD_STATUS_NO_CARD        = -1,
    MEMCARD_STATUS_UNFORMATTED    = -2,
    MEMCARD_STATUS_FILE_NOT_FOUND = -3,
    MEMCARD_STATUS_WRITE_ERROR    = -4,
    MEMCARD_STATUS_CORRUPTED      = -5
} Ps1MemCardStatus;

/** Dados do jogo gravados logo após o cabeçalho "SC". */
typedef struct {
    uint32_t magic;          /* MEMCARD_GAME_MAGIC ("SAVE") */
    uint32_t version;        /* Versão do formato */
    uint32_t current_room;   /* ID da sala ativa */
    int32_t  pos_x;          /* Posição X em Q16.16 */
    int32_t  pos_y;          /* Posição Y em Q16.16 */
    int32_t  pos_z;          /* Posição Z em Q16.16 */
    int16_t  rot_y;          /* Orientação em Q12 */
    int16_t  health;         /* Vida do jogador */
    uint32_t flags;          /* Flags de eventos e portas */
    uint32_t play_time_sec;  /* Tempo de jogo acumulado */
    uint32_t script_flags;   /* flags dos scripts (eventos.ps1s), versão 2 */
    uint32_t checksum;       /* XOR das palavras anteriores (integridade do payload do jogo) */
} GameSavePayload;

/* Inicializa os drivers de cartão da BIOS (InitCARD/StartCARD/_bu_init). Chamar depois de StartPAD. */
void MemCard_Init(void);

/* Grava o save (cria o arquivo de 1 bloco se ainda não existir; P32: na cópia inválida ou mais velha, e relê para
 * conferir) */
int MemCard_SaveGame(int slot, const GameSavePayload *data);
/* DT-423: o passo da última gravação que falhou (0 = nenhuma, 2 = criar, 3 = abrir depois de criar, 4 = o write, 5 = a
 * releitura não conferiu, P32) e o valor que a BIOS devolveu nele */
void MemCard_LastFailure(int *step, int *value);
/* DT-423: em volta de qualquer chamada de cartão da BIOS (open/read/write/firstfile/erase em "bu00:"), o kernel no
 * controle das interrupções (o gancho do PSn00bSDK desligado); o gravar e o ler deste módulo já usam. */
void MemCard_BiosBegin(void);
void MemCard_BiosEnd(void);

/* 25/10: um arquivo qualquer de 1 bloco no cartão da porta 1 (nome sem "bu00:"; os 8192 bytes, o "SC" incluído) */
int MemCard_WriteBlock(const char *nome, const uint8_t *data);
int MemCard_ReadBlock(const char *nome, uint8_t *out);

/* Lê o save do cartão e confere o cabeçalho "SC", a assinatura e o checksum do payload */
int MemCard_LoadGame(int slot, GameSavePayload *out_data);

/* XOR das palavras do payload (exceto o próprio checksum) */
uint32_t MemCard_CalculateChecksum(const GameSavePayload *data);

/* EF2 (21/11/2026): a frase para o jogador de cada resultado do cartão (em português; passa pelo Lang_Text) */
const char *MemCard_Mensagem(int status);

/*
 * P32 (12/11/2026): o save à prova de desligamento. Cada save são duas cópias no cartão (2 blocos), A (o nome de sempre)
 * e B, gravadas alternadas com uma sequência e o CRC32 do bloco nos últimos 16 bytes; a carga fica com a válida mais
 * nova. Os saves de antes (só a A, sem a sequência) continuam lidos.
 */
uint32_t MemCard_Crc32(const uint8_t *p, uint32_t n);
/* a última MemCard_LoadGame achou a outra cópia estragada (a última gravação foi interrompida): avise o jogador */
bool MemCard_CopiaRecuperada(void);
/* autoteste: estraga a cópia 'A' ou 'B' do slot como uma gravação interrompida no meio */
int MemCard_EstragarCopia(int slot, char copia);
/* a cópia ('A' ou 'B') que a última MemCard_LoadGame usou */
char MemCard_CopiaCarregada(void);

/*
 * Opções do jogador (options.h): o MemCard_SaveGame grava as atuais (g_Options) num bloco "OPTS" logo depois do
 * payload do jogo, com checksum próprio. MemCard_LoadOptions lê esse bloco do último MemCard_LoadGame que deu certo;
 * false se o save é de antes das opções (os saves antigos continuam valendo, só sem opções).
 */
#define MEMCARD_OPTIONS_MAGIC   0x5354504F  /* "OPTS" */
struct Options;
bool MemCard_LoadOptions(struct Options *out);

/*
 * O inventário com as quantidades (item 48c, inventory.h): o MemCard_SaveGame grava as de agora num bloco "INVT" logo
 * depois do bloco das opções, com checksum próprio. MemCard_LoadInventory põe no inventário as do último
 * MemCard_LoadGame que deu certo; false se o save é de antes do inventário (aí o jogo usa os bits dos itens).
 */
#define MEMCARD_INVENTORY_MAGIC 0x54564E49  /* "INVT" */
/* os tamanhos dos blocos (conferidos na compilação no memcard.c; o Studio lê pelos mesmos números) */
#define MEMCARD_PAYLOAD_BYTES   44
#define MEMCARD_OPTIONS_BYTES   20
#define MEMCARD_INVENTORY_BYTES 76
bool MemCard_LoadInventory(void);

/*
 * Os spawns "uma vez só" já vencidos (item 48d, game_combat.h): o MemCard_SaveGame grava os bits num bloco "SPWN" logo
 * depois do inventário, com checksum próprio; MemCard_LoadSpawns os devolve ao combate (false = save de antes: zera).
 */
#define MEMCARD_SPAWN_MAGIC 0x4E575053  /* "SPWN" */
#define MEMCARD_SPAWN_BYTES 20
bool MemCard_LoadSpawns(void);

/* C2: os botões trocados nas Opções (input_map.h), num bloco "BOTO" depois dos spawns; false = save de antes (ficam os
 * botões do projeto) */
#define MEMCARD_CONTROLS_MAGIC 0x4F544F42  /* "BOTO" */
#define MEMCARD_CADERNO_MAGIC  0x52444143  /* "CADR" (G9) */
/* G9: o caderno do save (as salas e as notas); false = save sem caderno (fica vazio) */
bool MemCard_LoadCaderno(void);
bool MemCard_LoadControls(void);

/*
 * H4 (27/10): a versão do jogo que gravou, num bloco "VERS" depois do caderno: a versão de F1 (versao.h) e a assinatura
 * do conteúdo (as salas, os limites delas e as caixas de colisão: o que decide se uma posição salva ainda vale). Um save
 * de outra versão carrega igual; o jogo confere a posição (MemCard_PosicaoSegura) para não começar dentro de uma parede.
 */
#define MEMCARD_VERSAO_MAGIC 0x53524556  /* "VERS" */
#define MEMCARD_VERSAO_LEN   32
uint32_t MemCard_Assinatura(void);

/* 30/10: as flags dos scripts 33..255 (script_vm.h) num bloco "FLG2" depois do "VERS"; sem ele (save de antes), elas
 * ficam desligadas. As flags 1..32 continuam no GameSavePayload.script_flags. */
#define MEMCARD_FLAGS_MAGIC 0x32474C46  /* "FLG2" */
bool MemCard_LoadScriptFlags(void);
/* CP5b: os bytes do código do jogo (jogo_salvar) num bloco "JOGO" depois das flags. MemCard_LoadJogo chama o
 * jogo_carregar com eles e devolve o tamanho (-1 = save sem o bloco ou estragado: o jogo_carregar não é chamado) */
#define MEMCARD_JOGO_MAGIC 0x4F474F4A  /* "JOGO" */
#define MEMCARD_JOGO_BYTES 256u
int MemCard_LoadJogo(void);
uint32_t MemCard_JogoGravado(void); /* os bytes da última gravação */
/* false = save sem o bloco (de antes do H4); conteudo e versao (MEMCARD_VERSAO_LEN letras, com o zero) de quem gravou */
bool MemCard_LoadVersao(uint32_t *conteudo, char *versao);
/* A posição do save na sala (unidades do mundo, pés em foot_y): dentro dos limites e fora das caixas; senão, a chegada de
 * uma porta que leva a esta sala. Devolve 1 se mudou a posição. */
struct RoomDefinition;
int MemCard_PosicaoSegura(const struct RoomDefinition *room, int32_t *x, int32_t *y, int32_t *z);

#endif /* MEMCARD_H */
