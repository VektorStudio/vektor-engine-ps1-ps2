"""PRDS13 (28/11/2026): o gravador de sessões (tools/prds/sessoes.py): gravar, listar, reproduzir no ritmo, comparar e
exportar, com um registro escrito como o central_pc.py escreve."""
from __future__ import annotations

import json
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(RAIZ / "tools" / "prds"))
import sessoes as S  # noqa: E402

A = ["PC:CONEXAO a Central conectou", "PC:CAPS em comum 65 (telemetria, captura_gs, batida, packbits)",
     "PRDS:PING enviados=4 recebidos=4 min_ms=1.0 med_ms=2.0 max_ms=3.0 desvio_ms=0.5",
     "PRDS:CENTRAL q=60 fps=60.0 quadro_ms=1.0", "PRDS:HW ee_mips 98.1 medido", "PRDS:EVT q=5 tipo=lento sala=a ms=30.0"]
B = A[:2] + ["PRDS:PING enviados=4 recebidos=4 min_ms=1.0 med_ms=3.0 max_ms=3.0 desvio_ms=0.5",
             "PRDS:CENTRAL q=60 fps=54.0 quadro_ms=1.0", "PRDS:HW ee_mips 98.1 medido"]


class SessoesTest(unittest.TestCase):
    def setUp(self):
        self.t = tempfile.TemporaryDirectory()
        self.base = Path(self.t.name)
        self.pasta = self.base / "sessoes"
        jogos = self.base / "jogos"
        jogos.mkdir()
        (jogos / "MEUJOGO.ELF").write_bytes(b"\x7fELF" + bytes(60))
        ra, rb = self.base / "central_a.log", self.base / "central_b.log"
        ra.write_text("\n".join(A), encoding="utf-8")
        rb.write_text("\n".join(B), encoding="utf-8")
        S.tempos_de(ra).write_text("0 10 20 1000 1500 3000", encoding="ascii")
        (self.base / "monitor_ultimo.png").write_bytes(b"\x89PNG falso")
        self.sa = S.gravar(ra, self.pasta, jogos=jogos)
        self.sb = S.gravar(rb, self.pasta, jogos=jogos)

    def tearDown(self):
        self.t.cleanup()

    def test_gravar_e_listar(self):
        meta = json.loads((self.sa / "sessao.json").read_text(encoding="utf-8"))
        self.assertEqual(meta["jogos"]["MEUJOGO.ELF"]["bytes"], 64)
        self.assertEqual(meta["capacidades"], "telemetria, captura_gs, batida, packbits")
        self.assertTrue(meta["tem_tempos"])
        self.assertEqual(meta["alertas"], {"alta": 1})
        for f in ("registro.log", "tempos.txt", "analise.json", "monitor_ultimo.png"):
            self.assertTrue((self.sa / f).is_file(), f)
        self.assertEqual([s["nome"] for s in S.listar(self.pasta)], ["central_a", "central_b"])

    def test_reproduzir_no_ritmo(self):
        esperas: list[float] = []
        linhas = list(S.reproduzir(self.sa, velocidade=2.0, dormir=esperas.append))
        self.assertEqual(linhas, A)
        self.assertEqual([round(x, 3) for x in esperas], [0.005, 0.005, 0.49, 0.25, 0.75])
        self.assertEqual(list(S.reproduzir(self.sb, dormir=esperas.append)), B)  # sem o tempos.txt: de uma vez

    def test_comparar(self):
        c = {k: (va, vb, m) for k, va, vb, m in S.comparar(self.sa, self.sb)}
        self.assertEqual(c["central_fps_med"], (60.0, 54.0, "-10.0%"))
        self.assertEqual(c["ping_med_ms"], (2.0, 3.0, "+50.0%"))
        self.assertEqual(c["hw_ee_mips"][2], "+0.0%")
        self.assertEqual(c["jogo_lentos"], (1, 0, "-100.0%"))

    def test_exportar(self):
        rel = S.exportar(self.sa)
        t = rel.read_text(encoding="utf-8")
        self.assertIn("quadro_lento", t)
        self.assertIn("ee_mips", t)
        self.assertIn('<img src="monitor_ultimo.png"', t)
        z = S.exportar(self.sa, zip_=True)
        with zipfile.ZipFile(z) as f:
            self.assertIn("central_a/registro.log", f.namelist())


if __name__ == "__main__":
    unittest.main()
