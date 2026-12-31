#!/usr/bin/env bash
set -euo pipefail

# Construtor nativo de pacotes Debian (.deb) para Linux (amd64)
# Uso:
#   ./tools/lite/build_deb_linux.sh [todas|ps1|ps2] [versao] [pasta_saida]
# Exemplo:
#   ./tools/lite/build_deb_linux.sh todas 1.0.0 ./dist/deb

PLATAFORMA="${1:-todas}"
VERSAO="${2:-1.0.0}"
OUT_DIR="${3:-./dist/deb}"

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$SCRIPT_DIR/../.." && pwd)"
mkdir -p "$OUT_DIR"
OUT_ABS="$(cd "$OUT_DIR" && pwd)"

STAGE_DIR="$(mktemp -d -t vektor_deb_build_XXXXXX)"
trap 'rm -rf "$STAGE_DIR"' EXIT

echo "=== Build nativo Debian (.deb) — Vektor Engine Lite v${VERSAO} (${PLATAFORMA}) ==="
dotnet --version
dpkg-deb --version | head -n 1

# 1. Preparar icone PNG 256x256 oficial a partir de .github/assets/vektor_logo.png (fallback SVG/PNG)
ICON_PNG="${STAGE_DIR}/vektor_icon_256.png"
python3 - "$REPO_ROOT" "$ICON_PNG" <<'PY'
import pathlib, struct, sys, zlib

repo = pathlib.Path(sys.argv[1])
out_png = pathlib.Path(sys.argv[2])
logo = repo / ".github" / "assets" / "vektor_logo.png"

try:
    from PIL import Image
    if logo.exists():
        im = Image.open(logo).convert("RGBA").resize((256, 256), Image.Resampling.LANCZOS)
        im.save(out_png, optimize=True)
        print(f"[OK] Icone 256x256 gerado a partir de {logo.name} ({out_png.stat().st_size} bytes)")
        sys.exit(0)
except Exception as e:
    print(f"[INFO] Pillow indisponivel ({e}); gerando icone PNG 256x256 fallback...")

w, h = 256, 256
rows = []
for y in range(h):
    row = bytearray([0])
    for x in range(w):
        dx, dy = x - 128, y - 128
        r2 = dx * dx + dy * dy
        if r2 > 120 * 120:
            row.extend((17, 17, 27, 0))
        elif r2 > 112 * 112:
            row.extend((137, 180, 250, 255))
        else:
            in_v = abs(dx) - (160 - y) * 0.38
            if 56 <= y <= 196 and -14 <= in_v <= 14:
                row.extend((166, 227, 161, 255) if x >= 128 else (137, 180, 250, 255))
            else:
                row.extend((24, 24, 37, 255))
    rows.append(bytes(row))
raw = b"".join(rows)
def chunk(tag, data):
    return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xffffffff)
png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b"")
out_png.write_bytes(png)
print(f"[OK] Icone PNG 256x256 fallback gerado ({len(png)} bytes)")
PY

# 2. Publicar CLI (linux-x64 self-contained)
CLI_OUT="${STAGE_DIR}/cli_linux"
echo "-> Publicando ps1cli (linux-x64)..."
dotnet publish "${REPO_ROOT}/src/Ps1Engine.Cli/Ps1Engine.Cli.csproj" \
  -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=false \
  -o "$CLI_OUT" --nologo -v minimal

copy_common_assets() {
  local dest="$1"
  mkdir -p "${dest}/bin" "${dest}/tools" "${dest}/docs"
  cp -a "${CLI_OUT}/." "${dest}/bin/"
  for f in README.md LICENSE AGENTS.md; do
    [ -f "${REPO_ROOT}/${f}" ] && cp -f "${REPO_ROOT}/${f}" "${dest}/"
  done
  for tsub in fonts texture_packs modelos_padrao ia_workers sprites; do
    if [ -d "${REPO_ROOT}/tools/${tsub}" ]; then
      cp -a "${REPO_ROOT}/tools/${tsub}" "${dest}/tools/"
    fi
  done
}

# 3. Publicar PS1 Lite
if [ "$PLATAFORMA" = "todas" ] || [ "$PLATAFORMA" = "ps1" ]; then
  PS1_OUT="${STAGE_DIR}/ps1_app"
  echo "-> Publicando PS1VektorStudioLite (linux-x64)..."
  dotnet publish "${REPO_ROOT}/src/Ps1Engine.EntradaPs1Lite/Ps1Engine.EntradaPs1Lite.csproj" \
    -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=false \
    -o "$PS1_OUT" --nologo -v minimal
  copy_common_assets "$PS1_OUT"
  for bf in cdrom_master.py bin_para_vcd.py; do
    [ -f "${REPO_ROOT}/tools/${bf}" ] && cp -f "${REPO_ROOT}/tools/${bf}" "${PS1_OUT}/bin/"
  done
  [ -d "${REPO_ROOT}/engines/ps1" ] && mkdir -p "${PS1_OUT}/templates" && cp -a "${REPO_ROOT}/engines/ps1" "${PS1_OUT}/templates/"
  [ -d "${REPO_ROOT}/sdk" ] && cp -a "${REPO_ROOT}/sdk" "${PS1_OUT}/"
  find "$PS1_OUT" -type f -name "*.exe" -delete
fi

# 4. Publicar PS2 Lite + Ps2Servidor
if [ "$PLATAFORMA" = "todas" ] || [ "$PLATAFORMA" = "ps2" ]; then
  PS2_OUT="${STAGE_DIR}/ps2_app"
  SRV_OUT="${STAGE_DIR}/srv_linux"
  echo "-> Publicando PS2VektorStudioLite (linux-x64)..."
  dotnet publish "${REPO_ROOT}/src/Ps1Engine.EntradaPs2Lite/Ps1Engine.EntradaPs2Lite.csproj" \
    -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=false \
    -o "$PS2_OUT" --nologo -v minimal
  echo "-> Publicando ps2servidor (linux-x64)..."
  dotnet publish "${REPO_ROOT}/src/Ps2Servidor/Ps2Servidor.csproj" \
    -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=false \
    -o "$SRV_OUT" --nologo -v minimal
  copy_common_assets "$PS2_OUT"
  cp -a "${SRV_OUT}/." "${PS2_OUT}/bin/"
  for tsub in ps2_lua ps2_opl_arte ps2_musica ps2_personagem ps2_setup ps2_gs; do
    [ -d "${REPO_ROOT}/tools/${tsub}" ] && cp -a "${REPO_ROOT}/tools/${tsub}" "${PS2_OUT}/tools/"
  done
  [ -d "${REPO_ROOT}/engines/ps2" ] && mkdir -p "${PS2_OUT}/templates" && cp -a "${REPO_ROOT}/engines/ps2" "${PS2_OUT}/templates/"
  find "$PS2_OUT" -type f -name "*.exe" -delete
fi

# 5. Montar pacotes .deb via montar_deb_wsl.sh (funciona nativamente no Linux)
bash "${SCRIPT_DIR}/montar_deb_wsl.sh" "$PLATAFORMA" "$VERSAO" "$STAGE_DIR" "$OUT_ABS"

echo ""
echo "=== Pacotes .deb gerados ==="
ls -lh "${OUT_ABS}"/*.deb
for deb in "${OUT_ABS}"/*.deb; do
  echo "--- dpkg-deb --info $(basename "$deb") ---"
  dpkg-deb --info "$deb"
done
