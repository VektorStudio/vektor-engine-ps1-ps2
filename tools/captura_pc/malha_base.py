"""A malha base do personagem de PS2 (item 36d), feita por código em cima do esqueleto da pessoa: 1.800 a 2.500
triângulos, em tubos (o tronco, a cabeça com o pescoço, os braços, as mãos, as pernas e os pés) com anéis extras nos
ombros, cotovelos, joelhos e no queixo (os "laços" que deixam a junta dobrar sem amassar). Cada anel tem um raio por
ângulo: o ajuste das silhuetas (silhueta.py) e o ICP (icp.py) mexem nesses raios e nos vértices; a malha suja de uma IA
nunca vai para o PS2.

Cada vértice tem 2 ossos com os pesos (a regra do projeto), o UV num atlas (um retângulo por parte, a frente no meio
dele e a costura atrás) e a parte do corpo.
"""
from __future__ import annotations

from dataclasses import dataclass, field

import numpy as np

from . import esqueleto as E

CIMA = np.array([0.0, 1.0, 0.0])
FRENTE = np.array([0.0, 0.0, 1.0])


@dataclass
class Parte:
    nome: str
    pontos: np.ndarray            # a linha do meio (m, 3), na pose de repouso
    ossos: list[int]              # o osso de cada trecho (m - 1)
    n_theta: int
    espaco: float                 # a distância entre os anéis (metros)
    lacos: list[int]              # os pontos internos com anéis extras em volta
    raio_lado: np.ndarray         # o raio padrão de lado (na direção b) em cada ponto (m,)
    raio_frente: np.ndarray       # o raio padrão de frente (na direção n) em cada ponto (m,)
    ref: np.ndarray = field(default_factory=lambda: FRENTE.copy())  # a direção da "frente" do anel
    densidade: float = 1.0        # quantos texels por metro, em relação às outras partes
    # preenchidos por montar_aneis
    s: np.ndarray | None = None          # a posição de cada anel ao longo da linha (metros)
    centros: np.ndarray | None = None    # (anéis, 3)
    tang: np.ndarray | None = None
    n: np.ndarray | None = None          # a "frente" de cada anel
    b: np.ndarray | None = None          # o "lado" de cada anel
    raio: np.ndarray | None = None       # (anéis, n_theta)
    peso_ossos: np.ndarray | None = None  # (anéis, 2) e (anéis, 2)
    peso_valores: np.ndarray | None = None
    uv_ret: tuple[float, float, float, float] = (0, 0, 1, 1)


def _anel_ellipse(a: float, c: float, n_theta: int) -> np.ndarray:
    th = angulos(n_theta)
    return 1.0 / np.sqrt((np.cos(th) / c) ** 2 + (np.sin(th) / a) ** 2)


def angulos(n_theta: int) -> np.ndarray:
    """Os ângulos das colunas de um anel: o 0 é a frente; a costura fica atrás (±π)."""
    return -np.pi + 2 * np.pi * (np.arange(n_theta) + 0.0) / n_theta


def _cumprimento(p: np.ndarray) -> np.ndarray:
    return np.concatenate([[0.0], np.cumsum(np.linalg.norm(np.diff(p, axis=0), axis=1))])


def montar_aneis(pt: Parte) -> None:
    """Põe os anéis ao longo da linha: um a cada `espaco`, um em cada ponto e os laços (a 1/3 do espaço antes e depois)."""
    s_pts = _cumprimento(pt.pontos)
    total = s_pts[-1]
    n_uni = max(2, int(round(total / pt.espaco)) + 1)
    s = set(np.round(np.linspace(0, total, n_uni), 5))
    s.update(np.round(s_pts, 5))
    for k in pt.lacos:
        for d in (-pt.espaco / 3, pt.espaco / 3):
            s.add(round(float(np.clip(s_pts[k] + d, 0, total)), 5))
    s = np.array(sorted(s))
    # junta os anéis colados demais (menos de 1/4 do espaço), mantendo os dos pontos
    manter = [0]
    for i in range(1, len(s)):
        if s[i] - s[manter[-1]] >= pt.espaco / 4 or np.any(np.isclose(s[i], s_pts, atol=1e-4)):
            manter.append(i)
    s = s[manter]
    pt.s = s
    pt.centros = np.stack([np.interp(s, s_pts, pt.pontos[:, k]) for k in range(3)], axis=1)
    # a tangente: a média das direções dos trechos em volta
    tg = np.gradient(pt.centros, axis=0)
    tg /= np.linalg.norm(tg, axis=1, keepdims=True) + 1e-12
    pt.tang = tg
    nn = pt.ref[None, :] - (tg @ pt.ref)[:, None] * tg
    fraco = np.linalg.norm(nn, axis=1) < 0.3
    if np.any(fraco):
        alt = CIMA[None, :] - (tg @ CIMA)[:, None] * tg
        nn[fraco] = alt[fraco]
    nn /= np.linalg.norm(nn, axis=1, keepdims=True) + 1e-12
    pt.n = nn
    pt.b = np.cross(tg, nn)
    a = np.interp(s, s_pts, pt.raio_lado)
    c = np.interp(s, s_pts, pt.raio_frente)
    pt.raio = np.stack([_anel_ellipse(a[i], c[i], pt.n_theta) for i in range(len(s))])
    # os pesos: o osso do trecho; perto de um ponto interno, a mistura com o do trecho seguinte
    ob = np.zeros((len(s), 2), dtype=np.int32)
    ow = np.zeros((len(s), 2))
    for i, si in enumerate(s):
        k = int(np.clip(np.searchsorted(s_pts, si, side="right") - 1, 0, len(pt.ossos) - 1))
        o1 = pt.ossos[k]
        ob[i] = [o1, o1]
        ow[i] = [1.0, 0.0]
        for kk in range(1, len(s_pts) - 1):
            ant, prox = pt.ossos[kk - 1], pt.ossos[kk]
            if ant == prox:
                continue
            zona = 0.35 * min(s_pts[kk] - s_pts[kk - 1], s_pts[kk + 1] - s_pts[kk], pt.espaco * 1.5)
            d = si - s_pts[kk]
            if abs(d) < zona:
                w = 0.5 + 0.5 * d / zona  # 0 antes, 1 depois
                ob[i] = [prox, ant] if w >= 0.5 else [ant, prox]
                ow[i] = [w, 1 - w] if w >= 0.5 else [1 - w, w]
    pt.peso_ossos = ob
    pt.peso_valores = ow


def partes_do_corpo(rest: np.ndarray) -> list[Parte]:
    """As 9 partes do corpo para o esqueleto em repouso (32, 3), com os raios padrão pelas proporções dele."""
    R = rest
    O = E.osso
    alt_tronco = np.linalg.norm(R[3] - R[0])
    quadril = np.linalg.norm(R[18] - R[22])
    ombros = np.linalg.norm(R[5] - R[12])
    cabeca = max(np.linalg.norm(R[29] - R[31]), 0.12)
    # a escala da pessoa (as orelhas ficam a ~91% da altura): o espaço entre os anéis e as medidas fixas acompanham,
    # o que dá o mesmo número de triângulos para uma criança e um adulto
    escala = max(float(R[26, 1]) / 0.91, 0.5) / 1.75
    partes: list[Parte] = []

    virilha = R[0] - CIMA * 0.22 * alt_tronco
    a_tr = np.array([0.55 * quadril, 0.62 * quadril, 0.55 * quadril, 0.48 * ombros, 0.20 * ombros])
    partes.append(Parte("tronco", np.stack([virilha, R[0], R[1], R[2], R[3]]), [O("Hips"), O("Hips"), O("Spine"), O("Chest")],
                        16, 0.065, [2], a_tr, a_tr * np.array([0.55, 0.62, 0.62, 0.62, 0.9])))

    queixo = R[26] - CIMA * 0.07 * escala
    topo = R[26] + CIMA * 0.13 * escala
    a_ca = np.array([0.055 * escala, 0.055 * escala, 0.5 * cabeca, 0.52 * cabeca, 0.25 * cabeca])
    partes.append(Parte("cabeca", np.stack([R[3] - CIMA * 0.02 * escala, R[3] + (queixo - R[3]) * 0.5, queixo, R[26], topo]),
                        [O("Neck"), O("Neck"), O("Head"), O("Head")], 16, 0.034, [2], a_ca, a_ca * np.array([1.0, 1.0, 1.15, 1.2, 1.1]),
                        densidade=2.4))

    for lado, (cl, om, co, pu, ma, de) in (("Left", (4, 5, 6, 7, 8, 9)), ("Right", (11, 12, 13, 14, 15, 16))):
        nome = "esquerdo" if lado == "Left" else "direito"
        r_br = np.array([0.045, 0.05, 0.04, 0.032]) * escala
        partes.append(Parte("braco_" + nome, np.stack([R[cl], R[om], R[co], R[pu]]),
                            [O(lado + "Shoulder"), O(lado + "Arm"), O(lado + "ForeArm")], 10, 0.075, [2], r_br, r_br))
        ponta = R[de] + (R[de] - R[ma]) * 0.25
        partes.append(Parte("mao_" + nome, np.stack([R[pu], R[ma], ponta]), [O(lado + "Hand"), O(lado + "HandIndex")], 8, 0.035, [],
                            np.array([0.018, 0.016, 0.01]) * escala, np.array([0.04, 0.045, 0.03]) * escala, densidade=1.3))

    for lado, (qd, jo, to, pe) in (("Left", (18, 19, 20, 21)), ("Right", (22, 23, 24, 25))):
        nome = "esquerda" if lado == "Left" else "direita"
        r_pe = np.array([0.085, 0.08, 0.055, 0.042]) * escala
        partes.append(Parte("perna_" + nome, np.stack([R[qd] + CIMA * 0.06 * escala, R[qd], R[jo], R[to]]),
                            [O("Hips"), O(lado + "UpLeg"), O(lado + "Leg")], 12, 0.08, [2], r_pe, r_pe))
        dirpe = R[pe] - R[to]
        dirpe[1] = 0
        dirpe = dirpe / (np.linalg.norm(dirpe) + 1e-9)
        calcanhar = np.array([R[to][0], 0.035 * escala, R[to][2]]) - dirpe * 0.05 * escala
        dedos = np.array([R[pe][0], 0.025 * escala, R[pe][2]]) + dirpe * 0.04 * escala
        bola = np.array([R[pe][0], 0.03 * escala, R[pe][2]])
        partes.append(Parte("pe_" + nome, np.stack([calcanhar, bola, dedos]), [O(lado + "Foot"), O(lado + "ToeBase")], 8, 0.04, [],
                            np.array([0.035, 0.045, 0.035]) * escala, np.array([0.035, 0.03, 0.02]) * escala, ref=CIMA.copy(), densidade=1.0))
    for p in partes:
        p.espaco *= escala
        montar_aneis(p)
    return partes


# ------------------------------------------------------------------ o atlas e a malha

def empacotar_uv(partes: list[Parte], lado_textura: int = 256, margem_px: int = 2) -> None:
    """O atlas: um retângulo por parte, do tamanho da área dela (a volta × o comprimento, vezes a densidade), em
    prateleiras; a escala é a maior que cabe no quadrado."""
    tam = []
    for p in partes:
        volta = float(np.mean(2 * np.pi * np.mean(p.raio, axis=1)))
        comp = float(p.s[-1] - p.s[0]) + 0.02
        tam.append((volta * p.densidade, comp * p.densidade))
    m = margem_px / lado_textura

    def tentar(esc: float):
        ordem = sorted(range(len(partes)), key=lambda i: -tam[i][1])
        x = y = 0.0
        alt_linha = 0.0
        pos = {}
        for i in ordem:
            w, h = tam[i][0] * esc, tam[i][1] * esc
            if x + w + m > 1.0:
                x = 0.0
                y += alt_linha + m
                alt_linha = 0.0
            if w + m > 1.0 or y + h + m > 1.0:
                return None
            pos[i] = (x + m, y + m, w - m, h - m)
            x += w + m
            alt_linha = max(alt_linha, h)
        return pos

    lo, hi = 0.01, 10.0
    melhor = tentar(lo)
    for _ in range(40):
        mid = (lo + hi) / 2
        r = tentar(mid)
        if r is None:
            hi = mid
        else:
            lo, melhor = mid, r
    for i, p in enumerate(partes):
        p.uv_ret = melhor[i]


@dataclass
class Malha:
    v: np.ndarray        # (n, 3) na pose de repouso
    f: np.ndarray        # (t, 3)
    uv: np.ndarray       # (n, 2): 0..1, o v para baixo (como a imagem e o glTF)
    ossos: np.ndarray    # (n, 2)
    pesos: np.ndarray    # (n, 2), somando 1
    parte: np.ndarray    # (n,) o índice da parte
    grade: list[np.ndarray]  # por parte: o índice do vértice de cada (anel, coluna) com a coluna da costura repetida
    tampas: list[tuple[int, int]]  # por parte: os vértices do meio das duas tampas


def posicoes(p: Parte) -> np.ndarray:
    th = angulos(p.n_theta)
    d = np.cos(th)[None, :, None] * p.n[:, None, :] + np.sin(th)[None, :, None] * p.b[:, None, :]
    return p.centros[:, None, :] + p.raio[:, :, None] * d


def gerar(partes: list[Parte]) -> Malha:
    vs, uvs, os_, ps, pa, fs, grades, tampas = [], [], [], [], [], [], [], []
    base = 0
    for ip, p in enumerate(partes):
        pos = posicoes(p)  # (anéis, n_theta, 3)
        na, nt = pos.shape[:2]
        u0, v0, w, h = p.uv_ret
        idx = np.zeros((na, nt + 1), dtype=np.int64)
        for i in range(na):
            for j in range(nt + 1):
                idx[i, j] = base
                vs.append(pos[i, j % nt])
                uvs.append((u0 + w * j / nt, v0 + h * (1 - i / (na - 1))))
                os_.append(p.peso_ossos[i])
                ps.append(p.peso_valores[i])
                pa.append(ip)
                base += 1
        for i in range(na - 1):
            for j in range(nt):
                a, b_, c, d = idx[i, j], idx[i, j + 1], idx[i + 1, j + 1], idx[i + 1, j]
                fs.append((a, b_, c))
                fs.append((a, c, d))
        ct = []
        for i, sinal in ((0, -1), (na - 1, 1)):
            c = p.centros[i] + p.tang[i] * sinal * 0.15 * float(np.mean(p.raio[i]))
            vs.append(c)
            uvs.append((u0 + w / 2, v0 + h * (1 - i / (na - 1))))
            os_.append(p.peso_ossos[i])
            ps.append(p.peso_valores[i])
            pa.append(ip)
            ct.append(base)
            for j in range(nt):
                if sinal < 0:
                    fs.append((base, idx[i, j + 1], idx[i, j]))
                else:
                    fs.append((base, idx[i, j], idx[i, j + 1]))
            base += 1
        grades.append(idx)
        tampas.append((ct[0], ct[1]))
    pesos = np.array(ps)
    pesos /= pesos.sum(axis=1, keepdims=True)
    return Malha(np.array(vs), np.array(fs, dtype=np.int64), np.array(uvs), np.array(os_, dtype=np.int32), pesos,
                 np.array(pa, dtype=np.int32), grades, tampas)


def atualizar(m: Malha, partes: list[Parte]) -> None:
    """Refaz as posições dos vértices da malha pelos raios das partes (depois do ajuste)."""
    for ip, p in enumerate(partes):
        pos = posicoes(p)
        idx = m.grade[ip]
        nt = p.n_theta
        for j in range(nt + 1):
            m.v[idx[:, j]] = pos[:, j % nt]
        na = len(p.s)
        for k, (i, sinal) in enumerate(((0, -1), (na - 1, 1))):
            m.v[m.tampas[ip][k]] = p.centros[i] + p.tang[i] * sinal * 0.15 * float(np.mean(p.raio[i]))


def malha_base(rest: np.ndarray, lado_textura: int = 256) -> tuple[list[Parte], Malha]:
    partes = partes_do_corpo(rest)
    empacotar_uv(partes, lado_textura)
    return partes, gerar(partes)
