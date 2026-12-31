import tempfile
"""AE3 (29/11/2026): o cppcheck (do WSL) sobre o C da engine do PS2 (modelo3d, bancada, modelo2d, prds), na auditoria.

Acha o que o gcc não vê: o índice fora do vetor por conta, o ponteiro nulo depois de testado, a variável usada sem
valor por um caminho, o vazamento num retorno no meio, o printf com o tipo errado. Cada achado vira um Achado da
auditoria (o "error" do cppcheck alto, o "warning" médio, o de desempenho e portabilidade baixo). Os alarmes falsos
conferidos ficam em auditoria_ps2_cppcheck_falsos.json (a chave id|arquivo|mensagem e o motivo): entram como "info"
com o motivo no relatório. O código de fora (terceiros, libmpeg) e o gerado (*_ia.c, *_irx.c) não entram. O clang-tidy
fica de fora enquanto não estiver na máquina.

Uso pela auditoria (auditoria_ps2.py, sem --sem-cppcheck) ou sozinho:
  python tools/verify/auditoria_ps2_cppcheck.py [--so modelo3d]
"""
import json
import os
import re
import subprocess
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import auditoria_ps2 as au  # noqa: E402
from auditoria_ps2_host import wsl  # noqa: E402

FALSOS = au.ROOT / "tools" / "verify" / "auditoria_ps2_cppcheck_falsos.json"
GRAV = {"error": "alto", "warning": "medio", "performance": "baixo", "portability": "baixo"}
LINHA = re.compile(r"^(?P<arq>.+?):(?P<lin>\d+):(?P<sev>\w+):(?P<id>\w+):(?P<msg>.*)$")
TEMPO = 1800


def tem_cppcheck() -> bool:
    try:
        r = subprocess.run(["wsl", "-e", "sh", "-c", "command -v cppcheck"], capture_output=True, text=True, timeout=60)
    except (OSError, subprocess.TimeoutExpired):
        return False
    return r.returncode == 0 and bool(r.stdout.strip())


def chave(regra: str, arquivo: str, msg: str) -> str:
    return f"{regra}|{arquivo}|{re.sub(r'[0-9]+', 'N', msg.strip())}"


def falsos() -> dict[str, str]:
    return json.loads(FALSOS.read_text(encoding="utf-8")) if FALSOS.exists() else {}


def fontes(p: "au.Projeto") -> list[Path]:
    fs = []
    for d in p.fontes:
        fs += [f for f in sorted(d.rglob("*.c")) if not au.de_fora(f) and not au.gerado(f)]
    return fs


def rodar(p: "au.Projeto", saida: Path) -> str:
    """Uma rodada do cppcheck no projeto (a variante vu1: as definições dela e do projeto)."""
    defs = [x for x in p.flags + p.variantes.get("vu1", []) if x.startswith("-D")]
    defs += ["-D_IOP"] if p.iop else ["-D_EE"]
    lista = saida / f"{p.nome}_arquivos.txt"
    lista.write_bytes(("\n".join(wsl(f) for f in fontes(p)) + "\n").encode("utf-8"))  # LF: o cppcheck do WSL não aceita o CRLF
    cmd = ["cppcheck", "--enable=warning,performance,portability", "--inline-suppr", "--std=c11", "--platform=unix32",
           "--suppress=missingIncludeSystem", "--suppress=missingInclude", "--suppress=unmatchedSuppression",
           "--suppress=normalCheckLevelMaxBranches", f"-j{max(2, (os.cpu_count() or 4) // 2)}", "--quiet",
           "--template={file}:{line}:{severity}:{id}:{message}", f"--file-list={wsl(lista)}"]
    cmd += [f"-I{wsl(i)}" for i in p.incs] + defs
    r = subprocess.run(["wsl", "-e"] + cmd, capture_output=True, timeout=TEMPO)
    texto = (r.stdout + r.stderr).decode("utf-8", "replace")
    (saida / f"{p.nome}.txt").write_text(texto, encoding="utf-8")
    return texto


def ler(texto: str, fs: dict[str, str]) -> list["au.Achado"]:
    acs = []
    for l in texto.splitlines():
        m = LINHA.match(l.strip())
        if not m or m.group("sev") not in GRAV:
            continue
        caminho = m.group("arq")
        i = caminho.find("engines/ps2/")
        arq = caminho[i:] if i >= 0 else caminho
        regra, msg = "cppcheck-" + m.group("id"), m.group("msg").strip()
        motivo = fs.get(chave(regra, arq, msg))
        acs.append(au.Achado("AE3", "info" if motivo else GRAV[m.group("sev")], arq, int(m.group("lin")), regra,
                             msg + (f" (alarme falso: {motivo})" if motivo else "")))
    return acs


def etapa_cppcheck(ps: list, saida: Path) -> tuple[list, list[str]]:
    """Os achados e as linhas da tabela do relatório (projeto, arquivos, achados, alarmes falsos)."""
    saida.mkdir(parents=True, exist_ok=True)
    if not tem_cppcheck():
        return [], ["| — | o cppcheck não está no WSL (`--sem-cppcheck` pula; SKIP não é aprovação) | — | — |"]
    fs, acs, tab = falsos(), [], []
    for p in ps:
        n = len(fontes(p))
        if n == 0:
            continue
        texto = rodar(p, saida)
        if "cppcheck: error" in texto:  # o cppcheck não rodou: não é zero achado
            erro = next(l for l in texto.splitlines() if "cppcheck: error" in l)
            acs.append(au.Achado("AE3", "critico", f"engines/ps2/{p.nome}", 0, "cppcheck-nao-rodou", erro.strip()))
            tab.append(f"| {p.nome} | {n} | o cppcheck não rodou: {erro.strip()} | — |")
            continue
        a = ler(texto, fs)
        acs += a
        tab.append(f"| {p.nome} | {n} | {sum(x.gravidade != 'info' for x in a)} | {sum(x.gravidade == 'info' for x in a)} |")
    return acs, tab


def main(argv=None) -> int:
    import argparse
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--so", default="")
    ap.add_argument("--saida", type=Path, default=Path(tempfile.gettempdir()) / "auditoria_ps2" / "cppcheck")
    a = ap.parse_args(argv)
    ps = [p for p in au.projetos() if not a.so or p.nome in a.so.split(",")]
    acs, tab = etapa_cppcheck(ps, a.saida)
    for x in sorted(acs, key=lambda x: (au.ORDEM.index(x.gravidade), x.arquivo, x.linha)):
        print(f"{x.gravidade} {x.arquivo}:{x.linha} {x.regra}: {x.mensagem}")
    print("\n".join(tab))
    print("AE3: " + ", ".join(f"{g} {sum(x.gravidade == g for x in acs)}" for g in au.ORDEM))
    return 0


if __name__ == "__main__":
    sys.exit(main())
