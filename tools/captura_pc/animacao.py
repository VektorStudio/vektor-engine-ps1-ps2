"""Os clipes de animação do personagem (o retargeting dos 32 pontos para os 25 ossos), código próprio:

- os trechos vêm do clipes.json do app (o roteiro marca o "parado", o "andar" e o gesto); sem ele, a etapa de movimentos
  inteira vira um clipe "andar";
- cada quadro do .SKEL32 (o limpo, com o filtro 1€ e o pé travado, quando o Studio já gravou) vira as rotações locais dos
  ossos (esqueleto.rotacoes_globais), reamostradas a 30 quadros por segundo pelo slerp;
- o quadril sobe e desce com os pés: a altura dele é a distância ao pé mais baixo do quadro (o celular grava a origem no
  quadril, sem o chão);
- o gesto feito a 70% da velocidade (o Manual Técnico, cap. 9) toca na velocidade certa (o tempo × 0,7);
- os clipes em laço têm o fim emendado no começo (0,3 s de mistura), sem o pulo na volta.
"""
from __future__ import annotations

import numpy as np

from . import esqueleto as E

FPS = 30


def _rotacoes(rest: np.ndarray, quadros: np.ndarray) -> np.ndarray:
    out = np.zeros((len(quadros), E.N_OSSOS, 4))
    for i, p in enumerate(quadros):
        out[i] = E.rotacoes_locais(E.rotacoes_globais(rest, p))
    # o mesmo hemisfério do quadro anterior (q e -q são a mesma rotação; a interpolação não dá a volta longa)
    for i in range(1, len(out)):
        s = np.sum(out[i] * out[i - 1], axis=1) < 0
        out[i, s] *= -1
    return out


def _altura_quadril(quadros: np.ndarray, rest: np.ndarray) -> np.ndarray:
    pes = quadros[:, [20, 21, 24, 25], 1].min(axis=1)
    return np.clip(-pes, rest[0, 1] * 0.6, rest[0, 1] * 1.15)


def clipe(nome: str, rest: np.ndarray, tempos: np.ndarray, quadros: np.ndarray, laco: bool, velocidade: float = 1.0) -> dict:
    """Um clipe dos quadros (k, 32, 3) nos tempos (k,) do .SKEL32."""
    t = (tempos - tempos[0]) * velocidade
    rot = _rotacoes(rest, quadros)
    alt = _altura_quadril(quadros, rest)
    dur = float(t[-1])
    n = max(2, int(round(dur * FPS)) + 1)
    to = np.linspace(0, dur, n)
    ro = np.zeros((n, E.N_OSSOS, 4))
    ho = np.interp(to, t, alt)
    for i, x in enumerate(to):
        k = int(np.clip(np.searchsorted(t, x, side="right") - 1, 0, len(t) - 2))
        u = 0.0 if t[k + 1] <= t[k] else float(np.clip((x - t[k]) / (t[k + 1] - t[k]), 0, 1))
        for b in range(E.N_OSSOS):
            ro[i, b] = E.q_slerp(rot[k, b], rot[k + 1, b], u)
    if laco and n > 12:
        m = min(int(0.3 * FPS), n // 3)
        for i in range(m):
            w = (i + 1) / (m + 1)  # do fim para o começo
            j = n - m + i
            for b in range(E.N_OSSOS):
                ro[j, b] = E.q_slerp(ro[j, b], ro[i, b] if np.dot(ro[j, b], ro[i, b]) >= 0 else -ro[i, b], w)
            ho[j] = ho[j] * (1 - w) + ho[i] * w
    quadril = np.zeros((n, 3))
    quadril[:, 1] = ho
    return {"nome": nome, "tempos": to, "rotacoes": ro, "quadril": quadril, "laco": laco}


def clipes_da_sessao(sessao, rest: np.ndarray) -> list[dict]:
    out = []
    marcas = sessao.clipes or []
    for c in marcas:
        sel = (sessao.t >= c["inicio"]) & (sessao.t <= c["fim"])
        if sel.sum() < 4:
            continue
        out.append(clipe(c["nome"], rest, sessao.t[sel], sessao.mundo[sel, :, :3], bool(c.get("laco", True)), float(c.get("velocidade", 1.0))))
    # os clipes trazidos do FreeMoCap (freemocap.trazer): cada um no seu .skel32; um nome repetido troca o do celular
    import json
    import os
    extra_f = os.path.join(sessao.pasta, "clipes_extra.json")
    if os.path.isfile(extra_f):
        for c in json.load(open(extra_f, encoding="utf-8")):
            arq = os.path.join(sessao.pasta, c["arquivo"])
            if not os.path.isfile(arq):
                continue
            _, t, p = E.ler_skel32(open(arq, "rb").read())
            if len(t) < 4:
                continue
            out = [o for o in out if o["nome"] != c["nome"]]
            out.append(clipe(c["nome"], rest, t, p[:, :, :3], bool(c.get("laco", True)), float(c.get("velocidade", 1.0))))
    if not out:
        # sem as marcas: a pose de repouso parada (o jogo precisa de um "parado")
        out.append(clipe("parado", rest, np.array([0.0, 1.0]), np.stack([rest - rest[0], rest - rest[0]]), True))
    return out
