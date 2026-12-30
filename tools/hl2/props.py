"""HL3: os props de um mapa do Half-Life 2 do Xbox no lugar, com o material de cada malha, num OBJ por recorte de área.

Entram os props estáticos (o lump "sprp") e as entidades com modelo .mdl (prop_dynamic, prop_physics e afins; os NPCs
ficam fora, entram pelo HL6). A área de cada um é a da folha da origem dele. A posição sai da matriz dos ângulos do
Source (o AngleMatrix público: guinada em Z, arfagem em Y, rolagem em X) mais a origem, e depois pelo tools/hl2/eixos.py.

O material de cada malha vem do .mdl (tools/hl2/mdl.py, ler_mdl): a textura pela pele escolhida, achada nas pastas do
modelo; a textura de base do VMT vira PNG como as do mapa. O vidro ($translucent) e o recorte ($alphatest) saem no MTL com
o "map_d" (a transparência da própria textura).

A luz dos props ainda não é assada: a cor do vértice sai neutra (o byte 128 do GS). O Source acende o prop pela luz da
folha (os cubos de ambiente), que ainda não foi lida no Xbox.

Uso: python tools/hl2/props.py <mapa> [área ...]
Saída: 03_CONVERTIDO/mapas/<mapa>/area_<n>/props.obj, props.mtl, props_relatorio.json
"""
from __future__ import annotations

import json
import math
import struct
import sys
from collections import Counter, defaultdict
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import config, eixos, luz, mapa, mdl
from tools.hl2.bsp import Bsp
from tools.hl2.texturas import Materiais, extrair_pacote_do_mapa, xtf_para_png

CLASSES_FORA = ("npc_", "info_", "env_", "light")
# o giro em Z entre o espaço dos vértices do .vvd e o do prop: 0 (medido em 20/11 pela planta do vagão: com 0 os bancos e
# os bagageiros correm ao longo das paredes, como na foto do Xbox; com 90 ou -90 eles caem no corredor)
GIRO_DO_MODELO = 0.0


def matriz(arfagem: float, guinada: float, rolagem: float) -> list[list[float]]:
    p, y, r = (math.radians(a) for a in (arfagem, guinada, rolagem))
    sp, cp, sy, cy, sr, cr = math.sin(p), math.cos(p), math.sin(y), math.cos(y), math.sin(r), math.cos(r)
    return [
        [cp * cy, sr * sp * cy - cr * sy, cr * sp * cy + sr * sy],
        [cp * sy, sr * sp * sy + cr * cy, cr * sp * sy - sr * cy],
        [-sp, sr * cp, cr * cp],
    ]


def aplicar(m, origem, p):
    return tuple(m[i][0] * p[0] + m[i][1] * p[1] + m[i][2] * p[2] + origem[i] for i in range(3))


# o halo das lâmpadas: o raio para uma luz de brilho 450 (a das 4 do vagão), a distância abaixo da lâmpada e o lado da
# textura (um degradê redondo feito aqui, não da Valve); pontos de partida, a conferir pela foto do Xbox
HALO_RAIO_POL, HALO_BRILHO_REF, HALO_ABAIXO_POL, HALO_LADO_PX = 40.0, 450.0, 1.0, 64


def _textura_do_halo() -> str:
    from PIL import Image

    destino = config.CONVERTIDO / "texturas" / "porte" / "halo.png"
    if not destino.exists():
        destino.parent.mkdir(parents=True, exist_ok=True)
        im = Image.new("RGBA", (HALO_LADO_PX, HALO_LADO_PX))
        meio = (HALO_LADO_PX - 1) / 2
        for y in range(HALO_LADO_PX):
            for x in range(HALO_LADO_PX):
                d = min(1.0, math.hypot(x - meio, y - meio) / meio)
                a = int(round(255 * (1 - d) ** 2))
                im.putpixel((x, y), (255, 255, 255, a))
        im.save(destino)
    return destino.as_posix()


def _area(bsp: Bsp, folhas, o) -> int:
    """A área da origem; a origem que cai no sólido (a área 0, como a luminária presa no teto do vagão, z = 150) é
    procurada 16 polegadas abaixo e acima."""
    for dz in (0, -16, 16):
        a = folhas[bsp.folha_do_ponto((o[0], o[1], o[2] + dz))]["area"]
        if a:
            return a
    return 0


def luzes_do_mapa(bsp: Bsp, areas: set[int]) -> list[dict]:
    """As luzes pontuais (light, light_spot) das áreas: a posição, a cor (0 a 1) e o brilho do "_light"."""
    folhas = bsp.folhas()
    saida = []
    for e in bsp.entidades_lista():
        if e.get("classname") not in ("light", "light_spot") or "origin" not in e:
            continue
        o = tuple(float(x) for x in e["origin"].split())
        if _area(bsp, folhas, o) not in areas:
            continue
        v = [float(x) for x in e.get("_light", "255 255 255 200").split()]
        saida.append({"origem": o, "cor": tuple(c / 255.0 for c in v[:3]), "brilho": v[3] if len(v) > 3 else 200.0})
    return saida


def props_do_mapa(bsp: Bsp, areas: set[int]) -> list[dict]:
    folhas = bsp.folhas()
    saida = []
    for p in bsp.props_estaticos_lista():
        a = _area(bsp, folhas, p["origem"])
        if a in areas:
            saida.append({"modelo": p["modelo"], "origem": tuple(p["origem"]), "angulos": tuple(p["angulos"]),
                          "pele": p.get("pele", 0), "fonte": "prop_estatico", "area": a, "nome": None})
    for e in bsp.entidades_lista():
        m = e.get("model", "")
        if not m.lower().endswith(".mdl") or "origin" not in e or e.get("classname", "").startswith(CLASSES_FORA):
            continue
        o = tuple(float(x) for x in e["origin"].split())
        a = _area(bsp, folhas, o)
        if a not in areas:
            continue
        ang = tuple(float(x) for x in e.get("angles", "0 0 0").split())
        saida.append({"modelo": m, "origem": o, "angulos": ang, "pele": int(e.get("skin", "0") or 0),
                      "fonte": e["classname"], "area": a, "nome": e.get("targetname")})
    return saida


def _material(materiais: Materiais, modelo: mdl.Mdl, textura: str) -> str | None:
    for pasta in modelo.pastas:
        rel = (pasta.replace("\\", "/").strip("/") + "/" + textura).lower()
        if materiais.achar(f"materials/{rel}.vmt"):
            return rel
    return None


_LODS: dict[str, list[int]] = {}


def lod_do_modelo(nome_mdl: str, modo: str | int = 0) -> int:
    """O LOD do .xbox.vtx para o modo pedido: 0; "primeiro_menor" (o primeiro com menos triângulos que o LOD 0, a regra
    12 dos props secundários); "menor" (o de menos triângulos, sem o LOD de sombra, que tem a distância negativa)."""
    if modo in (0, "0"):
        return 0
    if nome_mdl not in _LODS:
        try:
            _n, malhas = mdl.ler_vtx((config.ARQUIVOS / "zip0_xbox" / "models" / f"{nome_mdl}.xbox.vtx").read_bytes())
        except (OSError, ValueError, struct.error):
            _LODS[nome_mdl] = [0]
            return 0
        tri: dict[int, int] = defaultdict(int)
        dist: dict[int, float] = {}
        for m in malhas:
            if m.modelo == 0:
                tri[m.lod] += len(m.triangulos)
                dist[m.lod] = m.distancia
        validos = [l for l in sorted(tri) if l == 0 or dist[l] >= 0]
        _LODS[nome_mdl] = [tri[l] for l in validos]
    contas = _LODS[nome_mdl]
    if modo == "primeiro_menor":
        return next((l for l, t in enumerate(contas) if t < contas[0]), 0)
    if modo == "menor":
        return min(range(len(contas)), key=lambda l: (contas[l], -l))
    raise ValueError(f"modo de LOD {modo}")


def exportar(nome: str, areas: set[int] | None = None, deslocar: dict[int, tuple] | None = None,
             esconder: tuple[str, ...] = (), sufixo: str = "", lod: str | int = 0) -> dict:
    """deslocar, esconder e sufixo: como no mapa.exportar (o prop, a luz e o halo andam com a área deles). lod: o LOD
    de cada modelo (lod_do_modelo: 0, "primeiro_menor" ou "menor"; a redução (b) da esteira)."""
    deslocar = deslocar or {}
    bsp = Bsp.abrir(config.ARQUIVOS / "disco" / "maps" / f"{nome}.bsp")
    if not areas:
        areas = {mapa.area_inicial(bsp)}
    materiais = Materiais(extrair_pacote_do_mapa(bsp))
    lista = [p for p in props_do_mapa(bsp, areas) if p.get("nome") not in esconder]
    folhas = bsp.folhas()
    par_luz = json.loads(mapa.PARAMETROS.read_text(encoding="utf-8"))["luz"]
    par_props = par_luz.get("props", {})
    ganho = par_luz.get("ganho_rgb", (1.0, 1.0, 1.0))
    # a cor neutra do GS com o mesmo ajuste de cor do mapa (o prop sem cubo de luz)
    neutra = luz.com_ganho(luz.NEUTRA, ganho)
    cache: dict[tuple[str, int], tuple] = {}
    por_material: dict[str, list] = defaultdict(list)
    problemas: Counter = Counter()
    transparencia: dict[str, str | None] = {}
    texturas: dict[str, str | None] = {}
    tri_por_modelo: Counter = Counter()
    autoiluminados: set[str] = set()
    for p in lista:
        nome_mdl = p["modelo"].replace("\\", "/").lower().removeprefix("models/").removesuffix(".mdl")
        chave = (nome_mdl, p["pele"])
        if chave not in cache:
            try:
                try:
                    cache[chave] = mdl.malha_com_materiais(nome_mdl, lod_do_modelo(nome_mdl, lod), p["pele"])
                except IndexError:
                    # o LOD menor de um modelo com a tabela de fixups do .vvd (a lista de vértices muda por LOD e o
                    # deslocamento de cada malha nela ainda não foi decifrado): fica o LOD 0, anotado
                    cache[chave] = mdl.malha_com_materiais(nome_mdl, 0, p["pele"])
                    problemas[f"{nome_mdl}: o LOD menor com fixups não decifrado, ficou o LOD 0"] += 1
            except (OSError, ValueError, struct.error) as erro:
                cache[chave] = None
                problemas[f"{nome_mdl}: {erro}"] += 1
        if cache[chave] is None:
            continue
        modelo, malhas = cache[chave]
        # a luz do prop: o cubo da folha da origem (a mesma procura acima e abaixo das luminárias presas no teto)
        cubo = None
        if par_props.get("modo") == "cubo_da_folha":
            for dz in (0, -16, 16):
                f = folhas[bsp.folha_do_ponto((p["origem"][0], p["origem"][1], p["origem"][2] + dz))]
                if f["area"]:
                    cubo = f["cubo"]
                    break
        a = p["angulos"]
        m = matriz(a[0], a[1] + GIRO_DO_MODELO, a[2])
        for textura, tris in malhas.items():
            material = _material(materiais, modelo, textura)
            if material is None:
                problemas[f"{nome_mdl}: sem o VMT de {textura}"] += 1
                material = "sem_material/" + textura.lower()
            if material not in texturas:
                base, _shader = materiais.textura_de_base(material)
                png = None
                if base:
                    xtf = materiais.achar(f"materials/{base}.xtf") or materiais.achar(f"materials/{base}.vtf")
                    if xtf:
                        destino = config.CONVERTIDO / "texturas" / f"{base}.png"
                        if not destino.exists():
                            xtf_para_png(xtf, destino)
                        png = destino.as_posix()
                texturas[material] = png
                transparencia[material] = materiais.transparencia(material)
                if materiais.chaves(material).get("$selfillum", "0") not in ("0", ""):
                    autoiluminados.add(material)
            for cantos in tris:
                tri = []
                for pos, uv, normal in cantos:
                    if material in autoiluminados:
                        cor = luz.NEUTRA  # a lâmpada ($selfillum) brilha sozinha: a textura como está
                    elif cubo is not None:
                        n = aplicar(m, (0.0, 0.0, 0.0), normal)
                        cor = luz.com_ganho(luz.pelo_cubo(cubo, n, par_props["escala"], par_props["z_trocado"]), ganho)
                    else:
                        cor = neutra
                    q = aplicar(m, p["origem"], pos)
                    d = deslocar.get(p["area"], (0.0, 0.0, 0.0))
                    tri.append(((q[0] + d[0], q[1] + d[1], q[2] + d[2]), uv, cor))
                por_material[material].append(tri)
            tri_por_modelo[nome_mdl] += len(tris)

    pasta = config.CONVERTIDO / "mapas" / nome / ("area_" + "_".join(str(a) for a in sorted(areas)) + sufixo)
    pasta.mkdir(parents=True, exist_ok=True)
    linhas = [f"# props de {nome}, áreas {sorted(areas)} (tools/hl2/props.py): Y para cima, metros", "mtllib props.mtl"]
    mtl = []
    nv = 0
    for material, tris in sorted(por_material.items()):
        nome_mtl = "prop__" + material.replace("/", "__")
        mtl.append(f"newmtl {nome_mtl}")
        if texturas.get(material):
            mtl.append(f"map_Kd {texturas[material]}")
            if transparencia.get(material):
                mtl.append(f"map_d {texturas[material]}")
        mtl.append("")
        linhas += [f"g {nome_mtl}", f"usemtl {nome_mtl}"]
        for cantos in tris:
            for pos, (u, v), cor in cantos:
                x, y, z = eixos.ponto(*pos)
                linhas.append(f"v {x:.4f} {y:.4f} {z:.4f} {cor[0] / 255:.4f} {cor[1] / 255:.4f} {cor[2] / 255:.4f}")
                linhas.append(f"vt {u:.5f} {1.0 - v:.5f}")
            # no modelo do Source a frente do triângulo é a do sentido horário (medido em 21/11: a normal do .vvd fica do
            # lado horário em todas as faces do traincar_seats001 e do traincar_rack001 e em 3.227 de 3.232 do police);
            # o OBJ quer a frente anti-horária: a ordem vai invertida
            a, b, c = eixos.triangulo(nv + 1, nv + 3, nv + 2)
            linhas.append(f"f {a}/{a} {b}/{b} {c}/{c}")
            nv += 3
    # o halo de cada lâmpada: um quadrado virado para baixo logo abaixo dela, com o brilho redondo somado ao que está
    # atrás (a mistura aditiva do GS); a cor e o tamanho vêm da luz pontual que fica a até 40 polegadas da lâmpada
    lampadas = [p for p in lista for mat in autoiluminados if p["modelo"].replace("\\", "/").lower().removeprefix("models/").removesuffix(".mdl") in mat]
    halos = []
    for l in luzes_do_mapa(bsp, areas):
        perto = [p for p in lampadas if math.dist(p["origem"], l["origem"]) < 40]
        if perto:
            lamp = min(perto, key=lambda p: math.dist(p["origem"], l["origem"]))
            d = deslocar.get(lamp["area"], (0.0, 0.0, 0.0))
            halos.append(((lamp["origem"][0] + d[0], lamp["origem"][1] + d[1], lamp["origem"][2] + d[2]), l))
    if halos:
        png = _textura_do_halo()
        mtl += ["newmtl halo__aditivo", "# a mistura aditiva no GS (fonte x alfa + destino)", f"map_Kd {png}", f"map_d {png}", ""]
        linhas += ["g halo__aditivo", "usemtl halo__aditivo"]
        for (ox, oy, oz), l in halos:
            r = HALO_RAIO_POL * l["brilho"] / HALO_BRILHO_REF
            z = oz - HALO_ABAIXO_POL
            c = tuple(min(255, int(round(128 * k))) for k in l["cor"])
            # os cantos em sentido horário vistos de cima: a frente do quadrado olha para baixo
            cantos = [((ox - r, oy - r, z), (0, 0)), ((ox - r, oy + r, z), (0, 1)), ((ox + r, oy + r, z), (1, 1)), ((ox + r, oy - r, z), (1, 0))]
            for pos, (u, v) in cantos:
                x, y, zz = eixos.ponto(*pos)
                linhas.append(f"v {x:.4f} {y:.4f} {zz:.4f} {c[0] / 255:.4f} {c[1] / 255:.4f} {c[2] / 255:.4f}")
                linhas.append(f"vt {u:.4f} {v:.4f}")
            for a, b, cc in ((1, 2, 3), (1, 3, 4)):
                linhas.append(f"f {nv + a}/{nv + a} {nv + b}/{nv + b} {nv + cc}/{nv + cc}")
            nv += 4
    (pasta / "props.obj").write_text("\n".join(linhas) + "\n", encoding="utf-8")
    (pasta / "props.mtl").write_text("\n".join(mtl) + "\n", encoding="utf-8")
    relatorio = {
        "mapa": nome, "areas": sorted(areas), "props": len(lista), "modelos": len({k[0] for k in cache}),
        "triangulos": sum(tri_por_modelo.values()), "materiais": len(por_material),
        "transparentes": sorted(k for k, v in transparencia.items() if v),
        "por_fonte": dict(Counter(p["fonte"] for p in lista)),
        "triangulos_por_modelo": dict(tri_por_modelo.most_common()),
        "problemas": dict(problemas),
        "autoiluminados": sorted(autoiluminados), "halos": len(halos),
    }
    (pasta / "props_relatorio.json").write_text(json.dumps(relatorio, indent=1, ensure_ascii=False), encoding="utf-8")
    return relatorio


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    if len(argv) < 2:
        print(__doc__)
        return 2
    r = exportar(argv[1], {int(a) for a in argv[2:]} or None)
    print(json.dumps({k: v for k, v in r.items() if k != "triangulos_por_modelo"}, indent=1, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
