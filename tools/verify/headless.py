"""H1 (11/11/2026): o gate headless. Sem emulador, em segundos: o `ps1cli simular` em cada jogo de PS1 de projects/ (os que
têm rooms.json): a prova do final (o softlock, H8) e o robô com a mesma conta da colisão do jogo numa grade de 0,5 m (o
andar, a queda para fora da sala, os inimigos, as interações e as portas). Reprova se algum jogo falhar."""
from __future__ import annotations

import sys
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def run_headless_check(a, Result, PASS, FAIL, SKIP):
    import verify as v  # noqa: E402
    dotnet = v.find_dotnet_with_sdk()
    cli = ROOT / "src" / "Ps1Engine.Cli" / "bin" / "Debug" / "net8.0" / "ps1cli.dll"
    if not dotnet or not cli.exists():
        return Result("headless", SKIP, "dotnet ou o ps1cli.dll ausente (rode verify.py dotnet antes)")
    # com --project <outro jogo>, só ele; no padrão (o jogo de referência), todos os jogos de PS1 com rooms.json
    escolhido = getattr(a, "project", None)
    nomes = [escolhido] if escolhido and escolhido != "MeuJogoPS1" else sorted(
        p.name for p in (ROOT / "projects").iterdir() if (p / "rooms.json").exists())
    linhas: list[str] = []
    ruins: list[str] = []
    t0 = time.time()
    for nome in nomes:
        r = v.run([dotnet, str(cli), "simular", str(ROOT / "projects" / nome)], timeout=600)
        saida = (r.stdout + r.stderr).splitlines()
        ok = r.returncode == 0 and any(l.startswith("[SIMULAR OK]") for l in saida)
        linhas.append(f"--- {nome}: {'OK' if ok else 'FALHOU'}")
        linhas.extend("  " + l for l in saida[-40:])
        if not ok:
            ruins.append(nome)
    tempo = time.time() - t0
    if ruins:
        return Result("headless", FAIL, f"{len(ruins)} de {len(nomes)} jogos falharam: {', '.join(ruins)} ({tempo:.1f} s)", linhas)
    return Result("headless", PASS, f"{len(nomes)} jogos: o final alcançável e o robô sem falhas ({tempo:.1f} s)", linhas)


if __name__ == "__main__":
    sys.exit(0)
