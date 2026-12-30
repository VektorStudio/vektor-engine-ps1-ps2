#!/bin/sh
# A música por IA da Produção IA (item 42a, a DT-111): instala o ACE-Step 1.5 em tools/ia/acestep (fora do git), num
# Python 3.11 só dele (o da Produção IA fica como está). O código e os pesos são MIT, e o cartão do modelo diz que a
# música gerada pode ser usada comercialmente. ~10 GB de pesos (o DiT turbo, o VAE, o codificador de texto Qwen3-Embedding
# e o LM de 1,7B, que vêm no mesmo repositório) e ~2 GB de pacotes. Roda na CPU (o torch para CPU): uma faixa de 1 min
# leva uns 3 min. As placas AMD no Windows têm um caminho pelo ROCm 7.2 (Python 3.12), que não é o deste instalador.
# Uso (no Git Bash, na raiz do repositório): sh tools/ia_workers/instalar_acestep.sh
set -u
cd "$(dirname "$0")/.." || exit 1
A="$PWD/ia/acestep"
mkdir -p "$A/dl"
cd "$A" || exit 1

COMMIT=ca1e85fe9430179831e6bc6be790c332190a3866
ZIP_SHA=108e45dffc7eb62af98d781c4159aa63a2b7a241186734e3e065279da7fc198d
PESOS=19671f406d603126926c1b7e2adc169acbcade22  # a revisão do ACE-Step/Ace-Step1.5 no Hugging Face

if [ ! -d codigo/acestep ]; then
    curl -sSfL -o dl/ace.zip "https://github.com/ace-step/ACE-Step-1.5/archive/$COMMIT.zip" || { echo "FALHOU: o download do código"; exit 1; }
    got=$(sha256sum dl/ace.zip | cut -d' ' -f1)
    [ "$got" = "$ZIP_SHA" ] || { echo "SHA-256 DIFERENTE do código: $got"; exit 1; }
    (cd dl && unzip -q -o ace.zip) && mv "dl/ACE-Step-1.5-$COMMIT" codigo || exit 1
    echo "ok: o código do commit $COMMIT"
fi

if [ ! -x py/Scripts/python.exe ]; then
    py -3.11 -m venv py || { echo "FALHOU: o Python 3.11 (py -3.11)"; exit 1; }
fi
PY=py/Scripts/python.exe
$PY -m pip install -q --upgrade pip
$PY -m pip install -q torch==2.7.1 torchaudio==2.7.1 torchvision==0.22.1 --index-url https://download.pytorch.org/whl/cpu || exit 1
# as dependências do ACE-Step sem as da NVIDIA (triton, flash-attn), sem as do Mac (mlx) e sem o torchcodec (o soundfile
# lê e grava o áudio no lugar dele)
grep -v "^#\|^$\|^--extra\|^torch\|^triton\|^flash-attn\|^mlx" codigo/requirements.txt > req_cpu.txt
$PY -m pip install -q -r req_cpu.txt || exit 1
echo "ok: os pacotes"

$PY -c "
from huggingface_hub import snapshot_download
snapshot_download('ACE-Step/Ace-Step1.5', revision='$PESOS', local_dir='codigo/checkpoints')
print('ok: os pesos da revisão $PESOS')" || exit 1
