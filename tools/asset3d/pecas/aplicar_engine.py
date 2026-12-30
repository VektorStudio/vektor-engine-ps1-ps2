"""Aplica as mudanças do fumante (filtro bilinear do jogador; ps2.particula, ps2.particulas_gravidade, ps2.osso_ponto)
num src da engine de PS2, respeitando o fim de linha (CRLF ou LF) de cada arquivo."""
import sys, os
SRC = sys.argv[1]

def trocar(nome, pares):
    p = os.path.join(SRC, nome)
    raw = open(p, encoding="utf8", newline="").read()
    eol = "\r\n" if "\r\n" in raw else "\n"
    s = raw
    for velho, novo in pares:
        v, n = velho.replace("\n", eol), novo.replace("\n", eol)
        if n in s:
            continue  # já aplicado
        assert s.count(v) == 1, f"{nome}: trecho não achado (ou repetido): {velho[:60]!r}"
        s = s.replace(v, n)
    open(p, "w", encoding="utf8", newline="").write(s)
    print("ok", nome, "EOL", "CRLF" if eol == "\r\n" else "LF")

FILTRO = """
/* (o fumante, 04/11) o prefixo do jogador com o filtro bilinear: o TEX0 dado e o TEX1 linear (a textura do personagem
 * não fica em blocos de pixel); com o recorte, o teste de alfa também. Depois do jogador, s_volta_filtro volta ao
 * sem filtro (o resto do mundo segue como era). */
#ifdef PS2_DESENHO_VU1
static qword_t s_volta_filtro[2] __attribute__((aligned(16)));
static const qword_t *PrefixoFiltro(qword_t pre[4], const qword_t *tex0, int recorte, int *n)
{
    pre[0].dw[0] = GIF_SET_TAG(recorte ? 3 : 2, 0, 0, 0, GIF_FLG_PACKED, 1);
    pre[0].dw[1] = GIF_REG_AD;
    pre[1] = tex0[1];
    pre[2].dw[0] = GS_SET_TEX1(0, 0, 1, 1, 0, 0, 0);
    pre[2].dw[1] = GS_REG_TEX1;
    if (recorte) {
        pre[3].dw[0] = GS_SET_TEST(1, 5, 0x40, 0, 0, 0, 1, 2);
        pre[3].dw[1] = GS_REG_TEST_1;
    }
    *n = recorte ? 4 : 3;
    s_volta_filtro[0].dw[0] = GIF_SET_TAG(1, 1, 0, 0, GIF_FLG_PACKED, 1);
    s_volta_filtro[0].dw[1] = GIF_REG_AD;
    s_volta_filtro[1].dw[0] = GS_SET_TEX1(0, 0, 0, 0, 0, 0, 0);
    s_volta_filtro[1].dw[1] = GS_REG_TEX1;
    return pre;
}
#endif
"""
REC_FIM = """    pre[2].dw[0] = GS_SET_TEST(1, 5, 0x40, 0, 0, 0, 1, 2);
    pre[2].dw[1] = GS_REG_TEST_1;
    return pre;
}
#endif
"""
trocar("mundo.c", [
    (REC_FIM, REC_FIM + FILTRO),
    ("""    static qword_t jpre_rec[3] __attribute__((aligned(16)));
    const qword_t *jpre = s_jped.com_textura ? (s_jped.recorte ? PrefixoRecorte(jpre_rec, s_jped.tex0) : s_jped.tex0) : 0;
    int jpre_n = s_jped.com_textura ? (s_jped.recorte ? 3 : 2) : 0;""",
     """    static qword_t jpre_rec[4] __attribute__((aligned(16)));
    int jpre_n = 0;
    const qword_t *jpre = s_jped.com_textura ? PrefixoFiltro(jpre_rec, s_jped.tex0, s_jped.recorte, &jpre_n) : 0;"""),
    ("""    Vu1_Cel(0);
    /* os atores animados pela VU1 (item 49f)""",
     """    if (s_jped.com_textura && (skin_vu || vu_jog)) Vu1_Direto(s_volta_filtro, 2); /* o mundo volta ao sem filtro */
    Vu1_Cel(0);
    /* os atores animados pela VU1 (item 49f)"""),
])
trocar("personagem.c", [("int Personagem_SkinVu(void) {", """/* (o fumante, 04/11) a junta do osso b no mundo: a matriz do quadro, o giro do corpo e os pés do jogador (base). 0 = não
 * tem o osso */
int Personagem_OssoMundo(const Personagem *p, int b, const float pe[3], float out[3])
{
    if (!Personagem_Importado() || b < 0 || b >= g_PersIa.ossos) return 0;
    float l[3];
    Ponto(b, g_PersIa.junta + b * 3, l);
    float cy = cosf(p->yaw), sy = sinf(p->yaw);
    out[0] = pe[0] + l[0] * cy + l[2] * sy;
    out[1] = pe[1] + l[1];
    out[2] = pe[2] - l[0] * sy + l[2] * cy;
    return 1;
}

int Personagem_SkinVu(void) {""")])
trocar("personagem.h", [("int Personagem_SkinVu(void);", "int Personagem_SkinVu(void);\n/* A junta do osso b no mundo (pe = os pés do jogador). 0 = não tem o osso. */\nint Personagem_OssoMundo(const Personagem *p, int b, const float pe[3], float out[3]);")])
trocar("script.c", [
    ("""/* agua(x, z, largura, profundidade, nivel [, amplitude, r, g, b]): um lago com ondas""", """/* (o fumante, 04/11) particula(x, y, z, vx, vy, vz, vida, tamanho, r, g, b): uma partícula só, com a velocidade dada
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
    float pe[3] = { s_m->jog.x, s_m->jog.y, s_m->jog.z }, o[3];
    if (!Personagem_OssoMundo(&s_m->pers, (int)luaL_checkinteger(L, 1), pe, o)) return 0;
    lua_pushnumber(L, o[0]);
    lua_pushnumber(L, o[1]);
    lua_pushnumber(L, o[2]);
    return 3;
}

/* agua(x, z, largura, profundidade, nivel [, amplitude, r, g, b]): um lago com ondas"""),
    ('{ "particulas", L_particulas },', '{ "particulas", L_particulas }, { "particula", L_particula }, { "particulas_gravidade", L_particulas_gravidade }, { "osso_ponto", L_osso_ponto },'),
])
