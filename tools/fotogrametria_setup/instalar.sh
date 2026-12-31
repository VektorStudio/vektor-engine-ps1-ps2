#!/usr/bin/env sh
# Instala as duas ferramentas da fotogrametria do Modelo 3D exato (item 57, aval do usuário em 20/10/2026), só para uso
# local no PC (fora do git, em tools/fotogrametria/), com o SHA-256 conferido contra o que o GitHub publica:
# - o COLMAP 4.2.1 sem CUDA (BSD-3, github.com/colmap/colmap): as poses das fotos e a nuvem de pontos;
# - o OpenMVS 2.4.0 (AGPL-3.0, github.com/cdcseacave/openMVS): a malha densa e a textura, pela CPU.
# A AGPL vale só para o OpenMVS e só porque ele roda aqui no PC: ele NÃO vai com o jogo nem com o Studio distribuído
# (o jogo leva só a malha que sai dele, que é do usuário). A placa AMD não tem CUDA: os dois rodam pela CPU.
# Uso (na raiz do repositório): sh tools/fotogrametria_setup/instalar.sh
set -eu

RAIZ=$(cd "$(dirname "$0")/../.." && pwd)
# num worktree, as ferramentas ficam no repositório principal (como o tools/ia)
COMUM=$(git -C "$RAIZ" rev-parse --path-format=absolute --git-common-dir 2>/dev/null | sed 's#/.git$##' || true)
[ -n "$COMUM" ] && [ -d "$COMUM/tools" ] && RAIZ="$COMUM"
DEST="${PS1_FOTOGRAMETRIA_DIR:-$RAIZ/tools/fotogrametria}"
DL="$DEST/dl"
mkdir -p "$DL"

baixar() { # arquivo url sha
    if [ ! -f "$DL/$1" ]; then
        curl -fL --retry 3 -o "$DL/$1.part" "$2"
        mv "$DL/$1.part" "$DL/$1"
    fi
    echo "$3  $DL/$1" | sha256sum -c - || { rm -f "$DL/$1"; echo "ERRO: SHA-256 errado em $1; o arquivo foi apagado" >&2; exit 1; }
}

baixar colmap-x64-windows-nocuda.zip https://github.com/colmap/colmap/releases/download/4.2.1/colmap-x64-windows-nocuda.zip \
    c493d88cb4a43f21afba42cb55bf786e5434a0420e73db0ba1454c5d8b3686ae
baixar OpenMVS_Windows_x64.zip https://github.com/cdcseacave/openMVS/releases/download/v2.4.0/OpenMVS_Windows_x64.zip \
    0c31660c15c9ebc4c106873cf67564d9570d404aef7a6403451da1b6178b2167

rm -rf "$DEST/colmap" "$DEST/openmvs"
mkdir -p "$DEST/colmap" "$DEST/openmvs"
unzip -q "$DL/colmap-x64-windows-nocuda.zip" -d "$DEST/colmap"
unzip -q "$DL/OpenMVS_Windows_x64.zip" -d "$DEST/openmvs"
COLMAP=$(find "$DEST/colmap" -iname colmap.exe | head -1)
MVS=$(find "$DEST/openmvs" -iname DensifyPointCloud.exe | head -1)
[ -n "$COLMAP" ] || { echo "ERRO: não achei o colmap.exe no pacote" >&2; exit 1; }
[ -n "$MVS" ] || { echo "ERRO: não achei o DensifyPointCloud.exe no pacote" >&2; exit 1; }
cat > "$DEST/LEIAME.txt" <<FIM
Ferramentas locais da fotogrametria (item 57). Não vão para o git nem com o jogo.
COLMAP 4.2.1 (BSD-3): $COLMAP
OpenMVS 2.4.0 (AGPL-3.0, uso local): $(dirname "$MVS")
FIM
echo "COLMAP: $COLMAP"
echo "OpenMVS: $(dirname "$MVS")"
echo "Fotogrametria pronta em $DEST"
