#include "entidade.h"
#include "combate.h"
#include "ator.h"
#include "filme3d.h"
#include "campo.h"

#include <stdio.h>
#include <string.h>
#include <math.h>

#ifndef ENT_SEM_RW
#include "rw.h"
#endif

static Entidade s_e[ENT_MAX];
static int (*s_linha)(const float *de, const float *ate); /* 07/11: a linha de visão (Ent_LinhaDeVisao) */
/* U1 (28/11): as faixas da IA; o passo da entidade que está rodando agora (o Andar e o Virar andam o passo inteiro) */
static int s_faixas, s_passo = 1;
static unsigned s_tick, s_ia_rodadas;

void Ent_IaFaixas(int ligar) { s_faixas = ligar != 0; }
int Ent_IaFaixasLigadas(void) { return s_faixas; }
unsigned Ent_IaRodadas(void) { return s_ia_rodadas; }
static EntEvento s_ev[ENT_EVENTOS];
static int s_n_ev;
static int s_roteiro;

static void Evento(int id, int tipo, int valor)
{
    if (s_n_ev >= ENT_EVENTOS) return;
    s_ev[s_n_ev].id = id;
    s_ev[s_n_ev].tipo = tipo;
    s_ev[s_n_ev].valor = valor;
    s_n_ev++;
}

int Ent_Criar(int tipo, float x, float y, float z, int rw)
{
    for (int i = 0; i < ENT_MAX; i++)
        if (!s_e[i].usado) {
            Entidade *e = &s_e[i];
            memset(e, 0, sizeof *e);
            e->usado = 1;
            e->tipo = tipo;
            e->rw = rw;
            e->ator = -1;
            e->estado_antes = -1;
            e->clipe_fixo = -1;
            e->filme_clipe = -1;
            e->pos[0] = x;
            e->pos[1] = y;
            e->pos[2] = z;
            e->estado = tipo == ENT_NPC ? EST_PARADO : EST_PATRULHA;
            e->visao = tipo == ENT_NPC ? 3.0f : 8.0f;
            e->alcance = 1.5f;
            e->velocidade = tipo == ENT_CHEFE ? 0.06f : 0.05f; /* metros por quadro */
            e->hp = e->hp_max = tipo == ENT_CHEFE ? 300 : (tipo == ENT_MOB ? 30 : 1);
            e->recarga = 60;
            e->estagio = 1;
            e->ik = tipo == ENT_REMOTO; /* (DT-164) */
            e->perto = 1.6f;
            if (tipo == ENT_COMPANHEIRO) e->estado = EST_PARADO;
            return i;
        }
    return -1;
}

Entidade *Ent_Pegar(int id) { return id >= 0 && id < ENT_MAX && s_e[id].usado ? &s_e[id] : 0; }

int Ent_IK(int id, int ligado)
{
    Entidade *e = Ent_Pegar(id);
    if (!e) return 0;
    e->ik = ligado != 0;
    return 1;
}

int Ent_Ragdoll(int id, int ligar, float vx, float vy, float vz)
{
    Entidade *e = Ent_Pegar(id);
    if (!e || e->ator < 0) return 0;
    e->ragdoll = ligar ? 1 : 0;
    e->ragdoll_v[0] = vx;
    e->ragdoll_v[1] = vy;
    e->ragdoll_v[2] = vz;
    return 1;
}

void Ent_Apagar(int id)
{
    Entidade *e = Ent_Pegar(id);
    if (e) e->usado = 0;
}

void Ent_Limpar(void)
{
    memset(s_e, 0, sizeof s_e);
    s_n_ev = 0;
}

int Ent_Patrulha(int id, const float *xz, int n)
{
    Entidade *e = Ent_Pegar(id);
    if (!e || n < 1 || n > ENT_PATRULHA) return 0;
    for (int k = 0; k < n; k++) {
        e->pat[k][0] = xz[2 * k];
        e->pat[k][1] = xz[2 * k + 1];
    }
    e->n_pat = n;
    e->pat_i = 0;
    return 1;
}

int Ent_Hitbox(int id, const char *nome, float dx, float dy, float dz, float raio, float mult)
{
    Entidade *e = Ent_Pegar(id);
    if (!e || e->n_hb >= ENT_HITBOXES) return 0;
    Hitbox *h = &e->hb[e->n_hb++];
    snprintf(h->nome, sizeof h->nome, "%s", nome ? nome : "corpo");
    h->osso = -1;
    h->d[0] = dx;
    h->d[1] = dy;
    h->d[2] = dz;
    h->raio = raio;
    h->mult = mult;
    return 1;
}

static void Estado(Entidade *e, int est)
{
    if (e->estado != est) {
        e->estado_antes = e->estado; /* o clipe de antes some aos poucos (item 52d) */
        e->quadros_antes = e->quadros;
        e->estado = est;
        e->quadros = 0;
    }
}

void Ent_MudarEstado(int id, int est)
{
    Entidade *e = Ent_Pegar(id);
    if (!e || est < EST_PARADO || est > EST_MORTO) return;
    e->estado = est;
    e->quadros = 0;
    e->estado_antes = -1; /* "na hora": a cena manda, sem a troca suave */
}

void Ent_Roteiro(int ligado)
{
    s_roteiro = ligado != 0;
}

int Ent_NoRoteiro(void)
{
    return s_roteiro;
}

void Ent_Dano(int id, int dano)
{
    Entidade *e = Ent_Pegar(id);
    if (!e || e->estado == EST_MORTO || e->tipo == ENT_NPC || e->tipo == ENT_REMOTO || e->tipo == ENT_LUTADOR || e->tipo == ENT_COMPANHEIRO ||
        e->tipo == ENT_MULTIDAO)
        return;
    e->hp -= dano;
    if (e->hp <= 0) {
        e->hp = 0;
        Estado(e, EST_MORTO);
        Evento(id, EV_MORTE, 0);
        return;
    }
    if (e->tipo == ENT_CHEFE) {
        /* os 3 estágios pela vida: 100-67%, 66-34%, 33-0% */
        int est = e->hp * 3 > e->hp_max * 2 ? 1 : (e->hp * 3 > e->hp_max ? 2 : 3);
        if (est != e->estagio) {
            e->estagio = est;
            Evento(id, EV_ESTAGIO, est);
        }
    }
    Estado(e, EST_DANO);
}

/* a posição da hitbox: o deslocamento girado pelo yaw da entidade; presa a um osso do ator, o deslocamento passa antes
 * pela matriz do osso na pose deste momento (o clipe do estado, item 49f) */
/* a conta, com o lugar, o giro, o clipe e o quadro dados (clipe < 0: o do estado da entidade) */
static void PosHitboxEm(const Entidade *e, const Hitbox *h, const float *pos, float yaw, int clipe, float quadro, float *p)
{
    float d[3] = { h->d[0], h->d[1], h->d[2] };
    if (h->osso >= 0 && e->ator >= 0 && Ator_Valido(e->ator) && h->osso < g_AtoresIa[e->ator].p->ossos) {
        static float ossos[PERS_MAX_OSSOS][12] __attribute__((aligned(16)));
        float q;
        int c = Ator_Clipe(e->ator, e->estado, (float)e->quadros * (1.0f / 60.0f), &q);
        if (clipe >= 0) {
            c = clipe; /* o lutador: o clipe e o quadro exatos que o script deu (item 55, E4) */
            q = quadro;
        }
        Ator_Ossos(e->ator, c, q, ossos);
        const float *m = ossos[h->osso];
        d[0] = m[0] * h->d[0] + m[1] * h->d[1] + m[2] * h->d[2] + m[3];
        d[1] = m[4] * h->d[0] + m[5] * h->d[1] + m[6] * h->d[2] + m[7];
        d[2] = m[8] * h->d[0] + m[9] * h->d[1] + m[10] * h->d[2] + m[11];
    }
    float s = sinf(yaw), c = cosf(yaw);
    p[0] = pos[0] + d[0] * c + d[2] * s;
    p[1] = pos[1] + d[1];
    p[2] = pos[2] - d[0] * s + d[2] * c;
}

static void PosHitbox(const Entidade *e, const Hitbox *h, float *p) { PosHitboxEm(e, h, e->pos, e->yaw, e->clipe_fixo, e->quadro_fixo, p); }

int Ent_Ator(int id, int tipo)
{
    Entidade *e = Ent_Pegar(id);
    if (!e || !Ator_Valido(tipo)) return 0;
    e->ator = tipo;
    return 1;
}

int Ent_Paleta(int id, int k)
{
    Entidade *e = Ent_Pegar(id);
    if (!e || e->ator < 0 || k < 0 || k >= PERS_MAX_PALETAS) return 0;
    e->paleta = k;
    return 1;
}

/* o clipe do filme no ator (pelo nome) e o quadro de agora: o mesmo relógio do Filme3d_Quadro do jogador */
static int FilmeComecar(Entidade *e, const PersIa *p, const char *clipe, int quadros, int passo)
{
    if (!p || !clipe || quadros < 1 || passo < 1) return 0;
    for (int k = 0; p->clipes && k < p->clipes_n; k++)
        if (p->clipes[k].nome && strcmp(p->clipes[k].nome, clipe) == 0 && p->clipes[k].quadros == quadros) {
            e->filme_clipe = k;
            e->filme_vs = 0;
            e->filme_passo = passo;
            e->filme_quadros = quadros;
            e->clipe_fixo = k;
            e->quadro_fixo = 0.0f;
            return 1;
        }
    return 0;
}

static void FilmeQuadro(Entidade *e)
{
    if (e->filme_clipe < 0) return;
    e->filme_vs++;
    if (e->filme_vs >= e->filme_quadros * e->filme_passo) { /* acabou: volta ao clipe do estado */
        e->filme_clipe = -1;
        e->clipe_fixo = -1;
        return;
    }
    /* o quadro do filme com a fração entre dois (o Ator_Ossos interpola) */
    e->clipe_fixo = e->filme_clipe;
    e->quadro_fixo = (float)e->filme_vs / (float)e->filme_passo;
}

int Ent_Filme(int id, const char *nome)
{
    if (id < 0 || id >= ENT_MAX || !s_e[id].usado || s_e[id].ator < 0 || s_e[id].ator >= g_AtoresIaCount) return 0;
    const Filme3dIa *f = Filme3d_Achar(nome);
    if (!f) return 0;
    return FilmeComecar(&s_e[id], g_AtoresIa[s_e[id].ator].p, f->clipe, f->quadros, f->passo);
}

int Ent_FilmeTocando(int id) { return id >= 0 && id < ENT_MAX && s_e[id].usado && s_e[id].filme_clipe >= 0; }

int Ent_TesteFilme(char *msg, int max)
{
    /* um ator de mentira com 2 clipes (o 1 é o f3d_teste de 4 quadros) e um filme de 4 quadros a 2 VSyncs por quadro */
    static const PersIaClipe clipes[2] = { { "parado", 10, 1, 0 }, { "f3d_teste", 4, 0, 10 } }; /* nome, quadros, laço, início */
    static PersIa p;
    memset(&p, 0, sizeof p);
    p.clipes = clipes;
    p.clipes_n = 2;
    Entidade e;
    memset(&e, 0, sizeof e);
    e.usado = 1;
    e.clipe_fixo = e.filme_clipe = -1;
    int nao = !FilmeComecar(&e, &p, "f3d_outro", 4, 2) && !FilmeComecar(&e, &p, "f3d_teste", 5, 2);
    int sim = FilmeComecar(&e, &p, "f3d_teste", 4, 2);
    int clipe_ok = e.clipe_fixo == 1, quadros = 0;
    float meio = -1.0f;
    while (e.filme_clipe >= 0 && quadros < 100) {
        FilmeQuadro(&e);
        quadros++;
        if (quadros == 3) meio = e.quadro_fixo; /* 3 VSyncs = 1,5 quadro do filme */
    }
    int voltou = e.clipe_fixo == -1;
    snprintf(msg, (size_t)max, "o filme de 4 quadros a 2 VSyncs no ator: acabou em %d VSyncs (esperado 8), quadro %.2f no 3o VSync (esperado 1.50), clipe %s, voltou ao estado %s; o clipe errado %s",
             quadros, (double)meio, clipe_ok ? "f3d_teste" : "ERRADO", voltou ? "sim" : "NAO", nao ? "recusado" : "ACEITO");
    return nao && sim && clipe_ok && quadros == 8 && meio == 1.5f && voltou;
}

int Ent_HitboxOsso(int id, const char *nome, const char *osso, float dx, float dy, float dz, float raio, float mult)
{
    Entidade *e = Ent_Pegar(id);
    if (!e || e->ator < 0) return 0;
    int o = Ator_Osso(e->ator, osso);
    /* a matriz do quadro leva o espaço de ligação para a pose (no ator parado ela é quase a identidade): o deslocamento
     * vale a partir da junta do osso, como no Ent_PosOsso. Sem somar a junta, a esfera ficava na origem do ator, nos pés
     * (o gate do Mesh Depth, 04/11/2026: "cobre de -323 a 317 mm") */
    const float *j = o >= 0 ? g_AtoresIa[e->ator].p->junta : 0;
    if (j) {
        dx += j[o * 3];
        dy += j[o * 3 + 1];
        dz += j[o * 3 + 2];
    }
    if (o < 0 || !Ent_Hitbox(id, nome, dx, dy, dz, raio, mult)) return 0;
    e->hb[e->n_hb - 1].osso = o;
    return 1;
}

int Ent_PosOsso(int id, int osso, float *p)
{
    const Entidade *e = Ent_Pegar(id);
    if (!e || e->ator < 0 || !Ator_Valido(e->ator) || osso < 0 || osso >= g_AtoresIa[e->ator].p->ossos || !g_AtoresIa[e->ator].p->junta) return 0;
    /* a junta do osso no espaço de ligação: a matriz do quadro leva para a pose (como a hitbox presa ao osso) */
    const float *j = g_AtoresIa[e->ator].p->junta + osso * 3;
    Hitbox h;
    memset(&h, 0, sizeof h);
    h.osso = osso;
    h.d[0] = j[0];
    h.d[1] = j[1];
    h.d[2] = j[2];
    PosHitbox(e, &h, p);
    return 1;
}

int Ent_PosHitbox(int id, int k, float *p)
{
    const Entidade *e = Ent_Pegar(id);
    if (!e || k < 0 || k >= e->n_hb) return 0;
    PosHitbox(e, &e->hb[k], p);
    return 1;
}

int Ent_PosHitboxEm(int id, int k, const float *pos, float yaw, int clipe, float quadro, float *p)
{
    const Entidade *e = Ent_Pegar(id);
    if (!e || k < 0 || k >= e->n_hb) return 0;
    PosHitboxEm(e, &e->hb[k], pos, yaw, clipe, quadro, p);
    return 1;
}

int Ent_Acertar(float x, float y, float z, float raio, int dano, const char **hitbox)
{
    int melhor = -1;
    const Hitbox *mh = 0;
    float melhor_d = 1e30f;
    for (int i = 0; i < ENT_MAX; i++) {
        const Entidade *e = &s_e[i];
        if (!e->usado || e->estado == EST_MORTO) continue;
        for (int k = 0; k < e->n_hb; k++) {
            float p[3];
            PosHitbox(e, &e->hb[k], p);
            float dx = p[0] - x, dy = p[1] - y, dz = p[2] - z, d = sqrtf(dx * dx + dy * dy + dz * dz);
            if (d <= raio + e->hb[k].raio && d < melhor_d) {
                melhor_d = d;
                melhor = i;
                mh = &e->hb[k];
            }
        }
    }
    if (melhor >= 0) {
        Ent_Dano(melhor, (int)((float)dano * mh->mult + 0.5f));
        if (hitbox) *hitbox = mh->nome;
    }
    return melhor;
}

int Ent_Raio(const float *de, const float *dir, float max, int dano, float *dist, const char **hitbox)
{
    int melhor = -1;
    const Hitbox *mh = 0;
    float melhor_t = max;
    for (int i = 0; i < ENT_MAX; i++) {
        const Entidade *e = &s_e[i];
        if (!e->usado || e->estado == EST_MORTO) continue;
        for (int k = 0; k < e->n_hb; k++) {
            float p[3];
            PosHitbox(e, &e->hb[k], p);
            /* a esfera: o ponto do raio mais perto do centro (tca) e a meia corda (thc) */
            float ox = p[0] - de[0], oy = p[1] - de[1], oz = p[2] - de[2];
            float tca = ox * dir[0] + oy * dir[1] + oz * dir[2];
            float fora = ox * ox + oy * oy + oz * oz - tca * tca, r2 = e->hb[k].raio * e->hb[k].raio;
            if (fora > r2) continue;
            float thc = sqrtf(r2 - fora), t = tca - thc;
            if (t < 0.0f) {
                if (tca + thc < 0.0f) continue; /* a esfera toda atrás */
                t = 0.0f;                       /* a origem dentro dela */
            }
            if (t <= melhor_t) {
                melhor_t = t;
                melhor = i;
                mh = &e->hb[k];
            }
        }
    }
    if (melhor < 0) return -1;
    if (dist) *dist = melhor_t;
    if (hitbox) *hitbox = mh->nome;
    if (dano > 0) Ent_Dano(melhor, (int)((float)dano * mh->mult + 0.5f));
    return melhor;
}

/* gira o yaw para olhar para (x, z), até 0,1 rad por quadro (a frente da entidade é +z girado pelo yaw) */
static void Procurar(Entidade *e, float x, float z); /* MV6, perto do Ent_Ouvir */

static void Virar(Entidade *e, float x, float z)
{
    float alvo = atan2f(x - e->pos[0], z - e->pos[2]), d = alvo - e->yaw;
    while (d > 3.14159265f) d -= 6.2831853f;
    while (d < -3.14159265f) d += 6.2831853f;
    float lim = 0.1f * (float)s_passo; /* (U1: com a IA a cada s_passo quadros, o giro do passo inteiro) */
    if (d > lim) d = lim;
    if (d < -lim) d = -lim;
    e->yaw += d;
}

static void Andar(Entidade *e, float dx, float dz)
{
    float v = e->velocidade * (float)s_passo; /* U1 */
    float nx = e->pos[0] + dx * v, nz = e->pos[2] + dz * v;
    if (!Campo_Parede(nx, nz)) {
        e->pos[0] = nx;
        e->pos[2] = nz;
    }
}

#define COMP_RAIO 0.35f   /* o corpo do companheiro no chão (m) */
#define COMP_FOLGA 0.6f   /* volta a andar com o jogador a perto + 0,6 m (não fica parando e andando) */
#define COMP_CORRE 6.0f   /* mais longe que isto, corre (1,6 da velocidade) */

/* o companheiro (09/11): segue o jogador pelo campo de direções, para perto dele e olha para ele; fala com o X */
static void Companheiro(Entidade *e, int i, const float *j, float dx, float dz, float d, int x_novo)
{
    if (x_novo && d < e->alcance + 0.5f) Evento(i, EV_FALAR, 0);
    int anda = d > e->perto + COMP_FOLGA || (e->estado == EST_PERSEGUIR && d > e->perto);
    if (!anda) {
        Estado(e, EST_OLHAR);
        Virar(e, j[0], j[2]);
        return;
    }
    Estado(e, EST_PERSEGUIR);
    float fx, fz;
    if (!Campo_Direcao(e->pos[0], e->pos[2], &fx, &fz)) {
        fx = dx / d;
        fz = dz / d;
    }
    float v = e->velocidade;
    if (d > COMP_CORRE) e->velocidade = v * 1.6f;
    Virar(e, e->pos[0] + fx, e->pos[2] + fz);
    Andar(e, fx, fz);
    e->velocidade = v;
    /* sólido para as outras entidades: sai de dentro de quem estiver colado (sem entrar em parede) */
    for (int k = 0; k < ENT_MAX; k++) {
        const Entidade *o = &s_e[k];
        if (k == i || !o->usado || o->estado == EST_MORTO) continue;
        float ox = e->pos[0] - o->pos[0], oz = e->pos[2] - o->pos[2], od = sqrtf(ox * ox + oz * oz), min = COMP_RAIO * 2.0f;
        if (od >= min || od < 1e-4f) continue;
        float nx = o->pos[0] + ox / od * min, nz = o->pos[2] + oz / od * min;
        if (!Campo_Parede(nx, nz)) {
            e->pos[0] = nx;
            e->pos[2] = nz;
        }
    }
}

int Ent_Empurrar(float *x, float *z, float r)
{
    int empurrou = 0;
    for (int i = 0; i < ENT_MAX; i++) {
        const Entidade *e = &s_e[i];
        if (!e->usado || e->tipo != ENT_COMPANHEIRO) continue;
        float dx = *x - e->pos[0], dz = *z - e->pos[2], d = sqrtf(dx * dx + dz * dz), min = r + COMP_RAIO;
        if (d >= min) continue;
        if (d < 1e-4f) { /* bem no meio: sai pela frente do companheiro */
            dx = sinf(e->yaw);
            dz = cosf(e->yaw);
            d = 1.0f;
        }
        float nx = e->pos[0] + dx / d * min, nz = e->pos[2] + dz / d * min;
        if (Campo_Parede(nx, nz)) continue;
        *x = nx;
        *z = nz;
        empurrou = 1;
    }
    return empurrou;
}

/* E3: as vagas de ataque (entidade.h) */
static int s_vagas[3]; /* [1] de perto, [2] à distância; as duas em 0 = desligado */

void Ent_VagasAtaque(int perto, int longe)
{
    s_vagas[1] = perto > 0 ? perto : 0;
    s_vagas[2] = longe > 0 ? longe : 0;
    if (!s_vagas[1] && !s_vagas[2])
        for (int i = 0; i < ENT_MAX; i++) s_e[i].vaga = 0;
}

/* 1 = a entidade tem (ou acabou de pegar) a vaga do tipo dela */
static int PegarVaga(Entidade *e)
{
    if (e->vaga) return 1;
    if (e->espera > 0) return 0; /* quem acabou de bater espera a recarga fora da disputa */
    int tipo = e->alcance >= ENT_VAGA_LONGE_ALCANCE ? 2 : 1, n = 0;
    for (int i = 0; i < ENT_MAX; i++) n += s_e[i].usado && s_e[i].vaga == tipo;
    if (n >= s_vagas[tipo]) return 0;
    e->vaga = tipo;
    return 1;
}

/* sem vaga: dá a volta no jogador entre ENT_RODEIO_MIN e ENT_RODEIO_MAX, olhando para ele (metade para cada lado) */
static void Rodear(Entidade *e, int i, const float *j, float dx, float dz, float d)
{
    if (e->espera > 0) e->espera -= e->espera < s_passo ? e->espera : s_passo; /* a recarga anda rodeando (senão quem bateu nunca pedia de novo) */
    if (d < 1e-3f) return;
    float rx = dx / d, rz = dz / d, lado = (i & 1) ? 1.0f : -1.0f;
    float tx = -rz * lado, tz = rx * lado; /* a tangente */
    float radial = d < ENT_RODEIO_MIN ? -1.0f : (d > ENT_RODEIO_MAX ? 1.0f : 0.0f);
    float fx = tx + rx * radial, fz = tz + rz * radial, n = sqrtf(fx * fx + fz * fz);
    Estado(e, EST_PERSEGUIR);
    Virar(e, j[0], j[2]);
    Andar(e, fx / n * 0.6f, fz / n * 0.6f); /* rodeia mais devagar que persegue */
}

static float s_longe = ENT_LONGE_PADRAO;

void Ent_Longe(float metros) { s_longe = metros > 0.0f ? metros : 0.0f; }

float Ent_LongeAtual(void) { return s_longe; }

void Ent_Quadro(const float *j, int x_novo)
{
    for (int i = 0; i < ENT_MAX; i++) {
        Entidade *e = &s_e[i];
        if (!e->usado) continue;
        /* P28: longe do jogador, a entidade fica parada (nem o relógio do estado anda) */
        if (e->tipo == ENT_MULTIDAO) {
            /* U2: o lugar de desenho da multidão: o multidao.c já pôs tudo (e o longe esconde o lugar vazio) */
            if (!e->longe) e->quadros++;
            continue;
        }
        if (s_longe > 0.0f && !s_roteiro && e->tipo != ENT_REMOTO && e->tipo != ENT_LUTADOR && e->tipo != ENT_COMPANHEIRO) {
            float lx = j[0] - e->pos[0], lz = j[2] - e->pos[2], lim = e->longe ? s_longe - ENT_LONGE_VOLTA : s_longe;
            e->longe = lx * lx + lz * lz > lim * lim;
            if (e->longe) continue;
        } else
            e->longe = 0;
        if (e->ragdoll) continue; /* F61: o corpo mole não anda nem pensa */
        e->quadros++;
        FilmeQuadro(e); /* DT-330: o filme no ator, no relógio do filme */
        if (e->ator >= 0 && e->clipe_fixo < 0 && Ator_TemSons(e->ator)) { /* F7: os sons nos quadros do clipe do estado */
            float qa, qb;
            int ca = Ator_Clipe(e->ator, e->estado, (float)(e->quadros - 1) * (1.0f / 60.0f), &qa);
            int cb = Ator_Clipe(e->ator, e->estado, (float)e->quadros * (1.0f / 60.0f), &qb);
            Ator_SonsDoQuadro(e->ator, cb, ca == cb && e->quadros > 1 ? qa : -1.0f, qb, e->pos);
        }
        if (s_roteiro || e->tipo == ENT_REMOTO || e->tipo == ENT_LUTADOR) { /* (o outro jogador do online: quem move é a rede; o lutador: lutador.c) */
#ifndef ENT_SEM_RW
            if (e->rw >= 0) {
                Rw_Mover(e->rw, e->pos[0], e->pos[1], e->pos[2]);
                Rw_Girar(e->rw, e->yaw);
            }
#endif
            continue;
        }
        float dx = j[0] - e->pos[0], dz = j[2] - e->pos[2];
        /* U1 (28/11): com as faixas ligadas, a IA de quem está longe roda de tempos em tempos (o relógio do clipe segue
         * todo quadro) e anda o passo inteiro quando roda */
        s_passo = 1;
        if (s_faixas && e->tipo != ENT_COMPANHEIRO) {
            float d2 = dx * dx + dz * dz;
            s_passo = d2 <= ENT_FAIXA1 * ENT_FAIXA1 ? 1 : d2 <= ENT_FAIXA2 * ENT_FAIXA2 ? 4 : d2 <= ENT_FAIXA3 * ENT_FAIXA3 ? 16 : 64;
            if ((s_tick + (unsigned)i) % (unsigned)s_passo) continue;
        }
        s_ia_rodadas++;
        float d = sqrtf(dx * dx + dz * dz);
        /* 07/11 (o porte do PS1): com o jogador escondido, o inimigo só vê a menos de 1 m (combate.c) */
        float visao = e->tipo != ENT_NPC && Combate_Escondido() ? (e->visao < 1.0f ? e->visao : 1.0f) : e->visao;
        /* 07/11 (a percepção): com a linha de visão ligada, a parede entre os olhos (1,6 m) tapa o jogador */
        if (s_linha && e->tipo != ENT_NPC && e->tipo != ENT_COMPANHEIRO && d < visao && d >= e->alcance) {
            float de[3] = { e->pos[0], e->pos[1] + 1.6f, e->pos[2] }, ate[3] = { j[0], j[1] + 1.6f, j[2] };
            if (!s_linha(de, ate)) visao = 0.0f;
        }
        /* MV6: o cone só para achar o jogador (perseguindo, ele não perde de vista por virar); perto, ele sente em volta */
        if (e->cone_ligado && d < visao && d >= e->alcance + 0.5f && e->estado != EST_PERSEGUIR && e->estado != EST_ATACAR
            && e->estado != EST_DANO && dx * sinf(e->yaw) + dz * cosf(e->yaw) < e->cone_cos * d)
            visao = 0.0f;
        /* E3: a vaga volta na morte, no dano e quando o jogador some da visão (já com o cone do MV6) */
        if (e->vaga && (e->estado == EST_MORTO || e->estado == EST_DANO || d >= visao)) e->vaga = 0;
        if (e->tipo == ENT_COMPANHEIRO) {
            Companheiro(e, i, j, dx, dz, d, x_novo);
        } else if (e->tipo == ENT_NPC) {
            if (d < e->visao) {
                Estado(e, EST_OLHAR);
                Virar(e, j[0], j[2]);
                if (x_novo && d < e->alcance + 0.5f) Evento(i, EV_FALAR, 0);
            } else Estado(e, EST_PARADO);
        } else if (e->estado == EST_MORTO) {
            /* fica no chão */
        } else if (e->estado == EST_DANO) {
            if (e->quadros >= 15) Estado(e, d < visao ? EST_PERSEGUIR : EST_PATRULHA);
        } else if (e->fuga > 0.0f && (float)e->hp <= (float)e->hp_max * e->fuga && d > 1e-3f
                   && (e->estado == EST_FUGIR ? d < e->visao * 1.5f : d < visao)) {
            /* MV6: fugir para longe do jogador; a parede na frente, de lado. A fuga vem antes do rodeio do E3 (o ferido
             * foge em vez de rodear) e devolve a vaga de ataque */
            Estado(e, EST_FUGIR);
            e->vaga = 0;
            float fx = -dx / d, fz = -dz / d, v = e->velocidade;
            if (Campo_Parede(e->pos[0] + fx * v, e->pos[2] + fz * v)) {
                float t = fx;
                fx = fz; fz = -t;
                if (Campo_Parede(e->pos[0] + fx * v, e->pos[2] + fz * v)) { fx = -fx; fz = -fz; }
            }
            Virar(e, e->pos[0] + fx, e->pos[2] + fz);
            Andar(e, fx, fz);
        } else if ((s_vagas[1] || s_vagas[2]) && d < visao && d < (e->alcance > ENT_RODEIO_MAX ? e->alcance : ENT_RODEIO_MAX) && !PegarVaga(e)) {
            Rodear(e, i, j, dx, dz, d); /* E3: sem vaga, rodeia */
        } else if (d < e->alcance) {
            Estado(e, EST_ATACAR);
            Virar(e, j[0], j[2]);
            if (e->espera > 0) e->espera -= e->espera < s_passo ? e->espera : s_passo;
            else {
                Evento(i, EV_ATAQUE, e->estagio);
                e->espera = e->recarga;
                e->vaga = 0; /* E3: o golpe acabou; a vaga volta para a disputa */
            }
        } else if (d < visao) {
            Estado(e, EST_PERSEGUIR);
            e->alerta = 0; /* MV6: vendo, o som de antes não vale; guarda onde viu (o procurar, se ele sumir) */
            e->alerta_ponto[0] = j[0];
            e->alerta_ponto[1] = j[2];
            float fx, fz;
            if (!Campo_Direcao(e->pos[0], e->pos[2], &fx, &fz)) {
                fx = dx / d;
                fz = dz / d;
            }
            Virar(e, e->pos[0] + fx, e->pos[2] + fz);
            Andar(e, fx, fz);
        } else if (e->estado == EST_PERSEGUIR && e->alerta == 0) {
            /* MV6: o jogador sumiu da vista: procurar onde ele foi visto pela última vez */
            Procurar(e, e->alerta_ponto[0], e->alerta_ponto[1]);
            Estado(e, EST_PROCURAR);
        } else if (e->alerta > 0) {
            /* 07/11 (a percepção) e MV6 (procurar): vai até o ponto pelo caminho, olhando em volta quando chega */
            e->alerta -= e->alerta < s_passo ? e->alerta : s_passo;
            float px = e->alerta_ponto[0] - e->pos[0], pz = e->alerta_ponto[1] - e->pos[2], pd = sqrtf(px * px + pz * pz);
            if (pd < 0.3f) {
                Estado(e, EST_OLHAR);
                if (e->alerta > 180) e->alerta = 180;
            } else {
                Estado(e, EST_PROCURAR);
                float ax = e->alerta_ponto[0], az = e->alerta_ponto[1];
                while (e->rota_i < e->n_rota) {
                    float rx = e->rota[e->rota_i][0] - e->pos[0], rz = e->rota[e->rota_i][1] - e->pos[2];
                    /* o canto só conta em cima dele (um passo): antes, a diagonal até o próximo cortaria a quina */
                    if (rx * rx + rz * rz > e->velocidade * e->velocidade * 1.01f || e->rota_i == e->n_rota - 1) break;
                    e->rota_i++;
                }
                /* o caminho cortado (mais cantos que ENT_ROTA): no último canto, pede o resto */
                if (e->n_rota == ENT_ROTA && e->rota_i == ENT_ROTA - 1) {
                    float rx = e->rota[e->rota_i][0] - e->pos[0], rz = e->rota[e->rota_i][1] - e->pos[2];
                    if (rx * rx + rz * rz <= e->velocidade * e->velocidade * 1.01f) {
                        e->n_rota = Campo_Caminho(e->pos[0], e->pos[2], ax, az, e->rota, ENT_ROTA, 2048);
                        e->rota_i = 0;
                    }
                }
                if (e->rota_i < e->n_rota) { ax = e->rota[e->rota_i][0]; az = e->rota[e->rota_i][1]; }
                float qx = ax - e->pos[0], qz = az - e->pos[2], qd = sqrtf(qx * qx + qz * qz);
                Virar(e, ax, az);
                if (qd > 1e-4f) Andar(e, qx / qd, qz / qd);
            }
        } else {
            Estado(e, EST_PATRULHA);
            if (e->n_pat > 0) {
                float px = e->pat[e->pat_i][0] - e->pos[0], pz = e->pat[e->pat_i][1] - e->pos[2], pd = sqrtf(px * px + pz * pz);
                if (pd < 0.2f) e->pat_i = (e->pat_i + 1) % e->n_pat;
                else if (s_passo > 1 && pd <= e->velocidade * (float)s_passo) {
                    /* U1: o passo grande chega no ponto: para nele (sem passar) e segue para o próximo */
                    e->pos[0] = e->pat[e->pat_i][0];
                    e->pos[2] = e->pat[e->pat_i][1];
                    e->pat_i = (e->pat_i + 1) % e->n_pat;
                } else {
                    Virar(e, e->pat[e->pat_i][0], e->pat[e->pat_i][1]);
                    Andar(e, px / pd, pz / pd);
                }
            }
        }
#ifndef ENT_SEM_RW
        if (e->rw >= 0) {
            Rw_Mover(e->rw, e->pos[0], e->pos[1], e->pos[2]);
            Rw_Girar(e->rw, e->yaw);
        }
#endif
    }
    s_passo = 1;
    s_tick++;
}

void Ent_LinhaDeVisao(int (*livre)(const float *de, const float *ate)) { s_linha = livre; }

/* MV6: vai procurar em (x, z), pelo caminho da grade (sem caminho, em linha reta como antes) */
static void Procurar(Entidade *e, float x, float z)
{
    e->alerta = 600; /* no máximo 10 s indo até o ponto */
    e->alerta_ponto[0] = x;
    e->alerta_ponto[1] = z;
    e->n_rota = Campo_Caminho(e->pos[0], e->pos[2], x, z, e->rota, ENT_ROTA, 2048);
    e->rota_i = 0;
}

int Ent_Ouvir(float x, float z, float raio)
{
    int n = 0;
    for (int i = 0; i < ENT_MAX; i++) {
        Entidade *e = &s_e[i];
        if (!e->usado || (e->tipo != ENT_MOB && e->tipo != ENT_CHEFE) || e->estado == EST_MORTO) continue;
        float dx = x - e->pos[0], dz = z - e->pos[2];
        if (dx * dx + dz * dz > raio * raio) continue;
        Procurar(e, x, z);
        n++;
    }
    return n;
}

void Ent_Cone(int id, float graus)
{
    Entidade *e = Ent_Pegar(id);
    if (!e) return;
    e->cone_ligado = graus > 0.0f && graus < 360.0f;
    e->cone_cos = cosf(graus * 0.5f * (3.14159265f / 180.0f));
}

void Ent_Fuga(int id, float fracao)
{
    Entidade *e = Ent_Pegar(id);
    if (e) e->fuga = fracao > 0.0f ? fracao : 0.0f;
}

float Ent_DistanciaInimigo(const float *j)
{
    float melhor = 1e9f;
    for (int i = 0; i < ENT_MAX; i++) {
        const Entidade *e = &s_e[i];
        if (!e->usado || (e->tipo != ENT_MOB && e->tipo != ENT_CHEFE) || e->estado == EST_MORTO) continue;
        float dx = j[0] - e->pos[0], dz = j[2] - e->pos[2], d = sqrtf(dx * dx + dz * dz);
        if (d < melhor) melhor = d;
    }
    return melhor;
}

int Ent_TesteFaixas(char *msg, int max)
{
    int roteiro = s_roteiro, faixas = s_faixas;
    float longe = s_longe;
    int (*linha)(const float *, const float *) = s_linha;
    s_roteiro = 0;
    s_longe = 0.0f;
    s_linha = 0;
    static const float j[3] = { 600.0f, 0.0f, 600.0f }, dist[4] = { 5.0f, 30.0f, 80.0f, 150.0f };
    float fim[2][4][2];
    unsigned rodadas[2] = { 0, 0 };
    int n = 0;
    EntEvento ev[ENT_EVENTOS];
    for (int modo = 0; modo < 2; modo++) {
        Ent_IaFaixas(modo);
        int id[4];
        n = 0;
        for (int k = 0; k < 4; k++) {
            /* a patrulha de 0 a 10 m em z, na distância k do jogador (em x); visão curta: só patrulha */
            id[k] = Ent_Criar(ENT_MOB, j[0] + dist[k], 0.0f, j[2], -1);
            if (id[k] < 0) continue;
            n++;
            s_e[id[k]].visao = 1.0f;
            const float pat[4] = { j[0] + dist[k], j[2], j[0] + dist[k], j[2] + 10.0f };
            Ent_Patrulha(id[k], pat, 2);
        }
        unsigned r0 = s_ia_rodadas;
        for (int q = 0; q < 256; q++) {
            Ent_Quadro(j, 0);
            Ent_Eventos(ev, ENT_EVENTOS);
        }
        rodadas[modo] = s_ia_rodadas - r0;
        for (int k = 0; k < 4; k++) {
            fim[modo][k][0] = id[k] >= 0 ? s_e[id[k]].pos[0] : 0.0f;
            fim[modo][k][1] = id[k] >= 0 ? s_e[id[k]].pos[2] : 0.0f;
            if (id[k] >= 0) Ent_Apagar(id[k]);
        }
    }
    s_faixas = faixas;
    s_roteiro = roteiro;
    s_longe = longe;
    s_linha = linha;
    float pior = 0.0f;
    for (int k = 0; k < 4; k++) {
        float ex = fim[0][k][0] - fim[1][k][0], ez = fim[0][k][1] - fim[1][k][1], d = sqrtf(ex * ex + ez * ez);
        if (d > pior) pior = d;
    }
    /* o passo maior (64 quadros a 0,05 m) anda 3,2 m de uma vez: as posições batem até ele */
    snprintf(msg, (size_t)max, "4 inimigos patrulhando a 5, 30, 80 e 150 m por 256 quadros: a IA rodou %u vezes sem as faixas e %u com; a maior diferenca de posicao %.2f m (ate um passo de 64 quadros)",
             rodadas[0], rodadas[1], (double)pior);
    return n == 4 && rodadas[1] * 2 < rodadas[0] && pior <= 64.0f * 0.05f + 0.1f;
}

int Ent_TesteVagas(char *msg, int max)
{
    int roteiro = s_roteiro, vp = s_vagas[1], vl = s_vagas[2];
    float longe = s_longe;
    s_roteiro = 0;
    s_longe = 0.0f;
    Ent_VagasAtaque(1, 0);
    /* longe da origem: fora do campo de direção, das caixas e da linha de visão do mundo de teste (perto da origem
     * elas seguram os inimigos) */
    int (*linha)(const float *, const float *) = s_linha;
    s_linha = 0;
    static const float j[3] = { 300.0f, 0.0f, 300.0f };
    int id[4], n = 0;
    for (int k = 0; k < 4; k++) {
        float a = (float)k * 1.5707963f;
        id[k] = Ent_Criar(ENT_MOB, j[0] + 6.0f * sinf(a), 0.0f, j[2] + 6.0f * cosf(a), -1);
        if (id[k] >= 0) {
            s_e[id[k]].alcance = 1.2f;
            s_e[id[k]].visao = 10.0f;
            s_e[id[k]].recarga = 30;
            n++;
        }
    }
    EntEvento ev[ENT_EVENTOS];
    int juntos = 0, fora_faixa = 0, amostras = 0, atacou[4] = { 0, 0, 0, 0 }, morto = -1, passou = 0, sem[4] = { 0, 0, 0, 0 };
    for (int q = 0; q < 900 && n == 4; q++) {
        Ent_Quadro(j, 0);
        Ent_Eventos(ev, ENT_EVENTOS); /* (a fila de eventos não enche) */
        int atacando = 0, com_vaga = 0;
        for (int k = 0; k < 4; k++) {
            const Entidade *e = &s_e[id[k]];
            if (e->estado == EST_MORTO) continue;
            /* o golpe devolve a vaga no mesmo quadro: quem está no ATACAR bateu agora; quem tem a vaga vai bater */
            com_vaga += e->vaga == 1;
            if (e->estado == EST_ATACAR) {
                atacando++;
                atacou[k] = 1;
                if (morto >= 0) passou = 1;
            }
            sem[k] = e->vaga ? 0 : sem[k] + 1;
            /* do quadro 200 em diante, quem está há 2 s sem vaga e fora da recarga rodeia na faixa (com 0,3 m de folga) */
            if (q >= 200 && sem[k] > 120 && e->espera == 0) {
                float ex = e->pos[0] - j[0], ez = e->pos[2] - j[2], d = sqrtf(ex * ex + ez * ez);
                amostras++;
                fora_faixa += d < ENT_RODEIO_MIN - 0.3f || d > ENT_RODEIO_MAX + 0.3f;
            }
        }
        if (atacando > juntos) juntos = atacando;
        if (com_vaga > juntos) juntos = com_vaga;
        /* do quadro 500 em diante, o primeiro que estiver com a vaga morre: ela tem de passar a outro */
        if (q >= 500 && morto < 0)
            for (int k = 0; k < 4 && morto < 0; k++)
                if (s_e[id[k]].vaga) {
                    morto = k;
                    s_e[id[k]].estado = EST_MORTO;
                    s_e[id[k]].hp = 0;
                }
    }
    int quem = atacou[0] + atacou[1] + atacou[2] + atacou[3];
    for (int k = 0; k < 4; k++)
        if (id[k] >= 0) Ent_Apagar(id[k]);
    Ent_VagasAtaque(vp, vl);
    s_linha = linha;
    s_roteiro = roteiro;
    s_longe = longe;
    snprintf(msg, (size_t)max, "4 inimigos, 1 vaga de perto: no maximo %d atacando junto, %d inimigos atacaram na vez deles; rodeando fora da faixa de %.1f a %.1f m: %d de %d amostras; a vaga %s quando o que batia morreu",
             juntos, quem, (double)ENT_RODEIO_MIN, (double)ENT_RODEIO_MAX, fora_faixa, amostras, passou ? "passou a outro" : "NAO PASSOU");
    return n == 4 && juntos == 1 && quem >= 3 && morto >= 0 && passou && amostras > 0 && fora_faixa * 20 <= amostras;
}

int Ent_TesteLonge(char *msg, int max)
{
    float antes = s_longe;
    int roteiro = s_roteiro;
    s_roteiro = 0;
    Ent_Longe(ENT_LONGE_PADRAO);
    int id = Ent_Criar(ENT_MOB, ENT_LONGE_PADRAO + 10.0f, 0.0f, 0.0f, -1);
    if (id < 0) {
        snprintf(msg, (size_t)max, "sem lugar para a entidade de teste");
        s_longe = antes;
        s_roteiro = roteiro;
        return 0;
    }
    Entidade *e = &s_e[id];
    static const float j[3] = { 0.0f, 0.0f, 0.0f };
    /* longe: 30 quadros sem o relógio andar */
    for (int k = 0; k < 30; k++) Ent_Quadro(j, 0);
    int parada = e->longe && e->quadros == 0;
    /* dentro do limite, mas na folga (1 m para dentro): segue parada; 3 m para dentro: volta */
    e->pos[0] = ENT_LONGE_PADRAO - 1.0f;
    Ent_Quadro(j, 0);
    int folga = e->longe && e->quadros == 0;
    e->pos[0] = ENT_LONGE_PADRAO - 3.0f;
    for (int k = 0; k < 10; k++) Ent_Quadro(j, 0);
    int voltou = !e->longe && e->quadros > 0;
    /* saindo de novo: passa do limite e para */
    e->pos[0] = ENT_LONGE_PADRAO + 0.5f;
    Ent_Quadro(j, 0);
    int q = e->quadros;
    Ent_Quadro(j, 0);
    int saiu = e->longe && e->quadros == q;
    /* desligado (0): processa a qualquer distância */
    Ent_Longe(0.0f);
    e->pos[0] = 500.0f;
    Ent_Quadro(j, 0);
    int desligado = !e->longe;
    Ent_Apagar(id);
    s_longe = antes;
    s_roteiro = roteiro;
    snprintf(msg, (size_t)max, "o limite de %.0f m: a %.0f m parada %s, na folga (%.0f m) %s, a %.0f m %s, saindo %s; desligado %s",
             (double)ENT_LONGE_PADRAO, (double)(ENT_LONGE_PADRAO + 10.0f), parada ? "sim" : "NAO", (double)(ENT_LONGE_PADRAO - 1.0f),
             folga ? "segue parada" : "VOLTOU", (double)(ENT_LONGE_PADRAO - 3.0f), voltou ? "volta" : "NAO VOLTA", saiu ? "para" : "NAO PARA",
             desligado ? "processa" : "PARADA");
    return parada && folga && voltou && saiu && desligado;
}

int Ent_Perseguindo(void)
{
    if (s_roteiro) return 0;
    int n = 0;
    for (int i = 0; i < ENT_MAX; i++) {
        const Entidade *e = &s_e[i];
        n += e->usado && !e->longe && e->tipo != ENT_NPC && e->tipo != ENT_REMOTO && e->tipo != ENT_LUTADOR && e->tipo != ENT_COMPANHEIRO && e->tipo != ENT_MULTIDAO &&
             (e->estado == EST_PERSEGUIR || e->estado == EST_ATACAR || e->estado == EST_DANO);
    }
    return n;
}

int Ent_Eventos(EntEvento *ev, int max)
{
    int n = s_n_ev < max ? s_n_ev : max;
    memcpy(ev, s_ev, sizeof(EntEvento) * (size_t)n);
    s_n_ev = 0;
    return n;
}

const char *Ent_NomeEvento(int ev)
{
    static const char *const n[] = { "falar", "ataque", "morte", "estagio" };
    return ev >= 0 && ev <= EV_ESTAGIO ? n[ev] : "?";
}

const char *Ent_NomeEstado(int est)
{
    static const char *const n[] = { "parado", "olhar", "patrulha", "perseguir", "atacar", "dano", "morto", "fugir", "procurar" };
    return est >= 0 && est <= EST_PROCURAR ? n[est] : "?";
}

static int s_teste_parede; /* a parede de mentira do AISENSETEST */
static int LinhaTeste(const float *de, const float *ate)
{
    (void)de;
    (void)ate;
    return !s_teste_parede;
}

int Ent_TestePercepcao(char *msg, int max)
{
    int (*antes)(const float *, const float *) = s_linha;
    Ent_Limpar();
    int a = Ent_Criar(ENT_MOB, 0.0f, 0.0f, 0.0f, -1);
    float j[3] = { 5.0f, 0.0f, 0.0f };
    Ent_LinhaDeVisao(LinhaTeste);
    s_teste_parede = 1;
    for (int q = 0; q < 10; q++) Ent_Quadro(j, 0);
    int tapado = Ent_Pegar(a)->estado == EST_PATRULHA;
    s_teste_parede = 0;
    for (int q = 0; q < 10; q++) Ent_Quadro(j, 0);
    int viu = Ent_Pegar(a)->estado == EST_PERSEGUIR;
    /* o som: um perto (ouve e vai) e um longe (não ouve), com o jogador fora da visão */
    Ent_Limpar();
    int perto = Ent_Criar(ENT_MOB, 0.0f, 0.0f, 0.0f, -1), longe = Ent_Criar(ENT_MOB, 40.0f, 0.0f, 40.0f, -1);
    float jl[3] = { 100.0f, 0.0f, 100.0f };
    int ouviram = Ent_Ouvir(3.0f, 0.0f, 10.0f);
    for (int q = 0; q < 30; q++) Ent_Quadro(jl, 0);
    float xp = Ent_Pegar(perto)->pos[0], xl = Ent_Pegar(longe)->pos[0];
    int foi = xp > 1.0f && xl == 40.0f && ouviram == 1;
    Ent_Limpar();
    Ent_LinhaDeVisao(antes);
    int ok = tapado && viu && foi;
    if (msg) snprintf(msg, (size_t)max, "parede tapou %d, sem parede perseguiu %d; o som ouvido por %d (andou ate x=%.0f cm; o longe ficou em %.0f m)%s", tapado, viu,
                      ouviram, (double)(xp * 100.0f), (double)xl, ok ? "" : " falhou");
    return ok;
}

/* a copia das entidades que os autotestes guardam e devolvem: uma so para todos (09/11: uma copia por teste
 * apertou a memoria do disco do Farol e o INTRO e o TEXGS falharam no Play!) */
static Entidade guarda[ENT_MAX];

int Ent_TesteCompanheiro(char *msg, int max)
{
    memcpy(guarda, s_e, sizeof s_e);
    int roteiro = s_roteiro;
    s_roteiro = 0;
    Ent_Limpar();
    /* a parede com a passagem do CAMPOTEST: o companheiro atrás dela, o jogador do outro lado */
    Campo_Area(-8.0f, -8.0f, 16.0f);
    const float mn[1][3] = { { -8.0f, 0.0f, -0.3f } }, mx[1][3] = { { 6.0f, 2.0f, 0.3f } };
    Campo_Paredes(mn, mx, 1, 0.0f, 1.8f);
    int c = Ent_Criar(ENT_COMPANHEIRO, 0, 0, -5, -1);
    Entidade *e = &s_e[c];
    float jog[3] = { 0, 0, 5 };
    Campo_Calcular(jog[0], jog[2]);
    int q = 0, na_parede = 0, perseguiu = 0;
    for (; q < 1500; q++) {
        Ent_Quadro(jog, 0);
        na_parede |= Campo_Parede(e->pos[0], e->pos[2]);
        perseguiu |= Ent_Perseguindo();
        float dx = jog[0] - e->pos[0], dz = jog[2] - e->pos[2];
        if (e->estado == EST_OLHAR && dx * dx + dz * dz < 4.0f) break;
    }
    float dx = jog[0] - e->pos[0], dz = jog[2] - e->pos[2], d1 = sqrtf(dx * dx + dz * dz);
    int chegou = q < 1500 && !na_parede && d1 <= e->perto + 0.1f;
    /* parado: 60 quadros sem andar (não fica tremendo na borda) */
    float px = e->pos[0], pz = e->pos[2];
    for (int k = 0; k < 60; k++) Ent_Quadro(jog, 0);
    int ficou = fabsf(e->pos[0] - px) < 1e-4f && fabsf(e->pos[2] - pz) < 1e-4f && e->estado == EST_OLHAR;
    /* o jogador vai para o canto aberto (mais de 6 m): o companheiro corre atrás e para de novo perto */
    jog[0] = -7.5f;
    jog[2] = 7.5f;
    Campo_Calcular(jog[0], jog[2]);
    float antes[2] = { e->pos[0], e->pos[2] };
    Ent_Quadro(jog, 0);
    float passo = sqrtf((e->pos[0] - antes[0]) * (e->pos[0] - antes[0]) + (e->pos[2] - antes[1]) * (e->pos[2] - antes[1]));
    int correu = passo > e->velocidade * 1.5f;
    for (int k = 0; k < 600 && e->estado != EST_OLHAR; k++) Ent_Quadro(jog, 0);
    dx = jog[0] - e->pos[0];
    dz = jog[2] - e->pos[2];
    float d2 = sqrtf(dx * dx + dz * dz);
    int seguiu = e->estado == EST_OLHAR && d2 <= e->perto + 0.1f;
    /* sólido: o jogador (raio 0,3) dentro do companheiro sai para fora */
    float jx = e->pos[0] + 0.1f, jz = e->pos[2];
    int emp = Ent_Empurrar(&jx, &jz, 0.3f);
    float de = sqrtf((jx - e->pos[0]) * (jx - e->pos[0]) + (jz - e->pos[2]) * (jz - e->pos[2]));
    int solido = emp && de >= 0.3f + COMP_RAIO - 1e-3f;
    /* o golpe não acerta (sem hitbox de dano) e o dano não tira vida */
    Ent_Hitbox(c, "corpo", 0, 1, 0, 0.5f, 1.0f);
    int hp = e->hp;
    Ent_Dano(c, 50);
    int sem_dano = e->hp == hp && e->estado != EST_MORTO;
    EntEvento ev[ENT_EVENTOS];
    Ent_Eventos(ev, ENT_EVENTOS);
    int ok = chegou && ficou && correu && seguiu && solido && sem_dano && !perseguiu;
    if (msg)
        snprintf(msg, (size_t)max, "chegou pela passagem em %d quadros a %.2f m (parede %d) e parou; correu (%.3f m no quadro) e seguiu ate %.2f m; o jogador "
                 "dentro saiu a %.2f m; dano %s; combate %d%s",
                 q, (double)d1, na_parede, (double)passo, (double)d2, (double)de, sem_dano ? "ignorado" : "LEVOU", perseguiu, ok ? "" : " falhou");
    Campo_Area(-16.0f, -16.0f, 32.0f);
    memcpy(s_e, guarda, sizeof s_e);
    s_roteiro = roteiro;
    return ok;
}

int Ent_Teste(char *msg, int max)
{
    memcpy(guarda, s_e, sizeof s_e);
    Ent_Limpar();
    int erros = 0;
    EntEvento ev[ENT_EVENTOS];
    /* o NPC em (0, 0, 0), o jogador a 2 m em +x: vira para ele (yaw = pi/2) e o X perto dele fala */
    int npc = Ent_Criar(ENT_NPC, 0, 0, 0, -1);
    float j[3] = { 1.6f, 0, 0 };
    for (int q = 0; q < 30; q++) Ent_Quadro(j, 0);
    float yaw_npc = s_e[npc].yaw;
    erros += fabsf(yaw_npc - 1.5707963f) > 0.01f || s_e[npc].estado != EST_OLHAR;
    Ent_Quadro(j, 1);
    int n = Ent_Eventos(ev, ENT_EVENTOS);
    erros += n != 1 || ev[0].tipo != EV_FALAR || ev[0].id != npc;
    Ent_Apagar(npc);
    /* o mob atrás da parede com a passagem (a do CAMPOTEST): patrulha longe, vê o jogador, persegue pela passagem e ataca */
    Campo_Area(-8.0f, -8.0f, 16.0f);
    const float mn[1][3] = { { -8.0f, 0.0f, -0.3f } }, mx[1][3] = { { 6.0f, 2.0f, 0.3f } };
    Campo_Paredes(mn, mx, 1, 0.0f, 1.8f);
    int mob = Ent_Criar(ENT_MOB, 0, 0, -5, -1);
    const float pat[4] = { -3, -5, 3, -5 };
    Ent_Patrulha(mob, pat, 2);
    float longe[3] = { 0, 0, 50 };
    for (int q = 0; q < 100; q++) Ent_Quadro(longe, 0);
    int patrulhou = s_e[mob].estado == EST_PATRULHA && s_e[mob].pos[0] != 0.0f;
    erros += !patrulhou || Ent_Perseguindo() != 0; /* patrulhando não conta para a música de combate (item 50g) */
    s_e[mob].visao = 30.0f;
    float jog[3] = { 0, 0, 5 };
    Campo_Calcular(jog[0], jog[2]);
    int ataques = 0, quadros = 0, passou_parede = 0;
    for (; quadros < 1200; quadros++) {
        Ent_Quadro(jog, 0);
        if (Campo_Parede(s_e[mob].pos[0], s_e[mob].pos[2])) passou_parede = 1;
        n = Ent_Eventos(ev, ENT_EVENTOS);
        for (int k = 0; k < n; k++) ataques += ev[k].tipo == EV_ATAQUE;
        if (ataques >= 2) break;
    }
    erros += ataques < 2 || passou_parede || s_e[mob].estado != EST_ATACAR || Ent_Perseguindo() != 1;
    /* o dano: atordoado; a morte com o evento */
    Ent_Hitbox(mob, "corpo", 0, 1, 0, 0.6f, 1.0f);
    const char *hb = 0;
    float alvo[3];
    PosHitbox(&s_e[mob], &s_e[mob].hb[0], alvo);
    int acertou = Ent_Acertar(alvo[0] + 0.5f, alvo[1], alvo[2], 0.3f, 10, &hb);
    erros += acertou != mob || s_e[mob].estado != EST_DANO || s_e[mob].hp != 20 || !hb || strcmp(hb, "corpo") != 0;
    Ent_Dano(mob, 50);
    n = Ent_Eventos(ev, ENT_EVENTOS);
    erros += s_e[mob].estado != EST_MORTO || n != 1 || ev[0].tipo != EV_MORTE || Ent_Perseguindo() != 0;
    erros += Ent_Acertar(alvo[0], alvo[1], alvo[2], 0.3f, 10, 0) != -1; /* morto não leva mais */
    /* o chefe: o ponto fraco (a cabeça, dano x 3) e os 3 estágios */
    int chefe = Ent_Criar(ENT_CHEFE, 20, 0, 20, -1);
    Ent_Hitbox(chefe, "corpo", 0, 1, 0, 1.0f, 1.0f);
    Ent_Hitbox(chefe, "cabeca", 0, 2.5f, 0.3f, 0.4f, 3.0f);
    float cab[3];
    PosHitbox(&s_e[chefe], &s_e[chefe].hb[1], cab);
    Ent_Acertar(cab[0], cab[1], cab[2], 0.1f, 40, &hb); /* 120 de 300: 180 (60%) -> estágio 2 */
    int hp_cab = s_e[chefe].hp;
    int est2 = s_e[chefe].estagio;
    Ent_Dano(chefe, 90); /* 90 (30%) -> estágio 3 */
    n = Ent_Eventos(ev, ENT_EVENTOS);
    int estagios = 0;
    for (int k = 0; k < n; k++) estagios += ev[k].tipo == EV_ESTAGIO;
    erros += hp_cab != 180 || strcmp(hb, "cabeca") != 0 || est2 != 2 || s_e[chefe].estagio != 3 || estagios != 2;
    Campo_Area(-16.0f, -16.0f, 32.0f);
    memcpy(s_e, guarda, sizeof s_e);
    snprintf(msg, (size_t)max, "NPC virou para o jogador (yaw %.3f) e falou com o X; o mob patrulhou, perseguiu pela passagem da parede e atacou em %d quadros (%d ataques, sem entrar na parede), atordoou e morreu; o chefe levou 120 na cabeca (x3) e passou pelos estagios 2 e 3",
             (double)yaw_npc, quadros, ataques);
    return erros == 0;
}

int Ent_TesteIa(char *msg, int max)
{
    memcpy(guarda, s_e, sizeof s_e);
    int roteiro = s_roteiro;
    int (*linha)(const float *, const float *) = s_linha;
    float limite = s_longe; /* o jogador "sumido" fica a mais de 48 m: sem o limite do P28 */
    s_roteiro = 0;
    s_linha = 0;
    s_longe = 0.0f;
    Ent_Limpar();
    Campo_Area(-8.0f, -8.0f, 16.0f);
    float longe[3] = { 100.0f, 0.0f, 100.0f };
    /* 1. o cone de 90 graus olhando para +z: de costas não vê, de frente vê */
    int m = Ent_Criar(ENT_MOB, 0, 0, 0, -1);
    Ent_Cone(m, 90.0f);
    float atras[3] = { 0, 0, -5 }, frente[3] = { 0, 0, 5 };
    for (int q = 0; q < 10; q++) Ent_Quadro(atras, 0);
    int costas = s_e[m].estado;
    for (int q = 0; q < 10; q++) Ent_Quadro(frente, 0);
    int ok1 = costas == EST_PATRULHA && s_e[m].estado == EST_PERSEGUIR;
    /* 2. procurar: o jogador some da vista; ele vai até onde o viu e olha em volta */
    float visto[2] = { frente[0], frente[2] };
    Ent_Quadro(longe, 0);
    int procura = s_e[m].estado == EST_PROCURAR;
    int q2 = 0;
    for (; q2 < 600 && s_e[m].estado != EST_OLHAR; q2++) Ent_Quadro(longe, 0);
    float fx = s_e[m].pos[0] - visto[0], fz = s_e[m].pos[2] - visto[1], falta = sqrtf(fx * fx + fz * fz);
    int ok2 = procura && s_e[m].estado == EST_OLHAR && falta < 0.3f;
    /* 3. fugir: com um terço da vida e a fuga na metade, ele corre para longe do jogador */
    Ent_Limpar();
    m = Ent_Criar(ENT_MOB, 0, 0, 0, -1);
    Ent_Fuga(m, 0.5f);
    s_e[m].hp = 10;
    float j3[3] = { 2.0f, 0.0f, 0.0f };
    for (int q = 0; q < 60; q++) Ent_Quadro(j3, 0);
    float x3 = s_e[m].pos[0];
    int ok3 = s_e[m].estado == EST_FUGIR && x3 < -2.5f;
    /* 4. o som do outro lado de uma parede com a passagem em cima (z > 4): ele vai pelo caminho, sem entrar na parede */
    Ent_Limpar();
    const float mn[1][3] = { { -0.5f, 0.0f, -8.0f } }, mx[1][3] = { { 0.5f, 2.0f, 4.0f } };
    Campo_Paredes(mn, mx, 1, 0.0f, 1.8f);
    m = Ent_Criar(ENT_MOB, -3, 0, 0, -1);
    Ent_Ouvir(3.0f, 0.0f, 10.0f);
    int cantos = s_e[m].n_rota, na_parede = 0, q4 = 0;
    for (; q4 < 600 && s_e[m].estado != EST_OLHAR; q4++) {
        Ent_Quadro(longe, 0);
        na_parede |= Campo_Parede(s_e[m].pos[0], s_e[m].pos[2]);
    }
    fx = s_e[m].pos[0] - 3.0f;
    fz = s_e[m].pos[2];
    float falta4 = sqrtf(fx * fx + fz * fz);
    int ok4 = cantos >= 2 && !na_parede && s_e[m].estado == EST_OLHAR && falta4 < 0.3f;
    Ent_Limpar();
    Campo_Area(-16.0f, -16.0f, 32.0f);
    memcpy(s_e, guarda, sizeof s_e);
    s_roteiro = roteiro;
    s_linha = linha;
    s_longe = limite;
    snprintf(msg, (size_t)max,
             "cone de 90: de costas %s, de frente %s %s; sumiu da vista: procurar=%d, chegou a %.2f m de onde o viu em %d quadros %s;"
             " fugir: %s, foi a x=%.2f %s; o som atras da parede: %d cantos, entrou na parede=%d, chegou a %.2f m em %d quadros %s",
             Ent_NomeEstado(costas), ok1 ? "perseguiu" : "NAO perseguiu", ok1 ? "ok" : "NAO", procura, (double)falta, q2,
             ok2 ? "ok" : "NAO", ok3 ? "fugiu" : "NAO fugiu", (double)x3, ok3 ? "ok" : "NAO", cantos, na_parede, (double)falta4, q4,
             ok4 ? "ok" : "NAO");
    return ok1 && ok2 && ok3 && ok4;
}

/* RAIOENTTEST (RV2): o tiro contra as hitboxes: a cabeça (0,15 m, x3) a 1,6 m e o corpo (0,35 m) a 1,0 m de um mob a 5 m */
int Ent_TesteRaio(char *msg, int max)
{
    memcpy(guarda, s_e, sizeof s_e);
    Ent_Limpar();
    int erros = 0;
    int mob = Ent_Criar(ENT_MOB, 0, 0, -5, -1), atras = Ent_Criar(ENT_MOB, 0, 0, -9, -1);
    Ent_Hitbox(mob, "corpo", 0, 1.0f, 0, 0.35f, 1.0f);
    Ent_Hitbox(mob, "cabeca", 0, 1.6f, 0, 0.15f, 3.0f);
    Ent_Hitbox(atras, "corpo", 0, 1.0f, 0, 0.35f, 1.0f);
    const float frente[3] = { 0, 0, -1 };
    const float na_cabeca[3] = { 0, 1.6f, 0 }, no_corpo[3] = { 0, 1.0f, 0 }, ao_lado[3] = { 1.0f, 1.0f, 0 }, dentro[3] = { 0, 1.0f, -5.1f };
    const char *hb = "";
    float d_cab = -1.0f, d_corpo = -1.0f, d = -1.0f;
    /* só olhando (dano 0): a cabeça a 4,85 m, o corpo a 4,65 m, e a vida igual */
    int e_cab = Ent_Raio(na_cabeca, frente, 30.0f, 0, &d_cab, &hb);
    erros += e_cab != mob || strcmp(hb, "cabeca") != 0 || fabsf(d_cab - 4.85f) > 1e-3f || s_e[mob].hp != 30;
    int e_corpo = Ent_Raio(no_corpo, frente, 30.0f, 0, &d_corpo, &hb);
    erros += e_corpo != mob || strcmp(hb, "corpo") != 0 || fabsf(d_corpo - 4.65f) > 1e-3f;
    /* ao lado não acerta; curto demais não chega; de costas não acerta; de dentro da esfera vale a distância 0 */
    const float costas[3] = { 0, 0, 1 };
    erros += Ent_Raio(ao_lado, frente, 30.0f, 0, 0, 0) != -1 || Ent_Raio(no_corpo, frente, 4.0f, 0, 0, 0) != -1 || Ent_Raio(no_corpo, costas, 30.0f, 0, 0, 0) != -1;
    erros += Ent_Raio(dentro, frente, 30.0f, 0, &d, 0) != mob || d != 0.0f;
    /* o tiro: 4 no corpo tira 4, 4 na cabeça tira 12; o da frente tapa o de trás até morrer, depois o raio passa */
    Ent_Raio(no_corpo, frente, 30.0f, 4, 0, 0);
    int hp_corpo = s_e[mob].hp;
    Ent_Raio(na_cabeca, frente, 30.0f, 4, 0, 0);
    int hp_cab = s_e[mob].hp;
    erros += hp_corpo != 26 || hp_cab != 14 || s_e[atras].hp != 30;
    Ent_Raio(no_corpo, frente, 30.0f, 14, 0, 0);
    int morto = s_e[mob].estado == EST_MORTO;
    int depois = Ent_Raio(no_corpo, frente, 30.0f, 0, &d, 0);
    erros += !morto || depois != atras || fabsf(d - 8.65f) > 1e-3f;
    memcpy(s_e, guarda, sizeof s_e);
    snprintf(msg, (size_t)max, "a cabeca a %.3f m e o corpo a %.3f m; ao lado, curto e de costas nao acertam; 4 no corpo: vida %d; 4 na cabeca (x3): vida %d; morto, o raio passa e acha o de tras a %.3f m",
             (double)d_cab, (double)d_corpo, hp_corpo, hp_cab, (double)d);
    return erros == 0;
}
