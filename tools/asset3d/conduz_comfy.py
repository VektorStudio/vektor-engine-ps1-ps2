"""Conduz o ComfyUI (portátil AMD, http://127.0.0.1:8188) pela API, no fluxo de asset 3D das regras 6 e 7 do CLAUDE.md
(docs em tools/asset3d/LEIAME.md). Mede o pico de memória de vídeo e mostra os erros de cada nó.

  forma:         python conduz_comfy.py forma <imagem_no_input> <faces> <prefixo>
                 a forma pelo Hunyuan3D 2.1 (semente 12345, 30 passos, octree 256) -> output/3d/<prefixo>_crua.glb
  malha_guia:    python conduz_comfy.py malha_guia <glb_rel_input> 0 <prefixo>
                 a malha já reduzida no Blender (input/<glb>) -> UV -> as vistas-guia 2x2 do corpo e da cabeça
  malha_textura: python conduz_comfy.py malha_textura <glb_rel_input> 0 <prefixo> <grade_pintada> <tam> [<grade_cabeca>]
                 as grades pintadas pelo NanoBanana (em input/) projetadas na UV -> output/3d/<prefixo>_texturizada.glb
  textura:       como malha_textura, mas regerando a forma (o ROCm não repete a forma: prefira malha_textura).
"""
import json, sys
import os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from workflows_salvar import salvar
from comfy_cliente import Cliente, Falhou, Recusado
modo, img, faces, prefixo = sys.argv[1], sys.argv[2], int(sys.argv[3]), sys.argv[4]

wf = {
    "1": {"class_type": "ImageOnlyCheckpointLoader", "inputs": {"ckpt_name": "hunyuan_3d_v2.1.safetensors"}},
    "2": {"class_type": "LoadImage", "inputs": {"image": img}},
    "3": {"class_type": "CLIPVisionEncode", "inputs": {"clip_vision": ["1", 1], "image": ["2", 0], "crop": "none"}},
    "4": {"class_type": "Hunyuan3Dv2Conditioning", "inputs": {"clip_vision_output": ["3", 0]}},
    "5": {"class_type": "ModelSamplingAuraFlow", "inputs": {"model": ["1", 0], "shift": 1.0}},
    "6": {"class_type": "EmptyLatentHunyuan3Dv2", "inputs": {"resolution": 4096, "batch_size": 1}},
    "7": {"class_type": "KSampler", "inputs": {"model": ["5", 0], "seed": 12345, "steps": 30, "cfg": 5.0,
          "sampler_name": "euler", "scheduler": "normal", "positive": ["4", 0], "negative": ["4", 1],
          "latent_image": ["6", 0], "denoise": 1.0}},
    "8": {"class_type": "VAEDecodeHunyuan3D", "inputs": {"samples": ["7", 0], "vae": ["1", 2],
          "num_chunks": 8000, "octree_resolution": 256}},
    "9": {"class_type": "VoxelToMesh", "inputs": {"voxel": ["8", 0], "algorithm": "surface net", "threshold": 0.6}},
    "10": {"class_type": "SaveGLB", "inputs": {"mesh": ["9", 0], "filename_prefix": f"3d/{prefixo}_crua"}},
    # DynamicCombo vai achatado na API ("campo" = opção, "campo.sub" = entradas da opção);
    # o modo qem quebra no ROCm (torch.linalg.solve: HIP invalid configuration), então midpoint
    "11": {"class_type": "DecimateMesh", "inputs": {"mesh": ["9", 0], "target_face_count": faces,
           "placement_mode": "midpoint"}},
    "12": {"class_type": "UnwrapMesh", "inputs": {"mesh": ["11", 0], "segmenter": "pec", "resolution": 256,
           "padding": 2, "weld_distance": 0.0}},
    "13": {"class_type": "GetMeshInfo", "inputs": {"mesh": ["12", 0]}},
    "14": {"class_type": "SaveGLB", "inputs": {"mesh": ["13", 0], "filename_prefix": f"3d/{prefixo}_ps1"}},
    "15": {"class_type": "PSXVistasGuia", "inputs": {"mesh": ["12", 0], "resolucao": 512,
           "angulos": "0,90,180,270", "margem": 1.1}},
    "16": {"class_type": "SaveImage", "inputs": {"images": ["15", 2], "filename_prefix": f"psx/{prefixo}_guia"}},
}
if modo in ("malha_guia", "malha_textura"):
    # malha já reduzida no Blender e salva: carrega do disco em vez de regerar a forma
    # (no ROCm a forma não sai igual duas vezes). img aqui é o .glb relativo à pasta input.
    wf = {
        "30": {"class_type": "PSXCarregarArquivo3D", "inputs": {"caminho": img}},
        "31": {"class_type": "Get3DComponents", "inputs": {"model_3d": ["30", 0]}},
        "12": {"class_type": "UnwrapMesh", "inputs": {"mesh": ["31", 0], "segmenter": "pec", "resolution": 256,
               "padding": 2, "weld_distance": 0.0}},
        "13": {"class_type": "GetMeshInfo", "inputs": {"mesh": ["12", 0]}},
        "15": {"class_type": "PSXVistasGuia", "inputs": {"mesh": ["13", 0], "resolucao": 512,
               "angulos": "0,90,180,270", "margem": 1.1}},
        "16": {"class_type": "SaveImage", "inputs": {"images": ["15", 2], "filename_prefix": f"psx/{prefixo}_guia"}},
    }
    # vistas de perto da cabeça (grade 2x2 em 1024): o rosto ganha resolução na pintura
    wf["40"] = {"class_type": "PSXVistasGuia", "inputs": {"mesh": ["13", 0], "resolucao": 512,
                "angulos": "0,90,180,270", "margem": 1.15, "foco": "cabeca"}}
    wf["41"] = {"class_type": "SaveImage", "inputs": {"images": ["40", 2], "filename_prefix": f"psx/{prefixo}_guia_cabeca"}}
    if modo == "malha_textura":
        modo = "textura"
if modo == "textura":
    grade, tam = sys.argv[5], int(sys.argv[6])
    wf.update({
        "20": {"class_type": "LoadImage", "inputs": {"image": grade}},
        "21": {"class_type": "PSXProjetarVistas", "inputs": {"mesh": ["12", 0], "vistas": ["20", 0],
               "camera_json": ["15", 3], "tamanho_textura": tam, "nitidez": 4.0, "tolerancia_z": 0.01}},
        "22": {"class_type": "SaveImage", "inputs": {"images": ["21", 0], "filename_prefix": f"psx/{prefixo}_textura"}},
        **({"42": {"class_type": "LoadImage", "inputs": {"image": sys.argv[7]}}} if len(sys.argv) > 7 else {}),
        "23": {"class_type": "ApplyTextureToMesh", "inputs": {"mesh": ["12", 0], "base_color": ["21", 0]}},
        "24": {"class_type": "SaveGLB", "inputs": {"mesh": ["23", 0], "filename_prefix": f"3d/{prefixo}_texturizada"}},
    })
    if len(sys.argv) > 7:
        wf["21"]["inputs"].update({"vistas_extra": ["42", 0], "camera_extra": ["40", 3], "peso_extra": 20.0})


salvar("hunyuan_" + sys.argv[1], wf)  # o grafo desta rodada (forma, malha_guia, malha_textura)
try:
    r = Cliente().rodar(wf, nome="hunyuan_" + prefixo, liberar=False, espera=1)
except (Recusado, Falhou) as e:
    print(f"{type(e).__name__.upper()}:", e); sys.exit(1)
print(json.dumps(r["saidas"], ensure_ascii=False)[:3000])
