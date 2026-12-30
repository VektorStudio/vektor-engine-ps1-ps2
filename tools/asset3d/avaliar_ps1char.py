"""Confere um personagem já convertido para o PS1 (.ps1char.json do tools/glb_para_ps1.py) com a mesma conta da
engine: cada peça gira X, depois Y, depois Z (src/Ps1Engine.Core/Scene/Animation.cs, vetor em linha) e vai para a
posição da junta; o mundo da peça é o local vezes o da mãe. Mede as aberturas nas juntas e tira as fotos das poses.

    python tools/asset3d/avaliar_ps1char.py <personagem.ps1char.json> [--fotos folha.png] [--textura tex.tim|png]

A abertura: os vértices de uma peça que, no descanso (o quadro 0 do clipe "parado"), estão a menos de 2 mm de um
vértice da peça mãe (a costura cortada; o que só encosta, como o braço no casaco, não conta) formam a costura; em cada pose medida, o afastamento desses pares (o p95, em cm). As poses: o
"andar" nos quadros de passo, o "correr" e o "mirar" (o que existir no personagem). Sai um JSON na última linha.
"""
import argparse
import json
import math
import sys

import numpy as np

MAE = {"Tronco": "Quadril", "Cabeça": "Tronco", "BraçoE": "Tronco", "BraçoD": "Tronco", "AntebraçoE": "BraçoE",
       "AntebraçoD": "BraçoD", "CoxaE": "Quadril", "CoxaD": "Quadril", "CanelaE": "CoxaE", "CanelaD": "CoxaD"}


def rot(rx, ry, rz):
    """Rx * Ry * Rz das System.Numerics (vetor em linha: v * M)."""
    a, b, c = (math.radians(v) for v in (rx, ry, rz))
    X = np.array([[1, 0, 0], [0, math.cos(a), math.sin(a)], [0, -math.sin(a), math.cos(a)]])
    Y = np.array([[math.cos(b), 0, -math.sin(b)], [0, 1, 0], [math.sin(b), 0, math.cos(b)]])
    Z = np.array([[math.cos(c), math.sin(c), 0], [-math.sin(c), math.cos(c), 0], [0, 0, 1]])
    return X @ Y @ Z


def chave(trilha, quadro):
    """A chave do quadro (ou a última antes dele) de uma trilha [quadro, x, y, z, rx, ry, rz, ...]."""
    melhor = None
    for k in range(0, len(trilha), 7):
        if trilha[k] <= quadro:
            melhor = trilha[k + 1:k + 7]
    return melhor or trilha[1:7]


def carregar(caminho):
    doc = json.load(open(caminho, encoding="utf-8"))
    objs = doc["objects"]
    raiz = next(o for o in objs if o.get("clips"))
    por_id = {o["id"]: o for o in objs}
    pecas = {}
    for o in objs:
        if o is raiz:
            continue
        m = doc["meshes"][o["mesh"]]
        P = np.array(m.get("positions", []), float).reshape(-1, 3)
        Tr = np.array(m.get("triangles", []), int).reshape(-1, 4)[:, :3] if m.get("triangles") else np.zeros((0, 3), int)
        UV = np.array(m.get("uvs", []), float).reshape(-1, 3, 2) if m.get("uvs") else None
        # a cor de cada triangulo (0xRRGGBB, o 4o numero): a dos sem textura, como a arma e a camera do Arthur
        C = np.array(m.get("triangles", []), int).reshape(-1, 4)[:, 3] if m.get("triangles") else np.zeros(0, int)
        pai = por_id.get(o.get("parent"))
        pecas[o["name"]] = {"P": P, "T": Tr, "UV": UV, "C": C, "pos": np.array(o["position"], float),
                            "pai": None if pai is None or pai is raiz else pai["name"]}
    return doc, raiz, pecas


def mundo(pecas, clipe, quadro):
    """A matriz (3x3, translação) de cada peça no mundo do personagem, no quadro do clipe."""
    W = {}

    def w(n):
        if n in W:
            return W[n]
        pc = pecas[n]
        tr = clipe["tracks"].get(n) if clipe else None
        if tr:
            k = chave(tr, quadro)
            R, t = rot(*k[3:6]), np.array(k[:3], float)
        else:
            R, t = np.eye(3), pc["pos"]
        if pc["pai"]:
            Rp, tp = w(pc["pai"])
            R, t = R @ Rp, t @ Rp + tp
        W[n] = (R, t)
        return W[n]

    for n in pecas:
        w(n)
    return W


def pontos(pecas, W):
    return {n: pc["P"] @ W[n][0] + W[n][1] for n, pc in pecas.items()}


def costuras(pecas, W0):
    pts = pontos(pecas, W0)
    pares = {}
    for filha, mae in MAE.items():
        if filha not in pts or mae not in pts or not len(pts[filha]) or not len(pts[mae]):
            continue
        d = np.linalg.norm(pts[filha][:, None, :] - pts[mae][None, :, :], axis=2)
        i, j = np.nonzero(d < 0.002)
        if len(i):
            pares[(filha, mae)] = (i, j)
    return pares


def poses_de(raiz):
    clipes = {c["name"]: c for c in raiz["clips"]}
    lista = []
    if "parado" in clipes:
        lista.append(("parado", clipes["parado"], 0))
    if "andar" in clipes:
        n = clipes["andar"]["frames"]
        lista += [("andar", clipes["andar"], n // 4), ("andar", clipes["andar"], 3 * n // 4)]
    if "correr" in clipes:
        n = clipes["correr"]["frames"]
        lista.append(("correr", clipes["correr"], n // 4))
    if "mirar" in clipes:
        lista.append(("mirar", clipes["mirar"], clipes["mirar"]["frames"] - 1))
    return lista


def ler_textura(caminho):
    from PIL import Image
    if caminho.lower().endswith(".tim"):
        b = open(caminho, "rb").read()
        import struct
        flags = struct.unpack_from("<I", b, 4)[0]
        o = 8
        clut = None
        if flags & 8:
            n = struct.unpack_from("<I", b, o)[0]
            cw, ch = struct.unpack_from("<HH", b, o + 8)
            clut = struct.unpack_from(f"<{cw * ch}H", b, o + 12)
            o += n
        n, _, _, w2, h = struct.unpack_from("<IHHHH", b, o)
        idx = np.frombuffer(b, np.uint8, count=w2 * 2 * h, offset=o + 12).reshape(h, w2 * 2)
        cor = np.array([[(c & 31) * 8, ((c >> 5) & 31) * 8, ((c >> 10) & 31) * 8] for c in clut], np.uint8)
        return cor[idx]
    return np.asarray(Image.open(caminho).convert("RGB"))


def foto(pecas, W, tex, lado, tam=(240, 360), alt=1.9, rosto=None, n_rosto=0):
    """Uma vista ortográfica (frente = olhando para -Z da engine, do lado +Z; lado = olhando do +X), triângulos
    ordenados de trás para frente, a cor da textura no meio do triângulo, a luz pela normal."""
    from PIL import Image, ImageDraw
    img = Image.new("RGB", tam, (60, 60, 64))
    d = ImageDraw.Draw(img)
    esc = tam[1] / (alt * 1.15)
    tris = []
    for n, pc in pecas.items():
        if not len(pc["T"]):
            continue
        P = pc["P"] @ W[n][0] + W[n][1]
        for k, t in enumerate(pc["T"]):
            v = P[t]
            if lado == "frente":
                xy, prof = v[:, [0, 1]] * [-1, 1], v[:, 2].mean()   # a esquerda do personagem em -X: na tela à direita
            else:
                xy, prof = v[:, [2, 1]], -v[:, 0].mean()
            nrm = np.cross(v[1] - v[0], v[2] - v[0])
            nn = np.linalg.norm(nrm)
            luz = 0.55 + 0.45 * abs(nrm[2 if lado == "frente" else 0] / nn) if nn > 0 else 0.6
            t_ = rosto if (rosto is not None and n == "Cabeça" and k >= len(pc["T"]) - n_rosto) else tex
            if t_ is not None and pc["UV"] is not None and k < len(pc["UV"]):
                u, vv = pc["UV"][k].mean(0)
                h, w = t_.shape[:2]
                c = t_[min(h - 1, int(vv * h)), min(w - 1, int(u * w))].astype(float)
            else:
                c_ = int(pc["C"][k]) if pc["UV"] is None and k < len(pc["C"]) else 0xB4AAA0
                c = np.array([(c_ >> 16) & 255, (c_ >> 8) & 255, c_ & 255], float)
            tris.append((prof, xy, tuple(int(x) for x in np.clip(c * luz, 0, 255))))
    tris.sort(key=lambda q: q[0])
    for _, xy, c in tris:
        pts = [(tam[0] / 2 + x * esc, tam[1] * 0.96 + y * esc) for x, y in xy]
        d.polygon(pts, fill=c)
    return img


def foto_textura(pecas, W, tex, lado, tam=(420, 640), alt=1.9, rosto=None, n_rosto=0, fundo=(60, 60, 64)):
    """A foto com a textura de verdade: cada triângulo rasterizado pixel a pixel (coordenadas baricêntricas, z-buffer),
    a cor da textura no texel (sem filtro, como o PS1) e uma luz suave pela normal. Mais lenta que a foto(), mas o rosto
    e a roupa aparecem como no console."""
    from PIL import Image
    Wd, Hd = tam
    esc = Hd / (alt * 1.15)
    img = np.zeros((Hd, Wd, 3), np.float32)
    img[:] = fundo
    zb = np.full((Hd, Wd), -1e9, np.float32)
    for n, pc in pecas.items():
        if not len(pc["T"]):
            continue
        P = pc["P"] @ W[n][0] + W[n][1]
        for k, t in enumerate(pc["T"]):
            v = P[t]
            if lado == "frente":
                sx, sy, prof = -v[:, 0], v[:, 1], v[:, 2]
            else:
                sx, sy, prof = v[:, 2], v[:, 1], -v[:, 0]
            xs = Wd / 2 + sx * esc
            ys = Hd * 0.96 + sy * esc
            x0, x1 = int(max(0, np.floor(xs.min()))), int(min(Wd - 1, np.ceil(xs.max())))
            y0, y1 = int(max(0, np.floor(ys.min()))), int(min(Hd - 1, np.ceil(ys.max())))
            if x1 < x0 or y1 < y0:
                continue
            den = (ys[1] - ys[2]) * (xs[0] - xs[2]) + (xs[2] - xs[1]) * (ys[0] - ys[2])
            if abs(den) < 1e-9:
                continue
            gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + 0.5, np.arange(y0, y1 + 1) + 0.5)
            b0 = ((ys[1] - ys[2]) * (gx - xs[2]) + (xs[2] - xs[1]) * (gy - ys[2])) / den
            b1 = ((ys[2] - ys[0]) * (gx - xs[2]) + (xs[0] - xs[2]) * (gy - ys[2])) / den
            b2 = 1 - b0 - b1
            dentro = (b0 >= -1e-4) & (b1 >= -1e-4) & (b2 >= -1e-4)
            if not dentro.any():
                continue
            z = b0 * prof[0] + b1 * prof[1] + b2 * prof[2]
            sub = zb[y0:y1 + 1, x0:x1 + 1]
            vis = dentro & (z > sub)
            if not vis.any():
                continue
            nrm = np.cross(v[1] - v[0], v[2] - v[0])
            nn = np.linalg.norm(nrm)
            luz = 0.6 + 0.4 * abs(nrm[2 if lado == "frente" else 0] / nn) if nn > 0 else 0.7
            t_ = rosto if (rosto is not None and n == "Cabeça" and k >= len(pc["T"]) - n_rosto) else tex
            if t_ is not None and pc["UV"] is not None and k < len(pc["UV"]):
                uv = pc["UV"][k]
                u = b0 * uv[0, 0] + b1 * uv[1, 0] + b2 * uv[2, 0]
                vv = b0 * uv[0, 1] + b1 * uv[1, 1] + b2 * uv[2, 1]
                th, tw = t_.shape[:2]
                cor = t_[np.clip((vv * th).astype(int), 0, th - 1), np.clip((u * tw).astype(int), 0, tw - 1)]
            else:
                c_ = int(pc["C"][k]) if pc["UV"] is None and k < len(pc["C"]) else 0xB4AAA0
                cor = np.broadcast_to(np.array([(c_ >> 16) & 255, (c_ >> 8) & 255, c_ & 255], np.float32), gx.shape + (3,))
            reg = img[y0:y1 + 1, x0:x1 + 1]
            reg[vis] = cor[vis] * luz
            sub[vis] = z[vis]
    return Image.fromarray(np.clip(img, 0, 255).astype(np.uint8))


def main():
    a = argparse.ArgumentParser()
    a.add_argument("char")
    a.add_argument("--fotos")
    a.add_argument("--textura")
    a.add_argument("--rosto", help="a textura do rosto (os rostoTriangulos do perfil, os últimos da cabeça)")
    args = a.parse_args()
    doc, raiz, pecas = carregar(args.char)
    clipes = {c["name"]: c for c in raiz["clips"]}
    W0 = mundo(pecas, clipes.get("parado"), 0)
    pares = costuras(pecas, W0)
    res = {}
    lista = poses_de(raiz)
    for nome, clipe, q in lista:
        W = mundo(pecas, clipe, q)
        pts = pontos(pecas, W)
        for (f, m), (i, j) in pares.items():
            dd = np.linalg.norm(pts[f][i] - pts[m][j], axis=1)
            chave_ = f"{nome}{q}:{f}-{m}"
            res[chave_] = round(float(np.percentile(dd, 95)) * 100, 2)
    tri = sum(len(p["T"]) for p in pecas.values())
    print(f"AVALIAR {tri} triângulos, {len(pares)} costuras, poses {[(n, q) for n, _, q in lista]}")
    for k, v in sorted(res.items(), key=lambda kv: -kv[1])[:12]:
        print(f"AVALIAR abertura {k}: {v} cm")
    if args.fotos:
        from PIL import Image
        tex = ler_textura(args.textura) if args.textura else None
        rosto = ler_textura(args.rosto) if args.rosto else None
        n_rosto = (raiz.get("profile") or {}).get("rostoTriangulos", 0)
        fotos = []
        for nome, clipe, q in lista:
            W = mundo(pecas, clipe, q)
            fotos += [foto(pecas, W, tex, "frente", rosto=rosto, n_rosto=n_rosto),
                      foto(pecas, W, tex, "lado", rosto=rosto, n_rosto=n_rosto)]
        folha = Image.new("RGB", (240 * len(fotos), 360), (0, 0, 0))
        for k, f in enumerate(fotos):
            folha.paste(f, (240 * k, 0))
        folha.save(args.fotos)
        print("AVALIAR fotos:", args.fotos)
    print(json.dumps({"triangulos": tri, "aberturas_cm": res}))


if __name__ == "__main__":
    main()
