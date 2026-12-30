/*
 * Os NPCs da sala (Bloco 3, 29/10): ver npc.h.
 */
#define _PSXGTE_NO_INLINE_NORMALCLIP 1
#include "npc.h"
#include "collision.h"
#include "game_combat.h"
#include "interaction.h"
#include "nav.h"
#include "room_render.h"
#include "script_vm.h"
#include "voz.h"

static Npc s_npc[NPC_MAX];
static uint32_t s_npc_n;
static const RoomDefinition *s_npc_room;
/* DT-445 (03/11): as pegadas do jogador (um ponto a cada 0,5 m andado, os 16 últimos): o caminho que ele fez já é um
 * caminho que dá para andar. Quem acompanha vai até a pegada mais nova que enxerga em linha livre, sem a busca da grade
 * (cada busca custava ~1550 linhas: o quadro travava quando a linha até o jogador estava bloqueada) */
#define NPC_PEGADAS 16
static int32_t s_peg_x[NPC_PEGADAS], s_peg_z[NPC_PEGADAS];
static uint32_t s_peg_n, s_peg_ult;
static uint32_t s_sorte = 0x1234567u;

static int32_t raio_do(const Npc *n) {
    int32_t r = n->anim.model ? n->anim.model->profile.hit_radius : 0;
    return r > 0 ? r : NPC_RAIO;
}

int Npc_PushOut(int32_t *px, int32_t *pz, int32_t r) {
    int moveu = 0;
    for (uint32_t i = 0; i < s_npc_n; i++) {
        const Npc *n = &s_npc[i];
        if (n->fora) continue;
        int32_t min = raio_do(n) + r;
        int32_t dx = *px - n->x, dz = *pz - n->z;
        if (dx >= min || dx <= -min || dz >= min || dz <= -min) continue;
        uint32_t d = Combat_Isqrt((uint32_t)(dx * dx + dz * dz));
        if (d >= (uint32_t)min) continue;
        if (d == 0) { /* em cima do NPC: sai pela frente dele */
            *px = n->x + (n->fx * min) / 4096;
            *pz = n->z + (n->fz * min) / 4096;
        } else {
            *px = n->x + dx * min / (int32_t)d;
            *pz = n->z + dz * min / (int32_t)d;
        }
        moveu = 1;
    }
    return moveu;
}

static uint32_t sorte(void) {
    s_sorte = s_sorte * 1103515245u + 12345u;
    return s_sorte >> 16;
}

/* o ângulo (4096 por volta) da direção (x, z): o mesmo do giro do jogador (x = seno, z = cosseno) */
static int32_t angulo(int32_t x, int32_t z) { return Combat_Atan2Deg(x, z) * 4096 / 360; }

static int32_t dif_angulo(int32_t a, int32_t b) {
    int32_t d = (a - b) & 4095;
    return d > 2048 ? d - 4096 : d;
}

static void sortear_alvo(Npc *n) {
    const RoomNpc *d = n->def;
    n->tx = d->position.vx + (d->half_w ? (int32_t)(sorte() % (2u * d->half_w + 1u)) - d->half_w : 0);
    n->tz = d->position.vz + (d->half_d ? (int32_t)(sorte() % (2u * d->half_d + 1u)) - d->half_d : 0);
}

void Npc_Spawn(const RoomNpc *defs, uint32_t count) {
    s_npc_n = 0;
    s_peg_n = 0; /* sala nova: as pegadas da outra sala não valem */
    for (uint32_t i = 0; defs && i < count && s_npc_n < NPC_MAX; i++) {
        const CharModel *m = Character_Find(defs[i].character);
        if (!m) continue;
        Npc *n = &s_npc[s_npc_n++];
        n->def = &defs[i];
        Character_Init(&n->anim, m);
        n->clip_parado = (int16_t)Character_FindClip(m, "parado");
        if (n->clip_parado < 0) n->clip_parado = 0;
        n->clip_andar = (int16_t)Character_FindClip(m, "andar");
        Character_Play(&n->anim, n->clip_parado, 1);
        n->x = defs[i].position.vx;
        n->y = defs[i].position.vy;
        n->z = defs[i].position.vz;
        n->fx = defs[i].facing_x;
        n->fz = defs[i].facing_z;
        n->tx = n->x;
        n->tz = n->z;
        n->olhar = 0;
        n->andando = 0;
        n->longe = 0;
        n->espera = (uint16_t)(60u + sorte() % 120u);
    }
}

/* 02/11: a flag do roteiro que mostra (pad[0]) e a que tira (pad[1]) */
static bool fora_pela_flag(const RoomNpc *d) {
    return (d->pad[0] && !Script_Flag(d->pad[0])) || (d->pad[1] && Script_Flag(d->pad[1]));
}

/* 02/11: o corpo vira aos poucos (1/4 por quadro) para a direção (ux, uz) em Q12 */
static void virar_para(Npc *n, int32_t ux, int32_t uz) {
    n->fx += (ux - n->fx) / 4;
    n->fz += (uz - n->fz) / 4;
    uint32_t l = Combat_Isqrt((uint32_t)(n->fx * n->fx + n->fz * n->fz));
    if (l) {
        n->fx = n->fx * 4096 / (int32_t)l;
        n->fz = n->fz * 4096 / (int32_t)l;
    }
}

/* 02/11: o NPC que acompanha (NPC_SEGUIR). Devolve 1 se andou neste quadro. */
static int seguir(Npc *n, const RoomDefinition *room, int32_t px, int32_t pz, uint32_t vblanks, uint32_t hz) {
    int32_t dx = px - n->x, dz = pz - n->z;
    uint32_t dist = Combat_Isqrt((uint32_t)(dx * dx + dz * dz));
    /* 03/11: o jogador encostando nele (a menos de 80 cm): sai da frente, de lado e um pouco para trás (para trás só,
     * ele recuava para onde o jogador ia e fechava de novo o caminho), pelo lado que a colisão deixa andar mais.
     * Parado perto, ele fechava a porta e o caminho até um achado nas salas apertadas */
    if (dist > 0 && dist < 820u) {
        int32_t passo = (int32_t)((uint32_t)NPC_SEGUE_PASSO * vblanks / hz);
        int32_t ax = -dx * 4096 / (int32_t)dist, az = -dz * 4096 / (int32_t)dist; /* para longe do jogador (Q12) */
        int32_t melhor_x = n->x, melhor_z = n->z, melhor = -1;
        for (int lado = -1; lado <= 1; lado += 2) {
            /* metade para longe, 0,87 de lado (60 graus) */
            int32_t vx = (ax * 2048 - lado * az * 3547) / 4096, vz = (az * 2048 + lado * ax * 3547) / 4096;
            int32_t x = n->x + vx * passo / 4096, z = n->z + vz * passo / 4096;
            if (room) Collision_Resolve(room, &x, &z, n->y, raio_do(n));
            int32_t andou = (x - n->x < 0 ? n->x - x : x - n->x) + (z - n->z < 0 ? n->z - z : z - n->z);
            if (andou > melhor) { melhor = andou; melhor_x = x; melhor_z = z; }
        }
        n->x = melhor_x;
        n->z = melhor_z;
        if (room) {
            int32_t chao = n->y;
            if (Collision_GroundY(room, n->x, n->z, n->y, &chao)) n->y = chao;
        }
        if (!n->andando) {
            n->andando = 1;
            if (n->clip_andar >= 0) Character_Play(&n->anim, n->clip_andar, 0);
        }
        return 1;
    }
    if (!n->andando && dist <= NPC_SEGUE_LONGE) return 0;
    if (n->andando && dist <= NPC_SEGUE_PERTO) {
        n->andando = 0;
        Character_Play(&n->anim, n->clip_parado, 0);
        return 0;
    }
    if (!n->andando) {
        n->andando = 1;
        if (n->clip_andar >= 0) Character_Play(&n->anim, n->clip_andar, 0);
    }
    int32_t ux = 0, uz = 0;
    /* 03/11: com a linha até o jogador livre, direto; a busca da grade só com algo no meio (refeita a cada célula que o
     * jogador anda, ela custava ~2000 linhas: o quadro travava ~3 vezes por segundo com a Claire andando) */
    bool direto = room && Nav_LineFree(n->x, n->z, px, pz, n->y);
    if (!direto && room) {
        /* a pegada mais nova que ele enxerga: anda até ela (a mais velha fica mais perto dele no caminho) */
        for (uint32_t k = 0; k < s_peg_n && k < NPC_PEGADAS; k++) {
            uint32_t j = (s_peg_ult + NPC_PEGADAS - k) % NPC_PEGADAS;
            if (Nav_LineFree(n->x, n->z, s_peg_x[j], s_peg_z[j], n->y)) {
                int32_t qx = s_peg_x[j] - n->x, qz = s_peg_z[j] - n->z;
                uint32_t ql = Combat_Isqrt((uint32_t)(qx * qx + qz * qz));
                if (ql > 64u) {
                    ux = qx * 4096 / (int32_t)ql;
                    uz = qz * 4096 / (int32_t)ql;
                }
                break;
            }
        }
    }
    if (!direto && ux == 0 && uz == 0) {
        /* com algo no meio: o alvo da busca (tx, tz, que quem acompanha não usa para passear) só muda quando o jogador
         * se afasta 2 m dele, e não a cada célula que ele anda */
        int32_t ex = (px - n->tx) / 16, ez = (pz - n->tz) / 16;
        if (ex * ex + ez * ez > 128 * 128) {
            n->tx = px;
            n->tz = pz;
        }
    }
    if (ux == 0 && uz == 0 && (direto || !room || !Nav_DirectionTo(n->x, n->y, n->z, n->tx, n->y, n->tz, &ux, &uz) || (ux == 0 && uz == 0))) {
        ux = dist ? dx * 4096 / (int32_t)dist : 0;
        uz = dist ? dz * 4096 / (int32_t)dist : 0;
    }
    int32_t v = dist > NPC_SEGUE_CORRE ? NPC_SEGUE_PASSO_LONGE : NPC_SEGUE_PASSO;
    int32_t passo = (int32_t)((uint32_t)v * vblanks / hz);
    n->x += ux * passo / 4096;
    n->z += uz * passo / 4096;
    if (room) {
        Collision_Resolve(room, &n->x, &n->z, n->y, raio_do(n));
        int32_t chao = n->y;
        if (Collision_GroundY(room, n->x, n->z, n->y, &chao)) n->y = chao;
    }
    virar_para(n, ux, uz);
    return 1;
}

void Npc_Update(const RoomDefinition *room, int32_t px, int32_t pz, uint32_t vblanks, uint32_t hz) {
    if (room && room != s_npc_room) {
        s_npc_room = room;
        Npc_Spawn(room ? room->npcs : NULL, room ? room->npc_count : 0u);
        /* 02/11: o que acompanha aparece a 1 m do jogador, do lado do lugar dele na cena (a porta por onde os dois vêm) */
        for (uint32_t i = 0; i < s_npc_n; i++) {
            Npc *n = &s_npc[i];
            if (!(n->def->timbre & NPC_SEGUIR)) continue;
            int32_t dx = n->x - px, dz = n->z - pz;
            uint32_t l = Combat_Isqrt((uint32_t)(dx * dx + dz * dz));
            if (l > 1024u) {
                n->x = px + dx * 1024 / (int32_t)l;
                n->z = pz + dz * 1024 / (int32_t)l;
            }
            Collision_Resolve(room, &n->x, &n->z, n->y, raio_do(n));
            int32_t chao = n->y;
            if (Collision_GroundY(room, n->x, n->z, n->y, &chao)) n->y = chao;
        }
    }
    if (!hz) hz = 60u;
    {
        int32_t ex = px - s_peg_x[s_peg_ult], ez = pz - s_peg_z[s_peg_ult];
        if (s_peg_n == 0 || ex * ex + ez * ez > 512 * 512) {
            s_peg_ult = s_peg_n == 0 ? 0u : (s_peg_ult + 1u) % NPC_PEGADAS;
            s_peg_x[s_peg_ult] = px;
            s_peg_z[s_peg_ult] = pz;
            if (s_peg_n < NPC_PEGADAS) s_peg_n++;
        }
    }
    for (uint32_t i = 0; i < s_npc_n; i++) {
        Npc *n = &s_npc[i];
        n->fora = (uint8_t)fora_pela_flag(n->def);
        if (n->fora) continue;
        /* P28: longe do jogador, parado (nem o clipe anda); o que acompanha o jogador nunca fica */
        n->longe = (uint8_t)(!(n->def->timbre & NPC_SEGUIR) && Combat_Longe(n->x - px, n->z - pz, n->longe));
        if (n->longe) continue;
        bool falando = Voz_Falante() == n->anim.model;
        if ((n->def->timbre & NPC_SEGUIR) && !falando) {
            seguir(n, room, px, pz, vblanks, hz);
            goto olhar;
        }
        /* DT-439: o jogador encostado (até 30 cm além dos dois corpos): o NPC para de andar e espera ele sair */
        {
            int32_t ex = px - n->x, ez = pz - n->z, lim = raio_do(n) + 256 + 307;
            if (n->andando && ex < lim && ex > -lim && ez < lim && ez > -lim &&
                Combat_Isqrt((uint32_t)(ex * ex + ez * ez)) < (uint32_t)lim) {
                n->andando = 0;
                n->espera = 60u;
                Character_Play(&n->anim, n->clip_parado, 0);
            }
        }
        /* andar na caixa (o parado e o que fala ficam) */
        if ((n->def->half_w || n->def->half_d) && !falando) {
            if (!n->andando) {
                uint32_t e = vblanks * 60u / hz;
                n->espera = (uint16_t)(n->espera > e ? n->espera - e : 0u);
                if (!n->espera) {
                    sortear_alvo(n);
                    n->andando = 1;
                    if (n->clip_andar >= 0) Character_Play(&n->anim, n->clip_andar, 0);
                }
            } else {
                int32_t dx = n->tx - n->x, dz = n->tz - n->z;
                uint32_t dist = Combat_Isqrt((uint32_t)(dx * dx + dz * dz));
                int32_t passo = (int32_t)(NPC_PASSO * vblanks / hz);
                if (dist <= (uint32_t)passo || dist == 0u) {
                    n->x = n->tx;
                    n->z = n->tz;
                    n->andando = 0;
                    n->espera = (uint16_t)(120u + sorte() % 180u); /* 2 a 5 s */
                    Character_Play(&n->anim, n->clip_parado, 0);
                } else {
                    int32_t ux = dx * 4096 / (int32_t)dist, uz = dz * 4096 / (int32_t)dist;
                    n->x += ux * passo / 4096;
                    n->z += uz * passo / 4096;
                    virar_para(n, ux, uz); /* o corpo vira para onde anda, aos poucos */
                }
            }
        }
    olhar:;
        /* a cabeça olha o jogador perto (até 70 graus para cada lado), aos poucos; longe, volta para a frente */
        int32_t dx = px - n->x, dz = pz - n->z, alvo = 0;
        if (dx * dx + dz * dz < NPC_OLHA_DIST * NPC_OLHA_DIST) {
            alvo = dif_angulo(angulo(dx, dz), angulo(n->fx, n->fz));
            if (alvo > NPC_OLHA_MAX) alvo = NPC_OLHA_MAX;
            if (alvo < -NPC_OLHA_MAX) alvo = -NPC_OLHA_MAX;
        }
        n->olhar += (alvo - n->olhar) / 6;
        Character_Advance(&n->anim, vblanks, hz);
    }
}

bool Npc_TryTalk(int32_t px, int32_t pz, int32_t pfx, int32_t pfz) {
    Npc *best = NULL;
    uint32_t best_d = NPC_FALA_DIST;
    for (uint32_t i = 0; i < s_npc_n; i++) {
        Npc *n = &s_npc[i];
        if (!n->def->line_count || n->fora) continue;
        int32_t dx = n->x - px, dz = n->z - pz;
        uint32_t d = Combat_Isqrt((uint32_t)(dx * dx + dz * dz));
        /* na frente do jogador: o ângulo até o NPC a menos de 60 graus de onde ele olha */
        if (d > best_d || (d > 0u && (dx * pfx + dz * pfz) / (int32_t)d < 2048)) continue;
        best = n;
        best_d = d;
    }
    if (!best) return false;
    /* o NPC vira para o jogador (o corpo inteiro) e para de andar */
    int32_t dx = px - best->x, dz = pz - best->z;
    uint32_t l = Combat_Isqrt((uint32_t)(dx * dx + dz * dz));
    if (l) {
        best->fx = dx * 4096 / (int32_t)l;
        best->fz = dz * 4096 / (int32_t)l;
    }
    best->olhar = 0;
    if (best->andando) {
        best->andando = 0;
        best->espera = 90u;
        Character_Play(&best->anim, best->clip_parado, 0);
    }
    Interaction_ShowMessageVoice(best->def->lines, best->def->line_count, (uint8_t)(best->def->timbre & ~NPC_SEGUIR),
                                 best->anim.model);
    return true;
}

uint32_t Npc_Draw(uint32_t *ot, uint32_t ot_length, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size) {
    uint32_t drawn = 0;
    const MATRIX *v = RoomRender_View();
    /* a postura da cabeça é a mesma da mira do jogador: guardada e devolvida depois dos NPCs */
    const CharModel *aim_m;
    int32_t aim_t, aim_l;
    Character_GetAimPose(&aim_m, &aim_t, &aim_l);
    for (uint32_t i = 0; i < s_npc_n; i++) {
        Npc *n = &s_npc[i];
        if (n->fora || n->longe) continue;
        if (!RoomRender_SphereVisible(v, n->x, n->y - 768, n->z, COMBAT_CHAR_CULL_RADIUS)) continue;
        MATRIX world = { { { (int16_t)n->fz, 0, (int16_t)n->fx }, { 0, 4096, 0 }, { (int16_t)-n->fx, 0, (int16_t)n->fz } }, { n->x, n->y, n->z } };
        int32_t chao = 0;
        if (!s_npc_room || !Collision_GroundY(s_npc_room, n->x, n->z, n->y, &chao)) chao = n->y;
        Character_DrawShadow(n->x, chao, n->z, CHAR_SHADOW_RADIUS, v, ot, ot_length, prim_pool, prim_offset, pool_size);
        Character_SetAimPose(n->anim.model, 0, n->olhar);
        drawn += Character_Draw(&n->anim, &world, v, ot, ot_length, prim_pool, prim_offset, pool_size);
    }
    Character_SetAimPose(aim_m, aim_t, aim_l);
    return drawn;
}

uint32_t Npc_Count(void) { return s_npc_n; }

void Npc_Reset(void) {
    s_npc_n = 0;
    s_npc_room = NULL;
}

const Npc *Npc_Get(uint32_t i) { return i < s_npc_n ? &s_npc[i] : NULL; }
