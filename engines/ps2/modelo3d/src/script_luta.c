/*
 * A parte do Lua dos lutadores (item 55: E3, E4 e E2; lutador.h) e dos dados do jogo (dados.h). As funções entram na
 * tabela ps2 junto com as do script.c (Script_ApiLuta). Os lutadores são de 1 a 4; as medidas são em milímetros,
 * milímetros por quadro e quadros de 60 Hz (o ESPEC do combate).
 *   ps2.lutadores(n)                         liga n lutadores (0 desliga); cada um lê o controle dele
 *   ps2.lutador_corpo(n, ator)               o corpo: o nome de um ator do atores.json (nil = o corpo do jogador, só o 1º)
 *   ps2.lutador_botoes(n)                    os botões do quadro (os bits do ESPEC: ESQ 1, DIR 2, CIMA 4, BAIXO 8,
 *                                            ATQ 16, PULO 32, HAB 64, ESP 128, GUARDA 256; START 512, SELECT 1024...)
 *   ps2.lutador_por_botoes(n, b)             o script aperta pelo lutador (uma IA do jogo) no próximo quadro: ele deixa
 *                                            de ler o controle (os botões entram junto com os controles; a fita grava)
 *   ps2.lutador_pos(n [, x, y [, z]])        a posição (e põe)
 *   ps2.lutador_vel(n [, vx, vy])            a velocidade (e põe)
 *   ps2.lutador_empurrar(n, dvx, dvy)        soma na velocidade
 *   ps2.lutador_lado(n [, lado])             +1 olhando para +x, -1 para -x (vira na hora, sem misturar o clipe)
 *   ps2.lutador_fisica(n, ligada [, vel, pulo, grav])  a física da engine (andar, pular, cair, as plataformas)
 *   ps2.lutador_hitstop(n [, quadros])       congela o lutador (a física e o quadro do clipe); devolve os que faltam
 *   ps2.lutador_clipe(n, clipe, quadro)      o clipe do ator (o nome, o número de 1 em diante, ou nil = pelo estado) no
 *                                            quadro exato (60 Hz); ps2.lutador_quadro(n) -> o nome do clipe e o quadro
 *   ps2.lutador_hitbox_osso(n, nome, osso, dx, dy, dz, raio [, mult])  a esfera presa ao osso do ator (em metros)
 *   ps2.lutador_hitbox(n, nome [, x, y, lado, clipe, quadro])  onde ela está agora: x, y, z e o raio, em milímetros;
 *                                            com o estado (os pés em x, y mm, o lado, o clipe pelo nome ou número e o
 *                                            quadro de 60 Hz), onde ela estaria nele, sem mexer no corpo (DT-224: o
 *                                            combate pergunta pelo estado dele, também ao refazer quadros no rollback)
 *   ps2.lutador_estado(n)                    a tabela com tudo do lutador
 *   ps2.lutadores_soma()                     a soma do estado de todos (E7)
 *   ps2.lutador_portas()                     o multitap achado (true/false) e as entradas do controle abertas
 *   ps2.arena(xmin, xmax [, chao]), ps2.plataforma(x0, x1, y), ps2.plataformas_limpar(), ps2.chao_em(x, y0, y1 [, descendo])
 *   ps2.dados(nome)                          os bytes de um arquivo da pasta dados/ (uma string) ou nil
 *   ps2.relogio(), ps2.us(t0, t1)            o relógio do EE e os microssegundos entre duas leituras (para medir)
 */
#include "script.h"
#include "lutador.h"
#include "entidade.h"
#include "ator.h"
#include "dados.h"
#include "camera.h"
#include "mundo.h"
#include "luta_rede.h"
#include "online.h"
#ifdef PS2_DESENHO_VU1
#include "vu1.h"
#endif

#include <string.h>
#include <lua.h>
#include <lauxlib.h>
#include <timer.h>

static Lutador *Arg(lua_State *L, int i)
{
    Lutador *l = Lut_Pegar((int)luaL_checkinteger(L, i) - 1);
    if (!l) luaL_error(L, "lutador %d nao esta ligado (ps2.lutadores)", (int)luaL_checkinteger(L, i));
    return l;
}

static int L_lutadores(lua_State *L)
{
    lua_pushboolean(L, Lut_Ligar((int)luaL_checkinteger(L, 1)));
    return 1;
}

static int L_lutador_corpo(lua_State *L)
{
    int n = (int)luaL_checkinteger(L, 1) - 1, t = -1;
    if (!lua_isnoneornil(L, 2)) {
        t = Ator_PorNome(luaL_checkstring(L, 2));
        if (t < 0) {
            lua_pushboolean(L, 0);
            return 1;
        }
    }
    lua_pushboolean(L, Lut_Corpo(n, t));
    return 1;
}

static int L_lutador_botoes(lua_State *L)
{
    Arg(L, 1);
    lua_pushinteger(L, Lut_Botoes((int)lua_tointeger(L, 1) - 1));
    return 1;
}

static int L_lutador_por_botoes(lua_State *L)
{
    Arg(L, 1);
    Lut_Proximos((int)lua_tointeger(L, 1) - 1, LUT_SCRIPT, (u16)luaL_checkinteger(L, 2));
    return 0;
}

static int L_lutador_pos(lua_State *L)
{
    Lutador *l = Arg(L, 1);
    if (!lua_isnoneornil(L, 2)) {
        l->x = (int)luaL_checkinteger(L, 2);
        l->y = (int)luaL_checkinteger(L, 3);
        if (!lua_isnoneornil(L, 4)) l->z = (int)luaL_checkinteger(L, 4);
    }
    lua_pushinteger(L, l->x);
    lua_pushinteger(L, l->y);
    lua_pushinteger(L, l->z);
    return 3;
}

static int L_lutador_vel(lua_State *L)
{
    Lutador *l = Arg(L, 1);
    if (!lua_isnoneornil(L, 2)) {
        l->vx = (int)luaL_checkinteger(L, 2);
        l->vy = (int)luaL_checkinteger(L, 3);
        if (l->vy > 0) l->no_chao = 0, l->plataforma = -1;
    }
    lua_pushinteger(L, l->vx);
    lua_pushinteger(L, l->vy);
    return 2;
}

static int L_lutador_empurrar(lua_State *L)
{
    Arg(L, 1);
    Lut_Empurrar((int)lua_tointeger(L, 1) - 1, (int)luaL_checkinteger(L, 2), (int)luaL_optinteger(L, 3, 0));
    return 0;
}

static int L_lutador_lado(lua_State *L)
{
    Lutador *l = Arg(L, 1);
    if (!lua_isnoneornil(L, 2)) l->lado = luaL_checkinteger(L, 2) < 0 ? -1 : 1;
    lua_pushinteger(L, l->lado);
    return 1;
}

static int L_lutador_fisica(lua_State *L)
{
    Lutador *l = Arg(L, 1);
    l->fisica = lua_toboolean(L, 2);
    if (!lua_isnoneornil(L, 3)) l->vel = (int)luaL_checkinteger(L, 3);
    if (!lua_isnoneornil(L, 4)) l->pulo = (int)luaL_checkinteger(L, 4);
    if (!lua_isnoneornil(L, 5)) l->grav = (int)luaL_checkinteger(L, 5);
    return 0;
}

static int L_lutador_hitstop(lua_State *L)
{
    Lutador *l = Arg(L, 1);
    if (!lua_isnoneornil(L, 2)) {
        int q = (int)luaL_checkinteger(L, 2);
        l->hitstop = q < 0 ? 0 : q;
    }
    lua_pushinteger(L, l->hitstop);
    return 1;
}

static int L_lutador_clipe(lua_State *L)
{
    Arg(L, 1);
    int n = (int)lua_tointeger(L, 1) - 1, c = -1;
    if (lua_type(L, 2) == LUA_TSTRING) {
        c = Lut_ClipePorNome(n, lua_tostring(L, 2));
        if (c < 0) {
            lua_pushboolean(L, 0);
            return 1;
        }
    } else if (!lua_isnoneornil(L, 2))
        c = (int)luaL_checkinteger(L, 2) - 1;
    lua_pushboolean(L, Lut_Clipe(n, c, (int)luaL_optinteger(L, 3, 0)));
    return 1;
}

static int L_lutador_quadro(lua_State *L)
{
    Lutador *l = Arg(L, 1);
    const Entidade *e = l->ent >= 0 ? Ent_Pegar(l->ent) : 0;
    if (l->clipe >= 0 && e && e->ator >= 0 && g_AtoresIa[e->ator].p->clipes[l->clipe].nome) lua_pushstring(L, g_AtoresIa[e->ator].p->clipes[l->clipe].nome);
    else lua_pushnil(L);
    lua_pushinteger(L, l->quadro);
    return 2;
}

static int L_lutador_hitbox_osso(lua_State *L)
{
    Lutador *l = Arg(L, 1);
    lua_pushboolean(L, l->ent >= 0 && Ent_HitboxOsso(l->ent, luaL_checkstring(L, 2), luaL_checkstring(L, 3), (float)luaL_checknumber(L, 4),
                                                     (float)luaL_checknumber(L, 5), (float)luaL_checknumber(L, 6), (float)luaL_checknumber(L, 7),
                                                     (float)luaL_optnumber(L, 8, 1.0)));
    return 1;
}

static int Mm(float m) { return (int)(m * 1000.0f + (m >= 0.0f ? 0.5f : -0.5f)); }

static int L_lutador_hitbox(lua_State *L)
{
    Lutador *l = Arg(L, 1);
    const char *nome = luaL_checkstring(L, 2);
    const Entidade *e = l->ent >= 0 ? Ent_Pegar(l->ent) : 0;
    int com_estado = !lua_isnoneornil(L, 3), clipe = -1;
    float pos[3] = { 0, 0, 0 }, yaw = 0.0f, quadro = 0.0f;
    if (com_estado) {
        pos[0] = (float)luaL_checkinteger(L, 3) * 0.001f;
        pos[1] = (float)luaL_checkinteger(L, 4) * 0.001f;
        pos[2] = (float)l->z * 0.001f;
        yaw = luaL_checkinteger(L, 5) > 0 ? 1.5707963f : -1.5707963f; /* o mesmo giro do Lut_Passo */
        if (lua_type(L, 6) == LUA_TSTRING) clipe = Lut_ClipePorNome((int)lua_tointeger(L, 1) - 1, lua_tostring(L, 6));
        else if (!lua_isnoneornil(L, 6)) clipe = (int)luaL_checkinteger(L, 6) - 1;
        if (clipe < 0 || !e || e->ator < 0 || clipe >= g_AtoresIa[e->ator].p->clipes_n) {
            lua_pushnil(L);
            return 1;
        }
        quadro = (float)luaL_optinteger(L, 7, 0) * 0.5f; /* os clipes são amostrados a 30 quadros por segundo */
    }
    for (int k = 0; e && k < e->n_hb; k++)
        if (strcmp(e->hb[k].nome, nome) == 0) {
            float p[3];
            if (com_estado) Ent_PosHitboxEm(l->ent, k, pos, yaw, clipe, quadro, p);
            else Ent_PosHitbox(l->ent, k, p);
            lua_pushinteger(L, Mm(p[0]));
            lua_pushinteger(L, Mm(p[1]));
            lua_pushinteger(L, Mm(p[2]));
            lua_pushinteger(L, Mm(e->hb[k].raio));
            return 4;
        }
    lua_pushnil(L);
    return 1;
}

static void Campo(lua_State *L, const char *nome, int v)
{
    lua_pushinteger(L, v);
    lua_setfield(L, -2, nome);
}

static int L_lutador_estado(lua_State *L)
{
    Lutador *l = Arg(L, 1);
    lua_newtable(L);
    Campo(L, "x", l->x);
    Campo(L, "y", l->y);
    Campo(L, "z", l->z);
    Campo(L, "vx", l->vx);
    Campo(L, "vy", l->vy);
    Campo(L, "empurrao", l->ex);
    Campo(L, "lado", l->lado);
    Campo(L, "no_chao", l->no_chao);
    Campo(L, "plataforma", l->plataforma + 1);
    Campo(L, "hitstop", l->hitstop);
    Campo(L, "clipe", l->clipe + 1);
    Campo(L, "quadro", l->quadro);
    Campo(L, "botoes", l->botoes);
    Campo(L, "fisica", l->fisica);
    Campo(L, "porta", l->porta + 1);
    Campo(L, "entrada", l->slot + 1);
    return 1;
}

static int L_lutadores_soma(lua_State *L)
{
    lua_pushinteger(L, (lua_Integer)(int)Lut_Soma());
    return 1;
}

static int L_lutador_portas(lua_State *L)
{
    int mt, ab;
    Lut_Portas(&mt, &ab);
    lua_pushboolean(L, mt);
    lua_pushinteger(L, ab);
    return 2;
}

static int L_arena(lua_State *L)
{
    Lut_Arena((int)luaL_checkinteger(L, 1), (int)luaL_checkinteger(L, 2), (int)luaL_optinteger(L, 3, 0));
    return 0;
}

static int L_plataforma(lua_State *L)
{
    int k = Lut_Plataforma((int)luaL_checkinteger(L, 1), (int)luaL_checkinteger(L, 2), (int)luaL_checkinteger(L, 3));
    if (k < 0) lua_pushnil(L);
    else lua_pushinteger(L, k + 1);
    return 1;
}

static int L_plataformas_limpar(lua_State *L)
{
    (void)L;
    Lut_PlataformasLimpar();
    return 0;
}

static int L_chao_em(lua_State *L)
{
    int q, h = Lut_ChaoEm((int)luaL_checkinteger(L, 1), (int)luaL_checkinteger(L, 2), (int)luaL_checkinteger(L, 3), lua_toboolean(L, 4), &q);
    lua_pushinteger(L, h);
    if (q < 0) lua_pushnil(L);
    else lua_pushinteger(L, q + 1);
    return 2;
}

/* ps2.plano(z) liga o plano do 2.5D (todo lutador fica nele); ps2.plano(false) desliga */
static int L_plano(lua_State *L)
{
    if (lua_isboolean(L, 1) && !lua_toboolean(L, 1)) Lut_Plano(0, 0);
    else Lut_Plano(1, (int)luaL_checkinteger(L, 1));
    return 0;
}

/* ps2.camera_luta(true [, dist_min, dist_max, margem, altura, frente]): a câmera lateral que enquadra os lutadores (em
 * metros; os padrões 6, 22, 1,5, 1 e +1); ps2.camera_luta(false) volta à câmera de antes */
static int L_camera_luta(lua_State *L)
{
    Camera_Luta(lua_toboolean(L, 1), (float)luaL_optnumber(L, 2, 6.0), (float)luaL_optnumber(L, 3, 22.0), (float)luaL_optnumber(L, 4, 1.5),
                (float)luaL_optnumber(L, 5, 1.0), (int)luaL_optinteger(L, 6, 1));
    return 0;
}

/* ps2.lutadores_tela([zerar]) -> os quadros contados, os com algum lutador fora da tela, e o mais longe do meio (px) */
static int L_lutadores_tela(lua_State *L)
{
    if (lua_toboolean(L, 1)) Lut_TelaZerar();
    int q, f, px, py;
    Lut_Tela(&q, &f, &px, &py);
    lua_pushinteger(L, q);
    lua_pushinteger(L, f);
    lua_pushinteger(L, px);
    lua_pushinteger(L, py);
    return 4;
}

/* ps2.cel(alvo, ligar): a luz em faixas (item 55, E1) num ator (o nome do atores.json), num objeto (o nome do modelo da
 * Produção IA) ou no "jogador"; ps2.cel_faixas(n): as faixas (2 a 8) do jogo todo; ps2.contorno(ator, espessura [, r, g,
 * b]): o contorno do ator (em metros; 0 tira; a cor padrão é o preto) */
static int L_cel(lua_State *L)
{
    const char *n = luaL_checkstring(L, 1);
    int ligar = lua_isnone(L, 2) ? 1 : lua_toboolean(L, 2), ok = 0;
    if (strcmp(n, "jogador") == 0) {
        Mundo_JogadorCel(ligar);
        ok = 1;
    } else {
        int t = Ator_PorNome(n);
        if (t >= 0) ok = Mundo_AtorCel(t, ligar);
        else {
            int m = Mundo_ModeloPorNome(n);
            ok = m >= 0 && Mundo_ModeloCel(m, ligar);
        }
    }
    lua_pushboolean(L, ok);
    return 1;
}

/* ps2.rolar_uv(objeto, vs [, vt]) (ROLAUV, 30/11): a textura que corre no objeto (o nome do modelo da Produção IA), em
 * repetições da textura por segundo: o rio, a cachoeira, a esteira, o letreiro; 0, 0 para. Só o cenário parado. */
static int L_rolar_uv(lua_State *L)
{
    int m = Mundo_ModeloPorNome(luaL_checkstring(L, 1));
    float vs = (float)luaL_checknumber(L, 2), vt = lua_isnone(L, 3) ? 0.0f : (float)luaL_checknumber(L, 3);
    lua_pushboolean(L, m >= 0 && Mundo_ModeloRolarUV(m, vs, vt));
    return 1;
}

static int L_cel_faixas(lua_State *L)
{
#ifdef PS2_DESENHO_VU1
    if (!lua_isnone(L, 1)) Vu1_CelFaixas((int)luaL_checkinteger(L, 1));
    lua_pushinteger(L, Vu1_CelFaixasAtual());
#else
    lua_pushinteger(L, 0); /* (só no desenho pela VU1) */
#endif
    return 1;
}

static int L_contorno(lua_State *L)
{
    int t = Ator_PorNome(luaL_checkstring(L, 1));
    lua_pushboolean(L, t >= 0 && Mundo_AtorContorno(t, (float)luaL_checknumber(L, 2), (int)luaL_optinteger(L, 3, 0), (int)luaL_optinteger(L, 4, 0),
                                                   (int)luaL_optinteger(L, 5, 0)) && (Mundo_ContornoNaTela() || luaL_checknumber(L, 2) <= 0));
    return 1;
}

/* ------------------------------------------------------------------ E8: a luta pela rede (luta_rede.h)
 * k = 1 (o jogo; pelo online quando a partida está ligada) ou 2 (o outro lado na rede de mentira do teste). */
static int s_luta_teste; /* 1 = as instâncias 1 e 2 ligadas pela rede de mentira (ps2.luta_teste) */

static LutaRede *Lr(lua_State *L)
{
    int k = (int)luaL_checkinteger(L, 1);
    if (k < 1 || k > 2) luaL_error(L, "luta: a instancia e 1 ou 2");
    return LR_Pegar(k - 1);
}

/* manda o pacote da luta da instância k: pela rede de mentira (o teste) ou pelo online */
static void LutaMandar(int k, RedePacote *p, int confiavel, int quadro)
{
    if (s_luta_teste) LR_TesteMandar(k, p, quadro);
    else if (k == 0) Online_LutaMandar(p, confiavel);
}

/* ps2.luta_rede(k, n, meu [, atraso]): começa a luta de n lutadores; meu = o lutador deste PS2 (no online, a ordem dele
 * na sala: ps2.luta_meu()) */
static int L_luta_rede(lua_State *L)
{
    int k = (int)luaL_checkinteger(L, 1);
    if (k < 1 || k > 2) return luaL_error(L, "luta: a instancia e 1 ou 2");
    LR_Iniciar(k - 1, (int)luaL_checkinteger(L, 2), (int)luaL_checkinteger(L, 3) - 1, (int)luaL_optinteger(L, 4, LR_ATRASO));
    return 0;
}

static int L_luta_meu(lua_State *L)
{
    lua_pushinteger(L, Online_MeuIndice() + 1); /* 0 = fora do online */
    return 1;
}

/* ps2.luta_local(k, q, botoes): o meu botão no quadro local q (vale para q + atraso) sai para os outros */
static int L_luta_local(lua_State *L)
{
    LutaRede *lr = Lr(L);
    int q = (int)luaL_checkinteger(L, 2);
    RedePacote p;
    LR_Local(lr, q, (u16)luaL_checkinteger(L, 3), &p);
    LutaMandar(lr == LR_Pegar(1), &p, 0, q);
    return 0;
}

static int L_luta_pode(lua_State *L)
{
    LutaRede *lr = Lr(L);
    int pode = LR_PodeRodar(lr);
    if (!pode) lr->esperas++;
    lua_pushboolean(L, pode);
    return 1;
}

static int L_luta_entradas(lua_State *L)
{
    LutaRede *lr = Lr(L);
    u16 b[LUT_MAX];
    LR_Entradas(lr, (int)luaL_checkinteger(L, 2), b);
    for (int i = 0; i < LUT_MAX; i++) lua_pushinteger(L, b[i]);
    return LUT_MAX;
}

static int L_luta_rodou(lua_State *L)
{
    LR_Rodou(Lr(L));
    return 0;
}

static int L_luta_rodado(lua_State *L)
{
    lua_pushinteger(L, Lr(L)->rodado);
    return 1;
}

static int L_luta_volta(lua_State *L)
{
    int v = LR_Volta(Lr(L));
    if (v < 0) lua_pushnil(L);
    else lua_pushinteger(L, v);
    return 1;
}

static int L_luta_final(lua_State *L)
{
    lua_pushboolean(L, LR_Final(Lr(L), (int)luaL_checkinteger(L, 2)));
    return 1;
}

/* ps2.luta_soma(k, f, soma): a soma do estado do quadro f (já final) vai para os outros e é conferida com a deles */
static int L_luta_soma(lua_State *L)
{
    LutaRede *lr = Lr(L);
    RedePacote p;
    int f = (int)luaL_checkinteger(L, 2);
    if (LR_Soma(lr, f, (u32)(int)luaL_checkinteger(L, 3), &p)) LutaMandar(lr == LR_Pegar(1), &p, 1, f);
    return 0;
}

static int L_luta_info(lua_State *L)
{
    LutaRede *lr = Lr(L);
    lua_newtable(L);
    Campo(L, "rodado", lr->rodado);
    Campo(L, "previstos", lr->previstos);
    Campo(L, "errados", lr->errados);
    Campo(L, "voltas", lr->voltas);
    Campo(L, "maior_volta", lr->maior_volta);
    Campo(L, "esperas", lr->esperas);
    Campo(L, "recebidos", lr->recebidos);
    Campo(L, "velhos", lr->velhos);
    Campo(L, "conferidas", lr->conferidas);
    Campo(L, "diferentes", lr->diferentes);
    Campo(L, "primeira_diferenca", lr->primeira_diferenca);
    return 1;
}

/* ps2.luta_teste(perfil [, semente]): liga as instâncias 1 e 2 pela rede de mentira (0 casa, 1 ruim, 2 o pedido 52);
 * ps2.luta_teste(false) desliga; ps2.luta_trocar(q) entrega o que chegou até o quadro q; ps2.luta_numeros() -> mandados,
 * perdidos, estragados, entregues */
static int L_luta_teste(lua_State *L)
{
    if (lua_isboolean(L, 1) && !lua_toboolean(L, 1)) s_luta_teste = 0;
    else {
        LR_TesteLigar((int)luaL_checkinteger(L, 1), (u32)luaL_optinteger(L, 2, 0x55AA55));
        s_luta_teste = 1;
    }
    return 0;
}

static int L_luta_trocar(lua_State *L)
{
    int q = (int)luaL_checkinteger(L, 1);
    RedePacote p;
    for (int k = 0; k < 2; k++)
        while (LR_TesteChegou(k, q, &p)) {
            if (p.tipo == RP_BOTOES) LR_Receber(LR_Pegar(k), p.de, &p);
            else LR_SomaRecebida(LR_Pegar(k), &p);
        }
    return 0;
}

static int L_luta_numeros(lua_State *L)
{
    int m, pe, e, en;
    LR_TesteNumeros(&m, &pe, &e, &en);
    lua_pushinteger(L, m);
    lua_pushinteger(L, pe);
    lua_pushinteger(L, e);
    lua_pushinteger(L, en);
    return 4;
}

static int L_dados(lua_State *L)
{
    int t = 0;
    const unsigned char *b = Dados_Ler(luaL_checkstring(L, 1), &t);
    if (b) lua_pushlstring(L, (const char *)b, (size_t)t);
    else lua_pushnil(L);
    return 1;
}

static int L_relogio(lua_State *L)
{
    lua_pushinteger(L, (lua_Integer)(int)cpu_ticks());
    return 1;
}

static int L_us(lua_State *L)
{
    u32 a = (u32)(int)luaL_checkinteger(L, 1), b = (u32)(int)luaL_checkinteger(L, 2);
    lua_pushinteger(L, (lua_Integer)((b - a) / 295u)); /* o relógio do EE: 294,912 MHz */
    return 1;
}

const luaL_Reg g_ApiLuta[] = {
    { "lutadores", L_lutadores }, { "lutador_corpo", L_lutador_corpo }, { "lutador_botoes", L_lutador_botoes },
    { "lutador_por_botoes", L_lutador_por_botoes }, { "lutador_pos", L_lutador_pos }, { "lutador_vel", L_lutador_vel },
    { "lutador_empurrar", L_lutador_empurrar }, { "lutador_lado", L_lutador_lado }, { "lutador_fisica", L_lutador_fisica },
    { "lutador_hitstop", L_lutador_hitstop }, { "lutador_clipe", L_lutador_clipe }, { "lutador_quadro", L_lutador_quadro },
    { "lutador_hitbox_osso", L_lutador_hitbox_osso }, { "lutador_hitbox", L_lutador_hitbox }, { "lutador_estado", L_lutador_estado },
    { "lutadores_soma", L_lutadores_soma }, { "lutador_portas", L_lutador_portas }, { "arena", L_arena }, { "plataforma", L_plataforma },
    { "plataformas_limpar", L_plataformas_limpar }, { "chao_em", L_chao_em }, { "dados", L_dados }, { "relogio", L_relogio }, { "us", L_us },
    { "plano", L_plano }, { "camera_luta", L_camera_luta }, { "lutadores_tela", L_lutadores_tela }, { "cel", L_cel }, { "rolar_uv", L_rolar_uv },
    { "cel_faixas", L_cel_faixas }, { "contorno", L_contorno }, { "luta_rede", L_luta_rede }, { "luta_meu", L_luta_meu },
    { "luta_local", L_luta_local }, { "luta_pode", L_luta_pode }, { "luta_entradas", L_luta_entradas }, { "luta_rodou", L_luta_rodou },
    { "luta_rodado", L_luta_rodado }, { "luta_volta", L_luta_volta }, { "luta_final", L_luta_final }, { "luta_soma", L_luta_soma },
    { "luta_info", L_luta_info }, { "luta_teste", L_luta_teste }, { "luta_trocar", L_luta_trocar }, { "luta_numeros", L_luta_numeros },
    { NULL, NULL }
};
