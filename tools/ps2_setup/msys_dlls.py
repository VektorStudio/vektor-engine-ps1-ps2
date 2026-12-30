"""
Baixa do repositório oficial do MSYS2 (mingw32) as bibliotecas de 32 bits que o compilador pronto do ps2dev para
Windows precisa (ele é um programa MSYS2/MinGW de 32 bits) e põe as DLLs ao lado dos executáveis. Confere o SHA-256 de
cada pacote pelo índice do repositório (mingw32.db). Licenças: libiconv (LGPL), libwinpthread (MIT/BSD), gmp/mpfr/mpc
(LGPL), isl (MIT), zstd (BSD), libgcc e libstdc++ (GPL com a exceção de runtime do GCC: libgcc_s_dw2-1 e libstdc++-6);
para o GDB do EE (o ps2gdb): expat (MIT), xz/liblzma (domínio público e 0BSD) e termcap (GPL; como o próprio GDB, só
ferramenta: nada disso vai para o jogo).

Uso: python tools/ps2_setup/msys_dlls.py <pasta do ps2dev>   (precisa do Python 3.14+, que lê .zst)
"""
import hashlib
import io
import os
import re
import sys
import tarfile
import urllib.request
from compression import zstd

REPO = "https://repo.msys2.org/mingw/mingw32/"
PACOTES = ["libiconv", "libwinpthread", "gmp", "isl", "mpc", "mpfr", "zstd", "libgcc", "libstdc++", "expat", "xz", "termcap"]


def baixar(url: str) -> bytes:
    with urllib.request.urlopen(url, timeout=120) as r:
        return r.read()


def main() -> int:
    alvo = sys.argv[1]
    db = tarfile.open(fileobj=io.BytesIO(zstd.decompress(baixar(REPO + "mingw32.db"))))
    info = {}
    for m in db.getmembers():
        if not m.name.endswith("/desc"):
            continue
        t = db.extractfile(m).read().decode()
        name = re.search(r"%NAME%\n(.+)\n", t).group(1)
        info[name] = (re.search(r"%FILENAME%\n(.+)\n", t).group(1), re.search(r"%SHA256SUM%\n(.+)\n", t).group(1))
    destinos = [os.path.join(alvo, d) for d in ("bin", os.path.join("ee", "bin"), os.path.join("iop", "bin"),
                                                 os.path.join("ee", "libexec", "gcc", "mips64r5900el-ps2-elf", "15.2.0"),
                                                 os.path.join("iop", "libexec", "gcc", "mipsel-none-elf", "15.2.0"),
                                                 # o gcc chama o "as" e o "ld" daqui, fora do PATH: precisam das DLLs ao lado
                                                 os.path.join("ee", "mips64r5900el-ps2-elf", "bin"),
                                                 os.path.join("iop", "mipsel-none-elf", "bin"),
                                                 os.path.join("dvp", "dvp", "bin"), os.path.join("dvp", "bin"))]
    total = 0
    for p in PACOTES:
        fn, sha = info["mingw-w64-i686-" + p]
        dados = baixar(REPO + fn)
        got = hashlib.sha256(dados).hexdigest()
        if got != sha:
            print(f"SHA-256 DIFERENTE: {fn} ({got})")
            return 1
        pkg = tarfile.open(fileobj=io.BytesIO(zstd.decompress(dados)))
        for m in pkg.getmembers():
            if m.isfile() and m.name.startswith("mingw32/bin/") and m.name.endswith(".dll"):
                b = pkg.extractfile(m).read()
                for d in destinos:
                    if os.path.isdir(d):
                        with open(os.path.join(d, os.path.basename(m.name)), "wb") as fh:
                            fh.write(b)
                total += 1
                print(f"ok: {os.path.basename(m.name)} ({fn})")
    print(f"FIM: {total} DLLs")
    return 0


if __name__ == "__main__":
    sys.exit(main())
