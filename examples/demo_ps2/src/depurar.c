/* O menu de depuração do PS2 (M13, 09/11): ver depurar.h. */
#include "depurar.h"

#include <stdio.h>
#include <string.h>
#ifdef DEP_SEM_PAD
#define PAD_SELECT 0x0001
#define PAD_UP 0x0010
#define PAD_RIGHT 0x0020
#define PAD_DOWN 0x0040
#define PAD_LEFT 0x0080
#define PAD_L2 0x0100
#define PAD_R2 0x0200
#define PAD_L1 0x0400
#define PAD_R1 0x0800
#define PAD_TRIANGLE 0x1000
#define PAD_CROSS 0x4000
#else
#include <libpad.h>
#endif
#ifndef DEP_SEM_DESENHO
#include "texto.h"
#include <draw2d.h>
#endif

#define DEP_COMBO (PAD_L1 | PAD_L2 | PAD_R1 | PAD_R2 | PAD_SELECT)

typedef struct {
    char nome[DEP_NOME];
    float chegada[4];
    int tem_chegada;
} DepSala;

static DepAcoes s_acoes;
static DepSala s_salas[DEP_SALAS];
static int s_n_salas, s_aberto, s_sel, s_sala, s_invencivel, s_espera;
static u32 s_antes;
static const char *s_msg = "";
static char s_onde[DEP_NOME];
static float s_pos[3];

void Dep_Iniciar(const DepAcoes *acoes)
{
    if (acoes) s_acoes = *acoes;
    else memset(&s_acoes, 0, sizeof s_acoes);
}

int Dep_Aberto(void) { return s_aberto; }
int Dep_Invencivel(void) { return s_invencivel; }
int Dep_Salas(void) { return s_n_salas; }
int Dep_Selecionado(void) { return s_sel; }
const char *Dep_Mensagem(void) { return s_msg; }

void Dep_Fechar(void)
{
    s_aberto = 0;
    s_espera = 0;
}

static int Achar(const char *nome)
{
    for (int i = 0; i < s_n_salas; i++)
        if (strcmp(s_salas[i].nome, nome) == 0) return i;
    return -1;
}

void Dep_Conhecer(const char *nome, float x, float y, float z, float yaw)
{
    if (!nome || !nome[0]) return;
    int i = Achar(nome);
    if (i < 0) {
        if (s_n_salas >= DEP_SALAS) return;
        i = s_n_salas++;
        snprintf(s_salas[i].nome, sizeof s_salas[i].nome, "%s", nome);
        s_salas[i].tem_chegada = 0;
    }
    if (s_salas[i].tem_chegada) return;
    s_salas[i].chegada[0] = x;
    s_salas[i].chegada[1] = y;
    s_salas[i].chegada[2] = z;
    s_salas[i].chegada[3] = yaw;
    s_salas[i].tem_chegada = 1;
}

void Dep_Onde(const char *sala, float x, float y, float z)
{
    snprintf(s_onde, sizeof s_onde, "%s", sala ? sala : "");
    s_pos[0] = x;
    s_pos[1] = y;
    s_pos[2] = z;
}

static void Lua(const char *acao)
{
    if (s_acoes.avisar_lua) s_acoes.avisar_lua(acao);
}

static void Escolher(void)
{
    switch (s_sel) {
    case DEP_SALA:
        if (s_sala < 0 || s_sala >= s_n_salas) {
            s_msg = "NENHUMA SALA CONHECIDA";
            break;
        }
        Lua("sala");
        if (s_acoes.ir && s_acoes.ir(s_salas[s_sala].nome, s_salas[s_sala].chegada)) {
            s_msg = "INDO PARA A SALA";
            Dep_Fechar();
        } else
            s_msg = "NAO DEU (UMA TROCA DE SALA JA ESTA EM CURSO)";
        break;
    case DEP_INVENCIVEL:
        s_invencivel = !s_invencivel;
        s_msg = s_invencivel ? "INVENCIVEL LIGADO" : "INVENCIVEL DESLIGADO";
        Lua("invencivel");
        break;
    case DEP_ITENS:
        /* o itens() chama o depurar("itens") do Lua e diz se o jogo tem a função */
        s_msg = s_acoes.itens && s_acoes.itens() ? "O JOGO DEU OS ITENS" : "O JOGO NAO TEM depurar(\"itens\")";
        break;
    case DEP_CENA:
        Lua("cena");
        if (s_acoes.pular && s_acoes.pular()) {
            s_msg = "CENA PULADA";
            Dep_Fechar();
        } else
            s_msg = "NENHUMA CENA TOCANDO";
        break;
    case DEP_RELATO:
        Lua("relato");
        s_msg = s_acoes.relato && s_acoes.relato() == 0 ? "RELATO GRAVADO NO CARTAO" : "O CARTAO FALHOU";
        break;
    case DEP_CAPTURA:
        Lua("captura");
        if (s_acoes.capturar) s_acoes.capturar();
        s_msg = "QUADRO CAPTURADO (host:quadro.bin)";
        Dep_Fechar(); /* o quadro capturado é o do jogo, sem o menu por cima */
        break;
    default:
        Dep_Fechar();
        break;
    }
}

int Dep_Quadro(u32 botoes)
{
    u32 novos = botoes & ~s_antes;
    int combo = (botoes & DEP_COMBO) == DEP_COMBO && (s_antes & DEP_COMBO) != DEP_COMBO;
    s_antes = botoes;
    if (combo) {
        s_aberto = !s_aberto;
        s_espera = DEP_ESPERA; /* os botões do combo ainda seguros não mexem no menu */
        if (s_aberto) {
            s_msg = "";
            if (s_sala >= s_n_salas) s_sala = 0;
            int a = Achar(s_onde); /* a lista começa na sala onde o jogador está */
            if (a >= 0) s_sala = a;
        }
        return s_aberto;
    }
    if (!s_aberto) return 0;
    if (s_espera > 0) {
        s_espera--;
        if (!(novos & (PAD_UP | PAD_DOWN | PAD_LEFT | PAD_RIGHT | PAD_CROSS | PAD_TRIANGLE))) return 1;
    }
    if (botoes & PAD_UP) s_sel = (s_sel + DEP_ITENS_N - 1) % DEP_ITENS_N;
    else if (botoes & PAD_DOWN) s_sel = (s_sel + 1) % DEP_ITENS_N;
    else if ((botoes & (PAD_LEFT | PAD_RIGHT)) && s_sel == DEP_SALA && s_n_salas > 0)
        s_sala = (s_sala + ((botoes & PAD_LEFT) ? s_n_salas - 1 : 1)) % s_n_salas;
    else if (novos & PAD_CROSS)
        Escolher();
    else if (novos & PAD_TRIANGLE)
        Dep_Fechar();
    else
        return s_aberto;
    s_espera = DEP_ESPERA;
    return s_aberto;
}

static int Cm(float v) { return (int)(v * 100.0f + (v < 0.0f ? -0.5f : 0.5f)); }

int Dep_Linhas(char linhas[][DEP_LETRAS], int max)
{
    static const char *const nomes[DEP_ITENS_N] = { "SALA", "INVENCIVEL", "TODOS OS ITENS", "PULAR A CENA", "GRAVAR RELATO (CARTAO)",
                                                    "CAPTURAR O QUADRO", "FECHAR" };
    int n = 0;
    if (n < max) snprintf(linhas[n++], DEP_LETRAS, "== DEPURACAO (BUILD DE TESTE) ==");
    for (int i = 0; i < DEP_ITENS_N && n < max; i++) {
        const char *seta = i == s_sel ? ">>" : "  ";
        if (i == DEP_SALA)
            snprintf(linhas[n++], DEP_LETRAS, "%s SALA < %.20s > %d/%d", seta, s_n_salas ? s_salas[s_sala].nome : "-", s_n_salas ? (s_sala + 1) & 63 : 0,
                     s_n_salas & 63);
        else if (i == DEP_INVENCIVEL)
            snprintf(linhas[n++], DEP_LETRAS, "%s INVENCIVEL: %s", seta, s_invencivel ? "SIM" : "NAO");
        else
            snprintf(linhas[n++], DEP_LETRAS, "%s %s", seta, nomes[i]);
    }
    if (n < max) snprintf(linhas[n++], DEP_LETRAS, "AQUI: %.20s  X %d Z %d cm", s_onde[0] ? s_onde : "-", Cm(s_pos[0]), Cm(s_pos[2]));
    if (n < max) snprintf(linhas[n++], DEP_LETRAS, "%s", s_msg);
    if (n < max) snprintf(linhas[n++], DEP_LETRAS, "X ESCOLHE  TRIANGULO FECHA");
    return n;
}

#ifndef DEP_SEM_DESENHO
qword_t *Dep_Desenhar(qword_t *q, const framebuffer_t *frame)
{
    if (!s_aberto) return q;
    char li[DEP_LINHAS][DEP_LETRAS];
    int n = Dep_Linhas(li, DEP_LINHAS);
    int mx = (int)frame->width / 2, my = (int)frame->height / 2;
    const int x0 = 40, y0 = 48, alt = 20;
    atest_t at = { .enable = DRAW_DISABLE, .method = ATEST_METHOD_GREATER, .compval = 0, .keep = ATEST_KEEP_FRAMEBUFFER };
    dtest_t dt = { .enable = DRAW_DISABLE, .pass = DRAW_DISABLE };
    ztest_t zt = { .enable = DRAW_ENABLE, .method = ZTEST_METHOD_ALLPASS };
    q = draw_pixel_test(q, 0, &at, &dt, &zt);
    rect_t r;
    r.color.r = 8;
    r.color.g = 8;
    r.color.b = 16;
    r.color.a = 0x80;
    r.color.q = 1.0f;
    r.v0.x = (float)(x0 - 12 - mx);
    r.v0.y = (float)(y0 - 10 - my);
    r.v1.x = (float)((int)frame->width - x0 + 12 - mx);
    r.v1.y = (float)(y0 + n * alt + 6 - my);
    r.v0.z = r.v1.z = 0xFFFFFFFFu;
    q = draw_rect_filled(q, 0, &r);
    zt.method = ZTEST_METHOD_GREATER_EQUAL;
    q = draw_pixel_test(q, 0, &at, &dt, &zt);
    for (int i = 0; i < n; i++) {
        int sel = i == s_sel + 1;
        q = i == 0 ? Texto_Desenhar(q, x0, y0, li[i], 128, 110, 40)
                   : Texto_Desenhar(q, x0, y0 + i * alt, li[i], sel ? 128 : 100, sel ? 128 : 100, sel ? 60 : 100);
    }
    return q;
}
#endif

/* ------------------------------------------------------------------ o autoteste */

static int t_ir, t_itens, t_pular, t_relato, t_capturar, t_lua;
static char t_destino[DEP_NOME];
static float t_chegada[4];
static int T_Ir(const char *s, const float *c)
{
    t_ir++;
    snprintf(t_destino, sizeof t_destino, "%s", s);
    memcpy(t_chegada, c, sizeof t_chegada);
    return 1;
}
static int T_Pular(void) { return ++t_pular, 0; }
static int T_Relato(void) { return ++t_relato, 0; }
static void T_Capturar(void) { t_capturar++; }
static void T_Lua(const char *acao) { (void)acao; t_lua++; }

/* aperta um botão por um quadro (o combo, ou um botão sozinho) e solta, esperando o menu aceitar o próximo */
static int Apertar(u32 b)
{
    Dep_Quadro(b);
    int r = Dep_Quadro(0);
    for (int i = 0; i < DEP_ESPERA + 1; i++) r = Dep_Quadro(0);
    return r;
}

int Dep_Teste(char *msg, int max)
{
    /* guarda o estado do jogo (as salas que ele já conhece) e devolve no fim */
    static DepSala g_salas[DEP_SALAS];
    DepAcoes g_acoes = s_acoes;
    int g_n = s_n_salas, g_aberto = s_aberto, g_sel = s_sel, g_sala = s_sala, g_inv = s_invencivel;
    u32 g_antes = s_antes;
    char g_onde[DEP_NOME];
    float g_pos[3] = { s_pos[0], s_pos[1], s_pos[2] };
    memcpy(g_salas, s_salas, sizeof s_salas);
    memcpy(g_onde, s_onde, sizeof s_onde);

    t_ir = t_itens = t_pular = t_relato = t_capturar = t_lua = 0;
    DepAcoes a = { T_Ir, 0, T_Pular, T_Relato, T_Capturar, T_Lua };
    Dep_Iniciar(&a);
    s_n_salas = s_aberto = s_sel = s_sala = s_invencivel = 0;
    s_antes = 0;
    Dep_Onde("porao", 1.25f, 0.0f, -3.5f);

    int abriu = Apertar(DEP_COMBO);
    /* a sala sem nenhuma conhecida é recusada (nada é chamado) */
    Apertar(PAD_CROSS);
    int recusa = t_ir == 0 && s_aberto;
    Dep_Conhecer("porao", 1.25f, 0.0f, -3.5f, 0.0f);
    Dep_Conhecer("cozinha", 4.0f, 0.0f, 2.0f, 1.5f);
    Dep_Conhecer("cozinha", 9.0f, 9.0f, 9.0f, 9.0f); /* a 2ª vez não troca a chegada */
    Apertar(PAD_RIGHT);
    int escolheu = s_sala == 1;
    Apertar(PAD_CROSS);
    int foi = t_ir == 1 && strcmp(t_destino, "cozinha") == 0 && t_chegada[0] == 4.0f && t_chegada[3] == 1.5f && !s_aberto;
    /* o invencível liga e desliga; o cursor dá a volta pela lista */
    Apertar(DEP_COMBO);
    Apertar(PAD_DOWN);
    Apertar(PAD_CROSS);
    int liga = s_invencivel;
    Apertar(PAD_CROSS);
    int desliga = !s_invencivel;
    Apertar(PAD_UP);
    Apertar(PAD_UP);
    int volta = s_sel == DEP_FECHAR;
    /* sem cena tocando, o PULAR fica aberto e avisa; o relato grava; a captura fecha o menu */
    Apertar(PAD_UP);
    Apertar(PAD_UP);
    Apertar(PAD_UP);
    Apertar(PAD_CROSS); /* PULAR A CENA */
    int cena = t_pular == 1 && s_aberto;
    Apertar(PAD_DOWN);
    Apertar(PAD_CROSS); /* GRAVAR RELATO */
    int relato = t_relato == 1 && strcmp(s_msg, "RELATO GRAVADO NO CARTAO") == 0;
    Apertar(PAD_DOWN);
    Apertar(PAD_CROSS); /* CAPTURAR O QUADRO */
    int captura = t_capturar == 1 && !s_aberto;
    /* as linhas: o título, os 7 itens, onde está, a mensagem e a ajuda; a posição em cm */
    char li[DEP_LINHAS][DEP_LETRAS];
    int n = Dep_Linhas(li, DEP_LINHAS);
    int linhas = n == 11 && strstr(li[8], "porao") && strstr(li[8], "X 125 Z -350");
    /* o triângulo fecha; o combo seguro não reabre */
    Apertar(DEP_COMBO);
    Apertar(PAD_TRIANGLE);
    int fechou = !s_aberto;
    Dep_Quadro(DEP_COMBO);
    Dep_Quadro(DEP_COMBO);
    int seguro = s_aberto == 1;
    Dep_Quadro(DEP_COMBO);
    int lua = t_lua == 6; /* sala (a que foi), invencível duas vezes, cena, relato, captura */
    int ok = abriu && recusa && escolheu && foi && liga && desliga && volta && cena && relato && captura && linhas && fechou && seguro && lua;
    snprintf(msg, (size_t)max,
             "abriu %d, sem sala recusou %d, escolheu %d, foi para %s (%.1f, %.1f) %d, invencivel %d/%d, volta %d, cena %d, relato %d, captura %d, linhas %d, triangulo %d, combo seguro %d, lua %d",
             abriu, recusa, escolheu, t_destino, (double)t_chegada[0], (double)t_chegada[2], foi, liga, desliga, volta, cena, relato, captura, linhas,
             fechou, seguro, t_lua);

    memcpy(s_salas, g_salas, sizeof s_salas);
    s_n_salas = g_n;
    s_aberto = g_aberto;
    s_sel = g_sel;
    s_sala = g_sala;
    s_invencivel = g_inv;
    s_antes = g_antes;
    memcpy(s_onde, g_onde, sizeof s_onde);
    s_pos[0] = g_pos[0];
    s_pos[1] = g_pos[1];
    s_pos[2] = g_pos[2];
    s_msg = "";
    Dep_Iniciar(&g_acoes);
    return ok;
}
