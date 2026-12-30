"""HL5 (lado do PC): a colisão do mapa a partir dos sólidos do BSP (os brushes), para a engine do PS2.

Medido em 21/11 na d1_trainstation_01: o lump 18 (brushes, 12 bytes: o primeiro lado, os lados, o conteúdo) e o lump 19
(os lados, 8 bytes: o plano, o texinfo, o deslocamento, o chanfro) têm o layout do PC; os 2.122 sólidos somam exatamente
os 16.456 lados. A folha da versão 19 guarda o primeiro sólido e o número deles nos bytes 24 e 26 (lump 17: u16).

Os sólidos de cada modelo saem das folhas da árvore dele (o nó cabeça do modelo): o modelo 0 é o mundo; os outros são
as entidades de pincel (o trem do jogador, as portas). Entram os que barram o jogador (a máscara MASK_PLAYERSOLID do
Source: sólido, janela, grade, o clip do jogador e o clip de monstro fica fora) e que tocam a caixa das áreas pedidas.

Cada sólido sai com a caixa (pelos planos axiais, que o compilador sempre põe) e, quando não é uma caixa, com os planos
dele (a engine testa o sólido convexo); no espaço do porte (Y para cima, metros).

Uso: python tools/hl2/colisao.py <mapa> [área ...]
Saída: 03_CONVERTIDO/mapas/<mapa>/colisao_<áreas>.json
"""
from __future__ import annotations

import json
import struct
import sys
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import config, eixos, mapa
from tools.hl2.bsp import Bsp

BRUSHES, LADOS, FOLHA_BRUSHES = 18, 19, 17
SOLIDO, JANELA, GRADE, CLIP_JOGADOR = 0x1, 0x2, 0x8, 0x10000
MASCARA_JOGADOR = SOLIDO | JANELA | GRADE | CLIP_JOGADOR
CLASSES_SEM_COLISAO = ("trigger_", "func_clip_vphysics", "func_areaportal", "func_occluder", "func_illusionary")
POL = 0.0254


def _folhas_do_modelo(nos, cabeca: int) -> list[int]:
    folhas, pilha = [], [cabeca]
    while pilha:
        n = pilha.pop()
        if n < 0:
            folhas.append(-n - 1)
            continue
        _plano, a, b = nos[n]
        pilha += [a, b]
    return folhas


def solidos(bsp: Bsp) -> tuple[list[dict], list[list[tuple[int, int]]]]:
    d = bsp.lump(BRUSHES)
    brushes = [dict(zip(("prim", "n", "conteudo"), struct.unpack_from("<iii", d, k * 12))) for k in range(len(d) // 12)]
    dl = bsp.lump(LADOS)
    lados = [struct.unpack_from("<Hhhh", dl, k * 8) for k in range(len(dl) // 8)]
    if sum(b["n"] for b in brushes) != len(lados):
        raise ValueError(f"{bsp.nome}: os lados dos sólidos não fecham com o lump 19")
    return brushes, lados


def exportar(nome: str, areas: set[int]) -> dict:
    bsp = Bsp.abrir(config.ARQUIVOS / "disco" / "maps" / f"{nome}.bsp")
    brushes, lados = solidos(bsp)
    planos, nos, modelos = bsp.planos(), bsp.nos(), bsp.modelos()
    dfol = bsp.lump(10)
    dfb = bsp.lump(FOLHA_BRUSHES)
    folha_brushes = struct.unpack_from(f"<{len(dfb) // 2}H", dfb, 0)
    folhas = bsp.folhas()
    # a caixa das áreas pedidas, pelas folhas delas (as folhas guardam a caixa em shorts nos bytes 8 e 14)
    caixas = [(struct.unpack_from("<3h", dfol, k * 56 + 8), struct.unpack_from("<3h", dfol, k * 56 + 14))
              for k, f in enumerate(folhas) if f["area"] in areas]
    amin = [min(c[0][i] for c in caixas) for i in range(3)]
    amax = [max(c[1][i] for c in caixas) for i in range(3)]
    donos: dict[int, str] = {}
    por_modelo = {0: "mundo"}
    fora: set[int] = set()
    origem_do_dono: dict[str, tuple] = {"mundo": (0.0, 0.0, 0.0)}
    for e in bsp.entidades_lista():
        m = e.get("model", "")
        if m.startswith("*"):
            por_modelo[int(m[1:])] = e.get("targetname") or e.get("classname")
            # os sólidos de uma entidade com origem (o trem, as portas) ficam no espaço dela: soma-se a origem
            origem_do_dono[por_modelo[int(m[1:])]] = tuple(float(x) for x in e.get("origin", "0 0 0").split())
            # os gatilhos e o clip só da física não barram o jogador
            if e.get("classname", "").startswith(CLASSES_SEM_COLISAO):
                fora.add(int(m[1:]))
    # as entidades primeiro: as folhas do mundo também apontam para os sólidos delas (o trem do jogador saía como "mundo")
    # e os gatilhos por último: os presos no trem apontam para os sólidos dele e os marcavam como "sem colisão"
    for k, dono in sorted(por_modelo.items(), key=lambda kv: (kv[0] in fora, kv[0] == 0)):
        if k in fora:
            for f in _folhas_do_modelo(nos, modelos[k]["no_cabeca"]):
                prim, n = struct.unpack_from("<HH", dfol, f * 56 + 24)
                for b in folha_brushes[prim:prim + n]:
                    donos.setdefault(b, None)
            continue
        for f in _folhas_do_modelo(nos, modelos[k]["no_cabeca"]):
            prim, n = struct.unpack_from("<HH", dfol, f * 56 + 24)
            for b in folha_brushes[prim:prim + n]:
                donos.setdefault(b, dono)
    saida, n_caixas, n_planos = [], 0, 0
    for k, b in enumerate(brushes):
        if not b["conteudo"] & MASCARA_JOGADOR or donos.get(k) is None:
            continue
        mn, mx, outros = [None] * 3, [None] * 3, []
        o = origem_do_dono.get(donos[k], (0.0, 0.0, 0.0))
        for plano, _ti, _disp, chanfro in lados[b["prim"]:b["prim"] + b["n"]]:
            nx, ny, nz, dist = planos[plano]
            dist += nx * o[0] + ny * o[1] + nz * o[2]
            eixo = next((i for i, c in enumerate((nx, ny, nz)) if abs(c) > 0.9999), None)
            if eixo is not None:
                if (nx, ny, nz)[eixo] > 0:
                    mx[eixo] = dist
                else:
                    mn[eixo] = -dist
            elif not chanfro:
                outros.append((nx, ny, nz, dist))
        if None in mn or None in mx:
            continue
        if any(mx[i] < amin[i] or mn[i] > amax[i] for i in range(3)):
            continue
        cantos = [eixos.ponto(x, y, z) for x in (mn[0], mx[0]) for y in (mn[1], mx[1]) for z in (mn[2], mx[2])]
        item = {"dono": donos[k], "conteudo": b["conteudo"],
                "caixa_m": {"min": [round(min(c[i] for c in cantos), 4) for i in range(3)],
                            "max": [round(max(c[i] for c in cantos), 4) for i in range(3)]}}
        if outros:
            item["planos"] = [[*[round(v, 5) for v in eixos.direcao(nx, ny, nz)], round(dist * POL, 4)] for nx, ny, nz, dist in outros]
            n_planos += 1
        else:
            n_caixas += 1
        saida.append(item)
    rel = {"mapa": nome, "areas": sorted(areas), "solidos": len(saida), "caixas": n_caixas, "convexos_com_planos": n_planos,
           "planos_extras": sum(len(s.get("planos", [])) for s in saida),
           "por_dono": {}, "caixa_das_areas_pol": {"min": amin, "max": amax}}
    for s in saida:
        rel["por_dono"][s["dono"]] = rel["por_dono"].get(s["dono"], 0) + 1
    destino = config.CONVERTIDO / "mapas" / nome / f"colisao_{'_'.join(str(a) for a in sorted(areas))}.json"
    destino.write_text(json.dumps({"relatorio": rel, "solidos": saida}, indent=0, ensure_ascii=False), encoding="utf-8")
    return rel


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    if len(argv) < 2:
        print(__doc__)
        return 2
    areas = {int(a) for a in argv[2:]} or {mapa.area_inicial(Bsp.abrir(config.ARQUIVOS / "disco" / "maps" / f"{argv[1]}.bsp"))}
    r = exportar(argv[1], areas)
    r["por_dono"] = dict(sorted(r["por_dono"].items(), key=lambda kv: -kv[1])[:12])
    print(json.dumps(r, indent=1, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
