"""AH2: a tabela de orçamento por quadro do PS2 sai das linhas do registro do gate (tools/ps2_relatorio/orcamento_quadro.py)."""
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "ps2_relatorio"))
import orcamento_quadro as oq  # noqa: E402

REGISTRO = """
PS2ENGINE:VRAMTEST OK duas telas em 0 e 286720, zbuffer em 573440, livre a partir de 3440640 bytes de 4194304 (tela e zbuffer de 32 bits)
PS2ENGINE:MEMMAPA OK o programa vai ate 0x05CA158 (5928 KB, o bss 2563 KB); a RAM tem 32 MB; o heap tem 16567 KB (a pilha, 128 KB, e a arena ficam fora); o maior bloco do malloc 16512 KB
PS2ENGINE:MEMETAPA pacote heap 767 KB
PS2ENGINE:PACOTEPICO 261 de 333764 qwords (4 KB de 5215 KB, 0%) no quadro 0, sala -
PS2ENGINE:PACOTEPICO 433 de 333764 qwords (6 KB de 5215 KB, 0%) no quadro 84, sala -
PS2ENGINE:VU1PICO 483 de 24000 qwords (7 KB de 375 KB, 14 lotes) no quadro 0
PS2ENGINE:MALLOCQUADRO lugar no quadro 140: 8224 bytes por 0x00134B84
PS2ENGINE:LUAQUADRO OK quadro() do Lua: media 9 us, pior 60 us em 270 quadros (limite 2000 us); memoria
PS2ENGINE:CONTADORES no quadro 300: 416613 ciclos do EE na logica do quadro (antes do desenho) (1412 us), 0 perdas
PS2ENGINE:SPU2CHEIO OK 22 vozes de ADPCM juntas, uma por quadro (21 tocando no SPU2, 0 canais repetidos), a 23a recusada (-7); 18 som(ns) de 0x5010 a 0x4F2C0, abaixo
"""


class OrcamentoQuadroTests(unittest.TestCase):
    def test_cada_linha_vem_do_marcador(self):
        t = {l[0]: l for l in oq.tabela(REGISTRO)}
        self.assertEqual(t["EE: a lógica do quadro"][1], "1412 us")
        self.assertEqual(t["EE: a lógica do quadro"][3], "92%")
        self.assertEqual(t["Envio: o pacote de desenho do quadro"][1], "433 qwords (6 KB)")  # o maior pico
        self.assertEqual(t["VRAM (eDRAM do GS)"][3], "736 KB livres")
        self.assertEqual(t["SPU2"][1], "22 vozes juntas; 296 KB em 18 sons")
        self.assertEqual(t["malloc no laço do quadro"][1], "1 chamadas, 8224 bytes")
        self.assertIn("| Heap | maior bloco livre 16512 KB | 16567 KB |", oq.markdown(oq.tabela(REGISTRO)))

    def test_o_que_falta_fica_nao_medido(self):
        t = {l[0]: l for l in oq.tabela("PS2ENGINE:FRAME 60\n")}
        self.assertEqual(t["EE: a lógica do quadro"][1], "não medido")
        self.assertEqual(t["VRAM (eDRAM do GS)"][1], "não medido")
        self.assertEqual(t["malloc no laço do quadro"][3], "ok")


class PorSalaTests(unittest.TestCase):
    def test_ht2_a_medida_por_mapa(self):
        texto = "\n".join([
            "PS2ENGINE:LUA PERCURSO casa 0.0 0.0 60.0 16.7 ee 3100 dma 900 vu1 1200 gs 0",
            "PS2ENGINE:LUA PERCURSO casa 6.0 0.0 59.5 17.0 ee 4100 dma 800 vu1 1500 gs 0",
            "PS2ENGINE:LUA PERCURSO rua 0.0 6.0 52.0 33.3 ee 9000 dma 2000 vu1 4000 gs 0",
            "PS2ENGINE:LUA PERCURSO FIM 3 pontos, media 57.2 fps, menor 52.0 fps, pior quadro 33.3 ms",
        ])
        s = {l[0]: l for l in oq.por_sala(texto)}
        self.assertEqual(sorted(s), ["casa", "rua"])  # a linha FIM não é sala
        self.assertEqual((s["casa"][1], s["casa"][3], s["casa"][4], s["casa"][5], s["casa"][9]), (2, 59.5, 17.0, 4100, "ok"))
        self.assertEqual(s["rua"][9], "REPROVA")
        self.assertIn("| rua | 1 | 52.0 | 52.0 | 33.3 ms |", oq.markdown_salas(oq.por_sala(texto)))
        self.assertEqual((s["casa"][10], s["casa"][11]), (None, None))  # o percurso antigo: sem as trocas, sem a troca de sala

    def test_ht5_as_trocas_de_textura_e_o_tempo_da_troca_de_sala(self):
        texto = "\n".join([
            "PS2ENGINE:LUA PERCURSO sala_a 0.0 0.0 60.0 16.7 ee 3100 dma 900 vu1 1200 gs 0 tex 12",
            "PS2ENGINE:LUA PERCURSO sala_a 6.0 0.0 60.0 16.7 ee 3100 dma 900 vu1 1200 gs 0 tex 18",
            "PS2ENGINE:SALATROCA sala_a 140 ms",
            "PS2ENGINE:SALATROCA sala_a 95 ms",
        ])
        s = oq.por_sala(texto)[0]
        self.assertEqual((s[10], s[11]), (18, 140))
        self.assertIn("| 18 | 140 ms | ok |", oq.markdown_salas([s]))


if __name__ == "__main__":
    unittest.main()
