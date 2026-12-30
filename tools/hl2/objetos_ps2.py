"""A cena convertida vira objetos do Studio do PS2 (a primeira ISO de teste do porte, 21/11/2026).

O caminho mais curto até o emulador (o plano da equipe, docs/ps2/HL2_PLANO_EQUIPE.md): em vez de um formato novo, cada
material da cena (o mapa.obj e o props.obj do tools/hl2) vira um objeto da Produção IA no projeto de teste
(assets/ia/<nome>/objeto.json, malha.obj e textura.png), e o build normal do Studio leva tudo ao pacote do disco. A cor
de cada vértice (a luz assada) vai no malha.obj (v x y z r g b), em metros e com Y para cima ("eixo": "y_cima"), já no
lugar do mundo: o jogo.lua põe cada objeto em (0, 0, 0).

Os cortes da primeira ISO (os números saem no resumo):
- só os triângulos dentro de um raio em volta do ponto pedido (o começo do jogador na cena);
- a textura de cada objeto quadrada, em potência de 2, de até `lado_px` (128) e, nos materiais secundários (o teto alto,
  os trilhos, os fundos, longe do ponto), `lado_longe_px` (64), a regra 12 até o HE3;
- um teto de triângulos: passou dele, o objeto mais longe sai primeiro (e fica anotado no resumo).

- com `--celula N` (HE2), cada material cortado em células de N metros no chão: objetos menores, que o descarte da
  engine (fora da câmera, além da neblina) tira um a um.
- com `--lote-pronto` (HE2, 22/11), cada objeto vai com `"lotePronto": true`: o mapa é parado e já vem com a luz
  pintada, então os pedaços que a VU1 lê vão prontos no PACOTE.BIN (no formato menor "LOTC") e o EE não os monta a
  cada quadro; sem nível de detalhe e sem a luz do jogo (a lanterna não pinta esses objetos).

Uso: python tools/hl2/objetos_ps2.py <pasta da cena> <projeto> [--raio 25] [--teto 12000] [--centro x,y,z] [--celula 16] [--lote-pronto] [--sala patio]
"""
from __future__ import annotations

import argparse
import json
import math
import re
import shutil
import sys
from collections import defaultdict
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))


def ler_obj(caminho: Path) -> tuple[list, list, dict[str, list], dict[str, dict]]:
    """Os vértices (x, y, z, r, g, b), as UVs e as faces por material (cada canto: (v, vt)); e o MTL (map_Kd, map_d)."""
    vs, vts = [], []
    faces: dict[str, list] = defaultdict(list)
    atual = "sem_material"
    mtl: dict[str, dict] = {}
    for linha in caminho.read_text(encoding="utf-8").splitlines():
        t = linha.split()
        if not t:
            continue
        if t[0] == "v":
            v = [float(x) for x in t[1:7]]
            vs.append(v + [0.5, 0.5, 0.5][len(v) - 3:] if len(v) < 6 else v)
        elif t[0] == "vt":
            vts.append((float(t[1]), float(t[2])))
        elif t[0] == "usemtl":
            atual = t[1]
        elif t[0] == "mtllib":
            mtl = ler_mtl(caminho.parent / " ".join(t[1:]))
        elif t[0] == "f":
            cantos = []
            for c in t[1:]:
                p = c.split("/")
                cantos.append((int(p[0]) - 1, int(p[1]) - 1 if len(p) > 1 and p[1] else -1))
            for i in range(1, len(cantos) - 1):
                faces[atual].append((cantos[0], cantos[i], cantos[i + 1]))
    return vs, vts, faces, mtl


def ler_mtl(caminho: Path) -> dict[str, dict]:
    saida: dict[str, dict] = {}
    atual = None
    if not caminho.exists():
        return saida
    for linha in caminho.read_text(encoding="utf-8").splitlines():
        t = linha.split(maxsplit=1)
        if not t:
            continue
        if t[0] == "newmtl":
            atual = saida.setdefault(t[1].strip(), {})
        elif atual is not None and t[0] in ("map_Kd", "map_d") and len(t) > 1:
            atual[t[0]] = t[1].strip()
    return saida


def _nome(material: str, usados: set[str], sufixo: str = "", prefixo: str = "") -> str:
    """O nome do objeto: até 24 letras minúsculas, números e _ (cabe nos 32 bytes do pacote), sem repetir; o sufixo (a
    célula, "_c3m2") fica inteiro no fim; o prefixo (a sala, "patio_") no começo, para as salas não trocarem objetos."""
    base = (re.sub(r"[^a-z0-9_]", "_", material.lower().split("__")[-1])[:20 - len(sufixo)] or "obj") + sufixo
    nome, k = prefixo + base, 1
    while nome in usados:
        k += 1
        nome = f"{prefixo}{base[:20 - len(str(k))]}_{k}"
    usados.add(nome)
    return nome


def prefixo_da_sala(sala: str) -> str:
    """O prefixo dos objetos de uma sala: até 6 letras do nome e "_" (o nome inteiro fica em até 27 letras)."""
    p = re.sub(r"[^a-z0-9]", "", sala.lower())[:6]
    return p + "_" if p else ""


def _textura(origem: str, destino: Path, lado: int) -> None:
    from PIL import Image
    im = Image.open(origem).convert("RGBA")
    im.resize((lado, lado), Image.LANCZOS).save(destino)


def celulas(vs: list, tris: list, celula: float) -> dict[tuple[int, int], list]:
    """Os triângulos de um material por célula do chão (X, Z), pelo centro de cada um. celula <= 0: uma célula só.

    O HE2 (22/11): um material que se espalha pela área inteira vira um objeto com uma caixa enorme, que quase sempre
    toca a câmera; cortado em células, o descarte da engine (o objeto fora da câmera ou além da neblina, por quadro)
    passa a tirar o que não se vê."""
    saida: dict[tuple[int, int], list] = defaultdict(list)
    for tri in tris:
        if celula <= 0:
            saida[(0, 0)].append(tri)
            continue
        cx = sum(vs[c[0]][0] for c in tri) / 3.0
        cz = sum(vs[c[0]][2] for c in tri) / 3.0
        saida[(math.floor(cx / celula), math.floor(cz / celula))].append(tri)
    return saida


def converter(cena: Path, projeto: Path, raio: float, teto: int, centro: tuple[float, float, float] | None,
              lado_px: int = 128, lado_longe_px: int = 64, longe_m: float = 12.0, celula: float = 0.0,
              lote_pronto: bool = False, sala: str = "") -> dict:
    pedacos = []  # (distância do objeto, nome do material, malha) de todos os OBJ da cena
    for arq in ("mapa.obj", "props.obj"):
        if not (cena / arq).exists():
            continue
        vs, vts, faces, mtl = ler_obj(cena / arq)
        if centro is None:
            centro = _centro_padrao(cena, vs)
        for material, tris in faces.items():
            dentro = [tri for tri in tris
                      if min(math.dist(vs[c[0]][:3], centro) for c in tri) <= raio]
            for (ix, iz), parte in sorted(celulas(vs, dentro, celula).items()):
                perto = min(min(math.dist(vs[c[0]][:3], centro) for c in tri) for tri in parte)
                # o sufixo da célula: "_3xm2" = a célula (3, -2) ("m" no lugar do sinal: o nome só tem [a-z0-9_])
                sufixo = f"_{ix}x{iz}".replace("-", "m") if celula > 0 else ""
                pedacos.append((perto, f"{arq[:-4]}__{material}", sufixo, parte, vs, vts, mtl.get(material, {})))
    pedacos.sort(key=lambda p: p[0])
    usados: set[str] = set()
    pasta_ia = projeto / "assets" / "ia"
    pasta_ia.mkdir(parents=True, exist_ok=True)
    resumo = {"cena": str(cena), "centro": centro, "raio_m": raio, "teto_triangulos": teto, "celula_m": celula,
              "sala": sala, "objetos": [], "fora_pelo_teto": []}
    prefixo = prefixo_da_sala(sala)
    total = 0
    for perto, material, sufixo, tris, vs, vts, mtl in pedacos:
        if total + len(tris) > teto:
            resumo["fora_pelo_teto"].append({"material": material + sufixo, "triangulos": len(tris), "a_m": round(perto, 1)})
            continue
        nome = _nome(material, usados, sufixo, prefixo)
        d = pasta_ia / nome
        if d.exists():
            shutil.rmtree(d)
        d.mkdir(parents=True)
        # os vértices desta malha, renumerados (cada canto com a sua UV: o OBJ do Studio usa f v/vt)
        mapa_v: dict[int, int] = {}
        mapa_t: dict[int, int] = {}
        linhas = [f"# {material} da cena {cena.name} (tools/hl2/objetos_ps2.py): Y para cima, metros, a cor = a luz assada"]
        fl = []
        for tri in tris:
            cs = []
            for v, t in tri:
                if v not in mapa_v:
                    mapa_v[v] = len(mapa_v) + 1
                    x, y, z, r, g, b = vs[v]
                    linhas.append(f"v {x:.4f} {y:.4f} {z:.4f} {r:.4f} {g:.4f} {b:.4f}")
                if t >= 0 and t not in mapa_t:
                    mapa_t[t] = len(mapa_t) + 1
                    linhas.append(f"vt {vts[t][0]:.5f} {vts[t][1]:.5f}")
                cs.append(f"{mapa_v[v]}/{mapa_t[t]}" if t >= 0 else f"{mapa_v[v]}")
            fl.append("f " + " ".join(cs))
        (d / "malha.obj").write_text("\n".join(linhas + fl) + "\n", encoding="utf-8")
        lado = lado_px if perto <= longe_m else lado_longe_px
        tem_textura = bool(mtl.get("map_Kd")) and Path(mtl["map_Kd"]).exists()
        if tem_textura:
            _textura(mtl["map_Kd"], d / "textura.png", lado)
        ys = [vs[v][1] for tri in tris for v, _ in tri]
        objeto = {"versao": 1, "pedido": material, "pasta": nome, "nome": nome,
                  "descricao": f"{material} do Half-Life 2 (Xbox), convertido pelo tools/hl2 (uso pessoal, fora do git)",
                  "tipo": "Objeto", "alturaMetros": round(max(ys) - min(ys), 3) or 0.01, "malha": "malha.obj",
                  "eixo": "y_cima", "faces": len(tris), "etapas": ["Ideacao", "Imagens", "Modelagem"]}
        if tem_textura:
            objeto["textura"] = "textura.png"
        if lote_pronto:
            objeto["lotePronto"] = True
        (d / "objeto.json").write_text(json.dumps(objeto, indent=2, ensure_ascii=False), encoding="utf-8")
        resumo["objetos"].append({"nome": nome, "material": material, "triangulos": len(tris), "a_m": round(perto, 1),
                                  "textura_px": lado if tem_textura else 0, "transparente": "map_d" in mtl})
        total += len(tris)
    resumo["triangulos"] = total
    resumo["vertices_no_ps2"] = total * 3
    arq = f"objetos_hl2_{prefixo[:-1]}.json" if prefixo else "objetos_hl2.json"
    (projeto / arq).write_text(json.dumps(resumo, indent=1, ensure_ascii=False), encoding="utf-8")
    return resumo


def tabela_lua(resumo: dict, variavel: str) -> str:
    """A tabela do jogo.lua com os objetos da sala (o entrar_sala põe cada um em (0, 0, 0): eles já vêm no lugar)."""
    linhas = [f"{variavel} = {{"] + [f'  "{o["nome"]}",' for o in resumo["objetos"]] + ["}"]
    return "\n".join(linhas) + "\n"


def _centro_padrao(cena: Path, vs: list) -> tuple[float, float, float]:
    """O começo do jogador, se o relatório da cena tem; senão, o meio da malha."""
    rel = cena / "relatorio.json"
    if rel.exists():
        r = json.loads(rel.read_text(encoding="utf-8"))
        if isinstance(r.get("comeco_m"), list):
            return tuple(r["comeco_m"])
    n = max(1, len(vs))
    return (sum(v[0] for v in vs) / n, sum(v[1] for v in vs) / n, sum(v[2] for v in vs) / n)


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("cena")
    ap.add_argument("projeto")
    ap.add_argument("--raio", type=float, default=25.0)
    ap.add_argument("--teto", type=int, default=12000)
    ap.add_argument("--centro", default="")
    ap.add_argument("--celula", type=float, default=0.0,
                    help="corta cada material em células de N metros no chão (HE2; 0 = um objeto por material)")
    ap.add_argument("--lote-pronto", action="store_true",
                    help="cada objeto com \"lotePronto\": true (o mapa parado, com a luz pintada; HE2)")
    ap.add_argument("--sala", default="",
                    help="a sala do jogo (HE2 etapa 2, as áreas como salas): os nomes ganham o prefixo dela e o resumo "
                         "vai em objetos_hl2_<sala>.json, sem mexer nos objetos das outras salas")
    a = ap.parse_args(argv[1:])
    centro = tuple(float(x) for x in a.centro.split(",")) if a.centro else None
    r = converter(Path(a.cena), Path(a.projeto), a.raio, a.teto, centro, celula=a.celula, lote_pronto=a.lote_pronto,
                  sala=a.sala)
    print(f"{len(r['objetos'])} objetos, {r['triangulos']} triângulos ({r['vertices_no_ps2']} vértices no PS2), "
          f"{len(r['fora_pelo_teto'])} fora pelo teto")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
