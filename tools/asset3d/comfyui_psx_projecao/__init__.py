"""Nós PSX: vistas-guia de uma malha e projeção de vistas pintadas na textura UV.

Tudo em numpy/torch na CPU (sem CUDA, sem nvdiffrast): roda em placa AMD.
Câmeras ortográficas girando em volta do eixo Y (Y para cima, frente do modelo em +Z).
Ângulo a: a câmera fica na direção (sin a, 0, cos a) olhando para o centro.
"""
import json
import os
import numpy as np
import torch

import folder_paths
from comfy_api.latest._util.geometry_types import File3D
from comfy_extras.nodes_mesh_postprocess import _normalize_uvs_to_unit, _rasterize_uv_barycentric


def _malha(mesh):
    v = mesh.vertices[0]
    f = mesh.faces[0]
    if mesh.vertex_counts is not None:
        v = v[: int(mesh.vertex_counts[0])]
        f = f[: int(mesh.face_counts[0])]
    return v.detach().cpu().double().numpy(), f.detach().cpu().long().numpy()


def _camera(v, angulos, margem, foco="corpo"):
    if foco == "cabeca":
        # cabeça e pescoço: os 15% de cima da altura (adulto ~7,5 cabeças); a câmera fecha nela
        topo, base = v[:, 1].max(), v[:, 1].min()
        v = v[v[:, 1] > topo - 0.15 * (topo - base)]
    lo, hi = v.min(0), v.max(0)
    centro = (lo + hi) / 2
    raio_h = np.sqrt(((v[:, [0, 2]] - centro[[0, 2]]) ** 2).sum(1)).max()
    escala = max(2 * raio_h, hi[1] - lo[1]) * margem
    return {"centro": centro.tolist(), "escala": float(escala), "angulos": [float(a) for a in angulos]}


def _eixos(a):
    r = np.radians(a)
    frente = np.array([np.sin(r), 0.0, np.cos(r)])   # do centro para a câmera
    direita = np.array([np.cos(r), 0.0, -np.sin(r)])
    cima = np.array([0.0, 1.0, 0.0])
    return frente, direita, cima


def _projetar(p, cam, a, res):
    """Pontos 3D -> (x, y) em pixels e profundidade (maior = mais perto da câmera)."""
    frente, direita, cima = _eixos(a)
    d = p - np.array(cam["centro"])
    x = (d @ direita / cam["escala"] + 0.5) * res
    y = (0.5 - d @ cima / cam["escala"]) * res
    return x, y, d @ frente


def _zbuffer(v, f, cam, a, res):
    """Rasteriza a malha na tela: profundidade e face de cada pixel (-inf / -1 = vazio)."""
    x, y, z = _projetar(v, cam, a, res)
    zb = np.full((res, res), -np.inf)
    fid = np.full((res, res), -1, dtype=np.int64)
    tx, ty, tz = x[f], y[f], z[f]
    for i in range(len(f)):
        x0, x1, x2 = tx[i]; y0, y1, y2 = ty[i]
        den = (y1 - y2) * (x0 - x2) + (x2 - x1) * (y0 - y2)
        if abs(den) < 1e-12:
            continue
        xa, xb = max(int(np.floor(min(tx[i]))), 0), min(int(np.ceil(max(tx[i]))), res - 1)
        ya, yb = max(int(np.floor(min(ty[i]))), 0), min(int(np.ceil(max(ty[i]))), res - 1)
        if xa > xb or ya > yb:
            continue
        xs, ys = np.meshgrid(np.arange(xa, xb + 1) + 0.5, np.arange(ya, yb + 1) + 0.5)
        b0 = ((y1 - y2) * (xs - x2) + (x2 - x1) * (ys - y2)) / den
        b1 = ((y2 - y0) * (xs - x2) + (x0 - x2) * (ys - y2)) / den
        b2 = 1 - b0 - b1
        dentro = (b0 >= -1e-6) & (b1 >= -1e-6) & (b2 >= -1e-6)
        zz = b0 * tz[i][0] + b1 * tz[i][1] + b2 * tz[i][2]
        bloco = zb[ya:yb + 1, xa:xb + 1]
        ganha = dentro & (zz > bloco)
        bloco[ganha] = zz[ganha]
        fid[ya:yb + 1, xa:xb + 1][ganha] = i
    return zb, fid


def _normais_faces(v, f):
    n = np.cross(v[f[:, 1]] - v[f[:, 0]], v[f[:, 2]] - v[f[:, 0]])
    return n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)


def _amostrar(img, x, y):
    """Leitura bilinear de img [H,W,3] nos pontos (x, y) em pixels."""
    h, w = img.shape[:2]
    x = np.clip(x - 0.5, 0, w - 1.001); y = np.clip(y - 0.5, 0, h - 1.001)
    x0, y0 = np.floor(x).astype(int), np.floor(y).astype(int)
    fx, fy = (x - x0)[:, None], (y - y0)[:, None]
    return (img[y0, x0] * (1 - fx) * (1 - fy) + img[y0, x0 + 1] * fx * (1 - fy)
            + img[y0 + 1, x0] * (1 - fx) * fy + img[y0 + 1, x0 + 1] * fx * fy)


def _dilatar(tex, ok, passos):
    """Espalha a cor dos texels pintados para os vizinhos vazios (costuras e buracos)."""
    tex, ok = tex.copy(), ok.copy()
    for _ in range(passos):
        if ok.all():
            break
        soma = np.zeros_like(tex); cont = np.zeros(ok.shape)
        for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (-1, 1), (1, -1), (1, 1)):
            s = np.roll(np.roll(ok, dy, 0), dx, 1)
            soma += np.roll(np.roll(tex, dy, 0), dx, 1) * s[..., None]
            cont += s
        novo = (~ok) & (cont > 0)
        tex[novo] = soma[novo] / cont[novo][:, None]
        ok = ok | novo
    return tex, ok


class PSXVistasGuia:
    """Fotos da malha em argila cinza, uma por ângulo, + a grade 2x2 para o pintor (NanoBanana)."""

    @classmethod
    def INPUT_TYPES(cls):
        return {"required": {
            "mesh": ("MESH",),
            "resolucao": ("INT", {"default": 512, "min": 128, "max": 2048, "step": 64}),
            "angulos": ("STRING", {"default": "0,90,180,270"}),
            "margem": ("FLOAT", {"default": 1.1, "min": 1.0, "max": 2.0, "step": 0.05}),
        }, "optional": {
            "foco": (["corpo", "cabeca"], {"default": "corpo"}),
        }}

    RETURN_TYPES = ("IMAGE", "MASK", "IMAGE", "STRING")
    RETURN_NAMES = ("vistas", "silhuetas", "grade_2x2", "camera_json")
    FUNCTION = "executar"
    CATEGORY = "PSX"
    OUTPUT_NODE = True  # devolve a câmera no /history (quem conduz pela API precisa dela)

    def executar(self, mesh, resolucao, angulos, margem, foco="corpo"):
        v, f = _malha(mesh)
        angs = [float(a) for a in angulos.split(",") if a.strip()]
        cam = _camera(v, angs, margem, foco)
        nf = _normais_faces(v, f)
        luz = np.array([0.3, 0.6, 1.0]); luz /= np.linalg.norm(luz)
        vistas, masks = [], []
        for a in angs:
            zb, fid = _zbuffer(v, f, cam, a, resolucao)
            frente, direita, cima = _eixos(a)
            img = np.ones((resolucao, resolucao, 3))
            m = fid >= 0
            n = nf[fid[m]]
            # luz presa à câmera: mesma leitura de forma em todas as vistas
            ln = luz[0] * direita + luz[1] * cima + luz[2] * frente
            tom = 0.35 + 0.6 * np.clip(n @ ln, 0, 1)
            img[m] = tom[:, None] * np.array([0.78, 0.78, 0.78])
            # contorno escuro onde a face muda muito (ajuda o pintor a respeitar a forma)
            borda = np.zeros_like(m)
            for dy, dx in ((0, 1), (1, 0)):
                outro = np.roll(np.roll(m, dy, 0), dx, 1)
                borda |= m != outro
            # o roll dá a volta na imagem: a 1ª linha/coluna compara com a última (linha falsa)
            borda[0, :] = False; borda[:, 0] = False
            img[borda] = 0.15
            vistas.append(img); masks.append(m.astype(np.float32))
        vt = torch.from_numpy(np.stack(vistas)).float()
        grade = vt
        if len(vistas) == 4:
            cima_g = torch.cat([vt[0], vt[1]], 1); baixo_g = torch.cat([vt[2], vt[3]], 1)
            grade = torch.cat([cima_g, baixo_g], 0)[None]
        cj = json.dumps(cam)
        return {"ui": {"text": [cj]}, "result": (vt, torch.from_numpy(np.stack(masks)), grade, cj)}


class PSXProjetarVistas:
    """Cola as vistas pintadas na textura UV: cada texel pega a cor da vista que melhor o enxerga."""

    @classmethod
    def INPUT_TYPES(cls):
        return {"required": {
            "mesh": ("MESH",),
            "vistas": ("IMAGE",),
            "camera_json": ("STRING", {"forceInput": True}),
            "tamanho_textura": ("INT", {"default": 256, "min": 32, "max": 4096, "step": 32}),
            "nitidez": ("FLOAT", {"default": 4.0, "min": 1.0, "max": 16.0, "step": 0.5}),
            "tolerancia_z": ("FLOAT", {"default": 0.01, "min": 0.0, "max": 0.2, "step": 0.001}),
        }, "optional": {
            # vistas de perto (ex.: a cabeça) que mandam na região que enxergam
            "vistas_extra": ("IMAGE",),
            "camera_extra": ("STRING", {"forceInput": True}),
            "peso_extra": ("FLOAT", {"default": 20.0, "min": 1.0, "max": 1000.0, "step": 1.0}),
        }}

    RETURN_TYPES = ("IMAGE", "MASK")
    RETURN_NAMES = ("textura", "cobertura")
    FUNCTION = "executar"
    CATEGORY = "PSX"

    def executar(self, mesh, vistas, camera_json, tamanho_textura, nitidez, tolerancia_z,
                 vistas_extra=None, camera_extra=None, peso_extra=20.0):
        if mesh.uvs is None:
            raise ValueError("A malha não tem UV: passe pelo Unwrap Mesh UVs antes.")
        v, f = _malha(mesh)
        uv = mesh.uvs[0][: v.shape[0]].detach().cpu().numpy()
        uv = _normalize_uvs_to_unit(uv)
        fi, bary, cov = _rasterize_uv_barycentric(f, uv, tamanho_textura)
        fi, bary, cov = fi.cpu().numpy(), bary.cpu().double().numpy(), cov.cpu().numpy()
        H = W = tamanho_textura
        m = cov
        P = (v[f[fi[m]]] * bary[m][..., None]).sum(1)      # posição 3D de cada texel coberto
        N = _normais_faces(v, f)[fi[m]]
        soma = np.zeros((m.sum(), 3)); peso = np.zeros(m.sum())
        jogos = [(vistas, json.loads(camera_json), 1.0)]
        if vistas_extra is not None and camera_extra:
            jogos.append((vistas_extra, json.loads(camera_extra), peso_extra))
        for imgs_t, cam, ganho in jogos:
            imgs = _separar_grade(imgs_t.cpu().double().numpy()[..., :3], cam)
            res_v = imgs.shape[1]
            tol = tolerancia_z * cam["escala"]
            for k, a in enumerate(cam["angulos"]):
                zb, _ = _zbuffer(v, f, cam, a, res_v)
                x, y, z = _projetar(P, cam, a, res_v)
                na_tela = (x >= 0) & (x < res_v) & (y >= 0) & (y < res_v)
                xi = np.clip(x.astype(int), 0, res_v - 1); yi = np.clip(y.astype(int), 0, res_v - 1)
                visivel = (z >= zb[yi, xi] - tol) & na_tela
                frente, _, _ = _eixos(a)
                # só vale o que o pintor pintou: fora o fundo branco e uma faixa de 3 px da borda,
                # onde a cor do fundo vaza para dentro do contorno
                pintado = np.abs(imgs[k] - 1.0).sum(-1) > 0.12
                for _ in range(3):
                    pintado = (pintado & np.roll(pintado, 1, 0) & np.roll(pintado, -1, 0)
                               & np.roll(pintado, 1, 1) & np.roll(pintado, -1, 1))
                w = ganho * np.clip(N @ frente, 0, 1) ** nitidez * visivel * pintado[yi, xi]
                if ganho != 1.0:
                    # vista de perto: o peso cai até zero nos 15% da borda do quadro, para a costura
                    # com as vistas do corpo inteiro sair misturada e não num degrau
                    borda = np.minimum.reduce([x, res_v - x, y, res_v - y]) / (0.15 * res_v)
                    w = w * np.clip(borda, 0, 1)
                soma += _amostrar(imgs[k], x, y) * w[:, None]
                peso += w
        tex = np.zeros((H, W, 3)); ok = np.zeros((H, W), bool)
        boa = peso > 1e-6
        idx = np.argwhere(m)[boa]
        tex[idx[:, 0], idx[:, 1]] = soma[boa] / peso[boa][:, None]
        ok[idx[:, 0], idx[:, 1]] = True
        # buracos dentro da UV (ninguém viu) e a borda das ilhas: puxa a cor vizinha
        tex, _ = _dilatar(tex, ok, max(H, W) // 8)
        return (torch.from_numpy(tex[None]).float(), torch.from_numpy(ok[None].astype(np.float32)))


def _separar_grade(imgs, cam):
    """Uma imagem só com 4 ângulos = a grade 2x2 inteira (frente | 90 / 180 | 270): corta em quatro."""
    if imgs.shape[0] == 1 and len(cam["angulos"]) == 4:
        g = imgs[0]; h2, w2 = g.shape[0] // 2, g.shape[1] // 2
        imgs = np.stack([g[:h2, :w2], g[:h2, w2:2 * w2], g[h2:2 * h2, :w2], g[h2:2 * h2, w2:2 * w2]])
    if imgs.shape[1] != imgs.shape[2]:
        raise ValueError("As vistas precisam ser quadradas (mesma proporção das vistas-guia).")
    return imgs


class PSXCarregarArquivo3D:
    """Abre um .glb/.obj do disco (caminho absoluto ou relativo à pasta input) para o Get 3D Components.
    Serve para a etapa da textura usar a malha SALVA: no ROCm a forma não sai igual duas vezes."""

    @classmethod
    def INPUT_TYPES(cls):
        return {"required": {"caminho": ("STRING", {"default": "3d/modelo.glb"})}}

    RETURN_TYPES = ("FILE_3D",)
    RETURN_NAMES = ("model_3d",)
    FUNCTION = "executar"
    CATEGORY = "PSX"

    @classmethod
    def IS_CHANGED(cls, caminho):
        return os.path.getmtime(cls._resolver(caminho))

    @staticmethod
    def _resolver(caminho):
        if os.path.isabs(caminho):
            return caminho
        return os.path.join(folder_paths.get_input_directory(), caminho)

    def executar(self, caminho):
        p = self._resolver(caminho)
        if not os.path.isfile(p):
            raise FileNotFoundError(f"Arquivo 3D não encontrado: {p}")
        return (File3D(p),)


NODE_CLASS_MAPPINGS = {"PSXVistasGuia": PSXVistasGuia, "PSXProjetarVistas": PSXProjetarVistas,
                       "PSXCarregarArquivo3D": PSXCarregarArquivo3D}
NODE_DISPLAY_NAME_MAPPINGS = {"PSXVistasGuia": "PSX: Vistas-guia da malha",
                              "PSXProjetarVistas": "PSX: Projetar vistas na textura",
                              "PSXCarregarArquivo3D": "PSX: Carregar arquivo 3D"}

# 02/11: o teste do ruído na textura do TRELLIS.2 no AMD (metade dos voxels sai com cor de ruído quando há muitos): com
# PSX_TRELLIS_CHUNK_GB definido, a convolução esparsa do decodificador processa pedaços menores (o padrão é até 0,5 GB).
import os as _os
if _os.environ.get("PSX_TRELLIS_CHUNK_GB"):
    try:
        import comfy.ldm.trellis2.flexgemm as _fg
        _gb = float(_os.environ["PSX_TRELLIS_CHUNK_GB"])
        _fg.get_recommended_chunk_mem = lambda device=None, *a, **k: _gb
        print(f"[PSX] TRELLIS.2: pedaços da convolução esparsa em {_gb} GB")
    except Exception as _e:  # o ComfyUI sem o TRELLIS.2
        print("[PSX] TRELLIS.2: não troquei os pedaços:", _e)

class PSXDecodeTexturaTrellisCPU:
    """02/11: a textura do TRELLIS.2 decodificada na CPU, em fp32. No AMD (ROCm 7.2.1, RX 9060 XT) o decodificador de
    textura na placa devolve NaN em metade dos voxels quando há muitos (a resolução 1024, ou um personagem largo já na
    512): a cor vira ruído. O mesmo código do VaeDecodeTextureTrellis nativo, com a placa trocada pela CPU só aqui."""

    @classmethod
    def INPUT_TYPES(cls):
        return {"required": {"samples": ("LATENT",), "vae": ("VAE",), "shape_subdivides": ("SHAPE_SUBDIVIDES",)}}

    RETURN_TYPES = ("VOXEL",)
    RETURN_NAMES = ("voxel_colors",)
    FUNCTION = "executar"
    CATEGORY = "PSX"

    def executar(self, samples, vae, shape_subdivides):
        import comfy.model_management as mm
        from comfy_extras import nodes_trellis2 as nt2
        cpu = torch.device("cpu")
        modelo = vae.first_stage_model
        tipo = vae.vae_dtype
        antes_dev, antes_prep = mm.get_torch_device, vae.prepare_decode
        try:
            modelo.to(cpu, dtype=torch.float32)
            vae.vae_dtype = torch.float32
            mm.get_torch_device = lambda: cpu
            vae.prepare_decode = lambda *a, **k: None
            with torch.no_grad():
                saida = nt2.VaeDecodeTextureTrellis.execute(samples, vae, shape_subdivides)
        finally:
            mm.get_torch_device, vae.prepare_decode = antes_dev, antes_prep
            vae.vae_dtype = tipo
        voxel = saida.result[0] if hasattr(saida, "result") else saida[0]
        feats = voxel.feats if hasattr(voxel, "feats") else None
        if feats is not None:
            ruins = int((~torch.isfinite(feats)).any(-1).sum())
            print(f"[PSX] textura do TRELLIS.2 na CPU: {feats.shape[0]} voxels, {ruins} com NaN/inf")
        return (voxel,)


NODE_CLASS_MAPPINGS["PSXDecodeTexturaTrellisCPU"] = PSXDecodeTexturaTrellisCPU
NODE_DISPLAY_NAME_MAPPINGS["PSXDecodeTexturaTrellisCPU"] = "PSX: Textura do TRELLIS.2 na CPU"

# 02/11: a divisão das multiplicações grandes no ROCm (o bug do ROCm 7.2 nas RDNA4: a multiplicação de matriz com mais
# de ~524 mil linhas, ou o bmm com mais de 65.536 lotes, devolve números errados sem erro; ROCm/TheRock #9270 e #9552,
# ComfyUI #17401; a ideia do ComfyUI PR #17405, escrita aqui de novo). Na partida, uma multiplicação grande na placa é
# comparada com a da CPU; se der diferente, F.linear, bmm, einsum e matmul (as camadas do TRELLIS.2, a redução qem e o remesh)
# passam a ser feitos em pedaços na placa, com o mesmo cálculo. PSX_GEMM_PEDACO=0 desliga; um número força o tamanho.
def _psx_ligar_divisao():
    import torch
    import torch.nn.functional as F
    if not (torch.cuda.is_available() and getattr(torch.version, "hip", None)):
        return
    forcado = _os.environ.get("PSX_GEMM_PEDACO")
    if forcado == "0":
        print("[PSX] divisão das multiplicações: desligada (PSX_GEMM_PEDACO=0)")
        return
    linhas = 1 << 18
    lotes = 1 << 15
    if forcado:
        linhas = lotes = int(forcado)
    else:
        try:  # o teste do bug: 600 mil linhas na placa contra a CPU
            g = torch.Generator().manual_seed(7)
            a = torch.randn(600_000, 64, generator=g)
            w = torch.randn(64, 64, generator=g)
            ref = a @ w
            gpu = (a.cuda() @ w.cuda()).cpu()
            erro = float((gpu - ref).abs().max())
            del gpu
            torch.cuda.empty_cache()
            if erro < 1e-2:
                print(f"[PSX] divisão das multiplicações: a placa acertou o teste (erro {erro:.2e}); fica desligada")
                return
            print(f"[PSX] divisão das multiplicações: a placa ERROU o teste (erro {erro:.2e}); ligada "
                  f"({linhas} linhas, {lotes} lotes por pedaço)")
        except Exception as e:
            print("[PSX] divisão das multiplicações: o teste falhou, fica ligada por segurança:", e)
    linear0, bmm0, einsum0, matmul0 = F.linear, torch.bmm, torch.einsum, torch.matmul
    conta = {}
    ativo = [0]  # só dentro dos nós afetados (os decodificadores do TRELLIS.2, a redução e o remesh da malha): no
    # transformador da amostragem a divisão só gastava memória (o torch.cat dos pedaços derrubou o ComfyUI em 02/11)

    def linear(x, weight, bias=None):
        if ativo[0] and x.is_cuda and x.dim() >= 2:
            n = x.numel() // max(1, x.shape[-1])
            if n > linhas:
                conta['linear'] = conta.get('linear', 0) + 1
                x2 = x.reshape(n, x.shape[-1])
                out = torch.cat([linear0(x2[s:s + linhas], weight, bias) for s in range(0, n, linhas)])
                return out.reshape(*x.shape[:-1], out.shape[-1])
        return linear0(x, weight, bias)

    def bmm(a, b, *args, **kw):
        if ativo[0] and a.is_cuda and a.dim() == 3 and a.shape[0] > lotes and not args and not kw:
            conta['bmm'] = conta.get('bmm', 0) + 1
            return torch.cat([bmm0(a[s:s + lotes], b[s:s + lotes]) for s in range(0, a.shape[0], lotes)])
        return bmm0(a, b, *args, **kw)

    def einsum(eq, *ops):
        if len(ops) == 1 and isinstance(ops[0], (list, tuple)):
            ops = tuple(ops[0])
        if (ativo[0] and "..." not in eq and "->" in eq and ops and all(torch.is_tensor(o) and o.is_cuda for o in ops)):
            ent, saida = eq.replace(" ", "").split("->")
            partes = ent.split(",")
            c = partes[0][:1]
            n = ops[0].shape[0] if ops[0].dim() else 0
            if (c and saida.startswith(c) and all(p.startswith(c) for p in partes) and n > linhas
                    and all(o.shape[0] == n for o in ops)):
                conta['einsum'] = conta.get('einsum', 0) + 1
                return torch.cat([einsum0(eq, *[o[s:s + linhas] for o in ops]) for s in range(0, n, linhas)])
        return einsum0(eq, *ops)

    def matmul(a, b, *args, **kw):
        # a convolução esparsa do TRELLIS.2 (flexgemm.py) multiplica com torch.matmul, em fatias medidas pela memória,
        # não pelo limite de linhas: com poucos canais a fatia passa das ~524 mil linhas
        if (ativo[0] and torch.is_tensor(a) and a.is_cuda and a.dim() == 2 and a.shape[0] > linhas and torch.is_tensor(b)
                and b.dim() == 2 and not args and not kw):
            conta['matmul'] = conta.get('matmul', 0) + 1
            return torch.cat([matmul0(a[s:s + linhas], b) for s in range(0, a.shape[0], linhas)])
        return matmul0(a, b, *args, **kw)

    F.linear = linear
    torch.nn.functional.linear = linear
    torch.bmm = bmm
    torch.einsum = einsum
    torch.matmul = matmul

    def envolver(cls):
        orig = cls.__dict__.get("execute")
        if orig is None:
            return False
        func = orig.__func__ if isinstance(orig, classmethod) else orig

        def execute(c, *a, **k):
            ativo[0] += 1
            conta.clear()
            try:
                return func(c, *a, **k)
            finally:
                ativo[0] -= 1
                print(f"[PSX] {cls.__name__}: multiplicações divididas {dict(conta) or 'nenhuma'}", flush=True)
        setattr(cls, "execute", classmethod(execute))
        return True

    # as classes vêm do registro do próprio ComfyUI: ele carrega os nós de comfy_extras com o nome do arquivo
    # ("nodes_trellis2"), e um "from comfy_extras import ..." criaria uma 2ª cópia do módulo que ele nunca executa
    import nodes as _nodes
    nomes = []
    for n in ("VaeDecodeShapeTrellis", "VaeDecodeTextureTrellis", "VaeDecodeStructureTrellis2",
              "DecimateMesh", "RemeshMesh", "BakeTextureFromVoxel", "PaintMesh"):
        cls = _nodes.NODE_CLASS_MAPPINGS.get(n)
        if cls is not None and envolver(cls):
            nomes.append(n)
    print("[PSX] divisão das multiplicações só dentro de:", ", ".join(nomes))


try:
    _psx_ligar_divisao()
except Exception as _e:
    print("[PSX] divisão das multiplicações: não liguei:", _e)
