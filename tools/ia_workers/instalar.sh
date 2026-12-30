#!/bin/sh
# Produção IA: instala as IAs em tools/ia (fora do git) e confere cada arquivo pelo SHA-256 publicado.
# Todas permitem uso comercial: llama.cpp e stable-diffusion.cpp (MIT), Qwen2.5-1.5B-Instruct (Apache-2.0),
# FLUX.1-schnell (Apache-2.0), T5/CLIP/VAE do FLUX (Apache-2.0), SD 1.5 (CreativeML OpenRAIL-M) e LCM-LoRA (openrail++), TripoSR (MIT), Kokoro-82M (Apache-2.0),
# kokoro-onnx (MIT), PyTorch (BSD). ~19 GB. Precisa: Python 3.11 (py -3.11), git, Visual Studio Build Tools (C++).
# Uso (no Git Bash, na raiz do repositório): sh tools/ia_workers/instalar.sh
set -u
cd "$(dirname "$0")/.." || exit 1
IA="$PWD/ia"
mkdir -p "$IA/dl" "$IA/modelos/kokoro" "$IA/modelos/triposr"
cd "$IA" || exit 1

dl() { # destino url sha256
    if [ -f "$1" ] && [ "$(sha256sum "$1" | cut -d' ' -f1)" = "$3" ]; then echo "já tem: $1"; return 0; fi
    curl -sSfL -o "$1.part" "$2" || { echo "FALHOU: $1"; return 1; }
    got=$(sha256sum "$1.part" | cut -d' ' -f1)
    if [ "$got" = "$3" ]; then mv "$1.part" "$1"; echo "ok: $1"; else rm -f "$1.part"; echo "SHA-256 DIFERENTE: $1 ($got)"; return 1; fi
}
HF=https://huggingface.co
GH=https://github.com

# programas (Vulkan: funcionam em placas AMD, NVIDIA e Intel)
dl dl/sd.zip "$GH/leejet/stable-diffusion.cpp/releases/download/master-959-d637cfb/sd-master-d637cfb-bin-win-vulkan-x64.zip" b28606d62b8b819bf9d91bd7224a04513aa33edac30f9487d5172af5a59785f2 &&
    unzip -q -o dl/sd.zip -d sdcpp
dl dl/llama.zip "$GH/ggml-org/llama.cpp/releases/download/b11580/llama-b11580-bin-win-vulkan-x64.zip" 6e520f0b8bbc6608b53d70065ed80ee90d33acf1636f886d965e0c87f708dff2 &&
    unzip -q -o dl/llama.zip -d llamacpp

# modelos
dl modelos/qwen2.5-1.5b-instruct-q4_k_m.gguf "$HF/Qwen/Qwen2.5-1.5B-Instruct-GGUF/resolve/main/qwen2.5-1.5b-instruct-q4_k_m.gguf" 6a1a2eb6d15622bf3c96857206351ba97e1af16c30d7a74ee38970e434e9407e
dl modelos/clip_l.safetensors "$HF/comfyanonymous/flux_text_encoders/resolve/main/clip_l.safetensors" 660c6f5b1abae9dc498ac2d21e1347d2abdb0cf6c0c0c8576cd796491d9a6cdd
# o VAE oficial (black-forest-labs) pede login; esta cópia tem o MESMO SHA-256
dl modelos/ae.safetensors "$HF/Comfy-Org/Lumina_Image_2.0_Repackaged/resolve/main/split_files/vae/ae.safetensors" afc8e28272cd15db3919bacdb6918ce9c1ed22e96cb12c4d5ed0fba823529e38
dl modelos/t5-v1_1-xxl-encoder-Q4_K_M.gguf "$HF/city96/t5-v1_1-xxl-encoder-gguf/resolve/main/t5-v1_1-xxl-encoder-Q4_K_M.gguf" 6be2b0b7e2de7cf2919340c88cb802a103a997ce46c53131cec91958c1db1af4
dl modelos/flux1-schnell-Q4_K_S.gguf "$HF/city96/FLUX.1-schnell-gguf/resolve/main/flux1-schnell-Q4_K_S.gguf" 4fd16477b3a5296d0cf722c4b92a9fd7f30d09ac7495826e4465d8de9c9fd973
# o motor leve de imagem (abaixo de 4 GB; o padrão quando está aqui): o SD 1.5 (CreativeML OpenRAIL-M) em Q8_0 e o
# LCM-LoRA (openrail++); com "oficial", também o SD 1.5 oficial inteiro (4,27 GB)
mkdir -p modelos/lora
dl modelos/sd15-q8_0.gguf "$HF/second-state/stable-diffusion-v1-5-GGUF/resolve/main/stable-diffusion-v1-5-pruned-emaonly-Q8_0.gguf" d0555243938c62faeefb4ac93f6c7a053ad373a4290c5256bce229aeb193bf94
if [ "${1:-}" = "oficial" ]; then
    dl modelos/v1-5-pruned-emaonly.safetensors "$HF/stable-diffusion-v1-5/stable-diffusion-v1-5/resolve/main/v1-5-pruned-emaonly.safetensors" 6ce0161689b3853acaa03779ec93eafe75a02f4ced659bee03f50797806fa2fa
fi
dl modelos/lora/lcm-lora-sdv1-5.safetensors "$HF/latent-consistency/lcm-lora-sdv1-5/resolve/main/pytorch_lora_weights.safetensors" 8f90d840e075ff588a58e22c6586e2ae9a6f7922996ee6649a7f01072333afe4
dl modelos/kokoro/kokoro-v1.0.onnx "$GH/thewh1teagle/kokoro-onnx/releases/download/model-files-v1.1/kokoro-v1.0.onnx" beb0d1848dee9a49da392cc3df26958d46cfa35d321edf434f52949153f0df3a
dl modelos/kokoro/voices-v1.0.bin "$GH/thewh1teagle/kokoro-onnx/releases/download/model-files-v1.1/voices-v1.0.bin" bca610b8308e8d99f32e6fe4197e7ec01679264efed0cac9140fe9c29f1fbf7d
dl modelos/triposr/model.ckpt "$HF/stabilityai/TripoSR/resolve/main/model.ckpt" 429e2c6b22a0923967459de24d67f05962b235f79cde6b032aa7ed2ffcd970ee
[ -f modelos/triposr/config.yaml ] || curl -sSfL -o modelos/triposr/config.yaml "$HF/stabilityai/TripoSR/resolve/main/config.yaml"

# TripoSR (código, MIT) numa versão fixa
if [ ! -f triposr/tsr/system.py ]; then
    git clone -q "$GH/VAST-AI-Research/TripoSR.git" triposr && git -C triposr checkout -q 107cefdc244c39106fa830359024f6a2f1c78871
fi

# Python 3.11 só para as IAs (PyTorch no processador)
[ -f py/Scripts/python.exe ] || py -3.11 -m venv py
P=py/Scripts/python.exe
$P -m pip install -q --upgrade pip setuptools wheel scikit-build-core cmake ninja pybind11
$P -m pip install -q torch --index-url https://download.pytorch.org/whl/cpu
$P -m pip install -q omegaconf==2.3.0 einops==0.7.0 transformers==4.35.0 trimesh==4.0.5 "rembg[cpu]" huggingface-hub Pillow imageio kokoro-onnx soundfile
# o torchmcubes compila contra o PyTorch instalado (precisa do C++ do Visual Studio)
$P -m pip install -q --no-build-isolation "git+$GH/tatsy/torchmcubes.git"
echo "FIM: abra a aba 🤖 Produção IA e aperte ↻ para conferir."
