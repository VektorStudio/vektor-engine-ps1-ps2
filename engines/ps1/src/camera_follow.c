/**
 * ==============================================================================
 * PS1 ENGINE - A CÂMERA QUE SEGUE O JOGADOR E O MODO FOTO (ver include/camera_follow.h)
 * ==============================================================================
 */

/* o ps1_libgte.h (via world_rooms.h) declara NormalClip; a versão inline do psxgte.h conflitaria */
#define _PSXGTE_NO_INLINE_NORMALCLIP 1
#include "camera_follow.h"
#include "collision.h"
#include "input_map.h"
#include <psxgte.h>
#include <string.h>

static MATRIX s_view;
static int32_t s_eye[3];
static int s_have;          /* o olho já tem lugar (senão o próximo quadro começa no lugar, sem amortecer) */
static int s_photo;         /* modo foto ligado */
static int s_photo_ready;   /* a órbita do modo foto já foi montada */
static int32_t s_orb_hx, s_orb_hz; /* a direção da órbita no chão (Q12, da cabeça para o olho) */
static int32_t s_orb_pitch;        /* a altura da órbita (4096 = uma volta; + = olho acima) */
static int32_t s_orb_dist;         /* a distância da órbita (unidades) */
static int s_free_on;              /* Item 12/15: camera livre / twin-stick */
static int32_t s_free_yaw;         /* angulo 0..4095 */
static int32_t s_free_pitch;       /* -360..800 (~-31 a +70 graus) */

/* comprimento de um vetor em unidades (até ~37 m por eixo: o quadrado cabe em 32 bits sem sinal) */
static int32_t len3(int32_t x, int32_t y, int32_t z) {
    int32_t m = x < 0 ? -x : x, t = y < 0 ? -y : y, u = z < 0 ? -z : z;
    if (t > m) m = t;
    if (u > m) m = u;
    if (m > 36000) { /* longe demais: mede em 1/16 e volta */
        return (int32_t)Collision_Isqrt((uint32_t)((x >> 4) * (x >> 4) + (y >> 4) * (y >> 4) + (z >> 4) * (z >> 4))) << 4;
    }
    return (int32_t)Collision_Isqrt((uint32_t)(x * x) + (uint32_t)(y * y) + (uint32_t)(z * z));
}

/* o vetor com comprimento 4096 (Q12); 0 = vetor nulo */
static int norm3(int32_t v[3]) {
    int32_t l = len3(v[0], v[1], v[2]);
    if (l <= 0) return 0;
    for (int i = 0; i < 3; i++) v[i] = v[i] * 4096 / l;
    return 1;
}

int CameraFollow_LookAt(const int32_t eye[3], const int32_t at[3], MATRIX *out) {
    int32_t f[3] = { at[0] - eye[0], at[1] - eye[1], at[2] - eye[2] };
    if (!norm3(f)) return 0;
    /* a direita = baixo do mundo (0, 1, 0) × frente; olhando reto para cima ou para baixo, a direita do mundo */
    int32_t r[3] = { f[2], 0, -f[0] };
    if (!norm3(r)) {
        r[0] = 4096;
        r[1] = r[2] = 0;
    }
    /* o baixo da câmera = frente × direita */
    int32_t d[3] = { (f[1] * r[2] - f[2] * r[1]) >> 12, (f[2] * r[0] - f[0] * r[2]) >> 12, (f[0] * r[1] - f[1] * r[0]) >> 12 };
    for (int j = 0; j < 3; j++) {
        out->m[0][j] = (int16_t)r[j];
        out->m[1][j] = (int16_t)d[j];
        out->m[2][j] = (int16_t)f[j];
    }
    for (int i = 0; i < 3; i++) {
        int32_t s = 0;
        for (int j = 0; j < 3; j++) s += (int32_t)out->m[i][j] * eye[j] >> 12;
        out->t[i] = -s;
    }
    return 1;
}

int32_t CameraFollow_Arm(const RoomDefinition *room, const int32_t head[3], const int32_t want[3], int32_t out[3]) {
    int32_t dx = want[0] - head[0], dy = want[1] - head[1], dz = want[2] - head[2];
    int32_t full = len3(dx, dy, dz);
    int32_t y = (head[1] + want[1]) / 2; /* a caixa que ocupa a altura do meio do braço */
    int32_t t = 4096;
    if (room && full > 0 && !Collision_LineOfSight(room, head[0], head[2], want[0], want[2], y)) {
        /* a maior parte livre do braço: 6 passos de busca (1/64 do braço) */
        int32_t lo = 0, hi = 4096;
        for (int k = 0; k < 6; k++) {
            int32_t mid = (lo + hi) / 2;
            if (Collision_LineOfSight(room, head[0], head[2], head[0] + (dx * mid >> 12), head[2] + (dz * mid >> 12), y)) lo = mid;
            else hi = mid;
        }
        t = lo - CAMF_WALL_MARGIN * 4096 / full;
        int32_t tmin = CAMF_MIN_ARM * 4096 / full;
        if (t < tmin) t = tmin > 4096 ? 4096 : tmin;
    }
    out[0] = head[0] + (dx * t >> 12);
    out[1] = head[1] + (dy * t >> 12);
    out[2] = head[2] + (dz * t >> 12);
    return full * t >> 12;
}

void CameraFollow_Reset(void) {
    s_have = 0;
    s_photo = 0;
    s_photo_ready = 0;
}

void CameraFollow_SetPhoto(int on) {
    if (on && !s_photo) s_photo_ready = 0; /* a órbita começa de onde a câmera de agora está */
    s_photo = on ? 1 : 0;
    if (!on) s_have = 0;                   /* ao sair, a câmera de seguir volta no lugar */
}

int CameraFollow_Photo(void) { return s_photo; }
const MATRIX *CameraFollow_View(void) { return &s_view; }

void CameraFollow_Eye(int32_t eye[3]) {
    eye[0] = s_eye[0];
    eye[1] = s_eye[1];
    eye[2] = s_eye[2];
}

int CameraFollow_Update(const RoomDefinition *room, int32_t px, int32_t py, int32_t pz, int32_t fx, int32_t fz,
                        uint32_t vblanks, int32_t turn, int32_t pitch, int32_t zoom) {
    int follow = room && room->follow_dist > 0;
    if (!follow && !s_photo) {
        s_have = 0;
        return 0;
    }
    int32_t head[3] = { px, py - CAMF_HEAD_Y, pz };
    int32_t at[3] = { px + (fx * CAMF_LOOK_AHEAD >> 12), py - CAMF_HEAD_Y, pz + (fz * CAMF_LOOK_AHEAD >> 12) };
    int32_t want[3], eye[3];
    if (s_photo) {
        if (!s_photo_ready) {
            /* a órbita começa no olho de agora (seguindo) ou atrás do jogador (câmera fixa) */
            int32_t o[3] = { s_have ? s_eye[0] - head[0] : -fx, 0, s_have ? s_eye[2] - head[2] : -fz };
            int32_t hl = len3(o[0], 0, o[2]);
            s_orb_hx = hl > 0 ? o[0] * 4096 / hl : 0;
            s_orb_hz = hl > 0 ? o[2] * 4096 / hl : -4096;
            s_orb_pitch = 300; /* ~26 graus acima */
            s_orb_dist = s_have ? len3(s_eye[0] - head[0], s_eye[1] - head[1], s_eye[2] - head[2]) : 3 * 1024;
            if (s_orb_dist < 1024) s_orb_dist = 1024;
            s_photo_ready = 1;
        }
        uint32_t n = vblanks > 8u ? 8u : vblanks;
        /* girar: 2 graus por quadro no fim do direcional (24/4096 de volta) */
        int32_t a = turn * 24 * (int32_t)n >> 12;
        if (a) {
            int32_t c = icos(a), s = isin(a);
            int32_t hx = (s_orb_hx * c - s_orb_hz * s) >> 12, hz = (s_orb_hx * s + s_orb_hz * c) >> 12;
            int32_t hl = len3(hx, 0, hz);
            if (hl > 0) {
                s_orb_hx = hx * 4096 / hl;
                s_orb_hz = hz * 4096 / hl;
            }
        }
        s_orb_pitch += pitch * 16 * (int32_t)n >> 12;
        if (s_orb_pitch > 900) s_orb_pitch = 900;   /* até ~80 graus por cima */
        if (s_orb_pitch < -400) s_orb_pitch = -400; /* até ~35 graus por baixo */
        s_orb_dist -= zoom * 64 * (int32_t)n >> 12; /* + (R1) = perto */
        if (s_orb_dist < 600) s_orb_dist = 600;
        if (s_orb_dist > 8 * 1024) s_orb_dist = 8 * 1024;
        int32_t cp = icos(s_orb_pitch), sp = isin(s_orb_pitch);
        int32_t hd = s_orb_dist * cp >> 12;
        want[0] = head[0] + (s_orb_hx * hd >> 12);
        want[1] = head[1] - (s_orb_dist * sp >> 12); /* Y para baixo: acima = menos */
        want[2] = head[2] + (s_orb_hz * hd >> 12);
        CameraFollow_Arm(room, head, want, eye);
        at[0] = head[0];
        at[2] = head[2]; /* no modo foto, olha para o jogador */
        memcpy(s_eye, eye, sizeof(s_eye));
        s_have = 1;
    } else {
        want[0] = px - (fx * (int32_t)room->follow_dist >> 12);
        want[1] = py - (int32_t)room->follow_height;
        want[2] = pz - (fz * (int32_t)room->follow_dist >> 12);
        int32_t arm = CameraFollow_Arm(room, head, want, eye);
        if (!s_have) {
            memcpy(s_eye, eye, sizeof(s_eye));
            s_have = 1;
        } else {
            int32_t now = len3(s_eye[0] - head[0], s_eye[1] - head[1], s_eye[2] - head[2]);
            int walled = arm + 8 < len3(want[0] - head[0], want[1] - head[1], want[2] - head[2]);
            if (walled && arm < now) {
                memcpy(s_eye, eye, sizeof(s_eye)); /* a parede encurtou o braço: na hora, nunca atravessa */
            } else {
                int32_t k = (int32_t)(vblanks > 6u ? 6u : vblanks) * CAMF_DAMP_Q12;
                if (k > 4096) k = 4096;
                for (int i = 0; i < 3; i++) s_eye[i] += (eye[i] - s_eye[i]) * k >> 12;
                /* Item 12/15: revalida o olho amortecido contra paredes em quinas/movimento lateral */
                if (room) {
                    int32_t safe_eye[3];
                    CameraFollow_Arm(room, head, s_eye, safe_eye);
                    memcpy(s_eye, safe_eye, sizeof(s_eye));
                }
            }
        }
    }
    if (!CameraFollow_LookAt(s_eye, at, &s_view)) return 0;
    return 1;
}

void CameraFollow_FreeSet(int on, int32_t yaw_4096, int32_t pitch_4096) {
    s_free_on = on ? 1 : 0;
    s_free_yaw = yaw_4096 & 4095;
    if (pitch_4096 > 800) pitch_4096 = 800;
    if (pitch_4096 < -360) pitch_4096 = -360;
    s_free_pitch = pitch_4096;
}

int CameraFollow_FreeActive(void) { return s_free_on; }

void CameraFollow_FreeStep(int32_t right_x_q12, int32_t right_y_q12, int32_t sens_q12, uint32_t vblanks, int inv_y) {
    uint32_t n = vblanks > 8u ? 8u : vblanks;
    if (n == 0u) return;
    if (sens_q12 < 512) sens_q12 = 512;
    if (sens_q12 > 8192) sens_q12 = 8192;
    int32_t rx = Input_CurvaQ12((int16_t)right_x_q12, 2048);
    int32_t ry = Input_CurvaQ12((int16_t)(inv_y ? -right_y_q12 : right_y_q12), 2048);
    /* 1.8 graus/quadro na borda com sensibilidade 1.0 (4096): ~21/4096 volta */
    int32_t dyaw = (((rx * sens_q12) >> 12) * 21 * (int32_t)n) >> 12;
    int32_t dpitch = (((ry * sens_q12) >> 12) * 14 * (int32_t)n) >> 12;
    s_free_yaw = (s_free_yaw + dyaw) & 4095;
    s_free_pitch += dpitch;
    if (s_free_pitch > 800) s_free_pitch = 800;
    if (s_free_pitch < -360) s_free_pitch = -360;
}

int CameraFollow_UpdateModern(const RoomDefinition *room, int32_t px, int32_t py, int32_t pz, int32_t fx, int32_t fz,
                              uint32_t vblanks, int32_t right_x_q12, int32_t right_y_q12, int32_t sens_q12, int inv_y) {
    if (!s_free_on || s_photo) {
        return CameraFollow_Update(room, px, py, pz, fx, fz, vblanks, 0, 0, 0);
    }
    int32_t dist = (room && room->follow_dist > 0) ? (int32_t)room->follow_dist : 3 * 1024;
    CameraFollow_FreeStep(right_x_q12, right_y_q12, sens_q12, vblanks, inv_y);
    int32_t cy = icos(s_free_yaw), sy = isin(s_free_yaw);
    int32_t cp = icos(s_free_pitch), sp = isin(s_free_pitch);
    int32_t hd = (dist * cp) >> 12;
    int32_t head[3] = { px, py - CAMF_HEAD_Y, pz };
    int32_t want[3] = {
        head[0] - ((sy * hd) >> 12),
        head[1] - ((dist * sp) >> 12), /* Y para baixo no PS1: pitch positivo sobe o olho */
        head[2] - ((cy * hd) >> 12)
    };
    int32_t eye[3];
    int32_t arm = CameraFollow_Arm(room, head, want, eye);
    if (!s_have) {
        memcpy(s_eye, eye, sizeof(s_eye));
        s_have = 1;
    } else {
        int32_t now = len3(s_eye[0] - head[0], s_eye[1] - head[1], s_eye[2] - head[2]);
        int walled = arm + 8 < len3(want[0] - head[0], want[1] - head[1], want[2] - head[2]);
        if (walled && arm < now) {
            memcpy(s_eye, eye, sizeof(s_eye));
        } else {
            int32_t k = (int32_t)(vblanks > 6u ? 6u : vblanks) * CAMF_DAMP_Q12;
            if (k > 4096) k = 4096;
            for (int i = 0; i < 3; i++) s_eye[i] += (eye[i] - s_eye[i]) * k >> 12;
            if (room) {
                int32_t safe_eye[3];
                CameraFollow_Arm(room, head, s_eye, safe_eye);
                memcpy(s_eye, safe_eye, sizeof(s_eye));
            }
        }
    }
    int32_t at[3] = { head[0] + ((sy * CAMF_LOOK_AHEAD) >> 12), head[1], head[2] + ((cy * CAMF_LOOK_AHEAD) >> 12) };
    if (!CameraFollow_LookAt(s_eye, at, &s_view)) return 0;
    return 1;
}
