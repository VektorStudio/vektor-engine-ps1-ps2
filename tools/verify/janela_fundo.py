"""Os emuladores dos gates em segundo plano (12/11/2026, o pedido do usuário: "a janela sempre aparecendo na frente
atrapalha; o agente tira as fotos quando precisar").

O DuckStation (PS1) e o Play! (PS2) abrem a janela do jogo, que aparece na frente e rouba o foco. Aqui a janela é
levada para fora da área das telas, sem ativar (SWP_NOACTIVATE), assim que aparece; o jogo continua rodando e
desenhando igual (não é minimizada: minimizada, a janela pode parar de apresentar os quadros), e o foco volta para a
janela que o usuário estava usando. Os resultados dos gates não dependem da janela: vêm do log do jogo (o TTY e o
host:) e das fotos que o próprio jogo grava (o FBFULL do PS1, o ps2tela.ppm do PS2). Para a foto da janela, quando
o agente quiser ver o emulador, `foto()` lê a janela fora da tela pelo PrintWindow (com o conteúdo do Direct3D/OpenGL).

Não vale para a janela da BIOS do PS2 (icone_bios.py): ela fica como está.
Para ver as janelas de novo, como antes: a variável PS_JANELA_VISIVEL=1.

JD1 (12/11/2026, o pedido do usuário: "de forma sempre minimizada ... caso eu queira abrir para ver, seja possível"): o
padrão agora é a janela minimizada sem roubar o foco (SW_SHOWMINNOACTIVE): fica na barra de tarefas e abre com um
clique, no lugar dela na tela. Fora da tela, como antes: PS_JANELA_MODO=fora (a foto pelo PrintWindow só funciona assim:
minimizada a janela não tem o que copiar; as fotos dos gates vêm das imagens que o jogo grava, não da janela).

JD2 (13/11/2026, o pedido do usuário: "centralize o duckstation na tela"): o padrão agora é a janela no centro da tela
principal, por cima das outras e sem roubar o foco (SWP_NOACTIVATE: o teclado continua onde o usuário estava). Assim ela
se vê e a foto pelo PrintWindow funciona. Minimizada, como no JD1: PS_JANELA_MODO=minimizada; fora da tela:
PS_JANELA_MODO=fora.

Só no Windows; em outro sistema não faz nada.
"""
from __future__ import annotations

import os
import struct
import sys
import threading
import time
import zlib
from pathlib import Path

_WIN = sys.platform == "win32"
if _WIN:
    import ctypes
    from ctypes import wintypes

    _u = ctypes.WinDLL("user32", use_last_error=True)
    _g = ctypes.WinDLL("gdi32", use_last_error=True)
    _ENUM = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
    _u.EnumWindows.argtypes = [_ENUM, wintypes.LPARAM]
    _u.GetWindowThreadProcessId.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.DWORD)]
    _u.IsWindowVisible.argtypes = [wintypes.HWND]
    _u.GetWindowRect.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.RECT)]
    _u.SetWindowPos.argtypes = [wintypes.HWND, wintypes.HWND, ctypes.c_int, ctypes.c_int, ctypes.c_int, ctypes.c_int, wintypes.UINT]
    _u.GetForegroundWindow.restype = wintypes.HWND
    _u.ShowWindow.argtypes = [wintypes.HWND, ctypes.c_int]
    _u.SetForegroundWindow.argtypes = [wintypes.HWND]
    _u.GetWindow.argtypes = [wintypes.HWND, wintypes.UINT]
    _u.GetWindow.restype = wintypes.HWND
    _u.PrintWindow.argtypes = [wintypes.HWND, wintypes.HDC, wintypes.UINT]
    _u.GetDC.argtypes = [wintypes.HWND]
    _u.GetDC.restype = wintypes.HDC
    _u.ReleaseDC.argtypes = [wintypes.HWND, wintypes.HDC]
    _g.CreateCompatibleDC.argtypes = [wintypes.HDC]
    _g.CreateCompatibleDC.restype = wintypes.HDC
    _g.CreateCompatibleBitmap.argtypes = [wintypes.HDC, ctypes.c_int, ctypes.c_int]
    _g.CreateCompatibleBitmap.restype = wintypes.HBITMAP
    _g.SelectObject.argtypes = [wintypes.HDC, wintypes.HGDIOBJ]
    _g.SelectObject.restype = wintypes.HGDIOBJ
    _g.GetDIBits.argtypes = [wintypes.HDC, wintypes.HBITMAP, wintypes.UINT, wintypes.UINT, ctypes.c_void_p, ctypes.c_void_p, wintypes.UINT]
    _g.DeleteObject.argtypes = [wintypes.HGDIOBJ]
    _g.DeleteDC.argtypes = [wintypes.HDC]

SWP_NOSIZE, SWP_NOZORDER, SWP_NOACTIVATE = 0x0001, 0x0004, 0x0010
SM_XVIRTUALSCREEN, SM_YVIRTUALSCREEN = 76, 77
SM_CXSCREEN, SM_CYSCREEN = 0, 1  # o tamanho da tela principal
HWND_TOP = 0
GW_OWNER = 4
PW_RENDERFULLCONTENT = 2
SW_SHOWMINNOACTIVE = 7  # minimizada, sem ativar (a janela que o usuário usa continua na frente)


def modo() -> str:
    """JD2: "centro" (o padrão: no meio da tela principal, sem roubar o foco), "minimizada" (PS_JANELA_MODO=minimizada:
    na barra de tarefas, o JD1) ou "fora" (PS_JANELA_MODO=fora: fora das telas)."""
    m = os.environ.get("PS_JANELA_MODO", "").strip().lower()
    return m if m in ("fora", "minimizada") else "centro"


def _minimizar(h) -> None:
    """Minimiza a janela sem ativar: ela fica na barra de tarefas e volta ao lugar dela com um clique."""
    _u.ShowWindow(h, SW_SHOWMINNOACTIVE)


def _centrar(h) -> None:
    """JD2: leva a janela para o centro da tela principal, por cima das outras, sem ativar nem mudar o tamanho."""
    r = wintypes.RECT()
    _u.GetWindowRect(h, ctypes.byref(r))
    largura, altura = max(1, r.right - r.left), max(1, r.bottom - r.top)
    x = max(0, (_u.GetSystemMetrics(SM_CXSCREEN) - largura) // 2)
    y = max(0, (_u.GetSystemMetrics(SM_CYSCREEN) - altura) // 2)
    _u.SetWindowPos(h, HWND_TOP, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE)


def ligado() -> bool:
    """Esconder as janelas? (não com PS_JANELA_VISIVEL=1, nem fora do Windows)"""
    return _WIN and os.environ.get("PS_JANELA_VISIVEL", "") not in ("1", "sim", "true")


def _janelas(pid: int) -> list:
    """As janelas de cima (sem dono) e visíveis do processo."""
    achadas = []

    def cada(h, _):
        p = wintypes.DWORD()
        _u.GetWindowThreadProcessId(h, ctypes.byref(p))
        if p.value == pid and _u.IsWindowVisible(h) and not _u.GetWindow(h, GW_OWNER):
            achadas.append(h)
        return True

    _u.EnumWindows(_ENUM(cada), 0)
    return achadas


def _fora(h) -> None:
    """Leva a janela para a esquerda de todas as telas, sem ativar nem mudar o tamanho."""
    r = wintypes.RECT()
    _u.GetWindowRect(h, ctypes.byref(r))
    largura = max(1, r.right - r.left)
    x = _u.GetSystemMetrics(SM_XVIRTUALSCREEN) - largura - 64
    _u.SetWindowPos(h, None, x, _u.GetSystemMetrics(SM_YVIRTUALSCREEN), 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE)


class Fundo:
    """Enquanto o processo vive, cada janela dele que aparecer é minimizada sem foco (ou vai para fora das telas, com
    PS_JANELA_MODO=fora) e o foco volta para a janela que estava na frente. Uso: f = Fundo(proc.pid) logo depois do Popen;
    f.parar() no fim (ou quando o processo acabar)."""

    def __init__(self, proc):
        """proc: o Popen do emulador (ou só o pid); o vigia para sozinho quando o processo acaba."""
        self.proc = proc if hasattr(proc, "poll") else None
        self.pid = proc.pid if hasattr(proc, "pid") else int(proc)
        self.movidas: set[int] = set()
        self._parar = threading.Event()
        self._antes = _u.GetForegroundWindow() if ligado() else None
        self._fio = None
        if ligado():
            self._fio = threading.Thread(target=self._vigiar, daemon=True)
            self._fio.start()

    def _vigiar(self) -> None:
        while not self._parar.is_set():
            if self.proc is not None and self.proc.poll() is not None:
                return
            try:
                for h in _janelas(self.pid):
                    if h not in self.movidas:
                        # só a primeira vez: depois o usuário pode abrir a janela e ela fica aberta
                        m = modo()
                        if m == "fora":
                            _fora(h)
                        elif m == "minimizada":
                            _minimizar(h)
                        else:
                            _centrar(h)
                        self.movidas.add(h)
                        # a janela nova pegou o foco: devolve para a que o usuário usava (o Windows pode negar; tudo bem)
                        if self._antes and _u.GetForegroundWindow() == h:
                            _u.SetForegroundWindow(self._antes)
            except OSError:
                pass
            self._parar.wait(0.15)

    def parar(self) -> None:
        self._parar.set()


def _png(caminho: Path, largura: int, altura: int, rgb: bytes) -> None:
    def bloco(tipo: bytes, dados: bytes) -> bytes:
        return struct.pack(">I", len(dados)) + tipo + dados + struct.pack(">I", zlib.crc32(tipo + dados) & 0xFFFFFFFF)
    linhas = b"".join(b"\x00" + rgb[y * largura * 3:(y + 1) * largura * 3] for y in range(altura))
    caminho.parent.mkdir(parents=True, exist_ok=True)
    caminho.write_bytes(b"\x89PNG\r\n\x1a\n" + bloco(b"IHDR", struct.pack(">IIBBBBB", largura, altura, 8, 2, 0, 0, 0)) +
                        bloco(b"IDAT", zlib.compress(linhas, 6)) + bloco(b"IEND", b""))


def foto(pid: int, caminho: Path) -> Path | None:
    """A foto da janela do emulador (mesmo fora da tela), em PNG. None se o processo não tem janela."""
    if not _WIN:
        return None
    js = _janelas(pid)
    if not js:
        return None
    h = js[0]
    r = wintypes.RECT()
    _u.GetWindowRect(h, ctypes.byref(r))
    w, a = r.right - r.left, r.bottom - r.top
    if w <= 0 or a <= 0:
        return None
    tela = _u.GetDC(None)
    dc = _g.CreateCompatibleDC(tela)
    bmp = _g.CreateCompatibleBitmap(tela, w, a)
    velho = _g.SelectObject(dc, bmp)
    try:
        if not _u.PrintWindow(h, dc, PW_RENDERFULLCONTENT):
            return None
        # BITMAPINFOHEADER de 32 bits, de cima para baixo (altura negativa)
        bih = struct.pack("<IiiHHIIiiII", 40, w, -a, 1, 32, 0, 0, 0, 0, 0, 0)
        info = ctypes.create_string_buffer(bih + b"\x00" * 12)
        buf = ctypes.create_string_buffer(w * a * 4)
        if not _g.GetDIBits(dc, bmp, 0, a, buf, info, 0):
            return None
        bgra = buf.raw
        rgb = bytearray(w * a * 3)
        rgb[0::3], rgb[1::3], rgb[2::3] = bgra[2::4], bgra[1::4], bgra[0::4]
        _png(Path(caminho), w, a, bytes(rgb))
        return Path(caminho)
    finally:
        _g.SelectObject(dc, velho)
        _g.DeleteObject(bmp)
        _g.DeleteDC(dc)
        _u.ReleaseDC(None, tela)


if __name__ == "__main__":
    # a prova à mão: abre o Bloco de Notas, leva a janela para fora, tira a foto e fecha
    import subprocess
    p = subprocess.Popen(["notepad.exe"])
    f = Fundo(p)
    time.sleep(2.0)
    print("janelas levadas para fora:", len(f.movidas))
    print("foto:", foto(p.pid, Path(os.environ.get("TEMP", ".")) / "janela_fundo_prova.png"))
    f.parar()
    p.terminate()
