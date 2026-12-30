"""PRDS11 (28/11/2026): a declaração dos adaptadores (tools/prds/adaptadores.json): cada um com a classe, as
capacidades do protocolo v1 e, quando não dá, o motivo; nada SUPPORTED no console sem a evidência."""
from __future__ import annotations

import json
import sys
import unittest
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(RAIZ / "tools" / "prds"))
import protocolo as P  # noqa: E402

CLASSES = {"SUPPORTED", "PARTIAL", "EXPERIMENTAL", "UNSUPPORTED", "NOT TESTED"}


class AdaptadoresTest(unittest.TestCase):
    def setUp(self):
        self.d = json.loads((RAIZ / "tools" / "prds" / "adaptadores.json").read_text(encoding="utf-8"))

    def test_cada_um_declara_tudo(self):
        ids = [a["id"] for a in self.d["adaptadores"]]
        self.assertEqual(len(ids), len(set(ids)))
        for a in self.d["adaptadores"]:
            for k in ("nome", "capacidades", "dependencias", "limitacoes", "pcsx2", "console"):
                self.assertIn(k, a, a["id"])
            self.assertIn(a["pcsx2"], CLASSES, a["id"])
            self.assertIn(a["console"], CLASSES, a["id"])
            self.assertTrue(set(a["capacidades"]) <= set(P.CAPS), a["id"])
            if "UNSUPPORTED" in (a["pcsx2"], a["console"]):
                self.assertTrue(a.get("motivo"), f"{a['id']}: UNSUPPORTED sem o motivo")
            else:
                self.assertTrue(a.get("evidencia"), f"{a['id']}: sem a evidência")

    def test_a_verdade_tecnica(self):
        por = {a["id"]: a for a in self.d["adaptadores"]}
        # fora de um ELF nosso não há código nosso: a BIOS fica UNSUPPORTED
        for i in ("browser_da_bios", "configuracao_do_sistema", "jogo_comercial"):
            self.assertEqual((por[i]["pcsx2"], por[i]["console"]), ("UNSUPPORTED", "UNSUPPORTED"))
        # nada SUPPORTED no console antes de rodar nele (o PCSX2 não é o console)
        self.assertFalse([a["id"] for a in self.d["adaptadores"] if a["console"] == "SUPPORTED"])


if __name__ == "__main__":
    unittest.main()
