"""A leitura da sessão que o celular manda (a pasta que o Studio baixou e conferiu pelo SHA-256):

- manifesto.json (o modo, o Ignore_Audio_Gear, o Debug_Wireframe_Skin, a grade do rosto, a altura da pessoa);
- skeleton_32joints.skel32 (os 32 pontos em metros; o Studio grava ao lado o _limpo, com o filtro 1€ e o pé travado) e
  skeleton_imagem.skel32 (os mesmos quadros, na imagem, 0..1);
- tempos.json (o tamanho da imagem de análise, a focal, o começo e o fim de cada vídeo no relógio do .SKEL32, as fotos);
- os vídeos (videos/<etapa>.mp4, lidos pelo OpenCV) ou uma pasta de quadros (videos/<etapa>/0000.png...);
- as máscaras do modo 1 (mascaras/<etapa>.msk), a sala vazia (fundo.jpg), clipes.json e ai_manifest.json.
"""
from __future__ import annotations

import glob
import json
import os
from dataclasses import dataclass

import numpy as np

from . import esqueleto as E
from . import mascara as MK


@dataclass
class Vista:
    t: float
    etapa: str
    imagem: np.ndarray      # (h, w, 3) uint8, na resolução de análise
    mascara: np.ndarray     # (h, w) bool: a pessoa
    pts_img: np.ndarray     # (32, 4): x, y em pixels, z, visibilidade
    pts_mundo: np.ndarray   # (32, 3): metros, Y para cima, a origem no quadril
    guinada: float = 0.0
    escala: float = 0.0     # pixels por metro (a câmera fraca: u = s·X + tu, v = -s·Y + tv)
    tu: float = 0.0
    tv: float = 0.0
    focal: float = 0.0      # com a focal (o app manda), a câmera de perspectiva: u = cx + f·(X + tx)/(tz - Z)
    tx: float = 0.0
    ty: float = 0.0
    tz: float = 0.0
    cx: float = 0.0
    cy: float = 0.0


class Sessao:
    def __init__(self, pasta: str):
        self.pasta = pasta
        self.manifesto = self._json("manifesto.json", {})
        self.tempos = self._json("tempos.json", None)
        if self.tempos is None:
            raise ValueError("a sessão não tem o tempos.json (o app de antes de 17/10 não gravava): grave de novo com o app novo")
        self.clipes = self._json("clipes.json", [])
        a = self.tempos.get("analise", {})
        self.largura = int(a.get("largura", 360))
        self.altura = int(a.get("altura", 640))
        self.focal = float(a.get("focal_px", 0.0))
        esq = self.manifesto.get("esqueleto", "skeleton_32joints.skel32")
        limpo = os.path.join(pasta, os.path.splitext(esq)[0] + "_limpo.skel32")
        self.arquivo_esqueleto = limpo if os.path.isfile(limpo) else os.path.join(pasta, esq)
        self.fps, self.t, self.mundo = E.ler_skel32(open(self.arquivo_esqueleto, "rb").read())
        img = os.path.join(pasta, "skeleton_imagem.skel32")
        if not os.path.isfile(img):
            raise ValueError("falta o skeleton_imagem.skel32 (os pontos na imagem)")
        _, ti, self.imagem = E.ler_skel32(open(img, "rb").read())
        if len(ti) != len(self.t):
            raise ValueError("os dois .skel32 não têm os mesmos quadros")
        self.ignorar_acessorios = bool(self.manifesto.get("Ignore_Audio_Gear", False))
        self.debug_grade = bool(self.manifesto.get("Debug_Wireframe_Skin", False))
        self.grade_rosto = bool(self.manifesto.get("grade_rosto", False))
        self.altura_pessoa = float(self.manifesto.get("altura_pessoa", 1.75))
        f = os.path.join(pasta, "fundo.jpg")
        self.fundo = self._imagem(f) if os.path.isfile(f) else None

    def _json(self, nome, padrao):
        f = os.path.join(self.pasta, nome)
        if not os.path.isfile(f):
            return padrao
        with open(f, encoding="utf-8") as fh:
            return json.load(fh)

    def _imagem(self, caminho: str, largura: int | None = None, altura: int | None = None) -> np.ndarray:
        from PIL import Image
        im = Image.open(caminho).convert("RGB")
        w, h = largura or self.largura, altura or self.altura
        if im.size != (w, h):
            im = im.resize((w, h), Image.BILINEAR)
        return np.asarray(im)

    # -------------------------------------------------------------- os quadros dos vídeos

    def _leitor(self, video: dict):
        caminho = os.path.join(self.pasta, video["arquivo"])
        if os.path.isdir(caminho):
            arquivos = sorted(glob.glob(os.path.join(caminho, "*.png")) + glob.glob(os.path.join(caminho, "*.jpg")))
            fps = float(video.get("fps", 30))

            def ler(t: float):
                k = int(round((t - video["inicio"]) * fps))
                return self._imagem(arquivos[k]) if 0 <= k < len(arquivos) else None
            return ler
        import cv2  # o Python da AMD (tools/ia/rocm) tem o OpenCV
        cap = cv2.VideoCapture(caminho)
        if not cap.isOpened():
            raise ValueError(f"o vídeo {video['arquivo']} não abre")
        fps = cap.get(cv2.CAP_PROP_FPS) or float(video.get("fps", 30))

        def ler(t: float):
            cap.set(cv2.CAP_PROP_POS_MSEC, max(0.0, (t - video["inicio"]) * 1000.0))
            ok, q = cap.read()
            if not ok:
                return None
            q = cv2.cvtColor(q, cv2.COLOR_BGR2RGB)
            if (q.shape[1], q.shape[0]) != (self.largura, self.altura):
                q = cv2.resize(q, (self.largura, self.altura), interpolation=cv2.INTER_AREA)
            return q
        _ = fps
        return ler

    def vistas(self, etapas: tuple[str, ...] = ("ROTACAO", "CALIBRACAO_T_POSE"), maximo: int = 36) -> list[Vista]:
        """As vistas para o ajuste e a textura: os quadros gravados dos vídeos das etapas, com a máscara (o .msk, ou a
        sala vazia) e os pontos; no máximo `maximo`, espalhadas pela volta (pela guinada)."""
        out: list[Vista] = []
        for vid in self.tempos.get("videos", []):
            if not any(vid["etapa"].startswith(e) for e in etapas):
                continue
            ler = self._leitor(vid)
            msk = None
            if vid.get("mascaras") and os.path.isfile(os.path.join(self.pasta, vid["mascaras"])):
                _, _, msk = MK.ler_msk(open(os.path.join(self.pasta, vid["mascaras"]), "rb").read())
            sel = np.flatnonzero((self.t >= vid["inicio"] - 1e-3) & (self.t <= vid["fim"] + 1e-3))
            for i in sel:
                img = ler(self.t[i])
                if img is None:
                    continue
                if msk:
                    tm = np.array([m[0] for m in msk])
                    k = int(np.argmin(np.abs(tm - self.t[i])))
                    m = MK.redimensionar(msk[k][1], self.largura, self.altura) if abs(tm[k] - self.t[i]) < 0.2 else None
                else:
                    m = None
                if m is None:
                    if self.fundo is None:
                        continue
                    m = MK.pessoa_por_fundo(img, self.fundo)
                pi = self.imagem[i].copy()
                pi[:, 0] *= self.largura
                pi[:, 1] *= self.altura
                out.append(Vista(float(self.t[i]), vid["etapa"], img, m, pi, self.mundo[i, :, :3].copy()))
        for v in out:
            v.guinada = E.guinada(v.pts_mundo)
            camera_fraca(v)
            if self.focal > 0:
                camera_perspectiva(v, self.focal, self.largura / 2, self.altura / 2)
        if len(out) > maximo:
            # espalha pela volta: as guinadas em ordem, uma a cada passo
            ordem = np.argsort([v.guinada for v in out])
            out = [out[i] for i in ordem[np.linspace(0, len(out) - 1, maximo).astype(int)]]
        return out

    def fotos_rosto(self) -> list[tuple[dict, np.ndarray]]:
        """As fotos do close já de pé: o CameraX grava o JPEG deitado com o giro na etiqueta EXIF (Orientation), e o
        BitmapFactory do app mede o tamanho antes do giro. A cópia da informação de cada foto ganha "_exif" (o giro
        aplicado, 1 = nenhum) e "_tamanho_arquivo" (a largura e a altura dos pixels do arquivo, antes do giro)."""
        out = []
        for f in self.tempos.get("fotos", []):
            c = os.path.join(self.pasta, f["arquivo"])
            if os.path.isfile(c):
                from PIL import Image, ImageOps
                im = Image.open(c)
                info = dict(f)
                info["_exif"] = int(im.getexif().get(0x0112, 1) or 1)
                info["_tamanho_arquivo"] = [im.width, im.height]
                out.append((info, np.asarray(ImageOps.exif_transpose(im).convert("RGB"))))
        return out


def recorte_da_foto(info: dict, largura: int, altura: int, largura_analise: int, altura_analise: int) -> dict:
    """Onde a imagem de análise cai dentro da foto do close (DT-138), em vez de supor o mesmo recorte.

    O app põe a análise, o vídeo e a foto no mesmo ViewPort de 9:16 (Camera.kt): com ele, a foto tem a proporção da
    análise e é só a análise em mais pixels. Se a proporção não bate (o aparelho não aplicou o recorte do ViewPort na
    foto e ela saiu com a proporção do sensor), a análise é o miolo da foto na proporção dela (o ViewPort centraliza: o
    FILL_CENTER padrão) e o lado que sobra é cortado igual dos dois lados. A foto deitada sem a etiqueta do giro não tem
    como ser posta de pé sem adivinhar o sentido (90° ou 270°): é recusada.

    Devolve {"escala" (pixels da foto por pixel da análise), "x0", "y0" (o canto da análise na foto), "modo"
    ("igual" | "centro"), "avisos": [...]}; com "recusada": o motivo, a foto não serve."""
    avisos = []
    aa = largura_analise / altura_analise
    af = largura / altura
    if (af > 1) != (aa > 1) and abs(af - 1) > 0.02:
        return {"recusada": f"a foto está {'deitada' if af > 1 else 'em pé'} ({largura}x{altura}) e a análise não "
                            f"({largura_analise}x{altura_analise}), sem a etiqueta EXIF do giro"}
    decl = info.get("largura"), info.get("altura")
    arq = info.get("_tamanho_arquivo")
    if decl[0] and decl[1] and sorted(decl) != sorted([largura, altura]) and (arq is None or list(decl) != list(arq)):
        avisos.append(f"o tempos.json diz {decl[0]}x{decl[1]} e a foto tem {largura}x{altura}: vale o tamanho da foto")
    if abs(af / aa - 1) <= 0.01:
        return {"escala": largura / largura_analise, "x0": 0.0, "y0": 0.0, "modo": "igual", "avisos": avisos}
    if af > aa:  # sobra largura: os lados cortados
        lu = altura * aa
        r = {"escala": altura / altura_analise, "x0": (largura - lu) / 2, "y0": 0.0}
    else:        # sobra altura: em cima e embaixo cortados
        au = largura / aa
        r = {"escala": largura / largura_analise, "x0": 0.0, "y0": (altura - au) / 2}
    avisos.append(f"a foto ({largura}x{altura}) não tem a proporção da análise ({largura_analise}x{altura_analise}): "
                  "a análise é o miolo dela (o recorte do ViewPort, centralizado)")
    r.update({"modo": "centro", "avisos": avisos})
    return r


def camera_fraca(v: Vista) -> None:
    """A câmera fraca do quadro (u = s·X + tu, v = -s·Y + tv), pelos mínimos quadrados entre os pontos em metros e na
    imagem (só os visíveis)."""
    ok = v.pts_img[:, 3] > 0.5
    if ok.sum() < 6:
        ok[:] = True
    X, Y = v.pts_mundo[ok, 0], v.pts_mundo[ok, 1]
    u, w = v.pts_img[ok, 0], v.pts_img[ok, 1]
    # [X 1 0; -Y 0 1] [s tu tv]ᵀ = [u; v]
    A = np.zeros((2 * len(X), 3))
    A[0::2, 0], A[0::2, 1] = X, 1
    A[1::2, 0], A[1::2, 2] = -Y, 1
    b = np.empty(2 * len(X))
    b[0::2], b[1::2] = u, w
    s, tu, tv = np.linalg.lstsq(A, b, rcond=None)[0]
    v.escala, v.tu, v.tv = float(s), float(tu), float(tv)


def camera_perspectiva(v: Vista, focal: float, cx: float, cy: float) -> None:
    """A posição da câmera no quadro (tx, ty, tz) pela perspectiva com a focal conhecida, partindo da câmera fraca (a
    distância = focal / escala). O celular fica reto (o gating prende a inclinação em ±1,5°): sem rotação."""
    from scipy.optimize import least_squares
    ok = v.pts_img[:, 3] > 0.5
    if ok.sum() < 6:
        ok[:] = True
    P, uv = v.pts_mundo[ok], v.pts_img[ok, :2]

    def resto(x):
        zc = np.maximum(x[2] - P[:, 2], 0.05)
        return np.concatenate([cx + focal * (P[:, 0] + x[0]) / zc - uv[:, 0], cy - focal * (P[:, 1] + x[1]) / zc - uv[:, 1]])
    d0 = focal / max(v.escala, 1e-6)
    x0 = np.array([(v.tu - cx) * d0 / focal, -(v.tv - cy) * d0 / focal, d0])
    r = least_squares(resto, x0)
    v.focal, v.cx, v.cy = focal, cx, cy
    v.tx, v.ty, v.tz = (float(a) for a in r.x)


def projetar(v: Vista, p: np.ndarray) -> np.ndarray:
    """O ponto (..., 3) do quadro na imagem (..., 2), em pixels."""
    if v.focal > 0:
        zc = np.maximum(v.tz - p[..., 2], 0.05)
        return np.stack([v.cx + v.focal * (p[..., 0] + v.tx) / zc, v.cy - v.focal * (p[..., 1] + v.ty) / zc], axis=-1)
    return np.stack([v.escala * p[..., 0] + v.tu, -v.escala * p[..., 1] + v.tv], axis=-1)


def direcao_camera(v: Vista, p: np.ndarray) -> np.ndarray:
    """A direção do ponto para a câmera (..., 3), unitária."""
    if v.focal > 0:
        c = np.array([-v.tx, -v.ty, v.tz])
        d = c - p
        return d / (np.linalg.norm(d, axis=-1, keepdims=True) + 1e-12)
    return np.broadcast_to(np.array([0.0, 0.0, 1.0]), p.shape)


def repouso_da_volta(vistas: list[Vista]) -> np.ndarray:
    """A pose de repouso: cada quadro da volta desvirado pela guinada dele, e a mediana."""
    from .sintetico import girar_y
    q = np.stack([girar_y(v.pts_mundo, -v.guinada) for v in vistas])
    return E.repouso(np.concatenate([q, np.ones(q.shape[:2] + (1,))], axis=2))
