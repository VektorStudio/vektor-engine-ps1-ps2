"""O TIM2 (item 51b): o leitor independente em Python lê os arquivos que o Ps2Tim2.cs gravou (dados_tim2, conferidos
pelo Ps2Tim2Tests) e chega aos mesmos pixels. Rodar: python -m unittest discover tools/verify/tests"""

import importlib.util
import struct
import sys
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
_spec = importlib.util.spec_from_file_location("tim2", ROOT / "tools" / "ps2_gs" / "tim2.py")
tim2 = importlib.util.module_from_spec(_spec)
sys.modules["tim2"] = tim2
_spec.loader.exec_module(tim2)

DADOS = Path(__file__).resolve().parent / "dados_tim2"


class Tim2Test(unittest.TestCase):
    def test_arquivos_do_studio(self):
        for bits in (4, 8, 16, 32):
            with self.subTest(bits=bits):
                ims = tim2.ler((DADOS / f"img{bits}.tm2").read_bytes())
                self.assertEqual(len(ims), 1)
                self.assertEqual((ims[0]["largura"], ims[0]["altura"], ims[0]["bits"]), (23, 20, bits))
                self.assertEqual(tim2.rgba(ims[0]), (DADOS / f"img{bits}.rgba").read_bytes())

    def test_quatro_bits_montado_a_mao(self):
        cab = b"TIM2" + bytes([4, 0, 1, 0]) + bytes(8)
        pal = b"".join(struct.pack("<H", i | 0x8000) for i in range(16))
        img = bytes([0x21, 0x03])
        pic = struct.pack("<IIIHHBBBBHH", 0x30 + 2 + 32, 32, 2, 0x30, 16, 0, 1, 0x81, 4, 3, 1) + bytes(24)
        im = tim2.ler(cab + pic + img + pal)[0]
        self.assertEqual([p[0] for p in im["pixels"]], [8, 16, 24])


if __name__ == "__main__":
    unittest.main()
