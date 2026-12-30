#!/usr/bin/env sh
# Compila o Lua 5.4.6 para o PC (lua.org, licença MIT) em tools/ps2/lua_pc/lua.exe (fora do git), com inteiros e
# floats de 32 bits (LUA_32BITS), os mesmos do Lua do jogo de PS2 (o port do ps2sdk-ports é o 5.4.6 com LUA_USE_PS2).
# Serve para conferir no PC os scripts do jogo (tools/ps2_lua/validar.lua): os gerados pela IA (Qwen2.5-Coder) e os
# escritos à mão, antes de ir para o console.
# Uso (na raiz do repositório): sh tools/ps2_setup/lua_pc.sh
set -eu

RAIZ=$(cd "$(dirname "$0")/../.." && pwd)
VER=5.4.6
SHA=7d5ea1b9cb6aa0b59ca3dde1c6adcb57ef83a1ba8e5432c0ecd06bf439b3ad88
DL="$RAIZ/tools/ps2/dl"
FONTE="$RAIZ/tools/ps2/fontes/lua-$VER"
SAIDA="$RAIZ/tools/ps2/lua_pc"
command -v gcc >/dev/null 2>&1 || { echo "ERRO: falta o gcc do PC (w64devkit ou MinGW)" >&2; exit 1; }
mkdir -p "$DL" "$RAIZ/tools/ps2/fontes" "$SAIDA"
if [ ! -f "$DL/lua-$VER.tar.gz" ]; then
    curl -fL --retry 3 -o "$DL/lua-$VER.tar.gz.part" "https://www.lua.org/ftp/lua-$VER.tar.gz"
    mv "$DL/lua-$VER.tar.gz.part" "$DL/lua-$VER.tar.gz"
fi
echo "$SHA  $DL/lua-$VER.tar.gz" | sha256sum -c - || { rm -f "$DL/lua-$VER.tar.gz"; echo "ERRO: SHA-256 errado; o arquivo foi apagado" >&2; exit 1; }
# (item 55) o mesmo Lua com os números de 64 bits, o do PC comum: o gate confere que o combate do Mesh Depth dá a mesma
# soma no de 32 (o do PS2) e no de 64, como o combate/testes/rodar.sh do projeto
rm -rf "$FONTE"
(cd "$RAIZ/tools/ps2/fontes" && tar xzf "$DL/lua-$VER.tar.gz")
(cd "$FONTE/src" && gcc -O2 -std=gnu99 -o "$SAIDA/lua64.exe" $(ls *.c | grep -v '^luac\.c$') -lm)
rm -rf "$FONTE"
(cd "$RAIZ/tools/ps2/fontes" && tar xzf "$DL/lua-$VER.tar.gz")
cd "$FONTE/src"
# int e float de 32 bits, como no PS2: o luaconf.h do 5.4.6 fixa LUA_32BITS em 0 (um -D não vence), então troca lá
sed -i 's/^#define LUA_32BITS	0$/#define LUA_32BITS	1/' luaconf.h
grep -q '^#define LUA_32BITS.1$' luaconf.h || { echo "ERRO: não achei o LUA_32BITS no luaconf.h" >&2; exit 1; }
# tudo menos o luac
gcc -O2 -std=gnu99 -o "$SAIDA/lua.exe" $(ls *.c | grep -v '^luac\.c$') -lm
cp "$FONTE/README" "$SAIDA/LEIAME_LUA.txt" 2>/dev/null || true
echo "Lua $VER do PC pronto em tools/ps2/lua_pc/lua.exe (32 bits, como o do PS2) e lua64.exe (64 bits)"
