"""O esqueleto da captura: a árvore de 32 pontos do celular, os 25 ossos do personagem do PS2 e as rotações.

As coordenadas do corpo (as mesmas do .SKEL32 que o app grava): metros, Y para cima, +Z para a frente da pessoa (para a
câmera quando ela está de frente) e +X para o lado ESQUERDO da pessoa. A origem do celular é o meio dos quadris.

Os 25 ossos (até 30 cabem na paleta da VU1) usam nomes que o Studio reconhece (Ps2Personagem: a coxa "UpLeg", a canela
"Leg", o pé "Foot" e a cabeça "Head"), o que liga o IK dos pés e o "olhar para" do jogo.
"""
from __future__ import annotations

import struct

import numpy as np

PONTOS = 32
NOMES = [
    "PELVIS", "SPINE_NAVAL", "SPINE_CHEST", "NECK", "CLAVICLE_LEFT", "SHOULDER_LEFT", "ELBOW_LEFT", "WRIST_LEFT", "HAND_LEFT",
    "HANDTIP_LEFT", "THUMB_LEFT", "CLAVICLE_RIGHT", "SHOULDER_RIGHT", "ELBOW_RIGHT", "WRIST_RIGHT", "HAND_RIGHT", "HANDTIP_RIGHT",
    "THUMB_RIGHT", "HIP_LEFT", "KNEE_LEFT", "ANKLE_LEFT", "FOOT_LEFT", "HIP_RIGHT", "KNEE_RIGHT", "ANKLE_RIGHT", "FOOT_RIGHT",
    "HEAD", "NOSE", "EYE_LEFT", "EAR_LEFT", "EYE_RIGHT", "EAR_RIGHT",
]
PAI = [-1, 0, 1, 2, 2, 4, 5, 6, 7, 8, 7, 2, 11, 12, 13, 14, 15, 14, 0, 18, 19, 20, 0, 22, 23, 24, 3, 26, 26, 26, 26, 26]

# (nome, ponto da junta, ponto para onde o osso aponta (-1 = folha), osso pai). A ordem é a dos pais antes dos filhos.
OSSOS = [
    ("Hips", 0, 1, -1),
    ("Spine", 1, 2, 0),
    ("Chest", 2, 3, 1),
    ("Neck", 3, 26, 2),
    ("Head", 26, -1, 3),
    ("LeftShoulder", 4, 5, 2),
    ("LeftArm", 5, 6, 5),
    ("LeftForeArm", 6, 7, 6),
    ("LeftHand", 7, 8, 7),
    ("LeftHandIndex", 8, 9, 8),
    ("LeftHandThumb", 7, 10, 8),
    ("RightShoulder", 11, 12, 2),
    ("RightArm", 12, 13, 11),
    ("RightForeArm", 13, 14, 12),
    ("RightHand", 14, 15, 13),
    ("RightHandIndex", 15, 16, 14),
    ("RightHandThumb", 14, 17, 14),
    ("LeftUpLeg", 18, 19, 0),
    ("LeftLeg", 19, 20, 17),
    ("LeftFoot", 20, 21, 18),
    ("LeftToeBase", 21, -1, 19),
    ("RightUpLeg", 22, 23, 0),
    ("RightLeg", 23, 24, 21),
    ("RightFoot", 24, 25, 22),
    ("RightToeBase", 25, -1, 23),
]
N_OSSOS = len(OSSOS)
OSSO = {o[0]: i for i, o in enumerate(OSSOS)}


def osso(nome: str) -> int:
    return OSSO[nome]


# ------------------------------------------------------------------ o .SKEL32

CABECALHO = 32
POR_QUADRO = 4 + PONTOS * 16


def ler_skel32(dados: bytes) -> tuple[int, np.ndarray, np.ndarray]:
    """O .SKEL32 do app (Skel32.kt): devolve (fps, tempos (n), pontos (n, 32, 4) com x, y, z e a visibilidade)."""
    if len(dados) < CABECALHO or dados[:4] != b"SK32":
        raise ValueError("não é um .SKEL32 (falta o \"SK32\")")
    versao, n, pontos, fps = struct.unpack_from("<iiii", dados, 4)
    if versao != 1 or pontos != PONTOS:
        raise ValueError(f"o .SKEL32 é da versão {versao} com {pontos} pontos; o pipeline lê a versão 1 com 32")
    if len(dados) < CABECALHO + n * POR_QUADRO:
        raise ValueError("o .SKEL32 está cortado")
    a = np.frombuffer(dados, dtype="<f4", count=n * (1 + PONTOS * 4), offset=CABECALHO).reshape(n, 1 + PONTOS * 4)
    return fps, a[:, 0].astype(np.float64), a[:, 1:].reshape(n, PONTOS, 4).astype(np.float64)


def gravar_skel32(fps: int, tempos: np.ndarray, pontos: np.ndarray) -> bytes:
    n = len(tempos)
    cab = b"SK32" + struct.pack("<iiii", 1, n, PONTOS, fps) + bytes(12)
    corpo = np.concatenate([np.asarray(tempos, "<f4").reshape(n, 1), np.asarray(pontos, "<f4").reshape(n, PONTOS * 4)], axis=1)
    return cab + corpo.astype("<f4").tobytes()


# ------------------------------------------------------------------ quatérnios (x, y, z, w), como o glTF

def q_mul(a: np.ndarray, b: np.ndarray) -> np.ndarray:
    ax, ay, az, aw = a
    bx, by, bz, bw = b
    return np.array([aw * bx + ax * bw + ay * bz - az * by, aw * by - ax * bz + ay * bw + az * bx,
                     aw * bz + ax * by - ay * bx + az * bw, aw * bw - ax * bx - ay * by - az * bz])


def q_inv(q: np.ndarray) -> np.ndarray:
    return np.array([-q[0], -q[1], -q[2], q[3]]) / float(np.dot(q, q))


def q_rot(q: np.ndarray, v: np.ndarray) -> np.ndarray:
    """Gira o vetor (ou os vetores (n, 3)) pelo quatérnio."""
    return np.asarray(v) @ q_matriz(q).T


def q_matriz(q: np.ndarray) -> np.ndarray:
    x, y, z, w = q / np.linalg.norm(q)
    return np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                     [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                     [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])


def q_de_matriz(m: np.ndarray) -> np.ndarray:
    t = np.trace(m)
    if t > 0:
        s = np.sqrt(t + 1.0) * 2
        q = [(m[2, 1] - m[1, 2]) / s, (m[0, 2] - m[2, 0]) / s, (m[1, 0] - m[0, 1]) / s, 0.25 * s]
    elif m[0, 0] > m[1, 1] and m[0, 0] > m[2, 2]:
        s = np.sqrt(1.0 + m[0, 0] - m[1, 1] - m[2, 2]) * 2
        q = [0.25 * s, (m[0, 1] + m[1, 0]) / s, (m[0, 2] + m[2, 0]) / s, (m[2, 1] - m[1, 2]) / s]
    elif m[1, 1] > m[2, 2]:
        s = np.sqrt(1.0 + m[1, 1] - m[0, 0] - m[2, 2]) * 2
        q = [(m[0, 1] + m[1, 0]) / s, 0.25 * s, (m[1, 2] + m[2, 1]) / s, (m[0, 2] - m[2, 0]) / s]
    else:
        s = np.sqrt(1.0 + m[2, 2] - m[0, 0] - m[1, 1]) * 2
        q = [(m[0, 2] + m[2, 0]) / s, (m[1, 2] + m[2, 1]) / s, 0.25 * s, (m[1, 0] - m[0, 1]) / s]
    q = np.array(q, dtype=np.float64)
    return q / np.linalg.norm(q)


def q_entre(a: np.ndarray, b: np.ndarray) -> np.ndarray:
    """A menor rotação que leva a direção a para a direção b (o "swing")."""
    a = a / (np.linalg.norm(a) + 1e-12)
    b = b / (np.linalg.norm(b) + 1e-12)
    c = float(np.dot(a, b))
    if c < -0.999999:
        eixo = np.cross(a, [1.0, 0, 0])
        if np.linalg.norm(eixo) < 1e-6:
            eixo = np.cross(a, [0, 1.0, 0])
        eixo /= np.linalg.norm(eixo)
        return np.array([eixo[0], eixo[1], eixo[2], 0.0])
    x = np.cross(a, b)
    q = np.array([x[0], x[1], x[2], 1.0 + c])
    return q / np.linalg.norm(q)


def q_slerp(a: np.ndarray, b: np.ndarray, t: float) -> np.ndarray:
    d = float(np.dot(a, b))
    if d < 0:
        b, d = -b, -d
    if d > 0.9995:
        q = a + t * (b - a)
        return q / np.linalg.norm(q)
    th = np.arccos(d)
    return (np.sin((1 - t) * th) * a + np.sin(t * th) * b) / np.sin(th)


def base(x: np.ndarray, y: np.ndarray) -> np.ndarray:
    """A base ortonormal (as colunas X, Y, Z) com o X na direção x e o Y o mais perto possível de y."""
    x = x / (np.linalg.norm(x) + 1e-12)
    y = y - np.dot(y, x) * x
    y = y / (np.linalg.norm(y) + 1e-12)
    return np.stack([x, y, np.cross(x, y)], axis=1)


# ------------------------------------------------------------------ a pose de repouso e as rotações de cada quadro

def repouso(quadros: np.ndarray, frente: np.ndarray | None = None) -> np.ndarray:
    """A pose de repouso (32, 3): a mediana dos quadros de frente (os de "frente" ou, sem a lista, todos), com os pés no
    chão (Y = 0) e o meio dos quadris em X = Z = 0."""
    q = quadros[:, :, :3]
    if frente is not None and np.any(frente):
        q = q[frente]
    r = np.median(q, axis=0)
    r[:, 1] -= min(r[21, 1], r[25, 1], r[20, 1], r[24, 1])
    r[:, 0] -= r[0, 0]
    r[:, 2] -= r[0, 2]
    return r


def guinada(p: np.ndarray) -> float:
    """Para onde a pessoa está virada (radianos, em volta do Y; 0 = de frente para a câmera), pela linha dos quadris e
    dos ombros: a frente é perpendicular a ela."""
    lado = (p[18] - p[22]) + (p[5] - p[12])
    return float(np.arctan2(-lado[2], lado[0]))


def _base_tronco(p: np.ndarray, esq: int, dir_: int, baixo: int, cima: int) -> np.ndarray:
    return base(p[esq] - p[dir_], p[cima] - p[baixo])


def rotacoes_globais(rest: np.ndarray, p: np.ndarray) -> np.ndarray:
    """As rotações globais (25, 4) que levam os ossos da pose de repouso para os pontos p (32, 3) de um quadro.
    O quadril, o peito e a cabeça pela base inteira (o lado e o "para cima"); os outros pelo swing a partir do pai, que
    leva a torção do pai junto (o braço não gira sozinho em volta dele mesmo)."""
    g = np.zeros((N_OSSOS, 4))
    for b, (nome, j, t, pai) in enumerate(OSSOS):
        if nome == "Hips":
            m = _base_tronco(p, 18, 22, 0, 1) @ _base_tronco(rest, 18, 22, 0, 1).T
            g[b] = q_de_matriz(m)
            continue
        if nome == "Chest":
            m = _base_tronco(p, 5, 12, 2, 3) @ _base_tronco(rest, 5, 12, 2, 3).T
            g[b] = q_de_matriz(m)
            continue
        if nome == "Head":
            m = base(p[29] - p[31], p[26] - p[3]) @ base(rest[29] - rest[31], rest[26] - rest[3]).T
            g[b] = q_de_matriz(m)
            continue
        gp = g[pai]
        if t < 0:
            g[b] = gp
            continue
        d0 = q_rot(gp, rest[t] - rest[j])
        d1 = p[t] - p[j]
        if np.linalg.norm(d1) < 1e-6 or np.linalg.norm(d0) < 1e-6:
            g[b] = gp
            continue
        g[b] = q_mul(q_entre(d0, d1), gp)
    return g


def rotacoes_locais(g: np.ndarray) -> np.ndarray:
    """A rotação de cada osso no espaço do pai (a pose de repouso tem todas as rotações = identidade)."""
    loc = np.zeros_like(g)
    for b, (_, _, _, pai) in enumerate(OSSOS):
        loc[b] = g[b] if pai < 0 else q_mul(q_inv(g[pai]), g[b])
        loc[b] /= np.linalg.norm(loc[b])
    return loc


def juntas_repouso(rest: np.ndarray) -> np.ndarray:
    """A posição da junta de cada osso (25, 3) na pose de repouso."""
    return np.array([rest[j] for _, j, _, _ in OSSOS])


def posar(vert: np.ndarray, ossos: np.ndarray, pesos: np.ndarray, rest: np.ndarray, g: np.ndarray, p: np.ndarray) -> np.ndarray:
    """O skin dos vértices (n, 3) para o quadro: cada osso b leva v para g_b (v - junta_b) + p[junta_b]."""
    jr = juntas_repouso(rest)
    out = np.zeros_like(vert)
    for k in range(ossos.shape[1]):
        for b in np.unique(ossos[:, k]):
            sel = (ossos[:, k] == b) & (pesos[:, k] > 0)
            if not np.any(sel):
                continue
            pv = (vert[sel] - jr[b]) @ q_matriz(g[b]).T + p[OSSOS[b][1]]
            out[sel] += pv * pesos[sel, k:k + 1]
    return out
