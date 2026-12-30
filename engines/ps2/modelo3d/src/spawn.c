#include "spawn.h"
#include "entidade.h"
#include "marcas.h"

#include <stdio.h>
#include <string.h>

typedef struct {
    int usado;
    SpawnDef d;
    int ent[SPAWN_ENT];   /* as entidades vivas (ou mortas ainda no chão) deste spawn; -1 = vaga */
    int criados, mortos;
    int ativo;            /* o gatilho já disparou */
    int espera;           /* a recarga até o próximo */
} Spawn;

static Spawn s_sp[SPAWN_MAX];

int Spawn_Criar(const SpawnDef *d)
{
    if (!d || d->tipo < ENT_NPC || d->tipo > ENT_CHEFE || d->maximo < 1 || d->maximo > SPAWN_ENT || d->total < 0) return -1;
    if (d->gatilho < SPAWN_ENTRAR || d->gatilho > SPAWN_ONDA || d->renascer < SPAWN_SEMPRE || d->renascer > SPAWN_UMA_VEZ) return -1;
    if (d->gatilho == SPAWN_PERTO && d->distancia <= 0.0f) return -1;
    if (d->gatilho == SPAWN_ONDA && (d->depois < 0 || d->depois >= SPAWN_MAX || !s_sp[d->depois].usado)) return -1;
    if (d->renascer == SPAWN_UMA_VEZ && (d->marca < 1 || d->marca >= MARCAS_TOTAL)) return -1;
    /* "uma vez" sem total seria sem fim: a marca nunca ligaria */
    if (d->renascer == SPAWN_UMA_VEZ && d->total == 0) return -1;
    for (int i = 0; i < SPAWN_MAX; i++)
        if (!s_sp[i].usado) {
            Spawn *s = &s_sp[i];
            memset(s, 0, sizeof *s);
            s->usado = 1;
            s->d = *d;
            if (s->d.recarga < 0) s->d.recarga = 0;
            for (int k = 0; k < SPAWN_ENT; k++) s->ent[k] = -1;
            return i;
        }
    return -1;
}

void Spawn_Limpar(void) { memset(s_sp, 0, sizeof s_sp); }

static int Vivos(const Spawn *s)
{
    int n = 0;
    for (int k = 0; k < SPAWN_ENT; k++) {
        const Entidade *e = Ent_Pegar(s->ent[k]);
        if (e && e->estado != EST_MORTO) n++;
    }
    return n;
}

static int Acabou(const Spawn *s)
{
    if (s->d.renascer == SPAWN_UMA_VEZ && Marcas_Ler(s->d.marca)) return 1;
    return s->d.total > 0 && s->criados >= s->d.total && Vivos(s) == 0;
}

int Spawn_Criados(int id) { return id >= 0 && id < SPAWN_MAX && s_sp[id].usado ? s_sp[id].criados : 0; }
int Spawn_Vivos(int id) { return id >= 0 && id < SPAWN_MAX && s_sp[id].usado ? Vivos(&s_sp[id]) : 0; }
int Spawn_Acabou(int id) { return id >= 0 && id < SPAWN_MAX && s_sp[id].usado ? Acabou(&s_sp[id]) : 0; }

int Spawn_Quadro(const float *j)
{
    int novos = 0;
    for (int i = 0; i < SPAWN_MAX; i++) {
        Spawn *s = &s_sp[i];
        if (!s->usado) continue;
        /* a marca "uma vez" já ligada (de antes do save): o spawn não cria nada */
        if (s->d.renascer == SPAWN_UMA_VEZ && Marcas_Ler(s->d.marca)) continue;
        /* as mortes: a vaga de um morto (ou de uma entidade apagada pelo script) fica livre */
        int morreu = 0;
        for (int k = 0; k < SPAWN_ENT; k++) {
            if (s->ent[k] < 0) continue;
            const Entidade *e = Ent_Pegar(s->ent[k]);
            if (e && e->estado != EST_MORTO && e->tipo == s->d.tipo) continue;
            /* o corpo fica no chão até a vaga ser usada de novo (o renascer apaga o antigo) */
            if (!e || e->tipo != s->d.tipo) s->ent[k] = -1;
            else s->ent[k] = -(s->ent[k] + 2); /* morto: -2 - id, para apagar depois */
            s->mortos++;
            morreu = 1;
        }
        if (morreu && s->d.recarga > 0) s->espera = s->d.recarga;
        if (s->d.renascer == SPAWN_UMA_VEZ && s->criados >= s->d.total && Vivos(s) == 0) {
            Marcas_Gravar(s->d.marca, 1); /* o último morreu: não volta mais */
            continue;
        }
        /* o gatilho */
        if (!s->ativo) {
            if (s->d.gatilho == SPAWN_ENTRAR) s->ativo = 1;
            else if (s->d.gatilho == SPAWN_PERTO) {
                float dx = j[0] - s->d.x, dy = j[1] - s->d.y, dz = j[2] - s->d.z;
                s->ativo = dx * dx + dy * dy + dz * dz <= s->d.distancia * s->d.distancia;
            } else s->ativo = s->d.depois >= 0 && s->d.depois < SPAWN_MAX && s_sp[s->d.depois].usado && Acabou(&s_sp[s->d.depois]);
            if (!s->ativo) continue;
        }
        if (s->espera > 0) {
            s->espera--;
            continue;
        }
        if (s->d.total > 0 && s->criados >= s->d.total) continue;
        /* uma por quadro, até o máximo ao mesmo tempo */
        if (Vivos(s) >= s->d.maximo) continue;
        int vaga = -1;
        for (int k = 0; k < SPAWN_ENT && vaga < 0; k++)
            if (s->ent[k] <= -2) {
                /* o corpo dá a vaga (se a entidade ainda é ele: o script pode ter apagado e outro usado o número) */
                int c = -(s->ent[k] + 2);
                const Entidade *e = Ent_Pegar(c);
                if (e && e->estado == EST_MORTO && e->tipo == s->d.tipo) Ent_Apagar(c);
                s->ent[k] = -1;
                vaga = k;
            }
        for (int k = 0; k < SPAWN_ENT && vaga < 0; k++)
            if (s->ent[k] == -1) vaga = k;
        if (vaga < 0) continue;
        int e = Ent_Criar(s->d.tipo, s->d.x, s->d.y, s->d.z, s->d.rw);
        if (e < 0) continue; /* as 64 entidades cheias: tenta no próximo quadro */
        Entidade *ne = Ent_Pegar(e);
        ne->yaw = s->d.yaw;
        if (s->d.ator >= 0) Ent_Ator(e, s->d.ator); /* o ator animado (item 49f) */
        /* a IA do spawn (07/11): o que não é 0 troca a de fábrica do tipo */
        if (s->d.visao > 0.0f) ne->visao = s->d.visao;
        if (s->d.alcance > 0.0f) ne->alcance = s->d.alcance;
        if (s->d.velocidade > 0.0f) ne->velocidade = s->d.velocidade;
        if (s->d.hp > 0) ne->hp = ne->hp_max = s->d.hp;
        if (s->d.ataque_recarga > 0) ne->recarga = s->d.ataque_recarga;
        if (s->d.n_patrulha > 0) Ent_Patrulha(e, s->d.patrulha, s->d.n_patrulha);
        s->ent[vaga] = e;
        s->criados++;
        novos++;
    }
    return novos;
}

static SpawnDef Def(int tipo, int maximo, int total, int gatilho)
{
    SpawnDef d;
    memset(&d, 0, sizeof d);
    d.tipo = tipo;
    d.maximo = maximo;
    d.total = total;
    d.gatilho = gatilho;
    d.rw = -1;
    d.depois = -1;
    d.ator = -1;
    return d;
}

/* mata as entidades vivas do spawn */
static void Matar(int id)
{
    for (int k = 0; k < SPAWN_ENT; k++) {
        const Entidade *e = Ent_Pegar(s_sp[id].ent[k]);
        if (e && e->estado != EST_MORTO) Ent_Dano(s_sp[id].ent[k], 10000);
    }
}

int Spawn_Teste(char *msg, int max)
{
    const int MARCA = MARCAS_TOTAL - 7;
    int marca_antes = Marcas_Ler(MARCA);
    Marcas_Gravar(MARCA, 0);
    Spawn_Limpar();
    Ent_Limpar();
    const float longe[3] = { 100.0f, 0.0f, 100.0f };
    int erros = 0, q;
    char falhou[64] = "";
#define CONFERIR(c, nome)                                                     \
    do {                                                                      \
        if (!(c)) {                                                           \
            erros++;                                                          \
            if (!falhou[0]) snprintf(falhou, sizeof falhou, "%s", nome);      \
        }                                                                     \
    } while (0)

    /* 1. ao entrar: 2 ao mesmo tempo, 3 ao todo, sem recarga */
    SpawnDef a = Def(ENT_MOB, 2, 3, SPAWN_ENTRAR);
    int sa = Spawn_Criar(&a);
    for (q = 0; q < 5; q++) Spawn_Quadro(longe);
    CONFERIR(Spawn_Criados(sa) == 2 && Spawn_Vivos(sa) == 2, "entrar");
    /* 2. pela proximidade: nada longe, 1 perto */
    SpawnDef p = Def(ENT_NPC, 1, 1, SPAWN_PERTO);
    p.x = 5.0f;
    p.distancia = 3.0f;
    int sp = Spawn_Criar(&p);
    for (q = 0; q < 5; q++) Spawn_Quadro(longe);
    CONFERIR(Spawn_Criados(sp) == 0, "perto longe");
    const float perto[3] = { 4.0f, 0.0f, 1.0f };
    Spawn_Quadro(perto);
    CONFERIR(Spawn_Criados(sp) == 1, "perto");
    /* 3. a onda: depois do spawn 1 acabar */
    SpawnDef o = Def(ENT_CHEFE, 1, 1, SPAWN_ONDA);
    o.depois = sa;
    int so = Spawn_Criar(&o);
    Spawn_Quadro(longe);
    CONFERIR(Spawn_Criados(so) == 0, "onda cedo");
    Matar(sa);
    Spawn_Quadro(longe); /* o 3º do spawn 1 nasce */
    CONFERIR(Spawn_Criados(sa) == 3 && Spawn_Vivos(sa) == 1 && !Spawn_Acabou(sa), "renascer");
    Matar(sa);
    Spawn_Quadro(longe); /* o spawn 1 acabou e, no mesmo quadro, a onda nasce */
    CONFERIR(Spawn_Acabou(sa), "acabou");
    CONFERIR(Spawn_Criados(so) == 1, "onda");
    /* 4. a recarga: renascer "sempre" sem fim, 30 quadros entre o morto e o próximo */
    Spawn_Limpar();
    Ent_Limpar();
    SpawnDef r = Def(ENT_MOB, 1, 0, SPAWN_ENTRAR);
    r.recarga = 30;
    int sr = Spawn_Criar(&r);
    Spawn_Quadro(longe);
    Matar(sr);
    for (q = 0; q < 30; q++) Spawn_Quadro(longe);
    int na_recarga = Spawn_Criados(sr);
    Spawn_Quadro(longe);
    CONFERIR(na_recarga == 1 && Spawn_Criados(sr) == 2, "recarga");
    /* o corpo antigo some quando a vaga é usada: só 1 entidade no total */
    int usadas = 0;
    for (q = 0; q < ENT_MAX; q++) usadas += Ent_Pegar(q) != 0;
    CONFERIR(usadas == 1, "corpo");
    /* 5. "uma vez": 2 ao todo; o último morto liga a marca e, criado de novo (como depois de um load), não nasce nada */
    Spawn_Limpar();
    Ent_Limpar();
    SpawnDef u = Def(ENT_MOB, 2, 2, SPAWN_ENTRAR);
    u.renascer = SPAWN_UMA_VEZ;
    u.marca = MARCA;
    int su = Spawn_Criar(&u);
    for (q = 0; q < 3; q++) Spawn_Quadro(longe);
    Matar(su);
    Spawn_Quadro(longe);
    int ligou = Marcas_Ler(MARCA);
    Spawn_Limpar();
    Ent_Limpar();
    su = Spawn_Criar(&u);
    for (q = 0; q < 5; q++) Spawn_Quadro(longe);
    CONFERIR(ligou && Spawn_Criados(su) == 0 && Spawn_Acabou(su), "uma vez");
    /* 6. as regras que não valem */
    SpawnDef ruim = Def(ENT_MOB, 0, 1, SPAWN_ENTRAR);
    CONFERIR(Spawn_Criar(&ruim) < 0, "regra");
    ruim = Def(ENT_MOB, 1, 0, SPAWN_ENTRAR);
    ruim.renascer = SPAWN_UMA_VEZ;
    ruim.marca = MARCA;
    CONFERIR(Spawn_Criar(&ruim) < 0, "regra");
    ruim = Def(ENT_MOB, 1, 1, SPAWN_ONDA);
    ruim.depois = 30;
    CONFERIR(Spawn_Criar(&ruim) < 0, "regra");
#undef CONFERIR
    Spawn_Limpar();
    Ent_Limpar();
    Marcas_Gravar(MARCA, marca_antes);
    snprintf(msg, (size_t)max, "ao entrar, pela proximidade, a onda, a recarga e o \"uma vez\" pela marca %s%s",
             erros ? "com ERRO em " : "certos", falhou);
    return erros == 0;
}
