"""HL2 da fila: a malha de um modelo do Half-Life 2 do Xbox (.vvd + .xbox.vtx) para OBJ, por LOD.

O .vvd é o do PC (documentação pública: "VVD" na Valve Developer Wiki): os vértices de 48 bytes (os pesos, os ossos, a
posição, a normal e a UV) e a tabela de "fixups" que monta a lista de vértices de cada LOD.

O .xbox.vtx foi decifrado em 20/11/2026 a partir do arquivo (as contas fecham sem sobra no police.xbox.vtx). São as
estruturas do VTX do PC (versão 7) com três diferenças:
  - o cabeçalho, as partes do corpo, os modelos e os LODs guardam cada par (contagem, deslocamento) num u32 só: a
    contagem no byte de baixo e o deslocamento (relativo ao próprio campo) nos 24 bits de cima. O cabeçalho:
    versão, tamanho do cache, máximo de ossos (u16, u16), máximo por vértice, checksum (igual ao do .mdl), LODs|lista
    de materiais, partes|deslocamento, tamanho do arquivo;
  - o LOD é (u32 empacotado das malhas, float da distância de troca); a malha é a do PC (int, int, u8);
  - o grupo de tiras tem 19 bytes: vértices u16, deslocamento u32, índices u16, deslocamento u32, tiras u16,
    deslocamento u32, flags u8; a tira começa por índices u16, deslocamento u32, vértices u16, deslocamento u32,
    ossos u8 e flags u8 (0x01 = lista de triângulos, 0x02 = tira).
O vértice do VTX tem 9 bytes como no PC: os índices dos pesos (3 bytes), o número de ossos, o id do vértice na malha
(u16) e os ossos (3 bytes).

O espaço sai pelo tools/hl2/eixos.py (Y para cima, metros) e o OBJ é escrito com "eixo": "y_cima".

Uso: python tools/hl2/mdl.py <modelo>   (ex.: police; grava 03_CONVERTIDO/modelos/<modelo>/lodN.obj)
"""
from __future__ import annotations

import json
import struct
import sys
from dataclasses import dataclass, field
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import config, eixos

TAM_VERTICE_VVD = 48
TAM_VERTICE_VTX = 9
TAM_TIRA_VTX = 18
TIRA_LISTA, TIRA_TIRA = 0x01, 0x02


def _empacotado(d: bytes, o: int, inicio: int | None = None) -> tuple[int, int]:
    """(contagem, posição absoluta) de um campo empacotado do VTX do Xbox. O deslocamento é relativo ao início da
    estrutura que tem o campo (como no PC): o cabeçalho começa em 0; a parte, o modelo e o LOD começam no próprio campo."""
    u = struct.unpack_from("<I", d, o)[0]
    return u & 0xFF, (o if inicio is None else inicio) + (u >> 8)


@dataclass
class Vvd:
    lods: int
    vertices_por_lod: list[int]
    posicoes: list[tuple[float, float, float]]
    normais: list[tuple[float, float, float]]
    uvs: list[tuple[float, float]]
    fixups: list[tuple[int, int, int]]

    @classmethod
    def ler(cls, d: bytes) -> "Vvd":
        if d[:4] != b"IDSV":
            raise ValueError("não é um .vvd (IDSV)")
        versao, _checksum, lods = struct.unpack_from("<iIi", d, 4)
        if versao != 4:
            raise ValueError(f".vvd versão {versao}; medido só na 4")
        por_lod = list(struct.unpack_from("<8i", d, 16))
        n_fix, ini_fix, ini_vert = struct.unpack_from("<iii", d, 48)
        fixups = [struct.unpack_from("<iii", d, ini_fix + k * 12) for k in range(n_fix)]
        n = por_lod[0]
        pos, nor, uv = [], [], []
        for k in range(n):
            o = ini_vert + k * TAM_VERTICE_VVD
            pos.append(struct.unpack_from("<fff", d, o + 16))
            nor.append(struct.unpack_from("<fff", d, o + 28))
            uv.append(struct.unpack_from("<ff", d, o + 40))
        return cls(lods, por_lod, pos, nor, uv, fixups)

    def ordem_do_lod(self, lod: int) -> list[int]:
        """Os índices dos vértices do arquivo na ordem em que o LOD os enxerga (pela tabela de fixups)."""
        if not self.fixups:
            # sem a tabela, todos os LODs apontam para a lista inteira (a do LOD 0), como o police.vvd do Xbox
            return list(range(self.vertices_por_lod[0]))
        ordem: list[int] = []
        for f_lod, origem, n in self.fixups:
            if f_lod >= lod:
                ordem.extend(range(origem, origem + n))
        return ordem


@dataclass
class Malha:
    parte: int
    modelo: int
    lod: int
    distancia: float
    triangulos: list[tuple[int, int, int]] = field(default_factory=list)  # ids dos vértices na malha (do .mdl)
    malha: int = 0  # a ordem da malha no modelo (a mesma do .mdl: o material e o deslocamento dos vértices dela)


def ler_vtx(d: bytes) -> tuple[int, list[Malha]]:
    versao = struct.unpack_from("<i", d, 0)[0]
    if versao != 7:
        raise ValueError(f".xbox.vtx versão {versao}; medido só na 7")
    n_lods, _ = _empacotado(d, 0x14, 0)
    n_partes, o_partes = _empacotado(d, 0x18, 0)
    malhas: list[Malha] = []
    for p in range(n_partes):
        n_mod, o_mod = _empacotado(d, o_partes + p * 4)
        for m in range(n_mod):
            n_l, o_l = _empacotado(d, o_mod + m * 4)
            for l in range(n_l):
                o_lod = o_l + l * 8
                n_malhas, o_malhas = _empacotado(d, o_lod)
                distancia = struct.unpack_from("<f", d, o_lod + 4)[0]
                for k in range(n_malhas):
                    o_me = o_malhas + k * 9
                    # os grupos são u16 e o u16 seguinte é outro campo (0 no police, 2 no traincar_rack001 e no
                    # traincar_bars001, medido em 20/11; ler como int dava 131.073 grupos)
                    n_gr, _desconhecido, o_gr_rel, _flags = struct.unpack_from("<HHiB", d, o_me)
                    mal = Malha(p, m, l, distancia, malha=k)
                    for g in range(n_gr):
                        o_g = o_me + o_gr_rel + g * 19
                        nv, ov, ni, oi, nt, ot, _gf = struct.unpack_from("<HIHIHIB", d, o_g)
                        ids = [struct.unpack_from("<H", d, o_g + ov + v * TAM_VERTICE_VTX + 4)[0] for v in range(nv)]
                        indices = struct.unpack_from(f"<{ni}H", d, o_g + oi)
                        for t in range(nt):
                            # o cabeçalho da tira do Xbox tem 18 bytes (medido em 21/11 na alyx.xbox.vtx, grupo com 2
                            # tiras: a segunda começa no índice e no vértice onde a primeira acaba): índices u16,
                            # deslocamento u32, vértices u16, deslocamento u32, ossos u8, flags u8 e as trocas de osso
                            # num u32 empacotado (contagem e deslocamento, como as outras estruturas do Xbox)
                            o_t = o_g + ot + t * TAM_TIRA_VTX
                            tni, toi, tnv, tov, _ossos, tflags = struct.unpack_from("<HIHIBB", d, o_t)
                            if toi + tni > ni or tov + tnv > nv:
                                raise ValueError(f"tira {t} em 0x{o_t:X} fora do grupo: índices {toi}+{tni} de {ni}, "
                                                 f"vértices {tov}+{tnv} de {nv}")
                            trecho = indices[toi:toi + tni]
                            if tflags & TIRA_LISTA:
                                tris = [(trecho[i], trecho[i + 1], trecho[i + 2]) for i in range(0, tni - 2, 3)]
                            elif tflags & TIRA_TIRA:
                                tris = []
                                for i in range(tni - 2):
                                    a, b, c = trecho[i], trecho[i + 1], trecho[i + 2]
                                    if a == b or b == c or a == c:
                                        continue
                                    tris.append((a, b, c) if i % 2 == 0 else (b, a, c))
                            else:
                                raise ValueError(f"tira com flags 0x{tflags:02X} em 0x{o_t:X}")
                            for a, b, c in tris:
                                # os índices já apontam para a lista do grupo inteiro (medido na alyx: a segunda tira
                                # vai do vértice 2.150 ao 2.906, o próprio deslocamento dela); o tov não se soma
                                mal.triangulos.append((ids[a], ids[b], ids[c]))
                    malhas.append(mal)
    return n_lods, malhas


TAM_TEXTURA_MDL, TAM_PARTE_MDL, TAM_MODELO_MDL, TAM_MALHA_MDL = 16, 12, 44, 64


@dataclass
class MalhaMdl:
    material: int     # o índice na tabela de peles
    vertices: int
    deslocamento: int  # o primeiro vértice da malha dentro do modelo


@dataclass
class ModeloMdl:
    nome: str
    base: int          # o primeiro vértice do modelo no .vvd
    malhas: list[MalhaMdl]


@dataclass
class Mdl:
    texturas: list[str]
    pastas: list[str]
    peles: list[list[int]]          # [família][referência] = textura
    partes: list[list[ModeloMdl]]   # [parte][modelo]


def ler_mdl(d: bytes) -> Mdl:
    """O .mdl do Xbox (versão 47), decifrado em 20/11/2026 a partir dos arquivos: as estruturas do .mdl do PC compactadas
    como no VTX (contagem no byte de baixo e deslocamento nos 24 bits de cima). Medido no traincar_seats001, no
    train001 (2 malhas), no police (2 partes, o acessório com o 2º material) e no male_07 (5 malhas):
      - cabeçalho: texturas em 0x5C, pastas das texturas em 0x60 (deslocamentos absolutos do texto), peles em 0x64 (u16
        referências, u16 famílias) com a tabela em 0x68, partes em 0x6C;
      - textura (16 bytes): o texto relativo à própria textura;
      - parte (12 bytes): o nome relativo, a base, os modelos empacotados (relativos à parte);
      - modelo (44 bytes): o nome relativo, o tipo, o raio, as malhas (relativo ao modelo) em +12, u16 malhas e u16
        vértices em +16, o primeiro vértice em bytes do .vvd (48 por vértice) em +20;
      - malha (64 bytes): o material, o modelo (negativo), os vértices e o deslocamento deles."""
    if d[:4] != b"IDST":
        raise ValueError("não é um .mdl (IDST)")
    versao = struct.unpack_from("<i", d, 4)[0]
    if versao != 47:
        raise ValueError(f".mdl versão {versao}; medido só na 47 (Xbox)")

    def texto(o: int) -> str:
        return d[o:d.index(b"\0", o)].decode("latin-1")

    n_tex, o_tex = _empacotado(d, 0x5C, 0)
    n_cd, o_cd = _empacotado(d, 0x60, 0)
    n_ref, n_fam = struct.unpack_from("<HH", d, 0x64)
    o_pele = struct.unpack_from("<i", d, 0x68)[0]
    n_partes, o_partes = _empacotado(d, 0x6C, 0)
    texturas = [texto(o_tex + k * TAM_TEXTURA_MDL + struct.unpack_from("<i", d, o_tex + k * TAM_TEXTURA_MDL)[0]) for k in range(n_tex)]
    pastas = [texto(struct.unpack_from("<i", d, o_cd + k * 4)[0]) for k in range(n_cd)]
    peles = [list(struct.unpack_from(f"<{n_ref}H", d, o_pele + f * n_ref * 2)) for f in range(n_fam)]
    partes = []
    for p in range(n_partes):
        o_p = o_partes + p * TAM_PARTE_MDL
        n_mod, o_mod = _empacotado(d, o_p + 8, o_p)
        modelos = []
        for m in range(n_mod):
            o_m = o_mod + m * TAM_MODELO_MDL
            nome = texto(o_m + struct.unpack_from("<i", d, o_m)[0])
            o_malhas = o_m + struct.unpack_from("<i", d, o_m + 12)[0]
            n_malhas, _n_vert = struct.unpack_from("<HH", d, o_m + 16)
            base = struct.unpack_from("<i", d, o_m + 20)[0] // TAM_VERTICE_VVD
            malhas = []
            for k in range(n_malhas):
                mat, _mod, nv, desl = struct.unpack_from("<iiii", d, o_malhas + k * TAM_MALHA_MDL)
                malhas.append(MalhaMdl(mat, nv, desl))
            modelos.append(ModeloMdl(nome, base, malhas))
        partes.append(modelos)
    return Mdl(texturas, pastas, peles, partes)


TAM_OSSO_MDL = 160


@dataclass
class Osso:
    nome: str
    pai: int                       # -1 = a raiz
    posicao: tuple                 # no espaço do pai (polegadas)
    quaternion: tuple              # (x, y, z, w), no espaço do pai
    pose_para_osso: tuple          # a matriz 3x4 (linhas) do espaço do modelo para o do osso


def ler_ossos(d: bytes) -> list[Osso]:
    """Os ossos do .mdl do Xbox (versão 47), decifrados em 21/11/2026 no police.mdl e no police_animations.mdl: o
    cabeçalho guarda (contagem, deslocamento) empacotados em 0x3C; cada osso tem 160 bytes (216 no PC): o nome relativo
    ao osso, o pai em u16 (0xFFFF = a raiz), a posição em +12, o quaternion em +24, o ângulo em +40, a escala da posição
    em +52, a matriz pose-para-osso (3x4) em +76. Conferido: a posição de cada osso montada pela cadeia dos pais bate com
    a inversa da matriz pose-para-osso (teste em tools/hl2/testes)."""
    n, o0 = _empacotado(d, 0x3C, 0)
    ossos = []
    for k in range(n):
        o = o0 + k * TAM_OSSO_MDL
        nome_rel, pai = struct.unpack_from("<iH", d, o)
        nome = d[o + nome_rel:d.index(b"\0", o + nome_rel)].decode("latin-1")
        pos = struct.unpack_from("<3f", d, o + 12)
        q = struct.unpack_from("<4f", d, o + 24)
        m = struct.unpack_from("<12f", d, o + 76)
        ossos.append(Osso(nome, -1 if pai == 0xFFFF else pai, pos, q, m))
    return ossos


def _mat_quat(q):
    x, y, z, w = q
    return ((1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)),
            (2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)),
            (2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)))


def posicoes_no_modelo(ossos: list[Osso]) -> list[tuple]:
    """A posição de cada osso no espaço do modelo pela cadeia dos pais (a pose de referência)."""
    rot, pos = [], []
    for o in ossos:
        r = _mat_quat(o.quaternion)
        if o.pai < 0:
            rot.append(r); pos.append(o.posicao)
            continue
        rp, pp = rot[o.pai], pos[o.pai]
        rot.append(tuple(tuple(sum(rp[i][k] * r[k][j] for k in range(3)) for j in range(3)) for i in range(3)))
        pos.append(tuple(pp[i] + sum(rp[i][k] * o.posicao[k] for k in range(3)) for i in range(3)))
    return pos


def juntar_ossos(ossos: list[Osso], juntar: list[str]) -> list[int]:
    """Para cada osso, o osso que fica no lugar dele: o osso cujo nome contém algum trecho de `juntar` (os dedos, por
    exemplo) passa para o primeiro ancestral que não está na lista (a mão). É a redução de ossos da regra do porte
    (hl2_parametros.json, reducao_ate_caber e animacao_npc.juntar_ossos)."""
    fica = []
    for k, o in enumerate(ossos):
        alvo = k
        while alvo >= 0 and any(t in ossos[alvo].nome for t in juntar):
            alvo = ossos[alvo].pai
        fica.append(alvo if alvo >= 0 else k)
    return fica


def ossos_da_malha(nome: str, juntar: list[str], pasta_modelos: Path | None = None) -> dict:
    """Quantos ossos a malha usa antes e depois de juntar, e quantos vértices têm mais de 2 ossos (a engine aceita 2: o
    terceiro peso vai para os dois maiores)."""
    pasta_modelos = pasta_modelos or config.ARQUIVOS / "zip0_xbox" / "models"
    ossos = ler_ossos((pasta_modelos / f"{nome}.mdl").read_bytes())
    d = (pasta_modelos / f"{nome}.vvd").read_bytes()
    n = struct.unpack_from("<i", d, 16)[0]
    ini = struct.unpack_from("<i", d, 56)[0]
    fica = juntar_ossos(ossos, juntar)
    antes, depois, tres = set(), set(), 0
    for k in range(n):
        o = ini + k * TAM_VERTICE_VVD
        pesos = struct.unpack_from("<3f", d, o)
        idx = struct.unpack_from("<3B", d, o + 12)
        nb = d[o + 15]
        usados = [idx[i] for i in range(nb) if pesos[i] > 0]
        antes.update(usados)
        juntos = {fica[b] for b in usados}
        depois.update(juntos)
        tres += len(juntos) > 2
    return {"modelo": nome, "ossos_no_mdl": len(ossos), "usados": len(antes), "usados_depois_de_juntar": len(depois),
            "vertices_com_mais_de_2_ossos_depois": tres}


def malha_com_materiais(nome: str, lod: int = 0, pele: int = 0, pasta_modelos: Path | None = None):
    """Os triângulos do modelo no espaço do Source (polegadas), por material: {material: [((p, uv, normal) x 3)]}.
    Usa o modelo 0 de cada parte (o grupo padrão)."""
    pasta_modelos = pasta_modelos or config.ARQUIVOS / "zip0_xbox" / "models"
    mdl = ler_mdl((pasta_modelos / f"{nome}.mdl").read_bytes())
    vvd = Vvd.ler((pasta_modelos / f"{nome}.vvd").read_bytes())
    _, malhas = ler_vtx((pasta_modelos / f"{nome}.xbox.vtx").read_bytes())
    ordem = vvd.ordem_do_lod(lod)
    familia = mdl.peles[pele] if pele < len(mdl.peles) else mdl.peles[0]
    saida: dict[str, list] = {}
    for m in malhas:
        if m.lod != lod or m.modelo != 0 or m.parte >= len(mdl.partes) or not mdl.partes[m.parte]:
            continue
        mod = mdl.partes[m.parte][0]
        if m.malha >= len(mod.malhas):
            raise ValueError(f"{nome}: a malha {m.malha} do VTX não existe no .mdl")
        mm = mod.malhas[m.malha]
        textura = mdl.texturas[familia[mm.material]]
        lista = saida.setdefault(textura, [])
        for tri in m.triangulos:
            cantos = []
            for i in tri:
                v = ordem[mod.base + mm.deslocamento + i]
                cantos.append((vvd.posicoes[v], vvd.uvs[v], vvd.normais[v]))
            lista.append(tuple(cantos))
    return mdl, saida


def converter(nome: str, pasta_modelos: Path | None = None, saida: Path | None = None) -> dict:
    pasta_modelos = pasta_modelos or config.ARQUIVOS / "zip0_xbox" / "models"
    saida = saida or config.CONVERTIDO / "modelos" / nome
    vvd = Vvd.ler((pasta_modelos / f"{nome}.vvd").read_bytes())
    n_lods, malhas = ler_vtx((pasta_modelos / f"{nome}.xbox.vtx").read_bytes())
    saida.mkdir(parents=True, exist_ok=True)
    relatorio = {"modelo": nome, "lods_vtx": n_lods, "lods_vvd": vvd.lods, "vertices_por_lod": vvd.vertices_por_lod[:vvd.lods], "lods": []}
    for lod in range(n_lods):
        ordem = vvd.ordem_do_lod(lod)
        # o id de cada malha é relativo à malha; com uma malha por modelo (o caso medido) a malha começa no vértice
        # seguinte ao maior id da anterior, na ordem das partes
        base = 0
        tris: list[tuple[int, int, int]] = []
        distancia = 0.0
        for m in (x for x in malhas if x.lod == lod and x.modelo == 0):
            distancia = m.distancia
            maior = -1
            for a, b, c in m.triangulos:
                tris.append((base + a, base + b, base + c))
                maior = max(maior, a, b, c)
            base += maior + 1
        if base > len(ordem):
            raise ValueError(f"{nome} LOD {lod}: os triângulos pedem {base} vértices e o LOD tem {len(ordem)}")
        usados = sorted({i for t in tris for i in t})
        novo = {v: k for k, v in enumerate(usados)}
        linhas = [f"# {nome} LOD {lod} (Half-Life 2 Xbox, tools/hl2/mdl.py): Y para cima, metros", f"o {nome}_lod{lod}"]
        for v in usados:
            x, y, z = eixos.ponto(*vvd.posicoes[ordem[v]])
            linhas.append(f"v {x:.5f} {y:.5f} {z:.5f}")
        for v in usados:
            u, w = vvd.uvs[ordem[v]]
            linhas.append(f"vt {u:.5f} {1.0 - w:.5f}")
        for a, b, c in tris:
            # a frente do triângulo do Source é a do sentido horário (medido em 21/11 pela normal do .vvd); o OBJ quer a
            # anti-horária: a ordem vai invertida
            a, b, c = eixos.triangulo(novo[a] + 1, novo[c] + 1, novo[b] + 1)
            linhas.append(f"f {a}/{a} {b}/{b} {c}/{c}")
        (saida / f"lod{lod}.obj").write_text("\n".join(linhas) + "\n", encoding="utf-8")
        alturas = [eixos.ponto(*vvd.posicoes[ordem[v]])[1] for v in usados]
        relatorio["lods"].append({"lod": lod, "distancia_troca": distancia, "triangulos": len(tris), "vertices": len(usados),
                                  "altura_min_m": round(min(alturas), 3), "altura_max_m": round(max(alturas), 3)})
    (saida / "relatorio.json").write_text(json.dumps(relatorio, indent=1), encoding="utf-8")
    return relatorio


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    if len(argv) < 2:
        print(__doc__)
        return 2
    print(json.dumps(converter(argv[1]), indent=1, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
