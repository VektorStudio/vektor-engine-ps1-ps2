"""HE5: o trajeto de um trem do mapa (func_tracktrain pelos path_track) para a engine do PS2 mover o vagão com o jogador.

O trem do jogador no começo da d1_trainstation_01 é o intro_train_2 (medido em 21/11): a caixa *123 com 326 faces (a
casca do vagão), e presos nele (parentname) os bancos, os bagageiros, as luminárias, a porta (train_door_1), os dois
cidadãos e os gatilhos da cena. A sala isolada da área 14 é a cópia que o Xbox usa só para juntar as imagens
(script_intro). No editor ele está parado em (-5360, -1856, -31); no jogo ele nasce no primeiro path_track (o "target") e
anda até o último. O intro_train_3 para no path_0 (SetSpeed 0) e não leva o jogador.

Saída: 03_CONVERTIDO/mapas/<mapa>/trajeto_<trem>.json com:
  - os pontos do caminho (no espaço do porte: Y para cima, metros), a distância acumulada, a guinada de cada trecho, os
    eventos "OnPass" de cada ponto (o tremor, a porta da área) e a velocidade máxima (startspeed, polegadas/s -> m/s);
  - o trem: a origem no editor, a caixa e os filhos (o nome, a classe, o modelo e a posição relativa à origem, para a
    engine prender cada um no vagão);
  - as áreas do mapa por onde o caminho passa (amostradas a cada 64 polegadas, na altura do olho).

Uso: python tools/hl2/trajeto.py <mapa> <trem>   (ex.: d1_trainstation_01 intro_train_2)
"""
from __future__ import annotations

import json
import math
import sys
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import config, eixos
from tools.hl2.bsp import Bsp

POL = 0.0254
OLHO_POL = 64


def caminho(entidades: list[dict], primeiro: str) -> list[dict]:
    por_nome = {e.get("targetname"): e for e in entidades if e.get("classname") == "path_track"}
    saida, nome, vistos = [], primeiro, set()
    while nome and nome in por_nome and nome not in vistos:
        vistos.add(nome)
        e = por_nome[nome]
        saida.append(e)
        nome = e.get("target")
    return saida


def montar(mapa: str, trem: str) -> dict:
    bsp = Bsp.abrir(config.ARQUIVOS / "disco" / "maps" / f"{mapa}.bsp")
    es = bsp.entidades_lista()
    t = next(e for e in es if e.get("targetname") == trem and e.get("classname") == "func_tracktrain")
    origem = tuple(float(x) for x in t["origin"].split())
    mod = bsp.modelos()[int(t["model"][1:])]
    pontos = caminho(es, t["target"])
    if len(pontos) < 2:
        raise ValueError(f"{trem}: o caminho tem {len(pontos)} ponto(s)")
    lista, dist = [], 0.0
    folhas = bsp.folhas()
    areas: set[int] = set()
    for i, p in enumerate(pontos):
        o = tuple(float(x) for x in p["origin"].split())
        if i:
            a = tuple(float(x) for x in pontos[i - 1]["origin"].split())
            seg = math.dist(a, o)
            for k in range(int(seg // 64) + 1):
                q = tuple(a[j] + (o[j] - a[j]) * k * 64 / max(seg, 1) for j in range(3))
                ar = folhas[bsp.folha_do_ponto((q[0], q[1], q[2] + OLHO_POL))]["area"]
                if ar:
                    areas.add(ar)
            dist += seg
        prox = pontos[i + 1] if i + 1 < len(pontos) else None
        if prox:
            b = tuple(float(x) for x in prox["origin"].split())
            guinada = math.degrees(math.atan2(b[1] - o[1], b[0] - o[0]))
        lista.append({"nome": p["targetname"], "posicao_m": [round(v, 4) for v in eixos.ponto(*o)],
                      "distancia_m": round(dist * POL, 3), "guinada_source_graus": round(guinada, 2),
                      "ao_passar": p.get("OnPass")})
    filhos = []
    for e in es:
        if e.get("parentname") != trem or "origin" not in e:
            continue
        o = tuple(float(x) for x in e["origin"].split())
        filhos.append({"nome": e.get("targetname"), "classe": e["classname"], "modelo": e.get("model"),
                       "relativo_m": [round(v, 4) for v in eixos.ponto(*(o[i] - origem[i] for i in range(3)))],
                       "angulos": e.get("angles", "0 0 0")})
    saida = {
        "mapa": mapa, "trem": trem, "origem_no_editor_m": [round(v, 4) for v in eixos.ponto(*origem)],
        "caixa_pol": {"min": mod["min"], "max": mod["max"]}, "faces_da_casca": mod["n_faces"],
        "velocidade_max_m_s": round(float(t.get("startspeed", "0")) * POL, 3),
        "som_andando": t.get("MoveSound"), "som_parando": t.get("StopSound"),
        "comprimento_m": round(dist * POL, 3), "pontos": lista, "filhos": filhos, "areas_no_caminho": sorted(areas),
    }
    destino = config.CONVERTIDO / "mapas" / mapa / f"trajeto_{trem}.json"
    destino.parent.mkdir(parents=True, exist_ok=True)
    destino.write_text(json.dumps(saida, indent=1, ensure_ascii=False), encoding="utf-8")
    return saida


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    if len(argv) < 3:
        print(__doc__)
        return 2
    r = montar(argv[1], argv[2])
    print(json.dumps({k: v for k, v in r.items() if k not in ("pontos", "filhos")} | {"pontos": len(r["pontos"]), "filhos": len(r["filhos"])}, indent=1, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
