"""MV8 (28/11/2026): o simulador do mundo que se mexe no PC. Compila o transito.c do PS2 com o tests/host_c/sim_transito.c
no gcc do WSL (com o ASan e o UBSan) e roda 10 minutos de jogo na cidade de teste do Core (tests/host_c/cidade_teste.rua, o
Ps2Malha.CidadeDeTeste, que o Ps2RuasTests confere) sem emulador, em segundos. Reprova a batida entre IAs e o cruzamento
travado (um carro parado 60 s). Os pedestres entram com o MV5.

Uso: python tools/verify/sim_mundo.py [--minutos N]
"""
import argparse
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def wsl(p: Path) -> str:
    s = str(p.resolve()).replace("\\", "/")
    return "/mnt/" + s[0].lower() + s[2:]


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--minutos", type=int, default=10)
    a = ap.parse_args()
    src = ROOT / "engines" / "ps2" / "modelo3d" / "src"
    host = ROOT / "tests" / "host_c"
    cmd = (f'gcc -std=gnu11 -O1 -g -Wall -Wextra -fsanitize=address,undefined -I"{wsl(src)}" "{wsl(src / "transito.c")}" '
           f'"{wsl(host / "sim_transito.c")}" -lm -o /tmp/sim_mundo && /tmp/sim_mundo "{wsl(host / "cidade_teste.rua")}" '
           f'{a.minutos * 3600}')
    r = subprocess.run(["wsl", "-e", "sh", "-c", cmd], capture_output=True, text=True, encoding="utf-8", errors="replace")
    linhas = (r.stdout + r.stderr).strip().splitlines()
    for linha in linhas[-12:]:
        print(linha)
    print("SIM_MUNDO:", "PASS" if r.returncode == 0 else f"FAIL (rc={r.returncode})")
    return r.returncode


if __name__ == "__main__":
    sys.exit(main())
