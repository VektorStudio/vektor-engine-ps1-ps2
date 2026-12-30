#!/usr/bin/env python3
"""Um personagem de artista (.glb com esqueleto, de peças rígidas como os de PS1) para o personagem da engine do PS1.

    python tools/glb_para_ps1.py <modelo.glb> <esqueleto_base.ps1char.json> <projeto> --nome Jogador [--altura 1.64]
                                 [--saida x.ps1char.json] [--textura NOME4]

O que faz:
  - lê a malha, a UV, os ossos (JOINTS_0/WEIGHTS_0) e a textura do .glb;
  - cada triângulo vai para o osso que mais pesa nele, e cada osso para uma peça do esqueleto da engine (o quadril, o
    tronco, a cabeça, os braços, os antebraços com a mão, as coxas, as canelas com o pé), pela tabela OSSOS;
  - passa para os eixos do PS1 (Y para baixo, a frente em +Z, a esquerda do personagem em -X);
  - endireita os braços e as pernas para a pose de descanso da engine (o osso apontando para baixo), girando a peça e
    as filhas em volta da junta: a malha do artista não muda, só a pose;
  - as juntas da engine ficam nas juntas do artista; os clipes do esqueleto base (andar, correr, mirar, atirar...) são
    copiados com as posições trocadas pelas novas (a diferença de cada chave na escala da altura);
  - a textura (até 256x256) vira a textura do corpo do PS1: 128x128, 8 bits com paleta (tex_<nome>.tim); --lado 64 e
    --bits 4 (16 cores) para o personagem mais leve (o AS3).
A arma do esqueleto base (se tiver) fica presa na mão direita.
"""
from __future__ import annotations

import argparse
import copy
import io
import json
import math
import os
import struct
import sys

import numpy as np
from PIL import Image


def tim8(img: Image.Image, caminho, bits: int = 8):
    """Uma TIM com paleta: 8 bits (256 cores) ou 4 bits (16 cores, o AS3 de 16/11). O preto puro é transparente no PS1:
    vira o quase preto 0x0421. O lugar na VRAM o build dá."""
    if bits not in (4, 8):
        raise ValueError(f"a TIM com paleta é de 4 ou 8 bits, não {bits}")
    n = 1 << bits
    q = img.convert("RGB").quantize(colors=n, method=Image.MEDIANCUT, dither=Image.FLOYDSTEINBERG)
    pal = (q.getpalette() or [])[:n * 3]
    pal += [0] * (n * 3 - len(pal))
    clut = []
    for i in range(n):
        r, g, b = pal[i * 3:i * 3 + 3]
        v = (r >> 3) | ((g >> 3) << 5) | ((b >> 3) << 10)
        clut.append(v if v else 0x0421)
    w, h = q.size
    px = np.asarray(q, dtype=np.uint8)
    if bits == 4:
        if w % 4:
            raise ValueError(f"a TIM de 4 bits pede a largura múltipla de 4 ({w})")
        idx = (px[:, 0::2] | (px[:, 1::2] << 4)).astype(np.uint8).tobytes()  # o pixel da esquerda no nibble de baixo
        unidades = w // 4
    else:
        idx = px.tobytes()
        unidades = w // 2
    out = struct.pack("<II", 0x10, 0x08 if bits == 4 else 0x09)
    out += struct.pack("<IHHHH", 12 + n * 2, 0, 480, n, 1) + struct.pack(f"<{n}H", *clut)
    out += struct.pack("<IHHHH", 12 + len(idx), 320, 0, unidades, h) + idx
    with open(caminho, "wb") as f:
        f.write(out)

# o nome do osso (minúsculo, sem espaço/ponto/sublinhado) -> a peça da engine
OSSOS = {
    "hips": "Quadril", "pelvis": "Quadril", "hipcontroller": "Quadril", "root": "Quadril",
    "spine": "Tronco", "chest": "Tronco", "torso": "Tronco", "upperchest": "Tronco",
    "spine01": "Tronco", "spine02": "Tronco", "spine03": "Tronco", "claviclel": "Tronco", "clavicler": "Tronco",
    "neck": "Cabeça", "head": "Cabeça", "neck01": "Cabeça",
    "calfl": "CanelaE", "balll": "CanelaE", "calfr": "CanelaD", "ballr": "CanelaD",
    "upperarml": "BraçoE", "shoulderl": "BraçoE", "upperarmr": "BraçoD", "shoulderr": "BraçoD",
    "lowerarml": "AntebraçoE", "forearml": "AntebraçoE", "handl": "AntebraçoE",
    "lowerarmr": "AntebraçoD", "forearmr": "AntebraçoD", "handr": "AntebraçoD",
    "upperlegl": "CoxaE", "thighl": "CoxaE", "hipl": "CoxaE", "upperlegr": "CoxaD", "thighr": "CoxaD", "hipr": "CoxaD",
    "lowerlegl": "CanelaE", "shinl": "CanelaE", "footl": "CanelaE", "lowerlegr": "CanelaD", "shinr": "CanelaD", "footr": "CanelaD",
}
# a junta de cada peça: o primeiro osso da lista que existir (a cabeça da junta dele)
JUNTA = {"Quadril": ["hips", "pelvis", "hipcontroller"], "Tronco": ["spine", "spine01", "torso"],
         "Cabeça": ["neck", "neck01", "head"], "BraçoE": ["upperarml"], "BraçoD": ["upperarmr"],
         "AntebraçoE": ["lowerarml", "forearml"], "AntebraçoD": ["lowerarmr", "forearmr"], "CoxaE": ["upperlegl", "thighl"],
         "CoxaD": ["upperlegr", "thighr"], "CanelaE": ["lowerlegl", "shinl", "calfl"], "CanelaD": ["lowerlegr", "shinr", "calfr"]}
# a ponta de cada osso de membro (para endireitar): a peça -> o osso da ponta
PONTA = {"BraçoE": ["lowerarml", "forearml"], "BraçoD": ["lowerarmr", "forearmr"], "AntebraçoE": ["handl"],
         "AntebraçoD": ["handr"], "CoxaE": ["lowerlegl", "shinl", "calfl"], "CoxaD": ["lowerlegr", "shinr", "calfr"],
         "CanelaE": ["footl"], "CanelaD": ["footr"]}
FILHAS = {"BraçoE": ["AntebraçoE"], "BraçoD": ["AntebraçoD", "Arma"], "AntebraçoD": ["Arma"], "CoxaE": ["CanelaE"],
          "CoxaD": ["CanelaD"]}


def chave(nome):
    n = nome.lower()
    for pre in ("def_", "mixamorig:", "mixamorig_"):
        if n.startswith(pre):
            n = n[len(pre):]
    n = n.split(".0")[0] if ".0" in n and not n.split(".0")[0].endswith("_") else n
    return "".join(ch for ch in n if ch.isalnum())


# ---------------------------------------------------------------------------------------------------- o .glb

TIPOS = {5120: np.int8, 5121: np.uint8, 5122: np.int16, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
LARG = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}


def ler_glb(caminho):
    b = open(caminho, "rb").read()
    if struct.unpack_from("<I", b, 0)[0] != 0x46546C67:
        sys.exit("ERRO: não é um .glb")
    n = struct.unpack_from("<I", b, 12)[0]
    j = json.loads(b[20:20 + n])
    p = 20 + n
    bin_ = b[p + 8:p + 8 + struct.unpack_from("<I", b, p)[0]] if p < len(b) else b""

    def acc(i):
        a = j["accessors"][i]
        bv = j["bufferViews"][a["bufferView"]]
        t, k = TIPOS[a["componentType"]], LARG[a["type"]]
        it = np.dtype(t).itemsize
        stride = bv.get("byteStride") or it * k
        off = bv.get("byteOffset", 0) + a.get("byteOffset", 0)
        rows = [np.frombuffer(bin_, t, count=k, offset=off + r * stride) for r in range(a["count"])]
        v = np.array(rows, dtype=np.float64)
        if a.get("normalized"):
            v = v / float(np.iinfo(t).max)
        return v

    return j, bin_, acc


def ler_imagem(j, bin_, material=None):
    """A imagem de cor de um material (ou a primeira do arquivo)."""
    imgs = j.get("images", [])
    if material is not None:
        try:
            t = j["materials"][material]["pbrMetallicRoughness"]["baseColorTexture"]["index"]
            imgs = [imgs[j["textures"][t]["source"]]]
        except (KeyError, IndexError):
            return None
    for img in imgs:
        if "bufferView" in img:
            bv = j["bufferViews"][img["bufferView"]]
            o = bv.get("byteOffset", 0)
            return Image.open(io.BytesIO(bin_[o:o + bv["byteLength"]])).convert("RGB")
    return None


# ---------------------------------------------------------------------------------------------------- a conversão

def girar_para(d, alvo):
    """A matriz de rotação que leva a direção d para alvo (Rodrigues)."""
    d, alvo = d / np.linalg.norm(d), alvo / np.linalg.norm(alvo)
    v, c = np.cross(d, alvo), float(np.dot(d, alvo))
    if np.linalg.norm(v) < 1e-9:
        return np.eye(3) if c > 0 else np.diag([1.0, -1.0, -1.0])
    k = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]])
    return np.eye(3) + k + k @ k * (1 / (1 + c))


def converter(glb, base_arq, projeto, nome, altura=None, saida=None, textura=None, largura=1.0, retrato=None, recorte=None,
              lado=128, bits=8):
    if lado not in (64, 128) or bits not in (4, 8):
        raise ValueError(f"a textura do corpo do PS1 é de 64 ou 128 em 4 ou 8 bits (pedido: {lado}, {bits} bits)")
    j, bin_, acc = ler_glb(glb)
    skin = j["skins"][0]
    juntas = skin["joints"]
    ibm = acc(skin["inverseBindMatrices"]).reshape(-1, 4, 4)
    # a cabeça de cada osso na pose de amarração: a translação da inversa da IBM (as matrizes do glTF são por coluna)
    cab = {}
    for k, nd in enumerate(juntas):
        m = np.linalg.inv(ibm[k].T)
        cab[chave(j["nodes"][nd].get("name", ""))] = m[:3, 3]
    nomes_osso = [chave(j["nodes"][nd].get("name", "")) for nd in juntas]

    # a matriz de cada nó no mundo (a pose de descanso dos nós): para as peças soltas presas num osso (uma faca na mão)
    pai_de = {c: i for i, nd in enumerate(j["nodes"]) for c in nd.get("children", [])}

    def local(nd):
        if "matrix" in nd:
            return np.array(nd["matrix"], float).reshape(4, 4).T
        t = np.array(nd.get("translation", [0, 0, 0]), float)
        x, y, z, w = nd.get("rotation", [0, 0, 0, 1])
        R = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                      [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                      [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])
        m = np.eye(4)
        m[:3, :3] = R * np.array(nd.get("scale", [1, 1, 1]), float)
        m[:3, 3] = t
        return m

    def mundo(i):
        m = local(j["nodes"][i])
        while i in pai_de:
            i = pai_de[i]
            m = local(j["nodes"][i]) @ m
        return m

    # os triângulos com o osso dono
    pos_all, uv_all, tri_all, dono_all, mat_all = [], [], [], [], []
    for ni, nd in enumerate(j["nodes"]):
        if "mesh" not in nd:
            continue
        osso_preso = None
        if "skin" not in nd:  # uma peça solta: vale se algum ancestral for osso
            a = ni
            while a in pai_de and osso_preso is None:
                a = pai_de[a]
                if a in juntas:
                    osso_preso = juntas.index(a)
            if osso_preso is None:
                continue
            M = mundo(ni)
        for pr in j["meshes"][nd["mesh"]]["primitives"]:
            at = pr["attributes"]
            if osso_preso is not None:
                P = acc(at["POSITION"])
                P = P @ M[:3, :3].T + M[:3, 3]
                UV = acc(at["TEXCOORD_0"]) if "TEXCOORD_0" in at else np.zeros((len(P), 2))
                I = acc(pr["indices"]).astype(int).reshape(-1, 3) if "indices" in pr else np.arange(len(P)).reshape(-1, 3)
                for t in I:
                    pos_all.append(P[t])
                    uv_all.append(UV[t])
                    dono_all.append(osso_preso)
                    mat_all.append(pr.get("material"))
                continue
            if "JOINTS_0" not in at:
                continue
            P = acc(at["POSITION"])
            UV = acc(at["TEXCOORD_0"]) if "TEXCOORD_0" in at else np.zeros((len(P), 2))
            J = acc(at["JOINTS_0"]).astype(int)
            W = acc(at["WEIGHTS_0"])
            I = acc(pr["indices"]).astype(int).reshape(-1, 3) if "indices" in pr else np.arange(len(P)).reshape(-1, 3)
            for t in I:
                peso = {}
                for v in t:
                    for q in range(4):
                        peso[J[v, q]] = peso.get(J[v, q], 0) + W[v, q]
                o = max(peso, key=peso.get)
                pos_all.append(P[t])
                uv_all.append(UV[t])
                dono_all.append(o)
                mat_all.append(pr.get("material"))
    # o material do rosto (o MakeHuman pelo tools/blender/humano_mpfb.py): a textura à parte, os triângulos na cabeça
    mats = [m.get("name", "") for m in j.get("materials", [])]
    mat_rosto = mats.index("rosto") if "rosto" in mats else None
    mat_corpo = mats.index("corpo") if "corpo" in mats else None
    # um osso fora da tabela (os dedos, a ponta do pé) vai para a peça do primeiro pai que estiver nela
    def peca_do_osso(o):
        nd = juntas[o]
        while True:
            pc = OSSOS.get(chave(j["nodes"][nd].get("name", "")))
            if pc is not None or nd not in pai_de:
                return pc
            nd = pai_de[nd]

    # a peça de cada triângulo
    sem = {}
    pecas_tri = {}
    rosto_tri = set()
    for k, (P, UV, o) in enumerate(zip(pos_all, uv_all, dono_all)):
        peca = peca_do_osso(o)
        if mat_rosto is not None and mat_all[k] == mat_rosto:
            peca = "Cabeça"
            rosto_tri.add(k)
        if peca is None:
            sem[nomes_osso[o]] = sem.get(nomes_osso[o], 0) + 1
            continue
        pecas_tri.setdefault(peca, []).append(k)
    if sem:
        sys.exit(f"ERRO: ossos sem peça na tabela OSSOS: {sem}")

    # os eixos do PS1: Y para baixo, a frente em +Z; a esquerda do personagem (+X no glTF, de frente para +Z) vai para -X
    C = np.diag([-1.0, -1.0, 1.0])
    pts = np.array(pos_all) @ C.T
    cabeca = {k: C @ v for k, v in cab.items()}
    chao = pts[:, :, 1].max()
    pts[:, :, 1] -= chao
    for k in cabeca:
        cabeca[k] = cabeca[k] - np.array([0, chao, 0])
    alto = -pts[:, :, 1].min()
    s = (altura / alto) if altura else 1.0
    pts *= s
    pts[:, :, 0] *= largura  # um corpo mais largo (x e z) sem mudar a altura
    pts[:, :, 2] *= largura
    for k in cabeca:
        cabeca[k] = cabeca[k] * s * np.array([largura, 1.0, largura])

    def junta(peca, lista=None):
        for nm in (lista or JUNTA[peca]):
            if nm in cabeca:
                return cabeca[nm].copy()
        return None

    J_ = {p: junta(p) for p in JUNTA}
    faltam = [p for p, v in J_.items() if v is None]
    if faltam:
        sys.exit(f"ERRO: sem a junta de {faltam} (os ossos: {sorted(cabeca)})")
    pontas = {p: junta(p, PONTA[p]) for p in PONTA}
    tri_peca = {k: p for p, ks in pecas_tri.items() for k in ks}

    # endireitar os membros (o osso para baixo, +Y): o pai antes do filho, girando a peça, as filhas e as juntas delas
    for peca in ("BraçoE", "AntebraçoE", "BraçoD", "AntebraçoD", "CoxaE", "CanelaE", "CoxaD", "CanelaD"):
        if pontas.get(peca) is None:
            continue
        o, d = J_[peca], pontas[peca] - J_[peca]
        R = girar_para(d, np.array([0.0, 1.0, 0.0]))
        grupo = {peca, *FILHAS.get(peca, [])}
        for f in list(grupo):
            grupo |= set(FILHAS.get(f, []))
        for k, p in tri_peca.items():
            if p in grupo:
                pts[k] = (pts[k] - o) @ R.T + o
        for p in grupo:
            if p in J_ and p != peca:
                J_[p] = (J_[p] - o) @ R.T + o
            if p in pontas and pontas[p] is not None:
                pontas[p] = (pontas[p] - o) @ R.T + o

    # o esqueleto base: a árvore, os nomes, os clipes, a arma
    base = json.load(open(base_arq, encoding="utf-8"))
    objs = base["objects"]
    raiz = next(o for o in objs if o.get("clips"))
    por_id = {o["id"]: o for o in objs}
    nome_base = {o["name"]: o for o in objs}

    def mundo_base(o):
        p = np.array(o["position"], float)
        while o.get("parent") and por_id[o["parent"]] is not raiz:
            o = por_id[o["parent"]]
            p = p + np.array(o["position"], float)
        return p

    # a escala dos clipes: a altura do quadril nova sobre a do esqueleto base
    esc = -J_["Quadril"][1] / -mundo_base(nome_base["Quadril"])[1]

    meshes = [{"name": raiz["name"], "positions": [], "triangles": []}]
    raiz2 = copy.deepcopy(raiz)
    raiz2["name"] = nome
    raiz2["mesh"] = 0
    objs2 = [raiz2]
    nova_pos = {}
    total = 0
    for o in objs:
        if o is raiz:
            continue
        o2 = copy.deepcopy(o)
        pn = o["name"]
        if pn in J_:
            pai = por_id.get(o.get("parent"))
            pai_mundo = J_[pai["name"]] if pai is not None and pai is not raiz and pai["name"] in J_ else np.zeros(3)
            o2["position"] = [round(float(v), 5) for v in J_[pn] - pai_mundo]
        elif pn == "Arma":  # a arma: na mão direita (80% do antebraço)
            ponta = pontas.get("AntebraçoD")
            comp = float(np.linalg.norm(ponta - J_["AntebraçoD"])) if ponta is not None else 0.3
            o2["position"] = [0.0, round(comp * 1.05, 5), 0.0]
        nova_pos[pn] = np.array(o2["position"], float)
        if pn in J_:
            ks = sorted(pecas_tri.get(pn, []), key=lambda k: k in rosto_tri)  # o rosto por último
            mesh = {"name": pn, "positions": [], "triangles": [], "uvs": []}
            vert = {}  # os vértices iguais viram um só (a UV é por canto do triângulo): menos RAM no console
            for k in ks:
                idx = []
                for p in pts[k] - J_[pn]:
                    q = tuple(round(float(c), 4) for c in p)
                    if q not in vert:
                        vert[q] = len(vert)
                        mesh["positions"] += list(q)
                    idx.append(vert[q])
                mesh["triangles"] += [*idx, 0x808080]
                mesh["uvs"] += [round(float(c), 5) for c in np.clip(uv_all[k], 0, 1).reshape(-1)]
            total += len(ks)
        else:
            mesh = copy.deepcopy(base["meshes"][o["mesh"]])
            total += len(mesh.get("triangles", [])) // 4
        o2["mesh"] = len(meshes)
        meshes.append(mesh)
        objs2.append(o2)
    # os clipes: a posição de cada chave = a nova + (a da chave - a do esqueleto base) na escala
    for clipe in raiz2["clips"]:
        for parte, v in clipe["tracks"].items():
            if parte not in nova_pos:
                continue
            bp = np.array(nome_base[parte]["position"], float)
            for k in range(0, len(v), 7):
                for e in range(3):
                    v[k + 1 + e] = round(float(nova_pos[parte][e] + (v[k + 1 + e] - bp[e]) * esc), 5)

    # a textura do corpo (e a do rosto, se tiver)
    img = ler_imagem(j, bin_, mat_corpo)
    tex = textura or ("g" + "".join(ch for ch in nome.lower() if ch.isalnum())[:3]).ljust(4, "x")
    if img is not None:
        texdir = os.path.join(projeto, "assets", "textures")
        os.makedirs(texdir, exist_ok=True)
        tim8(img.resize((lado, lado), Image.LANCZOS), os.path.join(texdir, f"tex_{tex}.tim"), bits)
        raiz2["profile"] = dict(raiz.get("profile") or {}, corpoTextura=tex)
    img_r = ler_imagem(j, bin_, mat_rosto) if mat_rosto is not None else None
    if retrato and img_r is not None:  # um retrato pronto no lugar da foto do rosto (uma máscara, um rosto pintado)
        img_r = Image.open(retrato).convert("RGB")
        if recorte:
            img_r = img_r.crop(tuple(recorte))
    if img_r is not None and rosto_tri:
        tr = tex[:3] + "r"
        tim8(img_r.resize((128, 128), Image.LANCZOS), os.path.join(projeto, "assets", "textures", f"tex_{tr}.tim"))
        raiz2["profile"].update({"rostoTextura": tr, "rostoExpressoes": ["neutro"], "rostoCelula": 128,
                                 "rostoTriangulos": len(rosto_tri)})
    doc = {"version": base.get("version", 1), "meshes": meshes, "objects": objs2}
    destino = saida or os.path.join(projeto, "characters", f"{nome.lower()}.ps1char.json")
    os.makedirs(os.path.dirname(os.path.abspath(destino)), exist_ok=True)
    with open(destino, "w", encoding="utf-8", newline="\n") as f:
        json.dump(doc, f, ensure_ascii=False)
    print(f"[GLB PS1 OK] {nome}: {total} triângulos, {-pts[:, :, 1].min():.2f} m, clipes {[c['name'] for c in raiz2['clips']]}; "
          f"textura tex_{tex}; {destino}")
    return destino


def main():
    with __import__("contextlib").suppress(AttributeError, ValueError):
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    a = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    a.add_argument("glb")
    a.add_argument("base")
    a.add_argument("projeto")
    a.add_argument("--nome", required=True)
    a.add_argument("--altura", type=float)
    a.add_argument("--saida")
    a.add_argument("--textura")
    a.add_argument("--largura", type=float, default=1.0)
    a.add_argument("--retrato", help="uma imagem pronta para o rosto (no lugar da foto do MakeHuman)")
    a.add_argument("--recorte", help="x0,y0,x1,y1: o pedaço do retrato que vai no rosto")
    a.add_argument("--lado", type=int, choices=[64, 128], default=128, help="o lado da textura do corpo (o AS3)")
    a.add_argument("--bits", type=int, choices=[4, 8], default=8, help="a paleta da textura do corpo: 16 ou 256 cores")
    o = a.parse_args()
    converter(o.glb, o.base, o.projeto, o.nome, o.altura, o.saida, o.textura, o.largura, o.retrato,
              [int(v) for v in o.recorte.split(",")] if o.recorte else None, o.lado, o.bits)


if __name__ == "__main__":
    main()
