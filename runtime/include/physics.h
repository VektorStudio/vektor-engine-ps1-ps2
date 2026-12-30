#ifndef PHYSICS_H
#define PHYSICS_H

#include <stdint.h>
#include "math_fix.h"
#include "engine_types.h"

#define GRAVITY_FIX16      TO_FIX16(-9) // Gravidade ~-9.8 m/s² em ponto fixo
#define FIXED_TIMESTEP_30  (FIX16_ONE / 30) // dt de 33.3ms (30 Hz discretos)

typedef struct {
    Vec3Fix normal;  // Normal unitária do plano em Q12/Q16
    fix16_t distance; // Distância do plano até a origem
} CollisionPlane;

typedef struct {
    Vec3Fix position;
    Vec3Fix velocity;
    fix16_t radius;
    int is_grounded;
} PhysicsBody;

void Physics_InitBody(PhysicsBody* body, fix16_t x, fix16_t y, fix16_t z, fix16_t radius);
void Physics_IntegrateEuler(PhysicsBody* body, fix16_t dt);
void Physics_CollideWithFloorPlane(PhysicsBody* body, const CollisionPlane* plane);

#endif // PHYSICS_H
