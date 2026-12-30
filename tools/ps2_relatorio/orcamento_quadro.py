"""AH2 (28/11/2026): a tabela de orçamento por quadro do PS2, tirada do registro de uma rodada (o build/ps2engine.log
que o gate `ps2` e o emulador já gravam). Nada é medido de novo: cada linha vem de um marcador da engine.

    python tools/ps2_relatorio/orcamento_quadro.py <ps2engine.log> [--md saida.md]

  EE por quadro:     CONTADORES (os ciclos da lógica antes do desenho) e LUAQUADRO (o quadro() do Lua), contra 16,7 ms;
  envios:            PACOTEPICO (o pacote de desenho do quadro) e VU1PICO (o lote da VU1), o pico contra o buffer;
  VRAM:              VRAMTEST (o que sobra dos 4 MB depois das telas e do Z);
  SPU2:              SPU2CHEIO (as vozes juntas e o topo dos sons contra os 2 MB);
  heap:              MEMMAPA (o heap inteiro), MEMETAPA (o heap depois de cada etapa) e MALLOCQUADRO (malloc no quadro).
O que o registro não traz fica "não medido".
"""
import argparse
import re
import sys

QUADRO_US = 1_000_000 / 60  # 16,7 ms: o quadro a 60 fps (regra 5)


def _ultimo(padrao, texto):
    ms = list(re.finditer(padrao, texto))
    return ms[-1] if ms else None


def tabela(texto):
    """As linhas (item, usado, limite, folga, fonte) do registro."""
    r = []

    def linha(item, usado, limite, folga, fonte):
        r.append((item, usado, limite, folga, fonte))

    m = _ultimo(r"CONTADORES no quadro (\d+): (\d+) ciclos do EE na logica do quadro \(antes do desenho\) \((\d+) us\)", texto)
    if m:
        us = int(m.group(3))
        linha("EE: a lógica do quadro", f"{us} us", f"{QUADRO_US:.0f} us", f"{100 - 100 * us / QUADRO_US:.0f}%", f"CONTADORES (quadro {m.group(1)})")
    else:
        linha("EE: a lógica do quadro", "não medido", f"{QUADRO_US:.0f} us", "—", "sem CONTADORES")
    m = _ultimo(r"LUAQUADRO OK quadro\(\) do Lua: media (\d+) us, pior (\d+) us em (\d+) quadros \(limite (\d+) us\)", texto)
    if m:
        linha("EE: o quadro() do Lua", f"média {m.group(1)} us, pior {m.group(2)} us", f"{m.group(4)} us",
              f"{100 - 100 * int(m.group(2)) / int(m.group(4)):.0f}%", f"LUAQUADRO ({m.group(3)} quadros)")
    m = re.findall(r"PACOTEPICO (\d+) de (\d+) qwords", texto)
    if m:
        pico, total = max(int(a) for a, _ in m), int(m[0][1])
        linha("Envio: o pacote de desenho do quadro", f"{pico} qwords ({pico * 16 // 1024} KB)", f"{total} qwords", f"{100 - 100 * pico / total:.1f}%", f"PACOTEPICO ({len(m)} picos)")
    m = _ultimo(r"VU1PICO (\d+) de (\d+) qwords \((\d+) KB de (\d+) KB, (\d+) lotes\)", texto)
    if m:
        linha("Envio: o lote da VU1", f"{m.group(1)} qwords em {m.group(5)} lotes", f"{m.group(2)} qwords", f"{100 - 100 * int(m.group(1)) / int(m.group(2)):.0f}%", "VU1PICO")
    m = _ultimo(r"VRAMTEST OK .*?livre a partir de (\d+) bytes de (\d+)", texto)
    if m:
        usado, total = int(m.group(1)), int(m.group(2))
        linha("VRAM (eDRAM do GS)", f"{usado // 1024} KB (telas e Z)", f"{total // 1024} KB", f"{(total - usado) // 1024} KB livres", "VRAMTEST")
    else:
        linha("VRAM (eDRAM do GS)", "não medido", "4096 KB", "—", "sem VRAMTEST")
    m = _ultimo(r"SPU2CHEIO OK (\d+) vozes .*?(\d+) som\(ns\) de 0x([0-9A-Fa-f]+) a 0x([0-9A-Fa-f]+)", texto)
    if m:
        b = int(m.group(4), 16) - int(m.group(3), 16)
        linha("SPU2", f"{m.group(1)} vozes juntas; {b // 1024} KB em {m.group(2)} sons", "48 vozes; 2048 KB", f"{(2 * 1024 * 1024 - b) // 1024} KB", "SPU2CHEIO")
    elif "SPU2CHEIO SKIP" in texto:
        linha("SPU2", "sem sons no SPU2", "48 vozes; 2048 KB", "—", "SPU2CHEIO SKIP")
    else:
        linha("SPU2", "não medido", "48 vozes; 2048 KB", "—", "sem SPU2CHEIO")
    m = _ultimo(r"MEMMAPA OK .*?o heap tem (\d+) KB.*?o maior bloco do malloc (\d+) KB", texto)
    if m:
        linha("Heap", f"maior bloco livre {m.group(2)} KB", f"{m.group(1)} KB", f"{100 * int(m.group(2)) / int(m.group(1)):.0f}% contíguo", "MEMMAPA")
    etapas = re.findall(r"MEMETAPA (\w+) heap (\d+) KB", texto)
    if etapas:
        linha("Heap por etapa", ", ".join(f"{e} {kb} KB" for e, kb in etapas[-5:]), "—", "—", "MEMETAPA")
    mq = re.findall(r"MALLOCQUADRO \w+ no quadro (\d+): (\d+) bytes", texto)
    linha("malloc no laço do quadro", f"{len(mq)} chamadas, {sum(int(b) for _, b in mq)} bytes" if mq else "0", "0 (regra 31)",
          "—" if mq else "ok", "MALLOCQUADRO")
    return r


_PONTO = re.compile(r"PERCURSO (\S+) (-?[\d.]+) (-?[\d.]+) ([\d.]+) ([\d.]+) ee (\d+) dma (\d+) vu1 (\d+) gs (\d+)(?: tex (\d+))?")
_TROCA = re.compile(r"PS2ENGINE:SALATROCA (\S+) (\d+) ms")  # HT2: o tempo da troca de sala (o EntrarSala do main.c)


def por_sala(texto):
    """HT2: a medida por mapa, das linhas do PERCURSO (cada ponto da teste/percurso.lua): por sala, os pontos, o FPS
    médio e o menor, o pior quadro e os maiores tempos do Doutor (us). A regra 5: 58 fps e 20 ms em cada ponto."""
    salas = {}
    for m in _PONTO.finditer(texto):
        s = salas.setdefault(m.group(1), {"pontos": 0, "fps": [], "pior": 0.0, "ee": 0, "dma": 0, "vu1": 0, "gs": 0, "tex": None})
        s["pontos"] += 1
        s["fps"].append(float(m.group(4)))
        s["pior"] = max(s["pior"], float(m.group(5)))
        for i, k in enumerate(("ee", "dma", "vu1", "gs")):
            s[k] = max(s[k], int(m.group(6 + i)))
        if m.group(10) is not None:  # HT5: as trocas de textura do quadro (o percurso novo)
            s["tex"] = max(s["tex"] or 0, int(m.group(10)))
    trocas = {}
    for m in _TROCA.finditer(texto):
        trocas[m.group(1)] = max(trocas.get(m.group(1), 0), int(m.group(2)))
    linhas = []
    for nome, s in salas.items():
        ok = min(s["fps"]) >= 58 and s["pior"] <= 20
        linhas.append((nome, s["pontos"], sum(s["fps"]) / len(s["fps"]), min(s["fps"]), s["pior"], s["ee"], s["dma"], s["vu1"], s["gs"],
                       "ok" if ok else "REPROVA", s["tex"], trocas.get(nome)))
    return linhas


def markdown_salas(linhas):
    s = ("| Sala | Pontos | FPS médio | Menor FPS | Pior quadro | EE | DMA | VU1 | GS | Trocas de textura | Troca de sala | Regra 5 |\n"
         "|---|---|---|---|---|---|---|---|---|---|---|---|\n")
    return s + "".join(f"| {n} | {p} | {m:.1f} | {mn:.1f} | {pi:.1f} ms | {ee} us | {d} us | {v} us | {g} us | "
                       f"{'não medido' if tx is None else tx} | {'não medido' if tr is None else f'{tr} ms'} | {ok} |\n"
                       for n, p, m, mn, pi, ee, d, v, g, ok, tx, tr in linhas)


def markdown(linhas):
    s = "| Item | Usado | Limite | Folga | Fonte |\n|---|---|---|---|---|\n"
    return s + "".join(f"| {a} | {b} | {c} | {d} | {e} |\n" for a, b, c, d, e in linhas)


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("log")
    ap.add_argument("--md")
    a = ap.parse_args(argv)
    with open(a.log, encoding="utf-8", errors="replace") as f:
        texto = f.read()
    md = markdown(tabela(texto))
    salas = por_sala(texto)
    md += "\n" + (markdown_salas(salas) if salas else "Por sala: o registro não tem as linhas do PERCURSO (rode o gate com o percurso).\n")
    print(md)
    if a.md:
        with open(a.md, "w", encoding="utf-8", newline="\n") as f:
            f.write(md)
    return 0


if __name__ == "__main__":
    sys.exit(main())
