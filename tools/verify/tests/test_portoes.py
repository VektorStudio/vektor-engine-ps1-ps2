"""AG8: os portões por etapa do asset (tools/asset3d/portoes.py), com imagens e malhas plantadas e o Tom e o Sineiro."""
import json
import os
import struct
import sys
import tempfile
import unittest
from pathlib import Path

from PIL import Image, ImageDraw

RAIZ = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(RAIZ / "tools" / "asset3d"))
import portoes  # noqa: E402


def boneco(braco_colado=False, fundo=(255, 255, 255)):
    """Uma silhueta: o tronco, a cabeça, os braços (abertos ou colados) e as pernas afastadas."""
    im = Image.new("RGB", (200, 300), fundo)
    d = ImageDraw.Draw(im)
    d.ellipse((85, 10, 115, 45), fill=(80, 60, 40))
    d.rectangle((75, 45, 125, 170), fill=(80, 60, 40))
    if braco_colado:
        d.rectangle((60, 45, 75, 160), fill=(80, 60, 40))
        d.rectangle((125, 45, 140, 160), fill=(80, 60, 40))
    else:
        d.line((75, 50, 30, 150), fill=(80, 60, 40), width=12)
        d.line((125, 50, 170, 150), fill=(80, 60, 40), width=12)
    d.rectangle((78, 170, 96, 290), fill=(30, 30, 60))
    d.rectangle((104, 170, 122, 290), fill=(30, 30, 60))
    return im


def glb_triangulo(caminho):
    """Um .glb de um triângulo, sem UV, textura nem esqueleto."""
    pos = struct.pack("<9f", 0, 0, 0, 1, 0, 0, 0, 1, 0)
    js = {"asset": {"version": "2.0"}, "buffers": [{"byteLength": len(pos)}],
          "bufferViews": [{"buffer": 0, "byteOffset": 0, "byteLength": len(pos)}],
          "accessors": [{"bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3"}],
          "meshes": [{"primitives": [{"attributes": {"POSITION": 0}}]}]}
    j = json.dumps(js).encode()
    j += b" " * (-len(j) % 4)
    corpo = struct.pack("<II", len(j), 0x4E4F534A) + j + struct.pack("<II", len(pos), 0x004E4942) + pos
    Path(caminho).write_bytes(b"glTF" + struct.pack("<II", 2, 12 + len(corpo)) + corpo)


class PortoesTests(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.mkdtemp()

    def estado(self, r, nome):
        return next(p["estado"] for p in r if p["portao"].startswith(nome))

    def test_imagem_plantada(self):
        boneco().save(os.path.join(self.dir, "ok.png"))
        boneco(braco_colado=True).save(os.path.join(self.dir, "colado.png"))
        boneco(fundo=(120, 120, 120)).save(os.path.join(self.dir, "cinza.png"))
        r = portoes.portoes_imagem(os.path.join(self.dir, "ok.png"), True)
        self.assertEqual([p["estado"] for p in r], [portoes.PASSA] * 3)
        self.assertEqual(self.estado(portoes.portoes_imagem(os.path.join(self.dir, "colado.png"), True), "imagem: pose"), portoes.REVISAO)
        self.assertEqual(self.estado(portoes.portoes_imagem(os.path.join(self.dir, "cinza.png"), True), "imagem: fundo"), portoes.REPROVA)

    def test_duas_figuras_vao_para_a_revisao(self):
        im = boneco()
        ImageDraw.Draw(im).rectangle((5, 250, 30, 290), fill=(0, 0, 0))
        im.save(os.path.join(self.dir, "duas.png"))
        self.assertEqual(self.estado(portoes.portoes_imagem(os.path.join(self.dir, "duas.png"), False), "imagem: uma figura"), portoes.REVISAO)

    def test_personagem_sem_rig_reprova_e_objeto_passa(self):
        g = os.path.join(self.dir, "t.glb")
        glb_triangulo(g)
        self.assertEqual(self.estado(portoes.portoes_glb(g, "ps2", True), "rig"), portoes.REPROVA)
        r = portoes.portoes_glb(g, "ps2", False)
        self.assertEqual(self.estado(r, "rig"), portoes.PASSA)
        self.assertEqual(self.estado(r, "uv"), portoes.REVISAO)
        self.assertIn("1 triângulos, 1 peça", next(p["medida"] for p in r if p["portao"].startswith("malha")))

    def test_o_tom_e_o_sineiro_passam(self):
        pm = RAIZ / "projects_ps2" / "PontoMorto"
        bib = RAIZ / "biblioteca_conceitos" / "pontomorto"
        for img, glb in ((bib / "origem_tom_eua.png", pm / "assets" / "personagem" / "personagem.glb"),
                         (bib / "origem_sineiro_eua.png", pm / "assets" / "atores" / "sineiro.glb")):
            if not glb.exists() or not img.exists():
                self.skipTest(f"sem {glb.name} ou {img.name}")
            r = portoes.portoes_imagem(str(img), True) + portoes.portoes_glb(str(glb), "ps2", True)
            self.assertEqual({p["estado"] for p in r}, {portoes.PASSA}, [p for p in r if p["estado"] != portoes.PASSA])


if __name__ == "__main__":
    unittest.main()
