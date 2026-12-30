"""A imagem de origem pelo Qwen Image 2.1 nativo do ComfyUI (04/11/2026): texto -> imagem, ou edição com até 16
referências (<image1> é a imagem editada; as outras, referências). O grafo é o dos modelos oficiais
"image_qwen_image_2_1_image_edit" e "..._t2i", sem o melhorador de prompt (o agente escreve o prompt completo).

    python tools/asset3d/qwen_imagem.py <prefixo> "<prompt>" [--ref a.png --ref b.png] [--largura 1024 --altura 1024]
        [--passos 25] [--semente 1] [--turbo] [--resolucao 1024] [--codificador qwen3vl_8b_w4a8.safetensors]

O ComfyUI tem de estar no ar com --disable-pinned-memory (32 GB de RAM: o pin de 13 GB travou o PC em 04/11).

As referências vão pelo /upload/image para ComfyUI/input/psx/ (o cliente único, comfy_cliente.py). Salva output/psx/<prefixo>_00001_.png. Mostra o tempo e o pico
da memória de vídeo. **Licença:** Qwen Research (só pesquisa e avaliação; uso comercial pede a licença da Alibaba).
"""
import argparse
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from workflows_salvar import salvar  # noqa: E402
from comfy_cliente import COMFY, Cliente, Falhou, Recusado, copiar_para_o_projeto  # noqa: E402


MODELO = "Qwen Image 2.1 (qwen_image_2.1_int8_convrot)"
LICENCA = "Qwen Research (só pesquisa e avaliação)"


def grafo(prefixo, prompt, refs, largura, altura, passos, semente, turbo, resolucao, codificador="qwen3vl_8b_w4a8.safetensors"):
    g = {
        "1": {"class_type": "UNETLoader", "inputs": {"unet_name": "qwen_image_2.1_int8_convrot.safetensors", "weight_dtype": "default"}},
        "2": {"class_type": "CLIPLoader", "inputs": {"clip_name": codificador, "type": "qwen_image", "device": "default"}},
        "3": {"class_type": "VAELoader", "inputs": {"vae_name": "qwen_image_2.1_vae_bf16.safetensors"}},
        "4": {"class_type": "QwenImage21Cache", "inputs": {"model": ["1", 0], "device": "auto", "dtype": "default"}},
        "5": {"class_type": "TextEncodeQwenImage21", "inputs": {"clip": ["2", 0], "prompt": prompt, "negative_prompt": "",
              "vae": ["3", 0], "resolution": resolucao}},
        "8": {"class_type": "KSampler", "inputs": {"model": ["4", 0], "positive": ["5", 0], "negative": ["5", 1],
              "latent_image": ["5", 2], "seed": semente, "steps": passos, "cfg": 1, "sampler_name": "euler",
              "scheduler": "simple", "denoise": 1}},
        "9": {"class_type": "VAEDecode", "inputs": {"samples": ["8", 0], "vae": ["3", 0]}},
        "10": {"class_type": "SaveImage", "inputs": {"images": ["9", 0], "filename_prefix": f"psx/{prefixo}"}},
    }
    for i, r in enumerate(refs, 1):
        g[str(100 + i)] = {"class_type": "LoadImage", "inputs": {"image": r}}
        g["5"]["inputs"][f"images.image_{i}"] = [str(100 + i), 0]
    if not refs:  # texto -> imagem: a tela do tamanho pedido
        g["7"] = {"class_type": "EmptyLatentImage", "inputs": {"width": largura, "height": altura, "batch_size": 1}}
        g["8"]["inputs"]["latent_image"] = ["7", 0]
    if turbo:  # a LoRA turbo oficial: 8 passos, o mesmo amostrador
        g["6"] = {"class_type": "LoraLoaderModelOnly", "inputs": {"model": ["4", 0], "lora_name":
                  "qwen_image_2.1_turbo_lora_avg_rank_178_bf16.safetensors", "strength_model": 1.0}}
        g["8"]["inputs"]["model"] = ["6", 0]
    return g


def main():
    a = argparse.ArgumentParser()
    a.add_argument("prefixo")
    a.add_argument("prompt")
    a.add_argument("--ref", action="append", default=[], help="imagem de referência (a 1ª é a editada)")
    a.add_argument("--largura", type=int, default=1024)
    a.add_argument("--altura", type=int, default=1024)
    a.add_argument("--passos", type=int, default=25)
    a.add_argument("--semente", type=int, default=1)
    a.add_argument("--turbo", action="store_true")
    a.add_argument("--resolucao", type=int, default=1024, help="o lado das referências (0 = o tamanho delas)")
    a.add_argument("--codificador", default="qwen3vl_8b_w4a8.safetensors", help="o codificador de texto (w4a8: 6,3 GB; int8: 9,4 GB)")
    a.add_argument("--ram-minima", type=float, default=18.0, help="GB de RAM livre exigidos antes de rodar")
    a.add_argument("--projeto", help="copia a imagem para <projeto>/assets/ia e a registra no ASSET_MANIFEST.json (AG6)")
    o = a.parse_args()
    cliente = Cliente(projeto=o.projeto)  # com o projeto: os limites e o cache do AG7
    nomes = [cliente.enviar_imagem(r) for r in o.ref]  # o /upload/image, em input/psx/
    passos = 8 if o.turbo and o.passos == 25 else o.passos
    g = grafo(o.prefixo, o.prompt, nomes, o.largura, o.altura, passos, o.semente, o.turbo, o.resolucao, o.codificador)
    salvar("qwen_image_2_1_" + ("edicao" if nomes else "t2i") + ("_turbo" if o.turbo else ""), g)
    # a trava de RAM (04/11: o PC inteiro travou no VAE com ~12 GB livres): o ComfyUI "pinava" até 13 GB de RAM para os
    # modelos tirados da placa (memória que o Windows não pagina). Ligar o ComfyUI com --disable-pinned-memory e exigir folga
    try:
        r = cliente.rodar(g, nome="qwen_" + o.prefixo, ram_min_gb=o.ram_minima)
    except (Recusado, Falhou) as e:
        raise SystemExit(f"{type(e).__name__.upper()}: {e}")
    h = {"outputs": r["saidas"]}
    for img in h["outputs"].get("10", {}).get("images", []):
        print("SAIDA", os.path.join(COMFY, "output", img["subfolder"], img["filename"]))
        if o.projeto:
            print("MANIFESTO", copiar_para_o_projeto(cliente, o.projeto, img, MODELO, LICENCA, o.prompt, o.semente, o.ref,
                                                     "qwen_image_2_1_" + ("edicao" if nomes else "t2i"), r["versao_comfyui"]))


if __name__ == "__main__":
    main()
