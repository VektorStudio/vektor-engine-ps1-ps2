#!/usr/bin/env bash
# Prepara o ambiente de build da Vektor Engine na sessão ATUAL (Git Bash / MSYS).
# Uso:  source tools/env.sh

_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
_win_home="$(cygpath -u "$USERPROFILE" 2>/dev/null || echo "$HOME")"
_localappdata="$(cygpath -u "$LOCALAPPDATA" 2>/dev/null || echo "$HOME/AppData/Local")"

: "${PS1_GCC_BIN:=$_win_home/Downloads/gcc-mipsel-none-elf-12.3.0-windows/bin}"
for d in "$PS1_GCC_BIN" "/c/w64devkit/bin" "$_localappdata/Microsoft/dotnet"; do
    if [ -d "$d" ]; then
        case ":$PATH:" in *":$d:"*) ;; *) PATH="$d:$PATH" ;; esac
    else
        echo "AVISO: diretório não encontrado: $d" >&2
    fi
done
export PATH PS1_GCC_BIN
export PS1_DUCKSTATION="$_localappdata/Programs/DuckStation/duckstation-qt-x64-ReleaseLTCG.exe"
export PS1_BIOS="$_root/bios/SCPH1001.BIN"
export DOTNET_ROOT="$_localappdata/Microsoft/dotnet"
echo "Vektor Engine: ambiente configurado (raiz: $_root)"
