#!/bin/sh
# O Hunyuan3D-2mini (Tencent; aval do usuário de 2026-10-17, o "2mini" primeiro) em tools/ia (fora do git), no Python
# da AMD (tools/ia/rocm). Licença: Tencent Hunyuan 3D 2.0 Community License (o território exclui a União Europeia, o
# Reino Unido e a Coreia do Sul; comercial abaixo de 1 milhão de usuários ativos por mês; quem distribuir leva o NOTICE).
# Só a parte da FORMA (o gerador de malha): a textura do Hunyuan pede uma extensão CUDA que não roda na placa AMD.
#  - o código: Tencent-Hunyuan/Hunyuan3D-2, preso no commit conferido em 2026-10-17;
#  - os pesos: tencent/Hunyuan3D-2mini (o DiT "turbo" e o VAE "turbo", ~4,2 GB), presos no commit e com o SHA-256 conferido.
# Uso (na raiz do repositório): sh tools/ia_workers/instalar_hunyuan.sh
set -u
cd "$(dirname "$0")/../ia" || { echo "FALTA tools/ia (rode antes o instalar_amd.sh)"; exit 1; }
PY=rocm/Scripts/python.exe
HF=rocm/Scripts/hf.exe
[ -f "$PY" ] || { echo "FALTA o Python da AMD (sh tools/ia_workers/instalar_amd.sh)"; exit 1; }
confere() { # arquivo sha256
    got=$(sha256sum "$1" | cut -d' ' -f1)
    if [ "$got" = "$2" ]; then echo "ok (SHA-256): $1"; else echo "SHA-256 DIFERENTE: $1 ($got)"; return 1; fi
}
# 1. o código (só o gerador de forma é usado)
if [ ! -d hunyuan3d ]; then
    git clone -q https://github.com/Tencent-Hunyuan/Hunyuan3D-2.git hunyuan3d && git -C hunyuan3d checkout -q f8db63096c8282cb27354314d896feba5ba6ff8a
fi
git -C hunyuan3d rev-parse HEAD
# 2. as bibliotecas que a forma usa e que ainda não estão no Python da AMD (sem o rembg: o modelo padrão é não comercial;
#    sem o pymeshlab: é GPL e a redução da malha é a do Studio)
"$PY" -m pip install -q einops omegaconf pygltflib && echo "ok: einops, omegaconf, pygltflib"
# 3. os pesos (públicos, sem login)
R=f90a0f7df7d5e6f71109cf333f6a95a0ae3194a6
"$HF" download tencent/Hunyuan3D-2mini --revision "$R" --local-dir modelos/hunyuan3d-2mini \
    --include "hunyuan3d-dit-v2-mini-turbo/*" --include "hunyuan3d-vae-v2-mini-turbo/*" --include "LICENSE" --include "NOTICE" --include "config.json" \
    --exclude "*.ckpt" > /dev/null || echo "FALHOU o download do Hunyuan3D-2mini"
confere modelos/hunyuan3d-2mini/hunyuan3d-dit-v2-mini-turbo/model.fp16.safetensors bdbcef30dd0149a281e17d5b5b1fdad1122c904e098a42f3100e04e03c247bc4
confere modelos/hunyuan3d-2mini/hunyuan3d-vae-v2-mini-turbo/model.fp16.safetensors 5dcaca67a8da9e7079fb7b55714a572d0651ac95983bb43099913feaf6738f94
echo FIM
