#!/usr/bin/env bash
set -euo pipefail

# Bootstrap do ambiente Vektor Engine (PS1 & PS2) para Linux / macOS
# Uso:
#   ./scripts/bootstrap.sh               # Verifica pre-requisitos e restaura .NET
#   ./scripts/bootstrap.sh --clone-refs  # Tambem clona repositorios de referencia PS2 (shallow)
#   ./scripts/bootstrap.sh --skip-restore

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT_DIR="$(cd "$SCRIPT_DIR/.." && pwd)"
cd "$ROOT_DIR"

CLONE_REFS=0
SKIP_RESTORE=0
for arg in "$@"; do
  case "$arg" in
    --clone-refs) CLONE_REFS=1 ;;
    --skip-restore) SKIP_RESTORE=1 ;;
    *) echo "Opcao desconhecida: $arg"; exit 2 ;;
  esac
done

echo "=== Vektor Engine Blueprint Bootstrap (POSIX) ==="

MISSING=()
for cmd in dotnet python3 git; do
  if command -v "$cmd" >/dev/null 2>&1; then
    echo "[OK] $cmd: $("$cmd" --version 2>&1 | head -n 1)"
  else
    echo "[FALTA] $cmd"
    MISSING+=("$cmd")
  fi
done

mkdir -p build output logs engines/ps2/terceiros/referencias tools/toolchains

if [ "$CLONE_REFS" -eq 1 ]; then
  if ! command -v python3 >/dev/null 2>&1 || ! command -v git >/dev/null 2>&1; then
    echo "[ERRO] python3 e git sao necessarios para --clone-refs"
    exit 1
  fi
  python3 - <<'PY'
import json, pathlib, subprocess
manifest = json.loads(pathlib.Path("deps.manifest.json").read_text(encoding="utf-8"))
for r in manifest.get("referenceRepos", []):
    url = r.get("url")
    dest = pathlib.Path(r["localDir"])
    if not url:
        continue
    if dest.exists() and any(dest.iterdir()):
        print(f"[SKIP] {r['name']} ja existe em {dest}")
        continue
    dest.parent.mkdir(parents=True, exist_ok=True)
    print(f"[CLONE] {r['name']} <- {url}")
    subprocess.run(["git", "clone", "--depth", "1", url, str(dest)], check=True)
PY
fi

if [ "$SKIP_RESTORE" -eq 0 ] && command -v dotnet >/dev/null 2>&1 && [ -f "Ps1EngineStudio.sln" ]; then
  echo ""
  echo "Restaurando pacotes .NET..."
  dotnet restore Ps1EngineStudio.sln
fi

if [ "${#MISSING[@]}" -gt 0 ]; then
  echo ""
  echo "Atencao: instale os itens ausentes: ${MISSING[*]}"
  exit 1
fi

echo ""
echo "Bootstrap concluido. Proximo passo: dotnet build Ps1EngineStudio.sln -c Release"
