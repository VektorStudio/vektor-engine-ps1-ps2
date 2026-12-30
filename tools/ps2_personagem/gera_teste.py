"""Gera o personagem de teste do modelo3d de PS2 (feito aqui, sem material de terceiros): personagem_teste.glb.

Um GLB (glTF 2.0) com skin, para provar o leitor do Studio (Ps2Personagem) e o skin no PS2 (PERSIA):
- 2 ossos: "raiz" na origem e "braco" em (0, 1, 0), filho da raiz; as matrizes inversas de ligação são a identidade e a
  translação (0, -1, 0);
- a malha: uma coluna de 0,5 x 2 x 0,5 m (12 triângulos), Y para cima; os vértices de baixo com peso 1 na raiz e os de
  cima com 0,75 no braço e 0,25 na raiz (2 ossos por vértice);
- a textura: um xadrez 8x8 vermelho e azul (PNG dentro do GLB), com o S,T de cada face indo de 0 a 1;
- 3 animações: "parado" (nada se mexe, 1 s), "andar" (o braço gira em Z: 0, 90 graus em 0,5 s, 0 em 1 s) e "pular" (a
  raiz sobe 0,5 m em 0,5 s);
- 2 alvos de morph (DT-102, os nomes em extras.targetNames, como o Blender grava): "esticar" (os vértices de cima sobem
  0,5 m) e "alargar" (cada vértice anda 0,1 m para fora em X).
Uso: python tools/ps2_personagem/gera_teste.py <pasta de saída>
"""
import json
import math
import struct
import sys
import zlib
from pathlib import Path


def png_xadrez(lado=8):
    linhas = b""
    for y in range(lado):
        linhas += b"\0" + b"".join(bytes((200, 30, 30)) if (x + y) & 1 else bytes((30, 60, 200)) for x in range(lado))
    def pedaco(t, d):
        return struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d) & 0xFFFFFFFF)
    return (b"\x89PNG\r\n\x1a\n" + pedaco(b"IHDR", struct.pack(">IIBBBBB", lado, lado, 8, 2, 0, 0, 0))
            + pedaco(b"IDAT", zlib.compress(linhas)) + pedaco(b"IEND", b""))


def glb():
    l, a = 0.25, 2.0
    cantos = [(x, y, z) for z in (-l, l) for y in (0.0, a) for x in (-l, l)]  # bit 0 = x, bit 1 = y, bit 2 = z
    faces = [(4, 5, 7, 6), (1, 0, 2, 3), (0, 4, 6, 2), (5, 1, 3, 7), (6, 7, 3, 2), (0, 1, 5, 4)]
    pos, uv, juntas, pesos = [], [], [], []
    for f in faces:
        for k, (c, (u, v)) in enumerate(zip((f[0], f[1], f[2], f[0], f[2], f[3]), ((0, 1), (1, 1), (1, 0), (0, 1), (1, 0), (0, 0)))):
            p = cantos[c]
            pos.append(p)
            uv.append((u, v))
            if p[1] > 0.5:
                juntas.append((1, 0, 0, 0))
                pesos.append((0.75, 0.25, 0.0, 0.0))
            else:
                juntas.append((0, 0, 0, 0))
                pesos.append((1.0, 0.0, 0.0, 0.0))
    n = len(pos)
    bin_ = bytearray()
    vistas, acessores = [], []

    def acrescentar(dados, tipo, comp, count, extra=None):
        while len(bin_) % 4:
            bin_.append(0)
        vistas.append({"buffer": 0, "byteOffset": len(bin_), "byteLength": len(dados)})
        bin_.extend(dados)
        a_ = {"bufferView": len(vistas) - 1, "componentType": comp, "count": count, "type": tipo}
        if extra:
            a_.update(extra)
        acessores.append(a_)
        return len(acessores) - 1

    mn = [min(p[i] for p in pos) for i in range(3)]
    mx = [max(p[i] for p in pos) for i in range(3)]
    a_pos = acrescentar(b"".join(struct.pack("<3f", *p) for p in pos), "VEC3", 5126, n, {"min": mn, "max": mx})
    a_uv = acrescentar(b"".join(struct.pack("<2f", *p) for p in uv), "VEC2", 5126, n)
    a_j = acrescentar(b"".join(struct.pack("<4B", *p) for p in juntas), "VEC4", 5121, n)
    a_w = acrescentar(b"".join(struct.pack("<4f", *p) for p in pesos), "VEC4", 5126, n)
    ident = [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]
    menos1 = [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, -1, 0, 1]  # coluna a coluna: a translação (0, -1, 0)
    a_ib = acrescentar(struct.pack("<32f", *ident, *menos1), "MAT4", 5126, 2)
    # os alvos de morph: o delta de cada vértice
    esticar = [(0.0, 0.5 if p[1] > 0.5 else 0.0, 0.0) for p in pos]
    alargar = [(0.1 if p[0] > 0 else -0.1, 0.0, 0.0) for p in pos]
    alvos = []
    for d in (esticar, alargar):
        dmn = [min(x[i] for x in d) for i in range(3)]
        dmx = [max(x[i] for x in d) for i in range(3)]
        alvos.append({"POSITION": acrescentar(b"".join(struct.pack("<3f", *x) for x in d), "VEC3", 5126, n, {"min": dmn, "max": dmx})})
    # as animações
    t3 = acrescentar(struct.pack("<3f", 0.0, 0.5, 1.0), "SCALAR", 5126, 3, {"min": [0.0], "max": [1.0]})
    t2 = acrescentar(struct.pack("<2f", 0.0, 1.0), "SCALAR", 5126, 2, {"min": [0.0], "max": [1.0]})
    tp = acrescentar(struct.pack("<2f", 0.0, 0.5), "SCALAR", 5126, 2, {"min": [0.0], "max": [0.5]})
    s45 = math.sin(math.radians(45))
    rot_andar = acrescentar(struct.pack("<12f", 0, 0, 0, 1, 0, 0, s45, s45, 0, 0, 0, 1), "VEC4", 5126, 3)
    rot_parado = acrescentar(struct.pack("<8f", 0, 0, 0, 1, 0, 0, 0, 1), "VEC4", 5126, 2)
    tr_pulo = acrescentar(struct.pack("<6f", 0, 0, 0, 0, 0.5, 0), "VEC3", 5126, 2)
    png = png_xadrez()
    while len(bin_) % 4:
        bin_.append(0)
    vistas.append({"buffer": 0, "byteOffset": len(bin_), "byteLength": len(png)})
    bin_.extend(png)
    v_png = len(vistas) - 1
    while len(bin_) % 4:
        bin_.append(0)

    def anim(nome, no, caminho, t, v):
        return {"name": nome, "samplers": [{"input": t, "output": v, "interpolation": "LINEAR"}],
                "channels": [{"sampler": 0, "target": {"node": no, "path": caminho}}]}

    j = {
        "asset": {"version": "2.0", "generator": "PS1 Engine Studio gera_teste.py"},
        "scene": 0, "scenes": [{"nodes": [0, 2]}],
        "nodes": [{"name": "raiz", "children": [1]}, {"name": "braco", "translation": [0, 1, 0]},
                  {"name": "corpo", "mesh": 0, "skin": 0}],
        "skins": [{"joints": [0, 1], "inverseBindMatrices": a_ib}],
        "meshes": [{"primitives": [{"attributes": {"POSITION": a_pos, "TEXCOORD_0": a_uv, "JOINTS_0": a_j, "WEIGHTS_0": a_w}, "material": 0,
                                    "targets": alvos}],
                    "weights": [0.0, 0.0], "extras": {"targetNames": ["esticar", "alargar"]}}],
        "materials": [{"pbrMetallicRoughness": {"baseColorFactor": [1, 1, 1, 1], "baseColorTexture": {"index": 0}}}],
        "textures": [{"source": 0}],
        "images": [{"bufferView": v_png, "mimeType": "image/png"}],
        "animations": [anim("parado", 0, "rotation", t2, rot_parado), anim("andar", 1, "rotation", t3, rot_andar),
                       anim("pular", 0, "translation", tp, tr_pulo)],
        "accessors": acessores, "bufferViews": vistas, "buffers": [{"byteLength": len(bin_)}],
    }
    js = json.dumps(j, separators=(",", ":")).encode()
    while len(js) % 4:
        js += b" "
    corpo = struct.pack("<I", len(js)) + b"JSON" + js + struct.pack("<I", len(bin_)) + b"BIN\0" + bytes(bin_)
    return b"glTF" + struct.pack("<II", 2, 12 + len(corpo)) + corpo


saida = Path(sys.argv[1])
saida.mkdir(parents=True, exist_ok=True)
d = glb()
(saida / "personagem_teste.glb").write_bytes(d)
print("ok", len(d))
