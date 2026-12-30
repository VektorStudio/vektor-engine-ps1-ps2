#include "mundo.h"
#include "controle.h"
#include "personagem_ia.h"
#include "terreno.h"
#include "terreno_ia.h"
#include "doutor.h"
#include "fps.h"
#include "luz.h"
#include "faixa.h"
#include "particulas.h"
#include "pedacos.h"
#include "sprite3d.h"
#include "camada2d.h"
#include "sombra.h"
#include "decal.h"
#include "lanterna.h"
#include "rosto.h"
#include "clima.h"
#include "pausa.h"
#include "creditos.h"
#include "simd.h"
#include "lod.h"
#include "octree.h"
#include "pacote.h"
#include "mapa.h"
#include "disco.h"
#include "agua.h"
#include "mar.h"
#include "efeitos.h"
#include "reflexo.h"
#include "inspetor.h"
#include "anel.h"
#include "rw.h"
#include "sala.h"
#include "camera.h"
#include "fundo.h"
#include "ps2_hw_opt.h"
#include "ceu.h"
#include "detalhe.h"
#include "cinematica.h"
#include "fantasma.h"
#include "filme3d.h"
#include "dialogo.h"
#include "ator.h"
#include "entidade.h"
#include "ragdoll.h"
#include "tentaculo_ps2.h"
#include "fisica_mundo_ps2.h"
#include "enigma.h"
#include "arsenal_rpg_ps2.h"
#include "hudvida.h"
#include "som.h"
#include "som3d.h"
#include "boca.h"

#include <math.h>
#include <malloc.h>
#include <stdlib.h>
#include <string.h>
#include <kernel.h>
#include <timer.h>
#include <dma.h>
#include <dma_tags.h>
#include <gif_tags.h>
#include <gs_psm.h>
#include <gs_gp.h>
#include <graph.h>
#include <draw3d.h>
#include <libpad.h>
#include <stdio.h>
#include <screenshot.h>
#include <draw.h>
#ifdef PS2_DESENHO_VU1
#include "vu1.h"
#endif
#ifdef PS2_DESENHO_PS2GL
#include "mundo_gl.h"
#endif
#include "luz_assada.h"
#include "luz_viva.h"
#include "realismo_ps2.h"
#include "blinn_bump_ps2.h"

/* os objetos da Produção IA, já na posição da fila (fora da struct: podem ser 30000 vértices) */
static VECTOR s_mpos[MODELOS_MAX_VERTS] ARENA_NIVEL __attribute__((aligned(128)));
static VECTOR s_mcor[MODELOS_MAX_VERTS] ARENA_NIVEL __attribute__((aligned(128)));
static VECTOR s_mst[MODELOS_MAX_VERTS] ARENA_NIVEL __attribute__((aligned(128)));
/* a luz (luz.h): as normais dos objetos (no mundo, suaves) e as cores já iluminadas pelo EE (o recorte e o ps2gl; a VU1
 * ilumina sozinha), refeitas quando a luz muda; o personagem: as normais de ligação (o skin da VU1), as do quadro e as
 * cores do quadro (quando o EE desenha) */
/* (alocadas uma vez, no Mundo_Iniciar, do tamanho dos modelos e do personagem: fixas, só ocupariam ~1,6 MB) */
static VECTOR *s_mnrm, *s_mcor_luz, *s_jnrm_bind, *s_jnrm, *s_jcor_luz;
/* os deltas dos 2 alvos de morph ativos do personagem, intercalados em buffer duplo (DT-102; sem Quadro_Esperar()!) */
static VECTOR *s_jmorph[2];
static int s_jmorph_versao[2] = { -1, -1 };
static int s_jmorph_buf;
static int s_luz_versao;
static int s_luz_geracao = 1; /* muda a cada montagem dos objetos (as cores de base, a luz assada e os LODs novos) */
/* a octree das caixas do mundo (montada no Mundo_Iniciar; o jogador pede só as caixas perto dele) */
static Octree s_oct;
/* a água (agua.h): uma por mundo; a malha do recorte do EE (alocada do tamanho dela) e o tempo das ondas */
static Agua s_agua;
static VECTOR *s_apos, *s_acor;
static int s_amax;
#ifndef PS2_DESENHO_PS2GL
static int s_aquadros;
/* o mar do bloco AQ (mar.h, 17/11/2026): a malha plana no nível da água em blocos de MAR_BLOCO x MAR_BLOCO quadrados (os
 * vértices de cada bloco juntos; a cor pela profundidade, feita uma vez no Mundo_DefinirAgua), a textura da espuma em duas
 * áreas da VRAM (uma por quadro: a do quadro anterior pode estar desenhando) e o pacote que sobe a textura dentro do quadro */
#define MAR_QUADS 32  /* a malha: 32 x 32 quadrados na ordem Z (o bloco que cruza a borda se divide até 2 x 2) */
#define MAR_NIVEIS 6  /* os lados 1, 2, 4, 8, 16 e 32 */
#define MAR_VU_MAX 256
#define MAR_PAC_QW (6 + MAR_LADO * MAR_LADO / 4)
static Mar s_mar;
static VECTOR *s_marpos, *s_marst;
/* AQ8: as ondas na malha. As posições em dois buffers (um por quadro: o anterior pode estar indo para a VU1), a grade dos
 * 33 x 33 pontos únicos (x, z, o quanto a onda cresce ali e a fundura) e de que ponto é cada vértice; a escala das ondas */
static VECTOR *s_marposb[2];
static int s_mar_buf;
static unsigned short *s_mar_gi;
static float s_mar_grade[(MAR_QUADS + 1) * (MAR_QUADS + 1)][4];
/* FR1 (20/11/2026): tudo de um vértice depende só do ponto da grade dele, então as contas são por ponto (1089) e os
 * vértices (6144) só copiam. Num bloco só, alocado com o mar (MarMontarMalha): o S/T de cada ponto, a cor de base (pela
 * fundura) em float e em inteiros, e neste quadro a posição com a onda e a cor com o Fresnel e a beira em float (o recorte
 * do EE copia dela os vértices dos blocos dele; na VU1 os outros não precisam) e em inteiros. Os pontos da beira, sem
 * repetir. (Antes a cor de base ficava por vértice: 220 KB a mais, e a conta em cada vértice pesava 1,7 ms do EE.) */
#define MAR_PONTOS ((MAR_QUADS + 1) * (MAR_QUADS + 1))
static VECTOR *s_mar_stg, *s_mar_gcor, *s_mar_pp, *s_mar_pcf;
static u32 (*s_mar_gcori)[4], (*s_mar_pci)[4];
static unsigned short s_mar_gbeira[MAR_PONTOS];
static int s_n_gbeira;
static float s_mar_esc = 1.0f;
static float s_mar_org[2]; /* o canto da janela da malha (MarJanela) */
/* AQ3: a beira. As cores em dois buffers (um por quadro), refeitas por quadro; os pontos da beira (a fundura de -0,4 a
 * 0,6 m: a água rasa e a areia logo acima dela) com a cor própria */
static VECTOR *s_marcfb[2], *s_marcf;
static u32 (*s_marcib[2])[4], (*s_marci)[4];
#define MAR_BEIRA_SECO (-0.4f) /* até aqui na areia a espuma da beira sobe */
static unsigned char s_mar_seco[MAR_NIVEIS][MAR_QUADS * MAR_QUADS];
static float s_mar_dq[2];
/* a ordem Z: o índice m tem os bits de i nas posições pares e os de j nas ímpares */
static void MarDesentrelacar(int m, int *i, int *j)
{
    *i = *j = 0;
    for (int b = 0; b < 5; b++) {
        *i |= ((m >> (2 * b)) & 1) << b;
        *j |= ((m >> (2 * b + 1)) & 1) << b;
    }
}
static int s_mar_tex[2] = { -1, -1 }, s_mar_slot;
static qword_t s_mar_pac[2][MAR_PAC_QW] __attribute__((aligned(64)));
static float s_mar_jx, s_mar_jz;
/* RV32: a água com a foto (ps2.agua_foto). No lugar da textura simulada do mar vai a textura de um modelo do jogo, subida
 * uma vez para as duas áreas do mar na VRAM (MarFotoSubir); o S/T de cada quadrado conta a partir da repetição inteira
 * dele (fica pequeno com qualquer azulejo) e anda com a correnteza; a cor é o tom vezes a luz assada da sala (refeita
 * quando a janela anda ou as lâmpadas mudam) mais a luz viva de cada quadro (MarFotoLuzViva). Sem anéis nem física. */
static int s_mar_foto;                 /* 1 = a malha do mar de agora é a da foto */
static int s_mar_foto_tex, s_mar_foto_clut, s_mar_foto_tw, s_mar_foto_tbw; /* a textura e a paleta na VRAM, o log2 do lado e a largura do buffer / 64 */
static int s_mar_foto_luz = -1;        /* a versão das lâmpadas assadas com que a cor de base foi feita (-1 = refazer) */
static int s_mar_passos;               /* o relógio dela em passos da lógica (60 por segundo também nos 30 fps) */
static float s_mar_foto_q[MAR_QUADS * MAR_QUADS][2]; /* a repetição inteira (S, T) de cada quadrado da janela */
static VECTOR *s_marstb[2];            /* os dois buffers do S/T (o da foto muda a cada quadro e o do quadro anterior pode estar indo para a VU1; o mar usa só o 1º) */
static const Ps2ModeloIa *s_mar_foto_teste; /* o AGUAFOTOTEST põe aqui a textura dele, no lugar da do modelo */
/* AQ10: a superfície do mar em (x, z) para o jogador: o nível, a onda da grade (os anéis, até 15 cm) e o balanço lento do
 * mar (8 cm a cada ~3 s); fora da área, sem água */
static float MarSuperficie(float x, float z)
{
    if (x < s_agua.x0 || x > s_agua.x0 + s_agua.largura || z < s_agua.z0 || z > s_agua.z0 + s_agua.profundidade) return JOG_SEM_AGUA;
    /* AQ8: a mesma conta da malha (as ondas de Gerstner e os anéis), pelo quanto a onda cresce ali (no raso ela morre) */
    float f = 1.0f;
    if (Terreno_Existe()) {
        float d = s_agua.nivel - Terreno_Altura(x, z);
        f = d <= 0.0f ? 0.0f : d >= 1.5f ? 1.0f : d * (1.0f / 1.5f);
    }
    float dy, dx, dz;
    Mar_Gerstner(s_mar_esc * f, x, z, (float)s_aquadros * (1.0f / 60.0f), &dy, &dx, &dz);
    return s_agua.nivel + dy + 0.15f * f * Mar_Onda(&s_mar, x, z);
}
#endif
/* as versões reduzidas dos objetos (lod.h), alocadas no Mundo_Iniciar do tamanho que deram: a posição, a cor (a original
 * e a iluminada pelo EE), o S/T, a normal e (VU1) a cor em inteiros; e quantos objetos têm cada nível */
static VECTOR *s_lcor, *s_lcor_luz, *s_lnrm;
#ifndef PS2_DESENHO_PS2GL
static VECTOR *s_lpos, *s_lst;
static u32 (*s_lcor_i)[4];
static int s_lpos_cap, s_lcor_cap, s_lcor_luz_cap, s_lst_cap, s_lnrm_cap, s_lcor_i_cap; /* (o Reservar) */
#endif
static int s_l_total, s_lod_objs[LOD_NIVEIS], s_lod_quadro[LOD_NIVEIS];
#ifndef PS2_DESENHO_PS2GL
static void MontarLods(int nm, int n_ped);
#endif

static VECTOR *Vetores(VECTOR *antigo, int n)
{
    free(antigo);
    return (VECTOR *)memalign(64, (size_t)(n > 0 ? n : 1) * sizeof(VECTOR));
}

/* as caixas de colisão do modelo (DT-112), pelo nome (o s_col_teste vem antes: o PAREDETEST) */
static const Ps2ColisaoIa *s_col_teste;
static const Ps2ColisaoIa *ColisaoDe(const char *nome)
{
    if (!nome) return 0;
    if (s_col_teste && strcmp(s_col_teste->nome, nome) == 0) return s_col_teste;
    for (int i = 0; i < g_ColisoesIaCount; i++)
        if (g_ColisoesIa[i].n > 0 && g_ColisoesIa[i].nome && strcmp(g_ColisoesIa[i].nome, nome) == 0) return &g_ColisoesIa[i];
    return 0;
}

/* MJ5c: o sentido da rampa do modelo (o lado que sobe) girado pelo objeto (wx = px*cy + pz*sy, wz = -px*sy + pz*cy),
 * no eixo mais perto (a caixa do mundo é alinhada aos eixos) */
static int RampaGirada(int r, float cy, float sy)
{
    if (r <= JOG_RAMPA_NADA || r > JOG_RAMPA_MENOS_Z) return JOG_RAMPA_NADA;
    float dx = r == JOG_RAMPA_MAIS_X ? 1.0f : r == JOG_RAMPA_MENOS_X ? -1.0f : 0.0f;
    float dz = r == JOG_RAMPA_MAIS_Z ? 1.0f : r == JOG_RAMPA_MENOS_Z ? -1.0f : 0.0f;
    float wx = dx * cy + dz * sy, wz = -dx * sy + dz * cy;
    if ((wx < 0 ? -wx : wx) >= (wz < 0 ? -wz : wz)) return wx >= 0 ? JOG_RAMPA_MAIS_X : JOG_RAMPA_MENOS_X;
    return wz >= 0 ? JOG_RAMPA_MAIS_Z : JOG_RAMPA_MENOS_Z;
}

/* um vetor dos objetos que só cresce: a troca de sala reusa o espaço da maior sala já vista em vez de devolver e pedir de
 * novo (com o heap picado, a volta a uma sala grande não achava um pedaço inteiro do tamanho pedido) */
static void *Reservar(void *antigo, int *cap, int n, size_t tam)
{
    if (antigo && n <= *cap) return antigo;
    free(antigo);
    void *p = memalign(64, (size_t)(n > 0 ? n : 1) * tam);
    *cap = p ? n : 0;
    return p;
}
static int s_mnrm_cap, s_mcor_luz_cap;
/* as paredes (DT-112): caixas de colisão sem desenho, da sala (as paredes de um modelo de planta, que como objeto viraria
 * um bloco maciço só); entram nas caixas do jogador depois das dos objetos e saem na troca de sala */
static Caixa s_par[MUNDO_PAREDES];
static int s_n_par;


static int s_pacote_qw = MUNDO_QWORDS; /* o pacote do quadro (Mundo_TamanhoPacote, DT-143) */
#define PACOTE_CABECALHOS_TODOS ((ENT_MAX + RW_MAX_MODELOS * RW_MAX_PARTES) * 16) /* (o PACOTE_CABECALHOS de baixo) */
#ifndef PS2_DESENHO_PS2GL
/* a saída do recorte (prontos para o GS): o que não tem textura e o que tem */
static xyz_t s_sxyz[MUNDO_SAIDA_SEM] ARENA_NIVEL __attribute__((aligned(128)));
static color_t s_srgba[MUNDO_SAIDA_SEM] ARENA_NIVEL __attribute__((aligned(128)));
static xyz_t s_cxyz[MUNDO_SAIDA_COM] ARENA_NIVEL __attribute__((aligned(128)));
static color_t s_crgba[MUNDO_SAIDA_COM] ARENA_NIVEL __attribute__((aligned(128)));
static texel_t s_cstq[MUNDO_SAIDA_COM] ARENA_NIVEL __attribute__((aligned(128)));
/* o pacote do quadro (Mundo_TamanhoPacote, DT-143): os qwords dele e o que passa da parte fixa (o orçamento do recorte).
 * Sai também a folga dos cabeçalhos que a parte fixa não conta: os atores com textura pelo EE (um pedaço por entidade) e
 * as partes dos modelos RenderWare (a textura, o alfa, o começo e o fim do desenho: até 16 qwords cada). */
#define PACOTE_CABECALHOS ((ENT_MAX + RW_MAX_MODELOS * RW_MAX_PARTES) * 16)
static inline int OrcamentoPacote(void)
{
    int o = s_pacote_qw - MUNDO_QWORDS_FIXO - PACOTE_CABECALHOS;
    return o > 0 ? o : 0;
}
#endif

/* um pedaço da fila por objeto: onde começam os vértices dele, a faixa dele na saída com textura, a textura na VRAM e a
 * caixa que o envolve (no mundo) */
typedef struct {
    int inicio, verts, com_textura, saida_ini, saida_n;
    int fx_ini, fx_n; /* a faixa de triângulos do objeto para a VU1 (faixa.h); fx_n = 0: vai a lista de triângulos */
    int lod_ini[LOD_NIVEIS], lod_n[LOD_NIVEIS]; /* as versões reduzidas (lod.h) nos vetores s_l*; lod_n = 0: não tem */
    int luz_v[LOD_NIVEIS], luz_g[LOD_NIVEIS]; /* a versão da luz e a geração das cores em que as cores do EE foram feitas */
    int luz_pos[LOD_NIVEIS];                  /* a próxima fatia de vértices a refazer (LuzPedaco) */
    int tex_gs; /* a textura subiu arrumada para o GS (do PACOTE.BIN v2) */
    int modelo;   /* o modelo da Produção IA (g_Modelos) deste pedaço */
    int colocado; /* o objeto posicionado (item 49a) que virou este pedaço; -1 = a fila do mundo de teste */
    int caixa;    /* a caixa de colisão dele em m->caixas (-1 = sem): a luz assada não faz sombra nele mesmo */
    int reflexo; /* a força do reflexo (0 = sem; até 128: reflexo.h, só no desenho pela VU1) */
    int anel;    /* 1 = a textura não coube e sobe pelo anel a cada quadro (anel.h, só na VU1) */
    int pronto;  /* 1 = os lotes prontos do PACOTE.BIN conferidos (item 8): sem a luz do jogo, sem LOD, pela matriz do pedaço */
    MATRIX mundo __attribute__((aligned(16))); /* o modelo -> o mundo (o giro em Y, a escala e o lugar), em linhas */
    AnelTex atex;
    texbuffer_t tex;
    clutbuffer_t clut;
    float min[3], max[3];
    qword_t tex0[2] __attribute__((aligned(16))); /* o TEX0 (A+D, EOP = 0) para o prefixo do lote da VU1 */
    qword_t mip[3] __attribute__((aligned(16))); /* F24: A+D com o MIPTBP1 e o TEX1 dos mipmaps, antes do objeto */
    int mip_n;   /* F24: 3 com os mipmaps, 0 sem */
    int recorte; /* DT-230: a paleta tem texel com alfa abaixo de 64 (as pontas do cabelo): o alfa da textura e o teste de alfa */
    int mistura; /* HE4: a paleta tem alfa no meio (o vidro): desenhado depois do opaco, de trás para a frente, sem gravar o Z */
} Pedaco;

#ifdef PS2_DESENHO_VU1
/* as cores em inteiros (R, G, B, A; 128 = 1,0), como a VU1 manda para o RGBAQ */
static u32 s_cor_i[MUNDO_VERTS][4] __attribute__((aligned(16)));
static u32 s_jcor_i[PERS_MAX_VERTS][4] ARENA_NIVEL __attribute__((aligned(16)));
/* o skin pela VU1: os vértices no espaço de ligação, os dados de skin (os 2 ossos e os pesos) e a paleta do quadro */
static VECTOR s_jbind[PERS_MAX_VERTS] ARENA_NIVEL __attribute__((aligned(16)));
static u32 s_jskin[PERS_MAX_VERTS][4] ARENA_NIVEL __attribute__((aligned(16)));
static VECTOR s_paleta[VU1_OSSOS][4] __attribute__((aligned(16)));
/* o "skinNaBorda": "vu1" do projeto (DT-130, o SKINBORDA do make): o personagem com esqueleto que cruza a borda da tela
 * vai pela VU1 (somem só os triângulos com um vértice fora do volume); sem ele, pelo skin e o recorte do EE */
#ifdef PS2_SKIN_BORDA_VU1
#define SKIN_BORDA_VU1 1
#else
#define SKIN_BORDA_VU1 0
#endif
/* DT-300: o "skinNaBorda": "vu1recorte": quem cruza a borda vai pela entrada SkinRecorte (exata; a VU1 trabalha mais) */
#ifdef PS2_SKIN_BORDA_RECORTE
#define SKIN_BORDA_RECORTE 1
#else
#define SKIN_BORDA_RECORTE 0
#endif
static int s_skin_vu; /* 1 = o personagem importado anima pela VU1 (o EE só calcula os ossos) */
static u32 s_tcor_i[TERR_MAX_VERTS][4] ARENA_NIVEL __attribute__((aligned(16))); /* as cores do terreno em inteiros */
static u32 s_mcor_i[MODELOS_MAX_VERTS][4] ARENA_NIVEL __attribute__((aligned(16)));
/* as faixas de triângulos dos objetos (alocadas no Mundo_Iniciar, do tamanho que deram): a posição, a cor, o S/T e a
 * normal de cada vértice da faixa */
static VECTOR *s_fpos, *s_fst, *s_fnrm;
static u32 (*s_fcor_i)[4];
#ifdef PS2_DESENHO_VU1
static int s_fpos_cap, s_fst_cap, s_fnrm_cap, s_fcor_i_cap; /* (o Reservar) */
#endif
static int s_fx_soltos, s_fx_total, s_fx_ok = 1;
/* e as do terreno, por setor (a chave: posição e cor; o terreno não tem luz nem textura) */
static VECTOR *s_tfpos;
static u32 (*s_tfcor_i)[4];
static int s_tf_ini[TERR_MAX_SETORES], s_tf_n[TERR_MAX_SETORES], s_tf_soltos, s_tf_total;
/* de onde veio cada vértice das faixas do terreno (só com a oclusão do terreno, DT-200: a troca de sala recopia as cores
 * por aqui, sem montar as faixas de novo) */
static int *s_tf_src;

static void MontarFaixasTerreno(const Mundo *m)
{
    Quadro_Esperar(); /* DT-303: a cadeia em voo lê as faixas do terreno por referência */
    int n_setores = 0;
    const TerrSetor *setores = Terreno_Setores(&n_setores);
    free(s_tfpos);
    free(s_tfcor_i);
    free(s_tf_src);
    s_tfpos = 0;
    s_tfcor_i = 0;
    s_tf_src = 0;
    s_tf_soltos = s_tf_total = 0;
    for (int s = 0; s < TERR_MAX_SETORES; s++) s_tf_n[s] = 0;
    if (m->n_terr <= 0 || n_setores <= 0) return;
    int max = m->n_terr / 3 * 5 + 8;
    float *chave = (float *)malloc((size_t)m->n_terr * 6 * sizeof(float));
    int *idx = (int *)malloc((size_t)max * sizeof(int));
    /* uma faixa só entra se for menor que a lista do setor: o total cabe no tamanho do terreno */
    s_tfpos = (VECTOR *)memalign(64, (size_t)m->n_terr * sizeof(VECTOR));
    s_tfcor_i = (u32(*)[4])memalign(64, (size_t)m->n_terr * 16);
    if (&g_OclusoesTerrIaCount && g_OclusoesTerrIaCount > 0) s_tf_src = (int *)malloc((size_t)m->n_terr * sizeof(int));
    if (chave && idx && s_tfpos && s_tfcor_i) {
        for (int i = 0; i < m->n_terr; i++)
            for (int e = 0; e < 3; e++) {
                chave[i * 6 + e] = m->tpos[i][e];
                chave[i * 6 + 3 + e] = m->tcor[i][e];
            }
        int total = 0;
        for (int s = 0; s < n_setores && s < TERR_MAX_SETORES; s++) {
            int ini = setores[s].inicio, nv = setores[s].verts;
            int nf = Faixa_Montar(chave + ini * 6, 6, nv, idx, max);
            if (nf <= 0 || nf >= nv) continue;
            if (!Faixa_Conferir(chave + ini * 6, 6, nv, idx, nf)) {
                s_fx_ok = 0;
                continue;
            }
            s_tf_ini[s] = total;
            s_tf_n[s] = nf;
            for (int j = 0; j < nf; j++) {
                memcpy(s_tfpos[total + j], m->tpos[ini + idx[j]], sizeof(VECTOR));
                memcpy(s_tfcor_i[total + j], s_tcor_i[ini + idx[j]], 16);
                if (s_tf_src) s_tf_src[total + j] = ini + idx[j];
            }
            total += nf;
            s_tf_soltos += nv;
            s_tf_total += nf;
        }
    }
    free(chave);
    free(idx);
}


static void CoresInteiras(u32 (*o)[4], const VECTOR *c, int n)
{
    for (int i = 0; i < n; i++) {
        for (int k = 0; k < 3; k++) o[i][k] = (u32)(c[i][k] * 128.0f);
        o[i][3] = 0x80;
    }
}
#endif
static Pedaco s_ped[MODELOS_MAX];
static int s_n_ped;
/* MJ6: o achado na tabela do PC de cada pedaço (0 = nenhum); na última montagem, quantos levaram a cor assada no PC e
 * os ciclos da luz assada (a cópia e a pintura dos outros); e a sala do último LUZPC */
static const Ps2OclusaoIa *s_ped_ao[MODELOS_MAX];
static int s_luz_pc, s_luzpc_pend;
/* F54: o lightmap das lâmpadas (Ps2OclusaoIa.lm_*): os da sala num atlas de 256 x 256 em 8 bits (a luz no alfa da CLUT,
 * 128 = 1,0) montado na RAM e subido uma vez por montagem; s_mlm = o S/T de cada vértice no atlas; s_lm_ped = o pedaço
 * com o 2º passe (Cd * As, sem gravar o Z). Desligado (ps2.luz_mapa), a luz volta à cor dos vértices. */
#define LM_ATLAS 256
static int s_lm_liga __attribute__((unused)) = 1, s_lm_n, s_lm_falta;
static int s_lm_tex __attribute__((unused)) = -1, s_lm_clut __attribute__((unused)) = -1, s_mlm_cap __attribute__((unused));
static unsigned char s_lm_ped[MODELOS_MAX];
#ifdef PS2_DESENHO_VU1
/* RV19: a luz viva (luz_viva.h). O pedaço que alguma luz alcança vai pela lista de triângulos com a cor refeita a cada
 * mudança da luz; a faixa, os LODs e o lote pronto dele (que guardam cópias da cor) ficam guardados aqui e voltam quando
 * a luz sai. s_lv_cor: a cor assada mais a luz viva em float (a entrada da luz do jogo no recorte do EE, no lugar do
 * s_mcor), reservada na montagem só quando o jogo pediu alguma luz viva. A pintura tem um teto de vértices por passo
 * (LUZ_VIVA_VERTS_PASSO, perto de 1,7 ms do EE): o que passa dele fica para o passo seguinte, em rodízio a partir do 1º
 * que ficou de fora (s_lv_prox, s_lv_pend), cada pedaço com a versão da luz com que foi pintado (s_lv_pv). */
#define LUZ_VIVA_VERTS_PASSO 3000
static unsigned char s_lv_ped[MODELOS_MAX], s_lv_pronto[MODELOS_MAX];
static int s_lv_fx[MODELOS_MAX], s_lv_lod[MODELOS_MAX][LOD_NIVEIS], s_lv_pv[MODELOS_MAX];
static int s_lv_versao = -1, s_lv_tocados, s_lv_verts, s_lv_cor_cap, s_lv_sem, s_lv_prox, s_lv_pend, s_lv_passo;
static VECTOR *s_lv_cor;
static u32 s_lv_ticks;
#endif
static VECTOR *s_mlm __attribute__((unused));
/* F39 (08/12/2026): as cascas (pelos e grama) dos objetos postos: a malha repetida em até CASCAS_MAX cascas pela normal
 * (s_cpos, montadas com a sala), o S/T plano pelo eixo maior da normal (s_cst, 0,5 m por repetição), a textura de ruído
 * 64 x 64 com uma CLUT por casca (o cinza clareando para fora, o alfa = o índice / 2) e o teste de alfa "maior que" subindo
 * por casca (os fios afinam); o vento só desloca as de fora (a matriz de cada casca) */
#define CASCAS_MAX 8
typedef struct {
    int n;
    float alt, vento;
} Casca;
static Casca s_cas[MUNDO_COLOCADOS];
/* F51: a tela dividida (só na VU1) e a 2ª câmera (a posição e o alvo, do Lua) */
static int s_div, s_div_ult;
/* F63: as câmeras de TV do replay (as posições fixas do Lua); tocando a fita, a mais perto do fantasma olha para ele */
#define TV_CAMS 8
static float s_tv[TV_CAMS][3];
static int s_tv_n;
static float s_div_pos[3] __attribute__((unused)), s_div_alvo[3] __attribute__((unused));
static VECTOR *s_cpos __attribute__((unused)), *s_cst __attribute__((unused));
static int s_cpos_cap __attribute__((unused)), s_cst_cap __attribute__((unused));
static int s_casca_pini[MODELOS_MAX] __attribute__((unused)), s_casca_sini[MODELOS_MAX] __attribute__((unused));
static int s_cas_tex __attribute__((unused)) = -1, s_cas_clut[CASCAS_MAX] __attribute__((unused));
static u32 s_luz_ticks;
static char s_luzpc_avisada[32];
/* os objetos posicionados (item 49a): o jogo põe cada modelo onde quer (ps2.objeto), quantas vezes quiser; a textura de
 * cada modelo sobe uma vez (s_mtex) e as cópias usam a mesma. Sem nenhum posicionado, os objetos ficam na fila do mundo
 * de teste (como antes); com o 1º, o chão de xadrez e o cubo de teste somem (o terreno fica; DT-223: o xadrez também
 * saía pela VU1, porque as fileiras dele eram mandadas sem olhar o m->n). */
typedef struct {
    int usado, modelo, escondido, colide, reflexo;
    float x, y, z, yaw, escala;
    int dentro; /* RV19: a casca vista por dentro (o túnel, a caverna): as normais da luz apontam para o centro dela */
    int sem_gi; /* se 1, ignora as sondas GI/PRT SH1 da sala (realismo_ps2.c) */
    int abafa_som; /* 0 = auto (octree), 1 = abafa som ponderado (abafa_peso), 2 = transparente ao som */
    float abafa_peso; /* 0.05..0.95 (padrão VKT_SOM_ABSORCAO_PADRAO = 0.60) */
    int blinn_ativo; /* se 1, aplica especular Blinn-Phong + Fresnel + Bump tangent-space (blinn_bump_ps2.c) */
    float blinn_forca, blinn_brilho, blinn_bump, blinn_fresnel;
    float blinn_cor[3];
} Colocado;
static Colocado s_col[MUNDO_COLOCADOS];
static void Mundo_SincronizarSomCaixas(void);

/* As normais da luz de um pedaço (suaves). O Luz_Normais vira todas para fora do centro do modelo, o certo para o objeto
 * visto por fora; a casca vista por dentro (RV19, Mundo_ObjetoPorDentro) fica com elas viradas para o centro: sem isso
 * nenhuma luz de dentro do túnel (a assada, a viva, a do jogo) chega às paredes dele. */
static void NormaisPedaco(const Pedaco *pd, VECTOR *nrm, const float *pos, int n)
{
    Luz_Normais(nrm, pos, 4, n, 1);
    if (pd->colocado >= 0 && s_col[pd->colocado].dentro)
        for (int i = 0; i < n; i++)
            for (int e = 0; e < 3; e++) nrm[i][e] = -nrm[i][e];
}
static Pedaco s_mtex[MODELOS_MAX];
static int s_mtex_prontas, s_posicionado, s_obj_sujo, s_obj_faltou, s_obj_sombra, s_n_base;
/* a oclusão de ambiente (item 52a): na última montagem, os objetos postos, os achados na tabela e os vértices
 * escurecidos; e a sala da última montagem já anunciada (Mundo_OclusaoNova) */
static int s_ao_objetos, s_ao_com, s_ao_vertices;
static char s_ao_sala[32], s_ao_avisada[32];

static int Mundo_OclusaoAplicar(VECTOR *cor, int verts, const unsigned char *corridas, int bytes)
{
    int v = 0, i = 0, escuros = 0;
    while (v < verts && i + 1 < bytes) {
        int n = corridas[i], c = corridas[i + 1];
        i += 2;
        v += n;
        for (int k = 0; k < c && v < verts && i + 2 < bytes + 0; k++, v++, i += 3) {
            cor[v][0] *= (float)corridas[i] * (1.0f / 128.0f);
            cor[v][1] *= (float)corridas[i + 1] * (1.0f / 128.0f);
            cor[v][2] *= (float)corridas[i + 2] * (1.0f / 128.0f);
            escuros++;
        }
    }
    return escuros;
}

static const Ps2OclusaoIa *Mundo_OclusaoAchar(const Ps2OclusaoIa *t, int n, const char *sala, const char *modelo, int verts, float x, float y,
                                       float z, float giro, float escala)
{
    if (!t || n <= 0 || !sala || !modelo) return 0;
    for (int i = 0; i < n; i++) {
        const Ps2OclusaoIa *o = &t[i];
        if (o->verts != verts || fabsf(o->x - x) > 0.01f || fabsf(o->y - y) > 0.01f || fabsf(o->z - z) > 0.01f || fabsf(o->giro - giro) > 0.001f ||
            fabsf(o->escala - escala) > 0.001f)
            continue;
        if (strcmp(o->sala, sala) == 0 && strcmp(o->modelo, modelo) == 0) return o;
    }
    return 0;
}

int Mundo_OclusaoNova(const char **sala, int *objetos, int *com, int *vertices)
{
    if (!&g_OclusoesIaCount || g_OclusoesIaCount <= 0 || !s_ao_sala[0] || s_ao_objetos == 0 || strcmp(s_ao_sala, s_ao_avisada) == 0) return 0;
    strcpy(s_ao_avisada, s_ao_sala);
    *sala = s_ao_sala;
    *objetos = s_ao_objetos;
    *com = s_ao_com;
    *vertices = s_ao_vertices;
    return 1;
}

static int Mundo_OclusaoGrade(unsigned char *grade, int verts, const unsigned char *corridas, int bytes)
{
    memset(grade, 128, (size_t)verts * 3);
    int v = 0, i = 0, escuros = 0;
    while (v < verts && i + 1 < bytes) {
        int n = corridas[i], c = corridas[i + 1];
        i += 2;
        v += n;
        for (int k = 0; k < c && v < verts && i + 2 < bytes + 0; k++, v++, i += 3) {
            grade[v * 3] = corridas[i];
            grade[v * 3 + 1] = corridas[i + 1];
            grade[v * 3 + 2] = corridas[i + 2];
            escuros++;
        }
    }
    return escuros;
}

/* a oclusão do terreno (DT-200): a soma dos objetos achados na montagem, a versão posta no terreno agora (0 = as cores de
 * sempre), a grade dos fatores dela e o autoteste da última troca (a cor do vértice mais escuro contra a do PC) */
static unsigned int s_ao_assin;
static const Ps2OclusaoTerrIa *s_aot_atual;
static unsigned char s_aot_grade[TERR_MAX_LADO * TERR_MAX_LADO * 3];
static int s_aot_pend, s_aot_ok, s_aot_escuros, s_aot_amostra, s_aot_cor[3], s_aot_pc[3];
static char s_aot_sala[32];

static void OclusaoTerreno(Mundo *m)
{
    if (!&g_OclusoesTerrIaCount || g_OclusoesTerrIaCount <= 0 || m->n_terr <= 0) return;
    Quadro_Esperar(); /* DT-303: as cores do terreno (s_tcor_i) vão por referência na cadeia em voo */
    int nv = g_TerrLado * g_TerrLado;
    const Ps2OclusaoTerrIa *t = 0;
    for (int i = 0; i < g_OclusoesTerrIaCount && !t; i++) {
        const Ps2OclusaoTerrIa *o = &g_OclusoesTerrIa[i];
        if (o->verts == nv && o->objetos == s_ao_com && o->assinatura == s_ao_assin && strcmp(o->sala, s_ao_sala) == 0) t = o;
    }
    if (t == s_aot_atual) return; /* a mesma versão (ou as cores de sempre de novo): nada a refazer */
    s_aot_atual = t;
    if (t) Mundo_OclusaoGrade(s_aot_grade, nv, t->corridas, t->bytes);
    int onde = -1;
    s_aot_escuros = Terreno_Recolorir(m->tcor, t ? s_aot_grade : 0, t ? t->amostra : -1, &onde);
#ifdef PS2_DESENHO_VU1
    CoresInteiras(s_tcor_i, m->tcor, m->n_terr);
    if (s_tf_src)
        for (int j = 0; j < s_tf_total; j++) memcpy(s_tfcor_i[j], s_tcor_i[s_tf_src[j]], 16);
    else if (s_tf_total > 0)
        MontarFaixasTerreno(m); /* sem a memória do índice: as faixas de novo (com as cores novas) */
#endif
    if (!t) return;
    /* o autoteste: a cor inteira (128 = 1,0) do vértice mais escuro, como a VU1 recebe, contra a que o PC calculou (a
     * FPU do EE arredonda para baixo e a do PC para o mais perto: 1 de diferença é o mesmo número) */
    s_aot_ok = onde >= 0;
    s_aot_amostra = t->amostra;
    for (int e = 0; e < 3; e++) {
#ifdef PS2_DESENHO_VU1
        s_aot_cor[e] = onde >= 0 ? (int)s_tcor_i[onde][e] : -1;
#else
        s_aot_cor[e] = onde >= 0 ? (int)(u32)(m->tcor[onde][e] * 128.0f) : -1;
#endif
        s_aot_pc[e] = t->esperado[e];
        if (abs(s_aot_cor[e] - s_aot_pc[e]) > 1) s_aot_ok = 0;
    }
    /* e escureceu de verdade: a cor do PC é menor que a do terreno sem a oclusão em algum canal */
    int mais_escuro = 0;
    for (int e = 0; e < 3 && t->amostra >= 0 && t->amostra < nv; e++)
        if (s_aot_pc[e] < (int)(u32)(g_TerrCor[t->amostra * 3 + e] * 128.0f)) mais_escuro = 1;
    if (!mais_escuro) s_aot_ok = 0;
    snprintf(s_aot_sala, sizeof s_aot_sala, "%s", s_ao_sala);
    s_aot_pend = 1;
}

int Mundo_OclusaoTerrenoNova(char *msg, int max)
{
    if (!s_aot_pend) return 0;
    s_aot_pend = 0;
    snprintf(msg, (size_t)max, "sala=%s vertices=%d amostra=%d cor=%d,%d,%d pc=%d,%d,%d", s_aot_sala, s_aot_escuros, s_aot_amostra, s_aot_cor[0],
             s_aot_cor[1], s_aot_cor[2], s_aot_pc[0], s_aot_pc[1], s_aot_pc[2]);
    return s_aot_ok ? 1 : 2;
}
static float s_cubo_base;
static int s_luz_assada_versao = -1; /* a versão das lâmpadas pintadas na montagem (item 49c) */
static int s_prt_versao = -1;        /* a versão das sondas GI/PRT SH1 da sala (realismo_ps2.c) */
static int s_blinn_versao = -1;      /* a versão da luz/câmera Blinn-Phong + bump (blinn_bump_ps2.c) */
#ifdef PS2_DESENHO_VU1
static int s_refl_versao = -1;       /* a versão do matcap 64x64 enviado ao GS (reflexo.c) */
#endif
static Pedaco s_jped; /* a textura do personagem importado e a faixa dele na saída com textura */
/* as paletas por faixa do jogador (item 53f): o TEX0 de cada uma e quantas couberam na VRAM (0 = só a de sempre) */
#ifndef PS2_DESENHO_PS2GL /* no ps2gl a textura do jogador é refeita com a CLUT da variação (DT-234, mundo_gl.cpp) */
static qword_t (*s_jtex0v)[2]; /* alocado só quando o jogador tem paletas (o jogo sem elas não gasta RAM) */
static int s_jpal_n;
#endif
static int s_jpal;
/* os atores animados (item 49f): os dados de cada tipo (a ligação, as cores, o S/T, o skin da VU1 e a textura), feitos
 * uma vez no começo; e, a cada quadro, as matrizes dos ossos (uma por vez), o skin no EE de quem vai pelo recorte e a
 * paleta de quem vai pela VU1 (uma por ator: o pacote da VU1 lê a paleta depois, no DMA) */
typedef struct {
    int pronto;
    VECTOR *bind, *cor, *st;
    u32 (*cor_i)[4];
    u32 (*skin)[4];
    u32 (*skin2)[4]; /* I2: os ossos 2 e 3 (só no tipo com "ossos4"; ele vai pela Skin4Luz, com a luz) */
    Pedaco tex;
    int pal_n; /* as paletas por faixa na VRAM (item 53f): 0 = só a de sempre */
    qword_t (*tex0v)[2]; /* o TEX0 de cada paleta (a mesma textura, outra CLUT); alocado só quando o tipo tem paletas */
    /* o visual de anime (item 55, E1): a luz em faixas (cel) e o contorno (o casco: a ligação inflada pela normal, na cor
     * sólida do contorno); as normais e o casco só existem depois de pedidos (ps2.cel, ps2.contorno) */
    int cel;
    float contorno; /* a espessura em metros (0 = sem) */
    VECTOR *nrm, *casco;
    u32 (*casco_cor)[4];
    /* (DT-225) o lado das faces da malha: +1 = a normal pela ordem dos vértices, (v1 - v0) x (v2 - v0), aponta para fora (a
     * maioria dos triângulos concorda com a normal suave), -1 = para dentro; e quantos concordaram (o CONTORNOTEST) */
    int casco_lado, casco_concordam, casco_tris;
} AtorTipo;
static AtorTipo s_atipo[ATORES_MAX];
/* item 55, E1: a luz em faixas por objeto (o modelo da Produção IA) e no jogador */
static unsigned char s_cel_modelo[MODELOS_MAX] __attribute__((unused)); /* (lidos só no desenho com a VU1: a VU1 e o recorte do EE) */
static int s_cel_jogador __attribute__((unused));

/* o skin no EE de um ator (o maior tipo). Antes era o mesmo s_apos da água: o Mundo_DefinirAgua o trocava pelo tamanho da
 * água (ou zerava), e um ator maior que ela (os personagens da IA, 13500 vértices) escrevia fora (DT-122) */
static VECTOR *s_askin;
/* N21: o ator no facho da lanterna (um por quadro): o skin dele no EE, para a sombra na parede; alocado na 1ª vez */
static VECTOR *s_lsombra __attribute__((unused)); /* (lidos só no desenho com a VU1: no ps2gl não há sombra) */
static const VECTOR *s_lsombra_cor __attribute__((unused));
static int s_lsombra_n __attribute__((unused));
/* (DT-225) o ator com a luz em faixas ou o contorno que vai pelo recorte do EE: as normais e as cores do skin no EE e o
 * casco; alocados na 1ª vez que um ator assim cruza a borda da tela (o jogo sem o visual de anime não gasta RAM) */
static VECTOR *s_anrm_ee __attribute__((unused)), *s_acor_ee __attribute__((unused)), *s_acasco_ee __attribute__((unused));
static int s_amaior, s_avisual_ee __attribute__((unused)); /* o maior ator e os atores com o visual de anime desenhados pelo EE no último quadro */
static float s_aossos[PERS_MAX_OSSOS][12] __attribute__((aligned(16)));
#ifndef PS2_DESENHO_PS2GL
static Pedaco s_aped[ENT_MAX]; /* a saída com textura de cada ator que foi pelo recorte do EE neste quadro */
static int s_n_aped;
#endif
static int s_atores_vu, s_atores_ee, s_atores_pal;
#ifdef PS2_DESENHO_VU1
static int s_apalk[ENT_MAX]; /* a paleta (item 53f) de cada ator que vai pela VU1 neste quadro */
static VECTOR s_apal[ENT_MAX][VU1_OSSOS][4] ARENA_NIVEL __attribute__((aligned(16)));
static MATRIX s_ascreen[ENT_MAX];
static int s_aqual[ENT_MAX], s_an_pal[ENT_MAX], s_n_avu;
static float s_asonda[ENT_MAX][3], s_jsonda[3]; /* F55: a cor das sondas de luz no peito de cada ator e do jogador */
/* DT-300: 1 = o ator cruza a borda (o "skinNaBorda": "vu1") e vai pela entrada do skin com o recorte da VU1 */
static int s_arec[ENT_MAX];
/* DT-300: os quadros em que o jogador e os atores foram cortados pela entrada do skin com o recorte, e os vértices do
 * último (o main.c anota a 1ª vez de cada um, Mundo_SkinRecorte) */
static int s_skinrec_jog, s_skinrec_at, s_skinrec_jog_v, s_skinrec_at_v;
#endif
#ifndef PS2_DESENHO_PS2GL
static int NivelLod(const Mundo *m, const Pedaco *pd, const float *cam);
#endif
#ifdef PS2_DESENHO_VU1
static void ConferirLotes(void);
#endif

#ifdef PS2_DESENHO_VU1
/* monta a faixa de cada objeto (a chave de um vértice: posição, cor, S/T e normal) e só fica com ela se tiver menos
 * vértices que a lista; cada faixa é conferida (os mesmos triângulos) */
static void MontarFaixas(int nm)
{
    Quadro_Esperar(); /* DT-303: as faixas dos objetos vão por referência na cadeia em voo */
    float *chave = (float *)malloc((size_t)(nm > 0 ? nm : 1) * 11 * sizeof(float));
    int max = nm / 3 * 5 + 8;
    int *idx = (int *)malloc((size_t)max * sizeof(int));
    s_fx_soltos = s_fx_total = 0;
    s_fx_ok = 1;
    for (int k = 0; k < s_n_ped; k++) s_ped[k].fx_n = 0;
    if (!chave || !idx) goto fim;
    for (int i = 0; i < nm; i++) {
        float *c = chave + i * 11;
        for (int e = 0; e < 3; e++) {
            c[e] = s_mpos[i][e];
            c[3 + e] = s_mcor[i][e];
            c[8 + e] = s_mnrm[i][e];
        }
        c[6] = s_mst[i][0];
        c[7] = s_mst[i][1];
    }
    /* 1ª passada: o tamanho de cada faixa (para alocar uma vez); 2ª: copia */
    int total = 0;
    for (int k = 0; k < s_n_ped; k++) {
        Pedaco *pd = &s_ped[k];
        int nf = Faixa_Montar(chave + pd->inicio * 11, 11, pd->verts, idx, max);
        if (nf > 0 && nf < pd->verts) {
            if (!Faixa_Conferir(chave + pd->inicio * 11, 11, pd->verts, idx, nf)) {
                s_fx_ok = 0;
                continue;
            }
            pd->fx_ini = total;
            pd->fx_n = nf;
            total += nf;
        }
    }
    if (total == 0) goto fim;
    s_fpos = (VECTOR *)Reservar(s_fpos, &s_fpos_cap, total, sizeof(VECTOR));
    s_fst = (VECTOR *)Reservar(s_fst, &s_fst_cap, total, sizeof(VECTOR));
    s_fnrm = (VECTOR *)Reservar(s_fnrm, &s_fnrm_cap, total, sizeof(VECTOR));
    s_fcor_i = (u32(*)[4])Reservar(s_fcor_i, &s_fcor_i_cap, total, 16);
    if (!s_fpos || !s_fst || !s_fnrm || !s_fcor_i) {
        for (int k = 0; k < s_n_ped; k++) s_ped[k].fx_n = 0;
        goto fim;
    }
    for (int k = 0; k < s_n_ped; k++) {
        Pedaco *pd = &s_ped[k];
        if (pd->fx_n == 0) continue;
        int nf = Faixa_Montar(chave + pd->inicio * 11, 11, pd->verts, idx, max);
        if (nf != pd->fx_n) { /* não muda (a mesma conta), mas sem arriscar */
            pd->fx_n = 0;
            continue;
        }
        for (int j = 0; j < nf; j++) {
            int v = pd->inicio + idx[j], o = pd->fx_ini + j;
            memcpy(s_fpos[o], s_mpos[v], sizeof(VECTOR));
            memcpy(s_fst[o], s_mst[v], sizeof(VECTOR));
            memcpy(s_fnrm[o], s_mnrm[v], sizeof(VECTOR));
            memcpy(s_fcor_i[o], s_mcor_i[v], 16);
        }
        s_fx_soltos += pd->verts;
        s_fx_total += nf;
    }
fim:
    free(chave);
    free(idx);
}
#endif

static int TriEm(VECTOR *pos, VECTOR *cor, int i, const float *a, const float *b, const float *c, float r, float g, float bl)
{
    const float *v[3] = { a, b, c };
    for (int k = 0; k < 3; k++) {
        pos[i + k][0] = v[k][0];
        pos[i + k][1] = v[k][1];
        pos[i + k][2] = v[k][2];
        pos[i + k][3] = 1.0f;
        float s = 1.0f - 0.12f * (float)k; /* um degradê leve por vértice: mostra o Gouraud */
        cor[i + k][0] = r * s;
        cor[i + k][1] = g * s;
        cor[i + k][2] = bl * s;
        cor[i + k][3] = 1.0f;
    }
    return i + 3;
}

static int Tri(Mundo *m, int i, const float *a, const float *b, const float *c, float r, float g, float bl)
{
    return TriEm(m->pos, m->cor, i, a, b, c, r, g, bl);
}

/* a menor altura do terreno embaixo de uma caixa (os 4 cantos e o meio em X, Z): o que fica em cima dele apoia ali */
static float MenorAltura(float x0, float x1, float z0, float z1)
{
    if (!Terreno_Existe()) return 0.0f;
    float h = Terreno_Altura(0.5f * (x0 + x1), 0.5f * (z0 + z1));
    float c[4] = { Terreno_Altura(x0, z0), Terreno_Altura(x1, z0), Terreno_Altura(x0, z1), Terreno_Altura(x1, z1) };
    for (int k = 0; k < 4; k++)
        if (c[k] < h) h = c[k];
    return h;
}

/* os objetos no mundo (a fila do mundo de teste ou os posicionados, item 49a): as posições, os pedaços (com a textura do
 * modelo, se já subiu), as caixas que bloqueiam o jogador, a octree, as normais da luz, os LODs e as faixas da VU1.
 * Refeito quando os posicionados mudam (no começo do quadro seguinte). 0 = sem memória. */
static void CopiarTextura(Pedaco *pd, const Pedaco *t)
{
    pd->com_textura = t->com_textura;
    pd->tex_gs = t->tex_gs;
    pd->anel = t->anel;
    pd->atex = t->atex;
    pd->tex = t->tex;
    pd->clut = t->clut;
    pd->tex0[0] = t->tex0[0];
    pd->tex0[1] = t->tex0[1];
    memcpy(pd->mip, t->mip, sizeof pd->mip); /* F24 */
    pd->mip_n = t->mip_n;
    pd->recorte = t->recorte; /* HE4 */
    pd->mistura = t->mistura;
}

#if defined(PS2_PACOTE_SALAS) && !defined(PS2_DESENHO_PS2GL)
/* HE2 etapa 2 (22/11): a VRAM das texturas dos objetos no modo sala. Uma região fixa (VRAM_SALA_KB), reservada uma vez
 * no boot; cada textura vai na hora em que o objeto é montado (TexturaDaSala, chamada no MontarObjetos) e a região volta
 * ao zero na troca de sala (Mundo_SalaComecar). O alocador do GS (libgraph) é uma pilha: soltar só as texturas da sala
 * levaria junto o que a engine reservou depois delas, por isso a região própria (como a RW_VRAM_SALA do item 26b). */
#ifndef VRAM_SALA_KB
#define VRAM_SALA_KB 512
#endif
static int s_vsala_ini = -1, s_vsala_uso, s_vsala_pico, s_vsala_falhas, s_vsala_texturas; /* em palavras de 32 bits */
static u32 s_vsala_soma[MODELOS_MAX];
static int s_sala_relatar; /* 1 = a sala nova ainda não foi contada no registro (Mundo_SalaRelatorio) */
static void TexturaDaSala(int k);
#endif

#ifdef PS2_DESENHO_VU1
static void Enviar(const void *dados, int largura, int altura, int psm, int endereco, int largura_buffer);

/* F54: a CLUT da rampa de alfa (o índice é a luz; a cor cinza não conta no 2º passe), na ordem do CSM1 */
static void LuzMapaClut(u32 *pal)
{
    for (int i = 0; i < 256; i++) pal[(i & 0xE7) | ((i & 0x08) << 1) | ((i & 0x10) >> 1)] = 0x00808080u | ((u32)i << 24);
}

/* F54: o atlas e a CLUT na VRAM, reservados uma vez (só no jogo que tem lightmap). 1 = prontos */
static int LuzMapaVram(void)
{
    if (s_lm_tex >= 0) return 1;
    int t = graph_vram_allocate(LM_ATLAS, LM_ATLAS, GS_PSM_8, GRAPH_ALIGN_PAGE);
    int c = t >= 0 ? graph_vram_allocate(16, 16, GS_PSM_32, GRAPH_ALIGN_BLOCK) : -1;
    if (c < 0) return 0;
    static u32 pal[256] __attribute__((aligned(64)));
    LuzMapaClut(pal);
    Enviar(pal, 16, 16, GS_PSM_32, c, 64);
    s_lm_tex = t;
    s_lm_clut = c;
    return 1;
}

/* F54: as prateleiras do atlas da montagem (a RAM só existe enquanto há mapa para subir) */
typedef struct {
    unsigned char *atlas;
    int x, y, alt, verts;
} LuzMapaAtlas;

/* F54: o lightmap do objeto k no atlas e o S/T dos vértices nele. 0 = não cabe (sem VRAM, sem RAM ou o atlas cheio) */
static int LuzMapaPor(LuzMapaAtlas *a, int k, const Ps2OclusaoIa *ao)
{
    int l = ao->lm_lado, n = s_ped[k].verts;
    if (!s_lm_liga || l < 16 || l > LM_ATLAS || (l & (l - 1)) || !ao->lm_tex || !ao->lm_st || n <= 0) return 0;
    if (a->x + l > LM_ATLAS) {
        a->x = 0;
        a->y += a->alt;
        a->alt = 0;
    }
    if (a->y + l > LM_ATLAS || (!a->atlas && !LuzMapaVram())) {
        s_lm_falta++;
        return 0;
    }
    if (!a->atlas) {
        Quadro_Esperar(); /* DT-303: o S/T vai por referência na cadeia em voo */
        s_mlm = (VECTOR *)Reservar(s_mlm, &s_mlm_cap, a->verts, sizeof(VECTOR));
        a->atlas = s_mlm ? (unsigned char *)memalign(64, LM_ATLAS * LM_ATLAS) : 0;
        if (!a->atlas) {
            s_lm_falta++;
            return 0;
        }
        memset(a->atlas, 128, LM_ATLAS * LM_ATLAS);
    }
    for (int r = 0; r < l; r++) memcpy(a->atlas + (a->y + r) * LM_ATLAS + a->x, ao->lm_tex + r * l, (size_t)l);
    VECTOR *st = s_mlm + s_ped[k].inicio;
    const float e = 1.0f / LM_ATLAS;
    for (int v = 0; v < n; v++) {
        st[v][0] = (a->x + ao->lm_st[v * 2] * l) * e;
        st[v][1] = (a->y + ao->lm_st[v * 2 + 1] * l) * e;
        st[v][2] = 0.0f;
        st[v][3] = 1.0f;
    }
    a->x += l;
    if (l > a->alt) a->alt = l;
    s_lm_ped[k] = 1;
    s_lm_n++;
    return 1;
}

/* F54: o prefixo do 2º passe (o atlas em PSMT8 com a CLUT de alfa, DECAL, bilinear, preso nas bordas, Cd * As, sem gravar
 * o Z) e a volta (a do reflexo: o Z, o CLAMP, o TEX1 e o ALPHA de sempre) */
static void PrefixoLuzMapa(qword_t *pre, int tex, int clut, int log2, int tbw, u64 zbuf_mascara)
{
    pre[0].dw[0] = GIF_SET_TAG(5, 0, 0, 0, GIF_FLG_PACKED, 1);
    pre[0].dw[1] = GIF_REG_AD;
    pre[1].dw[0] = GS_SET_TEX0(tex >> 6, tbw, GS_PSM_8, log2, log2, 1, 1, clut >> 6, 0, 0, 0, 1);
    pre[1].dw[1] = GS_REG_TEX0;
    pre[2].dw[0] = GS_SET_TEX1(0, 0, 1, 1, 0, 0, 0);
    pre[2].dw[1] = GS_REG_TEX1;
    pre[3].dw[0] = GS_SET_CLAMP(1, 1, 0, 0, 0, 0);
    pre[3].dw[1] = GS_REG_CLAMP;
    pre[4].dw[0] = GS_SET_ALPHA(1, 2, 0, 2, 0); /* (Cd - 0) * As + 0 */
    pre[4].dw[1] = GS_REG_ALPHA;
    pre[5].dw[0] = zbuf_mascara;
    pre[5].dw[1] = GS_REG_ZBUF;
}

/* F39: a textura de ruído (128 x 128 em 8 bits, o mesmo LCG sempre) e as CASCAS_MAX CLUTs (CSM1): o cinza da casca c
 * (0x50 + 0x30 * c / 7) e o alfa = o índice / 2 (o teste de alfa corta os fios). 1 = prontas */
#define CAS_LADO 128
static int CascasVram(void)
{
    if (s_cas_tex >= 0) return 1;
    int t = graph_vram_allocate(CAS_LADO, CAS_LADO, GS_PSM_8, GRAPH_ALIGN_PAGE);
    if (t < 0) return 0;
    static u32 pal[256] __attribute__((aligned(64)));
    for (int c = 0; c < CASCAS_MAX; c++) {
        int cl = graph_vram_allocate(16, 16, GS_PSM_32, GRAPH_ALIGN_BLOCK);
        if (cl < 0) return 0;
        u32 g = 0x50u + 0x30u * (u32)c / (CASCAS_MAX - 1);
        for (int i = 0; i < 256; i++) pal[(i & 0xE7) | ((i & 0x08) << 1) | ((i & 0x10) >> 1)] = g | (g << 8) | (g << 16) | ((u32)(i >> 1) << 24);
        Enviar(pal, 16, 16, GS_PSM_32, cl, 64);
        s_cas_clut[c] = cl;
    }
    unsigned char *r = (unsigned char *)memalign(64, CAS_LADO * CAS_LADO);
    if (!r) return 0;
    u32 s = 0x2545F491u;
    for (int i = 0; i < CAS_LADO * CAS_LADO; i++) {
        s = s * 1664525u + 1013904223u;
        r[i] = (unsigned char)(s >> 24);
    }
    Enviar(r, CAS_LADO, CAS_LADO, GS_PSM_8, t, CAS_LADO);
    free(r);
    s_cas_tex = t;
    return 1;
}

/* F39: as cascas dos pedaços da montagem (depois das normais): a casca c (1..n) = a posição + a normal * alt * c / n; o S/T
 * plano pelo eixo maior da normal (2 repetições por metro). Os pedaços sem cascas ficam com o início -1 */
static void CascasMontar(void)
{
    int np = 0, ns = 0;
    for (int k = 0; k < s_n_ped; k++) {
        int c = s_ped[k].colocado;
        s_casca_pini[k] = s_casca_sini[k] = -1;
        if (c < 0 || s_cas[c].n <= 0) continue;
        np += s_ped[k].verts * s_cas[c].n;
        ns += s_ped[k].verts;
    }
    if (ns == 0 || !CascasVram()) return;
    s_cpos = (VECTOR *)Reservar(s_cpos, &s_cpos_cap, np, sizeof(VECTOR));
    s_cst = (VECTOR *)Reservar(s_cst, &s_cst_cap, ns, sizeof(VECTOR));
    if (!s_cpos || !s_cst) return;
    np = ns = 0;
    for (int k = 0; k < s_n_ped; k++) {
        int c = s_ped[k].colocado, n = s_ped[k].verts;
        if (c < 0 || s_cas[c].n <= 0) continue;
        const VECTOR *p = s_mpos + s_ped[k].inicio, *nr = s_mnrm + s_ped[k].inicio;
        s_casca_pini[k] = np;
        s_casca_sini[k] = ns;
        for (int v = 0; v < n; v++) {
            float ax = fabsf(nr[v][0]), ay = fabsf(nr[v][1]), az = fabsf(nr[v][2]);
            float u = ay >= ax && ay >= az ? p[v][0] : (ax >= az ? p[v][2] : p[v][0]);
            float w = ay >= ax && ay >= az ? p[v][2] : p[v][1];
            s_cst[ns + v][0] = u * 2.0f;
            s_cst[ns + v][1] = w * 2.0f;
            s_cst[ns + v][2] = 0.0f;
            s_cst[ns + v][3] = 1.0f;
        }
        for (int i = 1; i <= s_cas[c].n; i++) {
            float d = s_cas[c].alt * (float)i / (float)s_cas[c].n;
            for (int v = 0; v < n; v++) {
                for (int e = 0; e < 3; e++) s_cpos[np + v][e] = p[v][e] + nr[v][e] * d;
                s_cpos[np + v][3] = 1.0f;
            }
            np += n;
        }
        ns += n;
    }
}

/* F39: o prefixo da casca i de n (a textura de ruído com a CLUT da casca, MODULATE com o alfa, e o teste "alfa maior que"
 * subindo por casca, com o Z de sempre) */
static void PrefixoCasca(qword_t *pre, int i, int n)
{
    int c = n > 1 ? (i - 1) * (CASCAS_MAX - 1) / (n - 1) : CASCAS_MAX - 1;
    pre[0].dw[0] = GIF_SET_TAG(2, 0, 0, 0, GIF_FLG_PACKED, 1);
    pre[0].dw[1] = GIF_REG_AD;
    pre[1].dw[0] = GS_SET_TEX0(s_cas_tex >> 6, CAS_LADO / 64, GS_PSM_8, 7, 7, 1, 0, s_cas_clut[c] >> 6, 0, 0, 0, 1);
    pre[1].dw[1] = GS_REG_TEX0;
    pre[2].dw[0] = GS_SET_TEST(1, 6, (u32)(i * 128 / (n + 1)), 0, 0, 0, 1, 2);
    pre[2].dw[1] = GS_REG_TEST_1;
}

/* F39: as cascas do pedaço logo depois dele (o vento empurra as de fora: a casca i anda vento * (i/n)^2 * seno em X e
 * metade em Z, pela linha 3 da matriz) */
static void DesenharCascas(Mundo *m, const Pedaco *pd, int vp, MATRIX local_screen)
{
    int k = (int)(pd - s_ped), c = pd->colocado;
    if (k < 0 || k >= MODELOS_MAX || s_casca_pini[k] < 0 || c < 0 || !s_cpos || !s_cst) return;
    const Casca *ca = &s_cas[c];
    static qword_t pre[CASCAS_MAX][3] __attribute__((aligned(16)));
    float t = (float)s_aquadros * (1.0f / 60.0f), fase = (float)c * 1.7f;
    const u32(*cor)[4] = (const u32(*)[4])(s_mcor_i + pd->inicio);
    for (int i = 1; i <= ca->n; i++) {
        float f = (float)i / (float)ca->n, d = ca->vento * f * f * sinf(t * 2.0f + fase) * 0.05f;
        MATRIX ms __attribute__((aligned(16)));
        memcpy(ms, local_screen, sizeof(MATRIX));
        for (int e = 0; e < 4; e++) ms[12 + e] += d * local_screen[e] + 0.5f * d * local_screen[8 + e];
        PrefixoCasca(pre[i - 1], i, ca->n);
        const VECTOR *p = s_cpos + s_casca_pini[k] + (i - 1) * pd->verts;
        if (vp == 2)
            Vu1_ObjetoRecorte(ms, p, cor, s_cst + s_casca_sini[k], s_mnrm + pd->inicio, pd->verts, pre[i - 1], 3, Vu1_SinalPerto(m->view_screen), 0.99f);
        else
            Vu1_ObjetoLuz(ms, p, cor, s_cst + s_casca_sini[k], s_mnrm + pd->inicio, pd->verts, pre[i - 1], 3);
    }
    static qword_t volta[2] __attribute__((aligned(16)));
    volta[0].dw[0] = GIF_SET_TAG(1, 1, 0, 0, GIF_FLG_PACKED, 1);
    volta[0].dw[1] = GIF_REG_AD;
    volta[1].dw[0] = GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 2); /* (o de sempre: sem teste de alfa, Z maior ou igual) */
    volta[1].dw[1] = GS_REG_TEST_1;
    Vu1_Direto(volta, 2);
}
#endif

static int MontarObjetos(Mundo *m)
{
    /* DT-303: os vértices, as cores e as normais dos objetos vão por referência na cadeia em voo: ela termina antes */
    Quadro_Esperar();
    m->n = s_posicionado ? 0 : s_n_base;
    m->n_caixas = 0;
    if (!s_posicionado) { /* o cubo bloqueia o jogador */
        m->caixas[0] = (Caixa){ { -1.0f, s_cubo_base, -1.0f }, { 1.0f, s_cubo_base + 2.0f, 1.0f }, JOG_RAMPA_NADA };
        m->n_caixas = 1;
    }
    int nm = 0;
    s_n_ped = 0;
    s_obj_faltou = 0;
    s_ao_objetos = s_ao_com = s_ao_vertices = 0;
    s_ao_assin = 0;
    {
        const char *sa = Sala_Atual();
        snprintf(s_ao_sala, sizeof s_ao_sala, "%s", sa ? sa : "");
    }
    int total = s_posicionado ? MUNDO_COLOCADOS : (g_ModelosCount < MODELOS_MAX ? g_ModelosCount : MODELOS_MAX);
#ifdef PS2_PACOTE_SALAS
    if (!s_posicionado && Pacote_ModoSala()) total = 0; /* no modo sala os objetos ficam no disco: o mundo de teste vai sem a fila */
#endif
    for (int i = 0; i < total && s_n_ped < MODELOS_MAX; i++) {
        int k = i, colide = 1, reflexo = 0;
        float x, y, z, yaw = 0.0f, esc = 1.0f;
        if (s_posicionado) {
            const Colocado *c = &s_col[i];
            if (!c->usado || c->escondido) continue;
            k = c->modelo;
            x = c->x;
            y = c->y;
            z = c->z;
            yaw = c->yaw;
            esc = c->escala;
            colide = c->colide;
            reflexo = c->reflexo;
        }
        const Ps2ModeloIa *mo = &g_Modelos[k];
        if (nm + mo->verts > MODELOS_MAX_VERTS) {
            if (!s_posicionado) break;
            s_obj_faltou++; /* posicionado que não coube nos vértices: fica de fora (Mundo_ObjetosFaltaram) */
            continue;
        }
        if (!s_posicionado) {
            /* a fila do mundo de teste (x de -3 a 3 m, z = 2,5 m); em cima do terreno, apoia na menor altura embaixo */
            x = g_ModelosCount == 1 ? 0.0f : -3.0f + 6.0f * (float)k / (float)(g_ModelosCount - 1);
            z = 2.5f;
            y = 0.0f;
            if (Terreno_Existe() && mo->verts > 0) {
                float x0 = 1e9f, x1 = -1e9f, z0 = 1e9f, z1 = -1e9f;
                for (int v = 0; v < mo->verts; v++) {
                    if (mo->pos[v * 3] < x0) x0 = mo->pos[v * 3];
                    if (mo->pos[v * 3] > x1) x1 = mo->pos[v * 3];
                    if (mo->pos[v * 3 + 2] < z0) z0 = mo->pos[v * 3 + 2];
                    if (mo->pos[v * 3 + 2] > z1) z1 = mo->pos[v * 3 + 2];
                }
                y = MenorAltura(x0 + x, x1 + x, z0 + z, z1 + z);
            }
        }
        /* o giro em volta de Y (0 = olhando para +Z, como o jogador e as entidades), a escala e a posição */
        float cy = cosf(yaw), sy = sinf(yaw);
        for (int v = 0; v < mo->verts; v++) {
            float px = mo->pos[v * 3] * esc, py = mo->pos[v * 3 + 1] * esc, pz = mo->pos[v * 3 + 2] * esc;
            s_mpos[nm + v][0] = px * cy + pz * sy + x;
            s_mpos[nm + v][1] = py + y;
            s_mpos[nm + v][2] = -px * sy + pz * cy + z;
            s_mpos[nm + v][3] = 1.0f;
            s_mcor[nm + v][0] = mo->cor[v * 3];
            s_mcor[nm + v][1] = mo->cor[v * 3 + 1];
            s_mcor[nm + v][2] = mo->cor[v * 3 + 2];
            s_mcor[nm + v][3] = 1.0f;
            s_mst[nm + v][0] = mo->st ? mo->st[v * 2] : 0.0f;
            s_mst[nm + v][1] = mo->st ? mo->st[v * 2 + 1] : 0.0f;
            s_mst[nm + v][2] = 0.0f;
            s_mst[nm + v][3] = 1.0f;
        }
        const Ps2OclusaoIa *ao = 0;
        if (s_posicionado) {
            /* a oclusão de ambiente e o rebote de cor (item 52a), calculados no PC para este objeto neste lugar desta sala */
            ao = &g_OclusoesIaCount ? Mundo_OclusaoAchar(g_OclusoesIa, g_OclusoesIaCount, s_ao_sala, mo->nome, mo->verts, x, y, z, yaw, esc) : 0;
            s_ao_objetos++;
            if (ao) {
                s_ao_com++;
                s_ao_assin += (unsigned int)(ao - g_OclusoesIa + 1) * 2654435761u; /* a assinatura da versão (DT-200, o terreno) */
                s_ao_vertices += Mundo_OclusaoAplicar(s_mcor + nm, mo->verts, ao->corridas, ao->bytes);
            }
        }
        s_ped_ao[s_n_ped] = ao;
        Pedaco *pd = &s_ped[s_n_ped];
        memset(pd, 0, sizeof *pd);
        /* a mesma conta de cima numa matriz (linha x matriz: saída = x*L0 + y*L1 + z*L2 + L3), para os lotes prontos */
        const float mm[16] = { cy * esc, 0, -sy * esc, 0, 0, esc, 0, 0, sy * esc, 0, cy * esc, 0, x, y, z, 1 };
        memcpy(pd->mundo, mm, sizeof mm);
        pd->inicio = nm;
        pd->verts = mo->verts;
        pd->modelo = k;
        pd->colocado = s_posicionado ? i : -1;
        pd->reflexo = reflexo;
#if defined(PS2_PACOTE_SALAS) && !defined(PS2_DESENHO_PS2GL)
        if (s_mtex_prontas) TexturaDaSala(k); /* (no modo sala a textura sobe aqui, na primeira vez que o objeto é montado) */
#endif
        if (s_mtex_prontas) CopiarTextura(pd, &s_mtex[k]);
        for (int e = 0; e < 3; e++) pd->min[e] = pd->max[e] = mo->verts > 0 ? s_mpos[nm][e] : 0.0f;
        for (int v = 1; v < mo->verts; v++) {
            for (int e = 0; e < 3; e++) {
                if (s_mpos[nm + v][e] < pd->min[e]) pd->min[e] = s_mpos[nm + v][e];
                if (s_mpos[nm + v][e] > pd->max[e]) pd->max[e] = s_mpos[nm + v][e];
            }
        }
        /* a caixa que envolve o objeto bloqueia o jogador (o posicionado sem colisão não: um tapete, uma luminária no teto) */
        pd->caixa = -1;
        const Ps2ColisaoIa *col = colide && mo->verts > 0 ? ColisaoDe(mo->nome) : 0;
        if (col) {
            /* as caixas do modelo (DT-112: as paredes da planta), na escala, giradas (a caixa que envolve os 4 cantos) e no
             * lugar; a luz assada não pula nenhuma (o ponto já sai da superfície) */
            for (int b = 0; b < col->n && m->n_caixas < JOG_CAIXAS_MAX; b++) {
                const float *q = col->caixas + b * 6;
                Caixa *c = &m->caixas[m->n_caixas++];
                c->rampa = col->rampas ? RampaGirada(col->rampas[b], cy, sy) : JOG_RAMPA_NADA;
                for (int t = 0; t < 4; t++) {
                    float px = q[(t & 1) ? 3 : 0] * esc, pz = q[(t & 2) ? 5 : 2] * esc;
                    float wx = px * cy + pz * sy + x, wz = -px * sy + pz * cy + z;
                    if (t == 0 || wx < c->min[0]) c->min[0] = wx;
                    if (t == 0 || wx > c->max[0]) c->max[0] = wx;
                    if (t == 0 || wz < c->min[2]) c->min[2] = wz;
                    if (t == 0 || wz > c->max[2]) c->max[2] = wz;
                }
                c->min[1] = (q[1] < q[4] ? q[1] : q[4]) * esc + y;
                c->max[1] = (q[1] < q[4] ? q[4] : q[1]) * esc + y;
            }
        } else if (mo->verts > 0 && colide && m->n_caixas < JOG_CAIXAS_MAX) {
            pd->caixa = m->n_caixas;
            Caixa *c = &m->caixas[m->n_caixas++];
            c->rampa = JOG_RAMPA_NADA;
            for (int e = 0; e < 3; e++) {
                c->min[e] = pd->min[e];
                c->max[e] = pd->max[e];
            }
        }
        s_n_ped++;
        nm += mo->verts;
    }
    m->n_modelos = nm;
    if (s_posicionado) OclusaoTerreno(m); /* as cores do terreno desta versão da sala (DT-200): só quando a versão muda */
    for (int k = 0; k < s_n_par && m->n_caixas < JOG_CAIXAS_MAX; k++) m->caixas[m->n_caixas++] = s_par[k]; /* as paredes (DT-112) */
    Octree_Montar(&s_oct, m->caixas, m->n_caixas);
    /* as normais da luz de cada objeto (suaves, quinas de mais de 60 graus vivas) e as cores iluminadas */
    s_mnrm = (VECTOR *)Reservar(s_mnrm, &s_mnrm_cap, nm, sizeof(VECTOR));
    s_mcor_luz = (VECTOR *)Reservar(s_mcor_luz, &s_mcor_luz_cap, nm, sizeof(VECTOR));
    if (!s_mnrm || !s_mcor_luz) return 0;
#ifdef PS2_DESENHO_VU1
    /* RV19: a cor em float com a luz viva, só quando o jogo pediu alguma (sem memória: o setor fica só com a luz assada) */
    s_lv_sem = 0;
    if (LuzViva_Pedidas() > 0) {
        s_lv_cor = (VECTOR *)Reservar(s_lv_cor, &s_lv_cor_cap, nm, sizeof(VECTOR));
        if (!s_lv_cor) s_lv_sem = 1;
    }
#endif
    for (int k = 0; k < s_n_ped; k++) NormaisPedaco(&s_ped[k], s_mnrm + s_ped[k].inicio, (const float *)(s_mpos + s_ped[k].inicio), s_ped[k].verts);
    s_luz_versao = 0; /* a luz refaz as cores dos objetos novos */
    s_luz_geracao++;
    /* a luz pré-calculada (item 49c): as lâmpadas da sala pintadas na cor dos vértices, antes das cores inteiras da VU1,
     * dos LODs e das faixas (que copiam dela) */
    s_luz_assada_versao = LuzAssada_Versao();
    s_prt_versao = Vkt_PrtVersao();
    s_blinn_versao = BlinnBump_Versao();
    s_obj_sombra = 0;
    LuzAssada_Sondas(m->caixas, m->n_caixas); /* F55: a grade de sondas das mesmas lâmpadas, com a sombra das caixas */
    /* MJ6: a cor que o PC já assou (Ps2OclusaoIa.luz) vai copiada quando a chave das lâmpadas, das caixas e dos objetos
     * achados é a mesma da conta do PC (um objeto que falta na tabela ou mudou de lugar muda a chave: tudo pintado aqui) */
    unsigned int chave = LuzAssada_Quantas() > 0 && s_ao_com == s_ao_objetos ? LuzAssada_Chave(s_par, s_n_par, m->n_caixas) + s_ao_assin : 0;
    s_luz_pc = 0;
    u32 t_luz = cpu_ticks();
    s_lm_n = s_lm_falta = 0;
    memset(s_lm_ped, 0, sizeof s_lm_ped);
#ifdef PS2_DESENHO_VU1
    LuzMapaAtlas lma = { 0, 0, 0, 0, nm };
#endif
    for (int k = 0; k < s_n_ped; k++) {
        const Ps2OclusaoIa *ao = s_ped_ao[k];
        int usou_pc = 0;
        if (chave && ao && ao->luz && ao->luz_chave == chave) {
            /* F54: a cor do PC com o lightmap não tem as lâmpadas: só vai copiada com o mapa no atlas (senão pinta aqui) */
            int usa = ao->lm_lado <= 0;
#ifdef PS2_DESENHO_VU1
            if (!usa) usa = LuzMapaPor(&lma, k, ao);
#endif
            if (usa) {
                VECTOR *c = s_mcor + s_ped[k].inicio;
                for (int v = 0; v < s_ped[k].verts; v++)
                    for (int e = 0; e < 3; e++) c[v][e] = (float)ao->luz[v * 3 + e] * (1.0f / 128.0f);
                s_luz_pc++;
                usou_pc = 1;
            }
        }
        if (!usou_pc) {
            s_obj_sombra += LuzAssada_Pintar(s_mcor + s_ped[k].inicio, (const VECTOR *)(s_mpos + s_ped[k].inicio), (const VECTOR *)(s_mnrm + s_ped[k].inicio),
                                             s_ped[k].verts, m->caixas, m->n_caixas, s_ped[k].caixa);
        }
        if (Vkt_PrtQuantas() > 0 && !(s_ped[k].colocado >= 0 && s_col[s_ped[k].colocado].sem_gi))
            Vkt_PrtAplicarMalha((float (*)[4])(s_mcor + s_ped[k].inicio),
                                (const float (*)[4])(s_mpos + s_ped[k].inicio),
                                (const float (*)[4])(s_mnrm + s_ped[k].inicio),
                                s_ped[k].verts);
        if (s_ped[k].colocado >= 0 && s_col[s_ped[k].colocado].blinn_ativo) {
            const Colocado *co = &s_col[s_ped[k].colocado];
            VktBlinnMaterial bm;
            bm.forca = co->blinn_forca;
            bm.brilho = co->blinn_brilho;
            bm.bump = co->blinn_bump;
            bm.fresnel = co->blinn_fresnel;
            bm.cor[0] = co->blinn_cor[0];
            bm.cor[1] = co->blinn_cor[1];
            bm.cor[2] = co->blinn_cor[2];
            bm.escala_uv = 1.0f;
            const uint8_t *nm_rgb = NULL;
            int nm_w = 0, nm_h = 0;
            const char *nm_fonte = "procedural";
            int origem_nm = BlinnBump_OrigemAtual();
            if (bm.bump > 0.0f && s_ped[k].modelo >= 0 && s_ped[k].modelo < g_ModelosCount) {
                const Ps2ModeloIa *mo_nm = &g_Modelos[s_ped[k].modelo];
                if (origem_nm == BLINN_ORIGEM_AUTO || origem_nm == BLINN_ORIGEM_PC)
                    nm_rgb = BlinnBump_BuscarNormal(mo_nm->nome, &nm_w, &nm_h, &nm_fonte);
                if (!nm_rgb && (origem_nm == BLINN_ORIGEM_AUTO || origem_nm == BLINN_ORIGEM_TEXTURA) &&
                    mo_nm->tex && mo_nm->clut && mo_nm->tex_lado >= 4) {
                    nm_rgb = BlinnBump_DerivarDePaleta(mo_nm->nome, mo_nm->tex, mo_nm->clut,
                                                       mo_nm->tex_lado, mo_nm->tex_bits, 2.2f, &nm_w, &nm_h);
                }
            }
            BlinnBump_AplicarMalha((float (*)[4])(s_mcor + s_ped[k].inicio),
                                   (const float (*)[4])(s_mpos + s_ped[k].inicio),
                                   (const float (*)[4])(s_mnrm + s_ped[k].inicio),
                                   (const float (*)[4])(s_mst + s_ped[k].inicio),
                                   s_ped[k].verts, &bm, nm_rgb, nm_w, nm_h);
        }
    }
#ifdef PS2_DESENHO_VU1
    if (lma.atlas) {
        Enviar(lma.atlas, LM_ATLAS, LM_ATLAS, GS_PSM_8, s_lm_tex, LM_ATLAS);
        free(lma.atlas);
    }
#endif
    s_luz_ticks = cpu_ticks() - t_luz;
    if (s_luz_pc > 0 && strcmp(s_ao_sala, s_luzpc_avisada) != 0) s_luzpc_pend = 1;
#ifdef PS2_DESENHO_VU1
    CoresInteiras(s_mcor_i, s_mcor, nm); /* (os LODs e as faixas copiam a cor inteira) */
    memset(s_lv_ped, 0, sizeof s_lv_ped); /* RV19: tudo montado de novo; a luz viva pinta no próximo quadro */
    s_lv_versao = -1;
    s_lv_prox = s_lv_pend = 0;
    CascasMontar(); /* F39 */
#endif
#ifndef PS2_DESENHO_PS2GL
    MontarLods(nm, s_n_ped);
#endif
#ifdef PS2_DESENHO_VU1
    MontarFaixas(nm);
    if (s_mtex_prontas) ConferirLotes();
#endif
    s_obj_sujo = 0;
    Mundo_SincronizarSomCaixas();
    return 1;
}

int Mundo_LuzPcNova(const Mundo *m, char *msg, int max)
{
    if (!s_luzpc_pend) return 0;
    s_luzpc_pend = 0;
    snprintf(s_luzpc_avisada, sizeof s_luzpc_avisada, "%s", s_ao_sala);
    int objetos = 0, verts = 0, iguais = 0, pior = 0;
    u32 t_pintar = 0;
    for (int k = 0; k < s_n_ped; k++) {
        const Ps2OclusaoIa *ao = s_ped_ao[k];
        const Ps2ModeloIa *mo = &g_Modelos[s_ped[k].modelo];
        if (!ao || !ao->luz || ao->luz_chave == 0 || mo->verts != s_ped[k].verts || ao->lm_lado > 0) continue; /* (F54: com o mapa, a cor não tem as lâmpadas) */
        VECTOR *c = (VECTOR *)memalign(16, (size_t)mo->verts * sizeof(VECTOR));
        if (!c) break;
        for (int v = 0; v < mo->verts; v++) {
            for (int e = 0; e < 3; e++) c[v][e] = mo->cor[v * 3 + e];
            c[v][3] = 1.0f;
        }
        Mundo_OclusaoAplicar(c, mo->verts, ao->corridas, ao->bytes);
        u32 t0 = cpu_ticks();
        LuzAssada_Pintar(c, (const VECTOR *)(s_mpos + s_ped[k].inicio), (const VECTOR *)(s_mnrm + s_ped[k].inicio), mo->verts, m->caixas, m->n_caixas,
                         s_ped[k].caixa);
        t_pintar += cpu_ticks() - t0;
        for (int v = 0; v < mo->verts; v++) {
            int d = 0;
            for (int e = 0; e < 3; e++) {
                int a = (int)(c[v][e] * 128.0f), b = ao->luz[v * 3 + e];
                if (a > 255) a = 255;
                if (abs(a - b) > d) d = abs(a - b);
            }
            iguais += d <= 1;
            if (d > pior) pior = d;
        }
        verts += mo->verts;
        objetos++;
        free(c);
    }
    snprintf(msg, (size_t)max, "sala=%s objetos=%d do_pc=%d vertices=%d iguais=%d pior=%d pintar_us=%u montagem_us=%u lightmap=%d fora_do_atlas=%d", s_ao_sala,
             objetos, s_luz_pc, verts, iguais, pior, t_pintar / 295u, s_luz_ticks / 295u, s_lm_n, s_lm_falta);
    /* F54: os objetos com o lightmap não entram na comparação (a cor deles não tem as lâmpadas); nenhum pode ficar de fora */
    return (objetos > 0 || s_lm_n > 0) && iguais * 100 >= verts * 99 && s_lm_falta == 0 ? 1 : 2;
}

/* F62: a fita do fantasma do jogo (1024 chaves de 8 em 8 quadros: ~136 s) e o modo: 0 parado, 1 gravando o jogador, 2
 * tocando (o boneco do fantasma desenhado no lugar da fita) */
#define FANT_CHAVES 1024
static FantasmaChave s_fant_k[FANT_CHAVES];
static FantasmaFita s_fant_f;
static int s_fant_modo, s_fant_desenhos;
static unsigned s_fant_q;
static float s_fant_p[3], s_fant_giro;

int Mundo_Fantasma(int modo)
{
    if (modo == 1) Fantasma_Limpar(&s_fant_f, s_fant_k, FANT_CHAVES);
    if (modo >= 0 && modo <= 2) {
        s_fant_modo = modo;
        s_fant_q = 0;
        if (modo == 2) s_fant_desenhos = 0;
    }
    return modo == 3 ? s_fant_desenhos : (int)s_fant_f.n;
}

int Mundo_FantasmaTv(const float *pos)
{
    if (!pos) s_tv_n = 0;
    else if (s_tv_n < TV_CAMS) {
        for (int e = 0; e < 3; e++) s_tv[s_tv_n][e] = pos[e];
        s_tv_n++;
    }
    return s_tv_n;
}

/* F63: tocando a fita com câmeras de TV: a mais perto do fantasma (no peito, 1 m acima dos pés), olhando para ele, e o
 * campo de visão pela distância (a escala de X e Y da projeção: a metade da altura da tela em tan(fov / 2)). 1 = vale */
static int __attribute__((unused)) TvCamera(Mundo *m, const MATRIX inteira, const framebuffer_t *frame, float *pos, float *rot)
{
    if (s_fant_modo != 2 || s_tv_n <= 0 || !s_fant_f.n) return 0;
    const float alvo[3] = { s_fant_p[0], s_fant_p[1] + 1.0f, s_fant_p[2] };
    float d = 0.0f;
    int c = Fantasma_TvEscolher((const float(*)[3])s_tv, s_tv_n, alvo, &d);
    if (c < 0) return 0;
    for (int e = 0; e < 3; e++) pos[e] = s_tv[c][e];
    rot[2] = 0.0f;
    Camera_Olhar(s_tv[c], alvo, &rot[0], &rot[1]);
    float t = tanf(Fantasma_TvFov(d) * (3.14159265f / 360.0f)), ay = fabsf(inteira[5]);
    float k = t > 0.0f && ay > 0.0f ? (float)(frame->height / 2) / (2048.0f * t * ay) : 1.0f;
    for (int i = 0; i < 4; i++) {
        m->view_screen[i * 4] = inteira[i * 4] * k;
        m->view_screen[i * 4 + 1] = inteira[i * 4 + 1] * k;
    }
    return 1;
}

/* a gravação do jogador e a posição do fantasma neste quadro; 1 = o fantasma desenha */
static int __attribute__((unused)) FantasmaQuadro(const Mundo *m)
{
    if (s_fant_modo == 1) {
        Fantasma_Gravar(&s_fant_f, s_fant_q++, m->jog.x, m->jog.y, m->jog.z, m->pers.yaw);
        return 0;
    }
    if (s_fant_modo != 2 || !s_fant_f.n) return 0;
    Fantasma_Posicao(&s_fant_f, s_fant_q++, &s_fant_p[0], &s_fant_p[1], &s_fant_p[2], &s_fant_giro);
    return 1;
}

int Mundo_Cascas(int objeto, int n, float alt, float vento)
{
    if (objeto < 0 || objeto >= MUNDO_COLOCADOS || !s_col[objeto].usado) return 0;
    s_cas[objeto].n = n < 0 ? 0 : (n > CASCAS_MAX ? CASCAS_MAX : n);
    s_cas[objeto].alt = alt < 0.0f ? 0.0f : (alt > 1.0f ? 1.0f : alt);
    s_cas[objeto].vento = vento < 0.0f ? 0.0f : (vento > 1.0f ? 1.0f : vento);
    s_obj_sujo = 1;
    return 1;
}

int Mundo_TelaDividida(int ligar, const float *pos, const float *alvo)
{
    if (ligar < 0) return s_div_ult;
#ifdef PS2_DESENHO_VU1
    s_div = ligar ? 1 : 0;
    for (int e = 0; e < 3 && pos && alvo; e++) {
        s_div_pos[e] = pos[e];
        s_div_alvo[e] = alvo[e];
    }
    return 1;
#else
    (void)pos;
    (void)alvo;
    s_div = 0;
    return ligar ? 0 : 1;
#endif
}

int Mundo_LuzMapa(int ligar)
{
    s_lm_liga = ligar ? 1 : 0;
    s_obj_sujo = 1; /* a montagem refaz a luz: com o mapa ou na cor dos vértices */
    return s_lm_n;
}

/* os dados de cada tipo de ator (item 49f), feitos uma vez: a ligação, as cores, o S/T e o skin da VU1 */
static int PrepararAtores(void)
{
    Quadro_Esperar(); /* DT-303: os dados dos atores vão por referência na cadeia em voo */
    int maior = 0;
    for (int t = 0; t < g_AtoresIaCount && t < ATORES_MAX; t++) {
        AtorTipo *a = &s_atipo[t];
        a->pronto = 0;
        if (!Ator_Valido(t)) continue;
        const PersIa *p = g_AtoresIa[t].p;
        a->bind = Vetores(a->bind, p->verts);
        a->cor = Vetores(a->cor, p->verts);
        a->st = Vetores(a->st, p->verts);
        free(a->cor_i);
        free(a->skin);
        a->cor_i = (u32(*)[4])memalign(16, (size_t)p->verts * 16);
        a->skin = (u32(*)[4])memalign(16, (size_t)p->verts * 16);
        if (!a->bind || !a->cor || !a->st || !a->cor_i || !a->skin) return 0;
        for (int i = 0; i < p->verts; i++) {
            for (int e = 0; e < 3; e++) {
                a->bind[i][e] = p->pos[i * 3 + e];
                a->cor[i][e] = p->cor[i * 3 + e];
            }
            a->bind[i][3] = a->cor[i][3] = 1.0f;
            a->st[i][0] = p->tex_lado > 0 && p->st ? p->st[i * 2] : 0.0f;
            a->st[i][1] = p->tex_lado > 0 && p->st ? p->st[i * 2 + 1] : 0.0f;
            a->st[i][2] = 0.0f;
            a->st[i][3] = 1.0f;
        }
#ifdef PS2_DESENHO_VU1
        CoresInteiras(a->cor_i, a->cor, p->verts);
        Ator_DadosSkin(t, a->skin, VU1_PALETA);
        free(a->skin2);
        a->skin2 = 0;
        if (Ator_Ossos4(t)) {
            a->skin2 = (u32(*)[4])memalign(16, (size_t)p->verts * 16);
            if (!a->nrm && (a->nrm = Vetores(0, p->verts)) != 0) Luz_Normais(a->nrm, p->pos, 3, p->verts, 1);
            if (!a->skin2 || !a->nrm) return 0;
            Ator_DadosSkin2(t, a->skin2, VU1_PALETA);
        }
#endif
        if (p->verts > maior) maior = p->verts;
        a->pronto = 1;
    }
    s_askin = Vetores(s_askin, maior);
    s_amaior = maior;
    return s_askin != 0;
}

int Mundo_Iniciar(Mundo *m, float aspecto)
{
    Quadro_Esperar(); /* DT-303: tudo o que a cadeia em voo lê é refeito aqui */
    memset(m, 0, sizeof *m);
    Som_Oclusor(Mundo_Linha); /* o som atrás da parede (item 52b): os raios vão contra as caixas do mundo */
    Som_OclusorGradual(Mundo_LinhaSom); /* oclusão gradual ponderada multi-parede (abafa_som + octree) */
    int i = 0;
    /* com terreno (terreno_ia.c), ele fica no lugar do chão de xadrez */
    m->n_terr = Terreno_Montar(m->tpos, m->tcor);
    {
        int n_set = 0; /* GP3: o detalhe do chão segue o terreno novo (o cache se esvazia) */
        const TerrSetor *set = Terreno_Setores(&n_set);
        Detalhe_Chao(m->n_terr > 0 ? Terreno_Altura : 0, set, n_set);
    }
    /* chão: quadrados de 1 m em xadrez, em y = 0 (Y para cima no mundo do PS2 deste modelo) */
    for (int zq = 0; zq < MUNDO_LADO && m->n_terr == 0; zq++) {
        for (int xq = 0; xq < MUNDO_LADO; xq++) {
            float x0 = (float)(xq - MUNDO_LADO / 2), z0 = (float)(zq - MUNDO_LADO / 2), x1 = x0 + 1.0f, z1 = z0 + 1.0f;
            float a[3] = { x0, 0, z0 }, b[3] = { x1, 0, z0 }, c[3] = { x1, 0, z1 }, d[3] = { x0, 0, z1 };
            float t = ((xq + zq) & 1) ? 0.35f : 0.55f;
            i = Tri(m, i, a, b, c, t, t, t * 1.1f);
            i = Tri(m, i, a, c, d, t, t, t * 1.1f);
        }
    }
    m->n_chao = i;
    /* cubo de 2 m apoiado no chão (as cores por face) */
    static const float f[6][4][3] = {
        { { -1, 0, 1 }, { 1, 0, 1 }, { 1, 2, 1 }, { -1, 2, 1 } },     { { 1, 0, -1 }, { -1, 0, -1 }, { -1, 2, -1 }, { 1, 2, -1 } },
        { { -1, 0, -1 }, { -1, 0, 1 }, { -1, 2, 1 }, { -1, 2, -1 } }, { { 1, 0, 1 }, { 1, 0, -1 }, { 1, 2, -1 }, { 1, 2, 1 } },
        { { -1, 2, 1 }, { 1, 2, 1 }, { 1, 2, -1 }, { -1, 2, -1 } },   { { -1, 0, -1 }, { 1, 0, -1 }, { 1, 0, 1 }, { -1, 0, 1 } },
    };
    static const float cf[6][3] = { { 0.9f, 0.2f, 0.2f }, { 0.2f, 0.8f, 0.3f }, { 0.2f, 0.4f, 0.9f },
                                    { 0.9f, 0.8f, 0.2f }, { 0.8f, 0.3f, 0.8f }, { 0.3f, 0.8f, 0.8f } };
    /* em cima do terreno, o cubo apoia na menor altura embaixo dele */
    float base = MenorAltura(-1.0f, 1.0f, -1.0f, 1.0f);
    for (int s = 0; s < 6; s++) {
        float q[4][3];
        for (int k = 0; k < 4; k++) {
            q[k][0] = f[s][k][0];
            q[k][1] = f[s][k][1] + base;
            q[k][2] = f[s][k][2];
        }
        i = Tri(m, i, q[0], q[1], q[2], cf[s][0], cf[s][1], cf[s][2]);
        i = Tri(m, i, q[0], q[2], q[3], cf[s][0], cf[s][1], cf[s][2]);
    }
    m->n = i;
    /* o personagem do jogador (personagem.c): as cores são fixas, a pose é refeita a cada quadro */
    Personagem_Iniciar(&m->pers);
    m->n_j = Personagem_Verts();
    Personagem_Cores(m->jcor, m->jst);
    Personagem_Pose(&m->pers, m->jpos, m->jmin, m->jmax);
    memset(&s_jped, 0, sizeof s_jped);
    /* o cubo (e o chão de xadrez) do mundo de teste: somem quando o jogo posiciona os objetos (item 49a) */
    s_n_base = m->n;
    s_cubo_base = base;
    /* as normais de ligação do personagem e as do quadro */
    s_jnrm_bind = Vetores(s_jnrm_bind, Personagem_Importado() ? m->n_j : 0);
    s_jnrm = Vetores(s_jnrm, m->n_j);
    s_jcor_luz = Vetores(s_jcor_luz, m->n_j);
    if (!s_jnrm_bind || !s_jnrm || !s_jcor_luz) return 0;
    for (int mb = 0; mb < 2; mb++) {
        s_jmorph[mb] = Vetores(s_jmorph[mb], Personagem_Morphs() > 0 ? 2 * m->n_j : 0);
        s_jmorph_versao[mb] = -1;
    }
    s_jmorph_buf = 0;
    if (Personagem_Importado()) Luz_Normais(s_jnrm_bind, g_PersIa.pos, 3, m->n_j, 1);
    if (!MontarObjetos(m)) return 0;
    if (!PrepararAtores()) return 0;
#ifdef PS2_DESENHO_VU1
    CoresInteiras(s_cor_i, m->cor, m->n);
    CoresInteiras(s_tcor_i, m->tcor, m->n_terr);
    CoresInteiras(s_jcor_i, m->jcor, m->n_j);
    s_skin_vu = Personagem_SkinVu();
    if (s_skin_vu) {
        for (int i = 0; i < m->n_j; i++) {
            s_jbind[i][0] = g_PersIa.pos[i * 3];
            s_jbind[i][1] = g_PersIa.pos[i * 3 + 1];
            s_jbind[i][2] = g_PersIa.pos[i * 3 + 2];
            s_jbind[i][3] = 1.0f;
        }
        Personagem_DadosSkin(s_jskin, VU1_PALETA);
    }
    MontarFaixasTerreno(m);
#endif
    m->distancia = 8.0f;
    m->yaw = 3.14159265f; /* a câmera atrás do jogador, olhando para +Z: o cubo no meio e a fila dos objetos dos lados */
    Jogador_Iniciar(&m->jog, 0.0f, Terreno_Altura(0.0f, -4.0f), -4.0f);
    create_view_screen(m->view_screen, aspecto, -3.0f, 3.0f, -3.0f, 3.0f, 1.0f, 2000.0f);
    Camera_LutaEscala(fabsf(m->view_screen[0]) * 2048.0f, fabsf(m->view_screen[5]) * 2048.0f); /* a câmera da luta (item 55, E2) */
    return 1;
}

/* RV9 (08/12): o filtro das texturas do mundo (ps2.textura_filtro). Sem ele (o padrão) as texturas dos objetos saem sem
 * filtro, como sempre; com ele saem com o bilinear (MMAG e MMIN lineares: a textura não fica quadriculada de perto).
 * Depois do jogador o s_volta_tex1 volta ao sem filtro (com ou sem o jogador desenhado): o 2D, as partículas e os
 * sprites seguem como sempre. (Aqui, fora dos #if do desenho: o desenho pelo EE lê o filtro e o ps2gl guarda o pedido.) */
static int s_filtro_mundo;

void Mundo_TexturaFiltro(int ligar) { s_filtro_mundo = ligar ? 1 : 0; }

/* RV9 (08/12): ps2.jogador_mostrar(false): o personagem do jogador não é desenhado (o jogo que ainda não tem o modelo
 * dele não mostra o boneco de caixas); a colisão, a câmera e o resto seguem iguais */
static int s_jog_some;

void Mundo_JogadorMostrar(int mostrar) { s_jog_some = mostrar ? 0 : 1; }

#ifndef PS2_DESENHO_PS2GL /* com o ps2gl, as texturas e o desenho ficam no mundo_gl.cpp */
static int s_part_tex = -1; /* o endereço da textura do ponto na VRAM (-1 = não coube) */

#ifndef PS2_DESENHO_PS2GL
/* os atlas dos sprites 2D no mundo (item 45c): o endereço da textura, o da paleta, a largura do buffer e o lado (-1 = não
 * coube) */
static int s_spr_tex[SPR_ATLAS_MAX] = { -1, -1, -1, -1, -1, -1, -1, -1 }, s_spr_clut[SPR_ATLAS_MAX], s_spr_buf[SPR_ATLAS_MAX], s_spr_lado[SPR_ATLAS_MAX];

/* o prefixo de um atlas (GIFTAG A+D: o TEX0 de 8 bits com a paleta e o alfa da textura, o TEX1 sem filtro e o TEST com o
 * alfa > 0 e o Z GEQUAL gravando) */
static qword_t *PrefixoSprite(qword_t *q, int tex, int clut, int buf, int lado)
{
    q->dw[0] = GIF_SET_TAG(3, 0, 0, 0, GIF_FLG_PACKED, 1);
    q->dw[1] = GIF_REG_AD;
    q++;
    q->dw[0] = GS_SET_TEX0(tex >> 6, buf >> 6, GS_PSM_8, draw_log2(lado), draw_log2(lado), 1, 0, clut >> 6, 0, 0, 0, 1);
    q->dw[1] = GS_REG_TEX0;
    q++;
    q->dw[0] = GS_SET_TEX1(0, 0, 0, 0, 0, 0, 0);
    q->dw[1] = GS_REG_TEX1;
    q++;
    q->dw[0] = GS_SET_TEST(1, ATEST_METHOD_GREATER, 0, 0, 0, 0, 1, 2);
    q->dw[1] = GS_REG_TEST;
    return q + 1;
}

/* o TEST do jogo de volta (sem o teste de alfa; o Z GEQUAL) */
static qword_t *VoltaSprite(qword_t *q)
{
    q->dw[0] = GIF_SET_TAG(1, 1, 0, 0, GIF_FLG_PACKED, 1);
    q->dw[1] = GIF_REG_AD;
    q++;
    q->dw[0] = GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 2);
    q->dw[1] = GS_REG_TEST;
    return q + 1;
}

/* uma faixa de 4 cantos com a textura em perspectiva (S, T e Q) */
static qword_t *FaixaSprite(qword_t *q, const u32 saida[12][4])
{
    PACK_GIFTAG(q, GIF_SET_TAG(4, 1, 1, GIF_SET_PRIM(PRIM_TRIANGLE_STRIP, 0, 1, 0, 0, 0, 0, 0, 0), GIF_FLG_PACKED, 3),
                (u64)GIF_REG_ST | ((u64)GIF_REG_RGBAQ << 4) | ((u64)GIF_REG_XYZ2 << 8));
    q++;
    memcpy(q, saida, 12 * 16);
    return q + 12;
}

/* os sprites vivos: os cantos de frente para a câmera, um prefixo a cada troca de atlas e o TEST de volta no fim */
static int Sis3d_Projetar(MATRIX m, float x, float y, float z, int *sx, int *sy, u32 *sz)
{
    float cx = m[0] * x + m[4] * y + m[8] * z + m[12];
    float cy = m[1] * x + m[5] * y + m[9] * z + m[13];
    float cz = m[2] * x + m[6] * y + m[10] * z + m[14];
    float cw = m[3] * x + m[7] * y + m[11] * z + m[15];
    if (cw <= 0.25f) return 0;
    float inv = 1.0f / cw;
    float px = cx * inv;
    float py = cy * inv;
    float pz = cz * inv;
    if (px < 100.0f || px > 3995.0f || py < 100.0f || py > 3995.0f) return 0;
    if (pz < 0.0f) pz = 0.0f;
#ifdef PS2_TELA16
    if (pz > 65535.0f) pz = 65535.0f;
#else
    if (pz > 16777215.0f) pz = 16777215.0f;
#endif
    *sx = (int)(px * 16.0f);
    *sy = (int)(py * 16.0f);
    *sz = (u32)pz;
    return 1;
}

static qword_t *Sis3d_Linha(qword_t *q, MATRIX m, float x0, float y0, float z0, float x1, float y1, float z1, u32 r, u32 g, u32 b)
{
    int ax, ay, bx, by;
    u32 az, bz;
    if (!Sis3d_Projetar(m, x0, y0, z0, &ax, &ay, &az) || !Sis3d_Projetar(m, x1, y1, z1, &bx, &by, &bz)) return q;
    PACK_GIFTAG(q, GIF_SET_TAG(1, 0, 1, GIF_SET_PRIM(PRIM_LINE, 0, 0, 0, 0, 0, 0, 0, 0), GIF_FLG_PACKED, 3),
                (u64)GIF_REG_RGBAQ | ((u64)GIF_REG_XYZ2 << 4) | ((u64)GIF_REG_XYZ2 << 8));
    q++;
    q->dw[0] = GS_SET_RGBAQ(r, g, b, 128, 0x3F800000); q->dw[1] = 0; q++;
    q->dw[0] = GS_SET_XYZ((u32)ax, (u32)ay, az); q->dw[1] = 0; q++;
    q->dw[0] = GS_SET_XYZ((u32)bx, (u32)by, bz); q->dw[1] = 0; q++;
    return q;
}

static qword_t *Sis3d_Quad(qword_t *q, MATRIX m, const float p[4][3], u32 r, u32 g, u32 b)
{
    int sx[4], sy[4];
    u32 sz[4];
    for (int i = 0; i < 4; i++)
        if (!Sis3d_Projetar(m, p[i][0], p[i][1], p[i][2], &sx[i], &sy[i], &sz[i])) return q;
    PACK_GIFTAG(q, GIF_SET_TAG(2, 0, 1, GIF_SET_PRIM(PRIM_TRIANGLE, 0, 0, 0, 0, 0, 0, 0, 0), GIF_FLG_PACKED, 4),
                (u64)GIF_REG_RGBAQ | ((u64)GIF_REG_XYZ2 << 4) | ((u64)GIF_REG_XYZ2 << 8) | ((u64)GIF_REG_XYZ2 << 12));
    q++;
    for (int t = 0; t < 2; t++) {
        int i1 = t ? 2 : 1, i2 = t ? 3 : 2;
        q->dw[0] = GS_SET_RGBAQ(r, g, b, 128, 0x3F800000); q->dw[1] = 0; q++;
        q->dw[0] = GS_SET_XYZ((u32)sx[0], (u32)sy[0], sz[0]); q->dw[1] = 0; q++;
        q->dw[0] = GS_SET_XYZ((u32)sx[i1], (u32)sy[i1], sz[i1]); q->dw[1] = 0; q++;
        q->dw[0] = GS_SET_XYZ((u32)sx[i2], (u32)sy[i2], sz[i2]); q->dw[1] = 0; q++;
    }
    return q;
}

/* Desenha os tentáculos Morpha 3D e as caixas/plataformas da física interativa no passe EE (funciona em VU1 e EE). */
static qword_t *EmitirSistemas3d(qword_t *q, MATRIX local_screen)
{
    for (int id = 0; id < TENT2_MAX; id++) {
        const TentaculoPs2 *t = Tent2_Obter(id);
        if (!t || !t->ativo || t->segmentos <= 0) continue;
        for (int s = 0; s < t->segmentos && s < TENT2_SEG_MAX; s++) {
            float f = (float)s / (float)t->segmentos;
            u32 r = (u32)(40.0f + 90.0f * f);
            u32 g = (u32)(150.0f - 50.0f * f);
            u32 b = (u32)(220.0f - 40.0f * f);
            q = Sis3d_Linha(q, local_screen,
                t->nos[s][0], t->nos[s][1], t->nos[s][2],
                t->nos[s + 1][0], t->nos[s + 1][1], t->nos[s + 1][2], r, g, b);
        }
    }
    for (int i = 0; i < FIS2_CAIXAS; i++) {
        float cx, cy, cz, hw;
        int ac = 0;
        if (!Fis2_CaixaInfo(i, &cx, &cy, &cz, &hw, &ac)) continue;
        float h = hw * 2.0f;
        float topo[4][3] = {
            { cx - hw, cy + h, cz - hw }, { cx + hw, cy + h, cz - hw },
            { cx + hw, cy + h, cz + hw }, { cx - hw, cy + h, cz + hw },
        };
        q = Sis3d_Quad(q, local_screen, topo, ac ? 60 : 185, ac ? 210 : 135, ac ? 90 : 65);
    }
    for (int i = 0; i < FIS2_PLATS; i++) {
        float px, py, pz, hw;
        if (!Fis2_PlatInfo(i, &px, &py, &pz, &hw)) continue;
        float p[4][3] = {
            { px - hw, py, pz - hw }, { px + hw, py, pz - hw },
            { px + hw, py, pz + hw }, { px - hw, py, pz + hw },
        };
        q = Sis3d_Quad(q, local_screen, p, 90, 140, 210);
    }
    return q;
}

static qword_t *EmitirSprites(qword_t *q, MATRIX world_view, MATRIX local_screen)
{
    int n = Spr_Vivos();
    if (n <= 0) return q;
#ifdef PS2_TELA16
    const int z16 = 1;
#else
    const int z16 = 0;
#endif
    float lado[3], alto[3];
    Spr_Eixos((const float *)world_view, lado, alto);
    Spr_Camera((const float *)world_view); /* DT-340: a direção dos sprites com 8 direções */
    int atual = -1;
    for (int i = 0; i < n; i++) {
        static VECTOR c[4] __attribute__((aligned(16)));
        static u32 saida[12][4] __attribute__((aligned(16)));
        float uv[4];
        int a = Spr_Cantos(i, lado, alto, c, uv);
        if (a < 0 || a >= SPR_ATLAS_MAX || s_spr_tex[a] < 0) continue;
        if (!Spr_Projetar(local_screen, (const VECTOR *)c, uv, z16, saida)) continue;
        if (a != atual) {
            q = PrefixoSprite(q, s_spr_tex[a], s_spr_clut[a], s_spr_buf[a], s_spr_lado[a]);
            atual = a;
        }
        q = FaixaSprite(q, (const u32(*)[4])saida);
    }
    return atual >= 0 ? VoltaSprite(q) : q;
}
#endif

#ifndef PS2_DESENHO_PS2GL
/* um retângulo liso da camada 2D (GIFTAG A+D: PRIM, RGBAQ e os 2 cantos), misturado pelo alfa quando ele é < 128 */
static qword_t *C2dLiso(qword_t *q, int x0, int y0, int x1, int y1, int r, int g, int b, int alfa)
{
    q->dw[0] = GIF_SET_TAG(4, 0, 0, 0, GIF_FLG_PACKED, 1);
    q->dw[1] = GIF_REG_AD;
    q++;
    q->dw[0] = GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, alfa < 128 ? 1 : 0, 0, 0, 0, 0);
    q->dw[1] = GS_REG_PRIM;
    q++;
    q->dw[0] = GS_SET_RGBAQ((unsigned)r, (unsigned)g, (unsigned)b, (unsigned)alfa, 0x3F800000);
    q->dw[1] = GS_REG_RGBAQ;
    q++;
    q->dw[0] = GS_SET_XYZ(x0 << 4, y0 << 4, 0);
    q->dw[1] = GS_REG_XYZ2;
    q++;
    q->dw[0] = GS_SET_XYZ(x1 << 4, y1 << 4, 0);
    q->dw[1] = GS_REG_XYZ2;
    return q + 1;
}

/* EF59 (04/12/2026): o retrato de quem fala no último número da camada 2D, em cima da caixa do diálogo, à esquerda
 * (fora dela: a caixa meio transparente não o escurece e o texto fica na largura de sempre); fechada a caixa, sai */
#define RETRATO_C2D (C2D_MAX - 1)
static int s_retrato_posto;

static void RetratoDoDialogo(int altura)
{
    int atlas, quadro;
    if (Dialogo_RetratoAtual(&atlas, &quadro) && C2d_Imagem(RETRATO_C2D, atlas, quadro, 0, 0, 1.0f)) {
        const C2dItem *it = C2d_Item(RETRATO_C2D);
        int y = altura - DIALOGO_CAIXA_ALTURA - 18 - (it ? it->ua : 0) - 4;
        C2d_Imagem(RETRATO_C2D, atlas, quadro, DIALOGO_CAIXA_X0, y, 1.0f);
        s_retrato_posto = 1;
    } else if (s_retrato_posto) {
        C2d_Apagar(RETRATO_C2D);
        s_retrato_posto = 0;
    }
}

/* a camada 2D (item 43g, camada2d.c): por cima do 3D, sem gravar nem testar o Z, na ordem dos números */
static qword_t *EmitirCamada2d(qword_t *q, const framebuffer_t *frame, const zbuffer_t *z)
{
    if (C2d_Usados() == 0) return q;
    int ox = 2048 - (int)frame->width / 2, oy = 2048 - (int)frame->height / 2;
    q->dw[0] = GIF_SET_TAG(3, 0, 0, 0, GIF_FLG_PACKED, 1);
    q->dw[1] = GIF_REG_AD;
    q++;
    q->dw[0] = GS_SET_ZBUF(z->address >> 11, z->zsm, 1); /* o Z do mundo fica (a mira lê ele) */
    q->dw[1] = GS_REG_ZBUF;
    q++;
    q->dw[0] = GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1);
    q->dw[1] = GS_REG_TEST;
    q++;
    q->dw[0] = GS_SET_ALPHA(0, 1, 0, 1, 0); /* (Cs - Cd) * As + Cd */
    q->dw[1] = GS_REG_ALPHA;
    q++;
    for (int n = 0; n < C2D_MAX; n++) {
        const C2dItem *it = C2d_Item(n);
        if (!it) continue;
        int x0 = ox + it->x, y0 = oy + it->y;
        if (it->tipo == C2D_RETANGULO) q = C2dLiso(q, x0, y0, x0 + it->l, y0 + it->a, it->r, it->g, it->b, it->alfa);
        else if (it->tipo == C2D_BARRA) {
            q = C2dLiso(q, x0, y0, x0 + it->l, y0 + it->a, 20, 20, 20, 96);
            int cheio = (int)((float)it->l * it->valor + 0.5f);
            if (cheio > 0) q = C2dLiso(q, x0, y0, x0 + cheio, y0 + it->a, it->r, it->g, it->b, 128);
        } else if (it->tipo == C2D_IMAGEM && it->atlas >= 0 && it->atlas < SPR_ATLAS_MAX && s_spr_tex[it->atlas] >= 0) {
            /* o quadro do atlas (8 bits, a cor 0 transparente) com o teste de alfa: o fundo do recorte não pinta */
            q->dw[0] = GIF_SET_TAG(3, 0, 0, 0, GIF_FLG_PACKED, 1);
            q->dw[1] = GIF_REG_AD;
            q++;
            int lado = s_spr_lado[it->atlas];
            q->dw[0] = GS_SET_TEX0(s_spr_tex[it->atlas] >> 6, s_spr_buf[it->atlas] >> 6, GS_PSM_8, draw_log2(lado), draw_log2(lado), 1, 0, s_spr_clut[it->atlas] >> 6, 0, 0, 0, 1);
            q->dw[1] = GS_REG_TEX0;
            q++;
            q->dw[0] = GS_SET_TEX1(0, 0, 0, 0, 0, 0, 0);
            q->dw[1] = GS_REG_TEX1;
            q++;
            q->dw[0] = GS_SET_TEST(1, ATEST_METHOD_GREATER, 0, 0, 0, 0, 1, 1);
            q->dw[1] = GS_REG_TEST;
            q++;
            PACK_GIFTAG(q, GIF_SET_TAG(2, 0, 1, GIF_SET_PRIM(PRIM_SPRITE, 0, 1, 0, 0, 0, 1, 0, 0), GIF_FLG_PACKED, 3),
                        (u64)GIF_REG_UV | ((u64)GIF_REG_RGBAQ << 4) | ((u64)GIF_REG_XYZ2 << 8));
            q++;
            for (int c = 0; c < 2; c++) {
                q->dw[0] = (u64)((it->u + c * it->ul) << 4) | ((u64)((it->v + c * it->ua) << 4) << 32);
                q->dw[1] = 0;
                q++;
                q->dw[0] = 0x80 | ((u64)0x80 << 32);
                q->dw[1] = 0x80 | ((u64)0x80 << 32);
                q++;
                q->dw[0] = (u64)((x0 + c * it->l) << 4) | ((u64)((y0 + c * it->a) << 4) << 32);
                q->dw[1] = 0; /* o Z 0 (sem teste de Z) e o ADC desligado: o 2º canto desenha */
                q++;
            }
            q->dw[0] = GIF_SET_TAG(1, 0, 0, 0, GIF_FLG_PACKED, 1);
            q->dw[1] = GIF_REG_AD;
            q++;
            q->dw[0] = GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1);
            q->dw[1] = GS_REG_TEST;
            q++;
        }
    }
    /* o Z do jogo de volta (gravando, GEQUAL) */
    q->dw[0] = GIF_SET_TAG(2, 1, 0, 0, GIF_FLG_PACKED, 1);
    q->dw[1] = GIF_REG_AD;
    q++;
    q->dw[0] = GS_SET_ZBUF(z->address >> 11, z->zsm, z->mask);
    q->dw[1] = GS_REG_ZBUF;
    q++;
    q->dw[0] = GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 2);
    q->dw[1] = GS_REG_TEST;
    return q + 1;
}
#endif
static int s_sombra_tex = -1; /* e o da textura da sombra */
static int s_decal_tex = -1;  /* e o da mancha dos decals (item 28d) */
static int s_refl_tex = -1;   /* e o do mapa do reflexo */
/* o anel de texturas (só quando as texturas dos objetos não cabem todas; só na VU1) e quantas usam */
#ifdef PS2_DESENHO_VU1
static Anel s_anel;
#endif
static int s_n_anel;
#define ANEL_ESPACOS 4
/* o que fica livre depois das texturas dos objetos para as da engine (o bloom, as partículas, a sombra, o reflexo) */
#define ANEL_MARGEM 40960
/* a sombra do jogador: a grade (posição, S/T e a cor neutra) e a faixa dela na saída com textura (quando vai pelo EE) */
/* os decals (item 28d): os quadrados de todos, montados a cada quadro */
static VECTOR s_dpos[DECAL_VERTS] __attribute__((aligned(16))), s_dst[DECAL_VERTS] __attribute__((aligned(16))),
    s_dcor[DECAL_VERTS] __attribute__((aligned(16)));
static u32 s_dcor_i[DECAL_VERTS][4] __attribute__((aligned(16)));
/* a lanterna (lanterna.c, 07/11): o funil e a mancha, refeitos a cada quadro */
static VECTOR s_lanpos[LANTERNA_VERTS] __attribute__((aligned(16))), s_lanst[LANTERNA_VERTS] __attribute__((aligned(16))),
    s_lancor[LANTERNA_VERTS] __attribute__((aligned(16)));
static u32 s_lancor_i[LANTERNA_VERTS][4] __attribute__((aligned(16)));
/* o clima (clima.c, 07/11): a chuva ou a neve, as poças e os respingos, refeitos a cada quadro */
static VECTOR s_clipos[CLIMA_VERTS] __attribute__((aligned(16))), s_clist[CLIMA_VERTS] __attribute__((aligned(16))),
    s_clicor[CLIMA_VERTS] __attribute__((aligned(16)));
static u32 s_clicor_i[CLIMA_VERTS][4] __attribute__((aligned(16)));
static VECTOR s_spos[SOMBRA_VERTS] __attribute__((aligned(16))), s_sst[SOMBRA_VERTS] __attribute__((aligned(16))),
    s_scor[SOMBRA_VERTS] __attribute__((aligned(16)));
#ifdef PS2_DESENHO_VU1
static u32 s_scor_i[SOMBRA_VERTS][4] __attribute__((aligned(16)));
#endif

/* o prefixo das partículas (GIFTAG A+D, TEX0 da textura do ponto, ALPHA de mistura e o ZBUF sem gravar o Z) e o que volta
 * o ZBUF depois (GIFTAG A+D e o ZBUF como era) */
static void PrefixoParticulas(qword_t *pre, qword_t *volta, const zbuffer_t *z)
{
    pre[0].dw[0] = GIF_SET_TAG(3, 0, 0, 0, GIF_FLG_PACKED, 1);
    pre[0].dw[1] = GIF_REG_AD;
    pre[1].dw[0] = GS_SET_TEX0(s_part_tex >> 6, 1, GS_PSM_32, 4, 4, 1, 0, 0, 0, 0, 0, 0);
    pre[1].dw[1] = GS_REG_TEX0;
    pre[2].dw[0] = GS_SET_ALPHA(0, 1, 0, 1, 0); /* (Cs - Cd) * As + Cd */
    pre[2].dw[1] = GS_REG_ALPHA;
    pre[3].dw[0] = GS_SET_ZBUF(z->address >> 11, z->zsm, 1);
    pre[3].dw[1] = GS_REG_ZBUF;
    volta[0].dw[0] = GIF_SET_TAG(1, 1, 0, 0, GIF_FLG_PACKED, 1);
    volta[0].dw[1] = GIF_REG_AD;
    volta[1].dw[0] = GS_SET_ZBUF(z->address >> 11, z->zsm, z->mask);
    volta[1].dw[1] = GS_REG_ZBUF;
}

/* o tamanho na tela (sx, sy: a escala da projeção em x e y vezes a escala da VU1), a metade máxima e o corte de trás */
static void TamanhoParticulas(const Mundo *m, float *tam)
{
    tam[0] = fabsf(m->view_screen[0]) * 2048.0f;
    tam[1] = fabsf(m->view_screen[5]) * 2048.0f;
    tam[2] = PART_METADE_MAX;
    tam[3] = -1e6f;
}

/* o chão embaixo de (x, z) até a altura ymax: o terreno (ou y = 0) e o topo das caixas que estão embaixo */
typedef struct {
    const Mundo *m;
    float ymax;
    int plano; /* 1 = o chão plano em y = 0 no lugar do terreno (o SOMBRATEST, DT-110) */
} ChaoCtx;

static float ChaoAbaixo(float x, float z, const void *ctx)
{
    const ChaoCtx *c = (const ChaoCtx *)ctx;
    float h = Terreno_Existe() && !c->plano ? Terreno_Altura(x, z) : 0.0f;
    for (int k = 0; k < c->m->n_caixas; k++) {
        const Caixa *b = &c->m->caixas[k];
        if (x >= b->min[0] && x <= b->max[0] && z >= b->min[2] && z <= b->max[2] && b->max[1] <= c->ymax + 0.05f && b->max[1] > h) h = b->max[1];
    }
    return h;
}

/* a sombra do jogador neste quadro (na posição dele, no chão embaixo dele); 0 = sem a textura */
static int MontarSombra(const Mundo *m, float *mn, float *mx)
{
    if (s_sombra_tex < 0) return 0;
    ChaoCtx c = { m, m->jog.y, 0 };
    float chao = ChaoAbaixo(m->jog.x, m->jog.z, &c);
    Sombra_Montar(s_spos, s_sst, m->jog.x, m->jog.z, Sombra_Raio(0.45f, m->jog.y - chao), ChaoAbaixo, &c, mn, mx);
    return 1;
}

/* o prefixo de uma mancha de 16x16 (GIFTAG A+D, TEX0 da textura, TEX1 sem filtro, ALPHA (Cs - Cd) * As + Cd e ZBUF sem
 * gravar): a sombra (o preto) e os decals (o branco vezes a cor do vértice) */
static void PrefixoMancha(qword_t *pre, const zbuffer_t *z, int tex)
{
    pre[0].dw[0] = GIF_SET_TAG(4, 0, 0, 0, GIF_FLG_PACKED, 1);
    pre[0].dw[1] = GIF_REG_AD;
    pre[1].dw[0] = GS_SET_TEX0(tex >> 6, 1, GS_PSM_32, 4, 4, 1, 0, 0, 0, 0, 0, 0);
    pre[1].dw[1] = GS_REG_TEX0;
    pre[2].dw[0] = GS_SET_TEX1(0, 0, 0, 0, 0, 0, 0);
    pre[2].dw[1] = GS_REG_TEX1;
    pre[3].dw[0] = GS_SET_ALPHA(0, 1, 0, 1, 0); /* (Cs - Cd) * As + Cd, com Cs = preto */
    pre[3].dw[1] = GS_REG_ALPHA;
    pre[4].dw[0] = GS_SET_ZBUF(z->address >> 11, z->zsm, 1);
    pre[4].dw[1] = GS_REG_ZBUF;
}

/* a luz da lanterna (07/11): a textura redonda dos decals somada à tela, Cs * As + Cd, testando o Z sem gravar */
static void PrefixoLuz(qword_t *pre, const zbuffer_t *z)
{
    PrefixoMancha(pre, z, s_decal_tex);
    pre[3].dw[0] = GS_SET_ALPHA(0, 2, 0, 1, 0); /* (Cs - 0) * As + Cd */
}

/* depois da luz: o Z volta a ser gravado e a mistura volta à comum ((Cs - Cd) * As + Cd) */
static void VoltaLuz(qword_t *v, const zbuffer_t *z)
{
    v[0].dw[0] = GIF_SET_TAG(2, 1, 0, 0, GIF_FLG_PACKED, 1);
    v[0].dw[1] = GIF_REG_AD;
    v[1].dw[0] = GS_SET_ZBUF(z->address >> 11, z->zsm, z->mask);
    v[1].dw[1] = GS_REG_ZBUF;
    v[2].dw[0] = GS_SET_ALPHA(0, 1, 0, 1, 0);
    v[2].dw[1] = GS_REG_ALPHA;
}

#ifdef PS2_DESENHO_VU1
static void PrefixoSombra(qword_t *pre, const zbuffer_t *z) { PrefixoMancha(pre, z, s_sombra_tex); }

#endif

/* item 55, E1 e DT-225: o contorno é o casco invertido (a ligação inflada pela normal, na cor sólida do contorno) desenhado
 * depois do corpo com o teste de Z e SEM as faces da frente dele: as faces de trás do casco ficam escondidas atrás do corpo
 * e só aparecem em volta da silhueta e na frente de outra parte do corpo (as linhas de dentro: o braço na frente do peito).
 * O GS não descarta faces; o descarte é feito por triângulo na VU1 (a entrada SkinCasco, o bit ADC do 3º vértice) e no
 * recorte do EE (Recorte_Descarte). (Antes, sem descarte, o casco ia só onde o alfa da tela ainda era 0, pelo DATE: só a
 * silhueta, e nada na tela de 16 bits.)
 *
 * O lado: os pontos do triângulo passam pela matriz da tela (as linhas x, y e w, as de B, e a translação t) e
 * D = det[(x, y, w) dos 3 vértices] = det(B) * n . (P0 - C), com n = (P1 - P0) x (P2 - P0) e C o centro da câmera no espaço
 * do objeto. A face olha para a câmera quando lado * n . (C - P0) > 0 (lado = o da malha, casco_lado), ou seja, quando
 * D * s > 0 com s = -lado * sinal(det B). O recorte do EE descarta D * s > 0; a VU1 faz a conta na tela, onde o Y vira
 * (a escala -2048) e o produto vetorial tem o sinal de -D (com w > 0): ela descarta c * f > 0 com f = -s. */
static float __attribute__((unused)) SinalCasco(const AtorTipo *a, MATRIX m)
{
    /* B: as linhas x, y e w da parte linear (saída = x*m[0..3] + y*m[4..7] + z*m[8..11] + m[12..15]) */
    float b00 = m[0], b01 = m[4], b02 = m[8], b10 = m[1], b11 = m[5], b12 = m[9], b20 = m[3], b21 = m[7], b22 = m[11];
    float det = b00 * (b11 * b22 - b12 * b21) - b01 * (b10 * b22 - b12 * b20) + b02 * (b10 * b21 - b11 * b20);
    return (det >= 0.0f ? -1.0f : 1.0f) * (float)a->casco_lado;
}

/* ------------------------------------------------------------------ item 55, E1: o cel-shading e o contorno */

/* as normais de ligação (suaves) de um tipo de ator, feitas na 1ª vez que ele pede a luz em faixas ou o contorno */
static int AtorNormais(int t)
{
    AtorTipo *a = &s_atipo[t];
    if (a->nrm) return 1;
    const PersIa *p = g_AtoresIa[t].p;
    a->nrm = Vetores(0, p->verts);
    if (!a->nrm) return 0;
    Luz_Normais(a->nrm, p->pos, 3, p->verts, 1);
    return 1;
}

int Mundo_AtorCel(int t, int ligar)
{
    if (t < 0 || t >= ATORES_MAX || !s_atipo[t].pronto) return 0;
    if (ligar && !AtorNormais(t)) return 0;
    s_atipo[t].cel = ligar ? 1 : 0;
    return 1;
}

/* (DT-225) o contorno não depende mais do alfa da tela (o descarte das faces é por triângulo): sai também na de 16 bits */
int Mundo_ContornoNaTela(void) { return 1; }

int Mundo_AtorContorno(int t, float espessura, int r, int g, int b)
{
    if (t < 0 || t >= ATORES_MAX || !s_atipo[t].pronto) return 0;
    AtorTipo *a = &s_atipo[t];
    if (espessura <= 0.0f) {
        a->contorno = 0.0f;
        free(a->casco);
        free(a->casco_cor);
        a->casco = 0;
        a->casco_cor = 0;
        return 1;
    }
    if (espessura > 0.2f) espessura = 0.2f;
    if (!AtorNormais(t)) return 0;
    const PersIa *p = g_AtoresIa[t].p;
    if (!a->casco) a->casco = Vetores(0, p->verts);
    if (!a->casco_cor) a->casco_cor = (u32(*)[4])memalign(16, (size_t)p->verts * 16);
    if (!a->casco || !a->casco_cor) return 0;
    for (int i = 0; i < p->verts; i++) {
        for (int e = 0; e < 3; e++) a->casco[i][e] = a->bind[i][e] + a->nrm[i][e] * espessura;
        a->casco[i][3] = 1.0f;
        a->casco_cor[i][0] = (u32)(r < 0 ? 0 : (r > 255 ? 255 : r));
        a->casco_cor[i][1] = (u32)(g < 0 ? 0 : (g > 255 ? 255 : g));
        a->casco_cor[i][2] = (u32)(b < 0 ? 0 : (b > 255 ? 255 : b));
        a->casco_cor[i][3] = 0x80;
    }
    /* (DT-225) o lado das faces da malha: a normal pela ordem dos vértices contra a normal suave (que o Luz_Normais já virou
     * para fora), triângulo a triângulo; a maioria decide */
    int concordam = 0, tris = 0;
    for (int i = 0; i + 2 < p->verts; i += 3) {
        const float *v0 = a->bind[i], *v1 = a->bind[i + 1], *v2 = a->bind[i + 2];
        float e1[3] = { v1[0] - v0[0], v1[1] - v0[1], v1[2] - v0[2] }, e2[3] = { v2[0] - v0[0], v2[1] - v0[1], v2[2] - v0[2] };
        float n[3] = { e1[1] * e2[2] - e1[2] * e2[1], e1[2] * e2[0] - e1[0] * e2[2], e1[0] * e2[1] - e1[1] * e2[0] };
        float d = 0.0f;
        for (int k = 0; k < 3; k++) d += n[0] * a->nrm[i + k][0] + n[1] * a->nrm[i + k][1] + n[2] * a->nrm[i + k][2];
        if (d == 0.0f) continue; /* degenerado: não vota */
        tris++;
        concordam += d > 0.0f;
    }
    a->casco_lado = 2 * concordam >= tris ? 1 : -1;
    a->casco_concordam = a->casco_lado > 0 ? concordam : tris - concordam;
    a->casco_tris = tris;
    a->contorno = espessura;
    return 1;
}


/* ROLAUV (30/11): a textura que corre por modelo, em repetições da textura por segundo (s, t); 0, 0 = parada */
static float s_rola[MODELOS_MAX][2];

int Mundo_ModeloRolarUV(int modelo, float vs, float vt)
{
    if (modelo < 0 || modelo >= MODELOS_MAX || modelo >= g_ModelosCount) return 0;
    s_rola[modelo][0] = vs;
    s_rola[modelo][1] = vt;
    return 1;
}

/* o deslocamento de agora do modelo (a parte fracionária: o GS repete a textura); 0 se ele não corre */
static int RolaAgora(int modelo, float *ds, float *dt)
{
    if (modelo < 0 || modelo >= MODELOS_MAX || (s_rola[modelo][0] == 0.0f && s_rola[modelo][1] == 0.0f)) return 0;
    float t = (float)s_aquadros * (1.0f / 60.0f);
    *ds = fmodf(t * s_rola[modelo][0], 1.0f);
    *dt = fmodf(t * s_rola[modelo][1], 1.0f);
    return 1;
}

int Mundo_ModeloCel(int modelo, int ligar)
{
    if (modelo < 0 || modelo >= MODELOS_MAX || modelo >= g_ModelosCount) return 0;
    if (s_cel_modelo[modelo] != (ligar ? 1 : 0)) s_luz_geracao++; /* (DT-225) as cores do EE refeitas com ou sem as faixas */
    s_cel_modelo[modelo] = ligar ? 1 : 0;
    return 1;
}

void Mundo_JogadorCel(int ligar) { s_cel_jogador = ligar ? 1 : 0; }

/* a mancha (a sombra ou os decals) que passou pelo recorte do EE (os vértices de ini a ini + n da saída com textura),
 * com o prefixo, a PRIM com textura e mistura, e o ZBUF de volta */
static qword_t *EmitirMancha(qword_t *q, int tex, int ini, int n, const zbuffer_t *z, const qword_t *volta)
{
    PrefixoMancha(q, z, tex);
    q += 5;
    prim_t prim = { .type = PRIM_TRIANGLE, .shading = PRIM_SHADE_GOURAUD, .mapping = DRAW_ENABLE, .fogging = DRAW_DISABLE,
                    .blending = DRAW_ENABLE, .antialiasing = DRAW_DISABLE, .mapping_type = PRIM_MAP_ST, .colorfix = PRIM_UNFIXED };
    color_t cor = { .r = 0x80, .g = 0x80, .b = 0x80, .a = 0x80, .q = 1.0f };
    u64 *dw = (u64 *)draw_prim_start(q, 0, &prim, &cor);
    for (int i = ini; i < ini + n; i++) {
        *dw++ = s_crgba[i].rgbaq;
        *dw++ = s_cstq[i].uv;
        *dw++ = s_cxyz[i].xyz;
    }
    if ((u32)dw % 16) *dw++ = 0;
    q = draw_prim_end((qword_t *)dw, 3, DRAW_STQ_REGLIST);
    q[0] = volta[0];
    q[1] = volta[1];
    return q + 2;
}

static qword_t *EmitirSombra(qword_t *q, int ini, int n, const zbuffer_t *z, const qword_t *volta)
{
    return EmitirMancha(q, s_sombra_tex, ini, n, z, volta);
}

/* P25 (14/11/2026): a água transparente (o alfa da cor abaixo de 128, o mesmo teste do Vu1_Agua) mistura com o que está
 * atrás e não grava o Z: gravando, o que fica embaixo dela e é desenhado depois (o fundo pela VU1, a sombra, as
 * partículas) some atrás de uma superfície que se vê através. */
static int AguaTransparente(void) { return s_agua.ativa && !s_agua.mar && s_agua.cor[3] < 128.0f; }

/* os pedaços da água que cruzam a borda da tela (pelo recorte do EE): antes iam na lista dos opacos, sem a mistura (a
 * borda da água saía opaca) e gravando o Z; agora vão depois dos opacos, com o ALPHA e o Z da água transparente */
static qword_t *EmitirAguaEE(qword_t *q, int ini, int n, const zbuffer_t *z, const qword_t *volta)
{
    int transp = AguaTransparente();
    q[0].dw[0] = GIF_SET_TAG(2, 0, 0, 0, GIF_FLG_PACKED, 1);
    q[0].dw[1] = GIF_REG_AD;
    q[1].dw[0] = GS_SET_ALPHA(0, 1, 0, 1, 0); /* (Cs - Cd) * As + Cd */
    q[1].dw[1] = GS_REG_ALPHA;
    q[2].dw[0] = GS_SET_ZBUF(z->address >> 11, z->zsm, transp ? 1 : z->mask);
    q[2].dw[1] = GS_REG_ZBUF;
    q += 3;
    prim_t prim = { .type = PRIM_TRIANGLE, .shading = PRIM_SHADE_GOURAUD, .mapping = DRAW_DISABLE, .fogging = DRAW_DISABLE,
                    .blending = transp ? DRAW_ENABLE : DRAW_DISABLE, .antialiasing = DRAW_DISABLE, .mapping_type = PRIM_MAP_ST,
                    .colorfix = PRIM_UNFIXED };
    color_t cor = { .r = 0x80, .g = 0x80, .b = 0x80, .a = 0x80, .q = 1.0f };
    q = draw_prim_start(q, 0, &prim, &cor);
    for (int i = ini; i < ini + n; i++) {
        q->dw[0] = s_srgba[i].rgbaq;
        q->dw[1] = s_sxyz[i].xyz;
        q++;
    }
    q = draw_prim_end(q, 2, DRAW_RGBAQ_REGLIST);
    q[0] = volta[0];
    q[1] = volta[1];
    return q + 2;
}

/* a lanterna que passou pelo recorte do EE: como a mancha, com a mistura aditiva e a volta de 3 qwords (o Z e a mistura) */
static qword_t *EmitirLuz(qword_t *q, int ini, int n, const zbuffer_t *z)
{
    PrefixoLuz(q, z);
    q += 5;
    prim_t prim = { .type = PRIM_TRIANGLE, .shading = PRIM_SHADE_GOURAUD, .mapping = DRAW_ENABLE, .fogging = DRAW_DISABLE,
                    .blending = DRAW_ENABLE, .antialiasing = DRAW_DISABLE, .mapping_type = PRIM_MAP_ST, .colorfix = PRIM_UNFIXED };
    color_t cor = { .r = 0x80, .g = 0x80, .b = 0x80, .a = 0x80, .q = 1.0f };
    u64 *dw = (u64 *)draw_prim_start(q, 0, &prim, &cor);
    for (int i = ini; i < ini + n; i++) {
        *dw++ = s_crgba[i].rgbaq;
        *dw++ = s_cstq[i].uv;
        *dw++ = s_cxyz[i].xyz;
    }
    if ((u32)dw % 16) *dw++ = 0;
    q = draw_prim_end((qword_t *)dw, 3, DRAW_STQ_REGLIST);
    VoltaLuz(q, z);
    return q + 3;
}

int Mundo_TesteDecalTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max)
{
    if (s_decal_tex < 0) {
        snprintf(msg, (size_t)max, "a textura dos decals nao coube na VRAM");
        return 0;
    }
    /* um decal vermelho de 2 m no chão em (0, 0, 0), com a matriz do SOMBRATELA (24 pixels por metro a partir de 500, z
     * para baixo a partir de 132): x = 476..524 da linha 132; o meio cheio (128, 0, 0), a borda misturada com o cinza 100 */
    Decal_Limpar();
    Decal_Por(0.0f, 0.0f, 0.0f, 0.0f, 1.0f, 0.0f, 2.0f, 1.0f, 0.0f, 0.0f, 0.0f);
    int n = Decal_Montar(s_dpos, s_dst, s_dcor_i, s_dcor, 0, 0);
    Decal_Limpar();
    const float u = 24.0f / 2048.0f;
    MATRIX mt __attribute__((aligned(16))) = { u, 0, 0, 0, 0, 0, 0, 0, 0, -u, 0, 0, (500.0f - 320.0f) / 2048.0f, (224.0f - 132.0f) / 2048.0f, 0.5f, 1.0f };
    static qword_t pac[400] __attribute__((aligned(64)));
    static qword_t volta[2] __attribute__((aligned(16)));
    volta[0].dw[0] = GIF_SET_TAG(1, 1, 0, 0, GIF_FLG_PACKED, 1);
    volta[0].dw[1] = GIF_REG_AD;
    volta[1].dw[0] = GS_SET_ZBUF(z->address >> 11, z->zsm, z->mask);
    volta[1].dw[1] = GS_REG_ZBUF;
    qword_t *q = draw_disable_tests(pac, 0, z);
    rect_t r;
    r.v0.x = 460.0f - 320.0f;
    r.v0.y = 100.0f - 224.0f;
    r.v0.z = 0;
    r.v1.x = 540.0f - 320.0f;
    r.v1.y = 164.0f - 224.0f;
    r.v1.z = 0;
    r.color.r = r.color.g = r.color.b = 100;
    r.color.a = 0x80;
    r.color.q = 1.0f;
    q = draw_rect_filled(q, 0, &r);
    int w = (int)frame->width;
#ifdef PS2_DESENHO_VU1
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    qword_t *fim = q;
    q = draw_enable_tests(q, 0, z);
    q = draw_finish(q);
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    static qword_t pre[5] __attribute__((aligned(16)));
    PrefixoMancha(pre, z, s_decal_tex);
    Vu1_Comecar();
    Vu1_Direto(pac, (int)(fim - pac));
    Vu1_Mistura(1);
    Vu1_Objeto(mt, s_dpos, (const u32(*)[4])s_dcor_i, s_dst, n, pre, 5);
    Vu1_Mistura(0);
    Vu1_Direto(volta, 2);
    Vu1_Direto(fim, (int)(q - fim));
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    const char *por = "VU1";
#else
    Saida s = { s_cxyz, s_crgba, s_cstq, 0, MUNDO_SAIDA_COM, 0, 0 };
    Recorte_Triangulos(s_dpos, s_dcor, s_dst, n, mt, &s);
    q = draw_enable_tests(q, 0, z);
    q = EmitirMancha(q, s_decal_tex, 0, s.n, z, volta);
    q = draw_finish(q);
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    dma_wait_fast();
    const char *por = "EE";
#endif
    draw_wait_finish();
    u32 *lido = (u32 *)memalign(64, (size_t)w * 64 * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria para ler a tela");
        return 0;
    }
    Tela_Ler(frame, lido, 0, 100, w, 64);
    u32 meio = lido[32 * w + 500], borda = lido[32 * w + 520], fora = lido[32 * w + 530];
    free(lido);
    int mr = (int)(meio & 0xFF), mg = (int)((meio >> 8) & 0xFF), br = (int)(borda & 0xFF), bg = (int)((borda >> 8) & 0xFF),
        fr = (int)(fora & 0xFF), fg = (int)((fora >> 8) & 0xFF);
#ifdef PS2_TELA16
    const int folga = 12;
#else
    const int folga = 6;
#endif
    int ok = abs(mr - 128) <= folga && mg <= folga && br > 100 && br < 128 && bg > folga && bg < 100 - folga && abs(fr - 100) <= folga &&
             abs(fg - 100) <= folga;
    snprintf(msg, (size_t)max, "o decal vermelho pelo %s sobre o cinza 100: meio (%d, %d), borda (%d, %d), fora (%d, %d)", por, mr, mg, br, bg, fr, fg);
    return ok;
}

/* ---- a sombra planar (item 28c) */
static float s_planar_luz[3] = { 0.3f, -1.0f, 0.2f };
/* as cores do maior modelo com sombra, para a VU1: o preto com o alfa 0 (a 1ª passada) e com 0x80 (a 2ª) */
#ifdef PS2_DESENHO_VU1
static u32 (*s_preto0)[4], (*s_preto80)[4];
static int s_preto_n;
#endif

void Mundo_SombraLuz(float dx, float dy, float dz)
{
    s_planar_luz[0] = dx;
    s_planar_luz[1] = dy;
    s_planar_luz[2] = dz;
}

#ifdef PS2_DESENHO_VU1
static int Preto(int n)
{
    if (n > s_preto_n) {
        u32(*novo)[4] = (u32(*)[4])memalign(16, (size_t)n * 32);
        if (!novo) return 0;
        free(s_preto0);
        s_preto0 = novo;
        s_preto80 = novo + n;
        s_preto_n = n;
        for (int i = 0; i < 2 * n; i++) {
            novo[i][0] = novo[i][1] = novo[i][2] = 0;
            novo[i][3] = i < n ? 0 : 0x80;
        }
    }
    return 1;
}
#endif

/* a sombra planar vai em 2 passadas, para escurecer cada pixel uma vez só (as faces de cima e de baixo caem no mesmo
 * lugar). A 1ª só zera o bit de alfa da tela na silhueta: o FRAME com a máscara nas cores e o alfa 0 do vértice. A 2ª
 * desenha de novo com o teste do alfa do destino (DATE, DATM = 0: só onde o bit está zerado), escurece com o alfa fixo
 * (ALPHA (Cs - Cd) * FIX + Cd, FIX = 64: 50%) e grava o alfa 0x80, que liga o bit: o 2º triângulo no mesmo pixel falha.
 * O alfa 0 e o 0x80 viram o bit 0 e o 1 nas duas telas (32 e 16 bits; medido: na de 16 o 0x40 do vértice grava 1). O Z
 * é testado e não gravado nas duas. */
/* a máscara do FRAME que protege as cores e deixa o alfa. Na tela de 16 bits o bit A não mudou em nenhuma das
 * tentativas medidas nos dois emuladores (o alfa 0 do vértice, a máscara 0x00FFFFFF ou 0x7FFF): lá só vai a 2ª passada, sem
 * o DATE, e onde o modelo se sobrepõe escurece duas vezes (DT-107: conferir no console) */
#define MASCARA_CORES 0x00FFFFFFu
#ifdef PS2_TELA16
#define PLANAR_1A 2
#define PLANAR_DATE 0
#else
#define PLANAR_1A 1
#define PLANAR_DATE 1
#endif
static void PrefixoPlanar(qword_t *pre, const framebuffer_t *frame, const zbuffer_t *z, int passada)
{
    pre[0].dw[0] = GIF_SET_TAG(4, 0, 0, 0, GIF_FLG_PACKED, 1);
    pre[0].dw[1] = GIF_REG_AD;
    pre[1].dw[0] = GS_SET_FRAME(frame->address >> 11, frame->width >> 6, frame->psm, passada == 1 ? MASCARA_CORES : frame->mask);
    pre[1].dw[1] = GS_REG_FRAME;
    pre[2].dw[0] = GS_SET_ALPHA(0, 1, 2, 1, SOMBRA_PLANAR_ALFA);
    pre[2].dw[1] = GS_REG_ALPHA;
    pre[3].dw[0] = GS_SET_ZBUF(z->address >> 11, z->zsm, 1);
    pre[3].dw[1] = GS_REG_ZBUF;
    pre[4].dw[0] = passada == 1 ? GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 2) : GS_SET_TEST(0, 0, 0, 0, PLANAR_DATE, 0, 1, 2);
    pre[4].dw[1] = GS_REG_TEST_1;
}

/* a volta: o ZBUF e o TEST de antes (o FRAME já voltou na 2ª passada); eop = 1 quando vai sozinho pela VIF1 (o mesmo
 * cuidado do IniciarVoltaAlfa) */
static void VoltaPlanar(qword_t *v, const zbuffer_t *z, int eop)
{
    v[0].dw[0] = GIF_SET_TAG(2, eop, 0, 0, GIF_FLG_PACKED, 1);
    v[0].dw[1] = GIF_REG_AD;
    v[1].dw[0] = GS_SET_ZBUF(z->address >> 11, z->zsm, z->mask);
    v[1].dw[1] = GS_REG_ZBUF;
    v[2].dw[0] = GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 2);
    v[2].dw[1] = GS_REG_TEST_1;
}

/* as sombras planares que passaram pelo recorte do EE (de ini a ini + n da saída sem textura): as 2 passadas, só com o
 * XYZ de cada vértice (a cor é uma só, a da PRIM: meio qword por vértice e por passada) */
static qword_t *EmitirPlanar(qword_t *q, int ini, int n, const framebuffer_t *frame, const zbuffer_t *z)
{
    prim_t prim = { .type = PRIM_TRIANGLE, .shading = PRIM_SHADE_FLAT, .mapping = DRAW_DISABLE, .fogging = DRAW_DISABLE,
                    .blending = DRAW_ENABLE, .antialiasing = DRAW_DISABLE, .mapping_type = PRIM_MAP_ST, .colorfix = PRIM_UNFIXED };
    for (int passada = PLANAR_1A; passada <= 2; passada++) {
        PrefixoPlanar(q, frame, z, passada);
        q += 5;
        color_t cor = { .r = 0, .g = 0, .b = 0, .a = passada == 1 ? 0 : 0x80, .q = 1.0f };
        u64 *dw = (u64 *)draw_prim_start(q, 0, &prim, &cor);
        for (int i = ini; i < ini + n; i++) *dw++ = s_sxyz[i].xyz;
        if ((u32)dw % 16) *dw++ = 0;
        q = draw_prim_end((qword_t *)dw, 1, DRAW_XYZ_REGLIST);
    }
    VoltaPlanar(q, z, 0);
    return q + 3;
}

/* as 2 passadas pela VU1 de cada sombra inteira na tela (as matrizes ms, os modelos qual): todas as 1ªs, depois todas as
 * 2ªs (onde duas sombras se cruzam, o chão também escurece uma vez só) */
#ifdef PS2_DESENHO_VU1
static void PlanarVu1(MATRIX *ms, const int *qual, int n, const VECTOR *const *pos, const int *nv, const framebuffer_t *frame, const zbuffer_t *z)
{
    static qword_t pre1[5] __attribute__((aligned(16))), pre2[5] __attribute__((aligned(16))), volta[3] __attribute__((aligned(16)));
    PrefixoPlanar(pre1, frame, z, 1);
    PrefixoPlanar(pre2, frame, z, 2);
    VoltaPlanar(volta, z, 1);
    (void)qual;
    Vu1_Mistura(1);
    for (int passada = PLANAR_1A; passada <= 2; passada++)
        for (int k = 0; k < n; k++)
            if (nv[k] >= 3 && Preto(nv[k]))
                Vu1_Objeto(ms[k], pos[k], (const u32(*)[4])(passada == 1 ? s_preto0 : s_preto80), 0, nv[k], passada == 1 ? pre1 : pre2, 5);
    Vu1_Mistura(0);
    Vu1_Direto(volta, 3);
}
#endif

/* a matriz da sombra de uma cópia de um modelo em rp (com o giro): o plano é o chão embaixo dela, SOMBRA_ACIMA acima */
static void MatrizPlanar(MATRIX out, const Mundo *m, VECTOR rp, VECTOR giro, MATRIX world_view)
{
    ChaoCtx c = { m, rp[1], 0 };
    float h = ChaoAbaixo(rp[0], rp[2], &c) + SOMBRA_ACIMA;
    MATRIX lw, s, ls;
    create_local_world(lw, rp, giro);
    Sombra_MatrizPlanar(s, s_planar_luz[0], s_planar_luz[1], s_planar_luz[2], h);
    matrix_multiply(ls, lw, s);
    create_local_screen(out, ls, world_view, ((Mundo *)m)->view_screen);
}

/* N21: o facho de teste bate numa parede a 4 m (a normal para trás) */
static float RaioParedeTeste(const float *de, const float *dir, float max, float *normal)
{
    (void)de;
    (void)dir;
    (void)max;
    normal[0] = normal[1] = 0.0f;
    normal[2] = -1.0f;
    return 4.0f;
}

/* o SOMBRAPLANAR (ponto = 0: a luz de direção) e o LANTERNASOMBRA (ponto = 1, N21: a luz pontual da lanterna) */
static int PlanarTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max, int ponto)
{
    /* 1) a conta: (0,3, 1,7, -0,2) com a luz (0,25, -1, 0,5) cai no plano 0,4 em (0,625, 0,4, 0,45); a luz deitada (1, -0,01,
     * 0) é levantada até dy = -0,2: kx ~ 4,9 (e não 100) */
    MATRIX s;
    VECTOR p = { 0.3f, 1.7f, -0.2f, 1.0f }, o;
    Sombra_MatrizPlanar(s, 0.25f, -1.0f, 0.5f, 0.4f);
    vector_apply(o, p, s);
    int conta = fabsf(o[0] - 0.625f) < 1e-4f && fabsf(o[1] - 0.4f) < 1e-4f && fabsf(o[2] - 0.45f) < 1e-4f && fabsf(o[3] - 1.0f) < 1e-5f;
    Sombra_MatrizPlanar(s, 1.0f, -0.01f, 0.0f, 0.0f);
    float k_deitada = s[4];
    conta = conta && k_deitada > 4.8f && k_deitada < 5.0f;
    int facho = 1;
    if (ponto) {
        /* N21: a luz em (0, 1, 0) e a parede z = 5 (a normal -z): (1, 1, 2,5) cai em (2, 1, 5); no chão (a luz em (0, 4, 0)),
         * (0,5, 2, 0,25) cai em (1, 0, 0,5). E o facho: a lanterna em (0, 0, 0) olhando +z bate na parede de 4 m; uma esfera
         * a 2 m na frente está nele, a 4,5 m (depois da parede), a 3 m para o lado e atrás do peito, não */
        const float l1[3] = { 0, 1, 0 }, p1[3] = { 0, 0, 5 }, n1[3] = { 0, 0, -1 }, l2[3] = { 0, 4, 0 }, p2[3] = { 0, 0, 0 }, n2[3] = { 0, 1, 0 };
        VECTOR a = { 1.0f, 1.0f, 2.5f, 1.0f }, b = { 0.5f, 2.0f, 0.25f, 1.0f };
        Sombra_MatrizPonto(s, l1, p1, n1, 0.0f);
        vector_apply(o, a, s);
        conta = conta && o[3] > 0.0f && fabsf(o[0] / o[3] - 2.0f) < 1e-4f && fabsf(o[1] / o[3] - 1.0f) < 1e-4f && fabsf(o[2] / o[3] - 5.0f) < 1e-4f;
        Sombra_MatrizPonto(s, l2, p2, n2, 0.0f);
        vector_apply(o, b, s);
        conta = conta && o[3] > 0.0f && fabsf(o[0] / o[3] - 1.0f) < 1e-4f && fabsf(o[1] / o[3]) < 1e-4f && fabsf(o[2] / o[3] - 0.5f) < 1e-4f;
        int ligada = Lanterna_Ligada();
        Lanterna_Ligar(1);
        Lanterna_Quadro(0.0f, -LANTERNA_ALTURA, -LANTERNA_FRENTE, 0.0f, 0, -100.0f, RaioParedeTeste);
        float lo[3];
        Lanterna_Origem(lo);
        float frente[3] = { lo[0], lo[1] - 0.4f, lo[2] + 2.0f }, alem[3] = { lo[0], lo[1], lo[2] + 4.5f };
        float lado[3] = { lo[0] + 3.0f, lo[1], lo[2] + 2.0f }, atras[3] = { lo[0], lo[1], lo[2] - 1.0f };
        facho = Lanterna_NoFacho(frente, 0.3f) && !Lanterna_NoFacho(alem, 0.3f) && !Lanterna_NoFacho(lado, 0.3f) &&
                !Lanterna_NoFacho(atras, 0.3f);
        Lanterna_Ligar(ligada);
    }
    /* 2) a tela: uma caixa fechada (x e z de -0,5 a 0,5, y de 1 a 2: 12 triângulos) com a luz (0,25, -1, 0) no plano 0 cai
     * em x de -0,25 a 1,0; a matriz do SOMBRATELA (24 pixels por metro a partir de 500, z para baixo a partir de 132) põe
     * isso em x = 494..524 da linha 132. As faces de cima e de baixo se sobrepõem em x de 0 a 0,75 (500..518). */
    static VECTOR caixa[36] __attribute__((aligned(16)));
    static const int f[6][4] = { { 0, 1, 3, 2 }, { 4, 6, 7, 5 }, { 0, 4, 5, 1 }, { 2, 3, 7, 6 }, { 0, 2, 6, 4 }, { 1, 5, 7, 3 } };
    for (int k = 0; k < 6; k++) {
        static const int t[6] = { 0, 1, 2, 0, 2, 3 };
        for (int v = 0; v < 6; v++) {
            int c = f[k][t[v]];
            caixa[k * 6 + v][0] = (c & 1) ? 0.5f : -0.5f;
            caixa[k * 6 + v][1] = (c & 2) ? 2.0f : 1.0f;
            caixa[k * 6 + v][2] = (c & 4) ? 0.5f : -0.5f;
            caixa[k * 6 + v][3] = 1.0f;
        }
    }
    const float u = 24.0f / 2048.0f;
    MATRIX mt __attribute__((aligned(16))) = { u, 0, 0, 0, 0, 0, 0, 0, 0, -u, 0, 0, (500.0f - 320.0f) / 2048.0f, (224.0f - 132.0f) / 2048.0f, 0.5f, 1.0f };
    MATRIX ms __attribute__((aligned(16)));
    /* N21: pela luz pontual em (0, 4, 0), a caixa cresce no chão: a face de cima (y = 2) dobra (x de -1 a 1, 476..524), a
     * de baixo (y = 1) fica em 4/3 (x de -0,67 a 0,67) */
    const float luz4[3] = { 0, 4, 0 }, zero3[3] = { 0, 0, 0 }, cima3[3] = { 0, 1, 0 };
    if (ponto) Sombra_MatrizPonto(s, luz4, zero3, cima3, 0.0f);
    else Sombra_MatrizPlanar(s, 0.25f, -1.0f, 0.0f, 0.0f);
    matrix_multiply(ms, s, mt);
    static qword_t pac[600] __attribute__((aligned(64)));
    qword_t *q = draw_disable_tests(pac, 0, z);
    rect_t r;
    r.v0.x = 460.0f - 320.0f;
    r.v0.y = 100.0f - 224.0f;
    r.v0.z = 0;
    r.v1.x = 540.0f - 320.0f;
    r.v1.y = 164.0f - 224.0f;
    r.v1.z = 0;
    r.color.r = r.color.g = r.color.b = 100;
    r.color.a = 0x80; /* o alfa da tela com o bit de cima ligado: o DATE deixa a sombra pintar uma vez */
    r.color.q = 1.0f;
    q = draw_rect_filled(q, 0, &r);
    int w = (int)frame->width;
#ifdef PS2_DESENHO_VU1
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    qword_t *fim = q;
    q = draw_enable_tests(q, 0, z);
    q = draw_finish(q);
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    if (!Preto(36)) {
        snprintf(msg, (size_t)max, "sem memoria para as cores da sombra");
        return 0;
    }
    Vu1_Comecar();
    Vu1_Direto(pac, (int)(fim - pac));
    {
        const VECTOR *pos[1] = { caixa };
        const int nv[1] = { 36 }, qual[1] = { 0 };
        PlanarVu1(&ms, qual, 1, pos, nv, frame, z);
    }
    Vu1_Direto(fim, (int)(q - fim));
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    const char *por = "VU1";
#else
    static VECTOR cores[36] __attribute__((aligned(16)));
    for (int v = 0; v < 36; v++)
        for (int e = 0; e < 4; e++) cores[v][e] = 1.0f;
    Saida sem = { s_sxyz, s_srgba, 0, 0, MUNDO_SAIDA_SEM, 0, 0 };
    Recorte_Triangulos(caixa, cores, 0, 36, ms, &sem);
    q = draw_enable_tests(q, 0, z);
    q = EmitirPlanar(q, 0, sem.n, frame, z);
    q = draw_finish(q);
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    dma_wait_fast();
    const char *por = "EE";
#endif
    draw_wait_finish();
    u32 *lido = (u32 *)memalign(64, (size_t)w * 64 * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria para ler a tela");
        return 0;
    }
    Tela_Ler(frame, lido, 0, 100, w, 64);
    int a_fora = -1, a_dentro = -1;
#ifdef PS2_TELA16
    {
        /* o bit de alfa da tela de 16 bits (o que o DATE testa), lido cru */
        static u16 cru[1024] __attribute__((aligned(64)));
        ps2_screenshot(cru, frame->address / 64, 0, 132, frame->width, 1, frame->psm);
        a_fora = cru[488] >> 15;
        a_dentro = cru[509] >> 15;
    }
#endif
    /* a luz de direção: x = 0,375 (as faces de cima e de baixo), -0,125 (só a de baixo e os lados), -0,5 (fora: sem a luz,
     * a sombra estaria aqui) e 1,25 (fora); a pontual (N21): 0 (as duas), 0,83 (só a de cima, crescida), -1,25 e 1,25 (fora) */
    const int px_dobra = ponto ? 500 : 509, px_uma = ponto ? 520 : 497, px_antes = ponto ? 470 : 488;
    int dobra = (int)(lido[32 * w + px_dobra] & 0xFF);
    int uma = (int)(lido[32 * w + px_uma] & 0xFF);
    int antes = (int)(lido[32 * w + px_antes] & 0xFF);
    int depois = (int)(lido[32 * w + 530] & 0xFF);
    int verde = (int)((lido[32 * w + px_dobra] >> 8) & 0xFF);
    free(lido);
#ifdef PS2_TELA16
    const int folga = 12;
#else
    const int folga = 6;
#endif
#ifdef PS2_TELA16
    const int esperado_dobra = 25; /* sem a 1ª passada (DT-107): as duas escurecem duas vezes (a de baixo e os lados) */
#else
    const int esperado_dobra = 50;
#endif
    int ok = conta && facho && abs(dobra - esperado_dobra) <= folga && abs(uma - esperado_dobra) <= folga && abs(verde - dobra) <= folga &&
             abs(antes - 100) <= folga && abs(depois - 100) <= folga;
    snprintf(msg, (size_t)max,
             "%sa conta %s (kx da luz deitada %.2f); a caixa pelo %s sobre o cinza 100: sobreposta %d e simples %d (esperado ~%d nas duas), fora %d e %d%s; o bit A cru (tela 16) fora %d, dentro %d",
             ponto ? (facho ? "a luz pontual da lanterna (o facho separa a esfera da frente da de tras da parede, do lado e de tras do peito); "
                            : "o facho da lanterna ERRADO; ")
                   : "",
             conta ? "certa" : "ERRADA", (double)k_deitada, por, dobra, uma, esperado_dobra, antes, depois,
             esperado_dobra == 25 ? " (tela 16: uma passada so, DT-107)" : "", a_fora, a_dentro);
    return ok;
}

int Mundo_TestePlanarTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max) { return PlanarTela(frame, z, msg, max, 0); }
int Mundo_TesteLanternaSombraTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max) { return PlanarTela(frame, z, msg, max, 1); }

/* ---- a pausa (item 28e) */
static int Dentro(MATRIX m, const float *mn, const float *mx);
static void RwRecorteVarias(MATRIX *ms, int nm, RwModelo *r, Saida *sem, Saida *com);
static qword_t *RwEmitirComTextura(qword_t *q, const RwModelo *r, prim_t *prim, color_t *cor);
/* a caixa inteira dentro da fração f do meio da tela (f = 1: a tela toda) */
static int DentroFracao(MATRIX m, const float *mn, const float *mx, float f)
{
    for (int c = 0; c < 8; c++) {
        VECTOR v = { (c & 1) ? mx[0] : mn[0], (c & 2) ? mx[1] : mn[1], (c & 4) ? mx[2] : mn[2], 1.0f }, h;
        vector_apply(h, v, m);
        float w = h[3] * f;
        if (h[3] <= 0.0f || h[0] > w || h[0] < -w || h[1] > w || h[1] < -w) return 0;
    }
    return 1;
}

/* a matriz do item que gira no meio da tela: a câmera parada na origem; o item centrado, girando em y (um pouco
 * inclinado), na distância em que a caixa dele ocupa até ~45% da tela */
static int MatrizItemPausa(MATRIX ms, const Mundo *m, const RwModelo *r, float angulo)
{
    MATRIX wv, lr, lw;
    VECTOR zero = { 0, 0, 0, 1 }, rot = { 0.35f, angulo, 0, 1 }, c, rc;
    create_world_view(wv, zero, zero);
    for (int e = 0; e < 3; e++) c[e] = 0.5f * (r->min[e] + r->max[e]);
    c[3] = 1.0f;
    create_local_world(lr, zero, rot);
    vector_apply(rc, c, lr);
    float raio = 0.0f;
    for (int e = 0; e < 3; e++) raio += (r->max[e] - r->min[e]) * (r->max[e] - r->min[e]);
    raio = 0.5f * sqrtf(raio);
    if (raio < 1e-3f) return 0;
    /* a frente da câmera: +z ou -z (o que não fica fora da tela) */
    for (int lado = 0; lado < 2; lado++) {
        float d = 2.0f * raio;
        for (int k = 0; k < 24; k++, d *= 1.25f) {
            VECTOR t = { -rc[0], -rc[1], (lado ? -d : d) - rc[2], 1 };
            create_local_world(lw, t, rot);
            create_local_screen(ms, lw, wv, ((Mundo *)m)->view_screen);
            if (Dentro(ms, r->min, r->max) && DentroFracao(ms, r->min, r->max, 0.45f)) return 1;
        }
    }
    return 0;
}

/* a tela da pausa no pacote q: o fundo (a imagem guardada, desfocada e escurecida), o item girando (pelo recorte do
 * EE, com a luz do quadro) e, com textos = 1, o "PAUSA" */
static qword_t *EmitirPausa(qword_t *q, Mundo *m, framebuffer_t *frame, zbuffer_t *z, int item, float angulo, int textos)
{
    q = draw_disable_tests(q, 0, z);
    q = draw_clear(q, 0, 2048.0f - frame->width / 2, 2048.0f - frame->height / 2, frame->width, frame->height, 0, 0, 0);
    q = draw_enable_tests(q, 0, z);
    q = Efeitos_FundoPausa(q, frame, z, PAUSA_ESCURO);
    RwModelo *r = item >= 0 ? Rw_Modelo(item) : 0;
    MATRIX ms;
    if (r && MatrizItemPausa(ms, m, r, angulo)) {
        int orc = OrcamentoPacote(); /* o item da pausa vai no pacote do quadro */
        Saida sem = { s_sxyz, s_srgba, 0, 0, MUNDO_SAIDA_SEM, 0, &orc }, com = { s_cxyz, s_crgba, s_cstq, 0, MUNDO_SAIDA_COM, 0, &orc };
        for (int p = 0; p < r->partes; p++) r->parte[p].saida_n = 0;
        RwRecorteVarias(&ms, 1, r, &sem, &com);
        prim_t prim = { .type = PRIM_TRIANGLE, .shading = PRIM_SHADE_GOURAUD, .mapping = DRAW_DISABLE, .fogging = DRAW_DISABLE,
                        .blending = DRAW_DISABLE, .antialiasing = DRAW_DISABLE, .mapping_type = PRIM_MAP_ST, .colorfix = PRIM_UNFIXED };
        color_t cor = { .r = 0x80, .g = 0x80, .b = 0x80, .a = 0x80, .q = 1.0f };
        if (sem.n > 0) {
            q = draw_prim_start(q, 0, &prim, &cor);
            for (int i = 0; i < sem.n; i++) {
                q->dw[0] = s_srgba[i].rgbaq;
                q->dw[1] = s_sxyz[i].xyz;
                q++;
            }
            q = draw_prim_end(q, 2, DRAW_RGBAQ_REGLIST);
        }
        if (com.n > 0) {
            lod_t lod = { .calculation = LOD_USE_K, .max_level = 0, .mag_filter = LOD_MAG_NEAREST, .min_filter = LOD_MIN_NEAREST, .l = 0, .k = 0.0f };
            texwrap_t wrap = { .horizontal = WRAP_REPEAT, .vertical = WRAP_REPEAT, .minu = 0, .maxu = 0, .minv = 0, .maxv = 0 };
            q = draw_texture_sampling(q, 0, &lod);
            q = draw_texture_wrapping(q, 0, &wrap);
            prim.mapping = DRAW_ENABLE;
            q = RwEmitirComTextura(q, r, &prim, &cor);
        }
        m->tri_ee = sem.n / 3 + com.n / 3;
    }
    if (textos) {
        const char *t1 = "PAUSA", *t2 = "Start: continuar";
        q = Texto_Desenhar(q, ((int)frame->width - Texto_Largura(t1)) / 2, 64, t1, 255, 230, 120);
        q = Texto_Desenhar(q, ((int)frame->width - Texto_Largura(t2)) / 2, (int)frame->height - 64, t2, 200, 200, 200);
        if (Pausa_FotoLigada()) {
            const char *t3 = "Triângulo: modo foto"; /* item 52d */
            q = Texto_Desenhar(q, ((int)frame->width - Texto_Largura(t3)) / 2, (int)frame->height - 44, t3, 170, 170, 200);
        }
    }
    return q;
}

static int DesenharPausa(Mundo *m, packet_t *p, framebuffer_t *frame, zbuffer_t *z)
{
    qword_t *tag = p->data, *q = tag + 1;
    m->tri_vu1 = m->tri_ee = 0;
    q = EmitirPausa(q, m, frame, z, Pausa_QualItem(), Pausa_Angulo(), 1);
    q = draw_finish(q);
#ifdef PS2_DESENHO_VU1
    Vu1_Comecar();
    Vu1_Direto(tag + 1, (int)(q - (tag + 1)));
#endif
    DMATAG_END(tag, (q - p->data) - 1, 0, 0, 0);
    m->ultimo = q - p->data;
    return m->tri_ee;
}

int Mundo_TestePausaTela(Mundo *m, framebuffer_t *frame, zbuffer_t *z, int id, char *msg, int max)
{
    if (!Efeitos_TemPausa()) {
        snprintf(msg, (size_t)max, "a imagem pequena (a do bloom) nao coube na VRAM");
        return 0;
    }
    static qword_t pac[3000] __attribute__((aligned(64)));
    int w = (int)frame->width, h = (int)frame->height;
    u32 *lido = (u32 *)memalign(64, (size_t)w * 4 * 2);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria para ler a tela");
        return 0;
    }
    int fundo_e = 0, fundo_d = 0, fundo_eg = 0, fundo_dg = 0, meio = 0;
    u32 soma[2] = { 0, 0 }, antes_e = 0, antes_d = 0, cru_e = 0, fundo_meio = 0, cubo_meio = 0;
    const char *por = "EE";
    for (int passo = 0; passo < 4; passo++) {
        qword_t *q = pac;
        if (passo == 0) {
            /* a tela de teste: vermelho (200, 0, 0) à esquerda, verde (0, 200, 0) à direita; e a captura */
            q = draw_disable_tests(q, 0, z);
            for (int lado = 0; lado < 2; lado++) {
                rect_t rt;
                rt.v0.x = lado ? 0.0f : -(float)(w / 2);
                rt.v0.y = -(float)(h / 2);
                rt.v0.z = 0;
                rt.v1.x = lado ? (float)(w / 2) : 0.0f;
                rt.v1.y = (float)(h / 2);
                rt.v1.z = 0;
                rt.color.r = lado ? 0 : 200;
                rt.color.g = lado ? 200 : 0;
                rt.color.b = 0;
                rt.color.a = 0x80;
                rt.color.q = 1.0f;
                q = draw_rect_filled(q, 0, &rt);
            }
            q = draw_enable_tests(q, 0, z);
            q = Efeitos_CapturarPausa(q, frame, z);
        } else
            q = EmitirPausa(q, m, frame, z, passo == 1 ? -1 : id, passo == 3 ? 0.8f : 0.0f, 0); /* 1: só o fundo; 2 e 3: o cubo */
        q = draw_finish(q);
#ifdef PS2_DESENHO_VU1
        PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
        q++;
        Vu1_Comecar();
        Vu1_Direto(pac, (int)(q - pac));
        Vu1_Enviar();
        dma_channel_wait(DMA_CHANNEL_VIF1, 0);
        por = "VU1";
#else
        FlushCache(0);
        dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
        dma_wait_fast();
#endif
        draw_wait_finish();
        if (passo == 0) {
            Tela_Ler(frame, lido, 0, 60, w, 1);
            antes_e = lido[80];
            antes_d = lido[w - 80];
            continue;
        }
        /* a linha 60 (o fundo, longe do item) e a do meio */
        Tela_Ler(frame, lido, 0, 60, w, 1);
        Tela_Ler(frame, lido + w, 0, h / 2, w, 1);
        if (passo == 1) {
            cru_e = lido[80];
            fundo_meio = lido[w + w / 2] & 0xFFFFFF;
            fundo_e = (int)(lido[80] & 0xFF);
            fundo_eg = (int)((lido[80] >> 8) & 0xFF);
            fundo_d = (int)((lido[w - 80] >> 8) & 0xFF);
            fundo_dg = (int)(lido[w - 80] & 0xFF);
            continue;
        }
        if (passo == 2) {
            u32 c = lido[w + w / 2];
            cubo_meio = c & 0xFFFFFF;
            meio = (int)(c & 0xFF) + (int)((c >> 8) & 0xFF) + (int)((c >> 16) & 0xFF);
        }
        for (int x = w / 2 - 60; x < w / 2 + 60; x++) soma[passo - 2] += (lido[w + x] & 0xFFFFFF) * (u32)(x + 1);
    }
    free(lido);
    /* o fundo: 200 * 80/128 = 125 (a borda do bilinear não chega a x = 80); o cubo cobre o meio (não é o fundo de nenhuma
     * das metades) e a linha do meio muda com o ângulo */
    int esperado = 200 * PAUSA_ESCURO / 128;
#ifdef PS2_TELA16
    const int folga = 14;
#else
    const int folga = 8;
#endif
    int ok = abs(fundo_e - esperado) <= folga && fundo_eg <= folga && abs(fundo_d - esperado) <= folga && fundo_dg <= folga && cubo_meio != fundo_meio &&
             soma[0] != soma[1];
    snprintf(msg, (size_t)max, "pelo %s: o fundo guardado e escurecido %d e %d (esperado ~%d), o meio com o cubo (%d) e diferente girado %s (antes %06x e %06x, depois %06x)",
             por, fundo_e, fundo_d, esperado, meio, soma[0] != soma[1] ? "sim" : "NAO", (unsigned)(antes_e & 0xFFFFFF), (unsigned)(antes_d & 0xFFFFFF),
             (unsigned)(cru_e & 0xFFFFFF));
    return ok;
}

int Mundo_TesteLodTela(Mundo *m, framebuffer_t *frame, zbuffer_t *z, char *msg, int max)
{
    /* a escolha do nível pela distância, com a projeção de verdade da câmera: uma caixa de raio 1 m (lados de 2/sqrt(3))
     * a d metros dá raio * escala / d pixels */
    Pedaco pd;
    memset(&pd, 0, sizeof pd);
    for (int e = 0; e < 3; e++) {
        pd.min[e] = -0.57735027f;
        pd.max[e] = 0.57735027f;
    }
    pd.lod_n[1] = pd.lod_n[2] = 3;
    float esc = fabsf(m->view_screen[0]) * 2048.0f;
    const float cam_perto[3] = { 0, 0, -esc / 100.0f }, cam_meio[3] = { 0, 0, -esc / 20.0f }, cam_longe[3] = { 0, 0, -esc / 5.0f };
    int n0 = NivelLod(m, &pd, cam_perto), n1 = NivelLod(m, &pd, cam_meio), n2 = NivelLod(m, &pd, cam_longe);
    pd.lod_n[2] = 0; /* sem o nível 2: cai para o 1 */
    int n2b = NivelLod(m, &pd, cam_longe);
    /* a grade densa (16x16 quadrados de 1 unidade, em degradê) e a versão do nível 2, desenhadas lado a lado: a 1ª com o
     * canto em (100, 100) e a 2ª em (200, 100), 3 pixels por unidade */
    enum { G = 16, NV = G * G * 6 };
    VECTOR *pos = (VECTOR *)memalign(64, NV * sizeof(VECTOR)), *red = (VECTOR *)memalign(64, NV * sizeof(VECTOR));
    VECTOR *cor = (VECTOR *)memalign(64, NV * sizeof(VECTOR)), *cor2 = (VECTOR *)memalign(64, NV * sizeof(VECTOR));
    int *origem = (int *)malloc(NV * sizeof(int));
    u32 *lido = (u32 *)memalign(64, (size_t)frame->width * 64 * 4);
    int ok = 0;
    if (!pos || !red || !cor || !cor2 || !origem || !lido) {
        snprintf(msg, (size_t)max, "sem memoria");
        goto fim;
    }
    int n = 0;
    for (int j = 0; j < G; j++)
        for (int i = 0; i < G; i++) {
            const int q[6][2] = { { 0, 0 }, { 1, 0 }, { 1, 1 }, { 0, 0 }, { 1, 1 }, { 0, 1 } };
            for (int k = 0; k < 6; k++, n++) {
                pos[n][0] = (float)(i + q[k][0]);
                pos[n][1] = 0.0f;
                pos[n][2] = (float)(j + q[k][1]);
                pos[n][3] = 1.0f;
                cor[n][0] = 0.4f + 0.02f * pos[n][0];
                cor[n][1] = 0.6f;
                cor[n][2] = 0.3f + 0.02f * pos[n][2];
                cor[n][3] = 1.0f;
            }
        }
    int nr = Lod_Reduzir(pos, NV, (float)G * LOD_CELULA_2, red, origem, NV);
    if (nr <= 0) {
        snprintf(msg, (size_t)max, "a grade nao foi reduzida");
        goto fim;
    }
    for (int j = 0; j < nr; j++) memcpy(cor2[j], cor[origem[j]], sizeof(VECTOR));
    const float u = 3.0f / 2048.0f;
    MATRIX ma __attribute__((aligned(16))) = { u, 0, 0, 0, 0, 0, 0, 0, 0, -u, 0, 0, (100.0f - 320.0f) / 2048.0f, (224.0f - 100.0f) / 2048.0f, 0.5f, 1.0f };
    MATRIX mb __attribute__((aligned(16)));
    memcpy(mb, ma, sizeof(MATRIX));
    mb[12] = (200.0f - 320.0f) / 2048.0f;
    static qword_t pac[64] __attribute__((aligned(64)));
    qword_t *q = draw_disable_tests(pac, 0, z);
#ifdef PS2_DESENHO_VU1
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    qword_t *fim_a = q;
    q = draw_enable_tests(q, 0, z);
    q = draw_finish(q);
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    u32(*ci)[4] = (u32(*)[4])memalign(64, NV * 16), (*ci2)[4] = (u32(*)[4])memalign(64, NV * 16);
    VECTOR *nrm = (VECTOR *)memalign(64, NV * sizeof(VECTOR));
    if (!ci || !ci2 || !nrm) {
        free(ci);
        free(ci2);
        free(nrm);
        snprintf(msg, (size_t)max, "sem memoria");
        goto fim;
    }
    CoresInteiras(ci, cor, NV);
    CoresInteiras(ci2, cor2, nr);
    for (int i = 0; i < NV; i++) {
        nrm[i][0] = nrm[i][2] = nrm[i][3] = 0.0f;
        nrm[i][1] = 1.0f;
    }
    Vu1_Comecar();
    Vu1_Direto(pac, (int)(fim_a - pac));
    Vu1_ObjetoLuz(ma, pos, (const u32(*)[4])ci, 0, nrm, NV, 0, 0);
    Vu1_ObjetoLuz(mb, red, (const u32(*)[4])ci2, 0, nrm, nr, 0, 0);
    Vu1_Direto(fim_a, (int)(q - fim_a));
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    free(ci);
    free(ci2);
    free(nrm);
    const char *por = "VU1";
#else
    static xyz_t sx[2 * NV + 64] __attribute__((aligned(16)));
    static color_t sc[2 * NV + 64] __attribute__((aligned(16)));
    Saida s = { sx, sc, 0, 0, 2 * NV + 64, 0, 0 };
    Recorte_Triangulos(pos, cor, 0, NV, ma, &s);
    int na = s.n;
    Recorte_Triangulos(red, cor2, 0, nr, mb, &s);
    q = draw_enable_tests(q, 0, z);
    prim_t prim = { .type = PRIM_TRIANGLE, .shading = PRIM_SHADE_GOURAUD, .mapping = DRAW_DISABLE, .fogging = DRAW_DISABLE,
                    .blending = DRAW_DISABLE, .antialiasing = DRAW_DISABLE, .mapping_type = PRIM_MAP_ST, .colorfix = PRIM_UNFIXED };
    color_t c0 = { .r = 0x80, .g = 0x80, .b = 0x80, .a = 0x80, .q = 1.0f };
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    dma_wait_fast();
    (void)na;
    /* os vértices (pacotes de até 2000) e o FINISH */
    static qword_t vp[2100] __attribute__((aligned(64)));
    for (int ini = 0; ini < s.n; ini += 1998) {
        int cnt = s.n - ini < 1998 ? s.n - ini : 1998;
        qword_t *w = draw_prim_start(vp, 0, &prim, &c0);
        for (int i = ini; i < ini + cnt; i++) {
            w->dw[0] = sc[i].rgbaq;
            w->dw[1] = sx[i].xyz;
            w++;
        }
        w = draw_prim_end(w, 2, DRAW_RGBAQ_REGLIST);
        if (ini + cnt >= s.n) w = draw_finish(w);
        FlushCache(0);
        dma_channel_send_normal(DMA_CHANNEL_GIF, vp, w - vp, 0, 0);
        dma_wait_fast();
    }
    const char *por = "EE";
#endif
    draw_wait_finish();
    int w = (int)frame->width;
    Tela_Ler(frame, lido, 0, 100, w, 64);
    /* as duas grades ocupam 48x48 pixels: a cobertura (o verde 0x4C da cor) e a cor média em cada uma */
    int cob[2] = { 0, 0 };
    long soma[2][3] = { { 0, 0, 0 }, { 0, 0, 0 } };
    for (int y = 0; y < 48; y++)
        for (int x = 0; x < 48; x++)
            for (int k = 0; k < 2; k++) {
                u32 v = lido[y * w + (k ? 200 : 100) + x];
                int g = (int)((v >> 8) & 0xFF);
                if (g >= 70 && g <= 84) {
                    cob[k]++;
                    for (int c = 0; c < 3; c++) soma[k][c] += (long)((v >> (8 * c)) & 0xFF);
                }
            }
    int dif_cor = 0;
    for (int c = 0; c < 3 && cob[0] > 0 && cob[1] > 0; c++) {
        int d = (int)(soma[0][c] / cob[0]) - (int)(soma[1][c] / cob[1]);
        if (d < 0) d = -d;
        if (d > dif_cor) dif_cor = d;
    }
    ok = n0 == 0 && n1 == 1 && n2 == 2 && n2b == 1 && cob[0] > 2000 && cob[1] * 100 >= cob[0] * 90 && cob[1] * 100 <= cob[0] * 102 && dif_cor <= 6;
    snprintf(msg, (size_t)max, "nivel pela distancia: %d/%d/%d (sem o 2: %d); grade de %d tri e o nivel 2 de %d pelo %s: %d e %d pixels, cor media a %d",
             n0, n1, n2, n2b, NV / 3, nr / 3, por, cob[0], cob[1], dif_cor);
fim:
    free(pos);
    free(red);
    free(cor);
    free(cor2);
    free(origem);
    free(lido);
    return ok;
}

int Mundo_TesteAguaTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max)
{
    /* uma água de 4 x 2 m (16 x 8 quadrados) vista de cima: x -> 32 pixels por metro a partir de 300, z -> 32 para baixo a
     * partir da linha 100 (o y não conta); lida da tela: a cor de água e a cor mudando com as ondas */
    Agua a;
    Agua_Padrao(&a, 0.0f, 0.0f, 4.0f, 2.0f, 0.0f);
    a.colunas = 16;
    a.fileiras = 8;
    const float u = 32.0f / 2048.0f, tempo = 0.9f;
    MATRIX mt __attribute__((aligned(16))) = { u, 0, 0, 0, 0, 0, 0, 0, 0, -u, 0, 0, (300.0f - 320.0f) / 2048.0f, (224.0f - 100.0f) / 2048.0f, 0.5f, 1.0f };
    static qword_t pac[64] __attribute__((aligned(64)));
    qword_t *q = draw_disable_tests(pac, 0, z);
#ifdef PS2_DESENHO_VU1
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    qword_t *fim = q;
    q = draw_enable_tests(q, 0, z);
    q = draw_finish(q);
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    Vu1_Comecar();
    Vu1_Direto(pac, (int)(fim - pac));
    Vu1_Agua(mt, &a, tempo, 0, 0);
    Vu1_Direto(fim, (int)(q - fim));
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    const char *por = "VU1";
#else
    enum { NV = 16 * 8 * 6 };
    static VECTOR pos[NV] __attribute__((aligned(16))), cor[NV] __attribute__((aligned(16)));
    static xyz_t sx[NV * 2] __attribute__((aligned(16)));
    static color_t sc[NV * 2] __attribute__((aligned(16)));
    int nv = Agua_Malha(&a, tempo, pos, cor, NV);
    Saida s = { sx, sc, 0, 0, NV * 2, 0, 0 };
    Recorte_Triangulos(pos, cor, 0, nv, mt, &s);
    q = draw_enable_tests(q, 0, z);
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    dma_wait_fast();
    static qword_t vp[NV * 2 + 16] __attribute__((aligned(64)));
    prim_t prim = { .type = PRIM_TRIANGLE, .shading = PRIM_SHADE_GOURAUD, .mapping = DRAW_DISABLE, .fogging = DRAW_DISABLE,
                    .blending = DRAW_DISABLE, .antialiasing = DRAW_DISABLE, .mapping_type = PRIM_MAP_ST, .colorfix = PRIM_UNFIXED };
    color_t c0 = { .r = 0x80, .g = 0x80, .b = 0x80, .a = 0x80, .q = 1.0f };
    qword_t *w = draw_prim_start(vp, 0, &prim, &c0);
    for (int i = 0; i < s.n; i++) {
        w->dw[0] = sc[i].rgbaq;
        w->dw[1] = sx[i].xyz;
        w++;
    }
    w = draw_prim_end(w, 2, DRAW_RGBAQ_REGLIST);
    w = draw_finish(w);
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, vp, w - vp, 0, 0);
    dma_wait_fast();
    const char *por = "EE";
#endif
    draw_wait_finish();
    int lw = (int)frame->width;
    u32 *lido = (u32 *)memalign(64, (size_t)lw * 64 * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria");
        return 0;
    }
    Tela_Ler(frame, lido, 0, 100, lw, 64);
    /* dentro (x 300..427, y 100..163): azul maior que o vermelho; o azul varia com as ondas */
    int agua = 0, total = 0, bmin = 255, bmax = 0;
    for (int y = 0; y < 63; y++)
        for (int x = 300; x < 427; x++) {
            u32 v = lido[y * lw + x];
            int r = (int)(v & 0xFF), b = (int)((v >> 16) & 0xFF);
            total++;
            if (b > r + 40) agua++;
            if (b < bmin) bmin = b;
            if (b > bmax) bmax = b;
        }
    free(lido);
    snprintf(msg, (size_t)max, "agua de 16x8 quadrados pelo %s: %d de %d pixels com a cor de agua; o azul entre %d e %d (as ondas)", por, agua, total, bmin, bmax);
    return agua * 100 >= total * 95 && bmax - bmin >= 20;
}

/* P25 (14/11/2026), AGUAZTEST: a água pelo EmitirAguaEE (o caminho do jogo) na frente e, depois dela, um quadrado
 * vermelho opaco atrás (Z menor: o teste é o GEQUAL). Transparente, a água não grava o Z e o vermelho aparece; opaca,
 * grava e o vermelho fica escondido. Lido da tela pelo Tela_Ler. */
int Mundo_TesteAguaZ(framebuffer_t *frame, zbuffer_t *z, char *msg, int max)
{
    Agua antes = s_agua;
    static qword_t pac[160] __attribute__((aligned(64)));
    static qword_t volta[2] __attribute__((aligned(16)));
    volta[0].dw[0] = GIF_SET_TAG(1, 1, 0, 0, GIF_FLG_PACKED, 1);
    volta[0].dw[1] = GIF_REG_AD;
    volta[1].dw[0] = GS_SET_ZBUF(z->address >> 11, z->zsm, z->mask);
    volta[1].dw[1] = GS_REG_ZBUF;
    const int ox = 2048 - (int)frame->width / 2, oy = 2048 - (int)frame->height / 2;
    const int cx[6] = { 300, 400, 300, 400, 400, 300 }, cy[6] = { 100, 100, 164, 100, 164, 164 };
    int lw = (int)frame->width, vermelho[2] = { 0, 0 }, total = 0;
    u32 *lido = (u32 *)memalign(64, (size_t)lw * 64 * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria");
        return 0;
    }
    for (int modo = 0; modo < 2; modo++) {
        s_agua.ativa = 1;
        s_agua.cor[3] = modo == 0 ? 64.0f : 128.0f; /* 0: transparente; 1: opaca */
        for (int i = 0; i < 6; i++) {
            s_sxyz[i].xyz = GS_SET_XYZ((u32)(ox + cx[i]) << 4, (u32)(oy + cy[i]) << 4, 0x8000u);
            s_srgba[i].rgbaq = GS_SET_RGBAQ(0x20, 0x40, 0xC0, 0x40, 0x3F800000);
        }
        qword_t *q = draw_disable_tests(pac, 0, z);
        q = draw_clear(q, 0, (float)ox, (float)oy, frame->width, frame->height, 0, 0, 0);
        q = draw_enable_tests(q, 0, z);
        q = EmitirAguaEE(q, 0, 6, z, volta);
        prim_t prim = { .type = PRIM_TRIANGLE, .shading = PRIM_SHADE_FLAT, .mapping = DRAW_DISABLE, .fogging = DRAW_DISABLE,
                        .blending = DRAW_DISABLE, .antialiasing = DRAW_DISABLE, .mapping_type = PRIM_MAP_ST, .colorfix = PRIM_UNFIXED };
        color_t c0 = { .r = 0xFF, .g = 0x00, .b = 0x00, .a = 0x80, .q = 1.0f };
        q = draw_prim_start(q, 0, &prim, &c0);
        for (int i = 0; i < 6; i++) {
            q->dw[0] = GS_SET_RGBAQ(0xFF, 0x00, 0x00, 0x80, 0x3F800000);
            q->dw[1] = GS_SET_XYZ((u32)(ox + cx[i]) << 4, (u32)(oy + cy[i]) << 4, 0x4000u);
            q++;
        }
        q = draw_prim_end(q, 2, DRAW_RGBAQ_REGLIST);
        q = draw_finish(q);
        FlushCache(0);
        dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
        dma_wait_fast();
        draw_wait_finish();
        Tela_Ler(frame, lido, 0, 100, lw, 64);
        total = 0;
        for (int y = 10; y < 54; y++)
            for (int x = 310; x < 390; x++) {
                u32 v = lido[y * lw + x];
                total++;
                if ((v & 0xFF) > 200 && ((v >> 16) & 0xFF) < 60) vermelho[modo]++;
            }
    }
    free(lido);
    s_agua = antes;
    snprintf(msg, (size_t)max, "o quadrado vermelho atras da agua, desenhado depois dela: transparente %d de %d pixels vermelhos (a agua nao gravou o Z), opaca %d (gravou)",
             vermelho[0], total, vermelho[1]);
    return vermelho[0] * 100 >= total * 95 && vermelho[1] == 0;
}

int Mundo_TesteSombra(Mundo *m, char *msg, int max)
{
    /* a geometria: no chão plano (y = 0) e com o cubo (a caixa 0): o meio sobe para o topo dele */
    int erros = 0;
    float mn[3], mx[3];
    Sombra_Montar(s_spos, s_sst, 5.0f, 5.0f, 0.5f, 0, 0, mn, mx);
    for (int v = 0; v < SOMBRA_VERTS; v++)
        if (fabsf(s_spos[v][1] - SOMBRA_ACIMA) > 1e-5f) erros++;
    if (fabsf(mn[0] - 4.5f) > 1e-5f || fabsf(mx[2] - 5.5f) > 1e-5f || s_sst[0][0] != 0.0f || s_sst[2][0] != 0.25f) erros++;
    const Caixa *cubo = &m->caixas[0];
    ChaoCtx c = { m, cubo->max[1] + 0.5f, 1 }; /* o chão plano do teste, não o relevo do projeto (DT-110) */
    float topo = ChaoAbaixo(0.0f, 0.0f, &c), longe = ChaoAbaixo(5.0f, -5.0f, &c);
    Sombra_Montar(s_spos, s_sst, 0.0f, 0.0f, 0.5f, ChaoAbaixo, &c, mn, mx);
    if (fabsf(topo - cubo->max[1]) > 1e-4f || fabsf(mx[1] - (cubo->max[1] + SOMBRA_ACIMA)) > 1e-4f) erros++;
    float r0 = Sombra_Raio(0.45f, 0.0f), r10 = Sombra_Raio(0.45f, 10.0f);
    if (fabsf(r0 - 0.45f) > 1e-5f || fabsf(r10 - 0.18f) > 1e-5f) erros++;
    snprintf(msg, (size_t)max, "grade de %d vertices no chao (+%.2f m); sobre o cubo o chao e %.2f m (o topo), longe %.2f m; raio %.2f no chao e %.2f a 10 m",
             SOMBRA_VERTS, (double)SOMBRA_ACIMA, (double)topo, (double)longe, (double)r0, (double)r10);
    return erros == 0;
}

int Mundo_TesteOclusao(framebuffer_t *frame, zbuffer_t *z, char *msg, int max)
{
    int erros = 0;
    /* as corridas de 6 vértices: 1 sem mudança, 2 com fator (metade; o rebote vermelho 128, 32, 32), 3 sem mudança */
    static const unsigned char corr[] = { 1, 2, 64, 64, 64, 128, 32, 32, 3, 0 };
    VECTOR cor[6] __attribute__((aligned(16)));
    for (int v = 0; v < 6; v++) {
        for (int e = 0; e < 3; e++) cor[v][e] = 100.0f / 128.0f;
        cor[v][3] = 1.0f;
    }
    int escuros = Mundo_OclusaoAplicar(cor, 6, corr, (int)sizeof corr);
    const float b = 100.0f / 128.0f;
    erros += escuros != 2;
    erros += fabsf(cor[0][0] - b) > 1e-6f || fabsf(cor[5][2] - b) > 1e-6f;
    erros += fabsf(cor[1][0] - b * 0.5f) > 1e-6f || fabsf(cor[1][2] - b * 0.5f) > 1e-6f;
    erros += fabsf(cor[2][0] - b) > 1e-6f || fabsf(cor[2][1] - b * 0.25f) > 1e-6f;
    /* as mesmas corridas na grade do terreno (DT-200): os neutros em 128 e os 2 com o fator, nos vértices 1 e 2 */
    unsigned char grade[6 * 3];
    int na_grade = Mundo_OclusaoGrade(grade, 6, corr, (int)sizeof corr);
    int grade_ok = na_grade == 2 && grade[0] == 128 && grade[3] == 64 && grade[5] == 64 && grade[6] == 128 && grade[7] == 32 && grade[8] == 32 &&
                   grade[9] == 128 && grade[17] == 128;
    erros += !grade_ok;
    /* o achar: o lugar com 1 cm de folga sim, 5 cm não, outra sala não, outro número de vértices não */
    static const Ps2OclusaoIa tab[2] = { { "casa", "mesa", 1.0f, 0.0f, 2.0f, 0.5f, 1.0f, 6, sizeof corr, corr, 0u, 0, 0, 0, 0 },
                                         { "ilha", "mesa", 1.0f, 0.0f, 2.0f, 0.5f, 1.0f, 6, sizeof corr, corr, 0u, 0, 0, 0, 0 } };
    int achou = Mundo_OclusaoAchar(tab, 2, "casa", "mesa", 6, 1.005f, 0.0f, 2.0f, 0.5f, 1.0f) == &tab[0];
    int longe = Mundo_OclusaoAchar(tab, 2, "casa", "mesa", 6, 1.05f, 0.0f, 2.0f, 0.5f, 1.0f) == 0;
    int outra = Mundo_OclusaoAchar(tab, 2, "porao", "mesa", 6, 1.0f, 0.0f, 2.0f, 0.5f, 1.0f) == 0;
    int verts = Mundo_OclusaoAchar(tab, 2, "ilha", "mesa", 9, 1.0f, 0.0f, 2.0f, 0.5f, 1.0f) == 0;
    erros += !achou + !longe + !outra + !verts;
    /* a tela: três retângulos com as cores inteiras dos vértices (a conta do CoresInteiras), lidos de volta da VRAM:
     * x = 400..439 sem mudança (100), 440..479 o escuro (50), 480..519 o rebote (100, 25, 25), nas linhas 100..163 */
    static qword_t pac[64] __attribute__((aligned(64)));
    qword_t *q = draw_disable_tests(pac, 0, z);
    const int quais[3] = { 0, 1, 2 };
    for (int k = 0; k < 3; k++) {
        rect_t r;
        r.v0.x = 400.0f + 40.0f * (float)k - 320.0f;
        r.v0.y = 100.0f - 224.0f;
        r.v0.z = 0;
        r.v1.x = 440.0f + 40.0f * (float)k - 320.0f;
        r.v1.y = 164.0f - 224.0f;
        r.v1.z = 0;
        r.color.r = (u8)(u32)(cor[quais[k]][0] * 128.0f);
        r.color.g = (u8)(u32)(cor[quais[k]][1] * 128.0f);
        r.color.b = (u8)(u32)(cor[quais[k]][2] * 128.0f);
        r.color.a = 0x80;
        r.color.q = 1.0f;
        q = draw_rect_filled(q, 0, &r);
    }
    q = draw_enable_tests(q, 0, z);
    q = draw_finish(q);
#ifdef PS2_DESENHO_VU1
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    Vu1_Comecar();
    Vu1_Direto(pac, (int)(q - pac));
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
#else
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    dma_wait_fast();
#endif
    draw_wait_finish();
    int w = (int)frame->width;
    u32 *lido = (u32 *)memalign(64, (size_t)w * 64 * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria para ler a tela");
        return 0;
    }
    Tela_Ler(frame, lido, 0, 100, w, 64);
    u32 pa = lido[32 * w + 420], pb = lido[32 * w + 460], pc = lido[32 * w + 500];
    free(lido);
    int a = (int)(pa & 0xFF), bb = (int)(pb & 0xFF), cr = (int)(pc & 0xFF), cg = (int)((pc >> 8) & 0xFF);
#ifdef PS2_TELA16
    const int folga = 12;
#else
    const int folga = 3;
#endif
    int tela = abs(a - 100) <= folga && abs(bb - 50) <= folga && abs(cr - 100) <= folga && abs(cg - 25) <= folga;
    erros += !tela;
    snprintf(msg, (size_t)max, "%d vertices com fator (2), na grade do terreno %d (2) %s, achar 1 cm %s, 5 cm %s, outra sala %s; lido da tela: sem mudanca %d (100), escuro %d (50), rebote %d,%d (100,25)",
             escuros, na_grade, grade_ok ? "certa" : "ERRADA", achou ? "sim" : "NAO", longe ? "nao" : "SIM", outra ? "nao" : "SIM", a, bb, cr, cg);
    return erros == 0;
}

int Mundo_TesteSombraTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max)
{
    if (s_sombra_tex < 0) {
        snprintf(msg, (size_t)max, "a textura da sombra nao coube na VRAM");
        return 0;
    }
    /* um retângulo cinza (100) em x = 460..540, y = 100..163 e a sombra de raio 1 em (500, 132): a matriz põe x da grade
     * em 24 pixels por metro a partir de 500 e z em 24 pixels por metro para baixo a partir de 132 (o y não conta) */
    Sombra_Montar(s_spos, s_sst, 0.0f, 0.0f, 1.0f, 0, 0, 0, 0);
    const float u = 24.0f / 2048.0f;
    MATRIX mt __attribute__((aligned(16))) = { u, 0, 0, 0, 0, 0, 0, 0, 0, -u, 0, 0, (500.0f - 320.0f) / 2048.0f, (224.0f - 132.0f) / 2048.0f, 0.5f, 1.0f };
    static qword_t pac[600] __attribute__((aligned(64)));
    static qword_t volta[2] __attribute__((aligned(16)));
    volta[0].dw[0] = GIF_SET_TAG(1, 1, 0, 0, GIF_FLG_PACKED, 1);
    volta[0].dw[1] = GIF_REG_AD;
    volta[1].dw[0] = GS_SET_ZBUF(z->address >> 11, z->zsm, z->mask);
    volta[1].dw[1] = GS_REG_ZBUF;
    qword_t *q = draw_disable_tests(pac, 0, z);
    rect_t r;
    r.v0.x = 460.0f - 320.0f;
    r.v0.y = 100.0f - 224.0f;
    r.v0.z = 0;
    r.v1.x = 540.0f - 320.0f;
    r.v1.y = 164.0f - 224.0f;
    r.v1.z = 0;
    r.color.r = r.color.g = r.color.b = 100;
    r.color.a = 0x80;
    r.color.q = 1.0f;
    q = draw_rect_filled(q, 0, &r);
    int w = (int)frame->width;
#ifdef PS2_DESENHO_VU1
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    qword_t *fim = q;
    q = draw_enable_tests(q, 0, z);
    q = draw_finish(q);
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    static qword_t pre[5] __attribute__((aligned(16)));
    PrefixoSombra(pre, z);
    for (int v = 0; v < SOMBRA_VERTS; v++)
        for (int e = 0; e < 4; e++) s_scor_i[v][e] = 0x80;
    Vu1_Comecar();
    Vu1_Direto(pac, (int)(fim - pac));
    Vu1_Mistura(1);
    Vu1_Objeto(mt, s_spos, (const u32(*)[4])s_scor_i, s_sst, SOMBRA_VERTS, pre, 5);
    Vu1_Mistura(0);
    Vu1_Direto(volta, 2);
    Vu1_Direto(fim, (int)(q - fim));
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    const char *por = "VU1";
#else
    /* pelo recorte do EE (a saída com textura do quadro ainda não está em uso: o teste roda antes do laço) */
    Saida s = { s_cxyz, s_crgba, s_cstq, 0, MUNDO_SAIDA_COM, 0, 0 };
    for (int v = 0; v < SOMBRA_VERTS; v++)
        for (int e = 0; e < 4; e++) s_scor[v][e] = 1.0f;
    Recorte_Triangulos(s_spos, s_scor, s_sst, SOMBRA_VERTS, mt, &s);
    q = draw_enable_tests(q, 0, z);
    q = EmitirSombra(q, 0, s.n, z, volta);
    q = draw_finish(q);
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    dma_wait_fast();
    const char *por = "EE";
#endif
    draw_wait_finish();
    u32 *lido = (u32 *)memalign(64, (size_t)w * 64 * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria para ler a tela");
        return 0;
    }
    Tela_Ler(frame, lido, 0, 100, w, 64);
    /* o meio: 100 * (1 - ~79/128) = ~38; um pixel fora da sombra e dentro do retângulo (x = 532): 100 */
    int meio = (int)(lido[32 * w + 500] & 0xFF), fora = (int)(lido[32 * w + 532] & 0xFF), meio_g = (int)((lido[32 * w + 500] >> 8) & 0xFF);
    int raio_m = (int)(lido[32 * w + 512] & 0xFF); /* a meio raio: entre os dois */
    free(lido);
#ifdef PS2_TELA16
    const int folga = 12;
#else
    const int folga = 6;
#endif
    int ok = abs(meio - 38) <= folga && abs(meio_g - meio) <= folga && abs(fora - 100) <= folga && raio_m > meio && raio_m < fora;
    snprintf(msg, (size_t)max, "a sombra pelo %s sobre o cinza 100: meio %d (esperado ~38), meio raio %d, fora %d", por, meio, raio_m, fora);
    return ok;
}

/* CONTORNOTELA (item 55, E1; DT-225): na tela de verdade, sobre um fundo cinza, dois pares de quadrados: um vermelho de 40
 * pixels (o corpo, mais perto) e o "casco" preto de 50 atrás dele pela entrada SkinCasco da VU1. No par de cima (linha
 * 140) o casco vai com o f que guarda a volta dos triângulos dele (as faces de trás): o vermelho fica inteiro, o anel de 5
 * pixels em volta fica preto e o fundo fora dele, cinza. No de baixo (linha 200) o f é o contrário (as faces da frente,
 * descartadas): o anel fica cinza. Vale na tela de 32 e na de 16 bits (não depende mais do alfa da tela). CONTORNOTEST: o
 * casco do 1º ator = a ligação + a normal x a espessura, o lado das faces da malha e o descarte do EE igual ao da VU1. */
int Mundo_TesteContornoTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max)
{
#if defined(PS2_DESENHO_VU1)
    static VECTOR quad[2][6] __attribute__((aligned(16)));
    static u32 cor[2][6][4] __attribute__((aligned(16))), skin[6][4] __attribute__((aligned(16)));
    static VECTOR pal[1][4] __attribute__((aligned(16))) = { { { 1, 0, 0, 0 }, { 0, 1, 0, 0 }, { 0, 0, 1, 0 }, { 0, 0, 0, 1 } } };
    const float lados[2] = { 20.0f, 25.0f }, um = 1.0f, nada = 0.0f;
    for (int k = 0; k < 2; k++) {
        float l = lados[k];
        const float v[6][2] = { { -l, -l }, { l, -l }, { l, l }, { -l, -l }, { l, l }, { -l, l } };
        for (int i = 0; i < 6; i++) {
            quad[k][i][0] = v[i][0];
            quad[k][i][1] = v[i][1];
            quad[k][i][2] = 0.0f;
            quad[k][i][3] = 1.0f;
            cor[k][i][0] = k ? 0 : 200;
            cor[k][i][1] = cor[k][i][2] = 0;
            cor[k][i][3] = 0x80;
        }
    }
    for (int i = 0; i < 6; i++) {
        skin[i][0] = skin[i][1] = VU1_PALETA;
        memcpy(&skin[i][2], &um, 4);
        memcpy(&skin[i][3], &nada, 4);
    }
    /* o corpo com z = 0,5 e o casco com z = 0,4 (atrás: o teste de Z é o "maior ou igual"); o par de cima em (480, 140), o
     * de baixo em (480, 200) */
    const float u = 1.0f / 2048.0f;
    MATRIX mc[2] __attribute__((aligned(16))), mk[2] __attribute__((aligned(16)));
    const float ys[2] = { 140.0f, 200.0f };
    for (int p = 0; p < 2; p++) {
        const float a[16] = { u, 0, 0, 0, 0, u, 0, 0, 0, 0, 0, 0, (480.0f - 320.0f) / 2048.0f, (224.0f - ys[p]) / 2048.0f, 0.5f, 1.0f };
        memcpy(mc[p], a, sizeof a);
        memcpy(mk[p], a, sizeof a);
        mk[p][14] = 0.4f;
    }
    /* o lado na tela do 1º triângulo do casco (o 2º tem a mesma volta): f = -lado guarda, f = +lado descarta */
    float tl[3][2];
    for (int i = 0; i < 3; i++) {
        tl[i][0] = quad[1][i][0] * u * 2048.0f;
        tl[i][1] = quad[1][i][1] * u * -2048.0f;
    }
    float lado = (tl[1][0] - tl[0][0]) * (tl[2][1] - tl[0][1]) - (tl[1][1] - tl[0][1]) * (tl[2][0] - tl[0][0]);
    float fs[2] = { lado > 0.0f ? -1.0f : 1.0f, lado > 0.0f ? 1.0f : -1.0f };
    static qword_t pac[64] __attribute__((aligned(64)));
    qword_t *q = draw_disable_tests(pac, 0, z);
    rect_t r;
    r.v0.x = 420.0f - 320.0f;
    r.v0.y = 100.0f - 224.0f;
    r.v0.z = 0;
    r.v1.x = 540.0f - 320.0f;
    r.v1.y = 240.0f - 224.0f;
    r.v1.z = 0;
    r.color.r = r.color.g = r.color.b = 100;
    r.color.a = 0x80;
    r.color.q = 1.0f;
    q = draw_rect_filled(q, 0, &r);
    q = draw_enable_tests(q, 0, z);
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    Vu1_Comecar();
    Vu1_Direto(pac, (int)(q - pac));
    Vu1_Paleta((const VECTOR(*)[4])pal, 1);
    for (int p = 0; p < 2; p++) {
        Vu1_Objeto(mc[p], quad[0], (const u32(*)[4])cor[0], 0, 6, 0, 0);
        Vu1_ObjetoSkinCasco(mk[p], quad[1], (const u32(*)[4])cor[1], (const u32(*)[4])skin, 6, fs[p], 0, 0);
    }
    /* o fim do desenho (o draw_wait_finish espera por ele; antes ele vinha no pacote do alfa zerado, que saiu) */
    static qword_t fim[4] __attribute__((aligned(64)));
    qword_t *qf = draw_finish(fim);
    PACK_GIFTAG(qf, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    qf++;
    Vu1_Direto(fim, (int)(qf - fim));
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    draw_wait_finish();
    int w = (int)frame->width;
    u32 *lido = (u32 *)memalign(64, (size_t)w * 64 * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria para ler a tela");
        return 0;
    }
    const int xs[6] = { 480, 470, 457, 503, 450, 510 };
    int rr[2][6], gg[2][6];
    for (int p = 0; p < 2; p++) {
        Tela_Ler(frame, lido, 0, (int)ys[p] - 32, w, 64); /* a linha do par é a 32 */
        const u32 *ln = lido + 32 * w;
        for (int k = 0; k < 6; k++) {
            rr[p][k] = (int)(ln[xs[k]] & 0xFF);
            gg[p][k] = (int)((ln[xs[k]] >> 8) & 0xFF);
        }
    }
    free(lido);
    const int folga = 8; /* a tela de 16 bits guarda 5 bits por canal */
    int ok = 1;
    for (int p = 0; p < 2; p++) {
        ok &= abs(rr[p][0] - 200) <= folga && abs(rr[p][1] - 200) <= folga && gg[p][0] <= folga; /* o corpo inteiro */
        ok &= abs(rr[p][4] - 100) <= folga && abs(rr[p][5] - 100) <= folga;                       /* o fundo */
    }
    int anel = rr[0][2] <= folga && rr[0][3] <= folga && gg[0][2] <= folga;
    int sem_anel = abs(rr[1][2] - 100) <= folga && abs(rr[1][3] - 100) <= folga;
    snprintf(msg, (size_t)max,
             "as faces de tras do casco (linha 140): o corpo %d e %d (vermelho 200), o anel %d e %d (preto), o fundo %d e %d (cinza 100); as da frente "
             "(linha 200, descartadas): o anel %d e %d (cinza)",
             rr[0][0], rr[0][1], rr[0][2], rr[0][3], rr[0][4], rr[0][5], rr[1][2], rr[1][3]);
    return ok && anel && sem_anel;
#else
    (void)frame;
    (void)z;
    snprintf(msg, (size_t)max, "o contorno e do desenho pela VU1");
    return -1;
#endif
}

int Mundo_TesteContorno(char *msg, int max)
{
    int t = -1;
    for (int k = 0; k < g_AtoresIaCount && k < ATORES_MAX && t < 0; k++)
        if (s_atipo[k].pronto) t = k;
    if (t < 0) {
        snprintf(msg, (size_t)max, "o jogo nao tem atores");
        return -1;
    }
    int ja = s_atipo[t].contorno > 0.0f;
    float esp_antes = s_atipo[t].contorno;
    if (!Mundo_AtorContorno(t, 0.02f, 0, 0, 0)) {
        snprintf(msg, (size_t)max, "sem memoria para o casco do ator %d", t);
        return 0;
    }
    const PersIa *p = g_AtoresIa[t].p;
    float pior = 0.0f;
    int ruins = 0;
    for (int i = 0; i < p->verts; i++) {
        float dx = s_atipo[t].casco[i][0] - s_atipo[t].bind[i][0], dy = s_atipo[t].casco[i][1] - s_atipo[t].bind[i][1],
              dz = s_atipo[t].casco[i][2] - s_atipo[t].bind[i][2];
        float d = fabsf(sqrtf(dx * dx + dy * dy + dz * dz) - 0.02f);
        if (d > pior) pior = d;
        ruins += d > 0.001f;
    }
    int cor_ok = s_atipo[t].casco_cor[0][0] == 0 && s_atipo[t].casco_cor[0][3] == 0x80;
    /* (DT-225) o descarte: o casco na frente de uma câmera de teste (a mesma tela do jogo), a 4 m (do lado em que o w fica
     * positivo); cada triângulo pela conta do recorte do EE (D * s > 0) e pela da VU1 (o produto vetorial na tela * f > 0,
     * f = -s): os dois iguais; e os descartados são os que olham para a câmera pela normal suave (a maioria) */
    const AtorTipo *a = &s_atipo[t];
    MATRIX vs, ident, lw, ls;
    create_view_screen(vs, 4.0f / 3.0f, -3.0f, 3.0f, -3.0f, 3.0f, 1.0f, 2000.0f);
    matrix_unit(ident);
    VECTOR rot = { 0, 0.6f, 0, 1 }, lugar = { 0, -1.0f, 4.0f, 1 };
    for (int tent = 0; tent < 2; tent++) {
        lugar[2] = tent ? -4.0f : 4.0f;
        create_local_world(lw, lugar, rot);
        create_local_screen(ls, lw, ident, vs);
        if (ls[3] * 0.0f + ls[7] * 1.0f + ls[11] * 0.0f + ls[15] > 0.0f) break;
    }
    float s = SinalCasco(a, ls), f = -s;
    /* o centro da câmera no espaço do ator: B C = -t (as linhas x, y e w) */
    float B[3][3] = { { ls[0], ls[4], ls[8] }, { ls[1], ls[5], ls[9] }, { ls[3], ls[7], ls[11] } }, tv[3] = { -ls[12], -ls[13], -ls[15] }, C[3];
    float det = B[0][0] * (B[1][1] * B[2][2] - B[1][2] * B[2][1]) - B[0][1] * (B[1][0] * B[2][2] - B[1][2] * B[2][0]) +
                B[0][2] * (B[1][0] * B[2][1] - B[1][1] * B[2][0]);
    for (int c = 0; c < 3; c++) {
        float M[3][3];
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++) M[i][j] = j == c ? tv[i] : B[i][j];
        C[c] = (M[0][0] * (M[1][1] * M[2][2] - M[1][2] * M[2][1]) - M[0][1] * (M[1][0] * M[2][2] - M[1][2] * M[2][0]) +
                M[0][2] * (M[1][0] * M[2][1] - M[1][1] * M[2][0])) / det;
    }
    int tris = 0, iguais = 0, descartados = 0, olham = 0;
    for (int i = 0; i + 2 < p->verts; i += 3) {
        VECTOR h[3];
        int atras = 0;
        for (int k = 0; k < 3; k++) {
            vector_apply(h[k], a->casco[i + k], ls);
            atras |= !(h[k][3] > 0.0f);
        }
        if (atras) continue;
        float D = h[0][0] * (h[1][1] * h[2][3] - h[1][3] * h[2][1]) - h[0][1] * (h[1][0] * h[2][3] - h[1][3] * h[2][0]) +
                  h[0][3] * (h[1][0] * h[2][1] - h[1][1] * h[2][0]);
        float sx[3], sy[3];
        for (int k = 0; k < 3; k++) {
            sx[k] = h[k][0] / h[k][3] * 2048.0f;
            sy[k] = h[k][1] / h[k][3] * -2048.0f;
        }
        float c = (sx[1] - sx[0]) * (sy[2] - sy[0]) - (sy[1] - sy[0]) * (sx[2] - sx[0]);
        if (D == 0.0f || c == 0.0f) continue;
        int ee = D * s > 0.0f, vu = c * f > 0.0f;
        tris++;
        iguais += ee == vu;
        if (!ee) continue;
        descartados++;
        float nx = 0, ny = 0, nz = 0;
        for (int k = 0; k < 3; k++) {
            nx += a->nrm[i + k][0];
            ny += a->nrm[i + k][1];
            nz += a->nrm[i + k][2];
        }
        olham += nx * (C[0] - a->casco[i][0]) + ny * (C[1] - a->casco[i][1]) + nz * (C[2] - a->casco[i][2]) > 0.0f;
    }
    int lado = a->casco_lado, concordam = a->casco_concordam, votos = a->casco_tris;
    Mundo_AtorContorno(t, ja ? esp_antes : 0.0f, 0, 0, 0);
    int descarte_ok = tris > 0 && iguais == tris && descartados > tris / 5 && descartados < tris * 4 / 5 && olham * 10 >= descartados * 9;
    snprintf(msg, (size_t)max,
             "o casco do ator %s: %d vertices a 2 cm da ligacao pela normal (o pior %.4f m fora; %d fora de 1 mm); a cor solida %d; o lado das faces %+d (%d de %d "
             "triangulos); o descarte do EE igual ao da VU1 em %d de %d, %d descartados, %d deles olhando para a camera",
             g_AtoresIa[t].nome ? g_AtoresIa[t].nome : "?", p->verts, (double)pior, ruins, cor_ok, lado, concordam, votos, iguais, tris, descartados, olham);
    return ruins == 0 && cor_ok && descarte_ok && concordam * 10 >= votos * 9;
}


#ifdef PS2_DESENHO_VU1
/* o prefixo do reflexo (GIFTAG A+D, TEX0 do mapa, TEX1 bilinear, CLAMP preso na borda, ALPHA Cd + Cs * força / 128 e o
 * ZBUF sem gravar) e o que volta depois (o ZBUF, o CLAMP repetindo, o TEX1 sem filtro e o ALPHA da mistura comum) */
static void PrefixoReflexo(qword_t *pre, const zbuffer_t *z, int forca)
{
    pre[0].dw[0] = GIF_SET_TAG(5, 0, 0, 0, GIF_FLG_PACKED, 1);
    pre[0].dw[1] = GIF_REG_AD;
    pre[1].dw[0] = GS_SET_TEX0(s_refl_tex >> 6, 1, GS_PSM_32, 6, 6, 0, 0, 0, 0, 0, 0, 0);
    pre[1].dw[1] = GS_REG_TEX0;
    pre[2].dw[0] = GS_SET_TEX1(0, 0, 1, 1, 0, 0, 0);
    pre[2].dw[1] = GS_REG_TEX1;
    pre[3].dw[0] = GS_SET_CLAMP(1, 1, 0, 0, 0, 0);
    pre[3].dw[1] = GS_REG_CLAMP;
    pre[4].dw[0] = GS_SET_ALPHA(0, 2, 2, 1, forca); /* (Cs - 0) * FIX + Cd */
    pre[4].dw[1] = GS_REG_ALPHA;
    pre[5].dw[0] = GS_SET_ZBUF(z->address >> 11, z->zsm, 1);
    pre[5].dw[1] = GS_REG_ZBUF;
}

static void VoltaReflexo(qword_t *volta, const zbuffer_t *z)
{
    volta[0].dw[0] = GIF_SET_TAG(4, 1, 0, 0, GIF_FLG_PACKED, 1);
    volta[0].dw[1] = GIF_REG_AD;
    volta[1].dw[0] = GS_SET_ZBUF(z->address >> 11, z->zsm, z->mask);
    volta[1].dw[1] = GS_REG_ZBUF;
    volta[2].dw[0] = GS_SET_CLAMP(0, 0, 0, 0, 0, 0);
    volta[2].dw[1] = GS_REG_CLAMP;
    volta[3].dw[0] = GS_SET_TEX1(1, 0, 0, 0, 0, 0, 0);
    volta[3].dw[1] = GS_REG_TEX1;
    volta[4].dw[0] = GS_SET_ALPHA(0, 1, 0, 1, 0);
    volta[4].dw[1] = GS_REG_ALPHA;
}

#endif

int Mundo_Reflexo(int objeto, int forca)
{
    int f = forca < 0 ? 0 : (forca > 128 ? 128 : forca);
    if (s_posicionado) { /* o número é o do objeto posicionado (item 49a) */
        if (objeto < 0 || objeto >= MUNDO_COLOCADOS || !s_col[objeto].usado) return 0;
        s_col[objeto].reflexo = f;
        for (int k = 0; k < s_n_ped; k++)
            if (s_ped[k].colocado == objeto) s_ped[k].reflexo = f;
        return 1;
    }
    if (objeto < 0 || objeto >= s_n_ped) return 0;
    s_ped[objeto].reflexo = f;
    return 1;
}

int Mundo_TesteReflexoTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max)
{
#ifndef PS2_DESENHO_VU1
    (void)frame;
    (void)z;
    snprintf(msg, (size_t)max, "o reflexo e feito na VU1 da engine");
    return -1;
#else
    if (s_refl_tex < 0) {
        snprintf(msg, (size_t)max, "o mapa do reflexo nao coube na VRAM");
        return 0;
    }
    /* um quadrado cinza 60 de 80x80 px em (460..540, 92..172) pela VU1 (gravando o Z) e o reflexo dele por cima, com a
     * normal (0; 0,707; 0,707) e a vista sem giro: S = 0,5 e T = 0,146, o céu chapado do mapa (150, 180, 230); força 64:
     * 60 + metade do céu = (135, 150, 175). Fora do quadrado, o fundo preto não muda. */
    static VECTOR pos[6] __attribute__((aligned(16))) = { { -1, -1, 0, 1 }, { 1, -1, 0, 1 }, { 1, 1, 0, 1 }, { -1, -1, 0, 1 }, { 1, 1, 0, 1 }, { -1, 1, 0, 1 } };
    static VECTOR nrm[6] __attribute__((aligned(16)));
    static u32 cinza[6][4] __attribute__((aligned(16)));
    for (int v = 0; v < 6; v++) {
        nrm[v][0] = 0.0f;
        nrm[v][1] = nrm[v][2] = 0.70710678f;
        nrm[v][3] = 0.0f;
        cinza[v][0] = cinza[v][1] = cinza[v][2] = 60;
        cinza[v][3] = 0x80;
    }
    const float u = 40.0f / 2048.0f;
    MATRIX mt __attribute__((aligned(16))) = { u, 0, 0, 0, 0, u, 0, 0, 0, 0, 0, 0, (500.0f - 320.0f) / 2048.0f, (224.0f - 132.0f) / 2048.0f, 0.5f, 1.0f };
    MATRIX vista __attribute__((aligned(16))) = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };
    static qword_t pac[64] __attribute__((aligned(64)));
    static qword_t pre[6] __attribute__((aligned(16))), volta[5] __attribute__((aligned(16)));
    PrefixoReflexo(pre, z, 64);
    VoltaReflexo(volta, z);
    qword_t *q = draw_disable_tests(pac, 0, z);
    rect_t r;
    r.v0.x = 440.0f - 320.0f;
    r.v0.y = 80.0f - 224.0f;
    r.v0.z = 0;
    r.v1.x = 560.0f - 320.0f;
    r.v1.y = 184.0f - 224.0f;
    r.v1.z = 0;
    r.color.r = r.color.g = r.color.b = 0;
    r.color.a = 0x80;
    r.color.q = 1.0f;
    q = draw_rect_filled(q, 0, &r);
    q = draw_enable_tests(q, 0, z);
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    qword_t *fim = q;
    q = draw_finish(q);
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    Vu1_Comecar();
    Vu1_Direto(pac, (int)(fim - pac));
    Vu1_Objeto(mt, pos, (const u32(*)[4])cinza, 0, 6, 0, 0);
    Vu1_Reflexo(mt, vista, pos, 0, nrm, 6, pre, 6, 0);
    Vu1_Direto(volta, 5);
    Vu1_Direto(fim, (int)(q - fim));
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    draw_wait_finish();
    int w = (int)frame->width;
    u32 *lido = (u32 *)memalign(64, (size_t)w * 64 * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria para ler a tela");
        return 0;
    }
    Tela_Ler(frame, lido, 0, 100, w, 64);
    u32 meio = lido[32 * w + 500] & 0xFFFFFF, fora = lido[32 * w + 450] & 0xFFFFFF;
    free(lido);
#ifdef PS2_TELA16
    const int folga = 10;
#else
    const int folga = 4;
#endif
    static const int esp[3] = { 135, 150, 175 };
    int pior = 0;
    for (int c = 0; c < 3; c++) {
        int d = abs((int)((meio >> (8 * c)) & 0xFF) - esp[c]);
        if (d > pior) pior = d;
    }
    snprintf(msg, (size_t)max, "reflexo pela VU1 sobre o cinza 60 (forca 64): o meio %06X (esperado AF9687, a %d dele), fora %06X (preto)",
             (unsigned)meio, pior, (unsigned)fora);
    return pior <= folga && fora == 0;
#endif
}

int Mundo_TesteLuzMapa(framebuffer_t *frame, zbuffer_t *z, char *msg, int max)
{
#ifndef PS2_DESENHO_VU1
    (void)frame;
    (void)z;
    snprintf(msg, (size_t)max, "o lightmap e feito na VU1 da engine");
    return -1;
#else
    /* F54: um quadrado cinza 100 de 80x80 px em (460..540, 92..172) pela VU1 (gravando o Z) e o 2º passe do lightmap pelo
     * mesmo prefixo dos objetos, com um mapa de 16x16: a metade esquerda 64 (0,5) e a direita 192 (1,5): 50 e 150. */
    static unsigned char tex[16 * 16] __attribute__((aligned(64)));
    static u32 pal[256] __attribute__((aligned(64)));
    for (int i = 0; i < 16 * 16; i++) tex[i] = (i % 16) < 8 ? 64 : 192;
    LuzMapaClut(pal);
    int t = graph_vram_allocate(64, 16, GS_PSM_8, GRAPH_ALIGN_BLOCK);
    int c = t >= 0 ? graph_vram_allocate(16, 16, GS_PSM_32, GRAPH_ALIGN_BLOCK) : -1;
    if (c < 0) {
        if (t >= 0) graph_vram_free(t);
        snprintf(msg, (size_t)max, "a textura do teste nao coube na VRAM");
        return 0;
    }
    Enviar(tex, 16, 16, GS_PSM_8, t, 64);
    Enviar(pal, 16, 16, GS_PSM_32, c, 64);
    static VECTOR pos[6] __attribute__((aligned(16))) = { { -1, -1, 0, 1 }, { 1, -1, 0, 1 }, { 1, 1, 0, 1 }, { -1, -1, 0, 1 }, { 1, 1, 0, 1 }, { -1, 1, 0, 1 } };
    static VECTOR st[6] __attribute__((aligned(16)));
    static u32 cinza[6][4] __attribute__((aligned(16)));
    for (int v = 0; v < 6; v++) {
        st[v][0] = (pos[v][0] + 1.0f) * 0.5f;
        st[v][1] = (pos[v][1] + 1.0f) * 0.5f;
        st[v][2] = 0.0f;
        st[v][3] = 1.0f;
        cinza[v][0] = cinza[v][1] = cinza[v][2] = 100;
        cinza[v][3] = 0x80;
    }
    const float u = 40.0f / 2048.0f;
    MATRIX mt __attribute__((aligned(16))) = { u, 0, 0, 0, 0, u, 0, 0, 0, 0, 0, 0, (500.0f - 320.0f) / 2048.0f, (224.0f - 132.0f) / 2048.0f, 0.5f, 1.0f };
    static qword_t pac[64] __attribute__((aligned(64)));
    static qword_t pre[6] __attribute__((aligned(16))), volta[5] __attribute__((aligned(16)));
    PrefixoLuzMapa(pre, t, c, 4, 1, GS_SET_ZBUF(z->address >> 11, z->zsm, 1));
    VoltaReflexo(volta, z);
    qword_t *q = draw_disable_tests(pac, 0, z);
    rect_t r;
    r.v0.x = 440.0f - 320.0f;
    r.v0.y = 80.0f - 224.0f;
    r.v0.z = 0;
    r.v1.x = 560.0f - 320.0f;
    r.v1.y = 184.0f - 224.0f;
    r.v1.z = 0;
    r.color.r = r.color.g = r.color.b = 0;
    r.color.a = 0x80;
    r.color.q = 1.0f;
    q = draw_rect_filled(q, 0, &r);
    q = draw_enable_tests(q, 0, z);
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    qword_t *fim = q;
    q = draw_finish(q);
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    Vu1_Comecar();
    Vu1_Direto(pac, (int)(fim - pac));
    Vu1_Objeto(mt, pos, (const u32(*)[4])cinza, 0, 6, 0, 0);
    Vu1_Mistura(1);
    Vu1_Objeto(mt, pos, (const u32(*)[4])cinza, (const VECTOR *)st, 6, pre, 6);
    Vu1_Mistura(0);
    Vu1_Direto(volta, 5);
    Vu1_Direto(fim, (int)(q - fim));
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    draw_wait_finish();
    graph_vram_free(c);
    graph_vram_free(t);
    int w = (int)frame->width;
    u32 *lido = (u32 *)memalign(64, (size_t)w * 64 * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria para ler a tela");
        return 0;
    }
    Tela_Ler(frame, lido, 0, 100, w, 64);
    u32 esq = lido[32 * w + 470] & 0xFFFFFF, dir = lido[32 * w + 530] & 0xFFFFFF, fora = lido[32 * w + 450] & 0xFFFFFF;
    free(lido);
#ifdef PS2_TELA16
    const int folga = 10;
#else
    const int folga = 4;
#endif
    int pior = 0;
    for (int k = 0; k < 3; k++) {
        int d1 = abs((int)((esq >> (8 * k)) & 0xFF) - 50), d2 = abs((int)((dir >> (8 * k)) & 0xFF) - 150);
        if (d1 > pior) pior = d1;
        if (d2 > pior) pior = d2;
    }
    snprintf(msg, (size_t)max, "2o passe Cd*As pela VU1 sobre o cinza 100: o lado 0,5 %06X (esperado 323232), o lado 1,5 %06X (969696), a %d; fora %06X (preto)",
             (unsigned)esq, (unsigned)dir, pior, (unsigned)fora);
    return pior <= folga && fora == 0;
#endif
}

int Mundo_TesteCascas(framebuffer_t *frame, zbuffer_t *z, char *msg, int max)
{
#ifndef PS2_DESENHO_VU1
    (void)frame;
    (void)z;
    snprintf(msg, (size_t)max, "as cascas sao feitas na VU1 da engine");
    return -1;
#else
    /* F39: um quadrado de 80x80 px em (460..540, 92..172) pela VU1 com o prefixo da casca 2 de 3 (a CLUT do meio: cinza
     * 0x64; o alfa maior que 64: metade dos texels do ruído) sobre o fundo preto: 40 a 60% dos pixels acesos, todos 0x64 */
    if (!CascasVram()) {
        snprintf(msg, (size_t)max, "a textura das cascas nao coube na VRAM");
        return 0;
    }
    static VECTOR pos[6] __attribute__((aligned(16))) = { { -1, -1, 0, 1 }, { 1, -1, 0, 1 }, { 1, 1, 0, 1 }, { -1, -1, 0, 1 }, { 1, 1, 0, 1 }, { -1, 1, 0, 1 } };
    static VECTOR st[6] __attribute__((aligned(16)));
    static u32 branco[6][4] __attribute__((aligned(16)));
    for (int v = 0; v < 6; v++) {
        st[v][0] = (pos[v][0] + 1.0f) * 0.5f;
        st[v][1] = (pos[v][1] + 1.0f) * 0.5f;
        st[v][2] = 0.0f;
        st[v][3] = 1.0f;
        branco[v][0] = branco[v][1] = branco[v][2] = branco[v][3] = 0x80;
    }
    const float u = 40.0f / 2048.0f;
    MATRIX mt __attribute__((aligned(16))) = { u, 0, 0, 0, 0, u, 0, 0, 0, 0, 0, 0, (500.0f - 320.0f) / 2048.0f, (224.0f - 132.0f) / 2048.0f, 0.5f, 1.0f };
    static qword_t pac[64] __attribute__((aligned(64)));
    static qword_t pre[3] __attribute__((aligned(16))), volta[2] __attribute__((aligned(16)));
    PrefixoCasca(pre, 2, 3);
    volta[0].dw[0] = GIF_SET_TAG(1, 1, 0, 0, GIF_FLG_PACKED, 1);
    volta[0].dw[1] = GIF_REG_AD;
    volta[1].dw[0] = GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 2);
    volta[1].dw[1] = GS_REG_TEST_1;
    qword_t *q = draw_disable_tests(pac, 0, z);
    rect_t r;
    r.v0.x = 440.0f - 320.0f;
    r.v0.y = 80.0f - 224.0f;
    r.v0.z = 0;
    r.v1.x = 560.0f - 320.0f;
    r.v1.y = 184.0f - 224.0f;
    r.v1.z = 0;
    r.color.r = r.color.g = r.color.b = 0;
    r.color.a = 0x80;
    r.color.q = 1.0f;
    q = draw_rect_filled(q, 0, &r);
    q = draw_enable_tests(q, 0, z);
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    qword_t *fim = q;
    q = draw_finish(q);
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    Vu1_Comecar();
    Vu1_Direto(pac, (int)(fim - pac));
    Vu1_Objeto(mt, pos, (const u32(*)[4])branco, (const VECTOR *)st, 6, pre, 3);
    Vu1_Direto(volta, 2);
    Vu1_Direto(fim, (int)(q - fim));
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    draw_wait_finish();
    int w = (int)frame->width;
    u32 *lido = (u32 *)memalign(64, (size_t)w * 64 * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria para ler a tela");
        return 0;
    }
    Tela_Ler(frame, lido, 0, 100, w, 64);
#ifdef PS2_TELA16
    const int folga = 10;
#else
    const int folga = 4;
#endif
    int acesos = 0, total = 0, pior = 0;
    for (int y = 8; y < 56; y++)
        for (int x = 470; x < 530; x++) {
            u32 p = lido[y * w + x] & 0xFFFFFF;
            total++;
            if (!p) continue;
            acesos++;
            for (int k = 0; k < 3; k++) {
                int d = abs((int)((p >> (8 * k)) & 0xFF) - 0x64);
                if (d > pior) pior = d;
            }
        }
    u32 fora = lido[32 * w + 450] & 0xFFFFFF;
    free(lido);
    int pct = total ? acesos * 100 / total : 0;
    snprintf(msg, (size_t)max, "casca 2 de 3 (alfa > 64) pela VU1: %d%% dos pixels acesos (esperado 40..60), a cor a %d de 646464; fora %06X (preto)", pct,
             pior, (unsigned)fora);
    return pct >= 40 && pct <= 60 && pior <= folga && fora == 0;
#endif
}

/* o teste de volta depois das partes com alfa: só o Z (GEQUAL) */
static qword_t s_volta_alfa[2] __attribute__((aligned(16)));

/* eop = 1 quando vai sozinho pela VIF1 (DIRECT): sem o fim de pacote, o GIF esperaria o resto pelo PATH2 e a VU1 não
 * entregaria o lote seguinte (trava no PCSX2 e no console); 0 dentro do pacote do EE, que continua */
static void IniciarVoltaAlfa(int eop)
{
    s_volta_alfa[0].dw[0] = GIF_SET_TAG(1, eop, 0, 0, GIF_FLG_PACKED, 1);
    s_volta_alfa[0].dw[1] = GIF_REG_AD;
    s_volta_alfa[1].dw[0] = GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 2);
    s_volta_alfa[1].dw[1] = GS_REG_TEST_1;
}

#ifdef PS2_DESENHO_VU1
/* um modelo RenderWare pela VU1: uma chamada por parte (com a textura dela, se tem; a com alfa liga o teste de alfa no
 * prefixo e o desliga depois). As cópias (o instancing) chamam de novo com outra matriz: os vértices são os mesmos (REF). */
static void RwVu1(MATRIX ms, const RwModelo *r)
{
    for (int p = 0; p < r->partes; p++) {
        const RwParte *pt = &r->parte[p];
        const RwTextura *tx = Rw_Textura(pt->tex);
        if (pt->n < 3) continue;
        if (tx && tx->alfa) {
            IniciarVoltaAlfa(1);
            Vu1_ObjetoLuz(ms, r->pos + pt->ini, (const u32(*)[4])(r->cor_i + pt->ini), r->st + pt->ini, r->nrm + pt->ini, pt->n, tx->pre_alfa, 3);
            Vu1_Direto(s_volta_alfa, 2);
        } else if (tx) Vu1_ObjetoLuz(ms, r->pos + pt->ini, (const u32(*)[4])(r->cor_i + pt->ini), r->st + pt->ini, r->nrm + pt->ini, pt->n, tx->tex0, 2);
        else Vu1_ObjetoLuz(ms, r->pos + pt->ini, (const u32(*)[4])(r->cor_i + pt->ini), 0, r->nrm + pt->ini, pt->n, 0, 0);
    }
}
#endif

/* um modelo RenderWare pelo recorte do EE, em nm matrizes (as cópias): parte por parte, todas as cópias da parte em
 * sequência (a saída com textura de cada parte fica contínua: um TEX0 só para todas), o resto na sem */
static void RwRecorteVarias(MATRIX *ms, int nm, RwModelo *r, Saida *sem, Saida *com)
{
    Luz_Cores(r->cor_luz, r->cor, r->nrm, r->n);
    for (int p = 0; p < r->partes; p++) {
        RwParte *pt = &r->parte[p];
        if (Rw_Textura(pt->tex)) {
            if (pt->saida_n == 0) pt->saida_ini = com->n;
            for (int k = 0; k < nm; k++) Recorte_Triangulos(r->pos + pt->ini, r->cor_luz + pt->ini, r->st + pt->ini, pt->n, ms[k], com);
            pt->saida_n = com->n - pt->saida_ini;
        } else
            for (int k = 0; k < nm; k++) Recorte_Triangulos(r->pos + pt->ini, r->cor_luz + pt->ini, 0, pt->n, ms[k], sem);
    }
}


/* as partes com textura que o recorte do EE pôs na saída com textura, cada uma com o TEX0 dela */
static qword_t *RwEmitirComTextura(qword_t *q, const RwModelo *r, prim_t *prim, color_t *cor)
{
    for (int p = 0; p < r->partes; p++) {
        const RwParte *pt = &r->parte[p];
        const RwTextura *tx = Rw_Textura(pt->tex);
        if (!tx || pt->saida_n <= 0) continue;
        q = draw_texturebuffer(q, 0, (texbuffer_t *)&tx->tex, (clutbuffer_t *)&tx->clut);
        if (tx->alfa) {
            /* o teste de alfa desta parte (o mesmo do prefixo da VU1) */
            q->dw[0] = GIF_SET_TAG(1, 0, 0, 0, GIF_FLG_PACKED, 1);
            q->dw[1] = GIF_REG_AD;
            q++;
            q->dw[0] = GS_SET_TEST(1, 5, 0x40, 0, 0, 0, 1, 2);
            q->dw[1] = GS_REG_TEST_1;
            q++;
        }
        u64 *dw = (u64 *)draw_prim_start(q, 0, prim, cor);
        for (int i = pt->saida_ini; i < pt->saida_ini + pt->saida_n; i++) {
            *dw++ = s_crgba[i].rgbaq;
            *dw++ = s_cstq[i].uv;
            *dw++ = s_cxyz[i].xyz;
        }
        if ((u32)dw % 16) *dw++ = 0;
        q = draw_prim_end((qword_t *)dw, 3, DRAW_STQ_REGLIST);
        if (tx->alfa) {
            IniciarVoltaAlfa(0);
            *q++ = s_volta_alfa[0];
            *q++ = s_volta_alfa[1];
        }
    }
    return q;
}

/* desenha um modelo RenderWare de teste com a matriz mt (o mesmo caminho do jogo: VU1 ou o recorte do EE), por cima de
 * um fundo preto de 160x80 em (420..580, 92..172), e lê a faixa 100..163 da tela para lido (w x 64) */
static const char *RwTesteDesenharVarias(framebuffer_t *frame, zbuffer_t *z, RwModelo *r, MATRIX *mts, int nm, u32 *lido, int y_ler);

static const char *RwTesteDesenhar(framebuffer_t *frame, zbuffer_t *z, RwModelo *r, MATRIX mt, u32 *lido)
{
    return RwTesteDesenharVarias(frame, z, r, (MATRIX *)mt, 1, lido, 100);
}

static const char *RwTesteDesenharVarias(framebuffer_t *frame, zbuffer_t *z, RwModelo *r, MATRIX *mts, int nm, u32 *lido, int y_ler)
{
    static qword_t pac[1200] __attribute__((aligned(64)));
    qword_t *q = draw_disable_tests(pac, 0, z);
    rect_t fundo;
    fundo.v0.x = 420.0f - 320.0f;
    fundo.v0.y = (y_ler == 100 ? 92.0f : (float)y_ler - 8.0f) - 224.0f;
    fundo.v0.z = 0;
    fundo.v1.x = 580.0f - 320.0f;
    fundo.v1.y = (y_ler == 100 ? 172.0f : (float)y_ler + 72.0f) - 224.0f;
    fundo.v1.z = 0;
    fundo.color.r = fundo.color.g = fundo.color.b = 0;
    fundo.color.a = 0x80;
    fundo.color.q = 1.0f;
    q = draw_rect_filled(q, 0, &fundo);
    q = draw_enable_tests(q, 0, z);
    lod_t lod = { .calculation = LOD_USE_K, .max_level = 0, .mag_filter = LOD_MAG_NEAREST, .min_filter = LOD_MIN_NEAREST, .l = 0, .k = 0.0f };
    texwrap_t wrap = { .horizontal = WRAP_REPEAT, .vertical = WRAP_REPEAT, .minu = 0, .maxu = 0, .minv = 0, .maxv = 0 };
    q = draw_texture_sampling(q, 0, &lod);
    q = draw_texture_wrapping(q, 0, &wrap);
    /* limpa o FINISH antigo do CSR: o draw_wait_finish do fim espera o deste desenho; com o bit ainda ligado por um
     * desenho de antes, ele voltava na hora e a tela era lida sem o modelo (o RWTXDTELA e o RWALFATEST pretos às vezes) */
    *(volatile u64 *)0x12001000 = 2;
#ifdef PS2_DESENHO_VU1
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    qword_t *fim = q;
    q = draw_finish(q);
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    Vu1_Comecar();
    Vu1_Direto(pac, (int)(fim - pac));
    for (int k = 0; k < nm; k++) RwVu1(mts[k], r);
    Vu1_Direto(fim, (int)(q - fim));
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    const char *por = "VU1";
#else
    Saida sem = { s_sxyz, s_srgba, 0, 0, MUNDO_SAIDA_SEM, 0, 0 }, com = { s_cxyz, s_crgba, s_cstq, 0, MUNDO_SAIDA_COM, 0, 0 };
    for (int p = 0; p < r->partes; p++) r->parte[p].saida_n = 0;
    RwRecorteVarias(mts, nm, r, &sem, &com);
    prim_t prim = { .type = PRIM_TRIANGLE, .shading = PRIM_SHADE_GOURAUD, .mapping = DRAW_DISABLE, .fogging = DRAW_DISABLE,
                    .blending = DRAW_DISABLE, .antialiasing = DRAW_DISABLE, .mapping_type = PRIM_MAP_ST, .colorfix = PRIM_UNFIXED };
    color_t cor = { .r = 0x80, .g = 0x80, .b = 0x80, .a = 0x80, .q = 1.0f };
    q = draw_prim_start(q, 0, &prim, &cor);
    for (int i = 0; i < sem.n; i++) {
        q->dw[0] = s_srgba[i].rgbaq;
        q->dw[1] = s_sxyz[i].xyz;
        q++;
    }
    q = draw_prim_end(q, 2, DRAW_RGBAQ_REGLIST);
    prim.mapping = DRAW_ENABLE;
    q = RwEmitirComTextura(q, r, &prim, &cor);
    q = draw_finish(q);
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    dma_wait_fast();
    const char *por = "EE";
#endif
    draw_wait_finish();
    Tela_Ler(frame, lido, 0, y_ler, (int)frame->width, 64);
    return por;
}

#ifdef PS2_TELA16
#define RW_FOLGA 10
#else
#define RW_FOLGA 2
#endif

static int Perto(u32 c, int r, int g, int b)
{
    int d = abs((int)(c & 0xFF) - r), e = abs((int)((c >> 8) & 0xFF) - g), f = abs((int)((c >> 16) & 0xFF) - b);
    if (e > d) d = e;
    if (f > d) d = f;
    return d <= RW_FOLGA;
}

int Mundo_TesteRwTela(framebuffer_t *frame, zbuffer_t *z, int id, char *msg, int max)
{
    RwModelo *r = Rw_Modelo(id);
    if (!r) {
        snprintf(msg, (size_t)max, "sem o modelo do RWTEST");
        return 0;
    }
    /* o cubo do RWTEST (y de 1,5 a 2,5) visto de frente, 40 px por metro, com o centro (0, 2, 0) em (500, 132): a cor dele
     * (100, 20, 10) com a luz neutra; 60 px ao lado, o fundo preto */
    const float u = 40.0f / 2048.0f;
    MATRIX mt __attribute__((aligned(16))) = { u, 0, 0, 0, 0, u, 0, 0, 0, 0, 0, 0, (500.0f - 320.0f) / 2048.0f, (224.0f - 132.0f) / 2048.0f - 2.0f * u, 0.5f, 1.0f };
    int w = (int)frame->width;
    u32 *lido = (u32 *)memalign(64, (size_t)w * 64 * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria para ler a tela");
        return 0;
    }
    const char *por = RwTesteDesenhar(frame, z, r, mt, lido);
    u32 meio = lido[32 * w + 500] & 0xFFFFFF, fora = lido[32 * w + 440] & 0xFFFFFF;
    free(lido);
    int ok = Perto(meio, 100, 20, 10) && fora == 0;
    snprintf(msg, (size_t)max, "o cubo do .dff desenhado pelo %s: o meio %06X (esperado 0A1464), 60 px ao lado %06X (o fundo)", por, (unsigned)meio, (unsigned)fora);
    return ok;
}

int Mundo_TesteRwInst(framebuffer_t *frame, zbuffer_t *z, int id, char *msg, int max)
{
    RwModelo *r = Rw_Modelo(id);
    if (!r) {
        snprintf(msg, (size_t)max, "sem o modelo");
        return 0;
    }
    /* o cubo (1 m) em 9 cópias numa grade 3 x 3 de 2 m (20 px por metro): os centros em x = 460, 500, 540 e y = 132 +
     * 0/40 (só a fileira lida); os vãos entre eles vazios */
    const float u = 20.0f / 2048.0f;
    static MATRIX mts[9] __attribute__((aligned(16)));
    float cy = 0.0f;
    for (int k = 0; k < r->n; k++) cy += r->pos[k][1];
    cy /= (float)(r->n > 0 ? r->n : 1);
    for (int k = 0; k < 9; k++) {
        float dx = (float)(k % 3 - 1) * 2.0f, dz = (float)(k / 3 - 1) * 2.0f;
        MATRIX mt __attribute__((aligned(16))) = { u, 0, 0, 0, 0, u, 0, 0, 0, 0, 0, 0, (500.0f - 320.0f) / 2048.0f + dx * u, (224.0f - 132.0f) / 2048.0f - cy * u - dz * u, 0.5f, 1.0f };
        memcpy(mts[k], mt, sizeof(MATRIX));
    }
    int w = (int)frame->width;
    u32 *lido = (u32 *)memalign(64, (size_t)w * 64 * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria para ler a tela");
        return 0;
    }
    const char *por = RwTesteDesenharVarias(frame, z, r, mts, 9, lido, 80);
    /* a faixa lida começa em 80: as 3 fileiras em y = 132 - 40, 132, 132 + 40 (dz em +y da tela para baixo) */
    int pintados = 0, vaos = 0;
    for (int fy = 0; fy < 3; fy++)
        for (int fx = 0; fx < 3; fx++) {
            int y = 132 - 40 + 40 * fy - 80, x = 460 + 40 * fx;
            if (y >= 0 && y < 64 && (lido[y * w + x] & 0xFFFFFF) != 0) pintados++;
        }
    for (int fx = 0; fx < 2; fx++) {
        int y = 132 - 80, x = 480 + 40 * fx;
        if ((lido[y * w + x] & 0xFFFFFF) == 0) vaos++;
    }
    free(lido);
    snprintf(msg, (size_t)max, "1 cubo (%d vertices na RAM) em 9 copias pelo %s: %d dos lugares lidos pintados (a faixa pega as 2 fileiras de cima: 6), %d de 2 vaos vazios",
             r->n, por, pintados, vaos);
    return pintados >= 6 && vaos == 2;
}

int Mundo_TesteRwAlfa(framebuffer_t *frame, zbuffer_t *z, int id, char *msg, int max)
{
    RwModelo *r = Rw_Modelo(id);
    if (!r) {
        snprintf(msg, (size_t)max, "sem o modelo do teste de alfa");
        return 0;
    }
    /* o quadrado de 2 m (80 px) com a textura metade transparente (vermelha, à esquerda) e metade opaca (verde): o
     * lado transparente não pinta (fica o fundo preto); sem o teste de alfa ele sairia vermelho */
    const float u = 40.0f / 2048.0f;
    MATRIX mt __attribute__((aligned(16))) = { u, 0, 0, 0, 0, u, 0, 0, 0, 0, 0, 0, (500.0f - 320.0f) / 2048.0f, (224.0f - 132.0f) / 2048.0f, 0.5f, 1.0f };
    int w = (int)frame->width;
    u32 *lido = (u32 *)memalign(64, (size_t)w * 64 * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria para ler a tela");
        return 0;
    }
    const char *por = RwTesteDesenhar(frame, z, r, mt, lido);
    u32 esq = lido[32 * w + 480] & 0xFFFFFF, dir = lido[32 * w + 520] & 0xFFFFFF;
    free(lido);
    const RwTextura *tx = r->partes > 0 ? Rw_Textura(r->parte[0].tex) : 0;
    snprintf(msg, (size_t)max, "a textura com alfa (%s) pelo %s: a metade transparente %06X (o fundo, sem pintar), a opaca %06X (verde)",
             tx && tx->alfa ? "marcada" : "NAO marcada", por, (unsigned)esq, (unsigned)dir);
    return tx && tx->alfa && esq == 0 && (dir & 0xFF) < 60 && ((dir >> 8) & 0xFF) > 150;
}

int Mundo_TesteRwTxdTela(framebuffer_t *frame, zbuffer_t *z, int id, char *msg, int max)
{
    RwModelo *r = Rw_Modelo(id);
    if (!r) {
        snprintf(msg, (size_t)max, "sem o modelo do RWTXDTEST");
        return 0;
    }
    /* o quadrado de 2 m com o xadrez, 40 px por metro (80x80) com o centro em (500, 132): os 4 quadrantes (20 px do meio)
     * têm as 2 cores do xadrez em diagonal, exatas (o vizinho mais perto, a cor do vértice 128 = a do texel) */
    const float u = 40.0f / 2048.0f;
    MATRIX mt __attribute__((aligned(16))) = { u, 0, 0, 0, 0, u, 0, 0, 0, 0, 0, 0, (500.0f - 320.0f) / 2048.0f, (224.0f - 132.0f) / 2048.0f, 0.5f, 1.0f };
    int w = (int)frame->width;
    u32 *lido = (u32 *)memalign(64, (size_t)w * 64 * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria para ler a tela");
        return 0;
    }
    const char *por = RwTesteDesenhar(frame, z, r, mt, lido);
    /* a faixa lida começa na linha 100: o meio (132) é a linha 32; os quadrantes em y 32 -/+ 20 e x 500 -/+ 20 */
    u32 q[4] = { lido[12 * w + 480] & 0xFFFFFF, lido[12 * w + 520] & 0xFFFFFF, lido[52 * w + 480] & 0xFFFFFF, lido[52 * w + 520] & 0xFFFFFF };
    free(lido);
    int a[4], b[4];
    for (int k = 0; k < 4; k++) {
        a[k] = Perto(q[k], 200, 60, 30);
        b[k] = Perto(q[k], 30, 90, 220);
    }
    int ok = (a[0] && b[1] && b[2] && a[3]) || (b[0] && a[1] && a[2] && b[3]);
    snprintf(msg, (size_t)max, "o quadrado com a textura do .txd pelo %s: quadrantes %06X %06X / %06X %06X (o xadrez 1E3CC8 e DC5A1E em diagonal)", por,
             (unsigned)q[0], (unsigned)q[1], (unsigned)q[2], (unsigned)q[3]);
    return ok;
}

int Mundo_TesteRecorteTela(Mundo *m, framebuffer_t *frame, zbuffer_t *z, char *msg, int max)
{
#ifndef PS2_DESENHO_VU1
    (void)m;
    (void)frame;
    (void)z;
    snprintf(msg, (size_t)max, "o recorte na VU1 e da VU1 da engine");
    return -1;
#else
    /* um chão de 6 m de largura, 1,5 m abaixo da câmera, de 2 m atrás dela até 20 m na frente (cruza o plano próximo),
     * com a câmera na origem: desenhado pelo recorte do EE e depois pelo da VU1, lido nas linhas 380..443 da tela; os dois
     * têm de cobrir os mesmos pixels (o máximo de diferença é 2%) */
    float vs[16];
    memcpy(vs, m->view_screen, sizeof vs);
    float f = (-vs[11] + vs[15]) > 0.0f ? -1.0f : 1.0f; /* para onde a câmera olha (z) */
    static VECTOR pos[6] __attribute__((aligned(16))), nrm[6] __attribute__((aligned(16))), corf[6] __attribute__((aligned(16)));
    static u32 cor[6][4] __attribute__((aligned(16)));
    const float xs[4] = { -3, 3, 3, -3 }, zs[4] = { -2.0f * f, -2.0f * f, 20.0f * f, 20.0f * f };
    const int idx[6] = { 0, 1, 2, 0, 2, 3 };
    for (int i = 0; i < 6; i++) {
        pos[i][0] = xs[idx[i]];
        pos[i][1] = -1.5f;
        pos[i][2] = zs[idx[i]];
        pos[i][3] = 1.0f;
        nrm[i][0] = nrm[i][2] = nrm[i][3] = 0.0f;
        nrm[i][1] = 1.0f;
        cor[i][0] = 100;
        cor[i][1] = 60;
        cor[i][2] = 30;
        cor[i][3] = 128;
        corf[i][0] = 100.0f / 128.0f;
        corf[i][1] = 60.0f / 128.0f;
        corf[i][2] = 30.0f / 128.0f;
        corf[i][3] = 1.0f;
    }
    MATRIX ms __attribute__((aligned(16)));
    memcpy(ms, vs, sizeof vs);
    int w = (int)frame->width;
    u32 *lido = (u32 *)memalign(64, (size_t)w * 64 * 4);
    unsigned char *mascara = (unsigned char *)malloc((size_t)w * 64);
    if (!lido || !mascara) {
        free(lido);
        free(mascara);
        snprintf(msg, (size_t)max, "sem memoria");
        return 0;
    }
    int cobre[2] = { 0, 0 }, dif = 0;
    for (int vez = 0; vez < 2; vez++) {
        static qword_t pac[700] __attribute__((aligned(64)));
        qword_t *q = draw_disable_tests(pac, 0, z);
        rect_t r;
        r.v0.x = -320.0f;
        r.v0.y = 300.0f - 224.0f;
        r.v0.z = 0;
        r.v1.x = (float)w - 320.0f;
        r.v1.y = 448.0f - 224.0f;
        r.v1.z = 0;
        r.color.r = r.color.g = r.color.b = 0;
        r.color.a = 0x80;
        r.color.q = 1.0f;
        q = draw_rect_filled(q, 0, &r);
        q = draw_enable_tests(q, 0, z);
        if (vez == 0) {
            Saida s = { s_sxyz, s_srgba, 0, 0, MUNDO_SAIDA_SEM, 0, 0 };
            Recorte_Triangulos(pos, corf, 0, 6, ms, &s);
            prim_t prim = { .type = PRIM_TRIANGLE, .shading = PRIM_SHADE_GOURAUD, .mapping = DRAW_DISABLE, .fogging = DRAW_DISABLE,
                            .blending = DRAW_DISABLE, .antialiasing = DRAW_DISABLE, .mapping_type = PRIM_MAP_ST, .colorfix = PRIM_UNFIXED };
            color_t c0 = { .r = 0x80, .g = 0x80, .b = 0x80, .a = 0x80, .q = 1.0f };
            q = draw_prim_start(q, 0, &prim, &c0);
            for (int i = 0; i < s.n; i++) {
                q->dw[0] = s_srgba[i].rgbaq;
                q->dw[1] = s_sxyz[i].xyz;
                q++;
            }
            q = draw_prim_end(q, 2, DRAW_RGBAQ_REGLIST);
            q = draw_finish(q);
            FlushCache(0);
            dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
            dma_wait_fast();
        } else {
            PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
            q++;
            qword_t *fim = q;
            q = draw_finish(q);
            PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
            q++;
            Vu1_Comecar();
            Vu1_Direto(pac, (int)(fim - pac));
            Vu1_ObjetoRecorte(ms, pos, (const u32(*)[4])cor, 0, nrm, 6, 0, 0, Vu1_SinalPerto(vs), 0.99f);
            Vu1_Direto(fim, (int)(q - fim));
            Vu1_Enviar();
            dma_channel_wait(DMA_CHANNEL_VIF1, 0);
        }
        draw_wait_finish();
        Tela_Ler(frame, lido, 0, 380, w, 64);
        for (int i = 0; i < w * 64; i++) {
            u32 c = lido[i];
            int dentro = abs((int)(c & 0xFF) - 100) <= 10 && abs((int)((c >> 8) & 0xFF) - 60) <= 10 && abs((int)((c >> 16) & 0xFF) - 30) <= 10;
            cobre[vez] += dentro;
            if (vez == 0) mascara[i] = (unsigned char)dentro;
            else dif += mascara[i] != dentro;
        }
    }
    free(lido);
    free(mascara);
    snprintf(msg, (size_t)max, "um chao que passa por tras da camera: o recorte do EE cobre %d pixels e o da VU1 %d; %d diferentes (o maximo e 2%%)", cobre[0], cobre[1], dif);
    return cobre[0] > 2000 && cobre[1] > 2000 && dif * 50 <= cobre[0];
#endif
}

int Mundo_EstresseGs(framebuffer_t *frame, zbuffer_t *z, char *msg, int max)
{
    if (s_part_tex < 0) {
        snprintf(msg, (size_t)max, "a textura do ponto nao coube na VRAM");
        return 0;
    }
    /* 30 camadas de partículas do maior tamanho (256 x 256 pixels) no mesmo lugar, misturadas pelo alfa: o tempo do GS
     * (o GS não conta as quebras de página da memória dele; dá para medir o tempo e o preenchimento) */
    enum { CAMADAS = 30 };
    static VECTOR pos[CAMADAS] __attribute__((aligned(16)));
    static u32 cor[CAMADAS][4] __attribute__((aligned(16)));
    for (int i = 0; i < CAMADAS; i++) {
        pos[i][0] = pos[i][1] = pos[i][2] = 0.0f;
        pos[i][3] = 10.0f; /* grande: a metade fica no máximo (128 pixels) */
        cor[i][0] = 128;
        cor[i][1] = 64;
        cor[i][2] = 32;
        cor[i][3] = 128;
    }
    MATRIX m __attribute__((aligned(16))) = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0.5f, 1.0f };
    const float tam[4] = { 24.0f, 24.0f, PART_METADE_MAX, -1e6f };
    static qword_t pre[4] __attribute__((aligned(16))), volta[2] __attribute__((aligned(16)));
    PrefixoParticulas(pre, volta, z);
    static qword_t pac[CAMADAS * 6 + 64] __attribute__((aligned(64)));
    qword_t *q = draw_disable_tests(pac, 0, z);
    *(volatile u64 *)0x12001000 = 2; /* limpa o FINISH antigo do CSR: o draw_wait_finish espera o deste teste */
    u32 t0 = cpu_ticks();
#ifdef PS2_DESENHO_VU1
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    qword_t *fim = q;
    q = draw_enable_tests(q, 0, z);
    q = draw_finish(q);
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    Vu1_Comecar();
    Vu1_Direto(pac, (int)(fim - pac));
    Vu1_Particulas(m, tam, pos, (const u32(*)[4])cor, CAMADAS, pre, 4);
    Vu1_Direto(volta, 2);
    Vu1_Direto(fim, (int)(q - fim));
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
#else
#ifdef PS2_TELA16
    const int z16 = 1;
#else
    const int z16 = 0;
#endif
    for (int k = 0; k < 4; k++) *q++ = pre[k];
    PACK_GIFTAG(q, GIF_SET_TAG(2 * CAMADAS, 1, 1, GIF_SET_PRIM(PRIM_SPRITE, 0, 1, 0, 1, 0, 1, 0, 0), GIF_FLG_PACKED, 3),
                (u64)GIF_REG_UV | ((u64)GIF_REG_RGBAQ << 4) | ((u64)GIF_REG_XYZ2 << 8));
    q++;
    for (int i = 0; i < CAMADAS; i++) {
        Particulas_Projetar(m, tam, pos[i], cor[i], z16, (u32(*)[4])q);
        q += 6;
    }
    for (int k = 0; k < 2; k++) *q++ = volta[k];
    q = draw_enable_tests(q, 0, z);
    q = draw_finish(q);
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    dma_wait_fast();
#endif
    draw_wait_finish();
    u32 dt = cpu_ticks() - t0;
    int us = (int)((u64)dt * 1000000u / 294912000u);
    /* o meio: depois de 30 camadas com o alfa cheio no centro da textura, a cor da partícula */
    int w = (int)frame->width;
    u32 *lido = (u32 *)memalign(64, (size_t)w * 4 * 4);
    int r = 0, g = 0, b = 0;
    if (lido) {
        Tela_Ler(frame, lido, 0, (int)frame->height / 2 - 2, w, 4);
        u32 v = lido[2 * w + w / 2];
        r = (int)(v & 0xFF);
        g = (int)((v >> 8) & 0xFF);
        b = (int)((v >> 16) & 0xFF);
        free(lido);
    }
    int ver = 0, ent = 0, comp = 0, arr = 0, reais = 0;
    Pacote_Info(&ver, &ent, &comp, &arr, &reais);
    long px = (long)CAMADAS * 256 * 256;
    /* (nos emuladores o GS desenha fora do relógio do EE: o tempo só vale no console) */
    snprintf(msg, (size_t)max, "%d camadas de 256x256 (%ld mil pixels) misturadas: %d.%03d ms no relogio do EE (no emulador o GS nao conta: medir no console); meio (%d,%d,%d); texturas arrumadas para o GS: %d",
             CAMADAS, px / 1000, us / 1000, us % 1000, r, g, b, arr);
#ifdef PS2_TELA16
    const int folga = 12;
#else
    const int folga = 4;
#endif
    return abs(r - 128) <= folga && abs(g - 64) <= folga && abs(b - 32) <= folga;
}

int Mundo_TesteParticulasTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max)
{
    if (s_part_tex < 0) {
        snprintf(msg, (size_t)max, "a textura do ponto nao coube na VRAM");
        return 0;
    }
    /* uma partícula de 48 pixels com o meio em (400, 132), cor (128, 64, 32), alfa cheio: a matriz põe x, y da partícula
     * direto em pixels da tela (w = 1), e o tamanho dá a metade de 24 pixels */
    static VECTOR pos[1] __attribute__((aligned(16))) = { { 0.0f, 0.0f, 0.0f, 1.0f } };
    static u32 cor[1][4] __attribute__((aligned(16))) = { { 128, 64, 32, 128 } };
    MATRIX m __attribute__((aligned(16))) = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, (400.0f - 320.0f) / 2048.0f, (224.0f - 132.0f) / 2048.0f, 0.5f, 1.0f };
    const float tam[4] = { 24.0f, 24.0f, PART_METADE_MAX, -1e6f };
    int w = (int)frame->width;
    u32 *antes = (u32 *)memalign(64, (size_t)w * 64 * 4), *depois = (u32 *)memalign(64, (size_t)w * 64 * 4);
    if (!antes || !depois) {
        free(antes);
        free(depois);
        snprintf(msg, (size_t)max, "sem memoria para ler a tela");
        return 0;
    }
    Tela_Ler(frame, antes, 0, 100, w, 64);
    static qword_t pre[4] __attribute__((aligned(16))), volta[2] __attribute__((aligned(16)));
    PrefixoParticulas(pre, volta, z);
    static qword_t pac[64] __attribute__((aligned(64)));
    qword_t *q = draw_disable_tests(pac, 0, z);
#ifdef PS2_DESENHO_VU1
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    qword_t *fim = q;
    q = draw_enable_tests(q, 0, z);
    q = draw_finish(q);
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    Vu1_Comecar();
    Vu1_Direto(pac, (int)(fim - pac));
    Vu1_Particulas(m, tam, pos, (const u32(*)[4])cor, 1, pre, 4);
    Vu1_Direto(volta, 2);
    Vu1_Direto(fim, (int)(q - fim));
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    const char *por = "VU1";
#else
#ifdef PS2_TELA16
    const int z16 = 1;
#else
    const int z16 = 0;
#endif
    for (int k = 0; k < 4; k++) *q++ = pre[k];
    PACK_GIFTAG(q, GIF_SET_TAG(2, 1, 1, GIF_SET_PRIM(PRIM_SPRITE, 0, 1, 0, 1, 0, 1, 0, 0), GIF_FLG_PACKED, 3),
                (u64)GIF_REG_UV | ((u64)GIF_REG_RGBAQ << 4) | ((u64)GIF_REG_XYZ2 << 8));
    q++;
    Particulas_Projetar(m, tam, pos[0], cor[0], z16, (u32(*)[4])q);
    q += 6;
    for (int k = 0; k < 2; k++) *q++ = volta[k];
    q = draw_enable_tests(q, 0, z);
    q = draw_finish(q);
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    dma_wait_fast();
    const char *por = "EE";
#endif
    draw_wait_finish();
    Tela_Ler(frame, depois, 0, 100, w, 64);
    /* o meio (400, 132): a cor cheia; a meio raio (400 + 12, 132): misturada (o alfa da textura ali é ~96 de 128: entre o
     * fundo e a cor cheia, em cada canal); fora (400 + 40): igual */
    u32 meio = depois[32 * w + 400], borda = depois[32 * w + 412], fundo = antes[32 * w + 412], fora_a = antes[32 * w + 440], fora_d = depois[32 * w + 440];
    int r = (int)(meio & 0xFF), g = (int)((meio >> 8) & 0xFF), b = (int)((meio >> 16) & 0xFF);
#ifdef PS2_TELA16
    const int folga = 12;
#else
    const int folga = 4;
#endif
    int meio_ok = abs(r - 128) <= folga && abs(g - 64) <= folga && abs(b - 32) <= folga;
    int borda_ok = 1, longe = 0;
    for (int c = 0; c < 24; c += 8) {
        int vb = (int)((borda >> c) & 0xFF), vf = (int)((fundo >> c) & 0xFF), vm = (int)((meio >> c) & 0xFF);
        int lo = vf < vm ? vf : vm, hi = vf < vm ? vm : vf;
        if (vb < lo - folga || vb > hi + folga) borda_ok = 0; /* fora do caminho entre o fundo e a cor */
        if (abs(vb - vf) > folga && abs(vb - vm) > folga) longe = 1; /* e não é nenhum dos dois */
    }
    /* na tela de 32 bits a mistura (~75% da cor) fica longe dos dois; na de 16, o pontilhado (+-4) e os 5 bits deixam a
     * mistura a menos que a folga da cor cheia: lá só o "entre" vale */
#ifndef PS2_TELA16
    if (abs((int)(fundo & 0xFF) - 128) + abs((int)((fundo >> 8) & 0xFF) - 64) + abs((int)((fundo >> 16) & 0xFF) - 32) > 3 * folga) borda_ok &= longe;
#else
    (void)longe;
#endif
    int fora_ok = (fora_a & 0xFFFFFF) == (fora_d & 0xFFFFFF);
    free(antes);
    free(depois);
    snprintf(msg, (size_t)max, "uma particula pelo %s: meio (%d,%d,%d) (esperado 128,64,32), meio raio %06X entre o fundo %06X e a cor, fora %s", por, r, g, b,
             (unsigned)(borda & 0xFFFFFF), (unsigned)(fundo & 0xFFFFFF), fora_ok ? "sem mudar" : "MUDOU");
    return meio_ok && borda_ok && fora_ok;
}
/* manda uma imagem da RAM para a VRAM (pelo GIF, em cadeia: o draw_texture_transfer aponta para os dados) */
static void Enviar(const void *dados, int largura, int altura, int psm, int endereco, int largura_buffer)
{
    static packet_t *p;
    if (!p) p = packet_init(256, PACKET_NORMAL);
    qword_t *q = p->data;
    q = draw_texture_transfer(q, (void *)dados, largura, altura, psm, endereco, largura_buffer);
    q = draw_texture_flush(q);
    FlushCache(0);
    dma_channel_send_chain(DMA_CHANNEL_GIF, p->data, q - p->data, 0, 0);
    dma_wait_fast();
}

#ifndef PS2_DESENHO_PS2GL
/* um retângulo liso (sem textura) em pixels da tela com o Z dado; ztst = o teste de Z (1 sempre, 2 GEQUAL) */
static qword_t *Retangulo(qword_t *q, const framebuffer_t *tela, int x0, int y0, int x1, int y1, u32 rgb, u32 zv, int ztst)
{
    int ox = 2048 - (int)tela->width / 2, oy = 2048 - (int)tela->height / 2;
    q->dw[0] = GIF_SET_TAG(5, 1, 0, 0, GIF_FLG_PACKED, 1);
    q->dw[1] = GIF_REG_AD;
    q++;
    q->dw[0] = GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, ztst);
    q->dw[1] = GS_REG_TEST;
    q++;
    q->dw[0] = GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 0, 0, 0, 0, 0);
    q->dw[1] = GS_REG_PRIM;
    q++;
    q->dw[0] = GS_SET_RGBAQ(rgb & 0xFF, (rgb >> 8) & 0xFF, (rgb >> 16) & 0xFF, 0x80, 0x3F800000);
    q->dw[1] = GS_REG_RGBAQ;
    q++;
    q->dw[0] = GS_SET_XYZ((ox + x0) << 4, (oy + y0) << 4, zv);
    q->dw[1] = GS_REG_XYZ2;
    q++;
    q->dw[0] = GS_SET_XYZ((ox + x1) << 4, (oy + y1) << 4, zv);
    q->dw[1] = GS_REG_XYZ2;
    return q + 1;
}

/* PALETATELA (item 53f): a textura de quem tem paletas por faixa (o jogador ou o 1º ator) desenhada inteira em 64x64 com a
 * paleta 0 (à esquerda) e com a variação que troca mais entradas (à direita), lida de volta da tela. Cada par de pixels (o mesmo lugar nos dois) tem de
 * ser a mesma entrada da CLUT nas duas paletas; a variação muda os pixels das faixas trocadas. */
static qword_t *SpritePaleta(qword_t *q, const qword_t tex0[2], const u32 saida[12][4])
{
    memcpy(q, tex0, 2 * sizeof(qword_t)); /* o GIFTAG A+D e o TEX0 com a CLUT da paleta */
    q += 2;
    q->dw[0] = GIF_SET_TAG(2, 0, 0, 0, GIF_FLG_PACKED, 1);
    q->dw[1] = GIF_REG_AD;
    q++;
    q->dw[0] = GS_SET_TEX1(0, 0, 0, 0, 0, 0, 0);
    q->dw[1] = GS_REG_TEX1;
    q++;
    q->dw[0] = GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 2);
    q->dw[1] = GS_REG_TEST;
    q++;
    return FaixaSprite(q, saida);
}

int Mundo_TestePaletaTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max)
{
    (void)z;
    const qword_t(*tv)[2] = 0;
    const unsigned int *pals = 0;
    int n = 0;
    const char *quem = "";
    if (s_jpal_n >= 2) {
        tv = (const qword_t(*)[2])s_jtex0v;
        pals = g_PersIa.paletas;
        n = s_jpal_n;
        quem = "o jogador";
    } else {
        for (int t = 0; t < g_AtoresIaCount && t < ATORES_MAX; t++)
            if (s_atipo[t].pronto && s_atipo[t].pal_n >= 2) {
                tv = (const qword_t(*)[2])s_atipo[t].tex0v;
                pals = g_AtoresIa[t].p->paletas;
                n = s_atipo[t].pal_n;
                quem = g_AtoresIa[t].nome;
                break;
            }
    }
    if (!tv) {
        snprintf(msg, (size_t)max, "nenhum personagem com paletas por faixa (o editor de personagem, item 53f)");
        return -1;
    }
#ifdef PS2_TELA16
    const int z16 = 1, folga = 14;
#else
    const int z16 = 0, folga = 4;
#endif
    const float px = 1.0f / 2048.0f;
    static VECTOR c[4] __attribute__((aligned(16))) = { { -32, 0, 0, 1 }, { -32, 64, 0, 1 }, { 32, 0, 0, 1 }, { 32, 64, 0, 1 } };
    const float uv[4] = { 0.0f, 0.0f, 1.0f, 1.0f };
    static u32 sa[12][4] __attribute__((aligned(16))), sb[12][4] __attribute__((aligned(16)));
    /* os pés dos dois em y 196 (de 132 a 196), um em x 250 e o outro em x 350 */
    MATRIX ma __attribute__((aligned(16))) = { px, 0, 0, 0, 0, px, 0, 0, 0, 0, 1, 0, (250.0f - 320.0f) * px, (224.0f - 196.0f) * px, 0.5f, 1.0f };
    MATRIX mb __attribute__((aligned(16))) = { px, 0, 0, 0, 0, px, 0, 0, 0, 0, 1, 0, (350.0f - 320.0f) * px, (224.0f - 196.0f) * px, 0.5f, 1.0f };
    int pa = Spr_Projetar(ma, (const VECTOR *)c, uv, z16, sa), pb = Spr_Projetar(mb, (const VECTOR *)c, uv, z16, sb);
    static qword_t pac[64] __attribute__((aligned(64)));
    qword_t *q = pac;
    q = Retangulo(q, frame, 200, 120, 400, 200, 0x202020u, 0, 1);
    /* a variação que troca mais entradas da paleta */
    int kv = 1, mais = -1;
    for (int k = 1; k < n; k++) {
        int dif = 0;
        for (int i = 0; i < 256; i++) dif += pals[256 * k + i] != pals[i];
        if (dif > mais) {
            mais = dif;
            kv = k;
        }
    }
    if (pa) q = SpritePaleta(q, tv[0], (const u32(*)[4])sa);
    if (pb) q = SpritePaleta(q, tv[kv], (const u32(*)[4])sb);
    q = VoltaSprite(q);
    q = draw_finish(q);
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    dma_wait_fast();
    draw_wait_finish();
    int w = (int)frame->width;
    u32 *l = (u32 *)memalign(64, (size_t)w * 64 * 4);
    if (!l) {
        snprintf(msg, (size_t)max, "sem memoria para ler a tela");
        return 0;
    }
    Tela_Ler(frame, l, 0, 132, w, 64);
    const unsigned int *p0 = pals, *p1 = pals + 256 * kv;
    int casou = 0, total = 0, mudou = 0;
#define CANAL(v, s) ((int)(((v) >> (s)) & 0xFF))
#define PERTO(a, b) (abs(CANAL(a, 0) - CANAL(b, 0)) <= folga && abs(CANAL(a, 8) - CANAL(b, 8)) <= folga && abs(CANAL(a, 16) - CANAL(b, 16)) <= folga)
    for (int y = 6; y < 58; y += 2)
        for (int x = 6; x < 58; x += 2) {
            u32 a = l[y * w + 218 + x], b = l[y * w + 318 + x];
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
    int ok = pa && pb && total > 0 && casou * 100 >= total * 95 && mudou >= 1;
    snprintf(msg, (size_t)max, "%s: %d paletas na VRAM; %d de %d pixels sao a mesma entrada nas paletas 0 e %d (%d entradas trocadas), %d mudaram de cor com a variacao",
             quem, n, casou, total, kv, mais, mudou);
    return ok;
}

/*
 * CABELOTELA (DT-230): a textura do jogador desenhada 1:1 (um texel por pixel) com o mesmo TEX0 e o mesmo teste de alfa
 * do desenho dele, por cima de um fundo cinza, e lida de volta da tela. Cada texel com o alfa da paleta abaixo de 64 (as
 * pontas do cabelo do editor) tem de deixar o fundo; os outros, a cor da paleta. (Com meio pixel de folga: o pixel vale
 * se bate com o texel dele ou com um vizinho.)
 */
int Mundo_TesteCabeloTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max)
{
    (void)z;
    int lado = 0;
    const unsigned int *clut = 0;
    const unsigned char *tex = Personagem_Textura(&lado, &clut);
    if (!tex || !s_jped.com_textura || !s_jped.recorte || lado > 256) {
        snprintf(msg, (size_t)max, "o jogador sem as pontas recortadas pelo alfa (o cabelo do editor de personagem, DT-230)");
        return -1;
    }
#ifdef PS2_TELA16
    const int z16 = 1, folga = 14;
#else
    const int z16 = 0, folga = 4;
#endif
    const float px = 1.0f / 2048.0f, h = (float)lado * 0.5f;
    static VECTOR c[4] __attribute__((aligned(16)));
    VECTOR c0 = { -h, 0, 0, 1 }, c1 = { -h, (float)lado, 0, 1 }, c2 = { h, 0, 0, 1 }, c3 = { h, (float)lado, 0, 1 };
    memcpy(c[0], c0, sizeof c0);
    memcpy(c[1], c1, sizeof c1);
    memcpy(c[2], c2, sizeof c2);
    memcpy(c[3], c3, sizeof c3);
    const float uv[4] = { 0.0f, 0.0f, 1.0f, 1.0f };
    const int x0 = 320 - lado / 2, y0 = 160, fundo = 0x202020;
    MATRIX mt __attribute__((aligned(16))) = { px, 0, 0, 0, 0, px, 0, 0, 0, 0, 1, 0, 0.0f, (224.0f - (float)(y0 + lado)) * px, 0.5f, 1.0f };
    static u32 sa[12][4] __attribute__((aligned(16)));
    if (!Spr_Projetar(mt, (const VECTOR *)c, uv, z16, sa)) {
        snprintf(msg, (size_t)max, "o quadrado do teste ficou fora da tela");
        return 0;
    }
    static qword_t pac[64] __attribute__((aligned(64)));
    qword_t *q = pac;
    q = Retangulo(q, frame, x0 - 8, y0 - 8, x0 + lado + 8, y0 + lado + 8, (u32)fundo, 0, 1);
    memcpy(q, s_jped.tex0, 2 * sizeof(qword_t)); /* o GIFTAG A+D e o TEX0 do jogador (com o alfa da paleta) */
    q += 2;
    q->dw[0] = GIF_SET_TAG(2, 0, 0, 0, GIF_FLG_PACKED, 1);
    q->dw[1] = GIF_REG_AD;
    q++;
    q->dw[0] = GS_SET_TEX1(0, 0, 0, 0, 0, 0, 0);
    q->dw[1] = GS_REG_TEX1;
    q++;
    q->dw[0] = GS_SET_TEST(1, 5, 0x40, 0, 0, 0, 1, 2); /* o mesmo teste de alfa do PrefixoRecorte */
    q->dw[1] = GS_REG_TEST;
    q++;
    q = FaixaSprite(q, (const u32(*)[4])sa);
    q = VoltaSprite(q);
    q = draw_finish(q);
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    dma_wait_fast();
    draw_wait_finish();
    int w = (int)frame->width;
    const int faixa = 16;
    u32 *l = (u32 *)memalign(64, (size_t)w * (faixa + 2) * 4);
    if (!l) {
        snprintf(msg, (size_t)max, "sem memoria para ler a tela");
        return 0;
    }
#define CANAL(v, s) ((int)(((v) >> (s)) & 0xFF))
#define PERTO(a, b) (abs(CANAL(a, 0) - CANAL(b, 0)) <= folga && abs(CANAL(a, 8) - CANAL(b, 8)) <= folga && abs(CANAL(a, 16) - CANAL(b, 16)) <= folga)
    int total = 0, ruins = 0, furos = 0, furos_ok = 0;
    for (int ty0 = 1; ty0 < lado - 1; ty0 += faixa) {
        int nl = ty0 + faixa > lado - 1 ? lado - 1 - ty0 : faixa;
        Tela_Ler(frame, l, 0, y0 + ty0 - 1, w, nl + 2); /* uma linha a mais em cima e embaixo (os vizinhos) */
        for (int ty = ty0; ty < ty0 + nl; ty++)
            for (int tx = 1; tx < lado - 1; tx++) {
                u32 pxl = l[(ty - ty0 + 1) * w + x0 + tx];
                int ok = 0;
                for (int v = 0; v < 5 && !ok; v++) {
                    int vx = tx + (v == 1) - (v == 2), vy = ty + (v == 3) - (v == 4);
                    int k = tex[vy * lado + vx];
                    k = (k & ~0x18) | ((k & 0x08) << 1) | ((k & 0x10) >> 1);
                    u32 e = ((clut[k] >> 24) & 0xFF) < 0x40 ? (u32)fundo : clut[k];
                    ok = PERTO(pxl, e);
                }
                int k = tex[ty * lado + tx];
                k = (k & ~0x18) | ((k & 0x08) << 1) | ((k & 0x10) >> 1);
                if (((clut[k] >> 24) & 0xFF) < 0x40) {
                    furos++;
                    if (PERTO(pxl, (u32)fundo)) furos_ok++;
                }
                total++;
                if (!ok) ruins++;
            }
    }
#undef PERTO
#undef CANAL
    free(l);
    int ok = total > 0 && furos > 0 && furos_ok * 100 >= furos * 95 && ruins * 100 <= total;
    snprintf(msg, (size_t)max, "a textura do jogador (%dx%d) com o teste de alfa: %d texels recortados, %d deixaram o fundo; %d de %d pixels fora da conta",
             lado, lado, furos, furos_ok, ruins, total);
    return ok;
}

int Mundo_TesteSpritesTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max)
{
    (void)z;
    /* o atlas do teste: 16x16 em 8 bits, a borda de 2 texels transparente (a cor 0) e o meio vermelho (a cor 1) */
    static unsigned char tex[16 * 16] __attribute__((aligned(16)));
    static unsigned int clut[256] __attribute__((aligned(16)));
    for (int y = 0; y < 16; y++)
        for (int x = 0; x < 16; x++) tex[y * 16 + x] = (x < 2 || x > 13 || y < 2 || y > 13) ? 0 : 1;
    memset(clut, 0, sizeof clut);
    clut[1] = 200u | (40u << 8) | (40u << 16) | (0x80u << 24);
    int t_end = graph_vram_allocate(64, 16, GS_PSM_8, GRAPH_ALIGN_BLOCK);
    int c_end = t_end >= 0 ? graph_vram_allocate(16, 16, GS_PSM_32, GRAPH_ALIGN_BLOCK) : -1;
    if (t_end < 0 || c_end < 0) {
        if (t_end >= 0) graph_vram_free(t_end);
        snprintf(msg, (size_t)max, "a textura do teste nao coube na VRAM");
        return 0;
    }
    Enviar(tex, 16, 16, GS_PSM_8, t_end, 64);
    Enviar(clut, 16, 16, GS_PSM_32, c_end, 64);
#ifdef PS2_TELA16
    const int z16 = 1, folga = 14;
#else
    const int z16 = 0, folga = 4;
#endif
    /* o sprite: 32x32 pixels com o pé em (400, 132) (de x 384 a 416 e de y 100 a 132); a matriz põe x, y direto na tela
     * (w = 1), como no teste das partículas */
    const float px = 1.0f / 2048.0f;
    static VECTOR c[4] __attribute__((aligned(16))) = { { -16, 0, 0, 1 }, { -16, 32, 0, 1 }, { 16, 0, 0, 1 }, { 16, 32, 0, 1 } };
    MATRIX m __attribute__((aligned(16))) = { px, 0, 0, 0, 0, px, 0, 0, 0, 0, 1, 0, (400.0f - 320.0f) * px, (224.0f - 132.0f) * px, 0.5f, 1.0f };
    const float uv[4] = { 0.0f, 0.0f, 1.0f, 1.0f };
    static u32 saida[12][4] __attribute__((aligned(16)));
    int proj = Spr_Projetar(m, (const VECTOR *)c, uv, z16, saida);
    /* os Z das paredes em volta do Z do sprite: a de trás na metade, a sonda entre as duas, a da frente acima */
    u32 zs = saida[2][2], z_atras = zs / 2, z_sonda = zs - zs / 8, z_frente = zs + zs / 4;
    static qword_t pac[96] __attribute__((aligned(64)));
    qword_t *q = pac;
    /* o fundo cinza com o Z zero; a parede de trás (azul) à direita; o sprite; a parede da frente (verde) à esquerda, por
     * cima; a sonda amarela sobre o meio e a borda direita do sprite */
    q = Retangulo(q, frame, 370, 90, 430, 140, 0x3C3C3Cu, 0, 1);
    q = Retangulo(q, frame, 404, 96, 424, 136, 0xC80000u, z_atras, 2);
    q = PrefixoSprite(q, t_end, c_end, 64, 16);
    if (proj) q = FaixaSprite(q, (const u32(*)[4])saida);
    q = VoltaSprite(q);
    q = Retangulo(q, frame, 384, 96, 396, 136, 0x00C800u, z_frente, 2);
    q = Retangulo(q, frame, 406, 108, 416, 124, 0x00C8C8u, z_sonda, 2);
    q = VoltaSprite(q);
    q = draw_finish(q);
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    dma_wait_fast();
    draw_wait_finish();
    graph_vram_free(t_end);
    int w = (int)frame->width;
    u32 *l = (u32 *)memalign(64, (size_t)w * 48 * 4);
    if (!l) {
        snprintf(msg, (size_t)max, "sem memoria para ler a tela");
        return 0;
    }
    Tela_Ler(frame, l, 0, 92, w, 48);
    u32 frente = l[(116 - 92) * w + 390], meio = l[(116 - 92) * w + 409], sonda = l[(116 - 92) * w + 414], topo = l[(101 - 92) * w + 400],
        fundo = l[(116 - 92) * w + 376];
    free(l);
#define PERTO(v, r, g, b) (abs((int)((v) & 0xFF) - (r)) <= folga && abs((int)(((v) >> 8) & 0xFF) - (g)) <= folga && abs((int)(((v) >> 16) & 0xFF) - (b)) <= folga)
    int ok_frente = PERTO(frente, 0, 200, 0);  /* a parede da frente esconde o sprite */
    int ok_meio = PERTO(meio, 200, 40, 40);    /* o sprite tapa a parede de trás e segura a sonda (pelo Z dele) */
    int ok_sonda = PERTO(sonda, 200, 200, 0);  /* a borda transparente não gravou o Z: a sonda passou */
    int ok_topo = PERTO(topo, 60, 60, 60);     /* nem a cor */
    int ok_fundo = PERTO(fundo, 60, 60, 60);
#undef PERTO
    snprintf(msg, (size_t)max, "parede da frente %06X (%s), meio do sprite %06X (%s), borda transparente sob a sonda %06X (%s), borda de cima %06X (%s), fundo %06X",
             (unsigned)(frente & 0xFFFFFF), ok_frente ? "esconde" : "NAO esconde", (unsigned)(meio & 0xFFFFFF), ok_meio ? "vermelho na frente" : "ERRADO",
             (unsigned)(sonda & 0xFFFFFF), ok_sonda ? "sem Z" : "GRAVOU Z", (unsigned)(topo & 0xFFFFFF), ok_topo ? "sem cor" : "PINTOU", (unsigned)(fundo & 0xFFFFFF));
    return proj && ok_frente && ok_meio && ok_sonda && ok_topo && ok_fundo;
}
#endif

#ifndef PS2_DESENHO_PS2GL
int Mundo_TesteCamada2dTela(framebuffer_t *frame, zbuffer_t *z, char *msg, int max)
{
    /* a textura do teste (a mesma do SPRITETELA): 16x16 em 8 bits, a borda de 2 texels transparente e o meio vermelho */
    static unsigned char tex[16 * 16] __attribute__((aligned(16)));
    static unsigned int clut[256] __attribute__((aligned(16)));
    for (int y = 0; y < 16; y++)
        for (int x = 0; x < 16; x++) tex[y * 16 + x] = (x < 2 || x > 13 || y < 2 || y > 13) ? 0 : 1;
    memset(clut, 0, sizeof clut);
    clut[1] = 200u | (40u << 8) | (40u << 16) | (0x80u << 24);
    int t_end = graph_vram_allocate(64, 16, GS_PSM_8, GRAPH_ALIGN_BLOCK);
    int c_end = t_end >= 0 ? graph_vram_allocate(16, 16, GS_PSM_32, GRAPH_ALIGN_BLOCK) : -1;
    if (t_end < 0 || c_end < 0) {
        if (t_end >= 0) graph_vram_free(t_end);
        snprintf(msg, (size_t)max, "a textura do teste nao coube na VRAM");
        return 0;
    }
    Enviar(tex, 16, 16, GS_PSM_8, t_end, 64);
    Enviar(clut, 16, 16, GS_PSM_32, c_end, 64);
    /* o atlas do teste no último lugar, só durante o teste */
    const int at = SPR_ATLAS_MAX - 1;
    int g_tex = s_spr_tex[at], g_clut = s_spr_clut[at], g_buf = s_spr_buf[at], g_lado = s_spr_lado[at];
    s_spr_tex[at] = t_end;
    s_spr_clut[at] = c_end;
    s_spr_buf[at] = 64;
    s_spr_lado[at] = 16;
    C2dItem antes[C2D_MAX];
    for (int n = 0; n < C2D_MAX; n++) {
        const C2dItem *it = C2d_Item(n);
        if (it) antes[n] = *it;
        else antes[n].tipo = C2D_NADA;
    }
    C2d_Limpar();
    /* o vermelho cheio; o azul pela metade (alfa 64) sobre a metade direita dele; a barra verde pela metade; a imagem do
     * atlas na escala 2 (32x32) com a borda transparente */
    C2d_Retangulo(0, 100, 100, 40, 20, 200, 40, 40, 128);
    C2d_Retangulo(1, 120, 100, 20, 20, 40, 40, 200, 64);
    C2d_Barra(2, 100, 140, 40, 10, 0.5f, 40, 200, 40);
    C2d_ImagemRet(3, at, 0, 0, 16, 16, 200, 100, 2.0f);
    static qword_t pac[220] __attribute__((aligned(64)));
    qword_t *q = pac;
    q = Retangulo(q, frame, 90, 90, 260, 160, 0x3C3C3Cu, 0, 1); /* o fundo cinza 60 */
    q = EmitirCamada2d(q, frame, z);
    q = draw_finish(q);
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    dma_wait_fast();
    draw_wait_finish();
    C2d_Limpar();
    for (int n = 0; n < C2D_MAX; n++) {
        const C2dItem *it = &antes[n];
        if (it->tipo == C2D_RETANGULO) C2d_Retangulo(n, it->x, it->y, it->l, it->a, it->r, it->g, it->b, it->alfa);
        else if (it->tipo == C2D_BARRA) C2d_Barra(n, it->x, it->y, it->l, it->a, it->valor, it->r, it->g, it->b);
        else if (it->tipo == C2D_IMAGEM) C2d_ImagemRet(n, it->atlas, it->u, it->v, it->ul, it->ua, it->x, it->y, it->ul ? (float)it->l / (float)it->ul : 1.0f);
    }
    s_spr_tex[at] = g_tex;
    s_spr_clut[at] = g_clut;
    s_spr_buf[at] = g_buf;
    s_spr_lado[at] = g_lado;
    graph_vram_free(t_end);
    int w = (int)frame->width;
    u32 *l = (u32 *)memalign(64, (size_t)w * 64 * 4);
    if (!l) {
        snprintf(msg, (size_t)max, "sem memoria para ler a tela");
        return 0;
    }
    Tela_Ler(frame, l, 0, 96, w, 64);
#define PX(x, y) l[((y) - 96) * w + (x)]
    u32 cheio = PX(110, 110), meio = PX(130, 110), barra = PX(105, 145), vazio = PX(135, 145), img = PX(216, 116), borda = PX(201, 101);
    free(l);
#undef PX
#ifdef PS2_TELA16
    const int folga = 14;
#else
    const int folga = 5;
#endif
#define PERTO(v, r, g, b) (abs((int)((v) & 0xFF) - (r)) <= folga && abs((int)(((v) >> 8) & 0xFF) - (g)) <= folga && abs((int)(((v) >> 16) & 0xFF) - (b)) <= folga)
    int ok_cheio = PERTO(cheio, 200, 40, 40);
    int ok_meio = PERTO(meio, 120, 40, 120);   /* 200 + (40 - 200) / 2 e 40 + (200 - 40) / 2 */
    int ok_barra = PERTO(barra, 40, 200, 40);
    int ok_vazio = PERTO(vazio, 30, 30, 30);   /* o fundo 60 com o escuro 20 a 96/128: 60 + (20 - 60) * 0,75 */
    int ok_img = PERTO(img, 200, 40, 40);
    int ok_borda = PERTO(borda, 60, 60, 60);   /* a borda transparente não pinta */
#undef PERTO
    snprintf(msg, (size_t)max, "cheio %06X, meio alfa %06X (~787828), barra %06X e vazio %06X (~1E1E1E), imagem %06X, borda %06X (o fundo)",
             (unsigned)(cheio & 0xFFFFFF), (unsigned)(meio & 0xFFFFFF), (unsigned)(barra & 0xFFFFFF), (unsigned)(vazio & 0xFFFFFF), (unsigned)(img & 0xFFFFFF),
             (unsigned)(borda & 0xFFFFFF));
    return ok_cheio && ok_meio && ok_barra && ok_vazio && ok_img && ok_borda;
}
#endif

/* uma textura de 8 ou 4 bits e a paleta para a VRAM (depois da tela e do zbuffer); 0 = não coube. A paleta de 16 cores
 * (4 bits) fica num retângulo de 8x2 (o CSM1 do GS para o PSMT4, em ordem); a de 256, em 16x16 (a ordem CSM1 já vem
 * pronta do Studio). */
#ifdef PS2_DESENHO_VU1
/* as palavras de VRAM de uma textura e da paleta dela (a mesma conta do CarregarUma) */
static int PalavrasTextura(int lado, int bits, int arrumada)
{
    int psm = bits == 4 ? GS_PSM_4 : GS_PSM_8, buf = bits == 4 ? (lado < 128 ? 128 : lado) : (lado < 64 ? 64 : lado);
    if (arrumada && (lado < 128 || lado % 128 != 0)) arrumada = 0;
    return graph_vram_size(buf, lado, psm, arrumada ? GRAPH_ALIGN_PAGE : GRAPH_ALIGN_BLOCK) +
           graph_vram_size(bits == 4 ? 8 : 16, bits == 4 ? 2 : 16, GS_PSM_32, GRAPH_ALIGN_BLOCK);
}
#endif

/* DT-230: algum texel da textura de 8 bits usa uma entrada da paleta com alfa abaixo de 64 de 128 (o recorte das pontas do
 * cabelo que o editor de personagem grava)? A paleta está na ordem CSM1 do GS (os blocos 8..15 e 16..23 de cada 32 trocados). */
static int TemRecorte(const unsigned char *tex, int lado, const unsigned int *clut)
{
    for (int i = 0; i < lado * lado; i++) {
        int k = tex[i];
        k = (k & ~0x18) | ((k & 0x08) << 1) | ((k & 0x10) >> 1);
        if (((clut[k] >> 24) & 0xFF) < 0x40) return 1;
    }
    return 0;
}

/* HE4 (28/11/2026): a transparência de um modelo pela paleta (o Studio grava o alfa só no objeto com "transparencia"):
 * 0 = opaco (todo alfa em 0x80), 1 = recorte (só alfas abaixo de 0x40 e cheios: as folhas, a grade), 2 = mistura (algum alfa
 * no meio: o vidro). Conta só as entradas usadas por algum texel (8 bits na ordem CSM1; 4 bits na ordem comum). */
static int TransparenciaDaPaleta(const unsigned char *tex, int lado, int bits, const unsigned int *clut)
{
    unsigned char usada[256];
    memset(usada, 0, sizeof usada);
    int n = bits == 4 ? lado * lado / 2 : lado * lado;
    for (int i = 0; i < n; i++) {
        if (bits == 4) {
            usada[tex[i] & 0x0F] = 1;
            usada[tex[i] >> 4] = 1;
        } else usada[(tex[i] & ~0x18) | ((tex[i] & 0x08) << 1) | ((tex[i] & 0x10) >> 1)] = 1;
    }
    int r = 0;
    for (int k = 0; k < (bits == 4 ? 16 : 256); k++) {
        if (!usada[k]) continue;
        int a = (int)((clut[k] >> 24) & 0xFF);
        if (a >= 0x08 && a <= 0x78) return 2;
        if (a < 0x40) r = 1;
    }
    return r;
}

#ifdef PS2_DESENHO_VU1
/* HE4: os registradores do GS em volta dos objetos transparentes, mandados pela VIF1 entre os lotes (como a volta da
 * sombra): o recorte liga o teste de alfa (o texel abaixo de 0x40 não pinta nem grava o Z); a mistura põe o ALPHA comum
 * ((Cs - Cd) * As + Cd) e o Z sem gravar (o vidro não tapa o que vem depois). Cada um tem a volta. */
#define MUNDO_MISTURA 64 /* os objetos por mistura de um quadro (os de mais ficam no desenho comum) */
static qword_t s_he4_rec[2] __attribute__((aligned(16))), s_he4_recvolta[2] __attribute__((aligned(16)));
static qword_t s_he4_mis[3] __attribute__((aligned(16))), s_he4_misvolta[2] __attribute__((aligned(16)));
static void PrefixosTransparencia(const zbuffer_t *z)
{
    s_he4_rec[0].dw[0] = GIF_SET_TAG(1, 1, 0, 0, GIF_FLG_PACKED, 1);
    s_he4_rec[0].dw[1] = GIF_REG_AD;
    s_he4_rec[1].dw[0] = GS_SET_TEST(1, 5, 0x40, 0, 0, 0, 1, 2);
    s_he4_rec[1].dw[1] = GS_REG_TEST_1;
    s_he4_recvolta[0] = s_he4_rec[0];
    s_he4_recvolta[1].dw[0] = GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 2);
    s_he4_recvolta[1].dw[1] = GS_REG_TEST_1;
    s_he4_mis[0].dw[0] = GIF_SET_TAG(2, 1, 0, 0, GIF_FLG_PACKED, 1);
    s_he4_mis[0].dw[1] = GIF_REG_AD;
    s_he4_mis[1].dw[0] = GS_SET_ALPHA(0, 1, 0, 1, 0);
    s_he4_mis[1].dw[1] = GS_REG_ALPHA;
    s_he4_mis[2].dw[0] = GS_SET_ZBUF(z->address >> 11, z->zsm, 1);
    s_he4_mis[2].dw[1] = GS_REG_ZBUF;
    s_he4_misvolta[0] = s_he4_rec[0];
    s_he4_misvolta[1].dw[0] = GS_SET_ZBUF(z->address >> 11, z->zsm, z->mask);
    s_he4_misvolta[1].dw[1] = GS_REG_ZBUF;
}
#endif

/* DT-230: com recorte, a textura leva o alfa da paleta (TCC) para o teste de alfa do desenho */
static void LigarRecorte(Pedaco *pd, const unsigned char *tex, int lado, const unsigned int *clut)
{
    pd->recorte = pd->com_textura && TemRecorte(tex, lado, clut);
    if (!pd->recorte) return;
    pd->tex.info.components = TEXTURE_COMPONENTS_RGBA;
    draw_texturebuffer(pd->tex0, 0, &pd->tex, &pd->clut);
}

/* o prefixo do lote da VU1 com o recorte (DT-230): o TEX0 dado e o teste de alfa (o pixel com alfa < 64 de 128 não pinta
 * nem grava o Z, como as partes com alfa do RenderWare); depois do desenho vai o s_volta_alfa */
#ifdef PS2_DESENHO_VU1
static const qword_t *PrefixoRecorte(qword_t pre[3], const qword_t *tex0)
{
    pre[0].dw[0] = GIF_SET_TAG(2, 0, 0, 0, GIF_FLG_PACKED, 1);
    pre[0].dw[1] = GIF_REG_AD;
    pre[1] = tex0[1];
    pre[2].dw[0] = GS_SET_TEST(1, 5, 0x40, 0, 0, 0, 1, 2);
    pre[2].dw[1] = GS_REG_TEST_1;
    return pre;
}

/* P00 item 4 (21/11): o prefixo do jogador. O TEX0 dado, o TEX1 bilinear (MMAG e MMIN lineares: a textura do personagem
 * não fica quadriculada de perto) e, com o recorte, o teste de alfa do PrefixoRecorte. Devolve o número de qwords.
 * Depois do jogador vai o s_volta_tex1 (o TEX1 sem filtro: o resto do mundo segue como sempre). */
static qword_t s_volta_tex1[2] __attribute__((aligned(16))) = {
    { .dw = { GIF_SET_TAG(1, 1, 0, 0, GIF_FLG_PACKED, 1), GIF_REG_AD } },
    { .dw = { GS_SET_TEX1(0, 0, 0, 0, 0, 0, 0), GS_REG_TEX1 } },
};

static int PrefixoJogador(qword_t pre[4], const qword_t *tex0, int recorte)
{
    int regs = recorte ? 3 : 2;
    pre[0].dw[0] = GIF_SET_TAG(regs, 0, 0, 0, GIF_FLG_PACKED, 1);
    pre[0].dw[1] = GIF_REG_AD;
    pre[1] = tex0[1];
    pre[2].dw[0] = GS_SET_TEX1(0, 0, 1, 1, 0, 0, 0);
    pre[2].dw[1] = GS_REG_TEX1;
    if (recorte) {
        pre[3].dw[0] = GS_SET_TEST(1, 5, 0x40, 0, 0, 0, 1, 2);
        pre[3].dw[1] = GS_REG_TEST_1;
    }
    return regs + 1;
}
#endif

/* o espaço de uma textura de objeto na VRAM: o da região da sala (no modo sala) ou o da pilha do GS */
static int VramObjeto(int largura, int altura, int psm, int alinha)
{
#if defined(PS2_PACOTE_SALAS) && !defined(PS2_DESENHO_PS2GL)
    if (s_vsala_ini >= 0) {
        int palavras = graph_vram_size(largura, altura, psm, alinha), passo = alinha == GRAPH_ALIGN_PAGE ? 2048 : 64;
        int lugar = (s_vsala_ini + s_vsala_uso + passo - 1) / passo * passo;
        if (lugar + palavras > s_vsala_ini + VRAM_SALA_KB * 256) {
            s_vsala_falhas++;
            return -1;
        }
        s_vsala_uso = lugar + palavras - s_vsala_ini;
        if (s_vsala_uso > s_vsala_pico) s_vsala_pico = s_vsala_uso;
        return lugar;
    }
#endif
    return graph_vram_allocate(largura, altura, psm, alinha);
}

/* ------------------------------------------------------------------ F24: os mipmaps */

#define MIP_NIVEIS 3 /* até 3 níveis abaixo do original (o MIPTBP1); o menor com 8 texels de lado */

/* a cor do índice i: na paleta de 256 o lugar é o da ordem CSM1 (os bits 3 e 4 trocados) */
static u32 MipCor(const unsigned int *clut, int bits, int i)
{
    return bits == 4 ? clut[i & 15] : clut[(i & ~0x18) | ((i & 0x08) << 1) | ((i & 0x10) >> 1)];
}

static int MipLe(const unsigned char *t, int lado, int bits, int x, int y)
{
    int p = y * lado + x;
    return bits == 4 ? (t[p >> 1] >> ((p & 1) * 4)) & 15 : t[p];
}

static void MipPoe(unsigned char *t, int lado, int bits, int x, int y, int v)
{
    int p = y * lado + x;
    if (bits == 4) t[p >> 1] = (unsigned char)((t[p >> 1] & ~(15 << ((p & 1) * 4))) | (v << ((p & 1) * 4)));
    else t[p] = (unsigned char)v;
}

/* Um nível abaixo (lado/2): a média dos 4 texels pela paleta e o índice da cor mais perto (R, G, B e A). Só na carga. */
static void MipNivel(const unsigned char *src, int lado, int bits, const unsigned int *clut, unsigned char *dst)
{
    int n = lado / 2, cores = bits == 4 ? 16 : 256;
    for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++) {
            int s[4] = { 0, 0, 0, 0 };
            for (int k = 0; k < 4; k++) {
                u32 c = MipCor(clut, bits, MipLe(src, lado, bits, 2 * x + (k & 1), 2 * y + (k >> 1)));
                for (int e = 0; e < 4; e++) s[e] += (int)((c >> (8 * e)) & 0xFF);
            }
            int melhor = 0, menor = 0x7FFFFFFF;
            for (int i = 0; i < cores && menor; i++) {
                u32 c = MipCor(clut, bits, i);
                int d = 0;
                for (int e = 0; e < 4; e++) {
                    int v = (int)((c >> (8 * e)) & 0xFF) * 4 - s[e];
                    d += v * v;
                }
                if (d < menor) menor = d, melhor = i;
            }
            MipPoe(dst, n, bits, x, y, melhor);
        }
}

/* O K do TEX1 (em 1/16) para o tamanho do texel no mundo: o GS faz LOD = log2(w) + K (L = 0) e a câmera põe 512 pixels
 * por metro a 1 m (o create_view_screen de -3 a 3 com o aspecto 4:3: 2048 x 0,25); o nível 0 vale enquanto o texel tem
 * 1 pixel ou mais */
static int MipK(float texel)
{
    if (texel <= 0.0f) return 0;
    int k = (int)(-16.0f * log2f(512.0f * texel) - 0.5f);
    return k < -2048 ? -2048 : (k > 2047 ? 2047 : k);
}

/* O tamanho de um texel no mundo pela malha: a soma das arestas no mundo sobre a soma no S,T vezes o lado */
static float MipTexel(const float *pos, const float *st, int verts, int lado)
{
    float mundo = 0.0f, uv = 0.0f;
    for (int v = 0; v + 2 < verts && v < 300; v += 3)
        for (int a = 0; a < 3; a++) {
            int b = v + (a + 1) % 3, c = v + a;
            float dx = pos[b * 3] - pos[c * 3], dy = pos[b * 3 + 1] - pos[c * 3 + 1], dz = pos[b * 3 + 2] - pos[c * 3 + 2];
            float ds = st[b * 2] - st[c * 2], dt = st[b * 2 + 1] - st[c * 2 + 1];
            mundo += sqrtf(dx * dx + dy * dy + dz * dz);
            uv += sqrtf(ds * ds + dt * dt);
        }
    return uv > 0.0f ? mundo / (uv * (float)lado) : 0.0f;
}

/* Sobe os níveis abaixo da textura já na VRAM e monta o MIPTBP1 e o TEX1 do pedaço (trilinear: MMIN 5; de perto sem
 * filtro, como o resto do mundo). Devolve quantos níveis subiram (0 = sem mipmaps). */
static int CarregarMips(Pedaco *pd, const unsigned char *tex, const unsigned int *clut, int lado, int bits, int k16, int *bytes)
{
    int tbp[MIP_NIVEIS] = { 0, 0, 0 }, tbw[MIP_NIVEIS] = { 1, 1, 1 }, n = 0;
    unsigned char *buf[2] = { 0, 0 };
    const unsigned char *src = tex;
    for (int l = 1; l <= MIP_NIVEIS && (lado >> l) >= 8; l++) {
        int s = lado >> (l - 1), d = s / 2;
        unsigned char *dst = buf[l & 1] ? buf[l & 1] : (buf[l & 1] = (unsigned char *)memalign(64, (size_t)(bits == 4 ? lado * lado / 8 : lado * lado / 4)));
        if (!dst) break;
        MipNivel(src, s, bits, clut, dst);
        int psm = bits == 4 ? GS_PSM_4 : GS_PSM_8, w = bits == 4 ? (d < 128 ? 128 : d) : (d < 64 ? 64 : d);
        int end = VramObjeto(w, d, psm, GRAPH_ALIGN_BLOCK);
        if (end < 0) break;
        Enviar(dst, d, d, psm, end, w);
        Doutor_Vram("mipmap", end, graph_vram_size(w, d, psm, GRAPH_ALIGN_BLOCK));
        *bytes += graph_vram_size(w, d, psm, GRAPH_ALIGN_BLOCK) * 4;
        tbp[n] = end >> 6;
        tbw[n] = w >> 6;
        n++;
        src = dst;
    }
    free(buf[0]);
    free(buf[1]);
    if (n == 0) return 0;
    pd->mip[0].dw[0] = GIF_SET_TAG(2, 0, 0, 0, GIF_FLG_PACKED, 1);
    pd->mip[0].dw[1] = GIF_REG_AD;
    pd->mip[1].dw[0] = GS_SET_MIPTBP1(tbp[0], tbw[0], tbp[1], tbw[1], tbp[2], tbw[2]);
    pd->mip[1].dw[1] = GS_REG_MIPTBP1;
    pd->mip[2].dw[0] = GS_SET_TEX1(0, n, 0, 5, 0, 0, k16 & 0xFFF);
    pd->mip[2].dw[1] = GS_REG_TEX1;
    pd->mip_n = 3;
    return n;
}

/* F24: os níveis do objeto k, se ele pediu ("mipmap": true) e a textura veio em linhas (não arrumada para o GS). */
static void MipDoModelo(int k, const Ps2ModeloIa *mo, int *bytes)
{
    if (!(mo->tex_bits & PACOTE_TEX_MIP) || (mo->tex_bits & PACOTE_TEX_GS) || !mo->tex || !mo->st) return;
    CarregarMips(&s_mtex[k], mo->tex, mo->clut, mo->tex_lado, (mo->tex_bits & 0xFF) == 4 ? 4 : 8,
                 MipK(MipTexel(mo->pos, mo->st, mo->verts, mo->tex_lado)), bytes);
}

static int CarregarUma(Pedaco *pd, const unsigned char *tex, const unsigned int *clut, int lado, int bits, int arrumada, int *bytes)
{
    pd->mip_n = 0; /* F24: os mipmaps vêm depois, pelo CarregarMips */
    int psm = bits == 4 ? GS_PSM_4 : GS_PSM_8;
    /* a largura do buffer do GS é em múltiplos de 64; no PSMT4, de 128 (a página dele tem 128 de largura) */
    int buf = bits == 4 ? (lado < 128 ? 128 : lado) : (lado < 64 ? 64 : lado);
    int cl = bits == 4 ? 8 : 16, ca = bits == 4 ? 2 : 16;
    /* arrumada para o GS (PACOTE.BIN v2): o arranjo é por página, então a textura começa numa página */
    if (arrumada && (lado < 128 || lado % 128 != 0)) arrumada = 0;
    int alinha = arrumada ? GRAPH_ALIGN_PAGE : GRAPH_ALIGN_BLOCK;
    int t_words = graph_vram_size(buf, lado, psm, alinha);
    int c_words = graph_vram_size(cl, ca, GS_PSM_32, GRAPH_ALIGN_BLOCK);
    int t_end = VramObjeto(buf, lado, psm, alinha);
    if (t_end < 0) return 0;
    int c_end = VramObjeto(cl, ca, GS_PSM_32, GRAPH_ALIGN_BLOCK);
    if (c_end < 0) return 0; /* a textura coube e a paleta não: o espaço da textura fica perdido (só no limite da VRAM) */
    {
        pd->tex.address = t_end;
        pd->tex.width = buf;
        pd->tex.psm = psm;
        pd->tex.info.width = draw_log2(lado);
        pd->tex.info.height = draw_log2(lado);
        pd->tex.info.components = TEXTURE_COMPONENTS_RGB;
        pd->tex.info.function = TEXTURE_FUNCTION_MODULATE;
        pd->clut.address = c_end;
        pd->clut.psm = GS_PSM_32;
        pd->clut.storage_mode = CLUT_STORAGE_MODE1;
        pd->clut.start = 0;
        pd->clut.load_method = CLUT_LOAD;
        if (arrumada) /* os bytes já na ordem da memória do GS: sobem como um retângulo de 32 bits (lado/2 de largura) */
            Enviar(tex, lado / 2, bits == 4 ? lado / 4 : lado / 2, GS_PSM_32, t_end, lado / 2);
        else
            Enviar(tex, lado, lado, psm, t_end, buf);
        pd->tex_gs = arrumada;
        Enviar(clut, cl, ca, GS_PSM_32, c_end, 64);
        Doutor_Vram("textura", t_end, t_words);
        Doutor_Vram("paleta", c_end, c_words);
        draw_texturebuffer(pd->tex0, 0, &pd->tex, &pd->clut);
        pd->com_textura = 1;
        *bytes += (t_words + c_words) * 4;
    }
    return 1;
}

int Mundo_TexturasNoAnel(void) { return s_n_anel; }

/* As paletas por faixa (item 53f): a CLUT de cada variação na VRAM (1 KB cada) e o TEX0 dela com a mesma textura. A 0 é a
 * que o CarregarUma já subiu. Devolve quantas ficaram (as que não couberem ficam de fora). */
static int CarregarPaletas(const Pedaco *pd, const unsigned int *pals, int n, qword_t (**saida)[2], int *bytes)
{
    if (*saida) free(*saida);
    *saida = 0;
    if (!pd->com_textura || !pals || n < 2) return 0;
    if (n > PERS_MAX_PALETAS) n = PERS_MAX_PALETAS;
    qword_t (*tex0v)[2] = (qword_t(*)[2])memalign(16, (size_t)n * sizeof *tex0v);
    if (!tex0v) return 0;
    *saida = tex0v;
    memcpy(tex0v[0], pd->tex0, sizeof pd->tex0);
    int c_words = graph_vram_size(16, 16, GS_PSM_32, GRAPH_ALIGN_BLOCK);
    for (int k = 1; k < n; k++) {
        /* DT-488: pelo VramObjeto, para no modo sala ir na região da sala (a pilha do GS não volta: vazava a cada troca) */
        int c_end = VramObjeto(16, 16, GS_PSM_32, GRAPH_ALIGN_BLOCK);
        if (c_end < 0) return k;
        Enviar(pals + 256 * k, 16, 16, GS_PSM_32, c_end, 64);
        Doutor_Vram("paleta", c_end, c_words);
        clutbuffer_t cb = pd->clut;
        cb.address = c_end;
        texbuffer_t tb = pd->tex;
        draw_texturebuffer(tex0v[k], 0, &tb, &cb);
        *bytes += c_words * 4;
    }
    return n;
}

#ifdef PS2_DESENHO_VU1
/* o TEX0 do ator com a paleta k (a base se k não existe) */
static const qword_t *Tex0Ator(const AtorTipo *a, int k) { return k > 0 && k < a->pal_n ? a->tex0v[k] : a->tex.tex0; }
#endif

int Mundo_TesteAnel(framebuffer_t *frame, zbuffer_t *z, char *msg, int max)
{
#ifndef PS2_DESENHO_VU1
    (void)frame;
    (void)z;
    snprintf(msg, (size_t)max, "o anel de texturas e da cadeia da VU1");
    return -1;
#else
    /* 3 texturas de 64x64 em 8 bits (cada uma toda de uma cor) num anel de 2 espaços: a 3ª cai no espaço da 1ª. Os 3
     * quadrados (40 px, em x = 100, 160 e 220; y = 300) têm de sair cada um com a sua cor: se a subida da 3ª passasse
     * na frente do desenho da 1ª, o 1º quadrado sairia com a cor da 3ª */
    static Anel anel;
    if (!anel.espacos && !Anel_Iniciar(&anel, 2, 64, "anel (teste)")) {
        snprintf(msg, (size_t)max, "os 2 espacos do anel de teste nao couberam na VRAM");
        return 0;
    }
    static u8 tex[64 * 64] __attribute__((aligned(16)));
    static u32 clut[3][256] __attribute__((aligned(16)));
    static const u8 cores[3][3] = { { 200, 40, 40 }, { 40, 200, 40 }, { 40, 40, 200 } };
    memset(tex, 0, sizeof tex);
    for (int i = 0; i < 3; i++)
        for (int c = 0; c < 256; c++) clut[i][c] = cores[i][0] | (cores[i][1] << 8) | (cores[i][2] << 16) | (0x80u << 24);
    AnelTex at[3];
    for (int i = 0; i < 3; i++)
        if (!Anel_Preparar(&anel, &at[i], tex, clut[i], 64, 8, 0)) {
            snprintf(msg, (size_t)max, "Anel_Preparar recusou a textura %d", i);
            return 0;
        }
    static VECTOR pos[3][6] __attribute__((aligned(16)));
    static VECTOR st[6] __attribute__((aligned(16))) = { { 0, 0, 1, 1 }, { 1, 0, 1, 1 }, { 1, 1, 1, 1 }, { 0, 0, 1, 1 }, { 1, 1, 1, 1 }, { 0, 1, 1, 1 } };
    static u32 cinza[6][4] __attribute__((aligned(16)));
    for (int v = 0; v < 6; v++) {
        cinza[v][0] = cinza[v][1] = cinza[v][2] = cinza[v][3] = 0x80;
        for (int i = 0; i < 3; i++) {
            /* o quadrado i: de -1 a 1 em unidades de 20 px, deslocado 3 unidades (60 px) por quadrado */
            pos[i][v][0] = (st[v][0] * 2.0f - 1.0f) + 3.0f * (float)i;
            pos[i][v][1] = st[v][1] * 2.0f - 1.0f;
            pos[i][v][2] = 0.0f;
            pos[i][v][3] = 1.0f;
        }
    }
    const float u = 20.0f / 2048.0f;
    MATRIX mt __attribute__((aligned(16))) = { u, 0, 0, 0, 0, u, 0, 0, 0, 0, 0, 0, (100.0f - 320.0f) / 2048.0f, (224.0f - 300.0f) / 2048.0f, 0.5f, 1.0f };
    static qword_t pac[64] __attribute__((aligned(64)));
    qword_t *q = draw_disable_tests(pac, 0, z);
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    qword_t *fim = q;
    q = draw_enable_tests(q, 0, z);
    q = draw_finish(q);
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    Vu1_Comecar();
    Vu1_Direto(pac, (int)(fim - pac));
    Anel_Comecar(&anel);
    for (int i = 0; i < 3; i++) {
        texbuffer_t tb;
        clutbuffer_t cb;
        static qword_t tex0[3][2] __attribute__((aligned(16)));
        Anel_Usar(&anel, &at[i], &tb, &cb);
        draw_texturebuffer(tex0[i], 0, &tb, &cb);
        Vu1_Objeto(mt, pos[i], (const u32(*)[4])cinza, st, 6, tex0[i], 2);
    }
    Vu1_Direto(fim, (int)(q - fim));
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    draw_wait_finish();
    int w = (int)frame->width;
    u32 *lido = (u32 *)memalign(64, (size_t)w * 16 * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria para ler a tela");
        return 0;
    }
    Tela_Ler(frame, lido, 0, 292, w, 16);
    u32 achado[3];
    int pior = 0;
    for (int i = 0; i < 3; i++) {
        achado[i] = lido[8 * w + 100 + 60 * i] & 0xFFFFFF;
        for (int c = 0; c < 3; c++) {
            int d = abs((int)((achado[i] >> (8 * c)) & 0xFF) - cores[i][c]);
            if (d > pior) pior = d;
        }
    }
    free(lido);
#ifdef PS2_TELA16
    const int folga = 10;
#else
    const int folga = 2;
#endif
    int subidas1 = anel.subidas;
    /* F5 (o cache com LRU): os espaços ficaram com a 3ª e a 2ª. No quadro seguinte as duas não sobem de novo; depois a 1ª
     * e a 2ª: a 1ª tira a 2ª (a usada há mais tempo) e a 2ª tira a 3ª, 2 subidas */
    texbuffer_t tb2;
    clutbuffer_t cb2;
    Vu1_Comecar();
    Anel_Comecar(&anel);
    Anel_Usar(&anel, &at[1], &tb2, &cb2);
    Anel_Usar(&anel, &at[2], &tb2, &cb2);
    int subidas2 = anel.subidas, acertos2 = anel.acertos;
    Anel_Comecar(&anel);
    Anel_Usar(&anel, &at[0], &tb2, &cb2);
    Anel_Usar(&anel, &at[1], &tb2, &cb2);
    int subidas3 = anel.subidas;
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    snprintf(msg, (size_t)max, "3 texturas por um anel de 2 espacos (DIRECTHL + TEXFLUSH na cadeia da VIF1): %06X %06X %06X (esperado 2828C8 28C828 C82828; a %d), %d subidas; o cache (F5): as 2 que ficaram %d subidas e %d acertos, a 1a e a 2a de novo %d subidas (esperado 0, 2 e 2)",
             (unsigned)achado[0], (unsigned)achado[1], (unsigned)achado[2], pior, subidas1, subidas2, acertos2, subidas3);
    return pior <= folga && subidas1 == 3 && subidas2 == 0 && acertos2 == 2 && subidas3 == 2;
#endif
}

int Mundo_TesteTransparencia(framebuffer_t *frame, zbuffer_t *z, char *msg, int max)
{
    /* HE4: a paleta diz o tipo (opaca, recorte, mistura) */
    static u8 tex[64 * 64] __attribute__((aligned(16)));
    static u32 clut[4][256] __attribute__((aligned(16)));
    static const u8 cores[4][4] = { { 200, 40, 40, 0x80 }, { 40, 40, 200, 0x40 }, { 40, 200, 40, 0x00 }, { 40, 40, 200, 0x80 } };
    memset(tex, 0, sizeof tex);
    for (int i = 0; i < 4; i++)
        for (int c = 0; c < 256; c++) clut[i][c] = cores[i][0] | (cores[i][1] << 8) | (cores[i][2] << 16) | ((u32)cores[i][3] << 24);
    int tipos[3];
    for (int i = 0; i < 3; i++) tipos[i] = TransparenciaDaPaleta(tex, 64, 8, clut[i]);
#ifndef PS2_DESENHO_VU1
    (void)frame;
    (void)z;
    snprintf(msg, (size_t)max, "a paleta: opaca %d, mistura %d, recorte %d (esperado 0, 2, 1); o desenho da mistura e da VU1", tipos[0], tipos[1], tipos[2]);
    return tipos[0] == 0 && tipos[1] == 2 && tipos[2] == 1 ? -1 : 0;
#else
    /* o desenho: um quadrado vermelho opaco em x = 100 e o azul de alfa 0x40 por cima pela mistura (sai a metade de cada);
     * outro vermelho em x = 160 e o verde de alfa 0 por cima pelo recorte (não pinta: fica o vermelho) */
    static Anel anel;
    if (!anel.espacos && !Anel_Iniciar(&anel, 3, 64, "transparencia (teste)")) {
        snprintf(msg, (size_t)max, "os 3 espacos de teste nao couberam na VRAM");
        return 0;
    }
    AnelTex at[3];
    for (int i = 0; i < 3; i++)
        if (!Anel_Preparar(&anel, &at[i], tex, clut[i], 64, 8, 0)) {
            snprintf(msg, (size_t)max, "Anel_Preparar recusou a textura %d", i);
            return 0;
        }
    static VECTOR pos[2][6] __attribute__((aligned(16)));
    static VECTOR st[6] __attribute__((aligned(16))) = { { 0, 0, 1, 1 }, { 1, 0, 1, 1 }, { 1, 1, 1, 1 }, { 0, 0, 1, 1 }, { 1, 1, 1, 1 }, { 0, 1, 1, 1 } };
    static u32 cinza[6][4] __attribute__((aligned(16)));
    for (int v = 0; v < 6; v++) {
        cinza[v][0] = cinza[v][1] = cinza[v][2] = cinza[v][3] = 0x80;
        for (int i = 0; i < 2; i++) {
            pos[i][v][0] = (st[v][0] * 2.0f - 1.0f) + 3.0f * (float)i;
            pos[i][v][1] = st[v][1] * 2.0f - 1.0f;
            pos[i][v][2] = 0.0f;
            pos[i][v][3] = 1.0f;
        }
    }
    const float u = 20.0f / 2048.0f;
    MATRIX mt __attribute__((aligned(16))) = { u, 0, 0, 0, 0, u, 0, 0, 0, 0, 0, 0, (100.0f - 320.0f) / 2048.0f, (224.0f - 300.0f) / 2048.0f, 0.5f, 1.0f };
    static qword_t pac[64] __attribute__((aligned(64)));
    qword_t *q = draw_disable_tests(pac, 0, z);
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    qword_t *fim = q;
    q = draw_enable_tests(q, 0, z);
    q = draw_finish(q);
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    PrefixosTransparencia(z);
    static qword_t tex0[4][2] __attribute__((aligned(16)));
    texbuffer_t tb;
    clutbuffer_t cb;
    Vu1_Comecar();
    Vu1_Direto(pac, (int)(fim - pac));
    Anel_Comecar(&anel);
    /* os dois vermelhos opacos */
    Anel_Usar(&anel, &at[0], &tb, &cb);
    draw_texturebuffer(tex0[0], 0, &tb, &cb);
    Vu1_Objeto(mt, pos[0], (const u32(*)[4])cinza, st, 6, tex0[0], 2);
    Vu1_Objeto(mt, pos[1], (const u32(*)[4])cinza, st, 6, tex0[0], 2);
    /* o azul pela mistura em cima do 1º */
    Anel_Usar(&anel, &at[1], &tb, &cb);
    tb.info.components = TEXTURE_COMPONENTS_RGBA;
    draw_texturebuffer(tex0[1], 0, &tb, &cb);
    Vu1_Direto(s_he4_mis, 3);
    Vu1_Mistura(1);
    Vu1_Objeto(mt, pos[0], (const u32(*)[4])cinza, st, 6, tex0[1], 2);
    Vu1_Mistura(0);
    Vu1_Direto(s_he4_misvolta, 2);
    /* o verde pelo recorte em cima do 2º */
    Anel_Usar(&anel, &at[2], &tb, &cb);
    tb.info.components = TEXTURE_COMPONENTS_RGBA;
    draw_texturebuffer(tex0[2], 0, &tb, &cb);
    Vu1_Direto(s_he4_rec, 2);
    Vu1_Objeto(mt, pos[1], (const u32(*)[4])cinza, st, 6, tex0[2], 2);
    Vu1_Direto(s_he4_recvolta, 2);
    Vu1_Direto(fim, (int)(q - fim));
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    draw_wait_finish();
    int w = (int)frame->width;
    u32 *lido = (u32 *)memalign(64, (size_t)w * 16 * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria para ler a tela");
        return 0;
    }
    Tela_Ler(frame, lido, 0, 292, w, 16);
    u32 mis = lido[8 * w + 100] & 0xFFFFFF, rec = lido[8 * w + 160] & 0xFFFFFF;
    free(lido);
    int mr = (int)(mis & 0xFF), mg = (int)((mis >> 8) & 0xFF), mb = (int)((mis >> 16) & 0xFF);
    int rr = (int)(rec & 0xFF), rg = (int)((rec >> 8) & 0xFF), rb = (int)((rec >> 16) & 0xFF);
#ifdef PS2_TELA16
    const int folga = 12;
#else
    const int folga = 6;
#endif
    int mis_ok = abs(mr - 120) <= folga && abs(mg - 40) <= folga && abs(mb - 120) <= folga;
    int rec_ok = abs(rr - 200) <= folga && abs(rg - 40) <= folga && abs(rb - 40) <= folga;
    snprintf(msg, (size_t)max, "a paleta: opaca %d, mistura %d, recorte %d (esperado 0, 2, 1); a mistura do azul de alfa 0x40 sobre o vermelho %06X (esperado 782878), o recorte do verde de alfa 0 deixou %06X (esperado 2828C8)",
             tipos[0], tipos[1], tipos[2], (unsigned)mis, (unsigned)rec);
    return tipos[0] == 0 && tipos[1] == 2 && tipos[2] == 1 && mis_ok && rec_ok;
#endif
}

/* HE2 (22/11): os bytes da textura de um modelo (os índices e a paleta) e a soma FNV-1a deles. Um material do mapa cortado
 * em células vira vários modelos com a mesma textura: ela sobe uma vez só e os outros usam a mesma (TexturaRepetida) */
static int BytesIndices(const Ps2ModeloIa *mo) { return (mo->tex_bits & 0xFF) == 4 ? mo->tex_lado * mo->tex_lado / 2 : mo->tex_lado * mo->tex_lado; }
static int BytesPaleta(const Ps2ModeloIa *mo) { return (mo->tex_bits & 0xFF) == 4 ? 16 * 4 : 256 * 4; }
static u32 SomaTextura(const Ps2ModeloIa *mo)
{
    u32 h = 2166136261u;
    const unsigned char *p = mo->tex, *c = (const unsigned char *)mo->clut;
    for (int i = 0, n = BytesIndices(mo); i < n; i++) h = (h ^ p[i]) * 16777619u;
    for (int i = 0, n = BytesPaleta(mo); i < n; i++) h = (h ^ c[i]) * 16777619u;
    return h;
}
/* o modelo de antes (j < k) com a mesma textura já pronta, ou -1 */
static int TexturaRepetida(int k, const u32 *soma)
{
    const Ps2ModeloIa *a = &g_Modelos[k];
    for (int j = 0; j < k; j++) {
        const Ps2ModeloIa *b = &g_Modelos[j];
        if (b->tex_lado != a->tex_lado || b->tex_bits != a->tex_bits || soma[j] != soma[k] || !b->tex || !b->clut || !b->st) continue;
        if (b->tex == a->tex || (memcmp(b->tex, a->tex, (size_t)BytesIndices(a)) == 0 && memcmp(b->clut, a->clut, (size_t)BytesPaleta(a)) == 0))
            return j;
    }
    return -1;
}
static int s_tex_repetidas; /* quantas texturas de modelo não subiram de novo (a mesma de outro modelo) */
int Mundo_TexturasRepetidas(void) { return s_tex_repetidas; }

#if defined(PS2_PACOTE_SALAS) && !defined(PS2_DESENHO_PS2GL)
/* a textura do objeto k da sala, na primeira vez que ele é montado: a mesma de outro objeto já na sala é usada de novo */
static void TexturaDaSala(int k)
{
    const Ps2ModeloIa *mo = &g_Modelos[k];
    if (s_vsala_ini < 0 || k < 0 || k >= MODELOS_MAX || s_mtex[k].com_textura) return;
    if (mo->tex_lado <= 0 || !mo->tex || !mo->clut || !mo->st) return;
    u32 soma = SomaTextura(mo);
    for (int j = 0; j < MODELOS_MAX && j < g_ModelosCount; j++) {
        const Ps2ModeloIa *b = &g_Modelos[j];
        if (j == k || !s_mtex[j].com_textura || s_vsala_soma[j] != soma || b->tex_lado != mo->tex_lado || b->tex_bits != mo->tex_bits || !b->tex ||
            !b->clut)
            continue;
        if (memcmp(b->tex, mo->tex, (size_t)BytesIndices(mo)) == 0 && memcmp(b->clut, mo->clut, (size_t)BytesPaleta(mo)) == 0) {
            s_mtex[k] = s_mtex[j];
            s_vsala_soma[k] = soma;
            s_tex_repetidas++;
            return;
        }
    }
    int bytes = 0;
    if (CarregarUma(&s_mtex[k], mo->tex, mo->clut, mo->tex_lado, (mo->tex_bits & 0xFF) == 4 ? 4 : 8, (mo->tex_bits & PACOTE_TEX_GS) != 0, &bytes)) {
        MipDoModelo(k, mo, &bytes);
        s_vsala_soma[k] = soma;
        s_vsala_texturas++;
    }
}
#endif

int Mundo_CarregarTexturas(Mundo *m, int *bytes, int *faltou)
{
    int carregadas = 0;
    *bytes = 0;
    *faltou = 0;
    s_n_anel = 0;
#if defined(PS2_PACOTE_SALAS) && !defined(PS2_DESENHO_PS2GL)
    /* no modo sala, nenhum objeto está na RAM agora: só a região da VRAM deles (256 de largura em 32 bits = 1 KB por linha) */
    if (Pacote_ModoSala() && s_vsala_ini < 0) {
        s_vsala_ini = graph_vram_allocate(256, VRAM_SALA_KB, GS_PSM_32, GRAPH_ALIGN_PAGE);
        if (s_vsala_ini >= 0) Doutor_Vram("sala", s_vsala_ini, VRAM_SALA_KB * 256);
    }
#endif
    int n_mod = g_ModelosCount < MODELOS_MAX ? g_ModelosCount : MODELOS_MAX;
    /* HE2: as texturas repetidas (a mesma de um modelo anterior) não sobem de novo nem contam na soma */
    static u32 soma[MODELOS_MAX];
    static int igual[MODELOS_MAX];
    s_tex_repetidas = 0;
    for (int k = 0; k < n_mod; k++) {
        const Ps2ModeloIa *mo = &g_Modelos[k];
        igual[k] = -1;
        if (mo->tex_lado <= 0 || !mo->tex || !mo->clut || !mo->st) continue;
        soma[k] = SomaTextura(mo);
        igual[k] = TexturaRepetida(k, soma);
    }
#ifdef PS2_DESENHO_VU1
    /* as texturas cabem? (a soma contra o livre que o inspetor conhece, deixando a margem das da engine). Se não, o anel
     * fica com os espaços dele primeiro e as que não couberem depois sobem por ele a cada quadro */
    int precisa = 0, lado_max = 0, usar_anel = 0;
    for (int k = 0; k < n_mod; k++) {
        const Ps2ModeloIa *mo = &g_Modelos[k];
        if (mo->tex_lado <= 0 || !mo->tex || !mo->clut || !mo->st || igual[k] >= 0) continue;
        precisa += PalavrasTextura(mo->tex_lado, (mo->tex_bits & 0xFF) == 4 ? 4 : 8, (mo->tex_bits & PACOTE_TEX_GS) != 0);
        if (mo->tex_lado > lado_max) lado_max = mo->tex_lado;
    }
#ifdef PS2_ANEL_FORCADO
    const int forcado = 1; /* ANEL=forcado no make: todas sobem pelo anel */
#else
    const int forcado = 0;
#endif
    if ((forcado || precisa > 1024 * 1024 - Inspetor_Fim() - ANEL_MARGEM) && lado_max > 0)
        usar_anel = Anel_Iniciar(&s_anel, ANEL_ESPACOS, lado_max, "anel");
#endif
    /* uma textura por modelo (item 49a): os pedaços (a fila ou os posicionados, que podem repetir o modelo) copiam */
    memset(s_mtex, 0, sizeof s_mtex);
    for (int k = 0; k < n_mod; k++) {
        const Ps2ModeloIa *mo = &g_Modelos[k];
        if (mo->tex_lado <= 0 || !mo->tex || !mo->clut || !mo->st) continue;
        if (igual[k] >= 0) {
            s_mtex[k] = s_mtex[igual[k]]; /* (a mesma na VRAM ou no anel) */
            s_tex_repetidas++;
            continue;
        }
#ifdef PS2_DESENHO_VU1
        int bits_k = (mo->tex_bits & 0xFF) == 4 ? 4 : 8, arr_k = (mo->tex_bits & PACOTE_TEX_GS) != 0;
        if (usar_anel && (forcado || PalavrasTextura(mo->tex_lado, bits_k, arr_k) > 1024 * 1024 - Inspetor_Fim() - ANEL_MARGEM) &&
            Anel_Preparar(&s_anel, &s_mtex[k].atex, mo->tex, mo->clut, mo->tex_lado, bits_k, arr_k)) {
            s_mtex[k].anel = 1;
            s_n_anel++;
            continue;
        }
#endif
        if (CarregarUma(&s_mtex[k], mo->tex, mo->clut, mo->tex_lado, (mo->tex_bits & 0xFF) == 4 ? 4 : 8, (mo->tex_bits & PACOTE_TEX_GS) != 0, bytes)) {
            carregadas++;
            MipDoModelo(k, mo, bytes);
        } else (*faltou)++;
    }
    /* HE4: a transparência de cada textura pela paleta (a arrumada do pacote fica opaca: os índices vêm embaralhados) */
    for (int k = 0; k < n_mod; k++) {
        const Ps2ModeloIa *mo = &g_Modelos[k];
        Pedaco *t = &s_mtex[k];
        if ((!t->com_textura && !t->anel) || (mo->tex_bits & PACOTE_TEX_GS) || !mo->tex || !mo->clut) continue;
        int tr = TransparenciaDaPaleta(mo->tex, mo->tex_lado, (mo->tex_bits & 0xFF) == 4 ? 4 : 8, mo->clut);
        t->recorte = tr == 1;
        t->mistura = tr == 2;
        if (tr && t->com_textura) {
            t->tex.info.components = TEXTURE_COMPONENTS_RGBA;
            draw_texturebuffer(t->tex0, 0, &t->tex, &t->clut);
        }
    }
    s_mtex_prontas = 1;
    for (int i = 0; i < s_n_ped; i++) CopiarTextura(&s_ped[i], &s_mtex[s_ped[i].modelo]);
#ifdef PS2_DESENHO_VU1
    ConferirLotes(); /* (o prefixo dos lotes depende de a textura ter subido) */
#endif
    m->n_texturas = carregadas;
    /* a textura do ponto das partículas (16x16 em 32 bits, 1 KB) */
    {
        int t_end = graph_vram_allocate(64, PART_TEX_LADO, GS_PSM_32, GRAPH_ALIGN_BLOCK);
        if (t_end >= 0) { /* (não conta no TEXTEST: lá são as texturas dos objetos) */
            Enviar(Particulas_Textura(), PART_TEX_LADO, PART_TEX_LADO, GS_PSM_32, t_end, 64);
            int words = graph_vram_size(64, PART_TEX_LADO, GS_PSM_32, GRAPH_ALIGN_BLOCK);
            Doutor_Vram("particulas", t_end, words);
            s_part_tex = t_end;
        }
        /* a da sombra (o mesmo tamanho) */
        t_end = graph_vram_allocate(64, SOMBRA_TEX_LADO, GS_PSM_32, GRAPH_ALIGN_BLOCK);
        if (t_end >= 0) {
            Enviar(Sombra_Textura(), SOMBRA_TEX_LADO, SOMBRA_TEX_LADO, GS_PSM_32, t_end, 64);
            Doutor_Vram("sombra", t_end, graph_vram_size(64, SOMBRA_TEX_LADO, GS_PSM_32, GRAPH_ALIGN_BLOCK));
            s_sombra_tex = t_end;
        }
        /* a dos decals (o mesmo tamanho) */
        t_end = graph_vram_allocate(64, DECAL_TEX_LADO, GS_PSM_32, GRAPH_ALIGN_BLOCK);
        if (t_end >= 0) {
            Enviar(Decal_Textura(), DECAL_TEX_LADO, DECAL_TEX_LADO, GS_PSM_32, t_end, 64);
            Doutor_Vram("decals", t_end, graph_vram_size(64, DECAL_TEX_LADO, GS_PSM_32, GRAPH_ALIGN_BLOCK));
            s_decal_tex = t_end;
        }
        /* o mapa do reflexo (64x64 em 32 bits, 16 KB) */
        t_end = graph_vram_allocate(REFLEXO_TEX_LADO, REFLEXO_TEX_LADO, GS_PSM_32, GRAPH_ALIGN_BLOCK);
        if (t_end >= 0) {
            Enviar(Reflexo_Textura(), REFLEXO_TEX_LADO, REFLEXO_TEX_LADO, GS_PSM_32, t_end, REFLEXO_TEX_LADO);
            Doutor_Vram("reflexo", t_end, graph_vram_size(REFLEXO_TEX_LADO, REFLEXO_TEX_LADO, GS_PSM_32, GRAPH_ALIGN_BLOCK));
            s_refl_tex = t_end;
#ifdef PS2_DESENHO_VU1
            s_refl_versao = Reflexo_Versao();
#endif
        }
#ifndef PS2_DESENHO_PS2GL
        /* as duas texturas do mar (64x64 em 32 bits, 16 KB cada; sobem a cada quadro dentro do pacote) */
        for (int k = 0; k < 2; k++) {
            t_end = graph_vram_allocate(MAR_LADO, MAR_LADO, GS_PSM_32, GRAPH_ALIGN_BLOCK);
            if (t_end < 0) break;
            Doutor_Vram("mar", t_end, graph_vram_size(MAR_LADO, MAR_LADO, GS_PSM_32, GRAPH_ALIGN_BLOCK));
            s_mar_tex[k] = t_end;
        }
#endif
    }
#ifndef PS2_DESENHO_PS2GL
    /* os atlas dos sprites (item 45c): 8 bits com a paleta de 256 (a cor 0 transparente) */
    for (int a = 0; a < SPR_ATLAS_MAX; a++) s_spr_tex[a] = -1;
    for (int a = 0; a < g_SpritesIaCount && a < SPR_ATLAS_MAX; a++) {
        const Ps2SpriteIa *sa = &g_SpritesIa[a];
        if (sa->lado < 16 || sa->lado > 256 || !sa->tex || !sa->clut) continue;
        int buf = sa->lado < 64 ? 64 : sa->lado;
        int t_end = graph_vram_allocate(buf, sa->lado, GS_PSM_8, GRAPH_ALIGN_BLOCK);
        if (t_end < 0) continue;
        int c_end = graph_vram_allocate(16, 16, GS_PSM_32, GRAPH_ALIGN_BLOCK);
        if (c_end < 0) {
            graph_vram_free(t_end);
            continue;
        }
        Enviar(sa->tex, sa->lado, sa->lado, GS_PSM_8, t_end, buf);
        Enviar(sa->clut, 16, 16, GS_PSM_32, c_end, 64);
        Doutor_Vram("sprites", t_end, graph_vram_size(buf, sa->lado, GS_PSM_8, GRAPH_ALIGN_BLOCK));
        Doutor_Vram("paleta", c_end, graph_vram_size(16, 16, GS_PSM_32, GRAPH_ALIGN_BLOCK));
        s_spr_tex[a] = t_end;
        s_spr_clut[a] = c_end;
        s_spr_buf[a] = buf;
        s_spr_lado[a] = sa->lado;
    }
#endif
    /* a textura do personagem importado (não conta nos objetos: o TEXTEST é dos objetos) */
    int lado = 0;
    const unsigned int *clut = 0;
    const unsigned char *tex = Personagem_Textura(&lado, &clut);
    if (tex && !CarregarUma(&s_jped, tex, clut, lado, 8, 0, bytes)) (*faltou)++;
    else if (tex) LigarRecorte(&s_jped, tex, lado, clut);
    s_jpal_n = s_jpal = 0;
    if (tex && g_PersIa.paletas_n >= 2) s_jpal_n = CarregarPaletas(&s_jped, g_PersIa.paletas, g_PersIa.paletas_n, &s_jtex0v, bytes);
    /* as dos atores animados (item 49f): uma por tipo (os inimigos do mesmo tipo usam a mesma) */
    for (int t = 0; t < g_AtoresIaCount && t < ATORES_MAX; t++) {
        const PersIa *pa = g_AtoresIa[t].p;
        if (!s_atipo[t].pronto || pa->tex_lado <= 0 || !pa->tex || !pa->clut) continue;
        if (!CarregarUma(&s_atipo[t].tex, pa->tex, pa->clut, pa->tex_lado, 8, 0, bytes)) (*faltou)++;
        else {
            LigarRecorte(&s_atipo[t].tex, pa->tex, pa->tex_lado, pa->clut);
            s_atipo[t].pal_n = pa->paletas_n >= 2 ? CarregarPaletas(&s_atipo[t].tex, pa->paletas, pa->paletas_n, &s_atipo[t].tex0v, bytes) : 0;
        }
    }
    return carregadas;
}

/* ------------------------------------------------------------------ a recarga de uma textura pela rede (DT-103) */

static u32 Fnv1a(const unsigned char *d, int n)
{
    u32 h = 2166136261u;
    for (int i = 0; i < n; i++) h = (h ^ d[i]) * 16777619u;
    return h;
}

static int Le32(const unsigned char *p) { return (int)((u32)p[0] | ((u32)p[1] << 8) | ((u32)p[2] << 16) | ((u32)p[3] << 24)); }

/* as recarregadas ficam aqui (o Enviar lê da RAM; uma por objeto, trocada a cada recarga) */
static unsigned char *s_tex_nova[MODELOS_MAX];

int Mundo_RecarregarTextura(const unsigned char *d, int n, char *msg, int max)
{
    if (n < 64 || memcmp(d, "PS2T", 4) != 0 || Le32(d + 4) != 1) {
        snprintf(msg, (size_t)max, "recusada: nao e uma textura avulsa (PS2T 1)");
        return 0;
    }
    int k = Le32(d + 8), lado = Le32(d + 12), bits = Le32(d + 16), nb = Le32(d + 20), cores = Le32(d + 24);
    int ib = (nb + 15) & ~15, cb = cores * 4;
    if (k < 0 || k >= g_ModelosCount || k >= MODELOS_MAX || n < 64 + ib + cb || Fnv1a(d + 64, n - 64) != (u32)Le32(d + 28)) {
        snprintf(msg, (size_t)max, "recusada: o objeto %d, o tamanho ou a soma nao conferem", k);
        return 0;
    }
    const Ps2ModeloIa *mo = &g_Modelos[k];
    Pedaco *pd = &s_mtex[k];
    int bits_agora = (mo->tex_bits & 0xFF) == 4 ? 4 : 8;
    if (!pd->com_textura && !pd->anel) {
        snprintf(msg, (size_t)max, "recusada: a textura do objeto %d (%s) nao esta na VRAM nem no anel", k, mo->nome ? mo->nome : "?");
        return 0;
    }
    if (lado != mo->tex_lado || bits != bits_agora || nb != (bits == 4 ? lado * lado / 2 : lado * lado) || cores != (bits == 4 ? 16 : 256)) {
        snprintf(msg, (size_t)max, "recusada: %dx%d de %d bits, a do jogo e %dx%d de %d bits (sobe por cima da mesma area)", lado, lado, bits, mo->tex_lado, mo->tex_lado,
                 bits_agora);
        return 0;
    }
    unsigned char *nova = (unsigned char *)memalign(64, (size_t)(ib + cb));
    if (!nova) {
        snprintf(msg, (size_t)max, "sem memoria");
        return 0;
    }
    memcpy(nova, d + 64, (size_t)(ib + cb));
#ifdef PS2_DESENHO_VU1
    if (pd->anel) {
        /* a textura do anel (item 52): ela mora na RAM e sobe para um espaço do anel a cada quadro, por referência na cadeia
         * da VIF1. Troca só o que o anel lê (os ponteiros), entre dois quadros: a cadeia anterior acabou (o DMA da VIF1
         * parado) e o que está nos espaços do anel não é tocado; os índices na ordem comum (a transferência arruma) */
        dma_channel_wait(DMA_CHANNEL_VIF1, 0);
        AnelTex nt;
        if (!Anel_Preparar(&s_anel, &nt, nova, nova + ib, lado, bits, 0)) {
            free(nova);
            snprintf(msg, (size_t)max, "recusada: a textura nova nao serve para o anel (lado %d, alinhamento)", lado);
            return 0;
        }
        pd->atex = nt;
        for (int i = 0; i < s_n_ped; i++)
            if (s_ped[i].modelo == k) s_ped[i].atex = nt;
        free(s_tex_nova[k]);
        s_tex_nova[k] = nova;
        snprintf(msg, (size_t)max, "a textura do objeto %d (%s, %dx%d de %d bits) trocada no anel (a RAM que ele sobe)", k, mo->nome ? mo->nome : "?", lado, lado,
                 bits);
        return 1;
    }
#endif
    /* por cima da mesma área: os índices na ordem comum (o GS arruma na transferência, como o CarregarUma faz com as que
     * não vêm arrumadas) e a paleta */
    Enviar(nova, lado, lado, bits == 4 ? GS_PSM_4 : GS_PSM_8, pd->tex.address, pd->tex.width);
    Enviar(nova + ib, bits == 4 ? 8 : 16, bits == 4 ? 2 : 16, GS_PSM_32, pd->clut.address, 64);
    pd->tex_gs = 0;
    free(s_tex_nova[k]);
    s_tex_nova[k] = nova;
    snprintf(msg, (size_t)max, "a textura do objeto %d (%s, %dx%d de %d bits) trocada na VRAM", k, mo->nome ? mo->nome : "?", lado, lado, bits);
    return 1;
}

/* a paleta que está na VRAM no endereço dado (as cores na ordem em que subiram) */
static void LerPaletaEm(int endereco, u32 *cores, int n)
{
    static u32 lido[64 * 16] __attribute__((aligned(64)));
    int cl = n == 16 ? 8 : 16, ca = n == 16 ? 2 : 16;
    ps2_screenshot(lido, (unsigned)(endereco / 64), 0, 0, 64, (unsigned)ca, GS_PSM_32);
    for (int j = 0; j < n; j++) cores[j] = lido[(j / cl) * 64 + j % cl];
}

/* a paleta do objeto k na VRAM: a da área dele ou, se ele vai pelo anel, a do espaço do anel em que ela sobe agora (uma
 * cadeia da VIF1 só com a subida, como o quadro faz antes do objeto) */
static void LerPaleta(int k, u32 *cores, int n)
{
#ifdef PS2_DESENHO_VU1
    if (s_mtex[k].anel) {
        texbuffer_t tb;
        clutbuffer_t cb;
        Vu1_Comecar();
        Anel_Comecar(&s_anel);
        int subiu = Anel_Usar(&s_anel, &s_mtex[k].atex, &tb, &cb);
        Vu1_Enviar();
        dma_channel_wait(DMA_CHANNEL_VIF1, 0);
        if (!subiu) {
            memset(cores, 0, (size_t)n * 4);
            return;
        }
        LerPaletaEm((int)cb.address, cores, n);
        return;
    }
#endif
    LerPaletaEm((int)s_mtex[k].clut.address, cores, n);
}

int Mundo_TesteRecargaTextura(int host, char *msg, int max)
{
    int k = -1;
    for (int i = 0; i < g_ModelosCount && i < MODELOS_MAX && k < 0; i++)
        if (s_mtex[i].com_textura && !s_mtex[i].anel) k = i;
#ifdef PS2_DESENHO_VU1
    /* sem nenhuma na VRAM (o anel forçado): a 1ª que sobe pelo anel (item 52) */
    for (int i = 0; i < g_ModelosCount && i < MODELOS_MAX && k < 0; i++)
        if (s_mtex[i].anel) k = i;
#endif
    if (k < 0) {
        snprintf(msg, (size_t)max, "nenhuma textura de objeto na VRAM nem no anel");
        return -1;
    }
    int pelo_anel = s_mtex[k].anel;
#ifdef PS2_DESENHO_VU1
    AnelTex anel_antes = s_mtex[k].atex;
#endif
    const Ps2ModeloIa *mo = &g_Modelos[k];
    int bits = (mo->tex_bits & 0xFF) == 4 ? 4 : 8, lado = mo->tex_lado, n_cores = bits == 4 ? 16 : 256;
    int nb = bits == 4 ? lado * lado / 2 : lado * lado, ib = (nb + 15) & ~15;
    unsigned char *buf = Mapa_Rascunho(); /* (o rascunho da arena) */
    char arq[32];
    snprintf(arq, sizeof arq, "host:tex%d.bin", k);
    int n = host ? Disco_LerArquivo(arq, buf, MAPA_RASCUNHO) : -1, do_host = n > 0;
    if (!do_host) {
        /* sem o arquivo do PC: o mesmo formato feito aqui, com a paleta invertida (o mesmo caminho de recarga) */
        if (mo->tex_bits & PACOTE_TEX_GS) {
            snprintf(msg, (size_t)max, "sem o %s e a textura do objeto %d veio arrumada para o GS (o teste na memoria precisa dos indices comuns)", arq, k);
            return -1;
        }
        memset(buf, 0, 64);
        memcpy(buf, "PS2T", 4);
        const int cab[6] = { 1, k, lado, bits, nb, n_cores };
        for (int c = 0; c < 6; c++)
            for (int b = 0; b < 4; b++) buf[4 + 4 * c + b] = (unsigned char)((u32)cab[c] >> (8 * b));
        memcpy(buf + 64, mo->tex, (size_t)nb);
        memset(buf + 64 + nb, 0, (size_t)(ib - nb));
        u32 *pal = (u32 *)(buf + 64 + ib);
        for (int j = 0; j < n_cores; j++) pal[j] = mo->clut[j] ^ 0x00FFFFFFu;
        n = 64 + ib + 4 * n_cores;
        u32 h = Fnv1a(buf + 64, n - 64);
        for (int b = 0; b < 4; b++) buf[28 + b] = (unsigned char)(h >> (8 * b));
    }
    char m1[200];
    int ok1 = Mundo_RecarregarTextura(buf, n, m1, sizeof m1);
    /* a paleta nova lida da VRAM, igual à do arquivo */
    static u32 cores[256];
    int iguais = 0, diferentes_do_jogo = 0;
    if (ok1) {
        LerPaleta(k, cores, n_cores);
        const u32 *pal = (const u32 *)(buf + 64 + ib);
        for (int j = 0; j < n_cores; j++) {
            iguais += cores[j] == pal[j];
            diferentes_do_jogo += pal[j] != mo->clut[j];
        }
    }
    /* recusada: um arquivo de outro lado (o do jogo + 1) */
    char m2[200];
    unsigned char ruim[64];
    memcpy(ruim, buf, 64);
    ruim[12] = (unsigned char)(lado + 1);
    int recusou = !Mundo_RecarregarTextura(ruim, 64, m2, sizeof m2);
    /* a original de volta (os índices e a paleta do jogo), conferida na VRAM */
#ifdef PS2_DESENHO_VU1
    if (pelo_anel) {
        /* no anel: os ponteiros da original de volta (o quadro seguinte sobe ela de novo) */
        s_mtex[k].atex = anel_antes;
        for (int i = 0; i < s_n_ped; i++)
            if (s_ped[i].modelo == k) s_ped[i].atex = anel_antes;
        free(s_tex_nova[k]);
        s_tex_nova[k] = 0;
    } else
#endif
    {
        s_mtex[k].tex_gs = (mo->tex_bits & PACOTE_TEX_GS) != 0;
        if (s_mtex[k].tex_gs) /* a do pacote veio arrumada: sobe como no CarregarUma */
            Enviar(mo->tex, lado / 2, bits == 4 ? lado / 4 : lado / 2, GS_PSM_32, s_mtex[k].tex.address, lado / 2);
        else Enviar(mo->tex, lado, lado, bits == 4 ? GS_PSM_4 : GS_PSM_8, s_mtex[k].tex.address, s_mtex[k].tex.width);
        Enviar(mo->clut, bits == 4 ? 8 : 16, bits == 4 ? 2 : 16, GS_PSM_32, s_mtex[k].clut.address, 64);
        free(s_tex_nova[k]); /* FR7 (21/11/2026, a revisão dos agy): a do teste já subiu e saiu da VRAM; o buffer também sai */
        s_tex_nova[k] = 0;
    }
    LerPaleta(k, cores, n_cores);
    int volta = 1;
    for (int j = 0; j < n_cores; j++) volta &= cores[j] == mo->clut[j];
    int ok = ok1 && iguais == n_cores && diferentes_do_jogo > 0 && recusou && volta;
    snprintf(msg, (size_t)max, "%s%s: a paleta lida da VRAM %d de %d iguais ao arquivo (%d diferentes das do jogo); outro lado %s; a original de volta %s",
             do_host ? arq : "na memoria (paleta invertida)", pelo_anel ? " pelo anel" : "", iguais, n_cores, diferentes_do_jogo, recusou ? "recusado" : "ACEITO",
             volta ? "certa" : "ERRADA");
    return ok ? (do_host ? 2 : 1) : 0;
}

int Mundo_TesteTexGs(framebuffer_t *frame, char *msg, int max)
{
    /* a 1ª textura que subiu arrumada para o GS: um retângulo com os texels (0..127, 0..15) 1 por pixel no canto da tela,
     * lido de volta; cada pixel tem de ser uma cor da paleta dela e, no xadrez de teste do gate, em blocos de 32 */
    int k = 0;
    while (k < s_n_ped && !(s_ped[k].com_textura && s_ped[k].tex_gs)) k++;
    if (k >= s_n_ped) {
        snprintf(msg, (size_t)max, "nenhuma textura veio arrumada para o GS (so as de lado 128 e 256 do PACOTE.BIN v2)");
        return 2;
    }
    const Pedaco *pd = &s_ped[k];
    const Ps2ModeloIa *mo = &g_Modelos[pd->modelo];
    int bits = mo->tex_bits & 0xFF, cores = bits == 4 ? 16 : 256;
    packet_t *p = packet_init(64, PACKET_NORMAL);
    qword_t *q = p->data;
    atest_t at = { .enable = DRAW_DISABLE, .method = ATEST_METHOD_GREATER, .compval = 0, .keep = ATEST_KEEP_FRAMEBUFFER };
    dtest_t dt = { .enable = DRAW_DISABLE, .pass = DRAW_DISABLE };
    ztest_t zt = { .enable = DRAW_ENABLE, .method = ZTEST_METHOD_ALLPASS };
    lod_t lod = { .calculation = LOD_USE_K, .max_level = 0, .mag_filter = LOD_MAG_NEAREST, .min_filter = LOD_MIN_NEAREST, .l = 0, .k = 0.0f };
    q = draw_pixel_test(q, 0, &at, &dt, &zt);
    q = draw_texture_sampling(q, 0, &lod);
    q = draw_texturebuffer(q, 0, (texbuffer_t *)&pd->tex, (clutbuffer_t *)&pd->clut);
    texrect_t r;
    r.color.r = r.color.g = r.color.b = r.color.a = 0x80;
    r.color.q = 1.0f;
    r.v0.x = (float)(-(int)frame->width / 2);
    r.v0.y = (float)(-(int)frame->height / 2);
    r.v0.z = 0xFFFFFFFFu;
    r.v1.x = r.v0.x + 127.0f;
    r.v1.y = r.v0.y + 15.0f;
    r.v1.z = 0xFFFFFFFFu;
    r.t0.u = 0.0f;
    r.t0.v = 0.0f;
    r.t1.u = 128.0f;
    r.t1.v = 16.0f;
    q = draw_rect_textured(q, 0, &r);
    zt.method = ZTEST_METHOD_GREATER_EQUAL;
    q = draw_pixel_test(q, 0, &at, &dt, &zt);
    q = draw_finish(q);
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, p->data, q - p->data, 0, 0);
    dma_wait_fast();
    draw_wait_finish();
    packet_free(p);
    int w = (int)frame->width;
    u32 *lido = (u32 *)memalign(64, (size_t)w * 16 * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria");
        return 0;
    }
    Tela_Ler(frame, lido, 0, 0, w, 16);
    /* cada pixel: uma cor da paleta (a de 256 cores está na ordem CSM1, mas o conjunto de cores é o mesmo) */
#ifdef PS2_TELA16
    const int folga = 12;
#else
    const int folga = 0;
#endif
    int fora = 0, troca = 0;
    u32 bloco[4];
    for (int y = 0; y < 16; y++)
        for (int x = 0; x < 128; x++) {
            u32 v = lido[y * w + x] & 0xFFFFFF;
            int achou = 0;
            for (int c = 0; c < cores && !achou; c++) {
                u32 e = mo->clut[c] & 0xFFFFFF;
                int longe = 0;
                for (int s = 0; s < 24; s += 8) {
                    int d = (int)((v >> s) & 0xFF) - (int)((e >> s) & 0xFF);
                    if (d > folga || d < -folga) longe = 1;
                }
                achou = !longe;
            }
            if (!achou) fora++;
            if (y == 8 && x % 32 == 16) bloco[x / 32] = v;
        }
    /* o xadrez de 32 em 32 (blocos alternados A, B, A, B com A diferente de B) só existe na textura de teste do gate, a
     * de 2 cores: os bytes estão na ordem do GS (sem cópia na ordem da imagem), mas quais índices aparecem não muda com o
     * arranjo. Numa textura de jogo (O Farol, pelo disco) confere só a paleta e diz isso. */
    unsigned char usado[256] = { 0 };
    int n_tex = bits == 4 ? mo->tex_lado * mo->tex_lado / 2 : mo->tex_lado * mo->tex_lado, distintos = 0;
    for (int i = 0; i < n_tex; i++) {
        unsigned v = mo->tex[i];
        if (bits == 4) {
            usado[v & 15] = 1;
            usado[v >> 4] = 1;
        } else usado[v] = 1;
    }
    for (int c = 0; c < 256; c++) distintos += usado[c];
    int xadrez = distintos == 2;
    if (xadrez)
        for (int b = 1; b < 4; b++)
            if ((bloco[b] == bloco[b - 1]) || (b >= 2 && bloco[b] != bloco[b - 2])) troca++;
    free(lido);
    if (xadrez)
        snprintf(msg, (size_t)max, "textura %dx%d de %d bits arrumada para o GS (PSMCT32): %d de 2048 pixels fora da paleta; blocos de 32: %06X %06X %06X %06X",
                 mo->tex_lado, mo->tex_lado, bits, fora, (unsigned)bloco[0], (unsigned)bloco[1], (unsigned)bloco[2], (unsigned)bloco[3]);
    else
        snprintf(msg, (size_t)max, "textura %dx%d de %d bits arrumada para o GS (PSMCT32): %d de 2048 pixels fora da paleta (%d cores usadas: o xadrez de 32 so na textura de teste do gate)",
                 mo->tex_lado, mo->tex_lado, bits, fora, distintos);
    return fora == 0 && troca == 0;
}

int Mundo_TesteTex4(framebuffer_t *frame, char *msg, int max)
{
    /* 16x16 de 4 bits: o índice (x + 3y) & 15; 16 cores bem diferentes (o R sobe, o G desce, o B pula) */
    static unsigned char tex[16 * 16 / 2] __attribute__((aligned(16)));
    static unsigned int clut[16] __attribute__((aligned(16)));
    static u32 lido[16 * 16] __attribute__((aligned(64)));
    for (int i = 0; i < 16; i++) clut[i] = (u32)(i * 16) | ((u32)(255 - i * 16) << 8) | ((u32)((i * 37) & 255) << 16) | (0x80u << 24);
    for (int y = 0; y < 16; y++)
        for (int x = 0; x < 16; x += 2) {
            int a = (x + 3 * y) & 15, b = (x + 1 + 3 * y) & 15;
            tex[(y * 16 + x) / 2] = (unsigned char)(a | (b << 4));
        }
    Pedaco pd;
    memset(&pd, 0, sizeof pd);
    int bytes = 0;
    if (!CarregarUma(&pd, tex, clut, 16, 4, 0, &bytes)) {
        snprintf(msg, (size_t)max, "a textura de teste nao coube na VRAM");
        return 0;
    }
    /* um sprite de 16x16 no canto da tela, 1 texel por pixel, a cor 0x80 (o MODULATE devolve a textura como está) */
    packet_t *p = packet_init(64, PACKET_NORMAL);
    qword_t *q = p->data;
    atest_t at = { .enable = DRAW_DISABLE, .method = ATEST_METHOD_GREATER, .compval = 0, .keep = ATEST_KEEP_FRAMEBUFFER };
    dtest_t dt = { .enable = DRAW_DISABLE, .pass = DRAW_DISABLE };
    ztest_t zt = { .enable = DRAW_ENABLE, .method = ZTEST_METHOD_ALLPASS };
    lod_t lod = { .calculation = LOD_USE_K, .max_level = 0, .mag_filter = LOD_MAG_NEAREST, .min_filter = LOD_MIN_NEAREST, .l = 0, .k = 0.0f };
    q = draw_pixel_test(q, 0, &at, &dt, &zt);
    q = draw_texture_sampling(q, 0, &lod);
    q = draw_texturebuffer(q, 0, &pd.tex, &pd.clut);
    texrect_t r;
    r.color.r = r.color.g = r.color.b = r.color.a = 0x80;
    r.color.q = 1.0f;
    r.v0.x = (float)(-(int)frame->width / 2);
    r.v0.y = (float)(-(int)frame->height / 2);
    r.v0.z = 0xFFFFFFFFu;
    r.v1.x = r.v0.x + 15.0f; /* o canto final do draw_rect_textured é o último pixel */
    r.v1.y = r.v0.y + 15.0f;
    r.v1.z = 0xFFFFFFFFu;
    r.t0.u = 0.0f;
    r.t0.v = 0.0f;
    r.t1.u = 16.0f;
    r.t1.v = 16.0f;
    q = draw_rect_textured(q, 0, &r);
    zt.method = ZTEST_METHOD_GREATER_EQUAL;
    q = draw_pixel_test(q, 0, &at, &dt, &zt);
    q = draw_finish(q);
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, p->data, q - p->data, 0, 0);
    dma_wait_fast();
    draw_wait_finish();
    packet_free(p);
    Tela_Ler(frame, lido, 0, 0, 16, 16);
    /* na tela de 16 bits, cada canal perde os 3 bits de baixo e leva o pontilhado (até 4 para cada lado): a folga é 12
     * (as cores vizinhas da paleta ficam a 16 de distância no R e no G) */
#ifdef PS2_TELA16
    const int folga = 12;
#else
    const int folga = 0;
#endif
    int erros = 0, pri = -1;
    for (int y = 0; y < 16; y++)
        for (int x = 0; x < 16; x++) {
            u32 esp = clut[(x + 3 * y) & 15] & 0xFFFFFF, v = lido[y * 16 + x] & 0xFFFFFF;
            int longe = 0;
            for (int c = 0; c < 24; c += 8) {
                int d = (int)((v >> c) & 0xFF) - (int)((esp >> c) & 0xFF);
                if (d > folga || d < -folga) longe = 1;
            }
            if (longe) {
                if (pri < 0) pri = y * 16 + x;
                erros++;
            }
        }
    snprintf(msg, (size_t)max, "textura de 16x16 em 4 bits (PSMT4, paleta de 16 cores) desenhada e lida de volta: %d de 256 pixels errados (%d bytes de VRAM)",
             erros, bytes);
    if (pri >= 0) {
        int n = (int)strlen(msg);
        snprintf(msg + n, (size_t)(max - n), "; o 1o errado (%d, %d) = %06X, esperava %06X", pri % 16, pri / 16, (unsigned)(lido[pri] & 0xFFFFFF),
                 (unsigned)(clut[((pri % 16) + 3 * (pri / 16)) & 15] & 0xFFFFFF));
    }
    return erros == 0;
}

/* F24: um sprite 16x16 de xadrez vermelho e azul (8 bits), com os níveis do CarregarMips; o K fixo escolhe o nível: K = 0
 * lê o xadrez, K = 1 lê o nível 1 (a média 2x2 = o roxo da paleta). Devolve os pixels fora do esperado. */
static int MipDesenhaLe(framebuffer_t *frame, Pedaco *pd, int n, float k, const u32 *esp, u32 *lido)
{
    packet_t *p = packet_init(64, PACKET_NORMAL);
    qword_t *q = p->data;
    atest_t at = { .enable = DRAW_DISABLE, .method = ATEST_METHOD_GREATER, .compval = 0, .keep = ATEST_KEEP_FRAMEBUFFER };
    dtest_t dt = { .enable = DRAW_DISABLE, .pass = DRAW_DISABLE };
    ztest_t zt = { .enable = DRAW_ENABLE, .method = ZTEST_METHOD_ALLPASS };
    lod_t lod = { .calculation = LOD_USE_K, .max_level = (unsigned char)n, .mag_filter = LOD_MAG_NEAREST,
                  .min_filter = LOD_MIN_NEAR_MIPMAP_NEAR, .l = 0, .k = k };
    q = draw_pixel_test(q, 0, &at, &dt, &zt);
    q->dw[0] = GIF_SET_TAG(1, 0, 0, 0, GIF_FLG_PACKED, 1);
    q->dw[1] = GIF_REG_AD;
    q++;
    *q++ = pd->mip[1]; /* o MIPTBP1 que o CarregarMips montou */
    q = draw_texture_sampling(q, 0, &lod);
    q = draw_texturebuffer(q, 0, &pd->tex, &pd->clut);
    texrect_t r;
    r.color.r = r.color.g = r.color.b = r.color.a = 0x80;
    r.color.q = 1.0f;
    r.v0.x = (float)(-(int)frame->width / 2);
    r.v0.y = (float)(-(int)frame->height / 2);
    r.v0.z = 0xFFFFFFFFu;
    r.v1.x = r.v0.x + 15.0f;
    r.v1.y = r.v0.y + 15.0f;
    r.v1.z = 0xFFFFFFFFu;
    r.t0.u = 0.0f;
    r.t0.v = 0.0f;
    r.t1.u = 16.0f;
    r.t1.v = 16.0f;
    q = draw_rect_textured(q, 0, &r);
    lod.max_level = 0;
    lod.min_filter = LOD_MIN_NEAREST;
    lod.k = 0.0f;
    q = draw_texture_sampling(q, 0, &lod);
    zt.method = ZTEST_METHOD_GREATER_EQUAL;
    q = draw_pixel_test(q, 0, &at, &dt, &zt);
    q = draw_finish(q);
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, p->data, q - p->data, 0, 0);
    dma_wait_fast();
    draw_wait_finish();
    packet_free(p);
    Tela_Ler(frame, lido, 0, 0, 16, 16);
#ifdef PS2_TELA16
    const int folga = 12;
#else
    const int folga = 2;
#endif
    int erros = 0;
    for (int i = 0; i < 256; i++)
        for (int c = 0; c < 24; c += 8) {
            int d = (int)((lido[i] >> c) & 0xFF) - (int)((esp[i] >> c) & 0xFF);
            if (d > folga || d < -folga) {
                erros++;
                break;
            }
        }
    return erros;
}

int Mundo_TesteMipTela(framebuffer_t *frame, char *msg, int max)
{
    static unsigned char tex[16 * 16] __attribute__((aligned(16)));
    static unsigned int clut[256] __attribute__((aligned(16)));
    static u32 lido[256] __attribute__((aligned(64))), esp0[256], esp1[256];
    memset(clut, 0, sizeof clut);
    clut[0] = 0x800000FFu; /* vermelho */
    clut[1] = 0x80FF0000u; /* azul */
    clut[2] = 0x80800080u; /* roxo: a média dos dois */
    for (int i = 0; i < 256; i++) {
        tex[i] = (unsigned char)(((i & 15) + (i >> 4)) & 1);
        esp0[i] = clut[tex[i]] & 0xFFFFFF;
        esp1[i] = clut[2] & 0xFFFFFF;
    }
    Pedaco pd;
    memset(&pd, 0, sizeof pd);
    int bytes = 0;
    if (!CarregarUma(&pd, tex, clut, 16, 8, 0, &bytes)) {
        snprintf(msg, (size_t)max, "a textura de teste nao coube na VRAM");
        return 0;
    }
    int n = CarregarMips(&pd, tex, clut, 16, 8, 0, &bytes);
    if (n < 1 || pd.mip_n != 3) {
        snprintf(msg, (size_t)max, "os mipmaps nao subiram (niveis %d)", n);
        return 0;
    }
    int e0 = MipDesenhaLe(frame, &pd, n, 0.0f, esp0, lido);
    u32 px0 = lido[0] & 0xFFFFFF;
    int e1 = MipDesenhaLe(frame, &pd, n, 1.0f, esp1, lido);
    snprintf(msg, (size_t)max, "xadrez 16x16 com %d niveis (%d bytes de VRAM): K=0 %d de 256 fora do xadrez (o 1o %06X), K=1 %d de 256 fora do roxo (o 1o %06X)",
             n, bytes, e0, (unsigned)px0, e1, (unsigned)(lido[0] & 0xFFFFFF));
    return e0 == 0 && e1 == 0;
}

#ifdef PS2_DESENHO_VU1
/* ------------------------------------------------------------------ os lotes prontos do PACOTE.BIN (item 8) */

/* os lotes de cada pedaço conferidos contra o que a engine montou: os códigos da VIF (o STCYCL e o UNPACK de cada região, no
 * endereço certo), as posições iguais às do modelo, as cores iguais às inteiras da VU1 (a luz assada, se pintou, muda a cor:
 * aí o pedaço segue pelo caminho de antes) e o S/T; e o prefixo que eles esperam igual ao da textura do pedaço. Só os que
 * batem em tudo vão pelos lotes prontos. */
static int s_lotes_conferidos, s_lotes_recusados;

/* O lote no formato menor ("LOTC", HE2 etapa 2a): os códigos da VIF exatamente como o Studio grava (o STROW de 2^23 e
 * 1,0; o STMOD 1; o STCYCL; o UNPACK V4-16 sem sinal; o STMOD 0; o UNPACK V4-8 sem sinal; com textura, o V2-32; NOPs no
 * fim), a posição que a VU1 vai ver (passo * (2^23 + n) + a origem da matriz) a até 2 passos da do modelo, a cor igual à
 * inteira e o S, T igual. Os bytes vão direto para a VIF: código nenhum fora do esperado passa. */
static int LoteConfereCompacto(const Pedaco *pd, const PacoteLotes *lt)
{
    const Ps2ModeloIa *mo = &g_Modelos[pd->modelo];
    int st = lt->p == 2, v0 = 0;
    for (int i = 0; i < lt->n; i++) {
        int k = lt->tab[i][0];
        int palavras = 10 + 3 * k + (st ? 1 + 2 * k : 0);
        if (k <= 0 || k > 255 || lt->tab[i][2] != (palavras + 3) / 4 || v0 + k > pd->verts) return 0;
        const u32 *w = (const u32 *)(lt->dados + lt->tab[i][1]);
        static const u32 CAB[7] = { 0x30000000u, 0x4B000000u, 0x4B000000u, 0x4B000000u, 0x3F800000u, 0x05000001u, 0x01000101u };
        if (memcmp(w, CAB, sizeof CAB) != 0 || w[7] != (0x6D000000u | ((u32)k << 16) | 0xC000u | (u32)(8 + lt->p))) return 0;
        const unsigned short *q = (const unsigned short *)(w + 8);
        for (int v = 0; v < k; v++) {
            if (q[v * 4 + 3] != 0) return 0;
            const float *a = mo->pos + (v0 + v) * 3;
            for (int e = 0; e < 3; e++) {
                float dec = lt->desq[e * 5] * (PACOTE_LOTE_BASE + (float)q[v * 4 + e]) + lt->desq[12 + e];
                if (fabsf(dec - a[e]) > 2.0f * lt->passo[e] + 1.0e-5f * (fabsf(a[e]) + 1.0f)) return 0;
            }
        }
        const u32 *c = w + 8 + 2 * k;
        if (c[0] != 0x05000000u || c[1] != (0x6E000000u | ((u32)k << 16) | 0xC000u | (u32)(8 + lt->p + k))) return 0;
        const unsigned char *b = (const unsigned char *)(c + 2);
        for (int v = 0; v < k; v++) {
            const u32 *ci = s_mcor_i[pd->inicio + v0 + v];
            if (b[v * 4] != ci[0] || b[v * 4 + 1] != ci[1] || b[v * 4 + 2] != ci[2] || b[v * 4 + 3] != 0x80 || ci[3] != 0x80) return 0;
        }
        const u32 *fim = c + 2 + k;
        if (st) {
            if (fim[0] != (0x64000000u | ((u32)k << 16) | 0x8000u | (u32)(8 + lt->p + 2 * k))) return 0;
            for (int v = 0; v < k; v++)
                if (memcmp(fim + 1 + 2 * v, s_mst[pd->inicio + v0 + v], 8) != 0) return 0;
            fim += 1 + 2 * k;
        }
        for (const u32 *z = fim; z < w + 4 * lt->tab[i][2]; z++)
            if (*z) return 0;
        v0 += k;
    }
    return v0 == pd->verts;
}

static int LoteConfere(const Pedaco *pd, const PacoteLotes *lt)
{
    const Ps2ModeloIa *mo = &g_Modelos[pd->modelo];
    int st = lt->p == 2, regioes = st ? 3 : 2, v0 = 0;
    if (st != (pd->com_textura || pd->anel)) return 0;
    if (lt->compacto) return LoteConfereCompacto(pd, lt);
    for (int i = 0; i < lt->n; i++) {
        int k = lt->tab[i][0];
        if (lt->tab[i][2] != regioes * (k + 1) || v0 + k > pd->verts) return 0;
        const u32 *q = (const u32 *)(lt->dados + lt->tab[i][1]);
        for (int r = 0; r < regioes; r++, q += 4 * (k + 1)) {
            u32 unpack = 0x6C000000u | ((u32)k << 16) | 0x8000u | (u32)(8 + lt->p + r * k);
            if (q[0] || q[1] || q[2] != 0x01000101u || q[3] != unpack) return 0;
            for (int v = 0; v < k; v++) {
                const u32 *d = q + 4 + 4 * v;
                int g = pd->inicio + v0 + v;
                if (r == 0 && (memcmp(d, mo->pos + (v0 + v) * 3, 12) != 0 || ((const float *)d)[3] != 1.0f)) return 0;
                if (r == 1 && memcmp(d, s_mcor_i[g], 16) != 0) return 0;
                if (r == 2 && (memcmp(d, s_mst[g], 8) != 0 || ((const float *)d)[2] != 0.0f || ((const float *)d)[3] != 1.0f)) return 0;
            }
        }
        v0 += k;
    }
    return v0 == pd->verts;
}

/* a matriz dos lotes prontos de um pedaço: a do pedaço vezes a da câmera; no formato menor, a volta da quantização antes */
static void MatrizDoLote(MATRIX out, const Pedaco *pd, const PacoteLotes *lt, MATRIX cam)
{
    if (lt->compacto) {
        MATRIX t __attribute__((aligned(16)));
        matrix_multiply(t, (float *)lt->desq, (float *)pd->mundo);
        matrix_multiply(out, t, cam);
    } else
        matrix_multiply(out, (float *)pd->mundo, cam);
}

/* Um objeto da fila pela VU1 (vp: 1 inteiro na tela, 2 cortado na VU1; nv: o nível de detalhe). A textura que mora na RAM
 * sobe pelo anel agora, logo antes do objeto (a cadeia da VIF1 vai em ordem). HE4: o de recorte liga o teste de alfa
 * antes e o desliga depois (e a textura do anel leva o alfa). */
/* F54: o 2º passe do lightmap sobre o objeto já desenhado (os mesmos vértices: o mesmo Z, o GEQUAL deixa passar) */
static void LuzMapaPasse(Mundo *m, const Pedaco *pd, int vp, MATRIX local_screen)
{
    static qword_t pre[6] __attribute__((aligned(16))), volta[5] __attribute__((aligned(16)));
    PrefixoLuzMapa(pre, s_lm_tex, s_lm_clut, 8, LM_ATLAS / 64, s_he4_mis[2].dw[0]);
    volta[0].dw[0] = GIF_SET_TAG(4, 1, 0, 0, GIF_FLG_PACKED, 1);
    volta[0].dw[1] = GIF_REG_AD;
    volta[1] = s_he4_misvolta[1]; /* o ZBUF com a máscara de sempre */
    volta[2].dw[0] = GS_SET_CLAMP(0, 0, 0, 0, 0, 0);
    volta[2].dw[1] = GS_REG_CLAMP;
    volta[3].dw[0] = GS_SET_TEX1(1, 0, 0, 0, 0, 0, 0);
    volta[3].dw[1] = GS_REG_TEX1;
    volta[4].dw[0] = GS_SET_ALPHA(0, 1, 0, 1, 0);
    volta[4].dw[1] = GS_REG_ALPHA;
    const VECTOR *p = s_mpos + pd->inicio, *st = s_mlm + pd->inicio;
    const u32(*c)[4] = (const u32(*)[4])(s_mcor_i + pd->inicio); /* (o DECAL não usa a cor) */
    Vu1_Mistura(1);
    if (vp == 2)
        Vu1_ObjetoRecorte(local_screen, p, c, st, s_mnrm + pd->inicio, pd->verts, pre, 6, Vu1_SinalPerto(m->view_screen), 0.99f);
    else
        Vu1_Objeto(local_screen, p, c, st, pd->verts, pre, 6);
    Vu1_Mistura(0);
    Vu1_Direto(volta, 5);
}

static void DesenharPedacoVu1(Mundo *m, Pedaco *pd, int vp, int nv, MATRIX local_screen)
{
    /* F54: com o lightmap, a malha inteira (o S/T do mapa é dela: sem LOD, faixa nem lote pronto) e o 2º passe no fim */
    int lm = s_lm_ped[pd - s_ped] && !pd->mistura && s_mlm;
    if (lm) nv = 0;
    int ct = pd->com_textura;
    if (pd->anel && Anel_Usar(&s_anel, &pd->atex, &pd->tex, &pd->clut)) {
        if (pd->recorte || pd->mistura) pd->tex.info.components = TEXTURE_COMPONENTS_RGBA;
        draw_texturebuffer(pd->tex0, 0, &pd->tex, &pd->clut);
        ct = 1;
    }
    int rec = ct && pd->recorte;
    float rs_, rt_;
    int rola = ct && vp != 2 && RolaAgora(pd->modelo, &rs_, &rt_); /* ROLAUV (o recorte da VU1 não soma) */
    if (rola) Vu1_RolarUV(rs_, rt_);
    if (rec) Vu1_Direto(s_he4_rec, 2);
    int mip = ct && pd->mip_n && !pd->anel; /* F24: o MIPTBP1 e o TEX1 com os níveis; o s_volta_tex1 depois */
    if (mip) Vu1_Direto(pd->mip, 3);
    if (vp == 2) {
        /* cortado na VU1 (RECORTE=vu1): a versão do nível de detalhe deste quadro, como lista de triângulos */
        const VECTOR *rp = nv ? s_lpos + pd->lod_ini[nv] : s_mpos + pd->inicio, *rs = nv ? s_lst + pd->lod_ini[nv] : s_mst + pd->inicio,
                     *rn = nv ? s_lnrm + pd->lod_ini[nv] : s_mnrm + pd->inicio;
        const u32(*rc)[4] = (const u32(*)[4])(nv ? s_lcor_i + pd->lod_ini[nv] : s_mcor_i + pd->inicio);
        Vu1_ObjetoRecorte(local_screen, rp, rc, ct ? rs : 0, rn, nv ? pd->lod_n[nv] : pd->verts, ct ? pd->tex0 : 0, ct ? 2 : 0,
                          Vu1_SinalPerto(m->view_screen), 0.99f);
        m->recorte_vu1++;
    } else {
        const PacoteLotes *lt = pd->pronto && !lm ? Pacote_Lotes(pd->modelo) : 0;
        if (lt && ct == (lt->p == 2)) {
            /* os lotes prontos do PACOTE.BIN (item 8): os vértices do modelo pela matriz do pedaço vezes a da câmera */
            MATRIX mp __attribute__((aligned(16)));
            MatrizDoLote(mp, pd, lt, local_screen);
            Vu1_ObjetoPronto(mp, lt->dados, lt->tab, lt->n, ct, ct ? pd->tex0 : 0, ct ? 2 : 0);
        } else {
            Vu1_Cel(pd->modelo >= 0 && pd->modelo < MODELOS_MAX && s_cel_modelo[pd->modelo]); /* (item 55, E1) */
            if (nv > 0)
                Vu1_ObjetoLuz(local_screen, s_lpos + pd->lod_ini[nv], (const u32(*)[4])(s_lcor_i + pd->lod_ini[nv]), ct ? s_lst + pd->lod_ini[nv] : 0,
                              s_lnrm + pd->lod_ini[nv], pd->lod_n[nv], ct ? pd->tex0 : 0, ct ? 2 : 0);
            else if (pd->fx_n > 0 && !lm)
                Vu1_Faixa(local_screen, s_fpos + pd->fx_ini, (const u32(*)[4])(s_fcor_i + pd->fx_ini), ct ? s_fst + pd->fx_ini : 0,
                          s_fnrm + pd->fx_ini, pd->fx_n, ct ? pd->tex0 : 0, ct ? 2 : 0);
            else if (ct)
                Vu1_ObjetoLuz(local_screen, s_mpos + pd->inicio, (const u32(*)[4])(s_mcor_i + pd->inicio), s_mst + pd->inicio, s_mnrm + pd->inicio,
                              pd->verts, pd->tex0, 2);
            else
                Vu1_ObjetoLuz(local_screen, s_mpos + pd->inicio, (const u32(*)[4])(s_mcor_i + pd->inicio), 0, s_mnrm + pd->inicio, pd->verts, 0, 0);
        }
    }
    if (rec) Vu1_Direto(s_he4_recvolta, 2);
    if (mip) Vu1_Direto(s_volta_tex1, 2);
    if (rola) Vu1_RolarUV(0.0f, 0.0f);
    if (lm) LuzMapaPasse(m, pd, vp, local_screen);
    if (!pd->mistura) DesenharCascas(m, pd, vp, local_screen);
}

static void ConferirLotes(void)
{
    s_lotes_conferidos = s_lotes_recusados = 0;
    for (int k = 0; k < s_n_ped; k++) {
        Pedaco *pd = &s_ped[k];
        const PacoteLotes *lt = Pacote_Lotes(pd->modelo);
        pd->pronto = lt && LoteConfere(pd, lt);
        if (lt) {
            if (pd->pronto) s_lotes_conferidos++;
            else s_lotes_recusados++;
        }
    }
}

int Mundo_LotesProntos(int *recusados)
{
    if (recusados) *recusados = s_lotes_recusados;
    return s_lotes_conferidos;
}

int Mundo_TesteLotePronto(framebuffer_t *frame, zbuffer_t *z, char *msg, int max)
{
    /* o pedaço pronto com mais vértices (HE2: no mapa do HL2 o primeiro é um halo de 4 faces, que quase não acende pixel) */
    Pedaco *pd = 0;
    for (int k = 0; k < s_n_ped; k++)
        if (s_ped[k].pronto && (!pd || s_ped[k].verts > pd->verts)) pd = &s_ped[k];
    if (!pd) {
        snprintf(msg, (size_t)max, "nenhum objeto com os lotes prontos (\"lotePronto\" no objeto.json, pelo PACOTE.BIN; recusados %d)", s_lotes_recusados);
        return -1;
    }
    const PacoteLotes *lt = Pacote_Lotes(pd->modelo);
    /* uma câmera sem perspectiva: o meio do objeto em (160, 200) e, na 2ª, em (420, 200); o maior lado com 120 pixels */
    float c[3], lado = 0.0f;
    for (int e = 0; e < 3; e++) {
        c[e] = (pd->min[e] + pd->max[e]) * 0.5f;
        if (pd->max[e] - pd->min[e] > lado) lado = pd->max[e] - pd->min[e];
    }
    float u = (lado > 0.0f ? 120.0f / lado : 1.0f) / 2048.0f;
    MATRIX va __attribute__((aligned(16))) = { u, 0, 0, 0, 0, u, 0, 0, 0, 0, 0.001f, 0, 0, 0, 0.5f, 1.0f };
    MATRIX vb __attribute__((aligned(16))), ma __attribute__((aligned(16)));
    va[12] = (160.0f - 320.0f) / 2048.0f - u * c[0];
    va[13] = (224.0f - 200.0f) / 2048.0f - u * c[1];
    va[14] = 0.5f - 0.001f * c[2];
    memcpy(vb, va, sizeof(MATRIX));
    vb[12] += 260.0f / 2048.0f;
    MatrizDoLote(ma, pd, lt, va);
    int ct = pd->com_textura || pd->anel;
    static qword_t antes[16] __attribute__((aligned(64))), depois[16] __attribute__((aligned(64)));
    qword_t *q = draw_disable_tests(antes, 0, z);
    q = draw_clear(q, 0, 2048.0f - frame->width / 2, 2048.0f - frame->height / 2, frame->width, frame->height, 0x10, 0x10, 0x18);
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    int n_antes = (int)(q - antes);
    q = draw_enable_tests(depois, 0, z);
    q = draw_finish(q);
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    int n_depois = (int)(q - depois);
    Vu1_Comecar();
    Vu1_Direto(antes, n_antes);
    Anel_Comecar(&s_anel);
    if (pd->anel && Anel_Usar(&s_anel, &pd->atex, &pd->tex, &pd->clut)) draw_texturebuffer(pd->tex0, 0, &pd->tex, &pd->clut);
    int lotes0 = Vu1_Lotes();
    /* com o lote pronto (os vértices do modelo pela matriz do pedaço) e sem (as posições já no mundo, montadas ao carregar) */
    Vu1_ObjetoPronto(ma, lt->dados, lt->tab, lt->n, ct, ct ? pd->tex0 : 0, ct ? 2 : 0);
    int lotes_prontos = Vu1_Lotes() - lotes0;
    Vu1_Objeto(vb, s_mpos + pd->inicio, (const u32(*)[4])(s_mcor_i + pd->inicio), ct ? s_mst + pd->inicio : 0, pd->verts, ct ? pd->tex0 : 0, ct ? 2 : 0);
    Vu1_Direto(depois, n_depois);
    int faltou = Vu1_Faltou();
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    draw_wait_finish();
    int w = (int)frame->width;
    u32 *lido = (u32 *)memalign(64, (size_t)w * 160 * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria");
        return 0;
    }
    Tela_Ler(frame, lido, 0, 120, w, 160);
    /* as duas metades (x 60..259 e 320..519, y 120..279): os pixels do objeto (diferentes do fundo) e os que mudam mais
     * que 8 num canal de uma para a outra */
    int obj = 0, dif = 0;
    const u32 fundo = 0x181010u;
    for (int y = 0; y < 160; y++)
        for (int x = 0; x < 200; x++) {
            u32 a = lido[y * w + 60 + x] & 0xFFFFFF, b = lido[y * w + 320 + x] & 0xFFFFFF;
            if (a != fundo || b != fundo) obj++;
            for (int e = 0; e < 3; e++) {
                int d = (int)((a >> (8 * e)) & 0xFF) - (int)((b >> (8 * e)) & 0xFF);
                if (d > 8 || d < -8) {
                    dif++;
                    break;
                }
            }
        }
    free(lido);
    int ok = !faltou && lotes_prontos == lt->n && obj > 300 && dif * 100 <= obj;
    snprintf(msg, (size_t)max, "\"%s\": %d lote(s) prontos do PACOTE.BIN (%d qwords, %s, %s) e os montados ao carregar: %d pixels do objeto, %d diferentes; conferidos %d, recusados %d",
             g_Modelos[pd->modelo].nome ? g_Modelos[pd->modelo].nome : "?", lt->n, lt->qwords, ct ? "com textura" : "sem textura",
             lt->compacto ? "formato menor LOTC" : "LOTE", obj, dif, s_lotes_conferidos, s_lotes_recusados);
    return ok;
}

int Mundo_TesteFaixaVu(framebuffer_t *frame, zbuffer_t *z, char *msg, int max)
{
    /* uma grade de 4x4 quadrados com a cor em degradê (os vértices vizinhos se juntam na faixa), desenhada pela VU1 duas
     * vezes: como faixa em x = 100..164 e como lista de triângulos em x = 200..264 (y = 100..164) */
    static VECTOR pos[96] __attribute__((aligned(16)));
    static u32 cor[96][4] __attribute__((aligned(16)));
    static VECTOR fpos[160] __attribute__((aligned(16)));
    static u32 fcor[160][4] __attribute__((aligned(16)));
    static float chave[96 * 6];
    static int idx[160];
    int n = 0;
    for (int gz = 0; gz < 4; gz++)
        for (int gx = 0; gx < 4; gx++) {
            const float q[6][2] = { { 0, 0 }, { 1, 0 }, { 1, 1 }, { 0, 0 }, { 1, 1 }, { 0, 1 } };
            for (int k = 0; k < 6; k++, n++) {
                float x = (float)gx + q[k][0], zz = (float)gz + q[k][1];
                pos[n][0] = x;
                pos[n][1] = 0.0f;
                pos[n][2] = zz;
                pos[n][3] = 1.0f;
                cor[n][0] = (u32)(30.0f + 50.0f * x);
                cor[n][1] = (u32)(30.0f + 50.0f * zz);
                cor[n][2] = 120;
                cor[n][3] = 0x80;
                for (int e = 0; e < 3; e++) chave[n * 6 + e] = pos[n][e];
                for (int e = 0; e < 3; e++) chave[n * 6 + 3 + e] = (float)cor[n][e];
            }
        }
    int nf = Faixa_Montar(chave, 6, n, idx, 160);
    if (nf <= 0) {
        snprintf(msg, (size_t)max, "a faixa da grade nao foi montada");
        return 0;
    }
    for (int j = 0; j < nf; j++) {
        memcpy(fpos[j], pos[idx[j]], sizeof(VECTOR));
        memcpy(fcor[j], cor[idx[j]], 16);
    }
    /* a matriz: x da grade -> 16 pixels por unidade a partir da coluna 100 (ou 200); z -> 16 pixels para baixo a partir
     * da linha 100 (a VU1 faz 2048 + x/w * 2048 e 2048 - y/w * 2048; a tela começa em 2048 - 320 e 2048 - 224) */
    const float u = 16.0f / 2048.0f;
    MATRIX mf __attribute__((aligned(16))) = { u, 0, 0, 0, 0, 0, 0, 0, 0, -u, 0, 0, (100.0f - 320.0f) / 2048.0f, (224.0f - 100.0f) / 2048.0f, 0.5f, 1.0f };
    MATRIX ml __attribute__((aligned(16)));
    memcpy(ml, mf, sizeof(MATRIX));
    ml[12] = (200.0f - 320.0f) / 2048.0f;
    /* o Z passa sempre (o zbuffer pode ter qualquer coisa agora); depois volta o teste normal. Cada parte fecha com uma
     * GIFTAG vazia com EOP (como no Mundo_Desenhar) */
    static qword_t antes[16] __attribute__((aligned(64))), depois[16] __attribute__((aligned(64)));
    qword_t *q = draw_disable_tests(antes, 0, z);
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    int n_antes = (int)(q - antes);
    q = draw_enable_tests(depois, 0, z);
    q = draw_finish(q); /* o GS avisa quando terminar (o draw_wait_finish espera por isso) */
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    int n_depois = (int)(q - depois);
    Vu1_Comecar();
    Vu1_Direto(antes, n_antes);
    Vu1_Faixa(mf, fpos, (const u32(*)[4])fcor, 0, 0, nf, 0, 0);
    Vu1_Objeto(ml, pos, (const u32(*)[4])cor, 0, n, 0, 0);
    Vu1_Direto(depois, n_depois);
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    draw_wait_finish();
    /* lê as linhas 100..163 na largura da tela (o ps2_screenshot só lê certo a partir de x = 0) */
    int w = (int)frame->width;
    u32 *lido = (u32 *)memalign(64, (size_t)w * 64 * 4);
    if (!lido) {
        snprintf(msg, (size_t)max, "sem memoria para ler a tela");
        return 0;
    }
    Tela_Ler(frame, lido, 0, 100, w, 64);
    /* os pixels de dentro (sem a última coluna e a última linha, que a regra do canto do GS deixa de fora) */
#ifdef PS2_TELA16
    const int folga = 12;
#else
    const int folga = 2;
#endif
    int dif = 0, vazios = 0, pior = 0;
    for (int y = 0; y < 63; y++)
        for (int x = 0; x < 63; x++) {
            u32 a = lido[y * w + 100 + x], b = lido[y * w + 200 + x];
            int longe = 0;
            for (int c = 0; c < 24; c += 8) {
                int d = (int)((a >> c) & 0xFF) - (int)((b >> c) & 0xFF);
                if (d < 0) d = -d;
                if (d > pior) pior = d;
                if (d > folga) longe = 1;
            }
            if (((a >> 16) & 0xFF) < 100) vazios++; /* o azul da grade é 120 */
            dif += longe;
        }
    free(lido);
    snprintf(msg, (size_t)max, "grade de 32 triangulos pela VU1: faixa de %d vertices (TRISTRIP) x lista de %d: %d de 3969 pixels diferentes (maior %d), %d sem a grade",
             nf, n, dif, pior, vazios);
    return dif == 0 && vazios == 0;
}
#endif

#endif

#ifndef PS2_DESENHO_PS2GL
/* monta as versões reduzidas de cada objeto (nível 1 e 2, do original, com a célula pelo tamanho dele); um nível só
 * entra se tiver no máximo 75% dos triângulos do nível de baixo que vale */
static void MontarLods(int nm, int n_ped)
{
    Quadro_Esperar(); /* DT-303: as versões de LOD vão por referência na cadeia em voo */
    s_l_total = 0;
    for (int l = 0; l < LOD_NIVEIS; l++) s_lod_objs[l] = 0;
    int maior = 0;
    for (int k = 0; k < n_ped; k++) {
        for (int l = 0; l < LOD_NIVEIS; l++) s_ped[k].lod_n[l] = 0;
        if (s_ped[k].verts > maior) maior = s_ped[k].verts;
    }
    if (maior <= 0 || nm <= 0) return;
    VECTOR *tmp = (VECTOR *)memalign(16, (size_t)maior * sizeof(VECTOR));
    int *origem = (int *)malloc((size_t)maior * sizeof(int));
    if (!tmp || !origem) goto fim;
    /* 1ª passada: os tamanhos */
    int total = 0;
    for (int k = 0; k < n_ped; k++) {
        Pedaco *pd = &s_ped[k];
        float lado = 0.0f;
        for (int e = 0; e < 3; e++)
            if (pd->max[e] - pd->min[e] > lado) lado = pd->max[e] - pd->min[e];
        int antes = pd->verts;
        for (int l = 1; l < LOD_NIVEIS; l++) {
            int nv = Lod_Reduzir(s_mpos + pd->inicio, pd->verts, lado * (l == 1 ? LOD_CELULA_1 : LOD_CELULA_2), tmp, origem, maior);
            if (nv >= 3 && nv * 4 <= antes * 3) {
                pd->lod_ini[l] = total;
                pd->lod_n[l] = nv;
                total += nv;
                antes = nv;
                s_lod_objs[l]++;
            }
        }
    }
    if (total == 0) goto fim;
    s_lpos = (VECTOR *)Reservar(s_lpos, &s_lpos_cap, total, sizeof(VECTOR));
    s_lcor = (VECTOR *)Reservar(s_lcor, &s_lcor_cap, total, sizeof(VECTOR));
    s_lcor_luz = (VECTOR *)Reservar(s_lcor_luz, &s_lcor_luz_cap, total, sizeof(VECTOR));
    s_lst = (VECTOR *)Reservar(s_lst, &s_lst_cap, total, sizeof(VECTOR));
    s_lnrm = (VECTOR *)Reservar(s_lnrm, &s_lnrm_cap, total, sizeof(VECTOR));
    s_lcor_i = (u32(*)[4])Reservar(s_lcor_i, &s_lcor_i_cap, total, 16);
    if (!s_lpos || !s_lcor || !s_lcor_luz || !s_lst || !s_lnrm || !s_lcor_i) {
        for (int k = 0; k < n_ped; k++)
            for (int l = 0; l < LOD_NIVEIS; l++) s_ped[k].lod_n[l] = 0;
        for (int l = 0; l < LOD_NIVEIS; l++) s_lod_objs[l] = 0;
        goto fim;
    }
    /* 2ª passada: a mesma conta, agora copiando (a posição nova; a cor, o S/T e a cor inteira do vértice de origem) */
    for (int k = 0; k < n_ped; k++) {
        Pedaco *pd = &s_ped[k];
        float lado = 0.0f;
        for (int e = 0; e < 3; e++)
            if (pd->max[e] - pd->min[e] > lado) lado = pd->max[e] - pd->min[e];
        for (int l = 1; l < LOD_NIVEIS; l++) {
            if (pd->lod_n[l] == 0) continue;
            int nv = Lod_Reduzir(s_mpos + pd->inicio, pd->verts, lado * (l == 1 ? LOD_CELULA_1 : LOD_CELULA_2), s_lpos + pd->lod_ini[l], origem, maior);
            if (nv != pd->lod_n[l]) {
                pd->lod_n[l] = 0;
                continue;
            }
            for (int j = 0; j < nv; j++) {
                int o = pd->lod_ini[l] + j, v = pd->inicio + origem[j];
                memcpy(s_lcor[o], s_mcor[v], sizeof(VECTOR));
                memcpy(s_lst[o], s_mst[v], sizeof(VECTOR));
#ifdef PS2_DESENHO_VU1
                memcpy(s_lcor_i[o], s_mcor_i[v], 16);
#endif
            }
            /* as normais de novo (a forma mudou) */
            NormaisPedaco(pd, s_lnrm + pd->lod_ini[l], (const float *)(s_lpos + pd->lod_ini[l]), nv);
        }
    }
    s_l_total = total;
fim:
    free(tmp);
    free(origem);
}

/* o nível de um objeto neste quadro: o raio dele na tela (o raio da caixa * a escala da projeção / a distância), e
 * descendo para o nível que existe */
static int NivelLod(const Mundo *m, const Pedaco *pd, const float *cam)
{
    float c[3], r2 = 0.0f, d2 = 0.0f;
    for (int e = 0; e < 3; e++) {
        c[e] = 0.5f * (pd->min[e] + pd->max[e]);
        float h = 0.5f * (pd->max[e] - pd->min[e]);
        r2 += h * h;
        d2 += (c[e] - cam[e]) * (c[e] - cam[e]);
    }
    float d = sqrtf(d2);
    int nivel = d < 1e-3f ? 0 : Lod_Nivel(sqrtf(r2) * fabsf(m->view_screen[0]) * 2048.0f / d);
    if (s_div && nivel == 0) nivel = 1; /* F51: na tela dividida, um nível abaixo (o que não tem o 1 volta ao 0 abaixo) */
    while (nivel > 0 && pd->lod_n[nivel] == 0) nivel--;
    return nivel;
}
#endif

/* as normais do personagem neste quadro: o importado pelo skin das normais de ligação; o boneco (caixas), as das faces */
static void JogadorNormais(Mundo *m)
{
    /* DT-303: as normais do jogador (s_jnrm) vão por referência quando ele vai pela VU1 sem o skin; o caminho do skin
     * pela VU1 (o do Farol) não passa aqui */
    Quadro_Esperar();
    if (Personagem_Importado()) Personagem_NormaisEE(&m->pers, s_jnrm_bind, s_jnrm);
    else Luz_Normais(s_jnrm, (const float *)m->jpos, 4, m->n_j, 0);
}

/* as cores iluminadas pelo EE: as dos objetos quando a luz muda; as do personagem (jogador_ee = 1) a cada quadro.
 * No desenho pela VU1 os objetos ficam de fora: a VU1 ilumina cada vértice, e as cores do EE só servem ao que o EE recorta
 * naquele quadro (LuzPedaco). Assim uma luz que muda todo quadro (o facho do farol, 2026-10-16) não refaz as cores de todos
 * os vértices: antes custava ~10 ms do EE por quadro na ilha. */
static void LuzQuadro(Mundo *m, int jogador_ee)
{
    int v = Luz_Versao();
#ifdef PS2_DESENHO_VU1
    s_luz_versao = v;
#endif
    if (v != s_luz_versao) {
        Luz_Cores(s_mcor_luz, s_mcor, s_mnrm, m->n_modelos);
        if (s_l_total > 0) Luz_Cores(s_lcor_luz, s_lcor, s_lnrm, s_l_total);
        s_luz_versao = v;
    }
    if (jogador_ee) {
        JogadorNormais(m);
#ifdef PS2_DESENHO_VU1
        /* (DT-225) com a luz em faixas no jogador, a mesma conta da VU1 também pelo recorte do EE */
        if (s_cel_jogador) Luz_CoresCel(s_jcor_luz, m->jcor, s_jnrm, m->n_j, Vu1_CelFaixasAtual());
        else
#endif
            Luz_Cores(s_jcor_luz, m->jcor, s_jnrm, m->n_j);
    }
}

#ifdef PS2_DESENHO_VU1
/* as cores iluminadas pelo EE de um pedaço (na versão de LOD nv), só se a luz ou as cores mudaram desde a última vez.
 * Uma luz que muda todo quadro (o facho do farol) refaz 1/LUZ_FATIAS dos vértices de cada pedaço por quadro, em fatias
 * que andam: o custo do EE cai a 1/LUZ_FATIAS e fica igual em todo quadro, sem pico num pedaço grande (medido em
 * 2026-10-16: a ilha acesa do Farol ia de ~11 a ~19 ms de EE). Com os objetos remontados (a geração mudou), refaz tudo
 * na hora. */
#define LUZ_FATIAS 4
/* (DT-225) as cores pela luz do pedaço no EE: com a luz em faixas no modelo dele, a mesma conta das entradas Cel da VU1 */
static void LuzCoresPedaco(const Pedaco *pd, VECTOR *dst, const VECTOR *cor, const VECTOR *nrm, int n)
{
    if (pd->modelo >= 0 && pd->modelo < MODELOS_MAX && s_cel_modelo[pd->modelo]) Luz_CoresCel(dst, cor, nrm, n, Vu1_CelFaixasAtual());
    else Luz_Cores(dst, cor, nrm, n);
}

static void LuzPedaco(Pedaco *pd, int nv)
{
    int v = Luz_Versao();
    VECTOR *dst = nv ? s_lcor_luz + pd->lod_ini[nv] : s_mcor_luz + pd->inicio;
    /* (RV19: o pedaço na luz viva entra com a cor assada mais ela, o s_lv_cor; ele não tem LOD enquanto ela está nele) */
    const VECTOR *cor = nv ? s_lcor + pd->lod_ini[nv] : (s_lv_ped[pd - s_ped] ? s_lv_cor : s_mcor) + pd->inicio,
                 *nrm = nv ? s_lnrm + pd->lod_ini[nv] : s_mnrm + pd->inicio;
    int n = nv ? pd->lod_n[nv] : pd->verts;
    /* as faixas mudaram (ps2.cel_faixas): as cores guardadas na luz em faixas valem de novo */
    static int faixas_vistas = -1;
    if (faixas_vistas != Vu1_CelFaixasAtual()) {
        faixas_vistas = Vu1_CelFaixasAtual();
        s_luz_geracao++;
    }
    if (pd->luz_g[nv] != s_luz_geracao) {
        LuzCoresPedaco(pd, dst, cor, nrm, n);
        pd->luz_v[nv] = v;
        pd->luz_g[nv] = s_luz_geracao;
        pd->luz_pos[nv] = 0;
        return;
    }
    if (pd->luz_v[nv] == v) return;
    /* a fatia deste quadro (de 3 em 3: um triângulo inteiro com a mesma luz) */
    int fatia = ((n + LUZ_FATIAS - 1) / LUZ_FATIAS + 2) / 3 * 3, ini = pd->luz_pos[nv];
    if (ini >= n) ini = 0;
    int q = n - ini < fatia ? n - ini : fatia;
    LuzCoresPedaco(pd, dst + ini, cor + ini, nrm + ini, q);
    ini += q;
    if (ini >= n) { /* a volta toda: as cores estão na luz desta versão (ou bem perto dela) */
        ini = 0;
        pd->luz_v[nv] = v;
    }
    pd->luz_pos[nv] = ini;
}
#endif

/* o chão para o IK dos pés (personagem.c): o terreno (ou y = 0) e o topo das caixas embaixo de (x, z) até ymax */
static const Mundo *s_mundo_chao;
static float ChaoDosPes(float x, float z, float ymax)
{
    float h = Terreno_Existe() ? Terreno_Altura(x, z) : 0.0f;
    for (int k = 0; s_mundo_chao && k < s_mundo_chao->n_caixas; k++) {
        const Caixa *b = &s_mundo_chao->caixas[k];
        if (x >= b->min[0] && x <= b->max[0] && z >= b->min[2] && z <= b->max[2] && b->max[1] <= ymax && b->max[1] > h) h = b->max[1];
    }
    return h;
}

/* o IK dos pés dos atores (DT-164): o jogador remoto e quem o jogo ligou (ps2.entidade_ik); o custo do quadro medido */
static int s_ik_n, s_ik_n_ult;
static u32 s_ik_ticks, s_ik_ticks_ult;
static void IkQuadro(void)
{
    s_ik_n_ult = s_ik_n;
    s_ik_ticks_ult = s_ik_ticks;
    s_ik_n = 0;
    s_ik_ticks = 0;
}

/* F61: o corpo mole de cada entidade e o mapa dos ossos de cada tipo de ator (0 = não montado, 1 = certo, -1 = o
 * esqueleto sem os 6 pontos: o pedido volta ao clipe) */
static Ragdoll s_rag[ENT_MAX];
static RagdollMapa s_rag_mapa[ATORES_MAX];
static signed char s_rag_mapa_ok[ATORES_MAX];

/* com o pedido, os 6 pontos saem da pose de agora (s_aossos); solto, um passo e os ossos seguem os pontos. O corpo fica no
 * espaço do ator (em volta dos pés, sem o giro), com o chão em y = 0 */
static void RagdollAtor(int k, int t, Entidade *en)
{
    if (!en->ragdoll) return;
    const PersIa *pa = g_AtoresIa[t].p;
    if (!s_rag_mapa_ok[t])
        s_rag_mapa_ok[t] = Ragdoll_Mapa(&s_rag_mapa[t], pa->pai, pa->junta, pa->ossos, g_AtoresIa[t].ossos_nomes, pa->pernas, pa->cabeca) ? 1 : -1;
    if (s_rag_mapa_ok[t] < 0) {
        en->ragdoll = 0;
        return;
    }
    if (en->ragdoll == 1) {
        float pts[RAGDOLL_PONTOS][3], cy = cosf(en->yaw), sy = sinf(en->yaw);
        const float *w = en->ragdoll_v;
        const float v[3] = { w[0] * cy - w[2] * sy, w[1], w[0] * sy + w[2] * cy }; /* do mundo para o espaço do ator */
        Ragdoll_PontosDaPose(&s_rag_mapa[t], (const float(*)[12])s_aossos, pts);
        Ragdoll_Iniciar(&s_rag[k], pts, v, 0.0f);
        en->ragdoll = 2;
    } else
        Ragdoll_Passo(&s_rag[k], 1.0f / 60.0f, 1);
    Ragdoll_Ossos(&s_rag[k], &s_rag_mapa[t], s_aossos);
}

static void IkAtor(const Entidade *en, int t)
{
    if (!en->ik || en->clipe_fixo >= 0 || !g_PersChao || en->ragdoll) return; /* (o lutador tem o quadro exato do combate) */
    u32 t0 = cpu_ticks();
    if (Ator_IK(t, s_aossos, en->yaw, en->pos, g_PersChao, 0) >= 0) s_ik_n++;
    s_ik_ticks += cpu_ticks() - t0;
}

void Mundo_AtoresIK(int *atores, int *us)
{
    *atores = s_ik_n_ult;
    *us = (int)(s_ik_ticks_ult / 295u); /* (294.912 cpu_ticks por ms) */
}

#ifndef PS2_DESENHO_PS2GL
/* O som da água (AQ, 20/11): o espirro de quem cai e as bolhas de quem mergulha. A engine não tem sons próprios: toca
 * "sons/espirro" e "sons/bolhas" se o jogo os tiver no banco (o sintetizador do Studio faz os dois:
 * ps1cli ps2 sons <projeto> --efeitos espirro,bolhas); sem eles, fica só o efeito na tela. O número é achado uma vez. */
static int SomDoJogo(const char *nome, int *cache)
{
    if (*cache == -2) {
        *cache = -1;
        for (int i = 0; i < g_SonsCount; i++)
            if (g_Sons[i].nome && strcmp(g_Sons[i].nome, nome) == 0) { *cache = i; break; }
    }
    return *cache;
}

static void SomDaAgua(const Mundo *m, int bolhas, int volume)
{
    static int espirro = -2, bolha = -2;
    int s = bolhas ? SomDoJogo("sons/bolhas", &bolha) : SomDoJogo("sons/espirro", &espirro);
    if (s < 0) return;
    const float pos[3] = { m->jog.x, m->jog.y + 0.5f, m->jog.z };
    Som_Tocar3d(s, volume, pos, SOM3D_ALCANCE, (const float *)m->vista);
}
#endif

static float s_cam_passo = 0.03f; /* ED1 (21/11): o giro da câmera por quadro, pela sensibilidade e pelo inverter */
static int s_livre;               /* ED4b (21/11): a câmera livre do build de teste: o jogador voa e atravessa as paredes */
void Mundo_Livre(int liga) { s_livre = liga; }
int Mundo_LivreLigada(void) { return s_livre; }
void Mundo_CameraOpcoes(int sensibilidade, int inverter)
{
    s_cam_passo = 0.006f * (float)(sensibilidade < 1 ? 1 : (sensibilidade > 10 ? 10 : sensibilidade)) * (inverter ? -1.0f : 1.0f);
}

/* HE18: a mira da primeira pessoa. O giro e o pitch não pulam: a velocidade corre atrás do que o analógico pede
 * (MIRA_ACEL da diferença por quadro: a aceleração ao começar e a inércia ao soltar). A curva do analógico é a da zona
 * morta radial do controle.c (0,12); a sensibilidade e o inverter, os das opções (s_cam_passo). MIRA_ACEL é escolha da
 * engine (0,25: chega a 90% em 8 quadros), não valor de hardware. */
#define MIRA_ACEL 0.25f
static float s_mira_vy, s_mira_vp, s_pitch;
/* RV1: o laser da mira sobre o ombro: o alcance (0 = desligado), a altura do cano e o que ele achou no último quadro */
static float s_laser_max, s_laser_altura = 1.3f, s_laser_dist = -1.0f, s_laser_ponto[3];
static int s_laser_bateu;

void Mundo_Laser(int ligar, float alcance, float altura)
{
    s_laser_max = !ligar ? 0.0f : (alcance < 1.0f ? 1.0f : (alcance > 100.0f ? 100.0f : alcance));
    s_laser_altura = altura;
    if (!ligar) s_laser_dist = -1.0f;
}

float Mundo_LaserPonto(float *ponto, int *bateu)
{
    for (int e = 0; e < 3; e++) ponto[e] = s_laser_ponto[e];
    *bateu = s_laser_bateu;
    return s_laser_dist;
}

/* RV2: o cano e a direção do laser do último quadro e a entidade em que ele parou (-1 = nenhuma) */
static float s_laser_cano[3], s_laser_dir[3];
static int s_laser_ent = -1;

int Mundo_LaserEntidade(void) { return s_laser_dist < 0.0f ? -1 : s_laser_ent; }

int Mundo_LaserTiro(int dano, const char **hitbox)
{
    if (s_laser_dist < 0.0f) return -1;
    return Ent_Raio(s_laser_cano, s_laser_dir, s_laser_dist + 0.05f, dano, 0, hitbox);
}
float Mundo_MiraPasso(float vel, float pedido) { return vel + (pedido - vel) * MIRA_ACEL; }

void Mundo_Atualizar(Mundo *m, u32 botoes)
{
    if (m->pausa != PAUSA_FORA) return; /* a pausa (item 28e): o jogador, a câmera e a animação param */
    int ombro = Camera_OmbroLigada(); /* RV1: sobre o ombro a mira é a da primeira pessoa, só pelo analógico (o R1 é do jogo) */
    if (Camera_PrimeiraAltura() > 0.0f || ombro) {
        float giro = g_Controle.rx + (ombro ? 0.0f : ((botoes & PAD_R1) ? 1.0f : 0.0f) - ((botoes & PAD_L1) ? 1.0f : 0.0f));
        s_mira_vy = Mundo_MiraPasso(s_mira_vy, giro * s_cam_passo);
        s_mira_vp = Mundo_MiraPasso(s_mira_vp, -g_Controle.ry * s_cam_passo); /* o analógico para cima olha para cima */
        m->yaw += s_mira_vy;
        s_pitch += s_mira_vp;
        if (s_pitch > CAMERA_PITCH_MAX) s_pitch = CAMERA_PITCH_MAX, s_mira_vp = 0.0f;
        if (s_pitch < -CAMERA_PITCH_MAX) s_pitch = -CAMERA_PITCH_MAX, s_mira_vp = 0.0f;
        Camera_Pitch(s_pitch);
    } else {
        if (botoes & PAD_L1) m->yaw -= s_cam_passo;
        if (botoes & PAD_R1) m->yaw += s_cam_passo;
        s_mira_vy = s_mira_vp = s_pitch = 0.0f;
    }
    if (s_livre) { /* na câmera livre o L2 e o R2 descem e sobem */
        if (botoes & PAD_L2) m->jog.y -= 0.1f;
        if (botoes & PAD_R2) m->jog.y += 0.1f;
    } else {
        if ((botoes & PAD_L2) && m->distancia > 4.0f) m->distancia -= 0.1f;
        if ((botoes & PAD_R2) && m->distancia < 20.0f) m->distancia += 0.1f;
    }
    /* o direcional anda em relação à câmera: a câmera fica em +sen(yaw), +cos(yaw) do jogador e olha para ele */
    /* (com a câmera de uma zona, o direcional anda em relação a ela: o yaw para onde ela olha) */
    float yaw_mov = m->cam_modo != CAMERA_SEGUE ? m->cam_yaw : m->yaw;
    float s = sinf(yaw_mov), c = cosf(yaw_mov), frente = 0.0f, lado = 0.0f;
    if (botoes & PAD_UP) frente += 1.0f;
    if (botoes & PAD_DOWN) frente -= 1.0f;
    if (botoes & PAD_RIGHT) lado += 1.0f;
    if (botoes & PAD_LEFT) lado -= 1.0f;
    /* EF47 (21/11): sem o direcional, o analógico esquerdo anda (a direção e a força: meio curso, meio passo); o direito
     * gira a câmera como o L1/R1, com a mesma sensibilidade e o mesmo inverter das opções */
    if (frente == 0.0f && lado == 0.0f) {
        frente = -g_Controle.ly;
        lado = g_Controle.lx;
    }
    if (Camera_PrimeiraAltura() <= 0.0f && !ombro) m->yaw += g_Controle.rx * s_cam_passo; /* (na primeira pessoa e no ombro, pela mira acima) */
    float dx = -s * frente + c * lado, dz = -c * frente - s * lado;
    float n = sqrtf(dx * dx + dz * dz);
    if (n > 1.0f) {
        dx /= n;
        dz /= n;
    }
    float x0 = m->jog.x, z0 = m->jog.z;
    /* P28: o clipe por cima com root motion move o jogador pelo caminho dele (com a colisão), no lugar do controle */
    float raiz_x, raiz_z;
    int raiz = !m->jog_externo && Personagem_RaizPedido(&raiz_x, &raiz_z);
    if (raiz) {
        float passo = g_JogadorVelocidade * JOG_DT;
        /* FR7 (21/11/2026, a revisão dos agy): com a velocidade 0 (ps2.velocidade(0)) a divisão dava infinito e depois NaN
         * na posição, na câmera e na matriz da VU1; parado, o jogador também não anda pela raiz */
        dx = passo > 1e-6f ? raiz_x / passo : 0.0f;
        dz = passo > 1e-6f ? raiz_z / passo : 0.0f;
        /* no máximo um passo de andar por quadro (a busca das paredes do octree alcança só isso); o resto fica no pedido
         * do quadro seguinte (ele é o que falta até a raiz) */
        float rn = sqrtf(dx * dx + dz * dz);
        if (rn > 1.0f) {
            dx /= rn;
            dz /= rn;
        }
    }
    if (m->jog_externo) {
        /* os lutadores (item 55, E3): o jogador vai para onde o 1º lutador está (a física é a do lutador, em ponto fixo) */
        m->jog.vy = (m->jog_alvo[1] - m->jog.y) * 60.0f;
        m->jog.x = m->jog_alvo[0];
        m->jog.y = m->jog_alvo[1];
        m->jog.z = m->jog_alvo[2];
        m->jog.no_chao = m->jog_alvo_chao;
    } else {
        /* o chão do jogador é o terreno (só aqui: o JOGADORTEST e o gate contam com o chão em y = 0) */
        if (Terreno_Existe()) g_JogadorChao = Terreno_Altura;
#ifndef PS2_DESENHO_PS2GL
        /* AQ10: no mar, o empuxo, o mergulho (o X na água funda), o fôlego; AQ12: debaixo d'água a neblina da água */
        int estava = m->jog.na_agua;
        float vy0 = m->jog.vy;
        if (s_agua.ativa && s_agua.mar && !s_agua.foto) g_JogadorAgua = MarSuperficie; /* (RV32: a água com a foto não tem física) */
#endif
        /* EF48 (21/11): no seco o pulo é pelo aperto novo do X (segurar não pula de novo ao cair); na água, segurar mergulha */
        static int x_antes;
        int x_agora = (botoes & PAD_CROSS) != 0, pulo = m->jog.na_agua ? x_agora : (x_agora && !x_antes);
        x_antes = x_agora;
        if (s_livre) { /* ED4b: sem colisão e sem gravidade, mais rápido que andando */
            m->jog.x += dx * 0.15f;
            m->jog.z += dz * 0.15f;
            m->jog.vy = 0.0f;
        } else Octree_PassoJogador(&s_oct, &m->jog, m->caixas, m->n_caixas, dx, dz, pulo);
        g_JogadorChao = 0;
#ifndef PS2_DESENHO_PS2GL
        g_JogadorAgua = 0;
        if (!s_livre && m->jog.na_agua && s_agua.ativa && s_agua.mar && !Cin_Tocando()) { /* (na cena o jogador fica parado) */
            /* AQ10 (28/11): a correnteza leva o jogador na água (60% dela: o corpo arrasta); só se o caminho estiver livre
             * (a correnteza não passa pela parede) e sem virar o corpo para ela */
            float de[3] = { m->jog.x, m->jog.y + 0.5f, m->jog.z };
            float ate[3] = { de[0] + 0.6f * s_agua.corr[0] * JOG_DT, de[1], de[2] + 0.6f * s_agua.corr[1] * JOG_DT };
            if (Mundo_Linha(de, ate)) {
                m->jog.x = ate[0];
                m->jog.z = ate[2];
            }
        }
        if (!estava && m->jog.na_agua && vy0 < -2.0f) {
            /* o espirro: o anel forte na grade e as gotas (as partículas, na cor da espuma), mais quanto mais rápido caiu */
            Mar_Jogar(&s_mar, m->jog.x, m->jog.z, 2000);
            int n = (int)(-vy0 * 6.0f);
            Particulas_Explosao(m->jog.x, s_agua.nivel + 0.1f, m->jog.z, n > 48 ? 48 : n, 2.5f, 0.9f, 0.10f, 0.75f, 0.76f, 0.70f);
            int vol = 50 + (int)(-vy0 * 8.0f); /* mais alto quanto mais rápido caiu */
            SomDaAgua(m, 0, vol > 100 ? 100 : vol);
        }
        Efeitos_NeblinaAgua(m->jog.submerso);
        /* as bolhas: ao afundar e depois a cada 3 s debaixo d'água */
        static int bolhas_em;
        if (m->jog.submerso) {
            if (bolhas_em <= 0) { SomDaAgua(m, 1, 70); bolhas_em = 180; }
            else bolhas_em--;
        } else bolhas_em = 0;
        if (m->jog.submerso) {
            /* a luz que atravessa as ondas: duas ondas lentas de brilho somadas (de 0,85 a 1,25 da cor da água) */
            float t = (float)s_aquadros * (1.0f / 60.0f);
            Efeitos_NeblinaAguaLuz(1.05f + 0.12f * Agua_Seno(t * 2.3f) + 0.08f * Agua_Seno(t * 3.7f + 1.0f));
        }
        /* AQ9: as boias no mar (metade da correnteza: o corpo arrasta) e a entidade de cada uma junto */
        if (s_agua.ativa && s_agua.mar) {
            Mar_BoiasPasso(MarSuperficie, 0.5f * s_agua.corr[0], 0.5f * s_agua.corr[1], JOG_DT);
            for (int k = 0; k < MAR_BOIAS; k++) {
                const MarBoia *b = Mar_BoiaLer(k);
                Entidade *e = b && b->ent >= 0 ? Ent_Pegar(b->ent) : 0;
                if (!e) continue;
                e->pos[0] = b->x;
                e->pos[1] = b->y;
                e->pos[2] = b->z;
            }
        }
#endif
        if (raiz) Personagem_RaizAndou(&m->pers, m->jog.x - x0, m->jog.z - z0); /* o que andou de verdade (a parede para) */
    }
    /* a mira que segue a câmera (DT-193, ps2.mirar): o corpo olha para onde a câmera olha (ela fica atrás, em +sen/+cos) */
    if (m->pers.mira == 1) m->pers.mira_yaw = yaw_mov + 3.14159265f;
    /* a animação acompanha o quanto os pés andaram de verdade (parado numa parede, as pernas param) */
    Personagem_Passo(&m->pers, m->jog.x - x0, m->jog.z - z0, !m->jog.no_chao);
    if (m->jog_externo) m->pers.yaw = m->jog_alvo_yaw; /* virar de lado na hora, sem misturar (E4) */
#ifndef PS2_DESENHO_PS2GL
    s_mar_passos++; /* RV32: o relógio da água com a foto, em passos da lógica */
#endif
    /* o Filme 3D (item 54d): um passo do filme por passo da lógica (um VSync); enquanto toca, o jogador fica na âncora,
     * virado para onde ela manda, e a altura do chão dela sobe a câmera do filme */
    Filme3d_Quadro();
    {
        float fx, fz, fyaw;
        if (Filme3d_Ancora(&fx, &fz, &fyaw)) {
            m->jog.x = fx;
            m->jog.z = fz;
            if (Terreno_Existe()) m->jog.y = Terreno_Altura(fx, fz);
            m->jog.vy = 0.0f;
            m->pers.yaw = fyaw;
            Filme3d_Chao(m->jog.y);
        }
    }
    /* o IK dos pés: onde os pés estão no mundo e o chão embaixo deles */
    m->pers.base[0] = m->jog.x;
    m->pers.base[1] = m->jog.y;
    m->pers.base[2] = m->jog.z;
    s_mundo_chao = m;
    g_PersChao = ChaoDosPes;
    Particulas_Passo(1.0f / 60.0f);
    Spr_Passo(1.0f / 60.0f);
    Rosto_Quadro(1.0f / 60.0f); /* N22: o piscar e a expressão do jogador (a camada do morph) */
    if (m->jog_oculto) return; /* o personagem do jogador não aparece: nem os ossos nem o skin */
    u32 t_skin = cpu_ticks(); /* MJ10: o medidor (fps.h) */
#ifdef PS2_DESENHO_VU1
    /* com o skin pela VU1, aqui só os ossos; o skin dos vértices fica para o Mundo_Desenhar (no EE só se precisar) */
    if (s_skin_vu) Personagem_Animar(&m->pers);
    else
#endif
    {
        Quadro_Esperar(); /* DT-303: sem o skin pela VU1, a pose (m->jpos) vai por referência na cadeia em voo */
        t_skin = cpu_ticks(); /* (a espera do quadro anterior não é skin) */
        Personagem_Pose(&m->pers, m->jpos, m->jmin, m->jmax);
    }
    Fps_Medir(MED_SKIN, cpu_ticks() - t_skin);
}

/* ------------------------------------------------------------------ a câmera do quadro (item 52d) */

static u32 s_botoes_foto;
static int s_hud_itens;

int Mundo_HudItens(void) { return s_hud_itens; }

void Mundo_BotoesFoto(u32 botoes) { s_botoes_foto = botoes; }

static int s_fundo_quadro = -1; /* HE17: o fundo pré-renderizado deste quadro (fundo.c), ou -1 */

void Mundo_CameraQuadro(Mundo *m, float *cam_pos, float *cam_rot, int acima_do_chao)
{
    static float ult_pos[3], ult_rot[3];
    static int ult_ok, foto_antes;
    const float jp[3] = { m->jog.x, m->jog.y, m->jog.z };
    if (m->pausa == PAUSA_FOTO && ult_ok) {
        /* o modo foto: a câmera solta sai de onde a do jogo estava */
        static float foto_pos[3];
        if (!foto_antes)
            for (int e = 0; e < 3; e++) foto_pos[e] = ult_pos[e];
        if (!foto_antes) Camera_FotoComecar(ult_pos, ult_rot);
        foto_antes = 1;
        s_fundo_quadro = -1; /* HE17: a câmera solta sai da pose do fundo */
        float chao = Terreno_Existe() ? Terreno_Altura(foto_pos[0], foto_pos[2]) : 0.0f;
        Camera_FotoQuadro(s_botoes_foto, jp, chao, cam_pos, cam_rot);
        if (Terreno_Existe()) {
            /* o chão embaixo de onde ela foi parar */
            float c2 = Terreno_Altura(cam_pos[0], cam_pos[2]);
            if (c2 > chao) Camera_FotoQuadro(0, jp, c2, cam_pos, cam_rot);
        }
        for (int e = 0; e < 3; e++) foto_pos[e] = cam_pos[e];
        return;
    }
    foto_antes = 0;
    if (m->pausa != PAUSA_FORA && ult_ok) {
        /* a pausa: o mundo parou, a câmera também (o mesmo quadro de antes) */
        for (int e = 0; e < 3; e++) {
            cam_pos[e] = ult_pos[e];
            cam_rot[e] = ult_rot[e];
        }
        return;
    }
    m->cam_modo = Camera_Calcular(jp, m->yaw, m->distancia, cam_pos, cam_rot, &m->cam_yaw);
    /* HE18: nos olhos, o próprio corpo não é desenhado; ao sair da primeira pessoa ele volta (se foi ela que escondeu) */
    static int oculto_1p;
    if (m->cam_modo == CAMERA_PRIMEIRA) m->jog_oculto = oculto_1p = 1;
    else if (oculto_1p) m->jog_oculto = oculto_1p = 0;
    if (s_jog_some) m->jog_oculto = 1; /* RV9: o ps2.jogador_mostrar(false) */
    if (m->cam_modo == CAMERA_SEGUE) Camera_Braco(cam_pos, cam_rot, jp, m->caixas, m->n_caixas); /* o braço encosta na parede */
    s_laser_dist = -1.0f;
    if (s_laser_max > 0.0f && m->cam_modo == CAMERA_SEGUE && Camera_OmbroLigada()) {
        /* RV1: o laser sai do cano (à frente e à direita do corpo, na altura pedida) até onde a câmera aponta */
        float s = sinf(m->yaw), c = cosf(m->yaw);
        const float cano[3] = { jp[0] - 0.35f * s + 0.2f * c, jp[1] + s_laser_altura, jp[2] - 0.35f * c - 0.2f * s };
        s_laser_dist = Camera_Laser(cam_pos, cam_rot, cano, s_laser_max, Mundo_Raio, s_laser_ponto, &s_laser_bateu);
        /* RV2: a entidade no caminho para o laser antes da parede (só olha: o dano é do Mundo_LaserTiro) */
        s_laser_ent = -1;
        for (int e = 0; e < 3; e++) {
            s_laser_cano[e] = cano[e];
            s_laser_dir[e] = s_laser_dist > 1e-4f ? (s_laser_ponto[e] - cano[e]) / s_laser_dist : 0.0f;
        }
        float d_ent = 0.0f;
        if (s_laser_dist > 1e-4f && (s_laser_ent = Ent_Raio(cano, s_laser_dir, s_laser_dist, 0, &d_ent, 0)) >= 0) {
            for (int e = 0; e < 3; e++) s_laser_ponto[e] = cano[e] + s_laser_dir[e] * d_ent;
            s_laser_dist = d_ent;
            s_laser_bateu = 1;
        }
        Mundo_Linha3d(cano, s_laser_ponto, 255, 20, 20);
        if (s_laser_bateu)
            for (int e = 0; e < 3; e++) { /* o ponto: uma cruz de 6 cm */
                float a[3] = { s_laser_ponto[0], s_laser_ponto[1], s_laser_ponto[2] }, b[3] = { a[0], a[1], a[2] };
                a[e] -= 0.03f;
                b[e] += 0.03f;
                Mundo_Linha3d(a, b, 255, 120, 120);
            }
    }
    if (acima_do_chao && m->cam_modo == CAMERA_SEGUE && Terreno_Existe()) Camera_AcimaDoChao(cam_pos, cam_rot, jp, Terreno_Altura(cam_pos[0], cam_pos[2]));
    /* HE17: o fundo pré-renderizado só vale na pose exata da imagem: sem o tremor, e some se a cinemática ou o filme
     * mexerem na câmera */
    int fundo = m->cam_modo == CAMERA_FUNDO ? Camera_FundoAtual() : -1;
    float fp[6] = { cam_pos[0], cam_pos[1], cam_pos[2], cam_rot[0], cam_rot[1], cam_rot[2] };
    Cin_Camera(cam_pos, cam_rot); /* a cena cinematográfica (item 49h) manda na câmera enquanto toca */
    Filme3d_Camera(cam_pos, cam_rot); /* e o Filme 3D (item 54d), se o filme tem câmera, por cima dela */
    for (int e = 0; e < 3 && fundo >= 0; e++)
        if (cam_pos[e] != fp[e] || cam_rot[e] != fp[3 + e]) fundo = -1;
    s_fundo_quadro = fundo;
    if (fundo < 0) {
        Camera_LockAplicar(cam_pos, cam_rot, 0.22f); /* lock-on suave sobre alvo ativo */
        Camera_TremorQuadro(cam_pos, cam_rot); /* o tremor por trauma, por cima de tudo */
        Camera_TremorDirQuadro(cam_pos, cam_rot); /* tremor direcional de impacto/recuo */
    }
    GameFeel_BufferPasso();
    for (int e = 0; e < 3; e++) {
        ult_pos[e] = cam_pos[e];
        ult_rot[e] = cam_rot[e];
    }
    ult_ok = 1;
}

/* O bloco da água que começa no quadrado (bi, bj): até lado x lado quadrados, o mesmo passo da grade inteira. */
static Agua AguaBloco(const Agua *a, int bi, int bj, int lado)
{
    float dx = a->largura / (float)a->colunas, dz = a->profundidade / (float)a->fileiras;
    Agua b = *a;
    b.colunas = a->colunas - bi < lado ? a->colunas - bi : lado;
    b.fileiras = a->fileiras - bj < lado ? a->fileiras - bj : lado;
    b.x0 = a->x0 + (float)bi * dx;
    b.z0 = a->z0 + (float)bj * dz;
    b.largura = (float)b.colunas * dx;
    b.profundidade = (float)b.fileiras * dz;
    return b;
}

/* A água escondida embaixo do chão (DT-202: o mar do Farol passa por baixo da ilha): para cada pedaço de 2, 4 e 8 quadrados,
 * 1 se ele está inteiro dentro da grade do terreno e o chão em cima dele é mais alto que a crista mais alta das ondas
 * (Terreno_MenorAlturaRet: a menor altura das células que tocam no pedaço). O desenho pula esses pedaços. */
_Static_assert(AGUA_BLOCO == 8 && AGUA_BLOCO_MIN == 2, "a tabela da agua escondida e de 3 niveis: 2, 4 e 8 quadrados");
#define AGUA_OC2 (AGUA_MAX_COLUNAS / 2)
typedef struct {
    unsigned char n2[AGUA_OC2 * AGUA_OC2], n4[AGUA_OC2 / 2 * AGUA_OC2 / 2], n8[AGUA_OC2 / 4 * AGUA_OC2 / 4];
} AguaOculta;
static AguaOculta s_aoculta;

static void AguaCalcularOculta(const Agua *a, AguaOculta *o)
{
    memset(o, 0, sizeof *o);
    if (!Terreno_Existe()) return;
    float topo = a->nivel + a->amplitude;
    int c2 = (a->colunas + 1) / 2, f2 = (a->fileiras + 1) / 2, c4 = (c2 + 1) / 2, f4 = (f2 + 1) / 2, c8 = (c4 + 1) / 2, f8 = (f4 + 1) / 2;
    for (int j = 0; j < f2; j++)
        for (int i = 0; i < c2; i++) {
            Agua b = AguaBloco(a, i * 2, j * 2, 2);
            int dentro;
            float h = Terreno_MenorAlturaRet(b.x0, b.x0 + b.largura, b.z0, b.z0 + b.profundidade, &dentro, 0);
            o->n2[j * AGUA_OC2 + i] = dentro && h > topo;
        }
    /* o pedaço maior está escondido se os 4 de dentro dele (os que existem) estão */
    for (int j = 0; j < f4; j++)
        for (int i = 0; i < c4; i++) {
            int e = 1;
            for (int k = 0; k < 4; k++) {
                int si = 2 * i + (k & 1), sj = 2 * j + (k >> 1);
                if (si < c2 && sj < f2) e &= o->n2[sj * AGUA_OC2 + si];
            }
            o->n4[j * (AGUA_OC2 / 2) + i] = (unsigned char)e;
        }
    for (int j = 0; j < f8; j++)
        for (int i = 0; i < c8; i++) {
            int e = 1;
            for (int k = 0; k < 4; k++) {
                int si = 2 * i + (k & 1), sj = 2 * j + (k >> 1);
                if (si < c4 && sj < f4) e &= o->n4[sj * (AGUA_OC2 / 2) + si];
            }
            o->n8[j * (AGUA_OC2 / 4) + i] = (unsigned char)e;
        }
}

static int AguaEscondida(const AguaOculta *o, int bi, int bj, int lado)
{
    if (lado == 2) return o->n2[(bj / 2) * AGUA_OC2 + bi / 2];
    if (lado == 4) return o->n4[(bj / 4) * (AGUA_OC2 / 2) + bi / 4];
    if (lado == 8) return o->n8[(bj / 8) * (AGUA_OC2 / 4) + bi / 8];
    return 0;
}

int Mundo_TesteAguaBlocos(char *msg, int max)
{
    /* uma água de 20 x 12 quadrados em blocos de AGUA_BLOCO (3 x 2, os da borda menores) e de novo nos pedaços menores
     * (AGUA_BLOCO_MIN, o que cruza a borda e vai pelo EE): cada quadrado de cada bloco tem de dar os mesmos 6 vértices (a
     * posição e a cor das ondas) que o mesmo quadrado da água inteira */
    Agua a;
    Agua_Padrao(&a, -7.3f, 4.1f, 10.0f, 6.0f, 0.5f);
    a.colunas = 20;
    a.fileiras = 12;
    enum { NV = 20 * 12 * 6, NB = AGUA_BLOCO * AGUA_BLOCO * 6 };
    static VECTOR pos[NV] __attribute__((aligned(16))), cor[NV] __attribute__((aligned(16)));
    static VECTOR bpos[NB] __attribute__((aligned(16))), bcor[NB] __attribute__((aligned(16)));
    const float t = 1.7f;
    int nv = Agua_Malha(&a, t, pos, cor, NV), blocos[2] = { 0, 0 }, quadrados[2] = { 0, 0 };
    float pior = 0.0f;
    for (int v = 0; v < 2; v++) {
        int lado = v == 0 ? AGUA_BLOCO : AGUA_BLOCO_MIN;
        for (int bj = 0; bj < a.fileiras; bj += lado)
            for (int bi = 0; bi < a.colunas; bi += lado) {
                Agua b = AguaBloco(&a, bi, bj, lado);
                int nb = Agua_Malha(&b, t, bpos, bcor, NB);
                blocos[v]++;
                for (int k = 0; k < nb; k++) {
                    int j = bj + (k / 6) / b.colunas, i = bi + (k / 6) % b.colunas, g = (j * a.colunas + i) * 6 + k % 6;
                    for (int e = 0; e < 4; e++) {
                        float d1 = fabsf(bpos[k][e] - pos[g][e]), d2 = fabsf(bcor[k][e] - cor[g][e]);
                        if (d1 > pior) pior = d1;
                        if (d2 > pior) pior = d2;
                    }
                }
                quadrados[v] += nb / 6;
            }
    }
    /* a água escondida (com terreno): uma água de 2 x 2 m no meio da grade, abaixo do chão, sai toda escondida (os 3 níveis);
     * a mesma lá no alto, nada escondido */
    const char *oculta = "sem terreno (a agua escondida nao se aplica)";
    int oc_ok = 1;
    if (Terreno_Existe()) {
        Agua t;
        Agua_Padrao(&t, -1.0f, -1.0f, 2.0f, 2.0f, 0.0f);
        t.colunas = t.fileiras = 8;
        int dentro;
        float maior;
        t.nivel = Terreno_MenorAlturaRet(-1.0f, 1.0f, -1.0f, 1.0f, &dentro, &maior) - t.amplitude - 0.5f;
        static AguaOculta to;
        AguaCalcularOculta(&t, &to);
        int baixo = 0;
        for (int j = 0; j < 8; j += 2)
            for (int i = 0; i < 8; i += 2) baixo += AguaEscondida(&to, i, j, 2);
        baixo += AguaEscondida(&to, 0, 0, 4) + AguaEscondida(&to, 4, 4, 4) + AguaEscondida(&to, 0, 0, 8);
        t.nivel = maior + 1.0f; /* acima do ponto mais alto do chão ali (o relevo extremo do gate passa de 3.000 m) */
        AguaCalcularOculta(&t, &to);
        int alto = 0;
        for (int j = 0; j < 8; j += 2)
            for (int i = 0; i < 8; i += 2) alto += AguaEscondida(&to, i, j, 2);
        alto += AguaEscondida(&to, 0, 0, 8);
        oc_ok = baixo == 19 && alto == 0;
        oculta = oc_ok ? "a de baixo do chao toda escondida (19 de 19) e a de cima nada" : "a ESCONDIDA ERRADA";
    }
    snprintf(msg, (size_t)max, "agua de 20 x 12 quadrados em %d blocos de ate %d x %d (%d quadrados) e em %d de %d x %d (%d), a inteira %d; maior diferenca %.6f; %s",
             blocos[0], AGUA_BLOCO, AGUA_BLOCO, quadrados[0], blocos[1], AGUA_BLOCO_MIN, AGUA_BLOCO_MIN, quadrados[1], nv / 6, (double)pior, oculta);
    return nv == NV && quadrados[0] == nv / 6 && quadrados[1] == nv / 6 && blocos[0] == 6 && blocos[1] == 60 && pior < 1e-4f && oc_ok;
}

#ifndef PS2_DESENHO_PS2GL
/* a cor de um vértice do mar pela profundidade d (o nível menos o chão): no raso o alfa cai (o terreno aparece; no seco,
 * 0: a beira some macia), no fundo a cor escurece até a da água funda dos GIFs (#273c3d sobre o #5f8175 da textura) */
static void MarCorVertice(float d, const float tom[3], VECTOR c, u32 ci[4])
{
    float a = d <= 0.0f ? 0.0f : 0.35f + d * (0.65f / 3.0f), k = d <= 0.0f ? 0.0f : d * (1.0f / 6.0f);
    if (a > 1.0f) a = 1.0f;
    if (k > 0.5f) k = 0.5f; /* no máximo a metade do caminho: o tom multiplica a textura inteira, e a espuma apagava */
    static const float fundo[3] = { 0.41f, 0.47f, 0.52f };
    /* tom: a luz da sala (128 = 1,0; a noite escurece o mar inteiro) */
    for (int e = 0; e < 3; e++) c[e] = (1.0f + (fundo[e] - 1.0f) * k) * tom[e] * (1.0f / 128.0f);
    c[3] = a;
    for (int e = 0; e < 4; e++) ci[e] = (u32)(c[e] * 128.0f);
}

/* RV32: a textura do modelo k nas duas áreas do mar na VRAM (32 KB seguidos): os índices de 8 bits na 1ª página inteira
 * dentro delas (a arrumada do pacote do disco pede o começo numa página, como no CarregarUma) e a paleta logo depois.
 * Só as de 8 bits de até 128 x 128 cabem (16 KB, o mesmo da área de 64 x 64 de 32 bits). 1 = subiu. */
static int MarFotoSubir(int k)
{
    if (s_mar_tex[0] < 0 || s_mar_tex[1] < 0) return 0;
#ifdef PS2_PACOTE_SALAS
    if (!s_mar_foto_teste && Pacote_ModoSala() && k >= 0 && k < g_ModelosCount) Pacote_ObjetoCarregar(k); /* (pelo número: do disco) */
#endif
    if (!s_mar_foto_teste && (k < 0 || k >= g_ModelosCount)) return 0;
    const Ps2ModeloIa *mo = s_mar_foto_teste ? s_mar_foto_teste : &g_Modelos[k];
    /* (arrumada para o GS só a de 128, como no CarregarUma: as menores vêm em linhas) */
    int lado = mo->tex_lado, arrumada = (mo->tex_bits & PACOTE_TEX_GS) != 0 && lado == 128;
    if (!mo->tex || !mo->clut || (mo->tex_bits & 0xFF) == 4 || lado < 8 || lado > 128 || (lado & (lado - 1))) return 0;
    const int area = MAR_LADO * MAR_LADO; /* as palavras de uma área do mar */
    int juntas = s_mar_tex[1] == s_mar_tex[0] + area;
    if (arrumada && !juntas) return 0; /* (separadas, não há uma página inteira garantida) */
    s_mar_foto_tex = juntas ? (s_mar_tex[0] + 2047) / 2048 * 2048 : s_mar_tex[0];
    s_mar_foto_clut = juntas ? s_mar_foto_tex + area : s_mar_tex[1];
    s_mar_foto_tw = draw_log2(lado);
    s_mar_foto_tbw = lado < 64 ? 1 : lado / 64;
    if (arrumada) Enviar(mo->tex, lado / 2, lado / 2, GS_PSM_32, s_mar_foto_tex, lado / 2);
    else Enviar(mo->tex, lado, lado, GS_PSM_8, s_mar_foto_tex, s_mar_foto_tbw * 64);
    Enviar(mo->clut, 16, 16, GS_PSM_32, s_mar_foto_clut, 64);
    return 1;
}

/* RV32: a cor de base dos pontos da foto: o tom (128 = a cor da textura) vezes a luz assada da sala (a ambiente e as
 * lâmpadas, sem a sombra das caixas; sem lâmpada, só o tom), com o alfa cheio na água e 0 no seco. Com reusar, o ponto que
 * já estava na janela de antes (a di, dj quadrados dali) só copia: a conta das lâmpadas fica para a fileira nova. */
static void MarFotoCores(int di, int dj, int reusar)
{
    const Agua *a = &s_agua;
    VECTOR *velha = s_mar_pcf; /* (livre aqui: o MarQuadro refaz as cores do quadro depois da janela) */
    if (reusar) memcpy(velha, s_mar_gcor, MAR_PONTOS * sizeof(VECTOR));
    for (int gj = 0; gj <= MAR_QUADS; gj++)
        for (int gi = 0; gi <= MAR_QUADS; gi++) {
            int g = gj * (MAR_QUADS + 1) + gi, ai = gi + di, aj = gj + dj;
            float *c = s_mar_gcor[g];
            if (reusar && ai >= 0 && ai <= MAR_QUADS && aj >= 0 && aj <= MAR_QUADS)
                memcpy(c, velha[aj * (MAR_QUADS + 1) + ai], sizeof(VECTOR));
            else {
                VECTOR p = { s_mar_grade[g][0], a->nivel, s_mar_grade[g][1], 1.0f }, n = { 0.0f, 1.0f, 0.0f, 0.0f };
                for (int e = 0; e < 3; e++) c[e] = a->cor[e] * (1.0f / 128.0f);
                LuzAssada_Pintar(&s_mar_gcor[g], &p, &n, 1, 0, 0, -1);
                for (int e = 0; e < 3; e++)
                    if (c[e] > 1.99f) c[e] = 1.99f; /* (o vértice vai até 255 de 128) */
            }
            c[3] = s_mar_grade[g][3] > 0.0f ? 1.0f : 0.0f;
            for (int e = 0; e < 4; e++) s_mar_gcori[g][e] = (u32)(c[e] * 128.0f);
        }
}

/* RV32: a luz viva (as luzes do setor e a lanterna, luz_viva.h) nos pontos da foto deste quadro, por cima da cor de base
 * e com o tom da água; só se alguma alcança a janela. A normal é a da água parada. */
static void MarFotoLuzViva(const VECTOR *pp, VECTOR *pcf, u32 (*pci)[4])
{
    const float lado = (float)MAR_QUADS * s_mar_dq[0];
    const float mn[3] = { s_mar_org[0], s_agua.nivel - 0.5f, s_mar_org[1] },
                mx[3] = { s_mar_org[0] + lado, s_agua.nivel + 0.5f, s_mar_org[1] + lado };
    if (!LuzViva_TocaCaixa(mn, mx)) return;
    static const float cima[3] = { 0.0f, 1.0f, 0.0f };
    const float tom[3] = { s_agua.cor[0] * (1.0f / 128.0f), s_agua.cor[1] * (1.0f / 128.0f), s_agua.cor[2] * (1.0f / 128.0f) };
    for (int g = 0; g < MAR_PONTOS; g++) {
        if (pcf[g][3] <= 0.0f) continue; /* o seco */
        float v[3] = { 0.0f, 0.0f, 0.0f };
        LuzViva_Somar(v, pp[g], cima);
        if (v[0] + v[1] + v[2] <= 0.0f) continue;
        for (int e = 0; e < 3; e++) {
            float c = pcf[g][e] + tom[e] * v[e];
            if (c > 1.99f) c = 1.99f;
            pcf[g][e] = c;
            pci[g][e] = (u32)(c * 128.0f);
        }
    }
}

/* a malha plana do mar (até MAR_QUADS x MAR_QUADS quadrados), em blocos de MAR_BLOCO com os vértices juntos; o S/T é o
 * lugar no mundo (a textura repete a cada MAR_LADO texels) */
/* AQ8: a janela da malha com o canto em (ox, oz) (preso à grade de placas do mundo: a textura e as ondas não pulam): a
 * posição de base, o S/T, a fundura e a cor de base de cada vértice, a grade das ondas, a beira e o seco. O que fica fora
 * da área do mar sai seco. Refeita só quando a câmera anda uma placa (MarQuadro). */
static void MarJanela(float ox, float oz)
{
    /* (RV32: na foto a textura repete a cada azulejo metros) */
    const float dq = s_mar_dq[0], s_lado = s_mar_foto ? 1.0f / s_agua.azulejo : 1.0f / (MAR_TEXEL_M * (float)MAR_LADO);
    ox = floorf(ox / dq) * dq;
    oz = floorf(oz / dq) * dq;
    if (ox == s_mar_org[0] && oz == s_mar_org[1]) return;
    const float antes_x = s_mar_org[0], antes_z = s_mar_org[1]; /* (RV32: de onde a janela veio) */
    s_mar_org[0] = ox;
    s_mar_org[1] = oz;
    static const int q[6][2] = { { 0, 0 }, { 1, 0 }, { 1, 1 }, { 0, 0 }, { 1, 1 }, { 0, 1 } };
    const Agua *a = &s_agua;
    int terreno = Terreno_Existe();
    s_n_gbeira = 0;
    /* FR1 (20/11/2026): tudo de um vértice depende só do ponto da grade dele (a posição, a fundura pelo terreno, o S/T, a
     * cor de base, a beira): a conta é feita nos 1089 pontos e copiada para os 6144 vértices (antes a altura do terreno e
     * a cor eram feitas em cada vértice, ~6 vezes cada ponto: o pico do quadro em que a câmera passa de placa) */
    VECTOR *st_g = s_mar_stg;
    for (int gj = 0; gj <= MAR_QUADS; gj++)
        for (int gi = 0; gi <= MAR_QUADS; gi++) {
            int g = gj * (MAR_QUADS + 1) + gi;
            float x = ox + (float)gi * dq, z = oz + (float)gj * dq;
            int fora = x < a->x0 || x > a->x0 + a->largura || z < a->z0 || z > a->z0 + a->profundidade;
            float d = fora ? -1.0f : terreno ? a->nivel - Terreno_Altura(x, z) : 10.0f;
            st_g[g][0] = x * s_lado;
            st_g[g][1] = z * s_lado;
            st_g[g][2] = 0.0f;
            st_g[g][3] = 1.0f;
            if (!s_mar_foto) MarCorVertice(d, a->cor, s_mar_gcor[g], s_mar_gcori[g]);
            /* o ponto da grade das ondas (AQ8): a posição de base e o quanto a onda cresce ali (no raso ela morre) */
            s_mar_grade[g][0] = x;
            s_mar_grade[g][1] = z;
            s_mar_grade[g][2] = d <= 0.0f ? 0.0f : d >= 1.5f ? 1.0f : d * (1.0f / 1.5f);
            s_mar_grade[g][3] = d;
            if (!s_mar_foto && d > MAR_BEIRA_SECO && d < 0.6f) s_mar_gbeira[s_n_gbeira++] = (unsigned short)g;
        }
    if (s_mar_foto) {
        /* RV32: a cor de base da foto (sem a espuma da beira); a janela que andou poucos quadrados com as mesmas lâmpadas
         * reaproveita os pontos que continuam nela */
        float fx = (ox - antes_x) / dq, fz = (oz - antes_z) / dq;
        int reusar = s_mar_foto_luz == LuzAssada_Versao() && fabsf(fx) <= (float)MAR_QUADS && fabsf(fz) <= (float)MAR_QUADS;
        MarFotoCores(reusar ? (int)floorf(fx + 0.5f) : 0, reusar ? (int)floorf(fz + 0.5f) : 0, reusar);
        s_mar_foto_luz = LuzAssada_Versao();
    }
    /* os quadrados na ordem Z (Morton): o bloco de lado 2^k alinhado é um trecho só dos vértices; o seco (os 6 vértices
     * sem água) sobe pela árvore: o bloco é seco se os 4 filhos são */
    for (int mq = 0; mq < MAR_QUADS * MAR_QUADS; mq++) {
        int i, j, v = mq * 6, seco = 1;
        MarDesentrelacar(mq, &i, &j);
        if (s_mar_foto) { /* RV32: a repetição inteira do quadrado (o S/T dos vértices dele conta a partir dela, no MarQuadro) */
            const float *canto = st_g[j * (MAR_QUADS + 1) + i];
            s_mar_foto_q[mq][0] = floorf(canto[0]);
            s_mar_foto_q[mq][1] = floorf(canto[1]);
        }
        for (int k = 0; k < 6; k++, v++) {
            int g = (j + q[k][1]) * (MAR_QUADS + 1) + (i + q[k][0]);
            s_mar_gi[v] = (unsigned short)g;
            if (!s_mar_foto) memcpy(s_marst[v], st_g[g], sizeof(VECTOR)); /* (RV32: o S/T da foto é feito a cada quadro, no MarQuadro) */
            if (s_mar_grade[g][3] > MAR_BEIRA_SECO) seco = 0; /* (a areia logo acima da água também: a beira sobe nela) */
        }
        s_mar_seco[0][mq] = (unsigned char)seco;
    }
    for (int n = 1; n < MAR_NIVEIS; n++)
        for (int m = 0; m < (MAR_QUADS * MAR_QUADS) >> (2 * n); m++)
            s_mar_seco[n][m] = s_mar_seco[n - 1][4 * m] & s_mar_seco[n - 1][4 * m + 1] & s_mar_seco[n - 1][4 * m + 2] & s_mar_seco[n - 1][4 * m + 3];
}

static void MarMontarMalha(const Agua *a)
{
    free(s_marposb[0]);
    free(s_marposb[1]);
    free(s_marstb[0]);
    free(s_marstb[1]);
    free(s_mar_gi);
    free(s_mar_stg); /* o bloco dos pontos (FR1) */
    for (int k = 0; k < 2; k++) {
        free(s_marcfb[k]);
        free(s_marcib[k]);
        s_marcfb[k] = 0;
        s_marcib[k] = 0;
    }
    s_n_gbeira = 0;
    s_marcf = 0;
    s_marci = 0;
    s_marpos = s_marposb[0] = s_marposb[1] = s_marst = s_marstb[0] = s_marstb[1] = 0;
    s_mar_stg = s_mar_gcor = s_mar_pp = s_mar_pcf = 0;
    s_mar_gcori = s_mar_pci = 0;
    s_mar_gi = 0;
    Mar_BoiasLimpar(); /* as boias são do mar da sala */
    s_mar_foto = 0;
    if (!a || !a->ativa || !a->mar) return;
    /* RV32: a foto: a textura do modelo sobe para a VRAM; se não sobe (sem textura de 8 bits de até 128), não há água */
    if (a->foto && !MarFotoSubir(a->foto - 1)) return;
    int nv = MAR_QUADS * MAR_QUADS * 6;
    s_marposb[0] = (VECTOR *)memalign(64, (size_t)nv * sizeof(VECTOR));
    s_marposb[1] = (VECTOR *)memalign(64, (size_t)nv * sizeof(VECTOR));
    s_marst = s_marstb[0] = (VECTOR *)memalign(64, (size_t)nv * sizeof(VECTOR));
    if (a->foto) s_marstb[1] = (VECTOR *)memalign(64, (size_t)nv * sizeof(VECTOR)); /* RV32: o S/T da foto, um buffer por quadro */
    s_mar_gi = (unsigned short *)malloc((size_t)nv * sizeof *s_mar_gi);
    /* FR1: o bloco dos pontos: 6 tabelas de MAR_PONTOS x 16 bytes (104 KB) */
    VECTOR *bloco = (VECTOR *)memalign(64, 6u * MAR_PONTOS * sizeof(VECTOR));
    if (bloco) {
        s_mar_stg = bloco;
        s_mar_gcor = bloco + MAR_PONTOS;
        s_mar_pp = bloco + 2 * MAR_PONTOS;
        s_mar_pcf = bloco + 3 * MAR_PONTOS;
        s_mar_gcori = (u32(*)[4])(bloco + 4 * MAR_PONTOS);
        s_mar_pci = (u32(*)[4])(bloco + 5 * MAR_PONTOS);
    }
    for (int k = 0; k < 2; k++) {
        s_marcfb[k] = (VECTOR *)memalign(64, (size_t)nv * sizeof(VECTOR));
        s_marcib[k] = (u32(*)[4])memalign(64, (size_t)nv * sizeof **s_marcib);
    }
    if (!s_marposb[0] || !s_marposb[1] || !s_marst || (a->foto && !s_marstb[1]) || !s_mar_gi || !bloco || !s_marcfb[0] || !s_marcfb[1] || !s_marcib[0] ||
        !s_marcib[1]) {
        MarMontarMalha(0);
        return;
    }
    s_marpos = s_marposb[0];
    s_mar_foto = a->foto != 0;
    s_mar_foto_luz = -1;
    if (s_mar_foto) /* (o S e o T são do MarQuadro; aqui o resto do vetor dos dois buffers, uma vez) */
        for (int k = 0; k < 2; k++)
            for (int v = 0; v < nv; v++) {
                s_marstb[k][v][0] = s_marstb[k][v][1] = s_marstb[k][v][2] = 0.0f;
                s_marstb[k][v][3] = 1.0f;
            }
    s_mar_esc = a->amplitude * (1.0f / 0.25f); /* a amplitude padrão da água (0,25) = a escala 1 das ondas */
    Mar_Iniciar(&s_mar, 1717u);
    Mar_Correnteza(&s_mar, a->corr[0], a->corr[1]);
    /* a janela: 32 x 32 placas de até 2,5 m (80 m) que acompanham a câmera (MarQuadro); num lago menor, o lago inteiro
     * (RV32: na foto as placas têm até 1,25 m, 40 m: a luz da lanterna aparece nos vértices) */
    float dq = a->foto ? 1.25f : 2.5f;
    if (a->largura / (float)MAR_QUADS < dq) dq = a->largura / (float)MAR_QUADS;
    if (a->profundidade / (float)MAR_QUADS < dq) dq = a->profundidade / (float)MAR_QUADS;
    s_mar_dq[0] = s_mar_dq[1] = dq;
    s_mar_org[0] = s_mar_org[1] = 1.0e9f; /* força a 1ª janela */
    s_agua = *a;                          /* (o Mundo_DefinirAgua guarda depois; a janela já lê a área) */
    /* (RV32: a 1ª janela da foto fica para o 1º MarQuadro, já em volta da câmera: a conta das lâmpadas nos 1089 pontos
     * custa ~4 ms e aqui seria jogada fora no quadro seguinte) */
    if (!s_mar_foto) MarJanela(a->x0 + 0.5f * a->largura - 0.5f * (float)MAR_QUADS * dq, a->z0 + 0.5f * a->profundidade - 0.5f * (float)MAR_QUADS * dq);
    s_marcf = s_marcfb[0];
    s_marci = s_marcib[0];
}

/* FR1 (20/11/2026): o tempo do EE em cada parte do mar, somado desde a última leitura (cpu_ticks): 0 a textura (o
 * Mar_Passo), 1 as ondas de Gerstner, 2 o Fresnel, 3 os vértices, 4 a beira; e quantos quadros */
static u32 s_mar_t[5];
static int s_mar_tq;

int Mundo_MarTempos(int us[5])
{
    int q = s_mar_tq;
    for (int k = 0; k < 5; k++) {
        us[k] = q > 0 ? (int)(s_mar_t[k] / 295u / (u32)q) : 0; /* (294.912 cpu_ticks por ms) */
        s_mar_t[k] = 0;
    }
    s_mar_tq = 0;
    return q;
}

/* AQ: um quadro do mar (a onda, as manchas, a correnteza e o anel do jogador andando na água) e o pacote que sobe a
 * textura para a área deste quadro; devolve a área (0 ou 1) */
static int MarQuadro(const Mundo *m, const float *cam)
{
    u32 t0 = cpu_ticks(), t1;
    s_mar_tq++;
    s_mar_slot ^= 1;
    qword_t *pq = s_mar_pac[s_mar_slot];
    /* o jogador na água: a cada passo de 0,3 m um anel onde ele está (RV32: a foto não tem os anéis nem a textura simulada) */
    if (!s_mar_foto && m->jog.x > s_agua.x0 && m->jog.x < s_agua.x0 + s_agua.largura && m->jog.z > s_agua.z0 && m->jog.z < s_agua.z0 + s_agua.profundidade &&
        m->jog.y < s_agua.nivel + 0.3f) {
        float ddx = m->jog.x - s_mar_jx, ddz = m->jog.z - s_mar_jz;
        if (ddx * ddx + ddz * ddz > 0.09f) {
            Mar_Jogar(&s_mar, m->jog.x, m->jog.z, 1500);
            s_mar_jx = m->jog.x;
            s_mar_jz = m->jog.z;
        }
    }
    if (!s_mar_foto) Mar_Passo(&s_mar, (u32 *)&pq[6]);
    t1 = cpu_ticks();
    s_mar_t[0] += t1 - t0;
    t0 = t1;
    /* AQ8: a janela da malha acompanha a câmera: o meio dela 25 m adiante, na direção do jogador (o que a câmera vê) */
    {
        float fx = m->jog.x - cam[0], fz = m->jog.z - cam[2], n = sqrtf(fx * fx + fz * fz);
        if (n > 0.01f) {
            fx /= n;
            fz /= n;
        }
        float meio = 0.5f * (float)MAR_QUADS * s_mar_dq[0];
        /* (RV32: a janela da foto é menor: o meio dela a 5/16 do lado adiante, a proporção dos 25 m nos 80; e a cor de
         * base é refeita quando as lâmpadas assadas mudam) */
        float adiante = s_mar_foto ? 0.625f * meio : 25.0f;
        if (s_mar_foto && s_mar_foto_luz != LuzAssada_Versao()) s_mar_org[0] = 1.0e9f;
        MarJanela(cam[0] + adiante * fx - meio, cam[2] + adiante * fz - meio);
    }
    /* AQ8 e AQ11: as ondas de Gerstner e os anéis da grade (quem anda ou cai na água) nos 33 x 33 pontos, copiados para
     * os vértices do buffer deste quadro */
    {
        static float off[(MAR_QUADS + 1) * (MAR_QUADS + 1)][3];
        float t = (float)(s_mar_foto ? s_mar_passos : s_aquadros) * (1.0f / 60.0f); /* (RV32: a foto pelo relógio da lógica) */
        for (int g = 0; g < (MAR_QUADS + 1) * (MAR_QUADS + 1); g++) {
            float f = s_mar_grade[g][2];
            if (f <= 0.0f || (s_mar_foto && s_mar_esc <= 0.0f)) { /* (RV32: a foto com a amplitude 0 fica parada) */
                off[g][0] = off[g][1] = off[g][2] = 0.0f;
                continue;
            }
            float dy, dx, dz;
            Mar_Gerstner(s_mar_esc * f, s_mar_grade[g][0], s_mar_grade[g][1], t, &dy, &dx, &dz);
            off[g][0] = dx;
            off[g][1] = dy + 0.15f * f * Mar_Onda(&s_mar, s_mar_grade[g][0], s_mar_grade[g][1]);
            off[g][2] = dz;
        }
        t1 = cpu_ticks();
        s_mar_t[1] += t1 - t0;
        t0 = t1;
        /* o céu refletido (o Fresnel): olhando de lado (de longe, rasante) a água reflete mais e clareia na direção do céu;
         * olhando para baixo, quase nada. Por ponto da grade: (1 - cos)^3, o cos do ângulo da vista com a vertical */
        static float fr[(MAR_QUADS + 1) * (MAR_QUADS + 1)];
        for (int g = 0; !s_mar_foto && g < (MAR_QUADS + 1) * (MAR_QUADS + 1); g++) { /* (RV32: a foto não reflete o céu) */
            float ex = s_mar_grade[g][0] - cam[0], ey = s_agua.nivel - cam[1], ez = s_mar_grade[g][1] - cam[2];
            float dist = sqrtf(ex * ex + ey * ey + ez * ez) + 0.01f, c = (ey < 0.0f ? -ey : ey) / dist, u = 1.0f - c;
            fr[g] = u * u * u;
        }
        t1 = cpu_ticks();
        s_mar_t[2] += t1 - t0;
        t0 = t1;
        s_mar_buf ^= 1;
        VECTOR *p = s_marposb[s_mar_buf], *cf = s_marcfb[s_mar_buf];
        u32(*ci)[4] = s_marcib[s_mar_buf];
        /* FR1 (20/11/2026): tudo de um vértice vem do ponto da grade dele (a posição com a onda, a cor de base da fundura
         * vezes o Fresnel): a conta é feita uma vez por ponto (1089) e copiada para os 6144 vértices (antes, 1,7 ms do EE
         * por quadro com a conta em cada vértice; o resultado é o mesmo) */
        VECTOR *pp = s_mar_pp, *pcf = s_mar_pcf;
        u32(*pci)[4] = s_mar_pci;
        for (int g = 0; g < MAR_PONTOS; g++) {
            pp[g][0] = s_mar_grade[g][0] + off[g][0];
            pp[g][1] = s_agua.nivel + off[g][1];
            pp[g][2] = s_mar_grade[g][1] + off[g][2];
            pp[g][3] = 1.0f; /* o w: a VU1 usa (sem ele os blocos da VU1 sumiam; o recorte do EE põe o dele) */
            float k = s_mar_foto ? 1.0f : 1.0f + 0.45f * fr[g];
            for (int e = 0; e < 3; e++) {
                pcf[g][e] = s_mar_gcor[g][e] * k;
                pci[g][e] = (u32)(pcf[g][e] * 128.0f);
            }
            pcf[g][3] = s_mar_gcor[g][3];
            pci[g][3] = s_mar_gcori[g][3];
        }
        if (s_mar_foto) MarFotoLuzViva(pp, pcf, pci);
        t1 = cpu_ticks();
        s_mar_t[3] += t1 - t0;
        t0 = t1;
        /* AQ3: a beira. A frente da água sobe e desce na areia (a fundura dela vai de -0,4 a 0,4 m, devagar e com a fase
         * pelo lugar); atrás da frente a lâmina fina de água, nela a faixa de espuma, e à frente a areia molhada que a água
         * acabou de deixar (escura). Por ponto da beira, como as cores acima */
        for (int b = 0; b < s_n_gbeira; b++) {
            int g = s_mar_gbeira[b];
            float d = s_mar_grade[g][3];
            float run = 0.5f + 0.5f * Agua_Seno(t * 1.1f + 0.35f * (s_mar_grade[g][0] + s_mar_grade[g][1]));
            float frente = -0.4f + 0.8f * run, dd = d - frente;
            float espuma = 1.0f - (dd < 0.0f ? -dd : dd) * (1.0f / 0.2f);
            espuma = espuma < 0.0f ? 0.0f : espuma;
            float c[4];
            for (int e = 0; e < 4; e++) c[e] = s_mar_gcor[g][e];
            if (d > frente && d <= 0.0f) c[3] = 0.5f;                      /* a lâmina de água na areia */
            if (d <= frente && dd > -0.25f) {                              /* a areia molhada */
                for (int e = 0; e < 3; e++) c[e] = 0.35f;
                c[3] = 0.3f;
            }
            for (int e = 0; e < 3; e++) c[e] = c[e] + espuma * (1.7f - c[e]); /* a espuma clareia (1,7 = quase branco) */
            if (espuma * 0.9f > c[3]) c[3] = espuma * 0.9f;
            for (int e = 0; e < 4; e++) {
                pcf[g][e] = c[e];
                pci[g][e] = (u32)(c[e] * 128.0f);
            }
        }
        t1 = cpu_ticks();
        s_mar_t[4] += t1 - t0;
        t0 = t1;
        /* os vértices: três cópias de 128 bits (lq/sq) cada; os buffers são alinhados em 64 e os do ponto em 16 (o
         * may_alias deixa ler o float e o u32 como u128 sem quebrar a regra de aliasing) */
        typedef u128 __attribute__((may_alias)) u128a;
        u128a *dp = (u128a *)p, *dc = (u128a *)cf, *di = (u128a *)ci;
        const u128a *sp = (const u128a *)pp, *sc = (const u128a *)pcf, *si = (const u128a *)pci;
        for (int v = 0; v < MAR_QUADS * MAR_QUADS * 6; v++) {
            int g = s_mar_gi[v];
            dp[v] = sp[g];
#ifndef PS2_DESENHO_VU1
            dc[v] = sc[g]; /* (na VU1 a cor em float só vale para o recorte do EE, que copia os blocos dele: MarCoresRecorte) */
#endif
            di[v] = si[g];
        }
#ifdef PS2_DESENHO_VU1
        (void)dc;
        (void)sc;
#endif
        if (s_mar_foto) {
            /* RV32: a imagem anda com a correnteza. O S/T de cada vértice = o do ponto dele, menos a repetição inteira do
             * quadrado (o número fica pequeno), menos o quanto a água andou (só a fração: uma repetição inteira é a mesma
             * imagem), mais 1 para não ficar negativo */
            float ax = t * s_agua.corr[0] / s_agua.azulejo, az = t * s_agua.corr[1] / s_agua.azulejo;
            ax = 1.0f - (ax - floorf(ax));
            az = 1.0f - (az - floorf(az));
            const VECTOR *st_g = s_mar_stg;
            VECTOR *st = s_marstb[s_mar_buf]; /* (o buffer deste quadro: o do anterior pode estar indo para a VU1) */
            for (int mq = 0, v = 0; mq < MAR_QUADS * MAR_QUADS; mq++) {
                float bx = ax - s_mar_foto_q[mq][0], bz = az - s_mar_foto_q[mq][1];
                for (int k = 0; k < 6; k++, v++) {
                    int g = s_mar_gi[v];
                    st[v][0] = st_g[g][0] + bx;
                    st[v][1] = st_g[g][1] + bz;
                }
            }
            s_marst = st;
        }
        s_marpos = p;
        s_marcf = cf;
        s_marci = ci;
    }
    s_mar_t[3] += cpu_ticks() - t0;
    int end = s_mar_tex[s_mar_slot];
    pq[0].dw[0] = GIF_SET_TAG(4, 0, 0, 0, GIF_FLG_PACKED, 1);
    pq[0].dw[1] = GIF_REG_AD;
    pq[1].dw[0] = GS_SET_BITBLTBUF(0, 0, 0, end >> 6, MAR_LADO / 64, GS_PSM_32);
    pq[1].dw[1] = GS_REG_BITBLTBUF;
    pq[2].dw[0] = GS_SET_TRXPOS(0, 0, 0, 0, 0);
    pq[2].dw[1] = GS_REG_TRXPOS;
    pq[3].dw[0] = GS_SET_TRXREG(MAR_LADO, MAR_LADO);
    pq[3].dw[1] = GS_REG_TRXREG;
    pq[4].dw[0] = GS_SET_TRXDIR(0);
    pq[4].dw[1] = GS_REG_TRXDIR;
    pq[5].dw[0] = GIF_SET_TAG(MAR_LADO * MAR_LADO / 4, 1, 0, 0, GIF_FLG_IMAGE, 0);
    pq[5].dw[1] = 0;
    FlushCache(0);
    return s_mar_slot;
}

/* o prefixo do mar (GIFTAG A+D: TEXFLUSH, TEX0 da textura de 64x64 com o alfa dela, TEX1 sem filtro, CLAMP repetindo,
 * ALPHA (Cs - Cd) * As + Cd e ZBUF gravando) */
#define MAR_PRE_QW 7
static void PrefixoMar(qword_t *pre, const zbuffer_t *z, int tex)
{
    pre[0].dw[0] = GIF_SET_TAG(6, 0, 0, 0, GIF_FLG_PACKED, 1);
    pre[0].dw[1] = GIF_REG_AD;
    pre[1].dw[0] = 0;
    pre[1].dw[1] = GS_REG_TEXFLUSH;
    pre[2].dw[0] = GS_SET_TEX0(tex >> 6, 1, GS_PSM_32, 6, 6, 1, 0, 0, 0, 0, 0, 0);
    pre[2].dw[1] = GS_REG_TEX0;
    pre[3].dw[0] = GS_SET_TEX1(0, 0, 0, 0, 0, 0, 0);
    pre[3].dw[1] = GS_REG_TEX1;
    if (s_mar_foto) {
        /* RV32: a foto: os índices de 8 bits com a paleta (CLD = 1: o GS carrega a paleta) e o filtro bilinear; quem
         * desenha põe o TEX1 sem filtro de volta depois (o s_volta_tex1 na VU1, o EmitirMar no EE) */
        pre[2].dw[0] = GS_SET_TEX0(s_mar_foto_tex >> 6, s_mar_foto_tbw, GS_PSM_8, s_mar_foto_tw, s_mar_foto_tw, 1, 0, s_mar_foto_clut >> 6, 0, 0, 0, 1);
        pre[3].dw[0] = GS_SET_TEX1(0, 0, 1, 1, 0, 0, 0);
    }
    pre[4].dw[0] = GS_SET_CLAMP(0, 0, 0, 0, 0, 0);
    pre[4].dw[1] = GS_REG_CLAMP;
    pre[5].dw[0] = GS_SET_ALPHA(0, 1, 0, 1, 0);
    pre[5].dw[1] = GS_REG_ALPHA;
    /* grava o Z: a neblina por camadas (efeitos.c) mede a distância pelo Z, e sem ele o mar sobre o céu ficava na
     * distância do fundo e sumia na neblina (o que está embaixo d'água já foi desenhado e aparece pela transparência) */
    pre[6].dw[0] = GS_SET_ZBUF(z->address >> 11, z->zsm, 0);
    pre[6].dw[1] = GS_REG_ZBUF;
}

/* os pedaços do mar que cruzam a borda da tela (pelo recorte do EE, na saída com textura) */
static qword_t *EmitirMar(qword_t *q, int tex, int ini, int n, const zbuffer_t *z, const qword_t *volta)
{
    PrefixoMar(q, z, tex);
    q += MAR_PRE_QW;
    prim_t prim = { .type = PRIM_TRIANGLE, .shading = PRIM_SHADE_GOURAUD, .mapping = DRAW_ENABLE, .fogging = DRAW_DISABLE,
                    .blending = DRAW_ENABLE, .antialiasing = DRAW_DISABLE, .mapping_type = PRIM_MAP_ST, .colorfix = PRIM_UNFIXED };
    color_t cor = { .r = 0x80, .g = 0x80, .b = 0x80, .a = 0x80, .q = 1.0f };
    u64 *dw = (u64 *)draw_prim_start(q, 0, &prim, &cor);
    for (int i = ini; i < ini + n; i++) {
        *dw++ = s_crgba[i].rgbaq;
        *dw++ = s_cstq[i].uv;
        *dw++ = s_cxyz[i].xyz;
    }
    if ((u32)dw % 16) *dw++ = 0;
    q = draw_prim_end((qword_t *)dw, 3, DRAW_STQ_REGLIST);
    q[0] = volta[0];
    q[1] = volta[1];
    q += 2;
    if (s_mar_foto) { /* RV32: o TEX1 sem filtro de volta (o resto do quadro segue como sempre) */
        q[0].dw[0] = GIF_SET_TAG(1, 1, 0, 0, GIF_FLG_PACKED, 1);
        q[0].dw[1] = GIF_REG_AD;
        q[1].dw[0] = GS_SET_TEX1(0, 0, 0, 0, 0, 0, 0);
        q[1].dw[1] = GS_REG_TEX1;
        q += 2;
    }
    return q;
}
#endif

int Mundo_AguaFoto(void)
{
#ifndef PS2_DESENHO_PS2GL
    return s_mar_foto;
#else
    return 0;
#endif
}

#ifndef PS2_DESENHO_PS2GL
/* RV32 (08/12/2026), AGUAFOTOTEST: a água com a foto (ps2.agua_foto), com uma textura de teste de 64 x 64 em 8 bits (16
 * quadrados de 16 texels, um de cada cor) no lugar da do modelo. O modelo que não existe é recusado (sem água); com a
 * textura a malha monta no modo da foto; o S/T de todos os vértices fica entre 0 e 3 repetições (o azulejo de 4 m com as
 * placas de 1,25 m); em 120 passos da lógica com a correnteza de 0,6 m/s a imagem anda 0,3 de repetição; e um retângulo
 * de 128 x 64 pixels pelo EmitirMar (o prefixo da foto: os índices de 8 bits com a paleta) sai na tela com as cores dos
 * 16 quadrados, duas vezes lado a lado (a repetição), lido pelo Tela_Ler. A água do jogo volta no fim. */
int Mundo_TesteAguaFoto(Mundo *m, framebuffer_t *frame, zbuffer_t *z, char *msg, int max)
{
    enum { LADO = 64, QUADRO = 16, NV = MAR_QUADS * MAR_QUADS * 6 };
    static unsigned char tex[LADO * LADO] __attribute__((aligned(64)));
    static unsigned int clut[256] __attribute__((aligned(64)));
    static int cores[16][3];
    for (int y = 0; y < LADO; y++)
        for (int x = 0; x < LADO; x++) tex[y * LADO + x] = (unsigned char)((y / QUADRO) * 4 + x / QUADRO);
    for (int i = 0; i < 256; i++) {
        /* a cor do índice i (só os 16 primeiros aparecem), na ordem CSM1 do GS: os bits 3 e 4 do índice trocados */
        int r = 40 + 60 * (i & 3), g = 40 + 60 * ((i >> 2) & 3), b = 200 - 10 * (i & 15);
        clut[(i & ~0x18) | ((i & 0x08) << 1) | ((i & 0x10) >> 1)] = (u32)r | ((u32)g << 8) | ((u32)b << 16) | 0x80000000u;
        if (i < 16) {
            cores[i][0] = r;
            cores[i][1] = g;
            cores[i][2] = b;
        }
    }
    const Ps2ModeloIa falso = { "aguafoto", 0, 0, 0, 0, LADO, tex, clut, 8 };
    Agua antes = s_agua, a;
    int passos_antes = s_mar_passos;
    Agua_Padrao(&a, -20.0f, -20.0f, 40.0f, 40.0f, 0.0f);
    a.mar = 1;
    a.azulejo = 4.0f;
    a.corr[0] = 0.6f;
    a.corr[1] = 0.0f;
    a.amplitude = 0.0f;
    a.cor[0] = a.cor[1] = a.cor[2] = 128.0f;
    /* o modelo que não existe: a água não monta */
    a.foto = g_ModelosCount + 1;
    Mundo_DefinirAgua(&a);
    int recusou = !s_mar_foto && !s_agua.ativa;
    /* com a textura de teste: monta no modo da foto */
    s_mar_foto_teste = &falso;
    a.foto = 1;
    Mundo_DefinirAgua(&a);
    s_mar_foto_teste = 0;
    if (!s_mar_foto || !s_marpos) {
        Mundo_DefinirAgua(antes.ativa ? &antes : 0);
        snprintf(msg, (size_t)max, "a agua com a foto nao montou (o modelo que nao existe: %s)", recusou ? "recusado" : "ACEITO");
        return 0;
    }
    /* dois quadros a 120 passos da lógica um do outro: o S/T dentro da faixa e o quanto a imagem andou */
    const float cam[3] = { 0.0f, 2.0f, 0.0f };
    float smin = 1.0e9f, smax = -1.0e9f, s0, s1;
    s_mar_passos = 600;
    MarQuadro(m, cam);
    s0 = s_marst[0][0];
    for (int v = 0; v < NV; v++)
        for (int e = 0; e < 2; e++) {
            if (s_marst[v][e] < smin) smin = s_marst[v][e];
            if (s_marst[v][e] > smax) smax = s_marst[v][e];
        }
    s_mar_passos = 720;
    MarQuadro(m, cam);
    s1 = s_marst[0][0];
    float andou = s0 - s1; /* a imagem vai com a correnteza: o S do vértice diminui */
    andou -= floorf(andou);
    int st_ok = smin >= 0.0f && smax < 3.0f, andou_ok = fabsf(andou - 0.3f) < 0.01f;
    /* o retângulo na tela: 1 texel por pixel (2 repetições de largura), a cor do vértice neutra */
    static qword_t pac[160] __attribute__((aligned(64)));
    static qword_t volta[2] __attribute__((aligned(16)));
    volta[0].dw[0] = GIF_SET_TAG(1, 1, 0, 0, GIF_FLG_PACKED, 1);
    volta[0].dw[1] = GIF_REG_AD;
    volta[1].dw[0] = GS_SET_ZBUF(z->address >> 11, z->zsm, z->mask);
    volta[1].dw[1] = GS_REG_ZBUF;
    const int ox = 2048 - (int)frame->width / 2, oy = 2048 - (int)frame->height / 2;
    const int cx[6] = { 300, 428, 300, 428, 428, 300 }, cy[6] = { 100, 100, 164, 100, 164, 164 };
    for (int i = 0; i < 6; i++) {
        s_cxyz[i].xyz = GS_SET_XYZ((u32)(ox + cx[i]) << 4, (u32)(oy + cy[i]) << 4, 0x8000u);
        s_crgba[i].rgbaq = GS_SET_RGBAQ(0x80, 0x80, 0x80, 0x80, 0x3F800000);
        s_cstq[i].s = (float)(cx[i] - 300) * (1.0f / (float)LADO);
        s_cstq[i].t = (float)(cy[i] - 100) * (1.0f / (float)LADO);
    }
    int lw = (int)frame->width, certos = 0, pior = 0;
    u32 *lido = (u32 *)memalign(64, (size_t)lw * 64 * 4);
    if (!lido) {
        Mundo_DefinirAgua(antes.ativa ? &antes : 0);
        s_mar_passos = passos_antes;
        snprintf(msg, (size_t)max, "sem memoria");
        return 0;
    }
    qword_t *q = draw_disable_tests(pac, 0, z);
    q = draw_clear(q, 0, (float)ox, (float)oy, frame->width, frame->height, 0, 0, 0);
    q = draw_enable_tests(q, 0, z);
    q = EmitirMar(q, s_mar_tex[0], 0, 6, z, volta);
    q = draw_finish(q);
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    dma_wait_fast();
    draw_wait_finish();
    Tela_Ler(frame, lido, 0, 100, lw, 64);
    /* o miolo de 8 x 8 pixels de cada quadrado (a borda mistura com o vizinho pelo filtro): a média contra a cor da paleta */
    for (int by = 0; by < 4; by++)
        for (int bx = 0; bx < 8; bx++) {
            int soma[3] = { 0, 0, 0 }, dif = 0;
            for (int y = 4; y < 12; y++)
                for (int x = 4; x < 12; x++) {
                    u32 v = lido[(by * QUADRO + y) * lw + 300 + bx * QUADRO + x];
                    soma[0] += (int)(v & 0xFF);
                    soma[1] += (int)((v >> 8) & 0xFF);
                    soma[2] += (int)((v >> 16) & 0xFF);
                }
            for (int e = 0; e < 3; e++) {
                int d = soma[e] / 64 - cores[by * 4 + (bx & 3)][e];
                d = d < 0 ? -d : d;
                if (d > dif) dif = d;
            }
            if (dif > pior) pior = dif;
            if (dif <= 20) certos++;
        }
    free(lido);
    Mundo_DefinirAgua(antes.ativa ? &antes : 0);
    s_mar_passos = passos_antes;
    snprintf(msg, (size_t)max, "o modelo que nao existe %s; a malha da foto com o S/T entre %.2f e %.2f repeticoes (o teto 3); em 120 passos a imagem andou %.3f de repeticao (esperado 0.300); na tela %d de 32 quadrados com a cor da textura (a maior diferenca %d de 255)",
             recusou ? "recusado" : "ACEITO", (double)smin, (double)smax, (double)andou, certos, pior);
    return recusou && st_ok && andou_ok && certos == 32;
}
#endif

void Mundo_MarJogar(float x, float z, int forca)
{
#ifndef PS2_DESENHO_PS2GL
    if (s_agua.ativa && s_agua.mar && !s_agua.foto) Mar_Jogar(&s_mar, x, z, forca); /* (RV32: a água com a foto não tem anéis) */
#else
    (void)x, (void)z, (void)forca;
#endif
}

void Mundo_DefinirAgua(const Agua *a)
{
#ifndef PS2_DESENHO_PS2GL
    MarMontarMalha(a);
    if (a && a->ativa && a->foto && !s_mar_foto) a = 0; /* RV32: a foto não subiu (o modelo sem a textura de 8 bits de até 128): sem água */
#endif
    free(s_apos);
    free(s_acor);
    s_apos = s_acor = 0;
    s_amax = 0;
    if (!a || !a->ativa) {
        s_agua.ativa = 0;
        return;
    }
    s_agua = *a;
    AguaCalcularOculta(&s_agua, &s_aoculta); /* o que fica embaixo do chão (DT-202) */
    /* um bloco por vez (o desenho vai bloco a bloco, AGUA_BLOCO): o mar de 200 m do Farol pedia 786 KB de uma vez */
    s_amax = (s_agua.colunas < AGUA_BLOCO ? s_agua.colunas : AGUA_BLOCO) * (s_agua.fileiras < AGUA_BLOCO ? s_agua.fileiras : AGUA_BLOCO) * 6;
    s_apos = (VECTOR *)memalign(64, (size_t)s_amax * sizeof(VECTOR));
    s_acor = (VECTOR *)memalign(64, (size_t)s_amax * sizeof(VECTOR));
    if (!s_apos || !s_acor) {
        free(s_apos);
        free(s_acor);
        s_apos = s_acor = 0;
        s_amax = 0;
    }
}

int Mundo_UltimoTamanho(const Mundo *m) { return m->ultimo; }
void Mundo_TamanhoPacote(int qwords) { s_pacote_qw = qwords; }

int Mundo_PacoteMinimoPersonagens(const Mundo *m, int copias, int *tipos, int *verts)
{
    /* o jogador uma vez e cada tipo de ator do projeto 'copias' vezes, todos inteiros pelo recorte do EE com textura */
    int v = m->n_j, n = 0;
    for (int t = 0; t < g_AtoresIaCount && t < ATORES_MAX; t++)
        if (Ator_Valido(t) && g_AtoresIa[t].p) {
            v += copias * g_AtoresIa[t].p->verts;
            n++;
        }
    *tipos = n;
    *verts = v;
    return MUNDO_QWORDS_FIXO + PACOTE_CABECALHOS_TODOS + v * 2 * 2;
}

void Mundo_Aspecto(Mundo *m, float aspecto)
{
    /* os mesmos números do Mundo_Iniciar; só a proporção muda (o 16:9 aperta a escala horizontal) */
    create_view_screen(m->view_screen, aspecto, -3.0f, 3.0f, -3.0f, 3.0f, 1.0f, 2000.0f);
    Camera_LutaEscala(fabsf(m->view_screen[0]) * 2048.0f, fabsf(m->view_screen[5]) * 2048.0f); /* a câmera da luta (item 55, E2) */
}

int Mundo_Octree(int *nos, int *caixas)
{
    *nos = s_oct.n_nos;
    *caixas = s_oct.n_caixas;
    return s_oct.pronta;
}

void Mundo_Lods(int *objs, int *quadro)
{
    for (int l = 0; l < LOD_NIVEIS; l++) {
        objs[l] = s_lod_objs[l];
        quadro[l] = s_lod_quadro[l];
    }
}

int Mundo_Faixas(int *soltos, int *faixa)
{
#ifdef PS2_DESENHO_VU1
    *soltos = s_fx_soltos + s_tf_soltos;
    *faixa = s_fx_total + s_tf_total;
    return s_fx_ok;
#else
    *soltos = *faixa = 0;
    return 1;
#endif
}

void Mundo_Texto(Mundo *m, int i, int x, int y, const char *texto, int r, int g, int b)
{
    if (i < 0 || i >= MUNDO_TEXTOS) return;
    MundoTexto *t = &m->textos[i];
    t->x = x;
    t->y = y;
    t->r = r;
    t->g = g;
    t->b = b;
    t->largura = t->centro = 0; /* PM6: a linha simples; o ps2.texto com largura liga o bloco depois */
    int n = 0;
    if (texto) {
        while (texto[n] && n < MUNDO_TEXTO_MAX - 1) {
            t->texto[n] = texto[n];
            n++;
        }
    }
    t->texto[n] = 0;
}

/* TJ5c: a matriz do mundo para a tela do quadro (guardada no Mundo_Desenhar) e as linhas de depuração (mais abaixo) */
static MATRIX s_vista_tela __attribute__((unused)); /* (o ps2gl não usa) */
static qword_t *EmitirLinhas(qword_t *q, const float *vs, zbuffer_t *z) __attribute__((unused)); /* (o ps2gl não usa) */

#ifdef PS2_DESENHO_PS2GL
int Mundo_Desenhar(Mundo *m, packet_t *p, framebuffer_t *frame, zbuffer_t *z)
{
    (void)p;
    (void)frame;
    (void)z;
    static int inicio[MODELOS_MAX], verts[MODELOS_MAX], modelo[MODELOS_MAX];
    for (int k = 0; k < s_n_ped; k++) {
        inicio[k] = s_ped[k].inicio;
        verts[k] = s_ped[k].verts;
        modelo[k] = s_ped[k].modelo;
    }
    int n_setores = 0;
    Terreno_Setores(&n_setores);
    m->terr_vu1 = n_setores; /* o ps2gl desenha o terreno inteiro pela VU1 (e recorta sozinho) */
    m->terr_ee = m->terr_fora = 0;
    LuzQuadro(m, 1);
    /* os atores animados (item 49f): o skin no EE de todos, um atrás do outro; DT-310: com o S/T e a textura do tipo */
    static VECTOR apos[MUNDO_ATORES_GL] __attribute__((aligned(16))), acor[MUNDO_ATORES_GL] __attribute__((aligned(16)));
    static VECTOR ast[MUNDO_ATORES_GL] __attribute__((aligned(16)));
    static int aseg[ENT_MAX][4];
    int an = 0, a_qtd = 0;
    s_atores_vu = s_atores_ee = 0;
    IkQuadro();
    for (int k = 0; k < ENT_MAX; k++) {
        const Entidade *en = Ent_Pegar(k);
        if (!en || en->ator < 0 || en->ator >= ATORES_MAX || !s_atipo[en->ator].pronto || en->longe) continue; /* (P28: longe, parado) */
        int t = en->ator;
        const PersIa *pa = g_AtoresIa[t].p;
        if (an + pa->verts > MUNDO_ATORES_GL) break;
        if (en->clipe_fixo >= 0) Ator_Ossos(t, en->clipe_fixo, en->quadro_fixo, s_aossos); /* o lutador: o quadro exato (item 55, E4) */
        else Ator_OssosEstado(t, en->estado, en->quadros, en->estado_antes, en->quadros_antes, s_aossos); /* a troca suave (item 52d) */
        Boca_AplicarAtor(k, t, s_aossos); /* o lip-sync (item 52b): a mandíbula de quem fala */
        RagdollAtor(k, t, Ent_Pegar(k));  /* F61 */
        IkAtor(en, t);
        Ator_SkinEE(t, (const float(*)[12])s_aossos, en->yaw, en->pos, apos + an, 0, 0);
        memcpy(acor + an, s_atipo[t].cor, (size_t)pa->verts * sizeof(VECTOR));
        memcpy(ast + an, s_atipo[t].st, (size_t)pa->verts * sizeof(VECTOR));
        aseg[a_qtd][0] = an;
        aseg[a_qtd][1] = pa->verts;
        aseg[a_qtd][2] = t;
        aseg[a_qtd][3] = en->paleta;
        a_qtd++;
        an += pa->verts;
        s_atores_ee++;
    }
    m->tri_vu1 = Mundo_DesenharGl(m, s_mpos, s_mcor_luz, s_jcor_luz, s_mst, inicio, verts, modelo, s_n_ped, apos, acor, ast,
                                  (const int(*)[4])aseg, a_qtd);
    m->tri_ee = 0;
    m->ultimo = 0;
    return m->tri_vu1;
}
#else
/* A caixa inteira fora da tela? Os 8 cantos atrás da câmera ou do mesmo lado de fora de uma borda (x ou y). */
static int Fora(MATRIX m, const float *mn, const float *mx)
{
    /* as 8 pontas pela VU0 em bloco (simd.c, item 30: ~19% menos ciclos que ponta a ponta, as mesmas respostas) */
    return Simd_CaixaFora(m, mn, mx);
}
/* A caixa (no espaço do objeto) inteira dentro da tela? Os 8 cantos pela matriz local -> tela, com o mesmo limite do
 * recorte. Só o que está inteiro dentro vai para a VU1 (que não recorta); a pausa também usa (o item cabe na tela). */
static int Dentro(MATRIX m, const float *mn, const float *mx)
{
    return Simd_CaixaDentro(m, mn, mx, RECORTE_LIMITE);
}

/* A caixa inteira além do fim da neblina (o w dos 8 cantos maior que o do fim)? Lá a neblina cobre tudo com a cor dela,
 * então o que está inteiro além não precisa ser desenhado nem recortado pelo EE (o terreno de outra sala atrás da
 * parede custava ~15 ms do EE). w_fim = 0: sem neblina, nada é cortado. */
static float s_w_fim;
static int AlemDaNeblina(MATRIX m, const float *mn, const float *mx)
{
    if (!(s_w_fim > 0.0f)) return 0;
    for (int c = 0; c < 8; c++) {
        VECTOR v = { (c & 1) ? mx[0] : mn[0], (c & 2) ? mx[1] : mn[1], (c & 4) ? mx[2] : mn[2], 1.0f }, h;
        vector_apply(h, v, m);
        if (!(h[3] > s_w_fim * 1.001f)) return 0;
    }
    return 1;
}

#ifdef PS2_DESENHO_VU1
/* Os pedaços do setor do terreno que cruza a borda (DT-202): um setor de 8 x 8 células perto da câmera ia inteiro para o
 * recorte do EE (384 vértices; ~4 ms por quadro na ilha do Farol). Agora ele vira pedaços de 4 x 4 e de 2 x 2 células: o
 * inteiro na tela vai para a VU1 (as fileiras dele, em seguida no setor), o de fora não vai e só o pedaço pequeno que cruza
 * mesmo passa pelo recorte do EE. As fileiras da VU1 ficam em s_tvu_ini/s_tvu_n (desenhadas com os setores inteiros). */
#define TERR_PEDACOS_VU1 2048
static int s_tvu_ini[TERR_PEDACOS_VU1], s_tvu_n[TERR_PEDACOS_VU1], s_n_tvu;

static void TerrPedacoCaixa(const VECTOR *pos, const TerrSetor *st, int c0, int r0, int lado, float *mn, float *mx)
{
    for (int e = 0; e < 3; e++) {
        mn[e] = 1e30f;
        mx[e] = -1e30f;
    }
    for (int r = r0; r < r0 + lado && r < st->altura; r++)
        for (int c = c0; c < c0 + lado && c < st->largura; c++)
            for (int v = 0; v < 6; v++) {
                const float *p = pos[st->inicio + (r * st->largura + c) * 6 + v];
                for (int e = 0; e < 3; e++) {
                    if (p[e] < mn[e]) mn[e] = p[e];
                    if (p[e] > mx[e]) mx[e] = p[e];
                }
            }
}

static void TerrSetorPedacos(Mundo *m, const TerrSetor *st, MATRIX ls, Saida *sem)
{
    int pilha[16][3], n = 0;
    for (int k = 3; k >= 0; k--) {
        pilha[n][0] = (k & 1) * (TERR_SETOR / 2);
        pilha[n][1] = (k >> 1) * (TERR_SETOR / 2);
        pilha[n++][2] = TERR_SETOR / 2;
    }
    while (n > 0) {
        n--;
        int c0 = pilha[n][0], r0 = pilha[n][1], lado = pilha[n][2];
        if (c0 >= st->largura || r0 >= st->altura) continue;
        float mn[3], mx[3];
        TerrPedacoCaixa(m->tpos, st, c0, r0, lado, mn, mx);
        if (Fora(ls, mn, mx) || AlemDaNeblina(ls, mn, mx)) continue;
        int cols = st->largura - c0 < lado ? st->largura - c0 : lado;
        int dentro = Dentro(ls, mn, mx);
        if (!dentro && lado > 2 && n + 4 <= 16) {
            for (int k = 3; k >= 0; k--) {
                pilha[n][0] = c0 + (k & 1) * (lado / 2);
                pilha[n][1] = r0 + (k >> 1) * (lado / 2);
                pilha[n++][2] = lado / 2;
            }
            continue;
        }
        for (int r = r0; r < r0 + lado && r < st->altura; r++) {
            int ini = st->inicio + (r * st->largura + c0) * 6;
            if (dentro && s_n_tvu < TERR_PEDACOS_VU1) {
                s_tvu_ini[s_n_tvu] = ini;
                s_tvu_n[s_n_tvu++] = cols * 6;
            } else
                Recorte_Triangulos(m->tpos + ini, m->tcor + ini, 0, cols * 6, ls, sem);
        }
    }
}
#endif

int Mundo_TesteTerrPedacos(char *msg, int max)
{
    /* as fileiras dos pedaços de 4 x 4 e de 2 x 2 células de cada setor (as do desenho, DT-202) cobrem cada vértice do setor
     * uma vez só, sem passar dele */
    int n_setores = 0;
    const TerrSetor *setores = Terreno_Setores(&n_setores);
    if (n_setores == 0) {
        snprintf(msg, (size_t)max, "sem terreno");
        return -1;
    }
    static unsigned char marca[TERR_MAX_VERTS];
    int erros = 0, verts = 0;
    for (int lado = TERR_SETOR / 2; lado >= 2; lado /= 2) {
        memset(marca, 0, sizeof marca);
        for (int s = 0; s < n_setores; s++) {
            const TerrSetor *st = &setores[s];
            for (int r0 = 0; r0 < st->altura; r0 += lado)
                for (int c0 = 0; c0 < st->largura; c0 += lado) {
                    int cols = st->largura - c0 < lado ? st->largura - c0 : lado;
                    for (int r = r0; r < r0 + lado && r < st->altura; r++) {
                        int ini = st->inicio + (r * st->largura + c0) * 6;
                        for (int v = ini; v < ini + cols * 6; v++) {
                            if (v < st->inicio || v >= st->inicio + st->verts) erros++;
                            else marca[v]++;
                        }
                    }
                }
            for (int v = st->inicio; v < st->inicio + st->verts; v++) erros += marca[v] != 1;
            if (lado == 2) verts += st->verts;
        }
    }
    snprintf(msg, (size_t)max, "%d setores, %d vertices: as fileiras dos pedacos de 4 x 4 e de 2 x 2 celulas com %d erro(s) (cada vertice uma vez)",
             n_setores, verts, erros);
    return erros == 0 && verts > 0;
}

int Mundo_TesteCorteNeblina(Mundo *m, char *msg, int max)
{
    /* a câmera na origem, a neblina de 10 a 30 m (a conta do Efeitos_NeblinaFimW, sem mexer na neblina do jogo) */
    MATRIX wv, ls;
    VECTOR zero = { 0, 0, 0, 1 };
    create_world_view(wv, zero, zero);
    MATRIX id; /* a local -> mundo é a identidade: as caixas já estão no mundo */
    matrix_unit(id);
    create_local_screen(ls, id, wv, m->view_screen);
    const float *vs = (const float *)m->view_screen;
    float sinal = (-50.0f * vs[11] + vs[15]) > 0.0f ? -1.0f : 1.0f; /* para que lado a câmera olha (o w positivo) */
    float guarda = s_w_fim;
    s_w_fim = sinal * 30.0f * vs[11] + vs[15];
    if (s_w_fim < 0.0f) s_w_fim = -s_w_fim;
    /* as caixas no eixo da câmera: de 45 a 55 m (cortada), de 20 a 25 (fica), de 25 a 35 (cruza o fim: fica) e uma
     * longe e de lado (de 40 a 50 m, 15 m ao lado: cortada) */
    float a0[3] = { -1, -1, sinal * 45 }, a1[3] = { 1, 1, sinal * 55 }, b0[3] = { -1, -1, sinal * 20 }, b1[3] = { 1, 1, sinal * 25 };
    float c0[3] = { -1, -1, sinal * 25 }, c1[3] = { 1, 1, sinal * 35 }, d0[3] = { 14, -1, sinal * 40 }, d1[3] = { 16, 1, sinal * 50 };
    int a = AlemDaNeblina(ls, a0, a1), b = AlemDaNeblina(ls, b0, b1), c = AlemDaNeblina(ls, c0, c1), d = AlemDaNeblina(ls, d0, d1);
    s_w_fim = 0.0f; /* sem neblina: nada é cortado */
    int sem = AlemDaNeblina(ls, a0, a1);
    s_w_fim = guarda;
    snprintf(msg, (size_t)max, "neblina ate 30 m: a caixa a 45-55 m %s, a 20-25 m %s, a que cruza o fim %s, a de lado a 40-50 m %s; sem neblina %s",
             a ? "cortada" : "DESENHADA", b ? "CORTADA" : "desenhada", c ? "CORTADA" : "desenhada", d ? "cortada" : "DESENHADA", sem ? "CORTA" : "nada cortado");
    return a && !b && !c && d && !sem;
}

/* F51: a projeção da metade (1 em cima, 2 embaixo): a mesma escala, o centro deslocado um quarto da altura (y + off * w
 * na saída: a coluna Y recebe off vezes a coluna W) */
static void DivididaVista(Mundo *m, const MATRIX inteira, const framebuffer_t *frame, int metade)
{
    float off = (metade == 1 ? 1.0f : -1.0f) * (float)(frame->height / 4) / 2048.0f;
    memcpy(m->view_screen, inteira, sizeof(MATRIX));
    for (int i = 0; i < 4; i++) m->view_screen[i * 4 + 1] += off * inteira[i * 4 + 3];
}

/* F51: a 2ª câmera (a posição e o alvo do ps2.tela_dividida) no giro da engine (o pitch e o yaw) */
static void DivididaCamera(float *pos, float *rot)
{
    for (int e = 0; e < 3; e++) pos[e] = s_div_pos[e];
    rot[2] = 0.0f;
    Camera_Olhar(s_div_pos, s_div_alvo, &rot[0], &rot[1]);
}

/* F51: o SCISSOR da metade (inclusivo: 0..h/2-3 em cima, h/2+2..h-1 embaixo, o vão de 4 linhas no meio) ou o da tela
 * toda (metade 0) */
static qword_t *DivididaScissor(qword_t *q, const framebuffer_t *frame, int metade)
{
    int w = (int)frame->width, h = (int)frame->height;
    int y0 = metade == 2 ? h / 2 + 2 : 0, y1 = metade == 1 ? h / 2 - 3 : h - 1;
    PACK_GIFTAG(q, GIF_SET_TAG(1, 0, 0, 0, GIF_FLG_PACKED, 1), GIF_REG_AD);
    q++;
    PACK_GIFTAG(q, GS_SET_SCISSOR(0, w - 1, y0, y1), GS_REG_SCISSOR_1);
    q++;
    return q;
}

int Mundo_Desenhar(Mundo *m, packet_t *p, framebuffer_t *frame, zbuffer_t *z)
{
    if (m->pausa == PAUSA_ABERTA && Efeitos_TemPausa()) return DesenharPausa(m, p, frame, z);
    /* o que o pacote do quadro tem para os vértices (DT-143): as duas saídas (e as duas metades) gastam do mesmo orçamento */
    int orc = OrcamentoPacote();
    qword_t *tag = p->data, *q = tag + 1;
    /* F51: a tela dividida: o 3D duas vezes no mesmo quadro (a metade de cima com a câmera do jogo, a de baixo com a 2ª),
     * cada uma com o SCISSOR e o centro da projeção dela; o HUD e os efeitos de tela uma vez, depois */
    int metades = s_div ? 2 : 1, tri_ee = 0;
    MATRIX vs_inteira __attribute__((aligned(16)));
    memcpy(vs_inteira, m->view_screen, sizeof(MATRIX));
    m->metades = 0;
#ifdef PS2_DESENHO_VU1
    qword_t *parte2_ult = q;
#endif
    for (int metade = metades > 1 ? 1 : 0;; metade++) {
    if (metade > 0) DivididaVista(m, vs_inteira, frame, metade);
    VECTOR cam_pos = { 0, 0, 0, 1 }, cam_rot = { 0, 0, 0, 1 };
    int tv = metade == 0 && TvCamera(m, vs_inteira, frame, cam_pos, cam_rot); /* F63: a câmera de TV do replay */
    s_w_fim = Efeitos_NeblinaFimW(m->view_screen);
    m->neblina_cortados = 0;
    MATRIX local_world, world_view, local_screen, jogador_screen;
    VECTOR zero = { 0, 0, 0, 1 };
    /* a câmera segue o jogador: atrás dele (pelo yaw), um pouco de cima */
    /* a câmera (camera.c, item 26c): sem zona, a de sempre (atrás do jogador, pelo yaw); nas zonas, a fixa ou a do trilho */
    if (metade == 2) DivididaCamera(cam_pos, cam_rot); /* F51: a 2ª câmera (ps2.tela_dividida) */
    else if (!tv) Mundo_CameraQuadro(m, cam_pos, cam_rot, 1); /* a do jogo, o braço, acima do chão, a cinemática e o tremor (item 52d) */
    create_world_view(world_view, cam_pos, cam_rot);
    memcpy(m->vista, world_view, sizeof(MATRIX));
    /* tudo passa pelo recorte (recorte.c): os triângulos que cruzam a borda do espaço do GS ou o plano próximo são
     * cortados, e não descartados nem esticados */
    Saida sem = { s_sxyz, s_srgba, 0, 0, MUNDO_SAIDA_SEM, 0, &orc }, com = { s_cxyz, s_crgba, s_cstq, 0, MUNDO_SAIDA_COM, 0, &orc };
    /* o chão e o cubo, parados no mundo; os objetos da IA também (a posição já está nos vértices) */
    create_local_world(local_world, zero, zero);
    create_local_screen(local_screen, local_world, world_view, m->view_screen);
    memcpy(s_vista_tela, local_screen, sizeof(MATRIX)); /* TJ5c */
    VECTOR pe = { m->jog.x, m->jog.y, m->jog.z, 1 };
    create_local_world(local_world, pe, zero);
    create_local_screen(jogador_screen, local_world, world_view, m->view_screen);
    Doutor_Matriz("local_screen", (const float *)local_screen);
    Doutor_Matriz("jogador_screen", (const float *)jogador_screen);
    m->tri_vu1 = 0;
    m->xadrez = 0;
#ifdef PS2_DESENHO_VU1
    /* com a VU1: cada pedaço inteiro dentro da tela vai para ela; o resto, para o recorte do EE */
    int vu_chao[MUNDO_LADO], vu_cubo = 0, vu_jog, vu_ped[MODELOS_MAX];
    /* (DT-223) com os objetos posicionados (m->n = 0) o chão de xadrez e o cubo do mundo de teste não vão, nem as fileiras
     * (o desenho sem a VU1 já não mandava: ele desenha os m->n vértices) */
    /* (HE17) no fundo pré-renderizado o cenário é a imagem: o chão de xadrez e o cubo de teste também não vão */
    int com_teste = m->n >= m->n_chao && m->n_chao > 0 && s_fundo_quadro < 0;
    int por_fileira = com_teste ? m->n_chao / MUNDO_LADO : 0;
    for (int r = 0; r < MUNDO_LADO; r++) {
        float mn[3] = { -(float)(MUNDO_LADO / 2), 0.0f, (float)(r - MUNDO_LADO / 2) }, mx[3] = { (float)(MUNDO_LADO / 2), 0.0f, (float)(r - MUNDO_LADO / 2 + 1) };
        vu_chao[r] = por_fileira > 0 && Dentro(local_screen, mn, mx);
        m->xadrez += vu_chao[r];
        if (por_fileira > 0 && !vu_chao[r] && Recorte_Triangulos(m->pos + r * por_fileira, m->cor + r * por_fileira, 0, por_fileira, local_screen, &sem) > 0)
            m->xadrez++;
    }
    if (m->n > m->n_chao && s_fundo_quadro < 0) {
        const float mn[3] = { -1.0f, 0.0f, -1.0f }, mx[3] = { 1.0f, 2.0f, 1.0f };
        vu_cubo = Dentro(local_screen, mn, mx);
        if (!vu_cubo) Recorte_Triangulos(m->pos + m->n_chao, m->cor + m->n_chao, 0, m->n - m->n_chao, local_screen, &sem);
    }
    /* o terreno, setor por setor: inteiro na tela vai para a VU1, fora da tela não vai, o resto para o recorte */
    static int vu_terr[TERR_MAX_SETORES];
    s_n_tvu = 0;
    int n_setores = 0;
    const TerrSetor *setores = Terreno_Setores(&n_setores);
    m->terr_vu1 = m->terr_ee = m->terr_fora = 0;
    for (int s = 0; s < n_setores; s++) {
        vu_terr[s] = 0;
        if (Fora(local_screen, setores[s].min, setores[s].max)) m->terr_fora++;
        else if (AlemDaNeblina(local_screen, setores[s].min, setores[s].max)) {
            m->terr_fora++;
            m->neblina_cortados++;
        }
        else if (Dentro(local_screen, setores[s].min, setores[s].max)) {
            vu_terr[s] = 1;
            m->terr_vu1++;
        } else {
            TerrSetorPedacos(m, &setores[s], local_screen, &sem); /* os pedaços: a VU1 e o EE só no que cruza */
            m->terr_ee++;
        }
    }
    /* o personagem importado com até 30 ossos: se a caixa de todos os quadros cabe inteira na tela, o skin vai pela VU1
     * (o EE não faz conta nenhuma por vértice); senão, o EE faz o skin e o recorte */
    int skin_vu = 0, jog_fora = 0, jog_recorte = 0;
    if (s_skin_vu && !m->jog_oculto) {
        float cmn[3], cmx[3];
        Personagem_Caixa(&m->pers, cmn, cmx);
        skin_vu = Dentro(jogador_screen, cmn, cmx);
#ifdef PS2_SKIN_BORDA_VU1
        /* o "skinNaBorda": "vu1" do projeto (DT-130): a caixa cruza a borda (na prática, a câmera colada no personagem, com
         * o braço encurtado pela parede) e o skin vai pela VU1 assim mesmo. O triângulo com um vértice fora do volume (atrás
         * da câmera, mais perto que o plano próximo ou fora da faixa do GS) some pelo ADC, a rede de segurança das entradas
         * do vu1.vsm; o resto aparece. Sem a opção, o EE faz o skin, a luz e o recorte exato (com 4.500 triângulos, ~35 ms) */
        /* DT-300: com o "vu1recorte", é cortado na VU1 (a entrada do skin com o recorte), no lugar do ADC, fora o morph e a
         * luz em faixas */
        if (!skin_vu && !Fora(jogador_screen, cmn, cmx)) {
            skin_vu = 1;
            jog_recorte = SKIN_BORDA_RECORTE; /* (DT-300: só com o "skinNaBorda": "vu1recorte") */
        }
        else if (!skin_vu) jog_fora = 1; /* a caixa de todos os quadros toda fora: nada a desenhar (nem o skin nem a luz no EE) */
#endif
        if (!skin_vu && !jog_fora) {
            Quadro_Esperar(); /* DT-303: o skin do EE reescreve o m->jpos, que a cadeia em voo pode ler por referência */
            u32 t_skin = cpu_ticks();
            Personagem_SkinEE(&m->pers, m->jpos, m->jmin, m->jmax);
            Fps_MedirDentro(MED_SKIN, MED_DESENHO, cpu_ticks() - t_skin);
        }
    }
    m->skin_vu = skin_vu;
    vu_jog = !m->jog_oculto && (skin_vu || Dentro(jogador_screen, m->jmin, m->jmax)); /* a caixa da pose deste quadro */
    if (jog_fora) vu_jog = 0; /* (a caixa da pose não foi refeita: o skin do EE ficou de fora) */
#else
    Recorte_Triangulos(m->pos, m->cor, 0, m->n, local_screen, &sem);
    m->xadrez = m->n >= m->n_chao && m->n_chao > 0 ? MUNDO_LADO : 0; /* o chão vai junto do cubo (DT-223) */
    {
        int n_setores = 0;
        const TerrSetor *setores = Terreno_Setores(&n_setores);
        m->terr_vu1 = m->terr_ee = m->terr_fora = 0;
        for (int s = 0; s < n_setores; s++) {
            if (Fora(local_screen, setores[s].min, setores[s].max)) m->terr_fora++;
            else if (AlemDaNeblina(local_screen, setores[s].min, setores[s].max)) {
                m->terr_fora++;
                m->neblina_cortados++;
            } else {
                Recorte_Triangulos(m->tpos + setores[s].inicio, m->tcor + setores[s].inicio, 0, setores[s].verts, local_screen, &sem);
                m->terr_ee++;
            }
        }
    }
#endif
    /* GP3: o capim e as pedrinhas dos setores perto (1 setor novo por quadro), na saída do terreno */
    if (Detalhe_Ligado()) {
        Detalhe_Passo(cam_pos[0], cam_pos[2]);
        Detalhe_Juntar(local_screen, cam_pos[0], cam_pos[2], &sem);
    }
    /* os modelos RenderWare (rw.c, item 21): na posição de cada um; inteiro na tela vai para a VU1, fora não vai, o resto
     * pelo recorte do EE (com a luz do quadro feita no EE) */
    /* a lista dos desenhos do quadro: um por modelo, ou um por cópia (o instancing, item 28a) */
#define RW_DESENHOS 256
    static MATRIX rw_screen[RW_DESENHOS];
    static int rw_qual[RW_DESENHOS];
    int n_rw = 0, rw_com = 0;
    /* as sombras planares (item 28c): as inteiras na tela (para a VU1) e as que vão pelo recorte do EE (no fim) */
    static MATRIX pl_ee[RW_DESENHOS];
    static int pl_ee_qual[RW_DESENHOS];
    int n_pl_ee = 0;
    /* N21: a sombra que a lanterna projeta: o modelo e o ator dentro do facho caem achatados, pela luz do peito, no plano
     * onde ele bateu (a parede ou o chão), pelo caminho da sombra planar (o recorte do EE e as 2 passadas). A regra 29:
     * só o que está no facho; o resto do mapa não muda de caminho */
    MATRIX lan_s;
    int lan_sombra = 0;
    {
        float lp[3], ln[3], lo[3];
        if (Lanterna_Ligada() && Lanterna_Bateu(lp, ln) >= 0.0f) {
            Lanterna_Origem(lo);
            Sombra_MatrizPonto(lan_s, lo, lp, ln, SOMBRA_ACIMA);
            lan_sombra = 1;
        }
    }
    s_lsombra_n = 0;
#ifdef PS2_DESENHO_VU1
    static MATRIX pl_screen[RW_DESENHOS];
    static int pl_qual[RW_DESENHOS];
    int n_pl = 0;
#endif
    for (int i = 0; i < RW_MAX_MODELOS; i++) {
        RwModelo *r = Rw_Modelo(i);
        if (!r) continue;
        for (int p = 0; p < r->partes; p++) r->parte[p].saida_n = 0;
        static MATRIX ee[RW_MAX_INST];
        int n_ee = 0, copias = r->n_inst > 0 ? r->n_inst : 1;
        for (int c = 0; c < copias; c++) {
        const float *ci = r->n_inst > 0 ? r->inst[c] : 0;
        VECTOR rp = { ci ? ci[0] : r->x, ci ? ci[1] : r->y, ci ? ci[2] : r->z, 1 };
        /* o giro: o sinal do create_local_world medido uma vez (a frente +z tem de ir para (sen yaw, 0, cos yaw)) */
        static float sinal_giro = 0.0f;
        if (sinal_giro == 0.0f) {
            MATRIX lw;
            VECTOR r = { 0, 0.5f, 0, 1 }, f = { 0, 0, 1, 1 }, o = { 0, 0, 0, 1 }, sai;
            create_local_world(lw, o, r);
            vector_apply(sai, f, lw);
            sinal_giro = sai[0] > 0.0f ? 1.0f : -1.0f;
        }
        VECTOR giro = { 0, (ci ? ci[3] : r->yaw) * sinal_giro, 0, 1 };
        MATRIX ms;
        if (r->sombra) {
            MATRIX mp;
            MatrizPlanar(mp, m, rp, giro, world_view);
            if (!Fora(mp, r->min, r->max)) {
#ifdef PS2_DESENHO_VU1
                if (Dentro(mp, r->min, r->max) && n_pl < RW_DESENHOS) {
                    memcpy(pl_screen[n_pl], mp, sizeof(MATRIX));
                    pl_qual[n_pl++] = i;
                } else
#endif
                if (n_pl_ee < RW_DESENHOS) {
                    memcpy(pl_ee[n_pl_ee], mp, sizeof(MATRIX));
                    pl_ee_qual[n_pl_ee++] = i;
                }
            }
        }
        if (lan_sombra && n_pl_ee < RW_DESENHOS) {
            float c[3], raio2 = 0.0f;
            for (int e = 0; e < 3; e++) {
                float h = 0.5f * (r->max[e] - r->min[e]);
                c[e] = rp[e] + 0.5f * (r->min[e] + r->max[e]);
                raio2 += h * h;
            }
            if (Lanterna_NoFacho(c, sqrtf(raio2))) {
                MATRIX lw, ls;
                create_local_world(lw, rp, giro);
                matrix_multiply(ls, lw, lan_s);
                create_local_screen(pl_ee[n_pl_ee], ls, world_view, m->view_screen);
                pl_ee_qual[n_pl_ee++] = i;
            }
        }
        create_local_world(local_world, rp, giro);
        create_local_screen(ms, local_world, world_view, m->view_screen);
        if (Fora(ms, r->min, r->max)) continue;
#ifdef PS2_DESENHO_VU1
        if (Dentro(ms, r->min, r->max) && n_rw < RW_DESENHOS) {
            memcpy(rw_screen[n_rw], ms, sizeof(MATRIX));
            rw_qual[n_rw++] = i;
            /* com textura, o filtro e a repetição das texturas vão no começo do quadro (o bloco "com textura" abaixo) */
            if (r->partes > 0 && Rw_Textura(r->parte[r->partes - 1].tex)) rw_com = 1;
            continue;
        }
#endif
        memcpy(ee[n_ee++], ms, sizeof(MATRIX));
        }
        if (n_ee > 0) {
            RwRecorteVarias(ee, n_ee, r, &sem, &com);
            rw_com = 1;
        }
    }
    (void)n_rw;
    (void)rw_qual;
    (void)rw_screen;
    /* a luz: o que o EE desenha leva as cores já iluminadas; o que vai para a VU1 leva as normais */
#ifdef PS2_DESENHO_VU1
    LuzQuadro(m, !vu_jog && !jog_fora); /* (os objetos: um a um, só os que o EE recorta, no LuzPedaco) */
    if (vu_jog && !skin_vu) JogadorNormais(m);
#else
    LuzQuadro(m, 1);
#endif
    static int nivel_ped[MODELOS_MAX];
    for (int l = 0; l < LOD_NIVEIS; l++) s_lod_quadro[l] = 0;
    for (int k = 0; k < s_n_ped; k++) {
        Pedaco *pd = &s_ped[k];
        int nv = nivel_ped[k] = pd->pronto ? 0 : NivelLod(m, pd, cam_pos); /* (os lotes prontos não têm LOD: item 8) */
        if (pd->verts > 0) s_lod_quadro[nv]++;
        /* a versão deste quadro: a original ou a reduzida */
        const VECTOR *vp = nv ? s_lpos + pd->lod_ini[nv] : s_mpos + pd->inicio, *vc = nv ? s_lcor_luz + pd->lod_ini[nv] : s_mcor_luz + pd->inicio,
                     *vs = nv ? s_lst + pd->lod_ini[nv] : s_mst + pd->inicio;
        if (pd->pronto) vc = s_mcor + pd->inicio; /* o objeto dos lotes prontos não se ilumina pela luz do jogo (item 8) */
        int n_v = nv ? pd->lod_n[nv] : pd->verts;
        if (pd->verts > 0 && AlemDaNeblina(local_screen, pd->min, pd->max)) {
            /* inteiro além da neblina: nem a VU1 nem o recorte (a saída fica vazia) */
#ifdef PS2_DESENHO_VU1
            vu_ped[k] = 0;
#endif
            pd->saida_ini = pd->com_textura ? com.n : 0;
            pd->saida_n = 0;
            m->neblina_cortados++;
            continue;
        }
#ifdef PS2_DESENHO_VU1
        vu_ped[k] = pd->verts > 0 && Dentro(local_screen, pd->min, pd->max);
#ifdef PS2_RECORTE_VU1
        /* a opção RECORTE=vu1 (item 24): o que cruza a borda (na prática, o plano próximo) é cortado na VU1 */
        if (!vu_ped[k] && pd->verts > 0 && !Fora(local_screen, pd->min, pd->max)) vu_ped[k] = 2;
#endif
        if (vu_ped[k]) {
            pd->saida_n = 0;
            continue;
        }
        /* DT-501: a caixa inteira fora da tela não vai para o recorte do EE (a luz e o corte de todos os vértices para nada;
         * na rua_sul do Ponto Morto eram 8 ms do quadro) */
        if (pd->verts > 0 && Fora(local_screen, pd->min, pd->max)) {
            pd->saida_ini = pd->com_textura ? com.n : 0;
            pd->saida_n = 0;
            continue;
        }
#endif
#ifdef PS2_DESENHO_VU1
        if (!pd->pronto) LuzPedaco(pd, nv); /* este pedaço vai para o recorte do EE: as cores dele na luz de agora (em fatias) */
#endif
        if (pd->com_textura) {
            pd->saida_ini = com.n;
            float rs_, rt_;
            int rola = RolaAgora(pd->modelo, &rs_, &rt_); /* ROLAUV: o mesmo deslocamento no recorte do EE */
            if (rola) Recorte_RolarUV(rs_, rt_);
            Recorte_Triangulos(vp, vc, vs, n_v, local_screen, &com);
            if (rola) Recorte_RolarUV(0.0f, 0.0f);
            pd->saida_n = com.n - pd->saida_ini;
        } else {
            Recorte_Triangulos(vp, vc, 0, n_v, local_screen, &sem);
        }
    }
    /* o jogador, nos pés dele (com a textura do personagem importado, na saída com textura) */
    s_jped.saida_n = 0;
#ifdef PS2_DESENHO_VU1
    if (!vu_jog && !m->jog_oculto && !jog_fora)
#else
    if (!m->jog_oculto)
#endif
    {
        if (s_jped.com_textura) {
            s_jped.saida_ini = com.n;
            Recorte_Triangulos(m->jpos, s_jcor_luz, m->jst, m->n_j, jogador_screen, &com);
            s_jped.saida_n = com.n - s_jped.saida_ini;
        } else Recorte_Triangulos(m->jpos, s_jcor_luz, 0, m->n_j, jogador_screen, &sem);
    }
    /* os atores animados (item 49f): a pose de cada um pelo estado da entidade; quem cabe inteiro na tela (com até 30
     * ossos) vai pela VU1 com a paleta dele; o resto, o skin no EE e o recorte (na posição do mundo) */
    s_n_aped = s_atores_vu = s_atores_ee = s_atores_pal = 0;
    u32 t_askin = cpu_ticks(); /* MJ10: os ossos, o IK e o skin dos atores (com o recorte dos que vão pelo EE) */
    IkQuadro();
    s_avisual_ee = 0;
#ifdef PS2_DESENHO_VU1
    s_n_avu = 0;
#endif
    for (int k = 0; k < ENT_MAX; k++) {
        const Entidade *en = Ent_Pegar(k);
        if (!en || en->ator < 0 || en->ator >= ATORES_MAX || !s_atipo[en->ator].pronto || en->longe) continue; /* (P28: longe, parado) */
        int t = en->ator;
        const PersIa *pa = g_AtoresIa[t].p;
        if (en->clipe_fixo >= 0) Ator_Ossos(t, en->clipe_fixo, en->quadro_fixo, s_aossos); /* o lutador: o quadro exato (item 55, E4) */
        else Ator_OssosEstado(t, en->estado, en->quadros, en->estado_antes, en->quadros_antes, s_aossos); /* a troca suave (item 52d) */
        Boca_AplicarAtor(k, t, s_aossos); /* o lip-sync (item 52b): a mandíbula de quem fala */
        RagdollAtor(k, t, Ent_Pegar(k));  /* F61: o corpo mole no lugar do clipe */
        VECTOR ep ={ en->pos[0], en->pos[1], en->pos[2], 1 };
        MATRIX aw, as;
        create_local_world(aw, ep, zero);
        create_local_screen(as, aw, world_view, m->view_screen);
        float cmn[3], cmx[3];
        Ator_Caixa(t, cmn, cmx);
        if (Fora(as, cmn, cmx)) continue;
        /* o outro jogador encostado na câmera (cruzando o plano perto, fora da banda de guarda do GS) não é desenhado: ele
         * taparia a tela, e o recorte dele pelo EE custava ~2,3 ms no percurso do Farol (DT-164, 20/10) */
        if (en->tipo == ENT_REMOTO && !Dentro(as, cmn, cmx)) continue;
        IkAtor(en, t); /* (DT-164: só quem aparece na tela paga o IK) */
        if (lan_sombra && !s_lsombra_n) { /* N21: o 1º ator no facho da lanterna ganha a sombra na parede */
            float c[3], raio2 = 0.0f;
            for (int e = 0; e < 3; e++) {
                float h = 0.5f * (cmx[e] - cmn[e]);
                c[e] = en->pos[e] + 0.5f * (cmn[e] + cmx[e]);
                raio2 += h * h;
            }
            if (Lanterna_NoFacho(c, sqrtf(raio2)) && (s_lsombra || (s_lsombra = Vetores(0, s_amaior)))) {
                Ator_SkinEE(t, (const float(*)[12])s_aossos, en->yaw, en->pos, s_lsombra, 0, 0);
                s_lsombra_n = pa->verts;
                s_lsombra_cor = s_atipo[t].cor;
            }
        }
#ifdef PS2_DESENHO_VU1
        if (pa->ossos <= VU1_OSSOS && (SKIN_BORDA_VU1 || Dentro(as, cmn, cmx))) { /* (o "skinNaBorda", DT-130: como o jogador) */
            int n_pal = Ator_Paleta(t, (const float(*)[12])s_aossos, en->yaw, s_apal[s_n_avu]);
            if (n_pal > 0) {
                s_arec[s_n_avu] = SKIN_BORDA_RECORTE && !Dentro(as, cmn, cmx); /* DT-300: cruza a borda: o skin com o recorte */
                memcpy(s_ascreen[s_n_avu], as, sizeof(MATRIX));
                s_aqual[s_n_avu] = t;
                s_an_pal[s_n_avu] = n_pal;
                s_apalk[s_n_avu] = en->paleta;
                const float peito[3] = { en->pos[0], en->pos[1] + 0.9f, en->pos[2] };
                LuzAssada_SondaCor(peito, s_asonda[s_n_avu]);
                if (en->paleta > 0 && en->paleta < s_atipo[t].pal_n) s_atores_pal++;
                s_n_avu++;
                s_atores_vu++;
                continue;
            }
        }
#endif
        if (!s_askin) continue;
        Ator_SkinEE(t, (const float(*)[12])s_aossos, en->yaw, en->pos, s_askin, 0, 0);
        s_atores_ee++;
        /* (DT-225) o visual de anime também pelo recorte do EE: a luz em faixas (a mesma conta da VU1: as normais pelo skin,
         * a luz arredondada para as faixas) e o contorno (o casco pelo skin, sem as faces da frente) */
        const AtorTipo *at = &s_atipo[t];
        const VECTOR *acor = at->cor;
        int visual = (at->cel && at->nrm) || (at->contorno > 0.0f && at->casco);
        if (visual && !s_anrm_ee) {
            s_anrm_ee = Vetores(0, s_amaior);
            s_acor_ee = Vetores(0, s_amaior);
            s_acasco_ee = Vetores(0, s_amaior);
            if (!s_anrm_ee || !s_acor_ee || !s_acasco_ee) {
                free(s_anrm_ee);
                free(s_acor_ee);
                free(s_acasco_ee);
                s_anrm_ee = s_acor_ee = s_acasco_ee = 0;
                visual = 0; /* sem memória: o ator sai como antes, sem o visual */
            }
        }
        if (visual && s_anrm_ee) s_avisual_ee++;
#ifdef PS2_DESENHO_VU1
        if (visual && s_anrm_ee && at->cel && at->nrm) {
            Ator_SkinNormaisEE(t, (const float(*)[12])s_aossos, en->yaw, at->nrm, s_anrm_ee);
            Luz_CoresCel(s_acor_ee, at->cor, s_anrm_ee, pa->verts, Vu1_CelFaixasAtual());
            acor = s_acor_ee;
        }
#endif
        if (s_atipo[t].tex.com_textura && s_n_aped < ENT_MAX) {
            Pedaco *pd = &s_aped[s_n_aped++];
            *pd = s_atipo[t].tex;
            if (en->paleta > 0 && en->paleta < s_atipo[t].pal_n) {
                memcpy(pd->tex0, s_atipo[t].tex0v[en->paleta], sizeof pd->tex0);
                s_atores_pal++;
            }
            pd->saida_ini = com.n;
            Recorte_Triangulos(s_askin, acor, s_atipo[t].st, pa->verts, local_screen, &com);
            pd->saida_n = com.n - pd->saida_ini;
        } else Recorte_Triangulos(s_askin, acor, 0, pa->verts, local_screen, &sem);
        if (visual && s_anrm_ee && at->contorno > 0.0f && at->casco) {
            /* o casco depois do corpo, na cor sólida, sem as faces da frente (o teste de Z faz o resto) */
            Ator_SkinEEBase(t, (const float(*)[12])s_aossos, en->yaw, en->pos, at->casco, s_acasco_ee);
            for (int i = 0; i < pa->verts; i++) {
                for (int e = 0; e < 3; e++) s_acor_ee[i][e] = (float)at->casco_cor[0][e] * (1.0f / 128.0f);
                s_acor_ee[i][3] = 1.0f;
            }
            Recorte_Descarte(SinalCasco(at, local_screen));
            Recorte_Triangulos(s_acasco_ee, s_acor_ee, 0, pa->verts, local_screen, &sem);
            Recorte_Descarte(0.0f);
        }
    }
    Fps_MedirDentro(MED_SKIN, MED_DESENHO, cpu_ticks() - t_askin);
    /* a água em blocos de AGUA_BLOCO x AGUA_BLOCO quadrados (DT-202), como o terreno: o bloco inteiro na tela vai para a VU1
     * (ela monta os vértices), o que está fora da tela ou além do fim da neblina não vai, e só o que cruza a borda passa pelo
     * recorte do EE (a mesma conta das ondas pela posição no mundo: as bordas dos blocos batem). Antes ia a água inteira: o
     * mar de 200 m do Farol eram 24.576 vértices por quadro pelo EE (10 a 19 ms), ou nada quando a malha não cabia no heap */
#ifdef PS2_DESENHO_VU1
    static Agua s_ablocos[AGUA_BLOCOS_MAX];
    int n_agua_vu = 0, agua_ult_bj = -1, agua_ult_fim = -1; /* o último bloco da VU1: a fileira e onde ele acaba */
#endif
    float agua_t = (float)(metade < 2 ? s_aquadros++ : s_aquadros - 1) * (1.0f / 60.0f) * s_agua.vel; /* (F51: o relógio anda uma vez) */
    MATRIX agua_screen;
    int agua_ini = sem.n; /* P25: os pedaços da água pelo EE ficam num trecho só da lista (EmitirAguaEE) */
    if (s_agua.ativa && !s_agua.mar) {
        VECTOR an = { 0.0f, s_agua.nivel, 0.0f, 1.0f };
        create_local_world(local_world, an, zero);
        create_local_screen(agua_screen, local_world, world_view, m->view_screen);
        /* uma pilha dos blocos a olhar: os de AGUA_BLOCO da grade, em ordem, e (na VU1) os 4 pedaços de um que cruza a
         * borda, até AGUA_BLOCO_MIN: só o pedaço pequeno que cruza mesmo (em geral o do plano perto da câmera) vai pelo EE */
        static int pilha[AGUA_PILHA][3];
        int n_pilha = 0;
        for (int bj = (s_agua.fileiras - 1) / AGUA_BLOCO * AGUA_BLOCO; bj >= 0; bj -= AGUA_BLOCO)
            for (int bi = (s_agua.colunas - 1) / AGUA_BLOCO * AGUA_BLOCO; bi >= 0; bi -= AGUA_BLOCO) {
                pilha[n_pilha][0] = bi;
                pilha[n_pilha][1] = bj;
                pilha[n_pilha++][2] = AGUA_BLOCO;
            }
        while (n_pilha > 0) {
            n_pilha--;
            int bi = pilha[n_pilha][0], bj = pilha[n_pilha][1], lado = pilha[n_pilha][2];
            {
                if (AguaEscondida(&s_aoculta, bi, bj, lado)) continue; /* embaixo do chão: não aparece */
                Agua b = AguaBloco(&s_agua, bi, bj, lado);
                float bmn[3] = { b.x0, s_agua.nivel - s_agua.amplitude, b.z0 },
                      bmx[3] = { b.x0 + b.largura, s_agua.nivel + s_agua.amplitude, b.z0 + b.profundidade };
                if (Fora(local_screen, bmn, bmx) || AlemDaNeblina(local_screen, bmn, bmx)) continue;
#ifdef PS2_DESENHO_VU1
                int dentro = Dentro(local_screen, bmn, bmx);
                if (!dentro && lado > AGUA_BLOCO_MIN && n_pilha + 4 <= AGUA_PILHA) {
                    int meio = lado / 2; /* os 4 pedaços, empilhados de trás para frente: saem na ordem da grade */
                    for (int k = 3; k >= 0; k--) {
                        int si = bi + (k & 1) * meio, sj = bj + (k >> 1) * meio;
                        if (si >= s_agua.colunas || sj >= s_agua.fileiras) continue;
                        pilha[n_pilha][0] = si;
                        pilha[n_pilha][1] = sj;
                        pilha[n_pilha++][2] = meio;
                    }
                    continue;
                }
                if (n_agua_vu < AGUA_BLOCOS_MAX && dentro) {
                    /* o vizinho da esquerda na mesma fileira também foi para a VU1: vira um bloco só (uma faixa por
                     * fileira da grade, como a água inteira; 8 blocos de 8 quadrados seriam 8 vezes os lotes) */
                    Agua *ant = n_agua_vu > 0 ? &s_ablocos[n_agua_vu - 1] : 0;
                    if (ant && lado == AGUA_BLOCO && agua_ult_bj == bj && agua_ult_fim == bi && ant->fileiras == b.fileiras &&
                        ant->colunas + b.colunas <= VU1_AGUA_COLUNAS) {
                        ant->colunas += b.colunas;
                        ant->largura += b.largura;
                    } else
                        s_ablocos[n_agua_vu++] = b;
                    agua_ult_bj = lado == AGUA_BLOCO ? bj : -1; /* um pedaço não junta com o vizinho */
                    agua_ult_fim = bi + b.colunas;
                    continue;
                }
#endif
                if (!s_apos) continue;
                int na = Agua_Malha(&b, agua_t, s_apos, s_acor, s_amax);
                Recorte_Triangulos(s_apos, s_acor, 0, na, local_screen, &sem);
            }
        }
    }
    int agua_n = sem.n - agua_ini;
    /* o mar do bloco AQ: a textura deste quadro e os blocos da malha (inteiros na tela pela VU1, cruzando a borda pelo
     * recorte do EE, fora da tela, além da neblina ou só sobre o seco não vão) */
    int mar_slot = -1, mar_ini = com.n, mar_n = 0;
#ifdef PS2_DESENHO_VU1
    static int mar_vu[MAR_VU_MAX][2]; /* o início e os vértices de cada trecho inteiro na tela */
    int n_mar_vu = 0;
#endif
    if (s_agua.ativa && s_agua.mar && s_marpos && s_mar_tex[0] >= 0 && s_mar_tex[1] >= 0 && orc > MAR_PAC_QW + 64) {
        orc -= MAR_PAC_QW + MAR_PRE_QW + 4;
        mar_slot = MarQuadro(m, cam_pos);
        /* a árvore: da malha inteira (nível 5, lado 32) para baixo; o bloco que cruza a borda vira os 4 filhos até o lado 2 */
        static int pilha[4 * MAR_NIVEIS + 4][2];
        int np = 0;
        pilha[np][0] = 0;
        pilha[np++][1] = MAR_NIVEIS - 1;
        while (np > 0) {
            np--;
            int mn_ = pilha[np][0], nv = pilha[np][1], lado = 1 << nv, bi, bj;
            if (s_mar_seco[nv][mn_]) continue;
            MarDesentrelacar(mn_ << (2 * nv), &bi, &bj);
            /* a caixa com as ondas: a altura e o deslocamento de lado de Gerstner, mais os anéis (15 cm) */
            const float ao = Mar_GerstnerAmplitude(s_mar_esc), folga = 0.5f * ao;
            float bmn[3] = { s_mar_org[0] + (float)bi * s_mar_dq[0] - folga, s_agua.nivel - ao - 0.15f, s_mar_org[1] + (float)bj * s_mar_dq[1] - folga },
                  bmx[3] = { bmn[0] + (float)lado * s_mar_dq[0] + 2.0f * folga, s_agua.nivel + ao + 0.15f, bmn[2] + (float)lado * s_mar_dq[1] + 2.0f * folga };
            if (Fora(local_screen, bmn, bmx) || AlemDaNeblina(local_screen, bmn, bmx)) continue;
            int ini = (mn_ << (2 * nv)) * 6, n = lado * lado * 6;
#ifdef PS2_DESENHO_VU1
            if (n_mar_vu < MAR_VU_MAX && Dentro(local_screen, bmn, bmx)) {
                /* o trecho que começa onde o anterior acaba (a ordem Z) vira um só: menos chamadas da VU1 */
                if (n_mar_vu > 0 && mar_vu[n_mar_vu - 1][0] + mar_vu[n_mar_vu - 1][1] == ini)
                    mar_vu[n_mar_vu - 1][1] += n;
                else {
                    mar_vu[n_mar_vu][0] = ini;
                    mar_vu[n_mar_vu++][1] = n;
                }
                continue;
            }
#endif
            if (nv > 1) {
                for (int k = 3; k >= 0; k--) {
                    pilha[np][0] = mn_ * 4 + k;
                    pilha[np++][1] = nv - 1;
                }
                continue;
            }
#ifdef PS2_DESENHO_VU1
            /* FR1: só os vértices deste bloco ganham a cor em float (o MarQuadro não copia na VU1) */
            for (int v = ini; v < ini + n; v++) memcpy(s_marcf[v], s_mar_pcf[s_mar_gi[v]], sizeof(VECTOR));
#endif
            Recorte_Triangulos(s_marpos + ini, s_marcf + ini, s_marst + ini, n, local_screen, &com);
        }
        mar_n = com.n - mar_ini;
    }
    /* a sombra do jogador: na VU1 se cabe inteira na tela; senão pelo recorte do EE (desenhada no fim, por cima do chão) */
    int sombra_ini = 0, sombra_n = 0, sombra_vu = 0;
    float smn[3], smx[3];
    if (m->cam_modo != CAMERA_PRIMEIRA && MontarSombra(m, smn, smx)) { /* (HE18: na primeira pessoa, sem a sombra) */
#ifdef PS2_DESENHO_VU1
        sombra_vu = Dentro(local_screen, smn, smx);
#endif
        if (!sombra_vu && !Fora(local_screen, smn, smx)) {
            for (int v = 0; v < SOMBRA_VERTS; v++)
                for (int e = 0; e < 4; e++) s_scor[v][e] = 1.0f;
            sombra_ini = com.n;
            Recorte_Triangulos(s_spos, s_scor, s_sst, SOMBRA_VERTS, local_screen, &com);
            sombra_n = com.n - sombra_ini;
        }
    }
    /* os decals: na VU1 se a caixa de todos cabe na tela; senão pelo recorte do EE (na saída com textura) */
    int decal_ini = 0, decal_n = 0, decal_vu = 0, n_dec = 0;
    if (s_decal_tex >= 0) {
        float dmn[3], dmx[3];
        n_dec = Decal_Montar(s_dpos, s_dst, s_dcor_i, s_dcor, dmn, dmx);
        if (n_dec > 0) {
#ifdef PS2_DESENHO_VU1
            decal_vu = Dentro(local_screen, dmn, dmx);
#endif
            if (!decal_vu && !Fora(local_screen, dmn, dmx)) {
                decal_ini = com.n;
                Recorte_Triangulos(s_dpos, s_dcor, s_dst, n_dec, local_screen, &com);
                decal_n = com.n - decal_ini;
            }
        }
    }
    /* o clima (07/11): como os decals (a chuva em volta da câmera quase sempre vai pelo recorte do EE) */
    int cli_ini = 0, cli_n = 0, cli_vu = 0, n_cli = 0;
    if (s_decal_tex >= 0) {
        float cmn[3], cmx[3];
        n_cli = Clima_Montar(s_clipos, s_clist, s_clicor_i, s_clicor, cmn, cmx);
        if (n_cli > 0) {
#ifdef PS2_DESENHO_VU1
            cli_vu = Dentro(local_screen, cmn, cmx);
#endif
            if (!cli_vu && !Fora(local_screen, cmn, cmx)) {
                cli_ini = com.n;
                Recorte_Triangulos(s_clipos, s_clicor, s_clist, n_cli, local_screen, &com);
                cli_n = com.n - cli_ini;
            }
        }
    }
    /* a lanterna (07/11): o funil e a mancha, como os decals (a VU1 se cabem inteiros na tela; senão o recorte do EE) */
    int lan_ini = 0, lan_n = 0, lan_vu = 0, n_lan = 0;
    if (s_decal_tex >= 0) {
        float lmn[3], lmx[3];
        n_lan = Lanterna_Montar(s_lanpos, s_lanst, s_lancor_i, s_lancor, lmn, lmx);
        if (n_lan > 0) {
#ifdef PS2_DESENHO_VU1
            lan_vu = Dentro(local_screen, lmn, lmx);
#endif
            if (!lan_vu && !Fora(local_screen, lmn, lmx)) {
                lan_ini = com.n;
                Recorte_Triangulos(s_lanpos, s_lancor, s_lanst, n_lan, local_screen, &com);
                lan_n = com.n - lan_ini;
            }
        }
    }
    /* as sombras planares do EE: no fim da saída sem textura (desenhadas depois de tudo o que é opaco) */
    int planar_ini = sem.n;
    for (int k = 0; k < n_pl_ee; k++) {
        const RwModelo *r = Rw_Modelo(pl_ee_qual[k]);
        if (r) Recorte_Triangulos(r->pos, r->cor, 0, r->n, pl_ee[k], &sem);
    }
    if (s_lsombra_n > 0) { /* N21: o ator no facho (o skin já no espaço do mundo) */
        MATRIX ls;
        create_local_screen(ls, lan_s, world_view, m->view_screen);
        Recorte_Triangulos(s_lsombra, s_lsombra_cor, 0, s_lsombra_n, ls, &sem);
    }
    int planar_n = sem.n - planar_ini;
    static qword_t svolta[2] __attribute__((aligned(16)));
    svolta[0].dw[0] = GIF_SET_TAG(1, 1, 0, 0, GIF_FLG_PACKED, 1);
    svolta[0].dw[1] = GIF_REG_AD;
    svolta[1].dw[0] = GS_SET_ZBUF(z->address >> 11, z->zsm, z->mask);
    svolta[1].dw[1] = GS_REG_ZBUF;
    m->recorte_faltou = sem.faltou + com.faltou;

    /* HE17: com o fundo pré-renderizado, a imagem no lugar da limpeza (o Z dele sobe antes, na cadeia da VIF1) */
    int com_fundo = metades == 1 && Fundo_Usar(s_fundo_quadro, z); /* (F51: sem o fundo pré-renderizado na tela dividida) */
    qword_t *ini_metade __attribute__((unused)) = q;
    if (com_fundo) q = Fundo_Desenhar(q, frame, z);
    else {
        if (metade == 2) q = DivididaScissor(q, frame, 0); /* (a limpeza da 1ª pegou a tela toda, as duas metades e o vão) */
        q = draw_disable_tests(q, 0, z);
        if (metade < 2)
            q = draw_clear(q, 0, 2048.0f - frame->width / 2, 2048.0f - frame->height / 2, frame->width, frame->height, 0x10, 0x10, 0x18);
        q = draw_enable_tests(q, 0, z);
        if (metade > 0) q = DivididaScissor(q, frame, metade);
        else q = Ps2Hw_FieldAplicar(q, frame);
        if (Ceu_Ligado()) {
            /* HE8: o céu, o cubo centrado na câmera (só a rotação conta), antes de tudo e sem gravar o Z */
            MATRIX ceu_lw, ceu_ls;
            create_local_world(ceu_lw, cam_pos, zero);
            create_local_screen(ceu_ls, ceu_lw, world_view, m->view_screen);
            q = Ceu_Emitir(q, ceu_ls, z, &orc);
        } else if (CeuVivo_Ligado()) {
            /* N3: o céu vivo, no mesmo lugar e com a mesma matriz do cubo; as nuvens andam com o passo da câmera */
            MATRIX ceu_lw, ceu_ls;
            create_local_world(ceu_lw, cam_pos, zero);
            create_local_screen(ceu_ls, ceu_lw, world_view, m->view_screen);
            q = CeuVivo_Emitir(q, ceu_ls, z, &orc, cam_pos[0], cam_pos[2]);
        }
    }
    prim_t prim = { .type = PRIM_TRIANGLE, .shading = PRIM_SHADE_GOURAUD, .mapping = DRAW_DISABLE, .fogging = DRAW_DISABLE,
                    .blending = DRAW_DISABLE, .antialiasing = DRAW_DISABLE, .mapping_type = PRIM_MAP_ST, .colorfix = PRIM_UNFIXED };
    color_t cor = { .r = 0x80, .g = 0x80, .b = 0x80, .a = 0x80, .q = 1.0f };
    /* sem textura: o chão, o cubo, o jogador e os objetos da IA que não têm textura (ou que não couberam na VRAM) */
    q = draw_prim_start(q, 0, &prim, &cor);
    for (int i = 0; i < planar_ini; i++) {
        if (i == agua_ini) i += agua_n; /* P25: a água vai à parte, depois dos opacos */
        if (i >= planar_ini) break;
        q->dw[0] = s_srgba[i].rgbaq;
        q->dw[1] = s_sxyz[i].xyz;
        q++;
    }
    q = draw_prim_end(q, 2, DRAW_RGBAQ_REGLIST);
    /* com textura: a textura de 8 bits e a paleta de cada objeto, repetindo (a projeção em caixa passa de 1) */
    /* RV50 (09/12/2026): no modo sala o n_texturas do boot é 0 (os objetos estão no disco) e as texturas da sala contam
     * à parte: sem elas aqui, o objeto com textura que cruzava a borda da tela (o recorte do EE) não era desenhado */
#if defined(PS2_PACOTE_SALAS) && !defined(PS2_DESENHO_PS2GL)
    int tex_sala = s_vsala_texturas > 0;
#else
    int tex_sala = 0;
#endif
    if (m->n_texturas > 0 || tex_sala || s_jped.saida_n > 0 || rw_com || s_n_aped > 0) {
        lod_t lod = { .calculation = LOD_USE_K, .max_level = 0, .mag_filter = s_filtro_mundo ? LOD_MAG_LINEAR : LOD_MAG_NEAREST,
                      .min_filter = s_filtro_mundo ? LOD_MIN_LINEAR : LOD_MIN_NEAREST, .l = 0, .k = 0.0f }; /* RV9 */
        texwrap_t wrap = { .horizontal = WRAP_REPEAT, .vertical = WRAP_REPEAT, .minu = 0, .maxu = 0, .minv = 0, .maxv = 0 };
        q = draw_texture_sampling(q, 0, &lod);
        q = draw_texture_wrapping(q, 0, &wrap);
        prim.mapping = DRAW_ENABLE;
        for (int k = 0; k <= s_n_ped + s_n_aped; k++) {
            /* os objetos, o personagem e por último os atores que foram pelo recorte do EE (item 49f) */
            const Pedaco *pd = k < s_n_ped ? &s_ped[k] : (k == s_n_ped ? &s_jped : &s_aped[k - s_n_ped - 1]);
            if (!pd->com_textura || pd->saida_n == 0) continue;
            if (k >= s_n_ped) {
                /* o jogador e os atores: o TEX0 pronto, com a paleta da variação (item 53f; antes ia sempre a base no EE) */
                *q++ = pd->tex0[0];
                *q++ = pd->tex0[1];
            } else
                q = draw_texturebuffer(q, 0, (texbuffer_t *)&pd->tex, (clutbuffer_t *)&pd->clut);
            if (pd->recorte) {
                /* DT-230: o recorte pelo alfa (as pontas do cabelo), o mesmo teste das partes com alfa do RenderWare */
                q->dw[0] = GIF_SET_TAG(1, 0, 0, 0, GIF_FLG_PACKED, 1);
                q->dw[1] = GIF_REG_AD;
                q++;
                q->dw[0] = GS_SET_TEST(1, 5, 0x40, 0, 0, 0, 1, 2);
                q->dw[1] = GS_REG_TEST_1;
                q++;
            }
            u64 *dw = (u64 *)draw_prim_start(q, 0, &prim, &cor);
            for (int i = pd->saida_ini; i < pd->saida_ini + pd->saida_n; i++) {
                *dw++ = s_crgba[i].rgbaq;
                *dw++ = s_cstq[i].uv;
                *dw++ = s_cxyz[i].xyz;
            }
            if ((u32)dw % 16) *dw++ = 0; /* fecha o qword */
            q = draw_prim_end((qword_t *)dw, 3, DRAW_STQ_REGLIST);
            if (pd->recorte) {
                IniciarVoltaAlfa(0);
                *q++ = s_volta_alfa[0];
                *q++ = s_volta_alfa[1];
            }
        }
        /* os modelos RenderWare que foram pelo recorte do EE */
        for (int i = 0; i < RW_MAX_MODELOS; i++) {
            const RwModelo *r = Rw_Modelo(i);
            if (r) q = RwEmitirComTextura(q, r, &prim, &cor);
        }
    }
#ifndef PS2_DESENHO_VU1
    if (agua_n > 0) q = EmitirAguaEE(q, agua_ini, agua_n, z, svolta);
    if (mar_slot >= 0 && !s_mar_foto) {
        /* AQ: a textura deste quadro sobe dentro do pacote, antes do mar (RV32: a foto já está na VRAM) */
        memcpy(q, s_mar_pac[mar_slot], sizeof s_mar_pac[0]);
        q += MAR_PAC_QW;
    }
    if (mar_n > 0) q = EmitirMar(q, s_mar_tex[mar_slot], mar_ini, mar_n, z, svolta);
    if (decal_n > 0) q = EmitirMancha(q, s_decal_tex, decal_ini, decal_n, z, svolta);
    if (cli_n > 0) q = EmitirMancha(q, s_decal_tex, cli_ini, cli_n, z, svolta);
    if (lan_n > 0) q = EmitirLuz(q, lan_ini, lan_n, z);
    if (sombra_n > 0) q = EmitirSombra(q, sombra_ini, sombra_n, z, svolta);
    if (planar_n > 0) q = EmitirPlanar(q, planar_ini, planar_n, frame, z);
#endif
    const VECTOR *ppos;
    const u32(*pcor)[4];
    int n_part = s_part_tex >= 0 ? Particulas_Vivas(&ppos, &pcor) : 0;
    float ptam[4];
    TamanhoParticulas(m, ptam);
    static qword_t ppre[4] __attribute__((aligned(16))), pvolta[2] __attribute__((aligned(16)));
    if (n_part > 0) PrefixoParticulas(ppre, pvolta, z);
#ifndef PS2_DESENHO_VU1
    if (n_part > 0) {
        /* as partículas pelo EE: a mesma conta da VU1 (Particulas_Projetar), um SPRITE por partícula */
#ifdef PS2_TELA16
        const int z16 = 1;
#else
        const int z16 = 0;
#endif
        for (int k = 0; k < 4; k++) *q++ = ppre[k];
        PACK_GIFTAG(q, GIF_SET_TAG(2 * n_part, 1, 1, GIF_SET_PRIM(PRIM_SPRITE, 0, 1, 0, 1, 0, 1, 0, 0), GIF_FLG_PACKED, 3),
                    (u64)GIF_REG_UV | ((u64)GIF_REG_RGBAQ << 4) | ((u64)GIF_REG_XYZ2 << 8));
        q++;
        for (int i = 0; i < n_part; i++) {
            Particulas_Projetar(local_screen, ptam, ppos[i], pcor[i], z16, (u32(*)[4])q);
            q += 6;
        }
        for (int k = 0; k < 2; k++) *q++ = pvolta[k];
    }
#endif
    /* os sprites 2D no mundo (item 45c): pelo EE nos dois desenhos (na VU1, vão na parte 1, antes dos lotes; o teste de
     * Z e o de alfa deixam a ordem sem importância) */
    q = EmitirSprites(q, world_view, local_screen);
    q = EmitirSistemas3d(q, local_screen);
#ifdef PS2_DESENHO_VU1
    /* a cadeia da VIF1: o que o EE montou até aqui, os lotes da VU1 e depois o texto (por cima de tudo). A parte 1 tem de
     * terminar num fim de pacote (EOP): o draw_texture_sampling/wrapping fecham sem EOP (contam com o desenho com
     * textura logo depois) e, quando todos os objetos com textura vão para a VU1, o GIF ficaria esperando o resto do
     * pacote pelo PATH2 enquanto a VIF1 espera o GIF (trava no console e no PCSX2). Uma GIFTAG vazia com EOP fecha. */
    PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
    q++;
    qword_t *parte1 = ini_metade, *fim1 = q;
    if (metade < 2) Vu1_ComecarQuadro(); /* (DT-303: sem esperar o quadro em voo, que usa a outra cadeia; F51: uma vez) */
    if (com_fundo) Fundo_Enviar(); /* HE17: a imagem (se trocou) e o Z do fundo, antes da parte 1 */
    Vu1_Direto(parte1, (int)(fim1 - parte1));
    for (int r = 0; r < MUNDO_LADO && por_fileira > 0; r++)
        if (vu_chao[r]) Vu1_Objeto(local_screen, m->pos + r * por_fileira, (const u32(*)[4])(s_cor_i + r * por_fileira), 0, por_fileira, 0, 0);
    if (vu_cubo) Vu1_Objeto(local_screen, m->pos + m->n_chao, (const u32(*)[4])(s_cor_i + m->n_chao), 0, m->n - m->n_chao, 0, 0);
    for (int s = 0; s < n_setores; s++)
        if (vu_terr[s] && s < TERR_MAX_SETORES && s_tf_n[s] > 0)
            Vu1_Faixa(local_screen, s_tfpos + s_tf_ini[s], (const u32(*)[4])(s_tfcor_i + s_tf_ini[s]), 0, 0, s_tf_n[s], 0, 0);
        else if (vu_terr[s]) Vu1_Objeto(local_screen, m->tpos + setores[s].inicio, (const u32(*)[4])(s_tcor_i + setores[s].inicio), 0, setores[s].verts, 0, 0);
    for (int k = 0; k < s_n_tvu; k++) Vu1_Objeto(local_screen, m->tpos + s_tvu_ini[k], (const u32(*)[4])(s_tcor_i + s_tvu_ini[k]), 0, s_tvu_n[k], 0, 0);
    Anel_Comecar(&s_anel);
    PrefixosTransparencia(z); /* HE4 */
    static int mis[MUNDO_MISTURA];
    static float mis_d[MUNDO_MISTURA];
    int n_mis = 0;
    for (int k = 0; k < s_n_ped; k++) {
        if (!vu_ped[k]) continue;
        if (s_ped[k].mistura && n_mis < MUNDO_MISTURA) { /* HE4: o vidro fica para depois do opaco, com a distância à câmera */
            float d2 = 0.0f;
            for (int e = 0; e < 3; e++) {
                float c = 0.5f * (s_ped[k].min[e] + s_ped[k].max[e]) - cam_pos[e];
                d2 += c * c;
            }
            mis[n_mis] = k;
            mis_d[n_mis++] = d2;
            continue;
        }
        DesenharPedacoVu1(m, &s_ped[k], vu_ped[k], nivel_ped[k], local_screen);
    }
    Vu1_Cel(0);
    for (int k = 0; k < n_rw; k++) {
        RwModelo *r = Rw_Modelo(rw_qual[k]);
        if (r) RwVu1(rw_screen[k], r);
    }
    if (n_mis > 0) {
        /* HE4: os transparentes por mistura depois de todo o opaco, do mais longe para o mais perto, testando o Z sem
         * gravar; a mistura pelo alfa da paleta (o ABE da PRIM) */
        for (int i = 1; i < n_mis; i++)
            for (int j = i; j > 0 && mis_d[j] > mis_d[j - 1]; j--) {
                float td = mis_d[j];
                int tk = mis[j];
                mis_d[j] = mis_d[j - 1];
                mis[j] = mis[j - 1];
                mis_d[j - 1] = td;
                mis[j - 1] = tk;
            }
        Vu1_Direto(s_he4_mis, 3);
        Vu1_Mistura(1);
        for (int i = 0; i < n_mis; i++) DesenharPedacoVu1(m, &s_ped[mis[i]], vu_ped[mis[i]], nivel_ped[mis[i]], local_screen);
        Vu1_Mistura(0);
        Vu1_Cel(0);
        Vu1_Direto(s_he4_misvolta, 2);
    }
    m->transparentes = n_mis;
    /* o reflexo: a 2ª passada dos objetos que têm (os mesmos vértices da 1ª: o mesmo Z, e o GEQUAL deixa passar) */
    if (s_refl_tex >= 0) {
        static qword_t rpre[6] __attribute__((aligned(16))), rvolta[5] __attribute__((aligned(16)));
        int algum = 0;
        for (int k = 0; k < s_n_ped; k++) {
            Pedaco *pd = &s_ped[k];
            if (!vu_ped[k] || pd->reflexo <= 0) continue;
            PrefixoReflexo(rpre, z, pd->reflexo); /* (o prefixo é copiado para o pacote) */
            int nv = nivel_ped[k];
            if (nv > 0) Vu1_Reflexo(local_screen, world_view, s_lpos + pd->lod_ini[nv], 0, s_lnrm + pd->lod_ini[nv], pd->lod_n[nv], rpre, 6, 0);
            else if (pd->fx_n > 0) Vu1_Reflexo(local_screen, world_view, s_fpos + pd->fx_ini, 0, s_fnrm + pd->fx_ini, pd->fx_n, rpre, 6, 1);
            else Vu1_Reflexo(local_screen, world_view, s_mpos + pd->inicio, 0, s_mnrm + pd->inicio, pd->verts, rpre, 6, 0);
            algum = 1;
        }
        if (algum) {
            VoltaReflexo(rvolta, z);
            Vu1_Direto(rvolta, 5);
        }
    }
    Vu1_Cel(s_cel_jogador); /* (item 55, E1) a luz em faixas no jogador */
    /* DT-230: o jogador com recorte (as pontas do cabelo) leva o teste de alfa no prefixo, com o TEX0 da paleta atual */
    /* P00 item 4: e o filtro bilinear (o PrefixoJogador); o s_volta_tex1 volta ao sem filtro depois do jogador */
    static qword_t jpre_rec[4] __attribute__((aligned(16)));
    const qword_t *jpre = s_jped.com_textura ? jpre_rec : 0;
    int jpre_n = s_jped.com_textura ? PrefixoJogador(jpre_rec, s_jped.tex0, s_jped.recorte) : 0;
    if (skin_vu || vu_jog) { /* F55: a luz das sondas no peito do jogador */
        const float peito[3] = { m->jog.x, m->jog.y + 0.9f, m->jog.z };
        LuzAssada_SondaCor(peito, s_jsonda);
        Vu1_LuzSoma(s_jsonda);
    }
    if (skin_vu) {
        Vu1_Paleta((const VECTOR(*)[4])s_paleta, Personagem_Paleta(&m->pers, s_paleta));
        int midx[2];
        float mpeso[2];
        if (jog_recorte && !s_cel_jogador && !(s_jmorph[0] && s_jmorph[1] && Personagem_MorphAtivos(midx, mpeso) > 0)) {
            /* DT-300: a caixa cruza a borda: o skin, a luz e o recorte na VU1 (o triângulo cortado no plano próximo e na faixa
             * do GS, sem sumir inteiro) */
            Vu1_ObjetoSkinRecorte(jogador_screen, s_jbind, (const u32(*)[4])s_jcor_i, s_jped.com_textura ? m->jst : 0, (const u32(*)[4])s_jskin,
                                  s_jnrm_bind, m->n_j, jpre, jpre_n, Vu1_SinalPerto(m->view_screen), 0.99f);
            s_skinrec_jog++;
            s_skinrec_jog_v = m->n_j;
        } else if (s_jmorph[0] && s_jmorph[1] && Personagem_MorphAtivos(midx, mpeso) > 0) {
            /* o morph pela VU1 (DT-102): buffer duplo para evitar Quadro_Esperar() quando um alvo entra/sai */
            int mv = Personagem_MorphVersao();
            if (s_jmorph_versao[s_jmorph_buf] != mv) {
                int outro = s_jmorph_buf ^ 1;
                if (s_jmorph_versao[outro] != mv) {
                    Personagem_MorphDeltas(s_jmorph[outro]);
                    s_jmorph_versao[outro] = mv;
                }
                s_jmorph_buf = outro;
            }
            Vu1_ObjetoSkinMorphLuz(jogador_screen, s_jbind, (const u32(*)[4])s_jcor_i, s_jped.com_textura ? m->jst : 0, (const u32(*)[4])s_jskin,
                                   s_jnrm_bind, s_jmorph[s_jmorph_buf], mpeso, m->n_j, jpre, jpre_n);
        } else
            Vu1_ObjetoSkinLuz(jogador_screen, s_jbind, (const u32(*)[4])s_jcor_i, s_jped.com_textura ? m->jst : 0, (const u32(*)[4])s_jskin, s_jnrm_bind,
                              m->n_j, jpre, jpre_n);
        if (s_jped.recorte) {
            IniciarVoltaAlfa(1);
            Vu1_Direto(s_volta_alfa, 2);
        }
    } else if (vu_jog) {
        if (s_jped.com_textura) Vu1_ObjetoLuz(jogador_screen, m->jpos, (const u32(*)[4])s_jcor_i, m->jst, s_jnrm, m->n_j, jpre, jpre_n);
        else Vu1_ObjetoLuz(jogador_screen, m->jpos, (const u32(*)[4])s_jcor_i, 0, s_jnrm, m->n_j, 0, 0);
        if (s_jped.recorte) {
            IniciarVoltaAlfa(1);
            Vu1_Direto(s_volta_alfa, 2);
        }
    }
    static int fant;
    if (metade < 2) fant = FantasmaQuadro(m); /* (grava o jogador em todo quadro, desenhado ou não; F51: uma vez) */
    if (skin_vu && fant) {
        /* F62: o boneco do fantasma pela fita (a pose do jogador neste quadro, no lugar e no giro da fita), misturado pela
         * metade (FIX 64) e sem gravar o Z; a matriz gira a diferença do giro da fita para o do jogador (a paleta já gira) */
        float dy = s_fant_giro - m->pers.yaw, cy = cosf(dy), sy = sinf(dy);
        MATRIX lw __attribute__((aligned(16))) = { cy, 0, -sy, 0, 0, 1, 0, 0, sy, 0, cy, 0, s_fant_p[0], s_fant_p[1], s_fant_p[2], 1 };
        MATRIX fs __attribute__((aligned(16)));
        create_local_screen(fs, lw, world_view, m->view_screen);
        float cmn[3], cmx[3];
        Personagem_Caixa(&m->pers, cmn, cmx);
        if (!Fora(fs, cmn, cmx)) {
            static qword_t fpre[3] __attribute__((aligned(16))), fvolta[3] __attribute__((aligned(16)));
            fpre[0].dw[0] = GIF_SET_TAG(2, 1, 0, 0, GIF_FLG_PACKED, 1);
            fpre[0].dw[1] = GIF_REG_AD;
            fpre[1].dw[0] = GS_SET_ALPHA(0, 1, 2, 1, 64); /* (Cs - Cd) * 64/128 + Cd */
            fpre[1].dw[1] = GS_REG_ALPHA;
            fpre[2] = s_he4_mis[2]; /* o ZBUF sem gravar */
            fvolta[0] = fpre[0];
            fvolta[1].dw[0] = GS_SET_ALPHA(0, 1, 0, 1, 0);
            fvolta[1].dw[1] = GS_REG_ALPHA;
            fvolta[2] = s_he4_misvolta[1];
            Vu1_Direto(fpre, 3);
            Vu1_Mistura(1);
            if (Dentro(fs, cmn, cmx))
                Vu1_ObjetoSkinLuz(fs, s_jbind, (const u32(*)[4])s_jcor_i, s_jped.com_textura ? m->jst : 0, (const u32(*)[4])s_jskin, s_jnrm_bind,
                                  m->n_j, jpre, jpre_n);
            else
                Vu1_ObjetoSkinRecorte(fs, s_jbind, (const u32(*)[4])s_jcor_i, s_jped.com_textura ? m->jst : 0, (const u32(*)[4])s_jskin,
                                      s_jnrm_bind, m->n_j, jpre, jpre_n, Vu1_SinalPerto(m->view_screen), 0.99f);
            Vu1_Mistura(0);
            Vu1_Direto(fvolta, 3);
            s_fant_desenhos++;
        }
    }
    /* P00 item 4: o mundo volta ao sem filtro (RV9: também depois dos objetos com o filtro do ps2.textura_filtro) */
    if ((s_jped.com_textura && (skin_vu || vu_jog)) || s_filtro_mundo) Vu1_Direto(s_volta_tex1, 2);
    Vu1_Cel(0);
    /* os atores animados pela VU1 (item 49f): a paleta de cada um (o Vu1_Paleta espera a VU1 terminar o anterior) e o skin;
     * (item 55, E1) com a luz em faixas, pela entrada com skin e luz em faixas; com contorno, depois de cada um o casco
     * inflado na cor do contorno pela entrada SkinCasco (DT-225: sem as faces da frente, com o teste de Z; as linhas de
     * dentro saem e a tela de 16 bits também) */
    for (int i = 0; i < s_n_avu; i++) {
        const AtorTipo *a = &s_atipo[s_aqual[i]];
        int com_tex = a->tex.com_textura, nv = g_AtoresIa[s_aqual[i]].p->verts;
        Vu1_Paleta((const VECTOR(*)[4])s_apal[i], s_an_pal[i]);
        Vu1_LuzSoma(s_asonda[i]); /* F55 */
        /* DT-230: o ator com recorte (as pontas do cabelo) leva o teste de alfa no prefixo e a volta depois */
        static qword_t apre[3] __attribute__((aligned(16)));
        int arec = com_tex && a->tex.recorte;
        const qword_t *atex = com_tex ? (arec ? PrefixoRecorte(apre, Tex0Ator(a, s_apalk[i])) : Tex0Ator(a, s_apalk[i])) : 0;
        int atex_n = com_tex ? (arec ? 3 : 2) : 0;
        if (s_arec[i] && !(a->cel && a->nrm)) {
            /* DT-300: o ator que cruza a borda: o skin e o recorte na VU1, sem a luz (a cor do vértice, como no Vu1_ObjetoSkin) */
            Vu1_ObjetoSkinRecorte(s_ascreen[i], a->bind, (const u32(*)[4])a->cor_i, com_tex ? a->st : 0, (const u32(*)[4])a->skin, 0, nv, atex, atex_n,
                                  Vu1_SinalPerto(m->view_screen), 0.99f);
            s_skinrec_at++;
            s_skinrec_at_v = nv;
        } else if (a->cel && a->nrm) {
            Vu1_Cel(1);
            Vu1_ObjetoSkinLuz(s_ascreen[i], a->bind, (const u32(*)[4])a->cor_i, com_tex ? a->st : 0, (const u32(*)[4])a->skin, a->nrm, nv, atex, atex_n);
            Vu1_Cel(0);
        } else if (a->skin2 && a->nrm)
            Vu1_ObjetoSkin4Luz(s_ascreen[i], a->bind, (const u32(*)[4])a->cor_i, com_tex ? a->st : 0, (const u32(*)[4])a->skin,
                               (const u32(*)[4])a->skin2, a->nrm, nv, atex, atex_n);
        else
            Vu1_ObjetoSkin(s_ascreen[i], a->bind, (const u32(*)[4])a->cor_i, com_tex ? a->st : 0, (const u32(*)[4])a->skin, nv, atex, atex_n);
        if (arec) {
            IniciarVoltaAlfa(1);
            Vu1_Direto(s_volta_alfa, 2);
        }
        if (a->contorno > 0.0f && a->casco)
            Vu1_ObjetoSkinCasco(s_ascreen[i], a->casco, (const u32(*)[4])a->casco_cor, (const u32(*)[4])a->skin, nv, -SinalCasco(a, s_ascreen[i]), 0, 0);

    }
    const float sem_sonda[3] = { 0.0f, 0.0f, 0.0f };
    Vu1_LuzSoma(sem_sonda); /* F55: o resto do quadro volta à luz sem as sondas */
    /* P25: a água transparente pela VU1 sem gravar o Z (o Vu1_Direto espera os lotes anteriores com um FLUSH) */
    int agua_masc = n_agua_vu > 0 && AguaTransparente();
    if (agua_masc) {
        static qword_t amasc[2] __attribute__((aligned(16)));
        amasc[0].dw[0] = GIF_SET_TAG(1, 1, 0, 0, GIF_FLG_PACKED, 1);
        amasc[0].dw[1] = GIF_REG_AD;
        amasc[1].dw[0] = GS_SET_ZBUF(z->address >> 11, z->zsm, 1);
        amasc[1].dw[1] = GS_REG_ZBUF;
        Vu1_Direto(amasc, 2);
    }
    for (int k = 0; k < n_agua_vu; k++) Vu1_Agua(agua_screen, &s_ablocos[k], agua_t, 0, 0);
    if (agua_masc) Vu1_Direto(svolta, 2);
    if (mar_slot >= 0) {
        /* AQ: a textura deste quadro sobe (pela VIF1, na ordem do quadro) e os blocos inteiros na tela vão pela VU1 (a malha
         * é fixa: não precisa copiar) */
        if (!s_mar_foto) Vu1_Direto(s_mar_pac[mar_slot], MAR_PAC_QW); /* (RV32: a foto já está na VRAM) */
        if (n_mar_vu > 0) {
            static qword_t mpre[MAR_PRE_QW] __attribute__((aligned(16)));
            PrefixoMar(mpre, z, s_mar_tex[mar_slot]);
            Vu1_Mistura(1);
            /* (a malha muda a cada quadro, mas em dois buffers: o do quadro anterior não é tocado) */
            for (int k = 0; k < n_mar_vu; k++) {
                int ini = mar_vu[k][0];
                Vu1_Objeto(local_screen, s_marpos + ini, (const u32(*)[4])(s_marci + ini), s_marst + ini, mar_vu[k][1], mpre, MAR_PRE_QW);
            }
            Vu1_Mistura(0);
            Vu1_Direto(svolta, 2);
            if (s_mar_foto) Vu1_Direto(s_volta_tex1, 2); /* RV32: o TEX1 sem filtro de volta */
        }
    }
    if (decal_vu) {
        static qword_t dpre[5] __attribute__((aligned(16)));
        PrefixoMancha(dpre, z, s_decal_tex);
        Vu1_Mistura(1);
        Vu1_Copiar(1); /* DT-303: os decals são refeitos a cada quadro (Decal_Montar): vão copiados */
        Vu1_Objeto(local_screen, s_dpos, (const u32(*)[4])s_dcor_i, s_dst, n_dec, dpre, 5);
        Vu1_Copiar(0);
        Vu1_Mistura(0);
        Vu1_Direto(svolta, 2);
    }
    if (cli_vu) {
        static qword_t cpre[5] __attribute__((aligned(16)));
        PrefixoMancha(cpre, z, s_decal_tex);
        Vu1_Mistura(1);
        Vu1_Copiar(1); /* refeito a cada quadro (Clima_Montar): vai copiado */
        Vu1_Objeto(local_screen, s_clipos, (const u32(*)[4])s_clicor_i, s_clist, n_cli, cpre, 5);
        Vu1_Copiar(0);
        Vu1_Mistura(0);
        Vu1_Direto(svolta, 2);
    }
    if (lan_vu) {
        static qword_t lpre[5] __attribute__((aligned(16))), lvolta[3] __attribute__((aligned(16)));
        PrefixoLuz(lpre, z);
        VoltaLuz(lvolta, z);
        Vu1_Mistura(1);
        Vu1_Copiar(1); /* refeita a cada quadro (Lanterna_Montar): vai copiada */
        Vu1_Objeto(local_screen, s_lanpos, (const u32(*)[4])s_lancor_i, s_lanst, n_lan, lpre, 5);
        Vu1_Copiar(0);
        Vu1_Mistura(0);
        Vu1_Direto(lvolta, 3);
    }
    if (sombra_vu) {
        static qword_t spre[5] __attribute__((aligned(16)));
        PrefixoSombra(spre, z);
        for (int v = 0; v < SOMBRA_VERTS; v++)
            for (int e = 0; e < 4; e++) s_scor_i[v][e] = 0x80;
        Vu1_Mistura(1);
        Vu1_Copiar(1); /* DT-303: a sombra é refeita a cada quadro (MontarSombra): vai copiada */
        Vu1_Objeto(local_screen, s_spos, (const u32(*)[4])s_scor_i, s_sst, SOMBRA_VERTS, spre, 5);
        Vu1_Copiar(0);
        Vu1_Mistura(0);
        Vu1_Direto(svolta, 2);
    }
    if (n_pl > 0) {
        /* as sombras planares inteiras na tela: os vértices do modelo (os mesmos da RAM) com a matriz achatada */
        static const VECTOR *pl_pos[RW_DESENHOS];
        static int pl_nv[RW_DESENHOS];
        for (int k = 0; k < n_pl; k++) {
            const RwModelo *r = Rw_Modelo(pl_qual[k]);
            pl_pos[k] = r ? r->pos : 0;
            pl_nv[k] = r ? r->n : 0;
        }
        PlanarVu1(pl_screen, pl_qual, n_pl, pl_pos, pl_nv, frame, z);
    }
    if (n_part > 0) {
        /* as partículas por último (misturadas por cima do que já está na tela, sem gravar o Z) */
        Vu1_Copiar(1); /* DT-303: as partículas andam a cada quadro (Particulas_Passo): vão copiadas */
        Vu1_Particulas(local_screen, ptam, ppos, pcor, n_part, ppre, 4);
        Vu1_Copiar(0);
        Vu1_Direto(pvolta, 2);
    }
    m->tri_vu1 = Vu1_Triangulos();
    qword_t *parte2 = q;
    if (agua_n > 0) q = EmitirAguaEE(q, agua_ini, agua_n, z, svolta);
    if (mar_n > 0) q = EmitirMar(q, s_mar_tex[mar_slot], mar_ini, mar_n, z, svolta);
    if (decal_n > 0) q = EmitirMancha(q, s_decal_tex, decal_ini, decal_n, z, svolta);
    if (cli_n > 0) q = EmitirMancha(q, s_decal_tex, cli_ini, cli_n, z, svolta);
    if (lan_n > 0) q = EmitirLuz(q, lan_ini, lan_n, z);
    if (sombra_n > 0) q = EmitirSombra(q, sombra_ini, sombra_n, z, svolta);
    if (planar_n > 0) q = EmitirPlanar(q, planar_ini, planar_n, frame, z);
    parte2_ult = parte2;
    if (metade == 1) {
        /* F51: o que o EE pôs por cima da 1ª metade vai antes da 2ª (fechado com o EOP, como a parte 1) */
        PACK_GIFTAG(q, GIF_SET_TAG(0, 1, 0, 0, GIF_FLG_PACKED, 0), 0);
        q++;
        Vu1_Direto(parte2, (int)(q - parte2));
    }
#endif
    tri_ee += (sem.n + com.n) / 3;
    s_div_ult = ++m->metades;
    if (metade == 0 || metade == 2) break;
    }
    memcpy(m->view_screen, vs_inteira, sizeof(MATRIX)); /* (F51 e F63 mexem na projeção do quadro) */
    if (metades > 1) q = DivididaScissor(q, frame, 0); /* F51: os efeitos de tela e o HUD na tela toda */
    else q = Ps2Hw_FieldRestaurar(q, frame); /* restaura SCISSOR/XYOFFSET antes do pos-efeito e HUD */
    /* a neblina e o bloom (desligados por padrão), depois do 3D e antes do texto */
    q = EmitirLinhas(q, (const float *)s_vista_tela, z); /* TJ5c: as linhas de depuração, por cima do 3D */
    q = Efeitos_DesenharProfundidade(q, frame, z, m->view_screen); /* o foco (item 43a), antes da neblina */
    q = Efeitos_DesenharNeblina(q, frame, z, m->view_screen);
    q = Efeitos_DesenharNevoa(q, frame, z); /* N25: a névoa que anda, por cima da neblina */
    q = Efeitos_DesenharBloom(q, frame, z);
#ifndef PS2_DESENHO_PS2GL
    q = Fundo_DesenharCamadas(q, frame, z); /* camadas animadas sobre o fundo pre-renderizado (com teste Z) */
    q = TelaFx_Desenhar(q, frame, z); /* os efeitos de tela (07/11): o brilho, a vinheta, o grão, o clarão e o corte */
#endif
    if (m->pausa == PAUSA_CAPTURAR) q = Efeitos_CapturarPausa(q, frame, z); /* a tela sem os textos, para a pausa */
    int foto = m->pausa == PAUSA_FOTO; /* o modo foto (item 52d): sem o HUD; o FPS dos builds de teste fica */
    s_hud_itens = 0;
    if (!foto) q = Inspetor_Desenhar(q, frame, z, INSPETOR_X((int)frame->width), INSPETOR_Y);
#ifndef PS2_DESENHO_PS2GL
    if (!foto) {
        RetratoDoDialogo((int)frame->height);
        q = EmitirCamada2d(q, frame, z); /* o HUD (item 43g), por baixo do fade e do texto */
        s_hud_itens++;
    }
#endif
    q = Sala_DesenharFade(q, frame); /* a troca de sala (item 26b) */
    if (!foto) {
        q = Creditos_Desenhar(q, (int)frame->width, (int)frame->height); /* os créditos por cima do mundo (item 29d) */
        s_hud_itens++;
    }
    /* as barras do doutor e os erros dele (L1 + R1 + Select) e o texto, por cima do 3D */
    q = Doutor_Desenhar(q, frame);
    for (int i = 0; i < MUNDO_TEXTOS; i++) {
        if (foto && i != MUNDO_TEXTO_FPS) continue;
        if (m->textos[i].texto[0]) {
            const MundoTexto *t = &m->textos[i];
            q = t->largura > 0 ? Dialogo_Bloco(q, t->x, t->y, t->largura, t->centro, t->texto, t->r, t->g, t->b)
                               : Texto_Desenhar(q, t->x, t->y, t->texto, t->r, t->g, t->b);
            s_hud_itens += i != MUNDO_TEXTO_FPS;
        }
    }
    if (!foto) {
        q = HudPs2_DesenharMinimapa(q, (int)frame->width, (int)frame->height);
        q = ArsenalRpg2_Desenhar(q, (int)frame->width, (int)frame->height);
        q = Enigma2_Desenhar(q, (int)frame->width, (int)frame->height);
        q = Dialogo_Desenhar(q, (int)frame->width, (int)frame->height); /* o diálogo e a legenda por cima de tudo (item 27c) */
        s_hud_itens++;
    }
    q = draw_finish(q);
#ifdef PS2_DESENHO_VU1
    Vu1_Direto(parte2_ult, (int)(q - parte2_ult));
#endif
    DMATAG_END(tag, (q - p->data) - 1, 0, 0, 0);
    m->ultimo = q - p->data;
    m->tri_ee = tri_ee;
    return m->tri_ee + m->tri_vu1;
}
#endif

/* fora do #ifndef do ps2gl: o TELATEST e o TEXTOTEST do main.c leem a tela em todos os desenhos */
void Tela_Ler(const framebuffer_t *frame, u32 *dst, int x, int y, int w, int h)
{
#ifdef PS2_TELA16
    /* 2 bytes por pixel (R nos bits 0-4, G 5-9, B 10-14): lido no fim do dst e esticado do começo para o fim (cada pixel
     * de 4 bytes cai em cima de pixels de 2 bytes que já foram lidos) */
    u16 *p16 = (u16 *)(dst + w * h / 2);
    ps2_screenshot(p16, frame->address / 64, (unsigned)x, (unsigned)y, (unsigned)w, (unsigned)h, frame->psm);
    for (int i = 0; i < w * h; i++) {
        u32 c = p16[i], r = c & 31, g = (c >> 5) & 31, b = (c >> 10) & 31;
        dst[i] = ((r << 3) | (r >> 2)) | (((g << 3) | (g >> 2)) << 8) | (((b << 3) | (b >> 2)) << 16) | 0x80000000u;
    }
#else
    ps2_screenshot(dst, frame->address / 64, (unsigned)x, (unsigned)y, (unsigned)w, (unsigned)h, frame->psm);
#endif
}

#ifdef PS2_DESENHO_PS2GL
/* no ps2gl o desenho é da biblioteca: o corte pela neblina não entra (NEBLINACORTE SKIP) */
int Mundo_TesteCorteNeblina(Mundo *m, char *msg, int max)
{
    (void)m;
    snprintf(msg, (size_t)max, "no ps2gl o desenho e da biblioteca (sem o corte pela neblina)");
    return -1;
}

/* no ps2gl não há sombra planar (o desenho é da biblioteca): a direção da luz é ignorada */
void Mundo_SombraLuz(float dx, float dy, float dz)
{
    (void)dx;
    (void)dy;
    (void)dz;
}

/* no ps2gl não há reflexo (o desenho é da biblioteca): ps2.reflexo devolve falso */
int Mundo_TexturasNoAnel(void) { return 0; }

/* no ps2gl a biblioteca sobe cada textura (sem a conta das repetidas do HE2) */
int Mundo_TexturasRepetidas(void) { return 0; }

int Mundo_Reflexo(int objeto, int forca)
{
    (void)objeto;
    (void)forca;
    return 0;
}
#endif

static int s_mira_pedida;    /* quadros que ainda faltam lendo (60 depois do último pedido) */
static float s_mira = -1.0f; /* a última distância lida */

float Mundo_Mira(Mundo *m)
{
    (void)m;
    s_mira_pedida = 60;
    return s_mira;
}

void Mundo_LerMira(Mundo *m, const framebuffer_t *frame, const zbuffer_t *z)
{
    if (s_mira_pedida <= 0) return;
    s_mira_pedida--;
    u32 valor;
    if (Efeitos_LerZ(z, (int)frame->width, (int)frame->width / 2, (int)frame->height / 2, &valor)) s_mira = Efeitos_DistanciaDoZ(m->view_screen, valor);
}

/* ------------------------------------------------------------------ os objetos posicionados (item 49a) */

int Mundo_ModeloPorNome(const char *nome)
{
#ifdef PS2_PACOTE_SALAS
    if (Pacote_ModoSala()) return nome ? Pacote_ObjetoPorNome(nome) : -1; /* (lido do disco, se a sala ainda não tem) */
#endif
    for (int k = 0; nome && k < g_ModelosCount && k < MODELOS_MAX; k++)
        if (g_Modelos[k].nome && strcmp(g_Modelos[k].nome, nome) == 0) return k;
    return -1;
}

int Mundo_Parede(const float *a, const float *b)
{
    if (s_n_par >= MUNDO_PAREDES) return -1;
    Caixa *c = &s_par[s_n_par];
    c->rampa = JOG_RAMPA_NADA;
    for (int e = 0; e < 3; e++) {
        c->min[e] = a[e] < b[e] ? a[e] : b[e];
        c->max[e] = a[e] < b[e] ? b[e] : a[e];
        if (!(c->max[e] - c->min[e] > 0.001f)) return -1; /* sem volume (ou NaN) não bloqueia nada */
    }
    s_posicionado = 1;
    s_obj_sujo = 1;
    return s_n_par++;
}

static int Mundo_Paredes(void) { return s_n_par; }

void Mundo_ParedesLimpar(void)
{
    if (s_n_par == 0) return;
    s_n_par = 0;
    s_obj_sujo = 1;
}

int Mundo_ObjetoColocar(int modelo, float x, float y, float z, float yaw, float escala, int colide)
{
#ifdef PS2_PACOTE_SALAS
    if (Pacote_ModoSala() && modelo >= 0 && modelo < g_ModelosCount) Pacote_ObjetoCarregar(modelo); /* (pelo número: do disco) */
#endif
    if (modelo < 0 || modelo >= g_ModelosCount || modelo >= MODELOS_MAX || g_Modelos[modelo].verts <= 0) return -1;
    if (!(escala > 0.0f) || escala > 100.0f) return -1;
    for (int i = 0; i < MUNDO_COLOCADOS; i++)
        if (!s_col[i].usado) {
            s_col[i] = (Colocado){
                .usado = 1, .modelo = modelo, .escondido = 0, .colide = colide ? 1 : 0, .reflexo = 0,
                .x = x, .y = y, .z = z, .yaw = yaw, .escala = escala,
                .dentro = 0, .sem_gi = 0, .abafa_som = 0, .abafa_peso = 0.0f,
                .blinn_ativo = 0, .blinn_forca = 0.0f, .blinn_brilho = 32.0f, .blinn_bump = 0.0f, .blinn_fresnel = 0.55f,
                .blinn_cor = { 1.0f, 1.0f, 1.0f }
            };
            s_cas[i] = (Casca){ 0, 0.0f, 0.0f }; /* F39: o lugar reusado vem sem as cascas do anterior */
            s_posicionado = 1;
            s_obj_sujo = 1;
            return i;
        }
    return -1;
}

/* RV19: o objeto posto é (ou deixa de ser) uma casca vista por dentro: as normais da luz dele apontam para o centro. */
int Mundo_ObjetoPorDentro(int id, int dentro)
{
    if (id < 0 || id >= MUNDO_COLOCADOS || !s_col[id].usado) return 0;
    dentro = dentro ? 1 : 0;
    if (s_col[id].dentro != dentro) {
        s_col[id].dentro = dentro;
        s_obj_sujo = 1;
    }
    return 1;
}

/* Sincroniza caixas acústicas dos objetos colocados (abafa_som = 1 ponderado, 2 = transparente ao som) sem malloc. */
static void Mundo_SincronizarSomCaixas(void)
{
    Vkt_SomLimparObjetos();
    for (int id = 0; id < MUNDO_COLOCADOS; id++) {
        if (!s_col[id].usado || s_col[id].escondido || s_col[id].abafa_som == 0) continue;
        int achou = 0;
        float mn[3] = { 0.0f, 0.0f, 0.0f }, mx[3] = { 0.0f, 0.0f, 0.0f };
        for (int k = 0; k < s_n_ped; k++) {
            if (s_ped[k].colocado != id) continue;
            if (!achou) {
                for (int e = 0; e < 3; e++) { mn[e] = s_ped[k].min[e]; mx[e] = s_ped[k].max[e]; }
                achou = 1;
            } else {
                for (int e = 0; e < 3; e++) {
                    if (s_ped[k].min[e] < mn[e]) mn[e] = s_ped[k].min[e];
                    if (s_ped[k].max[e] > mx[e]) mx[e] = s_ped[k].max[e];
                }
            }
        }
        if (!achou) continue;
        if (s_col[id].abafa_som == 1) {
            float peso = s_col[id].abafa_peso > 0.0f ? s_col[id].abafa_peso : VKT_SOM_ABSORCAO_PADRAO;
            Vkt_SomRegistrarCaixaObjeto(mn, mx, peso, (uint32_t)id);
        } else if (s_col[id].abafa_som == 2) {
            Vkt_SomRegistrarTransparente(mn, mx);
        }
    }
}

/* Controla se o objeto posicionado abafa som na SPU2 (ativo=1) com peso 0.05..0.95 ou é transparente ao som (ativo=0). */
int Mundo_ObjetoAbafaSom(int id, int ativo, float absorcao)
{
    if (id < 0 || id >= MUNDO_COLOCADOS || !s_col[id].usado) return 0;
    if (ativo) {
        if (absorcao <= 0.0f) absorcao = VKT_SOM_ABSORCAO_PADRAO;
        if (absorcao < 0.05f) absorcao = 0.05f;
        if (absorcao > 0.95f) absorcao = 0.95f;
        s_col[id].abafa_som = 1;
        s_col[id].abafa_peso = absorcao;
    } else {
        s_col[id].abafa_som = 2;
        s_col[id].abafa_peso = 0.0f;
    }
    Mundo_SincronizarSomCaixas();
    return 1;
}

/* Controla se o objeto posicionado recebe iluminação indireta GI/PRT SH1 da sala. */
int Mundo_ObjetoGi(int id, int recebe)
{
    int sem = recebe ? 0 : 1;
    if (id < 0 || id >= MUNDO_COLOCADOS || !s_col[id].usado) return 0;
    if (s_col[id].sem_gi != sem) {
        s_col[id].sem_gi = sem;
        s_obj_sujo = 1;
    }
    return 1;
}

/* Configura especular Blinn-Phong + Fresnel + Bump Mapping no espaço tangente para um objeto posicionado. */
int Mundo_ObjetoBlinn(int id, float forca, float brilho, float bump, float sr, float sg, float sb, float fresnel)
{
    if (id < 0 || id >= MUNDO_COLOCADOS || !s_col[id].usado) return 0;
    if (forca < 0.0f) forca = 0.0f;
    if (forca > 2.0f) forca = 2.0f;
    if (brilho < BLINN_SHININESS_MIN) brilho = BLINN_SHININESS_MIN;
    if (brilho > BLINN_SHININESS_MAX) brilho = BLINN_SHININESS_MAX;
    if (bump < 0.0f) bump = 0.0f;
    if (bump > 2.0f) bump = 2.0f;
    if (fresnel < 0.0f) fresnel = 0.0f;
    if (fresnel > 1.0f) fresnel = 1.0f;
    s_col[id].blinn_ativo = (forca > 0.0f || bump > 0.0f) ? 1 : 0;
    s_col[id].blinn_forca = forca;
    s_col[id].blinn_brilho = brilho;
    s_col[id].blinn_bump = bump;
    s_col[id].blinn_fresnel = fresnel;
    s_col[id].blinn_cor[0] = sr;
    s_col[id].blinn_cor[1] = sg;
    s_col[id].blinn_cor[2] = sb;
    s_obj_sujo = 1;
    return 1;
}

int Mundo_ObjetoBlinnDesligar(int id)
{
    if (id < 0 || id >= MUNDO_COLOCADOS || !s_col[id].usado) return 0;
    if (s_col[id].blinn_ativo) {
        s_col[id].blinn_ativo = 0;
        s_obj_sujo = 1;
    }
    return 1;
}

const char *Mundo_ObjetoNormalInfo(int id, int *out_lado)
{
    int w = 0, h = 0;
    const char *fonte = "nenhum";
    if (out_lado) *out_lado = 0;
    if (id < 0 || id >= MUNDO_COLOCADOS || !s_col[id].usado || !s_col[id].blinn_ativo) return "nenhum";
    int mi = s_col[id].modelo;
    if (mi < 0 || mi >= g_ModelosCount) return "procedural";
    const Ps2ModeloIa *mo = &g_Modelos[mi];
    int origem = BlinnBump_OrigemAtual();
    if (origem == BLINN_ORIGEM_PROCEDURAL) return "procedural";
    if ((origem == BLINN_ORIGEM_AUTO || origem == BLINN_ORIGEM_PC) &&
        BlinnBump_BuscarNormal(mo->nome, &w, &h, &fonte)) {
        if (out_lado) *out_lado = w;
        return fonte;
    }
    if ((origem == BLINN_ORIGEM_AUTO || origem == BLINN_ORIGEM_TEXTURA) &&
        mo->tex && mo->clut && mo->tex_lado >= 4) {
        if (out_lado) *out_lado = mo->tex_lado > BLINN_NORMAL_MAX_LADO ? BLINN_NORMAL_MAX_LADO : mo->tex_lado;
        return "textura";
    }
    return "procedural";
}

int Mundo_ObjetoMover(int id, float x, float y, float z, float yaw)
{
    if (id < 0 || id >= MUNDO_COLOCADOS || !s_col[id].usado) return 0;
    s_col[id].x = x;
    s_col[id].y = y;
    s_col[id].z = z;
    s_col[id].yaw = yaw;
    /* DT-508 (08/12): o mover leve. O objeto sem colisão, já montado, sem lightmap nem cascas, é refeito sozinho no
     * lugar novo (os vértices, as normais, a caixa e a matriz dele); o resto do mundo, a octree e a luz assada ficam
     * como estão. Ele passa a ir pela lista de triângulos (sem a faixa, o LOD e o lote pronto, que guardam cópias do
     * lugar antigo) e a cor pintada pelas lâmpadas fica a do lugar em que foi montado. Antes, toda chamada refazia os
     * objetos todos (a arma na mão do Raveltown: 2 a 8 fps). */
    if (!s_obj_sujo && s_posicionado && !s_col[id].colide && !s_col[id].escondido && s_cas[id].n <= 0 && s_mnrm) {
        for (int k = 0; k < s_n_ped; k++) {
            Pedaco *pd = &s_ped[k];
            if (pd->colocado != id) continue;
            const Ps2ModeloIa *mo = &g_Modelos[pd->modelo];
            if (s_lm_ped[k] || pd->verts != mo->verts || pd->verts <= 0) break;
            Quadro_Esperar(); /* (os vértices vão por referência na cadeia em voo) */
            float esc = s_col[id].escala, cy = cosf(yaw), sy = sinf(yaw);
            VECTOR *p = s_mpos + pd->inicio;
            for (int v = 0; v < pd->verts; v++) {
                float px = mo->pos[v * 3] * esc, py = mo->pos[v * 3 + 1] * esc, pz = mo->pos[v * 3 + 2] * esc;
                p[v][0] = px * cy + pz * sy + x;
                p[v][1] = py + y;
                p[v][2] = -px * sy + pz * cy + z;
                for (int e = 0; e < 3; e++) {
                    if (v == 0 || p[v][e] < pd->min[e]) pd->min[e] = p[v][e];
                    if (v == 0 || p[v][e] > pd->max[e]) pd->max[e] = p[v][e];
                }
            }
            const float mm[16] = { cy * esc, 0, -sy * esc, 0, 0, esc, 0, 0, sy * esc, 0, cy * esc, 0, x, y, z, 1 };
            memcpy(pd->mundo, mm, sizeof mm);
            NormaisPedaco(pd, s_mnrm + pd->inicio, (const float *)p, pd->verts);
            pd->fx_n = 0;
            pd->pronto = 0;
            for (int l = 0; l < LOD_NIVEIS; l++) {
                pd->lod_n[l] = 0;
                pd->luz_g[l] = -1; /* a luz do jogo refaz as cores dele */
#ifdef PS2_DESENHO_VU1
                s_lv_lod[k][l] = 0; /* RV19: a luz viva não devolve a faixa nem o LOD do lugar antigo */
#endif
            }
#ifdef PS2_DESENHO_VU1
            s_lv_fx[k] = 0;
            s_lv_pronto[k] = 0;
            if (s_lv_ped[k]) s_lv_versao = s_lv_pv[k] = -1; /* (na luz viva: a cor dele no lugar novo, no próximo quadro) */
#endif
            return 1;
        }
    }
    s_obj_sujo = 1;
    return 1;
}

int Mundo_ObjetoTirar(int id)
{
    if (id < 0 || id >= MUNDO_COLOCADOS || !s_col[id].usado) return 0;
    s_col[id].usado = 0;
    s_obj_sujo = 1;
    return 1;
}

int Mundo_ObjetoQuebrar(int id, int vidro)
{
    if (id < 0 || id >= MUNDO_COLOCADOS || !s_col[id].usado || s_col[id].escondido) return 0;
    const Colocado *c = &s_col[id];
    const Ps2ModeloIa *mo = c->modelo >= 0 && c->modelo < g_ModelosCount ? &g_Modelos[c->modelo] : 0;
    if (!mo || mo->verts <= 0) return 0;
    /* a caixa do modelo (uma vez, na quebra), o centro girado com o objeto e a cor média dos vértices */
    float mn[3] = { 1e9f, 1e9f, 1e9f }, mx[3] = { -1e9f, -1e9f, -1e9f }, cor[3] = { 0, 0, 0 };
    for (int v = 0; v < mo->verts; v++)
        for (int e = 0; e < 3; e++) {
            float q = mo->pos[v * 3 + e];
            if (q < mn[e]) mn[e] = q;
            if (q > mx[e]) mx[e] = q;
            cor[e] += mo->cor[v * 3 + e];
        }
    float cx = (mn[0] + mx[0]) * 0.5f * c->escala, cy = (mn[1] + mx[1]) * 0.5f * c->escala, cz = (mn[2] + mx[2]) * 0.5f * c->escala;
    float co = cosf(c->yaw), se = sinf(c->yaw), raio = 0.0f;
    for (int e = 0; e < 3; e++) {
        float t = (mx[e] - mn[e]) * 0.5f * c->escala;
        if (t > raio) raio = t;
        cor[e] /= (float)mo->verts;
    }
    Mundo_ObjetoEsconder(id, 1); /* some do desenho e das caixas do jogador na montagem do quadro seguinte */
    return Pedacos_Quebrar(cx * co + cz * se + c->x, cy + c->y, -cx * se + cz * co + c->z, raio, c->y, cor[0], cor[1], cor[2], vidro);
}

int Mundo_JogadorMembro(Mundo *m, int osso)
{
    int n = Personagem_SoltarMembro(osso);
#ifdef PS2_DESENHO_VU1
    /* o skin da VU1 parte dos dados de ligação: refeitos inteiros e, em cada triângulo do membro, os 3 vértices iguais ao
     * 1º (o mesmo lugar e os mesmos ossos e pesos: a VU1 tira o mesmo ponto, área zero) */
    if (s_skin_vu) {
        for (int i = 0; i < m->n_j; i++) {
            s_jbind[i][0] = g_PersIa.pos[i * 3];
            s_jbind[i][1] = g_PersIa.pos[i * 3 + 1];
            s_jbind[i][2] = g_PersIa.pos[i * 3 + 2];
            s_jbind[i][3] = 1.0f;
        }
        Personagem_DadosSkin(s_jskin, VU1_PALETA);
        const unsigned short *t;
        int k = Personagem_MembroSolto(&t);
        for (int j = 0; j < k; j++) {
            int v = t[j] * 3;
            for (int c = 1; c < 3; c++) {
                memcpy(s_jbind[v + c], s_jbind[v], sizeof(VECTOR));
                memcpy(s_jskin[v + c], s_jskin[v], sizeof s_jskin[0]);
            }
        }
    }
#endif
    /* o pedaço sai da junta do osso, do tamanho e na cor média do membro */
    float mn[3], mx[3], cor[3], pe[3] = { m->jog.x, m->jog.y, m->jog.z }, junta[3];
    if (n > 0 && Personagem_MembroCaixa(mn, mx, cor) && Personagem_OssoMundo(&m->pers, osso, pe, junta)) {
        float tam = 0.0f;
        for (int e = 0; e < 3; e++)
            if (mx[e] - mn[e] > tam) tam = mx[e] - mn[e];
        Pedacos_SoltarMembro(osso, junta[0], junta[1], junta[2], tam * 0.5f, m->jog.y, cor[0], cor[1], cor[2]);
    }
    return n;
}

int Mundo_ObjetosPosicionados(void) { return s_posicionado; }

void Mundo_ObjetosSoltar(void)
{
    for (int i = 0; i < MUNDO_COLOCADOS; i++)
        if (s_col[i].usado) return;
    if (s_posicionado) {
        s_posicionado = 0;
        s_obj_sujo = 1;
    }
}

int Mundo_ObjetoInfo(int id, int *modelo, float *pos, float *yaw)
{
    if (id < 0 || id >= MUNDO_COLOCADOS || !s_col[id].usado) return 0;
    if (modelo) *modelo = s_col[id].modelo;
    if (pos) {
        pos[0] = s_col[id].x;
        pos[1] = s_col[id].y;
        pos[2] = s_col[id].z;
    }
    if (yaw) *yaw = s_col[id].yaw;
    return 1;
}

int Mundo_ObjetoDobradica(int id, int lado, float *h)
{
    if (id < 0 || id >= MUNDO_COLOCADOS || !s_col[id].usado || !h) return 0;
    const Ps2ModeloIa *mo = &g_Modelos[s_col[id].modelo];
    if (mo->verts <= 0) return 0;
    float x0 = 1e9f, x1 = -1e9f, z0 = 1e9f, z1 = -1e9f, e = s_col[id].escala;
    for (int v = 0; v < mo->verts; v++) {
        float x = mo->pos[v * 3], z = mo->pos[v * 3 + 2];
        if (x < x0) x0 = x;
        if (x > x1) x1 = x;
        if (z < z0) z0 = z;
        if (z > z1) z1 = z;
    }
    /* a mesma regra do PS1 (AcoesObjeto.DobradicaLocal): a ponta do lado mais comprido, no meio da grossura */
    if (x1 - x0 >= z1 - z0) {
        h[0] = (lado > 0 ? x1 : x0) * e;
        h[2] = (z0 + z1) * 0.5f * e;
    } else {
        h[0] = (x0 + x1) * 0.5f * e;
        h[2] = (lado > 0 ? z1 : z0) * e;
    }
    h[1] = 0.0f;
    return 1;
}

int Mundo_ObjetoEsconder(int id, int esconder)
{
    if (id < 0 || id >= MUNDO_COLOCADOS || !s_col[id].usado) return 0;
    if (s_col[id].escondido != (esconder ? 1 : 0)) {
        s_col[id].escondido = esconder ? 1 : 0;
        s_obj_sujo = 1;
    }
    return 1;
}

void Mundo_ObjetosLimpar(void)
{
    if (!s_posicionado) return; /* o mundo de teste (a fila) fica como está */
    memset(s_col, 0, sizeof s_col);
    Vkt_SomLimpar();
    s_n_par = 0;
    s_obj_sujo = 1;
}

void Mundo_SalaComecar(void)
{
#ifdef PS2_PACOTE_SALAS
    if (!Pacote_ModoSala()) return;
    Quadro_Esperar(); /* DT-303: a cadeia em voo ainda lê os pedaços e as texturas da sala que sai */
    s_n_ped = 0;      /* nada da sala de antes é desenhado até a nova ser montada (o MontarObjetos do quadro seguinte) */
    s_obj_sujo = 1;
#ifndef PS2_DESENHO_PS2GL
    memset(s_mtex, 0, sizeof s_mtex);
    s_vsala_uso = s_vsala_falhas = s_vsala_texturas = 0;
    s_tex_repetidas = 0;
    s_sala_relatar = 1;
#endif
    Pacote_SalaComecar();
#endif
}

int Mundo_SalaRelatorio(char *msg, int max)
{
#if defined(PS2_PACOTE_SALAS) && !defined(PS2_DESENHO_PS2GL)
    if (!s_sala_relatar || !Pacote_ModoSala()) return 0;
    s_sala_relatar = 0;
    int lidos, falhas, uso, pico, cap;
    Pacote_SalaInfo(&lidos, &falhas, &uso, &pico, &cap);
    const char *sala = Sala_Atual();
    int lotes_recusados = 0, lotes = 0;
#ifdef PS2_DESENHO_VU1
    lotes = Mundo_LotesProntos(&lotes_recusados);
#endif
    int viz_ped, viz_prontos, viz_usados; /* HE2 etapa 3: os objetos desta sala que vieram do buffer vizinho */
    Pacote_VizinhaInfo(&viz_ped, &viz_prontos, &viz_usados);
    snprintf(msg, (size_t)max,
             "%s sala %s: %d objeto(s) lido(s) do disco (%d falha(s)), RAM %d de %d KB (pico %d), %d textura(s) na VRAM e %d repetida(s), VRAM %d de %d KB "
             "(pico %d, %d sem lugar), %d pedaco(s), lotes prontos %d conferidos e %d recusados; %d do buffer vizinho (%d pedidos e %d prontos desde o boot), troca direta %d",
             falhas == 0 && s_vsala_falhas == 0 && lidos > 0 && lotes_recusados == 0 ? "OK" : "FAIL", sala ? sala : "?", lidos, falhas, uso / 1024,
             cap / 1024, pico / 1024, s_vsala_texturas, s_tex_repetidas, s_vsala_uso / 256, VRAM_SALA_KB, s_vsala_pico / 256, s_vsala_falhas, s_n_ped,
             lotes, lotes_recusados, viz_usados, viz_ped, viz_prontos, Sala_TrocaDireta());
    return 1;
#else
    (void)msg;
    (void)max;
    return 0;
#endif
}

#ifdef PS2_DESENHO_VU1
/* RV19: a luz viva nos vértices dos pedaços que ela alcança (e a cor assada de volta nos que ela deixou). Só roda quando
 * alguma luz mudou (LuzViva_Versao) ou ficou pedaço para trás no passo anterior; o lightmap (F54) fica de fora. O que a
 * luz deixou volta na hora (é só a conversão da cor assada); a pintura para no teto do passo e segue no próximo, do 1º
 * pedaço que ficou de fora, com a luz como estiver lá: um pedaço atrasa 1 ou 2 quadros e o passo não cresce com o setor. */
static void LuzVivaAplicar(Mundo *m)
{
    int versao = LuzViva_Versao();
    s_lv_ticks = 0;
    s_lv_passo = 0;
    if ((versao == s_lv_versao && !s_lv_pend) || !s_mnrm || s_lv_sem) return;
    int acesas = LuzViva_Ativas(), esperou = 0;
    if (acesas && s_lv_cor_cap < m->n_modelos) {
        s_obj_sujo = 1; /* a 1ª luz viva chegou depois da montagem: monta de novo, com a cor em float (uma vez) */
        return;
    }
    s_lv_versao = versao;
    u32 t0 = cpu_ticks();
    int tocados = 0, verts = 0, adiado = -1;
    if (s_lv_prox >= s_n_ped) s_lv_prox = 0;
    for (int i = 0, k = s_lv_prox; i < s_n_ped; i++, k = k + 1 < s_n_ped ? k + 1 : 0) {
        Pedaco *pd = &s_ped[k];
        if (pd->verts <= 0 || s_lm_ped[k]) continue;
        int toca = acesas && LuzViva_TocaCaixa(pd->min, pd->max);
        if (!toca && !s_lv_ped[k]) continue;
        if (toca) {
            tocados++;
            verts += pd->verts;
            if (s_lv_ped[k] && s_lv_pv[k] == versao) continue; /* (já está com a luz de agora) */
            if (s_lv_passo > 0 && s_lv_passo + pd->verts > LUZ_VIVA_VERTS_PASSO) {
                if (adiado < 0) adiado = k; /* o teto do passo: este fica para o próximo, que começa nele */
                continue;
            }
        }
        if (!esperou) {
            Quadro_Esperar(); /* (as cores vão por referência na cadeia em voo) */
            esperou = 1;
        }
        const VECTOR *cor = s_mcor + pd->inicio;
        u32(*ci)[4] = s_mcor_i + pd->inicio;
        if (!toca) {
            /* a luz saiu: a cor assada, a faixa, os LODs e o lote pronto de volta */
            CoresInteiras(ci, cor, pd->verts);
            pd->fx_n = s_lv_fx[k];
            pd->pronto = s_lv_pronto[k];
            for (int l = 0; l < LOD_NIVEIS; l++) {
                pd->lod_n[l] = s_lv_lod[k][l];
                pd->luz_g[l] = -1;
            }
            s_lv_ped[k] = 0;
            continue;
        }
        if (!s_lv_ped[k]) {
            s_lv_fx[k] = pd->fx_n;
            s_lv_pronto[k] = (unsigned char)pd->pronto;
            pd->fx_n = 0;
            pd->pronto = 0;
            for (int l = 0; l < LOD_NIVEIS; l++) {
                s_lv_lod[k][l] = pd->lod_n[l];
                pd->lod_n[l] = 0;
            }
            s_lv_ped[k] = 1;
        }
        LuzViva_Pintar((unsigned int *)ci, (float *)(s_lv_cor + pd->inicio), (const float *)cor, (const float *)(s_mpos + pd->inicio),
                       (const float *)(s_mnrm + pd->inicio), pd->verts);
        pd->luz_g[0] = -1; /* (o recorte do EE refaz a cor dele na luz do jogo a partir do s_lv_cor: LuzPedaco) */
        s_lv_pv[k] = versao;
        s_lv_passo += pd->verts;
    }
    s_lv_tocados = tocados;
    s_lv_verts = verts;
    s_lv_pend = adiado >= 0;
    s_lv_prox = adiado >= 0 ? adiado : 0;
    s_lv_ticks = cpu_ticks() - t0;
}
#endif

/* RV19: quantos pedaços e vértices a luz viva alcança (na última mudança), quantos vértices ela pintou neste passo (até
 * o teto, LUZ_VIVA_VERTS_PASSO) e o tempo da pintura, em microssegundos (o custo dela, para o ps2.luzes_vivas) */
void Mundo_LuzVivaConta(int *pedacos, int *verts, int *passo, int *us)
{
#ifdef PS2_DESENHO_VU1
    *pedacos = s_lv_tocados;
    *verts = s_lv_verts;
    *passo = s_lv_passo;
    *us = (int)(s_lv_ticks / 295u);
#else
    *pedacos = *verts = *passo = *us = 0;
#endif
}

int Mundo_ObjetosAtualizar(Mundo *m)
{
    if (LuzAssada_Versao() != s_luz_assada_versao || Vkt_PrtVersao() != s_prt_versao || BlinnBump_Versao() != s_blinn_versao) s_obj_sujo = 1; /* lâmpadas, PRT ou Blinn-Phong mudaram */
    int r = 0;
    if (s_obj_sujo) r = MontarObjetos(m) ? 1 : -1;
#ifdef PS2_DESENHO_VU1
    if (s_refl_tex >= 0 && Reflexo_Versao() != s_refl_versao) {
        Enviar(Reflexo_Textura(), REFLEXO_TEX_LADO, REFLEXO_TEX_LADO, GS_PSM_32, s_refl_tex, REFLEXO_TEX_LADO);
        s_refl_versao = Reflexo_Versao();
    }
    LuzVivaAplicar(m);
#endif
    return r;
}

int Mundo_ObjetosFaltaram(void) { return s_obj_faltou; }

int Mundo_ObjetosPostos(void) { return s_posicionado; }

int Mundo_ObjetosContar(void)
{
    int n = 0;
    for (int i = 0; i < MUNDO_COLOCADOS; i++) n += s_col[i].usado != 0;
    return n;
}

/* o robô de QA (item 52a): o corpo do jogador (RAIO x ALTURA em volta dos pés, jogador.h) contra as caixas de colisão */
static int RoboConferir(const Caixa *c, int n, float x0, float z0, float x, float y, float z, float chao)
{
    int r = 0;
    for (int k = 0; k < n; k++) {
        const Caixa *b = &c[k];
        /* só a caixa na altura do corpo (a regra do jogador.c: os pés abaixo do topo menos 1 cm e a cabeça acima da base) */
        if (!(y < b->max[1] - 0.01f && y + JOG_ALTURA > b->min[1])) continue;
        /* dentro: o corpo passa da face mais de 2 cm nos dois eixos do chão */
        float px = fminf(x + JOG_RAIO, b->max[0]) - fmaxf(x - JOG_RAIO, b->min[0]);
        float pz = fminf(z + JOG_RAIO, b->max[2]) - fmaxf(z - JOG_RAIO, b->min[2]);
        if (px > 0.02f && pz > 0.02f) r |= 2;
        /* atravessou: o caminho do centro neste passo, (x0, z0) -> (x, z), corta o miolo da caixa (1 cm para dentro) */
        float lo[2] = { b->min[0] + 0.01f, b->min[2] + 0.01f }, hi[2] = { b->max[0] - 0.01f, b->max[2] - 0.01f };
        float p[2] = { x0, z0 }, d[2] = { x - x0, z - z0 }, t0 = 0.0f, t1 = 1.0f;
        int corta = lo[0] < hi[0] && lo[1] < hi[1];
        for (int e = 0; e < 2 && corta; e++) {
            if (fabsf(d[e]) < 1e-9f) {
                if (p[e] < lo[e] || p[e] > hi[e]) corta = 0;
                continue;
            }
            float u = (lo[e] - p[e]) / d[e], v = (hi[e] - p[e]) / d[e];
            if (u > v) {
                float t = u;
                u = v;
                v = t;
            }
            if (u > t0) t0 = u;
            if (v < t1) t1 = v;
            if (t0 > t1) corta = 0;
        }
        if (corta) r |= 1;
    }
    if (y < chao - 1.0f) r |= 4; /* caiu do mapa: 1 m abaixo do chão */
    return r;
}

static float RoboChao(float x, float z) { return Terreno_Existe() ? Terreno_Altura(x, z) : 0.0f; }

int Mundo_RoboConferir(const Mundo *m, float x0, float z0)
{
    return RoboConferir(m->caixas, m->n_caixas, x0, z0, m->jog.x, m->jog.y, m->jog.z, RoboChao(m->jog.x, m->jog.z));
}

int Mundo_RoboEntidades(const Mundo *m, int *total)
{
    int ruins = 0;
    *total = 0;
    for (int k = 0; k < ENT_MAX; k++) {
        const Entidade *e = Ent_Pegar(k);
        if (!e || e->estado == EST_MORTO) continue;
        (*total)++;
        /* a entidade parada no lugar dela: o mesmo corpo do jogador (dentro de uma caixa ou abaixo do chão = ruim) */
        ruins += RoboConferir(m->caixas, m->n_caixas, e->pos[0], e->pos[2], e->pos[0], e->pos[1], e->pos[2], RoboChao(e->pos[0], e->pos[2])) != 0;
    }
    return ruins;
}

int Mundo_TesteRobo(char *msg, int max)
{
    /* uma parede de 10 cm (x de 1,0 a 1,1, 2 m de alto); o jogador anda contra ela 60 quadros pelo Jogador_Passo do jogo */
    const Caixa parede = { { 1.0f, 0.0f, -1.0f }, { 1.1f, 2.0f, 1.0f }, JOG_RAMPA_NADA };
    Jogador j;
    Jogador_Iniciar(&j, 0.0f, 0.0f, 0.0f);
    int andando = 0;
    for (int q = 0; q < 60; q++) {
        float x0 = j.x, z0 = j.z;
        Jogador_Passo(&j, &parede, 1, 1.0f, 0.0f, 0);
        andando |= RoboConferir(&parede, 1, x0, z0, j.x, j.y, j.z, 0.0f);
    }
    int encostou = fabsf(j.x - (1.0f - JOG_RAIO)) < 0.01f;
    int salto = RoboConferir(&parede, 1, 0.5f, 0.0f, 1.6f, 0.0f, 0.0f, 0.0f);     /* pulou a parede de um quadro para o outro */
    int dentro = RoboConferir(&parede, 1, 1.05f, 0.0f, 1.05f, 0.0f, 0.0f, 0.0f);  /* parado dentro dela */
    int caiu = RoboConferir(&parede, 1, 5.0f, 0.0f, 5.0f, -2.0f, 0.0f, 0.0f);     /* 2 m abaixo do chão */
    int topo = RoboConferir(&parede, 1, 1.05f, 0.0f, 1.05f, 2.0f, 0.0f, 0.0f);    /* de pé em cima dela */
    int ok = andando == 0 && encostou && (salto & 1) && (dentro & 2) && caiu == 4 && topo == 0;
    snprintf(msg, (size_t)max, "andando contra a parede %d (0) e encostado em x=%.2f (0,70); o salto por cima %d (1), dentro %d (2), caiu %d (4), em cima %d (0)",
             andando, (double)j.x, salto & 1, dentro & 2, caiu, topo);
    return ok;
}
void Mundo_AtoresDesenhados(int *vu1, int *ee) { *vu1 = s_atores_vu; *ee = s_atores_ee; }

int Mundo_AtoresComPaleta(void) { return s_atores_pal; }

int Mundo_PaletaJogador(int k)
{
#ifdef PS2_DESENHO_PS2GL
    /* DT-234: no ps2gl a textura do jogador é refeita com a CLUT da variação (só quando ela muda) */
    int n = Mundo_PaletasJogador();
    if (k == 0 && n == 0) return 1;
    if (k < 0 || k >= n) return 0;
    if (k != s_jpal && !Gl_PaletaJogador(g_PersIa.paletas + 256 * k)) return 0;
    s_jpal = k;
    return 1;
#else
    if (k == 0 && s_jpal_n == 0) return 1;
    if (k < 0 || k >= s_jpal_n) return 0;
    memcpy(s_jped.tex0, s_jtex0v[k], sizeof s_jped.tex0);
    s_jpal = k;
    return 1;
#endif
}

#ifdef PS2_DESENHO_PS2GL
int Mundo_PaletasJogador(void) { return Gl_TemTexturaJogador() && g_PersIa.paletas_n >= 2 ? g_PersIa.paletas_n : 0; }
#else
int Mundo_PaletasJogador(void) { return s_jpal_n; }
#endif

int Mundo_PaletasAtor(int t) { return t >= 0 && t < ATORES_MAX && s_atipo[t].pronto ? s_atipo[t].pal_n : 0; }

/* ------------------------------------------------------------------ o som atrás da parede (item 52b) */

/* o segmento p0 + t·d (t de 0 a 1) corta a caixa? (as faixas de cada eixo) */
static int SegmentoCaixa(const float *p0, const float *d, const Caixa *c)
{
    float t0 = 0.0f, t1 = 1.0f;
    for (int e = 0; e < 3; e++) {
        if (fabsf(d[e]) < 1e-9f) {
            if (p0[e] < c->min[e] || p0[e] > c->max[e]) return 0;
            continue;
        }
        float a = (c->min[e] - p0[e]) / d[e], b = (c->max[e] - p0[e]) / d[e];
        if (a > b) {
            float t = a;
            a = b;
            b = t;
        }
        if (a > t0) t0 = a;
        if (b < t1) t1 = b;
        if (t0 > t1) return 0;
    }
    return 1;
}

static int SomDentro(const float *p, const Caixa *c)
{
    return p[0] >= c->min[0] && p[0] <= c->max[0] && p[1] >= c->min[1] && p[1] <= c->max[1] && p[2] >= c->min[2] && p[2] <= c->max[2];
}

int Mundo_Linha(const float *de, const float *ate)
{
    if (!s_oct.caixas || s_oct.n_caixas <= 0) return 1;
    float mn[3], mx[3], d[3];
    for (int e = 0; e < 3; e++) {
        mn[e] = de[e] < ate[e] ? de[e] : ate[e];
        mx[e] = de[e] < ate[e] ? ate[e] : de[e];
        d[e] = ate[e] - de[e];
    }
    static int idx[JOG_CAIXAS_MAX];
    int n;
    if (s_oct.pronta) n = Octree_Consultar(&s_oct, mn, mx, idx, JOG_CAIXAS_MAX);
    else {
        n = s_oct.n_caixas < JOG_CAIXAS_MAX ? s_oct.n_caixas : JOG_CAIXAS_MAX;
        for (int k = 0; k < n; k++) idx[k] = k;
    }
    for (int k = 0; k < n; k++) {
        const Caixa *c = &s_oct.caixas[idx[k]];
        if (SomDentro(de, c) || SomDentro(ate, c)) continue;
        if (SegmentoCaixa(de, d, c)) return 0;
    }
    return 1;
}

float Mundo_LinhaSom(const float *de, const float *ate, int *out_paredes)
{
    int p_ex = 0;
    float ganho = Vkt_SomAvaliarLinha(de, ate, &p_ex);
    int p_oct = 0;
    if (s_oct.caixas && s_oct.n_caixas > 0) {
        float mn[3], mx[3], d[3];
        for (int e = 0; e < 3; e++) {
            mn[e] = de[e] < ate[e] ? de[e] : ate[e];
            mx[e] = de[e] < ate[e] ? ate[e] : de[e];
            d[e] = ate[e] - de[e];
        }
        static int idx[JOG_CAIXAS_MAX];
        int n;
        if (s_oct.pronta) n = Octree_Consultar(&s_oct, mn, mx, idx, JOG_CAIXAS_MAX);
        else {
            n = s_oct.n_caixas < JOG_CAIXAS_MAX ? s_oct.n_caixas : JOG_CAIXAS_MAX;
            for (int k = 0; k < n; k++) idx[k] = k;
        }
        for (int k = 0; k < n; k++) {
            const Caixa *c = &s_oct.caixas[idx[k]];
            if (SomDentro(de, c) || SomDentro(ate, c)) continue;
            if (Vkt_SomQuantasTransparentes() > 0 && Vkt_SomCaixaTransparente(c->min, c->max)) continue;
            if (Vkt_SomCaixaJaRegistrada(c->min, c->max)) continue;
            if (!SegmentoCaixa(de, d, c)) continue;
            ganho *= SOM_ABAFADO;
            p_oct++;
            if (ganho < VKT_SOM_GANHO_MIN) ganho = VKT_SOM_GANHO_MIN;
            break; /* paredes da octree sem peso explícito aplicam 1 atenuação padrão */
        }
    }
    if (out_paredes) *out_paredes = p_ex + p_oct;
    return ganho < VKT_SOM_GANHO_MIN ? VKT_SOM_GANHO_MIN : (ganho > 1.0f ? 1.0f : ganho);
}

/* o raio contra uma caixa: guarda em *melhor a entrada mais perto (e a normal da face) */
static void RaioCaixa(const float *de, const float *dir, float max, const Caixa *c, float *melhor, float *normal)
{
    if (SomDentro(de, c)) return;
    float t0 = 0.0f, t1 = max;
    int eixo = -1;
    for (int e = 0; e < 3; e++) {
        if (fabsf(dir[e]) < 1e-9f) {
            if (de[e] < c->min[e] || de[e] > c->max[e]) return;
            continue;
        }
        float a = (c->min[e] - de[e]) / dir[e], b = (c->max[e] - de[e]) / dir[e];
        if (a > b) {
            float x = a;
            a = b;
            b = x;
        }
        if (a > t0) {
            t0 = a;
            eixo = e;
        }
        if (b < t1) t1 = b;
        if (t0 > t1) return;
    }
    if (eixo < 0 || (*melhor >= 0.0f && t0 >= *melhor)) return;
    *melhor = t0;
    if (normal) {
        normal[0] = normal[1] = normal[2] = 0.0f;
        normal[eixo] = dir[eixo] > 0.0f ? -1.0f : 1.0f;
    }
}

float Mundo_Raio(const float *de, const float *dir, float max, float *normal)
{
    /* a lanterna (07/11): a 1ª caixa do mundo no raio, com a normal da face de entrada (o Mundo_Linha só diz se há algo e
     * pula as caixas com uma das pontas dentro). A caixa com a origem dentro não conta (o jogador encostado). TJ5b: as
     * paredes do ps2.parede contam já no quadro em que entram (a octree só as junta na próxima montagem) */
    float melhor = -1.0f;
    for (int k = 0; k < s_n_par; k++) RaioCaixa(de, dir, max, &s_par[k], &melhor, normal);
    if (!s_oct.caixas || s_oct.n_caixas <= 0) return melhor;
    float mn[3], mx[3];
    for (int e = 0; e < 3; e++) {
        float a = de[e], b = de[e] + dir[e] * max;
        mn[e] = a < b ? a : b;
        mx[e] = a < b ? b : a;
    }
    static int idx[JOG_CAIXAS_MAX];
    int n;
    if (s_oct.pronta) n = Octree_Consultar(&s_oct, mn, mx, idx, JOG_CAIXAS_MAX);
    else {
        n = s_oct.n_caixas < JOG_CAIXAS_MAX ? s_oct.n_caixas : JOG_CAIXAS_MAX;
        for (int k = 0; k < n; k++) idx[k] = k;
    }
    for (int k = 0; k < n; k++) RaioCaixa(de, dir, max, &s_oct.caixas[idx[k]], &melhor, normal);
    return melhor;
}

/* ------------------------------------------------------------------ TJ5c: as linhas de depuração */
static float s_lin[MUNDO_LINHAS][6];
static u32 s_lin_cor[MUNDO_LINHAS];
static int s_n_lin, s_dep_caixas;

int Mundo_Linha3d(const float *a, const float *b, int r, int g, int bl)
{
    if (s_n_lin >= MUNDO_LINHAS) return 0;
    for (int e = 0; e < 3; e++) {
        s_lin[s_n_lin][e] = a[e];
        s_lin[s_n_lin][3 + e] = b[e];
    }
    s_lin_cor[s_n_lin++] = (u32)(r & 0xFF) | ((u32)(g & 0xFF) << 8) | ((u32)(bl & 0xFF) << 16);
    return 1;
}

int Mundo_Caixa3d(const float *mn, const float *mx, int r, int g, int bl)
{
    /* os 8 cantos (bit 0 = x, 1 = y, 2 = z do máximo) e as 12 arestas: os pares que diferem num bit só */
    float c[8][3];
    for (int k = 0; k < 8; k++) {
        c[k][0] = (k & 1) ? mx[0] : mn[0];
        c[k][1] = (k & 2) ? mx[1] : mn[1];
        c[k][2] = (k & 4) ? mx[2] : mn[2];
    }
    int ok = 1;
    for (int k = 0; k < 8; k++)
        for (int bit = 1; bit < 8; bit <<= 1)
            if (!(k & bit)) ok &= Mundo_Linha3d(c[k], c[k | bit], r, g, bl);
    return ok;
}

void Mundo_DepurarCaixas(int ligar) { s_dep_caixas = ligar != 0; }

int Mundo_RecortarLinha(float *a, float *b)
{
    /* Liang-Barsky nos 5 planos (w >= 0,01; x <= 1,9w; -x <= 1,9w; y <= 1,9w; -y <= 1,9w): cada um é c(t) >= 0, linear em t */
    float t0 = 0.0f, t1 = 1.0f;
    float ca[5] = { a[3] - 0.01f, 1.9f * a[3] - a[0], 1.9f * a[3] + a[0], 1.9f * a[3] - a[1], 1.9f * a[3] + a[1] };
    float cb[5] = { b[3] - 0.01f, 1.9f * b[3] - b[0], 1.9f * b[3] + b[0], 1.9f * b[3] - b[1], 1.9f * b[3] + b[1] };
    for (int p = 0; p < 5; p++) {
        if (ca[p] < 0.0f && cb[p] < 0.0f) return 0;
        if (ca[p] >= 0.0f && cb[p] >= 0.0f) continue;
        float t = ca[p] / (ca[p] - cb[p]);
        if (ca[p] < 0.0f) {
            if (t > t0) t0 = t;
        } else if (t < t1) t1 = t;
    }
    if (t0 > t1) return 0;
    float na[4], nb[4];
    for (int e = 0; e < 4; e++) {
        na[e] = a[e] + (b[e] - a[e]) * t0;
        nb[e] = a[e] + (b[e] - a[e]) * t1;
    }
    memcpy(a, na, sizeof na);
    memcpy(b, nb, sizeof nb);
    return 1;
}

static u32 LinhaFtoi4(float v) { return (u32)(s32)(v * 16.0f); }

/* as linhas do quadro (e as caixas de colisão, com o depurar ligado), por cima do 3D e sem o Z; a lista se esvazia */
static qword_t *EmitirLinhas(qword_t *q, const float *vs, zbuffer_t *z)
{
    if (s_dep_caixas)
        for (int k = 0; k < s_oct.n_caixas && s_n_lin + 12 <= MUNDO_LINHAS; k++)
            Mundo_Caixa3d(s_oct.caixas[k].min, s_oct.caixas[k].max, 40, 220, 40);
    if (s_n_lin == 0) return q;
    q = draw_disable_tests(q, 0, z);
    qword_t *tag = q++;
    int n = 0;
    for (int k = 0; k < s_n_lin; k++) {
        float h[2][4];
        for (int p = 0; p < 2; p++)
            for (int e = 0; e < 4; e++)
                h[p][e] = vs[e] * s_lin[k][3 * p] + vs[4 + e] * s_lin[k][3 * p + 1] + vs[8 + e] * s_lin[k][3 * p + 2] + vs[12 + e];
        if (!Mundo_RecortarLinha(h[0], h[1])) continue;
        for (int p = 0; p < 2; p++) {
            float w = 1.0f / h[p][3];
            q->sw[0] = (s32)(s_lin_cor[k] & 0xFF);
            q->sw[1] = (s32)((s_lin_cor[k] >> 8) & 0xFF);
            q->sw[2] = (s32)((s_lin_cor[k] >> 16) & 0xFF);
            q->sw[3] = 0x80;
            q++;
            q->sw[0] = (s32)LinhaFtoi4(h[p][0] * w * 2048.0f + 2048.0f);
            q->sw[1] = (s32)LinhaFtoi4(h[p][1] * w * -2048.0f + 2048.0f);
            q->sw[2] = 0;
            q->sw[3] = 0;
            q++;
        }
        n++;
    }
    s_n_lin = 0;
    if (n == 0) {
        q = tag; /* nenhuma na tela: tira a tag e volta os testes */
        return draw_enable_tests(q, 0, z);
    }
    PACK_GIFTAG(tag, GIF_SET_TAG(2 * n, 1, 1, GIF_SET_PRIM(GS_PRIM_LINE, 0, 0, 0, 0, 0, 0, 0, 0), GIF_FLG_PACKED, 2),
                (u64)GIF_REG_RGBAQ | ((u64)GIF_REG_XYZ2 << 4));
    return draw_enable_tests(q, 0, z);
}

int Mundo_TesteLinhas(char *msg, int max)
{
    /* 1. a linha inteira na frente fica igual */
    float a[4] = { -0.5f, 0.2f, 0.5f, 1.0f }, b[4] = { 0.5f, -0.2f, 0.5f, 1.0f };
    int inteira = Mundo_RecortarLinha(a, b) && a[0] == -0.5f && b[0] == 0.5f;
    /* 2. a que passa atrás da câmera (w de 2 a -2): a ponta de trás vai para w = 0,01 */
    float c[4] = { 0.0f, 0.0f, 0.5f, 2.0f }, d[4] = { 0.0f, 0.0f, 0.5f, -2.0f };
    int atras = Mundo_RecortarLinha(c, d) && fabsf(d[3] - 0.01f) < 1e-4f && c[3] == 2.0f;
    /* 3. a toda atrás some; a que sai pela direita (x de 0 a 10 com w 1) para em x = 1,9 */
    float e[4] = { 0, 0, 0, -1 }, f[4] = { 1, 0, 0, -3 }, g[4] = { 0, 0, 0, 1 }, h[4] = { 10, 0, 0, 1 };
    int some = !Mundo_RecortarLinha(e, f), lado = Mundo_RecortarLinha(g, h) && fabsf(h[0] - 1.9f) < 1e-4f;
    /* 4. a lista enche em MUNDO_LINHAS e esvazia no desenho (aqui, à mão) */
    int antes = s_n_lin, cheia = 1;
    float p0[3] = { 0, 0, 0 }, p1[3] = { 1, 1, 1 };
    for (int k = 0; k < MUNDO_LINHAS; k++) cheia &= Mundo_Linha3d(p0, p1, 255, 0, 0);
    cheia &= !Mundo_Linha3d(p0, p1, 255, 0, 0);
    s_n_lin = antes;
    snprintf(msg, (size_t)max, "a linha na frente %s, atras da camera recortada em w 0,01 %s, toda atras %s, saindo pela direita em 1,9 %s, a lista de %d %s",
             inteira ? "igual" : "MUDOU", atras ? "sim" : "NAO", some ? "some" : "FICOU", lado ? "sim" : "NAO", MUNDO_LINHAS, cheia ? "enche e recusa" : "ERRADA");
    return inteira && atras && some && lado && cheia;
}

int Mundo_TesteOclusaoSom(Mundo *m, char *msg, int max)
{
    /* a parede de 4 x 3 x 0,2 m em z = 6 (a do PAREDETEST) e a câmera em (0; 1,5; 0) (a vista: sem giro, t = -câmera) */
    float a[3] = { -2.0f, 0.0f, 5.9f }, b[3] = { 2.0f, 3.0f, 6.1f };
    int base_caixas = m->n_caixas, base_n = m->n, base_mod = m->n_modelos, base_pos = s_posicionado;
    int id = Mundo_Parede(a, b);
    Mundo_ObjetosAtualizar(m);
    float vista[16] = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, -1.5f, 0, 1 };
    float cam[3], atras[3] = { 0, 1.5f, 12 }, frente[3] = { 0, 1.5f, -12 }, dentro[3] = { 0, 1.5f, 6 };
    Som_CameraDaVista(vista, cam);
    int r0, ab0;
    unsigned pior0;
    unsigned long long soma0;
    Som_Raios(&r0, &ab0, &pior0, &soma0);
    int la = Som_Linha(cam, atras), lf = Som_Linha(cam, frente), ld = Som_Linha(cam, dentro);
    int va, pa, vf, pf;
    Som_Volume3d(vista, atras, SOM3D_ALCANCE, 100, la == 0 ? SOM_ABAFADO : 1.0f, &va, &pa);
    Som_Volume3d(vista, frente, SOM3D_ALCANCE, 100, lf == 0 ? SOM_ABAFADO : 1.0f, &vf, &pf);
    int esperado = (int)((float)vf * SOM_ABAFADO + 0.5f);
    int cam_certa = fabsf(cam[1] - 1.5f) < 1e-5f && fabsf(cam[0]) < 1e-5f && fabsf(cam[2]) < 1e-5f;
    /* o custo: 1000 raios (metade batendo na parede), medidos pelos cpu_ticks dentro do Som_Linha */
    for (int k = 0; k < 1000; k++) {
        float alvo[3] = { (float)(k % 9) - 4.0f, 1.5f, (k & 1) ? 12.0f : -12.0f };
        Som_Linha(cam, alvo);
    }
    int r1, ab1;
    unsigned pior1;
    unsigned long long soma1;
    Som_Raios(&r1, &ab1, &pior1, &soma1);
    unsigned media = (unsigned)((soma1 - soma0) / (unsigned long long)(r1 - r0 > 0 ? r1 - r0 : 1));
    /* o limite do quadro: depois de SOM_RAIOS_QUADRO pedidos, o seguinte é recusado (até o Som_Quadro3d do próximo quadro) */
    int pedidos = 0;
    for (int k = 0; k < SOM_RAIOS_QUADRO + 3; k++) pedidos += Som_PedirRaio();
    int caixas = m->n_caixas;
    /* de volta ao mundo de teste, como o PAREDETEST deixa (a parede liga o modo dos objetos posicionados: sem desligar, a
     * fila de objetos do mundo de teste some e os testes de tela seguintes acham a tela vazia) */
    Mundo_ParedesLimpar();
    s_posicionado = base_pos;
    s_obj_sujo = 1;
    Mundo_ObjetosAtualizar(m);
    int voltou = m->n_caixas == base_caixas && m->n == base_n && m->n_modelos == base_mod;
    int ok = id >= 0 && cam_certa && la == 0 && lf == 1 && ld == 1 && vf > 0 && va == esperado && va < vf && pedidos <= SOM_RAIOS_QUADRO &&
             r1 - r0 == 1003 && voltou;
    snprintf(msg, (size_t)max,
             "atras da parede %d e a vista %d (esperado %d: 40%%); dentro da caixa livre %d; 1000 raios em %d caixa(s): media %u ciclos (%.2f us), pior %u (%.2f us); no maximo %d raios por quadro (%d aceitos de %d): %.2f us no pior quadro",
             va, vf, esperado, ld, caixas, media, (double)((float)media / 294.912f), pior1, (double)((float)pior1 / 294.912f), SOM_RAIOS_QUADRO, pedidos,
             SOM_RAIOS_QUADRO + 3, (double)((float)pior1 * (float)SOM_RAIOS_QUADRO / 294.912f));
    if (!voltou) snprintf(msg, (size_t)max, "o mundo de teste NAO voltou: %d caixas (antes %d), %d vertices (antes %d), %d dos objetos (antes %d)", m->n_caixas,
                          base_caixas, m->n, base_n, m->n_modelos, base_mod);
    return ok;
}

int Mundo_TesteParedes(Mundo *m, char *msg, int max)
{
    int base_caixas = m->n_caixas, base_n = m->n, base_mod = m->n_modelos, erros = 0;
    /* uma parede de 4 x 3 x 0,2 m em z = 6 (os cantos trocados: a ordem não importa) e uma sem volume, recusada */
    float a[3] = { 2.0f, 3.0f, 6.1f }, b[3] = { -2.0f, 0.0f, 5.9f }, chato[3] = { 2.0f, 3.0f, 5.9f };
    int id = Mundo_Parede(a, b), ruim = Mundo_Parede(b, chato);
    int montou = Mundo_ObjetosAtualizar(m) == 1;
    int achou = -1;
    for (int k = 0; k < m->n_caixas; k++) {
        const Caixa *c = &m->caixas[k];
        if (fabsf(c->min[0] + 2.0f) < 1e-4f && fabsf(c->max[0] - 2.0f) < 1e-4f && fabsf(c->min[2] - 5.9f) < 1e-4f && fabsf(c->max[2] - 6.1f) < 1e-4f &&
            fabsf(c->min[1]) < 1e-4f && fabsf(c->max[1] - 3.0f) < 1e-4f)
            achou = k;
    }
    /* a octree acha a parede numa consulta em volta de (0, 1, 6) e não acha longe dela */
    int saida[JOG_CAIXAS_MAX], perto = 0, longe = 0;
    float pm[3] = { -0.5f, 0.5f, 5.5f }, px[3] = { 0.5f, 1.5f, 6.5f }, lm[3] = { 20.0f, 0.5f, 20.0f }, lx[3] = { 21.0f, 1.5f, 21.0f };
    int np = Octree_Consultar(&s_oct, pm, px, saida, JOG_CAIXAS_MAX);
    for (int k = 0; k < np; k++) perto += saida[k] == achou;
    int nl = Octree_Consultar(&s_oct, lm, lx, saida, JOG_CAIXAS_MAX);
    for (int k = 0; k < nl; k++) longe += saida[k] == achou;
    erros += id != 0 || ruim != -1 || !montou || achou < 0 || perto != 1 || longe != 0 || m->n_modelos != 0;
    /* o limpar da troca de sala tira as paredes junto com os objetos */
    Mundo_ObjetosLimpar();
    Mundo_ObjetosAtualizar(m);
    int limpou = Mundo_Paredes() == 0 && m->n_caixas == 0;
    erros += !limpou;
    /* as caixas de um modelo (o colisao.json da planta): 2 caixas no 1º modelo, posto em (10, 0, 10) girado 90 graus e
     * dobrado; a 1ª, de (0, 0, 0) a (1, 1, 2), vai para x de 10 a 14, z de 8 a 10 e y de 0 a 2 */
    char cmsg[96] = "sem objetos da IA (pulado)";
    int quebrou = -1; /* F59: -1 = sem objetos da IA */
    if (g_ModelosCount > 0 && g_Modelos[0].verts > 0 && g_Modelos[0].nome && g_Modelos[0].nome[0]) {
        static const float cx[12] = { 0, 0, 0, 1, 1, 2, -1, 0, -1, 0, 3, 1 };
        static Ps2ColisaoIa teste;
        static const unsigned char rampas[2] = { JOG_RAMPA_NADA, JOG_RAMPA_MAIS_X }; /* MJ5c: a 2ª sobe em +x no modelo */
        teste = (Ps2ColisaoIa){ g_Modelos[0].nome, 2, cx, rampas };
        s_col_teste = &teste;
        int o = Mundo_ObjetoColocar(0, 10.0f, 0.0f, 10.0f, 1.5707964f, 2.0f, 1);
        Mundo_ObjetosAtualizar(m);
        const Caixa *c0 = m->n_caixas >= 1 ? &m->caixas[0] : 0;
        int certo = o >= 0 && m->n_caixas == 2 && c0 && fabsf(c0->min[0] - 10.0f) < 1e-3f && fabsf(c0->max[0] - 14.0f) < 1e-3f &&
                    fabsf(c0->min[2] - 8.0f) < 1e-3f && fabsf(c0->max[2] - 10.0f) < 1e-3f && fabsf(c0->min[1]) < 1e-3f && fabsf(c0->max[1] - 2.0f) < 1e-3f;
        /* MJ5c: girado 90 graus, o +x do modelo vira o -z do mundo */
        int rampa = certo && c0->rampa == JOG_RAMPA_NADA && m->caixas[1].rampa == JOG_RAMPA_MENOS_Z;
        certo = certo && rampa;
        snprintf(cmsg, sizeof cmsg, "as 2 caixas do modelo %s (%d no jogador), a rampa %s", certo ? "giradas e no lugar" : "ERRADAS", m->n_caixas,
                 rampa ? "girada" : "ERRADA");
        erros += !certo;
        s_col_teste = 0;
        Mundo_ObjetosLimpar();
        /* F59: o objeto que quebra sai das caixas e vira os 8 cacos nas partículas; a 2ª quebra não solta nada */
        Pedacos_LimparJogo();
        Particulas_Limpar();
        int o2 = Mundo_ObjetoColocar(0, 3.0f, 0.0f, 3.0f, 0.0f, 1.0f, 1);
        Mundo_ObjetosAtualizar(m);
        int cx_antes = m->n_caixas, nq = Mundo_ObjetoQuebrar(o2, 0);
        Mundo_ObjetosAtualizar(m);
        Particulas_Passo(1.0f / 60.0f);
        const VECTOR *pp;
        const u32(*pc)[4];
        int viv = Particulas_Vivas(&pp, &pc);
        quebrou = nq == PEDACOS_CACOS && cx_antes > 0 && m->n_caixas < cx_antes && viv == PEDACOS_CACOS && pc[0][3] == 128u &&
                  Mundo_ObjetoQuebrar(o2, 0) == 0;
        erros += !quebrou;
        Pedacos_LimparJogo();
        Particulas_Limpar();
        Mundo_ObjetosLimpar();
    }
    /* de volta ao mundo de teste */
    memset(s_col, 0, sizeof s_col);
    s_n_par = 0;
    s_posicionado = 0;
    s_obj_sujo = 1;
    Mundo_ObjetosAtualizar(m);
    int voltou = m->n_caixas == base_caixas && m->n == base_n && m->n_modelos == base_mod;
    erros += !voltou;
    snprintf(msg, (size_t)max, "a parede de 4 x 3 x 0,2 m entrou nas caixas do jogador (%s, a octree %s perto e %s longe), a sem volume %s, o limpar da sala %s; %s; a quebra %s; o mundo de teste %s",
             achou >= 0 ? "achada" : "NAO achada", perto ? "acha" : "NAO acha", longe ? "ACHA" : "nao acha", ruim == -1 ? "recusada" : "ACEITA",
             limpou ? "tirou" : "NAO tirou", cmsg, quebrou < 0 ? "pulada" : (quebrou ? "8 cacos, sem a caixa" : "ERRADA"), voltou ? "voltou" : "NAO voltou");
    return erros == 0;
}

int Mundo_TesteObjetos(Mundo *m, char *msg, int max)
{
    if (g_ModelosCount == 0 || g_Modelos[0].verts <= 0) {
        snprintf(msg, (size_t)max, "o projeto nao tem objetos da Producao IA");
        return -1;
    }
    const Ps2ModeloIa *mo = &g_Modelos[0];
    int fila_peds = s_n_ped, fila_verts = m->n_modelos, fila_base = m->n, erros = 0;
    /* 2 cópias do 1º modelo: A parada (x = 1, z = 3) e B virada 90 graus, com o dobro do tamanho e sem colisão */
    int a = Mundo_ObjetoColocar(0, 1.0f, 0.0f, 3.0f, 0.0f, 1.0f, 1);
    int b = Mundo_ObjetoColocar(0, -2.0f, 0.5f, 4.0f, 1.5707964f, 2.0f, 0);
    int ruim = Mundo_ObjetoColocar(g_ModelosCount, 0, 0, 0, 0, 1, 1) < 0 && Mundo_ObjetoColocar(0, 0, 0, 0, 0, 0.0f, 1) < 0;
    int montou = Mundo_ObjetosAtualizar(m) == 1;
    erros += a < 0 || b < 0 || !ruim || !montou || s_n_ped != 2 || m->n != 0 || m->n_modelos != 2 * mo->verts;
    /* o vértice 0 de B: girado (x' = z, z' = -x), dobrado e levado para (-2, 0,5, 4) */
    float bx = mo->pos[2] * 2.0f - 2.0f, by = mo->pos[1] * 2.0f + 0.5f, bz = -mo->pos[0] * 2.0f + 4.0f;
    const float *vb = s_mpos[s_ped[1].inicio];
    float dif = fabsf(vb[0] - bx) + fabsf(vb[1] - by) + fabsf(vb[2] - bz);
    float da = fabsf(s_mpos[0][0] - (mo->pos[0] + 1.0f)) + fabsf(s_mpos[0][2] - (mo->pos[2] + 3.0f));
    erros += dif > 0.001f || da > 0.001f || s_ped[0].modelo != 0 || s_ped[1].modelo != 0 || s_ped[1].colocado != b;
    /* só A bloqueia o jogador (o cubo de teste saiu), com as caixas do modelo (o colisao.json ou as da malha, MJ5) ou a
     * inteira; a textura é a mesma nas duas cópias (subiu uma vez) */
    const Ps2ColisaoIa *col_a = ColisaoDe(mo->nome);
    int caixas = m->n_caixas, caixas_a = col_a ? col_a->n : 1;
    int mesma_tex = !s_mtex[0].com_textura || (s_ped[0].com_textura && s_ped[1].com_textura && s_ped[0].tex.address == s_ped[1].tex.address &&
                                               s_ped[0].tex.address == s_mtex[0].tex.address && s_ped[0].clut.address == s_ped[1].clut.address);
    erros += caixas != caixas_a || !mesma_tex;
    /* escondido some; mover muda a posição; limpar tira todos */
    Mundo_ObjetoEsconder(a, 1);
    Mundo_ObjetosAtualizar(m);
    int escondeu = s_n_ped == 1 && s_ped[0].colocado == b && m->n_caixas == 0;
    Mundo_ObjetoMover(b, 5.0f, 0.0f, 5.0f, 0.0f);
    Mundo_ObjetosAtualizar(m);
    float dm = fabsf(s_mpos[s_ped[0].inicio][0] - (mo->pos[0] * 2.0f + 5.0f));
    Mundo_ObjetosLimpar();
    Mundo_ObjetosAtualizar(m);
    int limpou = s_n_ped == 0 && m->n_modelos == 0;
    erros += !escondeu || dm > 0.001f || !limpou;
    /* de volta ao mundo de teste: a fila, o chão e o cubo como antes */
    memset(s_col, 0, sizeof s_col);
    s_posicionado = 0;
    s_obj_sujo = 1;
    Mundo_ObjetosAtualizar(m);
    int voltou = s_n_ped == fila_peds && m->n_modelos == fila_verts && m->n == fila_base;
    erros += !voltou;
    snprintf(msg, (size_t)max, "2 copias de %s (uma girada 90 graus e dobrada) com o vertice no lugar (erro %.4f), a textura subiu uma vez (%s), %d caixa(s) de colisao, esconder %s, mover %s, limpar %s; a fila de teste %s",
             mo->nome ? mo->nome : "?", (double)dif, s_mtex[0].com_textura ? (mesma_tex ? "a mesma" : "DIFERENTE") : "sem textura", caixas,
             escondeu ? "ok" : "ERRADO", dm <= 0.001f ? "ok" : "ERRADO", limpou ? "ok" : "ERRADO", voltou ? "voltou" : "NAO voltou");
    return erros == 0;
}

#ifdef PS2_DESENHO_PS2GL
/* (item 55, E1) com o ps2gl, a luz em faixas e o contorno não existem (são das entradas da VU1 da engine) */
int Mundo_AtorCel(int ator, int ligar)
{
    (void)ator;
    (void)ligar;
    return 0;
}

int Mundo_AtorContorno(int ator, float espessura, int r, int g, int b)
{
    (void)ator;
    (void)espessura;
    (void)r;
    (void)g;
    (void)b;
    return 0;
}

int Mundo_ContornoNaTela(void) { return 0; }

int Mundo_ModeloCel(int modelo, int ligar)
{
    (void)modelo;
    (void)ligar;
    return 0;
}

int Mundo_ModeloRolarUV(int modelo, float vs, float vt)
{
    (void)modelo;
    (void)vs;
    (void)vt;
    return 0;
}

void Mundo_JogadorCel(int ligar) { (void)ligar; }

int Mundo_TesteContorno(char *msg, int max)
{
    snprintf(msg, (size_t)max, "o contorno e do desenho pela VU1 (o ps2gl cuida do GS)");
    return -1;
}
#endif

void Mundo_SkinRecorte(int *jogador, int *jog_verts, int *atores, int *at_verts)
{
#ifdef PS2_DESENHO_VU1
    *jogador = s_skinrec_jog;
    *jog_verts = s_skinrec_jog_v;
    *atores = s_skinrec_at;
    *at_verts = s_skinrec_at_v;
#else
    *jogador = *jog_verts = *atores = *at_verts = 0; /* (o skin com o recorte é uma entrada da VU1) */
#endif
}

/* ------------------------------------------------------------------ Roteamento automatico: sombra + folhagem podada */
static int s_auto_sombra = 1;
static int s_auto_folhagem = 1;

void Mundo_RoteamentoAutoConfig(int usar_sombra_mapa, int usar_folhagem_vu1)
{
    s_auto_sombra = usar_sombra_mapa ? 1 : 0;
    s_auto_folhagem = usar_folhagem_vu1 ? 1 : 0;
}

void Mundo_RoteamentoAutoEstado(int *usar_sombra_mapa, int *usar_folhagem_vu1)
{
    if (usar_sombra_mapa) *usar_sombra_mapa = s_auto_sombra;
    if (usar_folhagem_vu1) *usar_folhagem_vu1 = s_auto_folhagem;
}

int Mundo_RoteamentoFolhagem(MATRIX view_screen, const VECTOR *inst_pos_esc, const float *inst_yaw,
                             const float *inst_fase, int n_inst, const VECTOR *pos, const u32 (*cor)[4],
                             const VECTOR *st, int n_verts, const float vento_base[4], float tempo,
                             const qword_t *prefixo, int p)
{
#ifdef PS2_DESENHO_VU1
    if (!s_auto_folhagem || n_inst <= 0 || n_verts < 3) return 0;
    Vu1_FolhagemInstancias(view_screen, inst_pos_esc, inst_yaw, inst_fase, n_inst,
                           pos, cor, st, n_verts, vento_base, tempo, prefixo, p);
    return n_inst;
#else
    (void)view_screen; (void)inst_pos_esc; (void)inst_yaw; (void)inst_fase;
    (void)n_inst; (void)pos; (void)cor; (void)st; (void)n_verts;
    (void)vento_base; (void)tempo; (void)prefixo; (void)p;
    return 0;
#endif
}
