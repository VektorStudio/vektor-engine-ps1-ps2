"""AE8 (28/11/2026): a consistência entre o C da engine do PS2 e o C# do Studio/Core, e entre os .h e os .c.

C x C#:
- as constantes: o C# que cita um arquivo da engine (rede_pacote.c, savever.h...) é comparado com os #define e os enum
  dele, pelo nome sem o prefixo do módulo (REDE_CONFIAVEIS = Confiaveis, RE_SEM_SALA = SemSala): o mesmo nome com valor
  diferente é achado alto;
- as marcas dos formatos ("PS2P"u8, GetBytes("CEU1")): a que o C# grava e o C nunca lê é achado médio.
.h x .c:
- o .c que não inclui o próprio .h (o compilador não confere a assinatura): alto;
- a função declarada num .h que nenhum .c do projeto define (nem uma macro com o nome): médio.

Uso pela auditoria (auditoria_ps2.py) ou sozinho: python tools/verify/auditoria_ps2_consistencia.py
"""
import re
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import auditoria_ps2 as au  # noqa: E402

CS = [au.ROOT / "src"]
DEFINE = re.compile(r"^\s*#define\s+([A-Z][A-Z0-9_]+)\s+\(?\s*(-?(?:0x[0-9A-Fa-f]+|\d+(?:\.\d+)?))[uUlLfF]*\s*\)?\s*(?:/\*.*)?$", re.M)
ENUM = re.compile(r"\benum\b[^{;]*\{([^}]*)\}", re.S)
CONST = re.compile(r"\bconst\s+(?:int|uint|byte|ushort|short|long|float|double)\s+([^;]+);")
CS_ENUM = re.compile(r"\benum\s+(\w+)(?:\s*:\s*\w+)?\s*\{([^}]*)\}", re.S)
MARCA_CS = re.compile(r'"([A-Z][A-Z0-9]{3})"u8|GetBytes\("([A-Z][A-Z0-9]{3})"\)')
# as marcas que o C# grava e só o PC lê (alarmes falsos conferidos em 28/11/2026): as tomadas do app de captura
DO_PC = {"PM3D": "a tomada .PSMOV3D do app (Psmov3d.cs)", "SK32": "o .SKEL32 do app (Recebimento.cs)"}
PROTO = re.compile(r"^[ \t]*(?:extern\s+)?(?:const\s+)?(?:unsigned\s+|signed\s+|struct\s+|enum\s+)?\w+[\s\*]+(\w+)\s*\([^;{)]*\)\s*;", re.M)


def _num(s: str) -> float:
    return float(int(s, 0)) if re.fullmatch(r"-?0x[0-9A-Fa-f]+|-?\d+", s) else float(s)


def _norm(s: str) -> str:
    return s.replace("_", "").lower()


def _nomes_c(nome: str) -> list[str]:
    """REDE_PEND_SEQS: pendseqs, seqs (sem o prefixo do módulo; o nome inteiro também)."""
    p = nome.split("_")
    return [_norm("".join(p[i:])) for i in range(len(p)) if p[i:]]


def constantes_c(t: str) -> dict[str, tuple[float, str]]:
    """{nome: (valor, 'k' do #define ou 'e' do enum)}"""
    t = au._sem_comentarios(t)
    out = {m.group(1): (_num(m.group(2)), "k") for m in DEFINE.finditer(t)}
    for m in ENUM.finditer(t):
        v = -1.0
        for item in m.group(1).split(","):
            item = item.strip()
            if not item:
                continue
            mm = re.fullmatch(r"(\w+)\s*(?:=\s*(-?(?:0x[0-9A-Fa-f]+|\d+)))?", item)
            if not mm:
                v = float("nan")
                continue
            v = _num(mm.group(2)) if mm.group(2) else v + 1
            out[mm.group(1)] = (v, "e")
    return out


def constantes_cs(t: str) -> dict[str, tuple[float, str]]:
    t = au._sem_comentarios(t)
    out: dict[str, tuple[float, str]] = {}
    for m in CONST.finditer(t):
        for parte in m.group(1).split(","):
            mm = re.fullmatch(r"\s*(\w+)\s*=\s*(-?(?:0x[0-9A-Fa-f]+|\d+(?:\.\d+)?))[uUlLfFmMdD]*\s*", parte)
            if mm:
                out[mm.group(1)] = (_num(mm.group(2)), "k")
    for m in CS_ENUM.finditer(t):
        v = -1.0
        for item in m.group(2).split(","):
            item = re.sub(r"\[[^\]]*\]", "", item).strip()
            mm = re.fullmatch(r"(\w+)\s*(?:=\s*(-?(?:0x[0-9A-Fa-f]+|\d+)))?", item)
            if not mm:
                continue
            v = _num(mm.group(2)) if mm.group(2) else v + 1
            out[mm.group(1)] = (v, "e")
    return out


def _fontes_cs(raizes: list[Path]) -> list[Path]:
    return sorted(f for r in raizes for f in r.rglob("*.cs") if not {"bin", "obj"} & set(f.parts))


def etapa_consistencia(ps: list[au.Projeto], cs_raizes: list[Path] | None = None) -> tuple[list[au.Achado], list[str]]:
    achados: list[au.Achado] = []
    arquivos = {f.name: f for p in ps for d in p.fontes for f in d.glob("*.[ch]") if not au.de_fora(f) and not au.gerado(f)}
    # -------- C x C#: as constantes pelo arquivo citado
    conferidas = diferentes = pares = 0
    cache: dict[str, dict[str, float]] = {}
    marcas_cs: dict[str, str] = {}
    for f in _fontes_cs(cs_raizes or CS):
        t = f.read_text(encoding="utf-8", errors="replace")
        if "Ps2" in f.parts or f.name.startswith("Ps2"):  # as marcas: só o C# do PS2 (o do PS1 tem a engine dele)
            for m in MARCA_CS.finditer(t):
                marcas_cs.setdefault(m.group(1) or m.group(2), au.rel(f))
        citados = {n for n in re.findall(r"\b([a-z][a-z0-9_]*\.[ch])\b", t) if n in arquivos}
        if not citados:
            continue
        ccs = constantes_cs(t)
        if not ccs:
            continue
        # cada constante do C# contra as dos arquivos citados: o mesmo tipo (#define x const, enum x enum) e os dois inteiros
        # ou os dois com fração; se alguma bate no valor, está certa (o mesmo nome em outro módulo não é erro)
        cand: dict[str, list[tuple[str, float, str]]] = {}
        for n in sorted(citados):
            for alvo in (n[:-2] + ".h", n[:-2] + ".c"):
                if alvo not in arquivos:
                    continue
                if alvo not in cache:
                    cache[alvo] = constantes_c(arquivos[alvo].read_text(encoding="utf-8", errors="replace"))
                pares += 1
                for k, (v, tipo) in cache[alvo].items():
                    for nn in set(_nomes_c(k)):
                        cand.setdefault(nn, []).append((k, v, tipo, alvo))
        for k, (v, tipo) in ccs.items():
            if len(_norm(k)) < 4:
                continue
            casam = [c for c in cand.get(_norm(k), []) if c[2] == tipo and c[1] == c[1]
                     and (float(c[1]).is_integer() == float(v).is_integer())]
            if len({(c[0], c[1]) for c in casam}) == 0:
                continue
            if any(abs(c[1] - v) < 1e-6 for c in casam):
                conferidas += 1
            elif len({c[0] for c in casam}) == 1:
                diferentes += 1
                nome_c, vc, _, alvo = casam[0]
                achados.append(au.Achado("AE8", "alto", au.rel(arquivos[alvo]), 0, "c-cs-constante-diferente",
                                         f"{nome_c} = {vc:g} no C e {k} = {v:g} em {au.rel(f)}"))
    # -------- as marcas dos formatos
    texto_c = "\n".join(f.read_text(encoding="utf-8", errors="replace") for f in arquivos.values())
    sem_leitor = []
    for marca, onde in sorted(marcas_cs.items()):
        le = (f'"{marca}' in texto_c or "'" + "', '".join(marca) + "'" in texto_c
              or f"0x{int.from_bytes(marca.encode(), 'little'):08X}".lower() in texto_c.lower())
        if not le and marca not in DO_PC:
            sem_leitor.append(marca)
            achados.append(au.Achado("AE8", "medio", onde, 0, "c-cs-marca-sem-leitor",
                                     f"o C# grava a marca \"{marca}\" e o C da engine nunca a lê (formato do PC ou leitor sumido?)"))
    # -------- .h x .c
    sem_proprio = sem_corpo = 0
    for p in ps:
        cs_ = [f for d in p.fontes for f in d.glob("*.c") if not au.de_fora(f) and not au.gerado(f)]
        hs = [f for d in p.fontes for f in d.glob("*.h") if not au.de_fora(f) and not au.gerado(f)]
        todos_c = "\n".join(au._sem_comentarios(f.read_text(encoding="utf-8", errors="replace"))
                            for d in {*p.fontes, *p.incs} for f in Path(d).iterdir() if f.suffix in (".c", ".cpp", ".S"))
        for c in cs_:
            h = c.with_suffix(".h")
            declara = h.exists() and (PROTO.search(au._sem_comentarios(h.read_text(encoding="utf-8", errors="replace")))
                                      or re.search(r"^\s*extern\b", h.read_text(encoding="utf-8", errors="replace"), re.M))
            inc = re.findall(r'#\s*include\s*"([^"]+)"', c.read_text(encoding="utf-8", errors="replace"))
            pelo_outro = any(h.name in re.findall(r'#\s*include\s*"([^"]+)"', (c.parent / i).read_text(encoding="utf-8", errors="replace"))
                             for i in inc if (c.parent / i).exists())  # um .h incluído que inclui o próprio também vale
            if declara and h.name not in inc and not pelo_outro:
                sem_proprio += 1
                achados.append(au.Achado("AE8", "alto", au.rel(c), 1, "h-c-sem-o-proprio-h",
                                         f"{c.name} não inclui o {h.name}: a assinatura das funções não é conferida"))
        macros = set(re.findall(r"#\s*define\s+(\w+)\s*\(", "\n".join(f.read_text(encoding="utf-8", errors="replace") for f in hs)))
        for h in hs:
            t = au._sem_comentarios(h.read_text(encoding="utf-8", errors="replace"))
            for m in PROTO.finditer(t):
                nome = m.group(1)
                if nome in macros or nome in ("if", "while", "return", "sizeof"):
                    continue
                if not re.search(rf"\b{nome}\s*\([^;]*\)\s*\{{|\b{nome}\s*\([^;{{]*\)\s*\n\s*\{{|\b{nome}\s*:", todos_c):
                    sem_corpo += 1
                    achados.append(au.Achado("AE8", "medio", au.rel(h), t[:m.start()].count("\n") + 1, "h-c-declarada-sem-corpo",
                                             f"{nome} está no {h.name} e nenhum .c do {p.nome} a define"))
    tabela = [f"| C x C#: as constantes | {pares} pares (arquivo do C citado pelo C#) | {conferidas} iguais, {diferentes} diferentes |",
              f"| C x C#: as marcas dos formatos | {len(marcas_cs)} que o C# grava | {len(sem_leitor)} sem leitor no C"
              + (f" ({', '.join(sem_leitor)})" if sem_leitor else "") + " |",
              f"| .h x .c | os .c e os protótipos dos .h | {sem_proprio} .c sem o próprio .h, {sem_corpo} declaradas sem corpo |"]
    return achados, tabela


def main() -> int:
    acs, tab = etapa_consistencia(au.projetos())
    print("\n".join(tab))
    for a in acs:
        print(f"{a.gravidade} {a.arquivo}:{a.linha} {a.regra}: {a.mensagem}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
