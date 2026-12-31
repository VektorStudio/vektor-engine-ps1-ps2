"""A webcam como fonte do Modelo 3D exato (05/11/2026): a webcam parada no PC e a pessoa girando devagar na frente dela,
uma volta inteira (como o jeito tripé do celular). Sai a mesma pasta de sessão que o app grava no jeito 1, sem o ARCore:

  manifesto.json e fotogrametria/poses.json ("jeito": "webcam", "arcore": false), fotogrametria/fotos/f_000.jpg...

e a fotogrametria (python -m captura_pc exato <sessão> <saída>) faz o resto. Para o COLMAP, a pessoa girando com a câmera
parada é o mesmo que a câmera andando em volta dela parada, desde que o fundo (que fica parado) não entre: o recorte da
pessoa (recorte_pessoa.py) é o que faz isso, e ele já roda em toda sessão do jeito 1.

- As fotos: o vídeo é dividido em [fotos] trechos iguais e, de cada um, sai o quadro mais nítido (a variância do
  laplaciano): a pessoa girando borra os quadros do meio do movimento.
- A lente: a webcam não diz a dela; a focal sai da abertura dada (60° na horizontal, o comum das webcams) e o COLMAP a
  refina (como no jeito sem o ARCore).
- A qualidade é menor que a do celular (a resolução e a lente da webcam); para o modelo, o celular é o recomendado.

Ao vivo (desde 05/11/2026, igual ao app do celular; tools/captura_webcam/webcam_comum.py): a webcam na maior
resolução que ela aceita (até 4K), o temporizador de 3, 5, 10 ou 12 s com a contagem falada e os bipes, a prévia com o
tempo que falta (Esc cancela) e a parede do fundo (branca ou verde) anotada no manifesto, para o recorte pela cor da
parede. O quadro mais nítido de cada trecho vai para o disco quando o trecho fecha: um quadro na memória, mesmo em 4K.

Roda no Python do tools/captura_webcam/.venv (o OpenCV). Uso:
  python webcam_modelo.py --saida <pasta da sessão> [--camera 0 | --video gravacao.mp4] [--segundos 25] [--fotos 72]
                          [--altura 1.75] [--abertura 60] [--temporizador 3] [--fundo branco|verde]
                          [--sem-voz] [--sem-previa] [--alvo corpo|busto] [--volta inteira|meia] [--pupilas 6.3]
                          [--sem-conferir]
Antes do temporizador (16/11/2026), o conferidor do ambiente (conferir_ambiente.py) diz na prévia se a luz, a nitidez,
o fundo e o enquadramento estão bons; o Enter segue e o resultado fica no manifesto.

O rosto e o busto (05/11/2026; --alvo busto): a webcam comum tem pouca resolução e lente curta, e o corpo inteiro só cabe
a uns 2,5 m (o rosto fica com 80 a 100 pixels de altura). Sentada a uns 70 cm, numa cadeira giratória, a cabeça e os
ombros enchem a imagem (o rosto passa de 500 pixels). A cadeira gira devagar e a cabeça fica parada no corpo. A volta
inteira pega a nuca e o cabelo; a meia volta (--volta meia) vai de um lado do rosto ao outro pela frente, e a foto do
meio é a de frente (o "frente_foto" do poses.json). A escala sai da distância entre as pupilas (--pupilas, em cm; 6,3 é
a média dos adultos), que a fotogrametria acha nos olhos das fotos de frente.
"""
from __future__ import annotations

import argparse
import json
import math
import os
import sys
import time

import numpy as np

_AQUI = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(_AQUI, "..", "captura_webcam"))
# O Studio roda este script com "python -I" (ModeloExato.cs), e o -I não põe a pasta do script no caminho: sem esta
# linha o "import conferir_ambiente" da gravação ao vivo falhava (achado da auditoria da captura 3D, 19/11/2026).
if _AQUI not in sys.path:
    sys.path.insert(0, _AQUI)
import webcam_comum as WC  # noqa: E402


def nitidez(cinza: np.ndarray) -> float:
    import cv2

    return float(cv2.Laplacian(cinza, cv2.CV_64F).var())


def escolher(quadros: list[tuple[float, float]], n: int) -> list[int]:
    """Os índices dos quadros escolhidos: [n] trechos iguais no tempo e o mais nítido de cada um. [quadros] é a lista de
    (tempo, nitidez)."""
    if not quadros:
        return []
    t = np.array([q[0] for q in quadros])
    s = np.array([q[1] for q in quadros])
    bordas = np.linspace(t.min(), t.max() + 1e-6, n + 1)
    out = []
    for a, b in zip(bordas[:-1], bordas[1:]):
        ids = np.flatnonzero((t >= a) & (t < b))
        if len(ids):
            out.append(int(ids[np.argmax(s[ids])]))
    return out


class MelhorPorTrecho:
    """O quadro mais nítido de cada um dos [n] trechos iguais de [duracao] segundos, guardado quando o trecho fecha (só
    um quadro na memória). [guardar](k, quadro) grava o quadro do trecho k."""

    def __init__(self, n: int, duracao: float, guardar):
        self.n = max(1, n)
        self.duracao = max(duracao, 1e-6)
        self.guardar = guardar
        self.atual = -1
        self.melhor = None  # (nitidez, tempo, quadro)
        self.feitos: list[tuple[float, float]] = []  # (tempo, nitidez) de cada trecho guardado

    def trecho(self, t: float) -> int:
        return min(self.n - 1, int(t / self.duracao * self.n))

    def ver(self, t: float, nit: float, quadro):
        k = self.trecho(t)
        if k != self.atual:
            self.fechar()
            self.atual = k
        if self.melhor is None or nit > self.melhor[0]:
            self.melhor = (nit, t, quadro.copy())

    def fechar(self):
        if self.melhor is not None:
            self.guardar(len(self.feitos), self.melhor[2])
            self.feitos.append((self.melhor[1], self.melhor[0]))
            self.melhor = None


def nitidez_rapida(quadro) -> float:
    """A nitidez num tamanho fixo (960 de largura): em 4K, a conta em todos os quadros não atrasa a webcam, e os
    quadros ficam comparáveis entre si."""
    import cv2

    h, w = quadro.shape[:2]
    if w > 960:
        quadro = cv2.resize(quadro, (960, int(h * 960 / w)), interpolation=cv2.INTER_AREA)
    return nitidez(cv2.cvtColor(quadro, cv2.COLOR_BGR2GRAY))


def gravar(fonte, saida: str, segundos: float, fotos: int, altura_pessoa: float, abertura_graus: float, avisar=print,
           temporizador: int = 0, fundo: str = "", voz: bool = False, previa: bool = False, alvo: str = "corpo",
           volta: str = "inteira", pupilas_cm: float = 6.3, conferir: bool = True) -> dict:
    """Lê a fonte (o número da webcam ou o caminho do vídeo), escolhe as fotos e grava a sessão. Devolve o resumo.
    Ao vivo: [temporizador] s de contagem antes, a [voz] falando e a [previa] na tela. [fundo]: a parede ("branco" ou
    "verde"), anotada no manifesto para o recorte. [conferir] (16/11): antes do temporizador, o conferidor do ambiente
    (conferir_ambiente.py) mede a luz, a nitidez, o fundo e o enquadramento na prévia; o Enter segue, e o resultado vai
    para o manifesto ("ambiente")."""
    import cv2

    ao_vivo = not isinstance(fonte, str)
    v = WC.Voz(voz and ao_vivo)  # antes da webcam: o PowerShell da voz leva ~1,5 s para abrir
    if ao_vivo:
        cap, (w, h) = WC.abrir(fonte, avisar=avisar)
        if cap is None:
            v.fechar(0)
            raise OSError(f"não abri a fonte {fonte!r} (a webcam está ligada? outro programa está usando?)")
        avisar(f"webcam em {w}x{h}")
    else:
        cap = cv2.VideoCapture(fonte)
        if not cap.isOpened():
            raise OSError(f"não abri a fonte {fonte!r} (a webcam está ligada? o vídeo existe?)")
    fps = cap.get(cv2.CAP_PROP_FPS) or 30.0
    duracao = segundos
    if not ao_vivo:
        n_quadros = cap.get(cv2.CAP_PROP_FRAME_COUNT)
        if n_quadros and n_quadros > 0:
            duracao = min(segundos, n_quadros / fps)
    tela = WC.Previa("Modelo 3D pela webcam (Esc cancela)", previa and ao_vivo)
    pasta_fotos = os.path.join(saida, "fotogrametria", "fotos")
    os.makedirs(pasta_fotos, exist_ok=True)

    def guardar(k, q):
        cv2.imwrite(os.path.join(pasta_fotos, f"f_{k:03d}.jpg"), q, [cv2.IMWRITE_JPEG_QUALITY, 97])

    sel = MelhorPorTrecho(fotos, duracao, guardar)
    i = 0
    ambiente = None
    try:
        if ao_vivo and conferir:
            import conferir_ambiente as CA

            v.falar("Conferindo o ambiente. Aperte Enter para seguir.")
            ambiente = CA.conferir_ao_vivo(cap, alvo, tela if previa else None, 0.0 if previa else 4.0, avisar=avisar)
        if ao_vivo:
            parede = {"branco": ", com a parede branca atrás", "verde": ", com a parede verde atrás"}.get(fundo, "")
            if alvo == "busto":
                dica = ["Sente numa cadeira giratória, a uns 70 cm da webcam" + parede,
                        "Cabeça e ombros dentro da imagem; olhe reto, rosto parado" if volta == "inteira"
                        else "Comece DE LADO (um ombro virado para a webcam); olhe reto",
                        f"No zero: gire a CADEIRA devagar, {'uma volta inteira' if volta == 'inteira' else 'meia volta'} em {int(segundos)} s"]
                aviso = "Sente na cadeira, a uns setenta centímetros da câmera."
            else:
                dica = ["Fique de corpo inteiro, a uns 2,5 m da webcam" + parede,
                        "De frente, braços um pouco abertos, parado",
                        f"No zero: gire devagar, uma volta inteira em {int(segundos)} s"]
                aviso = "Fique de corpo inteiro na frente da câmera."
            t = WC.Temporizador(temporizador, v, aviso=aviso)
            if not WC.contar(cap, t, tela, dica):
                raise InterruptedError("cancelado antes de gravar")
            v.falar(("Gire a cadeira devagar, " if alvo == "busto" else "Gire devagar, ")
                    + ("meia volta" if volta == "meia" else "uma volta inteira") + f", em {int(segundos)} segundos.")
            avisar(f"gravando {segundos:.0f} s: " + ("gire a cadeira devagar, " + ("meia volta" if volta == "meia" else "uma volta inteira")
                                                       if alvo == "busto" else "gire devagar, uma volta inteira, braços um pouco abertos"))
        t0 = time.monotonic()
        while True:
            ok, q = cap.read()
            if not ok:
                break
            tempo = (time.monotonic() - t0) if ao_vivo else i / fps
            if tempo > duracao:
                break
            sel.ver(tempo, nitidez_rapida(q), q)
            i += 1
            if ao_vivo and not tela.mostrar(q, "", [WC.meia_volta(tempo / segundos) if volta == "meia" else WC.quarto_da_volta(tempo / segundos),
                                                   ("A cabeça parada, só a cadeira gira." if alvo == "busto" else "Sempre para o mesmo lado, braços abertos.")
                                                   + f" Faltam {max(0.0, segundos - tempo):.0f} s"],
                                            gravando=True, passo="GIRE A CADEIRA" if alvo == "busto" else "GIRE DEVAGAR"):
                raise InterruptedError("cancelado durante a gravação")
        sel.fechar()
        if ao_vivo:
            WC.bipe(1320, 300)
            v.falar("Pronto! Gravação terminada.", cortar=True)
            if ok:
                tela.mostrar_fim(q, "PRONTO! Pode parar", [f"{len(sel.feitos)} fotos guardadas", "Volte ao PC: a sessão já está na lista"])
    finally:
        cap.release()
        tela.fechar()
        v.fechar()
    if len(sel.feitos) < 8:
        raise ValueError(f"só {len(sel.feitos)} fotos: grave mais tempo")
    lista = [{"arquivo": f"fotogrametria/fotos/f_{k:03d}.jpg", "t": round(t, 3), "nitidez": round(nit, 1)}
             for k, (t, nit) in enumerate(sel.feitos)]
    primeira = cv2.imread(os.path.join(pasta_fotos, "f_000.jpg"))
    h, w = primeira.shape[:2]
    focal = (w / 2) / math.tan(math.radians(abertura_graus) / 2)
    poses = {"versao": 1, "jeito": "webcam", "arcore": False,
             "intrinsecos": {"fx": focal, "fy": focal, "cx": w / 2, "cy": h / 2, "largura": w, "altura": h},
             "centro": [0.0, 0.0, 0.0], "fotos": lista,
             # a foto de frente: a 1ª na volta inteira (começa de frente); a do meio na meia volta (começa de lado)
             "frente_foto": os.path.basename(lista[len(lista) // 2 if volta == "meia" else 0]["arquivo"])}
    with open(os.path.join(saida, "fotogrametria", "poses.json"), "w", encoding="utf-8") as fp:
        json.dump(poses, fp, indent=1)
    man = {"versao": 1, "app": "webcam_modelo", "aparelho": "webcam do PC", "modo": 4, "tipo": "modelo3d", "jeito": "webcam",
           "Ignore_Audio_Gear": False, "Debug_Wireframe_Skin": False, "grade_rosto": False, "altura_pessoa": altura_pessoa,
           "fundo": fundo if fundo in ("branco", "verde") else "", "temporizador": temporizador if ao_vivo else 0,
           "alvo": alvo, "volta": volta, "pupilas_cm": pupilas_cm,
           "esqueleto": "", "arquivos": []}
    if ambiente is not None:  # (16/11) o que o conferidor do ambiente achou antes de gravar
        man["ambiente"] = {"geral": ambiente["geral"], "calibrado": ambiente.get("calibrado", False),
                           "seguiu": ambiente.get("seguiu", ""),
                           "itens": {x["item"]: [x["medido"], x["estado"]] for x in ambiente.get("itens", [])}}
    with open(os.path.join(saida, "manifesto.json"), "w", encoding="utf-8") as fp:
        json.dump(man, fp, indent=1)
    return {"quadros_lidos": i, "fotos": len(lista), "largura": w, "altura": h, "focal_px": round(focal, 1),
            "nitidez_media": round(float(np.mean([f["nitidez"] for f in lista])), 1), "fundo": man["fundo"], "alvo": alvo,
            "volta": volta, "ambiente": ambiente["geral"] if ambiente else "não conferido"}


def main() -> int:
    WC.utf8()
    ap = argparse.ArgumentParser(description="A webcam como fonte do Modelo 3D exato")
    ap.add_argument("--saida", required=True, help="a pasta da sessão")
    ap.add_argument("--camera", type=int, default=0)
    ap.add_argument("--video", help="um vídeo gravado no lugar da webcam ao vivo")
    ap.add_argument("--segundos", type=float, help="o padrão: 25 o corpo, 40 o busto na volta inteira, 20 na meia")
    ap.add_argument("--fotos", type=int, help="o padrão: 72 o corpo, 96 o busto na volta inteira, 60 na meia")
    ap.add_argument("--altura", type=float, default=1.75, help="a altura da pessoa em metros (dá a escala)")
    ap.add_argument("--abertura", type=float, default=60.0, help="a abertura horizontal da webcam em graus")
    ap.add_argument("--temporizador", type=int, default=3, help="os segundos de contagem antes de gravar: 0, 3, 5, 10 ou 12")
    ap.add_argument("--fundo", default="", choices=["", "branco", "verde"], help="a parede atrás da pessoa")
    ap.add_argument("--sem-voz", action="store_true")
    ap.add_argument("--sem-previa", action="store_true")
    ap.add_argument("--alvo", default="corpo", choices=["corpo", "busto"], help="o corpo inteiro ou o rosto e busto (de perto)")
    ap.add_argument("--volta", default="inteira", choices=["inteira", "meia"], help="o busto: a volta inteira ou a meia volta")
    ap.add_argument("--pupilas", type=float, default=6.3, help="a distância entre as pupilas em cm (a escala do busto)")
    ap.add_argument("--sem-conferir", action="store_true", help="pula a conferência do ambiente antes de gravar")
    a = ap.parse_args()
    if a.alvo == "corpo":
        a.volta = "inteira"
    padrao = {"corpo": (25.0, 72), "inteira": (40.0, 96), "meia": (20.0, 60)}["corpo" if a.alvo == "corpo" else a.volta]
    a.segundos = a.segundos or padrao[0]
    a.fotos = a.fotos or padrao[1]
    if not 4.5 <= a.pupilas <= 8.5:
        ap.error("--pupilas: de 4,5 a 8,5 cm (a média dos adultos é 6,3)")
    if a.temporizador not in (0,) + WC.OPCOES_TEMPORIZADOR:
        ap.error("--temporizador: 0, 3, 5, 10 ou 12")
    try:
        r = gravar(a.video if a.video else a.camera, a.saida, a.segundos, a.fotos, a.altura, a.abertura,
                   avisar=lambda m: print(m, file=sys.stderr, flush=True), temporizador=a.temporizador, fundo=a.fundo,
                   voz=not a.sem_voz, previa=not a.sem_previa, alvo=a.alvo, volta=a.volta, pupilas_cm=a.pupilas,
                   conferir=not a.sem_conferir)
    except InterruptedError as e:
        print(f"ERRO: {e} (Esc ou a janela fechada)", file=sys.stderr)
        return 2
    print(json.dumps(r, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main())
