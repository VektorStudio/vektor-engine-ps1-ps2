#include "script.h"
#include "personagem.h"
#include "mapa.h"
#include "fps.h"
#include "doutor.h"

#include <stdio.h>
#include <string.h>
#include <math.h>
#include <libpad.h>
#include <lua.h>
#include <lauxlib.h>
#include <lualib.h>
#include "som.h"
#include "usb.h"
#include "arena.h"
#include "luz.h"
#include "particulas.h"
#include "controle.h"
#include "agua.h"
#include "efeitos.h"
#include "inspetor.h"
#include "rw.h"
#include "decal.h"
#include "lanterna.h"
#include "rosto.h"
#include "clima.h"
#include "telafx.h"
#include "diario.h"
#include "idioma.h"
#include "sustos.h"
#include "caderno.h"
#include "combate.h"
#include "hudvida.h"
#include "impactos.h"
#include "fisica.h"
#include "fonemas.h"
#include "savever.h"
#include "cartao.h"
#include "rede.h"
#include "https.h"
#include "enet_jogo.h"
#include "camada2d.h"
#include "pausa.h"
#include "som3d.h"
#include "creditos.h"
#include "reverb.h"
#include "streaming_vchk.h"
#include "obb_ps2.h"
#include "ps2_hw_opt.h"
#include "crash.h"
#include "voz.h"
#include "musica.h"
#include "musica_combate.h"
#include "online.h"
#include "fluxo.h"
#include "cartao.h"
#include "marcas.h"
#include "sala.h"
#include "pacote.h"
#include "sprite3d.h"
#include "camada2d.h"
#include "inventario.h"
#include "enigma.h"
#include "tentaculo_ps2.h"
#include "arsenal_rpg_ps2.h"
#include "fisica_mundo_ps2.h"
#include "abertura.h"
#include "spawn.h"
#include "luz_assada.h"
#include "luz_viva.h"
#include "realismo_ps2.h"
#include "sombra.h"
#include "blinn_bump_ps2.h"
#include "reflexo.h"
#include "ator.h"
#include "lutador.h"
#include "camera.h"
#include "fundo.h"
#include "ceu.h"
#include "detalhe.h"
#include "cinematica.h"
#include "filme3d.h"
#include "ambiente.h"
#include "fita.h"
#include "depurar.h"
#include "captura.h"
#include "contadores.h"
#include "malloc_conta.h"
#include "entidade.h"
#include "multidao.h"
#include "mar.h"
#include "campo.h"
#include "dialogo.h"
#include "boca.h"
#include "disco.h" /* RV5: o script do ato vem do disco */
#include <stdlib.h>
#include <fcntl.h>
#include <unistd.h>

/* a memória do Lua: uma área fixa, reservada uma vez (as diretrizes de hardware do projeto: nada de malloc no laço do
 * jogo); quando acaba, o Lua dá "not enough memory" e o script trata (ou para), o jogo continua */
#define SCRIPT_MEMORIA (1024 * 1024)
static unsigned char s_mem_lua[SCRIPT_MEMORIA] ARENA_NIVEL __attribute__((aligned(16)));
static Arena s_arena;

static void *Alocar(void *ud, void *ptr, size_t osize, size_t nsize)
{
    (void)osize;
    return Arena_Realocar((Arena *)ud, ptr, nsize);
}

static lua_State *s_L;
static Mundo *s_m;
static ScriptLog s_log;
static int s_rodando, s_quadro;
static u32 s_botoes;

static const struct {
    const char *nome;
    u32 bit;
} BOTOES[] = {
    { "cima", PAD_UP }, { "baixo", PAD_DOWN }, { "esquerda", PAD_LEFT }, { "direita", PAD_RIGHT },
    { "x", PAD_CROSS }, { "quadrado", PAD_SQUARE }, { "circulo", PAD_CIRCLE }, { "triangulo", PAD_TRIANGLE },
    { "l1", PAD_L1 }, { "r1", PAD_R1 }, { "l2", PAD_L2 }, { "r2", PAD_R2 }, { "l3", PAD_L3 }, { "r3", PAD_R3 }, { "start", PAD_START }, { "select", PAD_SELECT },
};

/* ------------------------------------------------------------------ a API "ps2" */

static int L_log(lua_State *L)
{
    const char *t = luaL_checkstring(L, 1);
    if (s_log) s_log("PS2ENGINE:LUA %.200s", t);
    return 0;
}

static int L_texto(lua_State *L)
{
    int linha = (int)luaL_checkinteger(L, 1);
    luaL_argcheck(L, linha >= 0 && linha < MUNDO_TEXTO_FPS, 1, "linha do HUD de 0 a 6");
    int x = (int)luaL_checkinteger(L, 2), y = (int)luaL_checkinteger(L, 3);
    const char *t = Idioma_Texto(luaL_optstring(L, 4, "")); /* 07/11: no idioma escolhido */
    int r = (int)luaL_optinteger(L, 5, 128), g = (int)luaL_optinteger(L, 6, 128), b = (int)luaL_optinteger(L, 7, 128);
    /* a linha 0 é o título da engine (o jogo pode trocar ou apagar com ""); a última, a do autoteste do texto */
    if (s_m) {
        Mundo_Texto(s_m, linha, x, y, t, r, g, b);
        /* PM6: ps2.texto(..., largura, centro): quebra em até 3 linhas nessa largura, centraliza na faixa e põe a sombra */
        s_m->textos[linha].largura = (int)luaL_optinteger(L, 8, 0);
        s_m->textos[linha].centro = lua_toboolean(L, 9);
    }
    return 0;
}

static int L_jogador(lua_State *L)
{
    if (!s_m) return 0;
    lua_pushnumber(L, s_m->jog.x);
    lua_pushnumber(L, s_m->jog.y);
    lua_pushnumber(L, s_m->jog.z);
    lua_pushboolean(L, s_m->jog.no_chao);
    return 4;
}

static int L_teleportar(lua_State *L)
{
    float x = (float)luaL_checknumber(L, 1), y = (float)luaL_checknumber(L, 2), z = (float)luaL_checknumber(L, 3);
    if (s_m) Jogador_Iniciar(&s_m->jog, x, y, z);
    /* com os lutadores (item 55), o 1º vai junto quando a física é a da engine (o combate do script põe a dele) */
    Lutador *l = Lut_Pegar(0);
    if (l && l->fisica) {
        l->x = (int)(x * 1000.0f);
        l->y = (int)(y * 1000.0f);
        l->z = (int)(z * 1000.0f);
        l->vx = l->vy = 0;
        l->no_chao = 0;
        l->plataforma = -1;
    }
    return 0;
}

static int L_botao(lua_State *L)
{
    const char *n = luaL_checkstring(L, 1);
    for (unsigned i = 0; i < sizeof BOTOES / sizeof BOTOES[0]; i++)
        if (strcmp(n, BOTOES[i].nome) == 0) {
            lua_pushboolean(L, (s_botoes & BOTOES[i].bit) != 0);
            return 1;
        }
    return luaL_argerror(L, 1, "botão desconhecido");
}

static int L_som(lua_State *L)
{
    int i = (int)luaL_checkinteger(L, 1), vol = (int)luaL_optinteger(L, 2, 100);
    /* F33: o 3º, opcional, é a prioridade: "ambiente", "inimigo" (a padrão), "jogador" ou "interface" */
    static const char *const prios[] = { "ambiente", "inimigo", "jogador", "interface", NULL };
    Som_Prioridade(luaL_checkoption(L, 3, "inimigo", prios));
    int canal = i >= 0 && i < g_SonsCount ? Som_Tocar(i, vol) : -1;
    Boca_Som(i, canal); /* a fala com tabela mexe a boca de quem fala (item 52b) */
    lua_pushinteger(L, canal);
    return 1;
}

/* ps2.video("nome"): marca o vídeo VIDEO/NOME.OGV ou .M2V do disco para tocar. O Lua não toca nada: o laço do jogo toca
 * antes do próximo quadro do script (abrir um arquivo no disco leva dezenas de ms, e o script não pode parar no meio).
 * O nome é o do Studio (Ps2Videos.NomeNoDisco): de 1 a 8 letras, dígitos ou "_", em qualquer caixa; vira maiúsculas.
 * Devolve true se o pedido ficou guardado e false se o nome não serve. Um pedido novo no mesmo quadro troca o anterior.
 * Vídeo que falta no disco aparece no registro (PS2ENGINE:VIDEOLUA FAIL), sem parar o jogo. */
#define VIDEO_NOME_MAX 8
static char s_video_fila[VIDEO_NOME_MAX + 1];

static int NomeDeVideo(const char *de, char *para)
{
    int n = 0;
    for (; de[n]; n++) {
        unsigned char c = (unsigned char)de[n];
        if (n == VIDEO_NOME_MAX) return 0;
        if (c >= 'a' && c <= 'z') c = (unsigned char)(c - 'a' + 'A');
        if (!((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_')) return 0;
        para[n] = (char)c;
    }
    para[n] = 0;
    return n > 0;
}

static int L_video(lua_State *L)
{
    char nome[VIDEO_NOME_MAX + 1];
    int ok = NomeDeVideo(luaL_checkstring(L, 1), nome);
    if (ok) memcpy(s_video_fila, nome, sizeof nome);
    lua_pushboolean(L, ok);
    return 1;
}

const char *Script_VideoPedido(void)
{
    static char entregue[VIDEO_NOME_MAX + 1];
    if (!s_video_fila[0]) return 0;
    memcpy(entregue, s_video_fila, sizeof entregue);
    s_video_fila[0] = 0;
    return entregue;
}

/* ps2.som_id(nome): o número do som pelo nome ("sons/pulo" para um efeito do sintetizador do Studio, "objeto/fala" para
 * uma fala da Produção IA); nil se o jogo não tem esse som. */
static int L_som_id(lua_State *L)
{
    const char *n = luaL_checkstring(L, 1);
    for (int i = 0; i < g_SonsCount; i++)
        if (g_Sons[i].nome && strcmp(g_Sons[i].nome, n) == 0) {
            lua_pushinteger(L, i);
            return 1;
        }
    lua_pushnil(L);
    return 1;
}

/* ps2.som3d(n, x, y, z [, volume [, alcance]]): o som num ponto do mundo (o volume e o lado seguem a câmera; item
 * 29a); devolve a identidade do toque (o canal e a geração dele). ps2.som_mover(id, x, y, z): o som anda junto (o
 * carro, o inimigo); o id de um toque que já acabou e cujo canal foi para outro som não mexe em nada. */
static int L_som3d(lua_State *L)
{
    int i = (int)luaL_checkinteger(L, 1);
    float p[3] = { (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4) };
    int vol = (int)luaL_optinteger(L, 5, 100);
    float alcance = (float)luaL_optnumber(L, 6, SOM3D_ALCANCE);
    static const float identidade[16] = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };
    lua_pushinteger(L, i >= 0 && i < g_SonsCount ? Som_Identidade(Som_Tocar3d(i, vol, p, alcance, s_m ? (const float *)s_m->vista : identidade)) : -1);
    return 1;
}

static int L_som_mover(lua_State *L)
{
    float p[3] = { (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4) };
    Som_Mover3d(Som_CanalDe((int)luaL_checkinteger(L, 1)), p);
    return 0;
}

/* ps2.doppler(ligar) (DT-482): o Doppler dos sons com lugar (o tom sobe chegando e desce indo embora), desligado no começo */
static int L_doppler(lua_State *L)
{
    Som_Doppler(lua_toboolean(L, 1));
    return 0;
}

/* ps2.creditos({ "# Titulo", "Nome", "", ... } [, velocidade]): os créditos subindo por cima de tudo (item 29d); no fim
 * o script recebe creditos_fim(). ps2.creditos_ativos(): se ainda sobem. ps2.creditos_parar(). */
/* ps2.creditos_avisos(): as linhas dos avisos de terceiros (as licenças do que o jogo usa), para pôr no fim da tabela do
 * ps2.creditos */
static int L_creditos_avisos(lua_State *L)
{
    lua_createtable(L, g_CreditosAvisosN + g_AvisosProjetoN, 0);
    for (int i = 0; i < g_CreditosAvisosN; i++) {
        lua_pushstring(L, g_CreditosAvisos[i]);
        lua_rawseti(L, -2, i + 1);
    }
    /* e as atribuições dos assets do projeto (o OpenStreetMap, o Copernicus...) */
    for (int i = 0; i < g_AvisosProjetoN; i++) {
        lua_pushstring(L, g_AvisosProjeto[i]);
        lua_rawseti(L, -2, g_CreditosAvisosN + i + 1);
    }
    return 1;
}

static int L_creditos(lua_State *L)
{
    luaL_checktype(L, 1, LUA_TTABLE);
    int n = (int)lua_rawlen(L, 1);
    if (n > CREDITOS_LINHAS) return luaL_error(L, "creditos: ate %d linhas", CREDITOS_LINHAS);
    static const char *l[CREDITOS_LINHAS];
    /* as strings ficam na pilha até o Creditos_Iniciar copiar */
    luaL_checkstack(L, n, "creditos");
    for (int k = 0; k < n; k++) lua_rawgeti(L, 1, k + 1);
    for (int k = 0; k < n; k++) {
        const char *s = lua_tostring(L, -n + k);
        l[k] = s ? s : "";
    }
    Creditos_Iniciar(l, n, (int)luaL_optinteger(L, 2, 1), 0);
    lua_pop(L, n);
    return 0;
}

/* ps2.reverb(modo [, profundidade]): o eco da sala na SPU2 (item 29b): "desligado", "sala", "estudio1", "estudio2",
 * "estudio3", "salao", "espaco", "eco", "atraso" ou "cano"; profundidade de 0 a 100 (o padrão é 40). A troca de sala
 * desliga. */
static int L_reverb(lua_State *L)
{
    Reverb_MarcarManual(); /* a escolha à mão vale mais que a automática pelo tamanho da sala (item 52b) */
    lua_pushboolean(L, Reverb_Modo(luaL_checkstring(L, 1), (int)luaL_optinteger(L, 2, 40)));
    return 1;
}

/* ps2.falante(n): quem mexe a boca nas falas (o lip-sync, item 52b): a entidade n (nil ou 0 = ninguém) ou "jogador" (o
 * personagem do jogador, DT-180). O "falar" de uma entidade (o triângulo perto dela) já a põe como quem fala. */
static int L_falante(lua_State *L)
{
    if (lua_type(L, 1) == LUA_TSTRING) {
        if (strcmp(lua_tostring(L, 1), "jogador") != 0) return luaL_error(L, "ps2.falante: o texto aceito e \"jogador\"");
        Boca_Falante(BOCA_JOGADOR);
        return 0;
    }
    Boca_Falante(lua_isnoneornil(L, 1) ? -1 : (int)luaL_checkinteger(L, 1) - 1);
    return 0;
}

/* ps2.boca(): a abertura da boca agora (0 a 1) e o visema (0 fechada, 1 aberta, 2 estreita, 3 redonda), pela tabela da
 * fala tocando (o lip-sync, item 52b) */
static int L_boca(lua_State *L)
{
    int v, ab = Boca_Visema(&v);
    lua_pushnumber(L, (lua_Number)ab / (lua_Number)BOCA_ABERTURA_MAX);
    lua_pushinteger(L, v);
    return 2;
}

/* ps2.voz(caminho [, volume]): uma fala longa do disco ("VOZ/FALA01.VAG") em fluxo, por cima da música (item 29c);
 * ps2.voz_tocando(), ps2.voz_parar() */
static int L_voz(lua_State *L)
{
    const char *c = luaL_checkstring(L, 1);
    int ok = Musica_Iniciar() && Voz_Iniciar() && Voz_Tocar(c, (int)luaL_optinteger(L, 2, 100));
    if (ok) Boca_Voz(c); /* a voz com tabela mexe a boca de quem fala (item 52b) */
    lua_pushboolean(L, ok);
    return 1;
}

static int L_voz_tocando(lua_State *L)
{
    lua_pushboolean(L, Voz_Tocando());
    return 1;
}

static int L_voz_parar(lua_State *L)
{
    (void)L;
    Voz_Parar();
    return 0;
}

static int L_creditos_ativos(lua_State *L)
{
    lua_pushboolean(L, Creditos_Ativos());
    return 1;
}

static int L_creditos_parar(lua_State *L)
{
    (void)L;
    Creditos_Parar();
    return 0;
}

static int L_tecla(lua_State *L)
{
    lua_pushboolean(L, Usb_Tecla((int)luaL_checkinteger(L, 1)));
    return 1;
}

static int L_mouse(lua_State *L)
{
    int dx, dy, b;
    Usb_Mouse(&dx, &dy, &b);
    lua_pushinteger(L, dx);
    lua_pushinteger(L, dy);
    lua_pushinteger(L, b);
    return 3;
}

static int L_quadro(lua_State *L)
{
    lua_pushinteger(L, s_quadro);
    return 1;
}

/* a luz (luz.h): luz(i, dx, dy, dz, r, g, b) com i de 1 a 3 (a direção de onde ela vem; cor 1 = normal; 0, 0, 0
 * desliga), luz_ambiente(r, g, b), luz_padrao() (as 3 luzes prontas) e luz_neutra() (a de fábrica: sem luz) */
static int L_luz(lua_State *L)
{
    int i = (int)luaL_checkinteger(L, 1);
    if (i < 1 || i > LUZ_DIRECIONAIS) return luaL_argerror(L, 1, "luz de 1 a 3");
    float v[6];
    for (int k = 0; k < 6; k++) v[k] = (float)luaL_checknumber(L, k + 2);
    Luz_Direcional(i - 1, v[0], v[1], v[2], v[3], v[4], v[5]);
    return 0;
}

static int L_luz_ambiente(lua_State *L)
{
    Luz_Ambiente((float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3));
    return 0;
}

static int L_luz_padrao(lua_State *L)
{
    (void)L;
    Luz_Padrao();
    return 0;
}

static int L_luz_neutra(lua_State *L)
{
    (void)L;
    Luz_Neutra();
    return 0;
}

/* P12: luz_modo("sh" | "half_lambert"): o modelo da luz das direcionais (o SH é o padrão); sem argumento, devolve o atual */
static int L_luz_modo(lua_State *L)
{
    if (lua_gettop(L) >= 1) {
        const char *m = luaL_checkstring(L, 1);
        if (strcmp(m, "half_lambert") == 0) Luz_Modo(LUZ_HALF_LAMBERT);
        else if (strcmp(m, "sh") == 0) Luz_Modo(LUZ_SH);
        else return luaL_argerror(L, 1, "\"sh\" ou \"half_lambert\"");
    }
    lua_pushstring(L, Luz_ModoAtual() == LUZ_HALF_LAMBERT ? "half_lambert" : "sh");
    return 1;
}

/* particulas(x, y, z, quantas, r, g, b [, velocidade, vida, tamanho]): uma explosão (padrão: 3 m/s, 1 s, 10 cm);
 * devolve quantas couberam */
static int L_particulas(lua_State *L)
{
    float x = (float)luaL_checknumber(L, 1), y = (float)luaL_checknumber(L, 2), z = (float)luaL_checknumber(L, 3);
    int n = (int)luaL_checkinteger(L, 4);
    float r = (float)luaL_checknumber(L, 5), g = (float)luaL_checknumber(L, 6), b = (float)luaL_checknumber(L, 7);
    float vel = (float)luaL_optnumber(L, 8, 3.0), vida = (float)luaL_optnumber(L, 9, 1.0), tam = (float)luaL_optnumber(L, 10, 0.1);
    lua_pushinteger(L, Particulas_Explosao(x, y, z, n, vel, vida, tam, r, g, b));
    return 1;
}

/* (o fumante, 04/11) particula(x, y, z, vx, vy, vz, vida, tamanho, r, g, b): uma partícula só, com a velocidade dada
 * (a fumaça: sobe devagar, abre e some pelo alfa que cai com a vida); particulas_gravidade(g): a gravidade de todas
 * (9,8 = cai; negativa = sobe); osso_ponto(indice): x, y, z da junta do osso do jogador no mundo (nil = não tem) */
static int L_particula(lua_State *L)
{
    lua_pushinteger(L, Particulas_Emitir((float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3),
                                         (float)luaL_checknumber(L, 4), (float)luaL_checknumber(L, 5), (float)luaL_checknumber(L, 6),
                                         (float)luaL_checknumber(L, 7), (float)luaL_checknumber(L, 8), (float)luaL_checknumber(L, 9),
                                         (float)luaL_checknumber(L, 10), (float)luaL_checknumber(L, 11)));
    return 1;
}

static int L_particulas_gravidade(lua_State *L)
{
    Particulas_Gravidade((float)luaL_checknumber(L, 1));
    return 0;
}

static int L_osso_ponto(lua_State *L)
{
    if (!s_m) return 0; /* FR7 (21/11/2026, a revisão dos agy): sem o mundo (o script antes dele), nada a devolver */
    float pe[3] = { s_m->jog.x, s_m->jog.y, s_m->jog.z }, o[3];
    if (!Personagem_OssoMundo(&s_m->pers, (int)luaL_checkinteger(L, 1), pe, o)) return 0;
    lua_pushnumber(L, o[0]);
    lua_pushnumber(L, o[1]);
    lua_pushnumber(L, o[2]);
    return 3;
}

/* agua(x, z, largura, profundidade, nivel [, amplitude, r, g, b]): um lago com ondas (a cor de 0 a 1); agua_desligar() */
static int L_agua(lua_State *L)
{
    Agua a;
    Agua_Padrao(&a, (float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4),
                (float)luaL_checknumber(L, 5));
    a.amplitude = (float)luaL_optnumber(L, 6, a.amplitude);
    if (!lua_isnoneornil(L, 7)) {
        a.cor[0] = (float)luaL_checknumber(L, 7) * 128.0f;
        a.cor[1] = (float)luaL_checknumber(L, 8) * 128.0f;
        a.cor[2] = (float)luaL_checknumber(L, 9) * 128.0f;
    }
    /* RV10: agua(..., r, g, b, velocidade, realce): a velocidade das ondas (1) e o realce das cristas na cor (120) */
    a.vel = (float)luaL_optnumber(L, 10, a.vel);
    a.hk = (float)luaL_optnumber(L, 11, a.hk);
    Mundo_DefinirAgua(&a);
    return 0;
}

/* mar(x, z, largura, profundidade, nivel [, correnteza_x, correnteza_z, r, g, b]): o mar do bloco AQ (a espuma, o raso
 * transparente pela profundidade do terreno, a correnteza em m/s; r, g, b de 0 a 1 = o tom da luz da sala, 1 = as cores
 * dos GIFs); mar_jogar(x, z [, forca]): o anel na água */
static int L_mar(lua_State *L)
{
    Agua a;
    Agua_Padrao(&a, (float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4),
                (float)luaL_checknumber(L, 5));
    a.mar = 1;
    a.corr[0] = (float)luaL_optnumber(L, 6, 0.0);
    a.corr[1] = (float)luaL_optnumber(L, 7, 0.0);
    for (int e = 0; e < 3; e++) a.cor[e] = (float)luaL_optnumber(L, 8 + e, 1.0) * 128.0f;
    Mundo_DefinirAgua(&a);
    return 0;
}

/* RV32: agua_foto(x, z, largura, profundidade, nivel, modelo [, azulejo, correnteza_x, correnteza_z, amplitude, r, g, b])
 * -> true ou false: a água com a textura de um modelo do jogo (o nome ou o número; de 8 bits, até 128 x 128) correndo com
 * a correnteza (m/s). O azulejo é de quantos em quantos metros a imagem repete (4), a amplitude a das ondas como no agua
 * (0,25 = as do mar; 0,05 aqui; 0 = parada) e r, g, b o tom (1 = a cor da textura). As lâmpadas assadas da sala e a luz
 * viva (a lanterna) clareiam a água. Sem a física do mar (o jogador não nada nem faz anéis). false = o modelo não existe
 * ou não tem essa textura (fica sem água). */
static int ModeloArg(lua_State *L, int i);
static int L_agua_foto(lua_State *L)
{
    Agua a;
    Agua_Padrao(&a, (float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4),
                (float)luaL_checknumber(L, 5));
    a.mar = 1;
    a.foto = ModeloArg(L, 6) + 1;
    a.azulejo = (float)luaL_optnumber(L, 7, 4.0);
    if (!(a.azulejo >= 0.25f)) a.azulejo = 0.25f; /* (o S/T de um quadrado fica em poucas repetições) */
    a.corr[0] = (float)luaL_optnumber(L, 8, 0.0);
    a.corr[1] = (float)luaL_optnumber(L, 9, 0.0);
    a.amplitude = (float)luaL_optnumber(L, 10, 0.05);
    for (int e = 0; e < 3; e++) a.cor[e] = (float)luaL_optnumber(L, 11 + e, 1.0) * 128.0f;
    Mundo_DefinirAgua(a.foto > 0 ? &a : 0);
    lua_pushboolean(L, Mundo_AguaFoto());
    return 1;
}

/* AQ9: boia(x, y, z [, lado, densidade, entidade]) -> o número da boia (nil sem lugar): um bloco que boia no mar (a
 * densidade de 0 a 1 = quanto da altura fica embaixo); com a entidade, ela anda junto. boia_ler(n) -> x, y, z, a
 * inclinação em x e em z (a subida por metro); boias_limpar() */
static int L_boia(lua_State *L)
{
    int ent = lua_isnoneornil(L, 6) ? -1 : (int)luaL_checkinteger(L, 6) - 1;
    int id = Mar_BoiaCriar((float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3),
                           (float)luaL_optnumber(L, 4, 1.0), (float)luaL_optnumber(L, 5, 0.4), ent);
    if (id < 0) lua_pushnil(L);
    else lua_pushinteger(L, id + 1);
    return 1;
}

static int L_boia_ler(lua_State *L)
{
    const MarBoia *b = Mar_BoiaLer((int)luaL_checkinteger(L, 1) - 1);
    if (!b) return 0;
    lua_pushnumber(L, b->x);
    lua_pushnumber(L, b->y);
    lua_pushnumber(L, b->z);
    lua_pushnumber(L, b->incl_x);
    lua_pushnumber(L, b->incl_z);
    return 5;
}

static int L_boias_limpar(lua_State *L)
{
    (void)L;
    Mar_BoiasLimpar();
    return 0;
}

static int L_mar_jogar(lua_State *L)
{
    Mundo_MarJogar((float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (int)luaL_optinteger(L, 3, 1500));
    return 0;
}

static int L_agua_desligar(lua_State *L)
{
    (void)L;
    Mundo_DefinirAgua(0);
    return 0;
}

/* bloom(forca): o brilho que vaza dos claros (0 = desligado, até 128) */
static int L_bloom(lua_State *L)
{
#ifndef PS2_DESENHO_PS2GL
    Efeitos_Bloom((int)luaL_checkinteger(L, 1));
    Efeitos_BloomLimiar((int)luaL_optinteger(L, 2, 0)); /* P35: bloom(forca [, limiar]): 0 = a imagem inteira */
#else
    (void)luaL_checkinteger(L, 1);
#endif
    return 0;
}

/* neblina(comeco, fim, r, g, b): a neblina pela distância (a cor de 0 a 1); neblina_desligar() */
/* as opções do jogo (o menu de opções, fluxo.c): o main.c avisa quando mudam */
static FluxoOpcoes s_opcoes = { 80, 80, 1, 0, 0, 0, 0, 1, 1, 0, 0, 1, 0, 0, 1, 0, 100, 0, 5 };

void Script_Opcoes(const FluxoOpcoes *op) { s_opcoes = *op; }

/* Os diálogos (dialogo.c, item 27c): ps2.dialogo(nome, texto [, letras por quadro [, {opção, ...}]]) devolve o número da
 * fala (na fila); function dialogo_fim(n, escolha) avisa quando ela fecha (EF59: a escolha de 1 a 4, 0 sem opções);
 * ps2.dialogo_aberto(); ps2.legenda(texto, segundos). */
static int L_dialogo(lua_State *L)
{
    const char *nome = Idioma_Texto(luaL_checkstring(L, 1)), *texto = Idioma_Texto(luaL_checkstring(L, 2));
    int vel = (int)luaL_optinteger(L, 3, 1);
    if (!lua_istable(L, 4)) {
        lua_pushinteger(L, Dialogo_Falar(nome, texto, vel));
        return 1;
    }
    const char *op[DIALOGO_OPCOES];
    int n = 0;
    for (; n < DIALOGO_OPCOES; n++) {
        lua_rawgeti(L, 4, n + 1);
        const char *s = lua_tostring(L, -1);
        lua_pop(L, 1); /* (a string segue viva na tabela, que está na pilha) */
        if (!s) break;
        op[n] = Idioma_Texto(s);
    }
    lua_pushinteger(L, Dialogo_FalarEscolhas(nome, texto, vel, op, n));
    return 1;
}

/* ps2.dialogo_retrato("atlas", quadro) (EF59, 04/12): o retrato das falas seguintes, em cima da caixa; sem argumentos
 * tira. Devolve false se o atlas não existe. */
static int L_dialogo_retrato(lua_State *L)
{
    if (lua_isnoneornil(L, 1)) {
        Dialogo_Retrato(-1, 0);
        lua_pushboolean(L, 1);
        return 1;
    }
    int a = Spr_Atlas(luaL_checkstring(L, 1));
    Dialogo_Retrato(a, (int)luaL_optinteger(L, 2, 0));
    lua_pushboolean(L, a >= 0);
    return 1;
}

static int L_dialogo_aberto(lua_State *L)
{
    lua_pushboolean(L, Dialogo_Aberto());
    return 1;
}

static int L_legenda(lua_State *L)
{
    const char *txt = Idioma_Texto(luaL_checkstring(L, 1));
    int quadros = (int)(luaL_optnumber(L, 2, 3) * 60.0);
    int forcar = lua_toboolean(L, 3);
    if (!forcar && !s_opcoes.legendas && txt[0]) return 0;
    Dialogo_Legenda(txt, quadros);
    return 0;
}

/* ps2.legenda_config(ligada, fundo_contraste, escala_16_9) */
static int L_legenda_config(lua_State *L)
{
    if (!lua_isnoneornil(L, 1)) Dialogo_LegendaLigada(lua_toboolean(L, 1));
    if (!lua_isnoneornil(L, 2)) Dialogo_LegendaFundo((int)luaL_checkinteger(L, 2));
    if (!lua_isnoneornil(L, 3)) Dialogo_Aspecto16x9(lua_toboolean(L, 3));
    return 0;
}

/* ps2.legenda_estado() -> ligada, fundo_contraste, escala_16_9 */
static int L_legenda_estado(lua_State *L)
{
    int l = 1, f = 1, a = 0;
    Dialogo_EstadoAcessibilidade(&l, &f, &a);
    lua_pushboolean(L, l);
    lua_pushinteger(L, f);
    lua_pushboolean(L, a);
    return 3;
}

/* ps2.checkpoint_salvar(sala, x, y, z, yaw, flags [, forcar]) -> ok, texto_ou_motivo */
static int L_checkpoint_salvar(lua_State *L)
{
    char buf[256];
    const char *sala = luaL_checkstring(L, 1);
    float x = (float)luaL_checknumber(L, 2);
    float y = (float)luaL_checknumber(L, 3);
    float z = (float)luaL_checknumber(L, 4);
    float yaw = (float)luaL_optnumber(L, 5, 0.0);
    u32 flags = (u32)luaL_optinteger(L, 6, 0);
    int forcar = lua_toboolean(L, 7);
    int n = Save_CheckpointGravar(sala, x, y, z, yaw, flags, s_quadro, forcar, buf, sizeof buf);
    if (n == 0) {
        lua_pushboolean(L, 0);
        lua_pushstring(L, "cooldown");
        return 2;
    }
    if (n < 0) {
        lua_pushboolean(L, 0);
        lua_pushstring(L, "erro");
        return 2;
    }
    lua_pushboolean(L, 1);
    lua_pushlstring(L, buf, (size_t)n);
    return 2;
}

/* ps2.checkpoint_ler(texto) -> { sala, x, y, z, yaw, flags, quadro } ou nil */
static int L_checkpoint_ler(lua_State *L)
{
    size_t len = 0;
    const char *buf = luaL_checklstring(L, 1, &len);
    SaveCheckpoint cp;
    if (!Save_CheckpointLer(buf, (int)len, &cp)) {
        lua_pushnil(L);
        return 1;
    }
    lua_createtable(L, 0, 7);
    lua_pushstring(L, cp.sala);   lua_setfield(L, -2, "sala");
    lua_pushnumber(L, cp.x);      lua_setfield(L, -2, "x");
    lua_pushnumber(L, cp.y);      lua_setfield(L, -2, "y");
    lua_pushnumber(L, cp.z);      lua_setfield(L, -2, "z");
    lua_pushnumber(L, cp.yaw);    lua_setfield(L, -2, "yaw");
    lua_pushinteger(L, cp.flags); lua_setfield(L, -2, "flags");
    lua_pushinteger(L, cp.quadro); lua_setfield(L, -2, "quadro");
    return 1;
}

/* As entidades (entidade.c, item 27): ps2.entidade("npc" / "mob" / "chefe", x, y, z [, modelo]) devolve o número (1..64);
 * o modelo é o número de um ps2.rw_modelo (anda e gira junto). ps2.entidade_config(n, { visao, alcance, velocidade, hp,
 * recarga }), ps2.patrulha(n, { x, z, x, z, ... }), ps2.hitbox(n, nome, dx, dy, dz, raio [, mult]), ps2.dano(n, quanto),
 * ps2.acertar(x, y, z, raio, dano) devolve o número e o nome da hitbox ou nil, ps2.entidade_info(n), ps2.entidade_apagar(n),
 * ps2.campo(x0, z0, lado): a área do campo de direções. Os eventos vão para function entidade_evento(n, evento, valor). */
static int L_entidade(lua_State *L)
{
    const char *t = luaL_checkstring(L, 1);
    /* "remoto": um outro jogador sem a rede (o jogo move com ps2.entidade_mover; o percurso do FPS mede com eles, DT-164) */
    /* "companheiro" (09/11): anda com o jogador; ps2.entidade_config(n, { perto = metros }) */
    int tipo = strcmp(t, "chefe") == 0 ? ENT_CHEFE
               : strcmp(t, "mob") == 0 ? ENT_MOB
               : strcmp(t, "remoto") == 0 ? ENT_REMOTO
               : strcmp(t, "companheiro") == 0 ? ENT_COMPANHEIRO : ENT_NPC;
    int id = Ent_Criar(tipo, (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4), (int)luaL_optinteger(L, 5, 0) - 1);
    if (id < 0) lua_pushnil(L);
    else lua_pushinteger(L, id + 1);
    return 1;
}

static Entidade *EntArg(lua_State *L, int i)
{
    Entidade *e = Ent_Pegar((int)luaL_checkinteger(L, i) - 1);
    if (!e) luaL_error(L, "a entidade %d nao existe", (int)lua_tointeger(L, i));
    return e;
}

static float Campo(lua_State *L, const char *nome, float atual)
{
    lua_getfield(L, 2, nome);
    float v = lua_isnumber(L, -1) ? (float)lua_tonumber(L, -1) : atual;
    lua_pop(L, 1);
    return v;
}

static int L_entidade_config(lua_State *L)
{
    Entidade *e = EntArg(L, 1);
    luaL_checktype(L, 2, LUA_TTABLE);
    e->visao = Campo(L, "visao", e->visao);
    e->alcance = Campo(L, "alcance", e->alcance);
    e->velocidade = Campo(L, "velocidade", e->velocidade);
    int hp = (int)Campo(L, "hp", (float)e->hp_max);
    if (hp != e->hp_max) e->hp = e->hp_max = hp;
    e->recarga = (int)Campo(L, "recarga", (float)e->recarga);
    e->perto = Campo(L, "perto", e->perto); /* 09/11: a distância em que o companheiro para */
    return 0;
}

static int L_patrulha(lua_State *L)
{
    int id = (int)luaL_checkinteger(L, 1) - 1;
    luaL_checktype(L, 2, LUA_TTABLE);
    float xz[ENT_PATRULHA * 2];
    int n = (int)lua_rawlen(L, 2);
    if (n % 2 || n / 2 < 1 || n / 2 > ENT_PATRULHA) return luaL_error(L, "patrulha: de 1 a %d pontos (x, z de cada)", ENT_PATRULHA);
    for (int k = 0; k < n; k++) {
        lua_rawgeti(L, 2, k + 1);
        xz[k] = (float)luaL_checknumber(L, -1);
        lua_pop(L, 1);
    }
    lua_pushboolean(L, Ent_Patrulha(id, xz, n / 2));
    return 1;
}

static int L_hitbox(lua_State *L)
{
    lua_pushboolean(L, Ent_Hitbox((int)luaL_checkinteger(L, 1) - 1, luaL_checkstring(L, 2), (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4),
                                  (float)luaL_checknumber(L, 5), (float)luaL_checknumber(L, 6), (float)luaL_optnumber(L, 7, 1.0)));
    return 1;
}

static int L_dano(lua_State *L)
{
    Ent_Dano((int)luaL_checkinteger(L, 1) - 1, (int)luaL_checkinteger(L, 2));
    return 0;
}

static int L_acertar(lua_State *L)
{
    const char *hb = 0;
    int id = Ent_Acertar((float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4),
                         (int)luaL_checkinteger(L, 5), &hb);
    if (id < 0) {
        lua_pushnil(L);
        return 1;
    }
    lua_pushinteger(L, id + 1);
    lua_pushstring(L, hb ? hb : "");
    return 2;
}

static int L_entidade_info(lua_State *L)
{
    Entidade *e = EntArg(L, 1);
    lua_createtable(L, 0, 7);
    lua_pushnumber(L, e->pos[0]);
    lua_setfield(L, -2, "x");
    lua_pushnumber(L, e->pos[1]);
    lua_setfield(L, -2, "y");
    lua_pushnumber(L, e->pos[2]);
    lua_setfield(L, -2, "z");
    lua_pushnumber(L, e->yaw);
    lua_setfield(L, -2, "yaw");
    lua_pushinteger(L, e->hp);
    lua_setfield(L, -2, "hp");
    lua_pushstring(L, Ent_NomeEstado(e->estado));
    lua_setfield(L, -2, "estado");
    lua_pushinteger(L, e->estagio);
    lua_setfield(L, -2, "estagio");
    return 1;
}

/* ps2.entidade_ik(n, ligado): o IK dos pés do ator da entidade (DT-164; o "remoto" já vem ligado) */
/* P28: entidades_longe(metros): além disso a entidade não é processada nem desenhada (0 = desligado; o padrão é 48 m, o
 * dobro do PS1); sem argumento, devolve o limite atual */
static int L_entidades_longe(lua_State *L)
{
    if (lua_gettop(L) >= 1) Ent_Longe((float)luaL_checknumber(L, 1));
    lua_pushnumber(L, Ent_LongeAtual());
    return 1;
}

static int L_entidade_ik(lua_State *L)
{
    lua_pushboolean(L, Ent_IK((int)luaL_checkinteger(L, 1) - 1, lua_toboolean(L, 2)));
    return 1;
}

/* F61: ps2.ragdoll(n [, vx, vy, vz]) solta o corpo mole do ator da entidade n (da pose de agora, com o empurrão em m/s);
 * ps2.ragdoll(n, false) volta aos clipes */
static int L_ragdoll(lua_State *L)
{
    int id = (int)luaL_checkinteger(L, 1) - 1;
    if (lua_isboolean(L, 2) && !lua_toboolean(L, 2)) lua_pushboolean(L, Ent_Ragdoll(id, 0, 0, 0, 0));
    else
        lua_pushboolean(L, Ent_Ragdoll(id, 1, (float)luaL_optnumber(L, 2, 0), (float)luaL_optnumber(L, 3, 0), (float)luaL_optnumber(L, 4, 0)));
    return 1;
}

/* ps2.entidade_mover(n, x, y, z [, giro]): põe a entidade no lugar (o remoto sem a rede, uma cena) */
static int L_entidade_mover(lua_State *L)
{
    Entidade *e = EntArg(L, 1);
    e->pos[0] = (float)luaL_checknumber(L, 2);
    e->pos[1] = (float)luaL_checknumber(L, 3);
    e->pos[2] = (float)luaL_checknumber(L, 4);
    if (!lua_isnoneornil(L, 5)) e->yaw = (float)luaL_checknumber(L, 5);
    return 0;
}

/* ps2.atores_ik() -> atores, us: quantos atores passaram pelo IK dos pés no último quadro e o tempo do EE (DT-164) */
static int L_atores_ik(lua_State *L)
{
    int n, us;
    Mundo_AtoresIK(&n, &us);
    lua_pushinteger(L, n);
    lua_pushinteger(L, us);
    return 2;
}

static int L_entidade_apagar(lua_State *L)
{
    Ent_Apagar((int)luaL_checkinteger(L, 1) - 1);
    return 0;
}

static int L_campo(lua_State *L)
{
    Campo_Area((float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3));
    return 0;
}

/* As câmeras por zona (camera.c, item 26c): ps2.camera_fixa(x1, y1, z1, x2, y2, z2, cx, cy, cz) e
 * ps2.camera_trilho(x1, y1, z1, x2, y2, z2, { x, y, z, x, y, z, ... }); ps2.camera_limpar(). Somem na troca de sala. */
static void Caixa6(lua_State *L, float *mn, float *mx)
{
    for (int e = 0; e < 3; e++) {
        mn[e] = (float)luaL_checknumber(L, 1 + e);
        mx[e] = (float)luaL_checknumber(L, 4 + e);
    }
}

static int L_camera_fixa(lua_State *L)
{
    float mn[3], mx[3], p[3];
    Caixa6(L, mn, mx);
    for (int e = 0; e < 3; e++) p[e] = (float)luaL_checknumber(L, 7 + e);
    lua_pushboolean(L, Camera_Fixa(mn, mx, p));
    return 1;
}

static int L_camera_trilho(lua_State *L)
{
    float mn[3], mx[3], p[CAMERA_PONTOS * 3];
    Caixa6(L, mn, mx);
    luaL_checktype(L, 7, LUA_TTABLE);
    int n = (int)lua_rawlen(L, 7);
    if (n % 3 != 0 || n / 3 < 2 || n / 3 > CAMERA_PONTOS) return luaL_error(L, "camera_trilho: de 2 a %d pontos (x, y, z de cada)", CAMERA_PONTOS);
    for (int k = 0; k < n; k++) {
        lua_rawgeti(L, 7, k + 1);
        p[k] = (float)luaL_checknumber(L, -1);
        lua_pop(L, 1);
    }
    lua_pushboolean(L, Camera_Trilho(mn, mx, p, n / 3));
    return 1;
}

static int L_camera_limpar(lua_State *L)
{
    (void)L;
    Camera_Limpar();
    Fundo_Limpar();
    return 0;
}

/* HE8 (22/11): ps2.ceu("CEU/NOME.CEU") liga o céu da sala (as 6 faces sobem para a VRAM; true, ou nil e o motivo);
 * ps2.ceu() desliga. A troca de sala desliga: o entrar_sala liga o da sala nova. */
/* N3: o número do campo k da tabela t (ou o i-ésimo da lista do campo, i > 0), com o padrão */
static float CeuCampo(lua_State *L, const char *k, int i, float padrao)
{
    lua_getfield(L, 1, k);
    if (i > 0 && lua_istable(L, -1)) lua_rawgeti(L, -1, i);
    else lua_pushvalue(L, -1);
    float v = lua_isnumber(L, -1) ? (float)lua_tonumber(L, -1) : (lua_isboolean(L, -1) ? (float)lua_toboolean(L, -1) : padrao);
    lua_pop(L, 2);
    return v;
}

static int L_ceu(lua_State *L)
{
    if (lua_isnoneornil(L, 1) || (lua_isboolean(L, 1) && !lua_toboolean(L, 1))) {
        Ceu_Desligar();
        lua_pushboolean(L, 1);
        return 1;
    }
    if (lua_istable(L, 1)) {
        /* N3: o céu vivo; as cores de 0 a 255 */
        CeuVivo c;
        for (int i = 0; i < 3; i++) {
            static const float ZEN[3] = { 40, 80, 190 }, HOR[3] = { 190, 205, 215 };
            c.zenite[i] = CeuCampo(L, "zenite", i + 1, ZEN[i]) / 255.0f;
            c.horizonte[i] = CeuCampo(L, "horizonte", i + 1, HOR[i]) / 255.0f;
        }
        c.nuvens = (int)CeuCampo(L, "nuvens", 0, 2.0f);
        c.cobertura = CeuCampo(L, "cobertura", 0, 0.6f);
        c.vento[0] = CeuCampo(L, "vento", 1, 0.0f);
        c.vento[1] = CeuCampo(L, "vento", 2, 0.0f);
        c.noite = (int)CeuCampo(L, "noite", 0, 0.0f);
        if (!CeuVivo_Ligar(&c)) {
            lua_pushnil(L);
            lua_pushstring(L, "o ceu vivo precisa da textura da nevoa na VRAM");
            return 2;
        }
        lua_pushboolean(L, 1);
        return 1;
    }
    char erro[160];
    if (!Ceu_Carregar(luaL_checkstring(L, 1), erro, sizeof erro)) {
        lua_pushnil(L);
        lua_pushstring(L, erro);
        return 2;
    }
    lua_pushboolean(L, 1);
    return 1;
}

/* GP3: ps2.detalhe{capim, pedras, raio, inclinacao, semente, cor_capim = {r, g, b}, cor_pedra = {r, g, b}} liga o capim e as
 * pedrinhas do terreno (as cores de 0 a 255); ps2.detalhe() ou ps2.detalhe(false) desliga */
static int L_detalhe(lua_State *L)
{
    if (!lua_istable(L, 1)) {
        Detalhe_Ligar(NULL);
        lua_pushboolean(L, 1);
        return 1;
    }
    static const float CAPIM[3] = { 90, 140, 50 }, PEDRA[3] = { 128, 122, 115 };
    DetalheDef d;
    d.capim = (int)CeuCampo(L, "capim", 0, 48.0f);
    d.pedras = (int)CeuCampo(L, "pedras", 0, 12.0f);
    d.raio = CeuCampo(L, "raio", 0, 18.0f);
    d.inclinacao = CeuCampo(L, "inclinacao", 0, 30.0f);
    d.semente = (u32)CeuCampo(L, "semente", 0, 1.0f);
    for (int i = 0; i < 3; i++) {
        d.cor_capim[i] = CeuCampo(L, "cor_capim", i + 1, CAPIM[i]) / 255.0f;
        d.cor_pedra[i] = CeuCampo(L, "cor_pedra", i + 1, PEDRA[i]) / 255.0f;
    }
    lua_pushboolean(L, Detalhe_Ligar(&d));
    return 1;
}

/* HE18 (22/11): ps2.camera_modo("primeira", altura) / ps2.camera_modo("terceira"): a câmera nos olhos do jogador
 * (altura em metros acima dos pés; sem ela, 1,6 m), com o jogador escondido e a mira pelo analógico direito; ou a de
 * sempre. Devolve o modo que ficou ("primeira" ou "terceira"). Vale até mudar de novo (não some na troca de sala). */
static int L_camera_modo(lua_State *L)
{
    const char *modo = luaL_checkstring(L, 1);
    if (strcmp(modo, "primeira") == 0) Camera_PrimeiraPessoa((float)luaL_optnumber(L, 2, 1.6));
    else if (strcmp(modo, "terceira") == 0) Camera_PrimeiraPessoa(0.0f), Camera_Ombro(0.0f, 0.0f, 0.0f);
    else if (strcmp(modo, "ombro") == 0) {
        /* RV1: ps2.camera_modo("ombro" [, distancia, altura, lado]): atrás, acima dos pés e para a direita (metros) */
        Camera_PrimeiraPessoa(0.0f);
        Camera_Ombro((float)luaL_optnumber(L, 2, 1.8), (float)luaL_optnumber(L, 3, 1.55), (float)luaL_optnumber(L, 4, 0.45));
    } else return luaL_error(L, "ps2.camera_modo: o modo e \"primeira\", \"terceira\" ou \"ombro\" (veio \"%s\")", modo);
    lua_pushstring(L, Camera_PrimeiraAltura() > 0.0f ? "primeira" : (Camera_OmbroLigada() ? "ombro" : "terceira"));
    return 1;
}

/* RV1 (08/12): ps2.laser(ligar [, alcance, altura]): o laser da mira sobre o ombro (alcance em metros, sem ele 30; a
 * altura do cano acima dos pés, sem ela 1,3). ps2.laser_ponto() devolve a distância do cano, o ponto (x, y, z) e se
 * ele está num colisor, ou nil enquanto o laser não sai (desligado ou fora da câmera sobre o ombro). */
static int L_laser(lua_State *L)
{
    Mundo_Laser(lua_toboolean(L, 1), (float)luaL_optnumber(L, 2, 30.0), (float)luaL_optnumber(L, 3, 1.3));
    return 0;
}

/* RV9 (08/12): ps2.textura_filtro(ligar): o filtro bilinear nas texturas dos objetos do mundo (sem ele, como sempre:
 * a textura sem filtro, quadriculada de perto) */
static int L_textura_filtro(lua_State *L)
{
    Mundo_TexturaFiltro(lua_toboolean(L, 1));
    return 0;
}

/* RV9 (08/12): ps2.jogador_mostrar(mostrar): false deixa de desenhar o personagem do jogador (o boneco de caixas de
 * quem ainda não tem o modelo); true volta */
static int L_jogador_mostrar(lua_State *L)
{
    Mundo_JogadorMostrar(lua_toboolean(L, 1));
    return 0;
}

static int L_laser_ponto(lua_State *L)
{
    float p[3];
    int bateu = 0;
    float d = Mundo_LaserPonto(p, &bateu);
    if (d < 0.0f) {
        lua_pushnil(L);
        return 1;
    }
    lua_pushnumber(L, (lua_Number)d);
    for (int e = 0; e < 3; e++) lua_pushnumber(L, (lua_Number)p[e]);
    lua_pushboolean(L, bateu);
    int ent = Mundo_LaserEntidade();
    if (ent < 0) return 5;
    lua_pushinteger(L, ent + 1); /* RV2: a entidade em que o laser parou */
    return 6;
}

/* RV2 (08/12): ps2.tiro(dano): o tiro pela linha do laser. A entidade atingida leva o dano x o multiplicador da hitbox;
 * devolve a entidade e o nome da hitbox, ou nil (a parede, o nada ou o laser desligado). A munição é do script. */
static int L_tiro(lua_State *L)
{
    const char *hb = 0;
    int id = Mundo_LaserTiro((int)luaL_checkinteger(L, 1), &hb);
    if (id < 0) {
        lua_pushnil(L);
        return 1;
    }
    lua_pushinteger(L, id + 1);
    lua_pushstring(L, hb ? hb : "");
    return 2;
}

/* RV5 (08/12/2026): o script por ato. O jogo grande não cabe inteiro no script do ELF (64 KB): cada ato é um arquivo
 * Lua do disco (a pasta disco/ do projeto, por exemplo "ATOS/ATO1A.LUA", até ATO_MAX bytes), lido na troca de ato.
 * AtoRodar coleta o lixo (o ato de antes, já sem referência no jogo, sai da memória do Lua antes de o novo entrar),
 * compila e roda o texto: deixa na pilha o que o ato devolve (1 valor) ou nil e a mensagem do erro (2). */
#define ATO_MAX (64 * 1024)
static int AtoRodar(lua_State *L, const char *dados, int tam, const char *nome)
{
    lua_gc(L, LUA_GCCOLLECT, 0);
    if (luaL_loadbuffer(L, dados, (size_t)tam, nome) != LUA_OK || lua_pcall(L, 0, 1, 0) != LUA_OK) {
        lua_pushnil(L);
        lua_insert(L, -2);
        return 2;
    }
    return 1;
}

/* ps2.ato(arquivo): lê e roda o script do ato do disco; devolve o que ele devolve (a tabela do ato), ou nil e o erro.
 * O jogo guarda só a tabela do ato de agora: ao trocar, a do ato de antes fica sem dono e sai na coleta. */
static int L_ato(lua_State *L)
{
    const char *arq = luaL_checkstring(L, 1);
    int tam = Disco_Tamanho(arq);
    if (tam <= 0 || tam > ATO_MAX) {
        lua_pushnil(L);
        lua_pushfstring(L, "ps2.ato: %s %s", arq, tam <= 0 ? "nao esta no disco" : "passa de 64 KB");
        return 2;
    }
    char *dados = malloc((size_t)tam); /* só na troca de ato, nunca no quadro */
    if (!dados || Disco_Ler(arq, dados, tam) != tam) {
        free(dados);
        lua_pushnil(L);
        lua_pushfstring(L, "ps2.ato: a leitura de %s falhou", arq);
        return 2;
    }
    char nome[48];
    snprintf(nome, sizeof nome, "=%.40s", arq);
    int n = AtoRodar(L, dados, tam, nome);
    free(dados);
    return n;
}

/* HE17 (22/11): ps2.fundo(arquivo, x1, y1, z1, x2, y2, z2): o fundo pré-renderizado (o .FND do ps1cli ps2 fundo, em
 * disco/FUNDOS/) com a zona da câmera dele: com o jogador dentro da caixa, a câmera corta para a do arquivo e o quadro
 * começa pela imagem e pelo Z dela. Devolve o número do fundo, ou nil e o motivo. Some na troca de sala. */
static int L_fundo(lua_State *L)
{
    const char *arq = luaL_checkstring(L, 1);
    float mn[3], mx[3], pos[3], alvo[3];
    for (int e = 0; e < 3; e++) {
        mn[e] = (float)luaL_checknumber(L, 2 + e);
        mx[e] = (float)luaL_checknumber(L, 5 + e);
    }
    char erro[160];
    int id = Fundo_Carregar(arq, pos, alvo, erro, sizeof erro);
    if (id >= 0 && !Camera_FundoZona(mn, mx, pos, alvo, id)) {
        snprintf(erro, sizeof erro, "ja ha %d zonas de camera na sala (o maximo)", CAMERA_ZONAS);
        id = -1;
    }
    if (id < 0) {
        lua_pushnil(L);
        lua_pushstring(L, erro);
        return 2;
    }
    lua_pushinteger(L, id + 1);
    return 1;
}

/* ps2.ir_para(nome [, x, y, z, yaw]): troca para a sala nome (o fade, a sala de antes some, o entrar_sala(nome) do script
 * carrega a nova, o jogador vai para x, y, z). ps2.porta(x1, y1, z1, x2, y2, z2, destino, x, y, z [, yaw [, marca]]): uma porta da
 * sala atual (com a marca, trancada até ps2.marca(marca, true)). ps2.porta_trancada(): a porta trancada em que o jogador
 * acabou de entrar (1 = a primeira; nil = nenhuma), uma vez por entrada. ps2.sala_atual(): o nome. (sala.c, item 26b) */
static int L_ir_para(lua_State *L)
{
    lua_pushboolean(L, Sala_Ir(luaL_checkstring(L, 1), (float)luaL_optnumber(L, 2, 0), (float)luaL_optnumber(L, 3, 0), (float)luaL_optnumber(L, 4, 0),
                           (float)luaL_optnumber(L, 5, 0)));
    return 1;
}

static int L_porta(lua_State *L)
{
    float mn[3], mx[3];
    for (int e = 0; e < 3; e++) {
        mn[e] = (float)luaL_checknumber(L, 1 + e);
        mx[e] = (float)luaL_checknumber(L, 4 + e);
    }
    /* a marca (12) é lida antes de empilhar a resposta: depois, com 11 argumentos, a posição 12 seria a própria resposta */
    int marca = lua_isnoneornil(L, 12) ? 0 : (int)luaL_checkinteger(L, 12);
    int ok = Sala_Porta(mn, mx, luaL_checkstring(L, 7), (float)luaL_checknumber(L, 8), (float)luaL_checknumber(L, 9), (float)luaL_checknumber(L, 10),
                        (float)luaL_optnumber(L, 11, 0));
    if (ok && marca) Sala_PortaMarca(marca);
    lua_pushboolean(L, ok);
    return 1;
}

/* M7 (o porte do PS1, 08/11/2026): ps2.porta_modelo(obj [, lado, sentido]): o objeto obj (o número do ps2.objeto) é a folha
 * da última porta dada pelo ps2.porta e gira 90 graus em volta da dobradiça enquanto a tela escurece na troca por ela.
 * lado: -1 (o padrão) a dobradiça na ponta do começo do lado mais comprido, 1 na do fim; sentido: 1 (o padrão) ou -1. */
static int L_porta_modelo(lua_State *L)
{
    lua_pushboolean(L, Sala_PortaModelo((int)luaL_checkinteger(L, 1) - 1, (int)luaL_optinteger(L, 2, -1), (int)luaL_optinteger(L, 3, 1)));
    return 1;
}

static int L_porta_trancada(lua_State *L)
{
    int t = Sala_Trancada();
    if (t) lua_pushinteger(L, t);
    else lua_pushnil(L);
    return 1;
}

/* os sprites 2D no mundo (sprite3d.c, item 45c): ps2.sprite(atlas, x, y, z [, altura]) põe um sprite do atlas (o nome da
 * pasta em assets/sprites) com o pé em x, y, z e devolve o número (nil = cheio ou atlas que o jogo não tem);
 * ps2.sprite_quadro(n, q) para no quadro q; ps2.sprite_animar(n, ini, quantos, fps); ps2.sprite_mover(n, x, y, z);
 * ps2.sprite_modo(n, "cilindrico" ou "esferico"); ps2.sprite_apagar(n). Os sprites somem na troca de sala. */
static int L_sprite(lua_State *L)
{
    int a = Spr_Atlas(luaL_checkstring(L, 1));
    int id = a < 0 ? -1
                   : Spr_Criar(a, (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4), (float)luaL_optnumber(L, 5, 0));
    if (id < 0) lua_pushnil(L);
    else lua_pushinteger(L, id);
    return 1;
}

static int L_sprite_quadro(lua_State *L)
{
    lua_pushboolean(L, Spr_Quadro((int)luaL_checkinteger(L, 1), (int)luaL_checkinteger(L, 2)));
    return 1;
}

static int L_sprite_animar(lua_State *L)
{
    lua_pushboolean(L, Spr_Animar((int)luaL_checkinteger(L, 1), (int)luaL_checkinteger(L, 2), (int)luaL_checkinteger(L, 3), (int)luaL_checkinteger(L, 4)));
    return 1;
}

static int L_sprite_mover(lua_State *L)
{
    lua_pushboolean(L, Spr_Mover((int)luaL_checkinteger(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4)));
    return 1;
}

static int L_sprite_modo(lua_State *L)
{
    const char *m = luaL_checkstring(L, 2);
    int modo = strcmp(m, "esferico") == 0 ? SPR_ESFERICO : strcmp(m, "cilindrico") == 0 ? SPR_CILINDRICO : -1;
    if (modo < 0) return luaL_argerror(L, 2, "use \"cilindrico\" ou \"esferico\"");
    lua_pushboolean(L, Spr_Modo((int)luaL_checkinteger(L, 1), modo));
    return 1;
}

/* DT-340: ps2.sprite_frente(n, graus): para onde o sprite olha (0 = +Z, 90 = +X); num atlas com 8 direções, a direção
 * desenhada sai do ângulo entre a câmera e esta frente */
static int L_sprite_frente(lua_State *L)
{
    lua_pushboolean(L, Spr_Frente((int)luaL_checkinteger(L, 1), (float)luaL_checknumber(L, 2)));
    return 1;
}

static int L_sprite_apagar(lua_State *L)
{
    Spr_Apagar((int)luaL_checkinteger(L, 1));
    return 0;
}

/* a camada 2D (camada2d.c, item 43g): o HUD por cima do 3D, na ordem do número n (0 a 31). ps2.retangulo(n, x, y, l, a,
 * r, g, b [, alfa]); ps2.barra(n, x, y, l, a, valor, r, g, b) (valor de 0 a 1); ps2.imagem2d(n, atlas, quadro, x, y
 * [, escala]) (um quadro de um atlas de assets/sprites); ps2.camada2d_apagar(n); ps2.camada2d_limpar(). */
static int L_retangulo(lua_State *L)
{
    lua_pushboolean(L, C2d_Retangulo((int)luaL_checkinteger(L, 1), (int)luaL_checkinteger(L, 2), (int)luaL_checkinteger(L, 3), (int)luaL_checkinteger(L, 4),
                                     (int)luaL_checkinteger(L, 5), (int)luaL_checkinteger(L, 6), (int)luaL_checkinteger(L, 7), (int)luaL_checkinteger(L, 8),
                                     (int)luaL_optinteger(L, 9, 128)));
    return 1;
}

static int L_barra(lua_State *L)
{
    lua_pushboolean(L, C2d_Barra((int)luaL_checkinteger(L, 1), (int)luaL_checkinteger(L, 2), (int)luaL_checkinteger(L, 3), (int)luaL_checkinteger(L, 4),
                                 (int)luaL_checkinteger(L, 5), (float)luaL_checknumber(L, 6), (int)luaL_checkinteger(L, 7), (int)luaL_checkinteger(L, 8),
                                 (int)luaL_checkinteger(L, 9)));
    return 1;
}

static int L_imagem2d(lua_State *L)
{
    int a = Spr_Atlas(luaL_checkstring(L, 2));
    lua_pushboolean(L, a >= 0 && C2d_Imagem((int)luaL_checkinteger(L, 1), a, (int)luaL_checkinteger(L, 3), (int)luaL_checkinteger(L, 4),
                                            (int)luaL_checkinteger(L, 5), (float)luaL_optnumber(L, 6, 1.0)));
    return 1;
}

static int L_camada2d_apagar(lua_State *L)
{
    C2d_Apagar((int)luaL_checkinteger(L, 1));
    return 0;
}

static int L_camada2d_limpar(lua_State *L)
{
    (void)L;
    C2d_Limpar();
    return 0;
}

/* o inventário padrão (inventario.c, item 40e): ps2.inventario_adicionar(n, qtd), ps2.inventario_remover(n, qtd) (devolve
 * quanto tirou), ps2.inventario_qtd(n), ps2.inventario() (a tabela {[n] = qtd}), ps2.inventario_limpar(),
 * ps2.inventario_salvar() e ps2.inventario_carregar() (o INVENT.BIN do cartão) */
static int L_inventario_adicionar(lua_State *L)
{
    lua_pushboolean(L, Inv_Adicionar((int)luaL_checkinteger(L, 1), (int)luaL_optinteger(L, 2, 1)));
    return 1;
}

static int L_inventario_remover(lua_State *L)
{
    lua_pushinteger(L, Inv_Remover((int)luaL_checkinteger(L, 1), (int)luaL_optinteger(L, 2, 1)));
    return 1;
}

static int L_inventario_qtd(lua_State *L)
{
    lua_pushinteger(L, Inv_Qtd((int)luaL_checkinteger(L, 1)));
    return 1;
}

static int L_inventario(lua_State *L)
{
    int ids[INV_MAX], qtds[INV_MAX];
    int n = Inv_Itens(ids, qtds, INV_MAX);
    lua_createtable(L, 0, n);
    for (int i = 0; i < n && i < INV_MAX; i++) {
        lua_pushinteger(L, qtds[i]);
        lua_rawseti(L, -2, ids[i]);
    }
    return 1;
}

/* Os spawns (spawn.c, item 41): ps2.spawn("npc" / "mob" / "chefe", x, y, z [, { maximo, total, gatilho = "entrar" /
 * "perto" / "onda", distancia, depois, renascer = "sempre" / "uma_vez", marca, recarga, modelo, yaw }]) devolve o número
 * (1..32) ou nil; "depois" é o número do spawn da onda de antes; ps2.spawn_info(n) devolve criados, vivos, acabou;
 * ps2.spawns_limpar(). Os spawns somem na troca de sala. */
static int SpawnInt(lua_State *L, const char *nome, int atual)
{
    if (!lua_istable(L, 5)) return atual;
    lua_getfield(L, 5, nome);
    int v = lua_isnumber(L, -1) ? (int)lua_tointeger(L, -1) : atual;
    lua_pop(L, 1);
    return v;
}

static float SpawnNum(lua_State *L, const char *nome, float atual)
{
    if (!lua_istable(L, 5)) return atual;
    lua_getfield(L, 5, nome);
    float v = lua_isnumber(L, -1) ? (float)lua_tonumber(L, -1) : atual;
    lua_pop(L, 1);
    return v;
}

static const char *SpawnTexto(lua_State *L, const char *nome, const char *atual)
{
    if (!lua_istable(L, 5)) return atual;
    lua_getfield(L, 5, nome);
    const char *v = lua_isstring(L, -1) ? lua_tostring(L, -1) : atual;
    lua_pop(L, 1);
    return v; /* os textos ficam na tabela, que segue na pilha */
}

static int L_spawn(lua_State *L)
{
    const char *t = luaL_checkstring(L, 1);
    SpawnDef d;
    memset(&d, 0, sizeof d);
    d.tipo = strcmp(t, "chefe") == 0 ? ENT_CHEFE : (strcmp(t, "mob") == 0 ? ENT_MOB : ENT_NPC);
    d.x = (float)luaL_checknumber(L, 2);
    d.y = (float)luaL_checknumber(L, 3);
    d.z = (float)luaL_checknumber(L, 4);
    d.maximo = SpawnInt(L, "maximo", 1);
    d.total = SpawnInt(L, "total", 1);
    const char *g = SpawnTexto(L, "gatilho", "entrar");
    d.gatilho = strcmp(g, "perto") == 0 ? SPAWN_PERTO : (strcmp(g, "onda") == 0 ? SPAWN_ONDA : SPAWN_ENTRAR);
    d.distancia = SpawnNum(L, "distancia", 5.0f);
    d.depois = SpawnInt(L, "depois", 0) - 1;
    d.renascer = strcmp(SpawnTexto(L, "renascer", "sempre"), "uma_vez") == 0 ? SPAWN_UMA_VEZ : SPAWN_SEMPRE;
    d.marca = SpawnInt(L, "marca", 0);
    d.recarga = SpawnInt(L, "recarga", 120);
    d.rw = SpawnInt(L, "modelo", 0) - 1;
    d.yaw = SpawnNum(L, "yaw", 0.0f);
    d.ator = Ator_PorNome(SpawnTexto(L, "ator", "")); /* o ator animado (item 49f); -1 = nenhum */
    /* a IA (07/11): visao, alcance, velocidade (m/quadro), hp, ataque (a recarga em quadros) e patrulha = { x, z, ... } */
    d.visao = SpawnNum(L, "visao", 0.0f);
    d.alcance = SpawnNum(L, "alcance", 0.0f);
    d.velocidade = SpawnNum(L, "velocidade", 0.0f);
    d.hp = SpawnInt(L, "hp", 0);
    d.ataque_recarga = SpawnInt(L, "ataque", 0);
    if (lua_istable(L, 5)) {
        lua_getfield(L, 5, "patrulha");
        if (lua_istable(L, -1)) {
            int n = (int)lua_rawlen(L, -1);
            if (n % 2 || n > 16) return luaL_error(L, "spawn: a patrulha tem de 1 a 8 pontos (x, z de cada)");
            for (int k = 0; k < n; k++) {
                lua_rawgeti(L, -1, k + 1);
                d.patrulha[k] = (float)lua_tonumber(L, -1);
                lua_pop(L, 1);
            }
            d.n_patrulha = n / 2;
        }
        lua_pop(L, 1);
    }
    int id = Spawn_Criar(&d);
    if (id < 0) lua_pushnil(L);
    else lua_pushinteger(L, id + 1);
    return 1;
}

static int L_spawn_info(lua_State *L)
{
    int id = (int)luaL_checkinteger(L, 1) - 1;
    lua_pushinteger(L, Spawn_Criados(id));
    lua_pushinteger(L, Spawn_Vivos(id));
    lua_pushboolean(L, Spawn_Acabou(id));
    return 3;
}

static int L_spawns_limpar(lua_State *L)
{
    (void)L;
    Spawn_Limpar();
    return 0;
}

/* Os objetos posicionados (item 49a): ps2.objeto(nome ou número, x, y, z [, giro, escala, colide, por_dentro]) põe um
 * modelo da Produção IA no mundo e devolve o número dele (1..64) ou nil; o giro em radianos (0 = olhando para +Z), a
 * escala (1 = o tamanho do modelo), colide = false para o jogador passar e por_dentro = true para a casca vista por
 * dentro (o túnel, a caverna: a luz de dentro chega às paredes dela, RV19). ps2.objeto_mover(n, x, y, z [, giro]),
 * ps2.objeto_esconder(n [, esconder]), ps2.objetos_limpar() e ps2.modelos() (os nomes, na ordem). Somem na troca de sala. */
static int ModeloArg(lua_State *L, int i)
{
    if (lua_type(L, i) == LUA_TNUMBER) return (int)lua_tointeger(L, i) - 1;
    return Mundo_ModeloPorNome(luaL_checkstring(L, i));
}

static int L_objeto(lua_State *L)
{
    int mod = ModeloArg(L, 1);
    int colide = lua_isnoneornil(L, 7) ? 1 : lua_toboolean(L, 7);
    int id = Mundo_ObjetoColocar(mod, (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4),
                                 (float)luaL_optnumber(L, 5, 0.0), (float)luaL_optnumber(L, 6, 1.0), colide);
    if (id >= 0 && lua_toboolean(L, 8)) Mundo_ObjetoPorDentro(id, 1);
    if (id < 0) lua_pushnil(L);
    else lua_pushinteger(L, id + 1);
    return 1;
}

/* ps2.parede(x0, y0, z0, x1, y1, z1): uma caixa de colisão sem desenho (DT-112), da sala; devolve o número ou nil.
 * ps2.paredes_limpar() tira todas (a troca de sala já tira). */
/* ps2.fps(): os quadros do último segundo, o pior quadro dele e o último quadro (em milissegundos); ps2.fps_mostrar(ligar)
 * põe ou tira o número do canto da tela; ps2.girar_camera(giro) vira a câmera de seguir (em radianos, como o L1/R1) */
static int L_fps(lua_State *L)
{
    int f, pior, ultimo;
    Fps_Medida(&f, &pior, &ultimo);
    lua_pushinteger(L, f);
    lua_pushnumber(L, (lua_Number)pior / 1000.0);
    lua_pushnumber(L, (lua_Number)ultimo / 1000.0);
    return 3;
}

/* ps2.tempos(): o último quadro medido pelo Doutor, em microssegundos: o EE, o DMA, a VU1 e o GS (ver o doutor.h); o
 * 5º valor (HT5) é o número de trocas de textura do último quadro montado */
int Vu1_TrocasTextura(void);
static int L_tempos(lua_State *L)
{
    int ee, dma, vu, gs;
    Doutor_Tempos(&ee, &dma, &vu, &gs);
    lua_pushinteger(L, ee);
    lua_pushinteger(L, dma);
    lua_pushinteger(L, vu);
    lua_pushinteger(L, gs);
#ifdef PS2_DESENHO_VU1
    lua_pushinteger(L, Vu1_TrocasTextura());
#else
    lua_pushinteger(L, 0); /* HT5: só a VU1 conta as trocas de textura */
#endif
    return 5;
}

/* ps2.sobrepor([zerar]) (DT-303): o relatório do quadro em paralelo desde o começo (ou desde o último zerar): os quadros
 * terminados, quantos já tinham o desenho pronto quando o EE chegou, a espera do fim e os lugares que pararam o quadro
 * antes da hora. Com zerar = true, devolve e começa a contar de novo. */
static int L_sobrepor(lua_State *L)
{
    char t[320];
    Quadro_Relatorio(t, sizeof t);
    lua_pushstring(L, t);
    if (lua_toboolean(L, 1)) Quadro_Zerar();
    return 1;
}

/* ps2.dma_espera([zerar]): a maior espera de DMA do quadro em us (P39), para o percurso medir a folga do prazo */
static int L_dma_espera(lua_State *L)
{
    lua_pushinteger(L, (lua_Integer)Esperar_DmaPiorUs(lua_toboolean(L, 1)));
    return 1;
}

static int L_fps_mostrar(lua_State *L)
{
    Fps_Mostrar(lua_isnoneornil(L, 1) ? 1 : lua_toboolean(L, 1));
    if (!Fps_Mostrando() && s_m) Mundo_Texto(s_m, MUNDO_TEXTO_FPS, 0, 0, 0, 0, 0, 0);
    return 0;
}

/* ps2.medidor([ligar]) (MJ10): liga ou desliga a linha do medidor na tela (sem argumento, só lê) e devolve a média dos
 * últimos 30 quadros de cada parte, em ms: desenho, skin, IA, Lua e som */
static int L_medidor(lua_State *L)
{
    if (!lua_isnoneornil(L, 1)) {
        Fps_MedidorMostrar(lua_toboolean(L, 1));
        if (!Fps_MedidorMostrando() && s_m) Mundo_Texto(s_m, MUNDO_TEXTO_MEDIDOR, 0, 0, 0, 0, 0, 0);
    }
    int us[MED_PARTES];
    Fps_MedidorMedias(us);
    for (int i = 0; i < MED_PARTES; i++) lua_pushnumber(L, (lua_Number)us[i] / 1000.0);
    return MED_PARTES;
}

/* ps2.raio(x, y, z, dx, dy, dz [, max]) (TJ5b, 28/11/2026): o raio contra as caixas do mundo (as paredes, os objetos que
 * colidem e as do ps2.parede), a ideia do "ray" do Tyra sobre o Mundo_Raio da lanterna. A direção não precisa ser
 * unitária; max em metros (sem ele, 50). Devolve a distância e a normal da face batida (d, nx, ny, nz), ou nil se nada.
 * A caixa com a origem dentro não conta. Para a mira, a linha de visão e o "tem chão na frente". */
static int L_raio(lua_State *L)
{
    float de[3], dir[3];
    for (int e = 0; e < 3; e++) {
        de[e] = (float)luaL_checknumber(L, 1 + e);
        dir[e] = (float)luaL_checknumber(L, 4 + e);
    }
    float tam = sqrtf(dir[0] * dir[0] + dir[1] * dir[1] + dir[2] * dir[2]);
    if (tam < 1e-6f) return luaL_error(L, "ps2.raio: a direcao nao pode ser zero");
    for (int e = 0; e < 3; e++) dir[e] /= tam;
    float nrm[3] = { 0, 0, 0 };
    float d = Mundo_Raio(de, dir, (float)luaL_optnumber(L, 7, 50.0), nrm);
    if (d < 0.0f) {
        lua_pushnil(L);
        return 1;
    }
    lua_pushnumber(L, (lua_Number)d);
    for (int e = 0; e < 3; e++) lua_pushnumber(L, (lua_Number)nrm[e]);
    return 4;
}

/* ps2.vagas_ataque(perto, longe) (E3, 28/11/2026): o diretor de combate: no máximo "perto" inimigos atacando de perto e
 * "longe" à distância (alcance de 2,5 m ou mais) ao mesmo tempo; os outros rodeiam o jogador entre 2,5 e 4 m. 0, 0 =
 * desligado (o padrão). */
/* U2/U4 (28/11/2026): a multidão. ps2.multidao(ator, n [, {x, z, x, z, ...}]) cria n NPCs leves do ator (o nome do
 * atores.json ou o número) andando no laço de pontos (o caminho vale para todos; sem ele, o de antes); devolve quantos
 * couberam. ps2.multidao_info() devolve os vivos e os desenhados; ps2.multidao_promover([metros]) tira o mais perto do
 * jogador (até 3 m) e o cria como NPC de verdade (o número da entidade ou nil); ps2.multidao_limpar() apaga todos. */
static int L_multidao(lua_State *L)
{
    int ator = lua_type(L, 1) == LUA_TSTRING ? Ator_PorNome(lua_tostring(L, 1)) : (int)luaL_checkinteger(L, 1);
    if (lua_istable(L, 3)) {
        float xz[MULT_PONTOS * 2];
        int n = (int)lua_rawlen(L, 3);
        if (n > MULT_PONTOS * 2) n = MULT_PONTOS * 2;
        for (int i = 0; i < n; i++) {
            lua_rawgeti(L, 3, i + 1);
            xz[i] = (float)lua_tonumber(L, -1);
            lua_pop(L, 1);
        }
        Mult_Pontos(xz, n / 2);
    }
    lua_pushinteger(L, Mult_Criar(ator, (int)luaL_checkinteger(L, 2)));
    return 1;
}

static int L_multidao_info(lua_State *L)
{
    lua_pushinteger(L, Mult_Vivos());
    lua_pushinteger(L, Mult_Desenhados());
    return 2;
}

static int L_multidao_promover(lua_State *L)
{
    if (!s_m) return 0;
    const float jp[3] = { s_m->jog.x, s_m->jog.y, s_m->jog.z };
    int id = Mult_Promover(jp, (float)luaL_optnumber(L, 1, 3.0));
    if (id < 0) lua_pushnil(L);
    else lua_pushinteger(L, id);
    return 1;
}

static int L_multidao_limpar(lua_State *L)
{
    (void)L;
    Mult_Limpar();
    return 0;
}

/* ps2.ia_faixas(ligar) (U1, 28/11/2026): a IA das entidades por faixas de distância (a cada 1, 4, 16 e 64 quadros até
 * 15, 40, 100 m e além), para muitos inimigos; devolve quantas vezes a IA rodou desde o começo */
static int L_ia_faixas(lua_State *L)
{
    if (!lua_isnoneornil(L, 1)) Ent_IaFaixas(lua_toboolean(L, 1));
    lua_pushinteger(L, (lua_Integer)Ent_IaRodadas());
    return 1;
}

static int L_vagas_ataque(lua_State *L)
{
    Ent_VagasAtaque((int)luaL_checkinteger(L, 1), (int)luaL_optinteger(L, 2, 0));
    return 0;
}

/* TJ5c (28/11/2026): o desenho de depuração. ps2.linha(x1, y1, z1, x2, y2, z2 [, r, g, b]) e ps2.caixa_linhas(x1, y1,
 * z1, x2, y2, z2 [, r, g, b]) valem um quadro (chame no quadro()), por cima do 3D; ps2.depurar_caixas(ligar) desenha as
 * caixas de colisão do mundo a cada quadro. A cor padrão é amarela. */
static void SeisNumeros(lua_State *L, float *a, float *b)
{
    for (int e = 0; e < 3; e++) {
        a[e] = (float)luaL_checknumber(L, 1 + e);
        b[e] = (float)luaL_checknumber(L, 4 + e);
    }
}

static int L_linha(lua_State *L)
{
    float a[3], b[3];
    SeisNumeros(L, a, b);
    lua_pushboolean(L, Mundo_Linha3d(a, b, (int)luaL_optinteger(L, 7, 255), (int)luaL_optinteger(L, 8, 220), (int)luaL_optinteger(L, 9, 40)));
    return 1;
}

static int L_caixa_linhas(lua_State *L)
{
    float a[3], b[3];
    SeisNumeros(L, a, b);
    lua_pushboolean(L, Mundo_Caixa3d(a, b, (int)luaL_optinteger(L, 7, 255), (int)luaL_optinteger(L, 8, 220), (int)luaL_optinteger(L, 9, 40)));
    return 1;
}

static int L_depurar_caixas(lua_State *L)
{
    Mundo_DepurarCaixas(lua_toboolean(L, 1));
    return 0;
}

/* ps2.mallocs() (F2): as chamadas ao alocador contadas no laço desde o quadro 1 (o malloc_conta.c; a carga no meio do
 * jogo fica de fora). O percurso do gate anota as do percurso, que têm de ser 0. */
static int L_mallocs(lua_State *L)
{
    lua_pushinteger(L, MallocConta_Total());
    return 1;
}

static int L_girar_camera(lua_State *L)
{
    if (s_m) s_m->yaw = (float)luaL_checknumber(L, 1);
    return 0;
}

/* ps2.velocidade([v]) (DT-193): a velocidade do jogador em m/s, de 0 a 6 (3 = andar, o começo; 6 = o correr puro da
 * mistura de animações: acima de 3 o "correr" entra aos poucos). Sem número, só lê. Devolve a que ficou. */
static int L_velocidade(lua_State *L)
{
    float v = lua_isnoneornil(L, 1) ? -1.0f : (float)luaL_checknumber(L, 1);
    lua_pushnumber(L, (lua_Number)Jogador_Velocidade(v < 0.0f && !lua_isnoneornil(L, 1) ? 0.0f : v));
    return 1;
}

/* ps2.degrau([d]) (R3, 10/11): a altura do degrau que o jogador sobe andando, em metros, de 0 a 0,5 (0 = desligado, o
 * começo: só sobe pulando). Sem número, só lê. Devolve a que ficou. */
static int L_degrau(lua_State *L)
{
    float d = lua_isnoneornil(L, 1) ? -1.0f : (float)luaL_checknumber(L, 1);
    lua_pushnumber(L, (lua_Number)Jogador_Degrau(d < 0.0f && !lua_isnoneornil(L, 1) ? 0.0f : d));
    return 1;
}

/* ps2.mirar(ligar [, giro]) (DT-193): a mira que trava o corpo do jogador. Ligada sem giro, o corpo fica virado para onde
 * a câmera olha; com o giro (radianos, 0 = +Z), para ele. Andar de lado mistura os clipes "lado esquerdo"/"lado direito"
 * e andar para trás fica de costas. ps2.mirar(false) volta o corpo para onde anda. */
static int L_mirar(lua_State *L)
{
    if (!s_m) return 0;
    int ligar = lua_toboolean(L, 1);
    s_m->pers.mira = !ligar ? 0 : lua_isnoneornil(L, 2) ? 1 : 2;
    if (s_m->pers.mira == 2) s_m->pers.mira_yaw = (float)luaL_checknumber(L, 2);
    return 0;
}

/* O robô de QA (item 52a, teste/robo.lua): ps2.robo_botoes("cima", ...) aperta os botões no quadro de agora, como o
 * controle (o mesmo caminho do jogador: o direcional anda em relação à câmera); ps2.robo_conferir(x0, z0) -> os bits do
 * jogador contra as caixas desde (x0, z0) (1 atravessou, 2 dentro, 4 caiu); ps2.robo_entidades() -> vivas, num lugar
 * ruim; ps2.robo_portas() -> quantas portas a sala tem; ps2.robo_porta(i) -> x0, y0, z0, x1, y1, z1, destino, marca. */
static u32 s_robo_botoes, s_robo_ultimo;

u32 Script_RoboBotoes(void)
{
    u32 b = s_robo_botoes;
    s_robo_botoes = 0;
    s_robo_ultimo = b; /* DT-487: o ps2.botao do próximo quadro() também os vê */
    return b;
}

static int L_robo_botoes(lua_State *L)
{
    for (int i = 1; i <= lua_gettop(L); i++) {
        const char *n = luaL_checkstring(L, i);
        unsigned k = 0;
        while (k < sizeof BOTOES / sizeof BOTOES[0] && strcmp(n, BOTOES[k].nome) != 0) k++;
        if (k == sizeof BOTOES / sizeof BOTOES[0]) return luaL_argerror(L, i, "botão desconhecido");
        s_robo_botoes |= BOTOES[k].bit;
        s_botoes |= BOTOES[k].bit; /* DT-487: o resto deste quadro() já os vê no ps2.botao */
    }
    return 0;
}

static int L_robo_conferir(lua_State *L)
{
    float x0 = (float)luaL_checknumber(L, 1), z0 = (float)luaL_checknumber(L, 2);
    lua_pushinteger(L, s_m ? Mundo_RoboConferir(s_m, x0, z0) : 0);
    return 1;
}

static int L_robo_entidades(lua_State *L)
{
    int total = 0, ruins = s_m ? Mundo_RoboEntidades(s_m, &total) : 0;
    lua_pushinteger(L, total);
    lua_pushinteger(L, ruins);
    return 2;
}

static int L_robo_portas(lua_State *L)
{
    lua_pushinteger(L, Sala_Portas());
    return 1;
}

static int L_robo_porta(lua_State *L)
{
    float mn[3], mx[3];
    const char *destino;
    int marca;
    if (!Sala_PortaInfo((int)luaL_checkinteger(L, 1) - 1, mn, mx, &destino, &marca)) return 0;
    for (int e = 0; e < 3; e++) lua_pushnumber(L, mn[e]);
    for (int e = 0; e < 3; e++) lua_pushnumber(L, mx[e]);
    lua_pushstring(L, destino);
    lua_pushinteger(L, marca);
    return 8;
}

static int L_parede(lua_State *L)
{
    float a[3], b[3];
    for (int e = 0; e < 3; e++) {
        a[e] = (float)luaL_checknumber(L, 1 + e);
        b[e] = (float)luaL_checknumber(L, 4 + e);
    }
    int id = Mundo_Parede(a, b);
    if (id < 0) lua_pushnil(L);
    else lua_pushinteger(L, id + 1);
    return 1;
}

static int L_paredes_limpar(lua_State *L)
{
    (void)L;
    Mundo_ParedesLimpar();
    return 0;
}

static int L_objeto_mover(lua_State *L)
{
    lua_pushboolean(L, Mundo_ObjetoMover((int)luaL_checkinteger(L, 1) - 1, (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3),
                                         (float)luaL_checknumber(L, 4), (float)luaL_optnumber(L, 5, 0.0)));
    return 1;
}

static int L_objeto_esconder(lua_State *L)
{
    lua_pushboolean(L, Mundo_ObjetoEsconder((int)luaL_checkinteger(L, 1) - 1, lua_isnoneornil(L, 2) ? 1 : lua_toboolean(L, 2)));
    return 1;
}

/* F60: soltar_membro(osso): o membro do jogador (o osso, como no osso_ponto, e os que descem dele) sai e vira um pedaço;
 * soltar_membro(-1) volta o corpo inteiro; devolve os triângulos escondidos */
static int L_soltar_membro(lua_State *L)
{
    lua_pushinteger(L, s_m ? Mundo_JogadorMembro(s_m, (int)luaL_checkinteger(L, 1)) : 0);
    return 1;
}

/* F59: quebrar(id [, vidro]): o objeto some e vira cacos que caem, quicam e param (o vidro some em 5 s); devolve os cacos */
static int L_quebrar(lua_State *L)
{
    lua_pushinteger(L, Mundo_ObjetoQuebrar((int)luaL_checkinteger(L, 1) - 1, lua_toboolean(L, 2)));
    return 1;
}

static int L_objetos_limpar(lua_State *L)
{
    (void)L;
    Mundo_ObjetosLimpar();
    return 0;
}

static int L_modelos(lua_State *L)
{
    lua_newtable(L);
    for (int k = 0; k < g_ModelosCount && k < MODELOS_MAX; k++) {
        lua_pushstring(L, g_Modelos[k].nome ? g_Modelos[k].nome : "");
        lua_rawseti(L, -2, k + 1);
    }
    return 1;
}

/* A luz pré-calculada (luz_assada.c, item 49c): ps2.luz_assada(x, y, z, r, g, b, alcance [, sombra]) põe uma lâmpada da
 * sala (devolve o número, 1..16, ou nil), ps2.luz_assada_ambiente(r, g, b) a penumbra do resto (padrão 0,25 com a 1ª
 * lâmpada) e ps2.luzes_assadas_limpar(). A sala é repintada no quadro seguinte; na troca de sala elas somem. */
static int L_luz_assada(lua_State *L)
{
    int i = LuzAssada_Por((float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4),
                          (float)luaL_checknumber(L, 5), (float)luaL_checknumber(L, 6), (float)luaL_checknumber(L, 7), lua_toboolean(L, 8));
    if (i < 0) lua_pushnil(L);
    else lua_pushinteger(L, i + 1);
    return 1;
}

static int L_luz_assada_ambiente(lua_State *L)
{
    LuzAssada_Ambiente((float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3));
    return 0;
}

static int L_luzes_assadas_limpar(lua_State *L)
{
    (void)L;
    LuzAssada_Limpar();
    return 0;
}

/* Sondas manuais GI/PRT SH1 (realismo_ps2.c):
 * ps2.prt_limpar()
 * ps2.prt_sonda(x, y, z, raio, c0r, c0g, c0b, c1r, c1g, c1b, c2r, c2g, c2b, c3r, c3g, c3b) -> índice (1..32) ou nil
 * ps2.prt_quantas() -> total ativo na sala */
static int L_prt_limpar(lua_State *L)
{
    (void)L;
    Vkt_PrtLimpar();
    return 0;
}

static int L_prt_sonda(lua_State *L)
{
    VktPrtProbe p;
    int idx;
    memset(&p, 0, sizeof(p));
    p.pos[0] = (float)luaL_checknumber(L, 1);
    p.pos[1] = (float)luaL_checknumber(L, 2);
    p.pos[2] = (float)luaL_checknumber(L, 3);
    p.radius = (float)luaL_checknumber(L, 4);
    p.c0[0] = (float)luaL_checknumber(L, 5);
    p.c0[1] = (float)luaL_checknumber(L, 6);
    p.c0[2] = (float)luaL_checknumber(L, 7);
    p.c1[0] = (float)luaL_checknumber(L, 8);
    p.c1[1] = (float)luaL_checknumber(L, 9);
    p.c1[2] = (float)luaL_checknumber(L, 10);
    p.c2[0] = (float)luaL_checknumber(L, 11);
    p.c2[1] = (float)luaL_checknumber(L, 12);
    p.c2[2] = (float)luaL_checknumber(L, 13);
    p.c3[0] = (float)luaL_checknumber(L, 14);
    p.c3[1] = (float)luaL_checknumber(L, 15);
    p.c3[2] = (float)luaL_checknumber(L, 16);
    idx = Vkt_PrtAdicionarSonda(&p);
    if (idx < 0) lua_pushnil(L);
    else lua_pushinteger(L, idx + 1);
    return 1;
}

static int L_prt_quantas(lua_State *L)
{
    lua_pushinteger(L, Vkt_PrtQuantas());
    return 1;
}

static int L_objeto_gi(lua_State *L)
{
    int id = (int)luaL_checkinteger(L, 1) - 1;
    int recebe = lua_isnoneornil(L, 2) ? 1 : lua_toboolean(L, 2);
    lua_pushboolean(L, Mundo_ObjetoGi(id, recebe));
    return 1;
}

/* Oclusão acústica real na SPU2 (abafa_som ponderado + caixas acústicas explícitas para portas/paredes):
 * ps2.objeto_abafa_som(id, ativo [, absorcao]) -> bool
 * ps2.som_caixa(minx, miny, minz, maxx, maxy, maxz [, absorcao]) -> idx (1..64) ou nil
 * ps2.som_caixa_ativa(idx, ativa) -> bool
 * ps2.som_limpar_caixas()
 * ps2.som_oclusao(x1, y1, z1, x2, y2, z2) -> ganho, paredes */
static int L_objeto_abafa_som(lua_State *L)
{
    int id = (int)luaL_checkinteger(L, 1) - 1;
    int ativo = lua_isnoneornil(L, 2) ? 1 : lua_toboolean(L, 2);
    float abs_val = (float)luaL_optnumber(L, 3, VKT_SOM_ABSORCAO_PADRAO);
    lua_pushboolean(L, Mundo_ObjetoAbafaSom(id, ativo, abs_val));
    return 1;
}

static int L_som_caixa(lua_State *L)
{
    float mn[3] = { (float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3) };
    float mx[3] = { (float)luaL_checknumber(L, 4), (float)luaL_checknumber(L, 5), (float)luaL_checknumber(L, 6) };
    float abs_val = (float)luaL_optnumber(L, 7, VKT_SOM_ABSORCAO_PADRAO);
    int idx = Vkt_SomRegistrarCaixa(mn, mx, abs_val, 0u);
    if (idx < 0) lua_pushnil(L);
    else lua_pushinteger(L, idx + 1);
    return 1;
}

static int L_som_caixa_ativa(lua_State *L)
{
    int idx = (int)luaL_checkinteger(L, 1) - 1;
    int ativa = lua_toboolean(L, 2);
    lua_pushboolean(L, Vkt_SomCaixaAtiva(idx, ativa));
    return 1;
}

static int L_som_limpar_caixas(lua_State *L)
{
    (void)L;
    Vkt_SomLimpar();
    return 0;
}

static int L_som_oclusao(lua_State *L)
{
    float de[3] = { (float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3) };
    float ate[3] = { (float)luaL_checknumber(L, 4), (float)luaL_checknumber(L, 5), (float)luaL_checknumber(L, 6) };
    int paredes = 0;
    float g = Mundo_LinhaSom(de, ate, &paredes);
    lua_pushnumber(L, g);
    lua_pushinteger(L, paredes);
    return 2;
}

/* Blinn-Phong + Bump Mapping no espaço tangente (blinn_bump_ps2.c):
 * ps2.blinn_luz(dx, dy, dz, r, g, b)
 * ps2.blinn_camera(x, y, z)
 * ps2.blinn_material(id, forca, brilho, bump [, sr, sg, sb])
 * ps2.blinn_desligar(id)
 * ps2.blinn_limpar()
 * ps2.blinn_uv_bump(tx, ty, tz, bx, by, bz, lx, ly, lz, escala) -> du, dv */
static int L_blinn_luz(lua_State *L)
{
    BlinnBump_DefinirLuz((float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3),
                         (float)luaL_optnumber(L, 4, 1.0), (float)luaL_optnumber(L, 5, 1.0), (float)luaL_optnumber(L, 6, 1.0));
    return 0;
}

static int L_blinn_camera(lua_State *L)
{
    BlinnBump_DefinirCamera((float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3));
    return 0;
}

static int L_blinn_material(lua_State *L)
{
    int id = (int)luaL_checkinteger(L, 1) - 1;
    float forca = (float)luaL_checknumber(L, 2);
    float brilho = (float)luaL_optnumber(L, 3, 32.0);
    float bump = (float)luaL_optnumber(L, 4, 0.0);
    float sr = (float)luaL_optnumber(L, 5, 1.0);
    float sg = (float)luaL_optnumber(L, 6, 1.0);
    float sb = (float)luaL_optnumber(L, 7, 1.0);
    float fresnel = (float)luaL_optnumber(L, 8, 0.55);
    lua_pushboolean(L, Mundo_ObjetoBlinn(id, forca, brilho, bump, sr, sg, sb, fresnel));
    return 1;
}

static int L_blinn_desligar(lua_State *L)
{
    int id = (int)luaL_checkinteger(L, 1) - 1;
    lua_pushboolean(L, Mundo_ObjetoBlinnDesligar(id));
    return 1;
}

static int L_blinn_limpar(lua_State *L)
{
    (void)L;
    BlinnBump_Limpar();
    return 0;
}

static int L_blinn_uv_bump(lua_State *L)
{
    float t[3] = { (float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3) };
    float b[3] = { (float)luaL_checknumber(L, 4), (float)luaL_checknumber(L, 5), (float)luaL_checknumber(L, 6) };
    float l[3] = { (float)luaL_checknumber(L, 7), (float)luaL_checknumber(L, 8), (float)luaL_checknumber(L, 9) };
    float escala = (float)luaL_optnumber(L, 10, 0.015);
    float du = 0.0f, dv = 0.0f;
    BlinnBump_DeslocamentoEmbossUV(t, b, l, escala, &du, &dv);
    lua_pushnumber(L, du);
    lua_pushnumber(L, dv);
    return 2;
}

/* ps2.blinn_matcap(brilho, forca, fresnel [, sr, sg, sb]) — envia lóbulo Blinn-Phong + Fresnel 64x64 ao 2º passe VU1 */
static int L_blinn_matcap(lua_State *L)
{
    float brilho = (float)luaL_optnumber(L, 1, 32.0);
    float forca = (float)luaL_optnumber(L, 2, 0.9);
    float fresnel = (float)luaL_optnumber(L, 3, 0.6);
    float sr = (float)luaL_optnumber(L, 4, 1.0);
    float sg = (float)luaL_optnumber(L, 5, 0.96);
    float sb = (float)luaL_optnumber(L, 6, 0.90);
    Reflexo_UsarBlinn(brilho, forca, fresnel, sr, sg, sb);
    return 0;
}

static int L_blinn_matcap_padrao(lua_State *L)
{
    (void)L;
    Reflexo_UsarPadrao();
    return 0;
}

/* ps2.blinn_bump_origem("auto" | "pc" | "textura" | "procedural") */
static int L_blinn_bump_origem(lua_State *L)
{
    const char *m = luaL_optstring(L, 1, "auto");
    int modo = BLINN_ORIGEM_AUTO;
    if (strcmp(m, "pc") == 0) modo = BLINN_ORIGEM_PC;
    else if (strcmp(m, "textura") == 0) modo = BLINN_ORIGEM_TEXTURA;
    else if (strcmp(m, "procedural") == 0) modo = BLINN_ORIGEM_PROCEDURAL;
    BlinnBump_DefinirOrigem(modo);
    return 0;
}

/* ps2.blinn_normal_info(id) -> fonte ("pc" | "registrado" | "textura" | "procedural" | "nenhum"), lado */
static int L_blinn_normal_info(lua_State *L)
{
    int id = (int)luaL_checkinteger(L, 1) - 1;
    int lado = 0;
    const char *fonte = Mundo_ObjetoNormalInfo(id, &lado);
    lua_pushstring(L, fonte);
    lua_pushinteger(L, lado);
    return 2;
}

/* A luz viva (luz_viva.h, RV19): ps2.luz_viva(n, x, y, z, r, g, b, alcance [, pisca_hz, fundo]) acende a luz n (1 ou 2)
 * do setor, calculada a cada quadro só nos objetos que ela alcança (só o n: apaga); ps2.lanterna_viva(ligar [, alcance,
 * r, g, b]) faz a lanterna do jogador clarear os vértices no cone dela; ps2.luzes_vivas_limpar() apaga tudo;
 * ps2.luzes_vivas() devolve quantas estão acesas, os pedaços e os vértices que elas alcançam, os vértices pintados
 * neste passo (a pintura tem um teto por passo e segue no próximo, em rodízio) e o tempo dela, em microssegundos. */
static int L_luz_viva(lua_State *L)
{
    int n = (int)luaL_checkinteger(L, 1) - 1;
    lua_pushboolean(L, LuzViva_Por(n, (float)luaL_optnumber(L, 2, 0.0), (float)luaL_optnumber(L, 3, 0.0), (float)luaL_optnumber(L, 4, 0.0),
                                   (float)luaL_optnumber(L, 5, 1.0), (float)luaL_optnumber(L, 6, 1.0), (float)luaL_optnumber(L, 7, 1.0),
                                   (float)luaL_optnumber(L, 8, 0.0), (float)luaL_optnumber(L, 9, 0.0), (float)luaL_optnumber(L, 10, 0.0)));
    return 1;
}

static int L_lanterna_viva(lua_State *L)
{
    LuzViva_Lanterna(lua_toboolean(L, 1), (float)luaL_optnumber(L, 2, 12.0), (float)luaL_optnumber(L, 3, 0.9), (float)luaL_optnumber(L, 4, 0.95),
                     (float)luaL_optnumber(L, 5, 1.0));
    return 0;
}

static int L_luzes_vivas_limpar(lua_State *L)
{
    (void)L;
    LuzViva_Limpar();
    return 0;
}

static int L_luzes_vivas(lua_State *L)
{
    int p, v, passo, us;
    Mundo_LuzVivaConta(&p, &v, &passo, &us);
    lua_pushinteger(L, LuzViva_Ativas());
    lua_pushinteger(L, p);
    lua_pushinteger(L, v);
    lua_pushinteger(L, passo);
    lua_pushinteger(L, us);
    return 5;
}

/* Os atores animados (ator.h, item 49f): ps2.entidade_ator(n, nome) dá à entidade o ator do atores.json (o clipe sai
 * do estado dela: parado, andar, correr, atacar, ser atingido, morrer); ps2.hitbox_osso(n, nome, osso, dx, dy, dz, raio
 * [, mult]) prende a hitbox ao osso pelo nome (ela segue a animação); ps2.atores() devolve os nomes. */
static int L_entidade_ator(lua_State *L)
{
    int t = Ator_PorNome(luaL_checkstring(L, 2));
    lua_pushboolean(L, t >= 0 && Ent_Ator((int)luaL_checkinteger(L, 1) - 1, t));
    return 1;
}

/* ps2.entidade_paleta(n, k): a paleta do ator da entidade n (as variações de NPC do editor de personagem, item 53f: a
 * mesma malha e a mesma textura, só a CLUT muda; 0 = a base); devolve se trocou */
static int L_entidade_paleta(lua_State *L)
{
    int id = (int)luaL_checkinteger(L, 1) - 1, k = (int)luaL_checkinteger(L, 2);
    const Entidade *e = Ent_Pegar(id);
    lua_pushboolean(L, e && e->ator >= 0 && (k == 0 || k < Mundo_PaletasAtor(e->ator)) && Ent_Paleta(id, k));
    return 1;
}

/* ps2.paleta(k): a paleta por faixas do jogador (item 53f; 0 = a base), devolve se trocou; ps2.paleta() devolve quantas
 * ele tem na VRAM (0 = só a de sempre) */
static int L_paleta(lua_State *L)
{
    if (lua_isnoneornil(L, 1)) {
        lua_pushinteger(L, Mundo_PaletasJogador());
        return 1;
    }
    lua_pushboolean(L, Mundo_PaletaJogador((int)luaL_checkinteger(L, 1)));
    return 1;
}

static int L_hitbox_osso(lua_State *L)
{
    lua_pushboolean(L, Ent_HitboxOsso((int)luaL_checkinteger(L, 1) - 1, luaL_checkstring(L, 2), luaL_checkstring(L, 3), (float)luaL_checknumber(L, 4),
                                      (float)luaL_checknumber(L, 5), (float)luaL_checknumber(L, 6), (float)luaL_checknumber(L, 7),
                                      (float)luaL_optnumber(L, 8, 1.0)));
    return 1;
}

static int L_atores(lua_State *L)
{
    lua_newtable(L);
    for (int k = 0; k < g_AtoresIaCount && k < ATORES_MAX; k++) {
        lua_pushstring(L, g_AtoresIa[k].nome ? g_AtoresIa[k].nome : "");
        lua_rawseti(L, -2, k + 1);
    }
    return 1;
}

/* As cenas cinematográficas (cinematica.c, item 49h): ps2.cinematica(nome, marcas) monta e toca; cada marca é uma tabela
 * com o tempo t (segundos) e uma das coisas: camera = {x, y, z, ax, ay, az}, fala = {quem, texto, segundos [, voz]},
 * andar = {n, x, z, segundos}, estado = {n, "parado"/"andar"/"atacar"/"dano"/"morto"}, escuro = {alfa, segundos},
 * musica = volume, flash = {alfa, segundos} (item 57), fim = true. Devolve quantas marcas. ps2.cinematica_tocando() e ps2.cinematica_pular(). No fim, a
 * function cinematica_fim(nome) do script. */
static float CinNum(lua_State *L, int tab, int k, float padrao)
{
    lua_rawgeti(L, tab, k);
    float v = lua_isnumber(L, -1) ? (float)lua_tonumber(L, -1) : padrao;
    lua_pop(L, 1);
    return v;
}

static int CinEstado(const char *s)
{
    static const char *const n[] = { "parado", "olhar", "andar", "perseguir", "atacar", "dano", "morto" };
    for (int k = 0; k <= EST_MORTO; k++)
        if (strcmp(s, n[k]) == 0 || strcmp(s, Ent_NomeEstado(k)) == 0) return k;
    return -1;
}

static int L_cinematica(lua_State *L)
{
    const char *nome = luaL_checkstring(L, 1);
    luaL_checktype(L, 2, LUA_TTABLE);
    Cin_Nova(nome);
    int n = (int)lua_rawlen(L, 2), feitas = 0;
    for (int i = 1; i <= n; i++) {
        lua_rawgeti(L, 2, i);
        int m_ix = lua_gettop(L);
        if (!lua_istable(L, m_ix)) return luaL_error(L, "cinematica: a marca %d nao e uma tabela", i);
        CinMarca m;
        memset(&m, 0, sizeof m);
        lua_getfield(L, m_ix, "t");
        m.t = (float)luaL_optnumber(L, -1, 0);
        lua_pop(L, 1);
        m.tipo = -1;
        lua_getfield(L, m_ix, "camera");
        if (lua_istable(L, -1)) {
            m.tipo = CIN_CAMERA;
            for (int k = 0; k < 6; k++) m.v[k] = CinNum(L, lua_gettop(L), k + 1, 0);
            /* P37: camera = {x, y, z, ax, ay, az, "curva"}: desta marca até a próxima, a curva pelos vizinhos */
            lua_rawgeti(L, -1, 7);
            if (lua_type(L, -1) == LUA_TSTRING && strcmp(lua_tostring(L, -1), "curva") == 0) snprintf(m.texto, sizeof m.texto, "curva");
            lua_pop(L, 1);
        }
        lua_pop(L, 1);
        lua_getfield(L, m_ix, "fala");
        if (m.tipo < 0 && lua_istable(L, -1)) {
            int f = lua_gettop(L);
            m.tipo = CIN_FALA;
            lua_rawgeti(L, f, 1);
            lua_rawgeti(L, f, 2);
            const char *quem = lua_tostring(L, -2), *texto = lua_tostring(L, -1);
            if (quem && quem[0]) snprintf(m.texto, sizeof m.texto, "%s: %s", quem, texto ? texto : "");
            else snprintf(m.texto, sizeof m.texto, "%s", texto ? texto : "");
            lua_pop(L, 2);
            m.v[0] = CinNum(L, f, 3, 3);
            lua_rawgeti(L, f, 4);
            if (lua_isstring(L, -1)) snprintf(m.voz, sizeof m.voz, "%s", lua_tostring(L, -1));
            lua_pop(L, 1);
        }
        lua_pop(L, 1);
        lua_getfield(L, m_ix, "andar");
        if (m.tipo < 0 && lua_istable(L, -1)) {
            m.tipo = CIN_ANDAR;
            m.v[0] = CinNum(L, lua_gettop(L), 1, 0) - 1;
            for (int k = 1; k < 4; k++) m.v[k] = CinNum(L, lua_gettop(L), k + 1, 0);
        }
        lua_pop(L, 1);
        lua_getfield(L, m_ix, "estado");
        if (m.tipo < 0 && lua_istable(L, -1)) {
            m.tipo = CIN_ESTADO;
            m.v[0] = CinNum(L, lua_gettop(L), 1, 0) - 1;
            lua_rawgeti(L, -1, 2);
            int est = lua_type(L, -1) == LUA_TSTRING ? CinEstado(lua_tostring(L, -1)) : (int)luaL_optinteger(L, -1, 0);
            lua_pop(L, 1);
            if (est < 0) return luaL_error(L, "cinematica: o estado da marca %d nao existe", i);
            m.v[1] = (float)est;
        }
        lua_pop(L, 1);
        lua_getfield(L, m_ix, "escuro");
        if (m.tipo < 0 && lua_istable(L, -1)) {
            m.tipo = CIN_ESCURO;
            m.v[0] = CinNum(L, lua_gettop(L), 1, 128);
            m.v[1] = CinNum(L, lua_gettop(L), 2, 1);
        }
        lua_pop(L, 1);
        lua_getfield(L, m_ix, "musica");
        if (m.tipo < 0 && lua_isnumber(L, -1)) {
            m.tipo = CIN_MUSICA;
            m.v[0] = (float)lua_tonumber(L, -1);
        } else if (m.tipo < 0 && lua_istable(L, -1)) {
            /* musica = {"faixa", volume}: troca de faixa (item 49i) */
            m.tipo = CIN_MUSICA;
            lua_rawgeti(L, -1, 1);
            if (lua_isstring(L, -1)) snprintf(m.texto, sizeof m.texto, "%s", lua_tostring(L, -1));
            lua_pop(L, 1);
            m.v[0] = CinNum(L, lua_gettop(L), 2, 100);
        }
        lua_pop(L, 1);
        lua_getfield(L, m_ix, "filme");
        if (m.tipo < 0 && lua_istable(L, -1)) {
            /* filme = {"nome", x, z, graus}: o filme da aba Filme 3D na âncora (item 54d) */
            m.tipo = CIN_FILME;
            lua_rawgeti(L, -1, 1);
            if (lua_isstring(L, -1)) snprintf(m.texto, sizeof m.texto, "%s", lua_tostring(L, -1));
            lua_pop(L, 1);
            for (int k = 0; k < 3; k++) m.v[k] = CinNum(L, lua_gettop(L), k + 2, 0);
        }
        lua_pop(L, 1);
        lua_getfield(L, m_ix, "flash");
        if (m.tipo < 0 && lua_istable(L, -1)) {
            /* flash = {alfa, segundos}: a tela branca que some (a pista do flash do Filme 3D, item 57) */
            m.tipo = CIN_FLASH;
            m.v[0] = CinNum(L, lua_gettop(L), 1, 128);
            m.v[1] = CinNum(L, lua_gettop(L), 2, 0.25f);
        }
        lua_pop(L, 1);
        lua_getfield(L, m_ix, "fim");
        if (m.tipo < 0 && lua_toboolean(L, -1)) m.tipo = CIN_FIM;
        lua_pop(L, 1);
        if (m.tipo < 0) return luaL_error(L, "cinematica: a marca %d nao tem camera, fala, andar, estado, escuro, musica, filme, flash nem fim", i);
        feitas += Cin_Marca(&m);
        lua_pop(L, 1);
    }
    if (!Cin_Tocar()) feitas = 0;
    lua_pushinteger(L, feitas);
    return 1;
}

static int L_cinematica_tocando(lua_State *L)
{
    lua_pushboolean(L, Cin_Tocando());
    return 1;
}

static int L_cinematica_pular(lua_State *L)
{
    (void)L;
    Cin_Quadro(1);
    return 0;
}

/* DT-313: ps2.clipe(nome [, repetir]) toca um clipe do jogador pelo nome por cima do estado (parado, andar, pulo) até
 * acabar (com repetir = true, até ps2.clipe_parar()); true = o jogador tem o clipe. ps2.clipe_tocando() = true enquanto toca. */
/* DT-330: ps2.entidade_filme(n, nome) toca o filme da aba Filme 3D na entidade n (um ator com "filmes": true no
 * atores.json); true = começou. ps2.entidade_filme_tocando(n). */
static int L_entidade_filme(lua_State *L)
{
    lua_pushboolean(L, Ent_Filme((int)luaL_checkinteger(L, 1), luaL_checkstring(L, 2)));
    return 1;
}

static int L_entidade_filme_tocando(lua_State *L)
{
    lua_pushboolean(L, Ent_FilmeTocando((int)luaL_checkinteger(L, 1)));
    return 1;
}

/* clipe(nome [, laco [, mascara]]): o clipe do jogador por cima do estado; P28: mascara = "tronco" (o clipe no tronco, nos
 * braços e na cabeça; as pernas seguem andando), "pernas" ou "todo" (o padrão) */
static int L_clipe(lua_State *L)
{
    const char *m = luaL_optstring(L, 3, "todo");
    int mascara = strcmp(m, "tronco") == 0 ? PERS_MASCARA_TRONCO : (strcmp(m, "pernas") == 0 ? PERS_MASCARA_PERNAS : PERS_MASCARA_TODO);
    if (mascara == PERS_MASCARA_TODO && strcmp(m, "todo") != 0) return luaL_argerror(L, 3, "\"tronco\", \"pernas\" ou \"todo\"");
    lua_pushboolean(L, Personagem_TocarClipeMascara(luaL_checkstring(L, 1), lua_toboolean(L, 2), mascara));
    return 1;
}

static int L_clipe_parar(lua_State *L)
{
    (void)L;
    Personagem_PararClipe();
    return 0;
}

static int L_clipe_tocando(lua_State *L)
{
    lua_pushboolean(L, Personagem_ClipeTocando() >= 0);
    return 1;
}

/* ps2.fisica_secundaria(ligar [, lista_ossos]): opcao B de fisica em tempo real (mola amortecida nos ossos
 * secundarios de cabelo/busto). lista_ossos = { { osso=idx, rigidez=k, amortece=c, ganho=g, tipo=0|1 }, ... }. */
static int L_fisica_secundaria(lua_State *L)
{
    if (lua_isnoneornil(L, 1)) {
        lua_pushboolean(L, Personagem_FisicaSecundariaAtiva());
        return 1;
    }
    int ligar = lua_toboolean(L, 1);
    if (lua_istable(L, 2)) {
        Personagem_FisicaSecundariaLimpar();
        int n = (int)lua_rawlen(L, 2);
        if (n > PERS_FIS_MAX) n = PERS_FIS_MAX;
        for (int i = 1; i <= n; i++) {
            lua_rawgeti(L, 2, i);
            if (lua_istable(L, -1)) {
                lua_getfield(L, -1, "osso");
                int osso = (int)luaL_optinteger(L, -1, -1);
                lua_pop(L, 1);
                lua_getfield(L, -1, "rigidez");
                float rig = (float)luaL_optnumber(L, -1, 34.0);
                lua_pop(L, 1);
                lua_getfield(L, -1, "amortece");
                float amo = (float)luaL_optnumber(L, -1, 6.2);
                lua_pop(L, 1);
                lua_getfield(L, -1, "ganho");
                float gan = (float)luaL_optnumber(L, -1, 1.0);
                lua_pop(L, 1);
                lua_getfield(L, -1, "tipo");
                int tipo = (int)luaL_optinteger(L, -1, 0);
                lua_pop(L, 1);
                Personagem_FisicaSecundariaOsso(osso, rig, amo, gan, tipo);
            }
            lua_pop(L, 1);
        }
    }
    Personagem_FisicaSecundariaLigar(ligar);
    lua_pushboolean(L, Personagem_FisicaSecundariaAtiva());
    return 1;
}

/* O Filme 3D (item 54d): ps2.filme(nome [, x, z, graus]) toca o filme no jogador na âncora (true = começou; false = o
 * filme não existe ou o jogador não tem o clipe dele), ps2.filme_tocando() e ps2.filme_parar(). */
static int L_filme(lua_State *L)
{
    const char *nome = luaL_checkstring(L, 1);
    float x = (float)luaL_optnumber(L, 2, 0), z = (float)luaL_optnumber(L, 3, 0), g = (float)luaL_optnumber(L, 4, 0);
    lua_pushboolean(L, Filme3d_Tocar(nome, x, z, g * (3.14159265f / 180.0f)));
    return 1;
}

static int L_filme_tocando(lua_State *L)
{
    lua_pushboolean(L, Filme3d_Tocando());
    return 1;
}

static int L_filme_parar(lua_State *L)
{
    (void)L;
    Filme3d_Parar();
    return 0;
}

/* As faixas da música (item 49i): cada .mid de assets/musica é uma faixa com o nome do arquivo. ps2.musica(nome ou
 * número [, repetir = true [, fade em segundos = 1]]) troca (a de agora abaixa e a nova sobe), ps2.musica_parar([fade]),
 * ps2.musica_atual() (o nome ou nil) e ps2.musica_faixas() (a lista dos nomes). */
static int FaixaArg(lua_State *L, int i)
{
    if (lua_type(L, i) == LUA_TNUMBER) return (int)lua_tointeger(L, i) - 1;
    return Musica_FaixaPorNome(luaL_checkstring(L, i));
}

static int L_musica(lua_State *L)
{
    int n = FaixaArg(L, 1);
    int repetir = lua_isnoneornil(L, 2) ? 1 : lua_toboolean(L, 2);
    int fade = (int)(luaL_optnumber(L, 3, 1.0) * 60.0 + 0.5);
    int compasso = lua_toboolean(L, 4); /* F45: ps2.musica(nome, repetir, fade, true) troca no próximo compasso */
    int ok = n >= 0 && Musica_Iniciar() && (compasso ? Musica_TocarFaixaNoCompasso(n, repetir, fade) : Musica_TocarFaixa(n, repetir, fade));
    lua_pushboolean(L, ok);
    return 1;
}

static int L_musica_parar(lua_State *L)
{
    Musica_Parar((int)(luaL_optnumber(L, 1, 1.0) * 60.0 + 0.5));
    return 0;
}

static int L_musica_atual(lua_State *L)
{
    int f = Musica_Faixa();
    if (f < 0) lua_pushnil(L);
    else lua_pushstring(L, Musica_NomeFaixa(f));
    return 1;
}

static int L_musica_faixas(lua_State *L)
{
    lua_newtable(L);
    for (int k = 0; k < Musica_Faixas(); k++) {
        lua_pushstring(L, Musica_NomeFaixa(k));
        lua_rawseti(L, -2, k + 1);
    }
    return 1;
}

/* A música de combate automática (item 50g, musica_combate.h): ps2.musica_combate(faixa [, fade de entrada = 1 s
 * [, fade de saída = 2 s [, espera = 3 s]]]) no entrar_sala: quando um inimigo persegue o jogador, a faixa entra; sem
 * ninguém perseguindo pela espera, a de antes volta. ps2.musica_combate(nil) desliga. ps2.em_combate() = true enquanto
 * a de combate toca pelos inimigos. */
static int L_musica_combate(lua_State *L)
{
    if (lua_isnoneornil(L, 1)) {
        MusCombate_Desligar();
        lua_pushboolean(L, 1);
        return 1;
    }
    int n = FaixaArg(L, 1);
    int ent = (int)(luaL_optnumber(L, 2, 1.0) * 60.0 + 0.5), sai = (int)(luaL_optnumber(L, 3, 2.0) * 60.0 + 0.5);
    int espera = (int)(luaL_optnumber(L, 4, 3.0) * 60.0 + 0.5);
    lua_pushboolean(L, n >= 0 && Musica_Iniciar() && MusCombate_Definir(n, ent, sai, espera));
    return 1;
}

/* F32: ps2.musica_camadas(calma, tensao, persegue [, troca = 1,5 s [, raio = 12 m]]): as máscaras dos canais MIDI de cada
 * camada da faixa (bit c = canal c); o volume de cada uma segue a ameaça (o inimigo mais perto no raio, a perseguição).
 * ps2.musica_camadas(nil) desliga. */
static int L_musica_camadas(lua_State *L)
{
    if (lua_isnoneornil(L, 1)) Musica_Camadas(0u, 0u, 0u, 1.5f, 0.0f);
    else
        Musica_Camadas((unsigned int)luaL_checkinteger(L, 1), (unsigned int)luaL_checkinteger(L, 2), (unsigned int)luaL_checkinteger(L, 3),
                       (float)luaL_optnumber(L, 4, 1.5), (float)luaL_optnumber(L, 5, 12.0));
    lua_pushboolean(L, Musica_CamadasRaio() > 0.0f);
    return 1;
}

/* F12: ps2.monitor(ligar [, limite_kb = 1024]): o monitor de hardware na tela (a folga do heap e da pilha, os triângulos
 * da VU1 e do EE, as vozes e a RAM do SPU2), em vermelho com a folga do heap abaixo do limite. */
static int L_monitor(lua_State *L)
{
    Doutor_Monitor(lua_toboolean(L, 1), (int)luaL_optinteger(L, 2, 1024));
    return 0;
}

static int L_em_combate(lua_State *L)
{
    lua_pushboolean(L, MusCombate_EmCombate());
    return 1;
}

/* O jogo online (item 50, online.c): ps2.online() = nil fora da partida; na partida, a tabela { id = o meu número,
 * lider = o do líder, sala = a sala do servidor (1..25), ping = ms, jogadores = { {id, nome, x, y, z, entidade}... } }
 * (os outros); ps2.online_evento(tipo, a, b, c, d) manda um evento para todos (confiável; tipo de 0 a 255, os números
 * inteiros); ps2.online_ator(nome) o ator dos outros jogadores; ps2.online_lobby() abre o lobby (como o Select na
 * pausa); ps2.online_sair() sai da partida. O script recebe online_comecar(semente, id, lider), online_evento(quem,
 * tipo, a, b, c, d), online_frase(quem, n, texto), online_lider(id) e online_item(quem, n, qtd) (o item do cartão de
 * quem entrou na sala, DT-163). A sala de espera (DT-163): ps2.online_item(n [, qtd]) escolhe o item do cartão que eu
 * mostro (nil = o 1º do INVENT.BIN do cartão; 0 = nenhum); ps2.online_itens({[n] = "NOME", ...}) dá os nomes dos itens
 * para a tela; ps2.online_falas(prefixo ou false) as falas gravadas da roda (o padrão "VOZ/RODA": VOZ/RODA1.VAG a
 * RODA8.VAG do disco). */
static int s_pediu_lobby;
int Script_PediuLobby(void)
{
    int p = s_pediu_lobby;
    s_pediu_lobby = 0;
    return p;
}

static int L_online(lua_State *L)
{
    Lobby *l = Online_Lobby();
    if (!Online_Ativo() || !l) {
        lua_pushnil(L);
        return 1;
    }
    lua_newtable(L);
    lua_pushinteger(L, l->meu_id);
    lua_setfield(L, -2, "id");
    lua_pushinteger(L, l->lider);
    lua_setfield(L, -2, "lider");
    lua_pushinteger(L, l->sala + 1);
    lua_setfield(L, -2, "sala");
    lua_pushinteger(L, l->canal.rtt < 0.0f ? -1 : (lua_Integer)(l->canal.rtt * 1000.0f / 60.0f));
    lua_setfield(L, -2, "ping");
    lua_newtable(L);
    int n = 0;
    for (int k = 0; k < ONLINE_REMOTOS; k++) {
        int id, ent;
        float p[3];
        if (!Online_Remoto(k, &id, &ent, p)) continue;
        lua_newtable(L);
        lua_pushinteger(L, id);
        lua_setfield(L, -2, "id");
        lua_pushstring(L, Lobby_NomeDe(l, id));
        lua_setfield(L, -2, "nome");
        lua_pushnumber(L, p[0]);
        lua_setfield(L, -2, "x");
        lua_pushnumber(L, p[1]);
        lua_setfield(L, -2, "y");
        lua_pushnumber(L, p[2]);
        lua_setfield(L, -2, "z");
        if (ent >= 0) {
            lua_pushinteger(L, ent + 1);
            lua_setfield(L, -2, "entidade");
        }
        lua_rawseti(L, -2, ++n);
    }
    lua_setfield(L, -2, "jogadores");
    return 1;
}

static int L_online_evento(lua_State *L)
{
    int v[4];
    for (int k = 0; k < 4; k++) v[k] = (int)luaL_optinteger(L, 2 + k, 0);
    lua_pushboolean(L, Online_Evento((int)luaL_checkinteger(L, 1) & 255, v, 4));
    return 1;
}

static int L_online_ator(lua_State *L)
{
    int t = lua_isnoneornil(L, 1) ? -1 : Ator_PorNome(luaL_checkstring(L, 1));
    Online_Ator(t);
    lua_pushboolean(L, t >= 0 || lua_isnoneornil(L, 1));
    return 1;
}

/* ps2.musica_lobby(nome ou nil): a música do lobby (o Studio põe a escolhida na aba 🌐 Rede & Jogo Online) */
static int L_musica_lobby(lua_State *L)
{
    int n = lua_isnoneornil(L, 1) ? -1 : FaixaArg(L, 1);
    Online_MusicaLobby(n);
    lua_pushboolean(L, n >= 0 || lua_isnoneornil(L, 1));
    return 1;
}

static int L_online_item(lua_State *L)
{
    if (lua_isnoneornil(L, 1)) Online_Item(-1, 0);
    else Online_Item((int)luaL_checkinteger(L, 1), (int)luaL_optinteger(L, 2, 1));
    return 0;
}

static int L_online_itens(lua_State *L)
{
    luaL_checktype(L, 1, LUA_TTABLE);
    Lobby_NomeItem(0, 0);
    int n = 0;
    lua_pushnil(L);
    while (lua_next(L, 1)) {
        if (lua_isinteger(L, -2) && lua_type(L, -1) == LUA_TSTRING) n += Lobby_NomeItem((int)lua_tointeger(L, -2), lua_tostring(L, -1));
        lua_pop(L, 1);
    }
    lua_pushinteger(L, n);
    return 1;
}

/* ps2.online_item_modo("texto" | "3d" | "os_dois"): como o item do cartão aparece na sala de espera (DT-350) */
static int L_online_item_modo(lua_State *L)
{
    const char *m = luaL_checkstring(L, 1);
    int modo = strcmp(m, "3d") == 0 ? LOBBY_ITEM_3D : strcmp(m, "os_dois") == 0 ? (LOBBY_ITEM_TEXTO | LOBBY_ITEM_3D) : strcmp(m, "texto") == 0 ? LOBBY_ITEM_TEXTO : 0;
    if (!modo) return luaL_error(L, "online_item_modo: \"texto\", \"3d\" ou \"os_dois\"");
    Lobby_ItemModo(modo);
    return 0;
}

/* ps2.online_item_modelo(n, modelo [, osso [, escala]]): o modelo 3D do item n do inventário na sala de espera (o nome ou o
 * número do modelo, como no ps2.objeto); osso = o nome do osso da mão do ator dos outros (sem: flutua ao lado); nil tira */
static int L_online_item_modelo(lua_State *L)
{
    int n = (int)luaL_checkinteger(L, 1);
    int mod = lua_isnoneornil(L, 2) ? -1 : ModeloArg(L, 2);
    if (!lua_isnoneornil(L, 2) && mod < 0) return luaL_error(L, "online_item_modelo: o modelo %s nao existe", lua_tostring(L, 2));
    lua_pushboolean(L, Online_ItemModelo(n, mod, luaL_optstring(L, 3, ""), (float)luaL_optnumber(L, 4, 1.0)));
    return 1;
}

static int L_online_falas(lua_State *L)
{
    if (lua_isboolean(L, 1) && !lua_toboolean(L, 1)) Online_Falas(0);
    else Online_Falas(lua_isnoneornil(L, 1) ? ONLINE_FALAS_PADRAO : luaL_checkstring(L, 1));
    return 0;
}

static int L_online_lobby(lua_State *L)
{
    (void)L;
    s_pediu_lobby = 1;
    return 0;
}

static int L_online_sair(lua_State *L)
{
    (void)L;
    Online_Sair(0);
    return 0;
}

/* Os sons de ambiente (ambiente.c, item 49j): ps2.ambiente(som, x0, y0, z0, x1, y1, z1 [, volume [, borda [, reverb]]])
 * a zona em laço (o volume cheio dentro e caindo até zero na borda, em metros; o reverb vale dentro dela);
 * ps2.ambiente_ponto(som, x, y, z [, volume [, alcance]]) o ponto (o volume e o lado pela câmera); os dois devolvem o
 * número (ou nil); ps2.ambiente_apagar(n) e ps2.ambientes_limpar(). O som é o número do ps2.som_id. */
static int L_ambiente(lua_State *L)
{
    float a[3], b[3];
    for (int k = 0; k < 3; k++) {
        a[k] = (float)luaL_checknumber(L, 2 + k);
        b[k] = (float)luaL_checknumber(L, 5 + k);
    }
    int n = Amb_Zona((int)luaL_checkinteger(L, 1), a, b, (int)luaL_optinteger(L, 8, 80), (float)luaL_optnumber(L, 9, AMB_BORDA), luaL_optstring(L, 10, ""));
    if (n < 0) lua_pushnil(L);
    else lua_pushinteger(L, n + 1);
    return 1;
}

static int L_ambiente_ponto(lua_State *L)
{
    float p[3] = { (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4) };
    int n = Amb_Ponto((int)luaL_checkinteger(L, 1), p, (int)luaL_optinteger(L, 5, 80), (float)luaL_optnumber(L, 6, AMB_ALCANCE));
    if (n < 0) lua_pushnil(L);
    else lua_pushinteger(L, n + 1);
    return 1;
}

static int L_ambiente_apagar(lua_State *L)
{
    Amb_Apagar((int)luaL_checkinteger(L, 1) - 1);
    return 0;
}

static int L_ambientes_limpar(lua_State *L)
{
    (void)L;
    Amb_Limpar();
    return 0;
}

/* A fita (fita.c, item 49k): ps2.fita_modo() devolve "gravando", "repetindo" ou nil; ps2.fita_parar() termina a gravação
 * no próximo quadro (o fim de uma fase, por exemplo). */
static int L_fita_modo(lua_State *L)
{
    int m = Fita_Modo();
    if (m == FITA_GRAVANDO) lua_pushstring(L, "gravando");
    else if (m == FITA_REPETINDO) lua_pushstring(L, "repetindo");
    else lua_pushnil(L);
    return 1;
}

static int L_fita_parar(lua_State *L)
{
    (void)L;
    Fita_PedirFim();
    return 0;
}

/* ps2.foto(nome): a tela do quadro em host:<nome>.ppm (para ver o jogo de longe; o nome: letras, números e _, até 24) */
static char s_foto[40];
static int s_foto_pedida;

static int L_foto(lua_State *L)
{
    const char *n = luaL_checkstring(L, 1);
    char limpo[25];
    int k = 0;
    for (; *n && k < 24; n++)
        if ((*n >= 'a' && *n <= 'z') || (*n >= 'A' && *n <= 'Z') || (*n >= '0' && *n <= '9') || *n == '_') limpo[k++] = *n;
    limpo[k] = 0;
    if (!k) return luaL_error(L, "foto: o nome precisa de letras, numeros ou _");
    snprintf(s_foto, sizeof s_foto, "host:%s.ppm", limpo);
    s_foto_pedida = 1;
    return 0;
}

const char *Script_FotoPedida(void)
{
    if (!s_foto_pedida) return 0;
    s_foto_pedida = 0;
    return s_foto;
}

static int L_inventario_limpar(lua_State *L)
{
    (void)L;
    Inv_Limpar();
    return 0;
}

/* F49: ps2.receita(a, qa, b, qb, res, qres) uma combinação (A + B = B + A); ps2.receitas_limpar();
 * ps2.combinar(a, b) -> o item que saiu ou 0 (sem receita ou sem as quantidades: nada muda);
 * ps2.revelar(item, novo, giro, folga, giro_do_item) o segredo da inspeção (em graus) -> o novo ou 0 */
static int L_receita(lua_State *L)
{
    lua_pushboolean(L, Inv_Receita((int)luaL_checkinteger(L, 1), (int)luaL_checkinteger(L, 2), (int)luaL_checkinteger(L, 3), (int)luaL_checkinteger(L, 4),
                                   (int)luaL_checkinteger(L, 5), (int)luaL_checkinteger(L, 6)));
    return 1;
}

static int L_receitas_limpar(lua_State *L)
{
    (void)L;
    Inv_ReceitasLimpar();
    return 0;
}

static int L_combinar(lua_State *L)
{
    lua_pushinteger(L, Inv_Combinar((int)luaL_checkinteger(L, 1), (int)luaL_checkinteger(L, 2)));
    return 1;
}

static int L_revelar(lua_State *L)
{
    lua_pushinteger(L, Inv_Revelar((int)luaL_checkinteger(L, 1), (int)luaL_checkinteger(L, 2), (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4),
                                   (float)luaL_checknumber(L, 5)));
    return 1;
}

/* F50: o cofre (um por vez): ps2.cofre({senha...}, lados); ps2.cofre_girar(1 | -1) -> "clique" | "acerto" | "erro";
 * ps2.cofre_confirmar() -> true (abriu) ou false (volta ao começo); ps2.cofre_valor() o número no mostrador.
 * Os tubos (uma grade por vez, até 8x8): ps2.tubos(l, a, entrada, saida, {casas...}) com as saídas em 4 bits (1 norte,
 * 2 leste, 4 sul, 8 oeste), as casas, a entrada e a saída de 1 a l*a; ps2.tubos_girar(i) (90 graus no sentido do
 * relógio); ps2.tubos_casa(i); ps2.tubos_ligado() (a busca em largura da entrada até a saída). */
static EnigmaDial s_cofre;
static uint8_t s_cofre_senha[8];
static EnigmaTubos s_tubos;

static const char *EventoCofre(int e) { return e == ENIGMA_ACERTO ? "acerto" : e == ENIGMA_ERRO ? "erro" : e == ENIGMA_ABERTO ? "aberto" : "clique"; }

static int L_cofre(lua_State *L)
{
    luaL_checktype(L, 1, LUA_TTABLE);
    int n = (int)lua_rawlen(L, 1), lados = (int)luaL_optinteger(L, 2, 40);
    if (n < 1 || n > 8 || lados < 2 || lados > 255) return luaL_error(L, "ps2.cofre: de 1 a 8 numeros e de 2 a 255 lados");
    for (int i = 0; i < n; i++) {
        lua_rawgeti(L, 1, i + 1);
        int v = (int)luaL_checkinteger(L, -1);
        lua_pop(L, 1);
        if (v < 0 || v >= lados) return luaL_error(L, "ps2.cofre: o numero %d fora de 0..%d", v, lados - 1);
        s_cofre_senha[i] = (uint8_t)v;
    }
    Enigma_DialIniciar(&s_cofre, s_cofre_senha, n, lados);
    return 0;
}

static int L_cofre_girar(lua_State *L)
{
    if (!s_cofre.senha) return luaL_error(L, "ps2.cofre_girar: sem ps2.cofre");
    lua_pushstring(L, EventoCofre(Enigma_DialGirar(&s_cofre, luaL_checkinteger(L, 1) < 0 ? -1 : 1)));
    return 1;
}

static int L_cofre_confirmar(lua_State *L)
{
    if (!s_cofre.senha) return luaL_error(L, "ps2.cofre_confirmar: sem ps2.cofre");
    lua_pushboolean(L, Enigma_DialConfirmar(&s_cofre) == ENIGMA_ABERTO);
    return 1;
}

static int L_cofre_valor(lua_State *L)
{
    lua_pushinteger(L, s_cofre.valor);
    return 1;
}

static int L_tubos(lua_State *L)
{
    int w = (int)luaL_checkinteger(L, 1), h = (int)luaL_checkinteger(L, 2), ent = (int)luaL_checkinteger(L, 3), sai = (int)luaL_checkinteger(L, 4);
    luaL_checktype(L, 5, LUA_TTABLE);
    if (w < 1 || h < 1 || w > 8 || h > 8 || ent < 1 || sai < 1 || ent > w * h || sai > w * h) return luaL_error(L, "ps2.tubos: ate 8x8, entrada e saida de 1 a l*a");
    memset(&s_tubos, 0, sizeof s_tubos);
    s_tubos.w = (uint8_t)w;
    s_tubos.h = (uint8_t)h;
    s_tubos.entrada = (uint8_t)(ent - 1);
    s_tubos.saida = (uint8_t)(sai - 1);
    for (int i = 0; i < w * h; i++) {
        lua_rawgeti(L, 5, i + 1);
        s_tubos.casa[i] = (uint8_t)(luaL_optinteger(L, -1, 0) & 15);
        lua_pop(L, 1);
    }
    return 0;
}

static int TuboArg(lua_State *L)
{
    int i = (int)luaL_checkinteger(L, 1);
    if (i < 1 || i > s_tubos.w * s_tubos.h) luaL_error(L, "ps2.tubos: casa %d fora da grade", i); /* (não volta) */
    return i - 1;
}

static int L_tubos_girar(lua_State *L)
{
    Enigma_TubosGirar(&s_tubos, TuboArg(L));
    return 0;
}

static int L_tubos_casa(lua_State *L)
{
    lua_pushinteger(L, s_tubos.casa[TuboArg(L)]);
    return 1;
}

static int L_tubos_ligado(lua_State *L)
{
    lua_pushboolean(L, s_tubos.w > 0 && Enigma_TubosLigado(&s_tubos));
    return 1;
}

static int L_inventario_salvar(lua_State *L)
{
    lua_pushboolean(L, Inv_Salvar());
    return 1;
}

static int L_inventario_carregar(lua_State *L)
{
    lua_pushboolean(L, Inv_Carregar());
    return 1;
}

/* ps2.profundidade(foco, fim [, jeito]): a profundidade de campo pelo Z (efeitos.c, item 43a): nítido até foco metros,
 * borrado aos poucos até fim; jeito "z" = o Z lido como textura (DT-102, só na tela de 32 bits; devolve o jeito que
 * ficou: "z" ou "camadas"); sem ele, as camadas. ps2.profundidade_desligar(). (No ps2gl não faz nada.) */
static int L_profundidade(lua_State *L)
{
    float f = (float)luaL_checknumber(L, 1), m = (float)luaL_checknumber(L, 2);
    const char *jeito = luaL_optstring(L, 3, "camadas");
#ifndef PS2_DESENHO_PS2GL
    Efeitos_Profundidade(f, m);
    lua_pushstring(L, Efeitos_ProfundidadeModo(strcmp(jeito, "z") == 0 ? 1 : 0) ? "z" : "camadas");
#else
    (void)f;
    (void)m;
    (void)jeito;
    lua_pushstring(L, "camadas");
#endif
    return 1;
}

/* ps2.morph(alvo, peso): o peso (0 = desligado, 1 = inteiro) de um alvo de morph do personagem (DT-102; os "morph
 * targets" do GLB), pelo nome ou pelo número (1 = o primeiro); 2 alvos ficam ativos de cada vez (os de maior peso).
 * Devolve true se o alvo existe. ps2.morphs(): a lista dos nomes. */
static int L_morph(lua_State *L)
{
    int i = lua_type(L, 1) == LUA_TNUMBER ? (int)luaL_checkinteger(L, 1) - 1 : Personagem_MorphIndice(luaL_checkstring(L, 1));
    lua_pushboolean(L, Personagem_Morph(i, (float)luaL_checknumber(L, 2)));
    return 1;
}

/* ps2.morph_pesos({peso1, peso2, ...}) ou ps2.morph_pesos({boca_a = 0.8, piscar = 1}): todos os pesos de uma vez (os
 * que não vierem ficam 0), para o lip-sync a cada quadro (item 52b); devolve quantos alvos o personagem tem */
static int L_morph_pesos(lua_State *L)
{
    luaL_checktype(L, 1, LUA_TTABLE);
    float pesos[PERS_MAX_MORPHS] = { 0 };
    int n = Personagem_Morphs();
    for (int i = 0; i < n; i++) {
        lua_rawgeti(L, 1, i + 1);
        if (lua_isnumber(L, -1)) pesos[i] = (float)lua_tonumber(L, -1);
        lua_pop(L, 1);
        lua_getfield(L, 1, Personagem_MorphNome(i));
        if (lua_isnumber(L, -1)) pesos[i] = (float)lua_tonumber(L, -1);
        lua_pop(L, 1);
    }
    lua_pushinteger(L, Personagem_MorphPesos(pesos, n));
    return 1;
}

/* N22: ps2.piscar(ligar [, segundos]): o piscar sozinho do jogador (os alvos com "piscar" ou "blink" no nome; o intervalo
 * sorteado em volta de segundos, 4 de fábrica); devolve quantos alvos de piscar ele tem. ps2.expressao(alvo, peso
 * [, segundos]): leva o alvo (o nome ou o número) ao peso em segundos (0 = já), por cima do ps2.morph e da fala. */
static int L_piscar(lua_State *L)
{
    lua_pushinteger(L, Rosto_Piscar(lua_toboolean(L, 1), (float)luaL_optnumber(L, 2, 4.0)));
    return 1;
}

static int L_expressao(lua_State *L)
{
    int i = lua_type(L, 1) == LUA_TNUMBER ? (int)luaL_checkinteger(L, 1) - 1 : Personagem_MorphIndice(luaL_checkstring(L, 1));
    lua_pushboolean(L, Rosto_Expressao(i, (float)luaL_checknumber(L, 2), (float)luaL_optnumber(L, 3, 0.0)));
    return 1;
}

static int L_morphs(lua_State *L)
{
    int n = Personagem_Morphs();
    lua_createtable(L, n, 0);
    for (int i = 0; i < n; i++) {
        lua_pushstring(L, Personagem_MorphNome(i));
        lua_rawseti(L, -2, i + 1);
    }
    return 1;
}

static int L_profundidade_desligar(lua_State *L)
{
    (void)L;
#ifndef PS2_DESENHO_PS2GL
    Efeitos_Profundidade(0.0f, 0.0f);
#endif
    return 0;
}

static int L_sala_atual(lua_State *L)
{
    lua_pushstring(L, Sala_Atual());
    return 1;
}

/* HE2 etapa 3 (28/11/2026): ps2.sala_vizinha({ "objeto", ... }) pede os objetos da próxima sala para a leitura em segundo
 * plano, na ordem da tabela (a prioridade: a geometria e a colisão primeiro, a decoração por último). Chamar no fim do
 * entrar_sala (o pedido novo troca o de antes). Devolve quantos entraram na fila; 0 fora do modo sala do disco. */
static int L_sala_vizinha(lua_State *L)
{
    luaL_checktype(L, 1, LUA_TTABLE);
    int n = 0;
#ifdef PS2_PACOTE_SALAS
    static int ks[MODELOS_MAX];
    int t = (int)lua_rawlen(L, 1);
    for (int i = 1; i <= t && n < MODELOS_MAX; i++) {
        lua_rawgeti(L, 1, i);
        const char *nome = lua_tostring(L, -1);
        int k = nome ? Pacote_Achar(1, nome) : -1;
        lua_pop(L, 1);
        if (k >= 0) ks[n++] = k;
    }
    n = Pacote_VizinhaPedir(ks, n);
    /* o pedaço 3: ps2.sala_vizinha(objetos, "sala"): com o buffer inteiro pronto, a troca para essa sala é sem o fade */
    Sala_VizinhaPara(n > 0 ? luaL_optstring(L, 2, "") : "");
#endif
    lua_pushinteger(L, n);
    return 1;
}

/* ps2.marca(n) devolve se a marca n (0..32767) está ligada; ps2.marca(n, valor) liga ou desliga. As marcas do mundo
 * (marcas.c): a porta destrancada, o item pego, o chefe morto. ps2.marcas_salvar() grava no cartão; ps2.marcas_zerar(). */
static int L_marca(lua_State *L)
{
    int n = (int)luaL_checkinteger(L, 1);
    if (!lua_isnoneornil(L, 2)) Marcas_Gravar(n, lua_toboolean(L, 2));
    lua_pushboolean(L, Marcas_Ler(n));
    return 1;
}

static int L_marcas_salvar(lua_State *L)
{
    lua_pushboolean(L, Marcas_Salvar());
    return 1;
}

static int L_marcas_zerar(lua_State *L)
{
    (void)L;
    Marcas_Zerar();
    return 0;
}

/* ps2.salvar(texto [, versao]): grava o jogo (o texto que o script quiser, até 16 KB) no cartão, no save "SAVE.BIN",
 * com a versão do jogo no cabeçalho (savever.c, 08/11; sem versão = 1). true/false */
static char s_save_buf[16384 + 16];
static int L_salvar(lua_State *L)
{
    size_t n = 0;
    const char *s = luaL_checklstring(L, 1, &n);
    int versao = (int)luaL_optinteger(L, 2, 1);
    int t = n <= 16384 ? Save_Montar(s_save_buf, (int)sizeof s_save_buf, versao, s, (int)n) : -1;
    int r = t > 0 ? Cartao_Salvar("SAVE.BIN", s_save_buf, t) : CARTAO_GRANDE;
    lua_pushboolean(L, r == t);
    /* EF3 (21/11): o motivo para o jogador, também na legenda por 3 s */
    const char *msg = r == t ? "" : Cartao_Mensagem(r);
    if (msg[0]) Dialogo_Legenda(msg, 180);
    lua_pushstring(L, msg);
    return 2;
}

/* ps2.carregar() -> o texto que o ps2.salvar gravou e a versão do jogo que gravou (0 = um save de antes da versão), ou nil */
static int L_carregar(lua_State *L)
{
    int n = Cartao_Carregar("SAVE.BIN", s_save_buf, sizeof s_save_buf);
    if (n < 0) {
        /* EF3 (21/11): nil e o motivo; sem save não é erro para mostrar */
        if (n != CARTAO_NAO_EXISTE) Dialogo_Legenda(Cartao_Mensagem(n), 180);
        lua_pushnil(L);
        lua_pushstring(L, Cartao_Mensagem(n));
        return 2;
    }
    int versao = 0, ini = Save_Ler(s_save_buf, n, &versao);
    lua_pushlstring(L, s_save_buf + ini, (size_t)(n - ini));
    lua_pushinteger(L, versao);
    return 2;
}

/* ps2.lugar_bom(x, z [, raio]) -> x, z, mudou: o ponto fora das caixas de colisão da sala (a posição de um save de outra
 * versão que caiu dentro de uma parede ou de um objeto que mudou de lugar; 08/11) */
static int L_lugar_bom(lua_State *L)
{
    float x = (float)luaL_checknumber(L, 1), z = (float)luaL_checknumber(L, 2);
    int mudou = s_m ? Save_LugarBom(s_m->caixas, s_m->n_caixas, (float)luaL_optnumber(L, 3, 0.3), &x, &z) : 0;
    lua_pushnumber(L, x);
    lua_pushnumber(L, z);
    lua_pushboolean(L, mudou);
    return 3;
}

/* ps2.opcoes(): { musica = 0..100, efeitos = 0..100, vibracao = true/false, tela = "tv" / "16:9" / "4:3" } */
static int L_opcoes(lua_State *L)
{
    static const char *const tela[3] = { "tv", "16:9", "4:3" };
    lua_createtable(L, 0, 17);
    lua_pushinteger(L, s_opcoes.musica);
    lua_setfield(L, -2, "musica");
    lua_pushinteger(L, s_opcoes.efeitos);
    lua_setfield(L, -2, "efeitos");
    lua_pushboolean(L, s_opcoes.vibracao);
    lua_setfield(L, -2, "vibracao");
    lua_pushstring(L, tela[s_opcoes.tela_larga % 3]);
    lua_setfield(L, -2, "tela");
    /* 07/11: o brilho (-5 a 5), a dificuldade ("facil", "normal", "dificil") e as legendas */
    static const char *const dific[3] = { "facil", "normal", "dificil" };
    lua_pushinteger(L, s_opcoes.brilho);
    lua_setfield(L, -2, "brilho");
    lua_pushstring(L, dific[s_opcoes.dificuldade % 3]);
    lua_setfield(L, -2, "dificuldade");
    lua_pushboolean(L, s_opcoes.legendas);
    lua_setfield(L, -2, "legendas");
    /* 09/11: o idioma (o número do ps2.idioma), o mono, a velocidade do texto ("lento", "normal", "rapido"), a mira
     * automática (quem mira é o script), a bola que confirma e a pausa com o controle solto */
    static const char *const ritmo[3] = { "lento", "normal", "rapido" };
    lua_pushinteger(L, s_opcoes.idioma);
    lua_setfield(L, -2, "idioma");
    lua_pushboolean(L, s_opcoes.mono);
    lua_setfield(L, -2, "mono");
    lua_pushstring(L, ritmo[s_opcoes.texto % 3]);
    lua_setfield(L, -2, "texto");
    lua_pushboolean(L, s_opcoes.mira_auto);
    lua_setfield(L, -2, "mira_auto");
    lua_pushboolean(L, s_opcoes.botoes);
    lua_setfield(L, -2, "bola_confirma");
    lua_pushboolean(L, s_opcoes.pausa_solto);
    lua_setfield(L, -2, "pausa_solto");
    /* Item 10/15: expor voz, inversao/sensibilidade da camera e modo de video (480i/480p) ao Lua */
    lua_pushinteger(L, s_opcoes.voz);
    lua_setfield(L, -2, "voz");
    lua_pushboolean(L, s_opcoes.cam_inverter);
    lua_setfield(L, -2, "cam_inverter");
    lua_pushinteger(L, s_opcoes.cam_sens);
    lua_setfield(L, -2, "cam_sens");
    lua_pushstring(L, s_opcoes.video ? "480p" : "480i");
    lua_setfield(L, -2, "video");
    return 1;
}

/* ps2.rw_modelo(caminho, x, y, z): um .dff ou .bsp do disco (ou do host:) no mundo; devolve o número dele (1..16) ou
 * nil e o erro. ps2.rw_mover(n, x, y, z) e ps2.rw_apagar(n). */
static int L_rw_modelo(lua_State *L)
{
#ifdef PS2_DESENHO_PS2GL
    lua_pushnil(L);
    lua_pushstring(L, "os modelos RenderWare nao sao desenhados no ps2gl");
    return 2;
#else
    char erro[160];
    int id = Rw_Carregar(luaL_checkstring(L, 1), (float)luaL_optnumber(L, 2, 0), (float)luaL_optnumber(L, 3, 0), (float)luaL_optnumber(L, 4, 0), erro,
                         sizeof erro);
    if (id < 0) {
        lua_pushnil(L);
        lua_pushstring(L, erro);
        return 2;
    }
    lua_pushinteger(L, id + 1);
    return 1;
#endif
}

/* ps2.rw_texturas(caminho): um .txd do disco (ou do host:); devolve quantas texturas subiram e quantas foram ignoradas,
 * ou nil e o erro. Antes dos modelos que usam as texturas. */
static int L_rw_texturas(lua_State *L)
{
#ifdef PS2_DESENHO_PS2GL
    lua_pushnil(L);
    lua_pushstring(L, "as texturas RenderWare nao sobem no ps2gl");
    return 2;
#else
    char erro[160];
    int ign = 0, n = Rw_CarregarTxd(luaL_checkstring(L, 1), &ign, erro, sizeof erro);
    if (n < 0) {
        lua_pushnil(L);
        lua_pushstring(L, erro);
        return 2;
    }
    lua_pushinteger(L, n);
    lua_pushinteger(L, ign);
    return 2;
#endif
}

/* ps2.rw_instancias(n, { x, y, z, yaw, x, y, z, yaw, ... }): o modelo n desenhado em cada lugar (até 64; os mesmos vértices
 * na RAM: o instancing, item 28a); { } volta a um só */
static int L_rw_instancias(lua_State *L)
{
    int id = (int)luaL_checkinteger(L, 1) - 1;
    luaL_checktype(L, 2, LUA_TTABLE);
    int n = (int)lua_rawlen(L, 2);
    static float v[RW_MAX_INST * 4];
    if (n % 4 || n / 4 > RW_MAX_INST) return luaL_error(L, "rw_instancias: ate %d copias (x, y, z, yaw de cada)", RW_MAX_INST);
    for (int k = 0; k < n; k++) {
        lua_rawgeti(L, 2, k + 1);
        v[k] = (float)luaL_checknumber(L, -1);
        lua_pop(L, 1);
    }
    lua_pushboolean(L, Rw_Instancias(id, v, n / 4));
    return 1;
}

/* ps2.rw_sombra(n, ligar): a sombra planar do modelo n no chão (item 28c); ps2.sombra_luz(dx, dy, dz): para onde a luz
 * das sombras vai (dy < 0; o padrão é 0,3, -1, 0,2) */
static int L_rw_sombra(lua_State *L)
{
    lua_pushboolean(L, Rw_Sombra((int)luaL_checkinteger(L, 1) - 1, lua_toboolean(L, 2)));
    return 1;
}

static int L_sombra_luz(lua_State *L)
{
    Mundo_SombraLuz((float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3));
    return 0;
}

/* ps2.sombra_mapa_luz(dx, dy, dz [, raio [, forca_alfa]]): ativa shadow map ortográfico 64x64 zero-malloc */
static int L_sombra_mapa_luz(lua_State *L)
{
    float dir[3] = { (float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3) };
    float raio = (float)luaL_optnumber(L, 4, 3.5);
    int forca = (int)luaL_optinteger(L, 5, SOMBRA_FORCA);
    Sombra_MapaConfigurarGlobal(dir, raio, forca);
    return 0;
}

static int L_sombra_mapa_desligar(lua_State *L)
{
    (void)L;
    Sombra_MapaDesligarGlobal();
    return 0;
}

/* ps2.sombra_mapa_testar_ponto(x, y, z) -> 0.0 (sombra cheia) .. 1.0 (luz) */
static int L_sombra_mapa_testar_ponto(lua_State *L)
{
    float p[3] = { (float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3) };
    lua_pushnumber(L, Sombra_MapaAmostrarPcf(Sombra_MapaGlobal(), p, 0.02f));
    return 1;
}

/* ps2.decal(x, y, z, nx, ny, nz, tamanho [, r, g, b [, giro]]): uma marca colada na superfície (o tiro, o sangue; item
 * 28d); devolve o número dela. Até 64: a mais antiga dá lugar. ps2.decals_limpar() apaga todas (a troca de sala também). */
static int L_decal(lua_State *L)
{
    float v[7];
    for (int k = 0; k < 7; k++) v[k] = (float)luaL_checknumber(L, k + 1);
    float r = (float)luaL_optnumber(L, 8, 1.0), g = (float)luaL_optnumber(L, 9, 1.0), b = (float)luaL_optnumber(L, 10, 1.0);
    float giro = (float)luaL_optnumber(L, 11, 0.0);
    lua_pushinteger(L, Decal_Por(v[0], v[1], v[2], v[3], v[4], v[5], v[6], r, g, b, giro) + 1);
    return 1;
}

static int L_decal_tipo(lua_State *L)
{
    int tipo = (int)luaL_checkinteger(L, 1);
    float v[7];
    for (int k = 0; k < 7; k++) v[k] = (float)luaL_checknumber(L, k + 2);
    float r = (float)luaL_optnumber(L, 9, 1.0), g = (float)luaL_optnumber(L, 10, 1.0), b = (float)luaL_optnumber(L, 11, 1.0);
    float giro = (float)luaL_optnumber(L, 12, 0.0);
    lua_pushinteger(L, Decal_PorTipo(tipo, v[0], v[1], v[2], v[3], v[4], v[5], v[6], r, g, b, giro) + 1);
    return 1;
}

static int L_vchk_pedir(lua_State *L)
{
    int id = (int)luaL_checkinteger(L, 1);
    const char *cam = luaL_checkstring(L, 2);
    u32 tam = (u32)luaL_checkinteger(L, 3);
    int hlod = lua_toboolean(L, 4);
    lua_pushinteger(L, VchkStream_Pedir(id, cam, tam, hlod));
    return 1;
}

static int L_vchk_pvs(lua_State *L)
{
    int ids[VCHK_SLOTS * 4];
    int n = 0;
    if (lua_istable(L, 1)) {
        int len = (int)lua_rawlen(L, 1);
        for (int i = 1; i <= len && n < (int)(sizeof(ids) / sizeof(ids[0])); i++) {
            lua_rawgeti(L, 1, i);
            ids[n++] = (int)lua_tointeger(L, -1);
            lua_pop(L, 1);
        }
    }
    lua_pushinteger(L, VchkStream_AplicarPvs(ids, n));
    return 1;
}

static int L_vchk_estado(lua_State *L)
{
    lua_pushinteger(L, VchkStream_Estado((int)luaL_checkinteger(L, 1)));
    return 1;
}

static int L_vchk_stats(lua_State *L)
{
    VchkStats st;
    VchkStream_Stats(&st);
    lua_pushinteger(L, st.ativos);
    lua_pushinteger(L, st.prontos);
    lua_pushinteger(L, st.lendo);
    lua_pushinteger(L, (lua_Integer)st.evicoes_lru);
    lua_pushinteger(L, (lua_Integer)st.acertos_cache);
    lua_pushinteger(L, (lua_Integer)st.crc_falhas);
    return 6;
}

static int L_reverb_zona_add(lua_State *L)
{
    float x0 = (float)luaL_checknumber(L, 1), y0 = (float)luaL_checknumber(L, 2), z0 = (float)luaL_checknumber(L, 3);
    float x1 = (float)luaL_checknumber(L, 4), y1 = (float)luaL_checknumber(L, 5), z1 = (float)luaL_checknumber(L, 6);
    const char *modo = luaL_checkstring(L, 7);
    int prof = (int)luaL_optinteger(L, 8, 45);
    float borda = (float)luaL_optnumber(L, 9, 2.0);
    lua_pushinteger(L, ReverbZona_Adicionar(x0, y0, z0, x1, y1, z1, modo, prof, borda));
    return 1;
}

static int L_reverb_zona_limpar(lua_State *L)
{
    (void)L;
    ReverbZona_Limpar();
    return 0;
}

static int L_hud_crt(lua_State *L)
{
    if (lua_gettop(L) >= 1) HudCrt_Ativar(lua_toboolean(L, 1));
    lua_pushboolean(L, HudCrt_Ativo());
    return 1;
}

/* ps2.obb_colisao(ax,ay,az, ahx,ahy,ahz, ayaw, bx,by,bz, bhx,bhy,bhz, byaw) -> hit, mtvx, mtvy, mtvz */
static int L_obb_colisao(lua_State *L)
{
    Obb3D a, b;
    Obb_DeYaw(&a, (float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3),
              (float)luaL_checknumber(L, 4), (float)luaL_checknumber(L, 5), (float)luaL_checknumber(L, 6),
              (float)luaL_checknumber(L, 7));
    Obb_DeYaw(&b, (float)luaL_checknumber(L, 8), (float)luaL_checknumber(L, 9), (float)luaL_checknumber(L, 10),
              (float)luaL_checknumber(L, 11), (float)luaL_checknumber(L, 12), (float)luaL_checknumber(L, 13),
              (float)luaL_checknumber(L, 14));
    float mtv[3] = { 0.0f, 0.0f, 0.0f };
    int hit = Obb_Colide(&a, &b, mtv);
    lua_pushboolean(L, hit);
    lua_pushnumber(L, mtv[0]);
    lua_pushnumber(L, mtv[1]);
    lua_pushnumber(L, mtv[2]);
    return 4;
}

/* ps2.mundo_para_tela(x, y, z) -> sx, sy, visivel (estilo GETSPOS, usando view_screen atual 640x448) */
static int L_mundo_para_tela(lua_State *L)
{
    if (!s_m) { lua_pushnumber(L, -1); lua_pushnumber(L, -1); lua_pushboolean(L, 0); return 3; }
    float x = (float)luaL_checknumber(L, 1);
    float y = (float)luaL_checknumber(L, 2);
    float z = (float)luaL_checknumber(L, 3);
    const float *m = (const float *)s_m->view_screen;
    float cx = m[0] * x + m[4] * y + m[8] * z + m[12];
    float cy = m[1] * x + m[5] * y + m[9] * z + m[13];
    float cw = m[3] * x + m[7] * y + m[11] * z + m[15];
    if (cw <= 0.01f) {
        lua_pushnumber(L, -1.0);
        lua_pushnumber(L, -1.0);
        lua_pushboolean(L, 0);
        return 3;
    }
    float sx = (cx / cw) * 2048.0f + 320.0f;
    float sy = (-cy / cw) * 2048.0f + 224.0f;
    int vis = sx >= 0.0f && sx < 640.0f && sy >= 0.0f && sy < 448.0f;
    lua_pushnumber(L, sx);
    lua_pushnumber(L, sy);
    lua_pushboolean(L, vis);
    return 3;
}

/* ps2.vars_salvar(slot, tabela_num) / ps2.vars_ler(slot) -> estilo VARSAVE/VARLOAD (8 slots x 32 floats, zero malloc) */
#define SCRIPT_VARS_SLOTS 8
#define SCRIPT_VARS_MAX   32
static float s_vars_bank[SCRIPT_VARS_SLOTS][SCRIPT_VARS_MAX];
static int   s_vars_len[SCRIPT_VARS_SLOTS];

static int L_vars_salvar(lua_State *L)
{
    int slot = (int)luaL_checkinteger(L, 1);
    if (slot < 1 || slot > SCRIPT_VARS_SLOTS || !lua_istable(L, 2)) { lua_pushboolean(L, 0); return 1; }
    int s = slot - 1;
    int len = (int)lua_rawlen(L, 2);
    if (len > SCRIPT_VARS_MAX) len = SCRIPT_VARS_MAX;
    for (int i = 0; i < len; i++) {
        lua_rawgeti(L, 2, i + 1);
        s_vars_bank[s][i] = (float)lua_tonumber(L, -1);
        lua_pop(L, 1);
    }
    s_vars_len[s] = len;
    lua_pushboolean(L, 1);
    return 1;
}

static int L_vars_ler(lua_State *L)
{
    int slot = (int)luaL_checkinteger(L, 1);
    lua_newtable(L);
    if (slot < 1 || slot > SCRIPT_VARS_SLOTS) return 1;
    int s = slot - 1;
    for (int i = 0; i < s_vars_len[s]; i++) {
        lua_pushnumber(L, s_vars_bank[s][i]);
        lua_rawseti(L, -2, i + 1);
    }
    return 1;
}

/* Persistencia opcional de s_vars_bank no Memory Card ("VARS.BIN"): zero malloc, layout fixo 1068 bytes. */
#define SCRIPT_VARS_MAGIC 0x4B425256u /* "VRBK" */
typedef struct {
    uint32_t magic;
    uint32_t slots;
    uint32_t max_vars;
    uint32_t lens[SCRIPT_VARS_SLOTS];
    float    data[SCRIPT_VARS_SLOTS][SCRIPT_VARS_MAX];
} ScriptVarsFile;
static ScriptVarsFile s_vars_mc_buf;

static int L_vars_mc_salvar(lua_State *L)
{
    memset(&s_vars_mc_buf, 0, sizeof(s_vars_mc_buf));
    s_vars_mc_buf.magic = SCRIPT_VARS_MAGIC;
    s_vars_mc_buf.slots = SCRIPT_VARS_SLOTS;
    s_vars_mc_buf.max_vars = SCRIPT_VARS_MAX;
    for (int s = 0; s < SCRIPT_VARS_SLOTS; s++) {
        int n = s_vars_len[s];
        if (n < 0) n = 0;
        if (n > SCRIPT_VARS_MAX) n = SCRIPT_VARS_MAX;
        s_vars_mc_buf.lens[s] = (uint32_t)n;
        for (int i = 0; i < n; i++) s_vars_mc_buf.data[s][i] = s_vars_bank[s][i];
    }
    int tam = (int)sizeof(s_vars_mc_buf);
    int r = Cartao_Salvar("VARS.BIN", &s_vars_mc_buf, tam);
    lua_pushboolean(L, r == tam);
    lua_pushstring(L, r == tam ? "" : Cartao_Mensagem(r));
    return 2;
}

static int L_vars_mc_ler(lua_State *L)
{
    int tam = (int)sizeof(s_vars_mc_buf);
    int n = Cartao_Carregar("VARS.BIN", &s_vars_mc_buf, tam);
    if (n != tam || s_vars_mc_buf.magic != SCRIPT_VARS_MAGIC ||
        s_vars_mc_buf.slots != SCRIPT_VARS_SLOTS || s_vars_mc_buf.max_vars != SCRIPT_VARS_MAX) {
        lua_pushboolean(L, 0);
        lua_pushstring(L, n < 0 ? Cartao_Mensagem(n) : "VARS.BIN invalido");
        return 2;
    }
    for (int s = 0; s < SCRIPT_VARS_SLOTS; s++) {
        uint32_t len = s_vars_mc_buf.lens[s];
        if (len > SCRIPT_VARS_MAX) len = SCRIPT_VARS_MAX;
        s_vars_len[s] = (int)len;
        for (uint32_t i = 0; i < len; i++) s_vars_bank[s][i] = s_vars_mc_buf.data[s][i];
    }
    lua_pushboolean(L, 1);
    lua_pushstring(L, "");
    return 2;
}

/* ps2.fundo_camada(x, y, w, h, z_m, r, g, b, a, modo, scroll_x, scroll_y, flicker_hz, pulse_amp [, z_teste]) -> id */
static int L_fundo_camada(lua_State *L)
{
    int id = Fundo_CamadaAdd(
        (float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2),
        (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4),
        (float)luaL_optnumber(L, 5, 4.0),
        (int)luaL_optinteger(L, 6, 255), (int)luaL_optinteger(L, 7, 120),
        (int)luaL_optinteger(L, 8, 60),  (int)luaL_optinteger(L, 9, 72),
        (int)luaL_optinteger(L, 10, 1),
        (float)luaL_optnumber(L, 11, 0.0), (float)luaL_optnumber(L, 12, 0.0),
        (float)luaL_optnumber(L, 13, 0.0), (float)luaL_optnumber(L, 14, 0.0),
        (int)luaL_optinteger(L, 15, 1));
    lua_pushinteger(L, id);
    return 1;
}

static int L_fundo_camada_ativa(lua_State *L)
{
    Fundo_CamadaAtiva((int)luaL_checkinteger(L, 1), lua_toboolean(L, 2));
    return 0;
}

static int L_fundo_camadas_limpar(lua_State *L)
{
    (void)L;
    Fundo_CamadaLimpar();
    return 0;
}

/* ps2.field_render([on]) -> bool (480i subpixel 0,5 px por campo) */
static int L_field_render(lua_State *L)
{
    if (!lua_isnoneornil(L, 1)) Ps2Hw_FieldRender(lua_toboolean(L, 1));
    lua_pushboolean(L, Ps2Hw_FieldAtivo());
    return 1;
}

/* ps2.letterbox([linhas_barra]) -> int (recorte GS 0..96 px cima/baixo, economiza fillrate) */
static int L_letterbox(lua_State *L)
{
    if (!lua_isnoneornil(L, 1)) Ps2Hw_Letterbox((int)luaL_checkinteger(L, 1));
    lua_pushinteger(L, Ps2Hw_LetterboxAtual());
    return 1;
}

/* ps2.spr_stats() -> usado, pico, capacidade (Scratchpad RAM 16 KB) */
static int L_spr_stats(lua_State *L)
{
    uint32_t u = 0u, p = 0u, c = 0u;
    Ps2Spr_Stats(&u, &p, &c);
    lua_pushinteger(L, (lua_Integer)u);
    lua_pushinteger(L, (lua_Integer)p);
    lua_pushinteger(L, (lua_Integer)c);
    return 3;
}

/* ps2.z_orcamento([zsm]) -> bytes, economia_vs_32, ok_fundo (0=PSMZ32, 1=PSMZ24, 2=PSMZ16) */
static int L_z_orcamento(lua_State *L)
{
    int zsm = (int)luaL_optinteger(L, 1, PS2_ZSM_32);
    uint32_t b32 = Ps2Hw_ZBudgetBytes(640, 448, PS2_ZSM_32);
    uint32_t bz = Ps2Hw_ZBudgetBytes(640, 448, zsm);
    lua_pushinteger(L, (lua_Integer)bz);
    lua_pushinteger(L, (lua_Integer)(b32 >= bz ? b32 - bz : 0u));
    lua_pushboolean(L, Ps2Hw_ZCompativelFundo(zsm));
    return 3;
}

/* ps2.cull_esferas(cx, cy, cz, max_dist, { {x,y,z,r}, ... }) -> tabela indices 1-based visiveis (VU0 SIMD) */
static int L_cull_esferas(lua_State *L)
{
    float cam[3] = { (float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3) };
    float max_d = (float)luaL_checknumber(L, 4);
    luaL_checktype(L, 5, LUA_TTABLE);
    int n = (int)lua_rawlen(L, 5);
    if (n > 256) n = 256;
    Ps2Spr_Reset();
    float (*esf)[4] = (float (*)[4])Ps2Spr_Alloc((uint32_t)n * 16u, 16u);
    int *idx = (int *)Ps2Spr_Alloc((uint32_t)n * 4u, 16u);
    lua_newtable(L);
    if (n <= 0 || !esf || !idx) return 1;
    for (int i = 0; i < n; i++) {
        lua_rawgeti(L, 5, i + 1);
        if (lua_istable(L, -1)) {
            for (int k = 0; k < 4; k++) {
                lua_rawgeti(L, -1, k + 1);
                esf[i][k] = (float)lua_tonumber(L, -1);
                lua_pop(L, 1);
            }
        } else {
            esf[i][0] = esf[i][1] = esf[i][2] = esf[i][3] = 0.0f;
        }
        lua_pop(L, 1);
    }
    int vis = Ps2Hw_CullEsferasLote(cam, max_d, esf, n, idx, n);
    for (int i = 0; i < vis; i++) {
        lua_pushinteger(L, idx[i] + 1);
        lua_rawseti(L, -2, i + 1);
    }
    return 1;
}

/* ps2.pausa(ligar): o Start pausa o jogo (ligado por padrão com o menu); ps2.pausa_item(n): o modelo que gira na tela
 * da pausa (nil = nenhum); ps2.pausado(): se está pausado (item 28e) */
static int L_pausa(lua_State *L)
{
    Pausa_Ligar(lua_toboolean(L, 1));
    return 0;
}

static int L_pausa_item(lua_State *L)
{
    Pausa_Item(lua_isnoneornil(L, 1) ? -1 : (int)luaL_checkinteger(L, 1) - 1);
    return 0;
}

static int L_pausado(lua_State *L)
{
    lua_pushboolean(L, Pausa_Estado() != PAUSA_FORA);
    return 1;
}

/* item 52d: ps2.camera_suave(amortecimento, adiante): a câmera que segue corre atrás do jogador (0 a 0,95: quanto fica
 * por quadro) e vai à frente pela velocidade (segundos, até 1,5); sem nada (ou 0, 0), a câmera de antes, exata.
 * ps2.camera_parede(ligar): o braço da câmera encosta nas paredes e caixas em vez de atravessar. ps2.tremor(quanto):
 * soma trauma (0 a 1; cai 1 por segundo; o tremor é o trauma ao quadrado) e devolve o trauma de agora.
 * ps2.modo_foto(ligar): o Triângulo na pausa abre o modo foto (ligado por padrão). */
static int L_camera_suave(lua_State *L)
{
    Camera_Suave((float)luaL_optnumber(L, 1, 0.0), (float)luaL_optnumber(L, 2, 0.0));
    return 0;
}

static int L_camera_parede(lua_State *L)
{
    Camera_Parede(lua_isnoneornil(L, 1) ? 1 : lua_toboolean(L, 1));
    return 0;
}

static int L_tremor(lua_State *L)
{
    if (!lua_isnoneornil(L, 1)) Camera_Tremor((float)luaL_checknumber(L, 1));
    lua_pushnumber(L, Camera_Trauma());
    return 1;
}

/* Lock-On, Tremor Direcional, Curva Analógico & Game Feel:
 * ps2.camera_lock(x, y, z [, altura]) / ps2.camera_lock_off()
 * ps2.tremor_dir(dx, dy, dz, forca)
 * ps2.curva_analogico(eixo [, zona_morta [, expoente [, sens]]]) -> valor
 * ps2.hitstop(quadros) / ps2.em_hitstop()
 * ps2.buffer_marcar(acao [, quadros]) / ps2.buffer_consumir(acao)
 * ps2.coyote_atualizar(no_chao [, quadros]) / ps2.coyote_pular(no_chao) */
static int L_camera_lock(lua_State *L)
{
    float alvo[3] = { (float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3) };
    Camera_LockOn(alvo, (float)luaL_optnumber(L, 4, 1.2));
    return 0;
}

static int L_camera_lock_off(lua_State *L)
{
    (void)L;
    Camera_LockOff();
    return 0;
}

static int L_tremor_dir(lua_State *L)
{
    Camera_TremorDirecional((float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2),
                            (float)luaL_checknumber(L, 3), (float)luaL_optnumber(L, 4, 0.8));
    return 0;
}

static int L_curva_analogico(lua_State *L)
{
    float v = Camera_CurvaAnalogico((float)luaL_checknumber(L, 1), (float)luaL_optnumber(L, 2, 0.15),
                                    (float)luaL_optnumber(L, 3, 2.0), (float)luaL_optnumber(L, 4, 1.0));
    lua_pushnumber(L, v);
    return 1;
}

static int L_hitstop(lua_State *L)
{
    GameFeel_Hitstop((int)luaL_checkinteger(L, 1));
    return 0;
}

static int L_em_hitstop(lua_State *L)
{
    (void)L;
    lua_pushboolean(L, GameFeel_EmHitstop());
    return 1;
}

static int L_buffer_marcar(lua_State *L)
{
    GameFeel_BufferMarcar((int)luaL_checkinteger(L, 1), (int)luaL_optinteger(L, 2, 8));
    return 0;
}

static int L_buffer_consumir(lua_State *L)
{
    lua_pushboolean(L, GameFeel_BufferConsumir((int)luaL_checkinteger(L, 1)));
    return 1;
}

static int L_coyote_atualizar(lua_State *L)
{
    GameFeel_CoyoteAtualizar(lua_toboolean(L, 1), (int)luaL_optinteger(L, 2, 6));
    return 0;
}

static int L_coyote_pular(lua_State *L)
{
    int pode = GameFeel_PodePular(lua_toboolean(L, 1));
    if (pode) GameFeel_CoyoteConsumir();
    lua_pushboolean(L, pode);
    return 1;
}

static int L_modo_foto(lua_State *L)
{
    Pausa_FotoLigar(lua_isnoneornil(L, 1) ? 1 : lua_toboolean(L, 1));
    return 0;
}

static int L_decals_limpar(lua_State *L)
{
    (void)L;
    Decal_Limpar();
    return 0;
}

static int L_rw_mover(lua_State *L)
{
    Rw_Mover((int)luaL_checkinteger(L, 1) - 1, (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4));
    return 0;
}

static int L_rw_apagar(lua_State *L)
{
    Rw_Apagar((int)luaL_checkinteger(L, 1) - 1);
    return 0;
}

static int L_rw_uv_anim(lua_State *L)
{
    int ok = Rw_UvAnim((int)luaL_checkinteger(L, 1) - 1, (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3));
    lua_pushboolean(L, ok);
    return 1;
}

static int L_rw_matfx(lua_State *L)
{
    float brilho = (float)luaL_optnumber(L, 2, 0.5);
    float r = (float)luaL_optnumber(L, 3, 1.0);
    float g = (float)luaL_optnumber(L, 4, 1.0);
    float b = (float)luaL_optnumber(L, 5, 1.0);
    lua_pushboolean(L, Rw_MatFx((int)luaL_checkinteger(L, 1) - 1, brilho, r, g, b));
    return 1;
}

static int L_ceu_ciclo(lua_State *L)
{
    float ini = (float)luaL_optnumber(L, 1, 6.0);
    float dur = (float)luaL_optnumber(L, 2, 180.0);
    CeuVivo_Ciclo(ini, dur);
    return 0;
}

static int L_ceu_hora(lua_State *L)
{
    if (lua_gettop(L) >= 1 && !lua_isnil(L, 1)) CeuVivo_DefinirHora((float)luaL_checknumber(L, 1));
    lua_pushnumber(L, (double)CeuVivo_Hora());
    return 1;
}

static int L_ceu_luz(lua_State *L)
{
    float sol[3], cor[3], amb[3];
    CeuVivo_PassoCiclo(0.0f, sol, cor, amb);
    lua_pushnumber(L, (double)sol[0]);
    lua_pushnumber(L, (double)sol[1]);
    lua_pushnumber(L, (double)sol[2]);
    lua_pushnumber(L, (double)cor[0]);
    lua_pushnumber(L, (double)cor[1]);
    lua_pushnumber(L, (double)cor[2]);
    return 6;
}

static int L_particulas_flip(lua_State *L)
{
    Particulas_Flipbook((int)luaL_checkinteger(L, 1), (int)luaL_checkinteger(L, 2), (int)luaL_checkinteger(L, 3),
                        (int)luaL_optinteger(L, 4, 0), (int)luaL_optinteger(L, 5, 8));
    return 0;
}

static int L_tentaculo(lua_State *L)
{
    int id = Tent2_Adicionar((float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3),
                             (float)luaL_optnumber(L, 4, 4.0), (int)luaL_optinteger(L, 5, 10), (int)luaL_optinteger(L, 6, 0));
    if (id < 0) { lua_pushnil(L); return 1; }
    lua_pushinteger(L, id + 1);
    return 1;
}

static int L_tentaculo_alvo(lua_State *L)
{
    lua_pushboolean(L, Tent2_Alvo((int)luaL_checkinteger(L, 1) - 1,
                                  (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4)));
    return 1;
}

static int L_tentaculo_limpar(lua_State *L) { (void)L; Tent2_Limpar(); return 0; }

static int L_enigma_textura(lua_State *L)
{
    Enigma2_Textura((int)luaL_optinteger(L, 1, -1));
    return 0;
}

static int L_enigma_abrir(lua_State *L)
{
    int ok = Enigma2_Abrir((int)luaL_checkinteger(L, 1), luaL_checkstring(L, 2),
                           luaL_optstring(L, 3, ""), luaL_optstring(L, 4, ""), (int)luaL_optinteger(L, 5, -1));
    lua_pushboolean(L, ok);
    return 1;
}

static int L_enigma_ativo(lua_State *L) { lua_pushboolean(L, Enigma2_Ativo()); return 1; }
static int L_enigma_resolvido(lua_State *L) { lua_pushboolean(L, Enigma2_Resolvido()); return 1; }

static int L_arma_registrar(lua_State *L)
{
    int id = Ars2_Registrar(luaL_checkstring(L, 1), (int)luaL_optinteger(L, 2, 0), (int)luaL_optinteger(L, 3, 25),
                            (float)luaL_optnumber(L, 4, 2.0), (float)luaL_optnumber(L, 5, 0.4), (int)luaL_optinteger(L, 6, -1));
    if (id < 0) { lua_pushnil(L); return 1; }
    lua_pushinteger(L, id + 1);
    return 1;
}

static int L_arma_equipar(lua_State *L)
{
    lua_pushboolean(L, Ars2_Equipar((int)luaL_checkinteger(L, 1) - 1));
    return 1;
}

static int L_bloquear(lua_State *L) { Comb2_Bloquear(lua_toboolean(L, 1)); return 0; }

static int L_esquivar(lua_State *L)
{
    lua_pushboolean(L, Comb2_Esquivar((float)luaL_optnumber(L, 1, 0.0), (float)luaL_optnumber(L, 2, 1.0)));
    return 1;
}

static int L_lockon(lua_State *L) { Comb2_LockOn((int)luaL_optinteger(L, 1, -1)); return 0; }

static int L_projetil(lua_State *L)
{
    int ok = Comb2_Projetil((float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3),
                            (float)luaL_checknumber(L, 4), (float)luaL_checknumber(L, 5), (float)luaL_checknumber(L, 6),
                            (int)luaL_optinteger(L, 7, 15), lua_isnoneornil(L, 8) ? 1 : lua_toboolean(L, 8));
    lua_pushboolean(L, ok);
    return 1;
}

static int L_chefe_hud(lua_State *L)
{
    const char *n = lua_isnil(L, 1) ? NULL : lua_tostring(L, 1);
    Comb2_ChefeHud(n, (int)luaL_optinteger(L, 2, 0), (int)luaL_optinteger(L, 3, 100), (int)luaL_optinteger(L, 4, 1));
    return 0;
}

static int L_abrir_inventario(lua_State *L) { Inv2_Abrir(lua_toboolean(L, 1)); return 0; }

static int L_ouro(lua_State *L)
{
    if (lua_gettop(L) >= 1 && !lua_isnil(L, 1)) Rpg2_Ouro((int)luaL_checkinteger(L, 1));
    lua_pushinteger(L, Rpg2_LerOuro());
    return 1;
}

static int L_xp(lua_State *L)
{
    lua_pushboolean(L, Rpg2_Xp((int)luaL_optinteger(L, 1, 0)));
    lua_pushinteger(L, Rpg2_Nivel());
    return 2;
}

static int L_loja_limpar(lua_State *L) { (void)L; Loja2_Limpar(); return 0; }

static int L_loja_item(lua_State *L)
{
    lua_pushboolean(L, Loja2_Item(luaL_checkstring(L, 1), (int)luaL_optinteger(L, 2, 0), (int)luaL_optinteger(L, 3, 10)) >= 0);
    return 1;
}

static int L_abrir_loja(lua_State *L) { Loja2_Abrir(lua_toboolean(L, 1)); return 0; }

static int L_batalha_turno(lua_State *L)
{
    if (lua_gettop(L) >= 1 && !lua_isnil(L, 1))
        Batalha2_Iniciar(luaL_checkstring(L, 1), (int)luaL_optinteger(L, 2, 80), (int)luaL_optinteger(L, 3, 12));
    lua_pushboolean(L, Batalha2_Ativa());
    lua_pushboolean(L, Batalha2_Venceu());
    return 2;
}

static int L_fisica_mundo_limpar(lua_State *L) { (void)L; Fis2_Limpar(); return 0; }

static int L_caixa_empurravel(lua_State *L)
{
    int id = Fis2_AddCaixa((float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3),
                           (float)luaL_optnumber(L, 4, 0.5), (float)luaL_optnumber(L, 5, 0.0), (float)luaL_optnumber(L, 6, 0.0),
                           (int)luaL_optinteger(L, 7, 1));
    lua_pushinteger(L, id + 1);
    return 1;
}

static int L_plataforma_movel(lua_State *L)
{
    int id = Fis2_AddPlataforma((float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3),
                                (float)luaL_checknumber(L, 4), (float)luaL_checknumber(L, 5), (float)luaL_checknumber(L, 6),
                                (float)luaL_optnumber(L, 7, 1.0), (float)luaL_optnumber(L, 8, 2.0));
    lua_pushinteger(L, id + 1);
    return 1;
}

static int L_escada(lua_State *L)
{
    int id = Fis2_AddEscada((float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2),
                            (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4), (float)luaL_optnumber(L, 5, 0.8));
    lua_pushinteger(L, id + 1);
    return 1;
}

static int L_agua_nado(lua_State *L)
{
    int id = Fis2_AddAgua((float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2),
                          (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4),
                          (float)luaL_checknumber(L, 5), (float)luaL_checknumber(L, 6));
    lua_pushinteger(L, id + 1);
    return 1;
}

static int L_placa_ativa(lua_State *L) { lua_pushboolean(L, Fis2_SinalPlaca((int)luaL_optinteger(L, 1, 1))); return 1; }
static int L_oxigenio(lua_State *L) { lua_pushnumber(L, (double)Fis2_Oxigenio()); lua_pushboolean(L, Fis2_NaAgua()); return 2; }

static int L_hud_layout(lua_State *L)
{
    HudPs2Layout cfg = HudPs2_ObterLayout();
    cfg.vida_x = (int)luaL_optinteger(L, 1, cfg.vida_x);
    cfg.vida_y = (int)luaL_optinteger(L, 2, cfg.vida_y);
    cfg.estilo = (int)luaL_optinteger(L, 3, cfg.estilo);
    cfg.mostrar_minimap = lua_isnoneornil(L, 4) ? cfg.mostrar_minimap : lua_toboolean(L, 4);
    cfg.minimap_x = (int)luaL_optinteger(L, 5, cfg.minimap_x);
    cfg.minimap_y = (int)luaL_optinteger(L, 6, cfg.minimap_y);
    cfg.minimap_tam = (int)luaL_optinteger(L, 7, cfg.minimap_tam);
    cfg.mostrar_rpg = lua_isnoneornil(L, 8) ? cfg.mostrar_rpg : lua_toboolean(L, 8);
    cfg.mostrar_o2 = lua_isnoneornil(L, 9) ? cfg.mostrar_o2 : lua_toboolean(L, 9);
    cfg.mostrar_relogio = lua_isnoneornil(L, 10) ? cfg.mostrar_relogio : lua_toboolean(L, 10);
    HudPs2_Configurar(&cfg);
    return 0;
}

static int L_minimapa(lua_State *L)
{
    HudPs2Layout cfg = HudPs2_ObterLayout();
    cfg.mostrar_minimap = lua_toboolean(L, 1);
    if (lua_gettop(L) >= 3) {
        cfg.minimap_x = (int)luaL_optinteger(L, 2, cfg.minimap_x);
        cfg.minimap_y = (int)luaL_optinteger(L, 3, cfg.minimap_y);
        cfg.minimap_tam = (int)luaL_optinteger(L, 4, cfg.minimap_tam);
    }
    HudPs2_Configurar(&cfg);
    return 0;
}

/* ps2.mira(): a distância em metros do que está no centro da tela no último quadro (nil = o fundo, ainda nada ou o ps2gl
 * e o zbuffer de 16 bits); enquanto o jogo chama, a engine lê o zbuffer ao fim de cada quadro */
static int L_mira(lua_State *L)
{
#if defined(PS2_DESENHO_PS2GL) || defined(PS2_TELA16)
    lua_pushnil(L);
#else
    float d = s_m ? Mundo_Mira(s_m) : -1.0f;
    if (d < 0.0f) lua_pushnil(L);
    else lua_pushnumber(L, (lua_Number)d);
#endif
    return 1;
}

/* ps2.inspetor_vram(liga): a grade da VRAM na tela (falso no ps2gl, onde a VRAM é da biblioteca) */
static int L_inspetor_vram(lua_State *L)
{
#ifdef PS2_DESENHO_PS2GL
    (void)L;
    lua_pushboolean(L, 0);
#else
    Inspetor_Ligar(lua_toboolean(L, 1));
    lua_pushboolean(L, 1);
#endif
    return 1;
}

/* ps2.reflexo(objeto, forca): o reflexo do objeto da IA (1 = o 1º), de 0 (sem) a 128; devolve se o objeto existe */
/* F54: ps2.luz_mapa(liga) -> os objetos com o lightmap na última montagem */
static int L_luz_mapa(lua_State *L)
{
    lua_pushinteger(L, Mundo_LuzMapa(lua_toboolean(L, 1)));
    return 1;
}

/* F62: ps2.fantasma("gravar" | "tocar" | "parar" | "desenhos") -> as chaves da fita (ou os quadros desenhados) */
static int L_fantasma(lua_State *L)
{
    const char *s = luaL_checkstring(L, 1);
    int modo = !strcmp(s, "gravar") ? 1 : (!strcmp(s, "tocar") ? 2 : (!strcmp(s, "parar") ? 0 : (!strcmp(s, "desenhos") ? 3 : -1)));
    if (modo < 0) return luaL_error(L, "ps2.fantasma: gravar, tocar, parar ou desenhos");
    lua_pushinteger(L, Mundo_Fantasma(modo));
    return 1;
}

/* F63: ps2.fantasma_tv(x, y, z) põe uma câmera de TV do replay; ps2.fantasma_tv() tira todas -> quantas há */
static int L_fantasma_tv(lua_State *L)
{
    if (lua_isnoneornil(L, 1)) {
        lua_pushinteger(L, Mundo_FantasmaTv(0));
        return 1;
    }
    const float p[3] = { (float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3) };
    lua_pushinteger(L, Mundo_FantasmaTv(p));
    return 1;
}

/* F39: ps2.cascas(objeto, n, alt, vento) -> true se o objeto existe (n = 0 tira as cascas) */
static int L_cascas(lua_State *L)
{
    lua_pushboolean(L, Mundo_Cascas((int)luaL_checkinteger(L, 1) - 1, (int)luaL_checkinteger(L, 2), (float)luaL_optnumber(L, 3, 0.1),
                                    (float)luaL_optnumber(L, 4, 0.0)));
    return 1;
}

/* F51: ps2.tela_dividida(ligar, x, y, z, alvo_x, alvo_y, alvo_z) -> true se ligou (só no desenho pela VU1);
 * ps2.tela_dividida() -> as vistas desenhadas no último quadro */
static int L_tela_dividida(lua_State *L)
{
    float pos[3], alvo[3];
    if (lua_isnoneornil(L, 1)) { /* sem argumento: as vistas desenhadas no último quadro */
        lua_pushinteger(L, Mundo_TelaDividida(-1, 0, 0));
        return 1;
    }
    for (int e = 0; e < 3; e++) {
        pos[e] = (float)luaL_optnumber(L, 2 + e, 0.0);
        alvo[e] = (float)luaL_optnumber(L, 5 + e, 0.0);
    }
    lua_pushboolean(L, Mundo_TelaDividida(lua_toboolean(L, 1), lua_gettop(L) >= 7 ? pos : 0, lua_gettop(L) >= 7 ? alvo : 0));
    return 1;
}

static int L_reflexo(lua_State *L)
{
    int ok = Mundo_Reflexo((int)luaL_checkinteger(L, 1) - 1, (int)luaL_checkinteger(L, 2));
    lua_pushboolean(L, ok);
    return 1;
}

static int L_neblina(lua_State *L)
{
    float c = (float)luaL_checknumber(L, 1), f = (float)luaL_checknumber(L, 2);
    int r = (int)(luaL_optnumber(L, 3, 0.6) * 255.0), g = (int)(luaL_optnumber(L, 4, 0.65) * 255.0), b = (int)(luaL_optnumber(L, 5, 0.7) * 255.0);
#ifndef PS2_DESENHO_PS2GL
    Efeitos_Neblina(c, f, r, g, b);
#else
    (void)c;
    (void)f;
    (void)r;
    (void)g;
    (void)b;
#endif
    return 0;
}

static int L_neblina_desligar(lua_State *L)
{
    (void)L;
#ifndef PS2_DESENHO_PS2GL
    Efeitos_Neblina(0.0f, 0.0f, 0, 0, 0);
#endif
    return 0;
}

/* ps2.nevoa(camadas [, r, g, b, alfa, vento_u, vento_v]) (N25, 28/11/2026): a névoa que anda por cima da tela (até 3
 * camadas; 0 desliga). A cor de 0 a 255 (cinza 170 sem dizer), o alfa de 0 a 128 (48) e o vento em texels por segundo
 * (6 e 1,5). */
static int L_nevoa(lua_State *L)
{
#ifndef PS2_DESENHO_PS2GL
    Efeitos_Nevoa((int)luaL_checkinteger(L, 1), (int)luaL_optinteger(L, 2, 170), (int)luaL_optinteger(L, 3, 170), (int)luaL_optinteger(L, 4, 175),
                  (int)luaL_optinteger(L, 5, 48), (float)luaL_optnumber(L, 6, 6.0), (float)luaL_optnumber(L, 7, 1.5));
#else
    (void)L;
#endif
    return 0;
}

/* lanterna(ligar [, alcance, angulo, r, g, b, funil]): a lanterna do jogador (07/11; lanterna.c). O alcance em metros
 * (5), o ângulo do cone em graus (25), a cor de 0 a 1 (amarelada) e o funil (true: o facho no ar; false: só a mancha) */
static int L_lanterna(lua_State *L)
{
    int ligar = lua_toboolean(L, 1);
    if (lua_gettop(L) >= 2)
        Lanterna_Config((float)luaL_optnumber(L, 2, 5.0), (float)luaL_optnumber(L, 3, 25.0), (float)luaL_optnumber(L, 4, 1.0),
                        (float)luaL_optnumber(L, 5, 0.93), (float)luaL_optnumber(L, 6, 0.78), lua_isnoneornil(L, 7) ? 1 : lua_toboolean(L, 7));
    Lanterna_Ligar(ligar);
    return 0;
}

/* clima(tipo [, intensidade, vento_x, vento_z]): "chuva", "neve" ou "nada" (07/11; clima.c); intensidade de 0 a 1 (0,7) */
static int L_clima(lua_State *L)
{
    const char *t = luaL_checkstring(L, 1);
    int tipo = t[0] == 'c' ? CLIMA_CHUVA : (t[0] == 'n' && t[1] == 'e' ? CLIMA_NEVE : CLIMA_NADA);
    Clima_Tipo(tipo, (float)luaL_optnumber(L, 2, 0.7), (float)luaL_optnumber(L, 3, 0.0), (float)luaL_optnumber(L, 4, 0.0));
    return 0;
}

/* relampago([atraso, som, volume]): um relâmpago agora e o trovão (o número do som, ps2.som_id) depois do atraso (1,5 s) */
static int L_relampago(lua_State *L)
{
    Clima_Relampago((float)luaL_optnumber(L, 1, 1.5), (int)luaL_optinteger(L, 2, -1), (int)luaL_optinteger(L, 3, 100));
    return 0;
}

/* relampagos(min, max [, som, volume]): um relâmpago sozinho a cada min..max segundos (0 desliga) */
static int L_relampagos(lua_State *L)
{
    Clima_RelampagoAuto((float)luaL_checknumber(L, 1), (float)luaL_optnumber(L, 2, luaL_checknumber(L, 1)), (int)luaL_optinteger(L, 3, -1),
                        (int)luaL_optinteger(L, 4, 100));
    return 0;
}

/* poca(x, y, z, raio) -> o número ou nil (cheio): a poça escura onde a chuva respinga */
static int L_poca(lua_State *L)
{
    int i = Clima_Poca((float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4));
    if (i < 0) lua_pushnil(L);
    else lua_pushinteger(L, i);
    return 1;
}

static int L_pocas_limpar(lua_State *L)
{
    (void)L;
    Clima_PocasLimpar();
    return 0;
}

/* os efeitos de tela (07/11; telafx.c): grao(forca), vinheta(forca), brilho(-1..1), corte(quadros), clarao(r, g, b, alfa, quadros) */
static int L_grao(lua_State *L)
{
    TelaFx_Grao((float)luaL_checknumber(L, 1));
    return 0;
}

static int L_vinheta(lua_State *L)
{
    TelaFx_Vinheta((float)luaL_checknumber(L, 1));
    TelaFx_VinhetaRaio((float)luaL_optnumber(L, 2, 0.55)); /* DT-485: ps2.vinheta(forca[, raio]) */
    return 0;
}

static int L_brilho(lua_State *L)
{
    if (!lua_isnoneornil(L, 1)) TelaFx_Brilho((float)luaL_checknumber(L, 1));
    lua_pushnumber(L, TelaFx_BrilhoAtual());
    return 1;
}

/* eco(forca): o rastro do quadro anterior misturado ao atual (G2), 0 desliga, até 0,5; sem argumento devolve a força */
static int L_eco(lua_State *L)
{
    if (!lua_isnoneornil(L, 1)) TelaFx_Eco((float)luaL_checknumber(L, 1));
    lua_pushnumber(L, TelaFx_EcoAtual());
    return 1;
}

/* gradacao(nome) ou gradacao(gr, gg, gb, sr, sg, sb): a gradação de cor (I3; os presets "hospital", "frio", "sepia";
 * "nenhuma" desliga; à mão, o ganho de cada canal em 128 avos e a soma). Devolve true se o nome existe. */
static int L_gradacao(lua_State *L)
{
    if (lua_isnumber(L, 1)) {
        TelaFx_GradacaoValores((int)luaL_checkinteger(L, 1), (int)luaL_checkinteger(L, 2), (int)luaL_checkinteger(L, 3),
                               (int)luaL_optinteger(L, 4, 0), (int)luaL_optinteger(L, 5, 0), (int)luaL_optinteger(L, 6, 0));
        lua_pushboolean(L, 1);
        return 1;
    }
    lua_pushboolean(L, TelaFx_Gradacao(luaL_optstring(L, 1, "")));
    return 1;
}

/* HDR falso + Tone Mapping + LUT 1D / CLUT CSM1:
 * ps2.hdr_tonemap("nenhum" | "reinhard" | "aces" [, exposicao [, contraste]])
 * ps2.hdr_adaptar(luminancia_cena [, velocidade])
 * ps2.hdr_lut_preset("cinema_quente" | "cinema_frio" | "noir" | "cyber" | ...) -> bool
 * ps2.hdr_estado() -> exposicao, contraste, modo */
static int L_hdr_tonemap(lua_State *L)
{
    const char *m = luaL_optstring(L, 1, "nenhum");
    int modo = TELAFX_TM_NENHUM;
    if (strcmp(m, "reinhard") == 0) modo = TELAFX_TM_REINHARD;
    else if (strcmp(m, "aces") == 0) modo = TELAFX_TM_ACES;
    TelaFx_HdrConfig(modo, (float)luaL_optnumber(L, 2, 1.0), (float)luaL_optnumber(L, 3, 1.0));
    return 0;
}

static int L_hdr_adaptar(lua_State *L)
{
    TelaFx_HdrAdaptar((float)luaL_checknumber(L, 1), (float)luaL_optnumber(L, 2, 0.08));
    return 0;
}

static int L_hdr_lut_preset(lua_State *L)
{
    lua_pushboolean(L, TelaFx_HdrPreset(luaL_optstring(L, 1, "nenhuma")));
    return 1;
}

static int L_hdr_estado(lua_State *L)
{
    int modo = 0;
    float exp = 1.0f, ctr = 1.0f;
    TelaFx_HdrEstado(&modo, &exp, &ctr);
    lua_pushnumber(L, exp);
    lua_pushnumber(L, ctr);
    lua_pushstring(L, modo == TELAFX_TM_ACES ? "aces" : (modo == TELAFX_TM_REINHARD ? "reinhard" : "nenhum"));
    return 3;
}

static int L_corte(lua_State *L)
{
    TelaFx_Corte((int)luaL_optinteger(L, 1, 12));
    return 0;
}

static int L_clarao(lua_State *L)
{
    TelaFx_Clarao((int)(luaL_checknumber(L, 1) * 255.0), (int)(luaL_checknumber(L, 2) * 255.0), (int)(luaL_checknumber(L, 3) * 255.0),
                  (int)(luaL_optnumber(L, 4, 0.6) * 128.0), (int)luaL_optinteger(L, 5, 12));
    return 0;
}

/* trocar_botao(de, para): o botão físico "de" passa a valer o "para" e o contrário (os nomes do ps2.botao); botoes_padrao()
 * volta tudo (07/11, a troca de botões do PS1) */
static u32 BitDoBotao(const char *n)
{
    for (unsigned k = 0; k < sizeof BOTOES / sizeof BOTOES[0]; k++)
        if (strcmp(BOTOES[k].nome, n) == 0) return BOTOES[k].bit;
    return 0;
}

static int L_trocar_botao(lua_State *L)
{
    lua_pushboolean(L, Controle_Trocar(BitDoBotao(luaL_checkstring(L, 1)), BitDoBotao(luaL_checkstring(L, 2))));
    return 1;
}

static int L_botoes_padrao(lua_State *L)
{
    (void)L;
    Controle_TrocaPadrao();
    return 0;
}

/* ------------------------------------------------------------------ 07/11: o diário, o idioma, os sustos e o caderno */

/* a sala pelo nome (o mesmo número que o main.c usa ao entrar) */
static int SalaNumero(const char *nome) { return (int)(Idioma_Hash(nome) & 0x7FFFFFFFu); }

/* diario(tipo, valor): anota no diário de testes ("lento", "morte", "save", "erro") */
static int L_diario(lua_State *L)
{
    const char *t = luaL_checkstring(L, 1);
    int tipo = t[0] == 'l' ? DIARIO_QUADRO_LENTO : (t[0] == 'm' ? DIARIO_MORTE : (t[0] == 's' ? DIARIO_SAVE : DIARIO_ERRO));
    Diario_Anotar(tipo, SalaNumero(Sala_Atual()) & 0xFF, (int)luaL_optinteger(L, 2, 0), 0u);
    return 0;
}

/* o diário no cartão (DIARIO.BIN): 1 = gravou */
static int GravarDiario(void)
{
    static unsigned char buf[4 + 2 + DIARIO_MAX * 8 + 4];
    int n = Diario_Gravar(buf, (int)sizeof buf);
    return n > 0 && Cartao_Salvar("DIARIO.BIN", buf, n) == n;
}

/* diario_gravar() -> true se o cartão gravou (DIARIO.BIN) */
static int L_diario_gravar(lua_State *L)
{
    lua_pushboolean(L, GravarDiario());
    return 1;
}

/* M13: o relato do testador pelo menu de depuração: a sala, o x e o z em cm (duas entradas) e o diário no cartão agora */
/* O math.random da partida a partir de uma semente (o modo demonstração, M12: a mesma da fita gravada). 1 = feito. */
int Script_Semente(unsigned int semente)
{
    if (!s_L) return 0;
    lua_getglobal(s_L, "math");
    lua_getfield(s_L, -1, "randomseed");
    lua_pushinteger(s_L, (lua_Integer)semente);
    int ok = lua_pcall(s_L, 1, 0, 0) == LUA_OK;
    if (!ok) lua_pop(s_L, 1);
    lua_pop(s_L, 1);
    return ok;
}

int Script_Relato(float x, float z)
{
    int sala = SalaNumero(Sala_Atual()) & 0xFF;
    Diario_Anotar(DIARIO_RELATO, sala, (int)(x * 100.0f), 0u);
    Diario_Anotar(DIARIO_RELATO_Z, sala, (int)(z * 100.0f), 0u);
    return GravarDiario() ? 0 : -1;
}

static int Chamar(const char *nome, int nargs); /* (mais abaixo) */
/* M13: a função global depurar(acao) do jogo, se ele tiver uma. 1 = existe e rodou. */
int Script_Depurar(const char *acao)
{
    if (!s_L || !s_rodando) return 0;
    lua_getglobal(s_L, "depurar");
    int tem = lua_isfunction(s_L, -1);
    lua_pop(s_L, 1);
    if (!tem) return 0;
    lua_pushstring(s_L, acao);
    return Chamar("depurar", 1);
}

/* depurar() -> { aberto = bool, invencivel = bool }: o estado do menu de depuração (M13; o jogo que tira vida por conta
 * própria olha o invencivel) */
static int L_depurar(lua_State *L)
{
    lua_createtable(L, 0, 2);
    lua_pushboolean(L, Dep_Aberto());
    lua_setfield(L, -2, "aberto");
    lua_pushboolean(L, Dep_Invencivel());
    lua_setfield(L, -2, "invencivel");
    return 1;
}

/* depurar_sala(nome, x, y, z [, yaw]): uma sala para o menu de depuração levar, com a chegada (as que o jogador viu e os
 * destinos das portas delas a engine já conhece) */
static int L_depurar_sala(lua_State *L)
{
    Dep_Conhecer(luaL_checkstring(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4),
                 (float)luaL_optnumber(L, 5, 0));
    return 0;
}

/* capturar_quadro([nome]): a cadeia de DMA do próximo quadro em host:<nome>.bin e a tela em host:<nome>.ppm (M13; só no
 * PC; o nome: letras, números e _, até 23; sem nome, "quadro"). O tools/ps2debug/quadro.py lê. */
/* ps2.contadores(): os contadores do EE do último quadro (só nos builds de teste; F1): { ciclos, cache } */
static int L_contadores(lua_State *L)
{
    u32 c = 0, k = 0;
    Cont_Ultimo(&c, &k);
    lua_createtable(L, 0, 10);
    lua_pushinteger(L, (lua_Integer)c);
    lua_setfield(L, -2, "ciclos");
    lua_pushinteger(L, (lua_Integer)k);
    lua_setfield(L, -2, "cache");
    /* FR5: as médias do rodízio por quadro (60 quadros de cada par); 0 enquanto a primeira volta não fechou */
    u32 md[CONT_PARES][2];
    int tem = Cont_Medias(md);
    static const char *const nomes[CONT_PARES][2] = {
        { "media_ciclos", "instrucoes" }, { "desvios", "mal_previstos" }, { "loads", "stores" }, { "cache_pcr0", "cache_pcr1" },
    };
    for (int p = 0; p < CONT_PARES; p++)
        for (int j = 0; j < 2; j++) {
            lua_pushinteger(L, (lua_Integer)(tem ? md[p][j] : 0u));
            lua_setfield(L, -2, nomes[p][j]);
        }
    return 1;
}

static int L_capturar_quadro(lua_State *L)
{
    Captura_Pedir(luaL_optstring(L, 1, "quadro"));
    return 0;
}

/* idioma_tabela(nome, { ["Novo jogo"] = "New game", ... }) -> o número do idioma; os textos ficam copiados na engine */
#define IDI_POOL 16384
#define IDI_PARES 256
static char s_idi_pool[IDI_POOL];
static int s_idi_usado;
static IdiomaPar s_idi_pares[IDIOMA_MAX][IDI_PARES];
static IdiomaTabela s_idi_tab[IDIOMA_MAX];
static int s_idi_n;

static const char *IdiCopia(const char *s)
{
    int l = (int)strlen(s) + 1;
    if (s_idi_usado + l > IDI_POOL) return 0;
    char *d = s_idi_pool + s_idi_usado;
    memcpy(d, s, (size_t)l);
    s_idi_usado += l;
    return d;
}

static int L_idioma_tabela(lua_State *L)
{
    const char *nome = luaL_checkstring(L, 1);
    luaL_checktype(L, 2, LUA_TTABLE);
    if (s_idi_n >= IDIOMA_MAX) return luaL_error(L, "idiomas demais (no maximo %d)", IDIOMA_MAX);
    IdiomaPar *pares = s_idi_pares[s_idi_n];
    int n = 0;
    lua_pushnil(L);
    while (lua_next(L, 2)) {
        if (lua_type(L, -2) == LUA_TSTRING && lua_type(L, -1) == LUA_TSTRING && n < IDI_PARES) {
            const char *trad = IdiCopia(lua_tostring(L, -1));
            if (!trad) {
                lua_pop(L, 2);
                return luaL_error(L, "os textos traduzidos passaram de %d bytes", IDI_POOL);
            }
            pares[n].hash = Idioma_Hash(lua_tostring(L, -2));
            pares[n].texto = trad;
            n++;
        }
        lua_pop(L, 1);
    }
    /* em ordem do hash (a busca é binária) */
    for (int a = 1; a < n; a++)
        for (int b = a; b > 0 && pares[b - 1].hash > pares[b].hash; b--) {
            IdiomaPar x = pares[b];
            pares[b] = pares[b - 1];
            pares[b - 1] = x;
        }
    s_idi_tab[s_idi_n].nome = IdiCopia(nome);
    s_idi_tab[s_idi_n].pares = pares;
    s_idi_tab[s_idi_n].n = n;
    int id = Idioma_Registrar(&s_idi_tab[s_idi_n]);
    if (id > 0) s_idi_n++;
    lua_pushinteger(L, id);
    return 1;
}

/* idioma([i]) -> o atual (0 = português); com i, escolhe */
static int L_idioma(lua_State *L)
{
    if (!lua_isnoneornil(L, 1)) Idioma_Escolher((int)luaL_checkinteger(L, 1));
    lua_pushinteger(L, Idioma_Atual());
    lua_pushstring(L, Idioma_Nome(Idioma_Atual()));
    return 2;
}

/* traduzir(texto) -> o texto no idioma escolhido */
static int L_traduzir(lua_State *L)
{
    lua_pushstring(L, Idioma_Texto(luaL_checkstring(L, 1)));
    return 1;
}

static float CampoNum(lua_State *L, int t, const char *k, float padrao)
{
    lua_getfield(L, t, k);
    float v = lua_isnumber(L, -1) ? (float)lua_tonumber(L, -1) : padrao;
    lua_pop(L, 1);
    return v;
}

/* susto{ sala = "porao", entrar = 1.5 (s) ou area = {x0, z0, x1, z1}, som = n, clarao = true, tremor = 0.6, vibrar = true,
 * marca = n (uma vez no jogo) } -> o número ou nil */
static int L_susto(lua_State *L)
{
    luaL_checktype(L, 1, LUA_TTABLE);
    lua_getfield(L, 1, "sala");
    const char *sala = luaL_checkstring(L, -1);
    int sn = SalaNumero(sala);
    lua_pop(L, 1);
    int gatilho = SUSTO_AO_ENTRAR;
    float a[4] = { 0.0f, 0.0f, 0.0f, 0.0f };
    lua_getfield(L, 1, "area");
    if (lua_istable(L, -1)) {
        gatilho = SUSTO_AREA;
        for (int k = 0; k < 4; k++) {
            lua_rawgeti(L, -1, k + 1);
            a[k] = (float)lua_tonumber(L, -1);
            lua_pop(L, 1);
        }
    }
    lua_pop(L, 1);
    int efeitos = 0, som = (int)CampoNum(L, 1, "som", -1.0f);
    if (som >= 0) efeitos |= SUSTO_SOM;
    lua_getfield(L, 1, "clarao");
    if (lua_toboolean(L, -1)) efeitos |= SUSTO_CLARAO;
    lua_pop(L, 1);
    float tremor = CampoNum(L, 1, "tremor", 0.0f);
    if (tremor > 0.0f) efeitos |= SUSTO_TREMOR;
    lua_getfield(L, 1, "vibrar");
    if (lua_toboolean(L, -1)) efeitos |= SUSTO_VIBRAR;
    lua_pop(L, 1);
    int i = Sustos_Por(sn, gatilho, CampoNum(L, 1, "entrar", 0.0f), a[0], a[1], a[2], a[3], efeitos, som, tremor, (int)CampoNum(L, 1, "marca", 0.0f));
    if (i < 0) lua_pushnil(L);
    else lua_pushinteger(L, i + 1);
    return 1;
}

static int L_sustos_limpar(lua_State *L)
{
    (void)L;
    Sustos_Limpar();
    return 0;
}

/* nota(n, titulo, texto) -> true se é nova; notas() -> { {n, titulo, texto}, ... } na ordem em que foram achadas */
static int L_nota(lua_State *L)
{
    lua_pushboolean(L, Caderno_Nota((int)luaL_checkinteger(L, 1), luaL_checkstring(L, 2), luaL_optstring(L, 3, "")) == 1);
    return 1;
}

static int L_notas(lua_State *L)
{
    int n = Caderno_Notas();
    lua_createtable(L, n, 0);
    for (int i = 0; i < n; i++) {
        int num;
        const char *ti, *tx;
        if (!Caderno_NotaInfo(i, &num, &ti, &tx)) continue;
        lua_createtable(L, 3, 0);
        lua_pushinteger(L, num);
        lua_rawseti(L, -2, 1);
        lua_pushstring(L, ti);
        lua_rawseti(L, -2, 2);
        lua_pushstring(L, tx);
        lua_rawseti(L, -2, 3);
        lua_rawseti(L, -2, i + 1);
    }
    return 1;
}

/* sala_vista(nome) -> true se o jogador já entrou nela */
static int L_sala_vista(lua_State *L)
{
    lua_pushboolean(L, Caderno_SalaVista(SalaNumero(luaL_checkstring(L, 1))));
    return 1;
}

/* caderno_salvar() / caderno_carregar() -> true (CADERNO.BIN no cartão: as notas e as salas vistas) */
static int L_caderno_salvar(lua_State *L)
{
    static unsigned char buf[12288];
    int n = Caderno_Gravar(buf, (int)sizeof buf);
    lua_pushboolean(L, n > 0 && Cartao_Salvar("CADERNO.BIN", buf, n) == n);
    return 1;
}

static int L_caderno_carregar(lua_State *L)
{
    static unsigned char buf[12288];
    int n = Cartao_Carregar("CADERNO.BIN", buf, (int)sizeof buf);
    lua_pushboolean(L, n > 0 && Caderno_Ler(buf, n) >= 0);
    return 1;
}

/* caderno_mapa(primeiro, x, y, l, a [, max]) -> quantos itens da camada 2D usou: as caixas do mundo (o que o jogador não
 * atravessa) em cinza e o jogador em vermelho, a partir do item "primeiro" da camada 2D; caderno_mapa(primeiro) com
 * nada apaga */
static int L_caderno_mapa(lua_State *L)
{
    int primeiro = (int)luaL_checkinteger(L, 1);
    int max = (int)luaL_optinteger(L, 6, 16);
    if (lua_isnoneornil(L, 2)) {
        for (int k = 0; k < max && primeiro + k < C2D_MAX; k++) C2d_Apagar(primeiro + k);
        lua_pushinteger(L, 0);
        return 1;
    }
    if (!s_m) return 0;
    static float cx[JOG_CAIXAS_MAX][4];
    static int ret[JOG_CAIXAS_MAX][4];
    int n = s_m->n_caixas < JOG_CAIXAS_MAX ? s_m->n_caixas : JOG_CAIXAS_MAX;
    for (int k = 0; k < n; k++) {
        cx[k][0] = s_m->caixas[k].min[0];
        cx[k][1] = s_m->caixas[k].min[2];
        cx[k][2] = s_m->caixas[k].max[0];
        cx[k][3] = s_m->caixas[k].max[2];
    }
    int jx = 0, jy = 0;
    int nr = Caderno_MapaRetangulos((const float(*)[4])cx, n, s_m->jog.x, s_m->jog.z, (int)luaL_checkinteger(L, 2), (int)luaL_checkinteger(L, 3),
                                    (int)luaL_checkinteger(L, 4), (int)luaL_checkinteger(L, 5), ret, JOG_CAIXAS_MAX, &jx, &jy);
    int usados = 0;
    for (int k = 0; k < nr && usados < max - 1 && primeiro + usados < C2D_MAX - 1; k++, usados++)
        C2d_Retangulo(primeiro + usados, ret[k][0], ret[k][1], ret[k][2], ret[k][3], 150, 150, 160, 128);
    if (primeiro + usados < C2D_MAX) C2d_Retangulo(primeiro + usados++, jx - 2, jy - 2, 5, 5, 220, 40, 40, 128);
    lua_pushinteger(L, usados);
    return 1;
}

/* ------------------------------------------------------------------ 07/11: o combate e a barra de vida */

static float s_tensao; /* 07/11: a distância da tensão musical (0 = desligada) */

float Script_Tensao(void) { return s_tensao; }

/* tensao(metros): um inimigo vivo a menos disso já põe a faixa de combate (o ps2.musica_combate); 0 desliga */
static int L_tensao(lua_State *L)
{
    s_tensao = (float)luaL_checknumber(L, 1);
    if (s_tensao < 0.0f) s_tensao = 0.0f;
    return 0;
}

static float s_dano_pendente;
static int s_dano_tipo;

void Script_DanoPendente(float dano, int tipo)
{
    if (Dep_Invencivel()) return; /* M13: o invencível do menu de depuração */
    s_dano_pendente += dano;
    if (tipo) s_dano_tipo = tipo;
}

/* dano_pendente() -> o dano do veneno e das zonas de perigo desde a última leitura (e o tipo da zona: "fogo", "acido",
 * "eletrico" ou nil); zera */
static int L_dano_pendente(lua_State *L)
{
    static const char *const tipos[4] = { 0, "fogo", "acido", "eletrico" };
    lua_pushnumber(L, s_dano_pendente);
    if (s_dano_tipo > 0 && s_dano_tipo < 4) lua_pushstring(L, tipos[s_dano_tipo]);
    else lua_pushnil(L);
    s_dano_pendente = 0.0f;
    s_dano_tipo = 0;
    return 2;
}

/* folego(segundos): quanto dura a corrida cheia (0 = sem fôlego); folego_valor() -> de 0 a 1 e se pode correr */
static int L_folego(lua_State *L)
{
    Combate_Folego((float)luaL_checknumber(L, 1));
    return 0;
}

static int L_folego_valor(lua_State *L)
{
    lua_pushnumber(L, Combate_FolegoPasso(0.0f, 0));
    lua_pushboolean(L, Combate_PodeCorrer());
    return 2;
}

/* envenenar(dano_por_segundo, segundos); curar(); envenenado() */
static int L_envenenar(lua_State *L)
{
    Combate_Envenenar((float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2));
    return 0;
}

static int L_curar(lua_State *L)
{
    (void)L;
    Combate_Curar();
    return 0;
}

static int L_envenenado(lua_State *L)
{
    lua_pushboolean(L, Combate_Envenenado());
    return 1;
}

/* zona_perigo(x0, z0, x1, z1, dano_por_segundo [, "fogo" | "acido" | "eletrico"]) -> o número ou nil; zonas_perigo_limpar() */
static int L_zona_perigo(lua_State *L)
{
    const char *t = luaL_optstring(L, 6, "fogo");
    int tipo = t[0] == 'a' ? COMBATE_ACIDO : (t[0] == 'e' ? COMBATE_ELETRICO : COMBATE_FOGO);
    int i = Combate_Zona((float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4),
                         (float)luaL_checknumber(L, 5), tipo);
    if (i < 0) lua_pushnil(L);
    else lua_pushinteger(L, i + 1);
    return 1;
}

static int L_zonas_perigo_limpar(lua_State *L)
{
    (void)L;
    Combate_ZonasLimpar();
    return 0;
}

/* esconder(true/false): o jogador escondido (no armário, embaixo da cama): o inimigo só vê a menos de 1 m; escondido() */
static int L_esconder(lua_State *L)
{
    Combate_Esconder(lua_toboolean(L, 1));
    return 0;
}

static int L_escondido(lua_State *L)
{
    lua_pushboolean(L, Combate_Escondido());
    return 1;
}

/* vida_hud(estilo, vida, x, y, l, a [, primeiro]) -> quantos itens da camada 2D usou: "barra", "segmentos", "ecg" ou
 * "orbe", a vida de 0 a 1, a caixa em pixels; os itens a partir de "primeiro" (0), até o 30 (o 31 é do relâmpago) */
static int L_vida_hud(lua_State *L)
{
    const char *e = luaL_checkstring(L, 1);
    int estilo = e[0] == 's' ? HUD_SEGMENTOS : (e[0] == 'e' ? HUD_ECG : (e[0] == 'o' ? HUD_ORBE : HUD_BARRA));
    int primeiro = (int)luaL_optinteger(L, 7, 0);
    static int quadros;
    quadros++;
    HudRet r[C2D_MAX];
    int livres = C2D_MAX - 1 - primeiro;
    /* FR7: o primeiro negativo dava mais livres que o r[C2D_MAX] tem (estourava a pilha) */
    if (primeiro < 0 || livres <= 0) return luaL_error(L, "vida_hud: o primeiro item vai de 0 a %d", C2D_MAX - 2);
    int n = HudVida_Montar(estilo, (float)luaL_checknumber(L, 2), (float)quadros / 60.0f, (int)luaL_checkinteger(L, 3), (int)luaL_checkinteger(L, 4),
                           (int)luaL_checkinteger(L, 5), (int)luaL_checkinteger(L, 6), r, livres);
    for (int k = 0; k < n; k++) C2d_Retangulo(primeiro + k, r[k].x, r[k].y, r[k].l, r[k].a, r[k].r, r[k].g, r[k].b, r[k].alfa);
    for (int k = n; k < livres; k++) C2d_Apagar(primeiro + k);
    lua_pushinteger(L, n);
    return 1;
}

/* Os corpos com física (TJ5a, fisica.c, pelo ODE). ps2.corpo(forma, x, y, z, tamanho [, massa = 1]) -> número ou nil.
 * forma "esfera" (tamanho = o raio), "caixa" (tamanho = o lado, ou {lx, ly, lz}) ou "capsula" ({raio, altura do meio}). */
static int L_corpo(lua_State *L)
{
    const char *f = luaL_checkstring(L, 1);
    int forma = strcmp(f, "esfera") == 0 ? FISICA_ESFERA : strcmp(f, "caixa") == 0 ? FISICA_CAIXA : strcmp(f, "capsula") == 0 ? FISICA_CAPSULA : -1;
    if (forma < 0) return luaL_argerror(L, 1, "esfera, caixa ou capsula");
    float t[3] = { 0.0f, 0.0f, 0.0f };
    if (lua_istable(L, 5)) {
        for (int k = 0; k < 3; k++) { lua_rawgeti(L, 5, k + 1); t[k] = (float)lua_tonumber(L, -1); lua_pop(L, 1); }
    } else {
        t[0] = (float)luaL_checknumber(L, 5);
        if (forma == FISICA_CAIXA) t[1] = t[2] = t[0];
    }
    int id = Fisica_Criar(forma, (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4),
                          t[0], t[1], t[2], (float)luaL_optnumber(L, 6, 1.0));
    if (id < 0) lua_pushnil(L);
    else lua_pushinteger(L, id);
    return 1;
}

/* ps2.corpo_material(id, quique, atrito): 0 a 1 cada um -> true/false */
static int L_corpo_material(lua_State *L)
{
    lua_pushboolean(L, Fisica_Material((int)luaL_checkinteger(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3)));
    return 1;
}

/* ps2.corpo_empurrar(id, vx, vy, vz): soma a velocidade (m/s) e acorda -> true/false */
static int L_corpo_empurrar(lua_State *L)
{
    lua_pushboolean(L, Fisica_Empurrar((int)luaL_checkinteger(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3),
                                       (float)luaL_checknumber(L, 4)));
    return 1;
}

/* ps2.corpo_posicao(id) -> x, y, z, giro (radianos, o do ps2.objeto_mover), dormindo; nil se não existe */
static int L_corpo_posicao(lua_State *L)
{
    float p[3], giro;
    int e = Fisica_Ler((int)luaL_checkinteger(L, 1), p, &giro, NULL);
    if (!e) { lua_pushnil(L); return 1; }
    lua_pushnumber(L, p[0]);
    lua_pushnumber(L, p[1]);
    lua_pushnumber(L, p[2]);
    lua_pushnumber(L, giro);
    lua_pushboolean(L, e == 2);
    return 5;
}

/* ps2.corpo_colocar(id, x, y, z): parado, sem giro e acordado ali -> true/false */
static int L_corpo_colocar(lua_State *L)
{
    lua_pushboolean(L, Fisica_Colocar((int)luaL_checkinteger(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3),
                                      (float)luaL_checknumber(L, 4)));
    return 1;
}

static int L_corpo_apagar(lua_State *L) { Fisica_Apagar((int)luaL_checkinteger(L, 1)); return 0; }
static int L_corpos_limpar(lua_State *L) { (void)L; Fisica_Limpar(); return 0; }

/* impacto(tipo, x, y, z [, forca]) -> quantas partículas: "sangue", "faisca", "poeira", "respingo", "labareda" (07/11) */
static int L_impacto(lua_State *L)
{
    int tipo = Impacto_Tipo(luaL_checkstring(L, 1));
    if (tipo < 0) return luaL_argerror(L, 1, "sangue, faisca, poeira, respingo ou labareda");
    lua_pushinteger(L, Impacto_Criar(tipo, (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3), (float)luaL_checknumber(L, 4),
                                     (float)luaL_optnumber(L, 5, 1.0)));
    return 1;
}

/* fala(texto [, velocidade]) -> a duração em segundos: a boca de quem fala (ps2.falante) mexe pelos fonemas do texto, sem
 * áudio (07/11, a voz por fonema do PS1; o som da fala, se houver, vai pelo ps2.som/ps2.voz) */
static int L_fala(lua_State *L)
{
    static Fonema f[256];
    static unsigned char tabela[1024];
    int n = Fonemas_Texto(luaL_checkstring(L, 1), (float)luaL_optnumber(L, 2, 1.0), f, 256);
    /* a boca anda a 15 passos por segundo (4 quadros por passo): cada fonema vira os passos da duração dele */
    /* as formas do fonemas.h (fechada, i, a, o, dentes, consoante) nos visemas da boca.c (0 fechada, 1 aberta, 2
     * estreita, 3 redonda) e na abertura de 0 a 63 */
    static const unsigned char visema[BOCA_FORMAS] = { 0, 2, 1, 3, 2, 1 }, abertura[BOCA_FORMAS] = { 0, 25, 55, 40, 15, 10 };
    int passos = 0, total = 0;
    for (int i = 0; i < n; i++) {
        total += f[i].quadros;
        while (passos < (int)sizeof tabela && passos * 4 < total) {
            int b = f[i].boca < BOCA_FORMAS ? f[i].boca : 0;
            tabela[passos++] = (unsigned char)((visema[b] << 6) | abertura[b]);
        }
    }
    if (passos > 0) Boca_Comecar(tabela, passos, 0, -1, -1);
    lua_pushnumber(L, (lua_Number)total / 60.0);
    return 1;
}

/* visao_paredes(true/false): a parede tapa a visão dos inimigos (a linha pelas caixas do mundo; 07/11); ouvir(x, z, raio) ->
 * quantos ouviram: os inimigos a menos de raio metros do som vão até ele (o tiro, o vaso que caiu) */
static int L_visao_paredes(lua_State *L)
{
    Ent_LinhaDeVisao(lua_toboolean(L, 1) ? Mundo_Linha : 0);
    return 0;
}

static int L_ouvir(lua_State *L)
{
    lua_pushinteger(L, Ent_Ouvir((float)luaL_checknumber(L, 1), (float)luaL_checknumber(L, 2), (float)luaL_checknumber(L, 3)));
    return 1;
}

/* lanterna_ligada() -> true/false */
static int L_lanterna_ligada(lua_State *L)
{
    lua_pushboolean(L, Lanterna_Ligada());
    return 1;
}

/* lanterna_bateu() -> a distância, x, y, z de onde o facho bate (nil se não bate em nada até o alcance) */
static int L_lanterna_bateu(lua_State *L)
{
    float p[3];
    float d = Lanterna_Bateu(p, 0);
    if (!Lanterna_Ligada() || d < 0.0f) {
        lua_pushnil(L);
        return 1;
    }
    lua_pushnumber(L, d);
    lua_pushnumber(L, p[0]);
    lua_pushnumber(L, p[1]);
    lua_pushnumber(L, p[2]);
    return 4;
}

/* olhar(x, y, z): a cabeça do personagem vira para o ponto (devagar, até 60 graus); olhar_parar() volta */
static int L_olhar(lua_State *L)
{
    if (s_m) {
        s_m->pers.alvo[0] = (float)luaL_checknumber(L, 1);
        s_m->pers.alvo[1] = (float)luaL_checknumber(L, 2);
        s_m->pers.alvo[2] = (float)luaL_checknumber(L, 3);
        s_m->pers.olhando = 1;
    }
    return 0;
}

static int L_olhar_parar(lua_State *L)
{
    (void)L;
    if (s_m) s_m->pers.olhando = 0;
    return 0;
}

/* tela_larga(true/false): a imagem em 16:9 (para a TV larga) ou em 4:3 */
static int L_tela_larga(lua_State *L)
{
    int larga = lua_toboolean(L, 1);
    if (s_m) Mundo_Aspecto(s_m, (larga ? 16.0f / 9.0f : 4.0f / 3.0f) * (448.0f / 640.0f));
    return 0;
}

/* vibrar(segundos_pequeno, forca_grande, segundos_grande [, sobe, desce]): os 2 motores do DualShock 2 (a força de 0 a
 * 255); F35: sobe e desce em segundos, o envelope do motor grande */
static int L_vibrar(lua_State *L)
{
    float sp = (float)luaL_checknumber(L, 1), sg = (float)luaL_optnumber(L, 3, 0.0);
    float su = (float)luaL_optnumber(L, 4, 0.0), de = (float)luaL_optnumber(L, 5, 0.0);
    int forca = (int)luaL_optinteger(L, 2, 0);
    Controle_VibrarEnvelope((int)(sp * 60.0f), forca, (int)(sg * 60.0f), (int)(su * 60.0f), (int)(de * 60.0f));
    return 0;
}

/* pressao("x") -> 0..255: o quanto o botão está apertado (sem o modo de pressão, 255 ou 0) */
static int L_pressao(lua_State *L)
{
    static const char *const nomes[CTRL_PRESSOES] = { "direita", "esquerda", "cima", "baixo", "triangulo", "circulo", "x", "quadrado", "l1", "r1", "l2", "r2" };
    const char *n = luaL_checkstring(L, 1);
    for (int i = 0; i < CTRL_PRESSOES; i++)
        if (strcmp(n, nomes[i]) == 0) {
            lua_pushinteger(L, g_Controle.pressao[i]);
            return 1;
        }
    return luaL_argerror(L, 1, "botão sem pressão (direita, esquerda, cima, baixo, triangulo, circulo, x, quadrado, l1, r1, l2, r2)");
}

/* analogico() -> lx, ly, rx, ry de -1 a 1 (0 no modo digital) */
static int L_analogico(lua_State *L)
{
    lua_pushnumber(L, g_Controle.lx);
    lua_pushnumber(L, g_Controle.ly);
    lua_pushnumber(L, g_Controle.rx);
    lua_pushnumber(L, g_Controle.ry);
    return 4;
}

/* ------------------------------------------------------------------ a rede e o HTTPS (RM2, 23/11/2026) */

/* ps2.rede_ligar(): liga a placa com o REDE.CFG do cartão (ou o padrão: DHCP) sem abrir o lobby; devolve o nome do estado
 * ("esperando o IP", "pronta", "sem placa de rede", "sem suporte", "erro"...). A rede anda sozinha no laço;
 * ps2.rede_estado() acompanha. */
static int L_rede_ligar(lua_State *L)
{
    RedeCfg c;
    char t[512];
    Rede_CfgPadrao(&c);
    int n = Cartao_LerArquivo("REDE.CFG", t, sizeof t - 1);
    if (n > 0) Rede_CfgLer(&c, t, n);
    lua_pushstring(L, Rede_NomeEstado(Rede_Ligar(&c)));
    return 1;
}

/* ps2.rede_estado() -> nome do estado, a mensagem ("IP 192.168.0.10 (DHCP)", o erro) */
static int L_rede_estado(lua_State *L)
{
    lua_pushstring(L, Rede_NomeEstado(Rede_Estado()));
    lua_pushstring(L, Rede_Mensagem());
    return 2;
}

/* ps2.https_pedir(url) -> número do pedido, ou nil e o porquê. O GET anda sozinho no laço (Https_Quadro). Só no projeto
 * com "https": true (e a rede ligada por ps2.rede_ligar ou pelo lobby). */
static int L_https_pedir(lua_State *L)
{
    int id = Https_Pedir(luaL_checkstring(L, 1));
    if (id < 0) {
        lua_pushnil(L);
        lua_pushstring(L, Https_Estado(0, NULL) == HTTPS_SEM_SUPORTE ? Https_Mensagem(0) : "sem lugar livre ou URL invalida");
        return 2;
    }
    lua_pushinteger(L, id);
    return 1;
}

/* ps2.https_estado(n) -> "esperando" | "andando" | "pronto" | "erro" | "sem suporte", o código HTTP, a mensagem (o erro,
 * ou a versão do TLS e a cifra) */
static int L_https_estado(lua_State *L)
{
    long codigo = 0;
    int id = (int)luaL_checkinteger(L, 1);
    lua_pushstring(L, Https_NomeEstado(Https_Estado(id, &codigo)));
    lua_pushinteger(L, (lua_Integer)codigo);
    lua_pushstring(L, Https_Mensagem(id));
    return 3;
}

/* ps2.https_corpo(n) -> o texto da resposta (até 64 KB), ou nil se não está pronto */
static int L_https_corpo(lua_State *L)
{
    int tam = 0;
    const char *c = Https_Corpo((int)luaL_checkinteger(L, 1), &tam);
    if (!c) lua_pushnil(L);
    else lua_pushlstring(L, c, (size_t)tam);
    return 1;
}

/* ps2.https_soltar(n): libera o lugar do pedido */
static int L_https_soltar(lua_State *L)
{
    Https_Soltar((int)luaL_checkinteger(L, 1));
    return 0;
}

/* ps2.ws_abrir(url) -> número da ligação (ws:// ou wss://), ou nil e o porquê. O estado pelo ps2.https_estado(n):
 * "esperando", "andando" (o aperto de mão), "pronto" (aberta), "erro" (inclusive fechada pelo servidor). (RM3) */
static int L_ws_abrir(lua_State *L)
{
    int id = Https_WsAbrir(luaL_checkstring(L, 1));
    if (id < 0) {
        lua_pushnil(L);
        lua_pushstring(L, Https_Estado(0, NULL) == HTTPS_SEM_SUPORTE ? Https_Mensagem(0) : "sem lugar livre ou URL que nao e ws:// nem wss://");
        return 2;
    }
    lua_pushinteger(L, id);
    return 1;
}

/* ps2.ws_mandar(n, texto [, binario]) -> true se foi */
static int L_ws_mandar(lua_State *L)
{
    size_t tam = 0;
    const char *d = luaL_checklstring(L, 2, &tam);
    lua_pushboolean(L, Https_WsMandar((int)luaL_checkinteger(L, 1), d, (int)tam, lua_toboolean(L, 3)));
    return 1;
}

/* ps2.ws_receber(n) -> a próxima mensagem que chegou, ou nil */
static int L_ws_receber(lua_State *L)
{
    static char m[HTTPS_WS_MSG_MAX];
    int n = Https_WsReceber((int)luaL_checkinteger(L, 1), m, sizeof m);
    if (n < 0) lua_pushnil(L);
    else lua_pushlstring(L, m, (size_t)n);
    return 1;
}

/* ps2.ws_fechar(n): fecha e solta o lugar */
static int L_ws_fechar(lua_State *L)
{
    Https_WsFechar((int)luaL_checkinteger(L, 1));
    return 0;
}

/* ------------------------------------------------------------------ o ENet (RM4, 23/11/2026) */

/* ps2.enet_conectar(ip, porta) -> true, ou false e o porquê (o cliente; o estado anda sozinho no laço) */
static int L_enet_conectar(lua_State *L)
{
    int ok = EnetJogo_Conectar(luaL_checkstring(L, 1), (int)luaL_checkinteger(L, 2));
    lua_pushboolean(L, ok);
    lua_pushstring(L, EnetJogo_Mensagem());
    return 2;
}

/* ps2.enet_servir(porta, jogadores) -> true, ou false e o porquê (o servidor, até 4 jogadores) */
static int L_enet_servir(lua_State *L)
{
    int ok = EnetJogo_Servir((int)luaL_checkinteger(L, 1), (int)luaL_optinteger(L, 2, ENETJOGO_JOGADORES));
    lua_pushboolean(L, ok);
    lua_pushstring(L, EnetJogo_Mensagem());
    return 2;
}

/* ps2.enet_estado() -> "desligado" | "conectando" | "conectado" | "servindo" | "erro" | "sem suporte", a mensagem, os jogadores */
static int L_enet_estado(lua_State *L)
{
    lua_pushstring(L, EnetJogo_NomeEstado(EnetJogo_Estado()));
    lua_pushstring(L, EnetJogo_Mensagem());
    lua_pushinteger(L, EnetJogo_Jogadores());
    return 3;
}

/* ps2.enet_mandar(texto [, canal]) -> true se entrou (canal 0 = confiável e em ordem, o padrão; 1 = rápido) */
static int L_enet_mandar(lua_State *L)
{
    size_t tam = 0;
    const char *d = luaL_checklstring(L, 1, &tam);
    lua_pushboolean(L, EnetJogo_Mandar(d, (int)tam, (int)luaL_optinteger(L, 2, 0)));
    return 1;
}

/* ps2.enet_receber() -> texto, canal, jogador; ou nil se nada chegou */
static int L_enet_receber(lua_State *L)
{
    static char m[ENETJOGO_MSG_MAX];
    int canal = 0, jogador = 0;
    int n = EnetJogo_Receber(m, sizeof m, &canal, &jogador);
    if (n < 0) {
        lua_pushnil(L);
        return 1;
    }
    lua_pushlstring(L, m, (size_t)n);
    lua_pushinteger(L, canal);
    lua_pushinteger(L, jogador);
    return 3;
}

/* ps2.enet_sair(): desliga avisando o outro lado */
static int L_enet_sair(lua_State *L)
{
    (void)L;
    EnetJogo_Sair();
    return 0;
}

static const luaL_Reg API[] = {
    { "log", L_log }, { "texto", L_texto }, { "jogador", L_jogador }, { "teleportar", L_teleportar },
    { "botao", L_botao }, { "som", L_som }, { "som_id", L_som_id }, { "video", L_video }, { "som3d", L_som3d }, { "creditos", L_creditos }, { "creditos_avisos", L_creditos_avisos }, { "reverb", L_reverb }, { "falante", L_falante }, { "boca", L_boca }, { "voz", L_voz }, { "voz_tocando", L_voz_tocando }, { "voz_parar", L_voz_parar }, { "creditos_ativos", L_creditos_ativos }, { "creditos_parar", L_creditos_parar }, { "som_mover", L_som_mover }, { "doppler", L_doppler }, { "quadro", L_quadro }, { "tecla", L_tecla }, { "mouse", L_mouse },
    { "particulas", L_particulas }, { "particula", L_particula }, { "particulas_gravidade", L_particulas_gravidade }, { "osso_ponto", L_osso_ponto }, { "vibrar", L_vibrar }, { "tela_larga", L_tela_larga }, { "agua", L_agua }, { "mar", L_mar }, { "agua_foto", L_agua_foto }, { "mar_jogar", L_mar_jogar }, { "boia", L_boia }, { "boia_ler", L_boia_ler }, { "boias_limpar", L_boias_limpar }, { "olhar", L_olhar }, { "bloom", L_bloom }, { "neblina", L_neblina }, { "lanterna", L_lanterna }, { "lanterna_ligada", L_lanterna_ligada }, { "lanterna_bateu", L_lanterna_bateu }, { "clima", L_clima }, { "lugar_bom", L_lugar_bom }, { "visao_paredes", L_visao_paredes }, { "ouvir", L_ouvir }, { "impacto", L_impacto }, { "corpo", L_corpo }, { "corpo_material", L_corpo_material }, { "corpo_empurrar", L_corpo_empurrar }, { "corpo_posicao", L_corpo_posicao }, { "corpo_colocar", L_corpo_colocar }, { "corpo_apagar", L_corpo_apagar }, { "corpos_limpar", L_corpos_limpar }, { "fala", L_fala }, { "dano_pendente", L_dano_pendente }, { "tensao", L_tensao }, { "folego", L_folego }, { "folego_valor", L_folego_valor }, { "envenenar", L_envenenar }, { "curar", L_curar }, { "envenenado", L_envenenado }, { "zona_perigo", L_zona_perigo }, { "zonas_perigo_limpar", L_zonas_perigo_limpar }, { "esconder", L_esconder }, { "escondido", L_escondido }, { "vida_hud", L_vida_hud }, { "diario", L_diario }, { "diario_gravar", L_diario_gravar }, { "idioma_tabela", L_idioma_tabela }, { "idioma", L_idioma }, { "traduzir", L_traduzir }, { "susto", L_susto }, { "sustos_limpar", L_sustos_limpar }, { "nota", L_nota }, { "notas", L_notas }, { "sala_vista", L_sala_vista }, { "caderno_salvar", L_caderno_salvar }, { "caderno_carregar", L_caderno_carregar }, { "caderno_mapa", L_caderno_mapa }, { "trocar_botao", L_trocar_botao }, { "botoes_padrao", L_botoes_padrao }, { "grao", L_grao }, { "vinheta", L_vinheta }, { "brilho", L_brilho }, { "corte", L_corte }, { "eco", L_eco }, { "gradacao", L_gradacao }, { "hdr_tonemap", L_hdr_tonemap }, { "hdr_adaptar", L_hdr_adaptar }, { "hdr_lut_preset", L_hdr_lut_preset }, { "hdr_estado", L_hdr_estado }, { "clarao", L_clarao }, { "relampago", L_relampago }, { "relampagos", L_relampagos }, { "poca", L_poca }, { "pocas_limpar", L_pocas_limpar }, { "neblina_desligar", L_neblina_desligar }, { "nevoa", L_nevoa },{ "profundidade", L_profundidade }, { "profundidade_desligar", L_profundidade_desligar }, { "morph", L_morph }, { "morphs", L_morphs }, { "morph_pesos", L_morph_pesos }, { "piscar", L_piscar }, { "expressao", L_expressao }, { "reflexo", L_reflexo }, { "luz_mapa", L_luz_mapa }, { "fantasma", L_fantasma }, { "cascas", L_cascas }, { "fantasma_tv", L_fantasma_tv }, { "tela_dividida", L_tela_dividida },{ "inspetor_vram", L_inspetor_vram }, { "mira", L_mira }, { "rw_modelo", L_rw_modelo }, { "rw_instancias", L_rw_instancias }, { "rw_sombra", L_rw_sombra }, { "decal", L_decal }, { "decals_limpar", L_decals_limpar }, { "pausa", L_pausa }, { "pausa_item", L_pausa_item }, { "pausado", L_pausado }, { "camera_suave", L_camera_suave }, { "camera_parede", L_camera_parede }, { "tremor", L_tremor }, { "camera_lock", L_camera_lock }, { "camera_lock_off", L_camera_lock_off }, { "tremor_dir", L_tremor_dir }, { "curva_analogico", L_curva_analogico }, { "hitstop", L_hitstop }, { "em_hitstop", L_em_hitstop }, { "buffer_marcar", L_buffer_marcar }, { "buffer_consumir", L_buffer_consumir }, { "coyote_atualizar", L_coyote_atualizar }, { "coyote_pular", L_coyote_pular }, { "modo_foto", L_modo_foto }, { "sombra_luz", L_sombra_luz }, { "sombra_mapa_luz", L_sombra_mapa_luz }, { "sombra_mapa_desligar", L_sombra_mapa_desligar }, { "sombra_mapa_testar_ponto", L_sombra_mapa_testar_ponto }, { "salvar", L_salvar }, { "marca", L_marca }, { "ir_para", L_ir_para }, { "camera_fixa", L_camera_fixa }, { "entidade", L_entidade }, { "dialogo", L_dialogo }, { "dialogo_aberto", L_dialogo_aberto }, { "dialogo_retrato", L_dialogo_retrato }, { "legenda", L_legenda }, { "legenda_config", L_legenda_config }, { "legenda_estado", L_legenda_estado }, { "checkpoint_salvar", L_checkpoint_salvar }, { "checkpoint_ler", L_checkpoint_ler }, { "entidade_config", L_entidade_config }, { "patrulha", L_patrulha }, { "hitbox", L_hitbox }, { "dano", L_dano }, { "acertar", L_acertar }, { "entidade_info", L_entidade_info }, { "entidade_apagar", L_entidade_apagar }, { "campo", L_campo }, { "camera_trilho", L_camera_trilho }, { "camera_limpar", L_camera_limpar }, { "fundo", L_fundo }, { "camera_modo", L_camera_modo }, { "laser", L_laser }, { "textura_filtro", L_textura_filtro }, { "jogador_mostrar", L_jogador_mostrar }, { "laser_ponto", L_laser_ponto }, { "tiro", L_tiro }, { "ato", L_ato }, { "ceu", L_ceu }, { "detalhe", L_detalhe },{ "porta", L_porta }, { "porta_trancada", L_porta_trancada }, { "porta_modelo", L_porta_modelo }, { "sala_atual", L_sala_atual }, { "sala_vizinha", L_sala_vizinha }, { "sprite", L_sprite }, { "sprite_quadro", L_sprite_quadro }, { "sprite_animar", L_sprite_animar }, { "sprite_mover", L_sprite_mover }, { "sprite_modo", L_sprite_modo }, { "sprite_frente", L_sprite_frente }, { "sprite_apagar", L_sprite_apagar }, { "retangulo", L_retangulo }, { "barra", L_barra }, { "imagem2d", L_imagem2d }, { "camada2d_apagar", L_camada2d_apagar }, { "camada2d_limpar", L_camada2d_limpar }, { "inventario_adicionar", L_inventario_adicionar }, { "inventario_remover", L_inventario_remover }, { "inventario_qtd", L_inventario_qtd }, { "inventario", L_inventario }, { "inventario_limpar", L_inventario_limpar }, { "receita", L_receita }, { "receitas_limpar", L_receitas_limpar }, { "combinar", L_combinar }, { "revelar", L_revelar }, { "cofre", L_cofre }, { "cofre_girar", L_cofre_girar }, { "cofre_confirmar", L_cofre_confirmar }, { "cofre_valor", L_cofre_valor }, { "tubos", L_tubos }, { "tubos_girar", L_tubos_girar }, { "tubos_casa", L_tubos_casa }, { "tubos_ligado", L_tubos_ligado },{ "spawn", L_spawn }, { "objeto", L_objeto }, { "objeto_mover", L_objeto_mover }, { "objeto_esconder", L_objeto_esconder }, { "quebrar", L_quebrar }, { "soltar_membro", L_soltar_membro }, { "objetos_limpar", L_objetos_limpar }, { "modelos", L_modelos }, { "luz_assada", L_luz_assada }, { "entidade_ator", L_entidade_ator }, { "entidade_paleta", L_entidade_paleta }, { "paleta", L_paleta }, { "hitbox_osso", L_hitbox_osso }, { "atores", L_atores }, { "luz_assada_ambiente", L_luz_assada_ambiente }, { "luzes_assadas_limpar", L_luzes_assadas_limpar }, { "prt_limpar", L_prt_limpar }, { "prt_sonda", L_prt_sonda }, { "prt_quantas", L_prt_quantas }, { "objeto_gi", L_objeto_gi }, { "objeto_abafa_som", L_objeto_abafa_som }, { "som_caixa", L_som_caixa }, { "som_caixa_ativa", L_som_caixa_ativa }, { "som_limpar_caixas", L_som_limpar_caixas }, { "som_oclusao", L_som_oclusao }, { "blinn_luz", L_blinn_luz }, { "blinn_camera", L_blinn_camera }, { "blinn_material", L_blinn_material }, { "blinn_desligar", L_blinn_desligar }, { "blinn_limpar", L_blinn_limpar }, { "blinn_uv_bump", L_blinn_uv_bump }, { "blinn_matcap", L_blinn_matcap }, { "blinn_matcap_padrao", L_blinn_matcap_padrao }, { "blinn_bump_origem", L_blinn_bump_origem }, { "blinn_normal_info", L_blinn_normal_info }, { "luz_viva", L_luz_viva }, { "lanterna_viva", L_lanterna_viva }, { "luzes_vivas_limpar", L_luzes_vivas_limpar }, { "luzes_vivas", L_luzes_vivas }, { "spawn_info", L_spawn_info }, { "spawns_limpar", L_spawns_limpar }, { "inventario_salvar", L_inventario_salvar }, { "inventario_carregar", L_inventario_carregar }, { "marcas_salvar", L_marcas_salvar }, { "marcas_zerar", L_marcas_zerar }, { "carregar", L_carregar }, { "opcoes", L_opcoes }, { "rw_texturas", L_rw_texturas }, { "rw_mover", L_rw_mover }, { "rw_apagar", L_rw_apagar }, { "olhar_parar", L_olhar_parar }, { "agua_desligar", L_agua_desligar }, { "pressao", L_pressao }, { "analogico", L_analogico }, { "luz", L_luz }, { "luz_ambiente", L_luz_ambiente }, { "luz_padrao", L_luz_padrao }, { "luz_neutra", L_luz_neutra }, { "luz_modo", L_luz_modo },{ "cinematica", L_cinematica }, { "cinematica_tocando", L_cinematica_tocando }, { "cinematica_pular", L_cinematica_pular }, { "filme", L_filme }, { "clipe", L_clipe }, { "entidade_filme", L_entidade_filme }, { "entidade_filme_tocando", L_entidade_filme_tocando }, { "clipe_parar", L_clipe_parar }, { "clipe_tocando", L_clipe_tocando }, { "fisica_secundaria", L_fisica_secundaria }, { "filme_tocando", L_filme_tocando }, { "filme_parar", L_filme_parar }, { "musica", L_musica }, { "musica_parar", L_musica_parar }, { "musica_atual", L_musica_atual }, { "musica_faixas", L_musica_faixas }, { "musica_combate", L_musica_combate }, { "em_combate", L_em_combate }, { "musica_camadas", L_musica_camadas }, { "monitor", L_monitor }, { "online", L_online }, { "online_evento", L_online_evento }, { "online_ator", L_online_ator }, { "online_lobby", L_online_lobby }, { "online_sair", L_online_sair }, { "musica_lobby", L_musica_lobby }, { "ambiente", L_ambiente }, { "ambiente_ponto", L_ambiente_ponto }, { "ambiente_apagar", L_ambiente_apagar }, { "ambientes_limpar", L_ambientes_limpar }, { "fita_modo", L_fita_modo }, { "foto", L_foto }, { "fita_parar", L_fita_parar }, { "parede", L_parede }, { "paredes_limpar", L_paredes_limpar }, { "depurar", L_depurar }, { "depurar_sala", L_depurar_sala }, { "capturar_quadro", L_capturar_quadro }, { "contadores", L_contadores }, { "fps", L_fps }, { "tempos", L_tempos }, { "sobrepor", L_sobrepor }, { "dma_espera", L_dma_espera }, { "fps_mostrar", L_fps_mostrar }, { "medidor", L_medidor }, { "mallocs", L_mallocs }, { "raio", L_raio }, { "vagas_ataque", L_vagas_ataque }, { "ia_faixas", L_ia_faixas }, { "multidao", L_multidao }, { "multidao_info", L_multidao_info }, { "multidao_promover", L_multidao_promover }, { "multidao_limpar", L_multidao_limpar }, { "linha", L_linha }, { "caixa_linhas", L_caixa_linhas }, { "depurar_caixas", L_depurar_caixas },{ "girar_camera", L_girar_camera }, { "entidade_ik", L_entidade_ik }, { "ragdoll", L_ragdoll },{ "entidades_longe", L_entidades_longe },{ "entidade_mover", L_entidade_mover }, { "atores_ik", L_atores_ik }, { "online_item", L_online_item }, { "online_itens", L_online_itens }, { "online_falas", L_online_falas }, { "velocidade", L_velocidade }, { "degrau", L_degrau }, { "mirar", L_mirar }, { "online_item_modo", L_online_item_modo }, { "online_item_modelo", L_online_item_modelo },
    { "rede_ligar", L_rede_ligar }, { "rede_estado", L_rede_estado }, { "https_pedir", L_https_pedir }, { "https_estado", L_https_estado },
    { "https_corpo", L_https_corpo }, { "https_soltar", L_https_soltar },
    { "ws_abrir", L_ws_abrir }, { "ws_mandar", L_ws_mandar }, { "ws_receber", L_ws_receber }, { "ws_fechar", L_ws_fechar },
    { "enet_conectar", L_enet_conectar }, { "enet_servir", L_enet_servir }, { "enet_estado", L_enet_estado },
    { "enet_mandar", L_enet_mandar }, { "enet_receber", L_enet_receber }, { "enet_sair", L_enet_sair },
    { "robo_botoes", L_robo_botoes }, { "robo_conferir", L_robo_conferir }, { "robo_entidades", L_robo_entidades }, { "robo_portas", L_robo_portas }, { "robo_porta", L_robo_porta },
    { "rw_uv_anim", L_rw_uv_anim }, { "rw_matfx", L_rw_matfx },
    { "ceu_ciclo", L_ceu_ciclo }, { "ceu_hora", L_ceu_hora }, { "ceu_luz", L_ceu_luz },
    { "particulas_flip", L_particulas_flip },
    { "tentaculo", L_tentaculo }, { "tentaculo_alvo", L_tentaculo_alvo }, { "tentaculo_limpar", L_tentaculo_limpar },
    { "enigma_textura", L_enigma_textura }, { "enigma_abrir", L_enigma_abrir }, { "enigma_ativo", L_enigma_ativo }, { "enigma_resolvido", L_enigma_resolvido },
    { "arma_registrar", L_arma_registrar }, { "arma_equipar", L_arma_equipar },
    { "bloquear", L_bloquear }, { "esquivar", L_esquivar }, { "lockon", L_lockon }, { "projetil", L_projetil }, { "chefe_hud", L_chefe_hud },
    { "abrir_inventario", L_abrir_inventario }, { "ouro", L_ouro }, { "xp", L_xp },
    { "loja_limpar", L_loja_limpar }, { "loja_item", L_loja_item }, { "abrir_loja", L_abrir_loja }, { "batalha_turno", L_batalha_turno },
    { "fisica_mundo_limpar", L_fisica_mundo_limpar }, { "caixa_empurravel", L_caixa_empurravel }, { "plataforma_movel", L_plataforma_movel },
    { "escada", L_escada }, { "agua_nado", L_agua_nado }, { "placa_ativa", L_placa_ativa }, { "oxigenio", L_oxigenio },
    { "hud_layout", L_hud_layout }, { "minimapa", L_minimapa },
    { "decal_tipo", L_decal_tipo }, { "hud_crt", L_hud_crt },
    { "vchk_pedir", L_vchk_pedir }, { "vchk_pvs", L_vchk_pvs }, { "vchk_estado", L_vchk_estado }, { "vchk_stats", L_vchk_stats },
    { "reverb_zona_add", L_reverb_zona_add }, { "reverb_zona_limpar", L_reverb_zona_limpar },
    { "obb_colisao", L_obb_colisao }, { "mundo_para_tela", L_mundo_para_tela },
    { "vars_salvar", L_vars_salvar }, { "vars_ler", L_vars_ler },
    { "vars_mc_salvar", L_vars_mc_salvar }, { "vars_mc_ler", L_vars_mc_ler },
    { "fundo_camada", L_fundo_camada }, { "fundo_camada_ativa", L_fundo_camada_ativa },
    { "fundo_camadas_limpar", L_fundo_camadas_limpar },
    { "field_render", L_field_render }, { "letterbox", L_letterbox },
    { "spr_stats", L_spr_stats }, { "z_orcamento", L_z_orcamento },
    { "cull_esferas", L_cull_esferas },
    { NULL, NULL },
};

/* ------------------------------------------------------------------ abrir o Lua */

extern const luaL_Reg g_ApiLuta[]; /* script_luta.c */
extern void Script_Mundo(lua_State *L); /* script_mundo.c: ps2.ia (o bloco MV) */

static lua_State *Abrir(void)
{
    /* um Lua por vez (o do teste fecha antes do jogo abrir): a arena começa vazia */
    Arena_Iniciar(&s_arena, s_mem_lua, sizeof s_mem_lua);
    lua_State *L = lua_newstate(Alocar, &s_arena);
    if (!L) return NULL;
    /* só as bibliotecas que não mexem em arquivo nem no sistema */
    static const luaL_Reg libs[] = {
        { LUA_GNAME, luaopen_base }, { LUA_TABLIBNAME, luaopen_table }, { LUA_STRLIBNAME, luaopen_string },
        { LUA_MATHLIBNAME, luaopen_math }, { LUA_UTF8LIBNAME, luaopen_utf8 }, { LUA_COLIBNAME, luaopen_coroutine },
    };
    for (unsigned i = 0; i < sizeof libs / sizeof libs[0]; i++) {
        luaL_requiref(L, libs[i].name, libs[i].func, 1);
        lua_pop(L, 1);
    }
    luaL_newlib(L, API);
    luaL_setfuncs(L, g_ApiLuta, 0); /* os lutadores e os dados (item 55, script_luta.c) */
    Script_Mundo(L);
    lua_setglobal(L, "ps2");
#if defined(PS2_FITA_GRAVAR) || defined(PS2_FITA_REPETIR)
    /* a fita (item 49k): o math.random parte sempre da mesma semente, para a partida repetida ser a mesma */
    lua_getglobal(L, "math");
    lua_getfield(L, -1, "randomseed");
    lua_pushinteger(L, FITA_SEMENTE);
    if (lua_pcall(L, 1, 0, 0) != LUA_OK) lua_pop(L, 1);
    lua_pop(L, 1);
#endif
    /* o base abre dofile/loadfile, que leriam arquivos: fora */
    lua_pushnil(L);
    lua_setglobal(L, "dofile");
    lua_pushnil(L);
    lua_setglobal(L, "loadfile");
    return L;
}

/* chama a função global "nome" (se existir) com n argumentos já na pilha; 0 = erro (já registrado) */
/* DB5 (21/11/2026): o erro do Lua com a pilha de chamadas (quem chamou quem, com as linhas do jogo.lua) */
static int Rastro(lua_State *L)
{
    luaL_traceback(L, L, lua_tostring(L, 1), 1);
    return 1;
}

static int Chamar(const char *nome, int nargs)
{
    lua_getglobal(s_L, nome);
    if (!lua_isfunction(s_L, -1)) {
        lua_pop(s_L, 1 + nargs);
        return 1;
    }
    lua_insert(s_L, -1 - nargs);
    int base = lua_gettop(s_L) - nargs; /* a função; o tratador vai antes dela */
    lua_pushcfunction(s_L, Rastro);
    lua_insert(s_L, base);
    if (lua_pcall(s_L, nargs, 0, base) != LUA_OK) {
        if (s_log) s_log("PS2ENGINE:LUAJOGO FAIL erro em %s(): %.400s", nome, lua_tostring(s_L, -1));
        lua_pop(s_L, 1);
        lua_remove(s_L, base);
        s_rodando = 0;
        return 0;
    }
    lua_remove(s_L, base);
    return 1;
}

int Script_Iniciar(Mundo *m, ScriptLog log)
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
    return Chamar("iniciar", 0);
}

void Script_Quadro(int quadro, u32 botoes)
{
    s_quadro = quadro;
    s_botoes = botoes | s_robo_ultimo; /* DT-487: o que o robô apertou no quadro anterior chega ao ps2.botao */
    s_robo_ultimo = 0;
    if (!s_rodando) return;
    lua_pushinteger(s_L, quadro);
    Chamar("quadro", 1);
}

int Script_MemoriaKb(void) { return s_L ? lua_gc(s_L, LUA_GCCOUNT, 0) : 0; }

int Script_ColetarBytes(void)
{
    if (!s_L) return -1;
    lua_gc(s_L, LUA_GCCOLLECT, 0);
    return lua_gc(s_L, LUA_GCCOUNT, 0) * 1024 + lua_gc(s_L, LUA_GCCOUNTB, 0);
}
int Script_Rodando(void) { return s_rodando; }

/* ------------------------------------------------------------------ LUATEST */

static const char TESTE[] =
    "local function fib(n) if n < 2 then return n end return fib(n - 1) + fib(n - 2) end\n"
    "local t = {} for i = 1, 100 do t[i] = (i * 37) % 101 end table.sort(t)\n"
    "local ok, err = pcall(function() error('de proposito') end)\n"
    "local co = coroutine.wrap(function(a) local b = coroutine.yield(a + 1) return b * 2 end)\n"
    "local c1 = co(1) local c2 = co(10)\n"
    "local mok, merr = pcall(function() local g = {} for i = 1, 10000000 do g[i] = i end end)\n"
    "g = nil collectgarbage()\n"
    "return fib(20), t[1] + t[100] * 1000, string.format('%05.2f|%s', math.pi, ('ps2'):upper()),\n"
    "       ok, (err:find('de proposito') ~= nil), c1 + c2, utf8.len('a\\xc3\\xa7\\xc3\\xa3o'), io == nil and os == nil and dofile == nil,\n"
    "       (not mok) and tostring(merr):find('memory') ~= nil\n";

int Script_Teste(char *msg, int max)
{
    lua_State *L = Abrir();
    if (!L) {
        snprintf(msg, (size_t)max, "sem memoria para o Lua");
        return 0;
    }
    int ok = 0;
    if (luaL_loadbuffer(L, TESTE, sizeof TESTE - 1, "=luatest") != LUA_OK || lua_pcall(L, 0, 9, 0) != LUA_OK) {
        snprintf(msg, (size_t)max, "erro: %.150s", lua_tostring(L, -1));
    } else {
        long long fib = lua_tointeger(L, 1), ordem = lua_tointeger(L, 2), soma_co = lua_tointeger(L, 6), letras = lua_tointeger(L, 7);
        const char *s = lua_tostring(L, 3);
        int pegou = !lua_toboolean(L, 4) && lua_toboolean(L, 5), fechado = lua_toboolean(L, 8), sem_memoria = lua_toboolean(L, 9);
        /* t ordenado: (i*37)%101 para i=1..100 dá 1..100 sem repetir (101 é primo): o menor 1, o maior 100 */
        ok = fib == 6765 && ordem == 100001 && s && strcmp(s, "03.14|PS2") == 0 && pegou && soma_co == 22 && letras == 4 && fechado && sem_memoria;
        snprintf(msg, (size_t)max, "fib(20)=%lld ordem=%lld texto=%s erro_capturado=%d corrotina=%lld utf8=%lld sem_io_os=%d; %d KB; "
                 "memoria fixa de %d KB sem malloc (pico %d KB, o fim dela vira erro no Lua: %d)",
                 fib, ordem, s ? s : "?", pegou, soma_co, letras, fechado, lua_gc(L, LUA_GCCOUNT, 0), SCRIPT_MEMORIA / 1024,
                 (int)(s_arena.pico / 1024), sem_memoria);
    }
    lua_close(L);
    return ok;
}

/* LUAMUNDO (MV9): o ps2.veiculo e o ps2.transito pelo Lua (o trecho e a conferência estão no script_mundo.c) */
extern int Script_MundoConferir(lua_State *L, char *msg, int max);

/* ATOTEST (RV5): o ato de mentira (200 falas e uma função) entra e sai 10 vezes: a memória do Lua volta ao mesmo byte */
int Script_TesteAto(char *msg, int max)
{
    static const char ATO[] = "local falas = {} for i = 1, 200 do falas[i] = 'a fala numero ' .. i end\n"
                              "return { n = #falas, falas = falas, soma = function(a, b) return a + b end }\n";
    static const char RUIM[] = "return {{{";
    lua_State *L = Abrir();
    if (!L) {
        snprintf(msg, (size_t)max, "sem memoria para o Lua");
        return 0;
    }
    int erros = 0, base = 0, com_ato = 0, pior = 0;
    for (int troca = 0; troca <= 10; troca++) {
        int n = AtoRodar(L, ATO, (int)sizeof ATO - 1, "=atotest");
        int ok = n == 1 && lua_istable(L, -1);
        if (ok) {
            lua_getfield(L, -1, "n");
            ok = lua_tointeger(L, -1) == 200;
            lua_pop(L, 1);
        }
        erros += !ok;
        if (troca == 0) com_ato = lua_gc(L, LUA_GCCOUNT, 0) * 1024 + lua_gc(L, LUA_GCCOUNTB, 0);
        lua_settop(L, 0); /* o jogo largou a tabela do ato */
        lua_gc(L, LUA_GCCOLLECT, 0);
        int agora = lua_gc(L, LUA_GCCOUNT, 0) * 1024 + lua_gc(L, LUA_GCCOUNTB, 0);
        if (troca == 0) base = agora; /* a 1ª troca fixa o que o Lua guarda para sempre (os textos internos) */
        else if (agora - base > pior) pior = agora - base;
    }
    /* o ato com erro de sintaxe devolve nil e a mensagem, sem derrubar o jogo */
    int n_ruim = AtoRodar(L, RUIM, (int)sizeof RUIM - 1, "=atoruim");
    erros += n_ruim != 2 || !lua_isnil(L, -2) || !lua_isstring(L, -1);
    erros += pior != 0 || com_ato <= base;
    snprintf(msg, (size_t)max, "o ato de 200 falas ocupa %d bytes do Lua; 10 trocas depois sobram %d bytes a mais (0 = nada vazou); o ato com erro devolve nil e a mensagem", com_ato - base, pior);
    lua_close(L);
    return erros == 0;
}

int Script_TesteMundo(char *msg, int max)
{
    lua_State *L = Abrir();
    if (!L) {
        snprintf(msg, (size_t)max, "sem memoria para o Lua");
        return 0;
    }
    int ok = Script_MundoConferir(L, msg, max);
    lua_close(L);
    return ok;
}

int Script_Recarregar(const char *arq, char *msg, int max)
{
    int fd = open(arq, O_RDONLY);
    if (fd < 0) {
        snprintf(msg, (size_t)max, "nao achei %s", arq);
        return 0;
    }
    int tam = (int)lseek(fd, 0, SEEK_END);
    lseek(fd, 0, SEEK_SET);
    char *buf = tam > 0 && tam <= SCRIPT_MEMORIA / 2 ? (char *)malloc((size_t)tam) : 0;
    int lido = buf ? (int)read(fd, buf, (size_t)tam) : -1;
    close(fd);
    if (!buf || lido != tam) {
        free(buf);
        snprintf(msg, (size_t)max, "nao consegui ler %s (%d bytes)", arq, tam);
        return 0;
    }
    char nome[64];
    snprintf(nome, sizeof nome, "=%s", arq);
    /* primeiro só compila, no Lua que está rodando: com erro de sintaxe o jogo segue com o script de antes */
    if (s_L) {
        if (luaL_loadbuffer(s_L, buf, (size_t)tam, nome) != LUA_OK) {
            snprintf(msg, (size_t)max, "erro, o script de antes continua: %.200s", lua_tostring(s_L, -1));
            lua_pop(s_L, 1);
            free(buf);
            return 0;
        }
        lua_pop(s_L, 1);
        lua_close(s_L);
        s_L = 0;
    }
    s_rodando = 0;
    s_L = Abrir();
    if (!s_L) {
        free(buf);
        snprintf(msg, (size_t)max, "sem memoria para o Lua");
        return 0;
    }
    if (luaL_loadbuffer(s_L, buf, (size_t)tam, nome) != LUA_OK || lua_pcall(s_L, 0, 0, 0) != LUA_OK) {
        snprintf(msg, (size_t)max, "erro ao rodar (o script parou): %.200s", lua_tostring(s_L, -1));
        lua_pop(s_L, 1);
        free(buf);
        return 0;
    }
    free(buf);
    s_rodando = 1;
    if (!Chamar("iniciar", 0)) {
        snprintf(msg, (size_t)max, "erro no iniciar() (o script parou)");
        return 0;
    }
    snprintf(msg, (size_t)max, "recarregado %s (%d bytes)", arq, tam);
    return 1;
}

int Script_GlobalInteiro(const char *nome, int *valor)
{
    if (!s_L) return 0;
    lua_getglobal(s_L, nome);
    int ok = lua_isinteger(s_L, -1);
    if (ok) *valor = (int)lua_tointeger(s_L, -1);
    lua_pop(s_L, 1);
    return ok;
}

void Script_Parar(void)
{
    if (s_L) lua_close(s_L);
    s_L = 0;
    s_rodando = 0;
}

int Script_Comecar(int continuar, const char *dados, int n)
{
    if (!s_L || !s_rodando) return 0;
    const char *nome = continuar ? "continuar" : "novo_jogo";
    lua_getglobal(s_L, nome);
    int existe = lua_isfunction(s_L, -1);
    lua_pop(s_L, 1);
    if (!existe) return 0;
    if (continuar) {
        /* 08/11 (savever.c): o texto sem o cabeçalho e a versão do jogo que gravou (0 = save de antes da versão) */
        int versao = 0, ini = dados && n > 0 ? Save_Ler(dados, n, &versao) : 0;
        lua_pushlstring(s_L, dados ? dados + ini : "", dados && n > ini ? (size_t)(n - ini) : 0);
        lua_pushinteger(s_L, versao);
    }
    return Chamar(nome, continuar ? 2 : 0) ? 1 : -1;
}

int Script_EntrarSala(const char *nome)
{
    if (!s_L || !s_rodando) return 0;
    lua_getglobal(s_L, "entrar_sala");
    int existe = lua_isfunction(s_L, -1);
    lua_pop(s_L, 1);
    if (!existe) return 0;
    lua_pushstring(s_L, nome);
    return Chamar("entrar_sala", 1) ? 1 : -1;
}

int Script_CenaSala(const char *nome)
{
    if (!s_L || !s_rodando) return 0;
    lua_getglobal(s_L, "cena_sala");
    int existe = lua_isfunction(s_L, -1);
    lua_pop(s_L, 1);
    if (!existe) return 0;
    lua_pushstring(s_L, nome);
    return Chamar("cena_sala", 1) ? 1 : -1;
}

int Script_SpawnsSala(const char *nome)
{
    if (!s_L || !s_rodando) return 0;
    lua_getglobal(s_L, "spawns_sala");
    int existe = lua_isfunction(s_L, -1);
    lua_pop(s_L, 1);
    if (!existe) return 0;
    lua_pushstring(s_L, nome);
    return Chamar("spawns_sala", 1) ? 1 : -1;
}

int Script_EventoEntidade(int id, const char *evento, int valor)
{
    if (!s_L || !s_rodando) return 0;
    lua_getglobal(s_L, "entidade_evento");
    int existe = lua_isfunction(s_L, -1);
    lua_pop(s_L, 1);
    if (!existe) return 0;
    lua_pushinteger(s_L, id + 1);
    lua_pushstring(s_L, evento);
    lua_pushinteger(s_L, valor);
    return Chamar("entidade_evento", 3) ? 1 : -1;
}

int Script_CreditosFim(void)
{
    if (!s_L || !s_rodando) return 0;
    lua_getglobal(s_L, "creditos_fim");
    int existe = lua_isfunction(s_L, -1);
    lua_pop(s_L, 1);
    if (!existe) return 0;
    return Chamar("creditos_fim", 0) ? 1 : -1;
}

int Script_CinematicaFim(const char *nome)
{
    if (!s_L || !s_rodando) return 0;
    lua_getglobal(s_L, "cinematica_fim");
    int existe = lua_isfunction(s_L, -1);
    lua_pop(s_L, 1);
    if (!existe) return 0;
    lua_pushstring(s_L, nome);
    return Chamar("cinematica_fim", 1) ? 1 : -1;
}

int Script_DialogoFim(int n, int escolha)
{
    if (!s_L || !s_rodando) return 0;
    lua_getglobal(s_L, "dialogo_fim");
    int existe = lua_isfunction(s_L, -1);
    lua_pop(s_L, 1);
    if (!existe) return 0;
    lua_pushinteger(s_L, n);
    lua_pushinteger(s_L, escolha);
    return Chamar("dialogo_fim", 2) ? 1 : -1;
}

int Script_OnlineComecar(unsigned int semente, int id, int lider)
{
    if (!s_L || !s_rodando) return 0;
    lua_pushinteger(s_L, (lua_Integer)(semente & 0x7FFFFFFF));
    lua_pushinteger(s_L, id);
    lua_pushinteger(s_L, lider);
    return Chamar("online_comecar", 3) ? 1 : -1;
}

int Script_OnlineEvento(int quem, int tipo, const int *v)
{
    if (!s_L || !s_rodando) return 0;
    lua_pushinteger(s_L, quem);
    lua_pushinteger(s_L, tipo);
    for (int k = 0; k < 4; k++) lua_pushinteger(s_L, v[k]);
    return Chamar("online_evento", 6) ? 1 : -1;
}

int Script_OnlineFrase(int quem, int n, const char *texto)
{
    if (!s_L || !s_rodando) return 0;
    lua_pushinteger(s_L, quem);
    lua_pushinteger(s_L, n);
    lua_pushstring(s_L, texto);
    return Chamar("online_frase", 3) ? 1 : -1;
}

int Script_OnlineItem(int quem, int n, int qtd)
{
    if (!s_L || !s_rodando) return 0;
    lua_pushinteger(s_L, quem);
    lua_pushinteger(s_L, n);
    lua_pushinteger(s_L, qtd);
    return Chamar("online_item", 3) ? 1 : -1;
}

int Script_OnlineLider(int id)
{
    if (!s_L || !s_rodando) return 0;
    lua_pushinteger(s_L, id);
    return Chamar("online_lider", 1) ? 1 : -1;
}
