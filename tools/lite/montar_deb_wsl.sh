#!/usr/bin/env bash
set -euo pipefail

PLATAFORMA="${1:-todas}"
VERSAO="${2:-1.0.0}"
STAGE_WIN="${3:?Informe pasta stage}"
OUT_WIN="${4:?Informe pasta saida}"

WORK_ROOT="/tmp/vektor_deb_stage_$$"
rm -rf "$WORK_ROOT"
mkdir -p "$WORK_ROOT"

build_one_deb() {
  local plat="$1"        # ps1 ou ps2
  local app_src="$2"     # pasta publicada
  local bin_main="$3"    # PS1VektorStudioLite ou PS2VektorStudioLite
  local pkg_name="vektor-engine-${plat}-lite"
  local cmd_name="vektor-${plat}-lite"
  local env_prefix
  local console_title
  local desc_curta
  local desc_longa

  if [ "$plat" = "ps1" ]; then
    env_prefix="PS1ENGINE"
    console_title="PlayStation 1"
    desc_curta="Vektor Engine Studio Lite para PlayStation 1 (Debian/Ubuntu/Mint)"
    desc_longa=" Interface grafica Avalonia completa para desenvolver jogos de PlayStation 1
 em modo manual ou assistido por IA, com Cockpit de Silicio (RAM/VRAM/SPU/GTE)."
  else
    env_prefix="PS2ENGINE"
    console_title="PlayStation 2"
    desc_curta="Vektor Engine Studio Lite para PlayStation 2 (Debian/Ubuntu/Mint)"
    desc_longa=" Interface grafica Avalonia completa para desenvolver jogos de PlayStation 2
 com Cockpit Manual+IA, Raytracing Hibrido PRT/SH1, VTPK DMA e Arenas 32 MB."
  fi

  local pkg_dir="${WORK_ROOT}/${pkg_name}_${VERSAO}_amd64"
  mkdir -p "${pkg_dir}/DEBIAN"
  mkdir -p "${pkg_dir}/opt/${pkg_name}"
  mkdir -p "${pkg_dir}/usr/bin"
  mkdir -p "${pkg_dir}/usr/share/applications"
  mkdir -p "${pkg_dir}/usr/share/icons/hicolor/256x256/apps"

  echo "-> Copiando arquivos de ${pkg_name} para stage Linux POSIX..."
  cp -a "${app_src}/." "${pkg_dir}/opt/${pkg_name}/"
  cp -f "${STAGE_WIN}/vektor_icon_256.png" "${pkg_dir}/usr/share/icons/hicolor/256x256/apps/${pkg_name}.png"

  cat > "${pkg_dir}/usr/bin/${cmd_name}" <<EOF
#!/usr/bin/env bash
set -euo pipefail
export ${env_prefix}_LITE=1
export ${env_prefix}_LITE_HOME="/opt/${pkg_name}"
if ! ldconfig -p 2>/dev/null | grep -q 'libicuuc\.so'; then
  export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
fi
exec "/opt/${pkg_name}/${bin_main}" "\$@"
EOF

  cat > "${pkg_dir}/usr/bin/${cmd_name}-cli" <<EOF
#!/usr/bin/env bash
set -euo pipefail
export ${env_prefix}_LITE=1
export ${env_prefix}_LITE_HOME="/opt/${pkg_name}"
if ! ldconfig -p 2>/dev/null | grep -q 'libicuuc\.so'; then
  export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
fi
exec "/opt/${pkg_name}/bin/ps1cli" "\$@"
EOF

  local extra_apt=""
  local extra_notas=""
  if [ "$plat" = "ps2" ]; then
    extra_apt="lua5.4"
    extra_notas="echo \"\"
echo \"Componentes nativos Linux opcionais (nao estao no apt padrao do Debian):\"
echo \"  - Toolchain PS2 Linux (ps2dev): https://github.com/ps2dev/ps2dev/releases (baixe ps2dev-ubuntu-latest.tar.gz e extraia em /opt/vektor-engine-ps2-lite/tools/ps2/ps2dev)\"
echo \"  - Emulador Play! Linux (BIOS HLE propria): https://purei.org/downloads.php (AppImage ou Flatpak)\"
echo \"  - PCSX2 Linux (opcional, exige BIOS propria do PS2): https://pcsx2.net/downloads/\"
echo \"  - IAs opcionais (qualquer GPU): abra o Studio -> Diagnostico -> Gerenciador de IAs\""
  else
    extra_notas="echo \"\"
echo \"Componentes nativos Linux opcionais (nao estao no apt padrao do Debian):\"
echo \"  - Toolchain PS1 Linux (mipsel-none-elf-gcc): instale via PSn00bSDK ou extraia em /opt/vektor-engine-ps1-lite/tools/toolchains/ps1\"
echo \"  - psxavenc Linux (videos .STR): https://github.com/WonderfulToolchain/psxavenc/releases\"
echo \"  - DuckStation Linux (use com /opt/vektor-engine-ps1-lite/tools/openbios/openbios.bin): https://github.com/stenzek/duckstation/releases\"
echo \"  - IAs opcionais (qualquer GPU): abra o Studio -> Diagnostico -> Gerenciador de IAs\""
  fi
  cat > "${pkg_dir}/usr/bin/${cmd_name}-setup" <<EOF
#!/usr/bin/env bash
set -euo pipefail
echo "=== Instalador de Dependencias Debian - Vektor Engine ${console_title} Lite ==="
PKGS="make python3 python3-venv python3-pip ffmpeg curl unzip git adb blender ${extra_apt}"
if [ "\$(id -u)" -eq 0 ]; then
  apt-get update && apt-get install -y \$PKGS
elif command -v pkexec >/dev/null 2>&1; then
  pkexec sh -c "apt-get update && apt-get install -y \$PKGS"
else
  sudo apt-get update && sudo apt-get install -y \$PKGS
fi
${extra_notas}
echo ""
echo "OK! Dependencias Debian instaladas. Abra o app pelo menu ou digite: ${cmd_name}"
EOF

  cat > "${pkg_dir}/usr/share/applications/${pkg_name}.desktop" <<EOF
[Desktop Entry]
Type=Application
Version=1.0
Name=Vektor Engine ${console_title} Lite
GenericName=Estudio de Jogos ${console_title}
Comment=IDE grafica para criacao de jogos de ${console_title} (manual e assistida por IA)
Exec=/usr/bin/${cmd_name} %F
Icon=${pkg_name}
Terminal=false
Categories=Development;IDE;Game;
StartupWMClass=${bin_main}
EOF

  local installed_kb
  installed_kb="$(du -sk "${pkg_dir}/opt" "${pkg_dir}/usr" | awk '{s+=$1} END {print s}')"

  cat > "${pkg_dir}/DEBIAN/control" <<EOF
Package: ${pkg_name}
Version: ${VERSAO}
Section: devel
Priority: optional
Architecture: amd64
Installed-Size: ${installed_kb}
Maintainer: Vektor Engine <suporte@vektorengine.local>
Depends: libc6, libgcc-s1 | libgcc1, libstdc++6, libx11-6, libice6, libsm6, libfontconfig1, zlib1g, libssl3 | libssl1.1, xdg-utils
Recommends: libicu78 | libicu76 | libicu74 | libicu72 | libicu70 | libicu67, fonts-noto-color-emoji, pipewire-audio-client-libraries | pulseaudio-utils | alsa-utils, zenity | kdialog, make, python3, python3-venv, python3-pip, ffmpeg, curl, unzip, git, adb, blender, pkexec${extra_apt:+, ${extra_apt}}
Description: ${desc_curta}
${desc_longa}
EOF

  cat > "${pkg_dir}/DEBIAN/postinst" <<'EOF'
#!/bin/sh
set -e
if command -v update-desktop-database >/dev/null 2>&1; then
  update-desktop-database -q /usr/share/applications || true
fi
if command -v gtk-update-icon-cache >/dev/null 2>&1; then
  gtk-update-icon-cache -q -t -f /usr/share/icons/hicolor || true
fi
exit 0
EOF

  cat > "${pkg_dir}/DEBIAN/postrm" <<'EOF'
#!/bin/sh
set -e
if command -v update-desktop-database >/dev/null 2>&1; then
  update-desktop-database -q /usr/share/applications || true
fi
exit 0
EOF

  # Permissoes POSIX estritas exigidas pelo dpkg-deb e Lintian
  find "${pkg_dir}" -type d -exec chmod 0755 {} +
  find "${pkg_dir}" -type f -exec chmod 0644 {} +
  chmod 0755 "${pkg_dir}/DEBIAN/postinst" "${pkg_dir}/DEBIAN/postrm"
  chmod 0755 "${pkg_dir}/usr/bin/${cmd_name}" "${pkg_dir}/usr/bin/${cmd_name}-cli" "${pkg_dir}/usr/bin/${cmd_name}-setup"
  chmod 0755 "${pkg_dir}/opt/${pkg_name}/${bin_main}"
  [ -f "${pkg_dir}/opt/${pkg_name}/bin/ps1cli" ] && chmod 0755 "${pkg_dir}/opt/${pkg_name}/bin/ps1cli"
  [ -f "${pkg_dir}/opt/${pkg_name}/bin/ps2servidor" ] && chmod 0755 "${pkg_dir}/opt/${pkg_name}/bin/ps2servidor"
  find "${pkg_dir}/opt/${pkg_name}" -name "*.so" -exec chmod 0755 {} +

  local deb_tmp="${WORK_ROOT}/${pkg_name}_${VERSAO}_amd64.deb"
  dpkg-deb --build --root-owner-group "${pkg_dir}" "${deb_tmp}"
  cp -f "${deb_tmp}" "${OUT_WIN}/${pkg_name}_${VERSAO}_amd64.deb"
  echo "OK: ${OUT_WIN}/${pkg_name}_${VERSAO}_amd64.deb"
}

if [ "$PLATAFORMA" = "todas" ] || [ "$PLATAFORMA" = "ps1" ]; then
  build_one_deb "ps1" "${STAGE_WIN}/ps1_app" "PS1VektorStudioLite"
fi

if [ "$PLATAFORMA" = "todas" ] || [ "$PLATAFORMA" = "ps2" ]; then
  build_one_deb "ps2" "${STAGE_WIN}/ps2_app" "PS2VektorStudioLite"
fi

rm -rf "$WORK_ROOT"
