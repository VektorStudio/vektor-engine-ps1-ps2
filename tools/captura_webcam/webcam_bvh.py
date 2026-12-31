"""A captura de movimento pela webcam (item 14 do pedido 2, 04/11/2026): a câmera do PC (ou um vídeo), o MediaPipe Pose
(PoseLandmarker, os 33 pontos do corpo em metros) e um .bvh com o esqueleto de sempre (Hips, Spine, Head, LeftArm,
LeftForeArm, LeftHand, LeftUpLeg, LeftLeg, LeftFoot e os da direita), que o Studio passa para o personagem de 11 peças do
PS1 (CapturaPs1) e para o esqueleto do PS2 (o retarget da aba de modelagem).

    tools/captura_webcam/.venv/Scripts/python.exe tools/captura_webcam/webcam_bvh.py --entrada 0 --segundos 5 --saida andar.bvh
    tools/captura_webcam/.venv/Scripts/python.exe tools/captura_webcam/webcam_bvh.py --entrada video.mp4 --saida andar.bvh
    tools/captura_webcam/.venv/Scripts/python.exe tools/captura_webcam/webcam_bvh.py --teste x.bvh

--entrada: o número da webcam (0 = a primeira) ou um arquivo de vídeo. --teste grava o .bvh de uma pose sintética (o
braço esquerdo subindo até a horizontal), sem câmera nem MediaPipe, para provar o gravador.

O .bvh: Y para cima, o personagem olhando para +Z, a esquerda dele em +X, em centímetros, 30 quadros por segundo. Cada
osso tem a rotação que leva a direção de descanso (a do esqueleto em pé com os braços para baixo) até a direção medida,
encadeada do quadril para as pontas. Uma câmera só vê o corpo de um lado: a profundidade dos pontos é a estimativa do
MediaPipe, e os pulsos e os tornozelos tremem; o filtro suaviza (--suavizar, 0 a 0,95).
O modelo: tools/ps2_captura_android/app/src/main/assets/pose_landmarker_full.task (o mesmo do app de captura, Apache 2.0).

Ao vivo (05/11/2026, igual ao app do celular; webcam_comum.py): a webcam até 1920x1080 (o MediaPipe reduz a imagem para
256 px; mais que isso só tira quadros por segundo), o temporizador (--temporizador 3, 5, 10 ou 12; 0 = sem) com a
contagem falada e os bipes, e a prévia com os pontos do corpo e o tempo que falta (Esc cancela; --sem-previa, --sem-voz).
"""
import argparse
import math
import os
import sys

import numpy as np

AQUI = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, AQUI)
import webcam_comum as WC  # noqa: E402
MODELO = os.path.join(AQUI, "..", "ps2_captura_android", "app", "src", "main", "assets", "pose_landmarker_full.task")
FPS = 30

# os pontos do MediaPipe Pose (a esquerda é a do personagem)
NARIZ, OMBRO_E, OMBRO_D, COTOVELO_E, COTOVELO_D, PULSO_E, PULSO_D = 0, 11, 12, 13, 14, 15, 16
QUADRIL_E, QUADRIL_D, JOELHO_E, JOELHO_D, TORNOZELO_E, TORNOZELO_D, ORELHA_E, ORELHA_D = 23, 24, 25, 26, 27, 28, 7, 8

# o esqueleto: (nome, pai, como achar a posição nos pontos)
JUNTAS = [
    ("Hips", None, lambda p: (p[QUADRIL_E] + p[QUADRIL_D]) / 2),
    ("Spine", "Hips", lambda p: (p[OMBRO_E] + p[OMBRO_D]) / 2 * 0.8 + (p[QUADRIL_E] + p[QUADRIL_D]) / 2 * 0.2),
    ("Head", "Spine", lambda p: (p[ORELHA_E] + p[ORELHA_D]) / 2),
    ("LeftArm", "Spine", lambda p: p[OMBRO_E]),
    ("LeftForeArm", "LeftArm", lambda p: p[COTOVELO_E]),
    ("LeftHand", "LeftForeArm", lambda p: p[PULSO_E]),
    ("RightArm", "Spine", lambda p: p[OMBRO_D]),
    ("RightForeArm", "RightArm", lambda p: p[COTOVELO_D]),
    ("RightHand", "RightForeArm", lambda p: p[PULSO_D]),
    ("LeftUpLeg", "Hips", lambda p: p[QUADRIL_E]),
    ("LeftLeg", "LeftUpLeg", lambda p: p[JOELHO_E]),
    ("LeftFoot", "LeftLeg", lambda p: p[TORNOZELO_E]),
    ("RightUpLeg", "Hips", lambda p: p[QUADRIL_D]),
    ("RightLeg", "RightUpLeg", lambda p: p[JOELHO_D]),
    ("RightFoot", "RightLeg", lambda p: p[TORNOZELO_D]),
]
NOMES = [j[0] for j in JUNTAS]
PAI = {j[0]: j[1] for j in JUNTAS}
FILHOS = {n: [m for m in NOMES if PAI[m] == n] for n in NOMES}


# ---------------------------------------------------------------------------------------------- a conta das rotações
def normal(v):
    n = np.linalg.norm(v)
    return v / n if n > 1e-9 else v


def de_a(a, b):
    """A matriz da rotação mínima que leva a direção a para b (Rodrigues)."""
    a, b = normal(a), normal(b)
    v = np.cross(a, b)
    c = float(np.dot(a, b))
    if c > 0.999999:
        return np.eye(3)
    if c < -0.999999:
        eixo = normal(np.cross(a, [1, 0, 0]) if abs(a[0]) < 0.9 else np.cross(a, [0, 1, 0]))
        return 2 * np.outer(eixo, eixo) - np.eye(3)
    k = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]])
    return np.eye(3) + k + k @ k * (1 / (1 + c))


def base(x, y):
    y = normal(y)
    z = normal(np.cross(x, y))
    x = np.cross(y, z)
    return np.column_stack([x, y, z])


def euler_zxy(r, antes=None):
    """Os ângulos (graus) Z, X, Y de uma matriz de rotação R = Rz·Rx·Ry (a ordem dos canais do .bvh). Com [antes] (os
    ângulos do quadro anterior), a solução equivalente (z+180, 180-x, y+180) e as voltas de 360 mais perto dele: sem isso
    o antebraço virava 180 graus de um quadro para o outro e quem interpola os ângulos dava uma volta inteira."""
    x = math.asin(max(-1.0, min(1.0, r[2, 1])))
    z = math.atan2(-r[0, 1], r[1, 1])
    y = math.atan2(-r[2, 0], r[2, 2])
    a = (math.degrees(z), math.degrees(x), math.degrees(y))
    if antes is None:
        return a

    def perto(v):
        return tuple(g + 360 * round((p - g) / 360) for g, p in zip(v, antes))

    b = perto((a[0] + 180, 180 - a[1], a[2] + 180))
    a = perto(a)
    return min(a, b, key=lambda v: sum(abs(g - p) for g, p in zip(v, antes)))


def descanso(medidas):
    """As posições de descanso (o esqueleto em pé, braços para baixo) com os comprimentos medidos (a média)."""
    c = {n: float(np.mean([np.linalg.norm(q[n] - q[PAI[n]]) for q in medidas])) for n in NOMES if PAI[n]}
    larg_ombro = float(np.mean([np.linalg.norm(q["LeftArm"] - q["RightArm"]) for q in medidas])) / 2
    larg_quadril = float(np.mean([np.linalg.norm(q["LeftUpLeg"] - q["RightUpLeg"]) for q in medidas])) / 2
    r = {"Hips": np.zeros(3)}
    r["Spine"] = r["Hips"] + [0, c["Spine"], 0]
    r["Head"] = r["Spine"] + [0, c["Head"], 0]
    for lado, s in (("Left", 1), ("Right", -1)):
        r[lado + "Arm"] = r["Spine"] + [s * larg_ombro, 0, 0]
        r[lado + "ForeArm"] = r[lado + "Arm"] + [0, -c[lado + "ForeArm"], 0]
        r[lado + "Hand"] = r[lado + "ForeArm"] + [0, -c[lado + "Hand"], 0]
        r[lado + "UpLeg"] = r["Hips"] + [s * larg_quadril, 0, 0]
        r[lado + "Leg"] = r[lado + "UpLeg"] + [0, -c[lado + "Leg"], 0]
        r[lado + "Foot"] = r[lado + "Leg"] + [0, -c[lado + "Foot"], 0]
    return r


def rotacoes(rep, q):
    """As rotações locais de cada junta num quadro: a base do quadril, depois o giro de cada osso até o filho."""
    mundo = {"Hips": base(q["LeftUpLeg"] - q["RightUpLeg"], q["Spine"] - q["Hips"]) @ base(
        rep["LeftUpLeg"] - rep["RightUpLeg"], rep["Spine"] - rep["Hips"]).T}
    for n in NOMES[1:]:
        p = PAI[n]
        if n not in mundo:
            mundo[n] = mundo[p]
        # o osso n aponta para o primeiro filho (a coluna para a cabeça; as pontas seguem o pai)
        if FILHOS[n]:
            f = FILHOS[n][0]
            antes = mundo[p] @ (rep[f] - rep[n])
            mundo[n] = de_a(antes, q[f] - q[n]) @ mundo[p]
    local = {}
    for n in NOMES:
        p = PAI[n]
        local[n] = mundo[n] if p is None else mundo[p].T @ mundo[n]
    return local


def gravar_bvh(medidas, saida):
    """Grava o .bvh das medidas (uma lista de quadros: junta → posição em metros, Y para cima, esquerda em +X)."""
    rep = descanso(medidas)
    cm = 100.0
    linhas = ["HIERARCHY"]

    def junta(n, nivel):
        t = "  " * nivel
        off = (rep[n] - rep[PAI[n]]) * cm if PAI[n] else rep[n] * cm
        linhas.append(f"{t}{'ROOT' if PAI[n] is None else 'JOINT'} {n}")
        linhas.append(t + "{")
        linhas.append(f"{t}  OFFSET {off[0]:.4f} {off[1]:.4f} {off[2]:.4f}")
        linhas.append(f"{t}  CHANNELS 6 Xposition Yposition Zposition Zrotation Xrotation Yrotation" if PAI[n] is None
                      else f"{t}  CHANNELS 3 Zrotation Xrotation Yrotation")
        for f in FILHOS[n]:
            junta(f, nivel + 1)
        if not FILHOS[n]:
            linhas.append(f"{t}  End Site")
            linhas.append(t + "  {")
            linhas.append(f"{t}    OFFSET 0 {-5 if 'Hand' in n or 'Foot' in n else 10} 0")
            linhas.append(t + "  }")
        linhas.append(t + "}")

    junta("Hips", 0)
    linhas.append("MOTION")
    linhas.append(f"Frames: {len(medidas)}")
    linhas.append(f"Frame Time: {1 / FPS:.6f}")
    antes = {}
    for q in medidas:
        loc = rotacoes(rep, q)
        v = list(q["Hips"] * cm)
        for n in NOMES:
            antes[n] = euler_zxy(loc[n], antes.get(n))
            v.extend(antes[n])
        linhas.append(" ".join(f"{x:.4f}" for x in v))
    with open(saida, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(linhas) + "\n")
    print(f"[BVH OK] {saida}: {len(medidas)} quadros, {len(NOMES)} juntas")


# ---------------------------------------------------------------------------------------------- a câmera
def medidas_da_camera(entrada, segundos, suavizar, modelo, temporizador=0, voz=False, previa=False):
    import cv2
    import mediapipe as mp
    from mediapipe.tasks.python import BaseOptions
    from mediapipe.tasks.python.vision import PoseLandmarker, PoseLandmarkerOptions, RunningMode

    fonte = int(entrada) if entrada.isdigit() else entrada
    ao_vivo = isinstance(fonte, int)
    v = WC.Voz(voz and ao_vivo)  # antes da webcam: o PowerShell da voz leva ~1,5 s para abrir
    if ao_vivo:
        cap, (w, h) = WC.abrir(fonte, maximo=(1920, 1080), avisar=lambda m: print(m, file=sys.stderr, flush=True))
        if cap is None:
            raise SystemExit(f"ERRO: não abriu a webcam {entrada!r} (ligada? outro programa está usando?)")
        print(f"webcam em {w}x{h}", file=sys.stderr, flush=True)
    else:
        cap = cv2.VideoCapture(fonte)
        if not cap.isOpened():
            raise SystemExit(f"ERRO: não abriu a entrada {entrada!r} (a webcam ligada? o arquivo existe?)")
    tela = WC.Previa("Movimento pela webcam (Esc cancela)", previa and ao_vivo)
    if ao_vivo:
        t = WC.Temporizador(temporizador, v, aviso="Fique de corpo inteiro na frente da câmera.")
        if not WC.contar(cap, t, tela, ["Fique de corpo inteiro na frente da webcam", "Parado, de frente",
                                        "No zero: faça o movimento" + (f" ({int(segundos)} s)" if segundos else "")]):
            cap.release()
            tela.fechar()
            v.fechar()
            raise SystemExit("ERRO: cancelado antes de gravar (Esc ou a janela fechada)")
        if segundos:
            v.falar(f"Gravando {int(segundos)} segundos.")
    opcoes = PoseLandmarkerOptions(base_options=BaseOptions(model_asset_path=modelo), running_mode=RunningMode.VIDEO)
    medidas, anterior = [], None
    t0 = None
    proximo = 0.0  # o próximo instante (ms desde o começo) que vira quadro do .bvh: 30 por segundo, pelo relógio do vídeo
    with PoseLandmarker.create_from_options(opcoes) as det:
        while True:
            ok, quadro = cap.read()
            if not ok:
                break
            ms = int(cap.get(cv2.CAP_PROP_POS_MSEC)) if not isinstance(fonte, int) else int(cv2.getTickCount() / cv2.getTickFrequency() * 1000)
            t0 = ms if t0 is None else t0
            if segundos and ms - t0 > segundos * 1000:
                break
            img = mp.Image(image_format=mp.ImageFormat.SRGB, data=cv2.cvtColor(quadro, cv2.COLOR_BGR2RGB))
            r = det.detect_for_video(img, ms)
            if ao_vivo:
                pontos = [(lm.x, lm.y) for lm in r.pose_landmarks[0]] if r.pose_landmarks else []
                resta = f"faltam {max(0.0, segundos - (ms - t0) / 1000):.0f} s" if segundos else "Esc para parar"
                if not tela.mostrar(quadro, "", ["" if pontos else "ATENÇÃO: não vejo o seu corpo inteiro! Afaste-se",
                                                 f"Gravando: {resta}"],
                                    gravando=True, pontos=pontos, passo="FAÇA O MOVIMENTO"):
                    break  # Esc durante a gravação: fica o que já foi gravado
            if not r.pose_world_landmarks:
                while anterior is not None and ms - t0 >= proximo:
                    medidas.append(anterior)
                    proximo += 1000 / FPS
                continue
            # os pontos do mundo do MediaPipe: X para a direita da imagem, Y para baixo, Z para a câmera; o personagem
            # de frente para a câmera tem a esquerda dele na direita da imagem (+X) e olha para -Z do MediaPipe
            pts = np.array([[lm.x, -lm.y, -lm.z] for lm in r.pose_world_landmarks[0]])
            q = {n: np.array(f(pts)) for n, _, f in JUNTAS}
            if anterior is not None:
                q = {n: anterior[n] * suavizar + q[n] * (1 - suavizar) for n in NOMES}
            anterior = q
            # um quadro do .bvh a cada 1/30 s do vídeo (um vídeo de 24 ou 60 por segundo não muda a velocidade)
            while ms - t0 >= proximo:
                medidas.append(q)
                proximo += 1000 / FPS
    if ao_vivo:
        WC.bipe(1320, 300)
        v.falar("Pronto! Gravação terminada.", cortar=True)
        ok, q = cap.read()
        if ok:
            tela.mostrar_fim(q, "PRONTO! Pode parar", ["O movimento foi gravado", "Volte ao PC: o clipe já está no personagem"])
    cap.release()
    tela.fechar()
    v.fechar()
    return medidas


def medidas_de_teste():
    """O braço esquerdo subindo de baixo até a horizontal em 30 quadros; o resto parado em pé."""
    medidas = []
    for i in range(31):
        a = math.radians(90 * i / 30)
        q = {"Hips": np.array([0.0, 1.0, 0.0]), "Spine": np.array([0.0, 1.45, 0.0]), "Head": np.array([0.0, 1.65, 0.0])}
        for lado, s in (("Left", 1), ("Right", -1)):
            q[lado + "Arm"] = np.array([s * 0.2, 1.45, 0.0])
            q[lado + "UpLeg"] = np.array([s * 0.1, 1.0, 0.0])
            q[lado + "Leg"] = np.array([s * 0.1, 0.55, 0.0])
            q[lado + "Foot"] = np.array([s * 0.1, 0.1, 0.0])
        q["LeftForeArm"] = q["LeftArm"] + np.array([math.sin(a), -math.cos(a), 0.0]) * 0.3
        q["LeftHand"] = q["LeftForeArm"] + np.array([math.sin(a), -math.cos(a), 0.0]) * 0.25
        q["RightForeArm"] = q["RightArm"] + np.array([0.0, -0.3, 0.0])
        q["RightHand"] = q["RightForeArm"] + np.array([0.0, -0.25, 0.0])
        medidas.append(q)
    return medidas


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--entrada", default="0")
    ap.add_argument("--segundos", type=float, default=5)
    ap.add_argument("--saida")
    ap.add_argument("--suavizar", type=float, default=0.5)
    ap.add_argument("--modelo", default=MODELO)
    ap.add_argument("--teste", metavar="BVH")
    ap.add_argument("--temporizador", type=int, default=0, choices=(0,) + WC.OPCOES_TEMPORIZADOR,
                    help="a contagem antes de gravar, em segundos (ao vivo)")
    ap.add_argument("--sem-voz", action="store_true")
    ap.add_argument("--sem-previa", action="store_true")
    WC.utf8()
    a = ap.parse_args()
    if a.teste:
        gravar_bvh(medidas_de_teste(), a.teste)
        return
    if not a.saida:
        ap.error("falta --saida")
    if not os.path.exists(a.modelo):
        raise SystemExit(f"ERRO: o modelo do MediaPipe não está em {a.modelo}")
    medidas = medidas_da_camera(a.entrada, a.segundos, max(0.0, min(0.95, a.suavizar)), a.modelo,
                                a.temporizador, voz=not a.sem_voz, previa=not a.sem_previa)
    if not medidas:
        raise SystemExit("ERRO: o MediaPipe não achou ninguém nos quadros (o corpo inteiro tem de aparecer)")
    gravar_bvh(medidas, a.saida)


if __name__ == "__main__":
    sys.exit(main())
