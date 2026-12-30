"""
Fundo pré-renderizado do PS2 (HE17): a profundidade de uma imagem pelo Depth-Anything V2 Small (Apache-2.0, os pesos em
ONNX do onnx-community, no onnxruntime, MIT), o mesmo modelo do relevo_depth.py.

Uso: python fundo_profundidade.py --foto entrada.png --saida prof.bin [--largura 640] [--altura 448]
Diferente do relevo_depth.py, a saída é a crua da rede (a profundidade inversa relativa: perto = maior), sem esticar de 0
a 255, redimensionada para largura x altura (bilinear) e gravada em float32 little-endian, linha a linha de cima para
baixo. O Ps2FundoCena do Studio calibra pelo chão (1/w = A * valor + B), então a conta precisa ser a linear da rede.
Imprime uma linha JSON: {"ok": true, "min": ..., "max": ..., "segundos": ...}. Roda no processador; o modelo fica em
PS1_IA_DIR/modelos/depth_anything_v2_small.onnx.
"""
import argparse
import json
import os
import sys
import time

MEDIA = (0.485, 0.456, 0.406)
DESVIO = (0.229, 0.224, 0.225)
ENTRADA = 518  # o lado que o Depth-Anything V2 usa (múltiplo de 14)


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--foto", required=True)
    ap.add_argument("--saida", required=True)
    ap.add_argument("--largura", type=int, default=640)
    ap.add_argument("--altura", type=int, default=448)
    a = ap.parse_args()
    ia = os.environ.get("PS1_IA_DIR") or os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "ia")
    modelo = os.path.join(ia, "modelos", "depth_anything_v2_small.onnx")
    if not os.path.isfile(modelo):
        print(json.dumps({"ok": False, "erro": f"falta o modelo {modelo}"}))
        return 2
    import numpy as np
    import onnxruntime as ort
    from PIL import Image

    t0 = time.time()
    img = Image.open(a.foto).convert("RGB").resize((ENTRADA, ENTRADA), Image.BICUBIC)
    x = (np.asarray(img, dtype=np.float32) / 255.0 - np.array(MEDIA, np.float32)) / np.array(DESVIO, np.float32)
    x = x.transpose(2, 0, 1)[None].astype(np.float32)
    s = ort.InferenceSession(modelo, providers=["CPUExecutionProvider"])
    nome = s.get_inputs()[0].name
    d = s.run(None, {nome: x})[0]
    d = np.squeeze(np.asarray(d, dtype=np.float32))
    out = Image.fromarray(d, "F").resize((a.largura, a.altura), Image.BILINEAR)
    v = np.asarray(out, dtype="<f4")
    os.makedirs(os.path.dirname(os.path.abspath(a.saida)), exist_ok=True)
    with open(a.saida, "wb") as f:
        f.write(np.ascontiguousarray(v).tobytes())
    print(json.dumps({"ok": True, "min": float(v.min()), "max": float(v.max()), "segundos": round(time.time() - t0, 2)}), flush=True)
    return 0


if __name__ == "__main__":
    sys.exit(main())
