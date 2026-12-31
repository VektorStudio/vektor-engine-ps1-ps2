"""O Modelo 3D exato (item 57): as fotos do celular viram a malha exata da pessoa pela fotogrametria, só no PC.

- O COLMAP 4.2.1 (BSD-3) acha as poses das fotos e a nuvem de pontos; o OpenMVS 2.4.0 (AGPL-3.0, uso local, sem ir com o
  jogo) faz a malha densa e a textura. Os dois pela CPU (a placa AMD não tem CUDA), instalados por
  tools/fotogrametria_setup/instalar.sh em tools/fotogrametria/ (fora do git).
- Os dois jeitos do app: o jeito 1 ("volta": outra pessoa anda em volta, ~100 fotos em 3 alturas, cada uma com a pose do
  ARCore e a profundidade) e o jeito 2 ("tripe": o celular parado e a pessoa girando; as vistas são os quadros do vídeo
  da volta, com a máscara da pessoa, para o COLMAP só casar os pontos do corpo).
- O ajuste fino (código próprio): a reconstrução do COLMAP não tem escala nem "cima"; com o ARCore, a semelhança (escala,
  giro e posição) que leva os centros das câmeras do COLMAP aos do ARCore (o método de Umeyama, com os piores 20% fora)
  põe a malha em metros e de pé; a profundidade do ARCore confere a escala (ou dá a escala, quando não há poses). Sem
  nada disso (o tripé), o "cima" é a média do "cima" das câmeras e a escala é a altura da pessoa que o app mandou.
- Sai a malha exata (modelo_exato.obj/.mtl/.png, em metros, Y para cima, os pés em Y = 0, a frente em +Z), a versão
  leve (modelo_leve.obj, a base das reduções do Studio para cada console) e o relatorio_exato.json com o tempo de cada
  passo, o que foi medido e os avisos.
"""
from __future__ import annotations

import json
import math
import os
import shutil
import struct
import subprocess
import sys
import time

import numpy as np

# ------------------------------------------------------------------ utilidades (também usadas pelo sintético)


def quaternio_de_matriz(R: np.ndarray) -> tuple[float, float, float, float]:
    """(qx, qy, qz, qw) da matriz de giro 3x3 (o mesmo formato da pose do ARCore)."""
    t = R[0, 0] + R[1, 1] + R[2, 2]
    if t > 0:
        s = math.sqrt(t + 1.0) * 2
        return ((R[2, 1] - R[1, 2]) / s, (R[0, 2] - R[2, 0]) / s, (R[1, 0] - R[0, 1]) / s, 0.25 * s)
    i = int(np.argmax([R[0, 0], R[1, 1], R[2, 2]]))
    if i == 0:
        s = math.sqrt(1.0 + R[0, 0] - R[1, 1] - R[2, 2]) * 2
        return (0.25 * s, (R[0, 1] + R[1, 0]) / s, (R[0, 2] + R[2, 0]) / s, (R[2, 1] - R[1, 2]) / s)
    if i == 1:
        s = math.sqrt(1.0 + R[1, 1] - R[0, 0] - R[2, 2]) * 2
        return ((R[0, 1] + R[1, 0]) / s, 0.25 * s, (R[1, 2] + R[2, 1]) / s, (R[0, 2] - R[2, 0]) / s)
    s = math.sqrt(1.0 + R[2, 2] - R[0, 0] - R[1, 1]) * 2
    return ((R[0, 2] + R[2, 0]) / s, (R[1, 2] + R[2, 1]) / s, 0.25 * s, (R[1, 0] - R[0, 1]) / s)


def matriz_de_quaternio(qx: float, qy: float, qz: float, qw: float) -> np.ndarray:
    n = math.sqrt(qx * qx + qy * qy + qz * qz + qw * qw) or 1.0
    x, y, z, w = qx / n, qy / n, qz / n, qw / n
    return np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                     [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                     [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])


# O .d16 do app (a profundidade do ARCore): "D16\0", a largura e a altura (int32 little-endian), depois os milímetros
# (uint16 little-endian, linha por linha; 0 = sem medida). É o que o Fotogrametria.kt grava.
def gravar_d16(caminho: str, mm: np.ndarray) -> None:
    h, w = mm.shape
    with open(caminho, "wb") as fp:
        fp.write(b"D16\0" + struct.pack("<ii", w, h) + mm.astype("<u2").tobytes())


def ler_d16(caminho: str) -> np.ndarray:
    with open(caminho, "rb") as fp:
        d = fp.read()
    if len(d) < 12 or d[:4] != b"D16\0":
        raise ValueError(f"{caminho} não é um .d16 do app")
    w, h = struct.unpack("<ii", d[4:12])
    if w <= 0 or h <= 0 or len(d) != 12 + 2 * w * h:
        raise ValueError(f"{caminho}: o tamanho não bate com {w}x{h}")
    return np.frombuffer(d, "<u2", offset=12).reshape(h, w).astype(np.float64)


# (05/11/2026) o recorte da pessoa no jeito 1: o recorte_pessoa.py roda no Python da webcam (o que tem o MediaPipe)
AQUI = os.path.dirname(os.path.abspath(__file__))
RECORTE_PY = os.path.join(AQUI, "recorte_pessoa.py")
PYTHON_WEBCAM = os.path.normpath(os.path.join(AQUI, "..", "captura_webcam", ".venv", "Scripts" if os.name == "nt" else "bin",
                                              "python.exe" if os.name == "nt" else "python"))


def recortar_fotos(img_dir: str, msk_dir: str, python: str | None = None, fundo: str = "", olhos_json: str | None = None) -> dict:
    """As máscaras da pessoa de cada foto (o recorte_pessoa.py). Devolve {foto: cobertura ou None}; levanta OSError ou
    RuntimeError se o Python da webcam ou o modelo faltarem ou o recorte falhar."""
    python = python or PYTHON_WEBCAM
    if not os.path.exists(python):
        raise OSError(f"falta o Python da webcam ({python}): tools/captura_webcam")
    args = [python, "-I", RECORTE_PY, "--entrada", img_dir, "--saida", msk_dir]
    if fundo in ("branco", "verde"):
        args += ["--fundo", fundo]
    if olhos_json:
        args += ["--olhos-json", olhos_json]
    r = subprocess.run(args, capture_output=True, text=True,
                       encoding="utf-8", errors="replace", timeout=1800)
    linhas = [l for l in r.stdout.splitlines() if l.startswith("{")]
    if r.returncode != 0 or not linhas:
        raise RuntimeError("o recorte da pessoa falhou: " + (r.stderr.strip().splitlines() or ["sem saída"])[-1])
    return json.loads(linhas[-1])


class FotogrametriaErro(Exception):
    pass


def _log(msg: str) -> None:
    print("EXATO " + msg, flush=True)


# ------------------------------------------------------------------ as ferramentas


def ferramentas() -> dict:
    """O colmap.exe e a pasta do OpenMVS (PS1_FOTOGRAMETRIA_DIR, ou tools/fotogrametria do repositório principal)."""
    base = os.environ.get("PS1_FOTOGRAMETRIA_DIR")
    if not base:
        aqui = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
        base = os.path.join(aqui, "tools", "fotogrametria")
        if not os.path.isdir(base):
            # num worktree (.claude/worktrees/x): as ferramentas ficam no repositório principal
            try:
                comum = subprocess.run(["git", "-C", aqui, "rev-parse", "--path-format=absolute", "--git-common-dir"],
                                       capture_output=True, text=True, timeout=20).stdout.strip()
                if comum:
                    base = os.path.join(os.path.dirname(comum), "tools", "fotogrametria")
            except OSError:
                pass
    colmap = None
    mvs = None
    for r, _, arqs in os.walk(base) if os.path.isdir(base) else []:
        low = {a.lower(): a for a in arqs}
        if colmap is None and "colmap.exe" in low:
            colmap = os.path.join(r, low["colmap.exe"])
        if mvs is None and "densifypointcloud.exe" in low:
            mvs = r
    return {"pasta": base, "colmap": colmap, "openmvs": mvs}


def falta(fer: dict) -> list[str]:
    out = []
    if not fer.get("colmap"):
        out.append("o COLMAP (sh tools/fotogrametria_setup/instalar.sh)")
    if not fer.get("openmvs"):
        out.append("o OpenMVS (sh tools/fotogrametria_setup/instalar.sh)")
    return out


def _rodar(args: list[str], cwd: str, nome: str, tempos: dict) -> str:
    t0 = time.time()
    _log(f"{nome}...")
    r = subprocess.run(args, cwd=cwd, capture_output=True, text=True, encoding="utf-8", errors="replace")
    tempos[nome] = round(time.time() - t0, 1)
    saida = (r.stdout or "") + (r.stderr or "")
    with open(os.path.join(cwd, f"log_{nome}.txt"), "w", encoding="utf-8") as fp:
        fp.write(" ".join(args) + "\n\n" + saida)
    if r.returncode != 0:
        fim = " | ".join([l.strip() for l in saida.splitlines() if l.strip()][-4:])
        raise FotogrametriaErro(f"{nome} falhou (código {r.returncode}): {fim}")
    _log(f"{nome}: {tempos[nome]} s")
    return saida


# ------------------------------------------------------------------ a entrada (os dois jeitos)


def preparar(sessao: str, trabalho: str, recorte: bool = True) -> dict:
    """As imagens e as máscaras da pessoa na pasta de trabalho (o jeito 2 traz as dele; no jeito 1, com [recorte], o
    recorte_pessoa.py faz uma por foto); devolve a lente, as referências do ARCore e o jeito."""
    with open(os.path.join(sessao, "manifesto.json"), encoding="utf-8") as fp:
        man = json.load(fp)
    img_dir = os.path.join(trabalho, "imagens")
    os.makedirs(img_dir, exist_ok=True)
    info: dict = {"altura_pessoa": float(man.get("altura_pessoa", 1.75)), "avisos": [],
                  # (05/11/2026) a parede da sala (o app marca: branco ou verde), para o recorte pela cor
                  "fundo": str(man.get("fundo", "") or ""),
                  # (05/11/2026) o rosto e busto pela webcam: a escala pelas pupilas, não pela altura
                  "alvo": str(man.get("alvo", "corpo") or "corpo"), "pupilas_m": float(man.get("pupilas_cm", 6.3)) / 100}
    poses = os.path.join(sessao, "fotogrametria", "poses.json")
    if os.path.exists(poses):
        with open(poses, encoding="utf-8") as fp:
            P = json.load(fp)
        k = P["intrinsecos"]
        info.update(jeito=P.get("jeito", "volta"), lente=(k["fx"], k["fy"], k["cx"], k["cy"]), largura=k["largura"], altura=k["altura"],
                    centro=np.array(P.get("centro", [0, 0, 0]), float), chao_y=P.get("chao_y"), refs={}, prof={}, mascaras=None,
                    lente_exata=bool(P.get("arcore", True)), camera_ar=P.get("camera_ar", ""), frente_foto=P.get("frente_foto"))
        if P.get("travas", True) is False:
            info["avisos"].append("as fotos vieram sem as travas de exposição e de branco (o ARCore normal): o tom da pele pode variar")
        for f in P["fotos"]:
            nome = os.path.basename(f["arquivo"])
            src = os.path.join(sessao, f["arquivo"])
            if not os.path.exists(src):
                info["avisos"].append(f"falta a foto {f['arquivo']}")
                continue
            shutil.copyfile(src, os.path.join(img_dir, nome))
            if not info["lente_exata"]:
                _endireitar(os.path.join(img_dir, nome), info)
            if P.get("arcore", True) and f.get("pose"):
                q = f["pose"]
                info["refs"][nome] = (np.array(q[:3], float), matriz_de_quaternio(*q[3:7]))
            if "faixa" in f:
                info.setdefault("voltas", {})[nome] = int(f["faixa"])
            # o ângulo de cada foto em volta (graus desde a 1ª): o exato que o app mediu, ou o meio da fatia de 10°
            if "angulo" in f:
                info.setdefault("angulos", {})[nome] = float(f["angulo"])
            elif "setor" in f:
                info.setdefault("angulos", {})[nome] = int(f["setor"]) * 10 + 5.0
            if f.get("profundidade") and os.path.exists(os.path.join(sessao, f["profundidade"])):
                info["prof"][nome] = os.path.join(sessao, f["profundidade"])
        info["frente"] = None
        primeiras = [f for f in P["fotos"] if f.get("pose")]
        if primeiras:
            # a primeira foto é tirada de frente para a pessoa (o app pede): a frente aponta do centro para essa câmera
            c0 = np.array(primeiras[0]["pose"][:3], float)
            d = c0 - info["centro"]
            d[1] = 0
            if np.linalg.norm(d) > 1e-6:
                info["frente"] = d / np.linalg.norm(d)
        info["n"] = len(os.listdir(img_dir))
        # a lente vale para a foto do tamanho que o app gravou: outra medida daria poses erradas sem aviso
        from PIL import Image
        for nome in sorted(os.listdir(img_dir))[:1]:
            with Image.open(os.path.join(img_dir, nome)) as im:
                if im.size != (int(info["largura"]), int(info["altura"])):
                    raise FotogrametriaErro(f"a foto {nome} tem {im.size[0]}x{im.size[1]}, mas a lente do poses.json é de "
                                            f"{info['largura']}x{info['altura']}")
        if recorte and info.get("jeito") != "objeto":
            _recorte_jeito1(img_dir, os.path.join(trabalho, "mascaras"), info)
        elif info["alvo"] == "busto":
            # sem o recorte, o busto ainda precisa dos olhos para a escala: o recorte roda e as máscaras ficam de fora
            _recorte_jeito1(img_dir, os.path.join(trabalho, "mascaras_sem_uso"), info)
            info.pop("mascaras", None)
            info.pop("recorte", None)
        return info
    # o jeito 2 (o tripé): os quadros da volta com a máscara da pessoa (o PC do jeito de hoje lê a sessão)
    from .sessao import Sessao
    from PIL import Image

    s = Sessao(sessao)
    vistas = s.vistas()
    msk_dir = os.path.join(trabalho, "mascaras")
    os.makedirs(msk_dir, exist_ok=True)
    for i, v in enumerate(vistas):
        nome = f"v_{i:03d}.jpg"
        Image.fromarray(np.asarray(v.imagem, np.uint8)).save(os.path.join(img_dir, nome), quality=95)
        Image.fromarray((np.asarray(v.mascara, bool) * 255).astype(np.uint8)).save(os.path.join(msk_dir, nome + ".png"))
    h, w = (vistas[0].imagem.shape[:2]) if vistas else (s.altura, s.largura)
    info.update(jeito="tripe", lente=(s.focal, s.focal, w / 2, h / 2), largura=w, altura=h, centro=None, chao_y=None, refs={}, prof={},
                mascaras=msk_dir, frente=None, n=len(vistas), lente_exata=False)
    return info


def _apagar_riscos_do_rosto(img_dir: str, tempos: dict, info: dict) -> None:
    """(05/11/2026) O rosto riscado: as fotos que pintam a malha perdem os riscos de caneta do rosto (rosto.py)."""
    from . import rosto as RO

    t = time.time()
    try:
        if not os.path.exists(PYTHON_WEBCAM):
            raise OSError(f"falta o Python da webcam ({PYTHON_WEBCAM})")
        caixas = RO.caixas_do_rosto(img_dir, PYTHON_WEBCAM, RECORTE_PY)
        res = RO.apagar_riscos(img_dir, caixas)
    except (OSError, RuntimeError, ValueError, subprocess.TimeoutExpired) as e:
        info["avisos"].append(f"os riscos do rosto ficaram na textura ({e})")
        return
    finally:
        tempos["rosto_riscos"] = round(time.time() - t, 1)
    info["rosto_riscos"] = res
    _log(f"riscos do rosto apagados em {res['fotos_apagadas']} de {res['fotos_com_rosto']} fotos com o rosto ({res['pixels_apagados']} pixels)")
    if not res["fotos_com_rosto"]:
        info["avisos"].append("o rosto não foi achado em nenhuma foto: os riscos ficaram na textura")


def _recorte_jeito1(img_dir: str, msk_dir: str, info: dict) -> None:
    """(05/11/2026) A máscara da pessoa em cada foto do jeito 1, para o COLMAP não casar os pontos do fundo. A foto em que
    a pessoa não foi achada vai sem máscara (inteira, como antes); sem o Python da webcam, nenhuma vai, com o aviso."""
    olhos_json = os.path.join(os.path.dirname(msk_dir), "olhos.json") if info.get("alvo") == "busto" else None
    try:
        res = recortar_fotos(img_dir, msk_dir, fundo=info.get("fundo", ""), olhos_json=olhos_json)
        if olhos_json and os.path.exists(olhos_json):
            with open(olhos_json, encoding="utf-8") as fp:
                info["olhos"] = json.load(fp)
    except (OSError, RuntimeError, ValueError, subprocess.TimeoutExpired) as e:
        info["avisos"].append(f"sem o recorte da pessoa ({e}): o COLMAP usou as fotos inteiras, com o fundo")
        info["recorte"] = {"com_mascara": 0, "sem_mascara": info["n"]}
        return
    com = [n for n, c in res.items() if c is not None]
    info["recorte"] = {"com_mascara": len(com), "sem_mascara": len(res) - len(com),
                       "cobertura_media": round(float(np.mean([res[n] for n in com])), 4) if com else None}
    if com:
        info["mascaras"] = msk_dir
    if len(res) - len(com):
        info["avisos"].append(f"o recorte não achou a pessoa em {len(res) - len(com)} de {len(res)} fotos: essas foram inteiras")


def _endireitar(caminho: str, info: dict) -> None:
    """Sem o ARCore, a foto vem da câmera comum (CameraX), que grava o giro no EXIF em vez de girar os pixels: o COLMAP
    lê os pixels como estão, então a foto é girada de verdade aqui (e a lente troca a largura pela altura)."""
    from PIL import Image, ImageOps

    with Image.open(caminho) as im:
        o = im.getexif().get(0x0112, 1)
        if o == 1:
            return
        im2 = ImageOps.exif_transpose(im)
    im2.save(caminho, quality=95)
    if o in (5, 6, 7, 8) and not info.get("_girada"):
        fx, fy, cx, cy = info["lente"]
        info["lente"] = (fy, fx, cy, cx)
        info["largura"], info["altura"] = info["altura"], info["largura"]
        info["_girada"] = True


# ------------------------------------------------------------------ o COLMAP


def _ler_imagens_txt(caminho: str) -> dict:
    """images.txt do COLMAP → {nome: (R mundo→câmera, t)}."""
    out = {}
    with open(caminho, encoding="utf-8") as fp:
        linhas = [l for l in fp if not l.startswith("#")]
    for i in range(0, len(linhas) - 1, 2):
        p = linhas[i].split()
        if len(p) < 10:
            continue
        qw, qx, qy, qz = map(float, p[1:5])
        t = np.array(list(map(float, p[5:8])))
        out[p[9]] = (matriz_de_quaternio(qx, qy, qz, qw), t)
    return out


def _ler_cameras_txt(caminho: str) -> tuple | None:
    """cameras.txt do COLMAP → a lente (fx, fy, cx, cy) refinada da 1ª câmera (todas as fotos usam a mesma)."""
    if not os.path.exists(caminho):
        return None
    with open(caminho, encoding="utf-8") as fp:
        for l in fp:
            p = l.split()
            if l.startswith("#") or len(p) < 7:
                continue
            par = list(map(float, p[4:]))
            if p[1] in ("PINHOLE", "OPENCV", "FULL_OPENCV"):
                return par[0], par[1], par[2], par[3]
            return par[0], par[0], par[1], par[2]  # SIMPLE_PINHOLE, SIMPLE_RADIAL, RADIAL
    return None


def triangular(vistas: list) -> np.ndarray:
    """O ponto 3D visto em [vistas] = [(P 3x4, (x, y))], pelo DLT (os mínimos quadrados de todas as vistas)."""
    A = []
    for P, (x, y) in vistas:
        A.append(x * P[2] - P[0])
        A.append(y * P[2] - P[1])
    _, _, Vt = np.linalg.svd(np.array(A))
    X = Vt[-1]
    return X[:3] / X[3]


def _reprojecao(P: np.ndarray, X: np.ndarray, xy) -> float:
    q = P @ np.append(X, 1.0)
    if q[2] <= 1e-9:
        return 1e9  # atrás da câmera
    return float(np.hypot(q[0] / q[2] - xy[0], q[1] / q[2] - xy[1]))


def distancia_dos_olhos(colmap_imgs: dict, olhos: dict, lente: tuple, vis_min: float = 0.8) -> dict | None:
    """(05/11/2026) A distância entre os olhos no mundo do COLMAP: cada olho (os pontos 2 e 5 da pose) é triangulado das
    fotos em que ele aparece, sem as vistas que erram demais (o MediaPipe chuta os olhos de quem está de costas). Devolve
    {"d", "vistas", "erro_px"} ou None (menos de 3 vistas boas de um olho)."""
    fx, fy, cx, cy = lente
    K = np.array([[fx, 0, cx], [0, fy, cy], [0, 0, 1.0]])
    por: list[list] = [[], []]
    for nome, (R, t) in colmap_imgs.items():
        o = (olhos or {}).get(nome)
        if not o:
            continue
        P = K @ np.hstack([R, np.asarray(t, float).reshape(3, 1)])
        for k in (0, 1):
            x, y, v = o[k]
            if v >= vis_min:
                por[k].append((P, (x, y)))
    pontos, vistas, erros = [], [], []
    for vs in por:
        if len(vs) < 3:
            return None
        X = triangular(vs)
        for _ in range(3):
            e = np.array([_reprojecao(P, X, xy) for P, xy in vs])
            lim = max(3.0 * float(np.median(e)), 6.0)
            bons = [v for v, ei in zip(vs, e) if ei <= lim]
            if len(bons) < 3 or len(bons) == len(vs):
                break
            vs = bons
            X = triangular(vs)
        pontos.append(X)
        vistas.append(len(vs))
        erros.append(round(float(np.median([_reprojecao(P, X, xy) for P, xy in vs])), 2))
    return {"d": float(np.linalg.norm(pontos[0] - pontos[1])), "vistas": vistas, "erro_px": erros}


# DT-408: a semente dos sorteios do COLMAP (o RANSAC das duas vistas e o mapeador)
SEMENTE = 1


def colmap(trabalho: str, fer: dict, info: dict, tempos: dict) -> dict:
    """As poses pelo COLMAP; devolve {nome: (R, t)} do melhor modelo e a pasta das imagens sem distorção."""
    c = fer["colmap"]
    db = os.path.join(trabalho, "banco.db")
    if os.path.exists(db):
        os.remove(db)
    fx, fy, cx, cy = info["lente"]
    args = [c, "feature_extractor", "--database_path", db, "--image_path", os.path.join(trabalho, "imagens"),
            "--ImageReader.camera_model", "PINHOLE", "--ImageReader.single_camera", "1",
            "--ImageReader.camera_params", f"{fx},{fy},{cx},{cy}", "--FeatureExtraction.use_gpu", "0"]
    if info.get("mascaras"):
        args += ["--ImageReader.mask_path", info["mascaras"]]
    _rodar(args, trabalho, "colmap_pontos", tempos)
    # até ~150 fotos, todas contra todas (o jeito 1 dá ~100); acima, em sequência (os quadros do vídeo)
    # DT-408: as sementes fixas (o COLMAP 4.2.1 sorteia uma a cada rodada com o -1 padrão): a mesma sessão dá a mesma
    # reconstrução, com a máquina ocupada ou não (no gate de 22/10, a precisão variou de 0,61 a 6,2 cm entre rodadas)
    semente = ["--TwoViewGeometry.random_seed", str(SEMENTE)]
    if info["n"] <= 160:
        _rodar([c, "exhaustive_matcher", "--database_path", db, "--FeatureMatching.use_gpu", "0", *semente], trabalho, "colmap_casar", tempos)
    else:
        _rodar([c, "sequential_matcher", "--database_path", db, "--FeatureMatching.use_gpu", "0", *semente], trabalho, "colmap_casar", tempos)
    esp = os.path.join(trabalho, "esparso")
    shutil.rmtree(esp, ignore_errors=True)
    os.makedirs(esp)
    _rodar([c, "mapper", "--database_path", db, "--image_path", os.path.join(trabalho, "imagens"), "--output_path", esp,
            # a lente do ARCore é a medida; a do jeito sem ARCore e a do tripé são aproximadas: o COLMAP refina a focal
            "--Mapper.ba_refine_focal_length", "0" if info.get("lente_exata") else "1", "--Mapper.ba_refine_principal_point", "0",
            "--Mapper.ba_refine_extra_params", "0", "--Mapper.random_seed", str(SEMENTE)],
           trabalho, "colmap_poses", tempos)
    melhor, imgs = None, {}
    for m in sorted(os.listdir(esp)):
        d = os.path.join(esp, m)
        if not os.path.isdir(d):
            continue
        txt = os.path.join(trabalho, "esparso_txt_" + m)
        os.makedirs(txt, exist_ok=True)
        _rodar([c, "model_converter", "--input_path", d, "--output_path", txt, "--output_type", "TXT"], trabalho, "colmap_txt_" + m, tempos)
        ii = _ler_imagens_txt(os.path.join(txt, "images.txt"))
        if len(ii) > len(imgs):
            melhor, imgs = d, ii
            info["lente_colmap"] = _ler_cameras_txt(os.path.join(txt, "cameras.txt")) or info["lente"]
    if melhor is None or len(imgs) < 3:
        raise FotogrametriaErro("o COLMAP não achou as poses (as fotos não casaram): tire mais fotos, com mais luz e sem tremer")
    info["registradas"] = len(imgs)
    _log(f"COLMAP: {len(imgs)} de {info['n']} fotos com pose")
    if len(imgs) < 0.6 * info["n"]:
        info["avisos"].append(f"só {len(imgs)} de {info['n']} fotos entraram (as outras não casaram)")
    denso = os.path.join(trabalho, "denso")
    shutil.rmtree(denso, ignore_errors=True)
    _rodar([c, "image_undistorter", "--image_path", os.path.join(trabalho, "imagens"), "--input_path", melhor, "--output_path", denso,
            "--output_type", "COLMAP", "--max_image_size", "2000"], trabalho, "colmap_sem_distorcao", tempos)
    return imgs


# ------------------------------------------------------------------ o OpenMVS


def openmvs(trabalho: str, fer: dict, tempos: dict, nivel: int = 1, faces_leve: int = 60000, rosto_riscado: bool = False,
            info: dict | None = None) -> dict:
    """A malha densa e a textura pelo OpenMVS (CPU). Devolve os caminhos do .obj exato e do leve. Com [rosto_riscado], os
    riscos de caneta do rosto ajudam a nuvem densa e a malha e saem das fotos antes da textura (rosto.py)."""
    d = fer["openmvs"]

    def exe(n):
        return os.path.join(d, n + ".exe")

    _rodar([exe("InterfaceCOLMAP"), "-w", trabalho, "-i", "denso", "-o", "cena.mvs", "--image-folder", os.path.join(trabalho, "denso", "images")], trabalho, "mvs_importar", tempos)
    _rodar([exe("DensifyPointCloud"), "-w", trabalho, "-i", "cena.mvs", "-o", "cena_densa.mvs", "--resolution-level", str(nivel),
            "--max-threads", "0"], trabalho, "mvs_nuvem_densa", tempos)
    _rodar([exe("ReconstructMesh"), "-w", trabalho, "-i", "cena_densa.mvs", "-p", "cena_densa.ply", "-o", "cena_malha.mvs",
            "--max-threads", "0"], trabalho, "mvs_malha", tempos)
    malha_ply = "cena_malha.ply"
    if rosto_riscado:
        _apagar_riscos_do_rosto(os.path.join(trabalho, "denso", "images"), tempos, info if info is not None else {"avisos": []})
    _rodar([exe("TextureMesh"), "-w", trabalho, "-i", "cena_densa.mvs", "-m", malha_ply, "-o", "exato.mvs", "--export-type", "obj",
            "--max-threads", "0"], trabalho, "mvs_textura", tempos)
    # a leve: a mesma malha reduzida pelo próprio TextureMesh, com a textura refeita nela (a base das reduções do Studio)
    nf = _contar_faces_ply(os.path.join(trabalho, malha_ply))
    razao = min(1.0, faces_leve / max(nf, 1))
    _rodar([exe("TextureMesh"), "-w", trabalho, "-i", "cena_densa.mvs", "-m", malha_ply, "-o", "leve.mvs", "--export-type", "obj",
            "--decimate", f"{razao:.4f}", "--max-threads", "0"], trabalho, "mvs_textura_leve", tempos)
    return {"exato": os.path.join(trabalho, "exato.obj"), "leve": os.path.join(trabalho, "leve.obj"), "faces_brutas": nf}


def _contar_faces_ply(caminho: str) -> int:
    with open(caminho, "rb") as fp:
        for linha in fp:
            s = linha.decode("ascii", "replace").strip()
            if s.startswith("element face"):
                return int(s.split()[2])
            if s == "end_header":
                break
    return 0


# ------------------------------------------------------------------ a malha


class Malha:
    """v (n, 3), vt (m, 2), f (t, 3) índices de v, ft (t, 3) índices de vt (ou None), a textura (caminho) do .obj."""

    def __init__(self, v, f, vt=None, ft=None, textura=None):
        self.v, self.f, self.vt, self.ft, self.textura = v, f, vt, ft, textura


def ler_obj(caminho: str) -> Malha:
    v, vt, f, ft = [], [], [], []
    mtl = None
    pasta = os.path.dirname(caminho)
    with open(caminho, encoding="utf-8", errors="replace") as fp:
        for l in fp:
            if l.startswith("v "):
                v.append(tuple(map(float, l.split()[1:4])))
            elif l.startswith("vt "):
                vt.append(tuple(map(float, l.split()[1:3])))
            elif l.startswith("f "):
                p = l.split()[1:]
                if len(p) != 3:
                    p = p[:3]
                iv = [int(x.split("/")[0]) - 1 for x in p]
                f.append(iv)
                if "/" in p[0] and p[0].split("/")[1]:
                    ft.append([int(x.split("/")[1]) - 1 for x in p])
            elif l.startswith("mtllib "):
                mtl = os.path.join(pasta, l.split(None, 1)[1].strip())
    tex = None
    if mtl and os.path.exists(mtl):
        with open(mtl, encoding="utf-8", errors="replace") as fp:
            for l in fp:
                if l.strip().startswith("map_Kd"):
                    tex = os.path.join(pasta, l.strip().split(None, 1)[1].strip())
                    break
    return Malha(np.array(v, float), np.array(f, np.int64).reshape(-1, 3), np.array(vt, float).reshape(-1, 2) if vt else None,
                 np.array(ft, np.int64).reshape(-1, 3) if ft and len(ft) == len(f) else None, tex)


def gravar_obj(m: Malha, caminho: str, nome_textura: str | None) -> None:
    base = os.path.splitext(os.path.basename(caminho))[0]
    pasta = os.path.dirname(os.path.abspath(caminho))
    linhas = []
    if nome_textura:
        with open(os.path.join(pasta, base + ".mtl"), "w", encoding="utf-8", newline="\n") as fp:
            fp.write(f"newmtl pele\nKa 1 1 1\nKd 1 1 1\nmap_Kd {nome_textura}\n")
        linhas.append(f"mtllib {base}.mtl\nusemtl pele\n")
    linhas += [f"v {a:.5f} {b:.5f} {c:.5f}\n" for a, b, c in m.v]
    if m.vt is not None and m.ft is not None and nome_textura:
        linhas += [f"vt {a:.5f} {b:.5f}\n" for a, b in m.vt]
        linhas += [f"f {a + 1}/{x + 1} {b + 1}/{y + 1} {c + 1}/{z + 1}\n" for (a, b, c), (x, y, z) in zip(m.f, m.ft)]
    else:
        linhas += [f"f {a + 1} {b + 1} {c + 1}\n" for a, b, c in m.f]
    with open(caminho, "w", encoding="utf-8", newline="\n") as fp:
        fp.writelines(linhas)


def _pedacos_grandes(f: np.ndarray, n: int, fracao: float = 0.01) -> np.ndarray:
    """As faces dos pedaços ligados (pela união dos vértices de cada face) com pelo menos [fracao] das faces: a pessoa
    pode vir em mais de um pedaço (um braço afastado do corpo sai separado), e o que sobra pequeno é sujeira da sala."""
    pai = np.arange(n)

    def raiz(i):
        while pai[i] != i:
            pai[i] = pai[pai[i]]
            i = pai[i]
        return i

    for a, b, c in f:
        ra, rb, rc = raiz(a), raiz(b), raiz(c)
        pai[rb] = ra
        pai[rc] = ra
    r = np.array([raiz(i) for i in range(n)])
    rf = r[f[:, 0]]
    vals, cont = np.unique(rf, return_counts=True)
    return np.isin(rf, vals[cont >= max(1, fracao * len(f))])


def _filtrar(m: Malha, manter: np.ndarray) -> Malha:
    f = m.f[manter]
    usados = np.unique(f)
    novo = -np.ones(len(m.v), np.int64)
    novo[usados] = np.arange(len(usados))
    ft, vt = m.ft, m.vt
    if ft is not None:
        ft = ft[manter]
    return Malha(m.v[usados], novo[f], vt, ft, m.textura)


def semelhanca(a: np.ndarray, b: np.ndarray) -> tuple[float, np.ndarray, np.ndarray]:
    """A semelhança (s, R, t) que leva os pontos a aos pontos b por mínimos quadrados: b ≈ s R a + t (Umeyama, 1991)."""
    ma, mb = a.mean(0), b.mean(0)
    A, B = a - ma, b - mb
    U, D, Vt = np.linalg.svd(B.T @ A / len(a))
    S = np.eye(3)
    if np.linalg.det(U) * np.linalg.det(Vt) < 0:
        S[2, 2] = -1
    R = U @ S @ Vt
    s = float(np.trace(np.diag(D) @ S) / (A ** 2).sum(1).mean())
    return s, R, mb - s * R @ ma


def alinhar_pelo_arcore(colmap_imgs: dict, refs: dict) -> dict | None:
    """O COLMAP (sem escala) nos metros do ARCore pelos centros das câmeras; os 20% piores ficam fora do 2º ajuste."""
    nomes = [n for n in colmap_imgs if n in refs]
    if len(nomes) < 6:
        return None
    a = np.array([-(colmap_imgs[n][0].T @ colmap_imgs[n][1]) for n in nomes])  # o centro: -Rᵀt
    b = np.array([refs[n][0] for n in nomes])
    s, R, t = semelhanca(a, b)
    err = np.linalg.norm((s * (R @ a.T)).T + t - b, axis=1)
    bons = err <= np.quantile(err, 0.8)
    if bons.sum() >= 6:
        s, R, t = semelhanca(a[bons], b[bons])
    err = np.linalg.norm((s * (R @ a.T)).T + t - b, axis=1)
    return {"s": s, "R": R, "t": t, "erro_medio_cm": float(err.mean() * 100), "erro_max_cm": float(err.max() * 100), "fotos": len(nomes)}


def _cima_das_cameras(colmap_imgs: dict, voltas: dict | None = None) -> np.ndarray:
    """O "cima" do mundo do COLMAP sem o ARCore. As câmeras ficam num anel (ou em 3, um em cada altura) em volta da
    pessoa: o eixo do anel é a direção de menor espalhamento dos centros. O sentido é o do cima de cada imagem (o -Y da
    câmera), que aponta para cima com o celular ou a webcam de pé."""
    Rs = [R for R, _ in colmap_imgs.values()]
    c = np.array([-(R.T @ t) for R, t in colmap_imgs.values()])
    cima_img = np.array([-R[1] for R in Rs]).mean(0)
    if len(c) < 4:
        return cima_img / (np.linalg.norm(cima_img) + 1e-12)
    d = c - c.mean(0)
    w, V = np.linalg.eigh(d.T @ d / len(d))
    eixo = V[:, 0]
    # o sentido: o cima das próprias fotos (o -Y de cada câmera; o celular e a webcam ficam de pé). (05/11/2026) A regra
    # de antes ("as câmeras mais altas olham mais para baixo", a correlação entre a altura e o olhar ao longo do eixo) não
    # decidia nada: virar o eixo vira as duas contas juntas e a correlação fica igual, então o sentido saía do sinal que o
    # autovetor tivesse (no teste sem o ARCore, a malha saiu de ponta-cabeça quando o COLMAP mudou: 5,9 cm contra 0,6)
    if np.dot(eixo, cima_img) < 0:
        eixo = -eixo
    # com a volta de cada foto (o jeito 1): cada volta é um círculo num plano; a normal de cada plano não muda quando
    # faltam fotos de um lado (a do conjunto todo inclina uns 2° sem as fotos da frente), e a média delas é o cima
    if voltas:
        ns = []
        for k in set(voltas.get(n) for n in colmap_imgs) - {None}:
            p = np.array([-(R.T @ t) for n, (R, t) in colmap_imgs.items() if voltas.get(n) == k])
            if len(p) < 6:
                continue
            _, _, Vt = np.linalg.svd(p - p.mean(0))
            nk = Vt[2]
            ns.append((nk if np.dot(nk, eixo) > 0 else -nk) * len(p))
        if ns:
            u = np.sum(ns, axis=0)
            return u / np.linalg.norm(u)
    return eixo


def _giro_entre(a: np.ndarray, b: np.ndarray) -> np.ndarray:
    """O giro que leva a direção a para a direção b."""
    a = a / np.linalg.norm(a)
    b = b / np.linalg.norm(b)
    v = np.cross(a, b)
    c = float(np.dot(a, b))
    if c < -0.999999:
        eixo = np.cross(a, [1.0, 0, 0]) if abs(a[0]) < 0.9 else np.cross(a, [0, 1.0, 0])
        eixo /= np.linalg.norm(eixo)
        return 2 * np.outer(eixo, eixo) - np.eye(3)
    vx = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]])
    return np.eye(3) + vx + vx @ vx / (1 + c)


def conferir_profundidade(v_mundo: np.ndarray, refs: dict, prof: dict, lente: tuple, largura: int, altura: int) -> dict | None:
    """A malha (já em metros, no mundo do ARCore) contra a profundidade do ARCore de cada foto: a diferença mediana e a
    razão mediana (a escala que a profundidade pede). Só os pontos que a foto vê de perto (o mais perto de cada pixel)."""
    fx, fy, cx, cy = lente
    difs, razoes = [], []
    amostra = v_mundo[:: max(1, len(v_mundo) // 20000)]
    for nome, arq in prof.items():
        if nome not in refs:
            continue
        c, R = refs[nome]
        D = ler_d16(arq) / 1000.0
        ph, pw = D.shape
        q = (amostra - c) @ R
        z = -q[:, 2]
        ok = z > 0.1
        u = (cx + fx * q[ok, 0] / z[ok]) * pw / largura
        w = (cy - fy * q[ok, 1] / z[ok]) * ph / altura
        z = z[ok]
        ui, wi = u.astype(int), w.astype(int)
        dentro = (ui >= 0) & (ui < pw) & (wi >= 0) & (wi < ph)
        ui, wi, z = ui[dentro], wi[dentro], z[dentro]
        if len(z) == 0:
            continue
        # o ponto mais perto de cada pixel (o que a câmera vê)
        chave = wi * pw + ui
        ordem = np.lexsort((z, chave))
        prim = np.ones(len(ordem), bool)
        prim[1:] = chave[ordem][1:] != chave[ordem][:-1]
        sel = ordem[prim]
        med = D[wi[sel], ui[sel]]
        ok2 = med > 0.05
        difs.append(med[ok2] - z[sel][ok2])
        razoes.append(med[ok2] / z[sel][ok2])
    if not difs:
        return None
    d = np.concatenate(difs)
    r = np.concatenate(razoes)
    if len(d) < 50:
        return None
    return {"diferenca_mediana_cm": float(np.median(np.abs(d)) * 100), "razao_mediana": float(np.median(r)), "pontos": int(len(d))}


CENTROS = ("auto", "app", "malha")


def centro_pela_malha(v: np.ndarray, cameras: np.ndarray, chao: float | None = None) -> np.ndarray:
    """O centro da pessoa sem o app (DT-392): quem fotografa anda em volta dela, então o meio do anel das câmeras (x, z)
    fica perto dela; dali, a coluna de 10 cm com mais pontos da malha num raio de 1 m (o corpo, não a sala), e o centro é
    a média dos pontos a menos de 30 cm dessa coluna."""
    c = cameras[:, [0, 2]].mean(0)
    p = v if chao is None else v[v[:, 1] > chao + 0.05]
    d = np.hypot(p[:, 0] - c[0], p[:, 2] - c[1])
    p = p[d < 1.0]
    if len(p) < 50:
        return np.array([c[0], 0.0, c[1]])
    ix = np.floor((p[:, [0, 2]] - c + 1.0) / 0.1).astype(int)
    k = ix[:, 0] * 100 + ix[:, 1]
    vals, cont = np.unique(k, return_counts=True)
    melhor = vals[np.argmax(cont)]
    col = np.array([melhor // 100, melhor % 100]) * 0.1 - 1.0 + 0.05 + c
    perto = np.hypot(p[:, 0] - col[0], p[:, 2] - col[1]) < 0.3
    xz = p[perto][:, [0, 2]].mean(0) if perto.any() else col
    return np.array([xz[0], 0.0, xz[1]])


def escolher_centro(v: np.ndarray, info: dict, modo: str = "auto") -> tuple[np.ndarray, str]:
    """O centro da pessoa pelo modo: "app" (o que o app marcou), "malha" (o meio do anel das câmeras e a coluna mais
    cheia da malha) ou "auto" (o do app; se ele ficar a mais de 30 cm do da malha, o da malha, com um aviso)."""
    app = info.get("centro")
    cams = np.array([c for c, _ in info.get("refs", {}).values()]) if info.get("refs") else None
    if modo == "app" or cams is None or len(cams) < 6:
        return (app if app is not None else v.mean(0)), "app"
    malha = centro_pela_malha(v, cams, info.get("chao_y"))
    if modo == "malha" or app is None:
        return malha, "malha"
    if np.hypot(app[0] - malha[0], app[2] - malha[2]) > 0.3:
        info["avisos"].append(f"o centro que o app marcou fica a {np.hypot(app[0] - malha[0], app[2] - malha[2]) * 100:.0f} cm do meio "
                              "da pessoa na malha: valeu o da malha")
        return malha, "malha"
    return app, "app"


def _frente_pelas_fatias(v: np.ndarray, colmap_imgs: dict, G: np.ndarray, angulos: dict) -> np.ndarray | None:
    """A frente sem o ARCore (o jeito 1 pela bússola): o app grava o ângulo de cada foto em volta, contado da 1ª (a de
    frente). O giro que leva o ângulo de cada câmera em volta da malha ao dela, na média circular de todas, dá a frente:
    não depende de a foto de frente ter entrado no COLMAP (com uma foto só, faltando ela, a malha girava 15°)."""
    nomes = [n for n in colmap_imgs if n in angulos]
    if len(nomes) < 6:
        return None
    cs = np.array([G @ (-(colmap_imgs[n][0].T @ colmap_imgs[n][1])) for n in nomes])
    # o centro do círculo das câmeras no chão (mínimos quadrados de Kasa: x² + z² = a·x + b·z + c): não se mexe quando
    # faltam fotos de um lado, ao contrário da média ou da caixa da malha
    A = np.column_stack([cs[:, 0], cs[:, 2], np.ones(len(cs))])
    a, b, _ = np.linalg.lstsq(A, cs[:, 0] ** 2 + cs[:, 2] ** 2, rcond=None)[0]
    mx = np.array([a / 2, 0.0, b / 2])
    difs = []
    for n, c0 in zip(nomes, cs):
        c = c0 - mx
        difs.append(math.atan2(c[0], c[2]) - math.radians(angulos[n]))
    ang = math.atan2(np.mean(np.sin(difs)), np.mean(np.cos(difs)))
    return np.array([math.sin(ang), 0.0, math.cos(ang)])


def colocar_de_pe(m: Malha, info: dict, colmap_imgs: dict, centro_modo: str = "auto") -> tuple[Malha, dict]:
    """O ajuste fino: a malha do COLMAP em metros, de pé, os pés em Y = 0, o meio em X = Z = 0 e a frente em +Z."""
    rel: dict = {}
    v = m.v
    al = alinhar_pelo_arcore(colmap_imgs, info.get("refs", {})) if info.get("refs") else None
    if al:
        v = (al["s"] * (al["R"] @ v.T)).T + al["t"]
        rel["arcore"] = {k: al[k] for k in ("erro_medio_cm", "erro_max_cm", "fotos")}
        rel["arcore"]["escala"] = al["s"]
        _log(f"poses do ARCore: {al['fotos']} câmeras, erro médio {al['erro_medio_cm']:.1f} cm (máx. {al['erro_max_cm']:.1f} cm)")
        if info.get("prof"):
            pr = conferir_profundidade(v, info["refs"], info["prof"], info["lente"], info["largura"], info["altura"])
            if pr:
                rel["profundidade"] = pr
                _log(f"profundidade do ARCore: diferença mediana {pr['diferenca_mediana_cm']:.1f} cm, razão {pr['razao_mediana']:.3f}")
                if abs(pr["razao_mediana"] - 1) > 0.05:
                    info["avisos"].append(f"a profundidade do ARCore pede a escala {pr['razao_mediana']:.3f} (as poses dão 1): confira a medida")
        centro, rel["centro"] = escolher_centro(v, info, centro_modo)
        # a pessoa: o que fica num cilindro de 0,9 m em volta do centro (o do app ou o da malha), acima do chão
        perto = np.hypot(v[:, 0] - centro[0], v[:, 2] - centro[2]) < 0.9
        chao = info.get("chao_y")
        if chao is not None:
            perto &= v[:, 1] > chao + 0.01
        manter = perto[m.f].all(1)
        m = _filtrar(Malha(v, m.f, m.vt, m.ft, m.textura), manter)
        frente = info.get("frente")
    else:
        # sem o ARCore (o tripé): o cima é o das câmeras, a escala é a altura da pessoa
        cima = _cima_das_cameras(colmap_imgs, info.get("voltas"))
        G = _giro_entre(cima, np.array([0.0, 1.0, 0.0]))
        v = (G @ v.T).T
        m = Malha(v, m.f, m.vt, m.ft, m.textura)
        frente = _frente_pelas_fatias(v, colmap_imgs, G, info.get("angulos", {}))
        if frente is None:
            # o tripé: a 1ª vista é a de frente (a webcam diz qual é: a do meio na meia volta do busto)
            nome0 = info.get("frente_foto") if info.get("frente_foto") in colmap_imgs else sorted(colmap_imgs)[0]
            R0, t0 = colmap_imgs[nome0]
            c0 = G @ (-(R0.T @ t0))
            frente = c0 - v.mean(0)
            frente[1] = 0
            frente = frente / (np.linalg.norm(frente) + 1e-12)
        else:
            rel["frente"] = "a média dos ângulos das fotos"
        rel["cima"] = "o eixo do anel das câmeras (sem o ARCore)"
    if len(m.f) == 0:
        raise FotogrametriaErro("a malha ficou vazia depois de separar a pessoa (o centro marcado no app está longe dela?)")
    m = _filtrar(m, _pedacos_grandes(m.f, len(m.v)))
    v = m.v
    if not al and info.get("alvo") == "busto":
        # (05/11/2026) o rosto e busto: a escala pela distância entre as pupilas (a altura não vale para um busto)
        olh = distancia_dos_olhos(colmap_imgs, info.get("olhos") or {}, info.get("lente_colmap") or info["lente"])
        if olh and olh["d"] > 1e-9:
            k = info["pupilas_m"] / olh["d"]
            rel["escala_pelos_olhos"] = {"k": float(k), "pupilas_cm": round(info["pupilas_m"] * 100, 2), "vistas": olh["vistas"],
                                         "erro_px": olh["erro_px"]}
        else:
            h = v[:, 1].max() - v[:, 1].min()
            k = 0.6 / max(h, 1e-9)
            rel["escala_aproximada"] = float(k)
            info["avisos"].append("os olhos não foram achados em fotos de frente suficientes: a escala do busto é aproximada "
                                  "(0,6 m de altura); ajuste no encaixe da cabeça")
        v = v * k
    elif not al:
        h = v[:, 1].max() - v[:, 1].min()
        k = info["altura_pessoa"] / max(h, 1e-9)
        v = v * k
        rel["escala_pela_altura"] = float(k)
    # os pés em Y = 0, o meio em X = Z = 0 e a frente em +Z
    if frente is not None and np.linalg.norm(frente) > 0.5:
        ang = math.atan2(frente[0], frente[2])
        c, s = math.cos(-ang), math.sin(-ang)
        Ry = np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])
        v = (Ry @ v.T).T
    v = v - np.array([(v[:, 0].max() + v[:, 0].min()) / 2, v[:, 1].min(), (v[:, 2].max() + v[:, 2].min()) / 2])
    m.v = v
    rel["altura_m"] = float(v[:, 1].max())
    rel["largura_m"] = float(v[:, 0].max() - v[:, 0].min())
    rel["profundidade_m"] = float(v[:, 2].max() - v[:, 2].min())
    return m, rel


def gerar_exato(sessao: str, saida: str, trabalho: str | None = None, nivel: int = 1, faces_leve: int = 60000, centro: str = "auto",
                recorte: bool = True, rosto_riscado: bool = False, espelhar: str | None = None) -> dict:
    """A sessão do celular → saida/modelo_exato.obj (+ .mtl e .png), saida/modelo_leve.obj e saida/relatorio_exato.json."""
    t0 = time.time()
    if centro not in CENTROS:
        raise FotogrametriaErro(f"o centro vai como {', '.join(CENTROS)} (veio {centro})")
    fer = ferramentas()
    fal = falta(fer)
    if fal:
        raise FotogrametriaErro("falta " + " e ".join(fal))
    os.makedirs(saida, exist_ok=True)
    trabalho = trabalho or os.path.join(saida, "trabalho")
    shutil.rmtree(trabalho, ignore_errors=True)
    os.makedirs(trabalho)
    tempos: dict = {}
    t = time.time()
    info = preparar(sessao, trabalho, recorte=recorte)
    tempos["preparar"] = round(time.time() - t, 1)
    _log(f"{info['n']} fotos ({info['jeito']}), {info['largura']}x{info['altura']}, {len(info['refs'])} com a pose do ARCore, "
         f"{len(info['prof'])} com a profundidade")
    if info["n"] < 8:
        raise FotogrametriaErro(f"só {info['n']} fotos: a fotogrametria pede 8 ou mais (o jeito 1 tira ~100)")
    imgs = colmap(trabalho, fer, info, tempos)
    if espelhar:
        from . import rosto as RO
        if espelhar not in RO.LADOS:
            raise FotogrametriaErro(f"o lado riscado vai como {' ou '.join(RO.LADOS)} (veio {espelhar})")
    sai = openmvs(trabalho, fer, tempos, nivel=nivel, faces_leve=faces_leve, rosto_riscado=rosto_riscado, info=info)
    rel: dict = {"sessao": os.path.abspath(sessao), "jeito": info["jeito"], "fotos": info["n"], "fotos_com_pose": info.get("registradas", 0),
                 "faces_brutas": sai["faces_brutas"], "cpu": os.cpu_count(), "colmap": "4.2.1 sem CUDA", "openmvs": "2.4.0 (CPU)",
                 "recorte": info.get("recorte"), "rosto_riscos": info.get("rosto_riscos"), "alvo": info.get("alvo", "corpo")}
    for chave, arq, nome in (("exato", sai["exato"], "modelo_exato"), ("leve", sai["leve"], "modelo_leve")):
        m = ler_obj(arq)
        m, medidas = colocar_de_pe(m, info, imgs, centro)
        if espelhar:
            from . import rosto as RO
            m.v, medidas["espelho_cabeca"] = RO.simetrizar_cabeca(m.v, espelhar)
        tex = None
        if m.textura and os.path.exists(m.textura):
            tex = nome + os.path.splitext(m.textura)[1].lower()
            shutil.copyfile(m.textura, os.path.join(saida, tex))
        gravar_obj(m, os.path.join(saida, nome + ".obj"), tex)
        medidas.update(vertices=int(len(m.v)), triangulos=int(len(m.f)), textura=tex)
        rel[chave] = medidas
        _log(f"{nome}: {len(m.f)} triângulos, {medidas['altura_m']:.3f} m de altura")
    tempos["total"] = round(time.time() - t0, 1)
    rel["tempos_s"] = tempos
    rel["avisos"] = info["avisos"]
    with open(os.path.join(saida, "relatorio_exato.json"), "w", encoding="utf-8") as fp:
        json.dump(rel, fp, indent=1, ensure_ascii=False)
    return rel


if __name__ == "__main__":  # pragma: no cover
    print(json.dumps(gerar_exato(sys.argv[1], sys.argv[2]), indent=1, ensure_ascii=False))
