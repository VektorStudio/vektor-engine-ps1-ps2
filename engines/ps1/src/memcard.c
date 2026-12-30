/**
 * Memory card pela BIOS (DT-11). A versão anterior montava o bloco num buffer na RAM e devolvia "OK" sem
 * gravar nada no cartão; o "carregar" só relia esse buffer.
 *
 * Fluxo (funções de arquivo da BIOS, tabela A0):
 *   criar:  open("bu00:NOME", FCREAT | (blocos << 16)) e close
 *   gravar: open("bu00:NOME", FWRITE), write(8192 bytes), close
 *   ler:    open("bu00:NOME", FREAD),  read(8192 bytes),  close
 * Sem o flag FASYNC as chamadas são síncronas. O tamanho de read/write precisa ser múltiplo de 128.
 */

#include "memcard.h"
#include "save_mc_data.h"
#include "options.h"
#include "inventory.h"
#include "spawn_bits.h"
#include "input_map.h"
#include "lang.h"
#include "vibra.h"
#include "caderno.h"
#include "script_vm.h"
#include "world_rooms.h"
#include "collision.h"
#include "ganchos_jogo.h"
#include <string.h>
#if __has_include("versao.h")
#include "versao.h"
#endif
#ifndef JOGO_VERSAO
#define JOGO_VERSAO ""
#endif

#ifdef __mips__
#include <psxapi.h>
#include <psxetc.h>
#include <psxgpu.h>
#include <psxpad.h>
#endif

#define BIOS_FREAD   0x0001
#define BIOS_FWRITE  0x0002
#define BIOS_FCREAT  0x0200

/* Buffer estático do bloco (8 KB) */
static uint8_t s_memcard_buffer[MEMCARD_BLOCK_SIZE] ALIGN4;

/*
 * P32 (12/11/2026, a análise Reversa, B13): o save à prova de desligamento. São duas cópias, A (o nome de sempre: os
 * saves antigos continuam lidos como a cópia A) e B, gravadas alternadas: cada gravação vai para a cópia inválida ou a
 * mais velha, com a sequência seguinte, e a carga fica com a válida de maior sequência. Um desligamento (ou o cartão
 * tirado) no meio estraga só a cópia que estava sendo escrita. A sequência e o CRC32 do bloco ficam nos últimos 16 bytes
 * (nenhum bloco muda de lugar: o Studio lê os mesmos números). Custo: 2 blocos do cartão por save (aval do usuário).
 */
#define MEMCARD_TRAILER_MAGIC 0x32514553u /* "SEQ2" */
typedef struct {
    uint32_t magic; /* MEMCARD_TRAILER_MAGIC (sem ele: um save de antes, só com os XOR de cada bloco) */
    uint32_t seq;   /* sobe a cada gravação; a carga escolhe a cópia válida de maior seq */
    uint32_t size;  /* os bytes cobertos pelo CRC32 (o bloco até o fim) */
    uint32_t crc32; /* o CRC32 (polinômio 0xEDB88320) dos bytes de 0 até o fim */
} SaveTrailer;
#define MEMCARD_TRAILER_OFS (MEMCARD_BLOCK_SIZE - (uint32_t)sizeof(SaveTrailer))
_Static_assert(sizeof(SaveTrailer) == 16u, "o fim do bloco tem 16 bytes");

/* CRC32 por nibble: a tabela de 16 entradas (64 bytes) no lugar da de 256 (1 KB); o resultado é o CRC32 de sempre */
static const uint32_t k_crc_nib[16] = {
    0x00000000u, 0x1DB71064u, 0x3B6E20C8u, 0x26D930ACu, 0x76DC4190u, 0x6B6B51F4u, 0x4DB26158u, 0x5005713Cu,
    0xEDB88320u, 0xF00F9344u, 0xD6D6A3E8u, 0xCB61B38Cu, 0x9B64C2B0u, 0x86D3D2D4u, 0xA00AE278u, 0xBDBDF21Cu
};

uint32_t MemCard_Crc32(const uint8_t *p, uint32_t n) {
    uint32_t c = 0xFFFFFFFFu;
    while (n--) {
        c ^= *p++;
        c = (c >> 4) ^ k_crc_nib[c & 15u];
        c = (c >> 4) ^ k_crc_nib[c & 15u];
    }
    return ~c;
}

static bool s_copia_recuperada; /* a última carga achou a outra cópia estragada (o jogador é avisado) */

bool MemCard_CopiaRecuperada(void) { return s_copia_recuperada; }

#ifndef __mips__
/* Host (testes no PC): o "cartão" são estes buffers, um por cópia (A e B) */
static uint8_t s_host_card[2][MEMCARD_BLOCK_SIZE];
static bool s_host_has_file[2];
#endif

/* P32: o caminho da cópia ('A' = o nome de sempre; 'B' = o nome com um "B" no fim, ou a última letra trocada por "B"
 * quando o nome já tem as 20 letras que o cartão aceita) */
#define MEMCARD_NOME_MAX 20
static void BuildPath(char *out, size_t cap, int slot, char copia) {
    const char *dev = (slot == MEMCARD_SLOT_0) ? "bu00:" : "bu10:";
    size_t n = 0;
    while (dev[n] && n + 1 < cap) { out[n] = dev[n]; n++; }
    size_t nome0 = n;
    for (size_t i = 0; g_SaveMcFileName[i] && n + 1 < cap; i++) out[n++] = g_SaveMcFileName[i];
    if (copia == 'B') {
        if (n - nome0 < MEMCARD_NOME_MAX && n + 1 < cap) out[n++] = 'B';
        else if (n > nome0) out[n - 1] = out[n - 1] == 'B' ? 'C' : 'B';
    }
    out[n] = '\0';
}

/*
 * DT-423: o cartão com o kernel no controle das interrupções. O PSn00bSDK pendura o tratador dele no kernel
 * (HookEntryInt) e tira da BIOS a confirmação do VBlank e dos timers (ChangeClearPAD/RCnt 0): o driver de cartão da
 * BIOS fica sem o que precisa e, com a CPU no tempo do console (o Interpretador do DuckStation, o cache de instruções
 * simulado), o cartão não responde (o evento de "sem resposta" no _card_info). Durante cada operação de cartão o
 * StopCallback do SDK devolve o controle ao kernel, e o RestartCallback o pega de volta; a GPU termina antes.
 */
void MemCard_BiosBegin(void) {
#ifdef __mips__
    DrawSync(0);
    StopCallback(); /* deixa as interrupções desligadas */
    EnterCriticalSection();
    StartPAD();
    StartCARD();
    ExitCriticalSection();
#endif
}

void MemCard_BiosEnd(void) {
#ifdef __mips__
    RestartCallback(); /* o gancho do SDK de volta, com o ChangeClearPAD(0) da DT-40 */
    Vibra_DepoisDoCartao(); /* C1: o StartPAD acima religou o leitor da BIOS */
#endif
}

void MemCard_Init(void) {
    memset(s_memcard_buffer, 0, sizeof(s_memcard_buffer));
#ifdef __mips__
    EnterCriticalSection();
    InitCARD(1);   /* 1 = manter os controles funcionando junto */
    StartCARD();
    ChangeClearPAD(0); /* StartCARD religa o reconhecimento da IRQ de VBlank pela BIOS (DT-40) */
    ExitCriticalSection();
    MemCard_BiosBegin();
    _bu_init();
    MemCard_BiosEnd();
#else
    s_host_has_file[0] = s_host_has_file[1] = false;
#endif
}

const char *MemCard_Mensagem(int status) {
    switch (status) {
    case MEMCARD_STATUS_OK: return "JOGO SALVO";
    case MEMCARD_STATUS_NO_CARD: return "SEM CARTAO DE MEMORIA NA ENTRADA 1";
    case MEMCARD_STATUS_UNFORMATTED: return "O CARTAO DE MEMORIA NAO ESTA FORMATADO";
    case MEMCARD_STATUS_FILE_NOT_FOUND: return "NENHUM JOGO SALVO NO CARTAO";
    case MEMCARD_STATUS_WRITE_ERROR: return "NAO DEU PARA GRAVAR: CARTAO CHEIO OU RETIRADO";
    case MEMCARD_STATUS_CORRUPTED: return "O JOGO SALVO ESTA DANIFICADO";
    default: return "ERRO NO CARTAO DE MEMORIA";
    }
}

uint32_t MemCard_CalculateChecksum(const GameSavePayload *data) {
    if (!data) return 0;
    uint32_t csum = 0;
    const uint32_t *words = (const uint32_t *)data;
    size_t count = (sizeof(GameSavePayload) - sizeof(uint32_t)) / sizeof(uint32_t);
    for (size_t i = 0; i < count; ++i) {
        csum ^= words[i];
    }
    return csum;
}

/* bloco das opções, logo depois do payload do jogo */
typedef struct {
    uint32_t magic;    /* MEMCARD_OPTIONS_MAGIC */
    uint32_t version;  /* 1 */
    Options  opts;     /* 8 bytes */
    uint32_t checksum; /* XOR das palavras anteriores */
} OptionsBlock;

static uint32_t options_checksum(const OptionsBlock *b) {
    const uint32_t *w = (const uint32_t *)b;
    uint32_t x = 0;
    for (uint32_t i = 0; i < (sizeof(OptionsBlock) - 4u) / 4u; i++) x ^= w[i];
    return x ^ 0x0F7A5u;
}

static OptionsBlock *options_block(void) {
    return (OptionsBlock *)&s_memcard_buffer[MEMCARD_HEADER_SIZE + sizeof(GameSavePayload)];
}

/* bloco do inventário (item 48c), logo depois do das opções: as quantidades de cada item */
typedef struct {
    uint32_t magic;                    /* MEMCARD_INVENTORY_MAGIC */
    uint32_t version;                  /* 1 */
    uint16_t count[INVENTORY_ITEMS];   /* 64 bytes */
    uint32_t checksum;                 /* XOR das palavras anteriores ^ 0x1A7E5 */
} InventoryBlock;

/* os tamanhos que o Studio lê (MemoryCardFormat.InventarioPs1): o payload, as opções e o inventário */
typedef char memcard_payload_44[(sizeof(GameSavePayload) == MEMCARD_PAYLOAD_BYTES) ? 1 : -1];
typedef char memcard_options_20[(sizeof(OptionsBlock) == MEMCARD_OPTIONS_BYTES) ? 1 : -1];
typedef char memcard_inventory_76[(sizeof(InventoryBlock) == MEMCARD_INVENTORY_BYTES) ? 1 : -1];

/* bloco dos spawns "uma vez só" (item 48d), logo depois do inventário */
typedef struct {
    uint32_t magic;                    /* MEMCARD_SPAWN_MAGIC */
    uint32_t version;                  /* 1 */
    uint32_t bits[COMBAT_SPAWN_WORDS]; /* os já vencidos */
    uint32_t checksum;                 /* XOR das palavras anteriores ^ 0x5A3E1 */
} SpawnBlock;
typedef char memcard_spawn_20[(sizeof(SpawnBlock) == MEMCARD_SPAWN_BYTES) ? 1 : -1];

static uint32_t spawn_checksum(const SpawnBlock *b) {
    const uint32_t *w = (const uint32_t *)b;
    uint32_t x = 0;
    for (uint32_t i = 0; i < (sizeof(SpawnBlock) - 4u) / 4u; i++) x ^= w[i];
    return x ^ 0x5A3E1u;
}

static SpawnBlock *spawn_block(void);

bool MemCard_LoadSpawns(void) {
    const SpawnBlock *b = spawn_block();
    if (b->magic != MEMCARD_SPAWN_MAGIC || b->version != 1u || spawn_checksum(b) != b->checksum) {
        Combat_SetSpawnBits(NULL);
        return false;
    }
    Combat_SetSpawnBits(b->bits);
    return true;
}

static uint32_t inventory_checksum(const InventoryBlock *b) {
    const uint32_t *w = (const uint32_t *)b;
    uint32_t x = 0;
    for (uint32_t i = 0; i < (sizeof(InventoryBlock) - 4u) / 4u; i++) x ^= w[i];
    return x ^ 0x1A7E5u;
}

static InventoryBlock *inventory_block(void) {
    return (InventoryBlock *)&s_memcard_buffer[MEMCARD_HEADER_SIZE + sizeof(GameSavePayload) + sizeof(OptionsBlock)];
}

static SpawnBlock *spawn_block(void) {
    return (SpawnBlock *)&s_memcard_buffer[MEMCARD_HEADER_SIZE + sizeof(GameSavePayload) + sizeof(OptionsBlock) + sizeof(InventoryBlock)];
}

/* C2 (27/10): o bloco dos botões trocados, depois dos spawns (os blocos de antes não mudam de lugar: o save antigo
 * continua lendo o inventário e os spawns; sem este bloco, ficam os botões do projeto) */
typedef struct {
    uint32_t magic;                       /* MEMCARD_CONTROLS_MAGIC */
    uint32_t version;                     /* 1 */
    uint16_t botoes[INPUT_REMAP_COUNT];   /* o botão de cada ação de g_InputRemap */
    uint16_t idioma;                      /* E3: LANG_PT ou LANG_EN */
    uint16_t vibra;                       /* C1: 1 = a vibração ligada (ocupa o espaço que sobrava: o bloco não cresce) */
    uint32_t checksum;                    /* XOR das palavras anteriores ^ 0xB070E5 */
} ControlsBlock;

_Static_assert(sizeof(ControlsBlock) == 28u, "o bloco das preferências mudou de tamanho: os saves antigos deixariam de ler");

static uint32_t controls_checksum(const ControlsBlock *b) {
    const uint32_t *w = (const uint32_t *)b;
    uint32_t x = 0;
    for (uint32_t i = 0; i < (sizeof(ControlsBlock) - 4u) / 4u; i++) x ^= w[i];
    return x ^ 0xB070E5u;
}

static ControlsBlock *controls_block(void) {
    return (ControlsBlock *)&s_memcard_buffer[MEMCARD_HEADER_SIZE + sizeof(GameSavePayload) + sizeof(OptionsBlock) + sizeof(InventoryBlock) +
                                              sizeof(SpawnBlock)];
}

/* G9 (27/10): o caderno, depois das preferências */
typedef struct {
    uint32_t magic;    /* MEMCARD_CADERNO_MAGIC */
    uint32_t version;  /* 1 */
    CadernoDados dados;
    uint32_t checksum; /* XOR das palavras anteriores ^ 0xCAD3 */
} CadernoBlock;

static uint32_t caderno_checksum(const CadernoBlock *b) {
    const uint32_t *w = (const uint32_t *)b;
    uint32_t x = 0;
    for (uint32_t i = 0; i < (sizeof(CadernoBlock) - 4u) / 4u; i++) x ^= w[i];
    return x ^ 0xCAD3u;
}

static CadernoBlock *caderno_block(void) {
    return (CadernoBlock *)&s_memcard_buffer[MEMCARD_HEADER_SIZE + sizeof(GameSavePayload) + sizeof(OptionsBlock) + sizeof(InventoryBlock) +
                                             sizeof(SpawnBlock) + sizeof(ControlsBlock)];
}

_Static_assert(MEMCARD_HEADER_SIZE + sizeof(GameSavePayload) + sizeof(OptionsBlock) + sizeof(InventoryBlock) + sizeof(SpawnBlock) +
                   sizeof(ControlsBlock) + sizeof(CadernoBlock) <= MEMCARD_BLOCK_SIZE, "o caderno não cabe no bloco do cartão");

/* H4 (27/10): a versão de quem gravou, depois do caderno */
typedef struct {
    uint32_t magic;                     /* MEMCARD_VERSAO_MAGIC */
    uint32_t version;                   /* 1 */
    uint32_t conteudo;                  /* MemCard_Assinatura() */
    char     versao[MEMCARD_VERSAO_LEN]; /* JOGO_VERSAO (F1), cortada e com o zero no fim */
    uint32_t checksum;                  /* XOR das palavras anteriores ^ 0x5E45 */
} VersaoBlock;

static uint32_t versao_checksum(const VersaoBlock *b) {
    const uint32_t *w = (const uint32_t *)b;
    uint32_t x = 0;
    for (uint32_t i = 0; i < (sizeof(VersaoBlock) - 4u) / 4u; i++) x ^= w[i];
    return x ^ 0x5E45u;
}

static VersaoBlock *versao_block(void) {
    return (VersaoBlock *)&s_memcard_buffer[MEMCARD_HEADER_SIZE + sizeof(GameSavePayload) + sizeof(OptionsBlock) + sizeof(InventoryBlock) +
                                            sizeof(SpawnBlock) + sizeof(ControlsBlock) + sizeof(CadernoBlock)];
}

_Static_assert(MEMCARD_HEADER_SIZE + sizeof(GameSavePayload) + sizeof(OptionsBlock) + sizeof(InventoryBlock) + sizeof(SpawnBlock) +
                   sizeof(ControlsBlock) + sizeof(CadernoBlock) + sizeof(VersaoBlock) <= MEMCARD_BLOCK_SIZE, "a versão não cabe no bloco do cartão");

/* 30/10: as flags dos scripts 33..255 (as palavras 1..7), depois da versão */
typedef struct {
    uint32_t magic;    /* MEMCARD_FLAGS_MAGIC */
    uint32_t version;  /* 1 */
    uint32_t w[SCRIPT_FLAG_WORDS - 1u];
    uint32_t checksum; /* XOR das palavras anteriores ^ 0xF1A6 */
} FlagsBlock;

static uint32_t flags_checksum(const FlagsBlock *b) {
    const uint32_t *w = (const uint32_t *)b;
    uint32_t x = 0;
    for (uint32_t i = 0; i < (sizeof(FlagsBlock) - 4u) / 4u; i++) x ^= w[i];
    return x ^ 0xF1A6u;
}

static FlagsBlock *flags_block(void) {
    return (FlagsBlock *)&s_memcard_buffer[MEMCARD_HEADER_SIZE + sizeof(GameSavePayload) + sizeof(OptionsBlock) + sizeof(InventoryBlock) +
                                           sizeof(SpawnBlock) + sizeof(ControlsBlock) + sizeof(CadernoBlock) + sizeof(VersaoBlock)];
}

_Static_assert(MEMCARD_HEADER_SIZE + sizeof(GameSavePayload) + sizeof(OptionsBlock) + sizeof(InventoryBlock) + sizeof(SpawnBlock) +
                   sizeof(ControlsBlock) + sizeof(CadernoBlock) + sizeof(VersaoBlock) + sizeof(FlagsBlock) <= MEMCARD_BLOCK_SIZE,
               "as flags não cabem no bloco do cartão");
_Static_assert(MEMCARD_HEADER_SIZE + sizeof(GameSavePayload) + sizeof(OptionsBlock) + sizeof(InventoryBlock) + sizeof(SpawnBlock) +
                   sizeof(ControlsBlock) + sizeof(CadernoBlock) + sizeof(VersaoBlock) + sizeof(FlagsBlock) <= MEMCARD_TRAILER_OFS,
               "P32: os blocos não podem chegar aos 16 bytes do fim (a sequência e o CRC32)");

/* CP5b (04/12/2026): os bytes do código do jogo (jogo_salvar/jogo_carregar) num bloco "JOGO" depois das flags; o save de
 * antes não tem o bloco e o jogo_carregar não é chamado */
typedef struct {
    uint32_t magic;    /* MEMCARD_JOGO_MAGIC */
    uint32_t version;  /* 1 */
    uint32_t tamanho;  /* os bytes que o jogo_salvar devolveu (até MEMCARD_JOGO_BYTES) */
    uint8_t dados[MEMCARD_JOGO_BYTES];
    uint32_t checksum; /* XOR das palavras anteriores ^ 0x10609 */
} JogoBlock;

static uint32_t jogo_checksum(const JogoBlock *b) {
    const uint32_t *w = (const uint32_t *)b;
    uint32_t x = 0;
    for (uint32_t i = 0; i < (sizeof(JogoBlock) - 4u) / 4u; i++) x ^= w[i];
    return x ^ 0x10609u;
}

static JogoBlock *jogo_block(void) {
    return (JogoBlock *)((uint8_t *)flags_block() + sizeof(FlagsBlock));
}

_Static_assert(MEMCARD_HEADER_SIZE + sizeof(GameSavePayload) + sizeof(OptionsBlock) + sizeof(InventoryBlock) + sizeof(SpawnBlock) +
                   sizeof(ControlsBlock) + sizeof(CadernoBlock) + sizeof(VersaoBlock) + sizeof(FlagsBlock) + sizeof(JogoBlock) <=
                   MEMCARD_TRAILER_OFS,
               "CP5b: o bloco do jogo não pode chegar aos 16 bytes do fim (a sequência e o CRC32)");

static uint32_t s_jogo_gravado;

static void jogo_montar(void) {
    JogoBlock *b = jogo_block();
    memset(b, 0, sizeof(*b));
    int n = jogo_salvar(b->dados, (int)MEMCARD_JOGO_BYTES);
    if (n < 0) n = 0;
    if (n > (int)MEMCARD_JOGO_BYTES) n = (int)MEMCARD_JOGO_BYTES;
    b->magic = MEMCARD_JOGO_MAGIC;
    b->version = 1u;
    b->tamanho = (uint32_t)n;
    b->checksum = jogo_checksum(b);
    s_jogo_gravado = (uint32_t)n;
}

uint32_t MemCard_JogoGravado(void) { return s_jogo_gravado; }

int MemCard_LoadJogo(void) {
    const JogoBlock *b = jogo_block();
    if (b->magic != MEMCARD_JOGO_MAGIC || b->version != 1u || b->tamanho > MEMCARD_JOGO_BYTES || jogo_checksum(b) != b->checksum) return -1;
    jogo_carregar(b->dados, (int)b->tamanho);
    return (int)b->tamanho;
}

bool MemCard_LoadScriptFlags(void) {
    const FlagsBlock *b = flags_block();
    uint32_t w[SCRIPT_FLAG_WORDS];
    Script_FlagWords(w); /* a palavra 0 (flags 1..32) já veio do payload */
    bool ok = b->magic == MEMCARD_FLAGS_MAGIC && b->version == 1u && flags_checksum(b) == b->checksum;
    for (uint32_t i = 1; i < SCRIPT_FLAG_WORDS; i++) w[i] = ok ? b->w[i - 1u] : 0u;
    Script_SetFlagWords(w);
    return ok;
}

/* FNV-1a das salas: o id, os limites, as portas e cada caixa de colisão (o que muda onde o jogador pode estar) */
static uint32_t fnv(uint32_t h, const void *p, uint32_t n) {
    const uint8_t *b = (const uint8_t *)p;
    for (uint32_t i = 0; i < n; i++) h = (h ^ b[i]) * 16777619u;
    return h;
}

uint32_t MemCard_Assinatura(void) {
    static uint32_t s_assin;
    if (s_assin) return s_assin;
    uint32_t h = 2166136261u;
    for (uint32_t i = 0; i < g_WorldRoomCount; i++) {
        const WorldRoom *r = &g_WorldRooms[i];
        h = fnv(h, &r->id, 4);
        if (r->aabbs && r->aabb_count) {
            h = fnv(h, &r->aabbs[0].min, 6);
            h = fnv(h, &r->aabbs[0].max, 6);
        }
        h = fnv(h, &r->portal_count, 4);
        for (uint32_t k = 0; r->colliders && k < r->collider_count; k++) h = fnv(h, &r->colliders[k], 12);
    }
    s_assin = h ? h : 1u;
    return s_assin;
}

bool MemCard_LoadVersao(uint32_t *conteudo, char *versao) {
    const VersaoBlock *b = versao_block();
    if (b->magic != MEMCARD_VERSAO_MAGIC || b->version != 1u || versao_checksum(b) != b->checksum) return false;
    if (conteudo) *conteudo = b->conteudo;
    if (versao) {
        memcpy(versao, b->versao, MEMCARD_VERSAO_LEN);
        versao[MEMCARD_VERSAO_LEN - 1] = 0;
    }
    return true;
}

/* uma posição boa: dentro dos limites da sala e fora das caixas (o raio do corpo, como o jogador anda) */
static int pos_ok(const RoomDefinition *room, int32_t x, int32_t y, int32_t z) {
    if (room->aabbs && room->aabb_count) {
        const RoomAABB *a = &room->aabbs[0];
        if (x < a->min.vx || x > a->max.vx || z < a->min.vz || z > a->max.vz) return 0;
    }
    return !Collision_Penetra(room, x, z, y, 256);
}

int MemCard_PosicaoSegura(const RoomDefinition *room, int32_t *x, int32_t *y, int32_t *z) {
    if (!room || pos_ok(room, *x, *y, *z)) return 0;
    for (uint32_t i = 0; i < g_WorldRoomCount; i++) {
        const WorldRoom *r = &g_WorldRooms[i];
        for (uint32_t k = 0; k < r->portal_count; k++) {
            const PortalDefinition *p = &r->portals[k];
            if (p->target_room_id != room->id || !pos_ok(room, p->spawn_point.vx, p->spawn_point.vy, p->spawn_point.vz)) continue;
            *x = p->spawn_point.vx;
            *y = p->spawn_point.vy;
            *z = p->spawn_point.vz;
            return 1;
        }
    }
    /* nenhuma porta chega aqui: o meio da sala, empurrado para fora das caixas */
    if (room->aabbs && room->aabb_count) {
        const RoomAABB *a = &room->aabbs[0];
        *x = (a->min.vx + a->max.vx) / 2;
        *z = (a->min.vz + a->max.vz) / 2;
        Collision_Resolve(room, x, z, *y, 256);
    }
    return 1;
}

bool MemCard_LoadCaderno(void) {
    const CadernoBlock *b = caderno_block();
    if (b->magic != MEMCARD_CADERNO_MAGIC || b->version != 1u || caderno_checksum(b) != b->checksum) return false;
    return Caderno_Carregar(&b->dados);
}

bool MemCard_LoadControls(void) {
    const ControlsBlock *b = controls_block();
    if (b->magic != MEMCARD_CONTROLS_MAGIC || b->version != 1u || controls_checksum(b) != b->checksum || !Input_SetRemap(b->botoes)) {
        Input_ResetBindings();
        return false;
    }
    g_Lang = b->idioma == LANG_EN && g_LangEnCount > 0u ? LANG_EN : LANG_PT; /* E3 */
    Vibra_Ligar(b->vibra == 1u);                                             /* C1 */
    return true;
}

bool MemCard_LoadInventory(void) {
    const InventoryBlock *b = inventory_block();
    if (b->magic != MEMCARD_INVENTORY_MAGIC || b->version != 1u || inventory_checksum(b) != b->checksum) return false;
    Inventory_Set(b->count);
    return true;
}

bool MemCard_LoadOptions(struct Options *out) {
    const OptionsBlock *b = options_block();
    if (!out || b->magic != MEMCARD_OPTIONS_MAGIC || b->version != 1u || options_checksum(b) != b->checksum) return false;
    *out = b->opts;
    Options_Clamp(out);
    return true;
}

/* DT-423: o passo da última gravação que falhou (2 = criar, 3 = abrir depois de criar, 4 = o write) e o que a BIOS
 * devolveu nele */
static int s_fail_step, s_fail_value;

static int save_fail(int step, int value) {
    s_fail_step = step;
    s_fail_value = value;
    return MEMCARD_STATUS_WRITE_ERROR;
}

void MemCard_LastFailure(int *step, int *value) {
    if (step) *step = s_fail_step;
    if (value) *value = s_fail_value;
}

/* monta o bloco do save em s_memcard_buffer (o "SC", o payload e os blocos; o fim do P32 vem depois) */
static void build_block(const GameSavePayload *data) {
    memset(s_memcard_buffer, 0, MEMCARD_BLOCK_SIZE);
    memcpy(s_memcard_buffer, g_SaveMcHeader, MEMCARD_HEADER_SIZE);
    GameSavePayload *dest = (GameSavePayload *)&s_memcard_buffer[MEMCARD_HEADER_SIZE];
    *dest = *data;
    dest->magic = MEMCARD_GAME_MAGIC;
    dest->checksum = MemCard_CalculateChecksum(dest);
    OptionsBlock *ob = options_block();
    ob->magic = MEMCARD_OPTIONS_MAGIC;
    ob->version = 1u;
    ob->opts = g_Options;
    ob->checksum = options_checksum(ob);
    /* as quantidades de agora (cada save leva o inventário inteiro, com o checksum refeito) */
    InventoryBlock *ib = inventory_block();
    ib->magic = MEMCARD_INVENTORY_MAGIC;
    ib->version = 1u;
    Inventory_Get(ib->count);
    ib->checksum = inventory_checksum(ib);
    /* os spawns "uma vez só" já vencidos (item 48d) */
    SpawnBlock *sb = spawn_block();
    sb->magic = MEMCARD_SPAWN_MAGIC;
    sb->version = 1u;
    Combat_SpawnBits(sb->bits);
    sb->checksum = spawn_checksum(sb);
    /* os botões trocados nas Opções (C2) */
    ControlsBlock *cb = controls_block();
    cb->magic = MEMCARD_CONTROLS_MAGIC;
    cb->version = 1u;
    Input_GetRemap(cb->botoes);
    cb->idioma = g_Lang;
    cb->vibra = Vibra_Ligada() ? 1u : 0u;
    cb->checksum = controls_checksum(cb);
    CadernoBlock *kb = caderno_block(); /* G9 */
    kb->magic = MEMCARD_CADERNO_MAGIC;
    kb->version = 1u;
    kb->dados = *Caderno_Dados();
    kb->checksum = caderno_checksum(kb);
    VersaoBlock *vb = versao_block(); /* H4 */
    vb->magic = MEMCARD_VERSAO_MAGIC;
    vb->version = 1u;
    vb->conteudo = MemCard_Assinatura();
    for (uint32_t i = 0; i < MEMCARD_VERSAO_LEN - 1u && JOGO_VERSAO[i]; i++) vb->versao[i] = JOGO_VERSAO[i]; /* o resto já é zero */
    vb->checksum = versao_checksum(vb);
    FlagsBlock *fb = flags_block(); /* 30/10 */
    uint32_t fw[SCRIPT_FLAG_WORDS];
    Script_FlagWords(fw);
    fb->magic = MEMCARD_FLAGS_MAGIC;
    fb->version = 1u;
    for (uint32_t i = 1; i < SCRIPT_FLAG_WORDS; i++) fb->w[i - 1u] = fw[i];
    fb->checksum = flags_checksum(fb);
    jogo_montar(); /* CP5b */
}

/* P32: grava o bloco montado em s_memcard_buffer na cópia (cria o arquivo de 1 bloco se ainda não existe) */
static int write_copy(int slot, char copia) {
#ifdef __mips__
    char path[40];
    BuildPath(path, sizeof(path), slot, copia);
    int fd = open(path, BIOS_FWRITE);
    if (fd < 0) {
        /* arquivo ainda não existe: cria com 1 bloco */
        fd = open(path, BIOS_FCREAT | (1 << 16));
        if (fd < 0) return save_fail(2, fd);
        close(fd);
        fd = open(path, BIOS_FWRITE);
        if (fd < 0) return save_fail(3, fd);
    }
    int written = write(fd, s_memcard_buffer, MEMCARD_BLOCK_SIZE);
    close(fd);
    return (written == MEMCARD_BLOCK_SIZE) ? MEMCARD_STATUS_OK : save_fail(4, written);
#else
    (void)slot;
    memcpy(s_host_card[copia == 'B'], s_memcard_buffer, MEMCARD_BLOCK_SIZE);
    s_host_has_file[copia == 'B'] = true;
    return MEMCARD_STATUS_OK;
#endif
}

/* P32: lê a cópia inteira para s_memcard_buffer */
static int read_copy(int slot, char copia) {
#ifdef __mips__
    char path[40];
    BuildPath(path, sizeof(path), slot, copia);
    int fd = open(path, BIOS_FREAD);
    if (fd < 0) return MEMCARD_STATUS_FILE_NOT_FOUND;
    int got = read(fd, s_memcard_buffer, MEMCARD_BLOCK_SIZE);
    close(fd);
    return got == MEMCARD_BLOCK_SIZE ? MEMCARD_STATUS_OK : MEMCARD_STATUS_CORRUPTED;
#else
    (void)slot;
    if (!s_host_has_file[copia == 'B']) return MEMCARD_STATUS_FILE_NOT_FOUND;
    memcpy(s_memcard_buffer, s_host_card[copia == 'B'], MEMCARD_BLOCK_SIZE);
    return MEMCARD_STATUS_OK;
#endif
}

/* P32: a sequência do bloco em s_memcard_buffer se ele vale (o "SC", o payload com o XOR e, no formato novo, o CRC32 do
 * bloco inteiro); 0 = um save de antes (sem o fim novo) que vale; -1 = estragado */
static int32_t block_seq(void) {
    if (s_memcard_buffer[0] != 'S' || s_memcard_buffer[1] != 'C') return -1;
    const GameSavePayload *src = (const GameSavePayload *)&s_memcard_buffer[MEMCARD_HEADER_SIZE];
    if (src->magic != MEMCARD_GAME_MAGIC || MemCard_CalculateChecksum(src) != src->checksum) return -1;
    const SaveTrailer *t = (const SaveTrailer *)&s_memcard_buffer[MEMCARD_TRAILER_OFS];
    if (t->magic != MEMCARD_TRAILER_MAGIC) return 0;
    if (t->size != MEMCARD_TRAILER_OFS || t->seq == 0u || t->seq > 0x7FFFFFFFu ||
        MemCard_Crc32(s_memcard_buffer, MEMCARD_TRAILER_OFS) != t->crc32)
        return -1;
    return (int32_t)t->seq;
}

/* P32: a sequência da cópia (-1 = não existe ou estragada); *existe diz se o arquivo estava lá */
static int32_t copy_seq(int slot, char copia, bool *existe) {
    int r = read_copy(slot, copia);
    if (existe) *existe = r != MEMCARD_STATUS_FILE_NOT_FOUND;
    return r == MEMCARD_STATUS_OK ? block_seq() : -1;
}

/* P32: só a sequência do fim do bloco, lendo o último setor (o cartão lê de 128 em 128 bytes; o bloco inteiro custa ~1 s
 * na BIOS, um setor ~1/64 disso). Não confere o CRC: serve para escolher a cópia que recebe o save e a ordem da carga.
 * -1 = a cópia não existe; 0 = sem o fim novo (o save de antes, ou estragado no fim); senão, a sequência. */
static uint8_t s_setor[128] ALIGN4;
static int32_t trailer_seq(int slot, char copia) {
#ifdef __mips__
    char path[40];
    BuildPath(path, sizeof(path), slot, copia);
    int fd = open(path, BIOS_FREAD);
    if (fd < 0) return -1;
    bool lido = lseek(fd, MEMCARD_BLOCK_SIZE - sizeof(s_setor), SEEK_SET) >= 0 && read(fd, s_setor, sizeof(s_setor)) == (int)sizeof(s_setor);
    close(fd);
    if (!lido) return 0;
#else
    (void)slot;
    if (!s_host_has_file[copia == 'B']) return -1;
    memcpy(s_setor, &s_host_card[copia == 'B'][MEMCARD_BLOCK_SIZE - sizeof(s_setor)], sizeof(s_setor));
#endif
    const SaveTrailer *t = (const SaveTrailer *)&s_setor[sizeof(s_setor) - sizeof(SaveTrailer)];
    if (t->magic != MEMCARD_TRAILER_MAGIC || t->size != MEMCARD_TRAILER_OFS || t->seq == 0u || t->seq > 0x7FFFFFFFu) return 0;
    return (int32_t)t->seq;
}

static char s_copia_carregada = 'A'; /* a cópia que a última carga usou (o autoteste estraga essa) */
char MemCard_CopiaCarregada(void) { return s_copia_carregada; }

static int MemCard_SaveGameRaw(int slot, const GameSavePayload *data) {
    if (!data || (slot != MEMCARD_SLOT_0 && slot != MEMCARD_SLOT_1)) {
        return MEMCARD_STATUS_WRITE_ERROR;
    }
    /* P32: a cópia que falta, a sem o fim novo ou a mais velha recebe esta gravação, com a sequência seguinte. Só o último
     * setor de cada uma (não os 2 blocos inteiros): o save custa os 2 setores, a gravação e a releitura que confere. */
    int32_t sa = trailer_seq(slot, 'A'), sb = trailer_seq(slot, 'B');
    uint32_t seq = (uint32_t)(sa > sb ? sa : sb) + 1u;
    if ((int32_t)seq < 1) seq = 1u;
    char alvo = sa < 0 ? 'A' : sb < 0 ? 'B' : (sa <= sb ? 'A' : 'B');
    build_block(data);
    SaveTrailer *t = (SaveTrailer *)&s_memcard_buffer[MEMCARD_TRAILER_OFS];
    t->magic = MEMCARD_TRAILER_MAGIC;
    t->seq = seq;
    t->size = MEMCARD_TRAILER_OFS;
    t->crc32 = MemCard_Crc32(s_memcard_buffer, MEMCARD_TRAILER_OFS);
    int r = write_copy(slot, alvo);
    if (r != MEMCARD_STATUS_OK && alvo == 'B' && s_fail_step == 2) {
        /* sem espaço no cartão para a cópia B: grava na A, como antes (melhor uma cópia que nenhuma) */
        alvo = 'A';
        r = write_copy(slot, alvo);
    }
    if (r != MEMCARD_STATUS_OK) return r;
    /* a gravação só "existe" depois de relida e conferida; se falhar, a outra cópia continua valendo */
    return copy_seq(slot, alvo, NULL) == (int32_t)seq ? MEMCARD_STATUS_OK : save_fail(5, 0);
}

static int MemCard_LoadGameRaw(int slot, GameSavePayload *out_data) {
    s_copia_recuperada = false;
    if (!out_data || (slot != MEMCARD_SLOT_0 && slot != MEMCARD_SLOT_1)) {
        return MEMCARD_STATUS_FILE_NOT_FOUND;
    }
    /* P32: a cópia válida de maior sequência (o save de antes conta como a A, sequência 0). As duas são lidas inteiras (o
     * CRC de cada uma diz se a última gravação foi interrompida), a provável vencedora por último, pelo fim de cada uma:
     * assim ela já fica no buffer para os outros blocos (opções, inventário, flags) e não é lida de novo. */
    char ultima = trailer_seq(slot, 'B') > trailer_seq(slot, 'A') ? 'B' : 'A';
    char primeira = ultima == 'A' ? 'B' : 'A';
    bool e1, e2;
    int32_t s1 = copy_seq(slot, primeira, &e1), s2 = copy_seq(slot, ultima, &e2);
    if (s1 < 0 && s2 < 0) return (e1 || e2) ? MEMCARD_STATUS_CORRUPTED : MEMCARD_STATUS_FILE_NOT_FOUND;
    char qual = s1 > s2 ? primeira : ultima;
    /* a outra existe e está estragada: a última gravação foi interrompida; o jogador é avisado */
    s_copia_recuperada = qual == ultima ? (e1 && s1 < 0) : (e2 && s2 < 0);
    if (qual != ultima && copy_seq(slot, qual, NULL) != s1) return MEMCARD_STATUS_CORRUPTED; /* o buffer tinha a outra: relê */
    s_copia_carregada = qual;
    *out_data = *(const GameSavePayload *)&s_memcard_buffer[MEMCARD_HEADER_SIZE];
    return MEMCARD_STATUS_OK;
}

/* P32 (autoteste): estraga a cópia (a metade de trás do bloco zerada, como uma gravação interrompida no meio) */
int MemCard_EstragarCopia(int slot, char copia) {
    MemCard_BiosBegin();
    int r = read_copy(slot, copia);
    if (r == MEMCARD_STATUS_OK) {
        memset(&s_memcard_buffer[MEMCARD_BLOCK_SIZE / 2], 0, MEMCARD_BLOCK_SIZE / 2);
        s_memcard_buffer[MEMCARD_HEADER_SIZE] ^= 0xFFu; /* e o payload, para o save de antes também cair */
        r = write_copy(slot, copia);
    }
    MemCard_BiosEnd();
    return r;
}

/* gravar e ler com o kernel no controle das interrupções (DT-423) */
/*
 * 25/10: um arquivo qualquer de 1 bloco (8192 bytes, com o cabeçalho "SC" já nos dados) no cartão da porta 1, com o
 * kernel no controle (DT-423): o diário de testes (diario.c). nome sem o "bu00:"; data alinhado em 4 bytes.
 */
int MemCard_WriteBlock(const char *nome, const uint8_t *data) {
#ifdef __mips__
    char path[40] = "bu00:";
    size_t n = 5;
    for (size_t i = 0; nome[i] && n + 1 < sizeof(path); i++) path[n++] = nome[i];
    path[n] = '\0';
    MemCard_BiosBegin();
    int fd = open(path, BIOS_FWRITE);
    if (fd < 0) {
        fd = open(path, BIOS_FCREAT | (1 << 16));
        if (fd >= 0) {
            close(fd);
            fd = open(path, BIOS_FWRITE);
        }
    }
    int written = fd >= 0 ? write(fd, data, MEMCARD_BLOCK_SIZE) : fd;
    if (fd >= 0) close(fd);
    MemCard_BiosEnd();
    return written == MEMCARD_BLOCK_SIZE ? MEMCARD_STATUS_OK : MEMCARD_STATUS_WRITE_ERROR;
#else
    (void)nome;
    (void)data;
    return MEMCARD_STATUS_WRITE_ERROR;
#endif
}

int MemCard_ReadBlock(const char *nome, uint8_t *out) {
#ifdef __mips__
    char path[40] = "bu00:";
    size_t n = 5;
    for (size_t i = 0; nome[i] && n + 1 < sizeof(path); i++) path[n++] = nome[i];
    path[n] = '\0';
    MemCard_BiosBegin();
    int fd = open(path, BIOS_FREAD);
    int got = fd >= 0 ? read(fd, out, MEMCARD_BLOCK_SIZE) : fd;
    if (fd >= 0) close(fd);
    MemCard_BiosEnd();
    return got == MEMCARD_BLOCK_SIZE ? MEMCARD_STATUS_OK : MEMCARD_STATUS_FILE_NOT_FOUND;
#else
    (void)nome;
    (void)out;
    return MEMCARD_STATUS_FILE_NOT_FOUND;
#endif
}

int MemCard_SaveGame(int slot, const GameSavePayload *data) {
    MemCard_BiosBegin();
    int r = MemCard_SaveGameRaw(slot, data);
    MemCard_BiosEnd();
    return r;
}

int MemCard_LoadGame(int slot, GameSavePayload *out_data) {
    MemCard_BiosBegin();
    int r = MemCard_LoadGameRaw(slot, out_data);
    MemCard_BiosEnd();
    return r;
}
