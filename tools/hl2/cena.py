"""HL3: uma cena do porte montada pelo hl2_parametros.json ("cenas"): as áreas do mapa e os props juntos, com as áreas
deslocadas e as entidades escondidas. A primeira é o vagão do começo na plataforma da estação: no Xbox o vagão é uma sala
isolada (a área 14) juntada à vista do trem que anda (o script_intro); no porte o vagão vai para o lugar do trem
(intro_train_3) e a janela mostra a estação de verdade.

Uso: python tools/hl2/cena.py <cena>   (ex.: vagao_na_estacao)
Saída: 03_CONVERTIDO/mapas/<mapa>/area_<áreas>_<cena>/ (mapa.obj e props.obj)
"""
from __future__ import annotations

import json
import sys
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import mapa, props


def montar(nome_cena: str) -> dict:
    cena = json.loads(mapa.PARAMETROS.read_text(encoding="utf-8"))["cenas"][nome_cena]
    areas = set(cena["areas"])
    deslocar = {int(a): tuple(v) for a, v in cena.get("deslocar", {}).items()}
    esconder = tuple(cena.get("esconder", ()))
    sufixo = "_" + nome_cena
    r_mapa = mapa.exportar(cena["mapa"], areas, deslocar, esconder, sufixo)
    r_props = props.exportar(cena["mapa"], areas, deslocar, esconder, sufixo)
    return {"cena": nome_cena, "triangulos_mapa": r_mapa["triangulos"], "triangulos_props": r_props["triangulos"],
            "props": r_props["props"], "halos": r_props["halos"], "materiais": r_mapa["materiais"] + r_props["materiais"]}


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    if len(argv) < 2:
        print(__doc__)
        return 2
    print(json.dumps(montar(argv[1]), indent=1, ensure_ascii=False))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
