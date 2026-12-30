/*
 * VM DE SCRIPTS (ver script_vm.h). Bytecode pequeno (instruções de 1 byte + argumentos little-endian), threads
 * cooperativas (cada uma roda até esperar), fila de eventos FIFO. Tudo estático: 4 linhas, 16 eventos na fila.
 */
#include "script_vm.h"
#include "screen_config.h"
#include "interaction.h"
#include "enigma.h"
#include "sound_bank.h"
#include "music.h"
#include "cutscene.h"
#include "cutscene_data.h"
#include "room_state.h"
#include "sprite3d.h"
#include "screen_fx.h"
#include "weather.h"
#include "inventory.h"
#include "game_combat.h"
#include "arsenal.h"
#include "combate_extra.h"
#include "coop2p.h"
#include "rpg_loja.h"
#include "motor2d.h"
#include "scene_manager.h"
#include <stdio.h>
#include <string.h>

enum {
    OP_FIM = 0, OP_ESPERAR = 1, OP_MENSAGEM = 2, OP_SOM = 3, OP_MUSICA = 4, OP_ESCURECER = 5, OP_LIGAR_FLAG = 6,
    OP_DESLIGAR_FLAG = 7, OP_PULAR_SE_NAO_FLAG = 8, OP_PULAR_SE_NAO_ITEM = 9, OP_PULAR = 10, OP_DAR_ITEM = 11,
    OP_TIRAR_ITEM = 12, OP_EMITIR = 13, OP_CENA = 14, OP_TELEPORTAR = 15, OP_TREMER = 16,
    OP_OBJETO = 17, OP_GIRAR = 18, OP_LUZ = 19, /* 22/10: esconder/mostrar, girar, apagar_luz/acender_luz (room_state.c) */
    OP_EXPRESSAO = 20,                          /* 22/10: a expressão do rosto do jogador (DT-312) */
    OP_VIRAR_SPRITE = 21,                       /* 23/10: a frente de um sprite da sala (DT-340): u8 n (1..), i16 graus */
    OP_RELAMPAGO = 22,                          /* 23/10: o clarão (item 58, 1c): u8 quadros, u8 força */
    OP_RASTRO = 23, OP_DISTORCER = 24,
    OP_CLIMA = 25,
    OP_FINAL = 31, OP_TERMINAR = 32,            /* 25/10: os 3 finais (main.c lê pelo Script_EndingChoice) */
    OP_PELE = 33,                               /* 29/10: a variação da pele: u16 o personagem, u16 a variação ("" = a original) */
    OP_QUEIMAR = 34,                            /* 29/10: os inimigos vivos da sala pegam fogo: u8 os segundos até morrer */
    OP_ESCOLHA = 35,                            /* 03/12 (EF59): u8 a 1ª flag, u8 n (2..3), n × u16 as opções; a escolha k liga a flag+k-1 */
    OP_RETRATO = 36,                            /* 04/12 (EF59): u8 o atlas de sprites (1..8; 0 tira), u8 o quadro */
    OP_SALVAR = 37,                             /* 04/12 (EF58): o autosave (o main.c grava pelo Script_TakeSalvar) */
    OP_FALAR = 38,                              /* u8 timbre (VOZ_HOMEM..VOZ_RADIO ou 255), u8 n (1..3), n * u16 linhas */
    OP_ENIGMA = 39,                             /* u8 tipo (0..6), u8 flag_ok, u8 item_ok, u16 titulo, u16 dados, u16 dica */
    OP_ENIGMA_TEX = 40,                         /* u16 caminho TIM no CD para o proximo OP_ENIGMA */
    OP_DAR_OURO = 41,                           /* i16 ouro (+/-) */
    OP_DAR_XP = 42,                             /* u16 xp */
    OP_ABRIR_LOJA = 43,                         /* u8 id_loja */
    OP_BATALHA_TURNO = 44,                      /* u8 template_inimigo, u8 flag_vitoria */
    OP_CHEFE = 45,                              /* u8 enemy_idx, u16 nome_str */
    OP_COOP2P = 46,                             /* u8 mode (0=off, 1=coop, 2=versus) */
    OP_ABRIR_INV = 47,                          /* abre tela de inventario visual */
    OP_MODO_2D = 48,                            /* u8 mode (0=off,1=plataforma,2=luta2d), u8 win_flag */
    OP_MATAR_INIMIGOS = 29, OP_FERIR = 30,      /* 25/10: a explosão e o tempo que acaba (game_combat.c) */
    OP_CURAR = 28,                              /* 25/10: u8 a vida somada (game_combat.c) */
    OP_SOMAR_ITEM = 27,                         /* 25/10: dar_item N Q: u8 item, u8 quantidade (inventory.c) */
    OP_RAIO = 26,                               /* 24/10: item 61b: u16 metros, u8 força */                              /* 24/10: item 61a: u8 tipo, u8 intensidade (255 = a da sala) */          /* 23/10: item 58, 2a/2b: u16 quadros (e u8 força na distorção) */
};

typedef struct {
    bool active;
    uint8_t waiting_msg;    /* esperando a mensagem fechar */
    uint8_t waiting_enigma; /* esperando o puzzle interativo fechar */
    uint8_t escolha_flag;   /* EF59: a 1ª flag da escolha aberta (0 = a mensagem não é escolha) */
    uint8_t enigma_flag;    /* flag ligada ao resolver o puzzle */
    uint8_t enigma_item;    /* item concedido ao resolver o puzzle */
    uint32_t pc;
    uint32_t wait;          /* quadros de vídeo */
} ScriptThread;

static ScriptThread s_threads[SCRIPT_MAX_THREADS];
static struct { uint16_t event, arg; } s_queue[SCRIPT_QUEUE_SIZE];
static uint32_t s_q_head, s_q_count;
static uint32_t s_flags[SCRIPT_FLAG_WORDS]; /* 30/10: as flags 1..255 (bit (n-1) & 31 da palavra (n-1) >> 5) */
static int32_t s_fade, s_fade_step;   /* 0..255 * 16 (sub-passo) e o passo por quadro */
static bool s_tp;
static bool s_salvar; /* EF58: o "salvar" do roteiro, à espera do main.c */
static uint8_t s_ending;   /* 25/10: o final escolhido (0 = o do roteiro) */
static bool s_end_now;    /* 25/10: "terminar" */
static int32_t s_tp_x, s_tp_z;
static int32_t s_shake;   /* trauma pedido pelo "tremer" (Q12), somado até o main pegar */
static const char *s_expr; /* a expressão pedida pelo "expressao" (o nome), até o main pegar */
static const char *s_msg[3];

/*
 * O bytecode em uso: o do build (scripts_data.c) ou, na atualização ao vivo (PS1_HOTRELOAD), o que o Studio mandou em
 * EVENTOS.BIN (Script_LoadBlob). Formato do arquivo (ScriptCompiler.Blob): "PSCR", versão 1, quantos "quando", tamanho
 * do código, quantos textos; os "quando" (evento, argumento, onde começa); o código; os textos terminados em 0.
 */
#ifdef PS1_HOTRELOAD
#define SCRIPT_BLOB_MAX (24 * 1024)
#define SCRIPT_BLOB_HANDLERS 64
#define SCRIPT_BLOB_STRINGS 128
static uint8_t s_blob[SCRIPT_BLOB_MAX] __attribute__((aligned(4)));
static ScriptHandler s_bhandlers[SCRIPT_BLOB_HANDLERS];
static const char *s_bstrings[SCRIPT_BLOB_STRINGS];
static const uint8_t *s_bcode;
static uint32_t s_bcode_size, s_bhandler_count;
static bool s_use_blob;
#define CODE (s_use_blob ? s_bcode : g_ScriptCode)
#define CODE_SIZE (s_use_blob ? s_bcode_size : g_ScriptCodeSize)
#define STRINGS (s_use_blob ? s_bstrings : g_ScriptStrings)
#define HANDLERS (s_use_blob ? s_bhandlers : g_ScriptHandlers)
#define HANDLER_COUNT (s_use_blob ? s_bhandler_count : g_ScriptHandlerCount)
/* AU4 (PS1-A04-ERR-002): o índice do texto conferido no arquivo ao vivo (o do build sai do compilador já conferido) */
#define STRING_COUNT (s_use_blob ? s_bstring_count : 0x10000u)

static uint32_t rd32le(const uint8_t *p) { return (uint32_t)p[0] | (uint32_t)p[1] << 8 | (uint32_t)p[2] << 16 | (uint32_t)p[3] << 24; }

static uint32_t s_bstring_count;

int Script_LoadBlob(const uint8_t *data, uint32_t bytes) {
    if (bytes < 16 || bytes > SCRIPT_BLOB_MAX || memcmp(data, "PSCR", 4) != 0 || data[4] != 1) return 0;
    uint32_t hc = (uint32_t)data[6] | (uint32_t)data[7] << 8, cs = rd32le(data + 8), sc = (uint32_t)data[12] | (uint32_t)data[13] << 8;
    uint32_t pos = 16 + hc * 8u;
    if (hc > SCRIPT_BLOB_HANDLERS || sc > SCRIPT_BLOB_STRINGS || cs > bytes || pos + cs > bytes) return 0;
    /* AU4 (16/11/2026, PS1-A04-ERR-004): os textos conferidos no arquivo novo ANTES de copiar: antes a cópia vinha
     * primeiro, e um arquivo cortado nos textos devolvia 0 depois de já ter escrito por cima do código que estava
     * rodando (o s_blob do arquivo anterior) */
    {
        uint32_t q = pos + ((cs + 3u) & ~3u);
        for (uint32_t i = 0; i < sc; i++) {
            if (q >= bytes) return 0;
            while (q < bytes && data[q]) q++;
            if (q >= bytes) return 0; /* o texto sem o 0 do fim */
            q++;
        }
    }
    memcpy(s_blob, data, bytes);
    for (uint32_t i = 0; i < hc; i++) {
        const uint8_t *h = s_blob + 16 + i * 8u;
        s_bhandlers[i].event = (uint16_t)(h[0] | h[1] << 8);
        s_bhandlers[i].arg = (uint16_t)(h[2] | h[3] << 8);
        s_bhandlers[i].offset = rd32le(h + 4);
    }
    s_bcode = s_blob + pos;
    pos += (cs + 3u) & ~3u;
    for (uint32_t i = 0; i < sc; i++) {
        if (pos >= bytes) return 0;
        s_bstrings[i] = (const char *)(s_blob + pos);
        while (pos < bytes && s_blob[pos]) pos++;
        pos++;
    }
    s_bcode_size = cs;
    s_bhandler_count = hc;
    s_bstring_count = sc;
    s_use_blob = true;
    memset(s_threads, 0, sizeof(s_threads)); /* os "quando" que estavam rodando apontavam para o código antigo */
    s_q_head = s_q_count = 0;
    return 1;
}
#else
#define CODE g_ScriptCode
#define CODE_SIZE g_ScriptCodeSize
#define STRINGS g_ScriptStrings
#define HANDLERS g_ScriptHandlers
#define HANDLER_COUNT g_ScriptHandlerCount
#define STRING_COUNT 0x10000u

int Script_LoadBlob(const uint8_t *data, uint32_t bytes) {
    (void)data;
    (void)bytes;
    return 0;
}
#endif

/*
 * P34 (14/11/2026): as áreas de evento. Um bit de "estava dentro" e os quadros desde a entrada por área (sem malloc), e
 * o bit das "uma vez" que já aconteceram (o jogo inteiro). A tabela do roteiro é por símbolo fraco: as engines dos
 * outros jogos (as cópias do P07) e o roteiro sem áreas compilam sem ela.
 */
extern const ScriptArea g_ScriptAreas[] __attribute__((weak));
extern const uint32_t g_ScriptAreaCount __attribute__((weak));
static uint32_t s_area_dentro, s_area_feita;
static uint16_t s_area_quadros[SCRIPT_AREAS_MAX];

void Script_AreasZerar(void) {
    s_area_dentro = s_area_feita = 0;
    memset(s_area_quadros, 0, sizeof(s_area_quadros));
}

void Script_AreasCom(const ScriptArea *areas, uint32_t n, uint16_t room, int32_t x, int32_t z, ScriptAreaEvento postar) {
    if (!areas) return;
    if (n > SCRIPT_AREAS_MAX) n = SCRIPT_AREAS_MAX;
    for (uint32_t i = 0; i < n; i++) {
        const ScriptArea *a = &areas[i];
        uint32_t bit = 1u << i;
        int d = a->room == room && x >= a->x0 && x <= a->x1 && z >= a->z0 && z <= a->z1;
        if (d && !(s_area_dentro & bit)) {
            if (a->uma_vez && (s_area_feita & bit)) continue; /* já aconteceu: fica de fora (sem ficar nem sair) */
            s_area_dentro |= bit;
            s_area_feita |= bit;
            s_area_quadros[i] = 0;
            postar(SCRIPT_EV_AREA_ENTRAR, a->id);
        } else if (d) {
            s_area_quadros[i]++;
            if (a->cada && s_area_quadros[i] % a->cada == 0) postar(SCRIPT_EV_AREA_FICAR, a->id);
        } else if (s_area_dentro & bit) {
            s_area_dentro &= ~bit;
            postar(SCRIPT_EV_AREA_SAIR, a->id);
        }
    }
}

static void PostarArea(uint16_t evento, uint16_t area) { Script_Post(evento, area); }

void Script_Areas(uint16_t room, int32_t x, int32_t z) {
    if (&g_ScriptAreaCount == 0 || g_ScriptAreaCount == 0) return;
    Script_AreasCom(g_ScriptAreas, g_ScriptAreaCount, room, x, z, PostarArea);
}

void Script_NewGame(void) {
    Script_AreasZerar(); /* P34 */
    memset(s_threads, 0, sizeof(s_threads));
    s_q_head = s_q_count = 0;
    memset(s_flags, 0, sizeof(s_flags));
    s_fade = s_fade_step = 0;
    s_tp = false;
    s_salvar = false;
    s_shake = 0;
    s_ending = 0;
    s_end_now = false;
}

uint8_t Script_EndingChoice(void) { return s_ending; }

bool Script_TakeEndNow(void) {
    bool r = s_end_now;
    s_end_now = false;
    return r;
}

void Script_Post(uint16_t event, uint16_t arg) {
    if (s_q_count >= SCRIPT_QUEUE_SIZE) return;
    s_queue[(s_q_head + s_q_count) % SCRIPT_QUEUE_SIZE].event = event;
    s_queue[(s_q_head + s_q_count) % SCRIPT_QUEUE_SIZE].arg = arg;
    s_q_count++;
}

uint32_t Script_Flags(void) { return s_flags[0]; }
void Script_SetFlags(uint32_t flags) { s_flags[0] = flags; }
void Script_FlagWords(uint32_t out[SCRIPT_FLAG_WORDS]) { memcpy(out, s_flags, sizeof(s_flags)); }
void Script_SetFlagWords(const uint32_t in[SCRIPT_FLAG_WORDS]) { memcpy(s_flags, in, sizeof(s_flags)); }
bool Script_Flag(uint32_t n) { return n >= 1 && n <= SCRIPT_MAX_FLAGS && (s_flags[(n - 1u) >> 5] & (1u << ((n - 1u) & 31u))); }

static void flag_set(uint32_t n, bool on) {
    if (n < 1 || n > SCRIPT_MAX_FLAGS) return;
    uint32_t b = 1u << ((n - 1u) & 31u);
    if (on) s_flags[(n - 1u) >> 5] |= b;
    else s_flags[(n - 1u) >> 5] &= ~b;
}
void Script_AplicarEscolha(uint32_t flag, uint32_t escolha) {
    if (escolha >= 1 && escolha <= 3) flag_set(flag + escolha - 1u, true);
}

uint8_t Script_FadeLevel(void) { return (uint8_t)(s_fade >> 4); }

uint32_t Script_Running(void) {
    uint32_t n = 0;
    for (int i = 0; i < SCRIPT_MAX_THREADS; i++) n += s_threads[i].active ? 1u : 0u;
    return n;
}

bool Script_TakeSalvar(void) {
    bool s = s_salvar;
    s_salvar = false;
    return s;
}

bool Script_TakeTeleport(int32_t *x, int32_t *z) {
    if (!s_tp) return false;
    s_tp = false;
    *x = s_tp_x;
    *z = s_tp_z;
    return true;
}

const char *Script_TakeExpression(void) {
    const char *e = s_expr;
    s_expr = NULL;
    return e;
}

int32_t Script_TakeShake(void) {
    int32_t q = s_shake;
    s_shake = 0;
    return q;
}

static void start(uint32_t offset) {
    for (int i = 0; i < SCRIPT_MAX_THREADS; i++) {
        if (s_threads[i].active) continue;
        s_threads[i].active = true;
        s_threads[i].pc = offset;
        s_threads[i].wait = 0;
        s_threads[i].waiting_msg = 0;
        s_threads[i].escolha_flag = 0;
        return;
    }
    printf("PS1ENGINE:SCRIPT aviso: 4 linhas ja rodando, evento descartado\n");
}

/*
 * AU4 (16/11/2026, PS1-A04-ERR-001): o tamanho de cada instrução (o código e os argumentos), para conferir que ela
 * cabe no código antes de ler os argumentos. Antes só o byte da instrução era conferido (t->pc < CODE_SIZE): uma
 * instrução cortada no fim lia além do código. 0 = instrução que não existe (cai no "instrucao invalida"); a
 * "mensagem" tem o tamanho variável (2 + 2 por linha) e é conferida no próprio caso.
 */
static const uint8_t s_op_len[49] = {
    [OP_ESCOLHA] = 3, /* + 2 por opção, conferido no próprio caso */
    [OP_RETRATO] = 3, [OP_SALVAR] = 1, [OP_FALAR] = 3, [OP_ENIGMA] = 10, [OP_ENIGMA_TEX] = 3,
    [OP_DAR_OURO] = 3, [OP_DAR_XP] = 3, [OP_ABRIR_LOJA] = 2, [OP_BATALHA_TURNO] = 3, [OP_CHEFE] = 4, [OP_COOP2P] = 2, [OP_ABRIR_INV] = 1, [OP_MODO_2D] = 3,
    [OP_FIM] = 1, [OP_ESPERAR] = 3, [OP_MENSAGEM] = 2, [OP_SOM] = 3, [OP_MUSICA] = 2, [OP_ESCURECER] = 3,
    [OP_LIGAR_FLAG] = 2, [OP_DESLIGAR_FLAG] = 2, [OP_PULAR_SE_NAO_FLAG] = 4, [OP_PULAR_SE_NAO_ITEM] = 4, [OP_PULAR] = 3,
    [OP_DAR_ITEM] = 2, [OP_TIRAR_ITEM] = 2, [OP_EMITIR] = 3, [OP_CENA] = 3, [OP_TELEPORTAR] = 9, [OP_TREMER] = 3,
    [OP_OBJETO] = 8, [OP_GIRAR] = 11, [OP_LUZ] = 5, [OP_EXPRESSAO] = 3, [OP_VIRAR_SPRITE] = 4, [OP_RELAMPAGO] = 3,
    [OP_RASTRO] = 3, [OP_DISTORCER] = 4, [OP_CLIMA] = 3, [OP_RAIO] = 4, [OP_SOMAR_ITEM] = 3, [OP_CURAR] = 2,
    [OP_MATAR_INIMIGOS] = 1, [OP_FERIR] = 2, [OP_FINAL] = 2, [OP_TERMINAR] = 1, [OP_PELE] = 5, [OP_QUEIMAR] = 2,
};

/* AU4 (PS1-A04-ERR-003): o bit do item n (1 a 32); fora disso, nenhum (antes 1u << (n - 1) com n = 0 deslocava
 * 0xFFFFFFFF bits, o que é indefinido no C, e n > 32 também) */
static uint32_t item_bit(uint32_t n) { return (n >= 1u && n <= 32u) ? (1u << (n - 1u)) : 0u; }

static uint16_t rd16(uint32_t pc) { return (uint16_t)(CODE[pc] | (CODE[pc + 1] << 8)); }

/* AU4 (PS1-A04-ERR-002): o texto i do roteiro; fora da tabela (só possível no arquivo ao vivo), o texto vazio */
static const char *texto(uint32_t i) { return i < STRING_COUNT ? STRINGS[i] : ""; }
static int32_t rd32(uint32_t pc) {
    return (int32_t)((uint32_t)CODE[pc] | ((uint32_t)CODE[pc + 1] << 8) | ((uint32_t)CODE[pc + 2] << 16) |
                     ((uint32_t)CODE[pc + 3] << 24));
}

/* roda a linha até ela esperar ou acabar (no máximo 64 instruções por quadro: um laço errado não trava o jogo) */
static uint32_t run(ScriptThread *t) {
    uint32_t ops = 0;
    while (t->active && ops < 64u) {
        if (t->pc >= CODE_SIZE) {
            t->active = false;
            break;
        }
        uint8_t op = CODE[t->pc];
        ops++;
        /* AU4 (PS1-A04-ERR-001): a instrução inteira cabe no código */
        uint32_t len = op < sizeof(s_op_len) ? s_op_len[op] : 0u;
        if (len != 0u && t->pc + len > CODE_SIZE) {
            printf("PS1ENGINE:SCRIPT instrucao %u cortada no fim do codigo (em %u)\n", (unsigned)op, (unsigned)t->pc);
            t->active = false;
            break;
        }
        switch (op) {
        case OP_FIM:
            t->active = false;
            break;
        case OP_ESPERAR:
            t->wait = rd16(t->pc + 1);
            t->pc += 3;
            return ops;
        case OP_MENSAGEM: {
            if (Interaction_MessageOpen() || Enigma_Ativo()) return ops;
            uint8_t n = CODE[t->pc + 1];
            if (t->pc + 2u + n * 2u > CODE_SIZE) { /* AU4 (PS1-A04-ERR-001): as linhas cabem no código */
                printf("PS1ENGINE:SCRIPT mensagem cortada no fim do codigo (em %u)\n", (unsigned)t->pc);
                t->active = false;
                break;
            }
            for (uint8_t i = 0; i < n && i < 3; i++) s_msg[i] = texto(rd16(t->pc + 2 + i * 2u));
            /* AU4 (PS1-A04-ERR-005): no máximo as 3 linhas do s_msg (antes um n maior mandava ler além dele) */
            Interaction_ShowMessage(s_msg, n < 3 ? n : 3);
            t->pc += 2u + n * 2u;
            t->waiting_msg = 1;
            return ops;
        }
        case OP_FALAR: {
            if (Interaction_MessageOpen() || Enigma_Ativo()) return ops;
            uint8_t timbre = CODE[t->pc + 1], n = CODE[t->pc + 2];
            if (t->pc + 3u + n * 2u > CODE_SIZE) {
                printf("PS1ENGINE:SCRIPT falar cortado no fim do codigo (em %u)\n", (unsigned)t->pc);
                t->active = false;
                break;
            }
            for (uint8_t i = 0; i < n && i < 3; i++) s_msg[i] = texto(rd16(t->pc + 3 + i * 2u));
            uint32_t cnt = n < 3 ? n : 3;
            if (timbre == 0xFFu) Interaction_ShowMessage(s_msg, cnt);
            else Interaction_ShowMessageVoice(s_msg, cnt, timbre, NULL);
            t->pc += 3u + n * 2u;
            t->waiting_msg = 1;
            return ops;
        }
        case OP_ENIGMA: {
            if (Interaction_MessageOpen() || Enigma_Ativo()) return ops;
            uint8_t tipo = CODE[t->pc + 1], flag_ok = CODE[t->pc + 2], item_ok = CODE[t->pc + 3];
            const char *tit = texto(rd16(t->pc + 4));
            const char *dados = texto(rd16(t->pc + 6));
            const char *dica = texto(rd16(t->pc + 8));
            Enigma_Abrir(tipo, tit, dados, dica, flag_ok, item_ok);
            t->enigma_flag = flag_ok;
            t->enigma_item = item_ok;
            t->waiting_enigma = 1;
            t->pc += 10u;
            return ops;
        }
        case OP_ENIGMA_TEX:
            if (Interaction_MessageOpen() || Enigma_Ativo()) return ops;
            Enigma_DefinirTextura(texto(rd16(t->pc + 1)));
            t->pc += 3u;
            break;
        case OP_DAR_OURO:
            Rpg_AddGold((int16_t)rd16(t->pc + 1));
            t->pc += 3u;
            break;
        case OP_DAR_XP:
            Rpg_AddXp(rd16(t->pc + 1));
            t->pc += 3u;
            break;
        case OP_ABRIR_LOJA:
            if (Interaction_MessageOpen() || Enigma_Ativo() || Loja_IsOpen()) return ops;
            Loja_Open(CODE[t->pc + 1]);
            t->pc += 2u;
            return ops;
        case OP_BATALHA_TURNO:
            if (Interaction_MessageOpen() || Enigma_Ativo() || Batalha_Active()) return ops;
            Batalha_Start(CODE[t->pc + 1], CODE[t->pc + 2]);
            t->pc += 3u;
            return ops;
        case OP_CHEFE:
            Boss_Bind((int)CODE[t->pc + 1], texto(rd16(t->pc + 2)), 65, 30);
            t->pc += 4u;
            break;
        case OP_COOP2P: {
            Coop2P_SetMode((int)CODE[t->pc + 1], 512, 0, 1024);
            t->pc += 2u;
            break;
        }
        case OP_ABRIR_INV:
            if (Interaction_MessageOpen() || Enigma_Ativo() || InvUI_IsOpen()) return ops;
            InvUI_Open();
            t->pc += 1u;
            return ops;
        case OP_MODO_2D:
            if (Interaction_MessageOpen() || Enigma_Ativo() || Motor2D_Active()) return ops;
            Motor2D_Start((int)CODE[t->pc + 1], CODE[t->pc + 2]);
            t->pc += 3u;
            return ops;
        case OP_ESCOLHA: {
            uint8_t base = CODE[t->pc + 1], n = CODE[t->pc + 2];
            if (n < 2 || n > 3 || t->pc + 3u + n * 2u > CODE_SIZE) {
                printf("PS1ENGINE:SCRIPT escolha invalida (em %u)\n", (unsigned)t->pc);
                t->active = false;
                break;
            }
            for (uint8_t i = 0; i < n; i++) s_msg[i] = texto(rd16(t->pc + 3 + i * 2u));
            Interaction_ShowChoice(s_msg, n);
            t->pc += 3u + n * 2u;
            t->waiting_msg = 1;
            t->escolha_flag = base;
            return ops;
        }
        case OP_RETRATO:
            Interaction_Retrato((int)CODE[t->pc + 1] - 1, CODE[t->pc + 2]);
            t->pc += 3;
            break;
        case OP_SALVAR:
            s_salvar = true;
            t->pc += 1;
            break;
        case OP_SOM:
            Sound_Play(texto(rd16(t->pc + 1)));
            t->pc += 3;
            break;
        case OP_MUSICA:
            Music_PlayTrack(CODE[t->pc + 1]);
            t->pc += 2;
            break;
        case OP_ESCURECER: {
            int16_t f = (int16_t)rd16(t->pc + 1);
            int32_t frames = f < 0 ? -f : f;
            s_fade_step = (f > 0 ? 1 : -1) * (255 * 16 / (frames ? frames : 1));
            t->wait = (uint32_t)frames;
            t->pc += 3;
            return ops;
        }
        case OP_LIGAR_FLAG:
            flag_set(CODE[t->pc + 1], true);
            t->pc += 2;
            break;
        case OP_DESLIGAR_FLAG:
            flag_set(CODE[t->pc + 1], false);
            t->pc += 2;
            break;
        case OP_PULAR_SE_NAO_FLAG:
            t->pc = Script_Flag(CODE[t->pc + 1]) ? t->pc + 4u : rd16(t->pc + 2);
            break;
        case OP_PULAR_SE_NAO_ITEM:
            t->pc = Interaction_Has(CODE[t->pc + 1]) ? t->pc + 4u : rd16(t->pc + 2);
            break;
        case OP_PULAR:
            t->pc = rd16(t->pc + 1);
            break;
        case OP_DAR_ITEM:
            Interaction_SetItems(Interaction_Items() | item_bit(CODE[t->pc + 1]));
            t->pc += 2;
            break;
        case OP_FINAL:
            s_ending = CODE[t->pc + 1];
            t->pc += 2;
            break;
        case OP_TERMINAR:
            s_end_now = true;
            t->pc += 1;
            break;
        case OP_QUEIMAR:
            for (uint32_t i = 0; i < Combat_EnemyCount(); i++) {
                const Enemy *e = Combat_GetEnemy(i);
                if (e && e->active && e->state != ENEMY_DEAD) Combat_BurnEnemy(i, (uint32_t)CODE[t->pc + 1] * 1000u);
            }
            t->pc += 2;
            break;
        case OP_MATAR_INIMIGOS:
            for (uint32_t i = 0; i < Combat_EnemyCount(); i++) {
                const Enemy *e = Combat_GetEnemy(i);
                if (e && e->active && e->state != ENEMY_DEAD) Combat_KillEnemy(i);
            }
            t->pc += 1;
            break;
        case OP_FERIR:
            Combat_DamagePlayer((int32_t)CODE[t->pc + 1], false);
            t->pc += 2;
            break;
        case OP_CURAR: {
            int32_t v = Combat_PlayerHealth() + CODE[t->pc + 1];
            Combat_SetPlayerHealth(v > Combat_PlayerMaxHealth() ? Combat_PlayerMaxHealth() : v);
            t->pc += 2;
            break;
        }
        case OP_SOMAR_ITEM:
            Interaction_SetItems(Interaction_Items() | item_bit(CODE[t->pc + 1]));
            Inventory_Add(CODE[t->pc + 1], CODE[t->pc + 2]);
            t->pc += 3;
            break;
        case OP_TIRAR_ITEM:
            Interaction_SetItems(Interaction_Items() & ~item_bit(CODE[t->pc + 1]));
            t->pc += 2;
            break;
        case OP_EMITIR:
            Script_Post(SCRIPT_EV_SINAL, rd16(t->pc + 1));
            t->pc += 3;
            break;
        case OP_CENA: {
            const char *id = texto(rd16(t->pc + 1));
            for (uint32_t i = 0; i < g_CutsceneCount; i++) {
                if (strcmp(g_Cutscenes[i].id, id) == 0) Cutscene_Start(&g_Cutscenes[i]);
            }
            t->pc += 3;
            break;
        }
        case OP_TELEPORTAR:
            s_tp = true;
            s_tp_x = rd32(t->pc + 1);
            s_tp_z = rd32(t->pc + 5);
            t->pc += 9;
            break;
        case OP_TREMER:
            s_shake += rd16(t->pc + 1);
            if (s_shake > 4096) s_shake = 4096;
            t->pc += 3;
            break;
        case OP_OBJETO:
        case OP_GIRAR: {
            /* a sala (0 = onde o jogador está) e o número do nome da entidade (o mesmo FNV-1a do WorldBuilder) */
            uint32_t base = t->pc + (op == OP_OBJETO ? 2u : 1u);
            const RoomDefinition *room = RoomState_Room(rd16(base));
            uint32_t hash = (uint32_t)rd32(base + 2);
            int e = RoomState_FindEntity(room, hash);
            if (e < 0) {
                printf("PS1ENGINE:SCRIPT objeto %08x nao existe na sala %u\n", (unsigned)hash, room ? (unsigned)room->id : 0u);
            } else if (op == OP_OBJETO) {
                RoomState_SetHidden(room->id, (uint32_t)e, CODE[t->pc + 1] == 0);
            } else {
                RoomState_Spin(room->id, (uint32_t)e, (int16_t)rd16(base + 6), rd16(base + 8));
            }
            t->pc += op == OP_OBJETO ? 8u : 11u;
            break;
        }
        case OP_EXPRESSAO:
            s_expr = texto(rd16(t->pc + 1));
            t->pc += 3;
            break;
        case OP_PELE: {
            const CharModel *m = Character_Find(texto(rd16(t->pc + 1)));
            if (!m || !Character_SkinPatch(m, texto(rd16(t->pc + 3))))
                printf("PS1ENGINE:SCRIPT a pele '%s' de '%s' nao existe ou a pele nao esta na VRAM\n", texto(rd16(t->pc + 3)),
                       texto(rd16(t->pc + 1)));
            t->pc += 5;
            break;
        }
        case OP_VIRAR_SPRITE: {
            int id = Sprites_DoPosto((uint32_t)CODE[t->pc + 1] - 1u);
            if (id < 0 || !Sprites_Frente(id, (int16_t)rd16(t->pc + 2)))
                printf("PS1ENGINE:SCRIPT o sprite %u nao existe nesta sala\n", (unsigned)CODE[t->pc + 1]);
            t->pc += 4;
            break;
        }
        case OP_RASTRO:
            ScreenFx_Trail(rd16(t->pc + 1));
            t->pc += 3;
            break;
        case OP_DISTORCER:
            ScreenFx_Distort(rd16(t->pc + 1), CODE[t->pc + 3]);
            t->pc += 4;
            break;
        case OP_RAIO:
            Weather_Bolt(rd16(t->pc + 1), CODE[t->pc + 3]);
            t->pc += 4;
            break;
        case OP_CLIMA:
            Weather_Script(CODE[t->pc + 1], CODE[t->pc + 2]);
            t->pc += 3;
            break;
        case OP_RELAMPAGO:
            ScreenFx_Lightning(CODE[t->pc + 1], CODE[t->pc + 2]);
            t->pc += 3;
            break;
        case OP_LUZ: {
            const RoomDefinition *room = RoomState_Room(rd16(t->pc + 1)); /* 0 = onde o jogador está */
            if (room) RoomState_SetLight(room->id, CODE[t->pc + 3] - 1u, CODE[t->pc + 4] != 0);
            t->pc += 5;
            break;
        }
        default:
            printf("PS1ENGINE:SCRIPT instrucao invalida %u em %u\n", (unsigned)op, (unsigned)t->pc);
            t->active = false;
            break;
        }
    }
    return ops;
}

uint32_t Script_Update(uint32_t vblanks) {
    /* eventos: cada um começa os "quando" que combinam (argumento 0 = qualquer) */
    while (s_q_count > 0) {
        uint16_t ev = s_queue[s_q_head].event, arg = s_queue[s_q_head].arg;
        s_q_head = (s_q_head + 1) % SCRIPT_QUEUE_SIZE;
        s_q_count--;
        for (uint32_t i = 0; i < HANDLER_COUNT; i++) {
            const ScriptHandler *h = &HANDLERS[i];
            /* a interação chega como sala * 16 + N (25/10): "quando interagir N" (N < 16) vale em qualquer sala */
            bool match = h->arg == 0 || h->arg == arg || (ev == SCRIPT_EV_INTERAGIR && h->arg < 16u && (arg & 15u) == h->arg);
            if (h->event == ev && match) start(h->offset);
        }
    }
    /* o escurecer anda junto */
    if (s_fade_step != 0) {
        s_fade += s_fade_step * (int32_t)vblanks;
        if (s_fade >= 255 * 16) {
            s_fade = 255 * 16;
            s_fade_step = 0;
        } else if (s_fade <= 0) {
            s_fade = 0;
            s_fade_step = 0;
        }
    }
    uint32_t ops = 0;
    for (int i = 0; i < SCRIPT_MAX_THREADS; i++) {
        ScriptThread *t = &s_threads[i];
        if (!t->active) continue;
        if (t->waiting_msg) {
            if (Interaction_MessageOpen()) continue;
            t->waiting_msg = 0;
            if (t->escolha_flag) Script_AplicarEscolha(t->escolha_flag, Interaction_TakeChoice());
            t->escolha_flag = 0;
        }
        if (t->waiting_enigma) {
            if (Enigma_Ativo()) continue;
            t->waiting_enigma = 0;
            if (Enigma_ResolvidoUltimo()) {
                if (t->enigma_flag >= 1u) flag_set(t->enigma_flag, true);
                if (t->enigma_item >= 1u && t->enigma_item <= 32u) {
                    Interaction_SetItems(Interaction_Items() | item_bit(t->enigma_item));
                    Inventory_Add(t->enigma_item, 1u);
                }
            }
            t->enigma_flag = 0;
            t->enigma_item = 0;
        }
        if (t->wait > 0) {
            t->wait = t->wait > vblanks ? t->wait - vblanks : 0;
            if (t->wait > 0) continue;
        }
        ops += run(t);
    }
    return ops;
}

void Script_Render(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size) {
    uint32_t level = (uint32_t)(s_fade >> 4);
    if (level == 0 || *prim_offset + sizeof(POLY_F4) + sizeof(DR_TPAGE) > pool_size) return;
    POLY_F4 *p = (POLY_F4 *)(prim_pool + *prim_offset);
    setPolyF4(p);
    setSemiTrans(p, 1);
    setRGB0(p, (uint8_t)level, (uint8_t)level, (uint8_t)level);
    setXY4(p, 0, 0, SCREEN_W, 0, 0, SCREEN_H, SCREEN_W, SCREEN_H);
    addPrim(ot, p);
    *prim_offset += sizeof(POLY_F4);
    DR_TPAGE *tp = (DR_TPAGE *)(prim_pool + *prim_offset);
    setDrawTPage(tp, 0, 1, getTPage(0, 2, 0, 0)); /* subtrair: escurece tudo o que já foi desenhado */
    addPrim(ot, tp);
    *prim_offset += sizeof(DR_TPAGE);
}
