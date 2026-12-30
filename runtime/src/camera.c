#include <stddef.h>
#include "camera.h"

/* P27 (13/11/2026): o seno pelo isin/icos do SDK (Fix12_Sin/Cos do math_fix.h, 4096 = 360 graus). A tabela de antes
 * ia de 10 em 10 graus (o "deg / 10" arredondava para baixo): a câmera andava em degraus de até 9 graus. Os campos
 * continuam em graus; cada grau vira 4096/360 (~11,4) unidades. */
static uint32_t GrausParaUnidades(int16_t deg) {
    return (uint32_t)(((int32_t)deg * 4096) / 360) & PS1_TRIG_LUT_MASK;
}

void Camera_Init(OrbitCamera* cam, fix16_t distance) {
    if (!cam) return;
    cam->position.x = 0;
    cam->position.y = TO_FIX16(2);
    cam->position.z = -distance;
    cam->target.x = 0;
    cam->target.y = 0;
    cam->target.z = 0;
    cam->distance = distance;
    cam->yaw_deg = 0;
    cam->pitch_deg = 20;
    cam->smooth_factor = TO_FIX16(1) / 10;
}

void Camera_SetTarget(OrbitCamera* cam, Vec3Fix target) {
    if (!cam) return;
    cam->target = target;
}

void Camera_UpdateOrbit(OrbitCamera* cam, int16_t delta_yaw, int16_t delta_pitch) {
    if (!cam) return;

    cam->yaw_deg = (int16_t)((cam->yaw_deg + delta_yaw) % 360);
    cam->pitch_deg = (int16_t)Fix16_Clamp(cam->pitch_deg + delta_pitch, 5, 80);

    uint32_t yaw = GrausParaUnidades(cam->yaw_deg), pitch = GrausParaUnidades(cam->pitch_deg);
    int32_t sin_yaw = Fix12_Sin(yaw), cos_yaw = Fix12_Cos(yaw);
    int32_t sin_pitch = Fix12_Sin(pitch), cos_pitch = Fix12_Cos(pitch);

    /* P27: sem int64 (o __muldi3). A distância (Q16) desce >> 4 antes de cada produto por um seno (Q12, até 4096):
     * faixa: |distância| < 2^23 (128 m), então (distância >> 4) x 4096 < 2^31 */
    int32_t d = cam->distance >> 4;
    fix16_t horiz = (d * cos_pitch) >> 8;           /* distância x cos(pitch), em Q16 */
    fix16_t off_x = ((horiz >> 4) * sin_yaw) >> 8;
    fix16_t off_y = (d * sin_pitch) >> 8;
    fix16_t off_z = ((horiz >> 4) * cos_yaw) >> 8;

    cam->position.x = cam->target.x + off_x;
    cam->position.y = cam->target.y + off_y;
    cam->position.z = cam->target.z - off_z;
}
