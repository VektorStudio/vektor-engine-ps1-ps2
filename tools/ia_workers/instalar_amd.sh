#!/bin/sh
# As IAs da placa AMD (aval de 2026-10-16; ver docs/IAS_AMD.md), em tools/ia (fora do git):
#  - o Python 3.12 só para elas (tools/ia/python312, sem mexer no PATH nem nos outros Pythons);
#  - o PyTorch da AMD para Windows (ROCm 7.2.1, tools/ia/rocm), das rodas oficiais de repo.radeon.com
#    (precisa do driver Adrenalin 26.2.2 ou mais novo);
#  - o Stable Audio Open 1.0 (efeitos sonoros) e o Stable Fast 3D (malha com UV e textura assada), da Stability AI:
#    Community License, uso comercial grátis abaixo de US$ 1 milhão de receita por ano, com o registro em
#    stability.ai/community-license. Os pesos pedem o aceite da licença na página de cada um no Hugging Face e o login
#    (hf auth login, com um token de leitura): isso é da pessoa, o script só baixa depois.
#  - o Qwen3-Coder-30B-A3B (Apache-2.0), opcional do gerador de scripts do PS2.
# Precisa: Git Bash, git, Visual Studio Build Tools (C++). Uso (na raiz do repositório): sh tools/ia_workers/instalar_amd.sh
set -u
cd "$(dirname "$0")/.." || exit 1
AMD="$PWD/ia_workers/amd"
IA="$PWD/ia"
mkdir -p "$IA/dl" "$IA/modelos"
cd "$IA" || exit 1

dl() { # destino url sha256
    if [ -f "$1" ] && [ "$(sha256sum "$1" | cut -d' ' -f1)" = "$3" ]; then echo "já tem: $1"; return 0; fi
    curl -sSfL -o "$1.part" "$2" || { echo "FALHOU: $1"; return 1; }
    got=$(sha256sum "$1.part" | cut -d' ' -f1)
    if [ "$got" = "$3" ]; then mv "$1.part" "$1"; echo "ok: $1"; else rm -f "$1.part"; echo "SHA-256 DIFERENTE: $1 ($got)"; return 1; fi
}
curto() { # o caminho 8.3 (sem espaços) de uma pasta
    powershell -NoProfile -Command "(New-Object -ComObject Scripting.FileSystemObject).GetFolder('$(cygpath -w "$1")').ShortPath"
}

# 1. o Python 3.12 (o PyTorch da AMD para Windows só tem rodas para ele)
if [ ! -f python312/python.exe ]; then
    dl dl/python-3.12.10-amd64.exe https://www.python.org/ftp/python/3.12.10/python-3.12.10-amd64.exe 67b5635e80ea51072b87941312d00ec8927c4db9ba18938f7ad2d27b328b95fb || exit 1
    ./dl/python-3.12.10-amd64.exe //quiet InstallAllUsers=0 "TargetDir=$(cygpath -w "$IA/python312")" PrependPath=0 AssociateFiles=0 \
        Shortcuts=0 Include_launcher=0 Include_test=0 Include_doc=0
fi
# 2. o PyTorch da AMD (ROCm 7.2.1)
R=https://repo.radeon.com/rocm/windows/rocm-rel-7.2.1
[ -f rocm/Scripts/python.exe ] || python312/python.exe -m venv rocm
rocm/Scripts/python.exe -m pip install -q --upgrade pip
rocm/Scripts/python.exe -m pip install -q "$R/rocm_sdk_core-7.2.1-py3-none-win_amd64.whl" "$R/rocm_sdk_devel-7.2.1-py3-none-win_amd64.whl" \
    "$R/rocm_sdk_libraries_custom-7.2.1-py3-none-win_amd64.whl" "$R/rocm-7.2.1.tar.gz"
rocm/Scripts/python.exe -m pip install -q "$R/torch-2.9.1%2Brocm7.2.1-cp312-cp312-win_amd64.whl" \
    "$R/torchaudio-2.9.1%2Brocm7.2.1-cp312-cp312-win_amd64.whl" "$R/torchvision-0.24.1%2Brocm7.2.1-cp312-cp312-win_amd64.whl"
# 3. as bibliotecas dos trabalhadores (sem o rembg: o modelo padrão dele é de uso não comercial)
rocm/Scripts/python.exe -m pip install -q diffusers transformers accelerate torchsde soundfile huggingface_hub einops jaxtyping omegaconf \
    open_clip_torch trimesh pynanoinstantmeshes gpytoolbox
rocm/Scripts/python.exe -c "import torch; print('placa:', torch.cuda.is_available() and torch.cuda.get_device_name(0))"
# 4. o código do Stable Fast 3D e as extensões C++ (só processador; o assar da textura)
if [ ! -d sf3d ]; then
    git clone -q https://github.com/Stability-AI/stable-fast-3d.git sf3d && git -C sf3d checkout -q ff21fc491b4dc5314bf6734c7c0dabd86b5f5bb2 &&
        git -C sf3d apply "$AMD/sf3d_windows.patch"
fi
cmd //c "$(curto "$AMD")\sf3d_build.cmd" "$(curto "$IA")" "$(curto "$AMD")" > sf3d_build.log 2>&1 && echo "ok: extensões do sf3d" ||
    { echo "FALHOU a compilação do sf3d (ver tools/ia/sf3d_build.log)"; }
# 5. os pesos (pedem o aceite da licença e o login no Hugging Face)
HF=rocm/Scripts/hf.exe
if "$HF" auth whoami > /dev/null 2>&1; then
    "$HF" download stabilityai/stable-audio-open-1.0 --local-dir modelos/stable-audio-open-1.0 --exclude "*.ckpt" --exclude "model.safetensors" &&
        echo "ok: Stable Audio Open"
    "$HF" download stabilityai/stable-fast-3d model.safetensors config.yaml --local-dir modelos/stable-fast-3d && echo "ok: Stable Fast 3D"
else
    echo "FALTA o login no Hugging Face: aceite as licenças em huggingface.co/stabilityai/stable-audio-open-1.0 e"
    echo "huggingface.co/stabilityai/stable-fast-3d, crie um token de leitura e rode: tools/ia/rocm/Scripts/hf.exe auth login"
fi
# 6. opcional: o Qwen3-Coder-30B-A3B (18,6 GB) para o gerador de scripts do PS2 (ps1cli ps2 script --modelo qwen3)
if [ "${1:-}" = "qwen3" ]; then
    dl modelos/qwen3-coder-30b-a3b-instruct-q4_k_m.gguf \
        "https://huggingface.co/unsloth/Qwen3-Coder-30B-A3B-Instruct-GGUF/resolve/main/Qwen3-Coder-30B-A3B-Instruct-Q4_K_M.gguf" \
        fadc3e5f8d42bf7e894a785b05082e47daee4df26680389817e2093056f088ad
fi
