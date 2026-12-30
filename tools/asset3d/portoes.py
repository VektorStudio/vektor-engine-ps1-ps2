"""AG8 (28/11/2026): os portões por etapa de um asset de IA. Cada portão mede e decide PASSA, REPROVA ou REVISÃO; o que
não passa nem reprova vai para a revisão do usuário (a pose e a imagem que vai para o disco são decisão dele, regras 6
e 13). Os números de corte estão em CRITERIOS, num lugar só.

    python tools/asset3d/portoes.py --imagem origem.png --glb modelo.glb [--tipo personagem|objeto] [--console ps2|ps1]
                                    [--projeto projects_ps2/Jogo] [--json]

  imagem:  o fundo branco liso (a borda), uma figura só e, no personagem, a pose da regra 13 (o vão até a axila entre
           cada braço e o tronco e o vão entre as pernas, contados por linha na silhueta);
  malha:   os triângulos contra o teto do console e as peças soltas (vértices juntados pela posição);
  uv:      as coordenadas dentro de 0..1;
  textura: o lado quadrado em potência de 2 (32 a 256) e até 256 cores;
  rig:     o esqueleto (skin), os ossos e os pesos por vértice;
  engine:  os vértices e a VRAM das texturas (8 bits) contra o teto do modelo da engine;
  disco:   o asset no ASSET_MANIFEST.json do jogo com licença que deixa distribuir (AG6).
Sai com 1 se algum portão reprova.
"""
import argparse
import io
import json
import os
import struct
import sys

from PIL import Image

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "verify"))

PASSA, REPROVA, REVISAO = "PASSA", "REPROVA", "REVISÃO"

CRITERIOS = {
    "fundo_passa": 0.97, "fundo_reprova": 0.80,       # a fração da borda quase branca (R, G e B >= 235)
    "figura_area_min": 0.005,                          # a peça que conta como figura (fração da imagem)
    "axila_linhas": 0.25, "pernas_linhas": 0.50,      # a fração das linhas da faixa com o vão
    "tris": {"ps2": 4500, "ps1": 3000}, "tris_folga": 2.0,   # Ps2Personagem.MaxVerts/3; Ps1Budget.PoligonosLimite
    "verts_engine": {"ps2": 13500, "ps1": 9000},
    "vram_textura": {"ps2": 256 * 256 + 1024, "ps1": 256 * 256 + 512},
    "ossos_max": 64,
}


def portao(nome, estado, medida, criterio):
    return {"portao": nome, "estado": estado, "medida": medida, "criterio": criterio}


# ------------------------------------------------------------------ a imagem
def _mascara(im):
    """A silhueta: o que não é quase branco (o fundo das regras 6 e 7)."""
    g = im.convert("RGB")
    w, h = g.size
    px = g.load()
    return [[min(px[x, y]) < 235 for x in range(w)] for y in range(h)], w, h


def _pecas(m, w, h, area_min):
    vistos = [[False] * w for _ in range(h)]
    n = 0
    for y in range(h):
        for x in range(w):
            if m[y][x] and not vistos[y][x]:
                pilha, area = [(x, y)], 0
                vistos[y][x] = True
                while pilha:
                    cx, cy = pilha.pop()
                    area += 1
                    for nx, ny in ((cx + 1, cy), (cx - 1, cy), (cx, cy + 1), (cx, cy - 1)):
                        if 0 <= nx < w and 0 <= ny < h and m[ny][nx] and not vistos[ny][nx]:
                            vistos[ny][nx] = True
                            pilha.append((nx, ny))
                if area >= area_min * w * h:
                    n += 1
    return n


def _corridas(linha):
    n, dentro = 0, False
    for v in linha:
        if v and not dentro:
            n += 1
        dentro = v
    return n


def portoes_imagem(caminho, personagem):
    im = Image.open(caminho)
    im.thumbnail((256, 256))  # a medida não precisa da resolução inteira
    m, w, h = _mascara(im)
    borda = [m[0][x] for x in range(w)] + [m[h - 1][x] for x in range(w)] + [m[y][0] for y in range(h)] + [m[y][w - 1] for y in range(h)]
    branco = 1 - sum(borda) / len(borda)
    r = [portao("imagem: fundo branco liso", PASSA if branco >= CRITERIOS["fundo_passa"] else REPROVA if branco < CRITERIOS["fundo_reprova"] else REVISAO,
                f"{branco:.1%} da borda branca", f">= {CRITERIOS['fundo_passa']:.0%} passa; < {CRITERIOS['fundo_reprova']:.0%} reprova")]
    n = _pecas(m, w, h, CRITERIOS["figura_area_min"])
    r.append(portao("imagem: uma figura só", PASSA if n == 1 else REVISAO, f"{n} figura(s)", "1 passa; mais vai para a revisão"))
    if personagem:
        linhas = [y for y in range(h) if any(m[y])]
        if not linhas:
            r.append(portao("imagem: pose da regra 13", REPROVA, "imagem vazia", "a figura inteira"))
            return r
        y0, y1 = linhas[0], linhas[-1]
        alt = y1 - y0

        def fracao(a, b, corridas):
            faixa = range(y0 + int(a * alt), y0 + int(b * alt))
            return sum(1 for y in faixa if _corridas(m[y]) >= corridas) / max(1, len(faixa))

        axila = fracao(0.30, 0.50, 3)   # o braço, o tronco e o outro braço separados
        pernas = fracao(0.80, 0.95, 2)  # as duas pernas separadas
        ok = axila >= CRITERIOS["axila_linhas"] and pernas >= CRITERIOS["pernas_linhas"]
        r.append(portao("imagem: pose da regra 13", PASSA if ok else REVISAO,
                        f"vão da axila em {axila:.0%} das linhas do tronco; vão das pernas em {pernas:.0%} das linhas de baixo",
                        f"axila >= {CRITERIOS['axila_linhas']:.0%} e pernas >= {CRITERIOS['pernas_linhas']:.0%}; senão o usuário confere"))
    return r


# ------------------------------------------------------------------ o glTF binário
def ler_glb(caminho):
    with open(caminho, "rb") as f:
        dados = f.read()
    if dados[:4] != b"glTF":
        raise ValueError(f"{caminho} não é um .glb")
    pos, js, binario = 12, None, b""
    while pos < len(dados):
        tam, tipo = struct.unpack_from("<II", dados, pos)
        pedaco = dados[pos + 8:pos + 8 + tam]
        if tipo == 0x4E4F534A:
            js = json.loads(pedaco)
        elif tipo == 0x004E4942:
            binario = pedaco
        pos += 8 + tam
    return js, binario


_COMP = {5120: "b", 5121: "B", 5122: "h", 5123: "H", 5125: "I", 5126: "f"}
_N = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}


def acessor(js, binario, i):
    a = js["accessors"][i]
    bv = js["bufferViews"][a["bufferView"]]
    n, c = _N[a["type"]], _COMP[a["componentType"]]
    tam = struct.calcsize("<" + c) * n
    passo = bv.get("byteStride", tam)
    base = bv.get("byteOffset", 0) + a.get("byteOffset", 0)
    return [struct.unpack_from("<" + c * n, binario, base + k * passo) for k in range(a["count"])]


def portoes_glb(caminho, console, personagem):
    js, binario = ler_glb(caminho)
    tris, verts, pecas_pos, uv_min, uv_max, tem_pesos = 0, 0, {}, [1e9, 1e9], [-1e9, -1e9], True
    pai = {}

    def achar(x):
        while pai.setdefault(x, x) != x:
            pai[x] = pai[pai[x]]
            x = pai[x]
        return x

    for mesh in js.get("meshes", []):
        for p in mesh["primitives"]:
            at = p["attributes"]
            pos = acessor(js, binario, at["POSITION"])
            chaves = [tuple(round(v, 4) for v in q) for q in pos]  # a costura da UV duplica o vértice: junta pela posição
            idx = [i[0] for i in acessor(js, binario, p["indices"])] if "indices" in p else list(range(len(pos)))
            verts += len(pos)
            tris += len(idx) // 3
            for k in range(0, len(idx) - 2, 3):
                a, b, c = (chaves[idx[k]], chaves[idx[k + 1]], chaves[idx[k + 2]])
                pai[achar(b)] = achar(a)
                pai[achar(c)] = achar(a)
            if "TEXCOORD_0" in at:
                for u, v in acessor(js, binario, at["TEXCOORD_0"]):
                    uv_min = [min(uv_min[0], u), min(uv_min[1], v)]
                    uv_max = [max(uv_max[0], u), max(uv_max[1], v)]
            tem_pesos = tem_pesos and "JOINTS_0" in at and "WEIGHTS_0" in at
    pecas = len({achar(k) for k in list(pai)})
    teto = CRITERIOS["tris"][console]
    r = [portao("malha: triângulos", PASSA if tris <= teto else REVISAO if tris <= teto * CRITERIOS["tris_folga"] else REPROVA,
                f"{tris} triângulos, {pecas} peça(s) solta(s)",
                f"<= {teto} passa; até {CRITERIOS['tris_folga']:.0f}x a redução do build resolve (revisão); acima reprova")]
    if uv_max[0] < -1e8:
        r.append(portao("uv: dentro de 0..1", REVISAO, "sem TEXCOORD_0", "a malha sem UV usa a cor por vértice"))
    else:
        dentro = uv_min[0] >= -0.001 and uv_min[1] >= -0.001 and uv_max[0] <= 1.001 and uv_max[1] <= 1.001
        r.append(portao("uv: dentro de 0..1", PASSA if dentro else REVISAO,
                        f"u {uv_min[0]:.3f}..{uv_max[0]:.3f}, v {uv_min[1]:.3f}..{uv_max[1]:.3f}", "0..1 passa; fora (repetição) o usuário confere"))
    vram = 0
    for i, img in enumerate(js.get("images", [])):
        bv = js["bufferViews"][img["bufferView"]]
        im = Image.open(io.BytesIO(binario[bv.get("byteOffset", 0):bv.get("byteOffset", 0) + bv["byteLength"]]))
        w, h = im.size
        cores = len(im.convert("RGB").getcolors(1 << 24) or [])
        pot = w == h and w & (w - 1) == 0
        estado = PASSA if pot and 32 <= w <= 256 and cores <= 256 else REPROVA if not pot else REVISAO
        r.append(portao(f"textura {i}: lado e cores", estado, f"{w}x{h}, {cores} cores",
                        "quadrada, potência de 2, 32 a 256 e até 256 cores passa; maior ou mais cores o build reduz (revisão)"))
        vram += min(w, 256) * min(h, 256) + 1024
    skins = js.get("skins", [])
    ossos = len(skins[0]["joints"]) if skins else 0
    if not skins:
        r.append(portao("rig: esqueleto e pesos", REPROVA if personagem else PASSA, "sem esqueleto", "o personagem precisa do rig; o objeto não"))
    else:
        ok = ossos <= CRITERIOS["ossos_max"] and tem_pesos
        r.append(portao("rig: esqueleto e pesos", PASSA if ok else REPROVA, f"{ossos} ossos, pesos {'em todos os vértices' if tem_pesos else 'faltando'}",
                        f"até {CRITERIOS['ossos_max']} ossos e JOINTS_0/WEIGHTS_0 em todas as partes"))
    tv, tb = CRITERIOS["verts_engine"][console], CRITERIOS["vram_textura"][console] * max(1, len(js.get("images", [])))
    r.append(portao("engine: vértices e VRAM", PASSA if verts <= tv and vram <= tb else REPROVA,
                    f"{verts} vértices, {vram} bytes de VRAM a 8 bits", f"<= {tv} vértices e {tb} bytes"))
    return r


def portao_disco(projeto, arquivo):
    import material_audit  # noqa: E402  (a lista de licenças do AG6)
    m = os.path.join(projeto, "ASSET_MANIFEST.json")
    rel = os.path.relpath(os.path.abspath(arquivo), os.path.abspath(projeto)).replace("\\", "/")
    reg = None
    if os.path.exists(m):
        with open(m, encoding="utf-8") as f:
            reg = next((a for a in json.load(f).get("assets", []) if a.get("arquivo") == rel), None)
    if reg is None:
        return portao("disco: origem e licença", REVISAO, f"{rel} fora do ASSET_MANIFEST.json", "registrado com a licença (AG6)")
    lic = str(reg.get("licenca", "")).strip().lower()
    ruim = lic in material_audit.LICENCAS_A_CONFERIR or any(x in lic for x in material_audit.LICENCAS_SO_PESQUISA)
    return portao("disco: origem e licença", REPROVA if ruim else PASSA, f"licença '{reg.get('licenca')}'", "a licença deixa distribuir")


def main():
    a = argparse.ArgumentParser()
    a.add_argument("--imagem")
    a.add_argument("--glb")
    a.add_argument("--tipo", choices=("personagem", "objeto"), default="personagem")
    a.add_argument("--console", choices=("ps2", "ps1"), default="ps2")
    a.add_argument("--projeto")
    a.add_argument("--json", action="store_true")
    o = a.parse_args()
    r = []
    if o.imagem:
        r += portoes_imagem(o.imagem, o.tipo == "personagem")
    if o.glb:
        r += portoes_glb(o.glb, o.console, o.tipo == "personagem")
        if o.projeto:
            r.append(portao_disco(o.projeto, o.glb))
    for p in r:
        print(f"[{p['estado']:8}] {p['portao']}: {p['medida']} ({p['criterio']})")
    revisao = [p["portao"] for p in r if p["estado"] == REVISAO]
    if revisao:
        print("PARA A REVISÃO DO USUÁRIO:", "; ".join(revisao))
    if o.json:
        print(json.dumps(r, ensure_ascii=False))
    return 1 if any(p["estado"] == REPROVA for p in r) else 0


if __name__ == "__main__":
    sys.exit(main())
