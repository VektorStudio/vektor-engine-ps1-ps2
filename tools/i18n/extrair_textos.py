"""Os textos fixos das telas do Studio (.axaml), para os dicionários de idioma (03/12/2026).

Junta os atributos de texto (Text, Content, Header, ToolTip.Tip, Watermark, Title) sem ligação ({...}) e com letra, sem
repetir. Com --faltam <idioma>, lista só os que ainda não estão em src/Ps1Engine.Studio/Idiomas/<idioma>.json.
Uso: python tools/i18n/extrair_textos.py [--faltam en-US] [--saida arquivo.json]
"""
from __future__ import annotations

import argparse
import json
import re
import xml.etree.ElementTree as ET
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[2]
STUDIO = RAIZ / "src" / "Ps1Engine.Studio"
ATRIBUTOS = ("Text", "Content", "Header", "ToolTip.Tip", "Watermark", "Title")


def textos() -> list[str]:
    vistos: dict[str, None] = {}
    for f in sorted(STUDIO.rglob("*.axaml")):
        if any(p in ("bin", "obj") for p in f.parts):
            continue
        for el in ET.parse(f).getroot().iter():
            for k, v in el.attrib.items():
                if k not in ATRIBUTOS:
                    continue
                v = v.strip()
                if v and not v.startswith("{") and re.search(r"[A-Za-zÀ-ú]", v):
                    vistos.setdefault(v, None)
    # os painéis montados em C#: as atribuições de texto e as peças (Pecas.Botao/Titulo/Bloco/Cartao, ToolTip.SetTip)
    re_prop = re.compile(r'(?<![$@])\b(?:Text|Content|Header|Watermark|Title|Tip)\s*=\s*"((?:[^"\\\n]|\\.)*)"')
    re_peca = re.compile(r'\b(?:Botao|Titulo|Bloco|Cartao|SetTip)\(\s*(?:[\w.]+,\s*)?"((?:[^"\\\n]|\\.)*)"')
    for f in sorted(STUDIO.rglob("*.cs")):
        if any(p in ("bin", "obj") for p in f.parts):
            continue
        src = f.read_text(encoding="utf-8", errors="replace")
        for rx in (re_prop, re_peca):
            for m in rx.finditer(src):
                if src[m.start(1) - 2] in "$@":  # string interpolada ou literal: fica de fora
                    continue
                v = m.group(1).encode("utf-8").decode("unicode_escape").encode("latin-1").decode("utf-8").strip()
                if v and re.search(r"[A-Za-zÀ-ú]", v):
                    vistos.setdefault(v, None)
    return list(vistos)


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--faltam")
    ap.add_argument("--saida")
    a = ap.parse_args()
    t = textos()
    if a.faltam:
        dic = STUDIO / "Idiomas" / f"{a.faltam}.json"
        tem = json.loads(dic.read_text(encoding="utf-8")) if dic.is_file() else {}
        t = [x for x in t if x not in tem]
    dados = json.dumps(t, ensure_ascii=False, indent=0)
    if a.saida:
        Path(a.saida).write_text(dados, encoding="utf-8")
    print(f"{len(t)} textos")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
