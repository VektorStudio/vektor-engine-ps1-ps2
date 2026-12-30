"""
Produção IA, etapa Modelagem: imagem do objeto -> malha 3D com cor por vértice (TripoSR, licença MIT).

Uso: python triposr_malha.py --imagem objeto.png --saida malha.json [--resolucao 96] [--sem-fundo]
O fundo branco liso (o que a etapa Imagens pede ao FLUX) é recortado aqui mesmo: a partir das bordas, os pixels quase
brancos ficam transparentes. Não usa o rembg, porque o modelo padrão dele (BRIA RMBG-2.0) é de uso não comercial.
Durante o trabalho imprime "PROGRESSO <fração> <texto>" (o cronômetro da aba lê).
A malha sai em JSON: {"positions": [x,y,z,...], "faces": [a,b,c,...], "colors": [r,g,b,...], "up": "y"},
nos eixos do TripoSR já girados para Y para cima. O Studio (IaPosProcesso.LowPoly) reduz para 120 faces, põe de pé
no chão e converte para os eixos do PS1. Roda no processador (CPU); a pasta da IA vem de PS1_IA_DIR (tools/ia).
"""
import argparse
import json
import os
import sys
import time


def cut_white_background(image, limit=232):
    """Pixels quase brancos ligados à borda ficam transparentes (preenchimento a partir das bordas)."""
    import numpy as np
    from collections import deque
    a = np.array(image)
    h, w = a.shape[:2]
    white = (a[:, :, 0] >= limit) & (a[:, :, 1] >= limit) & (a[:, :, 2] >= limit)
    seen = np.zeros((h, w), dtype=bool)
    q = deque()
    for x in range(w):
        q.append((0, x)); q.append((h - 1, x))
    for y in range(h):
        q.append((y, 0)); q.append((y, w - 1))
    while q:
        y, x = q.popleft()
        if y < 0 or x < 0 or y >= h or x >= w or seen[y, x] or not white[y, x]:
            continue
        seen[y, x] = True
        q.append((y + 1, x)); q.append((y - 1, x)); q.append((y, x + 1)); q.append((y, x - 1))
    a[seen, 3] = 0
    from PIL import Image
    return Image.fromarray(a, "RGBA")


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--imagem", required=True)
    ap.add_argument("--saida", required=True)
    ap.add_argument("--resolucao", type=int, default=96, help="grade do marching cubes (mais = mais detalhe e mais lento)")
    ap.add_argument("--sem-fundo", action="store_true", help="a imagem já não tem fundo (pula o recorte)")
    a = ap.parse_args()

    ia = os.environ.get("PS1_IA_DIR") or os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "ia")
    sys.path.insert(0, os.path.join(ia, "triposr"))
    import numpy as np
    import torch
    from PIL import Image
    from tsr.system import TSR
    from tsr.utils import resize_foreground

    t0 = time.time()
    model = TSR.from_pretrained(os.path.join(ia, "modelos", "triposr"), config_name="config.yaml", weight_name="model.ckpt")
    model.renderer.set_chunk_size(8192)
    model.to("cpu")
    print("PROGRESSO 0.35 modelo carregado", flush=True)

    image = Image.open(a.imagem).convert("RGBA")
    if not a.sem_fundo:
        image = cut_white_background(image)
    image = resize_foreground(image, 0.85)
    arr = np.array(image).astype(np.float32) / 255.0
    arr = arr[:, :, :3] * arr[:, :, 3:4] + (1 - arr[:, :, 3:4]) * 0.5
    image = Image.fromarray((arr * 255.0).astype(np.uint8))
    print("PROGRESSO 0.45 imagem pronta", flush=True)

    with torch.no_grad():
        codes = model([image], device="cpu")
    print("PROGRESSO 0.7 forma calculada", flush=True)
    mesh = model.extract_mesh(codes, True, resolution=a.resolucao)[0]
    print("PROGRESSO 0.95 malha extraida", flush=True)
    v = np.asarray(mesh.vertices, dtype=np.float32)
    # o TripoSR devolve Z para cima: gira para Y para cima (x, z, -y)
    v = np.stack([v[:, 0], v[:, 2], -v[:, 1]], axis=1)
    f = np.asarray(mesh.faces, dtype=np.int64)
    c = np.asarray(mesh.visual.vertex_colors, dtype=np.uint8)[:, :3]
    out = {
        "positions": [round(float(x), 5) for x in v.reshape(-1)],
        "faces": [int(i) for i in f.reshape(-1)],
        "colors": [int(x) for x in c.reshape(-1)],
        "up": "y",
        "segundos": round(time.time() - t0, 1),
    }
    with open(a.saida, "w", encoding="utf-8") as fh:
        json.dump(out, fh)
    print(json.dumps({"ok": True, "vertices": len(v), "faces": len(f), "segundos": out["segundos"]}))
    return 0


if __name__ == "__main__":
    sys.exit(main())
