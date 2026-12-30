/* projects/MeuJogoPS1/src/ai_vm.c — VM da IA por script (ver include/ai_vm.h). Igual ao AiCompiler.Tick do Studio. */
#include "ai_vm.h"
#include <string.h>

enum {
    OP_FIM = 0, OP_PUSH, OP_LOAD, OP_STORE, OP_ADD, OP_SUB, OP_MUL, OP_DIV, OP_NEG, OP_LT, OP_LE, OP_GT, OP_GE, OP_EQ, OP_NE,
    OP_AND, OP_OR, OP_NOT, OP_JZ, OP_JMP, OP_CALL, OP_ACT, OP_GOTO, OP_MOD
};
enum {
    F_DIST = 0, F_ANG, F_VE, F_VIDA, F_VIDA_MAX, F_VIDA_JOG, F_TEMPO, F_ALEAT, F_ALCANCE, F_VISAO, F_ANIM_ACABOU, F_ABS, F_MIN, F_MAX,
    F_LANTERNA, F_OUVIU, F_COSTAS, F_ALERTA, F_ALIADOS, F_COBERTURA, F_VAGA
};
enum { A_PARAR = 0, A_ANDAR_PARA, A_FUGIR, A_FRENTE, A_OLHAR, A_GIRAR, A_ATACAR, A_ANIMAR, A_SOM, A_EMITIR, A_AGARRAR, A_ARREMESSAR,
       A_ALERTAR, A_ATIRAR, A_COBERTURA, A_PERSEGUIR_SALAS, A_VAGAS, A_RODEAR };

const AiProgram *Ai_Find(const char *character) {
    for (uint32_t i = 0; character && i < g_AiProgramCount; i++) {
        if (strcmp(g_AiPrograms[i].character, character) == 0) return &g_AiPrograms[i];
    }
    return NULL;
}

void Ai_Reset(const AiProgram *p, AiMem *m) {
    memset(m, 0, sizeof(*m));
    m->rand = 12345u;
    for (int i = 0; p && i < AI_MAX_VARS; i++) m->vars[i] = p->vars[i];
}

uint32_t Ai_Tick(const AiProgram *p, AiMem *m, const AiSense *s, AiIntent *it) {
    memset(it, 0, sizeof(*it));
    it->anim = -1;
    it->sound = -1;
    m->changed = 0;
    if (!p || p->state_count == 0) return 0;
    if (m->state >= p->state_count) m->state = 0;
    const uint8_t *c = p->code;
    uint32_t pc = p->states[m->state], ops = 0;
    int32_t st[AI_MAX_STACK];
    int sp = 0;
#define POP() (sp > 0 ? st[--sp] : 0)
#define PUSH(v) do { int32_t v_ = (v); if (sp < AI_MAX_STACK) st[sp++] = v_; } while (0)
    while (pc < p->code_size) {
        if (++ops > AI_MAX_OPS) {
            it->overrun = 1;
            break;
        }
        uint8_t op = c[pc++];
        int32_t a, b;
        /* AU4 (16/11/2026, PS1-A04-ERR-006): os argumentos da instrução cabem no código (antes só o byte da instrução
         * era conferido: uma instrução cortada no fim lia além do código). O código válido não muda. */
        uint32_t narg = op == OP_PUSH ? 4u : (op == OP_JZ || op == OP_JMP) ? 2u
                      : (op == OP_LOAD || op == OP_STORE || op == OP_CALL || op == OP_ACT || op == OP_GOTO) ? 1u : 0u;
        if (pc + narg > p->code_size) return ops;
        switch (op) {
        case OP_FIM: return ops;
        case OP_PUSH:
            PUSH((int32_t)((uint32_t)c[pc] | (uint32_t)c[pc + 1] << 8 | (uint32_t)c[pc + 2] << 16 | (uint32_t)c[pc + 3] << 24));
            pc += 4;
            break;
        case OP_LOAD: PUSH(m->vars[c[pc++] & 7]); break;
        case OP_STORE: m->vars[c[pc++] & 7] = POP(); break;
        case OP_ADD: b = POP(); a = POP(); PUSH((int32_t)((uint32_t)a + (uint32_t)b)); break;
        case OP_SUB: b = POP(); a = POP(); PUSH((int32_t)((uint32_t)a - (uint32_t)b)); break;
        case OP_MUL: b = POP(); a = POP(); PUSH((int32_t)((uint32_t)a * (uint32_t)b)); break;
        case OP_DIV: b = POP(); a = POP(); PUSH((b == 0 || (a == INT32_MIN && b == -1)) ? 0 : a / b); break;
        case OP_MOD: b = POP(); a = POP(); PUSH((b == 0 || (a == INT32_MIN && b == -1)) ? 0 : a % b); break;
        case OP_NEG: a = POP(); PUSH((int32_t)(0u - (uint32_t)a)); break;
        case OP_LT: b = POP(); a = POP(); PUSH(a < b); break;
        case OP_LE: b = POP(); a = POP(); PUSH(a <= b); break;
        case OP_GT: b = POP(); a = POP(); PUSH(a > b); break;
        case OP_GE: b = POP(); a = POP(); PUSH(a >= b); break;
        case OP_EQ: b = POP(); a = POP(); PUSH(a == b); break;
        case OP_NE: b = POP(); a = POP(); PUSH(a != b); break;
        case OP_AND: b = POP(); a = POP(); PUSH(a != 0 && b != 0); break;
        case OP_OR: b = POP(); a = POP(); PUSH(a != 0 || b != 0); break;
        case OP_NOT: a = POP(); PUSH(a == 0); break;
        case OP_JZ: {
            uint32_t t = (uint32_t)c[pc] | (uint32_t)c[pc + 1] << 8;
            pc += 2;
            if (POP() == 0) pc = t;
            break;
        }
        case OP_JMP: pc = (uint32_t)c[pc] | (uint32_t)c[pc + 1] << 8; break;
        case OP_CALL: {
            uint8_t f = c[pc++];
            int32_t v = 0;
            switch (f) {
            case F_DIST: v = s->dist; break;
            case F_ANG: v = s->angle; break;
            case F_VE: v = s->visible; break;
            case F_VIDA: v = s->health; break;
            case F_VIDA_MAX: v = s->health_max; break;
            case F_VIDA_JOG: v = s->player_health; break;
            case F_TEMPO: v = s->state_ms; break;
            case F_ALCANCE: v = s->attack_range; break;
            case F_VISAO: v = s->sight_range; break;
            case F_ANIM_ACABOU: v = s->anim_done; break;
            case F_LANTERNA: v = s->flashlight; break;
            case F_OUVIU: v = s->heard; break;       /* Bloco 4: os sensores novos */
            case F_COSTAS: v = s->back; break;
            case F_ALERTA: v = s->alert; break;
            case F_ALIADOS: v = s->allies; break;
            case F_COBERTURA: v = s->cover; break;
            case F_VAGA: v = s->vaga; break;
            case F_ALEAT: {
                int32_t n = POP();
                m->rand = m->rand * 1103515245u + 12345u;
                v = n <= 0 ? 0 : (int32_t)((m->rand >> 16) % (uint32_t)n);
                break;
            }
            case F_ABS: a = POP(); v = a < 0 ? (int32_t)(0u - (uint32_t)a) : a; break;
            case F_MIN: b = POP(); a = POP(); v = a < b ? a : b; break;
            case F_MAX: b = POP(); a = POP(); v = a > b ? a : b; break;
            default: break;
            }
            PUSH(v);
            break;
        }
        case OP_ACT:
            switch (c[pc++]) {
            case A_PARAR: it->move = AI_MOVE_NONE; it->turn = 0; break;
            case A_ANDAR_PARA: it->run = POP() != 0; it->move = AI_MOVE_TO; break;
            case A_FUGIR: it->run = POP() != 0; it->move = AI_MOVE_AWAY; break;
            case A_FRENTE: it->run = POP() != 0; it->move = AI_MOVE_AHEAD; break;
            case A_OLHAR: it->look = 1; break;
            case A_GIRAR: it->turn = POP(); break;
            case A_ATACAR: it->attack = 1; break;
            case A_AGARRAR: it->attack = 2; break;     /* Bloco 2: o golpe vira o agarrão */
            case A_ARREMESSAR: it->attack = 3; break;  /* Bloco 2: o agarrão do chefe que arremessa */
            case A_ANIMAR: it->anim = POP(); break;
            case A_SOM: it->sound = POP(); break;
            case A_EMITIR: it->signal = POP(); break;
            case A_ALERTAR: it->alert = 1; break;      /* Bloco 4 */
            case A_ATIRAR: it->attack = 4; break;
            case A_COBERTURA: it->run = POP() != 0; it->move = AI_MOVE_COVER; break;
            case A_PERSEGUIR_SALAS: it->stalk = 1; break;
            case A_VAGAS: it->vagas = POP(); break;    /* E3 */
            case A_RODEAR: it->run = POP() != 0; it->move = AI_MOVE_RODEAR; break;
            default: break;
            }
            break;
        case OP_GOTO:
            m->state = c[pc];
            m->changed = 1;
            return ops;
        default: return ops;
        }
    }
#undef POP
#undef PUSH
    return ops;
}
