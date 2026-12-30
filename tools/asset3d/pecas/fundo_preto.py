# fundo branco (ligado às bordas) -> preto; recorte quadrado 1024 com margem
import sys
from PIL import Image, ImageDraw
import numpy as np
from collections import deque
src, dst = sys.argv[1], sys.argv[2]
im = Image.open(src).convert("RGB"); a = np.asarray(im).astype(int)
h, w, _ = a.shape
claro = (a.min(axis=2) > 235)
fundo = np.zeros((h, w), bool); q = deque()
for x in range(w):
    for y in (0, h-1):
        if claro[y, x]: fundo[y, x] = True; q.append((y, x))
for y in range(h):
    for x in (0, w-1):
        if claro[y, x] and not fundo[y, x]: fundo[y, x] = True; q.append((y, x))
while q:
    y, x = q.popleft()
    for dy, dx in ((1,0),(-1,0),(0,1),(0,-1)):
        ny, nx = y+dy, x+dx
        if 0 <= ny < h and 0 <= nx < w and claro[ny, nx] and not fundo[ny, nx]:
            fundo[ny, nx] = True; q.append((ny, nx))
# anti-serrilhado: pixels de borda quase brancos vizinhos ao fundo também saem
b = a.copy(); b[fundo] = 0
ys, xs = np.where(~fundo); y0, y1, x0, x1 = ys.min(), ys.max(), xs.min(), xs.max()
fig = Image.fromarray(b.astype(np.uint8)).crop((x0, y0, x1+1, y1+1))
lado = int(max(fig.size) * 1.08)
out = Image.new("RGB", (lado, lado), (0, 0, 0))
out.paste(fig, ((lado - fig.size[0]) // 2, (lado - fig.size[1]) // 2))
out.resize((1024, 1024), Image.LANCZOS).save(dst)
print("ok", fig.size, "->", dst)
