"""HL6 (28/11/2026): um NPC do HL2 (Xbox) como ator animado do PS2: o .glb com o esqueleto, os pesos e os clipes.

O .glb é o que o `atores.json` de um projeto aceita (docs/ps2/COMO_CRIAR_JOGOS_PS2.md, seção 60s) e o Core lê pelo
`Ps2Personagem.Ler`, como qualquer personagem com esqueleto. Tudo vem do original:
  - a malha do LOD pedido (o modelo 0 de cada parte, como o skin.py), os pesos do .vvd com os ossos juntados pela regra
    do porte (animacao_npc.juntar_ossos: os dedos e os auxiliares) e no máximo `ossos_por_vertice` por vértice;
  - o esqueleto: só os ossos que ficam; o local de cada um é tirado do mundo (o do ancestral que fica), então os
    juntados no meio da cadeia não mudam nada; a ligação é a pose-para-osso do .mdl;
  - os clipes da engine pelas atividades das sequências do <modelo>_animations (parado, andar, correr, atacar,
    ser atingido, morrer), a `poses_por_segundo` do parâmetro; na mistura (o walk_all, o run_all) a célula do meio.
O eixo: o Source tem X para a frente, Y para a esquerda e Z para cima, em polegadas; o glTF tem o personagem olhando
para +Z, a esquerda em +X e o Y para cima, em metros: (x, y, z) -> (y, z, x) * 0,0254 (uma rotação pura, o
determinante +1; a frente do Source é horária e a do glTF anti-horária, então os triângulos invertem a ordem).

Uso: python tools/hl2/npc_glb.py <modelo> <projeto> [--nome policial] [--lod N]
Saída: <projeto>/assets/atores/<nome>.glb e a linha no <projeto>/atores.json. Uso pessoal: fica fora do git.
"""
from __future__ import annotations

import json
import struct
import sys
from pathlib import Path

import numpy as np

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import animacao, config, mapa, mdl, sequencias, skin

ESCALA = 0.0254
# as linhas levam o vetor do Source ao do glTF: x <- y, y <- z, z <- x
C = np.array([[0.0, 1.0, 0.0], [0.0, 0.0, 1.0], [1.0, 0.0, 0.0]])

# o clipe da engine (o estado da entidade) e as atividades que servem, na ordem de preferência
CLIPES = {
    "parado": ["ACT_IDLE"],
    "andar": ["ACT_WALK"],
    "correr": ["ACT_RUN"],
    "atacar": ["ACT_MELEE_ATTACK_SWING", "ACT_MELEE_ATTACK1", "ACT_RANGE_ATTACK1"],
    "ser atingido": ["ACT_SMALL_FLINCH", "ACT_BIG_FLINCH"],
    "morrer": ["ACT_DIE_FRONTSIDE", "ACT_DIESIMPLE", "ACT_DIE_BACKSIDE"],
}


def _m4(m3x4) -> np.ndarray:
    m = np.eye(4)
    m[:3, :] = np.array(m3x4, dtype=float)
    return m


def _conv(m: np.ndarray) -> np.ndarray:
    """Uma matriz afim do Source (polegadas) no espaço do glTF (metros): A M A^-1, A = escala x C."""
    a = np.eye(4)
    a[:3, :3] = C * ESCALA
    return a @ m @ np.linalg.inv(a)


def _quat(r: np.ndarray) -> list[float]:
    """O quaternion (x, y, z, w) de uma rotação 3x3."""
    t = np.trace(r)
    if t > 0:
        s = np.sqrt(t + 1.0) * 2
        q = [(r[2, 1] - r[1, 2]) / s, (r[0, 2] - r[2, 0]) / s, (r[1, 0] - r[0, 1]) / s, 0.25 * s]
    elif r[0, 0] > r[1, 1] and r[0, 0] > r[2, 2]:
        s = np.sqrt(1.0 + r[0, 0] - r[1, 1] - r[2, 2]) * 2
        q = [0.25 * s, (r[0, 1] + r[1, 0]) / s, (r[0, 2] + r[2, 0]) / s, (r[2, 1] - r[1, 2]) / s]
    elif r[1, 1] > r[2, 2]:
        s = np.sqrt(1.0 + r[1, 1] - r[0, 0] - r[2, 2]) * 2
        q = [(r[0, 1] + r[1, 0]) / s, 0.25 * s, (r[1, 2] + r[2, 1]) / s, (r[0, 2] - r[2, 0]) / s]
    else:
        s = np.sqrt(1.0 + r[2, 2] - r[0, 0] - r[1, 1]) * 2
        q = [(r[0, 2] + r[2, 0]) / s, (r[1, 2] + r[2, 1]) / s, 0.25 * s, (r[1, 0] - r[0, 1]) / s]
    q = np.array(q) / np.linalg.norm(q)
    return [float(v) for v in q]


def _mundo(ossos: list[mdl.Osso], pose: list[tuple]) -> list[np.ndarray]:
    return [_m4(m) for m in skin.matrizes_do_mundo(ossos, pose)]


def _celula_do_meio(seq: dict) -> str:
    """A animação da célula do meio da mistura (o parâmetro mais perto de 0, como o move_yaw do andar para a frente)."""
    mist = seq["mistura"]
    g0, g1 = mist["grade"]
    chaves = mist["chaves"]
    i = int(np.argmin([abs(v) for v in chaves[0]])) if chaves and chaves[0] else g0 // 2
    j = int(np.argmin([abs(v) for v in chaves[1]])) if chaves and len(chaves) > 1 and chaves[1] else g1 // 2
    return mist["animacoes"][j * g0 + i]


def escolher_clipes(arq_anim: str) -> dict[str, tuple[str, bool]]:
    """{clipe da engine: (a animação, repete)} pelas atividades das sequências."""
    d = (config.ARQUIVOS / "zip0_xbox" / "models" / f"{arq_anim}.mdl").read_bytes()
    seqs = sequencias.ler_sequencias(d)
    saida = {}
    for clipe, atividades in CLIPES.items():
        for a in atividades:
            s = next((x for x in seqs if x["atividade"] == a), None)
            if s is not None:
                saida[clipe] = (_celula_do_meio(s), bool(s["laco"]))
                break
    return saida


class _Bin:
    """O buffer do .glb e os accessors."""

    def __init__(self):
        self.dados = bytearray()
        self.views: list[dict] = []
        self.accessors: list[dict] = []

    def acc(self, arr: np.ndarray, tipo: str, comp: int, alvo: int | None = None, minmax: bool = False) -> int:
        while len(self.dados) % 4:
            self.dados.append(0)
        b = arr.tobytes()
        view = {"buffer": 0, "byteOffset": len(self.dados), "byteLength": len(b)}
        if alvo:
            view["target"] = alvo
        self.dados += b
        self.views.append(view)
        n = arr.shape[0]
        a = {"bufferView": len(self.views) - 1, "componentType": comp, "count": n, "type": tipo}
        if minmax:
            flat = arr.reshape(n, -1)
            a["min"] = [float(v) for v in flat.min(axis=0)]
            a["max"] = [float(v) for v in flat.max(axis=0)]
        self.accessors.append(a)
        return len(self.accessors) - 1

    def imagem(self, png: bytes) -> int:
        while len(self.dados) % 4:
            self.dados.append(0)
        self.views.append({"buffer": 0, "byteOffset": len(self.dados), "byteLength": len(png)})
        self.dados += png
        return len(self.views) - 1


def construir(modelo: str, arq_anim: str, lod: int = 0) -> tuple[bytes, dict]:
    """O .glb do NPC e o relatório (os ossos, os vértices, os clipes e de onde veio cada um)."""
    par = json.loads(mapa.PARAMETROS.read_text(encoding="utf-8"))["animacao_npc"]
    juntar, por_vertice, pps = par["juntar_ossos"], par["ossos_por_vertice"], float(par["poses_por_segundo"])
    pasta = config.ARQUIVOS / "zip0_xbox" / "models"
    mdl_bytes = (pasta / f"{modelo}.mdl").read_bytes()
    m = mdl.ler_mdl(mdl_bytes)
    ossos = mdl.ler_ossos(mdl_bytes)
    vvd_bytes = (pasta / f"{modelo}.vvd").read_bytes()
    vvd = mdl.Vvd.ler(vvd_bytes)
    _, malhas = mdl.ler_vtx((pasta / f"{modelo}.xbox.vtx").read_bytes())
    fica = mdl.juntar_ossos(ossos, juntar)
    mantidos = [k for k in range(len(ossos)) if fica[k] == k]
    if len(mantidos) > par["ossos_max"]:
        raise ValueError(f"{modelo}: {len(mantidos)} ossos depois de juntar; a VU1 aceita {par['ossos_max']}")
    junta = {k: i for i, k in enumerate(mantidos)}

    def pai_que_fica(k: int) -> int:
        p = ossos[k].pai
        while p >= 0 and fica[p] != p:
            p = ossos[p].pai
        return p

    pais = [pai_que_fica(k) for k in mantidos]

    def locais(mundo: list[np.ndarray]) -> list[np.ndarray]:
        return [_conv(np.linalg.inv(mundo[p]) @ mundo[k] if p >= 0 else mundo[k]) for k, p in zip(mantidos, pais)]

    repouso = locais(_mundo(ossos, [(o.posicao, o.quaternion) for o in ossos]))

    # a malha: um vértice por vértice do .vvd usado; os triângulos por textura (a engine usa uma textura só: a com mais
    # triângulos; o resto vai sem textura, com a cor branca)
    ini = struct.unpack_from("<i", vvd_bytes, 56)[0]
    ordem = vvd.ordem_do_lod(lod)
    por_tex: dict[str, list[list[int]]] = {}
    for mm_vtx in malhas:
        if mm_vtx.lod != lod or mm_vtx.modelo != 0 or not m.partes[mm_vtx.parte]:
            continue
        mod = m.partes[mm_vtx.parte][0]
        mm = mod.malhas[mm_vtx.malha]
        tex = m.texturas[m.peles[0][mm.material]]
        lista = por_tex.setdefault(tex, [])
        for tri in mm_vtx.triangulos:
            vs = [ordem[mod.base + mm.deslocamento + i] for i in tri]
            lista.append([vs[0], vs[2], vs[1]])  # a frente horária do Source vira a anti-horária do glTF
    if not por_tex:
        raise ValueError(f"{modelo}: o LOD {lod} não tem triângulos")
    usados = sorted({v for tris in por_tex.values() for t in tris for v in t})
    novo = {v: i for i, v in enumerate(usados)}
    pos = np.zeros((len(usados), 3), np.float32)
    uv = np.zeros((len(usados), 2), np.float32)
    jn = np.zeros((len(usados), 4), np.uint16)
    pw = np.zeros((len(usados), 4), np.float32)
    cortados = 0
    for i, v in enumerate(usados):
        o = ini + v * mdl.TAM_VERTICE_VVD
        pesos = struct.unpack_from("<3f", vvd_bytes, o)
        idx = struct.unpack_from("<3B", vvd_bytes, o + 12)
        juntos: dict[int, float] = {}
        for k in range(vvd_bytes[o + 15]):
            if pesos[k] > 0:
                juntos[fica[idx[k]]] = juntos.get(fica[idx[k]], 0.0) + pesos[k]
        par_ = sorted(juntos.items(), key=lambda kv: -kv[1])
        if len(par_) > por_vertice:
            cortados += 1
            par_ = par_[:por_vertice]
        soma = sum(w for _, w in par_) or 1.0
        for k, (b, w) in enumerate(par_):
            jn[i, k] = junta[b]
            pw[i, k] = w / soma
        pos[i] = C @ np.array(vvd.posicoes[v]) * ESCALA
        uv[i] = vvd.uvs[v]
    ib = np.array([_conv(_m4([o_ for o_ in (tuple(ossos[k].pose_para_osso[r * 4:r * 4 + 4]) for r in range(3))])).T
                   for k in mantidos], np.float32)

    b = _Bin()
    gl: dict = {"asset": {"version": "2.0", "generator": "tools/hl2/npc_glb.py (o porte do HL2, uso pessoal)"},
                "scene": 0, "scenes": [{"nodes": []}], "nodes": [], "meshes": [], "skins": [], "animations": []}
    for i, k in enumerate(mantidos):
        loc = repouso[i]
        gl["nodes"].append({"name": ossos[k].nome, "translation": [float(x) for x in loc[:3, 3]], "rotation": _quat(loc[:3, :3])})
    for i, p in enumerate(pais):
        if p >= 0:
            gl["nodes"][junta[p]].setdefault("children", []).append(i)
        else:
            gl["scenes"][0]["nodes"].append(i)
    a_pos = b.acc(pos, "VEC3", 5126, 34962, minmax=True)
    a_uv = b.acc(uv, "VEC2", 5126, 34962)
    a_jn = b.acc(jn, "VEC4", 5123, 34962)
    a_pw = b.acc(pw, "VEC4", 5126, 34962)
    texturas = sorted(por_tex, key=lambda t: -len(por_tex[t]))
    png = skin._textura_do_modelo(modelo, texturas[0])
    materiais = [{"name": texturas[0], "pbrMetallicRoughness": {"metallicFactor": 0.0}}, {"name": "sem textura", "pbrMetallicRoughness": {"metallicFactor": 0.0}}]
    if png:
        gl["images"] = [{"bufferView": b.imagem(Path(png).read_bytes()), "mimeType": "image/png"}]
        gl["textures"] = [{"source": 0}]
        materiais[0]["pbrMetallicRoughness"]["baseColorTexture"] = {"index": 0}
    gl["materials"] = materiais
    prims = []
    for n, tex in enumerate(texturas):
        idx = np.array([[novo[v] for v in t] for t in por_tex[tex]], np.uint32).reshape(-1)
        prims.append({"attributes": {"POSITION": a_pos, "TEXCOORD_0": a_uv, "JOINTS_0": a_jn, "WEIGHTS_0": a_pw},
                      "indices": b.acc(idx, "SCALAR", 5125, 34963), "material": 0 if n == 0 else 1})
    gl["meshes"].append({"name": modelo, "primitives": prims})
    gl["skins"].append({"joints": list(range(len(mantidos))), "inverseBindMatrices": b.acc(ib, "MAT4", 5126)})
    no_malha = len(gl["nodes"])
    gl["nodes"].append({"name": modelo, "mesh": 0, "skin": 0})
    gl["scenes"][0]["nodes"].append(no_malha)

    # os clipes
    am, aa, ossos_anim, anims = animacao.carregar(arq_anim)
    por_nome = {o.nome: k for k, o in enumerate(ossos_anim)}
    rel_clipes = {}
    for clipe, (nome_anim, laco) in escolher_clipes(arq_anim).items():
        anim = next(x for x in anims if x.nome == nome_anim)
        duracao = max(1, anim.quadros - 1) / anim.fps
        n_poses = max(2, round(duracao * pps) + (0 if laco else 1))
        tempos, rots, trans = [], [], []
        for p in range(n_poses):
            quadro = min(anim.quadros - 1, round(p * (anim.quadros - 1) / max(1, n_poses - (0 if laco else 1))))
            pa = animacao.pose(am, aa, anim, quadro, ossos_anim)
            pose = [pa[por_nome[o.nome]] if o.nome in por_nome else (o.posicao, o.quaternion) for o in ossos]
            loc = locais(_mundo(ossos, pose))
            tempos.append(p / pps)
            rots.append([_quat(x[:3, :3]) for x in loc])
            trans.append([x[:3, 3] for x in loc])
        t = b.acc(np.array(tempos, np.float32), "SCALAR", 5126, minmax=True)
        amostras, canais = [], []
        for i in range(len(mantidos)):
            r = b.acc(np.array([q[i] for q in rots], np.float32), "VEC4", 5126)
            tr = b.acc(np.array([x[i] for x in trans], np.float32), "VEC3", 5126)
            for saida, caminho in ((r, "rotation"), (tr, "translation")):
                amostras.append({"input": t, "output": saida, "interpolation": "LINEAR"})
                canais.append({"sampler": len(amostras) - 1, "target": {"node": i, "path": caminho}})
        gl["animations"].append({"name": clipe, "samplers": amostras, "channels": canais, "extras": {"laco": laco, "origem": nome_anim}})
        rel_clipes[clipe] = {"animacao": nome_anim, "repete": laco, "poses": n_poses, "segundos": round(duracao, 2)}

    altura = float(pos[:, 1].max() - pos[:, 1].min())
    gl["scenes"][0]["extras"] = {"altura": round(altura, 3)}
    gl["buffers"] = [{"byteLength": len(b.dados)}]
    gl["bufferViews"], gl["accessors"] = b.views, b.accessors
    js = json.dumps(gl, ensure_ascii=False).encode("utf-8")
    js += b" " * (-len(js) % 4)
    while len(b.dados) % 4:
        b.dados.append(0)
    glb = struct.pack("<III", 0x46546C67, 2, 12 + 8 + len(js) + 8 + len(b.dados))
    glb += struct.pack("<II", len(js), 0x4E4F534A) + js + struct.pack("<II", len(b.dados), 0x004E4942) + bytes(b.dados)
    rel = {"modelo": modelo, "animacoes": arq_anim, "lod": lod, "ossos": len(mantidos), "ossos_no_mdl": len(ossos),
           "vertices": len(usados), "triangulos": sum(len(x) for x in por_tex.values()), "texturas": texturas,
           "textura_usada": png, "vertices_cortados_para_2_ossos": cortados, "altura_m": round(altura, 3), "clipes": rel_clipes,
           "bytes": len(glb)}
    return glb, rel


def main(argv: list[str]) -> int:
    import argparse
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("modelo")
    ap.add_argument("projeto")
    ap.add_argument("--nome", default=None)
    ap.add_argument("--animacoes", default=None, help="o arquivo de animações (padrão: <modelo>_animations)")
    ap.add_argument("--lod", type=int, default=0)
    a = ap.parse_args(argv)
    nome = a.nome or a.modelo
    glb, rel = construir(a.modelo, a.animacoes or f"{a.modelo}_animations", a.lod)
    proj = Path(a.projeto)
    destino = proj / "assets" / "atores" / f"{nome}.glb"
    destino.parent.mkdir(parents=True, exist_ok=True)
    destino.write_bytes(glb)
    lista_p = proj / "atores.json"
    lista = json.loads(lista_p.read_text(encoding="utf-8")) if lista_p.exists() else []
    lista = [x for x in lista if x.get("nome") != nome] + [{"nome": nome, "fonte": f"assets/atores/{nome}.glb", "altura": rel["altura_m"]}]
    lista_p.write_text(json.dumps(lista, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    (destino.with_suffix(".json")).write_text(json.dumps(rel, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    print(json.dumps(rel, ensure_ascii=False, indent=1))
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))
