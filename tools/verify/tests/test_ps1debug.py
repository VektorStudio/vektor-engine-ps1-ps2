"""Testes do depurador do PS1 (tools/ps1debug) que não precisam do emulador: o desmontador, os codificadores das rotinas,
os decodificadores dos registradores (contra os exemplos e as tabelas do psx-spx) e o PNG. O teste com o jogo rodando é o
gate "depurador". Rodar: python -m unittest discover tools/verify/tests"""

import json
import struct
import subprocess
import sys
import unittest
import zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "tools"))

from ps1debug import hardware as hw  # noqa: E402
from ps1debug import imagem, mips  # noqa: E402
from ps1debug.injetor import Injetor  # noqa: E402


class DesmontadorTests(unittest.TestCase):
    def test_instrucoes_conhecidas(self):
        # codificações do MIPS I (as mesmas que o gcc gera; conferidas no desmontar do jogo no gate)
        casos = {
            0x00000000: "nop",
            0x3C020010: "lui v0, 0x10",
            0x8C83AC58: "lw v1, -21416(a0)",
            0x2442FFFF: "addiu v0, v0, -1",
            0x03E00008: "jr ra",
            0x0062102A: "slt v0, v1, v0",
            0xAFBF0014: "sw ra, 20(sp)",
            0x42000010: "rfe",
            0x40026000: "mfc0 v0, SR",
            0x4A280030: "rtpt (0x0280030)",
            0x0000000C: "syscall 0x0",
        }
        for w, texto in casos.items():
            self.assertEqual(texto, mips.desmontar(w, 0x80010000), hex(w))

    def test_desvios_e_alvos(self):
        # beq v1, a1, -5 instruções a partir do delay slot (o laço do _default_vsync_halt no gate)
        self.assertEqual("beq v1, a1, 0x80043858", mips.desmontar(0x1065FFFB, 0x80043868))
        self.assertEqual("jal 0x80012340 <f>", mips.desmontar(0x0C0048D0, 0x80010000, lambda a: "f"))
        self.assertTrue(mips.desvia(0x1065FFFB))
        self.assertTrue(mips.desvia(0x03E00008))
        self.assertFalse(mips.desvia(0x2442FFFF))

    def test_codificadores_voltam_pelo_desmontador(self):
        self.assertEqual("lw t1, 6164(t0)", mips.desmontar(mips.lw("t1", 0x1814, "t0"), 0))
        self.assertEqual("lui t1, 0xC000", mips.desmontar(mips.lui("t1", 0xC000), 0))
        self.assertEqual("ori t1, t1, 0x340", mips.desmontar(mips.ori("t1", "t1", 832), 0))
        self.assertEqual("sw t1, 0(t2)", mips.desmontar(mips.sw("t1", 0, "t2"), 0))
        self.assertEqual("beq t1, zero, 0x00000000", mips.desmontar(mips.beq("t1", "zero", -4), 12))
        self.assertEqual("lhu t1, 4208(t0)", mips.desmontar(mips.lhu("t1", 0x1070, "t0"), 0))

    def test_rotina_da_vram_volta_aos_lacos(self):
        # os 3 laços da rotina de cópia da VRAM voltam para a instrução certa (a leitura do GPUSTAT e a do GPUREAD)
        capturada = {}

        class Falso:
            def executar(self, rotina, parada, n):
                capturada["r"], capturada["p"] = rotina, parada
                return b"\0" * n

        inj = Injetor.__new__(Injetor)
        inj.executar = Falso().executar
        inj._copia_vram(832, 0, 64, 60, 1920)
        r = capturada["r"]
        for desvio, alvo in ((5, 2), (19, 16), (28, 23)):
            off = struct.unpack("<h", struct.pack("<H", r[desvio] & 0xFFFF))[0]
            self.assertEqual(alvo, desvio + 1 + off, f"o desvio {desvio}")
        self.assertEqual(30, capturada["p"])
        self.assertIn("ori t1, t1, 0x340", mips.desmontar(r[10], 0))  # x = 832


class DecodificadoresTests(unittest.TestCase):
    def test_gpustat_do_jogo(self):
        # o GPUSTAT lido no gate: 1402000Dh = página x=832 (13*64), 320x240, NTSC, tela ligada, pronta para comando
        d = hw.gpustat(0x1402000D)
        self.assertEqual(("320x240", "NTSC 60 Hz", True), (d["resolucao"], d["video"], d["tela_ligada"]))
        self.assertEqual("x=832, y=0", d["pagina_de_textura"])
        self.assertTrue(d["pronta_para_comando (bit 26)"])
        self.assertFalse(hw.gpustat(0x1402000D | 1 << 23)["tela_ligada"])
        self.assertEqual("640x480", hw.gpustat((3 << 17) | (1 << 19) | (1 << 22))["resolucao"])
        self.assertEqual("368x240", hw.gpustat(1 << 16)["resolucao"])

    def test_cause_e_sr(self):
        self.assertEqual("4 AdEL", hw.cause(4 << 2)["ExcCode"])
        self.assertEqual("12 Ovf", hw.cause(0x0C << 2)["ExcCode"])
        self.assertTrue(hw.cause(1 << 31)["no_delay_slot (BD)"])
        sr = hw.sr(0x40000401)  # o SR do jogo no gate: GTE ligada, IEc, IM bit 2 (a interrupção do hardware)
        self.assertTrue(sr["interrupcoes_ligadas (IEc)"])
        self.assertTrue(sr["GTE ligada (CU2)"])
        self.assertEqual("0x04", sr["mascara_IM (bits 8-15)"])

    def test_dma(self):
        c = hw.chcr(0x01000401)  # psx-spx: o valor de um DMA2 de lista ligada da GPU
        self.assertEqual(("RAM -> dispositivo", "lista ligada", True), (c["sentido"], c["modo"], c["ocupado (bit 24)"]))
        d = hw.dicr((1 << 15) | (1 << 23) | (1 << 31))
        self.assertTrue(d["erro_de_barramento (bit 15)"] and d["mestre_ligado (bit 23)"] and d["flag_mestre (bit 31)"])
        p = hw.dpcr(0x07654321)  # psx-spx: o valor no reset (todos desligados, prioridades 1..7)
        self.assertEqual("MDECin: desligado, prioridade 1", p["canais"][0])
        self.assertEqual("OTC: desligado, prioridade 7", p["canais"][6])

    def test_interrupcoes_e_spu_e_cd(self):
        i = hw.interrupcoes(0x0001, 0x000F)
        self.assertIn("IRQ0 VBLANK: pendente, ligada", i["por_irq"])
        self.assertIn("IRQ3 DMA: quieta, ligada", i["por_irq"])
        s = hw.spucnt(0xC031)  # o SPUCNT do jogo: ligada, sem mudo, DMA escrita, entrada do CD
        self.assertTrue(s["ligada (bit 15)"] and s["sem_mudo (bit 14)"] and s["entrada_do_CD (bit 0)"])
        self.assertEqual("manual", hw.spucnt(0x8010)["transferencia"])
        self.assertEqual("100% (0x3FFF)", hw.volume(0x3FFF))
        cd = hw.hsts(0x19)  # o HSTS do jogo: banco 1, fila de parâmetros vazia, pode escrever
        self.assertEqual(1, cd["banco"])
        self.assertTrue(cd["fila_de_parametros_vazia (bit 3)"] and cd["pode_escrever_parametro (bit 4)"])
        self.assertFalse(cd["ocupado (bit 7)"])

    def test_portas_que_se_consomem_sao_recusadas(self):
        inj = Injetor.__new__(Injetor)
        with self.assertRaises(ValueError):
            inj.ler_portas([(0x1F801810, 4)])
        with self.assertRaises(ValueError):
            inj.ler_portas([(0x1F801801, 1)])


class PngTests(unittest.TestCase):
    def test_png_valido_e_cores(self):
        # 1-5-5-5: vermelho puro (1Fh) vira 255,0,0; o azul fica nos bits 10..14
        self.assertEqual((255, 0, 0), imagem.rgb(0x001F))
        self.assertEqual((0, 0, 255), imagem.rgb(0x7C00))
        d = imagem.png([0x001F, 0x7C00, 0x0000, 0x8000 | 0x03E0], 2, 2, escala=2)
        self.assertEqual(b"\x89PNG\r\n\x1a\n", d[:8])
        w, h = struct.unpack(">II", d[16:24])
        self.assertEqual((4, 4), (w, h))
        idat = d[d.index(b"IDAT") + 4:d.index(b"IEND") - 8]
        linhas = zlib.decompress(idat)
        self.assertEqual(4 * (1 + 4 * 3), len(linhas))
        self.assertEqual(bytes([255, 0, 0, 255, 0, 0, 0, 0, 255]), linhas[1:10])
        self.assertEqual({"pixels": 4, "cores_distintas": 4, "pretos": 1, "com_bit_de_mascara": 1},
                         imagem.resumo([0x001F, 0x7C00, 0x0000, 0x8000 | 0x03E0]))


class ProtocoloTests(unittest.TestCase):
    def test_servidor_responde_sem_sessao(self):
        # o servidor MCP de verdade, sem o emulador: o initialize, a lista (25 ferramentas ou mais) e um erro limpo
        p = subprocess.Popen([sys.executable, str(ROOT / "tools" / "ps1debug" / "servidor_mcp.py")], stdin=subprocess.PIPE,
                             stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, encoding="utf-8")
        try:
            def chamar(i, metodo, params=None):
                p.stdin.write(json.dumps({"jsonrpc": "2.0", "id": i, "method": metodo, "params": params or {}}) + "\n")
                p.stdin.flush()
                return json.loads(p.stdout.readline())
            self.assertEqual("ps1-depurador", chamar(1, "initialize", {"protocolVersion": "2024-11-05"})["result"]["serverInfo"]["name"])
            nomes = [t["name"] for t in chamar(2, "tools/list")["result"]["tools"]]
            self.assertGreaterEqual(len(nomes), 25)
            for n in ("cpu_registradores", "cop0", "vram_ler", "gpu_status", "dma", "interrupcoes", "spu_estado", "diagnosticar"):
                self.assertIn(n, nomes)
            r = chamar(3, "tools/call", {"name": "cpu_registradores", "arguments": {}})["result"]
            self.assertTrue(r["isError"])
            self.assertIn("nenhuma sessão", r["content"][0]["text"])
            self.assertIn("error", chamar(4, "metodo/inexistente"))
        finally:
            p.stdin.close()
            p.wait(20)
            p.stdout.close()
            p.stderr.close()


if __name__ == "__main__":
    unittest.main()
