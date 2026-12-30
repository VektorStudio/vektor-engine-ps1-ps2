"""GID2 (28/11/2026): o game_id() do central_prds.py sorteia de novo quando o ID cai num serial oficial (GID1)."""

from __future__ import annotations

import re
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

import central_prds  # noqa: E402


class GameId(unittest.TestCase):
    def test_lista_tem_seriais_conhecidos(self) -> None:
        oficiais = central_prds.seriais_oficiais()
        self.assertGreater(len(oficiais), 12000)
        self.assertIn("SLUS_200.62", oficiais)
        self.assertFalse(any(s.startswith("H") for s in oficiais))

    def test_sorteia_de_novo_no_serial_oficial(self) -> None:
        numeros = iter([20062, 20062, 42070])
        gid = central_prds.game_id(lambda: next(numeros), {"HCEN_200.62"})
        self.assertEqual(gid, "HCEN_420.70")
        self.assertRegex(central_prds.game_id(), r"^HCEN_\d{3}\.\d{2}$")
        with self.assertRaises(RuntimeError):
            central_prds.game_id(lambda: 20062, {"HCEN_200.62"})


if __name__ == "__main__":
    unittest.main()
