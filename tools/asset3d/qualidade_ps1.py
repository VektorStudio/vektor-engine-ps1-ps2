"""O banco de testes da perda de qualidade na ida para o PS1: a malha alta do TRELLIS.2 com a cor nos vértices é a
referência; cada variação (os triângulos, a UV, a redução da textura, a paleta) vira o asset de PS1 e é fotografada nas
mesmas câmeras (render_comparar_blender.py: frente, lado, costas e o rosto de perto, sem luz e sem filtro). A nota é a
semelhança (SSIM, 0 a 1; 1 = igual) com a referência, no corpo (média das 3 vistas) e no rosto, mais o erro de cor médio.

    python tools/asset3d/qualidade_ps1.py <alta_cor.glb> <pasta> [--variantes nome ...]

Uma variante = a malha (triângulos e opções da UV do assar_blender.py) + a redução da textura (tamanho, filtro,
nitidez, paleta, dithering). Sai <pasta>/notas.json, notas.md e folha.png (a referência e cada variante, lado a lado).
"""
import argparse
import json
import os
import subprocess
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

AQUI = os.path.dirname(os.path.abspath(__file__))
BLENDER = os.environ.get("BLENDER", r"C:\Program Files\Blender Foundation\Blender 5.0\blender.exe")

# as malhas (o assar_blender.py) e as reduções da textura (a função reduzir) que formam cada variante
MALHAS = {
    "m640": (640, {}),
    "m800": (800, {}),
    "m800c3": (800, {"cabeca": 3}),
    "m800c5": (800, {"cabeca": 5}),
}
REDUCOES = {
    # o de hoje (glb_para_ps1.py): Lanczos para 128 e 256 cores pelo median cut com Floyd-Steinberg
    "hoje": {"lado": 128, "filtro": "lanczos", "nitidez": 0, "paleta": "mediancut", "dither": True},
    "box": {"lado": 128, "filtro": "box", "nitidez": 0, "paleta": "mediancut", "dither": False},
    "nitida": {"lado": 128, "filtro": "lanczos", "nitidez": 1, "paleta": "kmeans", "dither": False},
    "kmeans": {"lado": 128, "filtro": "box", "nitidez": 0, "paleta": "kmeans", "dither": False},
}
VARIANTES_PADRAO = ["m640+hoje", "m800+hoje", "m800+box", "m800+kmeans", "m800+nitida", "m800c3+kmeans", "m800c5+kmeans"]


def rodar(args):
    r = subprocess.run(args, capture_output=True, text=True, encoding="utf-8", errors="replace")
    if r.returncode != 0 or "Error" in r.stdout[-2000:]:
        raise SystemExit(f"ERRO: {os.path.basename(args[0])}:\n{(r.stdout + r.stderr)[-2000:]}")
    return r.stdout


# ------------------------------------------------------------------------------------------------ a paleta
def _lab(rgb):
    """RGB (0..1) -> Lab (D65), para o k-means separar as cores como o olho separa."""
    c = np.where(rgb > 0.04045, ((rgb + 0.055) / 1.055) ** 2.4, rgb / 12.92)
    m = np.array([[0.4124, 0.3576, 0.1805], [0.2126, 0.7152, 0.0722], [0.0193, 0.1192, 0.9505]])
    xyz = c @ m.T / np.array([0.95047, 1.0, 1.08883])
    f = np.where(xyz > 0.008856, np.cbrt(xyz), 7.787 * xyz + 16 / 116)
    return np.stack([116 * f[:, 1] - 16, 500 * (f[:, 0] - f[:, 1]), 200 * (f[:, 1] - f[:, 2])], 1)


def kmeans_paleta(img, n=256, voltas=12, semente=1):
    a = np.asarray(img.convert("RGB"), np.float32).reshape(-1, 3) / 255
    lab = _lab(a)
    rng = np.random.default_rng(semente)
    cent = lab[rng.choice(len(lab), n, replace=False)]
    for _ in range(voltas):
        d = ((lab[:, None, :] - cent[None]) ** 2).sum(2) if len(lab) * n < 6e7 else None
        idx = d.argmin(1)
        for k in range(n):
            m = idx == k
            if m.any():
                cent[k] = lab[m].mean(0)
    # a cor de cada grupo: a média em RGB (para gravar)
    cores = np.zeros((n, 3), np.float32)
    for k in range(n):
        m = idx == k
        cores[k] = a[m].mean(0) if m.any() else 0
    out = (cores[idx] * 255).round().astype(np.uint8).reshape(img.size[1], img.size[0], 3)
    return Image.fromarray(out)


def reduzir(src, dst, r):
    img = Image.open(src).convert("RGB")
    filtro = {"lanczos": Image.LANCZOS, "box": Image.BOX}[r["filtro"]]
    p = img.resize((r["lado"], r["lado"]), filtro)
    if r["nitidez"]:
        p = p.filter(ImageFilter.UnsharpMask(radius=1, percent=60 * r["nitidez"], threshold=2))
    if r["paleta"] == "kmeans":
        p = kmeans_paleta(p)
    else:
        p = p.quantize(colors=256, method=Image.MEDIANCUT,
                       dither=Image.FLOYDSTEINBERG if r["dither"] else Image.NONE).convert("RGB")
    # a cor de 15 bits do PS1 (5 bits por canal)
    a = (np.asarray(p, np.uint8) >> 3) << 3
    Image.fromarray(a).save(dst)


# ------------------------------------------------------------------------------------------------ a nota
def ssim(a, b, k=7):
    """O SSIM numa janela quadrada de k pixels (em cinza), sem bibliotecas além do numpy."""
    def media(x):
        c = np.cumsum(np.cumsum(np.pad(x, ((1, 0), (1, 0))), 0), 1)
        return (c[k:, k:] - c[:-k, k:] - c[k:, :-k] + c[:-k, :-k]) / (k * k)
    a, b = a.astype(np.float64), b.astype(np.float64)
    ma, mb = media(a), media(b)
    va, vb, cab = media(a * a) - ma * ma, media(b * b) - mb * mb, media(a * b) - ma * mb
    c1, c2 = (0.01 * 255) ** 2, (0.03 * 255) ** 2
    s = ((2 * ma * mb + c1) * (2 * cab + c2)) / ((ma * ma + mb * mb + c1) * (va + vb + c2))
    return float(s.mean())


def nota(pasta, nome, vista):
    ref = np.asarray(Image.open(os.path.join(pasta, f"ref_{vista}.png")).convert("RGB"), np.float64)
    cand = np.asarray(Image.open(os.path.join(pasta, f"{nome}_{vista}.png")).convert("RGB"), np.float64)
    cinza = lambda x: x @ np.array([0.299, 0.587, 0.114])
    mascara = (ref.sum(2) > 30) | (cand.sum(2) > 30)  # só onde há personagem
    erro = float(np.abs(ref - cand)[mascara].mean())
    return ssim(cinza(ref), cinza(cand)), erro


def main():
    p = argparse.ArgumentParser()
    p.add_argument("alta")
    p.add_argument("pasta")
    p.add_argument("--variantes", nargs="*", default=VARIANTES_PADRAO)
    a = p.parse_args()
    os.makedirs(a.pasta, exist_ok=True)
    malhas_feitas, por_malha = {}, {}
    for v in a.variantes:
        m, r = v.split("+")
        if m not in malhas_feitas:
            tri, opc = MALHAS[m]
            glb = os.path.join(a.pasta, f"{m}.glb")
            rodar([BLENDER, "-b", "--factory-startup", "--python", os.path.join(AQUI, "assar_blender.py"), "--",
                   a.alta, glb, str(tri), "512", json.dumps(opc)])
            malhas_feitas[m] = glb
        tex512 = os.path.splitext(malhas_feitas[m])[0] + "_textura.png"
        tex = os.path.join(a.pasta, f"{v.replace('+', '_')}.png")
        reduzir(tex512, tex, REDUCOES[r])
        por_malha.setdefault(m, []).append(tex)
    for m, texs in por_malha.items():
        rodar([BLENDER, "-b", "--factory-startup", "--python", os.path.join(AQUI, "render_comparar_blender.py"), "--",
               a.alta, malhas_feitas[m], a.pasta, *texs])
    notas = {}
    for v in a.variantes:
        nome = v.replace("+", "_")
        corpo = [nota(a.pasta, nome, x) for x in ("frente", "lado", "costas")]
        rosto = nota(a.pasta, nome, "rosto")
        notas[v] = {"corpo_ssim": round(float(np.mean([c[0] for c in corpo])), 4), "rosto_ssim": round(rosto[0], 4),
                    "corpo_erro": round(float(np.mean([c[1] for c in corpo])), 2), "rosto_erro": round(rosto[1], 2)}
    json.dump(notas, open(os.path.join(a.pasta, "notas.json"), "w"), indent=1)
    linhas = ["| Variante | Corpo SSIM | Rosto SSIM | Erro de cor corpo | Erro de cor rosto |", "|---|---|---|---|---|"]
    for v, n in sorted(notas.items(), key=lambda kv: -(kv[1]["corpo_ssim"] + kv[1]["rosto_ssim"])):
        linhas.append(f"| {v} | {n['corpo_ssim']} | {n['rosto_ssim']} | {n['corpo_erro']} | {n['rosto_erro']} |")
    open(os.path.join(a.pasta, "notas.md"), "w", encoding="utf-8").write("\n".join(linhas) + "\n")
    print("\n".join(linhas))
    # a folha: a referência e cada variante (frente e rosto)
    nomes = ["ref"] + [v.replace("+", "_") for v in a.variantes]
    folha = Image.new("RGB", (480 * len(nomes), 400), (20, 20, 20))
    d = ImageDraw.Draw(folha)
    for i, n in enumerate(nomes):
        folha.paste(Image.open(os.path.join(a.pasta, f"{n}_frente.png")).convert("RGB").resize((240, 360)), (480 * i, 30))
        folha.paste(Image.open(os.path.join(a.pasta, f"{n}_rosto.png")).convert("RGB").resize((240, 240)), (480 * i + 240, 30))
        d.text((480 * i + 6, 8), n, fill=(255, 255, 255))
    folha.save(os.path.join(a.pasta, "folha.png"))
    print("[QUALIDADE OK]", os.path.join(a.pasta, "notas.md"))


if __name__ == "__main__":
    main()
