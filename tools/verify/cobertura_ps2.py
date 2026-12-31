import tempfile
"""AE7 (28/11/2026): as linhas da engine do PS2 que nunca rodam no percurso do gate (a rodada modelo3d do gate ps2).

O build COBERTURA=sim (o --coverage com a -fprofile-info-section do GCC 15) roda no Play! como a rodada modelo3d do
gate; depois do RESUMO dos autotestes, o jogo grava os contadores em host:cobertura.bin (cobertura.c). No PC, o
`gcov-tool merge-stream` do WSL (o mesmo GCC 15.2) desfaz o fluxo em .gcda e o gcov conta cada linha e cada função.

Uso: python tools/verify/cobertura_ps2.py [--saida PASTA]
Sai o cobertura.md (por arquivo e as funções que nunca rodaram) e o cobertura.json na pasta.
"""
import argparse
import json
import os
import re
import shutil
import subprocess
import sys
import time
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import auditoria_ps2_host as host  # noqa: E402
import ps2  # noqa: E402
import verify  # noqa: E402

ROOT = Path(__file__).resolve().parents[2]


def compilar_e_rodar(saida: Path) -> tuple[Path, Path, list[str]]:
    """Devolve (a pasta do modelo3d compilado, o cobertura.bin, os problemas)."""
    dev = ROOT / "tools" / "ps2" / "ps2dev" / "ps2dev"
    play = ROOT / "tools" / "ps2" / "play" / "Play.exe"
    make = verify.find_make()
    if not (dev / "ee" / "bin" / "mips64r5900el-ps2-elf-gcc.exe").exists() or not play.exists() or not make:
        raise SystemExit("SKIP: falta o ps2dev, o Play! ou o make (SKIP não é aprovação)")
    copia = saida / "engines" / "ps2"
    if copia.exists():
        shutil.rmtree(copia)
    shutil.copytree(ROOT / "engines" / "ps2", copia, ignore=shutil.ignore_patterns("build", "*.o", "*.gcda", "*.gcno"))
    base = copia / "modelo3d"
    d = ps2._curto(dev)
    env = dict(os.environ)
    env.update(PS2DEV=d, PS2SDK=d + "/ps2sdk", GSKIT=d + "/gsKit")
    env["PATH"] = os.pathsep.join([str(dev / "bin"), str(dev / "ee" / "bin"), str(dev / "iop" / "bin"),
                                   str(Path(make).parent), env.get("PATH", "")])
    ps2._config_play()
    bin_host = ps2._pasta_play() / "vfs" / "host" / "cobertura.bin"
    bin_host.unlink(missing_ok=True)
    problemas, linhas, _ = ps2._rodada_uma("cobertura", base, env, make, play, verify.run, verify.tail, 90,
                                           make_args=("COBERTURA=sim",), ate="PS2ENGINE:COBERTURA", marcas=[])
    (saida / "cobertura_log.txt").write_text("\n".join(linhas), encoding="utf-8")
    destino = saida / "cobertura.bin"
    if bin_host.exists():
        shutil.move(str(bin_host), destino)
    else:
        problemas.append("o jogo não gravou o host:cobertura.bin")
    return base, destino, problemas


def contar(base: Path, fluxo: Path, saida: Path) -> dict:
    """O merge-stream e o gcov no WSL: {arquivo: {'linhas': n, 'rodaram': n, 'funcoes': [(nome, linha, vezes)]}}."""
    b = "/tmp/cobertura_ps2"
    script = f"""set -e
rm -rf {b}; mkdir -p {b}; cd {b}
gcov-tool merge-stream {host._q(host.wsl(fluxo))} 2> merge.err || true
find . -name '*.gcda' | head -1 > um.txt
for g in $(find . -name '*.gcda'); do
  n=$(basename "$g" .gcda)
  cp {host._q(host.wsl(base / 'build'))}/"$n".gcno "$(dirname "$g")"/ 2>/dev/null || true
done
for g in $(find . -name '*.gcda'); do gcov -j -t -o "$(dirname "$g")" "$g" 2>/dev/null; echo; done > gcov.json
echo FIM $(find . -name '*.gcda' | wc -l)
"""
    out = host._sh(script, saida, "cobertura_gcov", 1800)
    texto = subprocess.run(["wsl", "-e", "cat", f"{b}/gcov.json"], capture_output=True).stdout.decode("utf-8", "replace")
    (saida / "gcov.json").write_text(texto, encoding="utf-8")
    res: dict = {}
    for bloco in texto.splitlines():
        bloco = bloco.strip()
        if not bloco.startswith("{"):
            continue
        try:
            j = json.loads(bloco)
        except json.JSONDecodeError:
            continue
        for f in j.get("files", []):
            arq = f["file"].replace("\\", "/")  # relativo à pasta do Makefile (src/main.c)
            if not arq.startswith("src/") or "/terceiros/" in arq or "/libmpeg/" in arq or arq.endswith("_ia.c"):
                continue
            nome = "engines/ps2/modelo3d/" + arq
            r = res.setdefault(nome, {"linhas": 0, "rodaram": 0, "funcoes": []})
            r["linhas"] += len(f.get("lines", []))
            r["rodaram"] += sum(1 for l in f.get("lines", []) if l.get("count", 0) > 0)
            r["funcoes"] += [(fn["name"], fn["start_line"], fn["execution_count"]) for fn in f.get("functions", [])]
    if not res:
        raise SystemExit(f"o gcov não devolveu nada: {out[-1500:]}")
    return res


def relatorio(res: dict, saida: Path) -> list[str]:
    tot = sum(r["linhas"] for r in res.values())
    rod = sum(r["rodaram"] for r in res.values())
    fns = [(a, *f) for a, r in res.items() for f in r["funcoes"]]
    nunca = [f for f in fns if f[3] == 0]
    md = [f"# A cobertura do percurso do gate (AE7, {time.strftime('%d/%m/%Y %H:%M')})", "",
          f"{len(res)} arquivos, {rod} de {tot} linhas rodaram ({100 * rod / max(tot, 1):.1f}%); "
          f"{len(fns) - len(nunca)} de {len(fns)} funções rodaram ({len(nunca)} nunca).", "",
          "| Arquivo | Linhas que rodaram | Funções que nunca rodaram |", "|---|---|---|"]
    for a, r in sorted(res.items(), key=lambda x: x[1]["rodaram"] / max(x[1]["linhas"], 1)):
        n0 = [f[0] for f in r["funcoes"] if f[2] == 0]
        md.append(f"| `{a}` | {r['rodaram']} de {r['linhas']} ({100 * r['rodaram'] / max(r['linhas'], 1):.0f}%) | "
                  f"{len(n0)}: {', '.join(n0[:8])}{'…' if len(n0) > 8 else ''} |")
    (saida / "cobertura.md").write_text("\n".join(md) + "\n", encoding="utf-8")
    (saida / "cobertura.json").write_text(json.dumps(res, ensure_ascii=False, indent=0), encoding="utf-8")
    return md[:3]


def main(argv: list[str] | None = None) -> int:
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("--saida", type=Path, default=Path(tempfile.gettempdir()) / "cobertura_ps2" / time.strftime("%Y%m%d_%H%M%S"))
    a = ap.parse_args(argv)
    a.saida.mkdir(parents=True, exist_ok=True)
    base, fluxo, problemas = compilar_e_rodar(a.saida)
    for p in problemas:
        print("PROBLEMA:", p)
    if not fluxo.exists():
        return 1
    res = contar(base, fluxo, a.saida)
    print("\n".join(relatorio(res, a.saida)))
    # a prova: o que roda sempre no percurso aparece rodando; o que só roda fora dele, nunca
    f = {n: v for r in res.values() for n, _, v in r["funcoes"]}
    print("prova:", "Cobertura_Gravar" in f and f["Cobertura_Gravar"] > 0, f"(saída em {a.saida})")
    return 0 if f.get("Cobertura_Gravar", 0) > 0 else 1


if __name__ == "__main__":
    sys.exit(main())
