"""PRDS7 (28/11/2026): o motor de análise (tools/prds/analise.py), cada passo sozinho, com as linhas escritas como a
Central, o jogo e o central_pc.py escrevem."""
from __future__ import annotations

import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(RAIZ / "tools" / "prds"))
import analise as A  # noqa: E402

REGISTRO = [
    "PC:CONEXAO a Central conectou",                                                  # 1
    "PC:CAPS em comum 65 (telemetria, captura_gs, batida, packbits)",                 # 2
    "PRDS:HW bios 0160AC20020207 medido",                                             # 3
    "PRDS:HW vram_usada 2670592 calculado",                                           # 4
    "PRDS:HW temperatura - indisponivel retorno=0 stat=0x80 tentativas=3",            # 5
    "PRDS:HW vif1_dma ok 1171.3 medido",                                              # 6
    "PRDS:CENTRAL q=600 fps=59.9 quadro_ms=1.0 fila_recusadas=0",                     # 7
    "PRDS:CENTRAL q=660 fps=41.2 quadro_ms=9.0 fila_recusadas=3",                     # 8
    "PRDS:PING enviados=4 recebidos=3 min_ms=1.0 med_ms=2.0 max_ms=3.0 desvio_ms=0.5",  # 9
    "PRDS:IOP modulos=29 rede=ok custo_ms=1.1 medido",                                # 10
    "PRDS:POS q=10 sala=posto x=1.0 y=0.0 z=2.0 ms=16.0",                             # 11
    "PRDS:EVT q=12 tipo=lento sala=posto ms=31.5",                                    # 12
    "PRDS:XYZ coisa=1",                                                               # 13
    "PRDS:EVT q=13",                                                                  # 14
    "PC:CONEXAO caiu (ConnectionResetError)",                                         # 15
    "PC:QUADROS canal=telemetria recebidos=10 perdidos=2 repetidos=0 fora_de_ordem=0 erros=1",  # 16
    "PRDS:IOP reiniciado modulos=12 rede=sumiu custo_ms=0.9 medido",                  # 17
    "PS2ENGINE:CENTRAL TESTE FAIL a rede nao conectou",                               # 18
]


class PassosTest(unittest.TestCase):
    def setUp(self):
        self.dados, self.rec = A.receber(REGISTRO)

    def test_1_receber_e_validar(self):
        self.assertEqual([n for n, _ in self.rec], [13, 14, 18])
        self.assertIn("tipo desconhecido", self.rec[0][1])
        self.assertIn("sem tipo", self.rec[1][1])
        t = next(d for d in self.dados if d.linha == 5)
        self.assertEqual((t.campos["nome"], t.campos["valor"], t.campos["classe"], t.campos["tentativas"]), ("temperatura", "-", "indisponível", "3"))

    def test_2_normalizar(self):
        A.normalizar(self.dados)
        c = next(d for d in self.dados if d.linha == 8)
        self.assertEqual((c.campos["fps"], c.campos["q"]), (41.2, 660))
        self.assertEqual(next(d for d in self.dados if d.linha == 4).campos["valor"], 2670592)
        self.assertEqual(next(d for d in self.dados if d.linha == 6).campos["valor"], "ok 1171.3")

    def test_3_classificar(self):
        A.classificar(A.normalizar(self.dados))
        cl = {d.linha: d.classe for d in self.dados}
        self.assertEqual((cl[3], cl[4], cl[5], cl[7], cl[11], cl[12], cl[16]),
                         ("medido", "calculado", "indisponível", "medido", "instrumentado", "instrumentado", "calculado"))
        self.assertTrue(all(c in A.CLASSES for c in cl.values()))

    def test_4_correlacionar(self):
        c = A.correlacionar(A.normalizar(self.dados))
        self.assertEqual(c[0], {"evento": 12, "tipo": "lento", "conexao": 1, "posicao": 11, "sala": "posto"})
        self.assertEqual(c[1], {"queda": 15, "conexao": 1, "antes": 10})

    def test_5_6_anomalias_e_severidade(self):
        al = A.anomalias(A.classificar(A.normalizar(self.dados)), self.rec)
        regras = {a.regra: a for a in al}
        self.assertEqual(regras["iop_reiniciado"].severidade, "crítica")
        self.assertEqual(regras["quadro_lento"].evidencias, [12])
        self.assertEqual(regras["fps_central"].evidencias, [8])
        self.assertEqual(regras["fila_cheia"].severidade, "média")
        self.assertEqual(regras["ping_perdido"].evidencias, [9])
        self.assertIn("quadros_estragados", regras)
        self.assertIn("quadros_perdidos", regras)
        self.assertEqual(regras["conexao_caiu"].evidencias, [15])
        self.assertEqual(regras["sem_medida"].severidade, "informação")
        self.assertEqual(regras["linhas_recusadas"].evidencias, [13, 14, 18])
        # a ordem: da crítica à informação
        self.assertEqual([a.severidade for a in al], sorted((a.severidade for a in al), key=A.SEVERIDADES.index))

    def test_7_a_linha_de_comando(self):
        with tempfile.TemporaryDirectory() as t:
            reg = Path(t) / "central.log"
            reg.write_text("\n".join(REGISTRO), encoding="utf-8")
            r = subprocess.run([sys.executable, "-I", str(RAIZ / "tools" / "prds" / "analise.py"), str(reg), "--saida", t], capture_output=True, text=True, errors="replace")
            self.assertEqual(r.returncode, 0, r.stderr)
            j = json.loads((Path(t) / "analise.json").read_text(encoding="utf-8"))
            self.assertEqual(j["hardware"]["bios"], {"valor": "0160AC20020207", "classe": "medido", "linha": 3})
            self.assertEqual(j["alertas"][0]["severidade"], "crítica")


if __name__ == "__main__":
    unittest.main()
