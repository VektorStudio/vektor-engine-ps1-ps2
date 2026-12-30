"""Regra 33 (29/11): a trava dos gates. Dois processos: o segundo recusa na hora (RC_OCUPADA) enquanto o primeiro, vivo,
segura; a trava de um pid morto é velha e o próximo assume; soltar solta só a própria; o trava.py diz se o dono vive."""
import os
import subprocess
import sys
import tempfile
import time
import unittest
from pathlib import Path

AQUI = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(AQUI))

SEGURA = """
import sys, time
sys.path.insert(0, {aqui!r})
import gate_trava
with gate_trava.trava(["ps2"], "teste"):
    print("PEGOU", flush=True)
    time.sleep(30)
"""
TENTA = """
import sys
sys.path.insert(0, {aqui!r})
import gate_trava
try:
    with gate_trava.trava(["ps2"], "teste2"):
        print("PEGOU")
except gate_trava.Ocupada as e:
    print("OCUPADA", e)
    sys.exit(gate_trava.RC_OCUPADA)
"""


class TravaTests(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.mkdtemp(prefix="trava_")
        self.env = {**os.environ, "GATE_TRAVA_DIR": self.dir}

    def tearDown(self):
        import shutil
        shutil.rmtree(self.dir, ignore_errors=True)

    def py(self, codigo, **kw):
        return subprocess.Popen([sys.executable, "-c", codigo.format(aqui=str(AQUI))], env=self.env, stdout=subprocess.PIPE,
                                stderr=subprocess.STDOUT, text=True, **kw)

    def test_dois_processos_o_segundo_recusa_e_o_morto_e_assumido(self):
        p1 = self.py(SEGURA)
        try:
            self.assertEqual(p1.stdout.readline().strip(), "PEGOU")
            t0 = time.time()
            p2 = self.py(TENTA)
            out, _ = p2.communicate(timeout=20)
            self.assertEqual(p2.returncode, 75, out)  # na hora, sem laço de espera
            self.assertLess(time.time() - t0, 15)
            self.assertIn(f"pid {p1.pid} (vivo)", out)
            r = subprocess.run([sys.executable, str(AQUI / "trava.py"), "ps2"], env=self.env, capture_output=True, text=True)
            self.assertEqual(r.returncode, 1)
            self.assertIn("(vivo)", r.stdout)
        finally:
            p1.kill()  # morre sem soltar: a trava fica velha
            p1.wait()
        self.assertTrue((Path(self.dir) / "ps2_gate_lock").exists())
        r = subprocess.run([sys.executable, str(AQUI / "trava.py"), "ps2"], env=self.env, capture_output=True, text=True)
        self.assertIn("MORTO", r.stdout)
        p3 = self.py(TENTA)
        out, _ = p3.communicate(timeout=20)
        self.assertEqual(p3.returncode, 0, out)
        self.assertIn("era velha", out)
        self.assertIn("PEGOU", out)
        self.assertFalse((Path(self.dir) / "ps2_gate_lock").exists())  # soltou no fim

    def test_soltar_so_a_propria_e_o_erro_solta(self):
        import importlib
        os.environ["GATE_TRAVA_DIR"] = self.dir
        import gate_trava
        importlib.reload(gate_trava)
        try:
            with self.assertRaises(RuntimeError):
                with gate_trava.trava(["ps1"], "x"):
                    raise RuntimeError("o gate caiu")
            self.assertFalse(gate_trava.pasta("ps1").exists())  # o erro também solta
            gate_trava.pasta("ps1").mkdir()
            (gate_trava.pasta("ps1") / "dono.txt").write_text(f"pid={os.getppid()}\n", encoding="utf-8")
            gate_trava.soltar("ps1")
            self.assertTrue(gate_trava.pasta("ps1").exists())  # a de outro pid fica
            # DT-498: com a trava pega, os filhos herdam a pasta e o pid do dono (o TravaEmulador do C#); solta, o pid sai
            with gate_trava.trava(["ps2"], "x"):
                self.assertEqual(os.environ.get("GATE_TRAVA_PS2"), str(os.getpid()))
                self.assertEqual(os.environ.get("GATE_TRAVA_DIR"), self.dir)
            self.assertNotIn("GATE_TRAVA_PS2", os.environ)
        finally:
            os.environ.pop("GATE_TRAVA_DIR", None)


if __name__ == "__main__":
    unittest.main()
