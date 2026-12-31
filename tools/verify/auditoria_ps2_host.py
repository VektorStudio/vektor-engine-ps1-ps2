import tempfile
"""AE6 (28/11/2026): os módulos da engine do PS2 que não usam o hardware, compilados no PC (o gcc do WSL) com o
AddressSanitizer e o UBSan, e cada autoteste deles (int X_Teste(char *msg, int max)) rodando sozinho, ligado só ao que
usa (--gc-sections). O que pede o ps2sdk (math3d, draw, kernel...) não compila no PC e fica no emulador.

Acha: o estouro de vetor, o uso depois de liberar, a pilha estourada, o ponteiro nulo (ASan, crítico); a conta sem
resultado definido (UBSan, alto); o malloc sem free no fim do teste (LeakSanitizer, médio); o autoteste que falha no PC
(médio: a lógica ou a diferença do PC, a conferir). O valgrind fica de fora enquanto não estiver no WSL (o ASan cobre o
mesmo e mais rápido).

Uso pela auditoria (auditoria_ps2.py, sem --sem-host) ou sozinho:
  python tools/verify/auditoria_ps2_host.py [--so modelo3d]
"""
import re
import shutil
import subprocess
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import auditoria_ps2 as au  # noqa: E402

STUB = au.ROOT / "tests" / "host_c" / "stub_ps2"
FLAGS = ["-std=gnu11", "-O1", "-g", "-w", "-fno-omit-frame-pointer", "-fno-sanitize-recover=all",
         "-fsanitize=address,undefined", "-ffunction-sections", "-fdata-sections", "-DPS2_HOST_TESTE"]
TESTE = re.compile(r"^\s*int\s+(\w*Teste\w*)\s*\(\s*char\s*\*\s*\w+\s*,\s*int\s+\w+\s*\)\s*;", re.M)
TEMPO = 30  # segundos por autoteste
# o scratchpad do EE (16 KB em 0x70000000) vira memória comum no PC antes do main: os testes que gravam nele rodam
SPR = ("__attribute__((constructor)) static void spr(void) { mmap((void *)0x70000000, 16384, PROT_READ | PROT_WRITE, "
       "MAP_PRIVATE | MAP_ANONYMOUS | MAP_FIXED_NOREPLACE, -1, 0); }\n")


def wsl(p: Path) -> str:
    p = Path(p).resolve()
    return "/mnt/" + p.drive[0].lower() + p.as_posix()[2:]


def tem_wsl() -> bool:
    if not shutil.which("wsl"):
        return False
    r = subprocess.run(["wsl", "-e", "sh", "-c", "command -v gcc"], capture_output=True, text=True)
    return r.returncode == 0 and bool(r.stdout.strip())


def _sh(script: str, saida: Path, nome: str, timeout: int) -> str:
    f = saida / f"{nome}.sh"
    f.write_bytes(script.replace("\r\n", "\n").encode("utf-8"))
    r = subprocess.run(["wsl", "-e", "sh", wsl(f)], capture_output=True, timeout=timeout)
    return (r.stdout + r.stderr).decode("utf-8", "replace")


def _q(s: str) -> str:
    return "'" + s.replace("'", "'\\''") + "'"


def _arquivo(caminho: str) -> str:
    i = caminho.find("engines/ps2/")
    return caminho[i:] if i >= 0 else caminho


def ler_saida(nome_teste: str, texto: str) -> list[au.Achado]:
    """Os achados de uma rodada: o primeiro quadro da pilha que é da engine dá o arquivo e a linha."""
    acs: list[au.Achado] = []
    linhas = texto.splitlines()

    def quadro(desde: int) -> tuple[str, int, str]:
        for l in linhas[desde:desde + 40]:
            m = re.search(r"#\d+ 0x[0-9a-f]+ in (\w+) (.*?engines/ps2/[^:]+):(\d+)", l)
            if m:
                return _arquivo(m.group(2)), int(m.group(3)), m.group(1)
        return "?", 0, "?"

    for i, l in enumerate(linhas):
        m = re.search(r"((?:/mnt/.*?)?engines/ps2/[^:]+):(\d+):\d+: runtime error: (.*)", l)
        if m:
            fora = re.search(r"insufficient space|out of bounds|null pointer|misaligned", m.group(3))  # memória: crítico
            acs.append(au.Achado("AE6", "critico" if fora else "alto", _arquivo(m.group(1)), int(m.group(2)), "ubsan",
                                 f"{m.group(3)[:160]} (no {nome_teste})"))
            continue
        m = re.search(r"ERROR: AddressSanitizer: ([\w-]+)", l)
        if m:
            arq, ln, fn = quadro(i)
            acs.append(au.Achado("AE6", "critico", arq, ln, f"asan-{m.group(1)}", f"{m.group(1)} em {fn} (no {nome_teste})"))
            continue
        m = re.search(r"(Direct|Indirect) leak of (\d+) byte", l)
        if m and m.group(1) == "Direct":
            arq, ln, fn = quadro(i)
            acs.append(au.Achado("AE6", "medio", arq, ln, "lsan-vazamento",
                                 f"{m.group(2)} bytes sem free, alocados em {fn} (no {nome_teste})"))
    return acs


def etapa_host(ps: list[au.Projeto], saida: Path, valgrind: bool = True) -> tuple[list[au.Achado], list[str], dict]:
    """Devolve (achados, linhas da tabela do relatório, {'modulos': (no PC, total), 'testes': {...}}). Com valgrind (e o
    valgrind no WSL), os mesmos autotestes rodam de novo sob o memcheck, num build sem o ASan."""
    saida.mkdir(parents=True, exist_ok=True)
    if not tem_wsl():
        return [], ["| (sem o gcc do WSL: o AE6 não rodou; SKIP não é aprovação) | | |"], {}
    valgrind = valgrind and tem_valgrind()
    achados: list[au.Achado] = []
    tabela: list[str] = []
    resumo: dict = {}
    for p in ps:
        if p.iop:
            continue
        fontes = sorted(f for d in p.fontes for f in d.glob("*.c") if not au.de_fora(f) and not au.gerado(f))
        if not fontes:
            continue
        b = f"/tmp/auditoria_host/{p.nome}"
        incs = " ".join(_q("-I" + wsl(i)) for i in [STUB, *p.incs])
        fl = " ".join(FLAGS)
        # 1) cada módulo: compila no PC ou não (o erro diz o que falta)
        sc = [f"rm -rf {b}; mkdir -p {b}", "cc1() {", f'  o="{b}/$(basename "$1" .c).o"',
              f'  if gcc {fl} {incs} -c "$1" -o "$o" 2>"$o.err"; then echo "C:OK $1"; '
              'else echo "C:NO $1 $(grep -m1 -oE \'fatal error: [^:]+|error: .{0,80}\' "$o.err")"; rm -f "$o"; fi', "}"]
        sc += [f"cc1 {_q(wsl(f))} &" + ("\nwait" if (k + 1) % 8 == 0 else "") for k, f in enumerate(fontes)] + ["wait"]
        out = _sh("\n".join(sc), saida, f"host_{p.nome}_compilar", 1800)
        ok = {Path(l[5:].strip()).name for l in out.splitlines() if l.startswith("C:OK ")}
        falta: dict[str, int] = {}
        for l in out.splitlines():
            if l.startswith("C:NO "):
                m = re.search(r"fatal error: (\S+)", l)
                falta[m.group(1) if m else "erro de compilação no PC"] = falta.get(m.group(1) if m else "erro de compilação no PC", 0) + 1
        # 2) os autotestes declarados nos .h dos módulos que compilaram
        testes: list[tuple[str, str]] = []
        for f in fontes:
            if f.name not in ok or not f.with_suffix(".h").exists():
                continue
            for nome in TESTE.findall(au._sem_comentarios(f.with_suffix(".h").read_text(encoding="utf-8", errors="replace"))):
                if re.search(rf"\bint\s+{nome}\s*\(", f.read_text(encoding="utf-8", errors="replace")):
                    testes.append((f.name, nome))
        objs = " ".join(f"{b}/{Path(n).stem}.o" for n in sorted(ok))
        sr = ["export ASAN_OPTIONS=detect_leaks=1:abort_on_error=0:detect_stack_use_after_return=1",
              "export UBSAN_OPTIONS=print_stacktrace=1", f"cd {b}"]
        for _, nome in testes:
            drv = (f'#include <stdio.h>\n#include <sys/mman.h>\nint {nome}(char *m, int n);\n{SPR}int main(void) {{ static char m[1024]; '
                   f'int r = {nome}(m, (int)sizeof m); printf("HOST:{nome} %s %s\\n", r > 0 ? "OK" : (r < 0 ? "SKIP" : "FAIL"), m); '
                   'return r == 0 ? 3 : 0; }\n')
            sr += [f"echo '=== {nome}'", f"cat > d_{nome}.c <<'FIM'\n{drv}FIM",
                   f"if gcc {fl} d_{nome}.c {objs} -Wl,--gc-sections -lm -o t_{nome} 2>l_{nome}.err; then "
                   f"timeout {TEMPO} ./t_{nome} 2>&1; echo \"RC:$?\"; else echo \"LIGA:NO $(grep -m1 -oE "
                   f"'undefined reference to .[A-Za-z0-9_]+|multiple definition of .[A-Za-z0-9_]+' l_{nome}.err)\"; fi"]
        out = _sh("\n".join(sr), saida, f"host_{p.nome}_testes", 3600) if testes else ""
        (saida / f"host_{p.nome}_testes.txt").write_text(out, encoding="utf-8")
        cont = {"OK": 0, "FAIL": 0, "SKIP": 0, "detector": 0, "nao_liga": 0, "trava": 0}
        mod = {n: f for f, n in testes}
        for bloco in out.split("=== ")[1:]:
            nome, _, corpo = bloco.partition("\n")
            nome = nome.strip()
            if "LIGA:NO" in corpo:
                cont["nao_liga"] += 1
                continue
            acs = ler_saida(nome, corpo)
            m = re.search(rf"HOST:{nome} (OK|FAIL|SKIP) (.*)", corpo)
            rc = re.search(r"RC:(\d+)", corpo)
            if acs:
                cont["detector"] += 1
                achados += acs
            elif rc and rc.group(1) == "124":
                cont["trava"] += 1
                achados.append(au.Achado("AE6", "medio", f"{au.rel(p.fontes[0])}/{mod[nome]}", 0, "host-trava",
                                         f"{nome} passou de {TEMPO} s no PC"))
            elif m:
                cont[m.group(1)] += 1
                if m.group(1) == "FAIL":
                    achados.append(au.Achado("AE6", "medio", f"{au.rel(p.fontes[0])}/{mod[nome]}", 0, "host-teste-falhou",
                                             f"{nome} falhou no PC: {m.group(2)[:160]}"))
            else:
                cont["detector"] += 1
                achados.append(au.Achado("AE6", "critico", f"{au.rel(p.fontes[0])}/{mod[nome]}", 0, "host-caiu",
                                         f"{nome} caiu no PC sem dizer o resultado (rc {rc.group(1) if rc else '?'})"))
        resumo[p.nome] = {"modulos": (len(ok), len(fontes)), "testes": len(testes), **cont, "falta": falta}
        faltam = ", ".join(f"{k} {v}" for k, v in sorted(falta.items(), key=lambda x: -x[1])[:6])
        vg = ""
        if valgrind and testes:
            av, cv = _valgrind(p, b, incs, {f.name: f for f in fontes if f.name in ok}, testes, saida,
                               {Path(f).name: au.rel(f) for f in fontes})
            achados += av
            resumo[p.nome]["valgrind"] = cv
            vg = (f"; sob o valgrind: {cv['rodaram']} rodaram, {cv['com_erro']} com erro, {cv['caiu']} caíram, "
                  f"{cv['nao_liga']} não ligaram")
        tabela.append(f"| {p.nome} | {len(ok)} de {len(fontes)} (sem o hardware; o resto pede: {faltam}) | "
                      f"{len(testes)}: {cont['OK']} OK, {cont['FAIL']} falharam, {cont['SKIP']} SKIP, {cont['detector']} com "
                      f"detector, {cont['trava']} travaram, {cont['nao_liga']} pedem o hardware{vg} |")
    return achados, tabela, resumo


# ---------------------------------------------------------------- AE6 (29/11): o valgrind (memcheck)

FLAGS_VG = [f for f in FLAGS if not f.startswith("-fsanitize") and f != "-fno-sanitize-recover=all"]
TEMPO_VG = 300  # o valgrind roda dezenas de vezes mais devagar
_VG_ERRO = re.compile(r"==\d+== (Invalid (?:read|write|free\(\)|realloc\(\))[^\n]*|Conditional jump or move depends on uninitialised value\(s\)"
                      r"|Use of uninitialised value[^\n]*|Syscall param [^\n]*uninitialised[^\n]*|Source and destination overlap[^\n]*"
                      r"|Mismatched free\(\)[^\n]*|\d[\d,]* bytes in [\d,]+ blocks are definitely lost[^\n]*)")
_VG_LUGAR = re.compile(r"==\d+==\s+(?:at|by) 0x[0-9A-F]+: (\w+) \(([\w.]+\.c):(\d+)\)")


def tem_valgrind() -> bool:
    r = subprocess.run(["wsl", "-e", "sh", "-c", "command -v valgrind"], capture_output=True, text=True)
    return r.returncode == 0 and bool(r.stdout.strip())


def ler_valgrind(nome_teste: str, texto: str, caminhos: dict[str, str]) -> list[au.Achado]:
    """Os erros do memcheck: o primeiro quadro da pilha num .c da engine dá o arquivo e a linha."""
    acs: list[au.Achado] = []
    linhas = texto.splitlines()
    for i, l in enumerate(linhas):
        m = _VG_ERRO.search(l)
        if not m:
            continue
        arq, ln, fn = "?", 0, "?"
        for l2 in linhas[i + 1:i + 30]:
            q = _VG_LUGAR.search(l2)
            if q and q.group(2) in caminhos:
                arq, ln, fn = caminhos[q.group(2)], int(q.group(3)), q.group(1)
                break
            if not l2.strip().strip("=0123456789 "):
                break  # a linha vazia do valgrind fecha o erro
        erro = m.group(1)
        g = "medio" if "definitely lost" in erro else ("alto" if "uninitialised" in erro else "critico")
        regra = "vg-vazamento" if g == "medio" else ("vg-sem-valor" if g == "alto" else "vg-memoria")
        acs.append(au.Achado("AE6", g, arq, ln, regra, f"{re.sub(r'[0-9,]+ bytes', 'N bytes', erro)[:140]} em {fn} (no {nome_teste}, valgrind)"))
    return acs


def _valgrind(p, b: str, incs: str, ok: dict[str, Path], testes: list[tuple[str, str]], saida: Path,
              caminhos: dict[str, str]) -> tuple[list[au.Achado], dict]:
    """Os mesmos módulos e autotestes, num build sem o ASan (os dois não convivem), sob o valgrind --tool=memcheck."""
    bv = b + "_vg"
    fl = " ".join(FLAGS_VG)
    sc = [f"rm -rf {bv}; mkdir -p {bv}; cd {bv}"]
    sc += [f"gcc {fl} {incs} -c {_q(wsl(f))} -o {f.stem}.o 2>/dev/null &" + ("\nwait" if (k + 1) % 8 == 0 else "")
           for k, f in enumerate(ok.values())] + ["wait"]
    objs = " ".join(f"{f.stem}.o" for f in ok.values())
    for _, nome in testes:
        drv = (f'#include <stdio.h>\n#include <sys/mman.h>\nint {nome}(char *m, int n);\n{SPR}int main(void) {{ static char m[1024]; '
               f'int r = {nome}(m, (int)sizeof m); printf("HOST:{nome} %s\\n", r > 0 ? "OK" : (r < 0 ? "SKIP" : "FAIL")); return 0; }}\n')
        sc += [f"echo '=== {nome}'", f"cat > d_{nome}.c <<'FIM'\n{drv}FIM",
               f"if gcc {fl} d_{nome}.c $(ls {objs} 2>/dev/null) -Wl,--gc-sections -lm -o t_{nome} 2>/dev/null; then "
               f"timeout {TEMPO_VG} valgrind --tool=memcheck --leak-check=full --show-leak-kinds=definite --errors-for-leak-kinds=definite "
               f"--track-origins=yes --error-exitcode=99 ./t_{nome} 2>&1; echo \"RC:$?\"; else echo 'LIGA:NO'; fi"]
    out = _sh("\n".join(sc), saida, f"host_{p.nome}_valgrind", 7200)
    (saida / f"host_{p.nome}_valgrind.txt").write_text(out, encoding="utf-8")
    acs: list[au.Achado] = []
    cont = {"rodaram": 0, "com_erro": 0, "caiu": 0, "nao_liga": 0}
    for bloco in out.split("=== ")[1:]:
        nome, _, corpo = bloco.partition("\n")
        nome = nome.strip()
        if "LIGA:NO" in corpo:
            cont["nao_liga"] += 1
            continue
        cont["rodaram"] += 1
        a = ler_valgrind(nome, corpo, caminhos)
        rc = re.search(r"RC:(\d+)", corpo)
        if a:
            cont["com_erro"] += 1
            acs += a
        elif rc and rc.group(1) not in ("0", "99") and f"HOST:{nome}" not in corpo:
            cont["caiu"] += 1  # o sinal do valgrind (o scratchpad fixo em 0x70000000, a pilha): a conferir, não é bug
            acs.append(au.Achado("AE6", "baixo", f"{au.rel(p.fontes[0])}", 0, "vg-caiu",
                                 f"{nome} caiu sob o valgrind (rc {rc.group(1) if rc else '?'}); no ASan rodou"))
    return acs, cont


def main(argv: list[str] | None = None) -> int:
    import argparse
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--so", default="modelo3d")
    ap.add_argument("--saida", type=Path, default=Path(tempfile.gettempdir()) / "auditoria_ps2" / "host")
    ap.add_argument("--sem-valgrind", action="store_true", help="só o ASan e o UBSan")
    a = ap.parse_args(argv)
    ps = [p for p in au.projetos() if p.nome in a.so.split(",")]
    acs, tab, res = etapa_host(ps, a.saida, not a.sem_valgrind)
    print("\n".join(tab))
    for x in acs:
        print(f"{x.gravidade} {x.arquivo}:{x.linha} {x.regra}: {x.mensagem}")
    return 1 if any(x.gravidade == "critico" for x in acs) else 0


if __name__ == "__main__":
    sys.exit(main())
