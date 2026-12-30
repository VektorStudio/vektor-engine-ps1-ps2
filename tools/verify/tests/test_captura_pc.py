"""Testes do pipeline do PC da captura (tools/captura_pc; item 32 e 36d a 36g do Anexo C). Usam uma sessão sintética (um
corpo conhecido de elipsoides girando na frente de uma câmera de perspectiva) e medem o erro contra a verdade.
Rodar: python -m unittest tools/verify/tests/test_captura_pc.py"""

import json
import math
import os
import struct
import sys
import tempfile
import unittest
from pathlib import Path

import numpy as np
from scipy.spatial import cKDTree

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "tools"))

from captura_pc import animacao as AN  # noqa: E402
from captura_pc import ditado as DT  # noqa: E402
from captura_pc import esqueleto as E  # noqa: E402
from captura_pc import expressoes as EX  # noqa: E402
from captura_pc import glb as GL  # noqa: E402
from captura_pc import grade as GR  # noqa: E402
from captura_pc import icp as IC  # noqa: E402
from captura_pc import inpaint as IP  # noqa: E402
from captura_pc import malha_base as MB  # noqa: E402
from captura_pc import mascara as MK  # noqa: E402
from captura_pc import pipeline as PL  # noqa: E402
from captura_pc import sessao as SS  # noqa: E402
from captura_pc import silhueta as SI  # noqa: E402
from captura_pc import sintetico as SY  # noqa: E402
from captura_pc import textura as TX  # noqa: E402

# os mesmos bytes do teste do app (MascaraTest.kt): 4x2, um quadro em t = 0,5 com a pessoa nos pixels 1, 2 e 5
MSK_OURO = bytes.fromhex("4d534b31" "04000000" "02000000" "01000000" "0000003f" "05000000"
                         "01000000" "02000000" "02000000" "01000000" "02000000")


def superficie_verdadeira(pasta: str, n: int = 200000) -> cKDTree:
    rel = json.load(open(os.path.join(pasta, "relatorio_sintetico.json"), encoding="utf-8"))
    v, f, _, _ = SY.malha_verdadeira(rel["pecas"])
    return cKDTree(IC.amostrar_superficie(v, f, n))


class FormatosTests(unittest.TestCase):
    def test_skel32_ida_e_volta(self):
        t = np.array([0.0, 0.066, 0.133])
        p = np.random.default_rng(1).normal(size=(3, 32, 4))
        d = E.gravar_skel32(15, t, p)
        self.assertEqual(d[:4], b"SK32")
        self.assertEqual(struct.unpack_from("<iiii", d, 4), (1, 3, 32, 15))
        self.assertEqual(len(d), 32 + 3 * (4 + 32 * 16))
        fps, t2, p2 = E.ler_skel32(d)
        self.assertEqual(fps, 15)
        np.testing.assert_allclose(t2, t, atol=1e-6)
        np.testing.assert_allclose(p2, p, atol=1e-5)

    def test_msk_bytes_iguais_aos_do_app(self):
        m = np.zeros((2, 4), bool)
        m.reshape(-1)[[1, 2, 5]] = True
        self.assertEqual(MK.gravar_msk(4, 2, [(0.5, m)]), MSK_OURO)
        w, h, q = MK.ler_msk(MSK_OURO)
        self.assertEqual((w, h, len(q)), (4, 2, 1))
        np.testing.assert_array_equal(q[0][1], m)
        self.assertAlmostEqual(q[0][0], 0.5)

    def test_msk_que_comeca_na_pessoa(self):
        m = np.ones((3, 3), bool)
        m[1, 1] = False
        _, _, q = MK.ler_msk(MK.gravar_msk(3, 3, [(1.0, m)]))
        np.testing.assert_array_equal(q[0][1], m)


class MalhaBaseTests(unittest.TestCase):
    def test_triangulos_ossos_e_pesos_para_varias_alturas(self):
        for h in (1.2, 1.55, 1.75, 1.95):
            partes, m = MB.malha_base(SY.esqueleto_sintetico(h))
            self.assertTrue(1800 <= len(m.f) <= 2500, f"{h} m: {len(m.f)} triângulos (a malha base de PS2 tem 1.800 a 2.500)")
            self.assertLessEqual(E.N_OSSOS, 30)  # a paleta da VU1
            self.assertEqual(m.ossos.shape[1], 2)
            np.testing.assert_allclose(m.pesos.sum(axis=1), 1.0, atol=1e-9)
            self.assertTrue((m.uv >= 0).all() and (m.uv <= 1).all())
            # os retângulos do atlas não se cobrem
            rs = [p.uv_ret for p in partes]
            for i in range(len(rs)):
                for j in range(i + 1, len(rs)):
                    a, b = rs[i], rs[j]
                    cobre = a[0] < b[0] + b[2] and b[0] < a[0] + a[2] and a[1] < b[1] + b[3] and b[1] < a[1] + a[3]
                    self.assertFalse(cobre, f"{partes[i].nome} cobre {partes[j].nome}")

    def test_os_nomes_que_o_studio_reconhece(self):
        nomes = [o[0] for o in E.OSSOS]
        for n in ("Hips", "Head", "LeftUpLeg", "LeftLeg", "LeftFoot", "RightUpLeg", "RightLeg", "RightFoot"):
            self.assertIn(n, nomes)
        # o pai vem antes do filho
        for b, (_, _, _, pai) in enumerate(E.OSSOS):
            self.assertLess(pai, b)

    def test_normais_para_fora(self):
        R = SY.esqueleto_sintetico()
        partes, m = MB.malha_base(R)
        _, nv = __import__("captura_pc.raster", fromlist=["x"]).normais(m.v, m.f)
        tronco = m.parte == 0
        c = partes[0].centros.mean(axis=0)
        fora = np.sum((m.v[tronco] - c) * nv[tronco], axis=1)
        self.assertGreater((fora > 0).mean(), 0.9)


class RotacoesTests(unittest.TestCase):
    def test_repouso_da_identidade(self):
        R = SY.esqueleto_sintetico()
        g = E.rotacoes_globais(R, R)
        for q in g:
            self.assertAlmostEqual(abs(q[3]), 1.0, places=6)

    def test_guinada_e_skin_da_pessoa_virada(self):
        R = SY.esqueleto_sintetico()
        for ang in (0.4, 1.6, 3.0, -2.2):
            p = SY.girar_y(R, ang)
            self.assertAlmostEqual(E.guinada(p), math.atan2(math.sin(ang), math.cos(ang)), places=6)
            partes, m = MB.malha_base(R)
            g = E.rotacoes_globais(R, p)
            vp = E.posar(m.v, m.ossos, m.pesos, R, g, p)
            np.testing.assert_allclose(vp, SY.girar_y(m.v, ang), atol=2e-3)


class SessaoSinteticaTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.tmp = tempfile.TemporaryDirectory()
        cls.pasta = os.path.join(cls.tmp.name, "sessao")
        SY.gerar(cls.pasta, vistas=16)
        cls.s = SS.Sessao(cls.pasta)
        cls.vistas = cls.s.vistas()
        cls.rest = SS.repouso_da_volta(cls.vistas)
        cls.verdade = superficie_verdadeira(cls.pasta)

    @classmethod
    def tearDownClass(cls):
        cls.tmp.cleanup()

    def test_vistas_e_camera(self):
        self.assertEqual(len(self.vistas), 16)
        v = self.vistas[0]
        # a câmera de perspectiva achada: no tripé a 1,20 m (o quadril fica a 0,93 m) e a 2,10 m
        self.assertAlmostEqual(v.tz, SY.CAMERA_DIST, delta=0.05)
        self.assertAlmostEqual(-v.ty, SY.CAMERA_ALTURA - 0.53 * 1.75, delta=0.05)
        rel = json.load(open(os.path.join(self.pasta, "relatorio_sintetico.json"), encoding="utf-8"))
        self.assertLess(np.abs(self.rest - np.array(rel["esqueleto"])).max(), 0.03)

    def test_silhuetas_aproximam_o_corpo_verdadeiro(self):
        partes, m = MB.malha_base(self.rest)
        antes = self.verdade.query(m.v)[0].mean()
        SI.ajustar(partes, self.rest, self.vistas)
        MB.atualizar(m, partes)
        depois = self.verdade.query(m.v)[0].mean()
        self.assertLess(depois, antes * 0.8, f"o ajuste não aproximou: {antes * 100:.2f} → {depois * 100:.2f} cm")
        self.assertLess(depois, 0.013)

    def test_icp_nao_rigido_chega_no_alvo_sem_amassar(self):
        partes, m = MB.malha_base(self.rest)
        rel = json.load(open(os.path.join(self.pasta, "relatorio_sintetico.json"), encoding="utf-8"))
        v, f, _, _ = SY.malha_verdadeira(rel["pecas"])
        novo, hist = IC.icp_nao_rigido(m.v, m.f, IC.amostrar_superficie(v, f, 60000))
        self.assertLess(self.verdade.query(novo)[0].mean(), 0.006)
        self.assertLess(hist[-1], hist[0])
        u, inv = IC.soldar(m.v)
        L = IC.laplaciano(len(u), inv[m.f])
        un = np.zeros_like(u)
        un[inv] = novo
        self.assertLess(np.linalg.norm(L @ un, axis=1).mean(), 1.25 * np.linalg.norm(L @ u, axis=1).mean())

    def test_textura_tem_a_cor_de_cada_parte(self):
        partes, m = MB.malha_base(self.rest)
        SI.ajustar(partes, self.rest, self.vistas)
        MB.atualizar(m, partes)
        tm = TX.mapa_texels(m, 128)
        cs, ps = [], []
        for v in self.vistas:
            c, p, _ = TX.projetar_vista(m, self.rest, v, tm)
            cs.append(c)
            ps.append(p)
        cor, tot, _ = TX.juntar(cs, ps)
        self.assertGreater((tot > 0.05).mean(), 0.85)
        esperado = {"tronco": (60, 90, 200), "braco_esquerdo": (210, 60, 50), "perna_direita": (50, 170, 70), "pe_esquerda": (40, 40, 40)}
        for ip, p in enumerate(partes):
            if p.nome not in esperado:
                continue
            sel = (tm["parte"] == ip) & (tot > 0.2)
            med = np.median(cor[sel], axis=0)
            alvo = np.array(esperado[p.nome]) * 0.85  # a luz do render e as listras escurecem ~15%
            self.assertLess(np.abs(med - alvo).max(), 40, f"{p.nome}: {med} longe de {alvo}")


class GradeTests(unittest.TestCase):
    def test_intersecoes_e_expressoes(self):
        pts, idx = [], []
        for e in range(4):
            img = SY.foto_rosto_com_grade(e)
            p = GR.intersecoes(img, SY.GRADE_PASSO)
            tv = SY.grade_verdadeira(e).reshape(-1, 2)
            dentro = ((tv[:, 0] - 240) / 190) ** 2 + ((tv[:, 1] - 320) / 250) ** 2 < 0.85
            d, _ = cKDTree(p).query(tv[dentro])
            self.assertGreater((d < 3).mean(), 0.95)
            self.assertLess(d[d < 3].mean(), 2.0)
            pts.append(p)
            ix, u, v = GR.organizar(p)
            self.assertAlmostEqual(np.linalg.norm(u), SY.GRADE_PASSO, delta=3)
            self.assertGreater(len(ix), 0.8 * dentro.sum())
            idx.append(ix)
        # o sorriso estica a parte de baixo para os lados: o maior deslocamento medido perto do verdadeiro
        for e in (1, 2):
            c = GR.comparar(pts[0], pts[e], idx[0], idx[e])
            verd = SY.grade_verdadeira(e) - SY.grade_verdadeira(0)
            verd = verd - np.median(verd.reshape(-1, 2), axis=0)
            self.assertAlmostEqual(c["maximo_px"], np.linalg.norm(verd, axis=-1).max(), delta=4.0)

    def test_riscos_somem_da_imagem(self):
        img = SY.foto_rosto_com_grade(0)
        _, m = GR.riscos(img)
        limpa, met = IP.preencher(img, m)
        pele = np.array([215, 170, 140])
        rosto = img.astype(int)
        roxo = (np.abs(rosto - np.array([95, 50, 120])).sum(axis=2) < 40)
        self.assertGreater(roxo.sum(), 1000)
        self.assertLess(np.abs(limpa[roxo].astype(int) - pele).mean(), 25, met)


def _acessor(js: dict, binario: bytes, i: int) -> np.ndarray:
    a = js["accessors"][i]
    v = js["bufferViews"][a["bufferView"]]
    n = {"VEC3": 3, "VEC2": 2, "SCALAR": 1, "VEC4": 4}[a["type"]]
    dt = {5126: "<f4", 5123: "<u2", 5121: "u1", 5125: "<u4"}[a["componentType"]]
    return np.frombuffer(binario, dt, a["count"] * n, v["byteOffset"] + a.get("byteOffset", 0)).reshape(a["count"], n)


def _vista_close(R: np.ndarray, giro: float = 0.0) -> SS.Vista:
    """A vista do close sintético com a câmera conhecida (a do sintetico.gerar), a pessoa girada em volta do quadril."""
    lw, lh, foc = SY.LARGURA * 2, SY.ALTURA * 2, SY.FOCAL * 2
    dist, alt = R[27][2] + 0.65, R[27][1]
    p = SY.girar_y(R - R[0], giro)
    v = SS.Vista(0.0, "CLOSE_FACIAL", np.zeros((lh, lw, 3), np.uint8), np.ones((lh, lw), bool), np.zeros((32, 4)), p)
    v.focal, v.cx, v.cy = foc, lw / 2, lh / 2
    v.tx, v.ty, v.tz = float(R[0][0]), float(R[0][1] - alt), float(dist - R[0][2])
    return v


class AlvoDoAnnyTests(unittest.TestCase):
    """DT-139: o corpo de partida (o Anny, na pose dele) posto na pose da pessoa para ser o alvo do ICP nos pés e nos
    sovacos. Sem o Anny instalado no Python do gate, o mesmo caminho com um corpo conhecido em duas poses."""

    def test_corpo_de_outra_pose_vai_para_a_pose_da_pessoa(self):
        from captura_pc import corpo_anny as CA
        Ra = SY.esqueleto_sintetico(braco_graus=15.0)   # o "Anny": os braços quase colados
        Rb = SY.esqueleto_sintetico(braco_graus=45.0)   # a pessoa: os braços abertos
        va, _, _, _ = SY.malha_verdadeira(SY.corpo_verdadeiro(Ra))
        vb, fb, _, _ = SY.malha_verdadeira(SY.corpo_verdadeiro(Rb))
        partes_b = MB.partes_do_corpo(Rb)
        alvo, dono = CA.alvo_posado(partes_b, Ra, va)
        verdade_b = cKDTree(IC.amostrar_superficie(vb, fb, 100000))
        antes = verdade_b.query(va)[0]
        depois = verdade_b.query(alvo)[0]
        self.assertLess(depois.mean(), 0.006, f"o corpo levado para a pose da pessoa ficou a {depois.mean() * 100:.2f} cm dela")
        self.assertLess(depois.mean(), antes.mean() * 0.4)
        self.assertTrue(set(np.unique(dono)) <= set(range(len(partes_b))))

    def test_zona_e_icp_por_grupos(self):
        from captura_pc import corpo_anny as CA
        R = SY.esqueleto_sintetico()
        partes, m = MB.malha_base(R)
        zona = CA.zona_sem_silhueta(m, partes, R)
        nomes = [p.nome for p in partes]
        pes = np.isin(m.parte, [nomes.index("pe_esquerda"), nomes.index("pe_direita")])
        self.assertTrue(zona[pes].all())
        self.assertFalse(zona[m.parte == nomes.index("cabeca")].any())
        self.assertTrue(zona[m.parte == 0].any())  # o tronco perto do sovaco
        # o ICP por grupos: os vértices dos pés só procuram no alvo dos pés (um alvo 1 cm abaixo deles); o resto preso
        alvo = m.v[pes] - np.array([0.0, 0.01, 0.0])
        grupos = np.where(pes, m.parte, -1)
        novo, hist = IC.icp_nao_rigido(m.v, m.f, alvo, ancoras=np.flatnonzero(~pes), grupos=grupos, grupos_alvo=m.parte[pes],
                                       rigidez=(3.0, 1.0), peso_ancora=50.0)
        self.assertLess(hist[-1], hist[0])
        self.assertLess(np.abs(novo[pes, 1] - (m.v[pes, 1] - 0.01)).mean(), 0.004)
        self.assertLess(np.abs(novo[~pes] - m.v[~pes]).max(), 0.002)


class ExpressoesTests(unittest.TestCase):
    """DT-136: o deslocamento da grade do rosto (em pixels da foto) vira o alvo de morph do personagem (em metros)."""

    def test_campo_linear_e_pixel_para_metro(self):
        gx, gy = np.meshgrid(np.arange(0, 200, 20.0), np.arange(0, 200, 20.0))
        pts = np.c_[gx.ravel(), gy.ravel()]
        campo = np.c_[0.05 * pts[:, 0] + 1.0, -0.02 * pts[:, 1]]  # um campo afim: o linear acerta em cheio
        xy = np.array([[33.0, 47.0], [101.5, 12.25], [150.0, 177.0]])
        np.testing.assert_allclose(EX.campo_na_foto(xy, pts, campo), np.c_[0.05 * xy[:, 0] + 1.0, -0.02 * xy[:, 1]], atol=1e-9)
        # fora da grade: some em um passo (a 3 passos do último ponto, quase nada)
        self.assertLess(np.abs(EX.campo_na_foto(np.array([[260.0, 100.0]]), pts, campo)).max(), 0.01 * np.abs(campo).max())
        # 10 px numa câmera de focal 1108 a 0,65 m = 5,866 mm; o v da imagem desce, o Y sobe
        d = EX.pixel_para_metro(np.array([[10.0, -10.0]]), np.array([0.65]), 1108.0)
        np.testing.assert_allclose(d, [[0.0058664, 0.0058664, 0.0]], atol=1e-6)

    def test_saltos_da_grade(self):
        chaves = [(i, j) for i in range(5) for j in range(5)]
        d = np.array([[0.5 * i, 0.2 * j] for i, j in chaves])
        ruim = d.copy()
        ruim[12] += (6.0, -5.0)  # o cruzamento (2, 2) mal achado
        limpo, n = EX.tirar_saltos(chaves, ruim)
        self.assertEqual(n, 1)
        np.testing.assert_allclose(limpo[12], d[12], atol=0.3)
        np.testing.assert_allclose(np.delete(limpo, 12, axis=0), np.delete(d, 12, axis=0))

    def test_grade_conhecida_vira_o_morph_esperado(self):
        """A pele do rosto andando 5 mm para a esquerda da pessoa e 3 mm para cima: a grade da foto neutra (os vértices do
        rosto que a câmera vê, projetados) recebe o deslocamento em pixels que esse movimento dá na câmera do close; o
        morph tem de voltar a ser os 5 mm e 3 mm, girados para o espaço de ligação quando a pessoa está virada."""
        R = SY.esqueleto_sintetico()
        partes, m = MB.malha_base(R)
        cab = [p.nome for p in partes].index("cabeca")
        mov = np.array([0.005, 0.003, 0.0])
        for giro in (0.0, 0.35):
            v = _vista_close(R, giro)
            vistos, xy, zc, g = EX.vertices_vistos(m, R, v, m.parte == cab)
            self.assertGreater(vistos.sum(), 15)
            # o movimento na câmera (o giro leva a pele junto) e o deslocamento em pixels que ele dá em cada interseção
            d_cam = mov @ E.q_matriz(g[E.osso("Head")]).T
            px = np.c_[d_cam[0] * v.focal / zc[vistos], -d_cam[1] * v.focal / zc[vistos]]
            r = EX.morphs_da_grade(m, R, v, m.parte == cab, [("teste", xy[vistos], px)])[0]
            # os vértices só da cabeça (os do pescoço levam o osso do pescoço junto)
            so_cabeca = vistos & (m.ossos[:, 0] == E.osso("Head")) & (m.pesos[:, 0] > 0.999)
            self.assertGreater(so_cabeca.sum(), 10)
            np.testing.assert_allclose(r["delta"][so_cabeca, :2], np.broadcast_to(mov[:2], (so_cabeca.sum(), 2)), atol=2e-4)
            self.assertLess(np.abs(r["delta"][so_cabeca, 2]).max(), 1e-9)  # a frente do rosto não anda (a grade não vê)
            self.assertEqual(np.abs(r["delta"][m.parte != cab]).max(), 0.0)  # o resto do corpo não anda

    def test_glb_com_os_alvos_de_morph(self):
        R = SY.esqueleto_sintetico()
        partes, m = MB.malha_base(R)
        d1 = np.zeros_like(m.v)
        d1[m.parte == 1] = (0.004, -0.002, 0.0)
        d2 = np.zeros_like(m.v)
        d2[m.parte == 1, 1] = -0.01
        with tempfile.TemporaryDirectory() as tmp:
            arq = os.path.join(tmp, "p.glb")
            GL.gravar(arq, m.v, m.f, m.uv, m.ossos, m.pesos, R, None, [], morphs=[("sorriso", d1), ("boca_aberta", d2)])
            js, b = GL.ler(arq)
        malha = js["meshes"][0]
        self.assertEqual(malha["extras"]["targetNames"], ["sorriso", "boca_aberta"])
        self.assertEqual(malha["weights"], [0.0, 0.0])
        alvos = malha["primitives"][0]["targets"]
        self.assertEqual(len(alvos), 2)
        for alvo, d in zip(alvos, (d1, d2)):
            a = js["accessors"][alvo["POSITION"]]
            self.assertIn("min", a)  # o glTF pede o min e o max do POSITION dos alvos
            np.testing.assert_allclose(_acessor(js, b, alvo["POSITION"]), d, atol=1e-7)


class RecorteDaFotoTests(unittest.TestCase):
    """DT-138: a foto do close casada com a análise pelo tamanho e pela proporção dela, não por suposição."""

    def test_os_casos_do_recorte(self):
        r = SS.recorte_da_foto({}, 720, 1280, 360, 640)
        self.assertEqual((r["modo"], r["escala"], r["x0"], r["y0"]), ("igual", 2.0, 0.0, 0.0))
        # a foto na proporção do sensor (3:4): a análise de 9:16 é o miolo dela
        r = SS.recorte_da_foto({}, 960, 1280, 360, 640)
        self.assertEqual((r["modo"], r["escala"], r["x0"], r["y0"]), ("centro", 2.0, 120.0, 0.0))
        self.assertTrue(r["avisos"])
        r = SS.recorte_da_foto({}, 720, 1600, 360, 640)
        self.assertEqual((r["modo"], r["escala"], r["x0"], r["y0"]), ("centro", 2.0, 0.0, 160.0))
        # deitada sem a etiqueta do giro: não dá para saber se é 90° ou 270°
        self.assertIn("recusada", SS.recorte_da_foto({}, 1280, 720, 360, 640))
        # o tempos.json com o tamanho de antes do giro (o BitmapFactory do app) não é aviso
        r = SS.recorte_da_foto({"largura": 1280, "altura": 720, "_tamanho_arquivo": [1280, 720]}, 720, 1280, 360, 640)
        self.assertEqual(r["avisos"], [])
        r = SS.recorte_da_foto({"largura": 500, "altura": 500}, 720, 1280, 360, 640)
        self.assertEqual(len(r["avisos"]), 1)

    def test_foto_deitada_com_o_giro_no_exif_e_sem_o_recorte(self):
        """A foto como o CameraX grava (o JPEG deitado com o giro na etiqueta EXIF) e na proporção do sensor (o
        aparelho sem o recorte do ViewPort): a câmera achada tem de ver o rosto nos mesmos pixels, 120 px para o lado."""
        from PIL import Image
        with tempfile.TemporaryDirectory() as tmp:
            pasta = os.path.join(tmp, "s")
            SY.gerar(pasta, vistas=8, acessorios=False)
            s = SS.Sessao(pasta)
            info0, img0 = s.fotos_rosto()[0]
            v0 = PL._vista_da_foto(s, info0, img0)
            larga = np.zeros((img0.shape[0], img0.shape[1] + 240, 3), np.uint8) + np.array([128, 124, 118], np.uint8)
            larga[:, 120:120 + img0.shape[1]] = img0
            deitada = Image.fromarray(larga).rotate(90, expand=True)  # os pixels como o sensor grava
            exif = Image.Exif()
            exif[0x0112] = 6  # "gire 90° no sentido do relógio para ver"
            deitada.save(os.path.join(pasta, "fotos", "rosto_0.jpg"), quality=95, exif=exif)
            tempos = json.load(open(os.path.join(pasta, "tempos.json"), encoding="utf-8"))
            tempos["fotos"][0].update({"arquivo": "fotos/rosto_0.jpg", "largura": deitada.width, "altura": deitada.height})
            with open(os.path.join(pasta, "tempos.json"), "w", encoding="utf-8") as fh:
                json.dump(tempos, fh)
            s = SS.Sessao(pasta)
            info, img = s.fotos_rosto()[0]
            self.assertEqual(img.shape[:2], (1280, 960))  # de pé de novo
            self.assertEqual(info["_exif"], 6)
            rel = {}
            v = PL._vista_da_foto(s, info, img, rel)
        self.assertEqual(rel["fotos/rosto_0.jpg"]["modo"], "centro")
        R = SY.esqueleto_sintetico()
        P = np.array([[x, y, 0.08] for x in (-0.05, 0.0, 0.05) for y in (1.52, 1.58, 1.64)]) - R[0]
        np.testing.assert_allclose(SS.projetar(v, P) - (120.0, 0.0), SS.projetar(v0, P), atol=0.05)
        # o rosto da foto girada e cortada é o mesmo (o JPEG muda um pouco as cores)
        xy = SS.projetar(v, P).astype(int)
        self.assertLess(np.abs(img[xy[:, 1], xy[:, 0]].astype(int) - img0[xy[:, 1], xy[:, 0] - 120].astype(int)).mean(), 12)


class GlbTests(unittest.TestCase):
    def test_glb_com_skin_textura_e_clipes(self):
        R = SY.esqueleto_sintetico()
        partes, m = MB.malha_base(R)
        tempos = np.arange(0, 2.0, 1 / 15)
        quadros = np.stack([SY.andar(R, t) - SY.andar(R, t)[0] for t in tempos])
        c = AN.clipe("andar", R, tempos, quadros, True)
        self.assertEqual(len(c["tempos"]), round(tempos[-1] * 30) + 1)  # reamostrado a 30 quadros por segundo
        # o laço: o fim emendado no começo
        self.assertLess(np.abs(np.abs(np.sum(c["rotacoes"][-1] * c["rotacoes"][0], axis=1)) - 1).max(), 0.02)
        from PIL import Image
        import io
        b = io.BytesIO()
        Image.new("RGB", (8, 8), (200, 100, 50)).save(b, "PNG")
        with tempfile.TemporaryDirectory() as tmp:
            arq = os.path.join(tmp, "p.glb")
            GL.gravar(arq, m.v, m.f, m.uv, m.ossos, m.pesos, R, b.getvalue(), [c])
            js, binario = GL.ler(arq)
        self.assertEqual(len(js["skins"][0]["joints"]), 25)
        self.assertEqual([n["name"] for n in js["nodes"][:25]], [o[0] for o in E.OSSOS])
        self.assertEqual(js["animations"][0]["name"], "andar")
        self.assertEqual(len(js["animations"][0]["channels"]), 26)
        prim = js["meshes"][0]["primitives"][0]
        acc = js["accessors"][prim["attributes"]["POSITION"]]
        self.assertEqual(acc["count"], len(m.v))
        self.assertEqual(js["accessors"][prim["indices"]]["count"], 3 * len(m.f))
        self.assertIn("baseColorTexture", js["materials"][0]["pbrMetallicRoughness"])
        self.assertEqual(js["buffers"][0]["byteLength"], len(binario))


class PipelineTests(unittest.TestCase):
    def test_sessao_sintetica_vira_personagem_glb(self):
        with tempfile.TemporaryDirectory() as tmp:
            pasta = os.path.join(tmp, "s")
            SY.gerar(pasta, vistas=16)
            saida = os.path.join(tmp, "out", "personagem.glb")
            rel = PL.gerar(pasta, saida, blender=False, lado=128)
            self.assertTrue(os.path.isfile(saida))
            self.assertTrue(os.path.isfile(os.path.join(tmp, "out", "personagem_textura.png")))
            self.assertLessEqual(rel["triangulos"], 2500)
            self.assertEqual([c["nome"] for c in rel["clipes"]], ["parado", "andar"])
            self.assertGreater(rel.get("texels_acessorio", 0), 0)  # o fone apagado da textura
            self.assertGreater(rel.get("texels_da_foto", 0), 0)    # o rosto pela foto do close
            grade = json.load(open(os.path.join(tmp, "out", "personagem_grade.json"), encoding="utf-8"))
            self.assertEqual(len(grade), 4)
            self.assertGreater(grade[0]["na_grade"], 30)
            js, b = GL.ler(saida)
            self.assertEqual(len(js["animations"]), 2)
            # DT-136: as 3 expressões do close viram alvos de morph; o sintético mexe a pele de um jeito conhecido
            # (sintetico.expressao_verdadeira) e o morph tem de ir para o mesmo lado, sem mexer o que não andou
            self.assertEqual([x["nome"] for x in rel["morphs"]], ["sorriso", "boca_aberta", "franzido"])
            prim = js["meshes"][0]["primitives"][0]
            self.assertEqual(js["meshes"][0]["extras"]["targetNames"], ["sorriso", "boca_aberta", "franzido"])
            v = _acessor(js, b, prim["attributes"]["POSITION"]).astype(float)
            R = SY.esqueleto_sintetico()
            cab = v[:, 1] > R[3][1] + 0.03
            for nome, alvo in zip(["sorriso", "boca_aberta", "franzido"], prim["targets"]):
                d = _acessor(js, b, alvo["POSITION"]).astype(float)
                verd = SY.expressao_verdadeira(nome, v, R)
                anda = cab & (np.linalg.norm(verd, axis=1) > 0.0015)
                parado = cab & (v[:, 2] > 0.04) & (np.linalg.norm(verd, axis=1) < 0.0002)
                fracao = float(np.mean(np.sum(d[anda] * verd[anda], axis=1) / np.sum(verd[anda] ** 2, axis=1)))
                self.assertTrue(0.3 < fracao < 2.0, f"{nome}: o morph levou {fracao:.2f} do movimento verdadeiro")
                self.assertLess(np.linalg.norm(d[parado], axis=1).mean(), 0.0005, nome)
                self.assertEqual(np.abs(d[v[:, 1] < R[3][1] - 0.03]).max(), 0.0, nome)  # só a cabeça (o corpo não anda)


class DitadoTests(unittest.TestCase):
    """As mesmas frases do teste do app (CapturaNovaTest.kt): a cópia em Python do DiretorVoz dá o mesmo ai_manifest."""

    def test_numeros_por_extenso(self):
        self.assertEqual(DT.algarismos("IA, gere quatrocentos polígonos"), "ia gere 400 poligonos")
        self.assertEqual(DT.algarismos("cento e dez BPM, loop de quarenta e cinco segundos"), "110 bpm loop de 45 segundos")
        self.assertEqual(DT.algarismos("de uma espada com dois mil e quinhentos faces"), "de uma espada com 2500 faces")
        self.assertEqual(DT.algarismos("vinte e um"), "21")
        # o jeito do Whisper (achado no teste com o Whisper small): algarismos com "e" e o "x" colado
        self.assertEqual(DT.algarismos("em 250 e 6x250 e 6 aplicada"), "em 256 x 256 aplicada")
        self.assertEqual(DT.pedidos("IA gere textura de armadura em 250 e 6x250 e 6 aplicada sobre o meu tronco")[0]["lado"], 256)

    def test_manifesto_igual_ao_do_app(self):
        m = DT.manifesto([
            "IA, gere asset 3D de uma espada medieval low-poly com quatrocentos polígonos e acoplamento no nó quinze",
            "IA, gere música tema de suspense industrial em cento e dez BPM, loop de quarenta e cinco segundos",
            "IA, gere som de passos metálicos e som de impacto grave",
            "IA, gere textura de armadura desgastada em 256 por 256 aplicada sobre o meu tronco",
            "encerrar sessão e compilar pacote",
        ])
        self.assertTrue(m["encerrar"])
        p = m["pedidos"]
        self.assertEqual([x["tipo"] for x in p], ["objeto3d", "musica", "som", "som", "textura"])
        self.assertEqual((p[0]["poligonos"], p[0]["no"]), (400, 15))
        self.assertTrue(p[0]["descricao"].startswith("espada medieval"), p[0]["descricao"])
        self.assertEqual((p[1]["bpm"], p[1]["segundos"]), (110, 45))
        self.assertEqual([p[2]["descricao"], p[3]["descricao"]], ["passos metalicos", "impacto grave"])
        self.assertEqual((p[4]["lado"], p[4]["parte"], p[4]["no"]), (256, "tronco", 2))

    def test_frases_do_texto_corrido_do_whisper(self):
        f = DT.frases("IA, gere som de trovão. IA, gere textura de pedra 128 por 128 e encerrar sessão")
        self.assertEqual(f[0], "IA, gere som de trovão")
        self.assertTrue(f[1].startswith("IA, gere textura de pedra"))
        self.assertTrue(DT.manifesto(f)["encerrar"])

    def test_sem_whisper_avisa(self):
        from unittest import mock
        with tempfile.TemporaryDirectory() as tmp, mock.patch.object(DT, "modelo_whisper", return_value=None):
            open(os.path.join(tmp, "ditado.wav"), "wb").write(b"RIFF")
            with self.assertRaisesRegex(ValueError, "falta o Whisper"):
                DT.processar(tmp)


@unittest.skipUnless(TX.achar_blender(), "o Blender não está instalado")
class BlenderTests(unittest.TestCase):
    def test_oclusao_assada_no_blender(self):
        R = SY.esqueleto_sintetico()
        partes, m = MB.malha_base(R)
        with tempfile.TemporaryDirectory() as tmp:
            ao = TX.oclusao_blender(m, 128, tmp)
        self.assertEqual(ao.shape, (128, 128))
        tm = TX.mapa_texels(m, 128)
        v = ao[tm["ys"], tm["xs"]]
        # a mão, solta no ar, quase sem oclusão; o tronco (com os braços e as pernas em volta) mais escuro
        mao = v[tm["parte"] == [p.nome for p in partes].index("mao_esquerdo")].mean()
        tronco = v[tm["parte"] == 0].mean()
        self.assertGreater(mao, 0.85)
        self.assertLess(tronco, mao)


if __name__ == "__main__":
    unittest.main()
