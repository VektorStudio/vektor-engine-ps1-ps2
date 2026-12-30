"""Testes do depurador do PS2 (tools/ps2debug) sem o emulador: o cliente do PINE contra um PCSX2 de mentira (o mesmo formato
de pedido e resposta), as ferramentas do servidor MCP pela mesma entrada do Claude Code e os nomes do ELF do PS2.
Rodar: python -m unittest tools.verify.tests.test_ps2debug"""

import io
import json
import socket
import struct
import sys
import threading
import unittest
from contextlib import redirect_stdout
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "tools"))

from ps2debug import pine as pn  # noqa: E402
from ps2debug import servidor_mcp as srv  # noqa: E402


class Pcsx2DeMentira:
    """Um servidor PINE com 1 MB de RAM a partir de 0x00100000 (fora dela, recusa como o PCSX2)."""

    BASE, TAM = 0x00100000, 1 << 20

    def __init__(self):
        self.ram = bytearray(self.TAM)
        self.sock = socket.socket()
        self.sock.bind(("127.0.0.1", 0))
        self.sock.listen(1)
        self.porta = self.sock.getsockname()[1]
        threading.Thread(target=self._rodar, daemon=True).start()

    def _rodar(self):
        c, _ = self.sock.accept()
        with c:
            while True:
                cab = c.recv(4, socket.MSG_WAITALL)
                if len(cab) < 4:
                    return
                total, = struct.unpack("<I", cab)
                corpo = c.recv(total - 4, socket.MSG_WAITALL)
                c.sendall(self._responder(corpo[0], corpo[1:]))

    def _responder(self, op, args):
        def ok(d=b""):
            return struct.pack("<IB", 5 + len(d), 0) + d

        if op == pn.VERSAO:
            t = b"PCSX2 de mentira\0"
            return ok(struct.pack("<I", len(t)) + t)
        if op == pn.ESTADO:
            return ok(struct.pack("<I", 1))
        a, = struct.unpack_from("<I", args)
        k = a - self.BASE
        n = {pn.LER8: 1, pn.LER64: 8, pn.ESCREVER8: 1}.get(op, 0)
        if n == 0 or not 0 <= k <= self.TAM - n:
            return struct.pack("<IB", 5, 0xFF)
        if op == pn.ESCREVER8:
            self.ram[k] = args[4]
            return ok()
        return ok(bytes(self.ram[k:k + n]))


def chamar(nome, args=None):
    saida = io.StringIO()
    with redirect_stdout(saida):
        srv.tratar({"jsonrpc": "2.0", "id": 1, "method": "tools/call", "params": {"name": nome, "arguments": args or {}}})
    r = json.loads(saida.getvalue())["result"]
    texto = r["content"][0]["text"]
    return r["isError"], (texto if r["isError"] else json.loads(texto))


class PineTests(unittest.TestCase):
    def setUp(self):
        self.pc = Pcsx2DeMentira()
        srv.S.fechar()
        srv.S.pine = pn.Pine(self.pc.porta)

    def tearDown(self):
        srv.S.fechar()

    def test_ler_desalinhado_e_escrever(self):
        self.pc.ram[0x10:0x18] = bytes(range(1, 9))
        p = srv.S.pine
        self.assertEqual(p.ler(0x00100010, 8), bytes(range(1, 9)))
        self.assertEqual(p.ler(0x00100013, 3), bytes([4, 5, 6]))
        p.escrever(0x00100020, b"\xAA\xBB")
        self.assertEqual(bytes(self.pc.ram[0x20:0x22]), b"\xAA\xBB")
        self.assertEqual(p.versao(), "PCSX2 de mentira")
        self.assertEqual(p.estado(), "pausado")

    def test_fora_da_ram_e_recusado(self):
        with self.assertRaises(pn.ErroPine):
            srv.S.pine.ler(0x02000000, 4)

    def test_ferramentas_pelo_mcp(self):
        self.pc.ram[0x100:0x104] = struct.pack("<f", 1.5)
        erro, r = chamar("ler_memoria", {"endereco": "0x00100100", "tamanho": 4})
        self.assertFalse(erro)
        self.assertEqual(r["de"], "pcsx2")
        self.assertEqual(r["f32"], [1.5])
        erro, r = chamar("escrever_memoria", {"endereco": "0x00100200", "hex": "2a000000"})
        self.assertFalse(erro)
        self.assertEqual(self.pc.ram[0x200], 42)
        erro, texto = chamar("ler_memoria", {"endereco": "0x00100000", "tamanho": 999999})
        self.assertTrue(erro)
        erro, texto = chamar("pausar")
        self.assertTrue(erro)
        self.assertIn("console_ligar", texto)

    def test_lista_de_ferramentas(self):
        saida = io.StringIO()
        with redirect_stdout(saida):
            srv.tratar({"jsonrpc": "2.0", "id": 2, "method": "tools/list"})
        nomes = {t["name"] for t in json.loads(saida.getvalue())["result"]["tools"]}
        self.assertTrue({"estado", "variavel", "ler_memoria", "console_ligar", "ponto_de_parada", "registradores"} <= nomes)


class NomesTests(unittest.TestCase):
    def test_elf_do_ps2_tem_os_nomes_e_o_do_ps1_segue_filtrado(self):
        elfs = sorted(ROOT.glob("projects_ps2/*/build/jogo_simbolos.elf"))
        if not elfs:
            self.skipTest("nenhum jogo de PS2 compilado (projects_ps2/*/build/jogo_simbolos.elf)")
        from ps1debug.elf import Elf
        e = Elf(elfs[0], 0)
        a = e.endereco_de("main")
        self.assertIsNotNone(a)
        self.assertLess(a, 0x02000000)
        self.assertEqual(e.nome_de(a + 8), "main+0x8")
        self.assertIsNone(Elf(elfs[0]).endereco_de("main"))  # o padrão do PS1 (80000000h) não muda


if __name__ == "__main__":
    unittest.main()
