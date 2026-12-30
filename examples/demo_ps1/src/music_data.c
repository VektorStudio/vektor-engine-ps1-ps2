/* Gerado pelo PS1 Engine Studio (MusicCodegen) a partir do music.json. Não edite à mão. */
#include "music_data.h"

const MusicTrack g_MusicTracks[9] = {
    { "TEMA", "Menu Downtempo (drifting & saturated)", "\\ASSETS\\COVERS\\CAPA02.TIM;1", "\\ASSETS\\XA\\MUS1.XA;1", 2, 1, 0, 0, 134, 20384 },
    { "FINAL", "Remember That Horror Synth", "\\ASSETS\\COVERS\\CAPA03.TIM;1", "\\ASSETS\\XA\\MUS1.XA;1", 3, 1, 1, 0, 75, 20384 },
    { "MORTE", "Dusty Tension Loop 1", "\\ASSETS\\COVERS\\CAPA04.TIM;1", "\\ASSETS\\XA\\MUS1.XA;1", 4, 1, 2, 0, 55, 20384 },
    { "VHS", "Vanity VHS Intro", "\\ASSETS\\COVERS\\CAPA05.TIM;1", "\\ASSETS\\XA\\MUS1.XA;1", 5, 0, 3, 0, 33, 20384 },
    { "PERSEG", "Shifting Creatures", "\\ASSETS\\COVERS\\CAPA06.TIM;1", "\\ASSETS\\XA\\MUS1.XA;1", 6, 1, 4, 0, 84, 20384 },
    { "HALL_S1", "Nasty Drone Ambience + clock_room", "\\ASSETS\\COVERS\\CAPA07.TIM;1", "\\ASSETS\\XA\\MUS1.XA;1", 7, 1, 5, 0, 136, 20384 },
    { "PERSE_T1", "Shifting Creatures + clock_room", "\\ASSETS\\COVERS\\CAPA08.TIM;1", "\\ASSETS\\XA\\MUS1.XA;1", 8, 1, 6, 0, 84, 20384 },
    { "CORRE_S2", "Decayed Liminal Entities + night_respiration", "\\ASSETS\\COVERS\\CAPA09.TIM;1", "\\ASSETS\\XA\\MUS1.XA;1", 9, 1, 7, 0, 50, 20384 },
    { "CIDAD_S3", "Dead City Ambience + rain-street-01", "\\ASSETS\\COVERS\\CAPA10.TIM;1", "\\ASSETS\\XA\\MUS2.XA;1", 10, 1, 0, 0, 51, 7640 },
};
const uint32_t g_MusicTrackCount = 9;
const uint8_t g_MusicXa = 1;
const uint8_t g_MusicUse[MUSIC_USE_COUNT] = { 2, 2, 3, 3, 4, 5, 6 };

const RoomMusic g_RoomMusic[4] = {
    { 1, 7, 100, 8, 0 },
    { 2, 9, 80, 0, 0 },
    { 3, 10, 110, 0, 0 },
    { 4, 10, 120, 0, 0 },
};
const uint32_t g_RoomMusicCount = 4;

const MusicScare g_Scares[6] = {
    { "TROVAO", 3, 0, 70, 0, 1, 95, 0, { -1024, -3072, -1024 }, { 1024, 0, 1024 }, 15000, 40000 }, /* Trov\303\243o forte na rua */
    { "TROVA2", 4, 0, 70, 0, 1, 95, 0, { -1024, -3072, -1024 }, { 1024, 0, 1024 }, 20000, 45000 }, /* Trov\303\243o forte na avenida */
    { "SINO", 2, 1, 100, 1, 0, 90, 1, { -1536, -3072, 3072 }, { 1536, 0, 5120 }, 0, 0 }, /* Sino fantasma no meio do corredor */
    { "CAIXA", 1, 2, 60, 0, 0, 80, 0, { -1024, -3072, -1024 }, { 1024, 0, 1024 }, 8000, 15000 }, /* Caixinha de m\303\272sica no hall */
    { "PASSOS", 2, 0, 50, 0, 0, 85, 0, { -1024, -3072, -1024 }, { 1024, 0, 1024 }, 20000, 50000 }, /* Passo molhado atr\303\241s do jogador */
    { "BAU", 1, 3, 100, 1, 0, 90, 0, { 563, -2048, 3840 }, { 3533, 0, 6400 }, 0, 0 }, /* Rangido ao examinar o ba\303\272 */
};
const uint32_t g_ScareCount = 6;
const uint32_t g_ChaseCalmMs = 5000;
const CoverCheck g_CoverCheck = { 0, { 72, 57, 92 }, 0 };
const uint16_t g_ScareCheck[6] = { 4, 3, 1, 1, 1, 1 };
