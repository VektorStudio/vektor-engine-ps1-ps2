"""HL3/HL4: a luz do mapa do Xbox assada nos vértices (a luz por vértice, Gouraud no GS).

Cada face com luz aponta (o campo luz_ofs) para uma entrada do lump 52: a página, o x e o y do bloco dela. O bloco tem
(luz_tam + 1) luxels de cada lado; o luxel de um ponto p é u = lm_s·p + lm_s.w - luz_min[0] (o mesmo para v), medido
em 20/11 na d1_trainstation_01 (o vetor cai entre 0 e luz_tam em 3.417 faces do mundo; as outras são minúsculas).

A face é cortada em quadtree no espaço dos luxels até a luz interpolada dos cantos de cada pedaço ficar a no máximo
`erro_maximo_tons` (de 0 a 255, pela luminância) dos luxels de dentro; onde a luz é lisa, a face fica inteira. Cada
pedaço é o polígono da face recortado pelo retângulo (Sutherland-Hodgman em u, v: a face é convexa e plana, a posição
3D vai junto na interpolação).

A cor do vértice é o byte da paleta da página, sem conta: no GS (MODULATE) 128 é a textura como está, e até 255 dá o
dobro (o "overbright" de 2x do Source cabe sem conta nenhuma). O OBJ grava a cor como byte / 255; 0,5 é a luz neutra.

Limite conhecido: o corte em pedaços de tamanhos diferentes deixa junções em T dentro da mesma face (as posições são
coplanares, não abre buraco no mesmo plano, mas o GS pode mostrar um pixel solto na junção): a conferir na foto.
"""
from __future__ import annotations

NEUTRA = (128, 128, 128)


def pelo_cubo(cubo, normal, escala: float, z_trocado: bool) -> tuple[int, int, int]:
    """A luz de um vértice de prop pelo cubo de luz da folha (o ambient cube do Source): a soma das 6 faces pesada pelo
    quadrado de cada componente da normal (a face de cada eixo pelo sinal), em byte do GS (luz linear x escala).
    z_trocado: no Xbox a face -z do cubo é a do chão (medido em 20/11 no vagão: o chão do lightmap dá 6 vezes o teto, e o
    cubo dá 4 vezes com as faces z trocadas e 1/4 sem a troca)."""
    nx, ny, nz = normal
    tam = (nx * nx + ny * ny + nz * nz) ** 0.5 or 1.0
    nx, ny, nz = nx / tam, ny / tam, nz / tam
    fz = (5 if nz >= 0 else 4) if z_trocado else (4 if nz >= 0 else 5)
    faces = ((0 if nx >= 0 else 1, nx * nx), (2 if ny >= 0 else 3, ny * ny), (fz, nz * nz))
    return tuple(min(255, int(round(escala * sum(cubo[f][k] * w for f, w in faces)))) for k in range(3))


def com_ganho(c, ganho) -> tuple[int, int, int]:
    """O ajuste de cor por canal (luz.ganho_rgb do hl2_parametros.json) na cor do vértice, preso em 255."""
    return tuple(min(255, int(round(c[k] * ganho[k]))) for k in range(3))


def _lum(c) -> float:
    return 0.299 * c[0] + 0.587 * c[1] + 0.114 * c[2]


class LuzDoMapa:
    def __init__(self, bsp) -> None:
        self.info = bsp.info_paginas_de_luz()
        self.paginas = bsp.paginas_de_luz()

    def bloco(self, face: dict) -> list[list[tuple[int, int, int]]]:
        e = self.info[face["luz_ofs"]]
        idx, pal = self.paginas[e["pagina"]]
        w, h = face["luz_tam"][0] + 1, face["luz_tam"][1] + 1
        if e["x"] + w > 256 or e["y"] + h > 128:
            raise ValueError(f"bloco de luz fora da página: {e}, {w}x{h}")
        return [[pal[idx[(e["y"] + y) * 256 + e["x"] + x]][:3] for x in range(w)] for y in range(h)]


def amostra(bloco, u: float, v: float) -> tuple[int, int, int]:
    """Bilinear entre os centros dos luxels (o luxel i está em u = i), com a borda presa."""
    h, w = len(bloco), len(bloco[0])
    u = min(max(u, 0.0), w - 1.0)
    v = min(max(v, 0.0), h - 1.0)
    x0, y0 = int(u), int(v)
    x1, y1 = min(x0 + 1, w - 1), min(y0 + 1, h - 1)
    fx, fy = u - x0, v - y0
    saida = []
    for k in range(3):
        a = bloco[y0][x0][k] * (1 - fx) + bloco[y0][x1][k] * fx
        b = bloco[y1][x0][k] * (1 - fx) + bloco[y1][x1][k] * fx
        saida.append(int(round(a * (1 - fy) + b * fy)))
    return tuple(saida)


def folhas(bloco, limite: float) -> list[tuple[int, int, int, int]]:
    """Os retângulos (x0, y0, x1, y1) em luxels onde a luz bilinear dos cantos basta."""
    L = [[_lum(c) for c in linha] for linha in bloco]
    saida: list[tuple[int, int, int, int]] = []

    def corta(x0, y0, x1, y1):
        c = (L[y0][x0], L[y0][x1], L[y1][x0], L[y1][x1])
        pior = 0.0
        for y in range(y0, y1 + 1):
            ty = (y - y0) / max(1, y1 - y0)
            for x in range(x0, x1 + 1):
                tx = (x - x0) / max(1, x1 - x0)
                e = c[0] * (1 - tx) * (1 - ty) + c[1] * tx * (1 - ty) + c[2] * (1 - tx) * ty + c[3] * tx * ty
                pior = max(pior, abs(e - L[y][x]))
        if pior <= limite or (x1 - x0 <= 1 and y1 - y0 <= 1):
            saida.append((x0, y0, x1, y1))
            return
        mx, my = (x0 + x1) // 2, (y0 + y1) // 2
        if x1 - x0 <= 1:
            corta(x0, y0, x1, my); corta(x0, my, x1, y1)
        elif y1 - y0 <= 1:
            corta(x0, y0, mx, y1); corta(mx, y0, x1, y1)
        else:
            corta(x0, y0, mx, my); corta(mx, y0, x1, my); corta(x0, my, mx, y1); corta(mx, my, x1, y1)

    corta(0, 0, len(bloco[0]) - 1, len(bloco) - 1)
    return saida


def _recorta(poli, eixo: int, valor: float, manter_maior: bool):
    """Sutherland-Hodgman num lado do retângulo; cada ponto é (p3d, u, v)."""
    if not poli:
        return poli
    dentro = (lambda q: q[eixo] >= valor) if manter_maior else (lambda q: q[eixo] <= valor)
    saida = []
    for i, atual in enumerate(poli):
        ant = poli[i - 1]
        a_dentro, b_dentro = dentro(ant), dentro(atual)
        if a_dentro != b_dentro:
            t = (valor - ant[eixo]) / (atual[eixo] - ant[eixo])
            p = tuple(ant[0][j] + (atual[0][j] - ant[0][j]) * t for j in range(3))
            saida.append((p, ant[1] + (atual[1] - ant[1]) * t, ant[2] + (atual[2] - ant[2]) * t))
        if b_dentro:
            saida.append(atual)
    return saida


def cor_continua(rets, bloco, u: float, v: float) -> tuple[int, int, int]:
    """A cor de um ponto pela luz em pedaços, sem emenda (21/11, a emenda que o usuário viu nas paredes): o ponto toma a
    interpolação dos cantos do MAIOR pedaço que o contém. Assim o vértice de um pedaço pequeno que cai na borda de um
    grande (a junção em T) fica com a cor que o GS já pinta ao longo dessa borda, e a linha some."""
    w, h = len(bloco[0]) - 1, len(bloco) - 1
    uc, vc = min(max(u, 0.0), float(w)), min(max(v, 0.0), float(h))
    melhor, area = None, -1
    for r in rets:
        x0, y0, x1, y1 = r
        if x0 - 1e-6 <= uc <= x1 + 1e-6 and y0 - 1e-6 <= vc <= y1 + 1e-6:
            a = (x1 - x0) * (y1 - y0)
            if a > area:
                melhor, area = r, a
    if melhor is None:
        return amostra(bloco, u, v)
    x0, y0, x1, y1 = melhor
    tx = (uc - x0) / (x1 - x0) if x1 > x0 else 0.0
    ty = (vc - y0) / (y1 - y0) if y1 > y0 else 0.0
    c00, c10, c01, c11 = bloco[y0][x0], bloco[y0][x1], bloco[y1][x0], bloco[y1][x1]
    return tuple(int(round(c00[k] * (1 - tx) * (1 - ty) + c10[k] * tx * (1 - ty) + c01[k] * (1 - tx) * ty
                           + c11[k] * tx * ty)) for k in range(3))


def soldar(polis_com_normal, passo: float = 1.0) -> int:
    """A emenda entre faces vizinhas (21/11): os vértices no mesmo ponto (até `passo` polegadas) e com a mesma frente
    (a normal arredondada) ficam com a média das cores. Cada face do BSP tem o próprio bloco de luz, e a borda de uma
    não bate exatamente com a da outra. polis_com_normal: [(pontos, cores (lista, mudada no lugar), normal)].
    Devolve quantos pontos foram soldados."""
    grupos: dict[tuple, list[tuple[list, int]]] = {}
    for pts, cores, n in polis_com_normal:
        chave_n = tuple(round(c * 4) for c in n)
        for i, p in enumerate(pts):
            grupos.setdefault((round(p[0] / passo), round(p[1] / passo), round(p[2] / passo), chave_n), []).append((cores, i))
    soldados = 0
    for membros in grupos.values():
        if len(membros) < 2:
            continue
        cs = [m[0][m[1]] for m in membros]
        if all(c == cs[0] for c in cs):
            continue
        media = tuple(int(round(sum(c[k] for c in cs) / len(cs))) for k in range(3))
        for cores, i in membros:
            cores[i] = media
        soldados += 1
    soldados += _juncoes_entre_faces(polis_com_normal, passo)
    return soldados


def _juncoes_entre_faces(polis_com_normal, passo: float, celula: float = 64.0) -> int:
    """A junção em T entre faces do mesmo plano: o vértice de uma face que cai no meio da aresta de outra toma a cor
    que o GS pinta nessa aresta (a mistura dos dois cantos dela). Sem isso fica a linha reta onde as faces se encontram."""
    def chave_plano(n, p):
        return tuple(round(c * 4) for c in n) + (round((n[0] * p[0] + n[1] * p[1] + n[2] * p[2]) / passo),)

    grade: dict[tuple, list] = {}
    for k, (pts, cores, n) in enumerate(polis_com_normal):
        cp = chave_plano(n, pts[0])
        for i in range(len(pts)):
            a, b = pts[i], pts[(i + 1) % len(pts)]
            lo = [int(min(a[j], b[j]) // celula) for j in range(3)]
            hi = [int(max(a[j], b[j]) // celula) for j in range(3)]
            for x in range(lo[0], hi[0] + 1):
                for y in range(lo[1], hi[1] + 1):
                    for z in range(lo[2], hi[2] + 1):
                        grade.setdefault((cp, x, y, z), []).append((k, i))
    mudados = 0
    for _volta in range(2):  # a aresta de um pode ter, ela mesma, um canto acertado na volta anterior
        for k, (pts, cores, n) in enumerate(polis_com_normal):
            cp = chave_plano(n, pts[0])
            for vi, p in enumerate(pts):
                cel = (cp,) + tuple(int(p[j] // celula) for j in range(3))
                for k2, i in grade.get(cel, ()):
                    if k2 == k:
                        continue
                    pts2, cores2, _ = polis_com_normal[k2]
                    a, b = pts2[i], pts2[(i + 1) % len(pts2)]
                    ab = [b[j] - a[j] for j in range(3)]
                    l2 = sum(c * c for c in ab)
                    if l2 < 1e-6:
                        continue
                    t = sum((p[j] - a[j]) * ab[j] for j in range(3)) / l2
                    if t <= 0.01 or t >= 0.99:
                        continue
                    d2 = sum((a[j] + ab[j] * t - p[j]) ** 2 for j in range(3))
                    if d2 > (passo * 0.5) ** 2:
                        continue
                    ca, cb = cores2[i], cores2[(i + 1) % len(pts2)]
                    nova = tuple(int(round(ca[c] * (1 - t) + cb[c] * t)) for c in range(3))
                    if cores[vi] != nova:
                        cores[vi] = nova
                        mudados += 1
                    break
    return mudados


def pedacos(pts, uvs_luz, bloco, limite: float):
    """Os polígonos da face já com a cor de cada vértice: [(pontos 3D, cores)]. Com mais de um pedaço, a cor sai pela
    cor_continua (sem a linha da junção em T); com a face inteira, pela amostra do próprio ponto."""
    base = [(p, u, v) for p, (u, v) in zip(pts, uvs_luz)]
    rets = folhas(bloco, limite)
    w, h = len(bloco[0]) - 1, len(bloco) - 1
    saida = []
    for x0, y0, x1, y1 in (rets if len(rets) > 1 else [(None, None, None, None)]):
        poli = base
        if x0 is not None:
            # os pedaços da borda vão até o fim do polígono (os vértices podem sair um pouco do bloco)
            if x0 > 0:
                poli = _recorta(poli, 1, x0, True)
            if x1 < w:
                poli = _recorta(poli, 1, x1, False)
            if y0 > 0:
                poli = _recorta(poli, 2, y0, True)
            if y1 < h:
                poli = _recorta(poli, 2, y1, False)
        if len(poli) < 3:
            continue
        if x0 is None:
            cores = [amostra(bloco, q[1], q[2]) for q in poli]
        else:
            cores = [cor_continua(rets, bloco, q[1], q[2]) for q in poli]
        saida.append(([q[0] for q in poli], cores))
    return saida


def melhor_diagonal(pts, uvs, cores):
    """O quadrilátero vira 2 triângulos pela diagonal de cores mais parecidas (21/11, as cunhas de luz): a diagonal
    entre cantos muito diferentes risca a parede em cunha. Devolve os três rodados para o leque começar no canto certo."""
    if len(pts) != 4:
        return pts, uvs, cores
    if abs(_lum(cores[1]) - _lum(cores[3])) < abs(_lum(cores[0]) - _lum(cores[2])):
        return pts[1:] + pts[:1], uvs[1:] + uvs[:1], cores[1:] + cores[:1]
    return pts, uvs, cores
