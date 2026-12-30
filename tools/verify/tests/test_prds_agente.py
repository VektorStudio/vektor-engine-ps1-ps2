"""PRDS10 (28/11/2026): o agente do jogo (engines/ps2/prds/sdk): o jogo de demonstração compilado no PC com o gcc, as
linhas que ele manda, o limite por quadro, o custo medido e a leitura pelo motor de análise (tools/prds/analise.py)."""
from __future__ import annotations

import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[3]
SDK = RAIZ / "engines" / "ps2" / "prds" / "sdk"  # o jogo de demonstração
ENGINE = RAIZ / "engines" / "ps2" / "modelo3d" / "src"  # o agente, dentro da engine (04/12)
sys.path.insert(0, str(RAIZ / "tools" / "prds"))
import analise as A  # noqa: E402


def _gcc() -> str | None:
    return shutil.which("gcc") or (r"C:\w64devkit\bin\gcc.exe" if Path(r"C:\w64devkit\bin\gcc.exe").exists() else None)


@unittest.skipUnless(_gcc(), "sem o gcc do PC")
class AgenteTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = tempfile.TemporaryDirectory()
        exe = Path(cls.tmp.name) / "demo.exe"
        r = subprocess.run([_gcc(), "-std=c99", "-O2", "-Wall", "-Wextra", "-Werror", "-Wdouble-promotion", "-Wno-error=double-promotion",
                            f"-I{ENGINE}", str(SDK / "demo_agente.c"), str(ENGINE / "prds_agente.c"), "-o", str(exe)], capture_output=True, text=True)
        if r.returncode != 0:
            raise AssertionError("o agente não compilou:\n" + r.stdout + r.stderr)
        cls.linhas = subprocess.run([str(exe)], capture_output=True, text=True, check=True).stdout.splitlines()

    @classmethod
    def tearDownClass(cls):
        cls.tmp.cleanup()

    def test_as_linhas(self):
        tipos = {re.match(r"PRDS:(\w+)", l).group(1) for l in self.linhas if l.startswith("PRDS:")}
        self.assertEqual(tipos, {"AG", "ENT", "EVT", "REC", "MEMJ", "DES", "FIS", "EXC"})
        self.assertEqual(sum(l.startswith("PRDS:AG ") for l in self.linhas), 10)  # 600 quadros, um resumo a cada 60
        # cada entidade no máximo a cada 10 quadros (a cortada pelo limite sai no quadro seguinte)
        ent: dict[str, list[int]] = {}
        for l in self.linhas:
            m = re.match(r"PRDS:ENT q=(\d+) id=(\d+)", l)
            if m:
                ent.setdefault(m.group(2), []).append(int(m.group(1)))
        self.assertEqual(sorted(ent), ["0", "1", "2", "3"])
        for qs in ent.values():
            self.assertGreaterEqual(len(qs), 55)
            self.assertTrue(all(b - a >= 10 for a, b in zip(qs, qs[1:])), qs)
        self.assertIn("PRDS:EXC q=499 codigo=7 pc=00123456 texto=teste_da_demo", self.linhas)

    def test_o_limite_por_quadro(self):
        # no quadro 120 há 4 entidades, a colisão e a memória/desenho/física: passa de 4 linhas e o resto é cortado
        por_q: dict[str, int] = {}
        for l in self.linhas:
            m = re.match(r"PRDS:(?!EXC)\w+ q=(\d+)", l)
            if m:
                por_q[m.group(1)] = por_q.get(m.group(1), 0) + 1
        self.assertLessEqual(max(por_q.values()), 4 + 1)  # +1: a PRDS:AG do fim do quadro (a contagem começa no quadro seguinte)
        fim = self.linhas[-1]
        self.assertTrue(fim.startswith("DEMO custo_ms="), fim)
        self.assertGreater(int(re.search(r"cortadas=(\d+)", fim).group(1)), 0)

    def test_o_motor_de_analise_le(self):
        r = A.analisar(self.linhas)
        regras = {a["regra"]: a for a in r["alertas"]}
        self.assertEqual(regras["excecao"]["severidade"], "crítica")
        self.assertIn("jogo_quadro_lento", regras)   # os quadros 400 a 409 a 24 ms
        self.assertIn("agente_cortou", regras)
        self.assertEqual(r["classes"].get("instrumentado"), sum(l.startswith("PRDS:") for l in self.linhas))
        self.assertEqual(len(r["recusados"]), 1)     # só a linha DEMO do fim


if __name__ == "__main__":
    unittest.main()
