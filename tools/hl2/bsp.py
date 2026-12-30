"""HL1: a leitura do mapa do Half-Life 2 do Xbox (BSP versão 19), escrita a partir da documentação pública do formato
(Valve Developer Wiki, "Source BSP File Format").

O que o Xbox tem de diferente, medido em 20/11/2026 na d1_trainstation_01:
  - o lump 8 (os lightmaps do PC) vem vazio; a luz está em páginas: o lump 51 (13 páginas de 256x128, 8 bits, com a
    paleta de 256 cores RGBA logo depois, 33.792 bytes cada, os pixels em ordem de Morton) e o lump 52 (8 bytes por
    entrada: a página, o deslocamento x e y, um byte de enchimento e a cor média);
  - o lump 53 é o pacote embutido do mapa em formato XZP (começa por 'piZx'), não a luz HDR do PC.

Uso: python tools/hl2/bsp.py <mapa.bsp>   (imprime as medidas)
"""
from __future__ import annotations

import json
import struct
import sys
from dataclasses import dataclass
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import morton

ASSINATURA = b"VBSP"
N_LUMPS = 64

# os índices dos lumps usados (bspfile.h público da versão 19, com os do Xbox)
ENTIDADES, PLANOS, TEXDATA, VERTICES, VISIBILIDADE, NOS, TEXINFO, FACES = 0, 1, 2, 3, 4, 5, 6, 7
LUZ_PC, ARESTAS, SURFEDGES, MODELOS, AREAS, AREAPORTAIS = 8, 12, 13, 14, 20, 21
GAME_LUMP, TEXDATA_TEXTO, TEXDATA_TABELA = 35, 43, 44
PAGINAS_LUZ, INFO_PAGINAS_LUZ, PACOTE_XBOX = 51, 52, 53
OVERLAYS, TAM_OVERLAY = 45, 352
DISPINFO, DISP_VERTS, TAM_DISPINFO = 26, 33, 176

FOLHAS, LEAFFACES = 10, 16
TAM_FOLHA = 56  # a folha da versão 19 (com o cubo de luz ambiente); medido: 241.864 bytes = 4.319 folhas na estação
# o tamanho do prop estático por versão do 'sprp' (documentação pública; conferido pela divisão do lump)
TAM_PROP_POR_VERSAO = {4: (56,), 5: (60,), 6: (64,)}
TAM_FACE = 56
TAM_TEXINFO = 72
TAM_TEXDATA = 32
PAGINA_LARGURA, PAGINA_ALTURA = 256, 128
TAM_PAGINA = PAGINA_LARGURA * PAGINA_ALTURA + 256 * 4


@dataclass
class Lump:
    deslocamento: int
    tamanho: int
    versao: int


class Bsp:
    def __init__(self, dados: bytes, nome: str = "") -> None:
        if dados[:4] != ASSINATURA:
            raise ValueError(f"{nome}: não é um BSP do Source (assinatura {dados[:4]!r})")
        self.versao = struct.unpack_from("<i", dados, 4)[0]
        if self.versao != 19:
            raise ValueError(f"{nome}: BSP versão {self.versao}; este leitor foi medido na versão 19 do Xbox")
        self.dados = dados
        self.nome = nome
        self.lumps = []
        for i in range(N_LUMPS):
            o, t, v, _ = struct.unpack_from("<iiii", dados, 8 + i * 16)
            if t and o + t > len(dados):
                raise ValueError(f"{nome}: o lump {i} passa do fim do arquivo")
            self.lumps.append(Lump(o, t, v))

    @classmethod
    def abrir(cls, caminho: Path | str) -> "Bsp":
        caminho = Path(caminho)
        return cls(caminho.read_bytes(), caminho.stem)

    def lump(self, i: int) -> bytes:
        l = self.lumps[i]
        return self.dados[l.deslocamento:l.deslocamento + l.tamanho]

    # ----- os nomes dos materiais
    def materiais(self) -> list[str]:
        texto = self.lump(TEXDATA_TEXTO)
        tabela = self.lump(TEXDATA_TABELA)
        nomes = []
        for k in range(len(tabela) // 4):
            o = struct.unpack_from("<i", tabela, k * 4)[0]
            fim = texto.index(b"\0", o)
            nomes.append(texto[o:fim].decode("ascii", "replace").lower())
        return nomes

    # ----- as faces
    def faces(self) -> list[dict]:
        d = self.lump(FACES)
        saida = []
        for k in range(len(d) // TAM_FACE):
            o = k * TAM_FACE
            plano, lado, no_no, prim_aresta, n_arestas, texinfo, dispinfo = struct.unpack_from("<HBBihhh", d, o)
            luz_ofs = struct.unpack_from("<i", d, o + 20)[0]
            minimo = struct.unpack_from("<ii", d, o + 28)
            tamanho = struct.unpack_from("<ii", d, o + 36)
            saida.append({
                "plano": plano, "lado": lado, "prim_aresta": prim_aresta, "n_arestas": n_arestas, "texinfo": texinfo,
                "dispinfo": dispinfo, "luz_ofs": luz_ofs, "luz_min": minimo, "luz_tam": tamanho,
            })
        return saida

    # ----- os deslocamentos de terreno (HL13, 21/11): no Xbox iguais aos do PC, medido na d1_trainstation_01 (3
    # deslocamentos: o lump 26 com 528 bytes = 3 x 176, o lump 33 com 4.860 = 3 x 81 vértices de 20 bytes, grade 9x9 da
    # potência 3; o lump 48 com 768 = 3 x 128 triângulos)
    def deslocamentos(self) -> list[dict]:
        d = self.lump(DISPINFO)
        saida = []
        for k in range(len(d) // TAM_DISPINFO):
            o = k * TAM_DISPINFO
            inicio = struct.unpack_from("<3f", d, o)
            v0, t0, potencia, _tess, _suave, conteudo = struct.unpack_from("<iiiifi", d, o + 12)
            face = struct.unpack_from("<H", d, o + 36)[0]
            if not 2 <= potencia <= 4:
                raise ValueError(f"deslocamento {k}: potência {potencia}")
            saida.append({"inicio": inicio, "vertice0": v0, "triangulo0": t0, "potencia": potencia,
                          "conteudo": conteudo, "face": face})
        return saida

    def vertices_de_deslocamento(self) -> list[tuple[tuple[float, float, float], float, float]]:
        """(a direção, a distância, o alfa da mistura de texturas) de cada vértice do lump 33."""
        d = self.lump(DISP_VERTS)
        return [(struct.unpack_from("<3f", d, k * 20), *struct.unpack_from("<ff", d, k * 20 + 12)) for k in range(len(d) // 20)]

    def vertices(self) -> list[tuple[float, float, float]]:
        d = self.lump(VERTICES)
        return [struct.unpack_from("<fff", d, k * 12) for k in range(len(d) // 12)]

    # ----- a luz do Xbox
    def paginas_de_luz(self) -> list[tuple[bytes, list[tuple[int, int, int, int]]]]:
        """Cada página: os índices de cor em ordem linear (256x128) e a paleta (R, G, B, A)."""
        d = self.lump(PAGINAS_LUZ)
        if len(d) % TAM_PAGINA:
            raise ValueError(f"{self.nome}: o lump 51 tem {len(d)} bytes, não é múltiplo de {TAM_PAGINA}")
        paginas = []
        for p in range(len(d) // TAM_PAGINA):
            bloco = d[p * TAM_PAGINA:(p + 1) * TAM_PAGINA]
            indices = morton.desfazer(bloco[:PAGINA_LARGURA * PAGINA_ALTURA], PAGINA_LARGURA, PAGINA_ALTURA)
            pal = bloco[PAGINA_LARGURA * PAGINA_ALTURA:]
            paleta = [tuple(pal[i * 4:i * 4 + 4]) for i in range(256)]
            paginas.append((indices, paleta))
        return paginas

    def info_paginas_de_luz(self) -> list[dict]:
        d = self.lump(INFO_PAGINAS_LUZ)
        saida = []
        for k in range(len(d) // 8):
            pagina, x, y, _pad, r, g, b, e = struct.unpack_from("<BBBBBBBb", d, k * 8)
            saida.append({"pagina": pagina, "x": x, "y": y, "media": (r, g, b, e)})
        return saida

    # ----- a geometria (HL3)
    def arestas(self) -> list[tuple[int, int]]:
        d = self.lump(ARESTAS)
        return [struct.unpack_from("<HH", d, k * 4) for k in range(len(d) // 4)]

    def surfedges(self) -> list[int]:
        d = self.lump(SURFEDGES)
        return list(struct.unpack_from(f"<{len(d) // 4}i", d, 0))

    def texinfos(self) -> list[dict]:
        d = self.lump(TEXINFO)
        saida = []
        for k in range(len(d) // TAM_TEXINFO):
            v = struct.unpack_from("<16f", d, k * TAM_TEXINFO)
            flags, texdata = struct.unpack_from("<ii", d, k * TAM_TEXINFO + 64)
            # s e t: a textura; lm_s e lm_t: a luz (o luxel u = lm_s·p + lm_s.w - luz_min[0], medido em 20/11)
            saida.append({"s": v[0:4], "t": v[4:8], "lm_s": v[8:12], "lm_t": v[12:16], "flags": flags, "texdata": texdata})
        return saida

    def texdatas(self) -> list[dict]:
        d = self.lump(TEXDATA)
        nomes = self.materiais()
        saida = []
        for k in range(len(d) // TAM_TEXDATA):
            _r, _g, _b, nome_id, w, h, _vw, _vh = struct.unpack_from("<3fi4i", d, k * TAM_TEXDATA)
            saida.append({"material": nomes[nome_id], "largura": w, "altura": h})
        return saida

    def modelos(self) -> list[dict]:
        d = self.lump(MODELOS)
        saida = []
        for k in range(len(d) // 48):
            v = struct.unpack_from("<9f3i", d, k * 48)
            saida.append({"min": v[0:3], "max": v[3:6], "origem": v[6:9], "no_cabeca": v[9], "prim_face": v[10], "n_faces": v[11]})
        return saida

    def planos(self) -> list[tuple[float, float, float, float]]:
        d = self.lump(PLANOS)
        return [struct.unpack_from("<4f", d, k * 20) for k in range(len(d) // 20)]

    def nos(self) -> list[tuple[int, int, int]]:
        """(plano, filho da frente, filho de trás); filho negativo = folha -(n + 1)."""
        d = self.lump(NOS)
        return [struct.unpack_from("<3i", d, k * 32) for k in range(len(d) // 32)]

    def folhas(self) -> list[dict]:
        d = self.lump(FOLHAS)
        tam = TAM_FOLHA
        if len(d) % tam:
            raise ValueError(f"{self.nome}: o lump das folhas ({len(d)} bytes) não é múltiplo de {tam}")
        saida = []
        for k in range(len(d) // tam):
            conteudo, cluster, area_flags = struct.unpack_from("<ihH", d, k * tam)
            prim, n = struct.unpack_from("<HH", d, k * tam + 20)
            # o cubo de luz da folha (CompressedLightCube do v19: 6 cores RGB com expoente, de +x, -x, +y, -y, +z, -z),
            # em luz linear; os props são acesos por ele (tools/hl2/props.py)
            cubo = []
            for i in range(6):
                r, g, b, e = struct.unpack_from("<BBBb", d, k * tam + 30 + 4 * i)
                cubo.append((r * 2.0 ** e, g * 2.0 ** e, b * 2.0 ** e))
            saida.append({"conteudo": conteudo, "cluster": cluster, "area": area_flags & 0x1FF, "prim_face": prim, "n_faces": n,
                          "cubo": cubo})
        return saida

    def leaffaces(self) -> list[int]:
        d = self.lump(LEAFFACES)
        return list(struct.unpack_from(f"<{len(d) // 2}H", d, 0))

    def folha_do_ponto(self, p: tuple[float, float, float]) -> int:
        planos, nos = self.planos(), self.nos()
        n = self.modelos()[0]["no_cabeca"]
        while n >= 0:
            plano, frente, tras = nos[n]
            nx, ny, nz, dist = planos[plano]
            n = frente if nx * p[0] + ny * p[1] + nz * p[2] - dist >= 0 else tras
        return -(n + 1)

    def areas_das_faces(self) -> dict[int, set[int]]:
        """As áreas em que cada face do mundo aparece (pelas folhas)."""
        lf = self.leaffaces()
        saida: dict[int, set[int]] = {}
        for f in self.folhas():
            for k in range(f["prim_face"], f["prim_face"] + f["n_faces"]):
                saida.setdefault(lf[k], set()).add(f["area"])
        return saida

    def overlays(self) -> list[dict]:
        """Os cartazes, as placas e as manchas das paredes (os info_overlay, que o compilador tira das entidades e grava
        no lump 45). O registro do Xbox é o do PC, 352 bytes (medido em 21/11: 9.856 bytes = 28 na estação 01): id,
        texinfo (i16), faces e ordem (u16: 14 bits de faces, 2 da ordem), 64 faces, U (início, fim), V (início, fim), os
        4 cantos no plano da base (x, y), a origem e a normal. O U da base vai no z dos três primeiros cantos (como no
        PC); o V é normal x U."""
        d = self.lump(OVERLAYS)
        saida = []
        for o in range(0, len(d) - TAM_OVERLAY + 1, TAM_OVERLAY):
            nid, texinfo, fc = struct.unpack_from("<ihH", d, o)
            n_faces = fc & 0x3FFF
            cantos = [struct.unpack_from("<3f", d, o + 280 + 12 * i) for i in range(4)]
            saida.append({
                "id": nid, "texinfo": texinfo, "ordem": fc >> 14,
                "faces": list(struct.unpack_from("<64i", d, o + 8)[:min(n_faces, 64)]),
                "u": struct.unpack_from("<2f", d, o + 264), "v": struct.unpack_from("<2f", d, o + 272),
                "cantos": [(c[0], c[1]) for c in cantos], "base_u": (cantos[0][2], cantos[1][2], cantos[2][2]),
                "origem": struct.unpack_from("<3f", d, o + 328), "normal": struct.unpack_from("<3f", d, o + 340),
            })
        return saida

    def entidades_lista(self) -> list[dict[str, str]]:
        import re
        lista = []
        for bloco in re.findall(r"\{([^{}]*)\}", self.entidades()):
            lista.append(dict(re.findall(r'"([^"]*)"\s+"([^"]*)"', bloco)))
        return lista

    def props_estaticos_lista(self) -> list[dict]:
        """Os props estáticos (o 'sprp' do game lump): o modelo, a posição, os ângulos e a pele."""
        d = self.lump(GAME_LUMP)
        if not d:
            return []
        n = struct.unpack_from("<i", d, 0)[0]
        base = self.lumps[GAME_LUMP].deslocamento
        for g in range(n):
            gid, _flags, versao, ofs, tam = struct.unpack_from("<iHHii", d, 4 + g * 16)
            if gid != 0x73707270:
                continue
            o = ofs - base
            n_nomes = struct.unpack_from("<i", d, o)[0]
            nomes = [d[o + 4 + k * 128:o + 4 + (k + 1) * 128].split(b"\0")[0].decode("latin-1").lower() for k in range(n_nomes)]
            o += 4 + n_nomes * 128
            n_folhas = struct.unpack_from("<i", d, o)[0]
            o += 4 + n_folhas * 2
            n_props = struct.unpack_from("<i", d, o)[0]
            o += 4
            if n_props == 0:
                return []
            passo = (ofs - base + tam - o) // n_props
            if passo not in TAM_PROP_POR_VERSAO.get(versao, ()):
                raise ValueError(f"{self.nome}: o prop estático da versão {versao} mediu {passo} bytes (não medido)")
            props = []
            for k in range(n_props):
                q = o + k * passo
                ox, oy, oz, ax, ay, az = struct.unpack_from("<6f", d, q)
                tipo, = struct.unpack_from("<H", d, q + 24)
                pele, = struct.unpack_from("<i", d, q + 32)
                props.append({"modelo": nomes[tipo], "origem": (ox, oy, oz), "angulos": (ax, ay, az), "pele": pele})
            return props
        return []

    # ----- o resto
    def pacote_embutido(self) -> bytes:
        return self.lump(PACOTE_XBOX)

    def entidades(self) -> str:
        return self.lump(ENTIDADES).rstrip(b"\0").decode("latin-1")

    def props_estaticos(self) -> int:
        d = self.lump(GAME_LUMP)
        if not d:
            return 0
        n = struct.unpack_from("<i", d, 0)[0]
        base = self.lumps[GAME_LUMP].deslocamento
        for g in range(n):
            gid, _flags, _ver, ofs, tam = struct.unpack_from("<iHHii", d, 4 + g * 16)
            if gid == 0x73707270:  # 'sprp'
                o = ofs - base
                n_nomes = struct.unpack_from("<i", d, o)[0]
                o += 4 + n_nomes * 128
                n_folhas = struct.unpack_from("<i", d, o)[0]
                o += 4 + n_folhas * 2
                return struct.unpack_from("<i", d, o)[0]
        return 0

    def medidas(self) -> dict:
        faces = self.faces()
        return {
            "mapa": self.nome,
            "versao": self.versao,
            "bytes": len(self.dados),
            "faces": len(faces),
            "triangulos_do_mundo": sum(max(0, f["n_arestas"] - 2) for f in faces),
            "vertices": len(self.lump(VERTICES)) // 12,
            "materiais": len(self.materiais()),
            "texinfo": len(self.lump(TEXINFO)) // TAM_TEXINFO,
            "props_estaticos": self.props_estaticos(),
            "entidades": self.entidades().count('"classname"'),
            "paginas_de_luz": len(self.lump(PAGINAS_LUZ)) // TAM_PAGINA,
            "info_paginas_de_luz": len(self.lump(INFO_PAGINAS_LUZ)) // 8,
            "lump8_luz_pc_bytes": self.lumps[LUZ_PC].tamanho,
            "pacote_embutido_bytes": self.lumps[PACOTE_XBOX].tamanho,
            "areas": len(self.lump(AREAS)) // 12,
            "areaportais": len(self.lump(AREAPORTAIS)) // 12,
        }


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    if len(argv) < 2:
        print(__doc__)
        return 2
    print(json.dumps(Bsp.abrir(argv[1]).medidas(), indent=1, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
