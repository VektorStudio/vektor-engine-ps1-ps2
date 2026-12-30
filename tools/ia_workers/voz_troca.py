"""VZ5: a troca de voz sem treino pelo OpenVoice v2 (MIT) no ONNX Runtime.

O conversor de timbre do OpenVoice v2 (`tools/ia/modelos/openvoice_v2/converter`, o checkpoint da MyShell, MIT) é
exportado uma vez para dois ONNX (`exportar`): a impressão da voz (o ReferenceEncoder) e o conversor (o enc_q, o flow de
ida e volta e o decoder). Na troca (`trocar`) o torch não entra: o espectrograma sai do numpy (o mesmo do
`spectrogram_torch` do OpenVoice) e os dois modelos rodam no ONNX Runtime, na placa pelo DirectML quando o pacote dele
estiver instalado, senão no processador.

A voz-alvo, pela regra do VZ5: só uma voz sintética do projeto (o Kokoro, `--alvo-kokoro pm_santa`) ou uma pasta de
falas com o `CONSENTIMENTO.txt` do dublador dentro (`--alvo <pasta>`). Sem isso, recusa.

Uso:
  python voz_troca.py exportar
  python voz_troca.py trocar --origem fala.wav (--alvo-kokoro VOZ | --alvo PASTA) --saida pronta.wav [--tau 0.3]
"""
from __future__ import annotations

import argparse
import json
import os
import sys
import tempfile
import time
from pathlib import Path

import numpy as np

AQUI = Path(__file__).resolve().parent
TAXA, NFFT, HOP = 22050, 1024, 256


def pasta_ia() -> Path:
    return Path(os.environ.get("PS1_IA_DIR") or AQUI.parents[1] / "tools" / "ia")


def pasta_modelo() -> Path:
    return pasta_ia() / "modelos" / "openvoice_v2"


# ------------------------------------------------------------------ exportar (uma vez, com o torch)

def exportar() -> dict:
    import torch
    from openvoice import utils
    from openvoice.models import SynthesizerTrn
    base = pasta_modelo()
    hps = utils.get_hparams_from_file(str(base / "converter" / "config.json"))
    m = SynthesizerTrn(0, hps.data.filter_length // 2 + 1, n_speakers=hps.data.n_speakers, **hps.model)
    m.load_state_dict(torch.load(base / "converter" / "checkpoint.pth", map_location="cpu")["model"], strict=False)
    m.eval()
    for p in m.parameters():
        p.requires_grad_(False)

    class Impressao(torch.nn.Module):
        def forward(self, spec):  # [1, T, 513] -> [1, 256]
            return m.ref_enc(spec)

    class Conversor(torch.nn.Module):
        def forward(self, spec, g_src, g_tgt, tau):  # spec [1, 513, T]; g [1, 256, 1]
            n = torch.full((1,), spec.shape[2], dtype=torch.long)
            return m.voice_conversion(spec, n, g_src, g_tgt, tau=tau)[0]

    t = torch.rand(1, 513, 200)
    g = torch.rand(1, 256, 1)
    with torch.no_grad():
        torch.onnx.export(Impressao(), (t.transpose(1, 2),), str(base / "impressao.onnx"), input_names=["spec"],
                          output_names=["g"], dynamic_axes={"spec": {1: "T"}}, opset_version=17, dynamo=False)
        torch.onnx.export(Conversor(), (t, g, g, torch.tensor(0.3)), str(base / "conversor.onnx"),
                          input_names=["spec", "g_src", "g_tgt", "tau"], output_names=["audio"],
                          dynamic_axes={"spec": {2: "T"}, "audio": {2: "N"}}, opset_version=17, dynamo=False)
    return {k: (base / f"{k}.onnx").stat().st_size for k in ("impressao", "conversor")}


# ------------------------------------------------------------------ trocar (só numpy e ONNX Runtime)

def espectro(y: np.ndarray) -> np.ndarray:
    """O `spectrogram_torch(center=False)` do OpenVoice: a borda refletida, a janela de Hann e o módulo (+1e-6)."""
    p = (NFFT - HOP) // 2
    y = np.pad(y.astype(np.float32), (p, p), mode="reflect")
    n = 1 + (len(y) - NFFT) // HOP
    quadros = np.lib.stride_tricks.as_strided(y, (n, NFFT), (y.strides[0] * HOP, y.strides[0]))
    f = np.fft.rfft(quadros * np.hanning(NFFT + 1)[:-1].astype(np.float32), axis=1)
    return np.sqrt(f.real ** 2 + f.imag ** 2 + 1e-6).T[None].astype(np.float32)  # [1, 513, T]


def ler(caminho: Path) -> np.ndarray:
    import soundfile as sf
    from scipy.signal import resample_poly
    y, sr = sf.read(str(caminho), dtype="float32", always_2d=True)
    y = y.mean(axis=1)
    if sr != TAXA:
        from math import gcd
        d = gcd(sr, TAXA)
        y = resample_poly(y, TAXA // d, sr // d).astype(np.float32)
    return y


def sessoes():
    import onnxruntime as ort
    prov = [p for p in ("DmlExecutionProvider", "CPUExecutionProvider") if p in ort.get_available_providers()]
    base = pasta_modelo()
    if not (base / "conversor.onnx").is_file():
        raise SystemExit("sem o conversor.onnx: rode 'voz_troca.py exportar' (precisa do torch e do pacote openvoice)")
    return (ort.InferenceSession(str(base / "impressao.onnx"), providers=prov),
            ort.InferenceSession(str(base / "conversor.onnx"), providers=prov), prov[0])


def impressao(sess, falas: list[Path]) -> np.ndarray:
    gs = [sess.run(None, {"spec": espectro(ler(f)).transpose(0, 2, 1)})[0] for f in falas]
    return np.mean(gs, axis=0)[..., None].astype(np.float32)  # [1, 256, 1]


def falas_do_alvo(alvo: Path | None, kokoro: str | None, tmp: Path) -> list[Path]:
    if kokoro:
        import subprocess
        pedido = tmp / "alvo.json"
        textos = ["A ponte caiu na noite passada, e ninguém voltou do outro lado.",
                  "Guarde a lanterna, o óleo está acabando e a estrada é longa.",
                  "Se o sino tocar de novo, fechem as janelas e fiquem quietos."]
        pedido.write_text(json.dumps({"voz": kokoro, "idioma": "pt-br", "saida": str(tmp / "alvo"),
                                      "falas": [{"id": f"r{i}", "texto": t} for i, t in enumerate(textos)]}), encoding="utf-8")
        r = subprocess.run([sys.executable, str(AQUI / "kokoro_falas.py"), "--pedido", str(pedido)], capture_output=True, text=True)
        if r.returncode != 0:
            raise SystemExit("o Kokoro falhou: " + r.stderr[-800:])
        return sorted((tmp / "alvo").glob("*.wav"))
    if alvo is None or not (alvo / "CONSENTIMENTO.txt").is_file():
        raise SystemExit("a voz-alvo precisa ser do Kokoro (--alvo-kokoro) ou ter o CONSENTIMENTO.txt do dublador na pasta")
    falas = sorted(alvo.glob("*.wav"))
    if not falas:
        raise SystemExit(f"nenhuma fala em {alvo}")
    return falas


def trocar(origem: Path, saida: Path, alvo: Path | None, kokoro: str | None, tau: float) -> dict:
    import soundfile as sf
    imp, conv, prov = sessoes()
    with tempfile.TemporaryDirectory(dir="<TEMP_DIR>" if os.path.isdir("<TEMP_DIR>") else None) as t:
        g_tgt = impressao(imp, falas_do_alvo(alvo, kokoro, Path(t)))
    t0 = time.perf_counter()
    y = ler(origem)
    g_src = impressao(imp, [origem])
    audio = conv.run(None, {"spec": espectro(y), "g_src": g_src, "g_tgt": g_tgt, "tau": np.array(tau, dtype=np.float32)})[0]
    seg = time.perf_counter() - t0
    saida.parent.mkdir(parents=True, exist_ok=True)
    sf.write(str(saida), np.clip(audio[0, 0], -1, 1), TAXA, subtype="PCM_16")
    return {"saida": str(saida), "segundos_fala": round(len(y) / TAXA, 2), "segundos_troca": round(seg, 2),
            "provedor": prov, "alvo": kokoro or str(alvo)}


def main() -> int:
    ap = argparse.ArgumentParser()
    sub = ap.add_subparsers(dest="cmd", required=True)
    sub.add_parser("exportar")
    tr = sub.add_parser("trocar")
    tr.add_argument("--origem", type=Path, required=True)
    tr.add_argument("--saida", type=Path, required=True)
    tr.add_argument("--alvo", type=Path)
    tr.add_argument("--alvo-kokoro")
    tr.add_argument("--tau", type=float, default=0.3)
    a = ap.parse_args()
    r = exportar() if a.cmd == "exportar" else trocar(a.origem, a.saida, a.alvo, a.alvo_kokoro, a.tau)
    print(json.dumps(r, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main())
