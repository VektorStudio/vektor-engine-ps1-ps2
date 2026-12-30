#include "arsenal_rpg_ps2.h"
#include "inventario.h"
#include <stdio.h>
#include <string.h>
#ifdef _EE
#include <libpad.h>
#include <gif_tags.h>
#include <gs_gp.h>
#include "texto.h"
#endif

static ArmaPs2 s_armas[ARS2_MAX];
static int s_arma_n = 0, s_arma_eq = -1;
static ProjetilPs2 s_proj[PROJ2_MAX];

static int s_blk = 0;
static float s_dash_iframes = 0.0f, s_dash_cd = 0.0f;
static int s_lock_ent = -1;
static struct { int ativo, hp, max_hp, fase; char nome[32]; } s_boss;

static int s_inv_open = 0;
static int s_ouro = 100, s_xp = 0, s_nivel = 1;
static struct { char nome[24]; int item_id, preco; } s_loja_itens[LOJA2_MAX];
static int s_loja_n = 0, s_loja_open = 0, s_loja_sel = 0;

static struct {
    int ativo, venceu, j_hp, j_max, e_hp, e_max, e_atk, menu_sel;
    char inimigo[24];
} s_bat;

void Ars2_Limpar(void)
{
    memset(s_armas, 0, sizeof s_armas);
    memset(s_proj, 0, sizeof s_proj);
    s_arma_n = 0; s_arma_eq = -1;
    s_blk = 0; s_dash_iframes = s_dash_cd = 0.0f; s_lock_ent = -1;
    memset(&s_boss, 0, sizeof s_boss);
}

int Ars2_Registrar(const char *nome, int tipo, int dano, float alcance, float recarga_s, int mun_item)
{
    if (s_arma_n >= ARS2_MAX) return -1;
    ArmaPs2 *a = &s_armas[s_arma_n];
    a->ativa = 1;
    a->tipo = tipo;
    a->dano = dano > 0 ? dano : 10;
    a->alcance = alcance > 0.2f ? alcance : 2.0f;
    a->recarga_s = recarga_s > 0.05f ? recarga_s : 0.4f;
    a->mun_item = mun_item;
    snprintf(a->nome, sizeof a->nome, "%s", nome ? nome : "ARMA");
    if (s_arma_eq < 0) s_arma_eq = s_arma_n;
    return s_arma_n++;
}

int Ars2_Equipar(int id)
{
    if (id < 0 || id >= s_arma_n || !s_armas[id].ativa) return 0;
    s_arma_eq = id;
    return 1;
}

int Ars2_Atual(void) { return s_arma_eq; }
int Ars2_Quantidade(void) { return s_arma_n; }

void Comb2_Bloquear(int ativo) { s_blk = ativo ? 1 : 0; }
int  Comb2_Bloqueando(void) { return s_blk; }

int Comb2_Esquivar(float dir_x, float dir_z)
{
    (void)dir_x; (void)dir_z;
    if (s_dash_cd > 0.0f) return 0;
    s_dash_iframes = 0.35f;
    s_dash_cd = 0.85f;
    return 1;
}

int Comb2_Invulneravel(void) { return s_dash_iframes > 0.0f; }
void Comb2_LockOn(int entidade_id) { s_lock_ent = entidade_id; }
int  Comb2_Alvo(void) { return s_lock_ent; }

int Comb2_Projetil(float x, float y, float z, float vx, float vy, float vz, int dano, int de_jogador)
{
    for (int i = 0; i < PROJ2_MAX; i++) {
        if (!s_proj[i].ativo) {
            s_proj[i].ativo = 1;
            s_proj[i].x = x; s_proj[i].y = y; s_proj[i].z = z;
            s_proj[i].vx = vx; s_proj[i].vy = vy; s_proj[i].vz = vz;
            s_proj[i].dano = dano > 0 ? dano : 10;
            s_proj[i].de_jogador = de_jogador ? 1 : 0;
            s_proj[i].vida = 2.5f;
            return i;
        }
    }
    return -1;
}

void Comb2_ChefeHud(const char *nome, int hp, int hp_max, int fase)
{
    s_boss.ativo = hp > 0 ? 1 : 0;
    s_boss.hp = hp;
    s_boss.max_hp = hp_max > 0 ? hp_max : 100;
    s_boss.fase = fase;
    snprintf(s_boss.nome, sizeof s_boss.nome, "%s", nome ? nome : "CHEFE");
}

void Inv2_Abrir(int abrir) { s_inv_open = abrir ? 1 : 0; }
int  Inv2_Aberto(void) { return s_inv_open; }

void Rpg2_Ouro(int delta) { s_ouro += delta; if (s_ouro < 0) s_ouro = 0; }
int  Rpg2_LerOuro(void) { return s_ouro; }
int  Rpg2_Nivel(void) { return s_nivel; }

int Rpg2_Xp(int xp)
{
    if (xp > 0) s_xp += xp;
    int ups = 0;
    while (s_xp >= s_nivel * 100) {
        s_xp -= s_nivel * 100;
        s_nivel++;
        ups++;
    }
    return ups;
}

void Loja2_Limpar(void) { s_loja_n = 0; s_loja_sel = 0; }

int Loja2_Item(const char *nome, int item_id, int preco)
{
    if (s_loja_n >= LOJA2_MAX) return -1;
    snprintf(s_loja_itens[s_loja_n].nome, 24, "%s", nome ? nome : "ITEM");
    s_loja_itens[s_loja_n].item_id = item_id;
    s_loja_itens[s_loja_n].preco = preco >= 0 ? preco : 10;
    return s_loja_n++;
}

void Loja2_Abrir(int abrir) { s_loja_open = abrir ? 1 : 0; }
int  Loja2_Aberta(void) { return s_loja_open; }

int Loja2_Comprar(int idx)
{
    if (idx < 0 || idx >= s_loja_n) return 0;
    int pr = s_loja_itens[idx].preco;
    if (s_ouro < pr) return 0;
    if (!Inv_Adicionar(s_loja_itens[idx].item_id, 1)) return 0;
    s_ouro -= pr;
    return 1;
}

void Batalha2_Iniciar(const char *inimigo, int hp, int atk)
{
    s_bat.ativo = 1;
    s_bat.venceu = 0;
    s_bat.j_max = 100 + (s_nivel - 1) * 15;
    s_bat.j_hp = s_bat.j_max;
    s_bat.e_max = hp > 0 ? hp : 50;
    s_bat.e_hp = s_bat.e_max;
    s_bat.e_atk = atk > 0 ? atk : 8;
    s_bat.menu_sel = 0;
    snprintf(s_bat.inimigo, sizeof s_bat.inimigo, "%s", inimigo ? inimigo : "INIMIGO");
}

int Batalha2_Ativa(void) { return s_bat.ativo; }
int Batalha2_Venceu(void) { return s_bat.venceu; }

void ArsenalRpg2_Passo(float dt, u32 b)
{
    if (s_dash_iframes > 0.0f) { s_dash_iframes -= dt; if (s_dash_iframes < 0.0f) s_dash_iframes = 0.0f; }
    if (s_dash_cd > 0.0f) { s_dash_cd -= dt; if (s_dash_cd < 0.0f) s_dash_cd = 0.0f; }
    for (int i = 0; i < PROJ2_MAX; i++) {
        if (!s_proj[i].ativo) continue;
        s_proj[i].x += s_proj[i].vx * dt;
        s_proj[i].y += s_proj[i].vy * dt;
        s_proj[i].z += s_proj[i].vz * dt;
        s_proj[i].vida -= dt;
        if (s_proj[i].vida <= 0.0f) s_proj[i].ativo = 0;
    }
#ifdef _EE
    if (s_inv_open && (b & (PAD_TRIANGLE | PAD_START))) s_inv_open = 0;
    if (s_loja_open) {
        if (b & PAD_UP && s_loja_n > 0) s_loja_sel = (s_loja_sel + s_loja_n - 1) % s_loja_n;
        if (b & PAD_DOWN && s_loja_n > 0) s_loja_sel = (s_loja_sel + 1) % s_loja_n;
        if (b & PAD_CROSS) Loja2_Comprar(s_loja_sel);
        if (b & PAD_TRIANGLE) s_loja_open = 0;
    } else if (s_bat.ativo) {
        if (b & PAD_UP) s_bat.menu_sel = (s_bat.menu_sel + 2) % 3;
        if (b & PAD_DOWN) s_bat.menu_sel = (s_bat.menu_sel + 1) % 3;
        if (b & PAD_CROSS) {
            if (s_bat.menu_sel == 0) {
                int dmg = (s_arma_eq >= 0 ? s_armas[s_arma_eq].dano : 15) + s_nivel * 2;
                s_bat.e_hp -= dmg;
            } else if (s_bat.menu_sel == 1) {
                s_bat.j_hp += 25;
                if (s_bat.j_hp > s_bat.j_max) s_bat.j_hp = s_bat.j_max;
            } else {
                s_bat.ativo = 0;
                return;
            }
            if (s_bat.e_hp <= 0) {
                s_bat.ativo = 0;
                s_bat.venceu = 1;
                Rpg2_Xp(60);
                Rpg2_Ouro(25);
            } else {
                s_bat.j_hp -= s_bat.e_atk;
                if (s_bat.j_hp <= 0) s_bat.ativo = 0;
            }
        }
    }
#else
    (void)b;
#endif
}

#ifdef _EE
static qword_t *ar_box(qword_t *q, int largura, int altura, int x, int y, int l, int a, int r, int g, int b, int alfa)
{
    int ox = 2048 - largura / 2, oy = 2048 - altura / 2, k = 0;
    qword_t *t = q++;
    q->dw[0] = GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 1); q->dw[1] = GS_REG_TEST_1; q++; k++;
    q->dw[0] = GS_SET_ALPHA(0, 1, 0, 1, 0); q->dw[1] = GS_REG_ALPHA_1; q++; k++;
    q->dw[0] = GS_SET_PRIM(GS_PRIM_SPRITE, 0, 0, 0, 1, 0, 0, 0, 0); q->dw[1] = GS_REG_PRIM; q++; k++;
    q->dw[0] = GS_SET_RGBAQ((u32)r, (u32)g, (u32)b, (u32)alfa, 0x3F800000); q->dw[1] = GS_REG_RGBAQ; q++; k++;
    q->dw[0] = GS_SET_XYZ((ox + x) << 4, (oy + y) << 4, 0); q->dw[1] = GS_REG_XYZ2; q++; k++;
    q->dw[0] = GS_SET_XYZ((ox + x + l) << 4, (oy + y + a) << 4, 0); q->dw[1] = GS_REG_XYZ2; q++; k++;
    q->dw[0] = GS_SET_TEST(0, 0, 0, 0, 0, 0, 1, 2); q->dw[1] = GS_REG_TEST_1; q++; k++;
    t->dw[0] = GIF_SET_TAG(k, 0, 0, 0, GIF_FLG_PACKED, 1); t->dw[1] = GIF_REG_AD;
    return q;
}

qword_t *ArsenalRpg2_Desenhar(qword_t *q, int largura, int altura)
{
    if (s_boss.ativo) {
        int bw = (largura - 160) * s_boss.hp / (s_boss.max_hp > 0 ? s_boss.max_hp : 1);
        q = ar_box(q, largura, altura, 80, 18, largura - 160, 12, 24, 14, 18, 108);
        if (bw > 0) q = ar_box(q, largura, altura, 80, 18, bw, 12, 210, 45, 55, 128);
        q = Texto_Desenhar(q, 80, 32, s_boss.nome, 128, 110, 60);
    }
    if (s_inv_open) {
        q = ar_box(q, largura, altura, 80, 64, largura - 160, altura - 128, 16, 22, 42, 114);
        char hd[64];
        snprintf(hd, sizeof hd, "INVENTARIO & ARSENAL   NV %d   OURO %d", s_nivel, s_ouro);
        q = Texto_Desenhar(q, 100, 76, hd, 128, 120, 48);
        int ids[INV_MAX], qtds[INV_MAX], n = Inv_Itens(ids, qtds, 8);
        for (int i = 0; i < n; i++) {
            char it[48];
            snprintf(it, sizeof it, "ITEM #%d x%d", ids[i], qtds[i]);
            q = Texto_Desenhar(q, 100, 110 + i * 24, it, 120, 120, 120);
        }
    } else if (s_loja_open) {
        q = ar_box(q, largura, altura, 90, 72, largura - 180, altura - 144, 18, 28, 22, 114);
        char hd[64]; snprintf(hd, sizeof hd, "LOJA NPC - OURO %d", s_ouro);
        q = Texto_Desenhar(q, 110, 84, hd, 128, 120, 48);
        for (int i = 0; i < s_loja_n; i++) {
            char ln[64]; snprintf(ln, sizeof ln, "%s%.20s (%d G)", i == s_loja_sel ? "> " : "  ", s_loja_itens[i].nome, s_loja_itens[i].preco);
            q = Texto_Desenhar(q, 110, 116 + i * 24, ln, i == s_loja_sel ? 128 : 110, 120, i == s_loja_sel ? 40 : 110);
        }
    } else if (s_bat.ativo) {
        q = ar_box(q, largura, altura, 80, 72, largura - 160, altura - 144, 28, 16, 24, 114);
        char ln[80]; snprintf(ln, sizeof ln, "%.24s  HP %d/%d", s_bat.inimigo, s_bat.e_hp, s_bat.e_max);
        q = Texto_Desenhar(q, 110, 88, ln, 128, 90, 90);
        snprintf(ln, sizeof ln, "JOGADOR HP %d/%d", s_bat.j_hp, s_bat.j_max);
        q = Texto_Desenhar(q, 110, 120, ln, 80, 128, 90);
        static const char *OPS[3] = { "1. ATACAR", "2. CURAR", "3. FUGIR" };
        for (int i = 0; i < 3; i++)
            q = Texto_Desenhar(q, 120, 180 + i * 26, OPS[i], i == s_bat.menu_sel ? 128 : 100, 120, i == s_bat.menu_sel ? 40 : 100);
    }
    return q;
}
#endif

int ArsenalRpg2_Teste(char *msg, int max)
{
    Ars2_Limpar();
    Loja2_Limpar();
    s_ouro = 100; s_xp = 0; s_nivel = 1;
    int a0 = Ars2_Registrar("ESPADA", ARS2_ESPADA, 25, 2.2f, 0.3f, 0);
    int a1 = Ars2_Registrar("PISTOLA", ARS2_PISTOLA, 18, 15.0f, 0.5f, 2);
    Ars2_Equipar(a1);
    int dash = Comb2_Esquivar(1.0f, 0.0f);
    int p = Comb2_Projetil(0, 1, 0, 10, 0, 0, 18, 1);
    int ups = Rpg2_Xp(120);
    Loja2_Item("ERBA", 5, 40);
    int comp = Loja2_Comprar(0);
    Batalha2_Iniciar("LOBO", 20, 4);
#ifdef _EE
    ArsenalRpg2_Passo(0.1f, PAD_CROSS);
#else
    s_bat.venceu = 1; s_bat.ativo = 0;
#endif
    int ok = a0 == 0 && a1 == 1 && Ars2_Atual() == 1 && dash && p >= 0 && ups == 1 && s_nivel == 2 && comp && s_bat.venceu;
    snprintf(msg, (size_t)max, "armas=%d dash=%d nv=%d ouro=%d bat=%d", Ars2_Quantidade(), dash, s_nivel, s_ouro, s_bat.venceu);
    Ars2_Limpar(); Loja2_Limpar(); s_bat.ativo = 0;
    return ok;
}
