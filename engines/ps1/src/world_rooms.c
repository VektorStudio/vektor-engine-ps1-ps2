/**
 * @file world_rooms.c
 * @brief Implementacao do Subsistema de Salas e Transicoes do Mundo 3D (PS1).
 *
 * Consome diretamente os dados canonicos de 'world_rooms_data.h',
 * garantindo transicoes continuas e deterministas sem qualquer alocacao dinamica (Zero Malloc).
 */

#include "ps1_opt.h"
#include "world_rooms.h"
#include "world_rooms_data.h"

#include <string.h>

/* Tabela canônica de salas exportada pelo compilador de salas / diretor de mundo */
extern const RoomDefinition g_WorldRooms[];
extern const uint32_t g_WorldRoomCount;


const RoomDefinition* WorldRooms_GetRoom(uint32_t room_id)
{
    for (uint32_t i = 0; i < g_WorldRoomCount; ++i) {
        if (g_WorldRooms[i].id == room_id) {
            return &g_WorldRooms[i];
        }
    }
    return WorldRoomsData_GetRoom(room_id);
}

const PortalDefinition* WorldRooms_FindPortal(const RoomDefinition *room, uint32_t target_id)
{
    if (room != NULL && room->portals != NULL) {
        for (uint32_t i = 0; i < room->portal_count; ++i) {
            if (room->portals[i].target_room_id == target_id) {
                return &room->portals[i];
            }
        }
    }
    return WorldRoomsData_FindPortal(room, target_id);
}

uint32_t WorldRooms_GetEntities(uint32_t room_id, const WorldEntityDefinition **out_entities)
{
    return WorldRoomsData_GetRoomEntities(room_id, out_entities);
}

