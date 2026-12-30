"""Os testes das ferramentas do porte do HL2 (sem os arquivos da Valve: os dados são feitos aqui).

Rodar: python -m unittest discover -s tools/hl2/testes -t .
Os testes com os arquivos reais (marcados "real") só rodam quando o <LOCAL_PORT_DIR> existe e dizem quando foram pulados.
"""
from __future__ import annotations

import math
import struct
import unittest
from pathlib import Path

from tools.hl2 import bsp, config, eixos, morton
from tools.hl2.texturas import ler_vmt


class TesteMorton(unittest.TestCase):
    def test_indices_conhecidos(self):
        # 4x4: (1,0)->1, (0,1)->2, (1,1)->3, (2,0)->4, (3,3)->15
        for (x, y), esperado in {(1, 0): 1, (0, 1): 2, (1, 1): 3, (2, 0): 4, (3, 3): 15}.items():
            self.assertEqual(morton.indice(x, y, 4, 4), esperado)

    def test_retangulo_mais_largo(self):
        # 8x4 (como a página de luz de 256x128): o bit que sobra de x vai acima dos intercalados
        self.assertEqual(morton.indice(4, 0, 8, 4), 16)
        indices = {morton.indice(x, y, 8, 4) for y in range(4) for x in range(8)}
        self.assertEqual(indices, set(range(32)))

    def test_ida_e_volta(self):
        dados = bytes(range(256)) * 128  # 256x128, 1 byte por pixel
        self.assertEqual(morton.desfazer(morton.fazer(dados, 256, 128), 256, 128), dados)

    def test_dados_curtos(self):
        with self.assertRaises(ValueError):
            morton.desfazer(b"\0" * 10, 4, 4)


class TesteEixos(unittest.TestCase):
    def test_rotacao_sem_espelho(self):
        self.assertEqual(eixos.determinante(), 1.0)
        self.assertEqual(eixos.triangulo(0, 1, 2), (0, 1, 2))

    def test_altura_vira_y(self):
        # 72 polegadas para cima no Source = 1,8288 m de Y no porte
        x, y, z = eixos.ponto(0, 0, 72)
        self.assertAlmostEqual(y, 1.8288)
        self.assertEqual((x, z), (0.0, 0.0))

    def test_esquerda_vira_z_negativo(self):
        self.assertEqual(eixos.direcao(0, 1, 0), (0, 0, -1))


class TesteVmt(unittest.TestCase):
    def test_lightmappedgeneric(self):
        shader, chaves = ler_vmt('"LightmappedGeneric"\n{\n "$basetexture" "Concrete/ConcreteFloor001a" // chão\n "$surfaceprop" "concrete"\n}')
        self.assertEqual(shader, "lightmappedgeneric")
        self.assertEqual(chaves["$basetexture"], "Concrete/ConcreteFloor001a")

    def test_valor_sem_aspas(self):
        _, chaves = ler_vmt('"LightmappedGeneric"\n{\n\t"$basetexture" "Vehicle/metaltrainglass001a"\n\t"$translucent" 1\n}')
        self.assertEqual(chaves["$translucent"], "1")
        self.assertEqual(chaves["$basetexture"], "Vehicle/metaltrainglass001a")

    def test_patch(self):
        shader, chaves = ler_vmt('"patch"\n{\n "include" "materials/metal/metalwall001a.vmt"\n "replace" { "$envmap" "maps/x/c0" }\n}')
        self.assertEqual(shader, "patch")
        self.assertEqual(chaves["include"], "materials/metal/metalwall001a.vmt")


def _bsp_minimo(versao: int = 19) -> bytes:
    """Um BSP com o cabeçalho, 3 vértices e 2 nomes de material, montado aqui."""
    cab = bytearray(8 + 64 * 16 + 4)
    dados = bytearray()
    lumps = {}

    def por(i: int, b: bytes) -> None:
        lumps[i] = (len(cab) + len(dados), len(b))
        dados.extend(b)

    por(bsp.VERTICES, struct.pack("<9f", 0, 0, 0, 1, 0, 0, 0, 1, 0))
    texto = b"BRICK/WALL\0CONCRETE/FLOOR\0"
    por(bsp.TEXDATA_TEXTO, texto)
    por(bsp.TEXDATA_TABELA, struct.pack("<ii", 0, 11))
    cab[0:8] = b"VBSP" + struct.pack("<i", versao)
    for i, (o, t) in lumps.items():
        struct.pack_into("<iiii", cab, 8 + i * 16, o, t, 0, 0)
    return bytes(cab + dados)


class TesteBsp(unittest.TestCase):
    def test_minimo(self):
        b = bsp.Bsp(_bsp_minimo(), "teste")
        self.assertEqual(b.materiais(), ["brick/wall", "concrete/floor"])
        self.assertEqual(len(b.vertices()), 3)
        self.assertEqual(b.medidas()["vertices"], 3)

    def test_recusa_outra_versao(self):
        with self.assertRaises(ValueError):
            bsp.Bsp(_bsp_minimo(20), "teste")

    def test_recusa_assinatura(self):
        with self.assertRaises(ValueError):
            bsp.Bsp(b"XXXX" + _bsp_minimo()[4:], "teste")


def _vtx_minimo(flags_tira: int = 0x01) -> bytes:
    """Um .xbox.vtx com 1 parte, 1 modelo, 1 LOD, 1 malha, 1 grupo e 1 tira de 3 índices, montado pelo layout medido."""
    d = bytearray(0x30)
    struct.pack_into("<iiHHiI", d, 0, 7, 24, 47, 9, 3, 0x1234)
    pack = lambda n, off: n | (off << 8)
    struct.pack_into("<I", d, 0x14, pack(1, 0x20))  # 1 LOD (lista de materiais em 0x20)
    struct.pack_into("<I", d, 0x18, pack(1, 0x20))  # 1 parte em 0x20
    struct.pack_into("<I", d, 0x20, pack(1, 4))     # parte: 1 modelo em 0x24
    struct.pack_into("<I", d, 0x24, pack(1, 4))     # modelo: 1 LOD em 0x28
    struct.pack_into("<If", d, 0x28, pack(1, 8), 0.0)  # LOD: 1 malha em 0x30
    malha = struct.pack("<iiB", 1, 9, 0)            # 1 grupo logo depois dos 9 bytes
    o_v, o_i = 19, 19 + 27
    o_t = o_i + 6
    grupo = struct.pack("<HIHIHIB", 3, o_v, 3, o_i, 1, o_t, 0)
    verts = b"".join(struct.pack("<3BBH3B", 0, 1, 2, 1, vid, 0, 0, 0) for vid in (10, 11, 12))
    indices = struct.pack("<3H", 0, 1, 2)
    tira = struct.pack("<HIHIBB", 3, 0, 3, 0, 1, flags_tira)
    return bytes(d + malha + grupo + verts + indices + tira)


class TesteVtxXbox(unittest.TestCase):
    def test_lista_minima(self):
        from tools.hl2 import mdl
        n, malhas = mdl.ler_vtx(_vtx_minimo())
        self.assertEqual(n, 1)
        self.assertEqual(len(malhas), 1)
        self.assertEqual(malhas[0].triangulos, [(10, 11, 12)])

    def test_tira_desconhecida_e_erro(self):
        from tools.hl2 import mdl
        with self.assertRaises(ValueError):
            mdl.ler_vtx(_vtx_minimo(flags_tira=0x00))


class TesteLuzPorVertice(unittest.TestCase):
    def test_amostra_bilinear_e_borda(self):
        from tools.hl2 import luz
        bloco = [[(0, 0, 0), (200, 200, 200)]]
        self.assertEqual(luz.amostra(bloco, 0.5, 0), (100, 100, 100))
        self.assertEqual(luz.amostra(bloco, 5, -3), (200, 200, 200))

    def test_ganho_de_cor_preso_em_255(self):
        from tools.hl2 import luz
        self.assertEqual(luz.com_ganho((128, 128, 128), (0.839, 1.048, 1.174)), (107, 134, 150))
        self.assertEqual(luz.com_ganho((250, 250, 250), (1.0, 1.0, 1.174)), (250, 250, 255))

    def test_luz_lisa_nao_corta(self):
        from tools.hl2 import luz
        bloco = [[(10 * x, 10 * x, 10 * x) for x in range(9)] for _ in range(9)]  # degradê: o bilinear acerta
        self.assertEqual(luz.folhas(bloco, 1), [(0, 0, 8, 8)])

    def test_sombra_corta_e_cobre_a_face(self):
        from tools.hl2 import luz
        bloco = [[(255, 255, 255) if x < 4 else (0, 0, 0) for x in range(9)] for _ in range(9)]
        pts = [(0, 0, 0), (8, 0, 0), (8, 8, 0), (0, 8, 0)]
        uvs = [(p[0], p[1]) for p in pts]
        partes = luz.pedacos(pts, uvs, bloco, 16)
        self.assertGreater(len(partes), 1)

        def area(pp):
            return abs(sum(pp[i][0] * pp[i - 1][1] - pp[i - 1][0] * pp[i][1] for i in range(len(pp)))) / 2

        # os pedaços cobrem a face inteira, sem sobra nem buraco
        self.assertAlmostEqual(sum(area(pp) for pp, _ in partes), 64.0)
        # e a cor de cada vértice é a da luz naquele ponto
        for pp, cores in partes:
            for p, c in zip(pp, cores):
                self.assertEqual(c, luz.amostra(bloco, p[0], p[1]))


MODELOS_REAIS = config.ARQUIVOS / "zip0_xbox" / "models"


@unittest.skipUnless((MODELOS_REAIS / "police.xbox.vtx").exists(), "real: os modelos extraídos não estão nesta máquina")
class TesteRealPolicial(unittest.TestCase):
    def test_lods_e_vertices_fecham(self):
        from tools.hl2 import mdl
        _, malhas = mdl.ler_vtx((MODELOS_REAIS / "police.xbox.vtx").read_bytes())
        corpo = {m.lod: len(m.triangulos) for m in malhas if m.parte == 0 and m.modelo == 0}
        self.assertEqual(corpo, {0: 3232, 1: 3232, 2: 2536, 3: 1652, 4: 948, 5: 284, 6: 662})
        maior = lambda p, mo: max(max(t) for m in malhas if m.parte == p and m.modelo == mo and m.lod == 0 for t in m.triangulos)
        vvd = mdl.Vvd.ler((MODELOS_REAIS / "police.vvd").read_bytes())
        # os vértices do corpo e os do acessório (a parte 1, modelo 1) somam exatamente o LOD 0 do .vvd
        self.assertEqual((maior(0, 0) + 1) + (maior(1, 1) + 1), vvd.vertices_por_lod[0])


class TesteReflexo(unittest.TestCase):
    def test_bloco_dxt1_de_uma_cor(self):
        from tools.hl2 import reflexo
        # c0 = c1 = vermelho puro (0xF800), todos os índices 0: o bloco inteiro é vermelho
        r, g, b = reflexo.media_dxt1(struct.pack("<HHI", 0xF800, 0xF800, 0))
        self.assertEqual((r, g, b), (1.0, 0.0, 0.0))

    def test_bloco_dxt1_com_preto(self):
        from tools.hl2 import reflexo
        # c0 <= c1: o índice 3 é preto; metade branco (índice 0), metade preto
        idx = sum(3 << (2 * i) for i in range(8))
        r, _, _ = reflexo.media_dxt1(struct.pack("<HHI", 0xFFFF, 0xFFFF, idx))
        self.assertAlmostEqual(r, 0.5)

    def test_tint_nas_duas_formas(self):
        from tools.hl2 import reflexo
        self.assertEqual(reflexo._tint("[ .86 .86 .86 ]"), (0.86, 0.86, 0.86))
        self.assertEqual(reflexo._tint("{255 0 0}"), (1.0, 0.0, 0.0))


class TesteCeu(unittest.TestCase):
    def test_faces_do_ceu_de_pe_e_vistas_de_dentro(self):
        # em cada face a esquerda da imagem é o alto x a direção (a imagem vista de dentro, sem espelho)
        from tools.hl2 import ceu
        for suf, (d, cima, esq) in ceu.FACES.items():
            cruz = (cima[1] * d[2] - cima[2] * d[1], cima[2] * d[0] - cima[0] * d[2], cima[0] * d[1] - cima[1] * d[0])
            self.assertEqual(cruz, esq, suf)
        self.assertEqual(ceu.FACES["rt"][0], (1, 0, 0))  # o sol do sky_day01_01 na rt (+X)


class TesteAnimacaoRle(unittest.TestCase):
    def test_rle_do_source(self):
        # 2 válidos de 4 quadros (10, 20; os quadros 2 e 3 repetem o último), depois 1 válido de 2 (30)
        from tools.hl2 import animacao
        dados = bytes([2, 4]) + struct.pack("<hh", 10, 20) + bytes([1, 2]) + struct.pack("<h", 30)
        self.assertEqual([animacao._valor(dados, 0, q) for q in range(6)], [10, 20, 20, 20, 30, 30])

    def test_angulo_zero_e_identidade(self):
        from tools.hl2 import animacao
        self.assertEqual(animacao.angulo_para_quaternion(0, 0, 0), (0.0, 0.0, 0.0, 1.0))


class TesteVozes(unittest.TestCase):
    def test_scripts_de_som_com_rndwave(self):
        import tempfile
        from tools.hl2 import vozes
        with tempfile.TemporaryDirectory() as tmp:
            texto = "\n".join(['"Teste.Um"', "{", ' "wave" "*vo/a.wav" // comentário', "}", '"Teste.Dois"', "{",
                               ' "rndwave"', " {", '  "wave" "b1.wav"', '  "wave" "b2.wav"', " }", "}", ""])
            Path(tmp, "a.txt").write_text(texto, encoding="latin-1")
            s = vozes.scripts_de_som(Path(tmp))
        self.assertEqual(s, {"teste.um": ["*vo/a.wav"], "teste.dois": ["b1.wav", "b2.wav"]})


class TestePropsMatriz(unittest.TestCase):
    def test_guinada_de_90_leva_x_para_y(self):
        from tools.hl2 import props
        m = props.matriz(0, 90, 0)
        p = props.aplicar(m, (10, 20, 30), (1, 0, 0))
        self.assertAlmostEqual(p[0], 10); self.assertAlmostEqual(p[1], 21); self.assertAlmostEqual(p[2], 30)

    def test_arfagem_positiva_aponta_para_baixo(self):
        # no Source a arfagem positiva olha para baixo (o -sp do AngleMatrix)
        from tools.hl2 import props
        p = props.aplicar(props.matriz(90, 0, 0), (0, 0, 0), (1, 0, 0))
        self.assertAlmostEqual(p[2], -1)


@unittest.skipUnless((config.ARQUIVOS / "disco" / "maps" / "d1_trainstation_01.bsp").exists(), "real: o mapa extraído não está nesta máquina")
class TesteRealLuminarias(unittest.TestCase):
    def test_colisao_do_patio(self):
        # os sólidos que barram o jogador no pátio, com o trem do jogador inteiro (a origem dele somada aos planos)
        from tools.hl2 import colisao
        r = colisao.exportar("d1_trainstation_01", {10})
        self.assertEqual((r["solidos"], r["caixas"], r["convexos_com_planos"]), (1297, 953, 344))
        self.assertEqual(r["por_dono"]["intro_train_2"], 76)
        self.assertNotIn("func_illusionary", r["por_dono"])

    def test_porte_acha_todas_as_areas(self):
        from tools.hl2 import porte
        self.assertEqual(porte.todas_as_areas("d1_trainstation_01"), set(range(1, 15)))

    def test_trajeto_do_trem_do_jogador(self):
        # o trem do jogador é o intro_train_2: 15 pontos, 33 filhos presos nele, o caminho todo na área 10
        from tools.hl2 import trajeto
        r = trajeto.montar("d1_trainstation_01", "intro_train_2")
        self.assertEqual(len(r["pontos"]), 15)
        self.assertEqual(len(r["filhos"]), 33)
        self.assertEqual(r["areas_no_caminho"], [10])
        self.assertAlmostEqual(r["comprimento_m"], 117.943, places=2)
        self.assertEqual(sum(1 for f in r["filhos"] if f["modelo"] and "traincar_seats001" in f["modelo"]), 9)

    def test_luminarias_presas_no_teto_entram(self):
        # a origem das 4 luminárias do vagão (z = 150) cai no sólido do teto; a procura 16 polegadas abaixo acha a área 14
        from tools.hl2 import props
        b = bsp.Bsp.abrir(config.ARQUIVOS / "disco" / "maps" / "d1_trainstation_01.bsp")
        domos = [p for p in props.props_do_mapa(b, {14}) if "light_domelight02_on" in p["modelo"]]
        self.assertEqual(len(domos), 4)
        luzes = props.luzes_do_mapa(b, {14})
        self.assertEqual(sum(1 for l in luzes if l["brilho"] == 450.0), 4)


@unittest.skipUnless((MODELOS_REAIS / "props_trainstation" / "train001.mdl").exists(), "real: os modelos extraídos não estão nesta máquina")
class TesteRealMdlXbox(unittest.TestCase):
    def test_bancos_do_vagao(self):
        from tools.hl2 import mdl
        m = mdl.ler_mdl((MODELOS_REAIS / "props_trainstation" / "traincar_seats001.mdl").read_bytes())
        self.assertEqual(m.texturas, ["Traincar_seats001"])
        self.assertEqual(m.pastas, ["models\\props_trainstation/"])
        self.assertEqual([(x.material, x.vertices, x.deslocamento) for x in m.partes[0][0].malhas], [(0, 427, 0)])

    def test_trem_com_duas_malhas(self):
        from tools.hl2 import mdl
        m = mdl.ler_mdl((MODELOS_REAIS / "props_trainstation" / "train001.mdl").read_bytes())
        self.assertEqual(m.texturas, ["train001", "train001_glass"])
        self.assertEqual([(x.material, x.vertices, x.deslocamento) for x in m.partes[0][0].malhas], [(0, 2724, 0), (1, 67, 2724)])

    def test_policial_com_o_acessorio(self):
        from tools.hl2 import mdl
        m = mdl.ler_mdl((MODELOS_REAIS / "police.mdl").read_bytes())
        self.assertEqual(m.texturas, ["metrocop_sheet", "manhack_sheet"])
        # a parte 1 tem o modelo vazio (o padrão) e o manhack, que começa depois dos 3.522 vértices do corpo
        self.assertEqual(m.partes[1][0].malhas, [])
        self.assertEqual(m.partes[1][1].base, 3522)

    def test_frente_do_obj_para_fora(self):
        # o Source dá a frente no sentido horário; o OBJ escrito pelo converter tem de ter a frente anti-horária para fora
        import tempfile
        from tools.hl2 import mdl
        with tempfile.TemporaryDirectory() as tmp:
            mdl.converter("props_trainstation/traincar_rack001", saida=Path(tmp))
            vs, fs = [], []
            for linha in (Path(tmp) / "lod0.obj").read_text(encoding="utf-8").splitlines():
                p = linha.split()
                if p and p[0] == "v":
                    vs.append(tuple(float(x) for x in p[1:4]))
                elif p and p[0] == "f":
                    fs.append([int(x.split("/")[0]) - 1 for x in p[1:4]])
        centro = [sum(v[i] for v in vs) / len(vs) for i in range(3)]
        fora = 0
        for a, b, c in fs:
            u = [vs[b][i] - vs[a][i] for i in range(3)]; w = [vs[c][i] - vs[a][i] for i in range(3)]
            n = (u[1] * w[2] - u[2] * w[1], u[2] * w[0] - u[0] * w[2], u[0] * w[1] - u[1] * w[0])
            m = [(vs[a][i] + vs[b][i] + vs[c][i]) / 3 - centro[i] for i in range(3)]
            fora += sum(n[i] * m[i] for i in range(3)) > 0
        self.assertGreater(fora, len(fs) * 0.6)

    def test_esqueleto_fecha_com_a_pose_para_osso(self):
        # a posição de cada osso pela cadeia dos pais é a inversa da matriz pose-para-osso do próprio arquivo
        from tools.hl2 import mdl
        ossos = mdl.ler_ossos((MODELOS_REAIS / "police.mdl").read_bytes())
        self.assertEqual(len(ossos), 57)
        self.assertEqual(ossos[0].nome, "ValveBiped.Bip01_Pelvis")
        self.assertEqual(ossos[1].pai, 0)
        for o, p in zip(ossos, mdl.posicoes_no_modelo(ossos)):
            m = o.pose_para_osso
            r = ((m[0], m[1], m[2]), (m[4], m[5], m[6]), (m[8], m[9], m[10]))
            t = (m[3], m[7], m[11])
            inv = [-sum(r[k][i] * t[k] for k in range(3)) for i in range(3)]
            for i in range(3):
                self.assertAlmostEqual(inv[i], p[i], places=2)

    def test_dedos_juntos_cabem_na_vu1(self):
        from tools.hl2 import mdl
        r = mdl.ossos_da_malha("police", ["Finger"])
        self.assertEqual((r["usados"], r["usados_depois_de_juntar"]), (41, 23))

    def test_legendas_do_xbox(self):
        from tools.hl2 import vozes
        caps = vozes.legendas(config.ARQUIVOS / "zip0_xbox" / "resource" / "closecaption_english.dat")
        self.assertEqual(len(caps), 3821)
        self.assertIn("Welcome to City 17", caps[vozes._crc("breencast.br_welcome01")])

    def test_policial_posado_pelo_andar_fica_inteiro(self):
        # o skin com as regras da VU1 (os dedos juntos, 2 ossos por vértice): o policial fica de pé, no chão, inteiro
        from tools.hl2 import skin
        r = skin.posar("police", "police_animations", "a_WalkN", 8, 0, ["Finger"], 2)
        pts = [p for tris in r["tris"].values() for t in tris for p, _ in t]
        self.assertEqual(len(pts), 3232 * 3)
        zs = [p[2] for p in pts]
        self.assertGreater(min(zs), -6)
        self.assertLess(min(zs), 6)
        self.assertGreater(max(zs), 66)
        self.assertLess(max(zs), 78)
        self.assertLess(max(abs(p[1]) for p in pts), 30)

    def test_todas_as_animacoes_do_policial(self):
        from tools.hl2 import animacao
        m, a, ossos, anims = animacao.carregar("police_animations")
        self.assertEqual(len(anims), 268)
        for x in anims:
            animacao.pose(m, a, x, 0, ossos)

    def test_o_andar_alterna_os_pes(self):
        # no a_WalkN o pé esquerdo vai à frente do direito no quadro 8 e fica atrás no quadro 24
        from tools.hl2 import animacao, mdl
        m, a, ossos, anims = animacao.carregar("police_animations")
        w = next(x for x in anims if x.nome == "a_WalkN")
        self.assertEqual((w.quadros, w.flags & animacao.REPETE), (31, 1))
        idx = {o.nome: k for k, o in enumerate(ossos)}

        def pes(q):
            p = animacao.pose(m, a, w, q, ossos)
            rot, pos = [], []
            for o, (t, qq) in zip(ossos, p):
                r = mdl._mat_quat(qq)
                if o.pai < 0:
                    rot.append(r); pos.append(t); continue
                rp, pp = rot[o.pai], pos[o.pai]
                rot.append(tuple(tuple(sum(rp[i][k] * r[k][j] for k in range(3)) for j in range(3)) for i in range(3)))
                pos.append(tuple(pp[i] + sum(rp[i][k] * t[k] for k in range(3)) for i in range(3)))
            return pos[idx["ValveBiped.Bip01_L_Foot"]][0], pos[idx["ValveBiped.Bip01_R_Foot"]][0]

        e8, d8 = pes(8)
        e24, d24 = pes(24)
        self.assertGreater(e8, d8)
        self.assertLess(e24, d24)

    def test_grupos_em_16_bits(self):
        # o traincar_rack001 tem 2 no u16 depois dos grupos: lido como int dava 131.073 grupos
        from tools.hl2 import mdl
        _, malhas = mdl.ler_vtx((MODELOS_REAIS / "props_trainstation" / "traincar_rack001.xbox.vtx").read_bytes())
        # 226 vértices e 498 índices: 166 triângulos (medido em 20/11; os 9 do vagão somam 1.494)
        self.assertEqual(sum(len(x.triangulos) for x in malhas if x.lod == 0), 166)


MAPA_REAL = config.ARQUIVOS / "disco" / "maps" / "d1_trainstation_01.bsp"


@unittest.skipUnless(MAPA_REAL.exists(), "real: o mapa extraído não está nesta máquina")
class TesteRealEstacao(unittest.TestCase):
    def test_medidas_da_estacao(self):
        m = bsp.Bsp.abrir(MAPA_REAL).medidas()
        self.assertEqual((m["faces"], m["vertices"], m["materiais"]), (6160, 12500, 338))
        self.assertEqual((m["paginas_de_luz"], m["info_paginas_de_luz"]), (13, 5560))
        self.assertEqual(m["lump8_luz_pc_bytes"], 0)

    def test_inicio_do_jogador_e_as_areas(self):
        from tools.hl2 import mapa
        b = bsp.Bsp.abrir(MAPA_REAL)
        self.assertEqual(mapa.area_inicial(b), 10)
        self.assertEqual(len(b.props_estaticos_lista()), 270)
        self.assertEqual(len(b.folhas()), 4319)

    def test_frente_da_face_pela_normal_do_plano(self):
        # medido: os vértices giram no sentido horário em volta da normal do plano em todas as faces do mundo, qualquer
        # que seja o "lado" (a frente é a normal do plano; o mapa.py inverte para o anti-horário do OBJ, e o vagão aparece
        # inteiro com o recorte ligado só por essa regra)
        b = bsp.Bsp.abrir(MAPA_REAL)
        faces, v, ar, se, pl = b.faces(), b.vertices(), b.arestas(), b.surfedges(), b.planos()
        contra = total = 0
        for fc in faces[:b.modelos()[0]["n_faces"]]:
            pts = [v[ar[e][0] if e >= 0 else ar[-e][1]] for e in (se[k] for k in range(fc["prim_aresta"], fc["prim_aresta"] + fc["n_arestas"]))]
            soma = [0.0, 0.0, 0.0]
            for i in range(1, len(pts) - 1):
                a = [pts[i][j] - pts[0][j] for j in range(3)]
                c = [pts[i + 1][j] - pts[0][j] for j in range(3)]
                soma = [soma[0] + a[1] * c[2] - a[2] * c[1], soma[1] + a[2] * c[0] - a[0] * c[2], soma[2] + a[0] * c[1] - a[1] * c[0]]
            n = pl[fc["plano"]]
            total += 1
            contra += sum(soma[j] * n[j] for j in range(3)) < 0
        self.assertEqual(total, 4372)
        self.assertEqual(contra, total)

    def test_pacote_embutido_e_xzp(self):
        self.assertEqual(bsp.Bsp.abrir(MAPA_REAL).pacote_embutido()[:4], b"piZx")


@unittest.skipUnless(MAPA_REAL.exists(), "real: o mapa extraído não está nesta máquina")
class TesteOverlays(unittest.TestCase):
    """21/11: os info_overlay do lump 45 (o registro de 352 bytes do PC no Xbox)."""

    def test_estacao_01(self):
        ovs = bsp.Bsp.abrir(MAPA_REAL).overlays()
        self.assertEqual(len(ovs), 28)
        o = ovs[0]
        self.assertEqual(o["faces"], [3243, 3482, 3483])
        self.assertEqual(o["base_u"], (1.0, 0.0, 0.0))  # o U da base no z dos três primeiros cantos
        self.assertEqual(o["normal"], (0.0, 0.0, 1.0))
        self.assertEqual(o["origem"], (-4990.0, -1360.0, -32.0))


@unittest.skipUnless(MAPA_REAL.exists(), "real: o mapa extraído não está nesta máquina")
class TestePassagens(unittest.TestCase):
    """21/11, HL12: as passagens entre os mapas do capítulo 1."""

    def test_capitulo_1(self):
        from tools.hl2 import passagens
        r = passagens.montar(passagens.CAPITULO_1)
        self.assertEqual(r["problemas"], [])
        p = next(x for x in r["passagens"] if x["de"] == "d1_trainstation_01" and x["para"] == "d1_trainstation_02")
        self.assertTrue(p["pelo_toque"])
        self.assertEqual(p["deslocamento"], [-1152.0, 0.0, 0.0])  # o marco em -3104 na 01 e em -4256 na 02
        self.assertTrue(all(x.get("chega_no_livre") for x in r["passagens"] if "deslocamento" in x))
        self.assertTrue(any(x["para"] == "d1_canals_01" and x.get("fora_do_porte") for x in r["passagens"]))
        self.assertEqual(len(r["avisos"]), 1)  # o gatilho de roteiro da 04 com o marco que a 03 não tem (já no original)


@unittest.skipUnless((MODELOS_REAIS / "alyx.xbox.vtx").exists(), "real: os modelos extraídos não estão nesta máquina")
class TestePersonagens(unittest.TestCase):
    """21/11, HL14: o .vtx com duas tiras por grupo e os ossos auxiliares juntados."""

    def test_alyx_duas_tiras(self):
        from tools.hl2 import mdl
        _, s = mdl.malha_com_materiais("alyx", 0, 0)
        self.assertEqual(sum(len(t) for t in s.values()), 5647)

    def test_ossos_dentro_da_vu1(self):
        from tools.hl2 import mdl
        juntar = ["Finger", "Bicep", "Elbow", "Ulna", "Wrist", "Shoulder", "Trapezius", "Latt", "Pectoral"]
        for nome in ("alyx", "kleiner", "breen", "gman"):
            self.assertEqual(mdl.ossos_da_malha(nome, juntar)["usados_depois_de_juntar"], 23, nome)


class TesteCenasXcd(unittest.TestCase):
    """21/11: as cenas do Xbox (scenes/*.xcd, "xvcd")."""

    @staticmethod
    def _fala() -> bytes:
        # um ator, um canal, uma fala de 0,5 a 2,0 s com uma marca de tempo ("oi" em 0,25)
        ev = (b"\x05" + b"oi\0" + struct.pack("<2f", 0.5, 2.0) + b"cena.oi\0" + b"\0" + struct.pack("<I", 0)
              + b"\0\0" + struct.pack("<f", 0.0) + b"\x01" + struct.pack("<H", 1) + b"oi\0" + struct.pack("<f", 0.25)
              + struct.pack("<H", 0) * 3 + b"\0" + struct.pack("<H", 0) + b"\x01" + b"\0" + b"\0")
        canal = b"audio\0" + struct.pack("<H", 1) + ev + b"\x01"
        ator = b"Alyx\0" + struct.pack("<H", 1) + canal + b"\x01"
        return b"xvcd\x01" + struct.pack("<I", 7) + struct.pack("<H", 0) + struct.pack("<H", 1) + ator + bytes(16)

    def test_fala_sintetica(self):
        from tools.hl2 import cenas_xcd
        c = cenas_xcd.ler(self._fala())
        e = c["atores"][0]["canais"][0]["eventos"][0]
        self.assertEqual((e["tipo"], e["param"], e["inicio"], e["fim"]), ("fala", "cena.oi", 0.5, 2.0))
        self.assertEqual(e["marcas_de_tempo"], [("oi", 0.25)])
        self.assertEqual(c["resto_nao_zero"], 0)

    @unittest.skipUnless((config.ARQUIVOS / "zip0_xbox" / "scenes" / "eli_lab" / "al_pickuptoss.xcd").exists(),
                         "real: as cenas extraídas não estão nesta máquina")
    def test_cena_real(self):
        from tools.hl2 import cenas_xcd
        c = cenas_xcd.ler((config.ARQUIVOS / "zip0_xbox" / "scenes" / "eli_lab" / "al_pickuptoss.xcd").read_bytes())
        self.assertEqual([a["nome"] for a in c["atores"]], ["Alyx"])
        canais = {ch["nome"]: ch["eventos"] for ch in c["atores"][0]["canais"]}
        self.assertEqual(canais["audio"][0]["param"], "eli_lab.al_pickuptoss")
        self.assertEqual([e["inicio"] for e in canais["faceTo"]], [3.9521, 0.0196, 7.3782])
        self.assertEqual(c["resto_nao_zero"], 0)


class TesteEmendasDaLuz(unittest.TestCase):
    """21/11: as emendas da luz por vértice (a junção em T dentro da face e entre faces, a diagonal da cunha)."""

    def test_vertice_na_borda_do_pedaco_grande(self):
        from tools.hl2 import luz
        bloco = [[(0, 0, 0)] * 5 for _ in range(5)]
        bloco[0][4] = (200, 200, 200)
        rets = [(0, 0, 4, 4), (0, 0, 2, 2)]
        # o ponto (2, 0) fica na borda de cima do pedaço grande: a mistura dos cantos (0,0) e (4,0)
        self.assertEqual(luz.cor_continua(rets, bloco, 2.0, 0.0), (100, 100, 100))

    def test_juncao_entre_faces(self):
        from tools.hl2 import luz
        n = (0.0, 0.0, 1.0)
        grande = ([(0, 0, 0), (64, 0, 0), (64, 64, 0), (0, 64, 0)], [(0, 0, 0), (200, 200, 200), (200, 200, 200), (0, 0, 0)], n)
        pequena = ([(0, -32, 0), (32, -32, 0), (32, 0, 0), (0, 0, 0)], [(50, 50, 50)] * 4, n)
        luz.soldar([grande, pequena])
        # o (0, 0) é soldado pela média (0 e 50: 25); o canto (32, 0) da pequena cai no meio da aresta de baixo da
        # grande e toma a mistura dos cantos dela (25 e 200: 112)
        self.assertEqual(pequena[1][2], (112, 112, 112))
        self.assertEqual(pequena[1][3], grande[1][0])

    def test_diagonal_das_cores_parecidas(self):
        from tools.hl2 import luz
        pts, uvs = [1, 2, 3, 4], [1, 2, 3, 4]
        cores = [(0, 0, 0), (100, 100, 100), (200, 200, 200), (100, 100, 100)]
        p, _, c = luz.melhor_diagonal(pts, uvs, cores)
        self.assertEqual(p[0], 2)  # a diagonal 1-3 (100 e 100) no lugar da 0-2 (0 e 200)


def _seq_sintetica() -> bytes:
    """Um .mdl mínimo com 2 animações e 1 sequência (100 bytes) misturando as duas pelo parâmetro 0, com 1 evento e 1
    camada, no formato do Xbox decifrado no HL14."""
    d = bytearray(0x400)
    struct.pack_into("<HH", d, 0x48, 2, 1)
    struct.pack_into("<i", d, 0x4C, 0x100)
    struct.pack_into("<i", d, 0x50, 0x200)
    struct.pack_into("<I", d, 0x3C, (0x380 << 8) | 0)      # nenhum osso
    struct.pack_into("<I", d, 0x90, (0x180 << 8) | 1)      # 1 parâmetro de pose
    struct.pack_into("<I", d, 0x88, (0x190 << 8) | 0)      # nenhuma cadeia de IK
    for k, nome in enumerate((b"a_um\0", b"a_dois\0")):
        o = 0x100 + k * 32
        struct.pack_into("<iifii", d, o, -o, 0x300 + k * 16 - o, 30.0, 1, 10)
        d[0x300 + k * 16:0x300 + k * 16 + len(nome)] = nome
    d[0x340:0x346] = b"andar\0"
    struct.pack_into("<iifff", d, 0x180, 0x350 - 0x180, 0, -90.0, 90.0, 0.0)
    d[0x350:0x355] = b"giro\0"
    o = 0x200
    struct.pack_into("<iiii", d, o, -o, 0x340 - o, 0x360 - o, 1)
    d[0x360:0x369] = b"ACT_WALK\0"
    struct.pack_into("<I", d, o + 16, (0x80 << 8) | 1)     # 1 evento em o+0x80
    struct.pack_into("<iiii", d, o + 32, 0x70, 0, 0, -1)    # as animações da mistura em o+0x70, parâmetro 0
    struct.pack_into("<HBB", d, o + 48, 2, 2, 1)
    struct.pack_into("<2h", d, o + 0x70, 0, 1)
    struct.pack_into("<HHHBB", d, o + 60, 0, 0x3266, 0x3266, 5, 5)  # 0,2 s de entrada e de saída
    struct.pack_into("<4B", d, o + 72, 1, 0, 0, 4)
    struct.pack_into("<I", d, o + 76, (0xA0 << 8) | 1)     # 1 camada em o+0xA0
    struct.pack_into("<ii", d, o + 80, 0x0, 0x0)
    struct.pack_into("<fiiii", d, o + 0x80, 0.5, 6004, 0, 0, 0)
    struct.pack_into("<hhiffff", d, o + 0xA0, 0, -1, 64, 0.0, 0.2, 0.8, 1.0)
    return bytes(d)


class TesteSequencias(unittest.TestCase):
    def test_float16(self):
        from tools.hl2.sequencias import meio
        self.assertAlmostEqual(meio(0x3266), 0.2, places=3)
        self.assertEqual(meio(0x3C00), 1.0)
        self.assertEqual(meio(0xC000), -2.0)

    def test_sequencia_sintetica(self):
        from tools.hl2 import sequencias
        s = sequencias.ler_sequencias(_seq_sintetica())[0]
        self.assertEqual((s["nome"], s["atividade"], s["peso"], s["laco"]), ("andar", "ACT_WALK", 1, True))
        self.assertEqual(s["mistura"]["animacoes"], ["a_um", "a_dois"])
        self.assertEqual(s["mistura"]["parametros"], ["giro"])
        self.assertAlmostEqual(s["entrada_s"], 0.2, places=3)
        self.assertEqual(s["eventos"][0]["evento"], 6004)
        self.assertEqual(s["camadas"][0]["sequencia"], "andar")

    @unittest.skipUnless((MODELOS_REAIS / "police_animations.mdl").exists(), "real: os modelos extraídos não estão nesta máquina")
    def test_policial_real(self):
        from tools.hl2 import sequencias
        d = (MODELOS_REAIS / "police_animations.mdl").read_bytes()
        seqs = sequencias.ler_sequencias(d)
        self.assertEqual(len(seqs), 156)
        andar = next(s for s in seqs if s["nome"] == "walk_all")
        self.assertEqual(andar["atividade"], "ACT_WALK")
        self.assertEqual(len(andar["mistura"]["animacoes"]), 9)
        self.assertEqual(andar["mistura"]["parametros"], ["move_yaw"])
        anims = [a.nome for a in __import__("tools.hl2.animacao", fromlist=["x"]).ler_descricoes(d)]
        mov = sequencias.movimento(d, anims.index("a_WalkN"))[0]
        self.assertAlmostEqual(mov["posicao_pol"][0], 57.685, places=2)  # 1,47 m/s a 30 fps em 30 quadros
        ani = (MODELOS_REAIS / "police_animations.ani").read_bytes()
        cad = sequencias.cadeias_ik(d, [o.nome for o in __import__("tools.hl2.mdl", fromlist=["x"]).ler_ossos(d)])
        ik = sequencias.regras_ik(d, ani, anims.index("a_WalkN"), cad)
        self.assertEqual([(r["tipo"], r["cadeia"]) for r in ik[:2]], [("chao", "lfoot"), ("chao", "rfoot")])


class TesteFigurantes(unittest.TestCase):
    def _ossos(self):
        from tools.hl2.mdl import Osso
        ident = (1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0)
        q90 = (0.0, 0.0, math.sin(math.pi / 4), math.cos(math.pi / 4))
        return [Osso("Pelvis", -1, (0, 0, 40), (0, 0, 0, 1), ident), Osso("Spine", 0, (0, 0, 5), q90, ident),
                Osso("Clavicle", 1, (0, 3, 10), q90, ident), Osso("UpperArm", 2, (4, 0, 0), (0, 0, 0, 1), ident)]

    def test_osso_do_meio_some_e_a_pose_fica(self):
        from tools.hl2 import figurantes, skin
        ossos = self._ossos()
        mant, pais = figurantes.esqueleto_reduzido(ossos, ["Clavicle"])
        self.assertEqual([ossos[k].nome for k in mant], ["Pelvis", "Spine", "UpperArm"])
        self.assertEqual(pais, [-1, 0, 1])
        pose = [(o.posicao, o.quaternion) for o in ossos]
        loc = figurantes.poses_locais(ossos, pose, mant, pais)
        from tools.hl2.mdl import Osso
        red = [Osso("x", p, tuple(l[:3]), tuple(l[3:]), ossos[0].pose_para_osso) for l, p in zip(loc, pais)]
        a = skin.matrizes_do_mundo(red, [(o.posicao, o.quaternion) for o in red])
        b = skin.matrizes_do_mundo(ossos, pose)
        for i, k in enumerate(mant):
            for r in range(3):
                for c in range(4):
                    self.assertAlmostEqual(a[i][r][c], b[k][r][c], places=3)

    def test_kv_do_actbusy(self):
        from tools.hl2.figurantes import ler_kv
        kv = ler_kv('// nota\n"ActBusy.txt"\n{\n "drinker_sit_idle"\n {\n  "busy_sequence" "drinker_sit_idle"\n }\n}')
        self.assertEqual(kv["actbusy.txt"]["drinker_sit_idle"]["busy_sequence"], "drinker_sit_idle")

    def test_quem_fala_fica_inteiro(self):
        from tools.hl2.figurantes import classificar
        ents = [{"classname": "npc_citizen", "targetname": "a", "origin": "0 0 0"},
                {"classname": "npc_citizen", "targetname": "b", "origin": "0 0 0"},
                {"classname": "npc_citizen", "targetname": "c", "origin": "0 0 0"},
                {"classname": "logic_choreographed_scene", "SceneFile": "scenes/x.vcd", "target1": "a"},
                {"classname": "scripted_sequence", "m_iszEntity": "b", "m_fMoveTo": "1", "targetname": "ss_b"},
                {"classname": "scripted_sequence", "m_iszEntity": "c", "m_fMoveTo": "4", "m_iszIdle": "sentado", "targetname": "ss_c"}]
        cena = {"atores": [{"nome": "!Target1", "canais": [{"eventos": [{"tipo": "fala"}]}]}]}
        r = {x["nome"]: x for x in classificar(ents, lambda _rel: cena)}
        self.assertTrue(r["a"]["inteiro"])
        self.assertTrue(r["b"]["inteiro"])
        self.assertFalse(r["c"]["inteiro"])
        self.assertEqual(r["c"]["parado"]["targetname"], "ss_c")

    def test_ocupado_com_teleporte_fica_parado(self):
        from tools.hl2.figurantes import classificar
        ents = [{"classname": "npc_citizen", "targetname": "d", "origin": "0 0 0"},
                {"classname": "npc_citizen", "targetname": "e", "origin": "0 0 0"},
                {"classname": "ai_goal_actbusy", "targetname": "g", "actor": "d"},
                {"classname": "ai_goal_actbusy", "targetname": "h", "actor": "e"},
                {"classname": "info_node_hint", "targetname": "banco", "origin": "500 0 0", "hintactivity": "sit"}]
        saidas = ["g,ForceNPCToActBusy,d banco teleport 0,1,-1", "h,ForceNPCToActBusy,e banco 0,1,-1"]
        r = {x["nome"]: x for x in classificar(ents, lambda _rel: None, saidas)}
        self.assertFalse(r["d"]["inteiro"])
        self.assertEqual(r["d"]["parado"]["ocupado"]["targetname"], "banco")
        self.assertTrue(r["e"]["inteiro"])  # sem o teleport e com o ponto a 500 pol: ele anda


class TesteDeslocamentos(unittest.TestCase):
    def test_grade_comeca_no_canto_do_inicio(self):
        from tools.hl2.mapa import grade_do_deslocamento
        base = [(0, 0, 0), (0, 64, 0), (64, 64, 0), (64, 0, 0)]
        disp = {"inicio": (64, 64, 0), "vertice0": 0, "potencia": 2, "face": 0}
        dverts = [((0.0, 0.0, 1.0), float(k), 0.0) for k in range(25)]  # cada vértice sobe o próprio número
        pts, bases = grade_do_deslocamento(base, disp, dverts)
        self.assertEqual(len(pts), 5)
        self.assertEqual(bases[0][0], (64, 64, 0))          # o canto do início
        # os cantos giram para começar no do início: (64,64), (64,0), (0,0), (0,64)
        self.assertEqual(bases[4][0], (64, 0, 0))           # a linha corre do canto 0 ao 1
        self.assertEqual(bases[0][4], (0, 64, 0))           # a coluna corre do canto 0 ao 3
        self.assertEqual(pts[1][2][2], 7.0)                 # o vértice 1 x 5 + 2 do lump 33

    @unittest.skipUnless((config.ARQUIVOS / "disco" / "maps" / "d1_trainstation_05.bsp").exists(), "real: o mapa extraído não está nesta máquina")
    def test_emendas_do_mapa_05(self):
        import itertools
        import math as m
        from tools.hl2.mapa import grade_do_deslocamento
        b = bsp.Bsp.abrir(config.ARQUIVOS / "disco" / "maps" / "d1_trainstation_05.bsp")
        fs, vs, ar, su, dv = b.faces(), b.vertices(), b.arestas(), b.surfedges(), b.vertices_de_deslocamento()
        bordas = []
        for d in b.deslocamentos():
            f = fs[d["face"]]
            base = [vs[ar[su[q]][0] if su[q] >= 0 else ar[-su[q]][1]] for q in range(f["prim_aresta"], f["prim_aresta"] + f["n_arestas"])]
            g, _ = grade_do_deslocamento(base, d, dv)
            n = len(g)
            bordas.append([g[i][j] for i in range(n) for j in range(n) if i in (0, n - 1) or j in (0, n - 1)])
        juntos = perto = 0
        for a, c in itertools.combinations(bordas, 2):
            for p in a:
                viz = [m.dist(p, q) for q in c if m.dist(p, q) < 40]
                if viz:
                    perto += 1
                    juntos += min(viz) < 0.5
        self.assertGreater(juntos / perto, 0.95)  # medido em 21/11: 651 de 666 (a grade transposta dá 108 de 202)


class TesteHud(unittest.TestCase):
    def _vbf(self) -> bytes:
        cab = b"VFNT" + struct.pack("<IHHHHHHH", 3, 64, 32, 10, 20, 0x40, 0, 2)
        mapa = bytearray(256)
        mapa[ord("7")] = 1
        letras = bytes(14) + struct.pack("<HHHHhhh", 5, 1, 9, 20, 1, 9, 2)
        return cab + bytes(mapa) + letras

    def test_vbf_sintetico(self):
        from tools.hl2.hud import ler_vbf
        f = ler_vbf(self._vbf())
        self.assertEqual(f["pagina"], [64, 32])
        self.assertEqual(f["letras"]["7"], {"x": 5, "y": 1, "w": 9, "h": 20, "a": 1, "b": 9, "c": 2})
        with self.assertRaises(ValueError):
            ler_vbf(self._vbf()[:-1])

    def test_posicao_do_xbox_na_tela_do_ps2(self):
        from tools.hl2 import hud
        self.assertAlmostEqual(hud._numero("r192", "x"), 480 * 16 / 9 - 192)
        self.assertAlmostEqual(hud._numero("c-250", "x"), 480 * 16 / 9 / 2 - 250)
        self.assertAlmostEqual(hud._numero("416", "y") * hud.ESCALA_Y, 388.2667, places=3)
        self.assertAlmostEqual(hud.LARGURA_VIRTUAL * hud.ESCALA_X, 640.0)

    def test_campo_de_visao_da_arma(self):
        from tools.hl2.armas import fov_16_9
        self.assertAlmostEqual(fov_16_9(54), 68.38, places=2)
        self.assertAlmostEqual(fov_16_9(90), 106.26, places=1)

    @unittest.skipUnless((config.ARQUIVOS / "zip0_xbox" / "materials" / "vgui" / "fonts" / "hl2_numbers_38.vbf").exists(),
                         "real: as fontes extraídas não estão nesta máquina")
    def test_numeros_e_verdana_reais(self):
        from tools.hl2.hud import ler_vbf
        pasta = config.ARQUIVOS / "zip0_xbox" / "materials" / "vgui" / "fonts"
        n = ler_vbf((pasta / "hl2_numbers_38.vbf").read_bytes())
        self.assertEqual(n["letras"]["0"], {"x": 3, "y": 1, "w": 13, "h": 38, "a": 2, "b": 13, "c": 2})
        v = ler_vbf((pasta / "verdana_20.vbf").read_bytes())
        for ch in "ÇÃÚÊçãúê":
            self.assertIn(ch, v["letras"])


class TesteIaEColisao(unittest.TestCase):
    def test_ain_sintetico(self):
        from tools.hl2 import ain
        no = struct.pack("<4f", 10.0, 20.0, 30.0, 90.0) + struct.pack("<9f", *([1.0] * 9)) + struct.pack("<BHh", 2, 0, 3)
        lig = struct.pack("<hh", 0, 1) + bytes([1, 1, 1, 1, 4, 1, 1, 0, 0])
        d = struct.pack("<ii", 34, 2) + no + no + struct.pack("<i", 1) + lig + struct.pack("<2i", 7, 8)
        g = ain.ler_ain(d)
        self.assertEqual(g["nos"][1]["origem_pol"], (10.0, 20.0, 30.0))
        self.assertEqual((g["nos"][0]["tipo"], g["nos"][0]["zona"]), (2, 3))
        self.assertEqual(g["ligacoes"][0][:2], (0, 1))
        self.assertEqual(g["ids"], [7, 8])
        with self.assertRaises(ValueError):
            ain.ler_ain(d + b"\0")

    def test_ivp_para_source(self):
        from tools.hl2.colisao_props import ivp_para_source
        x, y, z = ivp_para_source((0.0254, -0.0254 * 45, 0.0254 * 2))
        self.assertAlmostEqual(x, 1.0)
        self.assertAlmostEqual(y, 2.0)
        self.assertAlmostEqual(z, 45.0)  # o Y do IVP desce

    @unittest.skipUnless((config.ARQUIVOS / "zip0_xbox" / "maps" / "graphs" / "d1_trainstation_02.ain").exists(),
                         "real: os grafos extraídos não estão nesta máquina")
    def test_ain_real(self):
        from tools.hl2 import ain
        g = ain.ler_ain((config.ARQUIVOS / "zip0_xbox" / "maps" / "graphs" / "d1_trainstation_02.ain").read_bytes())
        self.assertEqual((len(g["nos"]), len(g["ligacoes"])), (384, 1184))

    @unittest.skipUnless((MODELOS_REAIS / "props_c17" / "oildrum001.phx").exists(), "real: os modelos extraídos não estão nesta máquina")
    def test_barril_real(self):
        from tools.hl2 import colisao_props
        p = colisao_props.ler_phx((MODELOS_REAIS / "props_c17" / "oildrum001.phx").read_bytes())
        pts = p["solidos"][0]["pecas"][0]["pontos_pol"]
        self.assertAlmostEqual(max(q[0] for q in pts), 14.0, places=1)
        self.assertAlmostEqual(max(q[2] for q in pts), 45.0, places=1)
        self.assertEqual(p["propriedades"]["massa_kg"], 30.0)
        self.assertEqual(colisao_props.materiais_de_superficie()[p["propriedades"]["material_indice"]], "metal_barrel")


class TesteOlhos(unittest.TestCase):
    def test_peso_do_flex(self):
        from tools.hl2.olhos import peso
        baixar = (-11.0, -10.0, -0.1627, 0.1716)
        self.assertEqual(peso(baixar, -0.1627), 1.0)
        self.assertEqual(peso(baixar, 0.1716), 0.0)   # o neutro: a malha como está
        self.assertAlmostEqual(peso(baixar, 0.0045), 0.5, places=2)

    def test_iris_no_centro_e_de_lado(self):
        from tools.hl2.olhos import eixos_do_olhar, uv_da_iris
        f, r, u = eixos_do_olhar([0, 0, 0], [10, 0, 0], [0, 0, 1], [1, 0, 0])
        self.assertEqual(uv_da_iris([0.5, 0, 0], [0, 0, 0], r, u, 1.6), (0.5, 0.5))
        uu, vv = uv_da_iris([0.5, 0.1, 0], [0, 0, 0], r, u, 1.6)
        self.assertAlmostEqual(abs(uu - 0.5), 0.16, places=5)
        self.assertEqual(vv, 0.5)

    def test_olho_nao_vira_para_tras(self):
        from tools.hl2.olhos import eixos_do_olhar
        f, _r, _u = eixos_do_olhar([0, 0, 0], [-10, 0.01, 0], [0, 0, 1], [1, 0, 0], max_graus=30)
        self.assertAlmostEqual(math.degrees(math.acos(f[0])), 30.0, places=3)

    @unittest.skipUnless((MODELOS_REAIS / "humans" / "group01" / "male_07.mdl").exists(), "real: os modelos extraídos não estão nesta máquina")
    def test_male_07_real(self):
        from tools.hl2 import mdl, olhos
        d = (MODELOS_REAIS / "humans" / "group01" / "male_07.mdl").read_bytes()
        vvd = mdl.Vvd.ler((MODELOS_REAIS / "humans" / "group01" / "male_07.vvd").read_bytes())
        gl = olhos.globos(d)
        self.assertEqual([g["textura_iris"] for g in gl], ["grn_pupil_r", "grn_pupil_l"])
        self.assertEqual(len(olhos.piscar(d, vvd, gl)), 85)
        de_quem = olhos.globo_de_cada_malha(d, vvd, gl, olhos.vertices_dos_globos("humans/group01/male_07", d, vvd))
        self.assertEqual(de_quem, {"eyeball_r": 0, "eyeball_l": 1})


class TestObjetosPs2(unittest.TestCase):
    """O objetos_ps2.py: as células (HE2) e o --lote-pronto (o mapa parado vai pronto no PACOTE.BIN)."""

    def _cena(self, d: Path) -> Path:
        cena = d / "cena"
        cena.mkdir()
        # dois triângulos do mesmo material, um em cada célula de 8 m
        (cena / "mapa.obj").write_text("v 1 0 1 0.5 0.5 0.5\nv 2 0 1 0.5 0.5 0.5\nv 1 0 2 0.5 0.5 0.5\n"
                                       "v 10 0 1 0.9 0.9 0.9\nv 11 0 1 0.9 0.9 0.9\nv 10 0 2 0.9 0.9 0.9\n"
                                       "usemtl chao\nf 1 2 3\nf 4 5 6\n", encoding="utf-8")
        return cena

    def test_lote_pronto_e_celulas(self):
        import json
        import tempfile
        from tools.hl2 import objetos_ps2
        with tempfile.TemporaryDirectory() as t:
            d = Path(t)
            cena = self._cena(d)
            r = objetos_ps2.converter(cena, d / "p1", 50.0, 100, (0.0, 0.0, 0.0), celula=8.0, lote_pronto=True)
            self.assertEqual(sorted(o["nome"] for o in r["objetos"]), ["chao_0x0", "chao_1x0"])
            for o in r["objetos"]:
                j = json.loads((d / "p1" / "assets" / "ia" / o["nome"] / "objeto.json").read_text(encoding="utf-8"))
                self.assertIs(j.get("lotePronto"), True)
            r = objetos_ps2.converter(cena, d / "p2", 50.0, 100, (0.0, 0.0, 0.0))
            self.assertEqual([o["nome"] for o in r["objetos"]], ["chao"])
            j = json.loads((d / "p2" / "assets" / "ia" / "chao" / "objeto.json").read_text(encoding="utf-8"))
            self.assertNotIn("lotePronto", j)

    def test_sala_com_prefixo_sem_apagar_a_outra(self):
        import tempfile
        from tools.hl2 import objetos_ps2
        with tempfile.TemporaryDirectory() as t:
            d = Path(t)
            cena = self._cena(d)
            objetos_ps2.converter(cena, d / "p", 50.0, 100, (0.0, 0.0, 0.0))
            r = objetos_ps2.converter(cena, d / "p", 50.0, 100, (0.0, 0.0, 0.0), sala="Pátio 2")
            self.assertEqual([o["nome"] for o in r["objetos"]], ["ptio2_chao"])
            # as duas salas no projeto, cada uma com o seu resumo
            self.assertTrue((d / "p" / "assets" / "ia" / "chao").is_dir())
            self.assertTrue((d / "p" / "assets" / "ia" / "ptio2_chao").is_dir())
            self.assertTrue((d / "p" / "objetos_hl2.json").exists() and (d / "p" / "objetos_hl2_ptio2.json").exists())
            self.assertEqual(objetos_ps2.tabela_lua(r, "OBJETOS_PATIO"), 'OBJETOS_PATIO = {\n  "ptio2_chao",\n}\n')
            self.assertLessEqual(len(objetos_ps2._nome("x" * 40, set(), "_12xm3", "patio_")), 31)


class TesteEsteira(unittest.TestCase):
    def _tris(self, n, x0=0.0, passo=1.0, material="mapa__chao"):
        from tools.hl2.esteira import Tri
        # triângulos de chão em y = 0, virados para cima (a frente anti-horária vista de cima no espaço do porte)
        return [Tri(material, [(x0 + k * passo, 0.0, 0.0), (x0 + k * passo, 0.0, 1.0), (x0 + k * passo + 1, 0.0, 0.0)],
                    [(0, 0)] * 3, [(0.5, 0.5, 0.5)] * 3) for k in range(n)]

    def test_plano_na_ordem_a_b_c(self):
        from tools.hl2.esteira import planejar
        self.assertEqual(planejar(lambda i: 500, 1000, 4), {"nivel": 0, "faixas": 1, "reducao": []})
        self.assertEqual(planejar(lambda i: 3500, 1000, 4)["faixas"], 4)                     # (a) só as faixas
        p = planejar(lambda i: [9000, 3800][i], 1000, 4)                                      # (b) o nível 1 cabe em 4
        self.assertEqual((p["nivel"], p["faixas"], p["reducao"]), (1, 4, ["a", "b"]))
        def contas(i):
            if i > 2:
                raise IndexError(i)
            return 9000
        p = planejar(contas, 1000, 4)                                                         # (c) nada cabe
        self.assertEqual((p["nivel"], p["faixas"], p["reducao"]), (2, 4, ["a", "b", "c"]))

    def test_faixas_com_a_beirada(self):
        from tools.hl2.esteira import cortar
        tris = self._tris(100)
        faixas, limites = cortar(tris, 2, 0, beirada=2.5, orcamento=60)
        self.assertEqual(len(limites), 1)
        # a linha cai no centro do triângulo 50 (x = 50,33): a faixa 0 leva os 50 dela e os da vizinha até 2,5 m
        # da linha (os de distância 0, 1 e 2); a faixa 1 leva os 50 dela e os de distância 1 e 2
        self.assertEqual(len(faixas[0]), 53)
        self.assertEqual(len(faixas[1]), 52)
        faixas, _ = cortar(tris, 2, 0, beirada=2.5, orcamento=51)
        self.assertEqual(len(faixas[0]), 51)   # a beirada não passa do orçamento

    def test_triangulo_grande_em_todas_as_faixas(self):
        from tools.hl2.esteira import Tri, cortar
        piso = Tri("mapa__piso", [(0.0, 0.0, 0.0), (0.0, 0.0, 1.0), (100.0, 0.0, 0.0)], [(0, 0)] * 3, [(0, 0, 0)] * 3)
        faixas, _ = cortar(self._tris(100) + [piso], 2, 0, beirada=0.0, orcamento=1000)
        self.assertTrue(all(piso in f for f in faixas))
        self.assertTrue(all(sum(1 for t in f if t is piso) == 1 for f in faixas))

    def test_corte_devolve_o_que_cabe(self):
        from tools.hl2.esteira import cortar_excesso
        tris = self._tris(10, 0.0, material="mapa__chao") + self._tris(8, 100.0, material="props__grande_longe") \
            + self._tris(2, 50.0, material="props__pequeno")
        ficam, fora = cortar_excesso(tris, 13, (0.0, 0.0))
        # saem o grande longe e o pequeno; o pequeno cabe de volta (10 + 2 <= 13)
        self.assertEqual([f["material"] for f in fora], ["props__grande_longe"])
        self.assertEqual(len(ficam), 12)

    def test_linha_longe_do_comeco(self):
        from tools.hl2.esteira import afastar_limites
        self.assertEqual(afastar_limites([-138.0], [-136.1], 8.0), [-144.1])
        self.assertEqual(afastar_limites([-120.0], [-136.1], 8.0), [-120.0])

    def test_corte_tira_o_prop_mais_longe(self):
        from tools.hl2.esteira import cortar_excesso
        tris = self._tris(10, 0.0, material="mapa__chao") + self._tris(5, 100.0, material="props__longe") \
            + self._tris(5, 2.0, material="props__perto")
        ficam, fora = cortar_excesso(tris, 15, (0.0, 0.0))
        self.assertEqual([f["material"] for f in fora], ["props__longe"])
        self.assertEqual(len(ficam), 15)

    def test_altura_do_chao(self):
        from tools.hl2.esteira import Tri, altura_do_chao
        chao = Tri("m", [(0, 1.5, 0), (0, 1.5, 4), (4, 1.5, 0)], [(0, 0)] * 3, [(0, 0, 0)] * 3)
        teto = Tri("m", [(0, 4.0, 0), (4, 4.0, 0), (0, 4.0, 4)], [(0, 0)] * 3, [(0, 0, 0)] * 3)  # virado para baixo
        self.assertEqual(altura_do_chao([chao, teto], 1.0, 1.0, 10.0), 1.5)
        self.assertIsNone(altura_do_chao([chao], 9.0, 9.0, 10.0))

    def test_piso_dominante(self):
        from tools.hl2.esteira import Tri, piso_dominante
        def chao(y, lado):
            return Tri("m", [(0, y, 0), (0, y, lado), (lado, y, 0)], [(0, 0)] * 3, [(0, 0, 0)] * 3)
        # o piso grande em y = -0,8 manda, não a cobertura pequena em 2,0 nem o teto (virado para baixo)
        teto = Tri("m", [(0, 5.0, 0), (9, 5.0, 0), (0, 5.0, 9)], [(0, 0)] * 3, [(0, 0, 0)] * 3)
        self.assertAlmostEqual(piso_dominante([chao(-0.8, 20), chao(2.0, 3), teto]), -0.8)

    def test_lua_entre_as_marcas(self):
        import tempfile
        from tools.hl2.esteira import MARCA_FIM, MARCA_INICIO, gravar_lua
        with tempfile.TemporaryDirectory() as d:
            arq = Path(d) / "jogo.lua"
            arq.write_text("-- antes\nfunction x() end\n", encoding="utf-8")
            gravar_lua(arq, f"{MARCA_INICIO}\nA = 1\n{MARCA_FIM}\n")
            gravar_lua(arq, f"{MARCA_INICIO}\nA = 2\n{MARCA_FIM}\n")
            texto = arq.read_text(encoding="utf-8")
            self.assertEqual(texto.count(MARCA_INICIO), 1)
            self.assertIn("A = 2", texto)
            self.assertNotIn("A = 1", texto)
            self.assertTrue(texto.startswith("-- antes"))

    def test_colisao_col1(self):
        from tools.hl2.esteira import COL_MAX, colisao_bin
        d = colisao_bin([([0.0, -1.0, 2.0], [1.0, 0.5, 3.0])])
        self.assertEqual(d[:4], b"COL1")
        self.assertEqual(struct.unpack_from("<III", d, 4), (1, 0, 0))
        self.assertEqual(len(d), 16 + 24)
        self.assertEqual(struct.unpack_from("<6f", d, 16), (0.0, -1.0, 2.0, 1.0, 0.5, 3.0))
        with self.assertRaises(ValueError):
            colisao_bin([([0, 0, 0], [1, 1, 1])] * (COL_MAX + 1))

    def test_limite_de_objetos_nao_esvazia_a_sala(self):
        from tools.hl2.esteira import escolher_objetos_que_saem
        um = self._tris(1, material="mapa__unico")
        varios = self._tris(1, material="props__a") + self._tris(9, material="props__b") + self._tris(1, material="mapa__c")
        sair = escolher_objetos_que_saem([{"nome": "s1", "tris": um}, {"nome": "s2", "tris": varios}], 3)
        self.assertNotIn(("s1", "mapa__unico"), sair)
        # os de menos triângulos (no empate, o prop antes), e o prop grande fica como o último da sala
        self.assertEqual(list(sair), [("s2", "props__a"), ("s2", "mapa__c")])

    def test_yaw_da_chegada(self):
        # a frente da engine é (-sen yaw, -cos yaw) em X e Z (mundo.c): olhar para +X dá yaw = -90°
        yaw = math.atan2(-1.0, -0.0)
        self.assertAlmostEqual(-math.sin(yaw), 1.0)
        self.assertAlmostEqual(-math.cos(yaw), 0.0, places=6)


@unittest.skipUnless((MODELOS_REAIS / "police_animations.ani").exists(), "real: os modelos extraídos não estão nesta máquina")
class TesteNpcGlb(unittest.TestCase):
    """HL6 (28/11): o policial como ator do PS2. O .glb posado como o glTF manda (os nós pela amostra do clipe e a
    ligação inversa) cai onde o skin.py põe o vértice pela conta do Source, no mesmo quadro."""

    def test_andar_do_policial_igual_ao_skin_do_source(self):
        import json as _json

        import numpy as np

        from tools.hl2 import animacao, mapa, npc_glb, skin
        glb, rel = npc_glb.construir("police", "police_animations", 0)
        self.assertLessEqual(rel["ossos"], 30)  # a paleta de ossos do ator na VU1
        self.assertEqual(set(rel["clipes"]), set(npc_glb.CLIPES))
        n_js = struct.unpack_from("<I", glb, 12)[0]
        gl = _json.loads(glb[20:20 + n_js])
        binario = glb[20 + n_js + 8:]

        def ler(i):
            a = gl["accessors"][i]
            v = gl["bufferViews"][a["bufferView"]]
            tipo = {5126: np.float32, 5123: np.uint16, 5125: np.uint32}[a["componentType"]]
            n = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}[a["type"]]
            return np.frombuffer(binario, tipo, a["count"] * n, v["byteOffset"]).reshape(a["count"], n)

        anim = next(x for x in gl["animations"] if x["name"] == "andar")
        p = 7  # uma pose do meio do passo
        trs = {}
        for c in anim["channels"]:
            trs.setdefault(c["target"]["node"], {})[c["target"]["path"]] = ler(anim["samplers"][c["sampler"]]["output"])[p]
        n_ossos = len(gl["skins"][0]["joints"])
        pais = {f: i for i, no in enumerate(gl["nodes"]) for f in no.get("children", [])}

        def local(i):
            x, y, z, w = trs[i]["rotation"]
            r = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                          [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                          [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])
            m = np.eye(4)
            m[:3, :3], m[:3, 3] = r, trs[i]["translation"]
            return m

        glob = {}

        def g(i):
            if i not in glob:
                glob[i] = (g(pais[i]) if i in pais else np.eye(4)) @ local(i)
            return glob[i]

        ib = ler(gl["skins"][0]["inverseBindMatrices"]).reshape(-1, 4, 4).transpose(0, 2, 1)
        pele = [g(i) @ ib[i] for i in range(n_ossos)]
        prim = gl["meshes"][0]["primitives"][0]["attributes"]
        pos, jn, pw = ler(prim["POSITION"]), ler(prim["JOINTS_0"]), ler(prim["WEIGHTS_0"])

        # a conta do Source (o skin.py) no mesmo quadro da animação
        _, _, _, anims = animacao.carregar("police_animations")
        a = next(x for x in anims if x.nome == rel["clipes"]["andar"]["animacao"])
        n_poses = rel["clipes"]["andar"]["poses"]
        quadro = min(a.quadros - 1, round(p * (a.quadros - 1) / max(1, n_poses)))
        par = _json.loads(mapa.PARAMETROS.read_text(encoding="utf-8"))["animacao_npc"]
        ref = skin.posar("police", "police_animations", a.nome, quadro, 0, par["juntar_ossos"], par["ossos_por_vertice"])
        usados = sorted({v for ids in ref["ids"].values() for t in ids for v in t})
        rank = {v: i for i, v in enumerate(usados)}
        pior = 0.0
        for tex, tris in ref["tris"].items():
            for tri, ids in zip(tris, ref["ids"][tex]):
                for (ponto, _uv), v in zip(tri, ids):
                    i = rank[v]
                    q = sum(pw[i, k] * (pele[jn[i, k]] @ np.append(pos[i], 1.0))[:3] for k in range(4) if pw[i, k] > 0)
                    esperado = npc_glb.C @ np.array(ponto) * npc_glb.ESCALA
                    pior = max(pior, float(np.linalg.norm(q - esperado)))
        self.assertLess(pior, 0.002, f"o pior vértice a {pior:.4f} m do skin do Source")


if __name__ == "__main__":
    unittest.main()
