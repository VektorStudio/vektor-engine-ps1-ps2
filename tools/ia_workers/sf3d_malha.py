"""
Produção IA, etapa Modelagem (o 2º motor, aval de 2026-10-16): imagem do objeto -> malha 3D com UV desdobrado e
textura assada, pelo Stable Fast 3D (Stability AI Community License: comercial grátis abaixo de US$ 1 milhão de receita
por ano, com o registro em stability.ai/community-license; o modelo gerado é de quem gerou).

Uso: python sf3d_malha.py --imagem objeto.png --saida malha.json --textura textura_uv.png [--vertices 1000]
         [--lado-textura 512] [--sem-fundo]
O fundo branco liso (o que a etapa Imagens pede) é recortado como no triposr_malha.py, sem o rembg (o modelo padrão
dele é de uso não comercial). A malha sai no mesmo JSON do TripoSR, com o UV de cada canto:
{"positions": [x,y,z,...], "faces": [a,b,c,...], "uvs": [u0,v0,u1,v1,u2,v2, ... por face], "up": "y"}
(V de cima para baixo, como a TIM; Y para cima). O Studio reduz se precisar, põe de pé no chão, pixeliza a textura no
tamanho do console e converte os eixos. Roda no PyTorch da AMD de tools/ia/rocm: a rede na placa (ROCm), o assar da
textura no processador (as extensões compiladas sem CUDA). Imprime "PROGRESSO <fração> <texto>" e "SF3D OK ...".
"""
import argparse
import json
import os
import sys
import time

AQUI = os.path.dirname(os.path.abspath(__file__))
IA = os.path.abspath(os.environ.get("PS1_IA_DIR") or os.environ.get("VEKTOR_IA_DIR") or os.path.join(AQUI, "..", "ia"))
CODIGO = os.path.join(IA, "sf3d")
PESOS = os.path.join(IA, "modelos", "stable-fast-3d")


def recortar_fundo_branco(img, limite=232):
    """Os pixels quase brancos ligados à borda ficam transparentes (como no triposr_malha.py)."""
    import numpy as np
    from collections import deque
    from PIL import Image
    a = np.array(img.convert("RGBA"))
    h, w = a.shape[:2]
    branco = (a[:, :, 0] >= limite) & (a[:, :, 1] >= limite) & (a[:, :, 2] >= limite)
    visto = np.zeros((h, w), dtype=bool)
    q = deque()
    for x in range(w):
        q.append((0, x)); q.append((h - 1, x))
    for y in range(h):
        q.append((y, 0)); q.append((y, w - 1))
    while q:
        y, x = q.popleft()
        if y < 0 or y >= h or x < 0 or x >= w or visto[y, x] or not branco[y, x]:
            continue
        visto[y, x] = True
        q.extend(((y + 1, x), (y - 1, x), (y, x + 1), (y, x - 1)))
    a[visto, 3] = 0
    return Image.fromarray(a)


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--imagem", required=True)
    ap.add_argument("--saida", required=True)
    ap.add_argument("--textura", required=True)
    ap.add_argument("--vertices", type=int, default=1000)
    ap.add_argument("--lado-textura", type=int, default=512)
    ap.add_argument("--sem-fundo", action="store_true")
    a = ap.parse_args()
    if not os.path.isfile(os.path.join(PESOS, "model.safetensors")):
        print("SF3D FALTA os pesos em tools/ia/modelos/stable-fast-3d (aceite a licença no Hugging Face e rode "
              "sh tools/ia_workers/instalar_amd.sh)", file=sys.stderr)
        return 3
    os.environ["HF_HUB_OFFLINE"] = "1"
    os.environ["TRANSFORMERS_OFFLINE"] = "1"
    sys.path.insert(0, CODIGO)
    import torch  # noqa: E402
    from PIL import Image  # noqa: E402
    from sf3d.system import SF3D  # noqa: E402
    from sf3d.utils import resize_foreground  # noqa: E402

    t0 = time.time()
    print("PROGRESSO 0.05 carregando o modelo", flush=True)
    placa = "cuda" if torch.cuda.is_available() else "cpu"
    modelo = SF3D.from_pretrained(PESOS, config_name="config.yaml", weight_name="model.safetensors")
    modelo.to(placa)
    modelo.eval()
    img = Image.open(a.imagem)
    img = img.convert("RGBA") if a.sem_fundo else recortar_fundo_branco(img)
    img = resize_foreground(img, 0.85)
    print(f"PROGRESSO 0.3 gerando a malha ({'placa' if placa == 'cuda' else 'processador'})", flush=True)
    with torch.no_grad():
        malha, _ = modelo.run_image(img, bake_resolution=a.lado_textura, remesh="triangle", vertex_count=a.vertices)
    print("PROGRESSO 0.9 gravando", flush=True)
    v = malha.vertices
    f = malha.faces
    uv = malha.visual.uv
    tex = malha.visual.material.baseColorTexture
    if tex is None or uv is None:
        print("SF3D a malha veio sem textura ou sem UV", file=sys.stderr)
        return 1
    tex.convert("RGB").save(a.textura)
    uvs = []
    for face in f:
        for i in face:
            uvs += [float(uv[i][0]), float(1.0 - uv[i][1])]  # o glTF/trimesh mede V de baixo para cima: a TIM de cima para baixo
    with open(a.saida, "w", encoding="utf-8") as out:
        json.dump({"positions": [float(x) for x in v.reshape(-1)], "faces": [int(x) for x in f.reshape(-1)], "uvs": uvs, "up": "y"}, out)
    print(f"SF3D OK {len(f)} faces, {len(v)} vertices, textura {tex.size[0]}x{tex.size[1]} em {time.time() - t0:.0f} s", flush=True)
    return 0


if __name__ == "__main__":
    sys.exit(main())
