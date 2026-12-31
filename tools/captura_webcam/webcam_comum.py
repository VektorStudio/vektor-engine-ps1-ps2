"""O comum das duas webcams do PC (05/11/2026): a do Modelo 3D exato (tools/captura_pc/webcam_modelo.py) e a do
movimento para o Filme 3D e os clipes (webcam_bvh.py). O mesmo que o app do celular tem desde a noite de 05/11:

- a webcam aberta na maior resolução que ela aceita (a lista RESOLUCOES, de 4K para baixo, conferida no quadro lido);
- o temporizador de 3, 5, 10 ou 12 s antes de gravar (0 = sem), com o número grande na prévia;
- a contagem falada em voz alta (a voz pt-BR do Windows, a Microsoft Maria, no volume 100 dela) e os bipes;
- a prévia: uma janela com a imagem da webcam, a contagem por cima e o tempo que falta (Esc cancela);
- a caixa do que fazer: no canto da prévia, o passo de agora em letras grandes (PREPARE-SE, GIRE DEVAGAR com o quarto
  de volta em que a pessoa deve estar, FAÇA O MOVIMENTO, PRONTO!), para seguir sem ouvir a voz (sem fone, de longe).

O volume geral do Windows não é mexido (é do usuário); a voz sai no volume 100 dela dentro dele.
Roda no Python do tools/captura_webcam/.venv (o OpenCV e o Pillow).
"""
from __future__ import annotations

import base64
import os
import subprocess
import sys
import threading
import time
import unicodedata

OPCOES_TEMPORIZADOR = (3, 5, 10, 12)
# de cima para baixo: a primeira que a webcam devolver de verdade (no quadro lido) é a usada
RESOLUCOES = ((3840, 2160), (2560, 1440), (1920, 1080), (1280, 720), (640, 480))
NUMEROS = {1: "um", 2: "dois", 3: "três", 4: "quatro", 5: "cinco", 6: "seis", 7: "sete", 8: "oito", 9: "nove", 10: "dez",
           11: "onze", 12: "doze"}


# ---------------------------------------------------------------------------------------------- a webcam no máximo
def maior_resolucao(cap, maximo=(3840, 2160)):
    """Pede à webcam aberta cada resolução da lista (até [maximo]) e fica com a primeira que o quadro lido confirma.
    Devolve (largura, altura) do quadro de verdade."""
    import cv2

    cap.set(cv2.CAP_PROP_FOURCC, cv2.VideoWriter_fourcc(*"MJPG"))  # sem o MJPG, muitas webcams USB não passam de 720p
    for w, h in RESOLUCOES:
        if w > maximo[0] or h > maximo[1]:
            continue
        cap.set(cv2.CAP_PROP_FRAME_WIDTH, w)
        cap.set(cv2.CAP_PROP_FRAME_HEIGHT, h)
        ok, q = cap.read()
        if ok and q is not None and q.shape[1] == w and q.shape[0] == h:
            return w, h
    ok, q = cap.read()
    return (q.shape[1], q.shape[0]) if ok and q is not None else (0, 0)


def camera_morta(cap, quadros: int = 20) -> bool:
    """(16/11) A câmera que não filma nada: em ~20 quadros (perto de 1 s), ou só preto, ou a mesma imagem parada. A
    webcam de verdade sempre tem o granulado do sensor mudando de um quadro para o outro, e pode começar preta, mas
    clareia nesse tempo; a câmera virtual do OBS com o OBS parado manda o logo dele, uma imagem fixa (no PC do usuário
    ela é a câmera 1, a webcam USB é a 0; a ordem do Windows pode mudar)."""
    import numpy as np

    anterior, lidos, mudou = None, 0, 0.0
    for _ in range(quadros):
        ok, q = cap.read()
        if not ok:
            continue
        lidos += 1
        p = q[::8, ::8].astype(np.int16)
        if anterior is not None:
            mudou = max(mudou, float(np.abs(p - anterior).mean()))
        anterior = p
        if mudou > 0.3 and float(q.mean()) > 3.0:
            return False
    return lidos > 0


def _abrir_um(indice: int):
    import cv2

    cap = cv2.VideoCapture(indice, cv2.CAP_DSHOW) if os.name == "nt" else cv2.VideoCapture(indice)
    if not cap.isOpened():
        cap = cv2.VideoCapture(indice)
    return cap if cap.isOpened() else None


def abrir(indice: int, maximo=(3840, 2160), pular_preta: bool = True, avisar=None):
    """A webcam [indice] na maior resolução (até [maximo]). Devolve (cap, (largura, altura)); cap None se não abriu.
    (16/11) [pular_preta]: a câmera que não filma (só preto ou a imagem parada: a virtual do OBS parado, com o logo) é
    pulada para a próxima que filme, com o aviso; se nenhuma filmar, fica a pedida."""
    cap = _abrir_um(indice)
    if cap is None:
        return None, (0, 0)
    tam = maior_resolucao(cap, maximo)
    if pular_preta and camera_morta(cap):
        for outro in [i for i in range(indice + 1, indice + 4)] + [i for i in range(0, indice)]:
            c2 = _abrir_um(outro)
            if c2 is None:
                continue
            t2 = maior_resolucao(c2, maximo)
            if not camera_morta(c2):
                if avisar is not None:
                    avisar(f"a câmera {indice} não filma (preta ou parada: a câmera virtual do OBS?): usando a câmera {outro}")
                cap.release()
                return c2, t2
            c2.release()
        if avisar is not None:
            avisar(f"a câmera {indice} não filma (preta ou parada) e nenhuma outra filma")
    return cap, tam


# ---------------------------------------------------------------------------------------------- a voz e o bipe
_SCRIPT_VOZ = r"""
[Console]::InputEncoding = [Text.Encoding]::UTF8
Add-Type -AssemblyName System.Speech
$s = New-Object System.Speech.Synthesis.SpeechSynthesizer
$v = $s.GetInstalledVoices() | Where-Object { $_.VoiceInfo.Culture.Name -eq 'pt-BR' } | Select-Object -First 1
if ($v) { $s.SelectVoice($v.VoiceInfo.Name) }
$s.Volume = 100
$s.Rate = 1
while ($null -ne ($l = [Console]::In.ReadLine())) {
  if ($l.StartsWith('!')) { $s.SpeakAsyncCancelAll(); [void]$s.SpeakAsync($l.Substring(1)) } else { [void]$s.SpeakAsync($l) }
}
while ($s.State -eq 'Speaking') { Start-Sleep -Milliseconds 50 }
"""


class Voz:
    """A fala em voz alta: um PowerShell só, aberto do começo ao fim, que fala cada linha mandada (sem a demora de abrir
    um por frase). [ligada] False (ou fora do Windows) = muda, e [falas] guarda o que seria dito (os testes leem)."""

    def __init__(self, ligada: bool = True):
        self.falas: list[str] = []
        self._p = None
        if ligada and os.name == "nt":
            cmd = base64.b64encode(_SCRIPT_VOZ.encode("utf-16-le")).decode("ascii")
            try:
                self._p = subprocess.Popen(["powershell", "-NoProfile", "-NonInteractive", "-EncodedCommand", cmd],
                                           stdin=subprocess.PIPE, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                                           creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
            except OSError:
                self._p = None

    def falar(self, texto: str, cortar: bool = False):
        """Fala [texto]; [cortar] para o que estava sendo dito (a contagem não atrasa)."""
        self.falas.append(texto)
        if self._p and self._p.stdin:
            try:
                self._p.stdin.write((("!" if cortar else "") + texto.replace("\n", " ") + "\n").encode("utf-8"))
                self._p.stdin.flush()
            except OSError:
                self._p = None

    def fechar(self, esperar: float = 6.0):
        """Deixa terminar a última frase (até [esperar] s) e fecha."""
        if self._p:
            try:
                self._p.stdin.close()
                self._p.wait(timeout=esperar)
            except (OSError, subprocess.TimeoutExpired):
                self._p.kill()
            self._p = None


def bipe(freq: int = 880, ms: int = 150, ligado: bool = True):
    """Um bipe sem travar a gravação (numa thread)."""
    if not ligado or os.name != "nt":
        return
    import winsound

    threading.Thread(target=winsound.Beep, args=(freq, ms), daemon=True).start()


# ---------------------------------------------------------------------------------------------- o temporizador
class Temporizador:
    """A contagem antes de gravar: [segundos] (3, 5, 10 ou 12; 0 = sem). passo(t) devolve o número a mostrar (0 = já
    pode gravar) e, a cada número novo, fala e bipa. O relógio vem de fora (os testes passam o tempo)."""

    def __init__(self, segundos: int, voz: Voz | None = None, bipar: bool = True, aviso: str = ""):
        self.segundos = max(0, int(segundos))
        self.voz = voz
        self.bipar = bipar
        self.aviso = aviso
        self._t0 = None
        self._ultimo = None

    def passo(self, t: float) -> int:
        if self._t0 is None:
            self._t0 = t
            if self.voz and self.segundos > 5:  # dá tempo da frase inteira; com 3 ou 5 s, só os números
                self.voz.falar(f"{self.aviso} Gravando em {NUMEROS.get(self.segundos, str(self.segundos))} segundos.".strip())
        n = max(0, self.segundos - int(t - self._t0))
        if n != self._ultimo:
            self._ultimo = n
            if n == 0:
                bipe(1320, 450, self.bipar)
                if self.voz:
                    self.voz.falar("Já!", cortar=True)
            else:
                bipe(880, 150, self.bipar)
                if self.voz and n <= 5 and (n < self.segundos or self.segundos <= 5):
                    self.voz.falar(NUMEROS.get(n, str(n)), cortar=True)
        return n


# ---------------------------------------------------------------------------------------------- a prévia
def _sem_acento(t: str) -> str:
    return "".join(c for c in unicodedata.normalize("NFD", t) if unicodedata.category(c) != "Mn")


def quarto_da_volta(fracao: float) -> str:
    """O que a pessoa deve estar fazendo em [fracao] (0..1) de uma volta inteira, girando sempre para o mesmo lado."""
    passos = ("1/4 da volta: de frente, vire até ficar de lado", "2/4 da volta: de lado, vire até ficar de costas",
              "3/4 da volta: de costas, vire até o outro lado", "4/4 da volta: do outro lado, volte a ficar de frente")
    return passos[min(3, max(0, int(fracao * 4)))]


def meia_volta(fracao: float) -> str:
    """A meia volta do rosto e busto: de um lado, pela frente, até o outro lado (a forma do rosto dos dois lados)."""
    return ("1/2: de lado, vire até ficar de frente para a webcam" if fracao < 0.5
            else "2/2: de frente, continue até ficar do outro lado")


class Previa:
    """A janela com a imagem da webcam (espelhada, como um espelho), a contagem grande e a caixa do que fazer: o passo
    de agora em amarelo e as linhas de ajuda em branco, num fundo escuro, legível de longe. mostrar() devolve False
    quando a pessoa aperta Esc (ou fecha a janela): cancelar. [ligada] False = nada aparece."""

    LARGURA = 1280

    def __init__(self, titulo: str, ligada: bool = True):
        self.titulo = titulo
        self.ligada = ligada
        self.ultima_tecla = 255
        self._aberta = False
        self._fonte = None
        self._fonte_grande = None
        if ligada:
            try:
                from PIL import ImageFont

                caminho = os.path.join(os.environ.get("WINDIR", "C:\\Windows"), "Fonts", "segoeuib.ttf")
                self._fonte = ImageFont.truetype(caminho, 30)
                self._fonte_passo = ImageFont.truetype(caminho, 52)
                self._fonte_grande = ImageFont.truetype(caminho, 260)
            except (ImportError, OSError):
                self._fonte = None

    def mostrar(self, quadro, grande: str = "", linhas=(), gravando: bool = False, pontos=(), passo: str = "") -> bool:
        if not self.ligada:
            return True
        import cv2
        import numpy as np

        h, w = quadro.shape[:2]
        esc = min(1.0, self.LARGURA / w)
        img = cv2.resize(quadro, (int(w * esc), int(h * esc))) if esc < 1 else quadro.copy()
        for x, y in pontos:  # os pontos do corpo (0..1 na imagem), antes de espelhar
            cv2.circle(img, (int(x * img.shape[1]), int(y * img.shape[0])), 5, (80, 230, 120), -1)
        img = cv2.flip(img, 1)
        if gravando:
            cv2.circle(img, (34, 34), 14, (40, 40, 230), -1)
        if self._fonte is not None:
            from PIL import Image, ImageDraw

            pil = Image.fromarray(cv2.cvtColor(img, cv2.COLOR_BGR2RGB)).convert("RGBA")
            linhas = [l for l in linhas if l]
            if passo or linhas:
                # a caixa do que fazer: o fundo escuro meio transparente do tamanho do texto, no canto de cima
                medir = ImageDraw.Draw(pil)
                larg = max([medir.textlength(passo, font=self._fonte_passo)] + [medir.textlength(l, font=self._fonte) for l in linhas])
                alt = (66 if passo else 0) + 40 * len(linhas)
                x0, y0 = (64 if gravando else 16), 12
                camada = Image.new("RGBA", pil.size, (0, 0, 0, 0))
                ImageDraw.Draw(camada).rounded_rectangle((x0 - 12, y0 - 8, x0 + larg + 16, y0 + alt + 10), 14, fill=(10, 10, 20, 185),
                                                         outline=(255, 210, 60, 255), width=3)
                pil = Image.alpha_composite(pil, camada)
                d = ImageDraw.Draw(pil)
                y = y0
                if passo:
                    d.text((x0, y), passo, font=self._fonte_passo, fill=(255, 215, 60))
                    y += 66
                for l in linhas:
                    d.text((x0, y), l, font=self._fonte, fill=(255, 255, 255))
                    y += 40
            pil = pil.convert("RGB")
            d = ImageDraw.Draw(pil)
            if grande:
                caixa = d.textbbox((0, 0), grande, font=self._fonte_grande)
                x0 = (pil.width - (caixa[2] - caixa[0])) // 2
                y0 = (pil.height - (caixa[3] - caixa[1])) // 2 - caixa[1]
                d.text((x0, y0), grande, font=self._fonte_grande, fill=(255, 220, 60), stroke_width=8, stroke_fill=(0, 0, 0))
            img = cv2.cvtColor(np.asarray(pil), cv2.COLOR_RGB2BGR)
        else:
            y = 40
            for l in ([passo] if passo else []) + [l for l in linhas if l]:
                cv2.putText(img, _sem_acento(l), (16, y), cv2.FONT_HERSHEY_SIMPLEX, 0.9, (255, 255, 255), 2)
                y += 36
            if grande:
                cv2.putText(img, _sem_acento(grande), (img.shape[1] // 2 - 80, img.shape[0] // 2 + 80),
                            cv2.FONT_HERSHEY_SIMPLEX, 7, (60, 220, 255), 12)
        cv2.imshow(self.titulo, img)
        self._aberta = True
        k = cv2.waitKey(1) & 0xFF
        self.ultima_tecla = k  # (16/11) o conferidor do ambiente segue com o Enter
        if k == 27:
            return False
        try:
            if cv2.getWindowProperty(self.titulo, cv2.WND_PROP_VISIBLE) < 1:
                return False
        except cv2.error:
            return False
        return True

    def mostrar_fim(self, quadro, passo: str, linhas=(), segundos: float = 3.0):
        """A caixa do fim (PRONTO!) parada na tela por [segundos], para quem está longe ver que pode parar."""
        if not self.ligada:
            return
        fim = time.monotonic() + segundos
        while time.monotonic() < fim and self.mostrar(quadro, "", linhas, passo=passo):
            time.sleep(0.03)

    def fechar(self):
        if self._aberta:
            import cv2

            cv2.destroyWindow(self.titulo)
            cv2.waitKey(1)
            self._aberta = False


def contar(cap, temporizador: Temporizador, previa: Previa, linhas=(), relogio=time.monotonic, passo="PREPARE-SE") -> bool:
    """O temporizador com a prévia ao vivo: lê a webcam, mostra o número e devolve True quando chega a zero (False se a
    pessoa cancelou ou a webcam parou)."""
    while True:
        n = temporizador.passo(relogio())
        ok, q = cap.read()
        if not ok:
            return False
        if n == 0:
            return True
        if not previa.mostrar(q, str(n), linhas, passo=passo):
            return False


def utf8():
    """O console do Windows não é UTF-8, e o Studio lê a saída como UTF-8."""
    for f in (sys.stdout, sys.stderr):
        try:
            f.reconfigure(encoding="utf-8")
        except (AttributeError, ValueError):
            pass
