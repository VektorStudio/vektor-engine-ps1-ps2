"""P06 (13/11/2026): o tamanho das structs do PS1 em múltiplos de 4 (a diretiva: alinhamento de 4).

Para cada header de runtime/include, engines/ps1/include (a engine única, P07) e projects/MeuJogoPS1/include, acha as structs com nome (typedef struct ... } Nome;
e struct Nome { ... };), monta um .c que inclui só aquele header e põe um _Static_assert(sizeof(Nome) % 4 == 0) para
cada uma, e compila com o gcc do PS1 (-fsyntax-only). A struct cujo assert falha entra na lista; o header que nem
compila sozinho também (com o primeiro erro).

As structs já conhecidas que não são múltiplas de 4 ficam em CONHECIDAS (com o porquê): o gate reprova só a struct
nova fora da regra, e informa as conhecidas. Uso: python tools/verify/alinhamento.py [raiz]
"""
from __future__ import annotations

import re
import subprocess
import sys
import tempfile
from pathlib import Path

PASTAS = ("runtime/include", "engines/ps1/include", "projects/MeuJogoPS1/include")
# P07: os headers da engine incluem os do jogo (world_rooms.h, game_flow.h) e vice-versa: os dois entram no -I
INCLUDES_PS1 = ("engines/ps1/include", "projects/MeuJogoPS1/include")
FLAGS = ["-march=r3000", "-mabi=32", "-EL", "-msoft-float", "-std=c99", "-ffreestanding", "-D__NO_FLOAT__", "-fsyntax-only"]

# (pasta, struct) -> por que fica assim (não se mexe sem perguntar: dados gerados ou formato de arquivo)
CONHECIDAS: dict[tuple[str, str], str] = {
    # dados gerados pelo Studio (mudar o tamanho é mudar o gerador em C# junto; o P06 pede para não mexer sem perguntar)
    ("projects/MeuJogoPS1/include", "FontGlyph"): "font_data.h, gerado pelo FontBuilder",
    ("projects/MeuJogoPS1/include", "RoomMusic"): "music_data.h, gerado pelo MusicCodegen",
    ("projects/MeuJogoPS1/include", "RoomTexMean"): "world_rooms.h, gerado pelo Room Graph Compiler",
    ("projects/MeuJogoPS1/include", "RoomCollider"): "world_rooms.h, gerado pelo Room Graph Compiler",
    ("engines/ps1/include", "CharLegSet"): "characters.h, a tabela vem do CharacterBuilder (characters_data.c)",
    ("engines/ps1/include", "InputTestCase"): "input_map.h, a tabela vem do Studio (controls_data.c)",
    # do jogo, a decidir (DT-462)
    ("engines/ps1/include", "RenderTri"): "18 bytes por triângulo da sala: o pad custa 2 bytes de RAM por triângulo",
    ("engines/ps1/include", "CdAudioFade"): "só campos de 8 e 16 bits, uma variável só (nenhum array)",
}

_TYPEDEF = re.compile(r"\btypedef\s+struct\b")
_STRUCT_NOME = re.compile(r"\bstruct\s+([A-Za-z_]\w*)\s*\{")


def _sem_comentarios(t: str) -> str:
    t = re.sub(r"/\*.*?\*/", lambda m: "\n" * m.group(0).count("\n"), t, flags=re.S)
    t = re.sub(r"//[^\n]*", "", t)
    # as linhas do pré-processador (com as continuações): uma struct dentro de um #define não é uma definição
    return re.sub(r"^[ \t]*#(?:[^\n]*\\\n)*[^\n]*", "", t, flags=re.M)


def _nome_depois(t: str) -> str | None:
    """O nome do typedef depois do '}': o último identificador antes da ',' ou do ';' (pula __attribute__ e macros de
    atributo como o PS1_ALIGNED4)."""
    fim = re.search(r"[;,]", t)
    trecho = re.sub(r"__attribute__\s*\(\(.*?\)\)", " ", t[:fim.start()] if fim else t, flags=re.S)
    ids = re.findall(r"[A-Za-z_]\w*", trecho)
    return ids[-1] if ids else None


def structs(texto: str) -> list[str]:
    """Os nomes das structs definidas no header (o nome do typedef, ou o da tag quando não há typedef)."""
    t = _sem_comentarios(texto)
    nomes: list[str] = []
    i = 0
    while True:
        m_td = _TYPEDEF.search(t, i)
        m_st = _STRUCT_NOME.search(t, i)
        if not m_td and not m_st:
            break
        if m_td and (not m_st or m_td.start() <= m_st.start()):
            ab = t.find("{", m_td.end())
            semi = t.find(";", m_td.end())
            if ab < 0 or (0 <= semi < ab):  # typedef struct X Y; (sem corpo)
                i = m_td.end()
                continue
            fim = _fecha(t, ab)
            nome = _nome_depois(t[fim + 1:])
            if nome and nome not in nomes:
                nomes.append(nome)
            i = fim + 1
        else:
            ab = t.find("{", m_st.start())
            fim = _fecha(t, ab)
            depois = t[fim + 1:fim + 40].lstrip()
            if depois.startswith(";") or depois.startswith("__attribute__"):
                nomes.append("struct " + m_st.group(1))
            i = fim + 1
    return nomes


def _fecha(t: str, ab: int) -> int:
    n = 0
    for k in range(ab, len(t)):
        if t[k] == "{":
            n += 1
        elif t[k] == "}":
            n -= 1
            if n == 0:
                return k
    return len(t) - 1


def gcc(raiz: Path) -> Path:
    return raiz / "tools" / "toolchains" / "ps1" / "bin" / "mipsel-none-elf-gcc.exe"


def conferir(raiz: Path) -> tuple[list[str], list[str], list[str]]:
    """(fora da regra novas, fora da regra conhecidas, headers que não compilam sozinhos)."""
    novas: list[str] = []
    conhecidas: list[str] = []
    sozinhos: list[str] = []
    cc = gcc(raiz)
    with tempfile.TemporaryDirectory() as tmp:
        for pasta in PASTAS:
            inc = raiz / pasta
            for h in sorted(inc.glob("*.h")):
                nomes = structs(h.read_text(encoding="utf-8", errors="replace"))
                if not nomes:
                    continue
                c = Path(tmp) / "alin.c"
                linhas = [f'#include "{h.name}"']
                for n in nomes:
                    linhas.append(f'_Static_assert(sizeof({n}) % 4 == 0, "ALINHAMENTO {n}");')
                c.write_text("\n".join(linhas) + "\n", encoding="utf-8")
                r = subprocess.run([str(cc), *FLAGS, "-I", str(inc), *(a for d in INCLUDES_PS1 if pasta != "runtime/include" for a in ("-I", str(raiz / d))),
                                    "-I", str(raiz / "sdk" / "include"), str(c)],
                                   capture_output=True, text=True, errors="replace")
                saida = r.stdout + r.stderr
                falhas = list(dict.fromkeys(re.findall(r'"ALINHAMENTO ([^"]+)"', saida)))  # o gcc repete a mensagem
                for n in falhas:
                    item = f"{pasta}/{h.name}: {n}"
                    (conhecidas if (pasta, n) in CONHECIDAS else novas).append(item)
                if r.returncode and not falhas:
                    erro = next((l for l in saida.splitlines() if "error" in l), saida.strip()[:200])
                    sozinhos.append(f"{pasta}/{h.name}: {erro.strip()[:200]}")
    return novas, conhecidas, sozinhos


HEADERS_DEFINIDOS = ("runtime/include/math_fix.h", "engines/ps1/include/math_fix.h")
_PROTO = re.compile(r"^[ \t]*(?:extern[ \t]+)?(?!static\b|typedef\b|return\b)[A-Za-z_][\w \t\*]*?\b([A-Za-z_]\w*)[ \t]*\(([^;{}()]*)\)[ \t]*;", re.M)
_EXTERN_VAR = re.compile(r"^[ \t]*extern[ \t]+[^;(\n{\"]*?\b([A-Za-z_]\w*)[ \t]*(?:\[[^\]\n]*\])?[ \t]*;", re.M)


def declarados(texto: str) -> list[str]:
    """As funções e variáveis que o header só declara (sem o corpo): o que precisa de definição em algum .c ou .s."""
    t = _sem_comentarios(texto)
    nomes = [m.group(1) for m in _PROTO.finditer(t)] + [m.group(1) for m in _EXTERN_VAR.finditer(t)]
    return list(dict.fromkeys(n for n in nomes if n not in ("if", "while", "for", "switch", "sizeof")))


def sem_definicao(raiz: Path) -> list[str]:
    """P27 (13/11/2026): o que os headers de HEADERS_DEFINIDOS declaram e nenhum .c/.s do runtime, da engine única, do MeuJogoPS1 ou do SDK
    define (a tabela do seno e 16 funções eram assim: a 1ª chamada dava erro de link)."""
    fontes: list[str] = []
    for pasta in ("runtime/src", "engines/ps1/src", "projects/MeuJogoPS1/src", "sdk/src"):
        for f in sorted((raiz / pasta).glob("*")):
            if f.suffix in (".c", ".s", ".S"):
                fontes.append(f.read_text(encoding="utf-8", errors="replace"))
    tudo = "\n".join(fontes)
    faltam: list[str] = []
    for h in HEADERS_DEFINIDOS:
        caminho = raiz / h
        if not caminho.exists():
            continue
        for nome in declarados(caminho.read_text(encoding="utf-8", errors="replace")):
            definida = (re.search(rf"\b{nome}\s*\([^;{{}}]*\)\s*\{{", tudo) or re.search(rf"^\s*{nome}\s*:", tudo, re.M)
                        or re.search(rf"\b{nome}\s*(?:\[[^\]]*\])?\s*=", tudo))
            if not definida:
                faltam.append(f"{h}: {nome}")
    return faltam


def main() -> int:
    raiz = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).resolve().parents[2]
    novas, conhecidas, sozinhos = conferir(raiz)
    for n in novas:
        print("FORA DA REGRA:", n)
    for n in conhecidas:
        print("conhecida:", n)
    for s in sozinhos:
        print("não compila sozinho:", s)
    print(f"{len(novas)} struct(s) fora da regra, {len(conhecidas)} conhecida(s), {len(sozinhos)} header(s) que não compilam sozinhos")
    return 1 if novas else 0


if __name__ == "__main__":
    sys.exit(main())
