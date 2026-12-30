#!/bin/sh
# As IAs opcionais do pipeline da captura (tools/captura_pc; aval do usuário de 2026-10-17), em tools/ia (fora do git),
# no Python da AMD (tools/ia/rocm, instalado por tools/ia_workers/instalar_amd.sh). Todas de uso comercial livre:
#  - o corpo Anny 0.6.1 (NAVER LABS Europe; o código Apache-2.0, as malhas do MakeHuman CC0; a topologia "smplx" dele é
#    não comercial e o pipeline nunca a usa), com o warp-lang 1.18.0 (Apache-2.0) e o roma 1.6.1 (BSD-3), do PyPI;
#  - o Grounding DINO tiny (Apache-2.0) e o SAM 2.1 small (Apache-2.0): o recorte do fone e da lapela;
#  - o LaMa em ONNX (Carve/LaMa-ONNX, Apache-2.0; as fotos do treino, Places365, têm termos de pesquisa): o apagar;
#  - o Whisper small (Apache-2.0 nos pesos do Hugging Face): o texto do ditado.
# Cada arquivo grande é conferido pelo SHA-256 que o Hugging Face e o PyPI publicam; os repositórios ficam presos no
# commit conferido em 2026-10-17. Nada pede login. Uso (na raiz do repositório): sh tools/ia_workers/instalar_captura.sh
set -u
cd "$(dirname "$0")/../ia" || { echo "FALTA tools/ia (rode antes o instalar_amd.sh)"; exit 1; }
PY=rocm/Scripts/python.exe
HF=rocm/Scripts/hf.exe
[ -f "$PY" ] || { echo "FALTA o Python da AMD (sh tools/ia_workers/instalar_amd.sh)"; exit 1; }
mkdir -p dl modelos

dl() { # destino url sha256
    if [ -f "$1" ] && [ "$(sha256sum "$1" | cut -d' ' -f1)" = "$3" ]; then echo "já tem: $1"; return 0; fi
    curl -sSfL -o "$1.part" "$2" || { echo "FALHOU: $1"; return 1; }
    got=$(sha256sum "$1.part" | cut -d' ' -f1)
    if [ "$got" = "$3" ]; then mv "$1.part" "$1"; echo "ok: $1"; else rm -f "$1.part"; echo "SHA-256 DIFERENTE: $1 ($got)"; return 1; fi
}
confere() { # arquivo sha256
    got=$(sha256sum "$1" | cut -d' ' -f1)
    if [ "$got" = "$2" ]; then echo "ok (SHA-256): $1"; else echo "SHA-256 DIFERENTE: $1 ($got)"; return 1; fi
}
hfbaixa() { # repositório commit pasta arquivo_grande sha256
    "$HF" download "$1" --revision "$2" --local-dir "modelos/$3" --exclude "*.bin" --exclude "*.h5" --exclude "*.msgpack" --exclude "*.pt" --exclude "*.ckpt" > /dev/null &&
        confere "modelos/$3/$4" "$5"
}

# 1. o Anny e as dependências dele (só as rodas conferidas; o resto já está no Python da AMD)
dl dl/anny-0.6.1-py3-none-any.whl "$(curl -s https://pypi.org/pypi/anny/0.6.1/json | "$PY" -c "import json,sys;print([u['url'] for u in json.load(sys.stdin)['urls'] if u['filename'].endswith('.whl')][0])")" \
    9dbd3d6c2e5dae20a4f5e0b80e104f50fd13d2e15e42c90fc288e00d86e60e09 || exit 1
dl dl/warp_lang-1.18.0-py3-none-win_amd64.whl "$(curl -s https://pypi.org/pypi/warp-lang/1.18.0/json | "$PY" -c "import json,sys;print([u['url'] for u in json.load(sys.stdin)['urls'] if u['filename'].endswith('win_amd64.whl')][0])")" \
    1769e55746739f2e244a2b412123003c462ec3d977dfb5f420f924a8553d30aa || exit 1
dl dl/roma-1.6.1-py3-none-any.whl "$(curl -s https://pypi.org/pypi/roma/1.6.1/json | "$PY" -c "import json,sys;print([u['url'] for u in json.load(sys.stdin)['urls'] if u['filename'].endswith('.whl')][0])")" \
    79c3a07ab94c0e784e8de2ecc878645a5cf0aff312f7b1e281ca1be7c5f0b7e8 || exit 1
"$PY" -m pip install -q --no-deps dl/roma-1.6.1-py3-none-any.whl dl/warp_lang-1.18.0-py3-none-win_amd64.whl dl/anny-0.6.1-py3-none-any.whl &&
    echo "ok: anny, warp-lang e roma" || echo "FALHOU a instalação do Anny"

# 2. os modelos do Hugging Face (presos no commit)
hfbaixa IDEA-Research/grounding-dino-tiny a2bb814dd30d776dcf7e30523b00659f4f141c71 grounding-dino-tiny model.safetensors \
    1a2412ef99bd74bcd3c2a246fa1e48581f8889a1300c9051974741314fc042f3
hfbaixa facebook/sam2.1-hiera-small ee5bba1d82bb8749febdf90f45e84b687142ba03 sam2.1-hiera-small model.safetensors \
    0a4067b11ce1e23d5229203f11c718a823060d15a4b23fa2372a7d4b77cbbc60
hfbaixa openai/whisper-small 973afd24965f72e36ca33b3055d56a652f456b4d whisper-small model.safetensors \
    1d7734884874f1a1513ed9aa760a4f8e97aaa02fd6d93a3a85d27b2ae9ca596b
mkdir -p modelos/lama
dl modelos/lama/lama_fp32.onnx https://huggingface.co/Carve/LaMa-ONNX/resolve/c3c0c9e468934d62e79c329e35d82dd09ff8c444/lama_fp32.onnx \
    1faef5301d78db7dda502fe59966957ec4b79dd64e16f03ed96913c7a4eb68d6
echo FIM
