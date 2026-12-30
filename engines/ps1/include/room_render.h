/**
 * ==============================================================================
 * PS1 ENGINE - DESENHO DA SALA (TMD DO VIEWPORT + ENTIDADES + CÂMERA DA SALA)
 * ==============================================================================
 * A geometria de cada sala é montada no Viewport 3D do Studio e exportada pelo WorldBuilder (Core) como um TMD
 * (\ASSETS\MODELS\SALAnnn.TMD) com triângulos lisos F3 (modo 20h: cor, normal, 3 vértices). As entidades têm TMD
 * próprio e a matriz de mundo pronta para a GTE; a câmera da sala vem como matriz de vista (mundo -> câmera).
 * Unidade: 1 metro = 1024. Eixos do PS1: Y para baixo.
 *
 * Desenho: RTPT (3 vértices), NCLIP para descartar faces de costas, AVSZ3 para a Ordering Table, luz direcional
 * fixa (a mesma da "Prévia PS1" do viewport) e neblina da sala pela GTE (DPCS, atmosphere.c).
 * ==============================================================================
 */

#ifndef ROOM_RENDER_H
#define ROOM_RENDER_H

#include <stdint.h>
#include <stdbool.h>
#include <stddef.h>
#include <psxgte.h>
#include "world_rooms.h"

#define ROOM_MAX_ENTITIES 32

/* Modelo TMD validado e apontado dentro de um buffer (sem cópia) */
typedef struct {
    const SVECTOR *verts;
    uint32_t       vert_count;
    const SVECTOR *normals;
    uint32_t       normal_count;
    const uint8_t *prims;
    uint32_t       prim_count;
    uint32_t       f3_count;      /* triângulos desenhados: F3 lisos + FT3 com textura */
    uint32_t       ft3_count;     /* dos quais com textura (modo 0x24 do Filefrmt) */
    uint32_t       prim_bytes;    /* tamanho de todas as primitivas (confere os pedaços da sala) */
    SVECTOR        center;        /* esfera que envolve os vértices (espaço do modelo) */
    int32_t        radius;
    /* a oclusão de ambiente (item 52a): o bloco "AOC1" do fim do arquivo (3 vértices x R, G, B por primitiva; 128 = nada
     * muda) ou NULL. A luz pronta da sala (lit_cache_build) multiplica uma vez, na entrada: custo zero por quadro. */
    const uint8_t *ao;
    /* a luz suavizada (item 60d): o bloco "SMN1" depois do da oclusão (3 cantos x X, Y, Z da normal x 127 por
     * primitiva) ou NULL. Só a luz pronta usa (na entrada da sala): custo zero por quadro. */
    const int8_t *smooth;
    /* a luz assada (A2, 26/10): o bloco "LUZ1" depois dos outros (3 cantos x R, G, B por primitiva; 128 = a cor de
     * base inteira, até 255 = ~2x) ou NULL. Com ele a luz pronta usa a cor do PC no lugar da conta da luz da sala. */
    const uint8_t *luz;
} TmdModel;

/*
 * Recorte pela câmera: a esfera (centro no mundo, raio, em unidades) está, ao menos em parte, dentro do campo de
 * visão da vista dada (tela 320x240, H do preset de atmosfera, plano próximo)? Só inteiros.
 */
int RoomRender_SphereVisible(const MATRIX *view, int32_t x, int32_t y, int32_t z, int32_t radius);
/* Liga/desliga o recorte (autoteste) e troca a vista (autoteste; NULL = a câmera da sala). */
void RoomRender_SetCulling(int on);
void RoomRender_SetViewOverride(const MATRIX *view);
const MATRIX *RoomRender_ViewOverride(void); /* F51: a de agora (NULL = nenhuma), para devolver depois de trocar */
/* Item 6 (23/10): as câmeras com gatilho da sala (cam_zones). Com o jogador (x, z em unidades) dentro de um gatilho, a
 * sala é vista pela câmera dele; fora de todos, fica a última (estilo Resident Evil); a câmera atual vale enquanto ele
 * estiver no gatilho dela (dois gatilhos sobrepostos não ficam trocando). Chamado a cada quadro. Devolve o gatilho em
 * uso (-1 = a câmera da sala). */
int RoomRender_CameraZone(int32_t x, int32_t z);
/* Força uma zona de câmera específica (-1 = volta ao comportamento padrão da sala). */
void RoomRender_ForceCameraZone(int idx);
/* Sobrescreve dinamicamente a luz direcional/ambiente da sala (NULL = restaura a da sala). */
void RoomRender_SetDynamicLight(const RoomLight *light);
/* CAMZONETEST: o autoteste das câmeras com gatilho (uma sala de mentira com dois gatilhos). Escreve no TTY. */
void RoomRender_CameraZoneSelfTest(void);

/* Pedaços do cenário e entidades que ficaram de fora no último quadro. */
uint32_t RoomRender_CulledChunks(void);
uint32_t RoomRender_CulledEntities(void);

/* Autoteste: a cor que a rotina de luz dá para a cor de base e o cosseno d (Q12, 0..4096) com a luz de uma sala. */
void RoomRender_ShadeForTest(const RoomLight *light, const uint8_t rgb[3], int32_t d, CVECTOR *out);
/* Autoteste das luzes pontuais: cor de uma face (normal Q12) num ponto do mundo, com a luz dada (a conta da luz pronta). */
void RoomRender_ShadeAtForTest(const RoomLight *light, const uint8_t rgb[3], const SVECTOR *point, const SVECTOR *n, CVECTOR *out);
/* Triângulos desenhados com degradê (Gouraud, perto de um poste) no último RoomRender_Draw. */
uint32_t RoomRender_GouraudDrawn(void);
/* Autoteste de desempenho: o modelo do cenário da sala ativa (NULL sem sala). */
const TmdModel *RoomRender_RoomModelForTest(void);

/*
 * Carregamento por distância (salas com células, room->cell_count > 0): o jogo diz onde está o jogador
 * (SetFocus, unidades) e, a cada quadro, Stream solta as células longe e carrega do CD até max_loads das que entraram
 * no raio (room->load_radius), com as texturas delas. A ativação da sala já carrega as de perto do foco.
 */
void RoomRender_SetFocus(int32_t x, int32_t y, int32_t z);
int RoomRender_Stream(int max_loads);
uint32_t RoomRender_CellsResident(void);
int RoomRender_CellIsResident(uint32_t cell);
uint32_t RoomRender_CellSlots(void);
uint32_t RoomRender_CellsNoSlot(void);
/* Liga/desliga as luzes pontuais (o autoteste mede o custo delas no quadro). */
void RoomRender_SetPointLights(int on);
/* A oclusão de ambiente (item 52a) na luz pronta: liga/desliga (o autoteste mede com e sem; vale na próxima ativação da
 * sala) e os vértices escurecidos por ela na última luz pronta montada. */
void RoomRender_SetAo(int on);
uint32_t RoomRender_AoCorners(void);
/* A2 (26/10): a luz assada do PC na luz pronta: liga/desliga (autoteste; vale na próxima ativação da sala) e quantos
 * cantos a usaram desde a ativação. LUZTEST: um TMD feito à mão com o bloco LUZ1 e duas lâmpadas (uma já assada, uma
 * ligável): devolve 1 se a cor do canto é a do PC mais só a lâmpada ligável; msg recebe o resumo (até 200 bytes). */
void RoomRender_SetLuzAssada(int on);
uint32_t RoomRender_LuzCorners(void);
int RoomRender_LuzSelfTest(char *msg);
/* A4: a luz de um modelo (personagem, entidade) pelas sondas da sala no ponto (x, z) do mundo: amb = R, G, B em Q12
 * (4096 = 1,0) e sol = a parte da luz direcional que chega ali (0..128). 0 = a sala não tem sondas.
 * PROBETEST: uma grade de 2 x 2 feita à mão (o meio é a média, o canto é o ponto, fora da grade fica a borda). */
int RoomRender_ProbeLight(const RoomDefinition *room, int32_t x, int32_t z, int32_t amb[3], int32_t *sol);
int RoomRender_ProbeSelfTest(char *msg);
/* item 60d: liga/desliga a normal suave na luz pronta (autoteste) e quantos cantos a usaram desde a ativação da sala */
void RoomRender_SetSmooth(int on);
uint32_t RoomRender_SmoothCorners(void);
/* SMOOTHTEST: o bloco lido de um TMD feito à mão (dois triângulos dobrados) e a luz contínua na aresta comum.
 * Devolve 1 se passou; msg recebe o resumo (até 160 bytes). */
int RoomRender_SmoothSelfTest(char *msg);
/* item 60e: quantos triângulos de reflexo de metal saíram no último desenho da sala */
uint32_t RoomRender_ReflexoDrawn(void);
/* REFLEXOTEST: a UV do reflexo pela normal vista da câmera e a 2ª passada (somada) do TMD do SMOOTHTEST.
 * Devolve 1 se passou; msg recebe o resumo (até 200 bytes). */
int RoomRender_ReflexoSelfTest(char *msg);
/* DT-421: quantos triângulos misturados (vidro, água) saíram desde o início; SEMITRANSTEST (devolve 1 se passou) */
uint32_t RoomRender_SemiDrawn(void);
/* F62: o modo fantasma do desenho com textura dos modelos (os personagens): liso na cor dada, somado à tela. Ligar zera a
 * conta dos triângulos do fantasma. */
void RoomRender_Fantasma(int ligar, uint8_t r, uint8_t g, uint8_t b);
uint32_t RoomRender_FantasmaTris(void);
int RoomRender_SemiSelfTest(char *msg);
/* Autoteste: a cor (0..255) multiplicada pelo byte do fator como a luz pronta faz (c * f / 128, até 255). */
uint8_t RoomRender_AoApply(uint8_t c, uint8_t f);
/* Triângulos do cenário acesos por alguma luz pontual no último RoomRender_Draw. */
uint32_t RoomRender_PointLitTriangles(void);

#define ROOM_MAX_TEXTURES 16

/* Texturas da sala carregadas na VRAM ao entrar (as posições vêm do build, gravadas nas TIM e nos TMD). */
uint32_t RoomRender_TexturesLoaded(void);
/* Triângulos com textura desenhados no último quadro. */
uint32_t RoomRender_TexturedDrawn(void);

/* Valida o TMD (cabeçalho, 1 objeto, offsets e índices dentro do buffer) e aponta o modelo para os dados. */
bool Tmd_Bind(TmdModel *m, const uint8_t *data, uint32_t size);

/*
 * O Tmd_Bind em pedaços (o Hollow Creek, 25/10): conferir os vértices e os triângulos de um TMD grande leva mais de um
 * quadro (medido: 155 linhas na sala de 448 triângulos), então o trabalho em segundo plano da porta sem tela de
 * carregamento confere em pedaços. O Tmd_Bind é o mesmo trabalho até o fim de uma vez.
 */
typedef struct TmdBindJob {
    TmdModel *m;
    const uint8_t *data, *p;
    uint32_t size, base_off, vert_top, norm_top, nvert, nnorm, nprim, v, i;
    int32_t lo[3], hi[3];
    uint8_t stage; /* 0 os vértices (a esfera), 1 os triângulos, 2 pronto */
} TmdBindJob;
/* o cabeçalho (sem passar pelos vértices nem pelos triângulos); false = o TMD não serve */
bool Tmd_BindStart(TmdBindJob *j, TmdModel *m, const uint8_t *data, uint32_t size);
/* até 'max' vértices ou triângulos: 1 = pronto, 0 = falta, -1 = o TMD estragado */
int Tmd_BindStep(TmdBindJob *j, uint32_t max);

/*
 * Ativa a sala: lê do CD o TMD da sala e os das entidades para dentro da arena (sem malloc), aponta a câmera.
 * Devolve o número de triângulos carregados (sala + entidades) ou -1 se algum arquivo falhar.
 */
int RoomRender_Activate(const RoomDefinition *room, uint8_t *arena, uint32_t capacity);
/* Item 58, 0 (23/10): quanto a última ativação levou nas texturas (do CD para a VRAM), em vblanks. */
uint32_t RoomRender_ActivateTexVblanks(void);
/* A paleta animada da sala (item 58, 1c): anda vblanks e manda para a VRAM as faixas que deram um passo. */
void RoomRender_TickPalette(uint32_t vblanks);
/* Quantos passos de paleta já foram para a VRAM (o gate olha). */
uint32_t RoomRender_PaletteSteps(void);
/* PALCYCLETEST: uma faixa gira na VRAM no tempo certo e volta depois de uma volta inteira. */
void RoomRender_PaletteSelfTest(void);

/*
 * Item 59a: a sala do outro lado de uma porta sem tela de carregamento, desenhada pela abertura (recortada nela por
 * DR_AREA). SetLink: o TMD dela (já na memória), onde fica a origem dela nesta sala e os 4 cantos da abertura; DrawLink
 * a cada quadro, depois do RoomRender_Draw (draw_x/draw_y: a tela na VRAM; w/h: o tamanho dela). RoomTmdBytes: o TMD
 * da sala ativa no começo da arena dela.
 */
int RoomRender_SetLink(const RoomDefinition *other, const uint8_t *tmd, uint32_t size, const SVECTOR *offset, const SVECTOR *opening);
/* Item 59b: o mesmo SetLink sem montar a luz pronta, que vai em pedaços pelo LinkBuildStep (1 = acabou; a abertura
 * passa a mostrar a sala). */
int RoomRender_SetLinkStaged(const RoomDefinition *other, const uint8_t *tmd, uint32_t size, const SVECTOR *offset, const SVECTOR *opening);
int RoomRender_LinkBuildStep(uint32_t max_prims);
void RoomRender_ClearLink(void);
const RoomDefinition *RoomRender_LinkRoom(void);
uint32_t RoomRender_DrawLink(uint32_t *ot, uint32_t ot_length, uint8_t *pool, uint32_t *offset, uint32_t pool_size, int16_t draw_x,
                             int16_t draw_y, int16_t w, int16_t h);
uint32_t RoomRender_LinkDrawn(void);
uint32_t RoomRender_LinkCulled(void); /* os pedaços da outra sala fora da abertura no último DrawLink */
void RoomRender_LinkRect(int16_t *x, int16_t *y, int16_t *w, int16_t *h);
uint32_t RoomRender_RoomTmdBytes(void);
/* Item 59c: o fundo da abertura sem a outra sala (um quadro na cor média dela, com a neblina, na profundidade da
 * abertura). Devolve as primitivas (0 = a abertura atrás da câmera ou fora da lista). */
uint32_t RoomRender_DrawOpeningFill(uint32_t *ot, uint32_t ot_length, uint8_t *pool, uint32_t *offset, uint32_t pool_size,
                                    const RoomDefinition *other, const SVECTOR *opening);
/* Textura até (item 58, 1a): troca a distância da sala (unidades; 0 = sempre com textura, -1 = a da sala). */
void RoomRender_SetTexFar(int32_t units);
/* Os triângulos com textura desenhados lisos (longe) desde o último RoomRender_ResetCounters/desenho medido. */
uint32_t RoomRender_TexFarFlat(void);
/* a sala que a troca já leu do CD está no começo desta arena (bytes lidos): o próximo Activate não lê de novo (22/10); e
 * quantas vezes isso foi aproveitado */
void RoomRender_SetPreloaded(const char *tmd_name, const uint8_t *arena, uint32_t bytes);
uint32_t RoomRender_PreloadedUsed(void);
/* por que a última sala lida pela troca foi recusada (0 = aproveitada ou a marca sumiu; ver room_render.c) */
uint32_t RoomRender_PreloadMotivo(void);
/* G3 (11/11/2026): os bytes da arena que a última RoomRender_Activate ocupou */
uint32_t RoomRender_ActivateUsed(void);

/* Vista atual (câmera da sala ou a padrão: na origem olhando para +Z), com o tremor por cima. */
const MATRIX *RoomRender_View(void);
/* O tremor da câmera (item 52d): o deslocamento na tela (unidades da vista) e o giro (1/4096 de volta) em volta do eixo
 * da vista. Tudo 0 = sem tremor (a RoomRender_View devolve a vista de sempre). */
void RoomRender_SetShake(int32_t dx, int32_t dy, int32_t roll);
/* H3 (11/11/2026): a inclinação da câmera (giro da imagem que fica, somado ao do tremor; 4096 = uma volta; 0 = reta) */
void RoomRender_SetTilt(int32_t roll);

/*
 * Desenha a sala e as entidades na OT. prim_pool/prim_offset/pool_size: buffer de primitivas do quadro.
 * Devolve quantos triângulos entraram na OT (os de costas e os fora da tela não contam).
 */
uint32_t RoomRender_Draw(uint32_t *ot, uint32_t ot_length, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size);
/* N1 (11/11/2026): o céu do último desenho: as faixas do degradê, as estrelas e a linha do horizonte na tela */
uint32_t RoomRender_SkyDrawn(void);
uint32_t RoomRender_SkyStarsDrawn(void);
int32_t RoomRender_SkyHorizon(void);
/* o céu de uma sala qualquer com a vista dada (o SKYTEST): as primitivas no fim da tabela */
uint32_t RoomRender_DrawSky(const RoomDefinition *r, const MATRIX *v, uint32_t *ot, uint32_t ot_len, uint8_t *pool, uint32_t *off,
                            uint32_t pool_size);

/* Sala ativa, triângulos carregados e entidades (para o autoteste e o PERF) */
const RoomDefinition *RoomRender_ActiveRoom(void);

/* Refaz as luzes pontuais e a luz pronta do cenário da sala ativa (o script apagou ou acendeu uma luz; room_state.c) */
void RoomRender_Relight(void);

/* As luzes pontuais acesas da sala ativa (bit i = a luz i): as da sala menos as que o script apagou */
uint8_t RoomRender_PointMask(void);

/* A matriz de mundo da entidade i da sala ativa com o giro do script (girar); tmp guarda a girada */
const MATRIX *RoomRender_EntityWorld(uint32_t i, MATRIX *tmp);
/* F59: a esfera do modelo da entidade i da sala ativa no mundo (o centro e o raio) e a cor do 1º triângulo liso (cinza
 * sem ele): o objeto que quebra solta os cacos dali, na cor dele. 0 = não há. */
int RoomRender_EntityBola(uint32_t i, int32_t c[3], int32_t *raio, uint8_t rgb[3]);
uint32_t RoomRender_LoadedTriangles(void);
/* Triângulos descartados no último RoomRender_Draw: coordenada de tela saturada na GTE ou acima do limite da GPU
 * (1023 x 511 px). Devem ser 0 numa sala bem montada (o WorldBuilder subdivide os polígonos grandes). */
uint32_t RoomRender_RejectedTriangles(void);
/* R5: os pedaços na tela jogados fora no último quadro (o buraco perto da câmera) */
uint32_t RoomRender_LostTriangles(void);

/* Textura perto da câmera: limite do erro de textura em pixels (0 = desligado). Acima dele, o triângulo texturizado é
 * dividido em 4 antes de projetar, até 2 níveis (16 pedaços). RoomRender_TextureSplits: divisões no último quadro. */
void RoomRender_SetTextureCorrection(int32_t max_error_px);
/* G1 (11/11/2026): quantos níveis a divisão da textura torta pode descer (RR_AFFINE_SPLITS), para o AFFINETEST */
int RoomRender_AffineSplits(void);
/* Controle dinamico da subdivisao adaptativa anti-distorcao afim (0 = classico PS1, >0 = limite erro px). */
int32_t RoomRender_GetTextureCorrection(void);
/* Limita os niveis maximos de divisao por aresta (0..RR_AFFINE_SPLITS) para equilibrar CPU x nitidez. */
void RoomRender_SetAffineLevelCap(int max_levels);
uint32_t RoomRender_TextureSplits(void);
uint32_t RoomRender_EntityCount(void);

/*
 * LOD das entidades: o nível (0 = a malha inteira, 1..3 = ~50%, 25%, 10%) que a entidade i usa a uma profundidade
 * na câmera (unidades), os triângulos do modelo de um nível e quantas entidades foram desenhadas em cada nível no
 * último RoomRender_Draw.
 */
int RoomRender_EntityLodFor(uint32_t i, int32_t depth);
uint32_t RoomRender_EntityLodTriangles(uint32_t i, int level);
uint32_t RoomRender_LodDrawn(int level);

/*
 * Lanterna do jogador: um cone de luz em (x, y, z) olhando para (fx, fz) (Q12, no plano do chão), com alcance em
 * unidades, cos (Q12) das bordas interna e externa do cone e a cor. A luz soma nas cores do cenário da sala a cada
 * quadro (laço rápido). on = 0 desliga. A conta é a da World.Flashlight do Studio (FLASHTEST).
 */
void RoomRender_SetFlashlight(int on, int32_t x, int32_t y, int32_t z, int32_t fx, int32_t fz, int32_t range,
                              int32_t cos_in, int32_t cos_out, uint8_t r, uint8_t g, uint8_t b);
/* Intensidade (0..4096) da lanterna atual no ponto (0 se desligada). */
int32_t RoomRender_FlashIntensity(int32_t x, int32_t y, int32_t z);
/* Triângulos do cenário que a lanterna clareou no último desenho. */
uint32_t RoomRender_FlashLitTriangles(void);
/* DT-445: as manchas da lanterna desenhadas no chao no ultimo RoomRender_Draw (0 ou 1). */
uint32_t RoomRender_FlashSpotDrawn(void);
#ifdef PS1_SELFTEST_SALA
/* o gate rápido por sala: as etapas da lanterna no último desenho (pedaços tocados, triângulos que chamaram, vértices
 * novos, na caixa do cone, no cone grosso, acesos) */
void RoomRender_FlashEtapas(uint32_t out[6]);
#endif
/* A sombra da lanterna (23/10): as caixas de colisão no caminho do facho tapam a luz do vértice (as do cone, separadas
 * a cada RoomRender_SetFlashlight). Quantos vértices ficaram na sombra no último quadro; e liga/desliga (o autoteste mede
 * o custo). */
uint32_t RoomRender_FlashShadowed(void);
void RoomRender_SetFlashShadows(int on);
/* DT-445: o facho da lanterna longa no chão como um leque em funil (o jogo escolhe: game_flow.json "flashlightFunnel") */
void RoomRender_SetFlashFunnel(int on);
/* DT-445: o halo da lanterna acesa (um brilho com 2 raios, aditivo, na mão), mais forte quando ela aponta para a câmera */
void RoomRender_DrawFlashHalo(uint32_t *ot, uint32_t ot_length, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size);
/* A conta da sombra da lanterna numa sala de mentira (o FLASHSHADOWTEST): 1 = certa. */
int RoomRender_FlashShadowMath(void);
/* FLASHTEST (31/10): os descartes ligeiros do vértice (caixa, alcance, círculo) contra a conta exata em pontos sorteados
 * na caixa do cone, em 4 direções; devolve quantos diferiram */
int RoomRender_FlashCoarseSelfTest(int32_t range, int32_t cos_in, int32_t cos_out, uint32_t *pontos, uint32_t *acesos);
/* DT-440: aplica a lanterna nos modelos 3D das entidades quando estão no cone (padrão ligado) + sombra de contato genérica */
void RoomRender_SetEntityFlash(int on);
uint32_t RoomRender_EntityFlashTriangles(void);
int RoomRender_EntityFlashSelfTest(char *msg);
void RoomRender_DrawContactShadow(int32_t x, int32_t y, int32_t z, int32_t radius, const MATRIX *view, uint32_t *ot,
                                  uint32_t ot_length, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size);

/* 29/10: a luz do lugar (a sonda da sala e as lâmpadas) medida uma vez no centro do modelo (world) e usada por todos os
 * desenhos até o End: o personagem calcula uma vez, não em cada peça. */
void RoomRender_BeginModelLight(const MATRIX *world);
void RoomRender_EndModelLight(void);
/* 29/10: o corpo queimando (0 = normal, 255 = carvão): o Begin escurece a luz do modelo e soma o brilho laranja do fogo
 * (só no personagem; o Combat_DrawEnemies põe antes do desenho e volta a 0 depois). O nível da luz (soma de verde e azul
 * do ambiente e da cor) do último Begin, para o FOGOTEST. */
void RoomRender_SetModelBurn(uint8_t burn);
int32_t RoomRender_ModelLightGB(void);

/* Triângulo liso de uma malha em memória (personagens, characters_data.c): índices, cor e normal Q12. */
typedef struct {
    uint16_t i0, i1, i2;
    uint8_t  r, g, b, pad;
    SVECTOR  n;
} RenderTri;

/*
 * A troca de cor por faixa dos personagens (item 53f, as variações do editor de personagem): o pad do RenderTri é a faixa
 * (0 = nenhuma; 1 pele, 2 olhos, 3 cabelo, 4 roupa 1, 5 roupa 2) e cada variação tem, por faixa, a cor nova e 1/brilho
 * médio da faixa (Q16). A cor do triângulo vira a cor nova vezes o brilho dele sobre o médio: a luz e a sombra da cor
 * original ficam. As mesmas contas inteiras do CharacterBuilder do Studio (a conferência do PALETATEST).
 */
typedef struct {
    uint8_t  r, g, b, on;  /* on = 0: a faixa fica como está */
    uint16_t inv_lum;      /* 65536 / brilho médio da faixa (o brilho: (r*77 + g*150 + b*29) >> 8) */
    uint16_t pad;
} CharBandTint;
#define CHAR_BANDS 5
/* As faixas dos próximos RoomRender_DrawTris (CHAR_BANDS entradas; NULL = as cores de sempre). */
void RoomRender_SetBandTint(const CharBandTint *tints);
/* A cor do triângulo com as faixas (NULL = a dele). */
void RoomRender_BandColor(const RenderTri *t, const CharBandTint *tints, uint8_t out[3]);

/*
 * Desenha triângulos de uma malha em memória com a matriz de mundo dada (vista · mundo na GTE), do mesmo jeito que a
 * sala: NCLIP, OT, luz do jogo, neblina e divisão dos que estouram a tela perto da câmera. Devolve os desenhados.
 */
uint32_t RoomRender_DrawTris(const SVECTOR *verts, const RenderTri *tris, uint32_t tri_count, const MATRIX *world,
                             const MATRIX *view, uint32_t *ot, uint32_t ot_length, uint8_t *prim_pool,
                             uint32_t *prim_offset, uint32_t pool_size);

/*
 * Os mesmos triângulos com textura (DT-233, o rosto do personagem): POLY_FT3 com a página e a paleta dadas e a UV de
 * cada um (6 bytes: u0 v0 u1 v1 u2 v2) com u_add somado ao U (a célula da expressão). A luz e a neblina modulam a
 * textura como no cenário (o caminho do FT3 da sala). Devolve os desenhados.
 */
uint32_t RoomRender_DrawTrisTex(const SVECTOR *verts, const RenderTri *tris, const uint8_t *uv, uint32_t tri_count, uint8_t u_add,
                                uint16_t tpage, uint16_t clut, const MATRIX *world, const MATRIX *view, uint32_t *ot,
                                uint32_t ot_length, uint8_t *prim_pool, uint32_t *prim_offset, uint32_t pool_size);

#endif /* ROOM_RENDER_H */
