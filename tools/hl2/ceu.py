"""HE8 (lado do PC): o céu do mapa (o skybox 2D do worldspawn) como um cubo em volta da câmera.

O Source desenha o skybox 2D com 6 texturas (<sky>rt, bk, lf, ft, up, dn; UnlitGeneric, sem neblina). A ordem e o giro
foram medidos nas bordas do sky_day01_01 em 21/11 (todas as emendas fecham com diferença 0,0):
  - os lados, virando para a direita: ft, lf, bk, rt; o sol (a light_environment aponta para a guinada 165, 35 graus
    para baixo: o sol fica na guinada 345) cai na rt, a face mais clara; então rt = +X, bk = +Y, lf = -X, ft = -Y
    (a ordem rt, bk, lf, ft do Source);
  - o up: o alto da imagem para -X e a esquerda para +Y; o dn: o alto para +X e a esquerda para +Y.
Cada lado fica de pé (o alto da imagem para +Z), visto de dentro, com a frente da face virada para dentro.

O tamanho e as cores saem do hl2_parametros.json ("ceu"). A engine desenha o cubo centrado na câmera, antes do resto,
sem escrever no Z e sem neblina.

Uso: python tools/hl2/ceu.py <mapa>
Saída: 03_CONVERTIDO/mapas/<mapa>/ceu/ceu.obj, ceu.mtl, as 6 texturas reduzidas e relatorio.json
"""
from __future__ import annotations

import json
import sys
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import config, eixos, mapa
from tools.hl2.bsp import Bsp
from tools.hl2.texturas import xtf_para_png

X, Y, Z = (1, 0, 0), (0, 1, 0), (0, 0, 1)


def _neg(v):
    return tuple(-c for c in v)


# face: (a direção dela, a direção do alto da imagem, a direção da esquerda da imagem), no espaço do Source
FACES = {
    "rt": (X, Z, Y), "bk": (Y, Z, _neg(X)), "lf": (_neg(X), Z, _neg(Y)), "ft": (_neg(Y), Z, X),
    "up": (Z, _neg(X), Y), "dn": (_neg(Z), X, Y),
}


def _bloco(n: int) -> int:
    return -(-n // 256) * 256


def converter(nome: str) -> dict:
    from PIL import Image

    bsp = Bsp.abrir(config.ARQUIVOS / "disco" / "maps" / f"{nome}.bsp")
    mundo = next(e for e in bsp.entidades_lista() if e.get("classname") == "worldspawn")
    sky = mundo.get("skyname")
    if not sky:
        raise ValueError(f"{nome}: o worldspawn não tem skyname")
    par = json.loads(mapa.PARAMETROS.read_text(encoding="utf-8"))["ceu"]
    lado, cores, meio = par["lado_px"], par["cores"], par["meio_lado_pol"]
    pasta = config.CONVERTIDO / "mapas" / nome / "ceu"
    pasta.mkdir(parents=True, exist_ok=True)
    linhas = [f"# o céu {sky} de {nome} (tools/hl2/ceu.py): Y para cima, metros", "mtllib ceu.mtl"]
    mtl, nv, vram = [], 0, 0
    for suf, (d, cima, esq) in FACES.items():
        xtf = config.ARQUIVOS / "zip0_xbox" / "materials" / "skybox" / f"{sky}{suf}.xtf"
        orig = config.CONVERTIDO / "texturas" / "skybox" / f"{sky}{suf}.png"
        if not orig.exists():
            xtf_para_png(xtf, orig)
        im = Image.open(orig).convert("RGB").resize((lado, lado), Image.LANCZOS)
        im = im.quantize(colors=cores, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.FLOYDSTEINBERG).convert("RGB")
        png = pasta / f"{sky}{suf}.png"
        im.save(png)
        bits = 4 if cores <= 16 else 8
        vram += _bloco(lado * lado * bits // 8) + _bloco(cores * 4)
        mtl += [f"newmtl ceu_{suf}", "# sem luz, sem neblina, sem escrever no Z", f"map_Kd {png.as_posix()}", ""]
        linhas += [f"g ceu_{suf}", f"usemtl ceu_{suf}"]
        canto = lambda a, b: tuple(meio * (d[i] + a * cima[i] + b * esq[i]) for i in range(3))
        # vistos de dentro, olhando para a face: alto-esquerda, baixo-esquerda, baixo-direita, alto-direita (anti-horário)
        for pos, (u, v) in ((canto(1, 1), (0, 1)), (canto(-1, 1), (0, 0)), (canto(-1, -1), (1, 0)), (canto(1, -1), (1, 1))):
            x, y, z = eixos.ponto(*pos)
            linhas.append(f"v {x:.4f} {y:.4f} {z:.4f}")
            # a borda meio texel para dentro: a emenda não pega a cor da face vizinha com o filtro bilinear
            m = 0.5 / lado
            linhas.append(f"vt {min(max(u, m), 1 - m):.5f} {min(max(v, m), 1 - m):.5f}")
        linhas += [f"f {nv + 1}/{nv + 1} {nv + 2}/{nv + 2} {nv + 3}/{nv + 3}", f"f {nv + 1}/{nv + 1} {nv + 3}/{nv + 3} {nv + 4}/{nv + 4}"]
        nv += 4
    (pasta / "ceu.obj").write_text("\n".join(linhas) + "\n", encoding="utf-8")
    (pasta / "ceu.mtl").write_text("\n".join(mtl) + "\n", encoding="utf-8")
    rel = {"mapa": nome, "ceu": sky, "lado_px": lado, "cores": cores, "triangulos": 12, "vram_bytes": vram}
    (pasta / "relatorio.json").write_text(json.dumps(rel, indent=1, ensure_ascii=False), encoding="utf-8")
    return rel


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    if len(argv) < 2:
        print(__doc__)
        return 2
    print(json.dumps(converter(argv[1]), indent=1, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
