"""H3: o teste de imagem do gate (tools/verify/imagens.py) sem o emulador: uma foto igual passa, uma com 1 ponto em 100
mudado passa, uma com a cor de um quarto da tela trocada reprova, a que não tem referência só avisa e o --atualizar-imagens
guarda as de agora."""

import sys
import tempfile
import unittest
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "tools" / "verify"))

import imagens  # noqa: E402


def foto(p: Path, cor=(40, 80, 120), mancha=None):
    img = Image.new("RGB", (80, 60), cor)
    if mancha:
        (x0, y0, x1, y1), c = mancha
        for y in range(y0, y1):
            for x in range(x0, x1):
                img.putpixel((x, y), c)
    img.save(p)


class ImagensTests(unittest.TestCase):
    def test_compara(self):
        with tempfile.TemporaryDirectory() as d:
            fotos, refs = Path(d) / "f", Path(d) / "r"
            fotos.mkdir()
            foto(fotos / "jogo_tela_menu.png")
            foto(fotos / "jogo_quadro_240.png", mancha=((0, 0, 8, 6), (250, 0, 0)))  # 48 de 4800 pontos: 1%
            foto(fotos / "jogo_tela_final.png", mancha=((0, 0, 40, 30), (0, 250, 0)))  # um quarto: 25%
            linhas, ruins = imagens.comparar(fotos, refs)
            self.assertEqual(ruins, [])
            self.assertTrue(any("sem referência" in l for l in linhas))
            # as de agora viram referência; depois o final muda de cor e o 240 fica igual
            imagens.comparar(fotos, refs, atualizar=True)
            self.assertTrue((refs / "jogo_tela_final.png").exists())
            foto(fotos / "jogo_tela_final.png")
            foto(fotos / "jogo_quadro_240.png", mancha=((0, 0, 8, 6), (250, 0, 0)))
            foto(fotos / "jogo_tela_menu.png", mancha=((70, 50, 80, 60), (255, 255, 255)))  # 100 pontos: 2,1%
            linhas, ruins = imagens.comparar(fotos, refs)
            self.assertEqual(sorted(ruins), ["jogo_tela_final.png", "jogo_tela_menu.png"])
            self.assertTrue(any("jogo_quadro_240.png igual" in l for l in linhas))

    def test_tamanho_diferente(self):
        with tempfile.TemporaryDirectory() as d:
            a, b = Path(d) / "a.png", Path(d) / "b.png"
            foto(a)
            Image.new("RGB", (40, 30)).save(b)
            self.assertEqual(imagens.diferenca(a, b), 1.0)


if __name__ == "__main__":
    unittest.main()
