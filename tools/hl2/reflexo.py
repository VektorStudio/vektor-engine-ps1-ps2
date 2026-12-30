"""HL4: o reflexo do cubemap ($envmap) assado na textura, para o tom das paredes ficar como no Xbox sem custo no PS2.

No Source o material LightmappedGeneric com $envmap soma ao pixel o cubemap do lugar vezes a máscara vezes o tint:
    cor = base x luz + cubemap x máscara x $envmaptint
O GS do PS2 só multiplica a textura pela cor do vértice (MODULATE). Para não gastar uma segunda passada, a parte do
reflexo é assada na textura dividida pela luz média do material (a cor do vértice volta a multiplicar no console):
    textura' = base + (cubemap x máscara x tint) / luz_média
Uma textura só por textura de base (a média ponderada pelos triângulos dos cubemaps que a usam), para a VRAM não crescer.

O cubemap do Xbox (o .xtf do pacote do mapa, "c<x>_<y>_<z>") é DXT1 de 32x32 por face; o vtfpp não abre esse arquivo e
a cor média do cabeçalho (a "reflectivity", em 0x20) vem zerada (medido em 20/11 nos 76 cubemaps da
d1_trainstation_01). A cor média sai dos blocos DXT1 decodificados aqui (a ordem dos blocos não muda a média).

A máscara: $normalmapalphaenvmapmask (o alfa do $bumpmap), $basealphaenvmapmask (o alfa da base), $envmapmask (a
luminância da textura da máscara) ou nenhuma (1).
"""
from __future__ import annotations

import struct
from pathlib import Path

XTF_FORMATO_DXT1 = 13


def _565(c: int) -> tuple[float, float, float]:
    return (((c >> 11) & 31) / 31.0, ((c >> 5) & 63) / 63.0, (c & 31) / 31.0)


def media_dxt1(dados: bytes) -> tuple[float, float, float]:
    """A cor média (0 a 1) dos blocos DXT1."""
    soma = [0.0, 0.0, 0.0]
    n = 0
    for o in range(0, len(dados) - 7, 8):
        c0, c1, idx = struct.unpack_from("<HHI", dados, o)
        a, b = _565(c0), _565(c1)
        if c0 > c1:
            pal = (a, b, tuple((2 * a[k] + b[k]) / 3 for k in range(3)), tuple((a[k] + 2 * b[k]) / 3 for k in range(3)))
        else:
            pal = (a, b, tuple((a[k] + b[k]) / 2 for k in range(3)), (0.0, 0.0, 0.0))
        for i in range(16):
            c = pal[(idx >> (2 * i)) & 3]
            soma[0] += c[0]; soma[1] += c[1]; soma[2] += c[2]
        n += 16
    if not n:
        raise ValueError("sem blocos DXT1")
    return (soma[0] / n, soma[1] / n, soma[2] / n)


def media_cubemap(xtf: Path) -> tuple[float, float, float]:
    d = xtf.read_bytes()
    if d[:4] != b"XTF\0":
        raise ValueError(f"{xtf}: não é XTF")
    formato = struct.unpack_from("<i", d, 0x30)[0]
    if formato != XTF_FORMATO_DXT1:
        raise ValueError(f"{xtf}: formato {formato}; medido só o DXT1 (13)")
    inicio = struct.unpack_from("<H", d, 0x1E)[0]
    return media_dxt1(d[inicio:])


def _tint(texto: str | None) -> tuple[float, float, float]:
    if not texto:
        return (1.0, 1.0, 1.0)
    nums = [float(x) for x in texto.replace("[", " ").replace("]", " ").replace("{", " ").replace("}", " ").split()]
    if len(nums) == 1:
        nums *= 3
    if any(v > 1.0 for v in nums):  # a forma {r g b} vem de 0 a 255
        nums = [v / 255.0 for v in nums]
    return (nums[0], nums[1], nums[2])


def contribuicao(vmts, material: str, luz_media: float, cache: dict) -> tuple[tuple[float, float, float], str | None, str] | None:
    """O que o reflexo soma à textura de um material: (cor já dividida pela luz, de onde vem a máscara, o caminho dela).
    None quando o material não tem $envmap com um cubemap do mapa."""
    chaves = vmts.chaves(material)
    env = chaves.get("$envmap", "").replace("\\", "/").lower()
    if not env or env == "env_cubemap":
        return None
    if env not in cache:
        xtf = vmts.achar(f"materials/{env}.xtf")
        cache[env] = media_cubemap(xtf) if xtf else None
    media = cache[env]
    if media is None:
        return None
    tint = _tint(chaves.get("$envmaptint"))
    luz = max(luz_media, 0.25)
    cor = tuple(media[k] * tint[k] / luz for k in range(3))
    if chaves.get("$normalmapalphaenvmapmask", "0") not in ("0", "") and chaves.get("$bumpmap"):
        return cor, "alfa_do_relevo", chaves["$bumpmap"].replace("\\", "/").lower()
    if chaves.get("$basealphaenvmapmask", "0") not in ("0", ""):
        return cor, "alfa_da_base", None
    if chaves.get("$envmapmask"):
        return cor, "mascara", chaves["$envmapmask"].replace("\\", "/").lower()
    return cor, "sem_mascara", None


def assar(base_png: Path, mascara, cor: tuple[float, float, float], destino: Path) -> None:
    """Soma cor x máscara à textura (a máscara: None = 1, ou uma imagem "L" do tamanho da base)."""
    from PIL import Image, ImageChops

    im = Image.open(base_png).convert("RGBA")
    rgb, alfa = im.convert("RGB"), im.getchannel("A")
    camada = Image.new("RGB", im.size, tuple(min(255, int(round(c * 255))) for c in cor))
    if mascara is not None:
        m = mascara.resize(im.size, Image.BILINEAR)
        camada = ImageChops.multiply(camada, Image.merge("RGB", (m, m, m)))
    saida = ImageChops.add(rgb, camada)
    saida.putalpha(alfa)
    destino.parent.mkdir(parents=True, exist_ok=True)
    saida.save(destino)
