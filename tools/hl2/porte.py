"""O porte de um mapa inteiro num comando só (o "quebra-cabeça" automático, pedido do usuário em 21/11).

Roda, nesta ordem, os conversores de tools/hl2 para todas as áreas do mapa (ou as pedidas) e grava um resumo:
  1. as texturas e os materiais (texturas.converter_mapa);
  2. o mapa com a luz por vértice e os vidros (mapa.exportar);
  3. os props no lugar, acesos pelo cubo da folha, com as luminárias e os halos (props.exportar);
  4. a colisão pelos sólidos do BSP (colisao.exportar);
  5. o céu (ceu.converter);
  6. as falas, os sons, a música e as legendas (vozes.converter).
Cada etapa que já rodou para o mesmo mapa e as mesmas áreas é pulada quando a saída existe (use --refazer para refazer).

Uso: python tools/hl2/porte.py <mapa> [área ...] [--refazer]
Saída: 03_CONVERTIDO/mapas/<mapa>/resumo_<áreas>.json e uma linha no terminal.
"""
from __future__ import annotations

import json
import sys
import time
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import ceu, colisao, config, mapa, props, texturas, vozes
from tools.hl2.bsp import Bsp


def todas_as_areas(nome: str) -> set[int]:
    bsp = Bsp.abrir(config.ARQUIVOS / "disco" / "maps" / f"{nome}.bsp")
    return {f["area"] for f in bsp.folhas() if f["area"]}


def portar(nome: str, areas: set[int] | None = None, refazer: bool = False) -> dict:
    areas = areas or todas_as_areas(nome)
    rotulo = "_".join(str(a) for a in sorted(areas))
    pasta = config.CONVERTIDO / "mapas" / nome
    resumo = {"mapa": nome, "areas": sorted(areas), "etapas": {}}
    t0 = time.time()

    def etapa(nome_etapa: str, feito: Path | None, fn):
        t = time.time()
        if feito is not None and feito.exists() and not refazer:
            resumo["etapas"][nome_etapa] = {"pulada": True}
            return
        try:
            r = fn()
            resumo["etapas"][nome_etapa] = {"segundos": round(time.time() - t, 1),
                                            **{k: v for k, v in (r or {}).items() if isinstance(v, (int, float, str))}}
        except Exception as erro:  # a etapa que falha fica no resumo com a causa; as outras seguem
            resumo["etapas"][nome_etapa] = {"erro": f"{type(erro).__name__}: {erro}"}

    def tex():
        r = texturas.converter_mapa(nome)
        return {f"materiais_{k}": v for k, v in r["contagem"].items()}

    etapa("texturas", config.MANIFESTO / f"materiais_{nome}.json", tex)
    etapa("mapa", pasta / f"area_{rotulo}" / "relatorio.json", lambda: mapa.exportar(nome, areas))
    etapa("props", pasta / f"area_{rotulo}" / "props_relatorio.json", lambda: props.exportar(nome, areas))
    etapa("colisao", pasta / f"colisao_{rotulo}.json", lambda: colisao.exportar(nome, areas))
    etapa("ceu", pasta / "ceu" / "relatorio.json", lambda: ceu.converter(nome))
    etapa("vozes", config.CONVERTIDO / "sons" / nome / f"falas_{nome}.json", lambda: vozes.converter(nome))
    resumo["segundos"] = round(time.time() - t0, 1)
    resumo["erros"] = [k for k, v in resumo["etapas"].items() if "erro" in v]
    pasta.mkdir(parents=True, exist_ok=True)
    (pasta / f"resumo_{rotulo}.json").write_text(json.dumps(resumo, indent=1, ensure_ascii=False), encoding="utf-8")
    return resumo


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    args = [a for a in argv[1:] if not a.startswith("--")]
    if not args:
        print(__doc__)
        return 2
    r = portar(args[0], {int(a) for a in args[1:]} or None, "--refazer" in argv)
    e = r["etapas"]
    linha = (f"{r['mapa']}: {len(r['areas'])} áreas, mapa {e.get('mapa', {}).get('triangulos', '-')} tri, "
             f"props {e.get('props', {}).get('props', '-')} ({e.get('props', {}).get('triangulos', '-')} tri), "
             f"colisão {e.get('colisao', {}).get('solidos', '-')}, falas {e.get('vozes', {}).get('arquivos', '-')}, "
             f"{r['segundos']} s, erros: {r['erros'] or 'nenhum'}")
    print(linha)
    return 1 if r["erros"] else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
