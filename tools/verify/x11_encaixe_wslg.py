"""A prova manual do encaixe do X11 (DT-85) num servidor X: o mesmo passo a passo do
src/Ps1Engine.Studio/Play/X11Windows.cs (achar a janela de outro processo pelo _NET_WM_PID, XReparentWindow para dentro
de uma janela "do Studio", mudar o tamanho, tirar de volta para a raiz com o processo vivo e encaixar de novo), com as
mesmas chamadas da libX11, em Python (o PC do projeto não tem o .NET dentro do Linux).

Rodado no WSLg (o Ubuntu do WSL do Windows tem um servidor X), sem nada para instalar:
    wsl -d Ubuntu -e python3 tools/verify/x11_encaixe_wslg.py
Não é gate: o gate dotnet roda o EncaixeX11Tests, que só prova o encaixe quando roda no Linux com DISPLAY.
"""
import sys

if len(sys.argv) > 1 and sys.argv[1] == "--janela":
    # o "jogo": uma janela X com o _NET_WM_PID deste processo (como o Qt do DuckStation grava)
    import ctypes, os, time
    x = ctypes.CDLL("libX11.so.6")
    x.XOpenDisplay.restype = ctypes.c_void_p
    x.XDefaultRootWindow.restype = ctypes.c_ulong; x.XDefaultRootWindow.argtypes = [ctypes.c_void_p]
    x.XCreateSimpleWindow.restype = ctypes.c_ulong
    x.XCreateSimpleWindow.argtypes = [ctypes.c_void_p, ctypes.c_ulong, ctypes.c_int, ctypes.c_int, ctypes.c_uint, ctypes.c_uint, ctypes.c_uint, ctypes.c_ulong, ctypes.c_ulong]
    x.XInternAtom.restype = ctypes.c_ulong; x.XInternAtom.argtypes = [ctypes.c_void_p, ctypes.c_char_p, ctypes.c_int]
    x.XChangeProperty.argtypes = [ctypes.c_void_p, ctypes.c_ulong, ctypes.c_ulong, ctypes.c_ulong, ctypes.c_int, ctypes.c_int, ctypes.c_void_p, ctypes.c_int]
    x.XMapWindow.argtypes = [ctypes.c_void_p, ctypes.c_ulong]; x.XSync.argtypes = [ctypes.c_void_p, ctypes.c_int]
    d = x.XOpenDisplay(None)
    w = x.XCreateSimpleWindow(d, x.XDefaultRootWindow(d), 0, 0, 400, 300, 0, 0, 0xFF0000)
    pid = ctypes.c_long(os.getpid())
    x.XChangeProperty(d, w, x.XInternAtom(d, b"_NET_WM_PID", 0), 6, 32, 0, ctypes.byref(pid), 1)
    x.XMapWindow(d, w); x.XSync(d, 0)
    print("JANELA", w, flush=True)
    time.sleep(60)
    sys.exit(0)


def provar():
    import ctypes, os, subprocess, sys, time
    x = ctypes.CDLL("libX11.so.6")
    V, UL, I, UI = ctypes.c_void_p, ctypes.c_ulong, ctypes.c_int, ctypes.c_uint
    x.XOpenDisplay.restype = V; x.XOpenDisplay.argtypes = [ctypes.c_char_p]
    x.XDefaultRootWindow.restype = UL; x.XDefaultRootWindow.argtypes = [V]
    x.XInternAtom.restype = UL; x.XInternAtom.argtypes = [V, ctypes.c_char_p, I]
    x.XQueryTree.argtypes = [V, UL, ctypes.POINTER(UL), ctypes.POINTER(UL), ctypes.POINTER(ctypes.POINTER(UL)), ctypes.POINTER(UI)]
    x.XGetWindowProperty.argtypes = [V, UL, UL, ctypes.c_long, ctypes.c_long, I, UL, ctypes.POINTER(UL), ctypes.POINTER(I), ctypes.POINTER(ctypes.c_ulong), ctypes.POINTER(ctypes.c_ulong), ctypes.POINTER(ctypes.c_void_p)]
    class Attr(ctypes.Structure):
        _fields_ = [("x", I), ("y", I), ("width", I), ("height", I), ("border_width", I), ("depth", I), ("visual", V), ("root", UL),
                    ("cls", I), ("bit_gravity", I), ("win_gravity", I), ("backing_store", I), ("backing_planes", UL), ("backing_pixel", UL),
                    ("save_under", I), ("colormap", UL), ("map_installed", I), ("map_state", I), ("all_event_masks", ctypes.c_long),
                    ("your_event_mask", ctypes.c_long), ("do_not_propagate_mask", ctypes.c_long), ("override_redirect", I), ("screen", V)]
    x.XGetWindowAttributes.argtypes = [V, UL, ctypes.POINTER(Attr)]
    for f in ("XReparentWindow",): getattr(x, f).argtypes = [V, UL, UL, I, I]
    x.XMoveResizeWindow.argtypes = [V, UL, I, I, UI, UI]
    x.XMapWindow.argtypes = x.XUnmapWindow.argtypes = [V, UL]
    x.XSync.argtypes = [V, I]
    x.XCreateSimpleWindow.restype = UL; x.XCreateSimpleWindow.argtypes = [V, UL, I, I, UI, UI, UI, UL, UL]
    HANDLER = ctypes.CFUNCTYPE(I, V, V)(lambda d, e: 0)
    x.XSetErrorHandler.argtypes = [V]; x.XSetErrorHandler(ctypes.cast(HANDLER, V))

    d = x.XOpenDisplay(None)
    root = x.XDefaultRootWindow(d)
    atom = x.XInternAtom(d, b"_NET_WM_PID", 1)

    def filhas(w):
        r, p, lst, n = UL(), UL(), ctypes.POINTER(UL)(), UI()
        if not x.XQueryTree(d, w, ctypes.byref(r), ctypes.byref(p), ctypes.byref(lst), ctypes.byref(n)): return [], 0
        return [lst[i] for i in range(n.value)], p.value

    def pid_de(w):
        t, fmt, n, after, data = UL(), I(), ctypes.c_ulong(), ctypes.c_ulong(), ctypes.c_void_p()
        if x.XGetWindowProperty(d, w, atom, 0, 1, 0, 0, ctypes.byref(t), ctypes.byref(fmt), ctypes.byref(n), ctypes.byref(after), ctypes.byref(data)) != 0: return -1
        return ctypes.cast(data, ctypes.POINTER(ctypes.c_long))[0] if fmt.value == 32 and n.value >= 1 and data else -1

    def achar(pid):
        melhor, area, fila = 0, 0, [root]
        while fila:
            w = fila.pop(0)
            for f in filhas(w)[0]:
                fila.append(f)
                a = Attr()
                if pid_de(f) == pid and x.XGetWindowAttributes(d, f, ctypes.byref(a)) and a.map_state == 2 and a.width * a.height > area:
                    melhor, area = f, a.width * a.height
        return melhor if area > 64 * 64 else 0

    def embed(child, parent, w, h):
        x.XUnmapWindow(d, child); x.XSync(d, 0)
        x.XReparentWindow(d, child, parent, 0, 0)
        x.XMoveResizeWindow(d, child, 0, 0, w, h)
        x.XMapWindow(d, child); x.XSync(d, 0)
        return filhas(child)[1] == parent

    jogo = subprocess.Popen([sys.executable, __file__, "--janela"], stdout=subprocess.PIPE, text=True)
    print("o 'jogo' (outro processo):", jogo.stdout.readline().strip(), "pid", jogo.pid)
    host = x.XCreateSimpleWindow(d, root, 0, 0, 660, 520, 0, 0, 0); x.XMapWindow(d, host); x.XSync(d, 0)
    t0 = time.time(); w = 0
    while not w and time.time() - t0 < 20:
        w = achar(jogo.pid); time.sleep(0.1)
    print("achada pelo _NET_WM_PID:", hex(w))
    print("encaixada (o pai é a janela do Studio):", embed(w, host, 640, 480))
    x.XMoveResizeWindow(d, w, 0, 0, 320, 240); x.XSync(d, 0)
    a = Attr(); x.XGetWindowAttributes(d, w, ctypes.byref(a)); print("tamanho depois do Resize:", a.width, a.height)
    x.XUnmapWindow(d, w); x.XReparentWindow(d, w, root, 0, 0); x.XSync(d, 0)
    print("desencaixada (o pai voltou à raiz):", filhas(w)[1] == root, "; o processo segue vivo:", jogo.poll() is None)
    print("encaixada de novo:", embed(w, host, 640, 480))
    jogo.kill()


provar()
