"""As fotos de conferência na simulação do PS2 (regra do porte: texturas de até 128 px, 4 bits no cenário e 8 nos
personagens, 640x448 em 16:9, campo de visão de 70° na horizontal, filtro bilinear).

Um desenhista pequeno em numpy, para a conferência ficar reproduzível pelo código (antes as fotos saíam de scripts
avulsos): triângulos com a textura corrigida pela perspectiva, o Z por pixel, a face de costas cortada e a cor do
vértice multiplicando a textura (o 128 = a textura como está, como no GS). A textura passa pela mesma redução do porte:
o lado até 128 px em potência de 2 e a paleta de 16 ou 256 cores.

A imagem sai em 640x448 (a tela do PS2) e é mostrada esticada para 16:9 (854x480), como a TV mostra.
"""
from __future__ import annotations

import math
from pathlib import Path

import numpy as np
from PIL import Image

LARGURA, ALTURA, FOV_H, ASPECTO = 640, 448, 70.0, 16 / 9


def textura_ps2(caminho: str | Path, bits: int, lado_max: int = 128, cache: dict | None = None) -> np.ndarray:
    """A textura reduzida como no porte: o lado em potência de 2 até lado_max e a paleta de 2^bits cores (RGB, 0-255)."""
    chave = (str(caminho), bits, lado_max)
    if cache is not None and chave in cache:
        return cache[chave]
    im = Image.open(caminho).convert("RGB")

    def pot2(n):
        return min(lado_max, 1 << max(0, (n - 1).bit_length()) if n & (n - 1) else n)
    im = im.resize((pot2(im.width), pot2(im.height)), Image.LANCZOS)
    im = im.quantize(colors=1 << bits, method=Image.Quantize.MEDIANCUT, dither=Image.Dither.NONE).convert("RGB")
    arr = np.asarray(im, dtype=np.float32)
    if cache is not None:
        cache[chave] = arr
    return arr


class Camera:
    """Olho em `pos`, olhando para `alvo`, Y para cima (o espaço do porte), FOV horizontal de 70° numa tela 16:9."""

    def __init__(self, pos, alvo, fov_h: float = FOV_H) -> None:
        self.pos = np.asarray(pos, dtype=np.float64)
        f = np.asarray(alvo, dtype=np.float64) - self.pos
        self.f = f / np.linalg.norm(f)
        r = np.cross(self.f, (0.0, 1.0, 0.0))
        self.r = r / np.linalg.norm(r)
        self.u = np.cross(self.r, self.f)
        self.tx = math.tan(math.radians(fov_h) / 2)
        self.ty = self.tx / ASPECTO

    def projetar(self, p: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
        """(x, y) em pixels de 640x448 e a profundidade; p é (n, 3)."""
        d = p - self.pos
        z = d @ self.f
        x = (d @ self.r) / (z * self.tx)
        y = (d @ self.u) / (z * self.ty)
        return np.stack([(x + 1) * LARGURA / 2, (1 - y) * ALTURA / 2], axis=1), z


class Quadro:
    def __init__(self, fundo=(40, 40, 44)) -> None:
        self.cor = np.empty((ALTURA, LARGURA, 3), dtype=np.float32)
        self.cor[:] = fundo
        self.z = np.full((ALTURA, LARGURA), np.inf, dtype=np.float32)

    def triangulos(self, cam: Camera, pos: np.ndarray, uv: np.ndarray, tex: np.ndarray, cor: np.ndarray | None = None,
                   duas_faces: bool = False, bilinear: bool = True) -> int:
        """pos (n, 3, 3), uv (n, 3, 2), cor (n, 3, 3) de 0 a 255 (128 = a textura pura). A frente é a anti-horária
        (a do OBJ do porte). Devolve os triângulos desenhados."""
        n = len(pos)
        if n == 0:
            return 0
        if cor is None:
            cor = np.full((n, 3, 3), 128.0, dtype=np.float32)
        tela, z = cam.projetar(pos.reshape(-1, 3))
        tela = tela.reshape(n, 3, 2)
        z = z.reshape(n, 3)
        th, tw = tex.shape[:2]
        feitos = 0
        for i in range(n):
            if (z[i] <= 0.05).any():
                continue
            (x0, y0), (x1, y1), (x2, y2) = tela[i]
            area = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0)
            if area == 0 or (area > 0 and not duas_faces):
                continue  # na tela o Y desce: a anti-horária do mundo vira área negativa
            xa, xb = max(int(min(x0, x1, x2)), 0), min(int(max(x0, x1, x2)) + 1, LARGURA)
            ya, yb = max(int(min(y0, y1, y2)), 0), min(int(max(y0, y1, y2)) + 1, ALTURA)
            if xa >= xb or ya >= yb:
                continue
            gx, gy = np.meshgrid(np.arange(xa, xb) + 0.5, np.arange(ya, yb) + 0.5)
            w0 = ((x1 - gx) * (y2 - gy) - (x2 - gx) * (y1 - gy)) / area
            w1 = ((x2 - gx) * (y0 - gy) - (x0 - gx) * (y2 - gy)) / area
            w2 = 1 - w0 - w1
            dentro = (w0 >= 0) & (w1 >= 0) & (w2 >= 0)
            if not dentro.any():
                continue
            iz = w0 / z[i, 0] + w1 / z[i, 1] + w2 / z[i, 2]
            zz = 1 / iz
            bloco = self.z[ya:yb, xa:xb]
            vis = dentro & (zz < bloco)
            if not vis.any():
                continue
            p0, p1, p2 = (w0 / z[i, 0]) * zz, (w1 / z[i, 1]) * zz, (w2 / z[i, 2]) * zz
            u = (p0 * uv[i, 0, 0] + p1 * uv[i, 1, 0] + p2 * uv[i, 2, 0])[vis]
            v = (p0 * uv[i, 0, 1] + p1 * uv[i, 1, 1] + p2 * uv[i, 2, 1])[vis]
            texel = _amostra(tex, u, v, tw, th, bilinear)
            c = (p0[vis, None] * cor[i, 0] + p1[vis, None] * cor[i, 1] + p2[vis, None] * cor[i, 2]) / 128.0
            alvo = self.cor[ya:yb, xa:xb]
            alvo[vis] = np.clip(texel * c, 0, 255)
            bloco[vis] = zz[vis]
            feitos += 1
        return feitos

    def salvar(self, caminho: str | Path, rotulo: str | None = None) -> Image.Image:
        im = Image.fromarray(self.cor.astype(np.uint8)).resize((854, 480), Image.NEAREST)
        if rotulo:
            from PIL import ImageDraw
            ImageDraw.Draw(im).text((8, 6), rotulo, fill=(255, 255, 255), font=fonte_rotulo())
        Path(caminho).parent.mkdir(parents=True, exist_ok=True)
        im.save(caminho)
        return im


def fonte_rotulo(tamanho: int = 14):
    """A fonte dos rótulos das fotos (com os acentos): a Arial do Windows, senão a padrão do PIL."""
    from PIL import ImageFont
    try:
        return ImageFont.truetype("arial.ttf", tamanho)
    except OSError:
        return ImageFont.load_default()


def _amostra(tex, u, v, tw, th, bilinear):
    """A textura com a UV em repetição (o GS em REPEAT); a UV é a do Source (v cresce para baixo, sem a troca do OBJ)."""
    fu = (u % 1.0) * tw - 0.5
    fv = (v % 1.0) * th - 0.5
    if not bilinear:
        return tex[np.clip(fv.round().astype(int), 0, th - 1) % th, np.clip(fu.round().astype(int), 0, tw - 1) % tw]
    x0 = np.floor(fu).astype(int)
    y0 = np.floor(fv).astype(int)
    ax = (fu - x0)[:, None]
    ay = (fv - y0)[:, None]
    x0m, x1m, y0m, y1m = x0 % tw, (x0 + 1) % tw, y0 % th, (y0 + 1) % th
    return ((tex[y0m, x0m] * (1 - ax) + tex[y0m, x1m] * ax) * (1 - ay)
            + (tex[y1m, x0m] * (1 - ax) + tex[y1m, x1m] * ax) * ay)


def carregar_obj(caminho: str | Path) -> dict[str, dict]:
    """O OBJ do porte (tools/hl2/mapa.py: v x y z r g b, vt u 1-v, f a/a b/b c/c, mtllib com map_Kd) por material:
    {material: {"pos": (n,3,3), "uv": (n,3,2) na convenção do Source, "cor": (n,3,3) 0-255, "png": caminho}}."""
    caminho = Path(caminho)
    vs, vts, cores = [], [], []
    por: dict[str, dict] = {}
    atual = None
    texturas: dict[str, str] = {}
    for linha in caminho.read_text(encoding="utf-8").splitlines():
        if linha.startswith("v "):
            p = linha.split()
            vs.append([float(x) for x in p[1:4]])
            cores.append([float(x) * 255 for x in p[4:7]] if len(p) >= 7 else [128.0] * 3)
        elif linha.startswith("vt "):
            p = linha.split()
            vts.append([float(p[1]), 1.0 - float(p[2])])
        elif linha.startswith("usemtl "):
            atual = por.setdefault(linha.split(maxsplit=1)[1], {"f": []})
        elif linha.startswith("f ") and atual is not None:
            idx = [tuple(int(x) - 1 for x in c.split("/")[:2]) for c in linha.split()[1:]]
            for i in range(1, len(idx) - 1):
                atual["f"].append((idx[0], idx[i], idx[i + 1]))
        elif linha.startswith("mtllib "):
            mtl = caminho.parent / linha.split(maxsplit=1)[1]
            nome = None
            for l2 in mtl.read_text(encoding="utf-8").splitlines():
                if l2.startswith("newmtl "):
                    nome = l2.split(maxsplit=1)[1]
                elif l2.startswith("map_Kd ") and nome:
                    texturas[nome] = l2.split(maxsplit=1)[1]
    vs_a, vt_a, cor_a = np.array(vs), np.array(vts, dtype=np.float32), np.array(cores, dtype=np.float32)
    saida = {}
    for mat, d in por.items():
        if not d["f"]:
            continue
        f = np.array(d["f"])  # (n, 3, 2): vértice, uv
        saida[mat] = {"pos": vs_a[f[:, :, 0]], "uv": vt_a[f[:, :, 1]], "cor": cor_a[f[:, :, 0]], "png": texturas.get(mat)}
    return saida


def foto_cena(materiais: dict[str, dict], cam: Camera, destino: str | Path, rotulo: str, bits: int = 4,
              raio_m: float | None = None, fundo=(150, 150, 140)) -> Image.Image:
    """A cena do OBJ do porte na simulação: as texturas do cenário em 4 bits e até 128 px. raio_m: só os triângulos
    até essa distância da câmera (para a foto sair rápida)."""
    q = Quadro(fundo)
    cache: dict = {}
    for mat, d in materiais.items():
        if not d["png"] or not Path(d["png"]).exists():
            continue
        pos, uv, cor = d["pos"], d["uv"], d["cor"]
        if raio_m is not None:
            perto = np.linalg.norm(pos.mean(axis=1) - cam.pos, axis=1) < raio_m
            pos, uv, cor = pos[perto], uv[perto], cor[perto]
        q.triangulos(cam, pos, uv, textura_ps2(d["png"], bits, cache=cache), cor)
    return q.salvar(destino, rotulo)


def luz_simples(normais: np.ndarray, direcao=(0.4, 0.8, 0.45), ambiente: float = 0.55) -> np.ndarray:
    """A cor do vértice de um personagem: o ambiente mais uma luz de lado (como as 3 luzes da VU1, aqui só uma), em 0-255
    com 128 = a textura pura. normais (n, 3, 3)."""
    d = np.asarray(direcao, dtype=np.float32)
    d /= np.linalg.norm(d)
    lam = np.clip(normais @ d, 0, 1)
    k = (ambiente + (1 - ambiente) * lam) * 128.0
    return np.repeat(k[..., None], 3, axis=-1)


def juntar_lado_a_lado(imagens: list[Image.Image], rotulos: list[str] | None = None) -> Image.Image:
    w = sum(i.width for i in imagens)
    h = max(i.height for i in imagens)
    saida = Image.new("RGB", (w, h + (18 if rotulos else 0)), (0, 0, 0))
    x = 0
    from PIL import ImageDraw
    d = ImageDraw.Draw(saida)
    for k, im in enumerate(imagens):
        saida.paste(im, (x, 18 if rotulos else 0))
        if rotulos:
            d.text((x + 6, 3), rotulos[k], fill=(255, 255, 255), font=fonte_rotulo(12))
        x += im.width
    return saida
