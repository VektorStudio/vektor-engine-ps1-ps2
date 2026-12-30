#!/usr/bin/env sh
# Instala as ferramentas da engine de PS2 em tools/ps2/ (fora do git). Só ferramentas abertas:
#   - ps2dev v2.0.0 para Windows (compiladores do EE e do IOP, ps2sdk AFL-2.0, gsKit AFL-2.0), do GitHub oficial;
#   - as DLLs de 32 bits do MinGW que esse compilador precisa (repo.msys2.org, SHA-256 conferido pelo índice);
#   - o emulador Play! 0.72 (BSD-2), de purei.org, só para os testes (tem BIOS própria: não precisa da BIOS do console).
# Confere o SHA-256 de cada download; se não bater, para e não instala.
# Uso (na raiz do repositório, no Git Bash): sh tools/ps2_setup/instalar.sh
# Precisa de: curl, tar, Python 3.14+ (lê .zst) e o 7-Zip (para abrir o instalador do Play!).
set -eu

RAIZ=$(cd "$(dirname "$0")/../.." && pwd)
DL="$RAIZ/tools/ps2/dl"
mkdir -p "$DL"

PS2DEV_URL="https://github.com/ps2dev/ps2dev/releases/download/v2.0.0/ps2dev-windows-latest.tar.gz"
PS2DEV_SHA="bab98ee210c62aa3bd98d9bdda2af3f92a628e6e3d63e4b52f243ae56e3eb4ce"
PLAY_URL="https://www.purei.org/downloads/play/stable/0.72/Play-x86-64.exe"
# o site do Play! não publica a soma: esta é a do arquivo baixado e testado em 2026-10-13
PLAY_SHA="466e3bebc4839726682c95c63004847b43244cbe74fb0afcbbba413561fb0f3a"

baixar() { # url arquivo sha
    if [ ! -f "$2" ]; then
        echo "Baixando $1"
        curl -fL --retry 3 -o "$2.part" "$1"
        mv "$2.part" "$2"
    fi
    got=$(sha256sum "$2" | cut -d' ' -f1)
    if [ "$got" != "$3" ]; then
        echo "ERRO: SHA-256 de $2 não confere (esperado $3, veio $got). Apague o arquivo e rode de novo." >&2
        exit 1
    fi
    echo "OK $2 (SHA-256 confere)"
}

# 1) ps2dev
baixar "$PS2DEV_URL" "$DL/ps2dev.tar.gz" "$PS2DEV_SHA"
if [ ! -f "$RAIZ/tools/ps2/ps2dev/ps2dev/ee/bin/mips64r5900el-ps2-elf-gcc.exe" ]; then
    mkdir -p "$RAIZ/tools/ps2/ps2dev"
    echo "Extraindo o ps2dev (uns minutos)"
    # no Windows o tar não cria alguns atalhos (symlinks) dos utilitários do bzip2 em ps2sdk/ports/bin; eles não são
    # usados. Qualquer outro erro aparece na conferência abaixo.
    tar -xzf "$DL/ps2dev.tar.gz" -C "$RAIZ/tools/ps2/ps2dev" 2>"$DL/tar_erros.txt" || true
    if grep -v "Cannot create symlink\|Exiting with failure status" "$DL/tar_erros.txt" | grep -q .; then
        cat "$DL/tar_erros.txt" >&2
        echo "ERRO: a extração do ps2dev falhou (acima)." >&2
        exit 1
    fi
fi
for f in ee/bin/mips64r5900el-ps2-elf-gcc.exe iop/bin/mipsel-none-elf-gcc.exe ps2sdk/samples/Makefile.eeglobal ps2sdk/ee/lib/libdraw.a; do
    if [ ! -f "$RAIZ/tools/ps2/ps2dev/ps2dev/$f" ]; then
        echo "ERRO: falta tools/ps2/ps2dev/ps2dev/$f depois da extração." >&2
        exit 1
    fi
done

# 2) DLLs do MinGW de 32 bits
PY=${PYTHON:-python}
"$PY" "$RAIZ/tools/ps2_setup/msys_dlls.py" "$RAIZ/tools/ps2/ps2dev/ps2dev"

# 3) Play!
baixar "$PLAY_URL" "$DL/Play-x86-64.exe" "$PLAY_SHA"
if [ ! -f "$RAIZ/tools/ps2/play/Play.exe" ]; then
    SETEZIP=${SETEZIP:-}
    for c in "$SETEZIP" "/c/Program Files/7-Zip/7z.exe" "$(command -v 7z 2>/dev/null || true)"; do
        if [ -n "$c" ] && [ -f "$c" ]; then SETEZIP=$c; break; fi
    done
    if [ -z "$SETEZIP" ] || [ ! -f "$SETEZIP" ]; then
        echo "ERRO: o 7-Zip não foi achado (instale de 7-zip.org ou ponha o caminho em SETEZIP=)." >&2
        exit 1
    fi
    "$SETEZIP" x -y -o"$RAIZ/tools/ps2/play" "$DL/Play-x86-64.exe" >/dev/null
fi

echo "Pronto. Confira com: ps1cli ps2 status"
