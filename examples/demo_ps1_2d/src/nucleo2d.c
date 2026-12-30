/* O núcleo 2D (ver nucleo2d.h): a regra dos 4 gêneros, a colisão, a câmera, o menu e o save. Só inteiros. */
#include "nucleo2d.h"

/* as constantes do jogo, em 1/16 px (por quadro de 60 Hz) */
#define GRAVIDADE 6
#define QUEDA_MAX 128
#define PULO (-100)
#define PISAO (-70)
#define ANDAR 32
#define ANDAR_CIMA 24
#define NAVE 40
#define TIRO 96
#define LUTA_ANDAR 24
#define INVULNERAVEL 90
#define VIDA_LUTA 100

static const char *const s_nomes[N2A_N] = { "parado", "andar", "pular", "ataque", "chute", "dano" };

/* o seno de 0..15 (1/16 de volta) vezes 16, para o voo em onda da navinha */
static const signed char s_seno[16] = { 0, 6, 11, 15, 16, 15, 11, 6, 0, -6, -11, -15, -16, -15, -11, -6 };

static int Div(int a, int b) /* divisão arredondada para baixo (a pode ser negativo) */
{
    int q = a / b;
    if ((a % b != 0) && ((a < 0) != (b < 0))) q--;
    return q;
}

static int Abs(int v) { return v < 0 ? -v : v; }
static int Min(int a, int b) { return a < b ? a : b; }
static int Max(int a, int b) { return a > b ? a : b; }

static int Igual(const char *a, const char *b)
{
    while (*a && *a == *b) { a++; b++; }
    return *a == *b;
}

static void Zerar(void *p, int n)
{
    unsigned char *b = (unsigned char *)p;
    while (n-- > 0) *b++ = 0;
}

static unsigned int Sorte(N2Mundo *m)
{
    m->semente = m->semente * 1103515245u + 12345u;
    return (m->semente >> 16) & 0x7FFF;
}

/* ---------- texto ---------- */

int N2_Fmt(char *dst, int tam, const char *fmt, const int *args, int nargs)
{
    int n = 0, a = 0;
    if (tam <= 0) return 0;
    while (*fmt && n < tam - 1)
    {
        if (fmt[0] == '%' && fmt[1] == 'd' && a < nargs)
        {
            char tmp[12];
            int t = 0, v = args[a++];
            unsigned int u = v < 0 ? (unsigned int)(-v) : (unsigned int)v;
            do { tmp[t++] = (char)('0' + u % 10); u /= 10; } while (u && t < 11);
            if (v < 0 && n < tam - 1) dst[n++] = '-';
            while (t > 0 && n < tam - 1) dst[n++] = tmp[--t];
            fmt += 2;
        }
        else dst[n++] = *fmt++;
    }
    dst[n] = 0;
    return n;
}

static int Cat(char *dst, int tam, const char *s)
{
    int n = 0;
    while (n < tam - 1 && dst[n]) n++;
    while (n < tam - 1 && *s) dst[n++] = *s++;
    dst[n] = 0;
    return n;
}

/* ---------- mapa ---------- */

int N2_BlocoEm(const N2Fase *f, int camada, int tx, int ty)
{
    if (camada < 0 || camada >= f->ncamadas || tx < 0 || ty < 0 || tx >= f->largura || ty >= f->altura) return 0;
    return f->camadas[camada].dados[ty * f->largura + tx];
}

int N2_Solido(const N2Fase *f, int tx, int ty)
{
    int c;
    if (tx < 0 || tx >= f->largura) return 1; /* as beiras do mapa seguram */
    if (ty < 0 || ty >= f->altura) return 0;  /* acima e abaixo (o buraco) não */
    for (c = 0; c < f->ncamadas; c++)
        if (f->camadas[c].colide && f->camadas[c].dados[ty * f->largura + tx]) return 1;
    return 0;
}

int N2_CamCamada(int cam, int paralaxe)
{
    return cam * paralaxe / 100;
}

/* ---------- sprites e animação ---------- */

int N2_Anim(const N2Sprite *s, const char *nome)
{
    int i;
    for (i = 0; i < s->nanims; i++)
        if (Igual(s->anims[i].nome, nome)) return i;
    return -1;
}

static const N2Sprite *Spr(const N2Mundo *m, const N2Obj *o)
{
    return o->sprite < m->jogo->nsprites ? &m->jogo->sprites[o->sprite] : 0;
}

void N2_Animar(N2Obj *o, const N2Sprite *s, int anim)
{
    (void)s;
    if (anim < 0) anim = 0;
    if (o->anim != anim)
    {
        o->anim = (unsigned char)anim;
        o->quadro = 0;
        o->tq = 0;
    }
}

static void AnimarPadrao(const N2Mundo *m, N2Obj *o, int nome)
{
    int a = o->sprite < N2_SPR_MAX ? m->am[o->sprite][nome] : -1;
    if (a < 0) a = m->am[o->sprite < N2_SPR_MAX ? o->sprite : 0][N2A_PARADO];
    N2_Animar(o, Spr(m, o), a < 0 ? 0 : a);
}

/* o quadro do sprite que o objeto mostra agora */
static int QuadroAtual(const N2Mundo *m, const N2Obj *o)
{
    const N2Sprite *s = Spr(m, o);
    if (!s || s->quadros <= 0) return 0;
    if (s->nanims == 0 || o->anim >= s->nanims) return o->quadro % s->quadros;
    return Min(s->anims[o->anim].ini + o->quadro, s->quadros - 1);
}

/* quantos quadros de jogo dura a animação inteira */
static int DuracaoAnim(const N2Mundo *m, const N2Obj *o)
{
    const N2Sprite *s = Spr(m, o);
    int fps, n;
    if (!s) return 1;
    if (s->nanims == 0 || o->anim >= s->nanims) { fps = 8; n = s->quadros; }
    else { fps = s->anims[o->anim].fps; n = s->anims[o->anim].n; }
    if (fps <= 0) fps = 8;
    return n * Max(1, 60 / fps);
}

static void AvancarAnim(const N2Mundo *m, N2Obj *o)
{
    const N2Sprite *s = Spr(m, o);
    int fps, n, laco;
    if (!s) return;
    if (s->nanims == 0 || o->anim >= s->nanims) { fps = 8; n = s->quadros; laco = 1; }
    else { fps = s->anims[o->anim].fps; n = s->anims[o->anim].n; laco = s->anims[o->anim].laco; }
    if (fps <= 0 || n <= 1) return;
    if (++o->tq >= Max(1, 60 / fps))
    {
        o->tq = 0;
        if (o->quadro + 1 < n) o->quadro++;
        else if (laco) o->quadro = 0;
    }
}

/* as caixas do quadro atual de um tipo; sem nenhuma de corpo, a caixa do mapa */
static int CaixasDe(const N2Mundo *m, const N2Obj *o, int tipo, N2Ret *out, int max)
{
    const N2Sprite *s = Spr(m, o);
    int n = 0, q = QuadroAtual(m, o);
    if (s && s->caixa_ini && s->caixas)
    {
        int i;
        for (i = s->caixa_ini[q]; i < s->caixa_ini[q + 1] && n < max; i++)
        {
            const N2Caixa *c = &s->caixas[i];
            if (c->tipo != tipo) continue;
            out[n].x = (short)((o->x >> N2_FX) + (o->espelho ? -(c->x + c->w) : c->x));
            out[n].y = (short)((o->y >> N2_FX) + c->y);
            out[n].w = c->w;
            out[n].h = c->h;
            n++;
        }
    }
    if (n == 0 && tipo == N2C_CORPO && max > 0)
    {
        out[0].x = (short)((o->x >> N2_FX) - o->caixa_w / 2);
        out[0].y = (short)((o->y >> N2_FX) - o->caixa_h);
        out[0].w = o->caixa_w;
        out[0].h = o->caixa_h;
        n = 1;
    }
    return n;
}

static int RetSeTocam(const N2Ret *a, const N2Ret *b)
{
    return a->x < b->x + b->w && b->x < a->x + a->w && a->y < b->y + b->h && b->y < a->y + a->h;
}

int N2_CaixasSeTocam(const N2Mundo *m, const N2Obj *a, int tipo_a, const N2Obj *b, int tipo_b)
{
    N2Ret ca[8], cb[8];
    int na = CaixasDe(m, a, tipo_a, ca, 8), nb = CaixasDe(m, b, tipo_b, cb, 8), i, j;
    for (i = 0; i < na; i++)
        for (j = 0; j < nb; j++)
            if (RetSeTocam(&ca[i], &cb[j])) return 1;
    return 0;
}

/* ---------- objetos ---------- */

int N2_Novo(N2Mundo *m, int tipo, int sprite, int x, int y)
{
    int i;
    for (i = 0; i < N2_OBJ_MAX; i++)
    {
        N2Obj *o = &m->obj[i];
        const N2Sprite *s;
        if (o->tipo != N2O_NADA) continue;
        Zerar(o, sizeof(*o));
        o->tipo = (unsigned char)tipo;
        o->sprite = (unsigned char)sprite;
        o->x = x << N2_FX;
        o->y = y << N2_FX;
        o->vida = 1;
        o->anim = 0xFF;
        s = Spr(m, o);
        o->caixa_w = 8;
        o->caixa_h = 8;
        if (s && s->quadros > 0)
        {
            /* a caixa do mapa: a 1ª caixa de corpo do 1º quadro, senão o tamanho do quadro */
            int k, achou = 0;
            if (s->caixa_ini && s->caixas)
                for (k = s->caixa_ini[0]; k < s->caixa_ini[1]; k++)
                    if (s->caixas[k].tipo == N2C_CORPO)
                    {
                        o->caixa_w = s->caixas[k].w;
                        o->caixa_h = s->caixas[k].h;
                        achou = 1;
                        break;
                    }
            if (!achou)
            {
                o->caixa_w = s->ret[0].w;
                o->caixa_h = s->ret[0].h;
            }
        }
        AnimarPadrao(m, o, N2A_PARADO);
        if (i + 1 > m->nobj) m->nobj = i + 1;
        return i;
    }
    return -1;
}

int N2_Vivos(const N2Mundo *m)
{
    int i, n = 0;
    for (i = 0; i < m->nobj; i++)
        if (m->obj[i].tipo != N2O_NADA) n++;
    return n;
}

static void Apagar(N2Mundo *m, N2Obj *o)
{
    (void)m;
    o->tipo = N2O_NADA;
}

static N2Obj *Achar(N2Mundo *m, int tipo)
{
    int i;
    for (i = 0; i < m->nobj; i++)
        if (m->obj[i].tipo == tipo) return &m->obj[i];
    return 0;
}

/* anda no x com a colisão do mapa */
static void MoverX(const N2Fase *f, N2Obj *o)
{
    int nx, hw, borda, tx, y0, y1, ty;
    o->parede = 0;
    if (o->vx == 0) return;
    nx = o->x + o->vx;
    hw = o->caixa_w / 2;
    /* o último pixel ocupado na direção do movimento (as contas em 1/16 de pixel) */
    borda = o->vx > 0 ? (nx + (hw << N2_FX) - 1) >> N2_FX : (nx - (hw << N2_FX)) >> N2_FX;
    tx = Div(borda, f->bloco);
    y0 = Div((o->y - (o->caixa_h << N2_FX)) >> N2_FX, f->bloco);
    y1 = Div((o->y - 1) >> N2_FX, f->bloco);
    for (ty = y0; ty <= y1; ty++)
        if (N2_Solido(f, tx, ty))
        {
            nx = (o->vx > 0 ? tx * f->bloco - hw : (tx + 1) * f->bloco + hw) << N2_FX;
            o->vx = 0;
            o->parede = 1;
            break;
        }
    o->x = nx;
}

/* anda no y com a colisão do mapa (chao = parou em cima de um bloco) */
static void MoverY(const N2Fase *f, N2Obj *o)
{
    int ny, hw, borda, ty, x0, x1, tx;
    o->chao = 0;
    if (o->vy == 0) return;
    ny = o->y + o->vy;
    hw = o->caixa_w / 2;
    /* descendo: o pé entra no bloco quando passa da borda de cima dele; subindo: a cabeça */
    borda = o->vy > 0 ? (ny - 1) >> N2_FX : (ny - (o->caixa_h << N2_FX)) >> N2_FX;
    ty = Div(borda, f->bloco);
    x0 = Div((o->x - (hw << N2_FX)) >> N2_FX, f->bloco);
    x1 = Div((o->x + (hw << N2_FX) - 1) >> N2_FX, f->bloco);
    for (tx = x0; tx <= x1; tx++)
        if (N2_Solido(f, tx, ty) && tx >= 0 && tx < f->largura)
        {
            if (o->vy > 0)
            {
                ny = (ty * f->bloco) << N2_FX;
                o->chao = 1;
            }
            else ny = ((ty + 1) * f->bloco + o->caixa_h) << N2_FX;
            o->vy = 0;
            break;
        }
    o->y = ny;
}

/* o que tem embaixo do pé, um pouco à frente (para o inimigo virar na beira) */
static int ChaoAFrente(const N2Fase *f, const N2Obj *o, int lado)
{
    int px = (o->x >> N2_FX) + lado * (o->caixa_w / 2 + 1);
    int py = (o->y >> N2_FX) + 1;
    return N2_Solido(f, Div(px, f->bloco), Div(py, f->bloco));
}

/* ---------- save ---------- */

void N2_SaveMontar(const N2Mundo *m, unsigned char *d)
{
    int i, soma = 0;
    Zerar(d, N2_SAVE_BYTES);
    d[0] = 'N'; d[1] = '2'; d[2] = 'S'; d[3] = 1;
    d[4] = (unsigned char)m->feitas;
    d[5] = (unsigned char)m->fase_liberada;
    d[8] = (unsigned char)m->recorde;
    d[9] = (unsigned char)(m->recorde >> 8);
    d[10] = (unsigned char)(m->recorde >> 16);
    d[11] = (unsigned char)(m->recorde >> 24);
    for (i = 0; i < N2_SAVE_BYTES - 1; i++) soma += d[i];
    d[N2_SAVE_BYTES - 1] = (unsigned char)(soma ^ 0x5A);
}

int N2_SaveLer(N2Mundo *m, const unsigned char *d)
{
    int i, soma = 0;
    if (d[0] != 'N' || d[1] != '2' || d[2] != 'S' || d[3] != 1) return 0;
    for (i = 0; i < N2_SAVE_BYTES - 1; i++) soma += d[i];
    if (d[N2_SAVE_BYTES - 1] != (unsigned char)(soma ^ 0x5A)) return 0;
    m->feitas = d[4];
    m->fase_liberada = d[5];
    m->recorde = d[8] | (d[9] << 8) | (d[10] << 16) | ((int)d[11] << 24);
    return 1;
}

static void Gravar(N2Mundo *m)
{
    unsigned char d[N2_SAVE_BYTES];
    if (m->sem_save) return;
    N2_SaveMontar(m, d);
    C2_Salvar(d, N2_SAVE_BYTES);
}

/* ---------- começo e fases ---------- */

void N2_Iniciar(N2Mundo *m, const N2Jogo *jogo, int tela_w, int tela_h)
{
    int s, a;
    unsigned char d[N2_SAVE_BYTES];
    Zerar(m, sizeof(*m));
    m->jogo = jogo;
    m->tela_w = tela_w;
    m->tela_h = tela_h;
    m->semente = 12345;
    m->estado = N2E_TITULO;
    for (s = 0; s < N2_SPR_MAX; s++)
        for (a = 0; a < N2A_N; a++)
            m->am[s][a] = (signed char)(s < jogo->nsprites ? N2_Anim(&jogo->sprites[s], s_nomes[a]) : -1);
    if (C2_Carregar(d, N2_SAVE_BYTES)) N2_SaveLer(m, d);
}

void N2_Fase(N2Mundo *m, int n)
{
    const N2Fase *f;
    int i;
    if (n < 0 || n >= m->jogo->nfases) return;
    f = &m->jogo->fases[n];
    m->fase = f;
    m->nfase = n;
    Zerar(m->obj, sizeof(m->obj));
    m->nobj = 0;
    m->cam_x = m->cam_y = 0;
    m->pontos = 0;
    m->vidas = 3;
    m->vivos_max = 0;
    m->def_spawn = 0;
    m->quadro = 0;
    m->tiro_espera = 0;
    m->round_espera = 0;
    m->vitorias[0] = m->vitorias[1] = 0;
    m->estado = N2E_JOGO;
    for (i = 0; i < f->nobjs; i++)
    {
        const N2ObjDef *d = &f->objs[i];
        int k;
        /* na navinha os inimigos aparecem quando a tela chega neles */
        if (f->genero == N2_NAVINHA && d->tipo == N2O_INIMIGO) continue;
        k = N2_Novo(m, d->tipo, d->sprite, d->x, d->y);
        if (k < 0) continue;
        m->obj[k].comport = d->comport;
        if (d->tipo == N2O_INIMIGO) m->obj[k].vida = (short)(d->extra ? d->extra : 1);
        if (d->tipo == N2O_JOGADOR || d->tipo == N2O_RIVAL) m->obj[k].vida = f->genero == N2_LUTA ? VIDA_LUTA : 1;
        if (d->tipo == N2O_RIVAL) m->obj[k].espelho = 1;
    }
}

/* ---------- câmera ---------- */

static void Camera(N2Mundo *m)
{
    const N2Fase *f = m->fase;
    int mw = f->largura * f->bloco, mh = f->altura * f->bloco;
    N2Obj *j = Achar(m, N2O_JOGADOR);
    int cx = m->cam_x >> N2_FX, cy = m->cam_y >> N2_FX;
    if (f->genero == N2_NAVINHA)
    {
        m->cam_x += f->rolagem;
        cx = m->cam_x >> N2_FX;
        cy = 0;
    }
    else if (f->genero == N2_LUTA)
    {
        N2Obj *r = Achar(m, N2O_RIVAL);
        if (j && r) cx = (((j->x + r->x) / 2) >> N2_FX) - m->tela_w / 2;
        cy = mh - m->tela_h;
    }
    else if (j)
    {
        int px = j->x >> N2_FX, py = (j->y >> N2_FX) - j->caixa_h / 2;
        /* a zona morta: a câmera só anda quando o jogador sai do meio */
        if (px - cx > m->tela_w * 5 / 8) cx = px - m->tela_w * 5 / 8;
        if (px - cx < m->tela_w * 3 / 8) cx = px - m->tela_w * 3 / 8;
        if (py - cy > m->tela_h * 2 / 3) cy = py - m->tela_h * 2 / 3;
        if (py - cy < m->tela_h / 3) cy = py - m->tela_h / 3;
    }
    cx = Max(0, Min(cx, mw - m->tela_w));
    cy = Max(0, Min(cy, mh - m->tela_h));
    if (mw < m->tela_w) cx = 0;
    if (mh < m->tela_h) cy = 0;
    if (f->genero != N2_NAVINHA || cx != (m->cam_x >> N2_FX)) m->cam_x = cx << N2_FX;
    m->cam_y = cy << N2_FX;
}

/* ---------- as regras de cada gênero ---------- */

static int Apertou(const N2Mundo *m, unsigned int b) { return (m->botoes & b) && !(m->antes & b); }

static void Dano(N2Mundo *m, N2Obj *j, int de_x)
{
    if (j->invul > 0) return;
    C2_Som(N2S_DANO);
    j->invul = INVULNERAVEL;
    j->vx = (j->x < de_x ? -48 : 48);
    j->vy = m->fase->genero == N2_PLATAFORMA ? -50 : 0;
    if (--m->vidas <= 0) m->estado = N2E_FIM;
}

static void Vitoria(N2Mundo *m)
{
    m->estado = N2E_VITORIA;
    m->feitas |= 1 << m->nfase;
    if (m->nfase + 1 > m->fase_liberada) m->fase_liberada = Min(m->nfase + 1, m->jogo->nfases - 1);
    if (m->pontos > m->recorde) m->recorde = m->pontos;
    C2_Som(N2S_VITORIA);
    Gravar(m);
}

static void Efeito(N2Mundo *m, const N2Obj *o)
{
    int k = N2_Novo(m, N2O_EFEITO, o->sprite, o->x >> N2_FX, o->y >> N2_FX);
    if (k >= 0)
    {
        m->obj[k].timer = 20;
        AnimarPadrao(m, &m->obj[k], N2A_DANO);
    }
}

/* os itens e a saída (plataforma e visão de cima) */
static void Tocar(N2Mundo *m, N2Obj *j)
{
    int i;
    for (i = 0; i < m->nobj; i++)
    {
        N2Obj *o = &m->obj[i];
        if (o == j || (o->tipo != N2O_ITEM && o->tipo != N2O_SAIDA)) continue;
        if (!N2_CaixasSeTocam(m, j, N2C_CORPO, o, N2C_CORPO)) continue;
        if (o->tipo == N2O_ITEM)
        {
            m->pontos += 50;
            C2_Som(N2S_ITEM);
            Apagar(m, o);
        }
        else Vitoria(m);
    }
}

static void Plataforma(N2Mundo *m)
{
    const N2Fase *f = m->fase;
    N2Obj *j = Achar(m, N2O_JOGADOR);
    int i;
    if (j)
    {
        int alvo = 0;
        if (m->botoes & N2B_ESQ) { alvo = -ANDAR; j->espelho = 1; }
        if (m->botoes & N2B_DIR) { alvo = ANDAR; j->espelho = 0; }
        if (j->invul <= INVULNERAVEL - 20) j->vx = alvo; /* logo depois do dano o empurrão manda */
        if (j->chao && Apertou(m, N2B_A)) { j->vy = PULO; C2_Som(N2S_PULO); }
        if (!(m->botoes & N2B_A) && j->vy < -30) j->vy = -30; /* soltar o botão corta o pulo */
        j->vy = Min(j->vy + GRAVIDADE, QUEDA_MAX);
        MoverX(f, j);
        MoverY(f, j);
        AnimarPadrao(m, j, !j->chao ? N2A_PULAR : j->vx ? N2A_ANDAR : N2A_PARADO);
        if ((j->y >> N2_FX) > f->altura * f->bloco + 32)
        {
            /* caiu no buraco: perde uma vida e volta do começo */
            if (--m->vidas <= 0) m->estado = N2E_FIM;
            else
            {
                for (i = 0; i < f->nobjs; i++)
                    if (f->objs[i].tipo == N2O_JOGADOR) { j->x = f->objs[i].x << N2_FX; j->y = f->objs[i].y << N2_FX; }
                j->vx = j->vy = 0;
                j->invul = INVULNERAVEL;
            }
        }
        Tocar(m, j);
    }
    for (i = 0; i < m->nobj; i++)
    {
        N2Obj *o = &m->obj[i];
        if (o->tipo != N2O_INIMIGO) continue;
        /* anda e vira na parede e na beira */
        if (o->vx == 0) o->vx = o->espelho ? -12 : 12;
        o->vy = Min(o->vy + GRAVIDADE, QUEDA_MAX);
        MoverX(f, o);
        MoverY(f, o);
        if (o->parede || (o->chao && !ChaoAFrente(f, o, o->espelho ? -1 : 1)))
        {
            o->espelho ^= 1;
            o->vx = o->espelho ? -12 : 12;
        }
        AnimarPadrao(m, o, N2A_ANDAR);
        if (j && j->invul == 0 && N2_CaixasSeTocam(m, j, N2C_CORPO, o, N2C_CORPO))
        {
            /* pisou: o pé do jogador perto do alto do inimigo e caindo */
            if (j->vy > 0 && (j->y >> N2_FX) <= (o->y >> N2_FX) - o->caixa_h + 8)
            {
                j->vy = PISAO;
                m->pontos += 100;
                C2_Som(N2S_GOLPE);
                Efeito(m, o);
                Apagar(m, o);
            }
            else Dano(m, j, o->x);
        }
    }
}

/* a caixa do ataque padrão (sem caixas de golpe no sprite): na frente, do tamanho do corpo */
static int AtaqueAcerta(N2Mundo *m, N2Obj *j, N2Obj *o)
{
    N2Ret a, b;
    const N2Sprite *s = Spr(m, j);
    if (s && s->caixa_ini && s->caixas)
    {
        int q = QuadroAtual(m, j), k;
        for (k = s->caixa_ini[q]; k < s->caixa_ini[q + 1]; k++)
            if (s->caixas[k].tipo == N2C_GOLPE) return N2_CaixasSeTocam(m, j, N2C_GOLPE, o, N2C_CORPO);
        /* o sprite tem caixas, mas não neste quadro: este quadro não acerta (luta). Na visão de cima, sem nenhuma caixa de
           golpe em todo o sprite, vale a padrão abaixo. */
        for (k = 0; k < s->caixa_ini[s->quadros]; k++)
            if (s->caixas[k].tipo == N2C_GOLPE) return 0;
    }
    a.w = (short)j->caixa_w;
    a.h = (short)j->caixa_h;
    a.x = (short)((j->x >> N2_FX) - j->caixa_w / 2);
    a.y = (short)((j->y >> N2_FX) - j->caixa_h);
    switch (j->dir)
    {
    case 0: a.x = (short)(a.x + j->caixa_w); break;
    case 1: a.x = (short)(a.x - j->caixa_w); break;
    case 2: a.y = (short)(a.y - j->caixa_h); break;
    default: a.y = (short)(a.y + j->caixa_h); break;
    }
    CaixasDe(m, o, N2C_CORPO, &b, 1);
    return RetSeTocam(&a, &b);
}

static void Cima(N2Mundo *m)
{
    const N2Fase *f = m->fase;
    N2Obj *j = Achar(m, N2O_JOGADOR);
    int i;
    if (j)
    {
        j->vx = j->vy = 0;
        if (j->ataque == 0)
        {
            if (m->botoes & N2B_ESQ) { j->vx = -ANDAR_CIMA; j->dir = 1; j->espelho = 1; }
            if (m->botoes & N2B_DIR) { j->vx = ANDAR_CIMA; j->dir = 0; j->espelho = 0; }
            if (m->botoes & N2B_CIMA) { j->vy = -ANDAR_CIMA; j->dir = 2; }
            if (m->botoes & N2B_BAIXO) { j->vy = ANDAR_CIMA; j->dir = 3; }
            if (Apertou(m, N2B_A))
            {
                j->ataque = 16;
                j->golpe++;
                C2_Som(N2S_GOLPE);
            }
        }
        if (j->invul > INVULNERAVEL - 12) { j->vx = 0; j->vy = 0; }
        MoverX(f, j);
        MoverY(f, j);
        if (j->ataque) { j->ataque--; AnimarPadrao(m, j, N2A_ATAQUE); }
        else AnimarPadrao(m, j, (j->vx || j->vy) ? N2A_ANDAR : N2A_PARADO);
        Tocar(m, j);
    }
    for (i = 0; i < m->nobj; i++)
    {
        N2Obj *o = &m->obj[i];
        int dx, dy;
        if (o->tipo != N2O_INIMIGO) continue;
        o->vx = o->vy = 0;
        if (j)
        {
            dx = (j->x - o->x) >> N2_FX;
            dy = (j->y - o->y) >> N2_FX;
            if (Abs(dx) + Abs(dy) < 120)
            {
                /* persegue (devagar) */
                if (Abs(dx) > 2) o->vx = dx > 0 ? 12 : -12;
                if (Abs(dy) > 2) o->vy = dy > 0 ? 12 : -12;
            }
            else if ((m->quadro + i * 17) % 120 < 60) o->vx = (i & 1) ? 10 : -10; /* passeia */
            else o->vy = (i & 2) ? 10 : -10;
        }
        if (o->vx) o->espelho = o->vx < 0;
        MoverX(f, o);
        MoverY(f, o);
        if (o->invul > 0) o->invul--;
        AnimarPadrao(m, o, (o->vx || o->vy) ? N2A_ANDAR : N2A_PARADO);
        if (!j) continue;
        if (j->ataque && o->invul == 0 && AtaqueAcerta(m, j, o))
        {
            o->invul = 20;
            o->x += (j->dir == 0 ? 16 : j->dir == 1 ? -16 : 0) << N2_FX;
            if (--o->vida <= 0)
            {
                m->pontos += 100;
                Efeito(m, o);
                Apagar(m, o);
                continue;
            }
        }
        if (N2_CaixasSeTocam(m, j, N2C_CORPO, o, N2C_CORPO)) Dano(m, j, o->x);
    }
}

static void Navinha(N2Mundo *m)
{
    const N2Fase *f = m->fase;
    N2Obj *j = Achar(m, N2O_JOGADOR);
    int i, cx = m->cam_x >> N2_FX, fim = f->largura * f->bloco - m->tela_w;
    /* os inimigos do mapa aparecem quando a tela chega neles (os objetos do mapa vêm em ordem de x) */
    while (m->def_spawn < f->nobjs)
    {
        const N2ObjDef *d = &f->objs[m->def_spawn];
        if (d->tipo != N2O_INIMIGO) { m->def_spawn++; continue; }
        if (d->x > cx + m->tela_w + 16) break;
        {
            int k = N2_Novo(m, N2O_INIMIGO, d->sprite, d->x, d->y);
            if (k >= 0)
            {
                m->obj[k].comport = d->comport;
                m->obj[k].vida = (short)(d->extra ? d->extra : 1);
                m->obj[k].timer = (short)(m->def_spawn * 7);
                m->obj[k].espelho = 1;
            }
        }
        m->def_spawn++;
    }
    if (j)
    {
        int jx, jy;
        j->vx = f->rolagem;
        j->vy = 0;
        if (m->botoes & N2B_ESQ) j->vx -= NAVE;
        if (m->botoes & N2B_DIR) j->vx += NAVE;
        if (m->botoes & N2B_CIMA) j->vy = -NAVE;
        if (m->botoes & N2B_BAIXO) j->vy = NAVE;
        j->x += j->vx;
        j->y += j->vy;
        jx = Max(cx + j->caixa_w / 2 + 2, Min(j->x >> N2_FX, cx + m->tela_w - j->caixa_w / 2 - 2));
        jy = Max(j->caixa_h + 2, Min(j->y >> N2_FX, m->tela_h - 2));
        j->x = jx << N2_FX;
        j->y = jy << N2_FX;
        if (m->tiro_espera > 0) m->tiro_espera--;
        if ((m->botoes & N2B_A) && m->tiro_espera == 0)
        {
            int k = N2_Novo(m, N2O_TIRO, j->sprite, jx + j->caixa_w / 2, jy - j->caixa_h / 2 + 2);
            if (k >= 0)
            {
                m->obj[k].vx = TIRO;
                m->obj[k].caixa_w = 8;
                m->obj[k].caixa_h = 4;
                AnimarPadrao(m, &m->obj[k], N2A_ATAQUE);
            }
            m->tiro_espera = 6;
            C2_Som(N2S_TIRO);
        }
        AnimarPadrao(m, j, N2A_PARADO);
    }
    for (i = 0; i < m->nobj; i++)
    {
        N2Obj *o = &m->obj[i];
        int ox;
        if (o->tipo == N2O_NADA || o->tipo == N2O_JOGADOR) continue;
        ox = o->x >> N2_FX;
        if (o->tipo == N2O_TIRO || o->tipo == N2O_TIRO_INIMIGO)
        {
            o->x += o->vx;
            o->y += o->vy;
            ox = o->x >> N2_FX;
            if (ox > cx + m->tela_w + 16 || ox < cx - 16 || (o->y >> N2_FX) < -8 || (o->y >> N2_FX) > m->tela_h + 8 ||
                N2_Solido(f, Div(ox, f->bloco), Div((o->y >> N2_FX) - 2, f->bloco)))
            {
                Apagar(m, o);
                continue;
            }
            if (o->tipo == N2O_TIRO_INIMIGO && j && N2_CaixasSeTocam(m, j, N2C_CORPO, o, N2C_CORPO))
            {
                Dano(m, j, o->x);
                Apagar(m, o);
            }
            continue;
        }
        if (o->tipo != N2O_INIMIGO) continue;
        o->timer++;
        switch (o->comport)
        {
        case 1: /* em onda */
            o->vx = -20;
            o->vy = s_seno[(o->timer >> 2) & 15] * 2;
            break;
        case 2: /* gerador: solta um inimigo a cada 12 quadros enquanto está na tela */
            o->vx = f->rolagem;
            o->vy = 0;
            if (o->timer % 12 == 0)
            {
                int k = N2_Novo(m, N2O_INIMIGO, o->sprite, ox, (o->y >> N2_FX) - 8 + (int)(Sorte(m) % 16));
                if (k >= 0) { m->obj[k].comport = 1; m->obj[k].timer = (short)(Sorte(m) & 63); m->obj[k].espelho = 1; }
            }
            break;
        default: /* reto */
            o->vx = -24;
            o->vy = 0;
            break;
        }
        o->x += o->vx;
        o->y += o->vy;
        ox = o->x >> N2_FX;
        AnimarPadrao(m, o, N2A_ANDAR);
        /* atira de vez em quando */
        if (o->comport != 2 && j && o->timer % 90 == 45)
        {
            int k = N2_Novo(m, N2O_TIRO_INIMIGO, o->sprite, ox - 4, (o->y >> N2_FX) - o->caixa_h / 2);
            if (k >= 0)
            {
                m->obj[k].vx = -48;
                m->obj[k].vy = ((j->y - o->y) > 0 ? 8 : -8);
                m->obj[k].caixa_w = 6;
                m->obj[k].caixa_h = 6;
                AnimarPadrao(m, &m->obj[k], N2A_ATAQUE);
            }
        }
        if (ox < cx - 32 || (o->comport == 2 && o->timer > 240)) { Apagar(m, o); continue; }
        if (j && N2_CaixasSeTocam(m, j, N2C_CORPO, o, N2C_CORPO)) Dano(m, j, o->x);
    }
    /* os tiros contra os inimigos */
    for (i = 0; i < m->nobj; i++)
    {
        N2Obj *t = &m->obj[i];
        int k;
        if (t->tipo != N2O_TIRO) continue;
        for (k = 0; k < m->nobj; k++)
        {
            N2Obj *o = &m->obj[k];
            if (o->tipo != N2O_INIMIGO || !N2_CaixasSeTocam(m, t, N2C_CORPO, o, N2C_CORPO)) continue;
            Apagar(m, t);
            if (--o->vida <= 0)
            {
                m->pontos += 10;
                C2_Som(N2S_GOLPE);
                Efeito(m, o);
                Apagar(m, o);
            }
            break;
        }
    }
    if (cx >= fim && m->def_spawn >= f->nobjs && m->estado == N2E_JOGO)
    {
        for (i = 0; i < m->nobj; i++)
            if (m->obj[i].tipo == N2O_INIMIGO) break;
        if (i == m->nobj) Vitoria(m);
    }
}

/* um lutador: anda, pula, soco (A) e chute (B); "ia" = o rival da máquina */
static void Lutador(N2Mundo *m, N2Obj *o, N2Obj *outro, unsigned int b, unsigned int antes)
{
    const N2Fase *f = m->fase;
    o->espelho = outro->x < o->x;
    if (o->timer > 0) o->timer--; /* o dano trava o lutador */
    if (o->ataque > 0)
    {
        o->ataque--;
        o->vx = 0;
    }
    else if (o->timer == 0)
    {
        o->vx = 0;
        if (b & N2B_ESQ) o->vx = -LUTA_ANDAR;
        if (b & N2B_DIR) o->vx = LUTA_ANDAR;
        if (o->chao && (b & N2B_CIMA) && !(antes & N2B_CIMA)) { o->vy = PULO; C2_Som(N2S_PULO); }
        if ((b & N2B_A) && !(antes & N2B_A))
        {
            AnimarPadrao(m, o, N2A_ATAQUE);
            o->ataque = (unsigned char)Min(255, DuracaoAnim(m, o));
            o->golpe = (short)(o->golpe + 1);
            o->acertou = 0;
            o->comport = 8; /* o dano do golpe */
        }
        else if ((b & N2B_B) && !(antes & N2B_B))
        {
            AnimarPadrao(m, o, N2A_CHUTE);
            o->ataque = (unsigned char)Min(255, DuracaoAnim(m, o));
            o->golpe = (short)(o->golpe + 1);
            o->acertou = 0;
            o->comport = 12;
        }
    }
    o->vy = Min(o->vy + GRAVIDADE, QUEDA_MAX);
    MoverX(f, o);
    MoverY(f, o);
    if (o->ataque == 0)
        AnimarPadrao(m, o, o->timer > 0 ? N2A_DANO : !o->chao ? N2A_PULAR : o->vx ? N2A_ANDAR : N2A_PARADO);
    /* o golpe acerta uma vez, só no quadro que tem a caixa de golpe tocando a de corpo do outro */
    if (o->ataque > 0 && !o->acertou && AtaqueAcerta(m, o, outro))
    {
        o->acertou = 1;
        outro->vida = (short)(outro->vida - o->comport);
        outro->timer = 20;
        outro->ataque = 0;
        outro->x += (o->x < outro->x ? 24 : -24) << N2_FX;
        C2_Som(N2S_GOLPE);
    }
}

static void Luta(N2Mundo *m)
{
    N2Obj *j = Achar(m, N2O_JOGADOR), *r = Achar(m, N2O_RIVAL);
    unsigned int bi = 0;
    if (!j || !r) return;
    if (m->round_espera > 0)
    {
        if (--m->round_espera == 0)
        {
            int i;
            if (m->vitorias[0] >= 2) { Vitoria(m); return; }
            if (m->vitorias[1] >= 2) { m->estado = N2E_FIM; return; }
            for (i = 0; i < m->fase->nobjs; i++)
            {
                const N2ObjDef *d = &m->fase->objs[i];
                N2Obj *o = d->tipo == N2O_JOGADOR ? j : d->tipo == N2O_RIVAL ? r : 0;
                if (!o) continue;
                o->x = d->x << N2_FX;
                o->y = d->y << N2_FX;
                o->vida = VIDA_LUTA;
                o->vx = o->vy = 0;
                o->timer = 0;
                o->ataque = 0;
            }
        }
        return;
    }
    /* o rival: chega perto e ataca; às vezes recua ou pula */
    {
        int d = Abs((j->x - r->x) >> N2_FX);
        int lado = j->x < r->x ? N2B_ESQ : N2B_DIR;
        unsigned int sorte = Sorte(m);
        if (d > 30) bi = (unsigned int)lado; /* o golpe alcança uns 30 px (a caixa de golpe dos lutadores) */
        else if (m->quadro % 24 == 0) bi = sorte % 3 == 0 ? N2B_A : sorte % 3 == 1 ? N2B_B : (unsigned int)(lado ^ (N2B_ESQ | N2B_DIR));
        if (sorte % 97 == 0) bi |= N2B_CIMA;
    }
    if (m->sem_ia) bi = 0;
    Lutador(m, j, r, m->botoes, m->antes);
    Lutador(m, r, j, bi, m->antes_ia);
    m->antes_ia = bi;
    if (j->vida <= 0 || r->vida <= 0)
    {
        m->vitorias[j->vida <= 0 ? 1 : 0]++;
        if (j->vida > 0) m->pontos += 1000;
        m->round_espera = 90;
    }
}

/* ---------- o quadro ---------- */

static void Menu(N2Mundo *m)
{
    int n = m->jogo->nfases;
    if (Apertou(m, N2B_BAIXO)) { m->menu_sel = (m->menu_sel + 1) % n; C2_Som(N2S_MENU); }
    if (Apertou(m, N2B_CIMA)) { m->menu_sel = (m->menu_sel + n - 1) % n; C2_Som(N2S_MENU); }
    if (Apertou(m, N2B_START) || Apertou(m, N2B_A)) N2_Fase(m, m->menu_sel);
}

void N2_Quadro(N2Mundo *m, unsigned int botoes)
{
    int i, vivos;
    m->antes = m->botoes;
    m->botoes = botoes;
    switch (m->estado)
    {
    case N2E_TITULO:
        Menu(m);
        return;
    case N2E_PAUSA:
        if (Apertou(m, N2B_START)) m->estado = N2E_JOGO;
        else if (Apertou(m, N2B_SELECT)) m->estado = N2E_TITULO;
        return;
    case N2E_FIM:
    case N2E_VITORIA:
        if (Apertou(m, N2B_START)) m->estado = N2E_TITULO;
        return;
    default:
        break;
    }
    if (Apertou(m, N2B_START)) { m->estado = N2E_PAUSA; return; }
    m->quadro++;
    switch (m->fase->genero)
    {
    case N2_PLATAFORMA: Plataforma(m); break;
    case N2_CIMA: Cima(m); break;
    case N2_NAVINHA: Navinha(m); break;
    default: Luta(m); break;
    }
    for (i = 0; i < m->nobj; i++)
    {
        N2Obj *o = &m->obj[i];
        if (o->tipo == N2O_NADA) continue;
        if (o->tipo == N2O_JOGADOR && o->invul > 0) o->invul--;
        if (o->tipo == N2O_EFEITO && --o->timer <= 0) { Apagar(m, o); continue; }
        AvancarAnim(m, o);
    }
    /* o fim da lista desce quando os de cima morreram */
    while (m->nobj > 0 && m->obj[m->nobj - 1].tipo == N2O_NADA) m->nobj--;
    vivos = N2_Vivos(m);
    if (vivos > m->vivos_max) m->vivos_max = vivos;
    Camera(m);
}

/* ---------- o desenho ---------- */

static void DesenharCamada(const N2Mundo *m, int c)
{
    const N2Fase *f = m->fase;
    const N2Camada *cam = &f->camadas[c];
    int b = f->bloco;
    int ox = N2_CamCamada(m->cam_x >> N2_FX, cam->paralaxe);
    int oy = N2_CamCamada(m->cam_y >> N2_FX, cam->paralaxe);
    int tx0 = Div(ox, b), ty0 = Div(oy, b), tx, ty;
    int repete = cam->paralaxe < 100; /* o fundo com paralaxe repete na horizontal */
    for (ty = ty0; ty <= ty0 + m->tela_h / b + 1; ty++)
    {
        if (ty < 0 || ty >= f->altura) continue;
        for (tx = tx0; tx <= tx0 + m->tela_w / b + 1; tx++)
        {
            int mx = tx, id;
            if (repete) { mx = tx % f->largura; if (mx < 0) mx += f->largura; }
            else if (tx < 0 || tx >= f->largura) continue;
            id = cam->dados[ty * f->largura + mx];
            if (!id) continue;
            id--;
            C2_Bloco(f->tileset, (id % f->tileset_colunas) * b, (id / f->tileset_colunas) * b, b, tx * b - ox, ty * b - oy);
        }
    }
}

static void DesenharObj(const N2Mundo *m, const N2Obj *o)
{
    const N2Sprite *s = Spr(m, o);
    int q, sx, sy;
    const N2Ret *r;
    if (!s || s->quadros <= 0) return;
    if (o->tipo == N2O_JOGADOR && o->invul > 0 && (o->invul & 4)) return; /* pisca quando apanhou */
    q = QuadroAtual(m, o);
    r = &s->ret[q];
    sx = (o->x >> N2_FX) - (m->cam_x >> N2_FX) - (o->espelho ? r->w - s->ancora[q * 2] : s->ancora[q * 2]);
    sy = (o->y >> N2_FX) - (m->cam_y >> N2_FX) - s->ancora[q * 2 + 1];
    if (sx >= m->tela_w || sy >= m->tela_h || sx + r->w <= 0 || sy + r->h <= 0) return;
    if (o->tipo == N2O_TIRO || o->tipo == N2O_TIRO_INIMIGO)
    {
        /* o tiro: um retângulo pequeno (o sprite do tiro é opcional) */
        if (m->am[o->sprite < N2_SPR_MAX ? o->sprite : 0][N2A_ATAQUE] < 0)
        {
            C2_Retangulo((o->x >> N2_FX) - (m->cam_x >> N2_FX) - o->caixa_w / 2, (o->y >> N2_FX) - (m->cam_y >> N2_FX) - o->caixa_h,
                         o->caixa_w, o->caixa_h, o->tipo == N2O_TIRO ? 255 : 255, o->tipo == N2O_TIRO ? 240 : 80, 64);
            return;
        }
    }
    C2_Sprite(s->atlas, r->x, r->y, r->w, r->h, sx, sy, o->espelho, o->tipo == N2O_EFEITO);
}

static void Barra(int x, int y, int w, int valor, int max, int r, int g, int b)
{
    C2_Retangulo(x - 1, y - 1, w + 2, 8, 20, 20, 20);
    if (valor > 0) C2_Retangulo(x, y, w * Min(valor, max) / max, 6, r, g, b);
}

static void Hud(const N2Mundo *m)
{
    char t[48];
    int a[3];
    a[0] = m->pontos;
    a[1] = m->vidas;
    if (m->fase->genero == N2_LUTA)
    {
        N2Obj *j = Achar((N2Mundo *)m, N2O_JOGADOR), *r = Achar((N2Mundo *)m, N2O_RIVAL);
        Barra(12, 12, m->tela_w / 2 - 24, j ? j->vida : 0, VIDA_LUTA, 240, 200, 40);
        Barra(m->tela_w / 2 + 12, 12, m->tela_w / 2 - 24, r ? r->vida : 0, VIDA_LUTA, 240, 200, 40);
        a[0] = m->vitorias[0];
        a[1] = m->vitorias[1];
        N2_Fmt(t, sizeof(t), "%d x %d", a, 2);
        C2_Texto(m->tela_w / 2 - 20, 24, t);
        if (m->round_espera > 0) C2_Texto(m->tela_w / 2 - 24, m->tela_h / 2 - 8, j && j->vida > 0 ? "KO!" : "KO...");
        return;
    }
    N2_Fmt(t, sizeof(t), "PONTOS %d  VIDAS %d", a, 2);
    C2_Texto(8, 8, t);
    if (m->fase->genero == N2_NAVINHA)
    {
        a[2] = N2_Vivos(m);
        N2_Fmt(t, sizeof(t), "OBJETOS %d", &a[2], 1);
        C2_Texto(m->tela_w - 96, 8, t);
    }
}

static void Titulo(const N2Mundo *m)
{
    static const char *const generos[4] = { "PLATAFORMA", "VISAO DE CIMA", "NAVINHA", "LUTA" };
    int i, a[1];
    char t[64];
    C2_Retangulo(0, 0, m->tela_w, m->tela_h, 16, 16, 40);
    C2_Texto(m->tela_w / 2 - 60, 32, m->jogo->titulo);
    for (i = 0; i < m->jogo->nfases; i++)
    {
        const N2Fase *f = &m->jogo->fases[i];
        int y = 80 + i * 20;
        a[0] = i + 1;
        t[0] = 0;
        N2_Fmt(t, sizeof(t), "%d ", a, 1);
        Cat(t, sizeof(t), f->nome);
        Cat(t, sizeof(t), " - ");
        Cat(t, sizeof(t), generos[f->genero & 3]);
        if (m->feitas & (1 << i)) Cat(t, sizeof(t), " *");
        if (i == m->menu_sel) C2_Retangulo(24, y - 2, m->tela_w - 48, 14, 60, 60, 140);
        C2_Texto(32, y, t);
    }
    a[0] = m->recorde;
    N2_Fmt(t, sizeof(t), "RECORDE %d", a, 1);
    C2_Texto(32, m->tela_h - 32, t);
    C2_Texto(32, m->tela_h - 16, "VEKTOR ENGINE");
}

void N2_Desenhar(const N2Mundo *m)
{
    int i, c;
    const N2Obj *j = 0;
    if (m->estado == N2E_TITULO || !m->fase)
    {
        Titulo(m);
        return;
    }
    C2_Retangulo(0, 0, m->tela_w, m->tela_h, m->fase->fundo_r, m->fase->fundo_g, m->fase->fundo_b);
    for (c = 0; c < m->fase->ncamadas; c++) DesenharCamada(m, c);
    for (i = 0; i < m->nobj; i++)
    {
        const N2Obj *o = &m->obj[i];
        if (o->tipo == N2O_NADA) continue;
        if (o->tipo == N2O_JOGADOR) { j = o; continue; }
        DesenharObj(m, o);
    }
    if (j) DesenharObj(m, j);
    Hud(m);
    if (m->estado == N2E_PAUSA)
    {
        C2_Texto(m->tela_w / 2 - 24, m->tela_h / 2 - 8, "PAUSA");
        C2_Texto(m->tela_w / 2 - 88, m->tela_h / 2 + 8, "START volta  SELECT sai");
    }
    if (m->estado == N2E_FIM) C2_Texto(m->tela_w / 2 - 40, m->tela_h / 2, "FIM DE JOGO");
    if (m->estado == N2E_VITORIA) C2_Texto(m->tela_w / 2 - 48, m->tela_h / 2, "FASE COMPLETA!");
}
