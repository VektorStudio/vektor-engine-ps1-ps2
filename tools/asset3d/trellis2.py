"""O asset 3D pelo TRELLIS.2 nativo do ComfyUI (o teste de 02/11, pesquisa_ia_asset3d_completo): imagem -> estrutura ->
forma em 512 (sem a etapa de subir para 1536, pesada para 16 GB e inútil no PS1) -> textura no voxel -> a malha de PS1
(DecimateMesh) -> UV -> a cor tirada do voxel para a UV (BakeTextureFromVoxel) -> .glb. Grafo enxuto tirado do modelo
oficial "3d_pixal3d_trellis2_image_to_model" (as mesmas sementes, passos, CFG e os mesmos ajustes de CFG). O ComfyUI tem
de estar no ar com --fp32-vae (no AMD o VAE de forma em fp16 gera vértices NaN).

    python tools/asset3d/trellis2.py <imagem_em_input> <prefixo> [--faces 800] [--textura 512] [--malha 3d/x.glb]

Mostra o tempo e o pico da memória de vídeo; salva output/3d/<prefixo>_alta.glb (a forma do VAE) e
output/3d/<prefixo>_ps1.glb (a malha reduzida com a textura).
"""
import argparse
import json
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))  # o Python do ComfyUI não põe a pasta do script
from workflows_salvar import salvar  # noqa: E402
from comfy_cliente import Cliente, Falhou, Recusado, copiar_para_o_projeto  # noqa: E402


def grafo(img, prefixo, faces, textura, malha=None, comfy_ps1=False, semente=43, alta=0, tex_cpu=False, qem=False,
          pixal=False, semente_forma=56, vistas=None):
    g = {
        "40": {"class_type": "UNETLoader", "inputs": {"unet_name": "trellis_2_int8_convrot.safetensors", "weight_dtype": "default"}},
        "15": {"class_type": "CLIPVisionLoader", "inputs": {"clip_name": "dino_v3_vit_l.safetensors"}},
        "117": {"class_type": "VAELoader", "inputs": {"vae_name": "trellis_2_shape_vae_bf16.safetensors"}},
        "118": {"class_type": "VAELoader", "inputs": {"vae_name": "trellis_2_texture_vae_bf16.safetensors"}},
        "122": {"class_type": "LoadImage", "inputs": {"image": img}},
        "299": {"class_type": "Trellis2Conditioning", "inputs": {"clip_vision_model": ["15", 0], "image": ["122", 0]}},
        # os ajustes de CFG do modelo oficial (o comportamento do pipeline original)
        "199": {"class_type": "CFGOverride", "inputs": {"model": ["40", 0], "cfg": 1, "start_percent": 0.667, "end_percent": 1}},
        "125": {"class_type": "RescaleCFG", "inputs": {"model": ["199", 0], "multiplier": 0.7}},
        "108": {"class_type": "ModelSamplingSD3", "inputs": {"model": ["125", 0], "shift": 5}},
        "279": {"class_type": "CFGOverride", "inputs": {"model": ["40", 0], "cfg": 1, "start_percent": 0.769, "end_percent": 1}},
        "126": {"class_type": "RescaleCFG", "inputs": {"model": ["279", 0], "multiplier": 0.5}},
        # 1) a estrutura (os voxels ocupados)
        "87": {"class_type": "EmptyTrellis2LatentStructure", "inputs": {"batch_size": 1}},
        "3": {"class_type": "KSampler", "inputs": {"model": ["108", 0], "positive": ["299", 0], "negative": ["299", 1],
              "latent_image": ["87", 0], "seed": semente_forma, "steps": 12, "cfg": 7.5, "sampler_name": "euler", "scheduler": "normal", "denoise": 1}},
        "119": {"class_type": "VaeDecodeStructureTrellis2", "inputs": {"samples": ["3", 0], "vae": ["117", 0], "resolution": "32"}},
        # 2) a forma (512)
        "91": {"class_type": "Trellis2ShapeStage", "inputs": {"positive": ["299", 0], "negative": ["299", 1], "voxel": ["119", 0]}},
        "18": {"class_type": "KSampler", "inputs": {"model": ["126", 0], "positive": ["91", 0], "negative": ["91", 1],
               "latent_image": ["91", 2], "seed": 42, "steps": 20, "cfg": 7.5, "sampler_name": "euler", "scheduler": "normal", "denoise": 1}},
        "92": {"class_type": "VaeDecodeShapeTrellis", "inputs": {"samples": ["18", 0], "vae": ["117", 0]}},
        # 3) a textura (no voxel da forma)
        "98": {"class_type": "Trellis2TextureStage", "inputs": {"positive": ["91", 0], "negative": ["91", 1], "shape_latent": ["18", 0]}},
        "12": {"class_type": "KSampler", "inputs": {"model": ["40", 0], "positive": ["98", 0], "negative": ["98", 1],
               "latent_image": ["98", 2], "seed": semente, "steps": 12, "cfg": 1, "sampler_name": "euler", "scheduler": "normal", "denoise": 1}},
        "93": {"class_type": "VaeDecodeTextureTrellis", "inputs": {"samples": ["12", 0], "vae": ["118", 0], "shape_subdivides": ["92", 1]}},
        # a forma alta com a cor do voxel nos vértices (PaintMesh): a fonte única da malha baixa e da textura
        # (o tools/asset3d/assar_blender.py reduz e assa; no ROCm uma 2ª rodada não repete a forma)
        "250": {"class_type": "PaintMesh", "inputs": {"mesh": ["92", 0], "voxel_colors": ["93", 0]}},
        "200": {"class_type": "SaveGLB", "inputs": {"mesh": ["250", 0], "filename_prefix": f"3d/{prefixo}_cor"}},
        # 4) a malha de PS1: reduzir, UV, a cor do voxel na UV
        "186": {"class_type": "DecimateMesh", "inputs": {"mesh": ["92", 0], "target_face_count": faces, "placement_mode": "midpoint"}},
        "196": {"class_type": "UnwrapMesh", "inputs": {"mesh": ["186", 0], "segmenter": "pec", "resolution": textura, "padding": 2,
                "weld_distance": 0.0002}},
        "147": {"class_type": "BakeTextureFromVoxel", "inputs": {"mesh": ["196", 0], "voxel_colors": ["93", 0], "texture_size": textura,
                "reference_mesh": ["92", 0]}},
        "148": {"class_type": "SaveImage", "inputs": {"images": ["147", 0], "filename_prefix": f"psx/{prefixo}_textura"}},
        "210": {"class_type": "ApplyTextureToMesh", "inputs": {"mesh": ["196", 0], "base_color": ["147", 0]}},
        "201": {"class_type": "GetMeshInfo", "inputs": {"mesh": ["210", 0]}},
        "202": {"class_type": "SaveGLB", "inputs": {"mesh": ["201", 0], "filename_prefix": f"3d/{prefixo}_ps1"}},
    }
    if alta:  # a etapa que sobe a resolução (o modelo oficial usa 1536): mais detalhe na forma e na cor (o rosto)
        g["94"] = {"class_type": "Trellis2UpsampleStage", "inputs": {"positive": ["91", 0], "negative": ["91", 1],
                   "shape_latent": ["18", 0], "vae": ["117", 0], "target_resolution": alta}}
        g["23"] = {"class_type": "KSampler", "inputs": {"model": ["126", 0], "positive": ["94", 0], "negative": ["94", 1],
                   "latent_image": ["94", 2], "seed": 42, "steps": 12, "cfg": 7.5, "sampler_name": "euler", "scheduler": "simple",
                   "denoise": 1}}
        g["92"]["inputs"]["samples"] = ["23", 0]
        g["98"]["inputs"].update({"positive": ["94", 0], "negative": ["94", 1], "shape_latent": ["23", 0]})
    if pixal:  # o Pixal3D (a mesma base do TRELLIS.2, mais fiel à imagem): o modelo dele, o DINO dele e a câmera estimada
        # pelo MoGe (o campo de visão da foto), como no modelo oficial "3d_pixal3d_trellis2_image_to_model"
        g["40"]["inputs"]["unet_name"] = "pixal3d_int8_convrot.safetensors"
        g["15"]["inputs"]["clip_name"] = "dino_v3_L_naf_fp32.safetensors"
        g["55"] = {"class_type": "LoadMoGeModel", "inputs": {"model_name": "moge_2_vitl_normal_fp16.safetensors"}}
        g["56"] = {"class_type": "MoGeInference", "inputs": {"moge_model": ["55", 0], "image": ["122", 0], "resolution_level": 9,
                   "fov_x_degrees": 0, "batch_size": 4, "force_projection": True, "apply_mask": True, "refine_steps": 3}}
        g["242"] = {"class_type": "MoGeGeometryToFOV", "inputs": {"moge_geometry": ["56", 0], "axis": "horizontal", "unit": "degrees"}}
        g["299"] = {"class_type": "Pixal3DConditioning", "inputs": {"clip_vision_model": ["15", 0], "image": ["122", 0],
                    "camera_angle_x": ["242", 0]}}
    if vistas:  # o Pixal3D multivista (05/11; o modelo oficial "3d_pixal3d_multi_views"): frente, esquerda, costas e
        # direita (a 90°, o lado DO OBJETO), cada uma recortada pelo BiRefNet e enquadrada a 1/1,1 em fundo preto
        g["40"]["inputs"]["unet_name"] = "pixal3d_multiview_int8_convrot.safetensors"
        g["15"]["inputs"]["clip_name"] = "dino_v3_L_naf_fp32.safetensors"
        g["60"] = {"class_type": "LoadBackgroundRemovalModel", "inputs": {"bg_removal_name": "birefnet.safetensors"}}
        g["299"] = {"class_type": "Pixal3DMultiViewConditioning", "inputs": {"clip_vision_model": ["15", 0], "fov": 20.0}}
        del g["122"]
        for i, (nome, img_v) in enumerate(zip(("front", "left", "back", "right"), vistas)):
            c, r, k = str(400 + i), str(410 + i), str(420 + i)
            g[c] = {"class_type": "LoadImage", "inputs": {"image": img_v}}
            g[r] = {"class_type": "RemoveBackground", "inputs": {"bg_removal_model": ["60", 0], "image": [c, 0]}}
            g[k] = {"class_type": "ImageCropToMask", "inputs": {"images": [c, 0], "masks": [r, 0], "width": 1024, "height": 1024,
                    "pad_factor": 1.1, "grow_mask": 0, "background": "#000000"}}
            g[str(430 + i)] = {"class_type": "SaveImage", "inputs": {"images": [k, 0], "filename_prefix": f"psx/{prefixo}_vista_{nome}"}}
            g["299"]["inputs"][nome] = [k, 0]
    if tex_cpu:  # a textura decodificada na CPU (o NaN do decodificador na placa AMD; o nó PSXDecodeTexturaTrellisCPU)
        g["93"]["class_type"] = "PSXDecodeTexturaTrellisCPU"
    if qem:  # a cadeia do workflow 02 do PixelArtistry, numa rodada só: a redução qem (a boa; precisa da divisão das
        # multiplicações do nó PSX no ROCm), a UV e a cor assada do voxel direto na malha baixa (mais nítida que a cor
        # nos vértices), com a malha alta de referência
        g["186"]["inputs"]["placement_mode"] = "qem"
        comfy_ps1 = True
    if not comfy_ps1:  # o padrão: só a malha alta colorida (a redução e a textura no Blender)
        for k in ("186", "196", "147", "148", "210", "201", "202"):
            del g[k]
        return g
    if malha:  # a malha já reduzida no Blender (input/<malha>) no lugar do DecimateMesh: a mesma forma e o mesmo voxel
        g["30"] = {"class_type": "PSXCarregarArquivo3D", "inputs": {"caminho": malha}}
        g["31"] = {"class_type": "Get3DComponents", "inputs": {"model_3d": ["30", 0]}}
        g["196"]["inputs"]["mesh"] = ["31", 0]
        del g["186"]
    return g


def main():
    a = argparse.ArgumentParser()
    a.add_argument("imagem", help="a imagem em input/ (com --vistas: a de frente)")
    a.add_argument("prefixo")
    a.add_argument("--faces", type=int, default=800)
    a.add_argument("--textura", type=int, default=512)
    a.add_argument("--malha", help="uma malha já reduzida (relativa a input/) no lugar do DecimateMesh do ComfyUI")
    a.add_argument("--semente", type=int, default=43, help="a semente da etapa de textura (outra, se a cor sair com ruído)")
    a.add_argument("--semente-forma", type=int, default=56, help="a semente da estrutura (outra, se a forma sair achatada)")
    a.add_argument("--alta", type=int, default=0, help="sobe a resolução da forma e da cor (1024 ou 1536; 0 = 512)")
    a.add_argument("--tex-cpu", action="store_true", help="decodifica a textura na CPU (o NaN do AMD com muitos voxels)")
    a.add_argument("--qem", action="store_true", help="a malha baixa pela redução qem do ComfyUI e a cor assada do voxel nela")
    a.add_argument("--pixal", action="store_true", help="o Pixal3D no lugar do TRELLIS.2 (o mesmo grafo)")
    a.add_argument("--vistas", nargs=4, metavar=("FRENTE", "ESQUERDA", "COSTAS", "DIREITA"),
                   help="o Pixal3D multivista: as 4 vistas em input/ (o lado do personagem)")
    a.add_argument("--comfy-ps1", action="store_true", help="a malha baixa e a textura no próprio ComfyUI (o midpoint estraga)")
    a.add_argument("--projeto", help="copia as malhas para <projeto>/assets/ia e as registra no ASSET_MANIFEST.json (AG6)")
    args = a.parse_args()
    g = grafo(args.imagem, args.prefixo, args.faces, args.textura, args.malha, args.comfy_ps1 or bool(args.malha), args.semente, args.alta, args.tex_cpu, args.qem, args.pixal,
               args.semente_forma, args.vistas)
    salvar(("pixal3d_multivista_" if args.vistas else "pixal3d_" if args.pixal else "trellis2_") + ("ps1_qem" if args.qem else "ps1_comfy" if (args.comfy_ps1 or args.malha) else "alta_cor")
           + (f"_{args.alta}" if args.alta else ""), g)
    cliente = Cliente(projeto=args.projeto)  # com o projeto: os limites e o cache do AG7
    try:
        r = cliente.rodar(g, nome="trellis2_" + args.prefixo)
    except (Recusado, Falhou) as e:
        raise SystemExit(f"{type(e).__name__.upper()}: {e}")
    h = {"outputs": r["saidas"]}
    print(json.dumps(h["outputs"], ensure_ascii=False)[:1500])
    if args.projeto:
        # o TRELLIS.2 é MIT; a licença do Pixal3D ainda não foi conferida (docs/IA_LOCAL_MAPA.md): o gate material o barra
        modelo, licenca = ("Pixal3D", "não conferida") if (args.pixal or args.vistas) else ("TRELLIS.2 (trellis_2_int8_convrot)", "MIT")
        for arq in r["arquivos"]:
            print("MANIFESTO", copiar_para_o_projeto(cliente, args.projeto, arq, modelo, licenca, "", args.semente,
                                                     [], "trellis2", r["versao_comfyui"]))


if __name__ == "__main__":
    main()
