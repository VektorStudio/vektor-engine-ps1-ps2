"""A ponte com o FreeMoCap (AGPL-3.0, usado como programa de fora: só trocando arquivos e pedidos HTTP; aval do usuário
de 2026-10-17, DT-141). Conferido com a versão instalada no PC do usuário, a 2.0.0 alfa 25:

- o servidor dele (o `freemocap_server.exe` que a janela abre) atende num endereço local com a porta escolhida na hora
  (a 8005 da documentação não vale para a versão da janela): a ponte acha a porta pelo processo;
- a API: `POST /freemocap/mocap/recording/import` (os vídeos viram uma gravação em `freemocap_data/recordings/<nome>`),
  `POST .../synchronize` (alinha os vídeos de várias câmeras pelo som ou por um flash de luz), `POST .../process` (o
  RTMPose; o Blender DESLIGADO, senão ele abre o Blender sozinho) e `GET /freemocap/playback/<nome>/status`;
- a saída: `output_data/rtmpose_body_3d_xyz.npy` (quadros × 27 pontos × 3, em milímetros, o Z para cima; os nomes na
  ordem do `rtmpose_body_3d_xyz.csv`), as mãos (21 pontos cada) e o rosto (68).

Com UMA câmera só, o FreeMoCap não tem profundidade: o eixo da profundidade sai zerado e a escala é a da imagem. A ponte
avisa (é o mesmo que o MediaPipe do celular já dá). O ganho dele é com 2 ou mais câmeras calibradas (o tabuleiro ChArUco).

Uso: python -m captura_pc freemocap enviar <sessão> [--video outro.mp4 ...] [--sincronizar som|brilho] [--nome x]
     python -m captura_pc freemocap trazer <gravação do FreeMoCap> <sessão> [--clipe andar] [--laco]
"""
from __future__ import annotations

import csv
import json
import os
import re
import subprocess
import time
import urllib.error
import urllib.request

import numpy as np

from . import esqueleto as E


class FreeMoCapErro(Exception):
    pass


# ------------------------------------------------------------------ o servidor dele

def achar_porta() -> int | None:
    """A porta em que o freemocap_server.exe escuta (pelo netstat e o tasklist do Windows)."""
    try:
        t = subprocess.run(["tasklist", "/FI", "IMAGENAME eq freemocap_server.exe", "/FO", "CSV", "/NH"], capture_output=True, text=True, timeout=20)
        pids = {int(m) for m in re.findall(r'"freemocap_server\.exe","(\d+)"', t.stdout)}
        if not pids:
            return None
        n = subprocess.run(["netstat", "-ano", "-p", "TCP"], capture_output=True, text=True, timeout=20)
    except (OSError, subprocess.SubprocessError):
        return None
    for linha in n.stdout.splitlines():
        p = linha.split()
        if len(p) >= 5 and p[3].upper() in ("LISTENING", "ESCUTANDO") and p[1].startswith("127.0.0.1:") and p[4].isdigit() and int(p[4]) in pids:
            return int(p[1].rsplit(":", 1)[1])
    return None


class Cliente:
    def __init__(self, base: str | None = None, tempo: float = 120):
        if base is None:
            porta = achar_porta()
            if porta is None:
                raise FreeMoCapErro("o FreeMoCap não está aberto (abra a janela dele: ela liga o servidor)")
            base = f"http://127.0.0.1:{porta}"
        self.base = base.rstrip("/")
        self.tempo = tempo

    def _pedido(self, metodo: str, caminho: str, corpo: dict | None = None):
        dados = json.dumps(corpo).encode("utf-8") if corpo is not None else None
        r = urllib.request.Request(self.base + caminho, data=dados, method=metodo, headers={"Content-Type": "application/json"} if dados else {})
        try:
            with urllib.request.urlopen(r, timeout=self.tempo) as f:
                return json.loads(f.read().decode("utf-8") or "null")
        except urllib.error.HTTPError as e:
            raise FreeMoCapErro(f"{caminho}: {e.code} {e.read().decode('utf-8', 'replace')[:300]}") from e
        except (urllib.error.URLError, OSError) as e:
            raise FreeMoCapErro(f"{caminho}: o servidor não respondeu ({e})") from e

    def vivo(self) -> bool:
        return bool((self._pedido("GET", "/health") or {}).get("alive"))

    def importar(self, videos: list[str], nome: str, sync_job: str | None = None) -> dict:
        corpo = {"videoPaths": [os.path.abspath(v) for v in videos], "recordingName": nome}
        if sync_job:
            corpo["syncJobId"] = sync_job
        return self._pedido("POST", "/freemocap/mocap/recording/import", corpo)

    def sincronizar(self, videos: list[str], metodo: str = "brilho", espera: float = 1800) -> str:
        """Alinha os vídeos de várias câmeras (o som: uma palma no começo; o brilho: um flash de luz). Devolve o job."""
        m = "audio cross-correlation" if metodo == "som" else "brightness change detection"
        r = self._pedido("POST", "/freemocap/mocap/recording/synchronize", {"videoPaths": [os.path.abspath(v) for v in videos], "method": m})
        job = r.get("job_id") or r.get("jobId") or r.get("id")
        if not job:
            raise FreeMoCapErro(f"a sincronização não devolveu o job: {r}")
        fim = time.time() + espera
        while time.time() < fim:
            s = self._pedido("GET", f"/freemocap/mocap/recording/synchronize/{job}") or {}
            estado = str(s.get("status", "")).lower()
            if estado in ("done", "completed", "complete", "success", "succeeded"):
                return job
            if estado in ("failed", "error"):
                raise FreeMoCapErro(f"a sincronização falhou: {s.get('error') or s}")
            time.sleep(3)
        raise FreeMoCapErro("a sincronização passou do tempo")

    def processar(self, pasta_gravacao: str, fps: float, calibracao: str | None = None) -> str:
        cfg = {"videoFps": fps, "exportToBlender": False, "autoOpenBlendFile": False}
        if calibracao:
            cfg["calibrationTomlPath"] = os.path.abspath(calibracao)
        r = self._pedido("POST", "/freemocap/mocap/recording/process", {"mocapRecordingDirectory": os.path.abspath(pasta_gravacao), "mocapTaskConfig": cfg})
        if not r or not r.get("success", True):
            raise FreeMoCapErro(f"o processamento não começou: {r}")
        return str(r.get("pipeline_id", ""))

    def esperar_saida(self, pasta_gravacao: str, espera: float = 3600) -> None:
        alvo = os.path.join(pasta_gravacao, "output_data", "rtmpose_body_3d_xyz.npy")
        fim = time.time() + espera
        antes = -1
        while time.time() < fim:
            if os.path.isfile(alvo):
                agora = os.path.getsize(alvo)
                if agora == antes and agora > 0:
                    return
                antes = agora
            time.sleep(5)
        raise FreeMoCapErro("o FreeMoCap não gravou o esqueleto a tempo (veja a janela dele)")


# ------------------------------------------------------------------ a leitura da saída

def ler_corpo(pasta_gravacao: str) -> tuple[list[str], np.ndarray]:
    """Os nomes e os pontos do corpo (quadros, n, 3) em metros, no espaço do FreeMoCap (o Z para cima)."""
    od = os.path.join(pasta_gravacao, "output_data")
    npy = os.path.join(od, "rtmpose_body_3d_xyz.npy")
    if not os.path.isfile(npy):
        raise FreeMoCapErro("a gravação não tem o output_data/rtmpose_body_3d_xyz.npy (ela foi processada?)")
    a = np.load(npy).astype(np.float64)
    nomes: list[str] = []
    with open(os.path.join(od, "rtmpose_body_3d_xyz.csv"), encoding="utf-8") as f:
        r = csv.reader(f)
        next(r)
        for linha in r:
            if linha[0] != "0":
                break
            nomes.append(linha[1])
    if a.ndim != 3 or a.shape[1] != len(nomes) or a.shape[2] != 3:
        raise FreeMoCapErro(f"o formato do esqueleto mudou ({a.shape}, {len(nomes)} nomes): a ponte é da versão 2.0 alfa")
    return nomes, a / 1000.0


def ler_maos(pasta_gravacao: str) -> dict[str, np.ndarray]:
    od = os.path.join(pasta_gravacao, "output_data")
    out = {}
    for lado in ("left", "right"):
        f = os.path.join(od, f"rtmpose_{lado}_hand_3d_xyz.npy")
        if os.path.isfile(f):
            out[lado] = np.load(f).astype(np.float64) / 1000.0
    return out


def conferir(pontos: np.ndarray) -> list[str]:
    """Os avisos sobre os dados que vieram: os pontos perdidos (NaN) e a falta de profundidade (uma câmera só)."""
    avisos = []
    nan = float(np.isnan(pontos).any(axis=2).mean())
    if nan > 0:
        avisos.append(f"{nan * 100:.1f}% dos pontos sem posição (o FreeMoCap não achou o corpo nesses quadros; eles são preenchidos pelos vizinhos)")
    extensao = np.nanmax(pontos, axis=(0, 1)) - np.nanmin(pontos, axis=(0, 1))
    if extensao.min() < 0.02:
        avisos.append("os dados não têm profundidade (um eixo zerado): é uma câmera só. O FreeMoCap só acrescenta com 2 ou mais câmeras "
                      "calibradas; com uma, o esqueleto do celular (MediaPipe) é o mesmo")
    return avisos


def _preencher(p: np.ndarray) -> np.ndarray:
    """Os pontos sem posição (NaN) pelo quadro vizinho mais perto (o tempo de cada ponto à parte)."""
    out = p.copy()
    n = len(out)
    for k in range(out.shape[1]):
        ok = ~np.isnan(out[:, k]).any(axis=1)
        if ok.all() or not ok.any():
            continue
        idx = np.flatnonzero(ok)
        for c in range(3):
            out[:, k, c] = np.interp(np.arange(n), idx, out[idx, k, c])
    return out


def para_32(nomes: list[str], corpo: np.ndarray, maos: dict[str, np.ndarray] | None = None) -> np.ndarray:
    """Os pontos do RTMPose → a árvore de 32 do celular (quadros, 32, 3), em metros, com o Y para cima, a origem no
    quadril e a pessoa virada para +Z no 1º quadro (como o .SKEL32 do app)."""
    corpo = _preencher(corpo)
    P = {n: corpo[:, i] for i, n in enumerate(nomes)}

    def meio(a, b):
        return (P[a] + P[b]) / 2
    q = len(corpo)
    R = np.zeros((q, 32, 3))
    for lado, (cl, om, co, pu, ma, de, po), (qd, jo, to, pe) in (
            ("left", (4, 5, 6, 7, 8, 9, 10), (18, 19, 20, 21)), ("right", (11, 12, 13, 14, 15, 16, 17), (22, 23, 24, 25))):
        R[:, om] = P[f"{lado}_shoulder"]
        R[:, co] = P[f"{lado}_elbow"]
        R[:, pu] = P[f"{lado}_wrist"]
        mao = (maos or {}).get(lado)
        if mao is not None and mao.shape[0] == q and mao.shape[1] >= 21:
            mao = _preencher(mao)
            R[:, de] = mao[:, 5]   # a base do indicador (forefinger1)
            R[:, po] = mao[:, 4]   # a ponta do polegar (thumb4)
        else:
            antebraco = P[f"{lado}_wrist"] - P[f"{lado}_elbow"]
            R[:, de] = P[f"{lado}_wrist"] + 0.35 * antebraco
            R[:, po] = P[f"{lado}_wrist"] + 0.2 * antebraco
        R[:, ma] = (R[:, pu] + R[:, de]) / 2
        R[:, qd] = P[f"{lado}_hip"]
        R[:, jo] = P[f"{lado}_knee"]
        R[:, to] = P[f"{lado}_ankle"]
        R[:, pe] = P[f"{lado}_big_toe"]
    R[:, 0] = meio("left_hip", "right_hip")
    R[:, 3] = meio("left_shoulder", "right_shoulder")
    R[:, 1] = R[:, 0] + (R[:, 3] - R[:, 0]) / 3
    R[:, 2] = R[:, 0] + (R[:, 3] - R[:, 0]) * 2 / 3
    R[:, 4] = (R[:, 3] + R[:, 5]) / 2
    R[:, 11] = (R[:, 3] + R[:, 12]) / 2
    R[:, 26] = meio("left_ear", "right_ear")
    R[:, 27] = P["nose"]
    R[:, 28] = P["left_eye"]
    R[:, 29] = P["left_ear"]
    R[:, 30] = P["right_eye"]
    R[:, 31] = P["right_ear"]
    # o FreeMoCap: o Z para cima → o nosso Y para cima (giro de -90° em volta do X, sem espelhar)
    R = np.stack([R[..., 0], R[..., 2], -R[..., 1]], axis=-1)
    R -= R[:, :1]  # a origem no quadril, como o celular grava
    # a pessoa virada para +Z no 1º quadro (o mesmo giro em todos: a volta que ela der continua)
    ang = E.guinada(R[0])
    c, s = np.cos(-ang), np.sin(-ang)
    giro = np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])
    return R @ giro.T


def trazer(pasta_gravacao: str, sessao: str, clipe: str = "andar", laco: bool = True, fps: float = 30.0) -> dict:
    """Grava o esqueleto do FreeMoCap na sessão (freemocap_<clipe>.skel32) e o clipe em clipes_extra.json, que o
    pipeline lê junto dos clipes do celular."""
    nomes, corpo = ler_corpo(pasta_gravacao)
    avisos = conferir(corpo)
    p32 = para_32(nomes, corpo, ler_maos(pasta_gravacao))
    q = len(p32)
    tempos = np.arange(q) / fps
    pontos = np.concatenate([p32, np.full((q, 32, 1), 0.9)], axis=2)
    nome_arq = f"freemocap_{re.sub(r'[^a-z0-9_]', '_', clipe.lower())}.skel32"
    with open(os.path.join(sessao, nome_arq), "wb") as f:
        f.write(E.gravar_skel32(int(round(fps)), tempos, pontos))
    extra_f = os.path.join(sessao, "clipes_extra.json")
    extra = json.load(open(extra_f, encoding="utf-8")) if os.path.isfile(extra_f) else []
    extra = [c for c in extra if c.get("nome") != clipe]
    extra.append({"nome": clipe, "arquivo": nome_arq, "laco": laco, "velocidade": 1.0, "origem": os.path.basename(os.path.normpath(pasta_gravacao))})
    json.dump(extra, open(extra_f, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    return {"quadros": q, "segundos": round(q / fps, 2), "arquivo": nome_arq, "avisos": avisos}


def enviar(sessao: str, videos_extra: list[str] | None = None, sincronizar: str | None = None, nome: str | None = None,
           cliente: Cliente | None = None, fps: float = 30.0, esperar: bool = True) -> dict:
    """Manda os vídeos da sessão do celular (e de outras câmeras) para o FreeMoCap: sincroniza (com 2 ou mais), importa,
    processa (sem o Blender) e espera a saída. Devolve a pasta da gravação dele."""
    cliente = cliente or Cliente()
    videos = sorted(os.path.join(sessao, "videos", f) for f in os.listdir(os.path.join(sessao, "videos")) if f.endswith(".mp4")) \
        if os.path.isdir(os.path.join(sessao, "videos")) else []
    videos += list(videos_extra or [])
    if not videos:
        raise FreeMoCapErro("a sessão não tem vídeos (.mp4)")
    nome = nome or "ps2_" + os.path.basename(os.path.normpath(sessao))
    job = cliente.sincronizar(videos, sincronizar) if sincronizar and len(videos) > 1 else None
    r = cliente.importar(videos, nome, job)
    pasta = r.get("recording_path")
    if not r.get("success") or not pasta:
        raise FreeMoCapErro(f"o FreeMoCap não importou: {r}")
    calib = None
    for raiz, _, arqs in os.walk(pasta):
        calib = next((os.path.join(raiz, a) for a in arqs if a.endswith("_calibration.toml") or a == "calibration.toml"), calib)
    pid = cliente.processar(pasta, fps, calib)
    if esperar:
        cliente.esperar_saida(pasta)
    return {"gravacao": pasta, "pipeline": pid, "videos": len(videos), "calibracao": calib}
