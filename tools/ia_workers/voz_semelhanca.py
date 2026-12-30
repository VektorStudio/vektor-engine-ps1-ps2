"""VZ4: a tabela de semelhança entre as vozes dos personagens e o gate que reprova duas vozes parecidas demais.

Cada subpasta de --pasta é um personagem, com as falas dele em WAV. O Resemblyzer (Apache 2.0, o codificador de voz de
256 números, no processador) tira a "impressão" de cada fala; a do personagem é a média normalizada das falas. A
semelhança é o cosseno entre duas impressões (1 = a mesma voz). Medido no Kokoro em 28/11: a mesma voz em falas
diferentes deu de 0,88 a 0,92; vozes diferentes, de 0,59 a 0,85. O limite padrão (0,86) fica entre as duas faixas.

Uso: python voz_semelhanca.py --pasta <vozes> [--limite 0,86] [--saida tabela.json]
Sai 1 quando um par passa do limite (o gate), com a tabela inteira na saída.
"""
from __future__ import annotations

import argparse
import itertools
import json
import sys
from pathlib import Path

LIMITE = 0.86


def impressoes(pasta: Path) -> dict[str, "object"]:
    import numpy as np
    from resemblyzer import VoiceEncoder, preprocess_wav
    enc = VoiceEncoder("cpu", verbose=False)
    r = {}
    for p in sorted(x for x in pasta.iterdir() if x.is_dir()):
        falas = sorted(p.glob("*.wav"))
        if not falas:
            continue
        m = np.mean([enc.embed_utterance(preprocess_wav(str(f))) for f in falas], axis=0)
        r[p.name] = (m / np.linalg.norm(m), len(falas))
    return r


def tabela(pasta: Path, limite: float = LIMITE) -> dict:
    imp = impressoes(pasta)
    pares = []
    for a, b in itertools.combinations(sorted(imp), 2):
        s = round(float(imp[a][0] @ imp[b][0]), 3)
        pares.append({"a": a, "b": b, "semelhanca": s, "parecidas_demais": s > limite})
    pares.sort(key=lambda p: -p["semelhanca"])
    return {"limite": limite, "personagens": {k: v[1] for k, v in imp.items()}, "pares": pares,
            "reprovados": [p for p in pares if p["parecidas_demais"]]}


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--pasta", type=Path, required=True)
    ap.add_argument("--limite", type=lambda s: float(s.replace(",", ".")), default=LIMITE)
    ap.add_argument("--saida", type=Path)
    a = ap.parse_args()
    r = tabela(a.pasta, a.limite)
    if len(r["personagens"]) < 2:
        print(json.dumps({"erro": "menos de 2 personagens com falas"}, ensure_ascii=False))
        return 2
    if a.saida:
        a.saida.write_text(json.dumps(r, ensure_ascii=False, indent=1), encoding="utf-8")
    for p in r["pares"]:
        print(f"{p['a']:>16} x {p['b']:<16} {p['semelhanca']:.3f}{'  PARECIDAS DEMAIS' if p['parecidas_demais'] else ''}",
              file=sys.stderr)
    print(json.dumps(r, ensure_ascii=False))
    return 1 if r["reprovados"] else 0


if __name__ == "__main__":
    sys.exit(main())
