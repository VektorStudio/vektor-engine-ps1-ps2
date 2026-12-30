"""Baixa o SoundFont livre FluidR3_GM (Frank Wen, licença MIT) para tools/soundfonts/, pela fonte oficial do Debian.

O pacote fluid-soundfont-gm 3.1-6 (deb.debian.org) é conferido pelo SHA-256 publicado no índice do Debian (Packages,
"sid", binary-all); dele saem só o FluidR3_GM.sf2 e o arquivo de licença (COPYRIGHT_FluidR3.txt). Nada do pacote é
executado. O .deb fica em tools/soundfonts/dl/ (pode ser apagado depois).

A música do PS2 (Ps2Musica) usa este SoundFont quando o projeto tem um MIDI em assets/musica e nenhum .sf2.
Uso: python tools/ps2_setup/soundfont.py
"""
import hashlib
import io
import sys
import tarfile
import urllib.request
from pathlib import Path

URL = "https://deb.debian.org/debian/pool/main/f/fluid-soundfont/fluid-soundfont-gm_3.1-6_all.deb"
SHA256 = "9965fbcc6acee17d6f72b685d28c7f968ec64eba14645445b476d5c6cc2eee4c"
TAMANHO = 119613032

raiz = Path(__file__).resolve().parents[2]
destino = raiz / "tools" / "soundfonts"
deb = destino / "dl" / Path(URL).name


def baixar() -> None:
    deb.parent.mkdir(parents=True, exist_ok=True)
    if deb.exists() and deb.stat().st_size == TAMANHO:
        return
    print(f"baixando {URL} ({TAMANHO // 1024 // 1024} MB)...")
    with urllib.request.urlopen(URL) as r, open(deb, "wb") as f:
        while bloco := r.read(1 << 20):
            f.write(bloco)


def conferir() -> None:
    h = hashlib.sha256(deb.read_bytes()).hexdigest()
    if h != SHA256:
        deb.unlink()
        sys.exit(f"SHA-256 errado ({h}); o arquivo foi apagado. Esperado {SHA256}.")


def extrair() -> None:
    d = deb.read_bytes()
    assert d[:8] == b"!<arch>\n", "não é um pacote .deb"
    o, data = 8, None
    while o + 60 <= len(d):
        nome = d[o:o + 16].decode().strip().rstrip("/")
        tam = int(d[o + 48:o + 58].decode().strip())
        if nome.startswith("data.tar"):
            data = (nome, d[o + 60:o + 60 + tam])
        o += 60 + tam + (tam & 1)
    assert data, "o .deb não tem data.tar"
    modo = "r:xz" if data[0].endswith(".xz") else "r:*"
    with tarfile.open(fileobj=io.BytesIO(data[1]), mode=modo) as tar:
        for m in tar.getmembers():
            if not m.isfile():
                continue
            base = Path(m.name).name
            if base == "FluidR3_GM.sf2" or m.name.endswith("/copyright"):
                alvo = destino / ("COPYRIGHT_FluidR3.txt" if base == "copyright" else base)
                alvo.write_bytes(tar.extractfile(m).read())
                print(f"{alvo.relative_to(raiz)}: {m.size} bytes")


if __name__ == "__main__":
    sf2 = destino / "FluidR3_GM.sf2"
    if sf2.exists() and sf2.stat().st_size > 100_000_000:
        print(f"{sf2.relative_to(raiz)} já existe")
        sys.exit(0)
    baixar()
    conferir()
    extrair()
