"""O conferidor do ambiente da webcam (tools/captura_pc/conferir_ambiente.py, 16/11/2026): as contas com imagens montadas
aqui, uma cena boa e a mesma cena estragada de cada jeito (borrada, escura, estourada, com granulado, com o fundo
bagunçado, contraluz, sombra num lado do rosto, a lâmpada piscando, a cabeça cortada, sem pessoa). Cada estrago tem de
acender o item dele em vermelho e deixar a cena boa toda verde. Só o numpy e o Pillow (o Python do gate pytools).

Rodar: python -m unittest tools/verify/tests/test_conferir_ambiente.py"""
from __future__ import annotations

import json
import os
import sys
import unittest

import numpy as np

RAIZ = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
sys.path.insert(0, os.path.join(RAIZ, "tools", "captura_pc"))
import conferir_ambiente as CA  # noqa: E402

H, W = 480, 640


def cena(fundo=110.0, ruido=1.0, semente=3):
    """Um fundo liso e a "pessoa": uma elipse alta com um xadrez de 4 px (80 e 180: nítido e com contraste), do alto ao
    baixo sem encostar na borda. Devolve (rgb float, máscara, caixa do rosto)."""
    rng = np.random.default_rng(semente)
    yy, xx = np.mgrid[0:H, 0:W]
    pessoa = ((xx - W / 2) / 90.0) ** 2 + ((yy - H / 2) / (H * 0.42)) ** 2 <= 1.0
    img = np.full((H, W), fundo, np.float32)
    xadrez = np.where(((xx // 4) + (yy // 4)) % 2 == 0, 80.0, 180.0).astype(np.float32)
    img[pessoa] = xadrez[pessoa]
    img += rng.normal(0, ruido, img.shape).astype(np.float32)
    rgb = np.repeat(img[..., None], 3, axis=2)
    ys = np.nonzero(pessoa)[0]
    topo = ys.min()
    caixa = [int(W / 2 - 50), int(topo + 10), int(W / 2 + 50), int(topo + 110)]
    return rgb, pessoa, caixa


def estados(rgb, pessoa, caixa, alvo="corpo", cint=None):
    med = CA.medir(np.clip(rgb, 0, 255), pessoa, caixa, alvo)
    if cint is not None:
        med["cintilacao"] = cint
    res = CA.avaliar(med, CA.ler_limites(), alvo)
    return {i["item"]: i["estado"] for i in res["itens"]}, res, med


def borrar(img, vezes=4, r=4):
    """Um borrão de caixa (2r+1) repetido, só com o numpy (o desfoque da lente ou do movimento)."""
    out = img.astype(np.float32)
    for _ in range(vezes):
        for eixo in (0, 1):
            p = np.pad(out, [(r, r) if e == eixo else (0, 0) for e in range(out.ndim)], mode="edge")
            c = np.cumsum(p, axis=eixo, dtype=np.float64)
            z = np.zeros_like(np.take(c, [0], axis=eixo))
            c = np.concatenate([z, c], axis=eixo)
            n = out.shape[eixo]
            out = ((np.take(c, range(2 * r + 1, n + 2 * r + 1), axis=eixo) - np.take(c, range(0, n), axis=eixo)) / (2 * r + 1)).astype(np.float32)
    return out


class ConferirAmbienteTest(unittest.TestCase):
    def test_cena_boa_toda_verde(self):
        rgb, p, c = cena()
        e, res, med = estados(rgb, p, c, cint=0.002)
        self.assertEqual(res["geral"], "bom", res["itens"])
        self.assertTrue(all(v == "verde" for v in e.values()), e)
        for k in ("nitidez", "brilho", "contraste", "ruido", "fundo", "contraluz", "sombra_rosto", "enquadramento_corpo"):
            self.assertIn(k, med)

    def test_cada_estrago_acende_o_item_dele(self):
        rgb, p, c = cena()
        casos = {
            "nitidez": borrar(rgb, 3, 3),
            "brilho": rgb * 0.25,
            "estourado": rgb + 120.0,
        }
        for item, img in casos.items():
            e, res, _ = estados(img, p, c)
            self.assertEqual(e[item], "vermelho", (item, e))
            self.assertEqual(res["geral"], "ruim", item)
            self.assertTrue(any(i["item"] == item and i["dica"] for i in res["itens"]), item)
        # o brilho alto também (a dica muda)
        _, res, _ = estados(rgb * 0.4 + 170, p, c)
        b = next(i for i in res["itens"] if i["item"] == "brilho")
        self.assertEqual(b["estado"], "vermelho")
        self.assertIn("afaste", b["dica"])

    def test_granulado_medido_e_vermelho(self):
        rgb, p, c = cena(ruido=9.0)
        e, _, med = estados(rgb, p, c)
        self.assertEqual(e["ruido"], "vermelho", e)
        # o método de Immerkær no ruído puro: o sigma de volta com 15% de erro
        rng = np.random.default_rng(1)
        for sigma in (2.0, 5.0, 10.0):
            y = 128 + rng.normal(0, sigma, (400, 400))
            self.assertAlmostEqual(CA.medir_ruido(y) / sigma, 1.0, delta=0.15)

    def test_fundo_bagunçado(self):
        rgb, p, c = cena()
        rng = np.random.default_rng(5)
        y = rgb[..., 0].copy()
        for _ in range(600):  # uma estante cheia: livros, objetos, quadros (retângulos claros e escuros fora da pessoa)
            x0, y0 = int(rng.integers(0, W - 20)), int(rng.integers(0, H - 20))
            bloco = np.zeros((H, W), bool)
            bloco[y0:y0 + int(rng.integers(4, 20)), x0:x0 + int(rng.integers(4, 20))] = True
            y[bloco & ~p] = float(rng.choice([20.0, 230.0]))
        e, _, _ = estados(np.repeat(y[..., None], 3, 2), p, c)
        self.assertEqual(e["fundo"], "vermelho", e)

    def test_contraluz(self):
        rgb, p, c = cena(fundo=245.0)
        e, res, _ = estados(rgb * np.where(p, 0.6, 1.0)[..., None], p, c)
        self.assertEqual(e["contraluz"], "vermelho", e)
        self.assertIn("atrás", next(i for i in res["itens"] if i["item"] == "contraluz")["dica"])
        # a parede branca atrás com a pessoa bem iluminada (o fundo recomendado) não é contraluz
        e, _, med = estados(rgb, p, c)
        self.assertGreater(med["contraluz"], 80)
        self.assertEqual(e["contraluz"], "verde", e)

    def test_sombra_num_lado_do_rosto(self):
        rgb, p, c = cena()
        x0, y0, x1, y1 = c
        rgb = rgb.copy()
        rgb[y0:y1, x0:(x0 + x1) // 2] *= 0.45
        e, _, _ = estados(rgb, p, c)
        self.assertEqual(e["sombra_rosto"], "vermelho", e)

    def test_lampada_piscando(self):
        base = [120.0 + 0.05 * k for k in range(40)]  # a luz que muda devagar (uma nuvem) não conta
        self.assertLess(CA.medir_cintilacao(base), 0.001)
        pisca = [b * (1.06 if k % 2 else 0.94) for k, b in enumerate(base)]
        c = CA.medir_cintilacao(pisca)
        rgb, p, cx = cena()
        e, _, _ = estados(rgb, p, cx, cint=round(c, 4))
        self.assertEqual(e["cintilacao"], "vermelho", (c, e))
        self.assertIsNone(CA.medir_cintilacao([100.0] * 3))

    def test_cabeca_cortada_e_busto(self):
        rgb, p, c = cena()
        p2 = p.copy()
        p2[:3, W // 2 - 20:W // 2 + 20] = True  # a pessoa encostando no alto da imagem
        e, res, _ = estados(rgb, p2, c)
        self.assertEqual(e["enquadramento_corpo"], "vermelho")
        self.assertIn("cabeça", next(i for i in res["itens"] if i["item"] == "enquadramento_corpo")["dica"])
        # o busto: o rosto pequeno (100 de 480 = 0,21) é amarelo; sem rosto, vermelho
        e, _, _ = estados(rgb, p, c, alvo="busto")
        self.assertEqual(e["enquadramento_busto"], "amarelo", e)
        e, _, _ = estados(rgb, p, None, alvo="busto")
        self.assertEqual(e["enquadramento_busto"], "vermelho", e)

    def test_sem_pessoa(self):
        rgb, _, _ = cena()
        e, res, _ = estados(rgb, None, None)
        self.assertEqual(res["geral"], "ruim")
        self.assertEqual(list(e), ["pessoa"])

    def test_imagem_grande_medida_em_960(self):
        """A webcam de 4K e a de 720 dão a mesma nitidez: a conta reduz para 960 de largura antes."""
        rgb, p, c = cena()
        big = np.repeat(np.repeat(rgb, 3, 0), 3, 1)
        pb = np.repeat(np.repeat(p, 3, 0), 3, 1)
        y, m = CA.reduzir(CA.luminancia(big), pb)
        self.assertEqual(y.shape[1], 960)
        self.assertEqual(m.shape, y.shape)

    def test_juntar_pela_mediana(self):
        boas = [{"nitidez": 300.0, "corta_pes": False}] * 5 + [{"nitidez": 5.0, "corta_pes": True}]
        j = CA.juntar(boas)
        self.assertEqual(j["nitidez"], 300.0)
        self.assertFalse(j["corta_pes"])

    def test_calibrar(self):
        lim = CA.ler_limites()
        bons = [{"nitidez": v, "ruido": 1.5 + v / 1000} for v in (220, 260, 300, 340)]
        ruins = [{"nitidez": v, "ruido": 7.0} for v in (30, 50, 70)]
        novo, rel = CA.calibrar(bons, ruins, lim)
        self.assertTrue(novo["calibrado"])
        self.assertLess(novo["itens"]["nitidez"]["vermelho_abaixo"], novo["itens"]["nitidez"]["verde_min"])
        self.assertGreater(novo["itens"]["nitidez"]["vermelho_abaixo"], 70)
        self.assertLess(novo["itens"]["ruido"]["verde_max"], novo["itens"]["ruido"]["vermelho_acima"])
        # sem foto ruim com o defeito daquele item (a ruim é escura, mas tem o fundo liso), ele fica como estava
        novo2, rel2 = CA.calibrar([{"fundo": 0.02, "nitidez": 300.0}], [{"fundo": 0.01, "nitidez": 20.0}], lim)
        self.assertEqual(novo2["itens"]["fundo"], lim["itens"]["fundo"])
        self.assertTrue(any(r.startswith("fundo: nenhuma foto ruim") for r in rel2))
        # cada item usa só as ruins do defeito dele: a foto do fundo cheio (nítida) não mexe na nitidez
        novo3, _ = CA.calibrar([{"fundo": 0.01, "nitidez": 300.0}, {"fundo": 0.015, "nitidez": 280.0}],
                               [{"fundo": 0.09, "nitidez": 310.0}, {"fundo": 0.012, "nitidez": 40.0}], lim)
        self.assertEqual(novo3["itens"]["fundo"]["vermelho_acima"], round((0.015 + 0.09) / 2, 4))
        self.assertEqual(novo3["itens"]["nitidez"]["vermelho_abaixo"], round((280.0 + 40.0) / 2, 4))

    def test_camera_que_nao_filma(self):
        """(16/11) A câmera virtual do OBS parado (o logo fixo) e a câmera só preta são puladas; a webcam de verdade (o
        granulado do sensor mudando) filma, mesmo começando preta."""
        sys.path.insert(0, os.path.join(RAIZ, "tools", "captura_webcam"))
        import webcam_comum as WC

        class Falsa:
            def __init__(self, quadros):
                self.q = list(quadros)

            def read(self):
                return (True, self.q.pop(0)) if self.q else (False, None)

        rng = np.random.default_rng(2)
        logo = (rng.random((120, 160, 3)) * 255).astype(np.uint8)
        self.assertTrue(WC.camera_morta(Falsa([logo.copy() for _ in range(20)])))
        self.assertTrue(WC.camera_morta(Falsa([np.zeros((120, 160, 3), np.uint8) for _ in range(20)])))
        viva = [np.clip(logo.astype(np.int16) + rng.integers(-3, 4, logo.shape), 0, 255).astype(np.uint8) for _ in range(20)]
        self.assertFalse(WC.camera_morta(Falsa(viva)))
        acordando = [np.zeros((120, 160, 3), np.uint8) for _ in range(5)] + viva[:15]
        self.assertFalse(WC.camera_morta(Falsa(acordando)))
        self.assertFalse(WC.camera_morta(Falsa([])))  # nenhum quadro lido: não é "morta", é falha de abrir

    def test_limites_de_partida_marcados(self):
        """Os limites que vêm no projeto não foram medidos nesta webcam: o arquivo diz isso, e a prévia também."""
        with open(CA.LIMITES, encoding="utf-8") as f:
            lim = json.load(f)
        if not lim["calibrado"]:
            self.assertIn("NÃO medidos", lim["origem"])
            res = CA.avaliar({"pessoa": 0.0}, lim)
            self.assertTrue(any("não calibrados" in l for l in CA.linhas_da_previa(res)))
        for chave in lim["itens"]:
            self.assertIn(chave, CA.NOMES)


class TesteImportComMenosI(unittest.TestCase):
    """O Studio roda o webcam_modelo.py com "python -I" (ModeloExato.cs). O -I não põe a pasta do script no caminho, e o
    "import conferir_ambiente" da gravação ao vivo quebrava (auditoria da captura 3D, 19/11/2026). Aqui o script é
    carregado do mesmo jeito, sem ser o __main__, e o import tem de funcionar."""

    def test_conferir_ambiente_importa_com_menos_i(self):
        import subprocess
        script = os.path.join(RAIZ, "tools", "captura_pc", "webcam_modelo.py")
        codigo = ("import runpy, sys; runpy.run_path(sys.argv[1], run_name='carregado'); "
                  "import conferir_ambiente; print('ok')")
        r = subprocess.run([sys.executable, "-I", "-c", codigo, script], capture_output=True, text=True,
                           cwd=os.path.dirname(RAIZ), timeout=60)
        self.assertEqual(r.returncode, 0, r.stderr)
        self.assertIn("ok", r.stdout)


if __name__ == "__main__":
    unittest.main()
