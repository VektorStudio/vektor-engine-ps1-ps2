"""Confere no leitor do PC o CD-R gravado da bancada do PS1 (DT-480, 14/11/2026).

O disco da bancada traz o PADRAO.BIN: cada setor diz o próprio número e termina com o CRC32 dele (tools/bancada/padrao.py),
então dá para conferir cada setor lido sem a imagem original. O script:

1. lê o começo do disco como o PS1 lê no boot (os setores 0 a 31 pelo volume: a área de sistema, o PVD e a raiz) e
   confere contra a imagem gravada (--imagem, o .bin), quando ela é dada;
2. lê o SYSTEM.CNF e o BANCADA.EXE (o que a BIOS carrega no boot) e confere o cabeçalho do EXE;
3. lê o PADRAO.BIN inteiro em blocos de 64 setores, confere cada setor (o número e o CRC) e mede o tempo de cada bloco:
   um bloco lento quer dizer que o leitor precisou reler (a marca gravada fraca ali), um setor errado quer dizer que nem
   relendo ele conseguiu.

    python -X utf8 tools/bancada/conferir_cdr.py E: --imagem D:/BANCADA_PS1_GRAVAR/bancada.bin

Leitor do PC lendo bem não prova que o PS1 lê: o laser do PC é mais forte. Mas leitor do PC com erro ou lento prova que
a gravação saiu fraca, e aí o PS1 não tem chance.
"""
from __future__ import annotations

import argparse
import os
import struct
import sys
import time
import zlib
from pathlib import Path

BLOCO = 64  # setores por leitura (128 KB)


def setor_ok(dados: bytes, indice: int) -> str:
    """'' = certo; senão o motivo."""
    if dados[:4] != b"PADR":
        return "sem a marca PADR"
    if struct.unpack_from("<I", dados, 4)[0] != indice:
        return "número trocado"
    if zlib.crc32(dados[:2044]) & 0xFFFFFFFF != struct.unpack_from("<I", dados, 2044)[0]:
        return "CRC errado"
    return ""


def dados_da_imagem(imagem: Path, lba: int, n: int) -> bytes:
    """Os 2048 bytes de dados de cada setor da imagem .bin (2352 bytes por setor, modo 2: dados a partir do byte 24)."""
    out = bytearray()
    with open(imagem, "rb") as f:
        for s in range(lba, lba + n):
            f.seek(s * 2352)
            b = f.read(2352)
            out += b[24:24 + 2048] if b[15] == 2 else b[16:16 + 2048]
    return bytes(out)


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("unidade", help="a letra do leitor, por exemplo E:")
    ap.add_argument("--imagem", type=Path, help="a imagem .bin que foi gravada (para conferir o começo do disco)")
    a = ap.parse_args()
    letra = a.unidade.rstrip(":\\/") + ":"
    raiz = Path(letra + "\\")
    prob: list[str] = []

    print(f"== Conferência do CD-R da bancada em {letra}")
    if not os.path.exists(str(raiz)):
        print(f"{letra} sem disco (ou o Windows ainda não leu o disco: espere a luz do leitor parar e rode de novo)")
        return 2
    # 1. o começo do disco, como o PS1 lê no boot
    try:
        t0 = time.perf_counter()
        with open(r"\\.\%s" % letra, "rb", buffering=0) as v:
            inicio = v.read(32 * 2048)
        print(f"começo do disco (setores 0-31): lido em {(time.perf_counter() - t0) * 1000:.0f} ms")
        if len(inicio) < 32 * 2048:
            prob.append(f"começo do disco: só {len(inicio)} bytes lidos")
        elif inicio[16 * 2048 + 1:16 * 2048 + 6] != b"CD001":
            prob.append("começo do disco: o setor 16 não tem o descritor do disco (CD001)")
        if a.imagem and len(inicio) == 32 * 2048:
            esperado = dados_da_imagem(a.imagem, 0, 32)
            difs = [s for s in range(32) if inicio[s * 2048:(s + 1) * 2048] != esperado[s * 2048:(s + 1) * 2048]]
            print(f"  contra a imagem: {32 - len(difs)} de 32 setores iguais" + (f" (diferentes: {difs})" if difs else ""))
            if difs:
                prob.append(f"começo do disco: setores diferentes da imagem: {difs}")
    except OSError as e:
        print(f"começo do disco: não deu para ler o volume direto ({e}); rode o terminal como administrador para esta parte")

    # 2. o que a BIOS carrega
    for nome in ("SYSTEM.CNF", "BANCADA.EXE"):
        p = raiz / nome
        try:
            t0 = time.perf_counter()
            b = p.read_bytes()
            ms = (time.perf_counter() - t0) * 1000
            extra = ""
            if nome == "BANCADA.EXE" and b[:8] != b"PS-X EXE":
                prob.append("BANCADA.EXE sem o cabeçalho PS-X EXE")
                extra = " SEM o cabeçalho PS-X EXE"
            if nome == "SYSTEM.CNF":
                extra = " | " + b.decode("ascii", "replace").replace("\r", "").replace("\n", " ").strip()
            print(f"{nome}: {len(b)} bytes em {ms:.0f} ms{extra}")
        except OSError as e:
            prob.append(f"{nome}: erro de leitura ({e})")
            print(f"{nome}: ERRO de leitura ({e})")

    # 3. o PADRAO.BIN inteiro
    p = raiz / "PADRAO.BIN"
    if not p.exists():
        prob.append("o disco não tem o PADRAO.BIN")
    else:
        total = p.stat().st_size // 2048
        print(f"PADRAO.BIN: {total} setores ({total * 2048 // (1024 * 1024)} MB), lendo em blocos de {BLOCO}...")
        errados: list[tuple[int, str]] = []
        ilegiveis = 0
        tempos: list[tuple[float, int]] = []
        t_ini = time.perf_counter()
        with open(p, "rb", buffering=0) as f:
            s = 0
            while s < total:
                n = min(BLOCO, total - s)
                t0 = time.perf_counter()
                try:
                    f.seek(s * 2048)
                    b = f.read(n * 2048)
                except OSError:
                    # o bloco não leu: tenta setor por setor para achar quais
                    b = bytearray()
                    for k in range(n):
                        try:
                            f.seek((s + k) * 2048)
                            b += f.read(2048)
                        except OSError:
                            b += bytes(2048)
                            ilegiveis += 1
                            errados.append((s + k, "ilegível"))
                    b = bytes(b)
                tempos.append((time.perf_counter() - t0, s))
                for k in range(n):
                    if any(e[0] == s + k for e in errados[-n:]):
                        continue
                    motivo = setor_ok(b[k * 2048:(k + 1) * 2048], s + k)
                    if motivo:
                        errados.append((s + k, motivo))
                s += n
                if (s // BLOCO) % 200 == 0:
                    pct = 100 * s // total
                    print(f"  {pct:3d}%  {len(errados)} setor(es) com problema até agora", flush=True)
        dur = time.perf_counter() - t_ini
        mediana = sorted(t for t, _ in tempos)[len(tempos) // 2]
        # o 1º bloco inclui o disco ganhando velocidade: não conta como releitura
        lentos = [(t, s) for t, s in tempos[1:] if t > max(4 * mediana, 0.5)]
        for t, s_ in lentos[:10]:
            print(f"  bloco lento: setores {s_}-{s_ + BLOCO - 1} do PADRAO.BIN em {t * 1000:.0f} ms")
        print(f"PADRAO.BIN: {total - len(errados)} de {total} setores certos em {dur:.0f} s "
              f"({total * 2048 / dur / 1024:.0f} KB/s de média; bloco mediano {mediana * 1000:.0f} ms)")
        if errados:
            prob.append(f"PADRAO.BIN: {len(errados)} setor(es) com problema ({ilegiveis} ilegíveis)")
            for s_, m in errados[:20]:
                print(f"  setor {s_} do PADRAO.BIN: {m}")
        # os blocos lentos por zona (o terço de dentro, o do meio e o de fora do disco)
        zonas = [0, 0, 0]
        for t, s_ in lentos:
            zonas[min(2, 3 * s_ // max(total, 1))] += 1
        print(f"blocos lentos (o leitor releu): {len(lentos)} de {len(tempos)}; por zona: dentro {zonas[0]}, meio {zonas[1]}, fora {zonas[2]}")
        if len(lentos) > len(tempos) // 20:
            prob.append(f"{len(lentos)} blocos lentos: a gravação está fraca em parte do disco")

    print()
    if prob:
        print("RESULTADO: a gravação tem problema")
        for x in prob:
            print(" - " + x)
        return 1
    print("RESULTADO: o leitor do PC leu o disco inteiro certo e sem releituras: a gravação está boa.")
    print("Se o PS1 não abre este disco, a causa está no leitor do PS1 (laser, limpeza) ou no desbloqueio.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
