#include "online.h"
#include "luta_rede.h"
#include "entidade.h"
#include "ator.h"
#include "musica.h"
#include "mundo.h"
#include "modelos_ia.h"

#include <stdio.h>
#include <string.h>
#include <math.h>
#include <libpad.h>

typedef struct {
    int id, ent, usado;
    unsigned int sala;
    RedeRetratos ret;
} Remoto;

static Lobby *s_l;
static Remoto s_r[ONLINE_REMOTOS];
static int s_ator = -1;
static struct {
    int quem, tipo, v[4];
} s_ev[ONLINE_EVENTOS];
static int s_n_ev;
static unsigned int s_minha_sala;

static void Soltar(Remoto *r)
{
    if (r->ent >= 0) {
        Entidade *e = Ent_Pegar(r->ent);
        if (e && e->tipo == ENT_REMOTO) Ent_Apagar(r->ent);
    }
    r->ent = -1;
}

void Online_Comecar(Lobby *l)
{
    for (int k = 0; k < ONLINE_REMOTOS; k++) {
        if (s_r[k].usado) Soltar(&s_r[k]);
        memset(&s_r[k], 0, sizeof s_r[k]);
        s_r[k].ent = -1;
    }
    s_n_ev = 0;
    s_l = l;
}

int Online_Ativo(void) { return s_l && s_l->estado == LOBBY_JOGO; }
Lobby *Online_Lobby(void) { return s_l; }
void Online_Ator(int tipo) { s_ator = tipo; }
int Online_AtorAtual(void) { return s_ator; }
static int s_musica_lobby = -1;
void Online_MusicaLobby(int faixa) { s_musica_lobby = faixa; }
int Online_MusicaDoLobby(void) { return s_musica_lobby; }

/* ------------------------------------------------------------------ a música do lobby e o fade para a da sala */

static int (*s_mus_tocar)(int, int, int) = Musica_TocarFaixa;
static void (*s_mus_parar)(int) = Musica_Parar;
static int (*s_mus_faixa)(void) = Musica_Faixa;
static int s_mus_antes = -1, s_mus_abriu, s_mus_partida;

void Online_MusicaAbriu(void)
{
    s_mus_antes = s_mus_faixa();
    s_mus_abriu = 1;
    s_mus_partida = 0;
    /* (já tocando, como ao voltar da partida para o lobby: não recomeça a faixa) */
    if (s_musica_lobby >= 0 && s_mus_antes != s_musica_lobby) s_mus_tocar(s_musica_lobby, 1, ONLINE_FADE_LOBBY);
}

void Online_MusicaFechou(int partida)
{
    if (!s_mus_abriu) return;
    s_mus_abriu = 0;
    if (partida) {
        s_mus_partida = 1; /* a sala da partida decide no 1º quadro dela (Online_MusicaPartida) */
        return;
    }
    if (s_musica_lobby < 0 || s_mus_faixa() != s_musica_lobby) return; /* o jogo já trocou a música: fica a dele */
    if (s_mus_antes >= 0 && s_mus_antes != s_musica_lobby) s_mus_tocar(s_mus_antes, 1, ONLINE_FADE_LOBBY);
    else s_mus_parar(ONLINE_FADE_LOBBY);
}

int Online_MusicaPartida(void)
{
    if (!s_mus_partida) return 0;
    s_mus_partida = 0;
    if (s_musica_lobby < 0 || s_mus_faixa() != s_musica_lobby) return 0; /* a sala já pôs a faixa dela (o entrar_sala) */
    s_mus_parar(ONLINE_FADE_LOBBY); /* a sala não tem faixa: a do lobby não entra na partida */
    return 1;
}

/* ------------------------------------------------------------------ o item do cartão e as falas gravadas (DT-163) */

static int s_item = -1, s_item_qtd;
void Online_Item(int n, int qtd)
{
    s_item = n < 0 ? -1 : (n > 65535 ? 65535 : n);
    s_item_qtd = qtd < 0 ? 0 : (qtd > 65535 ? 65535 : qtd);
}
int Online_ItemEscolhido(int *qtd)
{
    if (qtd) *qtd = s_item_qtd;
    return s_item;
}

static char s_falas[24] = ONLINE_FALAS_PADRAO;
void Online_Falas(const char *prefixo)
{
    if (!prefixo) s_falas[0] = 0;
    else snprintf(s_falas, sizeof s_falas, "%s", prefixo);
}

int Online_CaminhoFala(int frase, char *t, int max)
{
    if (!s_falas[0] || frase < 1 || frase > LOBBY_FRASES || max < 2) return 0;
    int n = snprintf(t, (size_t)max, "%s%d.VAG", s_falas, frase);
    return n > 0 && n < max;
}

unsigned int Online_Sala(const char *nome)
{
    unsigned int h = 2166136261u; /* FNV-1a */
    for (; nome && *nome; nome++) h = (h ^ (unsigned char)*nome) * 16777619u;
    return h;
}

static Remoto *Achar(int id, int criar)
{
    for (int k = 0; k < ONLINE_REMOTOS; k++)
        if (s_r[k].usado && s_r[k].id == id) return &s_r[k];
    if (!criar) return 0;
    for (int k = 0; k < ONLINE_REMOTOS; k++)
        if (!s_r[k].usado) {
            memset(&s_r[k], 0, sizeof s_r[k]);
            s_r[k].usado = 1;
            s_r[k].id = id;
            s_r[k].ent = -1;
            Retratos_Iniciar(&s_r[k].ret);
            return &s_r[k];
        }
    return 0;
}

static int Ler32(const unsigned char *b) { return (int)((unsigned int)b[0] | (unsigned int)b[1] << 8 | (unsigned int)b[2] << 16 | (unsigned int)b[3] << 24); }

/* o clipe da rede (0 parado, 1 andar, 2 correr, 3 no ar) no estado da entidade (o ator.c escolhe o clipe pelo estado) */
static int EstadoDoClipe(int anim) { return anim == 2 ? EST_PERSEGUIR : anim == 1 ? EST_PATRULHA : EST_PARADO; }

void Online_Quadro(int quadro, float x, float y, float z, float yaw, int anim, int hp, unsigned int sala)
{
    if (!Online_Ativo()) return;
    s_minha_sala = sala;
    Lobby_Quadro(s_l, 0, quadro); /* o que chegou, os reenvios e o ping */
    if (!Online_Ativo()) return;
    /* o meu estado */
    if (quadro % REDE_ENVIO == 0) {
        RedePacote p;
        memset(&p, 0, sizeof p);
        p.tipo = RP_ESTADO;
        p.de = (unsigned char)s_l->meu_id;
        RedeEstado e = { (unsigned int)quadro, x, y, z, yaw, (unsigned char)anim, (unsigned char)(hp < 0 ? 0 : hp > 255 ? 255 : hp), 0, sala };
        Rede_EstadoPor(&p, &e);
        Lobby_Mandar(s_l, &p, 0, quadro);
    }
    /* o dos outros e os eventos */
    RedePacote p;
    while (Lobby_Pacote(s_l, &p)) {
        if (p.de == REDE_SEM_ID || p.de == s_l->meu_id) continue;
        if (p.tipo == RP_ESTADO) {
            Remoto *r = Achar(p.de, 1);
            if (!r) continue;
            RedeEstado e;
            Rede_EstadoDe(&p, &e);
            r->sala = e.extra;
            Retratos_Por(&r->ret, &e, quadro);
        } else if (p.tipo == RP_BOTOES || LR_EhSoma(&p)) {
            /* a luta por botões (item 55, E8): pelo índice de quem mandou na sala */
            int idx = -1;
            for (int j = 0; j < s_l->n_jog; j++)
                if (s_l->ids[j] == p.de) idx = j;
            if (p.tipo == RP_BOTOES) LR_Receber(LR_Pegar(0), idx, &p);
            else LR_SomaRecebida(LR_Pegar(0), &p);
        } else if (p.tipo == RP_EVENTO && s_n_ev < ONLINE_EVENTOS) {
            s_ev[s_n_ev].quem = p.de;
            s_ev[s_n_ev].tipo = p.d[0];
            for (int k = 0; k < 4; k++) s_ev[s_n_ev].v[k] = Ler32(p.d + 1 + 4 * k);
            s_n_ev++;
        }
    }
    /* quem saiu da sala do lobby some; os outros andam */
    for (int k = 0; k < ONLINE_REMOTOS; k++) {
        Remoto *r = &s_r[k];
        if (!r->usado) continue;
        int na_sala = 0;
        for (int j = 0; j < s_l->n_jog; j++) na_sala |= s_l->ids[j] == r->id;
        if (!na_sala) {
            Soltar(r);
            r->usado = 0;
            continue;
        }
        RedeEstado e;
        float t;
        if (!Retratos_Pegar(&r->ret, quadro, &e, &t)) continue;
        if (r->sala != sala) { /* na outra sala do mapa: não aparece aqui */
            Soltar(r);
            continue;
        }
        Entidade *ent = r->ent >= 0 ? Ent_Pegar(r->ent) : 0;
        if (!ent || ent->tipo != ENT_REMOTO) {
            r->ent = Ent_Criar(ENT_REMOTO, e.x, e.y, e.z, -1);
            if (r->ent < 0) continue;
            if (s_ator >= 0) Ent_Ator(r->ent, s_ator);
            ent = Ent_Pegar(r->ent);
        }
        ent->pos[0] = e.x;
        ent->pos[1] = e.y;
        ent->pos[2] = e.z;
        ent->yaw = e.yaw;
        ent->hp = e.hp;
        int est = EstadoDoClipe(e.anim);
        if (ent->estado != est) Ent_MudarEstado(r->ent, est);
    }
}

static void Por32(unsigned char *b, int v)
{
    b[0] = (unsigned char)v;
    b[1] = (unsigned char)(v >> 8);
    b[2] = (unsigned char)(v >> 16);
    b[3] = (unsigned char)(v >> 24);
}

int Online_Evento(int tipo, const int *v, int n)
{
    if (!Online_Ativo()) return 0;
    RedePacote p;
    memset(&p, 0, sizeof p);
    p.tipo = RP_EVENTO;
    p.de = (unsigned char)s_l->meu_id;
    p.d[0] = (unsigned char)tipo;
    for (int k = 0; k < 4 && k < n; k++) Por32(p.d + 1 + 4 * k, v[k]);
    return Lobby_Mandar(s_l, &p, 1, s_l->quadros);
}

int Online_ProximoEvento(int *quem, int *tipo, int *v)
{
    if (s_n_ev == 0) return 0;
    *quem = s_ev[0].quem;
    *tipo = s_ev[0].tipo;
    memcpy(v, s_ev[0].v, sizeof s_ev[0].v);
    memmove(&s_ev[0], &s_ev[1], sizeof s_ev[0] * (size_t)(s_n_ev - 1));
    s_n_ev--;
    return 1;
}

int Online_Remoto(int k, int *id, int *ent, float *pos)
{
    if (k < 0 || k >= ONLINE_REMOTOS || !s_r[k].usado) return 0;
    *id = s_r[k].id;
    *ent = s_r[k].ent;
    const Entidade *e = s_r[k].ent >= 0 ? Ent_Pegar(s_r[k].ent) : 0;
    if (pos) {
        pos[0] = e ? e->pos[0] : 0.0f;
        pos[1] = e ? e->pos[1] : 0.0f;
        pos[2] = e ? e->pos[2] : 0.0f;
    }
    return 1;
}

void Online_Sair(int quadro)
{
    for (int k = 0; k < ONLINE_REMOTOS; k++)
        if (s_r[k].usado) {
            Soltar(&s_r[k]);
            s_r[k].usado = 0;
        }
    if (s_l) Lobby_Fechar(s_l, quadro);
    s_l = 0;
    s_n_ev = 0;
}

/* ------------------------------------------------------------------ COOPTEST */

static int s_mandados;
static int TesteMandar(const unsigned char *b, int n)
{
    RedePacote p;
    if (n == REDE_PACOTE && Rede_Ler(b, n, &p) && p.tipo == RP_ESTADO) s_mandados++;
    return 1;
}
static int TesteReceber(unsigned char *b, int max)
{
    (void)b;
    (void)max;
    return 0;
}

int Online_Teste(char *msg, int max)
{
    static Lobby l;
    Lobby_Abrir(&l, 0, TesteMandar, TesteReceber);
    l.estado = LOBBY_JOGO;
    l.rede = REDE_DESLIGADA; /* sem a placa: os pacotes entram direto na fila, como se tivessem chegado */
    l.meu_id = 1;
    l.n_jog = 2;
    l.ids[0] = 1;
    l.ids[1] = 5;
    Online_Comecar(&l);
    Online_Ator(g_AtoresIaCount > 0 ? 0 : -1);
    s_mandados = 0;
    const unsigned int sala = Online_Sala("cais");
    int erros = 0, q, ent = -1;
    float pior = 0.0f, salto = 0.0f, ant[2] = { 0, 0 };
    int tem_ant = 0, contou = 0;
    unsigned int semente = 77;
    /* o outro (5) anda em linha a 4 m/s (0,066 m por quadro); o estado dele chega a cada 3 quadros com 4 a 10 de atraso */
    struct {
        int chega;
        RedePacote p;
    } fila[16];
    int n_fila = 0;
    for (q = 0; q < 300; q++) {
        if (q % REDE_ENVIO == 0 && n_fila < 16) {
            RedePacote p;
            memset(&p, 0, sizeof p);
            p.tipo = RP_ESTADO;
            p.de = 5;
            RedeEstado e = { (unsigned int)q, 2.0f + (float)q * 0.066f, 0.0f, 3.0f, 1.57f, 2, 80, 0, sala };
            Rede_EstadoPor(&p, &e);
            semente = semente * 1103515245u + 12345u;
            fila[n_fila].chega = q + 4 + (int)((semente >> 16) % 7);
            fila[n_fila].p = p;
            n_fila++;
        }
        for (int k = 0; k < n_fila;)
            if (fila[k].chega <= q) {
                if (l.n_fila < 24) l.fila[l.n_fila++] = fila[k].p;
                fila[k] = fila[--n_fila];
            } else k++;
        if (q == 150) {
            RedePacote ev;
            memset(&ev, 0, sizeof ev);
            ev.tipo = RP_EVENTO;
            ev.de = 5;
            ev.d[0] = 9;
            ev.d[1] = 42;
            l.fila[l.n_fila++] = ev;
        }
        Online_Quadro(q, 0, 0, 0, 0, 0, 100, sala);
        int id, e_id;
        float pos[3];
        if (q > 60 && Online_Remoto(0, &id, &e_id, pos) && e_id >= 0) {
            ent = e_id;
            /* a posição desenhada está no caminho dele (x = 2 + 0,066 t, z = 3) */
            float erro = fabsf(pos[2] - 3.0f);
            if (erro > pior) pior = erro;
            if (tem_ant) {
                float d = fabsf(pos[0] - ant[0]);
                if (d > salto) salto = d;
            }
            ant[0] = pos[0];
            tem_ant = 1;
            contou += Ent_Perseguindo();
        }
    }
    const Entidade *e = ent >= 0 ? Ent_Pegar(ent) : 0;
    int virou = e && e->tipo == ENT_REMOTO && e->estado == EST_PERSEGUIR && e->hp == 80 && fabsf(e->yaw - 1.57f) < 0.01f;
    int quem, tipo, v[4];
    int evento = Online_ProximoEvento(&quem, &tipo, v) && quem == 5 && tipo == 9 && v[0] == 42 && !Online_ProximoEvento(&quem, &tipo, v);
    /* o meu estado saiu a cada 3 quadros (300 quadros: 100) */
    int mandados = s_mandados, mandou = mandados == 100;
    erros += !virou || !evento || !mandou || pior > 0.02f || salto > 0.1f || contou;
    /* o outro vai para outra sala do mapa: some daqui */
    for (int k = 0; k < 6; k++) {
        RedePacote p;
        memset(&p, 0, sizeof p);
        p.tipo = RP_ESTADO;
        p.de = 5;
        RedeEstado es = { (unsigned int)(q + 3 * k), 30.0f, 0.0f, 3.0f, 0.0f, 0, 80, 0, Online_Sala("farol") };
        Rede_EstadoPor(&p, &es);
        l.fila[l.n_fila++] = p;
        for (int f = 0; f < 3; f++) Online_Quadro(q++, 0, 0, 0, 0, 0, 100, sala);
    }
    for (int f = 0; f < 30; f++) Online_Quadro(q++, 0, 0, 0, 0, 0, 100, sala);
    int id, e_id;
    int sumiu_sala = Online_Remoto(0, &id, &e_id, 0) && e_id < 0 && !Ent_Pegar(ent);
    /* e sai da sala do lobby: o lugar dele fica livre */
    l.n_jog = 1;
    Online_Quadro(q++, 0, 0, 0, 0, 0, 100, sala);
    int saiu = !Online_Remoto(0, &id, &e_id, 0);
    erros += !sumiu_sala || !saiu;
    Online_Sair(q);
    snprintf(msg, (size_t)max, "o outro jogador virou a entidade %s (pior erro %.3f m, maior passo %.3f m, clipe correr %s, combate %d); evento %s; meu estado %d vezes em 300 quadros; outra sala %s; saiu %s",
             virou ? "remota" : "ERRADA", (double)pior, (double)salto, virou ? "ok" : "ERRO", contou, evento ? "1 vez" : "ERRO", mandados,
             sumiu_sala ? "sumiu" : "FICOU", saiu ? "liberou" : "FICOU");
    return erros == 0;
}

int Online_MeuIndice(void)
{
    if (!Online_Ativo()) return -1;
    for (int j = 0; j < s_l->n_jog; j++)
        if (s_l->ids[j] == s_l->meu_id) return j;
    return -1;
}

int Online_LutaMandar(RedePacote *p, int confiavel)
{
    if (!Online_Ativo()) return 0;
    p->de = (unsigned char)s_l->meu_id; /* (o servidor repassa com o número de quem mandou) */
    return Lobby_Mandar(s_l, p, confiavel, s_l->quadros);
}

/* ------------------------------------------------------------------ LOBBYMUSICA e FALARODA */

/* o mixer de mentira: a faixa de agora, quantas vezes cada uma começou, as paradas e o último fade */
static struct {
    int faixa, comecos[8], paradas, fade;
} s_mm;
static int MmTocar(int n, int repetir, int fade)
{
    (void)repetir;
    s_mm.faixa = n;
    if (n >= 0 && n < 8) s_mm.comecos[n]++;
    s_mm.fade = fade;
    return 1;
}
static void MmParar(int fade)
{
    s_mm.faixa = -1;
    s_mm.paradas++;
    s_mm.fade = fade;
}
static int MmFaixa(void) { return s_mm.faixa; }

int Online_TesteMusica(char *msg, int max)
{
    int (*t0)(int, int, int) = s_mus_tocar;
    void (*p0)(int) = s_mus_parar;
    int (*f0)(void) = s_mus_faixa;
    int lobby0 = s_musica_lobby;
    s_mus_tocar = MmTocar;
    s_mus_parar = MmParar;
    s_mus_faixa = MmFaixa;
    enum { MENU = 0, LOBBY = 2, SALA = 3 };
    int erros = 0;
    /* (1) do menu: a música do lobby entra com o fade e não recomeça em 600 quadros do lobby com 10 trocas de página */
    memset(&s_mm, 0, sizeof s_mm);
    s_mm.faixa = MENU;
    Online_MusicaLobby(LOBBY);
    Online_MusicaAbriu();
    int entrou = s_mm.faixa == LOBBY && s_mm.comecos[LOBBY] == 1 && s_mm.fade == ONLINE_FADE_LOBBY;
    static Lobby l;
    Lobby_Abrir(&l, 0, TesteMandar, TesteReceber);
    l.estado = LOBBY_LISTA;
    l.paginas = 10;
    int trocas = 0;
    for (int q = 1; q <= 600; q++) {
        int antes = l.pagina;
        Lobby_Quadro(&l, (q % 60 == 30) ? PAD_R1 : 0, q);
        trocas += l.pagina != antes;
    }
    int sem_corte = trocas == 9 && s_mm.faixa == LOBBY && s_mm.comecos[LOBBY] == 1 && s_mm.paradas == 0;
    erros += !entrou || !sem_corte;
    /* (2) a partida numa sala com faixa: a da sala ficou (o entrar_sala tocou), a engine não mexe */
    Online_MusicaFechou(1);
    MmTocar(SALA, 1, 60);
    int c_sala = Online_MusicaPartida() == 0 && s_mm.faixa == SALA && s_mm.paradas == 0;
    /* (3) a partida numa sala sem faixa: a do lobby sai com o fade (não entra na partida), uma vez só */
    memset(&s_mm, 0, sizeof s_mm);
    s_mm.faixa = MENU;
    Online_MusicaAbriu();
    Online_MusicaFechou(1);
    int s_sala = Online_MusicaPartida() == 1 && s_mm.faixa == -1 && s_mm.paradas == 1 && s_mm.fade == ONLINE_FADE_LOBBY;
    s_sala = s_sala && Online_MusicaPartida() == 0;
    /* (4) pela pausa, sem partida: a música da sala de antes volta com o fade */
    memset(&s_mm, 0, sizeof s_mm);
    s_mm.faixa = SALA;
    Online_MusicaAbriu();
    Online_MusicaFechou(0);
    int voltou = s_mm.faixa == SALA && s_mm.comecos[LOBBY] == 1 && s_mm.comecos[SALA] == 1 && s_mm.fade == ONLINE_FADE_LOBBY;
    /* (5) sem a música do lobby escolhida: nada muda */
    memset(&s_mm, 0, sizeof s_mm);
    s_mm.faixa = SALA;
    Online_MusicaLobby(-1);
    Online_MusicaAbriu();
    Online_MusicaFechou(0);
    int nada = s_mm.faixa == SALA && s_mm.comecos[SALA] == 0 && s_mm.paradas == 0;
    erros += !c_sala || !s_sala || !voltou || !nada;
    s_mus_tocar = t0;
    s_mus_parar = p0;
    s_mus_faixa = f0;
    s_musica_lobby = lobby0;
    s_mus_abriu = s_mus_partida = 0;
    snprintf(msg, (size_t)max,
             "lobby %s (fade %d); 600 quadros, %d trocas de pagina %s; partida: sala com faixa %s, sem %s; pela pausa %s; sem musica do lobby %s",
             entrou ? "entrou" : "NAO entrou", ONLINE_FADE_LOBBY, trocas, sem_corte ? "sem recomecar" : "RECOMECOU ou nao trocou", c_sala ? "ficou a da sala" : "ERRO",
             s_sala ? "a do lobby saiu" : "ERRO", voltou ? "a da sala voltou" : "ERRO", nada ? "nada mudou" : "ERRO");
    return erros == 0;
}

int Online_TesteFalas(char *msg, int max)
{
    char antes[sizeof s_falas], t[32];
    memcpy(antes, s_falas, sizeof antes);
    Online_Falas(ONLINE_FALAS_PADRAO);
    int c3 = Online_CaminhoFala(3, t, sizeof t) && strcmp(t, "VOZ/RODA3.VAG") == 0;
    int c8 = Online_CaminhoFala(8, t, sizeof t) && strcmp(t, "VOZ/RODA8.VAG") == 0;
    int fora = !Online_CaminhoFala(0, t, sizeof t) && !Online_CaminhoFala(LOBBY_FRASES + 1, t, sizeof t);
    Online_Falas("VOZ/OUTRA");
    int outro = Online_CaminhoFala(1, t, sizeof t) && strcmp(t, "VOZ/OUTRA1.VAG") == 0;
    Online_Falas(0);
    int sem = !Online_CaminhoFala(1, t, sizeof t);
    memcpy(s_falas, antes, sizeof antes);
    snprintf(msg, (size_t)max, "frase 3 = VOZ/RODA3.VAG %s, a 8 %s, fora de 1..%d %s, outro prefixo %s, desligadas %s; o jogo: %s",
             c3 ? "ok" : "ERRO", c8 ? "ok" : "ERRO", LOBBY_FRASES, fora ? "nada" : "ERRO", outro ? "ok" : "ERRO", sem ? "nada" : "ERRO",
             s_falas[0] ? s_falas : "sem as falas");
    return c3 && c8 && fora && outro && sem;
}

/* ------------------------------------------------------------------ o item do cartão em 3D (DT-350) */

static struct {
    int n, modelo;
    char osso[24];
    float escala;
} s_im[ONLINE_ITENS_3D];
static int s_im_obj[LOBBY_JOGADORES] = { -1, -1, -1, -1 };
static int s_im_mod[LOBBY_JOGADORES] = { -1, -1, -1, -1 };
static int s_im_antes = -1; /* o mundo antes do 1º item 3D: 1 = o jogo já tinha objetos posicionados; -1 = sem item agora */

int Online_ItemModelo(int n, int modelo, const char *osso, float escala)
{
    if (n <= 0 || n > 65535) return 0;
    int livre = -1;
    for (int k = 0; k < ONLINE_ITENS_3D; k++) {
        if (s_im[k].n == n) {
            livre = k;
            break;
        }
        if (livre < 0 && s_im[k].n == 0) livre = k;
    }
    if (livre < 0) return 0;
    if (modelo < 0) {
        memset(&s_im[livre], 0, sizeof s_im[livre]);
        return 1;
    }
    s_im[livre].n = n;
    s_im[livre].modelo = modelo;
    snprintf(s_im[livre].osso, sizeof s_im[livre].osso, "%s", osso ? osso : "");
    s_im[livre].escala = escala > 0.0f ? escala : 1.0f;
    return 1;
}

static void Online_ItensModelosLimpar(void) { memset(s_im, 0, sizeof s_im); }

static int ItemDef(int n)
{
    for (int k = 0; k < ONLINE_ITENS_3D && n > 0; k++)
        if (s_im[k].n == n) return k;
    return -1;
}

static void TirarItem(int k)
{
    int mod;
    /* (só se ainda é o nosso: a troca de sala limpa os objetos e o lugar pode ser de outro) */
    if (s_im_obj[k] >= 0 && Mundo_ObjetoInfo(s_im_obj[k], &mod, 0, 0) && mod == s_im_mod[k]) Mundo_ObjetoTirar(s_im_obj[k]);
    s_im_obj[k] = -1;
    s_im_mod[k] = -1;
    /* o último item saiu: o mundo volta a ser o de antes (o de teste, se o jogo não tinha objetos posicionados) */
    for (int j = 0; j < LOBBY_JOGADORES; j++)
        if (s_im_obj[j] >= 0) return;
    if (s_im_antes == 0) Mundo_ObjetosSoltar();
    s_im_antes = -1;
}

static void Online_ItensLimpar(void)
{
    for (int k = 0; k < LOBBY_JOGADORES; k++) TirarItem(k);
}

/* O objeto do item 3D do jogador k da sala (-1 = nenhum). */
static int Online_ItemObjeto(int k) { return k >= 0 && k < LOBBY_JOGADORES ? s_im_obj[k] : -1; }

void Online_ItensQuadro(const Lobby *l, const int *ent, const float *eu, int quadro)
{
    int ligado = l && l->estado == LOBBY_ESPERA && (Lobby_ItemModoAtual() & LOBBY_ITEM_3D);
    for (int k = 0; k < LOBBY_JOGADORES; k++) {
        int id = ligado && k < l->n_jog ? l->ids[k] : -1;
        int item = id >= 0 ? Lobby_ItemDe(l, id, 0) : 0, d = ItemDef(item);
        const Entidade *e = id >= 0 && id != l->meu_id && ent && ent[k] >= 0 ? Ent_Pegar(ent[k]) : 0;
        if (d < 0 || (id != l->meu_id && !e)) {
            TirarItem(k);
            continue;
        }
        /* o lugar: a junta do osso da mão do ator (se o jogo deu e o ator tem); senão, ao lado, na cintura, girando */
        float base[4] = { 0, 0, 0, 0 }, p[3], giro;
        if (e) {
            base[0] = e->pos[0];
            base[1] = e->pos[1];
            base[2] = e->pos[2];
            base[3] = e->yaw;
        } else if (eu) memcpy(base, eu, sizeof base);
        int osso = e && s_im[d].osso[0] ? Ator_Osso(e->ator, s_im[d].osso) : -1;
        if (osso >= 0 && Ent_PosOsso(ent[k], osso, p)) giro = base[3];
        else {
            float cy = cosf(base[3]), sy = sinf(base[3]);
            p[0] = base[0] + cy * 0.45f;
            p[1] = base[1] + 1.0f + 0.05f * sinf((float)quadro * 0.05f);
            p[2] = base[2] - sy * 0.45f;
            giro = (float)quadro * 0.03f;
        }
        if (s_im_obj[k] >= 0 && s_im_mod[k] != s_im[d].modelo) TirarItem(k);
        if (s_im_obj[k] < 0) {
            if (s_im_antes < 0) s_im_antes = Mundo_ObjetosPosicionados();
            s_im_obj[k] = Mundo_ObjetoColocar(s_im[d].modelo, p[0], p[1], p[2], giro, s_im[d].escala, 0);
            s_im_mod[k] = s_im_obj[k] >= 0 ? s_im[d].modelo : -1;
        } else Mundo_ObjetoMover(s_im_obj[k], p[0], p[1], p[2], giro);
    }
}

/* ITEM3DTEST: um lobby de mentira na sala de espera com 2 jogadores (eu, o 1, com o item 7; o outro, o 5, com o item 9 numa
 * entidade com ator): no modo texto nada aparece em 3D; no 3D o meu fica ao meu lado e o do outro na junta do osso dado
 * (ou ao lado, sem o osso); o texto some no modo só 3D e volta nos dois; saindo da sala de espera os objetos são tirados. */
int Online_TesteItem3D(char *msg, int max)
{
    if (g_ModelosCount <= 0) {
        snprintf(msg, (size_t)max, "o jogo nao tem modelos (a Producao IA ou importados): o item 3D usa um deles");
        return -1;
    }
    int modo0 = Lobby_ItemModoAtual(), posicionado0 = Mundo_ObjetosPosicionados();
    static Lobby l;
    Lobby_Abrir(&l, 0, TesteMandar, TesteReceber);
    l.estado = LOBBY_ESPERA;
    l.meu_id = 1;
    l.n_jog = 2;
    l.ids[0] = 1;
    l.ids[1] = 5;
    l.nomes[0].id = 1;
    l.nomes[0].item = 7;
    l.nomes[1].id = 5;
    l.nomes[1].item = 9;
    Lobby_NomeItem(0, 0);
    Lobby_NomeItem(9, "LAMPIAO");
    int tipo = g_AtoresIaCount > 0 ? 0 : -1;
    int ent[LOBBY_JOGADORES] = { -1, Ent_Criar(ENT_REMOTO, 4.0f, 0.0f, 2.0f, -1), -1, -1 };
    if (ent[1] >= 0 && tipo >= 0) Ent_Ator(ent[1], tipo);
    const float eu[4] = { 0.0f, 0.0f, 0.0f, 0.0f };
    int erros = 0;
    Online_ItensModelosLimpar();
    Online_ItemModelo(7, 0, 0, 1.0f);
    /* o osso: o último do ator (o nome que o Studio gravou); sem ator, sem osso */
    const char *osso = tipo >= 0 && g_AtoresIa[tipo].ossos_nomes ? g_AtoresIa[tipo].ossos_nomes[g_AtoresIa[tipo].p->ossos - 1] : 0;
    Online_ItemModelo(9, 0, osso, 0.5f);
    char linha[96];
    int x, y, r, g, b;
    /* (1) o modo texto (o padrão): nada em 3D, o nome na linha */
    Lobby_ItemModo(LOBBY_ITEM_TEXTO);
    Online_ItensQuadro(&l, ent, eu, 10);
    Lobby_Linha(&l, 2, linha, sizeof linha, &x, &y, &r, &g, &b);
    int texto = Online_ItemObjeto(0) < 0 && Online_ItemObjeto(1) < 0 && strstr(linha, "[LAMPIAO]") != 0;
    /* (2) só 3D: os 2 objetos, o meu ao meu lado (0,45 m, na cintura), o do outro na junta do osso; a linha sem o item */
    Lobby_ItemModo(LOBBY_ITEM_3D);
    Online_ItensQuadro(&l, ent, eu, 10);
    float pm[3], po[3], j[3] = { 0, 0, 0 }, ym;
    int mm, mo;
    int tem = Mundo_ObjetoInfo(Online_ItemObjeto(0), &mm, pm, &ym) && Mundo_ObjetoInfo(Online_ItemObjeto(1), &mo, po, 0);
    int no_osso = 0;
    if (tem && osso && ent[1] >= 0) {
        Ent_PosOsso(ent[1], Ator_Osso(tipo, osso), j);
        no_osso = fabsf(po[0] - j[0]) + fabsf(po[1] - j[1]) + fabsf(po[2] - j[2]) < 0.001f;
    } else if (tem) no_osso = fabsf(po[0] - 4.45f) < 0.001f && fabsf(po[2] - 2.0f) < 0.001f; /* (sem ator: ao lado) */
    int meu = tem && fabsf(pm[0] - 0.45f) < 0.001f && pm[1] > 0.9f && pm[1] < 1.1f && fabsf(pm[2]) < 0.001f;
    Lobby_Linha(&l, 2, linha, sizeof linha, &x, &y, &r, &g, &b);
    int sem_texto = strstr(linha, "[LAMPIAO]") == 0;
    /* (3) girando: no quadro seguinte o meu gira, o objeto é o mesmo (movido, não recriado) */
    int obj0 = Online_ItemObjeto(0);
    Online_ItensQuadro(&l, ent, eu, 40);
    float y2;
    int girou = Online_ItemObjeto(0) == obj0 && Mundo_ObjetoInfo(obj0, 0, 0, &y2) && fabsf(y2 - ym) > 0.5f;
    /* (4) os dois: o texto volta e os objetos ficam */
    Lobby_ItemModo(LOBBY_ITEM_TEXTO | LOBBY_ITEM_3D);
    Online_ItensQuadro(&l, ent, eu, 41);
    Lobby_Linha(&l, 2, linha, sizeof linha, &x, &y, &r, &g, &b);
    int os_dois = strstr(linha, "[LAMPIAO]") != 0 && Online_ItemObjeto(0) >= 0 && Online_ItemObjeto(1) >= 0;
    /* (5) a partida começou: os objetos saem do mundo */
    int o0 = Online_ItemObjeto(0), o1 = Online_ItemObjeto(1);
    l.estado = LOBBY_JOGO;
    Online_ItensQuadro(&l, ent, eu, 42);
    int saiu = Online_ItemObjeto(0) < 0 && Online_ItemObjeto(1) < 0 && !Mundo_ObjetoInfo(o0, 0, 0, 0) && !Mundo_ObjetoInfo(o1, 0, 0, 0);
    /* (e o mundo voltou a ser o de antes: o de teste, se não havia objetos posicionados) */
    saiu = saiu && Mundo_ObjetosPosicionados() == posicionado0;
    erros += !texto || !tem || !no_osso || !meu || !sem_texto || !girou || !os_dois || !saiu;
    if (ent[1] >= 0) Ent_Apagar(ent[1]);
    Online_ItensLimpar();
    Online_ItensModelosLimpar();
    Lobby_NomeItem(0, 0);
    Lobby_ItemModo(modo0);
    snprintf(msg, (size_t)max, "texto %s; 3D: o meu ao lado %s, o do outro %s %s, a linha sem o item %s, girando %s; os dois %s; na partida saiu %s",
             texto ? "ok" : "ERRO", meu ? "ok" : "ERRO", osso ? "no osso" : "ao lado", no_osso ? "ok" : "ERRO", sem_texto ? "ok" : "ERRO",
             girou ? "ok" : "ERRO", os_dois ? "ok" : "ERRO", saiu ? "ok" : "ERRO");
    return erros == 0;
}
