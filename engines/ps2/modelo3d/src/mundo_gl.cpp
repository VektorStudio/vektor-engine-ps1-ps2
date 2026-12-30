/*
 * O desenho pelo ps2gl (ps2dev, LGPL-2.1; "desenho": "ps2gl" no ps2projeto.json): o mesmo mundo do modelo3d (o chão, o
 * cubo, o jogador, os objetos da Produção IA com e sem textura e o texto do HUD) desenhado pela API estilo OpenGL do
 * ps2gl, que usa a VU1 com os microprogramas dele. O ps2gl cuida do GS inteiro (a memória de vídeo, as duas telas, o
 * zbuffer e o DMA); por isso aqui ficam as versões do ps2gl de: iniciar o GS, carregar as texturas, desenhar o quadro e
 * mandar o texto. A lógica do jogo (mundo.c, jogador.c, script.c...) é a mesma dos outros desenhos.
 *
 * Licença: o ps2gl e o ps2stuff são LGPL-2.1. Um jogo com este desenho liga essas bibliotecas estaticamente: quem
 * distribuir o jogo tem de permitir trocar a biblioteca (por exemplo, entregando os objetos .o do jogo junto). Os
 * desenhos "vu1" e "ee" não usam código LGPL. Ver docs/ps2/MODULOS_DA_ENGINE_PS2.md.
 */
#include <GL/gl.h>
#include <GL/ps2gl.h>
#include <stdio.h>
#include <string.h>
#include <stdlib.h>
#include <malloc.h>
#include <math.h>

extern "C" {
#include <kernel.h>
#include <graph.h>
#include "mundo.h"
#include "texto.h"
#include "mundo_gl.h"
#include "ator.h"
extern "C" {
#include "camera.h"
#include "cinematica.h"
#include "pausa.h"
}
#include "video.h"
#include "mpeg.h"
#include "som_video.h"
#include <timer.h>
#include <libpad.h>
}

/* a memória do GS em páginas de 8 KB (512 no total): duas telas de 640x448x32 e o zbuffer de 32 bits (140 cada) e o
 * resto para as texturas (a fonte e os objetos; o ps2gl troca as texturas que não cabem) */
#define TELA_PAGINAS 140

static pgl_area_handle_t s_tela[2];
static int s_desenho;       /* a tela em que o ps2gl está desenhando (troca a cada pglSwapBuffers) */
static int s_primeiro = 1;
static GLuint s_tex_fonte, s_tex[MODELOS_MAX];
static int s_tem_tex[MODELOS_MAX];
static GLuint s_tex_pers; /* a textura do personagem importado (0 = sem) */
/* DT-234: o ps2gl desenha a textura do personagem expandida para RGBA; a variação de cor por faixa (item 53f) refaz essa
 * expansão com a CLUT da variação no mesmo lugar (sem memória a mais) e manda de novo para o ps2gl */
/* DT-310: a textura de cada tipo de ator e de cada variação de cor dele (0 = a base; até GL_ATOR_PALS), feitas na carga */
#define GL_ATOR_PALS 4
static GLuint s_tex_ator[ATORES_MAX][GL_ATOR_PALS];
static int s_tex_atores;
static unsigned int *s_rgba_pers;
static const unsigned char *s_idx_pers;
static int s_lado_pers;

/* o índice da paleta na ordem CSM1 do GS (os blocos de 8 cores 8..15 e 16..23 de cada 32 trocados) */
static int Csm1(int i) { return (i & ~0x18) | ((i & 0x08) << 1) | ((i & 0x10) >> 1); }

/* textura de 8 bits + paleta (CSM1) ou de 4 bits + 16 cores em ordem -> RGBA de 32 bits para o glTexImage2D (o alfa 0x80
 * do GS vira 0xFF) */
static void ExpandirEm(unsigned int *o, const unsigned char *idx, const unsigned int *clut, int w, int h, int bits = 8)
{
    for (int i = 0; i < w * h; i++) {
        unsigned int c = bits == 4 ? clut[(idx[i >> 1] >> ((i & 1) * 4)) & 15] : clut[Csm1(idx[i])];
        unsigned int a = (c >> 24) & 0xFF;
        o[i] = (c & 0x00FFFFFFu) | ((a >= 0x80 ? 0xFFu : a * 2u) << 24);
    }
}

static unsigned int *Expandir(const unsigned char *idx, const unsigned int *clut, int w, int h, int bits = 8)
{
    unsigned int *o = (unsigned int *)memalign(64, (size_t)(w * h) * 4u);
    if (o) ExpandirEm(o, idx, clut, w, h, bits);
    return o;
}

static void Parametros(void)
{
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_NEAREST);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_NEAREST);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_REPEAT);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_REPEAT);
}

extern "C" int Gl_Iniciar(framebuffer_t *frame, int *paginas)
{
    *(volatile unsigned int *)0x10003000 = 1; /* GIF_CTRL: reinicia o GIF (o OSDSYS pode deixar o PATH3 ocupado) */
    SetGsCrt(1, graph_get_region() == GRAPH_MODE_PAL ? 3 : 2, 1); /* entrelaçado, NTSC/PAL do console, quadro inteiro */
    if (!pglInit(64 * 1024, 1000)) return 0;
    pgl_slot_handle_t t0 = pglAddGsMemSlot(0, TELA_PAGINAS, 0 /* PSMCT32 */);
    pgl_slot_handle_t t1 = pglAddGsMemSlot(TELA_PAGINAS, TELA_PAGINAS, 0);
    pgl_slot_handle_t zb = pglAddGsMemSlot(2 * TELA_PAGINAS, TELA_PAGINAS, 48 /* PSMZ32 */);
    pglLockGsMemSlot(t0);
    pglLockGsMemSlot(t1);
    pglLockGsMemSlot(zb);
    s_tela[0] = pglCreateGsMemArea(640, 448, 0);
    s_tela[1] = pglCreateGsMemArea(640, 448, 0);
    pgl_area_handle_t z = pglCreateGsMemArea(640, 448, 48);
    pglBindGsMemAreaToSlot(s_tela[0], t0);
    pglBindGsMemAreaToSlot(s_tela[1], t1);
    pglBindGsMemAreaToSlot(z, zb);
    pglSetDrawBuffers(PGL_NONINTERLACED, s_tela[0], s_tela[1], z);
    pglSetDisplayBuffers(PGL_NONINTERLACED, s_tela[0], s_tela[1]);
    /* as texturas: a fonte (256x128 = 16 páginas), uma de 256x256 (32), cinco de 128x128 (8) e duas de 64x64 (2) */
    int p = 3 * TELA_PAGINAS;
    pglAddGsMemSlot(p, 16, 0);
    p += 16;
    pglAddGsMemSlot(p, 32, 0);
    p += 32;
    for (int i = 0; i < 5; i++, p += 8) pglAddGsMemSlot(p, 8, 0);
    for (int i = 0; i < 2; i++, p += 2) pglAddGsMemSlot(p, 2, 0);
    *paginas = p;
    frame->width = 640;
    frame->height = 448;
    frame->psm = 0;
    frame->mask = 0;
    frame->address = pglGetGsMemAreaWordAddr(s_tela[0]);
    /* o fundo do modelo (0x10, 0x10, 0x18): o ps2gl multiplica por 255 e trunca, daí o meio a mais */
    glClearColor((0x10 + 0.5f) / 255.0f, (0x10 + 0.5f) / 255.0f, (0x18 + 0.5f) / 255.0f, 0.0f);
    glEnable(GL_DEPTH_TEST);
    glShadeModel(GL_SMOOTH);
    /* A cor de cada vértice: os microprogramas do ps2gl só usam a cor por vértice com a iluminação ligada (sem luz,
     * eles usam uma cor constante). Então: uma luz direcional branca vinda da câmera (+Z da câmera), nenhuma luz
     * ambiente, e cada vértice com a normal virada para ela (N.L = 1, ver Triangulos): a cor que sai é a do vértice. */
    static const GLfloat zero[4] = { 0, 0, 0, 1 }, branco[4] = { 1, 1, 1, 1 }, frente[4] = { 0, 0, 1, 0 };
    glMatrixMode(GL_MODELVIEW);
    glLoadIdentity();
    glLightModelfv(GL_LIGHT_MODEL_AMBIENT, zero);
    glLightfv(GL_LIGHT0, GL_AMBIENT, zero);
    glLightfv(GL_LIGHT0, GL_DIFFUSE, branco);
    glLightfv(GL_LIGHT0, GL_SPECULAR, zero);
    glLightfv(GL_LIGHT0, GL_POSITION, frente); /* com a matriz identidade: a direção já é a da câmera */
    glEnable(GL_LIGHT0);
    glMaterialfv(GL_FRONT_AND_BACK, GL_AMBIENT, zero);
    glMaterialfv(GL_FRONT_AND_BACK, GL_SPECULAR, zero);
    glMaterialfv(GL_FRONT_AND_BACK, GL_EMISSION, zero);
    glColorMaterial(GL_FRONT_AND_BACK, GL_DIFFUSE);
    return 1;
}

extern "C" int Gl_TextoIniciar(int *bytes)
{
    unsigned int *rgba = Expandir(g_FonteTex, g_FonteClut, g_FonteLargura, g_FonteAltura);
    if (!rgba) return 0;
    glGenTextures(1, &s_tex_fonte);
    glBindTexture(GL_TEXTURE_2D, s_tex_fonte);
    glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA, g_FonteLargura, g_FonteAltura, 0, GL_RGBA, GL_UNSIGNED_BYTE, rgba);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_NEAREST);
    glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_NEAREST);
    /* o ps2gl guarda o ponteiro e manda a imagem para a VRAM quando a textura é usada: a memória fica */
    *bytes = g_FonteLargura * g_FonteAltura * 4;
    return 1;
}

extern "C" int Mundo_CarregarTexturas(Mundo *m, int *bytes, int *faltou)
{
    int carregadas = 0;
    *bytes = 0;
    *faltou = 0;
    for (int k = 0; k < g_ModelosCount && k < MODELOS_MAX; k++) {
        const Ps2ModeloIa *mo = &g_Modelos[k];
        s_tem_tex[k] = 0;
        if (mo->tex_lado <= 0 || !mo->tex || !mo->clut || !mo->st) continue;
        if (mo->tex_bits & 0x100) { /* arrumada para o GS (PACOTE.BIN v2): o ps2gl não lê esse arranjo (o Studio não arruma no ps2gl) */
            (*faltou)++;
            continue;
        }
        unsigned int *rgba = Expandir(mo->tex, mo->clut, mo->tex_lado, mo->tex_lado, mo->tex_bits == 4 ? 4 : 8);
        if (!rgba) {
            (*faltou)++;
            continue;
        }
        glGenTextures(1, &s_tex[k]);
        glBindTexture(GL_TEXTURE_2D, s_tex[k]);
        glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA, mo->tex_lado, mo->tex_lado, 0, GL_RGBA, GL_UNSIGNED_BYTE, rgba);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_NEAREST);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_NEAREST);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_REPEAT);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_REPEAT);
        s_tem_tex[k] = 1;
        *bytes += mo->tex_lado * mo->tex_lado * 4;
        carregadas++;
    }
    m->n_texturas = carregadas;
    /* a textura do personagem importado */
    int lado = 0;
    const unsigned int *clut = 0;
    const unsigned char *tex = Personagem_Textura(&lado, &clut);
    s_tex_pers = 0;
    s_rgba_pers = 0;
    if (tex) {
        unsigned int *rgba = Expandir(tex, clut, lado, lado);
        if (!rgba) (*faltou)++;
        else {
            s_rgba_pers = rgba;
            s_idx_pers = tex;
            s_lado_pers = lado;
            glGenTextures(1, &s_tex_pers);
            glBindTexture(GL_TEXTURE_2D, s_tex_pers);
            glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA, lado, lado, 0, GL_RGBA, GL_UNSIGNED_BYTE, rgba);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_NEAREST);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_NEAREST);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_REPEAT);
            glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_REPEAT);
            *bytes += lado * lado * 4;
        }
    }
    /* DT-310: os atores (os inimigos e NPCs animados) com a textura deles, como o jogador: uma por tipo e por variação de cor */
    memset(s_tex_ator, 0, sizeof s_tex_ator);
    s_tex_atores = 0;
    for (int t = 0; t < g_AtoresIaCount && t < ATORES_MAX; t++) {
        const PersIa *p = g_AtoresIa[t].p;
        if (!p || p->tex_lado <= 0 || !p->tex || !p->clut || !p->st) continue;
        int n = p->paletas_n >= 2 && p->paletas ? (p->paletas_n < GL_ATOR_PALS ? p->paletas_n : GL_ATOR_PALS) : 1;
        for (int k = 0; k < n; k++) {
            unsigned int *rgba = Expandir(p->tex, k == 0 ? p->clut : p->paletas + k * 256, p->tex_lado, p->tex_lado);
            if (!rgba) {
                (*faltou)++;
                continue;
            }
            FlushCache(0);
            glGenTextures(1, &s_tex_ator[t][k]);
            glBindTexture(GL_TEXTURE_2D, s_tex_ator[t][k]);
            glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA, p->tex_lado, p->tex_lado, 0, GL_RGBA, GL_UNSIGNED_BYTE, rgba);
            Parametros();
            *bytes += p->tex_lado * p->tex_lado * 4;
            s_tex_atores++;
        }
    }
    return carregadas;
}

extern "C" int Gl_TexturasAtores(void) { return s_tex_atores; }

/* a cor do jogo é 1,0 = 128 no GS (o "sem mudar" da textura). No ps2gl, a cor iluminada (o difuso, usado para a cor
 * por vértice) sai com 1,0 = 255; a cor constante (sem luz, a do texto) sai com 1,0 = 128. */
#define COR(c) ((c) * 0.5f * (128.0f / 127.0f)) /* e arredonda 1,0 para 127: 128/127 dá o 128 exato */
#define COR_CONST(c) (c)
/* com textura, a cor iluminada entra na modulação do GS com 1,0 = 128 (a textura sem mudar) */
#define COR_TEX(c) ((c) * (128.0f / 127.0f)) /* o ps2gl arredonda 1,0 para 127; 128/127 dá o 128 exato */

/* a normal (no espaço do objeto) que fica virada para a câmera: a coluna Z da rotação da câmera (MATRIX do libmath3d,
 * saída = entrada * M; a normal no olho é n * M, e a que dá (0, 0, 1) é a 3ª coluna de M) */
static float s_nx, s_ny, s_nz;

static void Triangulos(const VECTOR *pos, const VECTOR *cor, const VECTOR *st, int n)
{
    glBegin(GL_TRIANGLES);
    for (int i = 0; i < n; i++) {
        glNormal3f(s_nx, s_ny, s_nz);
        if (st) glColor3f(COR_TEX(cor[i][0]), COR_TEX(cor[i][1]), COR_TEX(cor[i][2]));
        else glColor3f(COR(cor[i][0]), COR(cor[i][1]), COR(cor[i][2]));
        if (st) glTexCoord2f(st[i][0], st[i][1]);
        glVertex3f(pos[i][0], pos[i][1], pos[i][2]);
    }
    glEnd();
}

extern "C" int Mundo_DesenharGl(Mundo *m, const VECTOR *mpos, const VECTOR *mcor, const VECTOR *jcor, const VECTOR *mst, const int *inicio, const int *verts, const int *modelo, int n_ped,
                     const VECTOR *apos, const VECTOR *acor, const VECTOR *ast, const int (*aseg)[4], int a_qtd)
{
    MATRIX world_view, proj;
    /* a câmera (camera.c, item 26c): sem zona, a de sempre (atrás do jogador, pelo yaw); nas zonas, a fixa ou a do trilho */
    VECTOR cam_pos = { 0, 0, 0, 1 }, cam_rot = { 0, 0, 0, 1 };
    Mundo_CameraQuadro(m, cam_pos, cam_rot, 0); /* a do jogo, o braço, a cinemática e o tremor (item 52d; como antes, sem o terreno) */
    create_world_view(world_view, cam_pos, cam_rot);
    memcpy(m->vista, world_view, sizeof(MATRIX));
    /* a projeção do libmath3d (view_screen) leva a tela para o espaço de 4096 do GS e o plano próximo para z/w = +1;
     * o OpenGL quer a tela em -1..1 e o próximo em -1: a mesma matriz, com o X e o Y ampliados e o Z trocado de sinal
     * (MATRIX do libmath3d: saída = entrada * M; lida pelo OpenGL como coluna, é a mesma conta) */
    memcpy(proj, m->view_screen, sizeof proj);
    for (int i = 0; i < 4; i++) {
        proj[i * 4 + 0] *= 2048.0f / 320.0f;
        proj[i * 4 + 1] *= 2048.0f / 224.0f;
        proj[i * 4 + 2] *= -1.0f;
    }
    glClear(GL_COLOR_BUFFER_BIT | GL_DEPTH_BUFFER_BIT);
    glMatrixMode(GL_PROJECTION);
    glLoadMatrixf(proj);
    glMatrixMode(GL_MODELVIEW);
    glLoadMatrixf(world_view);
    glEnable(GL_DEPTH_TEST);
    glDisable(GL_TEXTURE_2D);
    glEnable(GL_LIGHTING);
    glEnable(GL_COLOR_MATERIAL);
    s_nx = world_view[2];
    s_ny = world_view[6];
    s_nz = world_view[10];
    int tri = 0;
    Triangulos(m->pos, m->cor, 0, m->n);
    tri += m->n / 3;
    if (m->n_terr > 0) { /* o terreno: o ps2gl recorta sozinho (sem terreno, nada: um glBegin vazio trava o ps2gl) */
        Triangulos(m->tpos, m->tcor, 0, m->n_terr);
        tri += m->n_terr / 3;
    }
    for (int k = 0; k < n_ped; k++) {
        if (s_tem_tex[modelo[k]]) { /* a textura é por modelo (as cópias posicionadas usam a mesma) */
            glEnable(GL_TEXTURE_2D);
            glBindTexture(GL_TEXTURE_2D, s_tex[modelo[k]]);
            Triangulos(mpos + inicio[k], mcor + inicio[k], mst + inicio[k], verts[k]);
            glDisable(GL_TEXTURE_2D);
        } else {
            Triangulos(mpos + inicio[k], mcor + inicio[k], 0, verts[k]);
        }
        tri += verts[k] / 3;
    }
    /* os atores animados (item 49f): já na posição do mundo; DT-310: com a textura do tipo na variação de cor da entidade
     * e o teste de alfa (as pontas do cabelo, DT-230), como o jogador; o tipo sem textura vai só com as cores */
    for (int a = 0; a < a_qtd; a++) {
        int ini = aseg[a][0], n = aseg[a][1], t = aseg[a][2], pal = aseg[a][3];
        GLuint tx = t >= 0 && t < ATORES_MAX ? s_tex_ator[t][pal > 0 && pal < GL_ATOR_PALS && s_tex_ator[t][pal] ? pal : 0] : 0;
        if (tx) {
            glEnable(GL_TEXTURE_2D);
            glBindTexture(GL_TEXTURE_2D, tx);
            glEnable(GL_ALPHA_TEST);
            glAlphaFunc(GL_GREATER, 0.0f);
            Triangulos(apos + ini, acor + ini, ast + ini, n);
            glDisable(GL_ALPHA_TEST);
            glDisable(GL_TEXTURE_2D);
        } else {
            Triangulos(apos + ini, acor + ini, 0, n);
        }
        tri += n / 3;
    }
    glPushMatrix();
    glTranslatef(m->jog.x, m->jog.y, m->jog.z);
    if (s_tex_pers) {
        glEnable(GL_TEXTURE_2D);
        glBindTexture(GL_TEXTURE_2D, s_tex_pers);
        /* DT-230: as pontas do cabelo (o alfa 0 da paleta vira 0 na expansão) não pintam nem gravam o Z */
        glEnable(GL_ALPHA_TEST);
        glAlphaFunc(GL_GREATER, 0.0f);
        Triangulos(m->jpos, jcor, m->jst, m->n_j);
        glDisable(GL_ALPHA_TEST);
        glDisable(GL_TEXTURE_2D);
    } else Triangulos(m->jpos, jcor, 0, m->n_j);
    glPopMatrix();
    tri += m->n_j / 3;
    /* o texto: na tela em pixels (0,0 em cima à esquerda), por cima de tudo; o fundo da letra (alfa 0) não desenha */
    glMatrixMode(GL_PROJECTION);
    glLoadIdentity();
    glOrtho(0.0f, 640.0f, 448.0f, 0.0f, -1.0f, 1.0f);
    glMatrixMode(GL_MODELVIEW);
    glLoadIdentity();
    glDisable(GL_DEPTH_TEST);
    glDisable(GL_LIGHTING); /* o texto: a cor constante (o difuso do material) de cada linha */
    glDisable(GL_COLOR_MATERIAL);
    glEnable(GL_ALPHA_TEST);
    glAlphaFunc(GL_GREATER, 0.0f);
    glEnable(GL_TEXTURE_2D);
    glBindTexture(GL_TEXTURE_2D, s_tex_fonte);
    glTexEnvi(GL_TEXTURE_ENV, GL_TEXTURE_ENV_MODE, GL_MODULATE); /* a cor da linha multiplica a fonte */
    float fw = (float)g_FonteLargura, fh = (float)g_FonteAltura;
    for (int i = 0; i < MUNDO_TEXTOS; i++) {
        const MundoTexto *t = &m->textos[i];
        if (!t->texto[0] || (m->pausa == PAUSA_FOTO && i != MUNDO_TEXTO_FPS)) continue; /* o modo foto: sem o HUD (item 52d) */
        const GLfloat cor[4] = { COR_CONST(t->r / 128.0f), COR_CONST(t->g / 128.0f), COR_CONST(t->b / 128.0f), 1.0f };
        glMaterialfv(GL_FRONT_AND_BACK, GL_DIFFUSE, cor);
        glColor4fv(cor);
        int x = t->x, y = t->y + g_FonteAscent;
        glBegin(GL_QUADS);
        for (const unsigned char *s = (const unsigned char *)t->texto; *s;) {
            /* UTF-8 -> código */
            int c = *s++;
            if (c >= 0xC0 && (*s & 0xC0) == 0x80) {
                c = ((c & 0x1F) << 6) | (*s++ & 0x3F);
            }
            if (c == '\n') {
                x = t->x;
                y += g_FonteLinha;
                continue;
            }
            const Ps2Letra *l = 0;
            for (int k = 0; k < g_FonteLetrasCount; k++)
                if (g_FonteLetras[k].code == c) {
                    l = &g_FonteLetras[k];
                    break;
                }
            if (!l) continue;
            if (l->w > 0 && l->h > 0) {
                float x0 = (float)(x + l->xoff), y0 = (float)(y + l->yoff), x1 = x0 + l->w, y1 = y0 + l->h;
                float u0 = l->u / fw, v0 = l->v / fh, u1 = (l->u + l->w) / fw, v1 = (l->v + l->h) / fh;
                glTexCoord2f(u0, v0);
                glVertex2f(x0, y0);
                glTexCoord2f(u1, v0);
                glVertex2f(x1, y0);
                glTexCoord2f(u1, v1);
                glVertex2f(x1, y1);
                glTexCoord2f(u0, v1);
                glVertex2f(x0, y1);
                tri += 2;
            }
            x += l->avanco;
        }
        glEnd();
    }
    glDisable(GL_TEXTURE_2D);
    glDisable(GL_ALPHA_TEST);
    return tri;
}

static char s_video_erro[96];
extern "C" const char *Gl_VideoErro(void) { return s_video_erro; }

/* o vídeo pelo ps2gl: cada quadro vira a imagem de uma textura RGBA (potências de 2) e um retângulo cobre a tela. A
 * fonte é o Theora (video.c, no EE) ou o MPEG (mpeg.c, no IPU, quadro a quadro). Um quadro com mais de 512 de largura
 * (o MPEG de 640x448) vai pela metade: a textura de 1024x512 não cabe na VRAM que o ps2gl deixa livre. */
static int TocarFonte(int mpeg, GlBotoes botoes, int *pulou, int *largura_original)
{
    static unsigned int *img;
    static int img_tam;
    static GLuint tex;
    unsigned long long passou = 0;
    unsigned int antes = cpu_ticks();
    int mostrados = 0, segurando = botoes && (botoes() & (PAD_START | PAD_CROSS)) != 0;
    for (;;) {
        const unsigned int *rgba;
        int w, h;
        unsigned long long por_quadro;
        int passo = 0, pitch; /* a imagem da fonte: o passo da amostra e a largura da linha */
        SomVideo_Alimentar();
        if (mpeg) {
            int ms = 33, reduzido;
            /* o MPEG já vem pela metade (passo 2): a amostra é 1 a 1, a linha tem a largura reduzida */
            rgba = Mpeg_ProximoReduzido(&w, &h, &ms, &reduzido);
            pitch = w / reduzido;
            passo = 1;
            if (!rgba) {
                if (!mostrados) snprintf(s_video_erro, sizeof s_video_erro, "o IPU nao entregou o 1o quadro");
                break;
            }
            por_quadro = 294912ull * (unsigned long long)ms;
        } else {
            int v = Video_Proximo();
            if (v != 1) {
                if (v < 0) snprintf(s_video_erro, sizeof s_video_erro, "%s", Video_Erro());
                break;
            }
            const VideoInfo *vi = Video_Info();
            rgba = vi->rgba;
            w = vi->largura;
            h = vi->altura;
            pitch = w;
            por_quadro = 294912000ull * (unsigned long long)vi->fps_den / (unsigned long long)(vi->fps_num > 0 ? vi->fps_num : 30);
        }
        *largura_original = w;
        int metade = w > 512 ? 2 : 1, iw = w / metade, ih = h / metade, tl = 8, ta = 8;
        if (!passo) passo = metade; /* o Theora vem inteiro: a amostra pula na própria imagem */
        while (tl < iw) tl <<= 1;
        while (ta < ih) ta <<= 1;
        /* a imagem e a textura ficam para a próxima vez: o ps2gl manda a imagem para a VRAM direto desta memória quando
         * desenha (depois do quadro montado), então ela não pode ser liberada logo depois */
        if (img && img_tam < tl * ta) {
            pglWaitForVSync(); /* o quadro anterior ainda pode estar lendo dela */
            free(img);
            img = 0;
        }
        if (!img) {
            img = (unsigned int *)memalign(64, (size_t)(tl * ta) * 4u);
            img_tam = tl * ta;
            if (img && !tex) glGenTextures(1, &tex);
            if (img) memset(img, 0, (size_t)(tl * ta) * 4u);
        }
        if (!img) {
            /* com os números: o pedido, o que o malloc tem em uso e o que está solto dentro do que o sbrk já deu */
            struct mallinfo mi = mallinfo();
            snprintf(s_video_erro, sizeof s_video_erro, "sem memoria para a textura do video (%d KB; em uso %d KB, solto %d KB)",
                     (tl * ta * 4) / 1024, (int)(mi.uordblks / 1024), (int)(mi.fordblks / 1024));
            break;
        }
        /* o alfa do GS (0x80) vira 0xFF no RGBA do OpenGL */
        for (int y = 0; y < ih; y++) {
            const unsigned int *lin = rgba + (y * passo) * pitch;
            for (int x = 0; x < iw; x++) img[y * tl + x] = lin[x * passo] | 0xFF000000u;
        }
        float largura = 640.0f, altura = largura * (float)h / (float)w * (448.0f / 480.0f);
        if (altura > 448.0f) {
            altura = 448.0f;
            largura = altura * (float)w / (float)h * (480.0f / 448.0f);
        }
        float x0 = (640.0f - largura) / 2.0f, y0 = (448.0f - altura) / 2.0f, u1 = (float)iw / tl, v1 = (float)ih / ta;
        pglBeginGeometry();
        glClear(GL_COLOR_BUFFER_BIT | GL_DEPTH_BUFFER_BIT);
        glBindTexture(GL_TEXTURE_2D, tex);
        glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA, tl, ta, 0, GL_RGBA, GL_UNSIGNED_BYTE, img);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
        glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
        glTexEnvi(GL_TEXTURE_ENV, GL_TEXTURE_ENV_MODE, GL_DECAL);
        glMatrixMode(GL_PROJECTION);
        glLoadIdentity();
        glOrtho(0.0f, 640.0f, 448.0f, 0.0f, -1.0f, 1.0f);
        glMatrixMode(GL_MODELVIEW);
        glLoadIdentity();
        glDisable(GL_DEPTH_TEST);
        glDisable(GL_LIGHTING);
        glDisable(GL_COLOR_MATERIAL);
        glEnable(GL_TEXTURE_2D);
        glBegin(GL_QUADS);
        glTexCoord2f(0, 0);
        glVertex2f(x0, y0);
        glTexCoord2f(u1, 0);
        glVertex2f(x0 + largura, y0);
        glTexCoord2f(u1, v1);
        glVertex2f(x0 + largura, y0 + altura);
        glTexCoord2f(0, v1);
        glVertex2f(x0, y0 + altura);
        glEnd();
        glDisable(GL_TEXTURE_2D);
        pglEndGeometry();
        if (!s_primeiro) pglFinishRenderingGeometry(PGL_DONT_FORCE_IMMEDIATE_STOP);
        pglWaitForVSync();
        pglSwapBuffers();
        s_desenho ^= 1;
        pglRenderGeometry();
        s_primeiro = 0;
        mostrados++;
        for (;;) {
            unsigned int agora = cpu_ticks();
            passou += (unsigned int)(agora - antes);
            antes = agora;
            if (passou >= por_quadro * (unsigned long long)mostrados) break;
            SomVideo_Alimentar();
            pglWaitForVSync();
        }
        if (botoes) {
            unsigned int b = botoes() & (PAD_START | PAD_CROSS);
            if (!b) segurando = 0;
            else if (!segurando) {
                *pulou = 1;
                break;
            }
        }
    }
    /* o último quadro ainda vai ser desenhado: o Gl_Terminar do jogo espera por ele */
    glTexEnvi(GL_TEXTURE_ENV, GL_TEXTURE_ENV_MODE, GL_MODULATE);
    return mostrados;
}

extern "C" int Gl_TocarVideo(const unsigned char *dados, int tamanho, GlBotoes botoes, int *pulou)
{
    *pulou = 0;
    s_video_erro[0] = 0;
    if (!Video_Abrir(dados, tamanho)) {
        snprintf(s_video_erro, sizeof s_video_erro, "%s", Video_Erro());
        return 0;
    }
    SomVideo_Abrir(dados, tamanho); /* o som Vorbis do mesmo .ogv, se tiver */
    int w = 0, n = TocarFonte(0, botoes, pulou, &w);
    SomVideo_Fechar();
    Video_Fechar();
    return n;
}

extern "C" int Gl_TocarMpeg(const unsigned char *dados, int tamanho, const unsigned char *som, int som_tam, GlBotoes botoes, int *pulou,
                            MpegResultado *res)
{
    *pulou = 0;
    s_video_erro[0] = 0;
    if (!Mpeg_Abrir(dados, tamanho)) {
        Mpeg_Fechar(res);
        snprintf(s_video_erro, sizeof s_video_erro, "o fluxo MPEG nao abriu");
        return 0;
    }
    if (som) SomVideo_Abrir(som, som_tam);
    int w = 0, n = TocarFonte(1, botoes, pulou, &w);
    if (som) SomVideo_Fechar();
    /* o ps2gl ainda pode estar lendo a textura do último quadro, que é cópia: o quadro do IPU já pode ser liberado */
    Mpeg_Fechar(res);
    return n;
}

extern "C" int Gl_PaletaJogador(const unsigned int *clut)
{
    if (!s_tex_pers || !s_rgba_pers || !clut) return 0;
    ExpandirEm(s_rgba_pers, s_idx_pers, clut, s_lado_pers, s_lado_pers);
    FlushCache(0); /* o ps2gl manda a imagem pela DMA a partir da RAM */
    glBindTexture(GL_TEXTURE_2D, s_tex_pers);
    glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA, s_lado_pers, s_lado_pers, 0, GL_RGBA, GL_UNSIGNED_BYTE, s_rgba_pers);
    Parametros();
    return 1;
}

extern "C" int Gl_TemTexturaJogador(void) { return s_tex_pers != 0 && s_rgba_pers != 0; }

/* um quadrado da textura t, de 64x64 pixels com o canto em cima à esquerda em (x, y), sem luz (a textura sem mudar) */
static void QuadradoTextura(GLuint t, float x, float y)
{
    glBindTexture(GL_TEXTURE_2D, t);
    glBegin(GL_QUADS);
    glTexCoord2f(0, 0);
    glVertex2f(x, y);
    glTexCoord2f(1, 0);
    glVertex2f(x + 64, y);
    glTexCoord2f(1, 1);
    glVertex2f(x + 64, y + 64);
    glTexCoord2f(0, 1);
    glVertex2f(x, y + 64);
    glEnd();
}

extern "C" int Gl_TestePaletaTela(framebuffer_t *frame, const unsigned int *pals, int n, char *msg, int max)
{
    if (!Gl_TemTexturaJogador() || !pals || n < 2) {
        snprintf(msg, (size_t)max, "nenhum personagem com paletas por faixa (o editor de personagem, item 53f)");
        return -1;
    }
    /* a variação que troca mais entradas */
    int kv = 1, mais = -1;
    for (int k = 1; k < n; k++) {
        int dif = 0;
        for (int i = 0; i < 256; i++) dif += pals[256 * k + i] != pals[i];
        if (dif > mais) {
            mais = dif;
            kv = k;
        }
    }
    /* a textura do jogador refeita com a base (a de sempre) e uma 2ª, só do teste, com a variação: o mesmo caminho do
     * Gl_PaletaJogador (a expansão pela CLUT e o glTexImage2D) */
    if (!Gl_PaletaJogador(pals)) {
        snprintf(msg, (size_t)max, "a textura do jogador nao foi refeita");
        return 0;
    }
    unsigned int *rgba1 = Expandir(s_idx_pers, pals + 256 * kv, s_lado_pers, s_lado_pers);
    if (!rgba1) {
        snprintf(msg, (size_t)max, "sem memoria para a textura da variacao");
        return 0;
    }
    GLuint t1 = 0;
    glGenTextures(1, &t1);
    glBindTexture(GL_TEXTURE_2D, t1);
    glTexImage2D(GL_TEXTURE_2D, 0, GL_RGBA, s_lado_pers, s_lado_pers, 0, GL_RGBA, GL_UNSIGNED_BYTE, rgba1);
    Parametros();
    /* dois quadros iguais (o 2º espera o 1º acabar e devolve a tela dele), os dois quadrados como no PALETATELA da VU1:
     * a base em x 218 e a variação em x 318, de y 132 a 196 */
    for (int volta = 0; volta < 2; volta++) {
        Gl_Comecar();
        glClearColor(0.125f, 0.125f, 0.125f, 1.0f);
        glClear(GL_COLOR_BUFFER_BIT | GL_DEPTH_BUFFER_BIT);
        glMatrixMode(GL_PROJECTION);
        glLoadIdentity();
        glOrtho(0.0f, 640.0f, 448.0f, 0.0f, -1.0f, 1.0f);
        glMatrixMode(GL_MODELVIEW);
        glLoadIdentity();
        glDisable(GL_DEPTH_TEST);
        glDisable(GL_LIGHTING);
        glDisable(GL_COLOR_MATERIAL);
        glDisable(GL_ALPHA_TEST);
        glEnable(GL_TEXTURE_2D);
        glTexEnvi(GL_TEXTURE_ENV, GL_TEXTURE_ENV_MODE, GL_MODULATE);
        const GLfloat branco[4] = { 1.0f, 1.0f, 1.0f, 1.0f };
        glMaterialfv(GL_FRONT_AND_BACK, GL_DIFFUSE, branco);
        glColor4fv(branco);
        QuadradoTextura(s_tex_pers, 218.0f, 132.0f);
        QuadradoTextura(t1, 318.0f, 132.0f);
        glDisable(GL_TEXTURE_2D);
        Gl_Terminar(frame);
        Gl_Trocar();
    }
    Gl_Comecar();
    Gl_Terminar(frame); /* espera o 2º quadro acabar: a tela dele é a pronta */
    Gl_Trocar();
    int w = (int)frame->width;
    unsigned int *l = (unsigned int *)memalign(64, (size_t)w * 64 * 4);
    if (!l) {
        free(rgba1);
        snprintf(msg, (size_t)max, "sem memoria para ler a tela");
        return 0;
    }
    Tela_Ler(frame, (u32 *)l, 0, 132, w, 64);
    const unsigned int *p0 = pals, *p1 = pals + 256 * kv;
    const int folga = 4;
    int casou = 0, total = 0, mudou = 0;
#define CANAL(v, s) ((int)(((v) >> (s)) & 0xFF))
#define PERTO(a, b) (abs(CANAL(a, 0) - CANAL(b, 0)) <= folga && abs(CANAL(a, 8) - CANAL(b, 8)) <= folga && abs(CANAL(a, 16) - CANAL(b, 16)) <= folga)
    for (int y = 6; y < 58; y += 2)
        for (int x = 6; x < 58; x += 2) {
            unsigned int a = l[y * w + 218 + x], b = l[y * w + 318 + x];
            total++;
            if (!PERTO(a, b)) mudou++;
            for (int i = 0; i < 256; i++)
                if (PERTO(a, p0[i]) && PERTO(b, p1[i])) {
                    casou++;
                    break;
                }
        }
#undef PERTO
#undef CANAL
    free(l);
    glDeleteTextures(1, &t1);
    free(rgba1);
    int ok = total > 0 && casou * 100 >= total * 95 && mudou >= 1;
    snprintf(msg, (size_t)max, "o jogador pelo ps2gl: %d paletas; a textura refeita pela CLUT; %d de %d pixels sao a mesma entrada nas paletas 0 e %d (%d entradas trocadas), %d mudaram de cor com a variacao",
             n, casou, total, kv, mais, mudou);
    return ok;
}

extern "C" void Gl_Comecar(void) { pglBeginGeometry(); }

extern "C" void Gl_Terminar(framebuffer_t *pronta)
{
    pglEndGeometry();
    /* espera o quadro anterior acabar de ser desenhado: a tela dele (s_desenho) está pronta para ler */
    if (!s_primeiro) pglFinishRenderingGeometry(PGL_DONT_FORCE_IMMEDIATE_STOP);
    pronta->address = pglGetGsMemAreaWordAddr(s_tela[s_desenho]);
}

extern "C" void Gl_Trocar(void)
{
    pglWaitForVSync();
    pglSwapBuffers();
    s_desenho ^= 1;
    pglRenderGeometry();
    s_primeiro = 0;
}

/* HE4: a transparência dos objetos (o recorte e a mistura pela paleta) é da cadeia da VU1; no ps2gl, SKIP */
int Mundo_TesteTransparencia(framebuffer_t *frame, zbuffer_t *z, char *msg, int max)
{
    (void)frame;
    (void)z;
    snprintf(msg, (size_t)max, "a transparencia dos objetos e da cadeia da VU1 (o ps2gl nao tem o recorte pela paleta)");
    return -1;
}
