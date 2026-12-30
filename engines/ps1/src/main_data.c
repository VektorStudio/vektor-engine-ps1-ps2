/*
 * P08 (21/11/2026): as tabelas fixas do main.c (o cubo do jogador de teste e a porta animada), tiradas dele sem mudar
 * nenhuma linha. Não compile este arquivo sozinho: o main.c o inclui no mesmo lugar onde as tabelas estavam.
 */
#ifndef MAIN_C_INCLUI_DADOS
#error "main_data.c é incluído pelo main.c; não o compile sozinho nem o ponha no ENGINE_C"
#endif

/* Geometria do Jogador (Cubo 3D) em Ponto Fixo Q12 da GTE */
/*
 * Jogador: bloco de 0,5 x 1,5 x 0,5 m em pé no chão (Y = 0 é o piso; para cima é -Y). Unidades do mundo: 1 m = 1024.
 * Antes usava Q12_ONE (4096) como se fosse "1,0": num mundo em que 1 m = 1024 isso dava um cubo de 8 m que
 * cobria a câmera inteira (DT-71).
 */
#define PLAYER_HALF_W 256
#define PLAYER_HEIGHT 1536
static const SVECTOR s_cube_vertices[8] = {
    { -PLAYER_HALF_W, -PLAYER_HEIGHT, -PLAYER_HALF_W, 0 },
    {  PLAYER_HALF_W, -PLAYER_HEIGHT, -PLAYER_HALF_W, 0 },
    { -PLAYER_HALF_W,  0,             -PLAYER_HALF_W, 0 },
    {  PLAYER_HALF_W,  0,             -PLAYER_HALF_W, 0 },
    { -PLAYER_HALF_W, -PLAYER_HEIGHT,  PLAYER_HALF_W, 0 },
    {  PLAYER_HALF_W, -PLAYER_HEIGHT,  PLAYER_HALF_W, 0 },
    { -PLAYER_HALF_W,  0,              PLAYER_HALF_W, 0 },
    {  PLAYER_HALF_W,  0,              PLAYER_HALF_W, 0 }
};

/* Topologia das 6 Faces Quadrangulares */
static const uint8_t s_cube_faces[6][4] = {
    { 0, 1, 2, 3 }, /* Frente */
    { 5, 4, 7, 6 }, /* Fundo  */
    { 4, 0, 6, 2 }, /* Esquerda */
    { 1, 5, 3, 7 }, /* Direita */
    { 4, 5, 0, 1 }, /* Topo   */
    { 2, 3, 6, 7 }  /* Base   */
};

/* Cores BGR Flat para as Faces do Cubo */
static const uint32_t s_face_colors[6] = {
    0x004040E0, /* Vermelho */
    0x00E04040, /* Azul     */
    0x0040E040, /* Verde    */
    0x00E0E040, /* Ciano    */
    0x00E040E0, /* Magenta  */
    0x0040E0E0  /* Amarelo  */
};

/* Vértices da Primitiva de Porta 3D Animada em Q12 */
static const SVECTOR s_door_vertices[4] = {
    { -512, -2048, 0, 0 },
    {  512, -2048, 0, 0 },
    { -512,     0, 0, 0 },
    {  512,     0, 0, 0 }
};
