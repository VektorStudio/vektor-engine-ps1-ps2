"""HL3: a geometria de um mapa do Half-Life 2 do Xbox em OBJ, separada por material, recortada por área.

Cada face (o polígono das arestas) vira um leque de triângulos. A UV sai do texinfo (u = (s·p + s.w) / largura da
textura, o mesmo para t), a posição pelo tools/hl2/eixos.py (Y para cima, metros). A orientação de cada face é
conferida pela normal do plano dela, que no Xbox é sempre a frente (medido: o campo "lado" não vira a face); a face sai
anti-horária vista da frente, como o OBJ comum ("eixo": "y_cima").

Ficam fora, e entram no relatório com a contagem: os materiais de ferramenta (tools/...), as faces de céu, nodraw,
gatilho, hint e skip (pelas flags do texinfo) e os deslocamentos de terreno (o lump 26; ainda não convertidos).

As entidades de pincel (portas, vidros, func_brush) entram com a origem delas; o recorte por área usa as folhas do mundo
(as faces do mundo) e o centro da caixa (as entidades).

A luz: tools/hl2/luz.py assa a luz do mapa nos vértices (a cor vai no "v x y z r g b" do OBJ, byte do GS / 255).

Uso: python tools/hl2/mapa.py <mapa> [área ...]   (sem área: a área do info_player_start principal)
Saída: 03_CONVERTIDO/mapas/<mapa>/area_<n>/mapa.obj, mapa.mtl, relatorio.json
"""
from __future__ import annotations

import json
import sys
from collections import defaultdict
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import config, eixos, luz
from tools.hl2.bsp import Bsp

PARAMETROS = Path(__file__).with_name("hl2_parametros.json")

# as flags de superfície do texinfo (bspflags.h público)
SURF_SKY2D, SURF_SKY, SURF_TRIGGER, SURF_NODRAW, SURF_HINT, SURF_SKIP = 0x2, 0x4, 0x40, 0x80, 0x100, 0x200
FORA = SURF_SKY2D | SURF_SKY | SURF_TRIGGER | SURF_NODRAW | SURF_HINT | SURF_SKIP


def _sub(a, b):
    return (a[0] - b[0], a[1] - b[1], a[2] - b[2])


def _cruz(a, b):
    return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])


def _ponto(a, b):
    return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]


# (21/11, HL13) o material sem textura convertida não sai branco: cada caso ganha uma textura própria do porte, feita
# aqui (nada da Valve). A tela de TV e de monitor (o _rt_camera, a câmera ao vivo do Xbox) fica escura com a marca
# "tela_de_video": no PS2 ela mostra o laço curto do Breen (decisão do usuário, 21/11). A janela-portal vira vidro
# escuro; a água, a cor lisa da água (sem reflexo, regra 12); o resto, preto.
RESERVAS = {
    "tela": ((18, 22, 26, 255), "tela_de_video"),
    "janela": ((10, 12, 16, 170), "vidro_escuro"),
    "agua": ((38, 52, 48, 210), "agua_sem_reflexo"),
    "preto": ((0, 0, 0, 255), "preto"),
}


def _reserva(material: str, info: dict) -> str:
    m = material.lower()
    if info.get("estado") == "alvo_de_render":
        return "tela"
    if "windowportal" in m:
        return "janela"
    if "water" in m:
        return "agua"
    return "preto"


def _textura_de_reserva(tipo: str) -> str:
    from PIL import Image

    destino = config.CONVERTIDO / "texturas" / "porte" / f"reserva_{tipo}.png"
    if not destino.exists():
        destino.parent.mkdir(parents=True, exist_ok=True)
        Image.new("RGBA", (8, 8), RESERVAS[tipo][0]).save(destino)
    return destino.as_posix()


def grade_do_deslocamento(base: list[tuple], disp: dict, dverts: list) -> tuple[list[list[tuple]], list[list[tuple]]]:
    """(os pontos, os pontos da base) da grade n x n de um deslocamento (n = 2^potência + 1). Os 4 cantos da face de
    base começam no canto mais perto do "início" gravado; a linha i corre do canto 0 ao 1 e a coluna j do 0 ao 3 (a
    documentação pública do formato); o ponto é a base mais a direção x a distância do vértice do lump 33."""
    if len(base) != 4:
        raise ValueError(f"deslocamento na face {disp['face']} com {len(base)} cantos (precisa de 4)")
    k0 = min(range(4), key=lambda k: sum((base[k][i] - disp["inicio"][i]) ** 2 for i in range(3)))
    c = base[k0:] + base[:k0]
    n = (1 << disp["potencia"]) + 1

    def lerp(a, b, t):
        return tuple(a[i] + (b[i] - a[i]) * t for i in range(len(a)))
    pts, bases = [], []
    for i in range(n):
        a, b = lerp(c[0], c[1], i / (n - 1)), lerp(c[3], c[2], i / (n - 1))
        linha, linha_b = [], []
        for j in range(n):
            p = lerp(a, b, j / (n - 1))
            direcao, dist, _alfa = dverts[disp["vertice0"] + i * n + j]
            linha.append(tuple(p[q] + direcao[q] * dist for q in range(3)))
            linha_b.append(p)
        pts.append(linha)
        bases.append(linha_b)
    return pts, bases


def area_inicial(bsp: Bsp) -> int:
    inicios = [e for e in bsp.entidades_lista() if e.get("classname") == "info_player_start"]
    principal = next((e for e in inicios if int(e.get("spawnflags", "0")) & 1), inicios[0] if inicios else None)
    if principal is None:
        raise ValueError(f"{bsp.nome}: sem info_player_start")
    p = tuple(float(x) for x in principal["origin"].split())
    return bsp.folhas()[bsp.folha_do_ponto(p)]["area"]


def _assar_reflexos(vmts, por_material, mat_json) -> dict[str, str]:
    """O reflexo do cubemap assado (tools/hl2/reflexo.py): uma textura por textura de base, com a média ponderada pelos
    triângulos dos materiais que a usam. Devolve {textura: png assado}."""
    from PIL import Image

    from tools.hl2 import reflexo
    from tools.hl2.texturas import xtf_para_png

    cache: dict = {}
    soma: dict[str, list] = {}
    for material, polis in por_material.items():
        info = mat_json.get(material, {})
        textura = info.get("textura")
        if not textura or info.get("estado") != "convertido":
            continue
        cores = [c for _, _, cs in polis for c in cs]
        luz = sum(sum(c) for c in cores) / (3 * 128.0 * max(1, len(cores)))  # 1,0 = a luz neutra do GS
        r = reflexo.contribuicao(vmts, material, luz, cache)
        if r is None:
            continue
        peso = sum(len(pts) - 2 for pts, _, _ in polis)
        s = soma.setdefault(textura, [0.0, 0.0, 0.0, 0, r[1], r[2]])
        for k in range(3):
            s[k] += r[0][k] * peso
        s[3] += peso
    saida = {}
    for textura, (r, g, b, peso, origem, caminho) in soma.items():
        cor = (r / peso, g / peso, b / peso)
        base_png = config.CONVERTIDO / "texturas" / f"{textura}.png"
        mascara = None
        if origem == "alfa_da_base":
            mascara = Image.open(base_png).convert("RGBA").getchannel("A")
        elif origem in ("alfa_do_relevo", "mascara") and caminho:
            png = config.CONVERTIDO / "texturas" / f"{caminho}.png"
            if not png.exists():
                xtf = vmts.achar(f"materials/{caminho}.xtf")
                if xtf is None:
                    continue
                xtf_para_png(xtf, png)
            im = Image.open(png).convert("RGBA")
            mascara = im.getchannel("A") if origem == "alfa_do_relevo" else im.convert("L")
        destino = config.CONVERTIDO / "texturas_reflexo" / f"{textura}.png"
        reflexo.assar(base_png, mascara, cor, destino)
        saida[textura] = destino.as_posix()
    return saida


def exportar(nome: str, areas: set[int] | None = None, deslocar: dict[int, tuple] | None = None,
             esconder: tuple[str, ...] = (), sufixo: str = "", erro_luz: int | None = None) -> dict:
    """deslocar: {área: (dx, dy, dz)} em polegadas, para levar uma área para outro lugar do mapa (o vagão isolado para o
    lugar do trem); esconder: os nomes (targetname) das entidades de pincel que ficam fora; sufixo: o fim da pasta;
    erro_luz: o limite da luz por vértice no lugar do hl2_parametros.json (mais alto = menos cortes nas faces; a
    redução (b) da esteira)."""
    deslocar = deslocar or {}
    bsp = Bsp.abrir(config.ARQUIVOS / "disco" / "maps" / f"{nome}.bsp")
    if not areas:
        areas = {area_inicial(bsp)}
    faces, verts, arestas, surf = bsp.faces(), bsp.vertices(), bsp.arestas(), bsp.surfedges()
    texinfos, texdatas, planos, modelos = bsp.texinfos(), bsp.texdatas(), bsp.planos(), bsp.modelos()
    areas_face = bsp.areas_das_faces()
    folhas = bsp.folhas()

    # as faces escolhidas: as do mundo nas áreas pedidas e as das entidades de pincel com o centro nelas
    escolhidas: list[tuple[int, tuple[float, float, float], tuple]] = []
    mundo = modelos[0]
    for f in range(mundo["prim_face"], mundo["prim_face"] + mundo["n_faces"]):
        comuns = areas_face.get(f, set()) & areas
        if comuns:
            escolhidas.append((f, (0.0, 0.0, 0.0), deslocar.get(min(comuns), (0.0, 0.0, 0.0))))
    # (HL13) a face de deslocamento não está na lista de faces das folhas: a área dela é a do ponto do meio da grade,
    # 4 polegadas acima da superfície (o ponto do "início" pode cair fora do mapa, na área 0)
    planos_ = bsp.planos()
    dverts_ = None
    for k, disp in enumerate(bsp.deslocamentos()):
        f = disp["face"]
        if not mundo["prim_face"] <= f < mundo["prim_face"] + mundo["n_faces"]:
            continue
        if dverts_ is None:
            dverts_ = bsp.vertices_de_deslocamento()
        base = []
        for q in range(faces[f]["prim_aresta"], faces[f]["prim_aresta"] + faces[f]["n_arestas"]):
            e = surf[q]
            base.append(verts[arestas[e][0] if e >= 0 else arestas[-e][1]])
        grade, _ = grade_do_deslocamento(base, disp, dverts_)
        meio_g = grade[len(grade) // 2][len(grade) // 2]
        nrm = planos_[faces[f]["plano"]][:3]
        area = folhas[bsp.folha_do_ponto(tuple(meio_g[i] + nrm[i] * 4 for i in range(3)))]["area"]
        if area in areas:
            escolhidas.append((f, (0.0, 0.0, 0.0), deslocar.get(area, (0.0, 0.0, 0.0))))
    entidades_usadas = 0
    for e in bsp.entidades_lista():
        m = e.get("model", "")
        if not m.startswith("*"):
            continue
        mod = modelos[int(m[1:])]
        origem = tuple(float(x) for x in e.get("origin", "0 0 0").split())
        centro = tuple((mod["min"][i] + mod["max"][i]) / 2 + origem[i] for i in range(3))
        area_ent = folhas[bsp.folha_do_ponto(centro)]["area"]
        if area_ent not in areas or e.get("targetname") in esconder:
            continue
        entidades_usadas += 1
        d = deslocar.get(area_ent, (0.0, 0.0, 0.0))
        escolhidas.extend((f, origem, d) for f in range(mod["prim_face"], mod["prim_face"] + mod["n_faces"]))

    parametros = json.loads(PARAMETROS.read_text(encoding="utf-8"))
    par_luz = parametros["luz"]
    par_reflexo = parametros.get("reflexo", {})
    ganho = tuple(par_luz.get("ganho_rgb", (1.0, 1.0, 1.0)))
    com_luz = par_luz["modo"] == "vertice"
    luz_mapa = luz.LuzDoMapa(bsp) if com_luz else None
    por_material: dict[str, list[tuple[list, list, list]]] = defaultdict(list)
    fora = defaultdict(int)
    faces_sem_luz = 0
    dispinfos = dverts = None
    deslocamentos_feitos = 0
    para_soldar: list[tuple[list, list, tuple]] = []
    for f, origem, desl in escolhidas:
        face = faces[f]
        ti = texinfos[face["texinfo"]] if face["texinfo"] >= 0 else None
        if ti is None:
            fora["sem_texinfo"] += 1
            continue
        td = texdatas[ti["texdata"]]
        material = td["material"]
        if ti["flags"] & FORA:
            fora["flags_ceu_nodraw_gatilho"] += 1
            continue
        if material.startswith("tools/"):
            fora["material_de_ferramenta"] += 1
            continue
        pts = []
        for k in range(face["prim_aresta"], face["prim_aresta"] + face["n_arestas"]):
            e = surf[k]
            v = arestas[e][0] if e >= 0 else arestas[-e][1]
            p = verts[v]
            pts.append((p[0] + origem[0], p[1] + origem[1], p[2] + origem[2]))
        if len(pts) < 3:
            fora["degenerada"] += 1
            continue
        # a frente da face é a normal do plano (medido em 20/11 na d1_trainstation_01: os vértices de todas as faces do
        # mundo giram no sentido horário em volta dela; virar pelo campo "lado" deixava uma parede inteira de costas;
        # pela normal do plano, o vagão aparece inteiro com o recorte ligado)
        normal = planos[face["plano"]][:3]
        if face["dispinfo"] >= 0:
            # (HL13, 21/11) o deslocamento de terreno: a grade da face de base, cada célula um quadrado com a luz tirada
            # do bloco da face pela coordenada de luz dos cantos da base, interpolada pela grade (a luz como as faces)
            if dispinfos is None:
                dispinfos, dverts = bsp.deslocamentos(), bsp.vertices_de_deslocamento()
            grade, bases = grade_do_deslocamento(pts, dispinfos[face["dispinfo"]], dverts)
            s, t = ti["s"], ti["t"]
            w, h = max(1, td["largura"]), max(1, td["altura"])
            n = len(grade)
            if com_luz and face["luz_ofs"] >= 0:
                ls, lt, mn = ti["lm_s"], ti["lm_t"], face["luz_min"]
                bloco = luz_mapa.bloco(face)
                cor = [[luz.amostra(bloco, _ponto(ls[:3], _sub(b, origem)) + ls[3] - mn[0],
                                    _ponto(lt[:3], _sub(b, origem)) + lt[3] - mn[1]) for b in linha] for linha in bases]
            else:
                faces_sem_luz += 1
                cor = [[luz.NEUTRA] * n for _ in range(n)]
            for i in range(n - 1):
                for j in range(n - 1):
                    idx = [(i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)]
                    qp = [grade[a][b] for a, b in idx]
                    qb = [bases[a][b] for a, b in idx]
                    qc = [cor[a][b] for a, b in idx]
                    if _ponto(_cruz(_sub(qb[1], qb[0]), _sub(qb[2], qb[0])), normal) < 0:
                        qp.reverse(); qb.reverse(); qc.reverse()
                    # a textura pelo ponto da base, como no Source (o barranco não estica a textura)
                    uvs = [((_ponto(s[:3], b) + s[3]) / w, (_ponto(t[:3], b) + t[3]) / h) for b in qb]
                    qp = [(q[0] + desl[0], q[1] + desl[1], q[2] + desl[2]) for q in qp]
                    por_material[material].append((qp, uvs, qc))
            deslocamentos_feitos += 1
            continue
        # a orientação pelo plano: o leque tem de sair anti-horário visto da frente
        soma = (0.0, 0.0, 0.0)
        for i in range(1, len(pts) - 1):
            c = _cruz(_sub(pts[i], pts[0]), _sub(pts[i + 1], pts[0]))
            soma = (soma[0] + c[0], soma[1] + c[1], soma[2] + c[2])
        if _ponto(soma, normal) < 0:
            pts.reverse()
        if com_luz and face["luz_ofs"] >= 0:
            # o luxel é medido no ponto do mapa (sem a origem da entidade de pincel)
            ls, lt, mn = ti["lm_s"], ti["lm_t"], face["luz_min"]
            uv_luz = [(_ponto(ls[:3], _sub(p, origem)) + ls[3] - mn[0], _ponto(lt[:3], _sub(p, origem)) + lt[3] - mn[1])
                      for p in pts]
            partes = luz.pedacos(pts, uv_luz, luz_mapa.bloco(face), erro_luz or par_luz["erro_maximo_tons"])
        else:
            faces_sem_luz += 1
            partes = [(pts, [luz.NEUTRA] * len(pts))]
        s, t = ti["s"], ti["t"]
        w, h = max(1, td["largura"]), max(1, td["altura"])
        for pp, cores in partes:
            uvs = [((_ponto(s[:3], p) + s[3]) / w, (_ponto(t[:3], p) + t[3]) / h) for p in pp]
            # o deslocamento da área vem depois da UV e da luz (as duas são medidas no lugar original)
            pp = [(q[0] + desl[0], q[1] + desl[1], q[2] + desl[2]) for q in pp]
            por_material[material].append((pp, uvs, cores))
            if com_luz and face["luz_ofs"] >= 0:
                para_soldar.append((pp, cores, normal))
    # a emenda entre faces vizinhas da mesma parede (21/11): a média das cores no mesmo ponto
    soldados = luz.soldar(para_soldar) if par_luz.get("soldar", True) else 0

    # (21/11) os cartazes, as placas e as manchas (os info_overlay do lump 45): um quadrado um pouco à frente da face,
    # com a luz da face de baixo e a transparência da textura. Só os das faces escolhidas.
    face_escolhida = {f: (origem, desl) for f, origem, desl in escolhidas}
    materiais_overlay: set[str] = set()
    n_overlays = 0
    for ov in (bsp.overlays() if parametros.get("overlays", {}).get("exportar", True) else []):
        base_f = next((f for f in ov["faces"] if f in face_escolhida), None)
        if base_f is None or ov["texinfo"] < 0:
            continue
        origem, desl = face_escolhida[base_f]
        material = texdatas[texinfos[ov["texinfo"]]["texdata"]]["material"]
        n, bu = ov["normal"], ov["base_u"]
        bv = _cruz(n, bu)
        frente = parametros.get("overlays", {}).get("afastar_polegadas", 0.25)
        pts = [tuple(ov["origem"][j] + bu[j] * x + bv[j] * y + n[j] * frente for j in range(3)) for x, y in ov["cantos"]]
        (u0, u1), (v0, v1) = ov["u"], ov["v"]
        uvs = [(u0, v0), (u0, v1), (u1, v1), (u1, v0)]
        if _ponto(_cruz(_sub(pts[1], pts[0]), _sub(pts[2], pts[0])), n) < 0:
            pts.reverse()
            uvs.reverse()
        face = faces[base_f]
        ti = texinfos[face["texinfo"]]
        if com_luz and face["luz_ofs"] >= 0:
            ls, lt, mn = ti["lm_s"], ti["lm_t"], face["luz_min"]
            bloco = luz_mapa.bloco(face)
            cores = [luz.amostra(bloco, _ponto(ls[:3], _sub(p, origem)) + ls[3] - mn[0],
                                 _ponto(lt[:3], _sub(p, origem)) + lt[3] - mn[1]) for p in pts]
        else:
            cores = [luz.NEUTRA] * 4
        pts = [(q[0] + desl[0], q[1] + desl[1], q[2] + desl[2]) for q in pts]
        por_material[material].append((pts, uvs, cores))
        materiais_overlay.add(material)
        n_overlays += 1

    pasta = config.CONVERTIDO / "mapas" / nome / ("area_" + "_".join(str(a) for a in sorted(areas)) + sufixo)
    pasta.mkdir(parents=True, exist_ok=True)
    mat_json = json.loads((config.MANIFESTO / f"materiais_{nome}.json").read_text(encoding="utf-8"))["materiais"]
    linhas = [f"# {nome}, áreas {sorted(areas)} (Half-Life 2 Xbox, tools/hl2/mapa.py): Y para cima, metros", "mtllib mapa.mtl"]
    from tools.hl2.texturas import Materiais, extrair_pacote_do_mapa
    vmts = Materiais(extrair_pacote_do_mapa(bsp))
    assadas = _assar_reflexos(vmts, por_material, mat_json) if par_reflexo.get("assar") else {}
    mtl = []
    nv = 0
    triangulos = 0
    contagem = {}
    transparentes = []
    reservas: dict[str, str] = {}
    for material, polis in sorted(por_material.items()):
        info = mat_json.get(material, {})
        textura = info.get("textura")
        nome_mtl = material.replace("/", "__")
        mtl.append(f"newmtl {nome_mtl}")
        if textura and info.get("estado") == "convertido":
            png = (config.CONVERTIDO / "texturas" / f"{textura}.png").as_posix()
            mtl.append(f"map_Kd {assadas.get(textura, png)}")
            # o vidro ($translucent) e o recorte ($alphatest): a transparência da própria textura
            if vmts.transparencia(material) or material in materiais_overlay:
                mtl.append(f"map_d {png}")
                transparentes.append(material)
        else:
            tipo = _reserva(material, info)
            png = _textura_de_reserva(tipo)
            mtl.append(f"map_Kd {png}")
            if RESERVAS[tipo][0][3] < 255:
                mtl.append(f"map_d {png}")
                transparentes.append(material)
            reservas[material] = RESERVAS[tipo][1]
        mtl.append("")
        linhas.append(f"g {nome_mtl}")
        linhas.append(f"usemtl {nome_mtl}")
        n_tri = 0
        for pts, uvs, cores in polis:
            pts, uvs, cores = luz.melhor_diagonal(pts, uvs, cores)
            for p, c in zip(pts, cores):
                x, y, z = eixos.ponto(*p)
                # a cor do vértice: o byte do GS / 255 (0,5 = a luz neutra, 1,0 = o dobro)
                c = luz.com_ganho(c, ganho)
                linhas.append(f"v {x:.4f} {y:.4f} {z:.4f} {c[0] / 255:.4f} {c[1] / 255:.4f} {c[2] / 255:.4f}")
            for u, v in uvs:
                linhas.append(f"vt {u:.4f} {1.0 - v:.4f}")
            for i in range(1, len(pts) - 1):
                a, b, c = nv + 1, nv + i + 1, nv + i + 2
                linhas.append(f"f {a}/{a} {b}/{b} {c}/{c}")
                n_tri += 1
            nv += len(pts)
        contagem[material] = n_tri
        triangulos += n_tri
    (pasta / "mapa.obj").write_text("\n".join(linhas) + "\n", encoding="utf-8")
    (pasta / "mapa.mtl").write_text("\n".join(mtl) + "\n", encoding="utf-8")
    relatorio = {
        "mapa": nome, "areas": sorted(areas), "faces_escolhidas": len(escolhidas), "entidades_de_pincel": entidades_usadas,
        "triangulos": triangulos, "vertices": nv, "materiais": len(contagem), "fora": dict(fora),
        "deslocamentos_de_terreno": deslocamentos_feitos,
        "luz": {**{k: v for k, v in par_luz.items() if not k.startswith("_")}, "faces_sem_luz": faces_sem_luz,
                "pontos_soldados": soldados},
        "overlays": n_overlays,
        "transparentes": transparentes,
        "materiais_de_reserva": reservas,
        "triangulos_por_material": dict(sorted(contagem.items(), key=lambda kv: -kv[1])),
    }
    (pasta / "relatorio.json").write_text(json.dumps(relatorio, indent=1, ensure_ascii=False), encoding="utf-8")
    return relatorio


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    if len(argv) < 2:
        print(__doc__)
        return 2
    areas = {int(a) for a in argv[2:]} or None
    r = exportar(argv[1], areas)
    resumo = {k: v for k, v in r.items() if k != "triangulos_por_material"}
    print(json.dumps(resumo, indent=1, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
