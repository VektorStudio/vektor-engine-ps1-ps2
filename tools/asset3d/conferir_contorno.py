"""Compara o contorno de cada quadro pintado com o da vista-guia (IoU), normal e espelhado."""
import sys
import numpy as np
from PIL import Image
guia, pint = sys.argv[1], sys.argv[2]
def masc(p, limiar):
    a = np.asarray(Image.open(p).convert("RGB").resize((1024, 1024), Image.NEAREST)).astype(int)
    return (np.abs(a - 255).sum(2) > limiar)
g, q = masc(guia, 30), masc(pint, 60)
nomes = ["frente (0)", "lado (90)", "costas (180)", "lado (270)"]
ruim = False
for k, (y, x) in enumerate([(0, 0), (0, 512), (512, 0), (512, 512)]):
    a, b = g[y:y+512, x:x+512], q[y:y+512, x:x+512]
    iou = (a & b).sum() / max((a | b).sum(), 1)
    bm = b[:, ::-1]; cx = np.nonzero(a.any(0))[0].mean(); cxb = np.nonzero(bm.any(0))[0].mean()
    bm = np.roll(bm, int(round(cx - cxb)), 1)
    iou_esp = (a & bm).sum() / max((a | bm).sum(), 1)
    # vista simétrica (frente/costas): o espelho empata; só acusa quando ele ganha com folga
    nota = "ESPELHADO?" if iou_esp > iou + 0.02 else ("OK" if iou >= 0.85 else "TORTO")
    ruim |= nota != "OK"
    print(f"{nomes[k]:14s} IoU {iou:.3f} | espelhado {iou_esp:.3f} -> {nota}")
print("REPROVADO" if ruim else "APROVADO")
