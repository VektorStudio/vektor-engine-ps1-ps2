/* Gerado pelo PS1 Engine Studio (GameFlowCodegen) a partir do game_flow.json. Não edite à mão. */
#ifndef GAME_FLOW_H
#define GAME_FLOW_H

#include <stdint.h>
#include "world_rooms.h"

/*
 * Roteiro do jogo: tela de início (título, "aperte START", rodapé), a área do final (sala e caixa em unidades; o
 * jogador com os pés dentro dela termina o jogo), as linhas da tela do final e quanto tempo ela fica (segundos).
 */
typedef struct GameFlow {
    const char *title;
    const char *press_start;
    const char *footer;
    uint32_t ending_room;        /* 0 = sem final */
    RoomAABB ending_box;
    uint32_t ending_line_count;
    const char *const *ending_lines;
    uint32_t ending_seconds;
    SVECTOR start_pos;           /* onde o jogador começa o Novo jogo, na sala inicial (unidades) */
    /* abertura do estúdio (antes do vídeo de abertura): imagem TIM de 16 bits do CD (ou NULL) e texto */
    const char *splash_image;
    uint32_t splash_line_count;  /* 0 e sem imagem = sem abertura do estúdio */
    const char *const *splash_lines;
    uint16_t splash_fade_in, splash_hold, splash_fade_out; /* quadros (60/s) */
    uint8_t splash_skippable;
    uint8_t splash_track;        /* faixa de música do CD, 0 = nenhuma */
    const char *splash_sound;    /* espaço de som, ou NULL */
    uint8_t splash_check[3];     /* autoteste: cor média 8x8 do centro da imagem (0..255) */
    /* abertura em fases (depois da do estúdio): cada uma com cor, imagem, som/faixa, tempos e curva */
    uint32_t splash_phase_count;
    const struct SplashPhase *splash_phases;
    /* tela de carregamento (troca de sala): o texto e os quadros mínimos na tela */
    const char *loading_text;
    uint32_t loading_min_frames;
    /* lanterna do jogador: alcance em unidades, cos (Q12) da borda do cone interno e externo, cor */
    uint8_t flash_enabled, flash_start_on, flash_r, flash_g, flash_b, flash_shadows, flash_funnel, flash_estilo;
    int32_t flash_range, flash_cos_in, flash_cos_out;
    uint32_t start_room;         /* sala do Novo jogo (id); 0 = a primeira do rooms.json */
    /* tela de Opções: os itens que aparecem (bits OPT_ITEM_*, options.h) e os valores com que o jogo começa */
    uint16_t opt_items;
    int8_t opt_brightness;       /* -4..4 */
    uint8_t opt_music, opt_sfx;  /* 0..10 */
    uint8_t opt_mono, opt_difficulty, opt_text_speed, opt_auto_aim; /* 0/1, 0..2, 0..3, 0/1 */
    /* textura perto da câmera: erro máximo da textura em pixels antes de dividir o triângulo (0 = desligada) */
    int16_t tex_error_px;
    uint8_t shake_level;         /* tremor da câmera (item 52d): 0 = desligado, 1 fraco, 2 normal, 3 forte */
    uint8_t fps_target;          /* o alvo de quadros por segundo (60 ou 30): o orçamento do robô de QA (22/10) */
    uint8_t demo_seconds;        /* modo demonstração (item 58, 4b): segundos parado na tela de início; 0 = desligado */
    uint8_t weapon_item;         /* 25/10: sem este item (1..16) não mira nem atira; 0 = armado desde o começo */
    uint8_t ammo_item;           /* 25/10: cada tiro gasta 1 deste item do inventário; 0 = munição sem fim */
    uint8_t granulacao;          /* G5: a granulação de filme, 0 (desligada) a 100 */
    uint8_t camera_cut;          /* G2: a troca entre as câmeras da sala: 0 = corte seco, 1 = escurecer rápido */
    /* 01/11: andar e correr do jogador (mm/s); o fôlego da corrida e o tempo de recuperar tudo (ms; fôlego 0 = sem
     * cansaço), o mesmo dos inimigos, e o pulo (0 = o botão de pular não faz nada) */
    int32_t walk_mms, run_mms;
    int32_t stamina_ms, stamina_recover_ms, enemy_stamina_ms, enemy_recover_ms;
    uint8_t jump_enabled, corpo_some_s, jump_pad[2]; /* Q5: os segundos até o corpo do inimigo sumir (0 = fica) */
    /* H3 (11/11/2026): o índice de tensão (0 a 100): ligado, os pesos da escuridão, da vida, dos inimigos alertas e da
     * distância da última sala segura (sem inimigos), a inclinação da câmera e o tremor da mira acima de 70 (opções do
     * jogo) e os segundos longe da sala segura que valem o peso inteiro */
    uint8_t pti_on, pti_escuro, pti_vida, pti_inimigos, pti_longe, pti_inclinar, pti_tremer, letterbox_mode;
    uint16_t pti_longe_s, pti_pad2;
} GameFlow;

/* FLASHTEST: pontos (lanterna na origem olhando para +Z) e a intensidade (Q12) que o Studio calculou */
typedef struct FlashCheck {
    int32_t x, y, z, expected;
} FlashCheck;
extern const FlashCheck g_FlashCheck[12];

/* Uma fase da abertura. curve: 0 = linear, 1 = suave. check: cor esperada no centro (autoteste). */
typedef struct SplashPhase {
    const char *image;           /* TIM de 16 bits do CD, ou NULL (só a cor) */
    const char *sound;           /* espaço de som, ou NULL */
    uint16_t fade_in, hold, fade_out;
    uint8_t r, g, b, curve, track, pad;
    uint8_t check[3], pad2;
} SplashPhase;

extern const GameFlow g_GameFlow;
/* 07/11/2026: a imagem da tela de título (caminho do CD, ou NULL) e se a abertura do estúdio é o logo gerado pelo Studio
 * (ele só aparece nos autotestes). */
extern const char *const g_TitleImage;
extern const uint8_t g_SplashDaEngine;

/* 25/10: os outros finais (o script escolhe com "final N": 1 = g_GameFlowEndings[0]; 0 = ending_lines) */
typedef struct GameFlowEnding {
    uint32_t line_count;
    const char *const *lines;
} GameFlowEnding;
extern const GameFlowEnding g_GameFlowEndings[];
extern const uint32_t g_GameFlowEndingCount;

/* P4 (30/10): o orçamento declarado no certificacao.json (0 = o do hardware): as linhas do quadro do robô de QA
 * ("linhas_quadro", no máximo as do alvo de FPS) e a folga mínima da pilha além da sonda do STACKTEST ("pilha_livre_kb",
 * no mínimo 16 KB) */
extern const uint16_t g_OrcamentoLinhas __attribute__((weak));
extern const uint16_t g_OrcamentoPilhaKb __attribute__((weak));

#endif
