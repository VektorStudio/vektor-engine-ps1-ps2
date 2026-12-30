"""HL1, parte 1: do disco do Xbox aos arquivos soltos, com o manifesto de hashes (a cadeia de custódia).

As etapas:
  1. o .xz_ (contêiner xCmp com blocos JCALG1) vira o .xzp pelo xzptool; o tamanho tem de bater com o que o cabeçalho
     do .xz_ declara;
  2. o .xzp é aberto pelo sourcepp (vpkpp) e cada arquivo é gravado em 02_ARQUIVOS/<pacote>/;
  3. os mapas (.bsp) e a música do disco são copiados para 02_ARQUIVOS/disco/;
  4. o manifesto (00_MANIFESTO/manifesto.csv) guarda, de cada arquivo, o caminho, o tamanho, o SHA-256 e a origem.

Cada etapa só refaz o que mudou: o .xzp é conferido pelo tamanho e o que foi extraído pelo SHA-256 do .xzp de origem.

Uso: python tools/hl2/extrair.py
"""
from __future__ import annotations

import csv
import hashlib
import json
import shutil
import struct
import subprocess
import sys
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import config

XCMP_MAGICO = 0x78436D70  # 'xCmp' lido em little-endian


def sha256(caminho: Path) -> str:
    h = hashlib.sha256()
    with open(caminho, "rb") as f:
        while bloco := f.read(1 << 20):
            h.update(bloco)
    return h.hexdigest()


def tamanho_declarado(xz: Path) -> int:
    """O tamanho descomprimido que o cabeçalho do xCmp declara (bytes 8..11)."""
    with open(xz, "rb") as f:
        cab = f.read(24)
    magico, versao, tamanho = struct.unpack_from("<III", cab, 0)
    if magico != XCMP_MAGICO or versao != 1:
        raise ValueError(f"{xz}: não é um xCmp versão 1 (mágico {magico:08X}, versão {versao})")
    return tamanho


def etapa_xzp(nome: str) -> Path:
    xz = config.GAMEMEDIA / f"{nome}.xz_"
    destino = config.XZP / f"{nome}.xzp"
    esperado = tamanho_declarado(xz)
    if destino.exists() and destino.stat().st_size == esperado:
        print(f"  {destino.name}: já existe ({esperado} bytes, bate com o cabeçalho)")
        return destino
    config.XZP.mkdir(parents=True, exist_ok=True)
    r = subprocess.run([str(config.XZPTOOL), "-y", "-o", str(destino), str(xz)], capture_output=True, text=True)
    if r.returncode != 0 or not destino.exists():
        raise RuntimeError(f"xzptool falhou em {xz.name}: {r.stdout}{r.stderr}")
    real = destino.stat().st_size
    if real != esperado:
        raise RuntimeError(f"{destino.name}: {real} bytes, o cabeçalho do .xz_ declara {esperado}")
    print(f"  {destino.name}: descomprimido ({real} bytes, bate com o cabeçalho)")
    return destino


def etapa_arquivos(nome: str, xzp: Path) -> Path:
    from sourcepp import vpkpp

    saida = config.ARQUIVOS / nome
    marca = saida / ".origem.json"
    hash_xzp = sha256(xzp)
    if marca.exists() and json.loads(marca.read_text(encoding="utf-8")).get("sha256_xzp") == hash_xzp:
        print(f"  {nome}: já extraído deste .xzp")
        return saida
    if saida.exists():
        shutil.rmtree(saida)
    saida.mkdir(parents=True)
    pacote = vpkpp.PackFile.open(str(xzp))
    if pacote is None:
        raise RuntimeError(f"o sourcepp não abriu {xzp}")
    n = pacote.get_entry_count()
    if not pacote.extract_all(str(saida), False):
        raise RuntimeError(f"a extração de {xzp.name} falhou")
    gravados = sum(1 for p in saida.rglob("*") if p.is_file())
    if gravados != n:
        raise RuntimeError(f"{xzp.name}: o pacote tem {n} arquivos e só {gravados} foram gravados")
    marca.write_text(json.dumps({"xzp": str(xzp), "sha256_xzp": hash_xzp, "arquivos": n}, indent=1), encoding="utf-8")
    print(f"  {nome}: {n} arquivos extraídos")
    return saida


def etapa_disco() -> Path:
    """Os mapas e a música que o disco traz soltos, fora dos pacotes."""
    saida = config.ARQUIVOS / "disco"
    copiados = 0
    for origem in list((config.GAMEMEDIA / "maps").glob("*.bsp")) + list((config.GAMEMEDIA / "sound").rglob("*.wav")):
        rel = origem.relative_to(config.GAMEMEDIA)
        destino = saida / rel
        if destino.exists() and destino.stat().st_size == origem.stat().st_size:
            continue
        destino.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(origem, destino)
        copiados += 1
    print(f"  disco: {copiados} arquivos copiados (os outros já estavam iguais)")
    return saida


def manifesto() -> Path:
    config.MANIFESTO.mkdir(parents=True, exist_ok=True)
    caminho = config.MANIFESTO / "manifesto.csv"
    linhas = []
    for nome in config.PACOTES:
        xz = config.GAMEMEDIA / f"{nome}.xz_"
        linhas.append((f"original/GameMedia/{xz.name}", xz.stat().st_size, sha256(xz), "disco do Xbox"))
        xzp = config.XZP / f"{nome}.xzp"
        linhas.append((f"01_XZP/{xzp.name}", xzp.stat().st_size, sha256(xzp), f"xzptool de {xz.name}"))
    for pasta in sorted(p for p in config.ARQUIVOS.iterdir() if p.is_dir()):
        origem = "disco do Xbox (solto)" if pasta.name == "disco" else f"01_XZP/{pasta.name}.xzp"
        for arq in sorted(p for p in pasta.rglob("*") if p.is_file() and p.name != ".origem.json"):
            rel = arq.relative_to(config.EXTRACAO).as_posix()
            linhas.append((rel, arq.stat().st_size, sha256(arq), origem))
    with open(caminho, "w", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        w.writerow(("caminho", "bytes", "sha256", "origem"))
        w.writerows(linhas)
    print(f"  manifesto: {len(linhas)} linhas em {caminho}")
    return caminho


def main() -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    print("HL1: a extração")
    for nome in config.PACOTES:
        xzp = etapa_xzp(nome)
        etapa_arquivos(nome, xzp)
    etapa_disco()
    manifesto()
    return 0


if __name__ == "__main__":
    sys.exit(main())
