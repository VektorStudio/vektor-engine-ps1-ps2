"""12/11/2026 (QH2a): a cópia dos gates rápidos (emulator._sincronizar) entrega o arquivo mudado mais novo que o .o da
rodada anterior, para o make recompilar (com a data da origem, um impact.c novo chegava "velho" e a rota ligava o .o
antigo: "undefined reference to Impact_DrawCabo")."""
import os
import subprocess
import sys
import tempfile
import time
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import emulator  # noqa: E402


class SincronizarTest(unittest.TestCase):
    def test_o_arquivo_mudado_chega_mais_novo_que_o_objeto(self):
        with tempfile.TemporaryDirectory() as raiz, tempfile.TemporaryDirectory() as copia:
            raiz, copia = Path(raiz), Path(copia)
            subprocess.run(["git", "init", "-q"], cwd=raiz, check=True)
            src = raiz / "p" / "src" / "a.c"
            src.parent.mkdir(parents=True)
            src.write_text("int a;\n", encoding="utf-8")
            antigo = time.time() - 3600
            os.utime(src, (antigo, antigo))  # a origem com data velha, como um arquivo que não mudava há horas
            emulator._sincronizar(copia, ["p"], raiz)
            dst = copia / "p" / "src" / "a.c"
            self.assertEqual(dst.read_text(encoding="utf-8"), "int a;\n")
            obj = copia / "p" / "a.o"
            obj.write_bytes(b"o")  # o objeto da rodada anterior, mais novo que tudo
            antes_obj = obj.stat().st_mtime
            # a origem muda, mas com a data ainda mais velha que o .o (o caso do copy2)
            src.write_text("int a; int b;\n", encoding="utf-8")
            os.utime(src, (antigo + 10, antigo + 10))
            time.sleep(0.05)
            emulator._sincronizar(copia, ["p"], raiz)
            self.assertEqual(dst.read_text(encoding="utf-8"), "int a; int b;\n")
            self.assertGreaterEqual(dst.stat().st_mtime, antes_obj)  # o make vê a mudança
            # sem mudança na origem, a cópia não é refeita
            m = dst.stat().st_mtime
            time.sleep(0.05)
            emulator._sincronizar(copia, ["p"], raiz)
            self.assertEqual(dst.stat().st_mtime, m)


if __name__ == "__main__":
    unittest.main()
