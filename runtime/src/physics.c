#include <stddef.h>
#include "physics.h"

void Physics_InitBody(PhysicsBody* body, fix16_t x, fix16_t y, fix16_t z, fix16_t radius) {
    if (!body) return;
    body->position.x = x;
    body->position.y = y;
    body->position.z = z;
    body->velocity.x = 0;
    body->velocity.y = 0;
    body->velocity.z = 0;
    body->radius = radius;
    body->is_grounded = 0;
}

void Physics_IntegrateEuler(PhysicsBody* body, fix16_t dt) {
    if (!body) return;

    // Aplica gravidade se não estiver no solo
    if (!body->is_grounded) {
        fix16_t grav_delta = Fix16_Mul(GRAVITY_FIX16, dt);
        body->velocity.y += grav_delta;
    }

    // Integração determinística de posição: pos += vel * dt
    body->position.x += Fix16_Mul(body->velocity.x, dt);
    body->position.y += Fix16_Mul(body->velocity.y, dt);
    body->position.z += Fix16_Mul(body->velocity.z, dt);

    body->is_grounded = 0;
}

void Physics_CollideWithFloorPlane(PhysicsBody* body, const CollisionPlane* plane) {
    if (!body || !plane) return;

    // Distância do ponto ao plano: d = (pos . normal) - plane_dist
    fix16_t dot = Fix16_Mul(body->position.x, plane->normal.x) +
                  Fix16_Mul(body->position.y, plane->normal.y) +
                  Fix16_Mul(body->position.z, plane->normal.z);
    fix16_t dist = dot - plane->distance;

    // Penetração no plano do solo considerando raio da entidade
    if (dist < body->radius) {
        fix16_t penetration = body->radius - dist;
        body->position.x += Fix16_Mul(plane->normal.x, penetration);
        body->position.y += Fix16_Mul(plane->normal.y, penetration);
        body->position.z += Fix16_Mul(plane->normal.z, penetration);

        // Zera velocidade normal que penetra o plano
        fix16_t vel_dot = Fix16_Mul(body->velocity.x, plane->normal.x) +
                          Fix16_Mul(body->velocity.y, plane->normal.y) +
                          Fix16_Mul(body->velocity.z, plane->normal.z);
        if (vel_dot < 0) {
            body->velocity.x -= Fix16_Mul(plane->normal.x, vel_dot);
            body->velocity.y -= Fix16_Mul(plane->normal.y, vel_dot);
            body->velocity.z -= Fix16_Mul(plane->normal.z, vel_dot);
        }

        body->is_grounded = 1;
    }
}
