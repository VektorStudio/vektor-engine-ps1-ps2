#!/usr/bin/env sh
# Baixa o AthenaEnv (ambiente JavaScript para PS2, licença MIT, https://github.com/DanielSant0s/AthenaEnv) do GitHub
# oficial para tools/ps2/athenaenv/ (fora do git), como REFERÊNCIA de estudo, e tira o material que não é MIT nem livre:
#   - fontes da Microsoft (Consolas, Segoe UI), a do Minecraft e a LEMONMILK (licença própria);
#   - os sons dos exemplos (pong e bin/sounds: o "Nokia Tune" é música protegida; os outros, de origem não declarada);
#   - os modelos de terceiros do exemplo render (Sketchfab/glTF, outras licenças).
# Ficam: o código (MIT; as bibliotecas de dentro são MIT/BSD: QuickJS, BearSSL, cgltf, fast_obj, ODE na opção BSD), os
# scripts de exemplo do autor e as fontes livres (Karla e Quicksand, OFL; DejaVu, licença livre).
# Uso (na raiz do repositório): sh tools/ps2_setup/athenaenv.sh
set -eu

RAIZ=$(cd "$(dirname "$0")/../.." && pwd)
DL="$RAIZ/tools/ps2/dl"
DEST="$RAIZ/tools/ps2/athenaenv"
mkdir -p "$DL"
curl -fL --retry 3 -o "$DL/athenaenv-main.zip.part" https://codeload.github.com/DanielSant0s/AthenaEnv/zip/refs/heads/main
mv "$DL/athenaenv-main.zip.part" "$DL/athenaenv-main.zip"
echo "SHA-256 do que foi baixado (o ramo main muda; anote se quiser repetir igual):"
sha256sum "$DL/athenaenv-main.zip"
rm -rf "$DEST"
mkdir -p "$DEST"
(cd "$DEST" && unzip -q "$DL/athenaenv-main.zip")
A="$DEST/AthenaEnv-main"
test -f "$A/LICENSE" && grep -q "MIT License" "$A/LICENSE" || { echo "ERRO: o LICENSE não é mais MIT; nada foi usado." >&2; exit 1; }
rm -f "$A/bin/fonts/CONSOLA.TTF" "$A/bin/fonts/CONSOLAB.TTF" "$A/bin/fonts/consolai.ttf" "$A/bin/fonts/Consolas.ttf" \
      "$A/bin/fonts/consolaz.ttf" "$A/bin/fonts/Segoe UI.ttf" "$A/bin/fonts/minecraft.ttf" "$A/bin/fonts/LEMONMILK-"*.otf
rm -f "$A/bin/pong/"*.wav "$A/bin/pong/"*.adp
rm -rf "$A/bin/sounds"
rm -rf "$A/bin/render"
cat > "$DEST/LEIAME.txt" <<'TXT'
AthenaEnv (MIT), baixado do GitHub oficial por tools/ps2_setup/athenaenv.sh, só como referência de estudo da engine de
PS2 do PS1 Engine Studio. Foram tirados: as fontes da Microsoft (Consolas, Segoe UI), a do Minecraft, a LEMONMILK, os sons
do exemplo pong e os modelos de terceiros do exemplo render. Nada daqui é copiado para a engine (que é código próprio
sobre o ps2sdk); ver docs/REFERENCIAS_EXTERNAS.md. Também saíram os sons de bin/sounds (o "Nokia Tune" é música
protegida).
TXT
echo "Pronto: $DEST (o que foi tirado está em $DEST/LEIAME.txt)"
