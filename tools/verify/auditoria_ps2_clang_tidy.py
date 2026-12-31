import tempfile
"""AE3 (29/11/2026), a metade do clang-tidy (o do WSL): o analisador estático do clang (clang-analyzer-*) e os achados de
bug provável (bugprone-*) sobre o C da engine do PS2 (modelo3d, bancada, modelo2d, prds), na auditoria.

O alvo é o do EE como o clang o entende (mips64el com ponteiros de 32 bits, o n32) e os headers do ps2sdk, para os
tipos de 128 bits e o tamanho dos ponteiros saírem certos. O que o clang não compila (o asm do R5900, o header que só o
gcc do ps2dev aceita) vira "clang-diagnostic-error": conta na tabela como "não analisado" e não vira achado. Os alarmes
falsos conferidos ficam em auditoria_ps2_clang_tidy_falsos.json (a chave regra|arquivo|mensagem e o motivo): entram como
"info". O analisador e os bugprone de bug grave são altos; o resto dos bugprone, médio. O código de fora e o gerado não
entram (os mesmos fontes do cppcheck).

Uso pela auditoria (auditoria_ps2.py, sem --sem-clang-tidy) ou sozinho:
  python tools/verify/auditoria_ps2_clang_tidy.py [--so modelo3d]
"""
import json
import os
import re
import subprocess
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import auditoria_ps2 as au  # noqa: E402
from auditoria_ps2_cppcheck import chave, fontes  # noqa: E402
from auditoria_ps2_host import wsl  # noqa: E402

FALSOS = au.ROOT / "tools" / "verify" / "auditoria_ps2_clang_tidy_falsos.json"
CHECKS = ",".join(["-*", "clang-analyzer-*", "-clang-analyzer-security.insecureAPI.*", "-clang-analyzer-optin.*",
                   "bugprone-*", "-bugprone-easily-swappable-parameters", "-bugprone-narrowing-conversions",
                   "-bugprone-reserved-identifier", "-bugprone-assignment-in-if-condition",
                   "-bugprone-implicit-widening-of-multiplication-result", "-bugprone-branch-clone",
                   "-bugprone-multi-level-implicit-pointer-conversion", "-bugprone-macro-parentheses",
                   "-bugprone-switch-missing-default-case", "-bugprone-casting-through-void",
                   "-bugprone-inc-dec-in-conditions", "-bugprone-suspicious-include"])
ALTOS = ("clang-analyzer-core.", "clang-analyzer-unix.", "clang-analyzer-deadcode.", "bugprone-sizeof-expression",
         "bugprone-suspicious-memset-usage", "bugprone-misplaced-widening-cast", "bugprone-infinite-loop",
         "bugprone-not-null-terminated-result", "bugprone-signed-char-misuse", "bugprone-suspicious-string-compare")
LINHA = re.compile(r"^(?P<arq>/\S.*?):(?P<lin>\d+):\d+: (?P<tipo>warning|error): (?P<msg>.*) \[(?P<regra>[\w.,-]+)\]$")
TEMPO = 3600


def tem_clang_tidy() -> bool:
    try:
        r = subprocess.run(["wsl", "-e", "sh", "-c", "command -v clang-tidy"], capture_output=True, text=True, timeout=60)
    except (OSError, subprocess.TimeoutExpired):
        return False
    return r.returncode == 0 and bool(r.stdout.strip())


def falsos() -> dict[str, str]:
    return json.loads(FALSOS.read_text(encoding="utf-8")) if FALSOS.exists() else {}


def _q(s: str) -> str:
    return "'" + s.replace("'", "'\\''") + "'"


NEWLIB = au.DEV / "ee" / "mips64r5900el-ps2-elf" / "include"


def rodar(p: "au.Projeto", saida: Path) -> dict[str, str]:
    """O clang-tidy em cada fonte do projeto, em paralelo (o xargs do WSL), com as definições da variante vu1: a saída
    de cada fonte num arquivo (para saber qual não compilou)."""
    defs = [x for x in p.flags + p.variantes.get("vu1", []) if x.startswith("-D") or x in ("-include", "quadro.h")]
    defs += ["-D_IOP"] if p.iop else ["-D_EE"]
    incs = [f"-I{wsl(i)}" for i in p.incs]
    sdk = au.IOP_INCS if p.iop else au.EE_INCS
    incs += ["-I" + wsl(Path(x[2:])) for x in sdk]
    # sem os headers do Linux: os do ps2sdk e a newlib do EE (o clang põe os dele, stddef e stdarg)
    incs += ["-nostdlibinc", "-isystem", wsl(NEWLIB)]
    fs = fontes(p)
    out = saida / p.nome
    out.mkdir(parents=True, exist_ok=True)
    lista = saida / f"{p.nome}_arquivos.txt"
    lista.write_bytes(("\n".join(wsl(f) for f in fs) + "\n").encode("utf-8"))
    args = " ".join(_q(a) for a in ["--target=mips64el-unknown-elf", "-mabi=n32", "-std=gnu11", "-Wno-everything"] + defs + incs)
    jobs = max(2, (os.cpu_count() or 4) // 2)
    um = saida / f"{p.nome}_um.sh"  # uma fonte: $1; a saída em <out>/<nome>.txt
    um.write_bytes((f"clang-tidy -quiet {_q('-checks=' + CHECKS)} \"$1\" -- {args} > {_q(wsl(out))}/\"$(basename \"$1\")\".txt 2>&1\n").encode("utf-8"))
    script = (f"cd {_q(wsl(au.ROOT))}\n"
              f"tr '\\n' '\\0' < {_q(wsl(lista))} | xargs -0 -P{jobs} -n1 sh {_q(wsl(um))}\n")
    sh = saida / f"{p.nome}.sh"
    sh.write_bytes(script.encode("utf-8"))
    subprocess.run(["wsl", "-e", "sh", wsl(sh)], capture_output=True, timeout=TEMPO)
    return {f.name: (out / f"{f.name}.txt").read_text(encoding="utf-8", errors="replace") if (out / f"{f.name}.txt").exists()
            else "error: sem saida [clang-diagnostic-error]" for f in fs}


def ler(saidas: dict[str, str], fs: dict[str, str]) -> tuple[list["au.Achado"], set[str]]:
    """Os achados e as fontes que o clang não compilou (um clang-diagnostic-error: não analisadas)."""
    acs, nao = [], set()
    vistos = set()
    for fonte, texto in saidas.items():
        if "[clang-diagnostic-error]" in texto:
            nao.add(fonte)
            continue
        acs += _ler_texto(texto, fs, vistos)
    return acs, nao


def _ler_texto(texto: str, fs: dict[str, str], vistos: set) -> list["au.Achado"]:
    acs = []
    for l in texto.splitlines():
        m = LINHA.match(l.strip())
        if not m:
            continue
        caminho = m.group("arq")
        i = caminho.find("engines/ps2/")
        if i < 0:
            continue  # o header do ps2sdk: não é da engine
        arq, regra, msg = caminho[i:], m.group("regra").split(",")[0], m.group("msg").strip()
        if regra.startswith("clang-diagnostic"):
            continue
        k = (arq, int(m.group("lin")), regra)
        if k in vistos:
            continue  # o mesmo header visto por vários .c
        vistos.add(k)
        motivo = fs.get(chave(regra, arq, msg))
        g = "info" if motivo else ("alto" if regra.startswith(ALTOS) else "medio")
        acs.append(au.Achado("AE3", g, arq, int(m.group("lin")), regra, msg + (f" (alarme falso: {motivo})" if motivo else "")))
    return acs


def etapa_clang_tidy(ps: list, saida: Path) -> tuple[list, list[str]]:
    """Os achados e as linhas da tabela (projeto, arquivos, não analisados, achados, alarmes falsos)."""
    saida.mkdir(parents=True, exist_ok=True)
    if not tem_clang_tidy():
        return [], ["| — | o clang-tidy não está no WSL (`--sem-clang-tidy` pula; SKIP não é aprovação) | — | — | — |"]
    fs, acs, tab = falsos(), [], []
    for p in ps:
        n = len(fontes(p))
        if n == 0:
            continue
        sai = rodar(p, saida)
        a, nao = ler(sai, fs)
        if len(nao) == n:  # nenhuma fonte compilou: a etapa não analisou nada (não é zero achado)
            erro = next((l for l in next(iter(sai.values())).splitlines() if "error" in l), "?")[:160]
            acs.append(au.Achado("AE3", "critico", f"engines/ps2/{p.nome}", 0, "clang-tidy-nao-rodou", erro.strip()))
        acs += a
        tab.append(f"| {p.nome} | {n} | {len(nao)} | {sum(x.gravidade != 'info' for x in a)} | {sum(x.gravidade == 'info' for x in a)} |")
    return acs, tab


def main(argv=None) -> int:
    import argparse
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--so", default="")
    ap.add_argument("--saida", type=Path, default=Path(tempfile.gettempdir()) / "auditoria_ps2" / "clang_tidy")
    a = ap.parse_args(argv)
    ps = [p for p in au.projetos() if not a.so or p.nome in a.so.split(",")]
    acs, tab = etapa_clang_tidy(ps, a.saida)
    for x in sorted(acs, key=lambda x: (au.ORDEM.index(x.gravidade), x.arquivo, x.linha)):
        print(f"{x.gravidade} {x.arquivo}:{x.linha} {x.regra}: {x.mensagem}")
    print("\n".join(tab))
    print("AE3 (clang-tidy): " + ", ".join(f"{g} {sum(x.gravidade == g for x in acs)}" for g in au.ORDEM))
    return 0


if __name__ == "__main__":
    sys.exit(main())
