"""HL14: os olhos dos personagens (decisão do usuário, 21/11): piscam de vez em quando e seguem o jogador; a boca fica
parada.

Decifrado em 21/11/2026 no male_07.mdl do Xbox (as estruturas públicas do .mdl do PC, compactadas):
  - o modelo (44 bytes) guarda os globos oculares empacotados em +32 (contagem e deslocamento relativo ao modelo);
  - o globo (108 bytes, 172 no PC; o segundo começa com o osso 6 e o centro do outro olho): o nome, o osso (+4), o centro no espaço do osso (+8), o z da íris (+20), o raio
    (+24), o "cima" (+28) e a "frente" (+40) no espaço do osso, a textura do globo (+52) e a da íris (+56, o índice na
    lista de texturas do modelo: grn_pupil_r no olho direito do male_07), a escala da íris (+60, 1/tamanho em
    polegadas), um contador (+64), os flexes da pálpebra de cima (3 x u16 em +68: baixar, neutro, subir) e de baixo
    (+74), os alvos deles (6 floats em +80) e o flex da pálpebra de cima e o de baixo (u16, u16 em +104);
  - o nome de cada flex (0x7C no cabeçalho, 4 bytes cada); o controle do rosto (0x80, 20 bytes);
  - a malha guarda os flexes em +16 (contagem e deslocamento relativo à malha); o flex tem 32 bytes: o flex do nome,
    os 4 alvos (o peso sobe do 1º ao 2º, fica em 1 até o 3º e desce até o 4º), os vértices (contagem e deslocamento
    relativo ao flex) e o par; o vértice animado tem 16 bytes como no PC: o vértice na malha (u16), a velocidade e o
    lado (u8, u8), o deslocamento e o da normal (3 float16 cada).
A pálpebra de cima do Source tem duas chaves: a de baixar (alvos -11, -10, -0,16, 0,17) e a de subir (0,17, 0,26, 10,
11); o neutro (0,17) é a malha como está. Piscar é a chave de baixar com peso 1 (conferido na foto do HL14).

Para o PS2 sai, por personagem, o pacote dos olhos (03_CONVERTIDO/olhos/<modelo>.json):
  - piscar: os vértices e os deslocamentos (polegadas, espaço do modelo) das pálpebras fechadas; a engine soma o
    deslocamento com o peso do piscar antes do esqueleto (são de 30 a 80 vértices);
  - olhar: por olho, o osso, o centro, o raio, a escala da íris, a textura da íris e os vértices do globo; a engine
    refaz a UV desses vértices a cada quadro pela direção do alvo (o jogador): u = 0,5 + (p - centro)·direita x
    escala, v = 0,5 - (p - centro)·cima x escala, com a textura em CLAMP (a borda branca da íris vira o branco do olho).
"""
from __future__ import annotations

import json
import math
import struct
import sys
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import config, mdl
from tools.hl2.sequencias import meio

TAM_GLOBO, TAM_FLEX, TAM_VERT_ANIM = 108, 32, 16


def _texto(d: bytes, o: int) -> str:
    return d[o:d.index(b"\0", o)].decode("latin-1")


def nomes_flex(d: bytes) -> list[str]:
    n, o = mdl._empacotado(d, 0x7C, 0)
    return [_texto(d, o + k * 4 + struct.unpack_from("<i", d, o + k * 4)[0]) for k in range(n)]


def _modelo0(d: bytes) -> int:
    o_partes = mdl._empacotado(d, 0x6C, 0)[1]
    return mdl._empacotado(d, o_partes + 8, o_partes)[1]


def globos(d: bytes) -> list[dict]:
    m = mdl.ler_mdl(d)
    ossos = mdl.ler_ossos(d)
    o_mod = _modelo0(d)
    n, o0 = mdl._empacotado(d, o_mod + 32, o_mod)
    saida = []
    for k in range(n):
        o = o0 + k * TAM_GLOBO
        osso = struct.unpack_from("<i", d, o + 4)[0]
        centro = struct.unpack_from("<3f", d, o + 8)
        z_iris, raio = struct.unpack_from("<ff", d, o + 20)
        cima = struct.unpack_from("<3f", d, o + 28)
        frente = struct.unpack_from("<3f", d, o + 40)
        tex_globo, tex_iris, escala = struct.unpack_from("<iif", d, o + 52)
        sup = struct.unpack_from("<3H", d, o + 68)
        inf = struct.unpack_from("<3H", d, o + 74)
        alvos = struct.unpack_from("<6f", d, o + 80)
        p_sup, p_inf = struct.unpack_from("<HH", d, o + 104)
        if not 0 <= osso < len(ossos) or not 0 < raio < 5:
            raise ValueError(f"globo {k} em 0x{o:X}: osso {osso}, raio {raio}")
        saida.append({"osso": ossos[osso].nome, "osso_indice": osso, "centro_pol": [round(v, 4) for v in centro],
                      "z_iris": round(z_iris, 4), "raio_pol": round(raio, 4), "cima": [round(v, 5) for v in cima],
                      "frente": [round(v, 5) for v in frente],
                      "textura_iris": m.texturas[tex_iris] if 0 <= tex_iris < len(m.texturas) else None,
                      "escala_iris": round(escala, 4), "flex_palpebra_cima": p_sup, "flex_palpebra_baixo": p_inf,
                      "flexes_cima": list(sup), "flexes_baixo": list(inf), "alvos_cima": [round(v, 4) for v in alvos[:3]],
                      "alvos_baixo": [round(v, 4) for v in alvos[3:]]})
    return saida


def flexes_das_malhas(d: bytes, vvd: mdl.Vvd) -> list[dict]:
    """Todos os flexes das malhas do modelo 0 de cada parte, com os vértices já no índice do .vvd (LOD 0)."""
    m = mdl.ler_mdl(d)
    ordem = vvd.ordem_do_lod(0)
    o_partes = mdl._empacotado(d, 0x6C, 0)[1]
    saida = []
    for p, modelos in enumerate(m.partes):
        if not modelos:
            continue
        o_p = o_partes + p * mdl.TAM_PARTE_MDL
        o_mod = mdl._empacotado(d, o_p + 8, o_p)[1]
        o_malhas = o_mod + struct.unpack_from("<i", d, o_mod + 12)[0]
        mod = modelos[0]
        for k, mm in enumerate(mod.malhas):
            o_me = o_malhas + k * mdl.TAM_MALHA_MDL
            n, o0 = mdl._empacotado(d, o_me + 16, o_me)
            for j in range(n):
                o = o0 + j * TAM_FLEX
                desc, t0, t1, t2, t3, nv, ov, par = struct.unpack_from("<i4fiii", d, o)
                verts = []
                for i in range(nv):
                    a = o + ov + i * TAM_VERT_ANIM
                    idx = struct.unpack_from("<H", d, a)[0]
                    if idx >= mm.vertices:
                        raise ValueError(f"flex {j} da malha {k}: vértice {idx} de {mm.vertices}")
                    delta = [meio(h) for h in struct.unpack_from("<3H", d, a + 4)]
                    verts.append((ordem[mod.base + mm.deslocamento + idx], delta))
                saida.append({"flex": desc, "alvos": (t0, t1, t2, t3), "malha": k, "parte": p, "vertices": verts})
    return saida


def peso(alvos, valor: float) -> float:
    t0, t1, t2, t3 = alvos
    if valor <= t0 or valor >= t3:
        return 0.0
    if valor < t1:
        return (valor - t0) / (t1 - t0)
    if valor > t2:
        return (t3 - valor) / (t3 - t2)
    return 1.0


def piscar(d: bytes, vvd: mdl.Vvd, gl: list[dict] | None = None) -> dict[int, list[float]]:
    """{vértice do .vvd: deslocamento} das pálpebras de cima fechadas: as chaves de cada flex de pálpebra de cima no
    valor do "baixar" (o primeiro alvo da pálpebra)."""
    gl = gl if gl is not None else globos(d)
    deltas: dict[int, list[float]] = {}
    for fx in flexes_das_malhas(d, vvd):
        for g in gl:
            if fx["flex"] != g["flex_palpebra_cima"]:
                continue
            w = peso(fx["alvos"], g["alvos_cima"][0])
            if w <= 0:
                continue
            for v, dl in fx["vertices"]:
                acc = deltas.setdefault(v, [0.0, 0.0, 0.0])
                for i in range(3):
                    acc[i] += w * dl[i]
    return deltas


def vertices_dos_globos(modelo: str, d: bytes, vvd: mdl.Vvd) -> dict[str, list[int]]:
    """Os vértices das malhas cujo material é o globo de cada olho (eyeball_l, eyeball_r)."""
    m = mdl.ler_mdl(d)
    ordem = vvd.ordem_do_lod(0)
    saida: dict[str, list[int]] = {}
    for modelos in m.partes:
        if not modelos:
            continue
        mod = modelos[0]
        for mm in mod.malhas:
            tex = m.texturas[m.peles[0][mm.material]].lower()
            if "eyeball" in tex:
                saida.setdefault(tex, []).extend(ordem[mod.base + mm.deslocamento + i] for i in range(mm.vertices))
    return saida


def centro_no_modelo(d: bytes, g: dict) -> list[float]:
    """O centro do globo no espaço do modelo, na pose de descanso (pela inversa da pose-para-osso do osso dele)."""
    m = mdl.ler_ossos(d)[g["osso_indice"]].pose_para_osso
    r = [[m[0], m[1], m[2]], [m[4], m[5], m[6]], [m[8], m[9], m[10]]]
    t = [m[3], m[7], m[11]]
    q = g["centro_pol"]
    return [sum(r[k][i] * (q[k] - t[k]) for k in range(3)) for i in range(3)]


def globo_de_cada_malha(d: bytes, vvd: mdl.Vvd, gl: list[dict], vg: dict[str, list[int]]) -> dict[str, int]:
    """{material do globo: índice do globo}: o globo de centro mais perto da média dos vértices da malha. (O sinal do
    centro no espaço do osso não diz o lado: no male_07 o globo 0 é o olho direito, de íris grn_pupil_r, com z > 0.)"""
    centros = [centro_no_modelo(d, g) for g in gl]
    saida = {}
    for tex, vs in vg.items():
        if not vs:
            continue
        media = [sum(vvd.posicoes[v][i] for v in vs) / len(vs) for i in range(3)]
        saida[tex] = min(range(len(gl)), key=lambda k: math.dist(media, centros[k]))
    return saida


def uv_da_iris(p, centro, direita, cima, escala: float) -> tuple[float, float]:
    """A UV de um vértice do globo: a íris projetada pela direção do olhar (a mesma conta da engine)."""
    dx = [p[i] - centro[i] for i in range(3)]
    return (0.5 + sum(dx[i] * direita[i] for i in range(3)) * escala,
            0.5 - sum(dx[i] * cima[i] for i in range(3)) * escala)


def eixos_do_olhar(centro, alvo, cima_cabeca, frente_cabeca, max_graus: float = 30.0):
    """(frente, direita, cima) do olho olhando para `alvo`, preso a max_graus da frente da cabeça (o olho não vira
    para trás)."""
    def norm(v):
        n = math.sqrt(sum(x * x for x in v)) or 1.0
        return [x / n for x in v]

    def cruz(a, b):
        return [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]]
    f = norm([alvo[i] - centro[i] for i in range(3)])
    fc = norm(frente_cabeca)
    cosang = max(-1.0, min(1.0, sum(f[i] * fc[i] for i in range(3))))
    if math.degrees(math.acos(cosang)) > max_graus:
        eixo = norm(cruz(fc, f))
        a = math.radians(max_graus)
        perp = cruz(eixo, fc)
        f = norm([fc[i] * math.cos(a) + perp[i] * math.sin(a) for i in range(3)])
    r = norm(cruz(f, cima_cabeca))
    u = cruz(r, f)
    return f, r, u


def converter(modelo: str) -> dict:
    pasta = config.ARQUIVOS / "zip0_xbox" / "models"
    d = (pasta / f"{modelo}.mdl").read_bytes()
    vvd = mdl.Vvd.ler((pasta / f"{modelo}.vvd").read_bytes())
    gl = globos(d)
    nomes = nomes_flex(d)
    fechar = piscar(d, vvd, gl)
    vg = vertices_dos_globos(modelo, d, vvd)
    de_quem = globo_de_cada_malha(d, vvd, gl, vg)
    olhos = []
    for k, g in enumerate(gl):
        mats = sorted(t for t, i in de_quem.items() if i == k)
        g = dict(g, nome_flex_palpebra=nomes[g["flex_palpebra_cima"]] if g["flex_palpebra_cima"] < len(nomes) else None,
                 materiais=mats, vertices=sorted({v for t in mats for v in vg[t]}))
        olhos.append(g)
    saida = {"modelo": modelo, "olhos": olhos,
             "piscar": {"vertices": sorted(fechar), "deslocamento_pol": [[round(v, 4) for v in fechar[k]] for k in sorted(fechar)],
                        "fechar_s": 0.06, "aberto_s": 0.1, "intervalo_s": [2.0, 6.0]},
             "olhar": {"max_graus": 30, "alvo": "o jogador (o olho dele), como o olhar das cenas .xcd"},
             "_leia": "tools/hl2/olhos.py. O piscar: soma deslocamento_pol x peso (0 a 1) nos vértices antes do "
                      "esqueleto. O olhar: a UV dos vértices de cada globo refeita por quadro (uv_da_iris)."}
    destino = config.CONVERTIDO / "olhos" / f"{modelo}.json"
    destino.parent.mkdir(parents=True, exist_ok=True)
    destino.write_text(json.dumps(saida, ensure_ascii=False, indent=0), encoding="utf-8")
    return {"modelo": modelo, "olhos": len(olhos), "vertices_globo": [len(o["vertices"]) for o in olhos],
            "vertices_piscar": len(fechar), "destino": destino.as_posix()}


def _png_da_textura(m: mdl.Mdl, nome: str) -> Path | None:
    """O PNG de uma textura do modelo pelas pastas dele (a íris não tem VMT próprio no modelo)."""
    from tools.hl2.texturas import xtf_para_png
    base = config.ARQUIVOS / "zip0_xbox" / "materials"
    for pasta in m.pastas:
        xtf = base / pasta.replace("\\", "/") / f"{nome}.xtf"
        achado = xtf if xtf.exists() else next((q for q in xtf.parent.glob("*.xtf") if q.stem.lower() == nome.lower()), None) if xtf.parent.exists() else None
        if achado:
            destino = config.CONVERTIDO / "texturas" / pasta.replace("\\", "/").lower() / f"{nome.lower()}.png"
            if not destino.exists():
                xtf_para_png(achado, destino)
            return destino
    return None


def foto_rosto(modelo: str, arq_anim: str, nome_anim: str, estados: list[tuple[str, float, str]]) -> list:
    """As fotos do rosto na simulação do PS2: cada estado é (rótulo, piscar 0-1, alvo: "frente", "esquerda",
    "direita" ou "cima"). Devolve as imagens (PIL)."""
    import numpy as np

    from tools.hl2 import eixos, simulacao, skin
    pasta = config.ARQUIVOS / "zip0_xbox" / "models"
    d = (pasta / f"{modelo}.mdl").read_bytes()
    m = mdl.ler_mdl(d)
    vvd = mdl.Vvd.ler((pasta / f"{modelo}.vvd").read_bytes())
    gl = globos(d)
    fechar = piscar(d, vvd, gl)
    de_quem = globo_de_cada_malha(d, vvd, gl, vertices_dos_globos(modelo, d, vvd))
    par = json.loads((Path(__file__).with_name("hl2_parametros.json")).read_text(encoding="utf-8"))["animacao_npc"]
    cache: dict = {}
    imagens = []
    for rotulo, w, para in estados:
        r = skin.posar(modelo, arq_anim, nome_anim, 0, 0, par["juntar_ossos"], par["ossos_por_vertice"],
                       {v: tuple(x * w for x in dl) for v, dl in fechar.items()})
        mundo = r["mundo"]

        def no_mundo(b, p, rot_so=False):
            mt = mundo[b]
            return [sum(mt[i][k] * p[k] for k in range(3)) + (0.0 if rot_so else mt[i][3]) for i in range(3)]
        centros = [no_mundo(g["osso_indice"], g["centro_pol"]) for g in gl]
        cima = no_mundo(gl[0]["osso_indice"], gl[0]["cima"], True)
        meio_olhos = [sum(c[i] for c in centros) / len(centros) for i in range(3)]
        # a frente do rosto: do osso da cabeça até o meio dos olhos, sem a parte do "cima" (o eixo "frente" do globo
        # aponta para trás da cabeça no male_07; o sinal não é confiável)
        cab = [mundo[gl[0]["osso_indice"]][i][3] for i in range(3)]
        fr = [meio_olhos[i] - cab[i] for i in range(3)]
        k = sum(fr[i] * cima[i] for i in range(3))
        fr = [fr[i] - k * cima[i] for i in range(3)]
        nf = math.sqrt(sum(x * x for x in fr))
        frente = [x / nf for x in fr]
        direita_cab = [frente[1] * cima[2] - frente[2] * cima[1], frente[2] * cima[0] - frente[0] * cima[2],
                       frente[0] * cima[1] - frente[1] * cima[0]]
        olho_cam = [meio_olhos[i] + frente[i] * 14.0 - cima[i] * 0.5 for i in range(3)]  # 14 pol (0,36 m) à frente
        desvio = {"frente": (0, 0), "esquerda": (-40, 0), "direita": (40, 0), "cima": (0, 30)}[para]
        alvo_olhar = [olho_cam[i] + direita_cab[i] * desvio[0] + cima[i] * desvio[1] for i in range(3)]
        cam = simulacao.Camera(eixos.ponto(*olho_cam), eixos.ponto(*[meio_olhos[i] - cima[i] * 0.5 for i in range(3)]))
        q = simulacao.Quadro()
        for tex, tris in r["tris"].items():
            pos = np.array([[eixos.ponto(*p) for p, _uv in t] for t in tris], dtype=np.float64)
            uv = np.array([[uv for _p, uv in t] for t in tris], dtype=np.float32)
            globo = de_quem.get(tex.lower())
            if globo is not None:
                g = gl[globo]
                f, dr, up = eixos_do_olhar(centros[globo], alvo_olhar, cima, frente)
                uv = np.array([[uv_da_iris(p, centros[globo], dr, up, g["escala_iris"]) for p, _uv in t] for t in tris],
                              dtype=np.float32).clip(0.001, 0.999)
                png = _png_da_textura(m, g["textura_iris"])
            else:
                png = skin._textura_do_modelo(modelo, tex)
            if png is None:
                continue
            textura = simulacao.textura_ps2(png, 8, cache=cache)
            n = np.cross(pos[:, 1] - pos[:, 0], pos[:, 2] - pos[:, 0])
            n /= np.linalg.norm(n, axis=1, keepdims=True) + 1e-9
            cor = simulacao.luz_simples(np.repeat(-n[:, None, :], 3, axis=1), direcao=(0.3, 0.5, 0.8))
            q.triangulos(cam, pos[:, ::-1], uv[:, ::-1], textura, cor[:, ::-1])
        imagens.append(q.salvar(config.CONFERENCIA / "hl14" / f"_olhos_{modelo.split('/')[-1]}_{rotulo}.png", rotulo))
    return imagens


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    if len(argv) < 2:
        print(__doc__)
        return 2
    for m in argv[1:]:
        print(json.dumps(converter(m), ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
