/*
 * Os autotestes do núcleo 2D (os mesmos no PS1 e no PS2): mapas e sprites pequenos feitos aqui (não os do jogo), para o
 * resultado não depender do conteúdo. Cada linha sai pelo log do console com o nome do teste e OK ou FAIL:
 *   2DMAPA, 2DPLATAFORMA, 2DCIMA, 2DNAVINHA, 2DLUTA, 2DPARALAXE, 2DANIM, 2DSAVE.
 * E o robô que joga uma fase do jogo (N2_RoboFase), usado pelo autoteste de cada console no jogo de exemplo.
 */
#include "nucleo2d.h"

/* o boneco de teste: 3 quadros de 16x16, a âncora no pé; o quadro 2 tem a caixa de golpe à frente */
static const N2Ret s_ret[3] = { { 0, 0, 16, 16 }, { 16, 0, 16, 16 }, { 32, 0, 16, 16 } };
static const short s_anc[6] = { 8, 16, 8, 16, 8, 16 };
static const unsigned short s_cini[4] = { 0, 1, 2, 4 };
static const N2Caixa s_cx[4] = {
    { N2C_CORPO, -6, -16, 12, 16 },
    { N2C_CORPO, -6, -16, 12, 16 },
    { N2C_CORPO, -6, -16, 12, 16 },
    { N2C_GOLPE, 6, -12, 20, 6 },
};
static const N2Anim s_anims[2] = { { "parado", 0, 1, 8, 1 }, { "ataque", 1, 2, 10, 0 } };
static const N2Sprite s_spr[1] = { { "boneco", 0, 3, s_ret, s_anc, s_cini, s_cx, 2, s_anims } };

/* o mapa da plataforma: 12x8, o chão na linha 7, uma parede na coluna 9 (linhas 5 e 6) */
#define PW 12
#define PH 8
static unsigned char s_plat[PW * PH];
static const N2Camada s_plat_cam[1] = { { 100, 1, s_plat } };
static const N2ObjDef s_plat_obj[1] = { { N2O_JOGADOR, 0, 0, 0, 32, 64 } };

/* a visão de cima: 10x10, o teto na linha 2 */
#define CW 10
#define CH 10
static unsigned char s_cima[CW * CH];
static const N2Camada s_cima_cam[1] = { { 100, 1, s_cima } };
static const N2ObjDef s_cima_obj[2] = { { N2O_JOGADOR, 0, 0, 0, 80, 120 }, { N2O_INIMIGO, 0, 0, 1, 100, 120 } };

/* a navinha: 200x14 sem blocos sólidos, 4 geradores */
#define NW 200
#define NH 14
static unsigned char s_nav[NW * NH];
static const N2Camada s_nav_cam[1] = { { 100, 0, s_nav } };
static const N2ObjDef s_nav_obj[5] = {
    { N2O_JOGADOR, 0, 0, 0, 40, 112 },
    { N2O_INIMIGO, 0, 2, 60, 330, 40 }, { N2O_INIMIGO, 0, 2, 60, 340, 90 },
    { N2O_INIMIGO, 0, 2, 60, 350, 140 }, { N2O_INIMIGO, 0, 2, 60, 360, 190 },
};

/* a luta: 30x14, o chão na linha 13 */
#define LW 30
#define LH 14
static unsigned char s_luta[LW * LH];
static const N2Camada s_luta_cam[1] = { { 100, 1, s_luta } };
static N2ObjDef s_luta_obj[2] = { { N2O_JOGADOR, 0, 0, 0, 100, 208 }, { N2O_RIVAL, 0, 0, 0, 125, 208 } };

static const N2Fase s_fases[4] = {
    { "plat", N2_PLATAFORMA, 16, PW, PH, 0, 4, 1, s_plat_cam, 0, 1, s_plat_obj, 0, 0, 0, -1 },
    { "cima", N2_CIMA, 16, CW, CH, 0, 4, 1, s_cima_cam, 0, 2, s_cima_obj, 0, 0, 0, -1 },
    { "nav", N2_NAVINHA, 16, NW, NH, 0, 4, 1, s_nav_cam, 16, 5, s_nav_obj, 0, 0, 0, -1 },
    { "luta", N2_LUTA, 16, LW, LH, 0, 4, 1, s_luta_cam, 0, 2, s_luta_obj, 0, 0, 0, -1 },
};
static const N2Jogo s_jogo = { "TESTE", 4, s_fases, 1, s_spr };

static N2Mundo s_m; /* grande (os objetos): fora da pilha */

static void Montar(void)
{
    int x, y;
    for (y = 0; y < PH; y++)
        for (x = 0; x < PW; x++) s_plat[y * PW + x] = (unsigned char)(y == 7 || (x == 9 && y >= 5));
    for (y = 0; y < CH; y++)
        for (x = 0; x < CW; x++) s_cima[y * CW + x] = (unsigned char)(y == 2);
    for (y = 0; y < LH; y++)
        for (x = 0; x < LW; x++) s_luta[y * LW + x] = (unsigned char)(y == 13);
}

static void Novo(int fase)
{
    N2_Iniciar(&s_m, &s_jogo, 320, 240);
    s_m.sem_save = 1;
    s_m.sem_ia = 1;
    N2_Fase(&s_m, fase);
}

static N2Obj *Jog(void)
{
    int i;
    for (i = 0; i < s_m.nobj; i++)
        if (s_m.obj[i].tipo == N2O_JOGADOR) return &s_m.obj[i];
    return 0;
}

static N2Obj *Tipo(int t)
{
    int i;
    for (i = 0; i < s_m.nobj; i++)
        if (s_m.obj[i].tipo == t) return &s_m.obj[i];
    return 0;
}

static int Linha(N2Log log, const char *nome, int ok, const char *fmt, const int *a, int n)
{
    char t[120], d[96];
    int k = 0;
    const char *p = "PS2D:";
    (void)p;
    t[0] = 0;
    while (*nome && k < 30) t[k++] = *nome++;
    t[k++] = ' ';
    t[k] = 0;
    {
        const char *r = ok ? "OK " : "FAIL ";
        while (*r) t[k++] = *r++;
        t[k] = 0;
    }
    N2_Fmt(d, sizeof(d), fmt, a, n);
    {
        int i = 0;
        while (d[i] && k < (int)sizeof(t) - 1) t[k++] = d[i++];
        t[k] = 0;
    }
    log(t);
    return ok ? 0 : 1;
}

static int TesteMapa(N2Log log)
{
    const N2Fase *f = &s_fases[0];
    int ok = N2_Solido(f, 0, 7) && N2_Solido(f, 9, 5) && !N2_Solido(f, 9, 4) && !N2_Solido(f, 3, 3) &&
             N2_Solido(f, -1, 3) && N2_Solido(f, PW, 3) && !N2_Solido(f, 3, -1) && !N2_Solido(f, 3, PH) &&
             N2_BlocoEm(f, 0, 9, 6) == 1 && N2_BlocoEm(f, 0, 99, 0) == 0;
    return Linha(log, "2DMAPA", ok, "chao, parede, beiras e buraco", 0, 0);
}

static int TestePlataforma(N2Log log)
{
    N2Obj *j, *e;
    int q, y_chao, x_parede, y_min, a[6], ok, pisao;
    Novo(0);
    for (q = 0; q < 60; q++) N2_Quadro(&s_m, 0);
    j = Jog();
    y_chao = j->y >> N2_FX;
    ok = j->chao && y_chao == 112;
    for (q = 0; q < 200; q++) N2_Quadro(&s_m, N2B_DIR);
    x_parede = j->x >> N2_FX;
    ok = ok && x_parede == 9 * 16 - 6 && j->parede;
    /* o pulo: segura A 40 quadros; a altura vem de PULO e GRAVIDADE (100² / (2·6) / 16 ≈ 52 px) */
    y_min = y_chao;
    for (q = 0; q < 40; q++)
    {
        N2_Quadro(&s_m, N2B_A);
        if ((j->y >> N2_FX) < y_min) y_min = j->y >> N2_FX;
    }
    for (q = 0; q < 60; q++) N2_Quadro(&s_m, 0);
    ok = ok && y_chao - y_min >= 40 && y_chao - y_min <= 60 && j->chao;
    /* pisar no inimigo: ele some, 100 pontos, nenhuma vida perdida */
    Novo(0);
    e = &s_m.obj[N2_Novo(&s_m, N2O_INIMIGO, 0, 64, 112)];
    j = Jog();
    j->x = 64 << N2_FX;
    j->y = 90 << N2_FX; /* logo acima da cabeça dele (o inimigo anda: de mais alto ele sai de baixo) */
    for (q = 0; q < 60 && e->tipo == N2O_INIMIGO; q++) N2_Quadro(&s_m, 0);
    pisao = e->tipo != N2O_INIMIGO && s_m.pontos == 100 && s_m.vidas == 3;
    /* o inimigo anda até a parede e vira */
    Novo(0);
    e = &s_m.obj[N2_Novo(&s_m, N2O_INIMIGO, 0, 120, 112)];
    for (q = 0; q < 120 && !e->espelho; q++) N2_Quadro(&s_m, 0);
    ok = ok && pisao && e->espelho;
    a[0] = y_chao; a[1] = x_parede; a[2] = y_chao - y_min; a[3] = pisao; a[4] = e->espelho; a[5] = q;
    return Linha(log, "2DPLATAFORMA", ok, "chao %d parede %d pulo %d px pisao %d virou %d (%d q)", a, 6);
}

static int TesteCima(N2Log log)
{
    N2Obj *j, *e;
    int q, a[4], ok, teto;
    Novo(1);
    j = Jog();
    e = Tipo(N2O_INIMIGO);
    e->x = 400 << N2_FX; /* longe: não persegue */
    e->y = 150 << N2_FX;
    for (q = 0; q < 120; q++) N2_Quadro(&s_m, N2B_CIMA);
    teto = j->y >> N2_FX;
    ok = teto == 3 * 16 + 16;
    /* o ataque padrão (o boneco sem caixa de golpe neste teste? tem: o quadro 2) acerta quem está na frente */
    Novo(1);
    j = Jog();
    e = Tipo(N2O_INIMIGO);
    N2_Quadro(&s_m, N2B_DIR);  /* olha para a direita */
    e->x = j->x + (18 << N2_FX);
    e->y = j->y;
    N2_Quadro(&s_m, 0);
    for (q = 0; q < 20; q++) N2_Quadro(&s_m, q == 0 ? N2B_A : 0);
    ok = ok && Tipo(N2O_INIMIGO) == 0 && s_m.pontos == 100;
    a[0] = teto; a[1] = s_m.pontos; a[2] = s_m.vidas;
    return Linha(log, "2DCIMA", ok, "teto %d ataque %d pontos vidas %d", a, 3);
}

static int TesteNavinha(N2Log log)
{
    int q, a[5], ok, pico, cam, pontos;
    Novo(2);
    Jog()->invul = 30000; /* os tiros dos inimigos não acabam com o teste */
    for (q = 0; q < 300; q++) N2_Quadro(&s_m, 0);
    pico = s_m.vivos_max;
    cam = s_m.cam_x >> N2_FX;
    ok = pico >= 60 && pico <= N2_OBJ_MAX && cam == 300;
    /* os tiros derrubam os inimigos que os geradores soltam */
    Novo(2);
    Jog()->invul = 30000;
    for (q = 0; q < 300; q++) N2_Quadro(&s_m, N2B_A | ((q / 30) & 1 ? N2B_CIMA : N2B_BAIXO));
    pontos = s_m.pontos;
    ok = ok && pontos > 0;
    a[0] = pico; a[1] = N2_OBJ_MAX; a[2] = cam; a[3] = pontos; a[4] = s_m.vivos_max;
    return Linha(log, "2DNAVINHA", ok, "pico %d objetos (max %d) rolou %d px tiros %d pontos (pico %d)", a, 5);
}

/* a luta: o rival a "d" pixels do jogador; aperta A e vê em que quadro de jogo a vida dele cai */
static int Golpe(int d, int *quando)
{
    N2Obj *j, *r;
    int q, vida0;
    s_luta_obj[1].x = (short)(100 + d);
    Novo(3);
    for (q = 0; q < 30; q++) N2_Quadro(&s_m, 0); /* assenta no chão */
    j = Jog();
    r = Tipo(N2O_RIVAL);
    vida0 = r->vida;
    *quando = -1;
    for (q = 0; q < 40; q++)
    {
        N2_Quadro(&s_m, q == 0 ? N2B_A : 0);
        if (*quando < 0 && r->vida != vida0) *quando = q;
    }
    (void)j;
    s_luta_obj[1].x = 125;
    return vida0 - r->vida;
}

static int TesteLuta(N2Log log)
{
    int perto, longe, atras, q_perto, q_longe, q_atras, a[6], ok;
    perto = Golpe(25, &q_perto);  /* a caixa de golpe vai de 6 a 26 px; o corpo do rival, de -6 a 6 */
    longe = Golpe(40, &q_longe);
    atras = Golpe(-25, &q_atras); /* do outro lado: o lutador vira e o golpe vai espelhado */
    /* o golpe só existe no quadro 2 do sprite (o 2º da animação "ataque", 10 fps = 6 quadros de jogo cada): acerta a
       partir do quadro de jogo 6, uma vez só (8 de dano) */
    ok = perto == 8 && q_perto >= 6 && q_perto < 12 && longe == 0 && atras == 8 && q_atras >= 6;
    a[0] = perto; a[1] = q_perto; a[2] = longe; a[3] = atras; a[4] = q_atras; a[5] = 8;
    return Linha(log, "2DLUTA", ok, "perto %d no quadro %d, longe %d, do outro lado %d no quadro %d (esperado %d)", a, 6);
}

static int TesteParalaxe(N2Log log)
{
    int a[3];
    a[0] = N2_CamCamada(1000, 50);
    a[1] = N2_CamCamada(1000, 100);
    a[2] = N2_CamCamada(1000, 0);
    return Linha(log, "2DPARALAXE", a[0] == 500 && a[1] == 1000 && a[2] == 0, "metade %d inteira %d parada %d", a, 3);
}

static int TesteAnim(N2Log log)
{
    N2Obj o;
    int q, troca = -1, fim, ok;
    const N2Sprite *s = &s_spr[0];
    N2_Iniciar(&s_m, &s_jogo, 320, 240);
    s_m.sem_save = 1;
    N2_Fase(&s_m, 0);
    o = *Jog();
    N2_Animar(&o, s, 1); /* ataque: 2 quadros a 10 fps, sem repetir */
    for (q = 1; q <= 30; q++)
    {
        /* o mesmo passo que o N2_Quadro dá */
        if (++o.tq >= 60 / 10)
        {
            o.tq = 0;
            if (o.quadro + 1 < 2) o.quadro++;
        }
        if (troca < 0 && o.quadro == 1) troca = q;
    }
    fim = o.quadro;
    ok = troca == 6 && fim == 1 && N2_Anim(s, "ataque") == 1 && N2_Anim(s, "voar") == -1 && s_m.am[0][N2A_ATAQUE] == 1 &&
         s_m.am[0][N2A_ANDAR] == -1;
    {
        int a[2];
        a[0] = troca;
        a[1] = fim;
        return Linha(log, "2DANIM", ok, "troca no quadro %d, para no %d", a, 2);
    }
}

static int TesteSave(N2Log log)
{
    unsigned char d[N2_SAVE_BYTES];
    N2Mundo *m = &s_m;
    int ok, a[2];
    N2_Iniciar(m, &s_jogo, 320, 240);
    m->recorde = 123456;
    m->feitas = 5;
    m->fase_liberada = 2;
    N2_SaveMontar(m, d);
    m->recorde = m->feitas = m->fase_liberada = 0;
    ok = N2_SaveLer(m, d) && m->recorde == 123456 && m->feitas == 5 && m->fase_liberada == 2;
    d[9] ^= 1;
    ok = ok && !N2_SaveLer(m, d);
    a[0] = 123456;
    a[1] = N2_SAVE_BYTES;
    return Linha(log, "2DSAVE", ok, "recorde %d em %d bytes; estragado recusado", a, 2);
}

int N2_AutoTeste(N2Log log)
{
    int f = 0;
    Montar();
    f += TesteMapa(log);
    f += TestePlataforma(log);
    f += TesteCima(log);
    f += TesteNavinha(log);
    f += TesteLuta(log);
    f += TesteParalaxe(log);
    f += TesteAnim(log);
    f += TesteSave(log);
    return f;
}

/* ---------- o robô ---------- */

int N2_RoboFase(N2Mundo *m, const N2Jogo *jogo, int n, int q, char *resumo, int tam)
{
    int i, x0 = 0, preso = 0, ultimo_x = 0, pulo = 0, eixo = 0, a[7], andou;
    N2Obj *j;
    N2_Iniciar(m, jogo, m->tela_w ? m->tela_w : 320, m->tela_h ? m->tela_h : 240);
    m->sem_save = 1;
    N2_Fase(m, n);
    for (i = 0; i < m->nobj; i++)
        if (m->obj[i].tipo == N2O_JOGADOR) x0 = m->obj[i].x >> N2_FX;
    for (i = 0; i < q && m->estado == N2E_JOGO; i++)
    {
        unsigned int b = 0;
        int k;
        j = 0;
        for (k = 0; k < m->nobj; k++)
            if (m->obj[k].tipo == N2O_JOGADOR) j = &m->obj[k];
        if (!j) break;
        switch (m->fase->genero)
        {
        case N2_PLATAFORMA:
            b = N2B_DIR;
            if (pulo > 0) { b |= N2B_A; pulo--; }
            else if (j->chao && (j->parede || preso > 4 || (i % 50) == 0)) pulo = 18;
            break;
        case N2_CIMA:
        {
            N2Obj *alvo = 0;
            for (k = 0; k < m->nobj; k++)
                if (m->obj[k].tipo == N2O_SAIDA || (!alvo && m->obj[k].tipo == N2O_ITEM)) alvo = &m->obj[k];
            if (alvo)
            {
                int dx = (alvo->x - j->x) >> N2_FX, dy = (alvo->y - j->y) >> N2_FX;
                if (preso > 20) { eixo ^= 1; preso = 0; }
                if (eixo == 0 && dx) b = dx > 0 ? N2B_DIR : N2B_ESQ;
                else if (dy) b = dy > 0 ? N2B_BAIXO : N2B_CIMA;
                else b = dx > 0 ? N2B_DIR : N2B_ESQ;
            }
            if (i % 30 == 0) b |= N2B_A;
            break;
        }
        case N2_NAVINHA:
            b = N2B_A | (((i / 40) & 1) ? N2B_CIMA : N2B_BAIXO);
            break;
        default:
        {
            N2Obj *r = 0;
            for (k = 0; k < m->nobj; k++)
                if (m->obj[k].tipo == N2O_RIVAL) r = &m->obj[k];
            if (r && (r->x - j->x > (26 << N2_FX))) b = N2B_DIR;
            else if (r && (j->x - r->x > (26 << N2_FX))) b = N2B_ESQ;
            else b = (i % 20 == 0) ? N2B_A : (i % 20 == 10) ? N2B_B : 0;
            break;
        }
        }
        N2_Quadro(m, b);
        if ((j->x >> N2_FX) == ultimo_x) preso++;
        else preso = 0;
        ultimo_x = j->x >> N2_FX;
    }
    j = 0;
    for (i = 0; i < m->nobj; i++)
        if (m->obj[i].tipo == N2O_JOGADOR) j = &m->obj[i];
    a[0] = j ? (j->x >> N2_FX) - x0 : 0;
    a[1] = m->pontos;
    a[2] = m->vidas;
    a[3] = m->estado;
    a[4] = m->vivos_max;
    a[5] = m->cam_x >> N2_FX;
    a[6] = m->vitorias[0] * 10 + m->vitorias[1];
    N2_Fmt(resumo, tam, "andou %d px, pontos %d, vidas %d, estado %d, pico %d objetos, camera %d, rounds %d", a, 7);
    switch (m->fase->genero)
    {
    case N2_NAVINHA: andou = a[5] > 0 && m->pontos > 0; break;
    case N2_LUTA:
    {
        /* a luta andou se alguém apanhou (a vida do rival ou a do jogador caiu) ou um round acabou */
        int apanhou = 0;
        for (i = 0; i < m->nobj; i++)
            if ((m->obj[i].tipo == N2O_RIVAL || m->obj[i].tipo == N2O_JOGADOR) && m->obj[i].vida < 100) apanhou = 1;
        andou = apanhou || a[6] > 0 || m->estado != N2E_JOGO;
        break;
    }
    default: andou = a[0] > 64 || m->estado == N2E_VITORIA || m->pontos > 0; break;
    }
    return andou;
}
