"""O comando do asset 3D (tools/asset3d/compilar.py, o AS1): a leitura do GLB, as regras do relatório, a redução de cores
da textura de dentro sem estragar o resto do binário e, desde o AS3 (16/11), a saída do PS1: a TIM de 4 e 8 bits, o
personagem de 11 peças lido de volta e as aberturas como aviso."""
import io
import json
import struct
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(RAIZ / "tools" / "asset3d"))
import compilar  # noqa: E402


def glb_de_teste(caminho: Path, cores_png: int) -> bytes:
    """Um GLB pequeno: 1 triângulo (posições e índices), um skin de 2 ossos, 1 animação e um PNG de 8x8 dentro, com
    `cores_png` cores diferentes. Devolve os bytes das posições (para conferir que não mudam)."""
    from PIL import Image
    im = Image.new("RGB", (8, 8))
    for i in range(64):
        k = i % cores_png
        im.putpixel((i % 8, i // 8), (k * 3 % 256, k * 7 % 256, k * 11 % 256))
    buf = io.BytesIO()
    im.save(buf, "PNG")
    png = buf.getvalue()
    pos = struct.pack("<9f", 0, 0, 0, 1, 0, 0, 0, 1, 0)
    idx = struct.pack("<3H", 0, 1, 2) + b"\0\0"
    binario = bytearray()
    vistas = []
    for pedaco in (png, pos, idx):
        binario += b"\0" * (-len(binario) % 4)
        vistas.append({"buffer": 0, "byteOffset": len(binario), "byteLength": len(pedaco)})
        binario += pedaco
    vistas[2]["byteLength"] = 6
    js = {"asset": {"version": "2.0"}, "buffers": [{"byteLength": len(binario)}], "bufferViews": vistas,
          "accessors": [{"bufferView": 1, "componentType": 5126, "count": 3, "type": "VEC3"},
                        {"bufferView": 2, "componentType": 5123, "count": 3, "type": "SCALAR"}],
          "meshes": [{"primitives": [{"attributes": {"POSITION": 0}, "indices": 1}]}],
          "nodes": [{"name": "a"}, {"name": "b"}], "skins": [{"joints": [0, 1]}], "animations": [{"name": "parado"}],
          "images": [{"name": "tex", "bufferView": 0, "mimeType": "image/png"}]}
    compilar.gravar_glb(caminho, js, bytes(binario))
    return pos


class TestCompilar(unittest.TestCase):
    def test_mede_e_confere(self):
        with tempfile.TemporaryDirectory() as d:
            g = Path(d) / "a.glb"
            glb_de_teste(g, 5)
            m = compilar.medir(g)
            self.assertEqual(m["triangulos"], 1)
            self.assertEqual(m["ossos"], 2)
            self.assertEqual(m["clipes"], ["parado"])
            self.assertEqual(m["texturas"][0]["lado"], [8, 8])
            self.assertEqual(m["texturas"][0]["cores"], 5)
            perfil = {"limites": {"triangulos_max": 10, "ossos_max": 1, "textura_lado_max": 256, "textura_cores_max": 4,
                                  "clipes": ["parado", "andar"]}}
            estados = {r["regra"]: r["estado"] for r in compilar.conferir(m, perfil)}
            self.assertEqual(estados["triângulos"], "APROVADO")
            self.assertEqual(estados["ossos (o skin pela VU1)"], "REPROVADO")
            self.assertEqual(estados["clipes"], "REPROVADO")  # falta o "andar"
            self.assertEqual(estados["textura: cores"], "REPROVADO")

    def test_reduz_as_cores_sem_estragar_o_resto(self):
        with tempfile.TemporaryDirectory() as d:
            g = Path(d) / "a.glb"
            pos = glb_de_teste(g, 40)
            feitas = compilar.reduzir_cores(g, 8)
            self.assertEqual(len(feitas), 1)
            m = compilar.medir(g)
            self.assertLessEqual(m["texturas"][0]["cores"], 8)
            self.assertEqual(m["triangulos"], 1)
            js, binario = compilar.ler_glb(g)
            bv = js["bufferViews"][js["accessors"][0]["bufferView"]]
            self.assertEqual(binario[bv["byteOffset"]:bv["byteOffset"] + bv["byteLength"]], pos)
            # o bloco BIN do GLB vai completado com zeros até múltiplo de 4: o buffer declarado cabe nele com até 3 de folga
            self.assertLessEqual(js["buffers"][0]["byteLength"], len(binario))
            self.assertLess(len(binario) - js["buffers"][0]["byteLength"], 4)
            # já cabendo, não mexe
            self.assertEqual(compilar.reduzir_cores(g, 8), [])

    def test_tim_de_4_e_8_bits_lida_de_volta(self):
        """(AS3) A TIM do corpo que o glb_para_ps1.py grava (64 ou 128, 4 ou 8 bits) e o leitor do relatório."""
        sys.path.insert(0, str(RAIZ / "tools"))
        import glb_para_ps1
        from PIL import Image
        im = Image.new("RGB", (64, 64))
        for i in range(64 * 64):
            k = (i * 7) % 40
            im.putpixel((i % 64, i // 64), (k * 6, 255 - k * 5, (k * 13) % 256))
        with tempfile.TemporaryDirectory() as d:
            for bits, lado in ((4, 64), (8, 128), (4, 128)):
                t = Path(d) / f"t{bits}_{lado}.tim"
                glb_para_ps1.tim8(im.resize((lado, lado)), t, bits)
                info = compilar.ler_tim(t)
                self.assertEqual(info["lado"], [lado, lado])
                self.assertEqual(info["bits"], bits)
                self.assertLessEqual(info["cores_usadas"], 1 << bits)
                # o tamanho exato: cabeçalho 8 + bloco da paleta (12 + 2 por cor) + bloco da imagem (12 + os pixels)
                self.assertEqual(info["bytes"], 8 + 12 + 2 * (1 << bits) + 12 + lado * lado * bits // 8)
            # o pixel da esquerda vai no nibble de baixo (a ordem da GPU no modo de 4 bits)
            duas = Image.new("RGB", (4, 1))
            for x, c in enumerate([(255, 0, 0), (0, 0, 255), (255, 0, 0), (0, 0, 255)]):
                duas.putpixel((x, 0), c)
            t = Path(d) / "ordem.tim"
            glb_para_ps1.tim8(duas, t, 4)
            dados = t.read_bytes()
            px = dados[8 + 12 + 32 + 12:]
            pal = struct.unpack_from("<16H", dados, 8 + 12)
            esq, dir_ = px[0] & 0x0F, px[0] >> 4
            self.assertEqual(pal[esq] & 0x1F, 31)          # o vermelho (5 bits de baixo)
            self.assertEqual((pal[dir_] >> 10) & 0x1F, 31)  # o azul
            with self.assertRaises(ValueError):
                glb_para_ps1.tim8(im, Path(d) / "x.tim", 16)

    def test_personagem_do_ps1_medido_e_conferido(self):
        """(AS3) O relatório do PS1 lê o .ps1char.json e a TIM: as 11 peças, os triângulos, os clipes e a textura; uma
        peça a menos, triângulos demais ou a textura de outro tamanho reprovam; a abertura grande é só AVISO."""
        sys.path.insert(0, str(RAIZ / "tools"))
        import glb_para_ps1
        from PIL import Image
        nomes = ["Jogador"] + compilar.PECAS_PS1
        def doc(pecas, tris_por_peca):
            meshes, objs = [], []
            for i, n in enumerate(pecas):
                meshes.append({"name": n, "positions": [], "triangles": [0, 0, 0, 0x808080] * (0 if n == "Jogador" else tris_por_peca)})
                o = {"name": n, "mesh": i, "clips": []}
                if n == "Jogador":
                    o["clips"] = [{"name": c, "tracks": {}} for c in ("parado", "andar", "correr")]
                objs.append(o)
            return {"version": 1, "meshes": meshes, "objects": objs}
        lim = {"triangulos_max": 1500, "clipes": ["parado", "andar", "correr"], "textura_lado": 128, "textura_bits": 8}
        with tempfile.TemporaryDirectory() as d:
            tim = Path(d) / "tex.tim"
            glb_para_ps1.tim8(Image.new("RGB", (128, 128), (90, 60, 30)), tim, 8)
            char = Path(d) / "p.ps1char.json"
            char.write_text(json.dumps(doc(nomes, 80)), encoding="utf-8")
            m = compilar.medir_ps1(char, tim)
            self.assertEqual(m["triangulos"], 880)
            self.assertEqual(len(m["pecas"]), 11)
            self.assertTrue(all(r["estado"] == "APROVADO" for r in compilar.conferir_ps1(m, lim)))
            # uma peça a menos
            char.write_text(json.dumps(doc([n for n in nomes if n != "CanelaD"], 80)), encoding="utf-8")
            r = {x["regra"]: x["estado"] for x in compilar.conferir_ps1(compilar.medir_ps1(char, tim), lim)}
            self.assertEqual(r["as 11 peças rígidas"], "REPROVADO")
            # triângulos demais (o máximo do CharacterBuilder)
            char.write_text(json.dumps(doc(nomes, 150)), encoding="utf-8")
            r = {x["regra"]: x["estado"] for x in compilar.conferir_ps1(compilar.medir_ps1(char, tim), lim)}
            self.assertEqual(r["triângulos (o personagem do PS1)"], "REPROVADO")
            # a textura de 64 em 4 bits contra o perfil de 128 em 8
            glb_para_ps1.tim8(Image.new("RGB", (64, 64), (90, 60, 30)), tim, 4)
            char.write_text(json.dumps(doc(nomes, 80)), encoding="utf-8")
            r = {x["regra"]: x["estado"] for x in compilar.conferir_ps1(compilar.medir_ps1(char, tim), lim)}
            self.assertEqual((r["textura: lado"], r["textura: bits"]), ("REPROVADO", "REPROVADO"))
            # a TIM que não saiu
            m = compilar.medir_ps1(char, Path(d) / "falta.tim")
            self.assertIn("REPROVADO", [x["estado"] for x in compilar.conferir_ps1(m, lim)])
        # a abertura: a pior de cada pose; acima da nota do rig_iterar é AVISO, e o AVISO não reprova o relatório
        av = compilar.avisos_aberturas({"andar3:CoxaE-Quadril": 1.2, "andar7:CoxaD-Quadril": 2.0, "mirar29:BraçoE-Tronco": 61.7})
        self.assertEqual([(x["regra"], x["estado"]) for x in av],
                         [("abertura nas juntas: andar", "APROVADO"), ("abertura nas juntas: mirar", "AVISO")])
        with tempfile.TemporaryDirectory() as d:
            m = {"arquivo": "x", "triangulos": 1}
            self.assertTrue(compilar.escrever_relatorio(Path(d), "x", "ps1", "-", m, av, {}))
            self.assertEqual(json.loads((Path(d) / "x.relatorio.json").read_text(encoding="utf-8"))["estado"],
                             "APROVADO COM AVISOS")

    def test_perfil_sem_ps1_recusa(self):
        with tempfile.TemporaryDirectory() as d:
            self.assertFalse(compilar.compilar_ps1(Path("x.glb"), "sem", {"limites": {}}, Path(d), "x", "ps1"))

    def test_os_perfis_sao_validos(self):
        perfis = json.loads((RAIZ / "tools" / "asset3d" / "perfis_asset.json").read_text(encoding="utf-8"))
        for nome, p in perfis.items():
            self.assertTrue((RAIZ / p["script"]).exists(), nome)
            self.assertLessEqual(p["limites"]["ossos_max"], 30, nome)
            if "ps1" in p:  # (AS3) o esqueleto base existe; a textura é a do PS1 (64 ou 128, 4 ou 8 bits, nome de 4 letras)
                p1 = p["ps1"]
                self.assertTrue((RAIZ / p1["base"]).exists(), nome)
                self.assertIn(p1.get("lado", 128), (64, 128), nome)
                self.assertIn(p1.get("bits", 8), (4, 8), nome)
                self.assertEqual(len(p1["textura"]), 4, nome)
                self.assertLessEqual(p1["limites"]["triangulos_max"], 1500, nome)


if __name__ == "__main__":
    unittest.main()
