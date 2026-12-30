/* O Lua do jogo 2D do PS2 (ver script.h). */
#include "script.h"
#include "fps.h"
#include "arena.h"

#include <stdio.h>
#include <string.h>
#include <ctype.h>
#include <lua.h>
#include <lauxlib.h>
#include <lualib.h>

#define SCRIPT_MEMORIA (512 * 1024)
static unsigned char s_mem_lua[SCRIPT_MEMORIA] __attribute__((aligned(16)));
static Arena s_arena;
static lua_State *s_L;
static N2Mundo *s_m;
static ScriptLog s_log;
static int s_rodando;
static unsigned int s_apertados;

static void *Alocar(void *ud, void *ptr, size_t osize, size_t nsize)
{
    (void)osize;
    return Arena_Realocar((Arena *)ud, ptr, nsize);
}

static int L_log(lua_State *L)
{
    if (s_log) s_log("PS2ENGINE:LUA %.220s", luaL_checkstring(L, 1));
    return 0;
}

static int L_fps(lua_State *L)
{
    int f, pior, ultimo;
    Fps_Medida(&f, &pior, &ultimo);
    lua_pushinteger(L, f);
    lua_pushnumber(L, (lua_Number)pior / (lua_Number)1000);
    lua_pushnumber(L, (lua_Number)ultimo / (lua_Number)1000);
    return 3;
}

static int L_fps_mostrar(lua_State *L)
{
    Fps_Mostrar(lua_isnoneornil(L, 1) ? 1 : lua_toboolean(L, 1));
    return 0;
}

static int L_tempos(lua_State *L)
{
    for (int i = 0; i < 4; i++) lua_pushinteger(L, 0);
    return 4;
}

static int Igual(const char *a, const char *b)
{
    while (*a && *b && toupper((unsigned char)*a) == toupper((unsigned char)*b)) { a++; b++; }
    return *a == 0 && *b == 0;
}

static N2Obj *Jogador(void)
{
    for (int i = 0; s_m && i < s_m->nobj; i++)
        if (s_m->obj[i].tipo == N2O_JOGADOR) return &s_m->obj[i];
    return 0;
}

static int L_ir(lua_State *L)
{
    int n = -1;
    if (!s_m) return 0;
    if (lua_type(L, 1) == LUA_TNUMBER) n = (int)lua_tointeger(L, 1) - 1;
    else {
        const char *nome = luaL_checkstring(L, 1);
        for (int i = 0; i < s_m->jogo->nfases; i++)
            if (Igual(s_m->jogo->fases[i].nome, nome)) n = i;
    }
    if (n < 0 || n >= s_m->jogo->nfases) return luaL_error(L, "ps2.ir: a fase nao existe");
    if (s_m->fase != &s_m->jogo->fases[n] || s_m->estado != N2E_JOGO) N2_Fase(s_m, n);
    if (!lua_isnoneornil(L, 2)) {
        int x = (int)luaL_checknumber(L, 2);
        N2Obj *j = Jogador();
        if (s_m->fase->genero == N2_NAVINHA) {
            s_m->cam_x = x << N2_FX;
            if (j) j->x = (x + 40) << N2_FX;
        } else if (j) {
            j->x = x << N2_FX;
            j->vx = j->vy = 0;
        }
    }
    return 0;
}

static int L_fase(lua_State *L)
{
    if (s_m && s_m->fase && s_m->estado != N2E_TITULO) lua_pushstring(L, s_m->fase->nome);
    else lua_pushnil(L);
    return 1;
}

static int L_estado(lua_State *L)
{
    static const char *const nomes[] = { "titulo", "jogo", "pausa", "fim", "vitoria" };
    lua_pushstring(L, s_m && s_m->estado >= 0 && s_m->estado <= 4 ? nomes[s_m->estado] : "titulo");
    return 1;
}

static int L_pontos(lua_State *L)
{
    lua_pushinteger(L, s_m ? s_m->pontos : 0);
    lua_pushinteger(L, s_m ? s_m->vidas : 0);
    return 2;
}

static int L_jogador(lua_State *L)
{
    N2Obj *j = Jogador();
    if (!j) return 0;
    lua_pushinteger(L, j->x >> N2_FX);
    lua_pushinteger(L, j->y >> N2_FX);
    return 2;
}

static int L_apertar(lua_State *L)
{
    const char *s = luaL_checkstring(L, 1);
    static const struct { const char *nome; unsigned bit; } B[] = {
        { "esq", N2B_ESQ }, { "dir", N2B_DIR }, { "cima", N2B_CIMA }, { "baixo", N2B_BAIXO },
        { "a", N2B_A }, { "b", N2B_B }, { "start", N2B_START }, { "select", N2B_SELECT },
    };
    char palavra[16];
    while (*s) {
        int n = 0;
        while (*s == ' ') s++;
        while (*s && *s != ' ' && n < 15) palavra[n++] = *s++;
        palavra[n] = 0;
        for (unsigned i = 0; i < sizeof B / sizeof B[0]; i++)
            if (n && Igual(B[i].nome, palavra)) s_apertados |= B[i].bit;
    }
    return 0;
}

static const luaL_Reg API[] = {
    { "log", L_log }, { "fps", L_fps }, { "fps_mostrar", L_fps_mostrar }, { "tempos", L_tempos }, { "ir", L_ir },
    { "fase", L_fase }, { "estado", L_estado }, { "pontos", L_pontos }, { "jogador", L_jogador }, { "apertar", L_apertar },
    { NULL, NULL },
};

static lua_State *Abrir(void)
{
    Arena_Iniciar(&s_arena, s_mem_lua, sizeof s_mem_lua);
    lua_State *L = lua_newstate(Alocar, &s_arena);
    if (!L) return NULL;
    static const luaL_Reg libs[] = {
        { LUA_GNAME, luaopen_base }, { LUA_TABLIBNAME, luaopen_table }, { LUA_STRLIBNAME, luaopen_string },
        { LUA_MATHLIBNAME, luaopen_math },
    };
    for (unsigned i = 0; i < sizeof libs / sizeof libs[0]; i++) {
        luaL_requiref(L, libs[i].name, libs[i].func, 1);
        lua_pop(L, 1);
    }
    luaL_newlib(L, API);
    lua_setglobal(L, "ps2");
    lua_pushnil(L);
    lua_setglobal(L, "dofile");
    lua_pushnil(L);
    lua_setglobal(L, "loadfile");
    return L;
}

static int Chamar(const char *nome, int nargs)
{
    lua_getglobal(s_L, nome);
    if (!lua_isfunction(s_L, -1)) {
        lua_pop(s_L, 1 + nargs);
        return 1;
    }
    lua_insert(s_L, -1 - nargs);
    if (lua_pcall(s_L, nargs, 0, 0) != LUA_OK) {
        if (s_log) s_log("PS2ENGINE:LUAJOGO FAIL erro em %s(): %.180s", nome, lua_tostring(s_L, -1));
        lua_pop(s_L, 1);
        s_rodando = 0;
        return 0;
    }
    return 1;
}

int Script_Iniciar(N2Mundo *m, ScriptLog log)
{
    s_m = m;
    s_log = log;
    s_rodando = 0;
    if (g_ScriptJogoTamanho <= 0) return 0;
    s_L = Abrir();
    if (!s_L) {
        if (log) log("PS2ENGINE:LUAJOGO FAIL sem memoria para o Lua");
        return 0;
    }
    if (luaL_loadbuffer(s_L, g_ScriptJogo, (size_t)g_ScriptJogoTamanho, "=scripts/jogo.lua") != LUA_OK ||
        lua_pcall(s_L, 0, 0, 0) != LUA_OK) {
        if (log) log("PS2ENGINE:LUAJOGO FAIL %.200s", lua_tostring(s_L, -1));
        lua_pop(s_L, 1);
        return 0;
    }
    s_rodando = 1;
    if (!Chamar("iniciar", 0)) return 0;
    if (log) log("PS2ENGINE:LUAJOGO OK scripts/jogo.lua (%d bytes) rodando", g_ScriptJogoTamanho);
    return 1;
}

unsigned int Script_Quadro(int n)
{
    s_apertados = 0;
    if (!s_rodando) return 0;
    lua_pushinteger(s_L, n);
    Chamar("quadro", 1);
    return s_apertados;
}

int Script_Teste(char *msg, int max)
{
    static const char TESTE[] =
        "local f, p, u = ps2.fps()\n"
        "local t = {} for i = 1, 100 do t[i] = i * i end\n"
        "return #t, t[100], type(f), ps2.estado(), string.format('%d', 7 * 6)\n";
    lua_State *L = Abrir();
    if (!L) {
        snprintf(msg, (size_t)max, "sem memoria para o Lua");
        return 0;
    }
    int ok = 0;
    if (luaL_loadbuffer(L, TESTE, sizeof TESTE - 1, "=luatest") == LUA_OK && lua_pcall(L, 0, 5, 0) == LUA_OK) {
        ok = lua_tointeger(L, 1) == 100 && lua_tointeger(L, 2) == 10000 && strcmp(lua_tostring(L, 3), "number") == 0 &&
             strcmp(lua_tostring(L, 5), "42") == 0;
        snprintf(msg, (size_t)max, "tabela %d, quadrado %d, fps %s, estado %s, formato %s", (int)lua_tointeger(L, 1),
                 (int)lua_tointeger(L, 2), lua_tostring(L, 3), lua_tostring(L, 4), lua_tostring(L, 5));
    } else snprintf(msg, (size_t)max, "%.150s", lua_tostring(L, -1));
    lua_close(L);
    return ok;
}
