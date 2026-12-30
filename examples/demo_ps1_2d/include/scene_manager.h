/*
 * DT-451 (03/12/2026): o scene_manager.h do jogo 2D. O fmv.c da engine 3D (o vídeo da marca na abertura) pede duas
 * arenas para os quadros do vídeo; o 2D não tem salas, então as arenas são dois buffers próprios (video2d.c). Este
 * arquivo fica no include/ do projeto, que vem antes do da engine no Makefile.
 */
#ifndef SCENE_MANAGER_H
#define SCENE_MANAGER_H

#include <stdint.h>

/* o quadro do vídeo (FmvFrame) tem ~160 KB: o _Static_assert do fmv.c confere que cabe */
#define SCENE_ARENA_SIZE (164 * 1024)
#define ARENA_A 0
#define ARENA_B 1

uint8_t *SceneManager_ArenaBuffer(int idx);

#endif
