#!/usr/bin/env bash
# A entrada do container da engine: liga as ferramentas do container nos lugares que o repositório espera (tools/ps2 e o
# Lua do PC ficam fora do git) e mostra o que está pronto. Ver docker/linux-ci/LEIAME.md.
set -euo pipefail

RAIZ=/engine
# a 1ª vez: o código vem do repositório git do host (montado em /repo.git)
if [ ! -d "$RAIZ/.git" ] && [ -d /repo.git ] && [ -z "$(ls -A "$RAIZ" 2>/dev/null)" ]; then
    git clone -q /repo.git "$RAIZ" && echo "engine: clonado de /repo.git"
fi
if [ -f "$RAIZ/tools/verify/verify.py" ]; then
    # o validador dos scripts do PS2 procura tools/ps2/lua_pc/lua (Ps2ScriptIa.LuaPc, Ps2Oclusao)
    mkdir -p "$RAIZ/tools/ps2/lua_pc"
    ln -sfn /opt/lua_pc/lua "$RAIZ/tools/ps2/lua_pc/lua"
    # o FFmpeg do Ubuntu onde o Ffmpeg.Find procura (tools/ffmpeg/*/bin): m�sicas e v�deos do build do PS2
    mkdir -p "$RAIZ/tools/ffmpeg/linux/bin"
    ln -sfn /usr/bin/ffmpeg "$RAIZ/tools/ffmpeg/linux/bin/ffmpeg"
    ln -sfn /usr/bin/ffprobe "$RAIZ/tools/ffmpeg/linux/bin/ffprobe"
    echo "engine: o repositório está em $RAIZ"
else
    echo "engine: $RAIZ ainda não tem o repositório (falta montar /repo.git; ver o LEIAME.md)"
fi
echo "engine: ps2dev $(mips64r5900el-ps2-elf-gcc --version | head -1)"
echo "engine: PS1 $(mipsel-none-elf-gcc --version | head -1)"
echo "engine: .NET $(dotnet --version)"
exec "$@"
