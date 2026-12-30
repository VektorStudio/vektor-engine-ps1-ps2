"""O acabamento da textura (o jeito dos jogos de PS2: a luz assada na textura).
    python tools/acabamento.py <tex.png> <ao.png> <saida512.png> <saida256.png>
- tira as manchas da roupa (mediana fora do rosto), mantendo as linhas fortes (a lapela, o contorno);
- multiplica pela oclusão (dobras, axilas, debaixo da lapela e do queixo) e por uma luz que vem de cima."""
import sys
import numpy as np
from PIL import Image, ImageFilter
from scipy import ndimage
tex_p, ao_p, out512, out256 = sys.argv[1:5]
t = np.asarray(Image.open(tex_p).convert("RGB")).astype(np.float32) / 255
L = t.shape[0]
ao = np.asarray(Image.open(ao_p).convert("L").resize((L, L))).astype(np.float32) / 255
zt = np.load(tex_p + ".zt.npy")
# 1) mediana na roupa: some o pontilhado; a cabeça (faixa de cima, metade da esquerda) fica intacta
med = np.asarray(Image.fromarray((t * 255).astype(np.uint8)).filter(ImageFilter.MedianFilter(5))).astype(np.float32) / 255
cab = np.zeros((L, L), bool); cab[: int(0.36 * L), : int(0.67 * L)] = True
lum = t.mean(2); lum_m = med.mean(2)
linha_forte = (lum < lum_m - 0.13)  # traço marcado do desenho (lapela, bolso): fica
roupa = ~cab & ~linha_forte
t2 = np.where(roupa[..., None], med, t)
# 2) a luz assada: oclusão suavizada + de cima para baixo (ombro mais claro, barra da calça mais escura)
ao_s = ndimage.gaussian_filter(ao, 1.2)
ao_s = np.clip(ao_s, 0, 1)
luz = 0.42 + 0.58 * ao_s ** 1.15
alto = np.where(zt >= 0, 0.86 + 0.18 * np.clip(zt, 0, 1), 1.0)
# a pele e o rosto levam menos escurecimento (senão o rosto suja)
k = np.where(cab, 0.45, 1.0)
fator = 1 - k * (1 - luz * alto)
t3 = np.clip(t2 * fator[..., None], 0, 1)
im = Image.fromarray((t3 * 255).astype(np.uint8))
im.save(out512)
im.resize((L // 2, L // 2), Image.LANCZOS).save(out256)
print("[ACABAMENTO OK]", out512, out256)
