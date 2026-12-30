#!/usr/bin/env sh
# SDK1 (20/11/2026): o libps2ip.a (a pilha TCP/IP lwIP do EE, que a Central PRDS liga com -lps2ip) refeito da fonte do
# ps2sdk num commit fixo, para entrar a correção do relógio que o ps2sdk do pacote ps2dev v2.0.0 (17/05/2026) não tem:
#   - 11daa5d "ps2ip: make sys_now() wrap at 2^32 ms": o sys_now() vinha do clock() de 32 bits (microssegundos) e voltava
#     a zero aos 71,6 minutos; os timers do lwIP (TCP, ARP, DHCP, DNS) paravam de disparar para sempre;
#   - a2b78da "ps2ip: compute WaitSemaTimeout() timeout in 64 bits": o prazo das esperas estourava acima de 71,6 minutos.
# Só a biblioteca do ps2ip é refeita (o resto do ps2sdk instalado fica como está). A antiga fica guardada ao lado
# (libps2ip_v2.0.0.a) para voltar: sh tools/ps2_setup/ps2ip.sh --voltar
# A fonte: o ps2sdk (AFL-2.0) e o lwIP 2.2.1 (BSD), baixados do GitHub oficial, com o SHA-256 conferido.
# Uso (na raiz do repositório, no Git Bash): sh tools/ps2_setup/ps2ip.sh
set -eu

RAIZ=$(cd "$(dirname "$0")/../.." && pwd)
DL="$RAIZ/tools/ps2/dl"
mkdir -p "$DL"

SDK_COMMIT="cf9557d3c931544c6940c0f5e1ad24fe7d2ac596"
SDK_URL="https://codeload.github.com/ps2dev/ps2sdk/tar.gz/$SDK_COMMIT"
SDK_SHA="0b6b3b108eb4769022141cf5a4f1b5fd00f5391ebb6272207d4a7c972ba14524"
LWIP_TAG="STABLE-2_2_1_RELEASE"
LWIP_URL="https://codeload.github.com/lwip-tcpip/lwip/tar.gz/refs/tags/$LWIP_TAG"
LWIP_SHA="ce0b7461c0ad9602c376f0bf07c5eb7253b48c7bf66f011c6bf3e2a96731c539"

# o caminho curto do Windows (o make do ps2sdk não aceita espaço no caminho, como no gate)
DEV="$RAIZ/tools/ps2/ps2dev/ps2dev"
if command -v powershell >/dev/null 2>&1; then
    DEV=$(powershell -NoProfile -Command "(New-Object -ComObject Scripting.FileSystemObject).GetFolder('$(cygpath -w "$DEV")').ShortPath" | tr -d '\r')
    DEV=$(cygpath -m "$DEV")
fi
export PS2DEV="$DEV" PS2SDK="$DEV/ps2sdk"
export PATH="$(cygpath -u "$DEV")/bin:$(cygpath -u "$DEV")/ee/bin:/c/w64devkit/bin:$PATH"
LIB="$(cygpath -u "$PS2SDK")/ee/lib"

if [ "${1:-}" = "--voltar" ]; then
    [ -f "$LIB/libps2ip_v2.0.0.a" ] || { echo "Não há a biblioteca antiga guardada ($LIB/libps2ip_v2.0.0.a)"; exit 1; }
    cp -f "$LIB/libps2ip_v2.0.0.a" "$LIB/libps2ip.a"
    cp -f "$LIB/libps2ip_v2.0.0.a" "$LIB/libsocket.a"
    echo "Voltou o libps2ip.a do pacote ps2dev v2.0.0."
    exit 0
fi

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
}
baixar "$SDK_URL" "$DL/ps2sdk-$SDK_COMMIT.tar.gz" "$SDK_SHA"
baixar "$LWIP_URL" "$DL/lwip-$LWIP_TAG.tar.gz" "$LWIP_SHA"

TMP=$(mktemp -d)
trap 'rm -rf "$TMP"' EXIT
tar xzf "$DL/ps2sdk-$SDK_COMMIT.tar.gz" -C "$TMP"
SRC="$TMP/ps2sdk-$SDK_COMMIT"
mkdir -p "$SRC/common/external_deps"
tar xzf "$DL/lwip-$LWIP_TAG.tar.gz" -C "$SRC/common/external_deps"
mv "$SRC/common/external_deps/lwip-$LWIP_TAG" "$SRC/common/external_deps/lwip"

# a correção tem de estar na fonte (se o commit fixado mudar, isto avisa)
grep -q "GetTimerSystemTime" "$SRC/ee/network/tcpip/src/sys_arch.c" || { echo "ERRO: a fonte não tem a correção do sys_now"; exit 1; }
grep -q "(u64)msec \* 1000" "$SRC/ee/network/tcpip/src/sys_arch.c" || { echo "ERRO: a fonte não tem a correção do prazo"; exit 1; }

make -C "$SRC/ee/network/tcpip" PS2SDKSRC="$(cygpath -m "$SRC")" > "$TMP/ps2ip.log" 2>&1 || { tail -30 "$TMP/ps2ip.log"; exit 1; }
NOVA="$SRC/ee/network/tcpip/lib/libps2ip.a"
[ -f "$NOVA" ] || { echo "ERRO: o build não gerou $NOVA"; tail -30 "$TMP/ps2ip.log"; exit 1; }

# a prova: o sys_now da biblioteca nova chama o GetTimerSystemTime, e não o clock
mips64r5900el-ps2-elf-nm "$NOVA" 2>/dev/null | awk '/^sys_arch.o:/{f=1;next} /^[^ ].*\.o:$/{f=0} f' > "$TMP/sys_arch.txt"
grep -q " U GetTimerSystemTime$" "$TMP/sys_arch.txt" || { echo "ERRO: o sys_arch.o novo não usa o GetTimerSystemTime"; exit 1; }

[ -f "$LIB/libps2ip_v2.0.0.a" ] || cp -f "$LIB/libps2ip.a" "$LIB/libps2ip_v2.0.0.a"
cp -f "$NOVA" "$LIB/libps2ip.a"
cp -f "$NOVA" "$LIB/libsocket.a"
echo "libps2ip.a novo instalado em $LIB (ps2sdk $SDK_COMMIT, lwIP $LWIP_TAG); o antigo em libps2ip_v2.0.0.a"
