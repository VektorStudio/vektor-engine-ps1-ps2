#!/usr/bin/env python3
"""Gera VektorEngineLite/PS2/lib/variantes.json com os hashes SHA-256 de VU1, IOP e variantes EE."""

import argparse
import hashlib
import json
from pathlib import Path


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()


VARIANT_SPECS = [
    ("vu1_t32_dev", "vu1", "32", False, False, False, False),
    ("vu1_t32_disco", "vu1", "32", True, True, False, False),
    ("vu1_t32_menu_dev", "vu1", "32", False, False, True, False),
    ("vu1_t32_menu_disco", "vu1", "32", True, True, True, False),
    ("vu1_t16_dev", "vu1", "16", False, False, False, False),
    ("vu1_t16_disco", "vu1", "16", True, True, False, False),
    ("vu1_t16_menu_dev", "vu1", "16", False, False, True, False),
    ("vu1_t16_menu_disco", "vu1", "16", True, True, True, False),
    ("ee_t32_dev", "ee", "32", False, False, False, False),
    ("ee_t32_disco", "ee", "32", True, True, False, False),
    ("vu1_t32_rede_dev", "vu1", "32", False, False, False, True),
    ("vu1_t32_rede_disco", "vu1", "32", True, True, False, True),
]


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--lite-ps2", required=True)
    ap.add_argument("--engine-versao", default="1.0")
    args = ap.parse_args()

    lite_ps2 = Path(args.lite_ps2).resolve()
    lib_dir = lite_ps2 / "lib"

    vu1_path = lib_dir / "vu1" / "vu1_mc.o"
    if not vu1_path.is_file():
        raise FileNotFoundError(f"Ausente: {vu1_path}")

    iop = {}
    for key in ("base", "disco", "rede", "mtap"):
        p = lib_dir / "iop" / f"libvektor_ps2_iop_{key}.a"
        if not p.is_file():
            raise FileNotFoundError(f"Ausente: {p}")
        iop[key] = {
            "arquivo": f"lib/iop/libvektor_ps2_iop_{key}.a",
            "bytes": p.stat().st_size,
            "sha256": sha256_file(p),
        }

    variantes = []
    for vid, desenho, tela, disco, entrega, menu, rede in VARIANT_SPECS:
        p = lib_dir / "ee" / f"libvektor_ps2_{vid}.a"
        if not p.is_file():
            raise FileNotFoundError(f"Ausente: {p}")
        variantes.append({
            "id": vid,
            "desenho": desenho,
            "tela": tela,
            "disco": disco,
            "entrega": entrega,
            "menu": menu,
            "rede": rede,
            "arquivo": f"lib/ee/libvektor_ps2_{vid}.a",
            "bytes": p.stat().st_size,
            "sha256": sha256_file(p),
        })

    data = {
        "schemaVersion": 1,
        "engineVersao": args.engine_versao,
        "vu1": {
            "arquivo": "lib/vu1/vu1_mc.o",
            "bytes": vu1_path.stat().st_size,
            "sha256": sha256_file(vu1_path),
        },
        "iop": iop,
        "variantes": variantes,
    }

    out = lib_dir / "variantes.json"
    out.write_text(json.dumps(data, indent=2) + "\n", encoding="utf-8")
    print(f"Manifesto gerado: {out} ({len(variantes)} variantes EE)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
