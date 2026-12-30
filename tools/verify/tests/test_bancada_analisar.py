"""O analisador da bancada no PC (tools/bancada/analisar.py) com dados de resultado conhecido: a frota acha o console
fora do normal, o mapa acha o padrão periódico e a faixa lenta, e os consertos registrados mudam os pesos sugeridos."""
from __future__ import annotations

import math
import sys
import tempfile
import unittest
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(RAIZ / "tools" / "bancada"))
import analisar  # noqa: E402


def _mapa(arq: Path, periodico: bool = False, faixa: bool = False) -> None:
    linhas = ["ponto;lba;posicao_pct_mil;busca_e_leitura_us;leitura_sequencial_us;setores;erro"]
    for i in range(128):
        pos = i / 127
        us = 1800 - 600 * pos  # mais rápido para a borda
        if periodico:
            us += 150 * math.sin(2 * math.pi * 3 * i / 128)
        if faixa and 60 <= i <= 66:
            us += 900
        linhas.append(f"{i};{16 + i * 1000};{int(pos * 1000)};{90000 + i * 10};{int(us * 16)};16;0")
    arq.write_text("\n".join(linhas) + "\n", encoding="utf-8")


def _arvore(raiz: Path) -> Path:
    banc = raiz / "BANCADA"
    indice = ["id;familia;modelo;placa;sessoes;primeira;ultima;estado;ultimo_laudo"]
    for c in range(6):
        nome = f"SLIM-SCPH90001-M6.12-A-000000{c}"
        indice.append(f"{nome};ps2_slim_9000x;;;1;x;x;completo;x")
        ses = banc / "CONSOLES" / nome / "SESSAO_0001"
        ses.mkdir(parents=True)
        busca = 120000 + c * 1000 if c != 5 else 400000  # o console 5 busca muito mais devagar
        (ses / "MEDIDAS.CSV").write_text(f"chave;valor\nleitor_busca_ida_us;{busca}\n", encoding="utf-8")
        (ses / "RELOGIOS.CSV").write_text(f"chave;valor\nrelogio_medido;1\nrelogio_ppm;{10 + c}\n", encoding="utf-8")
        _mapa(ses / "MAPA_SUPERFICIE.CSV", periodico=c == 1, faixa=c == 2)
        (ses / "SINTOMAS.CSV").write_text("sintoma;intensidade;quem\nvibracao_nao_funciona;3;tecnico\n", encoding="utf-8")
        if c < 4:
            (ses / "SOLUCAO.CSV").write_text("componente;resolveu\nslim9_vibracao_colada;sim\n", encoding="utf-8")
    (banc / "INDICE.CSV").write_text("\n".join(indice) + "\n", encoding="utf-8")
    return banc


class TesteAnalisador(unittest.TestCase):
    def test_frota_mapa_e_pesos(self):
        with tempfile.TemporaryDirectory() as t:
            banc = _arvore(Path(t))
            r = analisar.gerar([banc], banc)
            fora = [a for a in r["frota"] if a["fora_do_normal"]]
            self.assertEqual([a["console"][-1] for a in fora], ["5"], fora)
            mapas = {m["console"][-1]: m for m in r["mapas"]}
            self.assertTrue(mapas["1"]["periodico"])
            self.assertEqual(mapas["1"]["frequencia_ciclos"], 3)
            self.assertFalse(mapas["0"]["periodico"])
            self.assertFalse(mapas["0"]["faixas_lentas"])
            self.assertEqual(len(mapas["2"]["faixas_lentas"]), 1)
            f = mapas["2"]["faixas_lentas"][0]
            self.assertTrue(45 <= f["de_pct"] <= 50 and 50 <= f["ate_pct"] <= 54, f)
            p = next(x for x in r["pesos"] if x["componente"] == "slim9_vibracao_colada")
            self.assertEqual((p["resolveu"], p["peso_atual"], p["peso_sugerido"]), (4, 2, 3))
            self.assertTrue((banc / "ANALISE.HTML").is_file() and (banc / "PESOS_SUGERIDOS.CSV").is_file())

    def test_frota_pequena_nao_julga(self):
        with tempfile.TemporaryDirectory() as t:
            banc = _arvore(Path(t))
            for c in range(2, 6):
                (banc / "CONSOLES" / f"SLIM-SCPH90001-M6.12-A-000000{c}" / "SESSAO_0001" / "MEDIDAS.CSV").unlink()
            r = analisar.gerar([banc], Path(t) / "saida")
            self.assertFalse([a for a in r["frota"] if a["medida"].startswith("Leitor") and a["fora_do_normal"]])

    def test_bm4_avisa_a_linha_ruim_o_relatorio_cortado_e_separa_o_nao_medido(self):
        with tempfile.TemporaryDirectory() as t:
            banc = _arvore(Path(t))
            cons = banc / "CONSOLES"
            s0, s1, s2 = (cons / f"SLIM-SCPH90001-M6.12-A-000000{c}" / "SESSAO_0001" for c in (0, 1, 2))
            (s0 / "MEDIDAS.CSV").write_text("chave;valor\nleitor_busca_ida_us;12x00\n", encoding="utf-8")
            (s1 / "RELATORIO.TXT").write_text("BANCADA DE DIAGNÓSTICO DO PS2 - versão 1.1 (BM, 28/11/2026)\nConsole: x\n", encoding="utf-8")
            (s2 / "RELATORIO.TXT").write_text("BANCADA DE DIAGNÓSTICO DO PS2 - versão 1.1 (BM, 28/11/2026)\nSESSÃO CANCELADA (SELECT): o relatório é parcial.\n"
                                              f"\n{analisar.FIM}\n", encoding="utf-8")
            r = analisar.gerar([banc], Path(t) / "saida")
            av = "\n".join(r["avisos"])
            self.assertIn("MEDIDAS.CSV, linha 2: 'leitor_busca_ida_us;12x00' não é um número", av)
            self.assertIn("000001: SESSAO_0001/RELATORIO.TXT (versão 1.1 (BM, 28/11/2026)): sem a linha de fim", av)
            self.assertNotIn("000002: SESSAO_0001/RELATORIO.TXT", av)  # o da sessão 2 chegou ao fim
            self.assertIn("000002: SESSAO_0001: a sessão foi cancelada", av)
            # o console 0 ficou sem a busca: "não medido", fora da mediana dos outros 5
            busca = [a for a in r["frota"] if a["medida"] == "Leitor: busca longa, ida (us)"]
            nm = [a for a in busca if a["nao_medido"]]
            self.assertEqual([a["console"][-1] for a in nm], ["0"])
            self.assertTrue(all(a["consoles"] == 5 for a in busca if not a["nao_medido"]))
            self.assertIn("não medido", (Path(t) / "saida" / "ANALISE.HTML").read_text(encoding="utf-8"))


if __name__ == "__main__":
    unittest.main()
