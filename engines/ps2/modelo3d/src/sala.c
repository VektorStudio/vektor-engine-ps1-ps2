#include "sala.h"
#include "rw.h"
#include "marcas.h"
#include "entidade.h"
#include "spawn.h"
#include "mundo.h"
#include "pacote.h"

#include <stdio.h>
#include <string.h>
#include <stdlib.h>
#include <malloc.h>
#include <math.h>
#include <kernel.h>
#include <dma.h>
#include <gif_tags.h>
#include <gs_gp.h>

enum { S_NADA, S_ESCURECENDO, S_CLAREANDO };

typedef struct {
    float min[3], max[3];
    char destino[SALA_NOME];
    float chegada[4];
    int marca; /* 0 = destrancada; > 0: só abre com a marca do mundo ligada */
    int obj;   /* M7: o objeto que gira na troca (-1 = sem modelo), a dobradiça dele e onde ele estava */
    int sentido;
    float h[3], pos0[3], yaw0;
} Porta;

static Porta s_portas[SALA_PORTAS];
static int s_n_portas, s_estado, s_quadros, s_armadas = 1, s_trancada, s_avisou;
static char s_atual[SALA_NOME], s_destino[SALA_NOME];
static float s_chegada[4];
static SalaEntrar s_entrar;
static int s_girando = -1; /* M7: a porta cujo modelo gira neste escurecer */
/* HE2 etapa 3 (pedaço 3): a troca sem o fade, quando a sala vizinha já está inteira no buffer (e a porta não gira) */
static int s_direta, s_ultima_direta;
static char s_vizinha[32]; /* a sala do último ps2.sala_vizinha (vazio = não disse) */

void Sala_VizinhaPara(const char *nome) { snprintf(s_vizinha, sizeof s_vizinha, "%s", nome ? nome : ""); }

void Sala_Iniciar(SalaEntrar entrar)
{
    s_entrar = entrar;
    s_n_portas = 0;
    s_estado = S_NADA;
    s_quadros = 0;
    s_armadas = 1;
    s_trancada = s_avisou = 0;
    s_atual[0] = 0;
}

int Sala_Ir(const char *nome, float x, float y, float z, float yaw)
{
    if (s_estado != S_NADA || !nome) return 0;
    s_girando = -1;
    snprintf(s_destino, sizeof s_destino, "%s", nome);
    s_chegada[0] = x;
    s_chegada[1] = y;
    s_chegada[2] = z;
    s_chegada[3] = yaw;
    s_estado = S_ESCURECENDO;
    s_quadros = 0;
#ifdef PS2_PACOTE_SALAS
    s_direta = s_vizinha[0] && strcmp(s_vizinha, nome) == 0 && Pacote_VizinhaCompleta();
#else
    s_direta = 0;
#endif
    return 1;
}

int Sala_TrocaDireta(void) { return s_ultima_direta; }

int Sala_Porta(const float *min, const float *max, const char *destino, float x, float y, float z, float yaw)
{
    if (s_n_portas >= SALA_PORTAS || !destino) return 0;
    Porta *p = &s_portas[s_n_portas++];
    for (int e = 0; e < 3; e++) {
        p->min[e] = min[e] < max[e] ? min[e] : max[e];
        p->max[e] = min[e] < max[e] ? max[e] : min[e];
    }
    snprintf(p->destino, sizeof p->destino, "%s", destino);
    p->chegada[0] = x;
    p->chegada[1] = y;
    p->chegada[2] = z;
    p->chegada[3] = yaw;
    p->marca = 0;
    p->obj = -1;
    return 1;
}

int Sala_PortaCaixa(int i, float *min, float *max)
{
    if (i < 0 || i >= s_n_portas) return 0;
    for (int e = 0; e < 3; e++) {
        min[e] = s_portas[i].min[e];
        max[e] = s_portas[i].max[e];
    }
    return 1;
}

int Sala_PortaMarca(int marca)
{
    if (s_n_portas <= 0) return 0;
    s_portas[s_n_portas - 1].marca = marca > 0 ? marca : 0;
    return 1;
}

int Sala_PortaModelo(int obj, int lado, int sentido)
{
    if (s_n_portas <= 0) return 0;
    Porta *p = &s_portas[s_n_portas - 1];
    if (!Mundo_ObjetoInfo(obj, 0, p->pos0, &p->yaw0) || !Mundo_ObjetoDobradica(obj, lado, p->h)) return 0;
    p->obj = obj;
    p->sentido = sentido < 0 ? -1 : 1;
    return 1;
}

/* o modelo da porta p girado t (0 a 1) dos 90 graus em volta da dobradiça, que fica parada no mundo:
 * mundo = R(giro) * h + posição (o giro em Y do mundo.c), então a posição nova = dobradiça - R(giro novo) * h */
static void GirarPorta(const Porta *p, float t)
{
    float a = p->yaw0 + (float)p->sentido * 1.5707964f * t, c0 = cosf(p->yaw0), s0 = sinf(p->yaw0), c1 = cosf(a), s1 = sinf(a);
    float hx = p->h[0] * c0 + p->h[2] * s0 + p->pos0[0], hz = -p->h[0] * s0 + p->h[2] * c0 + p->pos0[2];
    Mundo_ObjetoMover(p->obj, hx - (p->h[0] * c1 + p->h[2] * s1), p->pos0[1], hz - (-p->h[0] * s1 + p->h[2] * c1), a);
}

int Sala_Trancada(void)
{
    int t = s_trancada;
    s_trancada = 0;
    return t;
}

static int Dentro(const Porta *p, float x, float y, float z)
{
    return x >= p->min[0] && x <= p->max[0] && y >= p->min[1] && y <= p->max[1] && z >= p->min[2] && z <= p->max[2];
}

int Sala_Quadro(float px, float py, float pz, float *chegada)
{
    switch (s_estado) {
    case S_NADA: {
        int em_alguma = -1;
        for (int i = 0; i < s_n_portas && em_alguma < 0; i++)
            if (Dentro(&s_portas[i], px, py, pz)) em_alguma = i;
        if (em_alguma < 0) s_armadas = 1, s_avisou = 0;
        else if (s_armadas) {
            const Porta *p = &s_portas[em_alguma];
            if (p->marca && !Marcas_Ler(p->marca)) {
                /* trancada: avisa uma vez por entrada (o script decide o som ou o diálogo) */
                if (!s_avisou) s_trancada = em_alguma + 1, s_avisou = 1;
            } else if (Sala_Ir(p->destino, p->chegada[0], p->chegada[1], p->chegada[2], p->chegada[3]) && p->obj >= 0)
                s_girando = em_alguma; /* M7: o modelo dela gira enquanto escurece */
        }
        return 0;
    }
    case S_ESCURECENDO:
        ++s_quadros;
        if (s_direta && s_girando < 0) s_quadros = SALA_FADE; /* a vizinha está no buffer: troca já, sem escurecer */
        else s_direta = 0;
        s_ultima_direta = s_direta;
        if (s_girando >= 0) GirarPorta(&s_portas[s_girando], (float)s_quadros / (float)SALA_FADE);
        if (s_quadros < SALA_FADE) return 0;
        s_girando = -1;
        /* a tela está preta: a sala de antes some inteira e a nova é carregada */
        Rw_SalaModo(1);
        Rw_SalaComecar();
        s_n_portas = 0;
        s_trancada = s_avisou = 0;
        snprintf(s_atual, sizeof s_atual, "%s", s_destino);
        if (s_entrar) s_entrar(s_atual);
        s_armadas = 0; /* as portas só depois que o jogador sair de todas */
        s_estado = S_CLAREANDO;
        s_quadros = 0;
        for (int e = 0; e < 4; e++) chegada[e] = s_chegada[e];
        return 1;
    case S_CLAREANDO:
        if (++s_quadros >= SALA_FADE || s_direta) s_estado = S_NADA;
        return 0;
    default:
        return 0;
    }
}

int Sala_Escuro(void)
{
    if (s_direta) return 0;
    if (s_estado == S_ESCURECENDO) return 128 * s_quadros / SALA_FADE;
    if (s_estado == S_CLAREANDO) return 128 - 128 * s_quadros / SALA_FADE;
    return 0;
}

const char *Sala_Atual(void) { return s_atual; }
int Sala_Portas(void) { return s_n_portas; }

int Sala_PortaInfo(int i, float *min, float *max, const char **destino, int *marca)
{
    if (i < 0 || i >= s_n_portas) return 0;
    for (int e = 0; e < 3; e++) {
        min[e] = s_portas[i].min[e];
        max[e] = s_portas[i].max[e];
    }
    *destino = s_portas[i].destino;
    *marca = s_portas[i].marca;
    return 1;
}

int Sala_PortaChegada(int i, float *chegada)
{
    if (i < 0 || i >= s_n_portas) return 0;
    for (int e = 0; e < 4; e++) chegada[e] = s_portas[i].chegada[e];
    return 1;
}

static qword_t *AD(qword_t *q, u64 v, u64 r)
{
    q->dw[0] = v;
    q->dw[1] = r;
    return q + 1;
}

static qword_t *Fade(qword_t *q, const framebuffer_t *tela, int escuro)
{
    if (escuro <= 0) return q;
    int ox = 2048 - (int)tela->width / 2, oy = 2048 - (int)tela->height / 2;
    qword_t *tag = q++;
    int n = 0;
#define R(v, r) (q = AD(q, (v), (r)), n++)
    /* (Cs - Cd) * As + Cd com Cs = preto: Cd * (1 - As), As = o escuro; sem o teste de Z, por cima de tudo */
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1);
    R(GS_SET_ALPHA(0, 1, 0, 1, 0), GS_REG_ALPHA_1);
    R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 1, 0, 0, 0, 0), GS_REG_PRIM);
    R(GS_SET_RGBAQ(0, 0, 0, (unsigned)(escuro > 128 ? 128 : escuro), 0x3F800000), GS_REG_RGBAQ);
    R(GS_SET_XYZ(ox << 4, oy << 4, 0), GS_REG_XYZ2);
    /* passa 1 pixel da borda e o recorte do GS corta: a regra de preenchimento não perde a última linha (regra 12) */
    R(GS_SET_XYZ((ox + (int)tela->width + 1) << 4, (oy + (int)tela->height + 1) << 4, 0), GS_REG_XYZ2);
    R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 2), GS_REG_TEST_1); /* o teste de Z do jogo (GEQUAL) de volta */
#undef R
    tag->dw[0] = GIF_SET_TAG(n, 0, 0, 0, GIF_FLG_PACKED, 1);
    tag->dw[1] = GIF_REG_AD;
    return q;
}

qword_t *Sala_DesenharFade(qword_t *q, const framebuffer_t *tela) { return Fade(q, tela, Sala_Escuro()); }

/* ------------------------------------------------------------------ o teste */

extern const unsigned char g_RwCuboListaComum[];
extern const size_t g_RwCuboListaComumTam;

static int s_teste_entradas;
#define MARCA_TESTE (MARCAS_TOTAL - 1)

static void EntrarTeste(const char *nome)
{
    char e[80];
    s_teste_entradas++;
    int n = nome[0] == 'A' ? 2 : 1;
    for (int i = 0; i < n; i++) Rw_DeBuffer(g_RwCuboListaComum, g_RwCuboListaComumTam, (float)i * 2.0f, 0, 0, e, sizeof e);
    if (nome[0] == 'A') {
        const float mn[3] = { 0, 0, 0 }, mx[3] = { 1, 1, 1 };
        Sala_Porta(mn, mx, "B", 5, 0, 5, 1.5f);
        const float tn[3] = { 3, 0, 0 }, tx[3] = { 4, 1, 1 };
        Sala_Porta(tn, tx, "B", 7, 0, 7, 0);
        Sala_PortaMarca(MARCA_TESTE);
    }
}

/* até a troca acabar: devolve os quadros e o escuro maior; chegada recebe o ponto */
static int Andar(float px, float py, float pz, float *chegada, int *maior, int *voltou)
{
    int q = 0;
    *maior = 0;
    *voltou = 0;
    do {
        if (Sala_Quadro(px, py, pz, chegada)) *voltou = 1;
        if (Sala_Escuro() > *maior) *maior = Sala_Escuro();
        q++;
    } while ((s_estado != S_NADA || q < 2) && q < 200);
    return q;
}

int Sala_Teste(const framebuffer_t *tela, const zbuffer_t *z, void (*ler)(const framebuffer_t *, u32 *, int, int, int, int), char *msg, int max)
{
    (void)z;
    SalaEntrar antes = s_entrar;
    Sala_Iniciar(EntrarTeste);
    s_teste_entradas = 0;
    int erros = 0, tranc_ok = 0, maior, voltou, ram_a, ram_b, ram_a2, vram, mod_a, mod_b, mod_a2;
    float ch[4] = { 0, 0, 0, 0 };
    Sala_Ir("A", 0, 0, 0, 0);
    int quadros = Andar(9, 9, 9, ch, &maior, &voltou);
    Rw_SalaUso(&ram_a, &vram, &mod_a);
    erros += maior != 128 - 128 / SALA_FADE && maior != 128;
    erros += !voltou || s_teste_entradas != 1 || strcmp(Sala_Atual(), "A") != 0 || Sala_Portas() != 2 || mod_a != 2;
    /* a porta trancada: com a marca desligada não abre e avisa uma vez só; saindo e entrando, avisa de novo */
    int marca_antes = Marcas_Ler(MARCA_TESTE);
    tranc_ok = 1;
    Marcas_Gravar(MARCA_TESTE, 0);
    Andar(9, 9, 9, ch, &maior, &voltou);
    Andar(3.5f, 0.5f, 0.5f, ch, &maior, &voltou);
    tranc_ok &= !voltou && strcmp(Sala_Atual(), "A") == 0 && Sala_Trancada() == 2 && Sala_Trancada() == 0;
    Andar(3.5f, 0.5f, 0.5f, ch, &maior, &voltou);
    tranc_ok &= !voltou && Sala_Trancada() == 0;
    Andar(9, 9, 9, ch, &maior, &voltou);
    Andar(3.5f, 0.5f, 0.5f, ch, &maior, &voltou);
    tranc_ok &= Sala_Trancada() == 2;
    /* destrancada pela marca: abre (vai para B no ponto 7,0,7) */
    Marcas_Gravar(MARCA_TESTE, 1);
    Andar(9, 9, 9, ch, &maior, &voltou);
    Andar(3.5f, 0.5f, 0.5f, ch, &maior, &voltou);
    tranc_ok &= voltou && strcmp(Sala_Atual(), "B") == 0 && ch[0] == 7.0f && ch[2] == 7.0f;
    Marcas_Gravar(MARCA_TESTE, marca_antes);
    erros += !tranc_ok;
    Sala_Ir("A", 0, 0, 0, 0);
    Andar(9, 9, 9, ch, &maior, &voltou);
    Rw_SalaUso(&ram_a, &vram, &mod_a);
    /* o jogador na porta (dentro da caixa): vai para B, no ponto da porta */
    int q_porta = Andar(9, 9, 9, ch, &maior, &voltou); /* fora da porta: nada (e arma as portas) */
    erros += voltou;
    Andar(0.5f, 0.5f, 0.5f, ch, &maior, &voltou);
    Rw_SalaUso(&ram_b, &vram, &mod_b);
    erros += !voltou || strcmp(Sala_Atual(), "B") != 0 || ch[0] != 5.0f || ch[2] != 5.0f || ch[3] != 1.5f || Sala_Portas() != 0 || mod_b != 1;
    erros += !(ram_b > 0 && ram_b * 2 <= ram_a + 32 && ram_b * 2 >= ram_a - 32);
    /* de volta para A pelo script: a mesma RAM de antes (nada cresce) */
    Sala_Ir("A", 0, 0, 0, 0);
    Andar(9, 9, 9, ch, &maior, &voltou);
    Rw_SalaUso(&ram_a2, &vram, &mod_a2);
    erros += ram_a2 != ram_a || mod_a2 != 2 || s_teste_entradas != 5;
    (void)q_porta;
    /* o fim: a sala de teste some e o modo de sala volta a desligado (o jogo liga quando usar a primeira sala) */
    Rw_SalaComecar();
    Rw_SalaModo(0);
    Sala_Iniciar(antes);
    /* o fade lido da tela: um branco 200 com o escuro 64 (a metade) dá 100 */
    int lido_meio = -1;
    if (ler) {
        int w = (int)tela->width, h = (int)tela->height, ox = 2048 - w / 2, oy = 2048 - h / 2;
        static qword_t pac[32] __attribute__((aligned(64)));
        qword_t *q = pac, *tag = q++;
        int n = 0;
#define R(v, r) (q = AD(q, (v), (r)), n++)
        R(GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1), GS_REG_TEST_1);
        R(GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 0, 0, 0, 0, 0), GS_REG_PRIM);
        R(GS_SET_RGBAQ(200, 200, 200, 0x80, 0x3F800000), GS_REG_RGBAQ);
        R(GS_SET_XYZ((ox + 300) << 4, (oy + 120) << 4, 0), GS_REG_XYZ2);
        R(GS_SET_XYZ((ox + 340) << 4, (oy + 150) << 4, 0), GS_REG_XYZ2);
#undef R
        tag->dw[0] = GIF_SET_TAG(n, 0, 0, 0, GIF_FLG_PACKED, 1);
        tag->dw[1] = GIF_REG_AD;
        q = Fade(q, tela, 64);
        q->dw[0] = GIF_SET_TAG(1, 1, 0, 0, GIF_FLG_PACKED, 1);
        q->dw[1] = GIF_REG_AD;
        q++;
        q = AD(q, 1, GS_REG_FINISH);
        *(volatile u64 *)0x12001000 = 2;
        FlushCache(0);
        dma_channel_send_normal(DMA_CHANNEL_GIF, pac, q - pac, 0, 0);
        dma_wait_fast();
        int voltas = 0;
        while (!(*(volatile u64 *)0x12001000 & 2) && ++voltas < 20000000)
            ;
        *(volatile u64 *)0x12001000 = 2;
        u32 *l = (u32 *)memalign(64, (size_t)w * 16 * 4);
        if (l) {
            ler(tela, l, 0, 128, w, 16);
            lido_meio = (int)(l[8 * w + 320] & 0xFF);
            free(l);
        }
        (void)h;
#ifdef PS2_TELA16
        const int folga = 9;
#else
        const int folga = 2;
#endif
        if (abs(lido_meio - 100) > folga) erros++;
    }
    snprintf(msg, (size_t)max, "sala A (2 cubos, %d bytes da arena, 2 portas) em %d quadros com o fade ate %d; a porta trancada pela marca %s; a porta levou para B (1 cubo, %d bytes) no ponto 5,0,5; de volta para A: %d bytes (o mesmo); o fade de 50%% sobre o 200: %d",
             ram_a, quadros, 128, tranc_ok ? "nao abriu, avisou e abriu com a marca" : "FALHOU", ram_b, ram_a2, lido_meio);
    return erros == 0;
}

/* ------------------------------------------------------------------ PORTAGIRO (M7) */

static void EntrarVazia(const char *nome) { (void)nome; }

/* a dobradiça do objeto no mundo (x, z), pela posição e pelo giro de agora */
static void DobradicaNoMundo(int obj, const float *h, float *w)
{
    float pos[3], yaw;
    Mundo_ObjetoInfo(obj, 0, pos, &yaw);
    w[0] = h[0] * cosf(yaw) + h[2] * sinf(yaw) + pos[0];
    w[1] = -h[0] * sinf(yaw) + h[2] * cosf(yaw) + pos[2];
}

int Sala_TestePortaModelo(char *msg, int max)
{
    int obj = Mundo_ObjetoColocar(0, 2.0f, 0.0f, 3.0f, 0.3f, 1.0f, 0);
    if (obj < 0) {
        snprintf(msg, (size_t)max, "o projeto nao tem objetos da Producao IA");
        return -1;
    }
    SalaEntrar antes = s_entrar;
    Sala_Iniciar(EntrarVazia);
    const float mn[3] = { 0, 0, 0 }, mx[3] = { 1, 2, 1 };
    Sala_Porta(mn, mx, "B", 5, 0, 5, 0);
    int ligou = Sala_PortaModelo(obj, 1, 1), sem = Sala_PortaModelo(MUNDO_COLOCADOS, 1, 1) == 0;
    float h[3] = { 0, 0, 0 }, w0[2] = { 0, 0 }, wm[2] = { 0, 0 }, wf[2] = { 0, 0 }, y_meio = 0, y_fim = 0, ch[4];
    Mundo_ObjetoDobradica(obj, 1, h);
    DobradicaNoMundo(obj, h, w0);
    Sala_Quadro(9, 9, 9, ch);          /* fora: arma as portas */
    Sala_Quadro(0.5f, 0.5f, 0.5f, ch); /* na porta: começa a escurecer */
    int q = 0;
    while (s_estado == S_ESCURECENDO && q < 2 * SALA_FADE) {
        Sala_Quadro(0.5f, 0.5f, 0.5f, ch);
        q++;
        if (s_estado == S_ESCURECENDO && s_quadros == SALA_FADE / 2) {
            Mundo_ObjetoInfo(obj, 0, 0, &y_meio);
            DobradicaNoMundo(obj, h, wm);
        }
        if (s_estado == S_ESCURECENDO && s_quadros == SALA_FADE - 1) {
            Mundo_ObjetoInfo(obj, 0, 0, &y_fim);
            DobradicaNoMundo(obj, h, wf);
        }
    }
    /* o último quadro do escurecer (o 20º) gira até os 90 graus e troca a sala; o de antes (o 19º) está em 19/20 */
    float esperado_meio = 0.3f + 1.5707964f * 0.5f, esperado_fim = 0.3f + 1.5707964f * (float)(SALA_FADE - 1) / (float)SALA_FADE;
    float y_final = 0;
    Mundo_ObjetoInfo(obj, 0, 0, &y_final);
    float mexeu = fabsf(wm[0] - w0[0]) + fabsf(wm[1] - w0[1]) + fabsf(wf[0] - w0[0]) + fabsf(wf[1] - w0[1]);
    int ok = ligou && sem && fabsf(y_meio - esperado_meio) < 0.001f && fabsf(y_fim - esperado_fim) < 0.001f &&
             fabsf(y_final - (0.3f + 1.5707964f)) < 0.001f && mexeu < 0.001f && (fabsf(h[0]) + fabsf(h[2])) > 0.0f;
    snprintf(msg, (size_t)max, "o modelo da porta girou %.1f graus no meio do escurecer e %.1f no fim (esperado 45 e 90); a dobradica (%.2f, %.2f do modelo) andou %.4f m; objeto que nao existe recusado %d",
             (double)((y_meio - 0.3f) * 57.29578f), (double)((y_final - 0.3f) * 57.29578f), (double)h[0], (double)h[2], (double)mexeu, sem);
    /* o fim: o objeto sai, a sala de teste some e o modo de sala volta a desligado */
    Mundo_ObjetoTirar(obj);
    Mundo_ObjetosSoltar();
    Rw_SalaComecar();
    Rw_SalaModo(0);
    Sala_Iniciar(antes);
    return ok;
}

/* ------------------------------------------------------------------ SALACICLO (item 48f) */

/* a sala do ciclo: o mesmo que o EntrarSala do main.c faz (as entidades e os spawns de antes somem) e o conteúdo dela:
 * os cubos (2 em A, 1 em B) e 3 spawns que criam 20 entidades ao todo (8 + 8 + 4) */
static void EntrarCiclo(const char *nome)
{
    char e[80];
    s_teste_entradas++;
    Ent_Limpar();
    Spawn_Limpar();
    int n = nome[0] == 'A' ? 2 : 1;
    for (int i = 0; i < n; i++) Rw_DeBuffer(g_RwCuboListaComum, g_RwCuboListaComumTam, (float)i * 2.0f, 0, 0, e, sizeof e);
    for (int k = 0; k < 3; k++) {
        SpawnDef d;
        memset(&d, 0, sizeof d);
        d.tipo = ENT_MOB;
        d.maximo = k < 2 ? 8 : 4;
        d.total = d.maximo;
        d.gatilho = SPAWN_ENTRAR;
        d.x = 20.0f + (float)k * 3.0f;
        d.z = 20.0f;
        d.depois = -1;
        d.rw = -1;
        d.ator = -1;
        Spawn_Criar(&d);
    }
}

static int Vivas(void)
{
    int n = 0;
    for (int k = 0; k < ENT_MAX; k++) n += Ent_Pegar(k) != 0;
    return n;
}

int Sala_TesteCiclo(char *msg, int max)
{
    SalaEntrar antes = s_entrar;
    Sala_Iniciar(EntrarCiclo);
    s_teste_entradas = 0;
    float ch[4] = { 0, 0, 0, 0 };
    const float longe[3] = { -50.0f, 0, -50.0f };
    int maior, voltou, erros = 0, ram_a = -1, ram_b = -1, criadas_min = ENT_MAX, criadas_max = 0, sobrou_max = 0;
    long heap0 = 0, heap1 = 0;
    for (int c = 0; c < SALA_CICLOS; c++) {
        const char *nome = (c & 1) ? "B" : "A";
        Sala_Ir(nome, 0, 0, 0, 0);
        Andar(9, 9, 9, ch, &maior, &voltou);
        erros += strcmp(Sala_Atual(), nome) != 0;
        /* os spawns criam uma entidade por quadro cada um: 8 quadros para as 20 */
        for (int q = 0; q < 12; q++) Spawn_Quadro(longe);
        int criadas = Vivas(), ram, vram, mod;
        if (criadas < criadas_min) criadas_min = criadas;
        if (criadas > criadas_max) criadas_max = criadas;
        Rw_SalaUso(&ram, &vram, &mod);
        int *ref = nome[0] == 'A' ? &ram_a : &ram_b;
        if (*ref < 0) *ref = ram;
        else erros += ram != *ref; /* a mesma sala usa sempre a mesma RAM: nada cresce */
        /* destruir: todas apagadas; os spawns já criaram o total e não criam mais */
        for (int k = 0; k < ENT_MAX; k++) Ent_Apagar(k);
        for (int q = 0; q < 3; q++) Spawn_Quadro(longe);
        if (Vivas() > sobrou_max) sobrou_max = Vivas();
        /* o heap do sistema (o malloc) medido depois que A e B carregaram uma vez (a arena das salas já existe) */
        if (c == 1) heap0 = (long)mallinfo().uordblks;
    }
    heap1 = (long)mallinfo().uordblks;
    /* o fim: a arena da sala volta para o zero e o modo de sala desliga (como no SALATEST) */
    Rw_SalaComecar();
    int ram_fim, vram_fim, mod_fim;
    Rw_SalaUso(&ram_fim, &vram_fim, &mod_fim);
    Ent_Limpar();
    Spawn_Limpar();
    Rw_SalaModo(0);
    Sala_Iniciar(antes);
    erros += criadas_min != 20 || criadas_max != 20 || sobrou_max != 0 || heap1 != heap0 || ram_fim != 0 || mod_fim != 0;
    erros += s_teste_entradas != SALA_CICLOS || ram_a <= 0 || ram_b <= 0;
    snprintf(msg, (size_t)max, "%d trocas de sala com 20 entidades criadas pelos spawns e apagadas em cada (criadas %d a %d, sobraram %d); a RAM da sala A %d bytes e da B %d sempre iguais; o heap %ld -> %ld bytes (%+ld); a arena da sala no fim: %d bytes",
             s_teste_entradas, criadas_min, criadas_max, sobrou_max, ram_a, ram_b, heap0, heap1, heap1 - heap0, ram_fim);
    return erros == 0;
}
