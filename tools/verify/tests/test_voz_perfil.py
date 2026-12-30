"""VZ1 (28/11/2026): o perfil de voz (tools/ia_workers/voz_perfil.py), o tom e o formante separados pelo WORLD.

A voz conhecida é uma vogal sintética (pulsos a 120 Hz por ressonadores em 700, 1220, 2600 e 3300 Hz) e, quando o
modelo está na máquina, a voz pf_dora do Kokoro. O F0 e o F1/F2 medidos depois (Praat) batem com o perfil: o tom não
mexe no formante e o formante não mexe no tom. Roda no ambiente das IAs (tools/ia/py); sem ele, pulado.
"""

from __future__ import annotations

import json
import os
import subprocess
import tempfile
import unittest
import wave
from pathlib import Path

import numpy as np

RAIZ = Path(__file__).resolve().parents[3]
VOZ = RAIZ / "tools" / "ia_workers" / "voz_perfil.py"


def pasta_ia() -> Path | None:
    """O tools/ia (fora do git): o PS1_IA_DIR, o do repositório ou o da cópia principal (numa worktree)."""
    candidatas = [os.environ.get("PS1_IA_DIR"), RAIZ / "tools" / "ia"]
    comum = subprocess.run(["git", "rev-parse", "--git-common-dir"], cwd=RAIZ, capture_output=True, text=True).stdout.strip()
    if comum:
        candidatas.append((RAIZ / comum).resolve().parent / "tools" / "ia")
    for c in candidatas:
        if c and (Path(c) / "py" / "Scripts" / "python.exe").is_file():
            return Path(c)
    return None


def rodar(*args: str) -> dict:
    ia = pasta_ia()
    r = subprocess.run([str(ia / "py" / "Scripts" / "python.exe"), str(VOZ), *args], capture_output=True, text=True,
                       timeout=600, env={**os.environ, "PS1_IA_DIR": str(ia)})
    if r.returncode != 0:
        raise AssertionError(r.stderr[-2000:])
    return json.loads(r.stdout.strip().splitlines()[-1])


def vogal(caminho: Path, f0: float = 120.0, sr: int = 24000, seg: float = 1.6) -> None:
    n = int(sr * seg)
    fase = np.cumsum(f0 * (1 + 0.01 * np.sin(2 * np.pi * 5 * np.arange(n) / sr)) / sr)
    y = np.diff(np.floor(fase), prepend=0.0)
    from scipy.signal import lfilter  # noqa: PLC0415 (o scipy vem com o numpy nas máquinas do projeto)

    for f, bw in ((700, 80), (1220, 90), (2600, 120), (3300, 150)):
        r = np.exp(-np.pi * bw / sr)
        b, c = 2 * r * np.cos(2 * np.pi * f / sr), -r * r
        y = lfilter([1 - b - c], [1, -b, -c], y)
    y = y / np.max(np.abs(y)) * 0.8
    with wave.open(str(caminho), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(sr)
        w.writeframes((y * 32767).astype("<i2").tobytes())


class VozPerfil(unittest.TestCase):
    def setUp(self) -> None:
        if pasta_ia() is None:
            self.skipTest("sem o ambiente das IAs (tools/ia/py)")
        try:
            import scipy  # noqa: F401
        except ImportError:
            self.skipTest("sem o scipy para montar a vogal")

    def test_tom_e_formante_separados_na_vogal(self) -> None:
        with tempfile.TemporaryDirectory(dir="D:/PSX_TEMP" if os.path.isdir("D:/PSX_TEMP") else None) as d:
            ent = Path(d) / "vogal.wav"
            vogal(ent)
            base = rodar("medir", str(ent))
            self.assertAlmostEqual(base["f0_hz"], 120.0, delta=1.5)
            self.assertAlmostEqual(base["f1_hz"], 700.0, delta=70.0)
            self.assertAlmostEqual(base["f2_hz"], 1220.0, delta=60.0)
            casos = [({"tom_semitons": 5}, 2 ** (5 / 12), 1.0, 5500),
                     ({"formante": 1.15}, 1.0, 1.15, 6300),
                     ({"f0_hz": 180, "formante": 0.88}, 180 / base["f0_hz"], 0.88, 4840)]
            for perfil, tom, form, teto in casos:
                with self.subTest(perfil=perfil):
                    sai = Path(d) / "saida.wav"
                    rodar("aplicar", str(ent), str(sai), "--perfil", json.dumps(perfil))
                    m = rodar("medir", str(sai), "--teto-formante", str(teto))
                    self.assertAlmostEqual(m["f0_hz"] / base["f0_hz"], tom, delta=0.02 * tom)
                    self.assertAlmostEqual(m["f1_hz"] / base["f1_hz"], form, delta=0.04 * form)
                    self.assertAlmostEqual(m["f2_hz"] / base["f2_hz"], form, delta=0.04 * form)

    def test_lote_guarda_a_bruta_e_bate_na_voz_do_kokoro(self) -> None:
        ia = pasta_ia()
        if not (ia / "modelos" / "kokoro" / "kokoro-v1.0.onnx").is_file():
            self.skipTest("sem o modelo do Kokoro")
        with tempfile.TemporaryDirectory(dir="D:/PSX_TEMP" if os.path.isdir("D:/PSX_TEMP") else None) as d:
            bruta, pronta = Path(d) / "bruta", Path(d) / "pronta"
            pedido = Path(d) / "kokoro.json"
            pedido.write_text(json.dumps({"voz": "pf_dora", "idioma": "pt-br", "saida": str(bruta / "dora"), "falas": [
                {"id": "f1", "texto": "A ponte caiu na noite passada, e ninguém voltou do outro lado."}]}), encoding="utf-8")
            r = subprocess.run([str(ia / "py" / "Scripts" / "python.exe"), str(RAIZ / "tools" / "ia_workers" / "kokoro_falas.py"),
                                "--pedido", str(pedido)], capture_output=True, text=True, timeout=600, env={**os.environ, "PS1_IA_DIR": str(ia)})
            self.assertEqual(r.returncode, 0, r.stderr[-2000:])
            antes_bytes = (bruta / "dora" / "f1.wav").read_bytes()
            lote = Path(d) / "lote.json"
            lote.write_text(json.dumps({"bruta": str(bruta), "saida": str(pronta),
                                        "personagens": {"dora": {"f0_hz": 150, "formante": 0.9}}}), encoding="utf-8")
            rodar("lote", "--pedido", str(lote))
            self.assertEqual((bruta / "dora" / "f1.wav").read_bytes(), antes_bytes, "a gravação bruta mudou")
            fala = json.loads((pronta / "dora" / "perfil_aplicado.json").read_text(encoding="utf-8"))["falas"][0]
            self.assertAlmostEqual(fala["depois"]["f0_hz"], 150.0, delta=150 * 0.03)
            self.assertAlmostEqual(fala["depois"]["f1_hz"] / fala["antes"]["f1_hz"], 0.9, delta=0.9 * 0.06)
            self.assertAlmostEqual(fala["depois"]["f2_hz"] / fala["antes"]["f2_hz"], 0.9, delta=0.9 * 0.06)
            lote.write_text(json.dumps({"bruta": str(bruta), "saida": str(bruta / "x"), "personagens": {}}), encoding="utf-8")
            with self.assertRaises(AssertionError):
                rodar("lote", "--pedido", str(lote))

    def test_cadeias_faixa_e_taxa_medidas(self) -> None:
        """VZ2: ruído branco a 44,1 kHz por cada cadeia; a taxa do arquivo é a mínima do PS2 e a energia fica na faixa."""
        from scipy.signal import welch  # noqa: PLC0415

        cadeias = rodar("cadeias")["cadeias"]
        self.assertEqual(sorted(cadeias), sorted(["radio", "alienigena", "monstro", "robo", "zumbi", "crianca", "idoso"]))
        self.assertEqual(cadeias["radio"]["taxa"], 8000)
        with tempfile.TemporaryDirectory(dir="D:/PSX_TEMP" if os.path.isdir("D:/PSX_TEMP") else None) as d:
            ent = Path(d) / "ruido.wav"
            ruido = np.random.default_rng(1).standard_normal(44100 * 3) * 0.25
            with wave.open(str(ent), "wb") as w:
                w.setnchannels(1)
                w.setsampwidth(2)
                w.setframerate(44100)
                w.writeframes((np.clip(ruido, -1, 1) * 32767).astype("<i2").tobytes())
            for tipo, c in cadeias.items():
                with self.subTest(cadeia=tipo):
                    sai = Path(d) / f"{tipo}.wav"
                    rodar("aplicar", str(ent), str(sai), "--perfil", json.dumps({"cadeia": tipo, "tom_semitons": 0, "formante": 1}))
                    with wave.open(str(sai), "rb") as w:
                        taxa = w.getframerate()
                        y = np.frombuffer(w.readframes(w.getnframes()), dtype="<i2").astype(np.float64)
                    baixo, topo = c["faixa"]
                    self.assertEqual(taxa, c["taxa"])
                    self.assertGreaterEqual(taxa / 2, topo)
                    menores = [t for t in (8000, 11025, 16000, 22050) if t < taxa]
                    if menores:  # a taxa é a mínima: a próxima menor não cobriria o topo da faixa
                        self.assertLess(menores[-1] / 2, topo)
                    f, p = welch(y, taxa, nperseg=4096)
                    tot = p.sum()
                    self.assertGreaterEqual(p[(f >= baixo) & (f <= topo)].sum() / tot, 0.98)
                    self.assertLessEqual(p[f < baixo / 2].sum() / tot, 0.005)
                    self.assertLessEqual(p[f > topo * 1.25].sum() / tot, 0.005)


if __name__ == "__main__":
    unittest.main()
