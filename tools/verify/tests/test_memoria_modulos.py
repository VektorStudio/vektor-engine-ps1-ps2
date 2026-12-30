"""HE13 (22/11): o orçamento da RAM por módulo (tools/verify/memoria_modulos.py): o módulo de cada objeto e a leitura do
registro do jogo."""
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[3]))

from tools.verify import memoria_modulos as mm  # noqa: E402

REGISTRO = """PS2ENGINE:MAPATEST OK ELF 0x0100000-0x0629598; heap ate 0x15F8000 (16186 KB, EndOfHeap); arena do nivel 0x15F8000-0x1FDE400 (10137 de 10144 KB); pilha
PS2ENGINE:MEMETAPA pacote heap 2100 KB
PS2ENGINE:MEMETAPA quadro heap 6200 KB
PS2ENGINE:SALA vagao (o script carregou; 0 modelo(s) e 159 objeto(s), 0 KB de RAM e 0 KB de VRAM da sala, 1 porta(s); heap livre 114 KB)
PS2ENGINE:PACOTESALA OK sala vagao: 159 objeto(s) lido(s) do disco (0 falha(s)), RAM 3130 de 4096 KB (pico 3130), 33 textura(s)
"""


class TestMemoriaModulos(unittest.TestCase):
    def test_o_modulo_pelo_prefixo_mais_comprido(self):
        self.assertEqual(mm.modulo_de("mundo"), "mundo e desenho")
        self.assertEqual(mm.modulo_de("som_video"), "vídeo")  # não é o som
        self.assertEqual(mm.modulo_de("som3d"), "som e música")
        self.assertEqual(mm.modulo_de("modelos_ia"), "tabelas do projeto (_ia)")
        self.assertEqual(mm.modulo_de("xyz"), "outros")

    def test_o_registro(self):
        r = mm.do_registro(REGISTRO)
        self.assertEqual(r["heap_kb"], 16186)
        self.assertEqual(r["arena_kb"], (10137, 10144))
        self.assertEqual(r["etapas"], [("pacote", 2100), ("quadro", 6200)])
        self.assertEqual(r["salas"], [("vagao", 114)])
        self.assertEqual(r["regiao"], [("vagao", 3130, 4096, 3130)])
        md = mm.tabela_md({"mundo e desenho": {"codigo": 2048, "dados": 0, "bss": 1024, "arena": 0, "objetos": 1}}, r)
        self.assertIn("+4.100 KB", md)  # a diferença entre as etapas
        self.assertIn("114 KB livres dentro do heap", md)

    def test_a_ram_livre_de_verdade(self):
        # o heap tem 16.000 KB; a sala A foi pedida com 5.000 usados e a montagem dela levou a 9.000 (o marco da B);
        # o mallinfo da A diz 100 KB livres: o livre de verdade é 16.000 - 9.000 + 100
        reg = {"heap_kb": 16000, "etapas": [("lua", 4000), ("sala_a", 5000), ("sala_b", 9000)],
               "salas": [("a", 100), ("b", 1200)], "regiao": [], "arena_kb": None}
        self.assertEqual(mm.livre_de_verdade(reg), [("a", 100, 7100), ("b", 1200, 8200)])


if __name__ == "__main__":
    unittest.main()
