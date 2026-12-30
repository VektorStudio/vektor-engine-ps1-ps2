"""PRDS3 (28/11/2026): a batida e a volta do lado do PC (tools/prds/central_pc.py), com uma Central falsa no socket."""
from __future__ import annotations

import importlib.util
import socket
import tempfile
import threading
import time
import unittest
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[3]


def _modulo():
    spec = importlib.util.spec_from_file_location("central_pc_teste", RAIZ / "tools" / "prds" / "central_pc.py")
    m = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(m)
    return m


def _porta_livre() -> int:
    s = socket.socket()
    s.bind(("127.0.0.1", 0))
    p = s.getsockname()[1]
    s.close()
    return p


class _Linhas:
    def __init__(self, s: socket.socket):
        self.f = s.makefile("rb")

    def ler(self) -> str:
        return self.f.readline().decode().rstrip("\n")


class BatidaTest(unittest.TestCase):
    def setUp(self):
        self.m = _modulo()
        self.m.PORTA = _porta_livre()
        self.tmp = tempfile.TemporaryDirectory()
        self.reg = self.m.Registro(Path(self.tmp.name) / "r.log", mostrar=False)
        self.parar = threading.Event()
        self.t = threading.Thread(target=self.m.servidor_tcp, args=(Path(self.tmp.name), self.reg, self.parar), daemon=True)
        self.t.start()
        time.sleep(0.3)

    def tearDown(self):
        self.parar.set()
        self.t.join(3)
        self.tmp.cleanup()

    def _conectar(self) -> tuple[socket.socket, _Linhas]:
        s = socket.create_connection(("127.0.0.1", self.m.PORTA), timeout=5)
        ln = _Linhas(s)
        s.sendall(b"OLA CENTRAL 1\n")
        self.assertTrue(ln.ler().startswith("OLA PC"))
        return s, ln

    def _texto(self) -> str:
        # a linha do fim da conexão sai quando a thread do PC nota o socket fechado
        t = ""
        for _ in range(30):
            time.sleep(0.1)
            t = (Path(self.tmp.name) / "r.log").read_text(encoding="utf-8")
            if "desconectou" in t:
                break
        return t

    def test_responde_a_batida(self):
        s, ln = self._conectar()
        for n in (1, 2, 3):
            s.sendall(f"BATIDA {n}\n".encode())
            self.assertEqual(ln.ler(), f"BATIDA {n}")
        ln.f.close()
        s.close()
        t = self._texto()
        self.assertIn("PC:BATIDA a Central está viva (1)", t)
        self.assertIn("desconectou (3 batida(s))", t)

    def test_fecha_a_conexao_muda(self):
        self.m.SEM_NADA_S = 0.5
        s, ln = self._conectar()
        time.sleep(1.2)
        self.assertEqual(s.recv(16), b"")  # o PC fechou
        s.close()
        self.assertIn("PC:CONEXAO sem nada da Central em 0.5 s", self._texto())

    def test_derruba_so_a_primeira(self):
        self.m.DERRUBAR_UMA[0] = True
        s, ln = self._conectar()
        s.sendall(b"BATIDA 1\n")
        self.assertEqual(ln.ler(), "BATIDA 1")
        self.assertEqual(s.recv(16), b"")
        s.close()
        s2, ln2 = self._conectar()  # a volta: a 2ª conexão fica
        s2.sendall(b"BATIDA 2\n")
        self.assertEqual(ln2.ler(), "BATIDA 2")
        ln2.f.close()
        s2.close()
        self.assertEqual(self._texto().count("PC:DERRUBADA"), 1)


if __name__ == "__main__":
    unittest.main()
