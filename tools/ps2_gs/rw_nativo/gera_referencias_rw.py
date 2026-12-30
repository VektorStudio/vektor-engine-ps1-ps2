"""Gera os arquivos de referência do RenderWare de PS2 para os testes do gate ps2 (DT-106 e DT-109).

1. compila o librw (MIT, Documents/RW-OpenSpec-ref/librw) na plataforma NULL (só a parte portátil, sem nada da Sony);
2. gera_txd_ps2.cpp grava .txd nativos de PS2 (4, 8, 16 e 32 bits, com e sem mipmaps, as duas versões dos 4 bits e o
   arranjo antigo) e relê cada um pelo librw: os texels de cada nível viram RGBA;
3. gera_personagem_rw.cpp monta o personagem de teste (engines/ps2/modelo3d/teste/personagem_teste.glb, lido aqui em
   Python) num .dff com skin e hierarquia (HAnim) e um .anm por clipe, e grava os vértices animados que o próprio librw
   calcula (a hierarquia, a interpolação das chaves e as matrizes de ligação dele);
4. tudo vai para tests/Ps2Engine.Tests/dados/rw_ps2/: os .txd (o grande em .gz), o .dff, os .anm e o esperado.txt com o
   SHA-256 do RGBA de cada nível e os vértices animados.

Precisa do gcc/g++ do PC (w64devkit). Uso: python tools/ps2_gs/rw_nativo/gera_referencias_rw.py [librw.a já compilado]
"""
from __future__ import annotations

import gzip
import hashlib
import json
import struct
import subprocess
import sys
import tempfile
from pathlib import Path

AQUI = Path(__file__).resolve().parent
RAIZ = AQUI.parents[2]
DOCS = RAIZ.parent
if not (DOCS / "RW-OpenSpec-ref").exists():
    DOCS = Path.home() / "Documents"
LIBRW = DOCS / "RW-OpenSpec-ref" / "librw"
SAIDA = RAIZ / "tests" / "Ps2Engine.Tests" / "dados" / "rw_ps2"
GLB = RAIZ / "engines" / "ps2" / "modelo3d" / "teste" / "personagem_teste.glb"
TESTE_C = RAIZ / "engines" / "ps2" / "modelo3d" / "src" / "rw_txdps2_teste.c"
# os .txd pequenos que vão para o autoteste RWTXDPS2 da engine (um de cada arranjo)
TXD_NA_ENGINE = ["pal4_32x32", "pal4_64x64_mip_v31", "pal8_16x16", "pal8_64x64", "c16_32x32", "c32_64x32_mip"]


def rodar(cmd: list[str], cwd: Path | None = None) -> str:
    r = subprocess.run(cmd, cwd=cwd, capture_output=True, text=True)
    if r.returncode != 0:
        sys.exit(f"falhou: {' '.join(cmd)}\n{r.stdout}\n{r.stderr}")
    return r.stdout


def compilar_librw(tmp: Path) -> Path:
    """O librw na plataforma NULL, arquivo por arquivo (a lista do CMakeLists.txt dele, sem o OpenGL)."""
    src = LIBRW / "src"
    cm = (src / "CMakeLists.txt").read_text(encoding="utf-8")
    bloco = cm[cm.index("add_library(librw"):]
    bloco = bloco[: bloco.index("\n)")]
    fontes = [l.strip() for l in bloco.splitlines() if l.strip().endswith((".cpp", ".c")) and "glad" not in l]
    obj = tmp / "obj"
    obj.mkdir()
    procs = []
    for f in fontes:
        o = obj / (f.replace("/", "_") + ".o")
        procs.append(subprocess.Popen(["g++", "-std=c++11", "-O1", "-DRW_NULL", "-DLODEPNG_NO_COMPILE_CPP", "-w", "-c", str(src / f), "-o", str(o)]))
    if any(p.wait() != 0 for p in procs):
        sys.exit("o librw não compilou")
    lib = tmp / "librw.a"
    rodar(["ar", "rcs", str(lib), *map(str, sorted(obj.glob("*.o")))])
    return lib


def ler_glb(caminho: Path) -> dict:
    """O personagem de teste: os nós, o skin, a malha (posições, juntas, pesos) e as animações, como texto simples."""
    d = caminho.read_bytes()
    n = struct.unpack_from("<I", d, 12)[0]
    j = json.loads(d[20:20 + n])
    o = 20 + n
    binario = d[o + 8:o + 8 + struct.unpack_from("<I", d, o)[0]]

    def acessor(i: int) -> list[list[float]]:
        a = j["accessors"][i]
        bv = j["bufferViews"][a["bufferView"]]
        comp = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}[a["type"]]
        fmt, tam = {5126: ("f", 4), 5121: ("B", 1), 5123: ("H", 2)}[a["componentType"]]
        base = bv.get("byteOffset", 0) + a.get("byteOffset", 0)
        passo = bv.get("byteStride", comp * tam)
        return [list(struct.unpack_from("<" + fmt * comp, binario, base + k * passo)) for k in range(a["count"])]

    return {"j": j, "acessor": acessor}


def escrever_entrada(glb: dict, arq: Path) -> None:
    """A entrada do gera_personagem_rw: o texto com os ossos, os vértices e as chaves (uma linha por item)."""
    j, ac = glb["j"], glb["acessor"]
    skin = j["skins"][0]
    juntas = skin["joints"]
    inv = ac(skin["inverseBindMatrices"])
    nos = j["nodes"]
    pai = {c: i for i, n in enumerate(nos) for c in n.get("children", [])}
    prim = next(n for n in nos if "mesh" in n)
    p = j["meshes"][prim["mesh"]]["primitives"][0]["attributes"]
    pos, jt, ws = ac(p["POSITION"]), ac(p["JOINTS_0"]), ac(p["WEIGHTS_0"])
    linhas = [f"ossos {len(juntas)}"]
    for k, no in enumerate(juntas):
        n = nos[no]
        t = n.get("translation", [0, 0, 0])
        r = n.get("rotation", [0, 0, 0, 1])
        pk = juntas.index(pai[no]) if no in pai and pai[no] in juntas else -1
        linhas.append(f"osso {k} {pk} {n.get('name', '')} " + " ".join(map(repr, t + r + inv[k])))
    linhas.append(f"vertices {len(pos)}")
    for v in range(len(pos)):
        linhas.append("v " + " ".join(map(repr, pos[v] + [int(x) for x in jt[v]] + ws[v])))
    for a in j.get("animations", []):
        linhas.append(f"clipe {a['name']} {len(a['channels'])}")
        for ch in a["channels"]:
            s = a["samplers"][ch["sampler"]]
            tempos = [x[0] for x in ac(s["input"])]
            valores = ac(s["output"])
            osso = juntas.index(ch["target"]["node"])
            linhas.append(f"trilha {osso} {ch['target']['path']} {len(tempos)}")
            for t, v in zip(tempos, valores):
                linhas.append("k " + " ".join(map(repr, [t] + v)))
    arq.write_text("\n".join(linhas) + "\n", encoding="utf-8")


def fnv(d: bytes) -> int:
    h = 2166136261
    for c in d:
        h = ((h ^ c) * 16777619) & 0xFFFFFFFF
    return h


def escrever_teste_c(pasta_txd: Path) -> None:
    """O rw_txdps2_teste.c da engine: os .txd do librw e a soma (FNV-1a) do RGBA do nível 0 que o librw leu."""
    linhas = ["/* GERADO por tools/ps2_gs/rw_nativo/gera_referencias_rw.py: os .txd nativos de PS2 do autoteste RWTXDPS2 (DT-106),",
              " * gravados pelo librw (MIT), e a soma FNV-1a do RGBA do nível 0 que o próprio librw leu de volta. Não edite à mão. */",
              "#include <stddef.h>", "#include <stdint.h>", ""]
    nomes = []
    for nome in TXD_NA_ENGINE:
        dados = (pasta_txd / f"{nome}.txd").read_bytes()
        e = (pasta_txd / f"{nome}.esperado").read_bytes()
        w, h = struct.unpack_from("<ii", e, 4)
        var = "g_RwTxdPs2_" + nome
        linhas.append(f"static const unsigned char {var}[{len(dados)}] __attribute__((aligned(16))) = {{")
        for i in range(0, len(dados), 24):
            linhas.append("    " + ", ".join(f"0x{x:02X}" for x in dados[i:i + 24]) + ",")
        linhas.append("};")
        nomes.append((nome, var, len(dados), w, h, fnv(e[12:12 + w * h * 4])))
    linhas.append("")
    linhas.append("typedef struct { const char *nome; const unsigned char *dados; size_t tam; int largura, altura; uint32_t soma; } RwTxdPs2Teste;")
    linhas.append(f"const int g_RwTxdPs2TestesN = {len(nomes)};")
    linhas.append("const RwTxdPs2Teste g_RwTxdPs2Testes[] = {")
    for nome, var, tam, w, h, soma in nomes:
        linhas.append(f'    {{ "{nome}", {var}, {tam}, {w}, {h}, 0x{soma:08X}u }},')
    linhas.append("};")
    TESTE_C.write_text("\n".join(linhas) + "\n", encoding="utf-8")


def main() -> int:
    tmp = Path(tempfile.mkdtemp(prefix="rwref_"))
    exe = ".exe" if sys.platform == "win32" else ""
    lib = Path(sys.argv[1]) if len(sys.argv) > 1 else compilar_librw(tmp)
    inc = [f"-I{LIBRW}", f"-I{LIBRW / 'src'}"]
    for prog in ("gera_txd_ps2", "gera_personagem_rw"):
        rodar(["g++", "-std=c++11", "-O1", "-DRW_NULL", *inc, str(AQUI / f"{prog}.cpp"), str(lib), "-o", str(tmp / f"{prog}{exe}")])
    SAIDA.mkdir(parents=True, exist_ok=True)
    for velho in SAIDA.iterdir():
        velho.unlink()
    saida_txd = tmp / "txd"
    saida_txd.mkdir()
    print(rodar([str(tmp / f"gera_txd_ps2{exe}"), str(saida_txd)]), end="")
    esperado = ["# GERADO por tools/ps2_gs/rw_nativo/gera_referencias_rw.py com o librw (MIT). Não edite à mão.",
                "# txd <arquivo> <nível> <largura> <altura> <sha256 do RGBA lido pelo librw>"]
    for txd in sorted(saida_txd.glob("*.txd")):
        dados = txd.read_bytes()
        nome = txd.name
        if len(dados) > 200_000:
            nome += ".gz"
            (SAIDA / nome).write_bytes(gzip.compress(dados, 9, mtime=0))
        else:
            (SAIDA / nome).write_bytes(dados)
        e = txd.with_suffix(".esperado").read_bytes()
        n = struct.unpack_from("<i", e, 0)[0]
        o = 4
        for nivel in range(n):
            w, h = struct.unpack_from("<ii", e, o)
            o += 8
            esperado.append(f"txd {nome} {nivel} {w} {h} {hashlib.sha256(e[o:o + w * h * 4]).hexdigest()}")
            o += w * h * 4
    escrever_teste_c(saida_txd)
    # o personagem
    entrada = tmp / "personagem.txt"
    escrever_entrada(ler_glb(GLB), entrada)
    print(rodar([str(tmp / f"gera_personagem_rw{exe}"), str(entrada), str(SAIDA)]), end="")
    vert = SAIDA / "personagem_vertices.txt"
    esperado += vert.read_text(encoding="utf-8").splitlines()
    vert.unlink()
    (SAIDA / "esperado.txt").write_text("\n".join(esperado) + "\n", encoding="utf-8")
    print(f"{SAIDA}: {len(list(SAIDA.iterdir()))} arquivos")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
