"""AE (24/11/2026, a fila ativa da Engine 1.0): a auditoria automática da engine do PS2, a versão enxuta.

Roda sozinha no PC, sem emulador e sem gastar tokens, sobre todo o código próprio de engines/ps2 (terceiros, a cópia do
libmpeg e os arquivos gerados pelo Studio ficam de fora da análise, mas entram no inventário e nas referências):

- AE1 o inventário: cada arquivo e as linhas dele, e por quais etapas passou (o .h conta pelo .c que o inclui);
- AE2 a compilação de cada .c em várias variações do Makefile (vu1, ee, entrega, testes), com avisos extras e o
  -fanalyzer do GCC 15 (vazamento, uso depois do free, ponteiro nulo, estouro, valor não iniciado);
- AE4 o código morto: o .c fora do Makefile, a função ou o dado global que ninguém referencia, o #define sem uso;
- AE5 a memória: o tamanho fixo por módulo contra os 32 MB, a pilha de cada função (-fstack-usage), os buffers grandes;
- AE6 os módulos sem hardware compilados no PC (o gcc do WSL) com o ASan e o UBSan, cada autoteste rodando sozinho
  (auditoria_ps2_host.py);
- AE8 a consistência: as constantes e as marcas dos formatos entre o C e o C#, o .c com o próprio .h, a função do .h
  sem corpo (auditoria_ps2_consistencia.py);
- AE9 o relatório por gravidade, com a lista de base (as rodadas seguintes mostram só o que é novo);
- AH1 (28/11) os padrões caros, pelo texto: no quadro (malloc, Log/printf, leitura do disco e sceCdSync, textura reenviada),
  FlushCache e espera de DMA em laço por objeto, sqrt e divisão repetidas no laço, buffer de DMA sem alinhamento, o
  microprograma da VU1 acima de 16 KB e o IRX embutido que ninguém carrega (--so-padroes roda só ela, sem o ps2dev).

Uso:
  python tools/verify/auditoria_ps2.py [--saida PASTA] [--gravar-base] [--sem-analyzer] [--sem-host] [--sem-cppcheck]
                                       [--so modelo3d,bancada] [--so-padroes]
Sai com 1 quando há achado crítico novo (fora da base); 0 nos outros casos.
"""
from __future__ import annotations

import argparse
import concurrent.futures as cf
import hashlib
import json
import os
import re
import subprocess
import sys
import time
from dataclasses import dataclass, field
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
DEV = ROOT / "tools" / "ps2" / "ps2dev" / "ps2dev"
EE_BIN = DEV / "ee" / "bin"
IOP_BIN = DEV / "iop" / "bin"
SDK = DEV / "ps2sdk"
BASE = ROOT / "tools" / "verify" / "auditoria_ps2_base.json"
ENGINE = ROOT / "engines" / "ps2"
LIMITE_RAM = 32 * 1024 * 1024

EXTS_C = (".c", ".cpp")
EXTS_TODAS = (".c", ".cpp", ".h", ".hpp", ".vsm", ".vcl", ".s", ".S", ".lua")
FORA = ("terceiros", "libmpeg")  # código de fora: só no inventário

AVISOS = ["-Wall", "-Wextra", "-Wdouble-promotion", "-Wshadow", "-Wnull-dereference", "-Wformat=2",
          "-Wduplicated-cond", "-Wduplicated-branches", "-Wlogical-op", "-Wcast-align", "-Wundef",
          "-Wstrict-aliasing=2", "-Wvla", "-Wstack-usage=16384"]
AVISOS_C = ["-Wstrict-prototypes", "-Wold-style-definition"]
EE_INCS = [f"-I{SDK / 'ee' / 'include'}", f"-I{SDK / 'common' / 'include'}", f"-I{SDK / 'ports' / 'include'}",
           f"-I{DEV / 'gsKit' / 'include'}"]
IOP_INCS = [f"-I{SDK / 'iop' / 'include'}", f"-I{SDK / 'common' / 'include'}"]


@dataclass
class Projeto:
    nome: str
    pasta: Path                  # a pasta do Makefile
    fontes: list[Path]           # pastas com os .c
    incs: list[Path]
    flags: list[str]
    variantes: dict[str, list[str]]
    iop: bool = False


def projetos() -> list[Projeto]:
    m3 = ENGINE / "modelo3d"
    ps = [
        Projeto("modelo3d", m3, [m3 / "src"], [m3 / "src"], ["-include", "quadro.h", "-DLUA_USE_PS2"], {
            "vu1": ["-DPS2_DESENHO_VU1"],
            "ee": [],
            "entrega": ["-DPS2_DESENHO_VU1", "-DPS2_ENTREGA", "-DPS2_ASSETS_DISCO"],
            "testes": ["-DPS2_DESENHO_VU1", "-DPS2_REDE", "-DPS2_HTTPS", "-DPS2_MENU", "-DPS2_FPS", "-DPS2_RELATORIO",
                       "-DPS2_TELA16", "-DPS2_RECORTE_VU1", "-DPS2_LUZ_HL", "-DPS2_MULTITAP", "-DPS2_SOBREPOR",
                       "-DPS2_DEMO_SEGUNDOS=30"],
        }),
        Projeto("bancada", ENGINE / "bancada", [ENGINE / "bancada" / "src"], [ENGINE / "bancada" / "src", m3 / "src"],
                ["-include", "quadro.h", "-DPS2_ASSETS_DISCO"], {"vu1": [], "testes": ["-DBANCADA_TESTE"]}),
        Projeto("bancada_iop", ENGINE / "bancada", [ENGINE / "bancada" / "iop", ENGINE / "bancada" / "iop_som"],
                [ENGINE / "bancada" / "iop", ENGINE / "bancada" / "iop_som", ENGINE / "bancada" / "src"], ["-D_IOP", "-fno-builtin"],
                {"vu1": []}, iop=True),
        Projeto("modelo2d", ENGINE / "modelo2d", [ENGINE / "modelo2d" / "src"], [ENGINE / "modelo2d" / "src"],
                ["-DLUA_USE_PS2"], {"vu1": ["-DPS2_FPS"]}),
        Projeto("prds", ENGINE / "prds" / "central", [ENGINE / "prds" / "central" / "src", ENGINE / "prds" / "ps2link"],
                [ENGINE / "prds" / "central" / "src", ENGINE / "prds" / "ps2link", ENGINE / "prds" / "include"], ["-Wno-double-promotion"],
                {"vu1": []}),
    ]
    return [p for p in ps if p.pasta.exists()]


def rel(p: Path | str) -> str:
    try:
        return Path(p).resolve().relative_to(ROOT).as_posix()
    except ValueError:
        return Path(p).as_posix()


def gerado(p: Path) -> bool:
    n = p.stem
    return n.endswith("_ia") or n.endswith("_irx")


def de_fora(p: Path) -> bool:
    return any(x in p.parts for x in FORA)


@dataclass
class Achado:
    etapa: str
    gravidade: str               # critico, alto, medio, baixo, info
    arquivo: str
    linha: int
    regra: str
    mensagem: str
    variantes: set[str] = field(default_factory=set)

    def chave(self) -> str:
        msg = re.sub(r"\d+", "N", self.mensagem)
        return hashlib.sha1(f"{self.etapa}|{self.arquivo}|{self.regra}|{msg}".encode()).hexdigest()[:16]


# ---------------------------------------------------------------- AE2: a compilação e o analisador

_DIAG = re.compile(r"^(?P<arq>.+?):(?P<lin>\d+):(?:\d+:)? (?P<tipo>warning|error|fatal error): (?P<msg>.*?)(?: \[(?P<op>-W[^\]]+)\])?$")


def gravidade_de(tipo: str, op: str | None, msg: str) -> str:
    if tipo != "warning":
        return "critico"
    op = op or ""
    if op.startswith("-Wanalyzer-possible") or op in ("-Wanalyzer-tainted-array-index",):
        return "alto"
    if op.startswith("-Wanalyzer-"):
        return "critico"
    if op in ("-Wnull-dereference", "-Warray-bounds", "-Wmaybe-uninitialized", "-Wuninitialized", "-Wreturn-type",
              "-Wimplicit-function-declaration", "-Wincompatible-pointer-types", "-Wint-conversion",
              "-Wdouble-promotion", "-Wstack-usage=", "-Wvla", "-Wformat-overflow=", "-Wrestrict",
              "-Wstrict-aliasing") or op.startswith("-Wstringop") or op.startswith("-Wstack-usage"):
        return "alto"
    if op.startswith("-Wunused") or op in ("-Wundef", "-Wold-style-definition", "-Wstrict-prototypes"):
        return "baixo"
    return "medio"


def compilar(cmd: list[str], cwd: Path) -> str:
    r = subprocess.run(cmd, cwd=cwd, capture_output=True, text=True, encoding="utf-8", errors="replace")
    return r.stderr


def etapa_compilar(ps: list[Projeto], saida: Path, analyzer: bool) -> tuple[list[Achado], dict[str, set[str]], dict]:
    """Compila tudo; devolve os achados, os headers cobertos por cada .c e os objetos de cada projeto e variante."""
    tarefas = []
    objetos: dict = {}
    for p in ps:
        cc = (IOP_BIN / "mipsel-none-elf-gcc.exe") if p.iop else (EE_BIN / "mips64r5900el-ps2-elf-gcc.exe")
        cxx = EE_BIN / "mips64r5900el-ps2-elf-g++.exe"
        incs = [f"-I{i}" for i in p.incs] + (IOP_INCS if p.iop else EE_INCS)
        base = (["-D_IOP", "-G0", "-O2", "-msoft-float"] if p.iop else ["-D_EE", "-G0", "-O2", "-fsingle-precision-constant"])
        for var, dv in p.variantes.items():
            od = saida / "obj" / p.nome / var
            od.mkdir(parents=True, exist_ok=True)
            objetos[(p.nome, var)] = []
            for pasta in p.fontes:
                for f in sorted(pasta.rglob("*")):
                    if f.suffix not in EXTS_C or de_fora(f):
                        continue
                    if var != "vu1" and gerado(f):
                        continue
                    cpp = f.suffix == ".cpp"
                    if cpp and not dv and var != "vu1":
                        continue
                    o = od / (f.stem + ".o")
                    cmd = [str(cxx if cpp else cc), "-c", str(f), "-o", str(o), "-fdiagnostics-plain-output",
                           "-fno-diagnostics-show-caret", "-ffunction-sections", "-fdata-sections"]
                    # as flags do projeto por último: o -Wno-... do Makefile dele vale sobre os avisos extras
                    cmd += base + dv + incs + AVISOS + ([] if cpp else AVISOS_C) + p.flags
                    if var == "vu1":
                        cmd += ["-MD", "-MF", str(o.with_suffix(".d")), "-fstack-usage"]
                        if analyzer and not gerado(f) and not cpp:
                            cmd += ["-fanalyzer"]
                    if cpp:
                        cmd += ["-fno-exceptions", "-fno-rtti", "-DPS2_DESENHO_PS2GL"]
                    tarefas.append((p, var, f, o, cmd))
                    objetos[(p.nome, var)].append(o)
    achados: dict[str, Achado] = {}
    headers: dict[str, set[str]] = {}
    print(f"AE2: {len(tarefas)} compilações em {os.cpu_count()} processos...", flush=True)
    t0 = time.time()
    with cf.ThreadPoolExecutor(max_workers=os.cpu_count() or 4) as ex:
        futuros = {ex.submit(compilar, t[4], ROOT): t for t in tarefas}
        for n, fu in enumerate(cf.as_completed(futuros), 1):
            p, var, f, o, _ = futuros[fu]
            err = fu.result()
            if n % 100 == 0:
                print(f"  {n}/{len(tarefas)} ({time.time() - t0:.0f} s)", flush=True)
            for ln in err.splitlines():
                m = _DIAG.match(ln.strip())
                if not m:
                    continue
                cam = (ROOT / m["arq"]).resolve()
                arq = rel(cam)
                if not any(cam.is_relative_to(x.pasta.resolve()) for x in ps) or de_fora(cam) or (gerado(cam) and m["tipo"] == "warning"):
                    continue
                g = gravidade_de(m["tipo"], m["op"], m["msg"])
                if m["tipo"] == "warning" and Path(arq).stem.endswith("_teste") and g in ("critico", "alto"):
                    g = ORDEM[ORDEM.index(g) + 1]  # o autoteste não roda no jogo do jogador: um nível abaixo
                regra = m["op"] or m["tipo"]
                if "No such file or directory" in m["msg"] and m["tipo"] != "warning":
                    g, regra = "info", "nao-compila-isolado"
                a = Achado("AE2", g, arq, int(m["lin"]), regra, m["msg"].strip(), {f"{p.nome}:{var}"})
                k = a.chave() + str(a.linha)
                if k in achados:
                    achados[k].variantes |= a.variantes
                else:
                    achados[k] = a
            d = o.with_suffix(".d")
            if d.exists():
                txt = d.read_text(encoding="utf-8", errors="replace").replace("\\\n", " ")
                hs = {rel(x.replace("\0", " ")) for x in re.findall(r"(\S+\.h(?:pp)?)", txt.replace("\\ ", "\0"))
                      if "ps2dev" not in x}
                headers.setdefault(rel(f), set()).update(hs)
    print(f"AE2: pronto em {time.time() - t0:.0f} s", flush=True)
    return list(achados.values()), headers, objetos


# ---------------------------------------------------------------- AE4: o código morto

def _nm(o: Path, iop: bool) -> list[tuple[str, str, int]]:
    nm = (IOP_BIN / "mipsel-none-elf-nm.exe") if iop else (EE_BIN / "mips64r5900el-ps2-elf-nm.exe")
    r = subprocess.run([str(nm), "-S", str(o)], capture_output=True, text=True, errors="replace")
    out = []
    for ln in r.stdout.splitlines():
        cs = ln.split()
        if len(cs) == 2:
            out.append((cs[0], cs[1], 0))  # "U nome"
        elif len(cs) == 4:
            out.append((cs[2], cs[3], int(cs[1], 16)))
        elif len(cs) == 3:
            out.append((cs[1], cs[2], 0))
    return out


def _relocs(o: Path, iop: bool) -> set[str]:
    od = (IOP_BIN / "mipsel-none-elf-objdump.exe") if iop else (EE_BIN / "mips64r5900el-ps2-elf-objdump.exe")
    r = subprocess.run([str(od), "-r", str(o)], capture_output=True, text=True, errors="replace")
    nomes = set()
    conta = True
    for ln in r.stdout.splitlines():
        sec = re.match(r"RELOCATION RECORDS FOR \[(.+)\]:", ln)
        if sec:
            # o .pdr do MIPS e as seções de depuração citam toda função: não são uso
            conta = not re.match(r"\.(pdr|debug|mdebug|eh_frame|gnu|comment|rel)", sec[1])
            continue
        cs = ln.split()
        if conta and len(cs) >= 3 and re.match(r"^[0-9a-f]{8,}$", cs[0]):
            nomes.add(re.sub(r"[+-]0x[0-9a-f]+$", "", cs[2]))
    return nomes


def _sem_comentarios(t: str) -> str:
    return re.sub(r"//[^\n]*", "", re.sub(r"/\*.*?\*/", "", t, flags=re.S))


def _linha_def(f: Path, nome: str) -> int:
    """A linha da definição (a primeira, fora de comentário, em que o nome aparece no começo de uma declaração)."""
    try:
        for i, ln in enumerate(f.read_text(encoding="utf-8", errors="replace").splitlines(), 1):
            if re.match(rf"^[A-Za-z_][\w \*]*\b{re.escape(nome)}\s*(\(|\[|=|;)", ln):
                return i
    except OSError:
        pass
    return 1


def etapa_morto(ps: list[Projeto], objetos: dict) -> list[Achado]:
    achados: list[Achado] = []
    for p in ps:
        # o .c que o Makefile não compila
        mk = (p.pasta / "Makefile").read_text(encoding="utf-8", errors="replace") if (p.pasta / "Makefile").exists() else ""
        for pasta in p.fontes:
            for f in sorted(pasta.rglob("*")):
                if f.suffix in EXTS_C and not de_fora(f) and not p.iop and mk and f"{f.stem}.o" not in mk and f.name not in mk:
                    achados.append(Achado("AE4", "medio", rel(f), 1, "arquivo-fora-do-build",
                                          "o Makefile não compila este arquivo (não entra no ELF)"))
        objs = [o for o in objetos.get((p.nome, "vu1"), []) if o.exists()]
        if not objs:
            continue
        defs: dict[str, tuple[Path, str]] = {}
        usados: set[str] = set()
        with cf.ThreadPoolExecutor(max_workers=os.cpu_count() or 4) as ex:
            nms = dict(zip(objs, ex.map(lambda o: _nm(o, p.iop), objs)))
            rls = dict(zip(objs, ex.map(lambda o: _relocs(o, p.iop), objs)))
        for o, simbolos in nms.items():
            for tipo, nome, _ in simbolos:
                if tipo == "U":
                    usados.add(nome)
                elif tipo in "TDBRG" and not nome.startswith("."):
                    defs[nome] = (o, tipo)
        for nome, (o, tipo) in sorted(defs.items()):
            if nome in usados or nome in ("main", "_start") or nome.startswith("_ps2sdk") or nome.startswith("__"):
                continue
            fonte = next((f for pasta in p.fontes for x in (".c", ".cpp") for f in pasta.rglob(o.stem + x)), o)
            if gerado(Path(fonte)):
                continue
            lin = _linha_def(Path(fonte), nome)
            # o uso no próprio arquivo pelo texto (a chamada pode ter sido embutida pelo -O2 e sumir das relocações)
            try:
                vezes = len(re.findall(rf"\b{re.escape(nome)}\b", _sem_comentarios(Path(fonte).read_text(encoding="utf-8", errors="replace"))))
            except OSError:
                vezes = 0
            if nome in rls[o] or vezes >= 2:
                achados.append(Achado("AE4", "baixo", rel(fonte), lin, "pode-ser-static",
                                      f"'{nome}' só é usado no próprio arquivo: pode ser static"))
            else:
                g = "medio" if tipo == "T" else "baixo"
                achados.append(Achado("AE4", g, rel(fonte), lin, "sem-uso",
                                      f"'{nome}' ({'função' if tipo == 'T' else 'dado'}) não é usado em lugar nenhum do projeto"))
    # o #define sem uso (fora os guardas de include)
    for p in ps:
        textos = {}
        for pasta in p.incs + p.fontes:
            for f in pasta.rglob("*"):
                if f.suffix in (".c", ".h", ".cpp", ".vsm") and not de_fora(f):
                    textos[f] = f.read_text(encoding="utf-8", errors="replace")
        tudo = "\n".join(textos.values())
        cont: dict[str, int] = {}
        for w in re.findall(r"\b[A-Z_][A-Z0-9_]{2,}\b", tudo):
            cont[w] = cont.get(w, 0) + 1
        for f, t in textos.items():
            if not str(f).startswith(str(p.pasta)) or gerado(f):
                continue
            for i, ln in enumerate(t.splitlines(), 1):
                m = re.match(r"\s*#\s*define\s+([A-Z_][A-Z0-9_]{2,})\b", ln)
                if m and not m[1].endswith("_H") and not m[1].endswith("_H_") and cont.get(m[1], 0) <= 1:
                    achados.append(Achado("AE4", "baixo", rel(f), i, "define-sem-uso", f"#define {m[1]} nunca é usado"))
    return achados


# ---------------------------------------------------------------- AE5: a memória

def etapa_memoria(ps: list[Projeto], objetos: dict) -> tuple[list[Achado], list[str]]:
    achados: list[Achado] = []
    tabela: list[str] = []
    sys.path.insert(0, str(Path(__file__).parent))
    try:
        from memoria_modulos import modulo_de  # type: ignore
    except Exception:  # noqa: BLE001
        def modulo_de(_n: str) -> str:
            return "todos"
    for p in ps:
        objs = [o for o in objetos.get((p.nome, "vu1"), []) if o.exists()]
        if not objs:
            continue
        por_mod: dict[str, int] = {}
        total = 0
        for o in objs:
            for tipo, nome, tam in _nm(o, p.iop):
                if tipo.upper() in "TDBR" and tam:
                    por_mod[modulo_de(o.stem)] = por_mod.get(modulo_de(o.stem), 0) + tam
                    total += tam
                    if tipo.upper() in "DB" and tam >= 256 * 1024:
                        fonte = next((f for pasta in p.fontes for x in (".c", ".cpp") for f in pasta.rglob(o.stem + x)), o)
                        g = "alto" if tam >= 2 * 1024 * 1024 else "info"
                        achados.append(Achado("AE5", g, rel(fonte), 1, "buffer-grande",
                                              f"'{nome}' ocupa {tam // 1024} KB fixos na RAM"))
            su = o.with_suffix(".su")
            if su.exists():
                for ln in su.read_text(encoding="utf-8", errors="replace").splitlines():
                    cs = ln.rsplit("\t", 2)
                    if len(cs) != 3:
                        continue
                    pos, tam, tipo = cs
                    mm = re.match(r"(.+?):(\d+):\d+:(.+)$", pos)
                    if not mm:
                        continue
                    t = int(tam)
                    arq = rel(mm[1])
                    if gerado(Path(arq)) or de_fora(Path(arq)):
                        continue
                    if "dynamic" in tipo and "bounded" not in tipo:
                        achados.append(Achado("AE5", "alto", arq, int(mm[2]), "pilha-dinamica",
                                              f"{mm[3]} usa pilha de tamanho variável (alloca ou VLA)"))
                    elif t >= 16384:
                        achados.append(Achado("AE5", "alto", arq, int(mm[2]), "pilha-grande", f"{mm[3]} usa {t} bytes de pilha"))
                    elif t >= 4096:
                        achados.append(Achado("AE5", "medio", arq, int(mm[2]), "pilha-grande", f"{mm[3]} usa {t} bytes de pilha"))
        tabela.append(f"| {p.nome} | {total / 1024 / 1024:.2f} MB | {100 * total / LIMITE_RAM:.1f}% |")
        for mod, tam in sorted(por_mod.items(), key=lambda x: -x[1]):
            tabela.append(f"| {p.nome} › {mod} | {tam / 1024:.0f} KB | {100 * tam / LIMITE_RAM:.2f}% |")
    return achados, tabela


# ---------------------------------------------------------------- AE1: o inventário

def etapa_inventario(ps: list[Projeto], headers: dict[str, set[str]], objetos: dict) -> tuple[list[dict], dict]:
    compilados = {rel(f) for pasta in [x for p in ps for x in p.fontes] for f in pasta.rglob("*") if f.suffix in EXTS_C}
    com_obj = set()
    for (proj, var), objs in objetos.items():
        for o in objs:
            if o.exists():
                com_obj.add(o.stem)
    cobertos_h = set().union(*headers.values()) if headers else set()
    linhas = []
    for f in sorted(ENGINE.rglob("*")):
        if not f.is_file() or f.suffix not in EXTS_TODAS:
            continue
        r = rel(f)
        n = sum(1 for _ in f.open(encoding="utf-8", errors="replace"))
        if de_fora(f):
            est = "de fora (terceiros e a cópia do libmpeg): fora da análise"
        elif gerado(f):
            est = "gerado pelo Studio: só nas referências do AE4"
        elif f.suffix in EXTS_C:
            est = "C/C++: compilado (AE2), AE4 e AE5" if (r in compilados and f.stem in com_obj) else "C/C++: não compilou (ver o achado)"
        elif f.suffix in (".h", ".hpp"):
            est = "header: pelo .c que o inclui (AE2) e o AE4" if r in cobertos_h else "header que nenhum .c compilado inclui: só o AE4"
        else:
            est = "VU, Lua e assembly: não coberto na versão enxuta (fica para a 2ª parte)"
        linhas.append({"arquivo": r, "linhas": n, "etapas": est})
    resumo: dict[str, list[int]] = {}
    for ln in linhas:
        k = ln["etapas"]
        resumo.setdefault(k, [0, 0])
        resumo[k][0] += 1
        resumo[k][1] += ln["linhas"]
    return linhas, resumo


# ---------------------------------------------------------------- AE9: o relatório

# ---------------------------------------------------------------- AH1: os padrões que custam caro no quadro (só o texto)
# "Do quadro" é a função que roda em todo quadro: a chamada sem if do laço infinito do main() e, dali, as chamadas sem if
# das funções que ela chama. O que só roda na troca de sala (dentro de um if) não conta.

_PALAVRAS = {"if", "for", "while", "switch", "return", "sizeof", "do", "else", "case"}
_ALOCA = re.compile(r"\b(malloc|calloc|realloc|memalign)\s*\(")
_LOG = re.compile(r"\b(printf|Log|scr_printf)\s*\(")
_ARQUIVO = re.compile(r"\b(fopen|fread|fseek|sceCdRead|sceCdSync|fioOpen|fioRead)\s*\(")
_ESPERA = re.compile(r"\b(FlushCache|dma_channel_wait|dma_wait_fast|SyncDCache)\s*\(")
_QUADRO_LACO = re.compile(r"\b(Quadro_Esperar\w*|graph_wait_vsync|WaitSema|Prds_TelaQuadro)\s*\(")
_TEXTURA = re.compile(r"\b(draw_texture_transfer|gsKit_texture_upload)\s*\(")
_DMA_ARRAY = re.compile(r"^\s*(?:static\s+)?(?:qword_t|u128)\s+(\w+)\s*\[[^\]]*\][^;]*;", re.M)
VU1_MICRO_BYTES = 16 * 1024


def _limpo(t: str) -> str:
    """O texto sem comentários e sem o miolo das strings, com as mesmas linhas (o número da linha não muda)."""
    def branco(m: re.Match) -> str:
        s = m.group(0)
        if s[0] in "\"'":
            return s[0] + " " * (len(s) - 2) + s[-1]
        return re.sub(r"[^\n]", " ", s)
    return re.sub(r'//[^\n]*|/\*.*?\*/|"(?:\\.|[^"\\\n])*"|\'(?:\\.|[^\'\\\n])*\'', branco, t, flags=re.S)


def _fecha(t: str, i: int, a: str = "{", f: str = "}") -> int:
    """O índice do fecho que casa com a abertura em t[i]."""
    n = 0
    for k in range(i, len(t)):
        if t[k] == a:
            n += 1
        elif t[k] == f:
            n -= 1
            if n == 0:
                return k
    return len(t) - 1


@dataclass
class Funcao:
    nome: str
    arquivo: Path
    texto: str                   # o arquivo inteiro já limpo
    ini: int                     # o "{" do corpo
    fim: int                     # o "}" do corpo

    def linha(self, i: int) -> int:
        return self.texto.count("\n", 0, i) + 1


_DEF = re.compile(r"^[A-Za-z_][\w \t\*]*?\b([A-Za-z_]\w*)\s*\(([^;{}()]*(?:\([^()]*\)[^;{}()]*)*)\)\s*\{", re.M)


def _funcoes(arqs: list[Path]) -> dict[str, Funcao]:
    fs: dict[str, Funcao] = {}
    for f in arqs:
        t = _limpo(f.read_text(encoding="utf-8", errors="replace"))
        for m in _DEF.finditer(t):
            if m.group(1) in _PALAVRAS:
                continue
            ini = m.end() - 1
            fs.setdefault(m.group(1), Funcao(m.group(1), f, t, ini, _fecha(t, ini)))
    return fs


def _condicional(t: str, ini: int, i: int) -> bool:
    """A posição i (dentro do corpo que abre em ini) está num if/else/switch ou só roda num caso?"""
    nivel = 0
    for k in range(i - 1, ini, -1):
        if t[k] == "}":
            nivel += 1
        elif t[k] == "{":
            if nivel:
                nivel -= 1
                continue
            # um bloco que envolve a posição: é de um if/else/switch? (o do for/while conta como sempre: o laço roda)
            antes = t[ini:k].rstrip()
            if antes.endswith("else"):
                return True
            if antes.endswith(")"):
                n, j = 0, len(antes) - 1
                while j > 0:
                    n += {")": 1, "(": -1}.get(antes[j], 0)
                    if n == 0:
                        break
                    j -= 1
                if re.search(r"\b(if|switch)\s*$", antes[:j]):
                    return True
    # a guarda antes: um return no corpo antes da posição ("if (quadro != 100) return;") faz o resto não ser todo quadro
    return re.search(r"\breturn\b", t[ini:i]) is not None


def _sem_if_na_frase(t: str, ini: int, i: int) -> bool:
    """O comando onde a chamada está não começa com if/else/case (o "if (x) Log(...);" sem chaves)."""
    k = i - 1
    while k > ini and t[k] not in ";{}":
        k -= 1
    frase = t[k + 1:i]
    return not re.search(r"\b(if|else|case|default)\b|\?", frase)


def _roda_sempre(fn: Funcao, i: int) -> bool:
    return _sem_if_na_frase(fn.texto, fn.ini, i) and not _condicional(fn.texto, fn.ini, i)


def _lacos(fn: Funcao) -> list[tuple[int, int]]:
    """Os corpos { } dos for/while/do dentro da função."""
    t, r = fn.texto, []
    for m in re.finditer(r"\b(for|while)\s*\(|\bdo\s*\{", t[fn.ini:fn.fim]):
        p = fn.ini + m.start()
        if m.group(0).startswith("do"):
            a = t.index("{", p)
        else:
            q = _fecha(t, t.index("(", p), "(", ")")
            resto = t[q + 1:fn.fim]
            if not resto.lstrip().startswith("{"):
                continue
            a = q + 1 + (len(resto) - len(resto.lstrip()))
        r.append((a, _fecha(t, a)))
    return r


def _laco_infinito(fn: Funcao) -> tuple[int, int] | None:
    t = fn.texto
    m = re.search(r"\bfor\s*\(\s*;\s*;\s*\)\s*\{|\bwhile\s*\(\s*(1|true)\s*\)\s*\{", t[fn.ini:fn.fim])
    if not m:
        return None
    a = fn.ini + m.end() - 1
    return a, _fecha(t, a)


def do_quadro(fs: dict[str, Funcao]) -> dict[str, str]:
    """As funções que rodam em todo quadro -> quem chamou (para a mensagem)."""
    m = fs.get("main")
    laco = _laco_infinito(m) if m else None
    if not m or not laco:
        return {}
    vistos: dict[str, str] = {}
    fila: list[tuple[Funcao, int, int]] = [(m, laco[0], laco[1])]
    while fila:
        fn, a, b = fila.pop()
        for c in re.finditer(r"\b([A-Za-z_]\w*)\s*\(", fn.texto[a:b]):
            nome = c.group(1)
            if nome in vistos or nome not in fs or nome == "main" or nome in _PALAVRAS:
                continue
            i = a + c.start()
            sub = Funcao(fn.nome, fn.arquivo, fn.texto, a if fn is m else fn.ini, b)
            if not _roda_sempre(sub, i):
                continue
            vistos[nome] = fn.nome
            g = fs[nome]
            fila.append((g, g.ini, g.fim))
    return vistos


def _vsm_bytes(f: Path) -> int:
    """O tamanho do microprograma: cada linha de instrução da VU (alta e baixa) são 8 bytes."""
    n = 0
    for ln in f.read_text(encoding="utf-8", errors="replace").splitlines():
        s = ln.split(";", 1)[0].strip()
        if s and not s.startswith(".") and not s.endswith(":") and not s.startswith("#"):
            n += 1
    return n * 8


def etapa_padroes(ps: list[Projeto]) -> list[Achado]:
    r: list[Achado] = []
    for p in ps:
        arqs = sorted({f for d in p.fontes if d.exists() for f in d.glob("*.c") if not gerado(f) and not de_fora(f)})
        fs = _funcoes(arqs)
        quadro = do_quadro(fs)

        def ach(g: str, fn: Funcao, i: int, regra: str, msg: str) -> None:
            r.append(Achado("AH1", g, rel(fn.arquivo), fn.linha(i), regra, msg, {p.nome}))

        for nome, quem in sorted(quadro.items()):
            fn = fs[nome]
            corpo = fn.texto[fn.ini:fn.fim]
            for rx, g, regra, o_que in ((_ALOCA, "alto", "quadro-alocacao", "aloca memória"),
                                        (_LOG, "medio", "quadro-log", "escreve no registro"),
                                        (_ARQUIVO, "alto", "quadro-arquivo", "lê o disco ou espera o CD"),
                                        (_TEXTURA, "alto", "quadro-textura", "reenvia a textura à VRAM sem conferir se mudou")):
                for c in rx.finditer(corpo):
                    i = fn.ini + c.start()
                    if _roda_sempre(fn, i):
                        ach(g, fn, i, regra, f"{nome}() roda em todo quadro (chamada por {quem}) e {o_que}: {c.group(1)}()")
            for a, b in _lacos(fn):
                trecho = fn.texto[a:b]
                for rx, nome_c in ((r"\bsqrtf?\s*\(([^()]*(?:\([^()]*\))*[^()]*)\)", "sqrt"),
                                   (r"/\s*([A-Za-z_][\w\.\->\[\]]*)", "a divisão por")):
                    vistas: dict[str, int] = {}
                    for c in re.finditer(rx, trecho):
                        chave = re.sub(r"\s+", "", c.group(1))
                        vistas[chave] = vistas.get(chave, 0) + 1
                        if vistas[chave] == 2:
                            ach("baixo", fn, a + c.start(), "quadro-conta-repetida",
                                f"{nome}(): {nome_c} {chave} repetida no mesmo laço de todo quadro (guardar numa variável)")
        for fn in fs.values():
            for a, b in _lacos(fn):
                if _QUADRO_LACO.search(fn.texto, a, b):
                    continue  # um laço de quadros (o vídeo, a tela de teste): a espera por volta é a do quadro
                for c in _ESPERA.finditer(fn.texto, a, b):
                    if _roda_sempre(Funcao(fn.nome, fn.arquivo, fn.texto, a, b), c.start()):
                        ach("medio", fn, c.start(), "espera-no-laco",
                            f"{fn.nome}(): {c.group(1)}() dentro de um laço (por objeto): uma vez antes do laço basta")
        for f in arqs:
            t = _limpo(f.read_text(encoding="utf-8", errors="replace"))
            for m in _DMA_ARRAY.finditer(t):
                if "aligned" not in m.group(0):
                    r.append(Achado("AH1", "alto", rel(f), t.count("\n", 0, m.start()) + 1, "dma-alinhamento",
                                    f"o buffer {m.group(1)}[] vai à DMA sem __attribute__((aligned(16))) ou mais", {p.nome}))
        for d in p.fontes:
            for f in sorted(d.glob("*.vsm")) if d.exists() else []:
                n = _vsm_bytes(f)
                if n > VU1_MICRO_BYTES:
                    r.append(Achado("AH1", "critico", rel(f), 1, "vu1-micro-16kb",
                                    f"o microprograma tem cerca de {n} bytes; a memória de código da VU1 tem {VU1_MICRO_BYTES}", {p.nome}))
    # o IRX embutido que nenhum .c carrega: por Makefile (a bancada e a bancada_iop dividem o mesmo)
    por_make: dict[Path, list[Path]] = {}
    for p in ps:
        # as pastas de include também: a bancada liga o usb.c da engine (ENGINE = ../modelo3d/src)
        por_make.setdefault(p.pasta / "Makefile", []).extend(f for d in {*p.fontes, *p.incs} if d.exists() for f in d.glob("*.c")
                                                             if not gerado(f))
    for make, arqs in por_make.items():
        if not make.exists():
            continue
        usados = "\n".join(re.sub(r"^\s*extern\b[^;]*;", "", _limpo(f.read_text(encoding="utf-8", errors="replace")), flags=re.M)
                           for f in arqs)
        mk = make.read_text(encoding="utf-8", errors="replace")
        for nome in sorted(set(re.findall(r"build/(\w+_irx)\.o", mk))):
            if not re.search(rf"\b{nome}\b", usados):
                ln = next((i for i, x in enumerate(mk.splitlines(), 1) if f"build/{nome}.o" in x), 1)
                r.append(Achado("AH1", "alto", rel(make), ln, "irx-sem-carga",
                                f"o {nome} vai embutido no ELF e nenhum .c o carrega (SifExecModuleBuffer)"))
    return r


ORDEM = ["critico", "alto", "medio", "baixo", "info"]


def relatorio(saida: Path, achados: list[Achado], inv: list[dict], resumo_inv: dict, mem: list[str],
              gravar_base: bool, segundos: float, extras: list[str] | None = None) -> int:
    base =set(json.loads(BASE.read_text(encoding="utf-8"))) if BASE.exists() else set()
    for a in achados:
        a.novo = a.chave() not in base  # type: ignore[attr-defined]
    achados.sort(key=lambda a: (ORDEM.index(a.gravidade), a.arquivo, a.linha))
    novos = [a for a in achados if a.novo]  # type: ignore[attr-defined]
    total_linhas = sum(x["linhas"] for x in inv)
    md = [f"# Auditoria da engine do PS2 ({time.strftime('%d/%m/%Y %H:%M')}, {segundos / 60:.1f} min)", "",
          f"{len(inv)} arquivos, {total_linhas} linhas no inventário. Achados: {len(achados)} "
          f"({len(novos)} novos desde a base).", "", "## Por gravidade", "",
          "| Gravidade | Todos | Novos |", "|---|---|---|"]
    for g in ORDEM:
        md.append(f"| {g} | {sum(a.gravidade == g for a in achados)} | {sum(a.gravidade == g for a in novos)} |")
    md += ["", "## Por regra (as 25 mais frequentes)", "", "| Regra | Quantos |", "|---|---|"]
    cont: dict[str, int] = {}
    for a in achados:
        cont[f"{a.etapa} {a.regra}"] = cont.get(f"{a.etapa} {a.regra}", 0) + 1
    md += [f"| {k} | {v} |" for k, v in sorted(cont.items(), key=lambda x: -x[1])[:25]]
    md += ["", "## O inventário (AE1): nenhuma linha de fora", "", "| Cobertura | Arquivos | Linhas |", "|---|---|---|"]
    md += [f"| {k} | {v[0]} | {v[1]} |" for k, v in sorted(resumo_inv.items())]
    md += ["", "## A memória fixa (AE5), contra os 32 MB", "", "| Projeto › módulo | Tamanho | Dos 32 MB |", "|---|---|---|"] + mem
    md += extras or []
    md += ["", "## Os achados novos (críticos e altos primeiro; a lista inteira no relatorio.json)", ""]
    for a in novos[:600]:
        vs = ", ".join(sorted(a.variantes)) if a.variantes else ""
        md.append(f"- **{a.gravidade}** `{a.arquivo}:{a.linha}` {a.etapa} `{a.regra}`: {a.mensagem}" + (f" ({vs})" if vs else ""))
    if len(novos) > 600:
        md.append(f"- … e mais {len(novos) - 600} no relatorio.json")
    (saida / "relatorio.md").write_text("\n".join(md) + "\n", encoding="utf-8")
    (saida / "relatorio.json").write_text(json.dumps([{**{k: v for k, v in a.__dict__.items() if k != "variantes"},
                                                       "variantes": sorted(a.variantes), "chave": a.chave()} for a in achados],
                                                     ensure_ascii=False, indent=1), encoding="utf-8")
    (saida / "inventario.json").write_text(json.dumps(inv, ensure_ascii=False, indent=1), encoding="utf-8")
    if gravar_base:
        BASE.write_text(json.dumps(sorted({a.chave() for a in achados}), indent=0), encoding="utf-8")
        print(f"AE9: a base gravada com {len(achados)} achados ({rel(BASE)})")
    print(f"AE9: {saida / 'relatorio.md'}")
    for g in ORDEM:
        print(f"  {g}: {sum(a.gravidade == g for a in achados)} (novos {sum(a.gravidade == g for a in novos)})")
    return 1 if any(a.gravidade == "critico" for a in novos) else 0


def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    temp = Path("D:/PSX_TEMP") if Path("D:/").exists() else Path(os.environ.get("TEMP", "."))
    ap.add_argument("--saida", type=Path, default=temp / "auditoria_ps2" / time.strftime("%Y%m%d_%H%M%S"))
    ap.add_argument("--gravar-base", action="store_true", help="grava os achados de agora como a base (aceitos)")
    ap.add_argument("--sem-analyzer", action="store_true", help="sem o -fanalyzer (mais rápido)")
    ap.add_argument("--sem-host", action="store_true", help="sem o AE6 (os módulos sem hardware no PC, ASan e UBSan)")
    ap.add_argument("--sem-cppcheck", action="store_true", help="sem o AE3 (o cppcheck do WSL)")
    ap.add_argument("--sem-clang-tidy", action="store_true", help="sem o AE3 (o clang-tidy do WSL)")
    ap.add_argument("--sem-valgrind", action="store_true", help="o AE6 só com o ASan e o UBSan (sem o valgrind)")
    ap.add_argument("--so", default="", help="só estes projetos (modelo3d,bancada,bancada_iop,modelo2d,prds)")
    ap.add_argument("--so-padroes", action="store_true", help="só a AH1 (o texto, sem o ps2dev): imprime os achados")
    a = ap.parse_args(argv)
    if a.so_padroes:
        ps = [p for p in projetos() if not a.so or p.nome in a.so.split(",")]
        ah = sorted(etapa_padroes(ps), key=lambda x: (ORDEM.index(x.gravidade), x.arquivo, x.linha))
        for x in ah:
            print(f"{x.gravidade} {x.arquivo}:{x.linha} {x.regra}: {x.mensagem}")
        print("AH1: " + ", ".join(f"{g} {sum(x.gravidade == g for x in ah)}" for g in ORDEM))
        return 1 if any(x.gravidade == "critico" for x in ah) else 0
    if not (EE_BIN / "mips64r5900el-ps2-elf-gcc.exe").exists():
        print("SKIP: o ps2dev não está em tools/ps2/ps2dev (SKIP não é aprovação)")
        return 2
    t0 = time.time()
    ps = [p for p in projetos() if not a.so or p.nome in a.so.split(",")]
    a.saida.mkdir(parents=True, exist_ok=True)
    achados, headers, objetos = etapa_compilar(ps, a.saida, not a.sem_analyzer)
    print("AE4: o código morto...", flush=True)
    achados += etapa_morto(ps, objetos)
    print("AE5: a memória...", flush=True)
    am, tabela = etapa_memoria(ps, objetos)
    achados += am
    print("AH1: os padrões caros no quadro...", flush=True)
    achados += etapa_padroes(ps)
    inv, resumo = etapa_inventario(ps, headers, objetos)
    print("AE8: a consistência C x C# e .h x .c...", flush=True)
    import auditoria_ps2_consistencia as consist
    a8, t8 = consist.etapa_consistencia(ps)
    achados += a8
    extras: list[str] = ["", "## A consistência (AE8): C x C# e .h x .c", "", "| O quê | Conferido | Resultado |",
                         "|---|---|---|"] + t8
    if not a.sem_host:
        print("AE6: os módulos sem hardware no PC, com o ASan e o UBSan...", flush=True)
        import auditoria_ps2_host as host
        ah, th, _ = host.etapa_host(ps, a.saida / "host", not a.sem_valgrind)
        achados += ah
        extras += ["", "## Os módulos sem hardware no PC (AE6: ASan, UBSan e LeakSanitizer)", "",
                   "| Projeto | Módulos que compilam no PC | Autotestes |", "|---|---|---|"] + th
    if not a.sem_cppcheck:
        print("AE3: o cppcheck...", flush=True)
        import auditoria_ps2_cppcheck as cpc
        a3, t3 = cpc.etapa_cppcheck(ps, a.saida / "cppcheck")
        achados += a3
        extras += ["", "## O cppcheck (AE3)", "", "| Projeto | Arquivos | Achados | Alarmes falsos conferidos |",
                   "|---|---|---|---|"] + t3
    if not a.sem_clang_tidy:
        print("AE3: o clang-tidy...", flush=True)
        import auditoria_ps2_clang_tidy as ctd
        a3t, t3t = ctd.etapa_clang_tidy(ps, a.saida / "clang_tidy")
        achados += a3t
        extras += ["", "## O clang-tidy (AE3)", "", "| Projeto | Arquivos | Não analisados | Achados | Alarmes falsos conferidos |",
                   "|---|---|---|---|---|"] + t3t
    return relatorio(a.saida, achados, inv, resumo, tabela, a.gravar_base, time.time() - t0, extras)


if __name__ == "__main__":
    sys.exit(main())
