"""GID1 (28/11/2026): a lista dos seriais oficiais do PS2, tirada do GameIndex.yaml do PCSX2.

Grava src/Ps1Engine.Core/Ps2/Ps2SeriaisOficiais.txt: um serial por linha já no formato do SYSTEM.CNF e do OPL
(SLUS-20123 vira SLUS_201.23), em ordem, com a data, a fonte e a versão do PCSX2 no cabeçalho (linhas com #). Só os
seriais de 4 letras e 5 números entram: são os únicos que podem bater com um ID ABCD_123.45 (o Ps2Iso.IdValido).
O Ps2Iso.SortearId e o game_id() do central_prds.py sorteiam de novo quando o ID cai na lista (GID2).

Uso: python tools/ps2_seriais.py [--yaml "C:/Program Files/PCSX2/resources/GameIndex.yaml"] [--versao 2.8.2]
"""
from __future__ import annotations

import argparse
import datetime
import re
import subprocess
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[1]
SAIDA = RAIZ / "src" / "Ps1Engine.Core" / "Ps2" / "Ps2SeriaisOficiais.txt"
PADRAO = Path("C:/Program Files/PCSX2/resources/GameIndex.yaml")
SERIAL = re.compile(r"^([A-Z]{4})-(\d{3})(\d{2}):", re.M)


def versao_pcsx2(yaml: Path) -> str:
    """A versão do pcsx2-qt.exe ao lado da pasta resources (o GameIndex não traz o commit)."""
    exe = yaml.parent.parent / "pcsx2-qt.exe"
    if not exe.is_file():
        return "desconhecida"
    r = subprocess.run(["powershell", "-NoProfile", "-Command", f"(Get-Item '{exe}').VersionInfo.ProductVersion"],
                       capture_output=True, text=True, timeout=60)
    return r.stdout.strip() or "desconhecida"


def seriais(texto: str) -> list[str]:
    return sorted({f"{a}_{b}.{c}" for a, b, c in SERIAL.findall(texto)})


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--yaml", type=Path, default=PADRAO)
    ap.add_argument("--versao", help="a versão do PCSX2 de onde veio o GameIndex.yaml (sem ela, lida do pcsx2-qt.exe)")
    a = ap.parse_args()
    lista = seriais(a.yaml.read_text(encoding="utf-8", errors="replace"))
    cab = [f"# Os seriais oficiais do PS2 (GID1), {len(lista)} seriais de 4 letras e 5 números, no formato do SYSTEM.CNF.",
           f"# Fonte: o GameIndex.yaml do PCSX2 {a.versao or versao_pcsx2(a.yaml)} (github.com/PCSX2/pcsx2, bin/resources), em {datetime.date.today():%d/%m/%Y}.",
           "# Refazer: python tools/ps2_seriais.py"]
    SAIDA.write_text("\n".join(cab + lista) + "\n", encoding="utf-8", newline="\n")
    print(f"{SAIDA.relative_to(RAIZ)}: {len(lista)} seriais, {SAIDA.stat().st_size} bytes")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
