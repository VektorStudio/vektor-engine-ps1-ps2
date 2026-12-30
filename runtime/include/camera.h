#ifndef CAMERA_H
#define CAMERA_H

#include <stdint.h>
#include "math_fix.h"

typedef struct {
    Vec3Fix position;
    Vec3Fix target;
    fix16_t distance;
    int16_t yaw_deg;
    int16_t pitch_deg;
    fix16_t smooth_factor; // Q16.16 (ex: 0.1 * FIX16_ONE)
} OrbitCamera;

void Camera_Init(OrbitCamera* cam, fix16_t distance);
void Camera_SetTarget(OrbitCamera* cam, Vec3Fix target);
void Camera_UpdateOrbit(OrbitCamera* cam, int16_t delta_yaw, int16_t delta_pitch);

#endif // CAMERA_H
