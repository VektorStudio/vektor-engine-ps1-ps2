"""O nó de projeção do fluxo de asset 3D (tools/asset3d/comfyui_psx_projecao): a prova de ida e volta roda com o Python
do ComfyUI portátil (torch e os nós de malha dele). Sem o ComfyUI neste computador, o teste é pulado."""
import os
import subprocess
import sys
import unittest
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[3]
COMFYUI = Path(os.environ.get("COMFYUI", ""))
PYTHON = COMFYUI.parent / "python_embeded" / ("python.exe" if sys.platform == "win32" else "python")


class ProjecaoTests(unittest.TestCase):
    def test_ida_e_volta(self):
        if not PYTHON.exists():
            self.skipTest(f"sem o ComfyUI portátil em {COMFYUI}")
        r = subprocess.run([str(PYTHON), str(RAIZ / "tools" / "asset3d" / "prova_projecao.py"), str(COMFYUI)],
                           capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=600)
        saida = r.stdout + r.stderr
        self.assertEqual(r.returncode, 0, saida[-1500:])
        linhas = saida.splitlines()
        self.assertIn("APROVADO", linhas, saida[-1500:])
        self.assertIn("APROVADO (foco)", linhas, saida[-1500:])


if __name__ == "__main__":
    unittest.main()
