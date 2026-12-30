"""
Regra 26 (18/11/2026): os executáveis que o usuário abre sempre com o código mais novo.

O usuário abre o PS1VektorStudio.exe e o PS2VektorStudio.exe da pasta raiz (o MANUAL_DE_USO, "Na pasta raiz"), o
Studio de tools/bin/studio e o ps1cli de tools/bin. Nada os refazia sozinho: em 18/11 o da raiz era de 09/11 e não tinha
nada dos 9 dias seguintes (a DT-400 já tinha acontecido em 21/10). Este script refaz os que estão mais velhos que o
código (os .cs, .axaml, .csproj e recursos de src/) e diz o que fez.

Uso:
    python tools/atualizar_executaveis.py              refaz o que estiver velho
    python tools/atualizar_executaveis.py --forcar     refaz tudo
    python tools/atualizar_executaveis.py --conferir   só diz o que está velho (não refaz; sai com 1 se houver)

O exe aberto não impede a troca: o Windows deixa renomear um programa em uso, então o velho vira ".antigo" e o novo
entra no lugar (o .antigo é apagado na próxima vez). Duas sessões ao mesmo tempo esperam uma pela outra (a trava).
"""
from __future__ import annotations

import os
import shutil
import subprocess
import sys
import tempfile
import time
from pathlib import Path

RAIZ = Path(__file__).resolve().parent.parent
SRC = RAIZ / "src"
TRAVA = RAIZ / "tools" / "bin" / ".atualizando_executaveis.trava"

# o que o código-fonte de cada executável inclui (o Core entra em todos)
FONTES = {
    "studio": ["Ps1Engine.Studio", "Ps1Engine.Core"],
    "ps1": ["Ps1Engine.EntradaPs1", "Ps1Engine.Studio", "Ps1Engine.Core"],
    "ps2": ["Ps1Engine.EntradaPs2", "Ps1Engine.Studio", "Ps1Engine.Core"],
    "cli": ["Ps1Engine.Cli", "Ps1Engine.Core"],
}
EXTENSOES = {".cs", ".axaml", ".csproj", ".xaml", ".json", ".png", ".ico", ".ttf", ".otf", ".resx", ".props", ".targets"}


def dotnet() -> str:
    local = Path(os.environ.get("LOCALAPPDATA", "")) / "Microsoft" / "dotnet" / "dotnet.exe"
    return str(local) if local.exists() else "dotnet"


def mais_novo(projetos: list[str]) -> float:
    """A data do arquivo de código mais novo dos projetos (fora de bin/ e obj/)."""
    t = 0.0
    for p in projetos:
        for dirpath, dirnames, filenames in os.walk(SRC / p):
            dirnames[:] = [d for d in dirnames if not (d.startswith("bin") or d == "obj" or d.startswith("."))]
            for f in filenames:
                if os.path.splitext(f)[1].lower() in EXTENSOES:
                    t = max(t, os.path.getmtime(os.path.join(dirpath, f)))
    return t


def data(p: Path) -> float:
    return p.stat().st_mtime if p.exists() else 0.0


def quando(t: float) -> str:
    return time.strftime("%d/%m %H:%M", time.localtime(t)) if t else "não existe"


def trocar(novo: Path, destino: Path) -> None:
    """Põe o novo no lugar do destino, mesmo com o destino aberto (renomeia o velho para .antigo)."""
    destino.parent.mkdir(parents=True, exist_ok=True)
    antigo = destino.with_name(destino.name + ".antigo")
    if antigo.exists():
        try:
            antigo.unlink()
        except OSError:
            antigo = destino.with_name(f"{destino.name}.{int(time.time())}.antigo")
    if destino.exists():
        try:
            shutil.copy2(novo, destino)
            return
        except OSError:
            destino.rename(antigo)  # em uso: o Windows deixa renomear
    shutil.copy2(novo, destino)


def copiar_pasta(origem: Path, destino: Path) -> list[str]:
    """Copia a pasta publicada por cima da de destino, trocando os arquivos em uso pelo mesmo jeito."""
    falhas = []
    for dirpath, _, filenames in os.walk(origem):
        rel = Path(dirpath).relative_to(origem)
        for f in filenames:
            try:
                trocar(Path(dirpath) / f, destino / rel / f)
            except OSError as e:
                falhas.append(f"{rel / f}: {e}")
    return falhas


def publicar(args: list[str], saida: Path) -> tuple[bool, str]:
    if saida.exists():
        shutil.rmtree(saida, ignore_errors=True)
    r = subprocess.run([dotnet(), "publish", *args, "-c", "Release", "-o", str(saida), "-nologo", "-v", "q"],
                       cwd=RAIZ, capture_output=True, text=True, encoding="utf-8", errors="replace")
    texto = (r.stdout + r.stderr).strip()
    erros = [l for l in texto.splitlines() if " error " in l or "erro " in l.lower()]
    return r.returncode == 0, "\n".join(erros[:8]) or texto[-800:]


UM_ARQUIVO = ["-r", "win-x64", "--self-contained", "false", "-p:PublishSingleFile=true",
              "-p:IncludeNativeLibrariesForSelfExtract=true", "-p:ValidateExecutableReferencesMatchSelfContained=false",
              "-p:PublishReadyToRun=true"]

ALVOS = [
    # (nome, fontes, o arquivo que o usuário abre, como publicar)
    ("PS1VektorStudio.exe (raiz)", "ps1", RAIZ / "PS1VektorStudio.exe", ["src/Ps1Engine.EntradaPs1", *UM_ARQUIVO], "PS1VektorStudio.exe"),
    ("PS2VektorStudio.exe (raiz)", "ps2", RAIZ / "PS2VektorStudio.exe", ["src/Ps1Engine.EntradaPs2", *UM_ARQUIVO], "PS2VektorStudio.exe"),
    ("Studio em tools/bin/studio", "studio", RAIZ / "tools" / "bin" / "studio" / "Ps1Engine.Studio.exe", ["src/Ps1Engine.Studio"], None),
    ("ps1cli em tools/bin", "cli", RAIZ / "tools" / "bin" / "ps1cli.exe", ["src/Ps1Engine.Cli"], None),
]


def main() -> int:
    forcar = "--forcar" in sys.argv
    conferir = "--conferir" in sys.argv
    print(f"--- {time.strftime('%d/%m/%Y %H:%M:%S')} ---")
    velhos = []
    for nome, fonte, alvo, pub, arquivo in ALVOS:
        codigo, exe = mais_novo(FONTES[fonte]), data(alvo)
        if forcar or exe < codigo:
            velhos.append((nome, fonte, alvo, pub, arquivo, codigo, exe))
        else:
            print(f"✔ {nome}: em dia ({quando(exe)}; o código é de {quando(codigo)})")
    if conferir:
        for nome, *_, codigo, exe in velhos:
            print(f"⚠ {nome}: velho ({quando(exe)}; o código é de {quando(codigo)})")
        return 1 if velhos else 0
    if not velhos:
        return 0

    # uma sessão por vez (as outras esperam até 15 min)
    TRAVA.parent.mkdir(parents=True, exist_ok=True)
    inicio = time.time()
    while True:
        try:
            fd = os.open(TRAVA, os.O_CREAT | os.O_EXCL | os.O_WRONLY)
            os.close(fd)
            break
        except FileExistsError:
            if time.time() - data(TRAVA) > 1800:
                TRAVA.unlink(missing_ok=True)  # trava de uma rodada que morreu
                continue
            if time.time() - inicio > 900:
                print("✖ Outra sessão está atualizando os executáveis há mais de 15 min; tente de novo depois.")
                return 1
            time.sleep(5)
    falhou = False
    try:
        base = Path(tempfile.gettempdir()) / "vektor_studios_publicar"
        for nome, fonte, alvo, pub, arquivo, codigo, exe in velhos:
            t0 = time.time()
            saida = base / fonte
            ok, msg = publicar(pub, saida)
            if not ok:
                falhou = True
                print(f"✖ {nome}: o código não compilou; o executável continua o de {quando(exe)}.\n{msg}")
                continue
            if arquivo:
                trocar(saida / arquivo, alvo)
                problemas = []
            else:
                problemas = copiar_pasta(saida, alvo.parent)
            if problemas:
                falhou = True
                print(f"⚠ {nome}: {len(problemas)} arquivo(s) não trocados: " + "; ".join(problemas[:3]))
            print(f"✔ {nome}: atualizado agora ({quando(data(alvo))}, {time.time() - t0:.0f} s)")
    finally:
        TRAVA.unlink(missing_ok=True)
    return 1 if falhou else 0


if __name__ == "__main__":
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(main())
