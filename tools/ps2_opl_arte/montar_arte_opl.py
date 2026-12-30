"""Monta a pasta ART/ do Open PS2 Loader de um jogo de PS2 da engine (17/11/2026).

As artes de fundo vêm dos agy (NanoBanana, regra 6), sem texto; o título é escrito aqui com a fonte do jogo
(Press Start 2P, OFL). Os nomes e os tamanhos são os que o OPL lê da pasta ART/ do pendrive:
<ID>_COV.png 140x200 (capa), _COV2 242x344 (contracapa), _ICO 64x64 (disco), _LAB 18x240 (lombada),
_LGO 300x125 (logo), _BG 640x480 (fundo), _SCR e _SCR2 250x188 (fotos do jogo, tiradas do jogo rodando).

Uso: python tools/ps2_opl_arte/montar_arte_opl.py <ID> <pasta das artes> <pasta de saída ART> [foto1.png foto2.png]
"""
import sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont, ImageFilter

RAIZ = Path(__file__).resolve().parents[2]
FONTE = RAIZ / "tools" / "fonts" / "pressstart2p" / "PressStart2P-Regular.ttf"
TITULO = "PONTO MORTO"
LARANJA = (232, 150, 64)     # o laranja de sódio da filosofia
OSSO = (222, 214, 196)


def fonte(t):
    return ImageFont.truetype(str(FONTE), t)


def cobrir(im, w, h):
    """recorta pelo meio para a proporção w:h e reduz (sem esticar)"""
    r = w / h
    W, H = im.size
    if W / H > r:
        nw = int(H * r); im = im.crop(((W - nw) // 2, 0, (W - nw) // 2 + nw, H))
    else:
        nh = int(W / r); im = im.crop((0, (H - nh) // 2, W, (H - nh) // 2 + nh))
    return im.resize((w, h), Image.LANCZOS)


def texto_sombra(d, xy, s, f, cor, anchor="mm"):
    x, y = xy
    for dx, dy in ((2, 2), (1, 1)):
        d.text((x + dx, y + dy), s, font=f, fill=(0, 0, 0), anchor=anchor)
    d.text((x, y), s, font=f, fill=cor, anchor=anchor)


def tirar_moldura(im, limiar=28):
    """a contracapa veio com uma moldura escura nas laterais: corta as colunas e linhas quase pretas das bordas"""
    g = im.convert("L")
    W, H = g.size
    px = g.load()

    def escura_col(x):
        return sum(px[x, y] for y in range(0, H, 4)) / len(range(0, H, 4)) < limiar

    def escura_lin(y):
        return sum(px[x, y] for x in range(0, W, 4)) / len(range(0, W, 4)) < limiar
    x0, x1, y0, y1 = 0, W - 1, 0, H - 1
    while x0 < W // 3 and escura_col(x0): x0 += 1
    while x1 > 2 * W // 3 and escura_col(x1): x1 -= 1
    while y0 < H // 3 and escura_lin(y0): y0 += 1
    while y1 > 2 * H // 3 and escura_lin(y1): y1 -= 1
    m = 18  # a borda da pintura (e o resto da moldura)
    return im.crop((x0 + m, y0 + m, x1 - m, y1 - m))


def main():
    gid, artes, saida = sys.argv[1], Path(sys.argv[2]), Path(sys.argv[3])
    fotos = [Path(p) for p in sys.argv[4:6]]
    saida.mkdir(parents=True, exist_ok=True)
    abrir = lambda n: Image.open(artes / f"{n}.png").convert("RGB")

    # a capa: montada em 4x (560x800) e reduzida, para o título sair nítido
    capa = cobrir(abrir("capa_frente"), 560, 800)
    d = ImageDraw.Draw(capa)
    texto_sombra(d, (280, 70), TITULO, fonte(40), LARANJA)
    texto_sombra(d, (280, 118), "BLACKPINE HOLLOW, 1998", fonte(16), OSSO)
    capa.resize((140, 200), Image.LANCZOS).save(saida / f"{gid}_COV.png")

    # a contracapa: a praça sem a moldura, o título e uma linha da história (do LEIAME, em português)
    tras = cobrir(tirar_moldura(abrir("capa_tras")), 484, 688)
    d = ImageDraw.Draw(tras)
    texto_sombra(d, (242, 40), TITULO, fonte(28), LARANJA)
    for i, l in enumerate(["O CARRO MORREU NA ENTRADA", "DA CIDADE. A CHAVE SUMIU.", "ALGUMA COISA ANDA PELAS", "RUAS COM UM SINO."]):
        texto_sombra(d, (242, 560 + i * 24), l, fonte(14), OSSO)
    tras.resize((242, 344), Image.LANCZOS).save(saida / f"{gid}_COV2.png")

    # o disco: o círculo do sino com o fundo transparente
    disco = cobrir(abrir("disco"), 256, 256).convert("RGBA")
    mascara = Image.new("L", (256, 256), 0)
    ImageDraw.Draw(mascara).ellipse((4, 4, 251, 251), fill=255)
    ImageDraw.Draw(mascara).ellipse((112, 112, 143, 143), fill=0)  # o furo do disco
    disco.putalpha(mascara)
    disco.resize((64, 64), Image.LANCZOS).save(saida / f"{gid}_ICO.png")

    # a lombada: a faixa escura com o título de pé (como na caixa)
    lab = Image.new("RGB", (240, 18), (14, 18, 26))
    d = ImageDraw.Draw(lab)
    d.text((120, 9), TITULO, font=fonte(8), fill=LARANJA, anchor="mm")
    lab.rotate(90, expand=True).save(saida / f"{gid}_LAB.png")

    # o logo: o título em laranja com contorno, fundo transparente
    lgo = Image.new("RGBA", (600, 250), (0, 0, 0, 0))
    d = ImageDraw.Draw(lgo)
    d.text((300, 110), TITULO, font=fonte(48), fill=LARANJA, anchor="mm", stroke_width=4, stroke_fill=(10, 10, 14))
    d.text((300, 178), "BLACKPINE HOLLOW, 1998", font=fonte(18), fill=OSSO, anchor="mm", stroke_width=3, stroke_fill=(10, 10, 14))
    lgo.resize((300, 125), Image.LANCZOS).save(saida / f"{gid}_LGO.png")

    # o fundo da lista do OPL
    cobrir(abrir("fundo"), 640, 480).save(saida / f"{gid}_BG.png")

    # as fotos do jogo rodando (regra 20: como na tela), reduzidas para 250x188
    for k, f in enumerate(fotos):
        cobrir(Image.open(f).convert("RGB"), 250, 188).save(saida / f"{gid}_SCR{'' if k == 0 else '2'}.png")
    print("\n".join(sorted(p.name for p in saida.iterdir())))


if __name__ == "__main__":
    main()
