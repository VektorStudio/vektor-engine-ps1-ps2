"""
Terreno do PS2: uma foto ou um desenho -> mapa de altura em tons de cinza (Depth-Anything V2 Small, licença Apache-2.0,
os pesos em ONNX do onnx-community, rodando no onnxruntime, MIT).

Uso: python relevo_depth.py --foto foto.png --saida altura.png [--lado 256] [--inverter]
A rede dá a profundidade relativa (perto = valor alto). Numa foto de cima (um mapa, uma planta, uma maquete), o que
está mais perto da câmera é o mais alto: perto = branco = alto. --inverter troca (fundo = alto). O resultado é esticado
de 0 a 255 e salvo em <saida> com <lado> x <lado> pixels (o Ps2Terreno do Studio lê dali). Imprime uma linha JSON:
{"ok": true, "min": ..., "max": ..., "segundos": ...}. Roda no processador; o modelo fica em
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
    ap.add_argument("--lado", type=int, default=256)
    ap.add_argument("--inverter", action="store_true")
    a = ap.parse_args()
    ia = os.environ.get("PS1_IA_DIR") or os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "ia")
    modelo = os.path.join(ia, "modelos", "depth_anything_v2_small.onnx")
    if not os.path.isfile(modelo):
        print(json.dumps({"ok": False, "erro": f"falta o modelo {modelo} (tools/ia/baixar_modelos.sh)"}))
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
    mn, mx = float(d.min()), float(d.max())
    n = (d - mn) / (mx - mn) if mx > mn else np.zeros_like(d)
    if a.inverter:
        n = 1.0 - n
    lado = max(2, min(1024, a.lado))
    out = Image.fromarray(np.clip(n * 255.0 + 0.5, 0, 255).astype(np.uint8), "L").resize((lado, lado), Image.BILINEAR)
    os.makedirs(os.path.dirname(os.path.abspath(a.saida)), exist_ok=True)
    out.save(a.saida)
    print(json.dumps({"ok": True, "min": mn, "max": mx, "segundos": round(time.time() - t0, 2)}), flush=True)
    return 0


if __name__ == "__main__":
    sys.exit(main())
