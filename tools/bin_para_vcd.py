#!/usr/bin/env python3
"""
tools/bin_para_vcd.py - Converte imagem PS1 (.bin/.cue) em .VCD para testar no PS2 via POPStarter / OPL.

Layout POPStarter (.VCD):
  * 0x000000..0x0003FF: tabela TOC Sub-Q (entradas de 10 bytes: A0, A1, A2, faixas 01..N em BCD + 150 frames pregap)
  * 0x000400: assinatura "kHn\\0"
  * 0x000408 e 0x00040C: contagem total de setores de 2352 bytes (uint32 little-endian)
  * 0x100000 em diante: payload bruto 2352 B/setor do .BIN
"""
from __future__ import annotations

import argparse
import re
import struct
import sys
from pathlib import Path

HEADER_BYTES = 0x100000
SECTOR_BYTES = 2352
PREGAP_FRAMES = 150


def to_bcd(v: int) -> int:
    v = max(0, min(99, v))
    return ((v // 10) << 4) | (v % 10)


def frames_to_msf_bcd(frames: int) -> tuple[int, int, int]:
    m = frames // (75 * 60)
    rem = frames % (75 * 60)
    s = rem // 75
    f = rem % 75
    return to_bcd(m), to_bcd(s), to_bcd(f)


def parse_cue(cue_path: Path) -> tuple[Path, list[tuple[int, bool, int]]]:
    bin_path: Path | None = None
    tracks: list[tuple[int, bool, int]] = []
    cur_num = -1
    cur_mode2 = True
    cur_recorded = False
    for line in cue_path.read_text(encoding="utf-8", errors="replace").splitlines():
        mf = re.match(r'^\s*FILE\s+(?:"([^"]+)"|(\S+))\s+BINARY', line, re.I)
        if mf and bin_path is None:
            rel = mf.group(1) or mf.group(2)
            p = Path(rel)
            bin_path = p if p.is_absolute() else (cue_path.parent / p)
            continue
        mt = re.match(r'^\s*TRACK\s+(\d+)\s+(MODE2/2352|MODE1/2352|AUDIO)', line, re.I)
        if mt:
            cur_num = int(mt.group(1))
            cur_mode2 = mt.group(2).upper() != "AUDIO"
            cur_recorded = False
            continue
        mi = re.match(r'^\s*INDEX\s+01\s+(\d+):(\d+):(\d+)', line, re.I)
        if mi and cur_num > 0 and not cur_recorded:
            m, s, f = int(mi.group(1)), int(mi.group(2)), int(mi.group(3))
            tracks.append((cur_num, cur_mode2, ((m * 60) + s) * 75 + f))
            cur_recorded = True
    if bin_path is None or not bin_path.exists():
        raise FileNotFoundError(f".bin referenciado pelo .cue não encontrado: {bin_path}")
    if not tracks:
        tracks.append((1, True, 0))
    return bin_path, tracks


def build_header(tracks: list[tuple[int, bool, int]], total_sectors: int) -> bytearray:
    hdr = bytearray(HEADER_BYTES)

    def put_toc(slot: int, ctrl: int, point: int, pm: int, ps: int, pf: int) -> None:
        off = slot * 10
        if off + 10 <= 0x400:
            hdr[off : off + 10] = bytes([ctrl, 0x00, point, 0x00, 0x00, 0x00, 0x00, pm, ps, pf])

    num0, m2_0, _ = tracks[0]
    num_last, m2_last, _ = tracks[-1]
    c0 = 0x41 if m2_0 else 0x01
    cl = 0x41 if m2_last else 0x01
    put_toc(0, c0, 0xA0, to_bcd(num0), 0x20 if m2_0 else 0x00, 0x00)
    put_toc(1, cl, 0xA1, to_bcd(num_last), 0x00, 0x00)
    lm, ls, lf = frames_to_msf_bcd(total_sectors + PREGAP_FRAMES)
    put_toc(2, cl, 0xA2, lm, ls, lf)

    for idx, (num, m2, lba) in enumerate(tracks):
        tm, ts, tf = frames_to_msf_bcd(lba + PREGAP_FRAMES)
        put_toc(3 + idx, 0x41 if m2 else 0x01, to_bcd(num), tm, ts, tf)

    hdr[0x400:0x404] = b"kHn\x00"
    struct.pack_into("<I", hdr, 0x408, total_sectors)
    struct.pack_into("<I", hdr, 0x40C, total_sectors)
    return hdr


def convert(cue: Path, out_vcd: Path) -> int:
    bin_path, tracks = parse_cue(cue)
    size = bin_path.stat().st_size
    if size == 0 or size % SECTOR_BYTES != 0:
        raise ValueError(f"{bin_path} tem {size} bytes (não múltiplo de {SECTOR_BYTES})")
    sectors = size // SECTOR_BYTES
    hdr = build_header(tracks, sectors)
    out_vcd.parent.mkdir(parents=True, exist_ok=True)
    with out_vcd.open("wb") as dst, bin_path.open("rb") as src:
        dst.write(hdr)
        while True:
            chunk = src.read(65536)
            if not chunk:
                break
            dst.write(chunk)
    print(f"[bin_para_vcd] {out_vcd}: {sectors} setores ({len(tracks)} faixa(s)), {HEADER_BYTES + size} bytes")
    return 0


def main() -> int:
    ap = argparse.ArgumentParser(description="Converte .cue/.bin de PS1 para .VCD (POPStarter no PS2)")
    ap.add_argument("cue", type=Path, help="Caminho para o arquivo .cue")
    ap.add_argument("--out", type=Path, default=None, help="Caminho do .vcd de saída")
    args = ap.parse_args()
    out = args.out or args.cue.with_suffix(".VCD")
    return convert(args.cue, out)


if __name__ == "__main__":
    sys.exit(main())
