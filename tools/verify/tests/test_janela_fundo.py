"""JD1 (12/11/2026): a janela dos emuladores nos gates abre minimizada (o padrão) ou fora da tela (PS_JANELA_MODO=fora)."""
import os
import sys
import unittest
from pathlib import Path
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import janela_fundo  # noqa: E402


class ModoTest(unittest.TestCase):
    def test_o_padrao_e_o_centro(self):
        # JD2 (13/11/2026): no centro da tela; o JD1 (minimizada) e o fora da tela pela variável
        with mock.patch.dict(os.environ, {"PS_JANELA_MODO": ""}):
            self.assertEqual(janela_fundo.modo(), "centro")

    def test_fora_e_minimizada_pela_variavel(self):
        with mock.patch.dict(os.environ, {"PS_JANELA_MODO": "Fora"}):
            self.assertEqual(janela_fundo.modo(), "fora")
        with mock.patch.dict(os.environ, {"PS_JANELA_MODO": "minimizada"}):
            self.assertEqual(janela_fundo.modo(), "minimizada")
        with mock.patch.dict(os.environ, {"PS_JANELA_MODO": "outra coisa"}):
            self.assertEqual(janela_fundo.modo(), "centro")

    @unittest.skipUnless(sys.platform == "win32", "só no Windows")
    def test_a_janela_vai_para_o_centro(self):
        import ctypes
        import subprocess
        import time
        from ctypes import wintypes
        p = subprocess.Popen([sys.executable, "-c", "import tkinter as t; r = t.Tk(); r.title('JD2 teste'); r.geometry('300x200+5+5'); r.after(8000, r.destroy); r.mainloop()"])
        try:
            with mock.patch.dict(os.environ, {"PS_JANELA_MODO": "", "PS_JANELA_VISIVEL": ""}):
                f = janela_fundo.Fundo(p)
                fim = time.time() + 5
                while time.time() < fim and not f.movidas:
                    time.sleep(0.1)
                time.sleep(0.3)
                f.parar()
            self.assertTrue(f.movidas, "a janela do teste não apareceu")
            h = next(iter(f.movidas))
            u = ctypes.windll.user32
            r = wintypes.RECT()
            u.GetWindowRect(h, ctypes.byref(r))
            cx, cy = (r.left + r.right) // 2, (r.top + r.bottom) // 2
            self.assertFalse(u.IsIconic(h))
            self.assertLessEqual(abs(cx - u.GetSystemMetrics(0) // 2), 2)
            self.assertLessEqual(abs(cy - u.GetSystemMetrics(1) // 2), 2)
        finally:
            p.terminate()

    @unittest.skipUnless(sys.platform == "win32", "só no Windows")
    def test_a_janela_minimizada_fica_na_barra(self):
        import ctypes
        import subprocess
        import time
        # uma janela do próprio Python (o notepad.exe do Windows 11 abre o Bloco de Notas da Loja em outro processo)
        p = subprocess.Popen([sys.executable, "-c", "import tkinter as t; r = t.Tk(); r.title('JD1 teste'); r.after(8000, r.destroy); r.mainloop()"])
        try:
            with mock.patch.dict(os.environ, {"PS_JANELA_MODO": "minimizada", "PS_JANELA_VISIVEL": ""}):
                f = janela_fundo.Fundo(p)
                fim = time.time() + 5
                while time.time() < fim and not f.movidas:
                    time.sleep(0.1)
                f.parar()
            self.assertTrue(f.movidas, "a janela do teste não apareceu")
            h = next(iter(f.movidas))
            self.assertTrue(ctypes.windll.user32.IsIconic(h))   # minimizada
            self.assertTrue(ctypes.windll.user32.IsWindowVisible(h))  # e ainda na barra de tarefas
        finally:
            p.terminate()


if __name__ == "__main__":
    unittest.main()
