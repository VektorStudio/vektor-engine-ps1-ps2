"""PR1 da fila (12/11/2026): o gate docs reprova o commit que cita um item da fila sem a linha de estado dele."""
import sys
import unittest
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(RAIZ / "tools" / "verify"))
import fila_estado  # noqa: E402

FILA = """# Fila

## 2. Outra coisa

| Chip | O quê |
|---|---|
| SPU2 | o chip de som (não é item) |

## 3. A fila

| # | O quê |
|---|---|
| K1 | os quads |
| K2 | a GTE junto |
| LANT2 | a lanterna |

| Chip | Comparação |
|---|---|
| GS1 | uma tabela de comparação dentro da seção 3 (não é item) |

## 4. Estado

| # | Estado | Commit |
|---|---|---|
| K1 | feito | `abc1234` |
"""


class FilaEstadoTests(unittest.TestCase):
    def test_so_os_itens_das_tabelas_de_itens(self):
        itens, st = fila_estado.itens_e_estado(FILA)
        self.assertEqual(itens, ["K1", "K2", "LANT2"])
        self.assertEqual(st, {"K1": "feito"})

    def test_commit_que_cita_item_sem_estado_reprova(self):
        msgs = [("aaaa111", "Hollow (LANT2): a lanterna mais leve"), ("bbbb222", "K1: os quads"), ("cccc333", "o SPU2 tem 48 vozes; o GS1")]
        problemas, sem = fila_estado.conferir(RAIZ, mensagens=msgs, texto=FILA)
        self.assertEqual(len(problemas), 1)
        self.assertIn("LANT2", problemas[0])
        self.assertIn("aaaa111", problemas[0])
        self.assertEqual(sem, ["K2", "LANT2"])

    def test_codigo_dentro_de_outra_palavra_nao_conta(self):
        msgs = [("dddd444", "o XK2 e o K2a não são itens; o PK1 e o LANT21 também não")]
        problemas, _ = fila_estado.conferir(RAIZ, mensagens=msgs, texto=FILA)
        self.assertEqual(problemas, [])

    def test_a_fila_do_projeto_esta_em_dia(self):
        problemas, _ = fila_estado.conferir(RAIZ)
        self.assertEqual(problemas, [], "itens citados em commits sem a linha de estado na fila")


if __name__ == "__main__":
    unittest.main()
