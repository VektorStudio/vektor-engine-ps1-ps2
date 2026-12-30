"""HT2 (28/11/2026): a tabela por mapa (docs/ps2/HL2_PLANO_DE_TESTES.md): de um registro da engine do PS2, por sala, o FPS
médio e o pior quadro (as linhas PERCURSO), a RAM e a VRAM da sala e a RAM livre (as linhas SALA e PACOTESALA), o tempo
de cada troca para a sala (as linhas TROCA do tools/verify/dados_ht/troca.lua) e o pico da cadeia da VU1 (VU1PICO).

  python tools/verify/tabela_mapa.py <registro> [--md saida.md] [--orcamento]

AH2: --orcamento dá o orçamento por quadro (o EE, o DMA, a VU1 e o GS, o pior quadro, o pacote de DMA, a VRAM, o SPU2 e
o heap) contra o que o hardware tem, de uma rodada de qualquer gate.

O registro pode ter o prefixo PS2ENGINE: (o do PCSX2 e do Play!) ou não. O gate que roda o mapa (o hl2) chama tabela().
"""
from __future__ import annotations

import argparse
import re
import sys
from dataclasses import dataclass, field
from pathlib import Path

RX_PERCURSO = re.compile(r"LUA PERCURSO (\S+) [-\d.]+ [-\d.]+ ([\d.]+) ([\d.]+)(?: ee (\d+) dma (\d+) vu1 (\d+) gs (\d+))?")
RX_SALA = re.compile(r"^SALA (\S+) .*?(\d+) KB de RAM e (\d+) KB de VRAM da sala.*heap livre (\d+) KB")
RX_PACOTE = re.compile(r"^PACOTESALA (OK|FAIL) sala (\S+?):.*RAM (\d+) de (\d+) KB \(pico (\d+)\)")
RX_TROCA = re.compile(r"LUA TROCA (\S+) -> (\S+) ([\d.]+) ms")


@dataclass
class Sala:
    nome: str
    fps: list[float] = field(default_factory=list)
    pior: float = 0.0
    ee: int = 0
    dma: int = 0
    vu1: int = 0
    gs: int = 0
    ram_kb: int | None = None
    vram_kb: int | None = None
    heap_livre: list[int] = field(default_factory=list)
    pacote: str | None = None
    trocas: list[float] = field(default_factory=list)


def ler(linhas: list[str]) -> tuple[dict[str, Sala], str | None]:
    salas: dict[str, Sala] = {}
    vu1 = None

    def s(nome: str) -> Sala:
        return salas.setdefault(nome, Sala(nome))

    for bruta in linhas:
        i = bruta.find("PS2ENGINE:")
        l = bruta[i + len("PS2ENGINE:"):] if i >= 0 else bruta
        l = l.strip()
        if m := RX_PERCURSO.search(l):
            x = s(m[1])
            x.fps.append(float(m[2]))
            x.pior = max(x.pior, float(m[3]))
            if m[4]:
                x.ee, x.dma, x.vu1, x.gs = (max(a, int(b)) for a, b in zip((x.ee, x.dma, x.vu1, x.gs), m.groups()[3:]))
        elif m := RX_SALA.search(l):
            x = s(m[1])
            x.ram_kb, x.vram_kb = int(m[2]), int(m[3])
            x.heap_livre.append(int(m[4]))
        elif m := RX_PACOTE.search(l):
            s(m[2]).pacote = f"{m[1]} RAM {m[3]} de {m[4]} KB (pico {m[5]})"
        elif m := RX_TROCA.search(l):
            s(m[2]).trocas.append(float(m[3]))
        elif l.startswith("VU1PICO"):
            vu1 = l
    return salas, vu1


def tabela(linhas: list[str]) -> str:
    salas, vu1 = ler(linhas)
    out = ["| Sala | FPS médio | Pior quadro | EE pior | RAM da sala | VRAM da sala | RAM livre (menor) | Troca para a sala (média / pior) | Pacote |",
           "|---|---|---|---|---|---|---|---|---|"]
    for x in salas.values():
        fps = f"{sum(x.fps) / len(x.fps):.1f}" if x.fps else "não medido"
        pior = f"{x.pior:.1f} ms" if x.fps else "não medido"
        ee = f"{x.ee} us" if x.fps else "não medido"
        ram = f"{x.ram_kb} KB" if x.ram_kb is not None else "não medido"
        vram = f"{x.vram_kb} KB" if x.vram_kb is not None else "não medido"
        livre = f"{min(x.heap_livre)} KB" if x.heap_livre else "não medido"
        troca = f"{sum(x.trocas) / len(x.trocas):.0f} / {max(x.trocas):.0f} ms ({len(x.trocas)}x)" if x.trocas else "não medido"
        out.append(f"| {x.nome} | {fps} | {pior} | {ee} | {ram} | {vram} | {livre} | {troca} | {x.pacote or '—'} |")
    out.append("")
    out.append(f"O pico da cadeia da VU1: {vu1 or 'não medido'}")
    return "\n".join(out)


# AH2 (28/11/2026): o orçamento por quadro de uma rodada de gate (o ps2, o hl2, o HT1): o que foi gasto contra o que o
# hardware tem (o quadro de 60 Hz, os 32 MB do EE, os 4 MB da VRAM e os 2 MB da RAM do SPU2)
QUADRO_US, EE_KB, VRAM_KB, SPU2_KB = 16667, 32 * 1024, 4 * 1024, 2 * 1024
RX_DOUTOR = re.compile(r"DOUTORTEMPO OK .*?EE (\d+), DMA (\d+), VU1 (\d+), GS (\d+)")
RX_PICO = re.compile(r"^(PACOTEPICO|VU1PICO) (\d+) de (\d+) qwords \((\d+) KB de (\d+) KB")
RX_VRAM = re.compile(r"^(TEXTEST|TEXTOLOAD) OK .*?\((?:\d+x\d+, )?(\d+) bytes")
RX_ANEL = re.compile(r"^TEXTEST OK .*?(\d+) pelo anel")
RX_SPU2 = re.compile(r"^SOMLOAD OK .*?na RAM do SPU2 \((\d+) bytes\)")
RX_MEMPICO = re.compile(r"^MEMPICO o heap do newlib chegou a (\d+) KB")


def orcamento(linhas: list[str]) -> str:
    salas, _ = ler(linhas)
    tempos = [0, 0, 0, 0]
    picos: dict[str, tuple[int, int]] = {}
    vram = spu2 = anel = mem = None
    for bruta in linhas:
        i = bruta.find("PS2ENGINE:")
        l = bruta[i + len("PS2ENGINE:"):] if i >= 0 else bruta
        if m := RX_DOUTOR.search(l):
            tempos = [max(a, int(b)) for a, b in zip(tempos, m.groups())]
        elif m := RX_PICO.match(l):
            kb, de = int(m.group(4)), int(m.group(5))
            if kb >= picos.get(m.group(1), (-1, 0))[0]:
                picos[m.group(1)] = (kb, de)
        elif m := RX_VRAM.match(l):
            vram = (vram or 0) + int(m.group(2))
            if a := RX_ANEL.match(l):
                anel = int(a.group(1))
        elif m := RX_SPU2.match(l):
            spu2 = max(spu2 or 0, int(m.group(1)))
        elif m := RX_MEMPICO.match(l):
            mem = max(mem or 0, int(m.group(1)))
    for s in salas.values():
        tempos = [max(a, b) for a, b in zip(tempos, (s.ee, s.dma, s.vu1, s.gs))]
    piores = [s.pior for s in salas.values() if s.fps]
    livres = [min(s.heap_livre) for s in salas.values() if s.heap_livre]

    def pct(v: float, de: float) -> str:
        return f"{100 * v / de:.0f}%"

    def us(k: int, nome: str) -> list[str]:
        v = tempos[k]
        return [f"| {nome} (o maior quadro medido) | {v} us | {QUADRO_US} us | {pct(v, QUADRO_US)} |" if v else
                f"| {nome} (o maior quadro medido) | não medido | {QUADRO_US} us | — |"]

    r = ["| O quê | Gasto | Orçamento | Usado |", "|---|---|---|---|"]
    r += us(0, "EE por quadro") + us(1, "DMA") + us(2, "VU1") + us(3, "GS")
    r.append(f"| O pior quadro do percurso | {max(piores):.1f} ms | 20 ms (G10) | {pct(max(piores), 20)} |" if piores else
             "| O pior quadro do percurso | não medido | 20 ms (G10) | — |")
    for k, nome in (("PACOTEPICO", "O pacote de DMA (pico)"), ("VU1PICO", "A cadeia da VU1 (pico)")):
        kb, de = picos.get(k, (None, None))
        r.append(f"| {nome} | {kb} KB | {de} KB | {pct(kb, de)} |" if kb is not None and de else f"| {nome} | não medido | — | — |")
    r.append(f"| Os envios à VRAM (texturas e fonte) | {vram // 1024} KB | {VRAM_KB} KB | {pct(vram / 1024, VRAM_KB)} |" if vram is not None
             else f"| Os envios à VRAM (texturas e fonte) | não medido | {VRAM_KB} KB | — |")
    r.append(f"| As texturas pelo anel por quadro | {anel} | — | — |" if anel is not None else "| As texturas pelo anel por quadro | não medido | — | — |")
    r.append(f"| A RAM do SPU2 (sons) | {spu2 // 1024} KB | {SPU2_KB} KB | {pct(spu2 / 1024, SPU2_KB)} |" if spu2 is not None
             else f"| A RAM do SPU2 (sons) | não medido | {SPU2_KB} KB | — |")
    r.append(f"| O heap do EE (pico do sbrk) | {mem} KB | {EE_KB} KB | {pct(mem, EE_KB)} |" if mem is not None
             else f"| O heap do EE (pico do sbrk) | não medido | {EE_KB} KB | — |")
    r.append(f"| A RAM livre na pior sala | {min(livres)} KB | 2048 KB ou mais (HT1) | — |" if livres
             else "| A RAM livre na pior sala | não medido | 2048 KB ou mais (HT1) | — |")
    return "\n".join(r)


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("registro", type=Path)
    ap.add_argument("--md", type=Path)
    ap.add_argument("--orcamento", action="store_true", help="AH2: o orçamento por quadro no lugar da tabela por mapa")
    o = ap.parse_args()
    linhas = o.registro.read_text(encoding="utf-8", errors="replace").splitlines()
    t = orcamento(linhas) if o.orcamento else tabela(linhas)
    if o.md:
        o.md.write_text(t + "\n", encoding="utf-8")
    print(t)
    return 0


if __name__ == "__main__":
    sys.exit(main())
