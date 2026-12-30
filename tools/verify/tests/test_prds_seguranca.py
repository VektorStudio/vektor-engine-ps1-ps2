"""PRDS14 (28/11/2026): a auditoria de segurança do PRDS que dá para provar no código (a Unidade 0 do prompt: o padrão é
só leitura; a ROM, a NVM e as regiões críticas protegidas):
  - nenhum código do PRDS no console grava a NVM, os IDs do console ou a ROM;
  - o único comando S cru do Mechacon é a consulta da temperatura (0x03 com o 0xEF, só leitura);
  - a Central não tem comando de escrita na memória; a leitura é limitada (4 KB, a RAM do EE depois do núcleo e o
    scratchpad);
  - o lado do PC tira os endereços (IP e MAC) de tudo o que grava."""
from __future__ import annotations

import importlib.util
import re
import tempfile
import unittest
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[3]
PRDS = RAIZ / "engines" / "ps2" / "prds"
FONTES = sorted(p for p in PRDS.rglob("*") if p.suffix in (".c", ".h", ".S", ".patch"))


def _texto(p: Path) -> str:
    return p.read_text(encoding="utf-8", errors="replace")


class SegurancaTest(unittest.TestCase):
    def test_nada_grava_a_nvm_os_ids_ou_a_rom(self):
        proibidos = re.compile(r"WriteNVM|sceCdWriteConsoleID|sceCdWriteILinkID|WriteModelID|sceCdWriteNvm|rom0:.*O_WRONLY|O_WRONLY.*rom0:")
        achados = [f"{p.relative_to(RAIZ)}:{i}" for p in FONTES for i, l in enumerate(_texto(p).splitlines(), 1) if proibidos.search(l)]
        self.assertEqual(achados, [])

    def test_o_comando_s_do_mechacon_e_so_a_consulta(self):
        chamadas = [(p, l) for p in FONTES for l in _texto(p).splitlines() if "sceCdApplySCmd(" in l]
        self.assertTrue(chamadas)
        for p, l in chamadas:
            self.assertRegex(l, r"sceCdApplySCmd\(0x03, consulta,", f"{p.name}: {l.strip()}")
        med = _texto(PRDS / "central" / "src" / "central_medidas.c")
        self.assertIn("static const u8 consulta[1] = { 0xEF };", med)

    def test_a_memoria_so_se_le(self):
        rede = _texto(PRDS / "central" / "src" / "central_rede.c")
        self.assertIn("#define LER_MAX 4096u", rede)
        self.assertIn("a >= 0x00100000u && a + n <= 0x02000000u", rede)
        self.assertIn("a >= 0x70000000u && a + n <= 0x70004000u", rede)
        # o que a Central aceita do PC: as respostas aos pedidos dela (o PONG, a lista ARQ, o arquivo DADOS/BLOCO, que vai
        # só para o buffer alto do jogo, com o CRC conferido) e, sozinhos, o VISTO, a BATIDA e o LER. Nada escreve num
        # endereço que o PC escolha
        pedidos = set(re.findall(r'sscanf\(l, "([A-Z]+) ', rede))
        self.assertEqual(pedidos, {"VISTO", "LER", "BATIDA", "PONG", "ARQ", "DADOS", "BLOCO"})

    def test_o_pc_tira_os_enderecos(self):
        spec = importlib.util.spec_from_file_location("cpc_seg", RAIZ / "tools" / "prds" / "central_pc.py")
        m = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(m)
        with tempfile.TemporaryDirectory() as t:
            reg = m.Registro(Path(t) / "r.log", mostrar=False)
            reg("PC:TESTE o PC em 192.168.0.10 e o MAC 00:11:22:33:44:55")
            self.assertEqual((Path(t) / "r.log").read_text(encoding="utf-8").strip(), "PC:TESTE o PC em <ip> e o MAC <mac>")


if __name__ == "__main__":
    unittest.main()
