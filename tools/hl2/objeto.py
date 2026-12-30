"""HL2 da fila: um modelo do Half-Life 2 vira um objeto da engine (assets/ia/<nome>/ com o objeto.json) num projeto de
teste em <LOCAL_PORT_DIR>\\2_JOGOS_TESTE, sem o truque do Y negativo: a malha sai com o Y para cima e o objeto.json declara
"eixo": "y_cima" (o Core converte uma vez; docs/ps2/HL2_PROMPT_MESTRE.md, regra 2).

A origem do modelo fica a do Source (o personagem tem os pés em 0; o prop costuma ter a origem no meio): quem põe o
objeto no mapa usa a posição do próprio mapa (o lump dos props, no HL3).

Uso: python tools/hl2/objeto.py <projeto> <modelo> <textura> [lod]
  ex.: python tools/hl2/objeto.py hl2_estacao police models/police/metrocop_sheet
"""
from __future__ import annotations

import json
import shutil
import sys
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import config, mdl, texturas


def criar(projeto: str, modelo: str, textura: str, lod: int = 0) -> Path:
    nome = Path(modelo).name
    rel = mdl.converter(modelo, saida=config.CONVERTIDO / "modelos" / modelo)
    info = next(l for l in rel["lods"] if l["lod"] == lod)
    pasta = config.JOGOS_TESTE / projeto / "assets" / "ia" / nome
    pasta.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(config.CONVERTIDO / "modelos" / modelo / f"lod{lod}.obj", pasta / "malha.obj")
    xtf = config.ARQUIVOS / "zip0_xbox" / "materials" / f"{textura}.xtf"
    tex = texturas.xtf_para_png(xtf, pasta / "textura.png")
    ficha = {
        "versao": 1,
        "pedido": modelo,
        "pasta": nome,
        "nome": nome,
        "descricao": f"{modelo} do Half-Life 2 (Xbox), LOD {lod}: convertido pelo tools/hl2 (uso pessoal, fora do git)",
        "tipo": "Objeto",
        "alturaMetros": round(info["altura_max_m"] - info["altura_min_m"], 3),
        "textura": "textura.png",
        "malha": "malha.obj",
        "eixo": "y_cima",
        "faces": info["triangulos"],
        "etapas": ["Ideacao", "Imagens", "Modelagem"],
    }
    (pasta / "objeto.json").write_text(json.dumps(ficha, indent=2, ensure_ascii=False), encoding="utf-8")
    origem = {"modelo": modelo, "lod": lod, "textura": textura, "textura_original": tex, "relatorio": rel}
    (pasta / "origem_hl2.json").write_text(json.dumps(origem, indent=1), encoding="utf-8")
    return pasta


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    if len(argv) < 4:
        print(__doc__)
        return 2
    pasta = criar(argv[1], argv[2], argv[3], int(argv[4]) if len(argv) > 4 else 0)
    print(f"objeto pronto em {pasta}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
