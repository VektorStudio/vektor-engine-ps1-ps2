#!/usr/bin/env sh
# Compila o ps2gdb (o "stub" do GDB que roda dentro do jogo no PS2 de verdade e conversa com o GDB do PC pela rede,
# porta 12; https://github.com/ps2dev/ps2gdb) com o ps2dev da engine e deixa em tools/ps2/ps2gdb/ (fora do git):
#   lib/libps2gdbStub.a, ps2ips.irx (o TCP/IP do lado do EE, do ps2sdk) e LICENCA.txt (o README com a licença).
#
# ATENÇÃO À LICENÇA: o ps2gdbStub (c) 2003 Ray Donnelly só pode ser usado para fins acadêmicos, de pesquisa e NÃO
# COMERCIAIS; pôr o código dele num produto vendido exige falar com o autor. O código que você desenvolve com ele não
# tem restrição. Por isso a engine só liga o ps2gdb no build de depuração (make DEPURAR=1, ps1cli ps2 console
# depurar): ele nunca vai para o disco (o ps1cli ps2 iso recusa) nem para um jogo distribuído.
# O GDB do lado do PC (mips64r5900el-ps2-elf-gdb) já vem no ps2dev.
# Uso (na raiz do repositório):
#   sh tools/ps2_setup/ps2gdb.sh                 baixa a fonte do GitHub oficial
#   sh tools/ps2_setup/ps2gdb.sh <pasta-fonte>   usa uma cópia que você já tem (a pasta com o README e a pasta ee)
set -eu

RAIZ=$(cd "$(dirname "$0")/../.." && pwd)
DEV="$RAIZ/tools/ps2/ps2dev/ps2dev"
test -x "$DEV/ee/bin/mips64r5900el-ps2-elf-gcc.exe" || test -x "$DEV/ee/bin/mips64r5900el-ps2-elf-gcc" || {
    echo "ERRO: falta o ps2dev; rode antes: sh tools/ps2_setup/instalar.sh" >&2; exit 1; }
FONTE="$RAIZ/tools/ps2/fontes/ps2gdb"
SAIDA="$RAIZ/tools/ps2/ps2gdb"
rm -rf "$FONTE"
mkdir -p "$RAIZ/tools/ps2/fontes"
if [ $# -ge 1 ]; then
    test -f "$1/README" && test -f "$1/ee/ps2gdbStub.c" || { echo "ERRO: $1 não é a fonte do ps2gdb" >&2; exit 1; }
    cp -r "$1" "$FONTE"
else
    DL="$RAIZ/tools/ps2/dl"
    mkdir -p "$DL"
    curl -fL --retry 3 -o "$DL/ps2gdb-master.zip.part" https://codeload.github.com/ps2dev/ps2gdb/zip/refs/heads/master
    mv "$DL/ps2gdb-master.zip.part" "$DL/ps2gdb-master.zip"
    echo "SHA-256 do que foi baixado:"
    sha256sum "$DL/ps2gdb-master.zip"
    (cd "$RAIZ/tools/ps2/fontes" && rm -rf ps2gdb-master && unzip -q "$DL/ps2gdb-master.zip" && mv ps2gdb-master ps2gdb)
fi
# a licença tem de ser a conhecida (só não comercial): se mudou, nada é usado até alguém ler de novo
grep -q "non-commercial purposes only" "$FONTE/README" || { echo "ERRO: a licença do ps2gdb mudou; leia o README antes de usar." >&2; exit 1; }

if command -v cygpath >/dev/null 2>&1; then
    D=$(cygpath -m -s "$DEV"); F=$(cygpath -u "$(cygpath -m -s "$FONTE")"); DU=$(cygpath -u "$D")
else
    D="$DEV"; F="$FONTE"; DU="$DEV"
fi
export PS2DEV="$D" PS2SDK="$D/ps2sdk" GSKIT="$D/gsKit"
export PATH="$DU/bin:$DU/ps2sdk/bin:$DU/ee/bin:$DU/iop/bin:$PATH"
(cd "$F/ee" && make clean >/dev/null 2>&1 || true; cd "$F/ee" && make)
rm -rf "$SAIDA"
mkdir -p "$SAIDA/lib"
cp "$FONTE/lib/libps2gdbStub.a" "$SAIDA/lib/"
cp "$DEV/ps2sdk/iop/irx/ps2ips.irx" "$SAIDA/"
cp "$FONTE/README" "$SAIDA/LICENCA.txt"
echo "ps2gdb pronto em tools/ps2/ps2gdb (só para depurar: licença não comercial, ver LICENCA.txt)"
