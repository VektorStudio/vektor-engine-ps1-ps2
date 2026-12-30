"""
VZ1 e VZ2: o perfil de voz por personagem (o tom e o formante separados, pelo WORLD) e as cadeias por tipo (Pedalboard).

Roda no ambiente das IAs (tools/ia/py), no processador, depois do Kokoro (kokoro_falas.py) ou de uma gravação.
- tom e formante: o WORLD (pyworld, MIT) separa o F0, o envelope do espectro e a aperiodicidade; o tom muda só o F0,
  o formante estica só o envelope no eixo da frequência. A medida é pelo Praat (parselmouth, GPLv3, só no PC).
- cadeia: os efeitos do tipo (Pedalboard, GPLv3, só no PC), depois o corte da faixa (LadderFilter de 24 dB/oitava,
  duas vezes) e a taxa mínima do PS2 para essa faixa (o rádio a 8 kHz). O som do jogo não leva código dessas bibliotecas.

Perfil (por personagem): {"f0_hz": 110} ou {"tom_semitons": -3}, {"formante": 0.92} (1 = igual; 1.15 = trato 15% menor),
{"cadeia": "radio"}. O tipo da cadeia traz um tom e um formante padrão, usados quando o perfil não diz.

Uso:
  python voz_perfil.py medir <arquivo.wav> [--teto-formante 5500]   -> JSON com f0_hz, f1_hz, f2_hz
  python voz_perfil.py aplicar <entrada.wav> <saida.wav> --perfil '{"f0_hz": 160, "formante": 1.1}'
  python voz_perfil.py lote --pedido lote.json
  python voz_perfil.py cadeias                                       -> JSON com as cadeias, a faixa e a taxa
lote.json: {"bruta": "pasta", "saida": "pasta", "personagens": {"soldado": {"f0_hz": 105, "cadeia": "radio"}}}
A gravação bruta fica em <bruta>/<personagem>/*.wav e nunca é escrita; a voz pronta vai para <saida>/<personagem>/,
com o perfil_aplicado.json (o perfil e as medidas antes e depois de cada fala).
"""
import argparse
import json
import math
import os
import sys

import numpy as np
import soundfile as sf

# A taxa mínima do PS2 por faixa: a menor taxa comum cujo Nyquist cobre o topo da faixa.
TAXAS = (8000, 11025, 16000, 22050)

# Cada tipo: a faixa (Hz) que sobra, o tom e o formante padrão e os efeitos (montados em _efeitos).
CADEIAS = {
    "radio": {"faixa": [300, 3400], "tom_semitons": 0, "formante": 1.0},
    "alienigena": {"faixa": [150, 7000], "tom_semitons": 3, "formante": 1.25},
    "monstro": {"faixa": [60, 4000], "tom_semitons": -7, "formante": 0.78},
    "robo": {"faixa": [200, 5000], "tom_semitons": 0, "formante": 1.0},
    "zumbi": {"faixa": [80, 3000], "tom_semitons": -4, "formante": 0.9},
    "crianca": {"faixa": [200, 7000], "tom_semitons": 6, "formante": 1.18},
    "idoso": {"faixa": [120, 5000], "tom_semitons": -1, "formante": 0.97},
}


def taxa_minima(topo_hz: float) -> int:
    return next(t for t in TAXAS if t / 2 >= topo_hz)


def ler(caminho):
    pcm, sr = sf.read(caminho, dtype="float64", always_2d=True)
    return pcm.mean(axis=1), sr


def gravar(caminho, pcm, sr):
    os.makedirs(os.path.dirname(os.path.abspath(caminho)), exist_ok=True)
    pico = float(np.max(np.abs(pcm))) if len(pcm) else 0.0
    if pico > 0.99:
        pcm = pcm * (0.99 / pico)
    sf.write(caminho, (np.clip(pcm, -1, 1) * 32767.0).astype(np.int16), sr, subtype="PCM_16")


def medir(pcm, sr, teto_formante=5500.0):
    """O F0 (mediana dos quadros com voz) e o F1/F2 (mediana do Burg nesses quadros), pelo Praat."""
    import parselmouth

    snd = parselmouth.Sound(np.asarray(pcm, dtype=np.float64), sampling_frequency=sr)
    pitch = snd.to_pitch(time_step=0.01, pitch_floor=50.0, pitch_ceiling=800.0)
    f0 = pitch.selected_array["frequency"]
    tempos = pitch.xs()
    voz = f0 > 0
    if not voz.any():
        return {"f0_hz": 0.0, "f1_hz": 0.0, "f2_hz": 0.0, "quadros_com_voz": 0}
    fm = snd.to_formant_burg(time_step=0.01, max_number_of_formants=5, maximum_formant=teto_formante)
    f1 = [fm.get_value_at_time(1, t) for t in tempos[voz]]
    f2 = [fm.get_value_at_time(2, t) for t in tempos[voz]]
    return {
        "f0_hz": round(float(np.median(f0[voz])), 2),
        "f1_hz": round(float(np.nanmedian(f1)), 1),
        "f2_hz": round(float(np.nanmedian(f2)), 1),
        "quadros_com_voz": int(voz.sum()),
    }


def tom_e_formante(pcm, sr, semitons=0.0, formante=1.0):
    """WORLD: o F0 vezes 2^(st/12) e o envelope esticado pelo fator, cada um sem tocar no outro."""
    import pyworld as pw

    x = np.ascontiguousarray(pcm, dtype=np.float64)
    f0, t = pw.harvest(x, sr, f0_floor=50.0, f0_ceil=800.0, frame_period=5.0)
    env = pw.cheaptrick(x, f0, t, sr)
    ap = pw.d4c(x, f0, t, sr)
    if formante != 1.0:
        k = np.arange(env.shape[1], dtype=np.float64)
        origem = np.clip(k / formante, 0, env.shape[1] - 1)
        env = np.ascontiguousarray([np.interp(origem, k, linha) for linha in env])
    f0 = f0 * (2.0 ** (semitons / 12.0))
    y = pw.synthesize(np.ascontiguousarray(f0), env, ap, sr, frame_period=5.0)
    return y[: len(x)]


def _efeitos(tipo):
    import pedalboard as pb

    if tipo == "radio":
        return [pb.Compressor(threshold_db=-24, ratio=6), pb.Distortion(drive_db=14), pb.Gain(gain_db=-8)]
    if tipo == "alienigena":
        return [pb.Chorus(rate_hz=6.0, depth=0.6, centre_delay_ms=4.0, mix=0.6), pb.Phaser(rate_hz=0.8, depth=0.7, mix=0.5)]
    if tipo == "monstro":
        # sem o pb.Reverb (VZ6, 28/11): a sala põe o eco no console (o reverb do SPU2, reverb.c); gravado, dobraria
        return [pb.LowShelfFilter(cutoff_frequency_hz=200, gain_db=8), pb.Distortion(drive_db=10), pb.Gain(gain_db=-8)]
    if tipo == "robo":
        return [pb.Delay(delay_seconds=0.008, feedback=0.6, mix=0.5), pb.Bitcrush(bit_depth=8)]
    if tipo == "zumbi":
        return [pb.Chorus(rate_hz=0.7, depth=0.5, mix=0.4), pb.Distortion(drive_db=8), pb.Gain(gain_db=-6)]
    if tipo == "crianca":
        return [pb.HighShelfFilter(cutoff_frequency_hz=3000, gain_db=2)]
    if tipo == "idoso":
        return [pb.Chorus(rate_hz=5.5, depth=0.12, centre_delay_ms=3.0, mix=0.35)]
    raise ValueError(f"cadeia desconhecida: {tipo} (há {', '.join(CADEIAS)})")


def cadeia(pcm, sr, tipo):
    """Os efeitos do tipo, o corte da faixa e a troca para a taxa mínima do PS2. Devolve (pcm, taxa)."""
    import pedalboard as pb
    from scipy.signal import resample_poly

    baixo, topo = CADEIAS[tipo]["faixa"]
    corte = [pb.LadderFilter(mode=pb.LadderFilter.Mode.HPF24, cutoff_hz=baixo),
             pb.LadderFilter(mode=pb.LadderFilter.Mode.HPF24, cutoff_hz=baixo),
             pb.LadderFilter(mode=pb.LadderFilter.Mode.LPF24, cutoff_hz=topo),
             pb.LadderFilter(mode=pb.LadderFilter.Mode.LPF24, cutoff_hz=topo)]
    y = pb.Pedalboard(_efeitos(tipo) + corte)(np.asarray(pcm, dtype=np.float32), float(sr))
    taxa = taxa_minima(topo)
    m = math.gcd(int(sr), taxa)
    return resample_poly(np.asarray(y, dtype=np.float64), taxa // m, int(sr) // m), taxa


def aplicar(pcm, sr, perfil, medido=None):
    """O perfil inteiro: tom e formante (com o padrão da cadeia) e a cadeia. Devolve (pcm, taxa)."""
    tipo = perfil.get("cadeia")
    padrao = CADEIAS.get(tipo, {}) if tipo else {}
    formante = float(perfil.get("formante", padrao.get("formante", 1.0)))
    if "f0_hz" in perfil:
        base = (medido or medir(pcm, sr))["f0_hz"]
        if base <= 0:
            raise ValueError("a fala não tem trecho com voz para medir o F0")
        st = 12.0 * math.log2(float(perfil["f0_hz"]) / base)
    else:
        st = float(perfil.get("tom_semitons", padrao.get("tom_semitons", 0.0)))
    y = tom_e_formante(pcm, sr, st, formante) if (st != 0.0 or formante != 1.0) else np.asarray(pcm, dtype=np.float64)
    return cadeia(y, sr, tipo) if tipo else (y, sr)


def lote(pedido):
    bruta, saida = os.path.abspath(pedido["bruta"]), os.path.abspath(pedido["saida"])
    if os.path.commonpath([bruta, saida]) == bruta:
        raise ValueError("a saída não pode ficar dentro da pasta da gravação bruta (ela é guardada intacta)")
    feitas = []
    for nome, perfil in pedido["personagens"].items():
        pasta = os.path.join(bruta, nome)
        arquivos = sorted(f for f in os.listdir(pasta) if f.lower().endswith(".wav")) if os.path.isdir(pasta) else []
        registro = {"personagem": nome, "perfil": perfil, "falas": []}
        teto = 5500.0 * float(perfil.get("formante", CADEIAS.get(perfil.get("cadeia"), {}).get("formante", 1.0)))
        for arq in arquivos:
            pcm, sr = ler(os.path.join(pasta, arq))
            antes = medir(pcm, sr)
            y, taxa = aplicar(pcm, sr, perfil, antes)
            destino = os.path.join(saida, nome, arq)
            gravar(destino, y, taxa)
            registro["falas"].append({"arquivo": arq, "taxa": taxa, "antes": antes, "depois": medir(y, taxa, min(teto, taxa / 2 - 50))})
        os.makedirs(os.path.join(saida, nome), exist_ok=True)
        with open(os.path.join(saida, nome, "perfil_aplicado.json"), "w", encoding="utf-8") as fh:
            json.dump(registro, fh, ensure_ascii=False, indent=2)
        feitas.append({"personagem": nome, "falas": len(registro["falas"])})
    return feitas


def main() -> int:
    ap = argparse.ArgumentParser()
    sub = ap.add_subparsers(dest="cmd", required=True)
    m = sub.add_parser("medir")
    m.add_argument("arquivo")
    m.add_argument("--teto-formante", type=float, default=5500.0)
    a = sub.add_parser("aplicar")
    a.add_argument("entrada")
    a.add_argument("saida")
    a.add_argument("--perfil", required=True)
    lo = sub.add_parser("lote")
    lo.add_argument("--pedido", required=True)
    sub.add_parser("cadeias")
    arg = ap.parse_args()
    if arg.cmd == "medir":
        pcm, sr = ler(arg.arquivo)
        print(json.dumps({"ok": True, "taxa": sr, **medir(pcm, sr, arg.teto_formante)}))
    elif arg.cmd == "aplicar":
        pcm, sr = ler(arg.entrada)
        y, taxa = aplicar(pcm, sr, json.loads(arg.perfil))
        gravar(arg.saida, y, taxa)
        print(json.dumps({"ok": True, "saida": arg.saida, "taxa": taxa}))
    elif arg.cmd == "lote":
        with open(arg.pedido, encoding="utf-8") as fh:
            print(json.dumps({"ok": True, "personagens": lote(json.load(fh))}, ensure_ascii=False))
    else:
        print(json.dumps({"ok": True, "cadeias": {k: {**v, "taxa": taxa_minima(v["faixa"][1])} for k, v in CADEIAS.items()}}, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main())
