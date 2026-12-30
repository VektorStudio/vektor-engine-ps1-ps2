"""HL15: as armas em primeira pessoa (os modelos v_* do Xbox) para o PS2.

O modelo da primeira pessoa é um .mdl como os outros (tools/hl2/mdl.py), com as animações no próprio .ani e as
sequências no próprio .mdl (tools/hl2/sequencias.py). Medido em 21/11/2026: o v_crowbar do Xbox tem 5 ossos (3 com
vértice) e 1.493 triângulos; o v_pistol 21 ossos (18 com vértice) e 2.268; o v_hands 39 (36) e 1.976; todos com um LOD
só. Como cabem nos 32 ossos da VU1, nada é juntado: a mão fica a 30 cm da câmera e os dedos aparecem.

O espaço do modelo é o do olho do jogador (o Source desenha o v_* com a origem na câmera): +X para a frente, +Y para a
esquerda, +Z para cima, em polegadas; o porte converte pelo tools/hl2/eixos.py. O campo de visão da arma é o do Source
(viewmodel_fov 54), separado dos 70° do mundo: no PS2, a arma vai num desenho à parte, com o Z limpo, por cima do mundo.

Uso: python tools/hl2/armas.py [v_crowbar v_pistol ...]   (grava 03_CONVERTIDO/armas/<arma>/)
"""
from __future__ import annotations

import json
import math
import sys
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import animacao, config, mdl, sequencias

# as mãos vêm dentro de cada arma (a textura v_hand_sheet); o v_hands do disco só tem a sequência "admire", não aparece
# no jogo e tem 36 ossos com vértice (passa dos 32 da VU1): fica fora
ARMAS_PADRAO = ("v_crowbar", "v_pistol")


def _parametros() -> dict:
    return json.loads(Path(__file__).with_name("hl2_parametros.json").read_text(encoding="utf-8"))["armas"]


def converter(arma: str) -> dict:
    par = _parametros()
    modelo = f"weapons/{arma}"
    pasta = config.ARQUIVOS / "zip0_xbox" / "models"
    destino = config.CONVERTIDO / "armas" / arma
    destino.mkdir(parents=True, exist_ok=True)
    d = (pasta / f"{modelo}.mdl").read_bytes()
    ossos = mdl.ler_ossos(d)
    juntar = par["juntar_ossos"]
    uso = mdl.ossos_da_malha(modelo, juntar)
    if uso["usados_depois_de_juntar"] > 32:
        raise ValueError(f"{arma}: {uso['usados_depois_de_juntar']} ossos com vértice (a VU1 aceita 32)")
    malha = mdl.converter(modelo, saida=destino / "malha")
    seqs = sequencias.converter(modelo, destino=destino / "sequencias.json")
    todas = json.loads((destino / "sequencias.json").read_text(encoding="utf-8"))["sequencias"]
    clipes, bytes_ps2 = {}, 0
    for s in todas:
        anim = s["mistura"]["animacoes"][0]
        if anim in clipes:
            continue
        c = animacao.exportar_clipe(modelo, anim, par["poses_por_segundo"], juntar)
        alvo = destino / "clipes" / f"{anim.lstrip('@')}.json"
        alvo.parent.mkdir(parents=True, exist_ok=True)
        alvo.write_text(json.dumps(c, ensure_ascii=False), encoding="utf-8")
        clipes[anim] = {"sequencia": s["nome"], "atividade": s["atividade"], "poses": len(c["poses"]),
                        "bytes_no_ps2": c["bytes_no_ps2"]}
        bytes_ps2 += c["bytes_no_ps2"]
    relatorio = {"arma": arma, "ossos_no_mdl": len(ossos), "ossos_com_vertice": uso["usados"],
                 "triangulos_lod0": malha["lods"][0]["triangulos"], "sequencias": seqs["sequencias"],
                 "clipes": clipes, "bytes_clipes_no_ps2": bytes_ps2, "fov_arma": par["fov_graus"]}
    (destino / "relatorio.json").write_text(json.dumps(relatorio, ensure_ascii=False, indent=1), encoding="utf-8")
    return {k: v for k, v in relatorio.items() if k != "clipes"} | {"clipes": len(clipes)}


def fov_16_9(fov_4_3: float) -> float:
    """O campo de visão horizontal no 16:9 que guarda a altura do de 4:3 (o Source faz assim na tela larga): 54° em
    4:3 dão 68,4° em 16:9."""
    return math.degrees(2 * math.atan(math.tan(math.radians(fov_4_3) / 2) * (16 / 9) / (4 / 3)))


def desenhar(quadro, arma: str, anim: str, q: int, fov: float, cache: dict) -> None:
    """Desenha a arma posada num simulacao.Quadro já com o mundo, com a câmera no olho (o Z limpo antes). fov: o
    campo de visão da arma em 4:3 (o viewmodel_fov do Source)."""
    fov = fov_16_9(fov)
    import numpy as np

    from tools.hl2 import eixos, simulacao, skin
    modelo = f"weapons/{arma}"
    r = skin.posar(modelo, modelo, anim, q, 0, _parametros()["juntar_ossos"], 2)
    cam = simulacao.Camera((0.0, 0.0, 0.0), eixos.ponto(1.0, 0.0, 0.0), fov_h=fov)
    quadro.z[:] = np.inf
    for tex, tris in r["tris"].items():
        png = skin._textura_do_modelo(modelo, tex)
        if png is None:
            continue
        pos = np.array([[eixos.ponto(*p) for p, _uv in t] for t in tris], dtype=np.float64)
        uv = np.array([[uv for _p, uv in t] for t in tris], dtype=np.float32)
        n = np.cross(pos[:, 1] - pos[:, 0], pos[:, 2] - pos[:, 0])
        n /= np.linalg.norm(n, axis=1, keepdims=True) + 1e-9
        cor = simulacao.luz_simples(np.repeat(-n[:, None, :], 3, axis=1), direcao=(0.3, 0.8, 0.5), ambiente=0.6)
        quadro.triangulos(cam, pos[:, ::-1], uv[:, ::-1], simulacao.textura_ps2(png, 8, cache=cache), cor[:, ::-1])


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    for a in argv[1:] or ARMAS_PADRAO:
        print(json.dumps(converter(a), ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
