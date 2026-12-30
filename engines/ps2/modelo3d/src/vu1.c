#include "vu1.h"
#include "doutor.h"
#include "luz.h"
#include "particulas.h"
#include "agua.h"
#include "reflexo.h"
#include "crash.h"
#include "disco.h"
#include "mapa.h"
#include "captura.h"

#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <kernel.h>
#include <timer.h>
#include <math.h>
#include <dma.h>
#include <gif_tags.h>
#include <gs_gp.h>
#include <draw.h>
#include <draw3d.h>
#include <packet2.h>
#include <packet2_utils.h>

/* o microprograma (vu1.vsm) */
extern u32 VU1Motor_Inicio __attribute__((section(".vudata")));
extern u32 VU1Motor_Fim __attribute__((section(".vudata")));

#define TICKS_POR_S 294912000u /* o contador do EE (COP0 Count) por segundo */

/* a memória de dados da VU1 tem 1024 qwords: duas metades de 448 (buffer duplo), a paleta de ossos em 896..1015 e a luz
 * em 1016..1021 (o mapa inteiro no vu1.h, P10) */
#define VU1_BASE 0
#define VU1_METADE 448
/* P30 (14/11/2026), o buffer duplo e o XGKICK: o lote N grava a saída no buffer N % 2 e o XGKICK dele segue mandando ao
 * GS depois do [E]; o UNPACK do lote N+2 escreve no mesmo buffer. Não há corrida porque cada lote começa pelo
 * packet2_utils_vu_add_start_program, que no ps2sdk instalado (packet2_utils.h) põe FLUSH antes do MSCAL: o FLUSH da VIF1
 * espera o fim do microprograma e o fim do envio pelo PATH1 e pelo PATH2. A ordem na cadeia é UNPACK N+1 (o outro
 * buffer), FLUSH (o lote N e o XGKICK dele acabaram), MSCAL N+1, UNPACK N+2: quando ele chega, a saída do N já saiu. A
 * sobreposição que sobra é o UNPACK do lote seguinte enquanto o atual roda. Trocar por um FLUSHE (sem esperar o PATH1)
 * só com o gate VU1CORRIDA no console (o PCSX2 serializa os paths) e a aprovação do usuário. */
/* o pacote da VIF1 de um quadro: ~22 qwords por lote; 30000 vértices de objetos com textura dão ~390 lotes */
/* HE12 (21/11): o tamanho pelo projeto, o "pacoteVu1Kb" do ps2projeto.json (o VU1KB do make), medido pelo VU1PICO; sem
 * ele, 24.000 qwords (DT-202: a ilha do Farol com a água em blocos chegou a passar de 16.000 num quadro, VU1CHEIO). O
 * vagão do HL2 com 60 objetos (29.181 vértices, 1.123 lotes) não cabe em 24.000. */
#ifdef PS2_VU1_PACOTE_KB
#define VU1_PACOTE_QW (PS2_VU1_PACOTE_KB * 64)
#else
#define VU1_PACOTE_QW 24000
#endif
/* os pacotes do quadro: com UCAB=sim no make (item 20 da fila, 2.2), escritos pelo espelho acelerado sem cache
 * (0x30000000 | endereço: o buffer de 64 bytes junta as escritas e manda direto para a RAM, sem passar pelo cache de
 * dados); antes do DMA, o sync.l esvazia esse buffer. O FlushCache do envio continua (os vértices que vão por REF são
 * escritos com cache). Desligado por padrão. */
#ifdef PS2_UCAB
#define VU1_TIPO_PACOTE P2_TYPE_UNCACHED_ACCL
#else
#define VU1_TIPO_PACOTE P2_TYPE_NORMAL
#endif

static packet2_t *s_pac[2];
static packet2_t *s_cur;
static int s_ctx, s_tri, s_lotes, s_faltou;
/* HT5: as trocas de textura do quadro (o TEX0 dos prefixos diferente do anterior; o mesmo TEX0 seguido não conta) */
static int s_trocas_tex, s_trocas_quadro; /* o quadro em montagem e o último montado inteiro */
static u64 s_tex0_ult;
static void ContarTex0(const qword_t *prefixo, int p)
{
    for (int i = 0; i < p; i++)
        if (prefixo[i].dw[1] == GS_REG_TEX0 && prefixo[i].dw[0] != s_tex0_ult) {
            s_tex0_ult = prefixo[i].dw[0];
            s_trocas_tex++;
        }
}
static int s_abe; /* 1 = os próximos objetos com a mistura pelo alfa (a PRIM com ABE) */
/* DT-303: 1 = os vértices dos próximos objetos vão copiados no pacote, e não por referência (REF). Com o quadro em
 * paralelo (quadro.h), o EE já monta o quadro seguinte enquanto a cadeia deste lê a memória: o que o EE reescreve a cada
 * quadro (os decals, a sombra, as partículas) vai copiado; o que só muda ao carregar espera o quadro (Quadro_Esperar). */
static int s_copiar;
/* o endereço (em instruções de 64 bits) de cada entrada do microprograma (VU1E_*), lido da tabela do começo dele */
static u32 s_end[VU1_ENTRADAS];
static u32 s_instrucoes; /* o tamanho do microprograma carregado, em instruções */
static const char *const NOMES_ENTRADAS[VU1_ENTRADAS] = { "Cor", "Tex", "Skin", "CorLuz", "TexLuz", "SkinLuz", "Particula", "Agua",
                                                          "Reflexo", "Recorte", "TesteTpc", "Laco", "Morph", "CorCel", "TexCel", "SkinCel",
                                                          "SkinCasco", "SkinRecorte", "Skin4Luz", "Folhagem" };
/* a matriz de luz de cada quadro (vai por referência na cadeia: uma por pacote) e, no 6º qword, a constante das faixas do
 * cel-shading (item 55, E1: k, 1/k, 0,5, 0, em 1021) */
static VECTOR s_luz[2][6] __attribute__((aligned(16)));
static int s_cel, s_cel_faixas = 2;
/* P12: os 8 qwords do Half-Lambert do quadro (luz.h, Luz_MatrizHL), copiados no cabeçalho de cada lote com luz quando o
 * modo é o Half-Lambert (o z do 1º qword = 8 desvia a entrada para o laço HL e empurra o prefixo para 15) */
static VECTOR s_hl[2][LUZ_HL_QW] __attribute__((aligned(16)));
static const VECTOR *s_hl_quadro = s_hl[0];
/* F55: a cópia do HL com a cor das sondas (Vu1_LuzSoma) e se a luz da VU1 está somada agora */
static VECTOR s_hl_soma[LUZ_HL_QW] __attribute__((aligned(16)));
static int s_luz_somada;
_Static_assert(LUZ_HL_QW == 8, "o vu1.vsm lê o Half-Lambert em 7..14 do lote");
/* o lote com luz vai pelo Half-Lambert no modo HL; o cel da CorCel e da TexCel também (DT-479); a SkinCel segue no SH */
static int LoteHL(const VECTOR *nrm) { return nrm && Luz_ModoAtual() == LUZ_HALF_LAMBERT; }
/* o que vai para a VU1 pelo DMA é feito de qwords (16 bytes) */
_Static_assert(sizeof(VECTOR) == 16 && sizeof(qword_t) == 16, "VECTOR e qword_t têm de ter 16 bytes");
static VECTOR s_st_zero[VU1_LOTE_SKIN] __attribute__((aligned(16))); /* o S/T de quem não tem textura (zeros) */

/* P09: cada lote de sempre cabe no meio buffer com o prefixo que o jogo manda (vu1.h, VU1_OCUPA); mudar uma constante
 * para além disso para a compilação */
_Static_assert(VU1_OCUPA(9, 2, VU1_LOTE_COR, 4) <= VU1_METADE, "lote Cor");
_Static_assert(VU1_OCUPA(9, 2, VU1_LOTE_TEX, 6) <= VU1_METADE, "lote Tex");
_Static_assert(VU1_OCUPA(9, 2, VU1_LOTE_COR_LUZ, 5) <= VU1_METADE, "lote CorLuz");
_Static_assert(VU1_OCUPA(9, 2, VU1_LOTE_TEX_LUZ, 7) <= VU1_METADE, "lote TexLuz");
_Static_assert(VU1_OCUPA(9, 2, VU1_LOTE_SKIN, 7) <= VU1_METADE, "lote Skin e casco");
_Static_assert(VU1_OCUPA(9, 2, VU1_LOTE_SKIN_LUZ, 8) <= VU1_METADE, "lote SkinLuz");
_Static_assert(VU1_OCUPA(9, 2, VU1_LOTE_SKIN4_LUZ, 9) <= VU1_METADE, "lote Skin4Luz");
_Static_assert(VU1_OCUPA(9, 2, VU1_LOTE_MORPH, 10) <= VU1_METADE, "lote Morph");
_Static_assert(VU1_OCUPA(10, 2, VU1_LOTE_FOLHAGEM, 6) <= VU1_METADE, "lote Folhagem");
_Static_assert(VU1_OCUPA(11, 4, VU1_LOTE_PART, 8) <= VU1_METADE, "lote Particula");
_Static_assert(VU1_OCUPA(14, 7, VU1_LOTE_REFLEXO, 6) <= VU1_METADE, "lote Reflexo");
_Static_assert(VU1_OCUPA(73, 2, VU1_LOTE_RECORTE, 22) <= VU1_METADE, "lote Recorte");
_Static_assert(VU1_OCUPA(73, 3, VU1_LOTE_SKIN_RECORTE, 23) <= VU1_METADE, "lote SkinRecorte");
_Static_assert(VU1_OCUPA(12, VU1_PREFIXO_MAX_AGUA, 2 * (VU1_AGUA_COLUNAS + 1), 2) <= VU1_METADE, "fileira da Agua");

static int s_prefixo_recusado;

/* P09: o lote com o prefixo p: o menor entre o lote de sempre e o que cabe no meio buffer (fixo + 2p + k * por <= 448),
 * em múltiplos de mult (3 = triângulos soltos). 0 = recusar: o prefixo negativo, acima do VU1_PREFIXO_MAX ou sem lugar
 * para um lote. Um prefixo maior só encolhe o lote; nunca invade o outro buffer nem a paleta de ossos. */
static int LoteCabe(int lote, int fixo, int p, int por, int mult)
{
    if (p < 0 || p > VU1_PREFIXO_MAX) return 0;
    int k = (VU1_METADE - fixo - 2 * p) / por;
    if (k > lote) k = lote;
    k -= k % mult;
    return k >= mult ? k : 0;
}

/* P09: conta o objeto recusado pelo prefixo (o aviso vai uma vez só, para não encher o registro a cada quadro) */
static void RecusarPrefixo(const char *nome, int p)
{
    if (s_prefixo_recusado++ == 0) printf("PS2ENGINE:VU1 %s recusado: prefixo de %d qwords (0 a %d)\n", nome, p, VU1_PREFIXO_MAX);
}

/* o Z: (z / w + 1) * 2^26 e o FTOI4 (x 16) dá de 0 a 2^31 no zbuffer de 32 bits; no de 16 (PS2_TELA16), de 0 a 65534 */
#ifdef PS2_TELA16
#define VU1_Z (32767.0f / 16.0f)
#else
#define VU1_Z 67108864.0f
#endif
/* o .w de cada um é a textura que corre (Vu1_RolarUV): dS na escala, dT no deslocamento; vai em todo cabeçalho */
static VECTOR ESCALA __attribute__((aligned(16))) = { 2048.0f, -2048.0f, VU1_Z, 0.0f };
static VECTOR DESLOC __attribute__((aligned(16))) = { 2048.0f, 2048.0f, VU1_Z, 0.0f };

void Vu1_RolarUV(float ds, float dt)
{
    ESCALA[3] = ds;
    DESLOC[3] = dt;
}

static int Vu1_LerTabela(const void *programa, u32 bytes, u32 end[VU1_ENTRADAS])
{
    const u32 *t = (const u32 *)programa;
    if (bytes < 8 + 4 * VU1_ENTRADAS || bytes > 16384 || (bytes & 7) || t[0] != VU1_TABELA_MAGICA || t[1] != VU1_ENTRADAS) return 0;
    u32 tabela = (8 + 4 * VU1_ENTRADAS + 7) / 8; /* as instruções ocupadas pela tabela */
    for (int k = 0; k < VU1_ENTRADAS; k++) {
        u32 e = t[2 + k];
        if (e < tabela || e >= bytes / 8) return 0; /* fora do programa ou dentro da própria tabela */
        end[k] = e;
    }
    return VU1_ENTRADAS;
}

static const char *Vu1_NomeDoEndereco(u32 tpc, u32 *desl)
{
    int melhor = -1;
    for (int k = 0; k < VU1_ENTRADAS; k++)
        if (s_end[k] <= tpc && (melhor < 0 || s_end[k] > s_end[melhor])) melhor = k;
    if (melhor < 0 || tpc > s_instrucoes) {
        if (desl) *desl = 0;
        return 0;
    }
    if (desl) *desl = tpc - s_end[melhor];
    return NOMES_ENTRADAS[melhor];
}

int Vu1_Iniciar(void)
{
    dma_channel_initialize(DMA_CHANNEL_VIF1, NULL, 0);
    dma_channel_fast_waits(DMA_CHANNEL_VIF1);
    u32 tam = packet2_utils_get_packet_size_for_program(&VU1Motor_Inicio, &VU1Motor_Fim) + 1;
    packet2_t *p = packet2_create(tam, P2_TYPE_NORMAL, P2_MODE_CHAIN, 1);
    if (!p) return 0;
    packet2_vif_add_micro_program(p, 0, &VU1Motor_Inicio, &VU1Motor_Fim);
    packet2_utils_vu_add_end_tag(p);
    dma_channel_send_packet2(p, DMA_CHANNEL_VIF1, 1);
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    packet2_free(p);
    p = packet2_create(4, P2_TYPE_NORMAL, P2_MODE_CHAIN, 1);
    if (!p) return 0;
    packet2_utils_vu_add_double_buffer(p, VU1_BASE, VU1_METADE);
    packet2_utils_vu_add_end_tag(p);
    dma_channel_send_packet2(p, DMA_CHANNEL_VIF1, 1);
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    packet2_free(p);
    u32 bytes = (u32)((&VU1Motor_Fim - &VU1Motor_Inicio) * 4);
    if (Vu1_LerTabela(&VU1Motor_Inicio, bytes, s_end) != VU1_ENTRADAS) return 0;
    s_instrucoes = bytes / 8;
    DoutorVu1 dv = { VU1_METADE, VU1_PALETA, (int)s_instrucoes, (int)s_end[0] };
    Doutor_Vu1(&dv);
    Crash_EntradasVu1(Vu1_NomeDoEndereco);
    s_pac[0] = packet2_create(VU1_PACOTE_QW, VU1_TIPO_PACOTE, P2_MODE_CHAIN, 1);
    s_pac[1] = packet2_create(VU1_PACOTE_QW, VU1_TIPO_PACOTE, P2_MODE_CHAIN, 1);
    return s_pac[0] && s_pac[1];
}

void Vu1_Comecar(void)
{
    /* fora do quadro do jogo (os autotestes, a pausa): o quadro em voo termina antes, como era antes do DT-303 */
    Quadro_Esperar();
    Vu1_ComecarQuadro();
}

void Vu1_ComecarQuadro(void)
{
    s_cur = s_pac[s_ctx];
    s_ctx ^= 1;
    packet2_reset(s_cur, 0);
    s_trocas_quadro = s_trocas_tex;
    s_tri = s_lotes = s_faltou = s_trocas_tex = 0;
    s_tex0_ult = 0;
    /* a luz do quadro nos endereços fixos (fora do buffer duplo; a VU1 está parada: a cadeia anterior terminou num
     * FLUSH) */
    VECTOR *luz = s_luz[s_ctx];
    Luz_Matriz(luz);
    luz[5][0] = (float)s_cel_faixas;
    luz[5][1] = 1.0f / (float)s_cel_faixas;
    luz[5][2] = 0.5f;
    luz[5][3] = 0.0f;
    packet2_utils_vu_add_unpack_data(s_cur, VU1_LUZ, (void *)luz, VU1_LUZ_QW, 0);
    Luz_MatrizHL(s_hl[s_ctx]);
    s_hl_quadro = s_hl[s_ctx];
    s_luz_somada = 0; /* o quadro começa com a luz sem as sondas */
}

/* qwords que ainda cabem no pacote (com folga para o fim). Os lotes deixam VU1_RESERVA_FIM para os Vu1_Direto do fim do
 * quadro (as voltas da sombra e dos decals e a parte 2 com o texto e o draw_finish): sem a parte 2 o GS nunca termina o
 * quadro e o draw_wait_finish espera para sempre (o jogo trava); com a reserva, o que não cabe é um lote, não o fim. */
#define VU1_RESERVA_FIM 128
static int SobraFim(void) { return VU1_PACOTE_QW - (int)packet2_get_qw_count(s_cur) - 8; }
static int Sobra(void) { return SobraFim() - VU1_RESERVA_FIM; }

void Vu1_Direto(const qword_t *dados, int qwords)
{
    /* antes: espera os lotes anteriores da VU1 terminarem (o texto tem de vir por cima deles) */
    if (SobraFim() < 16) {
        s_faltou = 1;
        return;
    }
    packet2_chain_open_cnt(s_cur, 0, 0, 0);
    packet2_vif_flush(s_cur, 0);
    packet2_vif_nop(s_cur, 0);
    packet2_chain_close_tag(s_cur);
    if (qwords <= VU1_DIRETO_COPIA) {
        /* DT-303: o pouco (as voltas do teste de Z e do alfa, feitas no EE a cada quadro) vai copiado no pacote */
        if (SobraFim() < qwords + 8) {
            s_faltou = 1;
            return;
        }
        packet2_chain_open_cnt(s_cur, 0, 0, 0);
        packet2_vif_nop(s_cur, 0);
        packet2_add_u32(s_cur, MAKE_VIF_CODE(qwords, 0, P2_VIF_DIRECT, 0));
        packet2_add_data(s_cur, (void *)dados, (u32)qwords);
        packet2_chain_close_tag(s_cur);
        qwords = 0;
    }
    while (qwords > 0) {
        int n = qwords > 32768 ? 32768 : qwords; /* o DIRECT conta até 65535 qwords; pedaços menores */
        if (SobraFim() < 8) {
            s_faltou = 1;
            return;
        }
        packet2_chain_ref(s_cur, dados, n, 0, 0, 0);
        packet2_vif_nop(s_cur, 0);
        packet2_vif_open_direct(s_cur, 0);
        packet2_vif_close_direct_manual(s_cur, n);
        dados += n;
        qwords -= n;
    }
    /* espera o GS receber tudo antes do que vem depois (os lotes da VU1 ou o texto) */
    packet2_chain_open_cnt(s_cur, 0, 0, 0);
    packet2_vif_flush(s_cur, 0);
    packet2_vif_nop(s_cur, 0);
    packet2_chain_close_tag(s_cur);
}

void Vu1_DiretoHL(const qword_t *dados, int qwords, int copiar, int esperar)
{
    if (Sobra() < (copiar ? qwords : 0) + 8) {
        s_faltou = 1;
        return;
    }
    if (esperar) {
        packet2_chain_open_cnt(s_cur, 0, 0, 0);
        packet2_vif_flush(s_cur, 0);
        packet2_vif_nop(s_cur, 0);
        packet2_chain_close_tag(s_cur);
    }
    while (qwords > 0) {
        int n = qwords > 32768 ? 32768 : qwords;
        if (copiar) {
            packet2_chain_open_cnt(s_cur, 0, 0, 0);
            packet2_vif_nop(s_cur, 0);
            packet2_add_u32(s_cur, MAKE_VIF_CODE(n, 0, P2_VIF_DIRECTHL, 0));
            packet2_add_data(s_cur, (void *)dados, (u32)n);
            packet2_chain_close_tag(s_cur);
        } else {
            packet2_chain_ref(s_cur, dados, (u32)n, 0, 0, 0);
            packet2_vif_nop(s_cur, 0);
            packet2_add_u32(s_cur, MAKE_VIF_CODE(n, 0, P2_VIF_DIRECTHL, 0));
        }
        dados += n;
        qwords -= n;
    }
}

/* nrm = NULL: sem luz; faixa = 1: os vértices são uma faixa de triângulos (TRISTRIP: cada vértice novo forma um
 * triângulo com os 2 anteriores), e cada lote repete os 2 últimos vértices do anterior para a faixa seguir */
/* k qwords de dados no endereço base do buffer atual (TOP): por referência, ou copiados no pacote (Vu1_Copiar) */
static void Dados(u32 base, const void *d, int k)
{
    if (s_copiar) {
        packet2_utils_vu_open_unpack(s_cur, base, 1);
        packet2_add_data(s_cur, (void *)d, (u32)k);
        packet2_utils_vu_close_unpack(s_cur);
    } else
        packet2_utils_vu_add_unpack_data(s_cur, base, (void *)d, (u32)k, 1);
}

void Vu1_Copiar(int ligar) { s_copiar = ligar ? 1 : 0; }

static void Objeto(const char *nome, MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, const VECTOR *nrm, int n,
                   const qword_t *prefixo, int p, int faixa)
{
    if (!Doutor_Matriz(nome, (const float *)m)) return; /* uma matriz estourada travaria o GS */
    /* P09: entrada = posição, cor, [S/T], [normal]; saída = [ST], RGBAQ, XYZ2 */
    int por = 2 + (st != 0) + (nrm != 0) + 2 + (st != 0);
    int hl = LoteHL(nrm) ? LUZ_HL_QW : 0; /* P12: os qwords do Half-Lambert no cabeçalho (o lote encolhe por eles) */
    int lote = LoteCabe(nrm ? (st ? VU1_LOTE_TEX_LUZ : VU1_LOTE_COR_LUZ) : (st ? VU1_LOTE_TEX : VU1_LOTE_COR), 9 + hl, p, por, 3);
    if (!lote) {
        RecusarPrefixo(nome, p);
        return;
    }
    u64 prim = GIF_SET_PRIM(faixa ? PRIM_TRIANGLE_STRIP : PRIM_TRIANGLE, 1, st ? 1 : 0, 0, s_abe, 0, 0, 0, 0);
    for (int i = 0; i + 3 <= n; i += faixa ? lote - 2 : lote) {
        int k = n - i < lote ? (faixa ? n - i : (n - i) / 3 * 3) : lote;
        if (Sobra() < 26 + hl + p + (s_copiar ? (2 + (st != 0) + (nrm != 0)) * (k + 1) : 0)) {
            s_faltou = 1;
            return;
        }
        /* o cabeçalho, a matriz, a escala, [o Half-Lambert,] o prefixo e a GIFTAG, no começo do buffer atual (TOP) */
        packet2_utils_vu_open_unpack(s_cur, 0, 1);
        packet2_add_u32(s_cur, (u32)k);
        packet2_add_u32(s_cur, (u32)p);
        packet2_add_u32(s_cur, (u32)hl);
        packet2_add_u32(s_cur, 0);
        packet2_add_data(s_cur, (void *)m, 4);
        packet2_add_data(s_cur, (void *)ESCALA, 1);
        packet2_add_data(s_cur, (void *)DESLOC, 1);
        if (hl) packet2_add_data(s_cur, (void *)s_hl_quadro, (u32)hl);
        if (p > 0) {
            packet2_add_data(s_cur, (void *)prefixo, (u32)p);
            ContarTex0(prefixo, p);
        }
        packet2_add_u64(s_cur, GIF_SET_TAG(k, 1, 1, prim, GIF_FLG_PACKED, st ? 3 : 2));
        packet2_add_u64(s_cur, st ? DRAW_STQ2_REGLIST : DRAW_RGBAQ_REGLIST);
        packet2_utils_vu_close_unpack(s_cur);
        /* os vértices, as cores e o S/T direto da memória (REF; copiados com o Vu1_Copiar) */
        u32 base = 8 + (u32)hl + (u32)p;
        Dados(base, pos + i, k);
        Dados(base + (u32)k, cor + i, k);
        if (st) Dados(base + 2 * (u32)k, st + i, k);
        /* a normal, na última região (depois da cor ou do S/T) */
        if (nrm) Dados(base + (st ? 3 : 2) * (u32)k, nrm + i, k);
        /* espera o lote anterior acabar (e o GS receber a saída dele) e roda o microprograma neste buffer */
        packet2_utils_vu_add_start_program(s_cur, s_end[nrm ? (s_cel ? (st ? VU1E_TEXCEL : VU1E_CORCEL) : (st ? VU1E_TEXLUZ : VU1E_CORLUZ))
                                                            : (st ? VU1E_TEX : VU1E_COR)]);
        s_tri += faixa ? k - 2 : k / 3;
        s_lotes++;
    }
}

void Vu1_Mistura(int ligar) { s_abe = ligar ? 1 : 0; }

void Vu1_Cel(int ligar) { s_cel = ligar ? 1 : 0; }

void Vu1_CelFaixas(int faixas) { s_cel_faixas = faixas < 2 ? 2 : (faixas > 8 ? 8 : faixas); }

int Vu1_CelFaixasAtual(void) { return s_cel_faixas; }

void Vu1_ObjetoPronto(MATRIX m, const void *dados, const int (*tab)[4], int n_lotes, int st, const qword_t *prefixo, int p)
{
    if (!Doutor_Matriz("Vu1_ObjetoPronto", (const float *)m)) return;
    u64 prim = GIF_SET_PRIM(PRIM_TRIANGLE, 1, st ? 1 : 0, 0, s_abe, 0, 0, 0, 0);
    for (int i = 0; i < n_lotes; i++) {
        int k = tab[i][0];
        /* P09: os lotes vêm prontos do pacote (não dá para encolher): o que não couber com este prefixo é recusado */
        if (p < 0 || p > VU1_PREFIXO_MAX || VU1_OCUPA(9, p, k, st ? 6 : 4) > VU1_METADE) {
            RecusarPrefixo("Vu1_ObjetoPronto", p);
            return;
        }
        if (Sobra() < 22 + p) {
            s_faltou = 1;
            return;
        }
        /* o cabeçalho, a matriz, a escala, o prefixo e a GIFTAG (como no Vu1_Objeto) */
        packet2_utils_vu_open_unpack(s_cur, 0, 1);
        packet2_add_u32(s_cur, (u32)k);
        packet2_add_u32(s_cur, (u32)p);
        packet2_add_u32(s_cur, 0);
        packet2_add_u32(s_cur, 0);
        packet2_add_data(s_cur, (void *)m, 4);
        packet2_add_data(s_cur, (void *)ESCALA, 1);
        packet2_add_data(s_cur, (void *)DESLOC, 1);
        if (p > 0) {
            packet2_add_data(s_cur, (void *)prefixo, (u32)p);
            ContarTex0(prefixo, p);
        }
        packet2_add_u64(s_cur, GIF_SET_TAG(k, 1, 1, prim, GIF_FLG_PACKED, st ? 3 : 2));
        packet2_add_u64(s_cur, st ? DRAW_STQ2_REGLIST : DRAW_RGBAQ_REGLIST);
        packet2_utils_vu_close_unpack(s_cur);
        /* os vértices do lote já prontos (os códigos da VIF dentro deles): uma referência só */
        packet2_chain_ref(s_cur, (const u128 *)dados + tab[i][1], (u32)tab[i][2], 0, 0, 0);
        packet2_vif_nop(s_cur, 0);
        packet2_vif_nop(s_cur, 0);
        packet2_utils_vu_add_start_program(s_cur, s_end[st ? VU1E_TEX : VU1E_COR]);
        s_tri += k / 3;
        s_lotes++;
    }
}

void Vu1_Objeto(MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, int n, const qword_t *prefixo, int p)
{
    Objeto("Vu1_Objeto", m, pos, cor, st, 0, n, prefixo, p, 0);
}

void Vu1_ObjetoLuz(MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, const VECTOR *nrm, int n, const qword_t *prefixo, int p)
{
    Objeto("Vu1_ObjetoLuz", m, pos, cor, st, nrm, n, prefixo, p, 0);
}

void Vu1_Faixa(MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, const VECTOR *nrm, int n, const qword_t *prefixo, int p)
{
    Objeto("Vu1_Faixa", m, pos, cor, st, nrm, n, prefixo, p, 1);
}

void Vu1_Particulas(MATRIX m, const float *tam, const VECTOR *pos, const u32 (*cor)[4], int n, const qword_t *prefixo, int p)
{
    if (!Doutor_Matriz("Vu1_Particulas", (const float *)m)) return;
    static const u32 UV_FIM[4] __attribute__((aligned(16))) = { PART_TEX_LADO * 16, PART_TEX_LADO * 16, 0, 0 };
    /* o SPRITE com textura (o UV em texels, FST = 1), misturado pelo alfa, sem Gouraud */
    u64 prim = GIF_SET_PRIM(PRIM_SPRITE, 0, 1, 0, 1, 0, 1, 0, 0);
    /* P09: 2 qwords de entrada e 6 de saída por partícula */
    const int lote = LoteCabe(VU1_LOTE_PART, 11, p, 8, 1);
    if (!lote) {
        RecusarPrefixo("Vu1_Particulas", p);
        return;
    }
    for (int i = 0; i < n; i += lote) {
        int k = n - i < lote ? n - i : lote;
        if (Sobra() < 26 + p + (s_copiar ? 2 * (k + 1) : 0)) {
            s_faltou = 1;
            return;
        }
        packet2_utils_vu_open_unpack(s_cur, 0, 1);
        packet2_add_u32(s_cur, (u32)k);
        packet2_add_u32(s_cur, (u32)p);
        packet2_add_u32(s_cur, 0);
        packet2_add_u32(s_cur, 0);
        packet2_add_data(s_cur, (void *)m, 4);
        packet2_add_data(s_cur, (void *)ESCALA, 1);
        packet2_add_data(s_cur, (void *)DESLOC, 1);
        packet2_add_float(s_cur, tam[0]);
        packet2_add_float(s_cur, tam[1]);
        packet2_add_float(s_cur, tam[2]);
        packet2_add_float(s_cur, tam[3]);
        packet2_add_data(s_cur, (void *)UV_FIM, 1);
        if (p > 0) {
            packet2_add_data(s_cur, (void *)prefixo, (u32)p);
            ContarTex0(prefixo, p);
        }
        /* 2 vértices por partícula, cada um com UV, RGBAQ e XYZ2 */
        packet2_add_u64(s_cur, GIF_SET_TAG(2 * k, 1, 1, prim, GIF_FLG_PACKED, 3));
        packet2_add_u64(s_cur, (u64)GIF_REG_UV | ((u64)GIF_REG_RGBAQ << 4) | ((u64)GIF_REG_XYZ2 << 8));
        packet2_utils_vu_close_unpack(s_cur);
        u32 base = 10 + (u32)p;
        Dados(base, pos + i, k);
        Dados(base + (u32)k, cor + i, k);
        packet2_utils_vu_add_start_program(s_cur, s_end[VU1E_PARTICULA]);
        s_lotes++;
    }
}

void Vu1_Agua(MATRIX m, const Agua *a, float tempo, const qword_t *prefixo, int p)
{
    if (!Doutor_Matriz("Vu1_Agua", (const float *)m)) return;
    if (p != VU1_PREFIXO_MAX_AGUA) { /* P09: a saída da água fica em cima da GIFTAG (vu1.h) */
        RecusarPrefixo("Vu1_Agua", p);
        return;
    }
    int cols = a->colunas > VU1_AGUA_COLUNAS ? VU1_AGUA_COLUNAS : a->colunas;
    int n = 2 * (cols + 1);
    float dx = a->largura / (float)cols, dz = a->profundidade / (float)a->fileiras;
    /* a faixa com Gouraud (e a mistura pelo alfa se a cor não for cheia) */
    u64 prim = GIF_SET_PRIM(PRIM_TRIANGLE_STRIP, 1, 0, 0, a->cor[3] < 128.0f ? 1 : 0, 0, 0, 0, 0);
    const float onda1[4] __attribute__((aligned(16))) = { a->kx, a->kz, 0.5f * a->amplitude, a->hk };
    const float onda2[4] __attribute__((aligned(16))) = { tempo, 1.3f * tempo + 1.5707964f, 0.0f, 0.0f };
    for (int j = 0; j < a->fileiras; j++) {
        if (Sobra() < 24 + p) {
            s_faltou = 1;
            return;
        }
        packet2_utils_vu_open_unpack(s_cur, 0, 1);
        packet2_add_u32(s_cur, (u32)n);
        packet2_add_u32(s_cur, (u32)p);
        packet2_add_u32(s_cur, 0);
        packet2_add_u32(s_cur, 0);
        packet2_add_data(s_cur, (void *)m, 4);
        packet2_add_data(s_cur, (void *)ESCALA, 1);
        packet2_add_data(s_cur, (void *)DESLOC, 1);
        packet2_add_float(s_cur, a->x0);
        packet2_add_float(s_cur, a->z0 + (float)j * dz);
        packet2_add_float(s_cur, dx);
        packet2_add_float(s_cur, dz);
        for (int k = 0; k < 4; k++) packet2_add_float(s_cur, onda1[k]);
        for (int k = 0; k < 4; k++) packet2_add_float(s_cur, onda2[k]);
        for (int k = 0; k < 4; k++) packet2_add_float(s_cur, a->cor[k]);
        if (p > 0) {
            packet2_add_data(s_cur, (void *)prefixo, (u32)p);
            ContarTex0(prefixo, p);
        }
        packet2_add_u64(s_cur, GIF_SET_TAG(n, 1, 1, prim, GIF_FLG_PACKED, 2));
        packet2_add_u64(s_cur, DRAW_RGBAQ_REGLIST);
        packet2_utils_vu_close_unpack(s_cur);
        packet2_utils_vu_add_start_program(s_cur, s_end[VU1E_AGUA]);
        s_tri += n - 2;
        s_lotes++;
    }
}

void Vu1_Reflexo(MATRIX m, MATRIX vista, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *nrm, int n, const qword_t *prefixo, int p, int faixa)
{
    if (!Doutor_Matriz("Vu1_Reflexo", (const float *)m)) return;
    static u32 cheia[VU1_LOTE_REFLEXO][4] __attribute__((aligned(16)));
    if (cheia[0][0] == 0)
        for (int v = 0; v < VU1_LOTE_REFLEXO; v++)
            for (int e = 0; e < 4; e++) cheia[v][e] = 0x80;
    /* com textura (o S,T da VU1), Gouraud e a mistura (o ALPHA do prefixo faz a soma) */
    u64 prim = GIF_SET_PRIM(faixa ? PRIM_TRIANGLE_STRIP : PRIM_TRIANGLE, 1, 1, 0, 1, 0, 0, 0, 0);
    const int lote = LoteCabe(VU1_LOTE_REFLEXO, 14, p, 6, 3); /* P09: 3 qwords de entrada e 3 de saída */
    if (!lote) {
        RecusarPrefixo("Vu1_Reflexo", p);
        return;
    }
    for (int i = 0; i + 3 <= n; i += faixa ? lote - 2 : lote) {
        int k = n - i < lote ? (faixa ? n - i : (n - i) / 3 * 3) : lote;
        if (Sobra() < 30 + p) {
            s_faltou = 1;
            return;
        }
        packet2_utils_vu_open_unpack(s_cur, 0, 1);
        packet2_add_u32(s_cur, (u32)k);
        packet2_add_u32(s_cur, (u32)p);
        packet2_add_u32(s_cur, 0);
        packet2_add_u32(s_cur, 0);
        packet2_add_data(s_cur, (void *)m, 4);
        packet2_add_data(s_cur, (void *)ESCALA, 1);
        packet2_add_data(s_cur, (void *)DESLOC, 1);
        packet2_add_data(s_cur, (void *)vista, 3);
        packet2_add_data(s_cur, (void *)REFLEXO_ESCALA, 1);
        packet2_add_data(s_cur, (void *)REFLEXO_DESLOC, 1);
        if (p > 0) {
            packet2_add_data(s_cur, (void *)prefixo, (u32)p);
            ContarTex0(prefixo, p);
        }
        packet2_add_u64(s_cur, GIF_SET_TAG(k, 1, 1, prim, GIF_FLG_PACKED, 3));
        packet2_add_u64(s_cur, DRAW_STQ2_REGLIST);
        packet2_utils_vu_close_unpack(s_cur);
        u32 base = 13 + (u32)p;
        packet2_utils_vu_add_unpack_data(s_cur, base, (void *)(pos + i), (u32)k, 1);
        packet2_utils_vu_add_unpack_data(s_cur, base + (u32)k, cor ? (void *)(cor + i) : (void *)cheia, (u32)k, 1);
        packet2_utils_vu_add_unpack_data(s_cur, base + 2 * (u32)k, (void *)(nrm + i), (u32)k, 1);
        packet2_utils_vu_add_start_program(s_cur, s_end[VU1E_REFLEXO]);
        s_tri += faixa ? k - 2 : k / 3;
        s_lotes++;
    }
}

void Vu1_Paleta(const VECTOR (*colunas)[4], int n)
{
    if (n > VU1_OSSOS) n = VU1_OSSOS;
    if (n <= 0) return;
    if (Sobra() < 8 + 4 * n) {
        s_faltou = 1;
        return;
    }
    /* a paleta fica fora do buffer duplo, num lugar só: com os atores (item 49f) há vários personagens com skin por
     * quadro, então o FLUSH espera a VU1 terminar os lotes do anterior antes de trocar a paleta; endereço absoluto */
    packet2_chain_open_cnt(s_cur, 0, 0, 0); /* o FLUSH numa etiqueta própria, como no Vu1_Direto */
    packet2_vif_flush(s_cur, 0);
    packet2_vif_nop(s_cur, 0);
    packet2_chain_close_tag(s_cur);
    /* DT-303: copiada no pacote (até 120 qwords): o EE refaz as paletas do quadro seguinte enquanto esta cadeia anda */
    packet2_utils_vu_open_unpack(s_cur, VU1_PALETA, 0);
    packet2_add_data(s_cur, (void *)colunas, (u32)(4 * n));
    packet2_utils_vu_close_unpack(s_cur);
}

void Vu1_LuzSoma(const float soma[3])
{
    int zero = soma[0] == 0.0f && soma[1] == 0.0f && soma[2] == 0.0f;
    if (zero && !s_luz_somada) return;
    if (Sobra() < 12) {
        s_faltou = 1;
        return;
    }
    VECTOR luz[VU1_LUZ_QW] __attribute__((aligned(16)));
    memcpy(luz, s_luz[s_ctx], sizeof luz);
    memcpy(s_hl_soma, s_hl[s_ctx], sizeof s_hl_soma);
    for (int e = 0; e < 3; e++) {
        luz[3][e] += soma[e];
        s_hl_soma[7][e] += soma[e];
    }
    /* o HL vai copiado no cabeçalho de cada lote: basta apontar para a cópia somada */
    s_hl_quadro = zero ? s_hl[s_ctx] : s_hl_soma;
    s_luz_somada = !zero;
    packet2_chain_open_cnt(s_cur, 0, 0, 0); /* o FLUSH: os lotes anteriores terminam com a luz antiga */
    packet2_vif_flush(s_cur, 0);
    packet2_vif_nop(s_cur, 0);
    packet2_chain_close_tag(s_cur);
    packet2_utils_vu_open_unpack(s_cur, VU1_LUZ, 0);
    packet2_add_data(s_cur, (void *)luz, VU1_LUZ_QW); /* copiada no pacote */
    packet2_utils_vu_close_unpack(s_cur);
}

static void ObjetoSkin(const char *nome, MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, const u32 (*skin)[4], const VECTOR *nrm,
                       int n, const qword_t *prefixo, int p)
{
    if (!Doutor_Matriz(nome, (const float *)m)) return;
    /* P09: entrada = posição, cor, S/T, skin, [normal]; saída = ST, RGBAQ, XYZ2 */
    int hl = LoteHL(nrm) && !s_cel ? LUZ_HL_QW : 0; /* P12: os qwords do Half-Lambert no cabeçalho (a SkinCel segue no SH) */
    int lote = LoteCabe(nrm ? VU1_LOTE_SKIN_LUZ : VU1_LOTE_SKIN, 9 + hl, p, nrm ? 8 : 7, 3);
    if (!lote) {
        RecusarPrefixo(nome, p);
        return;
    }
    u64 prim = GIF_SET_PRIM(PRIM_TRIANGLE, 1, st ? 1 : 0, 0, 0, 0, 0, 0, 0);
    for (int i = 0; i + 3 <= n; i += lote) {
        int k = n - i < lote ? (n - i) / 3 * 3 : lote;
        if (Sobra() < 32 + hl + p) {
            s_faltou = 1;
            return;
        }
        packet2_utils_vu_open_unpack(s_cur, 0, 1);
        packet2_add_u32(s_cur, (u32)k);
        packet2_add_u32(s_cur, (u32)p);
        packet2_add_u32(s_cur, (u32)hl);
        packet2_add_u32(s_cur, 0);
        packet2_add_data(s_cur, (void *)m, 4);
        packet2_add_data(s_cur, (void *)ESCALA, 1);
        packet2_add_data(s_cur, (void *)DESLOC, 1);
        if (hl) packet2_add_data(s_cur, (void *)s_hl_quadro, (u32)hl);
        if (p > 0) {
            packet2_add_data(s_cur, (void *)prefixo, (u32)p);
            ContarTex0(prefixo, p);
        }
        /* o S/T sempre vai (sem textura, zerado e a PRIM sem textura: o GS ignora) */
        packet2_add_u64(s_cur, GIF_SET_TAG(k, 1, 1, prim, GIF_FLG_PACKED, 3));
        packet2_add_u64(s_cur, DRAW_STQ2_REGLIST);
        packet2_utils_vu_close_unpack(s_cur);
        u32 base = 8 + (u32)hl + (u32)p;
        packet2_utils_vu_add_unpack_data(s_cur, base, (void *)(pos + i), (u32)k, 1);
        packet2_utils_vu_add_unpack_data(s_cur, base + (u32)k, (void *)(cor + i), (u32)k, 1);
        packet2_utils_vu_add_unpack_data(s_cur, base + 2 * (u32)k, st ? (void *)(st + i) : (void *)s_st_zero, (u32)k, 1);
        packet2_utils_vu_add_unpack_data(s_cur, base + 3 * (u32)k, (void *)(skin + i), (u32)k, 1);
        if (nrm) packet2_utils_vu_add_unpack_data(s_cur, base + 4 * (u32)k, (void *)(nrm + i), (u32)k, 1);
        packet2_utils_vu_add_start_program(s_cur, s_end[nrm ? (s_cel ? VU1E_SKINCEL : VU1E_SKINLUZ) : VU1E_SKIN]);
        s_tri += k / 3;
        s_lotes++;
    }
}

void Vu1_ObjetoSkin4Luz(MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, const u32 (*skin)[4], const u32 (*skin2)[4],
                        const VECTOR *nrm, int n, const qword_t *prefixo, int p)
{
    if (!Doutor_Matriz("Vu1_ObjetoSkin4Luz", (const float *)m)) return;
    /* I2: entrada = posição, cor, S/T, skin, normal, skin2; saída = ST, RGBAQ, XYZ2 */
    const int lote = LoteCabe(VU1_LOTE_SKIN4_LUZ, 9, p, 9, 3);
    if (!lote) {
        RecusarPrefixo("Vu1_ObjetoSkin4Luz", p);
        return;
    }
    u64 prim = GIF_SET_PRIM(PRIM_TRIANGLE, 1, st ? 1 : 0, 0, 0, 0, 0, 0, 0);
    for (int i = 0; i + 3 <= n; i += lote) {
        int k = n - i < lote ? (n - i) / 3 * 3 : lote;
        if (Sobra() < 36 + p) {
            s_faltou = 1;
            return;
        }
        packet2_utils_vu_open_unpack(s_cur, 0, 1);
        packet2_add_u32(s_cur, (u32)k);
        packet2_add_u32(s_cur, (u32)p);
        packet2_add_u32(s_cur, 0);
        packet2_add_u32(s_cur, 0);
        packet2_add_data(s_cur, (void *)m, 4);
        packet2_add_data(s_cur, (void *)ESCALA, 1);
        packet2_add_data(s_cur, (void *)DESLOC, 1);
        if (p > 0) {
            packet2_add_data(s_cur, (void *)prefixo, (u32)p);
            ContarTex0(prefixo, p);
        }
        packet2_add_u64(s_cur, GIF_SET_TAG(k, 1, 1, prim, GIF_FLG_PACKED, 3));
        packet2_add_u64(s_cur, DRAW_STQ2_REGLIST);
        packet2_utils_vu_close_unpack(s_cur);
        u32 base = 8 + (u32)p;
        packet2_utils_vu_add_unpack_data(s_cur, base, (void *)(pos + i), (u32)k, 1);
        packet2_utils_vu_add_unpack_data(s_cur, base + (u32)k, (void *)(cor + i), (u32)k, 1);
        packet2_utils_vu_add_unpack_data(s_cur, base + 2 * (u32)k, st ? (void *)(st + i) : (void *)s_st_zero, (u32)k, 1);
        packet2_utils_vu_add_unpack_data(s_cur, base + 3 * (u32)k, (void *)(skin + i), (u32)k, 1);
        packet2_utils_vu_add_unpack_data(s_cur, base + 4 * (u32)k, (void *)(nrm + i), (u32)k, 1);
        packet2_utils_vu_add_unpack_data(s_cur, base + 5 * (u32)k, (void *)(skin2 + i), (u32)k, 1);
        packet2_utils_vu_add_start_program(s_cur, s_end[VU1E_SKIN4LUZ]);
        s_tri += k / 3;
        s_lotes++;
    }
}

void Vu1_ObjetoSkinMorphLuz(MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, const u32 (*skin)[4], const VECTOR *nrm,
                            const VECTOR *delta, const float pesos[2], int n, const qword_t *prefixo, int p)
{
    if (!Doutor_Matriz("Vu1_ObjetoSkinMorphLuz", (const float *)m)) return;
    u64 prim = GIF_SET_PRIM(PRIM_TRIANGLE, 1, st ? 1 : 0, 0, 0, 0, 0, 0, 0);
    u32 w0, w1;
    memcpy(&w0, &pesos[0], 4);
    memcpy(&w1, &pesos[1], 4);
    const int lote = LoteCabe(VU1_LOTE_MORPH, 9, p, 10, 3); /* P09: 7 qwords de entrada e 3 de saída */
    if (!lote) {
        RecusarPrefixo("Vu1_ObjetoSkinMorphLuz", p);
        return;
    }
    for (int i = 0; i + 3 <= n; i += lote) {
        int k = n - i < lote ? (n - i) / 3 * 3 : lote;
        if (Sobra() < 36 + p) {
            s_faltou = 1;
            return;
        }
        /* o cabeçalho leva os 2 pesos do morph no z e no w (em float) */
        packet2_utils_vu_open_unpack(s_cur, 0, 1);
        packet2_add_u32(s_cur, (u32)k);
        packet2_add_u32(s_cur, (u32)p);
        packet2_add_u32(s_cur, w0);
        packet2_add_u32(s_cur, w1);
        packet2_add_data(s_cur, (void *)m, 4);
        packet2_add_data(s_cur, (void *)ESCALA, 1);
        packet2_add_data(s_cur, (void *)DESLOC, 1);
        if (p > 0) {
            packet2_add_data(s_cur, (void *)prefixo, (u32)p);
            ContarTex0(prefixo, p);
        }
        packet2_add_u64(s_cur, GIF_SET_TAG(k, 1, 1, prim, GIF_FLG_PACKED, 3));
        packet2_add_u64(s_cur, DRAW_STQ2_REGLIST);
        packet2_utils_vu_close_unpack(s_cur);
        u32 base = 8 + (u32)p;
        packet2_utils_vu_add_unpack_data(s_cur, base, (void *)(pos + i), (u32)k, 1);
        packet2_utils_vu_add_unpack_data(s_cur, base + (u32)k, (void *)(cor + i), (u32)k, 1);
        packet2_utils_vu_add_unpack_data(s_cur, base + 2 * (u32)k, st ? (void *)(st + i) : (void *)s_st_zero, (u32)k, 1);
        packet2_utils_vu_add_unpack_data(s_cur, base + 3 * (u32)k, (void *)(skin + i), (u32)k, 1);
        packet2_utils_vu_add_unpack_data(s_cur, base + 4 * (u32)k, (void *)(nrm + i), (u32)k, 1);
        /* os deltas intercalados (delta0, delta1 de cada vértice): 2k qwords */
        packet2_utils_vu_add_unpack_data(s_cur, base + 5 * (u32)k, (void *)(delta + 2 * i), 2 * (u32)k, 1);
        packet2_utils_vu_add_start_program(s_cur, s_end[VU1E_MORPH]);
        s_tri += k / 3;
        s_lotes++;
    }
}

void Vu1_ObjetoSkin(MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, const u32 (*skin)[4], int n, const qword_t *prefixo, int p)
{
    ObjetoSkin("Vu1_ObjetoSkin", m, pos, cor, st, skin, 0, n, prefixo, p);
}

void Vu1_ObjetoSkinLuz(MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, const u32 (*skin)[4], const VECTOR *nrm, int n,
                       const qword_t *prefixo, int p)
{
    ObjetoSkin("Vu1_ObjetoSkinLuz", m, pos, cor, st, skin, nrm, n, prefixo, p);
}

void Vu1_ObjetoSkinCasco(MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const u32 (*skin)[4], int n, float f, const qword_t *prefixo, int p)
{
    if (!Doutor_Matriz("Vu1_ObjetoSkinCasco", (const float *)m)) return;
    u64 prim = GIF_SET_PRIM(PRIM_TRIANGLE, 1, 0, 0, 0, 0, 0, 0, 0);
    u32 fw;
    memcpy(&fw, &f, 4);
    const int lote = LoteCabe(VU1_LOTE_SKIN, 9, p, 7, 3); /* P09: o mesmo lote da entrada com skin */
    if (!lote) {
        RecusarPrefixo("Vu1_ObjetoSkinCasco", p);
        return;
    }
    for (int i = 0; i + 3 <= n; i += lote) {
        int k = n - i < lote ? (n - i) / 3 * 3 : lote;
        if (Sobra() < 32 + p) {
            s_faltou = 1;
            return;
        }
        /* o cabeçalho leva o f no z (em float); o resto é o lote da entrada com skin (o S/T zerado) */
        packet2_utils_vu_open_unpack(s_cur, 0, 1);
        packet2_add_u32(s_cur, (u32)k);
        packet2_add_u32(s_cur, (u32)p);
        packet2_add_u32(s_cur, fw);
        packet2_add_u32(s_cur, 0);
        packet2_add_data(s_cur, (void *)m, 4);
        packet2_add_data(s_cur, (void *)ESCALA, 1);
        packet2_add_data(s_cur, (void *)DESLOC, 1);
        if (p > 0) {
            packet2_add_data(s_cur, (void *)prefixo, (u32)p);
            ContarTex0(prefixo, p);
        }
        packet2_add_u64(s_cur, GIF_SET_TAG(k, 1, 1, prim, GIF_FLG_PACKED, 3));
        packet2_add_u64(s_cur, DRAW_STQ2_REGLIST);
        packet2_utils_vu_close_unpack(s_cur);
        u32 base = 8 + (u32)p;
        packet2_utils_vu_add_unpack_data(s_cur, base, (void *)(pos + i), (u32)k, 1);
        packet2_utils_vu_add_unpack_data(s_cur, base + (u32)k, (void *)(cor + i), (u32)k, 1);
        packet2_utils_vu_add_unpack_data(s_cur, base + 2 * (u32)k, (void *)s_st_zero, (u32)k, 1);
        packet2_utils_vu_add_unpack_data(s_cur, base + 3 * (u32)k, (void *)(skin + i), (u32)k, 1);
        packet2_utils_vu_add_start_program(s_cur, s_end[VU1E_SKINCASCO]);
        s_tri += k / 3;
        s_lotes++;
    }
}

void Vu1_Enviar(void)
{
    packet2_chain_open_cnt(s_cur, 0, 0, 0);
    packet2_vif_flush(s_cur, 0);
    packet2_vif_nop(s_cur, 0);
    packet2_chain_close_tag(s_cur);
    packet2_utils_vu_add_end_tag(s_cur);
#ifdef PS2_UCAB
    __asm__ __volatile__("sync.l"); /* o que ficou no buffer do UCAB chega à RAM antes do doutor ler e do DMA */
#endif
    Esperar_Dma(DMA_CHANNEL_VIF1, "Vu1_Enviar"); /* P39: preso, mostra a tela de crash com o canal (não congela calado) */
    /* o doutor confere a cadeia inteira antes (o envio faz o FlushCache): com erro, este quadro não vai */
    if (!Doutor_ValidarCadeia(s_cur->base, 1, 1)) return;
    if (Captura_Pedida()) Captura_Cadeia(s_cur->base, 1); /* M13: a cadeia inteira em host:quadro.bin */
    dma_channel_send_packet2(s_cur, DMA_CHANNEL_VIF1, 1);
}

/* a VU1 parou (o bit VBS1 do VPU-STAT, o registrador de controle 29 da COP2) */
static void EsperarVu1(void)
{
    int st, voltas = 0;
    do {
        __asm__ __volatile__("cfc2 %0, $vi29" : "=r"(st));
    } while ((st & 0x100) && ++voltas < 10000000);
}

int Vu1_TesteSkin(char *msg, int max)
{
    /* osso 0: anda +1 em X; osso 1: gira 90 graus em Y (x -> -z, z -> x) e sobe 0,5 */
    static VECTOR pal[2][4] __attribute__((aligned(16))) = {
        { { 1, 0, 0, 0 }, { 0, 1, 0, 0 }, { 0, 0, 1, 0 }, { 1, 0, 0, 1 } },
        { { 0, 0, -1, 0 }, { 0, 1, 0, 0 }, { 1, 0, 0, 0 }, { 0, 0.5f, 0, 1 } },
    };
    static VECTOR pos[3] __attribute__((aligned(16))) = { { 0.5f, 1.0f, 0.2f, 1 }, { -1.0f, 0.3f, 0.4f, 1 }, { 0.8f, -0.6f, -0.5f, 1 } };
    static u32 cor[3][4] __attribute__((aligned(16))) = { { 200, 10, 20, 128 }, { 30, 210, 40, 128 }, { 50, 60, 220, 128 } };
    static u32 skin[3][4] __attribute__((aligned(16)));
    static MATRIX mvp __attribute__((aligned(16))) = { 0.1f, 0, 0, 0, 0, 0.1f, 0, 0, 0, 0, 0.01f, 0, 0.05f, -0.02f, 0, 1 };
    const float pesos[3][2] = { { 0.75f, 0.25f }, { 1.0f, 0.0f }, { 0.5f, 0.5f } };
    const int ossos[3][2] = { { 0, 1 }, { 0, 0 }, { 1, 0 } };
    for (int i = 0; i < 3; i++) {
        skin[i][0] = (u32)(VU1_PALETA + 4 * ossos[i][0]);
        skin[i][1] = (u32)(VU1_PALETA + 4 * ossos[i][1]);
        memcpy(&skin[i][2], &pesos[i][0], 4);
        memcpy(&skin[i][3], &pesos[i][1], 4);
    }
    /* a memória de dados zerada (a saída antiga não pode passar por certa) */
    volatile u32 *mem = (volatile u32 *)0x1100C000;
    EsperarVu1();
    for (int i = 0; i < 1024 * 4; i++) mem[i] = 0;
    Vu1_Comecar();
    Vu1_Paleta((const VECTOR(*)[4])pal, 2);
    Vu1_ObjetoSkin(mvp, pos, (const u32(*)[4])cor, 0, (const u32(*)[4])skin, 3, 0, 0);
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    EsperarVu1();
    /* a conta no EE: p = (osso0 * v) * peso0 + (osso1 * v) * peso1; depois a matriz, o Q, a escala e o deslocamento */
    int esp[3][3];
    for (int i = 0; i < 3; i++) {
        float p[3] = { 0, 0, 0 };
        for (int b = 0; b < 2; b++) {
            const VECTOR *c = pal[ossos[i][b]];
            for (int e = 0; e < 3; e++) p[e] += (c[0][e] * pos[i][0] + c[1][e] * pos[i][1] + c[2][e] * pos[i][2] + c[3][e]) * pesos[i][b];
        }
        float cl[4];
        for (int e = 0; e < 4; e++) cl[e] = mvp[e] * p[0] + mvp[4 + e] * p[1] + mvp[8 + e] * p[2] + mvp[12 + e];
        for (int e = 0; e < 3; e++) esp[i][e] = (int)((cl[e] / cl[3] * ESCALA[e] + DESLOC[e]) * 16.0f);
    }
    /* a saída (prefixo 0): GIFTAG em TOP + 20, depois S/T, RGBA e XYZ de cada vértice; o TOP é 0 ou 448 */
    const int bases[2] = { VU1_BASE, VU1_BASE + VU1_METADE };
    int achou = -1, dif = 0, cor_ok = 1;
    for (int h = 0; h < 2 && achou < 0; h++) {
        int o = (bases[h] + 21) * 4, pior = 0;
        int ok = 1;
        for (int i = 0; i < 3; i++) {
            for (int e = 0; e < 3; e++) {
                int d = (int)mem[o + i * 12 + 8 + e] - esp[i][e];
                if (d < 0) d = -d;
                if (e == 2) d /= 4096; /* o Z (2^27 * 16) tem só 24 bits de precisão no float */
                if (d > pior) pior = d;
            }
            for (int e = 0; e < 4; e++)
                if (mem[o + i * 12 + 4 + e] != cor[i][e]) cor_ok = 0;
        }
        if (mem[o + 8] == 0 && mem[o + 9] == 0) ok = 0; /* nada escrito nesta metade */
        if (ok) {
            achou = h;
            dif = pior;
        } else cor_ok = 1;
    }
    int ok = achou >= 0 && dif <= 2 && cor_ok;
    snprintf(msg, (size_t)max, "skin de 2 ossos na VU1: %s; vertice 0 em (%d, %d), o EE calculou (%d, %d); diferenca maior %d (em 1/16 de pixel)%s",
             achou < 0 ? "nada na saida" : (achou ? "metade 448" : "metade 0"), achou < 0 ? 0 : (int)mem[(bases[achou] + 21) * 4 + 8],
             achou < 0 ? 0 : (int)mem[(bases[achou] + 21) * 4 + 9], esp[0][0], esp[0][1], dif, cor_ok ? "" : "; a cor nao bateu");
    return ok;
}

/* ------------------------------------------------------------------ a recarga do microprograma (DT-103) */

#define VIF1_STAT (*(volatile u32 *)0x10003C00)
#define VIF1_TOPS (*(volatile u32 *)0x10003CC0)
static u32 s_dbf_antes, s_tops_antes;
static int s_dbf_igual;


int Vu1_Recarregar(const void *programa, u32 bytes, char *msg, int max)
{
    u32 end[VU1_ENTRADAS];
    if (Vu1_LerTabela(programa, bytes, end) != VU1_ENTRADAS) {
        snprintf(msg, (size_t)max, "recusado: %u bytes sem a tabela de entradas da engine (\"VUT1\", %d entradas dentro do codigo, ate 16 KB)", (unsigned)bytes,
                 VU1_ENTRADAS);
        return 0;
    }
    if ((u32)programa & 15) {
        snprintf(msg, (size_t)max, "recusado: o programa tem de estar alinhado a 16 bytes na RAM (o MPG o le por referencia)");
        return 0;
    }
    /* entre dois quadros: a cadeia anterior acabou (o FLUSH do fim) e a VU1 parou; o MPG lê o programa por referência e o
     * DMA acaba antes de voltar */
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    EsperarVu1();
    /* o buffer duplo (item 52): nada de lote no meio. O VIF1_STAT (EE User's Manual 6.0, "VIF1_STAT"): VPS (bits 1:0) = 0 a
     * VIF1 parada, VEW (bit 2) = 0 a VU1 sem microprograma, FQC (bits 28:24) = 0 o FIFO vazio; o DBF (bit 7, qual metade:
     * TOPS = BASE ou BASE + OFFSET) só muda com MSCAL/MSCALF/MSCNT, então o MPG não troca a metade da vez */
    int voltas = 0;
    while ((VIF1_STAT & (3u | 4u | (0x1Fu << 24))) && ++voltas < 10000000)
        ;
    s_dbf_antes = VIF1_STAT & 0x80u;
    s_tops_antes = VIF1_TOPS;
    if (VIF1_STAT & (3u | 4u | (0x1Fu << 24))) {
        snprintf(msg, (size_t)max, "recusado: a VIF1 ou a VU1 nao pararam (VIF1_STAT %08X): o lote do quadro ainda roda", (unsigned)VIF1_STAT);
        return 0;
    }
    u32 *prog = (u32 *)programa;
    u32 tam = packet2_utils_get_packet_size_for_program(prog, prog + bytes / 4) + 1;
    packet2_t *p = packet2_create(tam, P2_TYPE_NORMAL, P2_MODE_CHAIN, 1);
    if (!p) {
        snprintf(msg, (size_t)max, "sem memoria para o pacote do MPG");
        return 0;
    }
    packet2_vif_add_micro_program(p, 0, prog, prog + bytes / 4);
    packet2_utils_vu_add_end_tag(p);
    dma_channel_send_packet2(p, DMA_CHANNEL_VIF1, 1);
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    packet2_free(p);
    memcpy(s_end, end, sizeof s_end);
    s_instrucoes = bytes / 8;
    DoutorVu1 dv = { VU1_METADE, VU1_PALETA, (int)s_instrucoes, (int)s_end[0] };
    Doutor_Vu1(&dv);
    s_dbf_igual = (VIF1_STAT & 0x80u) == s_dbf_antes && VIF1_TOPS == s_tops_antes;
    snprintf(msg, (size_t)max, "microprograma de %u bytes na VU1; a entrada Cor em %u, a Morph em %u; o buffer duplo %s (TOPS %u)", (unsigned)bytes,
             (unsigned)s_end[VU1E_COR], (unsigned)s_end[VU1E_MORPH], s_dbf_igual ? "na mesma metade" : "MUDOU", (unsigned)VIF1_TOPS);
    return 1;
}

static int Vu1_RecargaManteveBuffer(void) { return s_dbf_igual; }

static int Vu1_RecarregarOriginal(void)
{
    char m[160];
    return Vu1_Recarregar(&VU1Motor_Inicio, (u32)((&VU1Motor_Fim - &VU1Motor_Inicio) * 4), m, sizeof m);
}

int Vu1_TesteRecarga(int host, char *msg, int max)
{
    u32 bytes = (u32)((&VU1Motor_Fim - &VU1Motor_Inicio) * 4), orig[VU1_ENTRADAS];
    memcpy(orig, s_end, sizeof orig);
    char m[200], sk[300];
    /* 1. o mesmo microprograma pelo caminho da recarga: aceito, as mesmas entradas, o skin certo depois */
    int r1 = Vu1_Recarregar(&VU1Motor_Inicio, bytes, m, sizeof m) && Vu1_RecargaManteveBuffer() && memcmp(orig, s_end, sizeof orig) == 0 &&
             Vu1_TesteSkin(sk, sizeof sk);
    /* 2. estragado: sem a palavra "VUT1" e com uma entrada dentro da própria tabela: recusados, as entradas de antes ficam */
    u32 *ruim = (u32 *)Mapa_Rascunho(); /* (o rascunho da arena: 16 KB dele) */
    memcpy(ruim, &VU1Motor_Inicio, bytes);
    ruim[0] ^= 1u;
    int r2 = !Vu1_Recarregar(ruim, bytes, m, sizeof m);
    ruim[0] ^= 1u;
    ruim[2 + VU1E_SKIN] = 1u;
    r2 = r2 && !Vu1_Recarregar(ruim, bytes, m, sizeof m) && memcmp(orig, s_end, sizeof orig) == 0;
    /* 3. com o host: do PC, o host:vu1.bin (o ps1cli ps2 recarregar --vu1): as entradas no lugar novo, o skin, o morph e a
     *    luz certos com ele e o original de volta */
    char extra[200] = " (sem o host:vu1.bin)";
    int r3 = 1;
    int n = host ? Disco_LerArquivo("host:vu1.bin", ruim, 16384) : -1;
    if (n > 0) {
        u32 novo[VU1_ENTRADAS];
        int andou = Vu1_LerTabela(ruim, (u32)n, novo) == VU1_ENTRADAS ? (int)novo[VU1E_COR] - (int)orig[VU1E_COR] : 0;
        char lm[300];
        int ok_n = Vu1_Recarregar(ruim, (u32)n, m, sizeof m) && Vu1_RecargaManteveBuffer();
        int sk_ok = ok_n && Vu1_TesteSkin(sk, sizeof sk), mo_ok = ok_n && Vu1_TesteMorph(lm, sizeof lm), lz_ok = ok_n && Vu1_TesteLuz(lm, sizeof lm);
        int volta = Vu1_RecarregarOriginal() && memcmp(orig, s_end, sizeof orig) == 0 && Vu1_TesteSkin(lm, sizeof lm);
        r3 = ok_n && sk_ok && mo_ok && lz_ok && volta;
        snprintf(extra, sizeof extra, "; o host:vu1.bin (%d bytes): as entradas andaram %d instrucoes, SKINVU %s, MORPHVU %s, LUZTEST %s; o original de volta %s", n, andou,
                 sk_ok ? "certo" : "ERRADO", mo_ok ? "certo" : "ERRADO", lz_ok ? "certo" : "ERRADO", volta ? "certo" : "ERRADO");
    }
    snprintf(msg, (size_t)max, "o mesmo pela recarga %s (buffer duplo igual); estragados %s%s", r1 ? "aceito e certo" : "ERRADO",
             r2 ? "recusados" : "ACEITOS", extra);
    return r1 && r2 && r3 ? (n > 0 ? 2 : 1) : 0;
}

/* ------------------------------------------------------------------ o morph (DT-102) */

int Vu1_TesteMorph(char *msg, int max)
{
    /* os mesmos 2 ossos do SKINVU; 3 vértices com 2 alvos de morph (deltas diferentes em cada um) e os pesos 0,6 e 0,3 */
    static VECTOR pal[2][4] __attribute__((aligned(16))) = {
        { { 1, 0, 0, 0 }, { 0, 1, 0, 0 }, { 0, 0, 1, 0 }, { 1, 0, 0, 1 } },
        { { 0, 0, -1, 0 }, { 0, 1, 0, 0 }, { 1, 0, 0, 0 }, { 0, 0.5f, 0, 1 } },
    };
    static VECTOR pos[3] __attribute__((aligned(16))) = { { 0.5f, 1.0f, 0.2f, 1 }, { -1.0f, 0.3f, 0.4f, 1 }, { 0.8f, -0.6f, -0.5f, 1 } };
    static VECTOR nrm[3] __attribute__((aligned(16))) = { { 0, 1, 0, 0 }, { 1, 0, 0, 0 }, { 0, 0, 1, 0 } };
    static VECTOR delta[6] __attribute__((aligned(16))) = {
        { 0.3f, 0.0f, 0.0f, 0 }, { 0.0f, 0.4f, 0.0f, 0 }, { 0.0f, 0.0f, -0.2f, 0 }, { 0.1f, 0.1f, 0.1f, 0 }, { -0.5f, 0.2f, 0.0f, 0 }, { 0, 0, 0, 0 },
    };
    static u32 cor[3][4] __attribute__((aligned(16))) = { { 200, 10, 20, 128 }, { 30, 210, 40, 128 }, { 50, 60, 220, 128 } };
    static u32 skin[3][4] __attribute__((aligned(16)));
    static MATRIX mvp __attribute__((aligned(16))) = { 0.1f, 0, 0, 0, 0, 0.1f, 0, 0, 0, 0, 0.01f, 0, 0.05f, -0.02f, 0, 1 };
    const float pesos_osso[3][2] = { { 0.75f, 0.25f }, { 1.0f, 0.0f }, { 0.5f, 0.5f } };
    const int ossos[3][2] = { { 0, 1 }, { 0, 0 }, { 1, 0 } };
    const float pm[2] = { 0.6f, 0.3f };
    for (int i = 0; i < 3; i++) {
        skin[i][0] = (u32)(VU1_PALETA + 4 * ossos[i][0]);
        skin[i][1] = (u32)(VU1_PALETA + 4 * ossos[i][1]);
        memcpy(&skin[i][2], &pesos_osso[i][0], 4);
        memcpy(&skin[i][3], &pesos_osso[i][1], 4);
    }
    volatile u32 *mem = (volatile u32 *)0x1100C000;
    EsperarVu1();
    for (int i = 0; i < 1024 * 4; i++) mem[i] = 0;
    Vu1_Comecar();
    Vu1_Paleta((const VECTOR(*)[4])pal, 2);
    Vu1_ObjetoSkinMorphLuz(mvp, pos, (const u32(*)[4])cor, 0, (const u32(*)[4])skin, nrm, delta, pm, 3, 0, 0);
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    EsperarVu1();
    /* a conta no EE: b = pos + 0,6 * delta0 + 0,3 * delta1; p = (osso0 * b) * peso0 + (osso1 * b) * peso1; a matriz, o Q */
    int esp[3][3];
    float sem[3][2]; /* o XY sem o morph (para o teste saber que o morph mudou alguma coisa) */
    for (int i = 0; i < 3; i++)
        for (int com = 0; com < 2; com++) {
            float b[3], p[3] = { 0, 0, 0 };
            for (int e = 0; e < 3; e++) b[e] = pos[i][e] + (com ? pm[0] * delta[2 * i][e] + pm[1] * delta[2 * i + 1][e] : 0.0f);
            for (int k = 0; k < 2; k++) {
                const VECTOR *c = pal[ossos[i][k]];
                for (int e = 0; e < 3; e++) p[e] += (c[0][e] * b[0] + c[1][e] * b[1] + c[2][e] * b[2] + c[3][e]) * pesos_osso[i][k];
            }
            float cl[4];
            for (int e = 0; e < 4; e++) cl[e] = mvp[e] * p[0] + mvp[4 + e] * p[1] + mvp[8 + e] * p[2] + mvp[12 + e];
            for (int e = 0; e < 3; e++) {
                float t = (cl[e] / cl[3] * ESCALA[e] + DESLOC[e]) * 16.0f;
                if (com) esp[i][e] = (int)t;
                else if (e < 2) sem[i][e] = t;
            }
        }
    /* a saída (prefixo 0): 7 regiões de entrada de 3 qwords (as 5 de 1 por vértice e os deltas, 2 por vértice) a partir de
     * 8 = a GIFTAG em 29; depois S/T, RGBA e XYZ de cada vértice */
    const int bases[2] = { VU1_BASE, VU1_BASE + VU1_METADE };
    int achou = -1, pior = 0, mudou = 0;
    for (int h = 0; h < 2 && achou < 0; h++) {
        int o = (bases[h] + 30) * 4;
        if (mem[o + 8] == 0 && mem[o + 9] == 0) continue;
        achou = h;
        for (int i = 0; i < 3; i++)
            for (int e = 0; e < 3; e++) {
                int d = (int)mem[o + i * 12 + 8 + e] - esp[i][e];
                if (d < 0) d = -d;
                if (e == 2) d /= 4096;
                if (d > pior) pior = d;
                if (e < 2 && fabsf((float)mem[o + i * 12 + 8 + e] - sem[i][e]) > 16.0f) mudou++;
            }
    }
    int o = achou < 0 ? 0 : (bases[achou] + 30) * 4;
    snprintf(msg, (size_t)max, "skin + morph (2 alvos, pesos 0,6 e 0,3) + luz na VU1: %s; vertice 0 em (%d, %d), o EE calculou (%d, %d); diferenca maior %d; %d coordenadas mudaram com o morph",
             achou < 0 ? "nada na saida" : (achou ? "metade 448" : "metade 0"), achou < 0 ? 0 : (int)mem[o + 8], achou < 0 ? 0 : (int)mem[o + 9], esp[0][0], esp[0][1],
             pior, mudou);
    return achou >= 0 && pior <= 2 && mudou >= 4;
}

/* ------------------------------------------------------------------ o TPC da VU1 (DT-101) */

/* só um MSCAL na entrada dada (sem esperar a VU1 acabar: o FLUSH do pacote espera o lote anterior) */
static int Mscal(u32 end)
{
    packet2_t *p = packet2_create(4, P2_TYPE_NORMAL, P2_MODE_CHAIN, 1);
    if (!p) return 0;
    packet2_utils_vu_add_start_program(p, end);
    packet2_utils_vu_add_end_tag(p);
    dma_channel_send_packet2(p, DMA_CHANNEL_VIF1, 1);
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    packet2_free(p);
    return 1;
}

int Vu1_TesteTpc(char *msg, int max)
{
    /* 1. a VU1TesteTpc para pelo bit E na 2ª instrução: o TPC fica 3 instruções depois do começo (o E, o atraso e a
     *    parada: VU User's Manual, figura 3-19) */
    u32 t = s_end[VU1E_TESTETPC], l = s_end[VU1E_LACO];
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    EsperarVu1();
    if (!Mscal(t)) {
        snprintf(msg, (size_t)max, "sem memoria para o pacote");
        return 0;
    }
    EsperarVu1();
    u32 st1 = Crash_VpuStat(), tpc1 = Crash_LerTpcVu1();
    /* o diagnóstico: o VI01 da VU1 (0x421; a entrada de teste põe 0x123) e um qword da memória comum da VU0 escrito
     * pelo EE (0x11004050) e lido pela VU0 (o VILWR em modo macro funciona?) */
    u32 vi01 = Crash_LerVu0(0x421u);
    volatile u32 *vu0 = (volatile u32 *)0x11004050;
    u32 guarda = vu0[0];
    vu0[0] = 0xBEEFu;
    u32 vu0_lido = Crash_LerVu0(5u);
    vu0[0] = guarda;
    u32 d1 = 0;
    const char *n1 = Vu1_NomeDoEndereco(tpc1, &d1);
    int ok1 = !(st1 & 0x100) && tpc1 == t + 3;
    /* 2. o laço longo (16 x 32767 voltas): parado no meio pelo Force Break, o TPC cai dentro do laço (as instruções
     *    l..l+10) e o VPU-STAT marca o VFS1; se a VU1 já tinha acabado (um emulador que roda a VU1 de uma vez só), o TPC
     *    é o do fim (l + 12) */
    Mscal(l);
    u32 st_antes = Crash_VpuStat();
    int f = Crash_PararVu1();
    u32 st2 = Crash_VpuStat(), tpc2 = f < 0 ? 0 : Crash_LerTpcVu1();
    int ok2 = f == 1 ? (tpc2 >= l && tpc2 <= l + 10 && (st2 & 0x800)) : (f == 0 && tpc2 == l + 12);
    if (f < 0) EsperarVu1(); /* não parou: espera o fim do laço */
    /* 3. depois do Force Break a VU1 roda de novo normalmente (a mesma conta do passo 1) */
    Mscal(t);
    EsperarVu1();
    u32 tpc3 = Crash_LerTpcVu1();
    int ok3 = tpc3 == t + 3;
    snprintf(msg, (size_t)max, "TPC (VILWR 0x43A): pelo E %04X (esp. %04X=%s+%u); laco %04X..%04X %s TPC %04X STAT %03X>%03X; de novo %04X; VI01 %04X (0123); VU0 %04X (BEEF)",
             (unsigned)tpc1, (unsigned)(t + 3), n1 ? n1 : "?", (unsigned)d1, (unsigned)l, (unsigned)(l + 12),
             f == 1 ? "parado pelo Force Break" : (f == 0 ? "ja acabado" : "NAO PAROU"), (unsigned)tpc2, (unsigned)(st_antes & 0xFFF),
             (unsigned)(st2 & 0xFFF), (unsigned)tpc3, (unsigned)vi01, (unsigned)vu0_lido);
    /* o VILWR em modo macro funciona (a memória comum da VU0 voltou certa), mas os registradores da VU1 vieram todos 0:
     * o emulador não tem o mapa 0x400..0x43F (medido no Play!; o PCSX2 tem). Não é a engine: SKIP com o motivo */
    if (vu0_lido == 0xBEEFu && vi01 == 0 && tpc1 == 0 && tpc3 == 0) return -1;
    return ok1 && ok2 && ok3;
}

int Vu1_Triangulos(void) { return s_tri; }
int Vu1_Lotes(void) { return s_lotes; }
int Vu1_TrocasTextura(void) { return s_trocas_quadro; }
int Vu1_Faltou(void) { return s_faltou; }
/* HE12: os qwords que a cadeia do quadro montado usou e o tamanho do pacote (o VU1PICO do main.c) */
int Vu1_Usado(void) { return s_cur ? (int)packet2_get_qw_count(s_cur) : 0; }
int Vu1_PacoteQw(void) { return VU1_PACOTE_QW; }

/* a cor de saída dos 3 vértices de um lote de teste (a GIFTAG em TOP + giftag, cada vértice com passo qwords e a cor no
 * qword rgba dele), na metade do buffer duplo em que o lote rodou; -1 = nada na saída */
static int LerSaida(int giftag, int passo, int rgba, u32 lido[3][4])
{
    volatile u32 *mem = (volatile u32 *)0x1100C000;
    const int bases[2] = { VU1_BASE, VU1_BASE + VU1_METADE };
    for (int h = 0; h < 2; h++) {
        int o = (bases[h] + giftag + 1) * 4;
        int algo = 0;
        for (int i = 0; i < 3; i++)
            for (int e = 0; e < 4; e++) {
                lido[i][e] = mem[o + (i * passo + rgba) * 4 + e];
                if (lido[i][e]) algo = 1;
            }
        if (algo) return h;
    }
    return -1;
}

int Vu1_TesteLuz(char *msg, int max)
{
    static VECTOR pos[3] __attribute__((aligned(16))) = { { 0.5f, 1.0f, 0.2f, 1 }, { -1.0f, 0.3f, 0.4f, 1 }, { 0.8f, -0.6f, -0.5f, 1 } };
    static u32 cor[3][4] __attribute__((aligned(16))) = { { 200, 100, 50, 128 }, { 30, 250, 120, 128 }, { 128, 128, 128, 128 } };
    static VECTOR nrm[3] __attribute__((aligned(16))) = { { 0, 1, 0, 0 }, { 0.6f, 0, 0.8f, 0 }, { 0, -1, 0, 0 } };
    static MATRIX mvp __attribute__((aligned(16))) = { 0.1f, 0, 0, 0, 0, 0.1f, 0, 0, 0, 0, 0.01f, 0, 0.05f, -0.02f, 0, 1 };
    /* o skin: osso 0 parado, osso 1 gira 90 graus em Y (x -> -z, z -> x); vértice 0 meio a meio, 1 só no osso 1 */
    static VECTOR pal[2][4] __attribute__((aligned(16))) = {
        { { 1, 0, 0, 0 }, { 0, 1, 0, 0 }, { 0, 0, 1, 0 }, { 0, 0, 0, 1 } },
        { { 0, 0, -1, 0 }, { 0, 1, 0, 0 }, { 1, 0, 0, 0 }, { 0, 0.5f, 0, 1 } },
    };
    static u32 skin[3][4] __attribute__((aligned(16)));
    const float pesos[3][2] = { { 0.5f, 0.5f }, { 0.0f, 1.0f }, { 1.0f, 0.0f } };
    for (int i = 0; i < 3; i++) {
        skin[i][0] = VU1_PALETA;
        skin[i][1] = VU1_PALETA + 4;
        memcpy(&skin[i][2], &pesos[i][0], 4);
        memcpy(&skin[i][3], &pesos[i][1], 4);
    }
    /* uma luz de teste que passa do teto (255) num canal e zera noutro (a normal para baixo) */
    Luz_Direcional(0, 0, 1, 0, 1.0f, 0.5f, 0.25f);
    Luz_Direcional(1, 1, 0, 0, 0.3f, 0.6f, 0.9f);
    Luz_Direcional(2, 0, 0, 0, 0, 0, 0);
    Luz_Ambiente(0.2f, 0.3f, 0.1f);
    /* as normais do skin no EE: (rotação do osso 0 * n) * peso0 + (rotação do osso 1 * n) * peso1 */
    VECTOR nskin[3];
    for (int i = 0; i < 3; i++) {
        for (int e = 0; e < 3; e++) {
            nskin[i][e] = 0.0f;
            for (int b = 0; b < 2; b++)
                nskin[i][e] += (pal[b][0][e] * nrm[i][0] + pal[b][1][e] * nrm[i][1] + pal[b][2][e] * nrm[i][2]) * pesos[i][b];
        }
        nskin[i][3] = 0.0f;
    }
    int pior = 0, nada = 0, alfa_ok = 1;
    for (int t = 0; t < 2; t++) {
        volatile u32 *mem = (volatile u32 *)0x1100C000;
        EsperarVu1();
        for (int i = 0; i < 1024 * 4; i++) mem[i] = 0;
        Vu1_Comecar();
        if (t == 0) Vu1_ObjetoLuz(mvp, pos, (const u32(*)[4])cor, 0, nrm, 3, 0, 0);
        else {
            Vu1_Paleta((const VECTOR(*)[4])pal, 2);
            Vu1_ObjetoSkinLuz(mvp, pos, (const u32(*)[4])cor, 0, (const u32(*)[4])skin, nrm, 3, 0, 0);
        }
        Vu1_Enviar();
        dma_channel_wait(DMA_CHANNEL_VIF1, 0);
        EsperarVu1();
        /* as regiões de entrada começam em 8 (prefixo 0); com n = 3, a saída (a GIFTAG) vem depois delas: sem textura em
         * 8 + 3*3 = 17, 2 qwords por vértice (RGBA, XYZ); com skin em 8 + 5*3 = 23, 3 por vértice (S/T, RGBA, XYZ) */
        u32 lido[3][4];
        if (LerSaida(t == 0 ? 17 : 23, t == 0 ? 2 : 3, t == 0 ? 0 : 1, lido) < 0) {
            nada |= 1 << t;
            continue;
        }
        VECTOR cf[3], esp[3];
        for (int i = 0; i < 3; i++)
            for (int e = 0; e < 4; e++) cf[i][e] = (float)cor[i][e] * (1.0f / 128.0f);
        Luz_Cores(esp, cf, t == 0 ? nrm : nskin, 3);
        for (int i = 0; i < 3; i++) {
            for (int e = 0; e < 3; e++) {
                int d = (int)lido[i][e] - (int)(esp[i][e] * 128.0f);
                if (d < 0) d = -d;
                if (d > pior) pior = d;
            }
            if (lido[i][3] != cor[i][3]) alfa_ok = 0;
        }
    }
    Luz_Neutra(); /* volta a de fábrica (o teste roda antes do jogo) */
    snprintf(msg, (size_t)max, "luz SH na VU1 (3 luzes + ambiente, sem textura e com skin): diferenca maior %d por canal para a conta do EE%s%s%s",
             pior, nada & 1 ? "; nada na saida sem textura" : "", nada & 2 ? "; nada na saida com skin" : "", alfa_ok ? "" : "; o alfa mudou");
    return !nada && pior <= 1 && alfa_ok;
}

int Vu1_TesteSkin4(char *msg, int max)
{
    /* 4 ossos: parado; +1 em X; gira 90 graus em Y e sobe 0,5; gira 90 graus em X (y -> z, z -> -y) e desce 0,3 */
    static VECTOR pal[4][4] __attribute__((aligned(16))) = {
        { { 1, 0, 0, 0 }, { 0, 1, 0, 0 }, { 0, 0, 1, 0 }, { 0, 0, 0, 1 } },
        { { 1, 0, 0, 0 }, { 0, 1, 0, 0 }, { 0, 0, 1, 0 }, { 1, 0, 0, 1 } },
        { { 0, 0, -1, 0 }, { 0, 1, 0, 0 }, { 1, 0, 0, 0 }, { 0, 0.5f, 0, 1 } },
        { { 1, 0, 0, 0 }, { 0, 0, 1, 0 }, { 0, -1, 0, 0 }, { 0, -0.3f, 0, 1 } },
    };
    static VECTOR pos[3] __attribute__((aligned(16))) = { { 0.5f, 1.0f, 0.2f, 1 }, { -1.0f, 0.3f, 0.4f, 1 }, { 0.8f, -0.6f, -0.5f, 1 } };
    static u32 cor[3][4] __attribute__((aligned(16))) = { { 200, 100, 50, 128 }, { 30, 250, 120, 128 }, { 128, 128, 128, 128 } };
    static VECTOR nrm[3] __attribute__((aligned(16))) = { { 0, 1, 0, 0 }, { 0.6f, 0, 0.8f, 0 }, { 0, 0, 1, 0 } };
    static MATRIX mvp __attribute__((aligned(16))) = { 0.1f, 0, 0, 0, 0, 0.1f, 0, 0, 0, 0, 0.01f, 0, 0.05f, -0.02f, 0, 1 };
    static u32 skin[3][4] __attribute__((aligned(16))), skin2[3][4] __attribute__((aligned(16)));
    /* o vértice 0 com 4 ossos, o 1 com 3 (o 4º com peso 0) e o 2 com 4 em outra ordem */
    const int ossos[3][4] = { { 0, 1, 2, 3 }, { 2, 0, 3, 1 }, { 3, 2, 1, 0 } };
    const float pesos[3][4] = { { 0.4f, 0.3f, 0.2f, 0.1f }, { 0.5f, 0.25f, 0.25f, 0.0f }, { 0.25f, 0.25f, 0.25f, 0.25f } };
    for (int i = 0; i < 3; i++) {
        skin[i][0] = (u32)(VU1_PALETA + 4 * ossos[i][0]);
        skin[i][1] = (u32)(VU1_PALETA + 4 * ossos[i][1]);
        memcpy(&skin[i][2], &pesos[i][0], 4);
        memcpy(&skin[i][3], &pesos[i][1], 4);
        skin2[i][0] = (u32)(VU1_PALETA + 4 * ossos[i][2]);
        skin2[i][1] = (u32)(VU1_PALETA + 4 * ossos[i][3]);
        memcpy(&skin2[i][2], &pesos[i][2], 4);
        memcpy(&skin2[i][3], &pesos[i][3], 4);
    }
    Luz_Direcional(0, 0, 1, 0, 1.0f, 0.5f, 0.25f);
    Luz_Direcional(1, 1, 0, 0, 0.3f, 0.6f, 0.9f);
    Luz_Direcional(2, 0, 0, 1, 0.2f, 0.2f, 0.7f);
    Luz_Ambiente(0.2f, 0.3f, 0.1f);
    /* a conta no EE: p = soma (osso * v) * peso; a normal pela rotação dos mesmos ossos */
    VECTOR nskin[3];
    int esp[3][2];
    for (int i = 0; i < 3; i++) {
        float p[3] = { 0, 0, 0 };
        for (int e = 0; e < 3; e++) nskin[i][e] = 0.0f;
        nskin[i][3] = 0.0f;
        for (int b = 0; b < 4; b++) {
            const VECTOR *c = pal[ossos[i][b]];
            for (int e = 0; e < 3; e++) {
                p[e] += (c[0][e] * pos[i][0] + c[1][e] * pos[i][1] + c[2][e] * pos[i][2] + c[3][e]) * pesos[i][b];
                nskin[i][e] += (c[0][e] * nrm[i][0] + c[1][e] * nrm[i][1] + c[2][e] * nrm[i][2]) * pesos[i][b];
            }
        }
        float cl[4];
        for (int e = 0; e < 4; e++) cl[e] = mvp[e] * p[0] + mvp[4 + e] * p[1] + mvp[8 + e] * p[2] + mvp[12 + e];
        for (int e = 0; e < 2; e++) esp[i][e] = (int)((cl[e] / cl[3] * ESCALA[e] + DESLOC[e]) * 16.0f);
    }
    volatile u32 *mem = (volatile u32 *)0x1100C000;
    EsperarVu1();
    for (int i = 0; i < 1024 * 4; i++) mem[i] = 0;
    Vu1_Comecar();
    Vu1_Paleta((const VECTOR(*)[4])pal, 4);
    Vu1_ObjetoSkin4Luz(mvp, pos, (const u32(*)[4])cor, 0, (const u32(*)[4])skin, (const u32(*)[4])skin2, nrm, 3, 0, 0);
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    EsperarVu1();
    /* as 6 regiões de entrada começam em 8 (prefixo 0): a GIFTAG em 8 + 6*3 = 26, 3 qwords por vértice (S/T, RGBA, XYZ) */
    u32 rgba[3][4], xyz[3][4];
    int h = LerSaida(26, 3, 1, rgba);
    LerSaida(26, 3, 2, xyz);
    int pior_xy = 0, pior_cor = 0;
    if (h >= 0) {
        VECTOR cf[3], ec[3];
        for (int i = 0; i < 3; i++)
            for (int e = 0; e < 4; e++) cf[i][e] = (float)cor[i][e] * (1.0f / 128.0f);
        Luz_Cores(ec, cf, nskin, 3);
        for (int i = 0; i < 3; i++) {
            for (int e = 0; e < 2; e++) {
                int d = (int)xyz[i][e] - esp[i][e];
                if (d < 0) d = -d;
                if (d > pior_xy) pior_xy = d;
            }
            for (int e = 0; e < 3; e++) {
                int d = (int)rgba[i][e] - (int)(ec[i][e] * 128.0f);
                if (d < 0) d = -d;
                if (d > pior_cor) pior_cor = d;
            }
        }
    }
    Luz_Neutra();
    snprintf(msg, (size_t)max, "skin de 3 e 4 ossos na VU1 (Skin4Luz): %s; vertice 0 em (%d, %d), o EE calculou (%d, %d); diferenca maior %d (1/16 de pixel) e %d por canal da cor",
             h < 0 ? "nada na saida" : (h ? "metade 448" : "metade 0"), h < 0 ? 0 : (int)xyz[0][0], h < 0 ? 0 : (int)xyz[0][1], esp[0][0], esp[0][1], pior_xy, pior_cor);
    return h >= 0 && pior_xy <= 2 && pior_cor <= 1;
}

/* P12: o Half-Lambert da VU1 contra a conta do EE (Luz_CoresHalfLambert): 1002 normais sorteadas pela CorLuz (334 lotes
 * de 3) e 3 pela TexLuz e pela SkinLuz, com 3 luzes de cores diferentes e a ambiente. Também conta quantos canais saem
 * diferentes da luz SH (prova que o laço HL rodou, e não o SH). */
int Vu1_TesteLuzHL(char *msg, int max)
{
    static VECTOR pos[3] __attribute__((aligned(16))) = { { 0.5f, 1.0f, 0.2f, 1 }, { -1.0f, 0.3f, 0.4f, 1 }, { 0.8f, -0.6f, -0.5f, 1 } };
    static u32 cor[3][4] __attribute__((aligned(16)));
    static VECTOR nrm[3] __attribute__((aligned(16)));
    static VECTOR st[3] __attribute__((aligned(16))) = { { 0, 0, 0, 0 }, { 1, 0, 0, 0 }, { 0, 1, 0, 0 } };
    static MATRIX mvp __attribute__((aligned(16))) = { 0.1f, 0, 0, 0, 0, 0.1f, 0, 0, 0, 0, 0.01f, 0, 0.05f, -0.02f, 0, 1 };
    /* o skin com o osso parado nos 2 (a normal passa igual: a conta do EE usa a mesma normal) */
    static VECTOR pal[1][4] __attribute__((aligned(16))) = { { { 1, 0, 0, 0 }, { 0, 1, 0, 0 }, { 0, 0, 1, 0 }, { 0, 0, 0, 1 } } };
    static u32 skin[3][4] __attribute__((aligned(16)));
    for (int i = 0; i < 3; i++) {
        const float um = 1.0f, zero = 0.0f;
        skin[i][0] = skin[i][1] = VU1_PALETA;
        memcpy(&skin[i][2], &um, 4);
        memcpy(&skin[i][3], &zero, 4);
    }
    int modo_antes = Luz_ModoAtual();
    Luz_Modo(LUZ_HALF_LAMBERT);
    Luz_Direcional(0, 0.3f, 1.0f, -0.2f, 1.2f, 0.8f, 0.5f);
    Luz_Direcional(1, -1.0f, 0.2f, 0.5f, 0.3f, 0.6f, 0.9f);
    Luz_Direcional(2, 0.1f, -0.4f, 1.0f, 0.5f, 0.2f, 0.4f);
    Luz_Ambiente(0.15f, 0.2f, 0.1f);
    u32 sem = 12345u;
    int pior = 0, nada = 0, alfa_ok = 1, vertices = 0, diferem = 0;
    const int rodadas = 334 + 2;
    for (int r = 0; r < rodadas; r++) {
        int t = r < 334 ? 0 : r - 333; /* 0 = CorLuz, 1 = TexLuz, 2 = SkinLuz */
        for (int i = 0; i < 3; i++) {
            float v[3], m2 = 0.0f;
            for (int e = 0; e < 3; e++) {
                sem = sem * 1103515245u + 12345u;
                v[e] = (float)((sem >> 8) & 0xFFFF) / 32767.5f - 1.0f;
                m2 += v[e] * v[e];
            }
            float m = sqrtf(m2 > 1e-6f ? m2 : 1.0f);
            for (int e = 0; e < 3; e++) nrm[i][e] = m2 > 1e-6f ? v[e] / m : (e == 1 ? 1.0f : 0.0f);
            nrm[i][3] = 0.0f;
            for (int e = 0; e < 3; e++) {
                sem = sem * 1103515245u + 12345u;
                cor[i][e] = (sem >> 16) & 0xFF;
            }
            cor[i][3] = 128;
        }
        volatile u32 *mem = (volatile u32 *)0x1100C000;
        EsperarVu1();
        for (int i = 0; i < 1024 * 4; i++) mem[i] = 0;
        Vu1_Comecar();
        if (t == 2) {
            Vu1_Paleta((const VECTOR(*)[4])pal, 1);
            Vu1_ObjetoSkinLuz(mvp, pos, (const u32(*)[4])cor, st, (const u32(*)[4])skin, nrm, 3, 0, 0);
        } else
            Vu1_ObjetoLuz(mvp, pos, (const u32(*)[4])cor, t == 1 ? st : 0, nrm, 3, 0, 0);
        Vu1_Enviar();
        dma_channel_wait(DMA_CHANNEL_VIF1, 0);
        EsperarVu1();
        /* as entradas começam em 8 + 8 (o Half-Lambert) com o prefixo 0; a saída (a GIFTAG) vem depois delas: CorLuz em
         * 16 + 3*3 = 25 (2 qwords por vértice), TexLuz em 16 + 4*3 = 28 e SkinLuz em 16 + 5*3 = 31 (3 por vértice) */
        u32 lido[3][4];
        if (LerSaida(t == 0 ? 25 : (t == 1 ? 28 : 31), t == 0 ? 2 : 3, t == 0 ? 0 : 1, lido) < 0) {
            nada |= 1 << t;
            continue;
        }
        VECTOR cf[3], esp[3], sh[3];
        for (int i = 0; i < 3; i++)
            for (int e = 0; e < 4; e++) cf[i][e] = (float)cor[i][e] * (1.0f / 128.0f);
        Luz_CoresHalfLambert(esp, cf, nrm, 3);
        Luz_Modo(LUZ_SH);
        Luz_Cores(sh, cf, nrm, 3);
        Luz_Modo(LUZ_HALF_LAMBERT);
        for (int i = 0; i < 3; i++) {
            for (int e = 0; e < 3; e++) {
                int d = (int)lido[i][e] - (int)(esp[i][e] * 128.0f);
                if (d < 0) d = -d;
                if (d > pior) pior = d;
                int ds = (int)lido[i][e] - (int)(sh[i][e] * 128.0f);
                if (ds > 2 || ds < -2) diferem++;
            }
            if (lido[i][3] != cor[i][3]) alfa_ok = 0;
            vertices++;
        }
    }
    Luz_Neutra(); /* volta a de fábrica (o teste roda antes do jogo) */
    Luz_Modo(modo_antes);
    snprintf(msg, (size_t)max, "Half-Lambert na VU1 (3 luzes + ambiente; CorLuz, TexLuz e SkinLuz): %d vertices, diferenca maior %d por canal "
             "para a conta do EE; %d canais diferentes da luz SH%s%s%s%s",
             vertices, pior, diferem, nada & 1 ? "; nada na saida da CorLuz" : "", nada & 2 ? "; nada na saida da TexLuz" : "",
             nada & 4 ? "; nada na saida da SkinLuz" : "", alfa_ok ? "" : "; o alfa mudou");
    return !nada && pior <= 1 && alfa_ok && vertices == 3 * rodadas && 2 * diferem > vertices;
}

int Vu1_TesteParticulas(char *msg, int max)
{
    /* 3 partículas com w = z: uma na frente, uma atrás da câmera (ADC) e uma colada na câmera (a metade máxima) */
    static VECTOR pos[3] __attribute__((aligned(16))) = { { 0.5f, 0.3f, 2.0f, 0.2f }, { 0.1f, 0.0f, -1.0f, 0.2f }, { 0.1f, 0.1f, 0.05f, 1.0f } };
    static u32 cor[3][4] __attribute__((aligned(16))) = { { 200, 100, 50, 128 }, { 10, 20, 30, 64 }, { 255, 255, 255, 5 } };
    static MATRIX m __attribute__((aligned(16))) = { 0.1f, 0, 0, 0, 0, 0.1f, 0, 0, 0, 0, 0.01f, 1, 0, 0, 0, 0 };
    const float tam[4] = { 300.0f, 280.0f, PART_METADE_MAX, -1e6f };
    volatile u32 *mem = (volatile u32 *)0x1100C000;
    EsperarVu1();
    for (int i = 0; i < 1024 * 4; i++) mem[i] = 0;
    Vu1_Comecar();
    Vu1_Particulas(m, tam, pos, (const u32(*)[4])cor, 3, 0, 0);
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    EsperarVu1();
    /* a saída: as entradas em 10..12 e 13..15, a GIFTAG em 16, depois 6 qwords por partícula */
    const int bases[2] = { VU1_BASE, VU1_BASE + VU1_METADE };
    int achou = -1;
    for (int h = 0; h < 2 && achou < 0; h++)
        if (mem[(bases[h] + 16) * 4] != 0) achou = h;
    int pior = 0, pior_i = -1, outros = 0, adc_ok = 1;
#ifdef PS2_TELA16
    const int z16 = 1;
#else
    const int z16 = 0;
#endif
    for (int i = 0; i < 3 && achou >= 0; i++) {
        u32 esp[6][4];
        Particulas_Projetar(m, tam, pos[i], cor[i], z16, esp);
        int o = (bases[achou] + 17 + 6 * i) * 4;
        for (int q = 0; q < 6; q++)
            for (int e = 0; e < 4; e++) {
                u32 v = mem[o + q * 4 + e], x = esp[q][e];
                if (q % 3 == 2 && e < 3) { /* o XYZ: até 2/16 de pixel (o Z: os 24 bits do float) */
                    if (esp[2][3] & 0x8000u) continue; /* com o ADC o GS não desenha: os cantos não importam */
                    int d = (int)(v - x);
                    if (d < 0) d = -d;
                    if (e == 2) d /= 4096;
                    if (d > pior) {
                        pior = d;
                        pior_i = i;
                    }
                } else if (q % 3 == 2 && e == 3) {
                    if ((v & 0x8000u) != (x & 0x8000u)) adc_ok = 0;
                } else if (v != x)
                    outros++;
            }
    }
    u32 adc1 = achou >= 0 ? mem[(bases[achou] + 17 + 6 + 2) * 4 + 3] & 0x8000u : 0u;
    snprintf(msg, (size_t)max, "particulas na VU1: %s; cantos a %d/16 px do EE (part. %d), %d UV/cor diferentes, ADC %s, a de tras %s",
             achou < 0 ? "nada na saida" : (achou ? "metade 448" : "metade 0"), pior, pior_i, outros, adc_ok ? "igual" : "diferente", adc1 ? "fora" : "DENTRO");
    return achou >= 0 && pior <= 2 && outros == 0 && adc_ok && adc1;
}

/* espera a VIF1 acabar, com prazo (o estresse quer saber se travou): 1 = acabou */
static int EsperarVif1(u32 prazo_ticks)
{
    u32 t0 = cpu_ticks();
    while (*(volatile u32 *)0x10009000 & 0x100) /* D1_CHCR.STR */
        if (cpu_ticks() - t0 > prazo_ticks) return 0;
    return 1;
}

int Vu1_EstresseDma(char *msg, int max)
{
    /* uma faixa em zigue-zague de 3002 vértices (3000 triângulos pequenos, perto do meio da tela), mandada 50 vezes em
     * 5 cadeias de 10: 150.000 triângulos pela VIF1 -> VU1 -> GS (o buffer duplo da VU1 trocando a cada lote) */
    enum { NV = 3002, VEZES = 10, CADEIAS = 5 };
    static VECTOR pos[NV] __attribute__((aligned(16)));
    static u32 cor[NV][4] __attribute__((aligned(16)));
    for (int k = 0; k < NV; k++) {
        pos[k][0] = (float)(k / 2) * 0.02f;
        pos[k][1] = (k & 1) ? 0.02f : 0.0f;
        pos[k][2] = 0.0f;
        pos[k][3] = 1.0f;
        cor[k][0] = 60;
        cor[k][1] = 90 + (u32)(k & 31);
        cor[k][2] = 140;
        cor[k][3] = 0x80;
    }
    /* 30 m de faixa em 60 pixels: 2 pixels por metro */
    const float u = 2.0f / 2048.0f;
    MATRIX m __attribute__((aligned(16))) = { u, 0, 0, 0, 0, -u, 0, 0, 0, 0, 0, 0, (290.0f - 320.0f) / 2048.0f, (224.0f - 300.0f) / 2048.0f, 0.5f, 1.0f };
    int erros_antes = Doutor_ErrosTotal(), tri = 0, faltou = 0, travou = 0;
    u32 t0 = cpu_ticks();
    for (int c = 0; c < CADEIAS && !travou; c++) {
        Vu1_Comecar();
        for (int v = 0; v < VEZES; v++) Vu1_Faixa(m, pos, (const u32(*)[4])cor, 0, 0, NV, 0, 0);
        tri += Vu1_Triangulos();
        faltou |= Vu1_Faltou();
        Vu1_Enviar();
        if (!EsperarVif1(TICKS_POR_S)) travou = 1;
    }
    u32 dt = cpu_ticks() - t0;
    EsperarVu1();
    int erros = Doutor_ErrosTotal() - erros_antes;
    int us = (int)((u64)dt * 1000000u / TICKS_POR_S);
    snprintf(msg, (size_t)max, "%d triangulos em faixas (%d cadeias de %d x 3000) em %d.%03d ms (%d mil triangulos/s); faltou %d, travou %d, %d erro(s) do validador",
             tri, CADEIAS, VEZES, us / 1000, us % 1000, us > 0 ? (int)((u64)tri * 1000u / (u64)us) : 0, faltou, travou, erros);
    return tri == CADEIAS * VEZES * (NV - 2) && !faltou && !travou && erros == 0;
}

int Vu1_EstresseFloat(char *msg, int max)
{
    /* 5 triângulos (w = z pela matriz): normal; um canto com x = 1e30; um com w = 1e-35; um com w = 0; um atrás da câmera
     * com x e y pequenos. A saída da entrada sem textura (2 qwords por vértice) é lida: o ADC do 3º vértice (o que
     * desenha o triângulo) tem de estar desligado no 1º e ligado nos outros 4 */
    static VECTOR pos[15] __attribute__((aligned(16))) = {
        { 0.5f, 0.3f, 2.0f, 1 },  { -0.2f, 0.1f, 3.0f, 1 }, { 0.1f, -0.4f, 2.5f, 1 },
        { 1e30f, 0.0f, 2.0f, 1 }, { 0.0f, 0.0f, 2.0f, 1 },   { 0.1f, 0.0f, 2.0f, 1 },
        { 0.0f, 0.0f, 1e-35f, 1 }, { 0.1f, 0.0f, 2.0f, 1 },  { 0.0f, 0.1f, 2.0f, 1 },
        { 0.0f, 0.0f, 0.0f, 1 },  { 0.1f, 0.0f, 2.0f, 1 },   { 0.0f, 0.1f, 2.0f, 1 },
        { 0.01f, 0.01f, -1.0f, 1 }, { 0.1f, 0.0f, 2.0f, 1 }, { 0.0f, 0.1f, 2.0f, 1 },
    };
    static u32 cor[15][4] __attribute__((aligned(16)));
    for (int i = 0; i < 15; i++) {
        cor[i][0] = cor[i][1] = cor[i][2] = 100;
        cor[i][3] = 0x80;
    }
    static MATRIX m __attribute__((aligned(16))) = { 0.1f, 0, 0, 0, 0, 0.1f, 0, 0, 0, 0, 0.01f, 1, 0, 0, 0, 0 };
    /* as matrizes estouradas não passam do Doutor (nem chegam à VU1) */
    static MATRIX ruim1 __attribute__((aligned(16))) = { 1e30f, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };
    static MATRIX ruim2 __attribute__((aligned(16))) = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };
    u32 nan = 0x7FC00000u;
    memcpy(&ruim2[5], &nan, 4);
    volatile u32 *mem = (volatile u32 *)0x1100C000;
    EsperarVu1();
    for (int i = 0; i < 1024 * 4; i++) mem[i] = 0;
    Vu1_Comecar();
    int lotes0 = Vu1_Lotes();
    Doutor_Silencio(1); /* os 2 erros são de propósito */
    Vu1_Objeto(ruim1, pos, (const u32(*)[4])cor, 0, 3, 0, 0);
    Vu1_Objeto(ruim2, pos, (const u32(*)[4])cor, 0, 3, 0, 0);
    Doutor_Silencio(0);
    int recusadas = 2 - (Vu1_Lotes() - lotes0);
    Vu1_Objeto(m, pos, (const u32(*)[4])cor, 0, 15, 0, 0);
    Vu1_Enviar();
    int acabou = EsperarVif1(TICKS_POR_S);
    EsperarVu1();
    /* a saída: as entradas em 8..22 e 23..37, a GIFTAG em 38, cada vértice com RGBA e XYZ2 (o ADC no bit 15 da palavra 3) */
    const int bases[2] = { VU1_BASE, VU1_BASE + VU1_METADE };
    int achou = -1;
    for (int h = 0; h < 2 && achou < 0; h++)
        if (mem[(bases[h] + 38) * 4] != 0) achou = h;
    int adc[5] = { -1, -1, -1, -1, -1 };
    for (int tr = 0; tr < 5 && achou >= 0; tr++) adc[tr] = (mem[(bases[achou] + 39 + 2 * (3 * tr + 2) + 1) * 4 + 3] >> 15) & 1;
    /* o GS ainda responde: um FINISH pelo GIF volta (prazo de 1 s) */
    static qword_t pac[8] __attribute__((aligned(64)));
    qword_t *q = draw_finish(pac);
    *(volatile u64 *)0x12001000 = 2; /* limpa o FINISH antigo do CSR */
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
    u32 t0 = cpu_ticks();
    int gs_ok = 0;
    while (cpu_ticks() - t0 < TICKS_POR_S)
        if (*(volatile u64 *)0x12001000 & 2) {
            gs_ok = 1;
            break;
        }
    *(volatile u64 *)0x12001000 = 2;
    snprintf(msg, (size_t)max, "normal, x=1e30, w=1e-35, w=0, atras da camera: ADC %d/%d/%d/%d/%d (esperado 0/1/1/1/1); %d de 2 matrizes estouradas recusadas; VIF1 %s, GS %s",
             adc[0], adc[1], adc[2], adc[3], adc[4], recusadas, acabou ? "acabou" : "TRAVOU", gs_ok ? "respondeu" : "NAO respondeu");
    return achou >= 0 && adc[0] == 0 && adc[1] == 1 && adc[2] == 1 && adc[3] == 1 && adc[4] == 1 && recusadas == 2 && acabou && gs_ok;
}

int Vu1_TesteAgua(char *msg, int max)
{
    /* uma fileira de 4 colunas (10 vértices) no tempo 1,7: a saída da VU1 (a cor e o XYZ) igual à conta do EE */
    Agua a;
    Agua_Padrao(&a, -1.0f, -0.6f, 2.0f, 0.5f, 0.0f);
    a.colunas = 4;
    a.fileiras = 1;
    const float tempo = 1.7f;
    static MATRIX m __attribute__((aligned(16))) = { 0.1f, 0, 0, 0, 0, 0.1f, 0, 0, 0, 0, 0.01f, 1, 0.02f, 0.01f, 0.03f, 3.0f };
    volatile u32 *mem = (volatile u32 *)0x1100C000;
    EsperarVu1();
    for (int i = 0; i < 1024 * 4; i++) mem[i] = 0;
    Vu1_Comecar();
    Vu1_Agua(m, &a, tempo, 0, 0);
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    EsperarVu1();
    /* a saída: a GIFTAG em 11 (o cabeçalho tem 11 qwords e o prefixo é 0), 2 qwords por vértice (RGBA, XYZ2) */
    const int bases[2] = { VU1_BASE, VU1_BASE + VU1_METADE };
    int achou = -1;
    for (int h = 0; h < 2 && achou < 0; h++)
        if (mem[(bases[h] + 11) * 4] != 0) achou = h;
    int pior_xy = 0, pior_cor = 0;
    float x = a.x0, dx = a.largura / 4.0f, dz = a.profundidade;
    for (int k = 0; k < 10 && achou >= 0; k++) {
        float z = a.z0 + (float)(k & 1) * dz, y, cor[4];
        Agua_Vertice(&a, tempo, x, z, &y, cor);
        float pos[4] = { x, y, z, 1.0f }, h[4];
        for (int e = 0; e < 4; e++) h[e] = m[e] * pos[0] + m[4 + e] * pos[1] + m[8 + e] * pos[2] + m[12 + e] * pos[3];
        int o = (bases[achou] + 12 + 2 * k) * 4;
        for (int e = 0; e < 3; e++) {
            int d = (int)mem[o + e] - (int)cor[e];
            if (d < 0) d = -d;
            if (d > pior_cor) pior_cor = d;
        }
        for (int e = 0; e < 2; e++) {
            int esp = (int)((h[e] / h[3] * ESCALA[e] + DESLOC[e]) * 16.0f), d = (int)mem[o + 4 + e] - esp;
            if (d < 0) d = -d;
            if (d > pior_xy) pior_xy = d;
        }
        if (k & 1) x += dx; /* a mesma soma da VU1 (não x0 + coluna * dx) */
    }
    /* o seno da série de 4 termos contra o sinf, de -50 a 50 */
    float pior_seno = 0.0f;
    for (int i = -500; i <= 500; i++) {
        float u = (float)i * 0.1f, d = Agua_Seno(u) - sinf(u);
        if (d < 0.0f) d = -d;
        if (d > pior_seno) pior_seno = d;
    }
    snprintf(msg, (size_t)max, "agua na VU1 (10 vertices gerados nela): %s; cor a %d e XY a %d/16 px da conta do EE; o seno de 4 termos a %.3f do sinf",
             achou < 0 ? "nada na saida" : (achou ? "metade 448" : "metade 0"), pior_cor, pior_xy, (double)pior_seno);
    return achou >= 0 && pior_cor <= 1 && pior_xy <= 2 && pior_seno < 0.08f;
}

int Vu1_TesteReflexo(char *msg, int max)
{
    /* 3 vértices com normais diferentes, a vista girada 30 graus em Y e 20 em X: a saída (S*Q, T*Q, Q e o XY) igual à
     * conta do EE (Reflexo_ST) */
    static VECTOR pos[3] __attribute__((aligned(16))) = { { 0.5f, 1.0f, 0.2f, 1 }, { -1.0f, 0.3f, 0.4f, 1 }, { 0.8f, -0.6f, -0.5f, 1 } };
    static VECTOR nrm[3] __attribute__((aligned(16))) = { { 0, 1, 0, 0 }, { 0.6f, 0, 0.8f, 0 }, { -0.48f, -0.6f, 0.64f, 0 } };
    static u32 cor[3][4] __attribute__((aligned(16))) = { { 200, 100, 50, 128 }, { 30, 250, 120, 128 }, { 128, 128, 128, 64 } };
    static MATRIX mvp __attribute__((aligned(16))) = { 0.1f, 0, 0, 0, 0, 0.1f, 0, 0, 0, 0, 0.01f, 0.2f, 0.05f, -0.02f, 0, 2.0f };
    static MATRIX vista __attribute__((aligned(16)));
    const float ay = 0.5235988f, ax = 0.34906585f;
    const float cy = cosf(ay), sy = sinf(ay), cx = cosf(ax), sx = sinf(ax);
    /* as linhas (a saída = x*L0 + y*L1 + z*L2): o giro em Y e depois em X */
    const float l[3][3] = { { cy, sy * sx, -sy * cx }, { 0, cx, sx }, { sy, -cy * sx, cy * cx } };
    for (int r = 0; r < 4; r++)
        for (int e = 0; e < 4; e++) vista[r * 4 + e] = r < 3 && e < 3 ? l[r][e] : (r == e ? 1.0f : 0.0f);
    volatile u32 *mem = (volatile u32 *)0x1100C000;
    EsperarVu1();
    for (int i = 0; i < 1024 * 4; i++) mem[i] = 0;
    Vu1_Comecar();
    Vu1_Reflexo(mvp, vista, pos, (const u32(*)[4])cor, nrm, 3, 0, 0, 0);
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    EsperarVu1();
    /* a saída: as entradas em 13..21 (prefixo 0, n = 3), a GIFTAG em 22 e 3 qwords por vértice (ST, RGBA, XYZ2) */
    const int bases[2] = { VU1_BASE, VU1_BASE + VU1_METADE };
    int achou = -1;
    for (int h = 0; h < 2 && achou < 0; h++)
        if (mem[(bases[h] + 22) * 4] != 0) achou = h;
    float pior_st = 0.0f;
    int pior_xy = 0, cor_ok = 1;
    for (int i = 0; i < 3 && achou >= 0; i++) {
        float h[4], s, t;
        for (int e = 0; e < 4; e++) h[e] = mvp[e] * pos[i][0] + mvp[4 + e] * pos[i][1] + mvp[8 + e] * pos[i][2] + mvp[12 + e] * pos[i][3];
        Reflexo_ST(vista, nrm[i], &s, &t);
        float q = 1.0f / h[3], esp[3] = { s * q, t * q, q };
        int o = (bases[achou] + 23 + 3 * i) * 4;
        for (int e = 0; e < 3; e++) {
            float lido;
            u32 bits = mem[o + e];
            memcpy(&lido, &bits, 4);
            float d = fabsf(lido - esp[e]);
            if (d > pior_st) pior_st = d;
        }
        for (int e = 0; e < 4; e++)
            if (mem[o + 4 + e] != cor[i][e]) cor_ok = 0;
        for (int e = 0; e < 2; e++) {
            int ex = (int)((h[e] / h[3] * ESCALA[e] + DESLOC[e]) * 16.0f), d = (int)mem[o + 8 + e] - ex;
            if (d < 0) d = -d;
            if (d > pior_xy) pior_xy = d;
        }
    }
    snprintf(msg, (size_t)max, "reflexo na VU1 (o mapa de esfera pela normal na camera, 3 vertices): %s; S,T,Q a %.5f da conta do EE, XY a %d/16 px%s",
             achou < 0 ? "nada na saida" : (achou ? "metade 448" : "metade 0"), (double)pior_st, pior_xy, cor_ok ? "" : "; a cor mudou");
    return achou >= 0 && pior_st < 1e-4f && pior_xy <= 2 && cor_ok;
}

/* ROLAUV: um triângulo pela entrada pedida (0 Tex, 1 TexLuz, 2 TexCel) com o deslocamento (ds, dt); devolve a maior
 * diferença do S*Q, T*Q, Q da saída para (S + ds) * Q, (T + dt) * Q, Q da conta do EE (-1 = nada na saída) */
static float RolaUmaVez(int entrada, float ds, float dt)
{
    static VECTOR pos[3] __attribute__((aligned(16))) = { { 0.5f, 1.0f, 0.2f, 1 }, { -1.0f, 0.3f, 0.4f, 1 }, { 0.8f, -0.6f, -0.5f, 1 } };
    static VECTOR st[3] __attribute__((aligned(16))) = { { 0.1f, 0.2f, 0, 0 }, { 1.5f, 0.75f, 0, 0 }, { 3.0f, 2.25f, 0, 0 } };
    static VECTOR nrm[3] __attribute__((aligned(16))) = { { 0, 1, 0, 0 }, { 0.6f, 0, 0.8f, 0 }, { -0.48f, -0.6f, 0.64f, 0 } };
    static u32 cor[3][4] __attribute__((aligned(16))) = { { 200, 100, 50, 128 }, { 30, 250, 120, 128 }, { 128, 128, 128, 64 } };
    static MATRIX mvp __attribute__((aligned(16))) = { 0.1f, 0, 0, 0, 0, 0.1f, 0, 0, 0, 0, 0.01f, 0.2f, 0.05f, -0.02f, 0, 2.0f };
    volatile u32 *mem = (volatile u32 *)0x1100C000;
    EsperarVu1();
    for (int i = 0; i < 1024 * 4; i++) mem[i] = 0;
    Vu1_Comecar();
    Vu1_RolarUV(ds, dt);
    Vu1_Cel(entrada == 2);
    if (entrada == 0) Vu1_Objeto(mvp, pos, (const u32(*)[4])cor, st, 3, 0, 0);
    else Vu1_ObjetoLuz(mvp, pos, (const u32(*)[4])cor, st, nrm, 3, 0, 0);
    Vu1_Cel(0);
    Vu1_RolarUV(0.0f, 0.0f);
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    EsperarVu1();
    /* as entradas em 8.. (sem prefixo nem Half-Lambert): posição, cor, S,T [e normal], n = 3 cada; depois a GIFTAG e
     * 3 qwords por vértice (ST, RGBA, XYZ2) */
    int tag = 8 + (entrada == 0 ? 9 : 12);
    const int bases[2] = { VU1_BASE, VU1_BASE + VU1_METADE };
    int achou = -1;
    for (int h = 0; h < 2 && achou < 0; h++)
        if (mem[(bases[h] + tag) * 4] != 0) achou = h;
    if (achou < 0) return -1.0f;
    float pior = 0.0f;
    for (int i = 0; i < 3; i++) {
        float w = mvp[3] * pos[i][0] + mvp[7] * pos[i][1] + mvp[11] * pos[i][2] + mvp[15] * pos[i][3], q = 1.0f / w;
        float esp[3] = { (st[i][0] + ds) * q, (st[i][1] + dt) * q, q };
        int o = (bases[achou] + tag + 1 + 3 * i) * 4;
        for (int e = 0; e < 3; e++) {
            float lido;
            u32 bits = mem[o + e];
            memcpy(&lido, &bits, 4);
            float d = fabsf(lido - esp[e]);
            if (d > pior) pior = d;
        }
    }
    return pior;
}

int Vu1_TesteRolaUV(char *msg, int max)
{
    /* as 3 entradas do cenário parado, com o deslocamento e sem ele (0 = a saída de antes) */
    static const char *nomes[3] = { "Tex", "TexLuz", "TexCel" };
    int ok = 1, n = 0;
    msg[0] = 0;
    for (int e = 0; e < 3; e++) {
        float com = RolaUmaVez(e, 0.25f, 0.625f), sem = RolaUmaVez(e, 0.0f, 0.0f);
        int bom = com >= 0.0f && sem >= 0.0f && com < 1e-4f && sem < 1e-4f;
        ok &= bom;
        n += snprintf(msg + n, (size_t)(max - n > 0 ? max - n : 0), "%s%s com %.6f sem %.6f%s", e ? "; " : "", nomes[e],
                      (double)com, (double)sem, bom ? "" : " (ERRO)");
        if (n >= max) break;
    }
    return ok;
}

static int Vu1_UcabLigado(void)
{
#ifdef PS2_UCAB
    return 1;
#else
    return 0;
#endif
}

int Vu1_TesteUcab(char *msg, int max)
{
    /* o mesmo trabalho (300 cabeçalhos de lote de 12 qwords, como o Vu1_Objeto escreve) num pacote com cache e num pelo
     * UCAB: o conteúdo na RAM tem de ser igual (o com cache depois do FlushCache, o UCAB depois do sync.l, os dois lidos
     * pelo espelho sem cache) e o tempo de cada um é medido */
    const int LOTES = 300, QW = 12;
    packet2_t *pc = packet2_create(LOTES * (QW + 2) + 8, P2_TYPE_NORMAL, P2_MODE_CHAIN, 1);
    packet2_t *pu = packet2_create(LOTES * (QW + 2) + 8, P2_TYPE_UNCACHED_ACCL, P2_MODE_CHAIN, 1);
    if (!pc || !pu) {
        if (pc) packet2_free(pc);
        if (pu) packet2_free(pu);
        snprintf(msg, (size_t)max, "sem memoria para os 2 pacotes");
        return 0;
    }
    static qword_t dados[12] __attribute__((aligned(16)));
    for (int i = 0; i < QW; i++)
        for (int e = 0; e < 4; e++) dados[i].sw[e] = (u32)(i * 4 + e + 1);
    u32 tempo[2];
    packet2_t *ps[2] = { pc, pu };
    for (int k = 0; k < 2; k++) {
        packet2_t *p = ps[k];
        u32 t0 = cpu_ticks();
        for (int l = 0; l < LOTES; l++) {
            packet2_chain_open_cnt(p, 0, 0, 0);
            packet2_vif_nop(p, 0);
            packet2_vif_nop(p, 0);
            packet2_add_u32(p, (u32)l);
            packet2_add_u32(p, 7);
            packet2_add_u32(p, 0);
            packet2_add_u32(p, 0);
            packet2_add_data(p, dados, QW - 1);
            packet2_chain_close_tag(p);
        }
        if (k == 1) __asm__ __volatile__("sync.l");
        else FlushCache(0);
        tempo[k] = cpu_ticks() - t0;
    }
    /* compara pelo espelho sem cache (0x20000000 | o físico) */
    u32 nc = (u32)((u32)pc->next - (u32)pc->base), nu = (u32)((u32)pu->next - (u32)pu->base);
    const volatile u32 *a = (const volatile u32 *)(((u32)pc->base & 0x0FFFFFFFu) | 0x20000000u);
    const volatile u32 *b = (const volatile u32 *)(((u32)pu->base & 0x0FFFFFFFu) | 0x20000000u);
    int dif = nc != nu;
    for (u32 i = 0; !dif && i < nc / 4; i++) dif = a[i] != b[i];
    int ucab_end = ((u32)pu->base >> 28) == 3;
    packet2_free(pc);
    packet2_free(pu);
    snprintf(msg, (size_t)max, "%d lotes (%u bytes) escritos com cache + FlushCache em %u ciclos e pelo UCAB (0x3...) + sync.l em %u: %s%s; o jogo %s",
             LOTES, (unsigned)nc, (unsigned)tempo[0], (unsigned)tempo[1], dif ? "DIFERENTES" : "iguais na RAM",
             ucab_end ? "" : " (o pacote UCAB nao ficou no espelho 0x3...)", Vu1_UcabLigado() ? "usa o UCAB (UCAB=sim)" : "usa o cache (o padrao)");
    return !dif && ucab_end;
}

/* ------------------------------------------------------------------ o recorte na VU1 (item 24) */

void Vu1_ObjetoRecorte(MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, const VECTOR *nrm, int n, const qword_t *prefixo, int p,
                       float sinal, float guarda)
{
    if (!Doutor_Matriz("Vu1_ObjetoRecorte", (const float *)m)) return;
    /* os 5 planos (d = plano . clip >= 0 dentro): o próximo, x <= g w, -x <= g w, y <= g w, -y <= g w; e as constantes */
    static float planos[6][4] __attribute__((aligned(16)));
    const float pl[6][4] = { { 0, 0, sinal, 1 }, { -1, 0, 0, guarda }, { 1, 0, 0, guarda }, { 0, -1, 0, guarda }, { 0, 1, 0, guarda }, { 1e20f, -1, 0, 0 } };
    memcpy(planos, pl, sizeof planos);
    u64 prim = GIF_SET_PRIM(PRIM_TRIANGLE, 1, st ? 1 : 0, 0, s_abe, 0, 0, 0, 0);
    const int lote = LoteCabe(VU1_LOTE_RECORTE, 73, p, 22, 3); /* P09: 4 de entrada, até 18 de saída por vértice */
    if (!lote) {
        RecusarPrefixo("Vu1_ObjetoRecorte", p);
        return;
    }
    for (int i = 0; i + 3 <= n; i += lote) {
        int k = n - i < lote ? (n - i) / 3 * 3 : lote;
        if (Sobra() < 40 + p) {
            s_faltou = 1;
            return;
        }
        packet2_utils_vu_open_unpack(s_cur, 0, 1);
        packet2_add_u32(s_cur, (u32)k);
        packet2_add_u32(s_cur, (u32)p);
        packet2_add_u32(s_cur, 0);
        packet2_add_u32(s_cur, 0);
        packet2_add_data(s_cur, (void *)m, 4);
        packet2_add_data(s_cur, (void *)ESCALA, 1);
        packet2_add_data(s_cur, (void *)DESLOC, 1);
        packet2_add_data(s_cur, (void *)planos, 6);
        if (p > 0) {
            packet2_add_data(s_cur, (void *)prefixo, (u32)p);
            ContarTex0(prefixo, p);
        }
        /* o NLOOP é a VU1 que escreve (ela sabe quantos vértices saíram do recorte) */
        packet2_add_u64(s_cur, GIF_SET_TAG(0, 1, 1, prim, GIF_FLG_PACKED, 3));
        packet2_add_u64(s_cur, DRAW_STQ2_REGLIST);
        packet2_utils_vu_close_unpack(s_cur);
        /* as 4 entradas intercaladas: CL = 4, WL = 1 (cada UNPACK escreve 1 qword e pula 3) */
        u32 base = 14 + (u32)p;
        const void *fontes[4] = { pos + i, cor + i, st ? (const void *)(st + i) : (const void *)s_st_zero, nrm + i };
        for (int a = 0; a < 4; a++) {
            packet2_chain_ref(s_cur, fontes[a], (u32)k, 0, 0, 0);
            packet2_vif_stcycl(s_cur, 0, 0x0104, 0);
            packet2_vif_open_unpack(s_cur, P2_UNPACK_V4_32, base + (u32)a, 1, 0, 1, 0);
            packet2_vif_close_unpack_manual(s_cur, (u32)k);
        }
        packet2_utils_vu_add_start_program(s_cur, s_end[VU1E_RECORTE]);
        s_tri += k / 3;
        s_lotes++;
    }
}

/* DT-300: o skin com o recorte. O cabeçalho é o da entrada Recorte, com o z = 1 - s e o w = s em float (s = 1: sem luz, a
 * luz vira 1 e a cor sai a do vértice); 5 entradas intercaladas por vértice (CL = 5, WL = 1): a posição, a cor, o S/T, o
 * skin e a normal */
void Vu1_ObjetoSkinRecorte(MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, const u32 (*skin)[4], const VECTOR *nrm, int n,
                           const qword_t *prefixo, int p, float sinal, float guarda)
{
    if (!Doutor_Matriz("Vu1_ObjetoSkinRecorte", (const float *)m)) return;
    static float planos[6][4] __attribute__((aligned(16)));
    const float pl[6][4] = { { 0, 0, sinal, 1 }, { -1, 0, 0, guarda }, { 1, 0, 0, guarda }, { 0, -1, 0, guarda }, { 0, 1, 0, guarda }, { 1e20f, -1, 0, 0 } };
    memcpy(planos, pl, sizeof planos);
    const float s = nrm ? 0.0f : 1.0f, um_s = 1.0f - s;
    u64 prim = GIF_SET_PRIM(PRIM_TRIANGLE, 1, st ? 1 : 0, 0, s_abe, 0, 0, 0, 0);
    const int lote = LoteCabe(VU1_LOTE_SKIN_RECORTE, 73, p, 23, 3); /* P09: 5 de entrada, até 18 de saída por vértice */
    if (!lote) {
        RecusarPrefixo("Vu1_ObjetoSkinRecorte", p);
        return;
    }
    for (int i = 0; i + 3 <= n; i += lote) {
        int k = n - i < lote ? (n - i) / 3 * 3 : lote;
        if (Sobra() < 44 + p) {
            s_faltou = 1;
            return;
        }
        packet2_utils_vu_open_unpack(s_cur, 0, 1);
        packet2_add_u32(s_cur, (u32)k);
        packet2_add_u32(s_cur, (u32)p);
        packet2_add_float(s_cur, um_s);
        packet2_add_float(s_cur, s);
        packet2_add_data(s_cur, (void *)m, 4);
        packet2_add_data(s_cur, (void *)ESCALA, 1);
        packet2_add_data(s_cur, (void *)DESLOC, 1);
        packet2_add_data(s_cur, (void *)planos, 6);
        if (p > 0) {
            packet2_add_data(s_cur, (void *)prefixo, (u32)p);
            ContarTex0(prefixo, p);
        }
        packet2_add_u64(s_cur, GIF_SET_TAG(0, 1, 1, prim, GIF_FLG_PACKED, 3));
        packet2_add_u64(s_cur, DRAW_STQ2_REGLIST);
        packet2_utils_vu_close_unpack(s_cur);
        u32 base = 14 + (u32)p;
        const void *fontes[5] = { pos + i, cor + i, st ? (const void *)(st + i) : (const void *)s_st_zero, skin + i,
                                  nrm ? (const void *)(nrm + i) : (const void *)s_st_zero };
        for (int a = 0; a < 5; a++) {
            packet2_chain_ref(s_cur, fontes[a], (u32)k, 0, 0, 0);
            packet2_vif_stcycl(s_cur, 0, 0x0105, 0);
            packet2_vif_open_unpack(s_cur, P2_UNPACK_V4_32, base + (u32)a, 1, 0, 1, 0);
            packet2_vif_close_unpack_manual(s_cur, (u32)k);
        }
        packet2_utils_vu_add_start_program(s_cur, s_end[VU1E_SKINRECORTE]);
        s_tri += k / 3;
        s_lotes++;
    }
}

float Vu1_SinalPerto(const float *vs)
{
    /* um ponto a 1,001 da câmera (o perto da engine é 1): olhando para -z ou +z, o que der w > 0 */
    float cz = -1.001f * vs[10] + vs[14], cw = -1.001f * vs[11] + vs[15];
    if (cw <= 0.0f) {
        cz = 1.001f * vs[10] + vs[14];
        cw = 1.001f * vs[11] + vs[15];
    }
    return cz / cw < 0.0f ? 1.0f : -1.0f;
}

typedef struct {
    float c[4], cor[4], st[2];
} VertRec;

static void Mistura(VertRec *o, const VertRec *a, const VertRec *b, float t)
{
    for (int e = 0; e < 4; e++) {
        o->c[e] = a->c[e] + (b->c[e] - a->c[e]) * t;
        o->cor[e] = a->cor[e] + (b->cor[e] - a->cor[e]) * t;
    }
    for (int e = 0; e < 2; e++) o->st[e] = a->st[e] + (b->st[e] - a->st[e]) * t;
}

static int Vu1_RecorteRef(MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, const VECTOR *nrm, int n, float sinal, float guarda,
                   float (*saida_st)[3], u32 (*saida_cor)[4], int (*saida_xy)[2], int *saida_adc, int max)
{
    VECTOR luz[5];
    memcpy(luz, (const void *)(0x1100C000 + VU1_LUZ * 16), sizeof luz); /* a luz que está na VU1 (a mesma que ela usa) */
    const float pl[5][4] = { { 0, 0, sinal, 1 }, { -1, 0, 0, guarda }, { 1, 0, 0, guarda }, { 0, -1, 0, guarda }, { 0, 1, 0, guarda } };
    int k = 0;
    for (int i = 0; i + 3 <= n; i += 3) {
        VertRec a[8], b[8];
        int na = 3;
        for (int j = 0; j < 3; j++) {
            const float *p = pos[i + j], *nn = nrm[i + j];
            for (int e = 0; e < 4; e++) a[j].c[e] = m[e] * p[0] + m[4 + e] * p[1] + m[8 + e] * p[2] + m[12 + e] * p[3];
            for (int e = 0; e < 3; e++) {
                float l = luz[0][e] * nn[0] + luz[1][e] * nn[1] + luz[2][e] * nn[2] + luz[3][e];
                if (l < 0.0f) l = 0.0f;
                float c = (float)cor[i + j][e] * l;
                a[j].cor[e] = c < luz[4][e] ? c : luz[4][e];
            }
            a[j].cor[3] = (float)cor[i + j][3];
            a[j].st[0] = st ? st[i + j][0] : 0.0f;
            a[j].st[1] = st ? st[i + j][1] : 0.0f;
        }
        for (int pp = 0; pp < 5 && na >= 3; pp++) {
            int nb = 0;
            for (int e = 0; e < na; e++) {
                const VertRec *pa = &a[e], *pb = &a[(e + 1) % na];
                float da = pl[pp][0] * pa->c[0] + pl[pp][1] * pa->c[1] + pl[pp][2] * pa->c[2] + pl[pp][3] * pa->c[3];
                float db = pl[pp][0] * pb->c[0] + pl[pp][1] * pb->c[1] + pl[pp][2] * pb->c[2] + pl[pp][3] * pb->c[3];
                int fa = da < 0.0f, fb = db < 0.0f;
                if (!fa && nb < 8) b[nb++] = *pa;
                if (fa != fb && nb < 8) Mistura(&b[nb++], pa, pb, da / (da - db));
            }
            memcpy(a, b, sizeof(VertRec) * (size_t)nb);
            na = nb;
        }
        for (int t2 = 1; t2 + 1 < na; t2++) {
            const int idx[3] = { 0, t2, t2 + 1 };
            for (int j = 0; j < 3; j++) {
                const VertRec *q = &a[idx[j]];
                float qq = 1.0f / q->c[3];
                if (k < max) {
                    saida_st[k][0] = q->st[0] * qq;
                    saida_st[k][1] = q->st[1] * qq;
                    saida_st[k][2] = qq;
                    for (int e = 0; e < 4; e++) saida_cor[k][e] = (u32)(s32)q->cor[e];
                    saida_xy[k][0] = (int)((q->c[0] * qq * ESCALA[0] + DESLOC[0]) * 16.0f);
                    saida_xy[k][1] = (int)((q->c[1] * qq * ESCALA[1] + DESLOC[1]) * 16.0f);
                    saida_adc[k] = 0;
                }
                k++;
            }
        }
    }
    return k;
}

int Vu1_TesteRecorte(char *msg, int max)
{
    /* a matriz: x, y x 0,1; w = 1 + 0,25 z; com o sinal +1, o lado de dentro é d = 1 + 1,25 z >= 0 (z >= -0,8). Os 4
     * triângulos: todo dentro (z = 0); 1 vértice fora (z = -2); 2 fora; todos fora */
    static VECTOR pos[15] __attribute__((aligned(16))) = {
        { -1, -1, 0, 1 }, { 1, -1, 0.5f, 1 }, { 0, 1, 0, 1 },
        { -1, -1, 0, 1 }, { 1, -1, 0, 1 }, { 0, 1, -2, 1 },
        { -1, -1, -2, 1 }, { 1, -1, 0.5f, 1 }, { 0, 1, -3, 1 },
        { -1, -1, -2, 1 }, { 1, -1, -2, 1 }, { 0, 1, -3, 1 },
        { -4, -2, 0, 1 }, { 25, 0, 0, 1 }, { -4, 2, 0, 1 }, /* x ate 2,5 w: corta pelo lado da faixa do GS */
    };
    static u32 cor[15][4] __attribute__((aligned(16)));
    static VECTOR st[15] __attribute__((aligned(16))), nrm[15] __attribute__((aligned(16)));
    for (int i = 0; i < 15; i++) {
        cor[i][0] = (u32)(20 + 15 * i);
        cor[i][1] = (u32)(200 - 10 * i);
        cor[i][2] = 90;
        cor[i][3] = 128;
        st[i][0] = 0.1f * (float)i;
        st[i][1] = 1.0f - 0.05f * (float)i;
        st[i][2] = 0;
        st[i][3] = 1;
        nrm[i][0] = 0;
        nrm[i][1] = 1;
        nrm[i][2] = 0;
        nrm[i][3] = 0;
    }
    static MATRIX mt __attribute__((aligned(16))) = { 0.1f, 0, 0, 0, 0, 0.1f, 0, 0, 0, 0, 1, 0.25f, 0, 0, 0, 1 };
    volatile u32 *mem = (volatile u32 *)0x1100C000;
    EsperarVu1();
    for (int i = 0; i < VU1_LUZ * 4; i++) mem[i] = 0; /* (a luz em 1016.. fica) */
    Vu1_Comecar();
    Vu1_ObjetoRecorte(mt, pos, (const u32(*)[4])cor, st, nrm, 15, 0, 0, 1.0f, 0.99f);
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    EsperarVu1();
    static float rst[48][3];
    static u32 rcor[48][4];
    static int rxy[48][2], radc[48];
    int esp = Vu1_RecorteRef(mt, pos, (const u32(*)[4])cor, st, nrm, 15, 1.0f, 0.99f, rst, rcor, rxy, radc, 48);
    /* a saída: as entradas em 14..73 (prefixo 0, n = 15, 4 qwords por vértice), o rascunho em 74..131, a GIFTAG em 132 e
     * 3 qwords por vértice */
    const int bases[2] = { VU1_BASE, VU1_BASE + VU1_METADE };
    int achou = -1;
    for (int h = 0; h < 2 && achou < 0; h++)
        if (mem[(bases[h] + 132) * 4] != 0) achou = h;
    int nloop = achou >= 0 ? (int)(mem[(bases[achou] + 132) * 4] & 0x7FFF) : -1, eop = achou >= 0 ? (int)((mem[(bases[achou] + 132) * 4] >> 15) & 1) : 0;
    float pior_st = 0.0f;
    int pior_cor = 0, pior_xy = 0, adc_ok = 1;
    for (int i = 0; i < esp && i < nloop && i < 48; i++) {
        int o = (bases[achou] + 133 + 3 * i) * 4;
        for (int e = 0; e < 3; e++) {
            u32 b = mem[o + e];
            float f;
            memcpy(&f, &b, 4);
            float d = fabsf(f - rst[i][e]);
            if (d > pior_st) pior_st = d;
        }
        for (int e = 0; e < 4; e++) {
            int d = abs((int)mem[o + 4 + e] - (int)rcor[i][e]);
            if (d > pior_cor) pior_cor = d;
        }
        for (int e = 0; e < 2; e++) {
            int d = abs((int)mem[o + 8 + e] - rxy[i][e]);
            if (d > pior_xy) pior_xy = d;
        }
        if (((mem[o + 11] >> 15) & 1) != (u32)radc[i]) adc_ok = 0;
    }
    snprintf(msg, (size_t)max, "5 triangulos (dentro, 1 fora do plano proximo, 2 fora, todos fora, 1 passando da faixa do GS pelo lado) cortados na VU1: %d vertices de saida (o EE: %d, a GIFTAG com EOP %d); S,T,Q a %.5f, cor a %d, XY a %d/16 px%s",
             nloop, esp, eop, (double)pior_st, pior_cor, pior_xy, adc_ok ? "" : "; o ADC diferente");
    return achou >= 0 && nloop == esp && esp > 12 && eop == 1 && pior_st < 1e-4f && pior_cor <= 1 && pior_xy <= 2 && adc_ok;
}

/* ------------------------------------------------------------------ SKINRECORTEVU (DT-300) */

/* uma rodada: o skin com o recorte pela VU1 (com ou sem a luz) contra o skin no EE e o Vu1_RecorteRef; sem a luz, a
 * referência usa a luz neutra (as colunas 0 e a ambiente 1) escrita na memória da VU1 e devolve a de antes depois */
static int SkinRecorteRodada(int com_luz, int *nloop, int *esp, float *pior_st, int *pior_cor, int *pior_xy)
{
    /* osso 0: anda +0,5 em X; osso 1: gira 90 graus em Y (x -> -z, z -> x) e anda -1 em Z: os vértices pesados nele
     * cruzam o plano próximo (z >= -0,8 dentro, como no RECORTEVU) */
    static VECTOR pal[2][4] __attribute__((aligned(16))) = {
        { { 1, 0, 0, 0 }, { 0, 1, 0, 0 }, { 0, 0, 1, 0 }, { 0.5f, 0, 0, 1 } },
        { { 0, 0, -1, 0 }, { 0, 1, 0, 0 }, { 1, 0, 0, 0 }, { 0, 0, -1.0f, 1 } },
    };
    static VECTOR pos[15] __attribute__((aligned(16))), nrm[15] __attribute__((aligned(16))), st[15] __attribute__((aligned(16)));
    static VECTOR ps[15] __attribute__((aligned(16))), ns[15] __attribute__((aligned(16)));
    static u32 cor[15][4] __attribute__((aligned(16))), skin[15][4] __attribute__((aligned(16)));
    static MATRIX mt __attribute__((aligned(16))) = { 0.1f, 0, 0, 0, 0, 0.1f, 0, 0, 0, 0, 1, 0.25f, 0, 0, 0, 1 };
    for (int i = 0; i < 15; i++) {
        int t = i / 3, c = i % 3;
        pos[i][0] = (float)(c - 1) * (0.6f + 0.3f * (float)t);
        pos[i][1] = c == 2 ? 1.0f : -1.0f;
        pos[i][2] = 0.4f * (float)(t % 3) - 0.6f * (float)c;
        pos[i][3] = 1;
        nrm[i][0] = 0.3f * (float)c;
        nrm[i][1] = 1;
        nrm[i][2] = -0.2f * (float)t;
        nrm[i][3] = 0;
        st[i][0] = 0.07f * (float)i;
        st[i][1] = 1.0f - 0.04f * (float)i;
        st[i][2] = 0;
        st[i][3] = 1;
        cor[i][0] = (u32)(30 + 13 * i);
        cor[i][1] = (u32)(220 - 9 * i);
        cor[i][2] = 70;
        cor[i][3] = 128;
        const int o0 = (t + c) & 1, o1 = 1 - o0;
        const float w0 = t == 4 ? 1.0f : 0.3f + 0.15f * (float)c, w1 = 1.0f - w0;
        skin[i][0] = (u32)(VU1_PALETA + 4 * o0);
        skin[i][1] = (u32)(VU1_PALETA + 4 * o1);
        memcpy(&skin[i][2], &w0, 4);
        memcpy(&skin[i][3], &w1, 4);
        /* o skin no EE: p = (osso0 * v) * w0 + (osso1 * v) * w1; a normal só pela rotação dos mesmos ossos */
        const VECTOR *c0 = pal[o0], *c1 = pal[o1];
        for (int e = 0; e < 3; e++) {
            ps[i][e] = (c0[0][e] * pos[i][0] + c0[1][e] * pos[i][1] + c0[2][e] * pos[i][2] + c0[3][e]) * w0 +
                       (c1[0][e] * pos[i][0] + c1[1][e] * pos[i][1] + c1[2][e] * pos[i][2] + c1[3][e]) * w1;
            ns[i][e] = (c0[0][e] * nrm[i][0] + c0[1][e] * nrm[i][1] + c0[2][e] * nrm[i][2]) * w0 +
                       (c1[0][e] * nrm[i][0] + c1[1][e] * nrm[i][1] + c1[2][e] * nrm[i][2]) * w1;
        }
        ps[i][3] = 1;
        ns[i][3] = 0;
    }
    volatile u32 *mem = (volatile u32 *)0x1100C000;
    EsperarVu1();
    for (int i = 0; i < VU1_PALETA * 4; i++) mem[i] = 0; /* (a paleta vem pela cadeia; a luz em 1016.. fica) */
    Vu1_Comecar();
    Vu1_Paleta((const VECTOR(*)[4])pal, 2);
    Vu1_ObjetoSkinRecorte(mt, pos, (const u32(*)[4])cor, st, (const u32(*)[4])skin, com_luz ? nrm : 0, 15, 0, 0, 1.0f, 0.99f);
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    EsperarVu1();
    static float rst[48][3];
    static u32 rcor[48][4];
    static int rxy[48][2], radc[48];
    /* P10: a área da luz inteira (VU1_LUZ_QW qwords, com o teto e as faixas do cel), não só as 4 colunas */
    u32 luz_antes[VU1_LUZ_QW * 4];
    for (int i = 0; i < VU1_LUZ_QW * 4; i++) luz_antes[i] = mem[VU1_LUZ * 4 + i];
    if (!com_luz) {
        /* a luz neutra: as 3 colunas zeradas e a ambiente 1 (o teto da cor, 1020, fica) */
        const float neutra[4][4] = { { 0, 0, 0, 0 }, { 0, 0, 0, 0 }, { 0, 0, 0, 0 }, { 1, 1, 1, 0 } };
        for (int i = 0; i < 16; i++) memcpy((void *)&mem[VU1_LUZ * 4 + i], &neutra[i / 4][i % 4], 4);
    }
    *esp = Vu1_RecorteRef(mt, ps, (const u32(*)[4])cor, st, ns, 15, 1.0f, 0.99f, rst, rcor, rxy, radc, 48);
    for (int i = 0; i < VU1_LUZ_QW * 4; i++) mem[VU1_LUZ * 4 + i] = luz_antes[i];
    /* a saída: as entradas em 14..88 (prefixo 0, n = 15, 5 qwords por vértice), o rascunho em 89..146, a GIFTAG em 147 e
     * 3 qwords por vértice */
    const int bases[2] = { VU1_BASE, VU1_BASE + VU1_METADE };
    int achou = -1;
    for (int h = 0; h < 2 && achou < 0; h++)
        if (mem[(bases[h] + 147) * 4] != 0) achou = h;
    *nloop = achou >= 0 ? (int)(mem[(bases[achou] + 147) * 4] & 0x7FFF) : -1;
    int eop = achou >= 0 ? (int)((mem[(bases[achou] + 147) * 4] >> 15) & 1) : 0;
    *pior_st = 0.0f;
    *pior_cor = *pior_xy = 0;
    for (int i = 0; achou >= 0 && i < *esp && i < *nloop && i < 48; i++) {
        int o = (bases[achou] + 148 + 3 * i) * 4;
        for (int e = 0; e < 3; e++) {
            u32 b = mem[o + e];
            float f;
            memcpy(&f, &b, 4);
            float d = fabsf(f - rst[i][e]);
            if (d > *pior_st) *pior_st = d;
        }
        for (int e = 0; e < 4; e++) {
            int d = abs((int)mem[o + 4 + e] - (int)rcor[i][e]);
            if (d > *pior_cor) *pior_cor = d;
        }
        for (int e = 0; e < 2; e++) {
            int d = abs((int)mem[o + 8 + e] - rxy[i][e]);
            if (d > *pior_xy) *pior_xy = d;
        }
    }
    return achou >= 0 && eop == 1;
}

int Vu1_TesteSkinRecorte(char *msg, int max)
{
    int nl[2], es[2], pc[2], pxy[2], ok[2];
    float pst[2];
    for (int r = 0; r < 2; r++) ok[r] = SkinRecorteRodada(1 - r, &nl[r], &es[r], &pst[r], &pc[r], &pxy[r]);
    int certo = 1;
    for (int r = 0; r < 2; r++) certo = certo && ok[r] && nl[r] == es[r] && es[r] > 15 && pst[r] < 1e-4f && pc[r] <= 1 && pxy[r] <= 2;
    snprintf(msg, (size_t)max,
             "5 triangulos com 2 ossos cruzando o plano proximo, o skin e o recorte na VU1 contra o EE: com luz %d vertices (o EE %d), S,T,Q a %.5f, cor a %d, XY a %d/16 px; sem luz %d (o EE %d), %.5f, %d, %d/16 px",
             nl[0], es[0], (double)pst[0], pc[0], pxy[0], nl[1], es[1], (double)pst[1], pc[1], pxy[1]);
    return certo;
}

/* ------------------------------------------------------------------ VU1CASCO (DT-225) */

int Vu1_TesteCasco(char *msg, int max)
{
    /* 2 triângulos na frente da câmera: o 1º com uma volta, o 2º com a outra (o mesmo, com o 2º e o 3º trocados) */
    static VECTOR pos[6] __attribute__((aligned(16))) = { { -1.0f, -1.0f, 0.5f, 1 }, { 1.0f, -1.0f, 0.5f, 1 }, { 0.0f, 1.0f, 0.5f, 1 },
                                                          { -1.0f, -1.0f, 0.4f, 1 }, { 0.0f, 1.0f, 0.4f, 1 }, { 1.0f, -1.0f, 0.4f, 1 } };
    static u32 cor[6][4] __attribute__((aligned(16)));
    static u32 skin[6][4] __attribute__((aligned(16)));
    static VECTOR pal[1][4] __attribute__((aligned(16))) = { { { 1, 0, 0, 0 }, { 0, 1, 0, 0 }, { 0, 0, 1, 0 }, { 0, 0, 0, 1 } } };
    static MATRIX mvp __attribute__((aligned(16))) = { 0.1f, 0, 0, 0, 0, 0.1f, 0, 0, 0, 0, 0.01f, 0, 0.05f, -0.02f, 0, 1 };
    const float um = 1.0f, zero = 0.0f;
    for (int i = 0; i < 6; i++) {
        skin[i][0] = skin[i][1] = VU1_PALETA;
        memcpy(&skin[i][2], &um, 4);
        memcpy(&skin[i][3], &zero, 4);
        cor[i][0] = 10 + 30 * (u32)i;
        cor[i][1] = 20;
        cor[i][2] = 30;
        cor[i][3] = 128;
    }
    /* a conta do EE: a tela de cada vértice (a mesma da entrada com skin) e o lado de cada triângulo */
    float tela[6][2];
    int esp_xy[6][2];
    for (int i = 0; i < 6; i++) {
        float cl[4];
        for (int e = 0; e < 4; e++) cl[e] = mvp[e] * pos[i][0] + mvp[4 + e] * pos[i][1] + mvp[8 + e] * pos[i][2] + mvp[12 + e];
        for (int e = 0; e < 2; e++) {
            tela[i][e] = cl[e] / cl[3] * ESCALA[e] + DESLOC[e];
            esp_xy[i][e] = (int)(tela[i][e] * 16.0f);
        }
    }
    float lado[2];
    for (int t = 0; t < 2; t++) {
        const float *a = tela[3 * t], *b = tela[3 * t + 1], *c = tela[3 * t + 2];
        lado[t] = (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0]);
    }
    const float fs[2] = { 1.0f, -1.0f };
    int adc[2][6] = { { 0 } }, nada = 0, erros = 0, pior_xy = 0;
    volatile u32 *mem = (volatile u32 *)0x1100C000;
    const int bases[2] = { VU1_BASE, VU1_BASE + VU1_METADE };
    for (int r = 0; r < 2; r++) {
        EsperarVu1();
        for (int i = 0; i < 1024 * 4; i++) mem[i] = 0;
        Vu1_Comecar();
        Vu1_Paleta((const VECTOR(*)[4])pal, 1);
        Vu1_ObjetoSkinCasco(mvp, pos, (const u32(*)[4])cor, (const u32(*)[4])skin, 6, fs[r], 0, 0);
        Vu1_Enviar();
        dma_channel_wait(DMA_CHANNEL_VIF1, 0);
        EsperarVu1();
        /* a saída (prefixo 0, n = 6): a GIFTAG em TOP + 8 + 4n = 32, depois S/T, RGBA e XYZ2 de cada vértice */
        int achou = -1;
        for (int h = 0; h < 2 && achou < 0; h++)
            if (mem[(bases[h] + 33 + 2) * 4] || mem[(bases[h] + 33 + 2) * 4 + 1]) achou = h;
        if (achou < 0) {
            nada |= 1 << r;
            continue;
        }
        for (int i = 0; i < 6; i++) {
            int o = (bases[achou] + 33 + 3 * i + 2) * 4;
            adc[r][i] = (int)((mem[o + 3] >> 15) & 1);
            for (int e = 0; e < 2; e++) {
                int d = abs((int)(mem[o + e] & 0xFFFFu) - esp_xy[i][e]);
                if (d > pior_xy) pior_xy = d;
            }
            if (mem[o - 4] != cor[i][0]) erros++; /* a cor passa igual */
            /* só o 3º vértice do triângulo do lado descartado: lado * f > 0 */
            int esperado = (i % 3 == 2) && lado[i / 3] * fs[r] > 0.0f;
            if (adc[r][i] != esperado) erros++;
        }
    }
    int ok = !nada && erros == 0 && pior_xy <= 2 && (lado[0] > 0.0f) != (lado[1] > 0.0f);
    snprintf(msg, (size_t)max, "2 triangulos de voltas contrarias (o lado na tela %.0f e %.0f): com f = +1 o ADC %d%d%d %d%d%d, com f = -1 %d%d%d %d%d%d; "
             "XY a %d/16 px da conta do EE; %d erro(s)%s",
             (double)lado[0], (double)lado[1], adc[0][0], adc[0][1], adc[0][2], adc[0][3], adc[0][4], adc[0][5], adc[1][0], adc[1][1], adc[1][2], adc[1][3],
             adc[1][4], adc[1][5], pior_xy, erros, nada ? "; nada na saida" : "");
    return ok;
}

/* ------------------------------------------------------------------ CELVU (item 55, E1) */


int Vu1_TesteCel(char *msg, int max)
{
    static VECTOR pos[3] __attribute__((aligned(16))) = { { 0.5f, 1.0f, 0.2f, 1 }, { -1.0f, 0.3f, 0.4f, 1 }, { 0.8f, -0.6f, -0.5f, 1 } };
    static u32 cor[3][4] __attribute__((aligned(16))) = { { 200, 100, 50, 128 }, { 30, 250, 120, 128 }, { 128, 128, 128, 128 } };
    static VECTOR nrm[3] __attribute__((aligned(16))) = { { 0, 1, 0, 0 }, { 0.6f, 0, 0.8f, 0 }, { 0.3f, 0.4f, -0.866f, 0 } };
    static MATRIX mvp __attribute__((aligned(16))) = { 0.1f, 0, 0, 0, 0, 0.1f, 0, 0, 0, 0, 0.01f, 0, 0.05f, -0.02f, 0, 1 };
    /* o skin com um osso só (a identidade): a normal fica a mesma */
    static VECTOR pal[1][4] __attribute__((aligned(16))) = { { { 1, 0, 0, 0 }, { 0, 1, 0, 0 }, { 0, 0, 1, 0 }, { 0, 0, 0, 1 } } };
    static u32 skin[3][4] __attribute__((aligned(16)));
    const float um = 1.0f, zero = 0.0f;
    for (int i = 0; i < 3; i++) {
        skin[i][0] = skin[i][1] = VU1_PALETA;
        memcpy(&skin[i][2], &um, 4);
        memcpy(&skin[i][3], &zero, 4);
    }
    Luz_Direcional(0, 0, 1, 0, 1.0f, 0.8f, 0.6f);
    Luz_Direcional(1, 1, 0, 0, 0.3f, 0.6f, 0.9f);
    Luz_Direcional(2, 0, 0, 0, 0, 0, 0);
    Luz_Ambiente(0.2f, 0.3f, 0.1f);
    VECTOR c[5];
    Luz_Matriz(c);
    int faixas_antes = s_cel_faixas, pior = 0, nada = 0, mudou = 0;
    const int faixas[2] = { 2, 3 };
    for (int t = 0; t < 4; t++) {
        int skinado = t & 1, k = faixas[t >> 1];
        volatile u32 *mem = (volatile u32 *)0x1100C000;
        EsperarVu1();
        for (int i = 0; i < 1024 * 4; i++) mem[i] = 0;
        Vu1_CelFaixas(k);
        Vu1_Comecar();
        Vu1_Cel(1);
        if (!skinado) Vu1_ObjetoLuz(mvp, pos, (const u32(*)[4])cor, 0, nrm, 3, 0, 0);
        else {
            Vu1_Paleta((const VECTOR(*)[4])pal, 1);
            Vu1_ObjetoSkinLuz(mvp, pos, (const u32(*)[4])cor, 0, (const u32(*)[4])skin, nrm, 3, 0, 0);
        }
        Vu1_Cel(0);
        Vu1_Enviar();
        dma_channel_wait(DMA_CHANNEL_VIF1, 0);
        EsperarVu1();
        u32 lido[3][4];
        if (LerSaida(skinado ? 23 : 17, skinado ? 3 : 2, skinado ? 1 : 0, lido) < 0) {
            nada |= 1 << t;
            continue;
        }
        for (int i = 0; i < 3; i++)
            for (int e = 0; e < 3; e++) {
                float l = c[0][e] * nrm[i][0] + c[1][e] * nrm[i][1] + c[2][e] * nrm[i][2] + c[3][e];
                if (l < 0.0f) l = 0.0f;
                float lq = (float)(int)(l * (float)k + 0.5f) * (1.0f / (float)k);
                float v = (float)cor[i][e] * lq, sem = (float)cor[i][e] * l;
                int esp = (int)(v > 255.0f ? 255.0f : v), esp_sem = (int)(sem > 255.0f ? 255.0f : sem);
                int d = (int)lido[i][e] - esp;
                if (d < 0) d = -d;
                if (d > pior) pior = d;
                mudou += esp != esp_sem && (int)lido[i][e] != esp_sem;
            }
    }
    /* DT-479: o Half-Lambert antes das faixas pela CorCel e pela TexCel (o cabeçalho com os 8 qwords: a saída 8 depois),
     * contra a conta do EE (Luz_CoresCel no modo HL); e diferente do cel no SH (prova que o desvio HL rodou) */
    static VECTOR st[3] __attribute__((aligned(16))) = { { 0, 0, 0, 0 }, { 1, 0, 0, 0 }, { 0, 1, 0, 0 } };
    int pior_hl = 0, difere_hl = 0, modo_antes = Luz_ModoAtual();
    VECTOR cf[3], esp_hl[3], esp_sh[3];
    for (int i = 0; i < 3; i++)
        for (int e = 0; e < 4; e++) cf[i][e] = (float)cor[i][e] * (1.0f / 128.0f);
    Luz_Modo(LUZ_SH);
    Luz_CoresCel(esp_sh, cf, nrm, 3, 2);
    Luz_Modo(LUZ_HALF_LAMBERT);
    Luz_CoresCel(esp_hl, cf, nrm, 3, 2);
    for (int t = 0; t < 2; t++) {
        volatile u32 *mem = (volatile u32 *)0x1100C000;
        EsperarVu1();
        for (int i = 0; i < 1024 * 4; i++) mem[i] = 0;
        Vu1_CelFaixas(2);
        Vu1_Comecar();
        Vu1_Cel(1);
        Vu1_ObjetoLuz(mvp, pos, (const u32(*)[4])cor, t ? st : 0, nrm, 3, 0, 0);
        Vu1_Cel(0);
        Vu1_Enviar();
        dma_channel_wait(DMA_CHANNEL_VIF1, 0);
        EsperarVu1();
        u32 lido[3][4];
        if (LerSaida(t ? 28 : 25, t ? 3 : 2, t ? 1 : 0, lido) < 0) {
            nada |= 16 << t;
            continue;
        }
        for (int i = 0; i < 3; i++)
            for (int e = 0; e < 3; e++) {
                int d = (int)lido[i][e] - (int)(esp_hl[i][e] * 128.0f);
                if (d < 0) d = -d;
                if (d > pior_hl) pior_hl = d;
                int ds = (int)lido[i][e] - (int)(esp_sh[i][e] * 128.0f);
                difere_hl += ds > 1 || ds < -1;
            }
    }
    Luz_Modo(modo_antes);
    Vu1_CelFaixas(faixas_antes);
    Luz_Neutra();
    snprintf(msg, (size_t)max, "a luz em 2 e em 3 faixas na VU1 (sem textura e com skin): diferenca maior %d por canal para a conta do EE; %d canais "
             "diferentes da luz sem faixas; o Half-Lambert na CorCel e na TexCel: diferenca maior %d, %d canais diferentes do SH%s",
             pior, mudou, pior_hl, difere_hl, nada ? "; nada na saida" : "");
    return !nada && pior <= 1 && mudou >= 6 && pior_hl <= 1 && difere_hl >= 2;
}

int Vu1_TestePrefixo(char *msg, int max)
{
    /* as contas de cada entrada (vu1.h, VU1_OCUPA): o lote de sempre, o fixo, os qwords por vértice, o múltiplo e o
     * prefixo que o jogo manda */
    static const struct {
        const char *nome;
        int lote, fixo, por, mult, p_jogo;
    } E[] = {
        { "Cor", VU1_LOTE_COR, 9, 4, 3, 2 },          { "Tex", VU1_LOTE_TEX, 9, 6, 3, 2 },
        { "CorLuz", VU1_LOTE_COR_LUZ, 9, 5, 3, 2 },   { "TexLuz", VU1_LOTE_TEX_LUZ, 9, 7, 3, 2 },
        { "Skin", VU1_LOTE_SKIN, 9, 7, 3, 2 },        { "SkinLuz", VU1_LOTE_SKIN_LUZ, 9, 8, 3, 2 },
        { "Morph", VU1_LOTE_MORPH, 9, 10, 3, 2 },     { "Particula", VU1_LOTE_PART, 11, 8, 1, 4 },
        { "Reflexo", VU1_LOTE_REFLEXO, 14, 6, 3, 7 }, { "Recorte", VU1_LOTE_RECORTE, 73, 22, 3, 2 },
        { "SkinRecorte", VU1_LOTE_SKIN_RECORTE, 73, 23, 3, 3 },
    };
    const int ps[3] = { 0, 2, VU1_PREFIXO_MAX };
    int erros = 0, pior = 0;
    char onde[48] = "";
    for (int e = 0; e < (int)(sizeof E / sizeof E[0]); e++) {
        for (int j = 0; j < 3; j++) {
            int k = LoteCabe(E[e].lote, E[e].fixo, ps[j], E[e].por, E[e].mult);
            int ocupa = VU1_OCUPA(E[e].fixo, ps[j], k, E[e].por);
            if (ocupa > pior) pior = ocupa;
            if (k <= 0 || ocupa > VU1_METADE || k % E[e].mult) {
                erros++;
                snprintf(onde, sizeof onde, "; %s p=%d k=%d ocupa %d", E[e].nome, ps[j], k, ocupa);
            }
        }
        /* com o prefixo do jogo, o lote de sempre (os mesmos triângulos por lote de antes) */
        if (LoteCabe(E[e].lote, E[e].fixo, E[e].p_jogo, E[e].por, E[e].mult) != E[e].lote) {
            erros++;
            snprintf(onde, sizeof onde, "; %s encolheu com p=%d", E[e].nome, E[e].p_jogo);
        }
        if (LoteCabe(E[e].lote, E[e].fixo, VU1_PREFIXO_MAX + 1, E[e].por, E[e].mult) != 0 ||
            LoteCabe(E[e].lote, E[e].fixo, -1, E[e].por, E[e].mult) != 0) {
            erros++;
            snprintf(onde, sizeof onde, "; %s aceitou o prefixo fora do limite", E[e].nome);
        }
    }

    /* as funções de verdade com o máximo + 1: recusadas antes de pôr qualquer coisa no pacote (o aviso fica de fora) */
    static VECTOR v[3] __attribute__((aligned(16)));
    static u32 c[3][4] __attribute__((aligned(16)));
    static u32 sk[3][4] __attribute__((aligned(16)));
    static VECTOR delta[6] __attribute__((aligned(16)));
    static const int tab[1][4] = { { 3, 0, 1, 0 } };
    MATRIX id __attribute__((aligned(16)));
    for (int i = 0; i < 16; i++) id[i] = (i % 5 == 0) ? 1.0f : 0.0f;
    const float tam[4] = { 1.0f, 1.0f, 64.0f, -1e6f }, pesos[2] = { 0.0f, 0.0f };
    Agua a;
    memset(&a, 0, sizeof a);
    const int fora = VU1_PREFIXO_MAX + 1, antes = s_prefixo_recusado, lotes = s_lotes;
    const int qw = s_cur ? (int)packet2_get_qw_count(s_cur) : 0;
    s_prefixo_recusado = antes + 1; /* não zero: o aviso de recusa não sai no teste */
    Vu1_Objeto(id, v, (const u32(*)[4])c, v, 3, 0, fora);
    Vu1_ObjetoLuz(id, v, (const u32(*)[4])c, 0, v, 3, 0, fora);
    Vu1_Faixa(id, v, (const u32(*)[4])c, 0, 0, 3, 0, -1);
    Vu1_ObjetoPronto(id, v, tab, 1, 0, 0, fora);
    Vu1_Particulas(id, tam, v, (const u32(*)[4])c, 3, 0, fora);
    Vu1_Agua(id, &a, 0.0f, 0, 1);
    Vu1_Reflexo(id, id, v, 0, v, 3, 0, fora, 0);
    Vu1_ObjetoSkin(id, v, (const u32(*)[4])c, 0, (const u32(*)[4])sk, 3, 0, fora);
    Vu1_ObjetoSkinLuz(id, v, (const u32(*)[4])c, 0, (const u32(*)[4])sk, v, 3, 0, fora);
    Vu1_ObjetoSkinMorphLuz(id, v, (const u32(*)[4])c, 0, (const u32(*)[4])sk, v, delta, pesos, 3, 0, fora);
    Vu1_ObjetoSkinCasco(id, v, (const u32(*)[4])c, (const u32(*)[4])sk, 3, 1.0f, 0, fora);
    Vu1_ObjetoRecorte(id, v, (const u32(*)[4])c, 0, v, 3, 0, fora, 1.0f, 0.99f);
    Vu1_ObjetoSkinRecorte(id, v, (const u32(*)[4])c, 0, (const u32(*)[4])sk, v, 3, 0, fora, 1.0f, 0.99f);
    const int recusados = s_prefixo_recusado - (antes + 1);
    s_prefixo_recusado = antes;
    const int qw_depois = s_cur ? (int)packet2_get_qw_count(s_cur) : 0;
    const int certo = erros == 0 && pior <= VU1_METADE && recusados == 13 && s_lotes == lotes && qw_depois == qw;
    snprintf(msg, (size_t)max,
             "11 entradas com o prefixo 0, 2 e %d: o maior lote ocupa %d de %d qwords; com o prefixo do jogo, os lotes de sempre "
             "(a particula 53 com p=4); %d de 13 chamadas fora do limite recusadas, %d qwords e %d lotes a mais no pacote%s",
             VU1_PREFIXO_MAX, pior, VU1_METADE, recusados, qw_depois - qw, s_lotes - lotes, onde);
    return certo;
}

/* ------------------------------------------------------------------ Item 11/15: VU1 Folhagem / Vento + Instancing */

void Vu1_Folhagem(MATRIX m, const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, int n, const float vento[4],
                  const qword_t *prefixo, int p)
{
    if (!Doutor_Matriz("Vu1_Folhagem", (const float *)m)) return;
    if (!pos || !cor || n < 3) return;
    const int lote = LoteCabe(VU1_LOTE_FOLHAGEM, 10, p, 6, 3);
    if (!lote) {
        RecusarPrefixo("Vu1_Folhagem", p);
        return;
    }
    float vx = vento ? vento[0] : 0.0f;
    float vy = vento ? vento[1] : 0.0f;
    float vz = vento ? vento[2] : 0.0f;
    u64 prim = GIF_SET_PRIM(PRIM_TRIANGLE, 1, st ? 1 : 0, 0, s_abe, 0, 0, 0, 0);
    for (int i = 0; i + 3 <= n; i += lote) {
        int k = n - i < lote ? (n - i) / 3 * 3 : lote;
        if (Sobra() < 28 + p + (s_copiar ? 3 * (k + 1) : 0)) {
            s_faltou = 1;
            return;
        }
        packet2_utils_vu_open_unpack(s_cur, 0, 1);
        packet2_add_u32(s_cur, (u32)k);
        packet2_add_u32(s_cur, (u32)p);
        packet2_add_u32(s_cur, 0);
        packet2_add_u32(s_cur, 0);
        packet2_add_data(s_cur, (void *)m, 4);
        packet2_add_data(s_cur, (void *)ESCALA, 1);
        packet2_add_data(s_cur, (void *)DESLOC, 1);
        packet2_add_float(s_cur, vx);
        packet2_add_float(s_cur, vy);
        packet2_add_float(s_cur, vz);
        packet2_add_float(s_cur, 0.0f);
        if (p > 0) {
            packet2_add_data(s_cur, (void *)prefixo, (u32)p);
            ContarTex0(prefixo, p);
        }
        packet2_add_u64(s_cur, GIF_SET_TAG(k, 1, 1, prim, GIF_FLG_PACKED, 3));
        packet2_add_u64(s_cur, DRAW_STQ2_REGLIST);
        packet2_utils_vu_close_unpack(s_cur);
        u32 base = 9 + (u32)p;
        Dados(base, pos + i, k);
        Dados(base + (u32)k, cor + i, k);
        Dados(base + 2 * (u32)k, st ? (const void *)(st + i) : (const void *)s_st_zero, k);
        packet2_utils_vu_add_start_program(s_cur, s_end[VU1E_FOLHAGEM]);
        s_tri += k / 3;
        s_lotes++;
    }
}

void Vu1_FolhagemInstancias(MATRIX view_screen, const VECTOR *inst_pos_esc, const float *inst_yaw, const float *inst_fase, int n_inst,
                            const VECTOR *pos, const u32 (*cor)[4], const VECTOR *st, int n_verts, const float vento_base[4], float tempo,
                            const qword_t *prefixo, int p)
{
    if (!view_screen || !inst_pos_esc || !pos || !cor || n_inst <= 0 || n_verts < 3) return;
    float bx = vento_base ? vento_base[0] : 0.18f;
    float by = vento_base ? vento_base[1] : 0.03f;
    float bz = vento_base ? vento_base[2] : 0.12f;
    float freq = (vento_base && vento_base[3] > 0.01f) ? vento_base[3] : 1.7f;

    for (int idx = 0; idx < n_inst; idx++) {
        float px = inst_pos_esc[idx][0];
        float py = inst_pos_esc[idx][1];
        float pz = inst_pos_esc[idx][2];
        float sc = inst_pos_esc[idx][3] > 0.01f ? inst_pos_esc[idx][3] : 1.0f;
        float yaw = inst_yaw ? inst_yaw[idx] : 0.0f;
        float fase = inst_fase ? inst_fase[idx] : ((float)idx * 0.73f);
        float c = cosf(yaw) * sc;
        float s = sinf(yaw) * sc;

        /* mundo = R_y(yaw) * S(sc) + T(px,py,pz) multiplicado por view_screen */
        MATRIX mw __attribute__((aligned(16)));
        MATRIX mvp __attribute__((aligned(16)));
        mw[0]  = c;    mw[1]  = 0.0f; mw[2]  = -s;   mw[3]  = 0.0f;
        mw[4]  = 0.0f; mw[5]  = sc;   mw[6]  = 0.0f; mw[7]  = 0.0f;
        mw[8]  = s;    mw[9]  = 0.0f; mw[10] = c;    mw[11] = 0.0f;
        mw[12] = px;   mw[13] = py;   mw[14] = pz;   mw[15] = 1.0f;
        matrix_multiply(mvp, mw, view_screen);

        float arg = tempo * freq + fase;
        float raj = sinf(arg);
        float raj2 = cosf(arg * 0.73f + 0.6f);
        float vento_i[4] = { bx * raj, by * raj2, bz * raj, 0.0f };
        Vu1_Folhagem(mvp, pos, cor, st, n_verts, vento_i, prefixo, p);
    }
}

int Vu1_TesteFolhagem(char *msg, int max)
{
    /* 1 triangulo: raiz (w=0), meio (w=0.5), copa (w=1.0) com vento forte */
    static VECTOR pos[3] __attribute__((aligned(16))) = {
        {  0.0f, 0.0f, 0.0f, 0.0f },
        {  0.5f, 1.0f, 0.0f, 0.5f },
        { -0.4f, 2.0f, 0.2f, 1.0f }
    };
    static VECTOR st[3] __attribute__((aligned(16))) = {
        { 0.0f, 1.0f, 0.0f, 0.0f },
        { 1.0f, 0.5f, 0.0f, 0.0f },
        { 0.5f, 0.0f, 0.0f, 0.0f }
    };
    static u32 cor[3][4] __attribute__((aligned(16))) = {
        { 90, 120, 60, 128 },
        { 110, 160, 70, 128 },
        { 140, 200, 90, 128 }
    };
    static MATRIX mvp __attribute__((aligned(16))) = {
        0.1f, 0, 0, 0,
        0, 0.1f, 0, 0,
        0, 0, 0.01f, 0.2f,
        0.0f, 0.0f, 0.0f, 2.0f
    };
    const float vento[4] = { 0.6f, 0.1f, -0.4f, 0.0f };
    volatile u32 *mem = (volatile u32 *)0x1100C000;
    EsperarVu1();
    for (int i = 0; i < 1024 * 4; i++) mem[i] = 0;
    Vu1_Comecar();
    Vu1_Folhagem(mvp, pos, (const u32(*)[4])cor, st, 3, vento, 0, 0);
    Vu1_Enviar();
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    EsperarVu1();

    /* sem prefixo: hdr(0), m(1..4), ESCALA(5), DESLOC(6), VENTO(7), GIFTAG(8), pos(9..11), cor(12..14), st(15..17), OUT(18..) */
    int tag_out = 18;
    const int bases[2] = { VU1_BASE, VU1_BASE + VU1_METADE };
    int achou = -1;
    for (int h = 0; h < 2 && achou < 0; h++)
        if (mem[(bases[h] + tag_out) * 4] != 0) achou = h;
    if (achou < 0) {
        snprintf(msg, (size_t)max, "sem saida na VU1");
        return 0;
    }

    int pior_dx = 0, pior_dy = 0;
    for (int i = 0; i < 3; i++) {
        float w_peso = pos[i][3];
        float px = pos[i][0] + vento[0] * w_peso;
        float py = pos[i][1] + vento[1] * w_peso;
        float pz = pos[i][2] + vento[2] * w_peso;
        float cx = mvp[0] * px + mvp[4] * py + mvp[8] * pz + mvp[12];
        float cy = mvp[1] * px + mvp[5] * py + mvp[9] * pz + mvp[13];
        float cw = mvp[3] * px + mvp[7] * py + mvp[11] * pz + mvp[15];
        float q = 1.0f / cw;
        int ex = (int)(((cx * q) * 2048.0f + 2048.0f) * 16.0f);
        int ey = (int)(((cy * q) * -2048.0f + 2048.0f) * 16.0f);
        int o = (bases[achou] + tag_out + 1 + 3 * i + 2) * 4;
        int lx = (int)mem[o];
        int ly = (int)mem[o + 1];
        int dx = abs(lx - ex);
        int dy = abs(ly - ey);
        if (dx > pior_dx) pior_dx = dx;
        if (dy > pior_dy) pior_dy = dy;
    }
    int ok = pior_dx <= 2 && pior_dy <= 2;
    snprintf(msg, (size_t)max, "raiz_fixa+sway_meio+copa erro=(%d,%d)/16px", pior_dx, pior_dy);
    return ok;
}
