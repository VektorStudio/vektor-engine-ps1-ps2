"""As travas dos emuladores (regra 33), pegas de verdade pelos gates (29/11/2026): o verify.py pega a do console antes do
gate que abre o DuckStation (ps1_gate_lock) ou o Play!/PCSX2 (ps2_gate_lock) e solta no fim, também no erro e no Ctrl+C.

- Pegar é o mkdir atômico da pasta %TEMP%\\<console>_gate_lock com o dono.txt (pid, sessão = a pasta de onde rodou, hora e
  gate). O %TEMP% é lido quando este módulo é importado, antes do verify.py trocar o TEMP pelo <TEMP_DIR>.
- Trava de um pid que já morreu é velha: avisa e assume. Trava sem pid (a de antes de 29/11) também é velha depois de 2 h.
- Trava de pid vivo: Ocupada, com a mensagem do dono; o verify.py sai na hora com o código RC_OCUPADA (sem laço de espera).
- Soltar só apaga a trava do próprio pid.
"""
from __future__ import annotations

import atexit
import os
import shutil
import sys
import tempfile
import time
from contextlib import contextmanager
from pathlib import Path

BASE = Path(os.environ.get("GATE_TRAVA_DIR") or os.environ.get("TEMP") or tempfile.gettempdir())
RC_OCUPADA = 75  # o EX_TEMPFAIL: ocupado agora, tente depois
SEM_PID_VELHA = 2 * 3600


class Ocupada(Exception):
    """A trava é de outro processo vivo."""


def pasta(qual: str) -> Path:
    return BASE / f"{qual}_gate_lock"


def ler_dono(qual: str) -> dict:
    """Os campos do dono.txt (pid, sessao, hora, gate); {} sem a trava; {'texto': ...} no formato antigo, sem pid."""
    f = pasta(qual) / "dono.txt"
    if not pasta(qual).exists():
        return {}
    if not f.exists():
        return {"texto": "(sem dono.txt)"}
    txt = f.read_text(encoding="utf-8", errors="replace")
    d = dict(l.split("=", 1) for l in txt.splitlines() if "=" in l)
    if "pid" not in d:
        d["texto"] = txt.strip()
    return d


def vivo(pid: int) -> bool:
    if pid <= 0:
        return False
    if sys.platform == "win32":
        import ctypes
        k = ctypes.windll.kernel32
        h = k.OpenProcess(0x1000, False, pid)  # PROCESS_QUERY_LIMITED_INFORMATION
        if not h:
            return False
        try:
            codigo = ctypes.c_ulong()
            return bool(k.GetExitCodeProcess(h, ctypes.byref(codigo))) and codigo.value == 259  # STILL_ACTIVE
        finally:
            k.CloseHandle(h)
    try:
        os.kill(pid, 0)
    except ProcessLookupError:
        return False
    except PermissionError:
        return True
    return True


def descrever(qual: str) -> str:
    """Uma linha: LIVRE, ou OCUPADA com o dono e se ele está vivo."""
    d = ler_dono(qual)
    if not d and not pasta(qual).exists():
        return f"{qual}: LIVRE"
    if "pid" not in d:
        return f"{qual}: OCUPADA por {d.get('texto', '?')} (sem pid: velha depois de 2 h)"
    pid = int(d["pid"]) if d["pid"].isdigit() else 0
    estado = "vivo" if vivo(pid) else "MORTO (trava velha: o próximo gate assume)"
    return f"{qual}: OCUPADA pelo pid {pid} ({estado}), gate {d.get('gate', '?')}, desde {d.get('hora', '?')}, sessão {d.get('sessao', '?')}"


def _velha(qual: str) -> bool:
    d = ler_dono(qual)
    if "pid" in d:
        return not vivo(int(d["pid"]) if d["pid"].isdigit() else 0)
    try:
        return time.time() - pasta(qual).stat().st_mtime > SEM_PID_VELHA
    except OSError:
        return True  # sumiu entre o mkdir e o stat: livre


def pegar(qual: str, gate: str = "") -> None:
    """Pega a trava ou levanta Ocupada. A velha (pid morto) é assumida com um aviso."""
    for tentativa in range(2):
        try:
            pasta(qual).mkdir(parents=False)
        except FileExistsError:
            if tentativa == 0 and _velha(qual):
                print(f"AVISO: a trava {qual} era velha ({descrever(qual)}); assumida", flush=True)
                shutil.rmtree(pasta(qual), ignore_errors=True)
                continue
            raise Ocupada(descrever(qual)) from None
        (pasta(qual) / "dono.txt").write_text(
            f"pid={os.getpid()}\nsessao={os.getcwd()}\nhora={time.strftime('%Y-%m-%d %H:%M:%S')}\ngate={gate}\n", encoding="utf-8")
        # DT-498: os filhos (o dotnet test do gate) herdam a pasta e o dono: o TravaEmulador do C# vê que a trava é do pai
        os.environ["GATE_TRAVA_DIR"] = str(BASE)
        os.environ[f"GATE_TRAVA_{qual.upper()}"] = str(os.getpid())
        atexit.register(soltar, qual)
        return
    raise Ocupada(descrever(qual))


def soltar(qual: str) -> None:
    """Solta a trava, se ela é deste processo."""
    d = ler_dono(qual)
    if d.get("pid") == str(os.getpid()):
        shutil.rmtree(pasta(qual), ignore_errors=True)
        os.environ.pop(f"GATE_TRAVA_{qual.upper()}", None)


@contextmanager
def trava(quais, gate: str = ""):
    """Pega as travas pedidas (na ordem; se a segunda está ocupada, solta a primeira) e solta todas no fim."""
    pegas: list[str] = []
    try:
        for q in quais:
            pegar(q, gate)
            pegas.append(q)
        yield
    finally:
        for q in reversed(pegas):
            soltar(q)
