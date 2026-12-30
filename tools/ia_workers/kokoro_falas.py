"""
Produção IA, etapa Áudio: falas (texto) -> voz em WAV (Kokoro-82M, licença Apache-2.0, pelo kokoro-onnx, MIT).

Uso: python kokoro_falas.py --pedido pedido.json
pedido.json: {"voz": "pf_dora", "idioma": "pt-br", "velocidade": 1.0, "saida": "pasta",
              "falas": [{"id": "fala1", "texto": "..."}, ...]}
Durante o trabalho imprime "PROGRESSO <fração> <texto>" (o cronômetro da aba lê).
Cada fala vira <saida>/<id>.wav (PCM 16 bits, mono, 24 kHz). O Studio (IaPosProcesso.RetroAudio) converte para a
taxa retrô e para VAG. Roda no processador; os modelos ficam em PS1_IA_DIR/modelos/kokoro.
"""
import argparse
import json
import os
import sys
import time


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--pedido", required=True)
    ap.add_argument("--listar-vozes", action="store_true")
    a = ap.parse_args()
    ia = os.environ.get("PS1_IA_DIR") or os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "ia")
    import numpy as np
    import soundfile as sf
    from kokoro_onnx import Kokoro

    k = Kokoro(os.path.join(ia, "modelos", "kokoro", "kokoro-v1.0.onnx"), os.path.join(ia, "modelos", "kokoro", "voices-v1.0.bin"))
    if a.listar_vozes:
        print(json.dumps({"ok": True, "vozes": sorted(k.get_voices())}))
        return 0
    with open(a.pedido, encoding="utf-8") as fh:
        p = json.load(fh)
    os.makedirs(p["saida"], exist_ok=True)
    feitas = []
    t0 = time.time()
    total = max(1, len(p["falas"]))
    print("PROGRESSO 0.2 voz carregada", flush=True)
    for n, fala in enumerate(p["falas"]):
        texto = (fala.get("texto") or "").strip()
        if not texto:
            continue
        samples, rate = k.create(texto, voice=p.get("voz", "pf_dora"), speed=float(p.get("velocidade", 1.0)), lang=p.get("idioma", "pt-br"))
        pcm = np.clip(np.asarray(samples, dtype=np.float32), -1.0, 1.0)
        path = os.path.join(p["saida"], fala["id"] + ".wav")
        sf.write(path, (pcm * 32767.0).astype(np.int16), rate, subtype="PCM_16")
        feitas.append({"id": fala["id"], "arquivo": path, "segundos": round(len(pcm) / rate, 2)})
        print(f"PROGRESSO {0.2 + 0.8 * (n + 1) / total:.2f} fala {n + 1}/{total}", flush=True)
    print(json.dumps({"ok": True, "falas": feitas, "segundos": round(time.time() - t0, 1)}))
    return 0


if __name__ == "__main__":
    sys.exit(main())
