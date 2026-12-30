"""A folha de comparação de versões de um personagem já convertido para o PS1 (.ps1char.json): as mesmas poses da engine
(parado de frente e de lado, andar e mirar ou correr), com a textura rasterizada como no console (avaliar_ps1char.py),
uma linha por versão, com o nome, os triângulos e as texturas.

    python tools/asset3d/comparar_personagens.py <saida.png> "Nome|char.ps1char.json|tex_corpo.tim|tex_rosto.tim" ...

A textura do rosto é opcional (deixe vazio: "Nome|char.json|tex.tim|").
"""
import os
import sys

from PIL import Image, ImageDraw

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import avaliar_ps1char as av  # noqa: E402


def linha(nome, char, tex, rosto):
    doc, raiz, pecas = av.carregar(char)
    cl = {c["name"]: c for c in raiz["clips"]}
    t = av.ler_textura(tex) if tex else None
    r = av.ler_textura(rosto) if rosto else None
    n_rosto = (raiz.get("profile") or {}).get("rostoTriangulos", 0) if r is not None else 0
    poses = [("parado", 0, "frente"), ("parado", 0, "lado")]
    if "andar" in cl:
        poses.append(("andar", cl["andar"]["frames"] // 4, "lado"))
    if "mirar" in cl:
        poses.append(("mirar", cl["mirar"]["frames"] - 1, "frente"))
    elif "correr" in cl:
        poses.append(("correr", cl["correr"]["frames"] // 4, "lado"))
    fotos = [av.foto_textura(pecas, av.mundo(pecas, cl.get(p), q), t, lado, rosto=r, n_rosto=n_rosto) for p, q, lado in poses]
    tri = sum(len(p["T"]) for p in pecas.values())
    return fotos, f"{nome}  ({tri} triangulos)"


def main():
    saida, versoes = sys.argv[1], sys.argv[2:]
    linhas = []
    for v in versoes:
        nome, char, tex, rosto = (v.split("|") + ["", "", ""])[:4]
        linhas.append(linha(nome, char, tex or None, rosto or None))
    w, h = 420, 640
    cols = max(len(f) for f, _ in linhas)
    folha = Image.new("RGB", (w * cols, (h + 36) * len(linhas)), (20, 20, 22))
    d = ImageDraw.Draw(folha)
    for i, (fotos, titulo) in enumerate(linhas):
        y = i * (h + 36)
        d.text((10, y + 10), titulo, fill=(255, 255, 255))
        for k, f in enumerate(fotos):
            folha.paste(f, (k * w, y + 36))
    folha.save(saida)
    print("[COMPARAR OK]", saida)


if __name__ == "__main__":
    main()
