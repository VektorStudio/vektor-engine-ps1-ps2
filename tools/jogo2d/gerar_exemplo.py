"""O jogo de exemplo da engine 2D (item 51d/51e): "Quatro Mundos", uma fase de cada gênero (plataforma, visão de cima,
navinha e luta). Toda a arte é desenhada aqui, por código (pixel art própria, sem nada de fora): o tileset, os sprites
com as animações e as caixas de cada quadro, os 4 mapas e o jogo2d.json. O mesmo conteúdo serve ao PS1 e ao PS2.

Uso: python tools/jogo2d/gerar_exemplo.py <pasta do projeto>
"""
import json
import sys
from pathlib import Path

from PIL import Image, ImageDraw

B = 16  # o lado do bloco


def tileset(dest: Path) -> None:
    """128x64: 8 colunas x 4 linhas de blocos de 16. O número de cada bloco no mapa = linha * 8 + coluna + 1."""
    im = Image.new("RGBA", (128, 64), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)

    def cel(n):
        n -= 1
        return (n % 8) * B, (n // 8) * B

    def caixa(n, cor, borda=None):
        x, y = cel(n)
        d.rectangle([x, y, x + B - 1, y + B - 1], fill=cor, outline=borda)
        return x, y

    # 1 grama, 2 terra, 3 pedra, 4 tijolo
    x, y = caixa(1, (120, 80, 40))
    d.rectangle([x, y, x + 15, y + 4], fill=(60, 180, 60))
    for i in range(0, 16, 4):
        d.point([(x + i + 1, y + 5), (x + i + 2, y + 6)], fill=(60, 180, 60))
    x, y = caixa(2, (120, 80, 40))
    for p in [(3, 4), (10, 9), (6, 13), (13, 2)]:
        d.point((x + p[0], y + p[1]), fill=(90, 60, 30))
    x, y = caixa(3, (130, 130, 140), (70, 70, 80))
    d.line([x + 2, y + 8, x + 13, y + 8], fill=(100, 100, 110))
    x, y = caixa(4, (170, 70, 50), (90, 40, 30))
    d.line([x, y + 7, x + 15, y + 7], fill=(90, 40, 30))
    d.line([x + 8, y, x + 8, y + 7], fill=(90, 40, 30))
    # 5 nuvem (com transparente), 6 montanha, 7 estrela no céu, 8 asteroide
    x, y = cel(5)
    d.ellipse([x + 1, y + 5, x + 14, y + 14], fill=(240, 240, 250))
    d.ellipse([x + 4, y + 1, x + 11, y + 10], fill=(240, 240, 250))
    x, y = cel(6)
    d.polygon([(x, y + 15), (x + 8, y + 1), (x + 15, y + 15)], fill=(70, 100, 140))
    d.polygon([(x + 6, y + 4), (x + 8, y + 1), (x + 10, y + 4)], fill=(230, 230, 240))
    x, y = caixa(7, (8, 8, 24))
    d.point([(x + 3, y + 4), (x + 12, y + 10)], fill=(255, 255, 200))
    d.point((x + 8, y + 13), fill=(160, 160, 255))
    x, y = cel(8)
    d.ellipse([x + 1, y + 1, x + 14, y + 14], fill=(110, 90, 80), outline=(60, 50, 40))
    d.ellipse([x + 4, y + 4, x + 7, y + 7], fill=(80, 65, 55))
    # 9 piso da masmorra, 10 parede da masmorra, 11 madeira (plataforma), 12 piso da arena
    x, y = caixa(9, (70, 60, 80))
    d.rectangle([x, y, x + 15, y + 15], outline=(55, 45, 65))
    x, y = caixa(10, (50, 50, 60), (25, 25, 30))
    d.line([x, y + 5, x + 15, y + 5], fill=(30, 30, 40))
    d.line([x, y + 11, x + 15, y + 11], fill=(30, 30, 40))
    x, y = caixa(11, (160, 110, 60), (100, 60, 30))
    d.line([x, y + 8, x + 15, y + 8], fill=(100, 60, 30))
    x, y = caixa(12, (150, 150, 160), (90, 90, 100))
    d.rectangle([x, y, x + 15, y + 2], fill=(200, 200, 210))
    # 13 prédio (fundo da luta), 14 janela, 15 tronco, 16 folhas
    caixa(13, (40, 40, 70))
    x, y = caixa(14, (40, 40, 70))
    d.rectangle([x + 4, y + 4, x + 11, y + 11], fill=(250, 220, 90))
    x, y = cel(15)
    d.rectangle([x + 5, y, x + 10, y + 15], fill=(100, 60, 30))
    x, y = cel(16)
    d.ellipse([x, y, x + 15, y + 15], fill=(40, 140, 50))
    # 17 céu da arena (degradê), 18 grade do espaço (parede do túnel)
    x, y = cel(17)
    for i in range(16):
        d.line([x, y + i, x + 15, y + i], fill=(60 + i * 4, 40 + i * 2, 90))
    x, y = caixa(18, (60, 70, 90), (120, 140, 170))
    d.line([x, y, x + 15, y + 15], fill=(120, 140, 170))
    d.line([x + 15, y, x, y + 15], fill=(120, 140, 170))
    dest.parent.mkdir(parents=True, exist_ok=True)
    im.save(dest)


def quadros(pasta: Path, w: int, h: int, desenhos, info: dict) -> None:
    """Grava cada quadro (q00.png, q01.png...) e o sprite.json."""
    pasta.mkdir(parents=True, exist_ok=True)
    for f in pasta.glob("*.png"):
        f.unlink()
    for i, fn in enumerate(desenhos):
        im = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        fn(ImageDraw.Draw(im))
        im.save(pasta / f"q{i:02d}.png")
    (pasta / "sprite.json").write_text(json.dumps(info, ensure_ascii=False, indent=2), encoding="utf-8")


def heroi(d, passo=0, bob=0, pulo=False, espada=0, dano=False):
    pele, roupa, cabelo = (250, 200, 150), (40, 90, 200) if not dano else (230, 60, 60), (90, 50, 20)
    y0 = 2 + bob
    d.rectangle([5, y0, 10, y0 + 5], fill=pele)                 # cabeça
    d.rectangle([5, y0, 10, y0 + 1], fill=cabelo)
    d.point((9, y0 + 3), fill=(0, 0, 0))
    d.rectangle([4, y0 + 6, 11, y0 + 14], fill=roupa)           # corpo
    pe = [(5, 7), (4, 8), (6, 6), (4, 9)][passo % 4] if not pulo else (3, 9)
    d.rectangle([pe[0], y0 + 15, pe[0] + 2, 23], fill=(60, 40, 20))
    d.rectangle([pe[1] + 2, y0 + 15, pe[1] + 4, 23], fill=(60, 40, 20))
    if espada == 1:
        d.line([11, y0 + 4, 11, y0 - 1 if y0 > 1 else 0], fill=(220, 220, 240), width=2)
    elif espada == 2:
        d.line([11, y0 + 9, 15, y0 + 9], fill=(220, 220, 240), width=2)


def gerar(proj: Path) -> None:
    tileset(proj / "assets" / "blocos" / "mundos.png")
    spr = proj / "assets" / "sprites"
    corpo_h = [{"quadro": q, "tipo": "corpo", "x": -5, "y": -22, "w": 10, "h": 22} for q in range(11)]
    quadros(spr / "heroi", 16, 24, [
        lambda d: heroi(d), lambda d: heroi(d, bob=1),
        lambda d: heroi(d, 0), lambda d: heroi(d, 1), lambda d: heroi(d, 2), lambda d: heroi(d, 3),
        lambda d: heroi(d, pulo=True),
        lambda d: heroi(d, espada=1), lambda d: heroi(d, espada=2), lambda d: heroi(d, espada=1),
        lambda d: heroi(d, dano=True),
    ], {"fps": 8, "animacoes": [
        {"nome": "parado", "ini": 0, "n": 2, "fps": 3, "laco": True},
        {"nome": "andar", "ini": 2, "n": 4, "fps": 10, "laco": True},
        {"nome": "pular", "ini": 6, "n": 1, "fps": 1, "laco": True},
        {"nome": "ataque", "ini": 7, "n": 3, "fps": 12, "laco": False},
        {"nome": "dano", "ini": 10, "n": 1, "fps": 1, "laco": True},
    ], "caixas": corpo_h + [{"quadro": 8, "tipo": "golpe", "x": 4, "y": -16, "w": 14, "h": 8}]})

    def slime(d, q):
        if q == 2:
            d.ellipse([0, 8, 15, 11], fill=(120, 230, 120))
            return
        a = 1 if q == 0 else 3
        d.ellipse([1, a, 14, 11], fill=(60, 200, 80), outline=(30, 110, 40))
        d.point([(5, a + 4), (10, a + 4)], fill=(0, 0, 0))
    quadros(spr / "slime", 16, 12, [lambda d: slime(d, 0), lambda d: slime(d, 1), lambda d: slime(d, 2)],
            {"fps": 4, "animacoes": [{"nome": "andar", "ini": 0, "n": 2, "fps": 4, "laco": True},
                                     {"nome": "dano", "ini": 2, "n": 1, "fps": 1, "laco": True}],
             "caixas": [{"quadro": q, "tipo": "corpo", "x": -6, "y": -9, "w": 12, "h": 9} for q in range(3)]})

    def moeda(d, q):
        larg = [3, 2, 1, 2][q]
        d.ellipse([3 - larg, 0, 4 + larg, 7], fill=(250, 210, 40), outline=(180, 130, 20))
    quadros(spr / "moeda", 8, 8, [lambda d, q=q: moeda(d, q) for q in range(4)], {"fps": 8})

    def bandeira(d, q):
        d.rectangle([2, 0, 3, 31], fill=(200, 200, 200))
        d.polygon([(4, 2), (15, 6 + q), (4, 10)], fill=(230, 40, 40))
    quadros(spr / "bandeira", 16, 32, [lambda d: bandeira(d, 0), lambda d: bandeira(d, 1)], {"fps": 4})

    def nave(d, q):
        d.polygon([(2, 3), (21, 8), (2, 13)], fill=(200, 210, 230), outline=(90, 100, 130))
        d.rectangle([10, 6, 14, 10], fill=(60, 160, 240))
        d.polygon([(0, 6), (2 - q, 8), (0, 10)], fill=(255, 160, 40))
    quadros(spr / "nave", 24, 16, [lambda d: nave(d, 0), lambda d: nave(d, 1)],
            {"fps": 12, "animacoes": [{"nome": "parado", "ini": 0, "n": 2, "fps": 12, "laco": True}],
             "caixas": [{"quadro": q, "tipo": "corpo", "x": -8, "y": -12, "w": 16, "h": 8} for q in range(2)]})

    def alien(d, q):
        if q == 2:
            for r, c in [(7, (255, 200, 60)), (4, (255, 90, 30))]:
                d.ellipse([8 - r, 8 - r, 7 + r, 7 + r], fill=c)
            return
        d.ellipse([2, 2, 13, 11], fill=(170, 60, 200), outline=(90, 20, 120))
        d.rectangle([4, 11, 5, 14 - q], fill=(170, 60, 200))
        d.rectangle([10, 11, 11, 13 + q], fill=(170, 60, 200))
        d.point([(5, 6), (10, 6)], fill=(255, 255, 0))
    quadros(spr / "alien", 16, 16, [lambda d: alien(d, 0), lambda d: alien(d, 1), lambda d: alien(d, 2)],
            {"fps": 6, "animacoes": [{"nome": "andar", "ini": 0, "n": 2, "fps": 6, "laco": True},
                                     {"nome": "dano", "ini": 2, "n": 1, "fps": 1, "laco": True}],
             "caixas": [{"quadro": q, "tipo": "corpo", "x": -6, "y": -14, "w": 12, "h": 12} for q in range(3)]})

    def lutador(d, cor, pose, q=0):
        pele, escuro = (240, 190, 140), tuple(max(0, c - 70) for c in cor)
        bx = 24
        y = 4 + (1 if pose == "parado" and q else 0)
        d.ellipse([bx - 6, y, bx + 5, y + 11], fill=pele)                       # cabeça
        d.rectangle([bx - 6, y, bx + 5, y + 3], fill=escuro)
        d.rectangle([bx - 9, y + 12, bx + 8, y + 34], fill=cor)                 # tronco
        # braço da frente
        if pose == "soco" and q == 1:
            d.rectangle([bx + 8, y + 15, bx + 22, y + 20], fill=pele)
            d.rectangle([bx + 20, y + 14, bx + 23, y + 21], fill=escuro)
        else:
            d.rectangle([bx + 6, y + 14, bx + 10, y + 26 - (4 if pose == "soco" else 0)], fill=pele)
        d.rectangle([bx - 11, y + 14, bx - 7, y + 26], fill=pele)               # braço de trás
        # pernas
        if pose == "chute" and q == 1:
            d.rectangle([bx - 8, y + 35, bx - 3, 63], fill=escuro)
            d.rectangle([bx, y + 33, bx + 23, y + 39], fill=escuro)
        elif pose == "pular":
            d.rectangle([bx - 8, y + 35, bx - 2, y + 48], fill=escuro)
            d.rectangle([bx + 1, y + 35, bx + 7, y + 48], fill=escuro)
        else:
            abre = [0, 3, 6, 3][q % 4] if pose == "andar" else 2
            d.rectangle([bx - 8 - abre, y + 35, bx - 3 - abre, 63], fill=escuro)
            d.rectangle([bx + 2 + abre, y + 35, bx + 7 + abre, 63], fill=escuro)
        if pose == "dano":
            d.line([bx - 4, y + 4, bx + 2, y + 8], fill=(255, 255, 255), width=2)

    caixas_l = [{"quadro": q, "tipo": "corpo", "x": -10, "y": -60, "w": 20, "h": 60} for q in range(14)]
    caixas_l += [{"quadro": 8, "tipo": "golpe", "x": 8, "y": -46, "w": 18, "h": 8},
                 {"quadro": 11, "tipo": "golpe", "x": 6, "y": -30, "w": 20, "h": 8}]
    anims_l = [
        {"nome": "parado", "ini": 0, "n": 2, "fps": 3, "laco": True},
        {"nome": "andar", "ini": 2, "n": 4, "fps": 8, "laco": True},
        {"nome": "pular", "ini": 6, "n": 1, "fps": 1, "laco": True},
        {"nome": "ataque", "ini": 7, "n": 3, "fps": 10, "laco": False},
        {"nome": "chute", "ini": 10, "n": 3, "fps": 8, "laco": False},
        {"nome": "dano", "ini": 13, "n": 1, "fps": 1, "laco": True},
    ]
    for nome, cor in (("lutador_azul", (40, 90, 210)), ("lutador_verm", (210, 50, 50))):
        quadros(spr / nome, 48, 64, [
            lambda d, c=cor: lutador(d, c, "parado", 0), lambda d, c=cor: lutador(d, c, "parado", 1),
            *[lambda d, c=cor, q=q: lutador(d, c, "andar", q) for q in range(4)],
            lambda d, c=cor: lutador(d, c, "pular"),
            *[lambda d, c=cor, q=q: lutador(d, c, "soco", q) for q in range(3)],
            *[lambda d, c=cor, q=q: lutador(d, c, "chute", q) for q in range(3)],
            lambda d, c=cor: lutador(d, c, "dano"),
        ], {"fps": 8, "animacoes": anims_l, "caixas": caixas_l})

    mapas = proj / "assets" / "mapas2d"
    mapas.mkdir(parents=True, exist_ok=True)

    def vazio(w, h):
        return [0] * (w * h)

    # ---- plataforma: a floresta ----
    W, H = 100, 15
    fundo, nuvem, chao = vazio(W, H), vazio(W, H), vazio(W, H)
    for x in range(W):
        if x % 6 in (0, 1, 2):
            fundo[11 * W + x] = 6
        if x % 13 in (2, 3):
            nuvem[3 * W + x] = 5
        buraco = x in (20, 21, 45, 46, 47, 70, 71)
        if not buraco:
            chao[13 * W + x] = 1
            chao[14 * W + x] = 2
    for x in range(30, 35):
        chao[10 * W + x] = 11
    for x in range(55, 59):
        chao[9 * W + x] = 11
    for y in (11, 12):
        chao[y * W + 26] = 3
    chao[12 * W + 62] = 4
    objs = [{"tipo": "jogador", "sprite": "heroi", "x": 32, "y": 208}]
    objs += [{"tipo": "inimigo", "sprite": "slime", "x": x * B, "y": 208} for x in (15, 38, 52, 66, 80)]
    objs += [{"tipo": "item", "sprite": "moeda", "x": x * B + 8, "y": 192} for x in range(8, 95, 7)]
    objs += [{"tipo": "item", "sprite": "moeda", "x": x * B + 8, "y": 152} for x in range(31, 34)]
    objs.append({"tipo": "saida", "sprite": "bandeira", "x": 96 * B, "y": 208})
    plat = {"nome": "Floresta", "genero": "plataforma", "bloco": B, "largura": W, "altura": H, "blocos": "mundos",
            "fundo": [110, 170, 240], "camadas": [
                {"nome": "montanhas", "paralaxe": 30, "colide": False, "dados": fundo},
                {"nome": "nuvens", "paralaxe": 50, "colide": False, "dados": nuvem},
                {"nome": "chao", "paralaxe": 100, "colide": True, "dados": chao}], "objetos": objs}

    # ---- visão de cima: a masmorra ----
    W, H = 30, 20
    piso, parede = [9] * (W * H), vazio(W, H)
    for x in range(W):
        parede[x] = parede[(H - 1) * W + x] = 10
    for y in range(H):
        parede[y * W] = parede[y * W + W - 1] = 10
    for y in range(1, 13):
        parede[y * W + 10] = 10
    for y in range(7, H - 1):
        parede[y * W + 20] = 10
    for x in range(12, 18):
        parede[14 * W + x] = 10
    objs = [{"tipo": "jogador", "sprite": "heroi", "x": 48, "y": 64}]
    objs += [{"tipo": "inimigo", "sprite": "slime", "x": x, "y": y, "extra": 2} for x, y in ((120, 250), (260, 90), (380, 200), (420, 280))]
    objs += [{"tipo": "item", "sprite": "moeda", "x": x, "y": y} for x, y in ((90, 200), (230, 60), (300, 260), (440, 60))]
    objs.append({"tipo": "saida", "sprite": "bandeira", "x": 440, "y": 290})
    cima = {"nome": "Masmorra", "genero": "cima", "bloco": B, "largura": W, "altura": H, "blocos": "mundos",
            "fundo": [20, 15, 25], "camadas": [
                {"nome": "piso", "paralaxe": 100, "colide": False, "dados": piso},
                {"nome": "paredes", "paralaxe": 100, "colide": True, "dados": parede}], "objetos": objs}

    # ---- navinha: o espaço ----
    W, H = 160, 15
    ceu, tunel = [7] * (W * H), vazio(W, H)
    for x in range(W):
        tunel[x] = 18
        tunel[(H - 1) * W + x] = 18
        if 60 <= x < 80 and x % 3 == 0:
            tunel[1 * W + x] = 8
            tunel[(H - 2) * W + x] = 8
    objs = [{"tipo": "jogador", "sprite": "nave", "x": 40, "y": 120}]
    for i in range(24):
        objs.append({"tipo": "inimigo", "sprite": "alien", "x": 360 + i * 80, "y": 40 + (i * 37) % 160, "comport": i % 2})
    for x in (900, 1500, 2000):
        objs.append({"tipo": "inimigo", "sprite": "alien", "x": x, "y": 120, "comport": 2, "extra": 30})
    nav = {"nome": "Espaco", "genero": "navinha", "bloco": B, "largura": W, "altura": H, "blocos": "mundos",
           "fundo": [5, 5, 15], "rolagem": 16, "camadas": [
               {"nome": "estrelas", "paralaxe": 40, "colide": False, "dados": ceu},
               {"nome": "tunel", "paralaxe": 100, "colide": True, "dados": tunel}], "objetos": objs}

    # ---- luta: a arena ----
    W, H = 24, 15
    predios, piso = vazio(W, H), vazio(W, H)
    for x in range(W):
        for y in range(H):
            predios[y * W + x] = 17 if y < 6 else (14 if (x % 3 == 1 and y % 2 == 0 and y < 12) else 13)
        piso[13 * W + x] = 12
        piso[14 * W + x] = 3
    luta = {"nome": "Arena", "genero": "luta", "bloco": B, "largura": W, "altura": H, "blocos": "mundos",
            "fundo": [30, 20, 40], "camadas": [
                {"nome": "cidade", "paralaxe": 60, "colide": False, "dados": predios},
                {"nome": "piso", "paralaxe": 100, "colide": True, "dados": piso}],
            "objetos": [{"tipo": "jogador", "sprite": "lutador_azul", "x": 130, "y": 208},
                        {"tipo": "rival", "sprite": "lutador_verm", "x": 250, "y": 208}]}

    for nome, m in (("floresta", plat), ("masmorra", cima), ("espaco", nav), ("arena", luta)):
        (mapas / f"{nome}.json").write_text(json.dumps(m, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")
    (proj / "jogo2d.json").write_text(json.dumps({"titulo": "QUATRO MUNDOS", "fases": ["floresta", "masmorra", "espaco", "arena"]},
                                                 ensure_ascii=False, indent=2), encoding="utf-8")


if __name__ == "__main__":
    gerar(Path(sys.argv[1]))
