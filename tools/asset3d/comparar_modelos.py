"""Compara as IAs de 3D pelo asset final de PS1, com a imagem de origem como referência comum: cada asset (a malha
baixa com a textura reduzida para 128 com paleta, qualidade_ps1.reduzir) é fotografado de frente (frente_blender.py) na
mesma moldura da imagem de origem recortada pela silhueta. As notas: a silhueta (IoU, a forma), a semelhança (SSIM,
0 a 1) e o erro de cor médio, no corpo inteiro e no rosto (os 15% de cima).

    python tools/asset3d/comparar_modelos.py <origem.png> <pasta> "Nome|modelo.glb|textura_512.png" ...
"""
import os
import subprocess
import sys

import numpy as np
from PIL import Image, ImageDraw

AQUI = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, AQUI)
import qualidade_ps1 as q  # noqa: E402

BLENDER = os.environ.get("BLENDER", r"C:\Program Files\Blender Foundation\Blender 5.0\blender.exe")


def recortar(img, fundo_preto):
    """O personagem na moldura padrão: a altura dele ocupa 1/1,1 da imagem de 512, centrado (como o frente_blender)."""
    a = np.asarray(img.convert("RGB")).astype(int)
    if fundo_preto:  # a foto do Blender com o fundo transparente: o alfa é a silhueta
        m = np.asarray(img.convert("RGBA"))[..., 3] > 128
    else:
        m = np.abs(a - 255).sum(2) > 40
    ys, xs = np.nonzero(m)
    x0, x1, y0, y1 = xs.min(), xs.max(), ys.min(), ys.max()
    h = y1 - y0 + 1
    esc = (512 / 1.1) / h
    corte = Image.fromarray(np.where(m[..., None], a, 0).astype(np.uint8)).crop((x0, y0, x1 + 1, y1 + 1))
    corte = corte.resize((max(1, round((x1 - x0 + 1) * esc)), round(h * esc)), Image.LANCZOS)
    out = Image.new("RGB", (512, 512), (0, 0, 0))
    out.paste(corte, ((512 - corte.width) // 2, (512 - corte.height) // 2))
    return out


def notas(ref, cand):
    r = np.asarray(ref, np.float64)
    c = np.asarray(cand, np.float64)
    mr, mc = r.sum(2) > 30, c.sum(2) > 30
    iou = (mr & mc).sum() / max((mr | mc).sum(), 1)
    cinza = lambda x: x @ np.array([0.299, 0.587, 0.114])
    ys = np.nonzero(mr.any(1))[0]
    topo, base = ys.min(), ys.max()
    rosto = slice(topo, topo + int(0.15 * (base - topo)))
    junto = mr | mc
    return {"silhueta_iou": round(float(iou), 4),
            "ssim_corpo": round(q.ssim(cinza(r), cinza(c)), 4),
            "ssim_rosto": round(q.ssim(cinza(r[rosto]), cinza(c[rosto])), 4),
            "erro_cor_corpo": round(float(np.abs(r - c)[junto].mean()), 2),
            "erro_cor_rosto": round(float(np.abs(r[rosto] - c[rosto])[junto[rosto]].mean()), 2)}


def main():
    origem, pasta, cands = sys.argv[1], sys.argv[2], sys.argv[3:]
    os.makedirs(pasta, exist_ok=True)
    ref = recortar(Image.open(origem), fundo_preto=False)
    ref.save(os.path.join(pasta, "origem.png"))
    tabela, fotos = [], [("origem", ref)]
    for c in cands:
        nome, glb, tex512 = c.split("|")
        tex = os.path.join(pasta, f"{nome}_128.png")
        q.reduzir(tex512, tex, q.REDUCOES["kmeans"])
        foto = os.path.join(pasta, f"{nome}_frente.png")
        r = subprocess.run([BLENDER, "-b", "--factory-startup", "--python", os.path.join(AQUI, "frente_blender.py"), "--",
                            glb, foto, tex], capture_output=True, text=True, encoding="utf-8", errors="replace")
        if "FRENTE OK" not in r.stdout:
            raise SystemExit(f"ERRO na foto de {nome}:\n{r.stdout[-1500:]}{r.stderr[-800:]}")
        cand = recortar(Image.open(foto), fundo_preto=True)
        cand.save(foto)
        n = notas(ref, cand)
        tabela.append((nome, n))
        fotos.append((nome, cand))
    linhas = ["| Modelo | Silhueta (IoU) | SSIM corpo | SSIM rosto | Erro de cor corpo | Erro de cor rosto |",
              "|---|---|---|---|---|---|"]
    for nome, n in tabela:
        linhas.append(f"| {nome} | {n['silhueta_iou']} | {n['ssim_corpo']} | {n['ssim_rosto']} | {n['erro_cor_corpo']} | "
                      f"{n['erro_cor_rosto']} |")
    open(os.path.join(pasta, "notas.md"), "w", encoding="utf-8").write("\n".join(linhas) + "\n")
    print("\n".join(linhas))
    folha = Image.new("RGB", (300 * len(fotos), 340), (20, 20, 20))
    d = ImageDraw.Draw(folha)
    for i, (nome, im) in enumerate(fotos):
        folha.paste(im.resize((300, 300)), (300 * i, 36))
        d.text((300 * i + 6, 10), nome, fill=(255, 255, 255))
    folha.save(os.path.join(pasta, "folha.png"))
    print("[COMPARAR OK]", pasta)


if __name__ == "__main__":
    main()
