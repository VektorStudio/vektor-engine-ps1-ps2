"""O personagem.glb (glTF 2.0 binário), código próprio: a malha com o UV, os 2 ossos e os 2 pesos de cada vértice, a
textura PNG dentro do arquivo, o esqueleto (um nó por osso, com os nomes que o Studio reconhece) e os clipes (a rotação
de cada osso e a translação do quadril, 30 quadros por segundo, interpolação linear). É o que o Ps2Personagem do Studio
lê (o skin vai para a VU1 no jogo).
"""
from __future__ import annotations

import json
import struct

import numpy as np

from . import esqueleto as E


class _Buffer:
    def __init__(self):
        self.dados = bytearray()
        self.views: list[dict] = []
        self.acessores: list[dict] = []

    def vista(self, b: bytes, alvo: int | None = None) -> int:
        while len(self.dados) % 4:
            self.dados.append(0)
        v = {"buffer": 0, "byteOffset": len(self.dados), "byteLength": len(b)}
        if alvo is not None:
            v["target"] = alvo
        self.dados += b
        self.views.append(v)
        return len(self.views) - 1

    def acessor(self, a: np.ndarray, tipo: str, comp: int, alvo: int | None = None, minmax: bool = False, normalizado: bool = False) -> int:
        dt = {5126: "<f4", 5123: "<u2", 5121: "u1", 5125: "<u4"}[comp]
        arr = np.ascontiguousarray(a, dtype=dt)
        v = self.vista(arr.tobytes(), alvo)
        n = arr.shape[0]
        d = {"bufferView": v, "componentType": comp, "count": int(n), "type": tipo}
        if normalizado:
            d["normalized"] = True
        if minmax:
            r = arr.reshape(n, -1)
            d["min"] = [float(x) for x in r.min(axis=0)]
            d["max"] = [float(x) for x in r.max(axis=0)]
        self.acessores.append(d)
        return len(self.acessores) - 1


def gravar(caminho: str, v: np.ndarray, f: np.ndarray, uv: np.ndarray, ossos: np.ndarray, pesos: np.ndarray, rest: np.ndarray,
           textura_png: bytes | None, clipes: list[dict], normais: np.ndarray | None = None, nome: str = "personagem",
           morphs: list[tuple[str, np.ndarray]] | None = None) -> None:
    """clipes: [{"nome", "tempos" (k,), "rotacoes" (k, 25, 4) locais, "quadril" (k, 3)}]. morphs: [(o nome, o delta (n, 3)
    de cada vértice no espaço de ligação)]: os alvos de morph da malha (as expressões do rosto, DT-136), com os nomes em
    extras.targetNames (como o Blender grava e o Ps2Personagem lê) e os pesos começando em 0."""
    B = _Buffer()
    n = len(v)
    pos = B.acessor(v.astype(np.float32), "VEC3", 5126, 34962, minmax=True)
    atributos = {"POSITION": pos}
    if normais is not None:
        atributos["NORMAL"] = B.acessor(normais.astype(np.float32), "VEC3", 5126, 34962)
    atributos["TEXCOORD_0"] = B.acessor(uv.astype(np.float32), "VEC2", 5126, 34962)
    j4 = np.zeros((n, 4), np.uint8)
    w4 = np.zeros((n, 4), np.float32)
    j4[:, :2] = ossos
    w4[:, :2] = pesos
    w4 /= w4.sum(axis=1, keepdims=True)
    atributos["JOINTS_0"] = B.acessor(j4, "VEC4", 5121, 34962)
    atributos["WEIGHTS_0"] = B.acessor(w4, "VEC4", 5126, 34962)
    idx = B.acessor(f.reshape(-1).astype(np.uint16 if n < 65536 else np.uint32), "SCALAR", 5123 if n < 65536 else 5125, 34963)
    alvos = [{"POSITION": B.acessor(np.asarray(d, np.float32), "VEC3", 5126, 34962, minmax=True)} for _, d in (morphs or [])]

    nos: list[dict] = []
    jr = E.juntas_repouso(rest)
    for b, (nome_osso, j, _, pai) in enumerate(E.OSSOS):
        t = jr[b] if pai < 0 else jr[b] - jr[pai]
        nos.append({"name": nome_osso, "translation": [float(x) for x in t]})
    for b, (_, _, _, pai) in enumerate(E.OSSOS):
        if pai >= 0:
            nos[pai].setdefault("children", []).append(b)
    inv = np.zeros((E.N_OSSOS, 16), np.float32)
    for b in range(E.N_OSSOS):
        m = np.eye(4)
        m[:3, 3] = -jr[b]
        inv[b] = m.T.reshape(-1)  # o glTF guarda por coluna
    ib = B.acessor(inv, "MAT4", 5126)
    no_malha = len(nos)
    nos.append({"name": nome, "mesh": 0, "skin": 0})

    gltf: dict = {
        "asset": {"version": "2.0", "generator": "Vektor Engine - captura_pc"},
        "scene": 0,
        "scenes": [{"nodes": [0, no_malha]}],
        "nodes": nos,
        "meshes": [{"name": nome, "primitives": [{"attributes": atributos, "indices": idx, "mode": 4, "material": 0}]}],
        "skins": [{"joints": list(range(E.N_OSSOS)), "inverseBindMatrices": ib, "skeleton": 0}],
        "materials": [{"name": nome, "pbrMetallicRoughness": {"baseColorFactor": [1, 1, 1, 1], "metallicFactor": 0.0, "roughnessFactor": 1.0}}],
    }
    if alvos:
        gltf["meshes"][0]["primitives"][0]["targets"] = alvos
        gltf["meshes"][0]["weights"] = [0.0] * len(alvos)
        gltf["meshes"][0]["extras"] = {"targetNames": [nm for nm, _ in morphs]}
    if textura_png:
        img = B.vista(textura_png)
        gltf["images"] = [{"bufferView": img, "mimeType": "image/png"}]
        gltf["samplers"] = [{"magFilter": 9728, "minFilter": 9728, "wrapS": 33071, "wrapT": 33071}]
        gltf["textures"] = [{"source": 0, "sampler": 0}]
        gltf["materials"][0]["pbrMetallicRoughness"]["baseColorTexture"] = {"index": 0}
    anims = []
    for c in clipes:
        tempos = np.asarray(c["tempos"], np.float32)
        ent = B.acessor(tempos, "SCALAR", 5126, minmax=True)
        samplers, canais = [], []
        rot = np.asarray(c["rotacoes"], np.float32)
        for b in range(E.N_OSSOS):
            out = B.acessor(rot[:, b, :], "VEC4", 5126)
            samplers.append({"input": ent, "output": out, "interpolation": "LINEAR"})
            canais.append({"sampler": len(samplers) - 1, "target": {"node": b, "path": "rotation"}})
        tr = B.acessor(np.asarray(c["quadril"], np.float32), "VEC3", 5126)
        samplers.append({"input": ent, "output": tr, "interpolation": "LINEAR"})
        canais.append({"sampler": len(samplers) - 1, "target": {"node": 0, "path": "translation"}})
        anims.append({"name": c["nome"], "samplers": samplers, "channels": canais})
    if anims:
        gltf["animations"] = anims
    gltf["bufferViews"] = B.views
    gltf["accessors"] = B.acessores
    gltf["buffers"] = [{"byteLength": len(B.dados)}]
    js = json.dumps(gltf, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    js += b" " * ((4 - len(js) % 4) % 4)
    binario = bytes(B.dados) + b"\0" * ((4 - len(B.dados) % 4) % 4)
    total = 12 + 8 + len(js) + 8 + len(binario)
    with open(caminho, "wb") as fh:
        fh.write(struct.pack("<4sII", b"glTF", 2, total))
        fh.write(struct.pack("<I4s", len(js), b"JSON"))
        fh.write(js)
        fh.write(struct.pack("<I4s", len(binario), b"BIN\0"))
        fh.write(binario)


def ler(caminho: str) -> tuple[dict, bytes]:
    """O JSON e o pedaço binário de um .glb (para os testes conferirem)."""
    d = open(caminho, "rb").read()
    magia, versao, total = struct.unpack_from("<4sII", d, 0)
    if magia != b"glTF" or versao != 2 or total != len(d):
        raise ValueError("não é um GLB 2.0 inteiro")
    tj, tipo = struct.unpack_from("<I4s", d, 12)
    js = json.loads(d[20:20 + tj])
    o = 20 + tj
    tb, tipo2 = struct.unpack_from("<I4s", d, o)
    return js, d[o + 8:o + 8 + tb]
