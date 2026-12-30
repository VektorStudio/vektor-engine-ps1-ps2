"""Auditoria de material (tools/verify/material_audit.py): num repositório git temporário com material plantado, cada
regra acha o que tem de achar, e um repositório limpo passa."""
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import material_audit  # noqa: E402

VENDOR_NAME = b"Sony Computer " + b"Entertainment"  # montado: este arquivo não pode carregar o texto inteiro à toa


def _exe(header_text: bytes) -> bytes:
    data = bytearray(b"PS-X EXE" + bytes(0x800 - 8) + b"\x00" * 64)
    data[0x4C:0x4C + len(header_text)] = header_text
    return bytes(data)


class MaterialAuditTests(unittest.TestCase):
    def _repo(self, files: dict[str, bytes]) -> Path:
        d = Path(tempfile.mkdtemp(prefix="material_"))
        subprocess.run(["git", "init", "-q"], cwd=d, check=True)
        for rel, data in files.items():
            p = d / rel
            p.parent.mkdir(parents=True, exist_ok=True)
            p.write_bytes(data)
        return d

    def test_clean_repo_passes(self):
        d = self._repo({"src/jogo.c": b"/* citacao: SCEE Dev Guide v2.9 */\nint x;\n", "docs/a.md": VENDOR_NAME})
        problems, _ = material_audit.audit(d)
        self.assertEqual(problems, [])

    def test_finds_bios_sized_blob_but_accepts_openbios(self):
        d = self._repo({"bios/x.bin": bytes(512 * 1024), "tools/openbios/openbios.bin": b"OpenBIOS" + bytes(512 * 1024 - 8)})
        problems, notes = material_audit.audit(d)
        self.assertEqual(len(problems), 1)
        self.assertIn("bios/x.bin", problems[0])
        self.assertTrue(any("OpenBIOS" in n for n in notes))

    def test_finds_vendor_text_in_exe_header_and_game_text(self):
        d = self._repo({
            "out/a.exe": _exe(b"Sony Computer " + b"Entertainment Inc. for Japan area"),
            "out/b.exe": _exe(b""),
            "src/credits.cs": b"string t = \"" + VENDOR_NAME + b"\";\n",
            "src/intro.cs": b"x = \"assets/movies/scee_logo.str\";\n",
            "_arquivado/velho.c": b"\"" + VENDOR_NAME + b"\"",
        })
        problems, notes = material_audit.audit(d)
        joined = "\n".join(problems)
        self.assertIn("out/a.exe: executável PS-X EXE", joined)
        self.assertNotIn("out/b.exe", joined)
        self.assertIn("src/credits.cs:1", joined)
        self.assertIn("src/intro.cs:1", joined)
        self.assertNotIn("_arquivado", joined)  # código velho: nota, não reprovação
        self.assertTrue(any("_arquivado/: 1 arquivo" in n for n in notes))

    def test_disc_system_area(self):
        self.assertTrue(material_audit.disc_vendor(bytes(4 * 2352) + b"Licensed by " + VENDOR_NAME))
        self.assertFalse(material_audit.disc_vendor(bytes(16 * 2352)))

    def test_ag6_asset_so_de_pesquisa_ou_sem_licenca_reprova(self):
        """AG6: um asset falso do Qwen Image (só pesquisa) e um sem licença reprovam; o MIT passa; o Farol fica fora."""
        sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "asset3d"))
        import comfy_cliente  # noqa: E402
        d = self._repo({"projects_ps2/Teste/assets/ia/a.png": b"a", "projects_ps2/Teste/assets/ia/b.png": b"b",
                        "projects_ps2/Teste/assets/ia/c.glb": b"c", "projects_ps2/FarolX/assets/ia/d.png": b"d"})
        jogo = d / "projects_ps2" / "Teste"
        comfy_cliente.registrar_no_manifesto(str(jogo), str(jogo / "assets/ia/a.png"), "Qwen Image 2.1",
                                             "Qwen Research (só pesquisa e avaliação)", "lamp", 7, [], "qwen_t2i")
        comfy_cliente.registrar_no_manifesto(str(jogo), str(jogo / "assets/ia/b.png"), "Pixal3D", "não conferida")
        comfy_cliente.registrar_no_manifesto(str(jogo), str(jogo / "assets/ia/c.glb"), "TRELLIS.2", "MIT", semente=43)
        farol = d / "projects_ps2" / "FarolX"
        comfy_cliente.registrar_no_manifesto(str(farol), str(farol / "assets/ia/d.png"), "x", "")
        problems, _ = material_audit.audit(d)
        joined = "\n".join(problems)
        self.assertIn("assets/ia/a.png tem a licença 'Qwen Research", joined)
        self.assertIn("assets/ia/b.png sem licença conferida", joined)
        self.assertNotIn("c.glb", joined)
        self.assertNotIn("FarolX", joined)
        m = (jogo / "ASSET_MANIFEST.json").read_text(encoding="utf-8")
        self.assertIn('"semente": 7', m)
        self.assertIn('"sha256": "ca978112', m)  # o sha256 de "a"

    def test_ag6_a_lista_de_licencas_e_a_mesma_no_core(self):
        cs = (Path(__file__).resolve().parents[3] / "src" / "Ps1Engine.Core" / "Producao" / "ManifestoDeAssets.cs").read_text(encoding="utf-8")
        for lic in material_audit.LICENCAS_SO_PESQUISA + material_audit.LICENCAS_A_CONFERIR:
            self.assertIn(f'"{lic}"', cs)


if __name__ == "__main__":
    unittest.main()
