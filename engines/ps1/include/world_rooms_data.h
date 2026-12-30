/**
 * AUTO-GERADO PELO GAME DIRECTOR WORLD EXPORTER (DESKTOP STUDIO)
 * Target de Hardware: Sony PlayStation 1 (MIPS R3000A / PSn00bSDK)
 * Restricoes de Silicio: Zero Float, Zero Malloc, Alinhamento DMA 4 Bytes.
 */

#ifndef WORLD_ROOMS_DATA_H
#define WORLD_ROOMS_DATA_H

#include <stdint.h>
#include <stddef.h>
#include "ps1_opt.h"
#include "world_rooms.h"

#ifndef _WORLD_ENTITY_DEFINED
#define _WORLD_ENTITY_DEFINED
typedef struct {
    uint32_t entity_id;
    uint16_t type;
    uint16_t flags;
    int32_t  pos_x_q16;
    int32_t  pos_y_q16;
    int32_t  pos_z_q16;
    int16_t  rot_yaw_q12;
    int16_t  rot_pitch_q12;
    int16_t  rot_roll_q12;
    int16_t  scale_q12;
    int16_t  rot_mat_q12[3][3]; /* Matriz de rotacao GTE 3x3 em Q12 (4096 = 1.0) */
    const char *mesh_asset;
} WorldEntityDefinition;
#endif

/* Tabela canonica de salas consumida diretamente pelo runtime MIPS */
#ifndef _WORLD_ROOM_TYPE_DEFINED
#define _WORLD_ROOM_TYPE_DEFINED
typedef RoomDefinition WorldRoom;
#endif

extern const WorldRoom g_WorldRooms[];
extern const uint32_t g_WorldRoomCount;

/* Compatibilidade retrograda com identificadores de exportador */
#define g_ExportedWorldRooms g_WorldRooms
#define g_ExportedWorldRoomCount g_WorldRoomCount

extern const WorldEntityDefinition g_ExportedWorldEntities[];
extern const uint32_t g_ExportedWorldEntityCount;

const RoomDefinition* WorldRoomsData_GetRoom(uint32_t room_id);
const PortalDefinition* WorldRoomsData_FindPortal(const RoomDefinition *room, uint32_t target_id);
uint32_t WorldRoomsData_GetRoomEntities(uint32_t room_id, const WorldEntityDefinition **out_entities);

#endif /* WORLD_ROOMS_DATA_H */
