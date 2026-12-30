#!/usr/bin/env sh
# Compila o ps2link (o "carregador" que roda no PS2 de verdade e recebe o jogo pela rede; licença AFL-2.0,
# https://github.com/ps2dev/ps2link) com o ps2dev da engine e deixa em tools/ps2/ps2link/ (fora do git):
#   PS2LINK.ELF (o carregador), icon.sys e PS2LINK.icn (o ícone do cartão), LICENSE.
# O ps2client, o lado do PC, já vem no ps2dev (tools/ps2/ps2dev/ps2dev/bin).
# Uso (na raiz do repositório):
#   sh tools/ps2_setup/ps2link.sh                 baixa a fonte do GitHub oficial
#   sh tools/ps2_setup/ps2link.sh <pasta-fonte>   usa uma cópia que você já tem (a pasta com o Makefile do ps2link)
# PRDS (18/11/2026): a fonte recebe a tela viva com o menu (engines/ps2/prds/ps2link: prds_tela.c/.h e o
# ps2link_prds.patch). Aberto pela aba Apps do OPL, o ps2link não lê o IPCONFIG.DAT do pendrive (não carrega o USB):
# o IP vai na compilação, pelas variáveis PRDS_IP, PRDS_MASCARA e PRDS_GW (sem elas, o IP de fábrica 192.168.1.10):
#   PRDS_IP=<ip do PS2> PRDS_MASCARA=255.255.255.0 PRDS_GW=<roteador> sh tools/ps2_setup/ps2link.sh
set -eu

RAIZ=$(cd "$(dirname "$0")/../.." && pwd)
DEV="$RAIZ/tools/ps2/ps2dev/ps2dev"
test -x "$DEV/ee/bin/mips64r5900el-ps2-elf-gcc.exe" || test -x "$DEV/ee/bin/mips64r5900el-ps2-elf-gcc" || {
    echo "ERRO: falta o ps2dev; rode antes: sh tools/ps2_setup/instalar.sh" >&2; exit 1; }
FONTE="$RAIZ/tools/ps2/fontes/ps2link"
rm -rf "$FONTE"
mkdir -p "$RAIZ/tools/ps2/fontes"
if [ $# -ge 1 ]; then
    test -f "$1/Makefile" && test -d "$1/ee" && test -d "$1/iop" || { echo "ERRO: $1 não é a fonte do ps2link" >&2; exit 1; }
    cp -r "$1" "$FONTE"
else
    DL="$RAIZ/tools/ps2/dl"
    mkdir -p "$DL"
    curl -fL --retry 3 -o "$DL/ps2link-master.zip.part" https://codeload.github.com/ps2dev/ps2link/zip/refs/heads/master
    mv "$DL/ps2link-master.zip.part" "$DL/ps2link-master.zip"
    echo "SHA-256 do que foi baixado:"
    sha256sum "$DL/ps2link-master.zip"
    (cd "$RAIZ/tools/ps2/fontes" && rm -rf ps2link-master && unzip -q "$DL/ps2link-master.zip" && mv ps2link-master ps2link)
fi
grep -q "Academic Free License" "$FONTE/LICENSE" || { echo "ERRO: o LICENSE do ps2link não é mais a AFL; nada foi usado." >&2; exit 1; }

# PRDS: a tela viva e o IP pela compilação
PRDS="$RAIZ/engines/ps2/prds/ps2link"
cp "$PRDS/prds_tela.c" "$PRDS/prds_tela.h" "$FONTE/ee/"
(cd "$FONTE" && patch -p1 --binary < "$PRDS/ps2link_prds.patch") || { echo "ERRO: o ps2link_prds.patch não entrou (a fonte do ps2link mudou?)" >&2; exit 1; }

# o make não aceita espaços nos caminhos: tudo pelo nome curto do Windows (8.3)
if command -v cygpath >/dev/null 2>&1; then
    D=$(cygpath -m -s "$DEV"); F=$(cygpath -u "$(cygpath -m -s "$FONTE")"); DU=$(cygpath -u "$D")
else
    D="$DEV"; F="$FONTE"; DU="$DEV"
fi
export PS2DEV="$D" PS2SDK="$D/ps2sdk" GSKIT="$D/gsKit"
export PATH="$DU/bin:$DU/ps2sdk/bin:$DU/ee/bin:$DU/iop/bin:$PATH"
(cd "$F" && make clean >/dev/null 2>&1 || true; cd "$F" && make PRDS_IP="${PRDS_IP:-}" PRDS_MASCARA="${PRDS_MASCARA:-255.255.255.0}" PRDS_GW="${PRDS_GW:-}")

# ES1 (19/11/2026): a trava de memória. O ps2link mora entre 0x94000 e 0x100000 e o malloc usa o que sobra entre o fim
# do programa e a pilha (0xF8000); a tela PRDS passou disso e o console caiu (18/11). Não cabe: nada é copiado.
python "$RAIZ/tools/verify/trava_memoria.py" ps2link "$FONTE/ee/ps2link.elf" || {
    echo "ERRO: o ps2link montado não cabe no mapa de memória (acima); o PS2LINK.ELF anterior fica onde está" >&2
    exit 1
}

DEST="$RAIZ/tools/ps2/ps2link"
mkdir -p "$DEST"
cp "$FONTE/bin/PS2LINK.ELF" "$DEST/"
cp "$FONTE/contrib/icon.sys" "$FONTE/contrib/PS2LINK.icn" "$FONTE/LICENSE" "$DEST/"
echo "Pronto: $DEST/PS2LINK.ELF ($(wc -c < "$DEST/PS2LINK.ELF") bytes)"
echo "Próximo passo: ps1cli ps2 console preparar <pasta> --ip <IP do PS2>  (ou: ps1cli ps2 console cartao <imagem.ps2> --ip ...)"
