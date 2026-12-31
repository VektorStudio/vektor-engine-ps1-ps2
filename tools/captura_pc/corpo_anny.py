"""O corpo Anny (NAVER LABS Europe; o código Apache-2.0, as malhas do MakeHuman CC0) como a forma de partida da malha base
(item 32, no lugar do SMPL-X; a DT-144). Só a topologia "anny" é usada (a "smplx" dele é não comercial).

1. O Anny é ajustado à pessoa pelos 6 parâmetros do fenótipo (o gênero, a idade, os músculos, o peso, a altura e as
   proporções): os comprimentos do esqueleto e os raios que as silhuetas mediram (scipy, Nelder-Mead);
2. os mesmos tubos da malha base são montados no esqueleto do Anny, e o raio de cada anel em cada direção é medido na
   superfície dele (o primeiro ponto da superfície ao longo do raio). Como o raio fica no espaço do anel, ele não depende
   da pose dos braços: passa direto para a malha da pessoa (pela posição relativa ao longo de cada parte);
3. a malha base começa com esses raios (o peito, o quadril, a panturrilha, a cabeça com a forma de gente) e as silhuetas
   corrigem por cima (silhueta.ajustar com o Anny como o padrão). O que a volta não mede (a sola do pé, o sovaco) fica o
   do Anny.

Roda no Python da AMD (tools/ia/rocm) na CPU (o Anny é pequeno; a placa fica livre). O cache do Anny vai para
tools/ia/anny_cache.
"""
from __future__ import annotations

import os

import numpy as np

from . import malha_base as MB

AQUI = os.path.dirname(os.path.abspath(__file__))
CACHE = os.path.normpath(os.path.join(AQUI, "..", "ia", "anny_cache"))
FENOTIPOS = ["gender", "age", "muscle", "weight", "height", "proportions"]


def disponivel() -> bool:
    try:
        import anny  # noqa: F401
        import torch  # noqa: F401
        return True
    except ImportError:
        return False


class CorpoAnny:
    def __init__(self):
        os.environ.setdefault("ANNY_CACHE_DIR", CACHE)
        import anny
        import torch
        self.torch = torch
        self.m = anny.Anny(rig="anny", topology="anny")
        self.faces = self.m.faces.cpu().numpy().astype(np.int64)
        self.L = list(self.m.bone_labels)

    def gerar(self, f: dict[str, float], escala: float = 1.0) -> tuple[np.ndarray, np.ndarray]:
        """Os vértices (n, 3) e o esqueleto de 32 pontos (32, 3) no espaço do pipeline (Y para cima, +Z a frente, +X a
        esquerda, os pés em Y = 0) para o fenótipo f (cada valor de 0 a 1), vezes a escala."""
        with self.torch.no_grad():
            o = self.m(phenotype_kwargs={k: float(np.clip(f.get(k, 0.5), 0, 1)) for k in FENOTIPOS})
        v = _para_pipeline(o["vertices"][0].cpu().numpy().astype(np.float64))
        cab = o["bone_poses"][0].cpu().numpy()[:, :3, 3].astype(np.float64)
        b = _para_pipeline(cab)
        chao = v[:, 1].min()
        v[:, 1] -= chao
        b[:, 1] -= chao
        v *= escala
        b *= escala
        return v, self._esqueleto32(b, v)

    def _esqueleto32(self, b: np.ndarray, v: np.ndarray) -> np.ndarray:
        """Os 32 pontos do celular pelos ossos do Anny (os que o Anny não tem, como as orelhas, pela malha)."""
        o = {n: b[i] for i, n in enumerate(self.L)}
        R = np.zeros((32, 3))
        for lado, (cl, om, co, pu, ma, de, po), (qd, jo, to, pe) in (
                (".L", (4, 5, 6, 7, 8, 9, 10), (18, 19, 20, 21)), (".R", (11, 12, 13, 14, 15, 16, 17), (22, 23, 24, 25))):
            R[om] = o["upperarm01" + lado]
            R[co] = o["lowerarm01" + lado]
            R[pu] = o["wrist" + lado]
            R[de] = o["finger2-2" + lado]
            R[ma] = (R[pu] + R[de]) / 2
            R[po] = o["finger1-2" + lado]
            R[qd] = o["upperleg01" + lado]
            R[jo] = o["lowerleg01" + lado]
            R[to] = o["foot" + lado]
            R[pe] = o["toe2-1" + lado]
        R[0] = (R[18] + R[22]) / 2
        R[3] = (R[5] + R[12]) / 2
        R[1] = R[0] + (R[3] - R[0]) / 3
        R[2] = R[0] + (R[3] - R[0]) * 2 / 3
        R[4] = (R[3] + R[5]) / 2
        R[11] = (R[3] + R[12]) / 2
        olhos = (o["eye.L"] + o["eye.R"]) / 2
        R[28], R[30] = o["eye.L"], o["eye.R"]
        # as orelhas: os pontos mais de lado da cabeça na altura dos olhos, um pouco atrás deles
        cabeca = v[(np.abs(v[:, 1] - olhos[1]) < 0.02) & (v[:, 2] < olhos[2] - 0.03) & (np.abs(v[:, 0]) < 0.12)]
        larg = float(np.abs(cabeca[:, 0]).max()) if len(cabeca) else 0.075
        meio = np.array([0.0, olhos[1], olhos[2] - 0.09])
        R[26] = meio
        R[29] = meio + np.array([larg, 0, 0])
        R[31] = meio - np.array([larg, 0, 0])
        frente = v[(np.abs(v[:, 0]) < 0.015) & (v[:, 1] < olhos[1]) & (v[:, 1] > olhos[1] - 0.06)]
        R[27] = frente[np.argmax(frente[:, 2])] if len(frente) else olhos + np.array([0, -0.03, 0.03])
        return R


def _para_pipeline(p: np.ndarray) -> np.ndarray:
    """O Anny: Z para cima, a frente no -Y, +X a esquerda → o pipeline: Y para cima, a frente no +Z."""
    return np.stack([p[:, 0], p[:, 2], -p[:, 1]], axis=1)


def raios_na_superficie(partes: list[MB.Parte], v: np.ndarray, f: np.ndarray, faixa: float = 0.012) -> list[np.ndarray]:
    """O raio de cada anel em cada direção na superfície (v, f): os vértices perto da reta do raio que olham para fora
    dele; o mais perto do centro é a superfície. NaN onde não achou."""
    from .raster import normais
    _, nv = normais(v, f)
    out = []
    for p in partes:
        th = MB.angulos(p.n_theta)
        d = np.cos(th)[None, :, None] * p.n[:, None, :] + np.sin(th)[None, :, None] * p.b[:, None, :]
        r = np.full(p.raio.shape, np.nan)
        lim = 3.0 * float(np.max(p.raio))
        # só os vértices perto da parte (corta o custo)
        perto = np.min(np.linalg.norm(v[:, None, :] - p.centros[None, :, :], axis=2), axis=1) < lim
        vp, np_ = v[perto], nv[perto]
        for i in range(len(p.s)):
            rel = vp - p.centros[i]
            for j in range(p.n_theta):
                t = rel @ d[i, j]
                perp = np.linalg.norm(rel - t[:, None] * d[i, j], axis=1)
                ok = (t > 0) & (perp < faixa) & (t < lim) & (np_ @ d[i, j] > 0.2)
                if np.any(ok):
                    r[i, j] = float(t[ok].min())
        out.append(r)
    return out


def _perfil(p: MB.Parte, r: np.ndarray, s_alvo: np.ndarray) -> np.ndarray:
    """Os raios de uma parte reamostrados para outras posições relativas ao longo dela (0 no começo, 1 no fim)."""
    s0 = (p.s - p.s[0]) / max(p.s[-1] - p.s[0], 1e-9)
    out = np.zeros((len(s_alvo), r.shape[1]))
    for j in range(r.shape[1]):
        col = r[:, j]
        ok = ~np.isnan(col)
        out[:, j] = np.interp(s_alvo, s0[ok], col[ok]) if ok.sum() >= 2 else np.nan
    return out


def _no_tubo(p: MB.Parte, pts: np.ndarray) -> tuple[np.ndarray, np.ndarray, np.ndarray]:
    """O ponto mais perto da linha do meio da parte (os centros dos anéis) para cada ponto: devolve a distância (k,), o
    trecho (k,) e a posição no trecho (k,) de 0 a 1 (fora de 0..1 nas pontas: a tampa vai além do último anel)."""
    a, b = p.centros[:-1], p.centros[1:]
    ab = b - a
    L2 = np.maximum(np.sum(ab * ab, axis=1), 1e-12)
    t = np.einsum("kmj,mj->km", pts[:, None, :] - a[None], ab) / L2[None]
    tc = np.clip(t, 0, 1)
    d = np.linalg.norm(pts[:, None, :] - (a[None] + tc[..., None] * ab[None]), axis=2)
    seg = np.argmin(d, axis=1)
    i = np.arange(len(pts))
    tt = tc[i, seg]
    # nas pontas, a posição continua para fora (a tampa)
    tt = np.where((seg == 0) & (t[i, seg] < 0), t[i, seg], tt)
    tt = np.where((seg == len(ab) - 1) & (t[i, seg] > 1), t[i, seg], tt)
    return d[i, seg], seg, tt


def _quadro(p: MB.Parte, seg: np.ndarray, t: np.ndarray) -> tuple[np.ndarray, np.ndarray, np.ndarray, np.ndarray]:
    """O centro, a tangente, a "frente" e o "lado" da parte no trecho seg, na posição t (o quadro dos anéis interpolado)."""
    a = p.centros[seg]
    b = p.centros[seg + 1]
    c = a + t[:, None] * (b - a)
    tg = b - a
    tg /= np.linalg.norm(tg, axis=1, keepdims=True) + 1e-12
    tc = np.clip(t, 0, 1)[:, None]
    n = p.n[seg] * (1 - tc) + p.n[seg + 1] * tc
    n -= np.sum(n * tg, axis=1, keepdims=True) * tg
    n /= np.linalg.norm(n, axis=1, keepdims=True) + 1e-12
    return c, tg, n, np.cross(tg, n)


def alvo_posado(partes: list[MB.Parte], R_anny: np.ndarray, v_anny: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """A superfície do Anny ajustado posta no esqueleto da pessoa (DT-139), para o ICP: cada vértice do Anny vai para a
    parte do corpo de linha do meio mais perto (os mesmos tubos da malha base, montados no esqueleto do Anny) e é escrito
    no quadro do anel dela (a posição ao longo da parte, de 0 a 1, e o deslocamento na frente, no lado e ao longo); o
    mesmo endereço na parte da pessoa dá o ponto novo. Assim a sola do pé e o sovaco do Anny vão para a pose da pessoa
    (os braços dela em outro ângulo) sem depender da pose do Anny. Devolve os pontos (k, 3) e a parte de cada um (k,)."""
    pa = MB.partes_do_corpo(R_anny)
    dist = np.full(len(v_anny), np.inf)
    dono = np.full(len(v_anny), -1)
    for ip, p in enumerate(pa):
        d, _, _ = _no_tubo(p, v_anny)
        melhor = d < dist
        dist[melhor] = d[melhor]
        dono[melhor] = ip
    out = np.zeros_like(v_anny)
    for ip, (p_anny, p_pessoa) in enumerate(zip(pa, partes)):
        sel = dono == ip
        if not np.any(sel):
            continue
        _, seg, t = _no_tubo(p_anny, v_anny[sel])
        c, tg, n, b = _quadro(p_anny, seg, t)
        o = v_anny[sel] - c
        coord = np.stack([np.sum(o * n, axis=1), np.sum(o * b, axis=1), np.sum(o * tg, axis=1)], axis=1)
        # a mesma posição relativa ao longo da parte da pessoa (o trecho pela fração do comprimento)
        sa = np.concatenate([[0.0], np.cumsum(np.linalg.norm(np.diff(p_anny.centros, axis=0), axis=1))])
        sp = np.concatenate([[0.0], np.cumsum(np.linalg.norm(np.diff(p_pessoa.centros, axis=0), axis=1))])
        frac = (sa[seg] + t * (sa[seg + 1] - sa[seg])) / max(sa[-1], 1e-9)
        alvo_s = frac * sp[-1]
        seg2 = np.clip(np.searchsorted(sp, alvo_s, side="right") - 1, 0, len(sp) - 2)
        t2 = (alvo_s - sp[seg2]) / np.maximum(sp[seg2 + 1] - sp[seg2], 1e-9)
        c2, tg2, n2, b2 = _quadro(p_pessoa, seg2, t2)
        out[sel] = c2 + coord[:, :1] * n2 + coord[:, 1:2] * b2 + coord[:, 2:3] * tg2
    return out, dono


def zona_sem_silhueta(m: MB.Malha, partes: list[MB.Parte], rest: np.ndarray, raio_sovaco: float = 0.11) -> np.ndarray:
    """Os vértices que a volta não mede bem (DT-139): os pés inteiros (a sola vai pelo chão e a volta não a vê) e, em
    volta de cada sovaco, o tronco e o começo do braço abaixo do ombro (nas vistas de lado o braço e o tronco viram uma
    silhueta só). A escala da pessoa entra no raio."""
    nomes = [p.nome for p in partes]
    escala = max(float(rest[26, 1]) / 0.91, 0.5) / 1.75
    z = np.isin(m.parte, [nomes.index(n) for n in nomes if n.startswith("pe_")])
    corpo = np.isin(m.parte, [nomes.index("tronco")] + [nomes.index(n) for n in nomes if n.startswith("braco_")])
    for om in (5, 12):
        sovaco = rest[om] - np.array([0.0, 0.05 * escala, 0.0])
        z |= corpo & (np.linalg.norm(m.v - sovaco, axis=1) < raio_sovaco * escala) & (m.v[:, 1] < rest[om, 1])
    return z


def corrigir_pelo_anny(m: MB.Malha, partes: list[MB.Parte], rest: np.ndarray, R_anny: np.ndarray, v_anny: np.ndarray) -> dict:
    """O ICP não rígido com o Anny posto na pose da pessoa como o alvo, só onde a volta não mede (os pés e os sovacos);
    o resto da malha fica preso (as silhuetas já acertaram). Cada vértice procura só na mesma parte do alvo."""
    from . import icp as IC
    alvo, dono = alvo_posado(partes, R_anny, v_anny)
    zona = zona_sem_silhueta(m, partes, rest)
    grupos = np.where(zona, m.parte, -1)
    m.v, hist = IC.icp_nao_rigido(m.v, m.f, alvo, ancoras=np.flatnonzero(~zona), grupos=grupos, grupos_alvo=dono,
                                  rigidez=(8.0, 3.0, 1.0), peso_ancora=50.0)
    return {"vertices": int(zona.sum()), "distancia_cm": [round(hist[0] * 100, 2), round(hist[-1] * 100, 2)]}


def ajustar(rest: np.ndarray, partes: list[MB.Parte], medidos: list[np.ndarray] | None = None, corpo: CorpoAnny | None = None,
            iteracoes: int = 120, guardar: dict | None = None) -> dict:
    """Ajusta o Anny à pessoa (o esqueleto em repouso e os raios medidos pelas silhuetas) e põe os raios dele como o
    padrão das partes. Devolve o fenótipo achado e o erro. guardar (ou None) recebe "v" e "R": a malha e o esqueleto
    do Anny ajustado (para o alvo do ICP, corrigir_pelo_anny)."""
    from scipy.optimize import minimize
    corpo = corpo or CorpoAnny()
    altura = float(rest[26, 1]) / 0.91

    def medidas(R):
        return np.array([R[26, 1], np.linalg.norm(R[5] - R[12]), np.linalg.norm(R[18] - R[22]),
                         np.linalg.norm(R[5] - R[6]) + np.linalg.norm(R[6] - R[7]), np.linalg.norm(R[18] - R[19]) + np.linalg.norm(R[19] - R[20])])
    alvo = medidas(rest)
    cache = {}

    def avaliar(x):
        k = tuple(np.round(x, 4))
        if k in cache:
            return cache[k]
        f = dict(zip(FENOTIPOS, np.clip(x[:6], 0, 1)))
        va, Ra = corpo.gerar(f, float(np.clip(x[6], 0.85, 1.25)))
        e = float(np.sum(((medidas(Ra) - alvo) / 0.02) ** 2))
        if medidos is not None:
            pa = MB.partes_do_corpo(Ra)
            ra = raios_na_superficie(pa, va, corpo.faces)
            for p, pm, rm, rr in zip(partes, pa, medidos, ra):
                s_alvo = (p.s - p.s[0]) / max(p.s[-1] - p.s[0], 1e-9)
                prof = _perfil(pm, rr, s_alvo)
                ok = ~np.isnan(rm) & ~np.isnan(prof)
                if np.any(ok):
                    e += float(np.sum(((prof[ok] - rm[ok]) / 0.01) ** 2)) / max(ok.sum(), 1) * 20
        cache[k] = (e, va, Ra)
        return cache[k]

    # a idade começa adulta; a escala (o 7º número) acerta a altura sem forçar a idade
    va0, Ra0 = corpo.gerar({k: 0.5 for k in FENOTIPOS})
    x0 = np.array([0.5, 0.5, 0.5, 0.5, 0.5, 0.5, float(np.clip(rest[26, 1] / max(Ra0[26, 1], 1e-3), 0.85, 1.25))])
    fora = lambda x: float(np.sum(np.clip(-x[:6], 0, None) + np.clip(x[:6] - 1, 0, None)) + abs(x[6] - np.clip(x[6], 0.85, 1.25)))
    res = minimize(lambda x: avaliar(x)[0] + 1e4 * fora(x), x0, method="Nelder-Mead",
                   options={"maxiter": iteracoes, "xatol": 0.005, "fatol": 0.5, "initial_simplex": np.vstack([x0] + [x0 + 0.15 * np.eye(7)[i] for i in range(7)])})
    x = np.concatenate([np.clip(res.x[:6], 0, 1), [np.clip(res.x[6], 0.85, 1.25)]])
    e, va, Ra = avaliar(x)
    if guardar is not None:
        guardar["v"], guardar["R"] = va, Ra
    pa = MB.partes_do_corpo(Ra)
    ra = raios_na_superficie(pa, va, corpo.faces)
    usados = 0
    for p, pm, rr in zip(partes, pa, ra):
        s_alvo = (p.s - p.s[0]) / max(p.s[-1] - p.s[0], 1e-9)
        prof = _perfil(pm, rr, s_alvo)
        ok = ~np.isnan(prof) & (prof > 0.25 * p.raio) & (prof < 3 * p.raio)
        p.raio = np.where(ok, prof, p.raio)
        usados += int(ok.sum())
    return {"fenotipo": {k: round(float(v), 3) for k, v in zip(FENOTIPOS + ["escala"], x)}, "erro": round(float(e), 2), "avaliacoes": len(cache),
            "pontos_do_anny": usados, "altura_anny_m": round(float(va[:, 1].max()), 3)}
