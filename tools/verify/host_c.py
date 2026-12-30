"""SW2 + DB4 (21/11/2026): os autotestes da lógica em C das engines rodando no PC, em segundos, com os detectores do gcc
(estouro de vetor e de pilha, uso depois de liberar, conta sem resultado definido). O que usa o hardware continua no
emulador. O gcc do WSL tem os dois detectores; sem ele, o gcc do Windows (w64devkit) roda só o de conta indefinida."""
import shutil
import subprocess
from pathlib import Path

# (nome, programa de teste, fontes da engine, pastas de cabeçalho), relativos à raiz do projeto
ALVOS = [
    ("ps1_colisao", "tests/host_c/ps1_colisao.c",
     ["engines/ps1/src/collision.c", "projects/MeuJogoPS1/src/world_rooms_data.c"],
     ["tests/host_c/stub", "engines/ps1/include", "projects/MeuJogoPS1/include"]),
    ("ps1_carro", "tests/host_c/ps1_carro.c", ["engines/ps1/src/carro.c", "engines/ps1/src/pista.c", "engines/ps1/src/rival.c",
                                                 "engines/ps1/src/camera_carro.c", "engines/ps1/src/corrida.c", "engines/ps1/src/fantasma.c"], ["engines/ps1/include"]),
    ("ps1_telemetria", "tests/host_c/ps1_telemetria.c", ["engines/ps1/src/telemetria.c"], ["engines/ps1/include"]),  # ES5
    ("ps1_inventario", "tests/host_c/ps1_inventario.c", ["engines/ps1/src/inventory.c", "engines/ps1/src/enigma.c", "engines/ps1/src/fantasma.c", "engines/ps1/src/pedacos.c"], ["engines/ps1/include"]),  # F49, F50, F62, F59
    ("ps2_logica", "tests/host_c/ps2_logica.c",
     ["engines/ps2/modelo3d/src/lz4.c", "engines/ps2/modelo3d/src/savever.c", "engines/ps2/modelo3d/src/campo.c",
      "engines/ps2/modelo3d/src/rede_pacote.c", "engines/ps2/modelo3d/src/jogador.c", "engines/ps2/modelo3d/src/ik.c",
      "engines/ps2/modelo3d/src/fantasma.c", "engines/ps2/modelo3d/src/pedacos.c", "engines/ps2/modelo3d/src/luz_assada.c",
      "engines/ps2/modelo3d/src/ragdoll.c", "engines/ps2/modelo3d/src/enigma.c"],
     ["engines/ps2/modelo3d/src", "tools/ps2/ps2dev/ps2dev/ps2sdk/ee/include", "tools/ps2/ps2dev/ps2dev/ps2sdk/common/include"]),
    # N22 (29/11/2026): o rosto (rosto.c, o do fila-pm6); o personagem.c inteiro, o ligador descarta o que o teste não usa
    ("ps2_rosto", "tests/host_c/ps2_rosto.c", ["engines/ps2/modelo3d/src/rosto.c", "engines/ps2/modelo3d/src/personagem.c"],
     ["engines/ps2/modelo3d/src", "tools/ps2/ps2dev/ps2dev/ps2sdk/ee/include", "tools/ps2/ps2dev/ps2dev/ps2sdk/common/include"]),
]
# o _EE e o descarte das funções sem uso: os .c do PS2 entram com os cabeçalhos do ps2sdk (N22)
FLAGS = ["-std=gnu11", "-O1", "-g", "-Wall", "-fno-sanitize-recover=all", "-DPS1_HOST_TESTE", "-D_EE",
         "-ffunction-sections", "-fdata-sections", "-Wl,--gc-sections"]


def _compilador():
    """('wsl', None) com o gcc do WSL; ('win', caminho) com o gcc do Windows; (None, None) sem nenhum."""
    if shutil.which("wsl"):
        r = subprocess.run(["wsl", "-e", "sh", "-c", "command -v gcc"], capture_output=True, text=True)
        if r.returncode == 0 and r.stdout.strip():
            return "wsl", None
    g = shutil.which("gcc")
    return ("win", g) if g else (None, None)


def _wsl(p: Path) -> str:
    return "/mnt/" + p.drive[0].lower() + p.as_posix()[2:]


DEMOS_PS2 = ["projects_ps2/MeuJogoPS2"]  # (27/11: o Farol fora dos testes)
GERADOS_PS2 = {"src/script_jogo.c", "src/video_intro.c", "src/fonte_ps2.c"}


def _gerado_ps2(rel: str) -> bool:
    """A mesma regra do AtualizarEngine.Gerado do Core: os dados do projeto ficam como estão."""
    nome = rel.rsplit("/", 1)[-1].lower()
    return nome.endswith(("_data.c", "_data.h", "_ia.c")) or rel in GERADOS_PS2


def demos_ps2_diferentes(root: Path) -> list[str]:
    """SW3 (21/11/2026, achado da sessão do porte do HL2): as demos do PS2 iguais à engine (o src/ e o Makefile, sem os
    gerados, sem contar o fim de linha), como o Ps2AtualizarEngineTests do gate ps2 confere, mas em segundos."""
    eng = root / "engines/ps2/modelo3d"
    arquivos = ["Makefile"] + sorted(p.relative_to(eng).as_posix() for p in (eng / "src").rglob("*")
                                     if p.is_file() and p.suffix.lower() not in (".o", ".d"))
    ruins = []
    for demo in DEMOS_PS2:
        d = root / demo
        for rel in arquivos:
            if _gerado_ps2(rel):
                continue
            a, b = eng / rel, d / rel
            if not b.exists():
                ruins.append(f"{demo}: falta {rel}")
            elif a.read_bytes().replace(b"\r\n", b"\n") != b.read_bytes().replace(b"\r\n", b"\n"):
                ruins.append(f"{demo}: {rel} diferente da engine")
    return ruins


def rodar(root: Path):
    """Devolve (situação, resumo, linhas): 'PASS', 'FAIL' ou 'SKIP'."""
    demos = demos_ps2_diferentes(root)
    if demos:
        return "FAIL", f"SW3: {len(demos)} arquivo(s) das demos do PS2 diferentes da engine", demos[:20]
    modo, gcc = _compilador()
    if modo is None:
        return "SKIP", "nenhum gcc no PC (nem no WSL)", []
    linhas, falhou = [], False
    for nome, prog, fontes, incs in ALVOS:
        arquivos = [root / prog] + [root / f for f in fontes]
        if modo == "wsl":
            saida = f"/tmp/host_c_{nome}"
            cmd = " ".join(["gcc", *FLAGS, "-fsanitize=address,undefined"]
                           + [f"'-I{_wsl(root / i)}'" for i in incs] + [f"'{_wsl(a)}'" for a in arquivos]
                           + ["-o", saida, "-lm", "&&", saida])
            r = subprocess.run(["wsl", "-e", "sh", "-c", cmd], capture_output=True, text=True, timeout=300)
        else:
            saida = str(root / "build" / f"host_c_{nome}.exe")
            (root / "build").mkdir(exist_ok=True)
            r = subprocess.run([gcc, *FLAGS, "-fsanitize=undefined", "-fsanitize-trap=undefined"]
                               + [f"-I{root / i}" for i in incs] + [str(a) for a in arquivos] + ["-o", saida, "-lm"],
                               capture_output=True, text=True, timeout=300)
            if r.returncode == 0:
                r = subprocess.run([saida], capture_output=True, text=True, timeout=300)
        out = (r.stdout + r.stderr).splitlines()
        linhas += [f"{nome}: {l}" for l in out if l.startswith("HOST:") or "runtime error" in l or "ERROR:" in l
                   or "error:" in l][:20]
        if r.returncode != 0:
            falhou = True
            if not any(l.startswith(f"{nome}: HOST:") for l in linhas):
                linhas += [f"{nome}: {l}" for l in out[-15:]]
    n = sum(1 for l in linhas if ": HOST:" in l)
    detector = "endereço e conta indefinida (WSL)" if modo == "wsl" else "só conta indefinida (gcc do Windows)"
    if falhou:
        return "FAIL", f"{n} autotestes no PC; algum falhou ou um detector acusou", linhas
    return "PASS", f"{n} autotestes da lógica em C no PC, com o detector de {detector}", linhas
