"""HL16: os nós de navegação da IA (maps/graphs/<mapa>.ain do Xbox) para a máquina de estados dos NPCs no PS2.

Decifrado em 21/11/2026 nos 6 mapas do capítulo 1 (as contas fecham sem sobrar um byte em todos):
  - o cabeçalho: a versão (34) e o número de nós (int, int);
  - o nó: 57 bytes, sem alinhamento: a origem (3 floats, polegadas), o ângulo (float), a altura de cada um dos 9
    cascos do Source (9 floats: o humano, o pequeno, o humano largo, o minúsculo, o largo e baixo, o médio, o
    minúsculo centrado, o grande, o grande centrado), o tipo (u8: 2 chão, 3 ar, 4 escalada, 5 água), a informação
    (u16) e a zona (s16);
  - o número de ligações (int) e cada ligação em 13 bytes: os dois nós (s16, s16) e, por casco, como dá para passar
    (u8: 1 andando, 2 pulando, 4 voando, 8 escalando; 0 = não passa);
  - a tabela do id de cada nó no editor (int por nó; o "nodeid" dos info_node_hint).
Medido: 156 nós e 322 ligações na 01, 384 e 1.184 na 02, 158 e 238 na 03, 201 e 451 na 04 (com ligações de voo),
119 e 232 na 05, 345 e 835 na 06.

Para o PS2 sai, por mapa, 03_CONVERTIDO/ia/<mapa>.json: os nós no espaço do porte (metros, Y para cima) e as ligações
de quem anda (o casco humano) e de quem voa (os scanners), para o caminho mais curto na engine.

Uso: python tools/hl2/ain.py <mapa> [...]
"""
from __future__ import annotations

import json
import struct
import sys
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import config, eixos

VERSAO, TAM_NO, CASCOS = 34, 57, 9
TAM_LIGACAO = 4 + CASCOS
NOMES_CASCOS = ("humano", "pequeno", "humano_largo", "minusculo", "largo_baixo", "medio", "minusculo_centrado",
                "grande", "grande_centrado")
TIPOS = {0: "qualquer", 1: "apagado", 2: "chao", 3: "ar", 4: "escalada", 5: "agua"}
ANDA, PULA, VOA, ESCALA = 1, 2, 4, 8


def ler_ain(d: bytes) -> dict:
    versao, n = struct.unpack_from("<ii", d, 0)
    if versao != VERSAO:
        raise ValueError(f".ain versão {versao}; medido só na {VERSAO}")
    nos = []
    for k in range(n):
        o = 8 + k * TAM_NO
        x, y, z, yaw = struct.unpack_from("<4f", d, o)
        alturas = struct.unpack_from(f"<{CASCOS}f", d, o + 16)
        tipo, info, zona = struct.unpack_from("<BHh", d, o + 16 + 4 * CASCOS)
        nos.append({"origem_pol": (x, y, z), "angulo": yaw, "alturas": alturas, "tipo": tipo, "info": info, "zona": zona})
    o = 8 + n * TAM_NO
    nl = struct.unpack_from("<i", d, o)[0]
    ligacoes = []
    for k in range(nl):
        a, b = struct.unpack_from("<hh", d, o + 4 + k * TAM_LIGACAO)
        mov = d[o + 8 + k * TAM_LIGACAO:o + 8 + k * TAM_LIGACAO + CASCOS]
        if not (0 <= a < n and 0 <= b < n):
            raise ValueError(f"ligação {k} entre {a} e {b} (há {n} nós)")
        ligacoes.append((a, b, tuple(mov)))
    o_tab = o + 4 + nl * TAM_LIGACAO
    if o_tab + 4 * n != len(d):
        raise ValueError(f".ain com {len(d) - o_tab - 4 * n} bytes a mais")
    ids = list(struct.unpack_from(f"<{n}i", d, o_tab))
    return {"nos": nos, "ligacoes": ligacoes, "ids": ids}


def converter(mapa: str) -> dict:
    g = ler_ain((config.ARQUIVOS / "zip0_xbox" / "maps" / "graphs" / f"{mapa}.ain").read_bytes())
    nos = [{"pos_m": [round(v, 3) for v in eixos.ponto(*n["origem_pol"])], "angulo": round(n["angulo"], 1),
            "tipo": TIPOS.get(n["tipo"], n["tipo"]), "zona": n["zona"], "id_editor": i}
           for n, i in zip(g["nos"], g["ids"])]

    def ligs(casco: int, bits: int):
        return [[a, b, m[casco]] for a, b, m in g["ligacoes"] if m[casco] & bits]
    saida = {"mapa": mapa, "nos": nos,
             "ligacoes_humano": ligs(0, ANDA | PULA | ESCALA),
             "ligacoes_voo": [[a, b, m[0]] for a, b, m in g["ligacoes"] if any(x & VOA for x in m)],
             "_leia": "tools/hl2/ain.py: [nó a, nó b, como passa (1 anda, 2 pula, 4 voa, 8 escala)]; os nós em metros, Y "
                      "para cima. ligacoes_humano: o casco 0 (os cidadãos, os policiais); ligacoes_voo: os scanners."}
    destino = config.CONVERTIDO / "ia" / f"{mapa}.json"
    destino.parent.mkdir(parents=True, exist_ok=True)
    destino.write_text(json.dumps(saida, ensure_ascii=False), encoding="utf-8")
    return {"mapa": mapa, "nos": len(nos), "ligacoes": len(g["ligacoes"]), "humano": len(saida["ligacoes_humano"]),
            "voo": len(saida["ligacoes_voo"]), "zonas": len({n["zona"] for n in nos})}


def planta(mapa: str, destino: Path) -> None:
    """A planta do mapa vista de cima (os triângulos do chão em cinza pela altura) com os nós e as ligações por cima."""
    from PIL import Image, ImageDraw

    from tools.hl2 import porte, simulacao
    rot = "_".join(str(a) for a in sorted(porte.todas_as_areas(mapa)))
    mats = simulacao.carregar_obj(config.CONVERTIDO / "mapas" / mapa / f"area_{rot}" / "mapa.obj")
    ia = json.loads((config.CONVERTIDO / "ia" / f"{mapa}.json").read_text(encoding="utf-8"))
    pts = [n["pos_m"] for n in ia["nos"]]
    xs, zs = [p[0] for p in pts], [p[2] for p in pts]
    marg = 8.0
    x0, x1, z0, z1 = min(xs) - marg, max(xs) + marg, min(zs) - marg, max(zs) + marg
    lado = 1100
    esc = lado / max(x1 - x0, z1 - z0)
    W, H = int((x1 - x0) * esc) + 1, int((z1 - z0) * esc) + 1
    im = Image.new("RGB", (W, H), (20, 20, 24))
    dr = ImageDraw.Draw(im)

    def tela(x, z):
        return ((x - x0) * esc, (z - z0) * esc)
    ys = [p[1] for p in pts]
    y_lo, y_hi = min(ys) - 2, max(ys) + 6
    tris = []
    for d in mats.values():
        for t in d["pos"]:
            n = (t[1] - t[0])
            m = (t[2] - t[0])
            ny = n[2] * m[0] - n[0] * m[2]
            if ny <= 0 or t[:, 1].max() > y_hi:
                continue  # só o chão virado para cima (sem o teto)
            tris.append((t[:, 1].mean(), t))
    for y, t in sorted(tris, key=lambda a: a[0]):
        c = int(60 + 120 * min(1, max(0, (y - y_lo) / (y_hi - y_lo))))
        dr.polygon([tela(p[0], p[2]) for p in t], fill=(c, c, c))
    for a, b, _m in ia["ligacoes_humano"]:
        dr.line([tela(pts[a][0], pts[a][2]), tela(pts[b][0], pts[b][2])], fill=(60, 200, 80), width=1)
    for a, b, _m in ia["ligacoes_voo"]:
        dr.line([tela(pts[a][0], pts[a][2]), tela(pts[b][0], pts[b][2])], fill=(80, 140, 255), width=1)
    for p in pts:
        x, z = tela(p[0], p[2])
        dr.ellipse([x - 2, z - 2, x + 2, z + 2], fill=(255, 220, 0))
    dr.text((8, 6), f"{mapa}: {len(pts)} nós da IA, ligações de quem anda (verde) e de quem voa (azul)",
            fill=(255, 255, 255), font=simulacao.fonte_rotulo())
    destino.parent.mkdir(parents=True, exist_ok=True)
    im.save(destino)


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
