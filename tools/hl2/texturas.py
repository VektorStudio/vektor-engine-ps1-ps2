"""HL1: os materiais de um mapa viram PNG (o primeiro passo antes da redução para o PS2).

O caminho de cada material: o nome no mapa → o .vmt (primeiro no pacote embutido do mapa, o lump 53; depois no
zip0_xbox) → a textura de base ($basetexture; o shader "patch" segue o "include") → o .xtf → PNG RGBA pelo sourcepp.
Medido em 20/11/2026: os .xtf do disco vêm em ordem linear em todos os formatos (DXT1, DXT5, P8, BGRA8888); o sourcepp
os lê certo (a cruz do debug/debugluxels e o mapa de normais do gman conferidos a olho).

As páginas de lightmap do mapa (Morton desfeito) também viram PNG, para a conferência.

Uso: python tools/hl2/texturas.py <mapa>      (ex.: d1_trainstation_01)
Saída: 03_CONVERTIDO/texturas/<caminho>.png, 03_CONVERTIDO/luz/<mapa>_pagNN.png, 00_MANIFESTO/materiais_<mapa>.json e a
folha 05_CONFERENCIA/<mapa>_texturas.png.
"""
from __future__ import annotations

import json
import re
import sys
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import config
from tools.hl2.bsp import Bsp, PAGINA_ALTURA, PAGINA_LARGURA

# o valor vem entre aspas ou solto ("$translucent" 1 no vidro do vagão)
_CHAVE = re.compile(r'"?(\$?[A-Za-z_][\w$]*)"?[ \t]+(?:"([^"]*)"|([^\s"{}]+))')


def ler_vmt(texto: str) -> tuple[str, dict[str, str]]:
    """O shader (a primeira palavra) e as chaves, em minúsculas. Simples de propósito: o VMT do HL2 é plano."""
    linhas = [l.split("//", 1)[0] for l in texto.splitlines()]
    corpo = "\n".join(linhas).strip()
    m = re.match(r'"?([A-Za-z_][\w]*)"?', corpo)
    shader = m.group(1).lower() if m else ""
    chaves = {k.lower(): (aspas or solto) for k, aspas, solto in _CHAVE.findall(corpo)}
    return shader, chaves


class Materiais:
    def __init__(self, pacote_mapa: Path | None) -> None:
        self.raizes = [p for p in (pacote_mapa, config.ARQUIVOS / "zip0_xbox") if p and p.exists()]

    def achar(self, rel: str) -> Path | None:
        for raiz in self.raizes:
            p = raiz / rel
            if p.exists():
                return p
        return None

    def chaves(self, material: str, profundidade: int = 0) -> dict[str, str]:
        """As chaves do VMT, com as do "include" de um patch por baixo (as do patch e do "replace" por cima)."""
        vmt = self.achar(f"materials/{material}.vmt")
        if vmt is None:
            return {}
        shader, chaves = ler_vmt(vmt.read_text(encoding="latin-1"))
        if shader == "patch" and "include" in chaves and profundidade < 4:
            inc = chaves["include"].replace("\\", "/").lower()
            inc = inc[len("materials/"):] if inc.startswith("materials/") else inc
            return {**self.chaves(inc.removesuffix(".vmt"), profundidade + 1), **chaves}
        return chaves

    def transparencia(self, material: str) -> str | None:
        """'mistura' ($translucent), 'recorte' ($alphatest) ou None."""
        c = self.chaves(material)
        if c.get("$translucent", "0").strip() not in ("0", ""):
            return "mistura"
        if c.get("$alphatest", "0").strip() not in ("0", ""):
            return "recorte"
        return None

    def textura_de_base(self, material: str, profundidade: int = 0) -> tuple[str | None, str]:
        """O caminho relativo do .xtf e o shader; None quando o material não tem textura de base."""
        vmt = self.achar(f"materials/{material}.vmt")
        if vmt is None:
            return None, "sem_vmt"
        shader, chaves = ler_vmt(vmt.read_text(encoding="latin-1"))
        base = chaves.get("$basetexture")
        if not base and shader == "patch" and "include" in chaves and profundidade < 4:
            inc = chaves["include"].replace("\\", "/").lower()
            inc = inc[len("materials/"):] if inc.startswith("materials/") else inc
            return self.textura_de_base(inc.removesuffix(".vmt"), profundidade + 1)
        if not base:
            return None, shader
        return base.replace("\\", "/").lower(), shader


def extrair_pacote_do_mapa(bsp: Bsp) -> Path | None:
    from sourcepp import vpkpp

    dados = bsp.pacote_embutido()
    if not dados:
        return None
    pasta = config.ARQUIVOS / "mapas_pacote"
    arq = pasta / f"{bsp.nome}.xzp"
    saida = pasta / bsp.nome
    if saida.exists():
        return saida
    pasta.mkdir(parents=True, exist_ok=True)
    arq.write_bytes(dados)
    pacote = vpkpp.PackFile.open(str(arq))
    if pacote is None or not pacote.extract_all(str(saida), False):
        raise RuntimeError(f"o pacote embutido de {bsp.nome} não abriu")
    return saida


def xtf_para_png(xtf: Path, destino: Path) -> dict:
    from PIL import Image
    from sourcepp import vtfpp

    v = vtfpp.VTF(str(xtf))
    w, h = v.width, v.height
    rgba = v.get_image_data_as_rgba8888()
    if len(rgba) < w * h * 4:
        raise ValueError(f"{xtf}: a imagem decodificada é curta")
    destino.parent.mkdir(parents=True, exist_ok=True)
    Image.frombytes("RGBA", (w, h), rgba[:w * h * 4]).save(destino)
    return {"largura": w, "altura": h, "formato": str(v.format).split(".")[-1]}


def paginas_de_luz_png(bsp: Bsp) -> list[Path]:
    from PIL import Image

    saida = []
    pasta = config.CONVERTIDO / "luz"
    pasta.mkdir(parents=True, exist_ok=True)
    for k, (indices, paleta) in enumerate(bsp.paginas_de_luz()):
        img = Image.new("RGB", (PAGINA_LARGURA, PAGINA_ALTURA))
        img.putdata([paleta[i][:3] for i in indices])
        p = pasta / f"{bsp.nome}_pag{k:02d}.png"
        img.save(p)
        saida.append(p)
    return saida


def folha(pngs: list[Path], destino: Path, lado: int = 96, colunas: int = 20) -> None:
    from PIL import Image

    linhas = (len(pngs) + colunas - 1) // colunas
    f = Image.new("RGB", (colunas * lado, max(1, linhas) * lado), (40, 40, 40))
    for k, p in enumerate(pngs):
        im = Image.open(p).convert("RGB").resize((lado, lado))
        f.paste(im, ((k % colunas) * lado, (k // colunas) * lado))
    destino.parent.mkdir(parents=True, exist_ok=True)
    f.save(destino)


def converter_mapa(nome: str) -> dict:
    bsp = Bsp.abrir(config.ARQUIVOS / "disco" / "maps" / f"{nome}.bsp")
    mats = Materiais(extrair_pacote_do_mapa(bsp))
    relatorio = {"mapa": nome, "materiais": {}, "contagem": {}}
    pngs = []
    for material in sorted(set(bsp.materiais())):
        base, shader = mats.textura_de_base(material)
        item = {"shader": shader, "textura": base}
        if base and base.startswith("_rt_"):
            item["estado"] = "alvo_de_render"  # imagem feita na hora pelo jogo (as telas de câmera), não é arquivo
        elif base:
            xtf = mats.achar(f"materials/{base}.xtf")
            if xtf is None:
                item["estado"] = "xtf_ausente"
            else:
                png = config.CONVERTIDO / "texturas" / f"{base}.png"
                item.update(xtf_para_png(xtf, png))
                item["estado"] = "convertido"
                pngs.append(png)
        else:
            item["estado"] = "sem_textura" if shader != "sem_vmt" else "sem_vmt"
        relatorio["materiais"][material] = item
        relatorio["contagem"][item["estado"]] = relatorio["contagem"].get(item["estado"], 0) + 1
    relatorio["paginas_de_luz"] = [p.name for p in paginas_de_luz_png(bsp)]
    folha(sorted(set(pngs)), config.CONFERENCIA / f"{nome}_texturas.png")
    config.MANIFESTO.mkdir(parents=True, exist_ok=True)
    (config.MANIFESTO / f"materiais_{nome}.json").write_text(json.dumps(relatorio, indent=1), encoding="utf-8")
    return relatorio


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    if len(argv) < 2:
        print(__doc__)
        return 2
    r = converter_mapa(argv[1])
    print(f"{r['mapa']}: {r['contagem']}; {len(r['paginas_de_luz'])} páginas de luz")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
