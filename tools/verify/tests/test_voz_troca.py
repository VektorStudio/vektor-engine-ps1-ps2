"""VZ5: a troca de voz do OpenVoice v2 no ONNX Runtime (tools/ia_workers/voz_troca.py). A fala da pf_dora trocada
para o pm_santa (as duas do Kokoro) fica mais perto do alvo que da origem pela impressão do VZ4, e o gate do VZ4 separa
a voz trocada da original; sem o Kokoro e sem o CONSENTIMENTO.txt na pasta do alvo, a troca recusa."""
from __future__ import annotations

import json
import os
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

from test_voz_perfil import RAIZ, pasta_ia

TROCA = RAIZ / "tools" / "ia_workers" / "voz_troca.py"
SEM = RAIZ / "tools" / "ia_workers" / "voz_semelhanca.py"


class TesteTroca(unittest.TestCase):
    def setUp(self) -> None:
        self.ia = pasta_ia()
        if self.ia is None or not (self.ia / "modelos" / "openvoice_v2" / "conversor.onnx").is_file():
            self.skipTest("sem o conversor.onnx do OpenVoice v2 (voz_troca.py exportar)")
        if not (self.ia / "modelos" / "kokoro" / "kokoro-v1.0.onnx").is_file():
            self.skipTest("sem o modelo do Kokoro")
        self.py = str(self.ia / "py" / "Scripts" / "python.exe")
        self.env = {**os.environ, "PS1_IA_DIR": str(self.ia)}

    def _rodar(self, *args: str) -> subprocess.CompletedProcess:
        return subprocess.run([self.py, *args], capture_output=True, text=True, timeout=900, env=self.env)

    def test_troca_vai_para_o_alvo_e_recusa_sem_consentimento(self) -> None:
        with tempfile.TemporaryDirectory(dir="D:/PSX_TEMP" if os.path.isdir("D:/PSX_TEMP") else None) as t:
            d = Path(t)
            pedido = d / "dora.json"
            pedido.write_text(json.dumps({"voz": "pf_dora", "idioma": "pt-br", "saida": str(d / "dora"), "falas": [
                {"id": "f0", "texto": "Ninguém sai da vila depois que o sol se põe, nem mesmo o padeiro."},
                {"id": "f1", "texto": "O barqueiro cobra duas moedas e não responde a pergunta nenhuma."}]}), encoding="utf-8")
            r = self._rodar(str(RAIZ / "tools" / "ia_workers" / "kokoro_falas.py"), "--pedido", str(pedido))
            self.assertEqual(r.returncode, 0, r.stderr[-2000:])

            # sem consentimento: recusa
            sem = d / "dublador"
            sem.mkdir()
            shutil.copy(d / "dora" / "f0.wav", sem / "f0.wav")
            r = self._rodar(str(TROCA), "trocar", "--origem", str(d / "dora" / "f1.wav"), "--alvo", str(sem), "--saida", str(d / "x.wav"))
            self.assertNotEqual(r.returncode, 0)
            self.assertIn("CONSENTIMENTO", r.stderr)
            self.assertFalse((d / "x.wav").exists())

            # as duas falas da dora trocadas para o pm_santa
            vozes = d / "vozes"
            for f in ("f0", "f1"):
                r = self._rodar(str(TROCA), "trocar", "--origem", str(d / "dora" / f"{f}.wav"), "--alvo-kokoro", "pm_santa",
                                "--saida", str(vozes / "trocada" / f"{f}.wav"))
                self.assertEqual(r.returncode, 0, r.stderr[-2000:])
                info = json.loads(r.stdout.strip().splitlines()[-1])
                self.assertLess(info["segundos_troca"], 3 * info["segundos_fala"], info)
            (vozes / "dora").mkdir()
            for f in ("f0", "f1"):
                shutil.copy(d / "dora" / f"{f}.wav", vozes / "dora" / f"{f}.wav")
            # o alvo: falas novas do pm_santa (textos diferentes dos da referência da troca)
            pedido.write_text(json.dumps({"voz": "pm_santa", "idioma": "pt-br", "saida": str(vozes / "santa"), "falas": [
                {"id": "s0", "texto": "Ninguém sai da vila depois que o sol se põe, nem mesmo o padeiro."},
                {"id": "s1", "texto": "O barqueiro cobra duas moedas e não responde a pergunta nenhuma."}]}), encoding="utf-8")
            r = self._rodar(str(RAIZ / "tools" / "ia_workers" / "kokoro_falas.py"), "--pedido", str(pedido))
            self.assertEqual(r.returncode, 0, r.stderr[-2000:])

            r = self._rodar(str(SEM), "--pasta", str(vozes), "--limite", "0.99")
            tab = json.loads(r.stdout.strip().splitlines()[-1])
            s = {frozenset((p["a"], p["b"])): p["semelhanca"] for p in tab["pares"]}
            ao_alvo, a_origem = s[frozenset(("trocada", "santa"))], s[frozenset(("trocada", "dora"))]
            self.assertGreater(ao_alvo, a_origem, tab)
            # o gate do VZ4 (o limite padrão) não confunde a voz trocada com a original
            shutil.rmtree(vozes / "santa")
            r = self._rodar(str(SEM), "--pasta", str(vozes))
            self.assertEqual(r.returncode, 0, r.stdout[-1500:])


if __name__ == "__main__":
    unittest.main()
