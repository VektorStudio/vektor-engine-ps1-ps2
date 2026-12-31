"""A prova do corpo Anny (DT-144), no Python da AMD: uma sessão sintética com um corpo de gente (o próprio Anny, com um
fenótipo que o pipeline não conhece) girando na frente da câmera, e o erro da malha contra esse corpo com e sem o Anny
como a forma de partida.

Com --elipsoides, o corpo verdadeiro é o de elipsoides do sintetico.py (o dos testes do pytools; o Anny não é ele).

Uso: python -m captura_pc.provar_anny <pasta temporária> [--elipsoides]
"""
from __future__ import annotations

import json
import os
import sys
import time

import numpy as np
from scipy.spatial import cKDTree

from . import corpo_anny as CA
from . import icp
from . import malha_base as MB
from . import sessao as SS
from . import silhueta as SI
from . import sintetico as SY

VERDADE = {"gender": 0.85, "age": 0.55, "muscle": 0.7, "weight": 0.65, "height": 0.75, "proportions": 0.45}


def cores(v: np.ndarray, R: np.ndarray) -> np.ndarray:
    """A cor de cada vértice pelo ponto do esqueleto mais perto: o tronco azul, os braços vermelhos, as pernas verdes, a
    cabeça e as mãos cor de pele, os pés escuros."""
    grupo = {**{k: (60, 90, 200) for k in (0, 1, 2, 3, 4, 11)}, **{k: (210, 60, 50) for k in (5, 6, 12, 13)},
             **{k: (225, 180, 150) for k in (7, 8, 9, 10, 14, 15, 16, 17, 26, 27, 28, 29, 30, 31)},
             **{k: (50, 170, 70) for k in (18, 19, 22, 23)}, **{k: (40, 40, 40) for k in (20, 21, 24, 25)}}
    k = cKDTree(R).query(v)[1]
    return np.array([grupo[i] for i in k], float)


def main() -> int:
    pasta = sys.argv[1]
    t0 = time.time()
    corpo = CA.CorpoAnny()
    if "--elipsoides" in sys.argv:
        SY.gerar(pasta, vistas=24, grade=False, acessorios=False)
        rel = json.load(open(os.path.join(pasta, "relatorio_sintetico.json"), encoding="utf-8"))
        v, f, _, _ = SY.malha_verdadeira(rel["pecas"])
        verdade = cKDTree(icp.amostrar_superficie(v, f, 200000))
    else:
        v, R = corpo.gerar(VERDADE)
        SY.gerar(pasta, vistas=24, grade=False, acessorios=False, malha=(v, corpo.faces, cores(v, R), R))
        verdade = cKDTree(icp.amostrar_superficie(v, corpo.faces, 200000))
    s = SS.Sessao(pasta)
    vs = s.vistas()
    rest = SS.repouso_da_volta(vs)
    print(f"sessão: {len(vs)} vistas, o corpo verdadeiro com {len(v)} vértices e {rest[26, 1] / 0.91:.2f} m ({time.time() - t0:.0f} s)")
    p1, m1 = MB.malha_base(rest)
    med = SI.medir_raios(p1, rest, vs)
    SI.ajustar(p1, rest, vs, medidos=med)
    MB.atualizar(m1, p1)
    d1 = verdade.query(m1.v)[0]
    t1 = time.time()
    p2, m2 = MB.malha_base(rest)
    guarda: dict = {}
    r = CA.ajustar(rest, p2, med, corpo, guardar=guarda)
    SI.ajustar(p2, rest, vs, 0.75, 1.3, medidos=med)
    MB.atualizar(m2, p2)
    d2 = verdade.query(m2.v)[0]
    # DT-139: o Anny posto na pose da pessoa como o alvo do ICP, só nos pés e nos sovacos
    zona = CA.zona_sem_silhueta(m2, p2, rest)
    v_antes = m2.v.copy()
    ri = CA.corrigir_pelo_anny(m2, p2, rest, guarda["R"], guarda["v"])
    d3 = verdade.query(m2.v)[0]
    print(f"o Anny ajustado: {json.dumps(r['fenotipo'])} em {time.time() - t1:.0f} s ({r['avaliacoes']} tentativas)")
    print("o corpo verdadeiro: as elipsoides do sintetico.py" if "--elipsoides" in sys.argv else f"o fenótipo verdadeiro: {json.dumps(VERDADE)}")
    print(f"ERRO MÉDIO sem o Anny {d1.mean() * 100:.2f} cm (p90 {np.quantile(d1, 0.9) * 100:.2f}) | com o Anny {d2.mean() * 100:.2f} cm "
          f"(p90 {np.quantile(d2, 0.9) * 100:.2f}) | com o Anny e o ICP nos pés e sovacos {d3.mean() * 100:.2f} cm (p90 {np.quantile(d3, 0.9) * 100:.2f})")
    print(f"  a zona do ICP ({ri['vertices']} vértices; distância ao alvo {ri['distancia_cm'][0]} → {ri['distancia_cm'][1]} cm): "
          f"{d1[zona].mean() * 100:.2f} → {d2[zona].mean() * 100:.2f} → {d3[zona].mean() * 100:.2f} cm; fora dela "
          f"{np.abs(m2.v[~zona] - v_antes[~zona]).max() * 1000:.2f} mm de mudança no máximo")
    for nome, sel in (("sovacos", zona & ~np.isin(m2.parte, [i for i, p in enumerate(p2) if p.nome.startswith("pe_")])),):
        print(f"  {nome:15s} {d1[sel].mean() * 100:5.2f} → {d2[sel].mean() * 100:5.2f} → {d3[sel].mean() * 100:5.2f} cm")
    for ip, p in enumerate(p1):
        print(f"  {p.nome:15s} {d1[m1.parte == ip].mean() * 100:5.2f} → {d2[m2.parte == ip].mean() * 100:5.2f} → {d3[m2.parte == ip].mean() * 100:5.2f} cm")
    return 0 if d3.mean() < d1.mean() and d3[zona].mean() < d2[zona].mean() else 1


if __name__ == "__main__":
    sys.exit(main())
