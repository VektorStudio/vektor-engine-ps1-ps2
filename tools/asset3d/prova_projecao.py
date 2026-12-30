"""Prova de ida e volta do nó comfyui_psx_projecao: as vistas pintadas com a cor = a posição 3D -> a projeção -> cada
texel tem de receber a cor da própria posição (erro médio < 0,02, p95 < 0,06), com e sem as vistas de perto da cabeça.
Malha: um elipsoide com UV em latitude/longitude. Roda com o Python do ComfyUI (torch e os nós de malha dele):

    <ComfyUI>/../python_embeded/python.exe tools/asset3d/prova_projecao.py [<pasta do ComfyUI>]
"""
import sys, os, json
AQUI = os.path.dirname(os.path.abspath(__file__))
CU = sys.argv[1] if len(sys.argv) > 1 else os.environ.get("COMFYUI", r"<COMFYUI_DIR>")
sys.path.insert(0, CU); os.chdir(CU)
sys.argv = [sys.argv[0], "--cpu"]
import numpy as np, torch
import importlib.util
spec = importlib.util.spec_from_file_location("psx", os.path.join(AQUI, "comfyui_psx_projecao", "__init__.py"))
psx = importlib.util.module_from_spec(spec); spec.loader.exec_module(psx)
from comfy_api.latest._util.geometry_types import MESH

# esfera achatada (elipsoide) com UV em lat/long, costura duplicada
nu, nv = 48, 24
vs, uvs = [], []
for j in range(nv + 1):
    t = np.pi * j / nv
    for i in range(nu + 1):
        p = 2 * np.pi * i / nu
        vs.append([0.4 * np.sin(t) * np.sin(p), 1.0 * np.cos(t), 0.3 * np.sin(t) * np.cos(p)])
        uvs.append([i / nu, j / nv])
fs = []
for j in range(nv):
    for i in range(nu):
        a = j * (nu + 1) + i; b = a + 1; c = a + nu + 1; d = c + 1
        fs += [[a, c, b], [b, c, d]]
v = np.array(vs); f = np.array(fs); uv = np.array(uvs, dtype=np.float32)
mesh = MESH(torch.tensor(v, dtype=torch.float32)[None], torch.tensor(f)[None], uvs=torch.tensor(uv)[None])

lo, hi = v.min(0), v.max(0)
cor = lambda p: (p - lo) / (hi - lo)
vistas, sil, grade, camj = psx.PSXVistasGuia().executar(mesh, 256, "0,90,180,270", 1.1)["result"]
cam = json.loads(camj)
# "pintor perfeito": cada pixel recebe a cor da posição 3D que a câmera vê ali
pint = []
for a in cam["angulos"]:
    zb, fid = psx._zbuffer(v, f, cam, a, 256)
    img = np.ones((256, 256, 3)); m = fid >= 0
    ys, xs = np.nonzero(m)
    frente, direita, cima = psx._eixos(a)
    c = np.array(cam["centro"])
    px = ((xs + 0.5) / 256 - 0.5) * cam["escala"]; py = (0.5 - (ys + 0.5) / 256) * cam["escala"]
    p = c + px[:, None] * direita + py[:, None] * cima + zb[m][:, None] * frente
    img[m] = cor(p)
    pint.append(img)
tex, cob = psx.PSXProjetarVistas().executar(mesh, torch.tensor(np.stack(pint)).float(), camj, 256, 4.0, 0.01)
tex, cob = tex[0].numpy(), cob[0].numpy() > 0.5

from comfy_extras.nodes_mesh_postprocess import _rasterize_uv_barycentric
fi, bary, cov = [t.cpu().numpy() for t in _rasterize_uv_barycentric(f, uv, 256)]
pos = (v[f[fi[cov]]] * bary[cov][..., None]).sum(1)
erro = np.abs(tex[cov] - cor(pos)).max(1)
vis = cob[cov]
print("texels na UV:", cov.sum(), "| vistos por alguma câmera: %.1f%%" % (100 * vis.mean()))
print("erro de cor nos vistos: médio %.4f | p95 %.4f | máx %.4f" % (erro[vis].mean(), np.percentile(erro[vis], 95), erro[vis].max()))
print("erro nos não vistos (preenchidos pela vizinhança): médio %.4f" % (erro[~vis].mean() if (~vis).any() else 0))
print("APROVADO" if erro[vis].mean() < 0.02 and np.percentile(erro[vis], 95) < 0.06 else "REPROVADO")

# 2ª prova: vistas de perto (foco na "cabeça" = topo da elipsoide) com peso extra
def pintar(cam, res):
    out = []
    for a in cam["angulos"]:
        zb, fid = psx._zbuffer(v, f, cam, a, res)
        img = np.ones((res, res, 3)); m = fid >= 0
        ys, xs = np.nonzero(m)
        frente, direita, cima = psx._eixos(a)
        c = np.array(cam["centro"])
        px = ((xs + 0.5) / res - 0.5) * cam["escala"]; py = (0.5 - (ys + 0.5) / res) * cam["escala"]
        img[m] = cor(c + px[:, None] * direita + py[:, None] * cima + zb[m][:, None] * frente)
        out.append(img)
    return torch.tensor(np.stack(out)).float()
_, _, _, camc = psx.PSXVistasGuia().executar(mesh, 256, "0,90,180,270", 1.1, "cabeca")["result"]
tex2, cob2 = psx.PSXProjetarVistas().executar(mesh, torch.tensor(np.stack(pint)).float(), camj, 256, 4.0, 0.01,
                                              pintar(json.loads(camc), 256), camc, 20.0)
tex2, cob2 = tex2[0].numpy(), cob2[0].numpy() > 0.5
erro2 = np.abs(tex2[cov] - cor(pos)).max(1); vis2 = cob2[cov]
print("COM FOCO: erro médio %.4f | p95 %.4f" % (erro2[vis2].mean(), np.percentile(erro2[vis2], 95)))
print("APROVADO (foco)" if erro2[vis2].mean() < 0.02 and np.percentile(erro2[vis2], 95) < 0.06 else "REPROVADO (foco)")
