"""PRDS5 (28/11/2026): o PC da Central com o protocolo v1: o OLA com as capacidades e as linhas dentro dos quadros (o CRC
e a sequência conferidos), com uma Central falsa no socket."""
from __future__ import annotations

import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import test_central_pc_batida as tb  # noqa: E402  (o módulo: o BatidaTest não roda duas vezes)

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "prds"))
import protocolo as P  # noqa: E402


class QuadrosTest(tb.BatidaTest):
    test_responde_a_batida = test_fecha_a_conexao_muda = test_derruba_so_a_primeira = None  # já no BatidaTest

    def test_ola_antigo_fica_sem_caps(self):
        s, ln = self._conectar()  # "OLA CENTRAL 1"
        ln.f.close()
        s.close()
        self.assertIn("PC:CAPS em comum 0 (nenhuma: as linhas cruas)", self._texto())

    def test_quadros(self):
        import socket
        s = socket.create_connection(("127.0.0.1", self.m.PORTA), timeout=5)
        f = s.makefile("rb")
        s.sendall(b"OLA CENTRAL 2 caps=65\n")
        resp = f.readline().decode()
        self.assertTrue(resp.startswith("OLA PC 2 caps="), resp)
        for seq, texto in ((1, "PRDS:HW bios X medido"), (2, "PRDS:CENTRAL q=1 fps=60.0"), (5, "PRDS:IOP modulos=20 rede=ok")):
            q = P.montar(1, P.T_LINHA, texto.encode(), seq, 1000 * seq, P.F_COMPRIMIDO)
            s.sendall(f"QUADRO {len(q)}\n".encode() + q)
        ruim = bytearray(P.montar(1, P.T_LINHA, b"PRDS:X", 6, 0))
        ruim[-1] ^= 1
        s.sendall(f"QUADRO {len(ruim)}\n".encode() + ruim)
        f.close()
        s.close()
        t = self._texto()
        self.assertIn("PC:CAPS em comum 65 (telemetria, captura_gs, batida, packbits)", t)
        for linha in ("PRDS:HW bios X medido", "PRDS:CENTRAL q=1 fps=60.0", "PRDS:IOP modulos=20 rede=ok"):
            self.assertIn(linha, t)
        self.assertNotIn("PRDS:X", t)
        self.assertIn("PC:QUADROS canal=telemetria recebidos=3 perdidos=2 repetidos=0 fora_de_ordem=0 erros=1", t)


class LeituraTempoCapturaTest(tb.BatidaTest):
    """PRDS9 (a leitura da memória), PRDS13 (o instante de cada linha) e PRDS12 (a medida da captura no PC)."""
    test_responde_a_batida = test_fecha_a_conexao_muda = test_derruba_so_a_primeira = None

    def test_leitura_da_memoria(self):
        import zlib
        self.m.LER_TESTE[0] = True
        s, ln = self._conectar()  # o teste da leitura sai logo depois do OLA
        self.assertEqual(ln.ler(), "LER 00100000 64")
        dados = bytes(range(64))
        s.sendall(f"MEM 00100000 64 {zlib.crc32(dados):08x}\n".encode() + dados)
        self.assertEqual(ln.ler(), "LER 00000000 16")  # um pedido por vez: o 2º só depois da resposta do 1º
        s.sendall(b"MEMERRO 00000000 16 fora da RAM do EE\n")
        self.m.PEDIDOS.append("LER 70000000 16")  # o pedido da entrada sai na próxima batida
        s.sendall(b"BATIDA 2\n")
        self.assertEqual((ln.ler(), ln.ler()), ("BATIDA 2", "LER 70000000 16"))
        ln.f.close()
        s.close()
        t = self._texto()
        self.assertIn("PC:MEM 00100000 64 bytes, o CRC conferido", t)
        self.assertIn("PC:MEMHEX 00100000 " + dados[:32].hex(), t)
        self.assertIn("PC:MEMHEX 00100020 " + dados[32:].hex(), t)
        self.assertIn("PC:MEM recusada pela Central: 00000000 16 fora da RAM do EE", t)
        self.assertEqual((Path(self.tmp.name) / "mem_00100000.bin").read_bytes(), dados)
        # PRDS13: um instante por linha do registro, em ordem
        tempos = [int(x) for x in (Path(self.tmp.name) / "r.tempos").read_text().split()]
        self.assertEqual(len(tempos), len(t.splitlines()))
        self.assertEqual(tempos, sorted(tempos))

    def test_a_medida_da_captura(self):
        mon = self.m.Monitor(Path(self.tmp.name), self.reg)
        mon.png_em = 1e18  # sem PNG no teste
        for _ in range(3):
            mon.receber(160, 112, bytes(160 * 112 * 2))
        mon.medida["160x112"][2] -= 1.0  # os 3 quadros em 1 s
        (l,) = mon.medir()
        self.assertRegex(l, r"^PC:CAPTURA tamanho=160x112 quadros=3 por_segundo=[12]\.\d\d kb_por_segundo=\d+\.\d kb_por_quadro=35\.0$")


if __name__ == "__main__":
    unittest.main()
