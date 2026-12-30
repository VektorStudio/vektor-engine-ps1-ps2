"""Gera a música de teste do modelo3d de PS2 (feita aqui, sem material de terceiros):
- musica_teste.sf2: um SoundFont 2 mínimo com 1 preset (programa 0, banco 0) -> 1 instrumento -> 1 zona com um ciclo de
  seno em laço (64 amostras a 28160 Hz = lá 440, nota-raiz 69);
- musica_teste.mid: MIDI tipo 0, 480 tiques por batida, 120 BPM: dó 60 por 0,5 s e dó 72 por 0,5 s (1 s no total).
Uso: python tools/ps2_musica/gera_teste.py <pasta de saída>
"""
import math, struct, sys
from pathlib import Path


def pedaco(id_, dados):
    return id_.encode() + struct.pack("<I", len(dados)) + dados + (b"\0" if len(dados) & 1 else b"")


def lista(tipo, *filhos):
    corpo = tipo.encode() + b"".join(filhos)
    return b"LIST" + struct.pack("<I", len(corpo)) + corpo


def nome20(s):
    return s.encode()[:20].ljust(20, b"\0")


def sf2():
    seno = [int(16000 * math.sin(2 * math.pi * i / 64)) for i in range(64)] + [0] * 46  # 46 zeros depois, como pede o SF2
    smpl = struct.pack(f"<{len(seno)}h", *seno)
    info = lista("INFO", pedaco("ifil", struct.pack("<HH", 2, 1)), pedaco("isng", b"EMU8000\0"), pedaco("INAM", b"Teste PS2 Engine\0"))
    sdta = lista("sdta", pedaco("smpl", smpl))
    phdr = nome20("Seno") + struct.pack("<HHHIII", 0, 0, 0, 0, 0, 0) + nome20("EOP") + struct.pack("<HHHIII", 0, 0, 1, 0, 0, 0)
    pbag = struct.pack("<HH", 0, 0) + struct.pack("<HH", 1, 0)
    pmod = b"\0" * 10
    pgen = struct.pack("<Hh", 41, 0) + struct.pack("<Hh", 0, 0)                  # instrument 0
    inst = nome20("Seno") + struct.pack("<H", 0) + nome20("EOI") + struct.pack("<H", 1)
    ibag = struct.pack("<HH", 0, 0) + struct.pack("<HH", 3, 0)
    imod = b"\0" * 10
    igen = (struct.pack("<HBB", 43, 0, 127)                                       # keyRange 0..127
            + struct.pack("<Hh", 54, 1)                                           # sampleModes: laço
            + struct.pack("<Hh", 53, 0)                                           # sampleID 0 (o último)
            + struct.pack("<Hh", 0, 0))
    shdr = (nome20("Seno") + struct.pack("<IIIIIBbHH", 0, 64, 0, 64, 28160, 69, 0, 0, 1)
            + nome20("EOS") + struct.pack("<IIIIIBbHH", 0, 0, 0, 0, 0, 0, 0, 0, 0))
    pdta = lista("pdta", pedaco("phdr", phdr), pedaco("pbag", pbag), pedaco("pmod", pmod), pedaco("pgen", pgen),
                 pedaco("inst", inst), pedaco("ibag", ibag), pedaco("imod", imod), pedaco("igen", igen), pedaco("shdr", shdr))
    corpo = b"sfbk" + info + sdta + pdta
    return b"RIFF" + struct.pack("<I", len(corpo)) + corpo


def vlq(n):
    b = [n & 0x7F]
    n >>= 7
    while n:
        b.insert(0, 0x80 | (n & 0x7F))
        n >>= 7
    return bytes(b)


def midi():
    ev = (vlq(0) + b"\xFF\x51\x03\x07\xA1\x20"       # 500000 us por batida = 120 BPM
          + vlq(0) + b"\xC0\x00"                     # programa 0
          + vlq(0) + b"\x90\x3C\x64" + vlq(480) + b"\x80\x3C\x00"
          + vlq(0) + b"\x90\x48\x64" + vlq(480) + b"\x80\x48\x00"
          + vlq(0) + b"\xFF\x2F\x00")
    return b"MThd" + struct.pack(">IHHH", 6, 0, 1, 480) + b"MTrk" + struct.pack(">I", len(ev)) + ev


saida = Path(sys.argv[1])
saida.mkdir(parents=True, exist_ok=True)
(saida / "musica_teste.sf2").write_bytes(sf2())
(saida / "musica_teste.mid").write_bytes(midi())
print("ok", len(sf2()), len(midi()))
