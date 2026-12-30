/*
 * Controles do jogador: botões e analógico -> ações, frente/lado/giro (Q12). Ver include/input_map.h.
 * A mesma conta está no Studio (GameControls.Resolve); o autoteste INPUTTEST confere as duas com os casos que o
 * Studio gera em controls_data.c.
 */
#include "input_map.h"

static int32_t clamp_q12(int32_t v) { return v > 4096 ? 4096 : (v < -4096 ? -4096 : v); }

/* a raiz quadrada inteira (para baixo), sem float: a mesma do Studio (GameControls.Isqrt) */
static int32_t isqrt_u32(uint32_t n) {
    uint32_t r = 0, b = 1u << 30;
    while (b > n) b >>= 2;
    while (b) {
        if (n >= r + b) {
            n -= r + b;
            r = (r >> 1) + b;
        } else {
            r >>= 1;
        }
        b >>= 2;
    }
    return (int32_t)r;
}

/*
 * P29 (14/11/2026): a zona morta radial de um direcional (x e y de 0..255, centro 128) -> Q12 nos dois eixos; Y: para
 * cima (valor pequeno) é positivo. Antes era por eixo: na diagonal fraca um eixo zerava e o outro não, e o andar colava
 * nos eixos. Agora: dentro do círculo da zona morta (x² + y² <= dz²) os dois zeram; fora, a força vai de 0 na borda do
 * círculo a 4096 no fim do curso, s = (|v| - dz) * 4096 / (127 - dz), e cada eixo leva a sua parte pelo eixo maior
 * (q = v * s / max(|x|, |y|)): a direção fica a mesma e a diagonal toda inclinada continua 4096 nos dois (como antes,
 * sem ficar mais lenta). A mesma conta no Studio (GameControls.StickQ12); o INPUTTEST compara as duas.
 */
static void stick_q12(uint8_t rx, uint8_t ry, int32_t deadzone, int32_t *qx, int32_t *qy) {
    int32_t x = (int32_t)rx - 128, y = -((int32_t)ry - 128);
    /* o curso vai de -128 a 127: o -128 vira -127 (sem isso o 0 cru dava 128 num eixo e 127 no outro, e a diagonal
     * toda inclinada saía 4064 num eixo em vez de 4096) */
    if (x < -127) x = -127;
    if (y > 127) y = 127;
    int32_t m2 = x * x + y * y;
    *qx = *qy = 0;
    if (deadzone >= 127) return; /* FR7: com a zona morta no fim do curso, a conta abaixo dividiria por zero (o Studio limita a 60%) */
    if (m2 <= deadzone * deadzone) return;
    int32_t m = isqrt_u32((uint32_t)m2);
    int32_t s = (m - deadzone) * 4096 / (127 - deadzone);
    if (s > 4096) s = 4096;
    int32_t ax = x < 0 ? -x : x, ay = y < 0 ? -y : y;
    int32_t n = ax > ay ? ax : ay;
    if (s <= 0 || n == 0) return;
    *qx = clamp_q12(x * s / n);
    *qy = clamp_q12(y * s / n);
}

void Input_UpdateWith(GameInput *in, const PADTYPE *pad, const ControlsConfig *cfg) {
    uint32_t before = in->held;
    in->held = 0;
    in->forward = in->side = in->turn = 0;
    in->run = in->aim = in->fire = in->move = in->analog = 0;
    in->connected = pad != 0 && pad->stat == 0;
    if (!in->connected) {
        in->pressed = 0;
        return;
    }
    uint16_t down = (uint16_t)~pad->btn; /* 1 = apertado */

    /* ações apertadas; numa combinação apertada, as ações de um botão que fazem parte dela não valem */
    uint32_t held = 0;
    uint16_t combo = 0;
    for (int a = 0; a < ACT_COUNT; a++) {
        uint16_t m = cfg->binding[a];
        if (m == 0 || (down & m) != m) continue;
        held |= 1u << a;
        if (m & (m - 1)) combo |= m;
    }
    for (int a = 0; a < ACT_COUNT; a++) {
        uint16_t m = cfg->binding[a];
        if ((held & (1u << a)) && !(m & (m - 1)) && (m & combo)) held &= ~(1u << a);
    }
#define H(a) ((held >> (a)) & 1u)
    int32_t fwd = (H(ACT_FRENTE) ? 4096 : 0) - (H(ACT_TRAS) ? 4096 : 0);
    int32_t side = (H(ACT_LADO_DIR) ? 4096 : 0) - (H(ACT_LADO_ESQ) ? 4096 : 0);
    int32_t turn = (H(ACT_GIRAR_DIR) ? 4096 : 0) - (H(ACT_GIRAR_ESQ) ? 4096 : 0);
    int32_t stick_walk = 0;
    if (cfg->analog_enabled && (pad->type == PAD_ID_ANALOG || pad->type == PAD_ID_ANALOG_STICK)) {
        int32_t qs[4];
        stick_q12(pad->ls_x, pad->ls_y, cfg->deadzone, &qs[0], &qs[1]); /* P29: a zona morta por direcional, radial */
        stick_q12(pad->rs_x, pad->rs_y, cfg->deadzone, &qs[2], &qs[3]);
        in->analog = 1;
        for (int i = 0; i < 4; i++) {
            int32_t q = qs[i];
            switch (cfg->axis[i]) {
            case AXIS_ANDAR: fwd += q; if (q > stick_walk) stick_walk = q; break;
            case AXIS_LADO:  side += q; break;
            case AXIS_GIRAR: turn += q; break;
            default: break;
            }
        }
    }
    fwd = clamp_q12(fwd);
    side = clamp_q12(side);
    turn = clamp_q12(turn);
    int run = H(ACT_CORRER) || (cfg->run_at_edge && stick_walk >= INPUT_EDGE_Q12);
    int fire = H(ACT_ATIRAR) && (!cfg->fire_needs_aim || H(ACT_MIRAR));
    int aim = H(ACT_MIRAR) || fire;
#undef H
    in->held = held;
    in->pressed = held & ~before;
    in->forward = (int16_t)fwd;
    in->side = (int16_t)side;
    in->turn = (int16_t)turn;
    in->run = (uint8_t)(run && fwd > 0);
    in->aim = (uint8_t)aim;
    in->fire = (uint8_t)fire;
    in->move = (uint8_t)(!aim && (fwd != 0 || side != 0));
}

/* C2 (27/10): o mapa que o jogo usa (a cópia do g_Controls com as trocas do jogador nas Opções) */
static ControlsConfig s_cfg;
static int s_cfg_ok;

static ControlsConfig *cfg(void) {
    if (!s_cfg_ok) {
        s_cfg = g_Controls;
        s_cfg_ok = 1;
    }
    return &s_cfg;
}

const GameAction g_InputRemap[INPUT_REMAP_COUNT] = { ACT_CORRER, ACT_MIRAR, ACT_ATIRAR, ACT_INTERAGIR, ACT_LANTERNA, ACT_PULAR };

/* os botões que o jogador pode dar a uma ação: os da frente e os de cima (o direcional, START e SELECT ficam) */
#define REMAP_BOTOES (PAD_CROSS | PAD_SQUARE | PAD_TRIANGLE | PAD_CIRCLE | PAD_L1 | PAD_R1 | PAD_L2 | PAD_R2)

static int um_bit(uint16_t b) { return b != 0 && (b & (uint16_t)(b - 1u)) == 0; }

static int remapeavel(GameAction a) {
    for (uint32_t i = 0; i < INPUT_REMAP_COUNT; i++)
        if (g_InputRemap[i] == a) return 1;
    return 0;
}

const char *Input_ActionName(GameAction a) {
    switch (a) {
    case ACT_CORRER: return "CORRER";
    case ACT_MIRAR: return "MIRAR";
    case ACT_ATIRAR: return "ATIRAR";
    case ACT_INTERAGIR: return "EXAMINAR";
    case ACT_LANTERNA: return "LANTERNA";
    case ACT_PULAR: return "PULAR";
    default: return "?";
    }
}

uint16_t Input_Binding(GameAction a) { return a < ACT_COUNT ? cfg()->binding[a] : 0; }

int Input_Rebind(GameAction a, uint16_t button) {
    ControlsConfig *c = cfg();
    if (!remapeavel(a) || !um_bit(button) || !(button & REMAP_BOTOES) || !um_bit(c->binding[a])) return 0;
    uint16_t antes = c->binding[a];
    for (uint32_t i = 0; i < INPUT_REMAP_COUNT; i++) {
        GameAction o = g_InputRemap[i];
        if (o != a && c->binding[o] == button) c->binding[o] = antes; /* quem tinha o botão fica com o antigo */
    }
    c->binding[a] = button;
    return 1;
}

void Input_ResetBindings(void) {
    s_cfg = g_Controls;
    s_cfg_ok = 1;
}

void Input_GetRemap(uint16_t out[INPUT_REMAP_COUNT]) {
    /* 0 = a ação que não troca (sem botão ou com uma combinação no projeto, como R1+X para atirar): fica a do projeto */
    for (uint32_t i = 0; i < INPUT_REMAP_COUNT; i++) {
        uint16_t b = cfg()->binding[g_InputRemap[i]];
        out[i] = um_bit(b) && (b & REMAP_BOTOES) ? b : 0;
    }
}

int Input_SetRemap(const uint16_t in[INPUT_REMAP_COUNT]) {
    /* o que vem do cartão: só aceita se cada um é 0 ou um botão permitido e nenhum se repete (senão fica o do projeto) */
    for (uint32_t i = 0; i < INPUT_REMAP_COUNT; i++) {
        if (in[i] == 0) continue;
        if (!um_bit(in[i]) || !(in[i] & REMAP_BOTOES)) return 0;
        for (uint32_t j = 0; j < i; j++)
            if (in[j] == in[i]) return 0;
    }
    ControlsConfig *c = cfg();
    for (uint32_t i = 0; i < INPUT_REMAP_COUNT; i++)
        if (in[i] != 0 && um_bit(g_Controls.binding[g_InputRemap[i]])) c->binding[g_InputRemap[i]] = in[i];
    return 1;
}

void Input_Update(GameInput *in, const PADTYPE *pad) { Input_UpdateWith(in, pad, cfg()); }

const char *Input_ButtonName(GameAction a) {
    /* na ordem dos bits PAD_* do psxpad.h (a fonte da BIOS não tem os símbolos dos botões) */
    static const char *const names[16] = { "SELECT", "L3", "R3", "START", "CIMA", "DIREITA", "BAIXO", "ESQUERDA",
                                            "L2", "R2", "L1", "R1", "TRIANGULO", "CIRCULO", "X", "QUADRADO" };
    if (a >= ACT_COUNT) return "?"; /* FR7: o mesmo limite do Input_Binding */
    uint16_t b = cfg()->binding[a];
    for (int i = 0; i < 16; i++) {
        if (b & (1u << i)) return names[i];
    }
    return "?";
}

/* ---------------- Item 12/15: Curva Q12, Hitstop, Buffer, Coyote Time e Auto-Aim (zero float, zero malloc) ---------------- */

int16_t Input_CurvaQ12(int16_t val_q12, int16_t peso_quad_q12) {
    int32_t v = val_q12;
    int32_t p = peso_quad_q12;
    if (v > 4096) v = 4096;
    if (v < -4096) v = -4096;
    if (p < 0) p = 0;
    if (p > 4096) p = 4096;
    int32_t av = v < 0 ? -v : v;
    int32_t quad = (v * av) >> 12;
    int32_t out = v + (((quad - v) * p) >> 12);
    return (int16_t)clamp_q12(out);
}

void Feel_Init(ModernFeelState *st) {
    if (!st) return;
    st->hitstop_frames = 0;
    st->coyote_frames = 0;
    for (int i = 0; i < MODERN_BUF_COUNT; i++) st->buffer_frames[i] = 0;
    st->auto_aim_on = 0;
    st->auto_aim_cos_q12 = 3763; /* ~cos(23 deg) */
}

void Feel_Hitstop(ModernFeelState *st, uint8_t frames) {
    if (!st) return;
    if (frames > 30u) frames = 30u;
    if (frames > st->hitstop_frames) st->hitstop_frames = frames;
}

int Feel_StepHitstop(ModernFeelState *st) {
    if (!st || st->hitstop_frames == 0u) return 0;
    st->hitstop_frames--;
    return 1;
}

void Feel_BufferPress(ModernFeelState *st, uint8_t slot, uint8_t frames) {
    if (!st || slot >= MODERN_BUF_COUNT) return;
    if (frames > 30u) frames = 30u;
    st->buffer_frames[slot] = frames;
}

int Feel_BufferConsume(ModernFeelState *st, uint8_t slot) {
    if (!st || slot >= MODERN_BUF_COUNT) return 0;
    if (st->buffer_frames[slot] == 0u) return 0;
    st->buffer_frames[slot] = 0u;
    return 1;
}

void Feel_StepBuffers(ModernFeelState *st, uint8_t frames) {
    if (!st || frames == 0u) return;
    for (int i = 0; i < MODERN_BUF_COUNT; i++) {
        if (st->buffer_frames[i] > frames) st->buffer_frames[i] = (uint8_t)(st->buffer_frames[i] - frames);
        else st->buffer_frames[i] = 0u;
    }
}

void Feel_UpdateCoyote(ModernFeelState *st, int on_ground, uint8_t grace_frames) {
    if (!st) return;
    if (grace_frames > 30u) grace_frames = 30u;
    if (on_ground) st->coyote_frames = grace_frames;
    else if (st->coyote_frames > 0u) st->coyote_frames--;
}

int Feel_CanJump(const ModernFeelState *st) {
    return st != 0 && st->coyote_frames > 0u;
}

int Feel_ConsumeJump(ModernFeelState *st) {
    if (!st || st->coyote_frames == 0u) return 0;
    st->coyote_frames = 0u;
    return 1;
}

int Feel_AutoAimSelect(int32_t px, int32_t pz, int32_t fx_q12, int32_t fz_q12,
                       const int32_t (*targets_xz)[2], int count, int32_t max_dist,
                       int16_t min_cos_q12, int32_t *out_fx_q12, int32_t *out_fz_q12) {
    if (!targets_xz || count <= 0 || max_dist <= 0) return -1;
    /* normaliza frente se necessario */
    int32_t fl = isqrt_u32((uint32_t)(fx_q12 * fx_q12 + fz_q12 * fz_q12));
    if (fl <= 0) return -1;
    int32_t nfx = fx_q12 * 4096 / fl;
    int32_t nfz = fz_q12 * 4096 / fl;

    int best_idx = -1;
    int32_t best_dist = max_dist + 1;
    int32_t best_nx = nfx, best_nz = nfz;

    for (int i = 0; i < count; i++) {
        int32_t dx = targets_xz[i][0] - px;
        int32_t dz = targets_xz[i][1] - pz;
        int32_t adx = dx < 0 ? -dx : dx;
        int32_t adz = dz < 0 ? -dz : dz;
        if (adx > max_dist || adz > max_dist) continue;
        /* evita overflow de 32 bits em distancias acima de ~30 m (1024 u/m) */
        int32_t dist;
        if (adx > 30000 || adz > 30000) {
            int32_t sx = dx >> 4, sz = dz >> 4;
            dist = isqrt_u32((uint32_t)(sx * sx + sz * sz)) << 4;
        } else {
            dist = isqrt_u32((uint32_t)(dx * dx + dz * dz));
        }
        if (dist <= 0 || dist > max_dist || dist >= best_dist) continue;
        int32_t nx = dx * 4096 / dist;
        int32_t nz = dz * 4096 / dist;
        int32_t dot = (nx * nfx + nz * nfz) >> 12;
        if (dot < (int32_t)min_cos_q12) continue;
        best_idx = i;
        best_dist = dist;
        best_nx = nx;
        best_nz = nz;
    }

    if (best_idx >= 0) {
        if (out_fx_q12) *out_fx_q12 = best_nx;
        if (out_fz_q12) *out_fz_q12 = best_nz;
    }
    return best_idx;
}

int Feel_SelfTest(char *msg, int max) {
    ModernFeelState st;
    Feel_Init(&st);

    /* Curva Q12: 0 -> 0, meio (2048) com peso 100% -> 1024, borda (-4096) -> -4096 */
    int16_t c0 = Input_CurvaQ12(0, 4096);
    int16_t cm = Input_CurvaQ12(2048, 4096);
    int16_t ce = Input_CurvaQ12(-4096, 4096);
    int curva_ok = (c0 == 0 && cm == 1024 && ce == -4096);

    /* Hitstop */
    Feel_Hitstop(&st, 3);
    int hs1 = Feel_StepHitstop(&st);
    int hs2 = Feel_StepHitstop(&st);
    int hs3 = Feel_StepHitstop(&st);
    int hs4 = Feel_StepHitstop(&st);
    int hs_ok = (hs1 == 1 && hs2 == 1 && hs3 == 1 && hs4 == 0);

    /* Buffer de pulo/esquiva */
    Feel_BufferPress(&st, MODERN_BUF_JUMP, 5);
    Feel_StepBuffers(&st, 2);
    int b1 = Feel_BufferConsume(&st, MODERN_BUF_JUMP);
    int b2 = Feel_BufferConsume(&st, MODERN_BUF_JUMP);
    int buf_ok = (b1 == 1 && b2 == 0);

    /* Coyote time */
    Feel_UpdateCoyote(&st, 1, 6);
    Feel_UpdateCoyote(&st, 0, 6);
    int cy1 = Feel_CanJump(&st);
    int cy2 = Feel_ConsumeJump(&st);
    int cy3 = Feel_CanJump(&st);
    int cy_ok = (cy1 == 1 && cy2 == 1 && cy3 == 0);

    /* Auto-aim cone Q12: alvo 0 atras (ignora), alvo 1 longe fora do cone, alvo 2 perto no cone */
    static const int32_t alvos[3][2] = { { 0, -2000 }, { 5000, 1000 }, { 800, 4000 } };
    int32_t ofx = 0, ofz = 0;
    int hit = Feel_AutoAimSelect(0, 0, 0, 4096, alvos, 3, 8000, 3763, &ofx, &ofz);
    int aim_ok = (hit == 2 && ofz > 3900);

    int ok = curva_ok && hs_ok && buf_ok && cy_ok && aim_ok;
    if (msg && max > 0) {
        /* evita snprintf sem stdio em builds minimos: escreve status direto */
        static const char ok_txt[] = "PS1_FEEL_OK curva+hitstop+buffer+coyote+autoaim_q12";
        static const char er_txt[] = "PS1_FEEL_FAIL";
        const char *src = ok ? ok_txt : er_txt;
        int i = 0;
        while (src[i] && i < max - 1) { msg[i] = src[i]; i++; }
        msg[i] = '\0';
    }
    return ok;
}
