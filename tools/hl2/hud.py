"""HL15: o HUD do Xbox para o PS2 (decisão do usuário, 21/11): as fontes e os números do HL2 convertidos, no mesmo lugar
da tela, ajustados para 480p 16:9, com os textos em pt-BR.

As fontes do Xbox são de bitmap (resource/clientscheme.res, "CustomFontFiles": materials/vgui/fonts/*.vbf com a
textura .xtf do mesmo nome). O .vbf foi decifrado em 21/11/2026 no hl2_numbers_38 e no verdana_20:
  - o cabeçalho (22 bytes): "VFNT", a versão (3), a largura e a altura da página (u16, u16), a largura e a altura
    máximas da letra (u16, u16), as flags (u16; 0x40 nos números, 0x41 na Verdana), um u16 e o número de letras (u16);
  - a tabela de 256 bytes: o código do caractere (Latin-1) para a letra (0 = não tem);
  - a letra (14 bytes): x, y, largura, altura (u16) e o A, B, C da largura (s16: o espaço antes, o desenho, o espaço
    depois). Medido: o "0" do hl2_numbers_38 em (3, 1), 13x38, com 2 + 13 + 2.
A Verdana do Xbox tem o Latin-1 inteiro: o Ç, o Ã e o Ú do pt-BR saem com as letras do próprio jogo.

A tela: o HUD do Source fica num espaço de 640x480 que, na tela larga, vira 853,3x480 (a altura manda); "r192" é a
borda direita menos 192 e "c-250" é o meio menos 250. No PS2 (640x448 mostrado em 16:9) um ponto desse espaço vira
0,75 pixel na horizontal e 0,9333 na vertical: a mesma conta vale para a posição, o tamanho e as letras, e na TV a
proporção do Xbox fica.

As texturas das fontes vão em 4 bits de alfa (16 tons, como o PSMT4 com a paleta de alfa); a cor vem do esquema
(o amarelo 255 220 0 do HUD), somada (os números são "additive").

Uso: python tools/hl2/hud.py   (grava 03_CONVERTIDO/hud/: as fontes, o layout.json e os textos)
"""
from __future__ import annotations

import json
import struct
import sys
from pathlib import Path

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from tools.hl2 import config
from tools.hl2.figurantes import ler_kv

LARGURA_VIRTUAL = 480 * 16 / 9   # 853,33
ESCALA_X, ESCALA_Y = 640 / LARGURA_VIRTUAL, 448 / 480
TAM_CAB_VBF, TAM_LETRA_VBF = 22, 14
FOLGA_NUMERO = 4  # o espaço mínimo entre o rótulo e o número, no espaço do HUD

# os textos do HUD em pt-BR (os em inglês vêm do resource/xbox_english.txt do disco)
TEXTOS_PTBR = {
    "Valve_Hud_HEALTH": "SAÚDE", "Valve_Hud_SUIT": "TRAJE", "Valve_Hud_AUX_POWER": "ENERGIA AUX.",
    "Valve_Hud_AMMO": "MUNIÇÃO", "Valve_Hud_OXYGEN": "OXIGÊNIO", "Valve_Hud_SPRINT": "CORRIDA",
    "Valve_Hud_FLASHLIGHT": "LANTERNA",
}
CAMPOS_X = ("xpos", "wide", "text_xpos", "digit_xpos", "digit2_xpos", "BarInsetX", "BarWidth", "BarChunkWidth",
            "BarChunkGap", "icon_xpos", "text2_xpos")
CAMPOS_Y = ("ypos", "tall", "text_ypos", "digit_ypos", "digit2_ypos", "BarInsetY", "BarHeight", "icon_ypos",
            "text2_ypos", "topoffset")


def _pasta_fontes() -> Path:
    return config.ARQUIVOS / "zip0_xbox" / "materials" / "vgui" / "fonts"


def ler_vbf(d: bytes) -> dict:
    if d[:4] != b"VFNT":
        raise ValueError("não é um .vbf (VFNT)")
    versao, pw, ph, mw, mh, flags, _x, n = struct.unpack_from("<IHHHHHHH", d, 4)
    if versao != 3:
        raise ValueError(f".vbf versão {versao}; medido só na 3")
    if len(d) != TAM_CAB_VBF + 256 + n * TAM_LETRA_VBF:
        raise ValueError(f".vbf com {len(d)} bytes para {n} letras")
    mapa = d[TAM_CAB_VBF:TAM_CAB_VBF + 256]
    letras = {}
    for codigo in range(256):
        g = mapa[codigo]
        if g:
            x, y, w, h, a, b, c = struct.unpack_from("<HHHHhhh", d, TAM_CAB_VBF + 256 + g * TAM_LETRA_VBF)
            letras[chr(codigo)] = {"x": x, "y": y, "w": w, "h": h, "a": a, "b": b, "c": c}
    return {"pagina": [pw, ph], "maximo": [mw, mh], "flags": flags, "letras": letras}


def converter_fontes() -> dict:
    """As fontes em 03_CONVERTIDO/hud/fontes: <nome>.json (as letras) e <nome>.png (branco com o alfa em 4 bits)."""
    import numpy as np
    from PIL import Image

    from tools.hl2.texturas import xtf_para_png
    destino = config.CONVERTIDO / "hud" / "fontes"
    destino.mkdir(parents=True, exist_ok=True)
    saida = {}
    for vbf in sorted(_pasta_fontes().glob("*.vbf")):
        fonte = ler_vbf(vbf.read_bytes())
        cru = destino / f"{vbf.stem}_original.png"
        xtf_para_png(vbf.with_suffix(".xtf"), cru)
        im = Image.open(cru).convert("RGBA")
        arr = np.asarray(im, dtype=np.float32)
        # a letra é o alfa; numa textura sem alfa (tudo 255), a luminância
        alfa = arr[..., 3] if arr[..., 3].min() < 255 else arr[..., :3].mean(axis=2)
        alfa4 = (np.round(alfa / 255 * 15) * 17).astype(np.uint8)
        rgba = np.dstack([np.full_like(alfa4, 255)] * 3 + [alfa4])
        Image.fromarray(rgba, "RGBA").save(destino / f"{vbf.stem}.png")
        cru.unlink()
        fonte["textura"] = f"{vbf.stem}.png"
        fonte["bits_alfa"] = 4
        fonte["bytes_no_ps2"] = im.width * im.height // 2
        (destino / f"{vbf.stem}.json").write_text(json.dumps(fonte, ensure_ascii=False), encoding="utf-8")
        saida[vbf.stem] = {"letras": len(fonte["letras"]), "pagina": fonte["pagina"], "bytes_no_ps2": fonte["bytes_no_ps2"]}
    return saida


def _numero(valor: str, eixo: str) -> float:
    v = valor.strip()
    total = LARGURA_VIRTUAL if eixo == "x" else 480.0
    if v.startswith("r"):
        return total - float(v[1:])
    if v.startswith("c"):
        return total / 2 + float(v[1:] or 0)
    return float(v)


def esquema() -> dict:
    """As cores e as fontes do clientscheme.res: {"cores": {nome: [r, g, b, a]}, "fontes": {nome: {custom, escala,
    somar}}, "arquivos": {custom: arquivo .vbf}}."""
    kv = ler_kv((config.ARQUIVOS / "zip0_xbox" / "resource" / "clientscheme.res").read_text(encoding="latin-1"))
    raiz = kv.get("scheme", kv)
    cores = {}
    for bloco in ("colors", "basesettings"):
        for nome, val in (raiz.get(bloco) or {}).items():
            if isinstance(val, str) and len(val.split()) == 4:
                cores[nome] = [int(x) for x in val.split()]
    fontes = {}
    for nome, val in (raiz.get("fonts") or {}).items():
        um = val.get("1") if isinstance(val, dict) else None
        if um and "custom" in um:
            fontes[nome] = {"custom": um["custom"].lower(), "escala": [float(um.get("scalex", 1)), float(um.get("scaley", 1))],
                            "somar": um.get("additive") == "1"}
    arquivos = {k: Path(v).stem for k, v in (raiz.get("customfontfiles") or {}).items()}
    return {"cores": cores, "fontes": fontes, "arquivos": arquivos}


def layout() -> dict:
    """O hudlayout.res do Xbox na tela do PS2 (640x448): cada campo de posição e tamanho convertido, o resto como está."""
    kv = ler_kv((config.ARQUIVOS / "zip0_xbox" / "scripts" / "hudlayout.res").read_text(encoding="latin-1"))
    raiz = next(iter(kv.values())) if len(kv) == 1 else kv
    saida = {}
    for nome, campos in raiz.items():
        if not isinstance(campos, dict):
            continue
        item = {}
        for k, v in campos.items():
            kn = next((c for c in CAMPOS_X + CAMPOS_Y if c.lower() == k), None)
            if kn in CAMPOS_X:
                item[kn] = round(_numero(v, "x" if kn == "xpos" else "-") * ESCALA_X, 2) if kn == "xpos" else round(float(v) * ESCALA_X, 2)
            elif kn in CAMPOS_Y:
                item[kn] = round(_numero(v, "y") * ESCALA_Y, 2) if kn == "ypos" else round(float(v) * ESCALA_Y, 2)
            else:
                item[k] = v
        saida[nome] = item
    return saida


def converter() -> dict:
    fontes = converter_fontes()
    sch = esquema()
    lay = layout()
    textos_en = {}
    t = (config.ARQUIVOS / "zip0_xbox" / "resource" / "xbox_english.txt").read_text(encoding="utf-16")
    import re
    for chave in TEXTOS_PTBR:
        m = re.search(rf'"{chave}"\s+"([^"]*)"', t)
        textos_en[chave] = m.group(1) if m else None
    # a largura de cada rótulo em pt-BR (no espaço do HUD), para a engine pôr o número depois dele quando não cabe
    from PIL import Image
    medidor = Desenho(Image.new("RGB", (8, 8)))
    larguras = {k: round(medidor.texto(0, 0, v, "Default", (0, 0, 0, 0), so_medir=True), 2) for k, v in TEXTOS_PTBR.items()}
    saida = {"tela": {"largura": 640, "altura": 448, "proporcao": "16:9", "escala_x": round(ESCALA_X, 5),
                      "escala_y": round(ESCALA_Y, 5)},
             "rotulos_ptbr": {"largura_no_espaco_do_hud": larguras, "folga_ate_o_numero": FOLGA_NUMERO,
                              "_leia": "número em max(digit_xpos, text_xpos + largura + folga)"},
             "esquema": sch, "layout": lay, "textos": {k: {"en": textos_en[k], "pt_br": v} for k, v in TEXTOS_PTBR.items()},
             "_leia": "tools/hl2/hud.py: o HUD do Xbox no 640x448 16:9 (os campos de posição e tamanho já convertidos)."}
    destino = config.CONVERTIDO / "hud" / "hud.json"
    destino.write_text(json.dumps(saida, ensure_ascii=False, indent=1), encoding="utf-8")
    return {"fontes": fontes, "elementos": len(lay), "textos": len(TEXTOS_PTBR), "destino": destino.as_posix()}


class Desenho:
    """Desenha o HUD sobre uma imagem (PIL RGB): a do PS2 (640x448, as escalas do porte) ou a de referência do Xbox
    (853x480, escala 1)."""

    def __init__(self, imagem, escala_x: float = ESCALA_X, escala_y: float = ESCALA_Y) -> None:
        import numpy as np
        self.np = np
        self.img = np.asarray(imagem.convert("RGB"), dtype=np.float32).copy()
        self.ex, self.ey = escala_x, escala_y
        self.sch = esquema()
        self._fontes: dict = {}

    def _fonte(self, nome_esquema: str):
        from PIL import Image
        f = self.sch["fontes"][nome_esquema.lower()]  # o ler_kv deixa as chaves em minúsculas
        arq = self.sch["arquivos"][f["custom"]]
        if arq not in self._fontes:
            pasta = config.CONVERTIDO / "hud" / "fontes"
            dados = json.loads((pasta / f"{arq}.json").read_text(encoding="utf-8"))
            alfa = self.np.asarray(Image.open(pasta / dados["textura"]), dtype=self.np.float32)[..., 3] / 255.0
            self._fontes[arq] = (dados, alfa)
        return f, *self._fontes[arq]

    def retangulo(self, x, y, w, h, cor) -> None:
        r, g, b, a = cor
        x0, y0 = int(round(x * self.ex)), int(round(y * self.ey))
        x1, y1 = int(round((x + w) * self.ex)), int(round((y + h) * self.ey))
        reg = self.img[max(y0, 0):y1, max(x0, 0):x1]
        reg[:] = reg * (1 - a / 255) + self.np.array([r, g, b]) * (a / 255)

    def texto(self, x, y, texto: str, nome_fonte: str, cor, so_medir: bool = False) -> float:
        """Escreve com a fonte do esquema na posição do espaço do HUD; devolve a largura (no espaço do HUD)."""
        from PIL import Image
        f, dados, alfa = self._fonte(nome_fonte)
        sx, sy = f["escala"]
        cx = x
        r, g, b, a = cor
        for ch in texto:
            L = dados["letras"].get(ch) or dados["letras"].get(ch.upper())
            if L is None:
                cx += dados["maximo"][0] * sx * 0.5
                continue
            cx += L["a"] * sx
            if so_medir:
                cx += (L["b"] + L["c"]) * sx
                continue
            recorte = alfa[L["y"]:L["y"] + L["h"], L["x"]:L["x"] + L["w"]]
            w = max(1, int(round(L["w"] * sx * self.ex)))
            h = max(1, int(round(L["h"] * sy * self.ey)))
            m = self.np.asarray(Image.fromarray((recorte * 255).astype(self.np.uint8)).resize((w, h), Image.BILINEAR),
                                dtype=self.np.float32) / 255.0 * (a / 255)
            x0, y0 = int(round(cx * self.ex)), int(round(y * self.ey))
            alt, larg = self.img.shape[:2]
            if 0 <= x0 and x0 + w <= larg and 0 <= y0 and y0 + h <= alt:
                reg = self.img[y0:y0 + h, x0:x0 + w]
                if f["somar"]:
                    reg += m[..., None] * self.np.array([r, g, b])
                else:
                    reg[:] = reg * (1 - m[..., None]) + m[..., None] * self.np.array([r, g, b])
            cx += (L["b"] + L["c"]) * sx
        return cx - x

    def imagem(self):
        from PIL import Image
        return Image.fromarray(self.np.clip(self.img, 0, 255).astype(self.np.uint8))


def desenhar_hud(imagem, saude: int, traje: int, energia: float, textos: dict[str, str], ps2: bool = True):
    """O HUD do capítulo 1 (a saúde, o traje e a energia auxiliar) com os campos do hudlayout.res do Xbox."""
    kv = ler_kv((config.ARQUIVOS / "zip0_xbox" / "scripts" / "hudlayout.res").read_text(encoding="latin-1"))
    raiz = next(iter(kv.values())) if len(kv) == 1 else kv
    d = Desenho(imagem, *((ESCALA_X, ESCALA_Y) if ps2 else (1.0, 1.0)))
    cores = d.sch["cores"]
    fg, bg = cores["fgcolor"], cores["bgcolor"]
    for nome, chave, valor in (("hudhealth", "Valve_Hud_HEALTH", saude), ("hudsuit", "Valve_Hud_SUIT", traje)):
        c = {k: v for k, v in raiz[nome].items()}
        x, y = _numero(c["xpos"], "x"), _numero(c["ypos"], "y")
        d.retangulo(x, y, float(c["wide"]), float(c["tall"]), bg)
        larg = d.texto(x + float(c["text_xpos"]), y + float(c["text_ypos"]), textos[chave], "Default", fg)
        # o rótulo em pt-BR é mais comprido que o inglês ("TRAJE" contra "SUIT"): o número começa depois dele
        dx = max(float(c["digit_xpos"]), float(c["text_xpos"]) + larg + FOLGA_NUMERO)
        d.texto(x + dx, y + float(c["digit_ypos"]), str(valor), "HudNumbers", fg)
    c = raiz["hudsuitpower"]
    x, y = _numero(c["xpos"], "x"), _numero(c["ypos"], "y")
    d.retangulo(x, y, float(c["wide"]), float(c["tall"]), bg)
    alta = [int(v) for v in c.get("auxpowerhighcolor", "255 220 0 220").split()]
    larg_bloco, vao = float(c.get("barchunkwidth", 6)), float(c.get("barchunkgap", 3))
    bx, by = x + float(c["barinsetx"]), y + float(c["barinsety"])
    n = int(float(c["barwidth"]) // (larg_bloco + vao))
    for k in range(n):
        cor = alta if k < n * energia else alta[:3] + [int(c.get("auxpowerdisabledalpha", 70))]
        d.retangulo(bx + k * (larg_bloco + vao), by, larg_bloco, float(c["barheight"]), cor)
    d.texto(x + float(c.get("text_xpos", 8)), y + float(c.get("text_ypos", 4)), textos["Valve_Hud_AUX_POWER"], "Default", alta)
    return d.imagem()


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    print(json.dumps(converter(), ensure_ascii=False, indent=1))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
