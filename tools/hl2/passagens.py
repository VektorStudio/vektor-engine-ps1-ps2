"""HL12 (lado do PC): as passagens entre os mapas do Half-Life 2 do Xbox.

Cada passagem é um `trigger_changelevel` (um sólido do BSP, com o mapa de destino e o nome do marco) e um
`info_landmark` com o mesmo nome nos dois mapas. O jogador entra no mapa seguinte na mesma posição em relação ao marco:
destino = marco_no_destino + (posição - marco_na_origem). As flags do Source: 2 = só por entrada do roteiro (não pelo
toque), 4 = volta ao capítulo anterior. O gatilho que aponta para o próprio mapa (sobra do editor) fica de fora.

O carregamento é o curto, como no Xbox (decisão do usuário, 21/11): a tela de LOADING entre os mapas.

Uso: python tools/hl2/passagens.py [mapa ...]   (sem mapa: o capítulo 1, d1_trainstation_01 a 06)
Saída: 03_CONVERTIDO/mapas/passagens.json e uma linha por passagem no terminal.
"""
from __future__ import annotations

import json
import sys
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import config
from tools.hl2.bsp import Bsp

CAPITULO_1 = [f"d1_trainstation_0{i}" for i in range(1, 7)]
SO_POR_ENTRADA, VOLTA_CAPITULO = 2, 4
SOLIDO = 0x1  # CONTENTS_SOLID do Source
POL_M = 0.0254


def _vetor(texto: str) -> tuple[float, float, float]:
    x, y, z = (float(v) for v in texto.split())
    return x, y, z


def ler_mapa(nome: str) -> dict:
    """Os gatilhos de troca de mapa e os marcos de um mapa (em polegadas do Source)."""
    bsp = Bsp.abrir(config.ARQUIVOS / "disco" / "maps" / f"{nome}.bsp")
    modelos = bsp.modelos()
    marcos, gatilhos = {}, []
    for e in bsp.entidades_lista():
        c = e.get("classname", "")
        if c == "info_landmark" and e.get("targetname"):
            marcos[e["targetname"]] = _vetor(e.get("origin", "0 0 0"))
        elif c == "trigger_changelevel" and e.get("model", "").startswith("*"):
            mod = modelos[int(e["model"][1:])]
            o = _vetor(e.get("origin", "0 0 0"))
            flags = int(e.get("spawnflags", "0") or 0)
            gatilhos.append({
                "destino": e.get("map", ""), "marco": e.get("landmark", ""), "nome": e.get("targetname"),
                "caixa_min": [mod["min"][i] + o[i] for i in range(3)], "caixa_max": [mod["max"][i] + o[i] for i in range(3)],
                "pelo_toque": not flags & SO_POR_ENTRADA, "volta_capitulo": bool(flags & VOLTA_CAPITULO),
            })
    return {"marcos": marcos, "gatilhos": gatilhos, "bsp": bsp}


def montar(mapas: list[str]) -> dict:
    lidos = {m: ler_mapa(m) for m in mapas}
    passagens, problemas, avisos = [], [], []
    for origem, dados in lidos.items():
        for g in dados["gatilhos"]:
            if g["destino"] == origem:
                continue  # sobra do editor: o gatilho que leva ao próprio mapa
            p = {"de": origem, "para": g["destino"], **g}
            m_origem = dados["marcos"].get(g["marco"])
            if m_origem is None:
                problemas.append(f"{origem}: o marco {g['marco']} não existe no mapa de origem")
            destino = lidos.get(g["destino"])
            if destino is None:
                p["fora_do_porte"] = True  # o fim do capítulo (os canais) ou o mapa da intro
            else:
                m_destino = destino["marcos"].get(g["marco"])
                if m_destino is None:
                    # medido em 21/11: a d1_trainstation_04 tem um gatilho de roteiro para a 03 pelo marco 04-05, que só
                    # existe na 04 e na 05. Já é assim no original e nenhum roteiro o dispara: fica como aviso.
                    msg = f"{origem} -> {g['destino']}: o marco {g['marco']} não existe no destino"
                    (problemas if g["pelo_toque"] else avisos).append(msg)
                    p["sem_marco_no_destino"] = True
                elif m_origem is not None:
                    p["deslocamento"] = [m_destino[i] - m_origem[i] for i in range(3)]
                    # a conferência dos dois lados: o centro do gatilho levado ao destino cai num lugar livre de lá
                    centro = [(g["caixa_min"][i] + g["caixa_max"][i]) / 2 + p["deslocamento"][i] for i in range(3)]
                    folha = destino["bsp"].folhas()[destino["bsp"].folha_do_ponto(tuple(centro))]
                    p["chega_no_livre"] = not folha["conteudo"] & SOLIDO and folha["area"] > 0
                    if not p["chega_no_livre"]:
                        (problemas if g["pelo_toque"] else avisos).append(
                            f"{origem} -> {g['destino']}: o gatilho levado pelo marco cai no sólido do destino")
            p["marco_na_origem"] = m_origem
            passagens.append(p)
    return {"mapas": mapas, "passagens": passagens, "problemas": problemas, "avisos": avisos,
            "_leia": "Em polegadas do Source (1 = 2,54 cm). O jogador que toca a caixa do gatilho (pelo_toque) ou que o "
                     "roteiro manda passar entra no destino em posição + deslocamento. fora_do_porte: o destino não faz "
                     "parte do capítulo 1 (os canais, a intro)."}


def converter(mapas: list[str] | None = None) -> dict:
    r = montar(mapas or CAPITULO_1)
    destino = config.CONVERTIDO / "mapas" / "passagens.json"
    destino.parent.mkdir(parents=True, exist_ok=True)
    destino.write_text(json.dumps(r, indent=1, ensure_ascii=False), encoding="utf-8")
    return r


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    r = converter(argv[1:] or None)
    for p in r["passagens"]:
        como = "toque" if p["pelo_toque"] else "roteiro"
        if p.get("fora_do_porte"):
            fim = "fora do porte"
        elif "deslocamento" in p:
            fim = f"desloca {[round(v * POL_M, 2) for v in p['deslocamento']]} m"
        else:
            fim = "sem o marco no destino"
        print(f"{p['de']} -> {p['para']} ({como}, marco {p['marco']}): {fim}")
    for x in r["avisos"]:
        print("aviso: " + x)
    for x in r["problemas"]:
        print("PROBLEMA: " + x)
    return 1 if r["problemas"] else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
