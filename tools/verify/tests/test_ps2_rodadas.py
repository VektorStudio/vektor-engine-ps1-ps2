"""22/11/2026: a escolha das rodadas do gate ps2 pelo que mudou (tools/verify/ps2.py, rodadas_por_mudanca e o reaproveitar)."""
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import ps2  # noqa: E402


def _status(*arquivos: str):
    saida = "".join(f" M {a}\n" for a in arquivos)
    return mock.patch.object(ps2.subprocess, "run", return_value=subprocess.CompletedProcess([], 0, saida, ""))


class EscolhaTests(unittest.TestCase):
    def test_so_o_ps2gl(self):
        with _status("engines/ps2/modelo3d/src/mundo_gl.cpp"):
            rodadas, dotnet, pesaram = ps2.rodadas_por_mudanca(Path("."))
        self.assertEqual(rodadas, {"modelo3d", "ps2gl"})
        self.assertFalse(dotnet)
        self.assertEqual(pesaram, ["engines/ps2/modelo3d/src/mundo_gl.cpp"])

    def test_arquivo_comum_da_engine_roda_todas(self):
        with _status("docs/x.md", "engines/ps2/modelo3d/src/main.c"):
            rodadas, dotnet, _ = ps2.rodadas_por_mudanca(Path("."))
        self.assertIsNone(rodadas)
        self.assertTrue(dotnet)

    def test_o_proprio_gate_roda_todas(self):
        with _status("tools/verify/ps2.py"):
            self.assertIsNone(ps2.rodadas_por_mudanca(Path("."))[0])

    def test_csharp_do_ps2_roda_as_do_ps1cli_e_o_dotnet(self):
        with _status("src/Ps1Engine.Core/Ps2/Ps2Ceu.cs", "src/Ps1Engine.Studio/bin2/Debug/x.pdb"):
            rodadas, dotnet, pesaram = ps2.rodadas_por_mudanca(Path("."))
        self.assertIn("disco", rodadas)
        self.assertIn("demo", rodadas)
        self.assertTrue(dotnet)
        self.assertEqual(len(pesaram), 1)

    def test_so_documento_nenhuma_rodada(self):
        with _status("docs/FILA.md", "projects_ps2/OFarolDaIlhaCinza/src/main.c"):
            rodadas, dotnet, _ = ps2.rodadas_por_mudanca(Path("."))
        self.assertEqual(rodadas, set())
        self.assertFalse(dotnet)

    def test_o_farol_nao_roda_nada(self):
        # MJ13 (24/11): o Farol saiu do gate; mexer nele não escolhe nenhuma rodada
        with _status("projects_ps2/OFarolDaIlhaCinza/scripts/jogo.lua"):
            self.assertEqual(ps2.rodadas_por_mudanca(Path("."))[0], set())


class ReaproveitarTests(unittest.TestCase):
    def test_a_tela_salva_volta_igual(self):
        px = bytes((i * 7) & 0xFF for i in range(ps2.L * ps2.A * 3))
        with tempfile.TemporaryDirectory() as d, mock.patch.object(ps2, "__file__", str(Path(d) / "ps2.py")):
            ps2._salvar("rodada x", px, ["PS2ENGINE:A OK", "PS2ENGINE:B FAIL quebrou"])
            ps2.REAPROVEITADAS.clear()
            probs, linhas, volta = ps2._reaproveitar("rodada x", ["A OK"])
        self.assertEqual(volta, px)
        self.assertEqual(probs, ["rodada x: PS2ENGINE:B FAIL quebrou"])
        self.assertEqual(len(linhas), 2)
        self.assertEqual(len(ps2.REAPROVEITADAS), 1)

    def test_sem_registro_roda(self):
        with tempfile.TemporaryDirectory() as d, mock.patch.object(ps2, "__file__", str(Path(d) / "ps2.py")):
            self.assertIsNone(ps2._reaproveitar("nunca rodou", None))

    def test_selecao(self):
        with mock.patch.object(ps2, "SELECAO", {"ps2gl"}):
            self.assertTrue(ps2._selecionada("editor de personagem (53) pelo ps2gl"))
            self.assertFalse(ps2._selecionada("demo: O Farol da Ilha Cinza"))
        with mock.patch.object(ps2, "SELECAO", None):
            self.assertTrue(ps2._selecionada("qualquer"))


if __name__ == "__main__":
    unittest.main()
