#!/usr/bin/env sh
# O ODE (Open Dynamics Engine 0.5, de 2004, a física de corpos rígidos que o AthenaEnv usa; TJ5a, 17/11/2026) compilado
# SEM MUDAR o código, do jeito que o ps2sdk-ports traz, e instalado no ps2dev do projeto (tools/ps2/ps2dev, fora do git),
# como o Lua: $PS2SDK/ports/lib/libode.a e $PS2SDK/ports/include/ode/*.h. A engine do PS2 liga com -lode.
#
# A licença: o ODE é duplo (LGPL-2.1 ou BSD); o projeto usa a BSD (LICENSE-BSD.TXT, copiada para
# $PS2SDK/ports/include/ode/LICENSE-BSD.TXT). A colisão por malha (trimesh) fica DESLIGADA: ela pede o OPCODE, cuja
# licença não está escrita na cópia do ps2sdk-ports (docs/DIVIDAS_TECNICAS.md). Isso é só a lista do que se compila: os
# arquivos do ODE não mudam.
#
# A fonte: a cópia do ps2sdk-ports em engines/ps2/terceiros/referencias/ps2sdk-ports-master/ps2sdk-ports-master/ode (fora
# do git; vem do https://github.com/ps2dev/ps2sdk-ports) ou o caminho dado em ODE_FONTE.
# Uso (na raiz do repositório, no Git Bash): sh tools/ps2_setup/ode.sh
set -eu

RAIZ=$(cd "$(dirname "$0")/../.." && pwd)
FONTE=${ODE_FONTE:-"$RAIZ/engines/ps2/terceiros/referencias/ps2sdk-ports-master/ps2sdk-ports-master/ode"}
[ -f "$FONTE/ode/src/Makefile" ] || { echo "ODE não encontrado em $FONTE (baixe o ps2sdk-ports ou passe ODE_FONTE)"; exit 1; }

# o caminho curto do Windows (o make do ps2sdk não aceita espaço no caminho, como no gate)
DEV="$RAIZ/tools/ps2/ps2dev/ps2dev"
if command -v powershell >/dev/null 2>&1; then
    DEV=$(powershell -NoProfile -Command "(New-Object -ComObject Scripting.FileSystemObject).GetFolder('$(cygpath -w "$DEV")').ShortPath" | tr -d '\r')
    DEV=$(cygpath -m "$DEV")
fi
export PS2DEV="$DEV" PS2SDK="$DEV/ps2sdk"
export PATH="$(cygpath -u "$DEV")/bin:$(cygpath -u "$DEV")/ee/bin:/c/w64devkit/bin:$PATH"

TMP=$(mktemp -d)
cp -r "$FONTE" "$TMP/ode"
mkdir -p "$TMP/ode/lib"
# os objetos do ode/src menos os 8 da colisão por malha (collision_trimesh*): o resto é a lista do Makefile do port
OBJS="fastdot.o fastldlt.o fastlsolve.o fastltsolve.o array.o collision_kernel.o collision_quadtreespace.o \
collision_space.o collision_std.o collision_transform.o collision_util.o error.o export-dif.o joint.o lcp.o mass.o mat.o \
matrix.o memory.o misc.o obstack.o ode.o odemath.o quickstep.o rotation.o step.o stepfast.o testing.o timer.o util.o"
make -C "$TMP/ode/ode/src" ODE_OBJS="$OBJS" \
    EE_CFLAGS="-D_EE -G0 -O2 -Wall -DDISABLE_TIMERS -DNO_SIGNAL_H -DDEBUG_ERROR -DDEBUG_VIDEO -DUSE_MATH_H -DENABLE_PS2SDK" \
    > "$TMP/ode.log" 2>&1 || { tail -30 "$TMP/ode.log"; exit 1; }

mkdir -p "$PS2SDK/ports/lib" "$PS2SDK/ports/include/ode"
cp -f "$TMP/ode/lib/libode.a" "$PS2SDK/ports/lib/"
cp -f "$TMP/ode/include/ode/"*.h "$PS2SDK/ports/include/ode/"
cp -f "$TMP/ode/LICENSE-BSD.TXT" "$PS2SDK/ports/include/ode/LICENSE-BSD.TXT"
echo "ODE instalado em $PS2SDK/ports (libode.a e include/ode); o tamanho do código:"
mips64r5900el-ps2-elf-size -t "$PS2SDK/ports/lib/libode.a" | tail -1
rm -rf "$TMP"
