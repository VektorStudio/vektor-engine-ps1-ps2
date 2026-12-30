#!/usr/bin/env python3
"""
Roda um jogo já compilado no DuckStation e devolve o que ele escreveu no TTY (F12, T12.2: `ps1cli run`).

    python tools/verify/run_game.py <jogo.cue> [--seconds 60] [--until MARCADOR ...] [--shots PASTA] [--json]

Espera até os marcadores de --until aparecerem (padrão: o quadro 240 do jogo) ou o tempo acabar. Devolve:
  - ok: os marcadores apareceram, nenhum "timeout" do SDK, e o framebuffer tem desenho (mesmas regras do gate);
  - markers: cada autoteste "PS1ENGINE:<NOME> OK|FAIL|SKIP" com o resto da linha;
  - framebuffer: a sonda (pixels, desenhados, cores) e as imagens remontadas (FBDUMP) em --shots;
  - tty: as linhas relevantes (PS1ENGINE:, avisos e erros do emulador).
Reaproveita o boot_and_collect do tools/verify/emulator.py (o mesmo do gate) e o find_duckstation do verify.py.
"""
from __future__ import annotations

import argparse
import json
import re
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))

import emulator  # noqa: E402
import verify  # noqa: E402


def parse_markers(lines: list[str]) -> dict[str, dict[str, str]]:
    out: dict[str, dict[str, str]] = {}
    for line in lines:
        m = re.search(r"PS1ENGINE:([A-Z0-9_]+) (OK|FAIL|SKIP)\b ?(.*)", line)
        if m:
            name, status, rest = m.group(1), m.group(2), m.group(3).strip()
            # FAIL vence (um teste que falha uma vez falhou)
            if name not in out or status == "FAIL":
                out[name] = {"status": status, "detail": rest}
    return out


def main(argv: list[str]) -> int:
    ap = argparse.ArgumentParser(description="Roda o jogo no DuckStation e lê o TTY.")
    ap.add_argument("cue")
    ap.add_argument("--seconds", type=int, default=60)
    ap.add_argument("--until", nargs="*", default=["PS1ENGINE:FRAME 240"])
    ap.add_argument("--shots", default="")
    ap.add_argument("--json", action="store_true")
    ap.add_argument("--bios-completa", action="store_true", help="boot pela BIOS inteira, sem o -fastboot (DT-480)")
    a = ap.parse_args(argv)
    cue = Path(a.cue).resolve()
    result: dict = {"cue": str(cue), "ok": False, "reason": "", "markers": {}, "framebuffer": {}, "images": [], "tty": []}
    emu = verify.find_duckstation()
    ok_settings, why = emulator._settings_ok()
    if not cue.exists():
        result["reason"] = f"{cue} não existe: compile antes (ps1cli build)"
    elif emu is None:
        result["reason"] = "DuckStation não encontrado (instale ou defina PS1_DUCKSTATION)"
    elif not ok_settings:
        result["reason"] = why
    else:
        passed, lines, reason = emulator.boot_and_collect(emu, cue, a.seconds, a.until, fastboot=not a.bios_completa)
        result["ok"], result["reason"] = passed, reason
        result["markers"] = parse_markers(lines)
        probe = [l for l in lines if "FB_PROBE" in l]
        if probe:
            m = re.search(r"pixels=(\d+) desenhados=(\d+)", probe[-1])
            if m:
                result["framebuffer"] = {"pixels": int(m.group(1)), "drawn": int(m.group(2)),
                                         "colors": len(re.findall(r"FB_COLOR bgr555", "\n".join(lines)))}
        if a.shots:
            result["images"] = [str(p) for p in emulator.save_fbdump(lines, Path(a.shots))]
        result["tty"] = [l for l in lines if "FBDUMP" not in l and "HUDDUMP" not in l and "POINTSHOT" not in l]
    if a.json:
        print(json.dumps(result, ensure_ascii=False, indent=2))
    else:
        print(("[RODOU] " if result["ok"] else "[FALHOU] ") + (result["reason"] or str(cue)))
        for name, v in sorted(result["markers"].items()):
            print(f"  {v['status']:4} {name} {v['detail'][:100]}")
    return 0 if result["ok"] else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
