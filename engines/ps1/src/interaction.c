/**
 * ==============================================================================
 * PS1 ENGINE - INTERAÇÕES (ver include/interaction.h)
 * ==============================================================================
 */

#define _PSXGTE_NO_INLINE_NORMALCLIP 1
#include "interaction.h"
#include "caderno.h"
#include "inventory.h"
#include "spawn_bits.h"
#include "script_vm.h"
#include "sound_bank.h"
#include "font.h"
#include "options.h"
#include "screen_config.h"
#include "voz.h"
#include "sprite3d.h"
#include <psxgpu.h>
#include <stdio.h>
#include <string.h>
#include "ganchos_jogo.h"

#define MSG_MAX_LINES 4

static uint32_t s_items;                       /* bit i-1 = item i */
static const char *s_lines[MSG_MAX_LINES];     /* mensagem aberta */
static uint32_t s_line_count;
static int s_msg_style = -1;                   /* o estilo de texto da mensagem aberta; -1 = o do jogo */
static char s_taken[48];                       /* "VOCE PEGOU: <nome>" */
static const PortalDefinition *s_locked_shown; /* porta trancada cuja mensagem já apareceu nesta chegada */
static uint32_t s_msg_ms;                      /* quando a mensagem abriu (Text_NowMs), para os efeitos do texto */
static bool s_msg_all;                         /* "Interagir" com o texto aparecendo: mostra tudo de uma vez */
static char s_vis[MSG_MAX_LINES][96];          /* o pedaço de cada linha que já apareceu (velocidade do texto) */
static uint8_t s_msg_voz = VOZ_SEM_VOZ;         /* Bloco 3: o timbre da fala do NPC (VOZ_SEM_VOZ: a mensagem muda) */
static uint32_t s_voz_pos;                      /* quantas letras da fala já tocaram */
static uint32_t s_voz_fim_ms;                   /* quando a última letra apareceu (a voz solta um pouco depois) */
#define VOZ_MSG_LETRAS (MSG_MAX_LINES * 96)
static uint8_t s_voz_cp[VOZ_MSG_LETRAS];        /* as letras da fala (Latin-1: o português cabe; o resto vira espaço) */
static uint32_t s_voz_n;

void Interaction_NewGame(void) {
    s_items = 0;
    Inventory_Clear(); /* as quantidades também (item 48c) */
    Combat_SetSpawnBits(NULL); /* e os spawns "uma vez só" voltam (item 48d) */
    s_line_count = 0;
    s_locked_shown = NULL;
    s_msg_voz = VOZ_SEM_VOZ;
    Voz_Parar();
}

uint32_t Interaction_Items(void) { return s_items; }

void Interaction_SetItems(uint32_t items) { s_items = items; }

bool Interaction_Has(uint32_t item_id) { return item_id >= 1 && item_id <= 32 && (s_items & (1u << (item_id - 1u))) != 0; }

bool Interaction_MessageOpen(void) { return s_line_count > 0; }

const char *Interaction_MessageLine(uint32_t i) { return i < s_line_count ? s_lines[i] : NULL; }

static uint32_t s_escolha_n; /* EF59: as opções da mensagem aberta (0 = mensagem comum) */

/* F42: as tags do texto viram bytes de controle (o font.c não os desenha): \c[cor] 1 a 8 (a cor), \s[1..4] 11 a 14 (15,
 * 30, 60 ou 120 letras por segundo), \p[ms] 16 a 31 (a pausa, de 100 em 100 ms); \b[X] vira "[X]". A linha sem "\" fica
 * como veio (a escolha reescreve as dela no lugar). */
static char s_tag_buf[MSG_MAX_LINES][96];

static const char *tags_converter(const char *in, char *out, uint32_t max) {
    static const char *const cores[8] = { "padrao", "vermelho", "verde", "azul", "amarelo", "ciano", "cinza", "laranja" };
    if (!strchr(in, '\\')) return in;
    uint32_t o = 0;
    while (*in && o < max - 1u) {
        const char *f = in[0] == '\\' && in[1] && in[2] == '[' ? strchr(in + 3, ']') : NULL;
        uint32_t lv = f ? (uint32_t)(f - (in + 3)) : 0u;
        int cod = 0;
        if (f && lv > 0u && lv < 16u) {
            char v[16];
            memcpy(v, in + 3, lv);
            v[lv] = 0;
            int n = 0;
            for (const char *d = v; *d >= '0' && *d <= '9' && n < 100000; d++) n = n * 10 + (*d - '0');
            if (in[1] == 'c') {
                for (int k = 0; k < 8; k++)
                    if (strcmp(v, cores[k]) == 0) cod = 1 + k;
            } else if (in[1] == 's' && n >= 1 && n <= 4) {
                cod = 11 + n - 1;
            } else if (in[1] == 'p' && n >= 1) {
                n = (n + 50) / 100;
                cod = 16 + (n < 1 ? 1 : n > 16 ? 16 : n) - 1;
            } else if (in[1] == 'b' && o + lv + 2u < max - 1u) {
                out[o++] = '[';
                memcpy(out + o, v, lv);
                o += lv;
                out[o++] = ']';
                in = f + 1;
                continue;
            }
        }
        if (cod) {
            out[o++] = (char)cod;
            in = f + 1;
        } else {
            out[o++] = *in++;
        }
    }
    out[o] = 0;
    return out;
}

/* F42: a letra começa neste byte (o início de uma UTF-8; os códigos das tags, abaixo de 32, não são letras) */
static int eh_letra(unsigned char c) { return (c & 0xC0u) != 0x80u && c >= 0x20u; }

static void open_message(const char *const *lines, uint32_t count) {
    s_escolha_n = 0;
    s_line_count = 0;
    s_msg_style = -1;
    s_msg_voz = VOZ_SEM_VOZ;
    s_voz_pos = 0;
    Voz_Parar();
    s_msg_ms = Text_NowMs();
    s_msg_all = false;
    for (uint32_t i = 0; i < count && i < MSG_MAX_LINES; i++) {
        if (lines[i]) {
            s_lines[s_line_count] = tags_converter(lines[i], s_tag_buf[s_line_count], sizeof s_tag_buf[0]);
            s_line_count++;
        }
    }
}

void Interaction_ShowMessage(const char *const *lines, uint32_t count) { open_message(lines, count); }

static void voz_cache(void);
static uint32_t message_letters(void);

void Interaction_ShowMessageVoice(const char *const *lines, uint32_t count, uint8_t timbre, const CharModel *falante) {
    open_message(lines, count);
    if (timbre < VOZ_TIMBRES) {
        s_msg_voz = timbre;
        voz_cache();
        Voz_Comecar(timbre, falante);
    }
}

uint8_t Interaction_MessageVoice(void) { return s_line_count ? s_msg_voz : VOZ_SEM_VOZ; }

/* EF59 (03/12/2026): a mensagem com escolhas. Cada opção é uma linha com o cursor na frente ("> " na marcada); cima e
 * baixo trocam (com a volta) e "Interagir" fecha com a escolha (1..n), que o script pega pelo Interaction_TakeChoice */
#define ESCOLHA_MAX 3
static uint32_t s_escolha_cur, s_escolha_res;
static const char *s_escolha_txt[ESCOLHA_MAX];
static char s_escolha_lin[ESCOLHA_MAX][64];

static void escolha_montar(void) {
    for (uint32_t i = 0; i < s_escolha_n; i++) {
        s_escolha_lin[i][0] = i == s_escolha_cur ? '>' : ' ';
        s_escolha_lin[i][1] = ' ';
        strncpy(&s_escolha_lin[i][2], s_escolha_txt[i] ? s_escolha_txt[i] : "", sizeof s_escolha_lin[i] - 3u);
        s_escolha_lin[i][sizeof s_escolha_lin[i] - 1u] = 0;
    }
}

void Interaction_ShowChoice(const char *const *opcoes, uint32_t n) {
    if (n > ESCOLHA_MAX) n = ESCOLHA_MAX;
    s_escolha_n = n;
    s_escolha_cur = 0;
    s_escolha_res = 0;
    const char *lin[ESCOLHA_MAX];
    for (uint32_t i = 0; i < n; i++) {
        s_escolha_txt[i] = opcoes[i];
        lin[i] = s_escolha_lin[i];
    }
    escolha_montar();
    open_message(lin, n); /* zera a escolha (toda mensagem nova começa sem ela) */
    s_escolha_n = n;
    s_msg_all = true; /* as opções aparecem inteiras: a escolha não espera o texto correr */
}

bool Interaction_ChoiceOpen(void) { return s_escolha_n > 0 && s_line_count > 0; }

void Interaction_ChoiceMove(int d) {
    if (!Interaction_ChoiceOpen() || d == 0) return;
    s_escolha_cur = (s_escolha_cur + s_escolha_n + (d > 0 ? 1u : s_escolha_n - 1u)) % s_escolha_n;
    escolha_montar();
}

uint32_t Interaction_TakeChoice(void) {
    uint32_t r = s_escolha_res;
    s_escolha_res = 0;
    return r;
}

void Interaction_CloseMessage(void) {
    s_escolha_n = 0;
    s_line_count = 0;
    s_msg_voz = VOZ_SEM_VOZ;
    Voz_Parar();
}

/* letras da mensagem (um caractere UTF-8 conta uma vez) */
static uint32_t message_letters(void) {
    uint32_t n = 0;
    for (uint32_t i = 0; i < s_line_count; i++) {
        for (const unsigned char *c = (const unsigned char *)s_lines[i]; *c; c++) n += eh_letra(*c);
    }
    return n;
}

/* a letra número idx da fala (o cache da mensagem com voz) ou 0 depois do fim */
static uint32_t letter_at(uint32_t idx) { return idx < s_voz_n ? s_voz_cp[idx] : 0u; }

/* a mensagem com voz: as letras em códigos Unicode (na mesma contagem do message_letters), uma vez ao abrir */
static void voz_cache(void) {
    s_voz_n = 0;
    for (uint32_t i = 0; i < s_line_count; i++) {
        const unsigned char *c = (const unsigned char *)s_lines[i];
        while (*c && s_voz_n < VOZ_MSG_LETRAS) {
            uint32_t cp = *c++;
            if (cp < 0x20u) continue; /* F42: os códigos das tags não são letras */
            if (cp >= 0xC0u) { /* UTF-8 de 2 ou 3 bytes (os acentos do português ficam nos de 2) */
                int n = cp >= 0xE0u ? 2 : 1;
                cp &= n == 2 ? 0x0Fu : 0x1Fu;
                while (n-- > 0 && (*c & 0xC0u) == 0x80u) cp = (cp << 6) | (*c++ & 0x3Fu);
            }
            s_voz_cp[s_voz_n++] = (uint8_t)(cp < 256u ? cp : ' ');
        }
    }
}

uint32_t Interaction_MessageVisible(uint32_t ms) {
    uint32_t total = message_letters();
    if (s_msg_all) return total;
    uint32_t per = Options_VisibleChars(1000u); /* letras por segundo; o texto instantâneo passa de 1000 */
    if (per >= 1000u || per == 0u) return per ? total : 0u;
    /* Bloco 3 e F42: cada letra no passo da velocidade; a vírgula segura a seguinte VOZ_PAUSA_VIRGULA_MS e o ponto
     * VOZ_PAUSA_PONTO_MS (a respiração da fala, agora em toda mensagem); as tags \s trocam o passo e as \p somam a pausa */
    uint32_t passo = 1000u / per, t = 0, v = 0;
    for (uint32_t i = 0; i < s_line_count; i++) {
        for (const unsigned char *c = (const unsigned char *)s_lines[i]; *c; c++) {
            if (*c >= 11u && *c <= 14u) passo = 1000u / (15u << (*c - 11u));
            else if (*c >= 16u && *c <= 31u) t += 100u * (uint32_t)(*c - 15u);
            if (!eh_letra(*c)) continue;
            if (ms < t + passo) return v; /* esta letra ainda não apareceu */
            v++;
            t += passo;
            if (*c == ',' || *c == ';' || *c == ':') t += VOZ_PAUSA_VIRGULA_MS;
            else if (*c == '.' || *c == '!' || *c == '?') t += VOZ_PAUSA_PONTO_MS;
        }
    }
    return v;
}

/* Bloco 3: cada letra nova da fala toca o fonema dela (no texto rápido, duas no mesmo quadro: a segunda corta a
 * primeira, e a última fica soando); o "?" e o "!" da frase olham para a frente; a voz solta 120 ms depois da última */
void Interaction_VoiceTick(void) {
    if (s_msg_voz == VOZ_SEM_VOZ) return;
    uint32_t now = Text_NowMs();
    uint32_t v = Interaction_MessageVisible(now - s_msg_ms), total = message_letters();
    while (v > s_voz_pos) {
        uint32_t i = s_voz_pos;
        uint32_t cp = letter_at(i), prox = letter_at(i + 1u);
        int32_t ate = -1;
        int exclama = 0;
        for (uint32_t k = i; k < total; k++) {
            uint32_t c = letter_at(k);
            if (c == '?') ate = (int32_t)(k - i);
            if (c == '!') exclama = 1;
            if (c == '.' || c == '!' || c == '?') break;
        }
        Voz_Letra(cp, prox, ate, exclama);
        s_voz_pos++;
        s_voz_fim_ms = now;
    }
    if (v >= total && Voz_Canal() >= 0 && now - s_voz_fim_ms > 120u) {
        Voz_Letra(' ', 0, -1, 0); /* o fim da fala: a voz solta, a boca fecha */
    }
    Voz_Quadro();
}

bool Interaction_MessageComplete(void) {
    return s_line_count == 0 || Interaction_MessageVisible(Text_NowMs() - s_msg_ms) >= message_letters();
}

/* as linhas cortadas no que já apareceu (sem partir um caractere UTF-8 no meio) */
static const char *const *visible_lines(uint32_t letters) {
    static const char *out[MSG_MAX_LINES];
    for (uint32_t i = 0; i < s_line_count; i++) {
        const unsigned char *c = (const unsigned char *)s_lines[i];
        uint32_t b = 0;
        while (c[b] && b < sizeof(s_vis[i]) - 1u) {
            if (eh_letra(c[b])) { /* F42: os códigos das tags vão junto, sem contar */
                if (letters == 0) break;
                letters--;
            }
            b++;
        }
        while (c[b] && (c[b] & 0xC0u) == 0x80u && b < sizeof(s_vis[i]) - 1u) b++; /* termina o caractere começado */
        memcpy(s_vis[i], c, b);
        s_vis[i][b] = '\0';
        out[i] = s_vis[i];
    }
    return out;
}

/* dentro da caixa, com o alcance do braço em volta (no chão; a altura tem de estar dentro) */
static bool near_box(const RoomAABB *b, int32_t x, int32_t y, int32_t z) {
    return x >= b->min.vx - INTERACT_REACH && x <= b->max.vx + INTERACT_REACH && z >= b->min.vz - INTERACT_REACH &&
           z <= b->max.vz + INTERACT_REACH && y >= b->min.vy && y <= b->max.vy;
}

/* a interação que o jogador alcança e que ainda tem o que fazer (item pego não conta), ou NULL */
static const RoomInteraction *reachable(const RoomDefinition *room, int32_t x, int32_t y, int32_t z) {
    if (!room || !room->interactions) return NULL;
    for (uint32_t i = 0; i < room->interaction_count; i++) {
        const RoomInteraction *it = &room->interactions[i];
        if (!near_box(&it->box, x, y, z)) continue;
        if (it->kind == 1 && (Interaction_Has(it->item_id) || it->item_id < 1 || it->item_id > 32)) continue;
        if (it->kind == 3) continue; /* G10: o alvo só pega com o tiro */
        if (it->kind == 7 && it->line_count == 0) continue; /* Fala automática ao entrar na área (sem prompt manual) */
        return it;
    }
    return NULL;
}

const char *Interaction_Prompt(const RoomDefinition *room, int32_t x, int32_t y, int32_t z) {
    if (s_line_count > 0) return NULL;
    const RoomInteraction *it = reachable(room, x, y, z);
    return it ? (it->kind == 1 ? "PEGAR" : it->kind == 2 ? "ESCONDER" : it->kind == 6 ? "ENIGMA" : it->kind == 7 ? "FALAR" : it->kind >= 4 ? "USAR" : "EXAMINAR") : NULL;
}

static const RoomInteraction *s_hide; /* G8 */
static const RoomInteraction *s_travessia; /* 07/11/2026: o gancho apertado, para o main */

const RoomInteraction *Interaction_TakeTravessia(void) {
    const RoomInteraction *t = s_travessia;
    s_travessia = NULL;
    return t;
}

const RoomInteraction *Interaction_TakeHide(void) {
    const RoomInteraction *h = s_hide;
    s_hide = NULL;
    return h;
}

bool Interaction_Update(const RoomDefinition *room, int32_t x, int32_t y, int32_t z, bool pressed) {
    if (!pressed) return false;
    if (s_line_count > 0) {
        if (!Interaction_MessageComplete()) {
            s_msg_all = true; /* o texto ainda aparecia: o primeiro "Interagir" mostra tudo */
            return true;
        }
        if (s_escolha_n) s_escolha_res = s_escolha_cur + 1u; /* EF59: fecha com a escolha */
        s_escolha_n = 0;
        s_line_count = 0; /* "Interagir" fecha a mensagem */
        s_msg_voz = VOZ_SEM_VOZ;
        Voz_Parar();
        return true;
    }
    const RoomInteraction *it = reachable(room, x, y, z);
    if (it) {
        /* CP5: o código do jogo trata antes (alvo = sala * 16 + N, como o "quando interagir SALA N"); 1 = a engine não faz nada */
        if (jogo_interagir((int)((room->id << 4) | (uint32_t)(it - room->interactions + 1)))) return true;
        if (it->kind == 1) {
            /* item: pega uma vez; depois a área fica vazia */
            if (it->item_id >= 1u && it->item_id <= 32u) s_items |= 1u << (it->item_id - 1u); /* AU9 (PS1-A09-ERR-002) */
            Inventory_Add(it->item_id, 1u); /* a quantidade vai para o próximo save (item 48c) */
            const char *name = it->line_count > 0 && it->lines[0] ? it->lines[0] : "ITEM";
            strcpy(s_taken, "VOCE PEGOU: ");
            strncat(s_taken, name, sizeof(s_taken) - strlen(s_taken) - 1u);
            const char *msg[1] = { s_taken };
            open_message(msg, 1);
            printf("PS1ENGINE:ITEM pegou item=%u (%s)\n", (unsigned)it->item_id, name);
            Sound_Play("ITEM");
            Script_Post(SCRIPT_EV_PEGAR_ITEM, (uint16_t)it->item_id);
            jogo_pegar_item((int)it->item_id, 1); /* CP5 */
        } else if (it->kind == 2) {
            s_hide = it; /* G8: o main esconde o jogador */
        } else if (it->kind == 5) {
            s_travessia = it; /* o main leva o jogador voando */
        } else if (it->kind != 4 && it->kind != 6 && it->kind != 7) { /* cadeado (4), enigma (6) e fala em cena (7): respondidos pelo script gerado */
            open_message(it->lines, it->line_count);
            s_msg_style = (int)it->style - 1;
            Caderno_Nota(room, (uint32_t)(it - room->interactions)); /* G9: a nota vai para o caderno */
        }
        /* "quando interagir N" (qualquer sala) e "quando interagir SALA N" (25/10): sala * 16 + N */
        Script_Post(SCRIPT_EV_INTERAGIR, (uint16_t)((room->id << 4) | (uint32_t)(it - room->interactions + 1)));
        return true;
    }
    return false;
}

bool Interaction_PortalAllowed(const PortalDefinition *portal) {
    if (!portal || portal->requires_item == 0 || Interaction_Has(portal->requires_item)) return true;
    s_locked_shown = portal;
    const char *msg[1] = { portal->locked_text && portal->locked_text[0] ? portal->locked_text : "ESTA TRANCADA." };
    open_message(msg, 1);
    return false;
}

void Interaction_RenderPrompt(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size,
                              const char *button, const char *verb) {
    if (!verb || s_line_count > 0) return;
    /* linha 24 da fonte da BIOS (embaixo), centrada nas colunas da área dela (36; 30 na tela de 256) */
    static char text[40];
    int n = 0;
    for (const char *p = button; p && *p && n < 20; p++) text[n++] = *p;
    text[n++] = ':';
    text[n++] = ' ';
    for (const char *p = verb; *p && n < 38; p++) text[n++] = *p;
    text[n] = 0;
    /* com estilo: no meio da linha 24 (y = 212) */
    const char *one[1] = { text };
    if (Text_DrawUse(ot, prim_pool, prim_offset, pool_size, TEXT_USE_PROMPT, one, 1, 212, true, Text_NowMs())) return;
    int pad = (FNT_COLS - n) / 2;
    Text_BiosPad(1);
    FntPrint(-1, "\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n");
    for (int i = 0; i < pad; i++) FntPrint(-1, " ");
    FntPrint(-1, "%s\n", text);
}

void Interaction_LeftPortals(void) { s_locked_shown = NULL; }

static int s_ret_atlas = -1; /* EF59: o retrato */
static uint32_t s_ret_quadro;

void Interaction_Retrato(int atlas, uint32_t quadro) {
    s_ret_atlas = atlas;
    s_ret_quadro = quadro;
}

int Interaction_RetratoAtual(int *atlas, uint32_t *quadro) {
    if (s_line_count == 0 || s_ret_atlas < 0) return 0;
    *atlas = s_ret_atlas;
    *quadro = s_ret_quadro;
    return 1;
}

void Interaction_Render(uint32_t *ot, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size) {
    if (s_line_count == 0) return;
    Interaction_VoiceTick();
    /* caixa escura semitransparente embaixo da tela, na frente de tudo (OT invertida: índice 1 = por último) */
    if (*prim_offset + sizeof(POLY_F4) <= pool_size) {
        POLY_F4 *box = (POLY_F4 *)(prim_pool + *prim_offset);
        setPolyF4(box);
        setSemiTrans(box, 1);
        setRGB0(box, 0, 0, 0);
        /* em 320x240; a tela de verdade escala (screen_config.h) */
        setXY4(box, 8 * SCREEN_W / 320, 168 * SCREEN_H / 240, 312 * SCREEN_W / 320, 168 * SCREEN_H / 240,
               8 * SCREEN_W / 320, 232 * SCREEN_H / 240, 312 * SCREEN_W / 320, 232 * SCREEN_H / 240);
        addPrim(ot + 1, box);
        *prim_offset += sizeof(POLY_F4);
    }
    /* EF59: o retrato em cima da caixa, à esquerda (fora dela: a caixa semitransparente não o escurece) */
    if (s_ret_atlas >= 0)
        Sprites_Desenhar2D((uint32_t)s_ret_atlas, s_ret_quadro, 8 * SCREEN_W / 320, 166 * SCREEN_H / 240, ot, prim_pool, prim_offset, pool_size);
    /* com estilo: dentro da caixa (y 168..232), por cima dela (o índice 0 da OT é desenhado depois do 1) */
    const char *const *lines = visible_lines(Interaction_MessageVisible(Text_NowMs() - s_msg_ms));
    if (s_msg_style >= 0 && Text_DrawIndex(ot, prim_pool, prim_offset, pool_size, s_msg_style, lines, s_line_count, 174, false,
                                           Text_NowMs() - s_msg_ms)) return;
    if (Text_DrawUse(ot, prim_pool, prim_offset, pool_size, TEXT_USE_MESSAGE, lines, s_line_count, 174, false,
                     Text_NowMs() - s_msg_ms)) return;
    /* texto na fonte da BIOS (FntOpen em 16,16 de 288x208): linha 19 em diante fica dentro da caixa; sem acento */
    Text_BiosPad(1);
    FntPrint(-1, "\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n\n");
    for (uint32_t i = 0; i < s_line_count; i++) FntPrint(-1, " %s\n", Text_Ascii(lines[i]));
}
