# Distribuição Linux Debian / Ubuntu / Mint (`.deb` `amd64`)

Esta pasta documenta os pacotes nativos `.deb` da **Vektor Engine Lite** para distribuições baseadas em Debian (`amd64`).

## Download oficial (pronto para instalar)
- **[GitHub Releases (`v1.0.0` / Latest)](https://github.com/VektorStudio/vektor-engine-ps1-ps2/releases/latest)**:
  - `vektor-engine-ps1-lite_1.0.0_amd64.deb` (~66,9 MB)
  - `vektor-engine-ps2-lite_1.0.0_amd64.deb` (~67,5 MB)
  - `SHA256SUMS.txt`

## Instalação no Debian / Ubuntu / Mint
```bash
sha256sum -c SHA256SUMS.txt
sudo apt install ./vektor-engine-ps1-lite_1.0.0_amd64.deb
sudo apt install ./vektor-engine-ps2-lite_1.0.0_amd64.deb
```

## Comandos instalados no sistema
- **PS1:** `vektor-ps1-lite` (Studio), `vektor-ps1-lite-cli` (`ps1cli`), `vektor-ps1-lite-setup` (instala dependências `apt`)
- **PS2:** `vektor-ps2-lite` (Studio), `vektor-ps2-lite-cli` (`ps1cli`), `vektor-ps2-lite-setup` (instala dependências `apt` + `lua5.4`)

## Compilar localmente no Linux ou via GitHub Actions
- Local: `./tools/lite/build_deb_linux.sh todas 1.0.0 ./dist/deb`
- Nuvem: **Actions → Build Linux Debian (.deb) → Run workflow** (ou automaticamente a cada tag `v*`).
