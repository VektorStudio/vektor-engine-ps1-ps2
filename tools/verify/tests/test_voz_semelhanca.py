"""VZ4: o gate da semelhança entre as vozes (tools/ia_workers/voz_semelhanca.py) com falas do Kokoro: dois "personagens"
com a mesma voz reprovam; dois com vozes diferentes passam."""
from __future__ import annotations

import json
import os
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

from test_voz_perfil import RAIZ, pasta_ia

SEM = RAIZ / "tools" / "ia_workers" / "voz_semelhanca.py"
FALAS = ["A ponte caiu na noite passada, e ninguém voltou do outro lado.",
         "Guarde a lanterna, o óleo está acabando e a estrada é longa.",
         "Se o sino tocar de novo, fechem as janelas e fiquem quietos."]


class TesteSemelhanca(unittest.TestCase):
    def setUp(self) -> None:
        self.ia = pasta_ia()
        if self.ia is None or not (self.ia / "modelos" / "kokoro" / "kokoro-v1.0.onnx").is_file():
            self.skipTest("sem a venv das IAs ou o modelo do Kokoro")
        self.py = str(self.ia / "py" / "Scripts" / "python.exe")
        self.env = {**os.environ, "PS1_IA_DIR": str(self.ia)}

    def _falas(self, d: Path, voz: str) -> Path:
        pedido = d / f"{voz}.json"
        pedido.write_text(json.dumps({"voz": voz, "idioma": "pt-br", "saida": str(d / "kokoro" / voz),
                                      "falas": [{"id": f"f{i}", "texto": t} for i, t in enumerate(FALAS)]}), encoding="utf-8")
        r = subprocess.run([self.py, str(RAIZ / "tools" / "ia_workers" / "kokoro_falas.py"), "--pedido", str(pedido)],
                           capture_output=True, text=True, timeout=600, env=self.env)
        self.assertEqual(r.returncode, 0, r.stderr[-2000:])
        return d / "kokoro" / voz

    def _gate(self, pasta: Path) -> tuple[int, dict]:
        r = subprocess.run([self.py, str(SEM), "--pasta", str(pasta)], capture_output=True, text=True, timeout=600, env=self.env)
        return r.returncode, json.loads(r.stdout.strip().splitlines()[-1])

    def test_mesma_voz_reprova_e_vozes_diferentes_passam(self) -> None:
        with tempfile.TemporaryDirectory(dir="D:/PSX_TEMP" if os.path.isdir("D:/PSX_TEMP") else None) as t:
            d = Path(t)
            dora, santa = self._falas(d, "pf_dora"), self._falas(d, "pm_santa")
            iguais, diferentes = d / "iguais", d / "diferentes"
            for pasta, (a, b) in ((iguais, (dora, dora)), (diferentes, (dora, santa))):
                for nome, origem, falas in (("guarda", a, ["f0.wav", "f1.wav"]), ("barqueiro", b, ["f2.wav"] if a == b else ["f0.wav", "f1.wav"])):
                    (pasta / nome).mkdir(parents=True)
                    for f in falas:
                        shutil.copy(origem / f, pasta / nome / f)
            rc, r = self._gate(iguais)
            self.assertEqual(rc, 1, r)
            self.assertGreater(r["pares"][0]["semelhanca"], r["limite"])
            rc, r = self._gate(diferentes)
            self.assertEqual(rc, 0, r)
            self.assertLess(r["pares"][0]["semelhanca"], r["limite"])


if __name__ == "__main__":
    unittest.main()
