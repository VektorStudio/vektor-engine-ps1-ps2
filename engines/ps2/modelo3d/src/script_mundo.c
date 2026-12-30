/*
 * O Lua do mundo que se mexe (o bloco MV, 28/11/2026): as tabelas ps2.ia (MV6), ps2.veiculo e ps2.transito (MV9). Fica
 * fora do script.c (como o script_luta.c): o script.c só chama Script_Mundo depois de criar a tabela ps2. As entidades e
 * os veículos contam de 1, como no resto do ps2.entidade_*.
 *   ps2.ia.cone(id, graus)      o cone da visão (0 ou 360 = em volta toda)
 *   ps2.ia.fuga(id, fracao)     foge com a vida na fração do máximo ou menos (0 = nunca)
 *   ps2.ia.ouvir(x, z, raio)    o som: quem ouve vai procurar pelo caminho; devolve quantos ouviram
 *   ps2.ia.estado(id)           "parado", "patrulha", "perseguir", "fugir", "procurar"...
 *   ps2.veiculo.criar(t)        t: todos os campos do VeiculoParams (veiculo.h; os números são do jogo, sem padrão) e
 *                               x, y, z, rumo; pneu, torque e relacao são listas. Devolve o id (até VEICULO_VAGAS).
 *   ps2.veiculo.dirigir(id)     um quadro pelo DualShock (R2, L2 e a ré, R1, o analógico) no chão do terreno
 *   ps2.veiculo.passo(id, acelerador, freio, volante, freio_mao, re)   um quadro com o controle dado
 *   ps2.veiculo.info(id)        {x, y, z, rumo, vel, rpm, marcha, dano, tombado, escorregando}
 *   ps2.veiculo.desvirar(id), ps2.veiculo.apagar(id)
 *   ps2.veiculo.pode_entrar(id, x, z) -> true/false; ps2.veiculo.saida(id) -> x, y, z
 *   ps2.veiculo.camera_yaw(id, yaw) -> o yaw da câmera que segue no próximo quadro
 *   ps2.transito.malha(dados)   o RUA1 do Studio (Ps2Malha.Gravar) numa string; tira os carros
 *   ps2.transito.params(t)      {a_max, b, T, s0, comprimento, largura, fator_min} (os do IDM são do jogo)
 *   ps2.transito.zonas(lista)   {x0, z0, x1, z1, carros = {24 números}, pessoas = {24}} (até TRANSITO_ZONAS_LUA)
 *   ps2.transito.passo(jx, jz, olhar_x, olhar_z, hora, raio_nasce, raio_some)   povoa pelo orçamento e anda um quadro
 *   ps2.transito.quantos() -> n; ps2.transito.carro(i) -> x, z, rumo, v (i de 1 a TRANSITO_MAX; nil = vaga livre)
 *   ps2.transito.us() -> o EE do último passo em microssegundos (0 no PC)
 */
#include "entidade.h"
#include "veiculo.h"
#include "transito.h"
#include "terreno.h"

#include <stdio.h>
#include <string.h>
#include <lua.h>
#include <lauxlib.h>

#define VEICULO_VAGAS 4
#define TRANSITO_ZONAS_LUA 16
#define RUA_MAX_BYTES 65536

static int Id(lua_State *L)
{
    int id = (int)luaL_checkinteger(L, 1) - 1;
    if (!Ent_Pegar(id)) luaL_error(L, "a entidade %d nao existe", id + 1);
    return id;
}

static int L_cone(lua_State *L)
{
    Ent_Cone(Id(L), (float)luaL_checknumber(L, 2));
    return 0;
}

static int L_fuga(lua_State *L)
{
    Ent_Fuga(Id(L), (float)luaL_checknumber(L, 2));
    return 0;
}

static int L_ouvir(lua_State *L)
{
    lua_pushinteger(L, Ent_Ouvir((float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3)));
    return 1;
}

static int L_estado(lua_State *L)
{
    lua_pushstring(L, Ent_NomeEstado(Ent_Pegar(Id(L))->estado));
    return 1;
}

static const luaL_Reg IA[] = {
    { "cone", L_cone }, { "fuga", L_fuga }, { "ouvir", L_ouvir }, { "estado", L_estado }, { NULL, NULL },
};

/* ------------------------------------------------------------------ ps2.veiculo (MV9) */

static Veiculo s_v[VEICULO_VAGAS];
static VeiculoParams s_vp[VEICULO_VAGAS];
static int s_vusado[VEICULO_VAGAS];

/* a conferência do LUAMUNDO testa as chamadas do Lua num chão plano (o carro nasce em y 0,65): no relevo da sala ele
 * nascia dentro do morro e a física o jogava longe (22688 m/s no relevo extremo do gate da junção, 29/11) */
static int s_chao_plano;

static float ChaoTerreno(float x, float z, void *u)
{
    (void)u;
    return s_chao_plano ? 0.0f : Terreno_Altura(x, z);
}

static const VeiculoMundo s_mundo = { ChaoTerreno, 0, 0, 0 };

static int VId(lua_State *L)
{
    int id = (int)luaL_checkinteger(L, 1) - 1;
    if (id < 0 || id >= VEICULO_VAGAS || !s_vusado[id]) luaL_error(L, "o veiculo %d nao existe", id + 1);
    return id;
}

/* o campo numérico obrigatório t.nome (sem padrão: os números do carro são do jogo) */
static float Campo(lua_State *L, int t, const char *nome)
{
    lua_getfield(L, t, nome);
    if (!lua_isnumber(L, -1)) luaL_error(L, "ps2.veiculo.criar: falta o numero '%s'", nome);
    float v = (float)lua_tonumber(L, -1);
    lua_pop(L, 1);
    return v;
}

static void Lista(lua_State *L, int t, const char *nome, float *v, int n)
{
    lua_getfield(L, t, nome);
    if (!lua_istable(L, -1)) luaL_error(L, "ps2.veiculo.criar: falta a lista '%s'", nome);
    for (int i = 0; i < n; i++) {
        lua_rawgeti(L, -1, i + 1);
        if (!lua_isnumber(L, -1)) luaL_error(L, "ps2.veiculo.criar: a lista '%s' precisa de %d numeros", nome, n);
        v[i] = (float)lua_tonumber(L, -1);
        lua_pop(L, 1);
    }
    lua_pop(L, 1);
}

static int L_vcriar(lua_State *L)
{
    luaL_checktype(L, 1, LUA_TTABLE);
    int id = -1;
    for (int i = 0; i < VEICULO_VAGAS && id < 0; i++)
        if (!s_vusado[i]) id = i;
    if (id < 0) luaL_error(L, "ps2.veiculo.criar: as %d vagas estao cheias", VEICULO_VAGAS);
    VeiculoParams *p = &s_vp[id];
    memset(p, 0, sizeof *p);
    p->massa = Campo(L, 1, "massa");
    p->comprimento = Campo(L, 1, "comprimento");
    p->largura = Campo(L, 1, "largura");
    p->altura = Campo(L, 1, "altura");
    p->eixo_frente = Campo(L, 1, "eixo_frente");
    p->eixo_tras = Campo(L, 1, "eixo_tras");
    p->bitola = Campo(L, 1, "bitola");
    p->montagem = Campo(L, 1, "montagem");
    p->raio_roda = Campo(L, 1, "raio_roda");
    p->mola = Campo(L, 1, "mola");
    p->amortecedor = Campo(L, 1, "amortecedor");
    p->curso = Campo(L, 1, "curso");
    p->atrito = Campo(L, 1, "atrito");
    p->atrito_deslize = Campo(L, 1, "atrito_deslize");
    Lista(L, 1, "pneu", p->pneu, VEICULO_PNEU_PONTOS);
    p->torque_max = Campo(L, 1, "torque_max");
    Lista(L, 1, "torque", p->torque, VEICULO_TORQUE_PONTOS);
    p->rpm_lenta = Campo(L, 1, "rpm_lenta");
    p->rpm_max = Campo(L, 1, "rpm_max");
    p->rpm_sobe = Campo(L, 1, "rpm_sobe");
    p->rpm_desce = Campo(L, 1, "rpm_desce");
    p->marchas = (int)Campo(L, 1, "marchas");
    if (p->marchas < 1 || p->marchas > VEICULO_MARCHAS) luaL_error(L, "ps2.veiculo.criar: de 1 a %d marchas", VEICULO_MARCHAS);
    Lista(L, 1, "relacao", p->relacao, p->marchas);
    p->relacao_re = Campo(L, 1, "relacao_re");
    p->diferencial = Campo(L, 1, "diferencial");
    p->eficiencia = Campo(L, 1, "eficiencia");
    p->freio_max = Campo(L, 1, "freio_max");
    p->freio_frente = Campo(L, 1, "freio_frente");
    p->volante_max = Campo(L, 1, "volante_max");
    p->arrasto = Campo(L, 1, "arrasto");
    p->rolamento = Campo(L, 1, "rolamento");
    p->restituicao = Campo(L, 1, "restituicao");
    p->dano_limiar = Campo(L, 1, "dano_limiar");
    p->dano_total = Campo(L, 1, "dano_total");
    if (p->massa <= 0.0f || p->raio_roda <= 0.0f || p->comprimento <= 0.0f) luaL_error(L, "ps2.veiculo.criar: massa, raio_roda e comprimento acima de 0");
    Veiculo_Iniciar(&s_v[id], p, Campo(L, 1, "x"), Campo(L, 1, "y"), Campo(L, 1, "z"), Campo(L, 1, "rumo"));
    s_vusado[id] = 1;
    lua_pushinteger(L, id + 1);
    return 1;
}

static int L_vdirigir(lua_State *L)
{
    int id = VId(L);
    VeiculoControle c;
    Veiculo_DoControle(&s_v[id], &g_Controle, &c);
    Veiculo_Passo(&s_v[id], &s_vp[id], &c, &s_mundo);
    return 0;
}

static int L_vpasso(lua_State *L)
{
    int id = VId(L);
    VeiculoControle c;
    c.acelerador = (float)luaL_optnumber(L, 2, 0.0);
    c.freio = (float)luaL_optnumber(L, 3, 0.0);
    c.volante = (float)luaL_optnumber(L, 4, 0.0);
    c.freio_mao = lua_toboolean(L, 5);
    c.re = lua_toboolean(L, 6);
    Veiculo_Passo(&s_v[id], &s_vp[id], &c, &s_mundo);
    return 0;
}

static void Num(lua_State *L, const char *nome, float v)
{
    lua_pushnumber(L, (lua_Number)v);
    lua_setfield(L, -2, nome);
}

static int L_vinfo(lua_State *L)
{
    const Veiculo *v = &s_v[VId(L)];
    lua_createtable(L, 0, 10);
    Num(L, "x", v->pos[0]);
    Num(L, "y", v->pos[1]);
    Num(L, "z", v->pos[2]);
    Num(L, "rumo", Veiculo_Rumo(v));
    Num(L, "vel", Veiculo_Velocidade(v));
    Num(L, "rpm", v->rpm);
    Num(L, "dano", v->dano);
    lua_pushinteger(L, v->marcha + 1);
    lua_setfield(L, -2, "marcha");
    lua_pushboolean(L, v->tombado);
    lua_setfield(L, -2, "tombado");
    lua_pushboolean(L, v->escorregando);
    lua_setfield(L, -2, "escorregando");
    return 1;
}

static int L_vdesvirar(lua_State *L)
{
    int id = VId(L);
    Veiculo_Desvirar(&s_v[id], &s_vp[id], &s_mundo);
    return 0;
}

static int L_vapagar(lua_State *L)
{
    s_vusado[VId(L)] = 0;
    return 0;
}

static int L_vpode(lua_State *L)
{
    int id = VId(L);
    float j[3] = { (float)luaL_checknumber(L, 2), 0.0f, (float)luaL_checknumber(L, 3) };
    lua_pushboolean(L, Veiculo_PodeEntrar(&s_v[id], &s_vp[id], j));
    return 1;
}

static int L_vsaida(lua_State *L)
{
    int id = VId(L);
    float j[3];
    Veiculo_Saida(&s_v[id], &s_vp[id], &s_mundo, j);
    lua_pushnumber(L, (lua_Number)j[0]);
    lua_pushnumber(L, (lua_Number)j[1]);
    lua_pushnumber(L, (lua_Number)j[2]);
    return 3;
}

static int L_vcamera(lua_State *L)
{
    int id = VId(L);
    lua_pushnumber(L, (lua_Number)Veiculo_CameraYaw(&s_v[id], (float)luaL_checknumber(L, 2)));
    return 1;
}

static const luaL_Reg VEICULO[] = {
    { "criar", L_vcriar }, { "dirigir", L_vdirigir }, { "passo", L_vpasso }, { "info", L_vinfo }, { "desvirar", L_vdesvirar },
    { "apagar", L_vapagar }, { "pode_entrar", L_vpode }, { "saida", L_vsaida }, { "camera_yaw", L_vcamera }, { NULL, NULL },
};

/* ------------------------------------------------------------------ ps2.transito (MV9) */

static unsigned int s_rua[RUA_MAX_BYTES / 4]; /* o RUA1 copiado (alinhado a 4: a string do Lua não garante) */
static TransitoZona s_zonas[TRANSITO_ZONAS_LUA];

static int L_tmalha(lua_State *L)
{
    size_t n;
    const char *d = luaL_checklstring(L, 1, &n);
    if (n > sizeof s_rua) luaL_error(L, "ps2.transito.malha: o RUA1 passa de %d bytes", RUA_MAX_BYTES);
    memcpy(s_rua, d, n);
    lua_pushboolean(L, Transito_Malha(s_rua, (int)n));
    return 1;
}

static int L_tparams(lua_State *L)
{
    luaL_checktype(L, 1, LUA_TTABLE);
    TransitoParams p;
    p.a_max = Campo(L, 1, "a_max");
    p.b = Campo(L, 1, "b");
    p.T = Campo(L, 1, "T");
    p.s0 = Campo(L, 1, "s0");
    p.comprimento = Campo(L, 1, "comprimento");
    p.largura = Campo(L, 1, "largura");
    p.fator_min = Campo(L, 1, "fator_min");
    Transito_Params(&p);
    return 0;
}

static int L_tzonas(lua_State *L)
{
    luaL_checktype(L, 1, LUA_TTABLE);
    int n = (int)lua_rawlen(L, 1);
    if (n > TRANSITO_ZONAS_LUA) luaL_error(L, "ps2.transito.zonas: ate %d zonas", TRANSITO_ZONAS_LUA);
    memset(s_zonas, 0, sizeof s_zonas);
    for (int i = 0; i < n; i++) {
        lua_rawgeti(L, 1, i + 1);
        int t = lua_gettop(L);
        TransitoZona *z = &s_zonas[i];
        z->min[0] = Campo(L, t, "x0");
        z->min[1] = Campo(L, t, "z0");
        z->max[0] = Campo(L, t, "x1");
        z->max[1] = Campo(L, t, "z1");
        float h[24];
        Lista(L, t, "carros", h, 24);
        for (int k = 0; k < 24; k++) z->carros[k] = (unsigned char)(h[k] < 0.0f ? 0.0f : (h[k] > 255.0f ? 255.0f : h[k]));
        Lista(L, t, "pessoas", h, 24);
        for (int k = 0; k < 24; k++) z->pessoas[k] = (unsigned char)(h[k] < 0.0f ? 0.0f : (h[k] > 255.0f ? 255.0f : h[k]));
        lua_pop(L, 1);
    }
    Transito_Zonas(s_zonas, n);
    return 0;
}

static int L_tpasso(lua_State *L)
{
    float j[2] = { (float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2) };
    float o[2] = { (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4) };
    int quer = Transito_Orcamento(j[0], j[1], (int)luaL_checkinteger(L, 5), 0);
    Transito_Povoar(j, o, (float)luaL_checknumber(L, 6), (float)luaL_checknumber(L, 7), quer);
    Transito_Passo();
    return 0;
}

static int L_tquantos(lua_State *L)
{
    lua_pushinteger(L, Transito_Ativos());
    return 1;
}

static int L_tcarro(lua_State *L)
{
    const TransitoCarro *c = Transito_Carro((int)luaL_checkinteger(L, 1) - 1);
    if (!c) return 0;
    lua_pushnumber(L, (lua_Number)c->x);
    lua_pushnumber(L, (lua_Number)c->z);
    lua_pushnumber(L, (lua_Number)c->rumo);
    lua_pushnumber(L, (lua_Number)c->v);
    return 4;
}

static int L_tus(lua_State *L)
{
    lua_pushinteger(L, (lua_Integer)(((unsigned long long)Transito_Ticks() * 1000ull) / 294912ull));
    return 1;
}

static const luaL_Reg TRANSITO[] = {
    { "malha", L_tmalha }, { "params", L_tparams }, { "zonas", L_tzonas }, { "passo", L_tpasso }, { "quantos", L_tquantos },
    { "carro", L_tcarro }, { "us", L_tus }, { NULL, NULL },
};

/* Com a tabela ps2 no topo da pilha: põe nela as tabelas do mundo que se mexe. */
void Script_Mundo(lua_State *L)
{
    luaL_newlib(L, IA);
    lua_setfield(L, -2, "ia");
    luaL_newlib(L, VEICULO);
    lua_setfield(L, -2, "veiculo");
    luaL_newlib(L, TRANSITO);
    lua_setfield(L, -2, "transito");
}

/* ------------------------------------------------------------------ LUAMUNDO: o autoteste pelo Lua */

/* um carro de teste (os números do s_teste do veiculo.c), um anel de 4 faixas de 250 m montado em string.pack (o mesmo
 * RUA1 do Ps2Malha.Gravar) e a zona de 6 carros às 8 h */
static const char TESTE[] =
    "local p = { massa = 1200, comprimento = 4.4, largura = 1.8, altura = 1.4, eixo_frente = 1.2, eixo_tras = 1.4,\n"
    "  bitola = 1.5, montagem = 0.2, raio_roda = 0.3, mola = 30000, amortecedor = 3000, curso = 0.15, atrito = 1.0,\n"
    "  atrito_deslize = 0.7, pneu = { 0, 0.35, 0.65, 0.85, 0.97, 1, 0.98, 0.95 }, torque_max = 200,\n"
    "  torque = { 0.6, 0.75, 0.88, 0.97, 1, 0.97, 0.9, 0.8 }, rpm_lenta = 900, rpm_max = 6500, rpm_sobe = 6000,\n"
    "  rpm_desce = 2500, marchas = 5, relacao = { 3.5, 2.1, 1.4, 1.0, 0.8 }, relacao_re = 3.3, diferencial = 3.9,\n"
    "  eficiencia = 0.85, freio_max = 20000, freio_frente = 0.6, volante_max = 0.6, arrasto = 0, rolamento = 0,\n"
    "  restituicao = 0.3, dano_limiar = 6000, dano_total = 30000, x = 0, y = 0.65, z = 0, rumo = 0 }\n"
    "local v = ps2.veiculo.criar(p)\n"
    "for i = 1, 120 do ps2.veiculo.passo(v, 0, 0, 0, false, false) end\n"
    "local parado = ps2.veiculo.info(v)\n"
    "local pode = ps2.veiculo.pode_entrar(v, parado.x - 1.5, parado.z)\n"
    "for i = 1, 120 do ps2.veiculo.passo(v, 1, 0, 0, false, false) end\n"
    "local info = ps2.veiculo.info(v)\n"
    "local sx, sy, sz = ps2.veiculo.saida(v)\n"
    "local yaw = ps2.veiculo.camera_yaw(v, 0)\n"
    "local falta = pcall(ps2.veiculo.criar, { massa = 1 })\n"
    "ps2.veiculo.apagar(v)\n"
    "local nos = string.pack('<ffhH ffhH ffhH ffhH', 0, 0, -1, 0, 0, 250, -1, 0, 250, 250, -1, 0, 250, 0, -1, 0)\n"
    "local function faixa(de, para, ix, iz, fx, fz, pri)\n"
    "  return string.pack('<HHffffffHHHHHH', de, para, ix, iz, fx, fz, 15, 250, 0, de, 0, pri, 1, 0) end\n"
    "local rua = string.pack('<I4HHHH', 0x31415552, 4, 4, 4, 0) .. nos .. faixa(0, 1, 0, 0, 0, 250, 0) ..\n"
    "  faixa(1, 2, 0, 250, 250, 250, 1) .. faixa(2, 3, 250, 250, 250, 0, 2) .. faixa(3, 0, 250, 0, 0, 0, 3) ..\n"
    "  string.pack('<HHHH', 1, 2, 3, 0)\n"
    "local abriu = ps2.transito.malha(rua)\n"
    "ps2.transito.params { a_max = 0.73, b = 1.67, T = 1.6, s0 = 2, comprimento = 5, largura = 1.8, fator_min = 0.8 }\n"
    "local h = {} for k = 1, 24 do h[k] = 0 end h[9] = 6\n"
    "ps2.transito.zonas { { x0 = -10, z0 = -10, x1 = 260, z1 = 260, carros = h, pessoas = h } }\n"
    "for i = 1, 120 do ps2.transito.passo(0, 0, 0, 1, 8, 60, 400) end\n"
    "local n, x1 = ps2.transito.quantos(), ps2.transito.carro(1)\n"
    "ps2.transito.malha(string.pack('<I4HHHH', 0, 0, 0, 0, 0))\n"
    "ps2.transito.zonas {}\n"
    "return info.vel, info.marcha, pode, sy, yaw, falta, abriu, n, x1 ~= nil\n";

int Script_MundoConferir(lua_State *L, char *msg, int max)
{
    s_chao_plano = 1;
    int rodou = luaL_loadbuffer(L, TESTE, sizeof TESTE - 1, "=luamundo") == LUA_OK && lua_pcall(L, 0, 9, 0) == LUA_OK;
    s_chao_plano = 0;
    if (!rodou) {
        snprintf(msg, (size_t)max, "erro: %.150s", lua_tostring(L, -1));
        return 0;
    }
    float vel = (float)lua_tonumber(L, 1), sy = (float)lua_tonumber(L, 4), yaw = (float)lua_tonumber(L, 5);
    int marcha = (int)lua_tointeger(L, 2), pode = lua_toboolean(L, 3), falta = lua_toboolean(L, 6), abriu = lua_toboolean(L, 7);
    int n = (int)lua_tointeger(L, 8), tem = lua_toboolean(L, 9);
    int ok = vel > 2.0f && marcha >= 1 && pode && !falta && abriu && n == 6 && tem && yaw > 0.0f;
    snprintf(msg, (size_t)max,
             "ps2.veiculo: 2 s de acelerador a %.2f m/s na marcha %d, entra pela porta=%d, sai no chao y=%.2f, a camera yaw %.2f,"
             " criar sem os numeros da erro=%d; ps2.transito: a malha em string.pack abriu=%d, %d carros na zona (quer 6), o"
             " carro 1 %s%s",
             (double)vel, marcha, pode, (double)sy, (double)yaw, !falta, abriu, n, tem ? "existe" : "NAO existe", ok ? "" : " falhou");
    return ok;
}
