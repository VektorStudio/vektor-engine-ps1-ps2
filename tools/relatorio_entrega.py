"""F2 (27/10): o relatório de entrega de uma versão de um jogo de PS1.

Uso: python tools/relatorio_entrega.py projects/<Jogo> [--sem-build] [--sem-emulador]

O que faz, na ordem:
  1. compila o disco de análise (game_analise.cue, com o diário no cartão) e depois o final (game_final.cue), pelo ps1cli;
  2. roda os gates do disco: iso (o game.cue do jogo, o MAIN.EXE dentro dele igual ao do build), material (nada da
     Sony) e emulator --project <Jogo> (os autotestes, o robô nas salas, o FPS, as trocas de sala com o CD na
     velocidade do console). O emulador espera a trava dos emuladores (a mesma pasta que os outros gates usam);
  3. escreve output/ENTREGA.html e output/ENTREGA.txt ao lado do disco: a versão, o disco (o tamanho e o SHA-256 dos
     dois .bin), o resultado de cada gate, o pior quadro do robô em cada sala (cache/robo_qa.txt), as trocas de sala,
     a RAM do programa, a Sound RAM e os triângulos de cada sala (o log do build).

A entrega só diz APROVADA se todos os gates passarem, o do emulador incluído; SKIP não conta como aprovado.

P3 (30/10): a ficha da versão. Cada entrega grava os números dela (a versão, o commit, o pior quadro do robô por sala,
os triângulos por sala, a RAM do programa, a Sound RAM, o disco e a folga dos orçamentos) em versoes/<versão>.json no
projeto, e o relatório compara com a ficha anterior: o que piorou mais de 2% sai em destaque, e entram os commits desde a
versão anterior (git log).

H0 (27/10): o log do build fica em output/BUILD.log (o --sem-build lê o do último build por ele; sem o log, o relatório diz
que faltam a RAM, a Sound RAM e os triângulos, em vez de sair com as partes vazias); as trocas de sala vêm do TTY do
gate do emulador (o TRANSTEST passa por uma porta) e, sem nenhuma, o relatório diz por quê.
"""
import contextlib
import hashlib
import html
import json
import os
import re
import subprocess
import sys
import time
from pathlib import Path

RAIZ = Path(__file__).resolve().parents[1]
CLI = RAIZ / "src" / "Ps1Engine.Cli" / "bin" / "Debug" / "net8.0" / "ps1cli.exe"
TRAVA = Path(os.environ.get("TEMP", "/tmp")) / "ps2_gate_lock"


def rodar(args: list[str]) -> subprocess.CompletedProcess:
    env = dict(os.environ, PYTHONIOENCODING="utf-8")
    return subprocess.run(args, cwd=RAIZ, capture_output=True, text=True, encoding="utf-8", errors="replace", env=env)


@contextlib.contextmanager
def trava_dos_emuladores():
    while True:
        try:
            TRAVA.mkdir()
            break
        except FileExistsError:
            time.sleep(5)
    try:
        yield
    finally:
        with contextlib.suppress(OSError):
            TRAVA.rmdir()


def sha256(p: Path) -> str:
    h = hashlib.sha256()
    with open(p, "rb") as f:
        for bloco in iter(lambda: f.read(1 << 20), b""):
            h.update(bloco)
    return h.hexdigest()


def gate(nomes: list[str], extra: list[str]) -> list[dict]:
    r = rodar([sys.executable, str(RAIZ / "tools" / "verify" / "verify.py"), *nomes, "--json", *extra])
    try:
        # o JSON é o último bloco da saída (começa numa linha com "{" sozinho): uma chave antes, num aviso, não confunde
        inicio = r.stdout.rindex("\n{\n") + 1 if "\n{\n" in r.stdout else r.stdout.index("{")
        return json.loads(r.stdout[inicio:])["results"]
    except (ValueError, KeyError):
        return [{"name": " ".join(nomes), "status": "FAIL", "summary": "o gate não devolveu o resultado", "details": r.stdout[-2000:].splitlines()}]


def robo_por_sala(proj: Path, nomes: dict[int, str]) -> list[tuple[str, int, int, int]]:
    """(sala, pontos, pior linhas, falhas) do cache/robo_qa.txt que o gate grava."""
    salas: dict[int, list[int]] = {}
    arq = proj / "cache" / "robo_qa.txt"
    if not arq.exists():
        return []
    for l in arq.read_text(encoding="utf-8", errors="replace").splitlines():
        m = re.search(r"ROBO sala=(\d+) x=-?\d+ z=-?\d+ linhas=(\d+) falhas=(\d+)", l)
        if m:
            s = salas.setdefault(int(m.group(1)), [0, 0, 0])
            s[0] += 1
            s[1] = max(s[1], int(m.group(2)))
            s[2] += int(m.group(3))
    return [(f"{i} {nomes.get(i, '')}".strip(), v[0], v[1], v[2]) for i, v in sorted(salas.items())]


PIORA = 0.02  # P3: piorou mais de 2% = em destaque


def ficha_numeros(versao: str, robo, tri, ram, som, discos, folgas) -> dict:
    """P3: os números de uma versão (o que se compara entre versões; maior = pior em todos)."""
    numeros = {}
    for s, _p, w, _f in robo:
        numeros[f"robô: sala {s} (linhas)"] = w
    for i, n, a, _b in tri:
        numeros[f"triângulos: sala {i} {n}".strip()] = int(a)
    if ram:
        numeros["RAM do programa (KB)"] = int(ram)
    if som:
        m = re.match(r"([\d.]+) KB", som)
        if m:
            numeros["Sound RAM (KB)"] = float(m.group(1))
    for n, t, _h in discos:
        numeros[f"disco {n} (bytes)"] = t
    for f in folgas:
        m = re.search(r"linhas do quadro .*?: (\d+) de (\d+)", f)
        if m:
            numeros["pior quadro do jogo (linhas)"] = int(m.group(1))
    commit = versao.split()[-1] if len(versao.split()) >= 3 else ""
    return {"versao": versao, "commit": commit, "numeros": numeros}


def comparar(antes: dict, agora: dict) -> list[tuple[str, object, object, str]]:
    """P3: (o quê, antes, agora, "piorou"/"melhorou"/"") para cada número das duas fichas."""
    linhas = []
    a, b = antes.get("numeros", {}), agora.get("numeros", {})
    for k in sorted(set(a) | set(b)):
        va, vb = a.get(k), b.get(k)
        marca = ""
        if isinstance(va, (int, float)) and isinstance(vb, (int, float)) and va:
            if vb > va * (1 + PIORA):
                marca = "piorou"
            elif vb < va * (1 - PIORA):
                marca = "melhorou"
        elif va is None:
            marca = "novo"
        elif vb is None:
            marca = "saiu"
        linhas.append((k, va if va is not None else "—", vb if vb is not None else "—", marca))
    return linhas


def ficha_anterior(pasta: Path, versao: str) -> dict | None:
    """P3: a ficha mais nova da pasta versoes/ que não é desta versão (a anterior)."""
    if not pasta.exists():
        return None
    fichas = sorted(pasta.glob("*.json"), key=lambda p: p.stat().st_mtime)
    for p in reversed(fichas):
        try:
            d = json.loads(p.read_text(encoding="utf-8"))
        except (OSError, ValueError):
            continue
        if d.get("versao") != versao:
            return d
    return None


def commits_desde(commit: str) -> list[str]:
    """P3: os commits desde o da ficha anterior (o mais novo primeiro; até 40)."""
    if not commit:
        return []
    r = rodar(["git", "log", "--oneline", "-40", f"{commit}..HEAD"])
    return [l for l in r.stdout.splitlines() if l.strip()] if r.returncode == 0 else []


def nome_da_ficha(versao: str) -> str:
    return re.sub(r"[^0-9A-Za-z._-]+", "_", versao).strip("_") or "versao"


def main() -> int:
    with contextlib.suppress(AttributeError, ValueError):
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    if len(sys.argv) < 2:
        print(__doc__)
        return 2
    proj = (RAIZ / sys.argv[1]).resolve() if not Path(sys.argv[1]).is_absolute() else Path(sys.argv[1])
    nome = proj.name
    if not (proj / "Makefile").exists():
        print(f"ERRO: {proj} não é um projeto de PS1 (sem Makefile)")
        return 2
    log_build = ""
    out = proj / "output"
    arq_log = out / "BUILD.log"
    if "--sem-build" in sys.argv and arq_log.exists():
        log_build = arq_log.read_text(encoding="utf-8", errors="replace")
    if "--sem-build" not in sys.argv:
        for teste in (True, False):  # o final por último: o build/ fica com o MAIN.EXE do disco final
            r = rodar([str(CLI), "build", str(proj)] + (["--teste"] if teste else ["--final"]))
            if r.returncode != 0:
                print(f"ERRO: o build {'de teste' if teste else 'final'} falhou")
                print(r.stdout[-3000:], r.stderr[-1000:])
                return 1
            if not teste:
                log_build = r.stdout
                out.mkdir(exist_ok=True)
                arq_log.write_text(log_build, encoding="utf-8")
    resultados = gate(["iso"], ["--cue", str(out / "game_final.cue"), "--expect-exe", str(proj / "build" / "MAIN.EXE")])
    resultados += gate(["material"], [])
    resultados += gate(["origem"], ["--project", nome])  # P5: a origem e a licença de cada arquivo do disco (e os créditos)
    if "--sem-emulador" not in sys.argv:
        with trava_dos_emuladores():
            resultados += gate(["emulator"], ["--project", nome])
    try:
        rooms = json.loads((proj / "rooms.json").read_text(encoding="utf-8"))
        nomes = {r["id"]: r.get("name", "") for r in rooms.get("rooms", [])}
    except (OSError, ValueError):
        nomes = {}
    versao = (out / "VERSAO.txt").read_text(encoding="utf-8").strip() if (out / "VERSAO.txt").exists() else "(sem versão)"
    discos = [(p.name, p.stat().st_size, sha256(p)) for p in (out / "game_final.bin", out / "game_analise.bin") if p.exists()]
    robo = robo_por_sala(proj, nomes)
    detalhes_emu = next((r.get("details", []) for r in resultados if r["name"] == "emulator"), [])
    trocas = [l.split("TROCA: ", 1)[1] for l in detalhes_emu if l.startswith("TROCA: ")]
    fps = next((l for l in detalhes_emu if l.startswith("FPS:")), "")
    ram = re.search(r"RAM do programa:? (\d+) KB", log_build)
    som = re.search(r"Sons: .*?([\d.]+ KB de \d+ KB da Sound RAM)", log_build)
    tri = re.findall(r"Mundo: Sala (\d+) \(([^)]*)\): cen.rio .*?(\d+)/(\d+) tri do buffer", log_build)
    tem_emu = any(r["name"] == "emulator" for r in resultados)
    ok = all(r["status"] == "PASS" for r in resultados) and bool(resultados) and (tem_emu or "--sem-emulador" in sys.argv)
    veredito = ("APROVADA" if "--sem-emulador" not in sys.argv else "PARCIAL (sem o gate do emulador: não vale como entrega)") if ok else "REPROVADA"
    ok = ok and "--sem-emulador" not in sys.argv
    linhas = [f"ENTREGA {veredito}: {nome} {versao}", ""]
    linhas += [f"disco {n}: {t} bytes, SHA-256 {h}" for n, t, h in discos]
    linhas += [""] + [f"gate {r['name']}: {r['status']} — {r.get('summary', '')}" for r in resultados]
    if fps:
        linhas.append(fps)
    if ram:
        linhas.append(f"RAM do programa: {ram.group(1)} KB")
    if som:
        linhas.append(f"Sound RAM: {som.group(1)}")
    linhas += ["", "o robô (o pior quadro por sala, em linhas de CPU):"] + [f"  sala {s}: {p} pontos, pior {w}, falhas {f}" for s, p, w, f in robo]
    if not log_build:
        linhas.append("RAM, Sound RAM e triângulos: sem o log do build (rode sem --sem-build uma vez: ele fica em output/BUILD.log)")
    plano = [l.split("Sons (plano H1): ", 1)[1] for l in log_build.splitlines() if "Sons (plano H1): " in l]
    if plano:
        linhas += ["", "o plano da Sound RAM (H1):"] + [f"  {p}" for p in plano]
    mapa = [l.split("RAM (mapa H6): ", 1)[1] for l in log_build.splitlines() if "RAM (mapa H6): " in l]
    if mapa:
        linhas += ["", "o mapa da RAM de 2 MB (H6; a tabela inteira em build/ram_mapa.txt):"] + [f"  {p}" for p in mapa]
    linhas += ["", "as trocas de sala (vblanks, 60 por segundo; o CD na velocidade do console):"] + (
        [f"  {t}" for t in trocas] or ["  nenhuma medida: " + ("o gate do emulador não rodou" if not tem_emu else
                                                               "o jogo não passou por nenhuma porta no gate (TRANSTEST)")])
    linhas += ["", "os triângulos de cada sala (o cenário e o buffer do quadro):"] + [f"  sala {i} ({n}): {a} de {b}" for i, n, a, b in tri]
    # P3: a ficha desta versão e a comparação com a anterior
    folgas = [l for l in detalhes_emu if l.startswith("ORÇAMENTO")]
    ficha = ficha_numeros(versao, robo, tri, ram.group(1) if ram else None, som.group(1) if som else None, discos, folgas)
    pasta_fichas = proj / "versoes"
    anterior = ficha_anterior(pasta_fichas, versao)
    comparacao = comparar(anterior, ficha) if anterior else []
    commits = commits_desde(anterior.get("commit", "")) if anterior else []
    if ok:  # só a entrega aprovada vira a ficha (a reprovada não serve de referência)
        pasta_fichas.mkdir(exist_ok=True)
        (pasta_fichas / f"{nome_da_ficha(versao)}.json").write_text(json.dumps(ficha, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    if folgas:
        linhas += ["", "a folga dos orçamentos (P4):"] + [f"  {f}" for f in folgas]
    if anterior:
        piores = [c for c in comparacao if c[3] == "piorou"]
        linhas += ["", f"comparado com {anterior.get('versao', '?')}: {len(piores)} número(s) piorou(aram) mais de {PIORA:.0%}"]
        linhas += [f"  {'PIOROU ' if m == 'piorou' else ''}{k}: {va} -> {vb}" for k, va, vb, m in comparacao if m]
        linhas += ["", "os commits desde a versão anterior:"] + ([f"  {c}" for c in commits] or ["  (nenhum, ou o commit anterior não está no git)"])
    else:
        linhas += ["", "comparação: esta é a primeira ficha do jogo (as próximas entregas comparam com ela)"]
    (out / "ENTREGA.txt").write_text("\n".join(linhas) + "\n", encoding="utf-8")

    def tabela(cab: list[str], dados: list[list]) -> str:
        th = "".join(f"<th>{html.escape(c)}</th>" for c in cab)
        tr = "".join("<tr>" + "".join(f"<td>{html.escape(str(x))}</td>" for x in l) + "</tr>" for l in dados)
        return f"<table><tr>{th}</tr>{tr}</table>"
    cor = "#2e9e58" if ok else "#c8402f"
    corpo = (f"<h1>Entrega: {html.escape(nome)}</h1><p class=v style='background:{cor}'>{veredito}</p>"
             f"<p><b>Versão:</b> {html.escape(versao)}</p>"
             "<h2>O disco</h2>" + tabela(["arquivo", "bytes", "SHA-256"], [list(d) for d in discos]) +
             "<h2>Os gates</h2>" + tabela(["gate", "resultado", "resumo"], [[r["name"], r["status"], r.get("summary", "")] for r in resultados]) +
             "<h2>A memória</h2>" + tabela(["o quê", "quanto"], [["RAM do programa", f"{ram.group(1)} KB" if ram else "?"],
                                                                 ["Sound RAM", som.group(1) if som else "?"]]) +
             f"<h2>O robô nas salas</h2><p>{html.escape(fps)}</p>" + tabela(["sala", "pontos", "pior quadro (linhas)", "falhas"], [list(x) for x in robo]) +
             "<h2>As trocas de sala</h2>" + tabela(["troca (vblanks, 60 por segundo)"], [[t] for t in trocas]) +
             "<h2>Os triângulos</h2>" + tabela(["sala", "nome", "cenário", "buffer do quadro"], [list(x) for x in tri]) +
             "<h2>A folga dos orçamentos</h2>" + tabela(["orçamento"], [[f] for f in folgas]) +
             (f"<h2>Comparado com {html.escape(str(anterior.get('versao', '?')))}</h2>" +
              tabela(["o quê", "antes", "agora", ""], [[k, va, vb, m.upper() if m == "piorou" else m] for k, va, vb, m in comparacao]) +
              "<h2>Os commits desde a versão anterior</h2>" + tabela(["commit"], [[c] for c in commits])
              if anterior else "<h2>Comparação</h2><p>Esta é a primeira ficha do jogo: as próximas entregas comparam com ela.</p>"))
    pagina = ("<!doctype html><html lang='pt-BR'><head><meta charset='utf-8'><title>Entrega</title><style>"
              ":root{--fundo:#15161c;--texto:#e7e5e0;--linha:#33343f}body{background:var(--fundo);color:var(--texto);"
              "font-family:system-ui,sans-serif;margin:16px;max-width:1100px}table{border-collapse:collapse;width:100%;"
              "margin-bottom:8px;font-size:13px}td,th{border:1px solid var(--linha);padding:4px 6px;text-align:left;"
              "overflow-wrap:anywhere}.v{display:inline-block;padding:4px 12px;border-radius:4px;color:#fff;font-weight:700}"
              "</style></head><body>" + corpo + "</body></html>")
    (out / "ENTREGA.html").write_text(pagina, encoding="utf-8")
    print("\n".join(linhas))
    print(f"\no relatório: {out / 'ENTREGA.html'}")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
