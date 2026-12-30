#include "multidao.h"
#include "entidade.h"

#include <stdio.h>
#include <string.h>
#include <math.h>

/* um NPC leve: 32 bytes */
typedef struct {
    float x, z;            /* a posição no chão */
    float yaw;             /* para onde olha */
    float vel;             /* metros por quadro */
    short no;              /* o ponto do caminho para onde vai */
    short prox;            /* a lista de livres: o próximo livre (-1 = fim); nos vivos, -2 */
    short ator;            /* o tipo de ator (-1 = sem desenho) */
    short lugar;           /* o lugar de desenho dele neste quadro (-1 = nenhum) */
    unsigned short ciclo;  /* a fase das faixas (cada um roda num quadro diferente) */
    unsigned char vivo, faixa;
    unsigned char sobra[4];
} Npc;

static Npc s_npc[MULT_MAX];
static int s_livre = -1, s_vivos, s_iniciada, s_desenhados;
static float s_pontos[MULT_PONTOS][2];
static int s_n_pontos;
static int s_lugar[MULT_LUGARES];     /* a entidade ENT_MULTIDAO de cada lugar (-1 = ainda não criada) */
static unsigned s_tick;

static void Iniciar(void)
{
    if (s_iniciada) return;
    for (int i = 0; i < MULT_MAX; i++) {
        s_npc[i].vivo = 0;
        s_npc[i].prox = (short)(i + 1 < MULT_MAX ? i + 1 : -1);
    }
    s_livre = 0;
    s_vivos = 0;
    for (int k = 0; k < MULT_LUGARES; k++) s_lugar[k] = -1;
    s_iniciada = 1;
}

void Mult_Pontos(const float *xz, int n)
{
    s_n_pontos = n < 0 ? 0 : (n > MULT_PONTOS ? MULT_PONTOS : n);
    for (int i = 0; i < s_n_pontos; i++) {
        s_pontos[i][0] = xz[2 * i];
        s_pontos[i][1] = xz[2 * i + 1];
    }
}

int Mult_Criar(int ator, int n)
{
    Iniciar();
    int feitos = 0;
    for (int k = 0; k < n && s_livre >= 0; k++) {
        int i = s_livre;
        Npc *p = &s_npc[i];
        s_livre = p->prox;
        memset(p, 0, sizeof *p);
        p->vivo = 1;
        p->prox = -2;
        p->ator = (short)ator;
        p->lugar = -1;
        p->ciclo = (unsigned short)(i * 7);
        p->vel = 0.018f + 0.0002f * (float)((i * 13) % 97); /* de 1,1 a 2,2 km/h: cada um no seu passo */
        if (s_n_pontos > 0) {
            int a = i % s_n_pontos, b = (a + 1) % s_n_pontos;
            float t = (float)i * 0.6180340f; /* espalhados ao longo do trecho (a razão áurea: cada um num lugar) */
            t -= (float)(int)t;
            p->x = s_pontos[a][0] + (s_pontos[b][0] - s_pontos[a][0]) * t;
            p->z = s_pontos[a][1] + (s_pontos[b][1] - s_pontos[a][1]) * t;
            p->no = (short)b;
        }
        s_vivos++;
        feitos++;
    }
    return feitos;
}

void Mult_Apagar(int id)
{
    if (id < 0 || id >= MULT_MAX || !s_npc[id].vivo) return;
    s_npc[id].vivo = 0;
    s_npc[id].prox = (short)s_livre;
    s_livre = id;
    s_vivos--;
}

void Mult_Limpar(void)
{
    s_iniciada = 0;
    for (int k = 0; k < MULT_LUGARES; k++) {
        Entidade *e = Ent_Pegar(s_lugar[k]);
        if (e && e->tipo == ENT_MULTIDAO) Ent_Apagar(s_lugar[k]);
    }
    Iniciar();
}

int Mult_Vivos(void) { return s_vivos; }
int Mult_Desenhados(void) { return s_desenhados; }

/* o passo das faixas do U1 pela distância ao quadrado */
static int Passo(float d2)
{
    if (!Ent_IaFaixasLigadas() || d2 <= ENT_FAIXA1 * ENT_FAIXA1) return 1;
    return d2 <= ENT_FAIXA2 * ENT_FAIXA2 ? 4 : d2 <= ENT_FAIXA3 * ENT_FAIXA3 ? 16 : 64;
}

void Mult_Quadro(const float *jog)
{
    if (!s_iniciada) return;
    /* os mais perto (até MULT_VISTA): os MULT_LUGARES menores pela distância ao quadrado, por inserção */
    int perto[MULT_LUGARES];
    float pd[MULT_LUGARES];
    int n_perto = 0;
    for (int i = 0; i < MULT_MAX; i++) {
        Npc *p = &s_npc[i];
        if (!p->vivo) continue;
        float dx = p->x - jog[0], dz = p->z - jog[2], d2 = dx * dx + dz * dz;
        int passo = Passo(d2);
        if (s_n_pontos > 1 && ((s_tick + p->ciclo) % (unsigned)passo) == 0) {
            float tx = s_pontos[p->no][0] - p->x, tz = s_pontos[p->no][1] - p->z, t = sqrtf(tx * tx + tz * tz), v = p->vel * (float)passo;
            if (t <= v) {
                p->x = s_pontos[p->no][0];
                p->z = s_pontos[p->no][1];
                p->no = (short)((p->no + 1) % s_n_pontos);
            } else {
                p->x += tx / t * v;
                p->z += tz / t * v;
                p->yaw = atan2f(tx, tz);
            }
        }
        p->lugar = -1;
        if (d2 > MULT_VISTA * MULT_VISTA || p->ator < 0) continue;
        int k = n_perto < MULT_LUGARES ? n_perto++ : MULT_LUGARES;
        if (k == MULT_LUGARES) {
            if (d2 >= pd[MULT_LUGARES - 1]) continue;
            k = MULT_LUGARES - 1;
        }
        while (k > 0 && pd[k - 1] > d2) {
            pd[k] = pd[k - 1];
            perto[k] = perto[k - 1];
            k--;
        }
        pd[k] = d2;
        perto[k] = i;
    }
    s_tick++;
    /* os lugares de desenho: cada um dos mais perto num lugar; os que sobram ficam escondidos */
    for (int k = 0; k < MULT_LUGARES; k++) {
        Entidade *e = Ent_Pegar(s_lugar[k]);
        if (k < n_perto) {
            Npc *p = &s_npc[perto[k]];
            if (!e || e->tipo != ENT_MULTIDAO) {
                s_lugar[k] = Ent_Criar(ENT_MULTIDAO, p->x, 0.0f, p->z, -1);
                e = Ent_Pegar(s_lugar[k]);
                if (!e) continue; /* (as 64 entidades cheias: este fica sem desenho) */
            }
            if (e->ator != p->ator) Ent_Ator(s_lugar[k], p->ator);
            e->pos[0] = p->x;
            e->pos[2] = p->z;
            e->yaw = p->yaw;
            e->estado = EST_PATRULHA; /* o clipe de andar */
            e->longe = 0;
            p->lugar = (short)k;
        } else if (e && e->tipo == ENT_MULTIDAO)
            e->longe = 1;
    }
    s_desenhados = n_perto;
}

int Mult_Promover(const float *jog, float max_m)
{
    int melhor = -1;
    float md = max_m * max_m;
    for (int i = 0; i < MULT_MAX; i++) {
        if (!s_npc[i].vivo) continue;
        float dx = s_npc[i].x - jog[0], dz = s_npc[i].z - jog[2], d2 = dx * dx + dz * dz;
        if (d2 < md) {
            md = d2;
            melhor = i;
        }
    }
    if (melhor < 0) return -1;
    Npc *p = &s_npc[melhor];
    int id = Ent_Criar(ENT_NPC, p->x, 0.0f, p->z, -1);
    if (id < 0) return -1;
    if (p->ator >= 0) Ent_Ator(id, p->ator);
    Entidade *e = Ent_Pegar(id);
    if (e) e->yaw = p->yaw;
    Mult_Apagar(melhor);
    return id;
}

int Mult_Teste(char *msg, int max)
{
    /* guarda a multidão do jogo e testa numa vazia */
    static Npc antes[MULT_MAX];
    memcpy(antes, s_npc, sizeof antes);
    int livre0 = s_livre, vivos0 = s_vivos, ini0 = s_iniciada, np0 = s_n_pontos;
    float pts0[MULT_PONTOS][2];
    int lugar0[MULT_LUGARES];
    memcpy(pts0, s_pontos, sizeof pts0);
    memcpy(lugar0, s_lugar, sizeof lugar0);
    s_iniciada = 0;
    Iniciar();
    /* 1. criar os 1.024 (sem ator: sem desenho), o 1.025º recusado; apagar a metade; criar de novo: a lista de livres
     * devolve as vagas */
    const float caminho[8] = { 0, 0, 40, 0, 40, 40, 0, 40 };
    Mult_Pontos(caminho, 4);
    int c1 = Mult_Criar(-1, MULT_MAX + 1);
    for (int i = 0; i < MULT_MAX; i += 2) Mult_Apagar(i);
    int meio = s_vivos;
    int c2 = Mult_Criar(-1, MULT_MAX);
    /* a lista de livres íntegra: nenhum vivo nela e o tamanho certo */
    int livres = 0, erro_lista = 0;
    for (int i = s_livre; i >= 0 && livres <= MULT_MAX; i = s_npc[i].prox) {
        if (s_npc[i].vivo) erro_lista = 1;
        livres++;
    }
    /* 2. andar: 600 quadros pelo caminho, todos ficam no quadrado do caminho e andaram */
    float x0 = s_npc[1].x, z0 = s_npc[1].z;
    const float jog[3] = { 20, 0, 20 };
    for (int q = 0; q < 600; q++) Mult_Quadro(jog);
    int fora = 0;
    for (int i = 0; i < MULT_MAX; i++)
        if (s_npc[i].vivo && (s_npc[i].x < -0.01f || s_npc[i].x > 40.01f || s_npc[i].z < -0.01f || s_npc[i].z > 40.01f)) fora++;
    float andou = fabsf(s_npc[1].x - x0) + fabsf(s_npc[1].z - z0);
    /* 3. os lugares: sem ator ninguém vai para os lugares de desenho */
    int sem_desenho = s_desenhados == 0;
    int vivos_fim = s_vivos;
    memcpy(s_npc, antes, sizeof antes);
    s_livre = livre0;
    s_vivos = vivos0;
    s_iniciada = ini0;
    s_n_pontos = np0;
    memcpy(s_pontos, pts0, sizeof pts0);
    memcpy(s_lugar, lugar0, sizeof lugar0);
    snprintf(msg, (size_t)max, "criou %d de %d (o seguinte recusado), apagou a metade (%d vivos), criou de novo %d; a lista de livres com %d e %s; 600 quadros no caminho: %d fora do quadrado, o 2o andou %.2f m; sem ator %s",
             c1, MULT_MAX + 1, meio, c2, livres, erro_lista ? "um VIVO nela" : "sem vivos", fora, (double)andou, sem_desenho ? "nenhum desenhado" : "DESENHADOS");
    return c1 == MULT_MAX && meio == MULT_MAX / 2 && c2 == MULT_MAX / 2 && livres == 0 && !erro_lista && fora == 0 && andou > 1.0f &&
           sem_desenho && vivos_fim == MULT_MAX;
}
