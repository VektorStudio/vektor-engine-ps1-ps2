"""HL16: as formas de colisão dos props (o .phx do Xbox) para a física própria do PS2 (fisica.c, HL10).

Decifrado em 21/11/2026 no props_c17/oildrum001.phx e conferido nos .phx de props do disco:
  - o cabeçalho é o do .phy do PC (16 bytes): o tamanho (16), o id, o número de sólidos e o checksum do .mdl;
  - cada sólido: o tamanho (int) e o bloco "VPHY" (28 bytes: "VPHY", a versão 0x100, o tipo, o tamanho da superfície,
    a área de arrasto por eixo e o mapa de eixos), seguido da superfície compacta do IVP (o formato que a comunidade
    documentou para o .phy): o centro de massa, a inércia, o raio, o tamanho, o deslocamento da raiz da árvore de
    peças e "IVPS"; cada folha da árvore (28 bytes por nó: o filho da direita, a peça, o centro, o raio) aponta para uma
    peça convexa (16 bytes: os pontos, o dado do cliente, as flags com o tamanho/16 nos 24 bits de cima, os
    triângulos); o triângulo tem 16 bytes (o índice e 3 arestas de 4 bytes, o ponto nos 16 bits de baixo); o ponto tem
    16 bytes (x, y, z em metros no espaço do IVP: o Y para baixo; no Source x = x, y = z, z = -y);
  - depois dos sólidos, no Xbox, as propriedades em binário (no PC é texto). Num prop de um sólido são 16 bytes:
    1, 0, 4, 1, um u16 que cresce com o tamanho (não decifrado), a massa em float16, 0, 0xFF, o material da superfície
    (o índice na lista de scripts/surfaceproperties*.txt pela ordem do manifesto) e 0xFF x 5. Medido: o barril 30 kg e
    metal_barrel, a lata 1 kg e popcan, a geladeira 250 kg, o sofá 251, a lixeira 20. Os props com mais campos e os
    corpos (ragdolls, com os nomes dos ossos de cada peça) guardam o resto cru, para decifrar com o HL10.
Conferido: os 18 pontos do barril dão o raio de 14 pol e a altura de 45 pol do modelo.

Uso: python tools/hl2/colisao_props.py <mapa> [...]   (grava 03_CONVERTIDO/colisao_props/<modelo>.json e o resumo)
"""
from __future__ import annotations

import json
import re
import struct
import sys
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import config, eixos
from tools.hl2.sequencias import meio

TAM_NO_ARVORE, TAM_CAB_PECA, TAM_TRI, TAM_PONTO, TAM_VPHY = 28, 16, 16, 16, 28
POL_POR_METRO = 1 / 0.0254


def ivp_para_source(p) -> tuple[float, float, float]:
    """Do espaço do IVP (metros, Y para baixo) para o do Source (polegadas, Z para cima)."""
    return (p[0] * POL_POR_METRO, p[2] * POL_POR_METRO, -p[1] * POL_POR_METRO)


def _pecas(d: bytes, sup: int, raiz: int) -> list[int]:
    """As peças convexas pelas folhas da árvore (a folha tem o filho da direita em 0)."""
    saida, pilha = [], [sup + raiz]
    while pilha:
        no = pilha.pop()
        direita, peca = struct.unpack_from("<ii", d, no)
        if direita == 0:
            saida.append(no + peca)
        else:
            pilha.extend((no + direita, no + TAM_NO_ARVORE))
    return sorted(saida)


def ler_phx(d: bytes) -> dict:
    cab, _id, n, checksum = struct.unpack_from("<iiiI", d, 0)
    if cab != 16:
        raise ValueError(f".phx com cabeçalho de {cab} bytes")
    o = 16
    solidos = []
    for s in range(n):
        tam = struct.unpack_from("<i", d, o)[0]
        if d[o + 4:o + 8] != b"VPHY":
            raise ValueError(f"sólido {s} em 0x{o:X} sem VPHY")
        sup = o + 4 + TAM_VPHY
        centro = struct.unpack_from("<3f", d, sup)
        inercia = struct.unpack_from("<3f", d, sup + 12)
        raio, _tam, raiz = struct.unpack_from("<fIi", d, sup + 24)
        if d[sup + 44:sup + 48] != b"IVPS":
            raise ValueError(f"sólido {s}: a superfície não termina em IVPS")
        pecas = []
        for p in _pecas(d, sup, raiz):
            o_pts, _cliente, flags, n_tri = struct.unpack_from("<iiIh", d, p)
            if (flags >> 8) * 16 < TAM_CAB_PECA + n_tri * TAM_TRI:
                raise ValueError(f"sólido {s}: peça em 0x{p:X} menor que os {n_tri} triângulos")
            tris = []
            for t in range(n_tri):
                tris.append(tuple(struct.unpack_from("<I", d, p + TAM_CAB_PECA + t * TAM_TRI + 4 + 4 * k)[0] & 0xFFFF
                                  for k in range(3)))
            usados = sorted({i for tri in tris for i in tri})
            novo = {v: k for k, v in enumerate(usados)}
            pontos = [ivp_para_source(struct.unpack_from("<3f", d, p + o_pts + i * TAM_PONTO)) for i in usados]
            pecas.append({"pontos_pol": pontos, "triangulos": [tuple(novo[i] for i in tri) for tri in tris]})
        solidos.append({"centro_de_massa_pol": ivp_para_source(centro), "inercia": inercia, "raio_m": raio,
                        "pecas": pecas})
        o += 4 + tam
    resto = d[o:]
    props: dict = {"cru": resto.hex()}
    if n == 1 and len(resto) >= 12 and resto[:4] == b"\x01\x00\x04\x01":
        props = {"massa_kg": meio(struct.unpack_from("<H", resto, 6)[0]), "material_indice": resto[10],
                 "cru": resto.hex()}
    elif n > 1:
        props["ossos"] = [s.decode("latin-1") for s in re.findall(rb"valvebiped\.[a-z0-9_]+", resto)]
    return {"checksum": checksum, "solidos": solidos, "propriedades": props}


_MATERIAIS = None


def materiais_de_superficie() -> list[str]:
    """Os nomes das superfícies na ordem dos arquivos do manifesto (o índice do .phx)."""
    global _MATERIAIS
    if _MATERIAIS is None:
        pasta = config.ARQUIVOS / "zip0_xbox"
        man = (pasta / "scripts" / "surfaceproperties_manifest.txt").read_text(encoding="latin-1")
        nomes = []
        for arq in re.findall(r'"file"\s+"([^"]+)"', man):
            t = re.sub(r"//[^\n]*", "", (pasta / arq).read_text(encoding="latin-1"))
            nomes += re.findall(r'"([^"]+)"\s*\{', t)
        _MATERIAIS = nomes
    return _MATERIAIS


def converter_modelo(modelo: str) -> dict | None:
    """03_CONVERTIDO/colisao_props/<modelo>.json: cada peça convexa no espaço do porte (metros, Y para cima)."""
    rel = modelo.replace("\\", "/").lower().removeprefix("models/").removesuffix(".mdl")
    arq = config.ARQUIVOS / "zip0_xbox" / "models" / f"{rel}.phx"
    if not arq.exists():
        return None
    phx = ler_phx(arq.read_bytes())
    # (21/11, medido nos 393 props de um sólido do capítulo contra a caixa da malha, as 48 trocas de eixo testadas)
    # com o osso da raiz na identidade a forma já está no espaço do modelo (96,5% dos pontos a até 1 pol da caixa);
    # com o osso da raiz girado, seja qual for o giro, a forma precisa girar -90° em Z: (x, y, z) -> (y, -x, z)
    # (91,1% nos 24 com o osso girado em X, 100% no w_crowbar e no w_package). Os corpos (mais de um sólido) ficam
    # no espaço do osso de cada peça, a conferir no HL10.
    from tools.hl2 import mdl
    raiz = mdl.ler_ossos(arq.with_suffix(".mdl").read_bytes())[0].pose_para_osso
    girado = any(abs(raiz[i] - v) > 1e-3 for i, v in zip((0, 1, 2, 4, 5, 6, 8, 9, 10), (1, 0, 0, 0, 1, 0, 0, 0, 1)))
    if girado and len(phx["solidos"]) == 1:
        for s in phx["solidos"]:
            s["centro_de_massa_pol"] = (s["centro_de_massa_pol"][1], -s["centro_de_massa_pol"][0], s["centro_de_massa_pol"][2])
            for pc in s["pecas"]:
                pc["pontos_pol"] = [(p[1], -p[0], p[2]) for p in pc["pontos_pol"]]
    nomes = materiais_de_superficie()
    pr = phx["propriedades"]
    if "material_indice" in pr:
        i = pr["material_indice"]
        pr["material"] = nomes[i] if i < len(nomes) else None
    saida = {"modelo": rel, "eixo": "y_cima", "propriedades": pr, "osso_da_raiz_girado": girado,
             "espaco": "modelo" if len(phx["solidos"]) == 1 else "osso de cada peça (a conferir no HL10)", "solidos": []}
    for s in phx["solidos"]:
        saida["solidos"].append({
            "centro_de_massa_m": [round(v, 4) for v in eixos.ponto(*s["centro_de_massa_pol"])],
            "pecas": [{"pontos_m": [[round(v, 4) for v in eixos.ponto(*p)] for p in pc["pontos_pol"]],
                       "triangulos": pc["triangulos"]} for pc in s["pecas"]]})
    destino = config.CONVERTIDO / "colisao_props" / f"{rel}.json"
    destino.parent.mkdir(parents=True, exist_ok=True)
    destino.write_text(json.dumps(saida, ensure_ascii=False), encoding="utf-8")
    return {"modelo": rel, "solidos": len(phx["solidos"]), "pecas": sum(len(s["pecas"]) for s in phx["solidos"]),
            "pontos": sum(len(p["pontos_pol"]) for s in phx["solidos"] for p in s["pecas"]),
            "massa_kg": pr.get("massa_kg"), "material": pr.get("material")}


def converter_mapa(mapa_nome: str) -> dict:
    from tools.hl2 import porte, props
    from tools.hl2.bsp import Bsp
    bsp = Bsp.abrir(config.ARQUIVOS / "disco" / "maps" / f"{mapa_nome}.bsp")
    lista = props.props_do_mapa(bsp, porte.todas_as_areas(mapa_nome))
    modelos = {}
    for p in lista:
        rel = p["modelo"].replace("\\", "/").lower().removeprefix("models/").removesuffix(".mdl")
        item = modelos.setdefault(rel, {"usos": 0, "fisico": False})
        item["usos"] += 1
        item["fisico"] |= p["fonte"].startswith("prop_physics")
    feitos, sem = [], []
    for rel, info in sorted(modelos.items()):
        r = converter_modelo(rel)
        if r is None:
            sem.append(rel)
        else:
            feitos.append(r | info)
    resumo = {"mapa": mapa_nome, "modelos": len(modelos), "com_forma": len(feitos), "sem_phx": sem,
              "fisicos": sum(1 for f in feitos if f["fisico"]), "pecas": sum(f["pecas"] for f in feitos),
              "modelos_feitos": feitos}
    destino = config.CONVERTIDO / "colisao_props" / f"_{mapa_nome}.json"
    destino.parent.mkdir(parents=True, exist_ok=True)
    destino.write_text(json.dumps(resumo, ensure_ascii=False, indent=1), encoding="utf-8")
    return {k: v for k, v in resumo.items() if k not in ("modelos_feitos", "sem_phx")} | {"sem_phx": len(sem)}


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    if len(argv) < 2:
        print(__doc__)
        return 2
    for m in argv[1:]:
        print(json.dumps(converter_mapa(m), ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
