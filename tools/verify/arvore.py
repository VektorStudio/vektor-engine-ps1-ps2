#!/usr/bin/env python3
"""
tools/verify/arvore.py - Imprime a árvore do repositório a partir de `git ls-files` (nunca de memória).

Uso: python tools/verify/arvore.py [--depth 3] [--exclude _arquivado]
Cada pasta mostra quantos arquivos versionados contém (recursivamente).
"""

import argparse
import subprocess
import sys
from collections import defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--depth", type=int, default=3)
    ap.add_argument("--exclude", action="append", default=[])
    a = ap.parse_args()
    out = subprocess.run(["git", "ls-files"], cwd=ROOT, capture_output=True, text=True, encoding="utf-8", check=True)
    files = [f for f in out.stdout.splitlines() if not any(f.startswith(e.rstrip("/") + "/") for e in a.exclude)]

    counts: dict[str, int] = defaultdict(int)
    children: dict[str, set[str]] = defaultdict(set)
    for f in files:
        parts = f.split("/")
        for i in range(1, len(parts)):
            d = "/".join(parts[:i])
            counts[d] += 1
            parent = "/".join(parts[:i - 1])
            children[parent].add(d + "/")
        children["/".join(parts[:-1])].add(f)

    def walk(node: str, prefix: str, depth: int) -> None:
        items = sorted(children.get(node, ()), key=lambda p: (not p.endswith("/"), p.lower()))
        for i, item in enumerate(items):
            last = i == len(items) - 1
            name = item.rstrip("/").split("/")[-1]
            if item.endswith("/"):
                key = item.rstrip("/")
                print(f"{prefix}{'└── ' if last else '├── '}{name}/  ({counts[key]} arquivos)")
                if depth > 1:
                    walk(key, prefix + ("    " if last else "│   "), depth - 1)
            elif depth >= 1 and node.count("/") < 1:
                print(f"{prefix}{'└── ' if last else '├── '}{name}")

    sys.stdout.reconfigure(encoding="utf-8")
    print(f"{ROOT.name}/  ({len(files)} arquivos versionados)")
    walk("", "", a.depth)
    return 0


if __name__ == "__main__":
    sys.exit(main())
