"""P5 (30/10): a origem e a licença de cada arquivo do disco (tools/origem_assets.py)."""
import json
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
import origem_assets as o  # noqa: E402


def projeto(d: Path, regras: list[dict] | None) -> Path:
    for rel in ("assets/textures/tex_a.tim", "assets/textures/tex_b.tim", "assets/audio/m_tiro.vag", "music/01_TEMA.wav",
                "assets/sprites/chama/00.png", "assets/source/rascunho.png"):
        p = d / rel
        p.parent.mkdir(parents=True, exist_ok=True)
        p.write_bytes(b"x")
    if regras is not None:
        (d / "origem.json").write_text(json.dumps({"regras": regras}), encoding="utf-8")
    return d


class OrigemAssetsTest(unittest.TestCase):
    def test_o_que_vai_no_disco(self):
        with tempfile.TemporaryDirectory() as t:
            d = projeto(Path(t), None)
            a = o.arquivos_do_disco(d)
            self.assertIn("assets/sprites/chama/00.png", a)
            self.assertIn("music/01_TEMA.wav", a)
            self.assertNotIn("assets/source/rascunho.png", a)  # a fonte não vai para o disco

    def test_sem_origem_e_creditos(self):
        regras = [
            {"arquivos": ["assets/textures/tex_a.tim"], "origem": "pacote", "autor": "Fulano", "obra": "Pacote X",
             "url": "https://x", "licenca": "CC BY 4.0"},
            {"arquivos": ["assets/audio/*.vag", "music/*.wav"], "origem": "ia", "modelo": "Modelo Y", "licenca": "A CONFERIR"},
            {"arquivos": ["assets/sprites/**/*"], "origem": "codigo", "como": "gerar_sprites.py"},
        ]
        with tempfile.TemporaryDirectory() as t:
            d = projeto(Path(t), regras)
            dono, sem = o.conferir(d, o.carregar(d))
            self.assertEqual(sem, ["assets/textures/tex_b.tim"])  # nenhuma regra casa
            self.assertEqual(dono["assets/sprites/chama/00.png"]["origem"], "codigo")  # o ** casa a pasta
            c = o.creditos("Jogo", dono)
            self.assertIn("Fulano — Pacote X (https://x). Licença: CC BY 4.0", c)
            self.assertIn("Modelo Y (licença: A CONFERIR)", c)
            self.assertIn("[2 arquivo(s)]", c)
            self.assertIn("A CONFERIR ANTES DE PUBLICAR", c)

    def test_a_regra_errada(self):
        with tempfile.TemporaryDirectory() as t:
            d = projeto(Path(t), [{"arquivos": ["x"], "origem": "pacote", "licenca": "CC0"}])
            with self.assertRaisesRegex(ValueError, "autor"):
                o.carregar(d)
        with tempfile.TemporaryDirectory() as t:
            d = projeto(Path(t), [{"arquivos": ["x"], "origem": "achado na internet"}])
            with self.assertRaisesRegex(ValueError, "origem"):
                o.carregar(d)
        with tempfile.TemporaryDirectory() as t:
            with self.assertRaisesRegex(ValueError, "origem.json"):
                o.carregar(projeto(Path(t), None))


if __name__ == "__main__":
    unittest.main()
