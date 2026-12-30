/*
 * VM DE SCRIPTS E FILA DE EVENTOS: o comportamento da sala (mensagens, sons, flags, itens, telas) vem do eventos.ps1s
 * do projeto, compilado pelo Studio/CLI em bytecode (src/scripts_data.c, ScriptCompiler na Core). O jogo posta
 * eventos numa fila (FIFO); a cada quadro a VM tira os eventos, começa as "linhas" (threads) dos "quando" que
 * combinam e roda cada uma até ela esperar (quadros, mensagem aberta, tela escurecendo) ou acabar.
 */
#ifndef SCRIPT_VM_H
#define SCRIPT_VM_H

#include <stdbool.h>
#include <stdint.h>
#include <psxgpu.h>

/* eventos (iguais ao ScriptEvent da Core) */
#define SCRIPT_EV_INICIO        1  /* novo jogo */
#define SCRIPT_EV_ENTRAR_SALA   2  /* arg = sala */
#define SCRIPT_EV_PEGAR_ITEM    3  /* arg = item */
#define SCRIPT_EV_INIMIGO_MORTO 4  /* arg = 0 */
#define SCRIPT_EV_INTERAGIR     5  /* arg = sala * 16 + o número da interação na sala (1..8) */
#define SCRIPT_EV_SINAL         6  /* arg = sinal (emitir N) */
/* P34 (14/11/2026): as áreas de evento do roteiro ("area N sala R x0 z0 x1 z1 [cada Q] [uma_vez]"): arg = N */
#define SCRIPT_EV_AREA_ENTRAR   7
#define SCRIPT_EV_AREA_FICAR    8  /* a cada "cada" quadros dentro */
#define SCRIPT_EV_AREA_SAIR     9

/* Uma área de evento (o ScriptCompiler gera a tabela g_ScriptAreas no scripts_data.c, só quando o roteiro tem áreas). */
typedef struct {
    uint8_t  id, pad;
    uint16_t room;
    int16_t  x0, z0, x1, z1; /* a caixa no chão, em unidades (1 m = 1024) */
    uint16_t cada;           /* o "ficar" a cada tantos quadros dentro */
    uint8_t  uma_vez, pad2;  /* 1 = o entrar acontece uma vez só no jogo (e o ficar e o sair dessa vez) */
} ScriptArea;
#define SCRIPT_AREAS_MAX 32

/* Um quadro das áreas: com o jogador em (x, z) na sala, posta o ENTRAR, o FICAR (no ritmo) e o SAIR de cada área. A
 * tabela é a do roteiro (g_ScriptAreas); o autoteste chama o Script_AreasCom com uma tabela dele e uma função própria. */
typedef void (*ScriptAreaEvento)(uint16_t evento, uint16_t area);
void Script_Areas(uint16_t room, int32_t x, int32_t z);
void Script_AreasCom(const ScriptArea *areas, uint32_t n, uint16_t room, int32_t x, int32_t z, ScriptAreaEvento postar);
void Script_AreasZerar(void);

#define SCRIPT_MAX_THREADS 4
#define SCRIPT_QUEUE_SIZE  16

typedef struct {
    uint16_t event;
    uint16_t arg;     /* 0 = qualquer */
    uint32_t offset;  /* no g_ScriptCode */
} ScriptHandler;

/* Atualização ao vivo (PS1_HOTRELOAD): troca o bytecode pelo de um EVENTOS.BIN do Studio. 1 = trocou. */
int Script_LoadBlob(const uint8_t *data, uint32_t bytes);

extern const uint8_t g_ScriptCode[];
extern const uint32_t g_ScriptCodeSize;
extern const char *const g_ScriptStrings[];
extern const ScriptHandler g_ScriptHandlers[];
extern const uint32_t g_ScriptHandlerCount;

/* Novo jogo: fila vazia, nenhuma linha rodando, flags zeradas. */
void Script_NewGame(void);
/* Põe um evento na fila (cheia: o mais novo é descartado). */
void Script_Post(uint16_t event, uint16_t arg);
/* Um quadro: tira os eventos, começa os "quando" e roda as linhas. Devolve quantas instruções rodaram. */
uint32_t Script_Update(uint32_t vblanks);
/* Flags dos scripts: 30/10, 255 (1..255, o byte do bytecode) em 8 palavras. Script_Flags/SetFlags são as flags 1..32
 * (bit i-1 = flag i, o campo do save desde a versão 2); as palavras inteiras vão no bloco "FLG2" do save. */
#define SCRIPT_MAX_FLAGS  255u
#define SCRIPT_FLAG_WORDS 8u
uint32_t Script_Flags(void);
void Script_SetFlags(uint32_t flags);
void Script_FlagWords(uint32_t out[SCRIPT_FLAG_WORDS]);
void Script_SetFlagWords(const uint32_t in[SCRIPT_FLAG_WORDS]);
/* 25/10: o final que o script escolheu ("final N"; 0 = o do roteiro) e o pedido de "terminar" (lido uma vez) */
uint8_t Script_EndingChoice(void);
bool Script_TakeEndNow(void);
bool Script_Flag(uint32_t n);
/* EF59: a escolha k (1..3) da mensagem com escolhas liga a flag + k - 1 (0 = nenhuma escolha, nada muda) */
void Script_AplicarEscolha(uint32_t flag, uint32_t escolha);
/* Linhas rodando agora. */
uint32_t Script_Running(void);
/* Escurecer da tela pedido pelos scripts (0..255): o main desenha por cima de tudo. */
uint8_t Script_FadeLevel(void);
/* EF58: o "salvar" de um script (o autosave): devolve true uma vez; o main.c grava o jogo no Slot 0. */
bool Script_TakeSalvar(void);
/* Teleporte pedido por um script (unidades): devolve true uma vez com a posição. */
bool Script_TakeTeleport(int32_t *x, int32_t *z);
/* Tremor pedido pelos "tremer N" desde a última vez (trauma em Q12, 4096 = 1,0; 0 = nenhum): o main soma no
 * tremor da câmera (Shake_Add) e o pedido zera. */
int32_t Script_TakeShake(void);
/* A expressão do rosto pedida pelo "expressao" (o nome; NULL = nenhuma), uma vez: o main troca no jogador (DT-312). */
const char *Script_TakeExpression(void);
/* Desenha o escurecer (um retângulo que subtrai). */
void Script_Render(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size);

#endif /* SCRIPT_VM_H */
