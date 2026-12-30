"""Gráfico do custo por quadro de uma partida repetida (ideia do vblank-chart do PSoXide; código próprio).

Lê as linhas `PS1ENGINE:VBL quadro vsyncs cpu gpu sala jogador inimigos barra` que o build de repetição (PS1_REPLAY)
imprime e gera um HTML único (SVG embutido, sem bibliotecas): barras empilhadas por parte do quadro (sala, jogador,
inimigos, barra e o resto da CPU), a GPU como linha, os limites de 1 VSync (263 linhas: 60 quadros/s) e 2 VSyncs
(526: 30 quadros/s), e um resumo (média, p50, p95, máximo, quadros acima de cada limite).

Uso: python vblank_chart.py saida_do_emulador.txt grafico.html
"""
from __future__ import annotations

import html
import re
import sys
from pathlib import Path

LINES_PER_VSYNC = 263
VBL = re.compile(r"PS1ENGINE:VBL (\d+) (\d+) (\d+) (\d+) (\d+) (\d+) (\d+) (\d+)(?: (\d+))?")  # P2: + o id da sala
PARTS = [("sala", "#89b4fa"), ("jogador", "#a6e3a1"), ("inimigos", "#f38ba8"), ("barra", "#f9e2af"), ("resto", "#7f849c")]


def parse(lines: list[str]) -> list[dict]:
    rows = []
    for l in lines:
        m = VBL.search(l)
        if not m:
            continue
        f, vbl, cpu, gpu, room, player, enemies, hud = (int(x) for x in m.groups()[:8])
        rest = max(0, cpu - room - player - enemies - hud)
        rows.append({"quadro": f, "vsyncs": vbl, "cpu": cpu, "gpu": gpu, "sala": room, "jogador": player,
                     "inimigos": enemies, "barra": hud, "resto": rest, "sala_id": int(m.group(9)) if m.group(9) else 0})
    return rows


def por_sala(rows: list[dict]) -> dict[int, dict]:
    """P2: o custo por sala da partida (o maior de CPU e GPU de cada quadro, como o quadro custa): os quadros, o p95 e o
    pior. Os quadros de troca de sala (mais de 4 VSyncs: o carregamento) ficam de fora."""
    salas: dict[int, list[int]] = {}
    for r in rows:
        if r["vsyncs"] > 4:
            continue
        salas.setdefault(r.get("sala_id", 0), []).append(max(r["cpu"], r["gpu"]))
    return {s: {"quadros": len(v), "p95": percentile(v, 95), "pior": max(v)} for s, v in sorted(salas.items())}


def percentile(values: list[int], p: float) -> int:
    if not values:
        return 0
    s = sorted(values)
    return s[min(len(s) - 1, int(round(p / 100 * (len(s) - 1))))]


def summary(rows: list[dict]) -> dict:
    cpu = [r["cpu"] for r in rows]
    n = len(cpu)
    return {
        "quadros": n,
        "media": round(sum(cpu) / n) if n else 0,
        "p50": percentile(cpu, 50),
        "p95": percentile(cpu, 95),
        "maximo": max(cpu) if cpu else 0,
        "acima_1_vsync": sum(1 for c in cpu if c > LINES_PER_VSYNC),
        "acima_2_vsyncs": sum(1 for c in cpu if c > 2 * LINES_PER_VSYNC),
        "fora_da_escala": sum(1 for c in cpu if c > 4 * LINES_PER_VSYNC),
    }


def render(rows: list[dict], title: str = "Custo por quadro") -> str:
    s = summary(rows)
    w_bar = 3
    width = max(400, len(rows) * w_bar + 60)
    # a escala para em 4 VSyncs: um quadro de carregamento ou de autoteste (milhares de linhas) não achata o resto;
    # o que passa disso aparece cortado, com uma marca vermelha e o valor de verdade ao passar o mouse
    cap = 4 * LINES_PER_VSYNC
    top = min(cap, max([2 * LINES_PER_VSYNC + 40] + [r["cpu"] for r in rows] + [r["gpu"] for r in rows]))
    height = 320
    k = (height - 30) / top

    def y(v: float) -> float:
        return height - 20 - v * k

    parts = []
    for i, r in enumerate(rows):
        x = 50 + i * w_bar
        base = 0
        if r["cpu"] > top:
            parts.append(f'<rect x="{x}" y="{y(top):.1f}" width="{w_bar - 0.5}" height="4" fill="#ff0000">'
                         f'<title>quadro {r["quadro"]}: {r["cpu"]} linhas de CPU (fora da escala)</title></rect>')
        for name, color in PARTS:
            v = min(r[name], max(0, top - base))
            if v <= 0:
                continue
            parts.append(f'<rect x="{x}" y="{y(base + v):.1f}" width="{w_bar - 0.5}" height="{v * k:.1f}" fill="{color}">'
                         f'<title>quadro {r["quadro"]}: {name} {v} linhas (CPU {r["cpu"]}, GPU {r["gpu"]}, {r["vsyncs"]} VSync)</title></rect>')
            base += v
    gpu_pts = " ".join(f"{50 + i * w_bar + w_bar / 2:.1f},{y(min(r['gpu'], top)):.1f}" for i, r in enumerate(rows))
    lines = []
    for v, label in ((LINES_PER_VSYNC, "1 VSync (60 q/s)"), (2 * LINES_PER_VSYNC, "2 VSyncs (30 q/s)")):
        lines.append(f'<line x1="50" x2="{width - 10}" y1="{y(v):.1f}" y2="{y(v):.1f}" stroke="#cdd6f4" stroke-dasharray="4 3"/>'
                     f'<text x="52" y="{y(v) - 3:.1f}" font-size="10" fill="#cdd6f4">{label}: {v} linhas</text>')
    legend = " ".join(f'<span style="color:{c}">■</span> {n}' for n, c in PARTS) + ' <span style="color:#fab387">—</span> GPU'
    table = "".join(f"<tr><td>{html.escape(k2)}</td><td>{v}</td></tr>" for k2, v in s.items())
    return f"""<!doctype html><html lang="pt-BR"><head><meta charset="utf-8"><title>{html.escape(title)}</title>
<style>body{{background:#1e1e2e;color:#cdd6f4;font-family:sans-serif;margin:16px}}table{{border-collapse:collapse}}
td{{border:1px solid #45475a;padding:2px 8px}}svg{{background:#11111b;max-width:100%;height:auto}}</style></head><body>
<h2>{html.escape(title)}</h2><p>{legend}</p>
<svg viewBox="0 0 {width} {height}" width="{width}" height="{height}">{''.join(lines)}{''.join(parts)}
<polyline points="{gpu_pts}" fill="none" stroke="#fab387" stroke-width="1"/></svg>
<h3>Resumo (linhas de CPU por quadro; 263 = um VSync)</h3><table>{table}</table></body></html>"""


def main(argv: list[str]) -> int:
    if len(argv) != 3:
        print(__doc__)
        return 2
    rows = parse(Path(argv[1]).read_text(encoding="utf-8", errors="replace").splitlines())
    if not rows:
        print("nenhuma linha PS1ENGINE:VBL (a saída é de um build de repetição, PS1_REPLAY?)")
        return 1
    Path(argv[2]).write_text(render(rows), encoding="utf-8")
    s = summary(rows)
    print(f"{s['quadros']} quadros; CPU média {s['media']}, p95 {s['p95']}, máx {s['maximo']} linhas; "
          f"{s['acima_1_vsync']} acima de 1 VSync, {s['acima_2_vsyncs']} acima de 2")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
