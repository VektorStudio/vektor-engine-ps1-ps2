"""PRDS14 (28/11/2026): a carga e a estabilidade do lado do PC da Central (tools/prds/central_pc.py), com Centrais falsas:
5000 quadros v1 e 100 quadros do monitor de uma vez, sem perder nem estragar nada; 30 conexões que entram e caem; um
quadro estragado no meio não derruba a conexão."""
from __future__ import annotations

import socket
import sys
import time
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import test_central_pc_batida as tb  # noqa: E402

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "prds"))
import protocolo as P  # noqa: E402


class CargaTest(tb.BatidaTest):
    test_responde_a_batida = test_fecha_a_conexao_muda = test_derruba_so_a_primeira = None

    def _ola(self):
        s = socket.create_connection(("127.0.0.1", self.m.PORTA), timeout=10)
        f = s.makefile("rb")
        s.sendall(b"OLA CENTRAL 2 caps=75\n")
        self.assertTrue(f.readline().startswith(b"OLA PC 2"))
        return s, f

    def test_5000_quadros_e_o_monitor(self):
        s, f = self._ola()
        t0 = time.time()
        buf = bytearray()
        for i in range(1, 5001):
            q = P.montar(1, P.T_LINHA, f"PRDS:CENTRAL q={i} fps=60.0 quadro_ms=1.0".encode(), i, i * 1000, P.F_COMPRIMIDO)
            buf += f"QUADRO {len(q)}\n".encode() + q
            if i == 2500:
                ruim = bytearray(P.montar(1, P.T_LINHA, b"PRDS:X", 99999, 0))
                ruim[-1] ^= 1
                buf += f"QUADRO {len(ruim)}\n".encode() + ruim
        s.sendall(bytes(buf))
        tela = bytes(160 * 112 * 2)
        for i in range(100):
            s.sendall(f"TELA {i} 160 112 {len(tela)}\n".encode() + tela)
        vistos = 0
        while vistos < 100:
            l = f.readline()
            self.assertTrue(l, "o PC fechou antes de confirmar os quadros")
            vistos += l.startswith(b"VISTO")
        f.close()
        s.close()
        t = self._texto()
        dt = time.time() - t0
        self.assertEqual(t.count("PRDS:CENTRAL q="), 5000)
        self.assertIn("PC:QUADROS canal=telemetria recebidos=5000 perdidos=0 repetidos=0 fora_de_ordem=0 erros=1", t)
        self.assertLess(dt, 120, f"a carga levou {dt:.1f} s")

    def test_30_conexoes_que_caem(self):
        for i in range(30):
            s, f = self._ola()
            s.sendall(f"BATIDA {i}\n".encode())
            self.assertEqual(f.readline(), f"BATIDA {i}\n".encode())
            f.close()
            s.close()
        for _ in range(50):
            t = (Path(self.tmp.name) / "r.log").read_text(encoding="utf-8")
            if t.count("desconectou") == 30:
                break
            time.sleep(0.1)
        self.assertEqual((t.count("PC:CONEXAO a Central conectou"), t.count("desconectou")), (30, 30))
        s, f = self._ola()  # o PC continua atendendo
        f.close()
        s.close()


if __name__ == "__main__":
    unittest.main()
