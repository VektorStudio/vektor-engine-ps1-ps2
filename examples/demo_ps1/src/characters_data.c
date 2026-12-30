/*
 * AUTO-GERADO PELO PS1 ENGINE (CharacterBuilder).
 * Não edite: vem dos arquivos .ps1char.json da pasta characters (Viewport 3D do Studio). Tipos em include/characters.h.
 * Os vértices, triângulos e poses vão para o CD (\ASSETS\CHARS\PERSnn.CHR); aqui fica a tabela, onde cada um começa no
 * arquivo e o espaço para ler (character.c). Vértices em unidades do mundo (1 m = 1024); poses em quatérnio + posição.
 */
/* NormalClip vem do ps1_libgte.h; a versão inline do psxgte.h conflitaria */
#define _PSXGTE_NO_INLINE_NORMALCLIP 1
#include "characters.h"

/* ---- Jogador: PERS00.CHR, 30888 bytes ---- */
static CharPart s_c0_parts[] = {
    { "Quadril", NULL, 8, 12, NULL },
    { "Tronco", NULL, 8, 12, NULL },
    { "Cabe\303\247a", NULL, 16, 24, NULL },
    { "Bra\303\247oE", NULL, 8, 12, NULL },
    { "Antebra\303\247oE", NULL, 16, 24, NULL },
    { "Bra\303\247oD", NULL, 8, 12, NULL },
    { "Antebra\303\247oD", NULL, 16, 24, NULL },
    { "Arma", NULL, 8, 12, NULL },
    { "CoxaE", NULL, 8, 12, NULL },
    { "CanelaE", NULL, 16, 24, NULL },
    { "CoxaD", NULL, 8, 12, NULL },
    { "CanelaD", NULL, 16, 24, NULL },
};
static const uint32_t s_c0_part_offs[] = { 16, 80, 296, 360, 576, 704, 1136, 1200, 1416, 1544, 1976, 2040, 2256, 2384, 2816, 2880, 3096, 3160, 3376, 3504, 3936, 4000, 4216, 4344 }; /* vértices e triângulos de cada peça */
static const uint32_t s_c0_clip_offs[] = { 4776, 10536, 13608, 17448, 20328, 21288, 22632, 27048 }; /* poses de cada clipe */
static CharClip s_c0_clips[] = {
    { "parado", 30, 1, 15, 0, { 0, 0, 0, 0 }, NULL },
    { "andar", 16, 1, 15, 2, { 0, 8, 0, 0 }, NULL },
    { "correr", 20, 1, 30, 2, { 8, 18, 0, 0 }, NULL },
    { "mirar", 15, 1, 15, 0, { 0, 0, 0, 0 }, NULL },
    { "atirar", 5, 0, 15, 0, { 0, 0, 0, 0 }, NULL },
    { "ser atingido", 7, 0, 15, 0, { 0, 0, 0, 0 }, NULL },
    { "morrer", 23, 0, 15, 2, { 4, 11, 0, 0 }, NULL },
    { "pular", 20, 0, 30, 1, { 6, 0, 0, 0 }, NULL },
};

/* ---- Cão monstro: PERS01.CHR, 29704 bytes ---- */
static CharPart s_c1_parts[] = {
    { "Corpo", NULL, 16, 24, NULL },
    { "Cabe\303\247a", NULL, 32, 48, NULL },
    { "Mand\303\255bula", NULL, 16, 24, NULL },
    { "Cauda", NULL, 8, 12, NULL },
    { "CoxaFE", NULL, 8, 12, NULL },
    { "CanelaFE", NULL, 16, 24, NULL },
    { "CoxaFD", NULL, 8, 12, NULL },
    { "CanelaFD", NULL, 16, 24, NULL },
    { "CoxaTE", NULL, 8, 12, NULL },
    { "CanelaTE", NULL, 16, 24, NULL },
    { "CoxaTD", NULL, 8, 12, NULL },
    { "CanelaTD", NULL, 16, 24, NULL },
};
static const uint32_t s_c1_part_offs[] = { 16, 144, 576, 832, 1696, 1824, 2256, 2320, 2536, 2600, 2816, 2944, 3376, 3440, 3656, 3784, 4216, 4280, 4496, 4624, 5056, 5120, 5336, 5464 }; /* vértices e triângulos de cada peça */
static const uint32_t s_c1_clip_offs[] = { 5896, 17416, 20488, 22024, 23560, 24712, 28552 }; /* poses de cada clipe */
static CharClip s_c1_clips[] = {
    { "parado", 60, 1, 30, 0, { 0, 0, 0, 0 }, NULL },
    { "andar", 16, 1, 15, 2, { 6, 14, 0, 0 }, NULL },
    { "correr", 8, 1, 15, 0, { 0, 0, 0, 0 }, NULL },
    { "atacar", 8, 0, 15, 2, { 1, 3, 0, 0 }, NULL },
    { "ser atingido", 6, 0, 15, 3, { 0, 1, 5, 0 }, NULL },
    { "morrer", 20, 0, 15, 3, { 2, 6, 7, 0 }, NULL },
    { "pular", 6, 0, 15, 0, { 0, 0, 0, 0 }, NULL },
};

/* ---- Corvo: PERS02.CHR, 10152 bytes ---- */
static CharPart s_c2_parts[] = {
    { "Corpo", NULL, 16, 24, NULL },
    { "Cabe\303\247a", NULL, 32, 48, NULL },
    { "Cauda", NULL, 8, 12, NULL },
    { "AsaE", NULL, 8, 12, NULL },
    { "PontaAsaE", NULL, 8, 12, NULL },
    { "AsaD", NULL, 8, 12, NULL },
    { "PontaAsaD", NULL, 8, 12, NULL },
};
static const uint32_t s_c2_part_offs[] = { 16, 144, 576, 832, 1696, 1760, 1976, 2040, 2256, 2320, 2536, 2600, 2816, 2880 }; /* vértices e triângulos de cada peça */
static const uint32_t s_c2_clip_offs[] = { 3096, 3768, 4664, 5784, 7352, 8472 }; /* poses de cada clipe */
static CharClip s_c2_clips[] = {
    { "parado", 6, 1, 15, 0, { 0, 0, 0, 0 }, NULL },
    { "andar", 8, 1, 15, 0, { 0, 0, 0, 0 }, NULL },
    { "correr", 10, 1, 30, 0, { 0, 0, 0, 0 }, NULL },
    { "atacar", 14, 0, 30, 0, { 0, 0, 0, 0 }, NULL },
    { "ser atingido", 10, 0, 30, 0, { 0, 0, 0, 0 }, NULL },
    { "morrer", 15, 0, 15, 0, { 0, 0, 0, 0 }, NULL },
};

/* ---- Pessoa estranha: PERS03.CHR, 24912 bytes ---- */
static CharPart s_c3_parts[] = {
    { "Quadril", NULL, 8, 12, NULL },
    { "Tronco", NULL, 8, 12, NULL },
    { "Cabe\303\247a", NULL, 16, 24, NULL },
    { "Bra\303\247oE", NULL, 8, 12, NULL },
    { "Antebra\303\247oE", NULL, 16, 24, NULL },
    { "Bra\303\247oD", NULL, 8, 12, NULL },
    { "Antebra\303\247oD", NULL, 16, 24, NULL },
    { "CoxaE", NULL, 8, 12, NULL },
    { "CanelaE", NULL, 16, 24, NULL },
    { "CoxaD", NULL, 8, 12, NULL },
    { "CanelaD", NULL, 16, 24, NULL },
};
static const uint32_t s_c3_part_offs[] = { 16, 80, 296, 360, 576, 704, 1136, 1200, 1416, 1544, 1976, 2040, 2256, 2384, 2816, 2880, 3096, 3224, 3656, 3720, 3936, 4064 }; /* vértices e triângulos de cada peça */
static const uint32_t s_c3_clip_offs[] = { 4496, 9776, 13296, 15408, 18576, 19808, 23856 }; /* poses de cada clipe */
static CharClip s_c3_clips[] = {
    { "parado", 30, 1, 15, 0, { 0, 0, 0, 0 }, NULL },
    { "andar", 20, 1, 15, 2, { 7, 17, 0, 0 }, NULL },
    { "correr", 12, 1, 15, 2, { 5, 11, 0, 0 }, NULL },
    { "atacar", 18, 0, 30, 0, { 0, 0, 0, 0 }, NULL },
    { "ser atingido", 7, 0, 15, 0, { 0, 0, 0, 0 }, NULL },
    { "morrer", 23, 0, 15, 0, { 0, 0, 0, 0 }, NULL },
    { "pular", 6, 0, 15, 2, { 2, 5, 0, 0 }, NULL },
};

/* ---- Aranha gigante: PERS04.CHR, 38632 bytes ---- */
static CharPart s_c4_parts[] = {
    { "Corpo", NULL, 40, 60, NULL },
    { "Abd\303\264men", NULL, 16, 24, NULL },
    { "Presas", NULL, 16, 24, NULL },
    { "F\303\252mur1E", NULL, 8, 12, NULL },
    { "T\303\255bia1E", NULL, 8, 12, NULL },
    { "F\303\252mur1D", NULL, 8, 12, NULL },
    { "T\303\255bia1D", NULL, 8, 12, NULL },
    { "F\303\252mur2E", NULL, 8, 12, NULL },
    { "T\303\255bia2E", NULL, 8, 12, NULL },
    { "F\303\252mur2D", NULL, 8, 12, NULL },
    { "T\303\255bia2D", NULL, 8, 12, NULL },
    { "F\303\252mur3E", NULL, 8, 12, NULL },
    { "T\303\255bia3E", NULL, 8, 12, NULL },
    { "F\303\252mur3D", NULL, 8, 12, NULL },
    { "T\303\255bia3D", NULL, 8, 12, NULL },
    { "F\303\252mur4E", NULL, 8, 12, NULL },
    { "T\303\255bia4E", NULL, 8, 12, NULL },
    { "F\303\252mur4D", NULL, 8, 12, NULL },
    { "T\303\255bia4D", NULL, 8, 12, NULL },
};
static const uint32_t s_c4_part_offs[] = { 16, 336, 1416, 1544, 1976, 2104, 2536, 2600, 2816, 2880, 3096, 3160, 3376, 3440, 3656, 3720, 3936, 4000, 4216, 4280, 4496, 4560, 4776, 4840, 5056, 5120, 5336, 5400, 5616, 5680, 5896, 5960, 6176, 6240, 6456, 6520, 6736, 6800 }; /* vértices e triângulos de cada peça */
static const uint32_t s_c4_clip_offs[] = { 7016, 16136, 19784, 23432, 28296, 31336, 36808 }; /* poses de cada clipe */
static CharClip s_c4_clips[] = {
    { "parado", 30, 1, 15, 0, { 0, 0, 0, 0 }, NULL },
    { "andar", 12, 1, 15, 0, { 0, 0, 0, 0 }, NULL },
    { "correr", 12, 1, 30, 0, { 0, 0, 0, 0 }, NULL },
    { "atacar", 16, 0, 30, 0, { 0, 0, 0, 0 }, NULL },
    { "ser atingido", 10, 0, 30, 0, { 0, 0, 0, 0 }, NULL },
    { "morrer", 18, 0, 15, 0, { 0, 0, 0, 0 }, NULL },
    { "pular", 6, 0, 15, 0, { 0, 0, 0, 0 }, NULL },
};

const CharModel g_Characters[5] = {
    { "Jogador", 12, 8, s_c0_parts, s_c0_clips, { 1, 0, 100, 10, 3, 1434, 4096, 8192, 1229, 1200, 0, 410, 922, 0 } },
    { "C\303\243o monstro", 12, 7, s_c1_parts, s_c1_clips, { 2, 0, 50, 15, 4, 1638, 6144, 12288, 1331, 1000, 0, 461, 717, 0 } },
    { "Corvo", 7, 6, s_c2_parts, s_c2_clips, { 2, 1, 25, 8, 7, 3072, 6656, 14336, 922, 900, 2253, 461, 0, 0 } },
    { "Pessoa estranha", 11, 7, s_c3_parts, s_c3_clips, { 2, 0, 75, 20, 9, 819, 2253, 9216, 1126, 1600, 0, 410, 1024, 0 } },
    { "Aranha gigante", 19, 7, s_c4_parts, s_c4_clips, { 2, 0, 100, 18, 8, 1229, 3584, 10240, 1536, 1400, 0, 563, 461, 6000 } },
};
/* nenhum personagem com variações de cor por faixa (item 53f) */
/* nenhum personagem com o rosto com textura (DT-233) */
/* nenhum personagem com o corpo com textura */
/* as pernas do IK dos pés (DT-190): a coxa, a canela e a sola no espaço da canela (unidades) */
const CharLegSet g_CharLegs[4] = {
    { 0, 2, { { 8, 9, { 0, 471, 41 } }, { 10, 11, { 0, 471, 41 } }, { 0, 0, { 0, 0, 0 } }, { 0, 0, { 0, 0, 0 } } } },
    { 1, 4, { { 4, 5, { 0, 307, 15 } }, { 6, 7, { 0, 307, 15 } }, { 8, 9, { 0, 307, 15 } }, { 10, 11, { 0, 307, 15 } } } },
    { 3, 2, { { 7, 8, { 0, 471, 41 } }, { 9, 10, { 0, 471, 41 } }, { 0, 0, { 0, 0, 0 } }, { 0, 0, { 0, 0, 0 } } } },
    { 4, 4, { { 3, 4, { 0, 676, 0 } }, { 5, 6, { 0, 676, 0 } }, { 7, 8, { 0, 676, 0 } }, { 9, 10, { 0, 676, 0 } } } },
};
const uint32_t g_CharLegSetCount = 4;
/* onde ler cada um: arquivo do CD, tamanho, soma dos bytes depois do cabeçalho, fica sempre (não é inimigo) */
const CharData g_CharData[5] = {
    { "\\ASSETS\\CHARS\\PERS00.CHR;1", 30888, 2089192u, 1, s_c0_parts, s_c0_part_offs, s_c0_clips, s_c0_clip_offs },
    { "\\ASSETS\\CHARS\\PERS01.CHR;1", 29704, 2057155u, 0, s_c1_parts, s_c1_part_offs, s_c1_clips, s_c1_clip_offs },
    { "\\ASSETS\\CHARS\\PERS02.CHR;1", 10152, 690457u, 0, s_c2_parts, s_c2_part_offs, s_c2_clips, s_c2_clip_offs },
    { "\\ASSETS\\CHARS\\PERS03.CHR;1", 24912, 1756904u, 0, s_c3_parts, s_c3_part_offs, s_c3_clips, s_c3_clip_offs },
    { "\\ASSETS\\CHARS\\PERS04.CHR;1", 38632, 3363578u, 0, s_c4_parts, s_c4_part_offs, s_c4_clips, s_c4_clip_offs },
};
uint8_t g_CharLoaded[5];
/* espaço para ler: quem fica sempre + o maior grupo de inimigos de uma sala (setores inteiros) */
uint8_t g_CharPool[98304] __attribute__((aligned(4)));
const uint32_t g_CharPoolBytes = 98304;
const uint32_t g_CharacterCount = 5;

/* conferência: personagem, clipe, pose, peça, fração (Q12) e a matriz original do Studio */
const CharPoseCheck g_CharPoseCheck[2] = {
    { 0, 5, 3, 2, 0, { { {4096, 0, 0}, {0, 3290, -2440}, {0, 2440, 3290} }, { 0, -1567, -258 } } },
    { 0, 5, 3, 2, 2048, { { {4096, 0, 0}, {0, 3499, -2130}, {0, 2130, 3499} }, { 0, -1576, -222 } } },
};
