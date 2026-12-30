"""A forma 3D de uma imagem pelo Hunyuan3D-2mini (Tencent; Tencent Hunyuan 3D 2.0 Community License: o território exclui
a União Europeia, o Reino Unido e a Coreia do Sul; comercial abaixo de 1 milhão de usuários ativos por mês; quem
distribuir leva o NOTICE de tools/ia/modelos/hunyuan3d-2mini). Aval do usuário de 2026-10-17 (o "2mini" primeiro).

Só a FORMA: a textura do Hunyuan pede uma extensão CUDA (custom_rasterizer) que não roda na placa AMD; a cor sai pelo
caminho que já existe no Studio (IaHumano.CoresPelaVista). Roda no Python da AMD (tools/ia/rocm, ROCm na RX 9060 XT) ou
na CPU, sem internet. O 3º motor de modelagem da Produção IA (DT-140).

Uso: python hunyuan_forma.py --imagem objeto.png --saida malha.obj|malha.json [--json] [--passos 5] [--resolucao 256] [--semente 7]
Com --json, a malha sai no JSON dos outros trabalhadores ({"positions", "faces", "up": "y"}, sem "colors") e nos eixos do
TripoSR (a frente da imagem em +X, o lado esquerdo dela em +Z, Y para cima). O Hunyuan devolve a imagem vista de +Z, com a
direita dela em +X e Y para cima (conferido em 19/10 com uma bola à esquerda e uma caixa alta à direita): o giro é
(x, y, z) -> (z, y, -x). Imprime "PROGRESSO <fração> <texto>" e, no fim, "HUNYUAN OK <vértices> vértices, <faces> faces em
<s> s (<onde>)".

A memória: a atenção padrão do PyTorch da AMD pediu 18,8 GB na placa de 16 GB (51 min, a placa trocando com a RAM);
com TORCH_ROCM_AOTRITON_ENABLE_EXPERIMENTAL=1 (o Studio liga) foram 5,0 GB e ~2 min por rodada (DT-140, docs/IAS_AMD.md).
"""
import argparse
import os
import sys
import time
import types

AQUI = os.path.dirname(os.path.abspath(__file__))
IA = os.path.normpath(os.environ.get("PS1_IA_DIR") or os.path.join(AQUI, "..", "ia"))  # o Studio passa a pasta das IAs
MODELO = "hunyuan3d-2mini"
SUBPASTA = "hunyuan3d-dit-v2-mini-turbo"


def recortar_fundo(img):
    """A imagem sem transparência (a da Produção IA tem o fundo branco): o claro ligado à borda vira transparente. Sem o
    rembg (o modelo padrão dele é não comercial)."""
    import numpy as np
    from PIL import Image
    from scipy import ndimage
    a = np.asarray(img).copy()
    if a[..., 3].min() < 250:
        return img
    claro = a[..., :3].min(axis=2) > 235
    rot, _ = ndimage.label(claro)
    borda = set(np.unique(np.concatenate([rot[0], rot[-1], rot[:, 0], rot[:, -1]]))) - {0}
    fundo = np.isin(rot, list(borda))
    a[..., 3] = np.where(ndimage.binary_dilation(fundo, iterations=1), 0, 255)
    return Image.fromarray(a, "RGBA")


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--imagem", required=True)
    ap.add_argument("--saida", required=True)
    ap.add_argument("--passos", type=int, default=5)
    ap.add_argument("--resolucao", type=int, default=256)
    ap.add_argument("--semente", type=int, default=7)
    ap.add_argument("--json", action="store_true")
    a = ap.parse_args()
    # a atenção que economiza memória (ver acima); quem chama pode desligar com =0
    os.environ.setdefault("TORCH_ROCM_AOTRITON_ENABLE_EXPERIMENTAL", "1")
    pesos = os.path.join(IA, "modelos", MODELO, SUBPASTA, "model.fp16.safetensors")
    if not os.path.isfile(pesos):
        print("HUNYUAN FALTA o modelo em tools/ia/modelos/hunyuan3d-2mini (sh tools/ia_workers/instalar_hunyuan.sh)", file=sys.stderr)
        return 3
    os.environ["HF_HUB_OFFLINE"] = "1"
    os.environ["HY3DGEN_MODELS"] = os.path.join(IA, "modelos")
    sys.path.insert(0, os.path.join(IA, "hunyuan3d"))
    # o pacote importa os pós-processadores, que usam o pymeshlab (GPL); eles não são chamados aqui (a redução da malha
    # é a do Studio), então o módulo entra vazio e o pymeshlab não é instalado
    class _SemPymeshlab(types.ModuleType):
        def __getattr__(self, nome):  # os nomes só aparecem nas anotações de tipo
            if nome.startswith("__"):
                raise AttributeError(nome)
            return type(nome, (), {})
    sys.modules.setdefault("pymeshlab", _SemPymeshlab("pymeshlab"))
    import torch
    from PIL import Image
    from hy3dgen.shapegen import Hunyuan3DDiTFlowMatchingPipeline
    from hy3dgen.shapegen.models import conditioner as cond

    # o codificador de imagem (o DINOv2) do transformers 5 renomeou as peças: o checkpoint (feito no transformers 4)
    # é traduzido na hora de carregar, sem mexer no código da Tencent
    carregar = cond.SingleImageEncoder.load_state_dict

    def traduzido(self, sd, *args, **kwargs):
        novo = {}
        for k, v in sd.items():
            k2 = (k.replace(".attention.attention.query.", ".attention.q_proj.").replace(".attention.attention.key.", ".attention.k_proj.")
                  .replace(".attention.attention.value.", ".attention.v_proj.").replace(".attention.output.dense.", ".attention.o_proj.")
                  .replace(".mlp.weights_out.", ".mlp.down_proj."))
            if ".mlp.weights_in." in k2:
                metade = v.shape[0] // 2  # o SwiGLU antigo: a 1ª metade passa pelo SiLU (o portão), a 2ª multiplica
                novo[k2.replace(".mlp.weights_in.", ".mlp.gate_proj.")] = v[:metade]
                novo[k2.replace(".mlp.weights_in.", ".mlp.up_proj.")] = v[metade:]
                continue
            novo[k2] = v
        alvo = set(self.state_dict().keys())
        return carregar(self, novo if any(k in alvo for k in novo) and not all(k in sd for k in alvo) else sd, *args, **kwargs)
    cond.SingleImageEncoder.load_state_dict = traduzido

    t0 = time.time()
    placa = torch.cuda.is_available()
    disp = "cuda" if placa else "cpu"
    print("PROGRESSO 0.1 carregando o modelo", flush=True)
    pipe = Hunyuan3DDiTFlowMatchingPipeline.from_pretrained(MODELO, subfolder=SUBPASTA, use_safetensors=True, variant="fp16",
                                                            device=disp, dtype=torch.float16 if placa else torch.float32)
    img = recortar_fundo(Image.open(a.imagem).convert("RGBA"))
    print("PROGRESSO 0.3 gerando a forma", flush=True)
    malha = pipe(image=img, num_inference_steps=a.passos, octree_resolution=a.resolucao, num_chunks=20000,
                 generator=torch.manual_seed(a.semente), output_type="trimesh")[0]
    # as peças soltas pequenas (a "sujeira" que flutua em volta) saem: ficam as que têm 2% ou mais das faces
    pecas = malha.split(only_watertight=False)
    if len(pecas) > 1:
        import trimesh
        total = sum(len(p.faces) for p in pecas)
        grandes = [p for p in pecas if len(p.faces) >= 0.02 * total] or [max(pecas, key=lambda p: len(p.faces))]
        print(f"PROGRESSO 0.9 {len(pecas) - len(grandes)} peças soltas tiradas", flush=True)
        malha = trimesh.util.concatenate(grandes)
    os.makedirs(os.path.dirname(os.path.abspath(a.saida)) or ".", exist_ok=True)
    if a.json:
        import json
        import numpy as np
        v = np.asarray(malha.vertices, dtype=np.float64)
        v = np.stack([v[:, 2], v[:, 1], -v[:, 0]], axis=1)  # os eixos do TripoSR (ver acima)
        f = np.asarray(malha.faces, dtype=np.int64)
        with open(a.saida, "w", encoding="utf-8") as fh:
            json.dump({"positions": [round(float(x), 6) for x in v.reshape(-1)], "faces": [int(x) for x in f.reshape(-1)], "up": "y"}, fh)
    else:
        malha.export(a.saida)
    onde = (torch.cuda.get_device_name(0) if placa else "CPU")
    print(f"HUNYUAN OK {len(malha.vertices)} vértices, {len(malha.faces)} faces em {time.time() - t0:.1f} s ({onde})", flush=True)
    return 0


if __name__ == "__main__":
    sys.exit(main())
